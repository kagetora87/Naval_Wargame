using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using NavalWargame.CameraRig;
using NavalWargame.Ships;
using NavalWargame.Water;
using NavalWargame.World;

namespace NavalWargame.Scenes;

/// <summary>
/// Ocean prototype scene: FFT ocean, placeholder islands, a task group of placeholder ships with
/// wakes, and the RTS camera.
///   `-- --capture [tag]`   take the scripted screenshot set and quit
///   `--write-movie out.avi --fixed-fps 30 -- --flythrough`   render the camera flythrough
/// </summary>
public partial class OceanTest : Node3D
{
    // position x, z, heading, length, beam, speed
    /// <summary>Eastward standoff (m) placing the Development Sandbox Blue task group outside the 12 NM VA ring from the Red airfield.</summary>
    private const float SandboxBlueEastOffsetX = 32000f;

    private static readonly float[][] ShipSpecs =
    {
        new[] { -150f, -260f, 72f, 155f, 20f, 11f },   // destroyers
        new[] { -420f, -60f, 68f, 150f, 20f, 11f },
        new[] { 60f, 140f, 75f, 135f, 17f, 11.5f },     // frigates
        new[] { -380f, 330f, 70f, 135f, 17f, 11f },
        new[] { -700f, 120f, 71f, 260f, 38f, 10f },     // big deck
        new[] { -860f, -260f, 66f, 200f, 30f, 10f },    // amphib
        new[] { 200f, -560f, 80f, 120f, 15f, 12f },
        new[] { -1050f, 420f, 73f, 120f, 15f, 11f },
    };

    private const float FlyDuration = 20f;
    private const int Lcs2Index = 2;
    private const int Ddg51Index = 0;
    /// <summary>Fleet slots that use the Arleigh Burke model: the destroyer and frigate-sized placeholders
    /// (everything but the LCS 2, the big deck and the amphib).</summary>
    private static readonly HashSet<int> Ddg51Slots = new() { 0, 1, 3, 6, 7 };
    private bool _ddg51;
    /// <summary>--type054b / --capture-type054b / --fps-type054b: ship 0 becomes the Type 054B (Jiangkai III) model.</summary>
    private bool _type054b;
    /// <summary>--renhai / --capture-renhai / --fps-renhai: ship 0 becomes the Type 055 Renhai model.</summary>
    private bool _renhai;
    /// <summary>--luyang3 / --capture-luyang3 / --fps-luyang3: ship 0 becomes the Type 052D Luyang III model.</summary>
    private bool _luyang3;
    /// <summary>--jiangdao / --capture-jiangdao / --fps-jiangdao: ship 0 becomes the Type 056A Jiangdao II corvette model.</summary>
    private bool _jiangdao;
    /// <summary>--shucha / --capture-shucha / --fps-shucha: ship 0 becomes the China Coast Guard Shucha II cutter (hull 1301).</summary>
    private bool _shucha;
    /// <summary>--zumwalt / --capture-zumwalt / --fps-zumwalt: ship 0 becomes USS Zumwalt (DDG-1000) with its MH-60R, no Burke suite.</summary>
    private bool _zumwalt;
    /// <summary>--militia / --capture-militia / --fps-militia: ship 0 becomes a Sansha maritime militia water-cannon vessel (FT-18 type).</summary>
    private bool _militia;
    /// <summary>--lha / --capture-lha / --fps-lha: the big-deck slot becomes the LHA (America class) model.</summary>
    private bool _lha;
    /// <summary>--yuzhao / --capture-yuzhao / --fps-yuzhao: the big-deck slot becomes the Type 071 Yuzhao LPD.</summary>
    private bool _yuzhao;
    private const int LhaIndex = 4;

    private enum AppMode
    {
        MainMenu,
        DevelopmentSandbox,
        ScenarioPlay,
        StandaloneMapEditor,
        StandaloneScenarioEditor,
    }

    private Ocean _ocean;
    private TerrainWorld _islands;
    private WakeSystem _wakes;
    private RtsCamera _rig;
    private DirectionalLight3D _sun;
    private Label _hud;
    private Ui.Tactical.TacticalHud _tacticalHud;
    private Ui.Menu.MainMenuOverlay _mainMenu;
    private Ui.Menu.MainMenuMontageDirector _menuMontage;
    private Ui.Menu.PauseMenuOverlay _pauseMenu;
    private World.Audio.DynamicMusicController _music;
    private CanvasLayer _standaloneMapEditorLayer;
    private Ui.Scenarios.IslandMapEditorPanel _standaloneMapEditor;
    private CanvasLayer _standaloneScenarioEditorLayer;
    private Ui.Scenarios.ScenarioEditor _standaloneScenarioEditor;
    private AppMode _appMode = AppMode.DevelopmentSandbox;
    private bool _devSandboxActive;
    private float _menuOrbitYawDeg = 215f;
    private readonly List<Ship> _ships = new();
    private Submarine _virginiaSub, _redSub;
    private Weapons.NsmLauncher _virginiaVls;
    private readonly List<float> _fpsSamples = new();
    private bool _flythrough;
    private float _flyTime;

    public override void _Ready()
    {
        // Look-review runs fire several heavy hits at one target; under the damage rules it would sink mid-run.
        // DAMAGE_RULES=0 (or the hole review) switches the rules off for this run only; nothing is saved.
        if (System.Environment.GetEnvironmentVariable("DAMAGE_RULES") == "0" || System.Environment.GetEnvironmentVariable("NSM_RUN") == "hole")
            Weapons.Damage.Rules.DamageRules.Load().Enabled = false;
        BuildEnvironment();
        _islands = new TerrainWorld();
        AddChild(_islands);
        ulong t0 = Time.GetTicksMsec();
        _islands.Generate();
        GD.Print($"terrain generated in {Time.GetTicksMsec() - t0} ms");
        if (OS.GetCmdlineUserArgs().Contains("--terrain-preview"))
        {
            TerrainPreview.Write(_islands.Gen, ProjectSettings.GlobalizePath($"res://captures/terrain_preview_s{_islands.Gen.Seed}.png"), 2048, _islands.Roads);
            GameQuit.Request(GetTree());
            return;
        }

        _rig = new RtsCamera();
        AddChild(_rig);
        _rig.SetView(new Vector3(-250, 0, 0), 205f, 900f);
        _islands.BuildMesh(_rig.Camera);

        _ocean = new Ocean { Camera = _rig.Camera, Sun = _sun };
        AddChild(_ocean);
        _ocean.Material.SetShaderParameter("terrain_height", _islands.HeightTexture);
        _ocean.Material.SetShaderParameter("shore_distance", _islands.ShoreTexture);
        _ocean.Material.SetShaderParameter("terrain_rect", _islands.Rect);

        AddChild(new World.Audio.AmbientAudioController
        {
            Name = "AmbientAudio",
            Camera = _rig.Camera,
            Islands = _islands,
        });

        _music = new World.Audio.DynamicMusicController
        {
            Name = "DynamicMusic",
        };
        AddChild(_music);

        _wakes = new WakeSystem { Ocean = _ocean };
        AddChild(_wakes);

        string[] args = OS.GetCmdlineUserArgs();
        _ddg51 = args.Any(a => a == "--ddg51" || a == "--capture-ddg51" || a == "--fps-ddg51" || a == "--capture-mounts");
        _type054b = args.Any(a => a == "--type054b" || a == "--capture-type054b" || a == "--fps-type054b");
        _renhai = args.Any(a => a == "--renhai" || a == "--capture-renhai" || a == "--fps-renhai");
        _luyang3 = args.Any(a => a == "--luyang3" || a == "--capture-luyang3" || a == "--fps-luyang3");
        _jiangdao = args.Any(a => a == "--jiangdao" || a == "--capture-jiangdao" || a == "--fps-jiangdao");
        _shucha = args.Any(a => a == "--shucha" || a == "--capture-shucha" || a == "--fps-shucha");
        _zumwalt = args.Any(a => a == "--zumwalt" || a == "--capture-zumwalt" || a == "--fps-zumwalt");
        _militia = args.Any(a => a == "--militia" || a == "--capture-militia" || a == "--fps-militia");
        _lha = args.Any(a => a == "--lha" || a == "--capture-lha" || a == "--fps-lha");
        _yuzhao = args.Any(a => a == "--yuzhao" || a == "--capture-yuzhao" || a == "--fps-yuzhao");
        bool captureTheaterUi = args.Contains("--capture") && args.Contains("theater_moc_ui");
        bool captureAirWingUi = args.Contains("--capture") && args.Contains("air_wing_ato_ui");
        bool captureOpordUi = args.Contains("--capture") && args.Contains("opord_briefing_ui");
        bool captureEditorUi = args.Contains("--capture") && args.Contains("scenario_editor_ui");
        bool captureMapEditorUi = args.Contains("--capture") && args.Contains("island_map_editor_ui");
        bool captureMissionEditorUi = args.Contains("--capture") && args.Contains("mission_editor_ui");
        bool captureMainMenuUi = args.Contains("--capture") && args.Contains("main_menu_ui");
        bool hasAutomationArg = args.Any(a =>
            a.StartsWith("--capture") || a.StartsWith("--fps") || a == "--flythrough" || a == "--tree-clip" || a.EndsWith("-selftest"));
        // --sandbox: skip the main menu and play the development sandbox (used by the GameMcp bridge for driven rounds).
        bool startOnMainMenu = (!hasAutomationArg && !args.Contains("--sandbox")) || captureMainMenuUi;

        if (!startOnMainMenu)
            SpawnDevelopmentSandbox();

        _hud = new Label { Position = new Vector2(16, 48), Visible = false };
        _hud.AddThemeColorOverride("font_color", new Color(1, 1, 1, 0.9f));
        _hud.AddThemeColorOverride("font_outline_color", new Color(0, 0, 0, 0.7f));
        _hud.AddThemeConstantOverride("outline_size", 4);
        var layer = new CanvasLayer();
        layer.AddChild(_hud);
        AddChild(layer);

        bool interactive = captureTheaterUi || captureAirWingUi || captureOpordUi || captureEditorUi || captureMapEditorUi || captureMissionEditorUi || captureMainMenuUi || !hasAutomationArg;
        if (interactive)
        {
            _tacticalHud = new Ui.Tactical.TacticalHud
            {
                Name = "TacticalHud",
                CameraRig = _rig,
                FindNsmLauncher = sh => sh == null || !IsInstanceValid(sh) ? null
                    : Weapons.NsmLauncher.All.FirstOrDefault(l => l != null && IsInstanceValid(l) && l.Ship == sh)
                      ?? sh.GetNodeOrNull<Weapons.NsmLauncher>("NsmLauncher")
                      ?? sh.GetNodeOrNull<Weapons.NsmLauncher>("TomahawkVls")
                      ?? sh.GetChildren().OfType<Weapons.NsmLauncher>().FirstOrDefault(),
            };
            _tacticalHud.ScenarioLaunchRequested += (path, def, mode, preHHourPause) =>
                LaunchScenarioDefinition(def, mode);
            _tacticalHud.MainMenuRequested += OpenPauseMenu;
            AddChild(_tacticalHud);
            WireDebugToolsHooks();
            _tacticalHud.ScenarioEditor.RegenerateMapRequested += RegenerateIslands;
            if (_ships.Count > 0)
                _tacticalHud.SelectOwnShip(_ships[0]);

            BuildMainMenuAndStandaloneEditors();

            if (startOnMainMenu)
                EnterMainMenu();
            else
            {
                _mainMenu?.HideMenu();
                _appMode = AppMode.DevelopmentSandbox;
                _music?.SetAppContext(World.Audio.MusicAppContext.Gameplay);
            }
        }
        if (args.Contains("--fps-jetski"))
        {
            _hud.Visible = false;
            Callable.From(() => { _ = RunJetSkiFps(); }).CallDeferred();
        }
        else if (args.Contains("--capture-jetski"))
        {
            _hud.Visible = false;
            Callable.From(() => { _ = RunJetSkiCapture(); }).CallDeferred();
        }
        else if (args.Contains("--fps-spray"))
        {
            _hud.Visible = false;
            Callable.From(() => { _ = RunSprayFps(); }).CallDeferred();
        }
        else if (args.Contains("--capture-spray"))
        {
            _hud.Visible = false;
            Callable.From(() => { _ = RunSprayCapture(); }).CallDeferred();
        }
        else if (args.Contains("--capture-wake"))
        {
            _hud.Visible = false;
            Callable.From(() => { _ = RunWakeCapture(); }).CallDeferred();
        }
        else if (args.Contains("--tree-clip"))
        {
            Callable.From(() => { _ = RunTreeClip(); }).CallDeferred();
        }
        else if (args.Contains("--capture-terrain"))
        {
            _hud.Visible = false;
            Callable.From(() => { _ = RunTerrainCapture(); }).CallDeferred();
        }
        else if (args.Contains("--fps-lcs2"))
        {
            _hud.Visible = false;
            Callable.From(() => { _ = RunLcs2Fps(); }).CallDeferred();
        }
        else if (args.Contains("--fps-lha"))
        {
            _hud.Visible = false;
            Callable.From(() => { _ = RunLcs2Fps(LhaIndex, "lha"); }).CallDeferred();
        }
        else if (args.Contains("--capture-lha"))
        {
            _hud.Visible = false;
            Callable.From(() => { _ = RunLhaCapture(); }).CallDeferred();
        }
        else if (args.Contains("--fps-yuzhao"))
        {
            _hud.Visible = false;
            Callable.From(() => { _ = RunLcs2Fps(LhaIndex, "yuzhao"); }).CallDeferred();
        }
        else if (args.Contains("--capture-yuzhao"))
        {
            _hud.Visible = false;
            Callable.From(() => { _ = RunYuzhaoCapture(); }).CallDeferred();
        }
        else if (args.Contains("--fps-militia"))
        {
            _hud.Visible = false;
            Callable.From(() => { _ = RunLcs2Fps(Ddg51Index, "militia"); }).CallDeferred();
        }
        else if (args.Contains("--capture-militia"))
        {
            _hud.Visible = false;
            Callable.From(() => { _ = RunMilitiaCapture(); }).CallDeferred();
        }
        else if (args.Contains("--fps-zumwalt"))
        {
            _hud.Visible = false;
            Callable.From(() => { _ = RunLcs2Fps(Ddg51Index, "zumwalt"); }).CallDeferred();
        }
        else if (args.Contains("--capture-zumwalt"))
        {
            _hud.Visible = false;
            Callable.From(() => { _ = RunZumwaltCapture(); }).CallDeferred();
        }
        else if (args.Contains("--fps-shucha"))
        {
            _hud.Visible = false;
            Callable.From(() => { _ = RunLcs2Fps(Ddg51Index, "shucha"); }).CallDeferred();
        }
        else if (args.Contains("--capture-shucha"))
        {
            _hud.Visible = false;
            Callable.From(() => { _ = RunShuchaCapture(); }).CallDeferred();
        }
        else if (args.Contains("--fps-jiangdao"))
        {
            _hud.Visible = false;
            Callable.From(() => { _ = RunLcs2Fps(Ddg51Index, "jiangdao"); }).CallDeferred();
        }
        else if (args.Contains("--capture-jiangdao"))
        {
            _hud.Visible = false;
            Callable.From(() => { _ = RunJiangdaoCapture(); }).CallDeferred();
        }
        else if (args.Contains("--fps-luyang3"))
        {
            _hud.Visible = false;
            Callable.From(() => { _ = RunLcs2Fps(Ddg51Index, "luyang3"); }).CallDeferred();
        }
        else if (args.Contains("--capture-luyang3"))
        {
            _hud.Visible = false;
            Callable.From(() => { _ = RunLuyang3Capture(); }).CallDeferred();
        }
        else if (args.Contains("--fps-renhai"))
        {
            _hud.Visible = false;
            Callable.From(() => { _ = RunLcs2Fps(Ddg51Index, "renhai"); }).CallDeferred();
        }
        else if (args.Contains("--capture-renhai"))
        {
            _hud.Visible = false;
            Callable.From(() => { _ = RunRenhaiCapture(); }).CallDeferred();
        }
        else if (args.Contains("--fps-type054b"))
        {
            _hud.Visible = false;
            Callable.From(() => { _ = RunLcs2Fps(Ddg51Index, "type054b"); }).CallDeferred();
        }
        else if (args.Contains("--capture-type054b"))
        {
            _hud.Visible = false;
            Callable.From(() => { _ = RunType054bCapture(); }).CallDeferred();
        }
        else if (args.Contains("--fps-ddg51"))
        {
            _hud.Visible = false;
            Callable.From(() => { _ = RunLcs2Fps(Ddg51Index, "ddg51"); }).CallDeferred();
        }
        else if (args.Contains("--capture-lm"))
        {
            _hud.Visible = false;
            Callable.From(() => { _ = RunLightMissileCapture(); }).CallDeferred();
        }
        else if (args.Contains("--capture-chaff"))
        {
            _hud.Visible = false;
            Callable.From(() => { _ = RunChaffCapture(); }).CallDeferred();
        }
        else if (args.Contains("--capture-gun"))
        {
            _hud.Visible = false;
            Callable.From(() => { _ = RunGunCapture(); }).CallDeferred();
        }
        else if (args.Contains("--capture-fog"))
        {
            _hud.Visible = false;
            Callable.From(() => { _ = RunFogCapture(); }).CallDeferred();
        }
        else if (args.Contains("--capture-crew"))
        {
            _hud.Visible = false;
            Callable.From(() => { _ = RunCrewCapture(); }).CallDeferred();
        }
        else if (args.Contains("--capture-ram"))
        {
            _hud.Visible = false;
            Callable.From(() => { _ = RunRamCapture(); }).CallDeferred();
        }
        else if (args.Contains("--capture-nsm"))
        {
            _hud.Visible = false;
            Callable.From(() => { _ = RunNsmCapture(); }).CallDeferred();
        }
        else if (args.Contains("--capture-ddg51"))
        {
            _hud.Visible = false;
            Callable.From(() => { _ = RunDdg51Capture(); }).CallDeferred();
        }
        else if (args.Contains("--capture-mounts"))
        {
            _hud.Visible = false;
            Callable.From(() => { _ = RunMountsCapture(); }).CallDeferred();
        }
        else if (args.Contains("--capture-markings"))
        {
            _hud.Visible = false;
            Callable.From(() => { _ = RunMarkingsCapture(); }).CallDeferred();
        }
        else if (args.Contains("--capture-lcs2"))
        {
            _hud.Visible = false;
            Callable.From(() => { _ = RunLcs2Capture(); }).CallDeferred();
        }
        else if (captureTheaterUi)
        {
            _hud.Visible = false;
            Callable.From(() => { _ = RunTheaterMocUiCapture(); }).CallDeferred();
        }
        else if (captureAirWingUi)
        {
            _hud.Visible = false;
            Callable.From(() => { _ = RunAirWingAtoUiCapture(); }).CallDeferred();
        }
        else if (captureOpordUi)
        {
            _hud.Visible = false;
            Callable.From(() => { _ = RunOpordBriefingUiCapture(); }).CallDeferred();
        }
        else if (captureEditorUi)
        {
            _hud.Visible = false;
            Callable.From(() => { _ = RunScenarioEditorUiCapture(); }).CallDeferred();
        }
        else if (captureMapEditorUi)
        {
            _hud.Visible = false;
            Callable.From(() => { _ = RunIslandMapEditorUiCapture(); }).CallDeferred();
        }
        else if (captureMissionEditorUi)
        {
            _hud.Visible = false;
            Callable.From(() => { _ = RunMissionEditorUiCapture(); }).CallDeferred();
        }
        else if (captureMainMenuUi)
        {
            _hud.Visible = false;
            Callable.From(() => { _ = RunMainMenuUiCapture(); }).CallDeferred();
        }
        else if (args.Contains("--capture"))
        {
            _hud.Visible = false;
            Callable.From(() => { _ = RunCapture(); }).CallDeferred();
        }
        else if (args.Contains("--flythrough"))
        {
            _hud.Visible = false;
            _flythrough = true;
        }
        if (args.Contains("--jetski")) Callable.From(StartJetSkiDemo).CallDeferred();
    }

