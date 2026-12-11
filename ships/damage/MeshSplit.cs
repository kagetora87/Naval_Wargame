using System;
using System.Collections.Generic;
using Godot;

namespace NavalWargame.Ships.PartDamage;

/// <summary>One vertex with every attribute a ship mesh carries (positions and normals in ship space).</summary>
public struct Vtx
{
    public Vector3 P, N;
    public Plane T;          // tangent xyz + binormal sign in D
    public Vector2 UV, UV2;
    public Color C;

    public static Vtx Lerp(in Vtx a, in Vtx b, float t) => new()
    {
        P = a.P.Lerp(b.P, t), N = a.N.Lerp(b.N, t).Normalized(),
        T = new Plane(a.T.Normal.Lerp(b.T.Normal, t), t < 0.5f ? a.T.D : b.T.D),
        UV = a.UV.Lerp(b.UV, t), UV2 = a.UV2.Lerp(b.UV2, t), C = a.C.Lerp(b.C, t),
    };
}

/// <summary>
/// A bag of triangles grouped by material, built from pieces of ship meshes, that turns into an ArrayMesh.
/// Vertices are stored in ship space (<see cref="Ship.Visual"/> local); <see cref="ToMesh"/> moves them to a new origin.
/// </summary>
public sealed class Soup
{
    public readonly List<Vtx> V = new();
    public readonly List<(Material Mat, List<int> Idx)> Surfaces = new();
    public bool HasT, HasUV, HasUV2, HasC;

    public List<int> Surface(Material m)
    {
        foreach (var s in Surfaces) if (s.Mat == m) return s.Idx;
        var l = new List<int>();
        Surfaces.Add((m, l));
        return l;
    }

    public int Add(in Vtx v) { V.Add(v); return V.Count - 1; }
    public int TriCount { get { int n = 0; foreach (var s in Surfaces) n += s.Idx.Count / 3; return n; } }

    public Aabb Bounds()
    {
        if (V.Count == 0) return new Aabb();
        var b = new Aabb(V[0].P, Vector3.Zero);
        foreach (var v in V) b = b.Expand(v.P);
        return b;
    }

    /// <summary>Mesh with positions relative to origin, in the frame given by toLocal (ship space -> mesh space).</summary>
    /// <summary>Surface arrays ready for a mesh (plain C#, so they can be built off the main thread).</summary>
    public sealed class Built
    {
        public readonly List<(Material Mat, Vector3[] V, Vector3[] N, float[] T, Vector2[] UV, Vector2[] UV2, Color[] C, int[] I)> Surfaces = new();
        public ArrayMesh Make()
        {
            var mesh = new ArrayMesh();
            foreach (var sf in Surfaces)
            {
                var arr = new Godot.Collections.Array();
                arr.Resize((int)Mesh.ArrayType.Max);
                arr[(int)Mesh.ArrayType.Vertex] = sf.V;
                arr[(int)Mesh.ArrayType.Normal] = sf.N;
                if (sf.T != null) arr[(int)Mesh.ArrayType.Tangent] = sf.T;
                if (sf.UV != null) arr[(int)Mesh.ArrayType.TexUV] = sf.UV;
                if (sf.UV2 != null) arr[(int)Mesh.ArrayType.TexUV2] = sf.UV2;
                if (sf.C != null) arr[(int)Mesh.ArrayType.Color] = sf.C;
                arr[(int)Mesh.ArrayType.Index] = sf.I;
                mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arr);
                mesh.SurfaceSetMaterial(mesh.GetSurfaceCount() - 1, sf.Mat);
            }
            return mesh;
        }
    }

    public ArrayMesh ToMesh(Transform3D toLocal, bool keepEmpty = false) => Build(toLocal, keepEmpty).Make();

    public Built Build(Transform3D toLocal, bool keepEmpty = false)
    {
        var built = new Built();
        Basis nb = toLocal.Basis.Inverse().Transposed();
        foreach (var (mat, idx) in Surfaces)
        {
            if (idx.Count < 3 && !keepEmpty) continue;
            // compact: only the vertices this surface uses
            var map = new Dictionary<int, int>();
            var ix = new int[Math.Max(idx.Count, 3)];
            var pv = new List<Vector3>(); var pn = new List<Vector3>(); var pt = new List<float>();
            var puv = new List<Vector2>(); var puv2 = new List<Vector2>(); var pc = new List<Color>();
            for (int i = 0; i < idx.Count; i++)
            {
                if (!map.TryGetValue(idx[i], out int k))
                {
                    k = pv.Count; map[idx[i]] = k;
                    var v = V[idx[i]];
                    pv.Add(toLocal * v.P);
                    pn.Add((nb * v.N).Normalized());
                    if (HasT) { Vector3 t = (toLocal.Basis * v.T.Normal).Normalized(); pt.Add(t.X); pt.Add(t.Y); pt.Add(t.Z); pt.Add(v.T.D); }
                    puv.Add(v.UV); puv2.Add(v.UV2); pc.Add(v.C);
                }
                ix[i] = k;
            }
            if (idx.Count < 3)
            {
                // a surface emptied by damage keeps its slot (override materials are indexed by surface): one degenerate triangle
                pv.Add(Vector3.Zero); pn.Add(Vector3.Up); if (HasT) { pt.Add(1); pt.Add(0); pt.Add(0); pt.Add(1); }
                puv.Add(Vector2.Zero); puv2.Add(Vector2.Zero); pc.Add(Colors.White);
                ix = new[] { 0, 0, 0 };
            }
            built.Surfaces.Add((mat, pv.ToArray(), pn.ToArray(), HasT ? pt.ToArray() : null, HasUV ? puv.ToArray() : null,
                HasUV2 ? puv2.ToArray() : null, HasC ? pc.ToArray() : null, ix));
        }
        return built;
    }
}

