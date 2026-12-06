using System;
using System.Collections.Generic;
using Godot;
using NavalWargame.Sensors.Emcon;
using NavalWargame.Sensors.Esm;
using NavalWargame.Sensors.Radar;
using NavalWargame.Ships.Logistics;
using NavalWargame.Ships.Orders;

namespace NavalWargame.Ships.Wsm;

/// <summary>Current WSM submarine communications &amp; periscope-sync state.</summary>
public enum WsmCommsState
{
    DeepAutonomous,
    BellRingerPending,
    HeldByOverheadThreat,
    AscendingToSync,
    SyncingAtPeriscope,
    DivingToPatrol,
}

/// <summary>One passive sonar detection buffered locally while a submarine is deep below periscope comms depth.</summary>
public class BufferedContactReport
{
    public Node3D TargetBody;
    public RadarEcho TargetEcho;
    public RadarReturn Return;
    public Vector3 ReportedPos;
    public float PosError;
    public string SensorTag;
    public bool IsBearingOnly;
    public LobCut LobCut;
    public float SignalExcessDb;
    public double BufferedAtSec;
}

/// <summary>
/// True Water Space Management (WSM) submarine communications controller attached to <see cref="Submarine"/>.
/// When <see cref="WsmRules.EnforceSubComms"/> is enabled and the submarine is deeper than
/// <see cref="WsmRules.PeriscopeDepthMaxM"/> (default 20 m):
///   - Direct player orders via <see cref="TryIssueOrder"/> are rejected (<c>"SUB DEEP — WSM LOCKED"</c>).
///   - Outgoing passive sonar detections are buffered locally in <see cref="PendingContactReports"/> instead
///     of instantaneously leaking into friendly <see cref="TrackFiles"/> / Link 16.
///   - At each scheduled broadcast window or upon a one-way <see cref="SendVlfBellRinger"/>, the submarine
///     checks for overhead hostile surface/ASW threats; if clear, it ascends to Periscope Depth (15 m),
///     flushes buffered tracks, pulls any queued <see cref="PendingOrder"/>, and dives back below the layer.
/// </summary>
public partial class SubmarineComms : Node
{
    public Submarine Sub { get; set; }
    public WsmZone AssignedZone { get; private set; }
    public WsmCommsState State { get; private set; } = WsmCommsState.DeepAutonomous;

    public readonly List<BufferedContactReport> PendingContactReports = new();
    public OptaskOrder PendingOrder { get; private set; }
    public bool VlfBellRingerActive { get; private set; }
    public double SimClockSec { get; private set; }
    public double NextWindowTimeSec { get; private set; }
    public double SecondsUntilNextWindow => Math.Max(0.0, NextWindowTimeSec - SimClockSec);
    public int SyncsCompleted { get; private set; }
    public int ReportsFlushed { get; private set; }
    public string LastStatus { get; private set; } = "Standing by.";

    public event Action<SubmarineComms> PeriscopeSyncStarted;
    public event Action<SubmarineComms, int> ReportsUploaded;
    public event Action<SubmarineComms, OptaskOrder> QueuedOrderApplied;

    private float _vlfTimer;
    private float _windowRemaining;

    public static SubmarineComms Find(Submarine sub)
    {
        if (sub == null || !IsInstanceValid(sub)) return null;
        int n = sub.GetChildCount();
        for (int i = 0; i < n; i++)
            if (sub.GetChild(i) is SubmarineComms c) return c;
        return null;
    }

    public static SubmarineComms For(Submarine sub)
    {
        if (sub == null || !IsInstanceValid(sub)) return null;
        if (Find(sub) is { } existing) return existing;
        var comms = new SubmarineComms { Name = "SubmarineComms", Sub = sub };
        sub.AddChild(comms);
        return comms;
    }

    public override void _Ready()
    {
        Sub ??= GetParent() as Submarine;
        ScheduleNextWindow();
    }

    /// <summary>Pure-C# WSM comms lockout gate for unit tests and UI badges.</summary>
    public static bool CanReceiveDirectOrder(float currentDepthMeters, WsmRules rules, out string reason, string nextWindowLabel = null)
    {
        rules ??= WsmRules.Load();
        if (!rules.EnforceSubComms || currentDepthMeters <= rules.PeriscopeDepthMaxM)
        {
            reason = "COMMS OPEN";
            return true;
        }
        reason = string.IsNullOrEmpty(nextWindowLabel)
            ? "SUB DEEP — WSM LOCKED"
            : $"SUB DEEP — WSM LOCKED (NEXT WINDOW: {nextWindowLabel})";
        return false;
    }

