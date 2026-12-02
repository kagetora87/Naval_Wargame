using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

namespace NavalWargame.World;

/// <summary>
/// Road network: A* over the heightmap with a grade limit and side-slope penalty (switchbacks emerge
/// on steep ground), smoothed into splines, given a smoothed longitudinal profile, then cut and
/// filled into the heightmap. Each road becomes a ribbon mesh (asphalt with gravel shoulders, or a
/// gravel track) that sits on the carved ground. See docs/terrain-spec.md section 4.
/// </summary>
public sealed class Roads
{
    public enum Kind { Asphalt, Track }

    public sealed class Road
    {
        public Kind Kind;
        public List<Vector3> Points = new(); // 4 m spacing, y = road surface height
        public float HalfWidth;               // carriageway + shoulders, half
        public float Length;
    }

    public readonly List<Road> List = new();
    public float[] Mask; // Res*Res, 0..1 road / verge influence

    private const int Grid = 1024;
    private const float Spacing = 4f;

    private readonly TerrainGenerator _g;
    private float[] _coarse;
    private float _cell;

    public Roads(TerrainGenerator g) { _g = g; }

    public void Build(Action<string> log)
    {
        ulong t0 = Time.GetTicksMsec();
        int n = TerrainGenerator.Res;
        int f = n / Grid;
        _cell = TerrainGenerator.WorldSize / Grid;
        _coarse = new float[Grid * Grid];
        Parallel.For(0, Grid, z =>
        {
            for (int x = 0; x < Grid; x++)
            {
                float s = 0f;
                for (int a = 0; a < f; a++)
                for (int b = 0; b < f; b++)
                    s += _g.Heights[(z * f + a) * n + x * f + b];
                _coarse[z * Grid + x] = s / (f * f);
            }
        });

        var links = new List<(string a, string b, Kind k)>
        {
            ("A harbour", "A base", Kind.Asphalt), ("A base", "A west terrace", Kind.Asphalt),
            ("A base", "A east terrace", Kind.Asphalt), ("A east terrace", "A ridge radar", Kind.Asphalt),
            ("A west terrace", "A ridge radar", Kind.Track),
            ("B harbour", "B base", Kind.Asphalt), ("B base", "B saddle", Kind.Asphalt),
            ("B saddle", "B east terrace", Kind.Asphalt), ("B saddle", "B west summit", Kind.Track),
            ("C landing", "C plateau", Kind.Track),
        };
        foreach (var (a, b, k) in links)
        {
            var sa = _g.Sites.Find(s => s.Name == a);
            var sb = _g.Sites.Find(s => s.Name == b);
            if (sa == null || sb == null) continue;
            List<Vector2> path = FindPath(SnapToLand(sa.Pos), SnapToLand(sb.Pos), k == Kind.Asphalt ? 0.085f : 0.13f);
            path ??= FindPath(SnapToLand(sa.Pos), SnapToLand(sb.Pos), k == Kind.Asphalt ? 0.14f : 0.2f);
            if (path == null)
            {
                log($"road {a} -> {b}: no path");
                continue;
            }
            Road r = MakeRoad(path, k);
            List.Add(r);
            log($"road {a} -> {b}: {r.Length / 1000f:0.0} km");
        }
        Mask = new float[n * n];
        foreach (Road r in List) Carve(r);
        log($"roads {Time.GetTicksMsec() - t0} ms");
    }

    // --- A* ---------------------------------------------------------------------------------

    private static readonly (int dx, int dz)[] Moves = BuildMoves();

    private static (int, int)[] BuildMoves()
    {
        var m = new List<(int, int)>();
        for (int dz = -2; dz <= 2; dz++)
        for (int dx = -2; dx <= 2; dx++)
        {
            if (dx == 0 && dz == 0) continue;
            if (Math.Abs(dx) == 2 && Math.Abs(dz) == 2) continue;
            if ((Math.Abs(dx) == 2 && dz == 0) || (Math.Abs(dz) == 2 && dx == 0)) continue;
            m.Add((dx, dz));
        }
        return m.ToArray(); // 8 neighbours + 8 knight moves
    }

