using System.Linq;
using System;
using System.Collections.Generic;
using Godot;
using NavalWargame.Ships;

namespace NavalWargame.Weapons.Damage;

public enum HullMetal { Steel, Aluminium }

/// <summary>How big a mark a weapon leaves (spec docs/specs/impact_hole_design_spec.md section 2).</summary>
public sealed class HoleSpec
{
    /// <summary>Heat glow of a steel edge: brightness (1 = missile warhead) and how many times faster it cools.</summary>
    public float Glow = 1f, GlowRate = 1f;
    public string Name = "heavy";
    public float DiameterMin = 2.5f, DiameterMax = 3.5f;
    public float AspectMin = 1.0f, AspectMax = 1.5f;
    public bool Penetrates = true;
    public int PetalsMin = 6, PetalsMax = 9;
    public float PetalLenMin = 0.4f, PetalLenMax = 0.7f;   // fraction of R
    public float InwardMin = 0.65f, InwardMax = 0.8f;       // share of petals bent in
    public float RadialC = 4.5f;                             // scorch halo outer radius, R
    public float StreakMin = 6f, StreakMax = 10f;            // R
    public float Smoke = 1f, Fire = 1f;
    public int SecondaryMin = 3, SecondaryMax = 5;
    public bool Vent = true;                                 // blast vent breach above (delay fuze)
    public string Cavity = "Heavy";
    public float FireDuration = 240f;

    /// <summary>NSM-class anti-ship missile (120 kg warhead, delay fuze).</summary>
    public static HoleSpec HeavyMissile() => new();

    /// <summary>Hellfire-class missile (9 kg warhead).</summary>
    public static HoleSpec LightMissile() => new()
    {
        Name = "light", DiameterMin = 0.5f, DiameterMax = 0.8f, AspectMax = 1.3f, PetalsMin = 4, PetalsMax = 6, PetalLenMin = 0.3f, PetalLenMax = 0.6f,
        InwardMin = 1f, InwardMax = 1f, RadialC = 5f, StreakMin = 6f, StreakMax = 9f, Smoke = 0.2f, Fire = 0.2f, SecondaryMin = 0, SecondaryMax = 1,
        Vent = false, Cavity = "Light", FireDuration = 60f,
    };

    /// <summary>57 mm shell: small, skin only. Holes vs dents are decided per hit by the caller.</summary>
    public static HoleSpec Gun() => new()
    {
        Name = "gun", DiameterMin = 0.1f, DiameterMax = 0.3f, AspectMax = 1.2f, PetalsMin = 0, PetalsMax = 0, InwardMin = 1f, InwardMax = 1f,
        RadialC = 2.5f, StreakMin = 2f, StreakMax = 4f, Smoke = 0f, Fire = 0f, SecondaryMin = 0, SecondaryMax = 0, Vent = false, Cavity = "Light",
        FireDuration = 0f,
        Glow = 0.35f, GlowRate = 8f,      // a 0.45 kg burst: the edge is dull red for a few seconds, not a lamp for a minute
    };

    /// <summary>Any other warhead: diameter = 0.18 x kg^0.59 (spec estimate), everything else scaled from the heavy class.</summary>
    public static HoleSpec ForWarhead(float kg)
    {
        float d = 0.18f * Mathf.Pow(kg, 0.59f);
        var s = d > 1.6f ? HeavyMissile() : LightMissile();
        s.DiameterMin = d * 0.85f;
        s.DiameterMax = d * 1.15f;
        float k = Mathf.Clamp(d / 3f, 0.05f, 2f);
        s.Smoke = s.Fire = k;
        return s;
    }
}

/// <summary>
/// A real hole in a ship: the hull opening (stencil cut, see <see cref="HoleShaders"/>), the burnt compartment
/// behind it, torn petals bent in (and some blown out), steel edges that glow and cool or aluminium edges that
/// slump with silver runs and beads, scorch zones and an upward streak that grow while the fire burns, a warm light
/// inside, and the fire and smoke leaving through the opening. Parented to the hit mesh so it rides with the ship.
/// Local frame: X along the hull (horizontal), Y up the hull surface, Z out of the hull.
/// </summary>
public partial class ImpactHole : Node3D
{
    public Ship Ship;
    public HoleSpec Spec;
    public HullMetal Metal;
    public Vector3 FlightDir = Vector3.Forward;
    public bool Outward;            // blast vent breach: all petals blown out, no lean
    public bool FirePatch;          // secondary fire patch: scorch lead-in, then fire (aluminium slumps open)
    public float FireScale = 1f;    // fire/smoke strength multiplier (patches)
    public float StartDelay;        // patch lead-in before flames (s)
    public uint Seed;

    public float R { get; private set; }
    public float Aspect { get; private set; }
    public float Age { get; private set; }
    public ShipFire Fire { get; private set; }
    public float[] Outline => _r;

    private RandomNumberGenerator _rng;
    private float[] _r;              // root radius / R per outline sample, angle i/N * TAU from local +X
    private const int N = 96;
    private int _ref;
    private ShaderMaterial _scorch, _lip, _cavity;
    private Fx.Fx.FlashLight _light;
    private float _streakLen, _glowT = -1f;
    private bool _opened;
    private List<MeshInstance3D> _near;
    private HullProbe.Prepared[] _nearPrep;
    private Transform3D _prepXf;

