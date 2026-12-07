using System;
using System.Collections.Generic;
using Godot;
using NavalWargame.Aircraft.Airbase;
using NavalWargame.Aircraft.Loadouts;
using NavalWargame.Crew;
using NavalWargame.Sensors.Radar;
using NavalWargame.Ships;
using NavalWargame.World.Editor;
using NavalWargame.World.Theater;

namespace NavalWargame.World;

/// <summary>
/// Places all real Pass A <c>.gltf</c> infrastructure buildings, tactical airfields, piers, breakwaters,
/// drydocks, coastal buoys, lighthouses, offshore platform, GSE, and civilian villages across the procedural map.
/// Hide with <c>-- --no-sites</c>. Buildings never overlap the road mask.
/// </summary>
public partial class SitePlaceholders : Node3D
{
    private const string Bld = "res://assets/buildings";
    private const string Prp = "res://assets/props";

    public TerrainWorld Terrain;

    private readonly List<Vector2> _placedLighthouses = new();
    private readonly List<(Vector2 pos, float halfExtent)> _reservedZones = new();
    private readonly List<SurfacePadSpec> _proceduralSlabs = new();
    private readonly List<Node3D> _proceduralBuildingNodes = new();
    /// <summary>All procedural physical airfields built by this <see cref="SitePlaceholders"/> instance.</summary>
    public readonly List<AirfieldGeometry> BuiltAirfields = new();

    /// <summary>
    /// Hides the procedural building instances that were exported into <see cref="TerrainWorld.ProceduralBuildings"/>
    /// once <see cref="IslandLayoutLoader"/> takes over rendering them as first-class editable buildings.
    /// </summary>
    public void HideProceduralBuildings()
    {
        for (int i = 0; i < _proceduralBuildingNodes.Count; i++)
        {
            var n = _proceduralBuildingNodes[i];
            if (n != null && GodotObject.IsInstanceValid(n))
                n.Visible = false;
        }
    }

    public override void _Ready()
    {
        if (Terrain?.Gen == null || Terrain.Roads == null) return;
        SiteAssetHooks.ClearAllHooks();
        _placedLighthouses.Clear();
        _reservedZones.Clear();
        _proceduralBuildingNodes.Clear();
        BuiltAirfields.Clear();

        IslandLayoutDefinition layout = Terrain.ActiveLayout;
        if (layout != null)
        {
            bool hasCustomRegistered = false;
            var reg = TheaterSiteRegistry.Current;
            if (reg != null)
            {
                for (int i = 0; i < reg.Sites.Count; i++)
                {
                    if (reg.IsCustomSite(reg.Sites[i]))
                    {
                        hasCustomRegistered = true;
                        break;
                    }
                }
            }

            if (!hasCustomRegistered && layout.Buildings.Count > 0)
            {
                IslandLayoutLoader.ApplyLayout(layout, Terrain, this, instantiateVisuals: true, bindControllers: true);
            }
            else if (!Terrain.HasInstantiatedLayoutVisuals)
            {
                IslandLayoutLoader.InstantiateVisuals(layout, Terrain, this);
                Terrain.HasInstantiatedLayoutVisuals = true;
            }

            if (layout.ReplaceAllProceduralSites)
                return;
        }

        int seed = Terrain.Gen.Seed;
        var lands = Terrain.Gen.LandmassInfo();

        foreach (TerrainGenerator.Site s in Terrain.Gen.Sites)
        {
            if (layout != null && layout.IsLandmassOverridden(s.Landmass))
                continue;

            TheaterSite theaterSite = TheaterSiteRegistry.Current?.Find(s.Name);
            RandomNumberGenerator rng = SiteAssetHooks.MakeRng(seed, $"site:{s.Name}", (int)s.Kind);
            var arch = s.Landmass >= 0 && s.Landmass < lands.Count
                ? lands[s.Landmass].kind
                : TerrainGenerator.Archetype.Islet;

            switch (s.Kind)
            {
                case TerrainGenerator.SiteKind.Base:
                    PlaceBase(s, theaterSite, rng, seed);
                    break;
                case TerrainGenerator.SiteKind.Depot:
                    PlaceDepot(s, theaterSite, rng, seed);
                    break;
                case TerrainGenerator.SiteKind.Radar:
                    PlaceRadar(s, theaterSite, seed);
                    break;
                case TerrainGenerator.SiteKind.Missile:
                    PlaceMissile(s, theaterSite, rng, seed);
                    break;
                case TerrainGenerator.SiteKind.Shipyard:
                    PlaceShipyard(s, theaterSite, seed);
                    break;
                case TerrainGenerator.SiteKind.Pier:
                    PlacePier(s, theaterSite, rng, seed);
                    break;
                case TerrainGenerator.SiteKind.Harbour:
                    if (arch == TerrainGenerator.Archetype.Table || s.Name.Contains("landing", StringComparison.OrdinalIgnoreCase))
                        PlaceTableLanding(s, theaterSite, rng, seed);
                    else
                        PlaceHarbour(s, theaterSite, rng, seed);
                    break;
                case TerrainGenerator.SiteKind.Plateau:
                    PlacePlateauOutpost(s, theaterSite, rng, seed);
                    break;
            }
        }

        PlaceHillIslandHelipads(lands, seed);
        PlaceChokepointChannelBuoys(lands, seed);
        PlaceOffshorePlatform(lands, seed);
    }

    // -------------------------------------------------------------------------
    // Footprint Clearance & Grounding Helpers
    // -------------------------------------------------------------------------

    private float RoadMask(Vector2 w)
    {
        int n = Terrain.Resolution;
        float cell = Terrain.WorldSize / n;
        int x = Math.Clamp((int)((w.X + Terrain.WorldSize * 0.5f) / cell), 0, n - 1);
        int z = Math.Clamp((int)((w.Y + Terrain.WorldSize * 0.5f) / cell), 0, n - 1);
        return Terrain.Roads.Mask[z * n + x];
    }

    private bool Clear(Vector2 c, float hx, float hz, Basis basis, float margin = 6f, bool requireLand = true)
    {
        var right = new Vector2(basis.X.X, basis.X.Z);
        var fwdZ = new Vector2(basis.Z.X, basis.Z.Z);
        float rx = hx + margin;
        float rz = hz + margin;
        int nx = Mathf.Clamp((int)MathF.Ceiling(rx * 2f / 6f), 2, 18);
        int nz = Mathf.Clamp((int)MathF.Ceiling(rz * 2f / 6f), 2, 18);

        for (int ix = 0; ix <= nx; ix++)
        {
            float lx = Mathf.Lerp(-rx, rx, ix / (float)nx);
            for (int iz = 0; iz <= nz; iz++)
            {
                float lz = Mathf.Lerp(-rz, rz, iz / (float)nz);
                Vector2 p = c + right * lx + fwdZ * lz;
                if (RoadMask(p) > 0.25f) return false;
                if (requireLand && Terrain.HeightAt(p) < 0.4f) return false;
            }
        }
        return true;
    }

    private bool IsOutsideReservedZones(Vector2 c, float padRadius)
    {
        foreach (var (pos, halfExtent) in _reservedZones)
        {
            float d = halfExtent + padRadius;
            if (c.DistanceSquaredTo(pos) < d * d) return false;
        }
        return true;
    }

    private (float minH, float centerH, float maxH) SamplePatchHeights(Vector2 c, float hx, float hz, Basis basis)
    {
        var right = new Vector2(basis.X.X, basis.X.Z);
        var fwdZ = new Vector2(basis.Z.X, basis.Z.Z);
        float hc = Terrain.HeightAt(c);
        float minH = hc, maxH = hc;
        int samples = (hx > 35f || hz > 35f) ? 3 : 2;

        for (int ix = -samples; ix <= samples; ix++)
        {
            float lx = hx * (ix / (float)samples);
            for (int iz = -samples; iz <= samples; iz++)
            {
                float lz = hz * (iz / (float)samples);
                float h = Terrain.HeightAt(c + right * lx + fwdZ * lz);
                minH = MathF.Min(minH, h);
                maxH = MathF.Max(maxH, h);
            }
        }
        return (minH, hc, maxH);
    }

    private float GroundY(Vector2 c, float hx, float hz, Basis basis, float skirtDepth = 0.75f)
    {
        var (minH, centerH, _) = SamplePatchHeights(c, hx * 0.85f, hz * 0.85f, basis);
        var (coreMin, _, _) = SamplePatchHeights(c, MathF.Min(hx * 0.45f, 8f), MathF.Min(hz * 0.45f, 8f), basis);
        float clampY = Mathf.Clamp(centerH - 0.12f, minH - 0.05f, minH + MathF.Max(0.15f, skirtDepth - 0.16f));
        // On sharp mountain shoulders (radar peaks), never bury the building >0.85m below its core pad.
        float mountainFloor = MathF.Min(centerH - 0.2f, coreMin + MathF.Max(0.12f, skirtDepth - 0.25f) - 0.35f);
        return MathF.Max(clampY, mountainFloor);
    }

