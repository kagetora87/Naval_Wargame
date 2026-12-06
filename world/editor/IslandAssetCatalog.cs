using System;
using System.Collections.Generic;
using Godot;

namespace NavalWargame.World.Editor;

/// <summary>Terrain/ocean placement domain enforced by <see cref="SnapEngine"/>.</summary>
public enum PlacementDomain
{
    Land,
    Waterline,
    OpenWater,
    Any,
}

/// <summary>Tactical Center-of-Gravity / infrastructure role bound into <see cref="Theater.TheaterSiteRegistry"/>.</summary>
public enum SiteRole
{
    Prop = 0,
    Base,
    Airfield,
    Radar,
    Depot,
    Pier,
    Shipyard,
    Missile,
    Civilian,
}

/// <summary>
/// Master catalog of every modular building, road, power, perimeter, pier, airfield, shipyard,
/// civilian, GSE, container, and maritime <c>.gltf</c> asset under <c>assets/buildings/</c> and
/// <c>assets/props/</c>, providing footprints, placement domains, slope limits, pad flattening
/// defaults, and tactical <see cref="SiteRole"/> bindings.
/// </summary>
public static class IslandAssetCatalog
{
    public sealed class Entry
    {
        public string Id { get; init; } = "";
        public string DisplayName { get; init; } = "";
        public string AssetPath { get; init; } = "";
        public string Category { get; init; } = "";
        public Vector2 FootprintSize { get; init; }
        public Vector2 HalfExtents => FootprintSize * 0.5f;
        public float SkirtDepthM { get; init; } = 0.6f;
        public PlacementDomain Domain { get; init; } = PlacementDomain.Land;
        public float MaxSlopeDeg { get; init; } = 14f;
        public bool AutoFlattenPad { get; init; } = true;
        public SiteRole DefaultSiteRole { get; init; } = SiteRole.Prop;
        public Color? DefaultBeaconColor { get; init; }
        public float VisibilityRangeEndM { get; init; }
    }

    private const string Bld = "res://assets/buildings";
    private const string Prp = "res://assets/props";

    private static readonly Entry[] _entries = BuildEntries();
    private static readonly Dictionary<string, Entry> _byKey = BuildLookup(_entries);

    public static IReadOnlyList<Entry> All => _entries;

    public static bool TryGet(string assetPathOrId, out Entry entry)
    {
        entry = null;
        if (string.IsNullOrWhiteSpace(assetPathOrId)) return false;
        string key = NormalizeKey(assetPathOrId);
        if (_byKey.TryGetValue(key, out entry)) return true;

        string stem = System.IO.Path.GetFileNameWithoutExtension(key);
        return !string.IsNullOrEmpty(stem) && _byKey.TryGetValue(stem, out entry);
    }

    /// <summary>
    /// Resolves a catalog entry by full <c>res://</c> path, relative path, or short asset ID,
    /// returning a safe fallback descriptor for unrecognized custom <c>.gltf</c> paths.
    /// </summary>
    public static Entry Resolve(string assetPathOrId)
    {
        if (TryGet(assetPathOrId, out var found))
            return found;

        string normalized = NormalizePath(assetPathOrId);
        string stem = System.IO.Path.GetFileNameWithoutExtension(normalized);
        return new Entry
        {
            Id = string.IsNullOrEmpty(stem) ? "custom_asset" : stem,
            DisplayName = string.IsNullOrEmpty(stem) ? "Custom Asset" : stem.Replace('_', ' '),
            AssetPath = normalized,
            Category = "custom",
            FootprintSize = new Vector2(16f, 16f),
            SkirtDepthM = 0.6f,
            Domain = PlacementDomain.Land,
            MaxSlopeDeg = 14f,
            AutoFlattenPad = true,
            DefaultSiteRole = SiteRole.Prop,
        };
    }

    public static IReadOnlyList<Entry> ByRole(SiteRole role)
    {
        var list = new List<Entry>();
        foreach (var e in _entries)
            if (e.DefaultSiteRole == role) list.Add(e);
        return list;
    }

    public static IReadOnlyList<Entry> ByDomain(PlacementDomain domain)
    {
        var list = new List<Entry>();
        foreach (var e in _entries)
            if (e.Domain == domain) list.Add(e);
        return list;
    }

