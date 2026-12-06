using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using NavalWargame.Ai.Opfor;
using NavalWargame.Sensors.Emcon;
using NavalWargame.Sensors.Esm;
using NavalWargame.Sensors.Radar;
using NavalWargame.Ships;
using NavalWargame.Ships.Logistics;
using NavalWargame.Ships.Mobility;
using NavalWargame.Vehicles;
using NavalWargame.Vehicles.Eabo;
using NavalWargame.Weapons;
using NavalWargame.World;
using NavalWargame.World.Theater;

namespace NavalWargame.Dev.Opfor;

/// <summary>
/// Headless verification for Slice 4 Phase 4 (Honest BDA, Re-Attack, Force Preservation &amp; Red Logistics):
///   <c>godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --opfor-bda-selftest</c>
/// </summary>
public static class OpforBdaSelfTest
{
    private const string WarshipRadar = "res://sensors/radar/classes/placeholder_warship_radar.tres";
    private const string WarshipMob = "res://ships/mobility/placeholder_warship_mobility.tres";
    private const string DdgModel = "res://assets/ships/ddg51/ddg51.gltf";
    private const string LcsModel = "res://assets/ships/lcs2/lcs2.gltf";

    private static int _fails;

    private static void Check(bool ok, string what)
    {
        GD.Print($"{(ok ? "  ok  " : "  FAIL")} {what}");
        if (!ok) _fails++;
    }

    public static async void Run(SceneTree tree)
    {
        _fails = 0;
        var defaultRules = OpforRules.Load();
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
            await PartB(tree);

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
            OpforRules.SetOverride(null);
            EaboRules.SetOverride(null);
            LogisticsRules.SetOverride(null);
            RoadNavigator.InvalidateCache();
            TheaterSiteRegistry.Clear();
            TrackFiles.Clear();
            BearingTrackFiles.Clear();
            Conditions.Use(null);
            Engine.TimeScale = 1.0;
        }