    private Node3D SpawnBuilding(
        string relPath,
        Vector2 xz,
        Basis basis,
        float halfX,
        float halfZ,
        TheaterSite site,
        int seed,
        int salt,
        float skirtDepth = 0.75f,
        float fixedY = float.NaN,
        bool checkRoad = true,
        bool requireLand = true,
        Color? beaconColor = null,
        string label = "",
        float visibilityEndM = 0f,
        bool markNeutral = false,
        float neutralRadiusM = 22f)
    {
        if (checkRoad && !Clear(xz, halfX, halfZ, basis, 5f, requireLand))
            return null;

        float y = float.IsNaN(fixedY) ? GroundY(xz, halfX, halfZ, basis, skirtDepth) : fixedY;
        Node3D node = SiteAssetHooks.InstantiateAsset($"{Bld}/{relPath}", new Vector3(xz.X, y, xz.Y), basis, visibilityEndM);
        if (node == null) return null;

        node.Name = string.IsNullOrEmpty(label) ? relPath.Replace('/', '_') : label;
        var entry = IslandAssetCatalog.Resolve($"{Bld}/{relPath}");
        InfrastructureMeshBuilder.StripBuiltInGroundSlab(node, entry.Id);
        AddChild(node);
        _proceduralBuildingNodes.Add(node);

        // Export into TerrainWorld.ProceduralBuildings so Map Editor & Tactical Building Cards
        // treat original map seed buildings identically to editor-placed buildings.
        if (Terrain != null)
        {
            Terrain.ProceduralBuildings.Add(new PlacedBuildingSpec
            {
                Id = $"proc_{Terrain.ProceduralBuildings.Count + 1}",
                AssetPath = entry.AssetPath,
                Position = new Vector3(xz.X, y, xz.Y),
                YawDeg = SnapEngine.NormalizeYawDeg(Mathf.RadToDeg(basis.GetEuler().Y)),
                SiteRole = entry.DefaultSiteRole,
                Side = site?.Side ?? (markNeutral ? -1 : 0),
                SiteName = site?.Name ?? "",
                Landmass = site?.Landmass ?? -1,
                LockExplicitY = !float.IsNaN(fixedY),
            });
        }

        if (requireLand && entry.Domain == PlacementDomain.Land)
        {
            float yawDeg = Mathf.RadToDeg(basis.GetEuler().Y);
            bool onSlab = SurfacePadMeshBuilder.IsPointCoveredBySurfacePad(xz, _proceduralSlabs);
            if (MathF.Max(entry.FootprintSize.X, entry.FootprintSize.Y) >= 5f)
            {
                bool frontOnly = entry.Id.Contains("ammo_igloo", StringComparison.OrdinalIgnoreCase);
                if (!frontOnly && !onSlab)
                    TerrainGrader.PaintBuildingGravelMaskIncremental(Terrain, xz, entry.HalfExtents, yawDeg, marginM: 6.5f);

                var apron = InfrastructureMeshBuilder.BuildBuildingGravelAoApron(
                    xz,
                    entry.FootprintSize,
                    yawDeg,
                    Terrain.HeightAt,
                    frontEntranceOnly: frontOnly,
                    surfacePads: _proceduralSlabs);
                if (apron != null)
                {
                    apron.Name = $"{node.Name}_GravelAo";
                    apron.TopLevel = true;
                    node.AddChild(apron);
                }
                if (onSlab || frontOnly)
                {
                    var ao = InfrastructureMeshBuilder.BuildBuildingContactAoOnly(xz, entry.FootprintSize, yawDeg, Terrain.HeightAt, onSlab);
                    if (ao != null)
                    {
                        ao.Name = $"{node.Name}_ContactAo";
                        ao.TopLevel = true;
                        node.AddChild(ao);
                    }
                }
            }
            else
            {
                var ao = InfrastructureMeshBuilder.BuildBuildingContactAoOnly(xz, entry.FootprintSize, yawDeg, Terrain.HeightAt, onSlab);
                if (ao != null)
                {
                    ao.Name = $"{node.Name}_ContactAo";
                    ao.TopLevel = true;
                    node.AddChild(ao);
                }
            }
        }

        ulong hookSeed = SiteAssetHooks.MakeSeed(seed, $"{site?.Name ?? "world"}:{node.Name}", salt);
        SiteAssetHooks.BindAssetHooks(node, site, hookSeed, beaconColor, node.Name);
        SiteAssetHooks.BindSiteDestruction(node, site);

        if (markNeutral)
            SiteAssetHooks.RegisterNeutralCivilian(node, node.Name, site?.Landmass ?? -1, neutralRadiusM);

        return node;
    }

    private Node3D SpawnProp(
        string relPath,
        Vector3 worldPos,
        Basis basis,
        TheaterSite site,
        int seed,
        int salt,
        Color? beaconColor = null,
        string label = "",
        float visibilityEndM = 3200f,
        bool heaveOnWater = false,
        bool markNeutral = false)
    {
        Node3D node = SiteAssetHooks.InstantiateAsset($"{Prp}/{relPath}", worldPos, basis, visibilityEndM);
        if (node == null) return null;

        node.Name = string.IsNullOrEmpty(label) ? relPath.Replace('/', '_') : label;
        AddChild(node);

        ulong hookSeed = SiteAssetHooks.MakeSeed(seed, $"{site?.Name ?? "world"}:{node.Name}", salt);
        SiteAssetHooks.BindAssetHooks(node, site, hookSeed, beaconColor, node.Name);
        SiteAssetHooks.BindSiteDestruction(node, site);

        if (heaveOnWater)
        {
            node.AddChild(new SiteAssetHooks.WaterHeaveController
            {
                Name = "WaterHeave",
                HeaveAmplitude = 0.22f,
                TiltDeg = 3.2f,
                Phase = (hookSeed % 628UL) * 0.01f,
            });
        }
        if (markNeutral)
            SiteAssetHooks.RegisterNeutralCivilian(node, node.Name, site?.Landmass ?? -1, 20f);

        return node;
    }

    // -------------------------------------------------------------------------
    // Sea / Shoreline Geometry Helpers
    // -------------------------------------------------------------------------

    private Vector2 WaterDir(Vector2 p)
    {
        float best = float.MaxValue;
        Vector2 bestD = Vector2.Right;
        for (int i = 0; i < 16; i++)
        {
            float a = i * Mathf.Tau / 16f;
            var d = new Vector2(MathF.Cos(a), MathF.Sin(a));
            float h = Terrain.HeightAt(p + d * 260f) + Terrain.HeightAt(p + d * 650f);
            if (h < best)
            {
                best = h;
                bestD = d;
            }
        }
        return bestD;
    }

    private Vector2 FindShorePoint(Vector2 p, Vector2 seaDir, float maxDist = 1100f)
    {
        Vector2 prev = p;
        for (float t = 12f; t <= maxDist; t += 12f)
        {
            Vector2 q = p + seaDir * t;
            if (Terrain.HeightAt(q) <= 0.0f)
            {
                // Refine between prev (land) and q (water)
                Vector2 a = prev, b = q;
                for (int step = 0; step < 5; step++)
                {
                    Vector2 mid = (a + b) * 0.5f;
                    if (Terrain.HeightAt(mid) > 0f) a = mid;
                    else b = mid;
                }
                return (a + b) * 0.5f;
            }
            prev = q;
        }
        return p + seaDir * MathF.Min(160f, maxDist * 0.35f);
    }

    private Vector2 DeepWaterPoint(Vector2 start, Vector2 seaDir, float minDepthM, float step = 20f, float maxDist = 700f)
    {
        for (float t = 0f; t <= maxDist; t += step)
        {
            Vector2 q = start + seaDir * t;
            if (Terrain.HeightAt(q) <= -minDepthM)
                return q;
        }
        return start + seaDir * maxDist;
    }

    // -------------------------------------------------------------------------
    // 1. BASE + TACTICAL AIRFIELD
    // -------------------------------------------------------------------------

    private void PlaceBase(TerrainGenerator.Site s, TheaterSite ts, RandomNumberGenerator rng, int seed)
    {
        var benchBasis = new Basis(Vector3.Up, s.Angle);
        var bX = new Vector2(benchBasis.X.X, benchBasis.X.Z);
        var bZ = new Vector2(benchBasis.Z.X, benchBasis.Z.Z);
        Vector2 sea = WaterDir(s.Pos);

        // Place runway + apron along outer road-free flank of the 1240 x 800 m bench.
        float bestFlankZ = -195f;
        int bestRoadHits = int.MaxValue;
        Basis rwyBasis = benchBasis * new Basis(Vector3.Up, -Mathf.Pi * 0.5f); // +Z of runway -> bench +X

        foreach (float candZ in new[] { -195f, 195f, -175f, 175f })
        {
            int hits = 0;
            for (float lx = -240f; lx <= 240f; lx += 16f)
            {
                for (float lz = candZ - 32f; lz <= candZ + 32f; lz += 16f)
                {
                    Vector2 p = s.Pos + bX * lx + bZ * lz;
                    if (RoadMask(p) > 0.25f || Terrain.HeightAt(p) < 1f) hits++;
                }
            }
            if (hits < bestRoadHits)
            {
                bestRoadHits = hits;
                bestFlankZ = candZ;
                if (hits == 0) break;
            }
        }

        bool apronTowardCenter = bestFlankZ < 0f; // Apron sits between runway and center
        float apronSign = apronTowardCenter ? 1f : -1f;
        float rwyCenterZ = bestFlankZ;
        float apronCenterZ = bestFlankZ + apronSign * 80f;
        Basis apronBasis = apronTowardCenter ? benchBasis : benchBasis * new Basis(Vector3.Up, Mathf.Pi); // +Z = runway side, -Z = hangar side

        PlaceAirfieldStrip(s, ts, seed, bX, bZ, rwyCenterZ, apronCenterZ, apronSign, rwyBasis, apronBasis);

        // Reserve airfield sub-centers tightly so HQ/barracks stay nearby without overlapping slabs
        _reservedZones.Add((s.Pos + bZ * rwyCenterZ, 70f));
        _reservedZones.Add((s.Pos + bZ * apronCenterZ, 75f));

        // Garrison side (opposite half of bench)
        float garrisonZ = -bestFlankZ * 0.62f;
        Basis hqBasis = SiteAssetHooks.BasisFacingPosZ(sea);
        Vector2 hqPos = FindClearOffset(s.Pos + bZ * (garrisonZ * 0.55f), bX, bZ, 31f, 22f, hqBasis, 210f);
        if (Terrain.HeightAt(hqPos) > 1f)
        {
            if (SpawnBuilding("hq/military_hq.gltf", hqPos, hqBasis, 31f, 22f, ts, seed, 10) == null)
            {
                Basis altHq = SiteAssetHooks.BasisFacingPosZ(sea.Rotated(Mathf.Pi * 0.5f));
                Vector2 altHqPos = FindClearOffset(s.Pos + bX * 140f + bZ * garrisonZ, bX, bZ, 31f, 22f, altHq, 220f);
                SpawnBuilding("hq/military_hq.gltf", altHqPos, altHq, 31f, 22f, ts, seed, 10);
            }
            _reservedZones.Add((hqPos, 46f));
        }

        // Helipad on clear corner of garrison side
        Vector2 padGuess = s.Pos + bX * -260f + bZ * (garrisonZ * 0.85f);
        Vector2 padPos = FindClearOffset(padGuess, bX, bZ, 18f, 18f, benchBasis, 120f);
        SpawnBuilding("helipad/helipad_concrete.gltf", padPos, benchBasis, 16f, 16f, ts, seed, 11, skirtDepth: 1.4f, label: $"{s.Name}_helipad");

        // Comms & Satcom & Power Substation
        Vector2 commsPos = FindClearOffset(hqPos + bX * 68f, bX, bZ, 6f, 6f, benchBasis, 70f);
        SpawnBuilding("comms/comms_mast_lattice.gltf", commsPos, benchBasis, 4.5f, 4.5f, ts, seed, 12,
            skirtDepth: 0.5f, beaconColor: new Color(1.0f, 0.25f, 0.15f), label: $"{s.Name}_comms");

        Vector2 satPos = FindClearOffset(hqPos + bX * -58f, bX, bZ, 6.5f, 5f, benchBasis, 70f);
        SpawnBuilding("comms/satcom_terminal_iso.gltf", satPos, SiteAssetHooks.BasisFacingNegZ(sea), 5.5f, 4.2f, ts, seed, 13, skirtDepth: 0.5f);

        Vector2 pwrPos = FindClearOffset(hqPos + bZ * (apronSign * -52f), bX, bZ, 8f, 6f, benchBasis, 90f);
        SpawnBuilding("power/power_substation_small.gltf", pwrPos, benchBasis, 7.5f, 5.5f, ts, seed, 14, skirtDepth: 0.45f);
        SpawnBuilding("power/diesel_generator_large.gltf", pwrPos + bX * 20f, benchBasis, 6.8f, 2.2f, ts, seed, 15, skirtDepth: 0.35f);

        // Barracks compound on jittered clear grid avoiding runway & HQ
        string[] barracksPool = { "residential/barracks_large.gltf", "residential/barracks_lshape.gltf", "residential/barracks_small.gltf" };
        (float bx, float bz)[] barracksHalf = { (20f, 11f), (16f, 13f), (11f, 8f) };
        int barracksCount = 0;
        for (int ix = -2; ix <= 3 && barracksCount < 6; ix++)
        {
            for (int iz = -1; iz <= 1 && barracksCount < 6; iz++)
            {
                Vector2 cand = s.Pos + bX * (ix * 72f + rng.RandfRange(-10f, 10f)) + bZ * (garrisonZ + iz * 52f + rng.RandfRange(-8f, 8f));
                if (!OverlapsAirfield(cand, s.Pos, bX, bZ, rwyCenterZ, apronCenterZ)
                 && IsOutsideReservedZones(cand, 26f))
                {
                    int kind = rng.RandiRange(0, barracksPool.Length - 1);
                    Basis rot = benchBasis * new Basis(Vector3.Up, (rng.RandiRange(0, 3) * Mathf.Pi * 0.5f));
                    if (SpawnBuilding(barracksPool[kind], cand, rot, barracksHalf[kind].bx, barracksHalf[kind].bz, ts, seed, 20 + barracksCount, skirtDepth: 0.8f) != null)
                        barracksCount++;
                }
            }
        }

        // Perimeter guard towers, checkpoint gate & fence runs
        Vector2[] towerOffsets = { new(-340f, garrisonZ - 65f), new(340f, garrisonZ + 55f), new(-120f, garrisonZ + 115f) };
        for (int i = 0; i < towerOffsets.Length; i++)
        {
            Vector2 tp = s.Pos + bX * towerOffsets[i].X + bZ * towerOffsets[i].Y;
            if (!OverlapsAirfield(tp, s.Pos, bX, bZ, rwyCenterZ, apronCenterZ))
                SpawnBuilding("perimeter/guard_tower.gltf", tp, benchBasis, 3.5f, 3.5f, ts, seed, 40 + i, skirtDepth: 0.5f);
        }
        Vector2 gatePos = FindClearOffset(hqPos + bZ * (apronSign * 42f), bX, bZ, 9f, 11f, benchBasis, 80f);
        if (!OverlapsAirfield(gatePos, s.Pos, bX, bZ, rwyCenterZ, apronCenterZ))
            SpawnBuilding("perimeter/checkpoint_gate.gltf", gatePos, benchBasis, 8.5f, 10f, ts, seed, 45, skirtDepth: 0.45f);

        PlacePerimeterFenceRun(s.Pos + bX * -140f + bZ * (garrisonZ + apronSign * -110f), bX, 5, benchBasis, ts, seed, 50);
    }

