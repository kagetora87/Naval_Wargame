using System.Collections.Generic;
using System.Text;
using Godot;
using NavalWargame.Weapons.Damage.Rules;
using NavalWargame.Weapons.Ew;

namespace NavalWargame.Weapons.Aam;

/// <summary>
/// Kinematic Beyond-Visual-Range (BVR) and short-range Air-to-Air Missile (AAM) specification:
/// boost-sustain-coast rocket propulsion, altitude-density aerodynamic drag, midcourse datalink to
/// Pitbull active seeker transition, high-G turn energy bleed, and minimum intercept speed.
/// Files: <c>res://weapons/aam/{pl15,pl12,pl10,aim120d}.tres</c> (live-editable on F1 Tuning screen).
/// </summary>
[GlobalClass]
public partial class AamSettings : Resource, IReadout
{
    public const string Pl15Path = "res://weapons/aam/pl15.tres";
    public const string Pl12Path = "res://weapons/aam/pl12.tres";
    public const string Pl10Path = "res://weapons/aam/pl10.tres";
    public const string Aim120dPath = "res://weapons/aam/aim120d.tres";

    public static readonly string[] AllPresetPaths =
    {
        Pl15Path,
        Pl12Path,
        Pl10Path,
        Aim120dPath,
    };

    /// <summary>Name shown on the Tuning screen (F1).</summary>
    [Export] public string DisplayName = "AAM · PL-15 BVRAAM";

    [ExportGroup("Identity & Seeker")]
    /// <summary>Short tactical designation shown in logs and track readouts.</summary>
    [Export] public string ShortName = "PL-15";
    /// <summary>Seeker family (ActiveRf for Fox-3 BVR AAM, PassiveIir for Fox-2 WVR AAM).</summary>
    [Export] public SeekerType SeekerKind = SeekerType.ActiveRf;
    /// <summary>True when midcourse radar datalink from the launching fighter is required before Pitbull.</summary>
    [Export] public bool RequiresMidcourseDatalink = true;
    /// <summary>Slant range to target at which the missile's autonomous active seeker activates (m). Estimate (18,000 m).</summary>
    [Export(PropertyHint.Range, "2000,40000,500")] public float PitbullRangeM = 18000f;
    /// <summary>Seeker field-of-view half-angle off missile nose (deg). Estimate.</summary>
    [Export(PropertyHint.Range, "15,85,1")] public float SeekerConeHalfDeg = 45f;
    /// <summary>Seeker ECCM resistance grade against chaff, ECM, and Doppler notching (0-1). Estimate.</summary>
    [Export(PropertyHint.Range, "0,1,0.02")] public float EccmGrade = 0.78f;
    /// <summary>3D missile glTF model path.</summary>
    [Export(PropertyHint.File, "*.gltf,*.glb")] public string ModelPath = "res://assets/weapons/pl15/pl15.gltf";

    [ExportGroup("Boost-Sustain-Coast Propulsion")]
    /// <summary>Duration of high-thrust solid rocket boost phase (s). Estimate.</summary>
    [Export(PropertyHint.Range, "1,20,0.5")] public float BoostDurationSec = 7.0f;
    /// <summary>Total velocity impulse added during the boost phase before drag (m/s). Estimate.</summary>
    [Export(PropertyHint.Range, "200,1800,25")] public float BoostDeltaVMps = 950f;
    /// <summary>Duration of dual-pulse or sustainer motor burn (s). Estimate.</summary>
    [Export(PropertyHint.Range, "0,30,0.5")] public float SustainDurationSec = 14.0f;
    /// <summary>Total velocity impulse added during the sustain phase before drag (m/s). Estimate.</summary>
    [Export(PropertyHint.Range, "0,1200,20")] public float SustainDeltaVMps = 620f;
    /// <summary>Aerodynamic speed cap (m/s). Estimate (~Mach 4.2 = 1400 m/s).</summary>
    [Export(PropertyHint.Range, "600,2000,25")] public float MaxSpeedMps = 1400f;

