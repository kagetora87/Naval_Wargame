using System;
using System.Collections.Generic;
using Godot;
using NavalWargame.Aircraft;
using NavalWargame.Sensors.Radar;
using NavalWargame.Ships;
using NavalWargame.Ships.Vision;
using S = NavalWargame.Ui.Tactical.TacticalStyle;

namespace NavalWargame.Ui.Tactical;

/// <summary>
/// Full-screen modernized NTDS tactical overlay projected onto the 3D viewport.
/// Renders:
///   - Own-side ships (cyan glowing NTDS surface frames + bow tick + velocity leader + Own Ship selection bracket)
///   - Radar tracks held by the player's side (modernized NTDS Hostile diamond / Unknown trefoil-frame / Neutral square /
///     Friendly circle, Air half-arch frames, coasting dashed rings, tentative pulsing ticks, velocity leaders, labels)
///   - Targeting vector line between Selected Own Ship and Selected Track (with range & bearing)
///   - Live Fire Mission waypoint route preview (Own Ship -> Waypoints -> Expected Intercept)
/// Handles dual selection:
///   - Left-click on an own-side ship selects/switches Own Ship (without clearing Selected Track)
///   - Left-click on a radar track selects Selected Track (without clearing Own Ship)
///   - Left-click on empty sea places a waypoint when WaypointPlacementActive is true
///   - Right-click clears Selected Track (or exits waypoint placement mode)
/// </summary>
public partial class NtdsOverlay : Control
{
    public Camera3D Camera;
    public Func<Ship> GetOwnShip;
    public Func<IReadOnlyList<Ship>> GetSelectedShips;
    public Func<Aircraft.Aircraft> GetOwnAircraft;
    public Func<Aircraft.Helicopter> GetOwnHelo;
    public Func<Vehicles.NmesisVehicle> GetOwnNmesis;
    public Func<Vehicles.JltvVehicle> GetOwnJltv;
    public Func<IReadOnlyList<Vehicles.GroundVehicleBase>> GetSelectedVehicles;
    public Func<Vector3, float, List<(Vehicles.GroundVehicleBase vehicle, Vector3 worldPos)>> GetGroundFormationPreview;
    public event Action<Vector3, float> GroundFormationOrdered;
    public Func<RadarTrack> GetSelectedTrack;
    public Func<bool> IsWaypointMode;
    public Func<bool> IsPatrolBoxMode;
    public Func<IReadOnlyList<Vector3>> GetWaypoints;
    public Func<RadarTrack> GetMissionTrack;
    public Func<(bool active, Vector3 dir, float enableDist, float destructRange)> GetBolPreview;
    public Func<IReadOnlyList<RouteIssue>> GetRouteIssues;

    public event Action<Ship> OwnShipClicked;
    public event Action<Ship> OwnShipShiftClicked;
    public event Action<List<Ship>> ShipsBoxSelected;
    public event Action<Aircraft.Aircraft> OwnAircraftClicked;
    public event Action<Aircraft.Helicopter> OwnHeloClicked;
    public event Action<Vehicles.NmesisVehicle> OwnNmesisClicked;
    public event Action<Vehicles.JltvVehicle> OwnJltvClicked;
    public event Action<Vehicles.GroundVehicleBase> OwnVehicleShiftClicked;
    public event Action<IReadOnlyList<Vehicles.GroundVehicleBase>> VehiclesBoxSelected;
    public event Action<RadarTrack> TrackClicked;
    public event Action<Vector3> SeaWaypointClicked;
    public event Action<Vector3, bool> SeaMoveOrderClicked;
    public event Action<Vector3, Vector3> PatrolBoxDefined;
    public event Action<int, Vector3> WaypointDragged;
    public event Action<int> WaypointRemoved;
    public event Action RightClicked;

    private const float PickRadiusPx = 24f;
    private const float WpPickRadiusPx = 18f;
    private float _pulse;
    private int _dragWp = -1;
    private int _hoverWp = -1;
    private bool _draggingPatrol;
    private Vector3 _patrolStart, _patrolCurrent;
    private bool _draggingGroundForm;
    private Vector2 _groundFormStartScreen, _groundFormCurScreen;
    private Vector3 _groundFormAnchor, _groundFormCurWorld;
    private bool _draggingBox;
    private Vector2 _boxStart, _boxCurrent;
    private readonly List<(Ship ship, Vector2 screen)> _shipHits = new();
    private readonly List<(Aircraft.Aircraft ac, Vector2 screen)> _aircraftHits = new();
    private readonly List<(Aircraft.Helicopter helo, Vector2 screen)> _heloHits = new();
    private readonly List<(Vehicles.NmesisVehicle nm, Vector2 screen)> _nmesisHits = new();
    private readonly List<(Vehicles.JltvVehicle jltv, Vector2 screen)> _jltvHits = new();
    private readonly List<(RadarTrack track, Vector2 screen)> _trackHits = new();
    private readonly List<(int index, Vector2 screen)> _wpHits = new();

    public override void _Ready()
    {
        SetAnchorsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore; // UI panels consume their own clicks; _UnhandledInput handles viewport clicks
    }

    public override void _Process(double delta)
    {
        _pulse += (float)delta;
        QueueRedraw();
    }

    private int FindWpAt(Vector2 screenPos)
    {
        int best = -1;
        float bestD = WpPickRadiusPx;
        foreach (var (idx, pt) in _wpHits)
        {
            float d = screenPos.DistanceTo(pt);
            if (d < bestD) { bestD = d; best = idx; }
        }
        return best;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!Visible || Camera == null || !IsInstanceValid(Camera)) return;
        if (Dev.Tuning.TuningScreen.HasKeys) return;

        if (@event is InputEventMouseMotion mm)
        {
            if (_draggingGroundForm)
            {
                _groundFormCurScreen = mm.Position;
                if (ScreenToGroundOrSea(mm.Position, out Vector3 curW))
                    _groundFormCurWorld = curW;
                GetViewport().SetInputAsHandled();
                return;
            }
            if (_draggingBox)
            {
                _boxCurrent = mm.Position;
                if (_boxStart.DistanceTo(_boxCurrent) > 8f)
                    GetViewport().SetInputAsHandled();
                return;
            }
            if (_draggingPatrol)
            {
                if (ScreenToSea(mm.Position, out Vector3 seaPt))
                    _patrolCurrent = seaPt;
                GetViewport().SetInputAsHandled();
                return;
            }
            if (_dragWp >= 0)
            {
                if (ScreenToSea(mm.Position, out Vector3 seaPt))
                    WaypointDragged?.Invoke(_dragWp, seaPt);
                GetViewport().SetInputAsHandled();
                return;
            }
            _hoverWp = FindWpAt(mm.Position);
            return;
        }

        if (@event is not InputEventMouseButton mb) return;

        // Release active box-select, waypoint drag, or patrol box drag
        if (!mb.Pressed)
        {
            if (mb.ButtonIndex == MouseButton.Right && _draggingGroundForm)
            {
                _draggingGroundForm = false;
                if (_groundFormStartScreen.DistanceTo(mb.Position) > 12f)
                {
                    Vector3 d = (_groundFormCurWorld - _groundFormAnchor) with { Y = 0f };
                    float hdg = d.LengthSquared() > 1f ? Mathf.PosMod(Mathf.RadToDeg(Mathf.Atan2(d.X, -d.Z)), 360f) : 0f;
                    GroundFormationOrdered?.Invoke(_groundFormAnchor, hdg);
                }
                else
                {
                    SeaMoveOrderClicked?.Invoke(_groundFormAnchor, mb.ShiftPressed);
                }
                GetViewport().SetInputAsHandled();
                return;
            }
            if (mb.ButtonIndex == MouseButton.Left && _draggingBox)
            {
                _draggingBox = false;
                _boxCurrent = mb.Position;
                if (_boxStart.DistanceTo(_boxCurrent) > 10f)
                {
                    Rect2 box = MakeScreenRect(_boxStart, _boxCurrent);
                    var hitShips = new List<Ship>();
                    foreach (var (sh, pt) in _shipHits)
                        if (box.HasPoint(pt) && sh != null && IsInstanceValid(sh) && !sh.Sunk)
                            hitShips.Add(sh);
                    var hitVehicles = new List<Vehicles.GroundVehicleBase>();
                    foreach (var (j, pt) in _jltvHits)
                        if (box.HasPoint(pt) && j != null && IsInstanceValid(j) && !j.Destroyed)
                            hitVehicles.Add(j);
                    foreach (var (nm, pt) in _nmesisHits)
                        if (box.HasPoint(pt) && nm != null && IsInstanceValid(nm) && !nm.Destroyed)
                            hitVehicles.Add(nm);
                    if (hitShips.Count > 0)
                        ShipsBoxSelected?.Invoke(hitShips);
                    else if (hitVehicles.Count > 0)
                        VehiclesBoxSelected?.Invoke(hitVehicles);
                    GetViewport().SetInputAsHandled();
                }
                return;
            }
            if (mb.ButtonIndex == MouseButton.Left && _draggingPatrol)
            {
                _draggingPatrol = false;
                if (ScreenToSea(mb.Position, out Vector3 endPt))
                    _patrolCurrent = endPt;
                PatrolBoxDefined?.Invoke(_patrolStart, _patrolCurrent);
                GetViewport().SetInputAsHandled();
                return;
            }
            if (mb.ButtonIndex == MouseButton.Left && _dragWp >= 0)
            {
                _dragWp = -1;
                GetViewport().SetInputAsHandled();
            }
            return;
        }