    private void PlaceAirfieldStrip(
        TerrainGenerator.Site s,
        TheaterSite ts,
        int seed,
        Vector2 bX,
        Vector2 bZ,
        float rwyCenterZ,
        float apronCenterZ,
        float apronSign,
        Basis rwyBasis,
        Basis apronBasis)
    {
        Vector2 rwyMid = s.Pos + bZ * rwyCenterZ;
        Vector2 apronMid = s.Pos + bZ * apronCenterZ;

        // Determine reusable runway length: prefer 960 m (16 x 60 m) for Red/major airfields so heavy bombers (H-6, 900 m) can operate,
        // gracefully stepping down to 720 m or 480 m if terrain is tight.
        int desiredSegs = 16; // 960 m
        foreach (int candSegs in new[] { 16, 12, 8 })
        {
            float halfSpan = candSegs * 30f;
            bool ok = true;
            for (float lx = -halfSpan + 20f; lx <= halfSpan - 20f; lx += 30f)
            {
                Vector2 p = rwyMid + bX * lx;
                if (Terrain.HeightAt(p) < 0.8f) { ok = false; break; }
            }
            if (ok) { desiredSegs = candSegs; break; }
        }
        float rwyLenM = desiredSegs * 60f;
        float halfRwyM = rwyLenM * 0.5f;

        // Compute uniform level height across runway + taxiway + apron so connected slabs match flush
        var (rMin, _, rMax) = SamplePatchHeights(rwyMid, halfRwyM, 35f, basis: new Basis(Vector3.Up, s.Angle));
        var (aMin, _, aMax) = SamplePatchHeights(apronMid, Mathf.Min(halfRwyM * 0.7f, 220f), 45f, basis: new Basis(Vector3.Up, s.Angle));
        float minH = MathF.Min(rMin, aMin);
        float maxH = MathF.Max(rMax, aMax);
        float topY = maxH + 0.14f;
        float neededSkirt = Mathf.Max(1.0f, topY - minH + 0.28f);
        float skirtScaleY = Mathf.Clamp(neededSkirt, 1.0f, 2.4f);
        float slabY = topY - 0.05f * skirtScaleY;

        void PlaceSlab(string rel, Vector2 xz, Basis basis, int salt, bool ignoreRoadCheck = false)
        {
            if (!ignoreRoadCheck && !Clear(xz, 18f, 18f, basis, 1f, requireLand: true)) return;
            float layerY = rel.Contains("runway") ? 0.06f : (rel.Contains("taxiway") ? 0.02f : 0f);
            Node3D n = SiteAssetHooks.InstantiateAsset($"{Bld}/{rel}", new Vector3(xz.X, slabY + layerY, xz.Y), basis);
            if (n == null) return;
            n.Scale = new Vector3(1f, skirtScaleY, 1f);
            n.Name = rel.Replace('/', '_');
            AddChild(n);
            SiteAssetHooks.BindSiteDestruction(n, ts);

            // Register procedural airfield slab so adjacent hangars/buildings clip their gravel pads cleanly
            Vector2 half = rel.Contains("runway") ? new Vector2(24f, 32f)
                : (rel.Contains("taxiway") ? new Vector2(12f, 32f) : new Vector2(32f, 32f));
            _proceduralSlabs.Add(new SurfacePadSpec
            {
                Kind = SurfacePadKind.ConcreteApron,
                Center = xz,
                HalfExtents = half,
                YawDeg = Mathf.RadToDeg(basis.GetEuler().Y),
            });
        }

        // Runway: desiredSegs x 60 m (960 m / 720 m / 480 m)
        float firstCenterX = -halfRwyM + 30f;
        PlaceSlab("airfield/runway_threshold.gltf", rwyMid + bX * firstCenterX, rwyBasis, 100, ignoreRoadCheck: true);
        for (int i = 1; i < desiredSegs - 1; i++)
            PlaceSlab("airfield/runway_mid.gltf", rwyMid + bX * (firstCenterX + i * 60f), rwyBasis, 100 + i, ignoreRoadCheck: true);
        PlaceSlab("airfield/runway_threshold.gltf", rwyMid + bX * (halfRwyM - 30f), rwyBasis * new Basis(Vector3.Up, Mathf.Pi), 100 + desiredSegs - 1, ignoreRoadCheck: true);

        // Two connecting taxiway spurs from runway down onto apron flank
        float spurX = Mathf.Min(halfRwyM - 75f, 240f);
        foreach (float tx in new[] { -spurX, spurX })
        {
            Vector2 start = rwyMid + bX * tx + bZ * (apronSign * 40f);
            Basis taxiCross = new Basis(Vector3.Up, s.Angle) * (apronSign > 0f ? Basis.Identity : new Basis(Vector3.Up, Mathf.Pi));
            PlaceSlab("airfield/taxiway_straight.gltf", start, taxiCross, (int)tx + 200, ignoreRoadCheck: true);
        }

        // Three edge-to-edge concrete aprons with staggered hangars avoiding road corridor
        string[] hangars = { "hangars/hangar_medium.gltf", "hangars/hangar_large.gltf", "hangars/hangar_small.gltf" };
        float[] hangarZDepths = { 21f, 24f, 20f };
        float[] hangarWidths = { 30f, 42f, 17f };
        float[] hangarXSlots = { -68f, 0f, 68f };
        var hangarSlots = new List<AirfieldParkingSlot>();
        Vector3 apronSide3 = new Vector3(bZ.X, 0f, bZ.Y) * apronSign;
        float facingRunwayHdg = NavalWargame.Aircraft.Aircraft.HeadingOf(-apronSide3);

        for (int a = 0; a < 3; a++)
        {
            float ax = (a - 1) * 60f;
            Vector2 ap = apronMid + bX * ax;
            PlaceSlab("airfield/apron_pad.gltf", ap, apronBasis, 120 + a, ignoreRoadCheck: true);

            Basis hBasis = apronBasis * new Basis(Vector3.Up, Mathf.Pi);
            Vector2 hpGuess = apronMid + bX * hangarXSlots[a] + bZ * (apronSign * (20f + hangarZDepths[a]));
            Vector2 hp = FindClearOffset(hpGuess, bX, bZ, hangarWidths[a] * 0.85f, hangarZDepths[a] * 0.85f, hBasis, 42f);
            Node3D hNode = SpawnBuilding(hangars[a], hp, hBasis,
                hangarWidths[a] * 0.85f, hangarZDepths[a] * 0.85f, ts, seed, 130 + a, fixedY: topY);
            if (hNode != null)
                hNode.Scale = new Vector3(1.28f, 1.0f, 1.0f); // Extra doorway clearance for J-11 (14.6 m wingspan)
            string hBuildingId = Terrain != null && Terrain.ProceduralBuildings.Count > 0
                ? Terrain.ProceduralBuildings[^1].Id
                : $"proc_hangar_{s.Name}_{a}";

            // Register hangar bay parking slot(s) using each hangar's real Park_Slot_i, Apron_Connect_Front & Door_Slide_L/R nodes
            Vector3 exitWorld = new Vector3(ap.X, topY, ap.Y);
            if (hNode != null && hNode.FindChild("Apron_Connect_Front", true, false) is Node3D apronConn)
                exitWorld = apronConn.GlobalPosition with { Y = topY };
            Vector3 hangarCenterWorld = hNode != null ? hNode.GlobalPosition with { Y = topY } : new Vector3(hp.X, topY, hp.Y);

            int bayCount = a == 1 ? 3 : (a == 0 ? 2 : 1);
            for (int bay = 0; bay < bayCount; bay++)
            {
                Vector3 bayPos = hangarCenterWorld;
                if (hNode != null && hNode.FindChild($"Park_Slot_{bay}", true, false) is Node3D psNode)
                    bayPos = psNode.GlobalPosition with { Y = topY };
                var slot = new AirfieldParkingSlot
                {
                    Index = hangarSlots.Count,
                    IsOutdoorTarmac = false,
                    Label = $"Hangar {a + 1} Bay {bay + 1}",
                    ParkedPos = bayPos,
                    HangarCenterPos = hangarCenterWorld,
                    ApronExitPos = exitWorld - apronSide3 * 6f,
                    FacingHeadingDeg = facingRunwayHdg,
                    HangarBuildingId = hBuildingId,
                };
                slot.BindHangarDoors(hNode);
                hangarSlots.Add(slot);
            }

            // GSE vehicles parked neatly on apron ramp outside hangar doors
            SpawnProp("gse/tow_tractor.gltf", new Vector3((ap + bX * -14f + bZ * (apronSign * 6f)).X, topY, (ap + bX * -14f + bZ * (apronSign * 6f)).Y),
                apronBasis, ts, seed, 140 + a * 3, visibilityEndM: 2200f);
            SpawnProp("gse/gpu_cart.gltf", new Vector3((ap + bX * 12f + bZ * (apronSign * 4f)).X, topY, (ap + bX * 12f + bZ * (apronSign * 4f)).Y),
                apronBasis, ts, seed, 141 + a * 3, visibilityEndM: 2200f);
            if (a != 1)
            {
                Vector2 dp = ap + bX * 19f + bZ * (apronSign * 9f);
                SpawnProp("gse/ordnance_dolly.gltf", new Vector3(dp.X, topY, dp.Y), apronBasis, ts, seed, 142 + a * 3, visibilityEndM: 2200f);
            }
        }

        // Dedicated outdoor bomber tarmac row flanking the fighter apron (orderly rows for H-6 / P-8 heavy aircraft)
        var tarmacSlots = new List<AirfieldParkingSlot>();
        if (desiredSegs >= 12)
        {
            for (int b = 0; b < 3; b++)
            {
                float bxSlot = 150f + b * 60f;
                Vector2 bPad = apronMid + bX * bxSlot;
                PlaceSlab("airfield/apron_pad.gltf", bPad, apronBasis, 160 + b, ignoreRoadCheck: true);
                Vector2 parked2 = bPad + bZ * (apronSign * 14f);
                Vector2 exit2 = bPad - bZ * (apronSign * 8f);
                tarmacSlots.Add(new AirfieldParkingSlot
                {
                    Index = b,
                    IsOutdoorTarmac = true,
                    Label = $"Bomber Tarmac Row {b + 1}",
                    ParkedPos = new Vector3(parked2.X, topY, parked2.Y),
                    ApronExitPos = new Vector3(exit2.X, topY, exit2.Y),
                    FacingHeadingDeg = facingRunwayHdg,
                });
            }
        }

        // ATC Tower + aviation fuel twins on flanks of apron
        float atcX = desiredSegs >= 12 ? 336f : 116f;
        Vector2 atcPos = apronMid + bX * atcX + bZ * (apronSign * 14f);
        SpawnBuilding("atc/atc_tower_main.gltf", atcPos, apronBasis, 14f, 12f, ts, seed, 150, skirtDepth: 0.8f,
            fixedY: MathF.Min(topY, GroundY(atcPos, 14f, 12f, apronBasis, 0.8f) + 0.15f));

        Vector2 fuelPos = apronMid + bX * -118f + bZ * (apronSign * 18f);
        SpawnBuilding("silos/silo_fuel_twin.gltf", fuelPos, apronBasis, 15f, 10f, ts, seed, 151, skirtDepth: 0.8f);

        // Register reusable physical AirfieldGeometry, bind AirbaseController, and spawn AirfieldCrew
        Vector2 rwyStart2 = rwyMid - bX * halfRwyM;
        Vector2 rwyEnd2 = rwyMid + bX * halfRwyM;
        var geom = AirfieldGeometry.CreateFromRunway(
            id: $"proc_airfield_{s.Name}",
            name: ts?.Name ?? s.Name,
            side: ts?.Side ?? 0,
            runwayStart: new Vector3(rwyStart2.X, topY, rwyStart2.Y),
            runwayEnd: new Vector3(rwyEnd2.X, topY, rwyEnd2.Y),
            deckY: topY,
            apronSideHint: apronSide3);
        geom.HostSite = ts;
        geom.DepartureSpurRunwayPos = new Vector3((rwyMid - bX * spurX).X, topY, (rwyMid - bX * spurX).Y);
        geom.DepartureSpurApronPos = new Vector3((apronMid - bX * spurX).X, topY, (apronMid - bX * spurX).Y);
        geom.HoldShortPos = new Vector3((rwyMid - bX * spurX + bZ * (apronSign * 44f)).X, topY, (rwyMid - bX * spurX + bZ * (apronSign * 44f)).Y);
        geom.ExitSpurRunwayPos = new Vector3((rwyMid + bX * spurX).X, topY, (rwyMid + bX * spurX).Y);
        geom.ExitSpurApronPos = new Vector3((apronMid + bX * spurX).X, topY, (apronMid + bX * spurX).Y);
        geom.HangarSlots.Clear();
        geom.HangarSlots.AddRange(hangarSlots);
        if (tarmacSlots.Count > 0)
        {
            geom.TarmacSlots.Clear();
            geom.TarmacSlots.AddRange(tarmacSlots);
        }

        BuiltAirfields.Add(geom);
        EnsureSingleAirfieldActive(geom, targetWorld: this, populateDefaultRedWing: true);
    }

