using System;
using System.Collections.Generic;
using Godot;
using NavalWargame.Sensors.Emcon;
using NavalWargame.Sensors.Link;
using NavalWargame.Ships;
using NavalWargame.Weapons.Sm6;

namespace NavalWargame.Weapons;

/// <summary>An active guidance channel allocation held by one launched interceptor.</summary>
public sealed class ChannelAllocation
{
    public object Key { get; init; }
    public IThreat Threat { get; set; }
    public float TimeToImpact { get; set; }
    public bool SarhMode { get; set; }
    public bool ActiveSeekerOn { get; set; }
    public bool InTerminalSarh { get; set; }
    public bool Released { get; set; }
    public Vector3? IlluminatedTargetPos { get; set; }
    public string AssignedMount { get; set; }

    /// <summary>True while consuming one midcourse Aegis uplink channel.</summary>
    public bool UsesUplink => !Released && !ActiveSeekerOn && !InTerminalSarh;

    /// <summary>True while consuming one terminal CW illuminator channel.</summary>
    public bool UsesIlluminator => !Released && SarhMode && InTerminalSarh;
}

/// <summary>A pending intercept queued due to channel saturation or VLS ripple cadence, ordered by earliest TTI.</summary>
public readonly record struct QueuedIntercept(object Key, IThreat Threat, float TimeToImpact, bool SarhMode);

/// <summary>
/// Per-ship fire-control channel limits (terminal SARH illuminators, midcourse uplinks) and VLS ripple cadence,
/// with earliest Time-to-Impact (TTI) saturation queueing.
///   - Active-seeker SM-6 (ARH): consumes 1 uplink during midcourse and 0 illuminators; terminal active seeker frees the uplink.
///   - SARH mode: consumes 1 uplink during midcourse and 1 illuminator during the terminal window (<see cref="CecRules.TerminalIllumSeconds"/>).
/// </summary>
public sealed class FireControlChannels
{
    private static readonly Dictionary<ulong, FireControlChannels> _byShip = new();

    public readonly Ship Ship;
    private readonly bool _assumeDdgDefaults;
    private readonly List<ChannelAllocation> _active = new();
    private readonly List<QueuedIntercept> _queue = new();

    public int? MaxTerminalIlluminatorsOverride { get; set; }
    public int? MaxActiveUplinksOverride { get; set; }
    public float? VlsRippleIntervalSecOverride { get; set; }
    public float? TerminalIllumSecondsOverride { get; set; }

    public float RippleCooldownRemaining { get; private set; }

    public FireControlChannels(Ship ship = null, bool assumeDdgDefaults = true)
    {
        Ship = ship;
        _assumeDdgDefaults = assumeDdgDefaults;
    }

    public FireControlChannels(int maxTerminalIlluminators, int maxActiveUplinks, float vlsRippleIntervalSec, float terminalIllumSeconds = 10f)
    {
        MaxTerminalIlluminatorsOverride = Mathf.Max(maxTerminalIlluminators, 0);
        MaxActiveUplinksOverride = Mathf.Max(maxActiveUplinks, 0);
        VlsRippleIntervalSecOverride = Mathf.Max(vlsRippleIntervalSec, 0f);
        TerminalIllumSecondsOverride = Mathf.Max(terminalIllumSeconds, 0f);
        _assumeDdgDefaults = true;
    }

    /// <summary>Returns the live <see cref="FireControlChannels"/> tracker for <paramref name="ship"/>, creating one if absent.</summary>
    public static FireControlChannels For(Ship ship)
    {
        if (ship == null || !GodotObject.IsInstanceValid(ship))
            return new FireControlChannels();
        ulong id = ship.GetInstanceId();
        if (!_byShip.TryGetValue(id, out var ch) || ch.Ship != ship)
        {
            ch = new FireControlChannels(ship, IsDdgShip(ship));
            _byShip[id] = ch;
        }
        return ch;
    }

