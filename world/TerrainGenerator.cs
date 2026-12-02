using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

namespace NavalWargame.World;

/// <summary>
/// Builds the landmass heightmap for the test theatre (32 x 32 km, see docs/terrain-spec.md):
/// three large landmasses (a mountain massif, twin-peak island with a ria, a cliff-ringed table
/// island) plus rocky islets. Shapes come from warped ellipses, ridged mountain spines and a coastal
/// profile that switches between cliffs, rocky steps and pocket beaches. Hydraulic erosion carves
/// gullies and fans; base benches and objective terraces are flattened for building.
/// </summary>
public sealed class TerrainGenerator
{
    public const float WorldSize = 32768f;
    public const int Res = 4096;          // final heightmap (8 m texels)
    public const int GenRes = 2048;        // shape + erosion resolution (16 m texels)

    public float[] Heights;      // Res*Res metres
    public float[] Flow;         // Res*Res, 0..1 water flow (gullies)
    public float[] Deposit;      // Res*Res, 0..1 sediment (fans, scree)
    public float[] Cliff;        // Res*Res, 0..1 coastal cliff factor
    public float[] Flat;         // Res*Res, 0..1 buildable flat mask
    public readonly List<Site> Sites = new();

    public enum SiteKind { Harbour, Base, Terrace, Summit, Plateau }

    public sealed class Site
    {
        public string Name;
        public SiteKind Kind;
        public Vector2 Pos;        // world XZ
        public Vector2 Size;       // flat area half extents (m), 0 = no flattening
        public float Height;       // target ground height (m), NaN = keep
        public float Angle;        // radians
        public int Landmass;
        public float Margin = float.NaN; // blend width (m), set on the first flattening pass
    }

    private sealed class Landmass
    {
        public Vector2 Centre;     // world m
        public Vector2 Radii;      // m
        public float Angle;        // radians
        public float Peak;         // m
        public Vector2[] Spine;    // ridge polyline in local units (-1..1)
        public float CliffBias;    // shifts the cliff/beach mix
        public bool Table;         // plateau island
    }

    private readonly List<Landmass> _lands = new();
    private Vector2 _landingHint;
    private readonly List<(Vector2 c, Vector2 r, float a, float depth)> _cuts = new(); // harbours, ria
    private readonly Noise2D _n0, _n1, _n2, _n3, _n4;
    private readonly int _seed;

    public TerrainGenerator(int seed = 11)
    {
        _seed = seed;
        _n0 = new Noise2D(seed);
        _n1 = new Noise2D(seed + 1);
        _n2 = new Noise2D(seed + 2);
        _n3 = new Noise2D(seed + 3);
        _n4 = new Noise2D(seed + 4);
        DefineLayout();
        PlaceCoastalFeatures(); // sites must exist even when the heightmap comes from the cache
    }

    private static float Rad(float d) => Mathf.DegToRad(d);

