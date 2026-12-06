using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using NavalWargame.Ai.Opfor;
using NavalWargame.Dev.Analysis;
using NavalWargame.Sensors.Emcon;
using NavalWargame.Sensors.Radar;
using NavalWargame.Ships;
using NavalWargame.World;
using NavalWargame.World.Campaign;
using NavalWargame.World.Missions;
using NavalWargame.World.Scenarios;
using NavalWargame.World.Theater;

namespace NavalWargame.Dev.Missions;

/// <summary>
/// Headless verification gate for Slice 8 Phase 1 (<c>--mission-director-selftest</c>):
///   - Part A: Pure math (<see cref="TriggerZone"/> Circle/Polygon), v1/v2 JSON backward compatibility,
///     <see cref="MissionTriggerKind.TimeElapsed"/> + <see cref="MissionConditionKind.FlagIs"/> chaining,
///     <see cref="MissionEvent.FireOnce"/> vs <see cref="MissionEvent.CooldownSec"/>, and remaining ECA rules.
///   - Part B: Live scenario at 15x time (Blue DDG sails into <see cref="TriggerZone"/> -> <see cref="MissionActionKind.SpawnWave"/>,
///     <see cref="MissionActionKind.SendFlashTraffic"/>, <see cref="MissionActionKind.ShiftWeather"/>,
///     <see cref="MissionActionKind.SetFlag"/>), <see cref="AarRecorder"/> logging, <see cref="CoaBatchRunner"/> isolation,
///     and verification that all 5 existing Slice 6 v1 scenarios still load untouched.
/// </summary>
public static class MissionDirectorSelfTest
{
    private const string TempV2Path = "user://mission_director_selftest_v2.json";
    private const string TempBatchPath = "user://mission_director_batch_tmp.json";

    private static readonly string[] Slice6V1Scenarios =
    {
        "res://scenarios/01_dark_ocean_pid.json",
        "res://scenarios/02_saturation_fight_hurt.json",
        "res://scenarios/03_eabo_strait_denial.json",
        "res://scenarios/04_air_wing_bastion.json",
        "res://scenarios/05_joint_maritime_campaign.json",
    };

    private static int _fails;

    private static void Check(bool ok, string label)
    {
        GD.Print($"{(ok ? "  ok  " : "  FAIL")} {label}");
        if (!ok) _fails++;
    }

    public static async void Run(SceneTree tree)
    {
        _fails = 0;
        GD.Print("=== MISSION DIRECTOR SELFTEST (--mission-director-selftest) ===");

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

        GD.Print(_fails == 0 ? "MISSION DIRECTOR SELFTEST PASS" : $"MISSION DIRECTOR SELFTEST FAILED ({_fails})");
        GameQuit.Request(tree, _fails == 0 ? 0 : 1);
    }

