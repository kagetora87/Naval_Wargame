using System.Collections.Generic;
using Godot;
using NavalWargame.Water;

namespace NavalWargame.Ships;

/// <summary>
/// Renders every ship's wake top-down into one texture around the camera focus. The ocean shader
/// samples it as foam (R = foam, G = churned centre). One draw per ship, so cost scales gently with
/// fleet size and is independent of the ocean resolution.
/// </summary>
public partial class WakeSystem : Node3D
{
    public const int WakeLayer = 20;
    private const float KelvinTan = 0.3536f; // tan(19.47 deg)

    [Export] public int TextureSize = 1024;
    public Ocean Ocean;

    public readonly List<Ship> Ships = new();
    public Vector3 Focus = Vector3.Zero;
    public float Coverage = 2000f;

    private readonly SubViewport _viewport = new();
    private readonly Camera3D _cam = new();
    private readonly Dictionary<Ship, MeshInstance3D> _meshes = new();
    private readonly ShaderMaterial _mat = new();
    private readonly List<TrailPoint> _pts = new();

    public override void _Ready()
    {
        _viewport.Size = new Vector2I(TextureSize, TextureSize);
        _viewport.RenderTargetUpdateMode = SubViewport.UpdateMode.Always;
        _viewport.TransparentBg = false;
        _viewport.Msaa3D = Viewport.Msaa.Disabled;
        _viewport.PositionalShadowAtlasSize = 0;
        AddChild(_viewport);

        _cam.Environment = new Environment
        {
            BackgroundMode = Environment.BGMode.Color,
            BackgroundColor = Colors.Black,
            TonemapMode = Environment.ToneMapper.Linear,
            AmbientLightSource = Environment.AmbientSource.Disabled,
        };
        _cam.Projection = Camera3D.ProjectionType.Orthogonal;
        _cam.CullMask = 1u << (WakeLayer - 1);
        _cam.Near = 1f;
        _cam.Far = 2000f;
        _cam.Rotation = new Vector3(-Mathf.Pi * 0.5f, 0f, 0f);
        _viewport.AddChild(_cam);

        _mat.Shader = new Shader
        {
            Code = """
                shader_type spatial;
                render_mode unshaded, blend_add, cull_disabled, depth_draw_never, depth_test_disabled, fog_disabled, shadows_disabled;
                void fragment() {
                	ALBEDO = COLOR.rgb;
                }
                """,
        };
        Ocean?.Material.SetShaderParameter("wake_tex", _viewport.GetTexture());
    }

    public void AddShip(Ship ship)
    {
        Ships.Add(ship);
        var mi = new MeshInstance3D
        {
            Mesh = new ImmediateMesh(),
            Layers = 1u << (WakeLayer - 1),
            MaterialOverride = _mat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            CustomAabb = new Aabb(new Vector3(-1e5f, -10, -1e5f), new Vector3(2e5f, 20, 2e5f)),
            TopLevel = true,
        };
        AddChild(mi);
        _meshes[ship] = mi;
    }

    public override void _Process(double delta)
    {
        float texel = Coverage / TextureSize;
        var center = new Vector3(Mathf.Snapped(Focus.X, texel), 500f, Mathf.Snapped(Focus.Z, texel));
        _cam.Size = Coverage;
        _cam.GlobalPosition = center;
        Ocean?.Material.SetShaderParameter("wake_rect",
            new Vector4(center.X - Coverage * 0.5f, center.Z - Coverage * 0.5f, Coverage, Coverage));
        foreach (Ship ship in Ships)
            Rebuild(ship);
    }

