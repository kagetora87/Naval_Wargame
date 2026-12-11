using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using NavalWargame.Ai.Opfor;
using NavalWargame.Aircraft;
using NavalWargame.Aircraft.Aar;
using NavalWargame.Aircraft.Airbase;
using NavalWargame.Aircraft.Ato;
using NavalWargame.Aircraft.Bvr;
using NavalWargame.Aircraft.Loadouts;
using NavalWargame.CameraRig;
using NavalWargame.Dev.Analysis;
using NavalWargame.Sensors.Emcon;
using NavalWargame.Sensors.Esm;
using NavalWargame.Sensors.Link;
using NavalWargame.Sensors.Radar;
using NavalWargame.Sensors.Satvul;
using NavalWargame.Sensors.Sonar;
using NavalWargame.Ships;
using NavalWargame.Ships.Ais;
using NavalWargame.Ships.Logistics;
using NavalWargame.Ships.Mobility;
using NavalWargame.Ships.Orders;
using NavalWargame.Ships.Readiness;
using NavalWargame.Ships.Vision;
using NavalWargame.Ships.Wsm;
using NavalWargame.Vehicles;
using NavalWargame.Vehicles.Eabo;
using NavalWargame.Water;
using NavalWargame.Weapons;
using NavalWargame.Weapons.Ciws;
using NavalWargame.Weapons.Damage;
using NavalWargame.Weapons.Damage.Rules;
using NavalWargame.Weapons.Decoys;
using NavalWargame.Weapons.Doctrine;
using NavalWargame.Weapons.Mines;
using NavalWargame.Weapons.Sm6;
using NavalWargame.Weapons.Strike;
using NavalWargame.World.Campaign;
using NavalWargame.World.Editor;
using NavalWargame.World.Missions;
using NavalWargame.World.Theater;

namespace NavalWargame.World.Scenarios;

/// <summary>Optional host-scene hooks and overrides passed into <see cref="ScenarioLoader"/>.</summary>
public sealed class ScenarioLoadOptions
{
    public bool SkipTerrainGeneration;
    public bool SpawnProceduralFixedRadars = true;
    public Ocean Ocean;
    public RtsCamera Camera;
    public WakeSystem Wakes;
    public bool StartAar = true;
    public float AarSampleIntervalSec = 2.0f;
    public OpforDoctrine? OpforDoctrineOverride;
    public bool? OpforEnabledOverride;
    public CampaignMode? CampaignModeOverride;
    public ulong? RngSeedOverride;
    /// <summary>Optional persistent <see cref="CampaignState"/> carried over from a prior campaign sortie.</summary>
    public CampaignState CarryoverCampaignState;
}

/// <summary>
/// Root container attached to the host world by <see cref="ScenarioLoader"/> holding all live
/// spawned scenario entities, recorders, objectives, and tactical grading components.
/// </summary>
public partial class ScenarioRuntime : Node
{
    public static ScenarioRuntime Current { get; private set; }

    public ScenarioDefinition Definition { get; internal set; }
    public TerrainWorld Terrain { get; internal set; }
    public AarRecorder Aar { get; internal set; }
    public OrbitalScheduler Satellites { get; internal set; }
    public AtoScheduler Ato { get; internal set; }
    public OpforDirector OpforDirector { get; internal set; }
    public OpforIsrCommander OpforIsr { get; internal set; }
    public OpforStrikeCommander OpforStrike { get; internal set; }
    public OpforBdaAndLogistics OpforBda { get; internal set; }
    public ObjectiveEvaluator Objectives { get; internal set; }
    public DoctrineGrader Grader { get; internal set; }
    public MissionDirector MissionDirector { get; internal set; }

    public readonly List<TrackedUnitRef> TrackedUnits = new();
    public readonly List<MineField> Minefields = new();
    public readonly List<AirbaseController> Airbases = new();
    public readonly List<FixedRadarSite> FixedRadars = new();

    public double ElapsedSec => Objectives?.ElapsedSec ?? 0.0;

    public override void _EnterTree() => Current = this;

    public override void _ExitTree()
    {
        if (Current == this) Current = null;
    }

    public DoctrineGradeReport FinalizeAndGrade()
    {
        Objectives?.FinalizeMission();
        return Grader?.EvaluateLive() ?? new DoctrineGradeReport();
    }
}

/// <summary>
/// Sole entry point for loading portable JSON <see cref="ScenarioDefinition"/> files:
/// clears singletons, applies explicit <see cref="RulesetConfig"/> toggles, generates seeded terrain,
/// spawns all 17 unit classes, minefields, airbases, SATVUL/OpFor controllers, <see cref="AarRecorder"/>,
/// <see cref="ObjectiveEvaluator"/>, and <see cref="DoctrineGrader"/>.
/// </summary>
public static class ScenarioLoader
{
    private const string DdgModel = "res://assets/ships/ddg51/ddg51.gltf";
    private const string LcsModel = "res://assets/ships/lcs2/lcs2.gltf";
    private const string HoubeiModel = "res://assets/ships/houbei/houbei.gltf";
    private const string CargoModel = "res://assets/ships/cargo_ship/cargo_ship.gltf";

    private const string WarshipHull = "res://ships/hulls/placeholder_warship/placeholder_warship_hull.tres";
    private const string WarshipMob = "res://ships/mobility/placeholder_warship_mobility.tres";
    private const string WarshipVision = "res://ships/vision/classes/placeholder_warship_vision.tres";
    private const string WarshipRadar = "res://sensors/radar/classes/placeholder_warship_radar.tres";

    private const string LcsHull = "res://ships/hulls/lcs2/lcs2_hull.tres";
    private const string LcsMob = "res://ships/mobility/lcs2_mobility.tres";
    private const string LcsVision = "res://ships/vision/classes/lcs2_vision.tres";
    private const string LcsRadar = "res://sensors/radar/classes/lcs2_radar.tres";

    private const string SmallBoatHull = "res://ships/hulls/small_boat/small_boat_hull.tres";
    private const string SmallBoatMob = "res://ships/mobility/small_boat_mobility.tres";
    private const string SmallBoatVision = "res://ships/vision/classes/small_boat_vision.tres";
    private const string SmallBoatRadar = "res://sensors/radar/classes/small_boat_radar.tres";
    private const string JetSkiModel = "res://assets/ships/jetski/jetski.gltf";
    private const string JetSkiMob = "res://ships/mobility/jetski_mobility.tres";

    public static bool ScenarioExists(string path) =>
        !string.IsNullOrWhiteSpace(path) && (FileAccess.FileExists(path) || System.IO.File.Exists(path));

    public static ScenarioDefinition ParseFromFile(string path) => ScenarioDefinition.LoadFromFile(path);

    public static ScenarioDefinition ParseFromJson(string json) => ScenarioDefinition.FromJson(json);

    /// <summary>Loads a JSON scenario from <paramref name="path"/> and deterministically spawns it into <paramref name="world"/>.</summary>
    public static ScenarioRuntime LoadAndSpawn(string path, Node world, ScenarioLoadOptions options = null)
    {
        var def = ScenarioDefinition.LoadFromFile(path);
        if (def == null)
        {
            GD.PushError($"ScenarioLoader: failed to load scenario JSON at '{path}'.");
            return null;
        }
        return LoadFromDefinition(def, world, options);
    }

