using System;
using System.Collections.Generic;
using Godot;

namespace NavalWargame.World.Editor;

/// <summary>Configuration options for Phase 1 grid/angle/waterline snapping and placement validation.</summary>
public sealed class SnapOptions
{
    public float GridStepM { get; set; }
    public float SnapAngleStepDeg { get; set; }
    public float MinLandHeightM { get; set; } = 1.0f;
    public float WaterlineMinDepthM { get; set; } = -28.0f;
    public float WaterlineMaxLandM { get; set; } = 6.0f;
    public float OpenWaterMaxHeightM { get; set; } = -1.5f;
    public float OverlapClearanceM { get; set; } = -0.05f;
    public string IgnoreBuildingId { get; set; } = "";
    public bool IgnoreTerrainSlope { get; set; }
    public bool SnapToRoadCurb { get; set; }
    public float CurbSnapRangeM { get; set; } = SnapEngine.CurbSnapRangeM;
    public float CurbMarginM { get; set; } = SnapEngine.DefaultCurbMarginM;
    public IReadOnlyList<(Vector2 A, Vector2 B, float HalfWidth, NetworkKind Kind)> RoadSegments { get; set; }

    public static SnapOptions Default => new();
}

/// <summary>
/// Pure-C# snapping and placement validation engine (Phase 1: grid/angle/waterline snapping,
/// domain height gating, local slope validation, and 2D SAT oriented-bounding-box overlap checks;
/// Phase 2: socket-to-socket snapping and Cities: Skylines roadside curb-snapping).
/// </summary>
public static class SnapEngine
{
    public const float SocketSnapRadiusM = 6.0f;
    public const float CurbSnapRangeM = 18.0f;
    public const float DefaultAsphaltRoadHalfWidthM = 4.85f;
    public const float DefaultDirtRoadHalfWidthM = 3.1f;
    public const float DefaultCurbMarginM = 1.5f;

    /// <summary>Snaps <paramref name="candidatePos"/> onto the closest socket within <paramref name="snapRadiusM"/> (XZ).</summary>
    public static (bool snapped, Vector3 snappedPos, int socketIndex) SnapToNearestSocket(
        Vector3 candidatePos,
        IReadOnlyList<Vector3> sockets,
        float snapRadiusM = SocketSnapRadiusM)
    {
        if (sockets == null || sockets.Count == 0 || snapRadiusM <= 0f)
            return (false, candidatePos, -1);

        float bestSq = snapRadiusM * snapRadiusM;
        int bestIdx = -1;
        for (int i = 0; i < sockets.Count; i++)
        {
            float dx = sockets[i].X - candidatePos.X;
            float dz = sockets[i].Z - candidatePos.Z;
            float d2 = dx * dx + dz * dz;
            if (d2 <= bestSq)
            {
                bestSq = d2;
                bestIdx = i;
            }
        }
        return bestIdx >= 0
            ? (true, sockets[bestIdx], bestIdx)
            : (false, candidatePos, -1);
    }

    /// <summary>
    /// Cities: Skylines-style roadside curb snapping: when <paramref name="candidatePos"/> lies within
    /// <paramref name="curbSnapRangeM"/> of a road segment, rotates the building's front face (<c>-Z</c>)
    /// toward the road and offsets its center by <c>RoadHalfWidth + FootprintDepth * 0.5 + CurbMargin</c>.
    /// </summary>
    public static (bool snapped, Vector3 snappedPos, float snappedYawDeg, Vector2 sideNormal, float distToRoad) SnapToNearestRoad(
        IslandAssetCatalog.Entry asset,
        Vector3 candidatePos,
        IReadOnlyList<(Vector2 A, Vector2 B, float HalfWidth, NetworkKind Kind)> roadSegments,
        float curbSnapRangeM = CurbSnapRangeM,
        float curbMarginM = DefaultCurbMarginM)
    {
        if (asset == null || roadSegments == null || roadSegments.Count == 0 || curbSnapRangeM <= 0f)
            return (false, candidatePos, 0f, Vector2.Zero, float.PositiveInfinity);

        Vector2 p = new(candidatePos.X, candidatePos.Z);
        float bestDist = curbSnapRangeM;
        bool found = false;
        Vector2 bestClosest = p;
        Vector2 bestRoadDir = Vector2.Right;
        float bestHalfW = DefaultAsphaltRoadHalfWidthM;

        for (int i = 0; i < roadSegments.Count; i++)
        {
            var seg = roadSegments[i];
            Vector2 ab = seg.B - seg.A;
            float lenSq = ab.LengthSquared();
            if (lenSq < 1e-4f) continue;

            float t = Mathf.Clamp((p - seg.A).Dot(ab) / lenSq, 0f, 1f);
            Vector2 closest = seg.A + ab * t;
            float dist = p.DistanceTo(closest);
            if (dist <= bestDist)
            {
                bestDist = dist;
                bestClosest = closest;
                bestRoadDir = ab / MathF.Sqrt(lenSq);
                bestHalfW = seg.HalfWidth > 0f ? seg.HalfWidth : DefaultAsphaltRoadHalfWidthM;
                found = true;
            }
        }

        if (!found)
            return (false, candidatePos, 0f, Vector2.Zero, float.PositiveInfinity);

        Vector2 perp = new(-bestRoadDir.Y, bestRoadDir.X);
        if ((p - bestClosest).Dot(perp) < 0f)
            perp = -perp;

        float offsetDist = bestHalfW + asset.FootprintSize.Y * 0.5f + curbMarginM;
        Vector2 snappedXZ = bestClosest + perp * offsetDist;
        // Front face (-Z) looks directly toward the road (-perp), aligning local X parallel to roadDir
        float snappedYawDeg = NetworkBuilder.YawDegForNegZ(-perp);

        return (true, new Vector3(snappedXZ.X, candidatePos.Y, snappedXZ.Y), snappedYawDeg, perp, bestDist);
    }

