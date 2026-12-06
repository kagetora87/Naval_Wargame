using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using NavalWargame.Aircraft;
using NavalWargame.Aircraft.Airbase;
using NavalWargame.Sensors.Emcon;
using NavalWargame.Sensors.Esm;
using NavalWargame.Sensors.Link;
using NavalWargame.Sensors.Radar;
using NavalWargame.Ships;
using NavalWargame.Ships.Logistics;
using NavalWargame.Ships.Vision;
using NavalWargame.Vehicles;
using NavalWargame.Vehicles.Eabo;
using NavalWargame.Vehicles.Gator;
using NavalWargame.Weapons.Decoys;
using NavalWargame.World;
using NavalWargame.World.Scenarios;
using NavalWargame.World.Theater;

namespace NavalWargame.Dev.Assets;

/// <summary>
/// Headless verification gate (--asset-wiring-selftest) for Pass B injected assets:
///   1. gator_system.gltf + GatorVehicle + TPS-80 G/ATOR + EmitterRegistry + EMCON + CEC/TrackFiles
///   2. shahed_launcher.gltf + ShahedLauncherVehicle + shahed136.gltf SwarmLauncher + EaboShootAndScoot
///   3. fuel_tanker_6x6.gltf &amp; munitions_truck_6x6.gltf + SupportResupplyVehicle + RoadNavigator delivery
///   4. mv22.gltf + Mv22Aircraft nacelle tilt (0 deg hover &lt;-&gt; -90 deg cruise) + EABO shuttle
///   5. ScenarioLoader ClassId instantiation for gator, shahed_launcher, fuel_tanker, munitions_truck, mv22.
/// </summary>
public static class AssetWiringSelfTest
{
    private const string WarshipHull = "res://ships/hulls/placeholder_warship/placeholder_warship_hull.tres";
    private const string WarshipMob = "res://ships/mobility/placeholder_warship_mobility.tres";
    private const string WarshipVision = "res://ships/vision/classes/placeholder_warship_vision.tres";
    private const string WarshipRadar = "res://sensors/radar/classes/placeholder_warship_radar.tres";

    private static int _fails;

    public static async void Run(SceneTree tree)
    {
        _fails = 0;
        GD.Print("=== PASS B ASSET WIRING SELFTEST (--asset-wiring-selftest) ===");
        Node root = tree.CurrentScene ?? tree.Root;
        Node3D stage = null;

        var rr = RadarRules.Load();
        bool prevRadarEnabled = rr.Enabled;
        int prevConfirmHits = rr.ConfirmHits;

        try
        {
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);

            VerifyResourcesAndRigs();

            ScenarioLoader.ResetSimulationState();
            LogisticsRules.SetOverride(new LogisticsRules { EnforceFuelAndAmmo = false, SiteMinOperational = 0.25f });
            EaboRules.SetOverride(new EaboRules
            {
                AutoScootAfterSalvo = true,
                SiteArrivalRadiusM = 200f,
                PackTimeSec = 1.5f,
                ScootSafeDistanceM = 300f,
            });
            AirWingRules.SetOverride(new AirWingRules { EnforceFuelAndDeckOps = false });
            EmconRules.SetOverride(new EmconRules { Enabled = true });
            CecRules.SetOverride(new CecRules { EnforceHorizonAndChannels = true });
            rr.Enabled = true;
            rr.ConfirmHits = 1;

            stage = new Node3D { Name = "AssetWiringSelfTestStage" };
            root.AddChild(stage);

            var terrain = new TerrainWorld { Name = "TerrainWorld", Visible = false };
            stage.AddChild(terrain);
            terrain.Generate(11);
            TerrainWorld.GroundHeightOverride = xz => terrain.HeightAt(xz);
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);