    /// <summary>True when <paramref name="sub"/> is deep under enforced WSM and must buffer outgoing passive sonar contacts locally.</summary>
    public static bool ShouldBufferOutgoing(Submarine sub)
    {
        if (sub == null || !IsInstanceValid(sub) || sub.Sunk) return false;
        var rules = WsmRules.Load();
        return rules.EnforceSubComms && sub.CurrentDepthMeters > rules.PeriscopeDepthMaxM && Find(sub) != null;
    }

    /// <summary>
    /// Attempts to issue a direct OPTASK order to <paramref name="sub"/>.
    /// Rejected when <see cref="WsmRules.EnforceSubComms"/> is true and the submarine is deeper than
    /// <see cref="WsmRules.PeriscopeDepthMaxM"/>.
    /// </summary>
    public static bool TryIssueOrder(Submarine sub, OptaskOrder order, out string reason)
    {
        if (sub == null || !IsInstanceValid(sub) || sub.Sunk)
        {
            reason = "SUB UNAVAILABLE";
            return false;
        }
        var rules = WsmRules.Load();
        var comms = Find(sub);
        string winStr = comms != null ? FormatNextWindowClock(comms.SecondsUntilNextWindow) : null;
        if (!CanReceiveDirectOrder(sub.CurrentDepthMeters, rules, out reason, winStr))
            return false;

        if (order != null)
            OptaskExecutor.For(sub)?.Assign(order);
        reason = "ORDER ACCEPTED";
        return true;
    }

    /// <summary>Assigns a WSM patrol zone, dives the submarine to its patrol depth, and starts its standing OPTASK.</summary>
    public void AssignZone(WsmZone zone)
    {
        AssignedZone = zone;
        if (zone == null || Sub == null || !IsInstanceValid(Sub) || Sub.Sunk) return;

        if (zone.StandingOrder != null)
            OptaskExecutor.For(Sub)?.Assign(zone.StandingOrder);

        Sub.OrderDepth(zone.PatrolDepthM);
        State = WsmCommsState.DeepAutonomous;
        ScheduleNextWindow();
        LastStatus = $"Assigned {zone.Name} ({zone.PatrolDepthM:0} m).";
    }

    /// <summary>Stages an order in the shore broadcast queue to be pulled at the next periscope comms window.</summary>
    public void QueueOrderForNextWindow(OptaskOrder order)
    {
        PendingOrder = order;
        LastStatus = $"Order queued for next comms window ({order?.Label ?? "OPTASK"}).";
    }

    /// <summary>Sends a one-way VLF Bell-Ringer requesting the deep submarine to ascend to periscope depth when clear overhead.</summary>
    public static bool SendVlfBellRinger(Submarine sub, OptaskOrder queuedOrder = null)
    {
        var comms = For(sub);
        if (comms == null || sub.Sunk) return false;
        return comms.TriggerVlfBellRinger(queuedOrder);
    }

    public bool TriggerVlfBellRinger(OptaskOrder queuedOrder = null)
    {
        if (Sub == null || !IsInstanceValid(Sub) || Sub.Sunk) return false;
        if (queuedOrder != null) PendingOrder = queuedOrder;
        VlfBellRingerActive = true;
        float scale = Mathf.Max(LogisticsRules.Load().LogisticsTimeScale, 0.001f);
        _vlfTimer = WsmRules.Load().VlfAckDelaySec * scale;
        if (State is WsmCommsState.DeepAutonomous or WsmCommsState.DivingToPatrol)
            State = WsmCommsState.BellRingerPending;
        LastStatus = "VLF Bell-Ringer transmitted — awaiting safe ascent.";
        return true;
    }