    private void DefineLayout()
    {
        // A "Massif": one main ridge, cliffed windward (north) coast, harbour in the lee (south).
        _lands.Add(new Landmass
        {
            Centre = new(-8800, -8200), Radii = new(5200, 3100), Angle = Rad(28), Peak = 900,
            Spine = new Vector2[] { new(-0.75f, 0.25f), new(-0.2f, 0.12f), new(0.25f, 0.18f), new(0.7f, -0.05f) },
            CliffBias = 0.05f,
        });
        // B "Twin": two summits joined by a saddle; a deep ria cuts in between from the south.
        _lands.Add(new Landmass
        {
            Centre = new(9300, 8600), Radii = new(4300, 2700), Angle = Rad(-22), Peak = 650,
            Spine = new Vector2[] { new(-0.7f, 0.05f), new(-0.35f, 0.1f), new(0.05f, 0.25f), new(0.4f, 0.1f), new(0.72f, 0.0f) },
            CliffBias = 0f,
        });
        // C "Table": tilted plateau ringed by cliffs, central objective.
        _lands.Add(new Landmass
        {
            Centre = new(3900, -3900), Radii = new(2600, 2050), Angle = Rad(12), Peak = 380,
            Spine = Array.Empty<Vector2>(), CliffBias = 0.35f, Table = true,
        });
        // Islets: bare rock, cliffed.
        Vector3[] islets =
        {
            new(-2600, 3100, 420), new(-5600, 6800, 600), new(6400, 1200, 330),
            new(-1500, -6300, 260), new(12600, -9300, 520), new(-12300, 5200, 380),
        };
        for (int i = 0; i < islets.Length; i++)
        {
            _lands.Add(new Landmass
            {
                Centre = new(islets[i].X, islets[i].Y), Radii = new(islets[i].Z, islets[i].Z * 0.7f),
                Angle = Rad(37 * i), Peak = 40 + islets[i].Z * 0.2f, Spine = new Vector2[] { new(-0.3f, 0f), new(0.3f, 0.05f) },
                CliffBias = 0.4f,
            });
        }

        // Harbours (lee side) with a base bench behind each; ria on B; C's single landing.
        // Their coast points are found after the shape pass (see PlaceCoastalFeatures).
        _coastal.Add((0, new Vector2(0.05f, -1.0f), CoastKind.Harbour, 20f));
        _coastal.Add((1, new Vector2(-0.45f, 1.0f), CoastKind.Harbour, 16f));
        _coastal.Add((1, new Vector2(0.12f, -1.0f), CoastKind.Ria, 0f));
        _coastal.Add((2, new Vector2(-1.0f, -0.35f), CoastKind.Landing, 0f));
        Landmass c = _lands[2];
        _landingHint = LocalToWorld(c, new Vector2(-1.0f, -0.35f).Normalized() * 1.05f);
        Sites.Add(new Site { Name = "C plateau", Kind = SiteKind.Plateau, Pos = LocalToWorld(c, new(0.15f, 0.1f)), Size = new(750, 520), Height = float.NaN, Angle = c.Angle, Landmass = 2 });
        // Objective terraces at saddles / valley floors, and summit sites (radar).
        AddSite(0, SiteKind.Terrace, new(-0.55f, -0.3f), new(170, 150), "A west terrace");
        AddSite(0, SiteKind.Terrace, new(0.5f, -0.4f), new(170, 150), "A east terrace");
        AddSite(0, SiteKind.Summit, new(0.0f, 0.12f), new(90, 70), "A ridge radar");
        AddSite(1, SiteKind.Terrace, new(-0.1f, 0.15f), new(160, 140), "B saddle");
        AddSite(1, SiteKind.Terrace, new(0.55f, -0.35f), new(170, 140), "B east terrace");
        AddSite(1, SiteKind.Summit, new(-0.42f, 0.1f), new(80, 70), "B west summit");
    }

    private enum CoastKind { Harbour, Ria, Landing }
    private readonly List<(int land, Vector2 dir, CoastKind kind, float benchH)> _coastal = new();

    /// <summary>Finds real coast points (after warping) and cuts harbour basins / the ria into them.</summary>
    private void PlaceCoastalFeatures()
    {
        foreach (var (land, dir, kind, benchH) in _coastal)
        {
            Landmass l = _lands[land];
            Vector2 outDir = (LocalToWorld(l, dir) - l.Centre).Normalized();
            Vector2 p = l.Centre;
            for (int k = 0; k < 2000; k++)
            {
                p += outDir * 16f;
                if (Inland(p, out _, out _) < 0f) break;
            }
            Vector2 inward = -outDir;
            float ang = Mathf.Atan2(inward.X, inward.Y);
            string tag = ((char)('A' + land)).ToString();
            if (kind == CoastKind.Harbour)
            {
                Vector2 c = p + inward * 300f;
                _cuts.Add((c, new(480, 700), ang, 26f));
                Sites.Add(new Site { Name = $"{tag} harbour", Kind = SiteKind.Harbour, Pos = p + inward * 1080f, Landmass = land, Height = float.NaN });
                Sites.Add(new Site
                {
                    Name = $"{tag} base", Kind = SiteKind.Base, Pos = p + inward * 1750f, Size = new(620, 400),
                    Height = benchH, Angle = ang + Mathf.Pi / 2f, Landmass = land,
                });
            }
            else if (kind == CoastKind.Ria)
            {
                _cuts.Add((p + inward * 1500f, new(260, 2000), ang, 26f));
            }
            else
            {
                Sites.Add(new Site { Name = $"{tag} landing", Kind = SiteKind.Harbour, Pos = p + inward * 60f, Landmass = land, Height = float.NaN });
            }
        }
    }

