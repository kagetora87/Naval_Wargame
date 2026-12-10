using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using NavalWargame.Ships;
using NavalWargame.Ui.Missions;
using NavalWargame.World;
using NavalWargame.World.Campaign;
using NavalWargame.World.Missions;
using NavalWargame.World.Scenarios;

namespace NavalWargame.Dev.Missions;

/// <summary>
/// Headless verification gate for Slice 8 Phase 3 (<c>--mission-editor-ui-selftest</c>).
/// Programmatically authors a mission via <see cref="MissionEditorPanel"/> with 1 <see cref="TriggerZone"/>,
/// 1 <see cref="PatrolRoute"/>, and 1 <see cref="MissionEvent"/> (<c>UnitEntersZone → SendFlashTraffic + SpawnWave</c>),
/// saves v2 JSON, reloads via <see cref="ScenarioLoader"/>, and verifies <see cref="FlashTrafficBanner"/>
/// receives the live alert when triggered, plus <see cref="InstructorInjectDrawer"/> manual inject firing.
/// </summary>
public static class MissionEditorUiSelfTest
{
    private const string TempMissionPath = "user://scenarios/mission_editor_ui_selftest.json";
    private const string TempCampaignPath = "user://campaigns/mission_editor_ui_selftest_camp.json";

    private static int _failures;

