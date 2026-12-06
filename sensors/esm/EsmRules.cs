using System.Text;
using Godot;
using NavalWargame.Weapons.Damage.Rules;

namespace NavalWargame.Sensors.Esm;

/// <summary>
/// Passive Electronic Support Measures (ESM) propagation, classification, LOB cross-fixing,
/// and optional TrackFiles promotion rules.
/// File: `res://sensors/esm/esm_rules.tres` (live-editable on the F1 Tuning screen).
/// </summary>
[GlobalClass]
public partial class EsmRules : Resource, IReadout
{
    public const string Path = "res://sensors/esm/esm_rules.tres";

    /// <summary>Name shown on the Tuning screen.</summary>
    [Export] public string DisplayName = "ESM · Passive intercept & LOB";
    /// <summary>Turns passive ESM detection on or off (off: no ESM scans; existing bearing tracks coast and drop).</summary>
    [Export] public bool Enabled = true;

    [ExportGroup("One-way reference")]
    /// <summary>Transmitter power of the reference emitter (kW), matching RadarRules.ReferencePower. Placeholder.</summary>
    [Export] public float ReferenceTxPowerKw = 100f;
    /// <summary>Transmitter antenna gain of the reference emitter (dB), matching RadarRules.ReferenceGain. Placeholder.</summary>
    [Export] public float ReferenceTxGainDb = 30f;
    /// <summary>Reference ESM receiver antenna gain (dB). Placeholder.</summary>
    [Export] public float ReferenceEsmGainDb = 0f;
    /// <summary>Range (km) at which a reference ESM intercepts the reference radar at 0 dB (~1.8x the 40 km radar range). Placeholder.</summary>
    [Export] public float ReferenceRangeKm = 72f;
    /// <summary>Signal excess (dB) that gives a 90 % intercept chance per scan; the same below gives 10 %. Placeholder.</summary>
    [Export(PropertyHint.Range, "0.5,20,0.5")] public float FluctuationDb = 4f;

    [ExportGroup("Classification")]
    /// <summary>Minimum signal excess (dB) for immediate emitter classification against the EmitterLibrary. Placeholder.</summary>
    [Export(PropertyHint.Range, "-5,30,0.5")] public float ClassifyMinDb = 6f;
    /// <summary>Number of intercepts after which an emitter is classified even below ClassifyMinDb. Placeholder.</summary>
    [Export(PropertyHint.Range, "1,20,1")] public int ClassifyHits = 3;

    [ExportGroup("Bearing tracks & cross-fixing")]
    /// <summary>Seconds a Line-of-Bearing cut stays fresh for multi-platform cross-fixing (s). Placeholder.</summary>
    [Export(PropertyHint.Range, "2,120,1")] public float CrossFixWindowSec = 15f;
    /// <summary>Minimum intersection angle (deg) between two LOB rays to accept a 2D cross-fix; shallower angles stay BearingOnly. Placeholder.</summary>
    [Export(PropertyHint.Range, "2,45,1")] public float MinIntersectionAngleDeg = 12f;
    /// <summary>Seconds without a cut before a bearing track begins coasting (s). Placeholder.</summary>
    [Export(PropertyHint.Range, "1,120,1")] public float CoastAfter = 10f;
    /// <summary>Seconds without a cut before a bearing track is dropped (s). Placeholder.</summary>
    [Export(PropertyHint.Range, "5,600,1")] public float DropAfter = 45f;

    [ExportGroup("TrackFiles bridge")]
    /// <summary>Opt-in bridge: promote cross-fixed ESM bearing tracks into TrackFiles when SemiMajorM is within PromotionMaxErrorM (off by default).</summary>
    [Export] public bool EsmFeedsTrackFiles = false;
    /// <summary>Maximum 1-sigma semi-major axis (m) required to promote a cross-fixed bearing track into TrackFiles. Placeholder.</summary>
    [Export(PropertyHint.Range, "100,15000,100")] public float PromotionMaxErrorM = 3000f;

    private static EsmRules _loaded;
    private static EsmRules _override;
    public static bool HasOverride => _override != null;
    public static void SetOverride(EsmRules rules) => _override = rules;

    public static EsmRules Load()
    {
        if (_override != null) return _override;
        if (_loaded != null) return _loaded;
        _loaded = ResourceLoader.Exists(Path) ? ResourceLoader.Load(Path) as EsmRules : null;
        return _loaded ??= new EsmRules();
    }

    /// <summary>Logistic intercept probability (0-1) per scan at <paramref name="marginDb"/> above threshold (50% at 0 dB).</summary>
    public float Chance(float marginDb) =>
        1f / (1f + Mathf.Exp(-marginDb * Mathf.Log(9f) / Mathf.Max(FluctuationDb, 0.1f)));

    public string Readout()
    {
        var sb = new StringBuilder();
        sb.Append($"Passive ESM: {(Enabled ? "ACTIVE" : "OFF")}. Reference emitter ({ReferenceTxPowerKw:0.#} kW, {ReferenceTxGainDb:0.#} dB) intercepted at 0 dB at {ReferenceRangeKm:0.#} km (20·log R).\n");
        sb.Append("Intercept chance per scan:\n  ");
        foreach (float m in new[] { -8f, -4f, 0f, 4f, 8f })
            sb.Append($"{m:+0;-0;0} dB {Chance(m) * 100f:0}%   ");
        sb.Append($"\n\nClassification: ≥ {ClassifyMinDb:+0.#;-0.#} dB or {ClassifyHits} intercepts. ");
        sb.Append($"Cross-fix window {CrossFixWindowSec:0} s, min cut angle {MinIntersectionAngleDeg:0}°, coast {CoastAfter:0} s, drop {DropAfter:0} s.\n");
        sb.Append(EsmFeedsTrackFiles
            ? $"TrackFiles bridge: ON (promotes cross-fixes with semi-major ≤ {PromotionMaxErrorM:0} m).\n"
            : "TrackFiles bridge: OFF (bearing tracks kept separate in BearingTrackFiles).\n");
        sb.Append('\n').Append(BearingTrackFiles.Readout());
        return sb.ToString().TrimEnd();
    }
}
