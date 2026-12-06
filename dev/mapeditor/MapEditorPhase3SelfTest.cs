using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using NavalWargame.Aircraft.Airbase;
using NavalWargame.Ui.Scenarios;
using NavalWargame.World;
using NavalWargame.World.Editor;
using NavalWargame.World.Scenarios;
using NavalWargame.World.Theater;

namespace NavalWargame.Dev.MapEditor;

/// <summary>
/// Headless verification gate for Slice 7 Phase 3 (IslandMapEditorPanel, 4-tab visual palette,
/// 80x80 SubViewport thumbnail cache, all 5 built-in CompoundStamps + custom stamp save/load,
/// dragged connecting road, and full ScenarioEditor -> ScenarioLoader round-trip):
///   <c>godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --mapeditor-p3-selftest</c>
/// </summary>
public static class MapEditorPhase3SelfTest
{
    private const string TempLayoutName = "p3_selftest_layout";
    private const string TempStampName = "p3_selftest_custom_stamp";
    private const string TempScenarioPath = "user://scenarios/p3_selftest_scenario.json";

    private static int _fails;

    private static void Check(bool ok, string what)
    {
        GD.Print($"{(ok ? "  ok  " : "  FAIL")} {what}");
        if (!ok) _fails++;
    }

    public static async void Run(SceneTree tree)
    {
        _fails = 0;
        GD.Print("=== MAP EDITOR PHASE 3 SELFTEST (--mapeditor-p3-selftest) ===");

        if (tree.CurrentScene != null)
            tree.CurrentScene.ProcessMode = Node.ProcessModeEnum.Disabled;

        string savedLayoutPath = "";
        string savedStampPath = "";
        Node root = tree.CurrentScene ?? tree.Root;
        var stage = new Node3D { Name = "MapEditorPhase3Stage" };
        root.AddChild(stage);

        try
        {
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);

            // 1. Verify all 5 built-in CompoundStamps exist with expected compositions
            Check(CompoundStamps.BuiltIn.Count == 5, $"CompoundStamps exposes all 5 built-in compounds (count={CompoundStamps.BuiltIn.Count})");
            Check(CompoundStamps.Find(CompoundStamps.MountainRadarId)?.Buildings.Count == 4
                && CompoundStamps.Find(CompoundStamps.MountainRadarId)?.Networks.Count == 1,
                "Mountain Radar Station has 4 buildings + perimeter fence");
            Check(CompoundStamps.Find(CompoundStamps.MunitionsDepotId)?.Buildings.Count >= 6
                && CompoundStamps.Find(CompoundStamps.MunitionsDepotId)?.Networks.Count == 1,
                "Munitions & Fuel Depot has igloos, fuel twins, warehouse, containers + road stub");
            Check(CompoundStamps.Find(CompoundStamps.NavalPierId)?.Buildings.Count >= 6,
                "Naval Pier Complex has quay walls, pier, endcap, STS crane, warehouse & containers");
            Check(CompoundStamps.Find(CompoundStamps.EaboBatteryId)?.Buildings.Count == 4,
                "EABO Missile Battery has 2x revetments, helipad & mobile generator");
            Check(CompoundStamps.Find(CompoundStamps.FishingHamletId)?.Buildings.Count == 5,
                "Coastal Fishing Hamlet has 3x coastal houses, fishing jetty & harbor tug");

            // 2. Mount ScenarioEditor + docked IslandMapEditorPanel on live Seed 11 TerrainWorld
            ScenarioLoader.ResetSimulationState();
            var terrain = new TerrainWorld { Name = "TerrainWorld", Visible = false };
            stage.AddChild(terrain);
            terrain.Generate(11);

            var editor = new ScenarioEditor { Name = "ScenarioEditor" };
            stage.AddChild(editor);
            editor.NewScenario("p3_selftest_scenario", "Phase 3 Map Editor Exercise");
            editor.SetMapEditorMode(true);
            var panel = editor.MapEditorPanel;
            Check(panel != null && editor.MapEditorMode && panel.Visible,
                "ScenarioEditor switches cleanly into docked IslandMapEditorPanel mode");

            panel.ResetLayout(11, TempLayoutName);
            panel.BindContext(terrain, null, editor.Draft);

            // 3. Verify 4-tab UI + 80x80 thumbnail cache generation for catalog entries
            int validThumbs = 0;
            string[] probeAssets =
            {
                IslandAssetCatalog.Resolve("helipad_concrete").AssetPath,
                IslandAssetCatalog.Resolve("ammo_igloo").AssetPath,
                IslandAssetCatalog.Resolve("radome_tower_tall").AssetPath,
                IslandAssetCatalog.Resolve("pier_straight").AssetPath,
                IslandAssetCatalog.Resolve("revetment_u_vehicle").AssetPath,
                IslandAssetCatalog.Resolve("coastal_house_med").AssetPath,
            };
            foreach (string ap in probeAssets)
            {
                var tex = await panel.GetOrGenerateThumbnailAsync(ap, Colors.Cyan);
                if (tex != null && tex.GetWidth() == IslandMapEditorPanel.ThumbnailSizePx && tex.GetHeight() == IslandMapEditorPanel.ThumbnailSizePx)
                    validThumbs++;
            }
            Check(validThumbs == probeAssets.Length && panel.CachedThumbnailCount >= probeAssets.Length,
                $"SubViewport thumbnail cache generated valid 80x80 textures ({validThumbs}/{probeAssets.Length}, cached={panel.CachedThumbnailCount})");

            // Exercise all 4 tabs and faction filter toggles without errors
            for (int t = 0; t < 4; t++)
                panel.SelectTab((IslandMapEditorPanel.PaletteTab)t);
            for (int f = 0; f < 4; f++)
                panel.SelectFaction((IslandMapEditorPanel.FactionFilter)f);
            panel.SelectFaction(IslandMapEditorPanel.FactionFilter.Blue);

            // 4. Stamp all 5 built-in CompoundStamps on Seed 11 Island A
            var siteBase = terrain.Gen.Sites.FirstOrDefault(s => s.Landmass == 0 && s.Kind == TerrainGenerator.SiteKind.Base);
            var siteRadar = terrain.Gen.Sites.FirstOrDefault(s => s.Landmass == 0 && s.Kind == TerrainGenerator.SiteKind.Radar);
            var sitePier = terrain.Gen.Sites.FirstOrDefault(s => s.Landmass == 0 && s.Kind is TerrainGenerator.SiteKind.Pier or TerrainGenerator.SiteKind.Harbour);

            Vector2 baseXZ = siteBase?.Pos ?? new Vector2(-8000f, 0f);
            Vector2 radarXZ = siteRadar?.Pos ?? (baseXZ + new Vector2(400f, -400f));
            Vector2 pierXZ = sitePier?.Pos ?? (baseXZ + new Vector2(0f, 600f));

            Vector3 depotPos = new(baseXZ.X - 130f, terrain.HeightAt(baseXZ - new Vector2(130f, 0f)), baseXZ.Y);
            Vector3 batteryPos = new(baseXZ.X + 130f, terrain.HeightAt(baseXZ + new Vector2(130f, 0f)), baseXZ.Y);
            Vector3 radarPos = new(radarXZ.X, terrain.HeightAt(radarXZ), radarXZ.Y);
            Vector3 pierPos = new(pierXZ.X, 0f, pierXZ.Y);
            Vector3 hamletPos = new(pierXZ.X + 180f, 0f, pierXZ.Y + 60f);

            bool s1 = panel.StampCompoundAt(CompoundStamps.MountainRadarId, radarPos, 0f, 0, "P3_Radar_Station");
            bool s2 = panel.StampCompoundAt(CompoundStamps.MunitionsDepotId, depotPos, 0f, 0, "P3_Munitions_Depot");
            bool s3 = panel.StampCompoundAt(CompoundStamps.NavalPierId, pierPos, 0f, 0, "P3_Naval_Pier");
            bool s4 = panel.StampCompoundAt(CompoundStamps.EaboBatteryId, batteryPos, 0f, 0, "P3_EABO_Battery");
            bool s5 = panel.StampCompoundAt(CompoundStamps.FishingHamletId, hamletPos, 0f, -1, "P3_Fishing_Hamlet");

            Check(s1 && s2 && s3 && s4 && s5, "All 5 built-in CompoundStamps stamped cleanly");
            int expectedMinBuildings = 4 + 8 + 8 + 4 + 5;
            Check(panel.Layout.Buildings.Count >= expectedMinBuildings && panel.Layout.Stamps.Count == 5,
                $"Layout contains all stamped buildings ({panel.Layout.Buildings.Count} >= {expectedMinBuildings}) and 5 stamp records");

            // 5. Connect Munitions Depot and EABO Missile Battery with a dragged AsphaltRoad
            var roadDrag = panel.CommitNetworkDrag(
                NetworkKind.AsphaltRoad,
                depotPos + new Vector3(60f, 0f, 4f),
                batteryPos - new Vector3(40f, 0f, 0f),
                snap15Override: false);
            Check(roadDrag != null && roadDrag.LengthM >= 100f && roadDrag.TileCount >= 5,
                $"Dragged AsphaltRoad connected Depot & EABO Battery ({roadDrag?.LengthM ?? 0f:0}m, {roadDrag?.TileCount ?? 0} tiles)");

            // 6. Test Save Selection as Stamp -> user://stamps/
            savedStampPath = panel.SaveCurrentAsStamp(TempStampName);
            var loadedUserStamp = CompoundStampDefinition.LoadFromFile(savedStampPath);
            Check(!string.IsNullOrEmpty(savedStampPath) && loadedUserStamp != null && loadedUserStamp.Buildings.Count == panel.Layout.Buildings.Count,
                $"SaveCurrentAsStamp round-tripped custom stamp cleanly ({savedStampPath})");

            // 7. Save Layout + Scenario JSON and verify ScenarioLoader reload
            savedLayoutPath = panel.SaveLayout(TempLayoutName);
            Check(!string.IsNullOrEmpty(savedLayoutPath) && editor.Draft.IslandLayoutPath == savedLayoutPath,
                $"SaveLayout saved to {savedLayoutPath} and bound ScenarioEditor.Draft.IslandLayoutPath");

            Error scenSaveErr = editor.Draft.SaveToFile(TempScenarioPath);
            Check(scenSaveErr == Error.Ok, $"ScenarioDefinition saved cleanly to {TempScenarioPath}");

            // Tear down editor stage terrain before clean ScenarioLoader reload
            stage.RemoveChild(editor);
            editor.QueueFree();
            stage.RemoveChild(terrain);
            terrain.QueueFree();
            ScenarioLoader.ResetSimulationState();
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);

