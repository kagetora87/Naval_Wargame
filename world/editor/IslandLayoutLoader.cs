using System;
using System.Collections.Generic;
using Godot;
using NavalWargame.Aircraft.Airbase;
using NavalWargame.Crew;
using NavalWargame.Ships.Logistics;
using NavalWargame.World.Theater;

namespace NavalWargame.World.Editor;

/// <summary>Summary of sites, tactical controllers, and visual nodes instantiated by <see cref="IslandLayoutLoader"/>.</summary>
public sealed class LayoutApplyResult
{
    public IslandLayoutDefinition Layout { get; init; }
    public readonly List<TheaterSite> RegisteredSites = new();
    public readonly List<FixedRadarSite> SpawnedRadars = new();
    public readonly List<AirbaseController> SpawnedAirbases = new();
    public readonly List<Node3D> SpawnedVisuals = new();
    public readonly Dictionary<PlacedBuildingSpec, TheaterSite> BuildingSites = new();
}

/// <summary>
/// Loads and applies <see cref="IslandLayoutDefinition"/> JSON overrides on top of a seeded
/// <see cref="TerrainWorld"/>: grades pads non-destructively via <see cref="TerrainGrader"/>,
/// updates <see cref="TheaterSiteRegistry"/>, binds <see cref="FixedRadarSite"/> and
/// <see cref="AirbaseController"/> COGs, and instantiates <c>.gltf</c> infrastructure with
/// <see cref="SiteAssetHooks"/>.
/// </summary>
public static class IslandLayoutLoader
{
    public const string VisualsNodeName = "IslandLayoutVisuals";
    public const string ControllersNodeName = "IslandLayoutControllers";

    public static IslandLayoutDefinition LoadFromFile(string path) =>
        IslandLayoutDefinition.LoadFromFile(path);

    public static LayoutApplyResult LoadAndApply(
        string path,
        TerrainWorld terrain,
        Node parent = null,
        bool instantiateVisuals = true,
        bool bindControllers = true)
    {
        var layout = LoadFromFile(path);
        if (layout == null)
        {
            GD.PushError($"IslandLayoutLoader: failed to load layout JSON at '{path}'.");
            return null;
        }
        return ApplyLayout(layout, terrain, parent, instantiateVisuals, bindControllers);
    }

