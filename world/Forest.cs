using System;
using System.Collections.Generic;
using Godot;

namespace NavalWargame.World;

/// <summary>
/// Trees on the landmasses, reusing Up the River's generated trees (assets/trees). Clumps follow the
/// terrain's forest mask (sheltered, watered, gentle ground below ~450 m); a few lone trees straggle
/// out from the wood edges onto the grass. Near trees (under ~480 m) draw the low-poly LOD2 model, far ones an 8x8-view impostor
/// quad; each tree crosses over at its own distance by dithering. Instances are grouped in 256 m
/// cells (models, hidden past 760 m) and 2 km cells (impostors, hidden past 16 km).
/// </summary>
public partial class Forest : Node3D
{
    public TerrainWorld Terrain;

    private sealed class Variant
    {
        public string Species, Name;
        public float Height;
        public Mesh Model;          // LOD2: bark + leaf surfaces
        public ShaderMaterial Bark, Leaf, Impostor;
    }

    private readonly List<Variant> _variants = new();
    public int TreeCount;

    private const float ModelCell = 256f, ImpCell = 2048f;
    // Models switch to impostors by 571 m at most (lod_switch 480 + margin, 9% jitter); a 256 m cell's
    // trees lie within 181 m of its centre, so cells past 760 m hold only collapsed models.
    private const float ModelRangeEnd = 760f;
    private readonly List<MultiMeshInstance3D> _models = new(), _impostors = new(), _baseAo = new();
    private ShaderMaterial _baseAoMat;

    /// <summary>Centre of the model cell holding the most trees (a good spot to look at woodland).</summary>
    public Vector3 DensestWood()
    {
        MultiMeshInstance3D best = null;
        foreach (var m in _models)
            if (best == null || m.Multimesh.InstanceCount > best.Multimesh.InstanceCount) best = m;
        return best?.Position ?? Vector3.Zero;
    }

    /// <summary>Re-read world/Wind.cs into every tree material (after the wind changes).</summary>
    public void ApplyWind()
    {
        foreach (var v in _variants)
            foreach (var m in new[] { v.Bark, v.Leaf, v.Impostor }) Wind.Apply(m);
    }

    /// <summary>FPS breakdown: show or hide the near models and the far impostors separately.</summary>
    public void SetParts(bool models, bool impostors)
    {
        foreach (var m in _models) m.Visible = models;
        foreach (var a in _baseAo) a.Visible = models;
        foreach (var m in _impostors) m.Visible = impostors;
    }

    /// <summary>Hides all tree models, base AO discs, and impostors within <paramref name="halfWidth"/> of road segment A→B without altering MultiMesh AABBs.</summary>
    public void ClearTreesAlongSegment(Vector2 a, Vector2 b, float halfWidth)
    {
        Vector2 ab = b - a;
        float lenSq = ab.LengthSquared();
        if (lenSq < 0.25f) return;
        float hwSq = halfWidth * halfWidth;
        Vector2 mid = (a + b) * 0.5f;
        float segRadius = MathF.Sqrt(lenSq) * 0.5f + halfWidth;

        void ClearList(List<MultiMeshInstance3D> list, float cellRadius)
        {
            float cullR = segRadius + cellRadius;
            float cullRSq = cullR * cullR;

            foreach (var mmi in list)
            {
                if (mmi?.Multimesh == null) continue;
                Vector2 cellCenter = new(mmi.Position.X, mmi.Position.Z);
                if (cellCenter.DistanceSquaredTo(mid) > cullRSq) continue;

                var mm = mmi.Multimesh;
                int count = mm.InstanceCount;
                for (int i = 0; i < count; i++)
                {
                    Color cd = mm.GetInstanceCustomData(i);
                    if (cd.G > 0.5f) continue;
                    Transform3D xf = mm.GetInstanceTransform(i);
                    Vector2 p = new(mmi.Position.X + xf.Origin.X, mmi.Position.Z + xf.Origin.Z);
                    float t = Mathf.Clamp((p - a).Dot(ab) / lenSq, 0f, 1f);
                    if (p.DistanceSquaredTo(a + ab * t) <= hwSq)
                        mm.SetInstanceCustomData(i, new Color(cd.R, 1f, cd.B, cd.A));
                }
            }
        }

        ClearList(_models, ModelCell * 0.75f);
        ClearList(_baseAo, ModelCell * 0.75f);
        ClearList(_impostors, ImpCell * 0.75f);
    }

