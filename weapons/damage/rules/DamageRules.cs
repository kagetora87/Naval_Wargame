using Godot;

namespace NavalWargame.Weapons.Damage.Rules;

/// <summary>Armour class of a hull section. Each class has one damage multiplier per damage type in <see cref="DamageRules"/>.</summary>
public enum ArmourClass { None, Light, Medium, Heavy }

/// <summary>The four damage types a warhead or round can deal.</summary>
public enum DamageType { Blast, Fragment, Fire, Kinetic }

/// <summary>
/// The shared game rules for damage: how explosion units turn into blast, fragment and fire radii and hit points,
/// how armour classes scale each damage type, and how fire, flooding, knocked-out systems and damage control behave.
/// Game-level rules, as in other naval strategy games: every number is a radius, a time, a rate or a hit-point total
/// the player sees the result of. Every value here is a neutral placeholder for the designer to fill in.
/// File: `res://weapons/damage/damage_rules.tres` (Tuning screen, F1).
/// </summary>
[GlobalClass]
public partial class DamageRules : Resource, IReadout
{
    public const string Path = "res://weapons/damage/damage_rules.tres";

    /// <summary>Name shown on the Tuning screen.</summary>
    [Export] public string DisplayName = "Damage rules";
    /// <summary>Turns the hit-point rules on or off (off: ships take visual damage only, as before).</summary>
    [Export] public bool Enabled = true;

    [ExportGroup("Explosion radii")]
    /// <summary>Blast radius of a 1-unit warhead (m). Radii grow with the cube root of the explosion units, so 8 units
    /// reach twice as far as 1. Placeholder.</summary>
    [Export] public float BlastRadiusPerUnit = 15f;
    /// <summary>Fragment radius of a 1-unit warhead (m), cube-root scaling as for blast. Placeholder.</summary>
    [Export] public float FragmentRadiusPerUnit = 40f;
    /// <summary>Radius (m) inside which a 1-unit warhead can start a fire, cube-root scaling. Placeholder.</summary>
    [Export] public float FireRadiusPerUnit = 10f;
    /// <summary>Smallest radius any detonation gets (m), so tiny warheads still reach the plating they hit. Placeholder.</summary>
    [Export] public float MinRadius = 2f;

    [ExportGroup("Explosion damage")]
    /// <summary>Blast hit points (HP) dealt at the centre per explosion unit; falls off in a straight line to zero at the
    /// blast radius. Placeholder.</summary>
    [Export] public float BlastDamagePerUnit = 1000f;
    /// <summary>Fragment hit points (HP) at the centre per explosion unit; straight-line falloff to the fragment radius. Placeholder.</summary>
    [Export] public float FragmentDamagePerUnit = 200f;
    /// <summary>Damage multiplier (x) for a warhead that bursts inside the hull (a direct hit) on the section it bursts in. Placeholder.</summary>
    [Export(PropertyHint.Range, "0,5,0.05")] public float InternalBurstFactor = 1f;

    [ExportGroup("Armour: None")]
    /// <summary>Multiplier (x) on each damage type for unarmoured sections: below 1 = less damage, above 1 = more. Placeholder.</summary>
    [Export(PropertyHint.Range, "0,2,0.05")] public float NoneBlast = 1f;
    [Export(PropertyHint.Range, "0,2,0.05")] public float NoneFragment = 1f;
    [Export(PropertyHint.Range, "0,2,0.05")] public float NoneFire = 1f;
    [Export(PropertyHint.Range, "0,2,0.05")] public float NoneKinetic = 1f;
    [ExportGroup("Armour: Light")]
    /// <summary>Multiplier (x) on each damage type for lightly armoured sections. Placeholder.</summary>
    [Export(PropertyHint.Range, "0,2,0.05")] public float LightBlast = 0.75f;
    [Export(PropertyHint.Range, "0,2,0.05")] public float LightFragment = 0.75f;
    [Export(PropertyHint.Range, "0,2,0.05")] public float LightFire = 0.75f;
    [Export(PropertyHint.Range, "0,2,0.05")] public float LightKinetic = 0.75f;
    [ExportGroup("Armour: Medium")]
    /// <summary>Multiplier (x) on each damage type for medium armour. Placeholder.</summary>
    [Export(PropertyHint.Range, "0,2,0.05")] public float MediumBlast = 0.5f;
    [Export(PropertyHint.Range, "0,2,0.05")] public float MediumFragment = 0.5f;
    [Export(PropertyHint.Range, "0,2,0.05")] public float MediumFire = 0.5f;
    [Export(PropertyHint.Range, "0,2,0.05")] public float MediumKinetic = 0.5f;
    [ExportGroup("Armour: Heavy")]
    /// <summary>Multiplier (x) on each damage type for heavy armour. Placeholder.</summary>
    [Export(PropertyHint.Range, "0,2,0.05")] public float HeavyBlast = 0.25f;
    [Export(PropertyHint.Range, "0,2,0.05")] public float HeavyFragment = 0.25f;
    [Export(PropertyHint.Range, "0,2,0.05")] public float HeavyFire = 0.25f;
    [Export(PropertyHint.Range, "0,2,0.05")] public float HeavyKinetic = 0.25f;