    public static LayoutApplyResult ApplyLayout(
        IslandLayoutDefinition layout,
        TerrainWorld terrain,
        Node parent = null,
        bool instantiateVisuals = true,
        bool bindControllers = true,
        bool skipTerrainRegrade = false)
    {
        if (layout == null) return null;
        layout.EnsureIds();

        var result = new LayoutApplyResult { Layout = layout };

        Func<Vector2, float> baseHeightAt = terrain?.Gen != null
            ? terrain.HeightAt
            : TerrainWorld.SampleGroundHeight;

        CompiledNetworkSet compiledNetworks = layout.Networks.Count > 0
            ? NetworkBuilder.CompileNetworks(layout.Networks, baseHeightAt)
            : null;

        if (terrain != null && !skipTerrainRegrade)
        {
            terrain.ActiveLayout = layout;
            terrain.HasInstantiatedLayoutVisuals = false;
            bool needTextures = terrain.Lod != null || terrain.Visible;

            var effectivePads = new List<PadGrade>(layout.PadGrades);
            if (compiledNetworks != null && compiledNetworks.GeneratedPads.Count > 0)
            {
                foreach (var gp in compiledNetworks.GeneratedPads)
                {
                    bool dup = false;
                    foreach (var existing in effectivePads)
                    {
                        if (existing != null && string.Equals(existing.Id, gp.Id, StringComparison.OrdinalIgnoreCase))
                        {
                            dup = true;
                            break;
                        }
                    }
                    if (!dup) effectivePads.Add(gp);
                }
            }

            if (layout.BlankOceanStart)
            {
                terrain.ApplyBlankOcean();
                if (effectivePads.Count > 0)
                {
                    foreach (var p in effectivePads)
                        TerrainGrader.ApplyPadToTerrainWorldIncremental(terrain, p);
                }
            }
            else
            {
                TerrainGrader.ApplyToTerrainWorld(
                    terrain,
                    effectivePads,
                    rebuildTextures: needTextures,
                    roadSegments: compiledNetworks?.RoadSegments);
            }

            terrain.ResetPaintLayers();
            if (layout.TerrainStrokes != null && layout.TerrainStrokes.Count > 0)
                TerrainBrushEngine.ReplayStrokes(terrain, layout.TerrainStrokes);
        }

        var reg = EnsureRegistry(terrain, parent);
        if (reg != null)
        {
            if (layout.ReplaceAllProceduralSites)
                reg.ClearAllSites();
            else
                reg.RemoveSitesWhere(s => reg.IsCustomSite(s) || layout.IsLandmassOverridden(s.Landmass));
        }

        Func<Vector2, float> heightAt = terrain?.Gen != null
            ? terrain.HeightAt
            : TerrainWorld.SampleGroundHeight;
        var rules = LogisticsRules.Load();

        var createdSites = new List<(TheaterSite Site, SiteRole Role, float PrimaryYawDeg)>();
        var airfieldSites = new List<(TheaterSite Site, float YawDeg)>();
        var roleCounters = new Dictionary<SiteRole, int>();

        for (int i = 0; i < layout.Buildings.Count; i++)
        {
            var b = layout.Buildings[i];
            if (b == null) continue;

            var entry = IslandAssetCatalog.Resolve(b.AssetPath);
            SiteRole role = b.EffectiveSiteRole(entry);
            TerrainGenerator.SiteKind? maybeKind = IslandAssetCatalog.ToSiteKind(role);
            if (!maybeKind.HasValue || reg == null) continue;

            TerrainGenerator.SiteKind kind = maybeKind.Value;
            Vector2 posXZ = new(b.Position.X, b.Position.Z);
            int landmass = b.Landmass >= 0 ? b.Landmass : InferLandmass(terrain, posXZ);
            float resolvedY = ResolveBuildingY(b, entry, heightAt);

            TheaterSite site = null;
            if (!string.IsNullOrWhiteSpace(b.SiteName))
                site = reg.Find(b.SiteName);

            if (site == null)
            {
                foreach (var existing in createdSites)
                {
                    if (existing.Site.Kind == kind
                        && existing.Site.Side == b.Side
                        && existing.Site.Pos.DistanceTo(posXZ) <= 120f)
                    {
                        site = existing.Site;
                        break;
                    }
                }
            }

            if (site == null)
            {
                string siteName = !string.IsNullOrWhiteSpace(b.SiteName)
                    ? b.SiteName
                    : MakeUniqueSiteName(reg, role, roleCounters);
                site = TheaterSite.CreateCustomSite(siteName, kind, b.Side, posXZ, landmass, heightAt, rules);
                if (entry.Domain == PlacementDomain.Land)
                    site.HeightY = MathF.Max(0f, resolvedY);
                reg.AddCustomSite(site);
                createdSites.Add((site, role, b.YawDeg));
                result.RegisteredSites.Add(site);
            }

            result.BuildingSites[b] = site;
            if (role == SiteRole.Airfield)
                airfieldSites.Add((site, b.YawDeg));
        }

        // Register operational sites for PierQuay and Runway networks when present
        if (compiledNetworks != null && reg != null)
        {
            foreach (var tile in compiledNetworks.Tiles)
            {
                if (tile.SiteRole == SiteRole.Prop) continue;
                TerrainGenerator.SiteKind? maybeKind = IslandAssetCatalog.ToSiteKind(tile.SiteRole);
                if (!maybeKind.HasValue) continue;
                Vector2 posXZ = new(tile.Position.X, tile.Position.Z);
                int landmass = InferLandmass(terrain, posXZ);

                TheaterSite site = !string.IsNullOrWhiteSpace(tile.SiteName) ? reg.Find(tile.SiteName) : null;
                if (site == null)
                {
                    foreach (var existing in createdSites)
                    {
                        if (existing.Site.Kind == maybeKind.Value
                            && existing.Site.Side == tile.Side
                            && existing.Site.Pos.DistanceTo(posXZ) <= 220f)
                        {
                            site = existing.Site;
                            break;
                        }
                    }
                }
                if (site == null)
                {
                    string siteName = !string.IsNullOrWhiteSpace(tile.SiteName)
                        ? tile.SiteName
                        : MakeUniqueSiteName(reg, tile.SiteRole, roleCounters);
                    site = TheaterSite.CreateCustomSite(siteName, maybeKind.Value, tile.Side, posXZ, landmass, heightAt, rules);
                    reg.AddCustomSite(site);
                    createdSites.Add((site, tile.SiteRole, tile.YawDeg));
                    result.RegisteredSites.Add(site);
                }
            }
        }

        // Rebuild live RoadNavigator graph if the layout defines hand-built road networks
        if (terrain != null && compiledNetworks != null && compiledNetworks.RoadSegments.Count > 0)
            RoadGraphBridge.Rebuild(layout, terrain);

        if (bindControllers && parent != null && GodotObject.IsInstanceValid(parent))
        {
            RemoveChildNamedSync(parent, ControllersNodeName);
            var ctrlRoot = new Node3D { Name = ControllersNodeName };
            parent.AddChild(ctrlRoot);

            foreach (var (site, role, yawDeg) in createdSites)
            {
                if (site.Kind == TerrainGenerator.SiteKind.Radar && !HasActiveFixedRadar(site))
                {
                    var fr = FixedRadarSite.SpawnForSite(ctrlRoot, site);
                    if (fr != null) result.SpawnedRadars.Add(fr);
                }

                if (role == SiteRole.Airfield && AirbaseController.For(site) == null)
                {
                    var ab = AirbaseController.CreateLandAirfield(
                        ctrlRoot,
                        site,
                        site.Side,
                        AirbaseSettings.LandAirfieldPath,
                        yawDeg);
                    if (ab != null)
                    {
                        ab.World = parent;
                        result.SpawnedAirbases.Add(ab);
                        BindRunwayGeometryFromLayout(layout, ab, site, ctrlRoot, heightAt);
                    }
                }
            }

            foreach (var (site, yawDeg) in airfieldSites)
            {
                if (AirbaseController.For(site) == null)
                {
                    var ab = AirbaseController.CreateLandAirfield(
                        ctrlRoot,
                        site,
                        site.Side,
                        AirbaseSettings.LandAirfieldPath,
                        yawDeg);
                    if (ab != null)
                    {
                        ab.World = parent;
                        result.SpawnedAirbases.Add(ab);
                        BindRunwayGeometryFromLayout(layout, ab, site, ctrlRoot, heightAt);
                    }
                }
            }
        }

        if (instantiateVisuals && parent != null && GodotObject.IsInstanceValid(parent))
        {
            if (layout.ReplaceAllProceduralSites && parent is not SitePlaceholders)
            {
                SiteAssetHooks.ClearAllHooks();
                var sp = parent.GetNodeOrNull<SitePlaceholders>("SitePlaceholders");
                if (sp == null)
                {
                    foreach (Node ch in parent.GetChildren())
                        if (ch is SitePlaceholders found) { sp = found; break; }
                }
                sp?.HideProceduralBuildings();
            }
            InstantiateVisuals(layout, terrain, parent, result.BuildingSites, result.SpawnedVisuals);
            if (terrain != null)
                terrain.HasInstantiatedLayoutVisuals = true;
        }

        return result;
    }