    // -------------------------------------------------------------------------
    // Part A: Pure Math, v1/v2 Schema Compatibility & ECA Logic
    // -------------------------------------------------------------------------
    private static void PartA()
    {
        GD.Print("--- A: pure TriggerZone math, v1/v2 schema & ECA chaining ---");

        // 1. Circle & Polygon containment math
        var circle = new TriggerZone
        {
            Id = "zone_circle",
            Label = "Chokepoint",
            Shape = TriggerZoneShape.Circle,
            Center = new Vec3Spec(100f, 0f, -200f),
            RadiusM = 500f,
        };
        Check(
            circle.Contains(new Vector3(100f, 0f, -200f))
            && circle.Contains(new Vector3(600f, 0f, -200f))
            && !circle.Contains(new Vector3(605f, 0f, -200f)),
            "TriggerZone Circle Contains() evaluates center, boundary, and exterior accurately");

        // Concave L-shaped polygon: (0,0)-(100,0)-(100,40)-(40,40)-(40,100)-(0,100)
        var poly = new TriggerZone
        {
            Id = "zone_poly",
            Label = "L-Corridor",
            Shape = TriggerZoneShape.Polygon,
            Vertices = new List<Vec3Spec>
            {
                new(0f, 0f, 0f),
                new(100f, 0f, 0f),
                new(100f, 0f, 40f),
                new(40f, 0f, 40f),
                new(40f, 0f, 100f),
                new(0f, 0f, 100f),
            },
        };
        Check(
            poly.Contains(new Vector3(20f, 0f, 20f))
            && poly.Contains(new Vector3(80f, 0f, 20f))
            && poly.Contains(new Vector3(20f, 0f, 80f))
            && poly.Contains(new Vector3(50f, 0f, 0f))
            && !poly.Contains(new Vector3(75f, 0f, 75f))
            && !poly.Contains(new Vector3(-10f, 0f, 50f)),
            "TriggerZone Polygon Contains() handles concave polygon interior, cutout bay, edge, and exterior accurately");

        // 2. v1 backward compatibility & v2 round-trip
        const string v1Json = """
        {
          "SchemaVersion": 1,
          "Meta": { "Id": "legacy_v1", "Title": "Legacy v1" },
          "Units": [ { "Side": 0, "ClassId": "ddg51", "Callsign": "DDG-1" } ]
        }
        """;
        var v1Def = ScenarioDefinition.FromJson(v1Json);
        Check(
            v1Def.SchemaVersion == 1
            && v1Def.TriggerZones != null && v1Def.TriggerZones.Count == 0
            && v1Def.PatrolRoutes != null && v1Def.PatrolRoutes.Count == 0
            && v1Def.MissionEvents != null && v1Def.MissionEvents.Count == 0,
            "v1 JSON without MissionDirector fields loads backward-compatibly with empty Zones/Routes/Events");

        var v2Def = new ScenarioDefinition
        {
            Meta = new ScenarioMeta { Id = "v2_roundtrip", Title = "v2 Round-Trip" },
            TriggerZones = new List<TriggerZone> { circle, poly },
            PatrolRoutes = new List<PatrolRoute>
            {
                new()
                {
                    Id = "lane_1",
                    Label = "Merchant Lane",
                    Waypoints = new List<Vec3Spec> { new(0f, 0f, 0f), new(1000f, 0f, 0f) },
                    Loop = true,
                    SpeedKn = 12f,
                    AssignedUnitCallsigns = new List<string> { "MV-1" },
                    IsShippingLane = true,
                },
            },
            MissionEvents = new List<MissionEvent>
            {
                new()
                {
                    Id = "ev_1",
                    Name = "Timed Cascade",
                    FireOnce = true,
                    Trigger = MissionTriggerSpec.TimeElapsed(10f),
                    Conditions = new List<MissionConditionSpec> { MissionConditionSpec.FlagIs("armed", true) },
                    Actions = new List<MissionActionSpec>
                    {
                        MissionActionSpec.SendFlashTraffic("INTEL", "Test flash", FlashSeverity.Warning),
                        MissionActionSpec.SetFlag("triggered", true),
                    },
                },
            },
        };
        var v2Rt = ScenarioDefinition.FromJson(v2Def.ToJson());
        Check(
            v2Rt.SchemaVersion == 2
            && v2Rt.TriggerZones.Count == 2
            && v2Rt.TriggerZones[1].Vertices.Count == 6
            && v2Rt.PatrolRoutes.Count == 1
            && v2Rt.PatrolRoutes[0].Waypoints.Count == 2
            && v2Rt.MissionEvents.Count == 1
            && v2Rt.MissionEvents[0].Conditions[0].Kind == MissionConditionKind.FlagIs
            && v2Rt.MissionEvents[0].Actions.Count == 2,
            "v2 ScenarioDefinition JSON round-trip preserves TriggerZones, PatrolRoutes, and MissionEvents");

        // 3. TimeElapsed + FlagIs chaining, FireOnce, CooldownSec, FlagChanged, ManualInject, EndMission
        var director = new MissionDirector();
        var objEval = new ObjectiveEvaluator();
        var dummyShip = new Ship { Name = "DDG_TEST", Side = 0, Position = new Vector3(100f, 0f, -200f) };
        var unitRefs = new List<TrackedUnitRef>
        {
            new() { Id = "u1", Callsign = "DDG_TEST", ClassId = "ddg51", Side = 0, Node = dummyShip, NodeName = "DDG_TEST" },
        };
        objEval.Initialize(Array.Empty<ObjectiveSpec>(), unitRefs);
        director.Objectives = objEval;

        var siteReg = TheaterSiteRegistry.Build(null);
        var redSite = new TheaterSite
        {
            Name = "B radar",
            Kind = TerrainGenerator.SiteKind.Radar,
            Side = 1,
            MaxHp = 400f,
            Hp = 400f,
        };
        siteReg.AddSite(redSite);

        var events = new List<MissionEvent>
        {
            new()
            {
                Id = "ev_once",
                Name = "One-Shot",
                FireOnce = true,
                Trigger = MissionTriggerSpec.TimeElapsed(1f),
                Actions = new List<MissionActionSpec> { MissionActionSpec.SetFlag("once_fired", true) },
            },
            new()
            {
                Id = "ev_repeat",
                Name = "Repeatable Cooldown",
                FireOnce = false,
                CooldownSec = 10f,
                Trigger = MissionTriggerSpec.TimeElapsed(2f),
                Actions = new List<MissionActionSpec> { MissionActionSpec.SetFlag("repeat_tick", true) },
            },
            new()
            {
                Id = "ev_chain_gate",
                Name = "Time + FlagIs Gate",
                FireOnce = true,
                Trigger = MissionTriggerSpec.TimeElapsed(5f),
                Conditions = new List<MissionConditionSpec>
                {
                    MissionConditionSpec.FlagIs("once_fired", true),
                    MissionConditionSpec.UnitAlive("DDG_TEST"),
                    MissionConditionSpec.SideUnitCountInZone(0, "zone_circle", 1),
                },
                Actions = new List<MissionActionSpec>
                {
                    MissionActionSpec.SetFlag("chain_stage", true),
                    MissionActionSpec.SetIntFlag("stage_num", 2),
                },
            },
            new()
            {
                Id = "ev_flag_cascade",
                Name = "FlagChanged Cascade",
                FireOnce = true,
                Trigger = MissionTriggerSpec.FlagChanged("chain_stage"),
                Conditions = new List<MissionConditionSpec>
                {
                    MissionConditionSpec.FlagEquals("stage_num", 2),
                    MissionConditionSpec.ElapsedGreaterThan(4f),
                },
                Actions = new List<MissionActionSpec>
                {
                    MissionActionSpec.SendFlashTraffic("CASCADE", "Chained flash fired", FlashSeverity.Info),
                },
            },
            new()
            {
                Id = "ev_leave",
                Name = "Zone Exit",
                FireOnce = true,
                Trigger = MissionTriggerSpec.UnitLeavesZone("zone_circle", side: 0),
                Actions = new List<MissionActionSpec> { MissionActionSpec.SetFlag("left_zone", true) },
            },
            new()
            {
                Id = "ev_site_low",
                Name = "Radar Damaged",
                FireOnce = true,
                Trigger = MissionTriggerSpec.SiteOperationalBelow("B radar", 0.5f),
                Actions = new List<MissionActionSpec> { MissionActionSpec.SetFlag("radar_suppressed", true) },
            },
            new()
            {
                Id = "ev_roe",
                Name = "ROE Warning",
                FireOnce = true,
                Trigger = MissionTriggerSpec.RoeViolated(0),
                Actions = new List<MissionActionSpec> { MissionActionSpec.SetFlag("roe_flagged", true) },
            },
            new()
            {
                Id = "ev_detected",
                Name = "Red Detected",
                FireOnce = true,
                Trigger = MissionTriggerSpec.UnitDetectedBySide(0, "RED_TGT"),
                Actions = new List<MissionActionSpec> { MissionActionSpec.SetFlag("red_detected", true) },
            },
            new()
            {
                Id = "ev_sunk",
                Name = "Red Sunk",
                FireOnce = true,
                Trigger = MissionTriggerSpec.UnitDamagedOrSunk("RED_TGT", hpShare: 0.5f),
                Actions = new List<MissionActionSpec> { MissionActionSpec.SetFlag("red_sunk", true) },
            },
            new()
            {
                Id = "ev_manual",
                Name = "Instructor Inject",
                FireOnce = true,
                Trigger = MissionTriggerSpec.ManualInstructorInject(),
                Actions = new List<MissionActionSpec>
                {
                    MissionActionSpec.AddOrUpdateObjective(new ObjectiveSpec
                    {
                        Id = "dyn_obj",
                        Description = "Dynamic Objective",
                        Kind = ObjectiveKind.SurviveUnit,
                        TargetSide = 0,
                        TargetUnitOrClass = "DDG_TEST",
                    }),
                    MissionActionSpec.EndMission(MissionOutcome.Victory, "Instructor concluded exercise"),
                },
            },
        };

        var redTarget = new Ship { Name = "RED_TGT", Side = 1, Position = new Vector3(4000f, 0f, -4000f) };
        var redEcho = RadarEcho.Attach(redTarget, new RadarEchoSettings(), redTarget, 1);
        unitRefs.Add(new TrackedUnitRef { Id = "r1", Callsign = "RED_TGT", ClassId = "houbei", Side = 1, Node = redTarget, NodeName = "RED_TGT" });

        director.Initialize(new[] { circle }, Array.Empty<PatrolRoute>(), events, unitRefs);

        director.Tick(1.0);
        bool afterT1 = director.GetEventFireCount("ev_once") == 1
            && director.GetEventFireCount("ev_repeat") == 0
            && director.GetEventFireCount("ev_chain_gate") == 0;

        director.Tick(2.0);
        bool afterT2 = director.GetEventFireCount("ev_once") == 1
            && director.GetEventFireCount("ev_repeat") == 1;

        director.Tick(5.0);
        bool afterT5 = director.GetEventFireCount("ev_once") == 1
            && director.GetEventFireCount("ev_repeat") == 1
            && director.GetEventFireCount("ev_chain_gate") == 1
            && director.GetEventFireCount("ev_flag_cascade") == 1
            && director.FlashHistory.Count == 1;

        director.Tick(11.5);
        bool throttledBeforeCooldown = director.GetEventFireCount("ev_repeat") == 1;

        director.Tick(12.0);
        bool firedAtCooldown = director.GetEventFireCount("ev_repeat") == 2;

        director.Tick(22.0);
        bool firedAgainAt22 = director.GetEventFireCount("ev_repeat") == 3
            && director.GetEventFireCount("ev_once") == 1;

        Check(afterT1 && afterT2 && afterT5,
            "TimeElapsed + FlagIs + FlagEquals + FlagChanged cascade deterministically on simulation time");
        Check(throttledBeforeCooldown && firedAtCooldown && firedAgainAt22,
            $"FireOnce fired 1x and CooldownSec=10 throttled repeatable trigger cleanly (count={director.GetEventFireCount("ev_repeat")} at t=22)");

        // Test UnitLeavesZone, SiteOperationalBelow, RoeViolated, UnitDetectedBySide, UnitDamagedOrSunk, ManualInstructorInject
        dummyShip.Position = new Vector3(1200f, 0f, 1200f); // outside circle
        redSite.SetOperational(0.30f);
        director.NotifyRoeViolation(0);
        TrackFiles.Report(0, redEcho, new RadarReturn { Db = 12f }, redTarget.Position, 50f, "SPY-1D", dummyShip);
        director.Tick(22.5);
        redTarget.Sunk = true;
        director.Tick(23.0);

        bool noAutoManual = director.GetEventFireCount("ev_manual") == 0;
        bool triggersOk = director.GetFlag("left_zone")
            && director.GetFlag("radar_suppressed")
            && director.GetFlag("roe_flagged")
            && director.GetFlag("red_detected")
            && director.GetFlag("red_sunk")
            && noAutoManual;
        Check(triggersOk,
            "UnitLeavesZone, SiteOperationalBelow, RoeViolated, UnitDetectedBySide, UnitDamagedOrSunk, and ManualInstructorInject gating behave accurately");

        bool manualFired = director.FireManualInject("ev_manual");
        Check(
            manualFired
            && director.MissionEnded
            && director.EndedOutcome == MissionOutcome.Victory
            && objEval.States.Count == 1
            && objEval.Result == MissionResult.Victory,
            "ManualInstructorInject executes AddOrUpdateObjective and EndMission(Victory) cleanly");

        director.Free();
        objEval.Free();
        redEcho.Free();
        redTarget.Free();
        dummyShip.Free();
        TrackFiles.Clear();
        TheaterSiteRegistry.Clear();
        siteReg.Free();
    }