    /// <summary>
    /// Re-registers every procedural <see cref="AirfieldGeometry"/> and restores its <see cref="AirbaseController"/>,
    /// default Red squadron aircraft, and <see cref="AirfieldCrew"/> if they were cleared during a Main Menu or
    /// sandbox reset (<c>ClearSandboxForScenario(false)</c>).
    /// </summary>
    public void EnsureAirfieldsActive(Node worldOverride = null, bool populateDefaultRedWing = true)
    {
        Node targetWorld = (worldOverride != null && GodotObject.IsInstanceValid(worldOverride)) ? worldOverride : this;
        foreach (var geom in BuiltAirfields)
        {
            if (geom == null) continue;
            EnsureSingleAirfieldActive(geom, targetWorld, populateDefaultRedWing);
        }
    }

    private void EnsureSingleAirfieldActive(AirfieldGeometry geom, Node targetWorld, bool populateDefaultRedWing)
    {
        if (geom == null) return;
        AirfieldGeometry.Register(geom);
        var ts = geom.HostSite;

        // Clear stale parking slot assignments if previous aircraft were freed
        foreach (var sl in geom.HangarSlots) sl.AssignedEntryId = "";
        foreach (var sl in geom.TarmacSlots) sl.AssignedEntryId = "";

        AirbaseController ab = ts != null ? AirbaseController.For(ts) : null;
        if (ab == null || !GodotObject.IsInstanceValid(ab))
        {
            ab = AirbaseController.CreateLandAirfield(
                this,
                ts,
                ts?.Side ?? geom.Side,
                AirbaseSettings.LandAirfieldPath,
                geom.RunwayHeadingDeg);
        }
        if (ab == null) return;

        ab.World = targetWorld;
        ab.AttachGeometry(geom);

        // Populate default Red airfield wing (J-11B & JH-7A in hangars, H-6K parked in orderly rows on bomber tarmac)
        if (populateDefaultRedWing && ab.Side == 1 && ab.Roster.Count == 0)
        {
            ab.AddAircraft(SquadronEntry.FromLoadout(AircraftLoadout.J11BarcapPath, "Red J-11 #1"), spotImmediately: false);
            ab.AddAircraft(SquadronEntry.FromLoadout(AircraftLoadout.J11BarcapPath, "Red J-11 #2"), spotImmediately: false);
            ab.AddAircraft(SquadronEntry.FromLoadout(AircraftLoadout.Jh7MaritimeStrikePath, "Red JH-7 #1"), spotImmediately: false);
            ab.AddAircraft(SquadronEntry.FromLoadout(AircraftLoadout.Jh7MaritimeStrikePath, "Red JH-7 #2"), spotImmediately: false);
            if (geom.RunwayLengthM >= 900f)
            {
                ab.AddAircraft(SquadronEntry.FromLoadout(AircraftLoadout.H6kYj12StrikePath, "Red H-6K #1"), spotImmediately: false);
                ab.AddAircraft(SquadronEntry.FromLoadout(AircraftLoadout.H6kYj12StrikePath, "Red H-6K #2"), spotImmediately: false);
            }
        }

        string crewNodeName = $"AirfieldCrew_{geom.Name.Replace(' ', '_')}";
        var existingCrew = GetNodeOrNull<AirfieldCrew>(crewNodeName);
        if (existingCrew == null || !GodotObject.IsInstanceValid(existingCrew))
        {
            var crew = new AirfieldCrew
            {
                Name = crewNodeName,
                Airbase = ab,
                Geometry = geom,
                CrewCount = 10,
            };
            AddChild(crew);
        }
        else
        {
            existingCrew.Airbase = ab;
            existingCrew.Geometry = geom;
        }
    }

    private static bool OverlapsAirfield(Vector2 c, Vector2 baseCenter, Vector2 bX, Vector2 bZ, float rwyZ, float apronZ)
    {
        Vector2 d = c - baseCenter;
        float lx = d.Dot(bX);
        float lz = d.Dot(bZ);
        if (MathF.Abs(lx) > 295f) return false;
        float minZ = MathF.Min(rwyZ, apronZ) - 55f;
        float maxZ = MathF.Max(rwyZ, apronZ) + 65f;
        return lz >= minZ && lz <= maxZ;
    }

