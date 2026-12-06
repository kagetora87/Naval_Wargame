using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using NavalWargame.Ai.Opfor;
using NavalWargame.Aircraft.Airbase;
using NavalWargame.Aircraft.Loadouts;
using NavalWargame.Dev.Analysis;
using NavalWargame.Sensors.Emcon;
using NavalWargame.Sensors.Esm;
using NavalWargame.Sensors.Link;
using NavalWargame.Sensors.Radar;
using NavalWargame.Sensors.Satvul;
using NavalWargame.Sensors.Sonar;
using NavalWargame.Ships;
using NavalWargame.Ships.Ais;
using NavalWargame.Ships.Hulls;
using NavalWargame.Ships.Logistics;
using NavalWargame.Ships.Orders;
using NavalWargame.Weapons.Damage.Rules;
using NavalWargame.Weapons.Doctrine;
using NavalWargame.Weapons.Mines;
using NavalWargame.Weapons.Strike;
using NavalWargame.World;
using NavalWargame.World.Campaign;
using NavalWargame.World.Scenarios;

namespace NavalWargame.Dev.Scenarios;

/// <summary>
/// Headless verification for Slice 6 Phase 1 (ScenarioDefinition JSON schema, ScenarioLoader,
/// ObjectiveEvaluator, DoctrineGrader, and CoaBatchRunner --coa-scenario hook):
///   <c>godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --scenario-selftest</c>
/// </summary>
public static class ScenarioSelfTest
{
    private const string TempScenarioPath = "user://scenario_selftest_tmp.json";

    private static int _fails;

    private static void Check(bool ok, string what)
    {
        GD.Print($"{(ok ? "  ok  " : "  FAIL")} {what}");
        if (!ok) _fails++;
    }

    public static async void Run(SceneTree tree)
    {
        _fails = 0;
        GD.Print("=== SCENARIO & GRADING SELFTEST (--scenario-selftest) ===");

        if (tree.CurrentScene != null)
            tree.CurrentScene.ProcessMode = Node.ProcessModeEnum.Disabled;

        try
        {
            PartA();
            await PartB(tree);
        }
        catch (Exception e)
        {
            GD.Print("  FAIL exception: " + e);
            _fails++;
        }
        finally
        {
            Engine.TimeScale = 1.0;
            ScenarioLoader.RestoreDefaultRulesAndState();
        }

        GD.Print(_fails == 0 ? "SCENARIO SELFTEST PASS" : $"SCENARIO SELFTEST FAILED ({_fails})");
        GameQuit.Request(tree, _fails == 0 ? 0 : 1);
    }

