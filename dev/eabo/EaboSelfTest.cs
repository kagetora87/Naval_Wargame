using System;
using System.Threading.Tasks;
using Godot;
using NavalWargame.Sensors.Link;
using NavalWargame.Sensors.Radar;
using NavalWargame.Ships;
using NavalWargame.Ships.Logistics;
using NavalWargame.Ships.Mobility;
using NavalWargame.Vehicles;
using NavalWargame.Vehicles.Eabo;
using NavalWargame.Weapons;
using NavalWargame.World;
using NavalWargame.World.Theater;

namespace NavalWargame.Dev.Eabo;

/// <summary>
/// Headless verification for Theater Campaign Phase 2 (EABO Road Shoot-and-Scoot, Depot Canister
/// Reload, Inter-Island LCU/LCAC Shuttle, and Operational Fixed Radar COGs):
///   `godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --eabo-fill`
///   `godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --eabo-selftest`
/// </summary>
public static class EaboSelfTest
{
    private const string WarshipRadar = "res://sensors/radar/classes/placeholder_warship_radar.tres";
    private const string WarshipMob = "res://ships/mobility/placeholder_warship_mobility.tres";

    private static int _fails;

    private static void Check(bool ok, string what)
    {
        GD.Print($"{(ok ? "  ok  " : "  FAIL")} {what}");
        if (!ok) _fails++;
    }

    public static void Fill(SceneTree tree)
    {
        DirAccess.MakeDirRecursiveAbsolute("res://vehicles/eabo");
        if (!ResourceLoader.Exists(EaboRules.Path))
        {
            var r = new EaboRules { AutoScootAfterSalvo = false };
            ResourceSaver.Save(r, EaboRules.Path);
        }
        else if (ResourceLoader.Load<EaboRules>(EaboRules.Path) is { } loaded)
        {
            loaded.AutoScootAfterSalvo = false;
            ResourceSaver.Save(loaded, EaboRules.Path);
        }

        foreach (var f in Tuning.TuningCatalog.Discover())
            if (f.Path == EaboRules.Path)
                GD.Print($"fill {f.Path}: {f.Save()}");

        GameQuit.Request(tree);
    }

    public static async void Run(SceneTree tree)
    {
        _fails = 0;
        var defaultRules = EaboRules.Load();
        var cond = (ConditionsSettings)ConditionsSettings.Load().Duplicate();
        cond.SeaStateFromWind = false;
        cond.SeaState = 2;
        cond.TimeOfDay = 12f;
        cond.HoursPerMinute = 0f;
        cond.WeatherFile = "res://world/conditions/weather/clear.tres";
        Conditions.Use(cond);

        if (tree.CurrentScene != null)
            tree.CurrentScene.ProcessMode = Node.ProcessModeEnum.Disabled;

        try
        {
            PartA(defaultRules);
            await PartB(tree, cond);

            GD.Print("\n--- Readout ---");
            GD.Print($"\n[{defaultRules.DisplayName}]\n{defaultRules.Readout()}");
        }
        catch (Exception e)
        {
            GD.Print("  FAIL exception: " + e);
            _fails++;
        }
        finally
        {
            EaboRules.SetOverride(null);
            LogisticsRules.SetOverride(null);
            RoadNavigator.InvalidateCache();
            TheaterSiteRegistry.Clear();
            TrackFiles.Clear();
            Conditions.Use(null);
            Engine.TimeScale = 1.0;
        }

        GD.Print(_fails == 0 ? "EABO SELFTEST PASS" : $"EABO SELFTEST FAILED ({_fails})");
        GameQuit.Request(tree, _fails == 0 ? 0 : 1);
    }

