using Godot;
using NavalWargame.Weapons.Damage.Rules;

namespace NavalWargame.Ships.Orders;

/// <summary>
/// How ships carry out RTS orders: right-click move orders and Combat Patrol Boxes (P key). File:
/// `res://ships/orders/rts_order_rules.tres` (Tuning screen, F1). Aircraft have their own per-class numbers in their
/// aircraft settings file (a P-8 needs far more room than a destroyer).
/// </summary>
[GlobalClass]
public partial class RtsOrderRules : Resource, IReadout
{
    public const string Path = "res://ships/orders/rts_order_rules.tres";

    /// <summary>Name shown on the Tuning screen.</summary>
    [Export] public string DisplayName = "Ship orders · Move & patrol";

    [ExportGroup("Move orders")]
    /// <summary>Speed ordered for a move when the ship is stopped or slower than 4 m/s (m/s). 11 m/s ≈ 21 kn. Placeholder.</summary>
    [Export] public float TransitSpeed = 11f;
    /// <summary>Distance (m) from the destination at which the ship counts as arrived. Placeholder.</summary>
    [Export] public float ArrivalRadius = 220f;
    /// <summary>Stop on arrival (off: keep the current speed and heading past the destination).</summary>
    [Export] public bool StopOnArrival = true;

    [ExportGroup("Patrol boxes")]
    /// <summary>Speed ordered for a patrol when the ship is stopped or slower than 4 m/s (m/s). 10 m/s ≈ 19 kn. Placeholder.</summary>
    [Export] public float PatrolSpeed = 10f;
    /// <summary>Smallest patrol box side (m); smaller boxes are grown to this. Placeholder.</summary>
    [Export] public float MinPatrolBoxSize = 1200f;
    /// <summary>How far inside the drawn box edges (m) the patrol corners sit (capped at 15% of each side). Placeholder.</summary>
    [Export] public float PatrolCornerInset = 250f;
    /// <summary>Distance (m) at which a patrol corner counts as reached and the ship turns for the next. Placeholder.</summary>
    [Export] public float PatrolCornerRadius = 350f;

    [ExportGroup("Ships without a mobility file")]
    /// <summary>Turn rate (deg/s) used to steer onto an order for ships that have no mobility file (no turning
    /// circle of their own). Placeholder.</summary>
    [Export(PropertyHint.Range, "0.5,60,0.5")] public float FallbackTurnRate = 12f;

    private static RtsOrderRules _loaded;

    public static RtsOrderRules Load()
    {
        if (_loaded != null) return _loaded;
        _loaded = ResourceLoader.Exists(Path) ? ResourceLoader.Load(Path) as RtsOrderRules : null;
        return _loaded ??= new RtsOrderRules();
    }

    public string Readout() =>
        $"Move: {TransitSpeed * 1.94384f:0} kn, arrive within {ArrivalRadius:0} m{(StopOnArrival ? " then stop" : "")}.\n" +
        $"Patrol: {PatrolSpeed * 1.94384f:0} kn, box ≥ {MinPatrolBoxSize / 1000f:0.#} km, corners {PatrolCornerInset:0} m inside, " +
        $"reached at {PatrolCornerRadius:0} m.";
}
