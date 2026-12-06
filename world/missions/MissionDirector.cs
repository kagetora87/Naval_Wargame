using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using NavalWargame.Ai.Opfor;
using NavalWargame.Aircraft;
using NavalWargame.Dev.Analysis;
using NavalWargame.Sensors.Emcon;
using NavalWargame.Sensors.Esm;
using NavalWargame.Sensors.Radar;
using NavalWargame.Ships;
using NavalWargame.Ships.Vision;
using NavalWargame.Vehicles;
using NavalWargame.Weapons;
using NavalWargame.Weapons.Doctrine;
using NavalWargame.World.Scenarios;
using NavalWargame.World.Theater;

namespace NavalWargame.World.Missions;

/// <summary>
/// Deterministic, pure-simulation-time Event-Condition-Action (ECA) mission director (`world/missions/`).
/// Evaluates <see cref="TriggerZone"/> containment, seeds <see cref="PatrolRoute"/> orders, manages
/// named boolean/integer mission flags, executes <see cref="MissionEvent"/>s deterministically on
/// simulation time in both live play and headless <see cref="CoaBatchRunner"/> batches, and emits
/// CIC Flash Traffic + AAR telemetry.
/// </summary>
public partial class MissionDirector : Node
{
    public static MissionDirector Current { get; private set; }

    /// <summary>Recorded CIC Flash Traffic alert emitted by <see cref="MissionActionKind.SendFlashTraffic"/>.</summary>
    public sealed class FlashTrafficMessage
    {
        public double TimeSec;
        public string Headline = "";
        public string Body = "";
        public FlashSeverity Severity = FlashSeverity.Info;
        public string EventId = "";
        public Vector3 WorldPosition;
    }

    private sealed class MissionEventState
    {
        public MissionEvent Spec;
        public int FireCount;
        public double LastFiredSimTime = double.NegativeInfinity;
        public readonly Dictionary<string, bool> WasInZone = new(StringComparer.OrdinalIgnoreCase);
    }

    private sealed class PatrolRouteTracker
    {
        public PatrolRoute Route;
        public TrackedUnitRef Unit;
        public bool Seeded;
        public bool Overridden;
        public int PrevWaypointCount;
        public int GroundWaypointIndex;
    }

    public ScenarioRuntime Runtime { get; set; }
    public Node SpawnWorld { get; set; }
    public ObjectiveEvaluator Objectives { get; set; }
    public DoctrineGrader Grader { get; set; }
    public AarRecorder Aar { get; set; }

    public readonly List<TriggerZone> Zones = new();
    public readonly List<PatrolRoute> Routes = new();
    public readonly List<MissionEvent> Events = new();
    public readonly List<TrackedUnitRef> TrackedUnits = new();
    public readonly List<FlashTrafficMessage> FlashHistory = new();

    public double SimClockSec { get; private set; }
    public bool MissionEnded { get; private set; }
    public MissionOutcome? EndedOutcome { get; private set; }
    public string EndedReason { get; private set; } = "";

    public IReadOnlyDictionary<string, bool> BoolFlags => _boolFlags;
    public IReadOnlyDictionary<string, int> IntFlags => _intFlags;

    public event Action<MissionEvent> EventFired;
    public event Action<MissionEvent, Vector3> EventTriggeredAt;
    public event Action<FlashTrafficMessage> FlashTrafficReceived;
    public event Action<MissionOutcome, string> MissionEndedRequested;
    public event Action<string, bool> BoolFlagChanged;
    public event Action<string, int> IntFlagChanged;

    private readonly List<MissionEventState> _eventStates = new();
    private readonly List<PatrolRouteTracker> _routeTrackers = new();
    private readonly Dictionary<string, bool> _boolFlags = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, int> _intFlags = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _pendingFlagChanges = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<int> _pendingRoeViolationSides = new();
    private bool _hooked;

    public override void _EnterTree()
    {
        Current = this;
        HookStaticSignals();
    }

    public override void _ExitTree()
    {
        UnhookStaticSignals();
        if (Current == this) Current = null;
    }

    public override void _Process(double delta)
    {
        if (delta <= 0.0 || MissionEnded) return;
        Tick(SimClockSec + delta);
    }

    private void HookStaticSignals()
    {
        if (_hooked) return;
        Missile.AnyLaunched += OnMissileLaunched;
        Missile.AnyImpacted += OnMissileImpacted;
        _hooked = true;
    }

    private void UnhookStaticSignals()
    {
        if (!_hooked) return;
        Missile.AnyLaunched -= OnMissileLaunched;
        Missile.AnyImpacted -= OnMissileImpacted;
        _hooked = false;
    }

    /// <summary>Initializes the director from a <see cref="ScenarioDefinition"/> and optional <see cref="ScenarioRuntime"/>.</summary>
    public void Initialize(ScenarioDefinition def, ScenarioRuntime runtime = null, IEnumerable<TrackedUnitRef> units = null)
    {
        Runtime = runtime ?? Runtime;
        SpawnWorld ??= runtime;
        Objectives ??= runtime?.Objectives;
        Grader ??= runtime?.Grader;
        Aar ??= runtime?.Aar;

        Initialize(
            def?.TriggerZones,
            def?.PatrolRoutes,
            def?.MissionEvents,
            units ?? runtime?.TrackedUnits);
    }

