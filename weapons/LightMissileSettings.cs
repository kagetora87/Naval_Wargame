using Godot;

namespace NavalWargame.Weapons;

/// <summary>
/// Tuning numbers for the light missile, edited in the Godot inspector: open
/// `res://weapons/light_missile_settings.tres` in the FileSystem dock. The values shipped in that file are neutral
/// placeholders (every shot hits, one missile per order); balance numbers are filled in by the designer.
/// </summary>
[GlobalClass]
public partial class LightMissileSettings : Resource
{
    /// <summary>Name shown to the player (HUD, messages). Change it here to rename the missile in the game.</summary>
    [Export] public string DisplayName = "Light Missile";

    [ExportGroup("Engagement")]
    /// <summary>Chance that a missile hits its target (0-1). Rolled once per missile at launch.</summary>
    [Export(PropertyHint.Range, "0,1,0.01")] public float HitChance = 1f;
    /// <summary>Missiles launched per fire order.</summary>
    [Export(PropertyHint.Range, "1,24,1")] public int SalvoSize = 1;
    /// <summary>Seconds between the missiles of one salvo.</summary>
    [Export(PropertyHint.Range, "0.1,5,0.05")] public float SalvoInterval = 0.5f;
    /// <summary>How far past the target's outline a missed missile hits the sea (m).</summary>
    [Export(PropertyHint.Range, "1,100,1")] public float MissDistance = 10f;
    /// <summary>Shortest and longest shot the launcher accepts (m).</summary>
    [Export] public float MinRange = 500f;
    [Export] public float MaxRange = 8000f;

    [ExportGroup("Launch")]
    /// <summary>Seconds from the fire order to ignition (hatch doors open during this time).</summary>
    [Export(PropertyHint.Range, "0.5,10,0.1")] public float OrderToIgnition = 2.5f;
    /// <summary>Seconds after the last launch before the hatch doors close again.</summary>
    [Export(PropertyHint.Range, "1,60,0.5")] public float DoorsCloseAfter = 8f;

    [ExportGroup("Boost")]
    /// <summary>Motor burn time (s): the flame and the thick smoke trail last this long.</summary>
    [Export(PropertyHint.Range, "0.5,10,0.1")] public float BurnTime = 2.5f;
    /// <summary>Speed reached at motor burnout (m/s). The boost acceleration follows from this and the burn time.</summary>
    [Export] public float MaxSpeed = 400f;
    /// <summary>Height above the cell where the missile stops climbing straight up and starts to tip over (m).</summary>
    [Export] public float TipOverHeight = 12f;
    /// <summary>Highest point of the launch arc above the cell (m). Shots under ~1.5 km use a lower arc.</summary>
    [Export] public float ApexHeight = 75f;
    /// <summary>Steepest dive from the apex down to the midcourse altitude (degrees).</summary>
    [Export(PropertyHint.Range, "5,60,1")] public float DiveAngle = 12f;

    [ExportGroup("Midcourse")]
    /// <summary>Speed the missile coasts down toward after burnout (m/s), and how quickly (s, time constant).</summary>
    [Export] public float CoastSpeed = 280f;
    [Export(PropertyHint.Range, "1,60,0.5")] public float SlowdownTime = 9f;
    /// <summary>Height above the sea flown between the dive and the terminal phase (m).</summary>
    [Export] public float MidcourseAltitude = 12f;
    /// <summary>Hardest turn the missile can pull (g).</summary>
    [Export(PropertyHint.Range, "1,40,0.5")] public float MaxTurnG = 12f;

    [ExportGroup("Terminal")]
    /// <summary>Distance from the target where the missile drops from midcourse to terminal altitude (m).</summary>
    [Export] public float TerminalRange = 900f;
    /// <summary>Height above the sea of the final run and of the hit (m); 0 or less = pick from the target's size
    /// (1.2 m for a small boat up to 5 m for a ship).</summary>
    [Export] public float TerminalAltitude = 0f;

    [ExportGroup("Damage")]
    /// <summary>Explosion size relative to the heavy anti-ship missile (1 = 30 m fireball).</summary>
    [Export(PropertyHint.Range, "0.05,1,0.01")] public float ExplosionSize = 0.25f;
    /// <summary>Warhead file for the damage rules (explosion units, blast and fragment shares, fire factor, kinetic
    /// hit points). The explosion's look stays set by ExplosionSize.</summary>
    [Export(PropertyHint.File, "*.tres")] public string WarheadFile = "res://weapons/warheads/light_missile_warhead.tres";
    public Damage.Rules.WarheadSettings Warhead => Damage.Rules.WarheadSettings.Load(WarheadFile);

    public static LightMissileSettings Load() =>
        GD.Load<LightMissileSettings>("res://weapons/light_missile_settings.tres") ?? new LightMissileSettings();
}
