using System.Collections.Generic;
using Godot;
using NavalWargame.Weapons.Damage.Rules;

namespace NavalWargame.Aircraft;

/// <summary>
/// Flight performance, fuel/endurance, hangar &amp; deck ops, relative-wind recovery envelope, sensors, and weapons
/// for an embarked naval helicopter (Sikorsky MH-60R Seahawk).
/// File: `res://aircraft/mh60r_settings.tres` (Tuning screen, F1).
/// </summary>
[GlobalClass]
public partial class Mh60rSettings : Resource, IReadout
{
    public const string DefaultPath = "res://aircraft/mh60r_settings.tres";

    /// <summary>Name shown on the Tuning screen.</summary>
    [Export] public string DisplayName = "MH-60R Seahawk · Flight & deck ops";

    [ExportGroup("Flight")]
    /// <summary>Maximum airspeed (kn). Real MH-60R: ~145 kn (~75 m/s). Published.</summary>
    [Export(PropertyHint.Range, "40,200,5")] public float MaxSpeedKnots = 145f;
    /// <summary>Normal transit / patrol airspeed (kn). Estimate.</summary>
    [Export(PropertyHint.Range, "20,160,5")] public float CruiseSpeedKnots = 115f;
    /// <summary>Default operating altitude after launch (m). Estimate.</summary>
    [Export(PropertyHint.Range, "15,1500,5")] public float DefaultAltitude = 150f;
    /// <summary>Maximum ceiling selectable in UI (m). Estimate.</summary>
    [Export(PropertyHint.Range, "200,4000,50")] public float MaxAltitude = 1500f;
    /// <summary>Vertical climb / descent rate (m/s). Estimate.</summary>
    [Export(PropertyHint.Range, "2,25,0.5")] public float ClimbRate = 10f;
    /// <summary>Horizontal acceleration / deceleration rate (m/s²). Placeholder.</summary>
    [Export(PropertyHint.Range, "2,30,0.5")] public float Acceleration = 12f;
    /// <summary>Yaw turn rate (deg/s). Placeholder.</summary>
    [Export(PropertyHint.Range, "10,120,2")] public float TurnRate = 48f;
    /// <summary>Forward nose pitch-down at max speed (deg). Placeholder.</summary>
    [Export(PropertyHint.Range, "0,30,1")] public float MaxPitchDeg = 14f;
    /// <summary>Bank angle in turns (deg). Placeholder.</summary>
    [Export(PropertyHint.Range, "0,45,1")] public float MaxBankDeg = 26f;

    [ExportGroup("Fuel & crew")]
    /// <summary>Internal fuel capacity (lb). Real MH-60R: ~3,600 lb (~590 gal). Published.</summary>
    [Export(PropertyHint.Range, "500,8000,100")] public float FuelCapacityLbs = 3600f;
    /// <summary>Cruise fuel burn rate (lb/hr). Real MH-60R: ~1,100 lb/hr (~3.2 hr endurance). Estimate.</summary>
    [Export(PropertyHint.Range, "200,3000,50")] public float FuelBurnCruiseLbsPerHr = 1100f;
    /// <summary>Hover fuel burn rate (lb/hr). Estimate.</summary>
    [Export(PropertyHint.Range, "200,3000,50")] public float FuelBurnHoverLbsPerHr = 1350f;
    /// <summary>Standard aircrew count (pilot, ATO/co-pilot, sensor operator). Published.</summary>
    [Export(PropertyHint.Range, "1,6,1")] public int CrewCount = 3;
    /// <summary>Maximum cabin passengers onboard. Published.</summary>
    [Export(PropertyHint.Range, "0,12,1")] public int MaxPassengers = 5;

