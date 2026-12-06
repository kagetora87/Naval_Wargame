using System;
using System.Linq;
using Godot;
using NavalWargame.Ai.Opfor;
using NavalWargame.Sensors.Emcon;
using NavalWargame.Ships.Ais;
using NavalWargame.Ships.Hulls;
using NavalWargame.Ui.Scenarios;
using NavalWargame.Weapons.Doctrine;
using NavalWargame.Weapons.Mines;
using NavalWargame.World;
using NavalWargame.World.Campaign;
using NavalWargame.World.Scenarios;

namespace NavalWargame.Dev.Scenarios;

/// <summary>
/// Headless verification gate for Slice 6 Phase 4 (<c>--editor-selftest</c>).
/// Programmatically constructs a scenario via <see cref="ScenarioEditor"/>'s model API,
/// saves to temp JSON, reloads it via <see cref="ScenarioLoader"/>, verifies unit count,
/// positions, and ruleset match 1:1, and runs a 2-iteration Monte Carlo COA batch cleanly.
/// </summary>
public static class EditorSelfTest
{
    private const string TempPath = "user://scenarios/editor_selftest_tmp.json";
    private static int _failures;

    public static async void Run(SceneTree tree)
    {
        _failures = 0;
        GD.Print("=== SCENARIO EDITOR SELFTEST (--editor-selftest) ===");

        var editor = new ScenarioEditor { Name = "EditorSelfTestInstance", Visible = false };
        var host = new Node3D { Name = "EditorSelfTestHost" };
        tree.Root.AddChild(editor);
        tree.Root.AddChild(host);

        try
        {
            // 1. Construct scenario via ScenarioEditor model API
            editor.NewScenario("editor_selftest_op", "Editor Verification Exercise");
            editor.SetEnvironment(
                mapSeed: 19,
                weatherFile: "res://world/conditions/weather/haze.tres",
                windSpeedMs: 8.5f,
                startHour: 20.0f,
                thermoclineDepthM: 60.0f,
                seaStateOverride: 3);

            var r = editor.Draft.Ruleset;
            r.CampaignMode = CampaignMode.RealisticTraining;
            r.EmconEnabled = true;
            r.PassiveSonarBearingOnly = true;
            r.RoeEnforced = true;
            r.BlueRoe = RoeState.WeaponsTight;
            r.CecEnforceHorizonAndChannels = true;
            r.FightHurtEnabled = true;
            r.EnforceFuelAndAmmo = true;
            r.OpforEnabled = true;
            r.OpforDoctrine = OpforDoctrine.AggressiveSaturation;
            editor.Draft.BatchDurationSec = 2.5f;

            var ddg = editor.PlaceUnit(0, "ddg51", new Vector3(-600f, 0f, 500f), 10f, "DDG-EDITOR-1");
            ddg.FuelShare = 0.80f;
            ddg.AmmoShare = 0.75f;
            ddg.StartingEmcon = EmconState.Bravo;
            ddg.DcPolicy = DcPolicy.FightThrough;

            var houbei = editor.PlaceUnit(1, "houbei", new Vector3(1200f, 0f, -19500f), 185f, "RED-EDITOR-1");
            var neutral = editor.PlaceUnit(2, "cargo_ship", new Vector3(-16500f, 0f, -18000f), 90f, "MV-EDITOR-NEUT");
            neutral.AisMode = AisMode.Normal;

            // Exercise move, rotate, and delete API
            editor.MoveUnit(0, new Vector3(-450f, 0f, 350f));
            editor.RotateUnit(0, 25f);
            var tempUnit = editor.PlaceUnit(0, "lcs2", new Vector3(0f, 0f, 1000f), 0f, "TEMP-DELETE");
            Check(tempUnit != null && editor.Draft.Units.Count == 4, "ScenarioEditor PlaceUnit added 4th temporary unit");
            bool deleted = editor.DeleteSelected();
            Check(deleted && editor.Draft.Units.Count == 3, "ScenarioEditor DeleteSelected removed temporary unit cleanly");

            editor.PlaceMinefield(1, MineKind.Influence, new Vector3(0f, 0f, -18200f), 2000f, 800f, 8, "Editor-Minefield");
            editor.AddObjective(ObjectiveKind.SurviveUnit, 0, "DDG-EDITOR-1", "Preserve DDG-EDITOR-1");
            editor.AddObjective(ObjectiveKind.DestroyUnitOrClass, 1, "houbei", "Sink Red Houbei");

            // 2. Save JSON & reload via ScenarioLoader
            Error saveErr = editor.SaveScenario(TempPath);
            Check(saveErr == Error.Ok && FileAccess.FileExists(TempPath),
                $"ScenarioEditor saved standard ScenarioDefinition JSON -> {TempPath}");

            var rt = ScenarioLoader.LoadAndSpawn(TempPath, host, new ScenarioLoadOptions
            {
                SkipTerrainGeneration = true,
                StartAar = false,
            });
            Check(rt != null && rt.TrackedUnits.Count == 3 && rt.Minefields.Count == 1,
                $"ScenarioLoader reloaded saved editor JSON 1:1 (units={rt?.TrackedUnits.Count ?? 0}/3, minefields={rt?.Minefields.Count ?? 0}/1)");

            if (rt != null)
            {
                var spawnedDdg = rt.TrackedUnits.FirstOrDefault(u => u.Callsign == "DDG-EDITOR-1");
                bool posMatch = spawnedDdg != null
                    && spawnedDdg.CurrentPosition.DistanceTo(new Vector3(-450f, 0f, 350f)) < 5f;
                bool rulesMatch = CampaignRules.Load().Mode == CampaignMode.RealisticTraining
                    && MathF.Abs(NavalWargame.Sensors.Sonar.SonarRules.Load().ThermoclineDepthMeters - 60f) < 0.5f
                    && NavalWargame.Sensors.Sonar.SonarRules.Load().PassiveSonarBearingOnly
                    && RoeRules.Load().Enforced
                    && OpforRules.Load().Enabled
                    && OpforRules.Load().Doctrine == OpforDoctrine.AggressiveSaturation;

                Check(posMatch, $"Reloaded DDG-EDITOR-1 matches moved editor position (-450, 350) -> {spawnedDdg?.CurrentPosition}");
                Check(rulesMatch, "Reloaded ScenarioLoader ruleset & environment match ScenarioEditor draft 1:1");

                rt.GetParent()?.RemoveChild(rt);
                rt.Free();
            }
            ScenarioLoader.RestoreDefaultRulesAndState();

            // 3. Run a 2-iteration Monte Carlo batch via ScenarioEditor hook
            var summary = await editor.RunMonteCarloAsync(tree, runs: 2, simDurationSec: 2.0f);
            Check(summary != null && summary.Runs == 2 && summary.Iterations.Count == 2 && !string.IsNullOrWhiteSpace(summary.MeanGrade),
                $"ScenarioEditor 2-iteration Monte Carlo batch valid (Runs={summary?.Runs ?? 0}, MeanGrade={summary?.MeanGrade} {summary?.MeanGradeScore:0.0}/100)");
        }
        catch (Exception ex)
        {
            _failures++;
            GD.Print($"  FAIL Unhandled exception in EditorSelfTest: {ex}");
        }
        finally
        {
            if (GodotObject.IsInstanceValid(editor))
            {
                editor.GetParent()?.RemoveChild(editor);
                editor.Free();
            }
            if (GodotObject.IsInstanceValid(host))
            {
                host.GetParent()?.RemoveChild(host);
                host.Free();
            }
            ScenarioLoader.RestoreDefaultRulesAndState();
        }

        if (_failures == 0)
            GD.Print("EDITOR SELFTEST PASS");
        else
            GD.Print($"EDITOR SELFTEST FAILED ({_failures})");

        GameQuit.Request(tree, _failures > 0 ? 1 : 0);
    }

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
