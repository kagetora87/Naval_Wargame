using System;
using System.Collections.Generic;
using System.Text;
using Godot;
using NavalWargame.Aircraft;
using NavalWargame.Sensors.Emcon;
using NavalWargame.Sensors.Satvul;
using NavalWargame.Ships;
using NavalWargame.Weapons;
using NavalWargame.World.Theater;

namespace NavalWargame.Ai.Opfor;

/// <summary>Platform category eligible for Red ISR datum investigation.</summary>
public enum RedScoutKind
{
    Helicopter = 0,
    Aircraft = 1,
    PicketShip = 2,
}

/// <summary>Pure-C# descriptor of one Red scout platform available for ISR tasking.</summary>
public readonly record struct RedScoutCandidate(
    ulong UnitId,
    string Name,
    RedScoutKind Kind,
    Vector3 Position,
    bool Available,
    Node3D UnitNode = null);

/// <summary>Planned or active Red ISR scout dispatch to tighten an unfixed datum.</summary>
public readonly record struct ScoutAssignment(
    ulong ScoutUnitId,
    string ScoutName,
    RedScoutKind ScoutKind,
    ulong ContactKey,
    string TrackLabel,
    IntelQuality ContactQuality,
    Vector3 InvestigationWaypoint,
    float DistanceToWaypointM);

/// <summary>
/// Layered Red ISR Commander (`OpforIsrCommander`) for Slice 4 Phase 2:
///   - Dispatches the nearest available Red scout (<see cref="Helicopter"/>, <see cref="Aircraft.Aircraft"/>,
///     or fast picket <see cref="Ship"/>) to tighten the freshest <see cref="IntelQuality.LobCueOnly"/>,
///     <see cref="IntelQuality.StaleFix"/>, or <see cref="IntelQuality.LaunchDatum"/> contact while keeping
///     scouts outside the estimated Blue SAM envelope when possible.
///   - Enforces Red standing EMCON discipline (<see cref="OpforPosture.Reconnaissance"/> → <see cref="EmconState.Bravo"/>,
///     <see cref="OpforPosture.Stalking"/> → <see cref="EmconState.Charlie"/>,
///     <see cref="OpforPosture.StrikeCommit"/> / missile defense → <see cref="EmconState.Delta"/>).
///   - Tracks genuine blindness degradation when scouts are recalled/unavailable and coastal
///     <see cref="FixedRadarSite"/>s are knocked out, falling back to waiting for the next Red
///     <see cref="OrbitalScheduler"/> pass.
/// Strictly reads ONLY Red's <see cref="OpforPicture"/> and Red's own assets—never ground-truth Blue units.
/// </summary>
public partial class OpforIsrCommander : Node
{
    public static OpforIsrCommander Current { get; private set; }

    public OpforDirector Director { get; set; }

    private readonly List<ScoutAssignment> _activeAssignments = new();
    private readonly Dictionary<ulong, double> _lastDispatchTime = new();
    private readonly HashSet<ulong> _recalledUnits = new();
    private readonly HashSet<Ship> _registeredPicketShips = new();

    public IReadOnlyList<ScoutAssignment> ActiveAssignments => _activeAssignments;
    public int DispatchesIssued { get; private set; }
    public bool WaitingForSatellitePass { get; private set; }
    public EmconState LastAppliedFleetEmcon { get; private set; } = EmconState.Bravo;
    public double SimClockSec { get; private set; }

    private float _timer;

    public override void _EnterTree() => Current = this;

    public override void _ExitTree()
    {
        if (Current == this) Current = null;
    }

    public override void _Ready()
    {
        _timer = 0.1f;
    }

    public void ResetState()
    {
        _activeAssignments.Clear();
        _lastDispatchTime.Clear();
        _recalledUnits.Clear();
        _registeredPicketShips.Clear();
        DispatchesIssued = 0;
        WaitingForSatellitePass = false;
        LastAppliedFleetEmcon = EmconState.Bravo;
        SimClockSec = 0.0;
        _timer = 0.1f;
    }

    /// <summary>Explicitly registers a fast Red surface ship (e.g. Type 022 Houbei picket) as an ISR scout.</summary>
    public void RegisterScoutShip(Ship ship)
    {
        if (ship != null && IsInstanceValid(ship))
            _registeredPicketShips.Add(ship);
    }

