using System;
using Godot;
using NavalWargame.Sensors.Radar;
using NavalWargame.Sensors.Sonar;
using NavalWargame.Ships.Mobility;
using NavalWargame.Ships.Wsm;
using NavalWargame.Weapons.Doctrine;

namespace NavalWargame.Ships.Orders;

/// <summary>
/// Autonomous CWC OPTASK mission executor attached to a <see cref="Ship"/> (or <see cref="Submarine"/>).
/// Implements Command by Negation: executes its assigned <see cref="OptaskOrder"/> autonomously
/// (<see cref="OptaskMissionKind.BarrierPatrol"/>, <see cref="OptaskMissionKind.AswProsecutionBox"/>,
/// <see cref="OptaskMissionKind.EscortClf"/>, <see cref="OptaskMissionKind.TransitAndStage"/>),
/// and immediately pauses (<see cref="OverriddenByCommander"/> = true) whenever the commander issues
/// any manual move/attack/clear order until <see cref="ResumeOptask"/> is called.
/// </summary>
public partial class OptaskExecutor : Node
{
    public Ship Ship { get; set; }
    public OptaskOrder ActiveOrder { get; private set; }
    public bool OverriddenByCommander { get; private set; }
    public string OverrideReason { get; private set; } = "";
    public int LegIndex { get; private set; }
    public int LegsCompleted { get; private set; }
    public bool ProsecutingContact { get; private set; }
    public RadarTrack EngagedTrack { get; private set; }
    public bool ArrivedAtStage { get; private set; }
    public bool IsExecuting => ActiveOrder != null && !OverriddenByCommander && Ship != null && IsInstanceValid(Ship) && !Ship.Sunk;

    /// <summary>True while <see cref="OptaskExecutor"/> itself is writing waypoints/speed onto <see cref="Ship"/> so it does not self-trigger commander override.</summary>
    internal bool ApplyingInternalOrder { get; private set; }

    public event Action<OptaskExecutor, int> LegCompleted;
    public event Action<OptaskExecutor, string> CommanderOverridden;
    public event Action<OptaskExecutor, RadarTrack> HostileTrackEngaged;

    private Vector3[] _boxCorners;

    public static OptaskExecutor Find(Ship ship)
    {
        if (ship == null || !IsInstanceValid(ship)) return null;
        int n = ship.GetChildCount();
        for (int i = 0; i < n; i++)
            if (ship.GetChild(i) is OptaskExecutor ex) return ex;
        return null;
    }

    public static OptaskExecutor For(Ship ship)
    {
        if (ship == null || !IsInstanceValid(ship)) return null;
        if (Find(ship) is { } existing) return existing;
        var ex = new OptaskExecutor { Name = "OptaskExecutor", Ship = ship };
        ship.AddChild(ex);
        return ex;
    }

    public override void _Ready()
    {
        Ship ??= GetParent() as Ship;
    }

    /// <summary>Assigns a new standing CWC OPTASK mission and begins autonomous execution immediately.</summary>
    public void Assign(OptaskOrder order)
    {
        ActiveOrder = order;
        OverriddenByCommander = false;
        OverrideReason = "";
        LegIndex = 0;
        LegsCompleted = 0;
        ProsecutingContact = false;
        EngagedTrack = null;
        ArrivedAtStage = false;
        _boxCorners = null;

        if (order == null || Ship == null || !IsInstanceValid(Ship) || Ship.Sunk) return;

        if (order.Kind == OptaskMissionKind.BarrierPatrol)
        {
            // Start by heading to whichever endpoint is farther so a ship spawned near PointA heads to PointB first
            Vector3 flat = Ship.GlobalPosition with { Y = 0f };
            LegIndex = flat.DistanceSquaredTo(order.PointA) < flat.DistanceSquaredTo(order.PointB) ? 1 : 0;
        }
        else if (order.Kind == OptaskMissionKind.AswProsecutionBox)
        {
            _boxCorners = BuildBoxCorners(order.Bounds);
            LegIndex = 0;
        }

        ApplyCurrentLegImmediate();
    }

