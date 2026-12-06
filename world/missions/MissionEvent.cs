using System.Collections.Generic;
using NavalWargame.Ai.Opfor;
using NavalWargame.Sensors.Emcon;
using NavalWargame.World.Scenarios;

namespace NavalWargame.World.Missions;

/// <summary>Event trigger categories evaluated by <see cref="MissionDirector"/>.</summary>
public enum MissionTriggerKind
{
    TimeElapsed,
    UnitEntersZone,
    UnitLeavesZone,
    UnitDetectedBySide,
    UnitDamagedOrSunk,
    SiteOperationalBelow,
    RoeViolated,
    FlagChanged,
    ManualInstructorInject,
}

/// <summary>Guard conditions checked before a triggered <see cref="MissionEvent"/> executes its actions.</summary>
public enum MissionConditionKind
{
    FlagIs,
    FlagEquals,
    ElapsedGreaterThan,
    UnitAlive,
    SideUnitCountInZone,
}

/// <summary>Actions executed deterministically by <see cref="MissionDirector"/> when an event fires.</summary>
public enum MissionActionKind
{
    SpawnWave,
    SendFlashTraffic,
    SetOpforDoctrine,
    SetUnitEmcon,
    ShiftWeather,
    SetFlag,
    SetIntFlag,
    AddOrUpdateObjective,
    EndMission,
}

/// <summary>Urgency level of a CIC Flash Traffic message.</summary>
public enum FlashSeverity
{
    Info,
    Warning,
    Flash,
}

/// <summary>Terminal mission outcome forced by an <see cref="MissionActionKind.EndMission"/> action.</summary>
public enum MissionOutcome
{
    Victory,
    Partial,
    Defeat,
}

public static class MissionOutcomeExtensions
{
    public static MissionResult ToMissionResult(this MissionOutcome outcome) => outcome switch
    {
        MissionOutcome.Victory => MissionResult.Victory,
        MissionOutcome.Partial => MissionResult.Partial,
        _ => MissionResult.Defeat,
    };
}

/// <summary>Trigger definition inside a <see cref="MissionEvent"/> (WHEN).</summary>
public sealed class MissionTriggerSpec
{
    public MissionTriggerKind Kind = MissionTriggerKind.TimeElapsed;
    public float ElapsedSec;
    public string ZoneId = "";
    public int? Side;
    public string TargetCallsign = "";
    public string SiteId = "";
    public float Threshold01 = 0.5f;
    public string FlagName = "";

    public static MissionTriggerSpec TimeElapsed(float sec) => new()
    {
        Kind = MissionTriggerKind.TimeElapsed,
        ElapsedSec = sec,
    };

    public static MissionTriggerSpec UnitEntersZone(string zoneId, int? side = null, string callsign = "") => new()
    {
        Kind = MissionTriggerKind.UnitEntersZone,
        ZoneId = zoneId ?? "",
        Side = side,
        TargetCallsign = callsign ?? "",
    };

    public static MissionTriggerSpec UnitLeavesZone(string zoneId, int? side = null, string callsign = "") => new()
    {
        Kind = MissionTriggerKind.UnitLeavesZone,
        ZoneId = zoneId ?? "",
        Side = side,
        TargetCallsign = callsign ?? "",
    };

    public static MissionTriggerSpec UnitDetectedBySide(int side, string targetCallsign = "") => new()
    {
        Kind = MissionTriggerKind.UnitDetectedBySide,
        Side = side,
        TargetCallsign = targetCallsign ?? "",
    };

    public static MissionTriggerSpec UnitDamagedOrSunk(string callsign, float hpShare = 0.5f) => new()
    {
        Kind = MissionTriggerKind.UnitDamagedOrSunk,
        TargetCallsign = callsign ?? "",
        Threshold01 = hpShare,
    };

    public static MissionTriggerSpec SiteOperationalBelow(string siteId, float threshold = 0.5f) => new()
    {
        Kind = MissionTriggerKind.SiteOperationalBelow,
        SiteId = siteId ?? "",
        Threshold01 = threshold,
    };

    public static MissionTriggerSpec RoeViolated(int? side = null) => new()
    {
        Kind = MissionTriggerKind.RoeViolated,
        Side = side,
    };

    public static MissionTriggerSpec FlagChanged(string flagName) => new()
    {
        Kind = MissionTriggerKind.FlagChanged,
        FlagName = flagName ?? "",
    };