    public static (bool snapped, Vector3 snappedPos, float snappedYawDeg, Vector2 sideNormal, float distToRoad) SnapToNearestRoad(
        string assetPathOrId,
        Vector3 candidatePos,
        IReadOnlyList<(Vector2 A, Vector2 B, float HalfWidth, NetworkKind Kind)> roadSegments,
        float curbSnapRangeM = CurbSnapRangeM,
        float curbMarginM = DefaultCurbMarginM)
        => SnapToNearestRoad(IslandAssetCatalog.Resolve(assetPathOrId), candidatePos, roadSegments, curbSnapRangeM, curbMarginM);

    public static (bool snapped, Vector3 snappedPos, float snappedYawDeg, Vector2 sideNormal, float distToRoad) SnapToNearestRoad(
        string assetPathOrId,
        Vector3 candidatePos,
        IslandLayoutDefinition layout,
        float curbSnapRangeM = CurbSnapRangeM,
        float curbMarginM = DefaultCurbMarginM)
    {
        if (layout == null || layout.Networks.Count == 0)
            return (false, candidatePos, 0f, Vector2.Zero, float.PositiveInfinity);
        var compiled = NetworkBuilder.CompileNetworks(layout.Networks);
        return SnapToNearestRoad(IslandAssetCatalog.Resolve(assetPathOrId), candidatePos, compiled.RoadSegments, curbSnapRangeM, curbMarginM);
    }
    public static float NormalizeYawDeg(float deg)
    {
        float y = deg % 360f;
        if (y < 0f) y += 360f;
        return MathF.Abs(y - 360f) < 1e-4f ? 0f : y;
    }

    public static Vector2 SnapPositionXZ(Vector2 xz, float gridStepM)
    {
        if (gridStepM <= 1e-4f) return xz;
        return new Vector2(
            MathF.Round(xz.X / gridStepM) * gridStepM,
            MathF.Round(xz.Y / gridStepM) * gridStepM);
    }

    public static float SnapYawDeg(float yawDeg, float angleStepDeg)
    {
        float raw = angleStepDeg > 1e-4f
            ? MathF.Round(yawDeg / angleStepDeg) * angleStepDeg
            : yawDeg;
        return NormalizeYawDeg(raw);
    }

    /// <summary>Computes terrain slope angle (degrees) at <paramref name="xz"/> using central finite differences.</summary>
    public static float ComputeLocalSlopeDeg(Vector2 xz, Func<Vector2, float> sampleHeight, float deltaM = 3f)
    {
        if (sampleHeight == null) return 0f;
        float d = MathF.Max(deltaM, 0.5f);
        float dhx = (sampleHeight(new Vector2(xz.X + d, xz.Y)) - sampleHeight(new Vector2(xz.X - d, xz.Y))) / (2f * d);
        float dhz = (sampleHeight(new Vector2(xz.X, xz.Y + d)) - sampleHeight(new Vector2(xz.X, xz.Y - d))) / (2f * d);
        float grad = MathF.Sqrt(dhx * dhx + dhz * dhz);
        return Mathf.RadToDeg(MathF.Atan(grad));
    }

