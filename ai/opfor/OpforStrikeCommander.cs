using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Godot;
using NavalWargame.Aircraft;
using NavalWargame.Sensors.Radar;
using NavalWargame.Ships;
using NavalWargame.Ships.Hulls;
using NavalWargame.Vehicles;
using NavalWargame.Weapons;
using NavalWargame.Weapons.Damage;
using NavalWargame.Weapons.Decoys;
using NavalWargame.Weapons.Strike;

namespace NavalWargame.Ai.Opfor;

/// <summary>
/// Red Operational Strike Commander (Slice 4 Phase 3):
/// builds and executes doctrine-sized multi-axis <see cref="TotStrikePackage"/> raids
/// (precursor drone/decoy wave + synchronized main AShM wave) during <see cref="OpforPosture.StrikeCommit"/>,
/// and dispatches fast counter-battery strikes onto observed Blue EABO launch datums / coastal radar fixes.
/// <para>
/// Strictly Fog-of-War isolated: reads ONLY <see cref="OpforPicture"/>, <see cref="OpforDirector"/>,
/// and Red-side launchers. Reuses <see cref="TotStrikePackage"/> and <see cref="TotScheduler"/> directly.
/// </para>
/// </summary>
public partial class OpforStrikeCommander : Node
{
    public static OpforStrikeCommander Current { get; private set; }

    /// <summary>Reusable Kill-Web Phase 5 TOT scheduler executing Red strike and counter-battery packages.</summary>
    public readonly TotScheduler Scheduler = new();

    public readonly List<TotStrikePackage> StrikePackages = new();
    public readonly List<TotStrikePackage> CounterBatteryPackages = new();

    public event Action<TotStrikePackage, OpforContact> StrikePackageScheduled;
    public event Action<TotStrikePackage, OpforContact, Vector3> CounterBatteryScheduled;

    private readonly Dictionary<ulong, double> _lastStrikeSec = new();
    private readonly Dictionary<ulong, double> _lastCounterBatterySec = new();
    private float _evalTimer;

    public override void _EnterTree() => Current = this;

    public override void _ExitTree()
    {
        if (Current == this) Current = null;
    }

    public override void _Process(double delta)
    {
        var rules = OpforRules.Load();
        if (!rules.Enabled) return;

        Node world = GetParent();
        Scheduler.Tick((float)delta, world);

        _evalTimer += (float)delta;
        float interval = Mathf.Max(rules.UpdateIntervalSec, 0.2f);
        if (_evalTimer < interval) return;
        _evalTimer = 0f;

        var director = OpforDirector.Current;
        if (director == null) return;

        EvaluateLive(director, world, rules);
    }

    /// <summary>
    /// Runs one evaluation pass against <paramref name="director"/>'s honest <see cref="OpforPicture"/>:
    /// schedules counter-battery against observed EABO launch datums / coastal radars, and during
    /// <see cref="OpforPosture.StrikeCommit"/> builds a multi-axis TOT saturation package on the priority HVU/target.
    /// </summary>
    public void EvaluateLive(OpforDirector director, Node world, OpforRules rules = null)
    {
        if (director == null || world == null) return;
        rules ??= OpforRules.Load();

        // 1. Fast counter-battery against observed Blue EABO LaunchDatums or coastal EaboSites
        EvaluateCounterBattery(director.Picture, world, rules);

        // 2. Main coordinated multi-axis TOT raid when in StrikeCommit or Exploitation
        if (director.Posture is OpforPosture.StrikeCommit or OpforPosture.Exploitation)
            EvaluateMainStrike(director, world, rules);
    }

    // -------------------------------------------------------------------------
    // Pure-C# Rule Helpers (no scene nodes required; directly unit-tested in Part A)
    // -------------------------------------------------------------------------

