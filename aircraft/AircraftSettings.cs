using Godot;
using NavalWargame.Weapons.Damage.Rules;

namespace NavalWargame.Aircraft;

/// <summary>
/// Designer-edited numbers for one aircraft class (P-8A Poseidon in `res://aircraft/p8_settings.tres`): flight
/// performance, how it flies move orders and patrol boxes, how it lines up and releases a weapon salvo, and which
/// radar, weapon and model files it uses. Live-editable on the Tuning screen (F1).
/// </summary>
[GlobalClass]
public partial class AircraftSettings : Resource, IReadout
{
    /// <summary>Name shown on the Tuning screen.</summary>
    [Export] public string DisplayName = "P-8A Poseidon · Flight & weapons";

    [ExportGroup("Flight")]
    /// <summary>Patrol and transit airspeed (m/s). Real P-8A: ~190 m/s (~370 kn) cruise. Estimate.</summary>
    [Export] public float CruiseSpeed = 190f;
    /// <summary>How fast the airspeed moves toward cruise speed (m/s each second). Placeholder.</summary>
    [Export] public float SpeedChangeRate = 25f;
    /// <summary>Altitude held on patrol (m). Low-level maritime search and Harpoon release altitude. Estimate.</summary>
    [Export] public float CruiseAltitude = 850f;
    /// <summary>Climb or descent rate toward the patrol altitude (m/s). Placeholder.</summary>
    [Export] public float ClimbRate = 35f;
    /// <summary>Steadiest turn rate (deg/s). A large jet at 190 m/s and ~30 deg bank turns ~5 deg/s; higher values make
    /// the game snappier. Placeholder.</summary>
    [Export(PropertyHint.Range, "1,40,0.5")] public float TurnRate = 16f;
    /// <summary>Largest bank angle shown in a turn (deg). Placeholder.</summary>
    [Export(PropertyHint.Range, "0,60,1")] public float MaxBank = 32f;
    /// <summary>How fast the wings roll into and out of a bank (deg/s). Placeholder.</summary>
    [Export(PropertyHint.Range, "1,120,1")] public float RollRate = 40f;
    /// <summary>Bank per degree of heading still to turn (x): higher rolls in harder for small corrections. Placeholder.</summary>
    [Export(PropertyHint.Range, "0.1,5,0.1")] public float BankPerHeadingError = 1.1f;
    /// <summary>Minimum land runway length required for takeoff and recovery of this airframe (m). Estimate.</summary>
    [Export(PropertyHint.Range, "200,3000,25")] public float MinRunwayLengthM = 900f;

    [ExportGroup("Orders & patrol")]
    /// <summary>Distance (m) at which a move-order destination or patrol-box corner counts as reached. Placeholder.</summary>
    [Export] public float ArrivalRadius = 1200f;
    /// <summary>Radius (m) of the holding orbit flown over a move-order destination or when it has no orders. Placeholder.</summary>
    [Export] public float OrbitRadius = 2200f;
    /// <summary>Share of the full-speed angular rate used to walk the orbit point around (x): lower keeps the circle
    /// wider and smoother. Placeholder.</summary>
    [Export(PropertyHint.Range, "0.1,2,0.05")] public float OrbitPace = 0.65f;
    /// <summary>Smallest patrol box side (m); smaller boxes are grown to this so the aircraft has room to turn.
    /// Placeholder.</summary>
    [Export] public float MinPatrolBoxSize = 4000f;
    /// <summary>How far inside the drawn box edges (m) the patrol corners sit (capped at 15% of each side). Placeholder.</summary>
    [Export] public float PatrolCornerInset = 800f;

    [ExportGroup("Weapon release")]
    /// <summary>The aircraft only releases when its heading is within this many degrees of the firing line (to the
    /// first waypoint, the BOL bearing, or the target). Placeholder.</summary>
    [Export(PropertyHint.Range, "1,90,1")] public float FireAlignTolerance = 15f;
    /// <summary>Seconds between rounds in one salvo (s), alternating pylons. Placeholder.</summary>
    [Export(PropertyHint.Range, "0.2,10,0.1")] public float ReleaseInterval = 1.2f;
    /// <summary>Missile carried on the pylons (its settings file: seeker, flight modes, air-launch drop).</summary>
    [Export(PropertyHint.File, "*.tres")] public string WeaponFile = "res://weapons/harpoon_settings.tres";

    [ExportGroup("Sensors & model")]
    /// <summary>Radar set carried (its settings file).</summary>
    [Export(PropertyHint.File, "*.tres")] public string RadarFile = "res://sensors/radar/sets/apy10.tres";
    /// <summary>Radar switched on at spawn.</summary>
    [Export] public bool RadarOnAtStart = true;
    /// <summary>Aircraft model (glTF) with Pylon_1..N hardpoint empties.</summary>
    [Export(PropertyHint.File, "*.gltf,*.glb")] public string ModelPath = "res://assets/aircraft/p8/p8.gltf";
    /// <summary>Distance (m) from the camera at which the low-poly far model takes over. Placeholder.</summary>
    [Export] public float FarModelDistance = 4500f;

    public const string P8Path = "res://aircraft/p8_settings.tres";

    public static AircraftSettings Load(string path)
    {
        if (!string.IsNullOrEmpty(path) && ResourceLoader.Exists(path) && GD.Load<AircraftSettings>(path) is { } s) return s;
        return new AircraftSettings();
    }

    public Weapons.NsmSettings Weapon =>
        ResourceLoader.Exists(WeaponFile) && GD.Load<Weapons.NsmSettings>(WeaponFile) is { } w ? w : Weapons.NsmSettings.Harpoon;

    public string Readout()
    {
        float radius = CruiseSpeed / Mathf.Max(Mathf.DegToRad(TurnRate), 1e-3f);
        return $"Cruise {CruiseSpeed * 1.94384f:0} kn at {CruiseAltitude:0} m; turn {TurnRate:0.#} deg/s " +
               $"(radius {radius / 1000f:0.0} km, 180° in {180f / Mathf.Max(TurnRate, 0.1f):0} s).\n" +
               $"Releases within ±{FireAlignTolerance:0}° of the firing line, one round every {ReleaseInterval:0.#} s.\n" +
               $"Patrol corners reached at {ArrivalRadius / 1000f:0.#} km; holding orbit {OrbitRadius / 1000f:0.#} km.";
    }
}
