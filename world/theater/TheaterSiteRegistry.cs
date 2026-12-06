using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using NavalWargame.Ships;
using NavalWargame.Ships.Logistics;
using NavalWargame.Weapons;

namespace NavalWargame.World.Theater;

/// <summary>
/// Live theater registry wrapping procedural <see cref="TerrainGenerator.Site"/> locations into
/// operational <see cref="TheaterSite"/> Centers of Gravity (COGs) with blast attrition,
/// road-network depot throughput linkage, docking lookup, and shipyard repair slots.
/// </summary>
public partial class TheaterSiteRegistry : Node
{
    public static TheaterSiteRegistry Current { get; private set; }

    static TheaterSiteRegistry() => Blasts.Occurred += OnBlastOccurred;

    public readonly List<TheaterSite> Sites = new();
    private readonly Dictionary<string, TheaterSite> _byName = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<TheaterSite, HashSet<int>> _siteRoadComponents = new();
    private readonly Dictionary<TheaterSite, List<Ship>> _repairSlots = new();
    private readonly HashSet<TheaterSite> _customSites = new();
    private bool _hasRoadGraph;
    private TerrainWorld _boundTerrain;

    public override void _EnterTree() => Current = this;

    public override void _ExitTree()
    {
        if (Current == this) Current = null;
        _boundTerrain = null;
    }

    public static void Clear()
    {
        Current?._repairSlots.Clear();
        Current = null;
    }

    public static void ClearIfBound(TerrainWorld terrain)
    {
        if (Current != null && Current._boundTerrain == terrain)
            Current = null;
    }

    /// <summary>Populates (or replaces) the active <see cref="TheaterSiteRegistry"/> for <paramref name="terrain"/>.</summary>
    public static TheaterSiteRegistry EnsureFor(TerrainWorld terrain)
    {
        if (terrain?.Gen == null) return null;
        var reg = terrain.GetNodeOrNull<TheaterSiteRegistry>("TheaterSiteRegistry");
        if (reg == null)
        {
            reg = new TheaterSiteRegistry { Name = "TheaterSiteRegistry" };
            terrain.AddChild(reg);
        }
        reg._boundTerrain = terrain;
        reg.Initialize(terrain.Gen, terrain.Roads, terrain.HeightAt);
        Current = reg;
        return reg;
    }

    /// <summary>Standalone builder for pure-math tests or custom scenarios without a full <see cref="TerrainWorld"/>.</summary>
    public static TheaterSiteRegistry Build(
        TerrainGenerator gen,
        Roads roads = null,
        Func<Vector2, float> heightAt = null,
        LogisticsRules rules = null)
    {
        var reg = new TheaterSiteRegistry();
        reg.Initialize(gen, roads, heightAt, rules);
        Current = reg;
        return reg;
    }

    public void Initialize(
        TerrainGenerator gen,
        Roads roads = null,
        Func<Vector2, float> heightAt = null,
        LogisticsRules rules = null)
    {
        Sites.Clear();
        _byName.Clear();
        _siteRoadComponents.Clear();
        _repairSlots.Clear();
        _customSites.Clear();
        _hasRoadGraph = false;

        if (gen == null) return;
        rules ??= LogisticsRules.Load();

        foreach (var s in gen.Sites)
        {
            if (!IsOperationalKind(s.Kind)) continue;
            var ts = TheaterSite.FromProceduralSite(s, heightAt, rules);
            AddSite(ts);
        }

        if (roads != null && roads.List.Count > 0)
            BuildRoadConnectivity(roads);
    }

    public void AddSite(TheaterSite site)
    {
        if (site == null) return;
        Sites.Add(site);
        if (!string.IsNullOrEmpty(site.Name))
            _byName[site.Name] = site;
    }

    public void AddCustomSite(TheaterSite site)
    {
        if (site == null) return;
        _customSites.Add(site);
        AddSite(site);
    }

    public bool IsCustomSite(TheaterSite site) => site != null && _customSites.Contains(site);

    public void ClearAllSites()
    {
        Sites.Clear();
        _byName.Clear();
        _siteRoadComponents.Clear();
        _repairSlots.Clear();
        _customSites.Clear();
        _hasRoadGraph = false;
    }

    public void RemoveSitesWhere(Predicate<TheaterSite> match)
    {
        if (match == null) return;
        for (int i = Sites.Count - 1; i >= 0; i--)
        {
            var s = Sites[i];
            if (!match(s)) continue;
            Sites.RemoveAt(i);
            if (!string.IsNullOrEmpty(s.Name) && _byName.TryGetValue(s.Name, out var mapped) && mapped == s)
                _byName.Remove(s.Name);
            _siteRoadComponents.Remove(s);
            _repairSlots.Remove(s);
            _customSites.Remove(s);
        }
    }

