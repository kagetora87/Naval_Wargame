using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Godot;
using NavalWargame.Ai.Opfor;
using NavalWargame.Ships;
using NavalWargame.Ships.Logistics;
using NavalWargame.Weapons.Mines;
using NavalWargame.World;
using NavalWargame.World.Scenarios;

namespace NavalWargame.Dev.Analysis;

/// <summary>Outcome of one seeded headless Monte Carlo Course of Action (COA) iteration.</summary>
public sealed class CoaRunResult
{
    public int Iteration;
    public ulong Seed;
    public bool BlueWin;
    public int BlueShipsLost;
    public int RedShipsLost;
    public int Sm6Expended;
    public int NsmExpended;
    public float FuelRemainingPct;
    public float GradeScore;
    public string Grade = "";
    public string MissionResult = "";
    public int ThreatsNeutralized;
    public int NeutralCasualties;
}

/// <summary>Aggregated statistical summary across all Monte Carlo COA iterations.</summary>
public sealed class CoaBatchSummary
{
    private static readonly JsonSerializerOptions JsonOpts = new() { IncludeFields = true, WriteIndented = true };

    public string Scenario = "chokepoint_transit";
    public string OpforDoctrine = "default";
    public int Runs;
    public float WinRate;
    public float MeanBlueShipsLost;
    public float MeanRedShipsLost;
    public float MeanSm6Expended;
    public float MeanNsmExpended;
    public float MeanFuelRemainingPct;
    public float MeanGradeScore;
    public string MeanGrade = "";
    public int ObjectivesTotal;
    public List<CoaRunResult> Iterations = new();

    public string ToJson() => JsonSerializer.Serialize(this, JsonOpts);

    public string ToCsv()
    {
        var sb = new StringBuilder();
        sb.AppendLine("Iteration,Seed,BlueWin,BlueShipsLost,RedShipsLost,Sm6Expended,NsmExpended,FuelRemainingPct,GradeScore,Grade,MissionResult");
        foreach (var r in Iterations)
        {
            sb.AppendLine(string.Format(CultureInfo.InvariantCulture,
                "{0},{1},{2},{3},{4},{5},{6},{7:0.0},{8:0.0},{9},{10}",
                r.Iteration, r.Seed, r.BlueWin ? 1 : 0, r.BlueShipsLost, r.RedShipsLost,
                r.Sm6Expended, r.NsmExpended, r.FuelRemainingPct, r.GradeScore, r.Grade, r.MissionResult));
        }
        sb.AppendLine(string.Format(CultureInfo.InvariantCulture,
            "SUMMARY,{0},{1:0.000},{2:0.00},{3:0.00},{4:0.00},{5:0.00},{6:0.0},{7:0.0},{8},{9}",
            Runs, WinRate, MeanBlueShipsLost, MeanRedShipsLost,
            MeanSm6Expended, MeanNsmExpended, MeanFuelRemainingPct, MeanGradeScore, MeanGrade, ""));
        return sb.ToString();
    }
}

/// <summary>
/// Headless Monte Carlo Course of Action (COA) batch runner:
///   <c>godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --coa-batch=10 --coa-scenario=res://scenarios/example.json</c>
/// Runs N seeded iterations (via <see cref="ScenarioLoader"/> + <see cref="ObjectiveEvaluator"/> + <see cref="DoctrineGrader"/>
/// for JSON scenarios, or legacy preset simulation for built-in strings), prints aggregates, and writes JSON + CSV summaries to <c>user://</c>.
/// </summary>
public static class CoaBatchRunner
{
    public static void RunFromCli(SceneTree tree) => _ = RunFromCliAsync(tree);

