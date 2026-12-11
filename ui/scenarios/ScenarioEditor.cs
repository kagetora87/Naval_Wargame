using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using NavalWargame.Ai.Opfor;
using NavalWargame.Dev.Analysis;
using NavalWargame.Sensors.Emcon;
using NavalWargame.Ships.Ais;
using NavalWargame.Ships.Hulls;
using NavalWargame.Ships.Orders;
using NavalWargame.Ui.Tactical;
using NavalWargame.Weapons.Doctrine;
using NavalWargame.Weapons.Mines;
using NavalWargame.World;
using NavalWargame.World.Campaign;
using NavalWargame.World.Scenarios;
using S = NavalWargame.Ui.Tactical.TacticalStyle;

namespace NavalWargame.Ui.Scenarios;

/// <summary>
/// In-game Visual Scenario &amp; Order-of-Battle (OOB) Editor with live procedural seed preview,
/// click-to-place/drag/rotate units and minefields in the 3D viewport, ruleset &amp; OPORD/objective
/// configuration, standard <see cref="ScenarioDefinition"/> JSON save/load (<c>user://scenarios/</c>),
/// and 1-click Monte Carlo COA runner (<see cref="CoaBatchRunner"/>).
/// </summary>
public partial class ScenarioEditor : Control
{
    public const string UserScenariosDir = "user://scenarios";

    private static readonly (string Label, string Path)[] WeatherOptions =
    {
        ("Clear", "res://world/conditions/weather/clear.tres"),
        ("Haze", "res://world/conditions/weather/haze.tres"),
        ("Fog", "res://world/conditions/weather/fog.tres"),
        ("Rain", "res://world/conditions/weather/rain.tres"),
        ("Storm", "res://world/conditions/weather/storm.tres"),
    };

    private static readonly (string Category, (string Label, string Token)[] Items)[] PaletteCategories =
    {
        ("Ships", new[]
        {
            ("DDG-51 Arleigh Burke", "ddg51"),
            ("LCS-2 Independence", "lcs2"),
            ("Houbei Type 022", "houbei"),
            ("IRGCN jet ski (placeholder)", "jetski"),
            ("Test boat (orange, 800)", "test_boat"),
            ("CLF Oiler (T-AO)", "clfoiler"),
            ("Cargo / Neutral / Militia", "cargo_ship"),
        }),
        ("Submarines", new[]
        {
            ("SSN-774 Virginia", "ssn774"),
        }),
        ("Aircraft", new[]
        {
            ("P-8A Poseidon", "p8"),
            ("MH-60R Seahawk", "mh60r"),
            ("MV-22 / AEW Relay", "mv22"),
            ("J-11B BARCAP", "j11"),
            ("JH-7A Strike/EW", "jh7"),
            ("H-6K YJ-12 Bomber", "h6"),
        }),
        ("EABO Vehicles", new[]
        {
            ("NMESIS Launcher", "nmesis"),
            ("G/ATOR Coastal Radar", "gator"),
            ("JLTV Command", "jltv"),
            ("YJ-83 Coastal TEL", "yj83_tel"),
            ("Shahed OWA Launcher", "shahed_launcher"),
            ("Fuel Tanker (6x6)", "fuel_tanker"),
            ("Munitions Truck (6x6)", "munitions_truck"),
        }),
        ("Minefields", new[]
        {
            ("Influence Minefield", "minefield_influence"),
            ("CAPTOR Minefield", "minefield_captor"),
        }),
    };

    public Camera3D Camera { get; set; }
    public ScenarioDefinition Draft { get; private set; } = CreateDefaultDraft();
    public string LastSavedPath { get; private set; } = "";
    public int SelectedSide { get; private set; }
    public string SelectedPaletteToken { get; private set; } = "ddg51";
    public int SelectedCategoryIndex { get; private set; }
    public int SelectedUnitIndex { get; private set; } = -1;
    public int SelectedMinefieldIndex { get; private set; } = -1;
    public int ActiveInspectorTab { get; private set; }

    public UnitSpawnSpec SelectedUnit =>
        SelectedUnitIndex >= 0 && SelectedUnitIndex < Draft.Units.Count ? Draft.Units[SelectedUnitIndex] : null;
    public MinefieldSpec SelectedMinefield =>
        SelectedMinefieldIndex >= 0 && SelectedMinefieldIndex < Draft.Minefields.Count ? Draft.Minefields[SelectedMinefieldIndex] : null;

    public event Action<int> RegenerateMapRequested;
    public event Action<string, ScenarioDefinition> PlayScenarioRequested;
    public event Action Closed;
    public event Action MainMenuRequested;

    public bool StandaloneMode { get; set; }

    private EditorViewportOverlay _viewportOverlay;
    private Label _topStatusLbl;
    private Label _topCountsLbl;
    private PanelContainer _oobLeftPanel;
    private PanelContainer _oobRightPanel;
    private Button _btnModeOob;
    private Button _btnModeMap;
    private Button _btnModeMission;

    public IslandMapEditorPanel MapEditorPanel { get; private set; }
    public Missions.MissionEditorPanel MissionEditorPanel { get; private set; }
    public bool MapEditorMode { get; private set; }
    public bool MissionEditorMode { get; private set; }

    // Left palette controls
    private SpinBox _seedSpin;
    private OptionButton _weatherOpt;
    private OptionButton _seaStateOpt;
    private SpinBox _thermoSpin;
    private SpinBox _startHourSpin;
    private readonly Button[] _sideBtns = new Button[3];
    private readonly Button[] _catBtns = new Button[5];
    private VBoxContainer _paletteItemsBox;

    // Right inspector controls
    private readonly Button[] _inspTabBtns = new Button[3];
    private readonly Control[] _inspPages = new Control[3];
    private VBoxContainer _unitFieldsBox;
    private VBoxContainer _placedListBox;
    private VBoxContainer _rulesetBox;
    private VBoxContainer _opordObjBox;

    // Popups
    private PanelContainer _loadPopup;
    private VBoxContainer _loadListBox;
    private PanelContainer _coaPopup;
    private VBoxContainer _coaBodyBox;
    private Button _btnRunCoa;

    private bool _syncingUi;
    private bool _draggingUnit;
    private bool _runningCoa;