    /// <summary>Hides all tree models, base AO discs, and impostors inside an oriented rectangle without altering MultiMesh AABBs.</summary>
    public void ClearTreesInObb(Vector2 center, Vector2 halfExtents, float yawDeg)
    {
        World.Editor.TerrainGrader.LocalAxesXZ(yawDeg, out Vector2 ax, out Vector2 az);
        float obbRadius = MathF.Sqrt(halfExtents.X * halfExtents.X + halfExtents.Y * halfExtents.Y);

        void ClearList(List<MultiMeshInstance3D> list, float cellRadius)
        {
            float cullR = obbRadius + cellRadius;
            float cullRSq = cullR * cullR;

            foreach (var mmi in list)
            {
                if (mmi?.Multimesh == null) continue;
                Vector2 cellCenter = new(mmi.Position.X, mmi.Position.Z);
                if (cellCenter.DistanceSquaredTo(center) > cullRSq) continue;

                var mm = mmi.Multimesh;
                int count = mm.InstanceCount;
                for (int i = 0; i < count; i++)
                {
                    Color cd = mm.GetInstanceCustomData(i);
                    if (cd.G > 0.5f) continue;
                    Transform3D xf = mm.GetInstanceTransform(i);
                    Vector2 rel = new Vector2(mmi.Position.X + xf.Origin.X, mmi.Position.Z + xf.Origin.Z) - center;
                    if (MathF.Abs(rel.Dot(ax)) <= halfExtents.X && MathF.Abs(rel.Dot(az)) <= halfExtents.Y)
                        mm.SetInstanceCustomData(i, new Color(cd.R, 1f, cd.B, cd.A));
                }
            }
        }

        ClearList(_models, ModelCell * 0.75f);
        ClearList(_baseAo, ModelCell * 0.75f);
        ClearList(_impostors, ImpCell * 0.75f);
    }

    public override void _Ready()
    {
        LoadVariants();
        Scatter();
    }

    private void LoadVariants()
    {
        var leafShader = GD.Load<Shader>("res://world/trees/tree_leaf.gdshader");
        var barkShader = GD.Load<Shader>("res://world/trees/tree_bark.gdshader");
        var impShader = GD.Load<Shader>("res://world/trees/tree_impostor.gdshader");
        var index = Json.ParseString(FileAccess.GetFileAsString("res://assets/trees/index_river.json")).AsGodotDictionary();
        // Species tone: alder pushed toward the lush green of the reference. The spruce scan's leaf
        // texture is ~8x darker than alder's in linear terms (impostor ~5x); real spruce is about half
        // as bright, so it is lifted separately for the models and the impostors.
        var tones = new Dictionary<string, Vector3>
        {
            ["alder"] = new(0.92f, 1.05f, 0.85f), ["spruce"] = new(3.1f, 3.4f, 3.1f), ["poplar"] = new(0.9f, 1.02f, 0.82f),
        };
        var impTones = new Dictionary<string, Vector3>
        {
            ["alder"] = new(0.92f, 1.05f, 0.85f), ["spruce"] = new(1.9f, 2.1f, 1.9f), ["poplar"] = new(0.9f, 1.02f, 0.82f),
        };
        foreach (string name in new[] { "alder_a", "alder_d", "spruce_a", "spruce_b", "poplar_a", "poplar_c" })
        {
            string sp = name.Split('_')[0];
            string dir = $"res://assets/trees/{sp}/";
            var scene = GD.Load<PackedScene>(dir + name + ".glb").Instantiate();
            Mesh lod2 = null;
            foreach (Node n in scene.FindChildren("*", "MeshInstance3D", true, false))
                if (n.Name.ToString().Contains("LOD2")) lod2 = ((MeshInstance3D)n).Mesh;
            scene.Free();
            if (lod2 == null)
            {
                GD.PushError($"forest: no LOD2 in {name}");
                continue;
            }
            var info = index[name].AsGodotDictionary();
            var imp = Json.ParseString(FileAccess.GetFileAsString(dir + name + "_imp.json")).AsGodotDictionary();
            var c = imp["centre"].AsGodotArray();
            Vector3 tone = tones[sp];
            var v = new Variant
            {
                Species = sp, Name = name, Height = (float)info["height"].AsDouble(), Model = lod2,
                Bark = new ShaderMaterial { Shader = barkShader },
                Leaf = new ShaderMaterial { Shader = leafShader },
                Impostor = new ShaderMaterial { Shader = impShader },
            };
            v.Bark.SetShaderParameter("bark_a", GD.Load<Texture2D>(dir + sp + "_bark_a.png"));
            v.Bark.SetShaderParameter("bark_n", GD.Load<Texture2D>(dir + sp + "_bark_n.png"));
            v.Leaf.SetShaderParameter("leaf_a", GD.Load<Texture2D>(dir + sp + "_leaf_a.png"));
            v.Leaf.SetShaderParameter("leaf_n", GD.Load<Texture2D>(dir + sp + "_leaf_n.png"));
            v.Leaf.SetShaderParameter("leaf_tone", tone);
            foreach (var m in new[] { v.Bark, v.Leaf, v.Impostor })
            {
                Wind.Apply(m);
                m.SetShaderParameter("tree_height", v.Height);
            }
            v.Impostor.SetShaderParameter("imp_a", GD.Load<Texture2D>(dir + name + "_imp_a.png"));
            v.Impostor.SetShaderParameter("imp_n", GD.Load<Texture2D>(dir + name + "_imp_n.png"));
            v.Impostor.SetShaderParameter("imp_centre", new Vector3((float)c[0].AsDouble(), (float)c[1].AsDouble(), (float)c[2].AsDouble()));
            v.Impostor.SetShaderParameter("imp_radius", (float)imp["radius"].AsDouble());
            v.Impostor.SetShaderParameter("leaf_tone", impTones[sp]);
            // One mesh copy per variant carrying its materials (surface 0 bark, 1 leaf).
            var copy = (ArrayMesh)lod2.Duplicate();
            copy.SurfaceSetMaterial(0, v.Bark);
            if (copy.GetSurfaceCount() > 1) copy.SurfaceSetMaterial(1, v.Leaf);
            v.Model = copy;
            _variants.Add(v);
        }
    }

