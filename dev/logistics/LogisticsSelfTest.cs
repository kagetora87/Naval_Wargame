using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using NavalWargame.Sensors.Radar;
using NavalWargame.Sensors.Sonar;
using NavalWargame.Ships;
using NavalWargame.Ships.Hulls;
using NavalWargame.Ships.Logistics;
using NavalWargame.Ships.Mobility;
using NavalWargame.Weapons;
using NavalWargame.Weapons.Damage.Rules;
using NavalWargame.Weapons.Nulka;
using NavalWargame.Weapons.Sm6;
using NavalWargame.World;
using NavalWargame.World.Theater;

namespace NavalWargame.Dev.Logistics;

/// <summary>
/// Headless verification for Theater Campaign Phase 1 (Operational TheaterSites, Speed-Cubed Fuel
/// Endurance, CLF UNREP, and Pier/Shipyard VLS Reload &amp; Hull Repair):
///   `godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --logistics-fill`
///   `godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --logistics-selftest`
/// </summary>
public static class LogisticsSelfTest
{
    private const string DdgModel = "res://assets/ships/ddg51/ddg51.gltf";
    private const string WarshipHull = "res://ships/hulls/placeholder_warship/placeholder_warship_hull.tres";
    private const string WarshipMob = "res://ships/mobility/placeholder_warship_mobility.tres";
    private const string WarshipRadar = "res://sensors/radar/classes/placeholder_warship_radar.tres";
    private const float Kn = MobilitySettings.Knot;

    private static int _fails;

    private static void Check(bool ok, string what)
    {
        GD.Print($"{(ok ? "  ok  " : "  FAIL")} {what}");
        if (!ok) _fails++;
    }

    public static void Fill(SceneTree tree)
    {
        DirAccess.MakeDirRecursiveAbsolute("res://ships/logistics");
        if (!ResourceLoader.Exists(LogisticsRules.Path))
        {
            var r = new LogisticsRules { EnforceFuelAndAmmo = false };
            ResourceSaver.Save(r, LogisticsRules.Path);
        }
        else if (ResourceLoader.Load<LogisticsRules>(LogisticsRules.Path) is { } loaded)
        {
            loaded.EnforceFuelAndAmmo = false;
            ResourceSaver.Save(loaded, LogisticsRules.Path);
        }

        foreach (var f in Tuning.TuningCatalog.Discover())
            if (f.Path == LogisticsRules.Path)
                GD.Print($"fill {f.Path}: {f.Save()}");

        GameQuit.Request(tree);
    }

    public static async void Run(SceneTree tree)
    {
        _fails = 0;
        var defaultRules = LogisticsRules.Load();
        var cond = (ConditionsSettings)ConditionsSettings.Load().Duplicate();
        cond.SeaStateFromWind = false;
        cond.SeaState = 3;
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
            LogisticsRules.SetOverride(null);
            TheaterSiteRegistry.Clear();
            Conditions.Use(null);
            Engine.TimeScale = 1.0;
        }