    public static ScenarioDefinition CreateDefaultDraft(string id = "custom_operation", string title = "Custom Naval Operation")
    {
        return new ScenarioDefinition
        {
            SchemaVersion = ScenarioDefinition.CurrentSchemaVersion,
            BatchDurationSec = 10f,
            Meta = new ScenarioMeta
            {
                Id = id,
                Title = title,
                Author = "Scenario Editor",
                DifficultyTag = "CWC",
                Description = "User-authored tactical scenario created in the Visual OOB Editor.",
                BriefingOpord = new OpordBriefing
                {
                    Situation = "Adversary maritime forces are contesting the central island chain.",
                    Mission = "Establish sea control and neutralize hostile combatants while preserving friendly high-value units.",
                    Execution = "Maintain EMCON discipline, correlate passive sensors, and coordinate fires.",
                    IntelEstimate = "Uncertain hostile surface and coastal missile activity reported to the north.",
                    EstimatedRedOob = new List<string> { "Unconfirmed hostile surface action group" },
                    RoeSummary = "WEAPONS TIGHT. Positive ID required prior to engagement.",
                    SvpWeatherSummary = "Clear conditions, 80 m thermocline.",
                },
            },
            Environment = new ScenarioEnvironment
            {
                MapSeed = 11,
                GenerateTerrain = true,
                WeatherFile = "res://world/conditions/weather/clear.tres",
                WindSpeedMs = 7.5f,
                StartHour = 12.0f,
                ThermoclineDepthM = 80f,
            },
            Ruleset = new RulesetConfig
            {
                CampaignMode = CampaignMode.CompressedOperational,
                EmconEnabled = true,
                PassiveSonarBearingOnly = true,
                EsmFeedsTrackFiles = true,
                RoeEnforced = true,
                BlueRoe = RoeState.WeaponsTight,
                RedRoe = RoeState.WeaponsFree,
                OpforEnabled = true,
                OpforDoctrine = OpforDoctrine.CautiousBastion,
            },
        };
    }

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        ProcessMode = ProcessModeEnum.Always;
        BuildUi();
        SyncAllUiFromDraft();
    }

    public override void _Process(double delta)
    {
        if (Visible && _viewportOverlay != null)
            _viewportOverlay.QueueRedraw();
    }

    public override void _UnhandledKeyInput(InputEvent ev)
    {
        if (!Visible) return;
        if (ev is InputEventKey key && key.Pressed && !key.Echo)
        {
            if (GetViewport()?.GuiGetFocusOwner() is LineEdit or TextEdit) return;
            if (key.Keycode is Key.Delete or Key.Backspace)
            {
                if (DeleteSelected())
                    GetViewport().SetInputAsHandled();
            }
            else if (key.Keycode == Key.Q && SelectedUnit != null)
            {
                RotateUnit(SelectedUnitIndex, -15f);
                GetViewport().SetInputAsHandled();
            }
            else if (key.Keycode == Key.E && SelectedUnit != null)
            {
                RotateUnit(SelectedUnitIndex, 15f);
                GetViewport().SetInputAsHandled();
            }
        }
    }

    // =========================================================================
    // Programmatic Model API (used by UI and --editor-selftest)
    // =========================================================================

    public void NewScenario(string id = "custom_operation", string title = "Custom Naval Operation")
    {
        Draft = CreateDefaultDraft(id, title);
        LastSavedPath = "";
        SelectedUnitIndex = -1;
        SelectedMinefieldIndex = -1;
        SyncAllUiFromDraft();
        SetStatus($"New draft '{Draft.Meta.Id}' initialized.");
    }

    public bool LoadScenario(string path)
    {
        var loaded = ScenarioDefinition.LoadFromFile(path);
        if (loaded == null)
        {
            SetStatus($"Failed to load scenario: {path}");
            return false;
        }
        Draft = loaded;
        LastSavedPath = path;
        SelectedUnitIndex = Draft.Units.Count > 0 ? 0 : -1;
        SelectedMinefieldIndex = -1;
        SyncAllUiFromDraft();
        SetStatus($"Loaded '{Draft.Meta.Id}' ({Draft.Units.Count} units, {Draft.Objectives.Count} objectives).");
        return true;
    }

    public Error SaveScenario(string path = null)
    {
        string safeId = SanitizeFileId(Draft.Meta?.Id);
        if (string.IsNullOrWhiteSpace(Draft.Meta.Id)) Draft.Meta.Id = safeId;
        string targetPath = !string.IsNullOrWhiteSpace(path)
            ? path
            : $"{UserScenariosDir}/{safeId}.json";

        Error err = Draft.SaveToFile(targetPath);
        if (err == Error.Ok)
        {
            LastSavedPath = targetPath;
            SetStatus($"Saved JSON -> {targetPath}");
        }
        else
        {
            SetStatus($"Save failed ({err}) -> {targetPath}");
        }
        return err;
    }

    public void SetEnvironment(
        int mapSeed,
        string weatherFile,
        float windSpeedMs,
        float startHour,
        float thermoclineDepthM,
        int? seaStateOverride = null)
    {
        Draft.Environment ??= new ScenarioEnvironment();
        Draft.Environment.MapSeed = Math.Max(1, mapSeed);
        if (!string.IsNullOrWhiteSpace(weatherFile))
            Draft.Environment.WeatherFile = weatherFile;
        Draft.Environment.WindSpeedMs = Mathf.Clamp(windSpeedMs, 0f, 35f);
        Draft.Environment.StartHour = Mathf.Clamp(startHour, 0f, 23.9f);
        Draft.Environment.ThermoclineDepthM = Mathf.Clamp(thermoclineDepthM, 15f, 350f);
        Draft.Environment.SeaStateOverride = seaStateOverride;
        SyncEnvControls();
    }

    public UnitSpawnSpec PlaceUnit(int side, string classId, Vector3 worldPos, float headingDeg = 0f, string callsign = null)
    {
        string cls = ScenarioDefinition.NormalizeClassId(classId);
        int countForClass = Draft.Units.Count(u => u.Side == side && ScenarioDefinition.NormalizeClassId(u.ClassId) == cls) + 1;
        string sideTag = side == 0 ? "BLUE" : side == 1 ? "RED" : "NEUT";
        string cs = !string.IsNullOrWhiteSpace(callsign) ? callsign : $"{sideTag}-{cls.ToUpperInvariant()}-{countForClass}";

        float y = worldPos.Y;
        if (IsFixedWing(cls) && y < 100f) y = 7500f;
        else if (cls == "mh60r" && y < 10f) y = 160f;
        else if (IsGroundUnit(cls)) y = MathF.Max(0f, TerrainWorld.SampleGroundHeight(new Vector2(worldPos.X, worldPos.Z)));
        else y = 0f;

        var spec = new UnitSpawnSpec
        {
            Id = SanitizeFileId(cs),
            Side = Mathf.Clamp(side, 0, 2),
            ClassId = cls,
            Callsign = cs,
            Position = new Vec3Spec(worldPos.X, y, worldPos.Z),
            HeadingDeg = ((headingDeg % 360f) + 360f) % 360f,
            SpeedKn = IsFixedWing(cls) ? 380f : cls == "mh60r" ? 110f : IsGroundUnit(cls) ? 0f : cls == "ssn774" ? 8f : 14f,
            DepthM = cls == "ssn774" ? 120f : 0f,
            FuelShare = 1f,
            AmmoShare = 1f,
            StartingEmcon = side == 2 ? EmconState.Alpha : EmconState.Bravo,
            AisMode = side == 2 ? AisMode.Normal : AisMode.Dark,
            AisVesselType = side == 2 ? AisVesselType.Merchant : AisVesselType.Warship,
            DcPolicy = DcPolicy.Standard,
            LoadShedPolicy = LoadShedPolicy.CombatFirst,
        };
        Draft.Units.Add(spec);
        SelectedUnitIndex = Draft.Units.Count - 1;
        SelectedMinefieldIndex = -1;
        SyncInspectorAndCounts();
        SetStatus($"Placed {spec.Callsign} ({cls}) at ({spec.Position.X:0}, {spec.Position.Z:0}).");
        return spec;
    }

    public MinefieldSpec PlaceMinefield(
        int side,
        MineKind kind,
        Vector3 centerPos,
        float width = 2400f,
        float height = 1000f,
        int mineCount = 10,
        string name = null)
    {
        var mf = new MinefieldSpec
        {
            Name = !string.IsNullOrWhiteSpace(name) ? name : $"Minefield-{Draft.Minefields.Count + 1}",
            Side = Mathf.Clamp(side, 0, 1),
            Kind = kind,
            Bounds = new Rect2Spec(centerPos.X - width * 0.5f, centerPos.Z - height * 0.5f, width, height),
            MineCount = Math.Max(1, mineCount),
            Seed = (ulong)(1000 + Draft.Minefields.Count * 137 + Draft.Environment.MapSeed),
        };
        Draft.Minefields.Add(mf);
        SelectedMinefieldIndex = Draft.Minefields.Count - 1;
        SelectedUnitIndex = -1;
        SyncInspectorAndCounts();
        SetStatus($"Placed {mf.Kind} minefield '{mf.Name}' ({mf.MineCount} mines).");
        return mf;
    }

    public bool MoveUnit(int index, Vector3 newPos)
    {
        if (index < 0 || index >= Draft.Units.Count) return false;
        var u = Draft.Units[index];
        float y = IsGroundUnit(u.ClassId)
            ? MathF.Max(0f, TerrainWorld.SampleGroundHeight(new Vector2(newPos.X, newPos.Z)))
            : u.Position.Y;
        u.Position = new Vec3Spec(newPos.X, y, newPos.Z);
        SyncInspectorAndCounts();
        return true;
    }

    public bool RotateUnit(int index, float deltaDeg)
    {
        if (index < 0 || index >= Draft.Units.Count) return false;
        return SetUnitHeading(index, Draft.Units[index].HeadingDeg + deltaDeg);
    }

    public bool SetUnitHeading(int index, float headingDeg)
    {
        if (index < 0 || index >= Draft.Units.Count) return false;
        Draft.Units[index].HeadingDeg = ((headingDeg % 360f) + 360f) % 360f;
        SyncInspectorAndCounts();
        return true;
    }

    public bool RemoveUnit(int index)
    {
        if (index < 0 || index >= Draft.Units.Count) return false;
        string removed = Draft.Units[index].Callsign;
        Draft.Units.RemoveAt(index);
        if (SelectedUnitIndex == index) SelectedUnitIndex = Math.Min(index, Draft.Units.Count - 1);
        else if (SelectedUnitIndex > index) SelectedUnitIndex--;
        SyncInspectorAndCounts();
        SetStatus($"Removed unit '{removed}'.");
        return true;
    }

    public bool RemoveMinefield(int index)
    {
        if (index < 0 || index >= Draft.Minefields.Count) return false;
        string removed = Draft.Minefields[index].Name;
        Draft.Minefields.RemoveAt(index);
        if (SelectedMinefieldIndex == index) SelectedMinefieldIndex = Math.Min(index, Draft.Minefields.Count - 1);
        else if (SelectedMinefieldIndex > index) SelectedMinefieldIndex--;
        SyncInspectorAndCounts();
        SetStatus($"Removed minefield '{removed}'.");
        return true;
    }

    public bool DeleteSelected()
    {
        if (SelectedUnitIndex >= 0 && SelectedUnitIndex < Draft.Units.Count)
            return RemoveUnit(SelectedUnitIndex);
        if (SelectedMinefieldIndex >= 0 && SelectedMinefieldIndex < Draft.Minefields.Count)
            return RemoveMinefield(SelectedMinefieldIndex);
        return false;
    }

    public ObjectiveSpec AddObjective(
        ObjectiveKind kind,
        int targetSide,
        string targetUnitOrClass,
        string description = "",
        float durationSec = 0f,
        int requiredCount = 1,
        bool required = true)
    {
        var obj = new ObjectiveSpec
        {
            Id = $"obj_{Draft.Objectives.Count + 1}",
            Kind = kind,
            TargetSide = targetSide,
            TargetUnitOrClass = targetUnitOrClass ?? "",
            Description = !string.IsNullOrWhiteSpace(description)
                ? description
                : $"{kind}: {(string.IsNullOrWhiteSpace(targetUnitOrClass) ? $"Side {targetSide}" : targetUnitOrClass)}",
            DurationSec = durationSec,
            RequiredCount = Math.Max(1, requiredCount),
            Required = required,
            Weight = required ? 1.0f : 0.5f,
        };
        Draft.Objectives.Add(obj);
        SyncOpordAndObjectivesTab();
        UpdateTopCounts();
        return obj;
    }

    public bool RemoveObjective(int index)
    {
        if (index < 0 || index >= Draft.Objectives.Count) return false;
        Draft.Objectives.RemoveAt(index);
        SyncOpordAndObjectivesTab();
        UpdateTopCounts();
        return true;
    }

    public async Task<CoaBatchSummary> RunMonteCarloAsync(SceneTree tree, int runs = 10, float? simDurationSec = null)
    {
        if (tree == null) return null;
        string tmpPath = $"{UserScenariosDir}/_editor_coa_tmp.json";
        Draft.SaveToFile(tmpPath);
        _runningCoa = true;
        if (_btnRunCoa != null) _btnRunCoa.Disabled = true;
        SetStatus($"Running {runs}x Monte Carlo COA batch on '{Draft.Meta.Id}'...");

        CoaBatchSummary summary = null;
        try
        {
            summary = await CoaBatchRunner.RunScenarioBatchAsync(
                tree,
                Math.Max(1, runs),
                tmpPath,
                baseSeed: (ulong)Math.Max(1, Draft.Environment.MapSeed * 100 + 1),
                simDurationSec: simDurationSec ?? Mathf.Clamp(Draft.BatchDurationSec, 2f, 20f));
            if (summary != null)
            {
                ShowCoaSummaryPopup(summary);
                SetStatus($"COA complete ({summary.Runs} runs): WinRate {summary.WinRate * 100f:0.0}%, Mean Grade {summary.MeanGrade} ({summary.MeanGradeScore:0.0}/100).");
            }
        }
        finally
        {
            _runningCoa = false;
            if (_btnRunCoa != null) _btnRunCoa.Disabled = false;
        }
        return summary;
    }

    public void SelectInspectorTab(int tabIdx)
    {
        ActiveInspectorTab = Mathf.Clamp(tabIdx, 0, 2);
        for (int i = 0; i < 3; i++)
        {
            bool active = i == ActiveInspectorTab;
            if (_inspPages[i] != null) _inspPages[i].Visible = active;
            if (_inspTabBtns[i] != null)
            {
                _inspTabBtns[i].AddThemeStyleboxOverride("normal", S.ButtonBox(active ? S.Friendly : S.PanelBorder, active));
                _inspTabBtns[i].AddThemeColorOverride("font_color", active ? S.TextPrimary : S.TextMuted);
            }
        }
    }

    public void ShowCoaSummaryPopup(CoaBatchSummary summary)
    {
        if (_coaPopup == null || _coaBodyBox == null || summary == null) return;
        ClearBox(_coaBodyBox);
        _coaBodyBox.AddChild(S.MakeLabel($"SCENARIO: {summary.Scenario}  ·  DOCTRINE: {summary.OpforDoctrine.ToUpperInvariant()}  ·  N = {summary.Runs}", 11, S.RouteCyan));
        _coaBodyBox.AddChild(S.MakeDivider());
        AddKv(_coaBodyBox, "Blue Win Rate", $"{summary.WinRate * 100f:0.0}%", summary.WinRate >= 0.5f ? S.HealthGood : S.Unknown);
        AddKv(_coaBodyBox, "Mean War-College Grade", $"{summary.MeanGrade} ({summary.MeanGradeScore:0.0} / 100)", S.Friendly);
        AddKv(_coaBodyBox, "Mean Blue Ships Lost", $"{summary.MeanBlueShipsLost:0.00}", summary.MeanBlueShipsLost > 0.5f ? S.Hostile : S.HealthGood);
        AddKv(_coaBodyBox, "Mean Red Ships Lost", $"{summary.MeanRedShipsLost:0.00}", S.Friendly);
        AddKv(_coaBodyBox, "Mean SM-6 Expended", $"{summary.MeanSm6Expended:0.0}", S.TextPrimary);
        AddKv(_coaBodyBox, "Mean NSM Expended", $"{summary.MeanNsmExpended:0.0}", S.TextPrimary);
        AddKv(_coaBodyBox, "Mean Fuel Remaining", $"{summary.MeanFuelRemainingPct:0.0}%", S.HealthGood);
        _coaPopup.Visible = true;
    }

    // =========================================================================
    // UI Construction (TacticalStyle)
    // =========================================================================

    private void BuildUi()
    {
        // 3D viewport overlay & click/drag placement handler
        _viewportOverlay = new EditorViewportOverlay(this) { Name = "EditorViewportOverlay" };
        AddChild(_viewportOverlay);

        // 1. Top Action Bar
        var topBar = new PanelContainer
        {
            Name = "TopActionBar",
            MouseFilter = MouseFilterEnum.Stop,
        };
        topBar.SetAnchorsPreset(LayoutPreset.TopWide);
        topBar.OffsetLeft = 8;
        topBar.OffsetRight = -8;
        topBar.OffsetTop = 8;
        topBar.OffsetBottom = 60;
        topBar.AddThemeStyleboxOverride("panel", S.PanelBox(S.Friendly, S.PanelBgDeep, 5, 8));
        AddChild(topBar);

        var topRow = new HBoxContainer();
        topRow.AddThemeConstantOverride("separation", 8);
        topBar.AddChild(topRow);

        var titleCol = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        titleCol.AddThemeConstantOverride("separation", 0);
        var hdrLine = new HBoxContainer();
        hdrLine.AddThemeConstantOverride("separation", 10);
        hdrLine.AddChild(S.MakeLabel("VISUAL SCENARIO & OOB EDITOR", 15, S.Friendly));
        _topCountsLbl = S.MakeLabel("0 UNITS · 0 MINEFIELDS · 0 OBJECTIVES", 11, S.RouteCyan);
        hdrLine.AddChild(_topCountsLbl);
        titleCol.AddChild(hdrLine);
        _topStatusLbl = S.MakeLabel("Left-click sea/island to place · Drag to move · Wheel or Q/E to rotate · Del to remove", 10, S.TextMuted);
        titleCol.AddChild(_topStatusLbl);
        topRow.AddChild(titleCol);

        var btnNew = S.MakeButton("NEW", S.TextPrimary);
        btnNew.CustomMinimumSize = new Vector2(64, 32);
        btnNew.Pressed += () => NewScenario();
        topRow.AddChild(btnNew);

        _btnModeOob = S.MakeButton("OOB", S.Friendly, primary: true);
        _btnModeOob.CustomMinimumSize = new Vector2(56, 32);
        _btnModeOob.Pressed += () => SetMapEditorMode(false);
        topRow.AddChild(_btnModeOob);

        _btnModeMap = S.MakeButton("ISLAND MAP", S.HealthGood, primary: false);
        _btnModeMap.CustomMinimumSize = new Vector2(104, 32);
        _btnModeMap.Pressed += () => SetMapEditorMode(true);
        topRow.AddChild(_btnModeMap);

        _btnModeMission = S.MakeButton("MISSION", S.Unknown, primary: false);
        _btnModeMission.CustomMinimumSize = new Vector2(84, 32);
        _btnModeMission.Pressed += () => SetMissionEditorMode(true);
        topRow.AddChild(_btnModeMission);

        var btnLoad = S.MakeButton("LOAD", S.RouteCyan);
        btnLoad.CustomMinimumSize = new Vector2(68, 32);
        btnLoad.Pressed += OpenLoadPopup;
        topRow.AddChild(btnLoad);

        var btnSave = S.MakeButton("SAVE JSON", S.HealthGood);
        btnSave.CustomMinimumSize = new Vector2(96, 32);
        btnSave.Pressed += () => SaveScenario();
        topRow.AddChild(btnSave);

        var btnPlay = S.MakeButton("PLAY SCENARIO", S.Friendly, primary: true);
        btnPlay.CustomMinimumSize = new Vector2(132, 32);
        btnPlay.Pressed += () =>
        {
            SaveScenario();
            PlayScenarioRequested?.Invoke(LastSavedPath, Draft);
        };
        topRow.AddChild(btnPlay);

        _btnRunCoa = S.MakeButton("RUN 10x MONTE CARLO COA", S.Unknown, primary: true);
        _btnRunCoa.CustomMinimumSize = new Vector2(204, 32);
        _btnRunCoa.Pressed += () => { if (!_runningCoa) _ = RunMonteCarloAsync(GetTree(), 10); };
        topRow.AddChild(_btnRunCoa);

        var btnClose = S.MakeButton(StandaloneMode ? "MAIN MENU" : "×", StandaloneMode ? S.Unknown : S.TextMuted);
        btnClose.CustomMinimumSize = new Vector2(StandaloneMode ? 104 : 32, 32);
        btnClose.Pressed += () =>
        {
            Visible = false;
            Closed?.Invoke();
            if (StandaloneMode) MainMenuRequested?.Invoke();
        };
        topRow.AddChild(btnClose);

        // 2. Left Palette (OOB & Map Setup)
        _oobLeftPanel = new PanelContainer
        {
            Name = "LeftPalette",
            MouseFilter = MouseFilterEnum.Stop,
        };
        var leftPanel = _oobLeftPanel;
        leftPanel.SetAnchorsPreset(LayoutPreset.LeftWide);
        leftPanel.OffsetLeft = 8;
        leftPanel.OffsetRight = 326;
        leftPanel.OffsetTop = 68;
        leftPanel.OffsetBottom = -10;
        leftPanel.AddThemeStyleboxOverride("panel", S.PanelBox(S.PanelBorder, S.PanelBgDeep, 5, 10));
        AddChild(leftPanel);

        var leftScroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        var leftCol = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        leftCol.AddThemeConstantOverride("separation", 8);
        leftScroll.AddChild(leftCol);
        leftPanel.AddChild(leftScroll);

        BuildLeftPaletteContent(leftCol);

        // 3. Right Inspector (Unit, Ruleset & OpFor, OPORD & Objectives)
        _oobRightPanel = new PanelContainer
        {
            Name = "RightInspector",
            MouseFilter = MouseFilterEnum.Stop,
        };
        var rightPanel = _oobRightPanel;
        rightPanel.SetAnchorsPreset(LayoutPreset.RightWide);
        rightPanel.OffsetLeft = -392;
        rightPanel.OffsetRight = -8;
        rightPanel.OffsetTop = 68;
        rightPanel.OffsetBottom = -10;
        rightPanel.AddThemeStyleboxOverride("panel", S.PanelBox(S.PanelBorder, S.PanelBgDeep, 5, 10));
        AddChild(rightPanel);

        var rightRoot = new VBoxContainer();
        rightRoot.AddThemeConstantOverride("separation", 8);
        rightPanel.AddChild(rightRoot);

        var tabRow = new HBoxContainer();
        tabRow.AddThemeConstantOverride("separation", 4);
        string[] inspNames = { "UNIT", "RULESET & OPFOR", "OPORD & OBJ" };
        for (int i = 0; i < 3; i++)
        {
            int idx = i;
            var tb = S.MakeButton(inspNames[i], S.Friendly, i == 0);
            tb.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            tb.CustomMinimumSize = new Vector2(0, 28);
            tb.Pressed += () => SelectInspectorTab(idx);
            _inspTabBtns[i] = tb;
            tabRow.AddChild(tb);
        }
        rightRoot.AddChild(tabRow);
        rightRoot.AddChild(S.MakeDivider());

        var inspStack = new Control { SizeFlagsVertical = SizeFlags.ExpandFill };
        rightRoot.AddChild(inspStack);

        // Tab 0: Unit Inspector + Placed List
        var unitScroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        unitScroll.SetAnchorsPreset(LayoutPreset.FullRect);
        var unitRoot = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        unitRoot.AddThemeConstantOverride("separation", 8);
        _unitFieldsBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _unitFieldsBox.AddThemeConstantOverride("separation", 6);
        _placedListBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _placedListBox.AddThemeConstantOverride("separation", 4);
        unitRoot.AddChild(_unitFieldsBox);
        unitRoot.AddChild(S.MakeDivider());
        unitRoot.AddChild(S.MakeLabel("PLACED FORCES (CLICK TO SELECT)", 10, S.TextMuted));
        unitRoot.AddChild(_placedListBox);
        unitScroll.AddChild(unitRoot);
        _inspPages[0] = unitScroll;
        inspStack.AddChild(unitScroll);

        // Tab 1: Ruleset & OpFor
        var rulesScroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        rulesScroll.SetAnchorsPreset(LayoutPreset.FullRect);
        _rulesetBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _rulesetBox.AddThemeConstantOverride("separation", 6);
        rulesScroll.AddChild(_rulesetBox);
        _inspPages[1] = rulesScroll;
        inspStack.AddChild(rulesScroll);

        // Tab 2: OPORD & Objectives
        var opordScroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        opordScroll.SetAnchorsPreset(LayoutPreset.FullRect);
        _opordObjBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _opordObjBox.AddThemeConstantOverride("separation", 6);
        opordScroll.AddChild(_opordObjBox);
        _inspPages[2] = opordScroll;
        inspStack.AddChild(opordScroll);

        SelectInspectorTab(0);
        BuildPopups();

        // 4. Docked Island Map & Infrastructure Editor mode panel (Slice 7 Phase 3)
        MapEditorPanel = new IslandMapEditorPanel
        {
            Name = "IslandMapEditorPanel",
            Visible = false,
        };
        MapEditorPanel.StatusChanged += SetStatus;
        MapEditorPanel.LayoutSaved += (path, layout) =>
        {
            Draft.IslandLayoutPath = path;
            Draft.Environment.MapSeed = layout.BaseMapSeed;
            SetStatus($"Island layout saved & bound to scenario: {path}");
        };
        AddChild(MapEditorPanel);

        // 5. Docked 4-Tab Visual Mission & Campaign Editor mode panel (Slice 8 Phase 3)
        MissionEditorPanel = new Missions.MissionEditorPanel
        {
            Name = "MissionEditorPanel",
            Visible = false,
        };
        MissionEditorPanel.MissionSaved += (def, path) =>
        {
            Draft = def;
            LastSavedPath = path;
            SetStatus($"Mission saved (v2): {path}");
        };
        MissionEditorPanel.LaunchMissionRequested += (def, path) =>
        {
            Draft = def;
            LastSavedPath = path;
            PlayScenarioRequested?.Invoke(path, def);
        };
        AddChild(MissionEditorPanel);
    }

    public void SetMapEditorMode(bool enabled)
    {
        MapEditorMode = enabled;
        if (enabled) MissionEditorMode = false;
        UpdateEditorModePanels();
    }

    public void SetMissionEditorMode(bool enabled)
    {
        MissionEditorMode = enabled;
        if (enabled) MapEditorMode = false;
        UpdateEditorModePanels();
    }

    private void UpdateEditorModePanels()
    {
        bool oob = !MapEditorMode && !MissionEditorMode;
        if (_oobLeftPanel != null) _oobLeftPanel.Visible = oob;
        if (_oobRightPanel != null) _oobRightPanel.Visible = oob;
        if (_viewportOverlay != null) _viewportOverlay.Visible = oob;

        if (MapEditorPanel != null)
        {
            MapEditorPanel.Visible = MapEditorMode;
            if (MapEditorMode)
                MapEditorPanel.BindContext(TerrainWorld.Current, Camera, Draft);
            else
                MapEditorPanel.DropTool();
        }

        if (MissionEditorPanel != null)
        {
            MissionEditorPanel.Visible = MissionEditorMode;
            if (MissionEditorMode)
            {
                MissionEditorPanel.Camera = Camera;
                MissionEditorPanel.BindDefinition(Draft, LastSavedPath);
            }
        }

        if (_btnModeOob != null)
            _btnModeOob.AddThemeStyleboxOverride("normal", S.ButtonBox(oob ? S.Friendly : S.PanelBorder, oob));
        if (_btnModeMap != null)
            _btnModeMap.AddThemeStyleboxOverride("normal", S.ButtonBox(MapEditorMode ? S.HealthGood : S.PanelBorder, MapEditorMode));
        if (_btnModeMission != null)
            _btnModeMission.AddThemeStyleboxOverride("normal", S.ButtonBox(MissionEditorMode ? S.Unknown : S.PanelBorder, MissionEditorMode));

        if (MapEditorMode)
            SetStatus("ISLAND MAP EDITOR: 1-click asset/stamp · Drag roads/power/fences/piers/runways · Q/E rotate · Right-click cancel");
        else if (MissionEditorMode)
            SetStatus("MISSION EDITOR: 4-tab visual units, trigger zones, patrol routes, WHEN -> IF -> DO events & branching campaigns");
        else
            SetStatus("Left-click sea/island to place · Drag to move · Wheel or Q/E to rotate · Del to remove");
    }

    private void BuildLeftPaletteContent(VBoxContainer col)
    {
        col.AddChild(S.MakeLabel("MAP & ENVIRONMENT", 11, S.Friendly));

        var seedRow = new HBoxContainer();
        seedRow.AddThemeConstantOverride("separation", 6);
        seedRow.AddChild(S.MakeLabel("Seed", 11, S.TextMuted));
        _seedSpin = new SpinBox
        {
            MinValue = 1,
            MaxValue = 9999,
            Step = 1,
            Value = 11,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            UpdateOnTextChanged = false,
            FocusMode = FocusModeEnum.None,
        };
        void ReleaseSeedFocus()
        {
            _seedSpin?.Apply();
            _seedSpin?.GetLineEdit()?.ReleaseFocus();
            _seedSpin?.ReleaseFocus();
        }
        _seedSpin.ValueChanged += v =>
        {
            if (!_syncingUi) Draft.Environment.MapSeed = (int)v;
            Callable.From(ReleaseSeedFocus).CallDeferred();
        };
        var seedLe = _seedSpin.GetLineEdit();
        if (seedLe != null)
        {
            seedLe.FocusMode = FocusModeEnum.Click;
            seedLe.TextSubmitted += _ => ReleaseSeedFocus();
        }
        var btnRegen = S.MakeButton("REGENERATE MAP", S.RouteCyan);
        btnRegen.Pressed += () =>
        {
            ReleaseSeedFocus();
            Draft.Environment.MapSeed = (int)_seedSpin.Value;
            RegenerateMapRequested?.Invoke(Draft.Environment.MapSeed);
            SetStatus($"Regenerated procedural map for seed {Draft.Environment.MapSeed}.");
        };
        seedRow.AddChild(_seedSpin);
        seedRow.AddChild(btnRegen);
        col.AddChild(seedRow);

        var weatherRow = new HBoxContainer();
        weatherRow.AddThemeConstantOverride("separation", 6);
        var wl = S.MakeLabel("Weather", 11, S.TextMuted); wl.CustomMinimumSize = new Vector2(92, 0);
        _weatherOpt = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        foreach (var (lbl, _) in WeatherOptions) _weatherOpt.AddItem(lbl);
        _weatherOpt.ItemSelected += idx =>
        {
            if (_syncingUi) return;
            Draft.Environment.WeatherFile = WeatherOptions[idx].Path;
        };
        weatherRow.AddChild(wl);
        weatherRow.AddChild(_weatherOpt);
        col.AddChild(weatherRow);

        var ssRow = new HBoxContainer();
        ssRow.AddThemeConstantOverride("separation", 6);
        var ssl = S.MakeLabel("Sea State", 11, S.TextMuted); ssl.CustomMinimumSize = new Vector2(92, 0);
        _seaStateOpt = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _seaStateOpt.AddItem("Auto (Wind)");
        for (int ss = 1; ss <= 8; ss++) _seaStateOpt.AddItem($"Sea State {ss}");
        _seaStateOpt.ItemSelected += idx =>
        {
            if (_syncingUi) return;
            Draft.Environment.SeaStateOverride = idx == 0 ? null : (int)idx;
        };
        ssRow.AddChild(ssl);
        ssRow.AddChild(_seaStateOpt);
        col.AddChild(ssRow);

        var thRow = new HBoxContainer();
        thRow.AddThemeConstantOverride("separation", 6);
        var thl = S.MakeLabel("Thermocline (m)", 11, S.TextMuted); thl.CustomMinimumSize = new Vector2(115, 0);
        _thermoSpin = new SpinBox { MinValue = 20, MaxValue = 250, Step = 5, Value = 80, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _thermoSpin.ValueChanged += v => { if (!_syncingUi) Draft.Environment.ThermoclineDepthM = (float)v; };
        thRow.AddChild(thl);
        thRow.AddChild(_thermoSpin);
        col.AddChild(thRow);

        var hrRow = new HBoxContainer();
        hrRow.AddThemeConstantOverride("separation", 6);
        var hrl = S.MakeLabel("Start Hour (L)", 11, S.TextMuted); hrl.CustomMinimumSize = new Vector2(115, 0);
        _startHourSpin = new SpinBox { MinValue = 0, MaxValue = 23.5, Step = 0.5, Value = 12, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _startHourSpin.ValueChanged += v => { if (!_syncingUi) Draft.Environment.StartHour = (float)v; };
        hrRow.AddChild(hrl);
        hrRow.AddChild(_startHourSpin);
        col.AddChild(hrRow);

        col.AddChild(S.MakeDivider());
        col.AddChild(S.MakeLabel("PLACEMENT SIDE", 11, S.Friendly));

        var sideRow = new HBoxContainer();
        sideRow.AddThemeConstantOverride("separation", 6);
        (string Label, Color Col)[] sides = { ("BLUE", S.Friendly), ("RED", S.Hostile), ("NEUTRAL", S.Neutral) };
        for (int i = 0; i < 3; i++)
        {
            int sIdx = i;
            var b = S.MakeButton(sides[i].Label, sides[i].Col, i == 0);
            b.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            b.Pressed += () => SetSelectedSide(sIdx);
            _sideBtns[i] = b;
            sideRow.AddChild(b);
        }
        col.AddChild(sideRow);

        col.AddChild(S.MakeDivider());
        col.AddChild(S.MakeLabel("UNIT & MINEFIELD PALETTE", 11, S.Friendly));

        var catGrid = new GridContainer { Columns = 2 };
        catGrid.AddThemeConstantOverride("h_separation", 4);
        catGrid.AddThemeConstantOverride("v_separation", 4);
        for (int i = 0; i < PaletteCategories.Length; i++)
        {
            int cIdx = i;
            var b = S.MakeButton(PaletteCategories[i].Category, S.RouteCyan, i == 0);
            b.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            b.Pressed += () => SelectCategory(cIdx);
            _catBtns[i] = b;
            catGrid.AddChild(b);
        }
        col.AddChild(catGrid);

        _paletteItemsBox = new VBoxContainer();
        _paletteItemsBox.AddThemeConstantOverride("separation", 4);
        col.AddChild(_paletteItemsBox);

        col.AddChild(S.MakeDivider());
        var tip = S.MakeLabel("Click sea/island in 3D view to place active item. Drag icon to reposition; scroll wheel or Q/E to rotate; Del to delete.", 10, S.TextDim);
        tip.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        col.AddChild(tip);

        SelectCategory(0);
    }

    private void BuildPopups()
    {
        // Load scenario file picker popup
        _loadPopup = new PanelContainer
        {
            Visible = false,
            MouseFilter = MouseFilterEnum.Stop,
            CustomMinimumSize = new Vector2(560, 440),
        };
        _loadPopup.SetAnchorsPreset(LayoutPreset.Center);
        _loadPopup.GrowHorizontal = GrowDirection.Both;
        _loadPopup.GrowVertical = GrowDirection.Both;
        _loadPopup.AddThemeStyleboxOverride("panel", S.PanelBox(S.RouteCyan, S.PanelBgDeep, 6, 14));
        var loadRoot = new VBoxContainer();
        loadRoot.AddThemeConstantOverride("separation", 8);
        var loadHdr = new HBoxContainer();
        var lh = S.MakeLabel("LOAD SCENARIO JSON", 14, S.RouteCyan); lh.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        var lClose = S.MakeButton("×", S.TextMuted); lClose.Pressed += () => _loadPopup.Visible = false;
        loadHdr.AddChild(lh); loadHdr.AddChild(lClose);
        loadRoot.AddChild(loadHdr);
        loadRoot.AddChild(S.MakeDivider());
        var loadScroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        _loadListBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _loadListBox.AddThemeConstantOverride("separation", 6);
        loadScroll.AddChild(_loadListBox);
        loadRoot.AddChild(loadScroll);
        _loadPopup.AddChild(loadRoot);
        AddChild(_loadPopup);

        // Monte Carlo COA Summary Popup
        _coaPopup = new PanelContainer
        {
            Visible = false,
            MouseFilter = MouseFilterEnum.Stop,
            CustomMinimumSize = new Vector2(520, 340),
        };
        _coaPopup.SetAnchorsPreset(LayoutPreset.Center);
        _coaPopup.GrowHorizontal = GrowDirection.Both;
        _coaPopup.GrowVertical = GrowDirection.Both;
        _coaPopup.AddThemeStyleboxOverride("panel", S.PanelBox(S.Unknown, S.PanelBgDeep, 6, 16));
        var coaRoot = new VBoxContainer();
        coaRoot.AddThemeConstantOverride("separation", 8);
        var coaHdr = new HBoxContainer();
        var ch = S.MakeLabel("MONTE CARLO COA BATCH SUMMARY", 15, S.Unknown); ch.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        var cClose = S.MakeButton("×", S.TextMuted); cClose.Pressed += () => _coaPopup.Visible = false;
        coaHdr.AddChild(ch); coaHdr.AddChild(cClose);
        coaRoot.AddChild(coaHdr);
        coaRoot.AddChild(S.MakeDivider());
        _coaBodyBox = new VBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        _coaBodyBox.AddThemeConstantOverride("separation", 6);
        coaRoot.AddChild(_coaBodyBox);
        var btnOk = S.MakeButton("CLOSE SUMMARY", S.Friendly, primary: true);
        btnOk.Pressed += () => _coaPopup.Visible = false;
        coaRoot.AddChild(btnOk);
        _coaPopup.AddChild(coaRoot);
        AddChild(_coaPopup);
    }

    private void SetSelectedSide(int side)
    {
        SelectedSide = Mathf.Clamp(side, 0, 2);
        Color[] cols = { S.Friendly, S.Hostile, S.Neutral };
        for (int i = 0; i < 3; i++)
        {
            bool active = i == SelectedSide;
            _sideBtns[i].AddThemeStyleboxOverride("normal", S.ButtonBox(cols[i], active));
            _sideBtns[i].AddThemeColorOverride("font_color", active ? S.TextPrimary : S.TextMuted);
        }
    }

    private void SelectCategory(int catIdx)
    {
        SelectedCategoryIndex = Mathf.Clamp(catIdx, 0, PaletteCategories.Length - 1);
        for (int i = 0; i < _catBtns.Length; i++)
        {
            bool active = i == SelectedCategoryIndex;
            _catBtns[i].AddThemeStyleboxOverride("normal", S.ButtonBox(S.RouteCyan, active));
            _catBtns[i].AddThemeColorOverride("font_color", active ? S.TextPrimary : S.TextMuted);
        }

        ClearBox(_paletteItemsBox);
        var items = PaletteCategories[SelectedCategoryIndex].Items;
        if (!items.Any(it => it.Token == SelectedPaletteToken) && items.Length > 0)
            SelectedPaletteToken = items[0].Token;

        foreach (var (label, token) in items)
        {
            string tok = token;
            bool sel = tok == SelectedPaletteToken;
            var b = S.MakeButton(label, sel ? S.Friendly : S.PanelBorder, sel);
            b.Alignment = HorizontalAlignment.Left;
            b.Pressed += () =>
            {
                SelectedPaletteToken = tok;
                SelectCategory(SelectedCategoryIndex);
            };
            _paletteItemsBox.AddChild(b);
        }
    }

    private void OpenLoadPopup()
    {
        ClearBox(_loadListBox);
        AddLoadDir("res://scenarios", "[CURRICULUM]");
        AddLoadDir(UserScenariosDir, "[USER]");
        _loadPopup.Visible = true;
    }

    private void AddLoadDir(string dirPath, string tag)
    {
        using var dir = DirAccess.Open(dirPath);
        if (dir == null) return;
        var files = new List<string>();
        dir.ListDirBegin();
        while (true)
        {
            string f = dir.GetNext();
            if (string.IsNullOrEmpty(f)) break;
            if (!dir.CurrentIsDir() && f.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                files.Add(f);
        }
        dir.ListDirEnd();
        files.Sort(StringComparer.OrdinalIgnoreCase);

        foreach (string f in files)
        {
            string full = $"{dirPath}/{f}";
            var b = S.MakeButton($"{tag}  {f}", S.Friendly);
            b.Alignment = HorizontalAlignment.Left;
            b.Pressed += () =>
            {
                LoadScenario(full);
                _loadPopup.Visible = false;
            };
            _loadListBox.AddChild(b);
        }
    }

    // =========================================================================
    // Inspector Synchronization
    // =========================================================================

    private void SyncAllUiFromDraft()
    {
        if (_seedSpin == null) return;
        SyncEnvControls();
        SyncInspectorAndCounts();
        SyncRulesetTab();
        SyncOpordAndObjectivesTab();
    }

    private void SyncEnvControls()
    {
        if (_seedSpin == null) return;
        _syncingUi = true;
        var env = Draft.Environment ?? new ScenarioEnvironment();
        _seedSpin.Value = env.MapSeed;
        int wIdx = Array.FindIndex(WeatherOptions, w => string.Equals(w.Path, env.WeatherFile, StringComparison.OrdinalIgnoreCase));
        _weatherOpt.Selected = wIdx >= 0 ? wIdx : 0;
        _seaStateOpt.Selected = env.SeaStateOverride is int ss && ss >= 1 && ss <= 8 ? ss : 0;
        _thermoSpin.Value = env.ThermoclineDepthM;
        _startHourSpin.Value = env.StartHour;
        _syncingUi = false;
    }

    private void SyncInspectorAndCounts()
    {
        UpdateTopCounts();
        if (_unitFieldsBox == null) return;
        SyncUnitInspector();
        SyncPlacedList();
    }

    private void UpdateTopCounts()
    {
        if (_topCountsLbl == null) return;
        _topCountsLbl.Text = $"{Draft.Meta?.Id ?? "draft"}  ·  {Draft.Units.Count} UNITS  ·  {Draft.Minefields.Count} MINEFIELDS  ·  {Draft.Objectives.Count} OBJECTIVES";
    }

    private void SyncUnitInspector()
    {
        ClearBox(_unitFieldsBox);
        var u = SelectedUnit;
        var mf = SelectedMinefield;

        if (u != null)
        {
            _unitFieldsBox.AddChild(S.MakeLabel($"UNIT: {u.Callsign} ({u.ClassId.ToUpperInvariant()})", 12, SideColor(u.Side)));

            var csEdit = new LineEdit { Text = u.Callsign, PlaceholderText = "Callsign" };
            csEdit.TextChanged += txt => { u.Callsign = txt; SyncPlacedList(); };
            _unitFieldsBox.AddChild(LabeledRow("Callsign", csEdit));

            var shipRecs = System.Linq.Enumerable.ToList(Ships.Markings.ShipRegistry.ForClass(ScenarioDefinition.NormalizeClassId(u.ClassId)));
            if (shipRecs.Count > 0)
            {
                // Which ship from the registry (name and hull number painted on the hull).
                var shipOpt = new OptionButton();
                shipOpt.AddItem("Next free ship", 0);
                for (int k = 0; k < shipRecs.Count; k++)
                {
                    shipOpt.AddItem(shipRecs[k].DisplayName, k + 1);
                    if (string.Equals(shipRecs[k].Id, u.RegistryId, StringComparison.OrdinalIgnoreCase)) shipOpt.Select(k + 1);
                }
                shipOpt.ItemSelected += i => u.RegistryId = i == 0 ? "" : shipRecs[(int)i - 1].Id;
                _unitFieldsBox.AddChild(LabeledRow("Ship", shipOpt));
            }

            var hdgSpin = new SpinBox { MinValue = 0, MaxValue = 359, Step = 5, Value = u.HeadingDeg };
            hdgSpin.ValueChanged += v => u.HeadingDeg = (float)v;
            _unitFieldsBox.AddChild(LabeledRow("Heading (°)", hdgSpin));

            var spdSpin = new SpinBox { MinValue = 0, MaxValue = 600, Step = 1, Value = u.SpeedKn };
            spdSpin.ValueChanged += v => u.SpeedKn = (float)v;
            _unitFieldsBox.AddChild(LabeledRow("Speed (kn)", spdSpin));

            var fuelSlider = new HSlider { MinValue = 0.05, MaxValue = 1.0, Step = 0.05, Value = u.FuelShare };
            fuelSlider.ValueChanged += v => u.FuelShare = (float)v;
            _unitFieldsBox.AddChild(LabeledRow($"Fuel ({u.FuelShare * 100f:0}%)", fuelSlider));

            var ammoSlider = new HSlider { MinValue = 0.0, MaxValue = 1.0, Step = 0.05, Value = u.AmmoShare };
            ammoSlider.ValueChanged += v => u.AmmoShare = (float)v;
            _unitFieldsBox.AddChild(LabeledRow($"Ammo ({u.AmmoShare * 100f:0}%)", ammoSlider));

            var emconOpt = new OptionButton();
            foreach (EmconState st in Enum.GetValues<EmconState>()) emconOpt.AddItem(st.ToString());
            emconOpt.Selected = (int)(u.StartingEmcon ?? EmconState.Bravo);
            emconOpt.ItemSelected += idx => u.StartingEmcon = (EmconState)idx;
            _unitFieldsBox.AddChild(LabeledRow("EMCON", emconOpt));

            var aisOpt = new OptionButton();
            foreach (AisMode am in Enum.GetValues<AisMode>()) aisOpt.AddItem(am.ToString());
            aisOpt.Selected = (int)(u.AisMode ?? AisMode.Dark);
            aisOpt.ItemSelected += idx => u.AisMode = (AisMode)idx;
            _unitFieldsBox.AddChild(LabeledRow("AIS Mode", aisOpt));

            var dcOpt = new OptionButton();
            foreach (DcPolicy dc in Enum.GetValues<DcPolicy>()) dcOpt.AddItem(dc.ToString());
            dcOpt.Selected = (int)u.DcPolicy;
            dcOpt.ItemSelected += idx => u.DcPolicy = (DcPolicy)idx;
            _unitFieldsBox.AddChild(LabeledRow("DC Policy", dcOpt));

            var optaskOpt = new OptionButton();
            optaskOpt.AddItem("None");
            foreach (OptaskMissionKind ok in Enum.GetValues<OptaskMissionKind>()) optaskOpt.AddItem(ok.ToString());
            optaskOpt.Selected = u.OptaskOrder != null ? (int)u.OptaskOrder.Kind + 1 : 0;
            optaskOpt.ItemSelected += idx =>
            {
                if (idx == 0) u.OptaskOrder = null;
                else u.OptaskOrder = new OptaskOrderSpec { Kind = (OptaskMissionKind)(idx - 1), Label = $"{u.Callsign}-OPTASK", PointA = u.Position, PointB = new Vec3Spec(u.Position.X + 2000f, 0f, u.Position.Z) };
            };
            _unitFieldsBox.AddChild(LabeledRow("OPTASK", optaskOpt));

            if (ScenarioDefinition.NormalizeClassId(u.ClassId) == "ssn774")
            {
                var wsmChk = new CheckBox { Text = "Assign True WSM Zone", ButtonPressed = u.WsmZone != null };
                wsmChk.Toggled += on =>
                {
                    u.WsmZone = on
                        ? new WsmZoneSpec { Name = $"WSM-{u.Callsign}", PatrolBounds = new Rect2Spec(u.Position.X - 1500f, u.Position.Z - 1500f, 3000f, 3000f), PatrolDepthM = 140f }
                        : null;
                };
                _unitFieldsBox.AddChild(wsmChk);
            }

            var btnDel = S.MakeButton("DELETE SELECTED UNIT", S.Hostile);
            btnDel.Pressed += () => DeleteSelected();
            _unitFieldsBox.AddChild(btnDel);
        }
        else if (mf != null)
        {
            _unitFieldsBox.AddChild(S.MakeLabel($"MINEFIELD: {mf.Name} ({mf.Kind})", 12, S.Unknown));
            var countSpin = new SpinBox { MinValue = 2, MaxValue = 40, Step = 1, Value = mf.MineCount };
            countSpin.ValueChanged += v => mf.MineCount = (int)v;
            _unitFieldsBox.AddChild(LabeledRow("Mine Count", countSpin));
            var btnDel = S.MakeButton("DELETE MINEFIELD", S.Hostile);
            btnDel.Pressed += () => DeleteSelected();
            _unitFieldsBox.AddChild(btnDel);
        }
        else
        {
            _unitFieldsBox.AddChild(S.MakeLabel("No unit selected. Click a placed icon or click the sea to place one.", 11, S.TextMuted));
        }
    }

    private void SyncPlacedList()
    {
        if (_placedListBox == null) return;
        ClearBox(_placedListBox);
        for (int i = 0; i < Draft.Units.Count; i++)
        {
            int idx = i;
            var u = Draft.Units[i];
            bool sel = idx == SelectedUnitIndex;
            var b = S.MakeButton($"{u.Callsign}  [{u.ClassId}]", SideColor(u.Side), sel);
            b.Alignment = HorizontalAlignment.Left;
            b.Pressed += () =>
            {
                SelectedUnitIndex = idx;
                SelectedMinefieldIndex = -1;
                SyncInspectorAndCounts();
            };
            _placedListBox.AddChild(b);
        }
        for (int i = 0; i < Draft.Minefields.Count; i++)
        {
            int idx = i;
            var mf = Draft.Minefields[i];
            bool sel = idx == SelectedMinefieldIndex;
            var b = S.MakeButton($"[MINE] {mf.Name} ({mf.Kind}, {mf.MineCount})", S.Unknown, sel);
            b.Alignment = HorizontalAlignment.Left;
            b.Pressed += () =>
            {
                SelectedMinefieldIndex = idx;
                SelectedUnitIndex = -1;
                SyncInspectorAndCounts();
            };
            _placedListBox.AddChild(b);
        }
    }

    private void SyncRulesetTab()
    {
        if (_rulesetBox == null) return;
        ClearBox(_rulesetBox);
        var r = Draft.Ruleset ??= new RulesetConfig();

        _rulesetBox.AddChild(S.MakeLabel("CAMPAIGN & OPFOR DOCTRINE", 11, S.Friendly));

        var modeOpt = new OptionButton();
        foreach (CampaignMode cm in Enum.GetValues<CampaignMode>()) modeOpt.AddItem(cm.ToString());
        modeOpt.Selected = (int)r.CampaignMode;
        modeOpt.ItemSelected += idx => r.CampaignMode = (CampaignMode)idx;
        _rulesetBox.AddChild(LabeledRow("Campaign Mode", modeOpt));

        var docOpt = new OptionButton();
        foreach (OpforDoctrine od in Enum.GetValues<OpforDoctrine>()) docOpt.AddItem(od.ToString());
        docOpt.Selected = (int)r.OpforDoctrine;
        docOpt.ItemSelected += idx => r.OpforDoctrine = (OpforDoctrine)idx;
        _rulesetBox.AddChild(LabeledRow("OpFor Doctrine", docOpt));

        var roeOpt = new OptionButton();
        foreach (RoeState rs in Enum.GetValues<RoeState>()) roeOpt.AddItem(rs.ToString());
        roeOpt.Selected = (int)r.BlueRoe;
        roeOpt.ItemSelected += idx => r.BlueRoe = (RoeState)idx;
        _rulesetBox.AddChild(LabeledRow("Blue ROE", roeOpt));

        _rulesetBox.AddChild(S.MakeDivider());
        _rulesetBox.AddChild(S.MakeLabel("REALISM SYSTEM TOGGLES", 11, S.Friendly));

        AddCheck(_rulesetBox, "Dark Ocean: EMCON Discipline", r.EmconEnabled, v => r.EmconEnabled = v);
        AddCheck(_rulesetBox, "Dark Ocean: Passive Sonar Bearing-Only", r.PassiveSonarBearingOnly, v => r.PassiveSonarBearingOnly = v);
        AddCheck(_rulesetBox, "Dark Ocean: ESM -> TrackFiles", r.EsmFeedsTrackFiles, v => r.EsmFeedsTrackFiles = v);
        AddCheck(_rulesetBox, "Dark Ocean: ROE & PID Enforcement", r.RoeEnforced, v => r.RoeEnforced = v);
        AddCheck(_rulesetBox, "Kill-Web: CEC Horizon & Channels", r.CecEnforceHorizonAndChannels, v => r.CecEnforceHorizonAndChannels = v);
        AddCheck(_rulesetBox, "Kill-Web: Fight-Hurt DC & Load-Shed", r.FightHurtEnabled, v => r.FightHurtEnabled = v);
        AddCheck(_rulesetBox, "PESTO Fleet Readiness & CASREPs", r.PestoEnabled, v => r.PestoEnabled = v);
        AddCheck(_rulesetBox, "Theater: Fuel & Ammo Endurance", r.EnforceFuelAndAmmo, v => r.EnforceFuelAndAmmo = v);
        AddCheck(_rulesetBox, "Theater: EABO Auto-Scoot", r.EaboAutoScoot, v => r.EaboAutoScoot = v);
        AddCheck(_rulesetBox, "Theater: True WSM Sub Comms", r.EnforceSubComms, v => r.EnforceSubComms = v);
        AddCheck(_rulesetBox, "Theater: SATVUL Orbital ISR", r.SatvulEnabled, v => r.SatvulEnabled = v);
        AddCheck(_rulesetBox, "Air Wing: Fuel, Loadouts & Deck Ops", r.AirWingEnforceFuelAndDeckOps, v => r.AirWingEnforceFuelAndDeckOps = v);
        AddCheck(_rulesetBox, "Adaptive OpFor AI Director", r.OpforEnabled, v => r.OpforEnabled = v);
    }

    private void SyncOpordAndObjectivesTab()
    {
        if (_opordObjBox == null) return;
        ClearBox(_opordObjBox);
        Draft.Meta ??= new ScenarioMeta();
        Draft.Meta.BriefingOpord ??= new OpordBriefing();

        _opordObjBox.AddChild(S.MakeLabel("SCENARIO METADATA & OPORD", 11, S.Friendly));

        var idEdit = new LineEdit { Text = Draft.Meta.Id };
        idEdit.TextChanged += t => { Draft.Meta.Id = t; UpdateTopCounts(); };
        _opordObjBox.AddChild(LabeledRow("Scenario ID", idEdit));

        var titleEdit = new LineEdit { Text = Draft.Meta.Title };
        titleEdit.TextChanged += t => Draft.Meta.Title = t;
        _opordObjBox.AddChild(LabeledRow("Title", titleEdit));

        var diffEdit = new LineEdit { Text = Draft.Meta.DifficultyTag };
        diffEdit.TextChanged += t => Draft.Meta.DifficultyTag = t;
        _opordObjBox.AddChild(LabeledRow("Focus Tag", diffEdit));

        var sitEdit = new TextEdit { Text = Draft.Meta.BriefingOpord.Situation, CustomMinimumSize = new Vector2(0, 54) };
        sitEdit.TextChanged += () => Draft.Meta.BriefingOpord.Situation = sitEdit.Text;
        _opordObjBox.AddChild(S.MakeLabel("Situation", 10, S.TextMuted));
        _opordObjBox.AddChild(sitEdit);

        var misEdit = new TextEdit { Text = Draft.Meta.BriefingOpord.Mission, CustomMinimumSize = new Vector2(0, 48) };
        misEdit.TextChanged += () => Draft.Meta.BriefingOpord.Mission = misEdit.Text;
        _opordObjBox.AddChild(S.MakeLabel("Mission", 10, S.TextMuted));
        _opordObjBox.AddChild(misEdit);

        var intelEdit = new TextEdit { Text = Draft.Meta.BriefingOpord.IntelEstimate, CustomMinimumSize = new Vector2(0, 48) };
        intelEdit.TextChanged += () => Draft.Meta.BriefingOpord.IntelEstimate = intelEdit.Text;
        _opordObjBox.AddChild(S.MakeLabel("Uncertain J2 Intel Estimate", 10, S.TextMuted));
        _opordObjBox.AddChild(intelEdit);

        _opordObjBox.AddChild(S.MakeDivider());
        _opordObjBox.AddChild(S.MakeLabel($"VICTORY OBJECTIVES ({Draft.Objectives.Count})", 11, S.Unknown));

        for (int i = 0; i < Draft.Objectives.Count; i++)
        {
            int idx = i;
            var obj = Draft.Objectives[i];
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 6);
            var lbl = S.MakeLabel($"[{obj.Kind}] {obj.Description}", 11, S.TextPrimary);
            lbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            lbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            var del = S.MakeButton("×", S.Hostile);
            del.CustomMinimumSize = new Vector2(24, 24);
            del.Pressed += () => RemoveObjective(idx);
            row.AddChild(lbl);
            row.AddChild(del);
            _opordObjBox.AddChild(row);
        }

        // Quick Add Objective row
        var addRow = new HBoxContainer();
        addRow.AddThemeConstantOverride("separation", 4);
        var kindOpt = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        foreach (ObjectiveKind k in Enum.GetValues<ObjectiveKind>()) kindOpt.AddItem(k.ToString());
        var targetEdit = new LineEdit { PlaceholderText = "houbei / ddg51", CustomMinimumSize = new Vector2(100, 0) };
        var btnAdd = S.MakeButton("+ ADD", S.HealthGood);
        btnAdd.Pressed += () =>
        {
            var kind = (ObjectiveKind)kindOpt.Selected;
            int side = kind is ObjectiveKind.DestroyUnitOrClass or ObjectiveKind.NeutralizeSite ? 1 : 0;
            float dur = kind == ObjectiveKind.TimeLimitSec ? 1200f : kind == ObjectiveKind.HoldZone ? 300f : 0f;
            AddObjective(kind, side, targetEdit.Text, durationSec: dur);
        };
        addRow.AddChild(kindOpt);
        addRow.AddChild(targetEdit);
        addRow.AddChild(btnAdd);
        _opordObjBox.AddChild(addRow);
    }

    // =========================================================================
    // Viewport Picking & Rendering
    // =========================================================================

    private bool TryRaycastSea(Vector2 screenPos, out Vector3 worldPos)
    {
        worldPos = Vector3.Zero;
        if (Camera == null || !IsInstanceValid(Camera)) return false;
        Vector3 origin = Camera.ProjectRayOrigin(screenPos);
        Vector3 dir = Camera.ProjectRayNormal(screenPos);
        if (MathF.Abs(dir.Y) < 1e-4f) return false;
        float t = -origin.Y / dir.Y;
        if (t <= 0f || t > 120000f) return false;
        worldPos = origin + dir * t;
        worldPos.Y = 0f;
        return true;
    }

    private int FindNearestUnitOnScreen(Vector2 screenPos, float maxDistPx = 28f)
    {
        if (Camera == null || !IsInstanceValid(Camera)) return -1;
        int best = -1;
        float bestD2 = maxDistPx * maxDistPx;
        for (int i = 0; i < Draft.Units.Count; i++)
        {
            Vector3 wp = Draft.Units[i].Position;
            if (Camera.IsPositionBehind(wp)) continue;
            Vector2 sp = Camera.UnprojectPosition(wp);
            float d2 = sp.DistanceSquaredTo(screenPos);
            if (d2 < bestD2) { bestD2 = d2; best = i; }
        }
        return best;
    }

    private void HandleViewportInput(InputEvent ev)
    {
        if (!Visible) return;
        if (ev is InputEventMouseButton mb)
        {
            if (mb.ButtonIndex == MouseButton.Left)
            {
                if (mb.Pressed)
                {
                    int hit = FindNearestUnitOnScreen(mb.Position);
                    if (hit >= 0)
                    {
                        SelectedUnitIndex = hit;
                        SelectedMinefieldIndex = -1;
                        _draggingUnit = true;
                        SyncInspectorAndCounts();
                    }
                    else if (TryRaycastSea(mb.Position, out var wp))
                    {
                        if (SelectedPaletteToken == "minefield_influence")
                            PlaceMinefield(SelectedSide == 2 ? 1 : SelectedSide, MineKind.Influence, wp);
                        else if (SelectedPaletteToken == "minefield_captor")
                            PlaceMinefield(SelectedSide == 2 ? 1 : SelectedSide, MineKind.Captor, wp);
                        else
                            PlaceUnit(SelectedSide, SelectedPaletteToken, wp);
                    }
                }
                else
                {
                    _draggingUnit = false;
                }
            }
            else if (mb.Pressed && SelectedUnit != null && (mb.ButtonIndex == MouseButton.WheelUp || mb.ButtonIndex == MouseButton.WheelDown))
            {
                RotateUnit(SelectedUnitIndex, mb.ButtonIndex == MouseButton.WheelUp ? 15f : -15f);
            }
        }
        else if (ev is InputEventMouseMotion mm && _draggingUnit && SelectedUnit != null)
        {
            if (TryRaycastSea(mm.Position, out var wp))
                MoveUnit(SelectedUnitIndex, wp);
        }
    }

    private void DrawViewportOverlay(Control canvas)
    {
        if (Camera == null || !IsInstanceValid(Camera)) return;
        Font font = ThemeDB.FallbackFont;

        // Draw minefield rectangles
        for (int i = 0; i < Draft.Minefields.Count; i++)
        {
            var mf = Draft.Minefields[i];
            var b = mf.Bounds;
            Vector3[] corners =
            {
                new(b.X, 0f, b.Z),
                new(b.X + b.Width, 0f, b.Z),
                new(b.X + b.Width, 0f, b.Z + b.Height),
                new(b.X, 0f, b.Z + b.Height),
            };
            if (corners.Any(c => Camera.IsPositionBehind(c))) continue;
            var pts = corners.Select(c => Camera.UnprojectPosition(c)).ToArray();
            Color col = i == SelectedMinefieldIndex ? Colors.White : S.Unknown;
            for (int e = 0; e < 4; e++)
                canvas.DrawLine(pts[e], pts[(e + 1) % 4], col, 2f);
            Vector2 center = (pts[0] + pts[2]) * 0.5f;
            canvas.DrawString(font, center + new Vector2(-45, 0), $"{mf.Name} ({mf.MineCount})", HorizontalAlignment.Left, -1, 11, col);
        }

        // Draw placed unit markers
        for (int i = 0; i < Draft.Units.Count; i++)
        {
            var u = Draft.Units[i];
            Vector3 wp = u.Position;
            if (Camera.IsPositionBehind(wp)) continue;
            Vector2 sp = Camera.UnprojectPosition(wp);
            Color col = SideColor(u.Side);
            bool sel = i == SelectedUnitIndex;

            if (sel)
                canvas.DrawArc(sp, 18f, 0f, Mathf.Tau, 24, Colors.White, 2f);
            canvas.DrawCircle(sp, 7f, col);

            float rad = Mathf.DegToRad(u.HeadingDeg);
            Vector3 fwd = wp + new Vector3(MathF.Sin(rad) * 350f, 0f, -MathF.Cos(rad) * 350f);
            if (!Camera.IsPositionBehind(fwd))
            {
                Vector2 spFwd = Camera.UnprojectPosition(fwd);
                Vector2 dir2 = (spFwd - sp).Normalized();
                canvas.DrawLine(sp, sp + dir2 * 24f, col, 2f);
            }
            canvas.DrawString(font, sp + new Vector2(12, -4), $"{u.Callsign} [{u.ClassId}]", HorizontalAlignment.Left, -1, 11, sel ? Colors.White : col);
        }
    }

    private sealed partial class EditorViewportOverlay : Control
    {
        private readonly ScenarioEditor _owner;
        public EditorViewportOverlay(ScenarioEditor owner)
        {
            _owner = owner;
            SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            MouseFilter = MouseFilterEnum.Pass;
        }
        public override void _GuiInput(InputEvent ev) => _owner.HandleViewportInput(ev);
        public override void _Draw() => _owner.DrawViewportOverlay(this);
    }

    // =========================================================================
    // Helpers
    // =========================================================================

    private void SetStatus(string msg)
    {
        if (_topStatusLbl != null) _topStatusLbl.Text = msg;
    }

    private static Color SideColor(int side) => side == 0 ? S.Friendly : side == 1 ? S.Hostile : S.Neutral;

    private static bool IsFixedWing(string cls) =>
        ScenarioDefinition.NormalizeClassId(cls) is "p8" or "mv22" or "j11" or "jh7" or "h6";

    private static bool IsGroundUnit(string cls) =>
        ScenarioDefinition.NormalizeClassId(cls) is "jltv" or "nmesis" or "gator" or "yj83_tel" or "shahed_launcher" or "fuel_tanker" or "munitions_truck";

    private static string SanitizeFileId(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "custom_operation";
        var chars = raw.Trim().ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) || c == '_' || c == '-' ? c : '_').ToArray();
        string res = new string(chars).Trim('_');
        return string.IsNullOrEmpty(res) ? "custom_operation" : res;
    }

    private static HBoxContainer LabeledRow(string label, Control field)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 6);
        var l = S.MakeLabel(label, 11, S.TextMuted);
        l.CustomMinimumSize = new Vector2(106, 0);
        field.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        row.AddChild(l);
        row.AddChild(field);
        return row;
    }

    private static void AddCheck(VBoxContainer parent, string text, bool initial, Action<bool> onToggled)
    {
        var cb = new CheckBox { Text = text, ButtonPressed = initial };
        cb.AddThemeFontSizeOverride("font_size", 11);
        cb.AddThemeColorOverride("font_color", S.TextPrimary);
        cb.Toggled += on => onToggled(on);
        parent.AddChild(cb);
    }

    private static void AddKv(VBoxContainer parent, string key, string value, Color col)
    {
        var row = S.MakeKvRow(key, out var valLbl, col);
        valLbl.Text = value;
        parent.AddChild(row);
    }

    private static void ClearBox(VBoxContainer box)
    {
        if (box == null) return;
        foreach (Node ch in box.GetChildren())
            ch.QueueFree();
    }
}