    public static MissionTriggerSpec ManualInstructorInject() => new()
    {
        Kind = MissionTriggerKind.ManualInstructorInject,
    };

    public MissionTriggerSpec Clone() => new()
    {
        Kind = Kind,
        ElapsedSec = ElapsedSec,
        ZoneId = ZoneId,
        Side = Side,
        TargetCallsign = TargetCallsign,
        SiteId = SiteId,
        Threshold01 = Threshold01,
        FlagName = FlagName,
    };
}

/// <summary>Boolean guard condition inside a <see cref="MissionEvent"/> (IF).</summary>
public sealed class MissionConditionSpec
{
    public MissionConditionKind Kind = MissionConditionKind.FlagIs;
    public bool Negate;
    public string FlagName = "";
    public bool ExpectedBool = true;
    public int ExpectedInt;
    public float ElapsedSec;
    public string TargetCallsign = "";
    public int Side;
    public string ZoneId = "";
    public int MinCount = 1;

    public static MissionConditionSpec FlagIs(string name, bool expected = true, bool negate = false) => new()
    {
        Kind = MissionConditionKind.FlagIs,
        FlagName = name ?? "",
        ExpectedBool = expected,
        Negate = negate,
    };

    public static MissionConditionSpec FlagEquals(string name, int expected, bool negate = false) => new()
    {
        Kind = MissionConditionKind.FlagEquals,
        FlagName = name ?? "",
        ExpectedInt = expected,
        Negate = negate,
    };

    public static MissionConditionSpec ElapsedGreaterThan(float sec, bool negate = false) => new()
    {
        Kind = MissionConditionKind.ElapsedGreaterThan,
        ElapsedSec = sec,
        Negate = negate,
    };

    public static MissionConditionSpec UnitAlive(string callsign, bool negate = false) => new()
    {
        Kind = MissionConditionKind.UnitAlive,
        TargetCallsign = callsign ?? "",
        Negate = negate,
    };

    public static MissionConditionSpec SideUnitCountInZone(int side, string zoneId, int minCount = 1, bool negate = false) => new()
    {
        Kind = MissionConditionKind.SideUnitCountInZone,
        Side = side,
        ZoneId = zoneId ?? "",
        MinCount = minCount,
        Negate = negate,
    };

    public MissionConditionSpec Clone() => new()
    {
        Kind = Kind,
        Negate = Negate,
        FlagName = FlagName,
        ExpectedBool = ExpectedBool,
        ExpectedInt = ExpectedInt,
        ElapsedSec = ElapsedSec,
        TargetCallsign = TargetCallsign,
        Side = Side,
        ZoneId = ZoneId,
        MinCount = MinCount,
    };
}

/// <summary>Action payload executed by a <see cref="MissionEvent"/> (DO).</summary>
public sealed class MissionActionSpec
{
    public MissionActionKind Kind = MissionActionKind.SendFlashTraffic;

    // SpawnWave
    public List<UnitSpawnSpec> SpawnUnits = new();
    public string AssignPatrolRouteId = "";

    // SendFlashTraffic
    public string Headline = "";
    public string Body = "";
    public FlashSeverity Severity = FlashSeverity.Info;

    // SetOpforDoctrine
    public OpforDoctrine OpforDoctrine = OpforDoctrine.CautiousBastion;
    public bool? EnableOpfor;

    // SetUnitEmcon
    public string TargetCallsign = "";
    public EmconState EmconState = EmconState.Bravo;

    // ShiftWeather
    public string WeatherFile = "res://world/conditions/weather/storm.tres";
    public float? WindSpeedMs;
    public int? SeaStateOverride;

    // SetFlag / SetIntFlag
    public string FlagName = "";
    public bool FlagBoolValue = true;
    public int FlagIntValue;

    // AddOrUpdateObjective
    public ObjectiveSpec Objective;

    // EndMission
    public MissionOutcome Outcome = MissionOutcome.Victory;
    public string EndReason = "";

    public static MissionActionSpec SpawnWave(IEnumerable<UnitSpawnSpec> units, string assignRouteId = "")
    {
        var act = new MissionActionSpec
        {
            Kind = MissionActionKind.SpawnWave,
            AssignPatrolRouteId = assignRouteId ?? "",
        };
        if (units != null)
            act.SpawnUnits.AddRange(units);
        return act;
    }

    public static MissionActionSpec SpawnWave(params UnitSpawnSpec[] units) =>
        SpawnWave((IEnumerable<UnitSpawnSpec>)units);