        Vector2 click = mb.Position;

        if (mb.ButtonIndex == MouseButton.Right)
        {
            if (_draggingBox)
            {
                _draggingBox = false;
                GetViewport().SetInputAsHandled();
                return;
            }
            if (_draggingPatrol)
            {
                _draggingPatrol = false;
                RightClicked?.Invoke();
                GetViewport().SetInputAsHandled();
                return;
            }
            int wpHit = FindWpAt(click);
            if (wpHit >= 0)
            {
                _dragWp = -1;
                WaypointRemoved?.Invoke(wpHit);
                GetViewport().SetInputAsHandled();
                return;
            }
            bool inMode = (IsWaypointMode != null && IsWaypointMode()) || (IsPatrolBoxMode != null && IsPatrolBoxMode());
            bool hasGroundSel = GetOwnNmesis?.Invoke() != null || GetOwnJltv?.Invoke() != null || (GetSelectedVehicles?.Invoke()?.Count ?? 0) > 0;
            bool hasSelection = GetOwnShip?.Invoke() != null || GetOwnAircraft?.Invoke() != null || GetOwnHelo?.Invoke() != null || hasGroundSel || (GetSelectedShips?.Invoke()?.Count ?? 0) > 0;
            bool gotMovePt = hasGroundSel ? ScreenToGroundOrSea(click, out Vector3 movePt) : ScreenToSea(click, out movePt);
            if (!inMode && hasSelection && gotMovePt)
            {
                if (hasGroundSel)
                {
                    // Start RMB-drag formation preview (quick release = normal road/off-road move; drag = oriented formation!)
                    _draggingGroundForm = true;
                    _groundFormStartScreen = click;
                    _groundFormCurScreen = click;
                    _groundFormAnchor = movePt;
                    _groundFormCurWorld = movePt;
                }
                else
                {
                    SeaMoveOrderClicked?.Invoke(movePt, mb.ShiftPressed);
                }
                GetViewport().SetInputAsHandled();
                return;
            }
            RightClicked?.Invoke();
            GetViewport().SetInputAsHandled();
            return;
        }
        if (mb.ButtonIndex != MouseButton.Left) return;

        // Patrol Box placement mode: left-click & drag on sea
        if (IsPatrolBoxMode != null && IsPatrolBoxMode())
        {
            if (ScreenToSea(click, out Vector3 startPt))
            {
                _draggingPatrol = true;
                _patrolStart = startPt;
                _patrolCurrent = startPt;
                GetViewport().SetInputAsHandled();
            }
            return;
        }

        // Grabbing an existing waypoint diamond to drag it always works while the planner is open
        int grabWp = FindWpAt(click);
        if (grabWp >= 0)
        {
            _dragWp = grabWp;
            GetViewport().SetInputAsHandled();
            return;
        }

        // Waypoint placement mode takes priority on left-click over the sea
        if (IsWaypointMode != null && IsWaypointMode())
        {
            if (ScreenToSea(click, out Vector3 seaPt))
            {
                SeaWaypointClicked?.Invoke(seaPt);
                GetViewport().SetInputAsHandled();
            }
            return;
        }

        // Check radar tracks, friendly aircraft, and own-side ships
        RadarTrack bestTrack = null;
        float bestTrackD = PickRadiusPx;
        foreach (var (t, pt) in _trackHits)
        {
            float d = click.DistanceTo(pt);
            if (d < bestTrackD) { bestTrackD = d; bestTrack = t; }
        }

        Aircraft.Aircraft bestAc = null;
        float bestAcD = PickRadiusPx + 6f;
        foreach (var (ac, pt) in _aircraftHits)
        {
            float d = click.DistanceTo(pt);
            if (d < bestAcD) { bestAcD = d; bestAc = ac; }
        }

        Ship bestShip = null;
        float bestShipD = PickRadiusPx + 4f;
        foreach (var (sh, pt) in _shipHits)
        {
            float d = click.DistanceTo(pt);
            if (d < bestShipD) { bestShipD = d; bestShip = sh; }
        }

        Aircraft.Helicopter bestHelo = null;
        float bestHeloD = PickRadiusPx + 6f;
        foreach (var (h, pt) in _heloHits)
        {
            float d = click.DistanceTo(pt);
            if (d < bestHeloD) { bestHeloD = d; bestHelo = h; }
        }

        Vehicles.NmesisVehicle bestNm = null;
        float bestNmD = PickRadiusPx + 6f;
        foreach (var (nm, pt) in _nmesisHits)
        {
            float d = click.DistanceTo(pt);
            if (d < bestNmD) { bestNmD = d; bestNm = nm; }
        }

        Vehicles.JltvVehicle bestJltv = null;
        float bestJltvD = PickRadiusPx + 6f;
        foreach (var (j, pt) in _jltvHits)
        {
            float d = click.DistanceTo(pt);
            if (d < bestJltvD) { bestJltvD = d; bestJltv = j; }
        }

