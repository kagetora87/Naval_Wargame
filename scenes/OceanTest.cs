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

    private Ocean _ocean;
    private Islands _islands;
    private WakeSystem _wakes;
    private RtsCamera _rig;
    private DirectionalLight3D _sun;
    private Label _hud;
    private readonly List<Ship> _ships = new();
    private readonly List<float> _fpsSamples = new();
    private bool _flythrough;
    private float _flyTime;

    public override void _Ready()
    {
        BuildEnvironment();
        _islands = new Islands();
        AddChild(_islands);
        ulong t0 = Time.GetTicksMsec();
        _islands.Generate();
        _islands.BuildMesh();
        GD.Print($"islands generated in {Time.GetTicksMsec() - t0} ms");

        _rig = new RtsCamera();
        AddChild(_rig);
        _rig.SetView(new Vector3(-250, 0, 0), 205f, 900f);

        _ocean = new Ocean { Camera = _rig.Camera, Sun = _sun };
        AddChild(_ocean);
        _ocean.Material.SetShaderParameter("terrain_height", _islands.HeightTexture);
        _ocean.Material.SetShaderParameter("shore_distance", _islands.ShoreTexture);
        _ocean.Material.SetShaderParameter("terrain_rect", _islands.Rect);

        _wakes = new WakeSystem { Ocean = _ocean };
        AddChild(_wakes);

        foreach (float[] spec in ShipSpecs)
        {
            var s = new Ship
            {
                Position = new Vector3(spec[0], 0f, spec[1]),
                HeadingDeg = spec[2], Length = spec[3], Beam = spec[4], Speed = spec[5],
                Ocean = _ocean, Islands = _islands,
            };
            AddChild(s);
            s.Prewarm(80f);
            _wakes.AddShip(s);
            _ships.Add(s);
        }

        _hud = new Label { Position = new Vector2(16, 12) };
        _hud.AddThemeColorOverride("font_color", new Color(1, 1, 1, 0.9f));
        _hud.AddThemeColorOverride("font_outline_color", new Color(0, 0, 0, 0.7f));
        _hud.AddThemeConstantOverride("outline_size", 4);
        var layer = new CanvasLayer();
        layer.AddChild(_hud);
        AddChild(layer);

        string[] args = OS.GetCmdlineUserArgs();
        if (args.Contains("--capture-wake"))
        {
            _hud.Visible = false;
            Callable.From(() => { _ = RunWakeCapture(); }).CallDeferred();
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
        if (_flythrough) UpdateFlythrough((float)delta);
        _wakes.Focus = _rig.Focus;
        _wakes.Coverage = Mathf.Clamp(_rig.Distance * 3f, 1500f, 12000f);
        _fpsSamples.Add((float)Engine.GetFramesPerSecond());
        if (_hud.Visible)
            _hud.Text = $"FPS {Engine.GetFramesPerSecond():0}   altitude {(int)_rig.Camera.GlobalPosition.Y} m   WASD pan · wheel zoom · Q/E or MMB rotate";
    }

    private int _debugView;

    public override void _UnhandledInput(InputEvent @event)
    {
        // F3 cycles the ocean debug view: normal / raw wake texture / final foam.
        if (@event is InputEventKey { Pressed: true, Echo: false, Keycode: Key.F3 })
            SetDebugView((_debugView + 1) % 3);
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
        if (_flyTime >= FlyDuration) GetTree().Quit();
    }

    // --- scripted screenshots -------------------------------------------------------------------

    private async Task WaitFrames(int n)
    {
        for (int i = 0; i < n; i++)
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    private async Task Shot(string name, Vector3 focus, float yaw, float dist, float pitch = float.NaN)
    {
        _rig.SetView(focus, yaw, dist, pitch);
        await WaitFrames(8);
        Image img = GetViewport().GetTexture().GetImage();
        string path = $"res://captures/{name}.png";
        img.SavePng(path);
        GD.Print("captured ", ProjectSettings.GlobalizePath(path));
    }

    /// <summary>Close and overhead views of one ship's wake, each in normal, raw-wake and foam debug views.</summary>
    private async Task RunWakeCapture()
    {
        await WaitFrames(30);
        string[] args = OS.GetCmdlineUserArgs();
        string tag = args.Length > 1 ? args[^1] : "w1";
        Ship s0 = _ships[0];
        float yawBehind = Mathf.RadToDeg(Mathf.Atan2(-s0.Forward.X, -s0.Forward.Z));
        for (int mode = 0; mode < 3; mode++)
        {
            SetDebugView(mode);
            await Shot($"{tag}_m{mode}_a_close", s0.GlobalPosition - s0.Forward * 180f, yawBehind + 25f, 260f, -22f);
            await Shot($"{tag}_m{mode}_b_top", s0.GlobalPosition - s0.Forward * 300f, yawBehind, 900f, -85f);
        }
        SetDebugView(0);
        GetTree().Quit();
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
        GetTree().Quit();
    }
}