    // -------------------------------------------------------------------------
    // 2. RADAR SITES
    // -------------------------------------------------------------------------

    private void PlaceRadar(TerrainGenerator.Site s, TheaterSite ts, int seed)
    {
        Vector2 c = s.Pos;
        Vector2 sea = WaterDir(c);
        Basis rot = SiteAssetHooks.BasisFacingPosZ(sea);
        var bX = new Vector2(rot.X.X, rot.X.Z);
        var bZ = new Vector2(rot.Z.X, rot.Z.Z);

        // Anchor main radome bunker at highest flat clear shoulder point near s.Pos
        Vector2 bunkerPos = FindFlatShoulderOffset(c, bX, bZ, 45f);
        float padBaseY = Terrain.HeightAt(bunkerPos) - 0.25f;
        SpawnBuilding("radomes/radome_bunker_cluster.gltf", bunkerPos, rot, 14f, 11f, ts, seed, 1,
            fixedY: padBaseY, checkRoad: false, skirtDepth: 0.8f);

        Vector2 mastPos = FindFlatShoulderOffset(bunkerPos + bX * 26f - bZ * 10f, bX, bZ, 35f);
        SpawnBuilding("comms/comms_mast_lattice.gltf", mastPos, rot, 4.2f, 4.2f, ts, seed, 2,
            fixedY: Terrain.HeightAt(mastPos) - 0.2f, checkRoad: Clear(mastPos, 4f, 4f, rot, 2f), skirtDepth: 0.5f,
            beaconColor: new Color(1.0f, 0.25f, 0.15f));

        Vector2 tallPos = FindFlatShoulderOffset(bunkerPos - bX * 26f + bZ * 12f, bX, bZ, 35f);
        SpawnBuilding("radomes/radome_tower_tall.gltf", tallPos, rot, 6.5f, 6.5f, ts, seed, 3,
            fixedY: Terrain.HeightAt(tallPos) - 0.25f, checkRoad: Clear(tallPos, 6f, 6f, rot, 2f), skirtDepth: 0.8f);

        Vector2 medPos = FindFlatShoulderOffset(bunkerPos + bZ * 24f + bX * 8f, bX, bZ, 35f);
        SpawnBuilding("radomes/radome_pedestal_med.gltf", medPos, rot, 5.5f, 5.5f, ts, seed, 4,
            fixedY: Terrain.HeightAt(medPos) - 0.25f, checkRoad: Clear(medPos, 5f, 5f, rot, 2f), skirtDepth: 0.8f);

        Vector2 genPos = FindClearOffset(bunkerPos - bZ * 20f - bX * 14f, bX, bZ, 3f, 2f, rot, 40f);
        SpawnBuilding("power/diesel_generator_mobile.gltf", genPos, rot, 3f, 2f, ts, seed, 5, skirtDepth: 0.35f);
        Vector2 subPos = FindClearOffset(bunkerPos - bZ * 24f + bX * 18f, bX, bZ, 7.5f, 5.5f, rot, 45f);
        SpawnBuilding("power/power_substation_small.gltf", subPos, rot, 7.5f, 5.5f, ts, seed, 6, skirtDepth: 0.45f);

        PlacePerimeterFenceRun(bunkerPos + new Vector2(-34f, -34f), Vector2.Right, 3, Basis.Identity, ts, seed, 10, withCorners: true);
        PlacePerimeterFenceRun(bunkerPos + new Vector2(-34f, 34f), Vector2.Right, 3, Basis.Identity, ts, seed, 20, withCorners: true);
    }

    private Vector2 FindFlatShoulderOffset(Vector2 guess, Vector2 bX, Vector2 bZ, float maxSearchM)
    {
        Vector2 best = guess;
        float bestScore = float.MaxValue;
        for (float r = 0f; r <= maxSearchM; r += 12f)
        {
            int steps = r < 1f ? 1 : 8;
            for (int a = 0; a < steps; a++)
            {
                float ang = a * Mathf.Tau / steps;
                Vector2 c = guess + bX * (MathF.Cos(ang) * r) + bZ * (MathF.Sin(ang) * r);
                if (RoadMask(c) > 0.25f || Terrain.HeightAt(c) < 2f) continue;
                var (hMin, hCen, hMax) = SamplePatchHeights(c, 10f, 10f, Basis.Identity);
                float slope = hMax - hMin;
                // Prefer flat spots high on the summit shoulder
                float score = slope - hCen * 0.04f;
                if (score < bestScore)
                {
                    bestScore = score;
                    best = c;
                }
            }
        }
        return best;
    }

    // -------------------------------------------------------------------------
    // 3. DEPOT SITES
    // -------------------------------------------------------------------------

    private void PlaceDepot(TerrainGenerator.Site s, TheaterSite ts, RandomNumberGenerator rng, int seed)
    {
        var frame = new Basis(Vector3.Up, s.Angle);
        var bX = new Vector2(frame.X.X, frame.X.Z);
        var bZ = new Vector2(frame.Z.X, frame.Z.Z);

        // 4 bunker ammo igloos spaced cleanly on northern half
        for (int i = 0; i < 4; i++)
        {
            Vector2 p = FindClearOffset(s.Pos + bX * (-120f + i * 76f) + bZ * -62f, bX, bZ, 13f, 18f, frame, 45f);
            if (SpawnBuilding("ammo_igloo/ammo_igloo.gltf", p, frame, 12.5f, 17.5f, ts, seed, i, skirtDepth: 0.8f) != null)
                _reservedZones.Add((p, 24f));
        }

        // Fuel farm (bulk tall + large tank + twins)
        Vector2 fuelAnchor = FindClearOffset(s.Pos + bX * 95f + bZ * 48f, bX, bZ, 20f, 21f, frame, 60f);
        if (SpawnBuilding("silos/silo_fuel_large.gltf", fuelAnchor, frame, 19.5f, 20.5f, ts, seed, 10, skirtDepth: 0.8f) != null)
            _reservedZones.Add((fuelAnchor, 25f));
        Vector2 twinPos = FindClearOffset(fuelAnchor + bX * -52f, bX, bZ, 15f, 10f, frame, 50f);
        if (SpawnBuilding("silos/silo_fuel_twin.gltf", twinPos, frame, 15f, 10f, ts, seed, 11, skirtDepth: 0.8f) != null)
            _reservedZones.Add((twinPos, 18f));
        Vector2 bulkPos = FindClearOffset(fuelAnchor + bZ * 46f, bX, bZ, 15.5f, 7.5f, frame, 50f);
        if (SpawnBuilding("silos/silo_bulk_tall.gltf", bulkPos, frame, 15.5f, 7.5f, ts, seed, 12, skirtDepth: 0.8f) != null)
            _reservedZones.Add((bulkPos, 18f));

        // Warehouses & logistics generator (expanded search to clear road segments and siblings)
        Vector2 wh1 = FindClearOffset(s.Pos + bX * -92f + bZ * 48f, bX, bZ, 18.8f, 32.5f, frame, 150f);
        if (SpawnBuilding("warehouses/warehouse_large.gltf", wh1, frame, 18.8f, 32.5f, ts, seed, 20, skirtDepth: 1.1f) != null)
        {
            _reservedZones.Add((wh1, 36f));
        }
        else
        {
            Basis rot90 = frame * new Basis(Vector3.Up, Mathf.Pi * 0.5f);
            Vector2 altWh = FindClearOffset(s.Pos + bX * 70f + bZ * -60f, bX, bZ, 18.8f, 32.5f, rot90, 160f);
            if (SpawnBuilding("warehouses/warehouse_large.gltf", altWh, rot90, 18.8f, 32.5f, ts, seed, 20, skirtDepth: 1.1f) != null)
                _reservedZones.Add((altWh, 36f));
        }
        Vector2 wh2 = FindClearOffset(s.Pos + bX * -18f + bZ * 62f, bX, bZ, 13.8f, 22.5f, frame, 140f);
        if (SpawnBuilding("warehouses/warehouse_medium.gltf", wh2, frame, 13.8f, 22.5f, ts, seed, 21, skirtDepth: 1.1f) != null)
            _reservedZones.Add((wh2, 26f));

        SpawnBuilding("power/diesel_generator_large.gltf", FindClearOffset(s.Pos + bX * -140f + bZ * 10f, bX, bZ, 6.8f, 2f, frame, 70f), frame, 6.8f, 2f, ts, seed, 30, skirtDepth: 0.35f);
        SpawnBuilding("perimeter/guard_tower.gltf", FindClearOffset(s.Pos + bX * 155f + bZ * -10f, bX, bZ, 3.2f, 3.2f, frame, 70f), frame, 3.2f, 3.2f, ts, seed, 31, skirtDepth: 0.5f);

        // Stacked 40ft container yard on a flat clear pocket inside the depot avoiding all buildings
        Vector2 yardPos = FindClearOffset(s.Pos + bX * 10f + bZ * 12f, bX, bZ, 16f, 16f, frame, 130f);
        var (_, yCen, _) = SamplePatchHeights(yardPos, 15f, 14f, frame);
        if (Clear(yardPos, 15f, 14f, frame, 3f) && IsOutsideReservedZones(yardPos, 15f))
        {
            Node3D yard = CargoContainerStack.CreateShoreYard(
                $"{s.Name}_Containers",
                new Vector3(yardPos.X, yCen - 0.1f, yardPos.Y),
                frame,
                rowsX: 5,
                baysZ: 3,
                maxTiers: 2,
                worldSeed: seed,
                siteKey: s.Name,
                canPlaceWorld: w3 => RoadMask(new Vector2(w3.X, w3.Z)) <= 0.25f
                    && Terrain.HeightAt(new Vector2(w3.X, w3.Z)) > 0.6f
                    && IsOutsideReservedZones(new Vector2(w3.X, w3.Z), 6f),
                sampleWorldY: w3 => Terrain.HeightAt(new Vector2(w3.X, w3.Z)) - 0.08f);
            AddChild(yard);
        }
    }

    // -------------------------------------------------------------------------
    // 4. COASTAL MISSILE BATTERY (EABO Revetments) + HILL HELIPADS
    // -------------------------------------------------------------------------