    [ExportGroup("Aerodynamics & Energy Bleed")]
    /// <summary>Sea-level parasitic drag coefficient (1/m): decel = BaseDragCoeff * rho(alt) * v^2. Estimate.</summary>
    [Export(PropertyHint.Range, "0.000005,0.0002,0.000001")] public float BaseDragCoeff = 0.000034f;
    /// <summary>Maximum lateral maneuver acceleration (g). Estimate.</summary>
    [Export(PropertyHint.Range, "10,60,1")] public float MaxG = 35f;
    /// <summary>Induced speed bleed per second at 10 g (m/s), scaling quadratically with (G/10)^2. Estimate.</summary>
    [Export(PropertyHint.Range, "1,50,0.5")] public float TurnEnergyBleedPer10GSq = 12f;
    /// <summary>Minimum aerodynamic speed required to sustain intercept maneuvering after boost (m/s); below this the missile stalls/defeats. Estimate.</summary>
    [Export(PropertyHint.Range, "150,450,10")] public float MinInterceptSpeedMps = 260f;
    /// <summary>Maximum battery and flight endurance before self-destruct (s). Estimate.</summary>
    [Export(PropertyHint.Range, "20,240,5")] public float MaxFlightTimeSec = 180f;
    /// <summary>Proximity fuze lethal radius (m). Estimate.</summary>
    [Export(PropertyHint.Range, "5,60,1")] public float KillRadiusM = 25f;

    [ExportGroup("Engagement Doctrine Envelopes")]
    /// <summary>Reference aerodynamic maximum launch range at high/fast co-altitude (km). Estimate.</summary>
    [Export(PropertyHint.Range, "10,260,5")] public float RmaxRefKm = 145f;
    /// <summary>Reference No-Escape Zone launch range against a pumping target (km). Estimate.</summary>
    [Export(PropertyHint.Range, "5,120,2")] public float NezRefKm = 55f;

    private static readonly Dictionary<string, AamSettings> Cache = new();

    public static AamSettings Load(string path = Pl15Path)
    {
        if (string.IsNullOrEmpty(path)) path = Pl15Path;
        if (Cache.TryGetValue(path, out var cached)) return cached;
        var loaded = ResourceLoader.Exists(path) ? ResourceLoader.Load<AamSettings>(path) : null;
        if (loaded == null) return CreatePreset(path);
        Cache[path] = loaded;
        return loaded;
    }

    /// <summary>ISA atmospheric density ratio relative to sea level (0-1) at altitude <paramref name="altM"/> (m).</summary>
    public static float AirDensityRatio(float altM) => Mathf.Exp(-Mathf.Max(altM, 0f) / 8500f);

    /// <summary>Pure-C# boost-sustain-coast ballistic range simulation (m) for given launch altitude, speed, and constant G-load.</summary>
    public float SimulateKinematicRangeM(float launchAltM, float launchSpeedMps, float avgTurnG = 0f, float targetRecedeMps = 0f)
    {
        const float dt = 0.25f;
        float v = Mathf.Max(launchSpeedMps, 100f);
        float rho = AirDensityRatio(launchAltM);
        float dist = 0f;
        float t = 0f;

        while (t < MaxFlightTimeSec)
        {
            float thrustAccel = 0f;
            if (t < BoostDurationSec && BoostDurationSec > 0.01f)
                thrustAccel = BoostDeltaVMps / BoostDurationSec;
            else if (t < BoostDurationSec + SustainDurationSec && SustainDurationSec > 0.01f)
                thrustAccel = SustainDeltaVMps / SustainDurationSec;

            float paraDrag = BaseDragCoeff * rho * v * v;
            float turnDrag = TurnEnergyBleedPer10GSq * (avgTurnG / 10f) * (avgTurnG / 10f);
            v = Mathf.Clamp(v + (thrustAccel - paraDrag - turnDrag) * dt, 0f, MaxSpeedMps);

            if (t > BoostDurationSec && v < MinInterceptSpeedMps)
                break;

            dist += Mathf.Max(0f, v - targetRecedeMps) * dt;
            t += dt;
        }
        return dist;
    }

