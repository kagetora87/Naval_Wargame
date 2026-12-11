using System.Collections.Generic;
using Godot;

namespace NavalWargame.Ships.Planing;

/// <summary>
/// How a small planing craft (jet ski / personal watercraft first) sits on the water and what wake and spray it makes.
/// Numbers from docs/specs/irgcn_jetski_design_spec.md; most are estimates from photos and video, not measurements.
/// File: `res://ships/planing/&lt;class&gt;_planing.tres`, read live by <see cref="PlaningCraft"/>, <see cref="PlaningSpray"/>
/// and the fine wake layer of <see cref="WakeSystem"/>.
/// </summary>
[GlobalClass]
public partial class PlaningSettings : Resource
{
    public const float Knot = 0.514444f;

    /// <summary>Name shown on the Tuning screen.</summary>
    [Export] public string DisplayName = "Planing craft";

    [ExportGroup("Running attitude")]
    /// <summary>Bow-up trim at displacement speeds (deg). Estimate.</summary>
    [Export] public float DisplacementTrimDeg = 1.5f;
    /// <summary>Speed the hull starts climbing its bow wave (kn). Estimate.</summary>
    [Export] public float HumpStartKn = 5f;
    /// <summary>Speed of the steepest bow-up trim, "on the hump" (kn). Estimate.</summary>
    [Export] public float HumpPeakKn = 10f;
    /// <summary>Bow-up trim on the hump (deg). Estimate.</summary>
    [Export] public float HumpTrimDeg = 10f;
    /// <summary>Speed the hull is fully on the plane (kn). Estimate.</summary>
    [Export] public float PlaningKn = 17f;
    /// <summary>Bow-up trim just on the plane, at 20 kn (deg). Estimate.</summary>
    [Export] public float PlaningTrimDeg = 4.5f;
    /// <summary>Bow-up trim at top speed (deg). Estimate.</summary>
    [Export] public float TopSpeedTrimDeg = 2.8f;
    /// <summary>Speed for the top-speed trim (kn). Published (governed 58 kn on current flagship PWCs).</summary>
    [Export] public float TopSpeedKn = 58f;
    /// <summary>How far the hull lifts out of the water on the plane (m). Estimate.</summary>
    [Export] public float PlaningRise = 0.25f;
    /// <summary>How far the stern digs in on the hump (m). Estimate.</summary>
    [Export] public float HumpSquat = 0.08f;
    /// <summary>Distance forward of the transom the hull trims about: the wetted aft part (m). Estimate.</summary>
    [Export] public float TrimPivot = 0.6f;
    /// <summary>Largest lean into a turn (deg). Estimate (30-40 deg in a hard carve).</summary>
    [Export] public float MaxBankDeg = 38f;
    /// <summary>Seconds the lean takes to follow the turn. Estimate.</summary>
    [Export] public float BankTime = 0.3f;

    /// <summary>Largest swing of the steering parts (jet nozzle, outboards: nodes named Steer_*) in a full turn (deg).</summary>
    [Export] public float SteerMaxDeg = 22f;
    /// <summary>Turn rate (deg/s) that swings the steering parts all the way.</summary>
    [Export] public float SteerFullTurnRate = 40f;

    [ExportGroup("Seaway")]
    /// <summary>Stiffness pulling the hull to the water surface while it is in the water (1/s²). Estimate.</summary>
    [Export] public float WaterStiffness = 160f;
    /// <summary>Damping of the hull's heave in the water (1/s). Estimate.</summary>
    [Export] public float WaterDamping = 16f;
    /// <summary>Height above the surface (m) where the hull counts as airborne and falls freely. Estimate.</summary>
    [Export] public float AirborneGap = 0.04f;
    /// <summary>Downward pull the planing bottom keeps on a crest (m/s²: lift loss, rider weight forward); 0 = water only pushes up, so every steep crest launches the craft.</summary>
    [Export] public float CrestHold = 4f;
    /// <summary>How much faster than the water surface rises the hull may be thrown upward (m/s).</summary>
    [Export] public float LaunchMargin = 1.5f;
    /// <summary>Downward speed at re-entry that throws a bow burst (m/s). Estimate.</summary>
    [Export] public float ReentrySpeed = 1.0f;
    /// <summary>Share of the wave slope under the hull the trim follows (0-1). Estimate.</summary>
    [Export(PropertyHint.Range, "0,1,0.01")] public float WaveSlopeFollow = 0.85f;

