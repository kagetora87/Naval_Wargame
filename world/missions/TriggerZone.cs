using System;
using System.Collections.Generic;
using Godot;
using NavalWargame.World.Scenarios;

namespace NavalWargame.World.Missions;

/// <summary>Geometric shape of a scenario <see cref="TriggerZone"/> in the horizontal ocean/theater XZ plane.</summary>
public enum TriggerZoneShape
{
    Circle,
    Polygon,
}

/// <summary>
/// Portable JSON-serializable spatial trigger zone (<c>Circle</c> or <c>Polygon</c>) evaluated
/// in the horizontal XZ plane with pure-C# containment math.
/// </summary>
public sealed class TriggerZone
{
    public string Id = "";
    public string Label = "";
    public TriggerZoneShape Shape = TriggerZoneShape.Circle;
    public Vec3Spec Center;
    public float RadiusM = 2000f;
    public List<Vec3Spec> Vertices = new();
    public string ColorTag = "Cyan";

    /// <summary>Representative XZ center used for AAR markers and map labels.</summary>
    public Vector3 EffectiveCenter
    {
        get
        {
            if (Shape == TriggerZoneShape.Circle || Vertices == null || Vertices.Count == 0)
                return Center.ToVector3();

            float sx = 0f, sz = 0f;
            for (int i = 0; i < Vertices.Count; i++)
            {
                sx += Vertices[i].X;
                sz += Vertices[i].Z;
            }
            float inv = 1f / Vertices.Count;
            return new Vector3(sx * inv, 0f, sz * inv);
        }
    }

    public void AddVertex(Vector3 worldPos)
    {
        Vertices ??= new List<Vec3Spec>();
        Vertices.Add(worldPos);
    }

    /// <summary>Returns true if <paramref name="worldPos"/> lies inside (or on the boundary of) this zone in XZ.</summary>
    public bool Contains(Vector3 worldPos)
    {
        if (Shape == TriggerZoneShape.Circle)
        {
            if (RadiusM <= 0f) return false;
            float dx = worldPos.X - Center.X;
            float dz = worldPos.Z - Center.Z;
            return dx * dx + dz * dz <= RadiusM * RadiusM;
        }
        return PointInPolygonXz(worldPos, Vertices);
    }

    /// <summary>Pure-C# even-odd ray-casting point-in-polygon check in the horizontal XZ plane (boundary inclusive).</summary>
    public static bool PointInPolygonXz(Vector3 worldPos, IReadOnlyList<Vec3Spec> vertices)
    {
        if (vertices == null || vertices.Count < 3) return false;
        float px = worldPos.X;
        float pz = worldPos.Z;
        bool inside = false;
        int n = vertices.Count;
        for (int i = 0, j = n - 1; i < n; j = i++)
        {
            float xi = vertices[i].X, zi = vertices[i].Z;
            float xj = vertices[j].X, zj = vertices[j].Z;

            if (IsPointOnSegmentXz(px, pz, xi, zi, xj, zj, 1e-3f))
                return true;

            bool intersect = ((zi > pz) != (zj > pz))
                && (px < (xj - xi) * (pz - zi) / (zj - zi) + xi);
            if (intersect)
                inside = !inside;
        }
        return inside;
    }

    private static bool IsPointOnSegmentXz(float px, float pz, float ax, float az, float bx, float bz, float eps)
    {
        float abx = bx - ax;
        float abz = bz - az;
        float apx = px - ax;
        float apz = pz - az;
        float lenSq = abx * abx + abz * abz;
        if (lenSq <= eps * eps)
            return apx * apx + apz * apz <= eps * eps;

        float cross = MathF.Abs(abx * apz - abz * apx);
        if (cross > eps * MathF.Sqrt(lenSq))
            return false;

        float dot = apx * abx + apz * abz;
        return dot >= -eps && dot <= lenSq + eps;
    }

    public TriggerZone Clone()
    {
        var copy = new TriggerZone
        {
            Id = Id,
            Label = Label,
            Shape = Shape,
            Center = Center,
            RadiusM = RadiusM,
            ColorTag = ColorTag,
            Vertices = new List<Vec3Spec>(Vertices?.Count ?? 0),
        };
        if (Vertices != null)
            copy.Vertices.AddRange(Vertices);
        return copy;
    }
}
