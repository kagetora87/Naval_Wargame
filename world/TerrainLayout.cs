using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

namespace NavalWargame.World;

/// <summary>
/// Seeded theatre layout and site planning (see docs/workflows/procedural-theatre.md).
///
/// Layout: two start landmasses on opposite sides of the map (Massif or Twin archetype, long axis
/// across the line between them), a central Table island offset from the fleet anchorage, 0-2 medium
/// hill islands and 4-7 islets, all kept apart by channels at least 2 km wide.
///
/// Sites are placed by scoring a coarse (64 m) shape map: harbour + base bench on each start
/// landmass, then a logistics depot (low flat ground 1.2-4 km behind the base), coastal missile
/// batteries (flat, 0.4-2.5 km from the coast, facing the enemy), a radar on a shoulder near the
/// summit, a shipyard (sheltered low coast with open water, own basin) and piers (low coast, small
/// basin). Every site name starts with its landmass tag (A, B, C ...).
/// </summary>
public sealed partial class TerrainGenerator
{
    public enum Archetype { Massif, Twin, Table, Hill, Islet }
    public enum Role { Start, Central, Minor, Islet }

    /// <summary>Kept clear of land so the test fleet (around the origin) always floats.</summary>
    private static readonly Vector2 Anchorage = new(-400f, 0f);
    private const float AnchorageRadius = 1900f;
    private const float MapHalf = 15200f; // land stays inside this square

    public IReadOnlyList<(Vector2 centre, Vector2 radii, float angle, char tag, Archetype kind)> LandmassInfo()
    {
        var res = new List<(Vector2, Vector2, float, char, Archetype)>();
        foreach (Landmass l in _lands) res.Add((l.Centre, l.Radii, l.Angle, l.Tag, l.Kind));
        return res;
    }

    /// <summary>Stable hash of the planned sites, stored in the terrain cache to catch stale files.</summary>
    public int LayoutHash()
    {
        unchecked
        {
            int h = 17;
            foreach (Site s in Sites)
            {
                foreach (char c in s.Name) h = h * 31 + c;
                h = h * 31 + (int)s.Kind;
                h = h * 31 + (int)MathF.Round(s.Pos.X);
                h = h * 31 + (int)MathF.Round(s.Pos.Y);
            }
            return h;
        }
    }

    // --- layout -------------------------------------------------------------------------------

    private static float Rf(Random r, float a, float b) => a + (float)r.NextDouble() * (b - a);

    /// <summary>Ellipse radius of landmass l in world direction u (unit).</summary>
    private static float Extent(Landmass l, Vector2 u)
    {
        Vector2 q = u.Rotated(l.Angle);
        return 1f / MathF.Sqrt(q.X * q.X / (l.Radii.X * l.Radii.X) + q.Y * q.Y / (l.Radii.Y * l.Radii.Y));
    }

    /// <summary>Coastline wobble and domain warp push the coast up to ~1.3 radii out, plus a 2 km channel.</summary>
    private bool Fits(Landmass l, float channel = 2000f)
    {
        const float Grow = 1.28f;
        float ex = Extent(l, Vector2.Right) * Grow + 500f, ez = Extent(l, Vector2.Down) * Grow + 500f;
        if (MathF.Abs(l.Centre.X) + ex > MapHalf || MathF.Abs(l.Centre.Y) + ez > MapHalf) return false;
        Vector2 toA = Anchorage - l.Centre;
        if (toA.Length() < Extent(l, toA.Normalized()) * Grow + 500f + AnchorageRadius) return false;
        foreach (Landmass o in _lands)
        {
            Vector2 d = o.Centre - l.Centre;
            float dist = d.Length();
            Vector2 u = d / MathF.Max(dist, 1f);
            if (dist < (Extent(l, u) + Extent(o, -u)) * Grow + 1000f + channel) return false;
        }
        return true;
    }

    private static Vector2[] RidgeSpine(Random r, int points)
    {
        var s = new Vector2[points];
        float y = Rf(r, -0.05f, 0.22f);
        for (int i = 0; i < points; i++)
        {
            float x = Mathf.Lerp(-0.74f, 0.72f, i / (float)(points - 1)) + Rf(r, -0.05f, 0.05f);
            s[i] = new Vector2(x, y);
            y = Mathf.Clamp(y + Rf(r, -0.13f, 0.13f), -0.08f, 0.3f);
        }
        return s;
    }