    public static MissionActionSpec SendFlashTraffic(string headline, string body, FlashSeverity severity = FlashSeverity.Info) => new()
    {
        Kind = MissionActionKind.SendFlashTraffic,
        Headline = headline ?? "",
        Body = body ?? "",
        Severity = severity,
    };

    public static MissionActionSpec SetOpforDoctrine(OpforDoctrine doctrine, bool? enableOpfor = null) => new()
    {
        Kind = MissionActionKind.SetOpforDoctrine,
        OpforDoctrine = doctrine,
        EnableOpfor = enableOpfor,
    };

    public static MissionActionSpec SetUnitEmcon(string callsign, EmconState state) => new()
    {
        Kind = MissionActionKind.SetUnitEmcon,
        TargetCallsign = callsign ?? "",
        EmconState = state,
    };

    public static MissionActionSpec ShiftWeather(string weatherFile, float? windSpeedMs = null, int? seaStateOverride = null) => new()
    {
        Kind = MissionActionKind.ShiftWeather,
        WeatherFile = weatherFile ?? "",
        WindSpeedMs = windSpeedMs,
        SeaStateOverride = seaStateOverride,
    };

    public static MissionActionSpec SetFlag(string name, bool value = true) => new()
    {
        Kind = MissionActionKind.SetFlag,
        FlagName = name ?? "",
        FlagBoolValue = value,
    };

    public static MissionActionSpec SetIntFlag(string name, int value) => new()
    {
        Kind = MissionActionKind.SetIntFlag,
        FlagName = name ?? "",
        FlagIntValue = value,
    };

    public static MissionActionSpec AddOrUpdateObjective(ObjectiveSpec objective) => new()
    {
        Kind = MissionActionKind.AddOrUpdateObjective,
        Objective = objective,
    };

    public static MissionActionSpec EndMission(MissionOutcome outcome, string reason = "") => new()
    {
        Kind = MissionActionKind.EndMission,
        Outcome = outcome,
        EndReason = reason ?? "",
    };

    public MissionActionSpec Clone()
    {
        var copy = new MissionActionSpec
        {
            Kind = Kind,
            AssignPatrolRouteId = AssignPatrolRouteId,
            Headline = Headline,
            Body = Body,
            Severity = Severity,
            OpforDoctrine = OpforDoctrine,
            EnableOpfor = EnableOpfor,
            TargetCallsign = TargetCallsign,
            EmconState = EmconState,
            WeatherFile = WeatherFile,
            WindSpeedMs = WindSpeedMs,
            SeaStateOverride = SeaStateOverride,
            FlagName = FlagName,
            FlagBoolValue = FlagBoolValue,
            FlagIntValue = FlagIntValue,
            Objective = Objective,
            Outcome = Outcome,
            EndReason = EndReason,
            SpawnUnits = new List<UnitSpawnSpec>(SpawnUnits?.Count ?? 0),
        };
        if (SpawnUnits != null)
            copy.SpawnUnits.AddRange(SpawnUnits);
        return copy;
    }
}

/// <summary>
/// No-code Event-Condition-Action (ECA) mission event rule (<c>WHEN Trigger → IF Conditions → DO Actions</c>)
/// evaluated deterministically by <see cref="MissionDirector"/>.
/// </summary>
public sealed class MissionEvent
{
    public string Id = "";
    public string Name = "";
    public bool Enabled = true;
    public bool FireOnce = true;
    public float CooldownSec;
    public MissionTriggerSpec Trigger = new();
    public List<MissionConditionSpec> Conditions = new();
    public List<MissionActionSpec> Actions = new();

    public MissionEvent Clone()
    {
        var copy = new MissionEvent
        {
            Id = Id,
            Name = Name,
            Enabled = Enabled,
            FireOnce = FireOnce,
            CooldownSec = CooldownSec,
            Trigger = Trigger?.Clone() ?? new MissionTriggerSpec(),
            Conditions = new List<MissionConditionSpec>(Conditions?.Count ?? 0),
            Actions = new List<MissionActionSpec>(Actions?.Count ?? 0),
        };
        if (Conditions != null)
            for (int i = 0; i < Conditions.Count; i++)
                if (Conditions[i] != null) copy.Conditions.Add(Conditions[i].Clone());
        if (Actions != null)
            for (int i = 0; i < Actions.Count; i++)
                if (Actions[i] != null) copy.Actions.Add(Actions[i].Clone());
        return copy;
    }
}
