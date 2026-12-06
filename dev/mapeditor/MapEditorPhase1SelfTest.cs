using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using NavalWargame.Aircraft.Airbase;
using NavalWargame.Weapons;
using NavalWargame.World;
using NavalWargame.World.Editor;
using NavalWargame.World.Scenarios;
using NavalWargame.World.Theater;

namespace NavalWargame.Dev.MapEditor;

/// <summary>
/// Headless verification gate for Slice 7 Phase 1 (IslandAssetCatalog, IslandLayoutDefinition,
/// IslandLayoutLoader, TerrainGrader, SnapEngine, LayoutUndoStack, and TheaterSiteRegistry binding):
///   <c>godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --mapeditor-p1-selftest</c>
/// </summary>
public static class MapEditorPhase1SelfTest
{
    private const string TempLayoutPath = "user://mapeditor_p1_selftest_layout.json";

    private static int _fails;

    private static void Check(bool ok, string what)
    {
        GD.Print($"{(ok ? "  ok  " : "  FAIL")} {what}");
        if (!ok) _fails++;
    }

    public static async void Run(SceneTree tree)
    {
        _fails = 0;
        GD.Print("=== MAP EDITOR PHASE 1 SELFTEST (--mapeditor-p1-selftest) ===");

        if (tree.CurrentScene != null)
            tree.CurrentScene.ProcessMode = Node.ProcessModeEnum.Disabled;

        try
        {
            PartA();
            await PartB(tree);
        }
        catch (Exception e)
        {
            GD.Print("  FAIL exception: " + e);
            _fails++;
        }
        finally
        {
            CleanupTempFile(TempLayoutPath);
            ScenarioLoader.RestoreDefaultRulesAndState();
        }

        GD.Print(_fails == 0 ? "MAP EDITOR PHASE 1 SELFTEST PASS" : $"MAP EDITOR PHASE 1 SELFTEST FAILED ({_fails})");
        GameQuit.Request(tree, _fails == 0 ? 0 : 1);
    }