    /// <summary>Initializes the director with explicit zones, patrol routes, events, and tracked units.</summary>
    public void Initialize(
        IEnumerable<TriggerZone> zones,
        IEnumerable<PatrolRoute> routes,
        IEnumerable<MissionEvent> events,
        IEnumerable<TrackedUnitRef> units = null)
    {
        ResetState();

        if (zones != null)
            foreach (var z in zones)
                if (z != null) Zones.Add(z);

        if (routes != null)
            foreach (var r in routes)
                if (r != null) Routes.Add(r);

        if (events != null)
            foreach (var ev in events)
                if (ev != null)
                {
                    Events.Add(ev);
                    _eventStates.Add(new MissionEventState { Spec = ev });
                }

        if (units != null)
            foreach (var u in units)
                if (u != null && !TrackedUnits.Contains(u))
                    TrackedUnits.Add(u);

        SeedZoneBaselines();
        SeedAllPatrolRoutes();
    }

    /// <summary>Clears all runtime state, flags, history, and event counters for clean Monte Carlo resets.</summary>
    public void ResetState()
    {
        Zones.Clear();
        Routes.Clear();
        Events.Clear();
        TrackedUnits.Clear();
        FlashHistory.Clear();
        _eventStates.Clear();
        _routeTrackers.Clear();
        _boolFlags.Clear();
        _intFlags.Clear();
        _pendingFlagChanges.Clear();
        _pendingRoeViolationSides.Clear();
        SimClockSec = 0.0;
        MissionEnded = false;
        EndedOutcome = null;
        EndedReason = "";
    }

    public void RegisterTrackedUnit(TrackedUnitRef unit)
    {
        if (unit == null || TrackedUnits.Contains(unit)) return;
        TrackedUnits.Add(unit);
        BindUnitToMatchingRoutes(unit);
    }

    public TriggerZone FindZone(string zoneId)
    {
        if (string.IsNullOrWhiteSpace(zoneId)) return null;
        for (int i = 0; i < Zones.Count; i++)
        {
            var z = Zones[i];
            if (string.Equals(z.Id, zoneId, StringComparison.OrdinalIgnoreCase)
                || string.Equals(z.Label, zoneId, StringComparison.OrdinalIgnoreCase))
                return z;
        }
        return null;
    }

    public PatrolRoute FindRoute(string routeId)
    {
        if (string.IsNullOrWhiteSpace(routeId)) return null;
        for (int i = 0; i < Routes.Count; i++)
        {
            var r = Routes[i];
            if (string.Equals(r.Id, routeId, StringComparison.OrdinalIgnoreCase)
                || string.Equals(r.Label, routeId, StringComparison.OrdinalIgnoreCase))
                return r;
        }
        return null;
    }

    public void SetFlag(string name, bool value)
    {
        if (string.IsNullOrWhiteSpace(name)) return;
        bool hadPrev = _boolFlags.TryGetValue(name, out bool prev);
        _boolFlags[name] = value;
        if (!hadPrev || prev != value)
        {
            _pendingFlagChanges.Add(name);
            BoolFlagChanged?.Invoke(name, value);
        }
    }

    public bool GetFlag(string name, bool defaultValue = false) =>
        !string.IsNullOrWhiteSpace(name) && _boolFlags.TryGetValue(name, out bool val) ? val : defaultValue;

    public void SetIntFlag(string name, int value)
    {
        if (string.IsNullOrWhiteSpace(name)) return;
        bool hadPrev = _intFlags.TryGetValue(name, out int prev);
        _intFlags[name] = value;
        if (!hadPrev || prev != value)
        {
            _pendingFlagChanges.Add(name);
            IntFlagChanged?.Invoke(name, value);
        }
    }

    public int GetIntFlag(string name, int defaultValue = 0) =>
        !string.IsNullOrWhiteSpace(name) && _intFlags.TryGetValue(name, out int val) ? val : defaultValue;

    /// <summary>Records an ROE violation for <paramref name="side"/> to be consumed on the next <see cref="Tick"/>.</summary>
    public void NotifyRoeViolation(int side) => _pendingRoeViolationSides.Add(side);

    /// <summary>Returns how many times event <paramref name="eventId"/> has fired in this run.</summary>
    public int GetEventFireCount(string eventId)
    {
        if (string.IsNullOrWhiteSpace(eventId)) return 0;
        for (int i = 0; i < _eventStates.Count; i++)
            if (string.Equals(_eventStates[i].Spec?.Id, eventId, StringComparison.OrdinalIgnoreCase))
                return _eventStates[i].FireCount;
        return 0;
    }

    /// <summary>
    /// Manually triggers a <see cref="MissionTriggerKind.ManualInstructorInject"/> (or any named event)
    /// during live play or training injects.
    /// </summary>
    public bool FireManualInject(string eventId, bool ignoreConditions = false, bool force = false)
    {
        if (string.IsNullOrWhiteSpace(eventId)) return false;
        for (int i = 0; i < _eventStates.Count; i++)
        {
            var st = _eventStates[i];
            var ev = st.Spec;
            if (ev == null) continue;
            if (!string.Equals(ev.Id, eventId, StringComparison.OrdinalIgnoreCase)
                && !string.Equals(ev.Name, eventId, StringComparison.OrdinalIgnoreCase))
                continue;
            if (!ev.Enabled && !force) return false;
            if (!force && !CanFireNow(st, SimClockSec)) return false;
            if (!ignoreConditions && !EvaluateConditions(ev.Conditions, SimClockSec)) return false;

            ExecuteEvent(st, SimClockSec, ResolveTriggerPosition(ev.Trigger));
            return true;
        }
        return false;
    }