    /// <summary>Samples min, center, max height and peak local slope across a rotated 3x3 patch.</summary>
    public static (float minH, float centerH, float maxH, float maxSlopeDeg) SampleFootprint(
        Vector2 centerXZ,
        Vector2 halfExtents,
        float yawDeg,
        Func<Vector2, float> sampleHeight)
    {
        if (sampleHeight == null)
            return (0f, 0f, 0f, 0f);

        TerrainGrader.LocalAxesXZ(yawDeg, out Vector2 ax, out Vector2 az);
        float hx = MathF.Max(halfExtents.X, 0.5f);
        float hz = MathF.Max(halfExtents.Y, 0.5f);
        float slopeStep = Mathf.Clamp(MathF.Min(hx, hz) * 0.25f, 2f, 5f);

        float centerH = sampleHeight(centerXZ);
        float minH = centerH;
        float maxH = centerH;
        float maxSlope = 0f;

        for (int ix = -1; ix <= 1; ix++)
        for (int iz = -1; iz <= 1; iz++)
        {
            Vector2 p = centerXZ + ax * (hx * ix) + az * (hz * iz);
            float h = (ix == 0 && iz == 0) ? centerH : sampleHeight(p);
            if (h < minH) minH = h;
            if (h > maxH) maxH = h;
            float slope = ComputeLocalSlopeDeg(p, sampleHeight, slopeStep);
            if (slope > maxSlope) maxSlope = slope;
        }

        return (minH, centerH, maxH, maxSlope);
    }

    /// <summary>2D Separating Axis Theorem (SAT) overlap check between two oriented footprints in XZ.</summary>
    public static bool CheckObbOverlap(
        Vector2 centerA,
        Vector2 halfA,
        float yawDegA,
        Vector2 centerB,
        Vector2 halfB,
        float yawDegB,
        float clearanceM = -0.05f)
    {
        TerrainGrader.LocalAxesXZ(yawDegA, out Vector2 ax0, out Vector2 ax1);
        TerrainGrader.LocalAxesXZ(yawDegB, out Vector2 bx0, out Vector2 bx1);
        Vector2 d = centerB - centerA;

        Span<Vector2> axes = stackalloc Vector2[4] { ax0, ax1, bx0, bx1 };
        for (int i = 0; i < 4; i++)
        {
            Vector2 u = axes[i];
            float distProj = MathF.Abs(d.Dot(u));
            float radA = halfA.X * MathF.Abs(ax0.Dot(u)) + halfA.Y * MathF.Abs(ax1.Dot(u));
            float radB = halfB.X * MathF.Abs(bx0.Dot(u)) + halfB.Y * MathF.Abs(bx1.Dot(u));
            if (distProj >= radA + radB + clearanceM)
                return false;
        }
        return true;
    }

    public static (bool valid, Vector3 snappedPos, float snappedYawDeg, string reason) ValidatePlacement(
        string assetPathOrId,
        Vector3 candidatePos,
        float candidateYawDeg,
        TerrainWorld terrain,
        IReadOnlyList<PlacedBuildingSpec> existingBuildings = null,
        SnapOptions options = null)
    {
        var entry = IslandAssetCatalog.Resolve(assetPathOrId);
        Func<Vector2, float> sampler = terrain != null && terrain.Gen != null
            ? terrain.HeightAt
            : TerrainWorld.SampleGroundHeight;
        return ValidatePlacement(entry, candidatePos, candidateYawDeg, sampler, existingBuildings, options);
    }

    public static (bool valid, Vector3 snappedPos, float snappedYawDeg, string reason) ValidatePlacement(
        string assetPathOrId,
        Vector3 candidatePos,
        float candidateYawDeg,
        Func<Vector2, float> sampleHeight,
        IReadOnlyList<PlacedBuildingSpec> existingBuildings = null,
        SnapOptions options = null)
    {
        var entry = IslandAssetCatalog.Resolve(assetPathOrId);
        return ValidatePlacement(entry, candidatePos, candidateYawDeg, sampleHeight, existingBuildings, options);
    }