    /// <summary>Read-only lookup for <paramref name="ship"/> (returns null if never initialized).</summary>
    public static FireControlChannels TryGet(Ship ship)
    {
        if (ship == null || !GodotObject.IsInstanceValid(ship)) return null;
        return _byShip.TryGetValue(ship.GetInstanceId(), out var ch) && ch.Ship == ship ? ch : null;
    }

    public static void Remove(Ship ship)
    {
        if (ship == null) return;
        _byShip.Remove(ship.GetInstanceId());
    }

    public static void ClearAll() => _byShip.Clear();

    private static bool IsDdgShip(Ship ship)
    {
        if (ship == null || !GodotObject.IsInstanceValid(ship)) return true;
        if (IsType054bShip(ship) || IsLhaShip(ship) || IsRenhaiShip(ship) || IsLuyang3Ship(ship)) return false;
        if (!string.IsNullOrEmpty(ship.ModelPath) && ship.ModelPath.Contains("ddg51", StringComparison.OrdinalIgnoreCase))
            return true;
        if (ship.Rig?.Mounts.ContainsKey("SPG62_Fwd") ?? false)
            return true;
        foreach (Node ch in ship.GetChildren())
            if (ch is Sm6VlsLauncher) return true;
        return false;
    }

    private static bool IsRenhaiShip(Ship ship) =>
        ship != null && GodotObject.IsInstanceValid(ship) && !string.IsNullOrEmpty(ship.ModelPath)
        && (ship.ModelPath.Contains("renhai", StringComparison.OrdinalIgnoreCase) || ship.ModelPath.Contains("055", StringComparison.OrdinalIgnoreCase));

    private static bool IsLuyang3Ship(Ship ship) =>
        ship != null && GodotObject.IsInstanceValid(ship) && !string.IsNullOrEmpty(ship.ModelPath)
        && (ship.ModelPath.Contains("luyang3", StringComparison.OrdinalIgnoreCase) || ship.ModelPath.Contains("052d", StringComparison.OrdinalIgnoreCase));

    private static bool IsType054bShip(Ship ship) =>
        ship != null && GodotObject.IsInstanceValid(ship) && !string.IsNullOrEmpty(ship.ModelPath)
        && ship.ModelPath.Contains("type054b", StringComparison.OrdinalIgnoreCase);

    private static bool IsLhaShip(Ship ship) =>
        ship != null && GodotObject.IsInstanceValid(ship) && !string.IsNullOrEmpty(ship.ModelPath)
        && ship.ModelPath.Contains("lha", StringComparison.OrdinalIgnoreCase);

    private bool IsDdg => Ship != null && GodotObject.IsInstanceValid(Ship) ? IsDdgShip(Ship) : _assumeDdgDefaults;

    /// <summary>Identifier emitted into ESM/RWR when this ship illuminates a target.</summary>
    public string IlluminatorEmitterId
    {
        get
        {
            if (IsRenhaiShip(Ship)) return "Type 055 X-Band ICWI";
            if (IsLuyang3Ship(Ship)) return "Type 052D X-Band ICWI";
            if (IsType054bShip(Ship)) return "Type 054B X-Band ICWI";
            if (IsLhaShip(Ship)) return "Mk 95 Illuminator";
            if (IsDdg) return "AN/SPG-62";
            return "Fire-Control Illuminator";
        }
    }

    public int EffectiveMaxTerminalIlluminators
    {
        get
        {
            if (MaxTerminalIlluminatorsOverride.HasValue) return MaxTerminalIlluminatorsOverride.Value;
            int baseCount = IsRenhaiShip(Ship) ? 6
                : IsLuyang3Ship(Ship) ? 4
                : IsType054bShip(Ship) ? 4
                : IsLhaShip(Ship) ? 2
                : IsDdg ? CecRules.Load().DdgMaxTerminalIlluminators
                : CecRules.Load().DefaultMaxTerminalIlluminators;
            float frac = Ships.Hulls.ShipSystemEffects.IlluminatorSurvivalFraction(Ship);
            return frac >= 0.999f ? baseCount : Mathf.RoundToInt(baseCount * frac);
        }
    }

