using Godot;
using NavalWargame.Weapons.Damage.Rules;

namespace NavalWargame.Weapons;

/// <summary>
/// Thresholds the Fire Mission Planner uses to warn about a planned missile route (turn overshoot, short final leg,
/// land crossings, passing close to friendly ships, fuel). File: `res://weapons/route_rules.tres` (Tuning screen, F1).
/// These only change the warnings shown to the player; the missile itself flies by its own settings.
/// </summary>
[GlobalClass]
public partial class RouteRules : Resource, IReadout
{
    public const string Path = "res://weapons/route_rules.tres";

    /// <summary>Name shown on the Tuning screen.</summary>
    [Export] public string DisplayName = "Missile route warnings";

    [ExportGroup("Missile flight assumed")]
    /// <summary>Cruise speed (m/s) assumed for route timing, intercept prediction and turn radius. Matches the
    /// missile's 290 m/s cruise. Estimate.</summary>
    [Export] public float PlanningSpeed = 290f;
    /// <summary>Sideways acceleration (g) assumed for cruise turns at waypoints; matches the missile's cruise G cap (8 g).
    /// Turn radius = speed² / (g × 9.81). Estimate.</summary>
    [Export(PropertyHint.Range, "1,15,0.1")] public float CruiseTurnG = 8f;

    [ExportGroup("Turn warnings")]
    /// <summary>A waypoint turn sharper than this (deg) is always flagged as an overshoot. Placeholder.</summary>
    [Export(PropertyHint.Range, "30,179,1")] public float SharpTurnAngle = 130f;
    /// <summary>Share of each neighbouring leg (0-1) the turn may use before it is flagged as overshooting. Placeholder.</summary>
    [Export(PropertyHint.Range, "0.1,1,0.01")] public float TurnRoomShare = 0.92f;
    /// <summary>Legs shorter than this (m) are flagged as waypoints placed too close together. Placeholder.</summary>
    [Export] public float MinLegLength = 50f;
    /// <summary>Shortest straight run (m) from the last waypoint to the target for the turn to finish and the seeker to
    /// lock. Placeholder.</summary>
    [Export] public float MinFinalLeg = 1200f;

    [ExportGroup("Hazard warnings")]
    /// <summary>A leg passing within this distance (m) of a friendly ship is flagged (blue-on-blue risk). Placeholder.</summary>
    [Export] public float FriendlyClearance = 350f;
    /// <summary>Land higher than this (m) under a leg is flagged as a terrain impact (cruise altitude is 8 m). Placeholder.</summary>
    [Export] public float TerrainHeight = 6.5f;
    /// <summary>Spacing (m) between land-height samples along each leg. Smaller catches thinner islands but costs more.
    /// Placeholder.</summary>
    [Export] public float TerrainSampleSpacing = 150f;

    [ExportGroup("Air launch")]
    /// <summary>Effective average glide-slope angle (deg) used to estimate horizontal distance needed for an
    /// air-launched missile to descend and flare to sea-skimming altitude. Estimate.</summary>
    [Export(PropertyHint.Range, "3,30,0.5")] public float AirDescentEffectiveAngle = 11.5f;
    /// <summary>Extra horizontal run (m) for free-fall separation and sea-skim flare pullout after air drop. Estimate.</summary>
    [Export(PropertyHint.Range, "0,3000,50")] public float AirDescentFlareMargin = 600f;

    private static RouteRules _loaded;

    public static RouteRules Load()
    {
        if (_loaded != null) return _loaded;
        _loaded = ResourceLoader.Exists(Path) ? ResourceLoader.Load(Path) as RouteRules : null;
        return _loaded ??= new RouteRules();
    }

    public float CruiseTurnRadius => PlanningSpeed * PlanningSpeed / (Mathf.Max(CruiseTurnG, 0.1f) * Missile.G);

    /// <summary>Horizontal distance (m) an air-launched missile needs to descend from <paramref name="releaseAlt"/>
    /// and flare to sea-skimming altitude.</summary>
    public float MinAirDescentRun(float releaseAlt, NsmSettings ws)
    {
        float dropH = Mathf.Max(releaseAlt - 8f, 0f);
        if (dropH < 20f) return 0f;
        float dropRun = ws != null ? ws.AirDropTime * 190f : 170f;
        float tanA = Mathf.Tan(Mathf.DegToRad(Mathf.Clamp(AirDescentEffectiveAngle, 2f, 45f)));
        return dropRun + dropH / tanA + AirDescentFlareMargin;
    }

    /// <summary>Recommended minimum total route distance (m) for an air-launched missile to reach sea-skim and complete
    /// a clean terminal seeker run.</summary>
    public float MinAirLaunchRange(float releaseAlt, NsmSettings ws)
    {
        float descent = MinAirDescentRun(releaseAlt, ws);
        return descent > 0f ? descent + MinFinalLeg : 0f;
    }

    public string Readout() =>
        $"Cruise turn radius {CruiseTurnRadius:0} m at {PlanningSpeed:0} m/s and {CruiseTurnG:0.#} g: a 90° turn needs " +
        $"{CruiseTurnRadius:0} m of each leg.\nFinal leg ≥ {MinFinalLeg:0} m; friendly clearance {FriendlyClearance:0} m; " +
        $"land above {TerrainHeight:0.#} m every {TerrainSampleSpacing:0} m.\n" +
        $"Air drop from 850 m needs ≥ {MinAirDescentRun(850f, null) / 1000f:0.1} km to sea-skim ({MinAirLaunchRange(850f, null) / 1000f:0.1} km recommended).";
}
