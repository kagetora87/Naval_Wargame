using System;
using System.Collections.Generic;
using Godot;
using NavalWargame.World;
using NavalWargame.World.Theater;

namespace NavalWargame.Vehicles.Eabo;

/// <summary>
/// Procedural island road-network navigator for <see cref="GroundVehicleBase"/> units
/// (<see cref="NmesisVehicle"/>, <see cref="JltvVehicle"/>). Caches the polyline graph from
/// <see cref="Roads"/> and routes vehicles between any two same-island <see cref="TheaterSite"/>
/// locations (missile pads, depots, piers, bases) at road speed, falling back to off-road driving
/// on flat terrain when no road reaches.
/// </summary>
public partial class RoadNavigator : Node
{
    public GroundVehicleBase Vehicle { get; set; }
    public TheaterSite TargetSite { get; private set; }
    public bool IsNavigating => Vehicle != null && IsInstanceValid(Vehicle) && Vehicle.DriveRoute.Count > Vehicle.RouteIndex;

    private static Roads _cachedRoads;
    private static int _cachedRoadCount = -1;
    private static readonly List<Vector3> _graphNodes = new();
    private static readonly List<List<int>> _graphAdj = new();

    public static RoadNavigator Find(GroundVehicleBase vehicle)
    {
        if (vehicle == null || !IsInstanceValid(vehicle)) return null;
        int n = vehicle.GetChildCount();
        for (int i = 0; i < n; i++)
            if (vehicle.GetChild(i) is RoadNavigator nav) return nav;
        return null;
    }

    public static RoadNavigator For(GroundVehicleBase vehicle)
    {
        if (vehicle == null || !IsInstanceValid(vehicle)) return null;
        if (Find(vehicle) is { } existing) return existing;
        var nav = new RoadNavigator { Name = "RoadNavigator", Vehicle = vehicle };
        vehicle.AddChild(nav);
        return nav;
    }

    public override void _Ready()
    {
        Vehicle ??= GetParent() as GroundVehicleBase;
    }

    public static void InvalidateCache()
    {
        _cachedRoads = null;
        _cachedRoadCount = -1;
        _graphNodes.Clear();
        _graphAdj.Clear();
        GroundVehicleBase.InvalidateRoadBoundsCache();
    }

    public bool HasArrivedAt(TheaterSite site, float? radiusOverrideM = null)
    {
        if (Vehicle == null || !IsInstanceValid(Vehicle) || site == null) return false;
        float rad = radiusOverrideM ?? EaboRules.Load().SiteArrivalRadiusM;
        return site.DistanceToSite(Vehicle.GlobalPosition) <= rad;
    }

    /// <summary>Routes <see cref="Vehicle"/> along the procedural road graph to <paramref name="destSite"/>.</summary>
    public bool RouteToSite(TheaterSite destSite, float? finalHeadingDeg = null, Roads roads = null)
    {
        if (Vehicle == null || !IsInstanceValid(Vehicle) || Vehicle.Destroyed || destSite == null)
            return false;

        Vector3 destPos = ResolveLandPointForSite(destSite, roads);
        var path = PlanPath(Vehicle.GlobalPosition, destPos, roads);
        if (path == null || path.Count < 2)
            return false;

        TargetSite = destSite;
        return Vehicle.OrderFollowRoadPath(path, finalHeadingDeg);
    }

    /// <summary>Resolves a drivable land point (height &gt; 0.5 m) on or beside <paramref name="site"/>.</summary>
    public static Vector3 ResolveLandPointForSite(TheaterSite site, Roads roads = null)
    {
        if (site == null) return Vector3.Zero;
        float h = TerrainWorld.SampleGroundHeight(site.Pos);
        if (h > 0.6f)
        {
            float sy = GroundVehicleBase.SampleDriveSurfaceHeight(site.Pos, out _);
            return new Vector3(site.Pos.X, sy > -100f ? sy : h, site.Pos.Y);
        }

        // Coastal landings/piers may sit near water; snap to nearest road point on that island or inland dry ground.
        if (TryNearestRoadNode(new Vector3(site.Pos.X, 0f, site.Pos.Y), roads ?? TerrainWorld.Current?.Roads, 1000f, out int idx, out _))
            return _graphNodes[idx];

        for (float r = 20f; r <= 600f; r += 20f)
        {
            for (int k = 0; k < 24; k++)
            {
                Vector2 p = site.Pos + Vector2.FromAngle(k * MathF.Tau / 24f) * r;
                float gh = TerrainWorld.SampleGroundHeight(p);
                if (gh > 1.2f) return new Vector3(p.X, gh, p.Y);
            }
        }
        return site.WorldPos;
    }