    public TheaterSite Find(string name)
    {
        if (string.IsNullOrEmpty(name)) return null;
        if (_byName.TryGetValue(name, out var site)) return site;
        foreach (var s in Sites)
            if (string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase))
                return s;
        return null;
    }

    public TheaterSite NearestDock(Vector3 worldPos, int side, float maxRadiusM, bool shipyardOnly = false)
    {
        TheaterSite best = null;
        float bestDist = maxRadiusM;
        foreach (var s in Sites)
        {
            if (shipyardOnly && s.Kind != TerrainGenerator.SiteKind.Shipyard) continue;
            if (!shipyardOnly && s.Kind is not (TerrainGenerator.SiteKind.Pier or TerrainGenerator.SiteKind.Shipyard)) continue;
            if (!s.IsFriendlyTo(side) || !s.IsOperational) continue;
            float d = s.DistanceToDock(worldPos);
            if (d <= bestDist)
            {
                bestDist = d;
                best = s;
            }
        }
        return best;
    }

    /// <summary>True when <paramref name="target"/> aims near a friendly operational Pier/Shipyard/Harbour berth.</summary>
    public bool IsDockApproach(Ship ship, Vector3? target)
    {
        if (ship == null || target is not Vector3 t) return false;
        float radius = Mathf.Max(LogisticsRules.Load().PierDockRadiusM, 500f);
        foreach (var s in Sites)
        {
            if (s.Kind is not (TerrainGenerator.SiteKind.Pier or TerrainGenerator.SiteKind.Shipyard or TerrainGenerator.SiteKind.Harbour))
                continue;
            bool allowed = s.IsFriendlyTo(ship.Side) || (ship is LandingCraft && s.Side < 0);
            if (!allowed) continue;
            if (s.DistanceToDock(t) <= radius || s.DistanceToDock(ship.GlobalPosition) <= radius)
                return true;
        }
        return false;
    }

    /// <summary>Returns true when <paramref name="a"/> and <paramref name="b"/> lie on the same island road component.</summary>
    public bool AreRoadConnected(TheaterSite a, TheaterSite b)
    {
        if (a == null || b == null) return false;
        if (a == b) return true;
        if (a.Landmass != b.Landmass) return false;
        if (!_hasRoadGraph) return true;
        if (!_siteRoadComponents.TryGetValue(a, out var ca) || !_siteRoadComponents.TryGetValue(b, out var cb))
            return false;
        foreach (int comp in ca)
            if (cb.Contains(comp)) return true;
        return false;
    }

    /// <summary>All <see cref="TerrainGenerator.SiteKind.Depot"/> sites feeding <paramref name="site"/> via the island road graph.</summary>
    public List<TheaterSite> ConnectedDepots(TheaterSite site)
    {
        var result = new List<TheaterSite>();
        if (site == null) return result;
        foreach (var s in Sites)
        {
            if (s.Kind != TerrainGenerator.SiteKind.Depot) continue;
            if (AreRoadConnected(s, site)) result.Add(s);
        }
        return result;
    }

    /// <summary>
    /// Computes reload/repair throughput multiplier (0..1) for <paramref name="site"/>, accounting for
    /// site readiness and any road-connected same-island <see cref="TerrainGenerator.SiteKind.Depot"/>
    /// penalty (<see cref="LogisticsRules.DepotLossPenalty"/>).
    /// </summary>
    public float ReloadThroughputFor(TheaterSite site, LogisticsRules rules = null)
    {
        if (site == null || !site.IsOperational) return 0f;
        rules ??= LogisticsRules.Load();
        float siteOp = site.Operational01;

        if (site.Kind is not (TerrainGenerator.SiteKind.Pier or TerrainGenerator.SiteKind.Shipyard or TerrainGenerator.SiteKind.Missile or TerrainGenerator.SiteKind.Harbour or TerrainGenerator.SiteKind.Base))
            return siteOp;

        var depots = ConnectedDepots(site);
        if (depots.Count == 0) return siteOp;

        float bestDepotFactor = 0f;
        float damagedFloor = Mathf.Clamp(1f - rules.DepotLossPenalty, 0.05f, 1f);
        foreach (var d in depots)
        {
            float factor = !d.IsOperational
                ? damagedFloor
                : Mathf.Lerp(damagedFloor, 1f, d.Operational01);
            if (factor > bestDepotFactor) bestDepotFactor = factor;
        }
        return siteOp * bestDepotFactor;
    }

    /// <summary>Static convenience wrapper reading from <see cref="Current"/>.</summary>
    public static float ThroughputFor(TheaterSite site, LogisticsRules rules = null) =>
        Current != null ? Current.ReloadThroughputFor(site, rules) : (site != null && site.IsOperational ? site.Operational01 : 0f);

    public bool TryClaimRepairSlot(TheaterSite shipyard, Ship ship)
    {
        if (shipyard == null || ship == null || shipyard.Kind != TerrainGenerator.SiteKind.Shipyard) return false;
        if (!shipyard.IsOperational || shipyard.RepairCapacity <= 0) return false;
        if (!_repairSlots.TryGetValue(shipyard, out var list))
            _repairSlots[shipyard] = list = new List<Ship>();

        // Prune invalid, sunk, or departed ships from the slot table
        float maxDist = LogisticsRules.Load().PierDockRadiusM * 1.25f;
        for (int i = list.Count - 1; i >= 0; i--)
        {
            var occupant = list[i];
            if (occupant == null || !IsInstanceValid(occupant) || occupant.Sunk
                || shipyard.DistanceToDock(occupant.GlobalPosition) > maxDist)
                list.RemoveAt(i);
        }

        if (list.Contains(ship)) return true;
        if (list.Count >= shipyard.RepairCapacity) return false;
        list.Add(ship);
        return true;
    }

    public void ReleaseRepairSlot(Ship ship)
    {
        if (ship == null) return;
        foreach (var list in _repairSlots.Values)
            list.Remove(ship);
    }

    public int ActiveRepairCount(TheaterSite shipyard) =>
        shipyard != null && _repairSlots.TryGetValue(shipyard, out var list) ? list.Count : 0;

    public void HandleBlast(Blasts.Blast b)
    {
        var rules = LogisticsRules.Load();
        float units = b.Warhead != null ? b.Warhead.ExplosionUnits : b.Size;
        if (units <= 0f) return;
        foreach (var s in Sites)
            s.ApplyBlast(b.At, units, rules);
    }

    private static void OnBlastOccurred(Blasts.Blast b) => Current?.HandleBlast(b);

    private static bool IsOperationalKind(TerrainGenerator.SiteKind kind) => kind is
        TerrainGenerator.SiteKind.Base or
        TerrainGenerator.SiteKind.Harbour or
        TerrainGenerator.SiteKind.Depot or
        TerrainGenerator.SiteKind.Shipyard or
        TerrainGenerator.SiteKind.Pier or
        TerrainGenerator.SiteKind.Radar or
        TerrainGenerator.SiteKind.Missile;

    /// <summary>Rebuilds island road connectivity from updated <see cref="Roads"/> (e.g. player-built road networks).</summary>
    public void RebuildRoadConnectivity(Roads roads)
    {
        _siteRoadComponents.Clear();
        _hasRoadGraph = false;
        if (roads != null && roads.List.Count > 0)
            BuildRoadConnectivity(roads);
    }

    private void BuildRoadConnectivity(Roads roads)
    {
        int n = roads.List.Count;
        if (n == 0) return;
        _hasRoadGraph = true;

        var parent = new int[n];
        for (int i = 0; i < n; i++) parent[i] = i;

        int FindRoot(int x)
        {
            while (parent[x] != x)
            {
                parent[x] = parent[parent[x]];
                x = parent[x];
            }
            return x;
        }

        void Union(int a, int b)
        {
            int ra = FindRoot(a), rb = FindRoot(b);
            if (ra != rb) parent[ra] = rb;
        }

        const float JunctionDistSq = 95f * 95f;
        for (int i = 0; i < n; i++)
        {
            var ri = roads.List[i];
            if (ri.Points.Count == 0) continue;
            Vector2 i0 = new(ri.Points[0].X, ri.Points[0].Z);
            Vector2 i1 = new(ri.Points[^1].X, ri.Points[^1].Z);

            for (int j = i + 1; j < n; j++)
            {
                var rj = roads.List[j];
                if (rj.Points.Count == 0) continue;
                Vector2 j0 = new(rj.Points[0].X, rj.Points[0].Z);
                Vector2 j1 = new(rj.Points[^1].X, rj.Points[^1].Z);

                if (EndpointNearRoad(i0, rj, JunctionDistSq) || EndpointNearRoad(i1, rj, JunctionDistSq)
                    || EndpointNearRoad(j0, ri, JunctionDistSq) || EndpointNearRoad(j1, ri, JunctionDistSq))
                {
                    Union(i, j);
                }
            }
        }

        const float SiteSnapDistSq = 950f * 950f;
        foreach (var site in Sites)
        {
            var comps = new HashSet<int>();
            for (int i = 0; i < n; i++)
            {
                var r = roads.List[i];
                if (r.Points.Count == 0) continue;
                if (EndpointNearRoad(site.Pos, r, SiteSnapDistSq))
                    comps.Add(FindRoot(i));
            }
            if (comps.Count > 0)
                _siteRoadComponents[site] = comps;
        }
    }

    private static bool EndpointNearRoad(Vector2 p, Roads.Road r, float maxDistSq)
    {
        int count = r.Points.Count;
        int stride = count > 24 ? 3 : 1;
        for (int k = 0; k < count; k += stride)
        {
            var pt = r.Points[k];
            float dx = pt.X - p.X, dz = pt.Z - p.Y;
            if (dx * dx + dz * dz <= maxDistSq) return true;
        }
        var last = r.Points[^1];
        float ldx = last.X - p.X, ldz = last.Z - p.Y;
        return ldx * ldx + ldz * ldz <= maxDistSq;
    }
}
