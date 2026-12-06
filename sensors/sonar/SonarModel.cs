using System;
using Godot;
using NavalWargame.Ships;
using NavalWargame.World;

namespace NavalWargame.Sensors.Sonar;

/// <summary>Result of evaluating one sonar listener against one acoustic target.</summary>
public struct SonarResult
{
    public bool Detected;
    public bool ActiveHit;
    public bool CounterDetected;
    public bool CrossedLayer;
    public bool InBaffles;
    public bool InSurfaceDuct;
    public bool InConvergenceZone;
    public float SignalExcessDb;
    public float RangeMeters;
    public float BearingErrorDeg;
}

/// <summary>
/// Pure physics passive &amp; active sonar equations:
///   Passive: SE = SL_target - TL - baffles - (NL_eff - DI_passive) - DT_passive
///   Active:  SE = SL_active - 2*TL + TS_target - baffles - (NL_eff - DI_active) - DT_active
/// Includes Wenz sea-state &amp; shipping ambient noise, surface ducting, deep-water Convergence Zones (CZs),
/// and towed-array turn stabilization.
/// </summary>
public static class SonarModel
{
    /// <summary>Estimates local water depth (m); treats open ocean away from islands as deep water (4000 m).</summary>
    public static float WaterDepthAt(Vector3 worldPos)
    {
        var tw = TerrainWorld.Current;
        if (tw == null) return 4000f;
        float h = tw.HeightAt(new Vector2(worldPos.X, worldPos.Z));
        if (h > -40f) return Mathf.Max(-h, 15f);
        return 4000f;
    }

    /// <summary>
    /// Computes incoherent power-domain shipping ambient noise penalty (dB) from nearby surface vessels
    /// in <see cref="Ship.All"/> within <see cref="SonarRules.ShippingNoiseRadiusKm"/>.
    /// </summary>
    public static float ShippingNoisePenaltyDb(Vector3 listenerPos, Ship ownShip, float baseAmbientDb, SonarRules rules)
    {
        float maxRangeM = Mathf.Max(rules.ShippingNoiseRadiusKm, 1f) * 1000f;
        double sumPower = 0.0;
        var ships = Ship.All;
        for (int i = 0; i < ships.Count; i++)
        {
            var sh = ships[i];
            if (sh == null || !GodotObject.IsInstanceValid(sh) || sh == ownShip || sh.Sunk) continue;
            if (sh is Submarine sub && sub.CurrentDepthMeters > 10f) continue;

            float dx = sh.GlobalPosition.X - listenerPos.X;
            float dz = sh.GlobalPosition.Z - listenerPos.Z;
            float r = Mathf.Sqrt(dx * dx + dz * dz);
            if (r > maxRangeM) continue;

            var echo = sh.GetNodeOrNull<SonarEcho>("SonarEcho");
            float sl = echo != null ? echo.RadiatedNoiseDb(rules) : 126f;
            float tl = 20f * Mathf.Log(Mathf.Max(r, 100f)) / Mathf.Log(10f);
            float rl = sl - tl;
            sumPower += Math.Pow(10.0, rl / 10.0);
        }

        if (sumPower <= 0.0) return 0f;
        double basePower = Math.Pow(10.0, baseAmbientDb / 10.0);
        float penalty = (float)(10.0 * Math.Log10(1.0 + sumPower / Math.Max(basePower, 1e-12)));
        return Mathf.Clamp(penalty, 0f, rules.ShippingNoiseMaxPenaltyDb);
    }

    /// <summary>Effective ambient ocean noise (dB) combining base noise, sea state (Wenz), and local shipping.</summary>
    public static float EffectiveAmbientNoiseDb(int seaState, float shippingNoiseDb, SonarRules rules) =>
        rules.AmbientNoiseDb + Mathf.Clamp(seaState, 0, 9) * rules.SeaStateNoiseDbPerStep + Mathf.Max(shippingNoiseDb, 0f);

