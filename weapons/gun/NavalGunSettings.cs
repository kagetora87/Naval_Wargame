using Godot;
using NavalWargame.Weapons.Damage.Rules;
using NavalWargame.Weapons.Parts;

namespace NavalWargame.Weapons.Gun;

/// <summary>How the shell's fuze is set for a target class (the 57 mm 3P round has six programmable modes).</summary>
public enum FuzeMode { Proximity, Impact }

/// <summary>
/// Tuning numbers for the 57 mm gun, edited in the Godot inspector: open `res://weapons/gun/gun_57mm_settings.tres`.
/// Defaults come from public figures for the Mk 110 (Bofors 57 Mk3) and its 3P round where they exist; every other
/// number is marked as an estimate. Sources: US Navy fact file "MK 110 57 mm gun" (navy.mil), NavWeaps
/// "Bofors 57 mm/70 SAK 57 Mark 3 / Mark 110" (navweaps.com), BAE Systems "FUZE 3P ammunition" product page, and the
/// Wikipedia article "Bofors 57 mm Naval Automatic Gun L/70". Details in docs/specs/gun_57mm_design_spec.md.
/// The round, the mount and the magazine are shared parts (res://weapons/parts/): this file picks which ones the gun
/// uses and keeps what is the gun's own (burst size, range limits, fuze, effects).
/// </summary>
[GlobalClass]
public partial class NavalGunSettings : Resource, IReadout
{
    /// <summary>Name shown to the player (HUD, messages).</summary>
    [Export] public string DisplayName = "57 mm Gun";

    [ExportGroup("Parts")]
    /// <summary>The round this gun fires: a projectile file (muzzle velocity, mass, calibre, drag, self-destruct time,
    /// warhead). Shared parts: another gun can point at the same file.</summary>
    [Export(PropertyHint.File, "*.tres")] public string ProjectileFile = "res://weapons/parts/projectiles/round_57mm_3p.tres";
    /// <summary>The mount: a mount file (rate of fire, spread, aiming error, train and elevation rates, arcs).</summary>
    [Export(PropertyHint.File, "*.tres")] public string MountFile = "res://weapons/parts/mounts/mk110_mount.tres";
    /// <summary>The ready ammunition: a magazine file (rounds ready, refill time, reserve).</summary>
    [Export(PropertyHint.File, "*.tres")] public string MagazineFile = "res://weapons/parts/magazines/mk110_drum.tres";

    public ProjectileSettings Projectile => PartFiles.Load<ProjectileSettings>(ProjectileFile);
    public MountSettings MountPart => PartFiles.Load<MountSettings>(MountFile);
    public MagazineSettings MagazinePart => PartFiles.Load<MagazineSettings>(MagazineFile);

    [ExportGroup("Engagement")]
    /// <summary>Rounds fired per fire order. Estimate (short bursts against boats).</summary>
    [Export(PropertyHint.Range, "1,120,1")] public int RoundsPerBurst = 5;
    /// <summary>Longest shot the gun accepts (m). Published: 8,500 m effective (Wikipedia); 13,800 m maximum for HE
    /// at 45 deg and 17,000 m for extended-range rounds (NavWeaps, navy.mil).</summary>
    [Export] public float MaxRange = 8500f;
    /// <summary>Shortest shot the gun accepts (m).</summary>
    [Export] public float MinRange = 150f;

    [ExportGroup("Fuze")]
    /// <summary>Fuze setting against small boats (3P proximity) and against ships (impact).</summary>
    [Export] public FuzeMode BoatFuze = FuzeMode.Proximity;
    [Export] public FuzeMode ShipFuze = FuzeMode.Impact;
    /// <summary>Boats shorter than this (m) count as small boats for the fuze choice.</summary>
    [Export] public float SmallBoatLength = 25f;
    /// <summary>Proximity fuze stand-off: the shell bursts this far (m) before it would reach the boat, or when it
    /// passes within this distance. Estimate (not published).</summary>
    [Export(PropertyHint.Range, "0.5,15,0.1")] public float ProximityDistance = 5f;

