using Godot;

namespace NavalWargame.Weapons.Ballistic;

/// <summary>
/// Data-driven profile for any ship- or land-launched ballistic or quasi-ballistic anti-ship missile
/// (e.g., RIM-174 SM-6 ASuW, YJ-20 / YJ-21 hypersonic ASBM, DF-21D, PrSM Inc 2).
/// Supports 1-to-3 physical rocket stages, cold/hot VLS launch, range-scaled apogee, midcourse datalink
/// updates, reentry plasma glow, active terminal homing, and top-down kinetic + warhead damage.
/// </summary>
[GlobalClass]
public partial class BallisticMissileSettings : Resource
{
    public const string Sm6AsuwPath = "res://weapons/ballistic/sm6_asuw.tres";
    public const string Yj20AsbmPath = "res://weapons/ballistic/yj20_asbm.tres";

    [ExportGroup("Identity & Visuals")]
    [Export] public string DisplayName = "YJ-20 Hypersonic ASBM";
    [Export] public string ShortName = "YJ-20";
    [Export] public string ModelPath = "res://assets/weapons/sm6/sm6.gltf";
    [Export] public float ModelScale = 1.35f;
    /// <summary>Optional glTF child node name for Stage 1 booster that physically detaches on burnout.</summary>
    [Export] public string Stage1MeshNode = "SM6_Booster";
    /// <summary>Optional glTF child node name for Stage 2 booster (for 3-stage ballistic missiles).</summary>
    [Export] public string Stage2MeshNode = "";
    /// <summary>Minimum Mach number below 45 km altitude at which reentry plasma sheath glow appears.</summary>
    [Export] public float ReentryPlasmaMinMach = 4.8f;

    [ExportGroup("Range Envelope")]
    /// <summary>Minimum ballistic engagement range (m) required to complete boost, staging, pitch-over, and dive.</summary>
    [Export] public float MinRangeM = 40000f;
    /// <summary>Maximum ballistic engagement range (m).</summary>
    [Export] public float MaxRangeM = 1200000f;

    [ExportGroup("Launch & Multi-Stage Propulsion")]
    /// <summary>Cold-launch gas-generator pop duration (s) before Stage 1 ignites (0 = hot VLS launch).</summary>
    [Export] public float ColdLaunchPopSec = 0.55f;
    [Export] public float ColdLaunchPopSpeed = 28f;
    [Export] public float PitchOverAltitudeM = 35f;
    [Export] public int StageCount = 2;
    [Export] public float Stage1BurnSec = 7.5f;
    [Export] public float Stage1Accel = 195f;
    [Export] public float Stage2BurnSec = 10.0f;
    [Export] public float Stage2Accel = 115f;

    [ExportGroup("Ballistic Trajectory & Terminal Dive")]
    /// <summary>Apogee fraction of launch range (clamped to [ApogeeMinM, ApogeeMaxM]).</summary>
    [Export] public float ApogeeRangeFraction = 0.30f;
    [Export] public float ApogeeMinM = 18000f;
    [Export] public float ApogeeMaxM = 65000f;
    /// <summary>Target midcourse velocity (m/s, e.g., 1190 m/s Mach 3.5 for SM-6, 2100 m/s Mach 6.2 for YJ-20).</summary>
    [Export] public float MidcourseSpeedMps = 2100f;
    /// <summary>Peak terminal diving velocity (m/s, e.g., 1150 m/s for SM-6, 2750 m/s Mach 8.1 for YJ-20).</summary>
    [Export] public float TerminalDiveSpeedMps = 2750f;
    /// <summary>Steep terminal dive angle below horizontal (deg: 45° for SM-6 ASuW, 68° for YJ-20).</summary>
    [Export] public float TerminalDiveAngleDeg = 68f;
    /// <summary>MaRV terminal pull-in lateral acceleration limit (g).</summary>
    [Export] public float MaxManeuverG = 18f;
    /// <summary>Sinusoidal MaRV terminal evasive jink acceleration (g) during reentry descent (e.g., 12 g for YJ-20, 0 for non-jinking).</summary>
    [Export] public float TerminalJinkG = 0f;

    [ExportGroup("Guidance, Seeker & EW")]
    /// <summary>Seconds between midcourse datalink track updates while friendly sensors hold the target.</summary>
    [Export] public float MidcourseUpdateIntervalSec = 3.0f;
    /// <summary>Slant range (m) during terminal dive when the active radar seeker switches on.</summary>
    [Export] public float SeekerActivationRangeM = 22000f;
    [Export] public float SeekerHalfAngleDeg = 35f;
    [Export] public string SeekerType = "active_rf";
    [Export] public float EccmGrade = 0.88f;

    [ExportGroup("Accuracy & Reliability")]
    /// <summary>Baseline terminal P_hit (0-1) against an undefended destroyer once locked (SM-6 ASuW 0.82, YJ-20 0.76).</summary>
    [Export(PropertyHint.Range, "0.1,1,0.01")] public float BasePhit = 0.78f;
    /// <summary>Probability (0-1) that multi-stage boost &amp; guidance operate without an in-flight failure (0.96).</summary>
    [Export(PropertyHint.Range, "0.5,1,0.01")] public float InFlightReliability = 0.96f;
    /// <summary>Probability (0-1) that the warhead fuze is a dud on impact (kinetic penetration only, no blast).</summary>
    [Export(PropertyHint.Range, "0,0.25,0.005")] public float WarheadDudChance = 0.02f;

    [ExportGroup("Top-Down Kinetic & Warhead Damage")]
    /// <summary>Warhead explosive mass (kg) — combined with plunging kinetic energy on impact.</summary>
    [Export] public float WarheadKg = 400f;
    /// <summary>WarheadSettings resource used for primary top-down hit.</summary>
    [Export] public string WarheadResourcePath = "res://weapons/warheads/nsm_warhead.tres";
    /// <summary>Kinetic energy damage multiplier (higher for hypersonic plunging MaRVs).</summary>
    [Export] public float KineticMultiplier = 2.4f;
    /// <summary>Number of adjacent hull sections penetrated by a plunging top-down hit (1 = SM-6 ASuW, 2 = YJ-20).</summary>
    [Export] public int PenetrationSections = 2;
    /// <summary>True for SM-6 ASuW (emphasizes topside radar/bridge/VLS mission-kill over deep waterline sinking).</summary>
    [Export] public bool TopsideMissionKillFocus = false;

    public float ComputeApogeeM(float rangeM) =>
        Mathf.Clamp(rangeM * ApogeeRangeFraction, ApogeeMinM, ApogeeMaxM);

    public static BallisticMissileSettings Load(string path)
    {
        if (!string.IsNullOrEmpty(path) && ResourceLoader.Exists(path) && GD.Load<BallisticMissileSettings>(path) is { } res)
            return res;
        return new BallisticMissileSettings();
    }
}
