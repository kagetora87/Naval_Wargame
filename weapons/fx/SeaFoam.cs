using Godot;
using NavalWargame.Ships;

namespace NavalWargame.Weapons.Fx;

/// <summary>
/// Foam left on the sea by a splash or an underwater blast: a bright ragged ring racing out to its radius,
/// filling into a mottled patch that slowly fades. Drawn into the wake texture (layer
/// <see cref="WakeSystem.WakeLayer"/>, top-down, additive), so the ocean shader turns it into foam with the
/// same lace and islands as ship wakes: R = foam, G = churn (calm slick round it, churned centre).
/// Not seen by the main camera.
/// </summary>
public partial class SeaFoam : MeshInstance3D
{
    public float Radius = 10f, Life = 10f, Strength = 1f, Churn = 0.4f, GrowTime = 0.6f;
    private float _t;
    private ShaderMaterial _m;
    private static Shader _shader;

    public static SeaFoam At(Node world, Vector3 at, float radius, float life, float strength = 1f, float churn = 0.4f, float growTime = 0.6f)
    {
        FrameProbe.Made("SeaFoam");
        var f = new SeaFoam { Radius = radius, Life = life, Strength = strength, Churn = churn, GrowTime = growTime, TopLevel = true };
        world.AddChild(f);
        f.GlobalPosition = new Vector3(at.X, 0f, at.Z);
        return f;
    }

    public override void _Ready()
    {
        _shader ??= new Shader
        {
            Code = """
                shader_type spatial;
                render_mode unshaded, blend_add, cull_disabled, depth_draw_never, depth_test_disabled, fog_disabled, shadows_disabled;
                uniform float front = 0.0;     // ring radius as a fraction of the mesh half-size
                uniform float fade = 1.0;
                uniform float strength = 1.0;
                uniform float churn = 0.4;
                uniform float seed = 0.0;
                float h(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7)) + seed) * 43758.5453); }
                float vn(vec2 p) {
                	vec2 i = floor(p), f = fract(p);
                	f = f * f * (3.0 - 2.0 * f);
                	return mix(mix(h(i), h(i + vec2(1, 0)), f.x), mix(h(i + vec2(0, 1)), h(i + vec2(1, 1)), f.x), f.y);
                }
                void fragment() {
                	vec2 c = UV * 2.0 - 1.0;
                	float r = length(c);
                	float a = atan(c.y, c.x);
                	// ragged outline: the edge wobbles with angle; radial streaks run through the patch
                	float wob = (vn(vec2(a * 3.0, seed)) - 0.5) * 0.22 + (vn(vec2(a * 9.0, seed + 5.0)) - 0.5) * 0.1;
                	float rr = r + wob * front;
                	float ring = exp(-pow((rr - front) / 0.07, 2.0));
                	float streak = vn(vec2(a * 14.0, r * 2.0 + seed));
                	float mottle = vn(c * 6.0 + seed) * 0.6 + vn(c * 17.0 - seed) * 0.4;
                	float patch = smoothstep(front + 0.02, front - 0.25, rr) * smoothstep(0.25, 0.75, mottle) * (0.6 + 0.4 * streak);
                	float foam = (ring * 0.9 + patch * 0.7) * strength * fade;
                	// G: the ocean turns churn above ~0.2 into solid white water, so a filled disc of churn read as a flat white
                	// plate. Keep a faint calm slick over the whole area and put the churn only in the mottled patch.
                	float slick = smoothstep(min(front * 1.35, 1.0), front * 0.8, rr) * 0.07 * fade + patch * churn * 0.3 * fade;
                	ALBEDO = vec3(foam, slick, 0.0);
                }
                """,
        };
        _m = new ShaderMaterial { Shader = _shader };
        _m.SetShaderParameter("strength", Strength);
        _m.SetShaderParameter("churn", Churn);
        _m.SetShaderParameter("seed", (float)GD.RandRange(0.0, 100.0));
        float size = Radius * 2.6f;
        Mesh = new PlaneMesh { Size = new Vector2(size, size) };
        MaterialOverride = _m;
        Layers = 1u << (WakeSystem.WakeLayer - 1);
        CastShadow = ShadowCastingSetting.Off;
    }

    public override void _Process(double delta)
    {
        _t += (float)delta;
        // ring races out and slows (fraction of the mesh half-size; the full radius is at 1/1.3)
        float front = (1f - Mathf.Exp(-_t / Mathf.Max(GrowTime * 0.4f, 0.01f))) / 1.3f;
        // fresh foam holds, then thins; the last third of the life fades to nothing
        float x = _t / Mathf.Max(Life, 0.1f);
        float fade = Mathf.Clamp((1f - x) / 0.65f, 0f, 1f) * Mathf.Lerp(1f, 0.55f, Mathf.Clamp(x * 2f, 0f, 1f));
        _m.SetShaderParameter("front", front);
        _m.SetShaderParameter("fade", fade);
        if (_t > Life) QueueFree();
    }
}