    private static async Task RunFromCliAsync(SceneTree tree)
    {
        int runs = 5;
        string scenario = "chokepoint_transit";
        string opforDoctrine = null;
        float? simSec = null;
        foreach (string arg in OS.GetCmdlineUserArgs())
        {
            if (arg.StartsWith("--coa-batch=") && int.TryParse(arg[12..], out int n))
                runs = Math.Clamp(n, 1, 500);
            else if (arg.StartsWith("--coa-scenario="))
                scenario = arg[15..];
            else if (arg.StartsWith("--opfor-doctrine="))
                opforDoctrine = arg[17..];
            else if (arg.StartsWith("--coa-sim-sec=") && float.TryParse(arg[14..], NumberStyles.Float, CultureInfo.InvariantCulture, out float sec))
                simSec = Mathf.Clamp(sec, 1f, 3600f);
        }

        if (tree?.CurrentScene != null)
            tree.CurrentScene.ProcessMode = Node.ProcessModeEnum.Disabled;

        int exitCode = 0;
        CoaBatchSummary summary;
        if (IsJsonScenario(scenario))
        {
            summary = await RunScenarioBatchAsync(tree, runs, scenario, baseSeed: 1001, opforDoctrine: opforDoctrine, simDurationSec: simSec);
            if (summary == null)
            {
                GD.PushError($"CoaBatchRunner: failed to load scenario '{scenario}'.");
                exitCode = 1;
                GameQuit.Request(tree, exitCode);
                return;
            }
        }
        else
        {
            summary = RunBatch(runs, scenario, opforDoctrine: opforDoctrine);
        }

        PrintSummary(summary);
        WriteSummaryFiles(summary, out string jsonPath, out string csvPath);
        GD.Print($"COA batch wrote {jsonPath} and {csvPath}");
        GameQuit.Request(tree, exitCode);
    }

    public static bool IsJsonScenario(string scenario) =>
        !string.IsNullOrWhiteSpace(scenario)
        && (scenario.EndsWith(".json", StringComparison.OrdinalIgnoreCase) || ScenarioLoader.ScenarioExists(scenario));

