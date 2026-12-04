using Godot;
using NavalWargame.Weapons.Damage.Rules;

namespace NavalWargame.Weapons.Parts;

/// <summary>
/// A gun mount in game terms: how fast it trains and elevates, where it can point, how fast it fires and how much
/// its rounds spread. Guns point at a mount file by path. Files live in `res://weapons/parts/mounts/`. Spread lives
/// here rather than on the round, so the same round fired from a steadier mount groups tighter.
/// </summary>
[GlobalClass]
public partial class MountSettings : Resource, IReadout
{
    public const string Folder = "res://weapons/parts/mounts";

    /// <summary>Name shown to the player and on the Tuning screen.</summary>
    [Export] public string DisplayName = "Mount";

    [ExportGroup("Fire")]
    /// <summary>Rounds per minute while firing (rounds/min). Placeholder.</summary>
    [Export(PropertyHint.Range, "1,6000,1")] public float RateOfFire = 100f;
    /// <summary>Gun spread, one standard deviation (mrad): the barrel and mount alone. Placeholder.</summary>
    [Export(PropertyHint.Range, "0,30,0.05")] public float DispersionMrad = 1f;
    /// <summary>Aiming error, one standard deviation (mrad): fire control or gunner, ship motion, tracking. Adds to the
    /// spread. Placeholder.</summary>
    [Export(PropertyHint.Range, "0,30,0.05")] public float AimErrorMrad = 1f;
    /// <summary>How close (deg) the barrel must point to the firing solution before it fires.</summary>
    [Export(PropertyHint.Range, "0.1,15,0.1")] public float AimTolerance = 1f;

    [ExportGroup("Movement")]
    /// <summary>Train and elevation rates (deg/s). Placeholder.</summary>
    [Export(PropertyHint.Range, "1,180,1")] public float TrainSpeed = 40f;
    [Export(PropertyHint.Range, "1,180,1")] public float ElevSpeed = 30f;
    /// <summary>Seconds idle before the mount returns to its rest position (s).</summary>
    [Export(PropertyHint.Range, "0,120,1")] public float StowAfter = 10f;
    /// <summary>Rest bearing (deg from dead ahead toward the mount's own side; 0 = ahead, 90 = square outboard).</summary>
    [Export(PropertyHint.Range, "0,180,1")] public float RestTrain = 0f;

    [ExportGroup("Arcs")]
    /// <summary>Take the train and elevation limits from the ship model's rig instead of the numbers below.</summary>
    [Export] public bool LimitsFromModel = false;
    /// <summary>Train limits (deg from dead ahead; negative toward the other side) for a mount on the starboard side
    /// or the centre line. A port-side mount mirrors them.</summary>
    [Export(PropertyHint.Range, "-180,180,1")] public float TrainMin = -150f;
    [Export(PropertyHint.Range, "-180,180,1")] public float TrainMax = 150f;
    /// <summary>Elevation limits (deg).</summary>
    [Export(PropertyHint.Range, "-30,0,1")] public float ElevMin = -10f;
    [Export(PropertyHint.Range, "0,90,1")] public float ElevMax = 60f;

    /// <summary>Spread plus aiming error, one standard deviation (mrad).</summary>
    public float TotalSpreadMrad => Mathf.Sqrt(DispersionMrad * DispersionMrad + AimErrorMrad * AimErrorMrad);

    /// <summary>Train limits for a mount on the given side (+1 starboard or centre line, -1 port).</summary>
    public (float lo, float hi) TrainArc(float side) => side >= 0f ? (TrainMin, TrainMax) : (-TrainMax, -TrainMin);

    public static MountSettings Load(string path) =>
        !string.IsNullOrEmpty(path) && ResourceLoader.Exists(path) ? ResourceLoader.Load(path) as MountSettings : null;

    public string Readout()
    {
        var sb = new System.Text.StringBuilder();
        sb.Append($"{60f / Mathf.Max(RateOfFire, 1f):0.###} s between rounds\n");
        sb.Append($"Total spread {TotalSpreadMrad:0.##} mrad (one standard deviation): ");
        foreach (float r in HitRules.Load().Ranges) sb.Append($"{TotalSpreadMrad * r / 1000f:0.#} m at {r / 1000f:0.#} km, ");
        sb.Length -= 2;
        sb.Append($"\nHalf of all rounds land within {1.1774f * TotalSpreadMrad:0.##} mrad of the aim point (across and up)\n");
        sb.Append($"Train 90 deg in {90f / TrainSpeed:0.0} s; elevate 45 deg in {45f / ElevSpeed:0.0} s\n");
        sb.Append(LimitsFromModel ? "Arcs: from the ship model's rig" : $"Arcs: train {TrainMin:0} to {TrainMax:0} deg, elevation {ElevMin:0} to {ElevMax:0} deg");
        return sb.ToString();
    }
}