    private void BuildEnvironment()
    {
        var skyMat = new ShaderMaterial { Shader = GD.Load<Shader>("res://world/sky.gdshader") };
        skyMat.SetShaderParameter("cloud_noise", new NoiseTexture2D
        {
            Width = 512, Height = 512, Seamless = true, GenerateMipmaps = true,
            Noise = new FastNoiseLite { Frequency = 0.012f, FractalOctaves = 5 },
        });
        var env = new Environment
        {
            Sky = new Sky { SkyMaterial = skyMat, RadianceSize = Sky.RadianceSizeEnum.Size256 },
            BackgroundMode = Environment.BGMode.Sky,
            AmbientLightSource = Environment.AmbientSource.Sky,
            AmbientLightEnergy = 0.9f,
            ReflectedLightSource = Environment.ReflectionSource.Sky,
            TonemapMode = Environment.ToneMapper.Agx,
            TonemapExposure = 1f,
            GlowEnabled = true,
            GlowIntensity = 0.35f,
            GlowBloom = 0.04f,
            GlowHdrThreshold = 1.2f,
            FogEnabled = true,
            FogMode = Environment.FogModeEnum.Exponential,
            FogLightColor = new Color(0.62f, 0.74f, 0.86f),
            FogDensity = 0.000028f,
            FogAerialPerspective = 0.6f,
            FogSkyAffect = 0f,
            AdjustmentEnabled = true,
            AdjustmentSaturation = 1.08f,
        };
        AddChild(new WorldEnvironment { Environment = env });

        _sun = new DirectionalLight3D
        {
            LightColor = new Color(1f, 0.95f, 0.86f),
            LightEnergy = 1.25f,
            ShadowEnabled = true,
            DirectionalShadowMaxDistance = 4000f,
            RotationDegrees = new Vector3(-38f, -75f, 0f),
        };
        AddChild(_sun);
    }

    public override void _Process(double delta)
    {
        if (_rig == null) return;
        if (_appMode == AppMode.MainMenu)
        {
            if (_menuMontage == null || !_menuMontage.IsRunning)
            {
                _menuOrbitYawDeg = (_menuOrbitYawDeg + (float)delta * 2.8f) % 360f;
                Vector3 focus = GetPrimaryIslandAnchor();
                _rig.SetView(focus, _menuOrbitYawDeg, 2600f, -24f);
            }
        }
        if (_flythrough) UpdateFlythrough((float)delta);
        _wakes.Focus = _rig.Focus;
        _wakes.Coverage = Mathf.Clamp(_rig.Distance * 3f, 1500f, 12000f);
        _wakes.FineCoverage = Mathf.Clamp(_rig.Distance * 2.2f, 120f, 1400f);
        _fpsSamples.Add((float)Engine.GetFramesPerSecond());
        if (_hud.Visible)
            _hud.Text = $"FPS {Engine.GetFramesPerSecond():0}   altitude {(int)_rig.Camera.GlobalPosition.Y} m   fleet {_fleetKnots:0} kn ([ ])   F4 bow splash   F5 fire NSM   F6 {_lm?.Settings?.DisplayName ?? "light missile"} at TEST boat   F7 at ship   F3 debug view\n" +
                $"F9 inbound slow missile   F10 inbound fast missile   F11 target ship defence{RamHud()}{GunHud()}{CrewHud()}{ChaffHud()}\n" +
                "WASD pan · wheel zoom · Q/E or MMB rotate · F1 tuning";
    }

    private int _debugView;

    public override void _UnhandledInput(InputEvent @event)
    {
        if (NavalWargame.Dev.Tuning.TuningScreen.HasKeys) return;   // keys belong to the Tuning screen (F1)
        if (_appMode != AppMode.DevelopmentSandbox) return;
        // F3 cycles the ocean debug view: normal / raw wake texture / final foam.
        if (@event is InputEventKey { Pressed: true, Echo: false, Keycode: Key.F3 })
            SetDebugView((_debugView + 1) % 3);
        // [ and ] order the fleet slower / faster in 2-knot steps; F4 fires a bow splash on the nearest ship.
        if (@event is InputEventKey { Pressed: true } key)
        {
            if (key.Keycode == Key.Bracketright) SetFleetSpeed(_fleetKnots + 2f, false);
            if (key.Keycode == Key.Bracketleft) SetFleetSpeed(_fleetKnots - 2f, false);
            if (key.Keycode == Key.F4 && !key.Echo) NearestShip(_rig.Focus)?.Spray?.Splash(0.8f);
            if (key.Keycode == Key.F5 && !key.Echo) FireNsm(GD.Randf());
            if (key.Keycode == Key.F6 && !key.Echo) FireLightMissile(false);   // light missile salvo at the nearest TEST boat
            if (key.Keycode == Key.F7 && !key.Echo) FireLightMissile(true);    // ... at the target ship
            if (key.Keycode == Key.F8 && !key.Echo) FireGun(key.ShiftPressed);   // 57 mm gun burst at the nearest TEST boat (Shift: target ship)
            if (key.Keycode == Key.F9 && !key.Echo) SpawnInbound(false);
            if (key.Keycode == Key.F10 && !key.Echo) SpawnInbound(true);
            if (key.Keycode == Key.F11 && !key.Echo) ToggleTargetDefence();
            if (key.Keycode == Key.F12 && !key.Echo) ToggleOwnPointDefence();
            if (key.Keycode == Key.M && !key.Echo) { if (key.ShiftPressed) TestBlast(); else FireMgs(); }   // machine guns at the nearest TEST boat (Shift: test blast by the starboard gun)
        }
    }

    private const float Knot = 0.514444f;
    private float _fleetKnots = 21f;

    /// <summary>Orders every ship to a speed (knots). Each ship keeps its relative speed from the spec table.</summary>
    private void SetFleetSpeed(float knots, bool instant)
    {
        _fleetKnots = Mathf.Clamp(knots, 0f, 36f);
        for (int i = 0; i < _ships.Count; i++)
        {
            float rel = ShipSpecs[i][5] / 11f;
            _ships[i].TargetSpeed = _fleetKnots * Knot * rel;
            if (instant) _ships[i].Speed = _ships[i].TargetSpeed;
        }
    }

    private void WireDebugToolsHooks()
    {
        if (_tacticalHud?.DebugTools == null) return;
        var h = _tacticalHud.DebugTools.Hooks;
        h.AdjustFleetSpeedKnots = delta => SetFleetSpeed(_fleetKnots + delta, false);
        h.GetFleetSpeedKnots = () => _fleetKnots;
        h.SpawnInboundSlow = () => SpawnInbound(false);
        h.SpawnInboundFast = () => SpawnInbound(true);
        h.ToggleTargetDefence = ToggleTargetDefence;
        h.ToggleOwnPointDefence = ToggleOwnPointDefence;
        h.FireNsm = () => FireNsm(GD.Randf());
        h.FireLightMissileBoat = () => FireLightMissile(false);
        h.FireLightMissileShip = () => FireLightMissile(true);
        h.FireGunBoat = () => FireGun(false);
        h.FireGunShip = () => FireGun(true);
        h.FireMachineGuns = FireMgs;
        h.TriggerTestBlast = () => TestBlast();
        h.SetOceanDebugView = idx => SetDebugView(Mathf.Clamp(idx, 0, 2));
        h.TriggerBowSplash = () => NearestShip(_rig.Focus)?.Spray?.Splash(0.8f);
        h.SetLegacyTelemetryVisible = on => { if (_hud != null) _hud.Visible = on; };
        h.GetLegacyTelemetryVisible = () => _hud?.Visible == true;
    }

    private Ship NearestShip(Vector3 p)
    {
        Ship best = null;
        float bd = float.MaxValue;
        foreach (Ship s in _ships)
        {
            float d = s.GlobalPosition.DistanceSquaredTo(p);
            if (d < bd) { bd = d; best = s; }
        }
        return best;
    }

    /// <summary>Frame time with spray on vs off (A/B/A) at a close and an RTS view, fleet at flank speed.</summary>
    private async Task RunSprayFps()
    {
        SetFleetSpeed(34f, true);
        await WaitSeconds(4f);
        var views = new (string name, Vector3 focus, float yaw, float dist, float pitch)[]
        {
            ("close", _ships[0].GlobalPosition - _ships[0].Forward * 80f, -37f, 260f, -16f),
            ("rts", new Vector3(-250, 0, 40), -37f, 1300f, -30f),
        };
        foreach (var v in views)
        {
            var ms = new List<string>();
            foreach (bool on in new[] { true, false, true })
            {
                foreach (Ship s in _ships)
                {
                    if (s.Spray == null) continue;
                    s.Spray.Visible = on;
                    s.Spray.ProcessMode = on ? ProcessModeEnum.Inherit : ProcessModeEnum.Disabled;
                }
                _rig.SetView(v.focus, v.yaw, v.dist, v.pitch);
                await WaitSeconds(1f);
                ulong f0 = (ulong)Engine.GetFramesDrawn(), t0 = Time.GetTicksUsec();
                await WaitSeconds(4f);
                double frameMs = (Time.GetTicksUsec() - t0) / 1000.0 / ((ulong)Engine.GetFramesDrawn() - f0);
                ms.Add($"{(on ? "on" : "off")} {frameMs:0.000} ms");
            }
            GD.Print($"fps-spray {v.name}: {string.Join(", ", ms)}");
            // Wake detail in the ocean shader (warp, ripple normals, islands) on/off/on, plus CPU time.
            var wd = new List<string>();
            foreach (bool on in new[] { true, false, true })
            {
                _ocean.Material.SetShaderParameter("wake_detail", on);
                await WaitSeconds(1f);
                ulong f0 = (ulong)Engine.GetFramesDrawn(), t0 = Time.GetTicksUsec();
                double proc = 0; int n = 0;
                while (Time.GetTicksUsec() - t0 < 4_000_000)
                {
                    await WaitFrames(1);
                    proc += Performance.GetMonitor(Performance.Monitor.TimeProcess) * 1000.0; n++;
                }
                double frameMs = (Time.GetTicksUsec() - t0) / 1000.0 / ((ulong)Engine.GetFramesDrawn() - f0);
                wd.Add($"{(on ? "on" : "off")} {frameMs:0.000} ms (cpu process {proc / n:0.00} ms)");
            }
            GD.Print($"wake-detail {v.name}: {string.Join(", ", wd)}");
        }
        GameQuit.Request(GetTree());
    }

