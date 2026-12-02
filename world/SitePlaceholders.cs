using System;
using System.Collections.Generic;
using Godot;

namespace NavalWargame.World;

/// <summary>
/// TEMPORARY layout placeholders for the site buildings (Takeru asked for them on 2026-12-02 to judge
/// how roads meet the sites). Plain boxes, cylinders and spheres in flat colours, sized like the real
/// thing: base, harbour quay and jetties, shipyard slipway and gantry, pier, logistics depot, radar,
/// coastal missile battery. They must be replaced by modelled, textured buildings before release
/// (project rule: no primitives in the final product). Hide them with `-- --no-sites`.
/// Buildings never stand on a road: footprints over the road mask are skipped.
/// </summary>
public partial class SitePlaceholders : Node3D
{
    public TerrainWorld Terrain;

    private StandardMaterial3D _concrete, _roof, _shed, _olive, _white, _crane, _dark;

    public override void _Ready()
    {
        _concrete = Mat(0.60f, 0.60f, 0.58f, 0.9f);
        _roof = Mat(0.40f, 0.44f, 0.47f, 0.6f);
        _shed = Mat(0.74f, 0.73f, 0.69f, 0.8f);
        _olive = Mat(0.32f, 0.35f, 0.26f, 0.8f);
        _white = Mat(0.86f, 0.87f, 0.86f, 0.5f);
        _crane = Mat(0.80f, 0.62f, 0.14f, 0.6f);
        _dark = Mat(0.22f, 0.23f, 0.24f, 0.8f);
        foreach (var s in Terrain.Gen.Sites)
        {
            var rng = new RandomNumberGenerator { Seed = (ulong)(s.Name.GetHashCode() & 0x7fffffff) + 7 };
            switch (s.Kind)
            {
                case TerrainGenerator.SiteKind.Base: Base(s, rng); break;
                case TerrainGenerator.SiteKind.Depot: Depot(s, rng); break;
                case TerrainGenerator.SiteKind.Radar: Radar(s); break;
                case TerrainGenerator.SiteKind.Missile: Missile(s, rng); break;
                case TerrainGenerator.SiteKind.Shipyard: Shipyard(s); break;
                case TerrainGenerator.SiteKind.Pier: Pier(s); break;
                case TerrainGenerator.SiteKind.Harbour: Harbour(s); break;
            }
        }
    }

    private static StandardMaterial3D Mat(float r, float g, float b, float rough) =>
        new() { AlbedoColor = new Color(r, g, b), Roughness = rough };

    // --- placement helpers -------------------------------------------------------------------

    /// <summary>World XZ of a point in the site's pad frame (x along Size.X).</summary>
    private static Vector2 W(TerrainGenerator.Site s, Vector2 local) => s.Pos + local.Rotated(-s.Angle);

    private float RoadAt(Vector2 w)
    {
        int n = Terrain.Resolution;
        float cell = Terrain.WorldSize / n;
        int x = Math.Clamp((int)((w.X + Terrain.WorldSize / 2) / cell), 0, n - 1);
        int z = Math.Clamp((int)((w.Y + Terrain.WorldSize / 2) / cell), 0, n - 1);
        return Terrain.Roads.Mask[z * n + x];
    }

    /// <summary>True when a rectangle (centre, half sizes, yaw) is clear of roads, with a 6 m margin.</summary>
    private bool Clear(Vector2 c, Vector2 half, float yaw)
    {
        for (int i = -2; i <= 2; i++)
        for (int j = -2; j <= 2; j++)
        {
            Vector2 p = c + new Vector2(i / 2f * (half.X + 6f), j / 2f * (half.Y + 6f)).Rotated(yaw);
            if (RoadAt(p) > 0.12f) return false;
        }
        return true;
    }