    /// <summary>Surface duct gain (dB) when both vessels are above thermocline in calm-to-moderate seas.</summary>
    public static float SurfaceDuctGainDb(float rangeM, float depthA, float depthB, int seaState, SonarRules rules)
    {
        if (seaState > rules.MaxDuctSeaState) return 0f;
        if (depthA >= rules.ThermoclineDepthMeters || depthB >= rules.ThermoclineDepthMeters) return 0f;
        float rTrans = Mathf.Max(rules.SpreadingTransitionMeters, 200f);
        if (rangeM <= rTrans) return 0f;
        float ramp = Mathf.Clamp((rangeM - rTrans) / Mathf.Max(rTrans, 500f), 0f, 1f);
        return rules.SurfaceDuctGainDb * ramp;
    }

    /// <summary>Deep-water Convergence Zone annular focus gain (dB) for k = 1, 2, 3 rings.</summary>
    public static float ConvergenceZoneGainDb(float rangeM, float waterDepthM, SonarRules rules)
    {
        if (waterDepthM < rules.CzMinWaterDepthMeters || rules.CzGainDb <= 0f) return 0f;
        float czM = Mathf.Max(rules.CzRangeKm, 10f) * 1000f;
        float sigma = Mathf.Max(rules.CzHalfWidthKm, 0.2f) * 1000f;
        float best = 0f;
        for (int k = 1; k <= 3; k++)
        {
            float dr = (rangeM - k * czM) / sigma;
            float g = rules.CzGainDb * Mathf.Exp(-0.5f * dr * dr);
            if (g > best) best = g;
        }
        return best;
    }

    /// <summary>Advances towed-array alignment stability (0..1) over <paramref name="dt"/> seconds.</summary>
    public static float StepTowedArrayStability(float current01, float absYawRateDegPerSec, float speedKn, float dt, SonarRules rules)
    {
        if (dt <= 0f) return Mathf.Clamp(current01, 0f, 1f);
        bool disturbed = absYawRateDegPerSec > rules.TowedArrayTurnThresholdDegPerSec || speedKn > rules.TowedArrayMaxSpeedKn;
        if (disturbed)
            return Mathf.Clamp(current01 - dt / Mathf.Max(rules.TowedArrayDecaySeconds, 0.5f), 0f, 1f);
        return Mathf.Clamp(current01 + dt / Mathf.Max(rules.TowedArraySettleSeconds, 1f), 0f, 1f);
    }

    /// <summary>One-way acoustic transmission loss (dB) with spreading, Thorp absorption, thermocline, surface duct, and CZs.</summary>
    public static float TransmissionLossDb(
        float rangeM, float depthA, float depthB, float absorptionDbPerKm, SonarRules rules,
        out bool crossedLayer, int seaState = -1, float waterDepthM = 4000f)
    {
        return TransmissionLossDb(rangeM, depthA, depthB, absorptionDbPerKm, rules, out crossedLayer, out _, out _, seaState, waterDepthM);
    }

    public static float TransmissionLossDb(
        float rangeM, float depthA, float depthB, float absorptionDbPerKm, SonarRules rules,
        out bool crossedLayer, out float ductGainDb, out float czGainDb, int seaState = -1, float waterDepthM = 4000f)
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

        int ss = seaState >= 0 ? seaState : Conditions.SeaState;
        ductGainDb = SurfaceDuctGainDb(r, depthA, depthB, ss, rules);
        czGainDb = ConvergenceZoneGainDb(r, waterDepthM, rules);