/// <summary>
/// A ship mesh opened up for damage: its triangles in ship space, grouped into islands (connected pieces: one rail
/// run, one whip, one boat part), with the means to take triangles out (they leave as loose pieces), cut it along a
/// torn line, and write the rest back as the mesh the ship shows. The first change gives the instance its own copy,
/// so other ships of the class keep the original.
/// </summary>
public sealed class MeshSplit
{
    public readonly MeshInstance3D Mi;
    public readonly Kind Kind;
    public readonly string Name;
    /// <summary>Mesh space -> ship space at the time the mesh was opened (the parts are static under the visual).</summary>
    public readonly Transform3D ToShip;

    private sealed class Surf
    {
        public Vtx[] V;
        public int[] Idx;
        public Material Mat;
    }
    private readonly List<Surf> _surfs = new();
    private readonly List<Surf> _extra = new();         // surfaces added by cuts (torn insides)
    public bool HasT, HasUV, HasUV2, HasC;

    // per triangle
    public int TriCount;
    private int[] _triSurf, _triBase;
    public Vector3[] Cen;
    public int[] Island;
    public bool[] Alive;
    /// <summary>Ship-space bounds of each island (index = island id).</summary>
    public readonly List<Aabb> IslandBox = new();
    public Aabb Box;
    public bool Dirty;

    /// <summary>A mesh's arrays as read from Godot (main thread); the rest of opening is plain C# and can run on a worker.</summary>
    public sealed class Raw
    {
        public readonly List<(Vector3[] Pos, Vector3[] Nrm, float[] Tan, Vector2[] UV, Vector2[] UV2, Color[] Col, int[] Idx, Material Mat)> Surfaces = new();
        public string Name;
        public static Raw Read(MeshInstance3D mi)
        {
            var r = new Raw { Name = mi.Name };
            var mesh = mi.Mesh;
            for (int s = 0; s < mesh.GetSurfaceCount(); s++)
            {
                var arr = mesh.SurfaceGetArrays(s);
                Variant A(Mesh.ArrayType t) => arr[(int)t];
                r.Surfaces.Add((A(Mesh.ArrayType.Vertex).AsVector3Array(),
                    A(Mesh.ArrayType.Normal).VariantType == Variant.Type.Nil ? null : A(Mesh.ArrayType.Normal).AsVector3Array(),
                    A(Mesh.ArrayType.Tangent).VariantType == Variant.Type.Nil ? null : A(Mesh.ArrayType.Tangent).AsFloat32Array(),
                    A(Mesh.ArrayType.TexUV).VariantType == Variant.Type.Nil ? null : A(Mesh.ArrayType.TexUV).AsVector2Array(),
                    A(Mesh.ArrayType.TexUV2).VariantType == Variant.Type.Nil ? null : A(Mesh.ArrayType.TexUV2).AsVector2Array(),
                    A(Mesh.ArrayType.Color).VariantType == Variant.Type.Nil ? null : A(Mesh.ArrayType.Color).AsColorArray(),
                    A(Mesh.ArrayType.Index).VariantType == Variant.Type.Nil ? null : A(Mesh.ArrayType.Index).AsInt32Array(),
                    mi.GetSurfaceOverrideMaterial(s) ?? mesh.SurfaceGetMaterial(s)));
            }
            return r;
        }
    }

    public MeshSplit(MeshInstance3D mi, Kind kind, Transform3D toShip) : this(mi, kind, toShip, Raw.Read(mi)) { }

    /// <summary>Opens from arrays already read; safe on a worker thread (touches no Godot object).</summary>
    public MeshSplit(MeshInstance3D mi, Kind kind, Transform3D toShip, Raw raw)
    {
        Mi = mi; Kind = kind; Name = raw.Name; ToShip = toShip;
        Basis nb = toShip.Basis.Inverse().Transposed();
        int total = 0;
        foreach (var (pos, nrm, tan, uv, uv2, col, idx0, mat) in raw.Surfaces)
        {
            var idx = idx0;
            if (idx == null) { idx = new int[pos.Length]; for (int i = 0; i < idx.Length; i++) idx[i] = i; }
            HasT |= tan != null && tan.Length >= pos.Length * 4; HasUV |= uv != null; HasUV2 |= uv2 != null; HasC |= col != null;
            var v = new Vtx[pos.Length];
            for (int i = 0; i < pos.Length; i++)
            {
                v[i].P = toShip * pos[i];
                v[i].N = nrm != null && i < nrm.Length ? (nb * nrm[i]).Normalized() : Vector3.Up;
                if (tan != null && tan.Length >= (i + 1) * 4)
                    v[i].T = new Plane((toShip.Basis * new Vector3(tan[i * 4], tan[i * 4 + 1], tan[i * 4 + 2])).Normalized(), tan[i * 4 + 3]);
                else v[i].T = new Plane(Vector3.Right, 1f);
                if (uv != null && i < uv.Length) v[i].UV = uv[i];
                if (uv2 != null && i < uv2.Length) v[i].UV2 = uv2[i];
                v[i].C = col != null && i < col.Length ? col[i] : Colors.White;
            }
            _surfs.Add(new Surf { V = v, Idx = idx, Mat = mat });
            total += idx.Length / 3;
        }
        TriCount = total;
        _triSurf = new int[total]; _triBase = new int[total]; Cen = new Vector3[total]; Island = new int[total]; Alive = new bool[total];
        int t = 0;
        for (int s = 0; s < _surfs.Count; s++)
        {
            var sf = _surfs[s];
            for (int i = 0; i + 2 < sf.Idx.Length; i += 3, t++)
            {
                _triSurf[t] = s; _triBase[t] = i; Alive[t] = true;
                Cen[t] = (sf.V[sf.Idx[i]].P + sf.V[sf.Idx[i + 1]].P + sf.V[sf.Idx[i + 2]].P) / 3f;
            }
        }
        BuildIslands();
    }

