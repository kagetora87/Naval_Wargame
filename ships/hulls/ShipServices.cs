using System;
using System.Collections.Generic;
using Godot;
using NavalWargame.Weapons.Damage.Rules;

namespace NavalWargame.Ships.Hulls;

/// <summary>
/// Pure C# shared ship services evaluator (Electrical Power, Chilled Water, Load-Shedding Policy,
/// List/Trim combat penalties, and Magazine Cook-Off risk) running inside <see cref="HullState"/>.
/// </summary>
public sealed class ShipServices
{
    /// <summary>Available electrical power capacity (0-1).</summary>
    public float PowerCapacity01 { get; private set; } = 1f;
    /// <summary>Available chilled-water cooling capacity (0-1).</summary>
    public float ChilledWaterCapacity01 { get; private set; } = 1f;

    /// <summary>Effective SPY / search radar power factor (0-1).</summary>
    public float RadarPowerFactor { get; private set; } = 1f;
    /// <summary>Effective VLS launch cadence factor (0-1).</summary>
    public float VlsCadenceFactor { get; private set; } = 1f;
    /// <summary>True when shipboard AECM jammer has enough power and chilled water to operate.</summary>
    public bool AecmAvailable { get; private set; } = true;
    /// <summary>Power-based propulsion cap (0-1) multiplied into <see cref="HullState.SpeedFactor"/>.</summary>
    public float PropulsionPowerFactor { get; private set; } = 1f;

    /// <summary>Current ship list / heel angle (deg, positive = starboard, negative = port).</summary>
    public float ListDeg { get; private set; }
    /// <summary>True when <c>|ListDeg| &gt; FightHurtRules.FlightDeckMaxListDeg</c> (blocks helo launch/recovery).</summary>
    public bool FlightDeckLockedByList { get; private set; }
    /// <summary>Naval gun spread multiplier (&gt;= 1.0) from severe list above <see cref="FightHurtRules.GunMaxListDeg"/>.</summary>
    public float GunSpreadListFactor { get; private set; } = 1f;
    /// <summary>Peak magazine heat (0-1) across all magazine/VLS sections on this ship.</summary>
    public float CookOffRisk01 { get; private set; }

    /// <summary>Optional test override for PowerCapacity01 (null = derive from hull engineering sections).</summary>
    public float? PowerCapacityOverride;
    /// <summary>Optional test override for ChilledWaterCapacity01 (null = derive from hull engineering sections).</summary>
    public float? ChilledWaterCapacityOverride;
    /// <summary>PESTO CASREP chilled-water capacity cap (1.0 when healthy or PESTO disabled).</summary>
    public float ChilledWaterCapFactor = 1f;

    public void ResetHealthy()
    {
        PowerCapacity01 = 1f;
        ChilledWaterCapacity01 = 1f;
        RadarPowerFactor = 1f;
        VlsCadenceFactor = 1f;
        AecmAvailable = true;
        PropulsionPowerFactor = 1f;
        ListDeg = 0f;
        FlightDeckLockedByList = false;
        GunSpreadListFactor = 1f;
        CookOffRisk01 = 0f;
    }