    private void CarveCuts(float[] h, int n, float cell)
    {
        Parallel.For(0, n, z =>
        {
            for (int x = 0; x < n; x++)
            {
                var w = new Vector2(-WorldSize / 2 + (x + 0.5f) * cell, -WorldSize / 2 + (z + 0.5f) * cell);
                int i = z * n + x;
                foreach (var cut in _cuts)
                {
                    Vector2 q = (w - cut.c).Rotated(cut.a);
                    if (cut.r.Y > 3f * cut.r.X) q.X += MathF.Sin(q.Y / 700f) * 260f + _n1.Fbm(q.Y / 900f, 3.3f, 3) * 300f; // meandering ria
                    float e = new Vector2(q.X / cut.r.X, q.Y / cut.r.Y).Length() + _n2.Fbm(w.X / 300f, w.Y / 300f, 2) * 0.12f;
                    if (e >= 1.3f) continue;
                    float k = Mathf.SmoothStep(1.3f, 0.85f, e);
                    float target = -cut.depth * Mathf.SmoothStep(1.0f, 0.45f, e) - 0.8f;
                    h[i] = Mathf.Lerp(h[i], MathF.Min(h[i], target), k);
                }
            }
        });
    }

    private void AddSite(int land, SiteKind kind, Vector2 local, Vector2 size, string name)
    {
        Landmass l = _lands[land];
        Sites.Add(new Site { Name = name, Kind = kind, Pos = LocalToWorld(l, local), Size = size, Height = float.NaN, Angle = l.Angle, Landmass = land });
    }

    private static Vector2 LocalToWorld(Landmass l, Vector2 local)
    {
        Vector2 p = new(local.X * l.Radii.X, local.Y * l.Radii.Y);
        return l.Centre + p.Rotated(-l.Angle);
    }

    private static Vector2 WorldToLocal(Landmass l, Vector2 w)
    {
        Vector2 p = (w - l.Centre).Rotated(l.Angle);
        return new Vector2(p.X / l.Radii.X, p.Y / l.Radii.Y);
    }

    private static float SegDist(Vector2 p, Vector2 a, Vector2 b, out float t)
    {
        Vector2 ab = b - a;
        t = Mathf.Clamp((p - a).Dot(ab) / ab.LengthSquared(), 0f, 1f);
        return (p - (a + ab * t)).Length();
    }

    // ---------------------------------------------------------------------------------------