    /// <summary>
    /// Selects the highest-priority fireable <see cref="IntelQuality.FirmTrack"/> contact in <paramref name="picture"/>.
    /// Priority: <see cref="EstimatedClass.HighValueUnit"/> &gt; <see cref="EstimatedClass.AirRelay"/> &gt;
    /// radiating <see cref="EstimatedClass.Escort"/> &gt; silent <see cref="EstimatedClass.Escort"/> &gt;
    /// <see cref="EstimatedClass.EaboSite"/> &gt; <see cref="EstimatedClass.Unknown"/>.
    /// </summary>
    public static OpforContact SelectStrikeTarget(OpforPicture picture)
    {
        if (picture == null) return null;

        OpforContact best = null;
        int bestTier = -1;

        foreach (var c in picture.Contacts)
        {
            if (!c.IsFireable || !c.HasPosition || c.Quality != IntelQuality.FirmTrack) continue;
            if (c.EstimatedClass == EstimatedClass.Submarine) continue;
            if (OpforBdaAndLogistics.Current?.IsSunkAssumed(c.ContactKey) == true) continue;

            int tier = TargetPriorityTier(c);
            if (best == null
                || tier > bestTier
                || (tier == bestTier && c.Link16Tq > best.Link16Tq)
                || (tier == bestTier && c.Link16Tq == best.Link16Tq && c.PositionErrorM < best.PositionErrorM)
                || (tier == bestTier && c.Link16Tq == best.Link16Tq
                    && Mathf.IsEqualApprox(c.PositionErrorM, best.PositionErrorM)
                    && c.LastUpdatedSec > best.LastUpdatedSec))
            {
                best = c;
                bestTier = tier;
            }
        }

        return best;
    }

    public static int TargetPriorityTier(OpforContact c) => c.EstimatedClass switch
    {
        EstimatedClass.HighValueUnit => 5,
        EstimatedClass.AirRelay => 4,
        EstimatedClass.Escort when c.IsEmittingNow || c.HadMilitaryEmitter => 3,
        EstimatedClass.Escort => 2,
        EstimatedClass.EaboSite => 1,
        _ => 0,
    };

    /// <summary>
    /// Computes doctrine-sized salvo count: <c>Ceil(EstimatedDefenseWeight * SaturationFactor)</c>,
    /// capped by <paramref name="availableMissiles"/> in range.
    /// </summary>
    public static int ComputeRequiredSalvo(OpforContact target, int availableMissiles, OpforRules rules = null)
    {
        if (target == null || availableMissiles <= 0) return 0;
        rules ??= OpforRules.Load();
        float weight = Mathf.Max(target.EstimatedDefenseWeight, 1f);
        float factor = Mathf.Max(rules.SaturationFactor, 0.25f);
        bool crippled = target.IsDegraded || (OpforBdaAndLogistics.Current?.IsCrippled(target.ContactKey) == true);
        if (crippled)
            factor *= Mathf.Clamp(rules.FinisherSalvoMultiplier, 0.25f, 1f);
        int desired = Mathf.Max(1, Mathf.CeilToInt(weight * factor));
        return Mathf.Min(desired, availableMissiles);
    }

    /// <summary>
    /// Generates per-shooter dogleg waypoints so missiles from <paramref name="shooterPositions"/> arrive at
    /// <paramref name="targetPos"/> along azimuths separated by at least <see cref="OpforRules.MultiAxisMinSeparationDeg"/>
    /// (default 45°) whenever ≥2 shooters participate.
    /// </summary>
    public static List<List<Vector3>> GenerateMultiAxisWaypoints(
        IReadOnlyList<Vector3> shooterPositions,
        Vector3 targetPos,
        OpforRules rules = null)
    {
        rules ??= OpforRules.Load();
        var result = new List<List<Vector3>>();
        if (shooterPositions == null || shooterPositions.Count == 0) return result;

        for (int i = 0; i < shooterPositions.Count; i++)
            result.Add(new List<Vector3>());

        if (shooterPositions.Count == 1) return result;

        float minSep = Mathf.Clamp(rules.MultiAxisMinSeparationDeg, 15f, 120f);
        var directBearings = new float[shooterPositions.Count];
        float minRangeM = float.MaxValue;

        for (int i = 0; i < shooterPositions.Count; i++)
        {
            directBearings[i] = BearingFromTargetDeg(targetPos, shooterPositions[i]);
            float d = (shooterPositions[i] - targetPos) with { Y = 0f } is Vector3 v ? v.Length() : 0f;
            if (d < minRangeM) minRangeM = d;
        }

        // If all shooter pairs are already separated by >= minSep, direct ingress already achieves multi-axis arrival
        bool alreadySeparated = true;
        for (int i = 0; i < directBearings.Length && alreadySeparated; i++)
            for (int j = i + 1; j < directBearings.Length; j++)
                if (AngularSeparationDeg(directBearings[i], directBearings[j]) < minSep)
                {
                    alreadySeparated = false;
                    break;
                }

        if (alreadySeparated) return result;

        // Otherwise fan ingress waypoints symmetrically around the circular mean bearing at doglegM from target
        float sumSin = 0f, sumCos = 0f;
        foreach (float b in directBearings)
        {
            float r = Mathf.DegToRad(b);
            sumSin += Mathf.Sin(r);
            sumCos += Mathf.Cos(r);
        }
        float meanDeg = WrapDeg(Mathf.RadToDeg(Mathf.Atan2(sumSin, sumCos)));

        // Order shooters by signed offset from mean bearing so trajectories never cross unnecessarily
        var indices = Enumerable.Range(0, shooterPositions.Count)
            .OrderBy(i => SignedAngleDiffDeg(meanDeg, directBearings[i]))
            .ToArray();

        float stepDeg = Mathf.Max(minSep + 25f, 70f);
        if (stepDeg * (indices.Length - 1) > 240f)
            stepDeg = 240f / Math.Max(indices.Length - 1, 1);

        float doglegM = Mathf.Clamp(rules.MultiAxisDoglegKm * 1000f, 2000f, Mathf.Max(minRangeM * 0.45f, 2000f));

        for (int rank = 0; rank < indices.Length; rank++)
        {
            int idx = indices[rank];
            float offsetDeg = (rank - (indices.Length - 1) * 0.5f) * stepDeg;
            float arrivalBearingDeg = WrapDeg(meanDeg + offsetDeg);
            float rad = Mathf.DegToRad(arrivalBearingDeg);

            Vector3 wp = new(
                targetPos.X + Mathf.Sin(rad) * doglegM,
                targetPos.Y,
                targetPos.Z - Mathf.Cos(rad) * doglegM);
            result[idx].Add(wp);
        }

        return result;
    }

