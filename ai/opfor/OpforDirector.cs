using System;
using System.Collections.Generic;
using System.Text;
using Godot;
using NavalWargame.Aircraft;
using NavalWargame.Sensors.Radar;
using NavalWargame.Ships;
using NavalWargame.Vehicles;
using NavalWargame.Weapons;
using NavalWargame.Weapons.Sm6;

namespace NavalWargame.Ai.Opfor;

/// <summary>High-level operational posture of the Red OpFor AI commander.</summary>
public enum OpforPosture
{
    Reconnaissance = 0,
    Stalking = 1,
    StrikeCommit = 2,
    Exploitation = 3,
    Preservation = 4,
}

/// <summary>Snapshot of Red's own combat power and remaining offensive/defensive ordnance.</summary>
public readonly record struct RedForceStatus(
    int AliveCombatants,
    int InitialCombatants,
    float CombatPowerFraction,
    int StrikeMissilesReady,
    int StrikeMissilesMax,
    float StrikeInventoryFraction,
    int SamVlsReady,
    int SamVlsMax)
{
    public static RedForceStatus FromCounts(
        int aliveCombatants,
        int initialCombatants,
        int strikeMissilesReady,
        int strikeMissilesMax,
        int samVlsReady = 0,
        int samVlsMax = 0)
    {
        int initC = Math.Max(initialCombatants, aliveCombatants);
        float cFrac = initC > 0 ? Mathf.Clamp((float)aliveCombatants / initC, 0f, 1f) : 1f;
        float sFrac = strikeMissilesMax > 0 ? Mathf.Clamp((float)strikeMissilesReady / strikeMissilesMax, 0f, 1f) : 1f;
        return new RedForceStatus(
            aliveCombatants,
            initC,
            cFrac,
            Math.Max(strikeMissilesReady, 0),
            Math.Max(strikeMissilesMax, 0),
            sFrac,
            Math.Max(samVlsReady, 0),
            Math.Max(samVlsMax, 0));
    }
}

/// <summary>Deterministic posture evaluation output from <see cref="OpforDirector.Evaluate"/>.</summary>
public readonly record struct OpforDirectorDecision(
    OpforPosture Posture,
    OpforContact PriorityTarget,
    float RequiredStrikeSalvo,
    string Reason);

/// <summary>
/// High-level Red OpFor Operational Director (`OpforDirector`) maintaining Red's
/// honest <see cref="OpforPicture"/> and driving clean <see cref="OpforPosture"/> transitions.
/// Reads strictly Red-side intelligence and Red's own force inventory—never ground-truth Blue units.
/// Phase 1 provides posture state machine only (ISR routing, strikes, and BDA belong to Phases 2–4).
/// </summary>
public partial class OpforDirector : Node
{
    public static OpforDirector Current { get; private set; }

    public readonly OpforPicture Picture = new();

    public OpforPosture Posture { get; private set; } = OpforPosture.Reconnaissance;
    public OpforContact PriorityTarget { get; private set; }
    public float RequiredStrikeSalvo { get; private set; }
    public RedForceStatus ForceStatus { get; private set; }
    public string LastTransitionReason { get; private set; } = "Initialized";
    public double SimClockSec { get; private set; }

    public event Action<OpforPosture, OpforPosture, string> PostureChanged;

    private int _baselineCombatants;
    private int _baselineStrikeMax;
    private float _timer;

    public override void _EnterTree() => Current = this;

    public override void _ExitTree()
    {
        if (Current == this) Current = null;
    }

    public override void _Ready()
    {
        _timer = 0.05f;
    }

    public void ResetState()
    {
        Picture.Clear();
        Posture = OpforPosture.Reconnaissance;
        PriorityTarget = null;
        RequiredStrikeSalvo = 0f;
        ForceStatus = default;
        LastTransitionReason = "Reset";
        SimClockSec = 0.0;
        _baselineCombatants = 0;
        _baselineStrikeMax = 0;
        _timer = 0.05f;
    }

    public override void _Process(double delta)
    {
        if (delta <= 0.0) return;
        var rules = OpforRules.Load();
        if (!rules.Enabled) return;

        SimClockSec += delta;
        _timer -= (float)delta;
        if (_timer > 0f) return;
        _timer = Mathf.Max(rules.UpdateIntervalSec, 0.1f);

        Step(SimClockSec, rules);
    }