    public void Generate(Action<string> log)
    {
        ulong t0 = Time.GetTicksMsec();
        int g = GenRes;
        float cell = WorldSize / g;
        var h = new float[g * g];
        var cliff = new float[g * g];
        Parallel.For(0, g, z =>
        {
            for (int x = 0; x < g; x++)
            {
                var w = new Vector2(-WorldSize / 2 + (x + 0.5f) * cell, -WorldSize / 2 + (z + 0.5f) * cell);
                h[z * g + x] = ShapeHeight(w, out float c);
                cliff[z * g + x] = c;
            }
        });
        log($"shape {Time.GetTicksMsec() - t0} ms");
        CarveCuts(h, g, cell);

        ApplySites(h, g, cell, 1f);

        var flow = new float[g * g];
        var dep = new float[g * g];
        ulong t1 = Time.GetTicksMsec();
        Erosion.Run(h, g, cell, new Erosion.Settings { Seed = _seed }, flow, dep);
        log($"erosion {Time.GetTicksMsec() - t1} ms");
        ApplySites(h, g, cell, 0.85f); // re-level the cores so building pads stay flat

        // Normalise flow/deposit to 0..1 (log scale for flow so small gullies show).
        float maxDep = 0f;
        for (int i = 0; i < dep.Length; i++) maxDep = MathF.Max(maxDep, dep[i]);
        Parallel.For(0, g * g, i =>
        {
            flow[i] = Mathf.Clamp(MathF.Log(1f + flow[i]) / 7f, 0f, 1f);
            dep[i] = Mathf.Clamp(MathF.Sqrt(dep[i] / MathF.Max(maxDep * 0.05f, 1e-3f)), 0f, 1f);
        });

        // Upsample to the final resolution (bicubic) and add fine rock detail.
        ulong t2 = Time.GetTicksMsec();
        Heights = Upsample(h, g, Res);
        Flow = Upsample(flow, g, Res);
        Deposit = Upsample(dep, g, Res);
        Cliff = Upsample(cliff, g, Res);
        float fc = WorldSize / Res;
        float[] hh = Heights;
        Parallel.For(0, Res, z =>
        {
            for (int x = 0; x < Res; x++)
            {
                int i = z * Res + x;
                float wx = -WorldSize / 2 + (x + 0.5f) * fc, wz = -WorldSize / 2 + (z + 0.5f) * fc;
                float hv = hh[i];
                if (hv < -3f) continue;
                float rough = Mathf.Clamp(hv / 40f, 0f, 1f);
                hh[i] += _n3.Fbm(wx / 90f, wz / 90f, 3) * 2.2f * rough;
            }
        });
        Terrace(Heights, Res, fc);
        Flat = new float[Res * Res];
        ApplySites(Heights, Res, fc, 0.9f, Flat);
        log($"upsample+detail {Time.GetTicksMsec() - t2} ms, total {Time.GetTicksMsec() - t0} ms");
    }

    /// <summary>Approximate metres inland from the warped coastline (negative offshore).</summary>
    private float Inland(Vector2 w, out int bestI, out Vector2 wp)
    {
        Vector2 warp = new(_n0.Fbm(w.X / 5200f, w.Y / 5200f, 4), _n1.Fbm(w.X / 5200f + 40f, w.Y / 5200f, 4));
        wp = w + warp * 900f;
        float best = -1e9f;
        bestI = -1;
        float bestInland = 0f;
        for (int i = 0; i < _lands.Count; i++)
        {
            Landmass l = _lands[i];
            Vector2 lp = WorldToLocal(l, wp);
            float d = lp.Length();
            if (d > 2.6f) continue;
            float rmin = MathF.Min(l.Radii.X, l.Radii.Y);
            // Coastline wobble: medium scale headlands and coves.
            float wob = _n2.Fbm(wp.X / 1400f, wp.Y / 1400f, 4) * 0.3f + _n3.Fbm(wp.X / 700f, wp.Y / 700f, 3) * 0.14f + _n1.Fbm(wp.X / 380f, wp.Y / 380f, 3) * 0.08f;
            float m = (1f - d + wob) * rmin; // ~ metres inland (negative offshore)
            if (m > best)
            {
                best = m;
                bestI = i;
                bestInland = m;
            }
        }

        return bestInland;
    }