    /// <summary>Parses in-memory JSON and deterministically spawns it into <paramref name="world"/>.</summary>
    public static ScenarioRuntime LoadFromJson(string json, Node world, ScenarioLoadOptions options = null)
    {
        var def = ScenarioDefinition.FromJson(json);
        return LoadFromDefinition(def, world, options);
    }

    /// <summary>Clears all global simulation registries and caches without altering base <c>.tres</c> resources.</summary>
    public static void ResetSimulationState()
    {
        TrackFiles.Clear();
        BearingTrackFiles.Clear();
        EmitterRegistry.Clear();
        PidLedger.Clear();
        RoeEvaluator.ClearOverrides();
        Sm6VlsLauncher.ClearFleetState();
        FireControlChannels.ClearAll();
        AawcSectorDoctrine.ClearAll();
        BlindArcs.ClearOverrides();
        TotScheduler.Shared.Reset();
        RoadNavigator.InvalidateCache();
        TheaterSiteRegistry.Clear();
        Conditions.Elapsed = 0.0;
    }

    /// <summary>Restores all ruleset overrides, environment overrides, wind, and registries to project defaults.</summary>
    public static void RestoreDefaultRulesAndState()
    {
        CampaignRules.SetOverride(null);
        LogisticsRules.SetOverride(null);
        EmconRules.SetOverride(null);
        SonarRules.SetOverride(null);
        EsmRules.SetOverride(null);
        RoeRules.SetOverride(null);
        CecRules.SetOverride(null);
        FightHurtRules.SetOverride(null);
        PestoRules.SetOverride(null);
        EaboRules.SetOverride(null);
        WsmRules.SetOverride(null);
        SatvulRules.SetOverride(null);
        AirWingRules.SetOverride(null);
        OpforRules.SetOverride(null);
        Conditions.Use(null);
        Wind.Direction = new Vector2(1f, 0.35f).Normalized();
        Wind.Speed = 7.5f;
        ResetSimulationState();
    }

    public static ScenarioRuntime LoadFromDefinition(ScenarioDefinition def, Node world, ScenarioLoadOptions options = null)
    {
        if (def == null || world == null || !GodotObject.IsInstanceValid(world))
            return null;

        // Remove any prior ScenarioRuntime on this world synchronously so registries clear immediately
        for (int i = world.GetChildCount() - 1; i >= 0; i--)
        {
            if (world.GetChild(i) is ScenarioRuntime prev)
            {
                world.RemoveChild(prev);
                prev.QueueFree();
            }
        }

        ResetSimulationState();
        ApplyRulesetAndEnvironment(def, options);

        var runtime = new ScenarioRuntime
        {
            Name = "ScenarioRuntime",
            Definition = def,
        };
        world.AddChild(runtime);

        // 1. Procedural terrain & TheaterSite COGs
        if (def.Environment.GenerateTerrain && !(options?.SkipTerrainGeneration ?? false))
        {
            var terrain = new TerrainWorld
            {
                Name = "TerrainWorld",
                Visible = options?.Camera != null,
            };
            runtime.AddChild(terrain);
            terrain.Generate(def.Environment.MapSeed);

            IslandLayoutDefinition customLayout = def.IslandLayout;
            if (customLayout == null && !string.IsNullOrWhiteSpace(def.IslandLayoutPath))
                customLayout = IslandLayoutLoader.LoadFromFile(def.IslandLayoutPath);

            if (customLayout != null)
            {
                var layoutRes = IslandLayoutLoader.ApplyLayout(
                    customLayout,
                    terrain,
                    runtime,
                    instantiateVisuals: false,
                    bindControllers: true);
                if (layoutRes != null)
                {
                    runtime.FixedRadars.AddRange(layoutRes.SpawnedRadars);
                    runtime.Airbases.AddRange(layoutRes.SpawnedAirbases);
                }
            }

            if (options?.Camera?.Camera != null)
                terrain.BuildMesh(options.Camera.Camera);
            runtime.Terrain = terrain;

            ApplySiteOverrides(def);
            if (options?.SpawnProceduralFixedRadars ?? true)
                runtime.FixedRadars.AddRange(FixedRadarSite.SpawnAllForRegistry(runtime));
        }

        // 2. SATVUL orbital ISR scheduler
        if (def.Ruleset.SatvulEnabled)
        {
            var orb = new OrbitalScheduler { Name = "OrbitalScheduler" };
            runtime.AddChild(orb);
            orb.SpawnDefaultConstellation();
            if (options?.RngSeedOverride is ulong orbSeed)
                orb.SeedRng(orbSeed);
            runtime.Satellites = orb;
        }

        // 3. Adaptive OpFor AI director stack
        if (OpforRules.Load().Enabled)
        {
            var dir = new OpforDirector { Name = "OpforDirector" };
            var isr = new OpforIsrCommander { Name = "OpforIsrCommander", Director = dir };
            var strike = new OpforStrikeCommander { Name = "OpforStrikeCommander" };
            var bda = new OpforBdaAndLogistics { Name = "OpforBdaAndLogistics" };
            runtime.AddChild(dir);
            runtime.AddChild(isr);
            runtime.AddChild(strike);
            runtime.AddChild(bda);
            runtime.OpforDirector = dir;
            runtime.OpforIsr = isr;
            runtime.OpforStrike = strike;
            runtime.OpforBda = bda;
        }

        // 4. Units (2-pass so embarked helos, CLF escorts, and SwarmLaunchers bind cleanly)
        var shipByCallsign = new Dictionary<string, Ship>(StringComparer.OrdinalIgnoreCase);
        var clfByCallsign = new Dictionary<string, ClfShip>(StringComparer.OrdinalIgnoreCase);
        var spawnedUnits = SpawnUnitsInternal(
            def.Units,
            runtime,
            runtime.Terrain,
            def.Airbases,
            options,
            shipByCallsign,
            clfByCallsign,
            indexOffset: 0);
        runtime.TrackedUnits.AddRange(spawnedUnits);

        // 5. Minefields
        foreach (var mf in def.Minefields)
        {
            if (mf == null) continue;
            var settings = mf.Kind == MineKind.Captor
                ? (MineSettings)(MineSettings.LoadCaptor() ?? MineSettings.CreateDefaultCaptor()).Duplicate()
                : (MineSettings)(MineSettings.LoadInfluence() ?? MineSettings.CreateDefaultInfluence()).Duplicate();
            if (mf.ShipCountSetting >= 0) settings.ShipCountSetting = mf.ShipCountSetting;
            if (mf.MinShipDisplacementTons >= 0f) settings.MinShipDisplacementTons = mf.MinShipDisplacementTons;

            var field = MineField.Spawn(runtime, mf.Name, mf.Side, mf.Bounds.ToRect2(), Math.Max(0, mf.MineCount), settings, mf.Seed);
            runtime.Minefields.Add(field);
        }

        // 6. Airbases & Squadrons
        var airbaseByName = new Dictionary<string, AirbaseController>(StringComparer.OrdinalIgnoreCase);
        foreach (var abSpec in def.Airbases)
        {
            if (abSpec == null) continue;
            var ab = SpawnAirbase(abSpec, runtime, shipByCallsign, options);
            if (ab != null)
            {
                if (!runtime.Airbases.Contains(ab))
                    runtime.Airbases.Add(ab);
                if (!string.IsNullOrWhiteSpace(abSpec.Name)) airbaseByName[abSpec.Name] = ab;
                if (!string.IsNullOrWhiteSpace(abSpec.Id)) airbaseByName[abSpec.Id] = ab;
            }
        }

        if (def.AtoMissions.Count > 0)
        {
            var ato = new AtoScheduler { Name = "AtoScheduler", World = runtime, TotScheduler = TotScheduler.Shared };
            runtime.AddChild(ato);
            runtime.Ato = ato;
            foreach (var ms in def.AtoMissions)
            {
                if (ms == null) continue;
                float halfAxis = Mathf.Max(ms.OrbitRadiusM, 1000f);
                var mission = new AtoMission
                {
                    Id = ms.Id,
                    Name = ms.Name,
                    Side = ms.Side,
                    Kind = ms.Kind,
                    OrbitAnchorA = (Vector3)ms.OrbitCenter + new Vector3(-halfAxis, 0f, 0f),
                    OrbitAnchorB = (Vector3)ms.OrbitCenter + new Vector3(halfAxis, 0f, 0f),
                    OrbitAltitudeM = Mathf.Max(ms.OrbitAltitudeM, 300f),
                    FlightsOnStation = Math.Max(ms.FlightsOnStation, 1),
                    AircraftPerFlight = Math.Max(ms.AircraftPerFlight, 1),
                    KeepContinuous = ms.KeepContinuous,
                };
                foreach (string abName in ms.AssignedAirbaseNames)
                    if (airbaseByName.TryGetValue(abName, out var ab))
                        mission.AssignedAirbases.Add(ab);
                if (mission.AssignedAirbases.Count == 0)
                    mission.AssignedAirbases.AddRange(runtime.Airbases.Where(a => a.Side == ms.Side));
                ato.AddMission(mission);
            }
        }

        // Apply carried-over campaign state (VLS magazines, fuel, hull damage, site health) before DoctrineGrader captures baselines
        if (options?.CarryoverCampaignState != null)
            options.CarryoverCampaignState.Apply(world.GetTree());

        // 7. AAR Recorder, ObjectiveEvaluator & DoctrineGrader
        var aar = new AarRecorder
        {
            Name = "AarRecorder",
            ScenarioName = def.Meta?.Id ?? "Scenario",
            SampleIntervalSec = Mathf.Max(options?.AarSampleIntervalSec ?? 2.0f, 0.25f),
            Recording = options?.StartAar ?? true,
        };
        runtime.AddChild(aar);
        runtime.Aar = aar;

        var objEval = new ObjectiveEvaluator { Name = "ObjectiveEvaluator" };
        runtime.AddChild(objEval);
        objEval.Initialize(def.Objectives, runtime.TrackedUnits);
        runtime.Objectives = objEval;

        var grader = new DoctrineGrader { Name = "DoctrineGrader" };
        runtime.AddChild(grader);
        grader.Initialize(objEval, runtime.TrackedUnits);
        runtime.Grader = grader;

        // 8. Dynamic MissionDirector (TriggerZones, PatrolRoutes, ECA MissionEvents)
        var director = new MissionDirector
        {
            Name = "MissionDirector",
            Runtime = runtime,
            SpawnWorld = runtime,
            Objectives = objEval,
            Grader = grader,
            Aar = aar,
        };
        runtime.AddChild(director);
        director.Initialize(def, runtime, runtime.TrackedUnits);
        runtime.MissionDirector = director;
        aar.RefreshMissionHooks();

        return runtime;
    }

