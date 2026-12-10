using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using NavalWargame.Ships.Hulls;
using NavalWargame.Ships.Logistics;
using NavalWargame.Weapons;
using NavalWargame.Weapons.Sm6;
using NavalWargame.World.Theater;

namespace NavalWargame.Ships.Readiness;

/// <summary>
/// Pure-C# per-ship PESTO readiness &amp; CASREP model.
/// Tracks Personnel (P), Equipment (E), Supply (S), Training (T), and Ordnance (O),
/// distinguishes Training Proficiency vs Current Capability vs Effective Mission Readiness,
/// computes exact Mission Impact for every open CASREP, and publishes live combat/DC modifiers.
/// </summary>
public sealed class PestoState
{
    public string ShipName = "";
    public string HullNumber = "";
    public string ClassLabel = "SURFACE COMBATANT";
    public string TaskGroup = "TASK FORCE 70";
    public int Side;
    public PestoShipArchetype Archetype = PestoShipArchetype.MajorSurfaceCombatant;

    // ---- P: Personnel
    public float PersonnelFit01 = 0.94f;
    public float PersonnelFill01 = 0.96f;
    public int BilletAuthorized = 300;
    public int BilletOnboard = 288;
    public int CasualtiesSustained;
    public float RepairLockerStaffing01 = 0.95f;

    // ---- E: Equipment (Baseline material condition + CASREPs)
    public float BaselineMaterial01 = 0.94f;
    public readonly List<CasrepRecord> Casreps = new();

    // ---- S: Supply (COSAL / Spares & DC consumables)
    public float CosalAvailability01 = 0.92f;
    public float EngineeringSpares01 = 0.92f;
    public float ElectronicsSpares01 = 0.90f;
    public float DcConsumables01 = 0.95f;

    // ---- T: Training (8 Mission Areas)
    public readonly Dictionary<MissionArea, MissionAreaReadiness> Areas = new();

    // ---- O: Ordnance (live rollup from weapon magazines)
    public bool HasOrdnance = true;
    public float OrdnanceFill01 = 1f;
    public int VlsRemaining;
    public int VlsCapacity;
    public int TorpedoesRemaining;
    public int TorpedoesCapacity;
    public int DecoysRemaining;
    public int DecoysCapacity;
    public string OrdnanceSummary = "WITHIN ALLOWANCE";

    // ---- Computed Pillar Scores & C-Ratings
    public readonly Dictionary<PestoPillar, float> PillarScores = new();
    public readonly Dictionary<PestoPillar, ReadinessRating> PillarRatings = new();
    public readonly Dictionary<PestoPillar, string> PillarSubtitles = new();

    public ReadinessRating OverallRating { get; private set; } = ReadinessRating.C1;
    public ReadinessRating PreviousOverallRating { get; private set; } = ReadinessRating.C1;
    public ReadinessRating InitialOverallRating { get; private set; } = ReadinessRating.C1;
    public string PrimaryLimitation { get; private set; } = "None reported";
    public string ReportTimeLabel { get; set; } = "08 DEC / 1400Z";
    public float DeploymentDay { get; set; } = 1f;
    public readonly List<ReadinessHistoryPoint> History = new();
    private float _underwayFailureCooldown;
    private int _casrepSeq = 100;
    private readonly RandomNumberGenerator _wearRng = new();

    // ---- Live Gameplay Modifiers (neutral = 1.0f / false when PestoRules.Enabled == false)
    public float DcEfficiencyFactor { get; private set; } = 1f;
    /// <summary>Always-on PESTO Damage Control efficiency (MOB-D + repair locker staffing + DC consumables), active even if PestoRules.Enabled is false.</summary>
    public float EffectiveDcEfficiencyFactor { get; private set; } = 1f;
    public float AwCadenceFactor { get; private set; } = 1f;
    public float SuwGunSpreadFactor { get; private set; } = 1f;
    public float UswSonarFactor { get; private set; } = 1f;
    public float EwEfficiencyFactor { get; private set; } = 1f;
    public float MobNHandlingFactor { get; private set; } = 1f;
    public float CasrepRadarPowerCap { get; private set; } = 1f;
    public float CasrepChilledWaterCap { get; private set; } = 1f;
    public float CasrepVlsCadenceMult { get; private set; } = 1f;
    public float CasrepSpeedCap { get; private set; } = 1f;
    public bool CasrepFlightDeckLocked { get; private set; }

    public int OpenCasrepCount => Casreps.Count(c => c.IsOpen);
    public int CountOpenByCategory(CasrepCategory cat) => Casreps.Count(c => c.IsOpen && c.Category == cat);
    public int CountAwaitingParts() => Casreps.Count(c => c.IsOpen && c.Status == CasrepRepairStatus.AwaitingParts);

    public PestoState()
    {
        foreach (var area in PestoLabels.AllAreas)
        {
            Areas[area] = new MissionAreaReadiness
            {
                Area = area,
                Applicable = true,
                UsesOrdnance = area is MissionArea.Aw or MissionArea.Suw or MissionArea.Usw,
            };
        }
        foreach (var p in PestoLabels.AllPillars)
        {
            PillarScores[p] = 1f;
            PillarRatings[p] = ReadinessRating.C1;
            PillarSubtitles[p] = "NOMINAL";
        }
    }

    public static PestoShipArchetype ClassifyShip(Ship ship)
    {
        if (ship == null) return PestoShipArchetype.MajorSurfaceCombatant;
        if (ship is Submarine) return PestoShipArchetype.Submarine;
        if (ship.GetNodeOrNull<ClfShip>("ClfShip") != null) return PestoShipArchetype.Auxiliary;

        string hint = $"{ship.ModelPath} {ship.Name} {ship.Record?.HullNumber} {ship.Record?.ClassId} {ship.Record?.Designation}".ToLowerInvariant();
        if (hint.Contains("sub") || hint.Contains("ssn") || hint.Contains("virginia") || hint.Contains("shang"))
            return PestoShipArchetype.Submarine;
        if (hint.Contains("tao") || hint.Contains("take") || hint.Contains("oiler") || hint.Contains("cargo") || hint.Contains("clf"))
            return PestoShipArchetype.Auxiliary;
        if (hint.Contains("lha") || hint.Contains("lpd") || hint.Contains("yuzhao") || hint.Contains("amphib"))
            return PestoShipArchetype.Amphibious;
        if (hint.Contains("lcs") || hint.Contains("jiangdao") || hint.Contains("056") || hint.Contains("corvette"))
            return PestoShipArchetype.LightCombatant;
        return PestoShipArchetype.MajorSurfaceCombatant;
    }

    public static string InferClassLabel(Ship ship, PestoShipArchetype archetype)
    {
        if (ship?.Record != null && !string.IsNullOrWhiteSpace(ship.Record.Designation))
            return ship.Record.Designation.ToUpperInvariant();
        return archetype switch
        {
            PestoShipArchetype.Submarine => "ATTACK SUBMARINE",
            PestoShipArchetype.Auxiliary => "COMBAT LOGISTICS FORCE",
            PestoShipArchetype.Amphibious => "AMPHIBIOUS ASSAULT SHIP",
            PestoShipArchetype.LightCombatant => "LITTORAL COMBATANT",
            _ => "GUIDED MISSILE DESTROYER",
        };
    }