    [ExportGroup("Wake")]
    /// <summary>Width of the white slick at the transom, in beams (B). Estimate.</summary>
    [Export] public float SlickWidthStern = 1f;
    /// <summary>Width of the slick once it has spread, in beams (B). Estimate.</summary>
    [Export] public float SlickWidthSpread = 2.25f;
    /// <summary>Distance astern over which the slick spreads, in hull lengths (L). Estimate.</summary>
    [Export] public float SlickSpreadLengths = 10f;
    /// <summary>Seconds the slick stays opaque white (aerated). Estimate.</summary>
    [Export] public float SlickOpaqueTime = 1.5f;
    /// <summary>Seconds until the slick is only faint streaks. Estimate.</summary>
    [Export] public float SlickStreakTime = 8f;
    /// <summary>Seconds until the slick is gone. Estimate.</summary>
    [Export] public float SlickLifetime = 15f;
    /// <summary>Wake half-angle at high Froude numbers is this over Fr (rad); Kelvin's 19.5 deg below Fr 0.5. Published
    /// (Rabaud and Moisy 2013).</summary>
    [Export] public float WakeAngleCoeff = 0.4f;   // ~1/(sqrt(2 pi) Fr), Rabaud & Moisy 2013: 4.4 deg at 58 kn
    /// <summary>Height of the two diverging wake ridges near the craft (m). Estimate.</summary>
    [Export] public float RidgeHeight = 0.2f;
    /// <summary>Seconds the ridges keep a thin foam edge. Estimate.</summary>
    [Export] public float RidgeFoamTime = 0.4f;   // V lines read by their slope and light, only briefly white (white lines = three bands)
    /// <summary>Seconds the ridges (swell lines) last. Estimate.</summary>
    [Export] public float RidgeLifetime = 15f;
    /// <summary>Height of the jet's water hump astern when planing (m). Estimate.</summary>
    [Export] public float JetHumpHeight = 0.45f;
    /// <summary>Distance of the jet hump astern, in hull lengths (L). Estimate.</summary>
    [Export] public float JetHumpAft = 1.5f;
    /// <summary>Height of the boiling mound behind a craft on the hump (m). Estimate.</summary>
    [Export] public float HumpMoundHeight = 0.3f;

    [ExportGroup("Spray")]
    /// <summary>Scales all the chine spray sheets (0-2). Estimate.</summary>
    [Export(PropertyHint.Range, "0,2,0.01")] public float ChineSpray = 1f;
    /// <summary>Slowest speed for the turn fan (kn). Estimate.</summary>
    [Export] public float TurnFanMinKn = 20f;
    /// <summary>Smallest lean for the turn fan (deg). Estimate.</summary>
    [Export] public float TurnFanMinBankDeg = 22f;
    /// <summary>Height of the turn fan (m). Estimate (2-3.5 m).</summary>
    [Export] public float TurnFanHeight = 3f;
    /// <summary>Tall thin "visibility spout" from the pump (Yamaha only); off for a military craft. Placeholder.</summary>
    [Export] public bool VisibilitySpout = false;
    /// <summary>Camera distance up to which all spray is drawn (m).</summary>
    [Export] public float SprayFullRange = 150f;
    /// <summary>Camera distance beyond which no spray is drawn (m).</summary>
    [Export] public float SprayMaxRange = 1100f;

    private static readonly Dictionary<string, PlaningSettings> _cache = new();

    public static PlaningSettings Load(string path)
    {
        if (string.IsNullOrEmpty(path)) return new PlaningSettings();
        if (_cache.TryGetValue(path, out var s)) return s;
        s = ResourceLoader.Exists(path) ? ResourceLoader.Load(path) as PlaningSettings : null;
        s ??= new PlaningSettings();
        _cache[path] = s;
        return s;
    }

    /// <summary>Bow-up trim (deg) for a speed (m/s): displacement, hump, then planing flattening with speed.</summary>
    public float TrimDeg(float speed)
    {
        float kn = speed / Knot;
        float hump = Mathf.SmoothStep(HumpStartKn, HumpPeakKn, kn) * (1f - Mathf.SmoothStep(HumpPeakKn, PlaningKn, kn));
        float trim = DisplacementTrimDeg + (HumpTrimDeg - DisplacementTrimDeg) * hump;
        float planing = Mathf.Lerp(PlaningTrimDeg, TopSpeedTrimDeg, Mathf.SmoothStep(20f, TopSpeedKn, kn));
        return Mathf.Max(trim, planing * Mathf.SmoothStep(HumpPeakKn + 1f, PlaningKn, kn));
    }

    /// <summary>0 at displacement speed to 1 fully planing.</summary>
    public float PlaningShare(float speed) => Mathf.SmoothStep(HumpPeakKn + 1f, PlaningKn, speed / Knot);

    /// <summary>0-1: how much the craft is "on the hump" (deep stern, boiling mound).</summary>
    public float HumpShare(float speed)
    {
        float kn = speed / Knot;
        return Mathf.SmoothStep(HumpStartKn, HumpPeakKn, kn) * (1f - Mathf.SmoothStep(HumpPeakKn, PlaningKn, kn));
    }

    /// <summary>Wake half-angle (rad) for a speed (m/s) and hull length (m): Kelvin's 19.47 deg at low Froude number,
    /// about WakeAngleCoeff / Fr above Fr 0.5.</summary>
    public float WakeHalfAngle(float speed, float length)
    {
        float fr = speed / Mathf.Sqrt(9.81f * Mathf.Max(length, 0.5f));
        return Mathf.Min(Mathf.DegToRad(19.47f), WakeAngleCoeff / Mathf.Max(fr, 0.05f));
    }
}
