using Godot;
using NavalWargame.Ships.Logistics;
using NavalWargame.Weapons.Damage.Rules;

namespace NavalWargame.Ships.Wsm;

/// <summary>
/// Water Space Management (WSM) submarine communications lockout, broadcast window, and
/// delegated CWC OPTASK rules.
/// File: `res://ships/wsm/wsm_rules.tres` (live-editable on the F1 Tuning screen).
/// `EnforceSubComms` defaults to `false` so existing submarine test scenes retain direct control
/// until enabled by a theater scenario or selftest.
/// </summary>
[GlobalClass]
public partial class WsmRules : Resource, IReadout
{
    public const string Path = "res://ships/wsm/wsm_rules.tres";

    /// <summary>Name shown on the Tuning screen (F1).</summary>
    [Export] public string DisplayName = "WSM · Sub Comms & OPTASK";

    [ExportGroup("Submarine WSM Comms Lockout")]
    /// <summary>Opt-in Phase 3 gate: when true, deep submarines below PeriscopeDepthMaxM reject direct player orders and buffer passive sonar tracks until a periscope sync window (off by default).</summary>
    [Export] public bool EnforceSubComms = false;

    /// <summary>Maximum keel depth at which a submarine can receive direct orders and transmit Link 16 / mast comms (m). Estimate (~20 m).</summary>
    [Export(PropertyHint.Range, "5,40,1")] public float PeriscopeDepthMaxM = 20f;

    /// <summary>Target periscope depth a submarine ascends to during a scheduled broadcast window or VLF Bell-Ringer sync (m). Estimate (~15 m).</summary>
    [Export(PropertyHint.Range, "8,20,1")] public float PeriscopeSyncDepthM = 15f;

    /// <summary>Default deep patrol depth below the thermocline after completing a periscope comms sync (m). Estimate (~140 m).</summary>
    [Export(PropertyHint.Range, "40,350,5")] public float PatrolDepthBelowLayerM = 140f;

    [ExportGroup("Broadcast Windows & VLF Bell-Ringer")]
    /// <summary>Default interval between scheduled submarine periscope broadcast windows before LogisticsTimeScale (s). Estimate (1800 s = 30 min).</summary>
    [Export(PropertyHint.Range, "60,7200,60")] public float DefaultBroadcastIntervalSec = 1800f;

    /// <summary>Duration a submarine remains at periscope depth to flush buffered tracks and sync orders before LogisticsTimeScale (s). Estimate (120 s).</summary>
    [Export(PropertyHint.Range, "10,600,10")] public float BroadcastWindowSec = 120f;

    /// <summary>One-way VLF Bell-Ringer reception and acknowledge delay before a deep submarine begins ascending to periscope depth (s). Estimate (15 s).</summary>
    [Export(PropertyHint.Range, "1,120,1")] public float VlfAckDelaySec = 15f;

    /// <summary>Minimum horizontal clearance from hostile surface/ASW units required before ascending to periscope depth (m). Estimate (4500 m).</summary>
    [Export(PropertyHint.Range, "500,15000,250")] public float OverheadThreatClearRadiusM = 4500f;

    [ExportGroup("OPTASK Autonomous Execution")]
    /// <summary>Distance from a BarrierPatrol or AswProsecutionBox waypoint at which the unit turns onto the next leg (m). Estimate (350 m).</summary>
    [Export(PropertyHint.Range, "100,1500,25")] public float WaypointTurnRadiusM = 350f;

    /// <summary>Safety margin below cavitation speed maintained by escorts prosecuting passive sonar contacts (kn). Estimate (1.5 kn).</summary>
    [Export(PropertyHint.Range, "0.5,6,0.5")] public float AswQuietMarginKn = 1.5f;

    private static WsmRules _loaded;
    private static WsmRules _override;

    public static void SetOverride(WsmRules rules) => _override = rules;

    public static WsmRules Load()
    {
        if (_override != null) return _override;
        if (_loaded != null) return _loaded;
        _loaded = ResourceLoader.Exists(Path) ? ResourceLoader.Load<WsmRules>(Path) : null;
        return _loaded ??= new WsmRules();
    }

    public string Readout()
    {
        float scale = Mathf.Max(LogisticsRules.Load().LogisticsTimeScale, 0.001f);
        float effInterval = DefaultBroadcastIntervalSec * scale;
        float effWindow = BroadcastWindowSec * scale;
        return
            $"WSM Sub Comms: {(EnforceSubComms ? "ENFORCED (deep sub lockout)" : "OFF (direct control default)")} · " +
            $"Periscope comms ≤ {PeriscopeDepthMaxM:0} m (sync @ {PeriscopeSyncDepthM:0} m, patrol @ {PatrolDepthBelowLayerM:0} m).\n" +
            $"Broadcast cadence: every {DefaultBroadcastIntervalSec:0} s (effective {effInterval:0} s), window {BroadcastWindowSec:0} s (effective {effWindow:0} s), VLF ack {VlfAckDelaySec:0} s.\n" +
            $"Overhead threat clearance: {OverheadThreatClearRadiusM:0} m · OPTASK turn radius {WaypointTurnRadiusM:0} m, ASW quiet margin −{AswQuietMarginKn:0.0} kn.";
    }
}