    public int EffectiveMaxActiveUplinks
    {
        get
        {
            if (MaxActiveUplinksOverride.HasValue) return MaxActiveUplinksOverride.Value;
            if (IsRenhaiShip(Ship)) return 16;
            if (IsLuyang3Ship(Ship)) return 12;
            if (IsType054bShip(Ship)) return 8;
            if (IsLhaShip(Ship)) return 6;
            if (IsDdg) return CecRules.Load().DdgMaxActiveUplinks;
            return CecRules.Load().DefaultMaxActiveUplinks;
        }
    }

    /// <summary>Enumerates every currently tracked ship channel table (for ESM/RWR illuminator spikes).</summary>
    public static IEnumerable<FireControlChannels> AllTracked => _byShip.Values;

    /// <summary>Read-only view of active channel allocations on this ship.</summary>
    public IReadOnlyList<ChannelAllocation> ActiveAllocations => _active;

    public float EffectiveVlsRippleIntervalSec =>
        VlsRippleIntervalSecOverride ?? CecRules.Load().VlsRippleIntervalSec;

    public float EffectiveTerminalIllumSeconds =>
        TerminalIllumSecondsOverride ?? CecRules.Load().TerminalIllumSeconds;

    public int ActiveUplinks
    {
        get
        {
            int count = 0;
            for (int i = 0; i < _active.Count; i++)
                if (_active[i].UsesUplink) count++;
            return count;
        }
    }

    public int ActiveIlluminators
    {
        get
        {
            int count = 0;
            for (int i = 0; i < _active.Count; i++)
                if (_active[i].UsesIlluminator) count++;
            return count;
        }
    }

    public int ActiveTotalCount => _active.Count;
    public int QueuedCount => _queue.Count;

    /// <summary>Returns queued intercepts ordered by earliest Time-to-Impact (TTI) ascending.</summary>
    public IReadOnlyList<QueuedIntercept> GetQueuedOrderedByTti() => _queue;

    public int AvailableIlluminatorsFor(Vector3? targetPos)
    {
        int cap = EffectiveMaxTerminalIlluminators;
        return targetPos.HasValue && Ship != null
            ? BlindArcs.AvailableIlluminatorsForTarget(Ship, targetPos.Value, cap)
            : cap;
    }

    /// <summary>Checks only channel capacity (ignoring VLS ripple cadence).</summary>
    public bool CanAllocateChannel(bool sarhMode, float ttiSeconds, Vector3? targetPos, out string reason)
    {
        if (sarhMode && ttiSeconds <= EffectiveTerminalIllumSeconds)
        {
            int availIllum = AvailableIlluminatorsFor(targetPos);
            if (availIllum <= 0)
            {
                reason = "ILLUMINATOR BLIND ARC";
                return false;
            }
            if (ActiveIlluminators >= availIllum)
            {
                reason = $"ILLUMINATORS FULL ({ActiveIlluminators}/{availIllum})";
                return false;
            }
            reason = "ILLUMINATOR OK";
            return true;
        }

        int maxUp = EffectiveMaxActiveUplinks;
        if (ActiveUplinks >= maxUp)
        {
            reason = $"UPLINKS FULL ({ActiveUplinks}/{maxUp})";
            return false;
        }
        reason = "UPLINK OK";
        return true;
    }

    /// <summary>Checks both VLS ripple cadence and fire-control channel capacity.</summary>
    public bool CanLaunchNow(bool sarhMode, float ttiSeconds, Vector3? targetPos, out string reason)
    {
        if (RippleCooldownRemaining > 1e-4f)
        {
            reason = $"VLS RIPPLE ({RippleCooldownRemaining:0.0}s)";
            return false;
        }
        return CanAllocateChannel(sarhMode, ttiSeconds, targetPos, out reason);
    }