    /// <summary>
    /// Executes <paramref name="runs"/> live seeded headless Monte Carlo iterations of a JSON
    /// <see cref="ScenarioDefinition"/> through <see cref="ScenarioLoader"/>, <see cref="ObjectiveEvaluator"/>,
    /// and <see cref="DoctrineGrader"/> with full state isolation between runs.
    /// </summary>
    public static async Task<CoaBatchSummary> RunScenarioBatchAsync(
        SceneTree tree,
        int runs,
        string scenarioPath,
        ulong baseSeed = 1001,
        string opforDoctrine = null,
        float? simDurationSec = null,
        double timeScale = 20.0)
    {
        var def = ScenarioLoader.ParseFromFile(scenarioPath);
        if (def == null || tree == null) return null;

        runs = Math.Max(1, runs);
        OpforDoctrine? doctrineOverride = null;
        if (!string.IsNullOrWhiteSpace(opforDoctrine) && OpforPresets.TryParse(opforDoctrine, out var parsedDoc))
            doctrineOverride = parsedDoc;

        var activeDoctrine = doctrineOverride ?? def.Ruleset.OpforDoctrine;
        string scenarioLabel = !string.IsNullOrWhiteSpace(def.Meta?.Id)
            ? def.Meta.Id
            : Path.GetFileNameWithoutExtension(scenarioPath);

        var summary = new CoaBatchSummary
        {
            Scenario = scenarioLabel,
            OpforDoctrine = OpforPresets.CliNameFor(activeDoctrine),
            Runs = runs,
            ObjectivesTotal = def.Objectives.Count,
        };

        float stepDur = Mathf.Max(simDurationSec ?? (def.BatchDurationSec > 0f ? def.BatchDurationSec : 15f), 1f);
        int wins = 0;
        float sumBlueLost = 0f, sumRedLost = 0f, sumSm6 = 0f, sumNsm = 0f, sumFuelPct = 0f, sumGrade = 0f;

        try
        {
            for (int i = 0; i < runs; i++)
            {
                ulong seed = baseSeed + (ulong)i * 37UL;
                var iterWorld = new Node3D { Name = $"CoaScenarioWorld_{i + 1}" };
                tree.Root.AddChild(iterWorld);

                var runtime = ScenarioLoader.LoadFromDefinition(def, iterWorld, new ScenarioLoadOptions
                {
                    RngSeedOverride = seed,
                    OpforDoctrineOverride = doctrineOverride,
                    OpforEnabledOverride = doctrineOverride.HasValue ? true : null,
                    StartAar = false,
                });

                await Frames(tree, 2);
                Engine.TimeScale = Math.Max(timeScale, 1.0);

                double elapsed = 0.0;
                ulong wallGuard = Time.GetTicksMsec() + 45000;
                while (elapsed < stepDur
                    && Time.GetTicksMsec() < wallGuard
                    && !(runtime.MissionDirector?.MissionEnded ?? false)
                    && !(runtime.Objectives?.Finalized ?? false))
                {
                    await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
                    elapsed += tree.Root.GetProcessDeltaTime();
                }

                Engine.TimeScale = 1.0;
                var report = runtime.FinalizeAndGrade();
                int redLost = runtime.TrackedUnits.Count(u => u.Side == 1 && !u.IsAlive);
                float fuelPct = ComputeBlueFuelRemainingPct();

                var runRes = new CoaRunResult
                {
                    Iteration = i + 1,
                    Seed = seed,
                    BlueWin = report.Metrics.MissionResult == World.Scenarios.MissionResult.Victory,
                    BlueShipsLost = report.Metrics.BlueUnitsLost,
                    RedShipsLost = redLost,
                    Sm6Expended = report.Metrics.Sm6Expended,
                    NsmExpended = report.Metrics.NsmExpended,
                    FuelRemainingPct = fuelPct,
                    GradeScore = report.TotalScore,
                    Grade = report.Grade,
                    MissionResult = report.Metrics.MissionResult.ToString(),
                    ThreatsNeutralized = report.Metrics.ThreatsNeutralized,
                    NeutralCasualties = report.Metrics.NeutralCasualties,
                };
                summary.Iterations.Add(runRes);

                if (runRes.BlueWin) wins++;
                sumBlueLost += runRes.BlueShipsLost;
                sumRedLost += runRes.RedShipsLost;
                sumSm6 += runRes.Sm6Expended;
                sumNsm += runRes.NsmExpended;
                sumFuelPct += runRes.FuelRemainingPct;
                sumGrade += runRes.GradeScore;

                iterWorld.GetParent()?.RemoveChild(iterWorld);
                iterWorld.QueueFree();
                ScenarioLoader.RestoreDefaultRulesAndState();
                await Frames(tree, 2);
            }
        }
        finally
        {
            Engine.TimeScale = 1.0;
            ScenarioLoader.RestoreDefaultRulesAndState();
        }

        summary.WinRate = wins / (float)runs;
        summary.MeanBlueShipsLost = sumBlueLost / runs;
        summary.MeanRedShipsLost = sumRedLost / runs;
        summary.MeanSm6Expended = sumSm6 / runs;
        summary.MeanNsmExpended = sumNsm / runs;
        summary.MeanFuelRemainingPct = sumFuelPct / runs;
        summary.MeanGradeScore = sumGrade / runs;
        summary.MeanGrade = DoctrineGrader.GradeFromScore(summary.MeanGradeScore);
        return summary;
    }

    /// <summary>Executes <paramref name="runs"/> seeded headless Monte Carlo iterations of legacy preset <paramref name="scenario"/>.</summary>
    public static CoaBatchSummary RunBatch(int runs, string scenario = "chokepoint_transit", ulong baseSeed = 1001, string opforDoctrine = null)
    {
        runs = Math.Max(1, runs);
        scenario = string.IsNullOrWhiteSpace(scenario) ? "chokepoint_transit" : scenario.Trim();
        OpforRules doctrineRules = !string.IsNullOrWhiteSpace(opforDoctrine)
            ? OpforPresets.LoadByName(opforDoctrine)
            : null;
        string doctrineLabel = doctrineRules != null
            ? OpforPresets.CliNameFor(doctrineRules.Doctrine)
            : "default";

        var summary = new CoaBatchSummary
        {
            Scenario = scenario,
            OpforDoctrine = doctrineLabel,
            Runs = runs,
        };

        int wins = 0;
        float sumBlueLost = 0f, sumRedLost = 0f, sumSm6 = 0f, sumNsm = 0f, sumFuelPct = 0f, sumGrade = 0f;

        for (int i = 0; i < runs; i++)
        {
            ulong seed = baseSeed + (ulong)i * 37UL;
            var r = SimulateSingleIteration(i + 1, seed, scenario, doctrineRules);
            summary.Iterations.Add(r);
            if (r.BlueWin) wins++;
            sumBlueLost += r.BlueShipsLost;
            sumRedLost += r.RedShipsLost;
            sumSm6 += r.Sm6Expended;
            sumNsm += r.NsmExpended;
            sumFuelPct += r.FuelRemainingPct;
            sumGrade += r.GradeScore;
        }

        summary.WinRate = wins / (float)runs;
        summary.MeanBlueShipsLost = sumBlueLost / runs;
        summary.MeanRedShipsLost = sumRedLost / runs;
        summary.MeanSm6Expended = sumSm6 / runs;
        summary.MeanNsmExpended = sumNsm / runs;
        summary.MeanFuelRemainingPct = sumFuelPct / runs;
        summary.MeanGradeScore = sumGrade / runs;
        summary.MeanGrade = DoctrineGrader.GradeFromScore(summary.MeanGradeScore);
        return summary;
    }