    /// <summary>
    /// Instantiates all <see cref="IslandLayoutDefinition.Buildings"/> under <paramref name="parent"/>
    /// and binds <see cref="SiteAssetHooks"/> to their matching <see cref="TheaterSite"/> COGs.
    /// </summary>
    public static void InstantiateVisuals(
        IslandLayoutDefinition layout,
        TerrainWorld terrain,
        Node parent,
        IReadOnlyDictionary<PlacedBuildingSpec, TheaterSite> buildingSiteMap = null,
        List<Node3D> outVisuals = null)
    {
        if (layout == null || parent == null || !GodotObject.IsInstanceValid(parent))
            return;

        RemoveChildNamedSync(parent, VisualsNodeName);
        var root = new Node3D { Name = VisualsNodeName };
        parent.AddChild(root);

        Func<Vector2, float> heightAt = terrain?.Gen != null
            ? terrain.HeightAt
            : TerrainWorld.SampleGroundHeight;
        int seed = terrain?.Gen?.Seed ?? layout.BaseMapSeed;
        var reg = TheaterSiteRegistry.Current;

        for (int i = 0; i < layout.Buildings.Count; i++)
        {
            var b = layout.Buildings[i];
            if (b == null) continue;

            var entry = IslandAssetCatalog.Resolve(b.AssetPath);
            SiteRole role = b.EffectiveSiteRole(entry);
            float y = ResolveBuildingY(b, entry, heightAt);
            float visualLift = (entry.Domain == PlacementDomain.Land && MathF.Max(entry.FootprintSize.X, entry.FootprintSize.Y) >= 5f) ? 0.04f : 0f;
            Vector3 worldPos = new(b.Position.X, y + visualLift, b.Position.Z);
            Basis basis = new(Vector3.Up, Mathf.DegToRad(b.YawDeg));

            Node3D node = SiteAssetHooks.InstantiateAsset(entry.AssetPath, worldPos, basis, entry.VisibilityRangeEndM);
            if (node == null)
            {
                GD.PushWarning($"IslandLayoutLoader: could not load glTF '{entry.AssetPath}'.");
                continue;
            }

            Vector3 sc = b.Scale;
            if (sc.X > 0.01f && sc.Y > 0.01f && sc.Z > 0.01f
                && (!Mathf.IsEqualApprox(sc.X, 1f) || !Mathf.IsEqualApprox(sc.Y, 1f) || !Mathf.IsEqualApprox(sc.Z, 1f)))
            {
                node.Scale = sc;
            }

            string nodeName = SanitizeNodeName(!string.IsNullOrWhiteSpace(b.Id) ? b.Id : $"{entry.Id}_{i + 1}");
            node.Name = nodeName;
            InfrastructureMeshBuilder.StripBuiltInGroundSlab(node, entry.Id);
            root.AddChild(node);
            outVisuals?.Add(node);

            if (entry.Domain == PlacementDomain.Land)
            {
                Vector2 pos2 = new(worldPos.X, worldPos.Z);
                terrain?.ClearTreesInObb(pos2, entry.HalfExtents + new Vector2(3f, 3f), b.YawDeg);
                bool onSurfacePad = SurfacePadMeshBuilder.IsPointCoveredBySurfacePad(pos2, layout.SurfacePads);
                if (MathF.Max(entry.FootprintSize.X, entry.FootprintSize.Y) >= 5f)
                {
                    bool frontOnly = entry.Id.Contains("ammo_igloo", StringComparison.OrdinalIgnoreCase);
                    var apron = InfrastructureMeshBuilder.BuildBuildingGravelAoApron(
                        pos2,
                        entry.FootprintSize,
                        b.YawDeg,
                        heightAt,
                        frontEntranceOnly: frontOnly,
                        surfacePads: layout.SurfacePads);
                    if (apron != null)
                    {
                        apron.Name = $"{nodeName}_GravelAo";
                        apron.TopLevel = true;
                        node.AddChild(apron);
                    }
                    if (onSurfacePad || frontOnly)
                    {
                        var ao = InfrastructureMeshBuilder.BuildBuildingContactAoOnly(pos2, entry.FootprintSize, b.YawDeg, heightAt, onSurfacePad);
                        if (ao != null)
                        {
                            ao.Name = $"{nodeName}_ContactAo";
                            ao.TopLevel = true;
                            node.AddChild(ao);
                        }
                    }
                }
                else
                {
                    // Small poles, lighthouses, props on land still receive grounded Contact AO
                    var ao = InfrastructureMeshBuilder.BuildBuildingContactAoOnly(pos2, entry.FootprintSize, b.YawDeg, heightAt, onSurfacePad);
                    if (ao != null)
                    {
                        ao.Name = $"{nodeName}_ContactAo";
                        ao.TopLevel = true;
                        node.AddChild(ao);
                    }
                }
            }

            TheaterSite site = null;
            if (buildingSiteMap == null || !buildingSiteMap.TryGetValue(b, out site))
                site = ResolveSiteFromRegistry(reg, b, entry, role);

            ulong hookSeed = SiteAssetHooks.MakeSeed(seed, $"{site?.Name ?? "custom"}:{nodeName}", i + 1);
            SiteAssetHooks.BindAssetHooks(node, site, hookSeed, entry.DefaultBeaconColor, nodeName);
            if (site != null)
                SiteAssetHooks.BindSiteDestruction(node, site);

            if (role == SiteRole.Civilian)
            {
                float radiusM = MathF.Max(MathF.Max(entry.FootprintSize.X, entry.FootprintSize.Y) * 0.6f, 18f);
                int lm = b.Landmass >= 0 ? b.Landmass : InferLandmass(terrain, new Vector2(worldPos.X, worldPos.Z));
                SiteAssetHooks.RegisterNeutralCivilian(node, nodeName, lm, radiusM);
            }

            // Dynamically bind placed hangars (small/medium/large) to their explicit or nearest runway within max taxi range
            if (entry.Id.Contains("hangar", StringComparison.OrdinalIgnoreCase))
            {
                float maxTaxiM = AirbaseSettings.Load(AirbaseSettings.LandAirfieldPath).MaxHangarToRunwayDistanceM;
                AirfieldGeometry targetRwy = null;
                if (!string.IsNullOrWhiteSpace(b.BoundRunwayId))
                {
                    foreach (var g in AirfieldGeometry.All)
                    {
                        if (g != null && g.Id == b.BoundRunwayId && g.DistanceToRunwayM(worldPos) <= maxTaxiM)
                        {
                            targetRwy = g;
                            break;
                        }
                    }
                }
                if (targetRwy == null)
                {
                    var eligible = AirfieldGeometry.FindEligibleRunways(worldPos, maxTaxiM);
                    if (eligible.Count > 0) targetRwy = eligible[0].Runway;
                }
                if (targetRwy != null)
                {
                    targetRwy.RegisterHangarFromNode(node, b.Id, targetRwy.DeckElevationY, entry.DisplayName);
                }
            }
        }

        // Instantiate unified tile-grid foundation surface pads (Concrete / Tarmac / Gravel / Dirt)
        if (layout.SurfacePads != null && layout.SurfacePads.Count > 0)
        {
            foreach (var sp in layout.SurfacePads)
                if (sp != null) terrain?.ClearTreesInObb(sp.Center, sp.HalfExtents + new Vector2(2f, 2f), sp.YawDeg);
            var surfNode = SurfacePadMeshBuilder.BuildSurfacePadsNode(layout.SurfacePads, heightAt);
            root.AddChild(surfNode);
            outVisuals?.Add(surfNode);
        }

        // Instantiate modular network tiles (roads & fences as continuous welded terrain-conforming ribbons;
        // power wires as pole-matched catenary meshes; piers/quays/breakwaters/runways/poles as glTF assets)
        if (layout.Networks.Count > 0)
        {
            var compiled = NetworkBuilder.CompileNetworks(layout.Networks, heightAt);
            if (compiled.RoadSegments.Count > 0)
            {
                foreach (var rs in compiled.RoadSegments)
                    terrain?.ClearTreesAlongSegment(rs.A, rs.B, rs.HalfWidth + 4.5f);
                var roadNetNode = RoadRibbonMeshBuilder.BuildRoadNetworkNode(compiled.RoadSegments, heightAt);
                root.AddChild(roadNetNode);
                outVisuals?.Add(roadNetNode);
            }

            bool hasFences = false, hasPower = false;
            foreach (var n in layout.Networks)
            {
                if (n?.Kind == NetworkKind.PerimeterFence) hasFences = true;
                else if (n?.Kind == NetworkKind.PowerLine) hasPower = true;
            }
            if (hasFences)
            {
                var fenceNode = InfrastructureMeshBuilder.BuildFenceNetworkNode(layout.Networks, compiled.RoadSegments, heightAt);
                root.AddChild(fenceNode);
                outVisuals?.Add(fenceNode);
            }
            if (hasPower)
            {
                var wireNode = InfrastructureMeshBuilder.BuildPowerWiresNode(layout.Networks, heightAt, layout.Buildings);
                root.AddChild(wireNode);
                outVisuals?.Add(wireNode);
            }

            // Collect standalone placed power building positions so network power lines never duplicate a pole on top of one
            var standalonePowerPositions = new List<Vector2>();
            foreach (var b in layout.Buildings)
            {
                if (b == null) continue;
                string bid = IslandAssetCatalog.Resolve(b.AssetPath).Id;
                if (bid.Contains("power_", StringComparison.OrdinalIgnoreCase) || bid.Contains("diesel_generator", StringComparison.OrdinalIgnoreCase))
                    standalonePowerPositions.Add(new Vector2(b.Position.X, b.Position.Z));
            }

            for (int i = 0; i < compiled.Tiles.Count; i++)
            {
                var tile = compiled.Tiles[i];
                if (tile.NetworkKind is NetworkKind.AsphaltRoad or NetworkKind.DirtRoad or NetworkKind.Taxiway or NetworkKind.IslandRoad)
                    continue;
                if (tile.NetworkKind == NetworkKind.PerimeterFence && tile.AssetPath != NetworkBuilder.CheckpointGate)
                    continue;
                if (tile.NetworkKind == NetworkKind.PowerLine && tile.IsSpan)
                    continue;
                if (tile.NetworkKind == NetworkKind.PowerLine && !tile.IsSpan)
                {
                    Vector2 tp = new(tile.Position.X, tile.Position.Z);
                    bool dupOnBuilding = false;
                    for (int sp = 0; sp < standalonePowerPositions.Count; sp++)
                        if (standalonePowerPositions[sp].DistanceTo(tp) <= 4.5f) { dupOnBuilding = true; break; }
                    if (dupOnBuilding) continue;
                }

                var entry = IslandAssetCatalog.Resolve(tile.AssetPath);
                Basis basis = tile.BuildBasis();
                Node3D node = SiteAssetHooks.InstantiateAsset(entry.AssetPath, tile.Position, basis, entry.VisibilityRangeEndM);
                if (node == null) continue;
                if (MathF.Abs(tile.LengthScale - 1f) > 0.002f)
                    node.Scale = new Vector3(1f, 1f, tile.LengthScale);
                node.Name = SanitizeNodeName($"net_{entry.Id}_{i + 1}");
                root.AddChild(node);
                outVisuals?.Add(node);

                // Match standalone HV pylons & distribution poles with gravel/AO pads
                if (tile.AssetPath == NetworkBuilder.PowerTowerHv)
                {
                    Vector2 tp2 = new(tile.Position.X, tile.Position.Z);
                    bool onPad = SurfacePadMeshBuilder.IsPointCoveredBySurfacePad(tp2, layout.SurfacePads);
                    var apron = InfrastructureMeshBuilder.BuildBuildingGravelAoApron(
                        tp2,
                        entry.FootprintSize,
                        tile.YawDeg,
                        heightAt,
                        surfacePads: layout.SurfacePads);
                    if (apron != null)
                    {
                        apron.Name = $"{node.Name}_GravelAo";
                        apron.TopLevel = true;
                        node.AddChild(apron);
                    }
                    if (onPad)
                    {
                        var ao = InfrastructureMeshBuilder.BuildBuildingContactAoOnly(tp2, entry.FootprintSize, tile.YawDeg, heightAt, true);
                        if (ao != null)
                        {
                            ao.Name = $"{node.Name}_ContactAo";
                            ao.TopLevel = true;
                            node.AddChild(ao);
                        }
                    }
                }
                else if (tile.AssetPath == NetworkBuilder.PowerPoleDist)
                {
                    Vector2 tp2 = new(tile.Position.X, tile.Position.Z);
                    bool onPad = SurfacePadMeshBuilder.IsPointCoveredBySurfacePad(tp2, layout.SurfacePads);
                    var ao = InfrastructureMeshBuilder.BuildBuildingContactAoOnly(tp2, entry.FootprintSize, tile.YawDeg, heightAt, onPad);
                    if (ao != null)
                    {
                        ao.Name = $"{node.Name}_ContactAo";
                        ao.TopLevel = true;
                        node.AddChild(ao);
                    }
                }

                ulong hookSeed = SiteAssetHooks.MakeSeed(seed, $"net:{node.Name}", i + 1);
                SiteAssetHooks.BindAssetHooks(node, null, hookSeed, entry.DefaultBeaconColor, node.Name);
            }
        }
    }

