using System;
using System.Collections.Generic;
using Godot;
using NavalWargame.Aircraft;
using NavalWargame.Aircraft.Ato;
using NavalWargame.Aircraft.Bvr;
using NavalWargame.Sensors.Esm;
using NavalWargame.Sensors.Radar;
using NavalWargame.Sensors.Satvul;
using NavalWargame.Sensors.Sonar;
using NavalWargame.Sensors.Tma;
using NavalWargame.Ships;
using NavalWargame.Ships.Orders;
using NavalWargame.Ships.Vision;
using NavalWargame.Weapons.Aam;
using NavalWargame.Weapons.Doctrine;
using NavalWargame.Weapons.Mines;
using NavalWargame.Weapons.Nulka;
using NavalWargame.Weapons.Sm6;
using NavalWargame.Weapons.Strike;
using NavalWargame.World.Theater;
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
    public NtdsDisplaySettings Display = new();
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
    public Func<bool> IsMk54TargetMode;
    public Func<(bool active, SonobuoyPattern pattern, SonobuoyType type, bool deep)> GetSonobuoyPlacementMode;
    public Func<(bool active, AtoMissionKind kind)> GetOrbitPlacementMode;
    public Func<IReadOnlyList<Vector3>> GetWaypoints;
    public Func<RadarTrack> GetMissionTrack;
    public Func<(bool active, Vector3 dir, float enableDist, float destructRange)> GetBolPreview;
    public Func<IReadOnlyList<RouteIssue>> GetRouteIssues;
    public Func<(Dev.Analysis.AarReplayData.AarFrame frame, bool godView)> GetAarReplayFrame;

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
    public event Action<List<Vector3>> SonobuoyPatternDefined;
    public event Action<AtoMissionKind, Vector3, Vector3> OrbitRacetrackDefined;
    public event Action<int, Vector3> WaypointDragged;
    public event Action<int> WaypointRemoved;
    public event Action RightClicked;
    public event Action<Vector2> MapClicked;

    private const float PickRadiusPx = 24f;
    private const float WpPickRadiusPx = 18f;
    private float _pulse;
    private int _dragWp = -1;
    private int _hoverWp = -1;
    private bool _draggingPatrol;
    private Vector3 _patrolStart, _patrolCurrent;
    private bool _draggingOrbit;
    private Vector3 _orbitStart, _orbitCurrent;
    private bool _draggingBuoy;
    private Vector3 _buoyStart, _buoyCurrent, _buoyHover;
    private bool _hasBuoyHover;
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
    private readonly List<(Vehicles.GroundVehicleBase v, Vector2 screen)> _auxVehicleHits = new();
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
            if (_draggingBuoy)
            {
                if (ScreenToSea(mm.Position, out Vector3 seaPt))
                    _buoyCurrent = seaPt;
                GetViewport().SetInputAsHandled();
                return;
            }
            if (GetSonobuoyPlacementMode != null && GetSonobuoyPlacementMode().active)
            {
                _hasBuoyHover = ScreenToSea(mm.Position, out _buoyHover);
            }
            if (_draggingOrbit)
            {
                _draggingOrbit = false;
                RightClicked?.Invoke();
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
            if (_draggingOrbit)
            {
                if (ScreenToSea(mm.Position, out Vector3 curPt)) _orbitCurrent = curPt;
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
                    foreach (var (av, pt) in _auxVehicleHits)
                        if (box.HasPoint(pt) && av != null && IsInstanceValid(av) && !av.Destroyed)
                            hitVehicles.Add(av);
                    if (hitShips.Count > 0)
                        ShipsBoxSelected?.Invoke(hitShips);
                    else if (hitVehicles.Count > 0)
                        VehiclesBoxSelected?.Invoke(hitVehicles);
                    GetViewport().SetInputAsHandled();
                }
                else
                {
                    MapClicked?.Invoke(mb.Position);
                }
                return;
            }
            if (mb.ButtonIndex == MouseButton.Left && _draggingBuoy)
            {
                _draggingBuoy = false;
                if (ScreenToSea(mb.Position, out Vector3 endPt))
                    _buoyCurrent = endPt;
                var bm = GetSonobuoyPlacementMode != null ? GetSonobuoyPlacementMode() : (active: false, pattern: SonobuoyPattern.Single, type: SonobuoyType.Difar, deep: true);
                var pts = ComputeDraggedBuoyPoints(bm.pattern, _buoyStart, _buoyCurrent);
                SonobuoyPatternDefined?.Invoke(pts);
                GetViewport().SetInputAsHandled();
                return;
            }
            if (mb.ButtonIndex == MouseButton.Left && _draggingOrbit)
            {
                _draggingOrbit = false;
                if (ScreenToSea(mb.Position, out Vector3 endPt))
                    _orbitCurrent = endPt;
                if (GetOrbitPlacementMode != null)
                    OrbitRacetrackDefined?.Invoke(GetOrbitPlacementMode().kind, _orbitStart, _orbitCurrent);
                GetViewport().SetInputAsHandled();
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
            if (_draggingBuoy)
            {
                _draggingBuoy = false;
                RightClicked?.Invoke();
                GetViewport().SetInputAsHandled();
                return;
            }
            if (_draggingOrbit)
            {
                _draggingOrbit = false;
                RightClicked?.Invoke();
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
            bool inMode = (IsWaypointMode != null && IsWaypointMode())
                || (IsPatrolBoxMode != null && IsPatrolBoxMode())
                || (IsMk54TargetMode != null && IsMk54TargetMode())
                || (GetSonobuoyPlacementMode != null && GetSonobuoyPlacementMode().active)
                || (GetOrbitPlacementMode != null && GetOrbitPlacementMode().active);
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

        // Sonobuoy pattern placement mode: click (Single) or click-and-drag (Barrier / Box4) on sea
        if (GetSonobuoyPlacementMode != null)
        {
            var bm = GetSonobuoyPlacementMode();
            if (bm.active)
            {
                if (ScreenToSea(click, out Vector3 startPt))
                {
                    if (bm.pattern == SonobuoyPattern.Single)
                    {
                        SonobuoyPatternDefined?.Invoke(new List<Vector3> { startPt with { Y = 0f } });
                    }
                    else
                    {
                        _draggingBuoy = true;
                        _buoyStart = startPt;
                        _buoyCurrent = startPt;
                    }
                    GetViewport().SetInputAsHandled();
                }
                return;
            }
        }

        // ATO standing orbit racetrack placement mode: left-click & drag on sea
        if (GetOrbitPlacementMode != null && GetOrbitPlacementMode().active)
        {
            if (ScreenToSea(click, out Vector3 startPt))
            {
                _draggingOrbit = true;
                _orbitStart = startPt;
                _orbitCurrent = startPt;
                GetViewport().SetInputAsHandled();
            }
            return;
        }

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

        Vehicles.GroundVehicleBase bestAux = null;
        float bestAuxD = PickRadiusPx + 6f;
        foreach (var (av, pt) in _auxVehicleHits)
        {
            float d = click.DistanceTo(pt);
            if (d < bestAuxD) { bestAuxD = d; bestAux = av; }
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
        else if (bestAux != null && (bestTrack == null || bestAuxD < bestTrackD) && (bestHelo == null || bestAuxD <= bestHeloD) && (bestShip == null || bestAuxD < bestShipD))
        {
            if (mb.ShiftPressed) OwnVehicleShiftClicked?.Invoke(bestAux);
            else VehiclesBoxSelected?.Invoke(new List<Vehicles.GroundVehicleBase> { bestAux });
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

    private void DrawCwcDefenseZones(Font font, int playerSide)
    {
        var cwc = Weapons.Doctrine.WarfareCommanderState.ForSide(playerSide);
        Vector3? anchorOpt = cwc.GetDefenseAnchor();

        if (cwc.ShowDefenseZonesOnMap && anchorOpt is Vector3 anchor)
        {
            DrawDefenseRing(anchor, cwc.VitalAreaNm * Weapons.Doctrine.WarfareCommanderState.NmToMeters,
                new Color(S.Hostile.R, S.Hostile.G, S.Hostile.B, 0.55f), $"VA {cwc.VitalAreaNm:0} NM", font);
            DrawDefenseRing(anchor, cwc.CieaNm * Weapons.Doctrine.WarfareCommanderState.NmToMeters,
                new Color(S.Unknown.R, S.Unknown.G, S.Unknown.B, 0.45f), $"CIEA {cwc.CieaNm:0} NM", font);
            DrawDefenseRing(anchor, cwc.SurveillanceAreaNm * Weapons.Doctrine.WarfareCommanderState.NmToMeters,
                new Color(S.RouteCyan.R, S.RouteCyan.G, S.RouteCyan.B, 0.35f), $"SA {cwc.SurveillanceAreaNm:0} NM", font);
        }

        if (cwc.ShowSeaZonesOnMap && anchorOpt is Vector3 seaAnchor)
        {
            DrawDefenseRing(seaAnchor, cwc.AswScreenNm * Weapons.Doctrine.WarfareCommanderState.NmToMeters,
                new Color(S.Neutral.R, S.Neutral.G, S.Neutral.B, 0.50f), $"ASW SCREEN {cwc.AswScreenNm:0} NM", font);
            DrawDefenseRing(seaAnchor, cwc.SurfaceExclusionNm * Weapons.Doctrine.WarfareCommanderState.NmToMeters,
                new Color(1.0f, 0.55f, 0.18f, 0.45f), $"SEZ {cwc.SurfaceExclusionNm:0} NM", font);
        }

        if (cwc.ScarZone is Rect2 scar)
            DrawScarZoneBox(scar, cwc.ScarAssignedAircraft.Count, font);
    }

    private void DrawScarZoneBox(Rect2 rect, int assignedCount, Font font)
    {
        if (Camera == null || !IsInstanceValid(Camera)) return;
        Vector3[] corners =
        {
            new(rect.Position.X, 4f, rect.Position.Y),
            new(rect.End.X, 4f, rect.Position.Y),
            new(rect.End.X, 4f, rect.End.Y),
            new(rect.Position.X, 4f, rect.End.Y),
        };
        Color border = new(S.Hostile.R, S.Hostile.G, S.Hostile.B, 0.80f);
        for (int i = 0; i < 4; i++)
        {
            Vector3 a = corners[i];
            Vector3 b = corners[(i + 1) % 4];
            if (!Camera.IsPositionBehind(a) && !Camera.IsPositionBehind(b))
                DrawLine(Camera.UnprojectPosition(a), Camera.UnprojectPosition(b), border, 2.0f, true);
        }
        Vector3 center = new((rect.Position.X + rect.End.X) * 0.5f, 4f, rect.Position.Y);
        if (Project(center, out Vector2 lblPt))
        {
            string lbl = assignedCount > 0 ? $"SCAR ZONE ({assignedCount} AC)" : "SCAR ZONE";
            DrawString(font, lblPt + new Vector2(-36f, -6f), lbl, HorizontalAlignment.Left, -1, 11, border);
        }
    }

    private void DrawDefenseRing(Vector3 center, float radiusM, Color color, string label, Font font)
    {
        if (radiusM <= 100f || Camera == null || !IsInstanceValid(Camera)) return;
        const int segs = 72;
        bool hasPrev = false;
        Vector2 prev = Vector2.Zero;
        for (int i = 0; i <= segs; i++)
        {
            float ang = (i / (float)segs) * Mathf.Tau;
            Vector3 wp = new(center.X + Mathf.Sin(ang) * radiusM, 2f, center.Z - Mathf.Cos(ang) * radiusM);
            if (!Camera.IsPositionBehind(wp))
            {
                Vector2 sp = Camera.UnprojectPosition(wp);
                if (hasPrev && i % 2 == 1)
                    DrawLine(prev, sp, color, 1.4f, true);
                prev = sp;
                hasPrev = true;
            }
            else
            {
                hasPrev = false;
            }
        }
        Vector3 northPt = new(center.X, 2f, center.Z - radiusM);
        if (Project(northPt, out Vector2 lblPt))
            DrawString(font, lblPt + new Vector2(-24f, -4f), label, HorizontalAlignment.Left, -1, 10, color);
    }

    public override void _Draw()
    {
        _shipHits.Clear();
        _aircraftHits.Clear();
        _heloHits.Clear();
        _nmesisHits.Clear();
        _jltvHits.Clear();
        _auxVehicleHits.Clear();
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

        // Theater Campaign Phase 6: Operational COG sites, WSM zones, OPTASK overlays, Q-routes & SATVUL swaths
        if (Display.ShowTheaterLayer)
            DrawTheaterLayer(font, playerSide);

        // Air Wing & ATO Phase 5: Standing orbit racetracks, StandoffEwPod jamming corridors & BVR Pitbull AAM vectors
        DrawAirWingAtoLayer(font, playerSide);

        // CWC _W (AMDC) Defense Zones: Vital Area (VA), CIEA & Surveillance Area (SA) rings around HVU
        DrawCwcDefenseZones(font, playerSide);

        // AAR Replay overlay (CIC View vs God View) when replay bar has a frame loaded
        if (GetAarReplayFrame != null)
        {
            var (aarFrame, godView) = GetAarReplayFrame();
            if (aarFrame != null) DrawAarReplayOverlay(aarFrame, godView, font);
        }

        // 0. Active Formations, Patrol Boxes & RTS Move Orders for friendly ships & aircraft
        if (Display.ShowRoutesAndOrders)
        {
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
        foreach (var gv in Vehicles.GatorVehicle.All)
        {
            if (gv == null || !IsInstanceValid(gv) || gv.Destroyed || gv.Embarked || gv.Side != playerSide) continue;
            if (!Project(gv.GlobalPosition + Vector3.Up * 3f, out Vector2 pt)) continue;
            _auxVehicleHits.Add((gv, pt));
            bool sel = selVehicles != null && ContainsVehicle(selVehicles, gv);
            Color col = sel ? S.RouteCyan : S.Friendly;
            var box = new Rect2(pt - new Vector2(11, 8), new Vector2(22, 16));
            DrawRect(box, new Color(0.04f, 0.08f, 0.14f, 0.85f), true);
            DrawRect(box, col, false, sel ? 2.2f : 1.5f);
            DrawArc(pt, 5f, Mathf.DegToRad(-140f), Mathf.DegToRad(-40f), 8, col, 1.5f, true);
            if (sel) DrawRect(new Rect2(pt - new Vector2(15, 12), new Vector2(30, 24)), S.RouteCyan, false, 1.2f);
            DrawString(font, pt + new Vector2(15, 4), $"{gv.Name} ({(gv.RadarWorking ? "RAD" : gv.DeployState.ToString().ToUpperInvariant())})", HorizontalAlignment.Left, -1, 10, col);
        }
        foreach (var sv in Vehicles.SupportResupplyVehicle.All)
        {
            if (sv == null || !IsInstanceValid(sv) || sv.Destroyed || sv.Embarked || sv.Side != playerSide) continue;
            if (!Project(sv.GlobalPosition + Vector3.Up * 3f, out Vector2 pt)) continue;
            _auxVehicleHits.Add((sv, pt));
            bool sel = selVehicles != null && ContainsVehicle(selVehicles, sv);
            Color col = sel ? S.RouteCyan : S.Friendly;
            var box = new Rect2(pt - new Vector2(11, 8), new Vector2(22, 16));
            DrawRect(box, new Color(0.04f, 0.08f, 0.14f, 0.85f), true);
            DrawRect(box, col, false, sel ? 2.2f : 1.5f);
            DrawString(font, pt + new Vector2(-5, 4), sv.Variant == Vehicles.SupportTruckVariant.FuelTanker ? "JP" : "AM", HorizontalAlignment.Left, -1, 8, col);
            if (sel) DrawRect(new Rect2(pt - new Vector2(15, 12), new Vector2(30, 24)), S.RouteCyan, false, 1.2f);
            DrawString(font, pt + new Vector2(15, 4), sv.Name, HorizontalAlignment.Left, -1, 10, col);
        }
        foreach (var slv in Vehicles.ShahedLauncherVehicle.All)
        {
            if (slv == null || !IsInstanceValid(slv) || slv.Destroyed || slv.Embarked || slv.Side != playerSide) continue;
            if (!Project(slv.GlobalPosition + Vector3.Up * 3f, out Vector2 pt)) continue;
            _auxVehicleHits.Add((slv, pt));
            bool sel = selVehicles != null && ContainsVehicle(selVehicles, slv);
            Color col = sel ? S.RouteCyan : S.Friendly;
            var box = new Rect2(pt - new Vector2(11, 8), new Vector2(22, 16));
            DrawRect(box, new Color(0.04f, 0.08f, 0.14f, 0.85f), true);
            DrawRect(box, col, false, sel ? 2.2f : 1.5f);
            DrawString(font, pt + new Vector2(-6, 4), "OWA", HorizontalAlignment.Left, -1, 8, col);
            if (sel) DrawRect(new Rect2(pt - new Vector2(15, 12), new Vector2(30, 24)), S.RouteCyan, false, 1.2f);
            DrawString(font, pt + new Vector2(15, 4), $"{slv.Name} ({slv.ReadyCount}/{slv.MaxCells})", HorizontalAlignment.Left, -1, 10, col);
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

        // 2c. Dark Ocean passive LOB rays, Cross-Fix & TMA uncertainty ellipses, and friendly sonobuoys
        DrawPassiveBearingTracks(playerSide, font);
        DrawSonobuoys(playerSide, font);
        DrawKillWebAndFireMissions(playerSide, GetOwnShip?.Invoke(), font);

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
        foreach (var gv in Vehicles.GatorVehicle.All)
        {
            if (gv == null || !IsInstanceValid(gv) || gv.Destroyed || gv.Embarked || gv.Side != playerSide) continue;
            if (!Project(gv.GlobalPosition + Vector3.Up * 3f, out Vector2 pt)) continue;
            _auxVehicleHits.Add((gv, pt));
            bool sel = selVehicles != null && ContainsVehicle(selVehicles, gv);
            Color col = sel ? S.RouteCyan : S.Friendly;
            var box = new Rect2(pt - new Vector2(11, 8), new Vector2(22, 16));
            DrawRect(box, new Color(0.04f, 0.08f, 0.14f, 0.85f), true);
            DrawRect(box, col, false, sel ? 2.2f : 1.5f);
            DrawArc(pt, 5f, Mathf.DegToRad(-140f), Mathf.DegToRad(-40f), 8, col, 1.5f, true);
            if (sel) DrawRect(new Rect2(pt - new Vector2(15, 12), new Vector2(30, 24)), S.RouteCyan, false, 1.2f);
            DrawString(font, pt + new Vector2(15, 4), $"{gv.Name} ({(gv.RadarWorking ? "RAD" : gv.DeployState.ToString().ToUpperInvariant())})", HorizontalAlignment.Left, -1, 10, col);
        }
        foreach (var sv in Vehicles.SupportResupplyVehicle.All)
        {
            if (sv == null || !IsInstanceValid(sv) || sv.Destroyed || sv.Embarked || sv.Side != playerSide) continue;
            if (!Project(sv.GlobalPosition + Vector3.Up * 3f, out Vector2 pt)) continue;
            _auxVehicleHits.Add((sv, pt));
            bool sel = selVehicles != null && ContainsVehicle(selVehicles, sv);
            Color col = sel ? S.RouteCyan : S.Friendly;
            var box = new Rect2(pt - new Vector2(11, 8), new Vector2(22, 16));
            DrawRect(box, new Color(0.04f, 0.08f, 0.14f, 0.85f), true);
            DrawRect(box, col, false, sel ? 2.2f : 1.5f);
            DrawString(font, pt + new Vector2(-5, 4), sv.Variant == Vehicles.SupportTruckVariant.FuelTanker ? "JP" : "AM", HorizontalAlignment.Left, -1, 8, col);
            if (sel) DrawRect(new Rect2(pt - new Vector2(15, 12), new Vector2(30, 24)), S.RouteCyan, false, 1.2f);
            DrawString(font, pt + new Vector2(15, 4), sv.Name, HorizontalAlignment.Left, -1, 10, col);
        }
        foreach (var slv in Vehicles.ShahedLauncherVehicle.All)
        {
            if (slv == null || !IsInstanceValid(slv) || slv.Destroyed || slv.Embarked || slv.Side != playerSide) continue;
            if (!Project(slv.GlobalPosition + Vector3.Up * 3f, out Vector2 pt)) continue;
            _auxVehicleHits.Add((slv, pt));
            bool sel = selVehicles != null && ContainsVehicle(selVehicles, slv);
            Color col = sel ? S.RouteCyan : S.Friendly;
            var box = new Rect2(pt - new Vector2(11, 8), new Vector2(22, 16));
            DrawRect(box, new Color(0.04f, 0.08f, 0.14f, 0.85f), true);
            DrawRect(box, col, false, sel ? 2.2f : 1.5f);
            DrawString(font, pt + new Vector2(-6, 4), "OWA", HorizontalAlignment.Left, -1, 8, col);
            if (sel) DrawRect(new Rect2(pt - new Vector2(15, 12), new Vector2(30, 24)), S.RouteCyan, false, 1.2f);
            DrawString(font, pt + new Vector2(15, 4), $"{slv.Name} ({slv.ReadyCount}/{slv.MaxCells})", HorizontalAlignment.Left, -1, 10, col);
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
            string samTag = !string.IsNullOrEmpty(sm6.Settings?.ShortName) ? sm6.Settings.ShortName : "SAM";
            DrawString(font, pt + new Vector2(8, 3), $"{samTag} M{sm6.Speed / 340f:0.0}", HorizontalAlignment.Left, -1, 9, sc);
        }

        // 4. Radar tracks held by player's side (fade tracks the selected unit cannot see via own sensor or Link 16)
        if (Display.ShowRadarTracks)
        {
            float maxDispM = Display.MaxDisplayRangeKm * 1000f;
            Vector3 camFlat = Camera.GlobalPosition with { Y = 0f };
            foreach (var t in TrackFiles.Of(playerSide))
            {
                Vector3 est = TrackFiles.EstimateNow(t);
                if (t != selTrack && est.DistanceTo(camFlat) > maxDispM) continue;
                bool isAirTrack = t.Category == TrackCategory.Air && t.AltitudeM > 15f;
                Vector3 worldPt = isAirTrack ? (est with { Y = t.AltitudeM }) : (est + Vector3.Up * 6f);
                if (!Project(worldPt, out Vector2 pt)) continue;
                if (isAirTrack && Project(est with { Y = 0f }, out Vector2 seaPt))
                {
                    Color tc = S.ColorFor(t.Disposition);
                    DrawDashedLine(pt, seaPt, new Color(tc.R, tc.G, tc.B, 0.30f), 1.0f, 5f);
                    DrawCircle(seaPt, 2.2f, new Color(tc.R, tc.G, tc.B, 0.40f));
                }
                _trackHits.Add((t, pt));
                bool selected = t == selTrack;
                bool unitCanSee = TrackFiles.CanUnitSeeTrack(activeShooter, t, out string linkSource);
                DrawTrackSymbol(t, isAirTrack ? worldPt : est, pt, selected, unitCanSee, linkSource, font);
            }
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

        // 6. Mode banners (Sonobuoy placement / Patrol Box / Waypoint drag / Waypoint placement)
        if (GetSonobuoyPlacementMode != null)
        {
            var bm = GetSonobuoyPlacementMode();
            if (bm.active)
            {
                Color bc = bm.type == SonobuoyType.Dicass ? S.Unknown : S.RouteCyan;
                if (_draggingBuoy)
                {
                    var pts = ComputeDraggedBuoyPoints(bm.pattern, _buoyStart, _buoyCurrent);
                    Vector3? unitPos = null;
                    if (ownAc != null && IsInstanceValid(ownAc))
                    {
                        unitPos = ownAc.GlobalPosition with { Y = 0f };
                        pts = Sonobuoy.OptimizeDropOrder(ownAc.GlobalPosition, ownAc.Forward, pts, 350f);
                    }
                    else if (ownHelo != null && IsInstanceValid(ownHelo))
                    {
                        unitPos = ownHelo.GlobalPosition with { Y = 0f };
                        pts = Sonobuoy.OptimizeDropOrder(ownHelo.GlobalPosition, ownHelo.Forward, pts, 150f);
                    }
                    DrawBuoyPatternPreview(pts, bm.pattern, bm.type, bc, font, unitPos);
                }
                else if (bm.pattern == SonobuoyPattern.Single && _hasBuoyHover && Project(_buoyHover + Vector3.Up * 2f, out Vector2 hp))
                {
                    DrawArc(hp, 9f, 0f, Mathf.Tau, 20, bc, 2.0f, true);
                    DrawString(font, hp + new Vector2(12f, 4f), $"{(bm.type == SonobuoyType.Dicass ? "DICASS" : "DIFAR")} ({(bm.deep ? "DEEP" : "SHALLOW")})", HorizontalAlignment.Left, -1, 10, bc);
                }

                Rect2 vp = GetViewportRect();
                string patLbl = bm.pattern == SonobuoyPattern.Single ? "CLICK SEA TO DROP SINGLE BUOY"
                    : bm.pattern == SonobuoyPattern.BarrierLine ? "DRAG ON SEA TO PLACE 3-BUOY BARRIER"
                    : "DRAG ON SEA TO PLACE 4-BUOY BOX";
                string msg = $"SONOBUOY {(bm.type == SonobuoyType.Dicass ? "DICASS" : "DIFAR")} ({(bm.deep ? "DEEP" : "SHALLOW")}): {patLbl} · RMB / ESC TO CANCEL";
                Vector2 sz = font.GetStringSize(msg, HorizontalAlignment.Left, -1, 12);
                Vector2 pos = new((vp.Size.X - sz.X) * 0.5f, 38f);
                DrawRect(new Rect2(pos.X - 10, pos.Y - 14, sz.X + 20, 22), new Color(0.03f, 0.06f, 0.10f, 0.88f), true);
                DrawRect(new Rect2(pos.X - 10, pos.Y - 14, sz.X + 20, 22), bc, false, 1.3f);
                DrawString(font, pos, msg, HorizontalAlignment.Left, -1, 12, bc);
            }
        }
        if (IsMk54TargetMode != null && IsMk54TargetMode())
        {
            Rect2 vp = GetViewportRect();
            const string msg = "MK 54 TORPEDO ATTACK: CLICK TARGET TRACK ON NTDS · RMB / ESC TO CANCEL";
            Vector2 sz = font.GetStringSize(msg, HorizontalAlignment.Left, -1, 12);
            Vector2 pos = new((vp.Size.X - sz.X) * 0.5f, 38f);
            DrawRect(new Rect2(pos.X - 10, pos.Y - 14, sz.X + 20, 22), new Color(0.08f, 0.04f, 0.04f, 0.90f), true);
            DrawRect(new Rect2(pos.X - 10, pos.Y - 14, sz.X + 20, 22), S.Unknown, false, 1.3f);
            DrawString(font, pos, msg, HorizontalAlignment.Left, -1, 12, S.Unknown);
        }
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

        // Track ID & status tag (show [EMIT], [AIS]/[AIS!], [L16], [NO LINK], and Link 16 TQ)
        string stateTag = t.State == TrackState.Tentative ? " ?" : t.State == TrackState.Coasting ? " CST" : "";
        string emitTag = t.Echo?.Body is Weapons.Missile em && em.EmittingRadar ? " [EMIT]" : "";
        var pidRec = Display.ShowAisLabels ? PidLedger.Find(t) : null;
        string aisTag = pidRec != null && pidRec.HasAisMismatch ? " [AIS!]"
            : pidRec != null && pidRec.HasAisCivilian ? " [AIS]" : "";
        string linkTag = !unitCanSee ? " [NO LINK]" : linkSource.StartsWith("LINK 16") ? " [L16]" : "";
        Color titleC = selected ? new Color(1f, 1f, 1f, unitCanSee ? 1f : Mathf.Max(alpha * 2f, 0.45f)) : c;
        DrawString(font, pt + new Vector2(r + 7f, -4f), $"{t.Name}{stateTag}{emitTag}{aisTag}{linkTag}", HorizontalAlignment.Left, -1, 11, titleC);
        string sub = pidRec != null && !string.IsNullOrEmpty(pidRec.AisVesselName) && t.Disposition == TrackDisposition.Neutral
            ? $"{pidRec.AisVesselName} · {speed * 1.94384f:0}kn"
            : t.Category == TrackCategory.Unknown ? $"TQ{t.TrackQuality:00} · Q:{t.Quality * 100f:0}%"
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

    // ---- Dark Ocean: Passive LOB rays, Cross-Fix / TMA uncertainty ellipses, and friendly Sonobuoys ----
    private void DrawPassiveBearingTracks(int playerSide, Font font)
    {
        var tracks = BearingTrackFiles.Of(playerSide);
        float maxDispM = Display.MaxDisplayRangeKm * 1000f;
        float defaultRayLenM = Mathf.Clamp(Display.LobRangeKm * 1000f, 3000f, 160000f);
        Vector3 camFlat = Camera.GlobalPosition with { Y = 0f };

        for (int i = 0; i < tracks.Count; i++)
        {
            var bt = tracks[i];
            if (bt == null) continue;
            float alpha = bt.State == BearingTrackState.Coasting ? 0.45f : 0.85f;
            bool isEsm = bt.LatestSource == LobSource.Esm;
            Color baseCol = isEsm
                ? new Color(1.00f, 0.72f, 0.18f, alpha)   // amber for ESM
                : new Color(0.24f, 0.90f, 0.88f, alpha);  // cyan-teal for Passive Sonar / DIFAR

            float rayLenM = bt.HasFix ? Mathf.Clamp(bt.LatestOrigin.DistanceTo(bt.FixPosition) * 1.15f, 4000f, defaultRayLenM)
                : bt.HasTmaSolution ? Mathf.Clamp(bt.LatestOrigin.DistanceTo(bt.Tma.Position) * 1.15f, 4000f, defaultRayLenM)
                : defaultRayLenM;

            foreach (var kv in bt.Cuts)
            {
                var cut = kv.Value;
                bool cutEsm = cut.Source == LobSource.Esm;
                if (cutEsm && !Display.ShowEsmLobs) continue;
                if (!cutEsm && !Display.ShowAcousticLobs) continue;

                Vector3 orig = cut.Origin with { Y = 2f };
                if (orig.DistanceTo(camFlat) > maxDispM + rayLenM) continue;
                float rad = Mathf.DegToRad(cut.BearingDeg);
                Vector3 dir = new(Mathf.Sin(rad), 0f, -Mathf.Cos(rad));
                Vector3 endW = orig + dir * rayLenM;

                if (ProjectSegment(orig, endW, out Vector2 p0, out Vector2 p1))
                {
                    Color rayCol = cutEsm
                        ? new Color(1.00f, 0.72f, 0.18f, alpha * 0.78f)
                        : new Color(0.24f, 0.90f, 0.88f, alpha * 0.78f);
                    DrawDashedLine(p0, p1, rayCol, 1.4f, 9f);

                    float tickR = Mathf.Min(rayLenM * 0.35f, 12000f);
                    float errRad = Mathf.DegToRad(Mathf.Clamp(cut.BearingErrorDeg, 0.5f, 12f));
                    Vector3 leftW = orig + new Vector3(Mathf.Sin(rad - errRad), 0f, -Mathf.Cos(rad - errRad)) * tickR;
                    Vector3 rightW = orig + new Vector3(Mathf.Sin(rad + errRad), 0f, -Mathf.Cos(rad + errRad)) * tickR;
                    Color fanCol = new(rayCol.R, rayCol.G, rayCol.B, rayCol.A * 0.42f);
                    if (ProjectSegment(orig, leftW, out Vector2 pl0, out Vector2 pl1))
                        DrawLine(pl0, pl1, fanCol, 1.0f, true);
                    if (ProjectSegment(orig, rightW, out Vector2 pr0, out Vector2 pr1))
                        DrawLine(pr0, pr1, fanCol, 1.0f, true);
                }
            }

            if (!Display.ShowErrorEllipses) continue;

            if (bt.HasFix && bt.SemiMajorM > 1f && bt.FixPosition.DistanceTo(camFlat) <= maxDispM)
            {
                DrawWorldEllipse(bt.FixPosition, bt.SemiMajorM, bt.SemiMinorM, bt.EllipseAngleDeg, baseCol, solid: true);
                if (Project(bt.FixPosition + Vector3.Up * 3f, out Vector2 fp))
                {
                    DrawCircle(fp, 3.2f, baseCol);
                    string cls = bt.EmitterClass != EmitterClass.Unknown ? $" · {bt.EmitterClass}" : "";
                    DrawString(font, fp + new Vector2(8f, -4f), $"{bt.Name} XFIX{cls}", HorizontalAlignment.Left, -1, 10, baseCol);
                    DrawString(font, fp + new Vector2(8f, 8f), $"±{bt.SemiMajorM:0}×{bt.SemiMinorM:0} m", HorizontalAlignment.Left, -1, 9, new Color(S.TextMuted.R, S.TextMuted.G, S.TextMuted.B, alpha));
                }
            }
            else if (bt.HasTmaSolution && bt.Tma.SemiMajorM > 1f && !float.IsInfinity(bt.Tma.SemiMajorM) && bt.Tma.Position.DistanceTo(camFlat) <= maxDispM)
            {
                bool fc = bt.Tma.State == TmaState.FireControlSolution;
                DrawWorldEllipse(bt.Tma.Position, bt.Tma.SemiMajorM, bt.Tma.SemiMinorM, bt.Tma.EllipseAngleDeg, baseCol, solid: fc);
                if (Project(bt.Tma.Position + Vector3.Up * 3f, out Vector2 tp))
                {
                    DrawCircle(tp, 3.0f, baseCol);
                    string tmaTag = fc ? "TMA FC" : "TMA ROUGH";
                    DrawString(font, tp + new Vector2(8f, -4f), $"{bt.Name} {tmaTag}", HorizontalAlignment.Left, -1, 10, baseCol);
                    DrawString(font, tp + new Vector2(8f, 8f), $"±{bt.Tma.SemiMajorM:0} m · Q:{bt.Tma.SolutionQuality01 * 100f:0}%", HorizontalAlignment.Left, -1, 9, new Color(S.TextMuted.R, S.TextMuted.G, S.TextMuted.B, alpha));
                }
            }
        }
    }

    /// <summary>
    /// Clips a 3D world line segment against the camera near plane before projecting to screen space,
    /// preventing long LOB rays from vanishing whenever either endpoint falls behind the camera.
    /// </summary>
    private bool ProjectSegment(Vector3 a, Vector3 b, out Vector2 p0, out Vector2 p1)
    {
        p0 = p1 = Vector2.Zero;
        if (Camera == null || !IsInstanceValid(Camera)) return false;
        Vector3 camPos = Camera.GlobalPosition;
        Vector3 camFwd = -Camera.GlobalBasis.Z;
        const float nearPlane = 2.0f;

        float da = (a - camPos).Dot(camFwd) - nearPlane;
        float db = (b - camPos).Dot(camFwd) - nearPlane;
        if (da < 0f && db < 0f) return false;
        if (da < 0f)
        {
            float t = da / (da - db);
            a = a.Lerp(b, t);
        }
        else if (db < 0f)
        {
            float t = da / (da - db);
            b = a.Lerp(b, t);
        }

        p0 = Camera.UnprojectPosition(a);
        p1 = Camera.UnprojectPosition(b);
        // Clip 2D screen segment to viewport bounds so DrawDashedLine never iterates 50,000+ off-screen dashes!
        return ClipSegmentToRect(ref p0, ref p1, GetViewportRect().Grow(64f));
    }

    private static bool ClipSegmentToRect(ref Vector2 p0, ref Vector2 p1, Rect2 rect)
    {
        float x0 = p0.X, y0 = p0.Y, x1 = p1.X, y1 = p1.Y;
        float xmin = rect.Position.X, ymin = rect.Position.Y, xmax = rect.End.X, ymax = rect.End.Y;
        float dx = x1 - x0, dy = y1 - y0;
        float t0 = 0f, t1 = 1f;

        bool Clip(float p, float q)
        {
            if (Mathf.Abs(p) < 1e-6f) return q >= 0f;
            float r = q / p;
            if (p < 0f) { if (r > t1) return false; if (r > t0) t0 = r; }
            else { if (r < t0) return false; if (r < t1) t1 = r; }
            return true;
        }

        if (!Clip(-dx, x0 - xmin) || !Clip(dx, xmax - x0) || !Clip(-dy, y0 - ymin) || !Clip(dy, ymax - y0))
            return false;

        p0 = new Vector2(x0 + t0 * dx, y0 + t0 * dy);
        p1 = new Vector2(x0 + t1 * dx, y0 + t1 * dy);
        return true;
    }

    private void DrawWorldEllipse(Vector3 center, float semiMajorM, float semiMinorM, float angleDeg, Color col, bool solid)
    {
        const int segs = 32;
        float rad = Mathf.DegToRad(angleDeg);
        Vector3 uMaj = new(Mathf.Sin(rad), 0f, -Mathf.Cos(rad));
        Vector3 uMin = new(Mathf.Cos(rad), 0f, Mathf.Sin(rad));
        float a = Mathf.Clamp(semiMajorM, 25f, 30000f);
        float b = Mathf.Clamp(semiMinorM, 25f, 30000f);

        Vector2? prev = null;
        for (int i = 0; i <= segs; i++)
        {
            float th = i * Mathf.Tau / segs;
            Vector3 w = center + uMaj * (Mathf.Cos(th) * a) + uMin * (Mathf.Sin(th) * b) + Vector3.Up * 2f;
            if (Project(w, out Vector2 pt))
            {
                if (prev.HasValue && (solid || (i % 2 == 1)))
                    DrawLine(prev.Value, pt, col, solid ? 1.8f : 1.3f, true);
                prev = pt;
            }
            else prev = null;
        }
    }

    private static List<Vector3> ComputeDraggedBuoyPoints(SonobuoyPattern pattern, Vector3 start, Vector3 end)
    {
        Vector3 a = start with { Y = 0f };
        Vector3 b = end with { Y = 0f };
        if (pattern == SonobuoyPattern.Single) return new List<Vector3> { a };
        if (pattern == SonobuoyPattern.BarrierLine)
        {
            float dist = a.DistanceTo(b);
            if (dist < 400f)
                return new List<Vector3>(Sonobuoy.ComputePatternPositions(SonobuoyPattern.BarrierLine, a, 3, 2500f, 90f));
            return new List<Vector3> { a, a.Lerp(b, 0.5f), b };
        }
        float minX = Mathf.Min(a.X, b.X), maxX = Mathf.Max(a.X, b.X);
        float minZ = Mathf.Min(a.Z, b.Z), maxZ = Mathf.Max(a.Z, b.Z);
        if (maxX - minX < 600f && maxZ - minZ < 600f)
            return new List<Vector3>(Sonobuoy.ComputePatternPositions(SonobuoyPattern.Box4, a, 4, 2500f, 0f));
        if (maxX - minX < 400f) { float cx = 0.5f * (minX + maxX); minX = cx - 400f; maxX = cx + 400f; }
        if (maxZ - minZ < 400f) { float cz = 0.5f * (minZ + maxZ); minZ = cz - 400f; maxZ = cz + 400f; }
        return new List<Vector3>
        {
            new(minX, 0f, minZ),
            new(maxX, 0f, minZ),
            new(maxX, 0f, maxZ),
            new(minX, 0f, maxZ),
        };
    }

    private void DrawBuoyPatternPreview(List<Vector3> pts, SonobuoyPattern pattern, SonobuoyType type, Color col, Font font, Vector3? unitPos = null)
    {
        if (pts == null || pts.Count == 0) return;
        string code = type == SonobuoyType.Dicass ? "A" : "D";
        if (unitPos.HasValue && ProjectSegment(unitPos.Value + Vector3.Up * 2f, pts[0] + Vector3.Up * 2f, out Vector2 u0, out Vector2 u1))
            DrawDashedLine(u0, u1, new Color(col.R, col.G, col.B, 0.55f), 1.4f, 10f);
        for (int i = 0; i < pts.Count; i++)
        {
            if (Project(pts[i] + Vector3.Up * 2f, out Vector2 sp))
            {
                DrawCircle(sp, 8f, new Color(col.R, col.G, col.B, 0.22f));
                DrawArc(sp, 8f, 0f, Mathf.Tau, 18, col, 2.0f, true);
                DrawString(font, sp + new Vector2(-3.5f, 3.5f), code, HorizontalAlignment.Left, -1, 10, col);
                if (pts.Count > 1)
                    DrawString(font, sp + new Vector2(10f, 3.5f), $"{i + 1}", HorizontalAlignment.Left, -1, 10, col);
            }
            if (i + 1 < pts.Count)
            {
                if (ProjectSegment(pts[i] + Vector3.Up * 2f, pts[i + 1] + Vector3.Up * 2f, out Vector2 p0, out Vector2 p1))
                    DrawDashedLine(p0, p1, col, 1.5f, 8f);
            }
            else if (pattern == SonobuoyPattern.Box4 && pts.Count > 2)
            {
                if (ProjectSegment(pts[i] + Vector3.Up * 2f, pts[0] + Vector3.Up * 2f, out Vector2 p0, out Vector2 p1))
                    DrawDashedLine(p0, p1, new Color(col.R, col.G, col.B, 0.30f), 1.0f, 8f);
            }
        }
    }

    private void DrawSonobuoys(int playerSide, Font font)
    {
        if (!Display.ShowSonobuoys) return;
        float maxDispM = Display.MaxDisplayRangeKm * 1000f;
        Vector3 camFlat = Camera.GlobalPosition with { Y = 0f };
        var buoys = Sonobuoy.All;
        for (int i = 0; i < buoys.Count; i++)
        {
            var sb = buoys[i];
            if (sb == null || !IsInstanceValid(sb) || !sb.IsActive || sb.Side != playerSide) continue;
            if (sb.GlobalPosition.DistanceTo(camFlat) > maxDispM) continue;
            if (!Project(sb.GlobalPosition + Vector3.Up * 1.5f, out Vector2 pt)) continue;

            bool dicass = sb.Settings.Type == SonobuoyType.Dicass;
            float alpha = sb.HasVhfRelay ? 0.92f : 0.35f;
            Color col = dicass
                ? new Color(1.00f, 0.74f, 0.20f, alpha)
                : new Color(0.24f, 0.90f, 0.88f, alpha);

            const float r = 7.5f;
            DrawCircle(pt, r, new Color(0.03f, 0.06f, 0.09f, 0.82f));
            float sweep = Mathf.Tau * Mathf.Clamp(sb.BatteryFraction, 0.02f, 1f);
            DrawArc(pt, r, -Mathf.Pi * 0.5f, -Mathf.Pi * 0.5f + sweep, 18, col, 1.8f, true);
            string code = dicass ? "A" : "D";
            DrawString(font, pt + new Vector2(-3.5f, 3.5f), code, HorizontalAlignment.Left, -1, 9, col);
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

    // ---- Kill-Web Phase 6: Fire Mission red target lines, TOT tags, Nulka decoys, CEC links, Blind Arcs & AAWC Sectors
    private void DrawKillWebAndFireMissions(int playerSide, Ship ownShip, Font font)
    {
        // 1. Thin red line from each live Fire Mission missile/decoy to its intended target
        var projs = TotScheduler.Shared.ActiveProjectiles;
        Color redLine = new(1.0f, 0.24f, 0.22f, 0.78f);
        for (int i = 0; i < projs.Count; i++)
        {
            var ap = projs[i];
            if (!ap.Alive) continue;
            if (Project(ap.Projectile.GlobalPosition, out Vector2 p1) && Project(ap.CurrentTargetPoint, out Vector2 p2))
            {
                DrawLine(p1, p2, redLine, 1.2f, true);
                DrawCircle(p2, 2.5f, redLine);
            }
        }

        // 2. TOT Arrival Countdown tag on active executing strike packages
        foreach (var pkg in TotScheduler.Shared.ExecutingPackages)
        {
            float tLeft = pkg.TimeToTot(TotScheduler.Shared.Now);
            if (tLeft <= 0.1f) continue;
            Vector3 tgtPos = pkg.TargetTrack != null
                ? TrackFiles.EstimateNow(pkg.TargetTrack)
                : (pkg.FallbackTargetPoint ?? Vector3.Zero);
            if (Project(tgtPos, out Vector2 tp))
            {
                int mins = (int)(tLeft / 60f);
                int secs = (int)(tLeft % 60f);
                string tag = $"FM{pkg.MissionNumber:00} TOT T-{mins:00}:{secs:00}";
                DrawString(font, tp + new Vector2(14f, -14f), tag, HorizontalAlignment.Left, -1, 10, S.Unknown);
            }
        }

        // 3. Deployed Mk 53 Nulka active hovering decoys (pulsing amber diamond with hover ring)
        if (Display.ShowNulkaDecoys)
        {
            float pulse = 0.65f + 0.35f * Mathf.Sin(Time.GetTicksMsec() * 0.008f);
            Color amber = new(1.0f, 0.74f, 0.22f, pulse);
            foreach (var d in NulkaDecoy.All)
            {
                if (d == null || !IsInstanceValid(d) || !d.DecoyAlive) continue;
                bool friendly = d.Side == playerSide;
                if (!friendly && !d.Radiating) continue;
                if (!Project(d.GlobalPosition, out Vector2 dp)) continue;
                Color col = friendly ? amber : new Color(S.Hostile.R, S.Hostile.G, S.Hostile.B, pulse);
                float r = 7.5f;
                var pts = new[]
                {
                    dp + new Vector2(0, -r), dp + new Vector2(r, 0),
                    dp + new Vector2(0, r), dp + new Vector2(-r, 0), dp + new Vector2(0, -r),
                };
                DrawPolyline(pts, col, 1.8f, true);
                if (d.Radiating)
                    DrawArc(dp, 12f + 2f * pulse, 0f, Mathf.Tau, 20, new Color(col.R, col.G, col.B, 0.45f * pulse), 1.1f, true);
                DrawString(font, dp + new Vector2(12f, 4f), friendly ? "NULKA" : "ENEMY NULKA", HorizontalAlignment.Left, -1, 9, col);
            }
        }

        // 4. Subtle dashed CEC / NIFC-CA relay lines between cueing elevated sensor and firing DDG
        if (Display.ShowCecLinks)
        {
            foreach (var sh in Ship.All)
            {
                if (sh == null || !IsInstanceValid(sh) || sh.Sunk || sh.Side != playerSide) continue;
                var vls = sh.GetNodeOrNull<Sm6VlsLauncher>("Sm6Vls");
                if (vls == null || !vls.LastCueViaCec || vls.LastCueSource == null || !IsInstanceValid(vls.LastCueSource)) continue;
                if (!Project(sh.GlobalPosition + Vector3.Up * 12f, out Vector2 sp)) continue;
                if (!Project(vls.LastCueSource.GlobalPosition, out Vector2 cp)) continue;
                bool crisp = Sensors.Link.CecNetwork.AreConnected(sh, vls.LastCueSource);
                Color cecCol = crisp
                    ? new Color(S.HealthGood.R, S.HealthGood.G, S.HealthGood.B, 0.70f)
                    : new Color(S.Unknown.R, S.Unknown.G, S.Unknown.B, 0.65f);
                DrawDashedLine(cp, sp, cecCol, 1.5f, 7f);
                DrawString(font, (cp + sp) * 0.5f + new Vector2(4f, -4f), crisp ? "CEC" : "CEC DEG", HorizontalAlignment.Left, -1, 9, cecCol);
            }
        }

        // 5. Optional toggleable Blind-Arc Wedges around selected own ship
        if (Display.ShowBlindArcs && ownShip != null && IsInstanceValid(ownShip) && !ownShip.Sunk)
        {
            var rules = Sensors.Link.CecRules.Load();
            float hdg = ownShip.CurrentHeadingDeg;
            Color blindCol = new(S.Hostile.R, S.Hostile.G, S.Hostile.B, 0.22f);
            DrawWorldWedge(ownShip.GlobalPosition, hdg, rules.AftSeaRamMaskHalfDeg, 2200f, blindCol);
            DrawWorldWedge(ownShip.GlobalPosition, hdg + 180f, rules.FwdCiwsMaskHalfDeg, 2200f, blindCol);
        }

        // 6. Optional toggleable AAWC Escort Sector Wedges
        if (Display.ShowAawcSectors)
        {
            Color secCol = new(S.RouteCyan.R, S.RouteCyan.G, S.RouteCyan.B, 0.14f);
            foreach (var sh in Ship.All)
            {
                if (sh == null || !IsInstanceValid(sh) || sh.Sunk || sh.Side != playerSide) continue;
                var sec = AawcSectorDoctrine.Find(sh);
                if (sec == null || !sec.SectorEnabled || sec.SectorHalfWidthDeg >= 180f) continue;
                float refH = sec.RelativeToFormationAxis ? (sec.FormationAxisHeadingDeg ?? sh.CurrentHeadingDeg) : 0f;
                DrawWorldWedge(sh.GlobalPosition, refH + sec.SectorCenterDeg, sec.SectorHalfWidthDeg, 18000f, secCol);
            }
        }
    }

    private void DrawWorldWedge(Vector3 origin, float centerBearingDeg, float halfWidthDeg, float radiusM, Color fillCol)
    {
        if (!Project(origin with { Y = 1f }, out Vector2 p0)) return;
        const int steps = 12;
        var pts = new List<Vector2>(steps + 2) { p0 };
        for (int i = 0; i <= steps; i++)
        {
            float brg = Mathf.DegToRad(centerBearingDeg - halfWidthDeg + (2f * halfWidthDeg) * (i / (float)steps));
            Vector3 wp = origin + new Vector3(Mathf.Sin(brg) * radiusM, 1f, -Mathf.Cos(brg) * radiusM);
            if (Project(wp, out Vector2 sp)) pts.Add(sp);
        }
        if (pts.Count >= 3)
        {
            DrawColoredPolygon(pts.ToArray(), fillCol);
            Color edge = new(fillCol.R, fillCol.G, fillCol.B, Mathf.Min(fillCol.A * 2.5f, 0.8f));
            DrawLine(p0, pts[1], edge, 1.1f, true);
            DrawLine(p0, pts[^1], edge, 1.1f, true);
        }
    }

    // -------------------------------------------------------------------------
    // Theater Campaign Phase 6: Site COGs, WSM Zones, OPTASK, Q-Routes, SATVUL
    // -------------------------------------------------------------------------
    private void DrawTheaterLayer(Font font, int playerSide)
    {
        // 1. Operational Site COGs with compact health & stock bars
        var reg = TheaterSiteRegistry.Current;
        if (reg != null)
        {
            foreach (var site in reg.Sites)
            {
                if (site == null) continue;
                if (!Project(site.WorldPos + Vector3.Up * 8f, out Vector2 pt)) continue;

                Color col = site.Side == playerSide ? S.Friendly : site.Side < 0 ? S.Neutral : S.Hostile;
                if (!site.IsOperational) col = S.HealthCrit;

                string tag = site.Kind.ToString().ToUpperInvariant();
                var bg = new Rect2(pt + new Vector2(-28f, -12f), new Vector2(56f, 22f));
                DrawRect(bg, new Color(0.03f, 0.06f, 0.10f, 0.86f), true);
                DrawRect(bg, col, false, 1.3f);
                DrawString(font, pt + new Vector2(-24f, -1f), tag, HorizontalAlignment.Left, 50f, 9, col);

                // Compact HP bar
                float hp01 = Mathf.Clamp(site.Operational01, 0f, 1f);
                var barBg = new Rect2(pt + new Vector2(-24f, 3f), new Vector2(48f, 3f));
                DrawRect(barBg, new Color(0.12f, 0.16f, 0.22f, 0.9f), true);
                DrawRect(new Rect2(barBg.Position, new Vector2(48f * hp01, 3f)), S.HealthColor(hp01), true);

                // Stock count pill for depots/piers/shipyards
                int totalVls = site.VlsStocks.Sm6 + site.VlsStocks.Nsm + site.VlsStocks.Tomahawk;
                if (totalVls > 0 || site.MaxFuelTons > 0f)
                {
                    string sub = totalVls > 0 ? $"VLS:{totalVls}" : $"{site.FuelTons:0}t";
                    DrawString(font, pt + new Vector2(-26f, 19f), $"{site.Name} · {sub}", HorizontalAlignment.Left, -1, 9, S.TextMuted);
                }
                else
                {
                    DrawString(font, pt + new Vector2(-26f, 19f), site.Name, HorizontalAlignment.Left, -1, 9, S.TextMuted);
                }
            }
        }

        // 2. WSM Submarine Zones (dashed blue box + next broadcast countdown)
        foreach (var sub in Submarine.AllSubs)
        {
            if (sub == null || !IsInstanceValid(sub) || sub.Sunk || sub.Side != playerSide) continue;
            var zone = sub.Comms?.AssignedZone;
            if (zone == null || zone.PatrolBounds.Size.LengthSquared() < 10f) continue;

            Color wsmCol = new(0.24f, 0.66f, 1.00f, 0.85f);
            DrawWorldRectDashed(zone.PatrolBounds, wsmCol, 1.6f, 8f);
            Vector3 labelWorld = new(zone.PatrolBounds.Position.X, 4f, zone.PatrolBounds.Position.Y);
            if (Project(labelWorld, out Vector2 lp))
            {
                int sec = Mathf.Max(0, Mathf.RoundToInt((float)sub.Comms.SecondsUntilNextWindow));
                string syncStr = sub.Comms.State == Ships.Wsm.WsmCommsState.SyncingAtPeriscope
                    ? "SYNCING @ PD"
                    : $"NEXT SYNC T+{sec / 60:D2}:{sec % 60:D2}";
                DrawString(font, lp + new Vector2(4f, -6f), $"{zone.Name} · {syncStr}", HorizontalAlignment.Left, -1, 10, wsmCol);
            }
        }

        // 3. OPTASK Barrier / Box / Escort Overlays
        foreach (var sh in Ship.All)
        {
            if (sh == null || !IsInstanceValid(sh) || sh.Sunk || sh.Side != playerSide) continue;
            var ex = sh.Optask;
            var ord = ex?.ActiveOrder;
            if (ord == null) continue;

            Color oc = ex.OverriddenByCommander ? S.Unknown : S.RouteCyan;
            string suffix = ex.OverriddenByCommander ? " (PAUSED)" : "";

            if (ord.Kind == OptaskMissionKind.BarrierPatrol)
            {
                if (Project(ord.PointA + Vector3.Up * 3f, out Vector2 a) && Project(ord.PointB + Vector3.Up * 3f, out Vector2 b))
                {
                    DrawDashedLine(a, b, oc, 2.0f, 8f);
                    DrawArc(a, 5f, 0f, Mathf.Tau, 14, oc, 1.6f, true);
                    DrawArc(b, 5f, 0f, Mathf.Tau, 14, oc, 1.6f, true);
                    DrawString(font, (a + b) * 0.5f + new Vector2(6f, -6f), $"OPTASK BARRIER{suffix}", HorizontalAlignment.Left, -1, 10, oc);
                }
            }
            else if (ord.Kind == OptaskMissionKind.AswProsecutionBox)
            {
                DrawWorldRectDashed(ord.Bounds, oc, 1.5f, 7f);
                if (Project(new Vector3(ord.Bounds.Position.X, 3f, ord.Bounds.Position.Y), out Vector2 lp))
                    DrawString(font, lp + new Vector2(4f, 12f), $"OPTASK ASW BOX{suffix}", HorizontalAlignment.Left, -1, 10, oc);
            }
        }

        // 4. Cleared Q-Route MCM Corridors
        foreach (var field in MineField.All)
        {
            if (field == null || !IsInstanceValid(field)) continue;
            foreach (var c in field.ClearedCorridors)
            {
                Vector3 dir = (c.End - c.Start) with { Y = 0f };
                if (dir.LengthSquared() < 1f) continue;
                Vector3 right = dir.Normalized().Cross(Vector3.Up) * c.HalfWidthM;
                if (Project(c.Start - right, out Vector2 p1)
                    && Project(c.Start + right, out Vector2 p2)
                    && Project(c.End + right, out Vector2 p3)
                    && Project(c.End - right, out Vector2 p4))
                {
                    Color fill = new(S.Neutral.R, S.Neutral.G, S.Neutral.B, 0.16f);
                    Color edge = new(S.Neutral.R, S.Neutral.G, S.Neutral.B, 0.78f);
                    DrawColoredPolygon(new[] { p1, p2, p3, p4 }, fill);
                    DrawDashedLine(p1, p4, edge, 1.4f, 6f);
                    DrawDashedLine(p2, p3, edge, 1.4f, 6f);
                    DrawString(font, (p1 + p3) * 0.5f, "Q-ROUTE CLEARED", HorizontalAlignment.Left, -1, 9, edge);
                }
            }
        }

        // 5. Active SATVUL Satellite Swaths when overhead
        var sched = OrbitalScheduler.Current;
        if (sched != null && sched.Satellites.Count > 0)
        {
            var activePasses = sched.UpcomingPasses(-1, 0.1);
            foreach (var pass in activePasses)
            {
                if (!pass.IsActive) continue;
                Color satCol = pass.Side == playerSide
                    ? new Color(S.Friendly.R, S.Friendly.G, S.Friendly.B, 0.12f)
                    : new Color(S.Hostile.R, S.Hostile.G, S.Hostile.B, 0.14f);
                Color edgeCol = new(satCol.R, satCol.G, satCol.B, 0.72f);

                float rad = Mathf.DegToRad(pass.GroundTrackHeadingDeg);
                Vector3 along = new(Mathf.Sin(rad), 0f, -Mathf.Cos(rad));
                Vector3 across = new(-along.Z, 0f, along.X);
                float halfW = Mathf.Min(pass.SwathWidthKm * 500f, 35000f);
                float len = 45000f;
                Vector3 center = Camera.GlobalPosition with { Y = 2f };

                if (Project(center - along * len - across * halfW, out Vector2 q1)
                    && Project(center - along * len + across * halfW, out Vector2 q2)
                    && Project(center + along * len + across * halfW, out Vector2 q3)
                    && Project(center + along * len - across * halfW, out Vector2 q4))
                {
                    DrawColoredPolygon(new[] { q1, q2, q3, q4 }, satCol);
                    DrawDashedLine(q1, q4, edgeCol, 1.5f, 10f);
                    DrawDashedLine(q2, q3, edgeCol, 1.5f, 10f);
                }
                DrawString(font, new Vector2(Size.X * 0.5f - 95f, 128f), $"SATVUL SWATH: {pass.SatelliteName} ({pass.Kind.ToString().ToUpperInvariant()})", HorizontalAlignment.Left, -1, 11, edgeCol);
            }
        }
    }

    private void DrawWorldRectDashed(Rect2 bounds, Color col, float width, float dash)
    {
        Vector3 c1 = new(bounds.Position.X, 3f, bounds.Position.Y);
        Vector3 c2 = new(bounds.End.X, 3f, bounds.Position.Y);
        Vector3 c3 = new(bounds.End.X, 3f, bounds.End.Y);
        Vector3 c4 = new(bounds.Position.X, 3f, bounds.End.Y);
        if (Project(c1, out Vector2 p1) && Project(c2, out Vector2 p2)) DrawDashedLine(p1, p2, col, width, dash);
        if (Project(c2, out Vector2 p2b) && Project(c3, out Vector2 p3)) DrawDashedLine(p2b, p3, col, width, dash);
        if (Project(c3, out Vector2 p3b) && Project(c4, out Vector2 p4)) DrawDashedLine(p3b, p4, col, width, dash);
        if (Project(c4, out Vector2 p4b) && Project(c1, out Vector2 p1b)) DrawDashedLine(p4b, p1b, col, width, dash);
    }

    private void DrawAarReplayOverlay(Dev.Analysis.AarReplayData.AarFrame frame, bool godView, Font font)
    {
        if (godView)
        {
            foreach (var u in frame.GroundTruth)
            {
                if (!Project(new Vector3(u.X, 4f, u.Z), out Vector2 pt)) continue;
                Color col = u.Side == 0 ? S.Friendly : S.Hostile;
                if (u.Sunk) col = S.HealthDead;
                DrawArc(pt, 7f, 0f, Mathf.Tau, 16, col, 1.8f, true);
                DrawString(font, pt + new Vector2(10f, 4f), $"[GOD] {u.Name}{(u.Sunk ? " (SUNK)" : "")}", HorizontalAlignment.Left, -1, 10, col);
            }
        }
        else
        {
            foreach (var tr in frame.BlueCicTracks)
            {
                if (!Project(new Vector3(tr.X, 4f, tr.Z), out Vector2 pt)) continue;
                DrawRect(new Rect2(pt - new Vector2(7, 7), new Vector2(14, 14)), S.Unknown, false, 1.8f);
                DrawString(font, pt + new Vector2(10f, 4f), $"[CIC] {tr.Name} TQ{tr.Tq}", HorizontalAlignment.Left, -1, 10, S.Unknown);
            }
        }
    }

    // -------------------------------------------------------------------------
    // Air Wing & ATO Phase 5: Standing Orbits, EW Corridor Wedges, BVR Pitbull Vectors
    // -------------------------------------------------------------------------

    private void DrawAirWingAtoLayer(Font font, int playerSide)
    {
        // 1. Live orbit drag preview
        if (_draggingOrbit && GetOrbitPlacementMode != null)
        {
            var om = GetOrbitPlacementMode();
            DrawRacetrackOrbit(_orbitStart, _orbitCurrent, $"{om.kind.ToString().ToUpperInvariant()} (DRAG)", S.RouteCyan, font);
        }

        // 2. Active ATO standing orbit racetracks
        var sched = AtoScheduler.Current;
        if (sched != null)
        {
            foreach (var m in sched.Missions)
            {
                if (m == null || !m.Active || m.Side != playerSide) continue;
                Color col = m.Kind switch
                {
                    AtoMissionKind.AewCecOrbit => S.Friendly,
                    AtoMissionKind.BarcapStation => S.RouteCyan,
                    AtoMissionKind.TankerTrack => S.HealthGood,
                    _ => S.Unknown,
                };
                string tag = m.Kind switch
                {
                    AtoMissionKind.AewCecOrbit => "AEW",
                    AtoMissionKind.BarcapStation => "CAP",
                    AtoMissionKind.TankerTrack => "AAR",
                    _ => "ASW",
                };
                string status = m.ActiveEntries.Count > 0 ? "ACTIVE"
                    : m.ReliefEntries.Count > 0 ? "RELIEF"
                    : "GAP";
                DrawRacetrackOrbit(m.OrbitAnchorA, m.OrbitAnchorB, $"{tag} · {m.Name} [{status}]", col, font);
            }
        }

        // 3. Active StandoffEwPod jamming corridor wedges
        foreach (var pod in StandoffEwPod.All)
        {
            if (pod == null || !IsInstanceValid(pod) || !pod.Working) continue;
            Vector3 origin = (pod.HostAircraft != null && IsInstanceValid(pod.HostAircraft)
                ? pod.HostAircraft.GlobalPosition
                : pod.GlobalPosition) with { Y = 6f };

            float centerRad = Mathf.DegToRad(pod.AimAzimuthDeg);
            float halfRad = Mathf.DegToRad(Mathf.Clamp(pod.BeamHalfWidthDeg, 5f, 75f));
            float visualLenM = Mathf.Min(pod.MaxRangeM, 28_000f);

            const int steps = 10;
            var poly = new List<Vector2>();
            if (!Project(origin, out Vector2 o2)) continue;
            poly.Add(o2);

            bool ok = true;
            for (int i = 0; i <= steps; i++)
            {
                float a = centerRad - halfRad + (2f * halfRad * i / steps);
                Vector3 dir = new(Mathf.Sin(a), 0f, -Mathf.Cos(a));
                if (!Project(origin + dir * visualLenM, out Vector2 rim)) { ok = false; break; }
                poly.Add(rim);
            }

            if (ok && poly.Count >= 4)
            {
                Color fill = pod.Side == playerSide
                    ? new Color(1.00f, 0.72f, 0.22f, 0.14f)
                    : new Color(1.00f, 0.28f, 0.62f, 0.14f);
                Color edge = new(fill.R, fill.G, fill.B, 0.78f);
                DrawColoredPolygon(poly.ToArray(), fill);
                DrawDashedLine(poly[0], poly[1], edge, 1.5f, 8f);
                DrawDashedLine(poly[0], poly[^1], edge, 1.5f, 8f);
                for (int i = 1; i < poly.Count - 1; i++)
                    DrawLine(poly[i], poly[i + 1], edge, 1.4f, true);

                Vector2 midRim = poly[poly.Count / 2];
                Vector2 lblPos = o2.Lerp(midRim, 0.55f);
                DrawString(font, lblPos, $"EW JAM ±{pod.BeamHalfWidthDeg:0}°", HorizontalAlignment.Left, -1, 10, edge);
            }
        }

        // 4. BVR AAM vectors (with high-contrast PITBULL callout when active seeker is hot)
        foreach (var aam in AamMissile.All)
        {
            if (aam == null || !IsInstanceValid(aam) || !aam.Alive) continue;
            if (!Project(aam.GlobalPosition, out Vector2 mPt)) continue;

            Color col = aam.PitbullActive
                ? S.Hostile
                : (aam.LaunchSide == playerSide ? S.Friendly : S.Unknown);

            // Missile diamond & velocity vector
            DrawPolyline(new[]
            {
                mPt + new Vector2(0, -5), mPt + new Vector2(5, 0),
                mPt + new Vector2(0, 5), mPt + new Vector2(-5, 0), mPt + new Vector2(0, -5)
            }, col, 1.6f, true);

            if (aam.Velocity.LengthSquared() > 1f)
            {
                Vector3 tipWorld = aam.GlobalPosition + aam.Velocity.Normalized() * 1400f;
                if (Project(tipWorld, out Vector2 tipPt))
                    DrawLine(mPt, tipPt, col, 1.8f, true);
            }

            if (aam.PitbullActive)
            {
                Node3D tgt = (Node3D)aam.TargetAircraft ?? aam.TargetNode;
                if (tgt != null && IsInstanceValid(tgt) && Project(tgt.GlobalPosition, out Vector2 tPt))
                    DrawDashedLine(mPt, tPt, new Color(S.Hostile.R, S.Hostile.G, S.Hostile.B, 0.85f), 1.6f, 6f);

                DrawArc(mPt, 9f + Mathf.Sin(_pulse * 8f) * 2f, 0f, Mathf.Tau, 16, S.Hostile, 1.4f, true);
                string tag = $"PITBULL · {aam.Settings?.ShortName ?? "AAM"}";
                DrawString(font, mPt + new Vector2(12f, -4f), tag, HorizontalAlignment.Left, -1, 10, S.Hostile);
            }
        }
    }

    private void DrawRacetrackOrbit(Vector3 anchorA, Vector3 anchorB, string label, Color col, Font font)
    {
        Vector3 a = anchorA with { Y = 5f };
        Vector3 b = anchorB with { Y = 5f };
        Vector3 delta = b - a;
        float len = delta.Length();
        if (len < 150f)
        {
            b = a + new Vector3(1200f, 0f, 0f);
            delta = b - a;
            len = delta.Length();
        }
        Vector3 along = delta / len;
        Vector3 across = new(-along.Z, 0f, along.X);
        float radius = Mathf.Clamp(len * 0.22f, 350f, 1800f);

        const int arcSteps = 8;
        var pts = new List<Vector2>();
        for (int i = 0; i <= arcSteps; i++)
        {
            float ang = -Mathf.Pi * 0.5f + Mathf.Pi * i / arcSteps;
            Vector3 p = b + along * (Mathf.Cos(ang) * radius) + across * (Mathf.Sin(ang) * radius);
            if (Project(p, out Vector2 sp)) pts.Add(sp);
        }
        for (int i = 0; i <= arcSteps; i++)
        {
            float ang = Mathf.Pi * 0.5f + Mathf.Pi * i / arcSteps;
            Vector3 p = a + along * (Mathf.Cos(ang) * radius) + across * (Mathf.Sin(ang) * radius);
            if (Project(p, out Vector2 sp)) pts.Add(sp);
        }

        if (pts.Count < 4) return;

        Color fill = new(col.R, col.G, col.B, 0.08f);
        Color edge = new(col.R, col.G, col.B, 0.82f);
        DrawColoredPolygon(pts.ToArray(), fill);
        for (int i = 0; i < pts.Count; i++)
            DrawDashedLine(pts[i], pts[(i + 1) % pts.Count], edge, 1.5f, 8f);

        Vector3 mid = (a + b) * 0.5f;
        if (Project(mid, out Vector2 mPt))
            DrawString(font, mPt + new Vector2(-42f, 4f), label, HorizontalAlignment.Left, -1, 10, edge);
    }
}
