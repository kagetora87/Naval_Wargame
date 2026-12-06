using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using NavalWargame.Ships;
using NavalWargame.Weapons.Sm6;
using NavalWargame.World;
using NavalWargame.World.Campaign;
using NavalWargame.World.Scenarios;
using NavalWargame.World.Theater;

namespace NavalWargame.Dev.Missions;

/// <summary>
/// Headless verification gate for Slice 8 Phase 2 (<c>--campaign-chain-selftest</c>):
///   - Part A: Pure graph verification of <see cref="CampaignChainDefinition"/> branching
///     (<c>NextOnVictoryNodeId</c>, <c>NextOnPartialNodeId</c>, <c>NextOnDefeatNodeId</c>, null termination)
///     and validation of <c>res://campaigns/first_island_chain.json</c>.
///   - Part B: Live 2-sortie carryover via <see cref="CampaignChainRunner"/> + <see cref="ScenarioLoader"/>:
///     expend 6 SM-6 cells and damage DDG hull in Sortie 1, complete with Victory, advance 12 inter-sortie
///     hours, save/reload campaign progress, launch Sortie 2, and verify expended VLS cells and partial
///     shipyard repair carry over accurately.
/// </summary>
public static class CampaignChainSelfTest
{
    private const string SampleCampaignPath = "res://campaigns/first_island_chain.json";
    private const string TempS1Path = "user://campaign_chain_s1_tmp.json";
    private const string TempS2Path = "user://campaign_chain_s2_tmp.json";
    private const string TempChainPath = "user://campaign_chain_def_tmp.json";
    private const string TempSavePath = "user://campaigns/campaign_chain_selftest_save.json";

    private static int _fails;

    private static void Check(bool ok, string label)
    {
        GD.Print($"{(ok ? "  ok  " : "  FAIL")} {label}");
        if (!ok) _fails++;
    }

    public static async void Run(SceneTree tree)
    {
        _fails = 0;
        GD.Print("=== CAMPAIGN CHAIN SELFTEST (--campaign-chain-selftest) ===");

        if (tree.CurrentScene != null)
            tree.CurrentScene.ProcessMode = Node.ProcessModeEnum.Disabled;

        try
        {
            PartA();
            await PartB(tree);
        }
        catch (Exception ex)
        {
            _fails++;
            GD.Print($"  FAIL Unhandled exception: {ex}");
        }
        finally
        {
            Engine.TimeScale = 1.0;
            ScenarioLoader.RestoreDefaultRulesAndState();
        }

        GD.Print(_fails == 0 ? "CAMPAIGN CHAIN SELFTEST PASS" : $"CAMPAIGN CHAIN SELFTEST FAILED ({_fails})");
        GameQuit.Request(tree, _fails == 0 ? 0 : 1);
    }

    // -------------------------------------------------------------------------
    // Part A: Pure Graph & Sample Campaign JSON Validation
    // -------------------------------------------------------------------------
    private static void PartA()
    {
        GD.Print("--- A: pure CampaignChainDefinition graph branching & sample JSON ---");

        var sample = CampaignChainDefinition.LoadFromFile(SampleCampaignPath);
        Check(sample != null && sample.Id == "first_island_chain" && sample.Nodes.Count == 4,
            $"Loaded sample branching campaign '{SampleCampaignPath}' ({sample?.Nodes.Count ?? 0} nodes)");

        if (sample != null)
        {
            var rt = CampaignChainDefinition.FromJson(sample.ToJson());
            bool roundTripOk = rt.Id == sample.Id
                && rt.Title == sample.Title
                && rt.DefaultMode == sample.DefaultMode
                && rt.StartNodeId == sample.StartNodeId
                && rt.Nodes.Count == sample.Nodes.Count;
            Check(roundTripOk, "CampaignChainDefinition JSON round-trip preserves metadata and all nodes");

            bool allScenariosExist = sample.Nodes.All(n => ScenarioLoader.ScenarioExists(n.ScenarioPath));
            Check(allScenariosExist, "All scenario paths in first_island_chain.json exist in res://scenarios/");

            string onWin = sample.ResolveNextNodeId("sortie_1_dark_ocean", MissionResult.Victory);
            string onPartial = sample.ResolveNextNodeId("sortie_1_dark_ocean", MissionResult.Partial);
            string onLoss = sample.ResolveNextNodeId("sortie_1_dark_ocean", MissionResult.Defeat);
            Check(
                onWin == "sortie_2a_strait_denial"
                && onPartial == "sortie_2b_saturation_defense"
                && onLoss == "sortie_2b_saturation_defense",
                $"Branching resolved accurately (Victory->{onWin}, Partial->{onPartial}, Defeat->{onLoss})");

            string winTo3 = sample.ResolveNextNodeId("sortie_2a_strait_denial", MissionResult.Victory);
            string defeatEnd = sample.ResolveNextNodeId("sortie_2a_strait_denial", MissionResult.Defeat);
            string finalEnd = sample.ResolveNextNodeId("sortie_3_joint_capstone", MissionResult.Victory);
            Check(
                winTo3 == "sortie_3_joint_capstone" && defeatEnd == null && finalEnd == null,
                "Campaign graph advances to capstone on Victory and terminates cleanly on null branches");
        }
    }