    /// <summary>
    /// Incrementally instantiates a single newly placed building and registers its COG without
    /// rebuilding the entire island (eliminates live editor placement stutters).
    /// </summary>
    public static Node3D InstantiateSingleBuilding(
        PlacedBuildingSpec b,
        IslandLayoutDefinition layout,
        TerrainWorld terrain,
        Node parent)
    {
        if (b == null || parent == null || !GodotObject.IsInstanceValid(parent))
            return null;

        var entry = IslandAssetCatalog.Resolve(b.AssetPath);
        SiteRole role = b.EffectiveSiteRole(entry);
        Func<Vector2, float> heightAt = terrain?.Gen != null
            ? terrain.HeightAt
            : TerrainWorld.SampleGroundHeight;

        float y = ResolveBuildingY(b, entry, heightAt);
        float visualLift = (entry.Domain == PlacementDomain.Land && MathF.Max(entry.FootprintSize.X, entry.FootprintSize.Y) >= 5f) ? 0.04f : 0f;
        Vector3 worldPos = new(b.Position.X, y + visualLift, b.Position.Z);
        Basis basis = new(Vector3.Up, Mathf.DegToRad(b.YawDeg));

        var visRoot = parent.GetNodeOrNull<Node3D>(VisualsNodeName);
        if (visRoot == null)
        {
            visRoot = new Node3D { Name = VisualsNodeName };
            parent.AddChild(visRoot);
        }

        Node3D node = SiteAssetHooks.InstantiateAsset(entry.AssetPath, worldPos, basis, entry.VisibilityRangeEndM);
        if (node == null) return null;

        string nodeName = SanitizeNodeName(!string.IsNullOrWhiteSpace(b.Id) ? b.Id : entry.Id);
        node.Name = nodeName;
        InfrastructureMeshBuilder.StripBuiltInGroundSlab(node, entry.Id);
        visRoot.AddChild(node);

        if (entry.Domain == PlacementDomain.Land)
        {
            Vector2 pos2 = new(worldPos.X, worldPos.Z);
            terrain?.ClearTreesInObb(pos2, entry.HalfExtents + new Vector2(3f, 3f), b.YawDeg);
            bool onSurfacePad = SurfacePadMeshBuilder.IsPointCoveredBySurfacePad(pos2, layout?.SurfacePads);
            if (MathF.Max(entry.FootprintSize.X, entry.FootprintSize.Y) >= 5f)
            {
                bool frontOnly = entry.Id.Contains("ammo_igloo", StringComparison.OrdinalIgnoreCase);
                if (!frontOnly && !onSurfacePad)
                    TerrainGrader.PaintBuildingGravelMaskIncremental(terrain, pos2, entry.HalfExtents, b.YawDeg, marginM: 8f);
                var apron = InfrastructureMeshBuilder.BuildBuildingGravelAoApron(
                    pos2,
                    entry.FootprintSize,
                    b.YawDeg,
                    heightAt,
                    frontEntranceOnly: frontOnly,
                    surfacePads: layout?.SurfacePads);
                if (apron != null)
                {
                    apron.Name = $"{nodeName}_GravelAo";
                    apron.TopLevel = true;
                    node.AddChild(apron);
                }
                if (onSurfacePad || frontOnly)
                {
                    var ao = InfrastructureMeshBuilder.BuildBuildingContactAoOnly(pos2, entry.FootprintSize, b.YawDeg, heightAt, onSurfacePad);
                    if (ao != null)
                    {
                        ao.Name = $"{nodeName}_ContactAo";
                        ao.TopLevel = true;
                        node.AddChild(ao);
                    }
                }
            }
            else
            {
                var ao = InfrastructureMeshBuilder.BuildBuildingContactAoOnly(pos2, entry.FootprintSize, b.YawDeg, heightAt, onSurfacePad);
                if (ao != null)
                {
                    ao.Name = $"{nodeName}_ContactAo";
                    ao.TopLevel = true;
                    node.AddChild(ao);
                }
            }
        }

        // Register or bind matching TheaterSite COG
        var reg = EnsureRegistry(terrain, parent);
        TheaterSite site = null;
        TerrainGenerator.SiteKind? maybeKind = IslandAssetCatalog.ToSiteKind(role);
        if (maybeKind.HasValue && reg != null)
        {
            Vector2 posXZ = new(b.Position.X, b.Position.Z);
            site = ResolveSiteFromRegistry(reg, b, entry, role);
            if (site == null)
            {
                int lm = b.Landmass >= 0 ? b.Landmass : InferLandmass(terrain, posXZ);
                string siteName = !string.IsNullOrWhiteSpace(b.SiteName)
                    ? b.SiteName
                    : MakeUniqueSiteName(reg, role, new Dictionary<SiteRole, int>());
                site = TheaterSite.CreateCustomSite(siteName, maybeKind.Value, b.Side, posXZ, lm, heightAt, LogisticsRules.Load());
                if (entry.Domain == PlacementDomain.Land)
                    site.HeightY = MathF.Max(0f, y);
                reg.AddCustomSite(site);
            }

            var ctrlRoot = parent.GetNodeOrNull<Node3D>(ControllersNodeName);
            if (ctrlRoot == null)
            {
                ctrlRoot = new Node3D { Name = ControllersNodeName };
                parent.AddChild(ctrlRoot);
            }
            if (site.Kind == TerrainGenerator.SiteKind.Radar && !HasActiveFixedRadar(site))
                FixedRadarSite.SpawnForSite(ctrlRoot, site);
            if (role == SiteRole.Airfield && AirbaseController.For(site) == null)
            {
                var ab = AirbaseController.CreateLandAirfield(ctrlRoot, site, site.Side, AirbaseSettings.LandAirfieldPath, b.YawDeg);
                if (ab != null) ab.World = parent;
            }
        }

        int seed = terrain?.Gen?.Seed ?? layout?.BaseMapSeed ?? 11;
        ulong hookSeed = SiteAssetHooks.MakeSeed(seed, $"{site?.Name ?? "custom"}:{nodeName}", visRoot.GetChildCount());
        SiteAssetHooks.BindAssetHooks(node, site, hookSeed, entry.DefaultBeaconColor, nodeName);
        if (site != null)
            SiteAssetHooks.BindSiteDestruction(node, site);
        if (role == SiteRole.Civilian)
        {
            float radiusM = MathF.Max(MathF.Max(entry.FootprintSize.X, entry.FootprintSize.Y) * 0.6f, 18f);
            int lm = b.Landmass >= 0 ? b.Landmass : InferLandmass(terrain, new Vector2(worldPos.X, worldPos.Z));
            SiteAssetHooks.RegisterNeutralCivilian(node, nodeName, lm, radiusM);
        }
        return node;
    }