    /// <summary>Executes one full intelligence update and posture evaluation on the live scene.</summary>
    public OpforDirectorDecision Step(double nowSec, OpforRules rules = null)
    {
        rules ??= OpforRules.Load();
        Picture.Update(nowSec, rules);
        ForceStatus = GatherRedForceStatus(rules.RedSide);
        var decision = Evaluate(Picture, ForceStatus, rules);
        ApplyDecision(decision);
        return decision;
    }

    /// <summary>Executes a pure-C# posture evaluation step against an already updated <see cref="OpforPicture"/> and <see cref="RedForceStatus"/>.</summary>
    public OpforDirectorDecision StepWith(RedForceStatus force, OpforRules rules = null)
    {
        rules ??= OpforRules.Load();
        ForceStatus = force;
        var decision = Evaluate(Picture, force, rules);
        ApplyDecision(decision);
        return decision;
    }

    private void ApplyDecision(in OpforDirectorDecision decision)
    {
        var prev = Posture;
        Posture = decision.Posture;
        PriorityTarget = decision.PriorityTarget;
        RequiredStrikeSalvo = decision.RequiredStrikeSalvo;
        LastTransitionReason = decision.Reason;
        if (decision.Posture != prev)
            PostureChanged?.Invoke(prev, decision.Posture, decision.Reason);
    }

    /// <summary>
    /// Pure C# posture state-machine evaluation from honest <paramref name="picture"/>
    /// and Red's own <paramref name="force"/> status.
    /// </summary>
    public static OpforDirectorDecision Evaluate(OpforPicture picture, RedForceStatus force, OpforRules rules = null)
    {
        rules ??= OpforRules.Load();

        // 1. Preservation: Red combat power or strike magazine inventory below PreservationThreshold (default 30%)
        bool lowCombatPower = force.InitialCombatants > 0 && force.CombatPowerFraction < rules.PreservationThreshold;
        bool lowStrikeStock = force.StrikeMissilesMax > 0 && force.StrikeInventoryFraction < rules.PreservationThreshold;
        if (lowCombatPower || lowStrikeStock)
        {
            string reason = lowCombatPower
                ? $"Red combat power {force.CombatPowerFraction * 100f:0}% < {rules.PreservationThreshold * 100f:0}% threshold"
                : $"Red strike stock {force.StrikeMissilesReady}/{force.StrikeMissilesMax} ({force.StrikeInventoryFraction * 100f:0}%) < {rules.PreservationThreshold * 100f:0}% threshold";
            return new OpforDirectorDecision(OpforPosture.Preservation, null, 0f, reason);
        }

        if (picture == null || picture.Contacts.Count == 0)
            return new OpforDirectorDecision(OpforPosture.Reconnaissance, null, 0f, "No Blue contacts in OpforPicture");

        // 2. Exploitation: observed Blue target crippled/degraded (SpeedDrop or emitter silent after strike)
        if (force.StrikeMissilesReady > 0)
        {
            var degraded = FindBestDegradedContact(picture);
            if (degraded != null)
            {
                string cue = degraded.ObservedSpeedDrop ? "speed drop" : "emitter silent post-strike";
                float finisherSalvo = Mathf.Max(1f, Mathf.Ceil(degraded.EstimatedDefenseWeight * 0.5f));
                return new OpforDirectorDecision(
                    OpforPosture.Exploitation,
                    degraded,
                    finisherSalvo,
                    $"Observed {degraded.TrackLabel} ({degraded.EstimatedClass}) degraded ({cue})");
            }
        }

        // 3. StrikeCommit: firm fireable track(s) held and Red strike inventory >= MinStrikeSalvoRatio * EstimatedDefenseWeight
        float minRatio = Mathf.Max(rules.MinStrikeSalvoRatio, 0.1f);
        OpforContact bestCommit = null;
        float bestCommitReq = 0f;
        int bestCommitTier = -1;
        float bestCommitScore = float.NegativeInfinity;

        OpforContact unaffordableFirm = null;
        float unaffordableReq = 0f;

        for (int i = 0; i < picture.Contacts.Count; i++)
        {
            var c = picture.Contacts[i];
            if (!c.IsFireable) continue;

            float req = Mathf.Max(1f, Mathf.Ceil(minRatio * Mathf.Max(c.EstimatedDefenseWeight, 1f)));
            int tier = PriorityTierOf(c);
            float score = tier * 1000f + c.RadarQuality01 * 100f - c.PositionErrorM * 0.01f;

            if (force.StrikeMissilesReady >= req)
            {
                if (tier > bestCommitTier || (tier == bestCommitTier && score > bestCommitScore))
                {
                    bestCommitTier = tier;
                    bestCommitScore = score;
                    bestCommit = c;
                    bestCommitReq = req;
                }
            }
            else if (unaffordableFirm == null)
            {
                unaffordableFirm = c;
                unaffordableReq = req;
            }
        }

        if (bestCommit != null)
        {
            return new OpforDirectorDecision(
                OpforPosture.StrikeCommit,
                bestCommit,
                bestCommitReq,
                $"Firm track {bestCommit.TrackLabel} ({bestCommit.EstimatedClass}, defW={bestCommit.EstimatedDefenseWeight:0.#}) & stock {force.StrikeMissilesReady} >= {bestCommitReq:0}");
        }

        // 4. Stalking: at least one LobCueOnly / StaleFix / LaunchDatum requires tightening (or holding firm contact without salvo ratio)
        var stalkTarget = FindBestTighteningContact(picture) ?? unaffordableFirm;
        if (stalkTarget != null)
        {
            string reason = stalkTarget == unaffordableFirm
                ? $"Holding firm track {stalkTarget.TrackLabel} but stock {force.StrikeMissilesReady} < req {unaffordableReq:0}"
                : $"{stalkTarget.Quality} cue on {stalkTarget.TrackLabel} ({stalkTarget.EstimatedClass}) requires tightening";
            return new OpforDirectorDecision(OpforPosture.Stalking, stalkTarget, 0f, reason);
        }

        // 5. Reconnaissance fallback (no firm targets and no actionable cues)
        return new OpforDirectorDecision(OpforPosture.Reconnaissance, null, 0f, "No actionable Blue contacts in OpforPicture");
    }

