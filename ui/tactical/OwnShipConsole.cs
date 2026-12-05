using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using NavalWargame.Sensors.Radar;
using NavalWargame.Ships;
using NavalWargame.Ships.Hulls;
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
    public event Action<Aircraft.Aircraft> AircraftFireMissionRequested;
    public event Action<Aircraft.Helicopter> HeloFireMissionRequested;
    public event Action<Vehicles.NmesisVehicle> NmesisFireMissionRequested;
    public event Action PatrolBoxRequested;
    public event Action<Ship> AircraftControlRequested;
    public event Action<Aircraft.Helicopter> HeloControlRequested;
    public event Action<Submarine> FireTorpedoRequested;
    public event Action<Ship> FireSm6Requested;
    public event Action<Ship> DoctrineRequested;
    public event Action ConvoyLeaderRequested;

    public Ship OwnShip { get; private set; }
    public Aircraft.Aircraft OwnAircraft { get; private set; }
    public Aircraft.Helicopter OwnHelo { get; private set; }
    public Vehicles.NmesisVehicle OwnNmesis { get; private set; }
    public Vehicles.JltvVehicle OwnJltv { get; private set; }

    private Label _nameLbl, _classLbl, _hullSummary;
    private Control _hullSectionBox, _heloInfoBox, _nmesisControlBox, _jltvControlBox, _subControlBox, _sm6ControlBox, _doctrineControlBox;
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
    private Button _btnPatrolBox, _btnFireMission, _btnAircraft, _btnHeloShutdown, _btnPaxMinus, _btnPaxPlus;
    private Node _builtSystemsFor;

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
        OffsetTop = 14f;
        MouseFilter = MouseFilterEnum.Stop;
        AddThemeStyleboxOverride("panel", S.PanelBox(S.Friendly, S.PanelBg, 5, 10));

        var root = new VBoxContainer();
        root.AddThemeConstantOverride("separation", 6);
        AddChild(root);

        // ---- Header
        var header = new HBoxContainer();
        var titleBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        titleBox.AddThemeConstantOverride("separation", 0);
        _nameLbl = S.MakeLabel("OWN SHIP", 15, S.Friendly);
        _classLbl = S.MakeLabel("WARSHIP", 10, S.TextMuted);
        titleBox.AddChild(_nameLbl);
        titleBox.AddChild(_classLbl);
        var close = S.MakeButton("×", S.TextMuted);
        close.CustomMinimumSize = new Vector2(26, 22);
        close.Pressed += () => { SetShip(null); SetAircraft(null); SetHelicopter(null); SetNmesis(null); SetJltv(null); Closed?.Invoke(); };
        header.AddChild(titleBox);
        header.AddChild(close);
        S.MakeDraggable(this, header);
        root.AddChild(header);

        root.AddChild(S.MakeDivider());

        // ---- Hull section health model (ships only)
        var hullBox = new VBoxContainer();
        hullBox.AddThemeConstantOverride("separation", 4);
        var hullHdr = new HBoxContainer();
        var hl = S.MakeLabel("HULL INTEGRITY BY SECTION", 10, S.Friendly);
        hl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _hullSummary = S.MakeLabel("100%", 11, S.HealthGood);
        hullHdr.AddChild(hl);
        hullHdr.AddChild(_hullSummary);
        hullBox.AddChild(hullHdr);

        _hullCanvas = new HullCanvas { CustomMinimumSize = new Vector2(0, 74), MouseFilter = MouseFilterEnum.Ignore };
        hullBox.AddChild(_hullCanvas);
        _hullSectionBox = hullBox;
        root.AddChild(hullBox);

        // ---- Equipment health (expanded vertically so more systems are visible at once)
        root.AddChild(S.MakeLabel("EQUIPMENT & SYSTEMS", 10, S.Friendly));
        var sysScroll = new ScrollContainer
        {
            CustomMinimumSize = new Vector2(0, 152),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        _systemsGrid = new GridContainer { Columns = 2, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _systemsGrid.AddThemeConstantOverride("h_separation", 6);
        _systemsGrid.AddThemeConstantOverride("v_separation", 4);
        sysScroll.AddChild(_systemsGrid);
        root.AddChild(sysScroll);

        root.AddChild(S.MakeDivider());

        // ---- Status
        root.AddChild(S.MakeLabel("STATUS", 10, S.Friendly));
        root.AddChild(S.MakeKvRow("Course", out _courseVal));
        root.AddChild(S.MakeKvRow("Speed", out _speedVal));
        root.AddChild(S.MakeKvRow("Mission", out _missionVal));
        root.AddChild(S.MakeKvRow("Link 16", out _linkVal));
        root.AddChild(S.MakeKvRow("AShM Cells", out _weaponsVal));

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
        _btnHeloMk54.Pressed += () => { OwnHelo?.DropMk54(GetSelectedTrack?.Invoke()); Refresh(); };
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
        _subControlBox = subBox;
        _subControlBox.Visible = false;
        root.AddChild(subBox);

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

        var moveHint = S.MakeLabel("RMB sea: Move · Shift+RMB: Queue Waypoint", 10, S.TextDim);
        moveHint.HorizontalAlignment = HorizontalAlignment.Center;
        root.AddChild(moveHint);

        Visible = false;
    }

    public void SetShip(Ship ship)
    {
        OwnShip = ship;
        if (ship != null) { OwnAircraft = null; OwnHelo = null; OwnNmesis = null; OwnJltv = null; }
        Visible = (OwnShip != null && IsInstanceValid(OwnShip)) || (OwnAircraft != null && IsInstanceValid(OwnAircraft)) || (OwnHelo != null && IsInstanceValid(OwnHelo)) || (OwnNmesis != null && IsInstanceValid(OwnNmesis)) || (OwnJltv != null && IsInstanceValid(OwnJltv));
        if (Visible) Refresh();
    }

    public void SetAircraft(Aircraft.Aircraft ac)
    {
        OwnAircraft = ac;
        if (ac != null) { OwnShip = null; OwnHelo = null; OwnNmesis = null; OwnJltv = null; }
        Visible = (OwnShip != null && IsInstanceValid(OwnShip)) || (OwnAircraft != null && IsInstanceValid(OwnAircraft)) || (OwnHelo != null && IsInstanceValid(OwnHelo)) || (OwnNmesis != null && IsInstanceValid(OwnNmesis)) || (OwnJltv != null && IsInstanceValid(OwnJltv));
        if (Visible) Refresh();
    }

    public void SetHelicopter(Aircraft.Helicopter helo)
    {
        OwnHelo = helo;
        if (helo != null) { OwnShip = null; OwnAircraft = null; OwnNmesis = null; OwnJltv = null; }
        Visible = (OwnShip != null && IsInstanceValid(OwnShip)) || (OwnAircraft != null && IsInstanceValid(OwnAircraft)) || (OwnHelo != null && IsInstanceValid(OwnHelo)) || (OwnNmesis != null && IsInstanceValid(OwnNmesis)) || (OwnJltv != null && IsInstanceValid(OwnJltv));
        if (Visible) Refresh();
    }

    public void SetNmesis(Vehicles.NmesisVehicle unit)
    {
        OwnNmesis = unit;
        if (unit != null) { OwnShip = null; OwnAircraft = null; OwnHelo = null; OwnJltv = null; }
        Visible = (OwnShip != null && IsInstanceValid(OwnShip)) || (OwnAircraft != null && IsInstanceValid(OwnAircraft)) || (OwnHelo != null && IsInstanceValid(OwnHelo)) || (OwnNmesis != null && IsInstanceValid(OwnNmesis)) || (OwnJltv != null && IsInstanceValid(OwnJltv));
        if (Visible) Refresh();
    }

    public void SetJltv(Vehicles.JltvVehicle unit)
    {
        OwnJltv = unit;
        if (unit != null) { OwnShip = null; OwnAircraft = null; OwnHelo = null; OwnNmesis = null; }
        Visible = (OwnShip != null && IsInstanceValid(OwnShip)) || (OwnAircraft != null && IsInstanceValid(OwnAircraft)) || (OwnHelo != null && IsInstanceValid(OwnHelo)) || (OwnNmesis != null && IsInstanceValid(OwnNmesis)) || (OwnJltv != null && IsInstanceValid(OwnJltv));
        if (Visible) Refresh();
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
        if (OwnJltv != null)
        {
            var jl = OwnJltv;
            _hullSectionBox.Visible = false;
            _speedControlBox.Visible = false;
            _subControlBox.Visible = false;
            _sm6ControlBox.Visible = false;
            _doctrineControlBox.Visible = false;
            _heloInfoBox.Visible = false;
            _nmesisControlBox.Visible = false;
            _jltvControlBox.Visible = true;
            _btnAircraft.Visible = false;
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
            _sm6ControlBox.Visible = false;
            _doctrineControlBox.Visible = false;
            _heloInfoBox.Visible = false;
            _nmesisControlBox.Visible = true;
            _btnAircraft.Visible = false;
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
            _sm6ControlBox.Visible = false;
            _doctrineControlBox.Visible = false;
            _heloInfoBox.Visible = true;
            _btnAircraft.Visible = true;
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
            _sm6ControlBox.Visible = false;
            _doctrineControlBox.Visible = false;
            _heloInfoBox.Visible = false;
            _btnAircraft.Visible = false;
            _btnHeloShutdown.Visible = false;
            _nameLbl.Text = ac.Name;
            _classLbl.Text = $"MARITIME PATROL AIRCRAFT · ALT {ac.GlobalPosition.Y:0} m";
            if (_builtSystemsFor != ac) RebuildAircraftSystems(ac);
            if (_systemPills.TryGetValue("AN/APY-10 Radar", out var rLbl))
            {
                rLbl.Text = ac.RadarEnabled ? "SCAN" : "OFF";
                rLbl.AddThemeColorOverride("font_color", ac.RadarEnabled ? S.HealthGood : S.TextDim);
            }
            _courseVal.Text = $"{ac.HeadingDeg:000}° · Bank {ac.BankDeg:+0;-0;0}°";
            _speedVal.Text = $"{ac.Speed * 1.94384f:0} kn · {ac.GlobalPosition.Y:0} m";
            _missionVal.Text = ac.MissionStatus;
            _missionVal.AddThemeColorOverride("font_color", ac.PendingFire != null ? S.Hostile : S.Friendly);
            var (lUp, lReason) = Sensors.Link.Link16.StatusOf(ac);
            _linkVal.Text = lReason;
            _linkVal.AddThemeColorOverride("font_color", lUp ? S.HealthGood : S.HealthCrit);
            int ready = ac.Launcher?.ReadyCount ?? 0;
            int max = ac.Launcher?.MaxCells ?? 4;
            _weaponsVal.Text = $"AGM-84D: {ready} / {max} READY";
            _weaponsVal.AddThemeColorOverride("font_color", ready > 0 ? S.HealthGood : S.HealthWarn);
            return;
        }

        _hullSectionBox.Visible = true;
        _speedControlBox.Visible = true;
        _heloInfoBox.Visible = false;
        _btnHeloShutdown.Visible = false;
        var sh = OwnShip;
        if (sh == null) return;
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
        }
        var sm6L = sh.GetNodeOrNull<Weapons.Sm6.Sm6VlsLauncher>("Sm6Vls");
        _sm6ControlBox.Visible = sm6L != null;
        if (sm6L != null)
        {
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

        _btnAircraft.Visible = sh.EmbarkedHelos.Count > 0;
        _btnAircraft.Text = sh.EmbarkedHelos.Count > 0 ? $"AIRCRAFT ({sh.EmbarkedHelos.Count})" : "AIRCRAFT";
        HullState state = sh.Damage?.State;

        _nameLbl.Text = sh.Name;
        _classLbl.Text = state?.Hull?.DisplayName?.ToUpper() ?? $"SURFACE VESSEL · SIDE {sh.Side}";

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
}