    /// <summary>Evaluates Power/CW supply, load-shedding allocations, list penalties, and magazine heat.</summary>
    public void Evaluate(HullState state, FightHurtRules rules, LoadShedPolicy policy)
    {
        if (state == null || rules == null || !rules.Enabled)
        {
            ResetHealthy();
            return;
        }

        // 1. Supply: Power & Chilled Water from engineering/generator sections
        ComputeSupply(state, out float pwr, out float cw);
        PowerCapacity01 = Mathf.Clamp(PowerCapacityOverride ?? pwr, 0f, 1f);
        ChilledWaterCapacity01 = Mathf.Clamp((ChilledWaterCapacityOverride ?? cw) * Mathf.Clamp(ChilledWaterCapFactor, 0.25f, 1f), 0f, 1f);

        // 2. Load-shedding allocation by standing policy
        float pNeedRadar = Mathf.Max(rules.SpyRadarPowerShare, 0.01f);
        float pNeedVls = Mathf.Max(rules.VlsPowerShare, 0.01f);
        float pNeedAecm = Mathf.Max(rules.AecmPowerShare, 0.01f);
        float pNeedProp = Mathf.Max(rules.PropulsionAuxPowerShare, 0.01f);

        float cwNeedRadar = Mathf.Max(rules.SpyRadarCwShare, 0.01f);
        float cwNeedAecm = Mathf.Max(rules.AecmCwShare, 0.01f);
        float cwNeedVls = Mathf.Max(rules.VlsCwShare, 0.01f);

        float radarAlloc, vlsAlloc, aecmAlloc, propAlloc;

        switch (policy)
        {
            case LoadShedPolicy.CombatFirst:
            {
                // Priority: SPY Radar -> VLS -> AECM -> Propulsion
                float pRem = PowerCapacity01;
                float cwRem = ChilledWaterCapacity01;

                float pR = Take(ref pRem, pNeedRadar);
                float cwR = Take(ref cwRem, cwNeedRadar);
                radarAlloc = Mathf.Min(pR / pNeedRadar, cwR / cwNeedRadar);

                float pV = Take(ref pRem, pNeedVls);
                float cwV = Take(ref cwRem, cwNeedVls);
                vlsAlloc = Mathf.Min(pV / pNeedVls, cwV / cwNeedVls);

                float pA = Take(ref pRem, pNeedAecm);
                float cwA = Take(ref cwRem, cwNeedAecm);
                aecmAlloc = Mathf.Min(pA / pNeedAecm, cwA / cwNeedAecm);

                float pP = Take(ref pRem, pNeedProp);
                propAlloc = pP / pNeedProp;
                break;
            }
            case LoadShedPolicy.MobilityFirst:
            {
                // Priority: Propulsion -> VLS -> SPY Radar (reduced-power cap when constrained) -> AECM
                float pRem = PowerCapacity01;
                float cwRem = ChilledWaterCapacity01;

                float pP = Take(ref pRem, pNeedProp);
                propAlloc = pP / pNeedProp;

                float pV = Take(ref pRem, pNeedVls);
                float cwV = Take(ref cwRem, cwNeedVls);
                vlsAlloc = Mathf.Min(pV / pNeedVls, cwV / cwNeedVls);

                float pR = Take(ref pRem, pNeedRadar);
                float cwR = Take(ref cwRem, cwNeedRadar);
                radarAlloc = Mathf.Min(pR / pNeedRadar, cwR / cwNeedRadar);
                if (PowerCapacity01 < 0.95f || ChilledWaterCapacity01 < 0.95f)
                    radarAlloc = Mathf.Min(radarAlloc, rules.MobilityFirstRadarCap);

                float pA = Take(ref pRem, pNeedAecm);
                float cwA = Take(ref cwRem, cwNeedAecm);
                aecmAlloc = Mathf.Min(pA / pNeedAecm, cwA / cwNeedAecm);
                if (PowerCapacity01 < 0.95f || ChilledWaterCapacity01 < 0.95f)
                    aecmAlloc = 0f; // shed AECM under MobilityFirst when constrained
                break;
            }
            default: // Balanced
            {
                float pScale = PowerCapacity01;
                float cwScale = ChilledWaterCapacity01;
                radarAlloc = Mathf.Min(pScale, cwScale);
                vlsAlloc = Mathf.Min(pScale, cwScale);
                aecmAlloc = Mathf.Min(pScale, cwScale);
                propAlloc = pScale;
                break;
            }
        }

        // 3. List & Trim combat penalties
        ComputeList(state, rules);

        float radarPenalty = Mathf.Abs(ListDeg) > rules.GunMaxListDeg
            ? rules.RadarListPenalty * Mathf.Clamp((Mathf.Abs(ListDeg) - rules.GunMaxListDeg) / Mathf.Max(rules.MaxDamageListDeg - rules.GunMaxListDeg, 2f), 0f, 1f)
            : 0f;

        RadarPowerFactor = Mathf.Clamp(radarAlloc * (1f - radarPenalty), 0f, 1f);
        VlsCadenceFactor = vlsAlloc <= 0.01f ? 0f : Mathf.Clamp(Mathf.Lerp(rules.MinVlsCadenceFactor, 1f, vlsAlloc), 0f, 1f);
        AecmAvailable = aecmAlloc >= rules.AecmMinServiceShare;
        PropulsionPowerFactor = Mathf.Clamp(propAlloc, 0f, 1f);

        // 4. Magazine Cook-Off risk
        float maxHeat = 0f;
        foreach (var s in state.Sections)
            if (s.MagazineHeat01 > maxHeat) maxHeat = s.MagazineHeat01;
        CookOffRisk01 = maxHeat;
    }

