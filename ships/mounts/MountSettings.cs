using Godot;

namespace NavalWargame.Ships.Mounts;

/// <summary>
/// Traverse and elevation limits and slew rates for one trainable mount on one ship class (gun, CIWS, illuminator,
/// torpedo tubes...). Files live in `res://ships/mounts/&lt;class&gt;/` (class = the model's folder name, e.g. `ddg51`);
/// <see cref="ModelRig"/> drives the model's `&lt;MountName&gt;_Train` / `&lt;MountName&gt;_Elev` nodes from them, live.
/// Train is measured clockwise from above, from the stowed heading; elevation up from horizontal.
/// </summary>
[GlobalClass]
public partial class MountSettings : Resource
{
    /// <summary>Name shown on the Tuning screen.</summary>
    [Export] public string DisplayName = "Mount";
    /// <summary>Node name prefix in the ship model: drives `&lt;MountName&gt;_Train` and `&lt;MountName&gt;_Elev`.</summary>
    [Export] public string MountName = "";

    [ExportGroup("Traverse")]
    /// <summary>Furthest the mount trains to port of its stowed heading (deg, negative = anticlockwise). Placeholder.</summary>
    [Export(PropertyHint.Range, "-180,0,1")] public float TrainMin = -180f;
    /// <summary>Furthest the mount trains to starboard of its stowed heading (deg). Placeholder.</summary>
    [Export(PropertyHint.Range, "0,180,1")] public float TrainMax = 180f;
    /// <summary>Heading of the stowed pose relative to the model's build direction (deg): 180 = stows facing aft,
    /// ±90 = stows facing outboard. Placeholder.</summary>
    [Export(PropertyHint.Range, "-180,180,1")] public float StowYaw;
    /// <summary>Traverse slew rate (deg/s). Placeholder.</summary>
    [Export(PropertyHint.Range, "0,200,1")] public float TrainSpeed = 30f;

    [ExportGroup("Elevation")]
    /// <summary>Lowest depression (deg, negative = below horizontal). Placeholder.</summary>
    [Export(PropertyHint.Range, "-45,0,1")] public float ElevMin;
    /// <summary>Highest elevation (deg). Placeholder.</summary>
    [Export(PropertyHint.Range, "0,90,1")] public float ElevMax = 60f;
    /// <summary>Elevation slew rate (deg/s). Placeholder.</summary>
    [Export(PropertyHint.Range, "0,200,1")] public float ElevSpeed = 20f;

    public void CopyTo(ModelRig.MountLimits l)
    {
        l.TrainMin = TrainMin;
        l.TrainMax = TrainMax;
        l.StowYaw = StowYaw;
        l.TrainSpeed = TrainSpeed;
        l.ElevMin = ElevMin;
        l.ElevMax = ElevMax;
        l.ElevSpeed = ElevSpeed;
    }
}