    // -------------------------------------------------------------------------
    // Part A: Pure Rules (Exposure spike/clear, FixedRadar horizon & threshold, Shuttle sea state)
    // -------------------------------------------------------------------------
    private static void PartA(EaboRules rules)
    {
        GD.Print("--- A: pure EABO rules ---");

        Check(ResourceLoader.Exists(EaboRules.Path) && !rules.AutoScootAfterSalvo,
            $"eabo_rules.tres loads with AutoScootAfterSalvo={rules.AutoScootAfterSalvo} (backward-compatible default)");

        // 1. Exposure spike on fire and clearance beyond ScootSafeDistanceM
        Vector3 launchPos = new(1000f, 50f, 1000f);
        float nearExp = EaboShootAndScoot.EvaluateExposure(launchPos + new Vector3(400f, 0f, 0f), launchPos, 1.0f, rules);
        float safeExp = EaboShootAndScoot.EvaluateExposure(launchPos + new Vector3(rules.ScootSafeDistanceM + 50f, 0f, 0f), launchPos, 1.0f, rules);
        Check(Mathf.IsEqualApprox(nearExp, 1.0f, 0.01f) && safeExp == 0f,
            $"counter-battery exposure stays 1.0 at 400 m and clears to 0.0 beyond {rules.ScootSafeDistanceM:0} m");

        // 2. FixedRadarSite horizon advantage vs sea-level ship radar & shutdown threshold
        float shipHzKm = FixedRadarSite.ComputeRadarHorizonKm(25f, 25f);
        float siteHzKm = FixedRadarSite.ComputeRadarHorizonKm(600f + rules.FixedRadarTowerHeightM, 25f);
        Check(siteHzKm > shipHzKm * 2.5f,
            $"600 m shoulder FixedRadarSite horizon ({siteHzKm:0.0} km) greatly exceeds 25 m ship radar ({shipHzKm:0.0} km)");
        Check(FixedRadarSite.IsOperationalAt(0.35f, rules) && !FixedRadarSite.IsOperationalAt(0.34f, rules),
            $"FixedRadarSite online at 0.35 and shuts down below {rules.FixedRadarMinOperational:0.00}");

        // 3. LandingCraft sea-state gate
        Check(LandingCraft.CanOperateInSeaState(rules.MaxLandingSeaState, rules)
              && !LandingCraft.CanOperateInSeaState(rules.MaxLandingSeaState + 1, rules),
            $"LandingCraft operates at Sea State {rules.MaxLandingSeaState} and halts at Sea State {rules.MaxLandingSeaState + 1}");
    }