    private static float Take(ref float pool, float demand)
    {
        float granted = Mathf.Min(pool, demand);
        pool -= granted;
        return granted;
    }

    private static void ComputeSupply(HullState state, out float power01, out float cw01)
    {
        // Prefer explicitly tagged engineering/generator systems or machinery sections
        var engSections = new List<HullState.Section>();
        int totalEngSys = 0, upEngSys = 0;

        foreach (var s in state.Sections)
        {
            bool isEngSection = s.S.DisplayName.Contains("Machinery", StringComparison.OrdinalIgnoreCase)
                || s.S.DisplayName.Contains("Engine", StringComparison.OrdinalIgnoreCase)
                || s.S.DisplayName.Contains("Engineering", StringComparison.OrdinalIgnoreCase);

            foreach (string sysName in s.S.Systems)
            {
                bool isEngSys = sysName.Contains("eng_", StringComparison.OrdinalIgnoreCase)
                    || sysName.Contains("gen_", StringComparison.OrdinalIgnoreCase)
                    || sysName.Contains("engines", StringComparison.OrdinalIgnoreCase)
                    || sysName.Contains("machinery", StringComparison.OrdinalIgnoreCase);
                if (isEngSys)
                {
                    isEngSection = true;
                    totalEngSys++;
                    if (state.IsUp(sysName)) upEngSys++;
                }
            }
            if (isEngSection) engSections.Add(s);
        }

        if (engSections.Count == 0 && state.Sections.Count > 0)
            engSections.AddRange(state.Sections);

        float hpSum = 0f, maxHpSum = 0f;
        foreach (var s in engSections)
        {
            hpSum += Mathf.Max(s.Hp, 0f);
            maxHpSum += Mathf.Max(s.MaxHp, 1f);
        }
        float hpShare = maxHpSum > 0f ? hpSum / maxHpSum : 1f;
        float sysShare = totalEngSys > 0 ? upEngSys / (float)totalEngSys : hpShare;

        // Power tracks working generators/engines + engineering section integrity; CW tracks engineering section integrity
        power01 = Mathf.Clamp(0.5f * sysShare + 0.5f * hpShare, 0f, 1f);
        cw01 = Mathf.Clamp(0.35f * sysShare + 0.65f * hpShare, 0f, 1f);
    }

    private void ComputeList(HullState state, FightHurtRules rules)
    {
        float water = state.Water;
        float reserve = Mathf.Max(state.Hull.ReserveBuoyancy, 1f);
        if (water <= 0.01f)
        {
            ListDeg = 0f;
            FlightDeckLockedByList = false;
            GunSpreadListFactor = 1f;
            return;
        }

        // Compute asymmetric heel from section flood water & explicit/implicit list bias
        float weightedBias = 0f;
        foreach (var s in state.Sections)
        {
            if (s.Water <= 0f) continue;
            float bias = Mathf.Abs(s.ListBias) > 1e-3f ? s.ListBias : (s.Index % 2 == 0 ? 0.65f : -0.65f);
            weightedBias += s.Water * bias;
        }
        float netBias = Mathf.Clamp(weightedBias / water, -1f, 1f);
        // Ensure heavy flooding produces realistic heel even across symmetric hits
        float floodMag = Mathf.Clamp(water / reserve, 0f, 1f);
        float effectiveBias = Mathf.Abs(netBias) < 0.2f ? Mathf.Sign(netBias == 0f ? 1f : netBias) * 0.5f : netBias;
        ListDeg = effectiveBias * rules.MaxDamageListDeg * Mathf.Clamp(floodMag * 1.4f, 0f, 1f);

        float absList = Mathf.Abs(ListDeg);
        FlightDeckLockedByList = absList > rules.FlightDeckMaxListDeg;
        if (absList > rules.GunMaxListDeg)
        {
            float t = Mathf.Clamp((absList - rules.GunMaxListDeg) / Mathf.Max(rules.MaxDamageListDeg - rules.GunMaxListDeg, 2f), 0f, 1f);
            GunSpreadListFactor = Mathf.Lerp(1f, rules.GunListSpreadMultiplier, t);
        }
        else
        {
            GunSpreadListFactor = 1f;
        }
    }
}