    /// <summary>
    /// Attempts to allocate a fire-control channel immediately; if saturated (or waiting on ripple),
    /// queues <paramref name="key"/> in earliest-TTI priority order instead.
    /// </summary>
    public bool TryAllocateOrQueue(
        object key,
        IThreat threat,
        float ttiSeconds,
        bool sarhMode,
        out ChannelAllocation allocation,
        out string reason,
        Vector3? targetPos = null,
        bool ignoreRipple = false)
    {
        bool ready = ignoreRipple
            ? CanAllocateChannel(sarhMode, ttiSeconds, targetPos, out reason)
            : CanLaunchNow(sarhMode, ttiSeconds, targetPos, out reason);

        if (!ready)
        {
            if (key != null) EnqueueOrUpdate(key, threat, ttiSeconds, sarhMode);
            allocation = null;
            return false;
        }

        if (key != null) RemoveFromQueue(key);
        allocation = new ChannelAllocation
        {
            Key = key ?? new object(),
            Threat = threat,
            TimeToImpact = ttiSeconds,
            SarhMode = sarhMode,
            ActiveSeekerOn = false,
            InTerminalSarh = sarhMode && ttiSeconds <= EffectiveTerminalIllumSeconds,
        };
        _active.Add(allocation);
        if (!ignoreRipple)
            RippleCooldownRemaining = Mathf.Max(EffectiveVlsRippleIntervalSec, 0f);
        return true;
    }

    public void EnqueueOrUpdate(object key, IThreat threat, float ttiSeconds, bool sarhMode)
    {
        if (key == null) return;
        for (int i = 0; i < _queue.Count; i++)
        {
            if (Equals(_queue[i].Key, key))
            {
                _queue[i] = new QueuedIntercept(key, threat ?? _queue[i].Threat, ttiSeconds, sarhMode);
                SortQueue();
                return;
            }
        }
        _queue.Add(new QueuedIntercept(key, threat, ttiSeconds, sarhMode));
        SortQueue();
    }

    public void RemoveFromQueue(object key)
    {
        if (key == null) return;
        for (int i = _queue.Count - 1; i >= 0; i--)
            if (Equals(_queue[i].Key, key)) _queue.RemoveAt(i);
    }

    public void ClearQueue() => _queue.Clear();

    /// <summary>
    /// Pops and allocates the highest-priority (earliest TTI) queued intercept that currently satisfies
    /// channel and cadence limits.
    /// </summary>
    public bool TryPopAndAllocate(
        out QueuedIntercept popped,
        out ChannelAllocation alloc,
        out string reason,
        Func<QueuedIntercept, Vector3?> posSelector = null,
        bool ignoreRipple = false)
    {
        SortQueue();
        for (int i = 0; i < _queue.Count; i++)
        {
            var item = _queue[i];
            Vector3? pos = posSelector?.Invoke(item) ?? (item.Threat != null && item.Threat.ThreatAlive ? item.Threat.ThreatPosition : null);
            bool ready = ignoreRipple
                ? CanAllocateChannel(item.SarhMode, item.TimeToImpact, pos, out reason)
                : CanLaunchNow(item.SarhMode, item.TimeToImpact, pos, out reason);
            if (!ready) continue;

            _queue.RemoveAt(i);
            popped = item;
            return TryAllocateOrQueue(item.Key, item.Threat, item.TimeToImpact, item.SarhMode, out alloc, out reason, pos, ignoreRipple);
        }
        popped = default;
        alloc = null;
        reason = _queue.Count == 0 ? "QUEUE EMPTY" : "CHANNELS SATURATED";
        return false;
    }

    /// <summary>
    /// Transitions an active ARH interceptor to autonomous active-seeker terminal phase, freeing its midcourse
    /// uplink while keeping illuminators at zero. Ignored for SARH-mode missiles.
    /// </summary>
    public void MarkActiveSeekerOn(object key)
    {
        if (key == null) return;
        for (int i = 0; i < _active.Count; i++)
        {
            var a = _active[i];
            if (Equals(a.Key, key) && !a.SarhMode)
            {
                a.ActiveSeekerOn = true;
                return;
            }
        }
    }

