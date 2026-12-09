using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using Godot;
using NavalWargame.Ai.Opfor;
using NavalWargame.Aircraft.Airbase;
using NavalWargame.Aircraft.Ato;
using NavalWargame.Aircraft.Loadouts;
using NavalWargame.Sensors.Emcon;
using NavalWargame.Ships.Ais;
using NavalWargame.Ships.Hulls;
using NavalWargame.Ships.Logistics;
using NavalWargame.Ships.Orders;
using NavalWargame.Ships.Wsm;
using NavalWargame.Weapons.Doctrine;
using NavalWargame.Weapons.Mines;
using NavalWargame.World.Campaign;
using NavalWargame.World.Missions;

namespace NavalWargame.World.Scenarios;

/// <summary>JSON-friendly 3D coordinate DTO with implicit conversion to/from <see cref="Vector3"/>.</summary>
public struct Vec3Spec
{
    public float X;
    public float Y;
    public float Z;

    public Vec3Spec(float x, float y, float z)
    {
        X = x;
        Y = y;
        Z = z;
    }

    public Vector3 ToVector3() => new(X, Y, Z);
    public static Vec3Spec FromVector3(Vector3 v) => new(v.X, v.Y, v.Z);
    public static implicit operator Vector3(Vec3Spec v) => v.ToVector3();
    public static implicit operator Vec3Spec(Vector3 v) => FromVector3(v);
}

/// <summary>JSON-friendly XZ rectangle DTO with conversion to/from <see cref="Rect2"/>.</summary>
public struct Rect2Spec
{
    public float X;
    public float Z;
    public float Width;
    public float Height;

    public Rect2Spec(float x, float z, float width, float height)
    {
        X = x;
        Z = z;
        Width = width;
        Height = height;
    }

    public bool IsValid => Width > 0f && Height > 0f;
    public Rect2 ToRect2() => new(X, Z, Width, Height);
    public static Rect2Spec FromRect2(Rect2 r) => new(r.Position.X, r.Position.Y, r.Size.X, r.Size.Y);
    public bool ContainsXz(Vector3 worldPos) =>
        IsValid && worldPos.X >= X && worldPos.X <= X + Width && worldPos.Z >= Z && worldPos.Z <= Z + Height;
}

/// <summary>Supported scenario victory/failure condition categories.</summary>
public enum ObjectiveKind
{
    SurviveUnit,
    DestroyUnitOrClass,
    NeutralizeSite,
    ProtectHvu,
    HoldZone,
    TimeLimitSec,
}

/// <summary>
/// Portable single-file JSON scenario schema (`SchemaVersion = 2`, 100% backward compatible with v1)
/// binding environment, rulesets, uncertain OPORD intelligence briefing, units, minefields, airbases,
/// tactical objectives, trigger zones, patrol/shipping routes, and MissionDirector ECA events.
/// </summary>
public sealed class ScenarioDefinition
{
    public const int CurrentSchemaVersion = 2;