        GD.Print(_fails == 0 ? "OPFOR BDA SELFTEST PASS" : $"OPFOR BDA SELFTEST FAILED ({_fails})");
        GameQuit.Request(tree, _fails == 0 ? 0 : 1);
    }

    // -------------------------------------------------------------------------
    // Part A: Pure Rules (Honest BDA without reading Blue HullState; nearest intact Red Pier)
    // -------------------------------------------------------------------------
    private static void PartA(OpforRules rules)
    {
        GD.Print("--- A: pure BDA & Red logistics rules ---");

        // 1. Honest BDA: speed drop & emitter silence -> Crippled; unchanged -> Intact; track loss under coverage -> SunkAssumed
        var rec = new BdaRecord
        {
            ContactKey = 7001,
            TrackLabel = "T1701",
            StrikeArrivalTimeSec = 100.0,
            PreStrikeSpeedMps = 12.0f,
            PreStrikeHadEmitter = true,
        };

        var intactContact = new OpforContact
        {
            ContactKey = 7001,
            EstimatedSpeedMps = 11.5f,
            IsEmittingNow = true,
        };
        var bdaIntact = OpforBdaAndLogistics.EvaluateBda(rec, intactContact, nowSec: 195.0, hasActiveRedSensorCoverage: true, rules);
        Check(bdaIntact == BdaAssessment.Intact,
            $"unchanged speed & emissions after {rules.BdaWindowSec:0} s window -> Intact (got {bdaIntact})");

        var slowedContact = new OpforContact
        {
            ContactKey = 7001,
            EstimatedSpeedMps = 6.0f, // 50% speed drop (>= 35%)
            IsEmittingNow = true,
        };
        var bdaSlowed = OpforBdaAndLogistics.EvaluateBda(rec, slowedContact, nowSec: 120.0, hasActiveRedSensorCoverage: true, rules);
        Check(bdaSlowed == BdaAssessment.Crippled,
            $"observed ≥35% speed drop classifies contact as Crippled without reading Blue HullState (got {bdaSlowed})");

        var silentContact = new OpforContact
        {
            ContactKey = 7001,
            EstimatedSpeedMps = 12.0f,
            IsEmittingNow = false, // previously active military emitter went silent
        };
        var bdaSilent = OpforBdaAndLogistics.EvaluateBda(rec, silentContact, nowSec: 120.0, hasActiveRedSensorCoverage: true, rules);
        Check(bdaSilent == BdaAssessment.Crippled,
            $"observed emitter silence after strike classifies contact as Crippled (got {bdaSilent})");

        var bdaSunkWithCov = OpforBdaAndLogistics.EvaluateBda(rec, currentContact: null, nowSec: 135.0, hasActiveRedSensorCoverage: true, rules);
        var bdaLostNoCov = OpforBdaAndLogistics.EvaluateBda(rec, currentContact: null, nowSec: 135.0, hasActiveRedSensorCoverage: false, rules);
        Check(bdaSunkWithCov == BdaAssessment.SunkAssumed && bdaLostNoCov == BdaAssessment.Pending,
            $"track loss under Red coverage -> {bdaSunkWithCov}; without coverage -> {bdaLostNoCov}");

        // 2. Winchester / hull-damage retreat thresholds & nearest intact Red Pier (skipping destroyed Pier)
        bool winchesterRetreat = OpforBdaAndLogistics.ShouldDisengageForLogistics(0.20f, 1.0f, rules);
        bool hullRetreat = OpforBdaAndLogistics.ShouldDisengageForLogistics(0.80f, 0.45f, rules);
        bool healthyStay = OpforBdaAndLogistics.ShouldDisengageForLogistics(0.50f, 0.80f, rules);
        Check(winchesterRetreat && hullRetreat && !healthyStay,
            $"disengage gate triggers on <{rules.WinchesterAmmoShare * 100f:0}% ammo or <{rules.RetreatHullFraction * 100f:0}% hull");

        var bluePier = new TheaterSite { Name = "Blue Pier", Kind = TerrainGenerator.SiteKind.Pier, Side = 0, DockPos = new Vector2(1000f, 0f), MaxHp = 500f, Hp = 500f };
        var redPierDestroyed = new TheaterSite { Name = "Red Pier Destroyed", Kind = TerrainGenerator.SiteKind.Pier, Side = 1, DockPos = new Vector2(2000f, 0f), MaxHp = 500f, Hp = 0f };
        var redPierIntact = new TheaterSite { Name = "Red Pier Intact", Kind = TerrainGenerator.SiteKind.Pier, Side = 1, DockPos = new Vector2(10_000f, 0f), MaxHp = 500f, Hp = 500f };

        var chosenDock = OpforBdaAndLogistics.SelectNearestIntactRedDock(
            Vector3.Zero, redSide: 1, new[] { bluePier, redPierDestroyed, redPierIntact });
        Check(chosenDock == redPierIntact,
            $"Winchester Red ship routes to nearest intact Red Pier, skipping Blue & destroyed Piers (chosen={chosenDock?.Name})");
    }

    // -------------------------------------------------------------------------
    // Part B: Live Ships & Procedural Red Island (x15 time)
    //   1. Simulated strike slows Blue ship + silences radar -> Red BDA marks Crippled -> Exploitation
    //   2. Deplete Red Houbei < 25% missiles -> disengages to intact Red Pier & reloads
    //   3. Fire Red YJ-83 TEL -> automatically scoots along Red island road network
    // -------------------------------------------------------------------------
    private static async Task PartB(SceneTree tree)
    {
        GD.Print("--- B: live BDA, Winchester Pier reload & Red TEL shoot-and-scoot (x15 time) ---");

        TrackFiles.Clear();
        BearingTrackFiles.Clear();
        TheaterSiteRegistry.Clear();
        RoadNavigator.InvalidateCache();

        var world = new Node3D { Name = "OpforBdaTestWorld" };
        tree.Root.AddChild(world);

        var logRules = (LogisticsRules)LogisticsRules.Load().Duplicate();
        logRules.LogisticsTimeScale = 0.05f; // fast Pier VLS reload for headless test
        logRules.PierDockRadiusM = 600f;
        logRules.PierMaxDockSpeedKn = 12f;
        LogisticsRules.SetOverride(logRules);

        var eaboRules = (EaboRules)EaboRules.Load().Duplicate();
        eaboRules.AutoScootAfterSalvo = false; // keep global default OFF so OpforBdaAndLogistics proves Red TEL override!
        eaboRules.PackTimeSec = 2f;
        EaboRules.SetOverride(eaboRules);

        var opforRules = new OpforRules
        {
            Enabled = true,
            RedSide = 1,
            UpdateIntervalSec = 0.5f,
            StrikeMaxErrorM = 2500f,
            BdaWindowSec = 90f,
            BdaSunkConfirmSec = 30f,
            WinchesterAmmoShare = 0.25f,
            RetreatHullFraction = 0.50f,
            RedTelAutoScoot = true,
        };
        OpforRules.SetOverride(opforRules);

        // Generate Seed 11 procedural theater so TheaterSiteRegistry and Roads exist
        var terrain = new TerrainWorld { Name = "TerrainWorld", Visible = false };
        world.AddChild(terrain);
        terrain.Generate();

        var reg = TheaterSiteRegistry.Current;
        // Resolve Red island (Island B in Seed 11; fall back to Island A sites re-assigned Side=1 if needed)
        var redPier = reg?.Find("B pier") ?? reg?.Find("A pier");
        var redMissile1 = reg?.Find("B missile 1") ?? reg?.Find("A missile 1");
        var redMissile2 = reg?.Find("B missile 2") ?? reg?.Find("A missile 2");
        var redDepot = reg?.Find("B depot") ?? reg?.Find("A depot");
        if (redPier != null) redPier.Side = 1;
        if (redMissile1 != null) redMissile1.Side = 1;
        if (redMissile2 != null) redMissile2.Side = 1;
        if (redDepot != null) redDepot.Side = 1;

        Check(redPier != null && redMissile1 != null && redMissile2 != null && redDepot != null,
            $"Seed 11 resolved Red logistics sites ({redPier?.Name}, {redDepot?.Name}, {redMissile1?.Name}, {redMissile2?.Name})");
        if (redPier == null || redMissile1 == null || redMissile2 == null || redDepot == null)
        {
            world.QueueFree();
            await Frames(tree, 2);
            return;
        }

        var director = new OpforDirector { Name = "OpforDirector" };
        var bda = new OpforBdaAndLogistics { Name = "OpforBdaAndLogistics" };
        world.AddChild(director);
        world.AddChild(bda);

        // 1. Live BDA test in open ocean far from terrain islands
        Vector3 oceanOff = new(500_000f, 0f, 500_000f);
        var blueDdg = new Ship
        {
            Name = "Blue_DDG_BDA",
            Side = 0,
            ModelPath = DdgModel,
            MobilityPath = WarshipMob,
            RadarPath = WarshipRadar,
            Length = 155f,
            Beam = 20f,
            Speed = 12f,
            TargetSpeed = 12f,
            Position = oceanOff,
        };
        var redScout = new Ship
        {
            Name = "Red_Scout_BDA",
            Side = 1,
            ModelPath = LcsModel,
            MobilityPath = WarshipMob,
            RadarPath = WarshipRadar,
            Length = 43f,
            Beam = 12f,
            Speed = 0f,
            Position = oceanOff + new Vector3(0f, 0f, 18_000f),
        };
        world.AddChild(blueDdg);
        world.AddChild(redScout);

        // 2. Live Winchester Red Houbei near intact Red Pier
        Vector3 pierDock = redPier.DockWorldPos;
        Vector3 outDir = (pierDock - redPier.WorldPos) with { Y = 0f };
        outDir = outDir.LengthSquared() > 1f ? outDir.Normalized() : Vector3.Right;
        Vector3 houbeiStart = pierDock + outDir * 900f;

        var redHoubei = new Ship
        {
            Name = "Red_Houbei_Winchester",
            Side = 1,
            ModelPath = LcsModel,
            MobilityPath = WarshipMob,
            Length = 43f,
            Beam = 12f,
            Speed = 0f,
            Position = houbeiStart,
        };
        world.AddChild(redHoubei);

        // 3. Live Red YJ-83 TEL (NmesisVehicle Side=1) on Red island road network
        var redJltv = new JltvVehicle { Name = "Red_TEL_C2", Side = 1, World = world };
        var redTel = new NmesisVehicle { Name = "Red_YJ83_TEL", Side = 1, World = world };
        world.AddChild(redJltv);
        world.AddChild(redTel);

        await Frames(tree, 3);

        // Attach NsmLauncher to Red_Houbei_Winchester and deplete below 25% (all cells expended)
        var houbeiNsm = new NsmLauncher { Name = "NsmLauncher", Ship = redHoubei, World = world, WeaponSettings = NsmSettings.Default };
        redHoubei.AddChild(houbeiNsm);
        await Frames(tree, 2);
        if (houbeiNsm.Cells.Count == 0)
        {
            for (int k = 1; k <= 4; k++)
            {
                var m = new Node3D { Name = $"Cell_{k}", Position = new Vector3(0f, 6f, -6f) };
                redHoubei.AddChild(m);
                houbeiNsm.Cells.Add(new NsmLauncher.Cell { Launcher = "YJ83", Index = k, Mouth = m });
            }
        }
        // Expend all cells (0% ammo < 25% WinchesterAmmoShare)
        foreach (var cell in houbeiNsm.Cells) cell.Fired = true;

        // Attach a full NsmLauncher to Red_Scout_BDA so Red has strike inventory for StrikeCommit/Exploitation
        var scoutNsm = new NsmLauncher { Name = "NsmLauncher", Ship = redScout, World = world, WeaponSettings = NsmSettings.Default };
        redScout.AddChild(scoutNsm);

        // Place Red YJ-83 TEL on Red island missile pad 1
        Vector3 telPad1 = RoadNavigator.ResolveLandPointForSite(redMissile1, terrain.Roads);
        redJltv.PlaceOnRoad(telPad1 + new Vector3(12f, 0f, 0f), 0f);
        redTel.PlaceOnRoad(telPad1, 0f);

        bool houbeiDisengaged = false;
        TheaterSite houbeiTargetDock = null;
        bda.ShipDisengagedToDock += (s, site, _) =>
        {
            if (s == redHoubei) { houbeiDisengaged = true; houbeiTargetDock = site; }
        };

        Engine.TimeScale = 15.0;

        // Wait for Red radar to hold firm track on moving Blue DDG, and for Red TEL auto-scoot to be armed
        OpforContact ddgContact = null;
        bool trackedBlue = await WaitUntil(tree, () =>
        {
            ddgContact = director.Picture.Contacts.FirstOrDefault(c => c.Quality == IntelQuality.FirmTrack && c.EstimatedSpeedMps >= 6f);
            return ddgContact != null && redTel.ShootAndScoot?.AutoScootOverride == true;
        }, maxWallMs: 12_000, stepGameSec: 1.0);
        Check(trackedBlue, $"Red acquired firm track on moving Blue DDG ({ddgContact?.TrackLabel}, spd={ddgContact?.EstimatedSpeedMps:0.0} m/s)");

        // Simulate strike arrival on Blue DDG, then slow Blue DDG and silence its radar
        if (ddgContact != null)
        {
            director.Picture.MarkStrikeCommitted(ddgContact.ContactKey, director.SimClockSec);
            bda.RegisterStrikeArrival(ddgContact, director.SimClockSec);
            blueDdg.TargetSpeed = 3.0f;
            blueDdg.Speed = 3.0f;
            EmconController.For(blueDdg).SetState(EmconState.Alpha);
        }

        // Fire Red YJ-83 TEL (1 BOL NSM) -> triggers autonomous shoot-and-scoot along Red island roads!
        bool telFired = redTel.QueueFireMission(null, 1, null, null, MissileLaunchMode.Bol, Vector3.Forward, 4000f, 60_000f);
        Check(telFired, "Red YJ-83 TEL fired BOL missile from Red island pad");

        // Wait for all 3 Phase 4 live milestones:
        //  (a) Red BDA marks Blue DDG Crippled
        //  (b) Winchester Red Houbei disengages to Red Pier & reloads >= 1 cell
        //  (c) Red YJ-83 TEL scoots along Red island roads and clears exposure
        bool bdaCrippled = false;
        bool houbeiReloaded = false;
        bool telScooted = false;

        await WaitUntil(tree, () =>
        {
            if (ddgContact != null && bda.IsCrippled(ddgContact.ContactKey))
                bdaCrippled = true;

            if (houbeiDisengaged && houbeiNsm.ReadyCount >= 1)
                houbeiReloaded = true;

            // Slow Houbei gently to moor once within PierDockRadiusM so UnrepController begins VLS reload
            if (houbeiDisengaged && !houbeiReloaded && houbeiTargetDock != null)
            {
                float dDock = ((redHoubei.GlobalPosition - houbeiTargetDock.DockWorldPos) with { Y = 0f }).Length();
                if (dDock <= logRules.PierDockRadiusM * 0.85f)
                {
                    redHoubei.TargetSpeed = 0f;
                    redHoubei.Speed = Mathf.Min(redHoubei.Speed, 2f);
                }
            }

            var scoot = redTel.ShootAndScoot;
            float telMovedM = ((redTel.GlobalPosition - telPad1) with { Y = 0f }).Length();
            if (scoot != null && (scoot.ScootsCompleted >= 1 || (telMovedM > eaboRules.ScootSafeDistanceM && scoot.CounterBatteryExposure01 == 0f)))
                telScooted = true;

            return bdaCrippled && houbeiReloaded && telScooted;
        }, maxWallMs: 35_000, stepGameSec: 1.5);

        Check(bdaCrippled && director.Posture == OpforPosture.Exploitation,
            $"Red honest BDA marked slowed/silenced Blue DDG as Crippled (crippled={bdaCrippled}, posture={director.Posture})");

        Check(houbeiDisengaged && houbeiTargetDock == redPier && houbeiReloaded,
            $"Winchester Red Houbei disengaged to intact Red Pier ({houbeiTargetDock?.Name}) and reloaded (ready={houbeiNsm.ReadyCount}/{houbeiNsm.Cells.Count})");

        float finalTelDist = ((redTel.GlobalPosition - telPad1) with { Y = 0f }).Length();
        Check(telScooted,
            $"Red YJ-83 TEL automatically scooted along Red island roads (moved={finalTelDist:0} m, state={redTel.ShootAndScoot?.State}, exp={redTel.ShootAndScoot?.CounterBatteryExposure01:0.0})");

        world.QueueFree();
        await Frames(tree, 2);
    }

    private static async Task<bool> WaitUntil(SceneTree tree, Func<bool> cond, ulong maxWallMs, double stepGameSec)
    {
        ulong deadline = Time.GetTicksMsec() + maxWallMs;
        while (Time.GetTicksMsec() < deadline)
        {
            if (cond()) return true;
            await WaitGame(tree, stepGameSec);
        }
        return cond();
    }

    private static async Task WaitGame(SceneTree tree, double gameSec)
    {
        var timer = tree.CreateTimer(gameSec, processAlways: true, processInPhysics: false, ignoreTimeScale: false);
        await timer.ToSignal(timer, SceneTreeTimer.SignalName.Timeout);
    }

    private static async Task Frames(SceneTree tree, int n)
    {
        for (int i = 0; i < n; i++)
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
    }
}