    private struct Tree
    {
        public Vector3 Pos;
        public float Yaw, Scale, Tint;
    }

    private void Scatter()
    {
        int n = Terrain.Resolution;
        float cell = Terrain.WorldSize / n;
        byte[] mask = Terrain.ForestMask;
        float[] h = Terrain.Gen.Heights;
        var rng = new RandomNumberGenerator { Seed = 1234 };
        var lone = new Noise2D(77);
        // Per variant, per cell lists.
        var model = new Dictionary<(int v, int cx, int cz), List<Tree>>();
        var impost = new Dictionary<(int v, int cx, int cz), List<Tree>>();
        const float spacing = 6.5f;
        float half = Terrain.WorldSize / 2f;
        int steps = (int)(Terrain.WorldSize / spacing);
        for (int gz = 0; gz < steps; gz++)
        for (int gx = 0; gx < steps; gx++)
        {
            float wx = -half + (gx + rng.Randf()) * spacing, wz = -half + (gz + rng.Randf()) * spacing;
            int tx = Math.Clamp((int)((wx + half) / cell), 1, n - 2), tz = Math.Clamp((int)((wz + half) / cell), 1, n - 2);
            int i = tz * n + tx;
            float hh = h[i];
            if (hh < 4f) continue;
            float forest = mask[i * 4 + 2] / 255f;
            float road = mask[i * 4] / 255f, flat = mask[i * 4 + 1] / 255f;
            float p = MathF.Pow(forest, 1.3f) * 0.6f;
            // Lone trees on gentle grass away from roads and pads.
            if (p < 0.01f && road < 0.05f && flat < 0.1f && hh < 380f)
            {
                float dx = (h[i + 1] - h[i - 1]) / (2 * cell), dz = (h[i + n] - h[i - n]) / (2 * cell);
                if (dx * dx + dz * dz < 0.09f) p = 0.0008f * Mathf.SmoothStep(0.1f, 0.6f, lone.Fbm(wx / 400f, wz / 400f, 3) * 0.5f + 0.5f) * 4f
                    * (0.25f + 3f * Mathf.SmoothStep(0.002f, 0.04f, forest)); // stragglers gather at wood edges
            }
            if (rng.Randf() >= p) continue;
            // Species: alder dominant; spruce on higher, cooler ground; poplar columns near roads and pads.
            float r = rng.Randf();
            int species = hh > 220f + lone.Sample(wx / 900f, wz / 900f) * 80f ? (r < 0.7f ? 1 : 0) : (r < 0.82f ? 0 : 1);
            if (road > 0.02f || flat > 0.05f) species = r < 0.5f ? 2 : 0;
            int vi = species * 2 + (rng.Randf() < 0.5f ? 0 : 1);
            if (vi >= _variants.Count) continue;
            var t = new Tree
            {
                Pos = new Vector3(wx, Terrain.HeightAt(new Vector2(wx, wz)) - 0.25f, wz),
                Yaw = rng.Randf() * Mathf.Tau, Scale = rng.RandfRange(0.6f, 1.25f), Tint = rng.Randf(),
            };
            var mk = (vi, (int)((wx + half) / ModelCell), (int)((wz + half) / ModelCell));
            var ik = (vi, (int)((wx + half) / ImpCell), (int)((wz + half) / ImpCell));
            if (!model.TryGetValue(mk, out var ml)) model[mk] = ml = new List<Tree>();
            if (!impost.TryGetValue(ik, out var il)) impost[ik] = il = new List<Tree>();
            ml.Add(t);
            il.Add(t);
            TreeCount++;
        }

        var aoShader = GD.Load<Shader>("res://world/trees/tree_base_ao.gdshader");
        if (aoShader != null)
            _baseAoMat = new ShaderMaterial { Shader = aoShader, RenderPriority = 1 };

        var quad = new QuadMesh { Size = Vector2.One };
        var aoQuad = new PlaneMesh { Size = new Vector2(3.6f, 3.6f) };
        foreach (var (key, list) in model)
        {
            Variant v = _variants[key.v];
            var mmi = MakeMmi(v.Model, list);
            mmi.VisibilityRangeEnd = ModelRangeEnd;
            mmi.CastShadow = GeometryInstance3D.ShadowCastingSetting.On;
            AddChild(mmi);
            _models.Add(mmi);

            if (_baseAoMat != null)
            {
                var aoMmi = MakeBaseAoMmi(aoQuad, list);
                aoMmi.MaterialOverride = _baseAoMat;
                aoMmi.VisibilityRangeEnd = ModelRangeEnd;
                aoMmi.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
                AddChild(aoMmi);
                _baseAo.Add(aoMmi);
            }
        }
        foreach (var (key, list) in impost)
        {
            Variant v = _variants[key.v];
            var mmi = MakeMmi(quad, list);
            mmi.MaterialOverride = v.Impostor;
            mmi.VisibilityRangeEnd = 16000f;
            mmi.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            AddChild(mmi);
            _impostors.Add(mmi);
        }
        GD.Print($"forest: {TreeCount} trees, {model.Count} model cells, {impost.Count} impostor cells");
    }