    private void DefineLayout(Random r)
    {
        // Start landmasses on opposite sides, long axis across the line between them.
        float theta = Rf(r, 0f, MathF.Tau);
        for (int side = 0; side < 2; side++)
        {
            Landmass best = null;
            for (int attempt = 0; attempt < 400 && best == null; attempt++)
            {
                float shrink = MathF.Max(0.7f, 1f - attempt / 400f);
                Vector2 dir = Vector2.FromAngle(theta + (side == 1 ? MathF.PI : 0f) + Rf(r, -0.25f, 0.25f));
                bool twin = r.Next(2) == 1;
                var l = new Landmass
                {
                    Kind = twin ? Archetype.Twin : Archetype.Massif,
                    Role = Role.Start,
                    Tag = (char)('A' + side),
                    Centre = dir * Rf(r, 8800f, 11500f),
                    Radii = (twin ? new Vector2(Rf(r, 3900, 4700), Rf(r, 2400, 2900)) : new Vector2(Rf(r, 4600, 5500), Rf(r, 2700, 3200))) * shrink,
                    Peak = twin ? Rf(r, 560, 700) : Rf(r, 760, 940),
                    Spine = RidgeSpine(r, twin ? 5 : 4),
                    CliffBias = Rf(r, -0.02f, 0.08f),
                };
                // Long axis (local x -> world (cos -a, sin -a)) roughly perpendicular to dir.
                l.Angle = -MathF.Atan2(dir.X, -dir.Y) + Rf(r, -0.45f, 0.45f);
                if (Fits(l)) best = l;
            }
            if (best != null) _lands.Add(best);
        }

        // Central objective: a cliff-ringed table island beside the anchorage.
        Vector2 axis = _lands.Count > 1 ? (_lands[1].Centre - _lands[0].Centre).Normalized() : Vector2.Right;
        Vector2 perp = new(-axis.Y, axis.X);
        for (int attempt = 0; attempt < 400; attempt++)
        {
            float shrink = MathF.Max(0.7f, 1f - attempt / 400f);
            var l = new Landmass
            {
                Kind = Archetype.Table, Role = Role.Central, Tag = 'C', Table = true,
                Centre = perp * Rf(r, 4500f, 6500f) * (r.Next(2) == 0 ? 1f : -1f) + axis * Rf(r, -1800f, 1800f),
                Radii = new Vector2(Rf(r, 2200, 2800), Rf(r, 1750, 2150)) * shrink,
                Angle = Rf(r, 0f, MathF.PI), Peak = Rf(r, 320, 420), Spine = Array.Empty<Vector2>(),
                CliffBias = Rf(r, 0.25f, 0.4f),
            };
            if (!Fits(l)) continue;
            float la = Rf(r, 0f, MathF.Tau);
            Vector2 ld = new(MathF.Cos(la), MathF.Sin(la));
            l.LandingHint = LocalToWorld(l, ld * 1.05f);
            _lands.Add(l);
            int li = _lands.Count - 1;
            _coastal.Add((li, ld, CoastKind.Landing, 0f));
            Sites.Add(new Site
            {
                Name = "C plateau", Kind = SiteKind.Plateau, Pos = LocalToWorld(l, -ld * 0.2f + new Vector2(Rf(r, -0.1f, 0.1f), Rf(r, -0.1f, 0.1f))),
                Size = new(Rf(r, 650, 800), Rf(r, 450, 560)), Height = float.NaN, Angle = l.Angle, Landmass = li,
            });
            break;
        }

        // Medium hill islands where they fit.
        int hills = r.Next(0, 3);
        char tag = 'D';
        for (int h = 0; h < hills; h++)
        for (int attempt = 0; attempt < 200; attempt++)
        {
            var l = new Landmass
            {
                Kind = Archetype.Hill, Role = Role.Minor, Tag = tag,
                Centre = new Vector2(Rf(r, -12000, 12000), Rf(r, -12000, 12000)),
                Radii = new Vector2(Rf(r, 1800, 2500), Rf(r, 1150, 1600)), Angle = Rf(r, 0f, MathF.PI),
                Peak = Rf(r, 260, 440), Spine = RidgeSpine(r, 3), CliffBias = Rf(r, 0.05f, 0.25f),
            };
            if (!Fits(l)) continue;
            _lands.Add(l);
            tag++;
            break;
        }

        // Islets: bare cliffed rock.
        int islets = r.Next(4, 8);
        for (int k = 0; k < islets; k++)
        for (int attempt = 0; attempt < 200; attempt++)
        {
            float rad = Rf(r, 260, 620);
            var l = new Landmass
            {
                Kind = Archetype.Islet, Role = Role.Islet, Tag = '\0',
                Centre = new Vector2(Rf(r, -13500, 13500), Rf(r, -13500, 13500)),
                Radii = new Vector2(rad, rad * 0.7f), Angle = Rf(r, 0f, MathF.PI), Peak = 40 + rad * 0.2f,
                Spine = new Vector2[] { new(-0.3f, 0f), new(0.3f, 0.05f) }, CliffBias = 0.4f,
            };
            if (!Fits(l, 1400f)) continue;
            _lands.Add(l);
            break;
        }

        // Harbours: on the gentle (lee, -y) flank when open water lies ahead, else the other flank.
        // Twin islands get their ria on the opposite flank, at the saddle.
        for (int i = 0; i < _lands.Count; i++)
        {
            Landmass l = _lands[i];
            if (l.Role != Role.Start) continue;
            float u = Rf(r, -0.35f, 0.35f);
            if (l.Kind == Archetype.Twin && MathF.Abs(u - SaddleX(l)) < 0.35f) u = SaddleX(l) + (u < SaddleX(l) ? -0.35f : 0.35f);
            float sideY = -1f;
            if (!OpenWaterAhead(l, new Vector2(u, -1f))) sideY = OpenWaterAhead(l, new Vector2(u, 1f)) ? 1f : -1f;
            _coastal.Add((i, new Vector2(u, sideY), CoastKind.Harbour, Rf(r, 14f, 22f)));
            if (l.Kind == Archetype.Twin)
                _coastal.Add((i, new Vector2(SaddleX(l), -sideY), CoastKind.Ria, 0f));
        }
    }