    public void ConfigureApplicability(PestoShipArchetype archetype)
    {
        Archetype = archetype;
        HasOrdnance = archetype != PestoShipArchetype.Auxiliary;

        void Set(MissionArea a, bool app, bool usesOrd = false)
        {
            Areas[a].Applicable = app;
            Areas[a].UsesOrdnance = usesOrd;
        }

        switch (archetype)
        {
            case PestoShipArchetype.Submarine:
                Set(MissionArea.Aw, false);
                Set(MissionArea.Suw, true, true);
                Set(MissionArea.Usw, true, true);
                Set(MissionArea.Ew, true, false);
                Set(MissionArea.MobD, true);
                Set(MissionArea.MobE, true);
                Set(MissionArea.MobN, true);
                Set(MissionArea.Aviation, false);
                BilletAuthorized = 135;
                break;

            case PestoShipArchetype.Auxiliary:
                Set(MissionArea.Aw, false);
                Set(MissionArea.Suw, false);
                Set(MissionArea.Usw, false);
                Set(MissionArea.Ew, false);
                Set(MissionArea.MobD, true);
                Set(MissionArea.MobE, true);
                Set(MissionArea.MobN, true);
                Set(MissionArea.Aviation, true);
                BilletAuthorized = 110;
                break;

            case PestoShipArchetype.Amphibious:
                Set(MissionArea.Aw, true, true);
                Set(MissionArea.Suw, true, false);
                Set(MissionArea.Usw, false);
                Set(MissionArea.Ew, true);
                Set(MissionArea.MobD, true);
                Set(MissionArea.MobE, true);
                Set(MissionArea.MobN, true);
                Set(MissionArea.Aviation, true);
                BilletAuthorized = 1050;
                break;

            case PestoShipArchetype.LightCombatant:
                Set(MissionArea.Aw, true, true);
                Set(MissionArea.Suw, true, true);
                Set(MissionArea.Usw, true, true);
                Set(MissionArea.Ew, true);
                Set(MissionArea.MobD, true);
                Set(MissionArea.MobE, true);
                Set(MissionArea.MobN, true);
                Set(MissionArea.Aviation, true);
                BilletAuthorized = 95;
                break;

            default: // DDG / CG / FFG
                Set(MissionArea.Aw, true, true);
                Set(MissionArea.Suw, true, true);
                Set(MissionArea.Usw, true, true);
                Set(MissionArea.Ew, true);
                Set(MissionArea.MobD, true);
                Set(MissionArea.MobE, true);
                Set(MissionArea.MobN, true);
                Set(MissionArea.Aviation, true);
                BilletAuthorized = 320;
                break;
        }
    }

    /// <summary>
    /// Generates a deterministic, realistic readiness profile and pre-existing CASREPs for a ship
    /// (applied identically to both Blue and Red ships for OPFOR symmetry).
    /// </summary>
    public static PestoState GenerateForShip(Ship ship, PestoRules rules, ulong seed = 0)
    {
        rules ??= PestoRules.Load();
        var state = new PestoState();
        var archetype = ClassifyShip(ship);
        state.ConfigureApplicability(archetype);

        state.ShipName = ship?.DisplayName ?? "UNIT";
        state.HullNumber = ship?.Record?.HullNumber ?? ship?.Name ?? "UNIT";
        state.ClassLabel = InferClassLabel(ship, archetype);
        state.Side = ship?.Side ?? 0;
        state.TaskGroup = state.Side == 0 ? "TASK FORCE 70" : "OPFOR SAG";

        ulong hash = seed != 0 ? seed : StableHash($"{state.HullNumber}:{state.ShipName}:{state.Side}");
        var rng = new RandomNumberGenerator { Seed = hash };

        float baseMean = state.Side == 0 ? rules.BlueBaselineReadiness : rules.RedBaselineReadiness;
        float jitter() => rng.RandfRange(-0.14f, 0.12f);

        // Personnel
        state.PersonnelFill01 = Mathf.Clamp(baseMean + 0.08f + rng.RandfRange(-0.12f, 0.08f), 0.58f, 1.00f);
        state.PersonnelFit01 = Mathf.Clamp(state.PersonnelFill01 - rng.RandfRange(0.01f, 0.11f), 0.50f, 1.00f);
        state.BilletOnboard = Mathf.RoundToInt(state.BilletAuthorized * state.PersonnelFill01);
        state.RepairLockerStaffing01 = Mathf.Clamp(state.PersonnelFit01 * 0.6f + state.PersonnelFill01 * 0.4f, 0.50f, 1.00f);

        // Equipment baseline
        state.BaselineMaterial01 = Mathf.Clamp(baseMean + 0.06f + rng.RandfRange(-0.10f, 0.08f), 0.62f, 1.00f);

        // Supply
        state.CosalAvailability01 = Mathf.Clamp(baseMean + 0.03f + jitter(), 0.46f, 0.99f);
        state.EngineeringSpares01 = Mathf.Clamp(state.CosalAvailability01 + rng.RandfRange(-0.08f, 0.06f), 0.40f, 1.00f);
        state.ElectronicsSpares01 = Mathf.Clamp(state.CosalAvailability01 + rng.RandfRange(-0.10f, 0.06f), 0.38f, 1.00f);
        state.DcConsumables01 = Mathf.Clamp(state.CosalAvailability01 + rng.RandfRange(-0.04f, 0.08f), 0.50f, 1.00f);

        // Training per applicable mission area
        foreach (var area in PestoLabels.AllAreas)
        {
            var ar = state.Areas[area];
            if (!ar.Applicable) continue;
            ar.TrainingProficiency01 = Mathf.Clamp(baseMean + 0.04f + rng.RandfRange(-0.22f, 0.14f), 0.48f, 0.99f);
        }

        // Pre-existing CASREPs (weighted by ShipCasrepChance and BaselineMaterial01)
        if (rules.GeneratePreExistingCasreps && rng.Randf() <= rules.ShipCasrepChance)
        {
            var pool = CasrepCatalog.EligibleSubsystems(archetype);
            int maxCasreps = state.BaselineMaterial01 < 0.78f ? 3 : (state.BaselineMaterial01 < 0.88f ? 2 : 1);
            int count = rng.RandiRange(1, Mathf.Min(maxCasreps, pool.Count));
            int shipNum = (int)(hash % 900) + 100;
            for (int i = 0; i < count && pool.Count > 0; i++)
            {
                int pickIdx = rng.RandiRange(0, pool.Count - 1);
                var kind = pool[pickIdx];
                pool.RemoveAt(pickIdx);

                // Avoid flooding every amphibious ship with Cat 4 flight-deck lock unless material is genuinely poor
                if (kind == CasrepSubsystemKind.FlightDeckSuppression && state.BaselineMaterial01 > 0.76f && pool.Count > 0)
                {
                    kind = pool[0];
                    pool.RemoveAt(0);
                }

                bool hasParts = rng.Randf() < state.CosalAvailability01 * 0.75f;
                string id = $"{shipNum:000}-{(i + 1) * 7:000}";
                var rec = CasrepCatalog.Create(kind, id, hasParts);
                if (i == count - 1 && rec.Category == CasrepCategory.Cat2 && rec.Status == CasrepRepairStatus.RepairInProgress && rng.Randf() < 0.35f)
                    rec.Status = CasrepRepairStatus.Deferred;
                state.Casreps.Add(rec);
            }
        }

        state.RefreshFromShip(ship, rules);
        state.InitialOverallRating = state.OverallRating;
        state.PreviousOverallRating = state.OverallRating;
        state._wearRng.Seed = hash ^ 0x5A17C3E9UL;
        state.RecordHistoryEvent("Deployment baseline", force: true);
        return state;
    }

    /// <summary>Syncs live Ordnance (O) and HullState battle-damage penalties from the ship, then evaluates all ratings.</summary>
    public void RefreshFromShip(Ship ship, PestoRules rules = null)
    {
        rules ??= PestoRules.Load();
        if (ship != null)
        {
            ShipName = ship.DisplayName;
            HullNumber = ship.Record?.HullNumber ?? ship.Name;
            Side = ship.Side;
            ReadLiveOrdnance(ship);
        }
        Evaluate(rules, ship?.Damage?.State);
    }