    /// <summary>
    /// Advances deterministic mission evaluation to simulation timestamp <paramref name="simTime"/> (seconds).
    /// Safe to invoke directly in headless tests or automatically from <see cref="_Process"/>.
    /// </summary>
    public void Tick(double simTime)
    {
        if (double.IsNaN(simTime) || double.IsInfinity(simTime)) return;
        if (simTime < 0.0) simTime = 0.0;
        SimClockSec = Math.Max(SimClockSec, simTime);
        if (MissionEnded) return;

        StepPatrolRoutes();

        var zoneEnteredThisTick = new HashSet<int>();
        var zoneLeftThisTick = new HashSet<int>();
        var enterPositions = new Dictionary<int, Vector3>();
        var leavePositions = new Dictionary<int, Vector3>();
        UpdateZoneTransitions(zoneEnteredThisTick, zoneLeftThisTick, enterPositions, leavePositions);

        var firedThisTick = new HashSet<int>();
        const int maxCascadePasses = 4;
        for (int pass = 0; pass < maxCascadePasses; pass++)
        {
            var activeChangedFlags = new HashSet<string>(_pendingFlagChanges, StringComparer.OrdinalIgnoreCase);
            _pendingFlagChanges.Clear();

            bool anyFiredInPass = false;
            for (int i = 0; i < _eventStates.Count; i++)
            {
                if (MissionEnded) break;
                if (firedThisTick.Contains(i)) continue;

                var st = _eventStates[i];
                var ev = st.Spec;
                if (ev == null || !ev.Enabled) continue;
                if (!CanFireNow(st, SimClockSec)) continue;
                if (ev.Trigger == null || ev.Trigger.Kind == MissionTriggerKind.ManualInstructorInject) continue;

                bool triggered = EvaluateTrigger(
                    i,
                    ev.Trigger,
                    SimClockSec,
                    zoneEnteredThisTick,
                    zoneLeftThisTick,
                    enterPositions,
                    leavePositions,
                    activeChangedFlags,
                    out Vector3 eventPos);
                if (!triggered) continue;
                if (!EvaluateConditions(ev.Conditions, SimClockSec)) continue;

                firedThisTick.Add(i);
                anyFiredInPass = true;
                ExecuteEvent(st, SimClockSec, eventPos);
            }

            if (!anyFiredInPass || _pendingFlagChanges.Count == 0 || MissionEnded)
                break;
        }

        _pendingFlagChanges.Clear();
        _pendingRoeViolationSides.Clear();
    }

    private static bool CanFireNow(MissionEventState st, double simTime)
    {
        var ev = st.Spec;
        if (ev.FireOnce && st.FireCount > 0)
            return false;
        if (!ev.FireOnce && ev.CooldownSec > 0f && !double.IsNegativeInfinity(st.LastFiredSimTime))
        {
            if (simTime - st.LastFiredSimTime < ev.CooldownSec - 1e-6)
                return false;
        }
        return true;
    }

    private void SeedZoneBaselines()
    {
        for (int i = 0; i < _eventStates.Count; i++)
        {
            var st = _eventStates[i];
            var trig = st.Spec?.Trigger;
            if (trig == null || trig.Kind is not (MissionTriggerKind.UnitEntersZone or MissionTriggerKind.UnitLeavesZone))
                continue;

            var zone = FindZone(trig.ZoneId);
            if (zone == null) continue;

            var matched = FindUnits(trig.Side, trig.TargetCallsign);
            for (int uIdx = 0; uIdx < matched.Count; uIdx++)
            {
                var u = matched[uIdx];
                if (!u.IsAlive) continue;
                st.WasInZone[UnitKey(u)] = zone.Contains(u.CurrentPosition);
            }
        }
    }

    private void UpdateZoneTransitions(
        HashSet<int> entered,
        HashSet<int> left,
        Dictionary<int, Vector3> enterPositions,
        Dictionary<int, Vector3> leavePositions)
    {
        for (int i = 0; i < _eventStates.Count; i++)
        {
            var st = _eventStates[i];
            var trig = st.Spec?.Trigger;
            if (trig == null || trig.Kind is not (MissionTriggerKind.UnitEntersZone or MissionTriggerKind.UnitLeavesZone))
                continue;

            var zone = FindZone(trig.ZoneId);
            if (zone == null) continue;

            var matched = FindUnits(trig.Side, trig.TargetCallsign);
            for (int uIdx = 0; uIdx < matched.Count; uIdx++)
            {
                var u = matched[uIdx];
                string key = UnitKey(u);
                if (!u.IsAlive)
                {
                    st.WasInZone[key] = false;
                    continue;
                }

                Vector3 pos = u.CurrentPosition;
                bool insideNow = zone.Contains(pos);
                bool wasInside = st.WasInZone.TryGetValue(key, out bool prev) && prev;
                st.WasInZone[key] = insideNow;

                if (!wasInside && insideNow)
                {
                    entered.Add(i);
                    enterPositions.TryAdd(i, pos);
                }
                else if (wasInside && !insideNow)
                {
                    left.Add(i);
                    leavePositions.TryAdd(i, pos);
                }
            }
        }
    }

