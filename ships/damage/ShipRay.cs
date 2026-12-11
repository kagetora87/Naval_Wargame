using System.Collections.Generic;
using Godot;
using NavalWargame.Weapons.Damage;

namespace NavalWargame.Ships.PartDamage;

/// <summary>
/// Segment tests against a ship's structure for falling wreckage: each structural mesh's bounds (ship space) are
/// checked first, so a piece only pays for the triangle test of the one or two meshes it is actually near.
/// </summary>
public static class ShipRay
{
    private sealed class Part { public MeshInstance3D Mi; public Mesh Mesh; public Aabb Box; }
    private static readonly Dictionary<Ship, List<Part>> Cache = new();

    private static List<Part> Parts(Ship ship)
    {
        if (!Cache.TryGetValue(ship, out var l))
        {
            l = new List<Part>();
            foreach (var mi in HullProbe.Meshes(ship)) l.Add(new Part { Mi = mi });
            Cache[ship] = l;
        }
        return l;
    }

    public static void Forget(Ship ship) => Cache.Remove(ship);

    /// <summary>First structure hit on the world segment from -> to (skipping 'skip' and anything under it).</summary>
    public static HullProbe.Hit Cast(Ship ship, Vector3 from, Vector3 to, Node skip = null, System.Func<MeshInstance3D, bool> accept = null)
    {
        var vis = ship.Visual;
        if (vis == null) return default;
        var inv = vis.GlobalTransform.AffineInverse();
        Vector3 a = inv * from, b = inv * to;
        float len = from.DistanceTo(to);
        if (len < 1e-4f) return default;
        var best = new HullProbe.Hit();
        float bestD = len;
        foreach (var p in Parts(ship))
        {
            if (!GodotObject.IsInstanceValid(p.Mi) || !p.Mi.IsVisibleInTree()) continue;
            if (skip != null && (p.Mi == skip || skip.IsAncestorOf(p.Mi))) continue;
            if (accept != null && !accept(p.Mi)) continue;
            if (p.Mesh != p.Mi.Mesh)
            {
                p.Mesh = p.Mi.Mesh;
                p.Box = (inv * p.Mi.GlobalTransform) * p.Mi.GetAabb();
            }
            if (!SegBox(a, b, p.Box.Grow(0.05f))) continue;
            var h = HullProbe.Ray(new HullProbe.Prepared(p.Mi), from, to - from, bestD);
            if (h.Ok)
            {
                float d = h.Point.DistanceTo(from);
                if (d < bestD) { bestD = d; best = h; }
            }
        }
        return best;
    }

    private static bool SegBox(Vector3 a, Vector3 b, Aabb box)
    {
        Vector3 d = b - a, lo = box.Position, hi = box.End;
        float t0 = 0f, t1 = 1f;
        for (int i = 0; i < 3; i++)
        {
            float o = a[i], v = d[i];
            if (Mathf.Abs(v) < 1e-6f) { if (o < lo[i] || o > hi[i]) return false; continue; }
            float ta = (lo[i] - o) / v, tb = (hi[i] - o) / v;
            if (ta > tb) (ta, tb) = (tb, ta);
            t0 = Mathf.Max(t0, ta); t1 = Mathf.Min(t1, tb);
            if (t0 > t1) return false;
        }
        return true;
    }
}