    // -------------------------------------------------------------------------
    // Part B: Live Scenario at x15 Time, COA Batch & Slice 6 v1 Backward Compat
    // -------------------------------------------------------------------------
    private static async Task PartB(SceneTree tree)
    {
        GD.Print("--- B: live x15 scenario (Zone->SpawnWave+Flash+ShiftWeather+SetFlag), COA batch & 5x v1 check ---");

        var scenario = new ScenarioDefinition
        {
            SchemaVersion = 2,
            BatchDurationSec = 2.0f,
            Meta = new ScenarioMeta
            {
                Id = "mission_director_live_selftest",
                Title = "Dynamic Strait Breach Live Verification",
                Author = "SelfTest",
                DifficultyTag = "TAO",
            },
            Environment = new ScenarioEnvironment
            {
                MapSeed = 11,
                GenerateTerrain = false,
                WeatherFile = "res://world/conditions/weather/clear.tres",
                WindSpeedMs = 5.0f, // calm sea state 2 before storm shift
                StartHour = 12f,
                ThermoclineDepthM = 80f,
            },
            Ruleset = new RulesetConfig
            {
                CampaignMode = CampaignMode.CompressedOperational,
                EmconEnabled = true,
                OpforEnabled = true,
                OpforDoctrine = OpforDoctrine.CautiousBastion,
            },
            Units = new List<UnitSpawnSpec>
            {
                new()
                {
                    Id = "blue_ddg",
                    Side = 0,
                    ClassId = "ddg51",
                    Callsign = "DDG_BLUE_1",
                    Position = new Vec3Spec(0f, 0f, -1000f),
                    HeadingDeg = 0f,
                    SpeedKn = 28f,
                    StartingEmcon = EmconState.Bravo,
                },
                new()
                {
                    Id = "neut_merchant",
                    Side = 2,
                    ClassId = "cargo_ship",
                    Callsign = "MV_MERCHANT_1",
                    Position = new Vec3Spec(4200f, 0f, -3500f),
                    HeadingDeg = 90f,
                    SpeedKn = 12f,
                },
            },
            TriggerZones = new List<TriggerZone>
            {
                new()
                {
                    Id = "strait_zone",
                    Label = "Northern Strait Gate",
                    Shape = TriggerZoneShape.Circle,
                    Center = new Vec3Spec(0f, 0f, -2500f),
                    RadiusM = 1200f, // southern edge at Z = -1300 (300 m north of DDG start)
                    ColorTag = "Amber",
                },
            },
            PatrolRoutes = new List<PatrolRoute>
            {
                new()
                {
                    Id = "blue_transit",
                    Label = "Strait Transit",
                    Waypoints = new List<Vec3Spec>
                    {
                        new(0f, 0f, -2500f),
                        new(0f, 0f, -4500f),
                    },
                    Loop = false,
                    SpeedKn = 28f,
                    AssignedUnitCallsigns = new List<string> { "DDG_BLUE_1" },
                },
                new()
                {
                    Id = "shipping_lane",
                    Label = "Neutral Merchant Lane",
                    Waypoints = new List<Vec3Spec>
                    {
                        new(5000f, 0f, -3500f),
                        new(7500f, 0f, -3500f),
                    },
                    Loop = true,
                    SpeedKn = 12f,
                    IsShippingLane = true,
                    AssignedUnitCallsigns = new List<string> { "MV_MERCHANT_1" },
                },
            },
            MissionEvents = new List<MissionEvent>
            {
                new()
                {
                    Id = "ev_strait_ambush",
                    Name = "Strait Breach Ambush",
                    FireOnce = true,
                    Trigger = MissionTriggerSpec.UnitEntersZone("strait_zone", side: 0),
                    Actions = new List<MissionActionSpec>
                    {
                        MissionActionSpec.SpawnWave(new UnitSpawnSpec
                        {
                            Id = "red_ambush_1",
                            Side = 1,
                            ClassId = "houbei",
                            Callsign = "RED_AMBUSH_1",
                            Position = new Vec3Spec(1200f, 0f, -6500f),
                            HeadingDeg = 180f,
                            SpeedKn = 24f,
                        }),
                        MissionActionSpec.SendFlashTraffic(
                            "FLASH // STRAIT BREACH",
                            "Hostile Houbei missile craft detected emerging north of Strait!",
                            FlashSeverity.Flash),
                        MissionActionSpec.ShiftWeather("res://world/conditions/weather/storm.tres", windSpeedMs: 22.0f),
                        MissionActionSpec.SetFlag("strait_breached", true),
                    },
                },
                new()
                {
                    Id = "ev_escalate",
                    Name = "Escalate OpFor & Blue EMCON",
                    FireOnce = true,
                    Trigger = MissionTriggerSpec.FlagChanged("strait_breached"),
                    Actions = new List<MissionActionSpec>
                    {
                        MissionActionSpec.SetOpforDoctrine(OpforDoctrine.AggressiveSaturation),
                        MissionActionSpec.SetUnitEmcon("DDG_BLUE_1", EmconState.Delta),
                    },
                },
            },
            Objectives = new List<ObjectiveSpec>
            {
                new() { Id = "o_surv", Description = "Keep DDG afloat", Kind = ObjectiveKind.SurviveUnit, TargetSide = 0, TargetUnitOrClass = "DDG_BLUE_1" },
            },
        };

        Error saveErr = scenario.SaveToFile(TempV2Path);
        Check(saveErr == Error.Ok, $"Saved v2 scenario JSON to {TempV2Path}");

        var world = new Node3D { Name = "MissionDirectorLiveWorld" };
        tree.Root.AddChild(world);

        var runtime = ScenarioLoader.LoadAndSpawn(TempV2Path, world, new ScenarioLoadOptions
        {
            SkipTerrainGeneration = true,
            AarSampleIntervalSec = 0.5f,
            StartAar = true,
        });

        await Frames(tree, 2);

        var ddg = Ship.All.FirstOrDefault(s => s.Name == "DDG_BLUE_1");
        var merchant = Ship.All.FirstOrDefault(s => s.Name == "MV_MERCHANT_1");
        var md = runtime?.MissionDirector;

        bool preCheck = runtime != null
            && md != null
            && ddg != null && ddg.MoveWaypoints.Count == 2
            && merchant != null && merchant.MoveWaypoints.Count == 2
            && !md.GetFlag("strait_breached")
            && Conditions.SeaState <= 3
            && Ship.All.All(s => s.Name != "RED_AMBUSH_1");
        Check(preCheck,
            $"Pre-entry state valid: PatrolRoutes seeded ({ddg?.MoveWaypoints.Count ?? 0} WPs), SeaState={Conditions.SeaState}, Red wave unspawned");

        // Advance at x15 simulation speed until Blue DDG enters strait_zone (max ~45 s game time)
        Engine.TimeScale = 15.0;
        double gameElapsed = 0.0;
        ulong wallGuard = Time.GetTicksMsec() + 30000;
        while (md != null && !md.GetFlag("strait_breached") && gameElapsed < 45.0 && Time.GetTicksMsec() < wallGuard)
        {
            await tree.ToSignal(tree, SceneTree.SignalName.PhysicsFrame);
            gameElapsed += tree.Root.GetPhysicsProcessDeltaTime();
        }
        Engine.TimeScale = 1.0;
        await Frames(tree, 2);

        var redAmbush = Ship.All.FirstOrDefault(s => s.Name == "RED_AMBUSH_1");
        bool flagSet = md != null && md.GetFlag("strait_breached");
        bool waveSpawned = redAmbush != null
            && GodotObject.IsInstanceValid(redAmbush)
            && runtime.TrackedUnits.Any(u => u.Callsign == "RED_AMBUSH_1")
            && runtime.Objectives.TrackedUnits.Any(u => u.Callsign == "RED_AMBUSH_1")
            && runtime.Grader.TrackedUnits.Any(u => u.Callsign == "RED_AMBUSH_1");
        bool flashOk = md != null
            && md.FlashHistory.Count >= 1
            && md.FlashHistory[0].Severity == FlashSeverity.Flash
            && md.FlashHistory[0].Headline.Contains("STRAIT BREACH");
        bool weatherOk = Conditions.Settings.Weather.DisplayName == "Storm" && Conditions.SeaState >= 6;
        bool cascadeOk = OpforRules.Load().Doctrine == OpforDoctrine.AggressiveSaturation
            && EmconController.Find(ddg)?.State == EmconState.Delta;
        bool aarOk = runtime.Aar != null
            && runtime.Aar.Data.Events.Any(e => e.Kind == AarEventKind.FlashTraffic && e.VisibleInCic)
            && runtime.Aar.Data.Events.Any(e => e.Kind == AarEventKind.MissionEventFired && !e.VisibleInCic);

        Check(flagSet, $"Blue DDG entered TriggerZone at t={gameElapsed:0.0} s and set Flag 'strait_breached'=true");
        Check(waveSpawned, "SpawnWave spawned live Red Houbei 'RED_AMBUSH_1' and registered into runtime/Objectives/Grader");
        Check(flashOk && aarOk, "SendFlashTraffic emitted FlashSeverity.Flash alert and logged FlashTraffic (CIC) + MissionEventFired (God View) to AarRecorder");
        Check(weatherOk, $"ShiftWeather switched to Storm and raised SeaState to {Conditions.SeaState}");
        Check(cascadeOk, "FlagChanged cascade updated OpFor doctrine to AggressiveSaturation and DDG EMCON to Delta");

        world.GetParent()?.RemoveChild(world);
        world.QueueFree();
        ScenarioLoader.RestoreDefaultRulesAndState();
        await Frames(tree, 2);

        // CoaBatchRunner compatibility with v2 MissionDirector events
        var batchScenario = new ScenarioDefinition
        {
            SchemaVersion = 2,
            BatchDurationSec = 1.5f,
            Meta = new ScenarioMeta { Id = "v2_coa_batch_test", Title = "v2 COA Batch" },
            Environment = new ScenarioEnvironment { GenerateTerrain = false },
            Units = new List<UnitSpawnSpec>
            {
                new() { Id = "b1", Side = 0, ClassId = "ddg51", Callsign = "DDG_BATCH", Position = new Vec3Spec(0f, 0f, 0f) },
            },
            MissionEvents = new List<MissionEvent>
            {
                new()
                {
                    Id = "ev_batch_end",
                    Name = "Batch Victory",
                    FireOnce = true,
                    Trigger = MissionTriggerSpec.TimeElapsed(0.5f),
                    Actions = new List<MissionActionSpec>
                    {
                        MissionActionSpec.SetFlag("batch_done", true),
                        MissionActionSpec.EndMission(MissionOutcome.Victory, "Batch objective met"),
                    },
                },
            },
        };
        batchScenario.SaveToFile(TempBatchPath);
        var batchSummary = await CoaBatchRunner.RunScenarioBatchAsync(
            tree,
            runs: 2,
            scenarioPath: TempBatchPath,
            baseSeed: 888,
            simDurationSec: 1.5f,
            timeScale: 20.0);
        Check(
            batchSummary != null
            && batchSummary.Runs == 2
            && batchSummary.Iterations.Count == 2
            && batchSummary.Iterations.All(r => r.BlueWin),
            $"CoaBatchRunner 2-run v2 batch executed MissionDirector deterministically with clean resets (WinRate={batchSummary?.WinRate * 100f:0}%)");

        // Verify all 5 Slice 6 v1 JSON scenarios still load untouched
        int v1OkCount = 0;
        foreach (string v1Path in Slice6V1Scenarios)
        {
            var v1Host = new Node3D { Name = $"V1CompatHost_{v1OkCount}" };
            tree.Root.AddChild(v1Host);
            try
            {
                var def = ScenarioDefinition.LoadFromFile(v1Path);
                var rt = ScenarioLoader.LoadAndSpawn(v1Path, v1Host, new ScenarioLoadOptions
                {
                    SkipTerrainGeneration = true,
                    StartAar = false,
                });
                bool ok = def != null
                    && def.SchemaVersion == 1
                    && def.TriggerZones.Count == 0
                    && def.PatrolRoutes.Count == 0
                    && def.MissionEvents.Count == 0
                    && rt != null
                    && rt.MissionDirector != null
                    && rt.TrackedUnits.Count == def.Units.Count;
                if (ok) v1OkCount++;
            }
            finally
            {
                v1Host.GetParent()?.RemoveChild(v1Host);
                v1Host.QueueFree();
                ScenarioLoader.RestoreDefaultRulesAndState();
            }
            await Frames(tree, 1);
        }
        Check(v1OkCount == Slice6V1Scenarios.Length,
            $"All {v1OkCount}/{Slice6V1Scenarios.Length} existing Slice 6 v1 scenarios loaded untouched");
    }

    private static async Task Frames(SceneTree tree, int n = 2)
    {
        for (int i = 0; i < n; i++)
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
    }
}