    /// <summary>
    /// Computes the final arrival azimuth (compass degrees 0..360, measured from target back toward the final leg)
    /// for a shooter launching from <paramref name="shooterPos"/> through <paramref name="waypoints"/> to <paramref name="targetPos"/>.
    /// </summary>
    public static float ComputeArrivalAzimuthDeg(Vector3 shooterPos, IReadOnlyList<Vector3> waypoints, Vector3 targetPos)
    {
        Vector3 lastPoint = (waypoints != null && waypoints.Count > 0) ? waypoints[waypoints.Count - 1] : shooterPos;
        return BearingFromTargetDeg(targetPos, lastPoint);
    }

    /// <summary>Smallest unsigned angular difference (0..180 deg) between two compass bearings.</summary>
    public static float AngularSeparationDeg(float aDeg, float bDeg) =>
        Mathf.Abs(SignedAngleDiffDeg(aDeg, bDeg));

    /// <summary>True when <paramref name="worldPos"/> lies above sea level on an island landmass.</summary>
    public static bool IsInlandTarget(Vector3 worldPos) =>
        World.TerrainWorld.SampleGroundHeight(new Vector2(worldPos.X, worldPos.Z)) > 1.5f;

    /// <summary>True when <paramref name="ws"/> is a sea-skimming anti-ship missile (not land-attack Tomahawk).</summary>
    public static bool IsSeaSkimmingAntiShip(NsmSettings ws) =>
        ws == null || !ws.DisplayName.Contains("Tomahawk", StringComparison.OrdinalIgnoreCase);

    /// <summary>Samples terrain height along all legs of a missile route to detect island obstruction.</summary>
    public static bool IsRouteBlockedByLand(
        Vector3 from,
        IReadOnlyList<Vector3> waypoints,
        Vector3 to,
        float maxClearanceM = 14f)
    {
        if (World.TerrainWorld.Current == null || !GodotObject.IsInstanceValid(World.TerrainWorld.Current))
            return false;

        var pts = new List<Vector3>(2 + (waypoints?.Count ?? 0)) { from };
        if (waypoints != null) pts.AddRange(waypoints);
        pts.Add(to);

        for (int seg = 0; seg < pts.Count - 1; seg++)
        {
            var a = new Vector2(pts[seg].X, pts[seg].Z);
            var b = new Vector2(pts[seg + 1].X, pts[seg + 1].Z);
            float dist = a.DistanceTo(b);
            if (dist < 250f) continue;

            // Skip first 150 m (coastal TEL launch climb) and last 150 m (terminal engagement)
            float startFrac = seg == 0 ? Mathf.Min(150f / dist, 0.25f) : 0f;
            float endFrac = seg == pts.Count - 2 ? Mathf.Max(1f - 150f / dist, 0.75f) : 1f;
            int steps = Mathf.Clamp(Mathf.CeilToInt(dist / 200f), 4, 160);
            for (int k = 0; k <= steps; k++)
            {
                float t = Mathf.Lerp(startFrac, endFrac, k / (float)steps);
                if (World.TerrainWorld.SampleGroundHeight(a.Lerp(b, t)) > maxClearanceM)
                    return true;
            }
        }
        return false;
    }