    public void ClearOptask()
    {
        ActiveOrder = null;
        OverriddenByCommander = false;
        OverrideReason = "";
        ProsecutingContact = false;
        EngagedTrack = null;
        ArrivedAtStage = false;
    }

    /// <summary>Command by Negation: pauses autonomous OPTASK execution when the commander issues a manual order.</summary>
    public void NotifyCommanderOverride(string reason = "manual order")
    {
        if (ApplyingInternalOrder || ActiveOrder == null) return;
        if (OverriddenByCommander) return;
        OverriddenByCommander = true;
        OverrideReason = reason ?? "manual order";
        ProsecutingContact = false;
        CommanderOverridden?.Invoke(this, OverrideReason);
    }

    /// <summary>Resumes the paused standing OPTASK mission after a commander override.</summary>
    public bool ResumeOptask()
    {
        if (ActiveOrder == null || Ship == null || !IsInstanceValid(Ship) || Ship.Sunk) return false;
        OverriddenByCommander = false;
        OverrideReason = "";
        ApplyCurrentLegImmediate();
        return true;
    }

    /// <summary>Pure-C# helper: evaluates BarrierPatrol leg transition when within <paramref name="turnRadiusM"/> of the active endpoint.</summary>
    public static int EvaluateBarrierLeg(Vector3 currentPos, Vector3 pointA, Vector3 pointB, int currentLeg, float turnRadiusM, out bool reversed)
    {
        Vector3 target = currentLeg == 0 ? pointA : pointB;
        float dist = new Vector2(target.X - currentPos.X, target.Z - currentPos.Z).Length();
        if (dist <= turnRadiusM)
        {
            reversed = true;
            return currentLeg == 0 ? 1 : 0;
        }
        reversed = false;
        return currentLeg;
    }

    /// <summary>Pure-C# helper: computes passive-quiet ASW prosecution speed below cavitation threshold.</summary>
    public static float ComputeQuietAswSpeedKn(float searchSpeedKn, float depthMeters, bool isSubmarine, WsmRules rules = null)
    {
        rules ??= WsmRules.Load();
        float cavKn = SonarModel.CavitationSpeedKnots(depthMeters, isSubmarine, SonarRules.Load());
        return Mathf.Clamp(Mathf.Min(searchSpeedKn, cavKn - rules.AswQuietMarginKn), 2f, searchSpeedKn);
    }

    public override void _Process(double delta)
    {
        if (!IsExecuting) return;
        if (Ship.Unrep != null && Ship.Unrep.IsStationKeeping) return;

        var rules = WsmRules.Load();
        switch (ActiveOrder.Kind)
        {
            case OptaskMissionKind.BarrierPatrol:
                StepBarrierPatrol(rules);
                break;
            case OptaskMissionKind.AswProsecutionBox:
                StepAswProsecutionBox(rules);
                break;
            case OptaskMissionKind.EscortClf:
                StepEscortClf();
                break;
            case OptaskMissionKind.TransitAndStage:
                StepTransitAndStage(rules);
                break;
        }
    }

    private void ApplyCurrentLegImmediate()
    {
        if (!IsExecuting) return;
        var rules = WsmRules.Load();
        switch (ActiveOrder.Kind)
        {
            case OptaskMissionKind.BarrierPatrol:
                Vector3 target = LegIndex == 0 ? ActiveOrder.PointA : ActiveOrder.PointB;
                IssueInternalMove(target, ActiveOrder.SpeedKn);
                break;
            case OptaskMissionKind.AswProsecutionBox:
                _boxCorners ??= BuildBoxCorners(ActiveOrder.Bounds);
                IssueInternalMove(_boxCorners[LegIndex % _boxCorners.Length], ActiveOrder.SpeedKn);
                break;
            case OptaskMissionKind.EscortClf:
                StepEscortClf();
                break;
            case OptaskMissionKind.TransitAndStage:
                float cruiseKn = ActiveOrder.SpeedKn > 0.1f ? ActiveOrder.SpeedKn : (Ship.Fuel?.CruiseKnots ?? 15f);
                IssueInternalMove(ActiveOrder.Destination, cruiseKn);
                break;
        }
    }