    private void ReadLiveOrdnance(Ship ship)
    {
        if (!HasOrdnance)
        {
            OrdnanceFill01 = 1f;
            OrdnanceSummary = "N/A";
            return;
        }

        int vlsRem = 0, vlsCap = 0;
        int decoyRem = 0, decoyCap = 0;
        int torpRem = 0, torpCap = 0;

        foreach (var n in WalkChildren(ship))
        {
            if (n is Sm6VlsLauncher sm6)
            {
                int cap = Mathf.Max(sm6.MaxCells, sm6.Ready);
                vlsRem += Mathf.Max(0, sm6.Ready);
                vlsCap += cap;
            }
            else if (n is NsmLauncher nsm)
            {
                int cap = Mathf.Max(nsm.Cells.Count, nsm.ReadyCount);
                vlsRem += Mathf.Max(0, nsm.ReadyCount);
                vlsCap += cap;
            }
            else if (n is ChaffLauncher chaff)
            {
                int cap = Mathf.Max(chaff.Ready + chaff.Fired, chaff.Ready);
                decoyRem += Mathf.Max(0, chaff.Ready);
                decoyCap += cap;
            }
        }

        if (ship is Submarine sub && sub.Torpedoes != null)
        {
            torpRem = Mathf.Max(0, sub.Torpedoes.TotalRounds);
            torpCap = Mathf.Max(sub.SubSettings?.TorpedoCapacity ?? torpRem, torpRem);
        }

        VlsRemaining = vlsRem;
        VlsCapacity = vlsCap;
        DecoysRemaining = decoyRem;
        DecoysCapacity = decoyCap;
        TorpedoesRemaining = torpRem;
        TorpedoesCapacity = torpCap;

        float totalRem = vlsRem + torpRem * 2 + decoyRem * 0.25f;
        float totalCap = vlsCap + torpCap * 2 + decoyCap * 0.25f;
        OrdnanceFill01 = totalCap > 0.01f ? Mathf.Clamp(totalRem / totalCap, 0f, 1f) : 1f;

        if (OrdnanceFill01 >= 0.85f) OrdnanceSummary = "WITHIN ALLOWANCE";
        else if (OrdnanceFill01 >= 0.65f) OrdnanceSummary = "MAGAZINE DEPLETED";
        else if (OrdnanceFill01 >= 0.40f) OrdnanceSummary = "LOW ORDNANCE";
        else OrdnanceSummary = "CRITICAL MAGAZINES";
    }

    private static IEnumerable<Node> WalkChildren(Node root)
    {
        if (root == null) yield break;
        foreach (var child in root.GetChildren())
        {
            yield return child;
            foreach (var grand in WalkChildren(child))
                yield return grand;
        }
    }

    /// <summary>
    /// Evaluates all 5 PESTO pillars, all 8 three-layer Mission Area readiness scores, overall C-rating,
    /// primary limitation, exact Mission Impact for each open CASREP, and live combat/DC modifiers.
    /// </summary>
    public void Evaluate(PestoRules rules = null, HullState hull = null)
    {
        rules ??= PestoRules.Load();

        // Snapshot previous overall rating if this isn't the first evaluation
        var priorOverall = OverallRating;

        ComputeCoreScores(rules, hull, ignoredCasrep: null,
            out var pScore, out var eScore, out var sScore, out var tScore, out var oScore,
            out var overall, out var areaEffectiveMap, out var areaCurrentMap, out var areaEquipMap, out var areaLimiterMap);

        PillarScores[PestoPillar.Personnel] = pScore;
        PillarScores[PestoPillar.Equipment] = eScore;
        PillarScores[PestoPillar.Supply] = sScore;
        PillarScores[PestoPillar.Training] = tScore;
        PillarScores[PestoPillar.Ordnance] = HasOrdnance ? oScore : 1f;

        PillarRatings[PestoPillar.Personnel] = rules.ScoreToRating(pScore);
        PillarRatings[PestoPillar.Equipment] = ComputeEquipmentRating(rules, eScore, ignoredCasrep: null);
        PillarRatings[PestoPillar.Supply] = rules.ScoreToRating(sScore);
        PillarRatings[PestoPillar.Training] = rules.ScoreToRating(tScore);
        PillarRatings[PestoPillar.Ordnance] = HasOrdnance ? rules.ScoreToRating(oScore) : ReadinessRating.NotApplicable;

        // Populate 3-layer Mission Area records
        foreach (var area in PestoLabels.AllAreas)
        {
            var ar = Areas[area];
            if (!ar.Applicable)
            {
                ar.Rating = ReadinessRating.NotApplicable;
                ar.PrimaryLimitingFactor = "N/A";
                ar.CertificationStatus = "N/A";
                continue;
            }
            ar.PersonnelFactor01 = pScore;
            ar.EquipmentCapability01 = areaEquipMap[area];
            ar.OrdnanceFactor01 = ar.UsesOrdnance && HasOrdnance ? oScore : 1f;
            ar.CurrentCapability01 = areaCurrentMap[area];
            ar.EffectiveReadiness01 = areaEffectiveMap[area];
            ar.Rating = rules.ScoreToRating(ar.EffectiveReadiness01);
            ar.PrimaryLimitingFactor = areaLimiterMap[area];
            ar.CertificationStatus = ar.TrainingProficiency01 >= rules.C1Threshold ? "CERTIFIED"
                : ar.TrainingProficiency01 >= rules.C2Threshold ? "PROVISIONAL"
                : "DEFICIENT";
        }

        if (overall != priorOverall && InitialOverallRating != ReadinessRating.NotApplicable)
            PreviousOverallRating = priorOverall;
        OverallRating = overall;

        UpdateSubtitlesAndPrimaryLimitation(rules);
        ComputeCasrepMissionImpacts(rules, hull, overall, areaEffectiveMap);
        UpdateLiveGameplayModifiers(rules);
    }