    /// <summary>
    /// Validates candidate building placement against terrain domain, local slope limit, and existing
    /// oriented bounding boxes, returning snapped coordinates and a concise human-readable reason.
    /// </summary>
    public static (bool valid, Vector3 snappedPos, float snappedYawDeg, string reason) ValidatePlacement(
        IslandAssetCatalog.Entry asset,
        Vector3 candidatePos,
        float candidateYawDeg,
        Func<Vector2, float> sampleHeight,
        IReadOnlyList<PlacedBuildingSpec> existingBuildings = null,
        SnapOptions options = null)
    {
        options ??= SnapOptions.Default;
        asset ??= IslandAssetCatalog.Resolve("custom");

        Vector2 xz = SnapPositionXZ(new Vector2(candidatePos.X, candidatePos.Z), options.GridStepM);
        float snappedYaw = SnapYawDeg(candidateYawDeg, options.SnapAngleStepDeg);

        if (options.SnapToRoadCurb && options.RoadSegments != null && options.RoadSegments.Count > 0)
        {
            var curb = SnapToNearestRoad(asset, new Vector3(xz.X, candidatePos.Y, xz.Y), options.RoadSegments, options.CurbSnapRangeM, options.CurbMarginM);
            if (curb.snapped)
            {
                xz = new Vector2(curb.snappedPos.X, curb.snappedPos.Z);
                snappedYaw = curb.snappedYawDeg;
            }
        }

        if (sampleHeight == null)
            return (false, new Vector3(xz.X, candidatePos.Y, xz.Y), snappedYaw, "NO TERRAIN SAMPLER");

        var (minH, centerH, maxH, maxSlopeDeg) = SampleFootprint(xz, asset.HalfExtents, snappedYaw, sampleHeight);
        float snappedY = centerH;

        switch (asset.Domain)
        {
            case PlacementDomain.Land:
                if (centerH < options.MinLandHeightM)
                    return (false, new Vector3(xz.X, centerH, xz.Y), snappedYaw, $"IN WATER ({centerH:0.0}m < {options.MinLandHeightM:0.0}m)");
                if (minH < 0.25f)
                    return (false, new Vector3(xz.X, centerH, xz.Y), snappedYaw, $"EXTENDS INTO WATER (min {minH:0.0}m)");
                if (!options.IgnoreTerrainSlope && maxSlopeDeg > asset.MaxSlopeDeg)
                    return (false, new Vector3(xz.X, centerH, xz.Y), snappedYaw, $"TOO STEEP ({maxSlopeDeg:0.#}° > {asset.MaxSlopeDeg:0.#}°)");
                snappedY = centerH;
                break;

            case PlacementDomain.Waterline:
                snappedY = 0f;
                if (minH > 0.75f)
                    return (false, new Vector3(xz.X, snappedY, xz.Y), snappedYaw, $"NOT AT SHORELINE (inland min {minH:0.0}m)");
                if (centerH > options.WaterlineMaxLandM)
                    return (false, new Vector3(xz.X, snappedY, xz.Y), snappedYaw, $"NOT AT SHORELINE (too high {centerH:0.0}m)");
                if (centerH < options.WaterlineMinDepthM && maxH < -4.0f)
                    return (false, new Vector3(xz.X, snappedY, xz.Y), snappedYaw, $"NOT AT SHORELINE (deep water {centerH:0.0}m)");
                if (!options.IgnoreTerrainSlope && maxSlopeDeg > asset.MaxSlopeDeg)
                    return (false, new Vector3(xz.X, snappedY, xz.Y), snappedYaw, $"CLIFF TOO STEEP ({maxSlopeDeg:0.#}° > {asset.MaxSlopeDeg:0.#}°)");
                break;

            case PlacementDomain.OpenWater:
                snappedY = 0f;
                if (centerH > options.OpenWaterMaxHeightM || maxH > -0.5f)
                    return (false, new Vector3(xz.X, snappedY, xz.Y), snappedYaw, $"TOO SHALLOW / ON LAND ({maxH:0.0}m)");
                break;

            case PlacementDomain.Any:
                snappedY = centerH >= 0f ? centerH : 0f;
                if (centerH >= options.MinLandHeightM && !options.IgnoreTerrainSlope && maxSlopeDeg > asset.MaxSlopeDeg)
                    return (false, new Vector3(xz.X, snappedY, xz.Y), snappedYaw, $"TOO STEEP ({maxSlopeDeg:0.#}° > {asset.MaxSlopeDeg:0.#}°)");
                break;
        }

        Vector3 snappedPos = new(xz.X, snappedY, xz.Y);

        if (existingBuildings != null)
        {
            for (int i = 0; i < existingBuildings.Count; i++)
            {
                var other = existingBuildings[i];
                if (other == null) continue;
                if (!string.IsNullOrEmpty(options.IgnoreBuildingId)
                    && string.Equals(other.Id, options.IgnoreBuildingId, StringComparison.OrdinalIgnoreCase))
                    continue;

                var otherEntry = IslandAssetCatalog.Resolve(other.AssetPath);
                if (CheckObbOverlap(
                    xz,
                    asset.HalfExtents,
                    snappedYaw,
                    new Vector2(other.Position.X, other.Position.Z),
                    otherEntry.HalfExtents,
                    other.YawDeg,
                    options.OverlapClearanceM))
                {
                    return (false, snappedPos, snappedYaw, $"OVERLAP ({otherEntry.Id})");
                }
            }
        }

        return (true, snappedPos, snappedYaw, "OK");
    }
}