    private void StepBarrierPatrol(WsmRules rules)
    {
        int nextLeg = EvaluateBarrierLeg(Ship.GlobalPosition, ActiveOrder.PointA, ActiveOrder.PointB, LegIndex, rules.WaypointTurnRadiusM, out bool reversed);
        if (reversed)
        {
            LegIndex = nextLeg;
            LegsCompleted++;
            LegCompleted?.Invoke(this, LegsCompleted);
        }

        Vector3 dest = LegIndex == 0 ? ActiveOrder.PointA : ActiveOrder.PointB;
        EnsureInternalWaypoint(dest, ActiveOrder.SpeedKn);

        // Engage confirmed hostile tracks within weapons range per ROE/doctrine
        EngagedTrack = null;
        if (!ActiveOrder.EngageHostile) return;

        RadarTrack best = null;
        float bestDist = float.MaxValue;
        var roeRules = RoeRules.Load();
        foreach (var tr in TrackFiles.Of(Ship.Side))
        {
            if (tr == null || tr.State == TrackState.Tentative) continue;
            if (!TrackFiles.CanUnitSeeTrack(Ship, tr, out _)) continue;
            float d = new Vector2(tr.Position.X - Ship.GlobalPosition.X, tr.Position.Z - Ship.GlobalPosition.Z).Length();
            if (d > ActiveOrder.EngageRangeM) continue;
            if (roeRules.Enforced && !RoeEvaluator.CanEngage(Ship, tr, out _)) continue;
            if (tr.Disposition == TrackDisposition.Friendly || tr.Disposition == TrackDisposition.Neutral) continue;
            if (d < bestDist) { bestDist = d; best = tr; }
        }
        if (best != null)
        {
            EngagedTrack = best;
            HostileTrackEngaged?.Invoke(this, best);
        }
    }

    private void StepAswProsecutionBox(WsmRules rules)
    {
        _boxCorners ??= BuildBoxCorners(ActiveOrder.Bounds);

        // Check for submerged / passive sonar contact inside or near the box
        RadarTrack subContact = null;
        float bestDist = float.MaxValue;
        foreach (var tr in TrackFiles.Of(Ship.Side))
        {
            if (tr == null || tr.Echo?.Ship == null || tr.Echo.Ship.Side == Ship.Side) continue;
            bool isSub = tr.Echo.Ship is Submarine;
            if (!isSub && tr.Category != TrackCategory.Surface) continue;
            Vector2 p2 = new(tr.Position.X, tr.Position.Z);
            if (!ActiveOrder.Bounds.Grow(4000f).HasPoint(p2)) continue;
            float d = new Vector2(tr.Position.X - Ship.GlobalPosition.X, tr.Position.Z - Ship.GlobalPosition.Z).Length();
            if (isSub && d < bestDist) { bestDist = d; subContact = tr; }
        }

        if (subContact != null)
        {
            ProsecutingContact = true;
            float depth = Ship is Submarine sub ? sub.CurrentDepthMeters : 5f;
            float quietKn = ComputeQuietAswSpeedKn(ActiveOrder.SpeedKn, depth, Ship is Submarine, rules);
            EnsureInternalWaypoint(subContact.Position with { Y = 0f }, quietKn);
            return;
        }

        ProsecutingContact = false;
        Vector3 corner = _boxCorners[LegIndex % _boxCorners.Length];
        float dCorner = new Vector2(corner.X - Ship.GlobalPosition.X, corner.Z - Ship.GlobalPosition.Z).Length();
        if (dCorner <= rules.WaypointTurnRadiusM)
        {
            LegIndex = (LegIndex + 1) % _boxCorners.Length;
            LegsCompleted++;
            LegCompleted?.Invoke(this, LegsCompleted);
            corner = _boxCorners[LegIndex];
        }
        EnsureInternalWaypoint(corner, ActiveOrder.SpeedKn);
    }