    /// <summary>Marks a Red scout unavailable/recalled, silences its radar, and optionally routes it home.</summary>
    public void RecallScout(Node3D scout, Vector3? homePos = null)
    {
        if (scout == null || !IsInstanceValid(scout)) return;
        ulong id = scout.GetInstanceId();
        _recalledUnits.Add(id);

        EmconController.For(scout)?.SetState(EmconState.Bravo);

        if (scout is Aircraft.Aircraft ac)
        {
            ac.RadarEnabled = false;
            if (homePos is Vector3 hp) ac.OrderMoveTo(hp);
        }
        else if (scout is Helicopter helo)
        {
            helo.RadarEnabled = false;
            if (homePos is Vector3 hp) helo.OrderMoveTo(hp);
        }
        else if (scout is Ship sh)
        {
            if (homePos is Vector3 hp) sh.OrderMoveTo(hp);
            else sh.ClearOrders();
        }
    }

    /// <summary>Recalls all Red ISR scouts (helicopters, aircraft, and registered picket ships).</summary>
    public void RecallAllScouts(int redSide, Vector3? homePos = null)
    {
        foreach (var h in Helicopter.All)
            if (h != null && IsInstanceValid(h) && h.Side == redSide)
                RecallScout(h, homePos);
        foreach (var ac in Aircraft.Aircraft.All)
            if (ac != null && IsInstanceValid(ac) && ac.Side == redSide)
                RecallScout(ac, homePos);
        foreach (var sh in _registeredPicketShips)
            if (sh != null && IsInstanceValid(sh) && sh.Side == redSide)
                RecallScout(sh, homePos);

        _activeAssignments.Clear();
    }