    private int ToCell(float w) => Math.Clamp((int)((w + TerrainGenerator.WorldSize / 2) / _cell), 0, Grid - 1);
    private Vector2 ToWorld(int x, int z) => new(-TerrainGenerator.WorldSize / 2 + (x + 0.5f) * _cell, -TerrainGenerator.WorldSize / 2 + (z + 0.5f) * _cell);

    /// <summary>Nearest cell at least 4 m above sea within 800 m (road ends at quays and landings).</summary>
    private Vector2 SnapToLand(Vector2 w)
    {
        int cx = ToCell(w.X), cz = ToCell(w.Y);
        if (_coarse[cz * Grid + cx] >= 4f) return w;
        int r = (int)(800f / _cell);
        float best = float.MaxValue;
        Vector2 res = w;
        for (int z = Math.Max(1, cz - r); z < Math.Min(Grid - 1, cz + r); z++)
        for (int x = Math.Max(1, cx - r); x < Math.Min(Grid - 1, cx + r); x++)
        {
            if (_coarse[z * Grid + x] < 4f) continue;
            float d = (x - cx) * (x - cx) + (z - cz) * (z - cz);
            if (d < best)
            {
                best = d;
                res = ToWorld(x, z);
            }
        }
        return res;
    }

    private List<Vector2> FindPath(Vector2 from, Vector2 to, float maxGrade)
    {
        int sx = ToCell(from.X), sz = ToCell(from.Y), tx = ToCell(to.X), tz = ToCell(to.Y);
        int N = Grid * Grid;
        var g = new float[N];
        Array.Fill(g, float.MaxValue);
        var parent = new int[N];
        var closed = new bool[N];
        var open = new PriorityQueue<int, float>();
        int start = sz * Grid + sx, goal = tz * Grid + tx;
        g[start] = 0f;
        open.Enqueue(start, 0f);
        while (open.Count > 0)
        {
            int cur = open.Dequeue();
            if (closed[cur]) continue;
            closed[cur] = true;
            if (cur == goal) break;
            int cx = cur % Grid, cz = cur / Grid;
            float ch = _coarse[cur];
            foreach (var (dx, dz) in Moves)
            {
                int nx = cx + dx, nz = cz + dz;
                if (nx < 1 || nz < 1 || nx >= Grid - 1 || nz >= Grid - 1) continue;
                int ni = nz * Grid + nx;
                if (closed[ni]) continue;
                float nh = _coarse[ni];
                if (nh < 2.5f && ni != goal) continue; // stay on land
                float dist = MathF.Sqrt(dx * dx + dz * dz) * _cell;
                float grade = MathF.Abs(nh - ch) / dist;
                if (grade > maxGrade * 1.6f) continue;
                // Side slope: steep ground across the road means big cuts; avoid but allow.
                float sxs = (_coarse[ni + 1] - _coarse[ni - 1]) / (2 * _cell);
                float szs = (_coarse[ni + Grid] - _coarse[ni - Grid]) / (2 * _cell);
                float slope = MathF.Sqrt(sxs * sxs + szs * szs);
                float cost = dist * (1f + MathF.Max(0f, grade - maxGrade) * 120f + grade * 6f + slope * slope * 8f);
                float ng = g[cur] + cost;
                if (ng < g[ni])
                {
                    g[ni] = ng;
                    parent[ni] = cur;
                    float hx = (tx - nx) * _cell, hz = (tz - nz) * _cell;
                    open.Enqueue(ni, ng + MathF.Sqrt(hx * hx + hz * hz));
                }
            }
        }
        if (!closed[goal]) return null;
        var cells = new List<Vector2>();
        for (int c = goal; c != start; c = parent[c]) cells.Add(ToWorld(c % Grid, c / Grid));
        cells.Add(from);
        cells.Reverse();
        cells[^1] = to;
        return cells;
    }

    // --- spline, profile, carve -------------------------------------------------------------