    private async Task RunSprayCapture()
    {
        string[] args = OS.GetCmdlineUserArgs();
        string tag = args.Length > 1 ? args[^1] : "s1";
        // Stem plunge statistics at the default speed, to check the bow trigger against the real sea.
        float maxVp = 0f, maxImm = 0f, minW = 99f, maxW = -99f;
        await WaitSeconds(3f); // settle buoyancy and readback before measuring
        foreach (Ship s in _ships) s.Spray?.ResetCount();
        ulong statT0 = Time.GetTicksMsec();
        while (Time.GetTicksMsec() - statT0 < 8000)
        {
            await WaitFrames(1);
            foreach (Ship s in _ships) { maxVp = Mathf.Max(maxVp, s.StemPlungeSpeed); maxImm = Mathf.Max(maxImm, s.StemImmersion); minW = Mathf.Min(minW, s.StemWater); maxW = Mathf.Max(maxW, s.StemWater); }
        }
        int natural = 0;
        foreach (Ship s in _ships) natural += s.Spray?.SplashCount ?? 0;
        GD.Print($"stem stats over 8 s at 21 kn: max plunge {maxVp:0.00} m/s, max immersion {maxImm:0.00} m, natural splashes {natural}; stem water range {minW:0.00}..{maxW:0.00} m");

        Ship s0 = _ships[0];
        float yawBehind = Mathf.RadToDeg(Mathf.Atan2(-s0.Forward.X, -s0.Forward.Z));
        await Shot($"{tag}_01_stern_21kn", s0.GlobalPosition - s0.Forward * 70f, yawBehind + 35f, 160f, -14f);

        // Flank speed: rooster tail.
        SetFleetSpeed(34f, true);
        await WaitSeconds(7f); // rooster intensity eases in with a 1.5 s time constant
        GD.Print($"rooster R ship0 {s0.Spray.Rooster:0.00} at {s0.Speed / Knot:0.0} kn; v {s0.Speed:0.00} target {s0.TargetSpeed:0.00} smooth {Mathf.SmoothStep(11f, 17f, s0.Speed):0.00} L {s0.Length}");
        // Wake texture encoding: write known flat values and read them back.
        Vector3 cal0 = _rig.Focus + new Vector3(-400f, 0f, 400f);
        float[] calVals = { 0.1f, 0.25f, 0.5f, 0.75f };
        for (int i = 0; i < calVals.Length; i++)
            _wakes.Calibration.Add((cal0 + new Vector3(i * 60f, 0f, 0f), new Color(calVals[i], 0f, calVals[i])));
        await WaitFrames(3);
        Image wakeImg = _wakes.Texture.GetImage();
        for (int i = 0; i < calVals.Length; i++)
        {
            Vector3 cp = cal0 + new Vector3(i * 60f, 0f, 0f);
            int cx = (int)((cp.X - _wakes.Rect.X) / _wakes.Rect.Z * wakeImg.GetWidth());
            int cy = (int)((cp.Z - _wakes.Rect.Y) / _wakes.Rect.W * wakeImg.GetHeight());
            GD.Print($"calibration wrote {calVals[i]:0.00} read {wakeImg.GetPixel(cx, cy)} format {wakeImg.GetFormat()}");
        }
        _wakes.Calibration.Clear();
        ShipSpray.Atlas.GetImage().SavePng("res://captures/" + tag + "_atlas.png");
        Vector3 hc = s0.GlobalPosition - s0.Forward * (s0.Length * 0.5f + s0.Length * 0.12f);
        Vector4 rect = _wakes.Rect;
        int px = (int)((hc.X - rect.X) / rect.Z * wakeImg.GetWidth());
        int py = (int)((hc.Z - rect.Y) / rect.W * wakeImg.GetHeight());
        float R = Mathf.Min(s0.Spray.Rooster, 1f);
        GD.Print($"wake texel at hump: {wakeImg.GetPixel(px, py)} (written B linear {(1f + 4f * R) * R / WakeSystem.HumpScale:0.000})");
        await Shot($"{tag}_02_stern_34kn", s0.GlobalPosition - s0.Forward * 70f, yawBehind + 35f, 160f, -14f);
        await Shot($"{tag}_03_stern_34kn_side", s0.GlobalPosition - s0.Forward * 90f, yawBehind + 90f, 200f, -8f);
        await Shot($"{tag}_04_fleet_34kn", new Vector3(-250, 0, 40), -37f, 1300f, -30f);

        // Bow splash sequence on a frigate, seen from ahead-quarter.
        Ship s2 = _ships[2];
        float yawAhead = Mathf.RadToDeg(Mathf.Atan2(s2.Forward.X, s2.Forward.Z));
        _rig.SetView(s2.GlobalPosition + s2.Forward * 50f, yawAhead + 50f, 190f, -10f);
        await WaitFrames(4);
        s2.Spray.Splash(1f);
        int k = 0;
        float waited = 0f;
        foreach (float at in new[] { 0.15f, 0.4f, 0.8f, 1.5f })
        {
            await WaitSeconds(at - waited);
            waited = at;
            _rig.SetView(s2.GlobalPosition + s2.Forward * 50f, yawAhead + 50f, 190f, -10f);
            await Shot($"{tag}_05_bow_{k++}", s2.GlobalPosition + s2.Forward * 50f, yawAhead + 50f, 190f, -10f);
        }
        s2.Spray.Splash(1f);
        await WaitFrames(20);
        await Shot($"{tag}_06_bow_300m", s2.GlobalPosition + s2.Forward * 30f, yawAhead + 70f, 300f, -16f);
        natural = 0;
        foreach (Ship s in _ships) natural += s.Spray?.SplashCount ?? 0;
        GD.Print($"splash events total {natural}; fps avg {_fpsSamples.Average():0.0}");
        GameQuit.Request(GetTree());
    }

    private void SetDebugView(int mode)
    {
        _debugView = mode;
        _ocean.Material.SetShaderParameter("debug_view", mode);
    }

    // --- scripted camera flight for trailers and look reviews ------------------------------------

    private (float time, Vector3 focus, float yaw, float dist, float pitch)[] FlyKeys()
    {
        Ship s0 = _ships[0];
        Vector3 f = s0.Forward;
        Vector2 coast = _islands.CoastNear(new Vector2(300, -1300));
        return new[]
        {
            (0f, s0.GlobalPosition - f * 60f, Mathf.RadToDeg(Mathf.Atan2(-f.X, -f.Z)) + 30f, 170f, -12f),
            (6f, new Vector3(-250, 0, 40), -37f, 1300f, -30f),
            (11.5f, new Vector3(coast.X, 0, coast.Y), -60f, 450f, -24f),
            (16.5f, new Vector3(0, 0, -400), -30f, 9000f, -60f),
            (FlyDuration, new Vector3(0, 0, -400), -10f, 11000f, -64f),
        };
    }

    private void UpdateFlythrough(float delta)
    {
        _flyTime += delta;
        var keys = FlyKeys();
        int i = 0;
        while (i < keys.Length - 2 && _flyTime > keys[i + 1].time) i++;
        var a = keys[i];
        var b = keys[i + 1];
        float t = Mathf.Clamp((_flyTime - a.time) / (b.time - a.time), 0f, 1f);
        t = t * t * (3f - 2f * t);
        Vector3 focus = a.focus.Lerp(b.focus, t);
        float yaw = Mathf.RadToDeg(Mathf.LerpAngle(Mathf.DegToRad(a.yaw), Mathf.DegToRad(b.yaw), t));
        float dist = Mathf.Exp(Mathf.Lerp(Mathf.Log(a.dist), Mathf.Log(b.dist), t));
        _rig.SetView(focus, yaw, dist, Mathf.Lerp(a.pitch, b.pitch, t));
        if (_flyTime >= FlyDuration) GameQuit.Request(GetTree());
    }

    // --- scripted screenshots -------------------------------------------------------------------

