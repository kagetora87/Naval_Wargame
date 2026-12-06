using System;
using System.Collections.Generic;
using Godot;
using NavalWargame.Sensors.Emcon;
using NavalWargame.Weapons.Aam;
using NavalWargame.Weapons.Doctrine;

namespace NavalWargame.Aircraft.Bvr;

/// <summary>Autonomous flight-level BVR tactical state.</summary>
public enum BvrTacticState
{
    Patrol,
    Commit,
    Crank,
    Notch,
    Pump,
}

/// <summary>
/// Autonomous flight-level Beyond-Visual-Range (BVR) tactics controller governing 1–4 fighters
/// under ATO ROE (<see cref="RoeState"/>) with manual commander override (Command by Negation).
/// Executes Commit (climb/accelerate &amp; fire Fox-3), Crank (±50–58° inside 60° radar gimbal to
/// slow closure while preserving midcourse datalink), and Defensive Notch (90°) / Pump (180° cold)
/// on RWR/ESM Pitbull active-seeker warning, then re-commits once the threat defeats.
/// </summary>
public partial class BvrFlightAi : Node
{
    public static readonly List<BvrFlightAi> All = new();

    public int Side;
    public string FlightCallsign = "VIPER-1";
    public RoeState Roe = RoeState.WeaponsFree;
    public string AamSettingsPath = AamSettings.Pl15Path;
    public AamSettings AamSettingsOverride;
    public Node World;

    public readonly List<Aircraft> Members = new();
    public readonly List<AamMissile> ActiveMissiles = new();
    public readonly Dictionary<Aircraft, int> RemainingAams = new();

    /// <summary>Radar azimuth gimbal half-angle limit (deg). Crank stays strictly inside this angle.</summary>
    public float GimbalHalfAngleDeg = 60f;
    /// <summary>Crank offset off target bearing after Fox-3 launch (deg; clamped inside gimbal limit).</summary>
    public float CrankAngleDeg = 55f;
    /// <summary>Preferred crank direction (+1 starboard, -1 port).</summary>
    public bool CrankRight = true;
    /// <summary>Target altitude held during BVR Commit/Crank (m).</summary>
    public float CommitAltitudeM = 9500f;
    /// <summary>Share of reference Rmax at which the flight fires its Fox-3 salvo (0-1).</summary>
    public float LaunchRangeFactor = 0.72f;
    /// <summary>Minimum seconds between shots from the same flight.</summary>
    public float SalvoCooldownSec = 8f;
    /// <summary>Range (m) above which defensive maneuver chooses a 180° cold Pump instead of a 90° Doppler Notch.</summary>
    public float PumpMinThreatRangeM = 14000f;
    /// <summary>Command-by-Negation manual override: when true, autonomous BVR steering pauses.</summary>
    public bool ManualOverride;

    public BvrTacticState TacticState { get; private set; } = BvrTacticState.Patrol;
    public Aircraft CurrentTarget { get; private set; }
    public Node3D DetectedThreatSource { get; private set; }

    public int ShotsFired { get; private set; }
    public int CranksExecuted { get; private set; }
    public int NotchesExecuted { get; private set; }
    public int PumpsExecuted { get; private set; }
    public int RecommitsExecuted { get; private set; }

    private float _salvoTimer;
    private bool _wasDefensive;

    public AamSettings AamSet => AamSettingsOverride ?? AamSettings.Load(AamSettingsPath);

    public override void _EnterTree()
    {
        if (!All.Contains(this)) All.Add(this);
    }

    public override void _ExitTree()
    {
        All.Remove(this);
        ClearMemberOverrides();
    }

    public void AddMember(Aircraft ac, int aamCount = 4)
    {
        if (ac == null || !IsInstanceValid(ac)) return;
        if (!Members.Contains(ac)) Members.Add(ac);
        RemainingAams[ac] = Math.Max(0, aamCount);
        Side = ac.Side;
    }

    // -------------------------------------------------------------------------
    // Pure-C# BVR Tactical Geometry Helpers
    // -------------------------------------------------------------------------

    /// <summary>Crank heading offset by <paramref name="crankOffsetDeg"/> while clamped strictly inside <paramref name="gimbalHalfAngleDeg"/>.</summary>
    public static float ComputeCrankHeading(float bearingToTargetDeg, float crankOffsetDeg = 55f, bool crankRight = true, float gimbalHalfAngleDeg = 60f)
    {
        float safeOffset = Mathf.Clamp(Mathf.Abs(crankOffsetDeg), 5f, Mathf.Max(gimbalHalfAngleDeg - 1.5f, 5f));
        return Mathf.PosMod(bearingToTargetDeg + (crankRight ? safeOffset : -safeOffset), 360f);
    }