    /// <summary>True when no other land lies within 3.5 km beyond the coast in local direction dir.</summary>
    private bool OpenWaterAhead(Landmass l, Vector2 localDir)
    {
        Vector2 outDir = (LocalToWorld(l, localDir) - l.Centre).Normalized();
        Vector2 p = CoastPoint(l, outDir);
        for (float t = 400f; t <= 3500f; t += 250f)
            if (Inland(p + outDir * t, out _, out _) > -150f) return false;
        return true;
    }

    /// <summary>Local x of the lowest point of the ridge profile (Interior's alongVar) between 30 and 70 %.</summary>
    private static float SaddleX(Landmass l)
    {
        int n = l.Spine.Length;
        float best = float.MaxValue, bx = 0f;
        for (float along = 0.3f; along <= 0.7f; along += 0.01f)
        {
            float v = MathF.Sin(along * MathF.PI * (n > 4 ? 3f : 2f) + 0.6f);
            if (v >= best) continue;
            best = v;
            float f = along * (n - 1);
            int s = Math.Min((int)f, n - 2);
            bx = Mathf.Lerp(l.Spine[s].X, l.Spine[s + 1].X, f - s);
        }
        return bx;
    }

    // --- site planning -----------------------------------------------------------------------

    private const int PlanRes = 512;

    private float[] _ph, _pSlope, _pCoast;
    private readonly List<(Vector2 p, float r)> _lowCoast = new();
    private int[] _pOwn;