    // ------------------------------------------------------------------ islands

    private void BuildIslands()
    {
        // weld by position (glTF splits vertices at UV seams and hard edges), then union triangles that share a vertex
        var weld = new Dictionary<(int, int, int), int>();
        var parent = new List<int>();
        int Find(int a) { while (parent[a] != a) { parent[a] = parent[parent[a]]; a = parent[a]; } return a; }
        void Union(int a, int b) { a = Find(a); b = Find(b); if (a != b) parent[a] = b; }
        var ids = new List<int[]>();
        foreach (var sf in _surfs)
        {
            var id = new int[sf.V.Length];
            for (int i = 0; i < sf.V.Length; i++)
            {
                var p = sf.V[i].P;
                var key = ((int)MathF.Round(p.X * 500f), (int)MathF.Round(p.Y * 500f), (int)MathF.Round(p.Z * 500f));
                if (!weld.TryGetValue(key, out int w)) { w = parent.Count; parent.Add(w); weld[key] = w; }
                id[i] = w;
            }
            ids.Add(id);
        }
        for (int t = 0; t < TriCount; t++)
        {
            var sf = _surfs[_triSurf[t]]; var id = ids[_triSurf[t]]; int b = _triBase[t];
            Union(id[sf.Idx[b]], id[sf.Idx[b + 1]]);
            Union(id[sf.Idx[b]], id[sf.Idx[b + 2]]);
        }
        var remap = new Dictionary<int, int>();
        Box = new Aabb();
        bool first = true;
        for (int t = 0; t < TriCount; t++)
        {
            var sf = _surfs[_triSurf[t]]; int b = _triBase[t];
            int r = Find(ids[_triSurf[t]][sf.Idx[b]]);
            if (!remap.TryGetValue(r, out int isl)) { isl = remap.Count; remap[r] = isl; IslandBox.Add(new Aabb(sf.V[sf.Idx[b]].P, Vector3.Zero)); }
            Island[t] = isl;
            var bx = IslandBox[isl];
            for (int k = 0; k < 3; k++) bx = bx.Expand(sf.V[sf.Idx[b + k]].P);
            IslandBox[isl] = bx;
            Box = first ? bx : Box.Merge(bx);
            first = false;
        }
    }

    public int IslandCount => IslandBox.Count;

    /// <summary>The three vertices of a triangle (ship space).</summary>
    public (Vtx a, Vtx b, Vtx c) Tri(int t)
    {
        var sf = _surfs[_triSurf[t]]; int b = _triBase[t];
        return (sf.V[sf.Idx[b]], sf.V[sf.Idx[b + 1]], sf.V[sf.Idx[b + 2]]);
    }
    public Material MatOf(int t) => _surfs[_triSurf[t]].Mat;

    // ------------------------------------------------------------------ taking pieces out

    /// <summary>Moves the given triangles into a new soup (they leave the ship mesh at the next <see cref="Commit"/>).</summary>
    /// <summary>Moves the vertices of live triangles in the given islands (bending): f gets the island and ship-space
    /// position and returns the new position and the rotation for its normal and tangent, or null to leave it.</summary>
    public int Deform(HashSet<int> islands, Func<int, Vector3, (Vector3 P, Basis R)?> f)
    {
        var done = new HashSet<long>();
        int moved = 0;
        for (int t = 0; t < TriCount; t++)
        {
            if (!Alive[t] || !islands.Contains(Island[t])) continue;
            int sIdx = _triSurf[t], b = _triBase[t];
            var sf = _surfs[sIdx];
            for (int k = 0; k < 3; k++)
            {
                int vi = sf.Idx[b + k];
                if (!done.Add(((long)sIdx << 32) | (uint)vi)) continue;
                var r = f(Island[t], sf.V[vi].P);
                if (r == null) continue;
                var (np, rot) = r.Value;
                sf.V[vi].P = np;
                sf.V[vi].N = (rot * sf.V[vi].N).Normalized();
                sf.V[vi].T = new Plane((rot * sf.V[vi].T.Normal).Normalized(), sf.V[vi].T.D);
                moved++;
            }
        }
        if (moved == 0) return 0;
        for (int t = 0; t < TriCount; t++)
        {
            if (!islands.Contains(Island[t])) continue;
            var sf = _surfs[_triSurf[t]]; int b = _triBase[t];
            Cen[t] = (sf.V[sf.Idx[b]].P + sf.V[sf.Idx[b + 1]].P + sf.V[sf.Idx[b + 2]].P) / 3f;
        }
        Dirty = true;
        return moved;
    }

