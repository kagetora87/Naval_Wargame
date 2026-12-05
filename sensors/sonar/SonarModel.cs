using Godot;

namespace NavalWargame.Sensors.Sonar;

/// <summary>Result of evaluating one sonar listener against one acoustic target.</summary>
public struct SonarResult
{
    public bool Detected;
    public bool ActiveHit;
    public bool CounterDetected;
    public bool CrossedLayer;
    public bool InBaffles;
    public float SignalExcessDb;
    public float RangeMeters;
    public float BearingErrorDeg;
}

/// <summary>
/// Pure physics passive &amp; active sonar equations:
///   Passive: SE = SL_target - TL - (NL_eff - DI_passive) - DT_passive
///   Active:  SE = SL_active - 2*TL + TS_target - (NL_eff - DI_active) - DT_active
/// </summary>
public static class SonarModel
{
    /// <summary>One-way acoustic transmission loss (dB) with spherical->cylindrical spreading, Thorp absorption, and thermocline layer.</summary>
    public static float TransmissionLossDb(float rangeM, float depthA, float depthB, float absorptionDbPerKm, SonarRules rules, out bool crossedLayer)
    {
        float r = Mathf.Max(rangeM, 25f);
        float rTrans = Mathf.Max(rules.SpreadingTransitionMeters, 200f);
        // Spherical spreading up to rTrans, cylindrical beyond
        float spread = r <= rTrans
            ? 20f * Mathf.Log(r) / Mathf.Log(10f)
            : 20f * Mathf.Log(rTrans) / Mathf.Log(10f) + 10f * Mathf.Log(r / rTrans) / Mathf.Log(10f);

        float absorb = (r / 1000f) * absorptionDbPerKm;
        bool aboveA = depthA < rules.ThermoclineDepthMeters;
        bool aboveB = depthB < rules.ThermoclineDepthMeters;
        crossedLayer = aboveA != aboveB;
        float layer = crossedLayer ? rules.LayerLossDb : 0f;
        return spread + absorb + layer;
    }

    /// <summary>Cavitation onset speed (knots) as a function of hydrostatic depth.</summary>
    public static float CavitationSpeedKnots(float depthMeters, bool isSubmarine, SonarRules rules)
    {
        if (!isSubmarine) return 14f; // surface ship propeller cavitation onset
        return rules.SubSurfaceCavitationKnots + (Mathf.Max(depthMeters, 0f) / 100f) * rules.CavitationKnotsPer100m;
    }

    public static SonarResult Evaluate(
        Vector3 listenerPos, float listenerDepth, Vector3 listenerFwd, float listenerSpeedKn,
        bool listenerActiveOn, SonarSettings sonar,
        Vector3 targetPos, float targetDepth, Vector3 targetFwd,
        float targetSourceLevelDb, float targetStrengthBaseDb, bool targetActivePinging,
        SonarRules rules)
    {
        Vector3 delta = (targetPos - listenerPos) with { Y = 0f };
        float range = delta.Length();
        if (range < 10f) return new SonarResult { Detected = true, RangeMeters = range, SignalExcessDb = 40f, BearingErrorDeg = 0.5f };

        Vector3 dirToTarget = delta / range;
        float fwdDot = listenerFwd.Normalized().Dot(dirToTarget);
        float relAngleDeg = Mathf.RadToDeg(Mathf.Acos(Mathf.Clamp(fwdDot, -1f, 1f)));
        bool inBaffles = relAngleDeg > (180f - rules.BafflesHalfAngleDeg);

        // Effective noise level at listener (ambient sea + flow self-noise)
        float flowNoise = Mathf.Max(listenerSpeedKn - 5f, 0f) * sonar.SelfNoisePerKnotDb;
        float nlEff = rules.AmbientNoiseDb + flowNoise;

        // ---- 1. Passive Sonar Equation ----
        float tlPass = TransmissionLossDb(range, listenerDepth, targetDepth, rules.PassiveAbsorptionDbPerKm, rules, out bool crossedLayer);
        float diPass = sonar.PassiveDiDb + (sonar.HasTowedArray && listenerSpeedKn <= 18f ? sonar.TowedArrayBonusDb : 0f);
        float bafflesLoss = (inBaffles && !sonar.HasTowedArray) ? rules.BafflesLossDb : 0f;
        // If target is actively pinging, passive intercept gets a huge boost!
        float effectiveSl = targetActivePinging ? Mathf.Max(targetSourceLevelDb, 178f) : targetSourceLevelDb;
        float sePassive = effectiveSl - tlPass - bafflesLoss - (nlEff - diPass) - sonar.PassiveDtDb;
        bool passDet = range <= sonar.MaxPassiveRangeKm * 1000f && sePassive >= 0f;

        // ---- 2. Active Sonar Equation (only if active ping enabled) ----
        float seActive = -999f;
        bool actDet = false;
        if (listenerActiveOn && sonar.HasActive && range <= sonar.MaxActiveRangeKm * 1000f)
        {
            float tlAct = TransmissionLossDb(range, listenerDepth, targetDepth, rules.ActiveAbsorptionDbPerKm, rules, out _);
            // Aspect-dependent Target Strength: beam aspect reflects +8 dB stronger than bow/stern
            float aspectSin = Mathf.Sqrt(Mathf.Max(1f - Mathf.Pow(targetFwd.Normalized().Dot(dirToTarget), 2f), 0f));
            float ts = targetStrengthBaseDb + aspectSin * 8f;
            float actBaffles = inBaffles ? rules.BafflesLossDb : 0f;
            seActive = sonar.ActiveSourceLevelDb - 2f * tlAct + ts - actBaffles - (nlEff - sonar.ActiveDiDb) - sonar.ActiveDtDb;
            actDet = seActive >= 0f;
        }

        float bestSe = actDet && seActive > sePassive ? seActive : sePassive;
        bool detected = passDet || actDet;
        // Passive bearing accuracy improves with Signal Excess; active gives crisp range+bearing
        float errDeg = actDet ? Mathf.Clamp(2.5f - seActive * 0.08f, 0.5f, 3.0f)
            : Mathf.Clamp(9.0f - sePassive * 0.28f, 1.2f, 12.0f);

        return new SonarResult
        {
            Detected = detected,
            ActiveHit = actDet,
            CounterDetected = targetActivePinging && passDet,
            CrossedLayer = crossedLayer,
            InBaffles = inBaffles && !sonar.HasTowedArray,
            SignalExcessDb = bestSe,
            RangeMeters = range,
            BearingErrorDeg = errDeg,
        };
    }
}