    /// <summary>90° perpendicular Doppler-notch heading relative to the incoming threat bearing.</summary>
    public static float ComputeNotchHeading(float bearingToThreatDeg, bool turnRight = true) =>
        Mathf.PosMod(bearingToThreatDeg + (turnRight ? 90f : -90f), 360f);

    /// <summary>180° cold pump heading directly away from the incoming threat bearing.</summary>
    public static float ComputePumpHeading(float bearingToThreatDeg) =>
        Mathf.PosMod(bearingToThreatDeg + 180f, 360f);

    /// <summary>True when <paramref name="bearingToTargetDeg"/> lies within ±<paramref name="gimbalHalfAngleDeg"/> of <paramref name="ownHeadingDeg"/>.</summary>
    public static bool IsWithinRadarGimbal(float ownHeadingDeg, float bearingToTargetDeg, float gimbalHalfAngleDeg = 60f) =>
        Mathf.Abs(WrapDeg(bearingToTargetDeg - ownHeadingDeg)) <= gimbalHalfAngleDeg;

    /// <summary>Radial closure rate (m/s, positive = closing) between own fighter and target along the line of sight.</summary>
    public static float ComputeClosureRateMps(
        float ownSpeedMps,
        float ownHeadingDeg,
        float targetSpeedMps,
        float targetHeadingDeg,
        float bearingToTargetDeg)
    {
        Vector3 los = Aircraft.DirFromHeading(bearingToTargetDeg);
        Vector3 vOwn = Aircraft.DirFromHeading(ownHeadingDeg) * ownSpeedMps;
        Vector3 vTgt = Aircraft.DirFromHeading(targetHeadingDeg) * targetSpeedMps;
        return (vOwn - vTgt).Dot(los);
    }

    // -------------------------------------------------------------------------
    // Live Autonomous Flight Control
    // -------------------------------------------------------------------------

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        if (dt <= 0f) return;

        PruneLists();
        if (Members.Count == 0) return;

        if (_salvoTimer > 0f) _salvoTimer = Mathf.Max(0f, _salvoTimer - dt);

        if (ManualOverride)
        {
            ClearMemberOverrides();
            return;
        }

        Aircraft lead = Members[0];
        Vector3 leadPos = lead.GlobalPosition;

        // 1. Check RWR / EmitterRegistry for incoming Pitbull ActiveSeeker threat
        bool threatFound = FindIncomingActiveSeeker(leadPos, out Vector3 threatPos, out float threatRangeM, out Node3D threatOwner);
        DetectedThreatSource = threatFound ? threatOwner : null;

        if (threatFound)
        {
            float bearingToThreat = EmconRules.BearingDeg(leadPos, threatPos);
            bool choosePump = threatRangeM >= PumpMinThreatRangeM;
            float defHeading = choosePump
                ? ComputePumpHeading(bearingToThreat)
                : ComputeNotchHeading(bearingToThreat, CrankRight);

            BvrTacticState nextDef = choosePump ? BvrTacticState.Pump : BvrTacticState.Notch;
            if (TacticState != nextDef)
            {
                TacticState = nextDef;
                if (choosePump) PumpsExecuted++;
                else NotchesExecuted++;
            }
            _wasDefensive = true;

            foreach (var jet in Members)
            {
                jet.HeadingOverrideDeg = defHeading;
                jet.AltitudeOverrideM = Mathf.Min(jet.GlobalPosition.Y, CommitAltitudeM);
                jet.AfterburnerOrdered = choosePump; // dash cold when pumping!
            }
            return;
        }

        // Threat defeated -> count recommit if we were defensive
        if (_wasDefensive)
        {
            _wasDefensive = false;
            RecommitsExecuted++;
        }

        // 2. Find nearest hostile airborne target
        CurrentTarget = FindNearestEnemyAircraft(leadPos);
        if (CurrentTarget == null)
        {
            TacticState = BvrTacticState.Patrol;
            ClearMemberOverrides();
            return;
        }

        Vector3 tgtPos = CurrentTarget.GlobalPosition;
        float distToTarget = (tgtPos with { Y = 0f }).DistanceTo(leadPos with { Y = 0f });
        float bearingToTarget = EmconRules.BearingDeg(leadPos, tgtPos);

        // 3. If any of our Fox-3 missiles are still in midcourse (!Pitbull), hold Crank inside 60° gimbal
        bool midcoursePending = false;
        foreach (var m in ActiveMissiles)
        {
            if (m != null && IsInstanceValid(m) && m.Alive && !m.PitbullActive)
            {
                midcoursePending = true;
                break;
            }
        }

