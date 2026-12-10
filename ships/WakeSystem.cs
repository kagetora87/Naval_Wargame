using Array = System.Array;
using System.Collections.Generic;
using System.Runtime.InteropServices;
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
    /// <summary>Render layer of the fine wake (small planing craft), drawn into its own high-resolution texture.</summary>
    public const int FineWakeLayer = 19;
    private const float KelvinTan = 0.3536f; // tan(19.47 deg)

    [Export] public int TextureSize = 1024;
    public Ocean Ocean;

    public readonly List<Ship> Ships = new();
    public Vector3 Focus = Vector3.Zero;
    public float Coverage = 2000f;
    /// <summary>World rect (x, z, size x, size z) the wake texture covers this frame.</summary>
    public Vector4 Rect { get; private set; }
    public ViewportTexture Texture => _viewport.GetTexture();
    /// <summary>Side of the fine wake texture's square around the focus (m). Small craft wakes are a metre or two wide,
    /// far below the main texture's 1.5-12 m texels, so they get their own texture over a smaller area.</summary>
    public float FineCoverage = 400f;
    /// <summary>World rect (x, z, size x, size z) the fine wake texture covers this frame (size 0 = none).</summary>
    public Vector4 FineRect { get; private set; }
    public ViewportTexture FineTexture => _fineViewport.GetTexture();

    private readonly SubViewport _viewport = new();
    private readonly Camera3D _cam = new();
    private readonly Dictionary<Ship, MeshInstance3D> _meshes = new();
    private readonly SubViewport _fineViewport = new();
    private readonly Camera3D _fineCam = new();
    private readonly Dictionary<Ship, MeshInstance3D> _fineMeshes = new();
    private MeshInstance3D _torpedoFineMesh;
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

        _fineViewport.Size = new Vector2I(TextureSize, TextureSize);
        _fineViewport.RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled;   // on only while a planing craft exists
        _fineViewport.TransparentBg = false;
        _fineViewport.Msaa3D = Viewport.Msaa.Disabled;
        _fineViewport.PositionalShadowAtlasSize = 0;
        AddChild(_fineViewport);
        _fineCam.Environment = _cam.Environment;
        _fineCam.Projection = Camera3D.ProjectionType.Orthogonal;
        _fineCam.CullMask = 1u << (FineWakeLayer - 1);
        _fineCam.Near = 1f;
        _fineCam.Far = 2000f;
        _fineCam.Rotation = _cam.Rotation;
        _fineViewport.AddChild(_fineCam);
        Ocean?.Material.SetShaderParameter("wake_fine_tex", _fineViewport.GetTexture());
        Ocean?.Material.SetShaderParameter("fine_hump_scale", FineHumpScale);
        Ocean?.Material.SetShaderParameter("wake_fine_rect", Vector4.Zero);

        _torpedoFineMesh = new MeshInstance3D
        {
            Name = "TorpedoFineWakeMesh",
            Mesh = new ArrayMesh(),
            MaterialOverride = _mat,
            Layers = 1u << (FineWakeLayer - 1),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            ExtraCullMargin = 50000f,
        };
        AddChild(_torpedoFineMesh);
    }

    public void ClearShips()
    {
        foreach (var mi in _meshes.Values)
            if (mi != null && IsInstanceValid(mi)) mi.QueueFree();
        foreach (var mi in _fineMeshes.Values)
            if (mi != null && IsInstanceValid(mi)) mi.QueueFree();
        _meshes.Clear();
        _fineMeshes.Clear();
        _buf.Clear();
        Ships.Clear();
    }

    public void AddShip(Ship ship)
    {
        Ships.Add(ship);
        var mi = new MeshInstance3D
        {
            Mesh = new ArrayMesh(),
            Layers = 1u << (WakeLayer - 1),
            MaterialOverride = _mat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            CustomAabb = new Aabb(new Vector3(-1e5f, -10, -1e5f), new Vector3(2e5f, 20, 2e5f)),
            TopLevel = true,
        };
        AddChild(mi);
        _meshes[ship] = mi;
        if (ship is Planing.PlaningCraft)
        {
            var fm = (MeshInstance3D)mi.Duplicate();
            fm.Mesh = new ArrayMesh();
            fm.Layers = 1u << (FineWakeLayer - 1);
            AddChild(fm);
            _fineMeshes[ship] = fm;
        }
    }

    public override void _Process(double delta)
    {
        float texel = Coverage / TextureSize;
        var center = new Vector3(Mathf.Snapped(Focus.X, texel), 500f, Mathf.Snapped(Focus.Z, texel));
        _cam.Size = Coverage;
        _cam.GlobalPosition = center;
        Rect = new Vector4(center.X - Coverage * 0.5f, center.Z - Coverage * 0.5f, Coverage, Coverage);
        Ocean?.Material.SetShaderParameter("wake_rect", Rect);
        bool hasTorps = Weapons.Torpedo.Torpedo.All.Count > 0;
        bool fine = _fineMeshes.Count > 0 || hasTorps;
        _fineViewport.RenderTargetUpdateMode = fine ? SubViewport.UpdateMode.Always : SubViewport.UpdateMode.Disabled;
        if (fine)
        {
            float ft = FineCoverage / TextureSize;
            var fc = new Vector3(Mathf.Snapped(Focus.X, ft), 500f, Mathf.Snapped(Focus.Z, ft));
            _fineCam.Size = FineCoverage;
            _fineCam.GlobalPosition = fc;
            FineRect = new Vector4(fc.X - FineCoverage * 0.5f, fc.Z - FineCoverage * 0.5f, FineCoverage, FineCoverage);
        }
        else FineRect = Vector4.Zero;
        Ocean?.Material.SetShaderParameter("wake_fine_rect", FineRect);
        // Geometry is built in C# lists and handed to the engine in one call per ship: per-vertex
        // ImmediateMesh calls cost ~10 ms of CPU a frame for a fleet at speed.
        for (int si = Ships.Count - 1; si >= 0; si--)
        {
            Ship ship = Ships[si];
            if (ship == null || !IsInstanceValid(ship))
            {
                Ships.RemoveAt(si);
                if (ship != null && _fineMeshes.Remove(ship, out var gone) && IsInstanceValid(gone))
                {
                    _buf.Remove((ArrayMesh)gone.Mesh);
                    gone.QueueFree();
                }
                continue;
            }
            if (ship is Planing.PlaningCraft pc && _fineMeshes.TryGetValue(ship, out var fmi))
            {
                // The trail is fixed in the world and only ages: rebuilding every 2nd (near) or 4th (far) frame, staggered
                // per craft, halves to quarters the CPU cost (2-3 ms a frame for 8 craft, measured js7).
                Camera3D wcam = GetViewport()?.GetCamera3D();
                float wd = wcam != null ? wcam.GlobalPosition.DistanceTo(pc.GlobalPosition) : 0f;
                ulong every = wd < 250f ? 2UL : 4UL;
                if ((Engine.GetProcessFrames() + pc.GetInstanceId()) % every != 0) { ((ArrayMesh)_meshes[ship].Mesh).ClearSurfaces(); continue; }
                long perf0 = Planing.PlaningPerf.Now;
                _geo.Clear();
                RebuildPlaning(pc, _geo);
                FadeForFog(ship, _geo);
                Commit((ArrayMesh)fmi.Mesh, _geo);
                Planing.PlaningPerf.Wake += Planing.PlaningPerf.Ms(perf0);
                ((ArrayMesh)_meshes[ship].Mesh).ClearSurfaces();
                continue;
            }
            _geo.Clear();
            Rebuild(ship, _geo);
            FadeForFog(ship, _geo);
            if (ship == Ships[0])
            {
                foreach ((Vector3 p, Color c) in Calibration)
                {
                    // Flat-topped square so the centre texel holds exactly the written value.
                    Vector3 a = p + new Vector3(-20, 0, -20), b = p + new Vector3(20, 0, -20), d = p + new Vector3(-20, 0, 20), e = p + new Vector3(20, 0, 20);
                    Tri(_geo, a, c, b, c, e, c);
                    Tri(_geo, a, c, e, c, d, c);
                }
            }
            Commit((ArrayMesh)_meshes[ship].Mesh, _geo);
        }

        // High-resolution torpedo bubble-slick wakes on the FineWakeLayer (adapted from planing fine-wake layer)
        if (_torpedoFineMesh != null && IsInstanceValid(_torpedoFineMesh))
        {
            _geo.Clear();
            if (hasTorps) RebuildTorpedoWakes(_geo);
            Commit((ArrayMesh)_torpedoFineMesh.Mesh, _geo);
        }
    }

    private static void FadeForFog(Ship ship, WakeGeo geo)
    {
        if (ship.Shown >= 1f) return;
        // fog of war: the wake fades with its ship. Squared, because the ocean's foam saturates: half the wake
        // strength is still nearly full white at the stern.
        float k = ship.Shown * ship.Shown;
        for (int i = 0; i < geo.C.Count; i++) geo.C[i] *= k;
    }

    /// <summary>Triangle list being built for one ship this frame.</summary>
    private sealed class WakeGeo
    {
        public readonly List<Vector3> V = new();
        public readonly List<Color> C = new();
        public void Clear() { V.Clear(); C.Clear(); }
    }

    private readonly WakeGeo _geo = new();
    private readonly Godot.Collections.Array _arrays = MakeArrays();

    private static Godot.Collections.Array MakeArrays()
    {
        var a = new Godot.Collections.Array();
        a.Resize((int)Mesh.ArrayType.Max);
        return a;
    }

    /// <summary>Per-ship vertex buffers, reused every frame. They used to be fresh ToArray() copies (~280 KB a ship
    /// a frame, 2.3 MB for the fleet), which forced a 100 ms full garbage collection every 3-4 s: visible stutter.</summary>
    private readonly Dictionary<ArrayMesh, (Vector3[] V, Color[] C)> _buf = new();

    private void Commit(ArrayMesh mesh, WakeGeo geo)
    {
        mesh.ClearSurfaces();
        int n = geo.V.Count;
        if (n == 0) return;
        if (!_buf.TryGetValue(mesh, out var b) || b.V.Length < n)
        {
            // grow in powers of two (whole triangles) so a growing wake reallocates only a few times
            int tris = 64;
            while (tris * 3 < n) tris *= 2;
            b = (new Vector3[tris * 3], new Color[tris * 3]);
            _buf[mesh] = b;
        }
        CollectionsMarshal.AsSpan(geo.V).CopyTo(b.V);
        CollectionsMarshal.AsSpan(geo.C).CopyTo(b.C);
        // unused tail: zero-area triangles (all corners on one point) draw nothing under additive blending
        Array.Fill(b.V, geo.V[0], n, b.V.Length - n);
        Array.Fill(b.C, default(Color), n, b.C.Length - n);
        _arrays[(int)Mesh.ArrayType.Vertex] = b.V;
        _arrays[(int)Mesh.ArrayType.Color] = b.C;
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, _arrays);
    }

    /// <summary>Test only: flat colour squares written into the wake texture to measure its encoding.</summary>
    public readonly List<(Vector3 P, Color C)> Calibration = new();

    private void Rebuild(Ship ship, WakeGeo im)
    {
        if (ship.Trail.Count < 2) return;
        if (ship.Shown <= 0f) return;        // fog of war: a ship that is not seen leaves no wake on screen
        float now = ship.Time;
        float sternToBow = ship.Length * 0.9f;
        Vector3 fwd = ship.Forward;
        Vector3 side = fwd.Cross(Vector3.Up).Normalized();
        // Connect the newest trail point to the live stern position so the wake never detaches.
        _pts.Clear();
        _pts.Add(new TrailPoint(ship.GlobalPosition - fwd * ship.Length * 0.45f, side, now, ship.Odometer));
        _pts.AddRange(ship.Trail);
        float seed = ship.Length * 13.7f; // per-ship variation
        float v = Mathf.Max(ship.Speed, 1f);
        // Diverging-wave crest spacing behind the ship (wavelength of waves travelling at ~55 deg).
        float featherSpacing = Mathf.Max(12f, Mathf.Tau * v * v * 0.33f / 9.81f);
        for (int i = 0; i < _pts.Count - 1; i++)
        {
            TrailPoint a = _pts[i], b = _pts[i + 1];
            float ageA = now - a.T, ageB = now - b.T;
            // Turbulent centre wake: width and strength vary along its length and it meanders a little
            // as it ages, so it reads as churned water rather than a ruled band.
            float wa = (ship.Beam * 0.62f + ageA * 0.85f) * (0.75f + 0.5f * Noise(a.D / 34f + seed));
            float wb = (ship.Beam * 0.62f + ageB * 0.85f) * (0.75f + 0.5f * Noise(b.D / 34f + seed));
            float ma = (Noise(a.D / 70f + seed + 5f) - 0.5f) * Mathf.Min(ageA * 0.25f, 9f);
            float mb = (Noise(b.D / 70f + seed + 5f) - 0.5f) * Mathf.Min(ageB * 0.25f, 9f);
            float ka = 0.65f + 0.35f * Noise(a.D / 22f + seed + 11f), kb = 0.65f + 0.35f * Noise(b.D / 22f + seed + 11f);
            var ca = new Color(0.8f * ka * Mathf.Exp(-ageA / 40f), Mathf.Exp(-ageA / 9f), 0f);
            var cb = new Color(0.8f * kb * Mathf.Exp(-ageB / 40f), Mathf.Exp(-ageB / 9f), 0f);
            StripFlat(im, a.P, a.Side, ma, wa, ca, b.P, b.Side, mb, wb, cb);
            // Slick: a wide band of smoothed water around the wake (low G; the ocean shader damps
            // small ripples there). Low enough that it never turns into churn foam.
            float sa = ship.Beam * 1.5f + ageA * 0.6f, sb = ship.Beam * 1.5f + ageB * 0.6f;
            Strip(im, a.P, a.Side, ma, sa, new Color(0f, SlickG * Mathf.Exp(-ageA / 60f), 0f),
                b.P, b.Side, mb, sb, new Color(0f, SlickG * Mathf.Exp(-ageB / 60f), 0f));
            // Kelvin arms: only faint, broken foam (the arms are mostly waves, see the crests below).
            float da = ship.Odometer - a.D + sternToBow;
            float db = ship.Odometer - b.D + sternToBow;
            foreach (float sgn in new[] { -1f, 1f })
            {
                float na = Noise(a.D / 18f + seed + sgn * 31f), nb = Noise(b.D / 18f + seed + sgn * 31f);
                var armA = new Color(ArmFoam * Mathf.Exp(-ageA / 14f) * (0.3f + 0.9f * na), 0f, 0f);
                var armB = new Color(ArmFoam * Mathf.Exp(-ageB / 14f) * (0.3f + 0.9f * nb), 0f, 0f);
                Strip(im, a.P, a.Side, sgn * da * KelvinTan, (3f + da * 0.035f) * (0.7f + 0.6f * na), armA,
                    b.P, b.Side, sgn * db * KelvinTan, (3f + db * 0.035f) * (0.7f + 0.6f * nb), armB);
            }
            // Diverging wave crests ("feathers") along each arm: short ridges running back from the
            // cusp line toward the track at ~55 deg, as surface height (B) so they light as ripples.
            if (Mathf.FloorToInt(a.D / featherSpacing) != Mathf.FloorToInt(b.D / featherSpacing))
            {
                Vector3 trackFwd = Vector3.Up.Cross(a.Side).Normalized();
                foreach (float sgn in new[] { -1f, 1f })
                {
                    // Irregular, like real crests in a seaway: jitter height, angle and length.
                    float j1 = Noise(a.D / 7.3f + sgn * 3.1f + seed), j2 = Noise(a.D / 5.1f + sgn * 9.7f + seed);
                    float h = 1.5f * Mathf.Exp(-ageA / 45f) * Mathf.Clamp(v / 8f, 0.2f, 1.2f) * (0.5f + j1);
                    float ang = Mathf.DegToRad(55f + (j2 - 0.5f) * 20f);
                    Vector3 cusp = a.P + a.Side * (sgn * da * KelvinTan);
                    Vector3 dir = (-a.Side * sgn * Mathf.Sin(ang) - trackFwd * Mathf.Cos(ang)).Normalized();
                    Vector3 dirSide = dir.Cross(Vector3.Up).Normalized();
                    float len = da * KelvinTan * (0.3f + 0.45f * j2);
                    var top = new Color(0f, 0f, h / HumpScale);
                    var tail = new Color(0f, 0f, h * 0.25f / HumpScale);
                    Strip(im, cusp, dirSide, 0f, 2.5f + da * 0.01f, top, cusp + dir * len, dirSide, 0f, 4f + da * 0.02f, tail);
                }
            }
        }
        // Bow wave: a band hugging the hull's waterline from the stem, curling off the shoulder and
        // fading by midships, with a low raised crest (B). It then runs, faint, into the Kelvin arm.
        Vector3 stern = _pts[0].P;
        float armOffset0 = sternToBow * KelvinTan;
        float armWidth0 = 3f + sternToBow * 0.035f;
        var armColor0 = new Color(ArmFoam * 0.7f, 0f, 0f);
        float speedK = Mathf.Clamp(v / 11f, 0.2f, 1.3f);
        foreach (float sgn in new[] { -1f, 1f })
        {
            const int steps = 18;
            Vector3 prevP = default;
            float prevO = 0f, prevW = 0f;
            Color prevC = default;
            for (int s = 0; s <= steps; s++)
            {
                float t = Mathf.Lerp(0.995f, 0.02f, (float)s / steps); // hull station (1 = stem)
                float back = 0.995f - t;
                Vector3 p = ship.GlobalPosition + fwd * (ship.Length * (t - 0.5f));
                p.Y = 0f;
                // Hugs the hull, curling off the shoulder; aft it widens to ~0.45 beam per side.
                float o = sgn * (ship.HalfBeamAt(t) + 2.5f + Mathf.Min(back * back * ship.Length * 0.25f, ship.Beam * 0.3f));
                float w = 3.5f + Mathf.Min(back * 16f, ship.Beam * 0.25f);
                float n = Noise(ship.Odometer / 9f + s * 0.7f + sgn * 17f + seed);
                // Strongest at the shoulder, fading by midships; flickers with the hull's passage.
                // Strongest from the shoulder back, then thinning toward midships.
                float k = Mathf.SmoothStep(0f, 0.06f, back) * Mathf.Lerp(1f, 0.45f, Mathf.SmoothStep(0.1f, 0.6f, back)) * speedK;
                var c = new Color(Mathf.Min(k * (0.55f + 0.6f * n), 1f), 0.35f * k, 0.9f * k * speedK / HumpScale);
                if (s > 0) Strip(im, prevP, side, prevO, prevW, prevC, p, side, o, w, c);
                prevP = p; prevO = o; prevW = w; prevC = c;
            }
            Strip(im, prevP, side, prevO, prevW, prevC, stern, side, sgn * armOffset0, armWidth0, armColor0);
        }
        // Spray foam patches (R foam, G churn) and the stern hump (B = height / HumpScale).
        if (ship.Spray != null)
        {
            foreach (FoamStamp s in ship.Spray.Stamps)
            {
                float age = now - s.T;
                float k = s.Strength * Mathf.Exp(-age / 5f) * Mathf.SmoothStep(0f, 0.3f, age);
                Vector3 sSide = s.Forward.Cross(Vector3.Up).Normalized();
                Blob(im, s.P, s.Forward * (s.Length * 0.5f), sSide * (s.Width * 0.5f * (1f + age * 0.06f)),
                    new Color(k, k * 0.6f, 0f));
            }
            float R = Mathf.Min(ship.Spray.Rooster, 1f);
            float churn = Mathf.Clamp(ship.Speed / 8f, 0f, 1f);
            if (churn > 0.01f)
            {
                float humpAft = ship.Length * Mathf.Lerp(0.06f, 0.12f, R);
                Vector3 c = ship.GlobalPosition + fwd * (-ship.Length * 0.5f - humpAft);
                c.Y = 0f;
                float h = R > 0.001f ? (1f + 4f * R) * R : 0f; // spec: height 1 + 4R m, faded in with R
                Blob(im, c, fwd * (ship.Length * Mathf.Lerp(0.08f, 0.15f, R) * 0.5f), side * (ship.Beam * 0.35f),
                    new Color((0.7f + 0.3f * R) * churn, churn, h / HumpScale));
            }
        }
    }

    /// <summary>Linear G of the calm slick around a wake (churn foam needs G well above this).</summary>
    private const float SlickG = 0.1f;

    /// <summary>Flat-topped segment: full intensity across the inner 65% so wide wakes keep their width.</summary>
    private static void StripFlat(WakeGeo im, Vector3 pa, Vector3 sa, float oa, float wa, Color ca,
        Vector3 pb, Vector3 sb, float ob, float wb, Color cb)
    {
        const float core = 0.65f;
        var z = new Color(0, 0, 0);
        // Across the wake: edge (0) - shoulder (full) - shoulder (full) - edge (0).
        Vector3 a0 = pa + sa * (oa - wa), a1 = pa + sa * (oa - wa * core), a2 = pa + sa * (oa + wa * core), a3 = pa + sa * (oa + wa);
        Vector3 b0 = pb + sb * (ob - wb), b1 = pb + sb * (ob - wb * core), b2 = pb + sb * (ob + wb * core), b3 = pb + sb * (ob + wb);
        Tri(im, a0, z, a1, ca, b1, cb); Tri(im, a0, z, b1, cb, b0, z);
        Tri(im, a1, ca, a2, ca, b2, cb); Tri(im, a1, ca, b2, cb, b1, cb);
        Tri(im, a2, ca, a3, z, b3, z); Tri(im, a2, ca, b3, z, b2, cb);
    }

    /// <summary>Peak foam on the Kelvin arms (they are mostly waves, not foam).</summary>
    private const float ArmFoam = 0.32f;

    /// <summary>Smooth 1D value noise in 0-1.</summary>
    private static float Noise(float x)
    {
        int i = Mathf.FloorToInt(x);
        float f = x - i;
        f = f * f * (3f - 2f * f);
        return Mathf.Lerp(Hash(i), Hash(i + 1), f);
    }

    private static float Hash(int n)
    {
        uint h = (uint)n * 747796405u + 2891336453u;
        h = ((h >> (int)((h >> 28) + 4u)) ^ h) * 277803737u;
        h = (h >> 22) ^ h;
        return (h & 0xFFFFFF) / (float)0xFFFFFF;
    }

    /// <summary>Metres of stern hump per unit of the wake texture's B channel (matches the ocean shader).</summary>
    public const float HumpScale = 6f;

    /// <summary>Soft ellipse: full colour at the centre falling to zero at the rim.</summary>
    private static void Blob(WakeGeo im, Vector3 c, Vector3 halfFwd, Vector3 halfSide, Color col)
    {
        const int seg = 16;
        var z = new Color(0, 0, 0);
        for (int i = 0; i < seg; i++)
        {
            float a0 = Mathf.Tau * i / seg, a1 = Mathf.Tau * (i + 1) / seg;
            Vector3 p0 = c + halfFwd * Mathf.Cos(a0) + halfSide * Mathf.Sin(a0);
            Vector3 p1 = c + halfFwd * Mathf.Cos(a1) + halfSide * Mathf.Sin(a1);
            Tri(im, c, col, p0, z, p1, z);
        }
    }

    /// <summary>One soft-edged segment: 3 vertices across (edge, centre, edge) with zero intensity at the edges.</summary>
    private static void Strip(WakeGeo im, Vector3 pa, Vector3 sa, float oa, float wa, Color ca,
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

    private static void Tri(WakeGeo im, Vector3 p0, Color c0, Vector3 p1, Color c1, Vector3 p2, Color c2)
    {
        im.V.Add(p0); im.C.Add(c0);
        im.V.Add(p1); im.C.Add(c1);
        im.V.Add(p2); im.C.Add(c2);
    }
}