    [ExportGroup("Knocked-out systems")]
    /// <summary>Chance (0-1) that each system in a damaged section is knocked out by any hit, however small. Placeholder.</summary>
    [Export(PropertyHint.Range, "0,1,0.01")] public float KnockoutChanceBase = 0.05f;
    /// <summary>Extra knock-out chance (0-1) for a hit that deals the section's full hit points; scales with the share
    /// of the section's hit points the hit takes. Placeholder.</summary>
    [Export(PropertyHint.Range, "0,2,0.01")] public float KnockoutChancePerSectionHp = 0.5f;

    [ExportGroup("Fire")]
    /// <summary>Chance (0-1) that a 1-unit warhead starts a fire in a section inside its fire radius; scaled by explosion
    /// units, the warhead's fire factor and distance.</summary>
    [Export(PropertyHint.Range, "0,2,0.01")] public float FireChancePerUnit = 0.5f;
    /// <summary>Intensity (0-1) a new fire starts at.</summary>
    [Export(PropertyHint.Range, "0,1,0.01")] public float FireStartIntensity = 0.3f;
    /// <summary>Intensity a fire gains per second while uncontained (0-1). ~0.0022/s = ~5 min to full flashover.</summary>
    [Export(PropertyHint.Range, "0,0.2,0.0005")] public float FireGrowthRate = 0.0022f;
    /// <summary>Fire hit points per second (HP/s) to its section at full intensity (before the armour fire multiplier).</summary>
    [Export] public float FireDamagePerSecond = 1.8f;
    /// <summary>Chance per second (0-1) that a fire above half intensity spreads to each neighbouring section, at full intensity.</summary>
    [Export(PropertyHint.Range, "0,1,0.0005")] public float FireSpreadChance = 0.0028f;
    /// <summary>Seconds after which an uncontained fire burns itself out (3600 s = 60 min).</summary>
    [Export] public float FireMaxDuration = 3600f;
    /// <summary>Baseline time (s) for a nominal (1.0x PESTO) Rapid Response / hose team to dress out and get water on a new fire (~120 s real-world USN doctrine).</summary>
    [Export(PropertyHint.Range, "0,300,5")] public float DcFireResponseDelaySec = 120f;
    /// <summary>Global scale on per-hull FireFightRate into realistic minutes-long suppression (~0.22 -> 3-5 min knockdown for a well-trained crew).</summary>
    [Export(PropertyHint.Range, "0.05,2,0.01")] public float DcFireFightScale = 0.22f;
    /// <summary>Fire intensity (0-1) inside or adjacent to a magazine section above which magazine heat accumulates toward cook-off.</summary>
    [Export(PropertyHint.Range, "0.1,0.9,0.05")] public float MagazineCookOffFireThreshold = 0.35f;
    /// <summary>Rate (1/s) at which unattended fire heats a threatened magazine (0.0028/s -> ~6 min moderate / ~3 min roaring fire to cook-off).</summary>
    [Export(PropertyHint.Range, "0.0005,0.05,0.0002")] public float MagazineHeatRisePerSec = 0.0028f;
    /// <summary>Rate (1/s) at which a DC team holding thermal boundaries cools a threatened magazine.</summary>
    [Export(PropertyHint.Range, "0.001,0.1,0.0005")] public float MagazineBoundaryCoolPerSec = 0.008f;

    [ExportGroup("Flooding")]
    /// <summary>A hit lower than this height above the waterline (m) opens a breach (waves wash over low holes). Placeholder.</summary>
    [Export] public float BreachHeight = 1f;
    /// <summary>Flood rate a breach lets in per hit point of damage that made it (t/s per HP). Placeholder.</summary>
    [Export(PropertyHint.Range, "0,0.1,0.0001")] public float FloodRatePerHp = 0.005f;
    /// <summary>Extra flood rate when a section is destroyed (t/s): its watertight boundaries are gone. Placeholder.</summary>
    [Export] public float DestroyedSectionFloodRate = 5f;
    /// <summary>Share of top speed lost with the ship flooded to its reserve buoyancy (0-1). Placeholder.</summary>
    [Export(PropertyHint.Range, "0,1,0.01")] public float FloodSpeedLoss = 0.5f;

    [ExportGroup("Sinking")]
    /// <summary>How far (m) the ship settles as flooding reaches its reserve buoyancy, before it founders. Placeholder.</summary>
    [Export] public float SettleBeforeSinking = 1.5f;
    /// <summary>Most trim (deg, bow or stern down) from flooding at one end, before it founders. Placeholder.</summary>
    [Export] public float TrimBeforeSinking = 3f;
    /// <summary>Seconds from foundering to gone under. Placeholder.</summary>
    [Export] public float SinkTime = 60f;
    /// <summary>Trim (deg) the ship takes as it goes under, toward its more flooded end. Placeholder.</summary>
    [Export] public float SinkTrim = 12f;

