using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using NavalWargame.Aircraft.Airbase;
using NavalWargame.Aircraft.Ato;
using NavalWargame.Sensors.Emcon;
using NavalWargame.Sensors.Radar;
using NavalWargame.Sensors.Sonar;
using NavalWargame.Ships;
using NavalWargame.Ships.Hulls;
using NavalWargame.Ships.Readiness;
using NavalWargame.Ui.Readiness;
using NavalWargame.Weapons;
using NavalWargame.Weapons.Doctrine;
using S = NavalWargame.Ui.Tactical.TacticalStyle;

namespace NavalWargame.Ui.Tactical;

/// <summary>
/// Top-right Own-Ship Console for the currently selected friendly ship.
/// Displays:
///   - Top-down hull model colored live by <see cref="HullState.Sections"/> health (with fire &amp; flooding indicators)
///   - Equipment / ship-system health grid (<see cref="HullState.Systems"/>)
///   - Status readout (course, ordered heading, speed, mission/condition, NSM readiness)
///   - Function buttons at the bottom (FIRE MISSION opens the Fire Mission Planner)
/// Stays selected until deselected or switched to another own-side ship.
/// </summary>
public partial class OwnShipConsole : PanelContainer
{
    public const float ConsoleWidth = 340f;

    public Func<Ship, NsmLauncher> FindNsmLauncher;
    public Func<RadarTrack> GetSelectedTrack;
    public event Action Closed;
    public event Action<Ship> FireMissionRequested;
    public event Action<Ship> AaEngageShipRequested;
    public event Action<Ship> DesignateAawDefenderRequested;
    public event Action<Aircraft.Aircraft> AircraftFireMissionRequested;
    public event Action<Aircraft.Aircraft> AaEngageAircraftRequested;
    public event Action<Aircraft.Helicopter> HeloFireMissionRequested;
    public event Action<Vehicles.NmesisVehicle> NmesisFireMissionRequested;
    public event Action PatrolBoxRequested;
    public event Action<SonobuoyPattern, SonobuoyType, bool> SonobuoyPlacementRequested;
    public event Action<Ship> AircraftControlRequested;
    public event Action<Aircraft.Helicopter> HeloControlRequested;
    public event Action<Aircraft.Helicopter> HeloMk54Requested;
    public event Action<Submarine> FireTorpedoRequested;
    public event Action<Ship> FireSm6Requested;
    public event Action<Ship> DoctrineRequested;
    public event Action ConvoyLeaderRequested;
    /// <summary>Raised when the player clicks the compact PESTO strip or READINESS DETAILS (ship, tabIndex).</summary>
    public event Action<Ship, int> ReadinessDetailsRequested;

    public Ship OwnShip { get; private set; }
    public AirbaseController OwnAirbase { get; private set; }
    public Aircraft.Aircraft OwnAircraft { get; private set; }
    public Aircraft.Helicopter OwnHelo { get; private set; }
    public Vehicles.NmesisVehicle OwnNmesis { get; private set; }
    public Vehicles.JltvVehicle OwnJltv { get; private set; }

    private Label _nameLbl, _classLbl, _hullSummary, _unitStatusBadge;
    private Button _renameBtn;
    private Button _btnExpandToggle;
    private ScrollContainer _expandedScroll;
    private VBoxContainer _expandedHost;
    private ScrollContainer _sysScroll;
    private bool _isExpanded;
    public bool IsExpanded => _isExpanded;

    public void SetExpanded(bool expanded)
    {
        _isExpanded = expanded;
        if (_expandedScroll != null) _expandedScroll.Visible = _isExpanded;
        if (_expandedHost != null) _expandedHost.Visible = _isExpanded;
        if (_sysScroll != null) _sysScroll.CustomMinimumSize = new Vector2(0, _isExpanded ? 148 : 88);
        if (_btnExpandToggle != null)
        {
            _btnExpandToggle.Text = _isExpanded ? "COMPACT SUMMARY  ▴" : "OPEN UNIT CONTROL  ▾";
            _btnExpandToggle.AddThemeStyleboxOverride("normal", S.ButtonBox(_isExpanded ? S.StructuralSteel : S.CommandCyan, !_isExpanded));
        }
        if (Visible) { Refresh(); CallDeferred(MethodName.FitConsoleHeight); }
        FitConsoleHeight();
        CallDeferred(MethodName.FitConsoleHeight);
    }

    private void FitConsoleHeight()
    {
        if (!IsInsideTree()) return;
        if (!_isExpanded)
        {
            if (_expandedScroll != null) _expandedScroll.CustomMinimumSize = Vector2.Zero;
            CustomMinimumSize = new Vector2(ConsoleWidth, 0);
            ResetSize();
            return;
        }
        if (_expandedScroll != null && _expandedHost != null)
        {
            float vpH = GetViewportRect().Size.Y;
            float maxPanelH = Mathf.Max(320f, vpH - Position.Y - 24f);
            float expandedContentH = _expandedHost.GetCombinedMinimumSize().Y + 6f;
            // Temporarily collapse scroll min height to measure exact compact header+summary height
            _expandedScroll.CustomMinimumSize = Vector2.Zero;
            float nonExpandedH = GetCombinedMinimumSize().Y;
            float maxScrollH = Mathf.Max(120f, maxPanelH - nonExpandedH);
            _expandedScroll.CustomMinimumSize = new Vector2(0, Mathf.Min(expandedContentH, maxScrollH));
        }
        CustomMinimumSize = new Vector2(ConsoleWidth, 0);
        ResetSize();
    }

    /// <summary>Opens the ship registry for the selected ship (rename, renumber, swap identity).</summary>
    private void OpenRegistry()
    {
        if (OwnShip == null || !IsInstanceValid(OwnShip) || OwnShip.Markings == null) return;
        var host = GetParent() ?? this;
        host.GetNodeOrNull<ShipRegistryPanel>("ShipRegistryPanel")?.QueueFree();
        host.AddChild(new ShipRegistryPanel { Ship = OwnShip });
    }
    private Control _hullSectionBox, _pestoStripBox, _heloInfoBox, _nmesisControlBox, _jltvControlBox, _subControlBox, _sm6ControlBox, _doctrineControlBox;
    private Label _pestoStatusLbl, _pestoCasrepLbl, _pestoOverallVal;
    private readonly Label[] _pestoPillarVals = new Label[5];
    private readonly PestoUiStyle.PestoIconControl[] _pestoPillarIcons = new PestoUiStyle.PestoIconControl[5];
    private Control _pestoCellsRow;
    private Label _pestoDisabledLbl;
    private Button _btnNmesisDeploy, _btnNmesisLights, _btnJltvLights, _btnJltvCrew, _btnJltvMount;
    private Label _nmesisAlertLbl, _jltvAlertLbl;
    private OptionButton _doctrinePresetDropdown;
    private Button _btnDoctrineOpen, _btnDoctrineToggle;
    private Label _doctrineEmconLbl;
    private bool _syncingDoctrine;
    private Ship _builtDoctrineFor;
    private HullCanvas _hullCanvas;
    private GridContainer _systemsGrid;
    private readonly Dictionary<string, Label> _systemPills = new();
    private Label _courseVal, _speedVal, _missionVal, _linkVal, _weaponsVal;
    private Label _heloFuelVal, _heloPaxVal, _heloSpdVal, _heloAltVal;
    private HSlider _heloSpdSlider, _heloAltSlider;
    private Button _btnHeloRadar, _btnHeloFlir, _btnHeloSonar, _btnHeloMk54, _btnHeloDoorGun;
    private bool _syncingHelo, _dragHeloSpd, _dragHeloAlt;
    private Label _subDepthVal, _subAcousticVal, _sm6StatusLbl;
    private HSlider _subDepthSlider;
    private Button _btnSubSonar, _btnSubTorpedo, _btnSm6Variant, _btnSm6Mode, _btnSm6Fire;
    private bool _draggingDepth, _syncingDepth;
    private Control _speedControlBox;
    private HSlider _speedSlider;
    private Label _speedOrderVal;
    private bool _syncingSpeed, _draggingSpeed;
    private Button _btnPatrolBox, _btnFireMission, _btnAaEngage, _btnAawDefender, _btnAircraft, _btnHeloShutdown, _btnPaxMinus, _btnPaxPlus;
    private Node _builtSystemsFor;

    // Dark Ocean: Standing EMCON bar, Acoustic/SVP strip, and Air Sonobuoy drop strip
    private Control _emconBarBox, _acousticStripBox, _buoyStripBox;
    private Label _emconBlinkLbl, _acousticLayerLbl, _acousticCavLbl, _acousticTaLbl, _buoyCountLbl;
    private ProgressBar _acousticTaBar;
    private readonly Button[] _emconBtns = new Button[4];
    private Button _btnBuoyType, _btnBuoyDepth, _btnBuoySingle, _btnBuoyBarrier, _btnBuoyBox, _btnNulkaFire;
    private SonobuoyType _selectedBuoyType = SonobuoyType.Difar;
    private bool _selectedBuoyDeep = true;

    // Kill-Web Phase 6: Fight-Hurt Ship Services & Priority-Policy DC strip
    private Control _fightHurtBox;
    private ProgressBar _pwrBar, _cwBar;
    private Label _pwrVal, _cwVal, _lockersLbl, _magHeatBadge, _listLockBadge;
    private OptionButton _dcPolicyOpt, _loadShedOpt;
    private bool _syncingFightHurt;

    // Theater Campaign Phase 6: Fuel Endurance / UNREP readout & Submarine WSM panel
    private Control _fuelEnduranceBox;
    private Label _fuelEnduranceLbl, _unrepStatusLbl;
    private Label _subWsmBadge, _subWsmWindowLbl, _subWsmQueueLbl;
    private Button _btnSubVlf;

    // Air Wing & ATO Phase 5: Carrier / Airfield Deck Strip
    private Control _airbaseDeckBox;
    private Label _deckStateBadge, _deckWodBadge, _deckSlotsLbl, _deckTurnaroundLbl, _deckAlertLbl;
    private Button _btnScrambleAlert5;

    private sealed partial class HullCanvas : Control
    {
        public HullState State;
        public override void _Draw() => S.DrawHullDiagram(this, new Rect2(Vector2.Zero, GetRect().Size), State);
    }

