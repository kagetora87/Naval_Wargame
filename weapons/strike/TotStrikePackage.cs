using System;
using System.Collections.Generic;
using Godot;
using NavalWargame.Aircraft;
using NavalWargame.Sensors.Radar;
using NavalWargame.Ships;
using NavalWargame.Vehicles;
using NavalWargame.Weapons.Decoys;

namespace NavalWargame.Weapons.Strike;

/// <summary>How multiple shooters inside one numbered Fire Mission / Strike Package synchronize execution.</summary>
public enum StrikeCoordinationMode
{
    /// <summary>Staggers each shooter's launch time so all main salvos arrive on target simultaneously (with optional precursor offsets).</summary>
    TimeOnTarget = 0,
    /// <summary>Fires all shooters in the numbered Fire Mission simultaneously the moment the player clicks Execute.</summary>
    SimultaneousLaunch = 1,
}

/// <summary>Lifecycle state of a numbered Fire Mission / TOT Strike Package.</summary>
public enum StrikePackageState
{
    Staged = 0,
    Executing = 1,
    Completed = 2,
    Cancelled = 3,
}

/// <summary>Execution state of one platform's order inside a <see cref="TotStrikePackage"/>.</summary>
public enum ShooterOrderState
{
    Pending = 0,
    Scheduled = 1,
    Launched = 2,
    Aborted = 3,
    Cancelled = 4,
}

/// <summary>
/// One platform's strike or decoy-precursor order inside a <see cref="TotStrikePackage"/>.
/// Supports <see cref="Ship"/> (surface/sub <see cref="NsmLauncher"/>), <see cref="Aircraft.Aircraft"/>
/// (<see cref="P8Launcher"/> or MALD precursor), and <see cref="NmesisVehicle"/>.
/// </summary>
public sealed class ShooterOrder
{
    public int Id;
    public string Label = "";

    // Platform references (set one)
    public Ship Ship;
    public Aircraft.Aircraft Aircraft;
    public NmesisVehicle Nmesis;
    /// <summary>Optional explicit launcher node (auto-discovered on platform if null).</summary>
    public NsmLauncher ExplicitNsmLauncher;
    public P8Launcher ExplicitP8Launcher;
    /// <summary>Pure-math test position override when no scene node is attached.</summary>
    public Vector3? PositionOverride;

    // Target (defaults to package TargetTrack / FallbackTargetPoint if null)
    public RadarTrack TargetTrack;
    public Vector3? FallbackTargetPoint;

    // Ordnance: either strike missile (NsmSettings) or decoy/OWA precursor (DecoyDroneSettings)
    public NsmSettings WeaponSettings;
    public DecoyDroneSettings DecoySettings;
    public bool IsDecoyPrecursor => DecoySettings != null;

    public int SalvoCount = 1;
    public readonly List<Vector3> Waypoints = new();
    /// <summary>Desired arrival offset relative to package TOT (s), e.g. -15 s for a MALD/SEAD precursor wave.</summary>
    public float ArrivalOffsetSec;
    /// <summary>Optional cruise speed override (m/s); &lt;= 0 uses DecoySettings.CruiseSpeedMps or RouteRules.PlanningSpeed.</summary>
    public float CruiseSpeedOverrideMps;
    /// <summary>Optional launch prep override (s); &lt; 0 auto-resolves from platform launcher prep delay.</summary>
    public float LaunchPrepOverrideSec = -1f;

    public MissileGuidanceMode? GuidanceMode;
    public MissileTerminalProfile? TerminalProfile;
    public bool? HomeOnJam;
    public float? SeekerOnDistance;

    // Computed schedule fields
    public float PathLengthM { get; internal set; }
    public float FlightTimeSec { get; internal set; }
    public float LaunchPrepSec { get; internal set; }
    public double LaunchAtTime { get; internal set; }
    public double PredictedArrivalTime { get; internal set; }
    public Vector3 PredictedAimpoint { get; internal set; }

    // Runtime state
    public ShooterOrderState State = ShooterOrderState.Pending;
    public string StatusReason = "";
    public readonly List<Node3D> LaunchedProjectiles = new();

    public Node3D PlatformNode =>
        Ship != null && GodotObject.IsInstanceValid(Ship) ? Ship
        : Aircraft != null && GodotObject.IsInstanceValid(Aircraft) ? Aircraft
        : Nmesis != null && GodotObject.IsInstanceValid(Nmesis) ? Nmesis
        : null;

    public Vector3 ShooterPosition =>
        PositionOverride ?? PlatformNode?.GlobalPosition ?? Vector3.Zero;