    /// <summary>
    /// Spawns a reinforcement or ambush wave mid-mission into <paramref name="world"/> (and registers all
    /// spawned units into <paramref name="runtime"/>, <see cref="ObjectiveEvaluator"/>, and <see cref="DoctrineGrader"/>).
    /// </summary>
    public static List<TrackedUnitRef> SpawnUnitWave(
        IReadOnlyList<UnitSpawnSpec> specs,
        Node world,
        ScenarioRuntime runtime = null,
        ScenarioLoadOptions options = null)
    {
        if (specs == null || specs.Count == 0 || world == null || !GodotObject.IsInstanceValid(world))
            return new List<TrackedUnitRef>();

        var shipByCallsign = new Dictionary<string, Ship>(StringComparer.OrdinalIgnoreCase);
        var clfByCallsign = new Dictionary<string, ClfShip>(StringComparer.OrdinalIgnoreCase);
        if (runtime != null)
        {
            foreach (var u in runtime.TrackedUnits)
            {
                if (u?.Node is Ship sh && GodotObject.IsInstanceValid(sh))
                {
                    if (!string.IsNullOrWhiteSpace(u.Callsign)) shipByCallsign[u.Callsign] = sh;
                    if (!string.IsNullOrWhiteSpace(u.Id)) shipByCallsign[u.Id] = sh;
                    if (ClfShip.Find(sh) is { } clf)
                    {
                        if (!string.IsNullOrWhiteSpace(u.Callsign)) clfByCallsign[u.Callsign] = clf;
                        if (!string.IsNullOrWhiteSpace(u.Id)) clfByCallsign[u.Id] = clf;
                    }
                }
            }
        }

        int offset = runtime?.TrackedUnits.Count ?? 0;
        var spawned = SpawnUnitsInternal(
            specs,
            world,
            runtime?.Terrain ?? ScenarioRuntime.Current?.Terrain,
            runtime?.Definition?.Airbases,
            options,
            shipByCallsign,
            clfByCallsign,
            offset);

        if (runtime != null && spawned.Count > 0)
        {
            runtime.TrackedUnits.AddRange(spawned);
            runtime.Objectives?.TrackedUnits.AddRange(spawned);
            runtime.Grader?.TrackedUnits.AddRange(spawned);
        }

        return spawned;
    }

