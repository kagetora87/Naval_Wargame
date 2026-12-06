using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using NavalWargame.Aircraft;
using NavalWargame.Ships;
using NavalWargame.Vehicles;
using NavalWargame.World;
using NavalWargame.World.Campaign;
using NavalWargame.World.Scenarios;

namespace NavalWargame.Dev.Scenarios;

/// <summary>
/// Headless verification gate for Slice 6 Phase 2 (<c>--curriculum-selftest</c>).
/// Loads every <c>res://scenarios/*.json</c> via <see cref="ScenarioLoader"/>, validates every
/// referenced <c>.tres</c>/model/seed, steps each scenario for 60 s of simulated time at 15x,
/// and verifies zero runtime exceptions, zero NaN positions, valid <see cref="OpordBriefing"/>
/// metadata, and valid <see cref="ObjectiveEvaluator"/> / <see cref="DoctrineGrader"/> state.
/// </summary>
public static class CurriculumSelfTest
{
    private const string ScenariosDir = "res://scenarios";
    private static readonly string[] ExpectedFiles =
    {
        "01_dark_ocean_pid.json",
        "02_saturation_fight_hurt.json",
        "03_eabo_strait_denial.json",
        "04_air_wing_bastion.json",
        "05_joint_maritime_campaign.json",
    };

