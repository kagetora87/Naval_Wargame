using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using NavalWargame.Aircraft;
using NavalWargame.CameraRig;
using NavalWargame.Aircraft.Airbase;
using NavalWargame.Aircraft.Ato;
using NavalWargame.Sensors.Radar;
using NavalWargame.Sensors.Sonar;
using NavalWargame.Ships;
using NavalWargame.Ships.Vision;
using NavalWargame.Weapons;
using S = NavalWargame.Ui.Tactical.TacticalStyle;

namespace NavalWargame.Ui.Tactical;

/// <summary>
/// Root CanvasLayer for the tactical CIC interface:
///   - <see cref="NtdsOverlay"/>: modernized NTDS symbols for own-side ships and radar tracks, selection reticles, route preview
///   - <see cref="ContactCard"/>: fixed-size top-left card for the selected radar track
///   - <see cref="OwnShipConsole"/>: top-right console for the selected own ship (hull section health, systems, status, functions)
///   - <see cref="FireMissionPlanner"/>: bottom-center planner for track targeting, weapon assignment, flight profile &amp; waypoints
/// Dual selection scheme:
///   - Selecting a radar track NEVER deselects your Own Ship.
///   - Selecting an own-side ship switches Own Ship without closing the Contact Card.
///   - Right-click exits waypoint mode first, else clears the Selected Track; Esc clears Selected Track, then Own Ship.
/// </summary>
public partial class TacticalHud : CanvasLayer
{
    public RtsCamera CameraRig;
    public Func<Ship, NsmLauncher> FindNsmLauncher;

    public NtdsOverlay Overlay { get; private set; }
    public NtdsDisplayPanel DisplayPanel { get; private set; }
    public ContactCard ContactCard { get; private set; }
    public BuildingCard BuildingCard { get; private set; }
    public OwnShipConsole OwnShipConsole { get; private set; }
    public MassOrdersPanel MassOrders { get; private set; }
    public WarfareCommanderWindow WarfareCommander { get; private set; }
    public ScreenCommanderWindow ScreenCommander { get; private set; }
    public AircraftControlWindow AircraftControl { get; private set; }
    public DoctrineWindow DoctrineWindow { get; private set; }
    public ConvoyLeaderWindow ConvoyLeader { get; private set; }
    public FireMissionPlanner Planner { get; private set; }
    public FireMissionQueueCard FireMissionQueue { get; private set; }
    public Theater.MocDashboard MocDashboard { get; private set; }
    public Readiness.ShipReadinessWindow ShipReadiness { get; private set; }
    public Readiness.FleetReadinessWindow FleetReadiness { get; private set; }
    public Readiness.CasrepManagementWindow CasrepManager { get; private set; }
    public Readiness.CasrepNotificationFeed CasrepNotices { get; private set; }
    public Theater.AarReplayBar AarReplayBar { get; private set; }
    public Theater.AtoBoard AtoBoard { get; private set; }
    public Scenarios.ScenarioBrowser ScenarioBrowser { get; private set; }
    public Scenarios.OpordBriefingScreen OpordBriefing { get; private set; }
    public Scenarios.AarDebriefScreen AarDebrief { get; private set; }
    public Scenarios.ScenarioEditor ScenarioEditor { get; private set; }
    public Missions.FlashTrafficBanner FlashTrafficBanner { get; private set; }
    public Missions.InstructorInjectDrawer InstructorDrawer { get; private set; }
    public DebugToolsWindow DebugTools { get; private set; }
    public PanelContainer PreHHourBanner { get; private set; }
    private Label _preHHourTitleLbl;

    // Unified Top Navigation Bar & Bottom Status Strip
    private Button _navNtdsBtn, _navMocBtn, _navAarBtn, _navAtoBtn, _navCwcBtn, _navScenBtn, _navDebriefBtn, _navDebugBtn;
    private Button _navPauseBtn;
    private Label _simClockLbl, _simStateLbl;
    private PanelContainer _simStateBadge;
    private Label _footerUnitsLbl, _footerHostilesLbl, _footerModeLbl;
    private double _simElapsedSec;
    private float _chromeRefreshAccum;

    public event Action<string, World.Scenarios.ScenarioDefinition, World.Campaign.CampaignMode, bool> ScenarioLaunchRequested;
    public event Action MainMenuRequested;

    public Ship SelectedOwnShip { get; private set; }
    public readonly List<Ship> SelectedOwnShips = new();
    public Aircraft.Aircraft SelectedOwnAircraft { get; private set; }
    public Aircraft.Helicopter SelectedOwnHelo { get; private set; }
    public Vehicles.NmesisVehicle SelectedOwnNmesis { get; private set; }
    public Vehicles.JltvVehicle SelectedOwnJltv { get; private set; }
    public readonly List<Vehicles.GroundVehicleBase> SelectedOwnVehicles = new();
    public RadarTrack SelectedTrack { get; private set; }
    public bool PatrolBoxMode { get; private set; }
    private bool _scarBoxMode;
    private bool _buoyPlacementActive;
    private bool _orbitPlacementActive;
    private AtoMissionKind _orbitPlacementKind = AtoMissionKind.AewCecOrbit;
    private Node3D _buoyPlaceUnit;
    private bool _mk54TargetMode;
    private Aircraft.Helicopter _mk54Helo;
    private SonobuoyPattern _buoyPlacePattern = SonobuoyPattern.Single;
    private SonobuoyType _buoyPlaceType = SonobuoyType.Difar;
    private bool _buoyPlaceDeep = true;