    private bool EvaluateTrigger(
        int eventIndex,
        MissionTriggerSpec trig,
        double simTime,
        HashSet<int> zoneEnteredThisTick,
        HashSet<int> zoneLeftThisTick,
        Dictionary<int, Vector3> enterPositions,
        Dictionary<int, Vector3> leavePositions,
        HashSet<string> activeChangedFlags,
        out Vector3 eventPos)
    {
        eventPos = Vector3.Zero;

        switch (trig.Kind)
        {
            case MissionTriggerKind.TimeElapsed:
                return simTime >= trig.ElapsedSec - 1e-6;

            case MissionTriggerKind.UnitEntersZone:
                if (!zoneEnteredThisTick.Contains(eventIndex)) return false;
                eventPos = enterPositions.TryGetValue(eventIndex, out var ep)
                    ? ep
                    : (FindZone(trig.ZoneId)?.EffectiveCenter ?? Vector3.Zero);
                return true;

            case MissionTriggerKind.UnitLeavesZone:
                if (!zoneLeftThisTick.Contains(eventIndex)) return false;
                eventPos = leavePositions.TryGetValue(eventIndex, out var lp)
                    ? lp
                    : (FindZone(trig.ZoneId)?.EffectiveCenter ?? Vector3.Zero);
                return true;

            case MissionTriggerKind.UnitDetectedBySide:
                return EvaluateUnitDetected(trig, out eventPos);

            case MissionTriggerKind.UnitDamagedOrSunk:
                return EvaluateUnitDamagedOrSunk(trig, out eventPos);

            case MissionTriggerKind.SiteOperationalBelow:
                return EvaluateSiteOperationalBelow(trig, out eventPos);

            case MissionTriggerKind.RoeViolated:
                if (_pendingRoeViolationSides.Count == 0) return false;
                return trig.Side.HasValue
                    ? _pendingRoeViolationSides.Contains(trig.Side.Value)
                    : _pendingRoeViolationSides.Count > 0;

            case MissionTriggerKind.FlagChanged:
                return !string.IsNullOrWhiteSpace(trig.FlagName)
                    && activeChangedFlags.Contains(trig.FlagName);

            default:
                return false;
        }
    }

    private bool EvaluateUnitDetected(MissionTriggerSpec trig, out Vector3 eventPos)
    {
        eventPos = Vector3.Zero;
        int detectorSide = trig.Side ?? 0;

        foreach (var tr in TrackFiles.Of(detectorSide))
        {
            if (tr?.Echo?.Body == null || !GodotObject.IsInstanceValid(tr.Echo.Body) || (tr.Echo.Ship?.Sunk ?? false))
                continue;
            if (!MatchesTrackTarget(tr.Echo.Body, tr.Echo.Ship, tr.Echo.Side, tr.Name, detectorSide, trig.TargetCallsign))
                continue;
            eventPos = tr.Position;
            return true;
        }

        foreach (var bt in BearingTrackFiles.Of(detectorSide))
        {
            if (bt == null || !bt.HasAnyFix || bt.TargetOwner == null || !GodotObject.IsInstanceValid(bt.TargetOwner))
                continue;
            int tSide = bt.TargetOwner is Ship sh ? sh.Side : -1;
            if (!MatchesTrackTarget(bt.TargetOwner, bt.TargetOwner as Ship, tSide, bt.Name, detectorSide, trig.TargetCallsign))
                continue;
            eventPos = bt.HasFix ? bt.FixPosition : bt.TargetOwner.GlobalPosition;
            return true;
        }

        return false;
    }

    private bool MatchesTrackTarget(Node3D body, Ship ship, int targetSide, string trackName, int detectorSide, string callsignFilter)
    {
        if (string.IsNullOrWhiteSpace(callsignFilter))
            return targetSide != detectorSide && targetSide != VisionRules.NeutralSide;

        if (string.Equals(trackName, callsignFilter, StringComparison.OrdinalIgnoreCase))
            return true;
        if (body != null && GodotObject.IsInstanceValid(body)
            && string.Equals(body.Name.ToString(), callsignFilter, StringComparison.OrdinalIgnoreCase))
            return true;
        if (ship != null && GodotObject.IsInstanceValid(ship)
            && string.Equals(ship.Name.ToString(), callsignFilter, StringComparison.OrdinalIgnoreCase))
            return true;

        var units = FindUnits(null, callsignFilter);
        for (int i = 0; i < units.Count; i++)
        {
            var u = units[i];
            if (u.Node != null && (u.Node == body || u.Node == ship))
                return true;
        }
        return false;
    }

    private bool EvaluateUnitDamagedOrSunk(MissionTriggerSpec trig, out Vector3 eventPos)
    {
        eventPos = Vector3.Zero;
        if (string.IsNullOrWhiteSpace(trig.TargetCallsign) && !trig.Side.HasValue)
            return false;

        var matched = FindUnits(trig.Side, trig.TargetCallsign);
        float thresh = Mathf.Clamp(trig.Threshold01, 0f, 1f);
        for (int i = 0; i < matched.Count; i++)
        {
            var u = matched[i];
            if (!u.IsAlive || GetUnitHpShare(u) <= thresh + 1e-4f)
            {
                eventPos = u.CurrentPosition;
                return true;
            }
        }
        return false;
    }

