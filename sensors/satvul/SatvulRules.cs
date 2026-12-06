using Godot;
using NavalWargame.Weapons.Damage.Rules;

namespace NavalWargame.Sensors.Satvul;

/// <summary>
/// Space-based ISR &amp; Satellite Vulnerability (SATVUL) constellation rules.
/// File: `res://sensors/satvul/satvul_rules.tres` (live-editable on the F1 Tuning screen).
/// `Enabled` defaults to `false` for backward compatibility with existing scenes and selftests.
/// </summary>
[GlobalClass]
public partial class SatvulRules : Resource, IReadout
{
    public const string Path = "res://sensors/satvul/satvul_rules.tres";

    /// <summary>Name shown on the Tuning screen (F1).</summary>
    [Export] public string DisplayName = "SATVUL · Orbital ISR Passes";

    [ExportGroup("Activation & Orbit Geometry")]
    /// <summary>Opt-in Phase 4 gate: when true, OrbitalScheduler runs live Blue/Red SAR, EO, and ELINT satellite passes (off by default).</summary>
    [Export] public bool Enabled = false;

    /// <summary>Default low-Earth orbit (LEO) revisit period before campaign time scaling (s). Published (~90 min = 5400 s).</summary>
    [Export(PropertyHint.Range, "300,14400,60")] public float DefaultOrbitPeriodSec = 5400f;

    /// <summary>Default satellite sensor swath width across the theater surface (km). Estimate (180 km).</summary>
    [Export(PropertyHint.Range, "20,500,10")] public float DefaultSwathWidthKm = 180f;

    /// <summary>Duration an overhead satellite pass remains active across the theater before campaign time scaling (s). Estimate (180 s).</summary>
    [Export(PropertyHint.Range, "15,600,15")] public float PassDurationSec = 180f;

    [ExportGroup("Sensor Physics (SAR / EO / ELINT)")]
    /// <summary>SAR detection probability degradation per sea state step above Sea State 4 due to rough-sea clutter (0-1). Estimate (0.08).</summary>
    [Export(PropertyHint.Range, "0,0.25,0.01")] public float SarSeaClutterDegradePerState = 0.08f;

    /// <summary>Minimum ambient daylight (0-1) required for EO optical imaging (night blocks EO). Estimate (0.25).</summary>
    [Export(PropertyHint.Range, "0.05,0.8,0.05")] public float EoMinLight01 = 0.25f;

    /// <summary>Minimum weather optical visibility required for EO cloud-free imaging (km). Estimate (6 km; blocks fog/rain/storm).</summary>
    [Export(PropertyHint.Range, "1,25,1")] public float EoMinVisibilityKm = 6f;

    [ExportGroup("Snapshot Track Quality")]
    /// <summary>Positional uncertainty reported into TrackFiles for SAR/EO overhead snapshot tracks (m). Estimate (650 m, low-TQ cue).</summary>
    [Export(PropertyHint.Range, "50,3000,50")] public float SnapshotPositionErrorM = 650f;

    /// <summary>Geolocation uncertainty reported into TrackFiles for space-based ELINT emitter fixes (m). Estimate (1400 m).</summary>
    [Export(PropertyHint.Range, "100,6000,100")] public float ElintPositionErrorM = 1400f;

    private static SatvulRules _loaded;
    private static SatvulRules _override;

    public static void SetOverride(SatvulRules rules) => _override = rules;

    public static SatvulRules Load()
    {
        if (_override != null) return _override;
        if (_loaded != null) return _loaded;
        _loaded = ResourceLoader.Exists(Path) ? ResourceLoader.Load<SatvulRules>(Path) : null;
        return _loaded ??= new SatvulRules();
    }

    public string Readout()
    {
        return
            $"SATVUL Orbital ISR: {(Enabled ? "ACTIVE" : "OFF (opt-in default)")} · LEO period {DefaultOrbitPeriodSec / 60f:0} min, swath {DefaultSwathWidthKm:0} km, pass {PassDurationSec:0} s.\n" +
            $"SAR: all-weather (−{SarSeaClutterDegradePerState * 100f:0}%/SS > 4) · EO: daylight ≥ {EoMinLight01:0.00} & vis ≥ {EoMinVisibilityKm:0} km · ELINT: active emitters only (defeated by EMCON Alpha).\n" +
            $"Snapshot cue error: SAR/EO ±{SnapshotPositionErrorM:0} m · ELINT ±{ElintPositionErrorM:0} m.";
    }
}