    /// <summary>
    /// Aggregates combat power and ordnance strictly from friendly units on <paramref name="redSide"/>.
    /// Never inspects any unit whose Side != <paramref name="redSide"/>.
    /// </summary>
    public RedForceStatus GatherRedForceStatus(int redSide)
    {
        int alive = 0;
        int totalSeen = 0;
        float hpSum = 0f;
        int strikeReady = 0;
        int strikeMax = 0;
        int samReady = 0;
        int samMax = 0;

        var countedNsm = new HashSet<NsmLauncher>();
        var countedLight = new HashSet<LightMissileLauncher>();
        var countedSm6 = new HashSet<Sm6VlsLauncher>();

        // 1. Own-side surface ships & submarines
        foreach (var ship in Ship.All)
        {
            if (ship == null || !IsInstanceValid(ship) || ship.Side != redSide) continue;
            totalSeen++;

            if (!ship.Sunk)
            {
                alive++;
                hpSum += ShipHullFraction(ship);
            }

            AccumulateShipLaunchers(ship, ship.Sunk, countedNsm, countedLight, countedSm6,
                ref strikeReady, ref strikeMax, ref samReady, ref samMax);
        }

        // 2. Own-side strike aircraft (unarmed ISR scouts with 0 pylons contribute 0)
        foreach (var ac in Aircraft.Aircraft.All)
        {
            if (ac == null || !IsInstanceValid(ac) || ac.Side != redSide) continue;
            var p8 = ac.Launcher ?? ac.GetNodeOrNull<P8Launcher>("P8Launcher");
            if (p8 != null && p8.MaxCells > 0)
            {
                strikeReady += p8.ReadyCount;
                strikeMax += p8.MaxCells;
            }
        }

        // 3. Own-side ground missile launchers (TELs)
        foreach (var nm in NmesisVehicle.All)
        {
            if (nm == null || !IsInstanceValid(nm) || nm.Side != redSide) continue;
            totalSeen++;
            if (!nm.Destroyed)
            {
                alive++;
                hpSum += 1f;
                strikeReady += nm.ReadyCount;
            }
            strikeMax += nm.MaxCells;
        }

        _baselineCombatants = Math.Max(_baselineCombatants, totalSeen);
        _baselineStrikeMax = Math.Max(_baselineStrikeMax, strikeMax);

        int effectiveInitial = Math.Max(_baselineCombatants, totalSeen);
        int effectiveStrikeMax = Math.Max(_baselineStrikeMax, strikeMax);
        float combatFrac = effectiveInitial > 0 ? Mathf.Clamp(hpSum / effectiveInitial, 0f, 1f) : 1f;
        float strikeFrac = effectiveStrikeMax > 0 ? Mathf.Clamp((float)strikeReady / effectiveStrikeMax, 0f, 1f) : 1f;

        return new RedForceStatus(
            alive,
            effectiveInitial,
            combatFrac,
            strikeReady,
            effectiveStrikeMax,
            strikeFrac,
            samReady,
            samMax);
    }