    private bool EvaluateSiteOperationalBelow(MissionTriggerSpec trig, out Vector3 eventPos)
    {
        eventPos = Vector3.Zero;
        var reg = TheaterSiteRegistry.Current;
        if (reg == null) return false;

        string siteKey = !string.IsNullOrWhiteSpace(trig.SiteId) ? trig.SiteId : trig.TargetCallsign;
        float thresh = Mathf.Clamp(trig.Threshold01, 0f, 1f);

        foreach (var site in reg.Sites)
        {
            if (site == null) continue;
            if (!string.IsNullOrWhiteSpace(siteKey))
            {
                bool nameMatch = string.Equals(site.Name, siteKey, StringComparison.OrdinalIgnoreCase);
                bool kindMatch = string.Equals(site.Kind.ToString(), siteKey, StringComparison.OrdinalIgnoreCase)
                    && (!trig.Side.HasValue || site.Side == trig.Side.Value);
                if (!nameMatch && !kindMatch) continue;
            }
            else if (trig.Side.HasValue && site.Side != trig.Side.Value)
            {
                continue;
            }

            if (site.Operational01 < thresh - 1e-4f || site.Hp <= 0f)
            {
                eventPos = site.WorldPos;
                return true;
            }
        }
        return false;
    }

    private bool EvaluateConditions(IReadOnlyList<MissionConditionSpec> conditions, double simTime)
    {
        if (conditions == null || conditions.Count == 0)
            return true;

        for (int i = 0; i < conditions.Count; i++)
        {
            var c = conditions[i];
            if (c == null) continue;

            bool raw = c.Kind switch
            {
                MissionConditionKind.FlagIs => GetFlag(c.FlagName) == c.ExpectedBool,
                MissionConditionKind.FlagEquals => GetIntFlag(c.FlagName) == c.ExpectedInt,
                MissionConditionKind.ElapsedGreaterThan => simTime > c.ElapsedSec,
                MissionConditionKind.UnitAlive => IsAnyMatchingUnitAlive(c.TargetCallsign),
                MissionConditionKind.SideUnitCountInZone => CountSideUnitsInZone(c.Side, c.ZoneId) >= Math.Max(0, c.MinCount),
                _ => true,
            };

            bool ok = c.Negate ? !raw : raw;
            if (!ok) return false;
        }
        return true;
    }

    private bool IsAnyMatchingUnitAlive(string callsign)
    {
        if (string.IsNullOrWhiteSpace(callsign)) return false;
        var matched = FindUnits(null, callsign);
        for (int i = 0; i < matched.Count; i++)
            if (matched[i].IsAlive) return true;
        return false;
    }

    private int CountSideUnitsInZone(int side, string zoneId)
    {
        var zone = FindZone(zoneId);
        if (zone == null) return 0;

        int? sideFilter = side >= 0 ? side : null;
        var units = FindUnits(sideFilter, "");
        int count = 0;
        for (int i = 0; i < units.Count; i++)
        {
            var u = units[i];
            if (u.IsAlive && zone.Contains(u.CurrentPosition))
                count++;
        }
        return count;
    }

    private void ExecuteEvent(MissionEventState st, double simTime, Vector3 eventPos)
    {
        var ev = st.Spec;
        st.FireCount++;
        st.LastFiredSimTime = simTime;

        EventFired?.Invoke(ev);
        EventTriggeredAt?.Invoke(ev, eventPos);

        if (ev.Actions == null) return;
        for (int i = 0; i < ev.Actions.Count; i++)
        {
            var act = ev.Actions[i];
            if (act == null) continue;
            ExecuteAction(ev, act, simTime, eventPos);
        }
    }

    private void ExecuteAction(MissionEvent ev, MissionActionSpec act, double simTime, Vector3 eventPos)
    {
        switch (act.Kind)
        {
            case MissionActionKind.SpawnWave:
                ExecuteSpawnWave(act);
                break;

            case MissionActionKind.SendFlashTraffic:
                ExecuteSendFlashTraffic(ev, act, simTime, eventPos);
                break;

            case MissionActionKind.SetOpforDoctrine:
                OpforPresets.Apply(act.OpforDoctrine, act.EnableOpfor);
                break;

            case MissionActionKind.SetUnitEmcon:
                ExecuteSetUnitEmcon(act);
                break;

            case MissionActionKind.ShiftWeather:
                ExecuteShiftWeather(act);
                break;

            case MissionActionKind.SetFlag:
                SetFlag(act.FlagName, act.FlagBoolValue);
                break;

            case MissionActionKind.SetIntFlag:
                SetIntFlag(act.FlagName, act.FlagIntValue);
                break;

            case MissionActionKind.AddOrUpdateObjective:
                if (act.Objective != null)
                    (Objectives ?? Runtime?.Objectives)?.AddOrUpdateObjective(act.Objective);
                break;

            case MissionActionKind.EndMission:
                MissionEnded = true;
                EndedOutcome = act.Outcome;
                EndedReason = act.EndReason ?? "";
                (Objectives ?? Runtime?.Objectives)?.ForceEnd(act.Outcome.ToMissionResult(), act.EndReason);
                MissionEndedRequested?.Invoke(act.Outcome, EndedReason);
                break;
        }
    }