    /// <summary>Box sitting on the ground (or at baseY if given). Its local X points along world XZ (cos yaw, sin yaw); pitch raises the +X end.</summary>
    private void Box(Vector2 c, Vector3 size, float yaw, Material m, float baseY = float.NaN, float pitch = 0f)
    {
        float y = float.IsNaN(baseY) ? Ground(c, size.X, size.Z, yaw) - 0.4f : baseY;
        var mi = new MeshInstance3D { Mesh = new BoxMesh { Size = size }, MaterialOverride = m };
        AddChild(mi);
        mi.GlobalTransform = new Transform3D(new Basis(Vector3.Up, -yaw) * new Basis(Vector3.Back, pitch), new Vector3(c.X, y + size.Y / 2f, c.Y));
    }

    private void Cyl(Vector2 c, float radius, float height, Material m, float baseY = float.NaN)
    {
        float y = float.IsNaN(baseY) ? Terrain.HeightAt(c) - 0.4f : baseY;
        var mi = new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = radius, BottomRadius = radius, Height = height, RadialSegments = 32 }, MaterialOverride = m };
        AddChild(mi);
        mi.GlobalPosition = new Vector3(c.X, y + height / 2f, c.Y);
    }

    private void Sphere(Vector3 p, float radius, Material m)
    {
        var mi = new MeshInstance3D { Mesh = new SphereMesh { Radius = radius, Height = radius * 2f, RadialSegments = 32, Rings = 16 }, MaterialOverride = m };
        AddChild(mi);
        mi.GlobalPosition = p;
    }

    /// <summary>Lowest ground under a footprint, so nothing floats on a slope.</summary>
    private float Ground(Vector2 c, float sx, float sz, float yaw)
    {
        float h = float.MaxValue;
        for (int i = -1; i <= 1; i++)
        for (int j = -1; j <= 1; j++)
            h = MathF.Min(h, Terrain.HeightAt(c + new Vector2(i * sx / 2f, j * sz / 2f).Rotated(yaw)));
        return h;
    }

    /// <summary>Direction from p toward the nearest open water (lowest ground in 24 directions at 300-600 m).</summary>
    private Vector2 WaterDir(Vector2 p)
    {
        Vector2 best = Vector2.Right;
        float bh = float.MaxValue;
        for (int k = 0; k < 24; k++)
        {
            Vector2 d = Vector2.FromAngle(k * MathF.Tau / 24f);
            float h = Terrain.HeightAt(p + d * 300f) + Terrain.HeightAt(p + d * 600f);
            if (h < bh)
            {
                bh = h;
                best = d;
            }
        }
        return best;
    }

    /// <summary>First water point from p along d (4 m steps, up to 1.5 km).</summary>
    private Vector2 Shore(Vector2 p, Vector2 d)
    {
        for (float t = 0f; t < 1500f; t += 4f)
            if (Terrain.HeightAt(p + d * t) < 0.3f) return p + d * t;
        return p;
    }

    /// <summary>Fill a pad frame with buildings from a list of sizes, on a jittered grid, avoiding roads.</summary>
    private void FillPad(TerrainGenerator.Site s, RandomNumberGenerator rng, List<(Vector3 size, Material m)> items, float fill = 0.8f)
    {
        var slots = new List<Vector2>();
        for (float x = -s.Size.X * fill; x <= s.Size.X * fill; x += 70f)
        for (float y = -s.Size.Y * fill; y <= s.Size.Y * fill; y += 55f)
            if (new Vector2(x / s.Size.X, y / s.Size.Y).Length() < fill) slots.Add(new Vector2(x, y));
        for (int i = slots.Count - 1; i > 0; i--)
        {
            int j = rng.RandiRange(0, i);
            (slots[i], slots[j]) = (slots[j], slots[i]);
        }
        var used = new List<(Vector2 c, float r)>();
        int k = 0;
        foreach (var slot in slots)
        {
            if (k >= items.Count) break;
            var (size, m) = items[k];
            Vector2 c = W(s, slot + new Vector2(rng.RandfRange(-8f, 8f), rng.RandfRange(-6f, 6f)));
            float r = new Vector2(size.X, size.Z).Length() / 2f;
            if (!Clear(c, new Vector2(size.X, size.Z) / 2f, -s.Angle)) continue;
            if (used.Exists(u => u.c.DistanceTo(c) < u.r + r + 8f)) continue;
            Box(c, size, -s.Angle, m);
            used.Add((c, r));
            k++;
        }
    }

    // --- site kinds --------------------------------------------------------------------------

    private void Base(TerrainGenerator.Site s, RandomNumberGenerator rng)
    {
        var items = new List<(Vector3, Material)>
        {
            (new Vector3(64, 14, 28), _concrete),   // headquarters
            (new Vector3(72, 17, 50), _roof),       // vehicle hangars
            (new Vector3(72, 17, 50), _roof),
            (new Vector3(30, 9, 18), _shed),        // workshops
            (new Vector3(30, 9, 18), _shed),
        };
        for (int i = 0; i < 6; i++) items.Add((new Vector3(54, 8, 14), _shed)); // barracks blocks
        for (int i = 0; i < 4; i++) items.Add((new Vector3(36, 6, 20), _olive)); // stores
        FillPad(s, rng, items);
        // Comms mast at the pad edge.
        Vector2 m = W(s, new Vector2(s.Size.X * 0.75f, -s.Size.Y * 0.55f));
        if (Clear(m, new Vector2(4, 4), 0f)) Cyl(m, 0.8f, 45f, _white);
    }

    private void Depot(TerrainGenerator.Site s, RandomNumberGenerator rng)
    {
        var items = new List<(Vector3, Material)>();
        for (int i = 0; i < 6; i++) items.Add((new Vector3(60, 11, 24), i % 3 == 0 ? _roof : _shed)); // warehouses
        FillPad(s, rng, items, 0.75f);
        // Fuel tank farm at one end of the pad.
        for (int i = 0; i < 4; i++)
        {
            Vector2 c = W(s, new Vector2(-s.Size.X * 0.55f + (i % 2) * 30f, -s.Size.Y * 0.45f + (i / 2) * 30f));
            if (Clear(c, new Vector2(12, 12), 0f)) Cyl(c, 11f, 12f, _white);
        }
    }

    private void Radar(TerrainGenerator.Site s)
    {
        Vector2 c = s.Pos;
        float g = Terrain.HeightAt(c) - 0.4f;
        Cyl(c, 3.5f, 18f, _concrete, g);
        Sphere(new Vector3(c.X, g + 18f + 6f, c.Y), 8f, _white);
        Vector2 ops = W(s, new Vector2(-34f, 18f));
        if (Clear(ops, new Vector2(12, 6), -s.Angle)) Box(ops, new Vector3(24, 5, 12), -s.Angle, _concrete);
        Vector2 gen = W(s, new Vector2(30f, -22f));
        if (Clear(gen, new Vector2(6, 4), -s.Angle)) Box(gen, new Vector3(12, 4, 8), -s.Angle, _olive);
    }

    private void Missile(TerrainGenerator.Site s, RandomNumberGenerator rng)
    {
        // Four launcher trucks dispersed round the pad, canisters raised toward the sea.
        Vector2 sea = WaterDir(s.Pos);
        float yaw = MathF.Atan2(sea.Y, sea.X);
        for (int i = 0; i < 4; i++)
        {
            Vector2 c = W(s, new Vector2(-s.Size.X * 0.6f + i * s.Size.X * 0.4f, (i % 2 == 0 ? 1f : -1f) * s.Size.Y * 0.35f));
            if (!Clear(c, new Vector2(8, 4), yaw)) continue;
            Box(c, new Vector3(12, 3.2f, 3f), yaw, _olive);                 // truck
            float gnd = Ground(c, 12, 3, yaw) - 0.4f;
            Box(c + sea * 1.5f, new Vector3(9, 1.6f, 2.6f), yaw, _olive, gnd + 3.6f, 0.45f); // raised canister pack
        }
        Vector2 cmd = W(s, new Vector2(0f, 0f));
        if (Clear(cmd, new Vector2(5, 2), -s.Angle)) Box(cmd, new Vector3(10, 3.5f, 3f), -s.Angle, _dark);  // command van
        Vector2 shelter = W(s, new Vector2(-s.Size.X * 0.15f, -s.Size.Y * 0.7f));
        if (Clear(shelter, new Vector2(12, 7), -s.Angle)) Box(shelter, new Vector3(24, 5, 14), -s.Angle, _concrete);
    }

    private void Shipyard(TerrainGenerator.Site s)
    {
        Vector2 sea = WaterDir(s.Pos);
        float yaw = MathF.Atan2(sea.Y, sea.X); // box X runs toward the water
        Vector2 side = new(-sea.Y, sea.X);
        Vector2 shore = Shore(s.Pos, sea);
        float g = Terrain.HeightAt(s.Pos) - 0.4f;
        // Slipway: concrete ramp from the yard into the basin, with a gantry crane over it.
        float len = MathF.Max(s.Pos.DistanceTo(shore) + 120f, 200f);
        Vector2 mid = s.Pos + sea * (len / 2f - 60f);
        Box(mid, new Vector3(len, 1.5f, 34f), yaw, _concrete, MathF.Min(g, 1.0f));
        Vector2 gc = s.Pos + sea * (len * 0.3f);
        for (int k = -1; k <= 1; k += 2)
        for (int a = -1; a <= 1; a += 2)
            Box(gc + side * (k * 26f) + sea * (a * 30f), new Vector3(3, 42, 3), yaw, _crane, MathF.Min(g, 1.5f));
        Box(gc, new Vector3(66, 4, 58), yaw, _crane, MathF.Min(g, 1.5f) + 42f);
        // Big fabrication halls either side of the slipway.
        foreach (float k in new[] { -1f, 1f })
        {
            Vector2 c = s.Pos + side * (k * 95f) - sea * 40f;
            if (Clear(c, new Vector2(60, 22), yaw)) Box(c, new Vector3(120, 28, 44), yaw, k > 0 ? _roof : _shed);
        }
    }

    private void Pier(TerrainGenerator.Site s)
    {
        Vector2 sea = WaterDir(s.Pos);
        float yaw = MathF.Atan2(sea.Y, sea.X);
        Vector2 shore = Shore(s.Pos, sea);
        Box(shore + sea * 50f, new Vector3(120, 3.2f, 9f), yaw, _concrete, -0.7f);  // jetty, deck 2.5 m
        Vector2 shed = s.Pos + new Vector2(-sea.Y, sea.X) * 30f;
        if (Clear(shed, new Vector2(12, 8), yaw)) Box(shed, new Vector3(24, 7, 16), yaw, _shed);
    }

    private void Harbour(TerrainGenerator.Site s)
    {
        Vector2 sea = WaterDir(s.Pos);
        float yaw = MathF.Atan2(sea.Y, sea.X);
        Vector2 side = new(-sea.Y, sea.X);
        Vector2 shore = Shore(s.Pos, sea);
        // Quay wall along the basin head and two finger jetties for destroyers.
        Box(shore + sea * 8f, new Vector3(22f, 3.4f, 300f), yaw, _concrete, -0.9f);
        foreach (float k in new[] { -1f, 1f })
            Box(shore + side * (k * 80f) + sea * 110f, new Vector3(200f, 3.4f, 16f), yaw, _concrete, -0.9f);
        // Transit sheds and a crane behind the quay.
        foreach (float k in new[] { -1f, 0f, 1f })
        {
            Vector2 c = shore - sea * 45f + side * (k * 95f);
            if (Clear(c, new Vector2(20, 38), yaw)) Box(c, new Vector3(36, 12, 70), yaw, k == 0f ? _roof : _shed);
        }
        Vector2 cr = shore + sea * 10f + side * 40f;
        Box(cr, new Vector3(10, 30, 10), yaw, _crane, 2.5f);
        Box(cr + sea * 14f, new Vector3(40, 3, 3), yaw, _crane, 32f);
    }
}