    public override void _Ready()
    {
        Layer = 20;
        ProcessMode = ProcessModeEnum.Always;
        FindNsmLauncher ??= DefaultFindLauncher;

        Overlay = new NtdsOverlay
        {
            Name = "NtdsOverlay",
            Camera = CameraRig?.Camera,
            GetOwnShip = () => SelectedOwnShip,
            GetSelectedShips = () => SelectedOwnShips,
            GetOwnAircraft = () => SelectedOwnAircraft,
            GetOwnHelo = () => SelectedOwnHelo,
            GetOwnNmesis = () => SelectedOwnNmesis,
            GetOwnJltv = () => SelectedOwnJltv,
            GetSelectedVehicles = () => SelectedOwnVehicles,
            GetGroundFormationPreview = (anchor, hdg) => ConvoyLeader?.ComputeWorldFormationSlots(anchor, hdg, SelectedOwnVehicles),
            GetSelectedTrack = () => SelectedTrack,
            IsWaypointMode = () => Planner.Visible && Planner.WaypointMode,
            IsPatrolBoxMode = () => PatrolBoxMode || _scarBoxMode,
            IsMk54TargetMode = () => _mk54TargetMode,
            GetSonobuoyPlacementMode = () => (_buoyPlacementActive, _buoyPlacePattern, _buoyPlaceType, _buoyPlaceDeep),
            GetOrbitPlacementMode = () => (_orbitPlacementActive, _orbitPlacementKind),
            GetWaypoints = () => Planner.Waypoints,
            GetMissionTrack = () => Planner.Visible && Planner.SelectedLaunchMode == MissileLaunchMode.Rbl ? Planner.TargetTrack : null,
            GetBolPreview = () => Planner.Visible && Planner.SelectedLaunchMode == MissileLaunchMode.Bol
                ? (true, Planner.SelectedBolDirection, Planner.SelectedBolEnableDistance, Planner.SelectedBolDestructRange)
                : (false, Vector3.Forward, 0f, 0f),
            GetRouteIssues = () => Planner.Visible ? Planner.RouteIssues : null,
            GetAarReplayFrame = () => AarReplayBar != null && AarReplayBar.Visible ? (AarReplayBar.CurrentFrame, AarReplayBar.GodView) : (null, false),
        };
        Overlay.OwnShipClicked += SelectOwnShip;
        Overlay.OwnShipShiftClicked += ToggleShipInSelection;
        Overlay.ShipsBoxSelected += SelectOwnShips;
        Overlay.OwnAircraftClicked += SelectOwnAircraft;
        Overlay.OwnHeloClicked += SelectOwnHelo;
        Overlay.OwnNmesisClicked += SelectOwnNmesis;
        Overlay.OwnJltvClicked += SelectOwnJltv;
        Overlay.OwnVehicleShiftClicked += ToggleVehicleInSelection;
        Overlay.VehiclesBoxSelected += SelectOwnVehicles;
        Overlay.TrackClicked += SelectTrack;
        Overlay.SeaWaypointClicked += pt => { if (Planner.AddWaypoint(pt)) UiSfx.PlayWaypoint(this); };
        Overlay.SeaMoveOrderClicked += OnMoveOrder;
        Overlay.GroundFormationOrdered += OnGroundFormationOrdered;
        Overlay.PatrolBoxDefined += OnPatrolBoxDefined;
        Overlay.SonobuoyPatternDefined += OnSonobuoyPatternDefined;
        Overlay.OrbitRacetrackDefined += OnOrbitRacetrackDefined;
        Overlay.WaypointDragged += (idx, pt) => Planner.MoveWaypoint(idx, pt);
        Overlay.WaypointRemoved += idx => Planner.RemoveWaypoint(idx);
        Overlay.RightClicked += OnRightClick;
        Overlay.MapClicked += OnTacticalMapClicked;
        AddChild(Overlay);

        DisplayPanel = new NtdsDisplayPanel { Name = "NtdsDisplayPanel" };
        Overlay.Display = DisplayPanel.Settings;
        AddChild(DisplayPanel);

        MocDashboard = new Theater.MocDashboard { Name = "MocDashboard" };
        MocDashboard.FleetReadinessRequested += () => FleetReadiness?.Open();
        MocDashboard.CasrepRegisterRequested += () => CasrepManager?.Open();
        AddChild(MocDashboard);

        AarReplayBar = new Theater.AarReplayBar { Name = "AarReplayBar" };
        AddChild(AarReplayBar);

        AtoBoard = new Theater.AtoBoard
        {
            Name = "AtoBoard",
            GetSelectedTrack = () => SelectedTrack,
            Visible = false,
        };
        AtoBoard.OrbitPlacementRequested += kind =>
        {
            PatrolBoxMode = false;
            _buoyPlacementActive = false;
            _mk54TargetMode = false;
            _orbitPlacementActive = true;
            _orbitPlacementKind = kind;
        };
        AddChild(AtoBoard);

        // ---- Unified Top Navigation Bar & Bottom Status Strip
        BuildTopNavAndFooter();

        WarfareCommander = new WarfareCommanderWindow { Name = "WarfareCommanderWindow" };
        WarfareCommander.AirTrackSelected += tr =>
        {
            if (tr == null) return;
            SelectTrack(tr);
            if (CameraRig != null)
            {
                Vector3 est = TrackFiles.EstimateNow(tr);
                CameraRig.Focus = est with { Y = 0f };
            }
        };
        WarfareCommander.FriendlyAircraftSelected += ac =>
        {
            if (ac == null || !IsInstanceValid(ac)) return;
            SelectOwnAircraft(ac);
            if (CameraRig != null)
                CameraRig.Focus = ac.GlobalPosition with { Y = 0f };
        };
        WarfareCommander.FriendlyShipSelected += sh =>
        {
            if (sh == null || !IsInstanceValid(sh) || sh.Sunk) return;
            SelectOwnShip(sh);
            if (CameraRig != null)
                CameraRig.Focus = sh.GlobalPosition with { Y = 0f };
        };
        WarfareCommander.FriendlyHeloSelected += h =>
        {
            if (h == null || !IsInstanceValid(h) || h.Crashed) return;
            SelectOwnHelo(h);
            if (CameraRig != null)
                CameraRig.Focus = h.GlobalPosition with { Y = 0f };
        };
        WarfareCommander.WorldFocusRequested += pt =>
        {
            if (CameraRig != null) CameraRig.Focus = pt with { Y = 0f };
        };
        WarfareCommander.DesignateSagRequested += () =>
        {
            int side = VisionRules.Load().PlayerSide;
            var cwc = Weapons.Doctrine.WarfareCommanderState.ForSide(side);
            var candidates = SelectedOwnShips.Where(s => s != null && IsInstanceValid(s) && !s.Sunk && s.Side == side && s is not Submarine).ToList();
            if (candidates.Count == 0)
                candidates = cwc.GetFriendlyShips().Where(s => s is not Submarine).Take(2).ToList();
            var sag = cwc.DesignateSag(candidates, "SAG Alpha");
            if (sag != null)
            {
                UiSfx.PlayMoveConfirm(this);
                GD.Print($"_Z SCC: Designated {sag.Name} with {sag.Stations.Count} surface ship(s).");
                WarfareCommander.RefreshAll();
            }
        };
        WarfareCommander.SelectSagRequested += () =>
        {
            int side = VisionRules.Load().PlayerSide;
            var sag = Weapons.Doctrine.WarfareCommanderState.ForSide(side).SagGroup;
            if (sag == null) return;
            var alive = sag.Stations.Keys.Where(Weapons.Doctrine.WarfareCommanderState.IsAliveShip).ToList();
            if (alive.Count > 0)
            {
                SelectOwnShips(alive);
                if (CameraRig != null) CameraRig.Focus = alive[0].GlobalPosition with { Y = 0f };
            }
        };
        WarfareCommander.ScarZoneDrawRequested += () =>
        {
            PatrolBoxMode = false;
            _buoyPlacementActive = false;
            _mk54TargetMode = false;
            _orbitPlacementActive = false;
            _scarBoxMode = true;
            GD.Print("_Z SCC: Left-click and drag on the map to define the SCAR Mission Zone.");
        };
        WarfareCommander.OpenAtoBoardRequested += () =>
        {
            if (AtoBoard != null)
            {
                AtoBoard.Visible = true;
                AtoBoard.RefreshNow();
            }
        };
        WarfareCommander.OpenFirePlannerRequested += () =>
        {
            if (SelectedOwnAircraft != null && IsInstanceValid(SelectedOwnAircraft))
            {
                Planner?.OpenAircraft(SelectedOwnAircraft, SelectedTrack);
                return;
            }
            int side = VisionRules.Load().PlayerSide;
            var cwc = Weapons.Doctrine.WarfareCommanderState.ForSide(side);
            Ship shooter = SelectedOwnShip != null && IsInstanceValid(SelectedOwnShip) && !SelectedOwnShip.Sunk
                ? SelectedOwnShip
                : cwc.GetTlamShooters().FirstOrDefault(x => x.Ready > 0).Ship
                  ?? cwc.ResolveActiveAsuwShooter()
                  ?? cwc.Flagship
                  ?? cwc.GetFriendlyShips().FirstOrDefault();
            if (shooter != null)
            {
                SelectOwnShip(shooter);
                Planner?.Open(shooter, SelectedTrack);
            }
        };
        WarfareCommander.StatusMessage += msg =>
        {
            if (!string.IsNullOrEmpty(msg)) GD.Print(msg);
        };
        AddChild(WarfareCommander);

        // Developer-only Debug Tools Window (opened via yellow DEBUG button to the right of DEBRIEF)
        DebugTools = new DebugToolsWindow { Name = "DebugToolsWindow" };
        DebugTools.Hooks.Toggle054bOffensive = () =>
        {
            var redCwc = Weapons.Doctrine.WarfareCommanderState.ForSide(1);
            bool nowActive = redCwc.AsuwWeaponsPolicy == Weapons.Doctrine.RoeState.WeaponsHold;
            redCwc.AsuwWeaponsPolicy = nowActive ? Weapons.Doctrine.RoeState.WeaponsFree : Weapons.Doctrine.RoeState.WeaponsHold;
            redCwc.StrikePolicy = Weapons.Doctrine.StrikeReleasePolicy.StrikeHold;
            FlashTrafficBanner?.PushMessage(
                "DEBUG · HOSTILE TYPE 054B JIANGKAI III",
                nowActive
                    ? "PLAN Luohe (FFG-545) ACTIVATED — authorized to launch YJ-83J anti-ship attacks if it detects your task force."
                    : "PLAN Luohe (FFG-545) set back to PASSIVE (ASuW Weapons Hold).",
                nowActive ? World.Missions.FlashSeverity.Warning : World.Missions.FlashSeverity.Info);
            return nowActive;
        };
        DebugTools.Hooks.Get054bOffensive = () =>
            Weapons.Doctrine.WarfareCommanderState.ForSide(1).AsuwWeaponsPolicy != Weapons.Doctrine.RoeState.WeaponsHold;
        DebugTools.Hooks.OpenInstructorDrawer = () =>
        {
            if (InstructorDrawer == null) return;
            InstructorDrawer.Camera = CameraRig?.Camera;
            InstructorDrawer.Visible = !InstructorDrawer.Visible;
            if (InstructorDrawer.Visible) InstructorDrawer.RefreshInjects();
        };
        DebugTools.Hooks.OpenScenarioEditor = () =>
        {
            ScenarioBrowser.Visible = false;
            OpordBriefing.Visible = false;
            AarDebrief.Visible = false;
            ScenarioEditor.Camera = CameraRig?.Camera;
            ScenarioEditor.Visible = !ScenarioEditor.Visible;
        };
        DebugTools.Hooks.OpenTuningScreen = () =>
            GetTree()?.Root?.GetNodeOrNull<Dev.Tuning.TuningScreen>("Tuning")?.SetOpen(true);
        AddChild(DebugTools);

        ContactCard = new ContactCard
        {
            Name = "ContactCard",
            GetOwnShip = () => SelectedOwnShip,
            GetOwnUnit = () => (Node3D)SelectedOwnShip ?? (Node3D)SelectedOwnAircraft ?? (Node3D)SelectedOwnHelo ?? (Node3D)SelectedOwnNmesis ?? SelectedOwnJltv,
        };
        ContactCard.Closed += () => SelectedTrack = null;
        ContactCard.FocusRequested += FocusTrack;
        ContactCard.FireMissionRequested += OpenFireMissionForTrack;
        AddChild(ContactCard);

        BuildingCard = new BuildingCard
        {
            Name = "TacticalBuildingCard",
            EditorMode = false,
        };
        BuildingCard.InspectAircraftRequested += ac =>
        {
            if (ac != null && IsInstanceValid(ac))
                SelectOwnAircraft(ac);
        };
        AddChild(BuildingCard);

        OwnShipConsole = new OwnShipConsole
        {
            Name = "OwnShipConsole",
            FindNsmLauncher = FindNsmLauncher,
            GetSelectedTrack = () => SelectedTrack,
        };
        OwnShipConsole.Closed += () => { SelectedOwnShip = null; SelectedOwnShips.Clear(); SelectedOwnAircraft = null; SelectedOwnHelo = null; SelectedOwnNmesis = null; SelectedOwnJltv = null; SelectedOwnVehicles.Clear(); PatrolBoxMode = false; };
        OwnShipConsole.FireMissionRequested += sh => Planner.Open(sh, SelectedTrack);
        OwnShipConsole.AaEngageShipRequested += OnShipAaEngage;
        OwnShipConsole.DesignateAawDefenderRequested += OnDesignateAawDefender;
        OwnShipConsole.AircraftFireMissionRequested += ac => Planner.OpenAircraft(ac, SelectedTrack);
        OwnShipConsole.AaEngageAircraftRequested += OnAircraftAaEngage;
        OwnShipConsole.HeloFireMissionRequested += h => Planner.OpenHelicopter(h, SelectedTrack);
        OwnShipConsole.NmesisFireMissionRequested += nm => Planner.OpenNmesis(nm, SelectedTrack);
        OwnShipConsole.PatrolBoxRequested += TogglePatrolBoxMode;
        OwnShipConsole.SonobuoyPlacementRequested += (pat, typ, deep) =>
            StartSonobuoyPlacement((Node3D)OwnShipConsole.OwnAircraft ?? OwnShipConsole.OwnHelo, pat, typ, deep);
        OwnShipConsole.AircraftControlRequested += sh => AircraftControl.OpenForShip(sh);
        OwnShipConsole.HeloControlRequested += h => { if (h?.HostShip != null) AircraftControl.OpenForShip(h.HostShip, h); };
        OwnShipConsole.HeloMk54Requested += OnHeloMk54Requested;
        OwnShipConsole.FireTorpedoRequested += sub => { if (SelectedTrack != null) sub.Torpedoes?.FireAt(SelectedTrack); };
        OwnShipConsole.FireSm6Requested += sh => { if (SelectedTrack != null) sh.GetNodeOrNull<Weapons.Sm6.Sm6VlsLauncher>("Sm6Vls")?.FireAtAirTrack(SelectedTrack); };
        OwnShipConsole.DoctrineRequested += sh => DoctrineWindow.OpenForShip(sh);
        OwnShipConsole.ConvoyLeaderRequested += OpenConvoyLeader;
        OwnShipConsole.ReadinessDetailsRequested += (sh, tab) => ShipReadiness?.OpenForShip(sh, tab);
        AddChild(OwnShipConsole);

        ShipReadiness = new Readiness.ShipReadinessWindow { Name = "ShipReadinessWindow" };
        AddChild(ShipReadiness);

        FleetReadiness = new Readiness.FleetReadinessWindow { Name = "FleetReadinessWindow" };
        FleetReadiness.OpenShipReadinessRequested += (sh, tab) => ShipReadiness?.OpenForShip(sh, tab);
        FleetReadiness.OpenCasrepManagerRequested += sh => CasrepManager?.Open(sh);
        FleetReadiness.LocateShipRequested += sh => { if (sh != null && IsInstanceValid(sh)) SelectOwnShip(sh); };
        AddChild(FleetReadiness);

        CasrepManager = new Readiness.CasrepManagementWindow { Name = "CasrepManagementWindow" };
        CasrepManager.OpenShipReadinessRequested += (sh, tab) => ShipReadiness?.OpenForShip(sh, tab);
        CasrepManager.LocateShipRequested += sh => { if (sh != null && IsInstanceValid(sh)) SelectOwnShip(sh); };
        AddChild(CasrepManager);

        CasrepNotices = new Readiness.CasrepNotificationFeed { Name = "CasrepNotificationFeed" };
        CasrepNotices.NoticeClicked += (sh, cas) => CasrepManager?.Open(sh, cas);
        AddChild(CasrepNotices);

        DoctrineWindow = new DoctrineWindow { Name = "DoctrineWindow" };
        DoctrineWindow.DoctrineUpdated += () => OwnShipConsole.RefreshNow();
        AddChild(DoctrineWindow);

        ConvoyLeader = new ConvoyLeaderWindow { Name = "ConvoyLeaderWindow" };
        AddChild(ConvoyLeader);

        AircraftControl = new AircraftControlWindow
        {
            Name = "AircraftControlWindow",
            GetSelectedTrack = () => SelectedTrack,
        };
        AircraftControl.SelectHeloRequested += SelectOwnHelo;
        AircraftControl.SonobuoyPlacementRequested += (pat, typ, deep) =>
            StartSonobuoyPlacement(AircraftControl.ActiveHelo, pat, typ, deep);
        AddChild(AircraftControl);

        MassOrders = new MassOrdersPanel { Name = "MassOrdersPanel" };
        MassOrders.Closed += () => { SelectedOwnShips.Clear(); SelectedOwnShip = null; };
        MassOrders.ScreenCommanderRequested += OpenScreenCommander;
        AddChild(MassOrders);

        ScreenCommander = new ScreenCommanderWindow { Name = "ScreenCommanderWindow" };
        ScreenCommander.OrdersExecuted += () => MassOrders.SetShips(SelectedOwnShips);
        AddChild(ScreenCommander);

        Planner = new FireMissionPlanner
        {
            Name = "FireMissionPlanner",
            FindNsmLauncher = FindNsmLauncher,
        };
        AddChild(Planner);

        FireMissionQueue = new FireMissionQueueCard { Name = "FireMissionQueueCard" };
        AddChild(FireMissionQueue);
        Planner.OrderStaged += pkg => FireMissionQueue.SelectMission(pkg.MissionNumber);

        // Pre-H-Hour Planning Banner (top-center, shown when launched paused at T-00:00)
        PreHHourBanner = new PanelContainer
        {
            Name = "PreHHourBanner",
            Visible = false,
            MouseFilter = Control.MouseFilterEnum.Stop,
            ProcessMode = ProcessModeEnum.Always,
        };
        PreHHourBanner.SetAnchorsPreset(Control.LayoutPreset.CenterTop);
        PreHHourBanner.GrowHorizontal = Control.GrowDirection.Both;
        PreHHourBanner.OffsetTop = 10f;
        PreHHourBanner.AddThemeStyleboxOverride("panel", S.PanelBox(S.Unknown, S.PanelBgDeep, 5, 8));
        var preRow = new HBoxContainer();
        preRow.AddThemeConstantOverride("separation", 12);
        _preHHourTitleLbl = S.MakeLabel("PRE-H-HOUR PLANNING · T-00:00 (PAUSED)", 12, S.Unknown);
        var btnCommence = S.MakeButton("COMMENCE OPS ▶", S.HealthGood, primary: true);
        btnCommence.CustomMinimumSize = new Vector2(142, 28);
        btnCommence.Pressed += CommenceOpsFromPreHHour;
        preRow.AddChild(_preHHourTitleLbl);
        preRow.AddChild(btnCommence);
        PreHHourBanner.AddChild(preRow);
        AddChild(PreHHourBanner);

        // Phase 3 Scenario Browser, OPORD Briefing Room & Post-Mission AAR Debrief
        ScenarioBrowser = new Scenarios.ScenarioBrowser { Name = "ScenarioBrowser", Visible = false };
        ScenarioBrowser.BriefingRequested += (path, def, mode) =>
        {
            ScenarioBrowser.Visible = false;
            OpordBriefing.SetScenario(path, def, mode);
            OpordBriefing.SelectTab(0);
            OpordBriefing.Visible = true;
        };
        AddChild(ScenarioBrowser);

        OpordBriefing = new Scenarios.OpordBriefingScreen { Name = "OpordBriefingScreen", Visible = false };
        OpordBriefing.BackRequested += () =>
        {
            OpordBriefing.Visible = false;
            ScenarioBrowser.Visible = true;
        };
        OpordBriefing.LaunchRequested += (path, def, mode, preHHourPause) =>
        {
            OpordBriefing.Visible = false;
            ScenarioBrowser.Visible = false;
            AarDebrief.Visible = false;
            ScenarioLaunchRequested?.Invoke(path, def, mode, preHHourPause);
            if (preHHourPause)
                EnterPreHHourPlanning(def?.Meta?.Title ?? def?.Meta?.Id ?? "OPERATION");
        };
        AddChild(OpordBriefing);

        AarDebrief = new Scenarios.AarDebriefScreen
        {
            Name = "AarDebriefScreen",
            Visible = false,
            TargetAarReplayBar = AarReplayBar,
        };
        AarDebrief.ReturnToBrowserRequested += () =>
        {
            AarDebrief.Visible = false;
            ScenarioBrowser.Visible = true;
            ScenarioBrowser.RefreshCatalog();
        };
        AddChild(AarDebrief);

        ScenarioEditor = new Scenarios.ScenarioEditor
        {
            Name = "ScenarioEditor",
            Visible = false,
            Camera = CameraRig?.Camera,
        };
        ScenarioEditor.PlayScenarioRequested += (savedPath, def) =>
        {
            ScenarioEditor.Visible = false;
            OpordBriefing.SetScenario(savedPath, def, def.Ruleset?.CampaignMode ?? World.Campaign.CampaignMode.CompressedOperational);
            OpordBriefing.SelectTab(0);
            OpordBriefing.Visible = true;
        };
        AddChild(ScenarioEditor);

        FlashTrafficBanner = new Missions.FlashTrafficBanner { Name = "FlashTrafficBanner" };
        AddChild(FlashTrafficBanner);
        Aircraft.Aircraft.SamAvoidanceDeviation += OnAircraftSamAvoidanceDeviation;

        InstructorDrawer = new Missions.InstructorInjectDrawer
        {
            Name = "InstructorInjectDrawer",
            Visible = false,
            FlashBanner = FlashTrafficBanner,
            Camera = CameraRig?.Camera,
        };
        AddChild(InstructorDrawer);

        // Apply the Maritime Command System base theme to all HUD child controls
        Theme baseTheme = S.GetBaseTheme();
        foreach (Node child in GetChildren())
        {
            if (child is Control ctrl && ctrl.Theme == null)
                ctrl.Theme = baseTheme;
        }
    }