    public void Take(IEnumerable<int> tris, Soup into)
    {
        CopyFlags(into);
        var maps = new Dictionary<(int, int), int>();
        foreach (int t in tris)
        {
            if (!Alive[t]) continue;
            Alive[t] = false; Dirty = true;
            int s = _triSurf[t], b = _triBase[t];
            var sf = _surfs[s];
            var dst = into.Surface(sf.Mat);
            for (int k = 0; k < 3; k++)
            {
                int vi = sf.Idx[b + k];
                if (!maps.TryGetValue((s, vi), out int n)) { n = into.Add(sf.V[vi]); maps[(s, vi)] = n; }
                dst.Add(n);
            }
        }
    }

    public void CopyFlags(Soup s) { s.HasT |= HasT; s.HasUV |= HasUV; s.HasUV2 |= HasUV2; s.HasC |= HasC; }

    /// <summary>
    /// Cuts the live triangles whose centroids lie inside 'region' along the torn surface f = 0 (f &lt; 0 stays,
    /// f &gt; 0 goes into 'gone'). Triangles crossing the line are split first (subdivided so the jagged line can
    /// show, then clipped). Returns the new vertices that lie on the line, on both sides, for curling the torn edge.
    /// </summary>
    public void CutBy(Func<Vector3, float> f, Func<Vector3, bool> region, Soup gone, float maxEdge,
        List<(bool gone, int idx)> edgeVerts, List<Vtx[]> keptBand, float band)
    {
        CopyFlags(gone);
        var stay = new List<(int surf, Vtx a, Vtx b, Vtx c)>();
        for (int t = 0; t < TriCount; t++)
        {
            if (!Alive[t] || !region(Cen[t])) continue;
            var (a, b, c) = Tri(t);
            float fa = f(a.P), fb = f(b.P), fc = f(c.P);
            if (fa <= 0 && fb <= 0 && fc <= 0)
            {
                if (band > 0 && (fa > -band || fb > -band || fc > -band)) keptBand?.Add(new[] { a, b, c });
                continue;
            }
            Alive[t] = false; Dirty = true;
            int s = _triSurf[t];
            if (fa > 0 && fb > 0 && fc > 0)
            {
                var g = gone.Surface(_surfs[s].Mat);
                g.Add(gone.Add(a)); g.Add(gone.Add(b)); g.Add(gone.Add(c));
                continue;
            }
            // straddles the line: subdivide, then clip each small triangle
            _small.Clear();
            Subdivide(a, b, c, f, maxEdge, _small, 0);
            foreach (var (p, q, r) in _small) Clip(p, q, r, f, s, gone, stay, edgeVerts);
        }
        foreach (var (s, a, b, c) in stay)
        {
            if (band > 0) keptBand?.Add(new[] { a, b, c });
            _extraTris.Add((s, a, b, c));
        }
    }