    // -------------------------------------------------------------------------
    // Part A: Pure Math (Catalog, TerrainGrader, SnapEngine, LayoutUndoStack)
    // -------------------------------------------------------------------------
    private static void PartA()
    {
        GD.Print("--- A: pure catalog, TerrainGrader, SnapEngine & LayoutUndoStack ---");

        // 1. Asset catalog completeness against disk .gltf assets
        string projRoot = ProjectSettings.GlobalizePath("res://");
        var diskGltfs = new List<string>();
        foreach (string sub in new[] { "assets/buildings", "assets/props" })
        {
            string absSub = Path.Combine(projRoot, sub);
            if (Directory.Exists(absSub))
                diskGltfs.AddRange(Directory.GetFiles(absSub, "*.gltf", SearchOption.AllDirectories));
        }

        int missingFromCatalog = 0;
        foreach (string abs in diskGltfs)
        {
            string rel = "res://" + Path.GetRelativePath(projRoot, abs).Replace('\\', '/');
            if (!IslandAssetCatalog.TryGet(rel, out var entry) || entry.FootprintSize.X <= 0f || entry.FootprintSize.Y <= 0f)
            {
                GD.Print($"    missing or invalid catalog entry: {rel}");
                missingFromCatalog++;
            }
        }
        Check(diskGltfs.Count >= 75 && missingFromCatalog == 0,
            $"IslandAssetCatalog covers all {diskGltfs.Count} .gltf assets under buildings/ and props/");

        var helipadEntry = IslandAssetCatalog.Resolve("helipad_concrete");
        var ammoEntry = IslandAssetCatalog.Resolve("ammo_igloo");
        var radomeEntry = IslandAssetCatalog.Resolve("radome_tower_tall");
        var pierEntry = IslandAssetCatalog.Resolve("pier_straight");
        var buoyEntry = IslandAssetCatalog.Resolve("buoy_channel_red");

        Check(helipadEntry.Domain == PlacementDomain.Land && MathF.Abs(helipadEntry.MaxSlopeDeg - 5f) < 0.01f && helipadEntry.AutoFlattenPad,
            "helipad_concrete catalog metadata (Land, MaxSlope 5 deg, AutoFlattenPad=true)");
        Check(ammoEntry.DefaultSiteRole == SiteRole.Depot && MathF.Abs(ammoEntry.MaxSlopeDeg - 14f) < 0.01f,
            "ammo_igloo catalog metadata (Depot, MaxSlope 14 deg)");
        Check(radomeEntry.DefaultSiteRole == SiteRole.Radar && pierEntry.Domain == PlacementDomain.Waterline && pierEntry.DefaultSiteRole == SiteRole.Pier,
            "radome_tower_tall (Radar) & pier_straight (Waterline/Pier) metadata");

        // 2. TerrainGrader: flatten 20 deg slope inside HalfExtents + smooth C1 cosine blend outside
        const int res = 256;
        const float worldSize = 512f; // 2 m/texel
        float slopeTan = MathF.Tan(Mathf.DegToRad(20f));
        float BaseSlopeFn(Vector2 xz) => slopeTan * xz.X + 18f;

        var baseGrid = new float[res * res];
        float cell = worldSize / res;
        for (int z = 0; z < res; z++)
        for (int x = 0; x < res; x++)
        {
            float wx = -worldSize * 0.5f + (x + 0.5f) * cell;
            float wz = -worldSize * 0.5f + (z + 0.5f) * cell;
            baseGrid[z * res + x] = BaseSlopeFn(new Vector2(wx, wz));
        }

        var pad = new PadGrade
        {
            Id = "pad_test",
            Center = new Vector2(12f, -16f),
            HalfExtents = new Vector2(20f, 14f),
            TargetHeight = 25f,
            BlendRadius = 28f,
            YawDeg = 35f,
        };
        var gradedGrid = (float[])baseGrid.Clone();
        TerrainGrader.ApplyPadToGrid(gradedGrid, res, worldSize, pad);

        TerrainGrader.LocalAxesXZ(pad.YawDeg, out Vector2 ax, out Vector2 az);
        float maxCoreErr = 0f;
        for (int sx = -1; sx <= 1; sx++)
        for (int sz = -1; sz <= 1; sz++)
        {
            Vector2 pt = (Vector2)pad.Center + ax * (pad.HalfExtents.X * 0.85f * sx) + az * (pad.HalfExtents.Y * 0.85f * sz);
            float h = TerrainGrader.SampleGridBilinear(gradedGrid, res, worldSize, pt);
            maxCoreErr = MathF.Max(maxCoreErr, MathF.Abs(h - pad.TargetHeight));
        }
        Check(maxCoreErr < 0.02f, $"TerrainGrader flattens 20° slope inside rotated HalfExtents (maxErr={maxCoreErr:0.0000}m)");

        // Verify smooth C1 cosine blend outside (monotone weight transition & untouched beyond BlendRadius)
        Vector2 b25 = (Vector2)pad.Center + ax * (pad.HalfExtents.X + pad.BlendRadius * 0.25f);
        Vector2 b50 = (Vector2)pad.Center + ax * (pad.HalfExtents.X + pad.BlendRadius * 0.50f);
        Vector2 b75 = (Vector2)pad.Center + ax * (pad.HalfExtents.X + pad.BlendRadius * 0.75f);
        Vector2 farPt = (Vector2)pad.Center + ax * (pad.HalfExtents.X + pad.BlendRadius + 10f);

        float w25 = TerrainGrader.ComputeBlendWeight(b25, pad);
        float w50 = TerrainGrader.ComputeBlendWeight(b50, pad);
        float w75 = TerrainGrader.ComputeBlendWeight(b75, pad);
        float h50 = TerrainGrader.SampleGridBilinear(gradedGrid, res, worldSize, b50);
        float expH50 = Mathf.Lerp(BaseSlopeFn(b50), pad.TargetHeight, 0.5f);
        float hFar = TerrainGrader.SampleGridBilinear(gradedGrid, res, worldSize, farPt);
        float expFar = BaseSlopeFn(farPt);

        Check(w25 > w50 && w50 > w75 && MathF.Abs(w50 - 0.5f) < 1e-4f
            && MathF.Abs(h50 - expH50) < 0.05f && MathF.Abs(hFar - expFar) < 0.02f,
            $"TerrainGrader C1 cosine blend outside (w25={w25:0.000}, w50={w50:0.000}, w75={w75:0.000}, h50Err={MathF.Abs(h50 - expH50):0.000}m)");

        // Undo recompute restores exact 20 deg slope
        var undoneGrid = new float[res * res];
        TerrainGrader.RecomputeGrid(undoneGrid, baseGrid, res, worldSize, Array.Empty<PadGrade>());
        float maxUndoDiff = 0f;
        for (int i = 0; i < baseGrid.Length; i++)
            maxUndoDiff = MathF.Max(maxUndoDiff, MathF.Abs(undoneGrid[i] - baseGrid[i]));
        Check(maxUndoDiff < 1e-6f, "TerrainGrader.RecomputeGrid restores exact base heightmap on pad undo");

        // 3. SnapEngine.ValidatePlacement
        // Profile along X:
        //   x <= -220: steep 20 deg cliff rising west
        //   -220 < x <= -80: flat 12 m bench
        //   -80 < x <= 0: gentle 8 deg slope down to shoreline (x=0, h=0)
        //   x > 0: seabed sloping at -0.15 * x down to -60 m
        float AnalyticShore(Vector2 xz)
        {
            float x = xz.X;
            if (x <= -220f) return 12f + (-220f - x) * MathF.Tan(Mathf.DegToRad(20f));
            if (x <= -80f) return 12f;
            if (x <= 0f) return (-x / 80f) * 12f; // 12/80 = 0.15 => ~8.5 deg
            return MathF.Max(-60f, -x * 0.15f);
        }

        var inWater = SnapEngine.ValidatePlacement(ammoEntry, new Vector3(80f, 0f, 0f), 0f, AnalyticShore);
        Check(!inWater.valid && inWater.reason.Contains("WATER", StringComparison.OrdinalIgnoreCase),
            $"SnapEngine rejects land building in water ({inWater.reason})");

        var onCliff = SnapEngine.ValidatePlacement(ammoEntry, new Vector3(-350f, 0f, 0f), 0f, AnalyticShore);
        Check(!onCliff.valid && onCliff.reason.Contains("TOO STEEP", StringComparison.OrdinalIgnoreCase),
            $"SnapEngine rejects land building on 20° cliff ({onCliff.reason})");

        var heloOn8Deg = SnapEngine.ValidatePlacement(helipadEntry, new Vector3(-40f, 0f, 0f), 0f, AnalyticShore);
        Check(!heloOn8Deg.valid && heloOn8Deg.reason.Contains("TOO STEEP", StringComparison.OrdinalIgnoreCase),
            $"SnapEngine rejects helipad (>5°) on 8.5° slope ({heloOn8Deg.reason})");

        var flatPad = TerrainGrader.CreatePadForBuilding(helipadEntry, new Vector2(-40f, 0f), 0f, 6f);
        var heloAfterGrade = SnapEngine.ValidatePlacement(
            helipadEntry,
            new Vector3(-40f, 0f, 0f),
            0f,
            xz => TerrainGrader.EvaluateHeightAt(xz, AnalyticShore(xz), flatPad));
        Check(heloAfterGrade.valid && MathF.Abs(heloAfterGrade.snappedPos.Y - 6f) < 0.01f,
            $"SnapEngine accepts helipad after TerrainGrader flattens pad (y={heloAfterGrade.snappedPos.Y:0.0}m)");

        var pierAtShore = SnapEngine.ValidatePlacement(pierEntry, new Vector3(16f, 12f, 0f), 90f, AnalyticShore);
        Check(pierAtShore.valid && MathF.Abs(pierAtShore.snappedPos.Y) < 1e-4f,
            $"SnapEngine accepts waterline pier at shore and snaps Y=0 ({pierAtShore.snappedPos})");

        var pierInland = SnapEngine.ValidatePlacement(pierEntry, new Vector3(-150f, 0f, 0f), 0f, AnalyticShore);
        var pierDeepSea = SnapEngine.ValidatePlacement(pierEntry, new Vector3(450f, 0f, 0f), 0f, AnalyticShore);
        Check(!pierInland.valid && !pierDeepSea.valid,
            $"SnapEngine rejects pier inland ({pierInland.reason}) and deep sea ({pierDeepSea.reason})");

        var buoyOk = SnapEngine.ValidatePlacement(buoyEntry, new Vector3(80f, 5f, 0f), 0f, AnalyticShore);
        var buoyLand = SnapEngine.ValidatePlacement(buoyEntry, new Vector3(-150f, 0f, 0f), 0f, AnalyticShore);
        Check(buoyOk.valid && MathF.Abs(buoyOk.snappedPos.Y) < 1e-4f && !buoyLand.valid,
            "SnapEngine validates OpenWater buoy in water vs rejects on land");

        // OBB overlap & grid/angle snap checks
        var placedList = new List<PlacedBuildingSpec>
        {
            new()
            {
                Id = "existing_1",
                AssetPath = ammoEntry.AssetPath,
                Position = new Vec3Spec(-150f, 12f, 0f),
                YawDeg = 30f,
                SiteRole = SiteRole.Depot,
                Side = 0,
            },
        };
        var overlapping = SnapEngine.ValidatePlacement(
            IslandAssetCatalog.Resolve("barracks_large"),
            new Vector3(-138f, 12f, 8f),
            45f,
            AnalyticShore,
            placedList);
        var clearAdjacent = SnapEngine.ValidatePlacement(
            IslandAssetCatalog.Resolve("barracks_small"),
            new Vector3(-150f, 12f, 45f),
            12f,
            AnalyticShore,
            placedList,
            new SnapOptions { GridStepM = 5f, SnapAngleStepDeg = 15f });
        Check(!overlapping.valid && overlapping.reason.Contains("OVERLAP", StringComparison.OrdinalIgnoreCase),
            $"SnapEngine rejects rotated OBB overlap ({overlapping.reason})");
        Check(clearAdjacent.valid && MathF.Abs(clearAdjacent.snappedYawDeg - 15f) < 0.01f,
            $"SnapEngine accepts non-overlapping placement & snaps yaw/grid (yaw={clearAdjacent.snappedYawDeg:0.#}°)");

        // 4. LayoutUndoStack undo/redo exact state restoration
        var layout = new IslandLayoutDefinition { BaseMapSeed = 11 };
        var stack = new LayoutUndoStack();

        var pad1 = TerrainGrader.CreatePadForBuilding(helipadEntry, new Vector2(-120f, 20f), 0f, 12f, id: "pad_1");
        var b1 = new PlacedBuildingSpec
        {
            Id = "bld_1",
            AssetPath = helipadEntry.AssetPath,
            Position = new Vec3Spec(-120f, 12f, 20f),
            YawDeg = 0f,
            SiteRole = SiteRole.Airfield,
            Side = 0,
            PadGradeId = "pad_1",
        };
        var b2 = new PlacedBuildingSpec
        {
            Id = "bld_2",
            AssetPath = ammoEntry.AssetPath,
            Position = new Vec3Spec(-180f, 12f, -30f),
            YawDeg = 90f,
            SiteRole = SiteRole.Depot,
            Side = 0,
        };

        stack.Execute(new AddBuildingCommand(b1, pad1), layout);
        stack.Execute(new AddBuildingCommand(b2), layout);
        stack.Execute(new MoveOrRotateBuildingCommand("bld_2", b2.Position, b2.YawDeg, new Vec3Spec(-190f, 12f, -35f), 135f), layout);
        stack.Execute(new RemoveBuildingCommand("bld_1"), layout);

        Check(layout.Buildings.Count == 1 && layout.PadGrades.Count == 0
            && MathF.Abs(layout.Buildings[0].Position.X - (-190f)) < 1e-4f
            && MathF.Abs(layout.Buildings[0].YawDeg - 135f) < 1e-4f,
            "LayoutUndoStack forward commands (add, move/rotate, remove with paired pad)");

        stack.Undo(layout); // restores b1 + pad1
        Check(layout.Buildings.Count == 2 && layout.PadGrades.Count == 1,
            "LayoutUndoStack undo remove restores building + paired pad");

        stack.Undo(layout); // reverts move/rotate b2
        Check(MathF.Abs(layout.Buildings[1].Position.X - (-180f)) < 1e-4f && MathF.Abs(layout.Buildings[1].YawDeg - 90f) < 1e-4f,
            "LayoutUndoStack undo move/rotate restores exact transform");

        stack.Undo(layout); // removes b2
        stack.Undo(layout); // removes b1 + pad1
        Check(layout.Buildings.Count == 0 && layout.PadGrades.Count == 0 && !stack.CanUndo && stack.RedoCount == 4,
            "LayoutUndoStack full undo clears layout back to empty");

        while (stack.CanRedo) stack.Redo(layout);
        Check(layout.Buildings.Count == 1 && layout.Buildings[0].Id == "bld_2"
            && MathF.Abs(layout.Buildings[0].YawDeg - 135f) < 1e-4f && !stack.CanRedo,
            "LayoutUndoStack full redo restores exact final state");
    }

