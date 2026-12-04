using Godot;
using NavalWargame.Weapons.Damage.Rules;

namespace NavalWargame.Sensors.Link;

/// <summary>
/// Real-world Link 16 (MIL-STD-6016 / STANAG 5516) tactical data link &amp; Track Quality (TQ 0-15) rules.
/// File: `res://sensors/link/link16_rules.tres` (live-editable on the F1 Tuning screen).
///   - TQ is a 4-bit integer (0..15) representing 95% positional uncertainty radius (TQ 15 ≈ 15 m / 50 ft; lower TQ
///     scales exponentially up to several km for stale or single-sensor OTH tracks).
///   - More independent sensors on a contact increase TQ; visual/EO line-of-sight guarantees high TQ.
///   - Units with Link 16 up share tracks across the network (with Reporting Responsibility / R2 held by the highest-TQ
///     sensor); if a unit's Link 16 is damaged or disabled, it can only track and engage contacts held by its own sensors.
/// </summary>
[GlobalClass]
public partial class Link16Rules : Resource, IReadout
{
    public const string Path = "res://sensors/link/link16_rules.tres";

    /// <summary>Name shown on the Tuning screen.</summary>
    [Export] public string DisplayName = "Link 16 · Track Quality (TQ)";

    [ExportGroup("Link 16 network")]
    /// <summary>Master switch for Link 16 track sharing across friendly units.</summary>
    [Export] public bool Enabled = true;
    /// <summary>Whether ships start equipped with Link 16 by default.</summary>
    [Export] public bool DefaultShipsEquipped = true;
    /// <summary>Whether aircraft (P-8A) start equipped with Link 16 by default.</summary>
    [Export] public bool DefaultAircraftEquipped = true;
    /// <summary>Damage-model system name that knocks Link 16 offline when hit on a ship.</summary>
    [Export] public string DamageSystemName = "Link16";
    /// <summary>Maximum Link 16 network relay range (km) between two participating units. Published (~300 nm / 550 km
    /// extended LOS/relay). Estimate.</summary>
    [Export] public float RelayRangeKm = 550f;
    /// <summary>Enforce strict UHF radio line-of-sight horizon between two units (off = airborne/satellite relay bridges
    /// ships within RelayRangeKm).</summary>
    [Export] public bool RespectRadioHorizon;
    /// <summary>Seconds a unit's last sensor detection keeps it counted as an active contributor on that track (s).
    /// Placeholder.</summary>
    [Export(PropertyHint.Range, "2,60,1")] public float SensorContributorWindow = 12f;

    [ExportGroup("Track Quality (TQ 0-15)")]
    /// <summary>Highest positional uncertainty radius (m) at TQ 15. Published MIL-STD-6016 benchmark: &lt; 50 ft (~15 m).</summary>
    [Export] public float Tq15ErrorMeters = 15f;
    /// <summary>Positional uncertainty radius (m) at TQ 1 (exponentially interpolated between TQ 1 and TQ 15). Estimate.</summary>
    [Export] public float Tq1ErrorMeters = 4500f;
    /// <summary>Bonus TQ points added for each additional independent sensor tracking the same contact. Placeholder.</summary>
    [Export(PropertyHint.Range, "0,5,0.25")] public float MultiSensorBonusPerSensor = 1.5f;
    /// <summary>Minimum TQ (0-15) granted when a friendly unit has visual/EO line-of-sight on the contact. Estimate.</summary>
    [Export(PropertyHint.Range, "0,15,1")] public int VisualSightMinTq = 13;
    /// <summary>Extra uncertainty multiplier (x) applied to over-the-horizon (non-visual) low-TQ tracks so poor OTH TQ
    /// noticeably degrades initial missile aimpoints. Placeholder.</summary>
    [Export(PropertyHint.Range, "1,5,0.1")] public float OthErrorMultiplier = 1.8f;
    /// <summary>Minimum TQ (0-15) required to cue an RBL missile launch (0 = rely only on weapon MinTrackQuality).
    /// Placeholder.</summary>
    [Export(PropertyHint.Range, "0,15,1")] public int MinLaunchTq = 2;

    [ExportGroup("Tactical display")]
    /// <summary>Opacity (0-1) of tracks that the currently selected unit cannot see (neither own sensor nor Link 16).
    /// Placeholder.</summary>
    [Export(PropertyHint.Range, "0.05,0.8,0.02")] public float FadedTrackAlpha = 0.24f;

    private static Link16Rules _loaded;

    public static Link16Rules Load()
    {
        if (_loaded != null) return _loaded;
        _loaded = ResourceLoader.Exists(Path) ? ResourceLoader.Load(Path) as Link16Rules : null;
        return _loaded ??= new Link16Rules();
    }

    /// <summary>Nominal 95% positional uncertainty radius (m) for Link 16 TQ 0..15 (exponential scale from TQ 15 to TQ 1).</summary>
    public float UncertaintyForTq(int tq)
    {
        int clamped = Mathf.Clamp(tq, 0, 15);
        if (clamped == 0) return Tq1ErrorMeters * 1.6f;
        float frac = (15 - clamped) / 14f; // 0 at TQ 15, 1 at TQ 1
        float lo = Mathf.Max(Tq15ErrorMeters, 1f);
        float hi = Mathf.Max(Tq1ErrorMeters, lo + 10f);
        return lo * Mathf.Pow(hi / lo, frac);
    }

    /// <summary>Maps an estimated position error (m) onto the Link 16 TQ 0..15 scale.</summary>
    public int TqFromError(float errorMeters)
    {
        float lo = Mathf.Max(Tq15ErrorMeters, 1f);
        float hi = Mathf.Max(Tq1ErrorMeters, lo + 10f);
        if (errorMeters <= lo) return 15;
        if (errorMeters >= hi * 1.4f) return 0;
        float frac = Mathf.Log(Mathf.Max(errorMeters, lo) / lo) / Mathf.Log(hi / lo);
        return Mathf.Clamp(Mathf.RoundToInt(15f - frac * 14f), 1, 15);
    }

    public string Readout()
    {
        return $"Link 16: {(Enabled ? "ACTIVE" : "DISABLED")}, relay reach {RelayRangeKm:0} km" +
               $"{(RespectRadioHorizon ? " (strict UHF horizon)" : " (fleet relay)")}, damage system \"{DamageSystemName}\".\n" +
               $"TQ scale: TQ15 = ±{UncertaintyForTq(15):0} m · TQ12 = ±{UncertaintyForTq(12):0} m · " +
               $"TQ8 = ±{UncertaintyForTq(8):0} m · TQ4 = ±{UncertaintyForTq(4):0} m · TQ1 = ±{UncertaintyForTq(1):0} m.\n" +
               $"Visual LOS floor: TQ{VisualSightMinTq}; multi-sensor bonus: +{MultiSensorBonusPerSensor:0.##} TQ/sensor; " +
               $"faded non-tracked opacity: {FadedTrackAlpha * 100f:0}%.";
    }
}
