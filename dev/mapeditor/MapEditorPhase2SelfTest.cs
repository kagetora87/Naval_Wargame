using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using NavalWargame.Ships.Logistics;
using NavalWargame.Vehicles;
using NavalWargame.Vehicles.Eabo;
using NavalWargame.World;
using NavalWargame.World.Editor;
using NavalWargame.World.Scenarios;
using NavalWargame.World.Theater;

namespace NavalWargame.Dev.MapEditor;

/// <summary>
/// Headless verification gate for Slice 7 Phase 2 (NetworkBuilder drag-to-build roads/power/fences/piers/runways,
/// automatic T/X/90°/transition junctions, SnapEngine socket &amp; roadside curb-snapping, and RoadGraphBridge
/// live vehicle navigation):
///   <c>godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --mapeditor-p2-selftest</c>
/// </summary>
public static class MapEditorPhase2SelfTest
{
    private static int _fails;

    private static void Check(bool ok, string what)
    {
        GD.Print($"{(ok ? "  ok  " : "  FAIL")} {what}");
        if (!ok) _fails++;
    }

    public static async void Run(SceneTree tree)
    {
        _fails = 0;
        GD.Print("=== MAP EDITOR PHASE 2 SELFTEST (--mapeditor-p2-selftest) ===");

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
            Engine.TimeScale = 1.0;
            TerrainWorld.GroundHeightOverride = null;
            ScenarioLoader.RestoreDefaultRulesAndState();
        }