    private static List<TrackedUnitRef> SpawnUnitsInternal(
        IReadOnlyList<UnitSpawnSpec> specs,
        Node world,
        TerrainWorld terrain,
        IReadOnlyList<AirbaseSpec> airbases,
        ScenarioLoadOptions options,
        Dictionary<string, Ship> shipByCallsign,
        Dictionary<string, ClfShip> clfByCallsign,
        int indexOffset)
    {
        var results = new List<TrackedUnitRef>();
        if (specs == null || specs.Count == 0) return results;

        var deferredHelos = new List<UnitSpawnSpec>();
        var deferredOrders = new List<(UnitSpawnSpec Spec, Node3D Node)>();
        var swarmNodes = new List<(int Side, SwarmLauncher Launcher)>();

        for (int i = 0; i < specs.Count; i++)
        {
            var sp = specs[i];
            if (sp == null) continue;
            string cls = ScenarioDefinition.NormalizeClassId(sp.ClassId);
            if (cls == "mh60r")
            {
                deferredHelos.Add(sp);
                continue;
            }

            var spawned = SpawnUnit(sp, cls, indexOffset + i, world, terrain, options, out ClfShip clf, out SwarmLauncher swarm, out TheaterSite gatorSite);
            if (spawned == null) continue;

            if (spawned is Ship ship)
            {
                if (!string.IsNullOrWhiteSpace(sp.Callsign)) shipByCallsign[sp.Callsign] = ship;
                if (!string.IsNullOrWhiteSpace(sp.Id)) shipByCallsign[sp.Id] = ship;
                if (clf != null)
                {
                    if (!string.IsNullOrWhiteSpace(sp.Callsign)) clfByCallsign[sp.Callsign] = clf;
                    if (!string.IsNullOrWhiteSpace(sp.Id)) clfByCallsign[sp.Id] = clf;
                }
            }
            if (swarm != null)
                swarmNodes.Add((sp.Side, swarm));

            results.Add(new TrackedUnitRef
            {
                Id = sp.EffectiveId,
                Callsign = sp.Callsign,
                ClassId = cls,
                NodeName = spawned.Name,
                Side = sp.Side,
                Node = spawned,
                Site = gatorSite,
                IsHvu = cls == "clfoiler" || clf != null || (airbases != null && airbases.Any(ab =>
                    ab.Kind != AirbaseKind.LandAirfield &&
                    string.Equals(ab.HostUnitCallsign, sp.Callsign, StringComparison.OrdinalIgnoreCase))),
            });

            if (sp.OptaskOrder != null || sp.WsmZone != null)
                deferredOrders.Add((sp, spawned));
        }

        for (int i = 0; i < deferredHelos.Count; i++)
        {
            var sp = deferredHelos[i];
            Ship host = null;
            if (!string.IsNullOrWhiteSpace(sp.HostUnitCallsign))
                shipByCallsign.TryGetValue(sp.HostUnitCallsign, out host);

            var helo = SpawnHelicopter(sp, host, world);
            if (helo != null)
            {
                results.Add(new TrackedUnitRef
                {
                    Id = sp.EffectiveId,
                    Callsign = sp.Callsign,
                    ClassId = "mh60r",
                    NodeName = helo.Name,
                    Side = sp.Side,
                    Node = helo,
                });
            }
        }

        foreach (var (side, sl) in swarmNodes)
        {
            if (sl.LauncherShip != null) continue;
            sl.LauncherShip = Ship.All.FirstOrDefault(s => GodotObject.IsInstanceValid(s) && !s.Sunk && s.Side == side);
        }

        ClfShip ResolveClf(string name) =>
            !string.IsNullOrWhiteSpace(name) && clfByCallsign.TryGetValue(name, out var clf) ? clf : null;

        foreach (var (sp, node) in deferredOrders)
        {
            if (node is Submarine sub && sp.WsmZone != null)
            {
                var zone = sp.WsmZone.ToWsmZone(ResolveClf);
                sub.Comms?.AssignZone(zone);
            }
            else if (node is Ship sh && sp.OptaskOrder != null)
            {
                sh.AssignOptask(sp.OptaskOrder.ToOptaskOrder(ResolveClf));
            }
        }

        return results;
    }

    private static void ApplyRulesetAndEnvironment(ScenarioDefinition def, ScenarioLoadOptions options)
    {
        // Clear any stale overrides first so base .tres values are clean
        CampaignRules.SetOverride(null);
        LogisticsRules.SetOverride(null);
        EmconRules.SetOverride(null);
        SonarRules.SetOverride(null);
        EsmRules.SetOverride(null);
        RoeRules.SetOverride(null);
        CecRules.SetOverride(null);
        FightHurtRules.SetOverride(null);
        PestoRules.SetOverride(null);
        EaboRules.SetOverride(null);
        WsmRules.SetOverride(null);
        SatvulRules.SetOverride(null);
        AirWingRules.SetOverride(null);
        OpforRules.SetOverride(null);

        var r = def.Ruleset ?? new RulesetConfig();
        var env = def.Environment ?? new ScenarioEnvironment();

        var camp = (CampaignRules)CampaignRules.Load().Duplicate();
        camp.Mode = options?.CampaignModeOverride ?? r.CampaignMode;
        CampaignRules.SetOverride(camp);

        var log = (LogisticsRules)LogisticsRules.Load().Duplicate();
        log.EnforceFuelAndAmmo = r.EnforceFuelAndAmmo;
        log.LogisticsTimeScale = camp.EffectiveTimeScale;
        LogisticsRules.SetOverride(log);

        var emcon = (EmconRules)EmconRules.Load().Duplicate();
        emcon.Enabled = r.EmconEnabled;
        EmconRules.SetOverride(emcon);

        var sonar = (SonarRules)SonarRules.Load().Duplicate();
        sonar.PassiveSonarBearingOnly = r.PassiveSonarBearingOnly;
        sonar.ThermoclineDepthMeters = Mathf.Clamp(env.ThermoclineDepthM > 0f ? env.ThermoclineDepthM : 80f, 10f, 400f);
        SonarRules.SetOverride(sonar);

        var esm = (EsmRules)EsmRules.Load().Duplicate();
        esm.EsmFeedsTrackFiles = r.EsmFeedsTrackFiles;
        EsmRules.SetOverride(esm);

        var roe = (RoeRules)RoeRules.Load().Duplicate();
        roe.Enforced = r.RoeEnforced;
        roe.DefaultBlueRoe = r.BlueRoe;
        roe.DefaultRedRoe = r.RedRoe;
        RoeRules.SetOverride(roe);
        RoeEvaluator.SetSideRoe(0, r.BlueRoe);
        RoeEvaluator.SetSideRoe(1, r.RedRoe);

        var cec = (CecRules)CecRules.Load().Duplicate();
        cec.EnforceHorizonAndChannels = r.CecEnforceHorizonAndChannels;
        CecRules.SetOverride(cec);

        var fh = (FightHurtRules)FightHurtRules.Load().Duplicate();
        fh.Enabled = r.FightHurtEnabled;
        FightHurtRules.SetOverride(fh);

        var pesto = (PestoRules)PestoRules.Load().Duplicate();
        pesto.Enabled = r.PestoEnabled;
        PestoRules.SetOverride(pesto);

        var eabo = (EaboRules)EaboRules.Load().Duplicate();
        eabo.AutoScootAfterSalvo = r.EaboAutoScoot;
        EaboRules.SetOverride(eabo);

        var wsm = (WsmRules)WsmRules.Load().Duplicate();
        wsm.EnforceSubComms = r.EnforceSubComms;
        WsmRules.SetOverride(wsm);

        var sat = (SatvulRules)SatvulRules.Load().Duplicate();
        sat.Enabled = r.SatvulEnabled;
        SatvulRules.SetOverride(sat);

        var aw = (AirWingRules)AirWingRules.Load().Duplicate();
        aw.EnforceFuelAndDeckOps = r.AirWingEnforceFuelAndDeckOps;
        AirWingRules.SetOverride(aw);

        var doctrine = options?.OpforDoctrineOverride ?? r.OpforDoctrine;
        var opforPreset = (OpforRules)OpforPresets.Load(doctrine).Duplicate();
        opforPreset.Doctrine = doctrine;
        opforPreset.Enabled = options?.OpforEnabledOverride ?? r.OpforEnabled;
        OpforRules.SetOverride(opforPreset);

        // Environment: Wind + ConditionsSettings
        float wRad = Mathf.DegToRad(env.WindDirectionDeg);
        Wind.Direction = new Vector2(Mathf.Sin(wRad), -Mathf.Cos(wRad)).Normalized();
        Wind.Speed = Mathf.Max(env.WindSpeedMs, 0f);

        var cond = (ConditionsSettings)ConditionsSettings.Load().Duplicate();
        cond.TimeOfDay = Mathf.Wrap(env.StartHour, 0f, 24f);
        cond.HoursPerMinute = Mathf.Max(env.HoursPerMinute, 0f);
        if (!string.IsNullOrWhiteSpace(env.WeatherFile))
            cond.WeatherFile = env.WeatherFile;
        if (env.SeaStateOverride is int ss)
        {
            cond.SeaStateFromWind = false;
            cond.SeaState = Mathf.Clamp(ss, 0, 9);
        }
        else
        {
            cond.SeaStateFromWind = true;
        }
        Conditions.Use(cond);

        if (options?.RngSeedOverride is ulong rngSeed)
        {
            RadarModel.Rng.Seed = rngSeed;
            EsmModel.Rng.Seed = rngSeed;
        }
    }