    /// <summary>Dishes plating in towards the structure around a blast (plain C#, any thread): faces that look at the
    /// blast within 'radius' are split to 'maxEdge' and pushed in, deepest at the centre, in pillows between frames
    /// 'frame' metres apart (the stiffeners hold, the plate between them gives). Returns the triangles changed.</summary>
    public int Dent(Vector3 blast, float radius, float depth, float frame, float maxEdge, float pillowAmount = 0.1f)
    {
        var made = new List<(Vtx, Vtx, Vtx)>();
        int changed = 0;
        // hard edges (a crease, a corner, the end of the plating) stay put, so no seam opens there:
        // the dish fades out over this width towards every edge not shared smoothly with a neighbour that dents too
        float fade = Mathf.Max(Mathf.Max(frame * 0.6f, maxEdge), Mathf.Min(radius * 0.12f, 1f));   // wide enough that a pinned crease rolls in, not drops into a slot
        var pinned = new List<(Vector3 a, Vector3 b)>();
        var grid = new Dictionary<(int, int, int), List<int>>();
        var edgeMemo = new Dictionary<(int, int, int), float>();
        (int, int, int) Cell(Vector3 p) => ((int)MathF.Floor(p.X / fade), (int)MathF.Floor(p.Y / fade), (int)MathF.Floor(p.Z / fade));
        float Depth(Vector3 p, Vector3 n, Vector3 t1, Vector3 t2)
        {
            float r = p.DistanceTo(blast) / radius;
            if (r >= 1f) return 0f;
            float fall = (1f - r * r) * (1f - r * r);   // one broad dish, flat-bottomed near the blast
            float u = p.Dot(t1) * Mathf.Pi / frame, v = p.Dot(t2) * Mathf.Pi / frame;
            float pillow = Mathf.Abs(Mathf.Sin(u) * Mathf.Sin(v));
            // the same answer for a point whichever triangle asks (else a shared edge would split open). Memoised by
            // position: every vertex is asked about by each triangle using it, 3 times each (hx3: 3000 LCS faces with
            // many creases took 18-25 s on the worker, nearly all of it here)
            var qk = ((int)MathF.Round(p.X * 2000f), (int)MathF.Round(p.Y * 2000f), (int)MathF.Round(p.Z * 2000f));
            if (!edgeMemo.TryGetValue(qk, out float edge)) { edge = EdgeTerm(p); edgeMemo[qk] = edge; }
            // the dish reads from afar; the pillows between frames only add a little up close
            return depth * fall * (1f - pillowAmount + pillowAmount * pillow) * edge;
        }
        float EdgeTerm(Vector3 p)
        {
            float edge = 1f;
            var cp = Cell(p);
            for (int dx = -1; dx <= 1; dx++) for (int dy = -1; dy <= 1; dy++) for (int dz = -1; dz <= 1; dz++)
            {
                if (!grid.TryGetValue((cp.Item1 + dx, cp.Item2 + dy, cp.Item3 + dz), out var list)) continue;
                foreach (int k in list)
                {
                    var (ea, eb) = pinned[k];
                    Vector3 ab = eb - ea; float l2 = ab.LengthSquared();
                    float tt = l2 > 1e-10f ? Mathf.Clamp((p - ea).Dot(ab) / l2, 0f, 1f) : 0f;
                    float d = p.DistanceTo(ea + ab * tt) / fade;
                    if (d < 1f) edge = Mathf.Min(edge, d * d * (3f - 2f * d));
                    if (edge <= 0f) return 0f;
                }
            }
            return edge;
        }
        // pushed along the vertex's own (smooth) normal, so neighbours sharing a smooth vertex move it alike
        Vtx Push(Vtx x, Vector3 fn)
        {
            Vector3 n = x.N.LengthSquared() > 0.5f && x.N.Dot(fn) > 0.3f ? x.N.Normalized() : fn;
            Vector3 t1 = Mathf.Abs(n.Y) < 0.9f ? n.Cross(Vector3.Up).Normalized() : n.Cross(Vector3.Right).Normalized();
            Vector3 t2 = n.Cross(t1);
            const float h = 0.05f;
            Vector3 P(Vector3 q) => q - n * Depth(q, n, t1, t2);
            var p0 = P(x.P);
            var nn = (P(x.P + t1 * h) - p0).Cross(P(x.P + t2 * h) - p0).Normalized();
            if (nn.Dot(n) < 0) nn = -nn;
            x.P = p0;
            x.N = (x.N + (nn - n)).Normalized();   // keep the plate's own shading, bent by the dent
            return x;
        }
        bool Near(Vector3 p, Vector3 q)
        {
            Vector3 pq = q - p; float l2 = pq.LengthSquared();
            float tt = l2 > 1e-10f ? Mathf.Clamp((blast - p).Dot(pq) / l2, 0f, 1f) : 0f;
            return (p + pq * tt).DistanceTo(blast) < radius;
        }

        // 1. which triangles dent: face the blast and come within reach
        var dent = new List<(int t, Vector3 n)>();
        for (int t = 0; t < TriCount; t++)
        {
            if (!Alive[t]) continue;
            var (a, b, c) = Tri(t);
            Vector3 fn = (b.P - a.P).Cross(c.P - a.P);
            if (fn.LengthSquared() < 1e-8f) continue;
            fn = fn.Normalized();
            // outward: Godot's front faces wind clockwise, so the cross product points in; the vertex normals settle it
            if ((a.N + b.N + c.N).Dot(fn) < 0f) fn = -fn;
            if (fn.Dot(blast - Cen[t]) <= 0f) continue;                   // faces away from the blast
            float near = Mathf.Min(Cen[t].DistanceTo(blast), Mathf.Min(a.P.DistanceTo(blast), Mathf.Min(b.P.DistanceTo(blast), c.P.DistanceTo(blast))));
            float span = Mathf.Max(a.P.DistanceTo(b.P), Mathf.Max(b.P.DistanceTo(c.P), c.P.DistanceTo(a.P)));
            if (near - span > radius) continue;
            dent.Add((t, fn));
        }
        // 2. an edge is free only when two denting triangles share it with the same vertex normals (a smooth plate);
        // every other edge is pinned
        static (int, int, int) Q(Vector3 p) => ((int)MathF.Round(p.X * 500f), (int)MathF.Round(p.Y * 500f), (int)MathF.Round(p.Z * 500f));
        var edges = new Dictionary<((int, int, int), (int, int, int)), (int count, Vector3 n0, Vector3 n1, bool hard)>();
        foreach (var (t, fn) in dent)
        {
            var (a, b, c) = Tri(t);
            foreach (var (u, w) in new[] { (a, b), (b, c), (c, a) })
            {
                var ku = Q(u.P); var kw = Q(w.P);
                bool fwd = ku.CompareTo(kw) < 0;
                var key = fwd ? (ku, kw) : (kw, ku);
                Vector3 n0 = fwd ? u.N : w.N, n1 = fwd ? w.N : u.N;
                if (edges.TryGetValue(key, out var e)) edges[key] = (e.count + 1, e.n0, e.n1, e.hard || e.n0.Dot(n0) < 0.995f || e.n1.Dot(n1) < 0.995f);
                else edges[key] = (1, n0, n1, false);
            }
        }
        var seen = new HashSet<((int, int, int), (int, int, int))>();
        foreach (var (t, fn) in dent)
        {
            var (a, b, c) = Tri(t);
            foreach (var (u, w) in new[] { (a.P, b.P), (b.P, c.P), (c.P, a.P) })
            {
                var ka = Q(u); var kb = Q(w);
                var key = ka.CompareTo(kb) < 0 ? (ka, kb) : (kb, ka);
                var e = edges[key];
                if ((e.count == 2 && !e.hard) || !seen.Add(key)) continue;
                // only the part of the edge that the dent can reach matters
                Vector3 uw = w - u; float l2 = uw.LengthSquared();
                float tt = l2 > 1e-10f ? Mathf.Clamp((blast - u).Dot(uw) / l2, 0f, 1f) : 0f;
                if ((u + uw * tt).DistanceTo(blast) > radius + fade) continue;
                int id = pinned.Count; pinned.Add((u, w));
                float len = Mathf.Sqrt(l2);
                int n = Mathf.Max(1, Mathf.CeilToInt(len / (fade * 0.5f)));
                if (n > 4000) n = 4000;
                var cells = new HashSet<(int, int, int)>();
                for (int i = 0; i <= n; i++)
                {
                    var q = u + uw * ((float)i / n);
                    if (q.DistanceTo(blast) > radius + fade * 2f) continue;
                    cells.Add(Cell(q));
                }
                foreach (var cc in cells)
                {
                    if (!grid.TryGetValue(cc, out var list)) grid[cc] = list = new List<int>();
                    list.Add(id);
                }
            }
        }
        // 3. split finely inside the dent, deciding per EDGE (so neighbours split a shared edge alike: no T-junction
        // cracks), and push in
        foreach (var (t, fn) in dent)
        {
            var (a, b, c) = Tri(t);
            int sIdx = _triSurf[t];
            made.Clear();
            Refine(a, b, c, (p, q) => p.DistanceTo(q) > maxEdge && Near(p, q), made, 0);
            bool any = false;
            foreach (var (p, q, r) in made)
                if (p.P.DistanceTo(blast) < radius || q.P.DistanceTo(blast) < radius || r.P.DistanceTo(blast) < radius) { any = true; break; }
            if (!any) continue;
            Alive[t] = false; Dirty = true; changed++;
            foreach (var (p, q, r) in made)
            {
                if (p.P.DistanceTo(blast) < radius) DentCoarsest = Mathf.Max(DentCoarsest, Mathf.Max(p.P.DistanceTo(q.P), Mathf.Max(q.P.DistanceTo(r.P), r.P.DistanceTo(p.P))));
                var pp = Push(p, fn); DentDeepest = Mathf.Max(DentDeepest, pp.P.DistanceTo(p.P));
                _extraTris.Add((sIdx, pp, Push(q, fn), Push(r, fn)));
            }
        }
        return changed;
    }

