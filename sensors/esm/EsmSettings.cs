using System.Collections.Generic;
using System.Text;
using Godot;
using NavalWargame.Weapons.Damage.Rules;

namespace NavalWargame.Sensors.Esm;

/// <summary>
/// One passive ESM receiver suite (e.g. AN/SLQ-32(V)6, AN/ALR-67): receiver gain, internal losses,
/// scan period, max intercept range, weather sensitivity, bearing accuracy, and damageable system name.
/// Files: `res://sensors/esm/sets/*.tres`.
/// </summary>
[GlobalClass]
public partial class EsmSettings : Resource, IReadout
{
    public const string Root = "res://sensors/esm/sets";
    public const string Slq32Path = "res://sensors/esm/sets/slq32_v6.tres";
    public const string Alr67Path = "res://sensors/esm/sets/alr67_helo.tres";

    /// <summary>Name shown on the Tuning screen.</summary>
    [Export] public string DisplayName = "ESM suite";
    /// <summary>Short name used in readouts and TrackFiles promotion tags.</summary>
    [Export] public string ShortName = "ESM";

    [ExportGroup("Receiver")]
    /// <summary>ESM receiver antenna gain (dB), compared against EsmRules.ReferenceEsmGainDb. Placeholder.</summary>
    [Export] public float AntennaGainDb = 2f;
    /// <summary>Internal receiver and processing losses (dB) subtracted from every intercept. Placeholder.</summary>
    [Export] public float LossesDb = 2f;
    /// <summary>Seconds between passive ESM sweep cycles (s). Placeholder.</summary>
    [Export(PropertyHint.Range, "0.2,30,0.1")] public float ScanPeriod = 2f;
    /// <summary>Maximum intercept range cap (km) regardless of signal excess. Placeholder.</summary>
    [Export] public float MaxRangeKm = 220f;
    /// <summary>Mast antenna height above water (m) for surface ships; 0 = use platform altitude. Placeholder.</summary>
    [Export] public float AntennaHeightM = 25f;
    /// <summary>How much weather attenuates one-way RF intercepts (x). Placeholder.</summary>
    [Export(PropertyHint.Range, "0,3,0.05")] public float WeatherSensitivity = 1f;
    /// <summary>Ship system that must be working for ESM to operate (damage rules); empty = always works.</summary>
    [Export] public string SystemName = "";

    [ExportGroup("Bearing accuracy")]
    /// <summary>1-sigma bearing error (deg) at 0 dB signal excess; tightens as 1 / sqrt(SNR). Placeholder.</summary>
    [Export(PropertyHint.Range, "0.2,15,0.1")] public float BaseBearingErrorDeg = 2.5f;
    /// <summary>Best achievable 1-sigma bearing error (deg) at very high SNR. Placeholder.</summary>
    [Export(PropertyHint.Range, "0.1,5,0.1")] public float MinBearingErrorDeg = 0.5f;
    /// <summary>Worst-case 1-sigma bearing error cap (deg) on threshold/marginal intercepts. Placeholder.</summary>
    [Export(PropertyHint.Range, "1,25,0.5")] public float MaxBearingErrorDeg = 8f;

    private static readonly Dictionary<string, EsmSettings> _cache = new();

    public static EsmSettings Load(string path)
    {
        if (string.IsNullOrEmpty(path)) return null;
        if (_cache.TryGetValue(path, out var v)) return v;
        v = ResourceLoader.Exists(path) ? ResourceLoader.Load(path) as EsmSettings : null;
        _cache[path] = v;
        return v;
    }

    public static IEnumerable<EsmSettings> All()
    {
        using var dir = DirAccess.Open(Root);
        if (dir == null) yield break;
        foreach (string f in dir.GetFiles())
            if (f.EndsWith(".tres") && Load(Root.PathJoin(f)) is { } v)
                yield return v;
    }

    public string Readout()
    {
        var rules = EsmRules.Load();
        float rOpen = EsmModel.InterceptRange(rules, this, rules.ReferenceTxPowerKw, rules.ReferenceTxGainDb, AntennaHeightM > 0f ? AntennaHeightM : 25f, 25f, out string cut);
        float err0 = EsmModel.BearingErrorDeg(this, 0f);
        float err10 = EsmModel.BearingErrorDeg(this, 10f);
        float err20 = EsmModel.BearingErrorDeg(this, 20f);
        var sb = new StringBuilder();
        sb.Append($"{ShortName}: gain {AntennaGainDb:+0.#;-0.#} dB, losses {LossesDb:0.#} dB, scan every {ScanPeriod:0.#} s, max {MaxRangeKm:0} km.\n");
        sb.Append($"50% intercept range vs reference radar ({rules.ReferenceTxPowerKw:0} kW, {rules.ReferenceTxGainDb:0} dB): {rOpen / 1000f:0.#} km{cut}.\n");
        sb.Append($"Bearing error (1σ): ±{err0:0.0}° at 0 dB · ±{err10:0.0}° at +10 dB · ±{err20:0.0}° at +20 dB.");
        return sb.ToString();
    }
}