    private void PlaceMissile(TerrainGenerator.Site s, TheaterSite ts, RandomNumberGenerator rng, int seed)
    {
        Vector2 sea = WaterDir(s.Pos);
        Vector2 along = new(-sea.Y, sea.X);
        Basis seaOutPosZ = SiteAssetHooks.BasisFacingPosZ(sea); // Drive-out U mouth & Vehicle_Bay point seaward!

        for (int i = -1; i <= 1; i++)
        {
            float lat = i * 52f + rng.RandfRange(-6f, 6f);
            float fwd = (i == 0 ? 12f : -8f) + rng.RandfRange(-5f, 5f);
            Vector2 cand = FindClearOffset(s.Pos + along * lat + sea * fwd, along, sea, 12.5f, 13.5f, seaOutPosZ, 55f);
            SpawnBuilding("perimeter/revetment_u_vehicle.gltf", cand, seaOutPosZ, 12f, 13f, ts, seed, 10 + i,
                skirtDepth: 0.54f, checkRoad: true, requireLand: true, label: $"{s.Name}_revetment_{i + 2}");
        }

        Vector2 mastPos = FindClearOffset(s.Pos - sea * 45f + along * 28f, along, sea, 4.5f, 4.5f, seaOutPosZ, 50f);
        SpawnBuilding("comms/comms_mast_lattice.gltf", mastPos, seaOutPosZ, 4.2f, 4.2f, ts, seed, 20, skirtDepth: 0.5f,
            beaconColor: new Color(1.0f, 0.25f, 0.15f));

        Vector2 genPos = FindClearOffset(s.Pos - sea * 40f - along * 32f, along, sea, 3f, 2f, seaOutPosZ, 50f);
        SpawnBuilding("power/diesel_generator_mobile.gltf", genPos, seaOutPosZ, 2.8f, 1.5f, ts, seed, 21, skirtDepth: 0.35f);
    }

    private void PlaceHillIslandHelipads(
        IReadOnlyList<(Vector2 centre, Vector2 radii, float angle, char tag, TerrainGenerator.Archetype kind)> lands,
        int seed)
    {
        for (int li = 0; li < lands.Count; li++)
        {
            if (Terrain?.ActiveLayout != null && Terrain.ActiveLayout.IsLandmassOverridden(li)) continue;
            if (lands[li].kind != TerrainGenerator.Archetype.Hill) continue;
            TerrainGenerator.Site anchorSite = Terrain.Gen.Sites.Find(x => x.Landmass == li && x.Kind == TerrainGenerator.SiteKind.Missile)
                ?? Terrain.Gen.Sites.Find(x => x.Landmass == li);
            Vector2 center = anchorSite?.Pos ?? lands[li].centre;
            Basis b = new Basis(Vector3.Up, anchorSite?.Angle ?? lands[li].angle);
            var bx = new Vector2(b.X.X, b.X.Z);
            var bz = new Vector2(b.Z.X, b.Z.Z);
            Vector2 padPos = FindClearOffset(center + bz * -55f + bx * 36f, bx, bz, 16.5f, 16.5f, b, 180f);
            TheaterSite ts = anchorSite != null ? TheaterSiteRegistry.Current?.Find(anchorSite.Name) : null;
            SpawnBuilding("helipad/helipad_concrete.gltf", padPos, b, 15.8f, 15.8f, ts, seed, 700 + li,
                skirtDepth: 1.4f, label: $"hill_{li}_helipad");
        }
    }

    // -------------------------------------------------------------------------
    // 5. SHIPYARD (Drydock, Gantry Shed, Slipway, Crane, Quay)
    // -------------------------------------------------------------------------

    private void PlaceShipyard(TerrainGenerator.Site s, TheaterSite ts, int seed)
    {
        Vector2 sea = WaterDir(s.Pos);
        Vector2 along = new(-sea.Y, sea.X);
        Vector2 shore = FindShorePoint(s.Pos, sea);
        Basis seaOutPosZ = SiteAssetHooks.BasisFacingPosZ(sea);
        Basis quayBasis = SiteAssetHooks.BasisFacingPosX(-sea);   // Quay -X water face points sea; +X land
        Basis craneBasis = SiteAssetHooks.BasisFacingPosX(sea);   // Crane boom +X reaches out over water

        // Advance drydock seaward just far enough that natural sea bottom is deep under the -8.2m floor
        Vector2 dockAnchor = shore + sea * 58f;
        for (float t = 34f; t <= 88f; t += 6f)
        {
            Vector2 cand = shore + sea * t;
            if (Terrain.HeightAt(cand - sea * 45f) <= -1.0f)
            {
                dockAnchor = cand;
                break;
            }
        }
        SpawnBuilding("shipyard/drydock_graving.gltf", dockAnchor, seaOutPosZ, 24f, 76f, ts, seed, 1,
            fixedY: 0f, checkRoad: false, requireLand: false, label: $"{s.Name}_drydock");

        // Adjacent slipway ramp aligned with shoreline at waterline (Z=+3 crosses Y=0)
        Vector2 slipwayAnchor = FindShorePoint(s.Pos + along * 56f, sea) - sea * 3f;
        SpawnBuilding("shipyard/slipway_cradle.gltf", slipwayAnchor, seaOutPosZ, 8.5f, 42f, ts, seed, 2,
            fixedY: 0f, checkRoad: false, requireLand: false, label: $"{s.Name}_slipway");

        // Upland assembly shed behind quay
        Vector2 shedPos = FindClearOffset(shore - sea * 62f + along * 58f, along, sea, 14f, 29f, seaOutPosZ, 70f);
        SpawnBuilding("shipyard/shipyard_gantry_shed.gltf", shedPos, seaOutPosZ, 13.8f, 28.5f, ts, seed, 3, skirtDepth: 0.7f);

        // Quay seawall beside drydock coping + blue STS gantry crane spanning over drydock
        Vector2 quayPos = shore - sea * 2f - along * 44f;
        SpawnBuilding("pier/quay_wall_straight.gltf", quayPos, quayBasis, 8.5f, 20f, ts, seed, 4,
            fixedY: 0f, checkRoad: false, requireLand: false);
        SpawnBuilding("pier/quay_wall_straight.gltf", quayPos + along * 88f, quayBasis, 8.5f, 20f, ts, seed, 5,
            fixedY: 0f, checkRoad: false, requireLand: false);

        Vector2 cranePos = dockAnchor - along * 28f - sea * 8f;
        SpawnBuilding("cranes/crane_sts_blue.gltf", cranePos, SiteAssetHooks.BasisFacingPosX(along), 10f, 13f, ts, seed, 6,
            fixedY: 2.8f, checkRoad: false, requireLand: false);
    }

    // -------------------------------------------------------------------------
    // 6. PIER & HARBOUR & TABLE LANDING & CIVILIAN VILLAGE
    // -------------------------------------------------------------------------

    private void PlacePier(TerrainGenerator.Site s, TheaterSite ts, RandomNumberGenerator rng, int seed)
    {
        Vector2 sea = WaterDir(s.Pos);
        Vector2 along = new(-sea.Y, sea.X);
        Vector2 shore = FindShorePoint(s.Pos, sea);

        BuildQuayAndPierFinger(shore, sea, along, fingerCount: 1, ts, seed);

        Vector2 whPos = FindClearOffset(shore - sea * 62f - along * 38f, along, sea, 14f, 23f, SiteAssetHooks.BasisFacingPosZ(sea), 70f);
        SpawnBuilding("warehouses/warehouse_medium.gltf", whPos, SiteAssetHooks.BasisFacingPosZ(sea), 13.8f, 22.5f, ts, seed, 10, skirtDepth: 1.1f);
        SpawnBuilding("silos/silo_fuel_twin.gltf", FindClearOffset(shore - sea * 45f + along * 38f, along, sea, 15f, 10f, Basis.Identity, 55f),
            Basis.Identity, 14.8f, 9.5f, ts, seed, 11, skirtDepth: 0.8f);
    }

    private void PlaceHarbour(TerrainGenerator.Site s, TheaterSite ts, RandomNumberGenerator rng, int seed)
    {
        Vector2 sea = WaterDir(s.Pos);
        Vector2 along = new(-sea.Y, sea.X);
        Vector2 shore = FindShorePoint(s.Pos, sea);

        BuildQuayAndPierFinger(shore, sea, along, fingerCount: 2, ts, seed);

        // Warehouses & fuel behind harbor quay
        Basis quayRot = SiteAssetHooks.BasisFacingPosZ(sea);
        SpawnBuilding("warehouses/warehouse_medium.gltf",
            FindClearOffset(shore - sea * 52f - along * 46f, along, sea, 14f, 23f, quayRot, 70f),
            quayRot, 13.8f, 22.5f, ts, seed, 30, skirtDepth: 1.1f);
        SpawnBuilding("silos/silo_fuel_twin.gltf",
            FindClearOffset(shore - sea * 56f + along * 58f, along, sea, 15f, 10f, quayRot, 70f),
            quayRot, 14.8f, 9.5f, ts, seed, 31, skirtDepth: 0.8f);

        // Shore container yard behind central quay
        Vector2 yardPos = FindClearOffset(shore - sea * 62f + along * 6f, along, sea, 20f, 18f, quayRot, 70f);
        var (yMin, yCen, yMax) = SamplePatchHeights(yardPos, 15f, 14f, quayRot);
        if (yMax - yMin <= 1.6f && Clear(yardPos, 15f, 14f, quayRot, 3f))
        {
            AddChild(CargoContainerStack.CreateShoreYard(
                $"{s.Name}_HarbourContainers",
                new Vector3(yardPos.X, yCen - 0.1f, yardPos.Y),
                quayRot, rowsX: 6, baysZ: 3, maxTiers: 2, worldSeed: seed, siteKey: s.Name,
                canPlaceWorld: w3 => RoadMask(new Vector2(w3.X, w3.Z)) <= 0.25f && Terrain.HeightAt(new Vector2(w3.X, w3.Z)) > 0.6f));
        }

        // Dumb fuel barge moored parallel beside the pier basin (safe water depth < -3.0m)
        Vector2 bargePos = shore + sea * 55f + along * 45f;
        if (Terrain.HeightAt(bargePos) < -3.0f)
        {
            SpawnProp("maritime/fuel_barge_dumb.gltf", new Vector3(bargePos.X, 0f, bargePos.Y),
                SiteAssetHooks.BasisFacingNegZ(sea), ts, seed, 35,
                beaconColor: new Color(1.0f, 0.7f, 0.2f), label: $"{s.Name}_fuel_barge", visibilityEndM: 4500f, heaveOnWater: true);
        }

        // Flanking breakwaters protecting harbor entrance while leaving >=320m navigation channel open
        PlaceHarbourBreakwaters(shore, sea, along, ts, seed);

        // Prominent harbor headland lighthouse
        TryPlaceHarbourLighthouse(shore, sea, along, ts, seed);

        // Harbor approach red/green buoys
        PlaceBuoyPair(shore + sea * 360f, sea, along, halfGateM: 125f, seed, 300);
        PlaceBuoyPair(shore + sea * 760f, sea, along, halfGateM: 155f, seed, 302);

        // Adjacent neutral civilian fishing cluster on sheltered flank outside military pier
        PlaceCivilianFishingCove(shore + along * 280f, along, sea, s.Landmass, ts, rng, seed, 400);
    }