    private static readonly Dictionary<string, string> ClassModelPaths = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ddg51"] = "res://assets/ships/ddg51/ddg51.gltf",
        ["lcs2"] = "res://assets/ships/lcs2/lcs2.gltf",
        ["ssn774"] = "res://assets/ships/ssn774/ssn774.gltf",
        ["cargo_ship"] = "res://assets/ships/cargo_ship/cargo_ship.gltf",
        ["houbei"] = "res://assets/ships/houbei/houbei.gltf",
        ["clfoiler"] = "res://ships/hulls/placeholder_warship/placeholder_warship_hull.tres",
        ["jltv"] = "res://assets/vehicles/jltv/jltv.gltf",
        ["nmesis"] = "res://assets/vehicles/nmesis/nmesis.gltf",
        ["gator"] = "res://assets/vehicles/gator/gator_system.gltf",
        ["yj83_tel"] = "res://assets/vehicles/yj83_tel/yj83_tel.gltf",
        ["shahed_launcher"] = "res://assets/vehicles/shahed_launcher/shahed_launcher.gltf",
        ["fuel_tanker"] = "res://assets/vehicles/support/fuel_tanker_6x6.gltf",
        ["munitions_truck"] = "res://assets/vehicles/support/munitions_truck_6x6.gltf",
        ["p8"] = "res://assets/aircraft/p8/p8.gltf",
        ["mh60r"] = "res://assets/aircraft/mh60r/mh60r.gltf",
        ["mv22"] = "res://assets/aircraft/mv22/mv22.gltf",
        ["j11"] = "res://assets/aircraft/j11/j11.gltf",
        ["jh7"] = "res://assets/aircraft/jh7/jh7.gltf",
        ["h6"] = "res://assets/aircraft/h6/h6.gltf",
    };

    private static int _failures;

    public static async void Run(SceneTree tree)
    {
        _failures = 0;
        GD.Print("=== CURRICULUM SCENARIOS SELFTEST (--curriculum-selftest) ===");
        double prevScale = Engine.TimeScale;

        try
        {
            var files = DiscoverScenarioFiles();
            Check(files.Count >= ExpectedFiles.Length,
                $"Discovered {files.Count} scenario JSON file(s) in {ScenariosDir}");

            foreach (string expected in ExpectedFiles)
            {
                bool found = files.Any(f => f.EndsWith("/" + expected, StringComparison.OrdinalIgnoreCase));
                Check(found, $"Required curriculum file present: {ScenariosDir}/{expected}");
            }

            foreach (string path in files)
            {
                await VerifyScenarioAsync(tree, path);
            }

            // Verify capstone dual-mode compatibility (RealisticTraining override)
            string capstonePath = $"{ScenariosDir}/05_joint_maritime_campaign.json";
            if (FileAccess.FileExists(capstonePath))
            {
                var host = new Node3D { Name = "CurriculumDualModeHost" };
                tree.Root.AddChild(host);
                try
                {
                    var rt = ScenarioLoader.LoadAndSpawn(capstonePath, host, new ScenarioLoadOptions
                    {
                        SkipTerrainGeneration = true,
                        StartAar = false,
                        CampaignModeOverride = CampaignMode.RealisticTraining,
                    });
                    Check(rt != null && CampaignRules.Load().Mode == CampaignMode.RealisticTraining,
                        "05_joint_maritime_campaign supports RealisticTraining mode override cleanly");
                    if (rt != null && GodotObject.IsInstanceValid(rt))
                    {
                        rt.GetParent()?.RemoveChild(rt);
                        rt.Free();
                    }
                }
                finally
                {
                    if (GodotObject.IsInstanceValid(host))
                    {
                        host.GetParent()?.RemoveChild(host);
                        host.Free();
                    }
                    ScenarioLoader.RestoreDefaultRulesAndState();
                }
            }
        }
        catch (Exception ex)
        {
            _failures++;
            GD.Print($"  FAIL Unhandled exception in CurriculumSelfTest: {ex}");
        }
        finally
        {
            Engine.TimeScale = prevScale;
            ScenarioLoader.RestoreDefaultRulesAndState();
        }

        if (_failures == 0)
            GD.Print("CURRICULUM SELFTEST PASS");
        else
            GD.Print($"CURRICULUM SELFTEST FAILED ({_failures})");

        GameQuit.Request(tree, _failures > 0 ? 1 : 0);
    }

    private static List<string> DiscoverScenarioFiles()
    {
        var list = new List<string>();
        using var dir = DirAccess.Open(ScenariosDir);
        if (dir == null) return list;

        dir.ListDirBegin();
        while (true)
        {
            string entry = dir.GetNext();
            if (string.IsNullOrEmpty(entry)) break;
            if (dir.CurrentIsDir()) continue;
            if (!entry.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) continue;
            list.Add($"{ScenariosDir}/{entry}");
        }
        dir.ListDirEnd();
        list.Sort(StringComparer.OrdinalIgnoreCase);
        return list;
    }

    private static async Task VerifyScenarioAsync(SceneTree tree, string path)
    {
        string shortName = path.GetFile();
        GD.Print($"--- Scenario: {shortName} ---");

        var def = ScenarioDefinition.LoadFromFile(path);
        Check(def != null, $"{shortName}: JSON deserialized cleanly");
        if (def == null) return;

        // 1. Metadata & OPORD Briefing validation (accepts v1 and v2 backward-compatible schemas)
        var opord = def.Meta?.BriefingOpord;
        bool validMeta = def.SchemaVersion >= 1 && def.SchemaVersion <= ScenarioDefinition.CurrentSchemaVersion
            && !string.IsNullOrWhiteSpace(def.Meta?.Id)
            && !string.IsNullOrWhiteSpace(def.Meta?.Title)
            && !string.IsNullOrWhiteSpace(def.Meta?.DifficultyTag)
            && opord != null
            && !string.IsNullOrWhiteSpace(opord.Situation)
            && !string.IsNullOrWhiteSpace(opord.Mission)
            && !string.IsNullOrWhiteSpace(opord.Execution)
            && !string.IsNullOrWhiteSpace(opord.IntelEstimate)
            && !string.IsNullOrWhiteSpace(opord.RoeSummary)
            && !string.IsNullOrWhiteSpace(opord.SvpWeatherSummary)
            && opord.EstimatedRedOob != null && opord.EstimatedRedOob.Count > 0;
        Check(validMeta, $"{shortName}: valid SchemaVersion, Meta ({def.Meta?.DifficultyTag}), and complete OpordBriefing");

        // 2. Referenced .tres, models & seed validation
        bool validSeed = def.Environment != null && def.Environment.MapSeed > 0;
        bool validWeather = def.Environment != null
            && !string.IsNullOrWhiteSpace(def.Environment.WeatherFile)
            && ResourceLoader.Exists(def.Environment.WeatherFile);
        var missingAssets = new List<string>();

        foreach (var u in def.Units)
        {
            string cls = ScenarioDefinition.NormalizeClassId(u.ClassId);
            if (!ClassModelPaths.TryGetValue(cls, out string modelPath) || !ResourceLoader.Exists(modelPath))
                missingAssets.Add($"model:{cls}");
            if (!string.IsNullOrWhiteSpace(u.LoadoutPath) && !ResourceLoader.Exists(u.LoadoutPath))
                missingAssets.Add($"loadout:{u.LoadoutPath}");
        }
        foreach (var ab in def.Airbases)
        {
            foreach (var sq in ab.Squadrons)
            {
                if (!string.IsNullOrWhiteSpace(sq.LoadoutPath) && !ResourceLoader.Exists(sq.LoadoutPath))
                    missingAssets.Add($"sq_loadout:{sq.LoadoutPath}");
            }
        }
        Check(validSeed && validWeather && missingAssets.Count == 0,
            $"{shortName}: seed={def.Environment?.MapSeed}, weather & all referenced .tres/models exist" +
            (missingAssets.Count > 0 ? $" (missing: {string.Join(", ", missingAssets)})" : ""));

        // 3. Live ScenarioLoader spawn & 60 s simulated step at 15x
        var host = new Node3D { Name = $"CurriculumHost_{def.Meta.Id}" };
        tree.Root.AddChild(host);
        ScenarioRuntime runtime = null;
        try
        {
            runtime = ScenarioLoader.LoadAndSpawn(path, host, new ScenarioLoadOptions
            {
                SkipTerrainGeneration = !(def.Environment?.GenerateTerrain ?? true),
                StartAar = true,
                AarSampleIntervalSec = 5.0f,
            });

            Check(runtime != null
                && runtime.TrackedUnits.Count == def.Units.Count
                && (!def.Environment.GenerateTerrain || runtime.Terrain != null)
                && runtime.Objectives != null
                && runtime.Objectives.States.Count == def.Objectives.Count,
                $"{shortName}: spawned {runtime?.TrackedUnits.Count ?? 0}/{def.Units.Count} units, {runtime?.Airbases.Count ?? 0} airbase(s), {runtime?.Minefields.Count ?? 0} minefield(s), {runtime?.Objectives?.States.Count ?? 0} objective(s)");

            if (runtime == null) return;

            Engine.TimeScale = 15.0;
            const double TargetSimSec = 60.0;
            const int MaxFrames = 1200;
            int frames = 0;
            while (runtime.Objectives.ElapsedSec < TargetSimSec && frames < MaxFrames)
            {
                await tree.ToSignal(tree, SceneTree.SignalName.PhysicsFrame);
                frames++;
            }
            Engine.TimeScale = 1.0;

            Check(runtime.Objectives.ElapsedSec >= TargetSimSec,
                $"{shortName}: stepped {runtime.Objectives.ElapsedSec:0.0} s simulated time in {frames} frames (x15) with zero exceptions");

            // 4. Zero NaN/Infinity positions across all active entities
            int nanCount = 0;
            foreach (var u in runtime.TrackedUnits)
            {
                if (u.Node == null || !GodotObject.IsInstanceValid(u.Node)) continue;
                if (!IsFiniteVec3(u.CurrentPosition)) nanCount++;
            }
            foreach (var sh in Ship.All)
                if (GodotObject.IsInstanceValid(sh) && !IsFiniteVec3(sh.GlobalPosition)) nanCount++;
            foreach (var ac in NavalWargame.Aircraft.Aircraft.All)
                if (GodotObject.IsInstanceValid(ac) && !IsFiniteVec3(ac.GlobalPosition)) nanCount++;
            foreach (var h in Helicopter.All)
                if (GodotObject.IsInstanceValid(h) && !IsFiniteVec3(h.GlobalPosition)) nanCount++;
            foreach (var gv in GroundVehicleBase.All)
                if (GodotObject.IsInstanceValid(gv) && !IsFiniteVec3(gv.GlobalPosition)) nanCount++;

            Check(nanCount == 0, $"{shortName}: zero NaN/Inf entity positions across all units");

            // 5. ObjectiveEvaluator & DoctrineGrader state sanity
            bool validObjectives = runtime.Objectives.States.Count == def.Objectives.Count
                && runtime.Objectives.States.All(s =>
                    !float.IsNaN(s.Progress01)
                    && s.Progress01 >= 0f && s.Progress01 <= 1f
                    && !string.IsNullOrWhiteSpace(s.StatusDetail));
            var grade = runtime.Grader?.EvaluateLive();
            bool validGrade = grade != null
                && !float.IsNaN(grade.TotalScore)
                && grade.TotalScore >= 0f && grade.TotalScore <= 100f
                && !string.IsNullOrWhiteSpace(grade.Grade);

            Check(validObjectives && validGrade,
                $"{shortName}: ObjectiveEvaluator ({runtime.Objectives.Result}) & DoctrineGrader ({grade?.Grade} {grade?.TotalScore:0.0}/100) valid");
        }
        catch (Exception ex)
        {
            _failures++;
            GD.Print($"  FAIL {shortName}: runtime exception during load/step: {ex}");
        }
        finally
        {
            Engine.TimeScale = 1.0;
            if (runtime != null && GodotObject.IsInstanceValid(runtime))
            {
                runtime.GetParent()?.RemoveChild(runtime);
                runtime.Free();
            }
            if (GodotObject.IsInstanceValid(host))
            {
                host.GetParent()?.RemoveChild(host);
                host.Free();
            }
            ScenarioLoader.RestoreDefaultRulesAndState();
        }
    }

    private static bool IsFiniteVec3(Vector3 v) =>
        float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);

    private static void Check(bool condition, string label)
    {
        if (condition)
        {
            GD.Print($"  ok   {label}");
        }
        else
        {
            _failures++;
            GD.Print($"  FAIL {label}");
        }
    }
}