    public override void _Ready()
    {
        CustomMinimumSize = new Vector2(ConsoleWidth, 0);
        SetAnchorsPreset(LayoutPreset.TopRight);
        GrowHorizontal = GrowDirection.Begin;
        OffsetLeft = -ConsoleWidth - 14f;
        OffsetRight = -14f;
        OffsetTop = 46f;
        MouseFilter = MouseFilterEnum.Stop;
        AddThemeStyleboxOverride("panel", S.PanelBox(S.PanelBorder, S.PanelBg, 3, 0));

        var outer = new VBoxContainer();
        outer.AddThemeConstantOverride("separation", 0);
        AddChild(outer);

        // ---- Paired Inspector Header Bar (FRIENDLY UNIT / READY)
        var headerBar = new PanelContainer();
        headerBar.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = S.PanelHeaderBg,
            BorderColor = S.Divider,
            BorderWidthBottom = 1,
            ContentMarginLeft = 12, ContentMarginRight = 10, ContentMarginTop = 8, ContentMarginBottom = 8,
        });
        var hdrCol = new VBoxContainer();
        hdrCol.AddThemeConstantOverride("separation", 2);

        var eyebrowRow = new HBoxContainer();
        eyebrowRow.AddThemeConstantOverride("separation", 6);
        var unitEyebrow = S.MakeSectionHeader("FRIENDLY UNIT", S.TextMuted);
        unitEyebrow.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _unitStatusBadge = S.MakeMonoLabel("READY", 10, S.StatusReady, medium: true);
        _renameBtn = S.MakeNeutralButton("RENAME");
        _renameBtn.CustomMinimumSize = new Vector2(62, 22);
        _renameBtn.AddThemeFontSizeOverride("font_size", 10);
        _renameBtn.TooltipText = "Change this ship's name and hull number (ship registry)";
        _renameBtn.Pressed += OpenRegistry;
        var close = S.MakeNeutralButton("×");
        close.CustomMinimumSize = new Vector2(24, 22);
        close.Pressed += () => { SetShip(null); SetAirbase(null); SetAircraft(null); SetHelicopter(null); SetNmesis(null); SetJltv(null); Closed?.Invoke(); };
        eyebrowRow.AddChild(unitEyebrow);
        eyebrowRow.AddChild(_unitStatusBadge);
        eyebrowRow.AddChild(_renameBtn);
        eyebrowRow.AddChild(close);
        hdrCol.AddChild(eyebrowRow);

        _nameLbl = S.MakeHeading("OWN SHIP", 19, S.TextPrimary, bold: true);
        _classLbl = S.MakeLabel("WARSHIP", 11, S.TextMuted);
        hdrCol.AddChild(_nameLbl);
        hdrCol.AddChild(_classLbl);
        headerBar.AddChild(hdrCol);
        S.MakeDraggable(this, headerBar);
        outer.AddChild(headerBar);

        var bodyMargin = new MarginContainer();
        bodyMargin.AddThemeConstantOverride("margin_left", 12);
        bodyMargin.AddThemeConstantOverride("margin_right", 12);
        bodyMargin.AddThemeConstantOverride("margin_top", 8);
        bodyMargin.AddThemeConstantOverride("margin_bottom", 10);
        outer.AddChild(bodyMargin);

        var summaryRoot = new VBoxContainer();
        summaryRoot.AddThemeConstantOverride("separation", 5);
        bodyMargin.AddChild(summaryRoot);

        // ---- Hull section health model (ships only)
        var hullBox = new VBoxContainer();
        hullBox.AddThemeConstantOverride("separation", 4);
        var hullHdr = new HBoxContainer();
        var hl = S.MakeSectionHeader("HULL INTEGRITY BY SECTION", S.TextMuted);
        hl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _hullSummary = S.MakeMonoLabel("100%", 12, S.StatusReady, medium: true);
        hullHdr.AddChild(hl);
        hullHdr.AddChild(_hullSummary);
        hullBox.AddChild(hullHdr);

        _hullCanvas = new HullCanvas { CustomMinimumSize = new Vector2(0, 68), MouseFilter = MouseFilterEnum.Ignore };
        hullBox.AddChild(_hullCanvas);
        _hullSectionBox = hullBox;
        summaryRoot.AddChild(hullBox);

        // ---- Compact Tactical PESTO Readiness Strip (with PESTO icons + letters)
        _pestoStripBox = BuildPestoStrip();
        summaryRoot.AddChild(_pestoStripBox);

        // ---- Equipment health (compact 88px by default, 148px when expanded)
        summaryRoot.AddChild(S.MakeSectionHeader("SYSTEM CONDITION", S.TextMuted));
        _sysScroll = new ScrollContainer
        {
            CustomMinimumSize = new Vector2(0, 88),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        _systemsGrid = new GridContainer { Columns = 2, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _systemsGrid.AddThemeConstantOverride("h_separation", 6);
        _systemsGrid.AddThemeConstantOverride("v_separation", 4);
        _sysScroll.AddChild(_systemsGrid);
        summaryRoot.AddChild(_sysScroll);

        summaryRoot.AddChild(S.MakeDivider());

        // ---- Navigation & Status summary
        summaryRoot.AddChild(S.MakeSectionHeader("NAVIGATION & STATUS", S.TextMuted));
        summaryRoot.AddChild(S.MakeKvRow("Course", out _courseVal));
        summaryRoot.AddChild(S.MakeKvRow("Speed", out _speedVal));
        summaryRoot.AddChild(S.MakeKvRow("Mission", out _missionVal));
        summaryRoot.AddChild(S.MakeKvRow("Link 16", out _linkVal));
        summaryRoot.AddChild(S.MakeKvRow("AShM Cells", out _weaponsVal));

        // ---- Compact / Expanded Unit Control Toggle
        _btnExpandToggle = S.MakeSemanticButton("OPEN UNIT CONTROL  ▾", S.ButtonKind.Active);
        _btnExpandToggle.CustomMinimumSize = new Vector2(0, 32);
        _btnExpandToggle.Pressed += () => SetExpanded(!_isExpanded);
        summaryRoot.AddChild(_btnExpandToggle);

        // ---- Expanded Unit Control Host (scrollable & clamped to exact height on first click)
        _expandedScroll = new ScrollContainer
        {
            Visible = false,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        summaryRoot.AddChild(_expandedScroll);

        _expandedHost = new VBoxContainer { Visible = false, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _expandedHost.AddThemeConstantOverride("separation", 4);
        _expandedScroll.AddChild(_expandedHost);
        var root = _expandedHost;

        // ---- Theater Campaign Phase 6: Ship Fuel Endurance & UNREP indicator
        var fuelBox = new VBoxContainer { Visible = false };
        fuelBox.AddThemeConstantOverride("separation", 2);
        _fuelEnduranceLbl = S.MakeLabel("FUEL 100% · —", 10, S.RouteCyan);
        _fuelEnduranceLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _unrepStatusLbl = S.MakeLabel("UNREP: STANDBY", 10, S.TextMuted);
        fuelBox.AddChild(_fuelEnduranceLbl);
        fuelBox.AddChild(_unrepStatusLbl);
        _fuelEnduranceBox = fuelBox;
        root.AddChild(fuelBox);

        // ---- Helicopter-only Fuel & Passengers rows
        var heloBox = new VBoxContainer { Visible = false };
        heloBox.AddThemeConstantOverride("separation", 4);
        heloBox.AddChild(S.MakeKvRow("Fuel State", out _heloFuelVal, S.RouteCyan));
        var paxRow = new HBoxContainer();
        paxRow.AddThemeConstantOverride("separation", 4);
        var paxKey = S.MakeLabel("Crew / Pax", 11, S.TextMuted);
        paxKey.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _heloPaxVal = S.MakeLabel("3 CREW · 0 PAX", 11, S.TextPrimary);
        _btnPaxMinus = S.MakeButton("−", S.TextMuted);
        _btnPaxMinus.CustomMinimumSize = new Vector2(22, 20);
        _btnPaxMinus.Pressed += () => { if (OwnHelo != null && OwnHelo.IsOnDeck) { OwnHelo.Passengers = Mathf.Max(OwnHelo.Passengers - 1, 0); Refresh(); } };
        _btnPaxPlus = S.MakeButton("+", S.Friendly);
        _btnPaxPlus.CustomMinimumSize = new Vector2(22, 20);
        _btnPaxPlus.Pressed += () => { if (OwnHelo != null && OwnHelo.IsOnDeck) { OwnHelo.Passengers = Mathf.Min(OwnHelo.Passengers + 1, OwnHelo.Settings.MaxPassengers); Refresh(); } };
        paxRow.AddChild(paxKey); paxRow.AddChild(_heloPaxVal); paxRow.AddChild(_btnPaxMinus); paxRow.AddChild(_btnPaxPlus);
        heloBox.AddChild(paxRow);

        heloBox.AddChild(S.MakeDivider());
        heloBox.AddChild(S.MakeLabel("FLIGHT PARAMETERS", 10, S.Friendly));

        var hSpdRow = new HBoxContainer();
        hSpdRow.AddThemeConstantOverride("separation", 6);
        hSpdRow.AddChild(S.MakeLabel("Speed", 11, S.TextMuted));
        _heloSpdSlider = new HSlider { MinValue = 0f, MaxValue = 145f, Step = 5f, SizeFlagsHorizontal = SizeFlags.ExpandFill, FocusMode = FocusModeEnum.None };
        _heloSpdSlider.DragStarted += () => _dragHeloSpd = true;
        _heloSpdSlider.DragEnded += _ => _dragHeloSpd = false;
        _heloSpdSlider.ValueChanged += v => { if (!_syncingHelo && OwnHelo != null) { OwnHelo.OrderedSpeedKnots = (float)v; _heloSpdVal.Text = $"{v:0} kn"; } };
        _heloSpdVal = S.MakeLabel("115 kn", 11, S.Friendly);
        _heloSpdVal.CustomMinimumSize = new Vector2(48, 0);
        _heloSpdVal.HorizontalAlignment = HorizontalAlignment.Right;
        hSpdRow.AddChild(_heloSpdSlider); hSpdRow.AddChild(_heloSpdVal);
        heloBox.AddChild(hSpdRow);

        var hAltRow = new HBoxContainer();
        hAltRow.AddThemeConstantOverride("separation", 6);
        hAltRow.AddChild(S.MakeLabel("Altitude", 11, S.TextMuted));
        _heloAltSlider = new HSlider { MinValue = 15f, MaxValue = 1500f, Step = 15f, SizeFlagsHorizontal = SizeFlags.ExpandFill, FocusMode = FocusModeEnum.None };
        _heloAltSlider.DragStarted += () => _dragHeloAlt = true;
        _heloAltSlider.DragEnded += _ => _dragHeloAlt = false;
        _heloAltSlider.ValueChanged += v => { if (!_syncingHelo && OwnHelo != null) { OwnHelo.OrderedAltitude = (float)v; _heloAltVal.Text = $"{v:0} m"; } };
        _heloAltVal = S.MakeLabel("150 m", 11, S.Friendly);
        _heloAltVal.CustomMinimumSize = new Vector2(48, 0);
        _heloAltVal.HorizontalAlignment = HorizontalAlignment.Right;
        hAltRow.AddChild(_heloAltSlider); hAltRow.AddChild(_heloAltVal);
        heloBox.AddChild(hAltRow);

        heloBox.AddChild(S.MakeDivider());
        heloBox.AddChild(S.MakeLabel("SENSORS & WEAPONS", 10, S.Friendly));

        var hSenRow = new HBoxContainer();
        hSenRow.AddThemeConstantOverride("separation", 4);
        _btnHeloRadar = S.MakeButton("APS-153", S.Friendly);
        _btnHeloRadar.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _btnHeloRadar.AddThemeFontSizeOverride("font_size", 10);
        _btnHeloRadar.Pressed += () => { if (OwnHelo != null) { OwnHelo.RadarEnabled = !OwnHelo.RadarEnabled; Refresh(); } };
        _btnHeloFlir = S.MakeButton("AAS-44 FLIR", S.Friendly);
        _btnHeloFlir.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _btnHeloFlir.AddThemeFontSizeOverride("font_size", 10);
        _btnHeloFlir.Pressed += () => { if (OwnHelo != null) { OwnHelo.FlirEnabled = !OwnHelo.FlirEnabled; Refresh(); } };
        _btnHeloSonar = S.MakeButton("AQS-22 DIP", S.RouteCyan);
        _btnHeloSonar.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _btnHeloSonar.AddThemeFontSizeOverride("font_size", 10);
        _btnHeloSonar.Pressed += () => { OwnHelo?.ToggleDippingSonar(); Refresh(); };
        hSenRow.AddChild(_btnHeloRadar); hSenRow.AddChild(_btnHeloFlir); hSenRow.AddChild(_btnHeloSonar);
        heloBox.AddChild(hSenRow);

        var hWepRow = new HBoxContainer();
        hWepRow.AddThemeConstantOverride("separation", 4);
        _btnHeloMk54 = S.MakeButton("DROP MK 54 (1)", S.Unknown, primary: true);
        _btnHeloMk54.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _btnHeloMk54.AddThemeFontSizeOverride("font_size", 10);
        _btnHeloMk54.Pressed += () => { if (OwnHelo != null) HeloMk54Requested?.Invoke(OwnHelo); Refresh(); };
        _btnHeloDoorGun = S.MakeButton("M240D ON", S.Friendly);
        _btnHeloDoorGun.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _btnHeloDoorGun.AddThemeFontSizeOverride("font_size", 10);
        _btnHeloDoorGun.Pressed += () => { if (OwnHelo != null) { OwnHelo.DoorGunAutoEngage = !OwnHelo.DoorGunAutoEngage; Refresh(); } };
        hWepRow.AddChild(_btnHeloMk54); hWepRow.AddChild(_btnHeloDoorGun);
        heloBox.AddChild(hWepRow);

        _heloInfoBox = heloBox;
        root.AddChild(heloBox);

        // ---- NMESIS land-based coastal missile launcher controls (NMESIS only)
        var nmBox = new VBoxContainer { Visible = false };
        nmBox.AddThemeConstantOverride("separation", 5);
        nmBox.AddChild(S.MakeDivider());
        nmBox.AddChild(S.MakeLabel("NMESIS LAUNCHER CONTROLS", 10, S.RouteCyan));
        var nmRow = new HBoxContainer();
        nmRow.AddThemeConstantOverride("separation", 5);
        _btnNmesisDeploy = S.MakeButton("DEPLOY NLU (+35°)", S.HealthGood, primary: true);
        _btnNmesisDeploy.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _btnNmesisDeploy.AddThemeFontSizeOverride("font_size", 10);
        _btnNmesisDeploy.Pressed += () =>
        {
            if (OwnNmesis == null) return;
            if (OwnNmesis.LauncherState is Vehicles.NmesisLauncherState.Ready or Vehicles.NmesisLauncherState.Elevating)
                OwnNmesis.OrderStowLauncher();
            else
                OwnNmesis.OrderDeployLauncher();
            Refresh();
        };
        _btnNmesisLights = S.MakeButton("HEADLIGHTS: ON", S.Unknown);
        _btnNmesisLights.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _btnNmesisLights.AddThemeFontSizeOverride("font_size", 10);
        _btnNmesisLights.Pressed += () =>
        {
            if (OwnNmesis == null) return;
            OwnNmesis.SetHeadlights(!OwnNmesis.HeadlightsOn);
            Refresh();
        };
        nmRow.AddChild(_btnNmesisDeploy);
        nmRow.AddChild(_btnNmesisLights);
        nmBox.AddChild(nmRow);
        var btnNmConvoy = S.MakeButton("CONVOY LEADER (FORMATION)", S.HealthGood);
        btnNmConvoy.AddThemeFontSizeOverride("font_size", 10);
        btnNmConvoy.Pressed += () => ConvoyLeaderRequested?.Invoke();
        nmBox.AddChild(btnNmConvoy);
        _nmesisAlertLbl = S.MakeLabel("RMB road: Convoy · RMB drag: Aim formation", 10, S.TextMuted);
        _nmesisAlertLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        nmBox.AddChild(_nmesisAlertLbl);
        _nmesisControlBox = nmBox;
        root.AddChild(nmBox);

        // ---- JLTV Command Vehicle controls (JLTV only)
        var jlBox = new VBoxContainer { Visible = false };
        jlBox.AddThemeConstantOverride("separation", 5);
        jlBox.AddChild(S.MakeDivider());
        jlBox.AddChild(S.MakeLabel("JLTV COMMAND VEHICLE CONTROLS", 10, S.HealthGood));
        var jlRow1 = new HBoxContainer();
        jlRow1.AddThemeConstantOverride("separation", 5);
        _btnJltvCrew = S.MakeButton("DISMOUNT CREW", S.RouteCyan, primary: true);
        _btnJltvCrew.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _btnJltvCrew.AddThemeFontSizeOverride("font_size", 10);
        _btnJltvCrew.Pressed += () => { OwnJltv?.ToggleDismountCrew(); Refresh(); };
        _btnJltvLights = S.MakeButton("HEADLIGHTS: ON", S.Unknown);
        _btnJltvLights.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _btnJltvLights.AddThemeFontSizeOverride("font_size", 10);
        _btnJltvLights.Pressed += () => { if (OwnJltv != null) { OwnJltv.SetHeadlights(!OwnJltv.HeadlightsOn); Refresh(); } };
        jlRow1.AddChild(_btnJltvCrew);
        jlRow1.AddChild(_btnJltvLights);
        jlBox.AddChild(jlRow1);

        _btnJltvMount = S.MakeButton("MOUNT: M2HB RING (MANNED)", S.Friendly);
        _btnJltvMount.AddThemeFontSizeOverride("font_size", 10);
        _btnJltvMount.Pressed += () => { OwnJltv?.CycleMountConfig(); Refresh(); };
        jlBox.AddChild(_btnJltvMount);

        var btnJlConvoy = S.MakeButton("CONVOY LEADER (FORMATION)", S.HealthGood, primary: true);
        btnJlConvoy.AddThemeFontSizeOverride("font_size", 10);
        btnJlConvoy.Pressed += () => ConvoyLeaderRequested?.Invoke();
        jlBox.AddChild(btnJlConvoy);

        _jltvAlertLbl = S.MakeLabel("Must stay within 1 km of NMESIS to authorize firing.", 10, S.TextMuted);
        _jltvAlertLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        jlBox.AddChild(_jltvAlertLbl);
        _jltvControlBox = jlBox;
        root.AddChild(jlBox);

        // ---- Ship speed telegraph & slider (ships only)
        var spdBox = new VBoxContainer();
        spdBox.AddThemeConstantOverride("separation", 4);
        var spdRow = new HBoxContainer();
        spdRow.AddThemeConstantOverride("separation", 6);
        spdRow.AddChild(S.MakeLabel("Order Spd", 11, S.TextMuted));
        _speedSlider = new HSlider { MinValue = 0f, MaxValue = 40f, Step = 0.5f, SizeFlagsHorizontal = SizeFlags.ExpandFill, FocusMode = FocusModeEnum.None };
        _speedSlider.DragStarted += () => _draggingSpeed = true;
        _speedSlider.DragEnded += _ => _draggingSpeed = false;
        _speedSlider.ValueChanged += v =>
        {
            if (_syncingSpeed || OwnShip == null || !IsInstanceValid(OwnShip)) return;
            OwnShip.OrderSpeedKnots((float)v);
            _speedOrderVal.Text = $"{v:0.0} kn";
        };
        _speedOrderVal = S.MakeLabel("0.0 kn", 11, S.Friendly);
        _speedOrderVal.CustomMinimumSize = new Vector2(48, 0);
        _speedOrderVal.HorizontalAlignment = HorizontalAlignment.Right;
        spdRow.AddChild(_speedSlider);
        spdRow.AddChild(_speedOrderVal);
        spdBox.AddChild(spdRow);

        var telRow = new HBoxContainer();
        telRow.AddThemeConstantOverride("separation", 3);
        (string lbl, float frac)[] telegraphs = { ("STOP", 0f), ("1/3", 0.33f), ("2/3", 0.66f), ("STD", 0.80f), ("FLANK", 1f) };
        foreach (var (lbl, frac) in telegraphs)
        {
            var b = S.MakeButton(lbl, S.Friendly);
            b.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            b.AddThemeFontSizeOverride("font_size", 10);
            float f = frac;
            b.Pressed += () =>
            {
                if (OwnShip == null || !IsInstanceValid(OwnShip)) return;
                OwnShip.OrderSpeedKnots(OwnShip.MaxSpeedKnots * f);
                Refresh();
            };
            telRow.AddChild(b);
        }
        spdBox.AddChild(telRow);
        _speedControlBox = spdBox;
        root.AddChild(spdBox);

        // ---- Submarine depth, acoustics & Mk 48 torpedo controls (Submarine only)
        var subBox = new VBoxContainer();
        subBox.AddThemeConstantOverride("separation", 4);
        subBox.AddChild(S.MakeDivider());
        subBox.AddChild(S.MakeLabel("SUBMARINE DEPTH & SONAR", 10, S.RouteCyan));

        var depRow = new HBoxContainer();
        depRow.AddThemeConstantOverride("separation", 6);
        depRow.AddChild(S.MakeLabel("Order Depth", 11, S.TextMuted));
        _subDepthSlider = new HSlider { MinValue = 0f, MaxValue = 360f, Step = 2f, SizeFlagsHorizontal = SizeFlags.ExpandFill, FocusMode = FocusModeEnum.None };
        _subDepthSlider.DragStarted += () => _draggingDepth = true;
        _subDepthSlider.DragEnded += _ => _draggingDepth = false;
        _subDepthSlider.ValueChanged += v =>
        {
            if (_syncingDepth || OwnShip is not Submarine sub || !IsInstanceValid(sub)) return;
            sub.OrderDepth((float)v);
            _subDepthVal.Text = $"{v:0} m";
        };
        _subDepthVal = S.MakeLabel("16 m", 11, S.RouteCyan);
        _subDepthVal.CustomMinimumSize = new Vector2(46, 0);
        _subDepthVal.HorizontalAlignment = HorizontalAlignment.Right;
        depRow.AddChild(_subDepthSlider);
        depRow.AddChild(_subDepthVal);
        subBox.AddChild(depRow);

        var presetRow = new HBoxContainer();
        presetRow.AddThemeConstantOverride("separation", 3);
        (string lbl, float depth)[] depthPresets = { ("SURF", 0f), ("PERI", 16f), ("ABOVE", 50f), ("BELOW", 130f), ("DEEP", 260f) };
        foreach (var (lbl, depth) in depthPresets)
        {
            var b = S.MakeButton(lbl, S.RouteCyan);
            b.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            b.AddThemeFontSizeOverride("font_size", 10);
            float d = depth;
            b.Pressed += () =>
            {
                if (OwnShip is not Submarine sub || !IsInstanceValid(sub)) return;
                sub.OrderDepth(d);
                Refresh();
            };
            presetRow.AddChild(b);
        }
        subBox.AddChild(presetRow);

        _subAcousticVal = S.MakeLabel("DEPTH: 16 m (PERISCOPE) · QUIET", 10, S.HealthGood);
        subBox.AddChild(_subAcousticVal);

        var subActRow = new HBoxContainer();
        subActRow.AddThemeConstantOverride("separation", 4);
        _btnSubSonar = S.MakeButton("SONAR: PASSIVE", S.Friendly);
        _btnSubSonar.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _btnSubSonar.Pressed += () =>
        {
            if (OwnShip is Submarine sub && sub.Sonar != null)
            {
                sub.Sonar.ActiveEnabled = !sub.Sonar.ActiveEnabled;
                Refresh();
            }
        };
        _btnSubTorpedo = S.MakeButton("FIRE MK 48", S.Hostile, primary: true);
        _btnSubTorpedo.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _btnSubTorpedo.Pressed += () =>
        {
            if (OwnShip is Submarine sub && IsInstanceValid(sub)) FireTorpedoRequested?.Invoke(sub);
        };
        subActRow.AddChild(_btnSubSonar);
        subActRow.AddChild(_btnSubTorpedo);
        subBox.AddChild(subActRow);

        // ---- Theater Campaign Phase 6: Submarine WSM Comms Panel
        subBox.AddChild(S.MakeDivider());
        var wsmHdr = new HBoxContainer();
        wsmHdr.AddThemeConstantOverride("separation", 6);
        _subWsmBadge = S.MakeLabel("WSM: DIRECT", 10, S.HealthGood);
        _subWsmBadge.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _subWsmWindowLbl = S.MakeLabel("NEXT WINDOW: —", 10, S.TextMuted);
        wsmHdr.AddChild(_subWsmBadge);
        wsmHdr.AddChild(_subWsmWindowLbl);
        subBox.AddChild(wsmHdr);

        var wsmAct = new HBoxContainer();
        wsmAct.AddThemeConstantOverride("separation", 6);
        _btnSubVlf = S.MakeButton("SEND VLF BELL-RINGER", S.Unknown);
        _btnSubVlf.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _btnSubVlf.Pressed += () =>
        {
            if (OwnShip is Submarine sub && IsInstanceValid(sub))
            {
                Ships.Wsm.SubmarineComms.SendVlfBellRinger(sub);
                Refresh();
            }
        };
        _subWsmQueueLbl = S.MakeLabel("QUEUE: NONE", 10, S.TextDim);
        wsmAct.AddChild(_btnSubVlf);
        wsmAct.AddChild(_subWsmQueueLbl);
        subBox.AddChild(wsmAct);

        _subControlBox = subBox;
        _subControlBox.Visible = false;
        root.AddChild(subBox);

        // ---- Dark Ocean: Standing EMCON bar (selected ship)
        var emconBox = new VBoxContainer { Visible = false };
        emconBox.AddThemeConstantOverride("separation", 3);
        emconBox.AddChild(S.MakeDivider());
        var emHdr = new HBoxContainer();
        var emLbl = S.MakeLabel("EMCON POSTURE", 10, S.Unknown);
        emLbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _emconBlinkLbl = S.MakeLabel("", 10, S.Unknown);
        emHdr.AddChild(emLbl);
        emHdr.AddChild(_emconBlinkLbl);
        emconBox.AddChild(emHdr);

        var emRow = new HBoxContainer();
        emRow.AddThemeConstantOverride("separation", 3);
        EmconState[] emStates = { EmconState.Alpha, EmconState.Bravo, EmconState.Charlie, EmconState.Delta };
        string[] emLabels = { "ALPHA", "BRAVO", "CHARLIE", "DELTA" };
        for (int i = 0; i < 4; i++)
        {
            var st = emStates[i];
            var b = S.MakeButton(emLabels[i], st == EmconState.Delta ? S.HealthGood : st == EmconState.Charlie ? S.Unknown : S.RouteCyan);
            b.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            b.AddThemeFontSizeOverride("font_size", 10);
            b.Pressed += () =>
            {
                if (OwnShip != null && IsInstanceValid(OwnShip))
                {
                    EmconController.For(OwnShip).SetState(st);
                    Refresh();
                }
            };
            _emconBtns[i] = b;
            emRow.AddChild(b);
        }
        emconBox.AddChild(emRow);
        _btnNulkaFire = S.MakeButton("LAUNCH NULKA (4/4)", S.Unknown);
        _btnNulkaFire.AddThemeFontSizeOverride("font_size", 10);
        _btnNulkaFire.Pressed += () =>
        {
            OwnShip?.GetNodeOrNull<Weapons.Nulka.NulkaLauncher>("NulkaLauncher")?.FireManual();
            Refresh();
        };
        _btnNulkaFire.Visible = false;
        emconBox.AddChild(_btnNulkaFire);
        _emconBarBox = emconBox;
        root.AddChild(emconBox);

        // ---- Kill-Web Phase 6: Compact Fight-Hurt Ship Services & DC Strip
        var fhBox = new VBoxContainer { Visible = false };
        fhBox.AddThemeConstantOverride("separation", 3);
        fhBox.AddChild(S.MakeDivider());
        var fhHdr = new HBoxContainer();
        fhHdr.AddThemeConstantOverride("separation", 4);
        var fhTitle = S.MakeLabel("SHIP SERVICES · DC", 10, S.Friendly);
        fhTitle.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _magHeatBadge = S.MakeLabel("⚠ MAG HEAT", 10, S.Hostile);
        _magHeatBadge.Visible = false;
        _listLockBadge = S.MakeLabel("LIST LOCK", 10, S.Unknown);
        _listLockBadge.Visible = false;
        fhHdr.AddChild(fhTitle);
        fhHdr.AddChild(_magHeatBadge);
        fhHdr.AddChild(_listLockBadge);
        fhBox.AddChild(fhHdr);

        var gaugesRow = new HBoxContainer();
        gaugesRow.AddThemeConstantOverride("separation", 6);
        gaugesRow.AddChild(S.MakeLabel("PWR", 10, S.TextMuted));
        _pwrBar = new ProgressBar { MinValue = 0, MaxValue = 100, Value = 100, ShowPercentage = false, SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 8) };
        _pwrVal = S.MakeLabel("100%", 10, S.HealthGood);
        _pwrVal.CustomMinimumSize = new Vector2(34, 0);
        gaugesRow.AddChild(_pwrBar);
        gaugesRow.AddChild(_pwrVal);
        gaugesRow.AddChild(S.MakeLabel("CW", 10, S.TextMuted));
        _cwBar = new ProgressBar { MinValue = 0, MaxValue = 100, Value = 100, ShowPercentage = false, SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 8) };
        _cwVal = S.MakeLabel("100%", 10, S.RouteCyan);
        _cwVal.CustomMinimumSize = new Vector2(34, 0);
        gaugesRow.AddChild(_cwBar);
        gaugesRow.AddChild(_cwVal);
        fhBox.AddChild(gaugesRow);

        _lockersLbl = S.MakeLabel("LOCKERS: 0/3 IDLE", 10, S.TextMuted);
        fhBox.AddChild(_lockersLbl);

        var polRow = new HBoxContainer();
        polRow.AddThemeConstantOverride("separation", 4);
        _dcPolicyOpt = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _dcPolicyOpt.AddThemeFontSizeOverride("font_size", 10);
        _dcPolicyOpt.AddItem("DC: STANDARD", (int)DcPolicy.Standard);
        _dcPolicyOpt.AddItem("DC: FIGHT THROUGH", (int)DcPolicy.FightThrough);
        _dcPolicyOpt.AddItem("DC: SAVE SHIP", (int)DcPolicy.SaveTheShip);
        _dcPolicyOpt.ItemSelected += idx =>
        {
            if (_syncingFightHurt || OwnShip?.Damage?.State == null) return;
            OwnShip.Damage.State.DcPolicy = (DcPolicy)(int)_dcPolicyOpt.GetItemId((int)idx);
        };
        _loadShedOpt = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _loadShedOpt.AddThemeFontSizeOverride("font_size", 10);
        _loadShedOpt.AddItem("SHED: COMBAT", (int)LoadShedPolicy.CombatFirst);
        _loadShedOpt.AddItem("SHED: MOBILITY", (int)LoadShedPolicy.MobilityFirst);
        _loadShedOpt.AddItem("SHED: BALANCED", (int)LoadShedPolicy.Balanced);
        _loadShedOpt.ItemSelected += idx =>
        {
            if (_syncingFightHurt || OwnShip?.Damage?.State == null) return;
            OwnShip.Damage.State.LoadShedPolicy = (LoadShedPolicy)(int)_loadShedOpt.GetItemId((int)idx);
        };
        polRow.AddChild(_dcPolicyOpt);
        polRow.AddChild(_loadShedOpt);
        fhBox.AddChild(polRow);

        _fightHurtBox = fhBox;
        root.AddChild(fhBox);

        // ---- Dark Ocean: Compact Acoustic Strip (subs & ASW surface ships)
        var acBox = new VBoxContainer { Visible = false };
        acBox.AddThemeConstantOverride("separation", 3);
        acBox.AddChild(S.MakeDivider());
        var acHdr = new HBoxContainer();
        var acTitle = S.MakeLabel("ACOUSTICS · SVP", 10, S.RouteCyan);
        acTitle.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _acousticLayerLbl = S.MakeLabel("ABOVE LAYER", 10, S.Friendly);
        acHdr.AddChild(acTitle);
        acHdr.AddChild(_acousticLayerLbl);
        acBox.AddChild(acHdr);
        acBox.AddChild(S.MakeKvRow("Cavitation Margin", out _acousticCavLbl));
        var taRow = new HBoxContainer();
        taRow.AddThemeConstantOverride("separation", 6);
        taRow.AddChild(S.MakeLabel("Towed Array", 10, S.TextMuted));
        _acousticTaBar = new ProgressBar { MinValue = 0, MaxValue = 100, ShowPercentage = false, SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 8) };
        _acousticTaLbl = S.MakeLabel("100%", 10, S.RouteCyan);
        _acousticTaLbl.CustomMinimumSize = new Vector2(40, 0);
        _acousticTaLbl.HorizontalAlignment = HorizontalAlignment.Right;
        taRow.AddChild(_acousticTaBar);
        taRow.AddChild(_acousticTaLbl);
        acBox.AddChild(taRow);
        _acousticStripBox = acBox;
        root.AddChild(acBox);

        // ---- Dark Ocean: Sonobuoy Drop Strip (MH-60R & P-8A)
        var bBox = new VBoxContainer { Visible = false };
        bBox.AddThemeConstantOverride("separation", 3);
        bBox.AddChild(S.MakeDivider());
        var bHdr = new HBoxContainer();
        var bTitle = S.MakeLabel("SONOBUOY DISPENSER", 10, S.RouteCyan);
        bTitle.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _buoyCountLbl = S.MakeLabel("25 LEFT", 10, S.Friendly);
        bHdr.AddChild(bTitle);
        bHdr.AddChild(_buoyCountLbl);
        bBox.AddChild(bHdr);

        var bCfgRow = new HBoxContainer();
        bCfgRow.AddThemeConstantOverride("separation", 4);
        _btnBuoyType = S.MakeButton("TYPE: DIFAR", S.RouteCyan);
        _btnBuoyType.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _btnBuoyType.AddThemeFontSizeOverride("font_size", 10);
        _btnBuoyType.Pressed += () => { _selectedBuoyType = _selectedBuoyType == SonobuoyType.Difar ? SonobuoyType.Dicass : SonobuoyType.Difar; Refresh(); };
        _btnBuoyDepth = S.MakeButton("DEPTH: DEEP", S.Friendly);
        _btnBuoyDepth.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _btnBuoyDepth.AddThemeFontSizeOverride("font_size", 10);
        _btnBuoyDepth.Pressed += () => { _selectedBuoyDeep = !_selectedBuoyDeep; Refresh(); };
        bCfgRow.AddChild(_btnBuoyType);
        bCfgRow.AddChild(_btnBuoyDepth);
        bBox.AddChild(bCfgRow);

        var bDropRow = new HBoxContainer();
        bDropRow.AddThemeConstantOverride("separation", 3);
        _btnBuoySingle = S.MakeButton("SINGLE", S.RouteCyan);
        _btnBuoyBarrier = S.MakeButton("BARRIER (3)", S.RouteCyan);
        _btnBuoyBox = S.MakeButton("BOX (4)", S.RouteCyan);
        _btnBuoySingle.SizeFlagsHorizontal = _btnBuoyBarrier.SizeFlagsHorizontal = _btnBuoyBox.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _btnBuoySingle.AddThemeFontSizeOverride("font_size", 10);
        _btnBuoyBarrier.AddThemeFontSizeOverride("font_size", 10);
        _btnBuoyBox.AddThemeFontSizeOverride("font_size", 10);
        _btnBuoySingle.Pressed += () => DropActiveAirSonobuoys(SonobuoyPattern.Single);
        _btnBuoyBarrier.Pressed += () => DropActiveAirSonobuoys(SonobuoyPattern.BarrierLine);
        _btnBuoyBox.Pressed += () => DropActiveAirSonobuoys(SonobuoyPattern.Box4);
        bDropRow.AddChild(_btnBuoySingle);
        bDropRow.AddChild(_btnBuoyBarrier);
        bDropRow.AddChild(_btnBuoyBox);
        bBox.AddChild(bDropRow);
        _buoyStripBox = bBox;
        root.AddChild(bBox);

        // ---- DDG-51 Aegis Mk 41 VLS SM-6 Controls (shown when ship has Sm6VlsLauncher)
        var sm6Box = new VBoxContainer();
        sm6Box.AddThemeConstantOverride("separation", 4);
        sm6Box.AddChild(S.MakeDivider());
        sm6Box.AddChild(S.MakeLabel("AEGIS MK 41 VLS · SM-6 ERAM", 10, S.Friendly));
        _sm6StatusLbl = S.MakeLabel("SM-6 Blk IA · 24/24 READY", 10, S.HealthGood);
        sm6Box.AddChild(_sm6StatusLbl);

        var sm6Row = new HBoxContainer();
        sm6Row.AddThemeConstantOverride("separation", 4);
        _btnSm6Variant = S.MakeButton("BLK IA", S.RouteCyan);
        _btnSm6Variant.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _btnSm6Variant.AddThemeFontSizeOverride("font_size", 10);
        _btnSm6Variant.Pressed += () =>
        {
            var sm6 = OwnShip?.GetNodeOrNull<Weapons.Sm6.Sm6VlsLauncher>("Sm6Vls");
            if (sm6 == null) return;
            sm6.SetBlockVariant(sm6.Settings.Variant == Weapons.Sm6.Sm6BlockVariant.BlockIA
                ? Weapons.Sm6.Sm6BlockVariant.DualISbt
                : Weapons.Sm6.Sm6BlockVariant.BlockIA);
            Refresh();
        };
        _btnSm6Mode = S.MakeButton("AUTO AAW", S.Friendly);
        _btnSm6Mode.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _btnSm6Mode.AddThemeFontSizeOverride("font_size", 10);
        _btnSm6Mode.Pressed += () =>
        {
            var sm6 = OwnShip?.GetNodeOrNull<Weapons.Sm6.Sm6VlsLauncher>("Sm6Vls");
            if (sm6 == null) return;
            sm6.TargetMode = (Weapons.Sm6.Sm6TargetMode)(((int)sm6.TargetMode + 1) % 4);
            Refresh();
        };
        _btnSm6Fire = S.MakeButton("FIRE SM-6", S.Hostile, primary: true);
        _btnSm6Fire.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _btnSm6Fire.AddThemeFontSizeOverride("font_size", 10);
        _btnSm6Fire.Pressed += () => { if (OwnShip != null) FireSm6Requested?.Invoke(OwnShip); };
        sm6Row.AddChild(_btnSm6Variant);
        sm6Row.AddChild(_btnSm6Mode);
        sm6Row.AddChild(_btnSm6Fire);
        sm6Box.AddChild(sm6Row);
        _sm6ControlBox = sm6Box;
        _sm6ControlBox.Visible = false;
        root.AddChild(sm6Box);

        // ---- Unit Self-Defense Doctrine controls (ships only)
        var docBox = new VBoxContainer();
        docBox.AddThemeConstantOverride("separation", 4);
        docBox.AddChild(S.MakeDivider());
        docBox.AddChild(S.MakeLabel("UNIT SELF-DEFENSE DOCTRINE", 10, S.RouteCyan));

        var docRow = new HBoxContainer();
        docRow.AddThemeConstantOverride("separation", 4);
        _btnDoctrineOpen = S.MakeButton("DOCTRINE", S.RouteCyan, primary: true);
        _btnDoctrineOpen.CustomMinimumSize = new Vector2(78, 24);
        _btnDoctrineOpen.AddThemeFontSizeOverride("font_size", 10);
        _btnDoctrineOpen.Pressed += () => { if (OwnShip != null && IsInstanceValid(OwnShip)) DoctrineRequested?.Invoke(OwnShip); };

        _doctrinePresetDropdown = new OptionButton
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(110, 24),
            FocusMode = FocusModeEnum.None,
            ClipText = true,
        };
        _doctrinePresetDropdown.AddThemeFontSizeOverride("font_size", 10);
        _doctrinePresetDropdown.ItemSelected += idx =>
        {
            if (_syncingDoctrine || OwnShip == null || !IsInstanceValid(OwnShip)) return;
            var dc = ShipDoctrineController.For(OwnShip);
            dc?.SetActivePreset((int)idx);
            Refresh();
        };

        _btnDoctrineToggle = S.MakeButton("ACTIVE", S.HealthGood, primary: true);
        _btnDoctrineToggle.CustomMinimumSize = new Vector2(64, 24);
        _btnDoctrineToggle.AddThemeFontSizeOverride("font_size", 10);
        _btnDoctrineToggle.Pressed += () =>
        {
            if (OwnShip == null || !IsInstanceValid(OwnShip)) return;
            var dc = ShipDoctrineController.For(OwnShip);
            if (dc != null) dc.SetDoctrineActive(!dc.DoctrineActive);
            Refresh();
        };

        docRow.AddChild(_btnDoctrineOpen);
        docRow.AddChild(_doctrinePresetDropdown);
        docRow.AddChild(_btnDoctrineToggle);
        docBox.AddChild(docRow);

        _doctrineEmconLbl = S.MakeLabel("", 10, S.Unknown);
        _doctrineEmconLbl.Visible = false;
        docBox.AddChild(_doctrineEmconLbl);

        _doctrineControlBox = docBox;
        _doctrineControlBox.Visible = false;
        root.AddChild(docBox);

        root.AddChild(S.MakeDivider());

        // ---- Function buttons
        var fnRow = new HBoxContainer();
        fnRow.AddThemeConstantOverride("separation", 6);
        _btnPatrolBox = S.MakeButton("PATROL BOX (P)", S.Friendly);
        _btnPatrolBox.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _btnPatrolBox.Pressed += () => PatrolBoxRequested?.Invoke();
        _btnFireMission = S.MakeButton("FIRE MISSION", S.Hostile, primary: true);
        _btnFireMission.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _btnFireMission.Pressed += () =>
        {
            if (OwnShip != null) FireMissionRequested?.Invoke(OwnShip);
            else if (OwnAircraft != null) AircraftFireMissionRequested?.Invoke(OwnAircraft);
            else if (OwnHelo != null) HeloFireMissionRequested?.Invoke(OwnHelo);
            else if (OwnNmesis != null) NmesisFireMissionRequested?.Invoke(OwnNmesis);
        };
        fnRow.AddChild(_btnPatrolBox);
        fnRow.AddChild(_btnFireMission);
        root.AddChild(fnRow);

        var aaRow = new HBoxContainer();
        aaRow.AddThemeConstantOverride("separation", 6);
        _btnAaEngage = S.MakeButton("AA ENGAGE", S.RouteCyan, primary: true);
        _btnAaEngage.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _btnAaEngage.Visible = false;
        _btnAaEngage.Pressed += () =>
        {
            if (OwnShip != null) AaEngageShipRequested?.Invoke(OwnShip);
            else if (OwnAircraft != null) AaEngageAircraftRequested?.Invoke(OwnAircraft);
        };
        _btnAawDefender = S.MakeButton("SET AAW DEFENDER", S.Friendly);
        _btnAawDefender.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _btnAawDefender.Visible = false;
        _btnAawDefender.AddThemeFontSizeOverride("font_size", 10);
        _btnAawDefender.Pressed += () =>
        {
            if (OwnShip != null) DesignateAawDefenderRequested?.Invoke(OwnShip);
        };
        aaRow.AddChild(_btnAaEngage);
        aaRow.AddChild(_btnAawDefender);
        root.AddChild(aaRow);

        var airRow = new HBoxContainer();
        airRow.AddThemeConstantOverride("separation", 6);
        _btnAircraft = S.MakeButton("AIRCRAFT OPS", S.RouteCyan, primary: true);
        _btnAircraft.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _btnAircraft.Visible = false;
        _btnAircraft.Pressed += () =>
        {
            if (OwnShip != null) AircraftControlRequested?.Invoke(OwnShip);
            else if (OwnHelo != null) HeloControlRequested?.Invoke(OwnHelo);
        };
        _btnHeloShutdown = S.MakeButton("SHUTDOWN", S.Unknown, primary: true);
        _btnHeloShutdown.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _btnHeloShutdown.Visible = false;
        _btnHeloShutdown.Pressed += () => { OwnHelo?.OrderShutdownAndStow(); Refresh(); };
        airRow.AddChild(_btnAircraft);
        airRow.AddChild(_btnHeloShutdown);
        root.AddChild(airRow);

        // ---- Air Wing & ATO Phase 5: Carrier / Airfield Deck Strip
        var deckBox = new VBoxContainer { Visible = false };
        deckBox.AddThemeConstantOverride("separation", 4);
        deckBox.AddChild(S.MakeDivider());
        var deckHdr = new HBoxContainer();
        deckHdr.AddThemeConstantOverride("separation", 6);
        var deckTitle = S.MakeLabel("FLIGHT DECK · AIRBASE OPS", 10, S.Friendly);
        deckTitle.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _deckStateBadge = S.MakeLabel("READY", 10, S.HealthGood);
        deckHdr.AddChild(deckTitle);
        deckHdr.AddChild(_deckStateBadge);
        deckBox.AddChild(deckHdr);

        var deckInfoRow = new HBoxContainer();
        deckInfoRow.AddThemeConstantOverride("separation", 6);
        _deckWodBadge = S.MakeLabel("WOD: 0.0 kn", 10, S.HealthGood);
        _deckWodBadge.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _deckSlotsLbl = S.MakeLabel("SPOTTED: 0/0", 10, S.RouteCyan);
        _deckSlotsLbl.HorizontalAlignment = HorizontalAlignment.Right;
        deckInfoRow.AddChild(_deckWodBadge);
        deckInfoRow.AddChild(_deckSlotsLbl);
        deckBox.AddChild(deckInfoRow);

        _deckTurnaroundLbl = S.MakeLabel("TURNAROUND: IDLE", 10, S.TextMuted);
        _deckTurnaroundLbl.ClipText = true;
        deckBox.AddChild(_deckTurnaroundLbl);

        _btnScrambleAlert5 = S.MakeButton("SCRAMBLE ALERT-5", S.Hostile, primary: true);
        _btnScrambleAlert5.AddThemeFontSizeOverride("font_size", 11);
        _btnScrambleAlert5.Pressed += OnScrambleAlert5Pressed;
        deckBox.AddChild(_btnScrambleAlert5);

        _deckAlertLbl = S.MakeLabel("", 10, S.RouteCyan);
        _deckAlertLbl.Visible = false;
        deckBox.AddChild(_deckAlertLbl);

        _airbaseDeckBox = deckBox;
        root.AddChild(deckBox);

        var moveHint = S.MakeLabel("RMB sea: Move · Shift+RMB: Queue Waypoint", 10, S.TextDim);
        moveHint.HorizontalAlignment = HorizontalAlignment.Center;
        root.AddChild(moveHint);

        Visible = false;
    }

    public void SetShip(Ship ship)
    {
        OwnShip = ship;
        if (ship != null) { OwnAirbase = null; OwnAircraft = null; OwnHelo = null; OwnNmesis = null; OwnJltv = null; }
        Visible = (OwnShip != null && IsInstanceValid(OwnShip)) || (OwnAirbase != null && IsInstanceValid(OwnAirbase)) || (OwnAircraft != null && IsInstanceValid(OwnAircraft)) || (OwnHelo != null && IsInstanceValid(OwnHelo)) || (OwnNmesis != null && IsInstanceValid(OwnNmesis)) || (OwnJltv != null && IsInstanceValid(OwnJltv));
        if (Visible) { Refresh(); CallDeferred(MethodName.FitConsoleHeight); }
    }

    public void SetAirbase(AirbaseController ab)
    {
        OwnAirbase = ab;
        if (ab != null) { OwnShip = ab.HostShip; OwnAircraft = null; OwnHelo = null; OwnNmesis = null; OwnJltv = null; }
        Visible = (OwnShip != null && IsInstanceValid(OwnShip)) || (OwnAirbase != null && IsInstanceValid(OwnAirbase)) || (OwnAircraft != null && IsInstanceValid(OwnAircraft)) || (OwnHelo != null && IsInstanceValid(OwnHelo)) || (OwnNmesis != null && IsInstanceValid(OwnNmesis)) || (OwnJltv != null && IsInstanceValid(OwnJltv));
        if (Visible) { Refresh(); CallDeferred(MethodName.FitConsoleHeight); }
    }

    public void SetAircraft(Aircraft.Aircraft ac)
    {
        OwnAircraft = ac;
        if (ac != null) { OwnShip = null; OwnAirbase = null; OwnHelo = null; OwnNmesis = null; OwnJltv = null; }
        Visible = (OwnShip != null && IsInstanceValid(OwnShip)) || (OwnAirbase != null && IsInstanceValid(OwnAirbase)) || (OwnAircraft != null && IsInstanceValid(OwnAircraft)) || (OwnHelo != null && IsInstanceValid(OwnHelo)) || (OwnNmesis != null && IsInstanceValid(OwnNmesis)) || (OwnJltv != null && IsInstanceValid(OwnJltv));
        if (Visible) { Refresh(); CallDeferred(MethodName.FitConsoleHeight); }
    }

    public void SetHelicopter(Aircraft.Helicopter helo)
    {
        OwnHelo = helo;
        if (helo != null) { OwnShip = null; OwnAircraft = null; OwnNmesis = null; OwnJltv = null; }
        Visible = (OwnShip != null && IsInstanceValid(OwnShip)) || (OwnAircraft != null && IsInstanceValid(OwnAircraft)) || (OwnHelo != null && IsInstanceValid(OwnHelo)) || (OwnNmesis != null && IsInstanceValid(OwnNmesis)) || (OwnJltv != null && IsInstanceValid(OwnJltv));
        if (Visible) { Refresh(); CallDeferred(MethodName.FitConsoleHeight); }
    }

    public void SetNmesis(Vehicles.NmesisVehicle unit)
    {
        OwnNmesis = unit;
        if (unit != null) { OwnShip = null; OwnAircraft = null; OwnHelo = null; OwnJltv = null; }
        Visible = (OwnShip != null && IsInstanceValid(OwnShip)) || (OwnAircraft != null && IsInstanceValid(OwnAircraft)) || (OwnHelo != null && IsInstanceValid(OwnHelo)) || (OwnNmesis != null && IsInstanceValid(OwnNmesis)) || (OwnJltv != null && IsInstanceValid(OwnJltv));
        if (Visible) { Refresh(); CallDeferred(MethodName.FitConsoleHeight); }
    }

    public void SetJltv(Vehicles.JltvVehicle unit)
    {
        OwnJltv = unit;
        if (unit != null) { OwnShip = null; OwnAircraft = null; OwnHelo = null; OwnNmesis = null; }
        Visible = (OwnShip != null && IsInstanceValid(OwnShip)) || (OwnAircraft != null && IsInstanceValid(OwnAircraft)) || (OwnHelo != null && IsInstanceValid(OwnHelo)) || (OwnNmesis != null && IsInstanceValid(OwnNmesis)) || (OwnJltv != null && IsInstanceValid(OwnJltv));
        if (Visible) { Refresh(); CallDeferred(MethodName.FitConsoleHeight); }
    }

    public override void _Process(double delta)
    {
        if (!Visible) return;
        if (OwnShip != null)
        {
            if (!IsInstanceValid(OwnShip) || !OwnShip.IsInsideTree())
            {
                SetShip(null);
                Closed?.Invoke();
                return;
            }
            Refresh();
        }
        else if (OwnAircraft != null)
        {
            if (!IsInstanceValid(OwnAircraft) || !OwnAircraft.IsInsideTree())
            {
                SetAircraft(null);
                Closed?.Invoke();
                return;
            }
            Refresh();
        }
        else if (OwnHelo != null)
        {
            if (!IsInstanceValid(OwnHelo) || !OwnHelo.IsInsideTree())
            {
                SetHelicopter(null);
                Closed?.Invoke();
                return;
            }
            Refresh();
        }
        else if (OwnNmesis != null)
        {
            if (!IsInstanceValid(OwnNmesis) || !OwnNmesis.IsInsideTree())
            {
                SetNmesis(null);
                Closed?.Invoke();
                return;
            }
            Refresh();
        }
        else if (OwnJltv != null)
        {
            if (!IsInstanceValid(OwnJltv) || !OwnJltv.IsInsideTree())
            {
                SetJltv(null);
                Closed?.Invoke();
                return;
            }
            Refresh();
        }
    }

    private void RebuildSystems(HullState state)
    {
        foreach (Node c in _systemsGrid.GetChildren()) c.QueueFree();
        _systemPills.Clear();
        _builtSystemsFor = OwnShip;
        if (state == null || state.Systems.Count == 0)
        {
            _systemsGrid.AddChild(S.MakeLabel("No damage model", 11, S.TextDim));
            return;
        }
        foreach (string name in state.Systems.Keys.OrderBy(k => k))
        {
            var pill = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            pill.AddThemeStyleboxOverride("panel", S.PanelBox(S.Divider, S.PanelBgDeep, 3, 4));
            var row = new HBoxContainer();
            var nm = S.MakeLabel(name, 10, S.TextPrimary);
            nm.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            nm.ClipText = true;
            var st = S.MakeLabel("UP", 10, S.HealthGood);
            row.AddChild(nm);
            row.AddChild(st);
            pill.AddChild(row);
            _systemsGrid.AddChild(pill);
            _systemPills[name] = st;
        }
    }

    private void RebuildAircraftSystems(Aircraft.Aircraft ac)
    {
        foreach (Node c in _systemsGrid.GetChildren()) c.QueueFree();
        _systemPills.Clear();
        _builtSystemsFor = ac;
        foreach (string name in new[] { "AN/APY-10 Radar", "CFM56 Engines", "Wing Pylons", "IFF / Comms" })
        {
            var pill = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            pill.AddThemeStyleboxOverride("panel", S.PanelBox(S.Divider, S.PanelBgDeep, 3, 4));
            var row = new HBoxContainer();
            var nm = S.MakeLabel(name, 10, S.TextPrimary);
            nm.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            nm.ClipText = true;
            var st = S.MakeLabel("UP", 10, S.HealthGood);
            row.AddChild(nm);
            row.AddChild(st);
            pill.AddChild(row);
            _systemsGrid.AddChild(pill);
            _systemPills[name] = st;
        }
    }

    public void RefreshNow() => Refresh();

    private void Refresh()
    {
        _renameBtn.Visible = false;
        RefreshPestoStrip();
        if (OwnJltv != null)
        {
            var jl = OwnJltv;
            _hullSectionBox.Visible = false;
            _speedControlBox.Visible = false;
            _subControlBox.Visible = false;
            if (_fuelEnduranceBox != null) _fuelEnduranceBox.Visible = false;
            _sm6ControlBox.Visible = false;
            _doctrineControlBox.Visible = false;
            _heloInfoBox.Visible = false;
            _nmesisControlBox.Visible = false;
            _jltvControlBox.Visible = true;
            if (_emconBarBox != null) _emconBarBox.Visible = false;
            if (_airbaseDeckBox != null) _airbaseDeckBox.Visible = false;
            if (_btnNulkaFire != null) _btnNulkaFire.Visible = false;
            if (_fightHurtBox != null) _fightHurtBox.Visible = false;
            if (_acousticStripBox != null) _acousticStripBox.Visible = false;
            if (_buoyStripBox != null) _buoyStripBox.Visible = false;
            _btnAircraft.Visible = false;
            _btnAaEngage.Visible = false;
            _btnAawDefender.Visible = false;
            _btnHeloShutdown.Visible = false;
            _btnPatrolBox.Visible = false;
            _btnFireMission.Visible = false;
            _nameLbl.Text = jl.Name;
            _classLbl.Text = "USMC JLTV · NMESIS COMMAND VEHICLE";

            if (_builtSystemsFor != jl)
            {
                foreach (Node c in _systemsGrid.GetChildren()) c.QueueFree();
                _systemPills.Clear();
                _builtSystemsFor = jl;
                foreach (string sname in new[] { "NMESIS C2 Radio", "Roof Turret", "Cab Crew", "LED Headlights" })
                {
                    var pill = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
                    pill.AddThemeStyleboxOverride("panel", S.PanelBox(S.Divider, S.PanelBgDeep, 3, 4));
                    var row = new HBoxContainer();
                    var lbl = S.MakeLabel(sname, 10, S.TextPrimary);
                    lbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                    var st = S.MakeLabel("UP", 10, S.HealthGood);
                    row.AddChild(lbl); row.AddChild(st);
                    pill.AddChild(row);
                    _systemsGrid.AddChild(pill);
                    _systemPills[sname] = st;
                }
            }
            int ctrlCount = jl.ControlledNmesisCount();
            if (_systemPills.TryGetValue("NMESIS C2 Radio", out var j1)) { j1.Text = $"{ctrlCount} IN 1KM"; j1.AddThemeColorOverride("font_color", ctrlCount > 0 ? S.HealthGood : S.HealthWarn); }
            if (_systemPills.TryGetValue("Cab Crew", out var j3)) { j3.Text = jl.CrewDismounted ? "OUT" : "IN CAB"; j3.AddThemeColorOverride("font_color", jl.CrewDismounted ? S.Unknown : S.HealthGood); }
            if (_systemPills.TryGetValue("LED Headlights", out var j4)) { j4.Text = jl.HeadlightsOn ? "ON" : "OFF"; j4.AddThemeColorOverride("font_color", jl.HeadlightsOn ? S.Unknown : S.TextDim); }

            _courseVal.Text = $"{jl.HeadingDeg:000}° · Elev {jl.GlobalPosition.Y:0} m";
            _speedVal.Text = $"{jl.Speed * 3.6f:0} km/h ({(jl.OnRoadNow ? "ROAD" : "OFF-ROAD")})";
            _missionVal.Text = jl.MissionStatus;
            _missionVal.AddThemeColorOverride("font_color", S.HealthGood);
            var (jlUp, jlReason) = Sensors.Link.Link16.StatusOf(jl);
            _linkVal.Text = jlReason;
            _linkVal.AddThemeColorOverride("font_color", jlUp ? S.HealthGood : S.HealthCrit);
            _weaponsVal.Text = Vehicles.JltvVehicle.MountConfigLabel(jl.MountConfig);
            _weaponsVal.AddThemeColorOverride("font_color", S.RouteCyan);

            _btnJltvCrew.Text = jl.CrewDismounted ? "EMBARK CREW" : "DISMOUNT CREW";
            _btnJltvLights.Text = jl.HeadlightsOn ? "HEADLIGHTS: ON" : "HEADLIGHTS: OFF";
            _btnJltvLights.AddThemeStyleboxOverride("normal", S.ButtonBox(jl.HeadlightsOn ? S.Unknown : S.TextMuted, jl.HeadlightsOn));
            _btnJltvMount.Text = $"MOUNT: {Vehicles.JltvVehicle.MountConfigLabel(jl.MountConfig)}";
            _jltvAlertLbl.Text = string.IsNullOrEmpty(jl.LastAlert) ? "RMB island: Drive on/off roads (1 km C2 radius)" : jl.LastAlert;
            return;
        }

        _jltvControlBox.Visible = false;
        _btnFireMission.Visible = true;

        if (OwnNmesis != null)
        {
            var nm = OwnNmesis;
            _hullSectionBox.Visible = false;
            _speedControlBox.Visible = false;
            _subControlBox.Visible = false;
            if (_fuelEnduranceBox != null) _fuelEnduranceBox.Visible = false;
            _sm6ControlBox.Visible = false;
            _doctrineControlBox.Visible = false;
            _heloInfoBox.Visible = false;
            _nmesisControlBox.Visible = true;
            if (_emconBarBox != null) _emconBarBox.Visible = false;
            if (_airbaseDeckBox != null) _airbaseDeckBox.Visible = false;
            if (_btnNulkaFire != null) _btnNulkaFire.Visible = false;
            if (_fightHurtBox != null) _fightHurtBox.Visible = false;
            if (_acousticStripBox != null) _acousticStripBox.Visible = false;
            if (_buoyStripBox != null) _buoyStripBox.Visible = false;
            _btnAircraft.Visible = false;
            _btnAaEngage.Visible = false;
            _btnAawDefender.Visible = false;
            _btnHeloShutdown.Visible = false;
            _btnPatrolBox.Visible = false;
            _nameLbl.Text = nm.Name;
            _classLbl.Text = "USMC ROGUE-FIRES · NMESIS BATTERY";

            if (_builtSystemsFor != nm)
            {
                foreach (Node c in _systemsGrid.GetChildren()) c.QueueFree();
                _systemPills.Clear();
                _builtSystemsFor = nm;
                foreach (string sname in new[] { "NSM Launch Unit", "ROGUE-Fires Auto", "Link 16 WCS", "LED Headlights" })
                {
                    var pill = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
                    pill.AddThemeStyleboxOverride("panel", S.PanelBox(S.Divider, S.PanelBgDeep, 3, 4));
                    var row = new HBoxContainer();
                    var lbl = S.MakeLabel(sname, 10, S.TextPrimary);
                    lbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                    var st = S.MakeLabel("UP", 10, S.HealthGood);
                    row.AddChild(lbl); row.AddChild(st);
                    pill.AddChild(row);
                    _systemsGrid.AddChild(pill);
                    _systemPills[sname] = st;
                }
            }
            if (_systemPills.TryGetValue("NSM Launch Unit", out var s1)) { s1.Text = nm.LauncherState.ToString().ToUpper(); s1.AddThemeColorOverride("font_color", nm.LauncherState == Vehicles.NmesisLauncherState.Ready ? S.HealthGood : S.RouteCyan); }
            if (_systemPills.TryGetValue("ROGUE-Fires Auto", out var s2))
            {
                bool hasC2 = nm.HasCommandLink(out var cmdV, out float cmdD);
                s2.Text = hasC2 ? $"C2 {cmdD:0}m" : "NO C2!";
                s2.AddThemeColorOverride("font_color", hasC2 ? S.HealthGood : S.HealthCrit);
            }
            if (_systemPills.TryGetValue("LED Headlights", out var s4)) { s4.Text = nm.HeadlightsOn ? "ON" : "OFF"; s4.AddThemeColorOverride("font_color", nm.HeadlightsOn ? S.Unknown : S.TextDim); }

            _courseVal.Text = $"{nm.HeadingDeg:000}° · Elev {nm.GlobalPosition.Y:0} m";
            _speedVal.Text = $"{nm.Speed * 3.6f:0} km/h ({nm.Speed * 1.94384f:0} kn)";
            _missionVal.Text = nm.MissionStatus;
            _missionVal.AddThemeColorOverride("font_color", nm.LauncherState == Vehicles.NmesisLauncherState.Ready ? S.HealthGood : S.RouteCyan);
            var (nlUp, nlReason) = Sensors.Link.Link16.StatusOf(nm);
            _linkVal.Text = nlReason;
            _linkVal.AddThemeColorOverride("font_color", nlUp ? S.HealthGood : S.HealthCrit);
            _weaponsVal.Text = $"NSM: {nm.ReadyCount} / {nm.MaxCells} READY";
            _weaponsVal.AddThemeColorOverride("font_color", nm.ReadyCount > 0 ? S.HealthGood : S.HealthWarn);

            bool up = nm.LauncherState is Vehicles.NmesisLauncherState.Ready or Vehicles.NmesisLauncherState.Elevating;
            _btnNmesisDeploy.Text = up ? "STOW NLU (0°)" : "DEPLOY NLU (+35°)";
            _btnNmesisDeploy.Disabled = nm.LauncherState == Vehicles.NmesisLauncherState.Firing;
            _btnNmesisLights.Text = nm.HeadlightsOn ? "HEADLIGHTS: ON" : "HEADLIGHTS: OFF";
            _btnNmesisLights.AddThemeStyleboxOverride("normal", S.ButtonBox(nm.HeadlightsOn ? S.Unknown : S.TextMuted, nm.HeadlightsOn));
            _nmesisAlertLbl.Text = string.IsNullOrEmpty(nm.LastAlert) ? "RMB island: Drive along roads" : nm.LastAlert;
            return;
        }

        _nmesisControlBox.Visible = false;
        _btnPatrolBox.Visible = true;

        if (OwnHelo != null)
        {
            var h = OwnHelo;
            _hullSectionBox.Visible = false;
            _speedControlBox.Visible = false;
            _subControlBox.Visible = false;
            if (_fuelEnduranceBox != null) _fuelEnduranceBox.Visible = false;
            _sm6ControlBox.Visible = false;
            _doctrineControlBox.Visible = false;
            _heloInfoBox.Visible = true;
            _btnAircraft.Visible = true;
            _btnAaEngage.Visible = false;
            _btnAawDefender.Visible = false;
            _btnAircraft.Text = "AIRCRAFT OPS";
            _btnHeloShutdown.Visible = h.State is Aircraft.HeloState.OnDeckHot or Aircraft.HeloState.OnDeckReady;
            _btnPaxMinus.Visible = h.IsOnDeck;
            _btnPaxPlus.Visible = h.IsOnDeck;
            _nameLbl.Text = h.Name;
            _classLbl.Text = $"MH-60R SEAHAWK · HOST: {h.HostShip?.Name ?? "NONE"}";
            if (_builtSystemsFor != h)
            {
                foreach (Node c in _systemsGrid.GetChildren()) c.QueueFree();
                _systemPills.Clear();
                _builtSystemsFor = h;
                foreach (string name in new[] { "AN/APS-153", "AN/AAS-44 FLIR", "AN/AQS-22 Dip", "M240D Gun" })
                {
                    var pill = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
                    pill.AddThemeStyleboxOverride("panel", S.PanelBox(S.Divider, S.PanelBgDeep, 3, 4));
                    var row = new HBoxContainer();
                    var nm = S.MakeLabel(name, 10, S.TextPrimary);
                    nm.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                    var st = S.MakeLabel("UP", 10, S.HealthGood);
                    row.AddChild(nm); row.AddChild(st);
                    pill.AddChild(row);
                    _systemsGrid.AddChild(pill);
                    _systemPills[name] = st;
                }
            }
            if (_systemPills.TryGetValue("AN/APS-153", out var p1)) { p1.Text = h.RadarEnabled ? "SCAN" : "OFF"; p1.AddThemeColorOverride("font_color", h.RadarEnabled ? S.HealthGood : S.TextDim); }
            if (_systemPills.TryGetValue("AN/AAS-44 FLIR", out var p2)) { p2.Text = h.FlirEnabled ? "ON" : "OFF"; p2.AddThemeColorOverride("font_color", h.FlirEnabled ? S.HealthGood : S.TextDim); }
            if (_systemPills.TryGetValue("AN/AQS-22 Dip", out var p3)) { p3.Text = h.DippingSonarDeployed ? "DIP" : "STOW"; p3.AddThemeColorOverride("font_color", h.DippingSonarDeployed ? S.RouteCyan : S.TextDim); }
            if (_systemPills.TryGetValue("M240D Gun", out var p4)) { p4.Text = $"{h.DoorGunRounds}"; p4.AddThemeColorOverride("font_color", h.DoorGunRounds > 0 ? S.HealthGood : S.HealthWarn); }

            _courseVal.Text = $"{h.HeadingDeg:000}° · Alt {h.GlobalPosition.Y:0} m";
            _speedVal.Text = $"{h.Speed * 1.94384f:0} kn (Ord {h.OrderedSpeedKnots:0} kn)";
            _missionVal.Text = h.MissionStatus;
            _missionVal.AddThemeColorOverride("font_color", h.Crashed || h.RecoveryWindDanger ? S.Hostile : S.RouteCyan);
            var (hlUp, hlReason) = Sensors.Link.Link16.StatusOf(h);
            _linkVal.Text = hlReason;
            _linkVal.AddThemeColorOverride("font_color", hlUp ? S.HealthGood : S.HealthCrit);
            _weaponsVal.Text = $"HF: {h.HellfireReady}/{h.HellfireMax} · Mk54: {h.Mk54Ready}";
            _weaponsVal.AddThemeColorOverride("font_color", h.HellfireReady > 0 ? S.HealthGood : S.HealthWarn);
            _heloFuelVal.Text = h.FuelReadout;
            _heloFuelVal.AddThemeColorOverride("font_color", h.FuelFraction < 0.25f ? S.HealthCrit : S.RouteCyan);
            _heloPaxVal.Text = $"{h.Settings.CrewCount} CREW · {h.Passengers} PAX";

            _syncingHelo = true;
            if (!_dragHeloSpd)
            {
                _heloSpdSlider.MaxValue = h.Settings.MaxSpeedKnots;
                _heloSpdSlider.Value = h.OrderedSpeedKnots;
                _heloSpdVal.Text = $"{h.OrderedSpeedKnots:0} kn";
            }
            if (!_dragHeloAlt)
            {
                _heloAltSlider.MaxValue = h.Settings.MaxAltitude;
                _heloAltSlider.Value = h.OrderedAltitude;
                _heloAltVal.Text = $"{h.OrderedAltitude:0} m";
            }
            _syncingHelo = false;

            _btnHeloRadar.AddThemeStyleboxOverride("normal", S.ButtonBox(S.Friendly, h.RadarEnabled));
            _btnHeloFlir.AddThemeStyleboxOverride("normal", S.ButtonBox(S.Friendly, h.FlirEnabled));
            _btnHeloSonar.AddThemeStyleboxOverride("normal", S.ButtonBox(S.RouteCyan, h.DippingSonarDeployed));
            _btnHeloSonar.Disabled = h.State != Aircraft.HeloState.Airborne;
            _emconBarBox.Visible = false;
            if (_fightHurtBox != null) _fightHurtBox.Visible = false;
            _acousticStripBox.Visible = false;
            if (_airbaseDeckBox != null) _airbaseDeckBox.Visible = false;
            RefreshBuoyStrip(h.SonobuoysRemaining, h.IsAirborne && !h.Crashed);
            _btnHeloMk54.Text = $"DROP MK 54 ({h.Mk54Ready})";
            _btnHeloMk54.Disabled = h.State != Aircraft.HeloState.Airborne || h.Mk54Ready <= 0;
            _btnHeloDoorGun.Text = h.DoorGunAutoEngage ? $"M240D ON ({h.DoorGunRounds})" : "M240D HOLD";
            _btnHeloDoorGun.AddThemeStyleboxOverride("normal", S.ButtonBox(S.Friendly, h.DoorGunAutoEngage));
            return;
        }

        if (OwnAircraft != null)
        {
            var ac = OwnAircraft;
            _hullSectionBox.Visible = false;
            _speedControlBox.Visible = false;
            _subControlBox.Visible = false;
            if (_fuelEnduranceBox != null) _fuelEnduranceBox.Visible = false;
            _sm6ControlBox.Visible = false;
            _doctrineControlBox.Visible = false;
            _heloInfoBox.Visible = false;
            _btnAircraft.Visible = false;
            _btnHeloShutdown.Visible = false;
            bool isAaJet = ac.Loadout != null && (ac.Loadout.Role == Aircraft.Loadouts.AirMissionRole.Barcap
                || (ac.Loadout.PylonWeaponName?.Contains("PL-", StringComparison.OrdinalIgnoreCase) ?? false)
                || (ac.Loadout.PylonWeaponName?.Contains("AAM", StringComparison.OrdinalIgnoreCase) ?? false));
            _btnAaEngage.Visible = isAaJet && !ac.IsOnGround && !ac.IsDestroyed;
            _btnAaEngage.Text = "AA ENGAGE";
            _btnAawDefender.Visible = false;
            _nameLbl.Text = ac.Name;
            string parkTag = ac.Loadout?.ParksOnOutdoorTarmac == true ? "TARMAC" : "HANGAR";
            _classLbl.Text = $"{ac.Loadout?.AircraftType ?? "AIRCRAFT"} · MIN RWY {ac.MinRunwayLengthM:0} m · {parkTag}";
            if (_builtSystemsFor != ac) RebuildAircraftSystems(ac);
            if (_systemPills.TryGetValue("AN/APY-10 Radar", out var rLbl))
            {
                rLbl.Text = ac.RadarEnabled ? "SCAN" : "OFF";
                rLbl.AddThemeColorOverride("font_color", ac.RadarEnabled ? S.HealthGood : S.TextDim);
            }
            _courseVal.Text = $"{ac.HeadingDeg:000}° · Pitch {ac.PitchDeg:+0;-0;0}° · Bank {ac.BankDeg:+0;-0;0}°";
            _speedVal.Text = $"{ac.Speed * 1.94384f:0} kn · {ac.GlobalPosition.Y:0} m · MIN RWY {ac.MinRunwayLengthM:0} m";
            _missionVal.Text = ac.MissionStatus;
            _missionVal.AddThemeColorOverride("font_color", ac.PendingFire != null ? S.Hostile : S.Friendly);
            var (lUp, lReason) = Sensors.Link.Link16.StatusOf(ac);
            _linkVal.Text = lReason;
            _linkVal.AddThemeColorOverride("font_color", lUp ? S.HealthGood : S.HealthCrit);
            int ready = ac.Launcher?.ReadyCount ?? 0;
            int max = ac.Launcher?.MaxCells ?? 4;
            string weapName = !string.IsNullOrEmpty(ac.Loadout?.PylonWeaponName) ? ac.Loadout.PylonWeaponName : $"AGM-84D: {ready} / {max} READY";
            _weaponsVal.Text = weapName;
            _weaponsVal.AddThemeColorOverride("font_color", ready > 0 ? S.HealthGood : S.HealthWarn);
            _emconBarBox.Visible = false;
            if (_fightHurtBox != null) _fightHurtBox.Visible = false;
            _acousticStripBox.Visible = false;
            if (_airbaseDeckBox != null) _airbaseDeckBox.Visible = false;
            if (ac.Fuel != null)
            {
                float maxKg = Mathf.Max(ac.Fuel.MaxInternalFuelKg + ac.Fuel.MaxExternalFuelKg, 1f);
                float pct = Mathf.Clamp(ac.Fuel.TotalFuelKg / maxKg * 100f, 0f, 100f);
                string tag = ac.Fuel.BingoReachedFlag ? " [BINGO]" : ac.Fuel.JokerReachedFlag ? " [JOKER]" : "";
                _classLbl.Text = $"{ac.Loadout?.AircraftType ?? "AIRCRAFT"} · MIN RWY {ac.MinRunwayLengthM:0} m · FUEL {pct:0}%{tag} · ALT {ac.GlobalPosition.Y:0} m";
            }
            RefreshBuoyStrip(ac.SonobuoysRemaining, true);
            return;
        }

        if (OwnShip == null && OwnAirbase != null && IsInstanceValid(OwnAirbase))
        {
            _hullSectionBox.Visible = false;
            _speedControlBox.Visible = false;
            _subControlBox.Visible = false;
            if (_fuelEnduranceBox != null) _fuelEnduranceBox.Visible = false;
            _sm6ControlBox.Visible = false;
            _doctrineControlBox.Visible = false;
            _heloInfoBox.Visible = false;
            _btnAircraft.Visible = false;
            _btnHeloShutdown.Visible = false;
            _emconBarBox.Visible = false;
            if (_fightHurtBox != null) _fightHurtBox.Visible = false;
            _acousticStripBox.Visible = false;
            _buoyStripBox.Visible = false;
            _nameLbl.Text = OwnAirbase.Name;
            _classLbl.Text = $"{OwnAirbase.Settings.Kind.ToString().ToUpperInvariant()} · SIDE {OwnAirbase.Side}";
            RefreshAirbaseDeckStrip(OwnAirbase);
            return;
        }

        _hullSectionBox.Visible = true;
        _speedControlBox.Visible = true;
        _heloInfoBox.Visible = false;
        _btnHeloShutdown.Visible = false;
        _buoyStripBox.Visible = false;
        var sh = OwnShip;
        if (sh == null) return;
        RefreshEmconAndAcoustics(sh);
        RefreshFuelAndUnrep(sh);
        RefreshAirbaseDeckStrip(FindAirbaseForShip(sh));
        bool isSub = sh is Submarine;
        _subControlBox.Visible = isSub;
        if (sh is Submarine sub)
        {
            _syncingDepth = true;
            if (!_draggingDepth)
            {
                _subDepthSlider.MaxValue = sub.SubSettings.TestDepthMeters;
                _subDepthSlider.Value = sub.OrderedDepthMeters;
                _subDepthVal.Text = $"{sub.OrderedDepthMeters:0} m";
            }
            _syncingDepth = false;
            string cavTxt = sub.IsCavitating ? "⚠ CAVITATING!" : $"QUIET (cav > {sub.CavitationSpeedKnots:0} kn)";
            _subAcousticVal.Text = $"DEPTH: {sub.CurrentDepthMeters:0} m ({sub.DepthBandName}) · {cavTxt}";
            _subAcousticVal.AddThemeColorOverride("font_color", sub.IsCavitating ? S.Hostile : S.HealthGood);
            bool act = sub.Sonar?.ActiveEnabled ?? false;
            _btnSubSonar.Text = act ? "SONAR: ACTIVE PING" : "SONAR: PASSIVE";
            _btnSubSonar.AddThemeStyleboxOverride("normal", S.ButtonBox(act ? S.Hostile : S.Friendly, act));
            int rem = sub.Torpedoes?.RemainingRounds ?? 0;
            int rdyT = sub.Torpedoes?.ReadyTubes ?? 0;
            _btnSubTorpedo.Text = $"MK 48 ({rem} · {rdyT}/{sub.SubSettings.TorpedoTubes})";
            _btnSubTorpedo.Disabled = rdyT <= 0;
            RefreshSubWsmPanel(sub);
        }
        var sm6L = sh.GetNodeOrNull<Weapons.Sm6.Sm6VlsLauncher>("Sm6Vls");
        _sm6ControlBox.Visible = sm6L != null;
        _btnAaEngage.Visible = sm6L != null;
        _btnAawDefender.Visible = sm6L != null;
        if (sm6L != null)
        {
            _btnAaEngage.Text = $"AA ENGAGE ({sm6L.Ready})";
            _btnAaEngage.Disabled = sm6L.Ready <= 0;
            bool isAaw = sh.Formation != null && sh.Formation.AawDefender == sh;
            _btnAawDefender.Text = sh.Formation == null
                ? "FORM TASK FORCE (AAW)"
                : (isAaw ? "★ AAW DEFENDER" : "SET AAW DEFENDER");
            _btnAawDefender.AddThemeStyleboxOverride("normal", S.ButtonBox(isAaw ? S.HealthGood : S.Friendly, isAaw));
            var ciwsF = sh.GetNodeOrNull<Weapons.Ciws.CiwsMount>("CiwsFwd");
            var ciwsA = sh.GetNodeOrNull<Weapons.Ciws.CiwsMount>("CiwsAft");
            string ciwsTxt = ciwsF != null && ciwsA != null
                ? $" · CIWS: {ciwsF.AmmoRemaining + ciwsA.AmmoRemaining} rds ({(ciwsF.IsFiring || ciwsA.IsFiring ? "FIRING" : ciwsF.ActiveSensorTag)})"
                : "";
            _sm6StatusLbl.Text = $"{sm6L.Settings.ShortName} · {sm6L.Ready}/{sm6L.MaxCells}{ciwsTxt}";
            _btnSm6Variant.Text = sm6L.Settings.Variant == Weapons.Sm6.Sm6BlockVariant.DualISbt ? "DUAL I (SBT)" : "BLOCK IA";
            _btnSm6Mode.Text = sm6L.TargetMode switch
            {
                Weapons.Sm6.Sm6TargetMode.AutoAllAir => "AUTO (ASCM+ASBM)",
                Weapons.Sm6.Sm6TargetMode.AscmOnly => "ASCM ONLY",
                Weapons.Sm6.Sm6TargetMode.AsbmSbtOnly => "ASBM (SBT)",
                _ => "HOLD FIRE",
            };
            _btnSm6Mode.AddThemeStyleboxOverride("normal", S.ButtonBox(
                sm6L.TargetMode == Weapons.Sm6.Sm6TargetMode.HoldFire ? S.TextMuted : S.Friendly,
                sm6L.TargetMode != Weapons.Sm6.Sm6TargetMode.HoldFire));
            _btnSm6Fire.Disabled = sm6L.Ready <= 0;
        }

        // Unit Self-Defense Doctrine controls
        _doctrineControlBox.Visible = !isSub;
        if (!isSub)
        {
            var dc = ShipDoctrineController.For(sh);
            if (dc != null)
            {
                _syncingDoctrine = true;
                if (_builtDoctrineFor != sh || _doctrinePresetDropdown.ItemCount != dc.Presets.Count)
                {
                    _doctrinePresetDropdown.Clear();
                    for (int i = 0; i < dc.Presets.Count; i++)
                        _doctrinePresetDropdown.AddItem(dc.Presets[i].Name, i);
                    _builtDoctrineFor = sh;
                }
                if (dc.ActivePresetIndex >= 0 && dc.ActivePresetIndex < _doctrinePresetDropdown.ItemCount)
                    _doctrinePresetDropdown.Selected = dc.ActivePresetIndex;
                _syncingDoctrine = false;

                _btnDoctrineToggle.Text = dc.DoctrineActive ? "ACTIVE" : "OFF";
                _btnDoctrineToggle.AddThemeStyleboxOverride("normal", S.ButtonBox(
                    dc.DoctrineActive ? S.HealthGood : S.TextMuted,
                    dc.DoctrineActive));

                if (dc.DoctrineActive && dc.EmconSilencedNow)
                {
                    _doctrineEmconLbl.Visible = true;
                    _doctrineEmconLbl.Text = $"⚠ EMCON ACTIVE ({dc.ActiveEmconThreatName})";
                }
                else
                {
                    _doctrineEmconLbl.Visible = false;
                }
            }
        }

        int embarkedCount = FlightDeckLocator.EmbarkedCountOn(sh);
        _btnAircraft.Visible = embarkedCount > 0;
        _btnAircraft.Text = embarkedCount > 0 ? $"AIRCRAFT ({embarkedCount})" : "AIRCRAFT";
        HullState state = sh.Damage?.State;

        _nameLbl.Text = sh.Record != null ? sh.DisplayName.ToUpperInvariant() : sh.Name;
        _classLbl.Text = state?.Hull?.DisplayName?.ToUpper() ?? $"SURFACE VESSEL · SIDE {sh.Side}";
        if (sh.Record != null) _classLbl.Text += $" · {sh.Name}";
        _renameBtn.Visible = sh.Markings != null;

        _hullCanvas.State = state;
        _hullCanvas.QueueRedraw();

        if (_builtSystemsFor != sh) RebuildSystems(state);

        if (state != null)
        {
            float hp = state.Sections.Sum(x => x.Hp);
            float maxHp = Mathf.Max(state.Sections.Sum(x => x.MaxHp), 1f);
            float ratio = hp / maxHp;
            string extra = "";
            if (state.Sections.Any(x => x.Fire > 0.05f)) extra += " · FIRE";
            if (state.Water > 1f) extra += $" · FLOOD {state.Water:0}t";
            _hullSummary.Text = $"{ratio * 100f:0}%{extra}";
            _hullSummary.AddThemeColorOverride("font_color", S.HealthColor(ratio, state.Sunk));

            foreach (var (name, lbl) in _systemPills)
            {
                if (!state.Systems.TryGetValue(name, out var sys)) continue;
                if (!sys.Down) { lbl.Text = "UP"; lbl.AddThemeColorOverride("font_color", S.HealthGood); }
                else if (sys.Permanent) { lbl.Text = "LOST"; lbl.AddThemeColorOverride("font_color", S.HealthCrit); }
                else { lbl.Text = $"DMG {sys.Repair * 100f:0}%"; lbl.AddThemeColorOverride("font_color", S.HealthWarn); }
            }
        }
        else
        {
            _hullSummary.Text = sh.Sunk ? "SUNK" : "100%";
            _hullSummary.AddThemeColorOverride("font_color", sh.Sunk ? S.HealthCrit : S.HealthGood);
        }

        // Course & speed
        float hdg = sh.CurrentHeadingDeg;
        string ordHdg = sh.Handling != null && !float.IsNaN(sh.Handling.OrderedHeadingDeg) ? $" → {sh.Handling.OrderedHeadingDeg:000}°" : "";
        _courseVal.Text = $"{hdg:000}°{ordHdg}";
        float kn = sh.Speed * 1.94384f;
        string ordSpd = !float.IsNaN(sh.TargetSpeed) && Mathf.Abs(sh.TargetSpeed - sh.Speed) > 0.3f ? $" → {sh.TargetSpeed * 1.94384f:0.0} kn" : "";
        _speedVal.Text = $"{kn:0.0} kn{ordSpd}";

        if (!_draggingSpeed)
        {
            _syncingSpeed = true;
            _speedSlider.MaxValue = Mathf.Max(sh.MaxSpeedKnots, 5f);
            float ordKn = Mathf.Clamp(sh.OrderedSpeedKnots, 0f, (float)_speedSlider.MaxValue);
            _speedSlider.Value = ordKn;
            _speedOrderVal.Text = $"{ordKn:0.0} kn";
            _syncingSpeed = false;
        }

        // Mission / state
        string mission = sh.Sunk ? "SUNK"
            : state?.Foundering == true ? "FOUNDERING"
            : state != null && !state.Quiet ? "DAMAGE CONTROL"
            : sh.MissionStatus;
        _missionVal.Text = mission;
        _missionVal.AddThemeColorOverride("font_color", sh.Sunk || state?.Foundering == true ? S.HealthCrit : S.TextPrimary);

        var (shLinkUp, shLinkReason) = Sensors.Link.Link16.StatusOf(sh);
        _linkVal.Text = shLinkReason;
        _linkVal.AddThemeColorOverride("font_color", shLinkUp ? S.HealthGood : S.HealthCrit);

        // Anti-ship missile readiness (NSM or Harpoon)
        var launcher = FindNsmLauncher?.Invoke(sh);
        if (launcher != null)
        {
            string wName = launcher.WeaponSettings?.ShortName ?? "NSM";
            int ready = launcher.Cells.Count(c => !c.Fired && DamageSystem.IsUp(sh, c.Launcher));
            _weaponsVal.Text = $"{wName}: {ready} / {launcher.Cells.Count} READY";
            _weaponsVal.AddThemeColorOverride("font_color", ready > 0 ? S.HealthGood : S.HealthWarn);
        }
        else
        {
            _weaponsVal.Text = "NONE FITTED";
            _weaponsVal.AddThemeColorOverride("font_color", S.TextDim);
        }
    }

    private void RefreshEmconAndAcoustics(Ship sh)
    {
        _emconBarBox.Visible = true;
        var em = EmconController.For(sh);
        EmconState[] emStates = { EmconState.Alpha, EmconState.Bravo, EmconState.Charlie, EmconState.Delta };
        for (int i = 0; i < 4; i++)
        {
            bool active = em.State == emStates[i];
            Color c = emStates[i] == EmconState.Delta ? S.HealthGood : emStates[i] == EmconState.Charlie ? S.Unknown : S.RouteCyan;
            _emconBtns[i].AddThemeStyleboxOverride("normal", S.ButtonBox(c, active));
        }
        if (em.State == EmconState.Charlie)
        {
            bool on = em.IsBlinkWindowOn;
            _emconBlinkLbl.Text = on ? "● BLINK ON" : "○ BLINK OFF";
            _emconBlinkLbl.AddThemeColorOverride("font_color", on ? S.Unknown : S.TextDim);
        }
        else
        {
            _emconBlinkLbl.Text = em.State.ToString().ToUpper();
            _emconBlinkLbl.AddThemeColorOverride("font_color", em.State == EmconState.Delta ? S.HealthGood : S.RouteCyan);
        }

        var nulka = sh.GetNodeOrNull<Weapons.Nulka.NulkaLauncher>("NulkaLauncher");
        _btnNulkaFire.Visible = nulka != null;
        if (nulka != null)
        {
            _btnNulkaFire.Text = $"LAUNCH NULKA ({nulka.Ready}/{nulka.Tubes.Count})";
            _btnNulkaFire.Disabled = nulka.Ready <= 0;
        }

        RefreshFightHurtStrip(sh);

        var sonar = sh.GetNodeOrNull<SonarSensor>("SonarSensor");
        _acousticStripBox.Visible = sonar != null;
        if (sonar != null)
        {
            var rules = SonarRules.Load();
            float depthM = sh is Submarine sub ? sub.CurrentDepthMeters : 5f;
            bool below = depthM > rules.ThermoclineDepthMeters;
            _acousticLayerLbl.Text = below ? $"BELOW LAYER ({rules.ThermoclineDepthMeters:0} m)" : $"ABOVE LAYER ({rules.ThermoclineDepthMeters:0} m)";
            _acousticLayerLbl.AddThemeColorOverride("font_color", below ? S.RouteCyan : S.Friendly);

            float spdKn = sh.Speed / 0.514444f;
            float cavKn = SonarModel.CavitationSpeedKnots(depthM, sh is Submarine, rules);
            bool cav = spdKn > cavKn;
            _acousticCavLbl.Text = cav ? $"⚠ {spdKn:0} / {cavKn:0} kn (CAV)" : $"{spdKn:0} / {cavKn:0} kn";
            _acousticCavLbl.AddThemeColorOverride("font_color", cav ? S.Hostile : S.HealthGood);

            if (sonar.Settings.HasTowedArray)
            {
                float stabPct = sonar.TowedArrayStability01 * 100f;
                _acousticTaBar.Value = stabPct;
                _acousticTaLbl.Text = $"{stabPct:0}%";
                _acousticTaLbl.AddThemeColorOverride("font_color", stabPct >= 75f ? S.HealthGood : stabPct >= 30f ? S.HealthWarn : S.Hostile);
            }
            else
            {
                _acousticTaBar.Value = 0;
                _acousticTaLbl.Text = "N/A";
                _acousticTaLbl.AddThemeColorOverride("font_color", S.TextDim);
            }
        }
    }

    private void RefreshBuoyStrip(int remaining, bool canDrop)
    {
        _buoyStripBox.Visible = true;
        _buoyCountLbl.Text = $"{remaining} LEFT";
        _buoyCountLbl.AddThemeColorOverride("font_color", remaining > 0 ? S.HealthGood : S.Hostile);
        _btnBuoyType.Text = _selectedBuoyType == SonobuoyType.Difar ? "TYPE: DIFAR" : "TYPE: DICASS";
        _btnBuoyType.AddThemeStyleboxOverride("normal", S.ButtonBox(_selectedBuoyType == SonobuoyType.Difar ? S.RouteCyan : S.Unknown, true));
        _btnBuoyDepth.Text = _selectedBuoyDeep ? "DEPTH: DEEP" : "DEPTH: SHALLOW";
        bool ok = canDrop && remaining > 0;
        _btnBuoySingle.Disabled = !ok;
        _btnBuoyBarrier.Disabled = !ok;
        _btnBuoyBox.Disabled = !ok;
    }

    private void DropActiveAirSonobuoys(SonobuoyPattern pattern)
    {
        SonobuoyPlacementRequested?.Invoke(pattern, _selectedBuoyType, _selectedBuoyDeep);
    }

    private void RefreshFightHurtStrip(Ship sh)
    {
        var st = sh?.Damage?.State;
        if (_fightHurtBox == null) return;
        if (st == null)
        {
            _fightHurtBox.Visible = false;
            return;
        }
        _fightHurtBox.Visible = true;
        var fh = Weapons.Damage.Rules.FightHurtRules.Load();
        float pwr = fh.Enabled ? st.Services.PowerCapacity01 : 1f;
        float cw = fh.Enabled ? st.Services.ChilledWaterCapacity01 : 1f;

        _pwrBar.Value = pwr * 100f;
        _pwrVal.Text = $"{pwr * 100f:0}%";
        _pwrVal.AddThemeColorOverride("font_color", pwr > 0.7f ? S.HealthGood : pwr > 0.35f ? S.Unknown : S.Hostile);

        _cwBar.Value = cw * 100f;
        _cwVal.Text = $"{cw * 100f:0}%";
        _cwVal.AddThemeColorOverride("font_color", cw > 0.7f ? S.RouteCyan : cw > 0.35f ? S.Unknown : S.Hostile);

        int totalLockers = DcAllocator.ResolveLockerCount(st, fh);
        int busy = st.ActiveDcAssignments.Count;
        if (busy == 0)
        {
            _lockersLbl.Text = $"LOCKERS: 0/{totalLockers} IDLE";
            _lockersLbl.AddThemeColorOverride("font_color", S.TextMuted);
        }
        else
        {
            var tags = st.ActiveDcAssignments.Select(a => a.Task switch
            {
                DcTaskKind.BoundaryCoolMagazine => "MAG COOL",
                DcTaskKind.Dewater => "DEWATER",
                DcTaskKind.FightFire => "FIRE",
                DcTaskKind.RepairCombatSystem => $"REP {a.TargetName}",
                DcTaskKind.RepairPropulsion => "REP PROP",
                _ => a.Task.ToString().ToUpper(),
            }).Distinct().Take(3);
            _lockersLbl.Text = $"{busy}/{totalLockers} BUSY: {string.Join(", ", tags)}";
            _lockersLbl.AddThemeColorOverride("font_color", S.Unknown);
        }

        // Pulsing amber/red MAG HEAT alert when CookOffRisk01 > 0.25
        float heat = sh.CookOffRisk01;
        _magHeatBadge.Visible = heat > 0.25f;
        if (_magHeatBadge.Visible)
        {
            bool pulse = ((Time.GetTicksMsec() / 300) % 2) == 0;
            _magHeatBadge.Text = $"⚠ MAG {heat * 100f:0}%";
            _magHeatBadge.AddThemeColorOverride("font_color", heat > 0.65f || pulse ? S.Hostile : S.Unknown);
        }

        _listLockBadge.Visible = sh.FlightDeckLockedByList;
        if (_listLockBadge.Visible)
            _listLockBadge.Text = $"LIST {Mathf.Abs(sh.ListDeg):0}° LOCK";

        _syncingFightHurt = true;
        int dcIdx = _dcPolicyOpt.GetItemIndex((int)st.DcPolicy);
        if (dcIdx >= 0) _dcPolicyOpt.Select(dcIdx);
        int shedIdx = _loadShedOpt.GetItemIndex((int)st.LoadShedPolicy);
        if (shedIdx >= 0) _loadShedOpt.Select(shedIdx);
        _syncingFightHurt = false;
    }

    private void RefreshFuelAndUnrep(Ship sh)
    {
        if (_fuelEnduranceBox == null) return;
        var fuel = sh.Fuel;
        _fuelEnduranceBox.Visible = fuel != null;
        if (fuel == null) return;

        if (fuel.IsNuclear)
        {
            _fuelEnduranceLbl.Text = "FUEL: NUCLEAR · UNLIMITED ENDURANCE";
            _fuelEnduranceLbl.AddThemeColorOverride("font_color", S.HealthGood);
        }
        else
        {
            float pct = fuel.FuelFraction01 * 100f;
            float rCruise = fuel.RangeRemainingNm(15f);
            float rSprint = fuel.RangeRemainingNm(28f);
            _fuelEnduranceLbl.Text = $"FUEL {pct:0}% · {rCruise:N0} nm @ 15 kn / {rSprint:N0} nm @ 28 kn";
            _fuelEnduranceLbl.AddThemeColorOverride("font_color", pct < 20f ? S.Hostile : pct < 40f ? S.HealthWarn : S.RouteCyan);
        }

        var unrep = sh.Unrep;
        if (unrep == null)
        {
            _unrepStatusLbl.Text = "UNREP: N/A";
            _unrepStatusLbl.AddThemeColorOverride("font_color", S.TextDim);
        }
        else if (unrep.RigConnected)
        {
            _unrepStatusLbl.Text = $"UNREP: CONNECTED ({unrep.TargetClf?.Ship?.Name ?? "CLF"})";
            _unrepStatusLbl.AddThemeColorOverride("font_color", S.HealthGood);
        }
        else if (unrep.IsStationKeeping)
        {
            _unrepStatusLbl.Text = $"UNREP: STATIONING ({unrep.TargetClf?.Ship?.Name ?? "CLF"})";
            _unrepStatusLbl.AddThemeColorOverride("font_color", S.Unknown);
        }
        else if (unrep.DockedSite != null)
        {
            _unrepStatusLbl.Text = $"MOORED · {unrep.DockedSite.Name}";
            _unrepStatusLbl.AddThemeColorOverride("font_color", S.Friendly);
        }
        else
        {
            _unrepStatusLbl.Text = "UNREP: STANDBY";
            _unrepStatusLbl.AddThemeColorOverride("font_color", S.TextDim);
        }
    }

    private void RefreshSubWsmPanel(Submarine sub)
    {
        if (_subWsmBadge == null) return;
        var rules = Ships.Wsm.WsmRules.Load();
        var comms = sub.Comms;
        bool locked = rules.EnforceSubComms && sub.CurrentDepthMeters > rules.PeriscopeDepthMaxM;

        if (!rules.EnforceSubComms)
        {
            _subWsmBadge.Text = "WSM: DIRECT (OFF)";
            _subWsmBadge.AddThemeColorOverride("font_color", S.TextMuted);
        }
        else if (locked)
        {
            _subWsmBadge.Text = "DEEP (WSM LOCKED)";
            _subWsmBadge.AddThemeColorOverride("font_color", S.Hostile);
        }
        else
        {
            _subWsmBadge.Text = "PERISCOPE · COMMS OPEN";
            _subWsmBadge.AddThemeColorOverride("font_color", S.HealthGood);
        }

        if (comms != null)
        {
            int sec = Mathf.Max(0, Mathf.RoundToInt((float)comms.SecondsUntilNextWindow));
            int buf = comms.PendingContactReports.Count;
            _subWsmWindowLbl.Text = $"SYNC T+{sec / 60:D2}:{sec % 60:D2} · BUF {buf}";
            _subWsmQueueLbl.Text = comms.PendingOrder != null ? $"QUEUE: {comms.PendingOrder.Label}" : "QUEUE: NONE";
            _subWsmQueueLbl.AddThemeColorOverride("font_color", comms.PendingOrder != null ? S.Unknown : S.TextDim);
            _btnSubVlf.Disabled = !locked;
            _btnSubVlf.Text = comms.VlfBellRingerActive ? "VLF BELL-RINGER SENT" : "SEND VLF BELL-RINGER";
        }
        else
        {
            _subWsmWindowLbl.Text = "NO WSM ZONE";
            _subWsmQueueLbl.Text = "QUEUE: NONE";
            _btnSubVlf.Disabled = true;
        }
    }

    private static AirbaseController FindAirbaseForShip(Ship ship)
    {
        if (ship == null || !IsInstanceValid(ship)) return null;
        foreach (var ab in AirbaseController.All)
            if (ab != null && IsInstanceValid(ab) && ab.HostShip == ship)
                return ab;
        return ship.GetNodeOrNull<AirbaseController>("AirbaseController");
    }

    private void RefreshAirbaseDeckStrip(AirbaseController ab)
    {
        if (_airbaseDeckBox == null) return;
        if (ab == null || !IsInstanceValid(ab))
        {
            _airbaseDeckBox.Visible = false;
            return;
        }

        _airbaseDeckBox.Visible = true;
        var st = ab.DeckState;
        string stateText = st switch
        {
            DeckState.Ready => "READY",
            DeckState.Launching => "LAUNCHING",
            DeckState.Recovering => "RECOVERING",
            DeckState.FoulDeck => "FOUL",
            DeckState.Damaged => "DAMAGED",
            _ => st.ToString().ToUpperInvariant(),
        };
        Color stateCol = st switch
        {
            DeckState.Ready => S.HealthGood,
            DeckState.Launching => S.RouteCyan,
            DeckState.Recovering => S.Unknown,
            _ => S.Hostile,
        };
        _deckStateBadge.Text = stateText;
        _deckStateBadge.AddThemeColorOverride("font_color", stateCol);

        if (ab.Settings.Kind == AirbaseKind.LandAirfield)
        {
            float op = ab.HostSite?.Operational01 ?? 1f;
            _deckWodBadge.Text = $"RWY {ab.RunwayLengthM:0} m · OP {op * 100f:0}%";
            _deckWodBadge.AddThemeColorOverride("font_color", op >= 0.40f ? S.HealthGood : S.Hostile);
        }
        else
        {
            var wod = ab.EvaluateCarrierWod();
            bool wodOk = wod.HeadwindKnots >= ab.Settings.MinWodKnots;
            _deckWodBadge.Text = $"WOD: {wod.HeadwindKnots:0.0} / {ab.Settings.MinWodKnots:0} kn";
            _deckWodBadge.AddThemeColorOverride("font_color", wodOk ? S.HealthGood : S.Unknown);
        }

        int spotted = ab.SpottedSlotsUsed;
        int maxSpots = ab.Settings.SpottedSlots;
        int airborne = ab.Roster.Count(e => e.State == AirframeState.Airborne);
        _deckSlotsLbl.Text = $"SPOTTED: {spotted}/{maxSpots} · AIR: {airborne}";

        var busy = ab.Roster
            .Where(e => e.State is AirframeState.TurningAround or AirframeState.Elevating or AirframeState.Launching or AirframeState.Recovering)
            .Take(2)
            .Select(e => $"{e.Callsign} {(e.State == AirframeState.TurningAround ? "TA" : e.State.ToString()[..3].ToUpperInvariant())} {e.StateTimerSec:0}s")
            .ToList();
        _deckTurnaroundLbl.Text = busy.Count > 0 ? $"CYCLE: {string.Join(" · ", busy)}" : "TURNAROUND: CLEAR";
        _deckTurnaroundLbl.AddThemeColorOverride("font_color", busy.Count > 0 ? S.Unknown : S.TextMuted);

        int alertReady = ab.Roster.Count(e => e.State == AirframeState.SpottedReady
            && (e.Alert5 || (e.RoleTag ?? "").Contains("CAP", StringComparison.OrdinalIgnoreCase)
                || e.Loadout?.Role == Aircraft.Loadouts.AirMissionRole.Barcap));
        _btnScrambleAlert5.Disabled = alertReady <= 0 || st is DeckState.FoulDeck or DeckState.Damaged;
        _btnScrambleAlert5.Text = alertReady > 0 ? $"SCRAMBLE ALERT-5 ({alertReady})" : "SCRAMBLE ALERT-5 (NONE)";
    }

    private void OnScrambleAlert5Pressed()
    {
        AirbaseController ab = OwnAirbase ?? FindAirbaseForShip(OwnShip);
        if (ab == null || !IsInstanceValid(ab)) return;

        RadarTrack tgt = GetSelectedTrack?.Invoke();
        Vector3 threatPos = tgt != null
            ? TrackFiles.EstimateNow(tgt)
            : ab.GlobalPosition + new Vector3(0f, 3500f, -35_000f);

        var sched = AtoScheduler.Current;
        if (sched == null)
        {
            _deckAlertLbl.Text = "No AtoScheduler active.";
            _deckAlertLbl.AddThemeColorOverride("font_color", S.Unknown);
            _deckAlertLbl.Visible = true;
            return;
        }

        var launched = sched.ScrambleAlert(ab, threatPos, out string reason, maxAircraft: 2);
        _deckAlertLbl.Text = launched.Count > 0
            ? $"SCRAMBLED {launched.Count}× ALERT-5 CAP!"
            : $"SCRAMBLE DENIED: {reason}";
        _deckAlertLbl.AddThemeColorOverride("font_color", launched.Count > 0 ? S.HealthGood : S.Hostile);
        _deckAlertLbl.Visible = true;
        Refresh();
    }

    private Control BuildPestoStrip()
    {
        var panel = new PanelContainer();
        panel.AddThemeStyleboxOverride("panel", PestoUiStyle.CardBox(S.PanelBorder, S.PanelBgDeep, 8, 6));

        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 4);

        var topRow = new HBoxContainer();
        topRow.AddThemeConstantOverride("separation", 6);
        var hdr = S.MakeMonoLabel("PESTO READINESS", 9, S.TextMuted, medium: true);
        hdr.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _pestoStatusLbl = S.MakeMonoLabel("PESTO DISABLED", 9, PestoUiStyle.RatingNa, medium: true);
        topRow.AddChild(hdr);
        topRow.AddChild(_pestoStatusLbl);
        col.AddChild(topRow);

        _pestoDisabledLbl = S.MakeMonoLabel("PESTO DISABLED  ·  ENABLE IN F1 TUNING", 9, PestoUiStyle.RatingNa);
        col.AddChild(_pestoDisabledLbl);

        // 6 compact clickable cells: OVERALL + P, E, S, T, O (each pillar cell renders PESTO icon + letter + rating)
        var cells = new HBoxContainer();
        cells.AddThemeConstantOverride("separation", 3);

        var ovBtn = MakePestoStripCell(null, "OVR", out _pestoOverallVal, out _);
        ovBtn.Pressed += () => { if (OwnShip != null) ReadinessDetailsRequested?.Invoke(OwnShip, ShipReadinessWindow.TabOverview); };
        cells.AddChild(ovBtn);

        for (int i = 0; i < 5; i++)
        {
            var pillar = (PestoPillar)i;
            int tabIdx = ShipReadinessWindow.TabPersonnel + i;
            var btn = MakePestoStripCell(pillar, pillar.Letter(), out _pestoPillarVals[i], out _pestoPillarIcons[i]);
            btn.TooltipText = $"Inspect {pillar.DisplayName()} readiness";
            btn.Pressed += () => { if (OwnShip != null) ReadinessDetailsRequested?.Invoke(OwnShip, tabIdx); };
            cells.AddChild(btn);
        }
        _pestoCellsRow = cells;
        col.AddChild(cells);

        var footRow = new HBoxContainer();
        footRow.AddThemeConstantOverride("separation", 6);
        _pestoCasrepLbl = S.MakeMonoLabel("00 ACTIVE CASREPS", 9, S.TextMuted);
        _pestoCasrepLbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        var detailsBtn = new Button
        {
            Text = "READINESS DETAILS ›",
            Flat = true,
            FocusMode = FocusModeEnum.None,
            CustomMinimumSize = new Vector2(0, 18),
        };
        detailsBtn.AddThemeFontSizeOverride("font_size", 9);
        detailsBtn.AddThemeColorOverride("font_color", S.CommandCyan);
        detailsBtn.Pressed += () => { if (OwnShip != null) ReadinessDetailsRequested?.Invoke(OwnShip, ShipReadinessWindow.TabOverview); };
        footRow.AddChild(_pestoCasrepLbl);
        footRow.AddChild(detailsBtn);
        col.AddChild(footRow);

        panel.AddChild(col);
        return panel;
    }

    private static Button MakePestoStripCell(
        PestoPillar? pillar,
        string letter,
        out Label valLabel,
        out PestoUiStyle.PestoIconControl iconCtrl)
    {
        var btn = new Button
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(44, 38),
            FocusMode = FocusModeEnum.None,
        };
        btn.AddThemeStyleboxOverride("normal", PestoUiStyle.CardBox(S.PanelBorder, S.PanelSurface, 2, 3));
        btn.AddThemeStyleboxOverride("hover", PestoUiStyle.CardBox(S.CommandCyan, S.PanelSurface, 2, 3));

        var v = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center, MouseFilter = MouseFilterEnum.Ignore };
        v.SetAnchorsPreset(LayoutPreset.FullRect);
        v.AddThemeConstantOverride("separation", 1);

        var top = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center, MouseFilter = MouseFilterEnum.Ignore };
        top.AddThemeConstantOverride("separation", 3);
        if (pillar.HasValue)
        {
            iconCtrl = new PestoUiStyle.PestoIconControl(pillar.Value, 11f, S.TextMuted);
            top.AddChild(iconCtrl);
        }
        else
        {
            iconCtrl = null;
        }
        var l = S.MakeMonoLabel(letter, 9, S.TextMuted, medium: true);
        l.MouseFilter = MouseFilterEnum.Ignore;
        top.AddChild(l);
        v.AddChild(top);

        valLabel = S.MakeMonoLabel("C1", 11, PestoUiStyle.RatingC1, medium: true);
        valLabel.HorizontalAlignment = HorizontalAlignment.Center;
        valLabel.MouseFilter = MouseFilterEnum.Ignore;
        v.AddChild(valLabel);

        btn.AddChild(v);
        return btn;
    }

    private void RefreshPestoStrip()
    {
        if (_pestoStripBox == null) return;
        if (OwnShip == null || !IsInstanceValid(OwnShip))
        {
            _pestoStripBox.Visible = false;
            return;
        }
        _pestoStripBox.Visible = true;
        var rules = PestoRules.Load();
        if (!rules.Enabled)
        {
            _pestoStatusLbl.Text = "DISABLED";
            _pestoStatusLbl.AddThemeColorOverride("font_color", PestoUiStyle.RatingNa);
            _pestoDisabledLbl.Visible = true;
            _pestoCellsRow.Visible = false;
            _pestoCasrepLbl.Text = "PESTO OFF";
            return;
        }

        var st = OwnShip.EnsureReadiness();
        st.RefreshFromShip(OwnShip, rules);

        _pestoDisabledLbl.Visible = false;
        _pestoCellsRow.Visible = true;

        Color ovCol = PestoUiStyle.ColorFor(st.OverallRating);
        _pestoStatusLbl.Text = st.OverallRating.ShortDescriptor();
        _pestoStatusLbl.AddThemeColorOverride("font_color", ovCol);
        _pestoOverallVal.Text = st.OverallRating.Code();
        _pestoOverallVal.AddThemeColorOverride("font_color", ovCol);

        for (int i = 0; i < 5; i++)
        {
            var r = st.PillarRatings[(PestoPillar)i];
            Color rc = PestoUiStyle.ColorFor(r);
            _pestoPillarVals[i].Text = r == ReadinessRating.NotApplicable ? "—" : r.Code();
            _pestoPillarVals[i].AddThemeColorOverride("font_color", rc);
            if (_pestoPillarIcons[i] != null)
            {
                _pestoPillarIcons[i].Tint = rc;
                _pestoPillarIcons[i].QueueRedraw();
            }
        }

        int open = st.OpenCasrepCount;
        _pestoCasrepLbl.Text = $"{open:00} ACTIVE CASREP{(open == 1 ? "" : "S")}";
        _pestoCasrepLbl.AddThemeColorOverride("font_color", open > 0 ? PestoUiStyle.RatingC3 : S.TextMuted);
    }
}