        if (bestJltv != null && (bestNm == null || bestJltvD <= bestNmD) && (bestTrack == null || bestJltvD < bestTrackD) && (bestShip == null || bestJltvD < bestShipD))
        {
            if (mb.ShiftPressed) OwnVehicleShiftClicked?.Invoke(bestJltv);
            else OwnJltvClicked?.Invoke(bestJltv);
            GetViewport().SetInputAsHandled();
        }
        else if (bestNm != null && (bestTrack == null || bestNmD < bestTrackD) && (bestHelo == null || bestNmD <= bestHeloD) && (bestShip == null || bestNmD < bestShipD))
        {
            if (mb.ShiftPressed) OwnVehicleShiftClicked?.Invoke(bestNm);
            else OwnNmesisClicked?.Invoke(bestNm);
            GetViewport().SetInputAsHandled();
        }
        else if (bestHelo != null && (bestTrack == null || bestHeloD < bestTrackD) && (bestAc == null || bestHeloD <= bestAcD) && (bestShip == null || bestHeloD < bestShipD))
        {
            OwnHeloClicked?.Invoke(bestHelo);
            GetViewport().SetInputAsHandled();
        }
        else if (bestAc != null && (bestTrack == null || bestAcD < bestTrackD) && (bestShip == null || bestAcD <= bestShipD))
        {
            OwnAircraftClicked?.Invoke(bestAc);
            GetViewport().SetInputAsHandled();
        }
        else if (bestTrack != null && (bestShip == null || bestTrackD <= bestShipD))
        {
            TrackClicked?.Invoke(bestTrack);
            GetViewport().SetInputAsHandled();
        }
        else if (bestShip != null)
        {
            if (mb.ShiftPressed) OwnShipShiftClicked?.Invoke(bestShip);
            else OwnShipClicked?.Invoke(bestShip);
            GetViewport().SetInputAsHandled();
        }
        else
        {
            // Begin RTS drag-select marquee box on empty sea
            _draggingBox = true;
            _boxStart = click;
            _boxCurrent = click;
        }
    }

    private static Rect2 MakeScreenRect(Vector2 a, Vector2 b)
    {
        float minX = Mathf.Min(a.X, b.X), minY = Mathf.Min(a.Y, b.Y);
        return new Rect2(minX, minY, Mathf.Abs(b.X - a.X), Mathf.Abs(b.Y - a.Y));
    }

    public bool ScreenToSea(Vector2 screenPos, out Vector3 world)
    {
        world = Vector3.Zero;
        if (Camera == null || !IsInstanceValid(Camera)) return false;
        Vector3 origin = Camera.ProjectRayOrigin(screenPos);
        Vector3 dir = Camera.ProjectRayNormal(screenPos);
        if (Mathf.Abs(dir.Y) < 1e-4f) return false;
        float t = -origin.Y / dir.Y;
        if (t <= 0f || t > 300000f) return false;
        world = origin + dir * t;
        world.Y = 0f;
        return true;
    }

    private bool Project(Vector3 world, out Vector2 screen)
    {
        screen = Vector2.Zero;
        if (Camera == null || !IsInstanceValid(Camera)) return false;
        if (Camera.IsPositionBehind(world)) return false;
        screen = Camera.UnprojectPosition(world);
        Rect2 vp = GetViewportRect();
        return screen.X >= -60f && screen.X <= vp.Size.X + 60f && screen.Y >= -60f && screen.Y <= vp.Size.Y + 60f;
    }

    public override void _Draw()
    {
        _shipHits.Clear();
        _aircraftHits.Clear();
        _heloHits.Clear();
        _nmesisHits.Clear();
        _jltvHits.Clear();
        _trackHits.Clear();
        _wpHits.Clear();
        if (Camera == null || !IsInstanceValid(Camera)) return;

        int playerSide = VisionRules.Load().PlayerSide;
        Ship ownShip = GetOwnShip?.Invoke();
        IReadOnlyList<Ship> selShips = GetSelectedShips?.Invoke();
        Aircraft.Aircraft ownAc = GetOwnAircraft?.Invoke();
        Aircraft.Helicopter ownHelo = GetOwnHelo?.Invoke();
        Vehicles.NmesisVehicle ownNmesis = GetOwnNmesis?.Invoke();
        Vehicles.JltvVehicle ownJltv = GetOwnJltv?.Invoke();
        var selVehicles = GetSelectedVehicles?.Invoke();
        Node3D activeShooter = ownShip != null && IsInstanceValid(ownShip) ? ownShip
            : (ownAc != null && IsInstanceValid(ownAc) ? ownAc
            : (ownHelo != null && IsInstanceValid(ownHelo) ? ownHelo : null));
        RadarTrack selTrack = GetSelectedTrack?.Invoke();
        RadarTrack missionTrack = GetMissionTrack?.Invoke();
        Font font = ThemeDB.FallbackFont;

        // 0. Active Formations, Patrol Boxes & RTS Move Orders for friendly ships & aircraft
        foreach (var grp in Ships.Orders.FormationGroup.All)
        {
            if (grp == null || grp.Stations.Count == 0) continue;
            bool grpSel = selShips != null && selShips.Count > 0 && grp.Stations.ContainsKey(selShips[0]);
            if (grp.Waypoints.Count > 0) DrawMoveQueue(grp.Anchor, grp.Waypoints, grpSel, font);
            foreach (var kv in grp.Stations)
            {
                if (kv.Key == null || !IsInstanceValid(kv.Key) || kv.Key.Sunk) continue;
                Vector3 st = grp.WorldStationFor(kv.Key);
                if (kv.Key.GlobalPosition.DistanceTo(st) > 75f &&
                    Project(kv.Key.GlobalPosition + Vector3.Up * 4f, out Vector2 a) &&
                    Project(st + Vector3.Up * 4f, out Vector2 b))
                {
                    Color fc = grpSel ? new Color(S.RouteCyan.R, S.RouteCyan.G, S.RouteCyan.B, 0.72f) : new Color(S.RouteCyan.R, S.RouteCyan.G, S.RouteCyan.B, 0.28f);
                    DrawDashedLine(a, b, fc, 1.3f, 6f);
                    DrawArc(b, 4.5f, 0f, Mathf.Tau, 14, fc, 1.3f, true);
                }
            }
        }
        foreach (var sh in Ship.All)
        {
            if (sh == null || !IsInstanceValid(sh) || !sh.IsInsideTree() || sh.Sunk || sh.Side != playerSide) continue;
            bool sel = sh == ownShip || (selShips != null && ContainsShip(selShips, sh));
            if (sh.PatrolBox is Rect2 pb) DrawPatrolBoxRect(pb, sh.Name, sel, font);
            if (sh.MoveWaypoints.Count > 0) DrawMoveQueue(sh.GlobalPosition, sh.MoveWaypoints, sel, font);
        }
        foreach (var ac in Aircraft.Aircraft.All)
        {
            if (ac == null || !IsInstanceValid(ac) || !ac.IsInsideTree() || ac.Side != playerSide) continue;
            bool sel = ac == ownAc;
            if (ac.PatrolBox is Rect2 pb) DrawPatrolBoxRect(pb, ac.Name, sel, font);
            if (ac.MoveWaypoints.Count > 0) DrawMoveQueue(ac.GlobalPosition with { Y = 0f }, ac.MoveWaypoints, sel, font);
        }
        foreach (var nm in Vehicles.NmesisVehicle.All)
        {
            if (nm == null || !IsInstanceValid(nm) || nm.Side != playerSide) continue;
            if (!Project(nm.GlobalPosition + Vector3.Up * 3f, out Vector2 pt)) continue;
            _nmesisHits.Add((nm, pt));
            bool sel = nm == ownNmesis || (selVehicles != null && ContainsVehicle(selVehicles, nm));
            Color col = sel ? S.RouteCyan : S.Friendly;
            var box = new Rect2(pt - new Vector2(11, 8), new Vector2(22, 16));
            DrawRect(box, new Color(0.04f, 0.08f, 0.14f, 0.85f), true);
            DrawRect(box, col, false, sel ? 2.2f : 1.5f);
            DrawPolyline(new[] { pt + new Vector2(-5, 3), pt + new Vector2(0, -4), pt + new Vector2(5, 3) }, col, 1.5f, true);
            if (sel) DrawRect(new Rect2(pt - new Vector2(15, 12), new Vector2(30, 24)), S.RouteCyan, false, 1.2f);
            DrawString(font, pt + new Vector2(15, 4), $"{nm.Name} ({nm.ReadyCount}/{nm.MaxCells})", HorizontalAlignment.Left, -1, 10, col);

            if (sel && nm.DriveRoute.Count > nm.RouteIndex)
            {
                Vector2 prevP = pt;
                for (int ri = nm.RouteIndex; ri < nm.DriveRoute.Count; ri++)
                {
                    if (Project(nm.DriveRoute[ri] + Vector3.Up * 1.2f, out Vector2 rp))
                    {
                        DrawLine(prevP, rp, new Color(0.35f, 0.90f, 1.0f, 0.72f), 1.6f, true);
                        prevP = rp;
                    }
                }
            }
        }
        foreach (var j in Vehicles.JltvVehicle.All)
        {
            if (j == null || !IsInstanceValid(j) || j.Destroyed || j.Side != playerSide) continue;
            if (!Project(j.GlobalPosition + Vector3.Up * 3f, out Vector2 pt)) continue;
            _jltvHits.Add((j, pt));
            bool sel = j == ownJltv || (selVehicles != null && ContainsVehicle(selVehicles, j));
            Color col = sel ? S.RouteCyan : S.HealthGood;
            var box = new Rect2(pt - new Vector2(11, 8), new Vector2(22, 16));
            DrawRect(box, new Color(0.04f, 0.10f, 0.08f, 0.88f), true);
            DrawRect(box, col, false, sel ? 2.2f : 1.6f);
            // C2 command flag staff above NATO box
            DrawLine(pt + new Vector2(-11, 8), pt + new Vector2(-11, -16), col, 1.8f);
            DrawString(font, pt + new Vector2(-6, 4), "C2", HorizontalAlignment.Left, -1, 9, col);
            if (sel)
            {
                DrawRect(new Rect2(pt - new Vector2(15, 12), new Vector2(30, 24)), S.RouteCyan, false, 1.2f);
                // 1 km C2 control radius ring projected onto terrain/sea
                DrawWorldRing(j.GlobalPosition, Vehicles.JltvVehicle.CommandRangeMeters, new Color(0.35f, 0.92f, 0.65f, 0.50f), 1.4f, 36);
            }
            DrawString(font, pt + new Vector2(15, 4), $"{j.Name} (C2)", HorizontalAlignment.Left, -1, 10, col);

            if (sel && j.DriveRoute.Count > j.RouteIndex)
            {
                Vector2 prevP = pt;
                for (int ri = j.RouteIndex; ri < j.DriveRoute.Count; ri++)
                {
                    if (Project(j.DriveRoute[ri] + Vector3.Up * 1.2f, out Vector2 rp))
                    {
                        DrawLine(prevP, rp, new Color(0.35f, 0.92f, 0.65f, 0.75f), 1.6f, true);
                        prevP = rp;
                    }
                }
            }
        }
        foreach (var h in Aircraft.Helicopter.All)
        {
            if (h == null || !IsInstanceValid(h) || !h.IsInsideTree() || h.Crashed || h.Side != playerSide || !h.IsAirborne) continue;
            bool sel = h == ownHelo;
            if (h.PatrolBox is Rect2 pb) DrawPatrolBoxRect(pb, h.Name, sel, font);
            if (h.MoveWaypoints.Count > 0) DrawMoveQueue(h.GlobalPosition with { Y = 0f }, h.MoveWaypoints, sel, font);
        }
        if (_draggingPatrol)
        {
            float minX = Mathf.Min(_patrolStart.X, _patrolCurrent.X);
            float maxX = Mathf.Max(_patrolStart.X, _patrolCurrent.X);
            float minZ = Mathf.Min(_patrolStart.Z, _patrolCurrent.Z);
            float maxZ = Mathf.Max(_patrolStart.Z, _patrolCurrent.Z);
            DrawPatrolBoxRect(new Rect2(minX, minZ, Mathf.Max(maxX - minX, 200f), Mathf.Max(maxZ - minZ, 200f)), "NEW PATROL", true, font);
        }

        // 1. Fire mission route preview (RBL or BOL, drawn underneath symbols)
        var bol = GetBolPreview != null ? GetBolPreview() : default;
        if (activeShooter != null && bol.active)
            DrawBolRoute(activeShooter, bol.dir, bol.enableDist, bol.destructRange, GetWaypoints?.Invoke(), font);
        else if (activeShooter != null && missionTrack != null)
            DrawMissionRoute(activeShooter, missionTrack, GetWaypoints?.Invoke(), font);

        // 2. Targeting vector line between Selected Own Unit and Selected Track
        if (activeShooter != null && selTrack != null)
        {
            Vector3 est = TrackFiles.EstimateNow(selTrack);
            if (Project(activeShooter.GlobalPosition, out Vector2 a) && Project(est, out Vector2 b))
            {
                Color vc = S.ColorFor(selTrack.Disposition);
                DrawDashedLine(a, b, new Color(vc.R, vc.G, vc.B, 0.45f), 1.4f, 8f);
                Vector2 mid = (a + b) * 0.5f;
                Vector3 delta = (est - activeShooter.GlobalPosition) with { Y = 0f };
                float km = delta.Length() / 1000f;
                float brg = Mathf.Wrap(Mathf.RadToDeg(Mathf.Atan2(delta.X, -delta.Z)), 0f, 360f);
                DrawString(font, mid + new Vector2(8f, -6f), $"{brg:000}° · {km:0.0} km", HorizontalAlignment.Left, -1, 11, new Color(vc.R, vc.G, vc.B, 0.90f));
            }
        }

        // 3. Own-side ships
        foreach (var sh in Ship.All)
        {
            if (sh == null || !IsInstanceValid(sh) || !sh.IsInsideTree() || sh.Sunk || sh.Side != playerSide) continue;
            if (!Project(sh.GlobalPosition + Vector3.Up * 6f, out Vector2 pt)) continue;
            _shipHits.Add((sh, pt));
            bool selected = sh == ownShip || (selShips != null && ContainsShip(selShips, sh));
            DrawOwnShipSymbol(sh, pt, selected, font);
        }

        // 3b. Own-side aircraft (P-8A Poseidon & MH-60R Seahawks)
        foreach (var ac in Aircraft.Aircraft.All)
        {
            if (ac == null || !IsInstanceValid(ac) || !ac.IsInsideTree() || ac.Side != playerSide) continue;
            if (!Project(ac.GlobalPosition, out Vector2 pt)) continue;
            _aircraftHits.Add((ac, pt));
            bool selected = ac == ownAc;
            DrawOwnAircraftSymbol(ac, pt, selected, font);
        }
        foreach (var nm in Vehicles.NmesisVehicle.All)
        {
            if (nm == null || !IsInstanceValid(nm) || nm.Side != playerSide) continue;
            if (!Project(nm.GlobalPosition + Vector3.Up * 3f, out Vector2 pt)) continue;
            _nmesisHits.Add((nm, pt));
            bool sel = nm == ownNmesis || (selVehicles != null && ContainsVehicle(selVehicles, nm));
            Color col = sel ? S.RouteCyan : S.Friendly;
            var box = new Rect2(pt - new Vector2(11, 8), new Vector2(22, 16));
            DrawRect(box, new Color(0.04f, 0.08f, 0.14f, 0.85f), true);
            DrawRect(box, col, false, sel ? 2.2f : 1.5f);
            DrawPolyline(new[] { pt + new Vector2(-5, 3), pt + new Vector2(0, -4), pt + new Vector2(5, 3) }, col, 1.5f, true);
            if (sel) DrawRect(new Rect2(pt - new Vector2(15, 12), new Vector2(30, 24)), S.RouteCyan, false, 1.2f);
            DrawString(font, pt + new Vector2(15, 4), $"{nm.Name} ({nm.ReadyCount}/{nm.MaxCells})", HorizontalAlignment.Left, -1, 10, col);

            if (sel && nm.DriveRoute.Count > nm.RouteIndex)
            {
                Vector2 prevP = pt;
                for (int ri = nm.RouteIndex; ri < nm.DriveRoute.Count; ri++)
                {
                    if (Project(nm.DriveRoute[ri] + Vector3.Up * 1.2f, out Vector2 rp))
                    {
                        DrawLine(prevP, rp, new Color(0.35f, 0.90f, 1.0f, 0.72f), 1.6f, true);
                        prevP = rp;
                    }
                }
            }
        }
        foreach (var j in Vehicles.JltvVehicle.All)
        {
            if (j == null || !IsInstanceValid(j) || j.Destroyed || j.Side != playerSide) continue;
            if (!Project(j.GlobalPosition + Vector3.Up * 3f, out Vector2 pt)) continue;
            _jltvHits.Add((j, pt));
            bool sel = j == ownJltv || (selVehicles != null && ContainsVehicle(selVehicles, j));
            Color col = sel ? S.RouteCyan : S.HealthGood;
            var box = new Rect2(pt - new Vector2(11, 8), new Vector2(22, 16));
            DrawRect(box, new Color(0.04f, 0.10f, 0.08f, 0.88f), true);
            DrawRect(box, col, false, sel ? 2.2f : 1.6f);
            // C2 command flag staff above NATO box
            DrawLine(pt + new Vector2(-11, 8), pt + new Vector2(-11, -16), col, 1.8f);
            DrawString(font, pt + new Vector2(-6, 4), "C2", HorizontalAlignment.Left, -1, 9, col);
            if (sel)
            {
                DrawRect(new Rect2(pt - new Vector2(15, 12), new Vector2(30, 24)), S.RouteCyan, false, 1.2f);
                // 1 km C2 control radius ring projected onto terrain/sea
                DrawWorldRing(j.GlobalPosition, Vehicles.JltvVehicle.CommandRangeMeters, new Color(0.35f, 0.92f, 0.65f, 0.50f), 1.4f, 36);
            }
            DrawString(font, pt + new Vector2(15, 4), $"{j.Name} (C2)", HorizontalAlignment.Left, -1, 10, col);

            if (sel && j.DriveRoute.Count > j.RouteIndex)
            {
                Vector2 prevP = pt;
                for (int ri = j.RouteIndex; ri < j.DriveRoute.Count; ri++)
                {
                    if (Project(j.DriveRoute[ri] + Vector3.Up * 1.2f, out Vector2 rp))
                    {
                        DrawLine(prevP, rp, new Color(0.35f, 0.92f, 0.65f, 0.75f), 1.6f, true);
                        prevP = rp;
                    }
                }
            }
        }
        foreach (var h in Aircraft.Helicopter.All)
        {
            if (h == null || !IsInstanceValid(h) || !h.IsInsideTree() || h.Crashed || h.Side != playerSide) continue;
            if (h.State == Aircraft.HeloState.InHangar) continue;
            if (!Project(h.GlobalPosition + Vector3.Up * 3f, out Vector2 pt)) continue;
            _heloHits.Add((h, pt));
            DrawOwnHeloSymbol(h, pt, h == ownHelo, font);
        }
        foreach (var tp in Weapons.Torpedo.Torpedo.All)
        {
            if (tp == null || !IsInstanceValid(tp) || tp.Detonated) continue;
            if (!Project(tp.GlobalPosition with { Y = 0f }, out Vector2 pt)) continue;
            Color tc = tp.LaunchSide == playerSide ? S.HealthGood : S.Hostile;
            Vector2[] dia = { pt + new Vector2(0, -6), pt + new Vector2(5, 0), pt + new Vector2(0, 6), pt + new Vector2(-5, 0), pt + new Vector2(0, -6) };
            DrawPolyline(dia, tc, 1.8f, true);
            if (Project((tp.GlobalPosition + tp.Forward * 180f) with { Y = 0f }, out Vector2 leadPt))
                DrawLine(pt, leadPt, tc, 1.4f, true);
            string tag = tp.Settings?.DisplayName?.Contains("54") == true ? "MK54" : "MK48";
            DrawString(font, pt + new Vector2(8, 3), $"{tag} {tp.DepthMeters:0}m", HorizontalAlignment.Left, -1, 9, tc);
        }
        foreach (var sm6 in Weapons.Sm6.Sm6Missile.All)
        {
            if (sm6 == null || !IsInstanceValid(sm6)) continue;
            if (!Project(sm6.GlobalPosition, out Vector2 pt)) continue;
            Color sc = sm6.LaunchSide == playerSide ? S.RouteCyan : S.Hostile;
            DrawPolyline(new[] { pt + new Vector2(0, -6), pt + new Vector2(5, 5), pt + new Vector2(-5, 5), pt + new Vector2(0, -6) }, sc, 1.5f, true);
            DrawString(font, pt + new Vector2(8, 3), $"SM-6 M{sm6.Speed / 340f:0.0}", HorizontalAlignment.Left, -1, 9, sc);
        }

        // 4. Radar tracks held by player's side (fade tracks the selected unit cannot see via own sensor or Link 16)
        foreach (var t in TrackFiles.Of(playerSide))
        {
            Vector3 est = TrackFiles.EstimateNow(t);
            if (!Project(est + Vector3.Up * 6f, out Vector2 pt)) continue;
            _trackHits.Add((t, pt));
            bool selected = t == selTrack;
            bool unitCanSee = TrackFiles.CanUnitSeeTrack(activeShooter, t, out string linkSource);
            DrawTrackSymbol(t, est, pt, selected, unitCanSee, linkSource, font);
        }

        // 5b. Live RMB-drag Ground Formation Ghost Spots (shows exact landing spots & facing direction!)
        if (_draggingGroundForm && _groundFormStartScreen.DistanceTo(_groundFormCurScreen) > 12f && GetGroundFormationPreview != null)
        {
            Vector3 d = (_groundFormCurWorld - _groundFormAnchor) with { Y = 0f };
            float hdg = d.LengthSquared() > 1f ? Mathf.PosMod(Mathf.RadToDeg(Mathf.Atan2(d.X, -d.Z)), 360f) : 0f;
            float rad = Mathf.DegToRad(hdg);
            Vector3 fwd = new(Mathf.Sin(rad), 0f, -Mathf.Cos(rad));

            if (Project(_groundFormAnchor + Vector3.Up * 1.5f, out Vector2 aPt) && Project(_groundFormCurWorld + Vector3.Up * 1.5f, out Vector2 bPt))
                DrawDashedLine(aPt, bPt, S.RouteCyan, 1.8f, 8f);

            var slots = GetGroundFormationPreview(_groundFormAnchor, hdg);
            if (slots != null)
            {
                for (int i = 0; i < slots.Count; i++)
                {
                    var (veh, wp) = slots[i];
                    if (!Project(wp + Vector3.Up * 1.0f, out Vector2 sp)) continue;
                    Color sc = veh is Vehicles.JltvVehicle ? S.HealthGood : S.RouteCyan;
                    DrawCircle(sp, 7f, new Color(sc.R, sc.G, sc.B, 0.25f));
                    DrawArc(sp, 7f, 0f, Mathf.Tau, 16, sc, 2.0f, true);
                    if (Project(wp + fwd * 10f + Vector3.Up * 1.0f, out Vector2 tip))
                        DrawLine(sp, tip, sc, 2.0f, true);
                    DrawString(font, sp + new Vector2(10, 4), $"#{i + 1} {veh.Name}", HorizontalAlignment.Left, -1, 10, sc);
                }
            }
        }

        // 5. Drag-select marquee box
        if (_draggingBox && _boxStart.DistanceTo(_boxCurrent) > 8f)
        {
            Rect2 box = MakeScreenRect(_boxStart, _boxCurrent);
            DrawRect(box, new Color(S.Friendly.R, S.Friendly.G, S.Friendly.B, 0.14f), true);
            DrawRect(box, S.Friendly, false, 1.5f);
        }

        // 6. Mode banners (Patrol Box / Waypoint drag / Waypoint placement)
        if (IsPatrolBoxMode != null && IsPatrolBoxMode())
        {
            Rect2 vp = GetViewportRect();
            string msg = "COMBAT PATROL BOX: LEFT-CLICK & DRAG ON SEA TO DEFINE BOX  ·  RIGHT-CLICK / ESC TO CANCEL";
            Vector2 center = new(vp.Size.X * 0.5f, vp.Size.Y - 42f);
            Rect2 pill = new(center - new Vector2(310f, 14f), new Vector2(620f, 28f));
            DrawRect(pill, S.PanelBgDeep, true);
            DrawRect(pill, S.Friendly, false, 1.5f);
            DrawString(font, new Vector2(pill.Position.X + 16f, pill.Position.Y + 18f), msg, HorizontalAlignment.Left, -1, 11, S.Friendly);
        }
        else if (_dragWp >= 0)
        {
            Rect2 vp = GetViewportRect();
            string msg = $"DRAGGING WP{_dragWp + 1}  ·  RELEASE TO SET  ·  RIGHT-CLICK WP TO DELETE";
            Vector2 center = new(vp.Size.X * 0.5f, vp.Size.Y - 42f);
            Rect2 pill = new(center - new Vector2(220f, 14f), new Vector2(440f, 28f));
            DrawRect(pill, S.PanelBgDeep, true);
            DrawRect(pill, S.RouteCyan, false, 1.5f);
            DrawString(font, new Vector2(pill.Position.X + 18f, pill.Position.Y + 18f), msg, HorizontalAlignment.Left, -1, 11, S.RouteCyan);
        }
        else if (IsWaypointMode != null && IsWaypointMode())
        {
            Rect2 vp = GetViewportRect();
            string msg = "WAYPOINT MODE: LEFT-CLICK SEA TO PLACE  ·  DRAG ANY WP TO ADJUST  ·  RIGHT-CLICK TO EXIT";
            Vector2 center = new(vp.Size.X * 0.5f, vp.Size.Y - 42f);
            Rect2 pill = new(center - new Vector2(290f, 14f), new Vector2(580f, 28f));
            DrawRect(pill, S.PanelBgDeep, true);
            DrawRect(pill, S.RouteCyan, false, 1.5f);
            DrawString(font, new Vector2(pill.Position.X + 16f, pill.Position.Y + 18f), msg, HorizontalAlignment.Left, -1, 11, S.RouteCyan);
        }
    }

    private void DrawOwnShipSymbol(Ship sh, Vector2 pt, bool selected, Font font)
    {
        Color c = S.Friendly;
        Color glow = new(c.R, c.G, c.B, selected ? 0.42f : 0.22f);
        float r = selected ? 13f : 10f;

        // Outer glow halo + crisp NTDS friendly circle (or subsurface bottom U-arc for Submarines!)
        if (sh is Submarine)
        {
            DrawArc(pt, r + 2.5f, 0f, Mathf.Pi, 20, glow, selected ? 4.5f : 3f, true);
            DrawArc(pt, r, 0f, Mathf.Pi, 20, c, selected ? 2.0f : 1.5f, true);
            DrawLine(pt + new Vector2(-r, 0f), pt + new Vector2(-r, -r * 0.45f), c, selected ? 2.0f : 1.5f, true);
            DrawLine(pt + new Vector2(r, 0f), pt + new Vector2(r, -r * 0.45f), c, selected ? 2.0f : 1.5f, true);
            DrawCircle(pt, 2.2f, c);
        }
        else
        {
            DrawArc(pt, r + 2.5f, 0f, Mathf.Tau, 28, glow, selected ? 4.5f : 3f, true);
            DrawArc(pt, r, 0f, Mathf.Tau, 28, c, selected ? 2.0f : 1.5f, true);
            DrawCircle(pt, 2.2f, c);
        }

        // Velocity / heading leader
        Vector3 ahead = sh.GlobalPosition + sh.Forward * Mathf.Max(sh.Speed * 22f, 220f);
        if (Project(ahead + Vector3.Up * 6f, out Vector2 pAhead))
        {
            Vector2 dir = (pAhead - pt).Normalized();
            float len = Mathf.Clamp(pt.DistanceTo(pAhead), 14f, 44f);
            DrawLine(pt + dir * r, pt + dir * (r + len), new Color(c.R, c.G, c.B, 0.85f), 1.5f, true);
        }

        // Corner command bracket when selected as Own Ship
        if (selected)
        {
            float b = r + 7f;
            float tk = 6f;
            DrawCornerBrackets(pt, b, tk, c, 2.0f);
        }

        // Tag
        string tag = sh is Submarine subTag ? $"{sh.Name} · {subTag.CurrentDepthMeters:0}m" : sh.Name;
        DrawString(font, pt + new Vector2(r + 7f, -4f), tag, HorizontalAlignment.Left, -1, 11, selected ? Colors.White : new Color(c.R, c.G, c.B, 0.90f));
        if (selected)
        {
            string subInfo = sh is Submarine sb ? $" · {sb.DepthBandName}" : "";
            DrawString(font, pt + new Vector2(r + 7f, 9f), $"{sh.CurrentHeadingDeg:000}° · {sh.Speed * 1.94384f:0} kn{subInfo}", HorizontalAlignment.Left, -1, 10, S.TextMuted);
        }
    }

    private void DrawTrackSymbol(RadarTrack t, Vector3 est, Vector2 pt, bool selected, bool unitCanSee, string linkSource, Font font)
    {
        Color baseC = S.ColorFor(t.Disposition);
        float alpha = t.State == TrackState.Tentative ? 0.55f + 0.30f * Mathf.Sin(_pulse * 6f)
            : t.State == TrackState.Coasting ? 0.62f
            : 1.0f;
        if (!unitCanSee) alpha *= Sensors.Link.Link16Rules.Load().FadedTrackAlpha;
        Color c = new(baseC.R, baseC.G, baseC.B, alpha);
        Color glow = new(baseC.R, baseC.G, baseC.B, (selected ? 0.45f : 0.24f) * alpha);
        float r = selected ? 14f : 11.5f;
        bool air = t.Category == TrackCategory.Air;

        // Uncertainty ring for coasting, large-error, or low-TQ OTH tracks
        float uncRadius = Mathf.Max(t.Error, !t.VisuallySighted && t.TrackQuality < 12 ? Sensors.Link.Link16Rules.Load().UncertaintyForTq(t.TrackQuality) * 0.5f : 0f);
        if (t.State == TrackState.Coasting || uncRadius > 250f)
        {
            if (Project(est + Vector3.Right * uncRadius + Vector3.Up * 6f, out Vector2 errPt))
            {
                float er = Mathf.Clamp(pt.DistanceTo(errPt), r + 5f, 95f);
                DrawDashedCircle(pt, er, new Color(baseC.R, baseC.G, baseC.B, 0.32f * alpha), 1.2f, 18);
            }
        }

        // Stylized NTDS frame by Affiliation & Category
        if (t.Disposition == TrackDisposition.Hostile)
        {
            if (air)
            {
                // Hostile Air: inverted V / pointed roof arch
                Vector2[] pts = { pt + new Vector2(-r, r * 0.45f), pt + new Vector2(-r, -r * 0.1f), pt + new Vector2(0, -r * 1.15f), pt + new Vector2(r, -r * 0.1f), pt + new Vector2(r, r * 0.45f) };
                DrawPolyline(pts, glow, 4.5f, true);
                DrawPolyline(pts, c, 1.8f, true);
            }
            else
            {
                // Hostile Surface: sharp layered diamond + inner core
                Vector2[] pts = { pt + new Vector2(0, -r), pt + new Vector2(r, 0), pt + new Vector2(0, r), pt + new Vector2(-r, 0), pt + new Vector2(0, -r) };
                DrawColoredPolygon(new[] { pts[0], pts[1], pts[2], pts[3] }, new Color(baseC.R, baseC.G, baseC.B, 0.14f * alpha));
                DrawPolyline(pts, glow, 4.5f, true);
                DrawPolyline(pts, c, 1.8f, true);
            }
        }
        else if (t.Disposition == TrackDisposition.Neutral)
        {
            if (air)
            {
                Vector2[] pts = { pt + new Vector2(-r, r * 0.4f), pt + new Vector2(-r, -r * 0.9f), pt + new Vector2(r, -r * 0.9f), pt + new Vector2(r, r * 0.4f) };
                DrawPolyline(pts, glow, 4.2f, true);
                DrawPolyline(pts, c, 1.8f, true);
            }
            else
            {
                float ch = r * 0.25f;
                Vector2[] pts =
                {
                    pt + new Vector2(-r + ch, -r), pt + new Vector2(r - ch, -r),
                    pt + new Vector2(r, -r + ch), pt + new Vector2(r, r - ch),
                    pt + new Vector2(r - ch, r), pt + new Vector2(-r + ch, r),
                    pt + new Vector2(-r, r - ch), pt + new Vector2(-r, -r + ch),
                    pt + new Vector2(-r + ch, -r),
                };
                DrawColoredPolygon(pts[..8], new Color(baseC.R, baseC.G, baseC.B, 0.12f * alpha));
                DrawPolyline(pts, glow, 4.2f, true);
                DrawPolyline(pts, c, 1.7f, true);
            }
        }
        else if (t.Disposition == TrackDisposition.Friendly)
        {
            if (air)
            {
                DrawArc(pt, r, Mathf.Pi, Mathf.Tau, 18, glow, 4.2f, true);
                DrawArc(pt, r, Mathf.Pi, Mathf.Tau, 18, c, 1.8f, true);
                DrawLine(pt + new Vector2(-r, 0), pt + new Vector2(-r, r * 0.45f), c, 1.8f);
                DrawLine(pt + new Vector2(r, 0), pt + new Vector2(r, r * 0.45f), c, 1.8f);
            }
            else
            {
                DrawArc(pt, r, 0f, Mathf.Tau, 24, glow, 4.2f, true);
                DrawArc(pt, r, 0f, Mathf.Tau, 24, c, 1.8f, true);
            }
        }
        else
        {
            // Unknown: stylized NTDS clover/trefoil lobes (surface = 4-lobe quatrefoil frame, air = top clover arch)
            if (air)
            {
                DrawArc(pt + new Vector2(0, -r * 0.45f), r * 0.58f, Mathf.Pi * 0.9f, Mathf.Tau * 1.05f, 16, glow, 4.2f, true);
                DrawArc(pt + new Vector2(0, -r * 0.45f), r * 0.58f, Mathf.Pi * 0.9f, Mathf.Tau * 1.05f, 16, c, 1.8f, true);
                DrawArc(pt + new Vector2(-r * 0.52f, 0), r * 0.48f, Mathf.Pi * 0.65f, Mathf.Pi * 1.6f, 12, c, 1.8f, true);
                DrawArc(pt + new Vector2(r * 0.52f, 0), r * 0.48f, -Mathf.Pi * 0.6f, Mathf.Pi * 0.35f, 12, c, 1.8f, true);
            }
            else
            {
                // Sleek bracketed quatrefoil
                float lr = r * 0.56f;
                float off = r * 0.52f;
                Vector2[] dirs = { new(0, -off), new(off, 0), new(0, off), new(-off, 0) };
                float[] starts = { Mathf.Pi * 1.15f, -Mathf.Pi * 0.35f, Mathf.Pi * 0.15f, Mathf.Pi * 0.65f };
                for (int i = 0; i < 4; i++)
                {
                    DrawArc(pt + dirs[i], lr, starts[i], starts[i] + Mathf.Pi * 0.7f, 10, glow, 4.2f, true);
                    DrawArc(pt + dirs[i], lr, starts[i], starts[i] + Mathf.Pi * 0.7f, 10, c, 1.8f, true);
                }
            }
        }

        // Center pip
        DrawCircle(pt, 2.2f, c);

        // Velocity leader from track's estimated velocity
        float speed = new Vector2(t.Velocity.X, t.Velocity.Z).Length();
        if (speed > 1.5f)
        {
            Vector3 ahead = est + t.Velocity * 25f;
            if (Project(ahead + Vector3.Up * 6f, out Vector2 pAhead))
            {
                Vector2 dir = (pAhead - pt).Normalized();
                float len = Mathf.Clamp(pt.DistanceTo(pAhead), 12f, 44f);
                DrawLine(pt + dir * r, pt + dir * (r + len), c, 1.5f, true);
            }
        }

        // Selected target reticle
        if (selected)
            DrawCornerBrackets(pt, r + 7f, 6f, Colors.White, 2.0f);

        // Track ID & status tag (show [EMIT], [L16], [NO LINK], and Link 16 TQ)
        string stateTag = t.State == TrackState.Tentative ? " ?" : t.State == TrackState.Coasting ? " CST" : "";
        string emitTag = t.Echo?.Body is Weapons.Missile em && em.EmittingRadar ? " [EMIT]" : "";
        string linkTag = !unitCanSee ? " [NO LINK]" : linkSource.StartsWith("LINK 16") ? " [L16]" : "";
        Color titleC = selected ? new Color(1f, 1f, 1f, unitCanSee ? 1f : Mathf.Max(alpha * 2f, 0.45f)) : c;
        DrawString(font, pt + new Vector2(r + 7f, -4f), $"{t.Name}{stateTag}{emitTag}{linkTag}", HorizontalAlignment.Left, -1, 11, titleC);
        string sub = t.Category == TrackCategory.Unknown ? $"TQ{t.TrackQuality:00} · Q:{t.Quality * 100f:0}%"
            : $"TQ{t.TrackQuality:00} · {t.Category.ToString().ToUpper()[..3]}/{t.Size.ToString().ToUpper()[..3]} · {speed * 1.94384f:0}kn";
        DrawString(font, pt + new Vector2(r + 7f, 9f), sub, HorizontalAlignment.Left, -1, 10, new Color(S.TextMuted.R, S.TextMuted.G, S.TextMuted.B, alpha));
    }

    private void DrawOwnAircraftSymbol(Aircraft.Aircraft ac, Vector2 pt, bool selected, Font font)
    {
        Color c = S.Friendly;
        Color glow = new(c.R, c.G, c.B, selected ? 0.45f : 0.25f);
        float r = selected ? 14f : 11.5f;

        // Friendly Air NTDS half-arch frame
        DrawArc(pt, r + 2.5f, Mathf.Pi, Mathf.Tau, 18, glow, selected ? 4.5f : 3.2f, true);
        DrawArc(pt, r, Mathf.Pi, Mathf.Tau, 18, c, selected ? 2.1f : 1.7f, true);
        DrawLine(pt + new Vector2(-r, 0), pt + new Vector2(-r, r * 0.55f), c, selected ? 2.1f : 1.7f);
        DrawLine(pt + new Vector2(r, 0), pt + new Vector2(r, r * 0.55f), c, selected ? 2.1f : 1.7f);
        DrawCircle(pt, 2.4f, c);

        // Altitude drop-line to sea surface directly below
        if (Project(ac.GlobalPosition with { Y = 0f }, out Vector2 seaPt) && pt.DistanceTo(seaPt) > 6f)
            DrawDashedLine(pt, seaPt, new Color(c.R, c.G, c.B, 0.30f), 1.0f, 5f);

        // Velocity leader
        Vector3 ahead = ac.GlobalPosition + ac.Forward * 1800f;
        if (Project(ahead, out Vector2 pAhead))
        {
            Vector2 dir = (pAhead - pt).Normalized();
            float len = Mathf.Clamp(pt.DistanceTo(pAhead), 16f, 48f);
            DrawLine(pt + dir * r, pt + dir * (r + len), new Color(c.R, c.G, c.B, 0.90f), 1.6f, true);
        }

        if (selected)
            DrawCornerBrackets(pt, r + 7f, 6f, c, 2.0f);

        string tag = ac.PendingFire != null ? $"{ac.Name} [FIRE]" : ac.Name;
        DrawString(font, pt + new Vector2(r + 7f, -4f), tag, HorizontalAlignment.Left, -1, 11, selected ? Colors.White : new Color(c.R, c.G, c.B, 0.92f));
        string sub = $"{ac.HeadingDeg:000}° · {ac.Speed * 1.94384f:0}kn · {ac.GlobalPosition.Y:0}m";
        DrawString(font, pt + new Vector2(r + 7f, 9f), sub, HorizontalAlignment.Left, -1, 10, S.TextMuted);
    }

    private void DrawOwnHeloSymbol(Aircraft.Helicopter h, Vector2 pt, bool selected, Font font)
    {
        Color c = h.RecoveryWindDanger ? S.Hostile : S.RouteCyan;
        float r = selected ? 12.5f : 10f;
        DrawArc(pt, r, Mathf.Pi, Mathf.Tau, 16, c, selected ? 2.0f : 1.5f, true);
        DrawLine(pt + new Vector2(-r, 0), pt + new Vector2(-r, r * 0.45f), c, 1.6f);
        DrawLine(pt + new Vector2(r, 0), pt + new Vector2(r, r * 0.45f), c, 1.6f);
        // Rotary-wing bowtie inside NTDS air frame
        DrawLine(pt + new Vector2(-5f, -3f), pt + new Vector2(5f, 3f), c, 1.4f);
        DrawLine(pt + new Vector2(-5f, 3f), pt + new Vector2(5f, -3f), c, 1.4f);
        if (h.IsAirborne && Project(h.GlobalPosition with { Y = 0f }, out Vector2 seaPt) && pt.DistanceTo(seaPt) > 6f)
            DrawDashedLine(pt, seaPt, new Color(c.R, c.G, c.B, 0.30f), 1.0f, 5f);
        if (selected) DrawCornerBrackets(pt, r + 6f, 5f, c, 2.0f);
        DrawString(font, pt + new Vector2(r + 6f, -4f), h.Name, HorizontalAlignment.Left, -1, 10, selected ? Colors.White : c);
        DrawString(font, pt + new Vector2(r + 6f, 8f), $"{h.Speed * 1.94384f:0}kn · {h.GlobalPosition.Y:0}m · {h.FuelFraction * 100f:0}%", HorizontalAlignment.Left, -1, 9, S.TextMuted);
    }

    private void DrawPatrolBoxRect(Rect2 box, string label, bool selected, Font font)
    {
        Vector3[] c3 =
        {
            new(box.Position.X, 4f, box.Position.Y),
            new(box.End.X, 4f, box.Position.Y),
            new(box.End.X, 4f, box.End.Y),
            new(box.Position.X, 4f, box.End.Y),
        };
        var pts = new Vector2[4];
        for (int i = 0; i < 4; i++)
            if (!Project(c3[i], out pts[i])) return;

        Color c = selected ? S.Friendly : new Color(S.Friendly.R, S.Friendly.G, S.Friendly.B, 0.42f);
        DrawColoredPolygon(pts, new Color(c.R, c.G, c.B, selected ? 0.08f : 0.035f));
        for (int i = 0; i < 4; i++)
            DrawDashedLine(pts[i], pts[(i + 1) % 4], c, selected ? 1.8f : 1.2f, 10f);
        DrawString(font, pts[0] + new Vector2(6f, 14f), $"PATROL · {label} ({box.Size.X / 1000f:0.0}×{box.Size.Y / 1000f:0.0} km)", HorizontalAlignment.Left, -1, 10, c);
    }

    private void DrawMoveQueue(Vector3 unitPos, IReadOnlyList<Vector3> queue, bool selected, Font font)
    {
        if (queue == null || queue.Count == 0) return;
        Color c = selected ? S.RouteCyan : new Color(S.RouteCyan.R, S.RouteCyan.G, S.RouteCyan.B, 0.40f);
        Vector3 prev = unitPos with { Y = 0f };
        float totalKm = 0f;
        for (int i = 0; i < queue.Count; i++)
        {
            Vector3 next = queue[i] with { Y = 0f };
            totalKm += prev.DistanceTo(next) / 1000f;
            bool hasA = Project(prev + Vector3.Up * 4f, out Vector2 a);
            bool hasB = Project(next + Vector3.Up * 4f, out Vector2 b);
            if (hasA && hasB)
                DrawDashedLine(a, b, c, selected ? 1.6f : 1.1f, 8f);
            if (hasB)
            {
                bool last = i == queue.Count - 1;
                DrawArc(b, last ? 5.5f : 4.2f, 0f, Mathf.Tau, 16, c, 1.5f, true);
                if (!last) DrawCircle(b, 2.0f, c);
                if (selected)
                {
                    string tag = queue.Count == 1 ? $"MOVE {totalKm:0.0} km"
                        : last ? $"M{i + 1} · {totalKm:0.0} km"
                        : $"M{i + 1}";
                    DrawString(font, b + new Vector2(8f, 4f), tag, HorizontalAlignment.Left, -1, 10, c);
                }
            }
            prev = next;
        }
    }

    private void DrawMissionRoute(Node3D ownUnit, RadarTrack track, IReadOnlyList<Vector3> waypoints, Font font)
    {
        var pts3d = new List<Vector3> { ownUnit.GlobalPosition with { Y = 0f } };
        if (waypoints != null) pts3d.AddRange(waypoints);
        Vector3 est = TrackFiles.EstimateNow(track);
        Vector3 ip = Weapons.NsmGuidance.PredictIntercept(pts3d[^1], est, track.Velocity, RouteAnalyzer.CruiseSpeed);
        pts3d.Add(ip);

        var issues = GetRouteIssues?.Invoke();

        for (int i = 0; i < pts3d.Count - 1; i++)
        {
            if (Project(pts3d[i] + Vector3.Up * 6f, out Vector2 a) && Project(pts3d[i + 1] + Vector3.Up * 6f, out Vector2 b))
            {
                Color legC = LegColorFor(issues, i, S.RouteCyan, out string warnTag);
                DrawLine(a, b, new Color(legC.R, legC.G, legC.B, 0.28f), 4.8f, true);
                DrawDashedLine(a, b, legC, 1.9f, 10f);
                float km = new Vector2(pts3d[i + 1].X - pts3d[i].X, pts3d[i + 1].Z - pts3d[i].Z).Length() / 1000f;
                string label = string.IsNullOrEmpty(warnTag) ? $"{km:0.0} km" : $"{km:0.0} km  ⚠ {warnTag}";
                DrawString(font, (a + b) * 0.5f + new Vector2(6f, -6f), label, HorizontalAlignment.Left, -1, 10, legC);
            }
        }

        DrawWaypointHandles(waypoints, issues, font);

        // Predicted intercept X marker
        if (Project(ip + Vector3.Up * 6f, out Vector2 ip2))
        {
            const float x = 6f;
            DrawLine(ip2 + new Vector2(-x, -x), ip2 + new Vector2(x, x), S.Hostile, 1.8f, true);
            DrawLine(ip2 + new Vector2(x, -x), ip2 + new Vector2(-x, x), S.Hostile, 1.8f, true);
            DrawString(font, ip2 + new Vector2(9f, 4f), "IP", HorizontalAlignment.Left, -1, 10, S.Hostile);
        }
    }

    private void DrawBolRoute(Node3D ownUnit, Vector3 dir, float enableDist, float destructRange, IReadOnlyList<Vector3> waypoints, Font font)
    {
        var pts3d = new List<Vector3> { ownUnit.GlobalPosition with { Y = 0f } };
        if (waypoints != null)
            foreach (var wp in waypoints) pts3d.Add(wp with { Y = 0f });
        float wpLen = FireMissionPlanner.ComputeWaypointChainLength(ownUnit.GlobalPosition, waypoints);
        Vector3 last = pts3d[^1];
        float remEnable = Mathf.Max(enableDist - wpLen, 0f);
        float remDestruct = Mathf.Max(destructRange - wpLen, 1000f);
        Vector3 enablePt = last + dir * remEnable;
        Vector3 endPt = last + dir * remDestruct;

        var issues = GetRouteIssues?.Invoke();

        // Draw waypoint legs
        for (int i = 0; i < pts3d.Count - 1; i++)
        {
            if (Project(pts3d[i] + Vector3.Up * 6f, out Vector2 a) && Project(pts3d[i + 1] + Vector3.Up * 6f, out Vector2 b))
            {
                Color legC = LegColorFor(issues, i, S.RouteCyan, out string warnTag);
                DrawLine(a, b, new Color(legC.R, legC.G, legC.B, 0.25f), 4.5f, true);
                DrawDashedLine(a, b, legC, 1.8f, 10f);
                if (!string.IsNullOrEmpty(warnTag))
                    DrawString(font, (a + b) * 0.5f + new Vector2(6f, -6f), $"⚠ {warnTag}", HorizontalAlignment.Left, -1, 10, legC);
            }
        }

        // Blind leg to seeker enable, then active amber corridor to destruct range
        int finalLeg = pts3d.Count - 1;
        Color finalC = LegColorFor(issues, finalLeg, S.Unknown, out string finalWarn);
        if (remEnable > 50f && Project(last + Vector3.Up * 6f, out Vector2 s1) && Project(enablePt + Vector3.Up * 6f, out Vector2 s2))
            DrawDashedLine(s1, s2, finalC == S.Unknown ? S.RouteCyan : finalC, 1.6f, 8f);
        if (Project(enablePt + Vector3.Up * 6f, out Vector2 e1) && Project(endPt + Vector3.Up * 6f, out Vector2 e2))
        {
            DrawLine(e1, e2, new Color(finalC.R, finalC.G, finalC.B, 0.28f), 5f, true);
            DrawDashedLine(e1, e2, finalC, 2f, 10f);
            DrawString(font, e1 + new Vector2(8f, -6f), "SEEKER ON", HorizontalAlignment.Left, -1, 10, finalC);
            DrawString(font, e2 + new Vector2(8f, 4f), string.IsNullOrEmpty(finalWarn) ? "DESTRUCT" : $"DESTRUCT ⚠ {finalWarn}", HorizontalAlignment.Left, -1, 10, S.Hostile);
        }

        DrawWaypointHandles(waypoints, issues, font);
    }

    private void DrawWaypointHandles(IReadOnlyList<Vector3> waypoints, IReadOnlyList<RouteIssue> issues, Font font)
    {
        if (waypoints == null) return;
        for (int i = 0; i < waypoints.Count; i++)
        {
            if (!Project(waypoints[i] + Vector3.Up * 6f, out Vector2 wp)) continue;
            _wpHits.Add((i, wp));
            bool hot = i == _dragWp || i == _hoverWp;
            Color wc = WpColorFor(issues, i, S.RouteCyan, out string wpWarn);
            float r = hot ? 9.5f : 7.5f;
            Vector2[] d = { wp + new Vector2(0, -r), wp + new Vector2(r, 0), wp + new Vector2(0, r), wp + new Vector2(-r, 0), wp + new Vector2(0, -r) };
            DrawColoredPolygon(d[..4], new Color(wc.R, wc.G, wc.B, hot ? 0.45f : 0.25f));
            DrawPolyline(d, hot ? Colors.White : wc, hot ? 2.2f : 1.8f, true);
            if (hot)
                DrawArc(wp, r + 5f, 0f, Mathf.Tau, 20, new Color(wc.R, wc.G, wc.B, 0.7f), 1.4f, true);
            string tag = string.IsNullOrEmpty(wpWarn) ? $"WP{i + 1}" : $"WP{i + 1} ⚠ {wpWarn}";
            DrawString(font, wp + new Vector2(11f, 4f), tag, HorizontalAlignment.Left, -1, 10, hot ? Colors.White : wc);
        }
    }

    private static Color LegColorFor(IReadOnlyList<RouteIssue> issues, int leg, Color fallback, out string tag)
    {
        tag = "";
        if (issues == null) return fallback;
        RouteIssueSeverity worst = RouteIssueSeverity.None;
        foreach (var iss in issues)
        {
            if (iss.LegIndex != leg || iss.WaypointIndex >= 0) continue;
            if (iss.Severity > worst) { worst = iss.Severity; tag = iss.ShortTag; }
        }
        return worst == RouteIssueSeverity.Danger ? S.Hostile : worst == RouteIssueSeverity.Caution ? S.Unknown : fallback;
    }

    private static Color WpColorFor(IReadOnlyList<RouteIssue> issues, int wpIndex, Color fallback, out string tag)
    {
        tag = "";
        if (issues == null) return fallback;
        RouteIssueSeverity worst = RouteIssueSeverity.None;
        foreach (var iss in issues)
        {
            if (iss.WaypointIndex != wpIndex) continue;
            if (iss.Severity > worst) { worst = iss.Severity; tag = iss.ShortTag; }
        }
        return worst == RouteIssueSeverity.Danger ? S.Hostile : worst == RouteIssueSeverity.Caution ? S.Unknown : fallback;
    }

    private void DrawCornerBrackets(Vector2 pt, float b, float tk, Color c, float w)
    {
        // Top-left
        DrawLine(pt + new Vector2(-b, -b), pt + new Vector2(-b + tk, -b), c, w);
        DrawLine(pt + new Vector2(-b, -b), pt + new Vector2(-b, -b + tk), c, w);
        // Top-right
        DrawLine(pt + new Vector2(b, -b), pt + new Vector2(b - tk, -b), c, w);
        DrawLine(pt + new Vector2(b, -b), pt + new Vector2(b, -b + tk), c, w);
        // Bottom-left
        DrawLine(pt + new Vector2(-b, b), pt + new Vector2(-b + tk, b), c, w);
        DrawLine(pt + new Vector2(-b, b), pt + new Vector2(-b, b - tk), c, w);
        // Bottom-right
        DrawLine(pt + new Vector2(b, b), pt + new Vector2(b - tk, b), c, w);
        DrawLine(pt + new Vector2(b, b), pt + new Vector2(b, b - tk), c, w);
    }

    private static bool ContainsShip(IReadOnlyList<Ship> list, Ship target)
    {
        for (int i = 0; i < list.Count; i++)
            if (list[i] == target) return true;
        return false;
    }

    private static bool ContainsVehicle(IReadOnlyList<Vehicles.GroundVehicleBase> list, Vehicles.GroundVehicleBase target)
    {
        for (int i = 0; i < list.Count; i++)
            if (list[i] == target) return true;
        return false;
    }

    private void DrawDashedCircle(Vector2 center, float radius, Color c, float width, int dashes)
    {
        float step = Mathf.Tau / dashes;
        for (int i = 0; i < dashes; i++)
            DrawArc(center, radius, i * step, i * step + step * 0.55f, 4, c, width, true);
    }

    private void DrawWorldRing(Vector3 center, float radiusM, Color col, float width, int segs)
    {
        Vector2? prev = null;
        for (int i = 0; i <= segs; i++)
        {
            float a = (i / (float)segs) * Mathf.Tau;
            Vector3 wp = new(center.X + Mathf.Cos(a) * radiusM, center.Y + 2f, center.Z + Mathf.Sin(a) * radiusM);
            float gh = World.TerrainWorld.SampleGroundHeight(new Vector2(wp.X, wp.Z));
            wp.Y = Mathf.Max(gh + 2f, 2f);
            if (Project(wp, out Vector2 sp))
            {
                if (prev.HasValue && i % 2 == 1) DrawLine(prev.Value, sp, col, width, true);
                prev = sp;
            }
            else prev = null;
        }
    }

    /// <summary>Ray-marches against island terrain heightmap so ground vehicle clicks hit the exact 3D spot under the cursor.</summary>
    private bool ScreenToGroundOrSea(Vector2 screen, out Vector3 worldPt)
    {
        worldPt = Vector3.Zero;
        if (Camera == null || !IsInstanceValid(Camera)) return false;
        Vector3 o = Camera.ProjectRayOrigin(screen);
        Vector3 d = Camera.ProjectRayNormal(screen);
        if (d.Y >= -0.001f) return false;

        float maxT = Mathf.Clamp(-o.Y / d.Y + 400f, 50f, 26000f);
        float step = Mathf.Clamp(maxT / 260f, 3f, 25f);
        float prevT = 2f;
        for (float t = step; t <= maxT; t += step)
        {
            Vector3 p = o + d * t;
            float gh = World.TerrainWorld.SampleGroundHeight(new Vector2(p.X, p.Z));
            if (gh > 0.1f && p.Y <= gh)
            {
                float lo = prevT, hi = t;
                for (int b = 0; b < 7; b++)
                {
                    float mid = 0.5f * (lo + hi);
                    Vector3 mp = o + d * mid;
                    float mgh = World.TerrainWorld.SampleGroundHeight(new Vector2(mp.X, mp.Z));
                    if (mgh > 0.1f && mp.Y <= mgh) hi = mid;
                    else lo = mid;
                }
                Vector3 hit = o + d * hi;
                float hgh = World.TerrainWorld.SampleGroundHeight(new Vector2(hit.X, hit.Z));
                worldPt = new Vector3(hit.X, Mathf.Max(hgh, 0f), hit.Z);
                return true;
            }
            prevT = t;
        }
        return ScreenToSea(screen, out worldPt);
    }
}
