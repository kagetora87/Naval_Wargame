using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Godot;
using NavalWargame.World.Scenarios;

namespace NavalWargame.World.Campaign;

/// <summary>Recorded <see cref="DoctrineGrader"/> score and outcome for one completed campaign sortie.</summary>
public sealed class SortieScoreRecord
{
    public int SortieNumber;
    public string NodeId = "";
    public string ScenarioPath = "";
    public MissionResult Outcome = MissionResult.Pending;
    public string Grade = "C";
    public float TotalScore;
    public float MissionOutcomeScore;
    public float RoeComplianceScore;
    public float MagazineEfficiencyScore;
    public float EmconAndLogisticsScore;
    public double CampaignClockHoursAfter;
    public List<string> SummaryNotes = new();
}

/// <summary>
/// Serializable live player campaign progress saved to <c>user://campaigns/&lt;id&gt;_save.json</c>.
/// </summary>
public sealed class CampaignSaveData
{
    public static readonly JsonSerializerOptions JsonOpts = new()
    {
        IncludeFields = true,
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public int SchemaVersion = 1;
    public string CampaignId = "";
    public string CampaignPath = "";
    public string CampaignTitle = "";
    public CampaignMode Mode = CampaignMode.CompressedOperational;
    public string CurrentNodeId = "";
    public bool IsComplete;
    public MissionResult FinalOutcome = MissionResult.Pending;
    public int SortiesCompleted;
    public CampaignState State = new();
    public List<SortieScoreRecord> SortieHistory = new();

    public string ToJson() => JsonSerializer.Serialize(this, JsonOpts);

    public static CampaignSaveData FromJson(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return new CampaignSaveData();
        var data = JsonSerializer.Deserialize<CampaignSaveData>(json, JsonOpts) ?? new CampaignSaveData();
        data.State ??= new CampaignState();
        data.SortieHistory ??= new List<SortieScoreRecord>();
        return data;
    }
}

/// <summary>Summary returned by <see cref="CampaignChainRunner.CompleteCurrentSortie"/>.</summary>
public sealed class SortieTransitionResult
{
    public string CompletedNodeId = "";
    public MissionResult Outcome = MissionResult.Pending;
    public DoctrineGradeReport GradeReport;
    public string NextNodeId;
    public float InterSortieHoursAdvanced;
    public bool CampaignComplete;
    public CampaignState CarriedState;
}

/// <summary>
/// Orchestrates multi-sortie branching campaigns: persists progress to <c>user://campaigns/&lt;id&gt;_save.json</c>,
/// captures end-of-sortie <see cref="CampaignState"/>, advances inter-sortie shipyard/pier/depot hours,
/// resolves <c>Victory / Partial / Defeat</c> branches, and injects carried-over state into the next
/// mission through <see cref="ScenarioLoader"/>.
/// </summary>
public sealed class CampaignChainRunner
{
    public CampaignChainDefinition Chain { get; private set; }
    public CampaignSaveData Progress { get; private set; }
    public string SavePath { get; private set; } = "";

    public CampaignNode CurrentNode =>
        Progress != null && !Progress.IsComplete ? Chain?.FindNode(Progress.CurrentNodeId) : null;

    public bool IsComplete => Progress?.IsComplete ?? true;

    public float AverageScore =>
        Progress?.SortieHistory is { Count: > 0 } hist
            ? hist.Average(s => s.TotalScore)
            : 0f;

    public string OverallGrade => DoctrineGrader.GradeFromScore(AverageScore);

    private CampaignChainRunner(CampaignChainDefinition chain, CampaignSaveData progress, string savePath)
    {
        Chain = chain;
        Progress = progress;
        SavePath = savePath;
    }

    public static string DefaultSavePathFor(string campaignId) =>
        $"user://campaigns/{SanitizeId(campaignId)}_save.json";

    /// <summary>Starts a fresh campaign run from <see cref="CampaignChainDefinition.GetStartNode"/>.</summary>
    public static CampaignChainRunner StartNew(
        CampaignChainDefinition chain,
        CampaignMode? modeOverride = null,
        string campaignPath = "",
        string savePath = null)
    {
        if (chain == null) return null;
        var mode = modeOverride ?? chain.DefaultMode;
        var startNode = chain.GetStartNode();
        var progress = new CampaignSaveData
        {
            CampaignId = chain.Id,
            CampaignPath = campaignPath ?? "",
            CampaignTitle = chain.Title,
            Mode = mode,
            CurrentNodeId = startNode?.NodeId ?? "",
            IsComplete = startNode == null,
            FinalOutcome = MissionResult.Pending,
            SortiesCompleted = 0,
            State = new CampaignState { Mode = mode },
            SortieHistory = new List<SortieScoreRecord>(),
        };
        string path = string.IsNullOrWhiteSpace(savePath) ? DefaultSavePathFor(chain.Id) : savePath;
        return new CampaignChainRunner(chain, progress, path);
    }

