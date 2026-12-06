using Godot;
using NavalWargame.Sensors.Emcon;
using NavalWargame.Ships;
using NavalWargame.Ships.Vision;
using NavalWargame.World;

namespace NavalWargame.Sensors.Esm;

/// <summary>Result of evaluating one ESM receiver against one active RF emitter.</summary>
public struct EsmIntercept
{
    /// <summary>Signal excess above receiver threshold (dB); 0 dB = 50% intercept chance per scan.</summary>
    public float SignalExcessDb;
    public float RangeM;
    public float TrueBearingDeg;
    public float BearingErrorDeg;
    public float WeatherDb;
    /// <summary>Empty when interceptable, otherwise the hard-cutoff reason.</summary>
    public string Blocked;
    public bool InCover => Blocked == "";
}

/// <summary>
/// One-way passive ESM propagation model (20·log R spreading, one-way weather attenuation,
/// radio horizon, terrain occlusion, and SNR-dependent bearing accuracy).
/// </summary>
public static class EsmModel
{
    public static readonly RandomNumberGenerator Rng = new();
    static EsmModel() => Rng.Randomize();

    public static float Db10(float x) => 10f * Mathf.Log(Mathf.Max(x, 1e-9f)) / Mathf.Log(10f);

    /// <summary>One-way weather attenuation (dB): half of radar's two-way -40·log(s) loss.</summary>
    public static float WeatherDb(EsmSettings esm)
    {
        float share = Mathf.Clamp(Conditions.Settings.Weather.RadarRangeShare, 1e-4f, 1f);
        return -20f * Mathf.Log(share) / Mathf.Log(10f) * Mathf.Max(esm.WeatherSensitivity, 0f);
    }

    /// <summary>Open-space one-way signal excess (dB) before horizon, land, or sector checks.</summary>
    public static float OpenDb(EsmRules rules, EsmSettings esm, float txPowerKw, float txGainDb, float rangeM)
    {
        float refRangeM = Mathf.Max(rules.ReferenceRangeKm, 0.001f) * 1000f;
        float pTerm = Db10(txPowerKw / Mathf.Max(rules.ReferenceTxPowerKw, 1e-6f));
        float gTxTerm = txGainDb - rules.ReferenceTxGainDb;
        float gEsmTerm = esm.AntennaGainDb - rules.ReferenceEsmGainDb;
        float rTerm = 20f * Mathf.Log(refRangeM / Mathf.Max(rangeM, 1f)) / Mathf.Log(10f);
        return pTerm + gTxTerm + gEsmTerm + rTerm - esm.LossesDb - WeatherDb(esm);
    }

    /// <summary>Range (m) for 50% intercept probability (0 dB), cut by radio horizon and MaxRangeKm.</summary>
    public static float InterceptRange(
        EsmRules rules, EsmSettings esm, float txPowerKw, float txGainDb,
        float receiverHeightM, float emitterHeightM, out string cut)
    {
        cut = "";
        float refRangeM = Mathf.Max(rules.ReferenceRangeKm, 0.001f) * 1000f;
        float atRef = OpenDb(rules, esm, txPowerKw, txGainDb, refRangeM);
        float range = refRangeM * Mathf.Pow(10f, atRef / 20f);
        float hz = VisionRules.Load().Horizon(receiverHeightM, emitterHeightM, SightBy.Radar);
        float max = esm.MaxRangeKm * 1000f;
        if (hz < range && hz <= max) { cut = " h"; range = hz; }
        if (max < range) { cut = " max"; range = max; }
        return range;
    }

    /// <summary>1-sigma bearing error (deg): BaseBearingErrorDeg / sqrt(SNR_linear), clamped to [Min, Max].</summary>
    public static float BearingErrorDeg(EsmSettings esm, float signalExcessDb)
    {
        float snrLin = Mathf.Pow(10f, Mathf.Clamp(signalExcessDb, -30f, 60f) / 10f);
        float err = esm.BaseBearingErrorDeg / Mathf.Sqrt(Mathf.Max(snrLin, 1e-4f));
        return Mathf.Clamp(err, esm.MinBearingErrorDeg, esm.MaxBearingErrorDeg);
    }

    /// <summary>Adds Gaussian 1-sigma angular noise to a true compass bearing (wrapped 0..360).</summary>
    public static float MeasureBearing(float trueBearingDeg, float errorDeg) =>
        Mathf.PosMod(trueBearingDeg + Rng.Randfn(0f, errorDeg), 360f);

    /// <summary>Full one-way ESM intercept calculation against an <see cref="ActiveEmitter"/> snapshot.</summary>
    public static EsmIntercept Compute(
        EsmRules rules, EsmSettings esm, Vector3 receiverPos, float receiverHeightM,
        Ship ownShip, in ActiveEmitter emitter)
    {
        var res = new EsmIntercept { Blocked = "" };
        if (emitter.Owner == null || !GodotObject.IsInstanceValid(emitter.Owner))
        {
            res.Blocked = "invalid emitter";
            return res;
        }
        if (!emitter.RadiatesToward(receiverPos))
        {
            res.Blocked = "outside emitter sector";
            return res;
        }

        float dx = emitter.Position.X - receiverPos.X;
        float dz = emitter.Position.Z - receiverPos.Z;
        float range = Mathf.Sqrt(dx * dx + dz * dz);
        res.RangeM = range;
        res.TrueBearingDeg = EmconRules.BearingDeg(receiverPos, emitter.Position);

        if (range > esm.MaxRangeKm * 1000f)
        {
            res.Blocked = "beyond max range";
            return res;
        }

        var vision = VisionRules.Load();
        if (range > vision.Horizon(receiverHeightM, emitter.AntennaHeightM, SightBy.Radar))
        {
            res.Blocked = "below radio horizon";
            return res;
        }

        if (vision.LandBlocks && Sight.LandBetween(
            vision, ownShip, receiverPos with { Y = 0f }, receiverHeightM,
            emitter.Position with { Y = 0f }, emitter.AntennaHeightM))
        {
            res.Blocked = "land in between";
            return res;
        }

        res.WeatherDb = WeatherDb(esm);
        res.SignalExcessDb = OpenDb(rules, esm, emitter.PowerKw, emitter.GainDb, range);
        res.BearingErrorDeg = BearingErrorDeg(esm, res.SignalExcessDb);
        return res;
    }
}