    private void ComputeCoreScores(
        PestoRules rules,
        HullState hull,
        CasrepRecord ignoredCasrep,
        out float pScore,
        out float eScore,
        out float sScore,
        out float tScore,
        out float oScore,
        out ReadinessRating overall,
        out Dictionary<MissionArea, float> areaEffective,
        out Dictionary<MissionArea, float> areaCurrent,
        out Dictionary<MissionArea, float> areaEquip,
        out Dictionary<MissionArea, string> areaLimiter)
    {
        pScore = Mathf.Clamp(PersonnelFit01 * 0.65f + PersonnelFill01 * 0.35f, 0f, 1f);

        float casrepEquipPenalty = 0f;
        foreach (var c in Casreps)
        {
            if (!c.IsOpen || ReferenceEquals(c, ignoredCasrep)) continue;
            casrepEquipPenalty += c.EquipmentScorePenalty01;
        }

        float hullDamagePenalty = 0f;
        if (hull != null && hull.Sections.Count > 0)
        {
            float hpSum = 0f, maxSum = 0f;
            foreach (var sec in hull.Sections)
            {
                hpSum += Mathf.Max(0f, sec.Hp);
                maxSum += Mathf.Max(1f, sec.MaxHp);
            }
            hullDamagePenalty = Mathf.Clamp(1f - hpSum / Mathf.Max(1f, maxSum), 0f, 0.65f) * 0.60f;
        }

        eScore = Mathf.Clamp(BaselineMaterial01 - casrepEquipPenalty - hullDamagePenalty, 0.10f, 1f);

        int awaiting = Casreps.Count(c => c.IsOpen && !ReferenceEquals(c, ignoredCasrep) && c.Status == CasrepRepairStatus.AwaitingParts);
        float sBase = CosalAvailability01 * 0.45f + EngineeringSpares01 * 0.20f + ElectronicsSpares01 * 0.20f + DcConsumables01 * 0.15f;
        sScore = Mathf.Clamp(sBase - awaiting * 0.08f, 0.15f, 1f);

        oScore = HasOrdnance ? Mathf.Clamp(OrdnanceFill01, 0f, 1f) : 1f;

        areaEffective = new Dictionary<MissionArea, float>();
        areaCurrent = new Dictionary<MissionArea, float>();
        areaEquip = new Dictionary<MissionArea, float>();
        areaLimiter = new Dictionary<MissionArea, string>();

        float minTraining = 1f;
        float sumTraining = 0f;
        int appCount = 0;

        foreach (var area in PestoLabels.AllAreas)
        {
            var ar = Areas[area];
            if (!ar.Applicable)
            {
                areaEffective[area] = 1f;
                areaCurrent[area] = 1f;
                areaEquip[area] = 1f;
                areaLimiter[area] = "N/A";
                continue;
            }

            appCount++;
            float train = Mathf.Clamp(ar.TrainingProficiency01, 0.10f, 1f);
            sumTraining += train;
            if (train < minTraining) minTraining = train;

            float areaCasrepPen = 0f;
            bool areaLocked = false;
            foreach (var c in Casreps)
            {
                if (!c.IsOpen || ReferenceEquals(c, ignoredCasrep)) continue;
                if (c.PrimaryArea == area)
                {
                    areaCasrepPen += c.AreaCapabilityPenalty01;
                    if (c.FlightDeckLocked && area == MissionArea.Aviation)
                        areaLocked = true;
                }
                else if (c.Subsystem == CasrepSubsystemKind.ChilledWaterPlant && (area == MissionArea.Aw || area == MissionArea.Ew))
                {
                    areaCasrepPen += 0.06f;
                }
            }

            float equip = areaLocked
                ? 0.15f
                : Mathf.Clamp(BaselineMaterial01 - areaCasrepPen - hullDamagePenalty * 0.5f, 0.15f, 1f);

            float ord = ar.UsesOrdnance && HasOrdnance ? oScore : 1f;

            // Current Capability: what the ship is materially capable of doing right now
            float currentCap = Mathf.Min(equip, Mathf.Min(pScore * 0.95f + 0.05f, ord * 0.92f + 0.08f));
            currentCap = Mathf.Clamp(currentCap * 0.80f + (equip * 0.55f + pScore * 0.25f + ord * 0.20f) * 0.20f, 0.10f, 1f);

            // Effective Mission Readiness: Training proficiency combined with Current capability
            float eff = Mathf.Min(train, currentCap) * 0.78f + (train * 0.45f + currentCap * 0.55f) * 0.22f;
            if (areaLocked) eff = Mathf.Min(eff, 0.18f);
            eff = Mathf.Clamp(eff, 0.10f, 1f);

            // Primary Limiting Factor
            string limiter = "None";
            float worst = 1f;
            if (equip < worst && equip < 0.85f) { worst = equip; limiter = "Equipment capability"; }
            if (train < worst && train < 0.85f) { worst = train; limiter = "Training proficiency"; }
            if (pScore < worst && pScore < 0.85f) { worst = pScore; limiter = "Qualified personnel"; }
            if (ar.UsesOrdnance && HasOrdnance && ord < worst && ord < 0.85f) { limiter = "Ordnance availability"; }

            areaEquip[area] = equip;
            areaCurrent[area] = currentCap;
            areaEffective[area] = eff;
            areaLimiter[area] = limiter;
        }

        float avgTrain = appCount > 0 ? sumTraining / appCount : 1f;
        tScore = Mathf.Clamp(minTraining * 0.55f + avgTrain * 0.45f, 0.10f, 1f);

        // Overall C-rating: worst of the 5 pillars
        var rP = rules.ScoreToRating(pScore);
        var rE = ComputeEquipmentRating(rules, eScore, ignoredCasrep);
        var rS = rules.ScoreToRating(sScore);
        var rT = rules.ScoreToRating(tScore);
        var rO = HasOrdnance ? rules.ScoreToRating(oScore) : ReadinessRating.C1;

        overall = MaxSeverity(rP, MaxSeverity(rE, MaxSeverity(rS, MaxSeverity(rT, rO))));
    }

    private ReadinessRating ComputeEquipmentRating(PestoRules rules, float eScore, CasrepRecord ignoredCasrep)
    {
        var r = rules.ScoreToRating(eScore);
        foreach (var c in Casreps)
        {
            if (!c.IsOpen || ReferenceEquals(c, ignoredCasrep)) continue;
            if (c.Category == CasrepCategory.Cat4) r = MaxSeverity(r, ReadinessRating.C4);
            else if (c.Category == CasrepCategory.Cat3) r = MaxSeverity(r, ReadinessRating.C3);
            else if (c.Category == CasrepCategory.Cat2) r = MaxSeverity(r, ReadinessRating.C2);
        }
        return r;
    }

    private static ReadinessRating MaxSeverity(ReadinessRating a, ReadinessRating b) =>
        (int)a >= (int)b ? a : b;

    private void UpdateSubtitlesAndPrimaryLimitation(PestoRules rules)
    {
        PillarSubtitles[PestoPillar.Personnel] = $"{PersonnelFit01 * 100f:0}% FIT / {PersonnelFill01 * 100f:0}% FILL";
        int open = OpenCasrepCount;
        PillarSubtitles[PestoPillar.Equipment] = open == 0 ? "NO OPEN CASREPS" : $"{open} ACTIVE CASREP{(open == 1 ? "" : "S")}";
        int awaiting = CountAwaitingParts();
        PillarSubtitles[PestoPillar.Supply] = awaiting > 0
            ? "PARTS SHORTAGE"
            : PillarRatings[PestoPillar.Supply] >= ReadinessRating.C3 ? "STORES BELOW ALLOWANCE"
            : "COSAL NOMINAL";

        // Find weakest training area
        MissionArea weakestTrainArea = MissionArea.MobD;
        float weakestTrain = 2f;
        foreach (var ar in Areas.Values)
        {
            if (!ar.Applicable) continue;
            if (ar.TrainingProficiency01 < weakestTrain)
            {
                weakestTrain = ar.TrainingProficiency01;
                weakestTrainArea = ar.Area;
            }
        }
        PillarSubtitles[PestoPillar.Training] = weakestTrain < rules.C2Threshold
            ? $"{weakestTrainArea.Code()} DEFICIENT"
            : weakestTrain < rules.C1Threshold ? $"{weakestTrainArea.Code()} PROVISIONAL"
            : "ALL AREAS CERTIFIED";
        PillarSubtitles[PestoPillar.Ordnance] = OrdnanceSummary;

        // Primary limitation for Fleet Matrix
        if (OverallRating == ReadinessRating.C1)
        {
            PrimaryLimitation = "None reported";
            return;
        }
        if (Casreps.Any(c => c.IsOpen && c.FlightDeckLocked))
        {
            PrimaryLimitation = "Flight operations suspended";
            return;
        }
        if (awaiting > 0 && PillarRatings[PestoPillar.Equipment] >= ReadinessRating.C3)
        {
            PrimaryLimitation = "Equipment / parts availability";
            return;
        }
        if (PillarRatings[PestoPillar.Equipment] == OverallRating && open > 0)
        {
            var worst = Casreps.Where(c => c.IsOpen).OrderByDescending(c => (int)c.Category).First();
            PrimaryLimitation = worst.Category == CasrepCategory.Cat4
                ? $"{worst.Title} offline"
                : "Material degradation";
            return;
        }
        if (PillarRatings[PestoPillar.Supply] == OverallRating)
        {
            PrimaryLimitation = "Repair stores below allowance";
            return;
        }
        if (PillarRatings[PestoPillar.Training] == OverallRating)
        {
            PrimaryLimitation = $"{weakestTrainArea.Code()} training deficiency";
            return;
        }
        if (PillarRatings[PestoPillar.Personnel] == OverallRating)
        {
            PrimaryLimitation = "Personnel fit / fill shortfall";
            return;
        }
        if (HasOrdnance && PillarRatings[PestoPillar.Ordnance] == OverallRating)
        {
            PrimaryLimitation = "Ordnance below allowance";
            return;
        }
        PrimaryLimitation = "Degraded readiness";
    }