    private Road MakeRoad(List<Vector2> path, Kind kind)
    {
        // Drop grid zig-zags first (Douglas-Peucker, 10 m), then Chaikin rounds the corners.
        List<Vector2> p = Simplify(path, 10f);
        for (int it = 0; it < 4; it++)
        {
            var q = new List<Vector2> { p[0] };
            for (int i = 0; i + 1 < p.Count; i++)
            {
                q.Add(p[i].Lerp(p[i + 1], 0.25f));
                q.Add(p[i].Lerp(p[i + 1], 0.75f));
            }
            q.Add(p[^1]);
            p = q;
        }
        // Resample at even spacing.
        var pts = new List<Vector2> { p[0] };
        float carry = 0f;
        for (int i = 0; i + 1 < p.Count; i++)
        {
            Vector2 a = p[i], b = p[i + 1];
            float len = a.DistanceTo(b);
            float t = Spacing - carry;
            while (t <= len)
            {
                pts.Add(a.Lerp(b, t / len));
                t += Spacing;
            }
            carry = len - (t - Spacing);
        }
        pts.Add(p[^1]);

        // Longitudinal profile: ground height, smoothed and grade limited, never below 1.8 m.
        int n = pts.Count;
        var h = new float[n];
        for (int i = 0; i < n; i++) h[i] = MathF.Max(SampleHeight(pts[i]), 1.8f);
        for (int it = 0; it < 4; it++)
        {
            var s = new float[n];
            for (int i = 0; i < n; i++)
            {
                float sum = 0f;
                int c = 0;
                for (int k = -10; k <= 10; k++)
                {
                    int j = Math.Clamp(i + k, 0, n - 1);
                    sum += h[j];
                    c++;
                }
                s[i] = sum / c;
            }
            h = s;
        }
        float maxStep = (kind == Kind.Asphalt ? 0.09f : 0.14f) * Spacing;
        for (int i = 1; i < n; i++) h[i] = Mathf.Clamp(h[i], h[i - 1] - maxStep, h[i - 1] + maxStep);
        for (int i = n - 2; i >= 0; i--) h[i] = Mathf.Clamp(h[i], h[i + 1] - maxStep, h[i + 1] + maxStep);

        var road = new Road { Kind = kind, HalfWidth = kind == Kind.Asphalt ? 4.5f : 2f, Length = (n - 1) * Spacing };
        for (int i = 0; i < n; i++) road.Points.Add(new Vector3(pts[i].X, MathF.Max(h[i], 1.8f), pts[i].Y));
        return road;
    }

    private static List<Vector2> Simplify(List<Vector2> pts, float tol)
    {
        if (pts.Count < 3) return pts;
        var keep = new bool[pts.Count];
        keep[0] = keep[^1] = true;
        var stack = new Stack<(int, int)>();
        stack.Push((0, pts.Count - 1));
        while (stack.Count > 0)
        {
            var (a, b) = stack.Pop();
            float best = 0f;
            int bi = -1;
            for (int i = a + 1; i < b; i++)
            {
                Vector2 ab = pts[b] - pts[a];
                float t = Mathf.Clamp((pts[i] - pts[a]).Dot(ab) / MathF.Max(ab.LengthSquared(), 1e-4f), 0f, 1f);
                float d = (pts[i] - (pts[a] + ab * t)).Length();
                if (d > best)
                {
                    best = d;
                    bi = i;
                }
            }
            if (bi >= 0 && best > tol)
            {
                keep[bi] = true;
                stack.Push((a, bi));
                stack.Push((bi, b));
            }
        }
        var res = new List<Vector2>();
        for (int i = 0; i < pts.Count; i++) if (keep[i]) res.Add(pts[i]);
        return res;
    }

    private float SampleHeight(Vector2 w)
    {
        int n = TerrainGenerator.Res;
        float cell = TerrainGenerator.WorldSize / n;
        float fx = (w.X + TerrainGenerator.WorldSize / 2) / cell - 0.5f;
        float fz = (w.Y + TerrainGenerator.WorldSize / 2) / cell - 0.5f;
        int x = Math.Clamp((int)fx, 0, n - 2), z = Math.Clamp((int)fz, 0, n - 2);
        float tx = Mathf.Clamp(fx - x, 0f, 1f), tz = Mathf.Clamp(fz - z, 0f, 1f);
        float[] hh = _g.Heights;
        float a = Mathf.Lerp(hh[z * n + x], hh[z * n + x + 1], tx);
        float b = Mathf.Lerp(hh[(z + 1) * n + x], hh[(z + 1) * n + x + 1], tx);
        return Mathf.Lerp(a, b, tz);
    }