    // -------------------------------------------------------------------------
    // Part A: Pure Rules (JSON Round-Trip, DoctrineGrader ROE & Mag Efficiency)
    // -------------------------------------------------------------------------
    private static void PartA()
    {
        GD.Print("--- A: pure ScenarioDefinition round-trip, ObjectiveEvaluator & DoctrineGrader ---");

        var original = new ScenarioDefinition
        {
            SchemaVersion = 1,
            BatchDurationSec = 12f,
            Meta = new ScenarioMeta
            {
                Id = "test_phase1_roundtrip",
                Title = "Phase 1 Schema Round-Trip Exercise",
                Author = "Naval War College",
                DifficultyTag = "CWC",
                Description = "Validates full JSON schema fidelity.",
                BriefingOpord = new OpordBriefing
                {
                    Situation = "Red SAG operating near chokepoint.",
                    Mission = "Protect CLF oiler and neutralize hostile SAG.",
                    Execution = "Maintain EMCON Bravo during SATVUL windows.",
                    IntelEstimate = "1-2 hostile surface combatants suspected east of Strait.",
                    EstimatedRedOob = new List<string> { "1-2x Houbei SAG", "Coastal radar suspected" },
                    RoeSummary = "WeaponsTight: 2 PID sources required before engagement.",
                    SvpWeatherSummary = "Clear, SS 2, Thermocline 95 m.",
                },
            },
            Environment = new ScenarioEnvironment
            {
                MapSeed = 11,
                GenerateTerrain = true,
                WeatherFile = "res://world/conditions/weather/haze.tres",
                WindSpeedMs = 9.2f,
                WindDirectionDeg = 135f,
                StartHour = 6.5f,
                HoursPerMinute = 1.5f,
                ThermoclineDepthM = 95f,
            },
            Ruleset = new RulesetConfig
            {
                CampaignMode = CampaignMode.RealisticTraining,
                EmconEnabled = true,
                PassiveSonarBearingOnly = true,
                EsmFeedsTrackFiles = true,
                RoeEnforced = true,
                BlueRoe = RoeState.WeaponsTight,
                RedRoe = RoeState.WeaponsFree,
                CecEnforceHorizonAndChannels = true,
                FightHurtEnabled = true,
                EnforceFuelAndAmmo = true,
                EaboAutoScoot = true,
                EnforceSubComms = true,
                SatvulEnabled = true,
                AirWingEnforceFuelAndDeckOps = true,
                OpforEnabled = true,
                OpforDoctrine = OpforDoctrine.AsymmetricGrayZone,
            },
            Units = new List<UnitSpawnSpec>
            {
                new()
                {
                    Id = "blue_ddg",
                    Side = 0,
                    ClassId = "ddg51",
                    Callsign = "USS_JOHN_FINN",
                    Position = new Vec3Spec(-1000f, 0f, 500f),
                    HeadingDeg = 45f,
                    SpeedKn = 18f,
                    FuelShare = 0.85f,
                    AmmoShare = 0.75f,
                    StartingEmcon = EmconState.Charlie,
                    DcPolicy = DcPolicy.FightThrough,
                    LoadShedPolicy = LoadShedPolicy.MobilityFirst,
                    OptaskOrder = new OptaskOrderSpec
                    {
                        Kind = OptaskMissionKind.EscortClf,
                        ClfCallsign = "USNS_KAISER",
                        ScreenRadiusM = 1200f,
                        ScreenBearingDeg = 30f,
                    },
                },
                new()
                {
                    Id = "blue_ssn",
                    Side = 0,
                    ClassId = "ssn774",
                    Callsign = "USS_VIRGINIA",
                    Position = new Vec3Spec(-4500f, 0f, -2000f),
                    HeadingDeg = 0f,
                    SpeedKn = 8f,
                    DepthM = 140f,
                    WsmZone = new WsmZoneSpec
                    {
                        Name = "WSM-NORTH",
                        PatrolBounds = new Rect2Spec(-6000f, -4000f, 3000f, 3000f),
                        PatrolDepthM = 140f,
                        BroadcastIntervalSec = 1800f,
                        BroadcastWindowSec = 120f,
                    },
                },
                new()
                {
                    Id = "red_spoof",
                    Side = 1,
                    ClassId = "houbei",
                    Callsign = "RED_HOUBEI_1",
                    Position = new Vec3Spec(6000f, 0f, -6000f),
                    HeadingDeg = 225f,
                    SpeedKn = 26f,
                    AisMode = AisMode.Spoofing,
                    AisVesselType = AisVesselType.Fishing,
                    AisVesselName = "FV SPOOF",
                    AisMmsi = "412999001",
                },
            },
            Minefields = new List<MinefieldSpec>
            {
                new()
                {
                    Name = "Strait_Barrage",
                    Side = 1,
                    Kind = MineKind.Influence,
                    Bounds = new Rect2Spec(-800f, -3000f, 1600f, 1000f),
                    MineCount = 10,
                    Seed = 404,
                },
            },
            Airbases = new List<AirbaseSpec>
            {
                new()
                {
                    Id = "ab_blue",
                    Name = "Island_Airbase_A",
                    Side = 0,
                    Kind = AirbaseKind.LandAirfield,
                    SiteName = "A base",
                    Position = new Vec3Spec(-8000f, 15f, 0f),
                    Squadrons = new List<SquadronUnitSpec>
                    {
                        new() { Callsign = "VIPER", LoadoutPath = AircraftLoadout.J11BarcapPath, Count = 2, Alert5 = true },
                    },
                },
            },
            Objectives = new List<ObjectiveSpec>
            {
                new() { Id = "obj_surv", Description = "Keep DDG afloat", Kind = ObjectiveKind.SurviveUnit, TargetSide = 0, TargetUnitOrClass = "USS_JOHN_FINN" },
                new() { Id = "obj_kill", Description = "Sink Red Houbei", Kind = ObjectiveKind.DestroyUnitOrClass, TargetSide = 1, TargetUnitOrClass = "houbei", RequiredCount = 1 },
                new() { Id = "obj_site", Description = "Neutralize Red radar", Kind = ObjectiveKind.NeutralizeSite, TargetSide = 1, TargetUnitOrClass = "B radar" },
                new() { Id = "obj_hvu", Description = "Protect CLF", Kind = ObjectiveKind.ProtectHvu, TargetSide = 0, TargetUnitOrClass = "clfoiler" },
                new() { Id = "obj_zone", Description = "Hold Strait", Kind = ObjectiveKind.HoldZone, TargetSide = 0, ZoneBounds = new Rect2Spec(-500f, -500f, 1000f, 1000f), DurationSec = 60f },
                new() { Id = "obj_time", Description = "Complete within 30 min", Kind = ObjectiveKind.TimeLimitSec, DurationSec = 1800f },
            },
        };

        string json = original.ToJson();
        var roundTrip = ScenarioDefinition.FromJson(json);

        bool rtMeta = roundTrip.SchemaVersion == 1
            && roundTrip.Meta.Id == original.Meta.Id
            && roundTrip.Meta.BriefingOpord.IntelEstimate == original.Meta.BriefingOpord.IntelEstimate
            && roundTrip.Meta.BriefingOpord.EstimatedRedOob.Count == 2;
        bool rtEnvRules = roundTrip.Environment.MapSeed == 11
            && Mathf.IsEqualApprox(roundTrip.Environment.ThermoclineDepthM, 95f)
            && roundTrip.Ruleset.CampaignMode == CampaignMode.RealisticTraining
            && roundTrip.Ruleset.PassiveSonarBearingOnly
            && roundTrip.Ruleset.EsmFeedsTrackFiles
            && roundTrip.Ruleset.RoeEnforced
            && roundTrip.Ruleset.CecEnforceHorizonAndChannels
            && roundTrip.Ruleset.FightHurtEnabled
            && roundTrip.Ruleset.EnforceFuelAndAmmo
            && roundTrip.Ruleset.EnforceSubComms
            && roundTrip.Ruleset.SatvulEnabled
            && roundTrip.Ruleset.AirWingEnforceFuelAndDeckOps
            && roundTrip.Ruleset.OpforEnabled
            && roundTrip.Ruleset.OpforDoctrine == OpforDoctrine.AsymmetricGrayZone;
        bool rtContent = roundTrip.Units.Count == 3
            && roundTrip.Units[0].DcPolicy == DcPolicy.FightThrough
            && roundTrip.Units[0].LoadShedPolicy == LoadShedPolicy.MobilityFirst
            && roundTrip.Units[0].OptaskOrder?.Kind == OptaskMissionKind.EscortClf
            && roundTrip.Units[1].WsmZone?.Name == "WSM-NORTH"
            && roundTrip.Units[2].AisMode == AisMode.Spoofing
            && roundTrip.Minefields.Count == 1
            && roundTrip.Airbases.Count == 1
            && roundTrip.Airbases[0].Squadrons.Count == 1
            && roundTrip.Objectives.Count == 6;

        Check(rtMeta && rtEnvRules && rtContent,
            "ScenarioDefinition JSON round-trip preserves SchemaVersion, BriefingOpord, RulesetConfig, Units/OPTASK/WSM, Minefields, Airbases, and 6 ObjectiveKinds");

        // DoctrineGrader checks
        var cleanReport = DoctrineGrader.Evaluate(new DoctrineMetrics
        {
            MissionResult = MissionResult.Victory,
            ObjectivesTotal = 2,
            ObjectivesCompleted = 2,
            CompletedWeight = 2f,
            TotalWeight = 2f,
            Sm6Expended = 2,
            NsmExpended = 2,
            ThreatsNeutralized = 4, // 1.0 exchange ratio
            SatvulEnabled = true,
            SatvulPassSamples = 4,
            SatvulEmissionViolations = 0,
            BlueUnitsInitial = 2,
            BlueUnitsLost = 0,
            ClfInitial = 1,
            ClfLost = 0,
        });
        Check(cleanReport.Grade == "A" && cleanReport.TotalScore >= 95f && Mathf.IsEqualApprox(cleanReport.RoeComplianceScore, 20f),
            $"DoctrineGrader clean sortie earns Grade {cleanReport.Grade} ({cleanReport.TotalScore:0.0}/100)");

        // Neutral ROE violation heavily deducts ROE score
        var neutralViolationReport = DoctrineGrader.Evaluate(new DoctrineMetrics
        {
            MissionResult = MissionResult.Victory,
            ObjectivesTotal = 2,
            ObjectivesCompleted = 2,
            CompletedWeight = 2f,
            TotalWeight = 2f,
            ShotsAtNeutral = 1,
            NeutralCasualties = 1,
            Sm6Expended = 2,
            NsmExpended = 2,
            ThreatsNeutralized = 4,
            BlueUnitsInitial = 2,
            BlueUnitsLost = 0,
        });
        Check(neutralViolationReport.RoeComplianceScore == 0f
              && neutralViolationReport.TotalScore <= cleanReport.TotalScore - 20f,
            $"DoctrineGrader deducts heavily on Neutral ROE violation (ROE={neutralViolationReport.RoeComplianceScore:0.0}/20, total={neutralViolationReport.TotalScore:0.0})");

        // Unverified Unknown under WeaponsTight deducts ROE points
        var tightViolation = DoctrineGrader.Evaluate(new DoctrineMetrics
        {
            MissionResult = MissionResult.Victory,
            ObjectivesTotal = 1,
            ObjectivesCompleted = 1,
            CompletedWeight = 1f,
            TotalWeight = 1f,
            ShotsAtUnverifiedUnknownUnderTight = 1,
        });
        Check(tightViolation.RoeComplianceScore < 20f,
            $"DoctrineGrader deducts points for firing on unverified Unknown under WeaponsTight (ROE={tightViolation.RoeComplianceScore:0.0}/20)");

        // Magazine efficiency rewards higher exchange ratio
        var highExch = DoctrineGrader.Evaluate(new DoctrineMetrics
        {
            MissionResult = MissionResult.Victory,
            ObjectivesTotal = 1,
            ObjectivesCompleted = 1,
            CompletedWeight = 1f,
            TotalWeight = 1f,
            Sm6Expended = 2,
            NsmExpended = 2,
            ThreatsNeutralized = 4, // ratio 1.0 -> 20 pts
        });
        var lowExch = DoctrineGrader.Evaluate(new DoctrineMetrics
        {
            MissionResult = MissionResult.Victory,
            ObjectivesTotal = 1,
            ObjectivesCompleted = 1,
            CompletedWeight = 1f,
            TotalWeight = 1f,
            Sm6Expended = 12,
            NsmExpended = 8,
            ThreatsNeutralized = 3, // ratio 0.15 -> low pts
        });
        Check(highExch.MagazineEfficiencyScore > lowExch.MagazineEfficiencyScore + 10f,
            $"DoctrineGrader rewards high magazine exchange ratio ({highExch.MagazineEfficiencyScore:0.0}/20 vs {lowExch.MagazineEfficiencyScore:0.0}/20)");

        // SATVUL & CLF discipline deduction
        var sloppyEmcon = DoctrineGrader.Evaluate(new DoctrineMetrics
        {
            MissionResult = MissionResult.Victory,
            ObjectivesTotal = 1,
            ObjectivesCompleted = 1,
            CompletedWeight = 1f,
            TotalWeight = 1f,
            SatvulEnabled = true,
            SatvulPassSamples = 4,
            SatvulEmissionViolations = 4,
            BlueUnitsInitial = 2,
            BlueUnitsLost = 1,
            ClfInitial = 1,
            ClfLost = 1,
        });
        Check(sloppyEmcon.EmconAndLogisticsScore < 10f,
            $"DoctrineGrader penalizes SATVUL emission exposure & CLF loss (EMCON/Log={sloppyEmcon.EmconAndLogisticsScore:0.0}/20)");

        // Pure ObjectiveEvaluator verification across HoldZone, NeutralizeSite, SurviveUnit & TimeLimitSec
        var siteReg = NavalWargame.World.Theater.TheaterSiteRegistry.Build(null);
        var redSite = new NavalWargame.World.Theater.TheaterSite
        {
            Name = "B radar",
            Kind = TerrainGenerator.SiteKind.Radar,
            Side = 1,
            MaxHp = 500f,
            Hp = 500f,
        };
        siteReg.AddSite(redSite);
        var tmpEval = new ObjectiveEvaluator();
        var blueShip = new Ship { Name = "BlueHold", Side = 0, Position = new Vector3(100f, 0f, 100f) };
        var unitRefs = new List<TrackedUnitRef>
        {
            new() { Id = "b1", Callsign = "BlueHold", ClassId = "ddg51", Side = 0, Node = blueShip, NodeName = "BlueHold" },
        };
        tmpEval.Initialize(new[]
        {
            new ObjectiveSpec { Id = "surv", Kind = ObjectiveKind.SurviveUnit, TargetSide = 0, TargetUnitOrClass = "BlueHold" },
            new ObjectiveSpec { Id = "zone", Kind = ObjectiveKind.HoldZone, TargetSide = 0, ZoneBounds = new Rect2Spec(0f, 0f, 500f, 500f), DurationSec = 10f },
            new ObjectiveSpec { Id = "site", Kind = ObjectiveKind.NeutralizeSite, TargetSide = 1, TargetUnitOrClass = "B radar", Threshold01 = 0.35f },
            new ObjectiveSpec { Id = "time", Kind = ObjectiveKind.TimeLimitSec, DurationSec = 30f },
        }, unitRefs);
        tmpEval.EvaluateNow(5.0, 5.0f);
        bool midHold = tmpEval.States[1].Status == ObjectiveStatus.Pending
            && tmpEval.States[2].Status == ObjectiveStatus.Pending
            && tmpEval.States[3].Status == ObjectiveStatus.Pending;
        redSite.SetOperational(0.20f);
        tmpEval.EvaluateNow(12.0, 7.0f);
        bool doneHoldAndSite = tmpEval.States[1].Status == ObjectiveStatus.Completed
            && tmpEval.States[2].Status == ObjectiveStatus.Completed;
        blueShip.Sunk = true;
        tmpEval.EvaluateNow(15.0, 3.0f);
        bool failedSurv = tmpEval.States[0].Status == ObjectiveStatus.Failed
            && tmpEval.States[3].Status == ObjectiveStatus.Failed
            && tmpEval.Result == MissionResult.Defeat;
        Check(midHold && doneHoldAndSite && failedSurv,
            "ObjectiveEvaluator tracks HoldZone accumulation, NeutralizeSite threshold, SurviveUnit failure, and TimeLimitSec transitions");
        tmpEval.Free();
        blueShip.Free();
        NavalWargame.World.Theater.TheaterSiteRegistry.Clear();
        siteReg.Free();
    }

