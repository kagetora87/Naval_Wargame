using Godot;
using NavalWargame.Weapons.Damage.Rules;
using NavalWargame.Weapons.Parts;

namespace NavalWargame.Weapons.Mg;

/// <summary>
/// Tuning numbers for the crew-served deck machine guns, edited in the Godot inspector: open
/// `res://weapons/mg/machine_gun_settings.tres`. Takeru fills in the real numbers; the defaults are neutral
/// placeholders (generic heavy machine gun class) so the gun can be tested. Ships take no damage and boats never
/// catch fire from it by design.
/// </summary>
[GlobalClass]
public partial class MachineGunSettings : Resource, IReadout
{
    /// <summary>Name shown to the player (HUD, messages). Placeholder.</summary>
    [Export] public string DisplayName = "Machine gun";

    [ExportGroup("Parts")]
    /// <summary>The round this gun fires: a projectile file (muzzle velocity, mass, calibre, drag, how long it
    /// flies, kinetic damage). Shared parts: another gun can point at the same file.</summary>
    [Export(PropertyHint.File, "*.tres")] public string ProjectileFile = "res://weapons/parts/projectiles/round_mg_ball.tres";
    /// <summary>The mount: a mount file (rate of fire, spread, train and elevation rates, arcs, rest bearing).</summary>
    [Export(PropertyHint.File, "*.tres")] public string MountFile = "res://weapons/parts/mounts/mg_deck_mount.tres";
    /// <summary>The ammunition box: a magazine file (rounds ready, time to fit a new box, reserve).</summary>
    [Export(PropertyHint.File, "*.tres")] public string MagazineFile = "res://weapons/parts/magazines/mg_box.tres";

    public ProjectileSettings Projectile => PartFiles.Load<ProjectileSettings>(ProjectileFile);
    public MountSettings MountPart => PartFiles.Load<MountSettings>(MountFile);
    public MagazineSettings MagazinePart => PartFiles.Load<MagazineSettings>(MagazineFile);

    [ExportGroup("Engagement")]
    /// <summary>Longest shot the gunner takes (m). Placeholder.</summary>
    [Export] public float MaxRange = 1500f;
    /// <summary>Shortest shot the gunner takes (m).</summary>
    [Export] public float MinRange = 20f;
    /// <summary>Fire at TEST boats / enemy boats inside MaxRange without an order.</summary>
    [Export] public bool AutoEngage = false;
    /// <summary>Rounds per fire order (one burst).</summary>
    [Export(PropertyHint.Range, "1,200,1")] public int RoundsPerBurst = 20;
    /// <summary>Pause between bursts when several are queued (s).</summary>
    [Export(PropertyHint.Range, "0,5,0.05")] public float BurstPause = 0.6f;

    [ExportGroup("Sound")]
    /// <summary>Firing loop sound file (in assets/audio/weapons/).</summary>
    [Export] public string FireSound = "mg_fire_loop_1.ogg";
    /// <summary>Level of the firing loop (dB).</summary>
    [Export(PropertyHint.Range, "-30,12,0.5")] public float FireSoundDb = 0f;
    /// <summary>How long the loop takes to die away once the gunner lets go of the trigger (s).</summary>
    [Export(PropertyHint.Range, "0.05,2,0.01")] public float FireSoundFadeOut = 0.35f;

    [ExportGroup("Tracer")]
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

    /// <summary>The round's effect under the damage rules (set in the projectile file).</summary>
    public Weapons.Damage.Rules.WarheadSettings Warhead => Projectile.Warhead;

    public const string Path = "res://weapons/mg/machine_gun_settings.tres";
    public static MachineGunSettings Load() => ResourceLoader.Exists(Path) ? GD.Load<MachineGunSettings>(Path) : new MachineGunSettings();

    public string Readout()
    {
        var p = Projectile; var m = MountPart; var mag = MagazinePart;
        float interval = 60f / Mathf.Max(m.RateOfFire, 1f);
        return $"Round: {PartFiles.Short(p.DisplayName)}   Mount: {PartFiles.Short(m.DisplayName)}   Magazine: {PartFiles.Short(mag.DisplayName)}\n"
            + $"A burst of {RoundsPerBurst} takes {interval * Mathf.Max(RoundsPerBurst - 1, 0):0.00} s; one box lasts {mag.Capacity / Mathf.Max(RoundsPerBurst, 1)} bursts\n"
            + HitRules.GunTable(p, m, MaxRange, null, RoundsPerBurst);
    }
}