        return Mathf.Max(spread + absorb + layer - ductGainDb - czGainDb, 20f);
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
        SonarRules rules,
        float towedArrayStability01 = 1f,
        int seaStateOverride = -1,
        float shippingNoiseDb = 0f,
        float waterDepthM = 4000f)
    {
        Vector3 delta = (targetPos - listenerPos) with { Y = 0f };
        float range = delta.Length();
        if (range < 10f) return new SonarResult { Detected = true, RangeMeters = range, SignalExcessDb = 40f, BearingErrorDeg = 0.5f };

        Vector3 dirToTarget = delta / range;
        float fwdDot = listenerFwd.Normalized().Dot(dirToTarget);
        float relAngleDeg = Mathf.RadToDeg(Mathf.Acos(Mathf.Clamp(fwdDot, -1f, 1f)));
        bool inBaffles = relAngleDeg > (180f - rules.BafflesHalfAngleDeg);

        int ss = seaStateOverride >= 0 ? seaStateOverride : Conditions.SeaState;
        // Effective noise level at listener (dynamic sea-state + shipping + flow self-noise)
        float flowNoise = Mathf.Max(listenerSpeedKn - 5f, 0f) * sonar.SelfNoisePerKnotDb;
        float nlEff = EffectiveAmbientNoiseDb(ss, shippingNoiseDb, rules) + flowNoise;

        // ---- 1. Passive Sonar Equation ----
        float tlPass = TransmissionLossDb(
            range, listenerDepth, targetDepth, rules.PassiveAbsorptionDbPerKm, rules,
            out bool crossedLayer, out float ductGainDb, out float czGainDb, ss, waterDepthM);
        float effStab = sonar.HasTowedArray ? Mathf.Clamp(towedArrayStability01, 0f, 1f) : 0f;
        float diPass = sonar.PassiveDiDb + sonar.TowedArrayBonusDb * effStab;
        float bafflesLoss = inBaffles ? rules.BafflesLossDb * (1f - effStab) : 0f;
        // If target is actively pinging, passive intercept gets a huge boost!
        float effectiveSl = targetActivePinging ? Mathf.Max(targetSourceLevelDb, 178f) : targetSourceLevelDb;
        float sePassive = effectiveSl - tlPass - bafflesLoss - (nlEff - diPass) - sonar.PassiveDtDb;
        float maxPassM = Mathf.Max(sonar.MaxPassiveRangeKm * 1000f, czGainDb >= 3f ? rules.CzRangeKm * 3.2f * 1000f : 0f);
        bool passDet = range <= maxPassM && sePassive >= 0f;

        // ---- 2. Active Sonar Equation (only if active ping enabled) ----
        float seActive = -999f;
        bool actDet = false;
        if (listenerActiveOn && sonar.HasActive && range <= sonar.MaxActiveRangeKm * 1000f)
        {
            float tlAct = TransmissionLossDb(range, listenerDepth, targetDepth, rules.ActiveAbsorptionDbPerKm, rules, out _, ss, waterDepthM);
            // Aspect-dependent Target Strength: beam aspect reflects +8 dB stronger than bow/stern
            float aspectSin = Mathf.Sqrt(Mathf.Max(1f - Mathf.Pow(targetFwd.Normalized().Dot(dirToTarget), 2f), 0f));
            float ts = targetStrengthBaseDb + aspectSin * 8f;
            float actBaffles = inBaffles ? rules.BafflesLossDb : 0f;
            seActive = sonar.ActiveSourceLevelDb - 2f * tlAct + ts - actBaffles - (nlEff - sonar.ActiveDiDb) - sonar.ActiveDtDb;
            actDet = seActive >= 0f;
        }

        float bestSe = actDet && seActive > sePassive ? seActive : sePassive;
        bool detected = passDet || actDet;
        // Passive bearing accuracy improves with Signal Excess; a stabilized towed array gives sharper azimuth resolution (0.4° floor vs 1.2° hull array)
        float passiveBaseDeg = Mathf.Lerp(9.0f, 6.0f, effStab);
        float passiveFloorDeg = Mathf.Lerp(1.2f, 0.4f, effStab);
        float errDeg = actDet ? Mathf.Clamp(2.5f - seActive * 0.08f, 0.5f, 3.0f)
            : Mathf.Clamp(passiveBaseDeg - sePassive * 0.28f, passiveFloorDeg, 12.0f);

        return new SonarResult
        {
            Detected = detected,
            ActiveHit = actDet,
            CounterDetected = targetActivePinging && passDet,
            CrossedLayer = crossedLayer,
            InBaffles = inBaffles && effStab < 0.5f,
            InSurfaceDuct = ductGainDb > 0.5f,
            InConvergenceZone = czGainDb >= 3f,
            SignalExcessDb = bestSe,
            RangeMeters = range,
            BearingErrorDeg = errDeg,
        };
    }
}
