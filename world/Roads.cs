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
        public int Depth;                     // 0 = trunk from the hub, +1 per branch level
        public string From, To;               // site names ("A depot", or "A base" / "road" for the junction end)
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

        var wn = new Noise2D(_g.Seed + 101);
        _wander = new float[Grid * Grid];
        Parallel.For(0, Grid, z =>
        {
            for (int x = 0; x < Grid; x++)
            {
                Vector2 w = ToWorld(x, z);
                _wander[z * Grid + x] = 1f + 0.25f * Mathf.Clamp(wn.Fbm(w.X / 700f, w.Y / 700f, 3) * 2f, -1f, 1f);
            }
        });
        BuildNetwork(log);
        Mask = new float[n * n];
        foreach (Road r in List) Carve(r);
        log($"roads {Time.GetTicksMsec() - t0} ms");
    }

    // --- A* ---------------------------------------------------------------------------------

    private static readonly (int dx, int dz)[] Moves = BuildMoves();

    /// <summary>
    /// All primitive moves up to 4 cells (48 directions, every 7-14 degrees). Fine angles let a road
    /// traverse a steep slope almost along the contour, so it can climb in hairpins instead of going
    /// round the mountain (8 neighbours + knight moves could only climb slopes up to ~30 %).
    /// </summary>
    private static (int, int)[] BuildMoves()
    {
        var m = new List<(int, int)>();
        for (int dz = -4; dz <= 4; dz++)
        for (int dx = -4; dx <= 4; dx++)
        {
            if (dx == 0 && dz == 0) continue;
            if (Gcd(Math.Abs(dx), Math.Abs(dz)) != 1) continue;
            m.Add((dx, dz));
        }
        return m.ToArray();
    }

    private float _bulge = 6f; // m a long move may deviate from the ground it crosses (relaxed on the last try)

    private static int Gcd(int a, int b) => b == 0 ? a : Gcd(b, a % b);

    /// <summary>Cells crossed by a long move must be land, off the network and not bulge above or below the leg.</summary>
    private bool MoveClear(int cx, int cz, int dx, int dz, float ch, float nh, bool toGoal)
    {
        int steps = Math.Max(Math.Abs(dx), Math.Abs(dz));
        for (int k = 1; k < steps; k++)
        {
            float t = k / (float)steps;
            int x = (int)MathF.Round(cx + dx * t), z = (int)MathF.Round(cz + dz * t);
            int i = z * Grid + x;
            if (_netRoad[i] != -1) return false; // never jump across a road
            float h = _coarse[i];
            if (h < 2.5f && !toGoal) return false;
            if (MathF.Abs(h - Mathf.Lerp(ch, nh, t)) > _bulge) return false;
        }
        return true;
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

    // --- network ---------------------------------------------------------------------------

    private float[] _wander;  // per coarse cell cost factor 0.75..1.25 (seeded low-frequency noise)
    private int[] _netRoad;   // per coarse cell: -1 none, -2 hub pad, else road index
    private int[] _netPt;     // road point index for that cell
    private bool[] _nearNet;  // within 3 cells of the network but not on it

    /// <summary>
    /// Per landmass, grow a tree from the hub (base, else plateau, else the first site): sites are
    /// connected in order of importance, each by the cheapest route to the nearest point of the
    /// network built so far, so roads meet in T-junctions and never run in parallel or cross.
    /// </summary>
    private void BuildNetwork(Action<string> log)
    {
        int N = Grid * Grid;
        _netRoad = new int[N];
        _netPt = new int[N];
        _nearNet = new bool[N];
        Array.Fill(_netRoad, -1);
        var byLand = new SortedDictionary<int, List<TerrainGenerator.Site>>();
        foreach (var s in _g.Sites)
        {
            if (!byLand.TryGetValue(s.Landmass, out var l)) byLand[s.Landmass] = l = new();
            l.Add(s);
        }
        foreach (var (land, sites) in byLand)
        {
            if (sites.Count < 2) continue;
            var hub = sites.Find(s => s.Kind == TerrainGenerator.SiteKind.Base)
                      ?? sites.Find(s => s.Kind == TerrainGenerator.SiteKind.Plateau) ?? sites[0];
            Vector2 hubP = SnapToLand(hub.Pos);
            int hc = ToCell(hubP.Y) * Grid + ToCell(hubP.X);
            _netRoad[hc] = -2;
            var hubCells = new List<int> { hc };
            bool start = sites.Exists(s => s.Kind == TerrainGenerator.SiteKind.Base);
            sites.Sort((a, b) =>
            {
                int ra = Rank(a.Kind), rb = Rank(b.Kind);
                return ra != rb ? ra.CompareTo(rb) : a.Pos.DistanceTo(hub.Pos).CompareTo(b.Pos.DistanceTo(hub.Pos));
            });
            foreach (var s in sites)
            {
                if (s == hub) continue;
                Kind kind = KindFor(s.Kind, start);
                Vector2 from = SnapToLand(s.Pos);
                int fc = ToCell(from.Y) * Grid + ToCell(from.X);
                if (_netRoad[fc] != -1)
                {
                    log($"road {s.Name}: already on the network");
                    continue;
                }
                // The profile may later use the grade this route was found with (A* allows 1.6x the soft limit),
                // or a grade-limited profile leaves the ground and the carve cuts walls tens of metres high.
                float used = kind == Kind.Asphalt ? 0.085f : 0.13f;
                var path = FindPathToNetwork(from, used, out int hit);
                if (path == null) path = FindPathToNetwork(from, used = kind == Kind.Asphalt ? 0.14f : 0.2f, out hit);
                if (path == null) path = FindPathToNetwork(from, used = 0.3f, out hit);
                if (path == null)
                {
                    _bulge = 25f;
                    path = FindPathToNetwork(from, used = 0.3f, out hit);
                    _bulge = 6f;
                }
                if (path == null)
                {
                    log($"road {s.Name}: no path");
                    continue;
                }
                Road parent = _netRoad[hit] >= 0 ? List[_netRoad[hit]] : null;
                int pIdx = parent != null ? _netPt[hit] : -1;
                path[^1] = parent != null ? new Vector2(parent.Points[pIdx].X, parent.Points[pIdx].Z) : hubP;
                Road r = MakeRoad(path, kind, used * 1.6f, parent, pIdx);
                log($"road {s.Name}: max cut/fill {MaxCut(r):0.0} m");
                r.Depth = parent != null ? parent.Depth + 1 : 0;
                r.From = s.Name;
                r.To = parent != null ? parent.From + " road" : hub.Name;
                List.Add(r);
                MarkNetwork(List.Count - 1);
                log($"road {s.Name} -> {r.To}: {r.Length / 1000f:0.0} km {kind}");
            }
        }
    }

    private static int Rank(TerrainGenerator.SiteKind k) => k switch
    {
        TerrainGenerator.SiteKind.Harbour => 0,
        TerrainGenerator.SiteKind.Depot => 1,
        TerrainGenerator.SiteKind.Shipyard => 2,
        TerrainGenerator.SiteKind.Missile => 3,
        TerrainGenerator.SiteKind.Radar => 4,
        TerrainGenerator.SiteKind.Plateau => 4,
        _ => 5,
    };

    private static Kind KindFor(TerrainGenerator.SiteKind k, bool startLand) => k switch
    {
        TerrainGenerator.SiteKind.Harbour => startLand ? Kind.Asphalt : Kind.Track,
        TerrainGenerator.SiteKind.Depot or TerrainGenerator.SiteKind.Shipyard or TerrainGenerator.SiteKind.Missile => Kind.Asphalt,
        TerrainGenerator.SiteKind.Radar => startLand ? Kind.Asphalt : Kind.Track,
        _ => Kind.Track,
    };

    private void MarkNetwork(int ri)
    {
        Road r = List[ri];
        for (int i = 0; i < r.Points.Count; i++)
        {
            int c = ToCell(r.Points[i].Z) * Grid + ToCell(r.Points[i].X);
            if (_netRoad[c] == -1)
            {
                _netRoad[c] = ri;
                _netPt[c] = i;
            }
        }
        for (int i = 0; i < r.Points.Count; i += 2)
        {
            int cx = ToCell(r.Points[i].X), cz = ToCell(r.Points[i].Z);
            for (int dz = -5; dz <= 5; dz++)
            for (int dx = -5; dx <= 5; dx++)
            {
                int x = cx + dx, z = cz + dz;
                if (x < 0 || z < 0 || x >= Grid || z >= Grid || dx * dx + dz * dz > 26) continue;
                _nearNet[z * Grid + x] = true;
            }
        }
    }

    /// <summary>
    /// Cheapest route from the network to a site: A* seeded with every network cell of this landmass
    /// at cost 0, aimed at the site, so the site joins wherever the connection is truly cheapest.
    /// Returns cells from the site to the network; hit = the network cell it leaves from.
    /// </summary>
    private List<Vector2> FindPathToNetwork(Vector2 from, float maxGrade, out int hit)
    {
        hit = -1;
        int tx = ToCell(from.X), tz = ToCell(from.Y);
        int goal = tz * Grid + tx;
        int N = Grid * Grid;
        var g = new float[N];
        Array.Fill(g, float.MaxValue);
        var parent = new int[N];
        var closed = new bool[N];
        var open = new PriorityQueue<int, float>();
        float H(int c)
        {
            float hx = (tx - c % Grid) * _cell, hz = (tz - c / Grid) * _cell;
            return MathF.Sqrt(hx * hx + hz * hz);
        }
        for (int i = 0; i < N; i++)
        {
            if (_netRoad[i] == -1 || H(i) > 30000f) continue;
            g[i] = 0f;
            parent[i] = -1;
            open.Enqueue(i, H(i));
        }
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
                if (closed[ni] || _netRoad[ni] != -1) continue;
                float nh = _coarse[ni];
                if (nh < 2.5f && ni != goal) continue; // stay on land
                float dist = MathF.Sqrt(dx * dx + dz * dz) * _cell;
                float grade = MathF.Abs(nh - ch) / dist;
                if (grade > maxGrade * 1.6f) continue;
                if ((Math.Abs(dx) > 1 || Math.Abs(dz) > 1) && !MoveClear(cx, cz, dx, dz, ch, nh, ni == goal)) continue;
                float sxs = (_coarse[ni + 1] - _coarse[ni - 1]) / (2 * _cell);
                float szs = (_coarse[ni + Grid] - _coarse[ni - Grid]) / (2 * _cell);
                float slope = MathF.Sqrt(sxs * sxs + szs * szs);
                float cost = dist * (1f + MathF.Max(0f, grade - maxGrade) * 120f + grade * 6f + slope * slope * 3f);
                // Running alongside the network without joining it makes parallel roads: discourage.
                if (_nearNet[ni]) cost *= 1.8f;
                cost *= _wander[ni]; // gentle preference field: routes over open ground drift instead of running dead straight
                float ng = g[cur] + cost;
                if (ng < g[ni])
                {
                    g[ni] = ng;
                    parent[ni] = cur;
                    open.Enqueue(ni, ng + H(ni));
                }
            }
        }
        if (!closed[goal]) return null;
        var cells = new List<Vector2> { from };
        int c = parent[goal];
        if (c < 0) return null;
        while (parent[c] >= 0)
        {
            cells.Add(ToWorld(c % Grid, c / Grid));
            c = parent[c];
        }
        cells.Add(ToWorld(c % Grid, c / Grid));
        hit = c;
        return cells;
    }

    // --- spline, profile, carve -------------------------------------------------------------

    private Road MakeRoad(List<Vector2> path, Kind kind, float maxGrade, Road join = null, int joinIdx = -1)
    {
        // Drop grid zig-zags first (Douglas-Peucker, 10 m), then Chaikin rounds the corners.
        // Any-angle smoothing: replace grid staircases by the longest straight legs that keep the grade,
        // so climbs become clean legs and hairpins instead of jagged wiggles.
        List<Vector2> p = Simplify(PullString(path, maxGrade / 1.6f * 1.1f), 6f);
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
        float maxStep = maxGrade * Spacing;
        for (int i = 1; i < n; i++) h[i] = Mathf.Clamp(h[i], h[i - 1] - maxStep, h[i - 1] + maxStep);
        if (join != null)
        {
            // Junction: meet the parent road's surface, easing the difference in over the last 200 m.
            float d = join.Points[joinIdx].Y - h[n - 1];
            for (int i = 0; i < n; i++) h[i] += d * Mathf.SmoothStep(0f, 1f, 1f - (n - 1 - i) * Spacing / 200f);
            h[n - 1] = join.Points[joinIdx].Y;
        }
        for (int i = n - 2; i >= 0; i--) h[i] = Mathf.Clamp(h[i], h[i + 1] - maxStep, h[i + 1] + maxStep);

        var road = new Road { Kind = kind, HalfWidth = kind == Kind.Asphalt ? 4.5f : 2f, Length = (n - 1) * Spacing };
        for (int i = 0; i < n; i++) road.Points.Add(new Vector3(pts[i].X, MathF.Max(h[i], 1.8f), pts[i].Y));
        if (join != null)
        {
            // Stop the ribbon just inside the parent's edge so the two surfaces overlap only slightly.
            Vector3 j = join.Points[joinIdx];
            while (road.Points.Count > 3 && new Vector2(road.Points[^1].X - j.X, road.Points[^1].Z - j.Z).Length() < join.HalfWidth * 0.6f)
                road.Points.RemoveAt(road.Points.Count - 1);
            road.Length = (road.Points.Count - 1) * Spacing;
        }
        return road;
    }

    private float MaxCut(Road r)
    {
        float m = 0f;
        foreach (Vector3 p in r.Points) m = MathF.Max(m, MathF.Abs(p.Y - MathF.Max(SampleHeight(new Vector2(p.X, p.Z)), 1.8f)));
        return m;
    }

    private List<Vector2> PullString(List<Vector2> path, float maxGrade)
    {
        if (path.Count < 3) return path;
        var res = new List<Vector2> { path[0] };
        int i = 0;
        while (i < path.Count - 1)
        {
            int best = i + 1;
            for (int j = i + 2; j < path.Count; j++)
            {
                if (path[i].DistanceTo(path[j]) > 320f) break; // longer legs read as surveyed straights over meadow
                if (LegOk(path[i], path[j], maxGrade)) best = j;
            }
            res.Add(path[best]);
            i = best;
        }
        return res;
    }

    private bool LegOk(Vector2 a, Vector2 b, float maxGrade)
    {
        float len = a.DistanceTo(b);
        int steps = Math.Max(1, (int)(len / 16f));
        float prev = SampleCoarse(a);
        for (int k = 1; k <= steps; k++)
        {
            float h = SampleCoarse(a.Lerp(b, k / (float)steps));
            if (h < 2.5f || MathF.Abs(h - prev) / (len / steps) > maxGrade) return false;
            prev = h;
        }
        return true;
    }

    private float SampleCoarse(Vector2 w)
    {
        float fx = (w.X + TerrainGenerator.WorldSize / 2) / _cell - 0.5f, fz = (w.Y + TerrainGenerator.WorldSize / 2) / _cell - 0.5f;
        int x = Math.Clamp((int)MathF.Floor(fx), 0, Grid - 2), z = Math.Clamp((int)MathF.Floor(fz), 0, Grid - 2);
        float tx = Mathf.Clamp(fx - x, 0f, 1f), tz = Mathf.Clamp(fz - z, 0f, 1f);
        float a = Mathf.Lerp(_coarse[z * Grid + x], _coarse[z * Grid + x + 1], tx);
        float b = Mathf.Lerp(_coarse[(z + 1) * Grid + x], _coarse[(z + 1) * Grid + x + 1], tx);
        return Mathf.Lerp(a, b, tz);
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
            float lift = 0.12f - 0.03f * Math.Min(r.Depth, 3); // branches sit just under their parent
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
                st.AddVertex(pts[i] - side + Vector3.Up * lift);
                st.SetNormal(Vector3.Up);
                st.SetUV(new Vector2(1f, along / 10f));
                st.AddVertex(pts[i] + side + Vector3.Up * lift);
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
