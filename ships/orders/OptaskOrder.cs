using Godot;
using NavalWargame.Ships.Logistics;

namespace NavalWargame.Ships.Orders;

/// <summary>Standing Composite Warfare Commander (CWC) OPTASK mission kinds.</summary>
public enum OptaskMissionKind
{
    /// <summary>Pace a patrol line between two endpoints and engage confirmed hostile tracks within weapons range.</summary>
    BarrierPatrol,
    /// <summary>Patrol an ASW prosecution box, slowing below cavitation speed when prosecuting passive sonar contacts.</summary>
    AswProsecutionBox,
    /// <summary>Maintain a protective screen around a CLF oiler/ammo ship, matching its transit and UNREP speed.</summary>
    EscortClf,
    /// <summary>Fuel-optimal cruise transit to a staging coordinate or friendly pier.</summary>
    TransitAndStage,
}

/// <summary>
/// Delegated CWC standing mission order executed autonomously by <see cref="OptaskExecutor"/>
/// under Command by Negation (paused immediately on any manual commander override).
/// </summary>
public class OptaskOrder
{
    public OptaskMissionKind Kind { get; init; }
    public string Label { get; init; } = "";

    // BarrierPatrol
    public Vector3 PointA { get; init; }
    public Vector3 PointB { get; init; }
    public bool EngageHostile { get; init; } = true;
    public float EngageRangeM { get; init; } = 60000f;

    // AswProsecutionBox
    public Rect2 Bounds { get; init; }

    // EscortClf
    public ClfShip ClfTarget { get; init; }
    public float ScreenRadiusM { get; init; } = 900f;
    public float ScreenBearingDeg { get; init; } = 45f;

    // TransitAndStage
    public Vector3 Destination { get; init; }

    // Shared ordered speed (kn; 0 = fuel-optimal cruise)
    public float SpeedKn { get; init; } = 15f;

    public static OptaskOrder BarrierPatrol(
        Vector3 pointA,
        Vector3 pointB,
        float speedKn = 15f,
        bool engageHostile = true,
        float engageRangeM = 60000f,
        string label = null) => new()
        {
            Kind = OptaskMissionKind.BarrierPatrol,
            Label = label ?? "BARRIER PATROL",
            PointA = pointA with { Y = 0f },
            PointB = pointB with { Y = 0f },
            SpeedKn = Mathf.Max(speedKn, 2f),
            EngageHostile = engageHostile,
            EngageRangeM = Mathf.Max(engageRangeM, 1000f),
        };

    public static OptaskOrder AswProsecutionBox(
        Rect2 bounds,
        float searchSpeedKn = 10f,
        string label = null) => new()
        {
            Kind = OptaskMissionKind.AswProsecutionBox,
            Label = label ?? "ASW PROSECUTION BOX",
            Bounds = bounds,
            SpeedKn = Mathf.Max(searchSpeedKn, 2f),
        };

    public static OptaskOrder EscortClf(
        ClfShip clfShip,
        float screenRadiusM = 900f,
        float screenBearingDeg = 45f,
        string label = null) => new()
        {
            Kind = OptaskMissionKind.EscortClf,
            Label = label ?? $"ESCORT {clfShip?.Ship?.Name ?? "CLF"}",
            ClfTarget = clfShip,
            ScreenRadiusM = Mathf.Max(screenRadiusM, 250f),
            ScreenBearingDeg = Mathf.PosMod(screenBearingDeg, 360f),
            SpeedKn = 15f,
        };

    public static OptaskOrder TransitAndStage(
        Vector3 destination,
        float cruiseSpeedKn = 0f,
        string label = null) => new()
        {
            Kind = OptaskMissionKind.TransitAndStage,
            Label = label ?? "TRANSIT & STAGE",
            Destination = destination with { Y = 0f },
            SpeedKn = Mathf.Max(cruiseSpeedKn, 0f),
        };
}