    // -------------------------------------------------------------------------
    // Part B: Live 2-Sortie Carryover (VLS + Partial Shipyard Repair + Save/Reload)
    // -------------------------------------------------------------------------
    private static async Task PartB(SceneTree tree)
    {
        GD.Print("--- B: live 2-sortie CampaignChainRunner carryover & save/reload ---");

        ScenarioDefinition BuildSortie(string id, string title) => new()
        {
            SchemaVersion = ScenarioDefinition.CurrentSchemaVersion,
            Meta = new ScenarioMeta { Id = id, Title = title, Author = "SelfTest" },
            Environment = new ScenarioEnvironment
            {
                MapSeed = 11,
                GenerateTerrain = false,
                WeatherFile = "res://world/conditions/weather/clear.tres",
                WindSpeedMs = 6f,
            },
            Ruleset = new RulesetConfig
            {
                CampaignMode = CampaignMode.RealisticTraining,
                EnforceFuelAndAmmo = true,
            },
            Units = new List<UnitSpawnSpec>
            {
                new()
                {
                    Id = "blue_ddg_camp",
                    Side = 0,
                    ClassId = "ddg51",
                    Callsign = "DDG_CAMPAIGN_1",
                    Position = new Vec3Spec(0f, 0f, 0f),
                    HeadingDeg = 0f,
                    SpeedKn = 12f,
                },
                new()
                {
                    Id = "red_houbei_camp",
                    Side = 1,
                    ClassId = "houbei",
                    Callsign = "RED_RAIDER_1",
                    Position = new Vec3Spec(0f, 0f, -15000f),
                    HeadingDeg = 180f,
                    SpeedKn = 18f,
                },
            },
            Objectives = new List<ObjectiveSpec>
            {
                new() { Id = "o_surv", Description = "Keep DDG afloat", Kind = ObjectiveKind.SurviveUnit, TargetSide = 0, TargetUnitOrClass = "DDG_CAMPAIGN_1" },
            },
        };

        BuildSortie("camp_sortie_1", "Campaign Sortie 1").SaveToFile(TempS1Path);
        BuildSortie("camp_sortie_2", "Campaign Sortie 2").SaveToFile(TempS2Path);

        var chain = new CampaignChainDefinition
        {
            Id = "campaign_chain_selftest",
            Title = "2-Sortie Carryover Verification",
            DefaultMode = CampaignMode.RealisticTraining,
            StartNodeId = "sortie_1",
            Nodes = new List<CampaignNode>
            {
                new()
                {
                    NodeId = "sortie_1",
                    Title = "Sortie 1",
                    ScenarioPath = TempS1Path,
                    InterSortieHours = 0f,
                    NextOnVictoryNodeId = "sortie_2",
                    NextOnPartialNodeId = "sortie_2",
                    NextOnDefeatNodeId = null,
                },
                new()
                {
                    NodeId = "sortie_2",
                    Title = "Sortie 2",
                    ScenarioPath = TempS2Path,
                    InterSortieHours = 12f,
                    NextOnVictoryNodeId = null,
                    NextOnPartialNodeId = null,
                    NextOnDefeatNodeId = null,
                },
            },
        };
        Check(chain.SaveToFile(TempChainPath) == Error.Ok, $"Saved temporary 2-sortie chain JSON to {TempChainPath}");

        var runner = CampaignChainRunner.StartNewFromFile(TempChainPath, CampaignMode.RealisticTraining, TempSavePath);
        Check(runner != null && runner.CurrentNode?.NodeId == "sortie_1",
            "CampaignChainRunner initialized at StartNodeId 'sortie_1' in RealisticTraining mode");

        // --- Sortie 1 ---
        var world1 = new Node3D { Name = "CampaignSortie1World" };
        tree.Root.AddChild(world1);
        var rt1 = runner.LaunchCurrentSortie(world1, new ScenarioLoadOptions
        {
            SkipTerrainGeneration = true,
            StartAar = false,
        });
        await Frames(tree, 2);

        var ddg1 = Ship.All.FirstOrDefault(s => s.Name == "DDG_CAMPAIGN_1");
        var sm6_1 = ddg1?.GetNodeOrNull<Sm6VlsLauncher>("Sm6Vls");

        // Register an intact friendly Shipyard with 2 SM-6 in stock so 12h reloads 2 cells (leaving 4 expended)
        // and performs partial hull repair (12h * 80 HP/h = 960 HP out of 1300 HP missing)
        var siteReg = new TheaterSiteRegistry { Name = "TheaterSiteRegistry" };
        rt1.AddChild(siteReg);
        var shipyard = new TheaterSite
        {
            Name = "A shipyard",
            Kind = TerrainGenerator.SiteKind.Shipyard,
            Side = 0,
            Hp = 500f,
            MaxHp = 500f,
            FuelTons = 2000f,
            MaxFuelTons = 4000f,
            RepairSlots = 2,
        };
        shipyard.VlsStocks.Sm6 = 2;
        siteReg.AddSite(shipyard);

        bool setupOk = ddg1 != null && sm6_1 != null && ddg1.Damage?.State?.Sections.Count >= 2;
        if (setupOk)
        {
            sm6_1.ExpendCells(6);
            ddg1.Damage.State.Sections[0].Hp = 0f;
            ddg1.Damage.State.Sections[0].Destroyed = true;
            ddg1.Damage.State.Sections[1].Hp = 700f;
            ddg1.Speed = 0f;
            ddg1.OrderSpeedKnots(0f);
            await Frames(tree, 2);
        }
        Check(setupOk && sm6_1.ExpendedCount == 6 && ddg1.Damage.State.Sections[0].Hp < 50f && ddg1.Unrep?.DockedSite == shipyard,
            $"Sortie 1 applied 6 SM-6 expenditures, hull damage (sec0={ddg1?.Damage?.State?.Sections[0].Hp:0}/1000, sec1=700/1000), and moored at '{ddg1?.Unrep?.DockedSite?.Name}'");

        var realRules = new CampaignRules
        {
            Mode = CampaignMode.RealisticTraining,
            RealisticTimeScale = 1.0f,
            BetweenSortieShipyardHpPerHour = 80f,
            BetweenSortieVlsHoursPerCell = 1.5f,
        };
        var trans1 = runner.CompleteCurrentSortie(rt1, MissionResult.Victory, rulesOverride: realRules, autoSave: true);

        bool trans1Ok = trans1 != null
            && trans1.Outcome == MissionResult.Victory
            && trans1.NextNodeId == "sortie_2"
            && Mathf.IsEqualApprox(trans1.InterSortieHoursAdvanced, 12f)
            && !trans1.CampaignComplete
            && runner.Progress.SortiesCompleted == 1
            && runner.Progress.SortieHistory.Count == 1
            && Mathf.IsEqualApprox((float)runner.Progress.State.CampaignClockHours, 12f, 0.01f);
        Check(trans1Ok,
            $"Sortie 1 completed with Victory -> advanced 12h to 'sortie_2' (grade={trans1?.GradeReport?.Grade}, clock={runner.Progress.State.CampaignClockHours:0.0}h)");

        // Clean up Sortie 1 scene before reloading save
        world1.GetParent()?.RemoveChild(world1);
        world1.QueueFree();
        ScenarioLoader.RestoreDefaultRulesAndState();
        await Frames(tree, 2);

        // --- Save / Reload Round-Trip ---
        var reloaded = CampaignChainRunner.LoadProgress(TempSavePath);
        bool reloadOk = reloaded != null
            && FileAccess.FileExists(TempSavePath)
            && reloaded.CurrentNode?.NodeId == "sortie_2"
            && reloaded.Progress.SortiesCompleted == 1
            && reloaded.Progress.SortieHistory.Count == 1
            && Mathf.IsEqualApprox((float)reloaded.Progress.State.CampaignClockHours, 12f, 0.01f)
            && reloaded.Progress.State.Units.Any(u => u.Name == "DDG_CAMPAIGN_1" && u.Sm6Expended == 4 && u.ShipyardRepairHoursRemaining > 0f);
        Check(reloadOk,
            $"Campaign save/reload round-trip preserved node='sortie_2', clock=12h, Sm6Expended=4, and active repair timer ({TempSavePath})");

        // --- Sortie 2 Live Carryover ---
        var world2 = new Node3D { Name = "CampaignSortie2World" };
        tree.Root.AddChild(world2);
        var rt2 = reloaded.LaunchCurrentSortie(world2, new ScenarioLoadOptions
        {
            SkipTerrainGeneration = true,
            StartAar = false,
        });
        await Frames(tree, 2);

        var ddg2 = Ship.All.FirstOrDefault(s => s.Name == "DDG_CAMPAIGN_1");
        var sm6_2 = ddg2?.GetNodeOrNull<Sm6VlsLauncher>("Sm6Vls");
        float sec0Hp = ddg2?.Damage?.State?.Sections[0].Hp ?? -1f;
        float sec1Hp = ddg2?.Damage?.State?.Sections[1].Hp ?? -1f;
        bool sec0NotDestroyed = !(ddg2?.Damage?.State?.Sections[0].Destroyed ?? true);
        int s2BaselineExpended = rt2?.Grader?.EvaluateLive().Metrics.Sm6Expended ?? -1;

        bool carryoverOk = ddg2 != null
            && sm6_2 != null
            && sm6_2.ExpendedCount == 4
            && sec0Hp >= 950f && sec0Hp <= 970f && sec0NotDestroyed
            && sec1Hp >= 695f && sec1Hp <= 705f
            && s2BaselineExpended == 0;
        Check(carryoverOk,
            $"Sortie 2 carried over VLS (Sm6Expended={sm6_2?.ExpendedCount ?? -1}, graderBaselineDelta={s2BaselineExpended}) & partial shipyard repair (sec0={sec0Hp:0}/1000, sec1={sec1Hp:0}/1000)");

        // Finish Sortie 2 -> campaign terminates cleanly
        var trans2 = reloaded.CompleteCurrentSortie(rt2, MissionResult.Victory, autoSave: true);
        Check(
            trans2.CampaignComplete
            && reloaded.IsComplete
            && reloaded.Progress.SortiesCompleted == 2
            && reloaded.Progress.SortieHistory.Count == 2
            && reloaded.Progress.FinalOutcome == MissionResult.Victory,
            $"Sortie 2 concluded campaign cleanly (Sorties={reloaded.Progress.SortiesCompleted}, OverallGrade={reloaded.OverallGrade} {reloaded.AverageScore:0.0}/100)");

        world2.GetParent()?.RemoveChild(world2);
        world2.QueueFree();
        ScenarioLoader.RestoreDefaultRulesAndState();
        await Frames(tree, 2);
    }

    private static async Task Frames(SceneTree tree, int n = 2)
    {
        for (int i = 0; i < n; i++)
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
    }
}