        if (midcoursePending)
        {
            if (TacticState != BvrTacticState.Crank)
            {
                TacticState = BvrTacticState.Crank;
                CranksExecuted++;
            }
            float crankHdg = ComputeCrankHeading(bearingToTarget, CrankAngleDeg, CrankRight, GimbalHalfAngleDeg);
            foreach (var jet in Members)
            {
                jet.HeadingOverrideDeg = crankHdg;
                jet.AltitudeOverrideM = CommitAltitudeM;
                jet.AfterburnerOrdered = false;
            }
            return;
        }

        // 4. Commit & Fire Fox-3 under ROE
        if (Roe == RoeState.WeaponsHold)
        {
            TacticState = BvrTacticState.Patrol;
            ClearMemberOverrides();
            return;
        }

        TacticState = BvrTacticState.Commit;
        foreach (var jet in Members)
        {
            jet.HeadingOverrideDeg = bearingToTarget;
            jet.AltitudeOverrideM = CommitAltitudeM;
            jet.AfterburnerOrdered = distToTarget > 25000f;
        }

        float launchRangeM = AamSet.RmaxRefKm * 1000f * Mathf.Clamp(LaunchRangeFactor, 0.25f, 1.0f);
        if (distToTarget <= launchRangeM && _salvoTimer <= 0f)
        {
            FireSalvoAt(CurrentTarget);
        }
    }

    private void FireSalvoAt(Aircraft target)
    {
        Node world = World ?? Members[0].World ?? Members[0].GetParent();
        if (world == null || !IsInstanceValid(world)) return;

        bool firedAny = false;
        foreach (var jet in Members)
        {
            int rem = RemainingAams.GetValueOrDefault(jet, 0);
            if (rem <= 0) continue;
            var m = AamMissile.Launch(world, jet, target, AamSettingsPath, AamSettingsOverride);
            if (m == null) continue;
            m.LauncherGimbalHalfAngleDeg = GimbalHalfAngleDeg;
            RemainingAams[jet] = rem - 1;
            ActiveMissiles.Add(m);
            ShotsFired++;
            firedAny = true;
            break; // lead shoots first; staggered salvo on cooldown
        }

        if (firedAny)
        {
            _salvoTimer = SalvoCooldownSec;
            if (AamSet.RequiresMidcourseDatalink)
            {
                TacticState = BvrTacticState.Crank;
                CranksExecuted++;
            }
        }
    }

    private bool FindIncomingActiveSeeker(Vector3 ownPos, out Vector3 threatPos, out float rangeM, out Node3D threatOwner)
    {
        threatPos = Vector3.Zero;
        rangeM = float.MaxValue;
        threatOwner = null;

        var emitters = EmitterRegistry.Active();
        for (int i = 0; i < emitters.Count; i++)
        {
            var em = emitters[i];
            if (em.Band != EmitterBand.ActiveSeeker || em.Side == Side) continue;
            if (!em.RadiatesToward(ownPos)) continue;
            float d = ownPos.DistanceTo(em.Position);
            if (d < rangeM && d <= 45000f)
            {
                rangeM = d;
                threatPos = em.Position;
                threatOwner = em.Owner;
            }
        }
        return threatOwner != null;
    }

    private Aircraft FindNearestEnemyAircraft(Vector3 ownPos)
    {
        Aircraft best = null;
        float bestSq = float.MaxValue;
        Vector3 ownXz = ownPos with { Y = 0f };
        foreach (var ac in Aircraft.All)
        {
            if (ac == null || !IsInstanceValid(ac) || !ac.IsInsideTree() || ac.Side == Side) continue;
            float dSq = ownXz.DistanceSquaredTo(ac.GlobalPosition with { Y = 0f });
            if (dSq < bestSq)
            {
                bestSq = dSq;
                best = ac;
            }
        }
        return best;
    }

    private void PruneLists()
    {
        for (int i = Members.Count - 1; i >= 0; i--)
            if (Members[i] == null || !IsInstanceValid(Members[i]) || !Members[i].IsInsideTree())
                Members.RemoveAt(i);

        for (int i = ActiveMissiles.Count - 1; i >= 0; i--)
            if (ActiveMissiles[i] == null || !IsInstanceValid(ActiveMissiles[i]) || !ActiveMissiles[i].Alive)
                ActiveMissiles.RemoveAt(i);
    }

    private void ClearMemberOverrides()
    {
        foreach (var jet in Members)
        {
            if (jet == null || !IsInstanceValid(jet)) continue;
            jet.HeadingOverrideDeg = null;
            jet.AltitudeOverrideM = null;
        }
    }

    private static float WrapDeg(float deg) => Mathf.PosMod(deg + 180f, 360f) - 180f;
}