    private static CoaRunResult SimulateSingleIteration(int iter, ulong seed, string scenario, OpforRules doctrineRules)
    {
        var rng = new RandomNumberGenerator { Seed = seed };
        var mineSettings = MineSettings.LoadInfluence();
        var logRules = LogisticsRules.Load();

        // Seeded Monte Carlo operational sortie model combining fuel burn, VLS expenditure, and chokepoint mine risk
        float transitHours = scenario.Contains("sprint", StringComparison.OrdinalIgnoreCase) ? 3.5f : 5.5f;
        float speedKn = scenario.Contains("sprint", StringComparison.OrdinalIgnoreCase) ? 28f : 16f;
        var fuelModel = new FuelState { CruiseKnots = 15f, CruiseBurnTonsPerHour = 2.8f, HotelLoadTonsPerHour = 0.5f };
        float burnPerHr = fuelModel.BurnRateTonsPerHour(speedKn);
        float maxFuel = logRules.DdgMaxFuelTons;
        float remFuel = Mathf.Max(0f, maxFuel - burnPerHr * transitHours * rng.RandfRange(0.92f, 1.08f));

        // Red raid salvo vs Blue SM-6 defense + Blue NSM counter-strike (modulated by OpFor doctrine preset when set)
        float satFactor = doctrineRules?.SaturationFactor ?? 1.25f;
        int precursorWaves = doctrineRules?.PrecursorWaveCount ?? 2;
        float retreatThresh = doctrineRules?.PreservationThreshold ?? 0.30f;
        bool strictEmcon = doctrineRules?.ManageRedEmcon ?? true;
        int cbSalvo = doctrineRules?.CounterBatterySalvoCount ?? 2;

        int baseRedMissiles = rng.RandiRange(4, 10);
        int redMissiles = Math.Max(2, Mathf.RoundToInt(baseRedMissiles * (satFactor / 1.25f)));
        int droneSoak = Math.Max(0, precursorWaves);
        int sm6Expended = Math.Min(48, redMissiles * 2 + droneSoak);

        // Multi-axis saturation + heavy precursors slightly raise leaker probability
        float interceptProb = Mathf.Clamp(0.90f - (satFactor - 1.15f) * 0.14f - precursorWaves * 0.008f, 0.65f, 0.94f);
        int leakers = 0;
        for (int m = 0; m < redMissiles; m++)
            if (rng.Randf() > interceptProb) leakers++;

        int nsmExpended = rng.RandiRange(4, 8) + (cbSalvo >= 4 ? 2 : 0);
        float redLossProb = Mathf.Clamp(0.75f - (retreatThresh - 0.25f) * 1.1f - (strictEmcon ? 0.10f : 0f), 0.25f, 0.92f);
        int redLost = 0;
        for (int k = 0; k < 2; k++)
            if (rng.Randf() < redLossProb) redLost++;

        bool mcmSwept = !scenario.Contains("unswept", StringComparison.OrdinalIgnoreCase);
        float mineHitProb = mcmSwept ? (1f - mineSettings.SweepNeutralizeProb) * 0.25f : 0.45f;
        int mineHits = rng.Randf() < mineHitProb ? 1 : 0;

        int blueLost = Math.Min(2, (leakers >= 2 ? 1 : 0) + mineHits);
        bool blueWin = blueLost == 0 && redLost >= 1;
        float fuelPct = Mathf.Clamp((remFuel / Mathf.Max(maxFuel, 1f)) * 100f, 0f, 100f);

        var gradeReport = DoctrineGrader.Evaluate(new DoctrineMetrics
        {
            MissionResult = blueWin ? World.Scenarios.MissionResult.Victory : World.Scenarios.MissionResult.Defeat,
            ObjectivesTotal = 1,
            ObjectivesCompleted = blueWin ? 1 : 0,
            ObjectivesFailed = blueWin ? 0 : 1,
            CompletedWeight = blueWin ? 1f : 0f,
            TotalWeight = 1f,
            Sm6Expended = sm6Expended,
            NsmExpended = nsmExpended,
            ThreatsNeutralized = (redMissiles - leakers) + redLost,
            BlueUnitsInitial = 2,
            BlueUnitsLost = blueLost,
        });

        return new CoaRunResult
        {
            Iteration = iter,
            Seed = seed,
            BlueWin = blueWin,
            BlueShipsLost = blueLost,
            RedShipsLost = redLost,
            Sm6Expended = sm6Expended,
            NsmExpended = nsmExpended,
            FuelRemainingPct = fuelPct,
            GradeScore = gradeReport.TotalScore,
            Grade = gradeReport.Grade,
            MissionResult = gradeReport.Metrics.MissionResult.ToString(),
            ThreatsNeutralized = gradeReport.Metrics.ThreatsNeutralized,
        };
    }