    /// <summary>Plans a road-following path between two <see cref="TheaterSite"/>s on the same island.</summary>
    public static List<Vector3> PlanSiteToSite(TheaterSite from, TheaterSite to, Roads roads = null)
    {
        if (from == null || to == null || from.Landmass != to.Landmass) return null;
        return PlanPath(ResolveLandPointForSite(from, roads), ResolveLandPointForSite(to, roads), roads);
    }

    /// <summary>
    /// Plans an A* path along <see cref="Roads.List"/> from <paramref name="startWorld"/> to
    /// <paramref name="destWorld"/>, with smooth land entry/exit legs and off-road fallback on flat terrain.
    /// </summary>
    public static List<Vector3> PlanPath(Vector3 startWorld, Vector3 destWorld, Roads roads = null)
    {
        roads ??= TerrainWorld.Current?.Roads;
        float directDist = new Vector2(destWorld.X - startWorld.X, destWorld.Z - startWorld.Z).Length();
        if (directDist < 4f)
            return new List<Vector3> { startWorld, destWorld };

        EnsureGraph(roads);

        if (_graphNodes.Count >= 2
            && TryNearestRoadNode(startWorld, roads, 1200f, out int startIdx, out _)
            && TryNearestRoadNode(destWorld, roads, 1200f, out int goalIdx, out _))
        {
            var roadLeg = AStar(startIdx, goalIdx);
            if (roadLeg != null && roadLeg.Count >= 1)
            {
                var full = new List<Vector3> { startWorld };
                AppendLandLeg(full, startWorld, roadLeg[0]);
                for (int i = 1; i < roadLeg.Count; i++)
                    full.Add(roadLeg[i]);
                AppendLandLeg(full, roadLeg[^1], destWorld);
                return full;
            }
        }

        // Off-road fallback on clear land
        if (IsFlatLandClear(startWorld, destWorld))
        {
            var pts = new List<Vector3> { startWorld };
            AppendLandLeg(pts, startWorld, destWorld);
            return pts;
        }
        return null;
    }

    private static void EnsureGraph(Roads roads)
    {
        if (roads == null || roads.List == null)
        {
            if (_graphNodes.Count > 0) InvalidateCache();
            return;
        }
        if (ReferenceEquals(roads, _cachedRoads) && roads.List.Count == _cachedRoadCount)
            return;

        _cachedRoads = roads;
        _cachedRoadCount = roads.List.Count;
        _graphNodes.Clear();
        _graphAdj.Clear();

        void AddEdge(int a, int b)
        {
            if (a == b) return;
            if (!_graphAdj[a].Contains(b)) _graphAdj[a].Add(b);
            if (!_graphAdj[b].Contains(a)) _graphAdj[b].Add(a);
        }

        var roadEndpoints = new List<int>();
        foreach (var r in roads.List)
        {
            if (r.Points == null || r.Points.Count < 2) continue;
            int prev = -1;
            int firstIdx = -1;
            for (int i = 0; i < r.Points.Count; i++)
            {
                if (i != 0 && i != r.Points.Count - 1 && i % 4 != 0) continue;
                int idx = _graphNodes.Count;
                _graphNodes.Add(r.Points[i]);
                _graphAdj.Add(new List<int>(4));
                if (firstIdx < 0) firstIdx = idx;
                if (prev >= 0) AddEdge(prev, idx);
                prev = idx;
            }
            if (firstIdx >= 0) roadEndpoints.Add(firstIdx);
            if (prev >= 0 && prev != firstIdx) roadEndpoints.Add(prev);
        }

        // Stitch T-junctions where a branch road endpoint meets a parent road or hub
        const float juncDistSq = 45f * 45f;
        for (int e = 0; e < roadEndpoints.Count; e++)
        {
            int ei = roadEndpoints[e];
            Vector3 pe = _graphNodes[ei];
            for (int j = 0; j < _graphNodes.Count; j++)
            {
                if (j == ei) continue;
                Vector3 d = _graphNodes[j] - pe;
                if (d.X * d.X + d.Z * d.Z <= juncDistSq)
                    AddEdge(ei, j);
            }
        }
    }