    /// <summary>
    /// Rock strata: on steep ground heights are pulled toward stepped bands (7-16 m, tilted and
    /// wavy), so cliffs read as layered ledges and faces instead of smooth melted slopes.
    /// </summary>
    private void Terrace(float[] h, int n, float cell)
    {
        var src = (float[])h.Clone();
        Parallel.For(1, n - 1, z =>
        {
            for (int x = 1; x < n - 1; x++)
            {
                int i = z * n + x;
                float v = src[i];
                if (v < 3f) continue;
                float gx = (src[i + 1] - src[i - 1]) / (2 * cell), gz = (src[i + n] - src[i - n]) / (2 * cell);
                float grad = MathF.Sqrt(gx * gx + gz * gz);
                float k = Mathf.SmoothStep(0.45f, 1.1f, grad);
                if (k <= 0f) continue;
                float wx = -WorldSize / 2 + (x + 0.5f) * cell, wz = -WorldSize / 2 + (z + 0.5f) * cell;
                float band = 7f + 9f * (_n4.Fbm(wx / 3000f, wz / 3000f, 2) * 0.5f + 0.5f);
                float hv = v + _n0.Fbm(wx / 400f, wz / 400f, 3) * band * 0.8f + wx * 0.004f; // tilted, wavy bedding
                float f = hv / band;
                float fl = MathF.Floor(f);
                float t = f - fl;
                float stepped = (fl + Mathf.SmoothStep(0.55f, 1f, t)) * band - (hv - v);
                h[i] = Mathf.Lerp(v, stepped, k * 0.75f);
            }
        });
    }

    /// <summary>Shape height before erosion; c = coastal cliff factor.</summary>
    private float ShapeHeight(Vector2 w, out float c)
    {
        // Low-frequency domain warp keeps coastlines from looking like ellipses.
        float bestInland = Inland(w, out int bestI, out Vector2 wp);

        // Cliff / rocky / beach mix along the coast (55 / 25 / 12 % roughly).
        float cn = _n4.Fbm(w.X / 1700f, w.Y / 1700f, 3) * 0.5f + 0.5f;
        Landmass lm = bestI >= 0 ? _lands[bestI] : null;
        c = Mathf.Clamp(Mathf.SmoothStep(0.30f, 0.52f, cn + (lm?.CliffBias ?? 0f)), 0f, 1f);
        float landing = 1f - Mathf.SmoothStep(500f, 1100f, w.DistanceTo(_landingHint));
        c *= 1f - landing;
        float rocky = Mathf.SmoothStep(0.15f, 0.30f, cn) * (1f - c);

        if (bestI < 0) return -200f;
        float inland = bestInland;
        float hgt;
        if (inland > 0f)
        {
            // Coastal step: cliffs rise 20-150 m within ~40 m; rocky shore 5-20 m in steps; beaches ~4 deg.
            float cliffH = Mathf.Lerp(22f, 150f, Mathf.Clamp(_n0.Fbm(w.X / 2100f, w.Y / 2100f, 2) * 0.8f + 0.5f, 0f, 1f));
            if (lm != null) cliffH = MathF.Min(cliffH, lm.Peak * 0.45f);
            float cliffStep = cliffH * Mathf.SmoothStep(0f, 1f, inland / 45f);
            float rockyStep = Mathf.Lerp(5f, 18f, cn) * Mathf.SmoothStep(0f, 1f, inland / 70f) + inland * 0.03f;
            float beach = MathF.Min(inland * 0.07f, 3.2f) + MathF.Max(0f, inland - 60f) * 0.05f;
            float coast = Mathf.Lerp(Mathf.Lerp(beach, rockyStep, rocky), cliffStep, c);
            hgt = coast + Interior(lm, w, wp, inland);
            // Mountains rise above the coastal step only well inland.
        }
        else
        {
            float off = -inland;
            float shelf = Mathf.Lerp(off * 0.055f, 6f + off * 0.45f, Mathf.Max(c, rocky * 0.6f));
            hgt = -MathF.Min(shelf, 40f + off * 0.03f) - 0.6f;
            hgt = MathF.Max(hgt, -220f);
            if (off > 1500f) hgt = MathF.Min(hgt, -60f - (off - 1500f) * 0.02f);
        }

        return hgt;
    }

