using Godot;

namespace NavalWargame.World;

/// <summary>
/// One wind for the whole theatre. The ocean spectrum and the tree sway read it, so waves and
/// trees agree on direction and strength. Direction is the way the wind blows toward (XZ).
/// </summary>
public static class Wind
{
    public static Vector2 Direction = new Vector2(1f, 0.35f).Normalized();
    public static float Speed = 7.5f; // m/s at 10 m

    /// <summary>Wind uniforms on a tree material (wind_dir, wind_speed).</summary>
    public static void Apply(ShaderMaterial m)
    {
        m.SetShaderParameter("wind_dir", Direction);
        m.SetShaderParameter("wind_speed", Speed);
    }
}