    /// <summary>Loads a <see cref="CampaignChainDefinition"/> from <paramref name="campaignPath"/> and starts a new run.</summary>
    public static CampaignChainRunner StartNewFromFile(
        string campaignPath,
        CampaignMode? modeOverride = null,
        string savePath = null)
    {
        var chain = CampaignChainDefinition.LoadFromFile(campaignPath);
        return chain == null ? null : StartNew(chain, modeOverride, campaignPath, savePath);
    }

    /// <summary>Saves current campaign node, accumulated sortie grades, and <see cref="CampaignState"/> to JSON.</summary>
    public Error SaveProgress(string pathOverride = null)
    {
        string path = string.IsNullOrWhiteSpace(pathOverride) ? SavePath : pathOverride;
        if (string.IsNullOrWhiteSpace(path) || Progress == null)
            return Error.InvalidParameter;

        string json = Progress.ToJson();
        if (path.StartsWith("res://", StringComparison.OrdinalIgnoreCase) || path.StartsWith("user://", StringComparison.OrdinalIgnoreCase))
        {
            string dir = path.GetBaseDir();
            if (!string.IsNullOrEmpty(dir))
                DirAccess.MakeDirRecursiveAbsolute(dir);
            using var f = FileAccess.Open(path, FileAccess.ModeFlags.Write);
            if (f == null) return FileAccess.GetOpenError();
            f.StoreString(json);
            SavePath = path;
            return Error.Ok;
        }

        string sysDir = System.IO.Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(sysDir))
            System.IO.Directory.CreateDirectory(sysDir);
        System.IO.File.WriteAllText(path, json);
        SavePath = path;
        return Error.Ok;
    }

    /// <summary>Reloads a saved campaign run from <paramref name="savePath"/>.</summary>
    public static CampaignChainRunner LoadProgress(string savePath, CampaignChainDefinition chainOverride = null)
    {
        if (string.IsNullOrWhiteSpace(savePath)) return null;
        string json = ReadText(savePath);
        if (json == null) return null;

        var progress = CampaignSaveData.FromJson(json);
        var chain = chainOverride;
        if (chain == null && !string.IsNullOrWhiteSpace(progress.CampaignPath))
            chain = CampaignChainDefinition.LoadFromFile(progress.CampaignPath);
        if (chain == null) return null;

        return new CampaignChainRunner(chain, progress, savePath);
    }

    /// <summary>
    /// Spawns the current campaign node's scenario via <see cref="ScenarioLoader"/> and injects
    /// carried-over <see cref="CampaignState"/> (VLS magazines, fuel, hull damage, site health)
    /// before <see cref="DoctrineGrader"/> captures its sortie baseline.
    /// </summary>
    public ScenarioRuntime LaunchCurrentSortie(Node world, ScenarioLoadOptions options = null)
    {
        var node = CurrentNode;
        if (node == null || world == null || !GodotObject.IsInstanceValid(world))
            return null;

        bool hasCarryover = Progress.SortiesCompleted > 0
            || (Progress.State?.Units.Count > 0)
            || (Progress.State?.Sites.Count > 0);

        var effOpts = new ScenarioLoadOptions
        {
            SkipTerrainGeneration = options?.SkipTerrainGeneration ?? false,
            SpawnProceduralFixedRadars = options?.SpawnProceduralFixedRadars ?? true,
            Ocean = options?.Ocean,
            Camera = options?.Camera,
            Wakes = options?.Wakes,
            StartAar = options?.StartAar ?? true,
            AarSampleIntervalSec = options?.AarSampleIntervalSec ?? 2.0f,
            OpforDoctrineOverride = options?.OpforDoctrineOverride,
            OpforEnabledOverride = options?.OpforEnabledOverride,
            CampaignModeOverride = options?.CampaignModeOverride ?? Progress.Mode,
            RngSeedOverride = options?.RngSeedOverride,
            CarryoverCampaignState = options?.CarryoverCampaignState ?? (hasCarryover ? Progress.State : null),
        };

        return ScenarioLoader.LoadAndSpawn(node.ScenarioPath, world, effOpts);
    }