    public static ImpactHole Make(Ship ship, HullProbe.Hit hit, Vector3 flightDir, HoleSpec spec, HullMetal metal, uint seed = 0, bool outward = false)
    {
        var h = new ImpactHole { Ship = ship, Spec = spec, Metal = metal, FlightDir = flightDir, Outward = outward, Seed = seed == 0 ? (uint)GD.Randi() : seed, Name = "Hole" };
        Vector3 n = hit.Normal.Normalized();
        Vector3 x = Vector3.Up.Cross(n);
        if (x.LengthSquared() < 0.01f) x = flightDir.Cross(n);      // deck hit: X across the flight path
        x = x.Normalized();
        Vector3 y = n.Cross(x).Normalized();
        hit.Mesh.AddChild(h);
        h.GlobalTransform = new Transform3D(new Basis(x, y, n), hit.Point);
        h.Build();
        return h;
    }

    /// <summary>Builds a hole whose transform was set by the caller (fire patches).</summary>
    public void BuildDeferred() => Build();

    /// <summary>FX_PROFILE=1: main-thread ms of each build step.</summary>
    public string ProfLog = "";
    private System.Diagnostics.Stopwatch _sw;
    private void Mark(string step) { if (_sw != null) { ProfLog += $" {step} {_sw.Elapsed.TotalMilliseconds:0.0}"; _sw.Restart(); } }

    private void Build()
    {
        if (System.Environment.GetEnvironmentVariable("FX_PROFILE") == "1") _sw = System.Diagnostics.Stopwatch.StartNew();
        _rng = new RandomNumberGenerator { Seed = Seed };
        R = 0.5f * _rng.RandfRange(Spec.DiameterMin, Spec.DiameterMax);
        Aspect = _rng.RandfRange(Spec.AspectMin, Spec.AspectMax);
        _streakLen = _rng.RandfRange(Spec.StreakMin, Spec.StreakMax);
        _ref = HoleShaders.NextRef();
        BuildOutline();
        Mark("outline");
        _near = NearMeshes(R * Mathf.Max(Spec.RadialC, _streakLen) * 1.6f + 2f);
        _nearPrep = _near.Where(m => m.IsVisibleInTree()).Select(m => new HullProbe.Prepared(m)).ToArray();
        _prepXf = GlobalTransform;
        Mark("near");

        _scorch = HoleShaders.Scorch();
        _scorch.SetShaderParameter("outline_tex", OutlineTexture());
        _scorch.SetShaderParameter("noise_tex", Fx.Fx.Noise);
        _scorch.SetShaderParameter("blister_n", HoleTex.BlisterNormal);
        _scorch.SetShaderParameter("grain_tex", HoleTex.Grain);
        _scorch.SetShaderParameter("radial_c", Spec.RadialC);
        _scorch.SetShaderParameter("streak_len", _streakLen);
        _scorch.SetShaderParameter("aluminium", Metal == HullMetal.Aluminium ? 1f : 0f);
        _scorch.SetShaderParameter("scale_r", R);
        _scorch.SetShaderParameter("seed", (Seed % 1000) / 1000f);
        _scorch.SetShaderParameter("has_hole", FirePatch ? 0f : 1f);
        _scorch.SetShaderParameter("growth", 0f);
        // 2-4 tear cracks running out from the lip (the only sharp features; spec 3)
        int nc = FirePatch ? 0 : _rng.RandiRange(2, 4);
        var cr = new Vector4[4];
        for (int k = 0; k < 4; k++) cr[k] = k < nc ? new Vector4(_rng.Randf() * Mathf.Tau, _rng.RandfRange(0.2f, 0.5f), _rng.RandfRange(-0.25f, 0.25f), 1f) : Vector4.Zero;
        _scorch.SetShaderParameter("cracks", cr);
        BuildScorch();
        Mark("scorch");

        if (!FirePatch) Open();
        Mark("open");
        // the streak carries on over the deck edge and up the superstructure faces in its path: a projected decal
        // (the sheet above only covers the plating the hole is in)
        _streakDecal = new Decal
        {
            Name = "HoleStreak", TextureAlbedo = HoleTex.Streak, Modulate = new Color(1, 1, 1, 0f),
            UpperFade = 0.15f, LowerFade = 0.15f, NormalFade = 0.55f, CullMask = 1,
        };
        AddChild(_streakDecal);
        UpdateStreakDir();
        Mark("decal");
    }