    /// <summary>Conforming split: each edge is halved when <paramref name="split"/> says so for its two end points alone,
    /// so two triangles sharing an edge always split it at the same points (red-green refinement).</summary>
    private static void Refine(in Vtx a, in Vtx b, in Vtx c, Func<Vector3, Vector3, bool> split, List<(Vtx, Vtx, Vtx)> outp, int depth)
    {
        bool ok = depth < 40;   // edges only split while longer than the limit, so this ends long before; a low cap would break conformity
        bool sab = ok && split(a.P, b.P), sbc = ok && split(b.P, c.P), sca = ok && split(c.P, a.P);
        int n = (sab ? 1 : 0) + (sbc ? 1 : 0) + (sca ? 1 : 0);
        if (n == 0) { outp.Add((a, b, c)); return; }
        var ab = Vtx.Lerp(a, b, 0.5f); var bc = Vtx.Lerp(b, c, 0.5f); var ca = Vtx.Lerp(c, a, 0.5f);
        int d = depth + 1;
        if (n == 3)
        {
            Refine(a, ab, ca, split, outp, d); Refine(ab, b, bc, split, outp, d);
            Refine(ca, bc, c, split, outp, d); Refine(ab, bc, ca, split, outp, d);
        }
        else if (n == 1)
        {
            if (sab) { Refine(a, ab, c, split, outp, d); Refine(ab, b, c, split, outp, d); }
            else if (sbc) { Refine(a, b, bc, split, outp, d); Refine(a, bc, c, split, outp, d); }
            else { Refine(a, b, ca, split, outp, d); Refine(ca, b, c, split, outp, d); }
        }
        else
        {
            // two edges split: corner triangle at their shared vertex, the rest as two
            if (!sca) { Refine(ab, b, bc, split, outp, d); Refine(a, ab, bc, split, outp, d); Refine(a, bc, c, split, outp, d); }
            else if (!sab) { Refine(bc, c, ca, split, outp, d); Refine(a, b, bc, split, outp, d); Refine(a, bc, ca, split, outp, d); }
            else { Refine(ca, a, ab, split, outp, d); Refine(b, c, ca, split, outp, d); Refine(b, ca, ab, split, outp, d); }
        }
    }