    [ExportGroup("Damage")]
    /// <summary>Half-angle (deg) of the forward fragment cone of an airburst. Estimate.</summary>
    [Export(PropertyHint.Range, "10,90,1")] public float FragmentConeAngle = 35f;
    /// <summary>How far fragments still hurt a small boat (m). Estimate (no published lethal radius; the 3P round
    /// throws more than 8,000 pre-formed fragments, NavWeaps).</summary>
    [Export] public float FragmentReach = 15f;
    /// <summary>Bursts within reach that disable a small boat. Estimate.</summary>
    [Export(PropertyHint.Range, "1,20,1")] public int BurstsToDisableBoat = 3;
    /// <summary>Small fragment holes left on a boat per burst, and the most a boat carries.</summary>
    [Export(PropertyHint.Range, "0,10,1")] public int HolesPerBurst = 3;
    [Export(PropertyHint.Range, "0,60,1")] public int MaxHolesPerBoat = 18;
    /// <summary>Damage to a ship per impact hit, as a share of a light-missile hit (9 kg warhead). Estimate:
    /// the explosive fill is roughly a tenth of a 9 kg warhead, so a hit is a small skin hole with no fire.</summary>
    [Export(PropertyHint.Range, "0,1,0.01")] public float ShipDamagePerHit = 0.1f;
    /// <summary>Blast size announced to nearby crew per burst or impact, in explosion units (1 = heavy anti-ship
    /// missile). Crew settings turn it into knock-over and kill distances.</summary>
    [Export(PropertyHint.Range, "0,0.5,0.005")] public float BlastSize = 0.15f;
    /// <summary>The round's warhead for the damage rules (set in the projectile file).</summary>
    public Weapons.Damage.Rules.WarheadSettings Warhead => Projectile.Warhead;

    [ExportGroup("Look")]
    /// <summary>Muzzle flash size scale (1 = a 2 m by 0.7 m flash ahead of the muzzle, 0.04 s).</summary>
    [Export(PropertyHint.Range, "0.2,3,0.05")] public float MuzzleFlashSize = 1f;
    /// <summary>How long the muzzle flash is seen (s). Estimate: the real flash is over in a few hundredths of a
    /// second; under about 0.07 s it can fall between two frames and never be drawn.</summary>
    [Export(PropertyHint.Range, "0.03,0.3,0.01")] public float MuzzleFlashTime = 0.08f;
    /// <summary>Opacity of the faint smoke from the muzzle (0-1).</summary>
    [Export(PropertyHint.Range, "0,1,0.01")] public float MuzzleSmoke = 0.25f;
    /// <summary>Heat-shimmer trail behind the round: refraction offset at the head (pixels). Estimate from the design spec.</summary>
    [Export(PropertyHint.Range, "0,12,0.1")] public float ShimmerPixels = 3f;
    /// <summary>Shimmer trail width at the head (m), never under ShimmerMinPixels on screen. Estimate.</summary>
    [Export(PropertyHint.Range, "0.1,5,0.05")] public float ShimmerWidthHead = 0.4f;
    /// <summary>Shimmer trail width at the tail (m), never under ShimmerMinPixels on screen. Estimate.</summary>
    [Export(PropertyHint.Range, "0.1,5,0.05")] public float ShimmerWidthTail = 1.2f;
    /// <summary>Narrowest the shimmer trail is drawn on screen (pixels). Estimate.</summary>
    [Export(PropertyHint.Range, "0.5,6,0.1")] public float ShimmerMinPixels = 1.5f;
    /// <summary>How long a point of the trail keeps shimmering (s). Estimate.</summary>
    [Export(PropertyHint.Range, "0.05,3,0.05")] public float ShimmerLife = 0.25f;
    /// <summary>Camera distance beyond which the shimmer fades out (m). Estimate.</summary>
    [Export] public float ShimmerFadeDistance = 2500f;

    public static NavalGunSettings Load() =>
        GD.Load<NavalGunSettings>("res://weapons/gun/gun_57mm_settings.tres") ?? new NavalGunSettings();

    /// <summary>Proximity stand-off that counts against a reference target (0 when the gun uses the impact fuze on it).</summary>
    public float StandoffFor(float targetLength) =>
        (targetLength < SmallBoatLength ? BoatFuze : ShipFuze) == FuzeMode.Proximity ? ProximityDistance : 0f;

    public string Readout()
    {
        var p = Projectile; var m = MountPart; var mag = MagazinePart;
        float interval = 60f / Mathf.Max(m.RateOfFire, 1f);
        return $"Round: {PartFiles.Short(p.DisplayName)}   Mount: {PartFiles.Short(m.DisplayName)}   Magazine: {PartFiles.Short(mag.DisplayName)}\n"
            + $"A burst of {RoundsPerBurst} takes {interval * Mathf.Max(RoundsPerBurst - 1, 0):0.00} s; the ready rounds last {mag.Capacity / Mathf.Max(RoundsPerBurst, 1)} bursts\n"
            + HitRules.GunTable(p, m, MaxRange, t => StandoffFor(t.Length), RoundsPerBurst)
            + $"\nTargets under {SmallBoatLength:0} m get the {BoatFuze.ToString().ToLowerInvariant()} fuze, longer ones the {ShipFuze.ToString().ToLowerInvariant()} fuze. "
            + $"With the proximity fuze a round that passes within {ProximityDistance:0.#} m counts.";
    }
}
