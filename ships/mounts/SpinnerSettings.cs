using Godot;

namespace NavalWargame.Ships.Mounts;

/// <summary>
/// Rotation speed of one continuously spinning antenna (search or navigation radar) on one ship class. Files live in
/// `res://ships/mounts/&lt;class&gt;/` next to the mount files; <see cref="ModelRig"/> spins the model's
/// `&lt;SpinnerName&gt;_Rot` node at this rate, live.
/// </summary>
[GlobalClass]
public partial class SpinnerSettings : Resource
{
    /// <summary>Name shown on the Tuning screen.</summary>
    [Export] public string DisplayName = "Radar antenna";
    /// <summary>Node name prefix in the ship model: spins `&lt;SpinnerName&gt;_Rot`.</summary>
    [Export] public string SpinnerName = "";
    /// <summary>Antenna rotation rate (rpm). 60 / rpm = seconds per sweep. Placeholder.</summary>
    [Export(PropertyHint.Range, "0,120,0.5")] public float Rpm = 20f;
}