    // -------------------------------------------------------------------------
    // Part B: Live Seed 11 Layout Build, Save, Reload & TheaterSiteRegistry Binding
    // -------------------------------------------------------------------------
    private static async Task PartB(SceneTree tree)
    {
        GD.Print("--- B: live Seed 11 flatten, save/reload, zero floating & TheaterSiteRegistry binding ---");

        Node root = tree.CurrentScene ?? tree.Root;
        var stage = new Node3D { Name = "MapEditorPhase1Stage" };
        root.AddChild(stage);

        try
        {
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);

            var terrain = new TerrainWorld { Name = "Seed11ProbeTerrain", Visible = false };
            stage.AddChild(terrain);
            terrain.Generate(11);

            var siteBase = terrain.Gen.Sites.FirstOrDefault(s => s.Landmass == 0 && s.Kind == TerrainGenerator.SiteKind.Base);
            var siteDepot = terrain.Gen.Sites.FirstOrDefault(s => s.Landmass == 0 && s.Kind == TerrainGenerator.SiteKind.Depot);
            var siteRadar = terrain.Gen.Sites.FirstOrDefault(s => s.Landmass == 0 && s.Kind == TerrainGenerator.SiteKind.Radar);
            var sitePier = terrain.Gen.Sites.FirstOrDefault(s => s.Landmass == 0 && s.Kind is TerrainGenerator.SiteKind.Pier or TerrainGenerator.SiteKind.Harbour);

            Check(siteBase != null && siteDepot != null && siteRadar != null && sitePier != null,
                "Seed 11 landmass 0 procedural anchor positions located");

            // Find a slightly sloped spot near A base (or fallback to gentle land) for helipad_concrete so live PadGrade flattening is exercised
            var heloEntry = IslandAssetCatalog.Resolve("helipad_concrete");
            var ammoEntry = IslandAssetCatalog.Resolve("ammo_igloo");
            var radomeEntry = IslandAssetCatalog.Resolve("radome_tower_tall");
            var pierEntry = IslandAssetCatalog.Resolve("pier_straight");

            Vector2 heloXZ = FindSlopedLandSpot(terrain, siteBase.Pos, minSlopeDeg: 4f, maxSlopeDeg: 13.5f);
            Vector2 ammoXZ = FindLandSpot(terrain, siteDepot.Pos, minDistFrom: new[] { (heloXZ, 120f) });
            Vector2 radarXZ = FindLandSpot(terrain, siteRadar.Pos, minDistFrom: new[] { (heloXZ, 120f), (ammoXZ, 120f) });
            var (pierXZ, pierYawDeg) = FindShorelineSpot(terrain, sitePier.Pos);

            float heloTargetY = TerrainGrader.ComputeAutoTargetHeight(heloEntry, heloXZ, 25f, terrain.HeightAt);
            float ammoTargetY = TerrainGrader.ComputeAutoTargetHeight(ammoEntry, ammoXZ, 0f, terrain.HeightAt);
            float radarTargetY = TerrainGrader.ComputeAutoTargetHeight(radomeEntry, radarXZ, 0f, terrain.HeightAt);

            var authored = new IslandLayoutDefinition
            {
                LayoutId = "seed11_phase1_custom",
                Name = "Seed 11 Hand-Authored Island A",
                BaseMapSeed = 11,
                ReplaceAllProceduralSites = true,
            };

            var heloPad = TerrainGrader.CreatePadForBuilding(heloEntry, heloXZ, 25f, heloTargetY, padMarginM: 10f, id: "pad_helo");
            var ammoPad = TerrainGrader.CreatePadForBuilding(ammoEntry, ammoXZ, 0f, ammoTargetY, padMarginM: 10f, id: "pad_ammo");
            var radarPad = TerrainGrader.CreatePadForBuilding(radomeEntry, radarXZ, 0f, radarTargetY, padMarginM: 10f, id: "pad_radar");

            authored.PadGrades.AddRange(new[] { heloPad, ammoPad, radarPad });
            authored.Buildings.AddRange(new[]
            {
                new PlacedBuildingSpec
                {
                    Id = "custom_helipad",
                    AssetPath = heloEntry.AssetPath,
                    Position = new Vec3Spec(heloXZ.X, heloTargetY, heloXZ.Y),
                    YawDeg = 25f,
                    SiteRole = SiteRole.Airfield,
                    Side = 0,
                    SiteName = "Alpha_FARP",
                    PadGradeId = heloPad.Id,
                    Landmass = 0,
                },
                new PlacedBuildingSpec
                {
                    Id = "custom_ammo_igloo",
                    AssetPath = ammoEntry.AssetPath,
                    Position = new Vec3Spec(ammoXZ.X, ammoTargetY, ammoXZ.Y),
                    YawDeg = 0f,
                    SiteRole = SiteRole.Depot,
                    Side = 0,
                    SiteName = "Alpha_Munitions_Depot",
                    PadGradeId = ammoPad.Id,
                    Landmass = 0,
                },
                new PlacedBuildingSpec
                {
                    Id = "custom_radome",
                    AssetPath = radomeEntry.AssetPath,
                    Position = new Vec3Spec(radarXZ.X, radarTargetY, radarXZ.Y),
                    YawDeg = 0f,
                    SiteRole = SiteRole.Radar,
                    Side = 0,
                    SiteName = "Alpha_Summit_Radar",
                    PadGradeId = radarPad.Id,
                    Landmass = 0,
                },
                new PlacedBuildingSpec
                {
                    Id = "custom_pier",
                    AssetPath = pierEntry.AssetPath,
                    Position = new Vec3Spec(pierXZ.X, 0f, pierXZ.Y),
                    YawDeg = pierYawDeg,
                    SiteRole = SiteRole.Pier,
                    Side = 0,
                    SiteName = "Alpha_Deep_Pier",
                    Landmass = 0,
                },
            });

            Error saveErr = authored.SaveToFile(TempLayoutPath);
            Check(saveErr == Error.Ok, $"IslandLayoutDefinition saved cleanly to {TempLayoutPath}");

            // Clean reset and reload onto a fresh Seed 11 TerrainWorld
            stage.RemoveChild(terrain);
            terrain.QueueFree();
            ScenarioLoader.ResetSimulationState();
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);