    public static float ResolveBuildingY(
        PlacedBuildingSpec b,
        IslandAssetCatalog.Entry entry,
        Func<Vector2, float> heightAt)
    {
        if (b == null) return 0f;
        if (b.LockExplicitY) return b.Position.Y;

        if (entry.Domain is PlacementDomain.Waterline or PlacementDomain.OpenWater)
            return 0f;

        if (heightAt == null) return b.Position.Y;

        float gh = heightAt(new Vector2(b.Position.X, b.Position.Z));
        if (entry.Domain == PlacementDomain.Any)
            return b.Position.Y > gh + 0.25f ? b.Position.Y : MathF.Max(gh, 0f);

        return gh;
    }

    private static TheaterSiteRegistry EnsureRegistry(TerrainWorld terrain, Node parent)
    {
        var reg = TheaterSiteRegistry.Current;
        if (reg != null && GodotObject.IsInstanceValid(reg))
            return reg;

        if (terrain != null && GodotObject.IsInstanceValid(terrain))
        {
            if (terrain.Gen != null)
                return TheaterSiteRegistry.EnsureFor(terrain);

            reg = new TheaterSiteRegistry { Name = "TheaterSiteRegistry" };
            terrain.AddChild(reg);
            return reg;
        }

        if (parent != null && GodotObject.IsInstanceValid(parent))
        {
            reg = new TheaterSiteRegistry { Name = "TheaterSiteRegistry" };
            parent.AddChild(reg);
            return reg;
        }

        return null;
    }