            VerifyGator(stage);
            VerifyShahedLauncher(stage, terrain);
            VerifySupportConvoy(stage, terrain);
            VerifyMv22TiltrotorAndShuttle(stage);
            VerifyScenarioLoaderRegistration(stage);

            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        }
        catch (Exception ex)
        {
            Fail($"Unhandled exception: {ex}");
        }
        finally
        {
            TerrainWorld.GroundHeightOverride = null;
            rr.Enabled = prevRadarEnabled;
            rr.ConfirmHits = prevConfirmHits;

            if (stage != null && GodotObject.IsInstanceValid(stage))
            {
                stage.GetParent()?.RemoveChild(stage);
                stage.QueueFree();
            }
            LogisticsRules.SetOverride(null);
            EaboRules.SetOverride(null);
            AirWingRules.SetOverride(null);
            EmconRules.SetOverride(null);
            CecRules.SetOverride(null);
            ScenarioLoader.ResetSimulationState();
        }

        if (_fails == 0)
            GD.Print("[PASS] AssetWiringSelfTest PASSED (0 failures).");
        else
            GD.PrintErr($"[FAIL] AssetWiringSelfTest FAILED ({_fails} failure(s)).");

        GameQuit.Request(tree, _fails == 0 ? 0 : 1);
    }

    private static void VerifyResourcesAndRigs()
    {
        Check(ResourceLoader.Exists(GatorSettings.DefaultPath), "gator_settings.tres exists");
        var gs = GatorSettings.Load();
        Check(gs != null && gs.RadarFile == "res://sensors/radar/sets/tps80_gator.tres", "GatorSettings points to tps80_gator.tres");

        var tps80 = ResourceLoader.Load<RadarSettings>("res://sensors/radar/sets/tps80_gator.tres");
        Check(tps80 != null && tps80.ShortName == "TPS-80 G/ATOR", "tps80_gator.tres loaded");

        var esm = ResourceLoader.Load<EmitterLibrary>("res://sensors/esm/emitters/tps80_gator.tres");
        Check(esm != null && esm.EmitterId == "TPS-80 G/ATOR", "ESM emitter library entry for TPS-80 loaded");

        Check(ResourceLoader.Exists(Mv22Settings.DefaultPath), "mv22_settings.tres exists");
        var mvSettings = Mv22Settings.Load();
        Check(mvSettings != null && mvSettings.ModelPath == "res://assets/aircraft/mv22/mv22.gltf", "Mv22Settings loaded");

        Check(ResourceLoader.Exists(DecoyDroneSettings.Shahed136Path), "shahed136.tres exists");
        var shahedSettings = DecoyDroneSettings.Load(DecoyDroneSettings.Shahed136Path);
        Check(shahedSettings != null && shahedSettings.ModelPath == DecoyDroneSettings.Shahed136ModelPath, "shahed136.tres points to shahed136.gltf");

        var owa = DecoyDroneSettings.Load(DecoyDroneSettings.OwaDronePath);
        Check(owa != null && owa.ModelPath == DecoyDroneSettings.Shahed136ModelPath, "owa_drone.tres points to shahed136.gltf");

        CheckGltfNodes("res://assets/vehicles/gator/gator_system.gltf", "Radar_Azimuth_Pivot", "Radar_Elevation_Pivot", "Outrigger_FL");
        CheckGltfNodes("res://assets/vehicles/shahed_launcher/shahed_launcher.gltf", "NLU_Elev", "Drone_Slot_1", "Drone_Slot_5", "Roof_Panel_1");
        CheckGltfNodes(SupportResupplyVehicle.FuelTankerModelPath, "Wheel_FL_Train", "Wheel_L1_Roll", "Wheel_L3_Roll");
        CheckGltfNodes(SupportResupplyVehicle.MunitionsTruckModelPath, "Crane_Train", "Wheel_FL_Train", "Wheel_L3_Roll");
        CheckGltfNodes("res://assets/aircraft/mv22/mv22.gltf", "Nacelle_L", "Nacelle_R", "Rotor_Hub_L", "Rotor_Hub_R", "Ramp_Aft_Lower");
        CheckGltfNodes(DecoyDroneSettings.Shahed136ModelPath, "Booster_RATO", "Propeller", "Exhaust_Engine");
    }

    private static void CheckGltfNodes(string path, params string[] expectedNodes)
    {
        Check(ResourceLoader.Exists(path), $"glTF exists: {path}");
        if (!ResourceLoader.Exists(path) || GD.Load<PackedScene>(path) is not PackedScene ps) return;
        var root = ps.Instantiate<Node3D>();
        foreach (string n in expectedNodes)
            Check(root.FindChild(n, true, false) != null, $"{path} contains rig node '{n}'");
        root.Free();
    }

    private static void VerifyGator(Node3D stage)
    {
        var box = new Node3D { Name = "GatorTest" };
        stage.AddChild(box);

        var candidates = (TheaterSiteRegistry.Current?.Sites ?? new List<TheaterSite>())
            .Where(s => s.Side == 0 && TerrainWorld.SampleGroundHeight(s.Pos) > 1f)
            .OrderByDescending(s => s.Kind == TerrainGenerator.SiteKind.Radar || s.Kind == TerrainGenerator.SiteKind.Plateau)
            .ThenByDescending(s => TerrainWorld.SampleGroundHeight(s.Pos))
            .ToList();

        var vision = VisionRules.Load();
        Vector3 gatorPos = new(0f, 45f, 4000f);
        Vector3 clearDir = Vector3.Forward;
        bool foundSightline = false;

        bool TryCoastalProbe(Vector2 xz, out Vector3 foundPos, out Vector3 foundDir)
        {
            float cy = TerrainWorld.SampleGroundHeight(xz);
            foundPos = new Vector3(xz.X, cy, xz.Y);
            foundDir = Vector3.Forward;
            if (cy < 12f) return false;
            for (int k = 0; k < 24; k++)
            {
                float ang = k * MathF.Tau / 24f;
                Vector3 dir = new(MathF.Sin(ang), 0f, -MathF.Cos(ang));
                Vector3 shootProbe = (foundPos + dir * 4000f) with { Y = 0f };
                Vector3 redProbe = (foundPos + dir * 14000f) with { Y = 0f };
                if (TerrainWorld.SampleGroundHeight(new Vector2(shootProbe.X, shootProbe.Z)) > -2f) continue;
                if (TerrainWorld.SampleGroundHeight(new Vector2(redProbe.X, redProbe.Z)) > -2f) continue;
                if (Sight.LandBetween(vision, null, foundPos, cy + 6.4f, shootProbe, 12f)) continue;
                if (Sight.LandBetween(vision, null, foundPos, cy + 6.4f, redProbe, 0f)) continue;
                foundDir = dir;
                return true;
            }
            return false;
        }

        foreach (var cand in candidates)
        {
            if (TryCoastalProbe(cand.Pos, out gatorPos, out clearDir))
            {
                foundSightline = true;
                break;
            }
            // Also probe ridgelines within 1.5 km of Blue coastal sites
            for (float r = 250f; r <= 1500f && !foundSightline; r += 250f)
            {
                for (int k = 0; k < 12; k++)
                {
                    Vector2 offset = Vector2.FromAngle(k * MathF.Tau / 12f) * r;
                    if (TryCoastalProbe(cand.Pos + offset, out gatorPos, out clearDir))
                    {
                        foundSightline = true;
                        break;
                    }
                }
            }
            if (foundSightline) break;
        }

        Check(foundSightline, "Selected unobstructed coastal ridge site for G/ATOR test");

        var gator = new GatorVehicle
        {
            Name = "GATOR-TEST",
            Side = 0,
            World = box,
            Position = gatorPos,
        };
        box.AddChild(gator);
        gator.GlobalPosition = gatorPos;
        gator.DeployImmediate();

        // Friendly ship within Link 16 / CEC range without organic radar (blind without G/ATOR CEC cue)
        Vector3 shooterPos = (gatorPos + clearDir * 4000f) with { Y = 0f };
        var blueShooter = SpawnTestShip(box, "BLUE-CEC-SHOOTER", 0, shooterPos, attachRadar: false);
        blueShooter.Link16Enabled = true;

        // Offshore hostile target 14 km along clear sea bearing (inside both radar horizon and TPS-80 cover)
        Vector3 redPos = (gatorPos + clearDir * 14000f) with { Y = 0f };
        var redShip = SpawnTestShip(box, "RED-TARGET-GATOR", 1, redPos);

        var activeEmitters = EmitterRegistry.Refresh();
        Check(activeEmitters.Any(e => e.Side == 0 && e.Owner == gator && e.EmitterId == "TPS-80 G/ATOR"),
            "GatorVehicle radiates TPS-80 G/ATOR in EmitterRegistry when deployed");
        Check(gator.FindChild("Radar_Azimuth_Pivot", true, false) is Node3D az && GodotObject.IsInstanceValid(az),
            "GatorVehicle instantiates gator_system.gltf azimuth pivot");

        for (int i = 0; i < 60; i++)
            StepSubtree(box, 0.25f);

        Check(gator.Scans > 0, $"GatorVehicle executes TPS-80 scans (scans={gator.Scans})");
        Check(TrackFiles.Of(0).Count > 0, "GatorVehicle TPS-80 feeds TrackFiles for Blue side");
        var cec = CecNetwork.CanFireControlAt(blueShooter, redShip.GlobalPosition);
        Check(cec.allowed && cec.viaCec, $"CecNetwork allows fire control via G/ATOR CEC cue ({cec.reason})");

        EmconController.For(gator).SetState(EmconState.Alpha);
        var afterAlpha = EmitterRegistry.Refresh();
        Check(!gator.RadarWorking, "EMCON Alpha disables GatorVehicle RadarWorking");
        Check(!afterAlpha.Any(e => e.Owner == gator && e.EmitterId == "TPS-80 G/ATOR"),
            "EMCON Alpha removes GatorVehicle radar from EmitterRegistry");

        FreeStageChild(stage, box);
    }

    private static void VerifyShahedLauncher(Node3D stage, TerrainWorld terrain)
    {
        var box = new Node3D { Name = "ShahedTest" };
        stage.AddChild(box);

        var redSites = TheaterSiteRegistry.Current?.Sites
            .Where(s => s.Side == 1)
            .OrderByDescending(s => TerrainWorld.SampleGroundHeight(s.Pos))
            .ToList() ?? new List<TheaterSite>();
        var redSite = redSites.FirstOrDefault();
        Vector3 spawnPos = redSite != null
            ? RoadNavigator.ResolveLandPointForSite(redSite, terrain.Roads)
            : new Vector3(2000f, 15f, -2000f);

        var blueShip = SpawnTestShip(box, "BLUE-TARGET-SHAHED", 0, new Vector3(spawnPos.X + 4000f, 0f, spawnPos.Z - 4000f));

        var slv = new ShahedLauncherVehicle
        {
            Name = "RED-SHAHED-1",
            Side = 1,
            World = box,
            Position = spawnPos,
        };
        box.AddChild(slv);
        slv.PlaceOnRoad(spawnPos, 0f);
        slv.ShootAndScoot.AutoScootOverride = true;

        int initialReady = slv.ReadyCount;
        Check(initialReady == 5, $"ShahedLauncherVehicle starts with 5 stowed Shahed-136 rails (got {initialReady})");

        bool queued = slv.QueueWaveMission(blueShip, count: 3);
        Check(queued, "ShahedLauncherVehicle accepted QueueWaveMission");

        for (int i = 0; i < 120; i++)
            StepSubtree(box, 0.2f);

        Check(slv.ReadyCount <= 2, $"ShahedLauncherVehicle fired wave via SwarmLauncher (remaining={slv.ReadyCount})");
        Check(DecoyDrone.All.Any(d => GodotObject.IsInstanceValid(d) && d.LaunchSide == 1),
            "Shahed-136 DecoyDrone instances spawned in flight");
        Check(slv.ShootAndScoot.CounterBatteryExposure01 > 0f || slv.ShootAndScoot.HasActiveExposure || slv.ShootAndScoot.ScootsCompleted > 0,
            $"ShahedLauncherVehicle triggered EaboShootAndScoot exposure ({slv.ShootAndScoot.CounterBatteryExposure01:0.00})");
        Check(slv.ShootAndScoot.State != EaboScootState.Idle || slv.ShootAndScoot.ScootsCompleted >= 1 || slv.DriveRoute.Count > 0,
            $"ShahedLauncherVehicle entered scoot loop (state={slv.ShootAndScoot.State}, scoots={slv.ShootAndScoot.ScootsCompleted})");

        FreeStageChild(stage, box);
    }

    private static void VerifySupportConvoy(Node3D stage, TerrainWorld terrain)
    {
        var box = new Node3D { Name = "SupportConvoyTest" };
        stage.AddChild(box);

        TheaterSite srcSite = null;
        TheaterSite dstSite = null;
        var sites = TheaterSiteRegistry.Current?.Sites ?? new List<TheaterSite>();
        for (int i = 0; i < sites.Count && srcSite == null; i++)
        {
            var a = sites[i];
            if (a.Side != 0) continue;
            for (int j = 0; j < sites.Count; j++)
            {
                if (i == j) continue;
                var b = sites[j];
                if (b.Landmass != a.Landmass) continue;
                if (a.Pos.DistanceTo(b.Pos) < 250f) continue;
                var path = RoadNavigator.PlanPath(
                    RoadNavigator.ResolveLandPointForSite(a, terrain.Roads),
                    RoadNavigator.ResolveLandPointForSite(b, terrain.Roads),
                    terrain.Roads);
                if (path != null && path.Count >= 2)
                {
                    srcSite = a;
                    dstSite = b;
                    break;
                }
            }
        }

        Check(srcSite != null && dstSite != null, "Found same-island connected source & destination TheaterSites for support convoy");
        if (srcSite == null || dstSite == null) { FreeStageChild(stage, box); return; }

        dstSite.MaxFuelTons = 100f;
        dstSite.FuelTons = 10f;
        srcSite.FuelTons = 100f;
        srcSite.VlsStocks.Nsm = 20;

        Vector3 startPt = RoadNavigator.ResolveLandPointForSite(srcSite, terrain.Roads);

        var nmesis = new NmesisVehicle
        {
            Name = "NMESIS-RESUPPLY-TARGET",
            Side = 0,
            World = box,
            Position = dstSite.WorldPos,
        };
        box.AddChild(nmesis);
        nmesis.PlaceOnRoad(RoadNavigator.ResolveLandPointForSite(dstSite, terrain.Roads), 0f);
        nmesis.ExpendCanisters(2);
        int beforeCanisters = nmesis.ReadyCount;

        var fuelTruck = new SupportResupplyVehicle
        {
            Name = "FUEL-TANKER-01",
            Side = 0,
            World = box,
            Variant = SupportTruckVariant.FuelTanker,
            TransferDurationSec = 1.0f,
            Position = startPt,
        };
        var munTruck = new SupportResupplyVehicle
        {
            Name = "MUNITIONS-TRUCK-01",
            Side = 0,
            World = box,
            Variant = SupportTruckVariant.MunitionsTruck,
            TransferDurationSec = 1.0f,
            Position = startPt,
        };
        box.AddChild(fuelTruck);
        box.AddChild(munTruck);
        fuelTruck.PlaceOnRoad(startPt, 0f);
        munTruck.PlaceOnRoad(startPt, 0f);

        Check(fuelTruck.FindChild("FuelTankerModel", true, false) is Node3D ftm && Mathf.Abs(ftm.RotationDegrees.Y - 180f) < 1f,
            "Fuel tanker model rotated +180 deg to align cab along -Z forward");
        Check(munTruck.FindChild("Crane_Train", true, false) is Node3D,
            "Munitions truck instantiated with Crane_Train node");

        Check(fuelTruck.OrderResupplyRun(srcSite, dstSite, roads: terrain.Roads), "FuelTanker routed along RoadNavigator");
        Check(munTruck.OrderResupplyRun(srcSite, dstSite, roads: terrain.Roads), "MunitionsTruck routed along RoadNavigator");

        for (int i = 0; i < 600 && (fuelTruck.DeliveriesCompleted == 0 || munTruck.DeliveriesCompleted == 0); i++)
            StepSubtree(box, 0.25f);

        Check(fuelTruck.DeliveriesCompleted >= 1 && dstSite.FuelTons > 10f,
            $"FuelTanker delivered JP-8 along road route (FuelTons 10 -> {dstSite.FuelTons:0.0}t)");
        Check(munTruck.DeliveriesCompleted >= 1 && nmesis.ReadyCount > beforeCanisters,
            $"MunitionsTruck reloaded nearby NMESIS ({beforeCanisters} -> {nmesis.ReadyCount} ready)");

        FreeStageChild(stage, box);
    }

    private static void VerifyMv22TiltrotorAndShuttle(Node3D stage)
    {
        var box = new Node3D { Name = "Mv22Test" };
        stage.AddChild(box);

        var sites = TheaterSiteRegistry.Current?.Sites ?? new List<TheaterSite>();
        var src = sites.FirstOrDefault(s => s.Side == 0);
        var dst = sites
            .Where(s => s != src && s.Pos.DistanceTo(src?.Pos ?? Vector2.Zero) > 2600f)
            .OrderBy(s => s.Pos.DistanceTo(src?.Pos ?? Vector2.Zero))
            .FirstOrDefault();

        src ??= new TheaterSite { Name = "Alpha Depot", Side = 0, Pos = new Vector2(0f, 0f), HeightY = 12f, MaxHp = 100f, Hp = 100f, FuelTons = 50f, MaxFuelTons = 100f };
        dst ??= new TheaterSite { Name = "Bravo Pier", Side = 0, Pos = new Vector2(0f, -4500f), HeightY = 8f, MaxHp = 100f, Hp = 100f, FuelTons = 2f, MaxFuelTons = 50f };

        src.FuelTons = MathF.Max(src.FuelTons, 30f);
        src.VlsStocks.Nsm = Math.Max(src.VlsStocks.Nsm, 10);
        dst.MaxFuelTons = MathF.Max(dst.MaxFuelTons, 50f);
        dst.FuelTons = 1f;
        int dstNsmBefore = dst.VlsStocks.Nsm;

        var mv22 = new Mv22Aircraft
        {
            Name = "OSPREY-01",
            Callsign = "VMM-262-01",
            Side = 0,
            World = box,
            StartInHover = true,
            Position = new Vector3(src.Pos.X, src.HeightY + 35f, src.Pos.Y),
        };
        box.AddChild(mv22);
        mv22.GlobalPosition = new Vector3(src.Pos.X, src.HeightY + 35f, src.Pos.Y);

        Check(NavalWargame.Aircraft.Aircraft.All.Contains(mv22), "Mv22Aircraft inherits Aircraft and registers in Aircraft.All");
        Check(mv22.IsVerticalHoverPose, $"Mv22Aircraft starts in vertical hover pose (tilt01={mv22.NacelleTilt01:0.00})");
        var nacL = mv22.FindChild("Nacelle_L", true, false) as Node3D;
        Check(nacL != null && Mathf.Abs(nacL.Rotation.X) < 0.05f, "Initial hover Nacelle_L rotation.X ~ 0 deg");

        Check(mv22.OrderShuttle(src, dst, fuelTons: 3.0f, canisters: 2), "Mv22Aircraft accepted inter-island OrderShuttle");

        bool sawCruiseConversion = false;
        for (int i = 0; i < 1400 && mv22.ShuttlesCompleted == 0; i++)
        {
            StepSubtree(box, 0.25f);
            if (mv22.ShuttleState == Mv22ShuttleState.Transiting && mv22.NacelleTilt01 >= 0.85f && mv22.Speed >= 95f)
                sawCruiseConversion = true;
        }

        Check(sawCruiseConversion, "Mv22Aircraft converted nacelles to horizontal cruise (-90 deg) during transit leg");
        Check(mv22.ShuttlesCompleted >= 1, $"Mv22Aircraft completed EABO cargo shuttle (shuttles={mv22.ShuttlesCompleted})");
        Check(mv22.NacelleTilt01 <= 0.25f && nacL != null && Mathf.Abs(nacL.Rotation.X) < Mathf.DegToRad(25f),
            $"Mv22Aircraft converted back to vertical hover at landing pad (tilt01={mv22.NacelleTilt01:0.00})");
        Check(dst.FuelTons > 1f && dst.VlsStocks.Nsm > dstNsmBefore,
            $"Mv22Aircraft delivered fuel ({dst.FuelTons:0.0}t) & canisters ({dstNsmBefore}->{dst.VlsStocks.Nsm})");

        FreeStageChild(stage, box);
    }

    private static void VerifyScenarioLoaderRegistration(Node3D stage)
    {
        var def = new ScenarioDefinition
        {
            Meta = new ScenarioMeta { Title = "Pass B Wiring Probe" },
            Environment = new ScenarioEnvironment { GenerateTerrain = false },
            Ruleset = new RulesetConfig { OpforEnabled = false, SatvulEnabled = false },
            Units = new List<UnitSpawnSpec>
            {
                new() { Id = "u_gator", ClassId = "gator", Callsign = "GATOR-SPEC", Side = 0, Position = new Vector3(100, 15, 100) },
                new() { Id = "u_shahed", ClassId = "shahed_launcher", Callsign = "SHAHED-SPEC", Side = 1, Position = new Vector3(500, 15, 500) },
                new() { Id = "u_fuel", ClassId = "fuel_tanker", Callsign = "TANKER-SPEC", Side = 0, Position = new Vector3(200, 15, 100) },
                new() { Id = "u_ammo", ClassId = "munitions_truck", Callsign = "AMMO-SPEC", Side = 0, Position = new Vector3(300, 15, 100) },
                new() { Id = "u_mv22", ClassId = "mv22", Callsign = "OSPREY-SPEC", Side = 0, Position = new Vector3(0, 1200, 0), LoadoutPath = NavalWargame.Aircraft.Loadouts.AircraftLoadout.AewCecRelayPath },
            },
        };

        var rt = ScenarioLoader.LoadFromDefinition(def, stage, new ScenarioLoadOptions
        {
            SkipTerrainGeneration = true,
            SpawnProceduralFixedRadars = false,
            OpforEnabledOverride = false,
        });

        Check(rt != null, "ScenarioLoader built runtime for all 5 Pass B ClassIds");
        Check(GatorVehicle.All.Any(g => g.Name == "GATOR-SPEC"), "ScenarioLoader spawned GatorVehicle for 'gator'");
        Check(ShahedLauncherVehicle.All.Any(s => s.Name == "SHAHED-SPEC"), "ScenarioLoader spawned ShahedLauncherVehicle for 'shahed_launcher'");
        Check(SupportResupplyVehicle.All.Count(t => t.Variant == SupportTruckVariant.FuelTanker && t.Name == "TANKER-SPEC") == 1,
            "ScenarioLoader spawned FuelTanker SupportResupplyVehicle for 'fuel_tanker'");
        Check(SupportResupplyVehicle.All.Count(t => t.Variant == SupportTruckVariant.MunitionsTruck && t.Name == "AMMO-SPEC") == 1,
            "ScenarioLoader spawned MunitionsTruck SupportResupplyVehicle for 'munitions_truck'");
        Check(Mv22Aircraft.All.Any(m => m.Callsign == "OSPREY-SPEC"), "ScenarioLoader spawned Mv22Aircraft for 'mv22'");
    }

    private static Ship SpawnTestShip(Node parent, string name, int side, Vector3 pos, bool attachRadar = true)
    {
        var s = new Ship
        {
            Name = name,
            Side = side,
            Length = 155.3f,
            Beam = 20.1f,
            Draft = 6.6f,
            HullClassPath = WarshipHull,
            MobilityPath = WarshipMob,
            VisionPath = attachRadar ? WarshipVision : "",
            RadarPath = attachRadar ? WarshipRadar : "",
            Position = pos with { Y = 0f },
        };
        parent.AddChild(s);
        s.GlobalPosition = pos with { Y = 0f };
        return s;
    }

    private static void FreeStageChild(Node3D stage, Node3D child)
    {
        if (child == null || !GodotObject.IsInstanceValid(child)) return;
        stage?.RemoveChild(child);
        child.QueueFree();
    }

    private static void StepSubtree(Node root, float dt)
    {
        if (root == null || !GodotObject.IsInstanceValid(root)) return;
        root._Process(dt);
        int count = root.GetChildCount();
        for (int i = 0; i < count; i++)
            StepSubtree(root.GetChild(i), dt);
    }

    private static void Check(bool cond, string label)
    {
        if (cond)
        {
            GD.Print($"  [OK]   {label}");
        }
        else
        {
            _fails++;
            GD.PrintErr($"  [FAIL] {label}");
        }
    }

    private static void Fail(string msg)
    {
        _fails++;
        GD.PrintErr($"  [FAIL] {msg}");
    }
}