    /// <summary>Bends whole islands (barrels) in a short curve: points before <paramref name="at"/> along <paramref name="dir"/>
    /// stay, points past at + band turn by the full angle about <paramref name="axis"/>, in between the angle grows smoothly.
    /// Triangles crossing the bend are split finely so it curves instead of hinging. Returns triangles changed.</summary>
    public int Kink(HashSet<int> islands, Vector3 at, Vector3 dir, Vector3 axis, float angle, float band)
    {
        var made = new List<(Vtx, Vtx, Vtx)>();
        float S(Vector3 p) => (p - at).Dot(dir);
        // the bent centre line: arc over the band, straight past it
        Vtx Move(Vtx x)
        {
            float sv = S(x.P);
            if (sv <= 0f) return x;
            float f = Mathf.Min(sv / band, 1f);
            var r = new Basis(axis, angle * f);
            // pivot so the bend is a curve: rotate about the point on the axis line at the start of this slice
            Vector3 pivot = at + dir * Mathf.Min(sv, band) * 0.5f;
            x.P = pivot + r * (x.P - pivot);
            x.N = (r * x.N).Normalized();
            x.T = new Plane((r * x.T.Normal).Normalized(), x.T.D);
            return x;
        }
        int changed = 0;
        for (int t = 0; t < TriCount; t++)
        {
            if (!Alive[t] || !islands.Contains(Island[t])) continue;
            var (a, b, c) = Tri(t);
            float sa = S(a.P), sb = S(b.P), sc = S(c.P);
            if (sa <= 0f && sb <= 0f && sc <= 0f) continue;
            made.Clear();
            bool cross = Mathf.Min(sa, Mathf.Min(sb, sc)) < band && Mathf.Max(sa, Mathf.Max(sb, sc)) > 0f;
            if (!cross) made.Add((a, b, c));
            else
            {
                // slice across the bend at a few even steps (long thin barrel sides get rings only where they bend)
                var polys = new List<List<Vtx>> { new() { a, b, c } };
                const int steps = 5;
                for (int k = 0; k <= steps; k++)
                {
                    float cut = band * k / steps;
                    var next = new List<List<Vtx>>();
                    foreach (var poly in polys)
                    {
                        var lo = new List<Vtx>(); var hi = new List<Vtx>();
                        for (int i = 0; i < poly.Count; i++)
                        {
                            var u = poly[i]; var w = poly[(i + 1) % poly.Count];
                            float su = S(u.P) - cut, sw = S(w.P) - cut;
                            if (su <= 0f) lo.Add(u); else hi.Add(u);
                            if ((su < 0f && sw > 0f) || (su > 0f && sw < 0f))
                            {
                                var m = Vtx.Lerp(u, w, su / (su - sw));
                                lo.Add(m); hi.Add(m);
                            }
                        }
                        if (lo.Count >= 3) next.Add(lo);
                        if (hi.Count >= 3) next.Add(hi);
                    }
                    polys = next;
                }
                foreach (var poly in polys)
                    for (int i = 1; i + 1 < poly.Count; i++) made.Add((poly[0], poly[i], poly[i + 1]));
            }
            Alive[t] = false; Dirty = true; changed++;
            int sIdx = _triSurf[t];
            foreach (var (p, q, r) in made) _extraTris.Add((sIdx, Move(p), Move(q), Move(r)));
        }
        return changed;
    }

    /// <summary>Measures of the last dents: longest edge left inside the dent, deepest push (m).</summary>
    public float DentCoarsest, DentDeepest;

    private readonly List<(int surf, Vtx a, Vtx b, Vtx c)> _extraTris = new();

    private readonly List<(Vtx, Vtx, Vtx)> _small = new();

    /// <summary>Splits a triangle into four until its edges are short, but only where the torn line can pass
    /// (pieces lying clear of it, by more than their own size, are kept whole).</summary>
    private static void Subdivide(in Vtx a, in Vtx b, in Vtx c, Func<Vector3, float> f, float maxEdge, List<(Vtx, Vtx, Vtx)> outp, int depth, int maxDepth = 5)
    {
        float e = Mathf.Max(a.P.DistanceTo(b.P), Mathf.Max(b.P.DistanceTo(c.P), c.P.DistanceTo(a.P)));
        if (e <= maxEdge || depth >= maxDepth) { outp.Add((a, b, c)); return; }
        float fa = f(a.P), fb = f(b.P), fc = f(c.P);
        float m = Mathf.Min(Mathf.Abs(fa), Mathf.Min(Mathf.Abs(fb), Mathf.Abs(fc)));
        if (depth > 0 && (fa > 0) == (fb > 0) && (fb > 0) == (fc > 0) && m > e * 0.6f) { outp.Add((a, b, c)); return; }
        var ab = Vtx.Lerp(a, b, 0.5f); var bc = Vtx.Lerp(b, c, 0.5f); var ca = Vtx.Lerp(c, a, 0.5f);
        Subdivide(a, ab, ca, f, maxEdge, outp, depth + 1, maxDepth);
        Subdivide(ab, b, bc, f, maxEdge, outp, depth + 1, maxDepth);
        Subdivide(ca, bc, c, f, maxEdge, outp, depth + 1, maxDepth);
        Subdivide(ab, bc, ca, f, maxEdge, outp, depth + 1, maxDepth);
    }

    private readonly Vtx[] _cv = new Vtx[3];
    private readonly float[] _cd = new float[3];
    private readonly List<Vtx> _lo = new(4), _hi = new(4);
    private readonly List<bool> _loE = new(4), _hiE = new(4);

