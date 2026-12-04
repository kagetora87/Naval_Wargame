using Godot;

namespace NavalWargame.Weapons.Mg;

/// <summary>
/// Tuning numbers for the crew-served deck machine guns, edited in the Godot inspector: open
/// `res://weapons/mg/machine_gun_settings.tres`. Takeru fills in the real numbers; the defaults are neutral
/// placeholders (generic heavy machine gun class) so the gun can be tested. Ships take no damage and boats never
/// catch fire from it by design.
/// </summary>
[GlobalClass]
public partial class MachineGunSettings : Resource
{
    /// <summary>Name shown to the player (HUD, messages). Placeholder.</summary>
    [Export] public string DisplayName = "Machine gun";

    [ExportGroup("Engagement")]
    /// <summary>Longest shot the gunner takes (m). Placeholder.</summary>
    [Export] public float MaxRange = 1500f;
    [Export] public float MinRange = 20f;
    /// <summary>Fire at TEST boats / enemy boats inside MaxRange without an order.</summary>
    [Export] public bool AutoEngage = false;
    /// <summary>Rounds per minute while the trigger is held. Placeholder.</summary>
    [Export(PropertyHint.Range, "60,1500,10")] public float RateOfFire = 500f;
    /// <summary>Rounds per fire order (one burst).</summary>
    [Export(PropertyHint.Range, "1,200,1")] public int RoundsPerBurst = 20;
    /// <summary>Pause between bursts when several are queued (s).</summary>
    [Export(PropertyHint.Range, "0,5,0.05")] public float BurstPause = 0.6f;
    /// <summary>Rounds in the ammunition box. Placeholder.</summary>
    [Export(PropertyHint.Range, "10,1000,1")] public int BoxRounds = 100;
    /// <summary>Seconds for the gunner to fit a new box (s). Placeholder.</summary>
    [Export] public float ReloadTime = 8f;
    /// <summary>Spread of the rounds, one standard deviation (mrad), gun plus a gunner on a moving deck.
    /// Together with the range this decides how many rounds hit. Placeholder.</summary>
    [Export(PropertyHint.Range, "0,30,0.1")] public float DispersionMrad = 4f;
    /// <summary>How close (deg) the barrel must point to the target before the gunner fires.</summary>
    [Export(PropertyHint.Range, "0.1,15,0.1")] public float AimTolerance = 2f;
    /// <summary>Seconds idle before the gun goes back to its rest bearing.</summary>
    [Export] public float StowAfter = 10f;
    /// <summary>Rest bearing (deg from dead ahead toward the gun's own side): 90 = square outboard.</summary>
    [Export(PropertyHint.Range, "0,150,1")] public float RestTrain = 90f;

    [ExportGroup("Sound")]
    /// <summary>Firing loop sound file (in assets/audio/weapons/).</summary>
    [Export] public string FireSound = "mg_fire_loop_1.ogg";
    /// <summary>Level of the firing loop (dB).</summary>
    [Export(PropertyHint.Range, "-30,12,0.5")] public float FireSoundDb = 0f;
    /// <summary>How long the loop takes to die away once the gunner lets go of the trigger (s).</summary>
    [Export(PropertyHint.Range, "0.05,2,0.01")] public float FireSoundFadeOut = 0.35f;

    [ExportGroup("Mount")]
    /// <summary>Train and elevation rates a gunner manages (deg/s). Placeholder.</summary>
    [Export] public float TrainSpeed = 60f;
    [Export] public float ElevSpeed = 40f;
    /// <summary>Train arc (deg from dead ahead, mirrored for the port gun): how far it reaches across the bow and
    /// how far aft. It never points inboard over the main gun or the other gunner.</summary>
    [Export(PropertyHint.Range, "0,60,1")] public float ArcAcrossBow = 20f;
    [Export(PropertyHint.Range, "60,180,1")] public float ArcAft = 150f;
    /// <summary>Elevation limits (deg). The depression limit keeps the barrel clear of the guard rail.</summary>
    [Export(PropertyHint.Range, "-30,0,1")] public float ElevMin = -8f;
    [Export(PropertyHint.Range, "0,90,1")] public float ElevMax = 45f;

    [ExportGroup("Ballistics")]
    /// <summary>Muzzle velocity (m/s) and drag factor k in dv/dt = -k |v| v (1/m). Placeholders for the class.</summary>
    [Export] public float MuzzleVelocity = 890f;
    [Export(PropertyHint.Range, "0,0.005,0.00001")] public float DragK = 0.0006f;
    /// <summary>Every Nth round is a tracer (0 = none).</summary>
    [Export(PropertyHint.Range, "0,10,1")] public int TracerEvery = 5;

    [ExportGroup("Damage")]
    /// <summary>Damage to a small boat per hit, as a share of what disables it (1 = one hit disables). Placeholder
    /// ("medium").</summary>
    [Export(PropertyHint.Range, "0,1,0.005")] public float BoatDamagePerHit = 0.04f;
    /// <summary>Damage to a ship per hit. Zero by design: rounds only spark off the plating.</summary>
    [Export(PropertyHint.Range, "0,1,0.005")] public float ShipDamagePerHit = 0f;
    /// <summary>Hulls shorter than this (m) count as small boats.</summary>
    [Export] public float SmallBoatLength = 25f;
    /// <summary>Boats never catch fire from machine-gun hits (no fire patch, no burning hole).</summary>
    [Export] public bool CausesFires = false;
    /// <summary>Bullet holes left on a boat: per hit chance and the most a boat carries.</summary>
    [Export(PropertyHint.Range, "0,1,0.01")] public float HoleChance = 0.3f;
    [Export(PropertyHint.Range, "0,100,1")] public int MaxHolesPerBoat = 30;

    [ExportGroup("Look")]
    /// <summary>Muzzle flash size (m) and how long it is seen (s; under about 0.07 s it can fall between frames).</summary>
    [Export(PropertyHint.Range, "0.1,2,0.05")] public float MuzzleFlashSize = 0.5f;
    [Export(PropertyHint.Range, "0.03,0.2,0.01")] public float MuzzleFlashTime = 0.07f;
    /// <summary>Tracer streak length (m).</summary>
    [Export(PropertyHint.Range, "1,60,0.5")] public float TracerLength = 12f;
    /// <summary>Tracer streak width (m), never under 1.5 px on screen.</summary>
    [Export(PropertyHint.Range, "0.02,1,0.01")] public float TracerWidth = 0.12f;
    /// <summary>Tracer brightness.</summary>
    [Export(PropertyHint.Range, "0.5,30,0.5")] public float TracerGlow = 8f;

    /// <summary>Round file for the damage rules (explosion units, blast and fragment shares, fire factor, kinetic
    /// hit points). The explosion's look stays set by the tracer and strike effects.</summary>
    [Export(PropertyHint.File, "*.tres")] public string WarheadFile = "res://weapons/warheads/mg_762_ball.tres";
    public Weapons.Damage.Rules.WarheadSettings Warhead => Weapons.Damage.Rules.WarheadSettings.Load(WarheadFile);

    public const string Path = "res://weapons/mg/machine_gun_settings.tres";
    public static MachineGunSettings Load() => ResourceLoader.Exists(Path) ? GD.Load<MachineGunSettings>(Path) : new MachineGunSettings();
}