    private static bool TryNearestRoadNode(Vector3 worldPos, Roads roads, float maxDistM, out int bestIdx, out float bestDist)
    {
        EnsureGraph(roads);
        bestIdx = -1;
        float bestSq = maxDistM * maxDistM;
        for (int i = 0; i < _graphNodes.Count; i++)
        {
            float dx = _graphNodes[i].X - worldPos.X;
            float dz = _graphNodes[i].Z - worldPos.Z;
            float d2 = dx * dx + dz * dz;
            if (d2 < bestSq)
            {
                bestSq = d2;
                bestIdx = i;
            }
        }
        bestDist = bestIdx >= 0 ? Mathf.Sqrt(bestSq) : float.PositiveInfinity;
        return bestIdx >= 0;
    }

    private static List<Vector3> AStar(int startIdx, int goalIdx)
    {
        int n = _graphNodes.Count;
        if (startIdx == goalIdx) return new List<Vector3> { _graphNodes[startIdx] };

        var g = new float[n];
        var cameFrom = new int[n];
        var closed = new bool[n];
        Array.Fill(g, float.PositiveInfinity);
        Array.Fill(cameFrom, -1);
        g[startIdx] = 0f;

        var open = new PriorityQueue<int, float>();
        open.Enqueue(startIdx, _graphNodes[startIdx].DistanceTo(_graphNodes[goalIdx]));

        while (open.Count > 0)
        {
            int cur = open.Dequeue();
            if (cur == goalIdx) break;
            if (closed[cur]) continue;
            closed[cur] = true;
            foreach (int nb in _graphAdj[cur])
            {
                if (closed[nb]) continue;
                float ng = g[cur] + _graphNodes[cur].DistanceTo(_graphNodes[nb]);
                if (ng < g[nb])
                {
                    g[nb] = ng;
                    cameFrom[nb] = cur;
                    open.Enqueue(nb, ng + _graphNodes[nb].DistanceTo(_graphNodes[goalIdx]));
                }
            }
        }

        if (cameFrom[goalIdx] < 0) return null;
        var path = new List<Vector3>();
        for (int cur = goalIdx; cur >= 0; cur = cameFrom[cur])
            path.Add(_graphNodes[cur]);
        path.Reverse();
        return path;
    }

    private static void AppendLandLeg(List<Vector3> list, Vector3 a, Vector3 b)
    {
        float dist = new Vector2(b.X - a.X, b.Z - a.Z).Length();
        if (dist < 1.5f) return;
        int steps = Mathf.Clamp(Mathf.CeilToInt(dist / 16f), 1, 24);
        for (int i = 1; i <= steps; i++)
        {
            Vector3 p = a.Lerp(b, i / (float)steps);
            float sy = GroundVehicleBase.SampleDriveSurfaceHeight(new Vector2(p.X, p.Z), out _);
            list.Add(new Vector3(p.X, sy > -100f ? sy : p.Y, p.Z));
        }
    }

    private static bool IsFlatLandClear(Vector3 a, Vector3 b)
    {
        float dist = new Vector2(b.X - a.X, b.Z - a.Z).Length();
        int steps = Mathf.Clamp(Mathf.CeilToInt(dist / 15f), 2, 48);
        for (int i = 1; i <= steps; i++)
        {
            Vector3 p = a.Lerp(b, i / (float)steps);
            if (TerrainWorld.SampleGroundHeight(new Vector2(p.X, p.Z)) <= 0.35f)
                return false;
        }
        return true;
    }
}