    /// <summary>Buffers a passive sonar detection locally while deep so it does not leak instantaneously into TrackFiles.</summary>
    public void BufferContactReport(
        Node3D targetBody,
        RadarEcho targetEcho,
        RadarReturn ret,
        Vector3 reportedPos,
        float posErr,
        string sensorTag,
        bool isBearingOnly = false,
        LobCut lobCut = default,
        float signalExcessDb = 0f)
    {
        if (targetBody == null || !IsInstanceValid(targetBody)) return;
        for (int i = 0; i < PendingContactReports.Count; i++)
        {
            if (PendingContactReports[i].TargetBody == targetBody)
            {
                PendingContactReports[i].TargetEcho = targetEcho;
                PendingContactReports[i].Return = ret;
                PendingContactReports[i].ReportedPos = reportedPos;
                PendingContactReports[i].PosError = posErr;
                PendingContactReports[i].SensorTag = sensorTag;
                PendingContactReports[i].IsBearingOnly = isBearingOnly;
                PendingContactReports[i].LobCut = lobCut;
                PendingContactReports[i].SignalExcessDb = signalExcessDb;
                PendingContactReports[i].BufferedAtSec = SimClockSec;
                return;
            }
        }
        PendingContactReports.Add(new BufferedContactReport
        {
            TargetBody = targetBody,
            TargetEcho = targetEcho,
            Return = ret,
            ReportedPos = reportedPos,
            PosError = posErr,
            SensorTag = sensorTag,
            IsBearingOnly = isBearingOnly,
            LobCut = lobCut,
            SignalExcessDb = signalExcessDb,
            BufferedAtSec = SimClockSec,
        });
    }

    /// <summary>Flushes all buffered passive sonar reports into friendly TrackFiles / BearingTrackFiles.</summary>
    public int FlushPendingReports()
    {
        if (Sub == null || !IsInstanceValid(Sub) || Sub.Sunk || PendingContactReports.Count == 0)
            return 0;

        int uploaded = 0;
        foreach (var r in PendingContactReports)
        {
            if (r.TargetBody == null || !IsInstanceValid(r.TargetBody)) continue;
            if (r.IsBearingOnly)
            {
                BearingTrackFiles.ReportCut(Sub.Side, r.TargetBody, in r.LobCut, r.SignalExcessDb, "", EmitterBand.SearchRadar, r.SensorTag);
                uploaded++;
            }
            else if (r.TargetEcho != null && IsInstanceValid(r.TargetEcho) && r.TargetEcho.Alive)
            {
                TrackFiles.Report(Sub.Side, r.TargetEcho, r.Return, r.ReportedPos, r.PosError, r.SensorTag, Sub);
                uploaded++;
            }
        }
        PendingContactReports.Clear();
        ReportsFlushed += uploaded;
        if (uploaded > 0)
            ReportsUploaded?.Invoke(this, uploaded);
        return uploaded;
    }