            var reloadTerrain = new TerrainWorld { Name = "ReloadTerrain", Visible = false };
            stage.AddChild(reloadTerrain);
            reloadTerrain.Generate(11);
            int proceduralCount = TheaterSiteRegistry.Current?.Sites.Count ?? 0;
            Check(proceduralCount > 4, $"Fresh Seed 11 initially has {proceduralCount} procedural sites");

            LayoutApplyResult applyRes = IslandLayoutLoader.LoadAndApply(TempLayoutPath, reloadTerrain, stage);
            Check(applyRes != null && applyRes.SpawnedVisuals.Count == 4,
                $"IslandLayoutLoader reloaded & instantiated all 4 .gltf buildings (count={applyRes?.SpawnedVisuals.Count ?? 0})");

            // Verify zero floating/clipping across all corners of flattened pads + waterline pier at Y=0
            CheckBuildingFlush(reloadTerrain, applyRes, "custom_helipad", heloEntry, heloTargetY);
            CheckBuildingFlush(reloadTerrain, applyRes, "custom_ammo_igloo", ammoEntry, ammoTargetY);
            CheckBuildingFlush(reloadTerrain, applyRes, "custom_radome", radomeEntry, radarTargetY);

            var pierNode = applyRes?.SpawnedVisuals.FirstOrDefault(n => n.Name == "custom_pier");
            var pierValidation = SnapEngine.ValidatePlacement(pierEntry, new Vector3(pierXZ.X, 0f, pierXZ.Y), pierYawDeg, reloadTerrain.HeightAt);
            Check(pierNode != null && MathF.Abs(pierNode.GlobalPosition.Y) < 0.01f && pierValidation.valid,
                $"Hand-placed pier_straight sits flush at Y=0 shoreline (y={pierNode?.GlobalPosition.Y ?? -999f:0.000}, valid={pierValidation.valid})");