    private void Rebuild(Ship ship)
    {
        var im = (ImmediateMesh)_meshes[ship].Mesh;
        im.ClearSurfaces();
        if (ship.Trail.Count < 2) return;
        float now = ship.Time;
        float sternToBow = ship.Length * 0.9f;
        Vector3 fwd = ship.Forward;
        Vector3 side = fwd.Cross(Vector3.Up).Normalized();
        im.SurfaceBegin(Mesh.PrimitiveType.Triangles);
        // Connect the newest trail point to the live stern position so the wake never detaches.
        _pts.Clear();
        _pts.Add(new TrailPoint(ship.GlobalPosition - fwd * ship.Length * 0.45f, side, now));
        _pts.AddRange(ship.Trail);
        for (int i = 0; i < _pts.Count - 1; i++)
        {
            TrailPoint a = _pts[i], b = _pts[i + 1];
            float ageA = now - a.T, ageB = now - b.T;
            // Turbulent centre strip.
            float wa = ship.Beam * 0.42f + ageA * 0.55f;
            float wb = ship.Beam * 0.42f + ageB * 0.55f;
            var ca = new Color(0.8f * Mathf.Exp(-ageA / 40f), Mathf.Exp(-ageA / 9f), 0f);
            var cb = new Color(0.8f * Mathf.Exp(-ageB / 40f), Mathf.Exp(-ageB / 9f), 0f);
            Strip(im, a.P, a.Side, 0f, wa, ca, b.P, b.Side, 0f, wb, cb);
            // Kelvin arms.
            float da = ageA * ship.Speed + sternToBow;
            float db = ageB * ship.Speed + sternToBow;
            var armA = new Color(0.65f * Mathf.Exp(-ageA / 30f), 0f, 0f);
            var armB = new Color(0.65f * Mathf.Exp(-ageB / 30f), 0f, 0f);
            foreach (float sgn in new[] { -1f, 1f })
                Strip(im, a.P, a.Side, sgn * da * KelvinTan, 4f + da * 0.05f, armA,
                    b.P, b.Side, sgn * db * KelvinTan, 4f + db * 0.05f, armB);
        }
        // Bow wave: two foam wedges peeling off the bow along the hull. Each wedge ends exactly where
        // its Kelvin arm starts (stern point, same offset, width and intensity), so the two read as
        // one unbroken line.
        Vector3 bow = ship.GlobalPosition + fwd * ship.Length * 0.5f;
        bow.Y = 0f;
        Vector3 stern = _pts[0].P;
        float armOffset0 = sternToBow * KelvinTan;
        float armWidth0 = 4f + sternToBow * 0.05f;
        var armColor0 = new Color(0.65f, 0f, 0f);
        foreach (float sgn in new[] { -1f, 1f })
        {
            Vector3 mid = bow - fwd * ship.Length * 0.3f + side * sgn * (ship.Beam * 0.5f + 3f);
            Vector3 aft = stern + side * sgn * armOffset0;
            Strip(im, bow, side, 0f, 2f, new Color(1f, 0.6f, 0f), mid, side, 0f, 4.5f, new Color(0.9f, 0.3f, 0f));
            Strip(im, mid, side, 0f, 4.5f, new Color(0.9f, 0.3f, 0f), aft, side, 0f, armWidth0, armColor0);
        }
        im.SurfaceEnd();
    }

    /// <summary>One soft-edged segment: 3 vertices across (edge, centre, edge) with zero intensity at the edges.</summary>
    private static void Strip(ImmediateMesh im, Vector3 pa, Vector3 sa, float oa, float wa, Color ca,
        Vector3 pb, Vector3 sb, float ob, float wb, Color cb)
    {
        Vector3 a0 = pa + sa * (oa - wa), a1 = pa + sa * oa, a2 = pa + sa * (oa + wa);
        Vector3 b0 = pb + sb * (ob - wb), b1 = pb + sb * ob, b2 = pb + sb * (ob + wb);
        var z = new Color(0, 0, 0);
        Tri(im, a0, z, a1, ca, b1, cb);
        Tri(im, a0, z, b1, cb, b0, z);
        Tri(im, a1, ca, a2, z, b2, z);
        Tri(im, a1, ca, b2, z, b1, cb);
    }

    private static void Tri(ImmediateMesh im, Vector3 p0, Color c0, Vector3 p1, Color c1, Vector3 p2, Color c2)
    {
        im.SurfaceSetColor(c0); im.SurfaceAddVertex(p0);
        im.SurfaceSetColor(c1); im.SurfaceAddVertex(p1);
        im.SurfaceSetColor(c2); im.SurfaceAddVertex(p2);
    }
}