    [ExportGroup("Deck operations & wind envelope")]
    /// <summary>Tow / RAST rollout speed from hangar to flight-deck spot (m/s). Estimate.</summary>
    [Export(PropertyHint.Range, "0.3,6,0.1")] public float RolloutSpeed = 1.8f;
    /// <summary>Seconds for deck crew to unfold tail pylon and rotor blades on the flight deck. Placeholder.</summary>
    [Export(PropertyHint.Range, "2,60,1")] public float UnfoldDuration = 10f;
    /// <summary>Seconds for main and tail rotors to spin up to flight RPM. Placeholder.</summary>
    [Export(PropertyHint.Range, "2,60,1")] public float SpinUpDuration = 12f;
    /// <summary>Seconds for rotors to coast down to a stop after shutdown. Placeholder.</summary>
    [Export(PropertyHint.Range, "2,60,1")] public float SpinDownDuration = 14f;
    /// <summary>Seconds for deck crew to fold rotor blades and tail pylon before stowing. Placeholder.</summary>
    [Export(PropertyHint.Range, "2,60,1")] public float FoldDuration = 10f;
    /// <summary>Maximum safe relative wind angle off the host ship's bow for recovery (±deg). Real SHOL default: ±20°. Estimate.</summary>
    [Export(PropertyHint.Range, "5,60,1")] public float RecoveryWindMaxOffBowDeg = 20f;
    /// <summary>Maximum safe relative wind speed (kn) for deck recovery. Estimate.</summary>
    [Export(PropertyHint.Range, "15,70,1")] public float RecoveryMaxRelWindKn = 45f;
    /// <summary>Probability (0-1) of a deck crash if recovering outside the safe relative-wind bow envelope. Placeholder.</summary>
    [Export(PropertyHint.Range, "0,1,0.05")] public float OutOfEnvelopeCrashChance = 0.35f;

    [ExportGroup("Sensors & weapons")]
    /// <summary>Airborne maritime search radar file (AN/APS-153).</summary>
    [Export(PropertyHint.File, "*.tres")] public string RadarFile = "res://sensors/radar/sets/aps153.tres";
    /// <summary>AN/AAS-44C FLIR electro-optical detection &amp; classification range (m). Estimate.</summary>
    [Export(PropertyHint.Range, "2000,40000,500")] public float FlirRange = 18000f;
    /// <summary>Maximum hover altitude (m) to deploy the AN/AQS-22 ALFS dipping sonar. Estimate.</summary>
    [Export(PropertyHint.Range, "10,80,5")] public float DippingSonarMaxAlt = 35f;
    /// <summary>AN/AQS-22 dipping sonar detection radius (m). Estimate.</summary>
    [Export(PropertyHint.Range, "1000,25000,500")] public float DippingSonarRange = 12000f;
    /// <summary>AGM-114R Hellfire missile settings file.</summary>
    [Export(PropertyHint.File, "*.tres")] public string HellfireFile = "res://weapons/hellfire_settings.tres";
    /// <summary>Mk 54 lightweight torpedo model mounted on starboard inboard pylon.</summary>
    [Export(PropertyHint.File, "*.gltf,*.glb")] public string Mk54ModelPath = "res://assets/weapons/mk54/mk54.gltf";
    /// <summary>MH-60R 3D model path.</summary>
    [Export(PropertyHint.File, "*.gltf,*.glb")] public string ModelPath = "res://assets/aircraft/mh60r/mh60r.gltf";
    /// <summary>Door-mounted M240D / GAU-21 effective range (m). Estimate.</summary>
    [Export(PropertyHint.Range, "200,3000,50")] public float DoorGunRange = 1200f;

    private static readonly Dictionary<string, Mh60rSettings> Cache = new();

    public static Mh60rSettings Load(string path = DefaultPath)
    {
        if (string.IsNullOrEmpty(path)) path = DefaultPath;
        if (Cache.TryGetValue(path, out var s)) return s;
        s = ResourceLoader.Exists(path) ? ResourceLoader.Load(path) as Mh60rSettings : null;
        s ??= new Mh60rSettings();
        Cache[path] = s;
        return s;
    }

    public string Readout() =>
        $"Max {MaxSpeedKnots:0} kn · Cruise {CruiseSpeedKnots:0} kn · Fuel {FuelCapacityLbs:0} lb ({FuelCapacityLbs / Mathf.Max(FuelBurnCruiseLbsPerHr, 1f):0.1} hr) · " +
        $"Recovery wind envelope ±{RecoveryWindMaxOffBowDeg:0}° off bow (≤ {RecoveryMaxRelWindKn:0} kn, crash risk {OutOfEnvelopeCrashChance * 100f:0}% outside).";
}