            var runtime = ScenarioLoader.LoadAndSpawn(TempScenarioPath, stage, new ScenarioLoadOptions
            {
                SpawnProceduralFixedRadars = true,
                StartAar = false,
            });
            var reg = TheaterSiteRegistry.Current;
            Check(runtime != null && runtime.Terrain != null && reg != null,
                "ScenarioLoader loaded saved scenario + IslandLayoutPath cleanly");

            bool hasRadarSite = reg?.Find("P3_Radar_Station") != null;
            bool hasDepotSite = reg?.Find("P3_Munitions_Depot") != null;
            bool hasPierSite = reg?.Find("P3_Naval_Pier") != null;
            bool hasBatterySite = reg?.Find("P3_EABO_Battery") != null;
            bool hasRoadEdges = (runtime?.Terrain?.Roads?.List?.Count ?? 0) >= 2;
            bool hasLiveRadar = FixedRadarSite.All.Any(f => GodotObject.IsInstanceValid(f) && f.Site?.Name == "P3_Radar_Station");
            bool hasLiveAirbase = AirbaseController.All.Any(a => GodotObject.IsInstanceValid(a) && a.HostSite != null);

            Check(hasRadarSite && hasDepotSite && hasPierSite && hasBatterySite,
                $"Reloaded TheaterSiteRegistry contains all stamped sites (Radar={hasRadarSite}, Depot={hasDepotSite}, Pier={hasPierSite}, Battery={hasBatterySite})");
            Check(hasRoadEdges && hasLiveRadar && hasLiveAirbase,
                $"Reloaded scenario rebuilt custom road edges ({runtime?.Terrain?.Roads?.List?.Count ?? 0}), FixedRadarSite ({hasLiveRadar}), and AirbaseController ({hasLiveAirbase})");

