using Godot;
using NavalWargame.Weapons.Damage.Rules;

namespace NavalWargame.Ships.Hulls;

/// <summary>
/// One hull section of a ship class: where it lies along the hull, its hit points, armour class, how much flood water
/// it holds, and the systems inside it. A section reduced to zero hit points is destroyed and takes every system in it
/// down; any hit can also knock out a single system while the section survives. Lives beside its hull class file,
/// which lists it by file name.
/// </summary>
[GlobalClass]
public partial class HullSectionSettings : Resource
{
    /// <summary>Name shown to the player and on the Tuning screen.</summary>
    [Export] public string DisplayName = "Section";
    /// <summary>Where the section starts and ends along the hull, as a share of the length (0-1): 0 = stem, 1 = stern.</summary>
    [Export(PropertyHint.Range, "0,1,0.01")] public float From = 0f;
    [Export(PropertyHint.Range, "0,1,0.01")] public float To = 1f;
    /// <summary>Hit points (HP). Placeholder.</summary>
    [Export] public float HitPoints = 1000f;
    /// <summary>Armour class; the damage rules give one multiplier per damage type for each class.</summary>
    [Export] public ArmourClass Armour = ArmourClass.None;
    /// <summary>Flood water the section holds before it spills into its neighbours (t). Placeholder.</summary>
    [Export] public float FloodCapacity = 300f;
    /// <summary>Systems inside the section, by name. Names that match a part of the ship model (radars, launchers)
    /// let the model show the knock-out, and weapons check their own name before firing.</summary>
    [Export] public string[] Systems = System.Array.Empty<string>();

    public float Centre => (From + To) * 0.5f;
}