    public static async void Run(SceneTree tree)
    {
        _failures = 0;
        GD.Print("=== MISSION EDITOR UI SELFTEST (--mission-editor-ui-selftest) ===");
        double prevScale = Engine.TimeScale;

        var uiLayer = new CanvasLayer { Name = "MissionEditorUiTestLayer" };
        var worldHost = new Node3D { Name = "MissionEditorUiTestWorld" };
        tree.Root.AddChild(uiLayer);
        tree.Root.AddChild(worldHost);

        ScenarioRuntime runtime = null;
        try
        {
            var editor = new MissionEditorPanel { Name = "TestMissionEditorPanel" };
            var banner = new FlashTrafficBanner { Name = "TestFlashTrafficBanner" };
            var instructor = new InstructorInjectDrawer
            {
                Name = "TestInstructorDrawer",
                InstructorMode = true,
                FlashBanner = banner,
            };

            uiLayer.AddChild(editor);
            uiLayer.AddChild(banner);
            uiLayer.AddChild(instructor);
            await WaitFrames(tree, 2);

            // 1. Exercise all 4 tabs and faction toggles
            editor.SelectTab(MissionEditorPanel.TabUnits);
            Check(editor.ActiveTab == MissionEditorPanel.TabUnits, "Tab 0 (UNITS) selected cleanly");

            editor.SelectFaction(0);
            editor.SelectUnitClass("ddg51");
            var ddgSpec = editor.PlaceUnitAt(new Vector3(-1150f, 0f, 0f), headingDeg: 90f);
            ddgSpec.SpeedKn = 30f;
            Check(editor.WorkingDefinition.Units.Count == 1 && ddgSpec.Callsign == "USN-DDG51-1",
                $"Placed Blue unit via MissionEditorPanel: {ddgSpec.Callsign}");

            // 2. Author 1 TriggerZone + 1 PatrolRoute on Tab 1 (ZONES & ROUTES)
            editor.SelectTab(MissionEditorPanel.TabZonesRoutes);
            Check(editor.ActiveTab == MissionEditorPanel.TabZonesRoutes, "Tab 1 (ZONES & ROUTES) selected cleanly");

            var zone = editor.AddCircleZone("Ambush Strait", new Vector3(0f, 0f, 0f), 750f, "Cyan");
            var route = editor.AddPatrolRoute(
                "Strait Transit",
                new[] { new Vector3(-350f, 0f, 0f), new Vector3(1200f, 0f, 0f) },
                isShippingLane: false,
                assignedCallsign: ddgSpec.Callsign);
            route.SpeedKn = 30f;
            Check(editor.WorkingDefinition.TriggerZones.Count == 1 && zone.Id == "ambush_strait",
                $"Authored TriggerZone '{zone.Label}' (id={zone.Id}, r={zone.RadiusM:0}m)");
            Check(editor.WorkingDefinition.PatrolRoutes.Count == 1 && route.Waypoints.Count == 2,
                $"Authored PatrolRoute '{route.Label}' ({route.Waypoints.Count} waypoints)");

            // 3. Author UnitEntersZone -> SendFlashTraffic + SpawnWave via starter template on Tab 2 (EVENTS)
            editor.SelectTab(MissionEditorPanel.TabEvents);
            Check(editor.ActiveTab == MissionEditorPanel.TabEvents, "Tab 2 (EVENTS) selected cleanly");

            var ambushEv = editor.AddTemplateEvent("ambush_zone");
            Check(ambushEv != null
                && ambushEv.Trigger.Kind == MissionTriggerKind.UnitEntersZone
                && ambushEv.Trigger.ZoneId == zone.Id
                && ambushEv.Actions.Any(a => a.Kind == MissionActionKind.SendFlashTraffic)
                && ambushEv.Actions.Any(a => a.Kind == MissionActionKind.SpawnWave),
                $"Starter template 'ambush_zone' wired UnitEntersZone({ambushEv?.Trigger?.ZoneId}) -> SendFlashTraffic + SpawnWave");

            // Also add a ManualInstructorInject event to test InstructorInjectDrawer live firing
            var manualEv = editor.AddEvent(new MissionEvent
            {
                Id = "evt_wc_manual",
                Name = "White-Cell Warning",
                FireOnce = false,
                Trigger = MissionTriggerSpec.ManualInstructorInject(),
                Actions = new List<MissionActionSpec>
                {
                    MissionActionSpec.SendFlashTraffic("WHITE-CELL", "SIMULATED RADAR JAMMING ACTIVE", FlashSeverity.Warning),
                },
            });
            Check(manualEv != null && editor.WorkingDefinition.MissionEvents.Count == 2,
                "Added ManualInstructorInject event cleanly");

            // 4. Exercise Tab 3 (CAMPAIGN) save round-trip
            editor.SelectTab(MissionEditorPanel.TabCampaign);
            Check(editor.ActiveTab == MissionEditorPanel.TabCampaign, "Tab 3 (CAMPAIGN) selected cleanly");
            editor.AddCampaignNode("sortie_custom", TempMissionPath, interSortieHours: 8f);
            string savedCamp = editor.SaveCampaign(TempCampaignPath);
            var reloadedCamp = CampaignChainDefinition.LoadFromFile(savedCamp);
            Check(reloadedCamp != null && reloadedCamp.Nodes.Any(n => n.NodeId == "sortie_custom"),
                $"Campaign saved & reloaded cleanly from {savedCamp}");

            // 5. Save authored mission v2 JSON & reload via ScenarioLoader
            string savedPath = editor.SaveMission(TempMissionPath);
            var reloadedDef = ScenarioDefinition.LoadFromFile(savedPath);
            Check(reloadedDef != null
                && reloadedDef.SchemaVersion == ScenarioDefinition.CurrentSchemaVersion
                && reloadedDef.TriggerZones.Count == 1
                && reloadedDef.PatrolRoutes.Count == 1
                && reloadedDef.MissionEvents.Count == 2,
                $"Saved & reloaded v2 ScenarioDefinition JSON ({savedPath})");

            // 6. Spawn reloaded mission via ScenarioLoader and step at 15x until DDG enters zone
            Engine.TimeScale = 15.0;
            runtime = ScenarioLoader.LoadAndSpawn(savedPath, worldHost, new ScenarioLoadOptions
            {
                SkipTerrainGeneration = true,
                StartAar = false,
                CampaignModeOverride = CampaignMode.RealisticTraining,
            });
            Check(runtime != null && runtime.MissionDirector != null,
                "ScenarioLoader spawned authored v2 mission with active MissionDirector");

            await WaitFrames(tree, 2);

            double elapsed = 0.0;
            const double maxSimSec = 180.0;
            while (elapsed < maxSimSec && banner.History.Count == 0)
            {
                await ToSignal(tree, SceneTree.SignalName.ProcessFrame);
                elapsed = runtime.MissionDirector.SimClockSec;
            }

            int ambushFires = runtime.MissionDirector.GetEventFireCount(ambushEv.Id);
            int redShips = runtime.MissionDirector.TrackedUnits.Count(u => u != null && u.Side == 1 && u.IsAlive);
            Check(ambushFires >= 1, $"UnitEntersZone event fired during live simulation (fires={ambushFires}, t={elapsed:0.1}s)");
            Check(redShips >= 2, $"SpawnWave spawned Red Houbei ambush wave (redShips={redShips})");
            Check(banner.IsToastVisible && banner.History.Count >= 1
                && banner.CurrentMessage != null
                && banner.CurrentMessage.Severity == FlashSeverity.Flash
                && banner.CurrentMessage.Headline == "SATINT",
                $"FlashTrafficBanner received live FLASH alert: '{FlashTrafficBanner.FormatTrafficLine(banner.CurrentMessage)}'");

            // 7. Verify ACK + History toggle on FlashTrafficBanner
            banner.AcknowledgeCurrent();
            Check(!banner.IsToastVisible && banner.History.Count >= 1,
                "FlashTrafficBanner AcknowledgeCurrent dismissed toast while preserving history");
            banner.SetHistoryOpen(true);
            Check(banner.IsHistoryOpen, "FlashTrafficBanner history drawer opens cleanly");
            banner.SetHistoryOpen(false);

            // 8. Verify White-Cell InstructorInjectDrawer fires ManualInstructorInject live
            instructor.RefreshInjects();
            bool manualOk = instructor.FireInject("evt_wc_manual");
            Check(manualOk && banner.History.Count >= 2 && banner.CurrentMessage?.Headline == "WHITE-CELL",
                $"InstructorInjectDrawer fired ManualInstructorInject and delivered alert to FlashTrafficBanner (history={banner.History.Count})");
        }
        catch (Exception ex)
        {
            _failures++;
            GD.PrintErr($"[FAIL] Unhandled exception in MissionEditorUiSelfTest: {ex}");
        }
        finally
        {
            Engine.TimeScale = prevScale;
            if (runtime != null && GodotObject.IsInstanceValid(runtime))
            {
                runtime.GetParent()?.RemoveChild(runtime);
                runtime.QueueFree();
            }
            if (GodotObject.IsInstanceValid(uiLayer)) uiLayer.QueueFree();
            if (GodotObject.IsInstanceValid(worldHost)) worldHost.QueueFree();
            CleanupFile(TempMissionPath);
            CleanupFile(TempCampaignPath);
        }

        if (_failures == 0)
            GD.Print("PASS: --mission-editor-ui-selftest (all checks passed)");
        else
            GD.PrintErr($"FAIL: --mission-editor-ui-selftest ({_failures} failure(s))");

        GameQuit.Request(tree, _failures == 0 ? 0 : 1);
    }

    private static async Task WaitFrames(SceneTree tree, int count)
    {
        for (int i = 0; i < count; i++)
            await ToSignal(tree, SceneTree.SignalName.ProcessFrame);
    }

    private static SignalAwaiter ToSignal(SceneTree tree, StringName signal) =>
        tree.ToSignal(tree, signal);

    private static void CleanupFile(string path)
    {
        if (FileAccess.FileExists(path))
            DirAccess.RemoveAbsolute(ProjectSettings.GlobalizePath(path));
    }

    private static void Check(bool cond, string label)
    {
        if (cond)
        {
            GD.Print($"  [OK] {label}");
        }
        else
        {
            _failures++;
            GD.PrintErr($"  [FAIL] {label}");
        }
    }
}