            // Mount SitePlaceholders to verify all building + network visual meshes load cleanly
            var sp = new SitePlaceholders { Terrain = runtime.Terrain };
            runtime.Terrain.AddChild(sp);
            var vis = sp.GetNodeOrNull<Node3D>(IslandLayoutLoader.VisualsNodeName);
            bool hasRoadNet = vis?.GetNodeOrNull("RoadRibbonNetwork") != null;
            bool hasFenceNet = vis?.GetNodeOrNull("SecurityFenceNetwork") != null;
            Check(vis != null && vis.GetChildCount() >= expectedMinBuildings + 2 && hasRoadNet && hasFenceNet,
                $"SitePlaceholders instantiated all stamped buildings + welded RoadRibbonNetwork ({hasRoadNet}) & SecurityFenceNetwork ({hasFenceNet}) (nodes={vis?.GetChildCount() ?? 0})");
        }
        catch (Exception e)
        {
            GD.Print("  FAIL exception: " + e);
            _fails++;
        }
        finally
        {
            CleanupFile(savedLayoutPath);
            CleanupFile(savedStampPath);
            CleanupFile(TempScenarioPath);
            if (GodotObject.IsInstanceValid(stage))
            {
                stage.GetParent()?.RemoveChild(stage);
                stage.QueueFree();
            }
            ScenarioLoader.RestoreDefaultRulesAndState();
        }

        GD.Print(_fails == 0 ? "MAP EDITOR PHASE 3 SELFTEST PASS" : $"MAP EDITOR PHASE 3 SELFTEST FAILED ({_fails})");
        GameQuit.Request(tree, _fails == 0 ? 0 : 1);
    }

    private static void CleanupFile(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        string abs = ProjectSettings.GlobalizePath(path);
        if (File.Exists(abs)) File.Delete(abs);
    }
}
