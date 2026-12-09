namespace NavalWargame.Ships.Readiness;

/// <summary>
/// A single shipboard Material Casualty Report (CASREP) linked to a concrete subsystem,
/// repair lifecycle state, gameplay degradation modifiers, and computed overall Mission Impact.
/// </summary>
public sealed class CasrepRecord
{
    public string Id = "000-001";
    public string Title = "";
    public string Symptom = "";
    public CasrepCategory Category = CasrepCategory.Cat2;
    public MissionArea PrimaryArea = MissionArea.Aw;
    public CasrepSubsystemKind Subsystem = CasrepSubsystemKind.ChilledWaterPlant;

    public string Origin = "Pre-existing material casualty";
    public string RepairCapability = "Ship's force";
    public string RequiredMaterial = "Replacement assembly";
    public int PartsRequired = 1;
    public int PartsOnHand = 1;
    public CasrepRepairStatus Status = CasrepRepairStatus.RepairInProgress;
    public float RepairProgress01;
    public float EstRestorationHours = 6f;
    public bool Prioritized;
    public bool PartsRequisitioned;
    public string RequisitionSource = "";
    public float PartsDeliveryProgress01;

    /// <summary>Direct hardware capability reduction (0-1) applied to <see cref="PrimaryArea"/>.</summary>
    public float AreaCapabilityPenalty01 = 0.20f;
    /// <summary>Direct Equipment pillar score penalty (0-1) while open.</summary>
    public float EquipmentScorePenalty01 = 0.14f;

    // ---- Concrete tactical / engineering degradation modifiers (neutral = 1.0f / false)
    public float RadarPowerCap = 1f;
    public float VlsCadenceMult = 1f;
    public float ChilledWaterCap = 1f;
    public float SpeedCap = 1f;
    public float SonarRangeMult = 1f;
    public float EsmEfficiencyMult = 1f;
    public float GunSpreadMult = 1f;
    public bool FlightDeckLocked;

    /// <summary>Concrete operational effect of this specific fault (e.g. "Illumination channels 2 -> 1").</summary>
    public string TacticalEffectSummary = "";

    // ---- Dynamically computed overall mission impact (updated by PestoState.Evaluate)
    /// <summary>Overall ship C-rating delta caused by this CASREP (e.g. "C2 -> C3" or "No overall drop").</summary>
    public string OverallRatingDeltaText = "";
    /// <summary>Affected mission area effective readiness drop (e.g. "AW 92% -> 66% (-26%)").</summary>
    public string AreaReadinessDeltaText = "";
    /// <summary>Combined one-line Mission Impact readout for CASREP lists and detail panes.</summary>
    public string MissionImpactSummary = "";

    public bool IsOpen => Status != CasrepRepairStatus.Restored;

    public CasrepRecord Clone() => (CasrepRecord)MemberwiseClone();
}
