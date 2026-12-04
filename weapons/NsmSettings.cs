using Godot;

namespace NavalWargame.Weapons;

/// <summary>
/// Designer-edited numbers for the Naval Strike Missile: open `res://weapons/nsm_settings.tres` in the FileSystem
/// dock. Values shipped are placeholders.
/// </summary>
[GlobalClass]
public partial class NsmSettings : Resource
{
    /// <summary>Seeker-type hook: free text. Decoys fool the missile only when this text is on their list
    /// (e.g. <see cref="ChaffSettings.AffectedSeekerTypes"/>). Placeholder "NSM" until the real type is entered.</summary>
    [Export] public string SeekerType = "NSM";
    /// <summary>Distance flown (m) after which the fuel is gone: a missile that has lost its target (decoyed, or
    /// target gone) noses over into the sea here.</summary>
    [Export] public float MaxRange = 185000f;
    /// <summary>The seeker switches on when the missile comes within this distance (m) of where the target was
    /// expected to be at launch. Until then it flies to that point blind and no decoy can lure it. 0 = always on.
    /// Placeholder.</summary>
    [Export] public float SeekerOnDistance = 15000f;
    /// <summary>Full width (degrees) of the cone ahead of the nose that the seeker sees. Placeholder.</summary>
    [Export(PropertyHint.Range, "1,180,1")] public float SeekerConeWidth = 40f;
    /// <summary>Furthest distance (m) at which the seeker sees a ship or a decoy. Placeholder.</summary>
    [Export] public float SeekerRange = 15000f;

    [ExportGroup("Damage")]
    /// <summary>Warhead file for the damage rules (explosion units, blast and fragment shares, fire factor, kinetic
    /// hit points). The explosion's look stays set by the shared explosion effect (size 1).</summary>
    [Export(PropertyHint.File, "*.tres")] public string WarheadFile = "res://weapons/warheads/nsm_warhead.tres";
    public Weapons.Damage.Rules.WarheadSettings Warhead => Weapons.Damage.Rules.WarheadSettings.Load(WarheadFile);

    private static NsmSettings _default;
    public static NsmSettings Default => _default ??=
        ResourceLoader.Exists("res://weapons/nsm_settings.tres") ? GD.Load<NsmSettings>("res://weapons/nsm_settings.tres") : new NsmSettings();
}