    public static TerrainGenerator.SiteKind? ToSiteKind(SiteRole role) => role switch
    {
        SiteRole.Base => TerrainGenerator.SiteKind.Base,
        SiteRole.Airfield => TerrainGenerator.SiteKind.Base,
        SiteRole.Radar => TerrainGenerator.SiteKind.Radar,
        SiteRole.Depot => TerrainGenerator.SiteKind.Depot,
        SiteRole.Pier => TerrainGenerator.SiteKind.Pier,
        SiteRole.Shipyard => TerrainGenerator.SiteKind.Shipyard,
        SiteRole.Missile => TerrainGenerator.SiteKind.Missile,
        _ => null,
    };

    private static string NormalizePath(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "";
        string p = raw.Trim().Replace('\\', '/');
        if (p.StartsWith("res://", StringComparison.OrdinalIgnoreCase)) return p;
        if (p.StartsWith("assets/", StringComparison.OrdinalIgnoreCase)) return "res://" + p;
        return $"{Bld}/{p.TrimStart('/')}";
    }

    private static string NormalizeKey(string raw) => raw.Trim().Replace('\\', '/').ToLowerInvariant();

    private static Dictionary<string, Entry> BuildLookup(Entry[] entries)
    {
        var map = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
        foreach (var e in entries)
        {
            string full = NormalizeKey(e.AssetPath);
            map[full] = e;
            if (full.StartsWith("res://assets/buildings/", StringComparison.Ordinal))
                map[full["res://assets/buildings/".Length..]] = e;
            else if (full.StartsWith("res://assets/props/", StringComparison.Ordinal))
                map[full["res://assets/props/".Length..]] = e;
            if (full.StartsWith("res://", StringComparison.Ordinal))
                map[full["res://".Length..]] = e;
            map[e.Id.ToLowerInvariant()] = e;
        }
        return map;
    }

    private static Entry B(
        string relPath,
        string displayName,
        float sizeX,
        float sizeZ,
        PlacementDomain domain = PlacementDomain.Land,
        float maxSlopeDeg = 14f,
        bool autoFlattenPad = true,
        SiteRole role = SiteRole.Prop,
        float skirtDepthM = 0.6f,
        Color? beaconColor = null,
        float visEndM = 0f,
        bool isProp = false)
    {
        string prefix = isProp ? Prp : Bld;
        string path = $"{prefix}/{relPath}";
        string id = System.IO.Path.GetFileNameWithoutExtension(relPath);
        int slash = relPath.IndexOf('/');
        string cat = slash > 0 ? relPath[..slash] : (isProp ? "props" : "buildings");
        return new Entry
        {
            Id = id,
            DisplayName = displayName,
            AssetPath = path,
            Category = cat,
            FootprintSize = new Vector2(sizeX, sizeZ),
            SkirtDepthM = skirtDepthM,
            Domain = domain,
            MaxSlopeDeg = maxSlopeDeg,
            AutoFlattenPad = autoFlattenPad,
            DefaultSiteRole = role,
            DefaultBeaconColor = beaconColor,
            VisibilityRangeEndM = visEndM,
        };
    }

