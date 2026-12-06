using System.Text;
using Godot;
using NavalWargame.Weapons.Damage.Rules;
using NavalWargame.World;

namespace NavalWargame.Sensors.Sonar;

/// <summary>
/// Ocean acoustic environment &amp; sonar equation constants (Tuning screen: res://sensors/sonar/sonar_rules.tres).
/// Models spherical-to-cylindrical spreading, Thorp absorption, thermocline layer attenuation,
/// Wenz sea-state &amp; shipping ambient noise, surface ducting, deep-water convergence zones (CZs),
/// towed-array turn stabilization, hydrostatic cavitation depth, stern baffles, and opt-in passive LOB output.
/// </summary>
[GlobalClass]
public partial class SonarRules : Resource, IReadout
{
    public const string DefaultPath = "res://sensors/sonar/sonar_rules.tres";

    /// <summary>Name shown on the Tuning screen.</summary>
    [Export] public string DisplayName = "Sonar · Ocean acoustics";

    [ExportGroup("Ocean Acoustics")]
    /// <summary>Depth of the seasonal thermocline layer (m). Sound crossing this boundary suffers LayerLossDb. Estimate.</summary>
    [Export(PropertyHint.Range, "20,300,5")] public float ThermoclineDepthMeters = 80f;
    /// <summary>One-way acoustic attenuation when sound crosses the thermocline layer (dB). Estimate.</summary>
    [Export(PropertyHint.Range, "0,30,0.5")] public float LayerLossDb = 14f;
    /// <summary>Transition range from spherical (20 log R) to cylindrical (10 log R) spreading (m). Estimate.</summary>
    [Export(PropertyHint.Range, "500,8000,100")] public float SpreadingTransitionMeters = 2000f;
    /// <summary>Thorp absorption at low passive broadband frequency (~1 kHz, dB/km). Estimate.</summary>
    [Export(PropertyHint.Range, "0.01,1.0,0.01")] public float PassiveAbsorptionDbPerKm = 0.06f;
    /// <summary>Thorp absorption at mid-frequency active sonar (~3.5 kHz, dB/km). Estimate.</summary>
    [Export(PropertyHint.Range, "0.05,3.0,0.05")] public float ActiveAbsorptionDbPerKm = 0.45f;
    /// <summary>Ambient deep-water sea noise at sea state 0 (dB re 1 uPa). Estimate.</summary>
    [Export(PropertyHint.Range, "45,95,1")] public float AmbientNoiseDb = 66f;

    [ExportGroup("Dynamic Ambient Noise")]
    /// <summary>Additional ambient sea noise per Beaufort/Douglas sea-state step (dB). Wenz curve approximation. Placeholder.</summary>
    [Export(PropertyHint.Range, "0,8,0.25")] public float SeaStateNoiseDbPerStep = 2.5f;
    /// <summary>Radius around a sonar receiver within which surface ships contribute to shipping ambient noise (km). Placeholder.</summary>
    [Export(PropertyHint.Range, "2,100,1")] public float ShippingNoiseRadiusKm = 25f;
    /// <summary>Maximum ambient noise floor penalty added by nearby surface shipping (dB). Placeholder.</summary>
    [Export(PropertyHint.Range, "0,25,0.5")] public float ShippingNoiseMaxPenaltyDb = 12f;

    [ExportGroup("Surface Duct & Convergence Zones")]
    /// <summary>Highest sea state in which a coherent surface sound duct forms (0-9). Above this waves break the duct. Placeholder.</summary>
    [Export(PropertyHint.Range, "0,9,1")] public int MaxDuctSeaState = 4;
    /// <summary>Acoustic propagation gain inside the surface duct beyond SpreadingTransitionMeters (dB). Placeholder.</summary>
    [Export(PropertyHint.Range, "0,20,0.5")] public float SurfaceDuctGainDb = 8f;
    /// <summary>Minimum ocean water depth required for deep-water Convergence Zones to form (m). Estimate.</summary>
    [Export(PropertyHint.Range, "500,6000,100")] public float CzMinWaterDepthMeters = 3500f;
    /// <summary>Annular spacing of Convergence Zone focus rings (km; typical deep ocean ~55 km / 30 nm). Estimate.</summary>
    [Export(PropertyHint.Range, "20,90,1")] public float CzRangeKm = 55f;
    /// <summary>Gaussian half-width of each Convergence Zone focus ring (km). Placeholder.</summary>
    [Export(PropertyHint.Range, "0.5,12,0.25")] public float CzHalfWidthKm = 3.5f;
    /// <summary>Peak acoustic focus gain at the center of each Convergence Zone ring (dB). Placeholder.</summary>
    [Export(PropertyHint.Range, "0,25,0.5")] public float CzGainDb = 14f;