    private float Interior(Landmass l, Vector2 w, Vector2 wp, float inland)
    {
        if (l == null) return 0f;
        float rise = Mathf.SmoothStep(30f, MathF.Min(l.Radii.X, l.Radii.Y) * 0.55f, inland);
        foreach (Site s in Sites)
            if (s.Kind == SiteKind.Base)
                rise *= Mathf.SmoothStep(700f, 2600f, w.DistanceTo(s.Pos));
        Vector2 lp = WorldToLocal(l, wp);
        float ridged = _n1.Ridged(w.X / 2300f, w.Y / 2300f, 6);
        if (l.Table)
        {
            // Tilted plateau: rises fast behind the cliffs, then a gently tilted top.
            float landing = 1f - Mathf.SmoothStep(400f, 1100f, w.DistanceTo(_landingHint));
            float top = Mathf.SmoothStep(0f, 1f, inland / (260f + 1500f * landing));
            float tilt = 0.75f + 0.25f * Mathf.Clamp(-lp.X, -1f, 1f);
            return l.Peak * 0.55f * top * tilt + ridged * 30f * top;
        }
        // Distance to the ridge spine (in metres, local space scaled by radii).
        float spineD = 1e9f;
        float along = 0.5f;
        for (int s = 0; s + 1 < l.Spine.Length; s++)
        {
            Vector2 a = new(l.Spine[s].X * l.Radii.X, l.Spine[s].Y * l.Radii.Y);
            Vector2 b = new(l.Spine[s + 1].X * l.Radii.X, l.Spine[s + 1].Y * l.Radii.Y);
            Vector2 p = new(lp.X * l.Radii.X, lp.Y * l.Radii.Y);
            float d = SegDist(p, a, b, out float t);
            if (d < spineD)
            {
                spineD = d;
                along = (s + t) / (l.Spine.Length - 1);
            }
        }
        float halfW = MathF.Min(l.Radii.X, l.Radii.Y) * 0.95f;
        // Asymmetric flanks: steeper on the windward (+y local) side.
        float side = lp.Y > 0 ? 0.8f : 1.15f;
        float prof = MathF.Max(0f, 1f - spineD / (halfW * side));
        prof = prof * prof * (3f - 2f * prof);
        // Summit variation along the ridge (twin peaks, saddles).
        float alongVar = 0.7f + 0.3f * MathF.Sin(along * MathF.PI * (l.Spine.Length > 4 ? 3f : 2f) + 0.6f);
        alongVar *= Mathf.SmoothStep(0f, 0.18f, along) * Mathf.SmoothStep(1f, 0.82f, along) * 0.6f + 0.4f;
        float mountain = l.Peak * prof * alongVar;
        // Ridged noise: spurs and gullies, stronger high up.
        float spurs = _n2.Ridged(w.X / 950f, w.Y / 950f, 5);
        float detail = (ridged - 0.45f) * l.Peak * 0.42f * (0.35f + prof) + (spurs - 0.45f) * l.Peak * 0.22f * prof;
        float hills = _n0.Fbm(w.X / 900f, w.Y / 900f, 4) * 25f;
        return MathF.Max(0f, (mountain + detail + hills) * rise);
    }