    /// <summary>Cut and fill: blend the ground to the road surface over the road plus a 6-15 m verge.</summary>
    private void Carve(Road r)
    {
        int n = TerrainGenerator.Res;
        float cell = TerrainGenerator.WorldSize / n;
        float flatW = r.HalfWidth + 7f; // the terrain's B-spline sampling spans ~16 m: keep that flat
        float blendW = r.Kind == Kind.Asphalt ? 16f : 10f;
        float reach = flatW + blendW;
        // Nearest-road-point per texel inside the road's band.
        var best = new Dictionary<int, (float d, float h)>();
        var pts = r.Points;
        for (int i = 0; i + 1 < pts.Count; i++)
        {
            Vector2 a = new(pts[i].X, pts[i].Z), b = new(pts[i + 1].X, pts[i + 1].Z);
            int x0 = Math.Max(0, (int)((MathF.Min(a.X, b.X) - reach + TerrainGenerator.WorldSize / 2) / cell));
            int x1 = Math.Min(n - 1, (int)((MathF.Max(a.X, b.X) + reach + TerrainGenerator.WorldSize / 2) / cell));
            int z0 = Math.Max(0, (int)((MathF.Min(a.Y, b.Y) - reach + TerrainGenerator.WorldSize / 2) / cell));
            int z1 = Math.Min(n - 1, (int)((MathF.Max(a.Y, b.Y) + reach + TerrainGenerator.WorldSize / 2) / cell));
            for (int z = z0; z <= z1; z++)
            for (int x = x0; x <= x1; x++)
            {
                var w = new Vector2(-TerrainGenerator.WorldSize / 2 + (x + 0.5f) * cell, -TerrainGenerator.WorldSize / 2 + (z + 0.5f) * cell);
                Vector2 ab = b - a;
                float t = Mathf.Clamp((w - a).Dot(ab) / MathF.Max(ab.LengthSquared(), 1e-4f), 0f, 1f);
                float d = (w - (a + ab * t)).Length();
                if (d > reach) continue;
                int idx = z * n + x;
                if (!best.TryGetValue(idx, out var cur) || d < cur.d)
                    best[idx] = (d, Mathf.Lerp(pts[i].Y, pts[i + 1].Y, t));
            }
        }
        foreach (var (idx, v) in best)
        {
            float k = 1f - Mathf.SmoothStep(flatW, reach, v.d);
            // Fill slopes are gentler than cuts: when the road is above ground, widen the blend.
            float target = v.h - 0.25f;
            _g.Heights[idx] = Mathf.Lerp(_g.Heights[idx], target, k);
            Mask[idx] = MathF.Max(Mask[idx], 1f - Mathf.SmoothStep(r.HalfWidth, reach, v.d));
        }
    }

    // --- meshes -----------------------------------------------------------------------------

    /// <summary>One ribbon mesh per road kind. UV.x across (0..1), UV.y along (metres / 10).</summary>
    public ArrayMesh BuildMesh(Kind kind)
    {
        if (!List.Exists(r => r.Kind == kind)) return null;
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        int v = 0;
        foreach (Road r in List)
        {
            if (r.Kind != kind) continue;
            var pts = r.Points;
            float along = 0f;
            int first = v;
            for (int i = 0; i < pts.Count; i++)
            {
                Vector3 prev = pts[Math.Max(0, i - 1)], next = pts[Math.Min(pts.Count - 1, i + 1)];
                Vector3 dir = next - prev;
                dir.Y = 0f;
                dir = dir.Normalized();
                Vector3 side = new Vector3(-dir.Z, 0f, dir.X) * r.HalfWidth;
                if (i > 0) along += pts[i].DistanceTo(pts[i - 1]);
                st.SetNormal(Vector3.Up);
                st.SetUV(new Vector2(0f, along / 10f));
                st.AddVertex(pts[i] - side + Vector3.Up * 0.12f);
                st.SetNormal(Vector3.Up);
                st.SetUV(new Vector2(1f, along / 10f));
                st.AddVertex(pts[i] + side + Vector3.Up * 0.12f);
                v += 2;
            }
            for (int i = 0; i + 1 < pts.Count; i++)
            {
                int a = first + i * 2;
                st.AddIndex(a);
                st.AddIndex(a + 2);
                st.AddIndex(a + 1);
                st.AddIndex(a + 1);
                st.AddIndex(a + 2);
                st.AddIndex(a + 3);
            }
        }
        st.GenerateTangents();
        return st.Commit();
    }
}
