using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using NavalWargame.Sensors.Satvul;
using NavalWargame.Ui.Tactical;
using NavalWargame.Weapons.Doctrine;
using NavalWargame.World;
using NavalWargame.World.Campaign;
using NavalWargame.World.Scenarios;
using S = NavalWargame.Ui.Tactical.TacticalStyle;

namespace NavalWargame.Ui.Scenarios;

/// <summary>
/// Pre-H-Hour Commander's OPORD Briefing Room featuring a 4-tab military layout:
/// <list type="bullet">
///   <item><c>SITUATION &amp; INTEL</c> — uncertain OPORD intelligence estimate only (never leaks Red ground truth).</item>
///   <item><c>ENVIRONMENT &amp; SATVUL</c> — weather, sea state, thermocline depth, and upcoming enemy satellite pass windows.</item>
///   <item><c>ROE &amp; RULESET</c> — active realism switches and ROE card.</item>
///   <item><c>BLUE OOB</c> — starting friendly fleet, fuel, ammo/VLS loadouts, airbases, and ATO orbits.</item>
/// </list>
/// Exposes both <c>ENTER PRE-H-HOUR PLANNING</c> (paused at <c>T-00:00</c>) and <c>LAUNCH IMMEDIATELY</c>.
/// </summary>
public partial class OpordBriefingScreen : Control
{
    public string ScenarioPath { get; private set; } = "";
    public ScenarioDefinition Scenario { get; private set; }
    public CampaignMode SelectedCampaignMode { get; private set; } = CampaignMode.CompressedOperational;
    public int ActiveTabIndex { get; private set; }

    public event Action BackRequested;
    /// <summary>Raised when commander launches: <c>(path, definition, campaignMode, preHHourPause)</c>.</summary>
    public event Action<string, ScenarioDefinition, CampaignMode, bool> LaunchRequested;

    private Label _titleLbl;
    private Label _tagLbl;
    private Label _paceLbl;
    private PanelContainer _tagBadge;

    private readonly Button[] _tabButtons = new Button[4];
    private readonly Control[] _tabPages = new Control[4];

    private static readonly string[] TabNames =
    {
        "1 · SITUATION & INTEL",
        "2 · ENVIRONMENT & SATVUL",
        "3 · ROE & RULESET",
        "4 · BLUE OOB",
    };