    public static readonly JsonSerializerOptions JsonOpts = new()
    {
        IncludeFields = true,
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static readonly string[] CanonicalClassIds =
    {
        "ddg51",
        "lcs2",
        "ssn774",
        "cargo_ship",
        "houbei",
        "clfoiler",
        "jltv",
        "nmesis",
        "gator",
        "yj83_tel",
        "shahed_launcher",
        "fuel_tanker",
        "munitions_truck",
        "p8",
        "mh60r",
        "mv22",
        "j11",
        "jh7",
        "h6",
    };

    public int SchemaVersion = CurrentSchemaVersion;
    public ScenarioMeta Meta = new();
    public ScenarioEnvironment Environment = new();
    public RulesetConfig Ruleset = new();
    public List<UnitSpawnSpec> Units = new();
    public List<MinefieldSpec> Minefields = new();
    public List<AirbaseSpec> Airbases = new();
    public List<AtoMissionSpec> AtoMissions = new();
    public List<SiteOverrideSpec> SiteOverrides = new();
    public List<ObjectiveSpec> Objectives = new();

    // v2 Dynamic Mission Director extensions (empty by default for v1 backward compatibility)
    public List<TriggerZone> TriggerZones = new();
    public List<PatrolRoute> PatrolRoutes = new();
    public List<MissionEvent> MissionEvents = new();

    /// <summary>Optional path to an <see cref="Editor.IslandLayoutDefinition"/> JSON override replacing procedural site auto-scatter.</summary>
    public string IslandLayoutPath = "";

    /// <summary>Optional embedded <see cref="Editor.IslandLayoutDefinition"/> override.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Editor.IslandLayoutDefinition IslandLayout;

    /// <summary>Default simulated seconds per headless Monte Carlo batch run when not overridden on CLI.</summary>
    public float BatchDurationSec = 15f;

    /// <summary>Normalizes a unit class identifier or common alias into one of the 19 canonical ClassIds.</summary>
    public static string NormalizeClassId(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "ddg51";
        string norm = raw.Trim().ToLowerInvariant().Replace("-", "_").Replace(" ", "_");
        return norm switch
        {
            "ddg51" or "ddg_51" or "arleigh_burke" or "burke" => "ddg51",
            "lcs2" or "lcs_2" or "independence" => "lcs2",
            "ssn774" or "ssn_774" or "virginia" or "submarine" => "ssn774",
            "cargo_ship" or "cargoship" or "merchant" or "civilian" or "militia" => "cargo_ship",
            "houbei" or "type022" or "type_022" => "houbei",
            "clfoiler" or "clf_oiler" or "clf" or "oiler" or "tao" => "clfoiler",
            "jltv" => "jltv",
            "nmesis" => "nmesis",
            "gator" or "g_ator" or "tps80" or "an_tps_80" => "gator",
            "yj83_tel" or "yj83tel" or "tel" => "yj83_tel",
            "shahed_launcher" or "shahedlauncher" or "shahed_truck" => "shahed_launcher",
            "fuel_tanker" or "fueltanker" or "tanker_truck" or "fuel_truck" => "fuel_tanker",
            "munitions_truck" or "munitionstruck" or "ammo_truck" or "ordnance_truck" => "munitions_truck",
            "p8" or "p8a" or "p_8" or "p_8a" or "poseidon" => "p8",
            "mh60r" or "mh_60r" or "seahawk" or "helo" => "mh60r",
            "mv22" or "mv_22" or "osprey" or "aew" or "tanker" => "mv22",
            "j11" or "j_11" or "j11b" or "j_11b" => "j11",
            "jh7" or "jh_7" or "jh7a" or "jh_7a" => "jh7",
            "h6" or "h_6" or "h6k" or "h_6k" => "h6",
            _ => norm,
        };
    }

    public string ToJson() => JsonSerializer.Serialize(this, JsonOpts);

    public static ScenarioDefinition FromJson(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return new ScenarioDefinition();
        var def = JsonSerializer.Deserialize<ScenarioDefinition>(json, JsonOpts) ?? new ScenarioDefinition();
        def.Meta ??= new ScenarioMeta();
        def.Meta.BriefingOpord ??= new OpordBriefing();
        def.Environment ??= new ScenarioEnvironment();
        def.Ruleset ??= new RulesetConfig();
        def.Units ??= new List<UnitSpawnSpec>();
        def.Minefields ??= new List<MinefieldSpec>();
        def.Airbases ??= new List<AirbaseSpec>();
        def.AtoMissions ??= new List<AtoMissionSpec>();
        def.SiteOverrides ??= new List<SiteOverrideSpec>();
        def.Objectives ??= new List<ObjectiveSpec>();
        def.TriggerZones ??= new List<TriggerZone>();
        foreach (var z in def.TriggerZones)
        {
            if (z == null) continue;
            z.Vertices ??= new List<Vec3Spec>();
        }
        def.PatrolRoutes ??= new List<PatrolRoute>();
        foreach (var r in def.PatrolRoutes)
        {
            if (r == null) continue;
            r.Waypoints ??= new List<Vec3Spec>();
            r.AssignedUnitCallsigns ??= new List<string>();
        }
        def.MissionEvents ??= new List<MissionEvent>();
        foreach (var ev in def.MissionEvents)
        {
            if (ev == null) continue;
            ev.Trigger ??= new MissionTriggerSpec();
            ev.Conditions ??= new List<MissionConditionSpec>();
            ev.Actions ??= new List<MissionActionSpec>();
            foreach (var act in ev.Actions)
            {
                if (act != null)
                    act.SpawnUnits ??= new List<UnitSpawnSpec>();
            }
        }
        return def;
    }

    public static ScenarioDefinition LoadFromFile(string path)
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

public sealed class ScenarioMeta
{
    public string Id = "unnamed_scenario";
    public string Title = "Untitled Naval Exercise";
    public string Author = "Naval Wargame";
    public string DifficultyTag = "TAO";
    public string Description = "";
    public OpordBriefing BriefingOpord = new();
}

/// <summary>
/// Commander-visible pre-mission OPORD briefing &amp; uncertain intelligence estimate.
/// Kept strictly separate from the true Red spawn list so instructors can represent fog of war.
/// </summary>
public sealed class OpordBriefing
{
    public string Situation = "";
    public string Mission = "";
    public string Execution = "";
    public string IntelEstimate = "";
    public List<string> EstimatedRedOob = new();
    public string RoeSummary = "";
    public string SvpWeatherSummary = "";
}

public sealed class ScenarioEnvironment
{
    public int MapSeed = 11;
    public bool GenerateTerrain = true;
    public string WeatherFile = "res://world/conditions/weather/clear.tres";
    public float WindSpeedMs = 7.5f;
    public float WindDirectionDeg = 70.7f;
    public int? SeaStateOverride;
    public float StartHour = 12f;
    public float HoursPerMinute = 0f;
    public float ThermoclineDepthM = 80f;
}

/// <summary>Explicit opt-in realism toggles applied by <see cref="ScenarioLoader"/>.</summary>
public sealed class RulesetConfig
{
    public CampaignMode CampaignMode = CampaignMode.CompressedOperational;

    // Dark Ocean
    public bool EmconEnabled = true;
    public bool PassiveSonarBearingOnly = false;
    public bool EsmFeedsTrackFiles = false;
    public bool RoeEnforced = false;
    public RoeState BlueRoe = RoeState.WeaponsTight;
    public RoeState RedRoe = RoeState.WeaponsFree;

    // Kill-Web
    public bool CecEnforceHorizonAndChannels = false;
    public bool FightHurtEnabled = false;
    public bool PestoEnabled = false;

    // Theater Campaign, Logistics, EABO, WSM & SATVUL
    public bool EnforceFuelAndAmmo = false;
    public bool EaboAutoScoot = false;
    public bool EnforceSubComms = false;
    public bool SatvulEnabled = false;

    // Air Wing & ATO
    public bool AirWingEnforceFuelAndDeckOps = false;

    // Adaptive OpFor AI
    public bool OpforEnabled = false;
    public OpforDoctrine OpforDoctrine = OpforDoctrine.CautiousBastion;
}

public sealed class UnitSpawnSpec
{
    public string Id = "";
    public int Side;
    public string ClassId = "ddg51";
    public string Callsign = "UNIT-1";
    /// <summary>Ship registry record id (ships/markings/ship_registry.json), e.g. "ddg-89"; empty = next free ship of the class.</summary>
    public string RegistryId = "";
    public Vec3Spec Position;
    public float HeadingDeg;
    public float SpeedKn = 12f;
    public float DepthM;
    public float FuelShare = 1f;
    public float AmmoShare = 1f;
    public EmconState? StartingEmcon;
    public AisMode? AisMode;
    public AisVesselType? AisVesselType;
    public string AisVesselName = "";
    public string AisMmsi = "";
    public DcPolicy DcPolicy = DcPolicy.Standard;
    public LoadShedPolicy LoadShedPolicy = LoadShedPolicy.CombatFirst;
    public string LoadoutPath = "";
    public string HostUnitCallsign = "";
    public bool IsMilitiaShadower = false;
    public OptaskOrderSpec OptaskOrder;
    public WsmZoneSpec WsmZone;

    public string EffectiveId => !string.IsNullOrWhiteSpace(Id) ? Id : Callsign;
}

public sealed class OptaskOrderSpec
{
    public OptaskMissionKind Kind = OptaskMissionKind.BarrierPatrol;
    public string Label = "";
    public Vec3Spec PointA;
    public Vec3Spec PointB;
    public bool EngageHostile = true;
    public float EngageRangeM = 60000f;
    public Rect2Spec Bounds;
    public string ClfCallsign = "";
    public float ScreenRadiusM = 900f;
    public float ScreenBearingDeg = 45f;
    public Vec3Spec Destination;
    public float SpeedKn = 15f;

    public OptaskOrder ToOptaskOrder(Func<string, ClfShip> resolveClf = null) => Kind switch
    {
        OptaskMissionKind.AswProsecutionBox => OptaskOrder.AswProsecutionBox(
            Bounds.ToRect2(),
            SpeedKn > 0f ? SpeedKn : 10f,
            string.IsNullOrWhiteSpace(Label) ? null : Label),
        OptaskMissionKind.EscortClf => OptaskOrder.EscortClf(
            resolveClf?.Invoke(ClfCallsign),
            ScreenRadiusM > 0f ? ScreenRadiusM : 900f,
            ScreenBearingDeg,
            string.IsNullOrWhiteSpace(Label) ? null : Label),
        OptaskMissionKind.TransitAndStage => OptaskOrder.TransitAndStage(
            Destination,
            SpeedKn,
            string.IsNullOrWhiteSpace(Label) ? null : Label),
        _ => OptaskOrder.BarrierPatrol(
            PointA,
            PointB,
            SpeedKn > 0f ? SpeedKn : 15f,
            EngageHostile,
            EngageRangeM > 0f ? EngageRangeM : 60000f,
            string.IsNullOrWhiteSpace(Label) ? null : Label),
    };
}

public sealed class WsmZoneSpec
{
    public string Name = "WSM-ALPHA";
    public Rect2Spec PatrolBounds;
    public float MinDepthM = 60f;
    public float MaxDepthM = 280f;
    public float PatrolDepthM = 140f;
    public float BroadcastIntervalSec;
    public float BroadcastWindowSec;
    public OptaskOrderSpec StandingOrder;

    public WsmZone ToWsmZone(Func<string, ClfShip> resolveClf = null)
    {
        var zone = WsmZone.Create(
            Name,
            PatrolBounds.ToRect2(),
            StandingOrder?.ToOptaskOrder(resolveClf),
            PatrolDepthM > 0f ? PatrolDepthM : null,
            BroadcastIntervalSec > 0f ? BroadcastIntervalSec : null,
            BroadcastWindowSec > 0f ? BroadcastWindowSec : null);
        if (MinDepthM > 0f) zone.MinDepthM = MinDepthM;
        if (MaxDepthM > 0f) zone.MaxDepthM = MaxDepthM;
        return zone;
    }
}

public sealed class MinefieldSpec
{
    public string Name = "Minefield";
    public int Side = 1;
    public MineKind Kind = MineKind.Influence;
    public Rect2Spec Bounds = new(-500f, -1500f, 1000f, 1000f);
    public int MineCount = 12;
    public ulong Seed = 77;
    public int ShipCountSetting = -1;
    public float MinShipDisplacementTons = -1f;
}

public sealed class AirbaseSpec
{
    public string Id = "";
    public string Name = "Airbase";
    public int Side;
    public AirbaseKind Kind = AirbaseKind.LandAirfield;
    public string SiteName = "";
    public string HostUnitCallsign = "";
    public Vec3Spec Position;
    public float RunwayHeadingDeg;
    public float AviationFuelTons = -1f;
    public int AviationOrdnance = -1;
    public List<SquadronUnitSpec> Squadrons = new();
}

public sealed class SquadronUnitSpec
{
    public string Callsign = "FLIGHT-1";
    public string SquadronName = "Air Wing";
    public string LoadoutPath = AircraftLoadout.J11BarcapPath;
    public int Count = 1;
    public bool SpottedReady = true;
    public bool Alert5 = false;
    public bool WithExternalTanks = true;
    public string OrdnanceStockKind = "Sm6";
}

public sealed class AtoMissionSpec
{
    public string Id = "";
    public string Name = "CAP Station";
    public int Side;
    public AtoMissionKind Kind = AtoMissionKind.BarcapStation;
    public Vec3Spec OrbitCenter;
    public float OrbitRadiusM = 12000f;
    public float OrbitAltitudeM = 6500f;
    public int FlightsOnStation = 1;
    public int AircraftPerFlight = 1;
    public bool KeepContinuous = true;
    public List<string> AssignedAirbaseNames = new();
}

public sealed class SiteOverrideSpec
{
    public string SiteName = "";
    public int? Side;
    public float? Operational01;
}

public sealed class ObjectiveSpec
{
    public string Id = "";
    public string Description = "";
    public ObjectiveKind Kind = ObjectiveKind.SurviveUnit;
    public int TargetSide = 0;
    public string TargetUnitOrClass = "";
    public int RequiredCount = 1;
    public float Threshold01 = 0.35f;
    public Rect2Spec ZoneBounds;
    public Vec3Spec ZoneCenter;
    public float ZoneRadiusM;
    public float DurationSec;
    public bool Required = true;
    public float Weight = 1f;
}