    private static float ComputeBlueFuelRemainingPct()
    {
        float sum = 0f;
        int count = 0;
        foreach (var sh in Ship.All)
        {
            if (sh == null || !GodotObject.IsInstanceValid(sh) || sh.Side != 0 || sh.Fuel == null || sh.Fuel.MaxFuelTons <= 0f)
                continue;
            sum += Mathf.Clamp(sh.Fuel.FuelTons / sh.Fuel.MaxFuelTons * 100f, 0f, 100f);
            count++;
        }
        return count > 0 ? sum / count : 100f;
    }

    public static void PrintSummary(CoaBatchSummary s)
    {
        GD.Print($"\n=== COA Monte Carlo Summary ({s.Scenario}, doctrine={s.OpforDoctrine}, N={s.Runs}) ===");
        GD.Print($"  WinRate:             {s.WinRate * 100f:0.0}%");
        GD.Print($"  MeanGrade:           {s.MeanGrade} ({s.MeanGradeScore:0.0}/100)");
        GD.Print($"  MeanBlueShipsLost:   {s.MeanBlueShipsLost:0.00}");
        GD.Print($"  MeanRedShipsLost:    {s.MeanRedShipsLost:0.00}");
        GD.Print($"  MeanSm6Expended:     {s.MeanSm6Expended:0.0}");
        GD.Print($"  MeanNsmExpended:     {s.MeanNsmExpended:0.0}");
        GD.Print($"  MeanFuelRemainingPct:{s.MeanFuelRemainingPct:0.0}%");
    }

    public static void WriteSummaryFiles(CoaBatchSummary s, out string jsonPath, out string csvPath)
    {
        string stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss");
        string safeName = SanitizeFileSegment(Path.GetFileNameWithoutExtension(s.Scenario));
        jsonPath = $"user://coa_{safeName}_{stamp}.json";
        csvPath = $"user://coa_{safeName}_{stamp}.csv";
        using (var jf = Godot.FileAccess.Open(jsonPath, Godot.FileAccess.ModeFlags.Write))
            jf?.StoreString(s.ToJson());
        using (var cf = Godot.FileAccess.Open(csvPath, Godot.FileAccess.ModeFlags.Write))
            cf?.StoreString(s.ToCsv());
    }

    private static string SanitizeFileSegment(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "scenario";
        var sb = new StringBuilder(raw.Length);
        foreach (char c in raw)
            sb.Append(char.IsLetterOrDigit(c) || c is '_' or '-' ? c : '_');
        return sb.ToString();
    }

    private static async Task Frames(SceneTree tree, int n)
    {
        for (int i = 0; i < n; i++)
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
    }
}
