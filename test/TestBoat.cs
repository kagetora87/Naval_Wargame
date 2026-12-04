using Godot;
using NavalWargame.Ships;

namespace NavalWargame.Testing;

/// <summary>
/// TEST ASSET ONLY: placeholder small boats used as targets while weapons are built (bright orange, nodes named
/// TEST_Boat_N). Not for the final game. A hit boat stops dead and burns.
/// </summary>
public static class TestBoat
{
    public const string ModelPath = "res://assets/test/test_boat/test_boat.gltf";
    private static int _n;
    public const string HullClassPath = "res://ships/hulls/small_boat/small_boat_hull.tres";
    public const string VisionPath = "res://ships/vision/classes/small_boat_vision.tres";
    public const string RadarPath = "res://sensors/radar/classes/small_boat_radar.tres";
    public const string MobilityPath = "res://ships/mobility/small_boat_mobility.tres";

    public static Ship Spawn(Node world, Vector3 at, float headingDeg, float speed, Water.Ocean ocean, World.TerrainWorld islands)
    {
        var s = new Ship
        {
            Name = $"TEST_Boat_{++_n}", Position = at with { Y = 0f }, HeadingDeg = headingDeg, Length = 9f, Beam = 2.8f, Draft = 0.45f,
            Speed = speed, Acceleration = 2f, ModelPath = ModelPath, Ocean = ocean, Islands = islands, Metal = Weapons.Damage.HullMetal.Aluminium,
            MobilityPath = MobilityPath, VisionPath = VisionPath, RadarPath = RadarPath,
            // fog of war on test boats only when asked (FOG_SIDES=1 makes them another side), so the weapon look runs keep them drawn
            Side = System.Environment.GetEnvironmentVariable("FOG_SIDES") == "1" ? 1 : 0,
        };
        // damage rules on test boats only when asked (DAMAGE_BOATS=1), so the weapon look runs keep their boats afloat
        if (System.Environment.GetEnvironmentVariable("DAMAGE_BOATS") == "1") s.HullClassPath = HullClassPath;
        world.AddChild(s);
        return s;
    }

    public static bool IsTestBoat(Ship s) => s != null && s.Name.ToString().StartsWith("TEST_Boat");

    /// <summary>A hit test boat stops dead in the water.</summary>
    public static void Disable(Ship s)
    {
        if (!IsTestBoat(s) || !GodotObject.IsInstanceValid(s)) return;
        s.Acceleration = 4f;          // ships without a mobility file; the small-boat file stops at the same rate
        s.TargetSpeed = 0f;
    }
}
