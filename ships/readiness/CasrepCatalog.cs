using System;
using System.Collections.Generic;
using Godot;

namespace NavalWargame.Ships.Readiness;

/// <summary>
/// Catalog of realistic naval Material Casualty Reports (CASREPs) mapped to ship classes,
/// warfare mission areas, concrete subsystem degradations, and repair requirements.
/// </summary>
public static class CasrepCatalog
{
    public static CasrepRecord Create(CasrepSubsystemKind kind, string id, bool partsAvailable)
    {
        CasrepRecord rec = kind switch
        {
            CasrepSubsystemKind.FireControlIlluminator => new CasrepRecord
            {
                Id = id,
                Title = "Fire-control illuminator",
                Symptom = "Unavailable / partial system redundancy lost",
                Category = CasrepCategory.Cat3,
                PrimaryArea = MissionArea.Aw,
                Subsystem = kind,
                RepairCapability = "Ship's force",
                RequiredMaterial = "Transmitter waveguide assembly",
                PartsRequired = 1,
                AreaCapabilityPenalty01 = 0.28f,
                EquipmentScorePenalty01 = 0.22f,
                VlsCadenceMult = 0.78f,
                TacticalEffectSummary = "Illuminator redundancy lost; SAM engagement cadence -22%",
                EstRestorationHours = 10f,
            },
            CasrepSubsystemKind.PrimaryRadarArray => new CasrepRecord
            {
                Id = id,
                Title = "Primary air-search radar face",
                Symptom = "Reduced transmit power / intermittent cooling fault",
                Category = CasrepCategory.Cat3,
                PrimaryArea = MissionArea.Aw,
                Subsystem = kind,
                RepairCapability = "Ship's force",
                RequiredMaterial = "Phase-shifter driver module",
                PartsRequired = 1,
                AreaCapabilityPenalty01 = 0.26f,
                EquipmentScorePenalty01 = 0.22f,
                RadarPowerCap = 0.72f,
                TacticalEffectSummary = "Primary radar output capped at 72% (reduced detection range)",
                EstRestorationHours = 12f,
            },
            CasrepSubsystemKind.ChilledWaterPlant => new CasrepRecord
            {
                Id = id,
                Title = "Chilled-water plant No. 3",
                Symptom = "Reduced cooling capacity under combat load",
                Category = CasrepCategory.Cat2,
                PrimaryArea = MissionArea.MobE,
                Subsystem = kind,
                RepairCapability = "Ship's force",
                RequiredMaterial = "Compressor seal kit",
                PartsRequired = 1,
                AreaCapabilityPenalty01 = 0.16f,
                EquipmentScorePenalty01 = 0.12f,
                ChilledWaterCap = 0.76f,
                TacticalEffectSummary = "Chilled-water capacity capped at 76%; tighter combat load-shed margin",
                EstRestorationHours = 6f,
            },
            CasrepSubsystemKind.PropulsionTurbine => new CasrepRecord
            {
                Id = id,
                Title = "Propulsion gas turbine / auxiliary fault",
                Symptom = "Max shaft power limited pending inspection",
                Category = CasrepCategory.Cat3,
                PrimaryArea = MissionArea.MobE,
                Subsystem = kind,
                RepairCapability = "Ship's force",
                RequiredMaterial = "Fuel control actuator",
                PartsRequired = 1,
                AreaCapabilityPenalty01 = 0.24f,
                EquipmentScorePenalty01 = 0.20f,
                SpeedCap = 0.82f,
                TacticalEffectSummary = "Sustained top speed capped at 82% of flank",
                EstRestorationHours = 14f,
            },
            CasrepSubsystemKind.BowSonarDome => new CasrepRecord
            {
                Id = id,
                Title = "Bow sonar transducer / array fault",
                Symptom = "Elevated self-noise floor and degraded passive bearing",
                Category = CasrepCategory.Cat3,
                PrimaryArea = MissionArea.Usw,
                Subsystem = kind,
                RepairCapability = "Tender / Shipyard",
                RequiredMaterial = "Hydrophone stave module",
                PartsRequired = 1,
                AreaCapabilityPenalty01 = 0.30f,
                EquipmentScorePenalty01 = 0.20f,
                SonarRangeMult = 0.74f,
                TacticalEffectSummary = "Sonar detection/classification effectiveness reduced by 26%",
                EstRestorationHours = 24f,
            },
            CasrepSubsystemKind.CiwsMount => new CasrepRecord
            {
                Id = id,
                Title = "Close-in weapon mount tracking fault",
                Symptom = "Degraded slew rate and local fire-control alignment",
                Category = CasrepCategory.Cat2,
                PrimaryArea = MissionArea.Aw,
                Subsystem = kind,
                RepairCapability = "Ship's force",
                RequiredMaterial = "Servo amplifier card",
                PartsRequired = 1,
                AreaCapabilityPenalty01 = 0.14f,
                EquipmentScorePenalty01 = 0.11f,
                VlsCadenceMult = 0.92f,
                GunSpreadMult = 1.15f,
                TacticalEffectSummary = "Point-defence reaction degraded; local gun dispersion +15%",
                EstRestorationHours = 5f,
            },
            CasrepSubsystemKind.EsmSuite => new CasrepRecord
            {
                Id = id,
                Title = "ESM equipment fault",
                Symptom = "Intermittent emitter classification and bearing drift",
                Category = CasrepCategory.Cat2,
                PrimaryArea = MissionArea.Ew,
                Subsystem = kind,
                RepairCapability = "Ship's force",
                RequiredMaterial = "RF receiver board",
                PartsRequired = 1,
                AreaCapabilityPenalty01 = 0.18f,
                EquipmentScorePenalty01 = 0.12f,
                EsmEfficiencyMult = 0.78f,
                TacticalEffectSummary = "ESM emitter detection & classification efficiency -22%",
                EstRestorationHours = 6f,
            },
            CasrepSubsystemKind.FlightDeckSuppression => new CasrepRecord
            {
                Id = id,
                Title = "Flight deck suppression system",
                Symptom = "AFFF foam manifold pressure below safety minimum",
                Category = CasrepCategory.Cat4,
                PrimaryArea = MissionArea.Aviation,
                Subsystem = kind,
                RepairCapability = "Tender / Shipyard",
                RequiredMaterial = "High-capacity proportioner valve",
                PartsRequired = 1,
                AreaCapabilityPenalty01 = 0.75f,
                EquipmentScorePenalty01 = 0.40f,
                FlightDeckLocked = true,
                TacticalEffectSummary = "Flight operations suspended until suppression restored",
                EstRestorationHours = 36f,
            },
            CasrepSubsystemKind.VlsModuleFault => new CasrepRecord
            {
                Id = id,
                Title = "VLS cell controller fault",
                Symptom = "Launch sequencer latency and cell lockouts",
                Category = CasrepCategory.Cat3,
                PrimaryArea = MissionArea.Suw,
                Subsystem = kind,
                RepairCapability = "Ship's force",
                RequiredMaterial = "Launch control processor",
                PartsRequired = 1,
                AreaCapabilityPenalty01 = 0.22f,
                EquipmentScorePenalty01 = 0.18f,
                VlsCadenceMult = 0.80f,
                TacticalEffectSummary = "VLS salvo launch cadence reduced by 20%",
                EstRestorationHours = 9f,
            },
            _ => new CasrepRecord
            {
                Id = id,
                Title = "Cargo / UNREP handling equipment",
                Symptom = "Transfer winch hydraulic pressure degraded",
                Category = CasrepCategory.Cat2,
                PrimaryArea = MissionArea.MobN,
                Subsystem = CasrepSubsystemKind.CargoHandlingGear,
                RepairCapability = "Ship's force",
                RequiredMaterial = "Hydraulic manifold seal",
                PartsRequired = 1,
                AreaCapabilityPenalty01 = 0.16f,
                EquipmentScorePenalty01 = 0.14f,
                TacticalEffectSummary = "Underway replenishment throughput degraded",
                EstRestorationHours = 8f,
            },
        };

        if (rec.RepairCapability.Contains("Shipyard", StringComparison.OrdinalIgnoreCase))
        {
            rec.PartsOnHand = 0;
            rec.Status = CasrepRepairStatus.PortRequired;
        }
        else if (partsAvailable)
        {
            rec.PartsOnHand = rec.PartsRequired;
            rec.Status = CasrepRepairStatus.RepairInProgress;
        }
        else
        {
            rec.PartsOnHand = 0;
            rec.Status = CasrepRepairStatus.AwaitingParts;
        }

        return rec;
    }