    /// <summary>True if any hostile surface ship or aircraft is within <see cref="WsmRules.OverheadThreatClearRadiusM"/>.</summary>
    public bool HasOverheadThreat(WsmRules rules = null)
    {
        if (Sub == null || !IsInstanceValid(Sub)) return false;
        rules ??= WsmRules.Load();
        float rSq = rules.OverheadThreatClearRadiusM * rules.OverheadThreatClearRadiusM;
        Vector2 myXz = new(Sub.GlobalPosition.X, Sub.GlobalPosition.Z);

        foreach (var other in Ship.All)
        {
            if (other == null || other == Sub || !IsInstanceValid(other) || other.Sunk) continue;
            if (other.Side == Sub.Side || other.Side < 0 || other is Submarine) continue;
            Vector2 oXz = new(other.GlobalPosition.X, other.GlobalPosition.Z);
            if ((oXz - myXz).LengthSquared() <= rSq)
                return true;
        }
        return false;
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        if (dt <= 0f || Sub == null || !IsInstanceValid(Sub) || Sub.Sunk) return;
        SimClockSec += dt;

        var rules = WsmRules.Load();
        if (!rules.EnforceSubComms)
        {
            // If enforcement was turned off while reports were buffered, flush cleanly
            if (PendingContactReports.Count > 0) FlushPendingReports();
            return;
        }

        float scale = Mathf.Max(LogisticsRules.Load().LogisticsTimeScale, 0.001f);

        switch (State)
        {
            case WsmCommsState.DeepAutonomous:
                if (SimClockSec >= NextWindowTimeSec)
                    TryBeginAscentToSync(rules);
                break;

            case WsmCommsState.BellRingerPending:
                _vlfTimer = Mathf.Max(0f, _vlfTimer - dt);
                if (_vlfTimer <= 0f)
                    TryBeginAscentToSync(rules);
                break;

            case WsmCommsState.HeldByOverheadThreat:
                if (!HasOverheadThreat(rules))
                    TryBeginAscentToSync(rules);
                break;

            case WsmCommsState.AscendingToSync:
                if (HasOverheadThreat(rules))
                {
                    Sub.OrderDepth(AssignedZone?.PatrolDepthM ?? rules.PatrolDepthBelowLayerM);
                    State = WsmCommsState.HeldByOverheadThreat;
                    LastStatus = "Ascent aborted — overhead threat detected.";
                    break;
                }
                Sub.OrderDepth(rules.PeriscopeSyncDepthM);
                if (Sub.CurrentDepthMeters <= rules.PeriscopeDepthMaxM)
                {
                    State = WsmCommsState.SyncingAtPeriscope;
                    _windowRemaining = Mathf.Max((AssignedZone?.BroadcastWindowSec ?? rules.BroadcastWindowSec) * scale, 1f);
                    VlfBellRingerActive = false;
                    SyncsCompleted++;
                    int uploaded = FlushPendingReports();
                    if (PendingOrder != null)
                    {
                        var pulled = PendingOrder;
                        PendingOrder = null;
                        OptaskExecutor.For(Sub)?.Assign(pulled);
                        QueuedOrderApplied?.Invoke(this, pulled);
                    }
                    LastStatus = $"Periscope sync ({Sub.CurrentDepthMeters:0} m): uploaded {uploaded} contact(s).";
                    PeriscopeSyncStarted?.Invoke(this);
                }
                break;

            case WsmCommsState.SyncingAtPeriscope:
                // Flush any fresh contacts while at periscope depth and pull newly queued orders
                if (PendingContactReports.Count > 0) FlushPendingReports();
                if (PendingOrder != null)
                {
                    var pulled = PendingOrder;
                    PendingOrder = null;
                    OptaskExecutor.For(Sub)?.Assign(pulled);
                    QueuedOrderApplied?.Invoke(this, pulled);
                }
                _windowRemaining -= dt;
                if (_windowRemaining <= 0f || HasOverheadThreat(rules))
                {
                    float patrolDepth = AssignedZone?.PatrolDepthM ?? rules.PatrolDepthBelowLayerM;
                    Sub.OrderDepth(patrolDepth);
                    ScheduleNextWindow();
                    State = WsmCommsState.DivingToPatrol;
                    LastStatus = $"Sync complete — diving to {patrolDepth:0} m.";
                }
                break;

            case WsmCommsState.DivingToPatrol:
                float targetDepth = AssignedZone?.PatrolDepthM ?? rules.PatrolDepthBelowLayerM;
                if (Sub.CurrentDepthMeters >= Mathf.Min(targetDepth - 5f, rules.PeriscopeDepthMaxM + 15f))
                {
                    State = WsmCommsState.DeepAutonomous;
                    LastStatus = $"Deep autonomous in {AssignedZone?.Name ?? "WSM"} ({Sub.CurrentDepthMeters:0} m).";
                }
                break;
        }
    }

    private void TryBeginAscentToSync(WsmRules rules)
    {
        if (HasOverheadThreat(rules))
        {
            State = WsmCommsState.HeldByOverheadThreat;
            LastStatus = "Periscope window delayed — hostile surface unit overhead.";
            return;
        }
        Sub.OrderDepth(rules.PeriscopeSyncDepthM);
        State = WsmCommsState.AscendingToSync;
        LastStatus = $"Ascending to periscope depth ({rules.PeriscopeSyncDepthM:0} m) for comms sync.";
    }

    private void ScheduleNextWindow()
    {
        float scale = Mathf.Max(LogisticsRules.Load().LogisticsTimeScale, 0.001f);
        float interval = (AssignedZone?.BroadcastIntervalSec ?? WsmRules.Load().DefaultBroadcastIntervalSec) * scale;
        NextWindowTimeSec = SimClockSec + Mathf.Max(interval, 2f);
    }

    private static string FormatNextWindowClock(double secondsRemaining)
    {
        int totalSec = Mathf.Max(0, Mathf.RoundToInt((float)secondsRemaining));
        int min = totalSec / 60;
        int sec = totalSec % 60;
        return $"T+{min:D2}:{sec:D2}";
    }
}