    private void PlanSites(Random r)
    {
        int n = PlanRes;
        float cell = WorldSize / n;
        _ph = new float[n * n];
        _pOwn = new int[n * n];
        Parallel.For(0, n, z =>
        {
            for (int x = 0; x < n; x++)
            {
                var w = new Vector2(-WorldSize / 2 + (x + 0.5f) * cell, -WorldSize / 2 + (z + 0.5f) * cell);
                Inland(w, out int bi, out _);
                _ph[z * n + x] = ShapeHeight(w, out _);
                _pOwn[z * n + x] = bi;
            }
        });
        CarveCuts(_ph, n, cell);
        for (int i = 0; i < n * n; i++) if (_ph[i] <= 0.5f) _pOwn[i] = -1;

        // Slope averaged over +-2 cells (~130 m) and chamfer distance to the coast.
        var slope = new float[n * n];
        Parallel.For(1, n - 1, z =>
        {
            for (int x = 1; x < n - 1; x++)
            {
                int i = z * n + x;
                float gx = (_ph[i + 1] - _ph[i - 1]) / (2 * cell), gz = (_ph[i + n] - _ph[i - n]) / (2 * cell);
                slope[i] = MathF.Sqrt(gx * gx + gz * gz);
            }
        });
        _pSlope = new float[n * n];
        Parallel.For(2, n - 2, z =>
        {
            for (int x = 2; x < n - 2; x++)
            {
                float s = 0f;
                for (int a = -2; a <= 2; a++)
                for (int b = -2; b <= 2; b++)
                    s = MathF.Max(s, slope[(z + a) * n + x + b] * (a * a + b * b <= 4 ? 1f : 0.7f));
                _pSlope[z * n + x] = s;
            }
        });
        _pCoast = new float[n * n];
        for (int i = 0; i < n * n; i++) _pCoast[i] = _pOwn[i] < 0 ? 0f : 1e9f;
        float d1 = cell, d2 = cell * 1.4142f;
        for (int z = 1; z < n - 1; z++)
        for (int x = 1; x < n - 1; x++)
        {
            int i = z * n + x;
            float v = _pCoast[i];
            v = MathF.Min(v, _pCoast[i - 1] + d1);
            v = MathF.Min(v, _pCoast[i - n] + d1);
            v = MathF.Min(v, _pCoast[i - n - 1] + d2);
            v = MathF.Min(v, _pCoast[i - n + 1] + d2);
            _pCoast[i] = v;
        }
        for (int z = n - 2; z >= 1; z--)
        for (int x = n - 2; x >= 1; x--)
        {
            int i = z * n + x;
            float v = _pCoast[i];
            v = MathF.Min(v, _pCoast[i + 1] + d1);
            v = MathF.Min(v, _pCoast[i + n] + d1);
            v = MathF.Min(v, _pCoast[i + n + 1] + d2);
            v = MathF.Min(v, _pCoast[i + n - 1] + d2);
            _pCoast[i] = v;
        }

        Vector2 Ctr(int li) => _lands[li].Centre;
        for (int li = 0; li < _lands.Count; li++)
        {
            Landmass l = _lands[li];
            string t = l.Tag.ToString();
            switch (l.Role)
            {
                case Role.Start:
                {
                    int enemy = li == 0 ? 1 : 0;
                    Vector2 toEnemy = enemy < _lands.Count ? (Ctr(enemy) - l.Centre).Normalized() : Vector2.Right;
                    Site bas = Sites.Find(s => s.Name == $"{t} base");
                    // Logistics depot: low, flat, behind the base.
                    PlaceInland(r, li, $"{t} depot", SiteKind.Depot, new Vector2(240, 170), 1100f, (h, sl, coast, w) =>
                    {
                        if (h < 8f || h > 130f || coast < 500f || sl > 0.1f || bas == null) return float.NaN;
                        float d = w.DistanceTo(bas.Pos);
                        if (d < 1200f || d > 4000f) return float.NaN;
                        return -sl * 10f - MathF.Abs(d - 2200f) / 2000f;
                    });
                    // Coastal missile batteries: flat ground with sea view, toward the enemy.
                    // The first covers the approach from the enemy; the second a different arc (70+ degrees round).
                    Vector2 o1 = Vector2.Zero, n1 = Vector2.Zero;
                    for (int m = 1; m <= 2; m++)
                    {
                        PlaceInland(r, li, $"{t} missile {m}", SiteKind.Missile, new Vector2(150, 120), m == 1 ? 1400f : 2600f, (h, sl, coast, w) =>
                        {
                            if (h < 25f || h > 420f || coast < 350f || coast > 2500f || sl > 0.16f) return float.NaN;
                            Vector2 o = (w - l.Centre).Normalized();
                            if (m == 2 && (o.Dot(o1) > 0.34f || CoastNormal(w).Dot(n1) > 0.3f)) return float.NaN;
                            if (!SeaView(w, o, coast)) return float.NaN;
                            float hubD = bas != null ? w.DistanceTo(bas.Pos) : 0f;
                            return o.Dot(toEnemy) * (m == 1 ? 1.2f : 0.4f) + o.Dot(-l.Centre.Normalized()) * 0.3f - sl * 5f - hubD / 6000f;
                        });
                        Site ms = Sites.Find(s => s.Name == $"{t} missile {m}");
                        if (ms != null)
                        {
                            o1 = (ms.Pos - l.Centre).Normalized();
                            n1 = CoastNormal(ms.Pos);
                        }
                    }
                    PlaceRadar(li, $"{t} radar");
                    PlaceCoastal(r, li, $"{t} shipyard", SiteKind.Shipyard, 3000f);
                    PlaceCoastal(r, li, $"{t} pier", SiteKind.Pier, 2500f);
                    break;
                }
                case Role.Central:
                    PlaceRadar(li, $"{t} radar", 900f);
                    break;
                case Role.Minor:
                    PlaceInland(r, li, $"{t} missile", SiteKind.Missile, new Vector2(150, 120), 1000f, (h, sl, coast, w) =>
                    {
                        if (h < 20f || h > 380f || coast < 250f || coast > 1800f || sl > 0.18f) return float.NaN;
                        if (!SeaView(w, (w - l.Centre).Normalized(), coast)) return float.NaN;
                        return -sl * 5f + coast / 2000f;
                    });
                    PlaceCoastal(r, li, $"{t} pier", SiteKind.Pier, 1500f);
                    break;
            }
        }
        _ph = _pSlope = _pCoast = null;
        _pOwn = null;
    }