            // Verify TheaterSiteRegistry & live COGs
            var reg = TheaterSiteRegistry.Current;
            var regHelo = reg?.Find("Alpha_FARP");
            var regDepot = reg?.Find("Alpha_Munitions_Depot");
            var regRadar = reg?.Find("Alpha_Summit_Radar");
            var regPier = reg?.Find("Alpha_Deep_Pier");
            bool procCleared = reg != null && reg.Sites.Count == 4 && reg.Find("A base") == null && reg.Find("B base") == null;

            Check(procCleared, $"TheaterSiteRegistry cleanly replaced procedural sites with 4 hand-placed COGs (count={reg?.Sites.Count ?? 0})");
            Check(regHelo != null && regHelo.Kind == TerrainGenerator.SiteKind.Base && regHelo.Side == 0,
                "TheaterSiteRegistry registered Alpha_FARP (Base/Airfield)");
            Check(regDepot != null && regDepot.Kind == TerrainGenerator.SiteKind.Depot && regDepot.FuelTons > 0f && regDepot.VlsStocks.Total > 0,
                $"TheaterSiteRegistry registered Alpha_Munitions_Depot (Fuel={regDepot?.FuelTons ?? 0f:0}t, VLS={regDepot?.VlsStocks.Total ?? 0})");
            Check(regRadar != null && regRadar.Kind == TerrainGenerator.SiteKind.Radar && FixedRadarSite.All.Any(f => f.Site == regRadar && f.IsOperational),
                "TheaterSiteRegistry + FixedRadarSite live bound for Alpha_Summit_Radar");
            Check(regPier != null && regPier.Kind == TerrainGenerator.SiteKind.Pier && reloadTerrain.HeightAt(regPier.DockPos) <= -3.5f,
                $"TheaterSiteRegistry registered Alpha_Deep_Pier with navigable DockPos (depth={reloadTerrain.HeightAt(regPier?.DockPos ?? Vector2.Zero):0.0}m)");
            Check(AirbaseController.For(regHelo) != null && SiteAssetHooks.GetHelipads(regHelo).Count >= 1,
                "AirbaseController & SiteAssetHooks helipad bound for Alpha_FARP");