    private void PlaceTableLanding(TerrainGenerator.Site s, TheaterSite ts, RandomNumberGenerator rng, int seed)
    {
        Vector2 sea = WaterDir(s.Pos);
        Vector2 along = new(-sea.Y, sea.X);
        Vector2 shore = FindShorePoint(s.Pos, sea);

        // Wooden fishing jetty reaching out into cove; harbor_tug snapped to Moor_Point_1
        Node3D jetty = SpawnBuilding("civilian/fishing_jetty_wood.gltf", shore + sea * 10f,
            SiteAssetHooks.BasisFacingNegZ(sea), 2.5f, 10f, ts, seed, 1,
            fixedY: 0f, checkRoad: false, requireLand: false, label: $"{s.Name}_jetty", markNeutral: true);
        SnapTugToJettyMoor(jetty, SiteAssetHooks.BasisFacingNegZ(sea), s.Landmass, ts, seed, 2);

        // Nearby neutral coastal cottages
        PlaceCoastalHouseCluster(shore - sea * 28f, along, sea, count: 3, s.Landmass, ts, rng, seed, 10);
    }

    private void PlacePlateauOutpost(TerrainGenerator.Site s, TheaterSite ts, RandomNumberGenerator rng, int seed)
    {
        Basis rot = new Basis(Vector3.Up, s.Angle);
        var bX = new Vector2(rot.X.X, rot.X.Z);
        var bZ = new Vector2(rot.Z.X, rot.Z.Z);
        Vector2 sea = WaterDir(s.Pos);

        SpawnBuilding("helipad/helipad_concrete.gltf", FindClearOffset(s.Pos - bX * 26f, bX, bZ, 16f, 16f, rot, 75f),
            rot, 15.8f, 15.8f, ts, seed, 1, skirtDepth: 1.4f, label: $"{s.Name}_helipad");
        SpawnBuilding("comms/comms_mast_lattice.gltf", FindClearOffset(s.Pos + bX * 26f, bX, bZ, 5f, 5f, rot, 60f),
            rot, 4.2f, 4.2f, ts, seed, 2, skirtDepth: 0.5f, beaconColor: new Color(1.0f, 0.25f, 0.15f));
        SpawnBuilding("comms/satcom_terminal_iso.gltf", FindClearOffset(s.Pos + bX * 14f + bZ * -24f, bX, bZ, 6f, 4.5f, rot, 60f),
            SiteAssetHooks.BasisFacingNegZ(sea), 5.5f, 4f, ts, seed, 3, skirtDepth: 0.5f);
        SpawnBuilding("residential/barracks_small.gltf", FindClearOffset(s.Pos + bZ * 30f, bX, bZ, 11f, 8f, rot, 70f),
            rot, 10.5f, 7.5f, ts, seed, 4, skirtDepth: 0.8f);
        SpawnBuilding("power/diesel_generator_mobile.gltf", FindClearOffset(s.Pos + bX * 36f + bZ * 18f, bX, bZ, 3f, 2f, rot, 50f),
            rot, 2.8f, 1.5f, ts, seed, 5, skirtDepth: 0.35f);
    }

    private void BuildQuayAndPierFinger(Vector2 shore, Vector2 sea, Vector2 along, int fingerCount, TheaterSite ts, int seed)
    {
        Basis quayBasis = SiteAssetHooks.BasisFacingPosX(-sea);   // -X faces sea, +X land
        Basis pierBasis = SiteAssetHooks.BasisFacingNegZ(sea);    // -Z extends seaward
        Basis craneSeaOut = SiteAssetHooks.BasisFacingPosX(sea);  // boom +X reaches over water

        Vector2 quayAnchor = shore - sea * 2f;
        for (int i = -1; i <= 1; i++)
        {
            SpawnBuilding("pier/quay_wall_straight.gltf", quayAnchor + along * (i * 40f), quayBasis, 8.5f, 20f,
                ts, seed, 100 + i, fixedY: 0f, checkRoad: false, requireLand: false);
        }
        SpawnBuilding("pier/quay_wall_corner.gltf", quayAnchor + along * 68f, quayBasis, 8.5f, 8.5f,
            ts, seed, 105, fixedY: 0f, checkRoad: false, requireLand: false);

        // Crane on quay wall reaching out over moored water side
        SpawnBuilding("cranes/crane_sts_orange.gltf", quayAnchor + along * -35f - sea * 1f, craneSeaOut, 10f, 13f,
            ts, seed, 110, fixedY: 2.6f, checkRoad: false, requireLand: false);

        // Concrete pier fingers projecting straight seaward from quay coping
        for (int f = 0; f < fingerCount; f++)
        {
            float latOff = fingerCount == 1 ? 0f : (f == 0 ? -10f : 90f);
            Vector2 fBase = quayAnchor + along * latOff + sea * 24f;
            SpawnBuilding("pier/pier_straight.gltf", fBase, pierBasis, 15f, 20f, ts, seed, 120 + f * 4,
                fixedY: 0f, checkRoad: false, requireLand: false);
            SpawnBuilding("pier/pier_straight.gltf", fBase + sea * 40f, pierBasis, 15f, 20f, ts, seed, 121 + f * 4,
                fixedY: 0f, checkRoad: false, requireLand: false);
            SpawnBuilding("pier/pier_endcap.gltf", fBase + sea * 70f, pierBasis, 15f, 11f, ts, seed, 122 + f * 4,
                fixedY: 0f, checkRoad: false, requireLand: false);

            // Straddling container gantry crane on finger deck reaching out across berth
            string craneAsset = (f % 2 == 0) ? "cranes/crane_sts_blue.gltf" : "cranes/crane_sts_orange.gltf";
            SpawnBuilding(craneAsset, fBase + sea * 22f, SiteAssetHooks.BasisFacingPosX(along), 10f, 13f,
                ts, seed, 123 + f * 4, fixedY: 2.6f, checkRoad: false, requireLand: false);
        }
    }

    private void PlaceHarbourBreakwaters(Vector2 shore, Vector2 sea, Vector2 along, TheaterSite ts, int seed)
    {
        for (int side = -1; side <= 1; side += 2)
        {
            Vector2 rootWater = DeepWaterPoint(shore + along * (side * 225f) + sea * 195f, sea, minDepthM: 2.0f, maxDist: 200f);
            if (Terrain.HeightAt(rootWater) > -1.2f) continue;

            // Project inward across harbor mouth leaving central >=280m navigation channel clear
            Vector2 dir = (sea * 0.56f - along * (side * 0.83f)).Normalized();
            Basis bwBasis = SiteAssetHooks.BasisFacingNegZ(dir);
            Vector2 localMinusX = -new Vector2(bwBasis.X.X, bwBasis.X.Z);
            if (localMinusX.Dot(sea) < 0f)
                bwBasis = SiteAssetHooks.BasisFacingNegZ(-dir);

            int segs = 5;
            for (int i = 0; i < segs; i++)
            {
                Vector2 segPos = rootWater + dir * (i * 20f);
                if (Terrain.HeightAt(segPos) > -0.8f) continue;
                SpawnProp("maritime/breakwater_straight_20m.gltf", new Vector3(segPos.X, 0f, segPos.Y),
                    bwBasis, ts, seed, 200 + side * 20 + i, visibilityEndM: 7500f);
            }

            Vector2 tipPos = rootWater + dir * (segs * 20f - 8f);
            if (Terrain.HeightAt(tipPos) <= -0.8f)
            {
                Color capColor = side < 0 ? new Color(1.0f, 0.22f, 0.15f) : new Color(0.22f, 1.0f, 0.35f);
                SpawnProp("maritime/breakwater_endcap.gltf", new Vector3(tipPos.X, 0f, tipPos.Y),
                    SiteAssetHooks.BasisFacingNegZ(dir), ts, seed, 250 + side, beaconColor: capColor, visibilityEndM: 8000f);
            }
        }
    }

    private void TryPlaceHarbourLighthouse(Vector2 shore, Vector2 sea, Vector2 along, TheaterSite ts, int seed)
    {
        for (int side = -1; side <= 1; side += 2)
        {
            for (float dist = 160f; dist <= 520f; dist += 45f)
            {
                Vector2 cand = FindShorePoint(shore + along * (side * dist) + sea * 80f, sea, 420f) - sea * 14f;
                float h = Terrain.HeightAt(cand);
                if (h < 1.5f || h > 14f) continue;
                if (TooCloseToExistingLighthouse(cand, 2500f)) continue;

                var (hMin, hCen, hMax) = SamplePatchHeights(cand, 9f, 9f, Basis.Identity);
                if (hMax - hMin > 3.2f) continue;

                Vector3 worldPos = new(cand.X, hMin - 0.15f, cand.Y);
                Node3D lh = SpawnProp("maritime/coastal_lighthouse.gltf", worldPos, Basis.Identity,
                    ts, seed, 500 + side, beaconColor: new Color(1.0f, 0.92f, 0.65f),
                    label: "Coastal_Lighthouse", visibilityEndM: 12000f);
                if (lh != null)
                {
                    AttachLandmarkRadarEcho(lh, "Coastal Lighthouse", 1400f, 28f);
                    _placedLighthouses.Add(cand);
                    return;
                }
            }
        }
    }

    private bool TooCloseToExistingLighthouse(Vector2 cand, float minSepM)
    {
        foreach (Vector2 existing in _placedLighthouses)
        {
            if (cand.DistanceSquaredTo(existing) < minSepM * minSepM)
                return true;
        }
        return false;
    }