    // -------------------------------------------------------------------------
    // Part B: Live 4-Unit Scenario Load, Ruleset Toggles, Objectives & 3-Run COA Batch
    // -------------------------------------------------------------------------
    private static async Task PartB(SceneTree tree)
    {
        GD.Print("--- B: live 4-unit ScenarioLoader, ObjectiveEvaluator & 3-run CoaBatchRunner ---");

        // Build a compact 4-unit scenario with explicit Ruleset toggles and 3 objectives
        var scenario = new ScenarioDefinition
        {
            SchemaVersion = 1,
            BatchDurationSec = 3.0f,
            Meta = new ScenarioMeta
            {
                Id = "phase1_live_4unit",
                Title = "Phase 1 4-Unit Live Verification",
                Author = "SelfTest",
                DifficultyTag = "TAO",
                BriefingOpord = new OpordBriefing
                {
                    Situation = "Live 4-unit integration exercise.",
                    Mission = "Protect CLF oiler and sink Red Houbei patrol.",
                    IntelEstimate = "Suspected Red missile craft north of shipping lane.",
                },
            },
            Environment = new ScenarioEnvironment
            {
                MapSeed = 11,
                GenerateTerrain = false, // fast open-ocean verification in headless test
                WeatherFile = "res://world/conditions/weather/clear.tres",
                WindSpeedMs = 6.0f,
                StartHour = 12f,
                ThermoclineDepthM = 110f,
            },
            Ruleset = new RulesetConfig
            {
                CampaignMode = CampaignMode.CompressedOperational,
                EmconEnabled = true,
                PassiveSonarBearingOnly = true,
                EsmFeedsTrackFiles = true,
                RoeEnforced = true,
                BlueRoe = RoeState.WeaponsTight,
                RedRoe = RoeState.WeaponsFree,
                CecEnforceHorizonAndChannels = true,
                FightHurtEnabled = true,
                EnforceFuelAndAmmo = true,
                EaboAutoScoot = false,
                EnforceSubComms = false,
                SatvulEnabled = true,
                AirWingEnforceFuelAndDeckOps = false,
                OpforEnabled = true,
                OpforDoctrine = OpforDoctrine.AggressiveSaturation,
            },
            Units = new List<UnitSpawnSpec>
            {
                new()
                {
                    Id = "blue_ddg",
                    Side = 0,
                    ClassId = "ddg51",
                    Callsign = "DDG_BLUE_1",
                    Position = new Vec3Spec(0f, 0f, 0f),
                    HeadingDeg = 0f,
                    SpeedKn = 14f,
                    FuelShare = 0.80f,
                    AmmoShare = 0.75f,
                    StartingEmcon = EmconState.Charlie,
                    DcPolicy = DcPolicy.FightThrough,
                    LoadShedPolicy = LoadShedPolicy.CombatFirst,
                },
                new()
                {
                    Id = "blue_clf",
                    Side = 0,
                    ClassId = "clfoiler",
                    Callsign = "USNS_OILER_1",
                    Position = new Vec3Spec(-1200f, 0f, 400f),
                    HeadingDeg = 0f,
                    SpeedKn = 12f,
                    FuelShare = 0.90f,
                },
                new()
                {
                    Id = "red_houbei",
                    Side = 1,
                    ClassId = "houbei",
                    Callsign = "RED_HOUBEI_1",
                    Position = new Vec3Spec(0f, 0f, -12000f),
                    HeadingDeg = 180f,
                    SpeedKn = 24f,
                    StartingEmcon = EmconState.Delta,
                },
                new()
                {
                    Id = "neut_cargo",
                    Side = 2,
                    ClassId = "cargo_ship",
                    Callsign = "MV_MERCHANT_1",
                    Position = new Vec3Spec(4500f, 0f, -6000f),
                    HeadingDeg = 90f,
                    SpeedKn = 12f,
                    AisMode = AisMode.Normal,
                },
            },
            Minefields = new List<MinefieldSpec>
            {
                new()
                {
                    Name = "Test_Mines",
                    Side = 1,
                    Kind = MineKind.Influence,
                    Bounds = new Rect2Spec(10000f, -15000f, 1000f, 1000f),
                    MineCount = 6,
                    Seed = 99,
                },
            },
            Objectives = new List<ObjectiveSpec>
            {
                new() { Id = "o_surv", Description = "Keep DDG afloat", Kind = ObjectiveKind.SurviveUnit, TargetSide = 0, TargetUnitOrClass = "DDG_BLUE_1" },
                new() { Id = "o_hvu", Description = "Protect CLF Oiler", Kind = ObjectiveKind.ProtectHvu, TargetSide = 0, TargetUnitOrClass = "USNS_OILER_1" },
                new() { Id = "o_kill", Description = "Neutralize Red Houbei", Kind = ObjectiveKind.DestroyUnitOrClass, TargetSide = 1, TargetUnitOrClass = "houbei", RequiredCount = 1 },
            },
        };

        Error saveErr = scenario.SaveToFile(TempScenarioPath);
        Check(saveErr == Error.Ok && ScenarioLoader.ScenarioExists(TempScenarioPath),
            $"Saved temporary 4-unit scenario JSON to {TempScenarioPath}");

        // Pollute singletons first to verify ScenarioLoader cleanly resets everything
        var dummyShip = new Ship { Name = "StaleDummy" };
        var dummyEcho = RadarEcho.Attach(dummyShip, new RadarEchoSettings(), dummyShip, 1);
        TrackFiles.Report(0, dummyEcho, new RadarReturn { Blocked = "", Db = 10f }, Vector3.Zero, 100f, "SPY", null);
        PidLedger.GetOrCreate(0, dummyShip);
        TotScheduler.Shared.CreateStagedPackage();

        var world = new Node3D { Name = "ScenarioTestWorld" };
        tree.Root.AddChild(world);

        var runtime = ScenarioLoader.LoadAndSpawn(TempScenarioPath, world, new ScenarioLoadOptions
        {
            AarSampleIntervalSec = 0.5f,
            RngSeedOverride = 20261205UL,
        });

        bool clearedBeforeTicks = TrackFiles.Of(0).Count == 0
            && TrackFiles.Find(0, dummyShip) == null
            && PidLedger.Find(0, dummyShip) == null
            && TotScheduler.Shared.Packages.Count == 0;
        dummyShip.Free();

        await Frames(tree, 3);

        Check(runtime != null && runtime.TrackedUnits.Count == 4 && Ship.All.Count == 4,
            $"ScenarioLoader spawned 4 live units (tracked={runtime?.TrackedUnits.Count}, Ship.All={Ship.All.Count})");

        Check(clearedBeforeTicks && TotScheduler.Shared.Packages.Count == 0,
            "ScenarioLoader cleared stale TrackFiles, PidLedger, and TotScheduler state");

        bool togglesOk = SonarRules.Load().PassiveSonarBearingOnly
            && Mathf.IsEqualApprox(SonarRules.Load().ThermoclineDepthMeters, 110f)
            && EsmRules.Load().EsmFeedsTrackFiles
            && RoeRules.Load().Enforced
            && CecRules.Load().EnforceHorizonAndChannels
            && FightHurtRules.Load().Enabled
            && LogisticsRules.Load().EnforceFuelAndAmmo
            && SatvulRules.Load().Enabled
            && OpforRules.Load().Enabled
            && OpforRules.Load().Doctrine == OpforDoctrine.AggressiveSaturation;
        Check(togglesOk,
            "ScenarioLoader applied all RulesetConfig toggles and Environment thermocline without altering disk .tres");

        var blueDdg = Ship.All.FirstOrDefault(s => s.Name == "DDG_BLUE_1");
        var redHoubei = Ship.All.FirstOrDefault(s => s.Name == "RED_HOUBEI_1");
        var neutCargo = Ship.All.FirstOrDefault(s => s.Name == "MV_MERCHANT_1");

        bool unitConfigOk = blueDdg != null
            && blueDdg.Fuel != null
            && Mathf.IsEqualApprox(blueDdg.Fuel.FuelTons / blueDdg.Fuel.MaxFuelTons, 0.80f, 0.02f)
            && blueDdg.Damage?.State?.DcPolicy == DcPolicy.FightThrough
            && EmconController.Find(blueDdg)?.State == EmconState.Charlie
            && neutCargo != null
            && neutCargo.GetNodeOrNull<AisTransponder>("AisTransponder")?.Mode == AisMode.Normal
            && runtime.Minefields.Count == 1
            && runtime.Aar != null
            && runtime.Satellites != null
            && runtime.OpforDirector != null;
        Check(unitConfigOk,
            "Spawned units have FuelShare, DcPolicy, StartingEmcon, AisTransponder, MineField, AarRecorder, SATVUL, and OpforDirector");

        // Run live simulation for 2.5 game seconds at x15 time
        Engine.TimeScale = 15.0;
        await WaitGame(tree, 2.5);

        // Verify live objectives start Pending (Houbei still alive) -> then sink Red Houbei and verify Completed + Grade!
        var killObj = runtime.Objectives.States.FirstOrDefault(s => s.Spec.Id == "o_kill");
        bool pendingWhileAlive = killObj != null && killObj.Status == ObjectiveStatus.Pending;

        // Verify baseline ammo accounting didn't penalize pre-expended AmmoShare=0.75
        var preReport = runtime.Grader.EvaluateLive();
        bool baselineClean = preReport.Metrics.Sm6Expended == 0 && preReport.Metrics.NsmExpended == 0;

        if (redHoubei != null)
            redHoubei.Sunk = true;
        await Frames(tree, 2);
        runtime.Objectives.EvaluateNow(runtime.ElapsedSec, 0.1f);
        var postReport = runtime.FinalizeAndGrade();

        Check(pendingWhileAlive && killObj.Status == ObjectiveStatus.Completed,
            $"ObjectiveEvaluator tracked DestroyUnitOrClass Pending -> Completed upon Houbei sink");
        Check(baselineClean && postReport.Metrics.MissionResult == MissionResult.Victory && postReport.TotalScore >= 85f,
            $"DoctrineGrader evaluated final sortie cleanly: {postReport.FormatSummary()}");

        Engine.TimeScale = 1.0;
        world.GetParent()?.RemoveChild(world);
        world.QueueFree();
        ScenarioLoader.RestoreDefaultRulesAndState();
        await Frames(tree, 2);

        // 3-iteration CoaBatchRunner via --coa-scenario path
        var coa = await CoaBatchRunner.RunScenarioBatchAsync(
            tree,
            runs: 3,
            scenarioPath: TempScenarioPath,
            baseSeed: 4040,
            simDurationSec: 2.5f,
            timeScale: 20.0);

        bool batchOk = coa != null
            && coa.Runs == 3
            && coa.Iterations.Count == 3
            && coa.ObjectivesTotal == 3
            && coa.MeanGradeScore >= 0f && coa.MeanGradeScore <= 100f
            && coa.MeanFuelRemainingPct > 0f && coa.MeanFuelRemainingPct <= 100f
            && coa.ToJson().Contains("MeanGradeScore")
            && coa.ToCsv().Contains("SUMMARY,3");
        Check(batchOk,
            $"CoaBatchRunner 3-iteration --coa-scenario batch valid (WinRate={coa?.WinRate * 100f:0}%, MeanGrade={coa?.MeanGrade} {coa?.MeanGradeScore:0.0}/100, MeanFuel={coa?.MeanFuelRemainingPct:0.0}%)");

        // Verify ZERO state leak after batch completion
        bool cleanAfterBatch = Ship.All.Count == 0
            && TrackFiles.Of(0).Count == 0
            && BearingTrackFiles.Of(0).Count == 0
            && ScenarioRuntime.Current == null
            && !RoeRules.Load().Enforced
            && !SonarRules.Load().PassiveSonarBearingOnly
            && !OpforRules.Load().Enabled;
        Check(cleanAfterBatch,
            "Zero state leak between/after CoaBatchRunner iterations (registries & default rules clean)");
    }

    private static async Task Frames(SceneTree tree, int n = 2)
    {
        for (int i = 0; i < n; i++)
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
    }

    private static async Task WaitGame(SceneTree tree, double gameSeconds)
    {
        double elapsed = 0.0;
        ulong guard = Time.GetTicksMsec() + 30000;
        while (elapsed < gameSeconds && Time.GetTicksMsec() < guard)
        {
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
            elapsed += tree.Root.GetProcessDeltaTime();
        }
    }
}