    /// <summary>Releases any active channel allocation and removes queued entries for <paramref name="key"/>.</summary>
    public void Release(object key)
    {
        if (key == null) return;
        for (int i = _active.Count - 1; i >= 0; i--)
        {
            if (Equals(_active[i].Key, key))
            {
                _active[i].Released = true;
                _active.RemoveAt(i);
            }
        }
        RemoveFromQueue(key);
    }

    /// <summary>
    /// Live in-flight check for a SARH missile entering or inside its terminal illumination window.
    /// Ensures the launching ship is alive, allowed to emit fire-control radar under EMCON, and has an
    /// unmasked, undamaged illuminator available to paint <paramref name="targetPos"/>.
    /// </summary>
    public bool EnsureTerminalIllumination(object key, Vector3 targetPos)
    {
        if (Ship == null || !GodotObject.IsInstanceValid(Ship) || Ship.Sunk) return false;
        var emcon = EmconController.Resolve(Ship);
        if (emcon != null && emcon.EffectiveState is EmconState.Alpha or EmconState.Bravo)
            return false; // Ship fire-control illuminators are silenced under EMCON Alpha/Bravo

        int availIllum = AvailableIlluminatorsFor(targetPos);
        if (availIllum <= 0) return false;

        ChannelAllocation alloc = null;
        for (int i = 0; i < _active.Count; i++)
        {
            if (Equals(_active[i].Key, key) && !_active[i].Released)
            {
                alloc = _active[i];
                break;
            }
        }
        if (alloc == null) return false;

        if (!alloc.InTerminalSarh)
        {
            if (ActiveIlluminators >= availIllum) return false;
            alloc.InTerminalSarh = true;
        }
        else if (ActiveIlluminators > availIllum)
        {
            alloc.InTerminalSarh = false;
            alloc.IlluminatedTargetPos = null;
            alloc.AssignedMount = null;
            return false;
        }

        alloc.IlluminatedTargetPos = targetPos;
        return true;
    }

    private readonly List<string> _tmpMounts = new();
    private readonly HashSet<string> _usedMounts = new();