    private static TheaterSite ResolveSiteFromRegistry(
        TheaterSiteRegistry reg,
        PlacedBuildingSpec b,
        IslandAssetCatalog.Entry entry,
        SiteRole role)
    {
        if (reg == null) return null;
        if (!string.IsNullOrWhiteSpace(b.SiteName))
        {
            var named = reg.Find(b.SiteName);
            if (named != null) return named;
        }

        TerrainGenerator.SiteKind? maybeKind = IslandAssetCatalog.ToSiteKind(role);
        if (!maybeKind.HasValue) return null;

        Vector2 posXZ = new(b.Position.X, b.Position.Z);
        TheaterSite best = null;
        float bestDist = 140f;
        foreach (var s in reg.Sites)
        {
            if (s.Kind != maybeKind.Value || s.Side != b.Side) continue;
            float d = s.Pos.DistanceTo(posXZ);
            if (d <= bestDist)
            {
                bestDist = d;
                best = s;
            }
        }
        return best;
    }

    private static string MakeUniqueSiteName(
        TheaterSiteRegistry reg,
        SiteRole role,
        Dictionary<SiteRole, int> counters)
    {
        counters.TryGetValue(role, out int idx);
        while (true)
        {
            idx++;
            string candidate = $"Custom_{role}_{idx}";
            if (reg.Find(candidate) == null)
            {
                counters[role] = idx;
                return candidate;
            }
        }
    }