    private void Clip(in Vtx a, in Vtx b, in Vtx c, Func<Vector3, float> f, int s, Soup gone,
        List<(int, Vtx, Vtx, Vtx)> stay, List<(bool gone, int idx)> edgeVerts)
    {
        _cv[0] = a; _cv[1] = b; _cv[2] = c;
        var v = _cv;
        var d = _cd; d[0] = f(a.P); d[1] = f(b.P); d[2] = f(c.P);
        var lo = _lo; var hi = _hi; var loEdge = _loE; var hiEdge = _hiE;
        lo.Clear(); hi.Clear(); loEdge.Clear(); hiEdge.Clear();
        if (d[0] <= 0 && d[1] <= 0 && d[2] <= 0) { stay.Add((s, a, b, c)); return; }
        if (d[0] > 0 && d[1] > 0 && d[2] > 0)
        {
            var g0 = gone.Surface(_surfs[s].Mat);
            g0.Add(gone.Add(a)); g0.Add(gone.Add(b)); g0.Add(gone.Add(c));
            return;
        }
        for (int i = 0; i < 3; i++)
        {
            int j = (i + 1) % 3;
            if (d[i] <= 0) { lo.Add(v[i]); loEdge.Add(false); } else { hi.Add(v[i]); hiEdge.Add(false); }
            if ((d[i] <= 0) != (d[j] <= 0))
            {
                float t = d[i] / (d[i] - d[j]);
                var m = Vtx.Lerp(v[i], v[j], Mathf.Clamp(t, 0f, 1f));
                lo.Add(m); loEdge.Add(true); hi.Add(m); hiEdge.Add(true);
            }
        }
        for (int i = 1; i + 1 < lo.Count; i++) stay.Add((s, lo[0], lo[i], lo[i + 1]));
        if (hi.Count >= 3)
        {
            var g = gone.Surface(_surfs[s].Mat);
            Span<int> ids = stackalloc int[4];
            for (int i = 0; i < hi.Count; i++)
            {
                ids[i] = gone.Add(hi[i]);
                if (hiEdge[i]) edgeVerts?.Add((true, ids[i]));
            }
            for (int i = 1; i + 1 < hi.Count; i++) { g.Add(ids[0]); g.Add(ids[i]); g.Add(ids[i + 1]); }
        }
    }

    /// <summary>Adds triangles (ship space) to the ship mesh under a material of their own (torn insides).</summary>
    public void AddExtra(Material mat, List<Vtx> tris)
    {
        if (tris.Count < 3) return;
        _extra.Add(new Surf { V = tris.ToArray(), Idx = Seq(tris.Count), Mat = mat });
        Dirty = true;
    }
    private static int[] Seq(int n) { var a = new int[n]; for (int i = 0; i < n; i++) a[i] = i; return a; }

    /// <summary>Straddling triangles kept on the ship side of a cut (ship space), for edge curling before commit.</summary>
    public List<(int surf, Vtx a, Vtx b, Vtx c)> CutRemainder => _extraTris;

    /// <summary>Writes the live triangles back as the instance's own mesh (same surfaces and materials, in order).</summary>
    public void Commit()
    {
        var b = PrepareCommit();
        if (b != null) ApplyCommit(b);
    }

    /// <summary>Main thread: the mesh the ship shows now, from <see cref="PrepareCommit"/>.</summary>
    public void ApplyCommit(Soup.Built b) => ApplyMesh(b.Make());

    /// <summary>Main thread: show an already made mesh, keeping the instance's override materials.</summary>
    public void ApplyMesh(ArrayMesh mesh)
    {
        var overrides = new List<Material>();
        for (int s = 0; s < Mi.GetSurfaceOverrideMaterialCount(); s++) overrides.Add(Mi.GetSurfaceOverrideMaterial(s));
        Mi.Mesh = mesh;
        for (int s = 0; s < overrides.Count && s < mesh.GetSurfaceCount(); s++)
            if (overrides[s] != null) Mi.SetSurfaceOverrideMaterial(s, overrides[s]);
    }

    /// <summary>The arrays of what is left (plain C#, any thread); null when nothing changed.</summary>
    public Soup.Built PrepareCommit()
    {
        if (!Dirty) return null;
        Dirty = false;
        var soup = new Soup();
        CopyFlags(soup);
        // keep the surface order: override materials and other systems index surfaces
        var lists = new List<List<int>>();
        foreach (var sf in _surfs) { var l = new List<int>(); soup.Surfaces.Add((sf.Mat, l)); lists.Add(l); }
        var maps = new Dictionary<(int, int), int>();
        for (int t = 0; t < TriCount; t++)
        {
            if (!Alive[t]) continue;
            int s = _triSurf[t], b = _triBase[t];
            var sf = _surfs[s];
            for (int k = 0; k < 3; k++)
            {
                int vi = sf.Idx[b + k];
                if (!maps.TryGetValue((s, vi), out int n)) { n = soup.Add(sf.V[vi]); maps[(s, vi)] = n; }
                lists[s].Add(n);
            }
        }
        foreach (var (s, a, b, c) in _extraTris) { lists[s].Add(soup.Add(a)); lists[s].Add(soup.Add(b)); lists[s].Add(soup.Add(c)); }
        foreach (var ex in _extra)
        {
            var l = new List<int>();
            soup.Surfaces.Add((ex.Mat, l));
            foreach (int i in ex.Idx) l.Add(soup.Add(ex.V[i]));
        }
        return soup.Build(ToShip.AffineInverse(), keepEmpty: true);
    }

    public int LiveTris { get { int n = 0; for (int t = 0; t < TriCount; t++) if (Alive[t]) n++; return n + _extraTris.Count; } }
}