    private void ComputeCasrepMissionImpacts(
        PestoRules rules,
        HullState hull,
        ReadinessRating currentOverall,
        Dictionary<MissionArea, float> currentAreaEff)
    {
        foreach (var c in Casreps)
        {
            if (!c.IsOpen)
            {
                c.OverallRatingDeltaText = "Restored";
                c.AreaReadinessDeltaText = $"{c.PrimaryArea.Code()} restored";
                c.MissionImpactSummary = "Restored — no active mission impact";
                continue;
            }

            // Counterfactual: what would overall rating & primary mission area be without this CASREP?
            ComputeCoreScores(rules, hull, ignoredCasrep: c,
                out _, out _, out _, out _, out _,
                out var withoutOverall, out var withoutAreaEff, out _, out _, out _);

            int curPct = Mathf.RoundToInt(currentAreaEff[c.PrimaryArea] * 100f);
            int withoutPct = Mathf.RoundToInt(withoutAreaEff[c.PrimaryArea] * 100f);
            int deltaPct = curPct - withoutPct;

            c.OverallRatingDeltaText = withoutOverall != currentOverall
                ? $"Overall {withoutOverall.Code()} → {currentOverall.Code()}"
                : $"Overall {currentOverall.Code()} (held)";

            c.AreaReadinessDeltaText = deltaPct < 0
                ? $"{c.PrimaryArea.Code()} {withoutPct}% → {curPct}% ({deltaPct}%)"
                : $"{c.PrimaryArea.Code()} {curPct}%";

            c.MissionImpactSummary = $"{c.OverallRatingDeltaText} · {c.AreaReadinessDeltaText} · {c.TacticalEffectSummary}";
        }
    }

    private void UpdateLiveGameplayModifiers(PestoRules rules)
    {
        var dcRules = rules ?? PestoRules.Load();
        float mobD = Areas[MissionArea.MobD].Applicable ? Areas[MissionArea.MobD].EffectiveReadiness01 : 1f;
        float dcBase = Mathf.Lerp(dcRules.MinDcEfficiency, dcRules.MaxDcEfficiency, mobD);
        float lockerScale = Mathf.Lerp(0.75f, 1.05f, RepairLockerStaffing01);
        float suppliesScale = Mathf.Lerp(0.80f, 1.00f, DcConsumables01);
        EffectiveDcEfficiencyFactor = Mathf.Clamp(dcBase * lockerScale * suppliesScale, 0.30f, 1.25f);

        if (rules == null || !rules.Enabled)
        {
            DcEfficiencyFactor = 1f;
            AwCadenceFactor = 1f;
            SuwGunSpreadFactor = 1f;
            UswSonarFactor = 1f;
            EwEfficiencyFactor = 1f;
            MobNHandlingFactor = 1f;
            CasrepRadarPowerCap = 1f;
            CasrepChilledWaterCap = 1f;
            CasrepVlsCadenceMult = 1f;
            CasrepSpeedCap = 1f;
            CasrepFlightDeckLocked = false;
            return;
        }

        float aw = Areas[MissionArea.Aw].Applicable ? Areas[MissionArea.Aw].EffectiveReadiness01 : 1f;
        float suw = Areas[MissionArea.Suw].Applicable ? Areas[MissionArea.Suw].EffectiveReadiness01 : 1f;
        float usw = Areas[MissionArea.Usw].Applicable ? Areas[MissionArea.Usw].EffectiveReadiness01 : 1f;
        float ew = Areas[MissionArea.Ew].Applicable ? Areas[MissionArea.Ew].EffectiveReadiness01 : 1f;
        float mobN = Areas[MissionArea.MobN].Applicable ? Areas[MissionArea.MobN].EffectiveReadiness01 : 1f;

        // MOB-D + Personnel repair locker staffing + DC consumables drive DC efficiency
        DcEfficiencyFactor = EffectiveDcEfficiencyFactor;

        AwCadenceFactor = Mathf.Lerp(rules.MinAwCadence, 1.05f, aw);
        SuwGunSpreadFactor = Mathf.Lerp(rules.MaxSuwGunSpread, 0.95f, suw);
        UswSonarFactor = Mathf.Lerp(rules.MinUswPerformance, 1.05f, usw);
        EwEfficiencyFactor = Mathf.Lerp(rules.MinEwPerformance, 1.05f, ew);
        MobNHandlingFactor = Mathf.Lerp(rules.MinMobNHandling, 1.02f, mobN);

        // Aggregate active CASREP hardware caps
        float radarCap = 1f;
        float cwCap = 1f;
        float vlsMult = 1f;
        float spdCap = 1f;
        float gunSpread = 1f;
        bool deckLocked = false;

        foreach (var c in Casreps)
        {
            if (!c.IsOpen) continue;
            radarCap = Mathf.Min(radarCap, c.RadarPowerCap);
            cwCap = Mathf.Min(cwCap, c.ChilledWaterCap);
            vlsMult *= c.VlsCadenceMult;
            spdCap = Mathf.Min(spdCap, c.SpeedCap);
            gunSpread *= c.GunSpreadMult;
            if (c.FlightDeckLocked) deckLocked = true;
        }

        CasrepRadarPowerCap = Mathf.Clamp(radarCap, 0.25f, 1f);
        CasrepChilledWaterCap = Mathf.Clamp(cwCap, 0.30f, 1f);
        CasrepVlsCadenceMult = Mathf.Clamp(vlsMult, 0.35f, 1f);
        CasrepSpeedCap = Mathf.Clamp(spdCap, 0.45f, 1f);
        SuwGunSpreadFactor = Mathf.Clamp(SuwGunSpreadFactor * gunSpread, 0.90f, 2.80f);
        CasrepFlightDeckLocked = deckLocked;
    }

    // ---- Phase 2: Automatic CASREP Lifecycle, Supply Gating, Prioritization & Port Restoration ----

    public readonly struct PartsSourceOption
    {
        public readonly string Name;
        public readonly string Kind; // "CLF T-AKE", "CLF T-AO", "SHIPYARD", "PIER"
        public readonly float DistanceNm;
        public readonly ClfShip Clf;
        public readonly TheaterSite Site;
        public readonly bool CanResolvePortRequired;

        public PartsSourceOption(string name, string kind, float distNm, ClfShip clf, TheaterSite site, bool canResolvePort)
        {
            Name = name;
            Kind = kind;
            DistanceNm = distNm;
            Clf = clf;
            Site = site;
            CanResolvePortRequired = canResolvePort;
        }
    }