    private static void AccumulateShipLaunchers(
        Ship ship,
        bool sunk,
        HashSet<NsmLauncher> countedNsm,
        HashSet<LightMissileLauncher> countedLight,
        HashSet<Sm6VlsLauncher> countedSm6,
        ref int strikeReady,
        ref int strikeMax,
        ref int samReady,
        ref int samMax)
    {
        Node parent = ship.GetParent();
        for (int c = 0; c < 2; c++)
        {
            Node container = c == 0 ? ship : parent;
            if (container == null || !IsInstanceValid(container)) continue;
            int count = container.GetChildCount();
            for (int i = 0; i < count; i++)
            {
                var ch = container.GetChild(i);
                if (ch is NsmLauncher nsm && nsm.Ship == ship && countedNsm.Add(nsm))
                {
                    if (!sunk) strikeReady += nsm.ReadyCount;
                    strikeMax += nsm.Cells.Count;
                }
                else if (ch is LightMissileLauncher lm && lm.Ship == ship && countedLight.Add(lm))
                {
                    if (!sunk) strikeReady += lm.Remaining;
                    strikeMax += lm.Cells.Count;
                }
                else if (ch is Sm6VlsLauncher sm6 && sm6.Ship == ship && countedSm6.Add(sm6))
                {
                    if (!sunk) samReady += sm6.Ready;
                    samMax += sm6.MaxCells;
                }
            }
        }
    }

    private static float ShipHullFraction(Ship ship)
    {
        var state = ship.Damage?.State;
        if (state == null || state.Sections.Count == 0) return 1f;
        float hp = 0f, maxHp = 0f;
        for (int i = 0; i < state.Sections.Count; i++)
        {
            hp += Mathf.Max(0f, state.Sections[i].Hp);
            maxHp += Mathf.Max(0f, state.Sections[i].MaxHp);
        }
        return maxHp > 0.1f ? Mathf.Clamp(hp / maxHp, 0f, 1f) : 1f;
    }

    private static int PriorityTierOf(OpforContact c) => c.EstimatedClass switch
    {
        EstimatedClass.HighValueUnit => 3,
        EstimatedClass.EaboSite => 2,
        EstimatedClass.Escort => 1,
        _ => 0,
    };

    private static OpforContact FindBestDegradedContact(OpforPicture picture)
    {
        OpforContact best = null;
        int bestTier = -1;
        for (int i = 0; i < picture.Contacts.Count; i++)
        {
            var c = picture.Contacts[i];
            if (!c.IsDegraded || !c.HasPosition) continue;
            if (c.Disposition is TrackDisposition.Neutral or TrackDisposition.Friendly) continue;
            int tier = PriorityTierOf(c);
            if (tier > bestTier)
            {
                bestTier = tier;
                best = c;
            }
        }
        return best;
    }

    private static OpforContact FindBestTighteningContact(OpforPicture picture)
    {
        OpforContact best = null;
        int bestScore = -1;
        for (int i = 0; i < picture.Contacts.Count; i++)
        {
            var c = picture.Contacts[i];
            if (!c.RequiresTightening) continue;
            int score = (int)c.Quality * 10 + PriorityTierOf(c);
            if (score > bestScore)
            {
                bestScore = score;
                best = c;
            }
        }
        return best;
    }

    public string Readout()
    {
        var sb = new StringBuilder();
        string tgt = PriorityTarget != null ? $"{PriorityTarget.TrackLabel} ({PriorityTarget.EstimatedClass})" : "none";
        sb.Append($"OpforDirector Posture: {Posture} · Target: {tgt}");
        if (RequiredStrikeSalvo > 0f) sb.Append($" · Salvo req {RequiredStrikeSalvo:0}");
        sb.Append('\n');
        sb.Append($"Red Force: {ForceStatus.AliveCombatants}/{ForceStatus.InitialCombatants} units ({ForceStatus.CombatPowerFraction * 100f:0}% power) · Strike {ForceStatus.StrikeMissilesReady}/{ForceStatus.StrikeMissilesMax} ({ForceStatus.StrikeInventoryFraction * 100f:0}%) · SAM {ForceStatus.SamVlsReady}/{ForceStatus.SamVlsMax}\n");
        sb.Append($"Reason: {LastTransitionReason}\n");
        sb.Append(Picture.Readout());
        return sb.ToString();
    }
}
