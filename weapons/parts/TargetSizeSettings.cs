using System.Collections.Generic;
using Godot;

namespace NavalWargame.Weapons.Parts;

/// <summary>
/// A reference target size for the Tuning readouts (hit chance against each kind of target at set ranges). The game
/// itself hits the real hull; these numbers only feed the readouts. Files live in `res://weapons/parts/targets/`.
/// </summary>
[GlobalClass]
public partial class TargetSizeSettings : Resource
{
    public const string Folder = "res://weapons/parts/targets";

    /// <summary>Name shown in the readouts.</summary>
    [Export] public string DisplayName = "Target";
    /// <summary>Length overall (m).</summary>
    [Export(PropertyHint.Range, "1,400,0.1")] public float Length = 10f;
    /// <summary>Beam (m).</summary>
    [Export(PropertyHint.Range, "0.5,80,0.1")] public float Beam = 3f;
    /// <summary>Height of the hull and superstructure above the water, averaged along the length (m).</summary>
    [Export(PropertyHint.Range, "0.2,60,0.1")] public float Height = 2f;
    /// <summary>Order in the readout tables (smallest first).</summary>
    [Export(PropertyHint.Range, "0,100,1")] public int Order = 0;

    public static List<TargetSizeSettings> All()
    {
        var list = new List<TargetSizeSettings>();
        using var dir = DirAccess.Open(Folder);
        if (dir == null) return list;
        foreach (string f in dir.GetFiles())
            if (f.EndsWith(".tres") && ResourceLoader.Load(Folder.PathJoin(f)) is TargetSizeSettings t) list.Add(t);
        list.Sort((a, b) => a.Order != b.Order ? a.Order.CompareTo(b.Order) : a.Length.CompareTo(b.Length));
        return list;
    }
}