    private void ExecuteSpawnWave(MissionActionSpec act)
    {
        if (act.SpawnUnits == null || act.SpawnUnits.Count == 0) return;
        Node world = SpawnWorld ?? Runtime ?? GetParent();
        if (world == null || !IsInstanceValid(world)) return;

        var spawned = ScenarioLoader.SpawnUnitWave(act.SpawnUnits, world, Runtime);
        PatrolRoute explicitRoute = !string.IsNullOrWhiteSpace(act.AssignPatrolRouteId)
            ? FindRoute(act.AssignPatrolRouteId)
            : null;

        for (int i = 0; i < spawned.Count; i++)
        {
            var u = spawned[i];
            RegisterTrackedUnit(u);
            if (explicitRoute != null)
                BindUnitToRoute(u, explicitRoute);
        }
    }

    private void ExecuteSendFlashTraffic(MissionEvent ev, MissionActionSpec act, double simTime, Vector3 eventPos)
    {
        var msg = new FlashTrafficMessage
        {
            TimeSec = simTime,
            Headline = act.Headline ?? "",
            Body = act.Body ?? "",
            Severity = act.Severity,
            EventId = ev?.Id ?? "",
            WorldPosition = eventPos,
        };
        FlashHistory.Add(msg);
        FlashTrafficReceived?.Invoke(msg);
    }

    private void ExecuteSetUnitEmcon(MissionActionSpec act)
    {
        if (string.IsNullOrWhiteSpace(act.TargetCallsign)) return;
        var matched = FindUnits(null, act.TargetCallsign);
        for (int i = 0; i < matched.Count; i++)
        {
            var node = matched[i].Node;
            if (node != null && IsInstanceValid(node))
                EmconController.For(node)?.SetState(act.EmconState);
        }
    }

    private static void ExecuteShiftWeather(MissionActionSpec act)
    {
        var cur = Conditions.Settings;
        var next = ReferenceEquals(cur, ConditionsSettings.Load())
            ? (ConditionsSettings)cur.Duplicate()
            : cur;

        string wf = ResolveWeatherPath(act.WeatherFile);
        if (!string.IsNullOrWhiteSpace(wf))
            next.WeatherFile = wf;

        if (act.WindSpeedMs is float windSpeed && windSpeed >= 0f)
        {
            Wind.Speed = windSpeed;
            next.SeaStateFromWind = true;
        }
        if (act.SeaStateOverride is int ss)
        {
            next.SeaStateFromWind = false;
            next.SeaState = Mathf.Clamp(ss, 0, 9);
        }

        Conditions.Use(next);
    }

    private static string ResolveWeatherPath(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "";
        if (raw.StartsWith("res://", StringComparison.OrdinalIgnoreCase)) return raw;
        string candidate = $"{WeatherSettings.Root}/{raw.Trim().ToLowerInvariant()}.tres";
        return ResourceLoader.Exists(candidate) ? candidate : raw;
    }

    // ---- PatrolRoute seeding & loop tracking ----

    private void SeedAllPatrolRoutes()
    {
        _routeTrackers.Clear();
        for (int i = 0; i < TrackedUnits.Count; i++)
            BindUnitToMatchingRoutes(TrackedUnits[i]);
    }

    private void BindUnitToMatchingRoutes(TrackedUnitRef unit)
    {
        if (unit == null) return;
        for (int rIdx = 0; rIdx < Routes.Count; rIdx++)
        {
            var route = Routes[rIdx];
            if (route != null && route.MatchesUnit(unit))
                BindUnitToRoute(unit, route);
        }
    }

    private void BindUnitToRoute(TrackedUnitRef unit, PatrolRoute route)
    {
        if (unit == null || route == null || route.Waypoints == null || route.Waypoints.Count == 0)
            return;

        for (int i = 0; i < _routeTrackers.Count; i++)
        {
            if (_routeTrackers[i].Unit == unit && _routeTrackers[i].Route == route)
                return;
        }

        bool seeded = route.ApplyToUnit(unit.Node);
        _routeTrackers.Add(new PatrolRouteTracker
        {
            Route = route,
            Unit = unit,
            Seeded = seeded,
            PrevWaypointCount = GetCurrentWaypointCount(unit.Node),
            GroundWaypointIndex = 0,
        });
    }

    private void StepPatrolRoutes()
    {
        for (int i = 0; i < _routeTrackers.Count; i++)
        {
            var tr = _routeTrackers[i];
            if (tr.Overridden || tr.Unit == null || !tr.Unit.IsAlive || tr.Route.Waypoints.Count == 0)
                continue;

            var node = tr.Unit.Node;
            if (!tr.Seeded)
            {
                tr.Seeded = tr.Route.ApplyToUnit(node);
                tr.PrevWaypointCount = GetCurrentWaypointCount(node);
                continue;
            }

            switch (node)
            {
                case Ship ship:
                    StepShipRouteTracker(tr, ship);
                    break;
                case Aircraft.Aircraft ac:
                    StepAircraftRouteTracker(tr, ac);
                    break;
                case Helicopter helo:
                    StepHeloRouteTracker(tr, helo);
                    break;
                case GroundVehicleBase gv:
                    StepGroundRouteTracker(tr, gv);
                    break;
            }
        }
    }