    /// <summary>
    /// Advances VLS ripple cooldown, syncs live <see cref="Sm6Missile"/> active-seeker / terminal-SARH transitions,
    /// slews physical SPG-62 dishes onto illuminated targets, and prunes completed or destroyed missiles.
    /// </summary>
    public void Step(float dt)
    {
        if (dt > 0f && RippleCooldownRemaining > 0f)
            RippleCooldownRemaining = Mathf.Max(0f, RippleCooldownRemaining - dt);

        bool shipCanEmit = Ship != null && GodotObject.IsInstanceValid(Ship) && !Ship.Sunk;
        if (shipCanEmit)
        {
            var emcon = EmconController.Resolve(Ship);
            if (emcon != null && emcon.EffectiveState is EmconState.Alpha or EmconState.Bravo)
                shipCanEmit = false;
        }

        float illumWin = EffectiveTerminalIllumSeconds;
        _usedMounts.Clear();
        for (int i = _active.Count - 1; i >= 0; i--)
        {
            var a = _active[i];
            if (a.Released) { _active.RemoveAt(i); continue; }

            if (a.Key is Sm6Missile sm)
            {
                if (!GodotObject.IsInstanceValid(sm) || sm.Outcome != null || !sm.IsInsideTree())
                {
                    a.Released = true;
                    _active.RemoveAt(i);
                    continue;
                }
                if (!a.SarhMode && sm.ActiveSeekerOn)
                    a.ActiveSeekerOn = true;

                Vector3? tPos = a.Threat != null && a.Threat.ThreatAlive
                    ? a.Threat.ThreatPosition
                    : (sm.DirectTarget != null && GodotObject.IsInstanceValid(sm.DirectTarget) ? sm.DirectTarget.GlobalPosition : null);

                if (tPos is Vector3 tp)
                {
                    float dist = sm.GlobalPosition.DistanceTo(tp);
                    float tti = a.Threat != null && a.Threat.ThreatAlive
                        ? EstimateInterceptTti(sm.GlobalPosition, sm.Speed, a.Threat)
                        : dist / Mathf.Max(sm.Speed, 200f);
                    a.TimeToImpact = tti;
                    if (a.SarhMode && tti <= illumWin)
                    {
                        if (!shipCanEmit)
                        {
                            a.InTerminalSarh = false;
                            a.IlluminatedTargetPos = null;
                            a.AssignedMount = null;
                        }
                        else
                        {
                            int availIllum = AvailableIlluminatorsFor(tp);
                            if (availIllum <= 0)
                            {
                                a.InTerminalSarh = false;
                                a.IlluminatedTargetPos = null;
                                a.AssignedMount = null;
                            }
                            else if (!a.InTerminalSarh && ActiveIlluminators < availIllum)
                            {
                                a.InTerminalSarh = true;
                            }
                            if (a.InTerminalSarh)
                                a.IlluminatedTargetPos = tp;
                        }
                    }
                    // Physically slew a clear SPG-62 dish toward the illuminated target on DDG-51
                    if (a.UsesIlluminator && Ship?.Rig != null && a.IlluminatedTargetPos is Vector3 itp)
                    {
                        BlindArcs.GetClearIlluminatorMounts(Ship, itp, _tmpMounts);
                        string chosen = null;
                        if (!string.IsNullOrEmpty(a.AssignedMount) && _tmpMounts.Contains(a.AssignedMount) && !_usedMounts.Contains(a.AssignedMount))
                            chosen = a.AssignedMount;
                        else
                        {
                            for (int mi = 0; mi < _tmpMounts.Count; mi++)
                                if (!_usedMounts.Contains(_tmpMounts[mi])) { chosen = _tmpMounts[mi]; break; }
                        }
                        a.AssignedMount = chosen;
                        if (!string.IsNullOrEmpty(chosen))
                        {
                            _usedMounts.Add(chosen);
                            Vector3 local = Ship.GlobalBasis.Inverse() * (itp - Ship.GlobalPosition);
                            float train = Mathf.Atan2(local.X, -local.Z);
                            float horiz = Mathf.Max(Mathf.Sqrt(local.X * local.X + local.Z * local.Z), 1f);
                            float elev = Mathf.Atan2(local.Y - 18f, horiz);
                            Ship.Rig.SetMount(chosen, train, elev, false);
                        }
                    }
                }
            }
            else if (a.Key is Node n && (!GodotObject.IsInstanceValid(n) || n.IsQueuedForDeletion()))
            {
                a.Released = true;
                _active.RemoveAt(i);
            }
        }
    }

    public static float EstimateInterceptTti(Vector3 missilePos, float missileSpeed, IThreat threat)
    {
        if (threat == null || !threat.ThreatAlive) return float.MaxValue;
        float dist = missilePos.DistanceTo(threat.ThreatPosition);
        float closing = Mathf.Max(missileSpeed + threat.ThreatVelocity.Length() * 0.5f, 150f);
        return dist / closing;
    }

    public static float EstimateThreatTti(Ship ship, IThreat threat)
    {
        if (ship == null || threat == null || !threat.ThreatAlive) return float.MaxValue;
        Vector3 rel = threat.ThreatPosition - ship.GlobalPosition;
        float range = rel.Length();
        if (range < 0.1f) return 0f;
        Vector3 relVel = threat.ThreatVelocity - ship.Forward * ship.Speed;
        float closing = -relVel.Dot(rel) / range;
        if (closing > 1f) return range / closing;
        return 10000f + range / Mathf.Max(threat.ThreatVelocity.Length(), 50f);
    }

    private void SortQueue()
    {
        _queue.Sort((a, b) => a.TimeToImpact.CompareTo(b.TimeToImpact));
    }
}