    /// <summary>Direction to the nearest coast (down the coast-distance field, over ~400 m).</summary>
    private Vector2 CoastNormal(Vector2 w)
    {
        float d = 400f;
        float gx = _pCoast[PlanIndex(w + new Vector2(d, 0))] - _pCoast[PlanIndex(w - new Vector2(d, 0))];
        float gz = _pCoast[PlanIndex(w + new Vector2(0, d))] - _pCoast[PlanIndex(w - new Vector2(0, d))];
        return -new Vector2(gx, gz).Normalized();
    }

    /// <summary>Open sea for 3 km beyond the coast in direction o (a battery must not face an enclosed bay).</summary>
    private bool SeaView(Vector2 w, Vector2 o, float coast)
    {
        for (float t = coast + 400f; t <= coast + 3400f; t += 500f)
            if (Inland(w + o * t, out _, out _) > -100f) return false;
        return true;
    }

    private float MinSiteDist(Vector2 w)
    {
        float d = float.MaxValue;
        foreach (Site s in Sites) d = MathF.Min(d, s.Pos.DistanceTo(w));
        return d;
    }

    private Vector2 PlanWorld(int i)
    {
        float cell = WorldSize / PlanRes;
        return new Vector2(-WorldSize / 2 + (i % PlanRes + 0.5f) * cell, -WorldSize / 2 + (i / PlanRes + 0.5f) * cell);
    }

    private int PlanIndex(Vector2 w)
    {
        float cell = WorldSize / PlanRes;
        int x = Math.Clamp((int)((w.X + WorldSize / 2) / cell), 0, PlanRes - 1);
        int z = Math.Clamp((int)((w.Y + WorldSize / 2) / cell), 0, PlanRes - 1);
        return z * PlanRes + x;
    }

    /// <summary>Best-scoring land cell of landmass li (score NaN = rejected), at least minDist from other sites.</summary>
    private void PlaceInland(Random r, int li, string name, SiteKind kind, Vector2 size, float minDist, Func<float, float, float, Vector2, float> score)
    {
        float best = float.NegativeInfinity;
        int bi = -1;
        for (int i = 0; i < PlanRes * PlanRes; i++)
        {
            if (_pOwn[i] != li) continue;
            Vector2 w = PlanWorld(i);
            float s = score(_ph[i], _pSlope[i], _pCoast[i], w);
            if (float.IsNaN(s)) continue;
            if (MinSiteDist(w) < minDist) continue;
            s += (float)r.NextDouble() * 0.15f;
            if (s > best)
            {
                best = s;
                bi = i;
            }
        }
        if (bi < 0) return;
        Landmass l = _lands[li];
        Sites.Add(new Site { Name = name, Kind = kind, Pos = PlanWorld(bi), Size = size, Height = float.NaN, Angle = l.Angle + Rf(r, -0.3f, 0.3f), Landmass = li });
    }