    private static void ApplySiteOverrides(ScenarioDefinition def)
    {
        var reg = TheaterSiteRegistry.Current;
        if (reg == null || def.SiteOverrides == null) return;
        foreach (var ov in def.SiteOverrides)
        {
            if (ov == null || string.IsNullOrWhiteSpace(ov.SiteName)) continue;
            var site = reg.Find(ov.SiteName);
            if (site == null) continue;
            if (ov.Side.HasValue) site.Side = ov.Side.Value;
            if (ov.Operational01.HasValue) site.SetOperational(ov.Operational01.Value);
        }
    }

    private static Node3D SpawnUnit(
        UnitSpawnSpec sp,
        string cls,
        int index,
        Node runtime,
        TerrainWorld terrain,
        ScenarioLoadOptions options,
        out ClfShip clfOut,
        out SwarmLauncher swarmOut,
        out TheaterSite gatorSiteOut)
    {
        clfOut = null;
        swarmOut = null;
        gatorSiteOut = null;

        string safeName = SanitizeNodeName(!string.IsNullOrWhiteSpace(sp.Callsign) ? sp.Callsign : $"{cls}_{index + 1}");
        Vector3 pos = sp.Position;
        float fuelShare = Mathf.Clamp(sp.FuelShare, 0f, 1f);
        float ammoShare = Mathf.Clamp(sp.AmmoShare, 0f, 1f);

        switch (cls)
        {
            case "ddg51":
            {
                var s = CreateSurfaceShip(safeName, sp.Side, DdgModel, 155.3f, 20.1f, 6.6f, HullMetal.Steel,
                    WarshipHull, WarshipMob, WarshipVision, WarshipRadar, pos, sp.HeadingDeg, sp.SpeedKn, runtime, options, terrain);
                var sm6 = new Sm6VlsLauncher { Name = "Sm6Vls", Ship = s, World = runtime, CellCount = 24, SettingsPath = Sm6Settings.DefaultPath };
                s.AddChild(sm6);
                var tlamSet = NsmSettings.Load("res://weapons/tomahawk_settings.tres") ?? NsmSettings.Default;
                var nsm = new NsmLauncher { Name = "NsmLauncher", Ship = s, World = runtime, WeaponSettings = tlamSet };
                s.AddChild(nsm);
                if (nsm.Cells.Count == 0)
                {
                    for (int k = 1; k <= 8; k++)
                    {
                        var m = s.Rig?.Model?.FindChild($"VLS_Aft_Cell_{k:00}", true, false) as Node3D ?? s;
                        nsm.Cells.Add(new NsmLauncher.Cell { Launcher = "VLS_Aft", Index = k, Mouth = m });
                    }
                }
                s.AddChild(new CiwsMount { Name = "CiwsFwd", Ship = s, World = runtime, MountNodeName = "CIWS_Fwd", RestBearingDeg = 0f, MaxTrainHalfArcDeg = 128f });
                s.AddChild(new CiwsMount { Name = "CiwsAft", Ship = s, World = runtime, MountNodeName = "CIWS_Aft", RestBearingDeg = 180f, MaxTrainHalfArcDeg = 122f });
                ApplyShipPostSpawn(s, sp, fuelShare, ammoShare, index);
                return s;
            }
            case "lcs2":
            {
                var s = CreateSurfaceShip(safeName, sp.Side, LcsModel, 127.4f, 22f, 4.5f, HullMetal.Aluminium,
                    LcsHull, LcsMob, LcsVision, LcsRadar, pos, sp.HeadingDeg, sp.SpeedKn, runtime, options, terrain);
                var nsm = new NsmLauncher { Name = "NsmLauncher", Ship = s, World = runtime, WeaponSettings = NsmSettings.Default };
                s.AddChild(nsm);
                McmSweepController.For(s);
                ApplyShipPostSpawn(s, sp, fuelShare, ammoShare, index);
                return s;
            }
            case "ssn774":
            {
                var sub = new Submarine
                {
                    Name = safeName,
                    Side = sp.Side,
                    HeadingDeg = sp.HeadingDeg,
                    Speed = Mathf.Max(sp.SpeedKn, 0f) * MobilitySettings.Knot,
                    TargetSpeed = Mathf.Max(sp.SpeedKn, 0f) * MobilitySettings.Knot,
                    CurrentDepthMeters = Mathf.Max(sp.DepthM, 0f),
                    HullClassPath = WarshipHull,
                    MobilityPath = WarshipMob,
                    VisionPath = WarshipVision,
                    RadarPath = WarshipRadar,
                    Ocean = options?.Ocean,
                    Islands = terrain,
                    Position = pos with { Y = 0f },
                };
                runtime.AddChild(sub);
                sub.GlobalPosition = pos with { Y = 0f };
                sub.OrderHeading(sp.HeadingDeg);
                if (sp.DepthM > 0f) sub.OrderDepth(sp.DepthM);
                var tlamSet = NsmSettings.Load("res://weapons/tomahawk_settings.tres") ?? NsmSettings.Default;
                var vls = new NsmLauncher { Name = "TomahawkVls", Ship = sub, World = runtime, WeaponSettings = tlamSet };
                sub.AddChild(vls);
                ApplyShipPostSpawn(sub, sp, fuelShare, ammoShare, index);
                if (sub.Torpedoes != null && ammoShare < 0.999f)
                {
                    int keep = Mathf.RoundToInt(sub.Torpedoes.TotalRounds * ammoShare);
                    sub.Torpedoes.ExpendTorpedoes(sub.Torpedoes.TotalRounds - keep);
                }
                return sub;
            }
            case "cargo_ship":
            {
                bool militia = sp.IsMilitiaShadower || sp.Side == 1;
                var s = CreateSurfaceShip(safeName, sp.Side, CargoModel, 145f, 23f, 8f, HullMetal.Steel,
                    WarshipHull, WarshipMob, WarshipVision, SmallBoatRadar, pos, sp.HeadingDeg, sp.SpeedKn, runtime, options, terrain);
                s.GasTurbineOverride = false;
                if (militia)
                {
                    s.EsmPath = EsmSettings.Slq32Path;
                    if (s.GetNodeOrNull<ShipEsm>("Esm") == null)
                        s.AddChild(new ShipEsm { Ship = s, SettingsPath = EsmSettings.Slq32Path, Name = "Esm" });
                    var shadower = new MilitiaShadower { Name = "MilitiaShadower", Ship = s };
                    s.AddChild(shadower);
                }
                EmconState emc = sp.StartingEmcon ?? (militia ? EmconState.Bravo : EmconState.Alpha);
                EmconController.For(s).SetState(emc);
                var aisMode = sp.AisMode ?? AisMode.Normal;
                AttachAis(s, sp, aisMode, sp.AisVesselType ?? AisVesselType.Merchant, index);
                ApplyShipFuelAndDc(s, sp, fuelShare);
                return s;
            }
            case "houbei":
            {
                var s = CreateSurfaceShip(safeName, sp.Side, HoubeiModel, 42.6f, 12.2f, 1.5f, HullMetal.Aluminium,
                    SmallBoatHull, SmallBoatMob, SmallBoatVision, SmallBoatRadar, pos, sp.HeadingDeg, sp.SpeedKn, runtime, options, terrain);
                var nsm = new NsmLauncher { Name = "NsmLauncher", Ship = s, World = runtime, WeaponSettings = NsmSettings.Default };
                s.AddChild(nsm);
                if (nsm.Cells.Count == 0)
                {
                    for (int k = 1; k <= 8; k++)
                    {
                        var m = s.Rig?.Model?.FindChild($"Missile_Spawn_{k}", true, false) as Node3D ?? s;
                        nsm.Cells.Add(new NsmLauncher.Cell { Launcher = "YJ83", Index = k, Mouth = m });
                    }
                }
                ApplyShipPostSpawn(s, sp, fuelShare, ammoShare, index);
                return s;
            }
            case "test_boat":
            case "testboat":
            {
                // the orange test boat (8 m RIB-style workboat, twin outboards): planing craft, driver at the wheel
                var s = CreateSurfaceShip(safeName, sp.Side, Testing.TestBoat.ModelPath, Testing.TestBoat.Length, Testing.TestBoat.Beam,
                    Testing.TestBoat.Draft, HullMetal.Aluminium, SmallBoatHull, SmallBoatMob, SmallBoatVision, SmallBoatRadar, pos,
                    sp.HeadingDeg, sp.SpeedKn, runtime, options, terrain, planing: true);
                if (s is NavalWargame.Ships.Planing.PlaningCraft pc) pc.PlaningPath = Testing.TestBoat.PlaningPath;
                ApplyShipPostSpawn(s, sp, fuelShare, ammoShare, index);
                return s;
            }
            case "jetski":
            case "irgcn_jetski":
            {
                // IRGCN jet ski (PLACEHOLDER model): planing craft with its own wake and spray, standing rider
                var s = CreateSurfaceShip(safeName, sp.Side, JetSkiModel, 3.35f, 1.2f, 0.3f, HullMetal.Aluminium,
                    SmallBoatHull, JetSkiMob, SmallBoatVision, SmallBoatRadar, pos, sp.HeadingDeg, sp.SpeedKn, runtime, options, terrain, planing: true);
                ApplyShipPostSpawn(s, sp, fuelShare, ammoShare, index);
                return s;
            }
            case "clfoiler":
            {
                var clf = ClfShip.Spawn(runtime, ClfRole.TaoOiler, pos, sp.HeadingDeg, sp.SpeedKn, sp.Side, safeName);
                clf.Ship.VisionPath = WarshipVision;
                if (VisionSettings.Load(WarshipVision) is { } vis && clf.Ship.GetNodeOrNull<ShipVision>("Vision") == null)
                    clf.Ship.AddChild(new ShipVision { Ship = clf.Ship, Settings = vis, Name = "Vision" });
                clf.Ship.Ocean = options?.Ocean;
                clf.Ship.Islands = terrain;
                options?.Wakes?.AddShip(clf.Ship);
                clfOut = clf;
                ApplyShipPostSpawn(clf.Ship, sp, fuelShare, ammoShare, index);
                return clf.Ship;
            }
            case "jltv":
            {
                var j = new JltvVehicle { Name = safeName, Side = sp.Side, World = runtime };
                runtime.AddChild(j);
                j.PlaceOnRoad(pos, sp.HeadingDeg);
                return j;
            }
            case "nmesis":
            {
                var n = new NmesisVehicle { Name = safeName, Side = sp.Side, World = runtime };
                runtime.AddChild(n);
                n.PlaceOnRoad(pos, sp.HeadingDeg);
                if (ammoShare < 0.999f)
                {
                    int keep = Mathf.RoundToInt(n.MaxCells * ammoShare);
                    n.ExpendCanisters(n.MaxCells - keep);
                }
                return n;
            }
            case "yj83_tel":
            {
                var tel = new NmesisVehicle
                {
                    Name = safeName,
                    Side = sp.Side,
                    World = runtime,
                    ModelPathOverride = NmesisVehicle.Yj83TelModelPath,
                };
                runtime.AddChild(tel);
                tel.PlaceOnRoad(pos, sp.HeadingDeg);
                if (ammoShare < 0.999f)
                {
                    int keep = Mathf.RoundToInt(tel.MaxCells * ammoShare);
                    tel.ExpendCanisters(tel.MaxCells - keep);
                }
                return tel;
            }
            case "gator":
            {
                var g = new GatorVehicle { Name = safeName, Side = sp.Side, World = runtime };
                runtime.AddChild(g);
                g.PlaceOnRoad(pos, sp.HeadingDeg);
                if (sp.StartingEmcon is EmconState emc)
                    EmconController.For(g).SetState(emc);
                if (!sp.StartingEmcon.HasValue || sp.StartingEmcon != EmconState.Alpha)
                    g.DeployImmediate();
                return g;
            }
            case "shahed_launcher":
            {
                var slv = new ShahedLauncherVehicle { Name = safeName, Side = sp.Side, World = runtime };
                runtime.AddChild(slv);
                slv.PlaceOnRoad(pos, sp.HeadingDeg);
                if (sp.StartingEmcon is EmconState emc)
                    EmconController.For(slv).SetState(emc);
                if (ammoShare < 0.999f && slv.MaxCells > 0)
                {
                    int keep = Mathf.RoundToInt(slv.MaxCells * ammoShare);
                    slv.ExpendDrones(slv.MaxCells - keep);
                }
                swarmOut = slv.Launcher;
                return slv;
            }
            case "fuel_tanker":
            {
                var ft = new SupportResupplyVehicle
                {
                    Name = safeName,
                    Side = sp.Side,
                    World = runtime,
                    Variant = SupportTruckVariant.FuelTanker,
                };
                runtime.AddChild(ft);
                ft.PlaceOnRoad(pos, sp.HeadingDeg);
                if (fuelShare < 0.999f)
                    ft.FuelCargoTons = Mathf.Clamp(fuelShare, 0f, 1f) * ft.FuelCapacityTons;
                return ft;
            }
            case "munitions_truck":
            {
                var mt = new SupportResupplyVehicle
                {
                    Name = safeName,
                    Side = sp.Side,
                    World = runtime,
                    Variant = SupportTruckVariant.MunitionsTruck,
                };
                runtime.AddChild(mt);
                mt.PlaceOnRoad(pos, sp.HeadingDeg);
                if (ammoShare < 0.999f)
                    mt.MunitionsCargo = Mathf.Clamp(Mathf.RoundToInt(mt.MunitionsCapacity * ammoShare), 0, mt.MunitionsCapacity);
                return mt;
            }
            case "p8":
                return SpawnFixedWing(safeName, sp, !string.IsNullOrWhiteSpace(sp.LoadoutPath) ? sp.LoadoutPath : AircraftLoadout.P8AswMaritimePath, runtime);
            case "mv22":
                return SpawnFixedWing(safeName, sp, !string.IsNullOrWhiteSpace(sp.LoadoutPath) ? sp.LoadoutPath : AircraftLoadout.AewCecRelayPath, runtime, isTiltrotor: true);
            case "j11":
                return SpawnFixedWing(safeName, sp, !string.IsNullOrWhiteSpace(sp.LoadoutPath) ? sp.LoadoutPath : AircraftLoadout.J11BarcapPath, runtime, attachBvr: true);
            case "jh7":
                return SpawnFixedWing(safeName, sp, !string.IsNullOrWhiteSpace(sp.LoadoutPath) ? sp.LoadoutPath : AircraftLoadout.Jh7MaritimeStrikePath, runtime);
            case "h6":
                return SpawnFixedWing(safeName, sp, !string.IsNullOrWhiteSpace(sp.LoadoutPath) ? sp.LoadoutPath : AircraftLoadout.H6kYj12StrikePath, runtime);
            default:
            {
                GD.PushWarning($"ScenarioLoader: unknown ClassId '{sp.ClassId}', falling back to ddg51.");
                var s = CreateSurfaceShip(safeName, sp.Side, DdgModel, 155.3f, 20.1f, 6.6f, HullMetal.Steel,
                    WarshipHull, WarshipMob, WarshipVision, WarshipRadar, pos, sp.HeadingDeg, sp.SpeedKn, runtime, options, terrain);
                ApplyShipPostSpawn(s, sp, fuelShare, ammoShare, index);
                return s;
            }
        }
    }