    public void EnterPreHHourPlanning(string title)
    {
        if (_preHHourTitleLbl != null)
            _preHHourTitleLbl.Text = $"PRE-H-HOUR PLANNING · T-00:00 (PAUSED) — {title}";
        if (PreHHourBanner != null)
            PreHHourBanner.Visible = true;
        if (GetTree() != null)
            GetTree().Paused = true;
    }

    public void CommenceOpsFromPreHHour()
    {
        if (PreHHourBanner != null)
            PreHHourBanner.Visible = false;
        if (GetTree() != null)
            GetTree().Paused = false;
    }

    public void ShowDebrief(
        World.Scenarios.ScenarioDefinition def,
        World.Scenarios.ObjectiveEvaluator eval,
        World.Scenarios.DoctrineGradeReport report,
        double elapsedSec = 0)
    {
        ScenarioBrowser.Visible = false;
        OpordBriefing.Visible = false;
        AarDebrief.TargetAarReplayBar = AarReplayBar;
        AarDebrief.SetDebrief(def, eval, report, elapsedSec);
        AarDebrief.Visible = true;
    }

    private void OpenCurrentDebrief()
    {
        if (AarDebrief.Visible)
        {
            AarDebrief.Visible = false;
            return;
        }
        var rt = World.Scenarios.ScenarioRuntime.Current;
        if (rt != null)
        {
            var rep = rt.Grader?.EvaluateLive() ?? new World.Scenarios.DoctrineGradeReport();
            ShowDebrief(rt.Definition, rt.Objectives, rep, rt.Objectives?.ElapsedSec ?? 0);
        }
        else
        {
            var rep = World.Scenarios.DoctrineGrader.Evaluate(new World.Scenarios.DoctrineMetrics
            {
                MissionResult = World.Scenarios.MissionResult.Pending,
                ObjectivesTotal = 1,
                BlueUnitsInitial = Math.Max(1, Ship.All.Count(s => IsInstanceValid(s) && s.Side == 0)),
            });
            ShowDebrief(null, null, rep, 0);
        }
    }