    /// <summary>
    /// Advances automatic ship's-force CASREP repairs, UNREP/Pier parts &amp; spares replenishment,
    /// and friendly Pier/Shipyard personnel restoration.
    /// </summary>
    public void StepLifecycle(float dt, Ship ship, PestoRules rules = null)
    {
        rules ??= PestoRules.Load();
        if (!rules.Enabled || dt <= 0f || (ship != null && ship.Sunk)) return;

        bool changed = false;
        var unrep = ship?.Unrep;
        bool onUnrep = unrep != null && unrep.RigConnected && unrep.TargetClf != null;
        var dockedSite = unrep?.DockedSite;
        bool atFriendlyPort = dockedSite != null && dockedSite.Operational01 > 0.25f && (ship == null || dockedSite.Side == ship.Side);
        bool atShipyard = atFriendlyPort && dockedSite.Kind.ToString().Equals("Shipyard", StringComparison.OrdinalIgnoreCase);

        // 1. Supply (S) & Parts Delivery via UNREP (CLF) or Friendly Pier/Shipyard
        if (onUnrep || atFriendlyPort)
        {
            float sparesRate = rules.SparesRestorePerMin / 60f;
            if (onUnrep && unrep.TargetClf.Role == ClfRole.TakeDryCargo) sparesRate *= 1.4f;
            if (atFriendlyPort) sparesRate *= 1.8f;

            float dSpares = sparesRate * dt;
            if (CosalAvailability01 < 1f || EngineeringSpares01 < 1f || ElectronicsSpares01 < 1f || DcConsumables01 < 1f)
            {
                CosalAvailability01 = Mathf.Min(1f, CosalAvailability01 + dSpares);
                EngineeringSpares01 = Mathf.Min(1f, EngineeringSpares01 + dSpares);
                ElectronicsSpares01 = Mathf.Min(1f, ElectronicsSpares01 + dSpares);
                DcConsumables01 = Mathf.Min(1f, DcConsumables01 + dSpares * 1.2f);
                changed = true;
            }

            // Deliver required parts to the highest-priority AwaitingParts CASREP
            var awaiting = Casreps
                .Where(c => c.IsOpen && c.Status == CasrepRepairStatus.AwaitingParts)
                .OrderByDescending(c => c.Prioritized ? 1 : 0)
                .ThenByDescending(c => (int)c.Category)
                .FirstOrDefault();
            if (awaiting != null)
            {
                float deliverySec = Mathf.Max(1f, rules.UnrepPartsDeliverySec);
                if (onUnrep && unrep.TargetClf.Role == ClfRole.TakeDryCargo) deliverySec *= 0.7f;
                if (atFriendlyPort) deliverySec *= 0.5f;
                awaiting.PartsDeliveryProgress01 += dt / deliverySec;
                if (awaiting.PartsDeliveryProgress01 >= 1f)
                {
                    string src = atFriendlyPort ? dockedSite.Name : unrep.TargetClf.Ship?.DisplayName ?? "CLF UNREP";
                    DeliverPartsNow(awaiting.Id, src, ship, rules);
                    changed = true;
                }
            }
        }

        // 2. Personnel (P) Restoration — ONLY when moored at a friendly Pier/Base/Shipyard
        if (atFriendlyPort && (PersonnelFit01 < 0.999f || PersonnelFill01 < 0.999f))
        {
            float dPers = (rules.PortPersonnelRestorePerMin / 60f) * dt;
            PersonnelFill01 = Mathf.Min(1f, PersonnelFill01 + dPers);
            PersonnelFit01 = Mathf.Min(PersonnelFill01, PersonnelFit01 + dPers * 0.9f);
            BilletOnboard = Mathf.RoundToInt(BilletAuthorized * PersonnelFill01);
            RepairLockerStaffing01 = Mathf.Clamp(PersonnelFit01 * 0.6f + PersonnelFill01 * 0.4f, 0.50f, 1.00f);
            changed = true;
        }

        // 3. Automatic Ship's Force (and Shipyard) CASREP Repair Progression
        var repairCandidates = Casreps
            .Where(c => c.IsOpen && (c.Status == CasrepRepairStatus.RepairInProgress || (atShipyard && c.Status == CasrepRepairStatus.PortRequired)))
            .OrderByDescending(c => c.Prioritized ? 1 : 0)
            .ThenByDescending(c => (int)c.Category)
            .ToList();

        if (repairCandidates.Count > 0)
        {
            var active = repairCandidates[0];
            float crewFactor = Mathf.Lerp(0.65f, 1.15f, (Areas[MissionArea.MobE].EffectiveReadiness01 + PersonnelFit01) * 0.5f);
            float prioBonus = active.Prioritized ? rules.PriorityRepairBonus : 1f;
            float shipyardBonus = atShipyard ? 2.0f : 1f;
            float repairHours = Mathf.Max(0.25f, active.EstRestorationHours);
            float effHoursPerSec = (rules.RepairTimeScale / 3600f) * crewFactor * prioBonus * shipyardBonus;
            active.RepairProgress01 = Mathf.Min(1f, active.RepairProgress01 + (dt * effHoursPerSec) / repairHours);

            if (active.RepairProgress01 >= 1f)
            {
                var before = OverallRating;
                active.Status = CasrepRepairStatus.Restored;
                active.Prioritized = false;
                Evaluate(rules, ship?.Damage?.State);
                changed = false; // already evaluated
                RecordHistoryEvent($"Repairs completed ({active.Title})", force: before != OverallRating);
                string detail = before != OverallRating
                    ? $"Ship's force repair completed. Readiness: {before.Code()} → {OverallRating.Code()}"
                    : "Ship's force repair completed.";
                PestoEvents.Raise(new PestoNotice(
                    PestoNoticeKind.CasrepClosed,
                    ship,
                    active,
                    $"{HullNumber} | {active.Title} restored",
                    detail,
                    ReportTimeLabel));
            }
        }

        // 4. Phase 3: High-tempo Underway Material Failures (flank speed / combat stress weighted by E and MOB-E)
        if (rules.EnableUnderwayFailures && !atFriendlyPort)
        {
            if (_underwayFailureCooldown > 0f)
            {
                _underwayFailureCooldown -= dt;
            }
            else if (OpenCasrepCount < 4)
            {
                float speedRatio = ship != null && ship.MaxSpeedMs > 1f ? ship.Speed / ship.MaxSpeedMs : 0f;
                float tempoMult = speedRatio > 0.85f ? 3.0f : speedRatio > 0.65f ? 1.5f : 0.7f;
                bool underFire = ship?.Damage?.State != null && !ship.Damage.State.Quiet;
                if (underFire) tempoMult *= 2.2f;
                float stressHours = (dt * rules.RepairTimeScale / 3600f) * tempoMult;
                if (TriggerUnderwayFailureCheck(stressHours, ship, rules, _wearRng, underFire ? "Battle shock / combat stress" : "Underway high-tempo wear") != null)
                {
                    _underwayFailureCooldown = rules.UnderwayFailureCooldownSec;
                    changed = false; // AddCasrep already evaluated
                }
            }
        }

        if (changed)
            Evaluate(rules, ship?.Damage?.State);
    }

    public void RecordHistoryEvent(string summary, bool force = false)
    {
        if (!force && History.Count > 0 && History[^1].Rating == OverallRating && Mathf.Abs(History[^1].Day - DeploymentDay) < 0.05f)
            return;
        History.Add(new ReadinessHistoryPoint
        {
            Day = DeploymentDay,
            Rating = OverallRating,
            Summary = summary ?? "Readiness update",
        });
        if (History.Count > 24)
            History.RemoveAt(0);
    }