    private static int InferLandmass(TerrainWorld terrain, Vector2 xz)
    {
        if (terrain?.Gen == null) return -1;
        var lands = terrain.Gen.LandmassInfo();
        int bestIdx = -1;
        float bestNormDist = float.MaxValue;
        for (int i = 0; i < lands.Count; i++)
        {
            float r = MathF.Max(MathF.Max(lands[i].radii.X, lands[i].radii.Y), 100f);
            float d = lands[i].centre.DistanceTo(xz) / r;
            if (d < bestNormDist && d <= 1.6f)
            {
                bestNormDist = d;
                bestIdx = i;
            }
        }
        return bestIdx;
    }

    private static bool HasActiveFixedRadar(TheaterSite site)
    {
        foreach (var fr in FixedRadarSite.All)
        {
            if (GodotObject.IsInstanceValid(fr) && fr.IsInsideTree() && fr.Site == site)
                return true;
        }
        return false;
    }

    private static void RemoveChildNamedSync(Node parent, string childName)
    {
        var prev = parent.GetNodeOrNull(childName);
        if (prev != null && GodotObject.IsInstanceValid(prev))
        {
            parent.RemoveChild(prev);
            prev.QueueFree();
        }
    }

    private static void BindRunwayGeometryFromLayout(
        IslandLayoutDefinition layout,
        AirbaseController ab,
        TheaterSite site,
        Node ctrlRoot,
        Func<Vector2, float> heightAt)
    {
        if (layout?.Networks == null || ab == null || site == null) return;
        NetworkPolylineSpec bestNet = null;
        float bestDist = 420f;
        foreach (var net in layout.Networks)
        {
            if (net == null || net.Kind != NetworkKind.Runway || net.Points == null || net.Points.Count < 2) continue;
            Vector3 p0 = net.Points[0];
            Vector3 p1 = net.Points[^1];
            Vector2 mid = new((p0.X + p1.X) * 0.5f, (p0.Z + p1.Z) * 0.5f);
            float d = mid.DistanceTo(site.Pos);
            if (d < bestDist)
            {
                bestDist = d;
                bestNet = net;
            }
        }
        if (bestNet == null) return;

        Vector3 start = bestNet.Points[0];
        Vector3 end = bestNet.Points[^1];
        float deckY = MathF.Max(
            heightAt(new Vector2(start.X, start.Z)),
            heightAt(new Vector2(end.X, end.Z))) + 0.14f;
        var geom = AirfieldGeometry.CreateFromRunway(
            id: $"layout_rwy_{site.Name}",
            name: site.Name,
            side: site.Side,
            runwayStart: start,
            runwayEnd: end,
            deckY: deckY);
        geom.HostSite = site;
        ab.AttachGeometry(geom);

        if (ctrlRoot != null && GodotObject.IsInstanceValid(ctrlRoot))
        {
            var crew = new AirfieldCrew
            {
                Name = $"AirfieldCrew_{SanitizeNodeName(site.Name)}",
                Airbase = ab,
                Geometry = geom,
                CrewCount = 10,
            };
            ctrlRoot.AddChild(crew);
        }
    }

    private static string SanitizeNodeName(string s) =>
        string.IsNullOrWhiteSpace(s) ? "Building" : s.Trim().Replace(' ', '_').Replace('/', '_').Replace(':', '_');
}