    private async Task WaitFrames(int n)
    {
        for (int i = 0; i < n; i++)
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    private async Task WaitSeconds(float s) =>
        await ToSignal(GetTree().CreateTimer(s), SceneTreeTimer.SignalName.Timeout);

    private async Task Shot(string name, Vector3 focus, float yaw, float dist, float pitch = float.NaN)
    {
        _rig.SetView(focus, yaw, dist, pitch);
        await WaitFrames(8);
        Image img = GetViewport().GetTexture().GetImage();
        string path = $"res://captures/{name}.png";
        img.SavePng(path);
        GD.Print("captured ", ProjectSettings.GlobalizePath(path));
        if (System.Environment.GetEnvironmentVariable("TERRAIN_FPS") == "1" && _islands != null) await TerrainFps(name);
    }

    /// <summary>Frame time at the current view with everything on, trees hidden, all land hidden, then on again.</summary>
    private async Task TerrainFps(string name)
    {
        var res = new List<string>();
        foreach (var (label, land, trees, models, imps) in new[]
        {
            ("on", true, true, true, true), ("no-models", true, true, false, true), ("no-impostors", true, true, true, false),
            ("no-trees", true, false, true, true), ("no-land", false, false, true, true), ("on", true, true, true, true),
        })
        {
            _islands.Visible = land;
            if (_islands.Forest != null)
            {
                _islands.Forest.Visible = trees;
                _islands.Forest.SetParts(models, imps);
            }
            await WaitSeconds(1f);
            ulong f0 = (ulong)Engine.GetFramesDrawn(), t0 = Time.GetTicksUsec();
            await WaitSeconds(3f);
            double ms = (Time.GetTicksUsec() - t0) / 1000.0 / ((ulong)Engine.GetFramesDrawn() - f0);
            res.Add($"{label} {ms:0.00} ms");
        }
        GD.Print($"terrain-fps {name}: {string.Join(", ", res)} (adapter: {RenderingServer.GetVideoAdapterName()})");
    }

    /// <summary>Close and overhead views of one ship's wake, each in normal, raw-wake and foam debug views.</summary>
    private async Task RunWakeCapture()
    {
        await WaitFrames(30);
        string[] args = OS.GetCmdlineUserArgs();
        string tag = args.Length > 1 ? args[^1] : "w1";
        // Value distribution of the foam pattern texture (the wake thresholds depend on it).
        if (_ocean.Material.GetShaderParameter("foam_pattern").AsGodotObject() is Texture2D ft && ft.GetImage() is Image fi)
        {
            var vals = new List<float>();
            for (int y = 0; y < fi.GetHeight(); y += 4)
                for (int x = 0; x < fi.GetWidth(); x += 4)
                    vals.Add(fi.GetPixel(x, y).R);
            vals.Sort();
            float P(float q) => vals[(int)(q * (vals.Count - 1))];
            GD.Print($"foam_pattern percentiles: p10 {P(0.1f):0.00} p25 {P(0.25f):0.00} p50 {P(0.5f):0.00} p75 {P(0.75f):0.00} p90 {P(0.9f):0.00} mean {vals.Average():0.00}");
        }
        Ship s0 = _ships[0];
        float yawBehind = Mathf.RadToDeg(Mathf.Atan2(-s0.Forward.X, -s0.Forward.Z));
        for (int mode = 0; mode < 3; mode++)
        {
            SetDebugView(mode);
            await Shot($"{tag}_m{mode}_a_close", s0.GlobalPosition - s0.Forward * 180f, yawBehind + 25f, 260f, -22f);
            await Shot($"{tag}_m{mode}_b_top", s0.GlobalPosition - s0.Forward * 300f, yawBehind, 900f, -85f);
            // Same framing as Takeru's reference photo: from ahead on the starboard quarter, looking down ~40 deg.
            float yawRef = Mathf.RadToDeg(Mathf.Atan2(s0.Forward.X, s0.Forward.Z)) - 60f;
            await Shot($"{tag}_m{mode}_c_ref", s0.GlobalPosition - s0.Forward * 20f, yawRef, 230f, -40f);
        }
        SetDebugView(0);
        GameQuit.Request(GetTree());
    }

    private async Task RunCapture()
    {
        await WaitFrames(30); // let the foam field and readback settle
        string[] args = OS.GetCmdlineUserArgs();
        string tag = args.Length > 1 ? args[^1] : "r1";
        await Shot($"{tag}_01_fleet_rts", new Vector3(-250, 0, 40), -37f, 1300f, -30f);
        Ship s0 = _ships[0];
        Vector3 behind = s0.GlobalPosition - s0.Forward * 110f;
        await Shot($"{tag}_02_close_wake", behind, Mathf.RadToDeg(Mathf.Atan2(-s0.Forward.X, -s0.Forward.Z)) + 25f, 220f, -18f);
        Vector2 coast = _islands.CoastNear(new Vector2(300, -1300));
        await Shot($"{tag}_03_shoreline", new Vector3(coast.X, 0, coast.Y), -60f, 420f, -28f);
        await Shot($"{tag}_04_strategic", new Vector3(0, 0, -400), -30f, 9000f, -60f);
        Ship s2 = _ships[2];
        await Shot($"{tag}_05_low_bow", s2.GlobalPosition + s2.Forward * 40f,
            Mathf.RadToDeg(Mathf.Atan2(s2.Forward.X, s2.Forward.Z)) + 40f, 320f, -5f);
        float avg = _fpsSamples.Count > 0 ? _fpsSamples.Average() : 0f;
        GD.Print($"fps avg {avg:0.0} over {_fpsSamples.Count} frames (adapter: {RenderingServer.GetVideoAdapterName()})");
        GameQuit.Request(GetTree());
    }

    /// <summary>Tree sway clip: hold a low view over a wood edge for 6 s at the game wind (7.5 m/s),
    /// then 6 s at a 15 m/s gale. Record with `--write-movie clip.avi --fixed-fps 30 -- --tree-clip`.</summary>
    private async Task RunTreeClip()
    {
        await WaitFrames(20);
        // View over the densest wood from 200 m, high enough (100 m up) to clear uphill canopy.
        Vector3 wood = _islands.Forest?.DensestWood() ?? Vector3.Zero;
        _rig.SetView(wood, 40f, 200f, -30f);
        await WaitSeconds(6f);
        Wind.Speed = 15f;
        _islands.Forest?.ApplyWind();
        await WaitSeconds(6f);
        GameQuit.Request(GetTree());
    }

    private static float YawTo(Vector3 dir) => Mathf.RadToDeg(Mathf.Atan2(dir.X, dir.Z));

    /// <summary>Frame time with the LCS 2 model shown, hidden, shown again, at a close and an RTS view (one run, A/B/A).</summary>
    private async Task RunLcs2Fps(int index = -1, string label = "lcs2")
    {
        await WaitSeconds(3f);
        Ship s = _ships[index < 0 ? Lcs2Index : index];
        Vector3 f = s.Forward, r = f.Cross(Vector3.Up).Normalized();
        var views = new (string name, float dist, float pitch)[] { ("close", 200f, -25f), ("rts", 650f, float.NaN), ("far", 2200f, float.NaN) };
        foreach (var v in views)
        {
            var ms = new List<string>();
            foreach (bool on in new[] { true, false, true })
            {
                s.Rig.Model.Visible = on;
                s.Rig.ProcessMode = on ? ProcessModeEnum.Inherit : ProcessModeEnum.Disabled;
                _rig.SetView(s.GlobalPosition, YawTo(-f - r * 0.8f), v.dist, v.pitch);
                await WaitSeconds(1.5f);
                ulong f0 = (ulong)Engine.GetFramesDrawn(), t0 = Time.GetTicksUsec();
                double cpu = 0; int n = 0;
                while (Time.GetTicksUsec() - t0 < 3_000_000)
                {
                    await WaitFrames(1);
                    cpu += Performance.GetMonitor(Performance.Monitor.TimeProcess); n++;
                }
                double frame = (Time.GetTicksUsec() - t0) / 1000.0 / ((ulong)Engine.GetFramesDrawn() - f0);
                ms.Add($"{(on ? "on" : "off")} {frame:0.00} ms (cpu {cpu / n * 1000:0.00})");
            }
            GD.Print($"{label}-fps {v.name}: {string.Join(", ", ms)}");
        }
        GD.Print($"adapter: {RenderingServer.GetVideoAdapterName()}");
        GameQuit.Request(GetTree());
    }

    /// <summary>LCS 2 model review: reference-matched views, weapons slewed, far LOD. SHOTS env filters by letter.</summary>
    /// <summary>DDG-51 look shots: the reference photo angles (ref1 starboard bow quarter, ref2 port stern quarter,
    /// ref3 foredeck from the starboard bridge wing), RTS heights, far LOD, mounts trained, hangar doors open.
    /// SHOTS=abc picks shots; the last argument is the tag.</summary>
    private async Task RunDdg51Capture()
    {
        await WaitFrames(30);
        string[] args = OS.GetCmdlineUserArgs();
        string tag = args.Length > 1 ? args[^1] : "d1";
        string only = System.Environment.GetEnvironmentVariable("SHOTS") ?? "";
        bool Want(string k) => only == "" || only.Contains(k);
        Ship s = _ships[Ddg51Index];
        ModelRig rig = s.Rig;
        foreach (var m in rig.Mounts.Values) GD.Print($"mount {m.Name}: train={(m.Train != null)} elev={(m.Elev != null)}");
        Vector3 f = s.Forward, r = f.Cross(Vector3.Up).Normalized();
        Vector3 C() => s.GlobalPosition;
        if (Want("a")) await Shot($"{tag}_a_ref1_bowquarter", C() + Vector3.Up * 10f, YawTo(-f * 0.75f - r), 235f, -11f);
        if (Want("b")) await Shot($"{tag}_b_ref2_sternquarter", C() - f * 35f + Vector3.Up * 14f, YawTo(f + r * 0.42f), 150f, -3f);
        if (Want("c"))
        {
            Vector3 cam = C() + f * 27f + r * 8.6f + Vector3.Up * 19f, foc = C() + f * 50f + Vector3.Up * 8.5f;
            Vector3 d = foc - cam;
            await Shot($"{tag}_c_ref3_foredeck", foc, YawTo(new Vector3(d.X, 0, d.Z)), d.Length(), -Mathf.RadToDeg(Mathf.Asin(-d.Y / d.Length())));
        }
        if (Want("d")) await Shot($"{tag}_d_rts300", C(), YawTo(-f - r * 0.8f), 420f);
        if (Want("e")) await Shot($"{tag}_e_rts600", C(), YawTo(f * 0.4f - r), 800f);
        if (Want("f")) await Shot($"{tag}_f_top", C(), YawTo(-f), 330f, -86f);
        if (Want("g")) await Shot($"{tag}_g_far", C(), YawTo(-f - r * 0.8f), 2300f);
        if (Want("h")) await Shot($"{tag}_h_bridge_spy", C() + f * 25f + Vector3.Up * 15f, YawTo(-f * 0.6f - r), 55f, -12f);
        if (Want("i")) await Shot($"{tag}_i_mast_stacks", C() + f * 5f + Vector3.Up * 24f, YawTo(-f * 0.2f + r), 60f, -14f);
        if (Want("j")) await Shot($"{tag}_j_hangars", C() - f * 55f + Vector3.Up * 7f, YawTo(f + r * 0.25f), 45f, -14f);
        if (Want("k"))
        {
            rig.SetMount("Mk45", 0.08f, 0.4f, true); rig.SetMount("CIWS_Aft", 0.12f, 0.5f, true); rig.SetMount("CIWS_Fwd", 0.9f, 0.3f, true);
            rig.SetMount("SPG62_Fwd", 0.15f, 0.3f, true); rig.SetMount("SPG62_Aft_P", 0.1f, 0.3f, true); rig.SetMount("SPG62_Aft_S", 0.9f, 0.3f, true);
            rig.SetMount("Mk38_S", 0.05f, 0.3f, true); rig.SetMount("Torpedo_S", 0.1f, 0f, true);
            rig.SetDeploy("Hangar", 1f, true);
            await Shot($"{tag}_k_trained", C() + Vector3.Up * 8f, YawTo(-f * 0.3f - r), 170f, -24f);
            await Shot($"{tag}_k2_hangars_open", C() - f * 55f + Vector3.Up * 7f, YawTo(f + r * 0.25f), 45f, -14f);
            foreach (var m in rig.Mounts.Keys) rig.SetMount(m, 0f, 0f, true);
            rig.SetDeploy("Hangar", 0f, true);
        }
        if (Want("l")) await Shot($"{tag}_l_gun_vls", C() + f * 50f + Vector3.Up * 8f, YawTo(-f * 0.5f + r), 28f, -25f);
        if (Want("m")) await Shot($"{tag}_m_midships_boats", C() - f * 14f + Vector3.Up * 8f, YawTo(-r), 40f, -15f);
        // Takeru's DDG-81 model renders: starboard stern quarter (ref6) and high starboard overhead (ref9)
        if (Want("n")) await Shot($"{tag}_n_ref6_sternquarter_stbd", C() - f * 15f + Vector3.Up * 10f, YawTo(f * 0.75f - r * 0.6f), 170f, -24f);
        if (Want("o")) await Shot($"{tag}_o_ref9_overhead_stbd", C() - f * 8f + Vector3.Up * 6f, YawTo(-r), 200f, -42f);
        GameQuit.Request(GetTree());
    }

    /// <summary>Type 054B look shots (tools/blender/type054b): Takeru's reference angles (ref1 starboard bow quarter,
    /// ref2 port stern quarter, ref4 high starboard overhead), RTS heights, far LOD, close-ups, then every mount
    /// trained, VLS lids, hangar, boat bay, torpedo and VDS doors open. SHOTS=abc picks shots; the last argument is the tag.</summary>
    private async Task RunType054bCapture()
    {
        await WaitFrames(30);
        string[] args = OS.GetCmdlineUserArgs();
        string tag = args.Length > 1 ? args[^1] : "t1";
        string only = System.Environment.GetEnvironmentVariable("SHOTS") ?? "";
        bool Want(string k) => only == "" || only.Contains(k);
        Ship s = _ships[Ddg51Index];
        ModelRig rig = s.Rig;
        foreach (var m in rig.Mounts.Values) GD.Print($"mount {m.Name}: train={(m.Train != null)} elev={(m.Elev != null)}");
        foreach (var g in rig.DeployGroups) GD.Print($"deploy group {g}");
        Vector3 f = s.Forward, r = f.Cross(Vector3.Up).Normalized();
        Vector3 C() => s.GlobalPosition;
        if (Want("a")) await Shot($"{tag}_a_ref1_bowquarter", C() + f * 5f + Vector3.Up * 8f, YawTo(-f * 0.8f - r), 190f, -16f);
        if (Want("b")) await Shot($"{tag}_b_ref2_sternquarter", C() - f * 35f + Vector3.Up * 8f, YawTo(f * 0.9f + r * 0.5f), 150f, -16f);
        if (Want("c")) await Shot($"{tag}_c_ref4_overhead", C(), YawTo(-f * 0.85f - r * 0.6f), 210f, -36f);
        if (Want("d")) await Shot($"{tag}_d_rts300", C(), YawTo(-f - r * 0.8f), 420f);
        if (Want("e")) await Shot($"{tag}_e_rts600", C(), YawTo(f * 0.4f - r), 800f);
        if (Want("f")) await Shot($"{tag}_f_top", C(), YawTo(-f), 320f, -86f);
        if (Want("g")) await Shot($"{tag}_g_far", C(), YawTo(-f - r * 0.8f), 2300f);
        if (Want("h")) await Shot($"{tag}_h_foredeck", C() + f * 40f + Vector3.Up * 8f, YawTo(-f * 0.7f - r), 45f, -24f);
        if (Want("i")) await Shot($"{tag}_i_bridge_mast", C() + f * 8f + Vector3.Up * 18f, YawTo(-f * 0.5f - r), 55f, -10f);
        if (Want("j")) await Shot($"{tag}_j_well_stack", C() - f * 15f + Vector3.Up * 10f, YawTo(-r * 0.9f + f * 0.3f), 50f, -30f);
        if (Want("k")) await Shot($"{tag}_k_hangar", C() - f * 55f + Vector3.Up * 8f, YawTo(f + r * 0.3f), 40f, -16f);
        if (Want("l"))
        {
            rig.SetMount("Gun100", 0.1f, 0.4f, true); rig.SetMount("CIWS", 0.9f, 0.5f, true); rig.SetMount("HHQ10", 0.12f, 0.4f, true);
            rig.SetMount("Decoy_S", 0.05f, 1f, true); rig.SetMount("Decoy_P", 0.95f, 1f, true); rig.SetMount("Director_Fwd", 0.08f, 0.3f, true);
            rig.SetMount("CIWS_Radar", 0f, 0.5f, true); rig.SetMount("CIWS_EO", 0f, 0.5f, true);
            foreach (var g in new[] { "VLS", "Hangar", "BoatBay", "Torpedo", "VDS" }) rig.SetDeploy(g, 1f, true);
            await Shot($"{tag}_l_trained_open", C() + f * 10f + Vector3.Up * 8f, YawTo(-f * 0.5f - r), 160f, -26f);
            await Shot($"{tag}_l2_vls_open", C() + f * 39f + Vector3.Up * 7f, YawTo(-f * 0.6f - r * 0.5f), 22f, -40f);
            await Shot($"{tag}_l3_aft_open", C() - f * 45f + Vector3.Up * 8f, YawTo(f * 0.6f + r), 45f, -20f);
            foreach (var m in rig.Mounts.Keys) rig.SetMount(m, 0f, 0f, true);
            foreach (var g in new[] { "VLS", "Hangar", "BoatBay", "Torpedo", "VDS" }) rig.SetDeploy(g, 0f, true);
        }
        if (Want("m"))   // 100 mm gun cradle in its slot: level, mid and full elevation (gun train axis at +49 m)
        {
            Vector3 g = C() + f * 48f + Vector3.Up * 8.5f;   // RtsCamera eases Focus.Y back to 0, so frame from above
            for (int k = 0; k < 3; k++)
            {
                float e = new[] { 0.035f, 0.55f, 1f }[k];
                rig.SetMount("Gun100", 0f, e, true);
                await Shot($"{tag}_m{k}_gun_elev", g, YawTo(f * 0.7f + r * 0.7f), 26f, -28f);   // front quarter, so the slot faces the camera
            }
            rig.SetMount("Gun100", 0f, 0f, true);
        }
        GameQuit.Request(GetTree());
    }

    private async Task RunLcs2Capture()
    {
        await WaitFrames(30);
        string[] args = OS.GetCmdlineUserArgs();
        string tag = args.Length > 1 ? args[^1] : "l1";
        string only = System.Environment.GetEnvironmentVariable("SHOTS") ?? "";
        bool Want(string k) => only == "" || only.Contains(k);
        Ship s = _ships[Lcs2Index];
        ModelRig rig = s.Rig;
        foreach (var m in rig.Mounts.Values) GD.Print($"mount {m.Name}: train={(m.Train != null)} elev={(m.Elev != null)}");
        ModelRig.DumpMaterials(rig.Model);
        Vector3 f = s.Forward, r = f.Cross(Vector3.Up).Normalized();
        Vector3 c = s.GlobalPosition;
        if (Want("a")) await Shot($"{tag}_a_rts", c, YawTo(-f - r * 0.8f), 650f);
        if (Want("b")) await Shot($"{tag}_b_bowquarter", c, YawTo(f - r * 0.9f), 240f, -33f);
        if (Want("c")) await Shot($"{tag}_c_frombow", c + f * 10f, YawTo(f + r * 0.05f), 125f, -40f);
        if (Want("d")) await Shot($"{tag}_d_stern", c - f * 20f, YawTo(-f + r * 0.08f), 150f, -10f);
        if (Want("e")) await Shot($"{tag}_e_top", c, YawTo(-f), 280f, -86f);
        if (Want("f"))
        {
            rig.SetMount("Mk110", 0.12f, 0.3f, true);
            rig.SetMount("SeaRAM", 0.1f, 0.35f, true);
            rig.SetDeploy(1f, true);
            rig.SetDeploy("NSM", 1f, true); rig.SetDeploy("SeaRAM", 1f, true); rig.SetDeploy("Hangar", 1f, true);
            await Shot($"{tag}_f_weapons", c + f * 20f, YawTo(f + r * 0.9f), 110f, -30f);
            rig.SetMount("Mk110", 0f, 0f, true);
            rig.SetMount("SeaRAM", 0f, 0f, true); rig.SetDeploy(0f, true);
            foreach (string g in rig.DeployGroups) rig.SetDeploy(g, 0f, true);
        }
        if (Want("g")) await Shot($"{tag}_g_far", c, YawTo(-f - r * 0.8f), 2200f);
        if (Want("h")) await Shot($"{tag}_h_smoke", c + f * 5f, YawTo(-f * 0.3f + r), 170f, -22f);
        if (Want("i")) await Shot($"{tag}_i_bow_anchor", s.GlobalPosition + f * 63f + Vector3.Up * 5f, YawTo(f + r * 0.8f), 16f, -12f);
        if (Want("j")) await Shot($"{tag}_j_mast", s.GlobalPosition - f * 12f + Vector3.Up * 20f, YawTo(-f + r * 0.4f), 45f, -12f);
        if (Want("k")) await Shot($"{tag}_k_foredeck", s.GlobalPosition + f * 25f + Vector3.Up * 8f, YawTo(f + r * 0.15f), 50f, -38f);
        if (Want("o")) await Shot($"{tag}_o_gun_close", s.GlobalPosition + f * 30f + Vector3.Up * 8.5f, YawTo(f + r * 0.35f + Vector3.Up * 0.2f), 9f, -14f);
        if (Want("p")) await Shot($"{tag}_p_chaff", s.GlobalPosition - f * 12.6f + r * 13.4f + Vector3.Up * 9.8f, YawTo(r + f * 0.6f), 6f, -22f);
        if (Want("q")) await Shot($"{tag}_q_gun_port", s.GlobalPosition + f * 31.6f + Vector3.Up * 8.4f, YawTo(f * 0.55f - r), 7f, -4f);
        if (Want("r"))
        {
            foreach (float e in new[] { 0.4f, 0.8f, 1f })
            {
                rig.SetMount("Mk110", 0f, e, true);
                await Shot($"{tag}_r_gun_elev{(int)(e * 100)}", s.GlobalPosition + f * 31.6f + Vector3.Up * 8.4f, YawTo(f * 0.55f - r), 7f, -4f);
                await Shot($"{tag}_r_gun_front{(int)(e * 100)}", s.GlobalPosition + f * 30f + Vector3.Up * 8.5f, YawTo(f + r * 0.35f + Vector3.Up * 0.2f), 9f, -14f);
            }
            rig.SetMount("Mk110", 0f, 0f, true);
        }
        if (Want("l"))
        {
            rig.SetDeploy("NSM", 1f, true); rig.SetDeploy(1f, true);
            await Shot($"{tag}_l_open_cells", s.GlobalPosition + f * 22f + Vector3.Up * 8f, YawTo(f - r * 0.6f), 22f, -30f);
            rig.SetDeploy("Hangar", 1f, true);
            await Shot($"{tag}_m_hangar_open", s.GlobalPosition - f * 30f + Vector3.Up * 10f, YawTo(-f + r * 0.2f), 40f, -8f);
            rig.SetDeploy("SeaRAM", 1f, true);
            rig.SetMount("Mk110", 0f, 0.05f, true);
            await Shot($"{tag}_n_muzzle_searam", s.GlobalPosition + f * 34.7f + Vector3.Up * 8.8f, YawTo(f + r * 0.15f), 6f, -4f);
            foreach (string g in rig.DeployGroups) rig.SetDeploy(g, 0f, true);
            rig.SetDeploy(0f, true); rig.SetMount("Mk110", 0f, 0f, true);
        }
        GameQuit.Request(GetTree());
    }

    /// <summary>Landmass look review: strategic, RTS, coast, deck-level and road views.</summary>
    private async Task RunTerrainCapture()
    {
        await WaitFrames(20);
        string[] args = OS.GetCmdlineUserArgs();
        string tag = args.Length > 1 ? args[^1] : "t1";
        string only = System.Environment.GetEnvironmentVariable("SHOTS") ?? "";
        bool Want(string k) => only == "" || System.Array.IndexOf(only.Split(','), k) >= 0;
        // TDEBUG="3,4,5": repeat the chosen shots in each terrain debug view (see terrain.gdshader).
        string dbg = System.Environment.GetEnvironmentVariable("TDEBUG") ?? "";
        if (dbg != "")
        {
            string baseTag = tag;
            foreach (string m in ("0," + dbg).Split(','))
            {
                _islands.Material.SetShaderParameter("debug_view", int.Parse(m));
                tag = $"{baseTag}_d{m}";
                await TerrainShots(tag, Want);
            }
            GameQuit.Request(GetTree());
            return;
        }
        await TerrainShots(tag, Want);
        GameQuit.Request(GetTree());
    }

    private async Task TerrainShots(string tag, System.Func<string, bool> Want)
    {
        TerrainGenerator g = _islands.Gen;
        Vector2 P(string site) => g.Sites.Find(x => x.Name == site)?.Pos ?? Vector2.Zero;
        Vector3 F(Vector2 p) => new(p.X, Mathf.Max(_islands.HeightAt(p), 0f), p.Y);
        if (Want("1")) await Shot($"{tag}_01_strategic", new Vector3(0, 0, 0), -20f, 30000f, -62f);
        if (Want("2")) await Shot($"{tag}_02_rts_massif", F(P("A base").Lerp(P("A radar"), 0.4f)), 160f, 6500f, -34f);
        if (Want("3"))
        {
            Vector2 c = _islands.CoastNear(new Vector2(2600, -1500));
            await Shot($"{tag}_03_coast", new Vector3(c.X, 20f, c.Y), 210f, 900f, -24f);
        }
        if (Want("4"))
        {
            Vector2 c = _islands.CoastNear(new Vector2(-6500, -4200));
            await Shot($"{tag}_04_deck", new Vector3(c.X, 5f, c.Y), 300f, 260f, -6f);
        }
        if (Want("5"))
        {
            var r = _islands.Roads.List.Count > 1 ? _islands.Roads.List[1] : _islands.Roads.List[0];
            Vector3 mid = r.Points[r.Points.Count / 3];
            await Shot($"{tag}_05_road", mid, 40f, 320f, -30f);
        }
        if (Want("6")) await Shot($"{tag}_06_harbour", F(P("B base").Lerp(P("B harbour"), 0.5f)), 200f, 2600f, -32f);
        if (Want("7")) await Shot($"{tag}_07_table", F(P("C plateau")), 250f, 9000f, -28f);
        if (Want("8"))
        {
            // Road junction close-up: the end of the first branch road.
            var j = _islands.Roads.List.Find(r => r.Depth >= 1);
            if (j != null) await Shot($"{tag}_08_junction", j.Points[^1], 120f, 260f, -38f);
        }
        if (Want("9")) await Shot($"{tag}_09_depot_missile", F(P("A depot").Lerp(P("A missile 1"), 0.5f)), 30f, 4200f, -40f);
        // Site close-ups (placeholder buildings and how the roads meet them).
        if (Want("10")) await Shot($"{tag}_10_base", F(P("A base")), 35f, 1500f, -38f);
        if (Want("11")) await Shot($"{tag}_11_harbour", F(P("A harbour")), 200f, 1100f, -34f);
        if (Want("12")) await Shot($"{tag}_12_shipyard", F(P("A shipyard")), 140f, 1100f, -34f);
        if (Want("13")) await Shot($"{tag}_13_radar", F(P("A radar")), 60f, 600f, -52f);
        if (Want("14")) await Shot($"{tag}_14_missile", F(P("A missile 1")), 250f, 450f, -45f);
        if (Want("15")) await Shot($"{tag}_15_depot", F(P("A depot")), 300f, 900f, -40f);
        if (Want("16")) await Shot($"{tag}_16_pier", F(P("A pier")), 110f, 600f, -30f);
    }

    private void SetupSubmarines()
    {
        // Friendly Blue Virginia-class Block V SSN-774 with 40 Tomahawk Block V VLS + 26 Mk 48 ADCAP + AN/BQQ-10 sonar
        _virginiaSub = new Submarine
        {
            Name = "USS Virginia (SSN-774)",
            Ocean = _ocean,
            Islands = _islands,
            Side = 0,
            Position = new Vector3(-420f + SandboxBlueEastOffsetX, 0f, -480f),
            HeadingDeg = 72f,
            Speed = 5.5f,
            CurrentDepthMeters = 0f, // Start surfaced near task group so player can see & dive it immediately
            MobilityPath = "res://ships/mobility/ssn_mobility.tres",
            HullClassPath = "res://ships/hulls/ddg51_hull.tres",
            VisionPath = "res://ships/vision/classes/placeholder_warship_vision.tres",
            RadarPath = "res://sensors/radar/classes/placeholder_warship_radar.tres",
        };
        AddChild(_virginiaSub);
        _ships.Add(_virginiaSub);

        var tlamSettings = ResourceLoader.Exists("res://weapons/tomahawk_settings.tres")
            ? ResourceLoader.Load<Weapons.NsmSettings>("res://weapons/tomahawk_settings.tres")
            : Weapons.NsmSettings.Default;
        _virginiaVls = new Weapons.NsmLauncher
        {
            Name = "VirginiaTomahawkVLS",
            Ship = _virginiaSub,
            World = this,
            WeaponSettings = tlamSettings,
        };
        AddChild(_virginiaVls);

        // Hostile Red Submarine submerged below the thermocline layer (120 m) for ASW / sonar / Mk 48 testing!
        _redSub = new Submarine
        {
            Name = "RedSub_SSN",
            Ocean = _ocean,
            Islands = _islands,
            Side = 1,
            Position = new Vector3(1650f, 0f, -3450f),
            HeadingDeg = 225f,
            Speed = 6.5f,
            CurrentDepthMeters = 120f,
            MobilityPath = "res://ships/mobility/ssn_mobility.tres",
            HullClassPath = "res://ships/hulls/ddg51_hull.tres",
            VisionPath = "res://ships/vision/classes/placeholder_warship_vision.tres",
            RadarPath = "res://sensors/radar/classes/placeholder_warship_radar.tres",
        };
        AddChild(_redSub);
        _ships.Add(_redSub);
    }

    private void SetupNmesisBattery()
    {
        var roads = TerrainWorld.Current?.Roads?.List;
        if (roads == null || roads.Count == 0) return;

        // Pick a road on one of the further islands (preferring coastal battery roads, else farthest road with >= 18 points)
        Roads.Road bestRoad = null;
        float bestScore = -1f;
        foreach (var r in roads)
        {
            if (r.Points == null || r.Points.Count < 18) continue;
            Vector3 mid = r.Points[r.Points.Count / 2];
            float distFromOrigin = new Vector2(mid.X, mid.Z).Length();
            if (distFromOrigin < 2500f) continue; // skip closest shore; place on a further island
            float score = distFromOrigin;
            string tag = $"{r.From} {r.To}".ToLowerInvariant();
            if (tag.Contains("battery") || tag.Contains("missile")) score += 4000f;
            if (score > bestScore) { bestScore = score; bestRoad = r; }
        }
        if (bestRoad == null)
            bestRoad = roads.OrderByDescending(r => r.Points?.Count ?? 0).FirstOrDefault();
        if (bestRoad == null || bestRoad.Points.Count < 12) return;

        int midIdx = Mathf.Clamp(bestRoad.Points.Count / 2, 6, bestRoad.Points.Count - 7);
        int[] offsets = { -5, 0, 5 }; // 20 m convoy spacing along the road (4 m per road point)
        for (int i = 0; i < 3; i++)
        {
            int idx = Mathf.Clamp(midIdx + offsets[i], 1, bestRoad.Points.Count - 2);
            Vector3 pt = bestRoad.Points[idx];
            Vector3 dir = (bestRoad.Points[idx + 1] - bestRoad.Points[idx]) with { Y = 0f };
            float hdg = dir.LengthSquared() > 0.01f ? Mathf.PosMod(Mathf.RadToDeg(Mathf.Atan2(dir.X, -dir.Z)), 360f) : 0f;

            var nm = new Vehicles.NmesisVehicle
            {
                Name = $"NMESIS-{i + 1}",
                World = this,
                Side = 0,
                WeaponSettings = Weapons.NsmSettings.Default,
            };
            AddChild(nm);
            nm.PlaceOnRoad(pt, hdg);
        }

        // Spawn USMC JLTV Command & Control Vehicle leading the NMESIS battery (required within 1 km for fire missions!)
        int cmdIdx = Mathf.Clamp(midIdx - 10, 1, bestRoad.Points.Count - 2);
        Vector3 cmdPt = bestRoad.Points[cmdIdx];
        Vector3 cmdDir = (bestRoad.Points[cmdIdx + 1] - bestRoad.Points[cmdIdx]) with { Y = 0f };
        float cmdHdg = cmdDir.LengthSquared() > 0.01f ? Mathf.PosMod(Mathf.RadToDeg(Mathf.Atan2(cmdDir.X, -cmdDir.Z)), 360f) : 0f;
        var jltv = new Vehicles.JltvVehicle
        {
            Name = "JLTV-CMD",
            World = this,
            Side = 0,
        };
        AddChild(jltv);
        jltv.PlaceOnRoad(cmdPt, cmdHdg);

        Vector3 bPos = bestRoad.Points[midIdx];
        GD.Print($"NMESIS Battery (3 launchers + JLTV-CMD) deployed on far island road '{bestRoad.From} -> {bestRoad.To}' at ({bPos.X:0}, {bPos.Y:0}, {bPos.Z:0})");
    }

    private async System.Threading.Tasks.Task RunTheaterMocUiCapture()
    {
        for (int i = 0; i < 6; i++)
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

        // Populate live SATVUL constellation for MOC dashboard countdowns
        var sched = Sensors.Satvul.OrbitalScheduler.Current;
        if (sched == null)
        {
            sched = new Sensors.Satvul.OrbitalScheduler { Name = "OrbitalScheduler" };
            AddChild(sched);
        }
        sched.SpawnDefaultConstellation();

        // Assign a WSM zone to any friendly submarine in scene (or spawn one near the fleet)
        Submarine sub = Submarine.AllSubs.FirstOrDefault(s => s != null && IsInstanceValid(s) && s.Side == 0);
        if (sub != null && sub.Comms != null)
        {
            Vector3 sp = sub.GlobalPosition;
            sub.Comms.AssignZone(Ships.Wsm.WsmZone.Create("WSM-ALPHA", new Rect2(sp.X - 1800f, sp.Z - 1800f, 3600f, 3600f)));
        }

        // Assign an OPTASK BarrierPatrol so the barrier overlay is visible
        Ship lead = _ships.Count > Ddg51Index ? _ships[Ddg51Index] : _ships.FirstOrDefault();
        if (lead != null && IsInstanceValid(lead))
        {
            Vector3 p = lead.GlobalPosition;
            lead.AssignOptask(Ships.Orders.OptaskOrder.BarrierPatrol(p + new Vector3(-2200f, 0f, -600f), p + new Vector3(2200f, 0f, -600f), 16f));
            _tacticalHud?.SelectOwnShip(lead);
        }

        if (_tacticalHud != null)
        {
            _tacticalHud.Overlay.Display.ShowTheaterLayer = true;
            _tacticalHud.MocDashboard.Visible = true;
            _tacticalHud.MocDashboard.RefreshNow();
        }

        // Frame the fleet & nearby island COG sites from high tactical RTS altitude
        if (_rig != null && lead != null)
        {
            Vector3 focus = lead.GlobalPosition with { Y = 0f };
            _rig.Camera.GlobalPosition = focus + new Vector3(0f, 2600f, 3200f);
            _rig.Camera.LookAt(focus + new Vector3(0f, 0f, -800f), Vector3.Up);
        }

        for (int i = 0; i < 8; i++)
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

        DirAccess.MakeDirRecursiveAbsolute("user://captures");
        string outPath = "user://captures/theater_moc_ui.png";
        var img = GetViewport().GetTexture().GetImage();
        img.SavePng(outPath);
        GD.Print($"CAPTURE SAVED: {ProjectSettings.GlobalizePath(outPath)} ({img.GetWidth()}x{img.GetHeight()})");
        GameQuit.Request(GetTree(), 0);
    }

    private async System.Threading.Tasks.Task RunAirWingAtoUiCapture()
    {
        for (int i = 0; i < 6; i++)
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

        var prevWindDir = World.Wind.Direction;
        var prevWindSpd = World.Wind.Speed;
        World.Wind.Direction = Vector2.Right;
        World.Wind.Speed = 8.0f;

        var ato = Aircraft.Ato.AtoScheduler.Current;
        if (ato == null)
        {
            ato = new Aircraft.Ato.AtoScheduler { Name = "AtoScheduler", World = this };
            AddChild(ato);
        }

        // Attach an EMALS carrier AirbaseController to the lead Blue ship for Deck Strip verification
        Ship lead = _ships.Count > Ddg51Index ? _ships[Ddg51Index] : _ships.FirstOrDefault();
        if (lead != null && IsInstanceValid(lead))
        {
            lead.HeadingDeg = 270f;
            lead.Rotation = new Vector3(0f, -Mathf.DegToRad(270f), 0f);
            lead.Speed = 18f * Ships.Mobility.MobilitySettings.Knot;

            var carrierAb = Aircraft.Airbase.AirbaseController.CreateCarrier(
                lead, Aircraft.Airbase.AirbaseKind.CatobarEmalsCarrier, world: this);
            var aew1 = carrierAb.AddAircraft(
                Aircraft.Airbase.SquadronEntry.FromLoadout(Aircraft.Loadouts.AircraftLoadout.AewCecRelayPath, "AEW_1"),
                spotImmediately: true);
            var aew2 = carrierAb.AddAircraft(
                Aircraft.Airbase.SquadronEntry.FromLoadout(Aircraft.Loadouts.AircraftLoadout.AewCecRelayPath, "AEW_2"),
                spotImmediately: true);
            var cap1 = carrierAb.AddAircraft(
                Aircraft.Airbase.SquadronEntry.FromLoadout(Aircraft.Loadouts.AircraftLoadout.J11BarcapPath, "ALERT5_1"),
                spotImmediately: true);
            var cap2 = carrierAb.AddAircraft(
                Aircraft.Airbase.SquadronEntry.FromLoadout(Aircraft.Loadouts.AircraftLoadout.J11BarcapPath, "ALERT5_2"),
                spotImmediately: true);
            cap1.Alert5 = true;
            cap2.Alert5 = true;

            Vector3 p = lead.GlobalPosition with { Y = 0f };
            var aewMission = new Aircraft.Ato.AtoMission
            {
                Id = "ATO-M01",
                Name = "Fleet CEC Hub",
                Side = 0,
                Kind = Aircraft.Ato.AtoMissionKind.AewCecOrbit,
                OrbitAnchorA = p + new Vector3(-1600f, 3500f, -900f),
                OrbitAnchorB = p + new Vector3(-200f, 3500f, -900f),
                OrbitAltitudeM = 3500f,
                KeepContinuous = true,
            };
            aewMission.AssignedAirbases.Add(carrierAb);
            ato.AddMission(aewMission);

            var capMission = new Aircraft.Ato.AtoMission
            {
                Id = "ATO-M02",
                Name = "North BARCAP",
                Side = 0,
                Kind = Aircraft.Ato.AtoMissionKind.BarcapStation,
                OrbitAnchorA = p + new Vector3(300f, 6000f, -1500f),
                OrbitAnchorB = p + new Vector3(1700f, 6000f, -1500f),
                OrbitAltitudeM = 6000f,
                KeepContinuous = true,
            };
            capMission.AssignedAirbases.Add(carrierAb);
            ato.AddMission(capMission);

            var aarMission = new Aircraft.Ato.AtoMission
            {
                Id = "ATO-M03",
                Name = "Tanker Track",
                Side = 0,
                Kind = Aircraft.Ato.AtoMissionKind.TankerTrack,
                OrbitAnchorA = p + new Vector3(-1500f, 4500f, 700f),
                OrbitAnchorB = p + new Vector3(-100f, 4500f, 700f),
                OrbitAltitudeM = 4500f,
                KeepContinuous = true,
            };
            aarMission.AssignedAirbases.Add(carrierAb);
            ato.AddMission(aarMission);

            // Live StandoffEwPod wedge so NtdsOverlay renders directional EW corridor
            var ewPod = new Aircraft.Bvr.StandoffEwPod
            {
                Name = "CaptureEwPod",
                SideOverride = 0,
                Active = true,
                BeamHalfWidthDeg = 22f,
                AimAzimuthDeg = 45f,
                MaxRangeM = 2200f,
                Position = p + new Vector3(-100f, 400f, 400f),
            };
            AddChild(ewPod);

            _tacticalHud?.SelectOwnShip(lead);
        }

        if (_tacticalHud != null)
        {
            _tacticalHud.Overlay.Display.ShowTheaterLayer = true;
            _tacticalHud.MocDashboard.Visible = true;
            _tacticalHud.MocDashboard.RefreshNow();
            _tacticalHud.AtoBoard.Visible = true;
            _tacticalHud.AtoBoard.RefreshNow();
        }

        if (_rig != null && lead != null)
        {
            Vector3 focus = lead.GlobalPosition with { Y = 0f };
            _rig.Camera.GlobalPosition = focus + new Vector3(0f, 4600f, 5200f);
            _rig.Camera.LookAt(focus + new Vector3(0f, 0f, -400f), Vector3.Up);
        }

        for (int i = 0; i < 10; i++)
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

        DirAccess.MakeDirRecursiveAbsolute("user://captures");
        string outPath = "user://captures/air_wing_ato_ui.png";
        var img = GetViewport().GetTexture().GetImage();
        img.SavePng(outPath);
        GD.Print($"CAPTURE SAVED: {ProjectSettings.GlobalizePath(outPath)} ({img.GetWidth()}x{img.GetHeight()})");

        World.Wind.Direction = prevWindDir;
        World.Wind.Speed = prevWindSpd;
        GameQuit.Request(GetTree(), 0);
    }

    private async System.Threading.Tasks.Task RunOpordBriefingUiCapture()
    {
        DirAccess.MakeDirRecursiveAbsolute("user://captures");
        for (int i = 0; i < 6; i++)
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

        if (_tacticalHud != null)
        {
            // 1. Scenario Browser (all 5 curriculum scenarios + mode toggle + BRIEFING button)
            _tacticalHud.ScenarioBrowser.Visible = true;
            _tacticalHud.ScenarioBrowser.RefreshCatalog();
            if (_tacticalHud.ScenarioBrowser.Entries.Count >= 5)
                _tacticalHud.ScenarioBrowser.SelectIndex(4);
            for (int i = 0; i < 8; i++)
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            SaveUiCapture("user://captures/opord_briefing_ui_browser.png");

            // 2. OPORD Briefing Room (Capstone scenario, all 4 tabs)
            var capstone = World.Scenarios.ScenarioDefinition.LoadFromFile("res://scenarios/05_joint_maritime_campaign.json")
                ?? new World.Scenarios.ScenarioDefinition();
            _tacticalHud.ScenarioBrowser.Visible = false;
            _tacticalHud.OpordBriefing.SetScenario("res://scenarios/05_joint_maritime_campaign.json", capstone, World.Campaign.CampaignMode.CompressedOperational);
            _tacticalHud.OpordBriefing.Visible = true;

            _tacticalHud.OpordBriefing.SelectTab(0);
            for (int i = 0; i < 8; i++)
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            SaveUiCapture("user://captures/opord_briefing_ui.png");

            _tacticalHud.OpordBriefing.SelectTab(1);
            for (int i = 0; i < 6; i++)
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            SaveUiCapture("user://captures/opord_briefing_ui_env.png");

            _tacticalHud.OpordBriefing.SelectTab(2);
            for (int i = 0; i < 6; i++)
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            SaveUiCapture("user://captures/opord_briefing_ui_roe.png");

            _tacticalHud.OpordBriefing.SelectTab(3);
            for (int i = 0; i < 6; i++)
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            SaveUiCapture("user://captures/opord_briefing_ui_oob.png");

            // 3. Post-Mission War-College AAR Debrief Screen
            _tacticalHud.OpordBriefing.Visible = false;
            var sampleEval = new World.Scenarios.ObjectiveEvaluator();
            sampleEval.Initialize(capstone.Objectives, System.Array.Empty<World.Scenarios.TrackedUnitRef>());
            foreach (var st in sampleEval.States)
            {
                st.Status = World.Scenarios.ObjectiveStatus.Completed;
                st.Progress01 = 1f;
                st.StatusDetail = "Objective accomplished";
            }
            sampleEval.FinalizeMission();
            var sampleReport = World.Scenarios.DoctrineGrader.Evaluate(new World.Scenarios.DoctrineMetrics
            {
                MissionResult = World.Scenarios.MissionResult.Victory,
                ObjectivesTotal = capstone.Objectives.Count,
                ObjectivesCompleted = capstone.Objectives.Count,
                CompletedWeight = 5.5f,
                TotalWeight = 5.5f,
                ShotsAtNeutral = 0,
                NeutralCasualties = 0,
                ShotsAtUnverifiedUnknownUnderTight = 0,
                Sm6Expended = 8,
                NsmExpended = 4,
                ThreatsNeutralized = 9,
                SatvulEnabled = true,
                SatvulPassSamples = 3,
                SatvulEmissionViolations = 0,
                BlueUnitsInitial = 9,
                BlueUnitsLost = 0,
                ClfInitial = 1,
                ClfLost = 0,
            });
            _tacticalHud.ShowDebrief(capstone, sampleEval, sampleReport, 1485.0);
            for (int i = 0; i < 8; i++)
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            SaveUiCapture("user://captures/opord_briefing_ui_debrief.png");
            sampleEval.Free();
        }

        GameQuit.Request(GetTree(), 0);
    }

    private void ClearSandboxForScenario(bool scenarioGeneratesTerrain)
    {
        _menuMontage?.StopAndClear();
        if (World.Scenarios.ScenarioRuntime.Current != null && IsInstanceValid(World.Scenarios.ScenarioRuntime.Current))
        {
            var prevRt = World.Scenarios.ScenarioRuntime.Current;
            prevRt.GetParent()?.RemoveChild(prevRt);
            prevRt.Free();
        }

        // Clear legacy OceanTest sandbox units so only the launched scenario's forces exist
        var toFree = new List<Node>();
        foreach (var sh in Ship.All.ToArray()) if (sh != null && IsInstanceValid(sh)) toFree.Add(sh);
        foreach (var ac in Aircraft.Aircraft.All.ToArray()) if (ac != null && IsInstanceValid(ac)) toFree.Add(ac);
        foreach (var h in Aircraft.Helicopter.All.ToArray()) if (h != null && IsInstanceValid(h)) toFree.Add(h);
        foreach (var gv in Vehicles.GroundVehicleBase.All.ToArray()) if (gv != null && IsInstanceValid(gv)) toFree.Add(gv);
        foreach (var fr in World.Theater.FixedRadarSite.All.ToArray()) if (fr != null && IsInstanceValid(fr)) toFree.Add(fr);
        foreach (var mf in Weapons.Mines.MineField.All.ToArray()) if (mf != null && IsInstanceValid(mf)) toFree.Add(mf);
        foreach (var ab in Aircraft.Airbase.AirbaseController.All.ToArray()) if (ab != null && IsInstanceValid(ab)) toFree.Add(ab);
        if (_nsm != null && IsInstanceValid(_nsm)) toFree.Add(_nsm);
        if (_harpoon != null && IsInstanceValid(_harpoon)) toFree.Add(_harpoon);
        if (_virginiaVls != null && IsInstanceValid(_virginiaVls)) toFree.Add(_virginiaVls);
        if (_lm != null && IsInstanceValid(_lm)) toFree.Add(_lm);
        if (_gun != null && IsInstanceValid(_gun)) toFree.Add(_gun);
        if (_crew != null && IsInstanceValid(_crew)) toFree.Add(_crew);
        if (_ram != null && IsInstanceValid(_ram)) toFree.Add(_ram);
        if (_chaff != null && IsInstanceValid(_chaff)) toFree.Add(_chaff);
        if (_chaffTarget != null && IsInstanceValid(_chaffTarget)) toFree.Add(_chaffTarget);
        foreach (var mg in _mgs) if (mg != null && IsInstanceValid(mg)) toFree.Add(mg);
        foreach (var tb in _testBoats) if (tb != null && IsInstanceValid(tb)) toFree.Add(tb);

        foreach (var n in toFree.Distinct())
        {
            if (IsInstanceValid(n))
            {
                n.GetParent()?.RemoveChild(n);
                n.Free();
            }
        }

        _wakes?.ClearShips();
        Sensors.Radar.TrackFiles.Clear();
        Sensors.Esm.BearingTrackFiles.Clear();
        Weapons.Doctrine.PidLedger.Clear();
        Ships.Orders.FormationGroup.All.Clear();
        Weapons.Doctrine.WarfareCommanderState.ClearAll();
        Weapons.Doctrine.BdaTracker.ClearAll();
        Weapons.Sm6.Sm6VlsLauncher.ClearFleetState();
        Weapons.Sm6.Sm6VlsLauncher.All.Clear();
        Weapons.NsmLauncher.All.Clear();
        Weapons.Nulka.NulkaLauncher.All.Clear();

        _ships.Clear();
        _mgs.Clear();
        _testBoats.Clear();
        _boatsHit.Clear();
        _nsm = null;
        _harpoon = null;
        _nsmTarget = null;
        if (_renhaiTarget != null && IsInstanceValid(_renhaiTarget)) { _renhaiTarget.QueueFree(); _renhaiTarget = null; }
        _harpoonShip = null;
        _p8 = null;
        _virginiaSub = null;
        _redSub = null;
        _virginiaVls = null;
        _lm = null;
        _gun = null;
        _crew = null;
        _ram = null;
        _chaff = null;
        _chaffTarget = null;
        _devSandboxActive = false;
        _tacticalHud?.SelectOwnShip(null);
        _tacticalHud?.SelectTrack(null);
        _tacticalHud?.WarfareCommander?.CloseMenu();

        if (scenarioGeneratesTerrain && _islands != null && IsInstanceValid(_islands))
        {
            _islands.Visible = false;
            _islands.ProcessMode = ProcessModeEnum.Disabled;
        }
    }

    private void SaveUiCapture(string outPath)
    {
        var img = GetViewport().GetTexture().GetImage();
        img.SavePng(outPath);
        GD.Print($"CAPTURE SAVED: {ProjectSettings.GlobalizePath(outPath)} ({img.GetWidth()}x{img.GetHeight()})");
    }

    private async System.Threading.Tasks.Task RunScenarioEditorUiCapture()
    {
        DirAccess.MakeDirRecursiveAbsolute("user://captures");
        for (int i = 0; i < 6; i++)
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

        if (_tacticalHud != null)
        {
            _tacticalHud.OwnShipConsole.Visible = false;
            _tacticalHud.MocDashboard.Visible = false;
            if (_rig != null)
            {
                _rig.Camera.GlobalPosition = new Vector3(0f, 3800f, 4400f);
                _rig.Camera.LookAt(new Vector3(0f, 0f, -600f), Vector3.Up);
            }

            var ed = _tacticalHud.ScenarioEditor;
            ed.Camera = _rig?.Camera;
            ed.NewScenario("strait_flashpoint", "Strait Flashpoint · Custom OOB");
            ed.PlaceUnit(0, "ddg51", new Vector3(-700f, 0f, 400f), 10f, "DDG-51 BURKE");
            ed.PlaceUnit(0, "lcs2", new Vector3(350f, 0f, 750f), 355f, "LCS-2 INDEP");
            ed.PlaceUnit(1, "houbei", new Vector3(-400f, 0f, -1500f), 175f, "HOUBEI-2201");
            ed.PlaceUnit(1, "houbei", new Vector3(600f, 0f, -1700f), 185f, "HOUBEI-2204");
            ed.PlaceUnit(2, "cargo_ship", new Vector3(-1300f, 0f, -450f), 90f, "MV PACIFIC");
            ed.PlaceMinefield(1, Weapons.Mines.MineKind.Influence, new Vector3(100f, 0f, -950f), 1400f, 500f, 10, "North-Barrier");
            ed.AddObjective(World.Scenarios.ObjectiveKind.SurviveUnit, 0, "DDG-51 BURKE", "Preserve DDG-51 BURKE");
            ed.AddObjective(World.Scenarios.ObjectiveKind.DestroyUnitOrClass, 1, "houbei", "Neutralize Red Houbei SAG", requiredCount: 2);
            ed.Visible = true;

            ed.SelectInspectorTab(0);
            for (int i = 0; i < 8; i++)
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            SaveUiCapture("user://captures/scenario_editor_ui.png");

            ed.SelectInspectorTab(1);
            for (int i = 0; i < 6; i++)
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            SaveUiCapture("user://captures/scenario_editor_ui_ruleset.png");

            ed.SelectInspectorTab(2);
            for (int i = 0; i < 6; i++)
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            SaveUiCapture("user://captures/scenario_editor_ui_opord.png");
        }

        GameQuit.Request(GetTree(), 0);
    }

    private async System.Threading.Tasks.Task RunIslandMapEditorUiCapture()
    {
        DirAccess.MakeDirRecursiveAbsolute("user://captures");
        DirAccess.MakeDirRecursiveAbsolute("res://captures");
        for (int i = 0; i < 6; i++)
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

        if (_tacticalHud != null && _islands?.Gen != null)
        {
            _tacticalHud.OwnShipConsole.Visible = false;
            _tacticalHud.MocDashboard.Visible = false;

            var baseSite = _islands.Gen.Sites.FirstOrDefault(s => s.Landmass == 0 && s.Kind == World.TerrainGenerator.SiteKind.Base)
                ?? _islands.Gen.Sites.FirstOrDefault();
            Vector2 anchorXZ = baseSite?.Pos ?? new Vector2(-8000f, 0f);
            float baseH = Mathf.Max(_islands.HeightAt(anchorXZ), 14f);

            var ed = _tacticalHud.ScenarioEditor;
            ed.Camera = _rig?.Camera;
            ed.NewScenario("island_base_showcase", "Island Base · Custom Map");
            ed.Visible = true;
            ed.SetMapEditorMode(true);

            var mapEd = ed.MapEditorPanel;
            mapEd.ResetLayout(_islands.Gen.Seed, "capture_island_base");
            mapEd.BindContext(_islands, _rig?.Camera, ed.Draft);

            // Stamp a Munitions & Fuel Depot + EABO Missile Battery connected by a dragged AsphaltRoad
            Vector3 depotPos = new(anchorXZ.X - 95f, baseH, anchorXZ.Y - 40f);
            Vector3 batteryPos = new(anchorXZ.X + 85f, baseH, anchorXZ.Y + 40f);
            mapEd.StampCompoundAt(World.Editor.CompoundStamps.MunitionsDepotId, depotPos, 0f, 0, "Alpha_Depot");
            mapEd.StampCompoundAt(World.Editor.CompoundStamps.EaboBatteryId, batteryPos, 0f, 0, "Alpha_EABO");
            mapEd.CommitNetworkDrag(World.Editor.NetworkKind.AsphaltRoad, depotPos + new Vector3(0f, 0f, 4f), batteryPos - new Vector3(0f, 0f, 35f), snap15Override: false);

            // Show MILITARY tab with 80x80 visual thumbnail cards + live translucent green ghost preview
            mapEd.SelectTab(Ui.Scenarios.IslandMapEditorPanel.PaletteTab.Military);
            mapEd.SelectToolById("mil_helipad");
            mapEd.SetGhostPreviewAt(new Vector3(anchorXZ.X + 10f, baseH, anchorXZ.Y - 10f), 15f);

            if (_rig != null)
            {
                Vector3 lookTarget = new(anchorXZ.X - 10f, baseH, anchorXZ.Y);
                _rig.SetView(lookTarget, 225f, 340f);
            }

            await mapEd.EnsureVisibleThumbnailsAsync();
            for (int i = 0; i < 8; i++)
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

            SaveUiCapture("user://captures/island_map_editor_ui.png");
            SaveUiCapture("res://captures/island_map_editor_ui.png");
        }

        GameQuit.Request(GetTree(), 0);
    }

    private async Task RunMissionEditorUiCapture()
    {
        DirAccess.MakeDirRecursiveAbsolute("user://captures");
        DirAccess.MakeDirRecursiveAbsolute("res://captures");
        for (int i = 0; i < 6; i++)
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

        if (_tacticalHud != null)
        {
            _tacticalHud.OwnShipConsole.Visible = false;
            _tacticalHud.MocDashboard.Visible = false;

            var ed = _tacticalHud.ScenarioEditor;
            ed.Camera = _rig?.Camera;
            ed.NewScenario("strait_ambush_showcase", "First Island Chain · Strait Ambush");
            ed.Visible = true;
            ed.SetMissionEditorMode(true);

            var me = ed.MissionEditorPanel;
            me.Camera = _rig?.Camera;

            // Author a sample dynamic mission with Blue DDG, Neutral Merchant, TriggerZone, PatrolRoute & Event
            me.SelectFaction(0);
            me.SelectUnitClass("ddg51");
            me.PlaceUnitAt(new Vector3(-650f, 0f, 320f), 45f);

            me.SelectFaction(2);
            me.SelectUnitClass("cargo_ship");
            me.PlaceUnitAt(new Vector3(450f, 0f, -420f), 255f);

            me.AddCircleZone("North Strait Chokepoint", new Vector3(120f, 0f, -120f), 680f, "Cyan");
            me.AddPatrolRoute("Merchant Shipping Lane", new[]
            {
                new Vector3(-950f, 0f, -520f),
                new Vector3(120f, 0f, -460f),
                new Vector3(1150f, 0f, -380f),
            }, isShippingLane: true, assignedCallsign: "MV-CARGO_SHIP-1");
            me.AddTemplateEvent("ambush_zone");

            // Show UNITS tab with 80x80 visual thumbnail cards + live CIC Flash Traffic banner
            me.SelectFaction(0);
            me.SelectTab(Ui.Missions.MissionEditorPanel.TabUnits);

            _tacticalHud.FlashTrafficBanner.PushMessage(
                "SATINT",
                "2x HOUBEI DETECTED EXITING NORTH HARBOUR — AMBUSH TRIGGER ARMED",
                World.Missions.FlashSeverity.Flash,
                simTimeSec: 12.0,
                eventId: "evt_ambush_1");

            if (_rig != null)
                _rig.SetView(new Vector3(-180f, 0f, -100f), 210f, 2200f, -36f);

            await me.EnsureVisibleThumbnailsAsync();
            for (int i = 0; i < 8; i++)
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

            SaveUiCapture("user://captures/mission_editor_ui.png");
            SaveUiCapture("res://captures/mission_editor_ui.png");
        }

        GameQuit.Request(GetTree(), 0);
    }

    // =========================================================================
    // Main Menu, Development Sandbox, & Standalone Editor Instances
    // =========================================================================

    private void SpawnDevelopmentSandbox()
    {
        if (_devSandboxActive) return;
        _devSandboxActive = true;

        EnsureIslandsActive();

        for (int si = 0; si < ShipSpecs.Length; si++)
        {
            float[] spec = ShipSpecs[si];
            var s = new Ship
            {
                Position = new Vector3(spec[0] + SandboxBlueEastOffsetX, 0f, spec[1]),
                HeadingDeg = spec[2], Length = spec[3], Beam = spec[4], Speed = spec[5],
                Ocean = _ocean, Islands = _islands,
            };
            if (Ddg51Slots.Contains(si))
            {
                s.ModelPath = "res://assets/ships/ddg51/ddg51.gltf";
                s.Length = 155.3f; s.Beam = 20.1f; s.Draft = 6.6f;
            }
            if (_type054b && si == Ddg51Index)
            {
                s.ModelPath = "res://assets/ships/type054b/type054b.gltf";
                s.Length = 147f; s.Beam = 17.4f; s.Draft = 5.3f;
            }
            if (_renhai && si == Ddg51Index)
            {
                s.ModelPath = "res://assets/ships/renhai/renhai.gltf";
                s.Length = 180f; s.Beam = 20.4f; s.Draft = 5.9f;
            }
            if (_luyang3 && si == Ddg51Index)
            {
                s.Name = "Type 052D Luyang III";
                s.ModelPath = "res://assets/ships/luyang3/luyang3.gltf";
                s.Length = 157f; s.Beam = 18f; s.Draft = 5.2f;
            }
            bool jiangdaoSlot = _jiangdao && si == Ddg51Index;   // Type 056A corvette: no hangar, no US suite or helo
            if (jiangdaoSlot)
            {
                s.Name = "Type 056A Jiangdao II";
                s.ModelPath = "res://assets/ships/jiangdao/jiangdao.gltf";
                s.Length = 89f; s.Beam = 11.1f; s.Draft = 4.0f;
            }
            bool shuchaSlot = _shucha && si == Ddg51Index;   // CCG cutter: hull number baked in, no US suite or helo
            if (shuchaSlot)
            {
                s.Name = "China Coast Guard 1301 (Shucha II)";
                s.ModelPath = "res://assets/ships/shucha/shucha.gltf";
                s.Length = 98f; s.Beam = 15.2f; s.Draft = 5.0f;
            }
            bool militiaSlot = _militia && si == Ddg51Index;   // maritime militia fishing vessel: no US suite or helo
            if (militiaSlot)
            {
                s.Name = "Qiong San Sha Yu 00310 (maritime militia)";
                s.ModelPath = "res://assets/ships/militia/militia.gltf";
                s.Length = 57f; s.Beam = 9f; s.Draft = 3.6f;
            }
            if (_zumwalt && si == Ddg51Index)   // DDG-1000: PVLS and AGS/Mk 46 sockets, no Burke weapon suite; keeps its MH-60R
            {
                s.Name = "USS Zumwalt (DDG-1000)";
                s.ModelPath = "res://assets/ships/zumwalt/zumwalt.gltf";
                s.Length = 185.9f; s.Beam = 24.6f; s.Draft = 8.4f;
            }
            if (si == LhaIndex)
            {
                s.Name = "USS America (LHA-6)";
                s.ModelPath = "res://assets/ships/lha/lha.gltf";
                s.Length = 257.3f; s.Beam = 32.3f; s.Draft = 7.9f;
            }
            bool yuzhaoSlot = _yuzhao && si == LhaIndex;   // Type 071 in the big-deck slot: no US suite, hull or radar fit
            if (yuzhaoSlot)
            {
                s.Name = "Type 071 Yuzhao LPD";
                s.ModelPath = "res://assets/ships/yuzhao/yuzhao.gltf";
                s.Length = 210f; s.Beam = 28f; s.Draft = 7f;
            }
            if (si == Lcs2Index)
            {
                s.ModelPath = "res://assets/ships/lcs2/lcs2.gltf";
                s.Metal = Weapons.Damage.HullMetal.Aluminium;
                s.Length = 127.4f; s.Beam = 22f; s.Draft = 4.5f; s.Speed = 12f;
            }
            s.HullClassPath = si == Lcs2Index
                ? "res://ships/hulls/lcs2/lcs2_hull.tres"
                : (si == LhaIndex && !yuzhaoSlot ? LhaWeaponSuite.HullClassPath : "res://ships/hulls/placeholder_warship/placeholder_warship_hull.tres");
            s.MobilityPath = si == Lcs2Index
                ? "res://ships/mobility/lcs2_mobility.tres"
                : (si == LhaIndex && !yuzhaoSlot
                    ? LhaWeaponSuite.MobilityPath
                    : (Ddg51Slots.Contains(si) ? "res://ships/mobility/ddg51_mobility.tres" : "res://ships/mobility/placeholder_warship_mobility.tres"));
            s.VisionPath = si == Lcs2Index ? "res://ships/vision/classes/lcs2_vision.tres" : "res://ships/vision/classes/placeholder_warship_vision.tres";
            s.RadarPath = si == Lcs2Index
                ? "res://sensors/radar/classes/lcs2_radar.tres"
                : (si == LhaIndex && !yuzhaoSlot ? LhaWeaponSuite.RadarFitPath : "res://sensors/radar/classes/placeholder_warship_radar.tres");
            AddChild(s);
            s.Prewarm(80f);
            _wakes.AddShip(s);
            _ships.Add(s);

            if (si == LhaIndex && !yuzhaoSlot)
            {
                LhaWeaponSuite.Attach(s, this);
            }

            if ((si == Lcs2Index || Ddg51Slots.Contains(si) || yuzhaoSlot) && !jiangdaoSlot && !shuchaSlot && !militiaSlot)
            {
                var helo = new Aircraft.Helicopter
                {
                    Name = si == Lcs2Index ? "MH-60R (LCS 2)" : yuzhaoSlot ? "Helicopter (Type 071)" : $"MH-60R (DDG-{si + 1})",
                    HostShip = s,
                    World = this,
                    Side = s.Side,
                    HangarBay = 0,
                };
                s.EmbarkedHelos.Add(helo);
                AddChild(helo);
            }
            // US weapon suite only on the Burkes: with --renhai / --luyang3 the DDG slot carries a Chinese destroyer, whose
            // CIWS_Fwd socket holds the Type 1130 module (a CiwsMount here would hide it and fit a Phalanx)
            if (Ddg51Slots.Contains(si) && !((_renhai || _luyang3 || _jiangdao || _shucha || _zumwalt || _militia) && si == Ddg51Index))
            {
                // Forward Mk 41 VLS (32 cells): 16x SM-6 Blk IA (ARH), 8x SM-2MR Blk IIIB (SARH), 8x ESSM Blk 1 (SARH)
                var sm6Vls = new Weapons.Sm6.Sm6VlsLauncher
                {
                    Name = "Sm6Vls",
                    Ship = s,
                    World = this,
                    CellStartIndex = 1,
                    CellCount = 16,
                    SettingsPath = Weapons.Sm6.Sm6Settings.DefaultPath,
                };
                s.AddChild(sm6Vls);

                // SM-6 ASuW (Quasi-Ballistic Surface Strike mode — selectable in Fire Mission Planner, 18 km min range)
                var sm6Asuw = new Weapons.Ballistic.BallisticVlsLauncher
                {
                    Name = "Sm6AsuwVls",
                    Ship = s,
                    World = this,
                    SettingsPath = Weapons.Ballistic.BallisticMissileSettings.Sm6AsuwPath,
                    CellStartIndex = 1,
                    CellCount = 16,
                    CellPrefix = "VLS_Fwd_Cell_",
                    LidPrefix = "VLS_Fwd_Cover_",
                };
                s.AddChild(sm6Asuw);

                var sm2Vls = new Weapons.Sm6.Sm6VlsLauncher
                {
                    Name = "Sm2Vls",
                    Ship = s,
                    World = this,
                    CellStartIndex = 17,
                    CellCount = 8,
                    SettingsPath = "res://weapons/sm6/sm2_mr.tres",
                };
                s.AddChild(sm2Vls);

                var essmVls = new Weapons.Sm6.Sm6VlsLauncher
                {
                    Name = "EssmVls",
                    Ship = s,
                    World = this,
                    CellStartIndex = 25,
                    CellCount = 8,
                    SettingsPath = "res://weapons/sm6/essm_blk1.tres",
                };
                s.AddChild(essmVls);

                // Aft Mk 41 VLS: 24x BGM-109 Tomahawk Block V (TLAM) in VLS_Aft_Cell_01..24 with opening armored hatches
                var ddgTlamSettings = ResourceLoader.Exists("res://weapons/tomahawk_settings.tres")
                    ? ResourceLoader.Load<Weapons.NsmSettings>("res://weapons/tomahawk_settings.tres")
                    : Weapons.NsmSettings.Default;
                var ddgTlamVls = new Weapons.NsmLauncher
                {
                    Name = "TomahawkVls",
                    Ship = s,
                    World = this,
                    WeaponSettings = ddgTlamSettings,
                    VlsCellPrefix = "VLS_Aft_Cell_",
                    VlsCellCount = 24,
                };
                s.AddChild(ddgTlamVls);

                s.AddChild(new Weapons.Ciws.CiwsMount
                {
                    Name = "CiwsFwd",
                    Ship = s,
                    World = this,
                    MountNodeName = "CIWS_Fwd",
                    RestBearingDeg = 0f,
                    MaxTrainHalfArcDeg = 128f,
                });
                s.AddChild(new Weapons.Ciws.CiwsMount
                {
                    Name = "CiwsAft",
                    Ship = s,
                    World = this,
                    MountNodeName = "CIWS_Aft",
                    RestBearingDeg = 180f,
                    MaxTrainHalfArcDeg = 122f,
                });
            }
        }

        SetupNsm();
        SetupLightMissile();
        SetupGun();
        SetupCrew();
        SetupPointDefence();
        SetupChaff();
        SetupSubmarines();
        SetupNmesisBattery();
    }

    private void BuildMainMenuAndStandaloneEditors()
    {
        // 1. Dedicated Standalone Map Editor Instance
        _standaloneMapEditorLayer = new CanvasLayer { Name = "StandaloneMapEditorLayer", Layer = 30, Visible = false };
        _standaloneMapEditor = new Ui.Scenarios.IslandMapEditorPanel { Name = "StandaloneMapEditor" };
        _standaloneMapEditorLayer.AddChild(_standaloneMapEditor);
        AddChild(_standaloneMapEditorLayer);
        _standaloneMapEditor.SetStandaloneMode(true);
        _standaloneMapEditor.LoadMapSeedRequested += seed =>
        {
            RegenerateIslands(seed);
            _standaloneMapEditor.BindContext(_islands, _rig?.Camera, null);
            FramePrimaryIsland();
        };
        _standaloneMapEditor.MainMenuRequested += EnterMainMenu;

        // 2. Dedicated Standalone Scenario Editor Instance
        _standaloneScenarioEditorLayer = new CanvasLayer { Name = "StandaloneScenarioEditorLayer", Layer = 30, Visible = false };
        _standaloneScenarioEditor = new Ui.Scenarios.ScenarioEditor { Name = "StandaloneScenarioEditor", StandaloneMode = true };
        _standaloneScenarioEditorLayer.AddChild(_standaloneScenarioEditor);
        AddChild(_standaloneScenarioEditorLayer);
        _standaloneScenarioEditor.RegenerateMapRequested += seed =>
        {
            RegenerateIslands(seed);
            FramePrimaryIsland();
        };
        _standaloneScenarioEditor.PlayScenarioRequested += (path, def) =>
        {
            _standaloneScenarioEditorLayer.Visible = false;
            _standaloneScenarioEditor.Visible = false;
            LaunchScenarioDefinition(def, def?.Ruleset?.CampaignMode ?? World.Campaign.CampaignMode.CompressedOperational);
        };
        _standaloneScenarioEditor.MainMenuRequested += EnterMainMenu;

        // 3. Main Menu Overlay & Live 45-Second Cinematic Montage Director
        _menuMontage = new Ui.Menu.MainMenuMontageDirector { Name = "MainMenuMontageDirector" };
        AddChild(_menuMontage);
        _menuMontage.Initialize(this, _ocean, _wakes, _rig);

        _mainMenu = new Ui.Menu.MainMenuOverlay { Name = "MainMenuOverlay" };
        AddChild(_mainMenu);

        // 4. In-Game Pause Menu Overlay (Resume / Save / Save & Quit / Settings / Main Menu)
        _pauseMenu = new Ui.Menu.PauseMenuOverlay { Name = "PauseMenuOverlay" };
        AddChild(_pauseMenu);
        _pauseMenu.SaveRequested += SaveQuickGameSnapshot;
        _pauseMenu.ReturnToMainMenuRequested += EnterMainMenu;
        _pauseMenu.SettingsApplied += settings =>
        {
            Ui.Menu.MainMenuOverlay.ApplyUiScale(GetTree(), settings.UiScale);
            _mainMenu?.ApplyAndSaveExternalSettings();
            _music?.SetUserVolume(settings.MusicVolume);
            if (_islands != null && IsInstanceValid(_islands))
            {
                var trees = _islands.GetNodeOrNull<Node3D>("Trees");
                if (trees != null) trees.Visible = settings.TreesEnabled;
            }
        };

        _mainMenu.NewCampaignRequested += () =>
        {
            _menuMontage?.StopAndClear();
            _appMode = AppMode.ScenarioPlay;
            if (_tacticalHud != null)
            {
                _tacticalHud.Visible = true;
                _tacticalHud.ScenarioBrowser.Visible = true;
                _tacticalHud.ScenarioBrowser.RefreshCatalog();
            }
        };
        _mainMenu.NewScenarioBrowserRequested += () =>
        {
            _menuMontage?.StopAndClear();
            _appMode = AppMode.ScenarioPlay;
            if (_tacticalHud != null)
            {
                _tacticalHud.Visible = true;
                _tacticalHud.ScenarioBrowser.Visible = true;
                _tacticalHud.ScenarioBrowser.RefreshCatalog();
            }
        };
        _mainMenu.NewCustomSkirmishRequested += seed =>
        {
            RegenerateIslands(seed);
            OpenStandaloneScenarioEditor(seed);
        };
        _mainMenu.DevelopmentScenarioRequested += LaunchDevelopmentSandbox;
        _mainMenu.LoadScenarioFileRequested += path =>
        {
            var def = World.Scenarios.ScenarioDefinition.LoadFromFile(path);
            if (def != null)
                LaunchScenarioDefinition(def, def.Ruleset?.CampaignMode ?? World.Campaign.CampaignMode.CompressedOperational);
            else
                EnterMainMenu();
        };
        _mainMenu.LoadLayoutFileRequested += path =>
        {
            OpenStandaloneMapEditor(path);
        };
        _mainMenu.OpenMapEditorRequested += () => OpenStandaloneMapEditor();
        _mainMenu.OpenScenarioEditorRequested += () => OpenStandaloneScenarioEditor();
        _mainMenu.SettingsApplied += settings =>
        {
            _music?.SetUserVolume(settings.MusicVolume);
            if (_islands != null && IsInstanceValid(_islands))
            {
                var trees = _islands.GetNodeOrNull<Node3D>("Trees");
                if (trees != null) trees.Visible = settings.TreesEnabled;
            }
        };
        _music?.SetUserVolume(_mainMenu.Settings.MusicVolume);
    }

    private void OpenPauseMenu()
    {
        if (_appMode == AppMode.MainMenu || _pauseMenu == null) return;
        if (_pauseMenu.IsOpen) _pauseMenu.CloseAndResume();
        else _pauseMenu.Open(_mainMenu?.Settings);
    }

    private string SaveQuickGameSnapshot()
    {
        try
        {
            DirAccess.MakeDirRecursiveAbsolute("user://saves");
            string path = "user://saves/quicksave.json";
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("{");
            sb.AppendLine($"  \"SavedAtUtc\": \"{System.DateTime.UtcNow:O}\",");
            sb.AppendLine($"  \"AppMode\": \"{_appMode}\",");
            sb.AppendLine($"  \"MapSeed\": {_islands?.Gen?.Seed ?? 11},");
            sb.AppendLine($"  \"ActiveShips\": {Ship.All.Count},");
            sb.AppendLine($"  \"ActiveAircraft\": {Aircraft.Aircraft.All.Count}");
            sb.AppendLine("}");
            using var f = Godot.FileAccess.Open(path, Godot.FileAccess.ModeFlags.Write);
            f?.StoreString(sb.ToString());
            return $"Saved to quicksave.json ({Ship.All.Count} ships, {Aircraft.Aircraft.All.Count} aircraft).";
        }
        catch (System.Exception ex)
        {
            return $"Save failed: {ex.Message}";
        }
    }

    private void EnterMainMenu()
    {
        if (_pauseMenu != null) _pauseMenu.Visible = false;
        GetTree().Paused = false;
        ClearSandboxForScenario(scenarioGeneratesTerrain: false);
        EnsureIslandsActive();

        _appMode = AppMode.MainMenu;
        if (_hud != null) _hud.Visible = false;
        if (_tacticalHud != null)
        {
            _tacticalHud.Visible = false;
            _tacticalHud.ScenarioBrowser.Visible = false;
            _tacticalHud.ScenarioEditor.Visible = false;
            _tacticalHud.OpordBriefing.Visible = false;
            _tacticalHud.AarDebrief.Visible = false;
            _tacticalHud.PreHHourBanner.Visible = false;
        }
        if (_standaloneMapEditorLayer != null) _standaloneMapEditorLayer.Visible = false;
        if (_standaloneScenarioEditorLayer != null) _standaloneScenarioEditorLayer.Visible = false;
        if (_standaloneScenarioEditor != null) _standaloneScenarioEditor.Visible = false;
        _standaloneMapEditor?.DropTool();
        _mainMenu?.ShowMenu();
        _menuMontage?.Start();
        _music?.SetAppContext(World.Audio.MusicAppContext.MainMenu);
    }

    private void LaunchDevelopmentSandbox()
    {
        GetTree().Paused = false;
        if (_pauseMenu != null) _pauseMenu.Visible = false;
        _appMode = AppMode.DevelopmentSandbox;
        _mainMenu?.HideMenu();
        if (_standaloneMapEditorLayer != null) _standaloneMapEditorLayer.Visible = false;
        if (_standaloneScenarioEditorLayer != null) _standaloneScenarioEditorLayer.Visible = false;

        try
        {
            ClearSandboxForScenario(scenarioGeneratesTerrain: false);
            EnsureIslandsActive();
            RestoreProceduralAirfields(populateDefaultRedWing: true);
            SpawnDevelopmentSandbox();
        }
        catch (System.Exception ex)
        {
            GD.PushError($"LaunchDevelopmentSandbox error: {ex}");
        }

        if (_hud != null) _hud.Visible = false;
        if (_tacticalHud != null)
        {
            _tacticalHud.Visible = true;
            if (_ships.Count > 0 && IsInstanceValid(_ships[0]))
                _tacticalHud.SelectOwnShip(_ships[0]);
        }
        Vector3 focus = _ships.Count > 0 && IsInstanceValid(_ships[0])
            ? (_ships[0].GlobalPosition with { Y = 0f })
            : new Vector3(SandboxBlueEastOffsetX, 0f, 0f);
        _rig?.SetView(focus, 205f, 1800f);
        _music?.ResetScenarioState();
        _music?.SetAppContext(World.Audio.MusicAppContext.Gameplay);
    }

    private void RestoreProceduralAirfields(bool populateDefaultRedWing)
    {
        if (_islands == null || !IsInstanceValid(_islands)) return;
        foreach (Node ch in _islands.GetChildren())
        {
            if (ch is SitePlaceholders sp && IsInstanceValid(sp))
            {
                sp.EnsureAirfieldsActive(this, populateDefaultRedWing);
                break;
            }
        }
    }

    private void LaunchScenarioDefinition(World.Scenarios.ScenarioDefinition def, World.Campaign.CampaignMode mode)
    {
        if (def == null) return;
        ClearSandboxForScenario(def.Environment?.GenerateTerrain ?? true);
        _appMode = AppMode.ScenarioPlay;
        _mainMenu?.HideMenu();
        if (_hud != null) _hud.Visible = false;
        if (_tacticalHud != null) _tacticalHud.Visible = true;

        var rt = World.Scenarios.ScenarioLoader.LoadFromDefinition(def, this, new World.Scenarios.ScenarioLoadOptions
        {
            Ocean = _ocean,
            Camera = _rig,
            Wakes = _wakes,
            CampaignModeOverride = mode,
        });
        var firstBlue = rt?.TrackedUnits.Select(u => u.Node).OfType<Ship>().FirstOrDefault(s => s.Side == 0);
        if (firstBlue != null)
        {
            _tacticalHud?.SelectOwnShip(firstBlue);
            _rig?.SetView(firstBlue.GlobalPosition with { Y = 0f }, 205f, 1800f);
        }
        _music?.ResetScenarioState();
        _music?.SetAppContext(World.Audio.MusicAppContext.Gameplay);
    }

    private void OpenStandaloneMapEditor(string layoutPath = null)
    {
        ClearSandboxForScenario(scenarioGeneratesTerrain: false);
        EnsureIslandsActive();
        RestoreProceduralAirfields(populateDefaultRedWing: false);
        _appMode = AppMode.StandaloneMapEditor;
        _mainMenu?.HideMenu();
        if (_hud != null) _hud.Visible = false;
        if (_tacticalHud != null) _tacticalHud.Visible = false;
        if (_standaloneScenarioEditorLayer != null) _standaloneScenarioEditorLayer.Visible = false;

        if (_standaloneMapEditorLayer != null && _standaloneMapEditor != null)
        {
            _standaloneMapEditorLayer.Visible = true;
            _standaloneMapEditor.Visible = true;
            _standaloneMapEditor.SetStandaloneMode(true);
            _standaloneMapEditor.BindContext(_islands, _rig?.Camera, null);

            if (!string.IsNullOrWhiteSpace(layoutPath))
            {
                var loaded = World.Editor.IslandLayoutLoader.LoadFromFile(layoutPath);
                if (loaded != null)
                {
                    if (_islands?.Gen == null || _islands.Gen.Seed != loaded.BaseMapSeed)
                        RegenerateIslands(loaded.BaseMapSeed);
                    World.Editor.IslandLayoutLoader.ApplyLayout(loaded, _islands, this, instantiateVisuals: true, bindControllers: true);
                    _standaloneMapEditor.BindContext(_islands, _rig?.Camera, null);
                }
            }
            Callable.From(() => { _ = _standaloneMapEditor.EnsureVisibleThumbnailsAsync(); }).CallDeferred();
        }
        FramePrimaryIsland();
        _music?.SetAppContext(World.Audio.MusicAppContext.Editor);
    }

    private void OpenStandaloneScenarioEditor(int? seedOverride = null)
    {
        ClearSandboxForScenario(scenarioGeneratesTerrain: false);
        EnsureIslandsActive();
        _appMode = AppMode.StandaloneScenarioEditor;
        _mainMenu?.HideMenu();
        if (_hud != null) _hud.Visible = false;
        if (_tacticalHud != null) _tacticalHud.Visible = false;
        if (_standaloneMapEditorLayer != null) _standaloneMapEditorLayer.Visible = false;

        if (_standaloneScenarioEditorLayer != null && _standaloneScenarioEditor != null)
        {
            _standaloneScenarioEditorLayer.Visible = true;
            _standaloneScenarioEditor.Camera = _rig?.Camera;
            _standaloneScenarioEditor.NewScenario();
            if (seedOverride.HasValue)
                _standaloneScenarioEditor.Draft.Environment.MapSeed = seedOverride.Value;
            _standaloneScenarioEditor.Visible = true;
        }
        _rig?.SetView(GetPrimaryIslandAnchor(), 205f, 3800f, -34f);
        _music?.SetAppContext(World.Audio.MusicAppContext.Editor);
    }

    private void EnsureIslandsActive()
    {
        if (_islands != null && IsInstanceValid(_islands))
        {
            _islands.Visible = true;
            _islands.ProcessMode = ProcessModeEnum.Inherit;
            RebindOceanToIslands();
        }
    }

    private void RegenerateIslands(int seed)
    {
        if (_islands == null || !IsInstanceValid(_islands)) return;
        EnsureIslandsActive();
        _islands.Generate(seed);
        _islands.BuildMesh(_rig?.Camera);
        RebindOceanToIslands();
    }

    private void RebindOceanToIslands()
    {
        if (_ocean?.Material == null || _islands == null || !IsInstanceValid(_islands)) return;
        _ocean.Material.SetShaderParameter("terrain_height", _islands.HeightTexture);
        _ocean.Material.SetShaderParameter("shore_distance", _islands.ShoreTexture);
        _ocean.Material.SetShaderParameter("terrain_rect", _islands.Rect);
    }

    private Vector3 GetPrimaryIslandAnchor()
    {
        if (_islands?.Gen?.Sites != null && _islands.Gen.Sites.Count > 0)
        {
            var site = _islands.Gen.Sites.FirstOrDefault(s => s.Landmass == 0 && s.Kind == World.TerrainGenerator.SiteKind.Base)
                ?? _islands.Gen.Sites[0];
            float y = Mathf.Max(_islands.HeightAt(site.Pos), 12f);
            return new Vector3(site.Pos.X, y, site.Pos.Y);
        }
        return new Vector3(-250f, 15f, 0f);
    }

    private void FramePrimaryIsland()
    {
        _rig?.SetView(GetPrimaryIslandAnchor(), 220f, 650f, -32f);
    }

    private async System.Threading.Tasks.Task RunMainMenuUiCapture()
    {
        DirAccess.MakeDirRecursiveAbsolute("user://captures");
        DirAccess.MakeDirRecursiveAbsolute("res://captures");
        for (int i = 0; i < 10; i++)
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

        SaveUiCapture("user://captures/main_menu_ui.png");
        SaveUiCapture("res://captures/main_menu_ui.png");
        GameQuit.Request(GetTree(), 0);
    }
}