    /// <summary>Returns the realistic pool of CASREP subsystems eligible for a ship's mission profile.</summary>
    public static List<CasrepSubsystemKind> EligibleSubsystems(PestoShipArchetype archetype)
    {
        return archetype switch
        {
            PestoShipArchetype.Submarine => new List<CasrepSubsystemKind>
            {
                CasrepSubsystemKind.BowSonarDome,
                CasrepSubsystemKind.PropulsionTurbine,
                CasrepSubsystemKind.ChilledWaterPlant,
                CasrepSubsystemKind.EsmSuite,
            },
            PestoShipArchetype.Auxiliary => new List<CasrepSubsystemKind>
            {
                CasrepSubsystemKind.CargoHandlingGear,
                CasrepSubsystemKind.PropulsionTurbine,
                CasrepSubsystemKind.ChilledWaterPlant,
            },
            PestoShipArchetype.Amphibious => new List<CasrepSubsystemKind>
            {
                CasrepSubsystemKind.FlightDeckSuppression,
                CasrepSubsystemKind.ChilledWaterPlant,
                CasrepSubsystemKind.PropulsionTurbine,
                CasrepSubsystemKind.PrimaryRadarArray,
                CasrepSubsystemKind.CiwsMount,
                CasrepSubsystemKind.EsmSuite,
            },
            PestoShipArchetype.LightCombatant => new List<CasrepSubsystemKind>
            {
                CasrepSubsystemKind.PropulsionTurbine,
                CasrepSubsystemKind.ChilledWaterPlant,
                CasrepSubsystemKind.PrimaryRadarArray,
                CasrepSubsystemKind.CiwsMount,
                CasrepSubsystemKind.EsmSuite,
                CasrepSubsystemKind.BowSonarDome,
            },
            _ => new List<CasrepSubsystemKind>
            {
                CasrepSubsystemKind.FireControlIlluminator,
                CasrepSubsystemKind.PrimaryRadarArray,
                CasrepSubsystemKind.ChilledWaterPlant,
                CasrepSubsystemKind.PropulsionTurbine,
                CasrepSubsystemKind.BowSonarDome,
                CasrepSubsystemKind.CiwsMount,
                CasrepSubsystemKind.EsmSuite,
                CasrepSubsystemKind.VlsModuleFault,
            },
        };
    }
}

public enum PestoShipArchetype
{
    MajorSurfaceCombatant, // DDG, CG, FFG
    LightCombatant,        // LCS, Corvette
    Amphibious,            // LHA, LPD
    Submarine,             // SSN
    Auxiliary,             // T-AO, T-AKE, Cargo
}