    public static AamSettings CreatePreset(string path) => path switch
    {
        Pl12Path => new AamSettings
        {
            DisplayName = "AAM · PL-12 MRAAM",
            ShortName = "PL-12",
            SeekerKind = SeekerType.ActiveRf,
            RequiresMidcourseDatalink = true,
            PitbullRangeM = 14000f,
            SeekerConeHalfDeg = 40f,
            EccmGrade = 0.62f,
            ModelPath = "res://assets/weapons/pl12/pl12.gltf",
            BoostDurationSec = 6.0f,
            BoostDeltaVMps = 850f,
            SustainDurationSec = 10.0f,
            SustainDeltaVMps = 420f,
            MaxSpeedMps = 1250f,
            BaseDragCoeff = 0.000042f,
            MaxG = 30f,
            TurnEnergyBleedPer10GSq = 13f,
            MinInterceptSpeedMps = 260f,
            MaxFlightTimeSec = 120f,
            KillRadiusM = 22f,
            RmaxRefKm = 90f,
            NezRefKm = 36f,
        },
        Pl10Path => new AamSettings
        {
            DisplayName = "AAM · PL-10 SRAAM (IIR)",
            ShortName = "PL-10",
            SeekerKind = SeekerType.PassiveIir,
            RequiresMidcourseDatalink = false,
            PitbullRangeM = 12000f,
            SeekerConeHalfDeg = 70f,
            EccmGrade = 0.85f,
            ModelPath = "res://assets/weapons/pl10/pl10.gltf",
            BoostDurationSec = 3.5f,
            BoostDeltaVMps = 850f,
            SustainDurationSec = 3.0f,
            SustainDeltaVMps = 150f,
            MaxSpeedMps = 1150f,
            BaseDragCoeff = 0.000065f,
            MaxG = 45f,
            TurnEnergyBleedPer10GSq = 9f,
            MinInterceptSpeedMps = 240f,
            MaxFlightTimeSec = 45f,
            KillRadiusM = 18f,
            RmaxRefKm = 20f,
            NezRefKm = 9f,
        },
        Aim120dPath => new AamSettings
        {
            DisplayName = "AAM · AIM-120D AMRAAM",
            ShortName = "AIM-120D",
            SeekerKind = SeekerType.ActiveRf,
            RequiresMidcourseDatalink = true,
            PitbullRangeM = 18000f,
            SeekerConeHalfDeg = 45f,
            EccmGrade = 0.78f,
            ModelPath = "res://assets/weapons/pl15/pl15.gltf",
            BoostDurationSec = 6.5f,
            BoostDeltaVMps = 900f,
            SustainDurationSec = 12.0f,
            SustainDeltaVMps = 560f,
            MaxSpeedMps = 1360f,
            BaseDragCoeff = 0.000036f,
            MaxG = 35f,
            TurnEnergyBleedPer10GSq = 12f,
            MinInterceptSpeedMps = 260f,
            MaxFlightTimeSec = 160f,
            KillRadiusM = 25f,
            RmaxRefKm = 135f,
            NezRefKm = 52f,
        },
        _ => new AamSettings
        {
            DisplayName = "AAM · PL-15 BVRAAM",
            ShortName = "PL-15",
            SeekerKind = SeekerType.ActiveRf,
            RequiresMidcourseDatalink = true,
            PitbullRangeM = 18000f,
            SeekerConeHalfDeg = 45f,
            EccmGrade = 0.78f,
            ModelPath = "res://assets/weapons/pl15/pl15.gltf",
            BoostDurationSec = 7.0f,
            BoostDeltaVMps = 950f,
            SustainDurationSec = 14.0f,
            SustainDeltaVMps = 620f,
            MaxSpeedMps = 1400f,
            BaseDragCoeff = 0.000034f,
            MaxG = 35f,
            TurnEnergyBleedPer10GSq = 12f,
            MinInterceptSpeedMps = 260f,
            MaxFlightTimeSec = 180f,
            KillRadiusM = 25f,
            RmaxRefKm = 145f,
            NezRefKm = 55f,
        },
    };

    public string Readout()
    {
        float lowSlowKm = SimulateKinematicRangeM(100f, 220f) / 1000f;
        float highFastKm = SimulateKinematicRangeM(10000f, 390f) / 1000f;
        float ratio = highFastKm / Mathf.Max(lowSlowKm, 0.1f);
        var sb = new StringBuilder();
        sb.Append($"{ShortName} ({SeekerKind}): Pitbull {PitbullRangeM / 1000f:0.#} km, cone ±{SeekerConeHalfDeg:0}°, ECCM {EccmGrade * 100f:0}%.\n");
        sb.Append($"Boost {BoostDurationSec:0.#} s (+{BoostDeltaVMps:0} m/s) + Sustain {SustainDurationSec:0.#} s (+{SustainDeltaVMps:0} m/s), max {MaxSpeedMps:0} m/s, stall < {MinInterceptSpeedMps:0} m/s.\n");
        sb.Append($"Kinematic range: {lowSlowKm:0.0} km (100 m / 220 m/s) vs {highFastKm:0.0} km (10 km / Mach 1.3) -> x{ratio:0.00} altitude/speed gain.");
        return sb.ToString();
    }
}