    private static Ship CreateSurfaceShip(
        string name,
        int side,
        string modelPath,
        float length,
        float beam,
        float draft,
        HullMetal metal,
        string hullPath,
        string mobPath,
        string visionPath,
        string radarPath,
        Vector3 pos,
        float headingDeg,
        float speedKn,
        Node parent,
        ScenarioLoadOptions options,
        TerrainWorld terrain = null,
        bool planing = false)
    {
        float speedMs = Mathf.Max(speedKn, 0f) * MobilitySettings.Knot;
        Ship s = planing ? new NavalWargame.Ships.Planing.PlaningCraft() : new Ship();
        s.Name = name;
        s.Side = side;
        s.ModelPath = ResourceLoader.Exists(modelPath) ? modelPath : "";
        s.Length = length;
        s.Beam = beam;
        s.Draft = draft;
        s.Metal = metal;
        s.HullClassPath = hullPath;
        s.MobilityPath = mobPath;
        s.VisionPath = visionPath;
        s.RadarPath = radarPath;
        s.HeadingDeg = headingDeg;
        s.Speed = speedMs;
        s.TargetSpeed = speedMs;
        s.Ocean = options?.Ocean;
        s.Islands = terrain ?? ScenarioRuntime.Current?.Terrain;
        s.Position = pos with { Y = 0f };
        parent.AddChild(s);
        s.GlobalPosition = pos with { Y = 0f };
        s.OrderHeading(headingDeg);
        s.OrderSpeedKnots(speedKn);
        if (options?.Ocean != null) s.Prewarm(40f);
        options?.Wakes?.AddShip(s);
        return s;
    }