    private void PlaceCivilianFishingCove(
        Vector2 approxShore,
        Vector2 along,
        Vector2 sea,
        int landmass,
        TheaterSite ts,
        RandomNumberGenerator rng,
        int seed,
        int saltBase)
    {
        Vector2 coveShore = FindShorePoint(approxShore - sea * 160f, sea, 420f);
        if (Terrain.HeightAt(coveShore - sea * 20f) < 1f) return;

        Basis jettyBasis = SiteAssetHooks.BasisFacingNegZ(sea);
        Node3D jetty = SpawnBuilding("civilian/fishing_jetty_wood.gltf", coveShore + sea * 10f, jettyBasis,
            2.5f, 10f, null, seed, saltBase, fixedY: 0f, checkRoad: false, requireLand: false,
            label: $"civilian_jetty_{saltBase}", markNeutral: true, neutralRadiusM: 24f);
        SnapTugToJettyMoor(jetty, jettyBasis, landmass, null, seed, saltBase + 1);
        PlaceCoastalHouseCluster(coveShore - sea * 26f, along, sea, 3, landmass, null, rng, seed, saltBase + 10);
    }

    private void SnapTugToJettyMoor(Node3D jetty, Basis defaultBasis, int landmass, TheaterSite ts, int seed, int salt)
    {
        if (jetty == null) return;
        Node3D moor = jetty.FindChild("Moor_Point_1", recursive: true, owned: false) as Node3D
            ?? jetty.FindChild("Moor_Point_2", recursive: true, owned: false) as Node3D;
        if (moor == null) return;

        Vector3 wPos = moor.GlobalPosition with { Y = 0f };
        if (Terrain.HeightAt(new Vector2(wPos.X, wPos.Z)) > -0.8f)
        {
            Node3D alt = jetty.FindChild("Moor_Point_2", recursive: true, owned: false) as Node3D;
            if (alt != null) wPos = alt.GlobalPosition with { Y = 0f };
        }

        SpawnBuilding("civilian/harbor_tug_small.gltf", new Vector2(wPos.X, wPos.Z), defaultBasis,
            3f, 8f, ts, seed, salt, fixedY: 0f, checkRoad: false, requireLand: false,
            label: $"harbor_tug_{salt}", visibilityEndM: 4500f, markNeutral: true, neutralRadiusM: 18f);
    }

    private void PlaceCoastalHouseCluster(
        Vector2 anchor,
        Vector2 along,
        Vector2 sea,
        int count,
        int landmass,
        TheaterSite ts,
        RandomNumberGenerator rng,
        int seed,
        int saltBase)
    {
        Basis rot = SiteAssetHooks.BasisFacingNegZ(sea);
        for (int i = 0; i < count; i++)
        {
            Vector2 guess = anchor + along * ((i - (count - 1) * 0.5f) * 24f) - sea * rng.RandfRange(4f, 18f);
            Vector2 pos = FindClearOffset(guess, along, sea, 7f, 6f, rot, 45f);
            string house = (i % 2 == 0) ? "civilian/coastal_house_small.gltf" : "civilian/coastal_house_med.gltf";
            float hx = (i % 2 == 0) ? 5.2f : 6.4f;
            float hz = (i % 2 == 0) ? 4.4f : 4.8f;
            SpawnBuilding(house, pos, rot, hx, hz, ts, seed, saltBase + i, skirtDepth: 0.6f,
                label: $"coastal_house_{saltBase + i}", visibilityEndM: 4000f, markNeutral: true, neutralRadiusM: 18f);
        }
    }

    // -------------------------------------------------------------------------
    // 7. MARITIME BUOYS & OPEN-WATER OFFSHORE PLATFORM
    // -------------------------------------------------------------------------

    private void PlaceChokepointChannelBuoys(
        IReadOnlyList<(Vector2 centre, Vector2 radii, float angle, char tag, TerrainGenerator.Archetype kind)> lands,
        int seed)
    {
        // Place lateral buoy gates in major inter-island straits between the two large/central landmasses
        for (int i = 0; i < Math.Min(lands.Count, 3); i++)
        {
            for (int j = i + 1; j < Math.Min(lands.Count, 4); j++)
            {
                Vector2 mid = (lands[i].centre + lands[j].centre) * 0.5f;
                if (Terrain.HeightAt(mid) > -10f) continue;

                Vector2 axis = lands[j].centre - lands[i].centre;
                if (axis.LengthSquared() < 1f) continue;
                Vector2 channelDir = new(-axis.Y, axis.X);
                channelDir = channelDir.Normalized();
                Vector2 gateNormal = axis.Normalized();
                PlaceBuoyPair(mid, channelDir, gateNormal, halfGateM: 280f, seed, 800 + i * 10 + j);
            }
        }
    }

    private void PlaceBuoyPair(Vector2 center, Vector2 channelDir, Vector2 lateralNormal, float halfGateM, int seed, int salt)
    {
        for (int side = -1; side <= 1; side += 2)
        {
            Vector2 p = center + lateralNormal * (side * halfGateM);
            if (Terrain.HeightAt(p) > -4.5f) continue;

            string asset = side < 0 ? "maritime/buoy_channel_red.gltf" : "maritime/buoy_channel_green.gltf";
            Color glow = side < 0 ? new Color(1.0f, 0.2f, 0.14f) : new Color(0.2f, 1.0f, 0.35f);
            SpawnProp(asset, new Vector3(p.X, 0f, p.Y), SiteAssetHooks.BasisFacingNegZ(channelDir),
                null, seed, salt + (side > 0 ? 1 : 0), beaconColor: glow,
                label: side < 0 ? $"BuoyRed_{salt}" : $"BuoyGreen_{salt}", visibilityEndM: 4800f, heaveOnWater: true);
        }
    }

    private void PlaceOffshorePlatform(
        IReadOnlyList<(Vector2 centre, Vector2 radii, float angle, char tag, TerrainGenerator.Archetype kind)> lands,
        int seed)
    {
        var rng = SiteAssetHooks.MakeRng(seed, "offshore_platform");
        Vector2 chosen = Vector2.Zero;
        bool found = false;

        // Pick open-water position clear of central anchorage (-400,0 r=1900) and all landmasses.
        for (int attempt = 0; attempt < 48; attempt++)
        {
            float angle = rng.RandfRange(0f, Mathf.Tau);
            float dist = rng.RandfRange(3400f, 8200f);
            Vector2 cand = new(MathF.Cos(angle) * dist, MathF.Sin(angle) * dist);
            if (cand.DistanceTo(new Vector2(-400f, 0f)) < 2700f) continue;
            if (Terrain.HeightAt(cand) > -26f) continue;

            bool tooCloseToLand = false;
            foreach (var l in lands)
            {
                float safeR = MathF.Max(l.radii.X, l.radii.Y) + 1800f;
                if (cand.DistanceTo(l.centre) < safeR)
                {
                    tooCloseToLand = true;
                    break;
                }
            }
            if (tooCloseToLand) continue;

            chosen = cand;
            found = true;
            break;
        }
        if (!found) return;

        Node3D rig = SpawnProp("maritime/offshore_platform.gltf", new Vector3(chosen.X, 0f, chosen.Y),
            new Basis(Vector3.Up, rng.RandfRange(0f, Mathf.Tau)),
            null, seed, 900, beaconColor: new Color(1.0f, 0.25f, 0.15f),
            label: "Offshore_Platform", visibilityEndM: 14000f, heaveOnWater: false);
        if (rig != null)
            AttachLandmarkRadarEcho(rig, "Offshore Platform", 3600f, 42.8f);
    }

    private static void AttachLandmarkRadarEcho(Node3D body, string contactName, float rcsM2, float heightM)
    {
        var echoSettings = new RadarEchoSettings
        {
            ContactName = contactName,
            CrossSection = rcsM2,
            BowOnFactor = 0.9f,
            Height = heightM,
            TypicalSpeed = 0f,
        };
        RadarEcho.Attach(body, echoSettings, ship: null, side: -1);
    }

    // -------------------------------------------------------------------------
    // Utility Helpers
    // -------------------------------------------------------------------------

    private void PlacePerimeterFenceRun(
        Vector2 start,
        Vector2 dir,
        int segments,
        Basis basis,
        TheaterSite ts,
        int seed,
        int saltBase,
        bool withCorners = false)
    {
        Vector2 nDir = dir.Normalized();
        Vector2 step = nDir * 20f;
        for (int i = 0; i < segments; i++)
        {
            Vector2 p = start + step * i;
            if (!Clear(p, 10f, 1.5f, basis, 2f, requireLand: true)) continue;
            var (hMin, _, hMax) = SamplePatchHeights(p, 9.5f, 1f, basis);
            if (hMax - hMin > 1.8f) continue;
            SpawnBuilding("perimeter/fence_straight_20m.gltf", p, basis, 10f, 1f, ts, seed, saltBase + i,
                skirtDepth: 0.4f, checkRoad: false, requireLand: true, visibilityEndM: 1600f);
        }
        if (withCorners && segments > 0)
        {
            Vector2 cStart = start - nDir * 10f;
            if (Clear(cStart, 5f, 5f, basis, 2f, requireLand: true))
            {
                SpawnBuilding("perimeter/fence_corner_90.gltf", cStart, basis, 5f, 5f, ts, seed, saltBase + 90,
                    skirtDepth: 0.4f, checkRoad: false, requireLand: true, visibilityEndM: 1600f);
            }
            Vector2 cEnd = start + step * (segments - 1) + nDir * 10f;
            if (Clear(cEnd, 5f, 5f, basis, 2f, requireLand: true))
            {
                SpawnBuilding("perimeter/fence_corner_90.gltf", cEnd, basis * new Basis(Vector3.Up, -Mathf.Pi * 0.5f),
                    5f, 5f, ts, seed, saltBase + 91, skirtDepth: 0.4f, checkRoad: false, requireLand: true, visibilityEndM: 1600f);
            }
        }
    }

    private Vector2 FindClearOffset(Vector2 guess, Vector2 bX, Vector2 bZ, float hx, float hz, Basis basis, float maxSearchM)
    {
        float resPad = MathF.Max(hx, hz) * 0.85f;
        if (Clear(guess, hx, hz, basis, 4f, requireLand: true) && IsOutsideReservedZones(guess, resPad))
            return guess;
        for (float r = 18f; r <= maxSearchM; r += 18f)
        {
            for (int a = 0; a < 8; a++)
            {
                float ang = a * Mathf.Tau / 8f;
                Vector2 c = guess + bX * (MathF.Cos(ang) * r) + bZ * (MathF.Sin(ang) * r);
                if (Clear(c, hx, hz, basis, 4f, requireLand: true) && IsOutsideReservedZones(c, resPad))
                    return c;
            }
        }
        return guess;
    }
}