    [ExportGroup("Towed Array Stabilization")]
    /// <summary>Turn rate above which a towed sonar array loses straight-line alignment (deg/s). Placeholder.</summary>
    [Export(PropertyHint.Range, "0.1,5,0.05")] public float TowedArrayTurnThresholdDegPerSec = 0.6f;
    /// <summary>Maximum ship speed for a stabilized towed array before flow/whip degrades it (kn). Placeholder.</summary>
    [Export(PropertyHint.Range, "6,30,1")] public float TowedArrayMaxSpeedKn = 18f;
    /// <summary>Seconds for towed-array stability to decay from 1 to 0 while turning or exceeding max speed (s). Placeholder.</summary>
    [Export(PropertyHint.Range, "2,60,1")] public float TowedArrayDecaySeconds = 15f;
    /// <summary>Seconds for a disturbed towed array to linearly re-stabilize from 0 to 1 on a steady course (s). Placeholder.</summary>
    [Export(PropertyHint.Range, "10,300,5")] public float TowedArraySettleSeconds = 90f;

    [ExportGroup("Noise & Cavitation")]
    /// <summary>Extra radiated noise when a vessel cavitates (dB). Estimate.</summary>
    [Export(PropertyHint.Range, "5,30,1")] public float CavitationPenaltyDb = 18f;
    /// <summary>Cavitation onset speed at surface (kn) for a modern pump-jet submarine. Estimate.</summary>
    [Export(PropertyHint.Range, "4,20,0.5")] public float SubSurfaceCavitationKnots = 9f;
    /// <summary>Additional cavitation speed margin per 100 m of hydrostatic depth (kn). Estimate.</summary>
    [Export(PropertyHint.Range, "2,20,0.5")] public float CavitationKnotsPer100m = 9.5f;
    /// <summary>Half-angle of the hull-mounted stern acoustic baffles dead zone (deg). Estimate.</summary>
    [Export(PropertyHint.Range, "10,45,1")] public float BafflesHalfAngleDeg = 28f;
    /// <summary>Attenuation inside stern baffles when no towed array is stabilized (dB). Estimate.</summary>
    [Export(PropertyHint.Range, "10,40,1")] public float BafflesLossDb = 24f;

    [ExportGroup("Passive Output")]
    /// <summary>Opt-in Dark Ocean mode: passive sonar detections report bearing-only LOBs into BearingTrackFiles instead of range into TrackFiles (off by default).</summary>
    [Export] public bool PassiveSonarBearingOnly = false;

    private static SonarRules _cached;
    private static SonarRules _override;
    public static bool HasOverride => _override != null;
    public static void SetOverride(SonarRules rules) => _override = rules;

    public static SonarRules Load()
    {
        if (_override != null) return _override;
        if (_cached != null) return _cached;
        _cached = ResourceLoader.Exists(DefaultPath) ? ResourceLoader.Load<SonarRules>(DefaultPath) : new SonarRules();
        return _cached;
    }

    public string Readout()
    {
        int ss = Conditions.SeaState;
        float ambNow = AmbientNoiseDb + ss * SeaStateNoiseDbPerStep;
        bool ductNow = ss <= MaxDuctSeaState;
        var sb = new StringBuilder();
        sb.Append($"Thermocline at {ThermoclineDepthMeters:0} m (cross-layer loss {LayerLossDb:0.#} dB); spreading transition {SpreadingTransitionMeters:0} m.\n");
        sb.Append($"Ambient noise: {AmbientNoiseDb:0.#} dB base + {SeaStateNoiseDbPerStep:0.##} dB/SS → {ambNow:0.#} dB now (SS {ss}), shipping radius {ShippingNoiseRadiusKm:0} km.\n");
        sb.Append($"Surface duct: {(ductNow ? $"ACTIVE (+{SurfaceDuctGainDb:0.#} dB above {ThermoclineDepthMeters:0} m)" : $"BROKEN (SS {ss} > {MaxDuctSeaState})")}.\n");
        sb.Append($"Convergence zones (depth ≥ {CzMinWaterDepthMeters:0} m): rings at {CzRangeKm:0.#} / {2f * CzRangeKm:0.#} / {3f * CzRangeKm:0.#} km (±{CzHalfWidthKm:0.#} km, +{CzGainDb:0.#} dB).\n");
        sb.Append($"Towed array: degrades above {TowedArrayTurnThresholdDegPerSec:0.##} deg/s or {TowedArrayMaxSpeedKn:0} kn; settles in {TowedArraySettleSeconds:0} s.\n");
        sb.Append($"Sub cavitation onset: {SonarModel.CavitationSpeedKnots(0f, true, this):0.#} kn surface · {SonarModel.CavitationSpeedKnots(100f, true, this):0.#} kn at 100 m · {SonarModel.CavitationSpeedKnots(200f, true, this):0.#} kn at 200 m.\n");
        sb.Append($"Passive output: {(PassiveSonarBearingOnly ? "BEARING-ONLY LOBs (BearingTrackFiles)" : "LEGACY RANGE TRACKS (TrackFiles)")}.");
        return sb.ToString();
    }
}
