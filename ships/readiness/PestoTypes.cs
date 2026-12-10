namespace NavalWargame.Ships.Readiness;

public enum PestoPillar
{
    Personnel = 0,
    Equipment = 1,
    Supply = 2,
    Training = 3,
    Ordnance = 4,
}

public enum ReadinessRating
{
    NotApplicable = 0,
    C1 = 1,
    C2 = 2,
    C3 = 3,
    C4 = 4,
}

public enum MissionArea
{
    Aw = 0,
    Suw = 1,
    Usw = 2,
    Ew = 3,
    MobD = 4,
    MobE = 5,
    MobN = 6,
    Aviation = 7,
}

public enum CasrepCategory
{
    Cat2 = 2,
    Cat3 = 3,
    Cat4 = 4,
}

public enum CasrepRepairStatus
{
    RepairInProgress = 0,
    AwaitingParts = 1,
    Deferred = 2,
    PortRequired = 3,
    Restored = 4,
}

public enum CasrepSubsystemKind
{
    FireControlIlluminator = 0,
    PrimaryRadarArray = 1,
    ChilledWaterPlant = 2,
    PropulsionTurbine = 3,
    BowSonarDome = 4,
    CiwsMount = 5,
    EsmSuite = 6,
    FlightDeckSuppression = 7,
    VlsModuleFault = 8,
    CargoHandlingGear = 9,
}

/// <summary>
/// Three-layer readiness snapshot for one warfare mission area:
/// <list type="bullet">
///   <item><see cref="TrainingProficiency01"/> — what the crew knows how to do (independent of hardware).</item>
///   <item><see cref="CurrentCapability01"/> — what the ship is materially capable of doing right now.</item>
///   <item><see cref="EffectiveReadiness01"/> — how well the ship can perform this mission under present conditions.</item>
/// </list>
/// </summary>
public sealed class MissionAreaReadiness
{
    public MissionArea Area;
    public bool Applicable = true;
    public float TrainingProficiency01 = 1f;
    public float PersonnelFactor01 = 1f;
    public float EquipmentCapability01 = 1f;
    public float OrdnanceFactor01 = 1f;
    public bool UsesOrdnance;
    public float CurrentCapability01 = 1f;
    public float EffectiveReadiness01 = 1f;
    public ReadinessRating Rating = ReadinessRating.C1;
    public string PrimaryLimitingFactor = "None";
    public string CertificationStatus = "CERTIFIED";
}

/// <summary>One recorded point on a ship's deployment readiness history timeline.</summary>
public sealed class ReadinessHistoryPoint
{
    public float Day = 1f;
    public ReadinessRating Rating = ReadinessRating.C1;
    public string Summary = "Deployment baseline";
}

/// <summary>Projected readiness outcomes across active repairs, parts deliveries, and port availability.</summary>
public sealed class ReadinessForecast
{
    public ReadinessRating CurrentRating = ReadinessRating.C1;
    public ReadinessRating AfterActiveRepairs = ReadinessRating.C1;
    public float HoursToActiveRepairs;
    public ReadinessRating AfterPartsAndRepairs = ReadinessRating.C1;
    public ReadinessRating AfterPortAvailability = ReadinessRating.C1;
    public string Summary = "";
}

public static class PestoLabels
{
    public static readonly MissionArea[] AllAreas =
    {
        MissionArea.Aw,
        MissionArea.Suw,
        MissionArea.Usw,
        MissionArea.Ew,
        MissionArea.MobD,
        MissionArea.MobE,
        MissionArea.MobN,
        MissionArea.Aviation,
    };

    public static readonly PestoPillar[] AllPillars =
    {
        PestoPillar.Personnel,
        PestoPillar.Equipment,
        PestoPillar.Supply,
        PestoPillar.Training,
        PestoPillar.Ordnance,
    };

    public static string Letter(this PestoPillar p) => p switch
    {
        PestoPillar.Personnel => "P",
        PestoPillar.Equipment => "E",
        PestoPillar.Supply => "S",
        PestoPillar.Training => "T",
        PestoPillar.Ordnance => "O",
        _ => "?",
    };

    public static string DisplayName(this PestoPillar p) => p switch
    {
        PestoPillar.Personnel => "PERSONNEL",
        PestoPillar.Equipment => "EQUIPMENT",
        PestoPillar.Supply => "SUPPLY",
        PestoPillar.Training => "TRAINING",
        PestoPillar.Ordnance => "ORDNANCE",
        _ => "UNKNOWN",
    };

    public static string Code(this ReadinessRating r) => r switch
    {
        ReadinessRating.C1 => "C1",
        ReadinessRating.C2 => "C2",
        ReadinessRating.C3 => "C3",
        ReadinessRating.C4 => "C4",
        _ => "N/A",
    };

    public static string Descriptor(this ReadinessRating r) => r switch
    {
        ReadinessRating.C1 => "FULL MISSION READINESS",
        ReadinessRating.C2 => "SUBSTANTIAL MISSION READINESS",
        ReadinessRating.C3 => "LIMITED MISSION READINESS",
        ReadinessRating.C4 => "SEVERE READINESS LIMITATION",
        _ => "NOT APPLICABLE",
    };

    public static string ShortDescriptor(this ReadinessRating r) => r switch
    {
        ReadinessRating.C1 => "FULL READINESS",
        ReadinessRating.C2 => "SUBSTANTIAL",
        ReadinessRating.C3 => "LIMITED READINESS",
        ReadinessRating.C4 => "SEVERE LIMITATION",
        _ => "N/A",
    };

    public static string Code(this MissionArea area) => area switch
    {
        MissionArea.Aw => "AW",
        MissionArea.Suw => "SUW",
        MissionArea.Usw => "USW",
        MissionArea.Ew => "EW",
        MissionArea.MobD => "MOB-D",
        MissionArea.MobE => "MOB-E",
        MissionArea.MobN => "MOB-N",
        MissionArea.Aviation => "AVIATION",
        _ => "N/A",
    };

    public static string DisplayName(this MissionArea area) => area switch
    {
        MissionArea.Aw => "Air Warfare",
        MissionArea.Suw => "Surface Warfare",
        MissionArea.Usw => "Undersea Warfare",
        MissionArea.Ew => "Electronic Warfare",
        MissionArea.MobD => "Mobility — Damage Control",
        MissionArea.MobE => "Mobility — Engineering",
        MissionArea.MobN => "Mobility — Navigation",
        MissionArea.Aviation => "Aviation / Flight Deck",
        _ => "Unknown",
    };

    public static string Code(this CasrepCategory cat) => cat switch
    {
        CasrepCategory.Cat4 => "CAT 4",
        CasrepCategory.Cat3 => "CAT 3",
        _ => "CAT 2",
    };

    public static string Label(this CasrepRepairStatus st) => st switch
    {
        CasrepRepairStatus.RepairInProgress => "REPAIR IN PROGRESS",
        CasrepRepairStatus.AwaitingParts => "AWAITING PARTS",
        CasrepRepairStatus.Deferred => "DEFERRED",
        CasrepRepairStatus.PortRequired => "PORT REQUIRED",
        CasrepRepairStatus.Restored => "RESTORED",
        _ => "UNKNOWN",
    };
}
