using System.Collections.Generic;
using Godot;
using NavalWargame.Ships;

namespace NavalWargame.Weapons.Damage;

/// <summary>
/// Ray tests against a ship's visible structure (hull, superstructure, decks), used to put holes, scorch and fire
/// patches on the real surface. Each mesh gets one cached <see cref="TriangleMesh"/>; moving parts (mounts,
/// rotors, covers, rounds), far LODs and thin fittings are skipped. Works on any ship model.
/// </summary>
public static class HullProbe
{
    public struct Hit
    {
        public Vector3 Point, Normal;        // world space
        public MeshInstance3D Mesh;
        public bool Ok;
    }

    private static readonly Dictionary<Mesh, TriangleMesh> Cache = new();
    private static readonly Dictionary<Ship, List<MeshInstance3D>> Parts = new();

    private static bool Structural(MeshInstance3D mi)
    {
        for (Node n = mi; n != null && n is not Ship; n = n.GetParent())
        {
            string nm = n.Name;
            if (nm.StartsWith("Crew") || nm.StartsWith("MG_Mount") || nm.StartsWith("Debris")) return false;      // loose wreckage (ships/damage) is not plating      // crew figures and machine guns are not plating
            if (nm.EndsWith("_Train") || nm.EndsWith("_Elev") || nm.EndsWith("_Rot") || nm.Contains("_Cover_") || nm.Contains("_Round_")
                || nm.EndsWith("_Far") || (nm.Contains("_Door_") && !nm.EndsWith("_Roll"))) return false;      // roller doors stay: they are plating most of the time
        }
        string s = mi.Name;
        return !(s.Contains("Rail") || s.Contains("Fitting") || s.Contains("Net") || s.Contains("Exhaust") || s.Contains("Anchor") || s.StartsWith("Hole"));
    }

    public static List<MeshInstance3D> Meshes(Ship ship)
    {
        if (Parts.TryGetValue(ship, out var list) && list.Count > 0 && IsInstanceValid(list[0])) return list;
        list = new List<MeshInstance3D>();
        var stack = new Stack<Node>();
        stack.Push(ship);
        while (stack.Count > 0)
        {
            Node n = stack.Pop();
            if (n is MeshInstance3D mi && mi.Mesh != null && Structural(mi)) list.Add(mi);
            foreach (Node c in n.GetChildren()) stack.Push(c);
        }
        Parts[ship] = list;
        return list;
    }

    private static bool IsInstanceValid(GodotObject o) => GodotObject.IsInstanceValid(o);

    private static TriangleMesh Tri(Mesh m)
    {
        if (!Cache.TryGetValue(m, out var t)) { t = m.GenerateTriangleMesh(); Cache[m] = t; }
        return t;
    }

    /// <summary>One mesh prepared for many rays (scorch sheets cast ~1,500): triangle tree and transforms looked up once.</summary>
    public readonly struct Prepared
    {
        public readonly MeshInstance3D Mesh;
        public readonly TriangleMesh Tri;
        public readonly Transform3D Xf, Inv;
        public readonly Basis NormalBasis;
        public Prepared(MeshInstance3D mi)
        {
            Mesh = mi; Tri = HullProbe.Tri(mi.Mesh); Xf = mi.GlobalTransform; Inv = Xf.AffineInverse();
            NormalBasis = Xf.Basis.Inverse().Transposed();
        }
    }

    /// <summary>Ray against one prepared mesh (world space in and out).</summary>
    public static Hit Ray(in Prepared pm, Vector3 from, Vector3 dir, float maxDist)
    {
        if (pm.Tri == null) return default;
        dir = dir.Normalized();
        var r = pm.Tri.IntersectRay(pm.Inv * from, (pm.Inv.Basis * dir).Normalized());
        if (r == null || r.Count == 0) return default;
        Vector3 p = pm.Xf * (Vector3)r["position"];
        if ((p - from).Length() >= maxDist) return default;
        Vector3 n = (pm.NormalBasis * (Vector3)r["normal"]).Normalized();
        if (n.Dot(dir) > 0f) n = -n;
        return new Hit { Point = p, Normal = n, Mesh = pm.Mesh, Ok = true };
    }

    /// <summary>Nearest hit along a world ray (direction need not be normalised), within maxDist.</summary>
    public static Hit Ray(Ship ship, Vector3 from, Vector3 dir, float maxDist = 400f, MeshInstance3D only = null)
    {
        dir = dir.Normalized();
        var best = new Hit();
        float bestD = maxDist;
        foreach (var mi in only != null ? new List<MeshInstance3D> { only } : Meshes(ship))
        {
            if (!mi.IsVisibleInTree()) continue;
            var tm = Tri(mi.Mesh);
            if (tm == null) continue;
            Transform3D inv = mi.GlobalTransform.AffineInverse();
            var r = tm.IntersectRay(inv * from, (inv.Basis * dir).Normalized());
            if (r == null || r.Count == 0) continue;
            Vector3 p = mi.GlobalTransform * (Vector3)r["position"];
            float d = (p - from).Length();
            if (d >= bestD) continue;
            Vector3 n = (mi.GlobalTransform.Basis.Inverse().Transposed() * (Vector3)r["normal"]).Normalized();
            if (n.Dot(dir) > 0f) n = -n;      // face the ray (meshes may be single-sided either way)
            bestD = d;
            best = new Hit { Point = p, Normal = n, Mesh = mi, Ok = true };
        }
        return best;
    }

    /// <summary>
    /// Where a weapon flying along dir enters the ship near 'near': first along the flight path, then straight at
    /// the ship's centre line as a fallback (grazing or proximity triggers).
    /// </summary>
    public static Hit Entry(Ship ship, Vector3 near, Vector3 dir)
    {
        if (ship == null || near.DistanceTo(ship.GlobalPosition) > Mathf.Max(ship.Length * 1.2f, 160f))
            return default;
        dir = dir.Normalized();
        var h = Ray(ship, near - dir * 40f, dir, 80f);
        if (h.Ok) return h;
        Vector3 c = ship.GlobalPosition with { Y = near.Y };
        Vector3 outDir = (near - c).LengthSquared() > 0.25f ? (near - c).Normalized() : -dir;
        h = Ray(ship, near + outDir * 30f, -outDir, 120f);
        if (h.Ok) return h;
        // Fallback 3: aim at mid-hull height (4.5 m) so high/grazing impacts still puncture the real plating!
        Vector3 mid = ship.GlobalPosition + Vector3.Up * 4.5f;
        Vector3 flatOut = (near - ship.GlobalPosition) with { Y = 0f };
        Vector3 sideDir = flatOut.LengthSquared() > 0.25f ? flatOut.Normalized() : (-dir with { Y = 0f }).Normalized();
        if (sideDir.LengthSquared() < 0.01f) sideDir = Vector3.Right;
        h = Ray(ship, mid + sideDir * 45f, -sideDir, 120f);
        if (h.Ok) return h;
        // Fallback 4: top-down deck strike
        return Ray(ship, ship.GlobalPosition + Vector3.Up * 35f, Vector3.Down, 60f);
    }
}