    /// <summary>Returns a recalled scout to the available Red ISR pool.</summary>
    public void ReleaseRecall(Node3D scout)
    {
        if (scout != null && IsInstanceValid(scout))
            _recalledUnits.Remove(scout.GetInstanceId());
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

    /// <summary>Executes one Red ISR datum-tightening and EMCON discipline pass.</summary>
    public void Step(double nowSec, OpforRules rules = null)
    {
        rules ??= OpforRules.Load();
        var dir = Director ?? OpforDirector.Current;
        if (dir == null) return;

        int redSide = rules.RedSide;

        // 1. Apply Red EMCON discipline to Red surface combatants (skipping passive MilitiaShadowers)
        if (rules.ManageRedEmcon)
            ApplyRedEmcon(dir, rules);

        // 2. Gather available Red scouts and plan datum tightening assignments
        var scouts = GatherAvailableScouts(redSide);
        var planned = PlanAssignments(dir.Picture, scouts, rules);

        _activeAssignments.Clear();
        _activeAssignments.AddRange(planned);

        // 3. Dispatch scouts (respecting reassign cooldown)
        var assignedUnitIds = new HashSet<ulong>();
        for (int i = 0; i < planned.Count; i++)
        {
            var a = planned[i];
            assignedUnitIds.Add(a.ScoutUnitId);
            if (_lastDispatchTime.TryGetValue(a.ScoutUnitId, out double lastT)
                && (nowSec - lastT) < rules.ScoutReassignCooldownSec)
                continue;

            Node3D unit = FindScoutNode(scouts, a.ScoutUnitId);
            if (unit != null && DispatchScout(unit, a.InvestigationWaypoint, rules))
            {
                _lastDispatchTime[a.ScoutUnitId] = nowSec;
                DispatchesIssued++;
            }
        }

        // 4. Genuine blindness check: no available scouts and no operational Red FixedRadarSite
        bool hasCoverage = HasActiveIsrCoverage(redSide, scouts);
        bool hasFirm = HasAnyFirmTrack(dir.Picture);
        WaitingForSatellitePass = !hasCoverage && !hasFirm;
    }

    // -------------------------------------------------------------------------
    // Pure C# Planning & EMCON Rules (Zero Scene Dependencies)
    // -------------------------------------------------------------------------

    /// <summary>
    /// Maps <paramref name="posture"/> and threat/launch context to Red surface combatant
    /// standing <see cref="EmconState"/>:
    ///   - <see cref="OpforPosture.Reconnaissance"/> → <see cref="EmconState.Bravo"/>
    ///   - <see cref="OpforPosture.Stalking"/> → <see cref="EmconState.Charlie"/>
    ///   - <see cref="OpforPosture.StrikeCommit"/> / <see cref="OpforPosture.Exploitation"/> (closing) → <see cref="EmconState.Delta"/>
    ///   - Incoming missile defense → <see cref="EmconState.Delta"/>
    ///   - <see cref="OpforPosture.Preservation"/> → <see cref="EmconState.Bravo"/>
    /// </summary>
    public static EmconState DesiredEmconFor(
        OpforPosture posture,
        bool defendingAgainstMissiles = false,
        bool closingToLaunch = true)
    {
        if (defendingAgainstMissiles)
            return EmconState.Delta;

        return posture switch
        {
            OpforPosture.Reconnaissance => EmconState.Bravo,
            OpforPosture.Stalking => EmconState.Charlie,
            OpforPosture.StrikeCommit => closingToLaunch ? EmconState.Delta : EmconState.Charlie,
            OpforPosture.Exploitation => closingToLaunch ? EmconState.Delta : EmconState.Charlie,
            OpforPosture.Preservation => EmconState.Bravo,
            _ => EmconState.Bravo,
        };
    }

    /// <summary>
    /// Pure-C# datum prioritization and scout assignment:
    /// sorts tightening datums (<see cref="IntelQuality.LobCueOnly"/>, <see cref="IntelQuality.StaleFix"/>,
    /// <see cref="IntelQuality.LaunchDatum"/>) freshest-first and assigns the closest available Red scout
    /// to each datum's SAM-aware investigation waypoint.
    /// </summary>
    public static List<ScoutAssignment> PlanAssignments(
        OpforPicture picture,
        IReadOnlyList<RedScoutCandidate> scouts,
        OpforRules rules = null)
    {
        var result = new List<ScoutAssignment>();
        if (picture == null || scouts == null || scouts.Count == 0) return result;
        rules ??= OpforRules.Load();

        // Collect all contacts requiring tightening
        var datums = new List<OpforContact>();
        for (int i = 0; i < picture.Contacts.Count; i++)
        {
            var c = picture.Contacts[i];
            if (c != null && c.RequiresTightening)
                datums.Add(c);
        }
        if (datums.Count == 0) return result;

        // Prioritize freshest datum first, then higher intel quality, then higher class priority
        datums.Sort((a, b) =>
        {
            int freshCmp = b.LastUpdatedSec.CompareTo(a.LastUpdatedSec);
            if (freshCmp != 0) return freshCmp;
            int qCmp = b.Quality.CompareTo(a.Quality);
            if (qCmp != 0) return qCmp;
            return ClassPriority(b.EstimatedClass).CompareTo(ClassPriority(a.EstimatedClass));
        });

        var usedScoutIds = new HashSet<ulong>();
        for (int d = 0; d < datums.Count; d++)
        {
            var datum = datums[d];
            int bestIdx = -1;
            float bestDist = float.MaxValue;
            Vector3 bestWp = Vector3.Zero;

            for (int s = 0; s < scouts.Count; s++)
            {
                var sc = scouts[s];
                if (!sc.Available || usedScoutIds.Contains(sc.UnitId)) continue;

                Vector3 wp = ComputeInvestigationWaypoint(datum, sc.Position, rules);
                float dist = new Vector2(wp.X - sc.Position.X, wp.Z - sc.Position.Z).Length();
                if (dist < bestDist)
                {
                    bestDist = dist;
                    bestIdx = s;
                    bestWp = wp;
                }
            }

            if (bestIdx < 0) break;
            var chosen = scouts[bestIdx];
            usedScoutIds.Add(chosen.UnitId);
            result.Add(new ScoutAssignment(
                chosen.UnitId,
                chosen.Name,
                chosen.Kind,
                datum.ContactKey,
                datum.TrackLabel,
                datum.Quality,
                bestWp,
                bestDist));
        }

        return result;
    }

    /// <summary>
    /// Computes an investigation waypoint for a Red scout to tighten <paramref name="contact"/>,
    /// keeping scouts outside <see cref="OpforRules.EstimatedBlueSamEnvelopeKm"/> when investigating
    /// positioned Escort/HVU datums and projecting along <see cref="OpforContact.LobBearingDeg"/> for LOB cues.
    /// </summary>
    public static Vector3 ComputeInvestigationWaypoint(OpforContact contact, Vector3 scoutPos, OpforRules rules = null)
    {
        rules ??= OpforRules.Load();
        if (contact == null) return scoutPos with { Y = 0f };

        float samStandoffM = Mathf.Max(rules.EstimatedBlueSamEnvelopeKm, 5f) * 1000f + 2000f;

        if (contact.HasPosition)
        {
            Vector3 targetPos = contact.EstimatedPosition with { Y = 0f };
            Vector3 fromTarget = (scoutPos with { Y = 0f }) - targetPos;
            if (fromTarget.LengthSquared() < 1f) fromTarget = Vector3.Back;
            else fromTarget = fromTarget.Normalized();

            bool samDefended = contact.EstimatedClass is EstimatedClass.Escort or EstimatedClass.HighValueUnit
                || contact.EstimatedDefenseWeight >= rules.EscortDefenseWeight;
            float standoffM = samDefended ? samStandoffM : Mathf.Min(samStandoffM, 14_000f);
            return targetPos + fromTarget * standoffM;
        }

        if (contact.HasLob)
        {
            float rad = Mathf.DegToRad(contact.LobBearingDeg);
            Vector3 ray = new(Mathf.Sin(rad), 0f, -Mathf.Cos(rad));
            float probeM = Mathf.Max(rules.LobInvestigateRangeKm, 8f) * 1000f;
            return (contact.LobOrigin with { Y = 0f }) + ray * probeM;
        }

        return scoutPos with { Y = 0f };
    }

    // -------------------------------------------------------------------------
    // Live Scene Helpers (Red-Side Assets Only)
    // -------------------------------------------------------------------------

    public List<RedScoutCandidate> GatherAvailableScouts(int redSide)
    {
        var list = new List<RedScoutCandidate>();

        foreach (var h in Helicopter.All)
        {
            if (h == null || !IsInstanceValid(h) || h.Side != redSide || h.Crashed || !h.IsAirborne) continue;
            ulong id = h.GetInstanceId();
            if (_recalledUnits.Contains(id)) continue;
            list.Add(new RedScoutCandidate(id, h.Callsign ?? h.Name, RedScoutKind.Helicopter, h.GlobalPosition, true, h));
        }

        foreach (var ac in Aircraft.Aircraft.All)
        {
            if (ac == null || !IsInstanceValid(ac) || ac.Side != redSide) continue;
            ulong id = ac.GetInstanceId();
            if (_recalledUnits.Contains(id)) continue;
            list.Add(new RedScoutCandidate(id, ac.Callsign ?? ac.Name, RedScoutKind.Aircraft, ac.GlobalPosition, true, ac));
        }

        foreach (var sh in Ship.All)
        {
            if (sh == null || !IsInstanceValid(sh) || sh.Side != redSide || sh.Sunk) continue;
            if (MilitiaShadower.Find(sh) != null) continue;
            bool isPicket = _registeredPicketShips.Contains(sh)
                || (!string.IsNullOrEmpty(sh.ModelPath) && sh.ModelPath.Contains("houbei", StringComparison.OrdinalIgnoreCase));
            if (!isPicket) continue;
            ulong id = sh.GetInstanceId();
            if (_recalledUnits.Contains(id)) continue;
            list.Add(new RedScoutCandidate(id, sh.Name, RedScoutKind.PicketShip, sh.GlobalPosition, true, sh));
        }

        return list;
    }

    private bool DispatchScout(Node3D unit, Vector3 waypoint, OpforRules rules)
    {
        if (unit == null || !IsInstanceValid(unit)) return false;

        if (unit is Aircraft.Aircraft ac)
        {
            ac.RadarEnabled = true;
            var emcon = EmconController.For(ac);
            if (emcon != null && emcon.State != EmconState.Delta)
                emcon.SetState(EmconState.Delta);
            ac.OrderMoveTo(waypoint);
            return true;
        }
        if (unit is Helicopter helo)
        {
            helo.RadarEnabled = true;
            var emcon = EmconController.For(helo);
            if (emcon != null && emcon.State != EmconState.Delta)
                emcon.SetState(EmconState.Delta);
            helo.OrderMoveTo(waypoint);
            return true;
        }
        if (unit is Ship sh)
        {
            sh.OrderMoveTo(waypoint);
            sh.OrderSpeedKnots(rules.PicketInvestigateSpeedKn);
            return true;
        }
        return false;
    }

    private void ApplyRedEmcon(OpforDirector dir, OpforRules rules)
    {
        int redSide = rules.RedSide;
        float launchRangeM = Mathf.Max(rules.RedLaunchEmconRangeKm, 10f) * 1000f;
        var priority = dir.PriorityTarget;

        LastAppliedFleetEmcon = DesiredEmconFor(dir.Posture, defendingAgainstMissiles: false, closingToLaunch: true);

        foreach (var sh in Ship.All)
        {
            if (sh == null || !IsInstanceValid(sh) || sh.Side != redSide || sh.Sunk) continue;
            // Militia shadowers remain passive (Bravo) under civilian AIS cover
            if (MilitiaShadower.Find(sh) != null) continue;

            bool defending = HasIncomingThreat(sh);
            bool closingToLaunch = true;
            if (dir.Posture is OpforPosture.StrikeCommit or OpforPosture.Exploitation
                && priority != null && priority.HasPosition)
            {
                float d = new Vector2(
                    priority.EstimatedPosition.X - sh.GlobalPosition.X,
                    priority.EstimatedPosition.Z - sh.GlobalPosition.Z).Length();
                closingToLaunch = d <= launchRangeM;
            }

            EmconState desired = DesiredEmconFor(dir.Posture, defending, closingToLaunch);
            var emcon = EmconController.For(sh);
            if (emcon != null && emcon.State != desired)
                emcon.SetState(desired);
        }
    }

    private static bool HasIncomingThreat(Ship ship)
    {
        int n = ship.GetChildCount();
        for (int i = 0; i < n; i++)
            if (ship.GetChild(i) is ThreatPicture tp && tp.Tracks.Count > 0)
                return true;
        return false;
    }

    public bool HasActiveIsrCoverage(int redSide, IReadOnlyList<RedScoutCandidate> scouts = null)
    {
        scouts ??= GatherAvailableScouts(redSide);
        for (int i = 0; i < scouts.Count; i++)
            if (scouts[i].Available) return true;

        foreach (var fr in FixedRadarSite.All)
            if (fr != null && IsInstanceValid(fr) && fr.Side == redSide && fr.IsOperationalAndLinked)
                return true;

        return false;
    }

    public static double? SecondsUntilNextRedSatellitePass(int redSide)
    {
        var orb = OrbitalScheduler.Current;
        if (orb == null) return null;
        var passes = orb.UpcomingPasses(redSide, 7200.0);
        return passes.Count > 0 ? passes[0].SecondsUntilStart : null;
    }

    private static bool HasAnyFirmTrack(OpforPicture pic)
    {
        if (pic == null) return false;
        for (int i = 0; i < pic.Contacts.Count; i++)
            if (pic.Contacts[i].Quality == IntelQuality.FirmTrack) return true;
        return false;
    }

    private static Node3D FindScoutNode(IReadOnlyList<RedScoutCandidate> scouts, ulong unitId)
    {
        for (int i = 0; i < scouts.Count; i++)
            if (scouts[i].UnitId == unitId) return scouts[i].UnitNode;
        return null;
    }

    private static int ClassPriority(EstimatedClass cls) => cls switch
    {
        EstimatedClass.HighValueUnit => 3,
        EstimatedClass.EaboSite => 2,
        EstimatedClass.Escort => 1,
        _ => 0,
    };

    public string Readout()
    {
        var rules = OpforRules.Load();
        int redSide = rules.RedSide;
        int fixedOnline = 0;
        foreach (var fr in FixedRadarSite.All)
            if (fr != null && IsInstanceValid(fr) && fr.Side == redSide && fr.IsOperationalAndLinked) fixedOnline++;

        int militiaCount = 0, militiaShadowing = 0;
        foreach (var ms in MilitiaShadower.All)
        {
            if (ms == null || !IsInstanceValid(ms) || ms.Ship == null || ms.Ship.Side != redSide || ms.Ship.Sunk) continue;
            militiaCount++;
            if (ms.State == MilitiaShadowerState.Shadowing) militiaShadowing++;
        }

        var sb = new StringBuilder();
        sb.Append($"OpforIsrCommander: Fleet EMCON={LastAppliedFleetEmcon} · Active dispatches={_activeAssignments.Count} (total {DispatchesIssued}) · Fixed radars online={fixedOnline} · Militia={militiaShadowing}/{militiaCount} shadowing.");
        if (WaitingForSatellitePass)
        {
            double? nextSat = SecondsUntilNextRedSatellitePass(redSide);
            sb.Append(nextSat.HasValue
                ? $"\n  BLIND (no scouts / fixed radar): waiting for next Red SATVUL pass in {nextSat.Value:0} s."
                : "\n  BLIND (no scouts / fixed radar): awaiting next Red orbital pass.");
        }
        for (int i = 0; i < _activeAssignments.Count; i++)
        {
            var a = _activeAssignments[i];
            sb.Append($"\n  {a.ScoutName} ({a.ScoutKind}) → {a.TrackLabel} ({a.ContactQuality}) wp=({a.InvestigationWaypoint.X / 1000f:0.#},{a.InvestigationWaypoint.Z / 1000f:0.#}) km");
        }
        return sb.ToString();
    }
}