    public override void _Process(double delta)
    {
        bool paused = GetTree()?.Paused == true;
        if (!paused)
            _simElapsedSec += delta;

        _chromeRefreshAccum += (float)delta;
        if (_chromeRefreshAccum >= 0.25f)
        {
            _chromeRefreshAccum = 0f;
            RefreshTopNavAndFooter(paused);
        }

        if (paused) return;
        Weapons.Strike.TotScheduler.Shared.Tick((float)delta, GetTree()?.CurrentScene);
    }

    private void BuildTopNavAndFooter()
    {
        // ---- Persistent Top Navigation Bar (38px)
        var topBar = new PanelContainer
        {
            Name = "TopNavBar",
            MouseFilter = Control.MouseFilterEnum.Stop,
        };
        topBar.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopWide);
        topBar.OffsetTop = 0;
        topBar.OffsetBottom = 38;
        topBar.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(S.DeepOcean.R, S.DeepOcean.G, S.DeepOcean.B, 0.94f),
            BorderColor = S.PanelBorder,
            BorderWidthBottom = 1,
            ContentMarginLeft = 14, ContentMarginRight = 14, ContentMarginTop = 4, ContentMarginBottom = 4,
        });
        AddChild(topBar);

        var topRow = new HBoxContainer();
        topRow.AddThemeConstantOverride("separation", 6);
        topBar.AddChild(topRow);

        // Brand emblem + CWC wordmark
        var embWrap = new CenterContainer { CustomMinimumSize = new Vector2(22, 26) };
        embWrap.AddChild(new CwcBrandAssets.EmblemControl(20f));
        topRow.AddChild(embWrap);
        var brandLbl = S.MakeHeading(S.GameShortTitle, 16, S.TextPrimary, bold: true);
        brandLbl.VerticalAlignment = VerticalAlignment.Center;
        topRow.AddChild(brandLbl);

        topRow.AddChild(MakeNavDivider());

        // Primary tactical navigation tabs
        _navNtdsBtn = MakeTopNavButton("NTDS", () => DisplayPanel.Visible = !DisplayPanel.Visible);
        _navNtdsBtn.Name = "NtdsFilterToggleBtn";
        topRow.AddChild(_navNtdsBtn);

        _navMocBtn = MakeTopNavButton("MOC", () => MocDashboard.Visible = !MocDashboard.Visible);
        _navMocBtn.Name = "MocToggleBtn";
        topRow.AddChild(_navMocBtn);

        _navAarBtn = MakeTopNavButton("AAR", () =>
        {
            AarReplayBar.Visible = !AarReplayBar.Visible;
            if (AarReplayBar.Visible && AarReplayBar.Replay == null)
                AarReplayBar.LoadFromLiveRecorder();
        });
        _navAarBtn.Name = "AarToggleBtn";
        topRow.AddChild(_navAarBtn);

        _navAtoBtn = MakeTopNavButton("ATO", () =>
        {
            AtoBoard.Visible = !AtoBoard.Visible;
            if (AtoBoard.Visible) AtoBoard.RefreshNow();
        });
        _navAtoBtn.Name = "AtoToggleBtn";
        topRow.AddChild(_navAtoBtn);

        _navCwcBtn = MakeTopNavButton("CWC", () => WarfareCommander?.ToggleMenu());
        _navCwcBtn.Name = "CwcToggleBtn";
        _navCwcBtn.TooltipText = "Warfare Commander Menu (CWC / AMDC / SCC / IWC / STWC) [F5]";
        topRow.AddChild(_navCwcBtn);

        _navScenBtn = MakeTopNavButton("SCENARIOS", () =>
        {
            OpordBriefing.Visible = false;
            AarDebrief.Visible = false;
            ScenarioBrowser.Visible = !ScenarioBrowser.Visible;
            if (ScenarioBrowser.Visible) ScenarioBrowser.RefreshCatalog();
        });
        _navScenBtn.Name = "ScenarioBrowserBtn";
        topRow.AddChild(_navScenBtn);

        _navDebriefBtn = MakeTopNavButton("DEBRIEF", OpenCurrentDebrief);
        _navDebriefBtn.Name = "DebriefToggleBtn";
        topRow.AddChild(_navDebriefBtn);

        // Developer-only yellow DEBUG button to the right of DEBRIEF (auto-stripped in shipping builds)
        if (OS.IsDebugBuild())
        {
            topRow.AddChild(MakeNavDivider());
            _navDebugBtn = MakeTopNavButton("DEBUG", () =>
            {
                if (DebugTools == null) return;
                DebugTools.Visible = !DebugTools.Visible;
                if (DebugTools.Visible) DebugTools.RefreshState();
            }, isDebugAmber: true);
            _navDebugBtn.Name = "DebugToolsToggleBtn";
            _navDebugBtn.TooltipText = "Developer Debug & Sandbox Tools (stripped in release builds)";
            topRow.AddChild(_navDebugBtn);
        }

        // Right-side simulation clock, status badge, pause toggle & Menu
        topRow.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });

        var clockCol = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        clockCol.AddThemeConstantOverride("separation", -2);
        var simCap = S.MakeSectionHeader("SIMULATION", S.TextDim);
        simCap.AddThemeFontSizeOverride("font_size", 8);
        simCap.HorizontalAlignment = HorizontalAlignment.Right;
        _simClockLbl = S.MakeMonoLabel("00:00:00", 12, S.TextPrimary, medium: true);
        _simClockLbl.HorizontalAlignment = HorizontalAlignment.Right;
        clockCol.AddChild(simCap);
        clockCol.AddChild(_simClockLbl);
        topRow.AddChild(clockCol);

        _simStateBadge = new PanelContainer { CustomMinimumSize = new Vector2(74, 24) };
        _simStateBadge.AddThemeStyleboxOverride("panel", S.ButtonBox(S.StatusReady, filled: true));
        _simStateLbl = S.MakeMonoLabel("RUNNING", 10, S.StatusReady, medium: true);
        _simStateLbl.HorizontalAlignment = HorizontalAlignment.Center;
        _simStateLbl.VerticalAlignment = VerticalAlignment.Center;
        _simStateBadge.AddChild(_simStateLbl);
        topRow.AddChild(_simStateBadge);

        _navPauseBtn = S.MakeNeutralButton("||");
        _navPauseBtn.CustomMinimumSize = new Vector2(30, 26);
        _navPauseBtn.TooltipText = "Toggle Simulation Pause";
        _navPauseBtn.Pressed += () =>
        {
            var tree = GetTree();
            if (tree != null) tree.Paused = !tree.Paused;
            RefreshTopNavAndFooter(tree?.Paused == true);
        };
        topRow.AddChild(_navPauseBtn);

        var menuBtn = S.MakeNeutralButton("MENU");
        menuBtn.Name = "MainMenuReturnBtn";
        menuBtn.CustomMinimumSize = new Vector2(60, 26);
        menuBtn.TooltipText = "Pause Menu [Esc]";
        menuBtn.Pressed += () => MainMenuRequested?.Invoke();
        topRow.AddChild(menuBtn);

        // ---- Thin Bottom Tactical Status Strip (26px)
        var footerBar = new PanelContainer
        {
            Name = "TacticalFooterBar",
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        footerBar.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.BottomWide);
        footerBar.OffsetTop = -26;
        footerBar.OffsetBottom = 0;
        footerBar.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(S.DeepOcean.R, S.DeepOcean.G, S.DeepOcean.B, 0.90f),
            BorderColor = S.PanelBorder,
            BorderWidthTop = 1,
            ContentMarginLeft = 14, ContentMarginRight = 14, ContentMarginTop = 3, ContentMarginBottom = 3,
        });
        AddChild(footerBar);

        var footRow = new HBoxContainer();
        footRow.AddThemeConstantOverride("separation", 16);
        footRow.AddChild(S.MakeStatusIndicator("BLUE FORCE", S.CommandCyan, 10, mono: true));
        _footerUnitsLbl = S.MakeMonoLabel("0 units", 10, S.TextPrimary);
        footRow.AddChild(_footerUnitsLbl);
        _footerHostilesLbl = S.MakeMonoLabel("0 active hostile tracks", 10, S.TextMuted);
        footRow.AddChild(_footerHostilesLbl);
        footRow.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
        _footerModeLbl = S.MakeMonoLabel("TACTICAL VIEW", 10, S.TextDim);
        footRow.AddChild(_footerModeLbl);
        footerBar.AddChild(footRow);
    }

    private static ColorRect MakeNavDivider() => new()
    {
        Color = S.Divider,
        CustomMinimumSize = new Vector2(1, 18),
        SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
        MouseFilter = Control.MouseFilterEnum.Ignore,
    };

    private static Button MakeTopNavButton(string text, Action onPressed, bool isDebugAmber = false)
    {
        var btn = new Button
        {
            Text = text,
            FocusMode = Control.FocusModeEnum.None,
            CustomMinimumSize = new Vector2(54, 28),
        };
        if (S.FontHeading != null) btn.AddThemeFontOverride("font", S.FontHeading);
        btn.AddThemeFontSizeOverride("font_size", 12);
        ApplyNavTabStyle(btn, active: false, isDebugAmber);
        btn.Pressed += () => { UiSfx.PlayClick(btn); onPressed?.Invoke(); };
        return btn;
    }

    private static void ApplyNavTabStyle(Button btn, bool active, bool isDebugAmber = false)
    {
        if (btn == null) return;
        Color accent = isDebugAmber ? S.CautionAmber : S.CommandCyan;
        btn.AddThemeColorOverride("font_color", active ? S.TextPrimary : (isDebugAmber ? S.CautionAmber : S.TextMuted));
        btn.AddThemeColorOverride("font_hover_color", isDebugAmber ? S.CautionAmber : Colors.White);

        var normal = new StyleBoxFlat
        {
            BgColor = active
                ? new Color(accent.R * 0.16f + 0.04f, accent.G * 0.16f + 0.07f, accent.B * 0.16f + 0.10f, 0.90f)
                : Colors.Transparent,
            BorderColor = active ? accent : Colors.Transparent,
            BorderWidthBottom = active ? 2 : 0,
            ContentMarginLeft = 10, ContentMarginRight = 10, ContentMarginTop = 4, ContentMarginBottom = 4,
        };
        var hover = new StyleBoxFlat
        {
            BgColor = new Color(S.PanelSurface.R, S.PanelSurface.G, S.PanelSurface.B, 0.72f),
            BorderColor = new Color(accent.R, accent.G, accent.B, 0.55f),
            BorderWidthBottom = 2,
            ContentMarginLeft = 10, ContentMarginRight = 10, ContentMarginTop = 4, ContentMarginBottom = 4,
        };
        btn.AddThemeStyleboxOverride("normal", normal);
        btn.AddThemeStyleboxOverride("hover", hover);
        btn.AddThemeStyleboxOverride("pressed", hover);
    }

    private void RefreshTopNavAndFooter(bool paused)
    {
        if (_simClockLbl != null)
        {
            var ts = TimeSpan.FromSeconds(_simElapsedSec);
            _simClockLbl.Text = $"{(int)ts.TotalHours:00}:{ts.Minutes:00}:{ts.Seconds:00}";
        }
        if (_simStateLbl != null && _simStateBadge != null)
        {
            _simStateLbl.Text = paused ? "PAUSED" : "RUNNING";
            Color sc = paused ? S.CautionAmber : S.StatusReady;
            _simStateLbl.AddThemeColorOverride("font_color", sc);
            _simStateBadge.AddThemeStyleboxOverride("panel", S.ButtonBox(sc, filled: true));
        }
        if (_navPauseBtn != null)
            _navPauseBtn.Text = paused ? "▶" : "||";

        ApplyNavTabStyle(_navNtdsBtn, DisplayPanel?.Visible == true);
        ApplyNavTabStyle(_navMocBtn, MocDashboard?.Visible == true);
        ApplyNavTabStyle(_navAarBtn, AarReplayBar?.Visible == true);
        ApplyNavTabStyle(_navAtoBtn, AtoBoard?.Visible == true);
        ApplyNavTabStyle(_navCwcBtn, WarfareCommander?.IsMenuOpen == true);
        ApplyNavTabStyle(_navScenBtn, ScenarioBrowser?.Visible == true);
        ApplyNavTabStyle(_navDebriefBtn, AarDebrief?.Visible == true);
        if (_navDebugBtn != null)
            ApplyNavTabStyle(_navDebugBtn, DebugTools?.Visible == true, isDebugAmber: true);

        if (_footerUnitsLbl != null && _footerHostilesLbl != null)
        {
            int playerSide = VisionRules.Load().PlayerSide;
            int blueUnits = Weapons.Doctrine.WarfareCommanderState.ForSide(playerSide).GetFriendlyShips().Count;
            int hostiles = 0;
            foreach (var tr in TrackFiles.Of(playerSide))
            {
                if (tr != null && tr.Live && tr.Disposition == TrackDisposition.Hostile)
                    hostiles++;
            }
            _footerUnitsLbl.Text = $"{blueUnits} unit{(blueUnits == 1 ? "" : "s")}";
            _footerHostilesLbl.Text = $"{hostiles} active hostile track{(hostiles == 1 ? "" : "s")}";
            _footerHostilesLbl.AddThemeColorOverride("font_color", hostiles > 0 ? S.AlertRed : S.TextMuted);
        }
    }

    public void SelectOwnShip(Ship ship)
    {
        if (ship != null && (!IsInstanceValid(ship) || ship.Sunk)) ship = null;
        SelectedOwnShip = ship;
        SelectedOwnShips.Clear();
        if (ship != null)
        {
            SelectedOwnShips.Add(ship);
            SelectedOwnAircraft = null;
            SelectedOwnHelo = null;
            SelectedOwnNmesis = null;
            SelectedOwnJltv = null;
            SelectedOwnVehicles.Clear();
        }
        PatrolBoxMode = false;
        MassOrders.Visible = false;
        ScreenCommander.Visible = false;
        if (CameraRig != null)
            CameraRig.UnderwaterFocusSub = SelectedOwnShip as Submarine;
        OwnShipConsole.SetShip(ship);
        if (Planner.Visible && ship != null)
            Planner.Open(ship, Planner.TargetTrack ?? SelectedTrack);
    }

    public void SelectOwnShips(IReadOnlyList<Ship> ships)
    {
        var valid = ships?.Where(s => s != null && IsInstanceValid(s) && !s.Sunk).Distinct().ToList() ?? new List<Ship>();
        if (valid.Count == 0)
        {
            SelectOwnShip(null);
            return;
        }
        if (valid.Count == 1)
        {
            SelectOwnShip(valid[0]);
            return;
        }
        SelectedOwnAircraft = null;
        SelectedOwnShip = valid[0];
        SelectedOwnShips.Clear();
        SelectedOwnShips.AddRange(valid);
        PatrolBoxMode = false;
        OwnShipConsole.SetShip(null);
        MassOrders.SetShips(SelectedOwnShips);
        UiSfx.PlayClick(this);
    }

    private void ToggleShipInSelection(Ship ship)
    {
        if (ship == null || !IsInstanceValid(ship) || ship.Sunk) return;
        var list = new List<Ship>(SelectedOwnShips);
        if (list.Contains(ship)) list.Remove(ship);
        else list.Add(ship);
        SelectOwnShips(list);
    }

    private void OpenScreenCommander()
    {
        if (SelectedOwnShips.Count < 2) return;
        ScreenCommander.Open(SelectedOwnShips, MassOrders.ActiveFormation);
    }

    public void SelectOwnAircraft(Aircraft.Aircraft ac)
    {
        if (ac != null && !IsInstanceValid(ac)) ac = null;
        SelectedOwnAircraft = ac;
        if (ac != null)
        {
            SelectedOwnShip = null;
            SelectedOwnShips.Clear();
            MassOrders.Visible = false;
            ScreenCommander.Visible = false;
        }
        if (ac != null) SelectedOwnHelo = null;
        PatrolBoxMode = false;
        OwnShipConsole.SetAircraft(ac);
        if (Planner.Visible && ac != null)
            Planner.OpenAircraft(ac, Planner.TargetTrack ?? SelectedTrack);
    }

    public void SelectOwnHelo(Aircraft.Helicopter helo)
    {
        if (helo != null && (!IsInstanceValid(helo) || helo.Crashed)) helo = null;
        SelectedOwnHelo = helo;
        if (helo != null)
        {
            SelectedOwnShip = null;
            SelectedOwnShips.Clear();
            SelectedOwnAircraft = null;
            SelectedOwnNmesis = null;
            MassOrders.Visible = false;
            ScreenCommander.Visible = false;
        }
        PatrolBoxMode = false;
        OwnShipConsole.SetHelicopter(helo);
    }

    public void SelectOwnNmesis(Vehicles.NmesisVehicle nm)
    {
        if (nm != null && !IsInstanceValid(nm)) nm = null;
        SelectedOwnNmesis = nm;
        SelectedOwnVehicles.Clear();
        if (nm != null)
        {
            SelectedOwnVehicles.Add(nm);
            SelectedOwnShip = null;
            SelectedOwnShips.Clear();
            SelectedOwnAircraft = null;
            SelectedOwnHelo = null;
            SelectedOwnJltv = null;
            MassOrders.Visible = false;
            ScreenCommander.Visible = false;
        }
        PatrolBoxMode = false;
        OwnShipConsole.SetNmesis(nm);
        if (Planner.Visible && nm != null)
            Planner.OpenNmesis(nm, Planner.TargetTrack ?? SelectedTrack);
    }

    public void SelectOwnJltv(Vehicles.JltvVehicle jltv)
    {
        if (jltv != null && !IsInstanceValid(jltv)) jltv = null;
        SelectedOwnJltv = jltv;
        SelectedOwnVehicles.Clear();
        if (jltv != null)
        {
            SelectedOwnVehicles.Add(jltv);
            SelectedOwnShip = null;
            SelectedOwnShips.Clear();
            SelectedOwnAircraft = null;
            SelectedOwnHelo = null;
            SelectedOwnNmesis = null;
            MassOrders.Visible = false;
            ScreenCommander.Visible = false;
        }
        PatrolBoxMode = false;
        OwnShipConsole.SetJltv(jltv);
    }

    public void SelectOwnVehicles(IReadOnlyList<Vehicles.GroundVehicleBase> vehicles)
    {
        var valid = vehicles?.Where(v => v != null && IsInstanceValid(v) && !v.Destroyed).Distinct().ToList() ?? new List<Vehicles.GroundVehicleBase>();
        if (valid.Count == 0) { SelectOwnNmesis(null); return; }
        if (valid.Count == 1)
        {
            if (valid[0] is Vehicles.JltvVehicle j) SelectOwnJltv(j);
            else if (valid[0] is Vehicles.NmesisVehicle n) SelectOwnNmesis(n);
            else
            {
                SelectedOwnShip = null;
                SelectedOwnShips.Clear();
                SelectedOwnAircraft = null;
                SelectedOwnHelo = null;
                SelectedOwnNmesis = null;
                SelectedOwnJltv = null;
                MassOrders.Visible = false;
                ScreenCommander.Visible = false;
                PatrolBoxMode = false;
                SelectedOwnVehicles.Clear();
                SelectedOwnVehicles.Add(valid[0]);
            }
            return;
        }
        SelectedOwnShip = null;
        SelectedOwnShips.Clear();
        SelectedOwnAircraft = null;
        SelectedOwnHelo = null;
        MassOrders.Visible = false;
        ScreenCommander.Visible = false;
        SelectedOwnVehicles.Clear();
        SelectedOwnVehicles.AddRange(valid);
        // Show the lead vehicle's card (preferring JLTV-CMD if in group, else first NMESIS)
        var leadJltv = valid.OfType<Vehicles.JltvVehicle>().FirstOrDefault();
        var leadNm = valid.OfType<Vehicles.NmesisVehicle>().FirstOrDefault();
        SelectedOwnJltv = leadJltv;
        SelectedOwnNmesis = leadJltv == null ? leadNm : null;
        if (leadJltv != null) OwnShipConsole.SetJltv(leadJltv);
        else if (leadNm != null) OwnShipConsole.SetNmesis(leadNm);
        UiSfx.PlayClick(this);
    }

    private void ToggleVehicleInSelection(Vehicles.GroundVehicleBase v)
    {
        if (v == null || !IsInstanceValid(v) || v.Destroyed) return;
        var list = new List<Vehicles.GroundVehicleBase>(SelectedOwnVehicles);
        if (list.Contains(v)) list.Remove(v);
        else list.Add(v);
        SelectOwnVehicles(list);
    }

    public void TogglePatrolBoxMode()
    {
        if (SelectedOwnShip == null && SelectedOwnAircraft == null && SelectedOwnHelo == null) return;
        PatrolBoxMode = !PatrolBoxMode;
        if (PatrolBoxMode && Planner.Visible && Planner.WaypointMode)
            Planner.ExitWaypointMode();
    }

    private void OnMoveOrder(Vector3 seaPt, bool append)
    {
        // Multi-vehicle convoy move order: if clicked on/near a road, EVERY vehicle stays strictly ON THE CURVED ROAD in convoy order!
        if (SelectedOwnVehicles.Count >= 2)
        {
            var convoyOrdered = ConvoyLeader.GetOrderedVehicles(SelectedOwnVehicles);
            if (Vehicles.GroundVehicleBase.IsNearRoad(seaPt, 4.5f, out Vector3 roadPt))
            {
                bool anyOk = false;
                for (int i = 0; i < convoyOrdered.Count; i++)
                {
                    var path = Vehicles.GroundVehicleBase.BuildConvoyRoadPath(convoyOrdered[i].GlobalPosition, roadPt, i * ConvoyLeader.SpacingMeters);
                    if (path != null && convoyOrdered[i].OrderFollowRoadPath(path)) anyOk = true;
                }
                if (anyOk) UiSfx.PlayMoveConfirm(this);
                return;
            }

            // Off-road click: form up in the chosen ConvoyLeader pattern facing the approach heading
            Vector3 avgPos = Vector3.Zero;
            foreach (var v in convoyOrdered) avgPos += v.GlobalPosition;
            if (convoyOrdered.Count > 0) avgPos /= convoyOrdered.Count;
            Vector3 approach = (seaPt - avgPos) with { Y = 0f };
            float hdg = approach.LengthSquared() > 1f ? Mathf.PosMod(Mathf.RadToDeg(Mathf.Atan2(approach.X, -approach.Z)), 360f) : convoyOrdered[0].HeadingDeg;
            OnGroundFormationOrdered(seaPt, hdg);
            return;
        }

        // Multi-ship formation move order: move the entire formation together to maintain stations
        if (SelectedOwnShips.Count >= 2)
        {
            var grp = MassOrders.EnsureFormation();
            if (grp != null)
            {
                if (append) { grp.AppendMoveWaypoint(seaPt); UiSfx.PlayWaypoint(this); }
                else { grp.OrderMoveTo(seaPt); UiSfx.PlayMoveConfirm(this); }
            }
            return;
        }

        bool ordered = false;
        if (SelectedOwnShip != null && IsInstanceValid(SelectedOwnShip) && !SelectedOwnShip.Sunk)
        {
            if (append) SelectedOwnShip.AppendMoveWaypoint(seaPt);
            else SelectedOwnShip.OrderMoveTo(seaPt);
            ordered = true;
        }
        else if (SelectedOwnAircraft != null && IsInstanceValid(SelectedOwnAircraft))
        {
            if (append) SelectedOwnAircraft.AppendMoveWaypoint(seaPt);
            else SelectedOwnAircraft.OrderMoveTo(seaPt);
            ordered = true;
        }
        else if (SelectedOwnHelo != null && IsInstanceValid(SelectedOwnHelo) && SelectedOwnHelo.State == Aircraft.HeloState.Airborne)
        {
            if (append) SelectedOwnHelo.AppendMoveWaypoint(seaPt);
            else SelectedOwnHelo.OrderMoveTo(seaPt);
            ordered = true;
        }
        else if (SelectedOwnNmesis != null && IsInstanceValid(SelectedOwnNmesis))
        {
            ordered = SelectedOwnNmesis.OrderDriveTo(seaPt);
        }
        else if (SelectedOwnJltv != null && IsInstanceValid(SelectedOwnJltv))
        {
            ordered = SelectedOwnJltv.OrderDriveTo(seaPt);
        }
        else if (SelectedOwnVehicles.Count == 1 && IsInstanceValid(SelectedOwnVehicles[0]))
        {
            ordered = SelectedOwnVehicles[0].OrderDriveTo(seaPt);
        }
        if (!ordered) return;
        if (append) UiSfx.PlayWaypoint(this);
        else UiSfx.PlayMoveConfirm(this);
    }

    private void OpenConvoyLeader()
    {
        var list = SelectedOwnVehicles.Count >= 2
            ? SelectedOwnVehicles
            : Vehicles.GroundVehicleBase.All
                .Where(v => v != null && IsInstanceValid(v) && !v.Destroyed && v.Side == 0)
                .ToList();
        if (list.Count == 0) return;
        ConvoyLeader.OpenForVehicles(list);
    }

    private void OnGroundFormationOrdered(Vector3 anchorWorld, float headingDeg)
    {
        if (SelectedOwnVehicles.Count == 0) return;
        var slots = ConvoyLeader.ComputeWorldFormationSlots(anchorWorld, headingDeg, SelectedOwnVehicles);
        bool anyOk = false;
        foreach (var (veh, slotPos) in slots)
        {
            if (veh.OrderDriveTo(slotPos, headingDeg)) anyOk = true;
        }
        if (anyOk) UiSfx.PlayMoveConfirm(this);
    }

    private void OnPatrolBoxDefined(Vector3 cornerA, Vector3 cornerB)
    {
        if (_scarBoxMode)
        {
            _scarBoxMode = false;
            int side = VisionRules.Load().PlayerSide;
            var cwc = Weapons.Doctrine.WarfareCommanderState.ForSide(side);
            cwc.SetScarZone(cornerA, cornerB);
            UiSfx.PlayMoveConfirm(this);
            WarfareCommander?.RefreshAll();
            return;
        }
        PatrolBoxMode = false;
        if (SelectedOwnShip != null && IsInstanceValid(SelectedOwnShip) && !SelectedOwnShip.Sunk)
        {
            SelectedOwnShip.OrderPatrolBox(cornerA, cornerB);
            UiSfx.PlayMoveConfirm(this);
        }
        else if (SelectedOwnAircraft != null && IsInstanceValid(SelectedOwnAircraft))
        {
            SelectedOwnAircraft.OrderPatrolBox(cornerA, cornerB);
            UiSfx.PlayMoveConfirm(this);
        }
        else if (SelectedOwnHelo != null && IsInstanceValid(SelectedOwnHelo) && SelectedOwnHelo.State == Aircraft.HeloState.Airborne)
        {
            SelectedOwnHelo.OrderPatrolBox(cornerA, cornerB);
            UiSfx.PlayMoveConfirm(this);
        }
    }

    private void StartSonobuoyPlacement(Node3D unit, SonobuoyPattern pattern, SonobuoyType type, bool deep)
    {
        PatrolBoxMode = false;
        _buoyPlacementActive = true;
        _buoyPlaceUnit = unit;
        _buoyPlacePattern = pattern;
        _buoyPlaceType = type;
        _buoyPlaceDeep = deep;
    }

    private void OnSonobuoyPatternDefined(List<Vector3> pts)
    {
        _buoyPlacementActive = false;
        Node3D targetUnit = _buoyPlaceUnit;
        _buoyPlaceUnit = null;
        if (pts == null || pts.Count == 0) return;

        if (targetUnit is Aircraft.Aircraft ac && IsInstanceValid(ac))
        {
            ac.OrderSonobuoyDrop(pts, _buoyPlaceType, _buoyPlaceDeep);
            UiSfx.PlayMoveConfirm(this);
        }
        else if (targetUnit is Aircraft.Helicopter helo && IsInstanceValid(helo) && helo.IsAirborne)
        {
            helo.OrderSonobuoyDrop(pts, _buoyPlaceType, _buoyPlaceDeep);
            UiSfx.PlayMoveConfirm(this);
        }
    }

    public void SelectTrack(RadarTrack track)
    {
        if (_mk54TargetMode && track != null && _mk54Helo != null && IsInstanceValid(_mk54Helo))
        {
            _mk54TargetMode = false;
            _mk54Helo.OrderMk54Attack(track);
            _mk54Helo = null;
            UiSfx.PlayMoveConfirm(this);
        }
        SelectedTrack = track;
        ContactCard.SetTrack(track);
    }

    private void FocusTrack(RadarTrack track)
    {
        if (CameraRig == null || track == null) return;
        Vector3 est = TrackFiles.EstimateNow(track);
        CameraRig.Focus = est with { Y = 0f };
    }

    private void OpenFireMissionForTrack(RadarTrack track)
    {
        if (SelectedOwnHelo != null && IsInstanceValid(SelectedOwnHelo))
        {
            Planner.OpenHelicopter(SelectedOwnHelo, track);
            return;
        }
        if (SelectedOwnAircraft != null && IsInstanceValid(SelectedOwnAircraft))
        {
            Planner.OpenAircraft(SelectedOwnAircraft, track);
            return;
        }
        if (SelectedOwnShip == null || !IsInstanceValid(SelectedOwnShip) || SelectedOwnShip.Sunk)
        {
            // Auto-select the first NSM-equipped friendly ship if none is selected yet
            int side = VisionRules.Load().PlayerSide;
            Ship best = Ship.All.FirstOrDefault(s => IsInstanceValid(s) && !s.Sunk && s.Side == side && FindNsmLauncher(s) != null)
                ?? Ship.All.FirstOrDefault(s => IsInstanceValid(s) && !s.Sunk && s.Side == side);
            if (best != null) SelectOwnShip(best);
        }
        Planner.Open(SelectedOwnShip, track);
    }

    private void OnHeloMk54Requested(Aircraft.Helicopter helo)
    {
        if (helo == null || !IsInstanceValid(helo) || !helo.IsAirborne || helo.Mk54Ready <= 0) return;
        if (SelectedTrack != null)
        {
            helo.OrderMk54Attack(SelectedTrack);
            UiSfx.PlayMoveConfirm(this);
        }
        else
        {
            PatrolBoxMode = false;
            _buoyPlacementActive = false;
            _mk54TargetMode = true;
            _mk54Helo = helo;
        }
    }

    private void OnOrbitRacetrackDefined(AtoMissionKind kind, Vector3 start, Vector3 end)
    {
        _orbitPlacementActive = false;
        var sched = AtoScheduler.Current;
        if (sched == null)
        {
            AtoBoard?.SetStatusMessage("No AtoScheduler in scene.", S.Hostile);
            return;
        }
        int side = VisionRules.Load().PlayerSide;
        float alt = kind switch
        {
            AtoMissionKind.AewCecOrbit => 3500f,
            AtoMissionKind.BarcapStation => 6000f,
            AtoMissionKind.TankerTrack => 4500f,
            _ => 1800f,
        };
        var mission = new AtoMission
        {
            Name = $"{kind.ToString().ToUpperInvariant()} #{sched.Missions.Count + 1}",
            Side = side,
            Kind = kind,
            OrbitAnchorA = start with { Y = alt },
            OrbitAnchorB = end with { Y = alt },
            OrbitAltitudeM = alt,
            FlightsOnStation = 1,
            KeepContinuous = true,
        };
        foreach (var ab in AirbaseController.All)
            if (ab != null && IsInstanceValid(ab) && ab.Side == side)
                mission.AssignedAirbases.Add(ab);
        sched.AddMission(mission);
        UiSfx.PlayMoveConfirm(this);
        AtoBoard?.SetStatusMessage($"Created {mission.Id} ({mission.Name}).", S.HealthGood);
        AtoBoard?.RefreshNow();
    }

    private void OnRightClick()
    {
        if (_orbitPlacementActive)
        {
            _orbitPlacementActive = false;
            AtoBoard?.SetStatusMessage("Orbit placement cancelled.", S.TextMuted);
            return;
        }
        if (_mk54TargetMode)
        {
            _mk54TargetMode = false;
            _mk54Helo = null;
        }
        else if (_buoyPlacementActive)
            _buoyPlacementActive = false;
        else if (PatrolBoxMode)
            PatrolBoxMode = false;
        else if (Planner.Visible && Planner.WaypointMode)
            Planner.ExitWaypointMode();
        else if (SelectedTrack != null)
            SelectTrack(null);
    }

    public override void _ExitTree()
    {
        Aircraft.Aircraft.SamAvoidanceDeviation -= OnAircraftSamAvoidanceDeviation;
    }

    private void OnAircraftSamAvoidanceDeviation(Aircraft.Aircraft ac, string ownerCmd, RadarTrack threatTrack, float dangerNm)
    {
        if (ac == null || !IsInstanceValid(ac) || ac.Side != VisionRules.Load().PlayerSide) return;
        string csB = Weapons.Doctrine.WarfareCommanderState.ForSide(ac.Side).Callsign('B');
        string headline = $"{ownerCmd} · SAM AVOIDANCE DEVIATION";
        string body = $"{ac.Callsign} deviating from patrol to stay clear of {threatTrack?.Name ?? "hostile warship"} SAM envelope ({dangerNm:0.0} NM). Toggle ALR Override in {csB} (CWC) to force press.";
        FlashTrafficBanner?.PushMessage(headline, body, World.Missions.FlashSeverity.Warning);
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!Visible || Dev.Tuning.TuningScreen.HasKeys) return;
        if (@event is InputEventKey ke && ke.Pressed && !ke.Echo)
        {
            if (ke.Keycode == Key.F5 && WarfareCommander != null)
            {
                WarfareCommander.ToggleMenu();
                GetViewport().SetInputAsHandled();
                return;
            }
            if (ke.Keycode == Key.P && (SelectedOwnShip != null || SelectedOwnAircraft != null))
            {
                TogglePatrolBoxMode();
                GetViewport().SetInputAsHandled();
                return;
            }
            if (ke.Keycode == Key.Escape)
            {
                if (WarfareCommander != null && WarfareCommander.IsMenuOpen) WarfareCommander.CloseMenu();
                else if (BuildingCard != null && BuildingCard.Visible) BuildingCard.HideCard();
                else if (DoctrineWindow.Visible) DoctrineWindow.Visible = false;
                else if (ConvoyLeader.Visible) ConvoyLeader.Visible = false;
                else if (AircraftControl.Visible) AircraftControl.Close();
                else if (ScreenCommander.Visible) ScreenCommander.Close();
                else if (_mk54TargetMode) { _mk54TargetMode = false; _mk54Helo = null; }
                else if (_buoyPlacementActive) _buoyPlacementActive = false;
                else if (PatrolBoxMode) PatrolBoxMode = false;
                else if (Planner.Visible && Planner.WaypointMode) Planner.ExitWaypointMode();
                else if (Planner.Visible) Planner.Close();
                else if (SelectedTrack != null) SelectTrack(null);
                else if (SelectedOwnAircraft != null) SelectOwnAircraft(null);
                else if (SelectedOwnVehicles.Count > 1) { SelectedOwnVehicles.Clear(); SelectOwnNmesis(null); SelectOwnJltv(null); }
                else if (SelectedOwnNmesis != null) SelectOwnNmesis(null);
                else if (SelectedOwnJltv != null) SelectOwnJltv(null);
                else if (SelectedOwnShips.Count > 1) SelectOwnShip(null);
                else if (SelectedOwnShip != null) SelectOwnShip(null);
                else MainMenuRequested?.Invoke();
                GetViewport().SetInputAsHandled();
            }
        }
    }

    private void OnTacticalMapClicked(Vector2 screenPos)
    {
        if (BuildingCard == null || CameraRig?.Camera == null || !IsInstanceValid(CameraRig.Camera)) return;
        if ((ScenarioEditor != null && ScenarioEditor.Visible) || (ScenarioBrowser != null && ScenarioBrowser.Visible)) return;

        var cam = CameraRig.Camera;

        // 0. Unified Runway Selection: clicking anywhere along a placed runway opens ONE Runway Card with length & airfield ops
        var hitRunway = AirfieldGeometry.PickAtScreenPos(cam, screenPos);
        if (hitRunway != null)
        {
            var rwyEntry = World.Editor.IslandAssetCatalog.Resolve("runway_threshold");
            var thumb = Scenarios.IslandMapEditorPanel.GetCachedThumbnail(rwyEntry.AssetPath, S.Friendly);
            BuildingCard.ShowForRunway(hitRunway, thumb);
            return;
        }

        // 1. Check custom placed buildings in the active IslandLayout, or original procedural map buildings
        //    Test camera click ray against each building's full oriented 3D footprint (so clicking anywhere on
        //    a hangar roof, wall, or door selects it cleanly) with a 2D center fallback when zoomed far out.
        World.Editor.PlacedBuildingSpec bestBld = null;
        float bestBldDist = float.MaxValue;
        float bestBldPx = 36f;
        Vector3 rayOrigin = cam.ProjectRayOrigin(screenPos);
        Vector3 rayDir = cam.ProjectRayNormal(screenPos);
        var layout = World.TerrainWorld.Current?.ActiveLayout;
        System.Collections.Generic.IReadOnlyList<World.Editor.PlacedBuildingSpec> bldList =
            (layout?.Buildings != null && layout.Buildings.Count > 0)
                ? layout.Buildings
                : World.TerrainWorld.Current?.ProceduralBuildings;
        if (bldList != null)
        {
            foreach (var b in bldList)
            {
                if (b == null) continue;
                Vector3 wp = b.Position;
                if (cam.IsPositionBehind(wp)) continue;

                var catEntry = World.Editor.IslandAssetCatalog.Resolve(b.AssetPath);
                float hx = Mathf.Max(catEntry.FootprintSize.X * 0.5f, 6f) + 2.5f;
                float hz = Mathf.Max(catEntry.FootprintSize.Y * 0.5f, 6f) + 2.5f;
                float estH = Mathf.Clamp(Mathf.Max(hx, hz) * 0.45f, 6f, 22f);

                // Transform ray into building-local space (YawDeg around +Y) and test against local AABB
                Basis invRot = new Basis(Vector3.Up, -Mathf.DegToRad(b.YawDeg));
                Vector3 lo = invRot * (rayOrigin - wp);
                Vector3 ld = invRot * rayDir;
                if (RayIntersectsAabb(lo, ld, new Vector3(-hx, -2f, -hz), new Vector3(hx, estH, hz), out float tHit))
                {
                    if (tHit < bestBldDist)
                    {
                        bestBldDist = tHit;
                        bestBld = b;
                    }
                    continue;
                }

                if (bestBldDist == float.MaxValue)
                {
                    float d = cam.UnprojectPosition(wp).DistanceTo(screenPos);
                    if (d < bestBldPx)
                    {
                        bestBldPx = d;
                        bestBld = b;
                    }
                }
            }
        }

        if (bestBld != null)
        {
            if (bestBld.AssetPath != null && bestBld.AssetPath.Contains("runway", StringComparison.OrdinalIgnoreCase))
            {
                var rwyGeom = AirfieldGeometry.FindContainingRunway(new Vector2(bestBld.Position.X, bestBld.Position.Z), 45f);
                if (rwyGeom != null)
                {
                    var rwyThumb = Scenarios.IslandMapEditorPanel.GetCachedThumbnail(bestBld.AssetPath, S.Friendly);
                    BuildingCard.ShowForRunway(rwyGeom, rwyThumb);
                    return;
                }
            }
            World.Theater.TheaterSite site = null;
            if (World.Theater.TheaterSiteRegistry.Current != null)
            {
                if (!string.IsNullOrWhiteSpace(bestBld.SiteName))
                    site = World.Theater.TheaterSiteRegistry.Current.Find(bestBld.SiteName);
                if (site == null)
                {
                    Vector2 p2 = new(bestBld.Position.X, bestBld.Position.Z);
                    foreach (var s in World.Theater.TheaterSiteRegistry.Current.Sites)
                        if (s.Pos.DistanceTo(p2) <= 45f) { site = s; break; }
                }
            }
            var thumb = Scenarios.IslandMapEditorPanel.GetCachedThumbnail(bestBld.AssetPath, S.Friendly);
            BuildingCard.ShowForBuilding(bestBld, site, thumb);
            return;
        }

        // 2. Fallback: check procedural TheaterSites (Airfields, Radars, Depots, Piers, Shipyards, Bases)
        World.Theater.TheaterSite bestSite = null;
        float bestSitePx = 42f;
        if (World.Theater.TheaterSiteRegistry.Current != null)
        {
            foreach (var s in World.Theater.TheaterSiteRegistry.Current.Sites)
            {
                if (s == null) continue;
                Vector3 wp = s.WorldPos;
                if (cam.IsPositionBehind(wp)) continue;
                float d = cam.UnprojectPosition(wp).DistanceTo(screenPos);
                if (d < bestSitePx)
                {
                    bestSitePx = d;
                    bestSite = s;
                }
            }
        }

        if (bestSite != null)
        {
            string previewId = bestSite.Kind switch
            {
                World.TerrainGenerator.SiteKind.Radar => "radome_tower_tall",
                World.TerrainGenerator.SiteKind.Depot => "silo_fuel_large",
                World.TerrainGenerator.SiteKind.Pier => "pier_straight",
                World.TerrainGenerator.SiteKind.Shipyard => "drydock_graving",
                World.TerrainGenerator.SiteKind.Missile => "revetment_u_vehicle",
                _ => "military_hq",
            };
            var entry = World.Editor.IslandAssetCatalog.Resolve(previewId);
            var thumb = Scenarios.IslandMapEditorPanel.GetCachedThumbnail(entry.AssetPath, S.Friendly);
            BuildingCard.ShowForTheaterSite(bestSite, thumb);
            return;
        }

        BuildingCard.HideCard();
    }

    private static bool RayIntersectsAabb(Vector3 ro, Vector3 rd, Vector3 bMin, Vector3 bMax, out float tNear)
    {
        tNear = 0f;
        float tMin = float.NegativeInfinity;
        float tMax = float.PositiveInfinity;
        for (int axis = 0; axis < 3; axis++)
        {
            float o = ro[axis], d = rd[axis], mn = bMin[axis], mx = bMax[axis];
            if (Mathf.Abs(d) < 1e-6f)
            {
                if (o < mn || o > mx) return false;
            }
            else
            {
                float inv = 1f / d;
                float t1 = (mn - o) * inv;
                float t2 = (mx - o) * inv;
                if (t1 > t2) (t1, t2) = (t2, t1);
                if (t1 > tMin) tMin = t1;
                if (t2 < tMax) tMax = t2;
                if (tMin > tMax || tMax < 0f) return false;
            }
        }
        tNear = tMin >= 0f ? tMin : tMax;
        return tNear >= 0f;
    }

    private void OnShipAaEngage(Ship ship)
    {
        if (ship == null || !IsInstanceValid(ship) || ship.Sunk) return;
        var sm6 = ship.GetNodeOrNull<Weapons.Sm6.Sm6VlsLauncher>("Sm6Vls");
        if (sm6 == null || sm6.Ready <= 0) return;

        RadarTrack target = ResolveAirTargetTrack(ship.Side, ship.GlobalPosition, sm6.MaxRange);
        if (target == null)
        {
            GD.Print($"AA ENGAGE: no hostile air track within {sm6.MaxRange / 1000f:0} km of {ship.Name}");
            return;
        }
        var m = sm6.FireAtAirTrack(target);
        if (m != null)
        {
            UiSfx.PlayMoveConfirm(this);
            SelectedTrack = target;
        }
    }

    private void OnAircraftAaEngage(Aircraft.Aircraft ac)
    {
        if (ac == null || !IsInstanceValid(ac) || ac.IsDestroyed || ac.IsOnGround) return;
        RadarTrack target = ResolveAirTargetTrack(ac.Side, ac.GlobalPosition, 120000f);
        if (target == null) return;

        Vector3 est = TrackFiles.EstimateNow(target);
        ac.OrderMoveTo(est);
        // Immediate AAM intercept shot with no waypoints
        Node world = ac.World ?? ac.GetParent();
        if (world != null && IsInstanceValid(world))
        {
            var aam = new Weapons.Sm6.Sm6Missile { Name = $"AAM_{ac.Name}" };
            var settings = Weapons.Sm6.Sm6Settings.Load();
            aam.Initialize(ac.GlobalPosition + ac.Forward * 12f, null, settings, null, target, 0.85f, null, (float)GD.Randf());
            aam.LaunchSide = ac.Side;
            world.AddChild(aam);
            UiSfx.PlayMoveConfirm(this);
            SelectedTrack = target;
        }
    }

    private void OnDesignateAawDefender(Ship ship)
    {
        if (ship == null || !IsInstanceValid(ship) || ship.Sunk) return;
        Weapons.Doctrine.WarfareCommanderState.ForSide(ship.Side).SetAadPrimary(ship);
        if (ship.Formation != null)
        {
            ship.Formation.DesignateAawDefender(ship);
        }
        else
        {
            var friends = new List<Ship>();
            foreach (var s in Ship.All)
                if (s != null && IsInstanceValid(s) && !s.Sunk && s.Side == ship.Side && s is not Submarine)
                    friends.Add(s);
            if (friends.Count > 0)
            {
                var tf = Ships.Orders.FormationGroup.CreateFromShips(friends, "Task Force Alpha");
                tf?.DesignateAawDefender(ship);
            }
        }
        UiSfx.PlayClick(this);
        OwnShipConsole?.RefreshNow();
    }

    private RadarTrack ResolveAirTargetTrack(int side, Vector3 fromPos, float maxRangeM)
    {
        if (SelectedTrack != null && SelectedTrack.Category == TrackCategory.Air
            && SelectedTrack.Echo?.Body is Aircraft.Aircraft selAc && IsInstanceValid(selAc) && !selAc.IsDestroyed && selAc.Side != side)
            return SelectedTrack;

        RadarTrack best = null;
        float bestDist = maxRangeM;
        foreach (var t in TrackFiles.Of(side))
        {
            if (t == null || t.Category != TrackCategory.Air) continue;
            if (t.Echo?.Body is Aircraft.Aircraft ac && IsInstanceValid(ac) && !ac.IsDestroyed && !ac.IsOnGround && ac.Side != side)
            {
                float d = fromPos.DistanceTo(ac.GlobalPosition);
                if (d < bestDist)
                {
                    bestDist = d;
                    best = t;
                }
            }
        }
        return best;
    }

    private NsmLauncher DefaultFindLauncher(Ship ship)
    {
        if (ship == null || !IsInstanceValid(ship)) return null;
        foreach (Node n in GetTree().Root.FindChildren("*", "NsmLauncher", true, false))
            if (n is NsmLauncher l && l.Ship == ship) return l;
        return null;
    }
}