    private static MultiMeshInstance3D MakeMmi(Mesh mesh, List<Tree> list)
    {
        var mm = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseCustomData = true, Mesh = mesh,
            InstanceCount = list.Count,
        };
        Vector3 c = Vector3.Zero;
        for (int k = 0; k < list.Count; k++)
        {
            Tree t = list[k];
            var basis = new Basis(Vector3.Up, t.Yaw).Scaled(Vector3.One * t.Scale);
            mm.SetInstanceTransform(k, new Transform3D(basis, t.Pos));
            mm.SetInstanceCustomData(k, new Color(t.Tint, 0, 0, 0));
            c += t.Pos;
        }
        // Visibility ranges are measured to the node origin: put it at the cell's centre of mass.
        c /= list.Count;
        for (int k = 0; k < list.Count; k++)
        {
            Tree t = list[k];
            var basis = new Basis(Vector3.Up, t.Yaw).Scaled(Vector3.One * t.Scale);
            mm.SetInstanceTransform(k, new Transform3D(basis, t.Pos - c));
        }
        return new MultiMeshInstance3D { Multimesh = mm, Position = c };
    }

    private MultiMeshInstance3D MakeBaseAoMmi(Mesh planeMesh, List<Tree> list)
    {
        var mm = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseCustomData = true,
            Mesh = planeMesh,
            InstanceCount = list.Count,
        };
        Vector3 c = Vector3.Zero;
        for (int k = 0; k < list.Count; k++)
            c += list[k].Pos;
        c /= list.Count;

        for (int k = 0; k < list.Count; k++)
        {
            Tree t = list[k];
            Vector2 p = new(t.Pos.X, t.Pos.Z);
            // Align AO disc to local terrain slope so it hugs hills cleanly without clipping or floating
            float hx = Terrain.HeightAt(p + new Vector2(1.5f, 0f)) - Terrain.HeightAt(p - new Vector2(1.5f, 0f));
            float hz = Terrain.HeightAt(p + new Vector2(0f, 1.5f)) - Terrain.HeightAt(p - new Vector2(0f, 1.5f));
            Vector3 up = new Vector3(-hx, 3.0f, -hz).Normalized();
            Vector3 refFwd = MathF.Abs(up.Z) < 0.9f ? Vector3.Forward : Vector3.Right;
            Vector3 right = up.Cross(refFwd).Normalized();
            Vector3 fwd = right.Cross(up).Normalized();
            var basis = new Basis(right, up, fwd).Scaled(Vector3.One * Mathf.Clamp(t.Scale, 0.7f, 1.35f));
            // Trees are sunk 0.25 m into terrain in Scatter(); place AO disc +0.05 m above ground surface
            Vector3 groundPos = new(t.Pos.X, t.Pos.Y + 0.30f, t.Pos.Z);
            mm.SetInstanceTransform(k, new Transform3D(basis, groundPos - c));
            mm.SetInstanceCustomData(k, new Color(t.Tint, 0f, 0f, 0f));
        }
        return new MultiMeshInstance3D { Multimesh = mm, Position = c };
    }
}