    private static void ApplyShipPostSpawn(Ship s, UnitSpawnSpec sp, float fuelShare, float ammoShare, int index)
    {
        // Ship database identity (name and hull number painted on the hull).
        if (s.Markings != null && Ships.Markings.ShipRegistry.Get(sp.RegistryId) is { } rec && rec != s.Record)
            Ships.Markings.ShipRegistry.Assign(s, rec);
        ApplyShipFuelAndDc(s, sp, fuelShare);

        if (sp.StartingEmcon is EmconState emc)
            EmconController.For(s).SetState(emc);

        if (sp.AisMode is AisMode aisMode)
            AttachAis(s, sp, aisMode, sp.AisVesselType ?? AisVesselType.Merchant, index);

        if (ammoShare < 0.999f)
        {
            for (int i = 0; i < s.GetChildCount(); i++)
            {
                var ch = s.GetChild(i);
                if (ch is Sm6VlsLauncher sm6 && sm6.MaxCells > 0)
                {
                    int keep = Mathf.RoundToInt(sm6.MaxCells * ammoShare);
                    int exp = sm6.MaxCells - keep;
                    if (exp > 0) sm6.ExpendCells(exp);
                }
                else if (ch is NsmLauncher nsm && nsm.Cells.Count > 0)
                {
                    int keep = Mathf.RoundToInt(nsm.Cells.Count * ammoShare);
                    int exp = nsm.Cells.Count - keep;
                    if (exp > 0) nsm.ExpendCells(exp);
                }
            }
        }
    }

    private static void ApplyShipFuelAndDc(Ship s, UnitSpawnSpec sp, float fuelShare)
    {
        if (s.Fuel != null && s.Fuel.MaxFuelTons > 0f)
            s.Fuel.FuelTons = Mathf.Clamp(fuelShare, 0f, 1f) * s.Fuel.MaxFuelTons;
        if (s.Damage?.State != null)
        {
            s.Damage.State.DcPolicy = sp.DcPolicy;
            s.Damage.State.LoadShedPolicy = sp.LoadShedPolicy;
        }
    }

    private static void AttachAis(Ship s, UnitSpawnSpec sp, AisMode mode, AisVesselType vType, int index)
    {
        string vName = !string.IsNullOrWhiteSpace(sp.AisVesselName) ? sp.AisVesselName : sp.Callsign;
        string mmsi = !string.IsNullOrWhiteSpace(sp.AisMmsi) ? sp.AisMmsi : $"{366 + sp.Side}{index + 1:000000}";
        s.AddChild(new AisTransponder
        {
            Name = "AisTransponder",
            OwnerShip = s,
            Mode = mode,
            VesselType = vType,
            VesselName = vName,
            Mmsi = mmsi,
        });
    }

    private static Aircraft.Aircraft SpawnFixedWing(string name, UnitSpawnSpec sp, string loadoutPath, Node runtime, bool attachBvr = false, bool isTiltrotor = false)
    {
        var lo = AircraftLoadout.Load(loadoutPath);
        float alt = sp.Position.Y > 10f
            ? sp.Position.Y
            : (isTiltrotor ? Aircraft.Mv22Settings.Load().CruiseAltitude : AircraftSettings.Load(lo?.AircraftSettingsPath ?? AircraftSettings.P8Path).CruiseAltitude);
        float? intFuel = lo != null ? Mathf.Clamp(sp.FuelShare, 0.05f, 1f) * lo.InternalFuelKg : null;

        Aircraft.Aircraft ac = isTiltrotor
            ? new Aircraft.Mv22Aircraft
            {
                Name = name,
                Callsign = string.IsNullOrWhiteSpace(sp.Callsign) ? name : sp.Callsign,
                Side = sp.Side,
                LoadoutPath = loadoutPath,
                LoadoutOverride = lo,
                InitialInternalFuelKgOverride = intFuel,
                World = runtime,
                Position = new Vector3(sp.Position.X, alt, sp.Position.Z),
            }
            : new Aircraft.Aircraft
            {
                Name = name,
                Callsign = string.IsNullOrWhiteSpace(sp.Callsign) ? name : sp.Callsign,
                Side = sp.Side,
                LoadoutPath = loadoutPath,
                LoadoutOverride = lo,
                InitialInternalFuelKgOverride = intFuel,
                World = runtime,
                Position = new Vector3(sp.Position.X, alt, sp.Position.Z),
            };
        runtime.AddChild(ac);
        ac.SetHeadingImmediate(sp.HeadingDeg);

        if (sp.StartingEmcon is EmconState emc)
            EmconController.For(ac).SetState(emc);

        if (sp.AmmoShare < 0.999f && ac.Launcher != null && ac.Launcher.Pylons.Count > 0)
        {
            int keep = Mathf.RoundToInt(ac.Launcher.Pylons.Count * Mathf.Clamp(sp.AmmoShare, 0f, 1f));
            for (int p = keep; p < ac.Launcher.Pylons.Count; p++)
                ac.Launcher.Pylons[p].Fired = true;
        }

        if (lo != null && lo.HasEwPod)
            ac.AddChild(new StandoffEwPod { Name = "StandoffEwPod", HostAircraft = ac });

        if (lo != null && lo.Role == AirMissionRole.Tanker)
        {
            var tc = new TankerController { Name = "TankerController", TankerAircraft = ac, OffloadFuelKg = lo.OffloadFuelKg, MaxOffloadFuelKg = lo.OffloadFuelKg };
            ac.AddChild(tc);
        }

        if (attachBvr)
        {
            var bvr = new BvrFlightAi
            {
                Name = $"BvrFlight_{name}",
                Side = sp.Side,
                FlightCallsign = ac.Callsign,
                World = runtime,
            };
            bvr.Members.Add(ac);
            runtime.AddChild(bvr);
        }

        return ac;
    }