    /// <summary>Levels building sites toward their target height; strength 1 = flat core.</summary>
    private void ApplySites(float[] h, int n, float cell, float strength, float[] flatMask = null)
    {
        foreach (Site s in Sites)
        {
            if (s.Size == Vector2.Zero) continue;
            if (float.IsNaN(s.Height))
            {
                // Use the current mean height at the centre so the pad sits naturally.
                s.Height = MathF.Max(SampleH(h, n, cell, s.Pos), 6f);
            }
            if (float.IsNaN(s.Margin))
            {
                // Blend wide enough that the cut or fill embankment stays under ~13 degrees, so pads sit
                // in the land instead of inside a ring wall of rock.
                float dh = 0f;
                for (int k = 0; k < 24; k++)
                {
                    float a = k * MathF.Tau / 24f;
                    Vector2 rim = s.Pos + new Vector2(MathF.Cos(a) * s.Size.X, MathF.Sin(a) * s.Size.Y).Rotated(-s.Angle) * 1.25f;
                    dh = MathF.Max(dh, MathF.Abs(SampleH(h, n, cell, rim) - s.Height));
                }
                s.Margin = Math.Clamp(dh * 4.3f, MathF.Max(s.Kind == SiteKind.Base ? 420f : 160f, s.Size.X * 0.45f), 1100f);
            }
            float margin = s.Margin;
            float ext = s.Size.X + margin + 40f;
            int x0 = Math.Max(0, (int)((s.Pos.X - ext + WorldSize / 2) / cell));
            int x1 = Math.Min(n - 1, (int)((s.Pos.X + ext + WorldSize / 2) / cell));
            int z0 = Math.Max(0, (int)((s.Pos.Y - ext + WorldSize / 2) / cell));
            int z1 = Math.Min(n - 1, (int)((s.Pos.Y + ext + WorldSize / 2) / cell));
            for (int z = z0; z <= z1; z++)
            for (int x = x0; x <= x1; x++)
            {
                var w = new Vector2(-WorldSize / 2 + (x + 0.5f) * cell, -WorldSize / 2 + (z + 0.5f) * cell);
                Vector2 p = (w - s.Pos).Rotated(s.Angle);
                float edge = _n2.Fbm(w.X / 160f, w.Y / 160f, 3) * 0.25f;
                float e = new Vector2(p.X / s.Size.X, p.Y / s.Size.Y).Length() + edge;
                float k = 1f - Mathf.SmoothStep(1f, 1f + margin / s.Size.X, e);
                if (k <= 0f) continue;
                int i = z * n + x;
                if (h[i] < 0.5f && s.Kind != SiteKind.Plateau) continue; // never fill the sea
                float target = s.Height + _n3.Fbm(w.X / 220f, w.Y / 220f, 2) * 1.2f;
                h[i] = Mathf.Lerp(h[i], target, k * strength);
                // Outer margin (the cut/fill embankment) carries 0.3 so the shader keeps it grassy, not rock.
                if (flatMask != null) flatMask[i] = MathF.Max(flatMask[i], MathF.Max(Mathf.SmoothStep(0.2f, 0.9f, k), 0.3f * Mathf.SmoothStep(0f, 0.12f, k)));
            }
        }
    }

    private static float SampleH(float[] h, int n, float cell, Vector2 w)
    {
        int x = Math.Clamp((int)((w.X + WorldSize / 2) / cell), 0, n - 1);
        int z = Math.Clamp((int)((w.Y + WorldSize / 2) / cell), 0, n - 1);
        return h[z * n + x];
    }

    private static float[] Upsample(float[] src, int sn, int dn)
    {
        var dst = new float[dn * dn];
        float scale = (float)sn / dn;
        Parallel.For(0, dn, z =>
        {
            float sz = (z + 0.5f) * scale - 0.5f;
            int iz = (int)MathF.Floor(sz);
            float fz = sz - iz;
            for (int x = 0; x < dn; x++)
            {
                float sx = (x + 0.5f) * scale - 0.5f;
                int ix = (int)MathF.Floor(sx);
                float fx = sx - ix;
                float sum = 0f;
                for (int m = -1; m <= 2; m++)
                {
                    int zz = Math.Clamp(iz + m, 0, sn - 1);
                    float wz = CatmullRom(m - fz);
                    float row = 0f;
                    for (int k = -1; k <= 2; k++)
                    {
                        int xx = Math.Clamp(ix + k, 0, sn - 1);
                        row += src[zz * sn + xx] * CatmullRom(k - fx);
                    }
                    sum += row * wz;
                }
                dst[z * dn + x] = sum;
            }
        });
        return dst;
    }

    private static float CatmullRom(float x)
    {
        x = MathF.Abs(x);
        if (x < 1f) return 1.5f * x * x * x - 2.5f * x * x + 1f;
        if (x < 2f) return -0.5f * x * x * x + 2.5f * x * x - 4f * x + 2f;
        return 0f;
    }
}