    private static Entry[] BuildEntries() => new[]
    {
        // --- Airfield (5) ---
        B("airfield/apron_pad.gltf", "Concrete Apron Pad", 64.8f, 44.8f, PlacementDomain.Land, 5f, true, SiteRole.Airfield, 1.0f),
        B("airfield/runway_mid.gltf", "Runway Mid Segment", 58.8f, 64.8f, PlacementDomain.Land, 5f, true, SiteRole.Airfield, 1.0f),
        B("airfield/runway_threshold.gltf", "Runway Threshold", 58.8f, 64.8f, PlacementDomain.Land, 5f, true, SiteRole.Airfield, 1.0f),
        B("airfield/taxiway_straight.gltf", "Taxiway Straight", 26.8f, 44.8f, PlacementDomain.Land, 5f, true, SiteRole.Airfield, 1.0f),
        B("airfield/taxiway_turn.gltf", "Taxiway 90° Turn", 26.8f, 44.8f, PlacementDomain.Land, 5f, true, SiteRole.Airfield, 1.0f),

        // --- Munitions Igloo (1) ---
        B("ammo_igloo/ammo_igloo.gltf", "Earth-Covered Ammo Igloo", 24.4f, 35.5f, PlacementDomain.Land, 14f, true, SiteRole.Depot, 0.8f),

        // --- ATC Towers (2) ---
        B("atc/atc_tower_compact.gltf", "Compact ATC Tower", 14.5f, 14.5f, PlacementDomain.Land, 14f, true, SiteRole.Airfield, 0.8f, new Color(1.0f, 0.25f, 0.15f)),
        B("atc/atc_tower_main.gltf", "Main Airbase ATC Tower", 27.5f, 23.1f, PlacementDomain.Land, 14f, true, SiteRole.Airfield, 0.8f, new Color(1.0f, 0.25f, 0.15f)),

        // --- Civilian Coastal (4) ---
        B("civilian/coastal_house_med.gltf", "Coastal House (2-Story)", 12.4f, 9.2f, PlacementDomain.Land, 14f, true, SiteRole.Civilian, 0.6f, visEndM: 4000f),
        B("civilian/coastal_house_small.gltf", "Coastal House (1-Story)", 10.3f, 8.4f, PlacementDomain.Land, 14f, true, SiteRole.Civilian, 0.6f, visEndM: 4000f),
        B("civilian/fishing_jetty_wood.gltf", "Wooden Fishing Jetty", 4.5f, 20.0f, PlacementDomain.Waterline, 45f, false, SiteRole.Civilian, 0f),
        B("civilian/harbor_tug_small.gltf", "Harbor Tugboat", 5.1f, 15.9f, PlacementDomain.OpenWater, 45f, false, SiteRole.Civilian, 0f, visEndM: 4500f),

        // --- Comms & SATCOM (2) ---
        B("comms/comms_mast_lattice.gltf", "Lattice Comms Mast", 7.6f, 8.2f, PlacementDomain.Land, 14f, true, SiteRole.Base, 0.5f, new Color(1.0f, 0.25f, 0.15f)),
        B("comms/satcom_terminal_iso.gltf", "ISO SATCOM Terminal", 10.8f, 7.8f, PlacementDomain.Land, 14f, true, SiteRole.Base, 0.5f),

        // --- Port Cranes (2) ---
        B("cranes/crane_sts_blue.gltf", "STS Gantry Crane (Blue)", 26.0f, 26.0f, PlacementDomain.Any, 14f, false, SiteRole.Pier, 0f),
        B("cranes/crane_sts_orange.gltf", "STS Gantry Crane (Orange)", 26.0f, 26.0f, PlacementDomain.Any, 14f, false, SiteRole.Pier, 0f),

        // --- Hangars (3) ---
        B("hangars/hangar_large.gltf", "Large 3-Bay Hangar", 85.0f, 43.0f, PlacementDomain.Land, 14f, true, SiteRole.Airfield, 0.8f),
        B("hangars/hangar_medium.gltf", "Medium 2-Bay Hangar", 59.7f, 37.0f, PlacementDomain.Land, 14f, true, SiteRole.Airfield, 0.8f),
        B("hangars/hangar_small.gltf", "Small 1-Bay Hangar", 33.4f, 35.0f, PlacementDomain.Land, 14f, true, SiteRole.Airfield, 0.8f),

        // --- Helipad (1) ---
        B("helipad/helipad_concrete.gltf", "Concrete Military Helipad", 31.6f, 31.6f, PlacementDomain.Land, 5f, true, SiteRole.Airfield, 1.4f),

        // --- Command HQ (1) ---
        B("hq/military_hq.gltf", "Military Command HQ", 62.0f, 42.4f, PlacementDomain.Land, 14f, true, SiteRole.Base, 0.8f),

        // --- Perimeter & EABO Fortifications (5) ---
        B("perimeter/checkpoint_gate.gltf", "Security Checkpoint Gate", 17.4f, 20.0f, PlacementDomain.Land, 14f, true, SiteRole.Base, 0.45f),
        B("perimeter/fence_corner_90.gltf", "Security Fence 90° Corner", 5.5f, 5.4f, PlacementDomain.Land, 18f, false, SiteRole.Prop, 0.4f, visEndM: 1600f),
        B("perimeter/fence_straight_20m.gltf", "Security Fence 20 m", 20.0f, 1.5f, PlacementDomain.Land, 18f, false, SiteRole.Prop, 0.4f, visEndM: 1600f),
        B("perimeter/guard_tower.gltf", "Perimeter Guard Tower", 5.9f, 5.4f, PlacementDomain.Land, 14f, true, SiteRole.Base, 0.5f),
        B("perimeter/revetment_u_vehicle.gltf", "EABO U-Shaped Revetment", 23.9f, 26.2f, PlacementDomain.Land, 14f, true, SiteRole.Missile, 0.54f),

        // --- Piers & Quay Walls (4) ---
        B("pier/pier_endcap.gltf", "Concrete Pier Endcap", 29.5f, 20.9f, PlacementDomain.Waterline, 45f, false, SiteRole.Pier, 0f),
        B("pier/pier_straight.gltf", "Concrete Pier 40 m", 29.5f, 40.0f, PlacementDomain.Waterline, 45f, false, SiteRole.Pier, 0f),
        B("pier/quay_wall_corner.gltf", "Quay Wall 90° Corner", 16.7f, 16.7f, PlacementDomain.Waterline, 45f, false, SiteRole.Pier, 0f),
        B("pier/quay_wall_straight.gltf", "Quay Wall 40 m", 16.7f, 40.0f, PlacementDomain.Waterline, 45f, false, SiteRole.Pier, 0f),

        // --- Power Generation & Grid (6) ---
        B("power/diesel_generator_large.gltf", "Large Diesel Generator", 13.0f, 3.4f, PlacementDomain.Land, 14f, true, SiteRole.Base, 0.35f),
        B("power/diesel_generator_mobile.gltf", "Mobile Diesel Generator", 5.3f, 2.4f, PlacementDomain.Land, 14f, true, SiteRole.Base, 0.35f),
        B("power/power_line_span_40m.gltf", "Power Line Span 40 m", 8.4f, 40.0f, PlacementDomain.Any, 45f, false, SiteRole.Prop, 0f),
        B("power/power_pole_dist.gltf", "Distribution Power Pole", 3.1f, 3.2f, PlacementDomain.Land, 20f, false, SiteRole.Prop, 0.3f),
        B("power/power_substation_small.gltf", "Power Substation", 14.7f, 10.7f, PlacementDomain.Land, 14f, true, SiteRole.Base, 0.45f),
        B("power/power_tower_hv.gltf", "HV Transmission Pylon", 11.5f, 7.8f, PlacementDomain.Land, 20f, false, SiteRole.Prop, 0.4f),

        // --- Radomes (3) ---
        B("radomes/radome_bunker_cluster.gltf", "Coastal Radome Bunker Cluster", 30.0f, 22.1f, PlacementDomain.Land, 14f, true, SiteRole.Radar, 0.8f),
        B("radomes/radome_pedestal_med.gltf", "Medium Pedestal Radome", 11.6f, 11.6f, PlacementDomain.Land, 14f, true, SiteRole.Radar, 0.8f),
        B("radomes/radome_tower_tall.gltf", "Tall Surveillance Radome Tower", 13.6f, 13.6f, PlacementDomain.Land, 14f, true, SiteRole.Radar, 0.8f),

        // --- Barracks (3) ---
        B("residential/barracks_large.gltf", "Large HQ Barracks", 38.1f, 17.2f, PlacementDomain.Land, 14f, true, SiteRole.Base, 0.8f),
        B("residential/barracks_lshape.gltf", "L-Shape Barracks", 30.0f, 23.4f, PlacementDomain.Land, 14f, true, SiteRole.Base, 0.8f),
        B("residential/barracks_small.gltf", "Small Garrison Barracks", 20.0f, 13.0f, PlacementDomain.Land, 14f, true, SiteRole.Base, 0.8f),

        // --- Modular Asphalt & Dirt Roads (8) ---
        B("roads/asphalt/road_asphalt_curve_90.gltf", "Asphalt Road 90° Curve", 19.8f, 19.8f, PlacementDomain.Land, 14f, false, SiteRole.Prop, 0.6f),
        B("roads/asphalt/road_asphalt_junction_t.gltf", "Asphalt Road T-Junction", 14.5f, 20.0f, PlacementDomain.Land, 14f, false, SiteRole.Prop, 0.6f),
        B("roads/asphalt/road_asphalt_junction_x.gltf", "Asphalt Road X-Junction", 20.0f, 20.0f, PlacementDomain.Land, 14f, false, SiteRole.Prop, 0.6f),
        B("roads/asphalt/road_asphalt_straight_20m.gltf", "Asphalt Road 20 m", 9.7f, 20.0f, PlacementDomain.Land, 14f, false, SiteRole.Prop, 0.6f),
        B("roads/dirt/road_asphalt_to_dirt_transition.gltf", "Asphalt-to-Dirt Transition", 9.7f, 12.0f, PlacementDomain.Land, 14f, false, SiteRole.Prop, 0.6f),
        B("roads/dirt/road_dirt_curve_90.gltf", "Dirt Road 90° Curve", 15.1f, 15.1f, PlacementDomain.Land, 16f, false, SiteRole.Prop, 0.5f),
        B("roads/dirt/road_dirt_junction_t.gltf", "Dirt Road T-Junction", 10.7f, 16.0f, PlacementDomain.Land, 16f, false, SiteRole.Prop, 0.5f),
        B("roads/dirt/road_dirt_straight_20m.gltf", "Dirt Road 20 m", 6.2f, 20.0f, PlacementDomain.Land, 16f, false, SiteRole.Prop, 0.5f),

        // --- Shipyard (3) ---
        B("shipyard/drydock_graving.gltf", "Graving Drydock", 48.0f, 152.0f, PlacementDomain.Waterline, 45f, false, SiteRole.Shipyard, 0f),
        B("shipyard/shipyard_gantry_shed.gltf", "Shipyard Gantry Shed", 27.2f, 57.0f, PlacementDomain.Land, 14f, true, SiteRole.Shipyard, 0.7f),
        B("shipyard/slipway_cradle.gltf", "Shipyard Slipway Cradle", 16.4f, 85.1f, PlacementDomain.Waterline, 45f, false, SiteRole.Shipyard, 0f),

        // --- Fuel & Bulk Silos (3) ---
        B("silos/silo_bulk_tall.gltf", "Tall Bulk Silos", 29.4f, 13.5f, PlacementDomain.Land, 14f, true, SiteRole.Depot, 0.8f),
        B("silos/silo_fuel_large.gltf", "Large Fuel Tank", 38.0f, 38.0f, PlacementDomain.Land, 14f, true, SiteRole.Depot, 0.8f),
        B("silos/silo_fuel_twin.gltf", "Twin Fuel Tanks", 29.0f, 18.1f, PlacementDomain.Land, 14f, true, SiteRole.Depot, 0.8f),

        // --- Warehouses (2) ---
        B("warehouses/warehouse_large.gltf", "Large Port Warehouse", 37.0f, 64.0f, PlacementDomain.Land, 14f, true, SiteRole.Depot, 1.1f),
        B("warehouses/warehouse_medium.gltf", "Medium Depot Warehouse", 27.0f, 44.0f, PlacementDomain.Land, 14f, true, SiteRole.Depot, 1.1f),

        // --- Props: 40-ft Containers (6) ---
        B("containers/container_blue.gltf", "40ft Container (Blue)", 2.54f, 12.3f, PlacementDomain.Any, 14f, false, SiteRole.Prop, 0f, visEndM: 2400f, isProp: true),
        B("containers/container_green.gltf", "40ft Container (Green)", 2.54f, 12.3f, PlacementDomain.Any, 14f, false, SiteRole.Prop, 0f, visEndM: 2400f, isProp: true),
        B("containers/container_navy.gltf", "40ft Container (Navy)", 2.54f, 12.3f, PlacementDomain.Any, 14f, false, SiteRole.Prop, 0f, visEndM: 2400f, isProp: true),
        B("containers/container_orange.gltf", "40ft Container (Orange)", 2.54f, 12.3f, PlacementDomain.Any, 14f, false, SiteRole.Prop, 0f, visEndM: 2400f, isProp: true),
        B("containers/container_red.gltf", "40ft Container (Red)", 2.54f, 12.3f, PlacementDomain.Any, 14f, false, SiteRole.Prop, 0f, visEndM: 2400f, isProp: true),
        B("containers/container_white.gltf", "40ft Container (White)", 2.54f, 12.3f, PlacementDomain.Any, 14f, false, SiteRole.Prop, 0f, visEndM: 2400f, isProp: true),

        // --- Props: Airfield GSE (3) ---
        B("gse/gpu_cart.gltf", "Mobile GPU Cart", 1.9f, 3.9f, PlacementDomain.Any, 14f, false, SiteRole.Prop, 0f, visEndM: 2200f, isProp: true),
        B("gse/ordnance_dolly.gltf", "Ordnance Dolly", 1.7f, 4.5f, PlacementDomain.Any, 14f, false, SiteRole.Prop, 0f, visEndM: 2200f, isProp: true),
        B("gse/tow_tractor.gltf", "Airfield Tow Tractor", 1.9f, 6.6f, PlacementDomain.Any, 14f, false, SiteRole.Prop, 0f, visEndM: 2200f, isProp: true),

        // --- Props: Maritime & Sea Surface (11) ---
        B("maritime/breakwater_endcap.gltf", "Breakwater Endcap", 17.7f, 17.6f, PlacementDomain.Waterline, 45f, false, SiteRole.Prop, 0f, new Color(1.0f, 0.22f, 0.15f), 8000f, isProp: true),
        B("maritime/breakwater_straight_20m.gltf", "Breakwater 20 m", 15.0f, 20.8f, PlacementDomain.Waterline, 45f, false, SiteRole.Prop, 0f, visEndM: 7500f, isProp: true),
        B("maritime/buoy_channel_green.gltf", "Channel Buoy (Green)", 2.3f, 2.3f, PlacementDomain.OpenWater, 45f, false, SiteRole.Prop, 0f, new Color(0.2f, 1.0f, 0.35f), 4800f, isProp: true),
        B("maritime/buoy_channel_red.gltf", "Channel Buoy (Red)", 2.3f, 2.3f, PlacementDomain.OpenWater, 45f, false, SiteRole.Prop, 0f, new Color(1.0f, 0.2f, 0.14f), 4800f, isProp: true),
        B("maritime/buoy_mcm_yellow.gltf", "MCM Q-Route Buoy (Yellow)", 2.3f, 2.3f, PlacementDomain.OpenWater, 45f, false, SiteRole.Prop, 0f, new Color(1.0f, 0.85f, 0.15f), 4800f, isProp: true),
        B("maritime/coastal_lighthouse.gltf", "Coastal Lighthouse", 18.8f, 18.8f, PlacementDomain.Land, 14f, true, SiteRole.Prop, 0.8f, new Color(1.0f, 0.92f, 0.65f), 12000f, isProp: true),
        B("maritime/fuel_barge_dumb.gltf", "Dumb Fuel Barge", 12.1f, 36.0f, PlacementDomain.OpenWater, 45f, false, SiteRole.Prop, 0f, new Color(1.0f, 0.7f, 0.2f), 4500f, isProp: true),
        B("maritime/life_raft_orange.gltf", "Inflatable Life Raft", 4.0f, 4.4f, PlacementDomain.OpenWater, 45f, false, SiteRole.Prop, 0f, visEndM: 3200f, isProp: true),
        B("maritime/mine_influence_bottom.gltf", "Bottom Influence Mine", 0.6f, 2.8f, PlacementDomain.OpenWater, 45f, false, SiteRole.Prop, 0f, visEndM: 1800f, isProp: true),
        B("maritime/mine_moored_horned.gltf", "Moored Horned Sea Mine", 1.4f, 1.4f, PlacementDomain.OpenWater, 45f, false, SiteRole.Prop, 0f, visEndM: 1800f, isProp: true),
        B("maritime/offshore_platform.gltf", "Offshore Jacket Platform", 49.6f, 41.2f, PlacementDomain.OpenWater, 45f, false, SiteRole.Prop, 0f, new Color(1.0f, 0.25f, 0.15f), 14000f, isProp: true),
    };
}