        GD.Print(_fails == 0 ? "LOGISTICS SELFTEST PASS" : $"LOGISTICS SELFTEST FAILED ({_fails})");
        GameQuit.Request(tree, _fails == 0 ? 0 : 1);
    }

    // -------------------------------------------------------------------------
    // Part A: Pure Math (Fuel cube law, UNREP gates, Site blasts & Depot link)
    // -------------------------------------------------------------------------
    private static void PartA(LogisticsRules defaultRules)
    {
        GD.Print("--- A: pure logistics math ---");

        Check(ResourceLoader.Exists(LogisticsRules.Path) && !defaultRules.EnforceFuelAndAmmo,
            $"logistics_rules.tres loads with EnforceFuelAndAmmo={defaultRules.EnforceFuelAndAmmo} (backward-compatible default)");

        // 1. Speed-cubed fuel endurance
        var fuel = new FuelState
        {
            MaxFuelTons = defaultRules.DdgMaxFuelTons,
            FuelTons = defaultRules.DdgMaxFuelTons,
            CruiseKnots = defaultRules.DdgCruiseKnots,
            CruiseBurnTonsPerHour = defaultRules.DdgCruiseBurnTonsPerHour,
            HotelLoadTonsPerHour = defaultRules.DdgHotelLoadTonsPerHour,
        };
        float prop15 = fuel.PropulsionBurnTonsPerHour(15f);
        float prop30 = fuel.PropulsionBurnTonsPerHour(30f);
        float total15 = fuel.BurnRateTonsPerHour(15f);
        float total30 = fuel.BurnRateTonsPerHour(30f);
        float range15 = fuel.RangeRemainingNm(15f);
        float range30 = fuel.RangeRemainingNm(30f);

        Check(Mathf.IsEqualApprox(prop30 / Mathf.Max(prop15, 1e-4f), 8.0f, 0.01f),
            $"30 kn propulsion burn ({prop30:0.0} t/h) is 8x 15 kn propulsion burn ({prop15:0.0} t/h)");
        Check(Mathf.IsEqualApprox(total30, fuel.HotelLoadTonsPerHour + prop30, 0.01f)
              && Mathf.IsEqualApprox(total15, fuel.HotelLoadTonsPerHour + prop15, 0.01f),
            $"total burn includes hotel load ({total15:0.0} t/h @ 15 kn, {total30:0.0} t/h @ 30 kn)");
        Check(range30 < range15 * 0.35f,
            $"sprint speed slashes range ({range15:0} nm @ 15 kn -> {range30:0} nm @ 30 kn)");

        float burned1h = fuel.Step(3600f, 30f);
        Check(Mathf.Abs(burned1h - total30) < 0.05f && Mathf.Abs(fuel.FuelTons - (fuel.MaxFuelTons - total30)) < 0.05f,
            $"1 hour at 30 kn consumes {burned1h:0.0} t");

        fuel.Step(1_000_000f, 30f);
        Check(fuel.IsEmpty && fuel.FuelTons == 0f && fuel.HoursRemaining(15f) == 0f && fuel.RangeRemainingNm(15f) == 0f,
            "exhausted fuel clamps to 0 t and 0 nm / 0 h remaining");

        // 2. UNREP conditions gate
        var okCheck = UnrepController.EvaluateConditions(80f, 90f, 92f, 12f, 12f, 3, 0.1f, 0.1f, true, true, defaultRules);
        var ss6Check = UnrepController.EvaluateConditions(80f, 90f, 90f, 12f, 12f, 6, 0f, 0f, true, true, defaultRules);
        var hdgCheck = UnrepController.EvaluateConditions(80f, 90f, 106f, 12f, 12f, 3, 0f, 0f, true, true, defaultRules);
        var distCheck = UnrepController.EvaluateConditions(135f, 90f, 90f, 12f, 12f, 3, 0f, 0f, true, true, defaultRules);
        var spdCheck = UnrepController.EvaluateConditions(80f, 90f, 90f, 16f, 12f, 3, 0f, 0f, true, true, defaultRules);
        var turnCheck = UnrepController.EvaluateConditions(80f, 90f, 90f, 12f, 12f, 3, 1.5f, 0f, true, true, defaultRules);

        Check(okCheck.Eligible, $"UNREP nominal envelope accepted ({okCheck.Reason})");
        Check(!ss6Check.Eligible, $"UNREP aborts in Sea State 6 ({ss6Check.Reason})");
        Check(!hdgCheck.Eligible, $"UNREP aborts on >15 deg heading mismatch ({hdgCheck.Reason})");
        Check(!distCheck.Eligible && !spdCheck.Eligible && !turnCheck.Eligible,
            "UNREP rejects excess separation, out-of-band speed, and hard maneuvering");

        // 3. TheaterSiteRegistry wrapping TerrainGenerator(11) + blast attrition + road-linked Depot
        var gen = new TerrainGenerator(11);
        var roads = new Roads(gen);
        var aBase = gen.Sites.Find(s => s.Name == "A base");
        var aDepot = gen.Sites.Find(s => s.Name == "A depot");
        var aPier = gen.Sites.Find(s => s.Name == "A pier");
        var aMissile = gen.Sites.Find(s => s.Name == "A missile 1");
        Check(aBase != null && aDepot != null && aPier != null && aMissile != null,
            "procedural TerrainGenerator(11) produced A base, A depot, A pier, and A missile 1");

        if (aBase != null && aDepot != null && aPier != null && aMissile != null)
        {
            roads.List.Add(new Roads.Road
            {
                Points = new List<Vector3> { new(aDepot.Pos.X, 0f, aDepot.Pos.Y), new(aBase.Pos.X, 0f, aBase.Pos.Y) }
            });
            roads.List.Add(new Roads.Road
            {
                Points = new List<Vector3> { new(aBase.Pos.X, 0f, aBase.Pos.Y), new(aPier.Pos.X, 0f, aPier.Pos.Y) }
            });
            roads.List.Add(new Roads.Road
            {
                Points = new List<Vector3> { new(aBase.Pos.X, 0f, aBase.Pos.Y), new(aMissile.Pos.X, 0f, aMissile.Pos.Y) }
            });
        }

        var reg = TheaterSiteRegistry.Build(gen, roads, rules: defaultRules);
        var pierSite = reg.Find("A pier");
        var depotSite = reg.Find("A depot");
        var missileSite = reg.Find("A missile 1");
        var yardSite = reg.Find("A shipyard");
        Check(pierSite != null && depotSite != null && yardSite != null && yardSite.RepairCapacity > 0,
            $"TheaterSiteRegistry wrapped {reg.Sites.Count} operational sites (shipyard slots={yardSite?.RepairCapacity})");
        Check(reg.AreRoadConnected(depotSite, pierSite) && reg.AreRoadConnected(depotSite, missileSite),
            "road graph connects A depot to A pier and A missile 1");
        Check(Mathf.IsEqualApprox(reg.ReloadThroughputFor(pierSite, defaultRules), 1.0f, 0.01f),
            $"intact pier + intact depot gives 1.00 throughput ({reg.ReloadThroughputFor(pierSite, defaultRules):0.00})");

        // Blasts.Occurred degrades Operational01 and destroys proportional stock
        float fuelBefore = pierSite.FuelTons;
        int sm6Before = pierSite.VlsStocks.Sm6;
        // High-altitude intercept directly above pier must NOT damage the ground site
        Blasts.Report(null, pierSite.WorldPos + Vector3.Up * (defaultRules.SiteRadiusM + 500f), 2.0f);
        Check(Mathf.IsEqualApprox(pierSite.Operational01, 1.0f, 0.001f) && pierSite.VlsStocks.Sm6 == sm6Before,
            "high-altitude intercept blast above SiteRadiusM leaves ground site undamaged");

        // Ground-zero 1.0 explosion unit blast deals SiteBlastDamageScale (250 HP out of 1000 HP = 25% loss)
        Blasts.Report(null, pierSite.WorldPos, 1.0f);
        Check(pierSite.Operational01 < 0.99f && Mathf.Abs(pierSite.Operational01 - 0.75f) < 0.02f,
            $"Blasts.Occurred reduced pier Operational01 to {pierSite.Operational01:0.00}");
        Check(pierSite.FuelTons < fuelBefore * 0.80f && pierSite.VlsStocks.Sm6 < sm6Before && pierSite.VlsStocks.Sm6 > 0,
            $"Blasts.Occurred destroyed proportional stock (fuel {fuelBefore:0}->{pierSite.FuelTons:0} t, SM-6 {sm6Before}->{pierSite.VlsStocks.Sm6})");

        // Restore pier to full health, then destroy A depot -> throughput drops by DepotLossPenalty (-75%)
        pierSite.SetOperational(1.0f);
        Blasts.Report(null, depotSite.WorldPos, 10.0f);
        float cutThroughput = reg.ReloadThroughputFor(pierSite, defaultRules);
        float expectedCut = 1f - defaultRules.DepotLossPenalty;
        Check(depotSite.IsDestroyed && Mathf.IsEqualApprox(cutThroughput, expectedCut, 0.02f),
            $"destroying road-connected A depot cut pier throughput to {cutThroughput:0.00} (expected {expectedCut:0.00})");

        // 4. Shipyard HullState repair (permanent & temporary section/system damage)
        var hull = HullClassSettings.Load(WarshipHull);
        var dmgRules = DamageRules.Load();
        var nsm = WarheadSettings.Load("res://weapons/warheads/nsm_warhead.tres");
        var hs = new HullState(hull, dmgRules, 77);
        hs.DirectHit(0, nsm, belowBreachHeight: true);
        hs.DirectHit(1, nsm, belowBreachHeight: false);
        bool wasDestroyed = hs.Sections[0].Destroyed && hs.Systems["Gun"].Permanent;
        Check(wasDestroyed && hs.NeedsShipyardRepair,
            "NSM hit created permanent section destruction and Gun permanent knockout");
        for (int i = 0; i < 60; i++) hs.StepShipyardRepair(5f, 15f);
        Check(!hs.Sections[0].Destroyed && Mathf.IsEqualApprox(hs.Sections[0].Hp, hs.Sections[0].MaxHp, 0.1f)
              && !hs.Systems["Gun"].Down && !hs.Systems["Gun"].Permanent && !hs.NeedsShipyardRepair,
            "StepShipyardRepair restored destroyed section HP and permanent knocked-out Gun");

        TheaterSiteRegistry.Clear();
    }

    // -------------------------------------------------------------------------
    // Part B: Live Ships (x20 time) — 28 kn burn, UNREP, Procedural Pier VLS reload
    // -------------------------------------------------------------------------
    private static async Task PartB(SceneTree tree, ConditionsSettings cond)
    {
        GD.Print("--- B: live ships & procedural theatre (x20 time) ---");

        var rules = new LogisticsRules
        {
            EnforceFuelAndAmmo = true,
            LogisticsTimeScale = 0.05f, // compressed for brisk x20 verification
            PierDockRadiusM = 450f,
            VlsReloadSecondsPerCell = 40f, // 2.0 game-sec per cell at 0.05x
            FuelTransferTonsPerMin = 30f,  // 600 t/min effective at 0.05x
            StoresReloadIntervalSec = 10f, // 0.5 game-sec per store batch at 0.05x
            ShipyardRepairHpPerSec = 10f,  // 200 HP/s effective at 0.05x
        };
        LogisticsRules.SetOverride(rules);

        var world = new Node3D { Name = "LogisticsLiveWorld" };
        tree.Root.AddChild(world);

        // Build procedural terrain (seed 11) with cached/generated heightmap & roads for real Pier/Shipyard/Depot sites
        var terrain = new TerrainWorld { Name = "TerrainWorld", Visible = false };
        world.AddChild(terrain);
        terrain.Generate();

        var reg = TheaterSiteRegistry.Current;
        var pier = reg?.Find("A pier");
        var shipyard = reg?.Find("A shipyard");
        var depot = reg?.Find("A depot");
        Check(reg != null && pier != null && shipyard != null && depot != null,
            $"live seed-11 TerrainWorld populated TheaterSiteRegistry ({reg?.Sites.Count ?? 0} sites)");
        if (pier == null || shipyard == null || depot == null)
        {
            world.QueueFree();
            await Frames(tree, 2);
            return;
        }

        Check(terrain.HeightAt(pier.DockPos) <= -3.5f && terrain.HeightAt(shipyard.DockPos) <= -3.5f,
            $"procedural coastal berths sit in navigable water (pier={terrain.HeightAt(pier.DockPos):0.0} m, shipyard={terrain.HeightAt(shipyard.DockPos):0.0} m)");
        Check(reg.AreRoadConnected(depot, pier) && reg.AreRoadConnected(depot, shipyard),
            "live seed-11 road graph connects A depot -> A pier & A shipyard");

        // Spawn live Blue DDG-51 in open anchorage & Blue T-AO ahead of it
        var ddg = new Ship
        {
            Name = "DDG_51_Logistics",
            Side = 0,
            ModelPath = DdgModel,
            HullClassPath = WarshipHull,
            MobilityPath = WarshipMob,
            RadarPath = WarshipRadar,
            Length = 155.3f,
            Beam = 20.1f,
            Draft = 6.6f,
            HeadingDeg = 90f,
            Speed = 28f * Kn,
            TargetSpeed = 28f * Kn,
            Islands = terrain,
            Position = new Vector3(-600f, 0f, 0f),
        };
        world.AddChild(ddg);
        var sm6 = new Sm6VlsLauncher
        {
            Name = "Sm6Vls",
            Ship = ddg,
            World = world,
            CellCount = 24,
            SettingsPath = Sm6Settings.DefaultPath,
        };
        ddg.AddChild(sm6);

        var tao = ClfShip.Spawn(world, ClfRole.TaoOiler, new Vector3(-400f, 0f, -150f), 90f, 12f, side: 0, vesselName: "USNS_Kaiser_TAO");
        tao.Ship.Islands = terrain;
        await Frames(tree, 3);
        var nulka = ddg.GetNodeOrNull<NulkaLauncher>("NulkaLauncher");
        Check(nulka != null && nulka.Ready > 0, $"DDG-51 carries {nulka?.Ready ?? 0} ready Nulka decoys");
        ddg.OrderHeading(90f);
        ddg.OrderSpeedKnots(28f);

        // 1. Drain fuel at 28 kn at x20 time
        Engine.TimeScale = 20.0;
        float startFuel = ddg.Fuel.FuelTons;
        await WaitGame(tree, 60.0);
        float burnedAt28 = startFuel - ddg.Fuel.FuelTons;
        Check(burnedAt28 > 0.25f,
            $"DDG-51 burned {burnedAt28:0.00} t in 60 s steaming at {ddg.Speed / Kn:0.0} kn");

        // Verify empty-fuel cap forces ship to 0 kn under EnforceFuelAndAmmo = true
        ddg.Fuel.FuelTons = 0f;
        await WaitGame(tree, 65.0);
        Check(ddg.Speed / Kn < 0.5f && ddg.TargetSpeed == 0f,
            $"empty fuel caps DDG-51 speed to 0 kn ({ddg.Speed / Kn:0.00} kn)");

        // 2. Refuel alongside T-AO at 12 kn via UNREP
        tao.Ship.GlobalPosition = new Vector3(-500f, 0f, -150f);
        tao.Ship.OrderHeading(90f);
        tao.Ship.OrderSpeedKnots(12f);
        ddg.Fuel.FuelTons = 600f; // 600 / 1400 t
        ddg.GlobalPosition = tao.Ship.GlobalPosition + new Vector3(-160f, 0f, 120f);
        ddg.Rotation = new Vector3(0f, -Mathf.DegToRad(90f), 0f);
        ddg.Speed = 12f * Kn;
        ddg.OrderHeading(90f);
        ddg.OrderSpeedKnots(12f);
        nulka.ExpendRounds(2);
        int nulkaBeforeUnrep = nulka.Ready;
        bool orderedUnrep = ddg.OrderUnrep(tao);
        Check(orderedUnrep, "DDG-51 ordered UNREP alongside USNS_Kaiser_TAO");

        float? rcsDuring = null;
        float? sonarBonusDuring = null;
        bool connectedSeen = false;
        ulong guard = Time.GetTicksMsec() + 25000;
        while (Time.GetTicksMsec() < guard)
        {
            await WaitGame(tree, 1.0);
            if (ddg.Unrep.RigConnected)
            {
                connectedSeen = true;
                rcsDuring ??= RadarEcho.For(ddg)?.SignatureMultiplier;
                sonarBonusDuring ??= ddg.GetNodeOrNull<SonarEcho>("SonarEcho")?.ExtraNoiseDb;
                if (ddg.Fuel.FuelTons >= 850f && nulka.Ready > nulkaBeforeUnrep)
                    break;
            }
        }
        Check(connectedSeen && ddg.Fuel.FuelTons > 700f && nulka.Ready > nulkaBeforeUnrep,
            $"live UNREP transferred fuel (600->{ddg.Fuel.FuelTons:0} t) and Nulka decoys ({nulkaBeforeUnrep}->{nulka.Ready}) at ~12 kn");
        Check((rcsDuring ?? 1f) > 1.2f && (sonarBonusDuring ?? 0f) > 1f,
            $"connected UNREP boosted signatures (RCS x{rcsDuring:0.0}, acoustic +{sonarBonusDuring:0.0} dB)");

        // Verify live rig breaks immediately when sea state rises to 6
        cond.SeaState = 6;
        await Frames(tree, 3);
        Check(ddg.Unrep.State == UnrepState.Broken
              && Mathf.IsEqualApprox(RadarEcho.For(ddg)?.SignatureMultiplier ?? 1f, 1f, 0.01f)
              && Mathf.IsEqualApprox(ddg.GetNodeOrNull<SonarEcho>("SonarEcho")?.ExtraNoiseDb ?? 0f, 0f, 0.01f),
            $"Sea State 6 broke UNREP rig immediately ({ddg.Unrep.LastBreakReason}) and cleared signature penalties");
        cond.SeaState = 3;

        // 3. Moor at procedural A pier to reload SM-6 cells from TheaterSite stock
        sm6.ExpendCells(8); // 24 -> 16 ready
        pier.VlsStocks.Sm6 = 4; // only 4 left at A pier
        int sm6Start = sm6.Ready;

        // Place DDG on final approach into the carved A pier basin and dock
        Vector2 dockOut = (pier.DockPos - pier.Pos).Normalized();
        if (dockOut.LengthSquared() < 0.01f) dockOut = Vector2.Right;
        Vector2 approach = pier.DockPos + dockOut * 180f;
        float toPierDeg = Mathf.PosMod(Mathf.RadToDeg(Mathf.Atan2(-dockOut.X, dockOut.Y)), 360f);
        ddg.GlobalPosition = new Vector3(approach.X, 0f, approach.Y);
        ddg.Rotation = new Vector3(0f, -Mathf.DegToRad(toPierDeg), 0f);
        ddg.Speed = 5f * Kn;
        ddg.OrderDockAt(pier);

        await WaitGame(tree, 45.0);
        Check(ddg.Unrep.DockedSite == pier && sm6.Ready == sm6Start + 4 && pier.VlsStocks.Sm6 == 0,
            $"moored at procedural A pier reloaded 4 SM-6 cells ({sm6Start}->{sm6.Ready}) and halted at site stock 0");

        // Wait extra time to confirm reload stays halted while stock == 0
        await WaitGame(tree, 8.0);
        Check(sm6.Ready == sm6Start + 4, "SM-6 reload remained halted while site stock == 0");

        // Restock A pier, reload 1 cell, then destroy A pier via Blasts.Report -> reload halts immediately
        pier.VlsStocks.Sm6 = 10;
        await WaitGame(tree, 3.0);
        int beforeStrike = sm6.Ready;
        Check(beforeStrike > sm6Start + 4, $"restocked A pier resumed reload (SM-6 now {beforeStrike})");

        Blasts.Report(world, pier.WorldPos, 10.0f);
        int afterStrike = sm6.Ready;
        await WaitGame(tree, 10.0);
        Check(!pier.IsOperational && sm6.Ready == afterStrike,
            $"destroying A pier halted VLS reload immediately (SM-6 stayed at {sm6.Ready})");

        // 4. Moor at procedural A shipyard to repair permanent + temporary HullState damage
        var nsmWh = WarheadSettings.Load("res://weapons/warheads/nsm_warhead.tres");
        ddg.Damage.State.DirectHit(0, nsmWh, belowBreachHeight: true);
        Check(ddg.Damage.State.Sections[0].Destroyed && ddg.Damage.State.NeedsShipyardRepair,
            "DDG-51 took permanent bow destruction before entering A shipyard");

        ddg.GlobalPosition = shipyard.DockWorldPos;
        ddg.Speed = 0f;
        ddg.TargetSpeed = 0f;
        ddg.OrderDockAt(shipyard);
        await WaitGame(tree, 25.0);
        Check(!ddg.Damage.State.Sections[0].Destroyed && ddg.Damage.State.Sections[0].Hp > ddg.Damage.State.Sections[0].MaxHp * 0.8f,
            $"procedural A shipyard repaired permanent bow damage (HP {ddg.Damage.State.Sections[0].Hp:0}/{ddg.Damage.State.Sections[0].MaxHp:0})");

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
