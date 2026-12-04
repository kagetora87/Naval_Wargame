using Godot;

namespace NavalWargame.Weapons.Gun;

/// <summary>How the shell's fuze is set for a target class (the 57 mm 3P round has six programmable modes).</summary>
public enum FuzeMode { Proximity, Impact }

/// <summary>
/// Tuning numbers for the 57 mm gun, edited in the Godot inspector: open `res://weapons/gun/gun_57mm_settings.tres`.
/// Defaults come from public figures for the Mk 110 (Bofors 57 Mk3) and its 3P round where they exist; every other
/// number is marked as an estimate. Sources: US Navy fact file "MK 110 57 mm gun" (navy.mil), NavWeaps
/// "Bofors 57 mm/70 SAK 57 Mark 3 / Mark 110" (navweaps.com), BAE Systems "FUZE 3P ammunition" product page, and the
/// Wikipedia article "Bofors 57 mm Naval Automatic Gun L/70". Details in docs/specs/gun_57mm_design_spec.md.
/// </summary>
[GlobalClass]
public partial class NavalGunSettings : Resource
{
    /// <summary>Name shown to the player (HUD, messages).</summary>
    [Export] public string DisplayName = "57 mm Gun";

    [ExportGroup("Engagement")]
    /// <summary>Rounds per minute. Published: 220 (navy.mil, NavWeaps).</summary>
    [Export(PropertyHint.Range, "10,300,1")] public float RateOfFire = 220f;
    /// <summary>Rounds fired per fire order. Estimate (short bursts against boats).</summary>
    [Export(PropertyHint.Range, "1,120,1")] public int RoundsPerBurst = 5;
    /// <summary>Rounds in the ready drum. Published: 120 (navy.mil).</summary>
    [Export(PropertyHint.Range, "1,1000,1")] public int ReadyRounds = 120;
    /// <summary>Seconds to refill the ready drum once it is empty. Estimate (the reload time is not published).</summary>
    [Export] public float ReloadTime = 60f;
    /// <summary>Longest shot the gun accepts (m). Published: 8,500 m effective (Wikipedia); 13,800 m maximum for HE
    /// at 45 deg and 17,000 m for extended-range rounds (NavWeaps, navy.mil).</summary>
    [Export] public float MaxRange = 8500f;
    [Export] public float MinRange = 150f;
    /// <summary>Gun dispersion, one standard deviation (milliradians). Published: 0.4 mrad (NavWeaps).</summary>
    [Export(PropertyHint.Range, "0,10,0.05")] public float DispersionMrad = 0.4f;
    /// <summary>Fire-control error from ship motion, tracking and target manoeuvre, one standard deviation (mrad).
    /// Estimate. Together with the dispersion this decides how many rounds land close enough to count.</summary>
    [Export(PropertyHint.Range, "0,20,0.05")] public float AimErrorMrad = 1.2f;
    /// <summary>How close (deg) the barrel must point to the firing solution before it fires.</summary>
    [Export(PropertyHint.Range, "0.1,10,0.1")] public float AimTolerance = 0.6f;
    /// <summary>Seconds idle before the gun returns to its stowed position.</summary>
    [Export] public float StowAfter = 12f;

    [ExportGroup("Mount")]
    /// <summary>Train and elevation rates (deg/s). Published for the Mk3 mount: 57 and 44 (NavWeaps).</summary>
    [Export] public float TrainSpeed = 57f;
    [Export] public float ElevSpeed = 44f;

    [ExportGroup("Ballistics")]
    /// <summary>Muzzle velocity (m/s). Published: 1,035 m/s for the 3P round (NavWeaps, Wikipedia).</summary>
    [Export] public float MuzzleVelocity = 1035f;
    /// <summary>Drag factor k in dv/dt = -k |v| v (1/m). Estimate, set so a 45 deg shot carries about 13.8 km
    /// (the published HE maximum range): 2.4 kg shell, 57 mm calibre.</summary>
    [Export(PropertyHint.Range, "0,0.002,0.00001")] public float DragK = 0.000125f;
    /// <summary>A shell that has hit nothing self-destructs after this many seconds (s). Estimate.</summary>
    [Export] public float SelfDestructTime = 25f;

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
    /// <summary>Warhead file for the damage rules (explosion units, blast and fragment shares, fire factor, kinetic
    /// hit points). The explosion's look stays set by BlastSize.</summary>
    [Export(PropertyHint.File, "*.tres")] public string WarheadFile = "res://weapons/warheads/gun_57mm_he.tres";
    public Weapons.Damage.Rules.WarheadSettings Warhead => Weapons.Damage.Rules.WarheadSettings.Load(WarheadFile);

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
}