        GD.Print(_fails == 0 ? "MAP EDITOR PHASE 2 SELFTEST PASS" : $"MAP EDITOR PHASE 2 SELFTEST FAILED ({_fails})");
        GameQuit.Request(tree, _fails == 0 ? 0 : 1);
    }

    // -------------------------------------------------------------------------
    // Part A: Pure Math (Roads, Junctions, Power, Fence, Pier, Runway, Curb Snap)
    // -------------------------------------------------------------------------
    private static void PartA()
    {
        GD.Print("--- A: pure NetworkBuilder, automatic junctions, power/fence/pier/runway & curb-snap ---");

        float FlatLand(Vector2 _) => 12f;

        // 1. Drag two intersecting AsphaltRoad segments -> seamless 20 m spacing + automatic junction_x
        var r1 = NetworkBuilder.SolveDrag(NetworkKind.AsphaltRoad, new Vector3(-60f, 0f, 0f), new Vector3(60f, 0f, 0f), true, FlatLand);
        var r2 = NetworkBuilder.SolveDrag(NetworkKind.AsphaltRoad, new Vector3(0f, 0f, -60f), new Vector3(0f, 0f, 60f), true, FlatLand);
        r1.Polyline.Id = "road_ew";
        r2.Polyline.Id = "road_ns";

        Check(MathF.Abs(r1.LengthM - 120f) < 0.01f && r1.Tiles.Count == 6,
            $"Single 120 m AsphaltRoad drag quantizes into 6 seamless 20 m segments (len={r1.LengthM:0.0}m, tiles={r1.Tiles.Count})");

        var xCompiled = NetworkBuilder.CompileNetworks(new[] { r1.Polyline, r2.Polyline }, FlatLand);
        var xJuncs = xCompiled.Tiles.Where(t => t.AssetPath == NetworkBuilder.RoadAsphaltJunctionX).ToList();
        var xStraights = xCompiled.Tiles.Where(t => t.AssetPath == NetworkBuilder.RoadAsphaltStraight).ToList();
        Check(xJuncs.Count == 1 && xJuncs[0].Position.DistanceTo(new Vector3(0f, 12f, 0f)) < 0.5f && xStraights.Count >= 8,
            $"Two intersecting AsphaltRoads auto-swap to junction_x at (0,0) (jx={xJuncs.Count}, straights={xStraights.Count})");

        // 2. Drag a 3-way branch -> verify junction_t + socket snapping within 6 m
        var tBranch = NetworkBuilder.SolveDrag(
            NetworkKind.AsphaltRoad,
            new Vector3(42f, 0f, 3f), // within 6 m of socket (40, 12, 0)!
            new Vector3(40f, 0f, 60f),
            true,
            FlatLand,
            xCompiled.RoadSockets);
        tBranch.Polyline.Id = "road_t_branch";
        Check(tBranch.SnappedStartToSocket && MathF.Abs(tBranch.SnappedStart.X - 40f) < 0.1f && MathF.Abs(tBranch.SnappedStart.Z) < 0.1f,
            $"Road drag start snaps to existing socket within 6 m ({tBranch.SnappedStart})");

        var tCompiled = NetworkBuilder.CompileNetworks(new[] { r1.Polyline, tBranch.Polyline }, FlatLand);
        var tJuncs = tCompiled.Tiles.Where(t => t.AssetPath == NetworkBuilder.RoadAsphaltJunctionT).ToList();
        Check(tJuncs.Count == 1 && MathF.Abs(tJuncs[0].Position.X - 40f) < 0.5f && MathF.Abs(tJuncs[0].Position.Z) < 0.5f,
            $"3-way branch auto-swaps to junction_t at (40,0) (jt={tJuncs.Count})");

        // 3. 90 deg bend -> curve_90, and asphalt meeting dirt -> road_asphalt_to_dirt_transition
        var lArm1 = NetworkBuilder.SolveDrag(NetworkKind.AsphaltRoad, new Vector3(0f, 0f, 0f), new Vector3(60f, 0f, 0f), true, FlatLand);
        var lArm2 = NetworkBuilder.SolveDrag(NetworkKind.AsphaltRoad, new Vector3(60f, 0f, 0f), new Vector3(60f, 0f, 60f), true, FlatLand);
        var dirtExt = NetworkBuilder.SolveDrag(NetworkKind.DirtRoad, new Vector3(60f, 0f, 60f), new Vector3(60f, 0f, 120f), true, FlatLand);
        lArm1.Polyline.Id = "l1";
        lArm2.Polyline.Id = "l2";
        dirtExt.Polyline.Id = "dirt_ext";
        var lCompiled = NetworkBuilder.CompileNetworks(new[] { lArm1.Polyline, lArm2.Polyline, dirtExt.Polyline }, FlatLand);
        bool hasCurve90 = lCompiled.Tiles.Any(t => t.AssetPath == NetworkBuilder.RoadAsphaltCurve90);
        bool hasDirtTrans = lCompiled.Tiles.Any(t => t.AssetPath == NetworkBuilder.RoadAsphaltToDirt);
        Check(hasCurve90 && hasDirtTrans,
            $"90° bend swaps to curve_90 ({hasCurve90}) and asphalt-to-dirt swaps to transition ({hasDirtTrans})");

        // 4. 120 m PowerLine -> 4 poles + 3 spans
        var pwr = NetworkBuilder.SolveDrag(NetworkKind.PowerLine, new Vector3(0f, 0f, 0f), new Vector3(120f, 0f, 0f), true, FlatLand);
        int poles = pwr.Tiles.Count(t => t.AssetPath == NetworkBuilder.PowerPoleDist);
        int spans = pwr.Tiles.Count(t => t.AssetPath == NetworkBuilder.PowerLineSpan40m);
        Check(poles == 4 && spans == 3,
            $"120 m PowerLine produces exact 4 poles + 3 spans (poles={poles}, spans={spans})");

        // 5. PerimeterFence: 20 m runs + 90 deg corner + checkpoint_gate at road crossing
        var f1 = NetworkBuilder.SolveDrag(NetworkKind.PerimeterFence, new Vector3(20f, 0f, -40f), new Vector3(20f, 0f, 40f), true, FlatLand);
        var f2 = NetworkBuilder.SolveDrag(NetworkKind.PerimeterFence, new Vector3(20f, 0f, 40f), new Vector3(80f, 0f, 40f), true, FlatLand);
        f1.Polyline.Id = "fence_1";
        f2.Polyline.Id = "fence_2";
        var fenceWithRoad = NetworkBuilder.CompileNetworks(new[] { r1.Polyline, f1.Polyline, f2.Polyline }, FlatLand);
        int gates = fenceWithRoad.Tiles.Count(t => t.AssetPath == NetworkBuilder.CheckpointGate);
        int fenceCorners = fenceWithRoad.Tiles.Count(t => t.AssetPath == NetworkBuilder.FenceCorner90);
        Check(gates == 1 && fenceCorners == 1,
            $"PerimeterFence inserts checkpoint_gate at road crossing ({gates}) and fence_corner_90 at corner ({fenceCorners})");

        // 6. PierQuay & Breakwater at waterline Y = 0 with endcaps & quay_wall_corner
        float ShoreSlope(Vector2 xz) => -xz.X * 0.1f;
        var pier1 = NetworkBuilder.SolveDrag(NetworkKind.PierQuay, new Vector3(0f, 5f, 0f), new Vector3(60f, 5f, 0f), true, ShoreSlope, side: 0, siteName: "Test_Pier");
        var pier2 = NetworkBuilder.SolveDrag(NetworkKind.PierQuay, new Vector3(0f, 5f, 0f), new Vector3(0f, 5f, 40f), true, ShoreSlope, isQuay: true, side: 0, siteName: "Test_Pier");
        var bw = NetworkBuilder.SolveDrag(NetworkKind.Breakwater, new Vector3(100f, 3f, 0f), new Vector3(160f, 3f, 0f), true, ShoreSlope);
        pier1.Polyline.Id = "pier_1";
        pier2.Polyline.Id = "quay_1";
        bw.Polyline.Id = "bw_1";
        var wlCompiled = NetworkBuilder.CompileNetworks(new[] { pier1.Polyline, pier2.Polyline, bw.Polyline }, ShoreSlope);
        bool allYZero = wlCompiled.Tiles.All(t => MathF.Abs(t.Position.Y) < 1e-4f);
        bool hasPierEnd = wlCompiled.Tiles.Any(t => t.AssetPath == NetworkBuilder.PierEndcap);
        bool hasBwEnd = wlCompiled.Tiles.Any(t => t.AssetPath == NetworkBuilder.BreakwaterEndcap);
        bool hasQuayCorner = wlCompiled.Tiles.Any(t => t.AssetPath == NetworkBuilder.QuayWallCorner);
        Check(allYZero && hasPierEnd && hasBwEnd && hasQuayCorner,
            $"PierQuay/Breakwater snap Y=0 with pier_endcap ({hasPierEnd}), breakwater_endcap ({hasBwEnd}), quay_wall_corner ({hasQuayCorner})");

        // 7. Runway: thresholds + mid tiles + automatic full-strip PadGrade
        var rwy = NetworkBuilder.SolveDrag(NetworkKind.Runway, new Vector3(0f, 0f, 0f), new Vector3(0f, 0f, 240f), true, FlatLand, side: 0, siteName: "Test_Strip");
        int rwyThresh = rwy.Tiles.Count(t => t.AssetPath == NetworkBuilder.RunwayThreshold);
        int rwyMid = rwy.Tiles.Count(t => t.AssetPath == NetworkBuilder.RunwayMid);
        Check(rwyThresh == 2 && rwyMid == 2 && rwy.GeneratedPads.Count == 1 && rwy.GeneratedPads[0].HalfExtents.Y >= 120f,
            $"240 m Runway emits 2 thresholds + 2 mids + full-strip PadGrade (pads={rwy.GeneratedPads.Count})");

        // 8. Roadside Building Curb-Snapping (SnapEngine.SnapToNearestRoad) on barracks_large
        var barracks = IslandAssetCatalog.Resolve("barracks_large");
        var roadSegs = new List<(Vector2 A, Vector2 B, float HalfWidth, NetworkKind Kind)>
        {
            (new Vector2(-100f, 0f), new Vector2(100f, 0f), SnapEngine.DefaultAsphaltRoadHalfWidthM, NetworkKind.AsphaltRoad),
        };
        var curbSnap = SnapEngine.SnapToNearestRoad(barracks, new Vector3(25f, 12f, 11f), roadSegs);
        float expectedZ = SnapEngine.DefaultAsphaltRoadHalfWidthM + barracks.FootprintSize.Y * 0.5f + SnapEngine.DefaultCurbMarginM;
        TerrainGrader.LocalAxesXZ(curbSnap.snappedYawDeg, out Vector2 bAxisX, out Vector2 bAxisZ);
        // Front face is -Z -> should point along (0, -1) toward road; long axis X should be parallel to road (1, 0)
        bool facesRoad = (-bAxisZ).Dot(new Vector2(0f, -1f)) > 0.999f;
        bool parallelToCurb = MathF.Abs(bAxisX.Dot(new Vector2(1f, 0f))) > 0.999f;
        Check(curbSnap.snapped && MathF.Abs(curbSnap.snappedPos.Z - expectedZ) < 0.02f && facesRoad && parallelToCurb,
            $"SnapToNearestRoad aligns barracks_large flush & parallel to curb (z={curbSnap.snappedPos.Z:0.00}m vs {expectedZ:0.00}m, yaw={curbSnap.snappedYawDeg:0.#}°)");

        var outOfRange = SnapEngine.SnapToNearestRoad(barracks, new Vector3(25f, 12f, 35f), roadSegs);
        Check(!outOfRange.snapped, "SnapToNearestRoad does not snap outside CurbSnapRangeM (18 m)");

        // 9. Undo/Redo of network drag
        var undoLayout = new IslandLayoutDefinition();
        var stack = new LayoutUndoStack();
        stack.Execute(new AddNetworkCommand(rwy.Polyline, rwy.GeneratedPads), undoLayout);
        Check(undoLayout.Networks.Count == 1 && undoLayout.PadGrades.Count == 1, "AddNetworkCommand adds network + runway pad");
        stack.Undo(undoLayout);
        Check(undoLayout.Networks.Count == 0 && undoLayout.PadGrades.Count == 0, "Undo AddNetworkCommand removes network + runway pad");
        stack.Redo(undoLayout);
        Check(undoLayout.Networks.Count == 1 && undoLayout.PadGrades.Count == 1, "Redo AddNetworkCommand restores network + runway pad");
    }

    // -------------------------------------------------------------------------
    // Part B: Live Navigation along Player-Built L-Shaped Road (RoadGraphBridge)
    // -------------------------------------------------------------------------
    private static async Task PartB(SceneTree tree)
    {
        GD.Print("--- B: live L-shaped player-built road navigation (SupportResupplyVehicle & NmesisVehicle) ---");

        Node root = tree.CurrentScene ?? tree.Root;
        var stage = new Node3D { Name = "MapEditorPhase2Stage" };
        root.AddChild(stage);

        try
        {
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);

            ScenarioLoader.ResetSimulationState();
            LogisticsRules.SetOverride(new LogisticsRules { EnforceFuelAndAmmo = false, SiteMinOperational = 0.25f });
            EaboRules.SetOverride(new EaboRules { SiteArrivalRadiusM = 65f });

            var terrain = new TerrainWorld { Name = "TerrainWorld", Visible = false };
            stage.AddChild(terrain);
            terrain.Generate(11);
            TerrainWorld.GroundHeightOverride = xz => terrain.HeightAt(xz);

            // Use the wide flat A base bench on Seed 11 for a clean L-shaped road from Depot -> Corner -> Revetment
            var baseSite = terrain.Gen.Sites.FirstOrDefault(s => s.Landmass == 0 && s.Kind == TerrainGenerator.SiteKind.Base);
            Check(baseSite != null, "Seed 11 landmass 0 base bench located");

            var benchBasis = new Basis(Vector3.Up, baseSite.Angle);
            Vector2 axisA = new Vector2(benchBasis.X.X, benchBasis.X.Z).Normalized();
            Vector2 axisB = new Vector2(benchBasis.Z.X, benchBasis.Z.Z).Normalized();

            Vector2 depotXZ = baseSite.Pos - axisA * 120f - axisB * 60f;
            Vector2 cornerXZ = depotXZ + axisA * 160f;
            Vector2 revetXZ = cornerXZ + axisB * 120f;

            var ammoEntry = IslandAssetCatalog.Resolve("ammo_igloo");
            var revEntry = IslandAssetCatalog.Resolve("revetment_u_vehicle");
            float benchY = MathF.Max(terrain.HeightAt(baseSite.Pos), 6f);

            var layout = new IslandLayoutDefinition
            {
                LayoutId = "seed11_p2_lroad",
                Name = "Seed 11 L-Road Logistics Test",
                BaseMapSeed = 11,
                ReplaceAllProceduralSites = true,
            };

            // Flatten a gentle corridor for the depot, revetment, and L-shaped road so terrain is smooth
            layout.PadGrades.Add(TerrainGrader.CreatePadForBuilding(ammoEntry, depotXZ, 0f, benchY, padMarginM: 16f, id: "pad_depot"));
            layout.PadGrades.Add(TerrainGrader.CreatePadForBuilding(revEntry, revetXZ, 0f, benchY, padMarginM: 16f, id: "pad_revet"));

            layout.Buildings.Add(new PlacedBuildingSpec
            {
                Id = "p2_depot",
                AssetPath = ammoEntry.AssetPath,
                Position = new Vec3Spec(depotXZ.X, benchY, depotXZ.Y),
                YawDeg = 0f,
                SiteRole = SiteRole.Depot,
                Side = 0,
                SiteName = "Player_Depot",
                PadGradeId = "pad_depot",
                Landmass = 0,
            });
            layout.Buildings.Add(new PlacedBuildingSpec
            {
                Id = "p2_revetment",
                AssetPath = revEntry.AssetPath,
                Position = new Vec3Spec(revetXZ.X, benchY, revetXZ.Y),
                YawDeg = 0f,
                SiteRole = SiteRole.Missile,
                Side = 0,
                SiteName = "Player_Revetment",
                PadGradeId = "pad_revet",
                Landmass = 0,
            });

            var leg1 = NetworkBuilder.SolveDrag(
                NetworkKind.AsphaltRoad,
                new Vector3(depotXZ.X, benchY, depotXZ.Y),
                new Vector3(cornerXZ.X, benchY, cornerXZ.Y),
                snapAngles15Deg: false,
                terrain.HeightAt);
            var leg2 = NetworkBuilder.SolveDrag(
                NetworkKind.AsphaltRoad,
                new Vector3(cornerXZ.X, benchY, cornerXZ.Y),
                new Vector3(revetXZ.X, benchY, revetXZ.Y),
                snapAngles15Deg: false,
                terrain.HeightAt);
            leg1.Polyline.Id = "l_leg_1";
            leg2.Polyline.Id = "l_leg_2";
            layout.Networks.Add(leg1.Polyline);
            layout.Networks.Add(leg2.Polyline);

            var applyRes = IslandLayoutLoader.ApplyLayout(layout, terrain, stage, instantiateVisuals: true, bindControllers: true);
            Check(applyRes != null && terrain.Roads.List.Count >= 2,
                $"IslandLayoutLoader + RoadGraphBridge rebuilt player-built L-road (roads={terrain.Roads.List.Count})");

            var depotSite = TheaterSiteRegistry.Current?.Find("Player_Depot");
            var revetSite = TheaterSiteRegistry.Current?.Find("Player_Revetment");
            Check(depotSite != null && revetSite != null && TheaterSiteRegistry.Current.AreRoadConnected(depotSite, revetSite),
                "TheaterSiteRegistry reports Player_Depot and Player_Revetment are road-connected via custom L-road");

            // Verify RoadNavigator plans along the L-corner (not diagonally off-road!)
            var planned = RoadNavigator.PlanSiteToSite(depotSite, revetSite, terrain.Roads);
            bool passesCorner = planned != null && planned.Any(p => new Vector2(p.X, p.Z).DistanceTo(cornerXZ) <= 18f);
            Check(planned != null && planned.Count >= 4 && passesCorner,
                $"RoadNavigator routes via L-corner instead of cutting off-road (waypoints={planned?.Count ?? 0}, passesCorner={passesCorner})");

            // Spawn SupportResupplyVehicle (Munitions Truck) at depot and drive it along the player-built L-road
            var truck = new SupportResupplyVehicle
            {
                Name = "TestMunitionsTruck",
                Side = 0,
                World = stage,
                Variant = SupportTruckVariant.MunitionsTruck,
                FuelCargoTons = 10f,
                MunitionsCargo = 6,
            };
            stage.AddChild(truck);
            truck.PlaceOnRoad(new Vector3(depotXZ.X, benchY, depotXZ.Y), NetworkBuilder.YawDegForNegZ(axisA));
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);

            bool ordered = truck.OrderDriveToSite(revetSite, terrain.Roads);
            Check(ordered, "SupportResupplyVehicle accepted OrderDriveToSite along player-built L-road");

            // Also verify NmesisVehicle routes cleanly along the same player-built road
            var nmesis = new NmesisVehicle
            {
                Name = "TestNmesis",
                Side = 0,
                World = stage,
            };
            stage.AddChild(nmesis);
            nmesis.PlaceOnRoad(new Vector3(depotXZ.X, benchY, depotXZ.Y), NetworkBuilder.YawDegForNegZ(axisA));
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
            var nmesisNav = RoadNavigator.For(nmesis);
            bool nmesisOrdered = nmesisNav.RouteToSite(revetSite, roads: terrain.Roads);
            Check(nmesisOrdered, "NmesisVehicle accepted RoadNavigator.RouteToSite along player-built L-road");

            // Step the truck & NMESIS along the L-road and track on-road adherence & arrival
            int totalSamples = 0;
            int onRoadSamples = 0;
            float minDistToCorner = float.MaxValue;
            bool truckArrived = false;
            bool nmesisArrived = false;

            const double dt = 0.25;
            for (int step = 0; step < 260; step++)
            {
                truck._PhysicsProcess(dt);
                truck._Process(dt);
                nmesis._PhysicsProcess(dt);
                nmesis._Process(dt);

                Vector2 tPos = new(truck.GlobalPosition.X, truck.GlobalPosition.Z);
                minDistToCorner = MathF.Min(minDistToCorner, tPos.DistanceTo(cornerXZ));
                totalSamples++;
                if (truck.OnRoadNow) onRoadSamples++;

                if (revetSite.DistanceToSite(truck.GlobalPosition) <= EaboRules.Load().SiteArrivalRadiusM
                    || truck.ConvoyState == SupportConvoyState.Unloading
                    || truck.DeliveriesCompleted > 0)
                    truckArrived = true;
                if (revetSite.DistanceToSite(nmesis.GlobalPosition) <= 45f)
                    nmesisArrived = true;

                if (truckArrived && nmesisArrived) break;
            }

            float onRoadRatio = totalSamples > 0 ? (float)onRoadSamples / totalSamples : 0f;
            Check(truckArrived && nmesisArrived,
                $"Both SupportResupplyVehicle ({truckArrived}) and NmesisVehicle ({nmesisArrived}) arrived at Player_Revetment");
            Check(onRoadRatio >= 0.90f && minDistToCorner <= 16f,
                $"Vehicle stayed on player-built L-road around corner (onRoad={onRoadRatio * 100f:0.0}%, cornerPassDist={minDistToCorner:0.0}m)");
        }
        finally
        {
            TerrainWorld.GroundHeightOverride = null;
            LogisticsRules.SetOverride(null);
            EaboRules.SetOverride(null);
            if (GodotObject.IsInstanceValid(stage))
            {
                stage.GetParent()?.RemoveChild(stage);
                stage.QueueFree();
            }
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        }
    }
}