    private static Helicopter SpawnHelicopter(UnitSpawnSpec sp, Ship hostShip, Node runtime)
    {
        string safeName = SanitizeNodeName(!string.IsNullOrWhiteSpace(sp.Callsign) ? sp.Callsign : "MH60R");
        var helo = new Helicopter
        {
            Name = safeName,
            Callsign = string.IsNullOrWhiteSpace(sp.Callsign) ? safeName : sp.Callsign,
            Side = sp.Side,
            HostShip = hostShip,
            World = runtime,
        };
        hostShip?.EmbarkedHelos.Add(helo);
        runtime.AddChild(helo);

        if (sp.FuelShare < 0.999f)
            helo.SetFuelFraction(sp.FuelShare);
        if (sp.StartingEmcon is EmconState emc)
            EmconController.For(helo).SetState(emc);

        if (hostShip == null || sp.Position.Y > 1f)
            helo.LaunchImmediateAt(sp.Position, sp.HeadingDeg);

        return helo;
    }

    private static AirbaseController SpawnAirbase(
        AirbaseSpec spec,
        ScenarioRuntime runtime,
        Dictionary<string, Ship> shipByCallsign,
        ScenarioLoadOptions options)
    {
        AirbaseController ab = null;
        if (spec.Kind == AirbaseKind.LandAirfield)
        {
            var reg = TheaterSiteRegistry.Current;
            var site = !string.IsNullOrWhiteSpace(spec.SiteName) ? reg?.Find(spec.SiteName) : null;
            if (site == null)
            {
                if (reg == null)
                {
                    reg = new TheaterSiteRegistry { Name = "TheaterSiteRegistry" };
                    runtime.AddChild(reg);
                }
                site = new TheaterSite
                {
                    Name = !string.IsNullOrWhiteSpace(spec.SiteName) ? spec.SiteName : spec.Name,
                    Kind = TerrainGenerator.SiteKind.Base,
                    Side = spec.Side,
                    Pos = new Vector2(spec.Position.X, spec.Position.Z),
                    DockPos = new Vector2(spec.Position.X, spec.Position.Z),
                    HeightY = MathF.Max(spec.Position.Y, 0f),
                    MaxHp = LogisticsRules.Load().DefaultBaseHp,
                    Hp = LogisticsRules.Load().DefaultBaseHp,
                };
                reg.AddSite(site);
            }
            ab = AirbaseController.For(site);
            if (ab != null)
            {
                ab.Side = spec.Side;
                ab.RunwayHeadingDeg = spec.RunwayHeadingDeg;
                ab.World = runtime;
            }
            else
            {
                ab = AirbaseController.CreateLandAirfield(runtime, site, spec.Side, AirbaseSettings.LandAirfieldPath, spec.RunwayHeadingDeg);
            }
        }
        else
        {
            Ship host = !string.IsNullOrWhiteSpace(spec.HostUnitCallsign) && shipByCallsign.TryGetValue(spec.HostUnitCallsign, out var found)
                ? found
                : CreateSurfaceShip(
                    SanitizeNodeName(spec.Name),
                    spec.Side,
                    "",
                    260f,
                    38f,
                    9f,
                    HullMetal.Steel,
                    WarshipHull,
                    WarshipMob,
                    WarshipVision,
                    WarshipRadar,
                    spec.Position,
                    spec.RunwayHeadingDeg,
                    18f,
                    runtime,
                    options);
            ab = AirbaseController.CreateCarrier(host, spec.Kind, world: runtime);
        }

        if (ab == null) return null;
        if (!string.IsNullOrWhiteSpace(spec.Name)) ab.AirbaseName = spec.Name;
        if (spec.AviationFuelTons >= 0f) ab.AviationFuelTons = spec.AviationFuelTons;
        if (spec.AviationOrdnance >= 0) ab.AviationOrdnance = spec.AviationOrdnance;

        foreach (var sq in spec.Squadrons)
        {
            if (sq == null) continue;
            string loPath = ResolveLoadoutPath(sq.LoadoutPath);
            int count = Math.Max(sq.Count, 1);
            for (int k = 0; k < count; k++)
            {
                string cs = count == 1 ? sq.Callsign : $"{sq.Callsign}-{k + 1}";
                var entry = SquadronEntry.FromLoadout(loPath, cs);
                entry.SquadronName = sq.SquadronName;
                entry.WithExternalTanks = sq.WithExternalTanks;
                entry.Alert5 = sq.Alert5;
                if (!string.IsNullOrWhiteSpace(sq.OrdnanceStockKind))
                    entry.OrdnanceStockKind = sq.OrdnanceStockKind;
                ab.AddAircraft(entry, spotImmediately: sq.SpottedReady);
            }
        }
        return ab;
    }

    private static string ResolveLoadoutPath(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return AircraftLoadout.J11BarcapPath;
        if (raw.StartsWith("res://", StringComparison.OrdinalIgnoreCase)) return raw;
        return raw.Trim().ToLowerInvariant() switch
        {
            "j11" or "barcap" or "cap" => AircraftLoadout.J11BarcapPath,
            "jh7" or "strike" => AircraftLoadout.Jh7MaritimeStrikePath,
            "h6" or "h6k" => AircraftLoadout.H6kYj12StrikePath,
            "p8" or "asw" => AircraftLoadout.P8AswMaritimePath,
            "ew" or "sead" or "sead_ew" => AircraftLoadout.SeadEwEscortPath,
            "tanker" or "aar" => AircraftLoadout.TankerBuddyPath,
            "aew" or "mv22" or "cec" => AircraftLoadout.AewCecRelayPath,
            _ => AircraftLoadout.J11BarcapPath,
        };
    }

    private static string SanitizeNodeName(string s) =>
        string.IsNullOrWhiteSpace(s) ? "Unit" : s.Trim().Replace(' ', '_').Replace('/', '_').Replace(':', '_');
}