    /// <summary>Radar on a shoulder just below the top (keeps the true summit's silhouette).</summary>
    private void PlaceRadar(int li, string name, float minDist = 800f)
    {
        float top = 0f;
        for (int i = 0; i < _ph.Length; i++) if (_pOwn[i] == li) top = MathF.Max(top, _ph[i]);
        Site hub = Sites.Find(s => s.Landmass == li && s.Kind is SiteKind.Base or SiteKind.Plateau);
        float best = float.NegativeInfinity;
        int bi = -1;
        for (int i = 0; i < _ph.Length; i++)
        {
            if (_pOwn[i] != li || _ph[i] < top * 0.65f) continue;
            Vector2 w = PlanWorld(i);
            if (MinSiteDist(w) < minDist) continue;
            // Prefer the shoulder on the hub's side, so the radar road climbs from the base, not round the island.
            float s = _ph[i] / top - _pSlope[i] * 3f - (hub != null ? w.DistanceTo(hub.Pos) / 7000f : 0f);
            if (s > best)
            {
                best = s;
                bi = i;
            }
        }
        if (bi < 0) return;
        Sites.Add(new Site { Name = name, Kind = SiteKind.Radar, Pos = PlanWorld(bi), Size = new(85, 70), Height = float.NaN, Angle = _lands[li].Angle, Landmass = li });
    }

    /// <summary>
    /// Shipyard or pier on a low, non-cliff stretch of coast with open water ahead, away from other
    /// coastal sites; cuts its own basin and levels a yard behind it.
    /// </summary>
    private void PlaceCoastal(Random r, int li, string name, SiteKind kind, float minDist, bool relaxed = false)
    {
        Landmass l = _lands[li];
        bool yard = kind == SiteKind.Shipyard;
        float padIn = yard ? 820f : 330f;
        float best = float.NegativeInfinity;
        Vector2 bp = default, bout = default;
        var rej = new int[6];
        for (int k = 0; k < 96; k++)
        {
            Vector2 outDir = Vector2.FromAngle(k * MathF.Tau / 96f);
            Vector2 p = CoastPoint(l, outDir);
            Vector2 inward = -outDir;
            ShapeHeight(p + inward * 100f, out float cliff);
            
            int pi = PlanIndex(p + inward * padIn);
            if (_pOwn[pi] != li || _ph[pi] > (yard ? 90f : relaxed ? 160f : 70f) || _pSlope[pi] > (relaxed ? 0.5f : 0.3f)) { rej[1]++; continue; }
            bool clear = true;
            for (float t = 300f; t <= 2400f && clear; t += 300f)
                clear = Inland(p + outDir * t, out _, out _) < -150f;
            if (!clear) { rej[2]++; continue; }
            float near = float.MaxValue;
            foreach (Site s in Sites)
                if (s.Landmass == li && (s.Kind is SiteKind.Harbour or SiteKind.Pier or SiteKind.Shipyard or SiteKind.Base))
                    near = MathF.Min(near, s.Pos.DistanceTo(p));
            if (near < minDist || MinSiteDist(p + inward * padIn) < 700f) { rej[3]++; continue; }
            Site hub = Sites.Find(s => s.Landmass == li && (s.Kind is SiteKind.Base or SiteKind.Missile or SiteKind.Plateau));
            float hubD = hub != null ? hub.Pos.DistanceTo(p) : 0f;
            float s0 = (1f - cliff) * 1.5f - _pSlope[pi] * 4f - _ph[pi] / 40f - hubD / 5000f + (float)r.NextDouble() * 0.4f;
            if (s0 > best)
            {
                best = s0;
                bp = p;
                bout = outDir;
            }
        }
        if (float.IsNegativeInfinity(best) && !relaxed && kind == SiteKind.Pier)
        {
            PlaceCoastal(r, li, name, kind, minDist, true);
            return;
        }
        if (float.IsNegativeInfinity(best))
        {
            GD.Print($"terrain: no spot for {name} (cliff {rej[0]}, pad {rej[1]}, open water {rej[2]}, spacing {rej[3]})");
            return;
        }
        Vector2 inw = -bout;
        float ang = Mathf.Atan2(inw.X, inw.Y);
        _lowCoast.Add((bp, yard ? 900f : 500f)); // the shore steps down to a low quay instead of a cliff
        if (yard) _cuts.Add((bp + inw * 160f, new(250, 430), ang, 16f));
        else _cuts.Add((bp + inw * 40f, new(90, 190), ang, 10f));
        Sites.Add(new Site
        {
            Name = name, Kind = kind, Pos = bp + inw * padIn, Size = yard ? new(360, 230) : new(130, 90),
            Height = yard ? 8f : 6f, Angle = ang + Mathf.Pi / 2f, Landmass = li,
        });
    }
}