    private VBoxContainer _sitMissionCol;
    private VBoxContainer _intelCol;
    private VBoxContainer _envLeftCol;
    private VBoxContainer _satvulRightCol;
    private VBoxContainer _roeLeftCol;
    private VBoxContainer _rulesetRightCol;
    private VBoxContainer _blueOobCol;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;
        ProcessMode = ProcessModeEnum.Always;
        Theme = S.GetBaseTheme();
        BuildUi();
        if (Scenario != null)
            PopulateAllTabs();
    }

    public void SetScenario(string path, ScenarioDefinition def, CampaignMode mode)
    {
        ScenarioPath = path ?? "";
        Scenario = def ?? new ScenarioDefinition();
        SelectedCampaignMode = mode;
        if (_titleLbl != null)
            PopulateAllTabs();
    }

    public void SelectTab(int idx)
    {
        ActiveTabIndex = Mathf.Clamp(idx, 0, TabNames.Length - 1);
        for (int i = 0; i < TabNames.Length; i++)
        {
            bool active = i == ActiveTabIndex;
            if (_tabPages[i] != null) _tabPages[i].Visible = active;
            if (_tabButtons[i] != null)
            {
                _tabButtons[i].AddThemeStyleboxOverride("normal", S.ButtonBox(active ? S.CommandCyan : S.StructuralSteel, active));
                _tabButtons[i].AddThemeColorOverride("font_color", active ? S.TextPrimary : S.TextMuted);
            }
        }
    }

    private void BuildUi()
    {
        var backdrop = new ColorRect
        {
            Color = new Color(0.015f, 0.024f, 0.038f, 0.88f),
            MouseFilter = MouseFilterEnum.Stop,
        };
        backdrop.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(backdrop);

        var center = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
        center.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(center);

        var frame = new PanelContainer
        {
            CustomMinimumSize = new Vector2(1220, 740),
            MouseFilter = MouseFilterEnum.Stop,
        };
        frame.AddThemeStyleboxOverride("panel", S.PanelBox(S.PanelBorder, S.PanelBgDeep, 4, 16));
        center.AddChild(frame);

        var root = new VBoxContainer();
        root.AddThemeConstantOverride("separation", 10);
        frame.AddChild(root);

        // Header
        var hdr = new HBoxContainer();
        hdr.AddThemeConstantOverride("separation", 10);

        var btnBack = S.MakeNeutralButton("← SCENARIOS");
        btnBack.CustomMinimumSize = new Vector2(118, 34);
        btnBack.Pressed += () => BackRequested?.Invoke();
        hdr.AddChild(btnBack);

        _tagBadge = new PanelContainer { CustomMinimumSize = new Vector2(96, 30) };
        _tagLbl = S.MakeSectionHeader("TAO", S.CommandCyan);
        _tagLbl.HorizontalAlignment = HorizontalAlignment.Center;
        _tagLbl.VerticalAlignment = VerticalAlignment.Center;
        _tagBadge.AddChild(_tagLbl);
        hdr.AddChild(_tagBadge);

        var titleCol = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        titleCol.AddThemeConstantOverride("separation", 1);
        _titleLbl = S.MakeHeading("OPORD COMMANDER'S BRIEFING", 21, S.TextPrimary, bold: true);
        _paceLbl = S.MakeMonoLabel("PRE-H-HOUR OPERATIONAL ORDER", 11, S.CommandCyan);
        titleCol.AddChild(_titleLbl);
        titleCol.AddChild(_paceLbl);
        hdr.AddChild(titleCol);

        root.AddChild(hdr);
        root.AddChild(S.MakeDivider());

        // Tab bar
        var tabBar = new HBoxContainer();
        tabBar.AddThemeConstantOverride("separation", 8);
        for (int i = 0; i < TabNames.Length; i++)
        {
            int tabIdx = i;
            var btn = S.MakeButton(TabNames[i], S.Friendly, i == 0);
            btn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            btn.CustomMinimumSize = new Vector2(0, 34);
            btn.Pressed += () => SelectTab(tabIdx);
            _tabButtons[i] = btn;
            tabBar.AddChild(btn);
        }
        root.AddChild(tabBar);

        // Tab content host
        var contentHost = new PanelContainer
        {
            SizeFlagsVertical = SizeFlags.ExpandFill,
        };
        contentHost.AddThemeStyleboxOverride("panel", S.PanelBox(S.PanelBorder, S.PanelBg, 4, 12));
        root.AddChild(contentHost);

        var stack = new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        contentHost.AddChild(stack);

        // Page 0: SITUATION & INTEL
        _tabPages[0] = BuildTwoColumnScrollPage(out _sitMissionCol, out _intelCol);
        stack.AddChild(_tabPages[0]);

        // Page 1: ENVIRONMENT & SATVUL
        _tabPages[1] = BuildTwoColumnScrollPage(out _envLeftCol, out _satvulRightCol);
        stack.AddChild(_tabPages[1]);

        // Page 2: ROE & RULESET
        _tabPages[2] = BuildTwoColumnScrollPage(out _roeLeftCol, out _rulesetRightCol);
        stack.AddChild(_tabPages[2]);

        // Page 3: BLUE OOB
        var oobScroll = new ScrollContainer
        {
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        oobScroll.SetAnchorsPreset(LayoutPreset.FullRect);
        _blueOobCol = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _blueOobCol.AddThemeConstantOverride("separation", 10);
        oobScroll.AddChild(_blueOobCol);
        _tabPages[3] = oobScroll;
        stack.AddChild(oobScroll);

        root.AddChild(S.MakeDivider());

        // Bottom Launch Bar (Pre-H-Hour Planning + Launch Immediately)
        var launchBar = new HBoxContainer();
        launchBar.AddThemeConstantOverride("separation", 12);

        var hint = S.MakeLabel(
            "Pre-H-Hour Planning loads paused at T-00:00 to assign EMCON, DC Policy, WSM zones, OPTASKs, and ATO orbits before clicking COMMENCE OPS.",
            11, S.TextMuted);
        hint.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        hint.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        launchBar.AddChild(hint);

        var btnPlan = S.MakeButton("ENTER PRE-H-HOUR PLANNING", S.Unknown, primary: true);
        btnPlan.CustomMinimumSize = new Vector2(240, 44);
        btnPlan.Pressed += () => LaunchRequested?.Invoke(ScenarioPath, Scenario, SelectedCampaignMode, true);
        launchBar.AddChild(btnPlan);

        var btnLaunch = S.MakeButton("LAUNCH IMMEDIATELY", S.Friendly, primary: true);
        btnLaunch.CustomMinimumSize = new Vector2(205, 44);
        btnLaunch.Pressed += () => LaunchRequested?.Invoke(ScenarioPath, Scenario, SelectedCampaignMode, false);
        launchBar.AddChild(btnLaunch);

        root.AddChild(launchBar);
        SelectTab(0);
    }

    private static Control BuildTwoColumnScrollPage(out VBoxContainer leftCol, out VBoxContainer rightCol)
    {
        var split = new HBoxContainer();
        split.SetAnchorsPreset(LayoutPreset.FullRect);
        split.AddThemeConstantOverride("separation", 14);

        var leftScroll = new ScrollContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        leftCol = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        leftCol.AddThemeConstantOverride("separation", 10);
        leftScroll.AddChild(leftCol);

        var rightScroll = new ScrollContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        rightCol = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        rightCol.AddThemeConstantOverride("separation", 10);
        rightScroll.AddChild(rightCol);

        split.AddChild(leftScroll);
        split.AddChild(rightScroll);
        return split;
    }

    private void PopulateAllTabs()
    {
        var def = Scenario ?? new ScenarioDefinition();
        string tag = (def.Meta?.DifficultyTag ?? "TAO").ToUpperInvariant();
        Color tagColor = ScenarioBrowser.TagColor(tag);

        _tagLbl.Text = tag;
        _tagLbl.AddThemeColorOverride("font_color", tagColor);
        _tagBadge.AddThemeStyleboxOverride("panel",
            S.PanelBox(tagColor, new Color(tagColor.R * 0.18f, tagColor.G * 0.18f, tagColor.B * 0.18f, 0.92f), 4, 4));

        _titleLbl.Text = def.Meta?.Title ?? def.Meta?.Id ?? "OPORD BRIEFING";
        string paceStr = SelectedCampaignMode == CampaignMode.CompressedOperational
            ? "COMPRESSED OPERATIONAL (x0.15)"
            : "REALISTIC TRAINING (1:1)";
        _paceLbl.Text = $"AUTHOR: {def.Meta?.Author ?? "Naval Wargame"}   ·   PACE: {paceStr}   ·   SCHEMA v{def.SchemaVersion}";

        PopulateSituationAndIntel(def);
        PopulateEnvironmentAndSatvul(def);
        PopulateRoeAndRuleset(def);
        PopulateBlueOob(def);
    }

    private void PopulateSituationAndIntel(ScenarioDefinition def)
    {
        ClearBox(_sitMissionCol);
        ClearBox(_intelCol);

        var opord = def.Meta?.BriefingOpord ?? new OpordBriefing();

        _sitMissionCol.AddChild(MakeSectionCard("1 · SITUATION", opord.Situation, S.Friendly));
        _sitMissionCol.AddChild(MakeSectionCard("2 · MISSION", opord.Mission, S.HealthGood));
        _sitMissionCol.AddChild(MakeSectionCard("3 · EXECUTION", opord.Execution, S.RouteCyan));

        // Mission Objectives card
        var objCard = MakeContainerCard("MISSION OBJECTIVES", S.Unknown, out var objBody);
        foreach (var obj in def.Objectives)
        {
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 8);
            var reqLbl = S.MakeLabel(obj.Required ? "[PRIMARY]" : "[BONUS]", 10, obj.Required ? S.Unknown : S.TextMuted);
            reqLbl.CustomMinimumSize = new Vector2(68, 0);
            var desc = S.MakeLabel(!string.IsNullOrWhiteSpace(obj.Description) ? obj.Description : obj.Kind.ToString(), 12, S.TextPrimary);
            desc.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            desc.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            row.AddChild(reqLbl);
            row.AddChild(desc);
            objBody.AddChild(row);
        }
        _sitMissionCol.AddChild(objCard);

        // Right column: UNCERTAIN INTEL ESTIMATE ONLY (never inspects Red Units ground truth)
        var warnBanner = new PanelContainer();
        warnBanner.AddThemeStyleboxOverride("panel", S.PanelBox(S.Unknown, new Color(0.24f, 0.16f, 0.04f, 0.85f), 4, 8));
        var warnLbl = S.MakeLabel("FOG OF WAR · UNCONFIRMED J2 ESTIMATE — TRUE HOSTILE DISPOSITIONS CLASSIFIED", 11, S.Unknown);
        warnLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        warnBanner.AddChild(warnLbl);
        _intelCol.AddChild(warnBanner);

        _intelCol.AddChild(MakeSectionCard("J2 INTELLIGENCE ESTIMATE", opord.IntelEstimate, S.Hostile));

        var redCard = MakeContainerCard("ESTIMATED ADVERSARY ORDER OF BATTLE (UNCONFIRMED)", S.Hostile, out var redBody);
        if (opord.EstimatedRedOob != null && opord.EstimatedRedOob.Count > 0)
        {
            foreach (string line in opord.EstimatedRedOob)
            {
                var l = S.MakeLabel($"•  {line}", 12, S.TextPrimary);
                l.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                redBody.AddChild(l);
            }
        }
        else
        {
            redBody.AddChild(S.MakeLabel("No confirmed enemy OOB estimates available.", 12, S.TextMuted));
        }
        _intelCol.AddChild(redCard);
    }

    private void PopulateEnvironmentAndSatvul(ScenarioDefinition def)
    {
        ClearBox(_envLeftCol);
        ClearBox(_satvulRightCol);

        var env = def.Environment ?? new ScenarioEnvironment();
        var opord = def.Meta?.BriefingOpord ?? new OpordBriefing();
        var weatherRes = !string.IsNullOrWhiteSpace(env.WeatherFile) && ResourceLoader.Exists(env.WeatherFile)
            ? ResourceLoader.Load<WeatherSettings>(env.WeatherFile)
            : null;

        var metoc = MakeContainerCard("METOC & OCEANOGRAPHY", S.Friendly, out var metocBody);
        int estSeaState = env.SeaStateOverride ?? Mathf.Clamp(Mathf.RoundToInt(env.WindSpeedMs * 0.45f), 0, 8);
        AddKv(metocBody, "Theater Map Seed", env.MapSeed.ToString(), S.TextPrimary);
        AddKv(metocBody, "Weather Preset", weatherRes?.DisplayName ?? env.WeatherFile.GetFile().GetBaseName(), S.RouteCyan);
        AddKv(metocBody, "Local Start Time", $"{(int)env.StartHour:00}{(int)((env.StartHour % 1f) * 60f):00}L", S.TextPrimary);
        AddKv(metocBody, "Surface Wind", $"{env.WindSpeedMs:0.0} m/s @ {env.WindDirectionDeg:000}°", S.TextPrimary);
        AddKv(metocBody, "Estimated Sea State", $"SS {estSeaState}", estSeaState >= 5 ? S.HealthWarn : S.HealthGood);
        AddKv(metocBody, "Thermocline Depth", $"{env.ThermoclineDepthM:0} m", S.Friendly);
        if (weatherRes != null)
        {
            AddKv(metocBody, "Visual / Radar / IR",
                $"{weatherRes.Visibility:0.0} km  ·  {weatherRes.RadarRangeShare * 100f:0}%  ·  {weatherRes.InfraredRangeShare * 100f:0}%",
                S.TextPrimary);
        }
        _envLeftCol.AddChild(metoc);

        _envLeftCol.AddChild(MakeSectionCard("SVP & WEATHER BRIEF", opord.SvpWeatherSummary, S.RouteCyan));

        // SATVUL forecast card
        bool satOn = def.Ruleset?.SatvulEnabled ?? false;
        var satCard = MakeContainerCard(
            satOn ? "SATVUL · ENEMY ORBITAL ISR SCHEDULE (ACTIVE)" : "SATVUL · ORBITAL ISR (DISABLED)",
            satOn ? S.Hostile : S.TextMuted,
            out var satBody);

        if (!satOn)
        {
            var offLbl = S.MakeLabel("Enemy space-based ISR passes are disabled for this training exercise.", 12, S.TextMuted);
            offLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            satBody.AddChild(offLbl);
        }
        else
        {
            var rules = SatvulRules.Load();
            AddKv(satBody, "Constellation Period", $"{rules.DefaultOrbitPeriodSec / 60f:0} min LEO", S.Hostile);
            AddKv(satBody, "Pass Duration / Swath", $"{rules.PassDurationSec:0} s  ·  {rules.DefaultSwathWidthKm:0} km", S.Unknown);
            AddKv(satBody, "SAR Capability", "All-weather & night (defeats EMCON Alpha)", S.Hostile);
            AddKv(satBody, "ELINT Capability", "Active RF emitters only (defeated by EMCON Alpha)", S.HealthGood);
            satBody.AddChild(S.MakeDivider());

            satBody.AddChild(S.MakeLabel("PREDICTED OVERHEAD WINDOWS (T+00:00 TO T+90:00)", 11, S.Unknown));
            float startMin = env.StartHour * 60f;
            AddKv(satBody, "RED-ELINT-1 (RF Sweep)", $"T+08:00 – T+11:00  (EMCON ALPHA ADVISED)", S.HealthWarn);
            AddKv(satBody, "RED-SAR-1 (All-Weather)", $"T+22:00 – T+25:00  (DISPERSE / MINIMIZE WAKE)", S.Hostile);
            AddKv(satBody, "RED-EO-1 (Optical)",
                (env.StartHour >= 6f && env.StartHour <= 18f)
                    ? "T+45:00 – T+48:00  (CLOUD/STORM DEGRADED)"
                    : "BLOCKED BY NIGHTFALL (LOW LIGHT)",
                S.TextMuted);
            AddKv(satBody, "RED-ELINT-2 (Repeat)", $"T+68:00 – T+71:00  (EMCON ALPHA ADVISED)", S.HealthWarn);
            _ = startMin;
        }
        _satvulRightCol.AddChild(satCard);
    }

    private void PopulateRoeAndRuleset(ScenarioDefinition def)
    {
        ClearBox(_roeLeftCol);
        ClearBox(_rulesetRightCol);

        var r = def.Ruleset ?? new RulesetConfig();
        var opord = def.Meta?.BriefingOpord ?? new OpordBriefing();

        Color roeCol = r.BlueRoe switch
        {
            RoeState.WeaponsHold => S.Hostile,
            RoeState.WeaponsTight => S.Unknown,
            _ => S.HealthGood,
        };
        var roeCard = MakeContainerCard("STANDING RULES OF ENGAGEMENT (BLUE)", roeCol, out var roeBody);
        var stateLbl = S.MakeLabel(r.BlueRoe.ToString().ToUpperInvariant(), 22, roeCol);
        roeBody.AddChild(stateLbl);
        AddKv(roeBody, "ROE Enforcement", r.RoeEnforced ? "STRICT (GRADED)" : "ADVISORY", r.RoeEnforced ? S.Unknown : S.TextMuted);
        AddKv(roeBody, "Expected Red Posture", r.RedRoe.ToString().ToUpperInvariant(), S.Hostile);
        roeBody.AddChild(S.MakeDivider());
        var roeText = S.MakeLabel(!string.IsNullOrWhiteSpace(opord.RoeSummary) ? opord.RoeSummary : "Follow standing fleet ROE.", 12, S.TextPrimary);
        roeText.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        roeBody.AddChild(roeText);
        _roeLeftCol.AddChild(roeCard);

        var gradeCard = MakeContainerCard("WAR-COLLEGE TACTICAL GRADING WEIGHTS", S.Friendly, out var gradeBody);
        AddKv(gradeBody, "Mission Outcome", "40 pts", S.TextPrimary);
        AddKv(gradeBody, "ROE Compliance (Zero Neutral / PID)", "20 pts", S.Unknown);
        AddKv(gradeBody, "Magazine Efficiency (SM-6 / NSM Ratio)", "20 pts", S.RouteCyan);
        AddKv(gradeBody, "EMCON & Logistics Discipline", "20 pts", S.HealthGood);
        _roeLeftCol.AddChild(gradeCard);

        // Active Realism Ruleset Matrix
        var matCard = MakeContainerCard("ACTIVE REALISM RULESET MATRIX", S.Friendly, out var matBody);
        AddToggleRow(matBody, "EMCON Discipline & Blink Cycles", r.EmconEnabled);
        AddToggleRow(matBody, "Passive Sonar Bearing-Only (TMA)", r.PassiveSonarBearingOnly);
        AddToggleRow(matBody, "ESM LOB Cross-Fix -> TrackFiles", r.EsmFeedsTrackFiles);
        AddToggleRow(matBody, "ROE & Positive ID Enforcement", r.RoeEnforced);
        AddToggleRow(matBody, "CEC Horizon & Fire-Control Channels", r.CecEnforceHorizonAndChannels);
        AddToggleRow(matBody, "Fight-Hurt DC, Load-Shed & Cook-Off", r.FightHurtEnabled);
        AddToggleRow(matBody, "PESTO Fleet Readiness & CASREPs", r.PestoEnabled);
        AddToggleRow(matBody, "Theater Fuel & Magazine Endurance", r.EnforceFuelAndAmmo);
        AddToggleRow(matBody, "EABO Shoot-and-Scoot Counter-Battery", r.EaboAutoScoot);
        AddToggleRow(matBody, "True WSM Submarine Comms Lockout", r.EnforceSubComms);
        AddToggleRow(matBody, "SATVUL Enemy Orbital ISR Passes", r.SatvulEnabled);
        AddToggleRow(matBody, "Air Wing Fuel, Loadouts & Deck Ops", r.AirWingEnforceFuelAndDeckOps);
        AddToggleRow(matBody, $"Adaptive OpFor AI ({r.OpforDoctrine})", r.OpforEnabled);
        _rulesetRightCol.AddChild(matCard);
    }

    private void PopulateBlueOob(ScenarioDefinition def)
    {
        ClearBox(_blueOobCol);

        var blueUnits = def.Units.Where(u => u.Side == 0).ToList();
        var fleetCard = MakeContainerCard($"BLUE TASK FORCE ORDER OF BATTLE ({blueUnits.Count} UNITS)", S.Friendly, out var fleetBody);
        var pestoBanner = S.MakeMonoLabel(
            def.Ruleset.PestoEnabled
                ? "PESTO READINESS: ACTIVE — INSPECT FLEET MATRIX VIA MOC (PESTO) UPON LAUNCH"
                : "PESTO READINESS: DISABLED — ALL UNITS AT NOMINAL BASELINE",
            10, def.Ruleset.PestoEnabled ? S.CommandCyan : S.TextMuted, medium: true);
        fleetBody.AddChild(pestoBanner);

        // Header row
        fleetBody.AddChild(MakeOobRow("CALLSIGN", "CLASS", "EMCON", "FUEL", "AMMO / VLS", "POLICY / STANDING ORDER", isHeader: true));
        fleetBody.AddChild(S.MakeDivider());

        foreach (var u in blueUnits)
        {
            string cls = ScenarioDefinition.NormalizeClassId(u.ClassId).ToUpperInvariant();
            string emcon = u.StartingEmcon?.ToString().ToUpperInvariant() ?? "DEFAULT";
            string fuel = $"{u.FuelShare * 100f:0}%";
            string ammo = $"{u.AmmoShare * 100f:0}%";
            string order = u.WsmZone != null
                ? $"WSM: {u.WsmZone.Name} ({u.WsmZone.PatrolDepthM:0} m)"
                : u.OptaskOrder != null
                    ? $"OPTASK: {u.OptaskOrder.Kind} ({u.OptaskOrder.Label})"
                    : $"DC: {u.DcPolicy} / {u.LoadShedPolicy}";
            fleetBody.AddChild(MakeOobRow(u.Callsign, cls, emcon, fuel, ammo, order, isHeader: false));
        }
        _blueOobCol.AddChild(fleetCard);

        // Friendly Airbases & Squadrons
        var blueBases = def.Airbases.Where(a => a.Side == 0).ToList();
        if (blueBases.Count > 0)
        {
            var abCard = MakeContainerCard($"FRIENDLY AIRBASES & CARRIER DECKS ({blueBases.Count})", S.RouteCyan, out var abBody);
            foreach (var ab in blueBases)
            {
                string sqList = string.Join(", ", ab.Squadrons.Select(sq => $"{sq.Count}x {sq.Callsign}{(sq.Alert5 ? " [ALERT-5]" : "")}"));
                AddKv(abBody, $"{ab.Name} ({ab.Kind})", string.IsNullOrEmpty(sqList) ? "No squadrons" : sqList, S.TextPrimary);
            }
            _blueOobCol.AddChild(abCard);
        }

        // Friendly ATO Missions
        var blueAto = def.AtoMissions.Where(m => m.Side == 0).ToList();
        if (blueAto.Count > 0)
        {
            var atoCard = MakeContainerCard($"PRE-TASKED FRIENDLY ATO ORBITS ({blueAto.Count})", S.Unknown, out var atoBody);
            foreach (var m in blueAto)
                AddKv(atoBody, $"{m.Name} ({m.Kind})", $"Alt {m.OrbitAltitudeM:0} m  ·  {(m.KeepContinuous ? "CONTINUOUS RELIEF" : "SINGLE SORTIE")}", S.TextPrimary);
            _blueOobCol.AddChild(atoCard);
        }
    }

    private static HBoxContainer MakeOobRow(string c1, string c2, string c3, string c4, string c5, string c6, bool isHeader)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 10);
        Color col = isHeader ? S.TextMuted : S.TextPrimary;
        int sz = isHeader ? 10 : 12;

        row.AddChild(MakeFixedCell(c1, 220, sz, isHeader ? S.TextMuted : S.Friendly));
        row.AddChild(MakeFixedCell(c2, 110, sz, col));
        row.AddChild(MakeFixedCell(c3, 90, sz, col));
        row.AddChild(MakeFixedCell(c4, 70, sz, col));
        row.AddChild(MakeFixedCell(c5, 95, sz, col));
        var last = S.MakeLabel(c6, sz, isHeader ? S.TextMuted : S.RouteCyan);
        last.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        row.AddChild(last);
        return row;
    }

    private static Label MakeFixedCell(string text, float width, int size, Color color)
    {
        var l = S.MakeLabel(text, size, color);
        l.CustomMinimumSize = new Vector2(width, 0);
        return l;
    }

    private static PanelContainer MakeSectionCard(string heading, string bodyText, Color accent)
    {
        var card = MakeContainerCard(heading, accent, out var body);
        var l = S.MakeLabel(!string.IsNullOrWhiteSpace(bodyText) ? bodyText : "—", 12, S.TextPrimary);
        l.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        body.AddChild(l);
        return card;
    }

    private static PanelContainer MakeContainerCard(string heading, Color accent, out VBoxContainer body)
    {
        var card = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        card.AddThemeStyleboxOverride("panel", S.PanelBox(accent, S.PanelHeaderBg, 4, 10));
        body = new VBoxContainer();
        body.AddThemeConstantOverride("separation", 6);
        body.AddChild(S.MakeLabel(heading, 11, accent));
        body.AddChild(S.MakeDivider());
        card.AddChild(body);
        return card;
    }

    private static void AddKv(VBoxContainer parent, string key, string value, Color valueColor)
    {
        var row = S.MakeKvRow(key, out var valLbl, valueColor);
        valLbl.Text = value;
        parent.AddChild(row);
    }

    private static void AddToggleRow(VBoxContainer parent, string label, bool enabled)
    {
        var row = S.MakeKvRow(label, out var valLbl, enabled ? S.HealthGood : S.TextDim);
        valLbl.Text = enabled ? "ACTIVE" : "OFF";
        parent.AddChild(row);
    }

    private static void ClearBox(VBoxContainer box)
    {
        if (box == null) return;
        foreach (Node ch in box.GetChildren())
            ch.QueueFree();
    }
}