    /// <summary>
    /// Evaluates probabilistic underway equipment failure over <paramref name="stressHours"/>,
    /// weighted by baseline material health (E) and engineering readiness (MOB-E).
    /// Returns the newly opened CASREP if a failure occurred, else null.
    /// </summary>
    public CasrepRecord TriggerUnderwayFailureCheck(
        float stressHours,
        Ship ship,
        PestoRules rules,
        RandomNumberGenerator rng = null,
        string origin = "Underway high-tempo wear")
    {
        if (rules == null || !rules.EnableUnderwayFailures || stressHours <= 0f) return null;
        rng ??= _wearRng;

        float mobE = Areas[MissionArea.MobE].Applicable ? Areas[MissionArea.MobE].EffectiveReadiness01 : 0.85f;
        float wearFactor = Mathf.Clamp((1.35f - BaselineMaterial01) * (1.30f - mobE) * 2.2f, 0.25f, 4.0f);
        float prob = Mathf.Clamp(rules.UnderwayFailureBaseRatePerHour * wearFactor * stressHours, 0f, 0.95f);
        if (rng.Randf() >= prob) return null;

        var activeKinds = new HashSet<CasrepSubsystemKind>(Casreps.Where(c => c.IsOpen).Select(c => c.Subsystem));
        var pool = CasrepCatalog.EligibleSubsystems(Archetype).Where(k => !activeKinds.Contains(k)).ToList();
        if (pool.Count == 0) return null;

        var kind = pool[rng.RandiRange(0, pool.Count - 1)];
        bool hasParts = rng.Randf() < CosalAvailability01 * 0.75f;
        _casrepSeq++;
        string id = $"{(Math.Abs(HullNumber.GetHashCode()) % 900) + 100:000}-{_casrepSeq:000}";
        var rec = CasrepCatalog.Create(kind, id, hasParts);
        rec.Origin = origin;
        AddCasrep(rec, ship, rules);
        RecordHistoryEvent($"New material casualty ({rec.Title})", force: true);
        return rec;
    }

    /// <summary>Adjusts crew Training Proficiency (T) for one mission area without altering hardware state.</summary>
    public void RecordTrainingExperience(MissionArea area, float delta01, PestoRules rules = null)
    {
        if (!Areas.TryGetValue(area, out var ar) || !ar.Applicable) return;
        ar.TrainingProficiency01 = Mathf.Clamp(ar.TrainingProficiency01 + delta01, 0.25f, 0.99f);
        Evaluate(rules ?? PestoRules.Load());
    }

    /// <summary>
    /// Advances PESTO readiness across an inter-sortie campaign interval: progresses underway/port CASREP repairs,
    /// restores Supply/Personnel when at port, evolves Mission Area Training (T), and logs Readiness History.
    /// </summary>
    public void AdvanceCampaignSortie(float elapsedHours, bool atFriendlyPort, bool combatSortie, PestoRules rules = null)
    {
        rules ??= PestoRules.Load();
        if (elapsedHours <= 0f) return;

        var before = OverallRating;
        DeploymentDay += elapsedHours / 24f;

        if (atFriendlyPort)
        {
            float portFrac = Mathf.Clamp(elapsedHours / 24f, 0.05f, 1f);
            CosalAvailability01 = Mathf.Min(1f, CosalAvailability01 + 0.35f * portFrac);
            EngineeringSpares01 = Mathf.Min(1f, EngineeringSpares01 + 0.35f * portFrac);
            ElectronicsSpares01 = Mathf.Min(1f, ElectronicsSpares01 + 0.35f * portFrac);
            DcConsumables01 = Mathf.Min(1f, DcConsumables01 + 0.45f * portFrac);
            PersonnelFill01 = Mathf.Min(1f, PersonnelFill01 + 0.30f * portFrac);
            PersonnelFit01 = Mathf.Min(PersonnelFill01, PersonnelFit01 + 0.28f * portFrac);
            BilletOnboard = Mathf.RoundToInt(BilletAuthorized * PersonnelFill01);
            RepairLockerStaffing01 = Mathf.Clamp(PersonnelFit01 * 0.6f + PersonnelFill01 * 0.4f, 0.50f, 1.00f);

            foreach (var c in Casreps.Where(x => x.IsOpen))
            {
                if (c.Status == CasrepRepairStatus.AwaitingParts)
                {
                    c.PartsOnHand = c.PartsRequired;
                    c.Status = CasrepRepairStatus.RepairInProgress;
                }
            }
        }

        // Advance active repairs (and PortRequired if at friendly port)
        float repairBudgetHours = elapsedHours * (atFriendlyPort ? 1.5f : 1.0f);
        foreach (var c in Casreps
            .Where(x => x.IsOpen && (x.Status == CasrepRepairStatus.RepairInProgress || (atFriendlyPort && x.Status == CasrepRepairStatus.PortRequired)))
            .OrderByDescending(x => x.Prioritized ? 1 : 0)
            .ThenByDescending(x => (int)x.Category))
        {
            float remHours = Mathf.Max(0.1f, c.EstRestorationHours * (1f - c.RepairProgress01));
            if (repairBudgetHours >= remHours)
            {
                repairBudgetHours -= remHours;
                c.RepairProgress01 = 1f;
                c.Status = CasrepRepairStatus.Restored;
                c.Prioritized = false;
            }
            else
            {
                c.RepairProgress01 = Mathf.Clamp(c.RepairProgress01 + repairBudgetHours / Mathf.Max(0.25f, c.EstRestorationHours), 0f, 0.99f);
                break;
            }
        }

        // Evolving Mission Area Training (T)
        if (rules.EnableTrainingEvolution)
        {
            float baseDelta = combatSortie ? rules.TrainingGainPerSortie : rules.TrainingGainPerSortie * 0.4f;
            if (PersonnelFit01 < 0.75f) baseDelta -= 0.015f; // watchbill turnover drag
            foreach (var ar in Areas.Values)
            {
                if (!ar.Applicable) continue;
                ar.TrainingProficiency01 = Mathf.Clamp(ar.TrainingProficiency01 + baseDelta, 0.35f, 0.99f);
            }
        }

        Evaluate(rules);
        if (OverallRating != before)
        {
            string reason = atFriendlyPort
                ? "Readiness restored at port"
                : (int)OverallRating < (int)before ? "Repairs completed underway" : "Deployment wear";
            RecordHistoryEvent(reason, force: true);
        }
    }

    /// <summary>Computes a 3-horizon Readiness Forecast (active repairs -> parts delivery -> port availability).</summary>
    public ReadinessForecast ComputeForecast(PestoRules rules = null, HullState hull = null)
    {
        rules ??= PestoRules.Load();
        var fc = new ReadinessForecast { CurrentRating = OverallRating };

        // Horizon 1: After all currently RepairInProgress CASREPs complete
        float activeHours = Casreps
            .Where(c => c.IsOpen && c.Status == CasrepRepairStatus.RepairInProgress)
            .Sum(c => Mathf.Max(0.2f, c.EstRestorationHours * (1f - c.RepairProgress01)));
        fc.HoursToActiveRepairs = activeHours;
        fc.AfterActiveRepairs = SimulateRatingWith(rules, hull, clearInProgress: true, clearAwaitingParts: false, restorePort: false);

        // Horizon 2: After AwaitingParts CASREPs receive parts and finish repairs
        fc.AfterPartsAndRepairs = SimulateRatingWith(rules, hull, clearInProgress: true, clearAwaitingParts: true, restorePort: false);

        // Horizon 3: After full Port/Shipyard availability (clears PortRequired, restores P & S)
        fc.AfterPortAvailability = SimulateRatingWith(rules, hull, clearInProgress: true, clearAwaitingParts: true, restorePort: true);

        if (OverallRating == ReadinessRating.C1)
            fc.Summary = "Unit at C1 Full Readiness — no restoration actions required.";
        else if (fc.AfterActiveRepairs < OverallRating)
            fc.Summary = $"Active ship's-force repairs projected to lift readiness to {fc.AfterActiveRepairs.Code()} in ~{activeHours:0.0}h.";
        else if (fc.AfterPartsAndRepairs < OverallRating)
            fc.Summary = $"Parts delivery (UNREP/Pier) + repairs projected to restore {fc.AfterPartsAndRepairs.Code()}.";
        else
            fc.Summary = $"Port/Shipyard availability required to restore {fc.AfterPortAvailability.Code()} (personnel/depot work).";

        return fc;
    }

