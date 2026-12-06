using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using Godot;
using NavalWargame.World.Missions;
using NavalWargame.World.Scenarios;

namespace NavalWargame.World.Campaign;

/// <summary>
/// Single sortie node inside a branching <see cref="CampaignChainDefinition"/> graph.
/// <see cref="InterSortieHours"/> represents the off-screen shipyard repair &amp; pier reload
/// interval elapsed before entering this sortie from the previous mission.
/// Null or empty branch targets terminate the campaign cleanly.
/// </summary>
public sealed class CampaignNode
{
    public string NodeId = "";
    public string Title = "";
    public string ScenarioPath = "";
    public float InterSortieHours = 12f;
    public string NextOnVictoryNodeId;
    public string NextOnPartialNodeId;
    public string NextOnDefeatNodeId;

    public CampaignNode Clone() => new()
    {
        NodeId = NodeId,
        Title = Title,
        ScenarioPath = ScenarioPath,
        InterSortieHours = InterSortieHours,
        NextOnVictoryNodeId = NextOnVictoryNodeId,
        NextOnPartialNodeId = NextOnPartialNodeId,
        NextOnDefeatNodeId = NextOnDefeatNodeId,
    };
}

/// <summary>
/// Portable JSON definition for a branching multi-sortie campaign chain (`res://campaigns/*.json`)
/// linking <see cref="ScenarioDefinition"/> sorties with persistent <see cref="CampaignState"/> carryover.
/// </summary>
public sealed class CampaignChainDefinition
{
    public const int CurrentSchemaVersion = 1;

    public static readonly JsonSerializerOptions JsonOpts = new()
    {
        IncludeFields = true,
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public int SchemaVersion = CurrentSchemaVersion;
    public string Id = "unnamed_campaign";
    public string Title = "Untitled Naval Campaign";
    public string Description = "";
    public CampaignMode DefaultMode = CampaignMode.CompressedOperational;
    public string StartNodeId = "";
    public List<CampaignNode> Nodes = new();

    public CampaignNode FindNode(string nodeId)
    {
        if (string.IsNullOrWhiteSpace(nodeId) || Nodes == null) return null;
        for (int i = 0; i < Nodes.Count; i++)
        {
            var n = Nodes[i];
            if (n != null && string.Equals(n.NodeId, nodeId, StringComparison.OrdinalIgnoreCase))
                return n;
        }
        return null;
    }

    public CampaignNode GetStartNode()
    {
        var start = FindNode(StartNodeId);
        if (start != null) return start;
        if (Nodes != null)
        {
            for (int i = 0; i < Nodes.Count; i++)
                if (Nodes[i] != null) return Nodes[i];
        }
        return null;
    }

    /// <summary>
    /// Resolves the next <see cref="CampaignNode.NodeId"/> from <paramref name="currentNodeId"/>
    /// based on <paramref name="outcome"/>. Returns <c>null</c> when the branch terminates the campaign.
    /// </summary>
    public string ResolveNextNodeId(string currentNodeId, MissionResult outcome)
    {
        var cur = FindNode(currentNodeId);
        if (cur == null) return null;

        string raw = outcome switch
        {
            MissionResult.Victory => cur.NextOnVictoryNodeId,
            MissionResult.Partial => cur.NextOnPartialNodeId,
            _ => cur.NextOnDefeatNodeId,
        };
        return string.IsNullOrWhiteSpace(raw) ? null : raw.Trim();
    }

    public string ResolveNextNodeId(string currentNodeId, MissionOutcome outcome) =>
        ResolveNextNodeId(currentNodeId, outcome.ToMissionResult());

    public CampaignNode ResolveNextNode(string currentNodeId, MissionResult outcome)
    {
        string nextId = ResolveNextNodeId(currentNodeId, outcome);
        return nextId == null ? null : FindNode(nextId);
    }

    public string ToJson() => JsonSerializer.Serialize(this, JsonOpts);

    public static CampaignChainDefinition FromJson(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return new CampaignChainDefinition();
        var def = JsonSerializer.Deserialize<CampaignChainDefinition>(json, JsonOpts) ?? new CampaignChainDefinition();
        def.Nodes ??= new List<CampaignNode>();
        return def;
    }

    public static CampaignChainDefinition LoadFromFile(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        string json = ReadText(path);
        return json == null ? null : FromJson(json);
    }

    public Error SaveToFile(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return Error.InvalidParameter;
        string json = ToJson();
        if (path.StartsWith("res://", StringComparison.OrdinalIgnoreCase) || path.StartsWith("user://", StringComparison.OrdinalIgnoreCase))
        {
            string dir = path.GetBaseDir();
            if (!string.IsNullOrEmpty(dir))
                DirAccess.MakeDirRecursiveAbsolute(dir);
            using var f = FileAccess.Open(path, FileAccess.ModeFlags.Write);
            if (f == null) return FileAccess.GetOpenError();
            f.StoreString(json);
            return Error.Ok;
        }
        string sysDir = System.IO.Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(sysDir))
            System.IO.Directory.CreateDirectory(sysDir);
        System.IO.File.WriteAllText(path, json);
        return Error.Ok;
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
