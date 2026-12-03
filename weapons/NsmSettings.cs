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

    private static NsmSettings _default;
    public static NsmSettings Default => _default ??=
        ResourceLoader.Exists("res://weapons/nsm_settings.tres") ? GD.Load<NsmSettings>("res://weapons/nsm_settings.tres") : new NsmSettings();
}