    public int Side =>
        Ship != null && GodotObject.IsInstanceValid(Ship) ? Ship.Side
        : Aircraft != null && GodotObject.IsInstanceValid(Aircraft) ? Aircraft.Side
        : Nmesis != null && GodotObject.IsInstanceValid(Nmesis) ? Nmesis.Side
        : 0;

    public string DisplayName
    {
        get
        {
            if (!string.IsNullOrEmpty(Label)) return Label;
            string pName = PlatformNode?.Name.ToString() ?? "Shooter";
            string wName = DecoySettings?.ShortName ?? WeaponSettings?.ShortName ?? "NSM";
            return $"{pName} · {wName} ×{SalvoCount}";
        }
    }

    public float ResolveCruiseSpeedMps()
    {
        if (CruiseSpeedOverrideMps > 1f) return CruiseSpeedOverrideMps;
        if (DecoySettings != null) return Mathf.Max(DecoySettings.CruiseSpeedMps, 20f);
        return Mathf.Max(RouteRules.Load().PlanningSpeed, 50f);
    }

    public float ResolveLaunchPrepSec()
    {
        if (LaunchPrepOverrideSec >= 0f) return LaunchPrepOverrideSec;
        if (IsDecoyPrecursor) return 0f;
        if (Ship != null && GodotObject.IsInstanceValid(Ship)) return NsmLauncher.OrderToIgnition;
        if (Aircraft != null && GodotObject.IsInstanceValid(Aircraft))
            return (WeaponSettings ?? NsmSettings.Harpoon).AirDropTime;
        if (Nmesis != null && GodotObject.IsInstanceValid(Nmesis))
            return Nmesis.LauncherState == NmesisLauncherState.Ready ? 1.5f : 11.5f;
        return NsmLauncher.OrderToIgnition;
    }
}

/// <summary>
/// Multi-platform coordinated strike package / numbered Fire Mission ("Fire Mission 01", ...).
/// Supports both <see cref="StrikeCoordinationMode.TimeOnTarget"/> (staggered launches for simultaneous
/// arrival, with optional MALD precursor offsets and iterative moving-target lead) and
/// <see cref="StrikeCoordinationMode.SimultaneousLaunch"/> (all shooters fire together on Execute).
/// </summary>
public sealed class TotStrikePackage
{
    public int MissionNumber = 1;
    public string MissionLabel => $"Fire Mission {MissionNumber:00}";
    public StrikeCoordinationMode CoordinationMode = StrikeCoordinationMode.TimeOnTarget;
    public StrikePackageState State = StrikePackageState.Staged;

    /// <summary>Default shared target track for orders that do not specify their own <see cref="ShooterOrder.TargetTrack"/>.</summary>
    public RadarTrack TargetTrack;
    /// <summary>Fallback world aimpoint when no <see cref="RadarTrack"/> is provided (BOL or pure-math tests).</summary>
    public Vector3? FallbackTargetPoint;

    /// <summary>Safety buffer (s) added ahead of the earliest required launch time when computing <see cref="TotTime"/>.</summary>
    public float BufferSec = 2.0f;

    public double TotTime { get; private set; }
    public readonly List<ShooterOrder> Orders = new();

    private int _nextOrderId = 1;

    public ShooterOrder AddOrder(ShooterOrder order)
    {
        if (order == null) return null;
        order.Id = _nextOrderId++;
        Orders.Add(order);
        return order;
    }

    public bool CancelOrder(ShooterOrder order)
    {
        if (order == null || !Orders.Contains(order)) return false;
        if (order.State == ShooterOrderState.Launched) return false;
        order.State = ShooterOrderState.Cancelled;
        order.StatusReason = "cancelled";
        return true;
    }

    public bool CancelOrderAt(int index) =>
        index >= 0 && index < Orders.Count && CancelOrder(Orders[index]);

    public void Scrap()
    {
        foreach (var o in Orders)
            if (o.State != ShooterOrderState.Launched)
            {
                o.State = ShooterOrderState.Cancelled;
                o.StatusReason = "mission scrapped";
            }
        State = StrikePackageState.Cancelled;
    }

    public float TimeToTot(double now) => Mathf.Max((float)(TotTime - now), 0f);

    /// <summary>
    /// Computes horizontal polyline path length (m) from <paramref name="start"/> through <paramref name="waypoints"/>
    /// to <paramref name="end"/>.
    /// </summary>
    public static float ComputePathLengthM(Vector3 start, IReadOnlyList<Vector3> waypoints, Vector3 end)
    {
        float sum = 0f;
        Vector2 cur = new(start.X, start.Z);
        if (waypoints != null)
        {
            for (int i = 0; i < waypoints.Count; i++)
            {
                Vector2 wp = new(waypoints[i].X, waypoints[i].Z);
                sum += cur.DistanceTo(wp);
                cur = wp;
            }
        }
        sum += cur.DistanceTo(new Vector2(end.X, end.Z));
        return sum;
    }