    private ReadinessRating SimulateRatingWith(PestoRules rules, HullState hull, bool clearInProgress, bool clearAwaitingParts, bool restorePort)
    {
        // Save temporary state
        var savedStatuses = Casreps.Select(c => c.Status).ToList();
        float svFit = PersonnelFit01, svFill = PersonnelFill01, svCosal = CosalAvailability01, svEng = EngineeringSpares01, svElec = ElectronicsSpares01, svDc = DcConsumables01;

        for (int i = 0; i < Casreps.Count; i++)
        {
            var c = Casreps[i];
            if (!c.IsOpen) continue;
            if (clearInProgress && c.Status == CasrepRepairStatus.RepairInProgress) c.Status = CasrepRepairStatus.Restored;
            else if (clearAwaitingParts && c.Status == CasrepRepairStatus.AwaitingParts) c.Status = CasrepRepairStatus.Restored;
            else if (restorePort && c.Status is CasrepRepairStatus.PortRequired or CasrepRepairStatus.Deferred) c.Status = CasrepRepairStatus.Restored;
        }
        if (restorePort)
        {
            PersonnelFit01 = 0.96f; PersonnelFill01 = 0.98f;
            CosalAvailability01 = 0.96f; EngineeringSpares01 = 0.96f; ElectronicsSpares01 = 0.96f; DcConsumables01 = 0.98f;
        }

        ComputeCoreScores(rules, hull, ignoredCasrep: null,
            out _, out _, out _, out _, out _,
            out var projected, out _, out _, out _, out _);

        // Restore original state
        for (int i = 0; i < Casreps.Count; i++) Casreps[i].Status = savedStatuses[i];
        PersonnelFit01 = svFit; PersonnelFill01 = svFill;
        CosalAvailability01 = svCosal; EngineeringSpares01 = svEng; ElectronicsSpares01 = svElec; DcConsumables01 = svDc;
        return projected;
    }

    /// <summary>Opens a new CASREP on this ship, re-evaluates readiness, and emits a tactical notification.</summary>
    public void AddCasrep(CasrepRecord rec, Ship ship = null, PestoRules rules = null)
    {
        if (rec == null) return;
        rules ??= PestoRules.Load();
        var before = OverallRating;
        Casreps.Add(rec);
        Evaluate(rules, ship?.Damage?.State);
        string detail = before != OverallRating
            ? $"Readiness changed: {before.Code()} → {OverallRating.Code()} · {rec.AreaReadinessDeltaText}"
            : $"{rec.AreaReadinessDeltaText} · {rec.TacticalEffectSummary}";
        PestoEvents.Raise(new PestoNotice(
            PestoNoticeKind.NewCasrep,
            ship,
            rec,
            $"{HullNumber} | {rec.Title}",
            detail,
            ReportTimeLabel));
    }

    public bool PrioritizeCasrep(string id)
    {
        var target = Casreps.FirstOrDefault(c => c.Id == id && c.IsOpen);
        if (target == null) return false;
        foreach (var c in Casreps) c.Prioritized = false;
        target.Prioritized = true;
        if (target.Status == CasrepRepairStatus.Deferred && target.PartsOnHand >= target.PartsRequired)
            target.Status = CasrepRepairStatus.RepairInProgress;
        return true;
    }

    public bool DeferCasrep(string id)
    {
        var target = Casreps.FirstOrDefault(c => c.Id == id && c.IsOpen);
        if (target == null || target.Status != CasrepRepairStatus.RepairInProgress) return false;
        target.Status = CasrepRepairStatus.Deferred;
        target.Prioritized = false;
        return true;
    }

    public bool ResumeCasrep(string id)
    {
        var target = Casreps.FirstOrDefault(c => c.Id == id && c.IsOpen);
        if (target == null || target.Status != CasrepRepairStatus.Deferred) return false;
        target.Status = target.PartsOnHand >= target.PartsRequired
            ? CasrepRepairStatus.RepairInProgress
            : CasrepRepairStatus.AwaitingParts;
        return true;
    }

    public bool RequisitionParts(string id, string sourceName)
    {
        var target = Casreps.FirstOrDefault(c => c.Id == id && c.IsOpen);
        if (target == null) return false;
        target.PartsRequisitioned = true;
        target.RequisitionSource = sourceName ?? "Theater Logistics";
        return true;
    }

    public bool DeliverPartsNow(string id, string sourceName, Ship ship = null, PestoRules rules = null)
    {
        var target = Casreps.FirstOrDefault(c => c.Id == id && c.IsOpen);
        if (target == null) return false;
        target.PartsOnHand = target.PartsRequired;
        target.PartsDeliveryProgress01 = 1f;
        target.PartsRequisitioned = false;
        target.RequisitionSource = sourceName ?? "";
        if (target.Status == CasrepRepairStatus.AwaitingParts)
            target.Status = CasrepRepairStatus.RepairInProgress;
        Evaluate(rules ?? PestoRules.Load(), ship?.Damage?.State);
        PestoEvents.Raise(new PestoNotice(
            PestoNoticeKind.PartsDelivered,
            ship,
            target,
            $"{HullNumber} | Parts received ({target.Title})",
            $"Delivered via {sourceName}. Ship's force repair in progress.",
            ReportTimeLabel));
        return true;
    }

    /// <summary>Finds all friendly CLF replenishment ships and operational friendly Piers/Shipyards that can supply parts.</summary>
    public static List<PartsSourceOption> FindPartsSources(Ship ship, CasrepRecord casrep)
    {
        var results = new List<PartsSourceOption>();
        if (ship == null || !GodotObject.IsInstanceValid(ship)) return results;

        bool portOnly = casrep != null && casrep.Status == CasrepRepairStatus.PortRequired;
        Vector3 pos = ship.GlobalPosition;

        if (!portOnly)
        {
            foreach (var clf in ClfShip.All)
            {
                if (clf == null || !GodotObject.IsInstanceValid(clf) || clf.Ship == null || clf.Ship.Sunk || clf.Ship == ship) continue;
                if (clf.Ship.Side != ship.Side) continue;
                float distNm = pos.DistanceTo(clf.Ship.GlobalPosition) / 1852f;
                string kind = clf.Role == ClfRole.TakeDryCargo ? "CLF T-AKE (DRY CARGO)" : "CLF T-AO (OILER)";
                results.Add(new PartsSourceOption(clf.Ship.DisplayName, kind, distNm, clf, null, false));
            }
        }

        var reg = TheaterSiteRegistry.Current;
        if (reg != null)
        {
            foreach (var site in reg.Sites)
            {
                if (site == null || site.Side != ship.Side || site.Operational01 <= 0.25f) continue;
                string kindStr = site.Kind.ToString();
                bool isShipyard = kindStr.Equals("Shipyard", StringComparison.OrdinalIgnoreCase);
                bool isPier = kindStr.Equals("Pier", StringComparison.OrdinalIgnoreCase) || kindStr.Equals("Harbour", StringComparison.OrdinalIgnoreCase);
                if (!isShipyard && !isPier) continue;
                if (portOnly && !isShipyard) continue;
                var dockWorld = new Vector3(site.DockPos.X, 0f, site.DockPos.Y);
                float distNm = pos.DistanceTo(dockWorld) / 1852f;
                results.Add(new PartsSourceOption(site.Name, isShipyard ? "SHIPYARD" : "FRIENDLY PIER", distNm, null, site, isShipyard));
            }
        }

        return results.OrderBy(o => o.DistanceNm).ToList();
    }

    private static ulong StableHash(string s)
    {
        ulong h = 14695981039346656037UL;
        if (string.IsNullOrEmpty(s)) return h;
        foreach (char ch in s)
        {
            h ^= ch;
            h *= 1099511628211UL;
        }
        return h == 0 ? 1UL : h;
    }
}
