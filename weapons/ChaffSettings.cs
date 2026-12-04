using Godot;

namespace NavalWargame.Weapons;

/// <summary>
/// Tuning numbers for the chaff decoy (seduction rounds from the six-tube launchers), edited in the Godot inspector:
/// open `res://weapons/chaff_settings.tres` in the FileSystem dock. Defaults follow the designer's ask (3 nm
/// subsonic, 5 nm supersonic, burst about 100 ft up, about 30 s in the air) and docs/specs/chaff_design_spec.md;
/// numbers marked "estimate" there are not published figures.
/// </summary>
[GlobalClass]
public partial class ChaffSettings : Resource
{
    /// <summary>Name shown to the player (HUD, messages).</summary>
    [Export] public string DisplayName = "Chaff";

    [ExportGroup("Seeker types")]
    /// <summary>Seeker types this chaff fools (compared with each missile's seeker type, ignoring case). The NSM is
    /// listed for testing until the real types are entered.</summary>
    [Export] public string[] AffectedSeekerTypes = { "NSM" };
    /// <summary>Chance (0-1) that an affected missile is lured onto a cloud. Rolled once per missile and cloud.</summary>
    [Export(PropertyHint.Range, "0,1,0.01")] public float SeductionChance = 1f;
    /// <summary>Seconds after the burst during which the cloud lures at the full <see cref="SeductionChance"/>.
    /// Placeholder.</summary>
    [Export] public float EffectiveTime = 10f;
    /// <summary>Seconds after the burst by which the chance has faded to zero (it falls in a straight line from
    /// <see cref="EffectiveTime"/>). The cloud stays visible until <see cref="HangTime"/>. Placeholder.</summary>
    [Export] public float FadeOutTime = 20f;

    /// <summary>Chance a cloud of this age lures a missile whose seeker sees it.</summary>
    public float ChanceAt(float age)
    {
        if (age <= EffectiveTime) return SeductionChance;
        if (age >= FadeOutTime) return 0f;
        return SeductionChance * (1f - (age - EffectiveTime) / Mathf.Max(FadeOutTime - EffectiveTime, 0.01f));
    }

    [ExportGroup("Engagement")]
    /// <summary>Range (m) at which the ship fires against a subsonic threat. 3 nm = 5556 m.</summary>
    [Export] public float FireRangeSubsonic = 5556f;
    /// <summary>Range (m) at which the ship fires against a supersonic threat. 5 nm = 9260 m.</summary>
    [Export] public float FireRangeSupersonic = 9260f;
    /// <summary>Fire against every incoming missile (the ship cannot tell the seeker type). Off: only against
    /// missiles whose seeker type is on the list.</summary>
    [Export] public bool FireAtAllThreats = true;
    /// <summary>Rounds fired per response.</summary>
    [Export(PropertyHint.Range, "1,6,1")] public int RoundsPerResponse = 1;
    /// <summary>Seconds between the rounds of one response.</summary>
    [Export(PropertyHint.Range, "0.1,3,0.05")] public float RoundInterval = 0.25f;

    [ExportGroup("Round")]
    /// <summary>Muzzle speed of the cartridge (m/s, estimate).</summary>
    [Export] public float MuzzleSpeed = 34f;
    /// <summary>Burst height above the sea (m): 30.5 m = 100 ft. The fuze fires as the round falls through it
    /// (or at the top of the arc if the arc stays lower).</summary>
    [Export] public float BurstHeight = 30.5f;

    [ExportGroup("Cloud")]
    /// <summary>Seconds from burst to full size.</summary>
    [Export(PropertyHint.Range, "0.2,10,0.1")] public float BloomTime = 2f;
    /// <summary>Seconds the cloud hangs in the air (it thins out over the last quarter).</summary>
    [Export(PropertyHint.Range, "5,120,1")] public float HangTime = 30f;
    /// <summary>Width of the cloud at full bloom (m).</summary>
    [Export] public float CloudWidth = 40f;
    /// <summary>Sink speed (m/s).</summary>
    [Export] public float SinkRate = 0.4f;
    /// <summary>Extra opacity and glint brightness far from the camera (1 = real look, which all but vanishes past
    /// 1 km). Applied from 300 m, full at 1500 m.</summary>
    [Export(PropertyHint.Range, "1,3,0.05")] public float FarBoost = 1.6f;
    /// <summary>Self-lit share of the haze colour, so its shadow side stays silver-grey, never a dark smudge.</summary>
    [Export(PropertyHint.Range, "0,1,0.01")] public float HazeGlowFloor = 0.3f;
    /// <summary>Forward scatter: how much brighter (and warmer) the haze gets when the camera looks toward the
    /// sun, so the cloud still stands out against the sea's sun glitter.</summary>
    [Export(PropertyHint.Range, "0,4,0.05")] public float HazeSunScatter = 1.5f;

    private static ChaffSettings _default;
    public static ChaffSettings Default => _default ??=
        ResourceLoader.Exists("res://weapons/chaff_settings.tres") ? GD.Load<ChaffSettings>("res://weapons/chaff_settings.tres") : new ChaffSettings();
}