    /// <summary>Resolves the effective target track for <paramref name="order"/> (order override or package shared target).</summary>
    public RadarTrack EffectiveTrack(ShooterOrder order) => order?.TargetTrack ?? TargetTrack;

    /// <summary>Resolves target world position and horizontal velocity at <paramref name="leadSec"/> seconds in the future.</summary>
    public Vector3 ResolveTargetPoint(ShooterOrder order, float leadSec)
    {
        RadarTrack tr = EffectiveTrack(order);
        if (tr != null)
        {
            Vector3 pNow = TrackFiles.EstimateNow(tr);
            Vector3 v = tr.Velocity with { Y = 0f };
            return pNow + v * Mathf.Max(leadSec, 0f);
        }
        return order?.FallbackTargetPoint ?? FallbackTargetPoint ?? Vector3.Zero;
    }

    /// <summary>
    /// Computes exact per-shooter flight times, iterative moving-target intercept lead, <see cref="TotTime"/>,
    /// and individual <see cref="ShooterOrder.LaunchAtTime"/> values. Pure C# math (no scene nodes required).
    /// </summary>
    public void ComputeSchedule(double now)
    {
        double maxRequiredLead = 0.0;

        // First pass: compute flight time & iterative moving-target lead for every active order
        foreach (var o in Orders)
        {
            if (o.State == ShooterOrderState.Cancelled || o.State == ShooterOrderState.Aborted) continue;

            float speed = o.ResolveCruiseSpeedMps();
            float prep = o.ResolveLaunchPrepSec();
            Vector3 start = o.ShooterPosition;

            // Iterative lead for moving tracks (converges cleanly in 3 iterations)
            float estTime = 0f;
            Vector3 aim = ResolveTargetPoint(o, 0f);
            float pathLen = ComputePathLengthM(start, o.Waypoints, aim);
            for (int iter = 0; iter < 3; iter++)
            {
                estTime = prep + pathLen / speed;
                aim = ResolveTargetPoint(o, estTime);
                pathLen = ComputePathLengthM(start, o.Waypoints, aim);
            }

            o.LaunchPrepSec = prep;
            o.PathLengthM = pathLen;
            o.FlightTimeSec = pathLen / speed;
            o.PredictedAimpoint = aim;

            double requiredSpan = o.FlightTimeSec + o.LaunchPrepSec - o.ArrivalOffsetSec;
            if (requiredSpan > maxRequiredLead) maxRequiredLead = requiredSpan;
        }

        if (CoordinationMode == StrikeCoordinationMode.SimultaneousLaunch)
        {
            double latestArrival = now;
            foreach (var o in Orders)
            {
                if (o.State == ShooterOrderState.Cancelled || o.State == ShooterOrderState.Aborted) continue;
                o.LaunchAtTime = now;
                o.PredictedArrivalTime = now + o.LaunchPrepSec + o.FlightTimeSec;
                if (o.PredictedArrivalTime > latestArrival) latestArrival = o.PredictedArrivalTime;
            }
            TotTime = latestArrival;
        }
        else // TimeOnTarget
        {
            TotTime = now + maxRequiredLead + Mathf.Max(BufferSec, 0f);

            // Second pass: refine moving-target aimpoint at exact (TotTime + ArrivalOffsetSec - now) and set LaunchAtTime
            foreach (var o in Orders)
            {
                if (o.State == ShooterOrderState.Cancelled || o.State == ShooterOrderState.Aborted) continue;
                float speed = o.ResolveCruiseSpeedMps();
                float leadToArrival = Mathf.Max((float)(TotTime + o.ArrivalOffsetSec - now), 0f);
                Vector3 aim = ResolveTargetPoint(o, leadToArrival);
                float pathLen = ComputePathLengthM(o.ShooterPosition, o.Waypoints, aim);
                o.PathLengthM = pathLen;
                o.FlightTimeSec = pathLen / speed;
                o.PredictedAimpoint = aim;
                o.LaunchAtTime = Math.Max(now, TotTime + o.ArrivalOffsetSec - o.FlightTimeSec - o.LaunchPrepSec);
                o.PredictedArrivalTime = o.LaunchAtTime + o.LaunchPrepSec + o.FlightTimeSec;
            }
        }
    }
}
