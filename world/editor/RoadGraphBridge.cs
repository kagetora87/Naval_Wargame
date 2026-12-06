using System;
using System.Collections.Generic;
using Godot;
using NavalWargame.Vehicles;
using NavalWargame.Vehicles.Eabo;
using NavalWargame.World.Theater;

namespace NavalWargame.World.Editor;

/// <summary>
/// Compiles player-built <see cref="NetworkKind.AsphaltRoad"/> and <see cref="NetworkKind.DirtRoad"/>
/// polylines into <see cref="Roads.List"/> so <see cref="RoadNavigator"/>, <see cref="GroundVehicleBase"/>,
/// <see cref="SupportResupplyVehicle"/>, <see cref="NmesisVehicle"/>, <see cref="GatorVehicle"/>, and
/// <see cref="TheaterSiteRegistry"/> drive and route smoothly along custom roads.
/// </summary>
public static class RoadGraphBridge
{
    public const float SampleSpacingM = 4.0f;

    /// <summary>
    /// Compiles road segments from <paramref name="layout"/> into <paramref name="terrain"/>'s
    /// <see cref="Roads"/> instance, invalidates <see cref="RoadNavigator"/> and
    /// <see cref="GroundVehicleBase"/> road caches, and refreshes <see cref="TheaterSiteRegistry"/> connectivity.
    /// </summary>
    public static int Rebuild(
        IslandLayoutDefinition layout,
        TerrainWorld terrain,
        bool? replaceProceduralRoads = null)
    {
        if (layout == null || terrain?.Roads == null) return 0;

        bool replace = replaceProceduralRoads ?? layout.ReplaceAllProceduralSites;
        Func<Vector2, float> heightAt = terrain.Gen != null ? terrain.HeightAt : TerrainWorld.SampleGroundHeight;

        int added = RebuildIntoRoads(layout.Networks, terrain.Roads, heightAt, replace);
        if (added > 0 || replace)
        {
            RoadNavigator.InvalidateCache();
            GroundVehicleBase.InvalidateRoadBoundsCache();
            TheaterSiteRegistry.Current?.RebuildRoadConnectivity(terrain.Roads);
        }
        return added;
    }

    /// <summary>
    /// Pure-C# bridge compiling <paramref name="networks"/> directly into a <see cref="Roads"/> container.
    /// Emits one <see cref="Roads.Road"/> per straight segment between junctions/corners so every
    /// corner and intersection is preserved as an exact <see cref="RoadNavigator"/> graph node.
    /// </summary>
    public static int RebuildIntoRoads(
        IReadOnlyList<NetworkPolylineSpec> networks,
        Roads targetRoads,
        Func<Vector2, float> sampleHeight,
        bool clearExisting = true)
    {
        if (targetRoads == null) return 0;

        var compiled = NetworkBuilder.CompileNetworks(networks, sampleHeight);
        if (clearExisting)
            targetRoads.List.Clear();

        int added = 0;
        for (int i = 0; i < compiled.RoadSegments.Count; i++)
        {
            var seg = compiled.RoadSegments[i];
            float len = seg.A.DistanceTo(seg.B);
            if (len < 1f) continue;

            float drivableHalfW = seg.Kind == NetworkKind.DirtRoad
                ? MathF.Max(seg.HalfWidth, 3.6f)
                : MathF.Max(seg.HalfWidth, 5.5f);
            var road = BuildRoadRibbon(seg.A, seg.B, drivableHalfW, seg.Kind, sampleHeight, i + 1);
            targetRoads.List.Add(road);
            added++;
        }

        RoadNavigator.InvalidateCache();
        GroundVehicleBase.InvalidateRoadBoundsCache();
        return added;
    }

    private static Roads.Road BuildRoadRibbon(
        Vector2 a,
        Vector2 b,
        float halfWidth,
        NetworkKind kind,
        Func<Vector2, float> sampleHeight,
        int index)
    {
        float len = a.DistanceTo(b);
        int steps = Math.Max(1, (int)MathF.Ceiling(len / SampleSpacingM));
        var pts = new List<Vector3>(steps + 1);

        for (int i = 0; i <= steps; i++)
        {
            float t = i / (float)steps;
            Vector2 p = a.Lerp(b, t);
            float y = sampleHeight != null ? sampleHeight(p) : 0f;
            pts.Add(new Vector3(p.X, y, p.Y));
        }

        return new Roads.Road
        {
            Kind = kind == NetworkKind.DirtRoad ? Roads.Kind.Track : Roads.Kind.Asphalt,
            HalfWidth = halfWidth > 0f ? halfWidth : SnapEngine.DefaultAsphaltRoadHalfWidthM,
            Length = len,
            Depth = 0,
            From = $"custom_road_{index}_a",
            To = $"custom_road_{index}_b",
            Points = pts,
        };
    }
}