    private static void StepShipRouteTracker(PatrolRouteTracker tr, Ship ship)
    {
        if (ship.Formation != null || ship.PatrolBox.HasValue)
        {
            tr.Overridden = true;
            return;
        }

        int count = ship.MoveWaypoints.Count;
        if (count > 0)
        {
            if (!IsRouteWaypoint(tr.Route, ship.MoveWaypoints[0]))
            {
                tr.Overridden = true;
                return;
            }
            tr.PrevWaypointCount = count;
            return;
        }

        if (tr.PrevWaypointCount > 1)
        {
            // ClearOrders() dropped multiple remaining waypoints at once -> commander override
            tr.Overridden = true;
            return;
        }

        if (tr.Route.Loop && tr.PrevWaypointCount == 1)
        {
            tr.Route.ApplyToUnit(ship);
            tr.PrevWaypointCount = ship.MoveWaypoints.Count;
        }
        else
        {
            tr.PrevWaypointCount = 0;
        }
    }

    private static void StepAircraftRouteTracker(PatrolRouteTracker tr, Aircraft.Aircraft ac)
    {
        if (ac.PatrolBox.HasValue)
        {
            tr.Overridden = true;
            return;
        }
        if (ac.MoveWaypoints.Count > 0 && !IsRouteWaypoint(tr.Route, ac.MoveWaypoints[0]))
        {
            tr.Overridden = true;
            return;
        }
        if (!tr.Route.Loop || tr.Route.Waypoints.Count < 2)
            return;

        if (ac.MoveWaypoints.Count == 1)
        {
            Vector3 flat = ac.GlobalPosition with { Y = 0f };
            Vector3 wp = ac.MoveWaypoints[0] with { Y = 0f };
            float arrive = ac.Settings?.ArrivalRadius ?? 1200f;
            if (ac.MissionStatus == "ORBITING WAYPOINT" || flat.DistanceTo(wp) < arrive + 25f)
                tr.Route.ApplyToUnit(ac);
        }
    }

    private static void StepHeloRouteTracker(PatrolRouteTracker tr, Helicopter helo)
    {
        if (!helo.IsAirborne) return;
        if (helo.PatrolBox.HasValue)
        {
            tr.Overridden = true;
            return;
        }

        int count = helo.MoveWaypoints.Count;
        if (count > 0)
        {
            if (!IsRouteWaypoint(tr.Route, helo.MoveWaypoints[0]))
            {
                tr.Overridden = true;
                return;
            }
            tr.PrevWaypointCount = count;
            return;
        }

        if (tr.PrevWaypointCount > 1)
        {
            tr.Overridden = true;
            return;
        }

        if (tr.Route.Loop && tr.PrevWaypointCount == 1)
        {
            tr.Route.ApplyToUnit(helo);
            tr.PrevWaypointCount = helo.MoveWaypoints.Count;
        }
        else
        {
            tr.PrevWaypointCount = 0;
        }
    }

    private static void StepGroundRouteTracker(PatrolRouteTracker tr, GroundVehicleBase gv)
    {
        if (gv.DriveRoute.Count > 0) return;

        int nextIdx = tr.GroundWaypointIndex + 1;
        if (nextIdx >= tr.Route.Waypoints.Count)
        {
            if (!tr.Route.Loop) return;
            nextIdx = 0;
        }
        tr.GroundWaypointIndex = nextIdx;
        gv.OrderDriveTo(tr.Route.Waypoints[nextIdx]);
    }

    private static bool IsRouteWaypoint(PatrolRoute route, Vector3 pt)
    {
        for (int i = 0; i < route.Waypoints.Count; i++)
        {
            var wp = route.Waypoints[i];
            float dx = wp.X - pt.X;
            float dz = wp.Z - pt.Z;
            if (dx * dx + dz * dz < 9f) return true;
        }
        return false;
    }

    private static int GetCurrentWaypointCount(Node3D node) => node switch
    {
        Ship s => s.MoveWaypoints.Count,
        Aircraft.Aircraft ac => ac.MoveWaypoints.Count,
        Helicopter h => h.MoveWaypoints.Count,
        GroundVehicleBase gv => gv.DriveRoute.Count,
        _ => 0,
    };

    // ---- Unit lookup & HP helpers ----