    /// <summary>
    /// Finalizes the active sortie, records its <see cref="DoctrineGrader"/> report, captures end-of-sortie
    /// <see cref="CampaignState"/>, resolves the next branching node, advances <see cref="CampaignNode.InterSortieHours"/>,
    /// and saves progress to disk.
    /// </summary>
    public SortieTransitionResult CompleteCurrentSortie(
        ScenarioRuntime runtime,
        MissionResult? outcomeOverride = null,
        CampaignRules rulesOverride = null,
        bool autoSave = true)
    {
        var node = CurrentNode;
        if (node == null)
        {
            return new SortieTransitionResult
            {
                CampaignComplete = true,
                Outcome = Progress?.FinalOutcome ?? MissionResult.Pending,
                CarriedState = Progress?.State,
            };
        }

        if (runtime != null && outcomeOverride.HasValue)
            runtime.Objectives?.ForceEnd(outcomeOverride.Value, "Campaign sortie completed");

        var report = runtime?.FinalizeAndGrade() ?? new DoctrineGradeReport();
        var outcome = outcomeOverride ?? report.Metrics.MissionResult;
        if (outcome == MissionResult.Pending)
            outcome = MissionResult.Partial;

        double prevClock = Progress.State?.CampaignClockHours ?? 0.0;
        var captured = CampaignState.Capture(runtime?.GetTree(), prevClock);
        captured.Mode = Progress.Mode;
        Progress.State = captured;

        Progress.SortiesCompleted++;
        var scoreRec = new SortieScoreRecord
        {
            SortieNumber = Progress.SortiesCompleted,
            NodeId = node.NodeId,
            ScenarioPath = node.ScenarioPath,
            Outcome = outcome,
            Grade = report.Grade,
            TotalScore = report.TotalScore,
            MissionOutcomeScore = report.MissionOutcomeScore,
            RoeComplianceScore = report.RoeComplianceScore,
            MagazineEfficiencyScore = report.MagazineEfficiencyScore,
            EmconAndLogisticsScore = report.EmconAndLogisticsScore,
            SummaryNotes = new List<string>(report.SummaryNotes),
        };

        string nextNodeId = Chain.ResolveNextNodeId(node.NodeId, outcome);
        var nextNode = nextNodeId != null ? Chain.FindNode(nextNodeId) : null;
        float advancedHours = 0f;

        if (nextNode == null)
        {
            Progress.CurrentNodeId = "";
            Progress.IsComplete = true;
            Progress.FinalOutcome = outcome;
        }
        else
        {
            Progress.CurrentNodeId = nextNode.NodeId;
            if (nextNode.InterSortieHours > 0f)
            {
                advancedHours = nextNode.InterSortieHours;
                var rules = rulesOverride;
                if (rules == null)
                {
                    rules = (CampaignRules)CampaignRules.Load().Duplicate();
                    rules.Mode = Progress.Mode;
                }
                Progress.State.AdvanceBetweenSorties(advancedHours, rules);
            }
        }

        scoreRec.CampaignClockHoursAfter = Progress.State.CampaignClockHours;
        Progress.SortieHistory.Add(scoreRec);

        if (autoSave && !string.IsNullOrWhiteSpace(SavePath))
            SaveProgress();

        return new SortieTransitionResult
        {
            CompletedNodeId = node.NodeId,
            Outcome = outcome,
            GradeReport = report,
            NextNodeId = nextNode?.NodeId,
            InterSortieHoursAdvanced = advancedHours,
            CampaignComplete = Progress.IsComplete,
            CarriedState = Progress.State,
        };
    }

    private static string SanitizeId(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "campaign";
        var sb = new StringBuilder(raw.Length);
        foreach (char c in raw.Trim())
            sb.Append(char.IsLetterOrDigit(c) || c is '_' or '-' ? c : '_');
        return sb.Length > 0 ? sb.ToString() : "campaign";
    }

    private static string ReadText(string path)
    {
        if (FileAccess.FileExists(path))
        {
            using var f = FileAccess.Open(path, FileAccess.ModeFlags.Read);
            return f?.GetAsText();
        }
        if (System.IO.File.Exists(path))
            return System.IO.File.ReadAllText(path);
        return null;
    }
}