    private void StepEscortClf()
    {
        var clf = ActiveOrder.ClfTarget;
        if (clf == null || !IsInstanceValid(clf) || clf.Ship == null || !IsInstanceValid(clf.Ship) || clf.Ship.Sunk)
            return;

        float absBrgRad = Mathf.DegToRad(clf.Ship.CurrentHeadingDeg + ActiveOrder.ScreenBearingDeg);
        Vector3 offset = new Vector3(Mathf.Sin(absBrgRad), 0f, -Mathf.Cos(absBrgRad)) * ActiveOrder.ScreenRadiusM;
        Vector3 station = (clf.Ship.GlobalPosition + offset) with { Y = 0f };
        float dist = new Vector2(station.X - Ship.GlobalPosition.X, station.Z - Ship.GlobalPosition.Z).Length();

        float clfKn = clf.Ship.Speed / MobilitySettings.Knot;
        float orderKn = dist > 250f
            ? Mathf.Clamp(clfKn + dist * 0.008f, Mathf.Max(clfKn, 6f), Ship.MaxSpeedKnots)
            : Mathf.Max(clfKn, 0f);
        EnsureInternalWaypoint(station, orderKn);
    }

    private void StepTransitAndStage(WsmRules rules)
    {
        float dist = new Vector2(ActiveOrder.Destination.X - Ship.GlobalPosition.X, ActiveOrder.Destination.Z - Ship.GlobalPosition.Z).Length();
        if (dist <= rules.WaypointTurnRadiusM)
        {
            ArrivedAtStage = true;
            ApplyingInternalOrder = true;
            try
            {
                Ship.MoveWaypoints.Clear();
                Ship.OrderSpeedKnots(0f);
            }
            finally { ApplyingInternalOrder = false; }
            return;
        }

        ArrivedAtStage = false;
        float cruiseKn = ActiveOrder.SpeedKn > 0.1f ? ActiveOrder.SpeedKn : (Ship.Fuel?.CruiseKnots ?? 15f);
        EnsureInternalWaypoint(ActiveOrder.Destination, cruiseKn);
    }

    private void EnsureInternalWaypoint(Vector3 dest, float speedKn)
    {
        bool needWp = Ship.MoveWaypoints.Count == 0 || Ship.MoveWaypoints[0].DistanceSquaredTo(dest) > 400f;
        if (needWp)
            IssueInternalMove(dest, speedKn);
        else
        {
            ApplyingInternalOrder = true;
            try { Ship.OrderSpeedKnots(speedKn); }
            finally { ApplyingInternalOrder = false; }
        }
    }

    private void IssueInternalMove(Vector3 dest, float speedKn)
    {
        ApplyingInternalOrder = true;
        try
        {
            Ship.ClearIndividualMoveOrders();
            Ship.LeaveFormation();
            Ship.MoveWaypoints.Add(dest with { Y = 0f });
            Ship.OrderSpeedKnots(speedKn);
        }
        finally { ApplyingInternalOrder = false; }
    }

    private static Vector3[] BuildBoxCorners(Rect2 bounds)
    {
        float minX = bounds.Position.X;
        float maxX = bounds.End.X;
        float minZ = bounds.Position.Y;
        float maxZ = bounds.End.Y;
        if (maxX - minX < 400f) { float cx = 0.5f * (minX + maxX); minX = cx - 200f; maxX = cx + 200f; }
        if (maxZ - minZ < 400f) { float cz = 0.5f * (minZ + maxZ); minZ = cz - 200f; maxZ = cz + 200f; }
        return new[]
        {
            new Vector3(minX, 0f, minZ),
            new Vector3(maxX, 0f, minZ),
            new Vector3(maxX, 0f, maxZ),
            new Vector3(minX, 0f, maxZ),
        };
    }
}