    /// <summary>Cuts the opening: cutters, cavity, lip, inner light. Fire patches call this at burn-through (aluminium).</summary>
    private void Open()
    {
        if (_opened) return;
        _opened = true;
        _scorch.SetShaderParameter("has_hole", 1f);
        var cut = CutterMesh();
        Mark("cutmesh");
        AddChild(new MeshInstance3D { Name = "HoleCutA", Mesh = cut, MaterialOverride = HoleShaders.CutA(_ref), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        AddChild(new MeshInstance3D { Name = "HoleCutB", Mesh = cut, MaterialOverride = HoleShaders.CutB(_ref), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        if (Spec.Cavity != "")
        {
            _cavity = HoleShaders.Cavity(_ref);
            _cavity.SetShaderParameter("albedo_tex", HoleTex.CharAlbedo);
            _cavity.SetShaderParameter("normal_tex", HoleTex.CharNormal);
            _cavity.SetShaderParameter("orm_tex", HoleTex.CharOrm);
            _cavity.SetShaderParameter("seed", (Seed % 977) / 977f);
            _cavity.SetShaderParameter("fire", 1f);
            Mark("cutmats");
            var cav = HoleTex.Cavity(Spec.Cavity, _rng.RandiRange(0, 1));
            Mark("cavitymodel");
            if (cav != null)
            {
                foreach (var mi in cav.FindChildren("*", "MeshInstance3D", true, false))
                {
                    var m = (MeshInstance3D)mi;
                    m.MaterialOverride = _cavity;
                    m.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
                    m.VisibilityRangeEnd = 1500f;
                }
                cav.Name = "HoleCavity";
                AddChild(cav);
                // model is built for R = 1 with the opening on z = 0; mirror at random so two holes differ
                float flip = _rng.Randf() < 0.5f ? -1f : 1f;
                cav.Scale = new Vector3(R * Aspect * 1.05f * flip, R * 1.05f, R);
                cav.Position = new Vector3(0, 0, 0.04f);
                cav.Rotation = new Vector3(0, 0, _rng.RandfRange(-0.08f, 0.08f));
            }
            if (R > 0.25f) _light = new Fx.Fx.FlashLight
            {
                LightColor = new Color(1f, 0.55f, 0.2f), OmniRange = R * 3.5f + 1.5f, Peak = 2f, Steady = 1.1f, Decay = 1f, Flicker = 0.45f,
                Life = Spec.FireDuration + 30f, ShadowEnabled = false, Name = "HoleGlow",
            };
            if (_light != null)
            {
                AddChild(_light);
                _light.Position = new Vector3(0, -0.3f * R, -0.55f * R);
            }
        }
        Mark("cavity+light");
        _lip = HoleShaders.Lip();
        _lip.SetShaderParameter("noise_tex", Fx.Fx.Noise);
        _lip.SetShaderParameter("detail_n", HoleTex.CrumpleNormal);
        _lip.SetShaderParameter("aluminium", Metal == HullMetal.Aluminium ? 1f : 0f);
        _lip.SetShaderParameter("scale_r", R);
        var lipMesh = LipMesh();
        if (lipMesh != null)
            AddChild(new MeshInstance3D { Name = "HoleLip", Mesh = lipMesh, MaterialOverride = _lip, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeEnd = 1500f });
        Mark("lip");
        _glowT = 0f;
    }

    /// <summary>Starts the fire and smoke that leave through this opening (heavy/light hits and burning patches).</summary>
    public ShipFire Ignite(float strength, float duration)
    {
        if (Fire != null) return Fire;
        Fire = new ShipFire { Ship = Ship, Hole = this, Strength = strength, Duration = duration, Name = "HoleFire" };
        AddChild(Fire);
        Fire.Position = new Vector3(0, 0.15f * R, -0.2f * R);
        return Fire;
    }

    // ---------------------------------------------------------------- outline ("ragged, not jagged")
    private void BuildOutline()
    {
        _r = new float[N];
        float rot = FlightRot();
        // low (2-3 lobes, 15-20 %) and mid (5-9 lobes, 6-10 %) frequencies only; nothing above 12
        int low = _rng.RandiRange(2, 3), mid = _rng.RandiRange(5, 9);
        float aLow = _rng.RandfRange(0.15f, 0.2f), aMid = _rng.RandfRange(0.06f, 0.1f);
        float pLow = _rng.Randf() * Mathf.Tau, pMid = _rng.Randf() * Mathf.Tau, pLow2 = _rng.Randf() * Mathf.Tau, pHi = _rng.Randf() * Mathf.Tau;
        int hi = _rng.RandiRange(10, 12);
        for (int i = 0; i < N; i++)
        {
            float a = i * Mathf.Tau / N;
            float c = Mathf.Cos(a - rot), s = Mathf.Sin(a - rot);
            float ell = 1f / Mathf.Sqrt(c * c / (Aspect * Aspect) + s * s);    // ellipse, long axis along the flight path
            float lobes = 1f + aLow * Mathf.Sin(low * a + pLow) * 0.7f + aLow * 0.3f * Mathf.Sin((low + 1) * a + pLow2) + aMid * Mathf.Sin(mid * a + pMid)
                + 0.04f * Mathf.Sin(hi * a + pHi);
            _r[i] = ell * lobes;
        }
        // smooth once so no corner is sharper than the spec's minimum curvature
        var t = (float[])_r.Clone();
        for (int i = 0; i < N; i++) _r[i] = 0.25f * t[(i + N - 1) % N] + 0.5f * t[i] + 0.25f * t[(i + 1) % N];
    }

    private float FlightRot()
    {
        Vector3 d = GlobalBasis.Inverse() * FlightDir;
        return Mathf.Atan2(d.Y, d.X);
    }

    public float RootAt(float angle)
    {
        float f = Mathf.PosMod(angle / Mathf.Tau, 1f) * N;
        int i = (int)f;
        float k = f - i;
        return Mathf.Lerp(_r[i % N], _r[(i + 1) % N], k);
    }

    private ImageTexture OutlineTexture()
    {
        var img = Image.CreateEmpty(N, 1, false, Image.Format.Rf);
        for (int i = 0; i < N; i++) img.SetPixel(i, 0, new Color(_r[i], 0, 0));
        return ImageTexture.CreateFromImage(img);
    }

    // ---------------------------------------------------------------- surface projection
    private List<MeshInstance3D> NearMeshes(float radius)
    {
        var list = new List<MeshInstance3D>();
        Vector3 c = GlobalPosition;
        foreach (var mi in HullProbe.Meshes(Ship))
        {
            Aabb box = mi.GlobalTransform * mi.GetAabb();
            box = box.Grow(radius);
            if (box.HasPoint(c)) list.Add(mi);
        }
        return list;
    }

    /// <summary>Local (x, y) on the tangent plane -> local point on the hull surface, or null when off the hull.</summary>
    private Vector3? Surface(float x, float y, float reach)
    {
        // the hole's transform as of the prepared meshes: the scorch sheet is cast over several frames while the ship
        // moves, and both must come from the same moment
        Transform3D xf = _prepXf;
        Vector3 n = xf.Basis.Z;
        Vector3 from = xf * new Vector3(x, y, reach);
        float best = reach * 2.2f;
        Vector3? res = null;
        // prepared meshes: the per-ray list, visibility check and transform inverses cost more than the ray itself
        // (b18: the scorch sheet's ~1,500 rays took 42-76 ms per hole on the main thread)
        foreach (var pm in _nearPrep)
        {
            var h = HullProbe.Ray(pm, from, -n, best);
            if (!h.Ok) continue;
            float d = (h.Point - from).Length();
            if (d < best) { best = d; res = xf.AffineInverse() * h.Point; }
        }
        return res;
    }

    // ---------------------------------------------------------------- meshes
    /// <summary>The scorch sheet is cast onto the hull over a few frames (at most ~3 ms of rays per frame), so a big
    /// hit doesn't freeze the game; the burn grows in from nothing anyway, so the short delay doesn't show.</summary>
    private async void BuildScorch()
    {
        var mesh = await ScorchMesh();
        if (mesh == null || !IsInstanceValid(this)) return;
        AddChild(new MeshInstance3D { Name = "HoleScorch", Mesh = mesh, MaterialOverride = _scorch, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
    }

    private async System.Threading.Tasks.Task<ArrayMesh> ScorchMesh()
    {
        float ext = Spec.RadialC * 1.2f * Mathf.Max(Aspect, 1f);
        Vector2 sd = StreakDirLocal();
        // grid covers the halo and the streak (both lean directions), in units of R
        float minX = -ext, maxX = ext, minY = -ext, maxY = ext;
        Vector2 tip = sd * (_streakLen * 1.05f);
        minX = Mathf.Min(minX, tip.X - 2.5f); maxX = Mathf.Max(maxX, tip.X + 2.5f);
        minY = Mathf.Min(minY, tip.Y - 2.5f); maxY = Mathf.Max(maxY, tip.Y + 2.5f);
        int nx = 34, ny = (int)Mathf.Clamp(34 * (maxY - minY) / (maxX - minX), 20, 60);
        var pts = new Vector3?[nx + 1, ny + 1];
        float reach = R * 2f + 1.5f;
        var budget = System.Diagnostics.Stopwatch.StartNew();
        var whole = System.Diagnostics.Stopwatch.StartNew();
        for (int j = 0; j <= ny; j++)
        {
            for (int i = 0; i <= nx; i++)
            {
                float u = Mathf.Lerp(minX, maxX, i / (float)nx), v = Mathf.Lerp(minY, maxY, j / (float)ny);
                pts[i, j] = Surface(u * R, v * R, reach);
            }
            if (budget.Elapsed.TotalMilliseconds > 3.0)
            {
                NavalWargame.Weapons.Fx.FrameProbe.Note("scorch rays", budget.Elapsed.TotalMilliseconds);
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                if (!IsInstanceValid(this) || !IsInsideTree()) return null;
                budget.Restart();
            }
        }
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        float off = 0.012f + 0.004f * R;
        float jump = Mathf.Max(0.35f * R * (maxX - minX) / nx, 0.25f);
        // a vertex next to a dropped cell fades out, so the sheet ends softly instead of on a straight line
        var keep = new bool[nx, ny];
        for (int j = 0; j < ny; j++)
            for (int i = 0; i < nx; i++)
            {
                if (!pts[i, j].HasValue || !pts[i + 1, j].HasValue || !pts[i, j + 1].HasValue || !pts[i + 1, j + 1].HasValue) continue;
                float a0 = pts[i, j].Value.Z, a1 = pts[i + 1, j].Value.Z, a2 = pts[i, j + 1].Value.Z, a3 = pts[i + 1, j + 1].Value.Z;
                keep[i, j] = Mathf.Max(Mathf.Max(a0, a1), Mathf.Max(a2, a3)) - Mathf.Min(Mathf.Min(a0, a1), Mathf.Min(a2, a3)) <= Mathf.Max(jump * 2.5f, 1.0f);
            }
        bool Edge(int i, int j)
        {
            for (int b = j - 1; b <= j; b++)
                for (int a = i - 1; a <= i; a++)
                    if (a < 0 || b < 0 || a >= nx || b >= ny || !keep[a, b]) return true;
            return false;
        }
        void V(int i, int j)
        {
            Vector3 p = pts[i, j].Value;
            st.SetColor(new Color(1, 1, 1, Edge(i, j) ? 0f : 1f));
            st.SetUV(new Vector2(p.X / R, p.Y / R));
            st.AddVertex(p + Vector3.Back * off);
        }
        for (int j = 0; j < ny; j++)
            for (int i = 0; i < nx; i++)
            {
                if (!keep[i, j]) continue;
                V(i, j); V(i + 1, j + 1); V(i + 1, j);       // clockwise seen from outside (Godot front face)
                V(i, j); V(i, j + 1); V(i + 1, j + 1);
            }
        st.GenerateNormals();
        var mesh = st.Commit();
        NavalWargame.Weapons.Fx.FrameProbe.Note("scorch mesh", budget.Elapsed.TotalMilliseconds);
        return mesh;
    }

    private ArrayMesh CutterMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        float reach = R * 1.5f + 1f;
        var ring = new Vector3[N];
        for (int i = 0; i < N; i++)
        {
            float a = i * Mathf.Tau / N;
            float rr = _r[i] * R * 0.99f;
            Vector3 p = Surface(Mathf.Cos(a) * rr, Mathf.Sin(a) * rr, reach) ?? new Vector3(Mathf.Cos(a) * rr, Mathf.Sin(a) * rr, 0);
            ring[i] = p + Vector3.Back * (0.12f + 0.02f * R);     // proud enough to cut through louvres and fittings on the plating
        }
        Vector3 c = Vector3.Zero;
        foreach (var p in ring) c += p;
        c /= N;
        c.Z = Mathf.Max(c.Z, 0.03f);
        for (int i = 0; i < N; i++)
        {
            st.SetNormal(Vector3.Back);
            st.AddVertex(c);
            st.AddVertex(ring[(i + 1) % N]);
            st.AddVertex(ring[i]);
        }
        return st.Commit();
    }

    private struct Petal { public float A0, A1, Len, Bend, Curl, Sign, Sag, Thick; }

    /// <summary>
    /// Torn plate petals hinged on the outline: tongues with rounded, curled tips (peeled tin, not shards), bent
    /// into the hull (entry) or out (blast vent). Plate thickness drawn as a bright torn edge. Aluminium: fewer,
    /// thicker petals, the upper lip drooping into the opening, silver runs below ending in frozen beads.
    /// </summary>
    private ArrayMesh LipMesh()
    {
        bool alu = Metal == HullMetal.Aluminium;
        int count = _rng.RandiRange(Spec.PetalsMin, Spec.PetalsMax);
        if (alu && count > 0) count = Mathf.Max(4, count - 3);
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        float reach = R * 1.5f + 1f;
        float thick = Mathf.Clamp(0.035f * R, 0.025f, 0.06f) * (alu ? 1.6f : 1f);   // exaggerated plate (spec 3.4)
        float inward = _rng.RandfRange(Spec.InwardMin, Spec.InwardMax);
        float rot = FlightRot();
        bool any = false;
        if (count > 0)
        {
            // petal spans: random widths, small gaps between them are the tear cracks
            var w = new float[count];
            float sum = 0f;
            for (int k = 0; k < count; k++) { w[k] = _rng.RandfRange(0.45f, 1.6f); sum += w[k]; }
            float a = _rng.Randf() * Mathf.Tau;
            for (int k = 0; k < count; k++)
            {
                float span = w[k] / sum * Mathf.Tau;
                float gap = Mathf.Min(0.05f, span * 0.12f);
                float mid = a + span * 0.5f;
                bool upper = Mathf.Sin(mid) > 0.3f;
                // entry: most petals in; blast return pushes some (mostly upper) out
                bool outP = Outward || (!Spec.Name.Equals("light") && _rng.Randf() > inward && (upper || _rng.Randf() < 0.3f));
                // lean along the flight path: the far-side lip goes in deepest
                float lean = Outward ? 0f : Mathf.Cos(mid - rot);
                var p = new Petal
                {
                    A0 = a + gap * 0.5f, A1 = a + span - gap * 0.5f,
                    Len = _rng.RandfRange(Spec.PetalLenMin, Spec.PetalLenMax) * (alu ? 0.8f : 1f),
                    Bend = Mathf.DegToRad(outP ? _rng.RandfRange(10f, Outward ? 28f : 40f) : _rng.RandfRange(30f, 70f) + 12f * lean),
                    Curl = Mathf.DegToRad(_rng.RandfRange(25f, 70f)),
                    Sign = outP ? -1f : 1f,
                    Sag = alu ? (upper ? _rng.RandfRange(0.25f, 0.45f) : 0.12f) : 0.04f,
                    Thick = thick * _rng.RandfRange(0.85f, 1.15f),
                };
                AddPetal(st, p, reach);
                any = true;
                a += span;
            }
        }
        if (alu)
            any |= AddRuns(st, reach, thick);
        if (!any) return null;
        st.GenerateNormals();
        return st.Commit();
    }

    private void AddPetal(SurfaceTool st, Petal p, float reach)
    {
        const int NU = 12, NV = 9;
        var top = new Vector3[NU + 1, NV + 1];
        var bot = new Vector3[NU + 1, NV + 1];
        float spanA = p.A1 - p.A0;
        for (int i = 0; i <= NU; i++)
        {
            float u = i / (float)NU;
            float ang = p.A0 + spanA * u;
            float rr = RootAt(ang) * R;
            Vector2 dir2 = new(Mathf.Cos(ang), Mathf.Sin(ang));
            Vector3 root = Surface(dir2.X * rr, dir2.Y * rr, reach) ?? new Vector3(dir2.X * rr, dir2.Y * rr, 0f);
            // tongue profile: rounded (no points), slightly lopsided
            float prof = Mathf.Pow(Mathf.Max(Mathf.Sin(Mathf.Pi * u), 0f), 0.55f) * (1f + 0.18f * Mathf.Sin(u * 7.1f + p.A0 * 3f));
            float len = p.Len * R * prof + 0.002f;
            Vector3 inDir = new Vector3(-dir2.X, -dir2.Y, 0f);
            Vector3 hinge = new Vector3(-dir2.Y, dir2.X, 0f);           // tangent along the outline
            Vector3 pos = root;
            for (int j = 0; j <= NV; j++)
            {
                float v = j / (float)NV;
                float ang2 = p.Bend * (0.35f + 0.65f * v) + p.Curl * v * v * v;
                Vector3 fwd = (inDir * Mathf.Cos(ang2) + Vector3.Forward * Mathf.Sin(ang2) * p.Sign).Normalized();
                fwd = (fwd + Vector3.Down * p.Sag * v).Normalized();
                if (j > 0) pos += fwd * (len / NV);
                Vector3 nrm = hinge.Cross(fwd).Normalized();
                if (nrm.Z < 0f) nrm = -nrm;
                // thinner toward the tip a little; melted aluminium rounds over
                float t = p.Thick * (1f - 0.25f * v);
                top[i, j] = pos + nrm * t * 0.5f;
                bot[i, j] = pos - nrm * t * 0.5f;
            }
        }
        void Q(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color ca, Color cb, Color cc, Color cd)
        {
            st.SetColor(ca); st.AddVertex(a); st.SetColor(cb); st.AddVertex(b); st.SetColor(cc); st.AddVertex(c);
            st.SetColor(ca); st.AddVertex(a); st.SetColor(cc); st.AddVertex(c); st.SetColor(cd); st.AddVertex(d);
        }
        Color Cv(float v, float side, float edge) => new(v, side, edge, 0f);
        for (int i = 0; i < NU; i++)
            for (int j = 0; j < NV; j++)
            {
                float v0 = j / (float)NV, v1 = (j + 1) / (float)NV;
                Q(top[i, j], top[i + 1, j], top[i + 1, j + 1], top[i, j + 1], Cv(v0, 0, 0), Cv(v0, 0, 0), Cv(v1, 0, 0), Cv(v1, 0, 0));
                Q(bot[i, j], bot[i, j + 1], bot[i + 1, j + 1], bot[i + 1, j], Cv(v0, 1, 0), Cv(v1, 1, 0), Cv(v1, 1, 0), Cv(v0, 1, 0));
            }
        // torn edge band around the free boundary: tip row and both sides
        for (int i = 0; i < NU; i++)
            Q(top[i, NV], top[i + 1, NV], bot[i + 1, NV], bot[i, NV], Cv(1, 0, 1), Cv(1, 0, 1), Cv(1, 0, 1), Cv(1, 0, 1));
        for (int j = 0; j < NV; j++)
        {
            float v0 = j / (float)NV, v1 = (j + 1) / (float)NV;
            Q(top[0, j], bot[0, j], bot[0, j + 1], top[0, j + 1], Cv(v0, 0, 1), Cv(v0, 0, 1), Cv(v1, 0, 1), Cv(v1, 0, 1));
            Q(top[NU, j], top[NU, j + 1], bot[NU, j + 1], bot[NU, j], Cv(v0, 0, 1), Cv(v1, 0, 1), Cv(v1, 0, 1), Cv(v0, 0, 1));
        }
    }

    /// <summary>Aluminium: frozen silver runs down the hull from the lower lip, each ending in a bead; beads on the rim.</summary>
    private bool AddRuns(SurfaceTool st, float reach, float thick)
    {
        int runs = _rng.RandiRange(3, 6);              // few, fat runs (many thin ones read as icicles)
        bool any = false;
        for (int k = 0; k < runs; k++)
        {
            float ang = Mathf.DegToRad(-90f + _rng.RandfRange(-65f, 65f));
            float rr = RootAt(ang) * R * 1.02f;
            float len = _rng.RandfRange(0.08f, 0.25f) * R + 0.05f;
            float rad = Mathf.Clamp(_rng.RandfRange(0.016f, 0.03f) * (R / 1.5f + 0.5f), 0.01f, 0.04f);
            float x0 = Mathf.Cos(ang) * rr, y0 = Mathf.Sin(ang) * rr;
            const int S = 10, RS = 7;
            var spine = new List<Vector3>();
            float wob = _rng.RandfRange(-0.15f, 0.15f);
            for (int s = 0; s <= S; s++)
            {
                float t = s / (float)S;
                float x = x0 + Mathf.Sin(t * 5f + k) * 0.02f * R + wob * t * len, y = y0 - t * len;
                var p = Surface(x, y, reach);
                if (p == null) break;
                spine.Add(p.Value);
            }
            if (spine.Count < 3) continue;
            any = true;
            var rings = new List<Vector3[]>();
            for (int s = 0; s < spine.Count; s++)
            {
                float t = s / (float)(spine.Count - 1);
                float r = rad * Mathf.Lerp(1f, 0.75f, t);
                Vector3 c = spine[s];
                Vector3 along = (s + 1 < spine.Count ? spine[s + 1] - c : c - spine[s - 1]).Normalized();
                Vector3 side = along.Cross(Vector3.Back).Normalized();
                var ring = new Vector3[RS];
                for (int q = 0; q < RS; q++)
                {
                    float a = Mathf.Pi * q / (RS - 1);        // half tube lying on the hull
                    ring[q] = c + side * Mathf.Cos(a) * r * 1.3f + Vector3.Back * Mathf.Sin(a) * r * 0.8f;
                }
                rings.Add(ring);
            }
            for (int s = 0; s + 1 < rings.Count; s++)
                for (int q = 0; q + 1 < RS; q++)
                    Tri4(st, rings[s][q], rings[s + 1][q], rings[s + 1][q + 1], rings[s][q + 1]);
            Bead(st, spine[^1] + Vector3.Back * rad * 0.2f, rad * _rng.RandfRange(1.5f, 2.1f));
        }
        // small beads sitting on the rim
        for (int k = 0; k < 10; k++)
        {
            float ang = _rng.Randf() * Mathf.Tau;
            float rr = RootAt(ang) * R * 1.03f;
            var p = Surface(Mathf.Cos(ang) * rr, Mathf.Sin(ang) * rr, reach);
            if (p != null) Bead(st, p.Value + Vector3.Back * 0.01f, Mathf.Clamp(0.015f * R, 0.01f, 0.03f) * _rng.RandfRange(0.8f, 1.4f));
        }
        return any;
    }

    private void Tri4(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
    {
        var col = new Color(1, 0, 0, 1);
        st.SetColor(col); st.AddVertex(a); st.SetColor(col); st.AddVertex(b); st.SetColor(col); st.AddVertex(c);
        st.SetColor(col); st.AddVertex(a); st.SetColor(col); st.AddVertex(c); st.SetColor(col); st.AddVertex(d);
    }

    /// <summary>A frozen drop: flattened against the hull, heavier at the bottom, lumpy.</summary>
    private void Bead(SurfaceTool st, Vector3 c, float r)
    {
        const int LA = 6, LO = 10;
        var v = new Vector3[LA + 1, LO];
        float ph = _rng.Randf() * 6f;
        for (int i = 0; i <= LA; i++)
        {
            float th = Mathf.Pi * i / LA;
            for (int j = 0; j < LO; j++)
            {
                float lo = Mathf.Tau * j / LO;
                Vector3 d = new(Mathf.Sin(th) * Mathf.Cos(lo), -Mathf.Cos(th), Mathf.Sin(th) * Mathf.Sin(lo));
                float lump = 1f + 0.12f * Mathf.Sin(3f * lo + ph) * Mathf.Sin(th) + (d.Y < 0 ? 0.25f * -d.Y : 0f);
                v[i, j] = c + new Vector3(d.X * 1.0f, d.Y * 1.15f, Mathf.Max(d.Z, -0.2f) * 0.6f) * r * lump;
            }
        }
        for (int i = 0; i < LA; i++)
            for (int j = 0; j < LO; j++)
                Tri4(st, v[i, j], v[i, (j + 1) % LO], v[i + 1, (j + 1) % LO], v[i + 1, j]);
    }

    // ---------------------------------------------------------------- time
    private Vector2 StreakDirLocal()
    {
        // up the hull, leaning with the apparent wind (true wind minus ship velocity), up to 35 deg
        Vector3 appWind = Fx.Fx.WindVelocity(1f) - (Ship != null ? Ship.Forward * Ship.Speed : Vector3.Zero);
        Basis inv = GlobalBasis.Inverse();
        Vector3 up = inv * Vector3.Up;
        Vector3 wl = inv * appWind;
        Vector2 u2 = new(up.X, up.Y), w2 = new(wl.X, wl.Y);
        float vert = u2.Length();
        Vector2 dir = vert > 0.3f ? u2.Normalized() : (w2.LengthSquared() > 0.01f ? w2.Normalized() : Vector2.Up);
        if (vert > 0.3f && w2.LengthSquared() > 0.01f)
        {
            float lean = Mathf.Clamp(w2.Dot(new Vector2(dir.Y, -dir.X)) / 25f, -1f, 1f) * Mathf.DegToRad(35f);
            dir = dir.Rotated(-lean);
        }
        return dir;
    }

    private void UpdateStreakDir()
    {
        Vector2 d = StreakDirLocal();
        _scorch?.SetShaderParameter("streak_dir", d);
        if (_streakDecal == null) return;
        float g = Mathf.Clamp(_lastGrowth, 0f, 1f);
        // full length from the start (the soot reaches the superstructure within seconds), darkening with growth
        float len = Mathf.Max(_streakLen * R * Mathf.Lerp(0.6f, 1f, g), 0.5f);
        Vector3 z = new Vector3(d.X, d.Y, 0f).Normalized();          // texture far end = decal +Z = up the streak
        Vector3 y = Vector3.Back;                                    // projects along -Y = into the plating
        Vector3 x = y.Cross(z).Normalized();
        // the box reaches 3 m out and 11 m in, so superstructure faces set back from the hull side still catch it
        float depth = Mathf.Max(14f, 8f * R);
        _streakDecal.Transform = new Transform3D(new Basis(x, y, z), z * (len * 0.5f + 0.5f * R) - y * (depth * 0.5f - 3f));
        _streakDecal.Size = new Vector3(R * 3.6f * Mathf.Max(Aspect, 1f), depth, len);
        _streakDecal.Modulate = new Color(1, 1, 1, Mathf.Lerp(0.75f, 1f, g));
    }

    private Decal _streakDecal;
    private float _lastGrowth;

    private float _streakT;

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        Age += dt;
        bool burning = Fire != null && GodotObject.IsInstanceValid(Fire) && Fire.Burning;
        // scorch: the blast stamps it (A 60 %, B/C 30 % via the shader), then it grows to full over 120 s while burning
        float g;
        if (FirePatch)
        {
            // lead-in: yellowing, browning and blistering ahead of the flames, then soot & steel heat grow with live fire level
            float lvl = burning ? Fire.Level : 0f;
            if (Age < StartDelay)
            {
                _growth = Mathf.Max(_growth, 0.45f * (Age / Mathf.Max(StartDelay, 0.1f)));
            }
            else
            {
                if (Fire == null)
                {
                    if (Metal == HullMetal.Aluminium) Open();
                    Ignite(FireScale, Spec.FireDuration);
                }
                _growth = Mathf.Min(1f, _growth + dt / 95f * (burning ? Mathf.Lerp(0.35f, 1.35f, lvl) : 0f));
            }
            g = _growth;
            if (Metal == HullMetal.Steel)
            {
                float heatGlow = Age < StartDelay
                    ? Mathf.Clamp((Age - StartDelay * 0.5f) / Mathf.Max(StartDelay * 0.5f, 0.1f), 0f, 0.8f)
                    : (burning ? Mathf.Clamp(lvl * 1.15f, 0.15f, 1f) : 0f);
                _scorch.SetShaderParameter("glow", heatGlow);
            }
        }
        else
        {
            float lvl = burning ? Fire.Level : 0f;
            float grow = burning ? (dt / 120f) * Mathf.Lerp(0.35f, 1.35f, lvl) : 0f;
            _growth = Mathf.Min(1f, _growth + grow);
            g = _growth;
        }
        _scorch.SetShaderParameter("growth", g);
        _lastGrowth = g;
        _streakT += dt;
        if (_streakT > 1f) { _streakT = 0f; UpdateStreakDir(); }

        // steel edge heat: 255/190/90 at I+0-2 s, orange to 8 s, cherry to 20 s, dull red to 45 s, dark by 70 s
        if (_glowT >= 0f && _lip != null)
        {
            _glowT += dt;
            float t = _glowT * Spec.GlowRate;
            Color c; float b;
            if (t < 2f) { c = new Color(1f, 0.745f, 0.353f); b = 1f; }
            else if (t < 8f) { float k = (t - 2f) / 6f; c = new Color(1f, 0.745f, 0.353f).Lerp(new Color(1f, 0.51f, 0.157f), k); b = Mathf.Lerp(1f, 0.6f, k); }
            else if (t < 20f) { float k = (t - 8f) / 12f; c = new Color(1f, 0.51f, 0.157f).Lerp(new Color(0.86f, 0.2f, 0.08f), k); b = Mathf.Lerp(0.6f, 0.3f, k); }
            else if (t < 45f) { float k = (t - 20f) / 25f; c = new Color(0.86f, 0.2f, 0.08f).Lerp(new Color(0.47f, 0.08f, 0.04f), k); b = Mathf.Lerp(0.3f, 0.1f, k); }
            else { float k = Mathf.Clamp((t - 45f) / 25f, 0f, 1f); c = new Color(0.47f, 0.08f, 0.04f); b = Mathf.Lerp(0.1f, 0f, k); }
            if (Metal == HullMetal.Aluminium) b = t < 1f ? 0.15f * (1f - t) : 0f;     // almost no glow: light comes from the fire inside
            _lip.SetShaderParameter("glow", b * Spec.Glow);
            _lip.SetShaderParameter("glow_color", c);
            _lip.SetShaderParameter("fire", burning ? Fire.Level : 0f);
        }
        if (_cavity != null)
        {
            float f = burning ? Fire.Level : 0f;
            _fireVis = Mathf.MoveToward(_fireVis, f, dt / (f > _fireVis ? 1f : 60f));
            _cavity.SetShaderParameter("fire", _fireVis);
            if (!burning && Fire != null && _fireOutAt > Age) _fireOutAt = Age;
            _cavity.SetShaderParameter("embers", burning || Fire == null ? 0f : Mathf.Clamp(1f - _fireVis, 0f, 1f) * Mathf.Clamp(1f - (Age - _fireOutAt) / 240f, 0f, 1f));
            if (_light != null && GodotObject.IsInstanceValid(_light)) _light.Steady = 1.1f * Mathf.Max(_fireVis, 0.08f);
        }
    }

    private float _growth, _fireVis = 1f, _fireOutAt = float.MaxValue;
}
