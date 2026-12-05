using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using NavalWargame.Aircraft;
using NavalWargame.CameraRig;
using NavalWargame.Sensors.Radar;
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
    public ContactCard ContactCard { get; private set; }
    public OwnShipConsole OwnShipConsole { get; private set; }
    public MassOrdersPanel MassOrders { get; private set; }
    public ScreenCommanderWindow ScreenCommander { get; private set; }
    public AircraftControlWindow AircraftControl { get; private set; }
    public DoctrineWindow DoctrineWindow { get; private set; }
    public ConvoyLeaderWindow ConvoyLeader { get; private set; }
    public FireMissionPlanner Planner { get; private set; }

    public Ship SelectedOwnShip { get; private set; }
    public readonly List<Ship> SelectedOwnShips = new();
    public Aircraft.Aircraft SelectedOwnAircraft { get; private set; }
    public Aircraft.Helicopter SelectedOwnHelo { get; private set; }
    public Vehicles.NmesisVehicle SelectedOwnNmesis { get; private set; }
    public Vehicles.JltvVehicle SelectedOwnJltv { get; private set; }
    public readonly List<Vehicles.GroundVehicleBase> SelectedOwnVehicles = new();
    public RadarTrack SelectedTrack { get; private set; }
    public bool PatrolBoxMode { get; private set; }

    public override void _Ready()
    {
        Layer = 20;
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
            IsPatrolBoxMode = () => PatrolBoxMode,
            GetWaypoints = () => Planner.Waypoints,
            GetMissionTrack = () => Planner.Visible && Planner.SelectedLaunchMode == MissileLaunchMode.Rbl ? Planner.TargetTrack : null,
            GetBolPreview = () => Planner.Visible && Planner.SelectedLaunchMode == MissileLaunchMode.Bol
                ? (true, Planner.SelectedBolDirection, Planner.SelectedBolEnableDistance, Planner.SelectedBolDestructRange)
                : (false, Vector3.Forward, 0f, 0f),
            GetRouteIssues = () => Planner.Visible ? Planner.RouteIssues : null,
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
        Overlay.WaypointDragged += (idx, pt) => Planner.MoveWaypoint(idx, pt);
        Overlay.WaypointRemoved += idx => Planner.RemoveWaypoint(idx);
        Overlay.RightClicked += OnRightClick;
        AddChild(Overlay);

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

        OwnShipConsole = new OwnShipConsole
        {
            Name = "OwnShipConsole",
            FindNsmLauncher = FindNsmLauncher,
            GetSelectedTrack = () => SelectedTrack,
        };
        OwnShipConsole.Closed += () => { SelectedOwnShip = null; SelectedOwnShips.Clear(); SelectedOwnAircraft = null; SelectedOwnHelo = null; SelectedOwnNmesis = null; SelectedOwnJltv = null; SelectedOwnVehicles.Clear(); PatrolBoxMode = false; };
        OwnShipConsole.FireMissionRequested += sh => Planner.Open(sh, SelectedTrack);
        OwnShipConsole.AircraftFireMissionRequested += ac => Planner.OpenAircraft(ac, SelectedTrack);
        OwnShipConsole.HeloFireMissionRequested += h => Planner.OpenHelicopter(h, SelectedTrack);
        OwnShipConsole.NmesisFireMissionRequested += nm => Planner.OpenNmesis(nm, SelectedTrack);
        OwnShipConsole.PatrolBoxRequested += TogglePatrolBoxMode;
        OwnShipConsole.AircraftControlRequested += sh => AircraftControl.OpenForShip(sh);
        OwnShipConsole.HeloControlRequested += h => { if (h?.HostShip != null) AircraftControl.OpenForShip(h.HostShip, h); };
        OwnShipConsole.FireTorpedoRequested += sub => { if (SelectedTrack != null) sub.Torpedoes?.FireAt(SelectedTrack); };
        OwnShipConsole.FireSm6Requested += sh => { if (SelectedTrack != null) sh.GetNodeOrNull<Weapons.Sm6.Sm6VlsLauncher>("Sm6Vls")?.FireAtAirTrack(SelectedTrack); };
        OwnShipConsole.DoctrineRequested += sh => DoctrineWindow.OpenForShip(sh);
        OwnShipConsole.ConvoyLeaderRequested += OpenConvoyLeader;
        AddChild(OwnShipConsole);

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
        AircraftControl.FireMissionRequested += h => Planner.OpenHelicopter(h, SelectedTrack);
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
        if (!ordered) return;
        if (append) UiSfx.PlayWaypoint(this);
        else UiSfx.PlayMoveConfirm(this);
    }

    private void OpenConvoyLeader()
    {
        var list = SelectedOwnVehicles.Count >= 2
            ? SelectedOwnVehicles
            : Vehicles.JltvVehicle.All.Cast<Vehicles.GroundVehicleBase>()
                .Concat(Vehicles.NmesisVehicle.All.Cast<Vehicles.GroundVehicleBase>())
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

    public void SelectTrack(RadarTrack track)
    {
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

    private void OnRightClick()
    {
        if (PatrolBoxMode)
            PatrolBoxMode = false;
        else if (Planner.Visible && Planner.WaypointMode)
            Planner.ExitWaypointMode();
        else if (SelectedTrack != null)
            SelectTrack(null);
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!Visible || Dev.Tuning.TuningScreen.HasKeys) return;
        if (@event is InputEventKey ke && ke.Pressed && !ke.Echo)
        {
            if (ke.Keycode == Key.P && (SelectedOwnShip != null || SelectedOwnAircraft != null))
            {
                TogglePatrolBoxMode();
                GetViewport().SetInputAsHandled();
                return;
            }
            if (ke.Keycode == Key.Escape)
            {
                if (DoctrineWindow.Visible) DoctrineWindow.Visible = false;
                else if (ConvoyLeader.Visible) ConvoyLeader.Visible = false;
                else if (AircraftControl.Visible) AircraftControl.Close();
                else if (ScreenCommander.Visible) ScreenCommander.Close();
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
                GetViewport().SetInputAsHandled();
            }
        }
    }

    private NsmLauncher DefaultFindLauncher(Ship ship)
    {
        if (ship == null || !IsInstanceValid(ship)) return null;
        foreach (Node n in GetTree().Root.FindChildren("*", "NsmLauncher", true, false))
            if (n is NsmLauncher l && l.Ship == ship) return l;
        return null;
    }
}
