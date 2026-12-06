using System.Text;
using Godot;
using NavalWargame.Ships.Logistics;
using NavalWargame.Weapons.Damage.Rules;
using NavalWargame.World.Campaign;

namespace NavalWargame.Aircraft.Airbase;

/// <summary>
/// Shared tuning rules for Slice 5 Phase 1 (Air Wing &amp; Airbase Ops): unified Land Airfield and
/// STOBAR/EMALS Carrier deck-cycle thresholds, WOD limits, runway operational cutoff, and turnaround
/// logistics consumption.
/// File: <c>res://aircraft/airwing_rules.tres</c> (Tuning screen, F1).
/// Backward compatibility: <see cref="EnforceFuelAndDeckOps"/> defaults to <c>false</c>.
/// </summary>
[GlobalClass]
public partial class AirWingRules : Resource, IReadout
{
    public const string Path = "res://aircraft/airwing_rules.tres";

    /// <summary>Name shown on the Tuning screen (F1).</summary>
    [Export] public string DisplayName = "Air Wing · Airbase & Carrier Deck Ops";

    [ExportGroup("Gate & Operational Thresholds")]
    /// <summary>Opt-in Slice 5 gate: when true, air wing fuel and deck-ops constraints apply globally (off by default for backward compatibility).</summary>
    [Export] public bool EnforceFuelAndDeckOps = false;
    /// <summary>Minimum TheaterSite Operational01 (0-1) required for a LandAirfield to launch or recover fixed-wing aircraft (below = runway cratered). Estimate (0.40).</summary>
    [Export(PropertyHint.Range, "0.05,0.9,0.05")] public float LandAirfieldMinOperational = 0.40f;
    /// <summary>Maximum Sea State (0-9) permitting fixed-wing carrier launch and recovery operations. Estimate (Sea State 6).</summary>
    [Export(PropertyHint.Range, "1,9,1")] public int MaxFlightOpsSeaState = 6;
    /// <summary>Maximum safe relative wind angle off the carrier bow for fixed-wing flight ops (deg). Estimate (±25 deg).</summary>
    [Export(PropertyHint.Range, "5,60,1")] public float CarrierMaxWindOffBowDeg = 25f;
    /// <summary>Maximum safe relative wind-over-deck speed for fixed-wing carrier flight ops (kn). Estimate (55 kn).</summary>
    [Export(PropertyHint.Range, "20,80,1")] public float CarrierMaxWodKnots = 55f;
    /// <summary>Maximum horizontal capture distance from an airbase or carrier deck for inbound recovering aircraft (m). Estimate (2,800 m).</summary>
    [Export(PropertyHint.Range, "300,6000,100")] public float RecoveryCaptureRadiusM = 2800f;

    [ExportGroup("Turnaround Logistics")]
    /// <summary>Default aviation fuel consumed per sortie turnaround from host site or carrier bunker (t). Estimate (5.0 t).</summary>
    [Export(PropertyHint.Range, "0,50,0.5")] public float TurnaroundFuelTonsPerSortie = 5.0f;
    /// <summary>Default ordnance units drawn from host TheaterSite VlsStocks or carrier magazine per turnaround. Estimate (2).</summary>
    [Export(PropertyHint.Range, "0,16,1")] public int TurnaroundOrdnancePerSortie = 2;
    /// <summary>Minimum effective timer floor under heavy time compression (s). Estimate (0.25 s).</summary>
    [Export(PropertyHint.Range, "0.05,10,0.05")] public float MinCycleTimerSec = 0.25f;
    /// <summary>When true, aircraft hold in TurningAround if host aviation fuel or required ordnance stock reaches zero. Estimate.</summary>
    [Export] public bool BlockTurnaroundWhenDry = false;