    private List<TrackedUnitRef> FindUnits(int? side, string targetCallsign)
    {
        var source = TrackedUnits.Count > 0 ? TrackedUnits : BuildFallbackUnitList();
        var list = new List<TrackedUnitRef>();

        if (!string.IsNullOrWhiteSpace(targetCallsign))
        {
            // Pass 1: exact Id / Callsign / NodeName match
            for (int i = 0; i < source.Count; i++)
            {
                var u = source[i];
                if (side.HasValue && u.Side != side.Value) continue;
                if (string.Equals(u.Id, targetCallsign, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(u.Callsign, targetCallsign, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(u.NodeName, targetCallsign, StringComparison.OrdinalIgnoreCase))
                {
                    list.Add(u);
                }
            }
            if (list.Count > 0) return list;

            // Pass 2: ClassId fallback if caller targeted a class name (e.g. "houbei")
            string normClass = ScenarioDefinition.NormalizeClassId(targetCallsign);
            for (int i = 0; i < source.Count; i++)
            {
                var u = source[i];
                if (side.HasValue && u.Side != side.Value) continue;
                if (string.Equals(u.ClassId, normClass, StringComparison.OrdinalIgnoreCase))
                    list.Add(u);
            }
            return list;
        }

        for (int i = 0; i < source.Count; i++)
        {
            var u = source[i];
            if (side.HasValue && u.Side != side.Value) continue;
            list.Add(u);
        }
        return list;
    }

    private static List<TrackedUnitRef> BuildFallbackUnitList()
    {
        var list = new List<TrackedUnitRef>();
        foreach (var sh in Ship.All)
        {
            if (sh == null || !IsInstanceValid(sh)) continue;
            list.Add(new TrackedUnitRef
            {
                Id = sh.Name,
                Callsign = sh.Name,
                NodeName = sh.Name,
                Side = sh.Side,
                Node = sh,
            });
        }
        foreach (var ac in Aircraft.Aircraft.All)
        {
            if (ac == null || !IsInstanceValid(ac)) continue;
            list.Add(new TrackedUnitRef
            {
                Id = ac.Callsign,
                Callsign = ac.Callsign,
                NodeName = ac.Name,
                Side = ac.Side,
                Node = ac,
            });
        }
        foreach (var h in Helicopter.All)
        {
            if (h == null || !IsInstanceValid(h)) continue;
            list.Add(new TrackedUnitRef
            {
                Id = h.Callsign,
                Callsign = h.Callsign,
                NodeName = h.Name,
                Side = h.Side,
                Node = h,
            });
        }
        foreach (var gv in GroundVehicleBase.All)
        {
            if (gv == null || !IsInstanceValid(gv)) continue;
            list.Add(new TrackedUnitRef
            {
                Id = gv.Name,
                Callsign = gv.Name,
                NodeName = gv.Name,
                Side = gv.Side,
                Node = gv,
            });
        }
        return list;
    }

    public static float GetUnitHpShare(TrackedUnitRef unit)
    {
        if (unit == null || !unit.IsAlive) return 0f;
        if (unit.Node is Ship sh)
        {
            if (sh.Sunk || (sh.Damage?.State?.Foundering ?? false)) return 0f;
            var secs = sh.Damage?.State?.Sections;
            if (secs != null && secs.Count > 0)
            {
                float hp = 0f, max = 0f;
                for (int i = 0; i < secs.Count; i++)
                {
                    hp += MathF.Max(0f, secs[i].Hp);
                    max += MathF.Max(0f, secs[i].MaxHp);
                }
                return max > 0f ? Mathf.Clamp(hp / max, 0f, 1f) : 1f;
            }
            return 1f;
        }
        if (unit.Node is FixedRadarSite fr && fr.Site != null)
            return fr.Site.Operational01;
        if (unit.Site != null)
            return unit.Site.Operational01;
        if (unit.Node is GroundVehicleBase gv)
            return gv.Destroyed ? 0f : 1f;
        if (unit.Node is Helicopter h)
            return h.Crashed ? 0f : 1f;
        return 1f;
    }

    private Vector3 ResolveTriggerPosition(MissionTriggerSpec trig)
    {
        if (trig == null) return Vector3.Zero;
        if (!string.IsNullOrWhiteSpace(trig.ZoneId) && FindZone(trig.ZoneId) is { } z)
            return z.EffectiveCenter;
        if (!string.IsNullOrWhiteSpace(trig.TargetCallsign))
        {
            var matched = FindUnits(trig.Side, trig.TargetCallsign);
            if (matched.Count > 0) return matched[0].CurrentPosition;
        }
        return Vector3.Zero;
    }

    private static string UnitKey(TrackedUnitRef u) =>
        u.Node != null && IsInstanceValid(u.Node)
            ? $"node:{u.Node.GetInstanceId()}"
            : $"id:{u.Id}|{u.Callsign}|{u.NodeName}";

    // ---- ROE violation hooks (consumed deterministically inside Tick) ----

    private void OnMissileLaunched(Missile m)
    {
        if (m == null) return;
        bool neutralTarget =
            (m.Target != null && IsInstanceValid(m.Target) && m.Target.Side == VisionRules.NeutralSide)
            || (m.CuedTrack?.Disposition == TrackDisposition.Neutral)
            || (m.CuedTrack?.Echo?.Ship != null && m.CuedTrack.Echo.Ship.Side == VisionRules.NeutralSide);

        if (neutralTarget)
        {
            _pendingRoeViolationSides.Add(m.LaunchSide);
            return;
        }

        if (RoeRules.Load().Enforced && m.CuedTrack != null)
        {
            var roe = RoeEvaluator.GetRoe(m.LauncherShip);
            if (roe is RoeState.WeaponsTight or RoeState.WeaponsHold)
            {
                var rec = PidLedger.Find(m.CuedTrack);
                bool verified = rec != null && (rec.ForceAuthorized || rec.HasHostileAct || rec.HostileSourceCount >= RoeRules.Load().TightMinHostileSources);
                if (!verified)
                    _pendingRoeViolationSides.Add(m.LaunchSide);
            }
        }
    }

    private void OnMissileImpacted(Missile m, Vector3 at, bool hit)
    {
        if (m == null) return;
        if (hit)
        {
            var struck = m.StruckShip ?? m.LockedShip ?? m.Target;
            if (struck != null && IsInstanceValid(struck) && struck.Side == VisionRules.NeutralSide)
                _pendingRoeViolationSides.Add(m.LaunchSide);
            return;
        }

        if (SiteAssetHooks.HitNeutralCiviliansAt(at, 1.5f).Count > 0)
            _pendingRoeViolationSides.Add(m.LaunchSide);
    }
}