    // -------------------------------------------------------------------------
    // Part B: Live Procedural Theatre (Seed 11, x15 time)
    // -------------------------------------------------------------------------
    private static async Task PartB(SceneTree tree, ConditionsSettings cond)
    {
        GD.Print("--- B: live procedural theatre (seed 11, x15 time) ---");

        var eabo = new EaboRules
        {
            AutoScootAfterSalvo = true,
            RoadSpeedKph = 120f,    // brisk road march for fast headless verification
            OffRoadSpeedKph = 90f,
            PackTimeSec = 30f,
            CanisterReloadSec = 40f,
            ScootSafeDistanceM = 800f,
            SiteArrivalRadiusM = 160f,
            LcuTransitSpeedKn = 12f,
            LcacTransitSpeedKn = 35f,
            MaxLandingSeaState = 4,
            FixedRadarMinOperational = 0.35f,
            FixedRadarPowerMultiplier = 30f,
        };
        var logRules = new LogisticsRules
        {
            EnforceFuelAndAmmo = false,
            LogisticsTimeScale = 0.05f,
        };
        EaboRules.SetOverride(eabo);
        LogisticsRules.SetOverride(logRules);

        var world = new Node3D { Name = "EaboLiveWorld" };
        tree.Root.AddChild(world);

        var terrain = new TerrainWorld { Name = "TerrainWorld", Visible = false };
        world.AddChild(terrain);
        terrain.Generate();

        var reg = TheaterSiteRegistry.Current;
        var aMissile1 = reg?.Find("A missile 1");
        var aMissile2 = reg?.Find("A missile 2");
        var aDepot = reg?.Find("A depot");
        var aPier = reg?.Find("A pier");
        var aRadar = reg?.Find("A radar");
        TheaterSite targetIslandSite = reg?.Find("D pier") ?? reg?.Find("C landing");

        Check(aMissile1 != null && aMissile2 != null && aDepot != null && aPier != null && aRadar != null && targetIslandSite != null,
            $"seed 11 resolved A missile 1/2, A depot, A pier, A radar, and shuttle target {targetIslandSite?.Name}");
        if (aMissile1 == null || aMissile2 == null || aDepot == null || aPier == null || aRadar == null || targetIslandSite == null)
        {
            world.QueueFree();
            await Frames(tree, 2);
            return;
        }

        // Verify road paths exist between A missile 1 -> A depot -> A missile 2
        var path1 = RoadNavigator.PlanSiteToSite(aMissile1, aDepot, terrain.Roads);
        var path2 = RoadNavigator.PlanSiteToSite(aDepot, aMissile2, terrain.Roads);
        Check(path1 != null && path1.Count >= 2 && path2 != null && path2.Count >= 2,
            $"RoadNavigator planned road paths A missile 1 -> A depot ({path1?.Count ?? 0} pts) -> A missile 2 ({path2?.Count ?? 0} pts)");

        // 1. NMESIS fires from A missile 1, packs up, follows Roads to A depot to reload, then moves to A missile 2
        var jltvCmd = new JltvVehicle { Name = "JLTV_Cmd_A", Side = 0, World = world };
        var nmesis = new NmesisVehicle { Name = "NMESIS_A1", Side = 0, World = world };
        world.AddChild(jltvCmd);
        world.AddChild(nmesis);
        await Frames(tree, 2);

        Vector3 pad1Pos = RoadNavigator.ResolveLandPointForSite(aMissile1, terrain.Roads);
        jltvCmd.PlaceOnRoad(pad1Pos + new Vector3(12f, 0f, 0f), 0f);
        nmesis.PlaceOnRoad(pad1Pos, 0f);

        int depotNsmBefore = aDepot.VlsStocks.Nsm;
        // Fire 2x BOL NSM salvo from A missile 1 (expending both canisters)
        bool queued = nmesis.QueueFireMission(null, 2, null, null, MissileLaunchMode.Bol, Vector3.Forward, 4000f, 60000f);
        Check(queued, "NMESIS queued 2x NSM salvo from A missile 1 with JLTV C2 link");

        Engine.TimeScale = 15.0;

        // Wait for salvo completion & exposure spike
        bool spiked = false;
        bool reloadedAtDepot = false;
        bool exposureCleared = false;
        bool arrivedAtPad2 = false;
        ulong guard = Time.GetTicksMsec() + 50000;
        while (Time.GetTicksMsec() < guard)
        {
            await WaitGame(tree, 1.5);
            var scoot = nmesis.ShootAndScoot;
            if (scoot.CounterBatteryExposure01 >= 0.9f) spiked = true;
            if (spiked && scoot.CounterBatteryExposure01 == 0f) exposureCleared = true;
            if (scoot.CanistersReloaded >= 2 && scoot.LastReloadSite == aDepot) reloadedAtDepot = true;
            if (reloadedAtDepot && scoot.ScootsCompleted >= 1 && aMissile2.DistanceToSite(nmesis.GlobalPosition) <= eabo.SiteArrivalRadiusM * 2f)
            {
                arrivedAtPad2 = true;
                break;
            }
        }

        Check(spiked && exposureCleared,
            $"NMESIS fired (exposure spiked) and cleared exposure to 0 after scooting > {eabo.ScootSafeDistanceM:0} m");
        Check(reloadedAtDepot && nmesis.ReadyCount == nmesis.MaxCells && aDepot.VlsStocks.Nsm == depotNsmBefore - 2,
            $"NMESIS followed Roads to A depot and reloaded 2 NSM canisters (depot NSM {depotNsmBefore}->{aDepot.VlsStocks.Nsm})");
        Check(arrivedAtPad2,
            $"NMESIS relocated along Roads to A missile 2 (dist={aMissile2.DistanceToSite(nmesis.GlobalPosition):0} m)");

        // 2. LCU embarks a JLTV at A pier, transits to Hill/Table island landing, and disembarks
        var jltvShuttle = new JltvVehicle { Name = "JLTV_Shuttle", Side = 0, World = world };
        world.AddChild(jltvShuttle);
        await Frames(tree, 2);

        Vector3 pierLand = RoadNavigator.ResolveLandPointForSite(aPier, terrain.Roads);
        jltvShuttle.PlaceOnRoad(pierLand, 0f);

        var lcu = LandingCraft.Spawn(world, LandingCraftKind.Lcu, aPier.DockWorldPos, 0f, side: 0, craftName: "LCU_1665", islands: terrain);
        await Frames(tree, 2);

        bool embarked = lcu.TryEmbark(jltvShuttle, aPier);
        Check(embarked && jltvShuttle.Embarked && lcu.EmbarkedVehicles.Count == 1,
            "LCU embarked JLTV at A pier");

        // Verify sea state > MaxLandingSeaState holds the LCU, then restore calm sea for transit
        cond.SeaState = 5;
        bool ordered = lcu.OrderShuttleTo(targetIslandSite);
        await WaitGame(tree, 2.0);
        Check(ordered && lcu.State == ShuttleState.HeldByWeather && lcu.Speed < 0.5f,
            $"Sea State 5 held LCU shuttle at berth ({lcu.State})");
        cond.SeaState = 2;

        // Run live LCU transit; if distance across seed-11 map exceeds 30 s real at x15, verify real 12 kn open-water leg then close final approach
        await WaitGame(tree, 30.0);
        float lcuSpeedKn = lcu.Speed / MobilitySettings.Knot;
        bool movingAt12Kn = lcu.State == ShuttleState.Disembarked || (lcu.State == ShuttleState.Transiting && lcuSpeedKn >= 10f && lcuSpeedKn <= 13.5f);
        Check(movingAt12Kn,
            $"LCU transiting over water at {lcuSpeedKn:0.0} kn toward {targetIslandSite.Name} ({lcu.State})");

        // Fast-forward to final 600 m approach if still far across the 15 km channel so live landing & disembark finishes briskly
        if (lcu.State != ShuttleState.Disembarked)
        {
            Vector3 toDest = (targetIslandSite.DockWorldPos - lcu.GlobalPosition) with { Y = 0f };
            if (toDest.Length() > 650f)
            {
                Vector2 dockOut = (targetIslandSite.DockPos - targetIslandSite.Pos).Normalized();
                if (dockOut.LengthSquared() < 0.01f) dockOut = Vector2.Right;
                Vector2 nearApproach = targetIslandSite.DockPos + dockOut * 450f;
                if (terrain.HeightAt(nearApproach) <= -2f)
                {
                    lcu.GlobalPosition = new Vector3(nearApproach.X, 0f, nearApproach.Y);
                    lcu.OrderShuttleTo(targetIslandSite);
                }
            }
            ulong landGuard = Time.GetTicksMsec() + 20000;
            while (lcu.State != ShuttleState.Disembarked && Time.GetTicksMsec() < landGuard)
                await WaitGame(tree, 2.0);
        }

        float jltvLandH = terrain.HeightAt(new Vector2(jltvShuttle.GlobalPosition.X, jltvShuttle.GlobalPosition.Z));
        float jltvDistTarget = targetIslandSite.DistanceToSite(jltvShuttle.GlobalPosition);
        Check(lcu.State == ShuttleState.Disembarked && !jltvShuttle.Embarked && jltvLandH > 0.4f && jltvDistTarget < 1000f,
            $"LCU disembarked JLTV onto {targetIslandSite.Name} dry land (elev {jltvLandH:0.0} m, dist {jltvDistTarget:0} m)");

        // 3. FixedRadarSite on A radar feeds OTH TrackFiles via Link 16, then goes blind when blasted below 0.35
        TrackFiles.Clear();
        var fixedRadar = FixedRadarSite.SpawnForSite(world, aRadar);

        // Place a Blue Link 16 receiver ship and a Red warship at ~52 km (beyond sea-level 41 km horizon!) in clear sea direction from A radar
        var blueShip = new Ship
        {
            Name = "Blue_Link16_Rx",
            Side = 0,
            Length = 150f,
            Beam = 20f,
            Speed = 0f,
            RadarPath = "", // no own radar — relies purely on A radar Link 16 feed!
            Position = new Vector3(-400f, 0f, 0f),
        };
        world.AddChild(blueShip);

        // Pick an open-sea 48 km azimuth from A radar with unobstructed radar line-of-sight
        Vector2 redXz = aRadar.Pos + (-aRadar.Pos).Normalized() * 48000f;
        var vision = NavalWargame.Ships.Vision.VisionRules.Load();
        for (int k = 0; k < 24; k++)
        {
            Vector2 dir = Vector2.FromAngle(k * MathF.Tau / 24f);
            Vector2 cand = aRadar.Pos + dir * 48000f;
            if (terrain.HeightAt(cand) >= -5f) continue;
            if (!NavalWargame.Ships.Vision.Sight.LandBetween(vision, null, aRadar.WorldPos with { Y = 0f }, fixedRadar.AntennaElevationM, new Vector3(cand.X, 0f, cand.Y), 25f))
            {
                redXz = cand;
                break;
            }
        }
        var redShip = new Ship
        {
            Name = "Red_Oth_Contact",
            Side = 1,
            Length = 155f,
            Beam = 20f,
            Speed = 8f,
            RadarPath = WarshipRadar,
            MobilityPath = WarshipMob,
            Position = new Vector3(redXz.X, 0f, redXz.Y),
        };
        world.AddChild(redShip);
        await Frames(tree, 3);

        await WaitGame(tree, 12.0);
        var othTrack = TrackFiles.Find(0, redShip);
        bool link16Shared = othTrack != null && TrackFiles.CanUnitSeeTrack(blueShip, othTrack, out string srcLabel) && srcLabel.StartsWith("LINK 16");
        Check(fixedRadar.IsOperational && fixedRadar.AntennaElevationM > 300f && othTrack != null && link16Shared,
            $"A radar (elev {fixedRadar.AntennaElevationM:0} m) fed 48 km OTH track {othTrack?.Name} to Blue ship via Link 16");

        // Strike A radar with Blasts.Report dropping Operational01 below 0.35 -> must go blind immediately
        int scansBeforeBlast = fixedRadar.Scans;
        double lastHitBeforeBlast = othTrack?.LastHit ?? 0.0;
        Blasts.Report(world, aRadar.WorldPos, 2.0f); // 500 HP on 500 HP radar -> 0.00 operational!
        await WaitGame(tree, 10.0);
        Check(!fixedRadar.IsOperational && !Link16.IsUp(fixedRadar)
              && fixedRadar.Scans == scansBeforeBlast
              && (othTrack == null || othTrack.LastHit <= lastHitBeforeBlast + 0.01),
            $"blast on A radar (Op={aRadar.Operational01:0.00}) shut down radar scans & Link 16 OTH feed immediately");

        Engine.TimeScale = 1.0;
        world.QueueFree();
        await Frames(tree, 2);
    }

    private static async Task Frames(SceneTree tree, int n = 2)
    {
        for (int i = 0; i < n; i++)
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
    }

    private static async Task WaitGame(SceneTree tree, double gameSeconds)
    {
        double elapsed = 0.0;
        ulong guard = Time.GetTicksMsec() + 45000;
        while (elapsed < gameSeconds && Time.GetTicksMsec() < guard)
        {
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
            elapsed += tree.Root.GetProcessDeltaTime();
        }
    }
}
