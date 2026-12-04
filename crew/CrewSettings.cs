using Godot;

namespace NavalWargame.Crew;

/// <summary>
/// Crew tuning, edited in the Godot inspector: open `res://crew/crew_settings.tres`. Blast distances scale with the
/// blast size announced by the weapon (<see cref="Weapons.Blasts"/>; 1 = heavy anti-ship missile, ~0.3 light
/// missile, ~0.15 a 57 mm shell). All numbers are placeholders to tune.
/// </summary>
[GlobalClass]
public partial class CrewSettings : Resource
{
    [ExportGroup("Blast")]
    /// <summary>Within this distance of a size-1 blast a figure is killed and leaves a red splat (m) (scales with size).</summary>
    [Export] public float SplatRadius = 6f;
    /// <summary>Within this distance of a size-1 blast a figure is thrown (overboard if it clears the deck) (m).</summary>
    [Export] public float KnockRadius = 24f;
    /// <summary>Throw speed (m/s) at the edge of the knock radius and close to the splat radius.</summary>
    [Export] public float ThrowSpeedMin = 6f;
    [Export] public float ThrowSpeedMax = 14f;
    /// <summary>Share of the radii that still applies when the ship's structure stands between blast and figure.</summary>
    [Export(PropertyHint.Range, "0,1,0.05")] public float ShelteredFactor = 0.4f;

    [ExportGroup("Water")]
    /// <summary>Seconds a figure floats in its lifejacket before it is removed (0 = never).</summary>
    [Export] public float FloatTime = 240f;

    [ExportGroup("Crew")]
    /// <summary>Seconds before another crew member walks over to an unmanned machine gun (0 = never).</summary>
    [Export] public float RemanDelay = 12f;
    /// <summary>Walking speed of a crew member (m/s).</summary>
    [Export] public float WalkSpeed = 1.4f;
    /// <summary>Crew near the main gun's line of fire duck for this long when it fires (s).</summary>
    [Export] public float DuckTime = 1.2f;
    /// <summary>Figures are not drawn beyond this camera distance (m).</summary>
    [Export] public float VisibleRange = 900f;

    [ExportGroup("Splat")]
    /// <summary>Splat size range (m).</summary>
    [Export] public float SplatSizeMin = 1.2f;
    [Export] public float SplatSizeMax = 1.8f;
    /// <summary>A killed figure splats on the nearest bulkhead within this distance (m), else on the deck.</summary>
    [Export] public float SplatWallRange = 8f;
    /// <summary>Seconds a splat takes to dry from fresh red to dark (s).</summary>
    [Export] public float SplatDryTime = 20f;

    public const string Path = "res://crew/crew_settings.tres";
    public static CrewSettings Load() => ResourceLoader.Exists(Path) ? GD.Load<CrewSettings>(Path) : new CrewSettings();
}