    private static DamageRules _cached;
    public static DamageRules Load() => _cached ??= ResourceLoader.Exists(Path) ? GD.Load<DamageRules>(Path) : new DamageRules();

    // ---- the rules as functions (used by ShipDamage, the readouts and the self-test) -----------------------------

    public float Cube(float units) => Mathf.Pow(Mathf.Max(units, 0f), 1f / 3f);
    public float BlastRadius(float units) => units <= 0f ? 0f : Mathf.Max(BlastRadiusPerUnit * Cube(units), MinRadius);
    public float FragmentRadius(float units) => units <= 0f ? 0f : Mathf.Max(FragmentRadiusPerUnit * Cube(units), MinRadius);
    public float FireRadius(float units) => units <= 0f ? 0f : Mathf.Max(FireRadiusPerUnit * Cube(units), MinRadius);

    public float Armour(ArmourClass a, DamageType t) => (a, t) switch
    {
        (ArmourClass.None, DamageType.Blast) => NoneBlast, (ArmourClass.None, DamageType.Fragment) => NoneFragment,
        (ArmourClass.None, DamageType.Fire) => NoneFire, (ArmourClass.None, DamageType.Kinetic) => NoneKinetic,
        (ArmourClass.Light, DamageType.Blast) => LightBlast, (ArmourClass.Light, DamageType.Fragment) => LightFragment,
        (ArmourClass.Light, DamageType.Fire) => LightFire, (ArmourClass.Light, DamageType.Kinetic) => LightKinetic,
        (ArmourClass.Medium, DamageType.Blast) => MediumBlast, (ArmourClass.Medium, DamageType.Fragment) => MediumFragment,
        (ArmourClass.Medium, DamageType.Fire) => MediumFire, (ArmourClass.Medium, DamageType.Kinetic) => MediumKinetic,
        (ArmourClass.Heavy, DamageType.Blast) => HeavyBlast, (ArmourClass.Heavy, DamageType.Fragment) => HeavyFragment,
        (ArmourClass.Heavy, DamageType.Fire) => HeavyFire, _ => HeavyKinetic,
    };

    /// <summary>Hit points a warhead deals to a section of this armour class at distance d (m) from the burst.
    /// <paramref name="inside"/>: the burst is inside this section (direct hit).</summary>
    public float ExplosionDamage(WarheadSettings w, float d, ArmourClass armour, bool inside)
    {
        float u = w.ExplosionUnits;
        if (u <= 0f) return 0f;
        float rb = BlastRadius(u), rf = FragmentRadius(u);
        float blast = d < rb ? BlastDamagePerUnit * u * w.BlastShare * (1f - d / rb) : 0f;
        float frag = d < rf ? FragmentDamagePerUnit * u * w.FragmentShare * (1f - d / rf) : 0f;
        float dmg = blast * Armour(armour, DamageType.Blast) + frag * Armour(armour, DamageType.Fragment);
        return inside ? dmg * InternalBurstFactor : dmg;
    }

    public float KineticDamage(WarheadSettings w, ArmourClass armour) => w.KineticDamage * Armour(armour, DamageType.Kinetic);

    public float FireChance(WarheadSettings w, float d)
    {
        float rr = FireRadius(w.ExplosionUnits);
        if (rr <= 0f || d >= rr) return 0f;
        return Mathf.Clamp(FireChancePerUnit * w.ExplosionUnits * w.FireFactor * (1f - d / rr), 0f, 1f);
    }

    public float KnockoutChance(float damage, float sectionMaxHp) =>
        damage <= 0f ? 0f : Mathf.Clamp(KnockoutChanceBase + KnockoutChancePerSectionHp * damage / Mathf.Max(sectionMaxHp, 1f), 0f, 1f);

    public string Readout()
    {
        var sb = new System.Text.StringBuilder();
        sb.Append("Radii by warhead size (blast / fragment / fire):\n");
        foreach (float u in new[] { 0.01f, 0.05f, 0.3f, 1f, 3f })
            sb.Append($"  {u:0.##} units: {BlastRadius(u):0} / {FragmentRadius(u):0} / {FireRadius(u):0} m\n");
        sb.Append("\nDamage at the centre of a 1-unit burst, standard warhead (blast + fragment shares 1):\n");
        foreach (ArmourClass a in System.Enum.GetValues<ArmourClass>())
            sb.Append($"  {a}: {BlastDamagePerUnit * Armour(a, DamageType.Blast) + FragmentDamagePerUnit * Armour(a, DamageType.Fragment):0} HP\n");
        sb.Append("\nWarheads:\n");
        foreach (var w in WarheadSettings.All())
            sb.Append($"  {w.DisplayName}: {w.ExplosionUnits:0.###} units, blast {BlastRadius(w.ExplosionUnits):0} m, fragments {FragmentRadius(w.ExplosionUnits):0} m, "
                + $"{ExplosionDamage(w, 0f, ArmourClass.None, false) + w.KineticDamage:0} HP at the centre (no armour)\n");
        return sb.ToString().TrimEnd();
    }
}
