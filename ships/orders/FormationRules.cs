using Godot;
using NavalWargame.Weapons.Damage.Rules;

namespace NavalWargame.Ships.Orders;

/// <summary>
/// Station-keeping, formation spacing, and inter-ship collision avoidance parameters.
/// File: `res://ships/orders/formation_rules.tres` (Tuning screen, F1).
/// </summary>
[GlobalClass]
public partial class FormationRules : Resource, IReadout
{
    public const string Path = "res://ships/orders/formation_rules.tres";

    /// <summary>Name shown on the Tuning screen.</summary>
    [Export] public string DisplayName = "Formation & collision avoidance";

    [ExportGroup("Station keeping")]
    /// <summary>Default spacing (m) between ships in preset formations. Placeholder.</summary>
    [Export(PropertyHint.Range, "150,2000,25")] public float DefaultSpacing = 450f;
    /// <summary>Distance (m) from assigned station within which a ship matches formation course and speed cleanly. Placeholder.</summary>
    [Export(PropertyHint.Range, "15,250,5")] public float StationLockRadius = 55f;
    /// <summary>Look-ahead lead time (s) for steering into a moving formation station. Placeholder.</summary>
    [Export(PropertyHint.Range, "2,40,1")] public float StationLeadTime = 14f;
    /// <summary>Speed adjustment (m/s per metre of station error) when speeding up or slowing down to reach station. Placeholder.</summary>
    [Export(PropertyHint.Range, "0.002,0.08,0.002")] public float CatchUpGain = 0.018f;
    /// <summary>Minimum share of formation speed (0-1) a ship drops to when letting its station catch up from behind. Placeholder.</summary>
    [Export(PropertyHint.Range, "0.0,0.8,0.05")] public float MinSlowdownShare = 0.25f;
    /// <summary>Turn rate (deg/s) of the virtual formation anchor when wheeling toward a move waypoint. Placeholder.</summary>
    [Export(PropertyHint.Range, "1,20,0.5")] public float AnchorTurnRate = 6f;

    [ExportGroup("Collision avoidance")]
    /// <summary>Seconds between staggered collision-risk checks per ship (avoids checking every frame or all at once). Placeholder.</summary>
    [Export(PropertyHint.Range, "0.1,3.0,0.05")] public float AvoidanceCheckInterval = 0.65f;
    /// <summary>Minimum safe separation distance (m) between ship centres before avoidance engages. Placeholder.</summary>
    [Export(PropertyHint.Range, "100,800,10")] public float AvoidanceRadius = 260f;
    /// <summary>CPA look-ahead window (s) used to predict converging intended paths early. Placeholder.</summary>
    [Export(PropertyHint.Range, "5,45,1")] public float AvoidanceLookahead = 22f;
    /// <summary>Gentle speed share (0-1) a yielding ship slows down to while letting a crossing ship pass cleanly. Placeholder.</summary>
    [Export(PropertyHint.Range, "0.1,0.9,0.05")] public float AvoidanceSpeedYield = 0.45f;
    /// <summary>Maximum gentle heading deflection (deg) applied as secondary avoidance if very close. Placeholder.</summary>
    [Export(PropertyHint.Range, "0,60,1")] public float AvoidanceMaxTurnDeg = 22f;
    /// <summary>Distance ahead of the bow (m) at which a ship slows down to yield right-of-way. Placeholder.</summary>
    [Export(PropertyHint.Range, "80,600,10")] public float YieldDistance = 260f;

    private static FormationRules _loaded;

    public static FormationRules Load()
    {
        if (_loaded != null) return _loaded;
        _loaded = ResourceLoader.Exists(Path) ? ResourceLoader.Load(Path) as FormationRules : null;
        return _loaded ??= new FormationRules();
    }

    public string Readout() =>
        $"Default spacing {DefaultSpacing:0} m · Station lock {StationLockRadius:0} m · Avoidance clearance {AvoidanceRadius:0} m ({AvoidanceLookahead:0} s CPA, max {AvoidanceMaxTurnDeg:0}° turn).";
}