    private static bool TryFindOverWaterDogleg(Vector3 from, Vector3 to, out List<Vector3> detour)
    {
        detour = null;
        Vector3 d = (to - from) with { Y = 0f };
        float dist = d.Length();
        if (dist < 1000f) return false;

        Vector3 mid = (from + to) * 0.5f;
        Vector3 perp = new Vector3(-d.Z, 0f, d.X).Normalized();
        float[] offsets = { 0.28f, -0.28f, 0.48f, -0.48f, 0.70f, -0.70f };
        foreach (float f in offsets)
        {
            Vector3 wp = mid + perp * (dist * f);
            wp.Y = 0f;
            if (IsInlandTarget(wp)) continue;
            var cand = new List<Vector3> { wp };
            if (!IsRouteBlockedByLand(from, cand, to))
            {
                detour = cand;
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Selects counter-battery candidates from <paramref name="picture"/>: contacts with a recorded
    /// <see cref="OpforLaunchDatum"/> or classified as <see cref="EstimatedClass.EaboSite"/>.
    /// </summary>
    public static List<OpforContact> SelectCounterBatteryTargets(OpforPicture picture)
    {
        var list = new List<OpforContact>();
        if (picture == null) return list;

        foreach (var c in picture.Contacts)
        {
            if (!c.HasPosition) continue;
            if (c.LaunchDatum.HasValue || c.EstimatedClass == EstimatedClass.EaboSite)
                list.Add(c);
        }

        list.Sort((a, b) =>
        {
            double ta = a.LaunchDatum?.TimestampSec ?? a.LastUpdatedSec;
            double tb = b.LaunchDatum?.TimestampSec ?? b.LastUpdatedSec;
            return tb.CompareTo(ta);
        });
        return list;
    }

    /// <summary>
    /// Returns the fixed aimpoint for a counter-battery strike: strictly the recorded
    /// <see cref="OpforLaunchDatum.ObservedOrigin"/> (or contact's last observed ESM/radar position),
    /// never a live ground-truth Blue vehicle position.
    /// </summary>
    public static Vector3 PlanCounterBatteryAimpoint(OpforContact contact)
    {
        if (contact == null) return Vector3.Zero;
        if (contact.LaunchDatum is { } datum) return datum.ObservedOrigin;
        return contact.EstimatedPosition;
    }

    // -------------------------------------------------------------------------
    // Live Strike & Counter-Battery Execution
    // -------------------------------------------------------------------------

    private void EvaluateMainStrike(OpforDirector director, Node world, OpforRules rules)
    {
        var target = SelectStrikeTarget(director.Picture);
        if (target == null || target.RadarTrack == null) return;

        if (_lastStrikeSec.TryGetValue(target.ContactKey, out double lastSec)
            && (Scheduler.Now - lastSec) < Mathf.Max(rules.StrikeReplanCooldownSec, 5f))
            return;

        // Don't double-schedule while an active strike package is already executing on this contact
        if (StrikePackages.Any(p => p.State == StrikePackageState.Executing && p.TargetTrack == target.RadarTrack))
            return;

        var shooters = CollectRedShooters(world, rules.RedSide, target.EstimatedPosition);
        bool targetOnLand = target.EstimatedClass == EstimatedClass.EaboSite || IsInlandTarget(target.EstimatedPosition);
        if (targetOnLand)
            shooters = shooters.Where(s => !IsSeaSkimmingAntiShip(s.WeaponSettings)).ToList();
        int totalAvail = shooters.Sum(s => s.ReadyCount);
        if (totalAvail <= 0) return;

        int requiredSalvo = ComputeRequiredSalvo(target, totalAvail, rules);
        if (requiredSalvo <= 0) return;

        // Allocate salvo across >= 2 separated shooters when available so we get a multi-axis TOT raid
        var selected = AllocateShooters(shooters, requiredSalvo);
        if (selected.Count == 0) return;

        var shooterPositions = selected.Select(s => s.Position).ToList();
        float planSpeed = Mathf.Max(RouteRules.Load().PlanningSpeed, 50f);
        float maxDistM = shooterPositions.Max(p => ((p - target.EstimatedPosition) with { Y = 0f }).Length());
        float estLeadSec = maxDistM / planSpeed + NsmLauncher.OrderToIgnition + 2.0f;
        Vector3 leadAim = target.EstimatedPosition + (target.EstimatedVelocity with { Y = 0f }) * estLeadSec;
        var multiAxisWps = GenerateMultiAxisWaypoints(shooterPositions, leadAim, rules);

        // Filter out sea-skimming anti-ship shooters whose route would slam into an intervening island;
        // attempt flanking dogleg waypoints around land before skipping a masked shooter.
        var viableOrders = new List<(RedShooterCandidate Shooter, List<Vector3> Waypoints)>();
        for (int i = 0; i < selected.Count; i++)
        {
            var s = selected[i];
            var wps = multiAxisWps[i];
            if (IsSeaSkimmingAntiShip(s.WeaponSettings) && IsRouteBlockedByLand(s.Position, wps, leadAim))
            {
                if (TryFindOverWaterDogleg(s.Position, leadAim, out var detour))
                    wps = detour;
                else
                    continue;
            }
            viableOrders.Add((s, wps));
        }
        if (viableOrders.Count == 0) return;

        var pkg = Scheduler.CreateStagedPackage(
            sharedTarget: target.RadarTrack,
            mode: StrikeCoordinationMode.TimeOnTarget,
            bufferSec: 2.0f);
        pkg.FallbackTargetPoint = target.EstimatedPosition;

        // Optional Precursor Wave (ArrivalOffsetSec = -15 s): Shahed-136 / MALD from Red SwarmLauncher
        if (rules.PrecursorWaveCount > 0)
        {
            var precursor = FindRedPrecursorLauncher(world, rules.RedSide, viableOrders[0].Shooter.Ship);
            if (precursor.PlatformShip != null)
            {
                pkg.AddOrder(new ShooterOrder
                {
                    Label = $"Red Precursor ({precursor.Settings.ShortName})",
                    Ship = precursor.PlatformShip,
                    PositionOverride = precursor.OriginPos,
                    DecoySettings = precursor.Settings,
                    SalvoCount = Mathf.Clamp(rules.PrecursorWaveCount, 1, 12),
                    ArrivalOffsetSec = rules.PrecursorArrivalOffsetSec,
                });
            }
        }

        // Main AShM Wave (ArrivalOffsetSec = 0 s): multi-axis waypoints from each viable shooter
        for (int i = 0; i < viableOrders.Count; i++)
        {
            var (s, wps) = viableOrders[i];
            var order = new ShooterOrder
            {
                Label = $"{s.Label} (Axis {i + 1})",
                Ship = s.Ship,
                Aircraft = s.Aircraft,
                Nmesis = s.Nmesis,
                ExplicitNsmLauncher = s.NsmLauncher,
                ExplicitP8Launcher = s.P8Launcher,
                WeaponSettings = s.WeaponSettings,
                SalvoCount = s.AllocatedSalvo,
                ArrivalOffsetSec = 0f,
            };
            order.Waypoints.AddRange(wps);
            pkg.AddOrder(order);
        }

        if (Scheduler.ExecutePackage(pkg))
        {
            StrikePackages.Add(pkg);
            _lastStrikeSec[target.ContactKey] = Scheduler.Now;
            director.Picture.MarkStrikeCommitted(target.ContactKey, pkg.TotTime);
            OpforBdaAndLogistics.Current?.RegisterStrikeArrival(target, pkg.TotTime);
            StrikePackageScheduled?.Invoke(pkg, target);
        }
    }

    private void EvaluateCounterBattery(OpforPicture picture, Node world, OpforRules rules)
    {
        var candidates = SelectCounterBatteryTargets(picture);
        if (candidates.Count == 0) return;

        foreach (var contact in candidates)
        {
            if (_lastCounterBatterySec.TryGetValue(contact.ContactKey, out double lastSec)
                && (Scheduler.Now - lastSec) < Mathf.Max(rules.CounterBatteryCooldownSec, 5f))
                continue;

            Vector3 padCoords = PlanCounterBatteryAimpoint(contact);
            var precursor = FindRedPrecursorLauncher(world, rules.RedSide, fallbackShip: FindAnyRedShip(rules.RedSide));
            if (precursor.PlatformShip == null) continue;

            // Counter-battery uses Shahed-136 OWA drones (IsDecoy = false) targeted strictly at fixed padCoords
            var owaSettings = precursor.Settings != null && !precursor.Settings.IsDecoy
                ? precursor.Settings
                : DecoyDroneSettings.CreateOwaDefaults();

            var pkg = Scheduler.CreateStagedPackage(
                sharedTarget: null,
                mode: StrikeCoordinationMode.SimultaneousLaunch,
                bufferSec: 0.5f);
            pkg.FallbackTargetPoint = padCoords;

            pkg.AddOrder(new ShooterOrder
            {
                Label = $"Red Counter-Battery ({owaSettings.ShortName})",
                Ship = precursor.PlatformShip,
                PositionOverride = precursor.OriginPos,
                DecoySettings = owaSettings,
                FallbackTargetPoint = padCoords,
                SalvoCount = Mathf.Clamp(rules.CounterBatterySalvoCount, 1, 8),
                ArrivalOffsetSec = 0f,
            });

            if (Scheduler.ExecutePackage(pkg))
            {
                CounterBatteryPackages.Add(pkg);
                _lastCounterBatterySec[contact.ContactKey] = Scheduler.Now;
                CounterBatteryScheduled?.Invoke(pkg, contact, padCoords);
            }
        }
    }

    // -------------------------------------------------------------------------
    // Red-Side Platform Discovery (strictly Side == redSide)
    // -------------------------------------------------------------------------

    private sealed class RedShooterCandidate
    {
        public string Label;
        public Ship Ship;
        public Aircraft.Aircraft Aircraft;
        public NmesisVehicle Nmesis;
        public NsmLauncher NsmLauncher;
        public P8Launcher P8Launcher;
        public NsmSettings WeaponSettings;
        public Vector3 Position;
        public int ReadyCount;
        public int AllocatedSalvo;
    }

    private static List<RedShooterCandidate> CollectRedShooters(Node world, int redSide, Vector3 targetPos)
    {
        var list = new List<RedShooterCandidate>();

        foreach (var s in Ship.All)
        {
            if (s == null || !GodotObject.IsInstanceValid(s) || s.Sunk || !s.IsInsideTree()) continue;
            if (s.Side != redSide) continue;
            if (!DamageSystem.IsUp(s, "Missiles")) continue;
            var launcher = FindNsmLauncher(s);
            if (launcher == null || launcher.ReadyCount <= 0) continue;

            float maxRangeM = 185_000f;
            float distM = ((s.GlobalPosition - targetPos) with { Y = 0f }).Length();
            if (distM > maxRangeM) continue;

            list.Add(new RedShooterCandidate
            {
                Label = s.Name.ToString(),
                Ship = s,
                NsmLauncher = launcher,
                Position = s.GlobalPosition,
                ReadyCount = launcher.ReadyCount,
            });
        }

        foreach (var a in Aircraft.Aircraft.All)
        {
            if (a == null || !GodotObject.IsInstanceValid(a) || !a.IsInsideTree()) continue;
            if (a.Side != redSide) continue;
            var p8 = a.GetNodeOrNull<P8Launcher>("P8Launcher");
            if (p8 == null || p8.ReadyCount <= 0) continue;

            float distM = ((a.GlobalPosition - targetPos) with { Y = 0f }).Length();
            if (distM > 220_000f) continue;

            list.Add(new RedShooterCandidate
            {
                Label = a.Name.ToString(),
                Aircraft = a,
                P8Launcher = p8,
                WeaponSettings = NsmSettings.Harpoon,
                Position = a.GlobalPosition,
                ReadyCount = p8.ReadyCount,
            });
        }

        foreach (var v in NmesisVehicle.All)
        {
            if (v == null || !GodotObject.IsInstanceValid(v) || v.Destroyed || !v.IsInsideTree()) continue;
            if (v.Side != redSide || v.ReadyCount <= 0) continue;

            float distM = ((v.GlobalPosition - targetPos) with { Y = 0f }).Length();
            if (distM > 185_000f) continue;

            list.Add(new RedShooterCandidate
            {
                Label = v.Name.ToString(),
                Nmesis = v,
                Position = v.GlobalPosition,
                ReadyCount = v.ReadyCount,
            });
        }

        return list;
    }

    private static List<RedShooterCandidate> AllocateShooters(List<RedShooterCandidate> candidates, int requiredSalvo)
    {
        // Round-robin across available Red shooters so multi-axis geometry always engages >= 2 platforms when present
        var active = new List<RedShooterCandidate>();
        int remaining = requiredSalvo;

        while (remaining > 0)
        {
            bool progress = false;
            foreach (var c in candidates)
            {
                if (remaining <= 0) break;
                if (c.AllocatedSalvo >= c.ReadyCount) continue;
                c.AllocatedSalvo++;
                remaining--;
                progress = true;
                if (!active.Contains(c)) active.Add(c);
            }
            if (!progress) break;
        }

        return active;
    }

    private readonly record struct PrecursorSource(Ship PlatformShip, Vector3? OriginPos, DecoyDroneSettings Settings);

    private static PrecursorSource FindRedPrecursorLauncher(Node world, int redSide, Ship fallbackShip)
    {
        var swarm = FindSwarmLauncher(world, redSide);
        if (swarm != null)
        {
            Ship host = (swarm.LauncherShip != null && GodotObject.IsInstanceValid(swarm.LauncherShip) && !swarm.LauncherShip.Sunk)
                ? swarm.LauncherShip
                : fallbackShip;
            Vector3? origin = swarm.GetParent() is Node3D n3 ? n3.GlobalPosition : host?.GlobalPosition;
            DecoyDroneSettings settings = !string.IsNullOrEmpty(swarm.SettingsPath)
                ? DecoyDroneSettings.Load(swarm.SettingsPath)
                : DecoyDroneSettings.CreateOwaDefaults();
            return new PrecursorSource(host, origin, settings ?? DecoyDroneSettings.CreateOwaDefaults());
        }

        return default;
    }

    private static SwarmLauncher FindSwarmLauncher(Node node, int redSide)
    {
        if (node == null || !GodotObject.IsInstanceValid(node)) return null;
        if (node is SwarmLauncher sl && sl.Side == redSide)
        {
            if (sl.GetParent() is Vehicles.ShahedLauncherVehicle slv && slv.Destroyed)
                return null;
            return sl;
        }
        foreach (Node child in node.GetChildren())
        {
            var found = FindSwarmLauncher(child, redSide);
            if (found != null) return found;
        }
        return null;
    }

    private static Ship FindAnyRedShip(int redSide)
    {
        foreach (var s in Ship.All)
            if (s != null && GodotObject.IsInstanceValid(s) && !s.Sunk && s.IsInsideTree() && s.Side == redSide)
                return s;
        return null;
    }

    private static NsmLauncher FindNsmLauncher(Node node)
    {
        if (node == null || !GodotObject.IsInstanceValid(node)) return null;
        if (node is NsmLauncher nl) return nl;
        foreach (Node child in node.GetChildren())
        {
            var found = FindNsmLauncher(child);
            if (found != null) return found;
        }
        return null;
    }

    // -------------------------------------------------------------------------
    // Geometry & Readout
    // -------------------------------------------------------------------------

    private static float BearingFromTargetDeg(Vector3 target, Vector3 from)
    {
        float dx = from.X - target.X;
        float dz = from.Z - target.Z;
        if (dx * dx + dz * dz < 1e-4f) return 0f;
        return WrapDeg(Mathf.RadToDeg(Mathf.Atan2(dx, -dz)));
    }

    private static float WrapDeg(float deg)
    {
        deg %= 360f;
        return deg < 0f ? deg + 360f : deg;
    }

    private static float SignedAngleDiffDeg(float fromDeg, float toDeg)
    {
        float diff = (toDeg - fromDeg + 540f) % 360f - 180f;
        return diff;
    }

    public string Readout()
    {
        int exec = Scheduler.ExecutingPackages.Count();
        var sb = new StringBuilder();
        sb.Append($"OpforStrikeCommander: {StrikePackages.Count} TOT raid(s), {CounterBatteryPackages.Count} counter-battery strike(s), {exec} executing.");
        if (StrikePackages.Count > 0)
        {
            var last = StrikePackages[^1];
            sb.Append($"\n  Latest raid: {last.MissionLabel} ({last.State}) · {last.Orders.Count} order(s) · T-{last.TimeToTot(Scheduler.Now):0.#} s.");
        }
        return sb.ToString();
    }
}