            // Clean up step 4 objects before testing ScenarioLoader integration cleanly
            foreach (var childName in new[] { "ReloadTerrain", IslandLayoutLoader.VisualsNodeName, IslandLayoutLoader.ControllersNodeName })
            {
                var n = stage.GetNodeOrNull(childName);
                if (n != null && GodotObject.IsInstanceValid(n))
                {
                    stage.RemoveChild(n);
                    n.QueueFree();
                }
            }
            ScenarioLoader.ResetSimulationState();
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);

            // Verify ScenarioDefinition.IslandLayoutPath integration via ScenarioLoader + SitePlaceholders
            var scenDef = new ScenarioDefinition
            {
                Meta = new ScenarioMeta { Id = "p1_layout_scenario_test", Title = "P1 Layout Hook Test" },
                Environment = new ScenarioEnvironment { MapSeed = 11, GenerateTerrain = true },
                IslandLayoutPath = TempLayoutPath,
            };
            var runtime = ScenarioLoader.LoadFromDefinition(scenDef, stage, new ScenarioLoadOptions
            {
                SpawnProceduralFixedRadars = true,
                StartAar = false,
            });
            var scenReg = TheaterSiteRegistry.Current;
            int radarCount = FixedRadarSite.All.Count(f => GodotObject.IsInstanceValid(f) && f.IsInsideTree());
            Check(runtime != null && scenReg != null && scenReg.Sites.Count == 4 && scenReg.Find("Alpha_Munitions_Depot") != null && radarCount == 1,
                $"ScenarioLoader (IslandLayoutPath) replaced procedural scatter & avoided duplicate FixedRadarSites (sites={scenReg?.Sites.Count ?? 0}, radars={radarCount})");

            // Verify blast damage hits the hand-placed Depot site
            float preHp = scenReg?.Find("Alpha_Munitions_Depot")?.Hp ?? 0f;
            Blasts.Report(runtime, new Vector3(ammoXZ.X, ammoTargetY, ammoXZ.Y), 10f);
            float postHp = scenReg?.Find("Alpha_Munitions_Depot")?.Hp ?? 0f;
            Check(postHp < preHp, $"Blasts damage hand-placed Alpha_Munitions_Depot ({preHp:0} -> {postHp:0})");

            // Verify SitePlaceholders respects Terrain.ActiveLayout (skips procedural sites and spawns custom visuals)
            var sp = new SitePlaceholders { Terrain = runtime.Terrain };
            runtime.Terrain.AddChild(sp);
            var spVis = sp.GetNodeOrNull<Node3D>(IslandLayoutLoader.VisualsNodeName);
            Check(spVis != null && spVis.GetChildCount() == 4 && scenReg?.Find("A base") == null,
                $"SitePlaceholders skipped procedural scatter and instantiated custom layout visuals (children={spVis?.GetChildCount() ?? 0})");
        }
        finally
        {
            if (GodotObject.IsInstanceValid(stage))
            {
                stage.GetParent()?.RemoveChild(stage);
                stage.QueueFree();
            }
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        }
    }

    private static void CheckBuildingFlush(
        TerrainWorld terrain,
        LayoutApplyResult res,
        string id,
        IslandAssetCatalog.Entry entry,
        float targetY)
    {
        var node = res?.SpawnedVisuals.FirstOrDefault(n => n.Name == id);
        if (node == null)
        {
            Check(false, $"{id} instantiated");
            return;
        }
        Vector2 center = new(node.GlobalPosition.X, node.GlobalPosition.Z);
        float yawDeg = Mathf.RadToDeg(node.Rotation.Y);
        TerrainGrader.LocalAxesXZ(yawDeg, out Vector2 ax, out Vector2 az);
        float maxCornerDiff = MathF.Abs(terrain.HeightAt(center) - node.GlobalPosition.Y);
        for (int sx = -1; sx <= 1; sx += 2)
        for (int sz = -1; sz <= 1; sz += 2)
        {
            Vector2 c = center + ax * (entry.HalfExtents.X * sx) + az * (entry.HalfExtents.Y * sz);
            float ch = terrain.HeightAt(c);
            maxCornerDiff = MathF.Max(maxCornerDiff, MathF.Abs(ch - node.GlobalPosition.Y));
        }
        Check(MathF.Abs(node.GlobalPosition.Y - targetY) < 0.05f && maxCornerDiff < 0.05f,
            $"{id} sits 100% flush on graded pad (y={node.GlobalPosition.Y:0.00}m, maxCornerErr={maxCornerDiff:0.000}m)");
    }

    private static Vector2 FindSlopedLandSpot(TerrainWorld terrain, Vector2 around, float minSlopeDeg, float maxSlopeDeg)
    {
        for (float r = 450f; r <= 1800f; r += 90f)
        {
            for (int a = 0; a < 16; a++)
            {
                float ang = a * Mathf.Tau / 16f;
                Vector2 c = around + new Vector2(MathF.Cos(ang), MathF.Sin(ang)) * r;
                float h = terrain.HeightAt(c);
                if (h < 6f) continue;
                float sl = SnapEngine.ComputeLocalSlopeDeg(c, terrain.HeightAt, 8f);
                if (sl >= minSlopeDeg && sl <= maxSlopeDeg)
                    return c;
            }
        }
        return around;
    }

    private static Vector2 FindLandSpot(TerrainWorld terrain, Vector2 around, (Vector2 pos, float minDist)[] minDistFrom)
    {
        for (float r = 0f; r <= 1200f; r += 80f)
        {
            int steps = r < 1f ? 1 : 12;
            for (int a = 0; a < steps; a++)
            {
                float ang = a * Mathf.Tau / steps;
                Vector2 c = around + new Vector2(MathF.Cos(ang), MathF.Sin(ang)) * r;
                if (terrain.HeightAt(c) < 3f) continue;
                bool ok = true;
                foreach (var (p, md) in minDistFrom)
                {
                    if (c.DistanceTo(p) < md) { ok = false; break; }
                }
                if (ok) return c;
            }
        }
        return around;
    }

    private static (Vector2 pos, float yawDeg) FindShorelineSpot(TerrainWorld terrain, Vector2 around)
    {
        for (int a = 0; a < 16; a++)
        {
            float ang = a * Mathf.Tau / 16f;
            Vector2 dir = new(MathF.Cos(ang), MathF.Sin(ang));
            for (float d = 40f; d <= 1400f; d += 25f)
            {
                Vector2 p = around + dir * d;
                float h = terrain.HeightAt(p);
                if (h <= -1.5f && h >= -8f)
                {
                    // Face -Z seaward along dir
                    float yawRad = MathF.Atan2(-dir.X, -dir.Y);
                    float yawDeg = SnapEngine.NormalizeYawDeg(Mathf.RadToDeg(yawRad));
                    var check = SnapEngine.ValidatePlacement(
                        IslandAssetCatalog.Resolve("pier_straight"),
                        new Vector3(p.X, 0f, p.Y),
                        yawDeg,
                        terrain.HeightAt);
                    if (check.valid)
                        return (p, yawDeg);
                }
            }
        }
        return (around, 0f);
    }

    private static void CleanupTempFile(string userPath)
    {
        string abs = ProjectSettings.GlobalizePath(userPath);
        if (File.Exists(abs)) File.Delete(abs);
    }
}