    [ExportGroup("Fuel & Aerial Refueling (AAR)")]
    /// <summary>Default afterburner fuel burn multiplier relative to economical cruise burn (x). Estimate (4.2x).</summary>
    [Export(PropertyHint.Range, "1,8,0.1")] public float DefaultAfterburnerMultiplier = 4.2f;
    /// <summary>Default landing and holding reserve margin added to Bingo fuel (0-1). Estimate (0.15 = 15%).</summary>
    [Export(PropertyHint.Range, "0.05,0.4,0.01")] public float DefaultReserveFuelMargin = 0.15f;
    /// <summary>Joker-to-Bingo fuel multiplier triggering relief-on-station alerts before Bingo RTB (x). Estimate (1.25x).</summary>
    [Export(PropertyHint.Range, "1.05,2.0,0.05")] public float DefaultJokerBingoFactor = 1.25f;
    /// <summary>Horizontal radius within which a receiving aircraft can hook up to an orbiting tanker (m). Estimate (400 m).</summary>
    [Export(PropertyHint.Range, "100,2000,50")] public float AarHookupRadiusM = 400f;
    /// <summary>Base aerial refueling fuel transfer rate before LogisticsTimeScale compression (kg/s). Estimate (25 kg/s).</summary>
    [Export(PropertyHint.Range, "5,200,5")] public float AarTransferRateKgPerSec = 25f;
    /// <summary>Maximum altitude mismatch permitted for AAR boom/drogue hookup (m). Estimate (250 m).</summary>
    [Export(PropertyHint.Range, "50,1000,25")] public float AarMaxAltitudeDiffM = 250f;
    /// <summary>Maximum airspeed mismatch permitted for AAR boom/drogue hookup (m/s). Estimate (45 m/s).</summary>
    [Export(PropertyHint.Range, "10,120,5")] public float AarMaxSpeedDiffMps = 45f;

    private static AirWingRules _cached;
    private static AirWingRules _override;

    public static bool HasOverride => _override != null;

    /// <summary>Returns the active Air Wing rules (test override if set, else loaded from <see cref="Path"/>).</summary>
    public static AirWingRules Load()
    {
        if (_override != null) return _override;
        if (_cached != null) return _cached;
        _cached = ResourceLoader.Exists(Path)
            ? ResourceLoader.Load<AirWingRules>(Path)
            : new AirWingRules();
        return _cached;
    }

    /// <summary>Test/scenario helper: temporarily swaps the active <see cref="AirWingRules"/> instance (pass null to restore).</summary>
    public static void SetOverride(AirWingRules rules) => _override = rules;

    /// <summary>
    /// Active campaign/logistics timer scale: uses <see cref="CampaignRules.EffectiveTimeScale"/> unless
    /// <see cref="LogisticsRules"/> has an explicit test override while <see cref="CampaignRules"/> does not.
    /// </summary>
    public static float EffectiveLogisticsTimeScale
    {
        get
        {
            if (CampaignRules.HasOverride)
                return Mathf.Max(CampaignRules.Load().EffectiveTimeScale, 0.005f);
            if (LogisticsRules.HasOverride)
                return Mathf.Max(LogisticsRules.Load().LogisticsTimeScale, 0.005f);
            return Mathf.Max(CampaignRules.Load().EffectiveTimeScale, 0.005f);
        }
    }

    public string Readout()
    {
        var sb = new StringBuilder();
        float scale = EffectiveLogisticsTimeScale;
        sb.Append($"Air Wing gate: {(EnforceFuelAndDeckOps ? "ACTIVE" : "OFF (backward-compatible default)")} · ");
        sb.Append($"Logistics scale x{scale:0.##} ({CampaignRules.Load().Mode}).\n");
        sb.Append($"Land runway ops require Operational01 ≥ {LandAirfieldMinOperational * 100f:0}% · ");
        sb.Append($"Carriers require Sea State ≤ {MaxFlightOpsSeaState}, WOD within ±{CarrierMaxWindOffBowDeg:0}° bow (≤ {CarrierMaxWodKnots:0} kn).\n");
        sb.Append($"Turnaround draw: {TurnaroundFuelTonsPerSortie:0.#} t fuel & {TurnaroundOrdnancePerSortie} ordnance units/sortie; ");
        sb.Append($"recovery capture radius {RecoveryCaptureRadiusM:0} m.\n");
        sb.Append($"AAR: hookup ≤ {AarHookupRadiusM:0} m (±{AarMaxAltitudeDiffM:0} m alt, ±{AarMaxSpeedDiffMps:0} m/s), ");
        sb.Append($"transfer {AarTransferRateKgPerSec / scale:0.#} kg/s eff; AB x{DefaultAfterburnerMultiplier:0.#}, Joker x{DefaultJokerBingoFactor:0.##} Bingo.");

        if (AirbaseController.All.Count > 0)
        {
            sb.Append($"\nLive airbases ({AirbaseController.All.Count}):");
            foreach (var ab in AirbaseController.All)
            {
                if (!GodotObject.IsInstanceValid(ab)) continue;
                sb.Append($"\n  {ab.StatusSummary}");
            }
        }
        return sb.ToString();
    }
}
