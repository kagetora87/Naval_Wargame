using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using NavalWargame.Aircraft.Airbase;
using NavalWargame.Aircraft.Bvr;
using NavalWargame.Aircraft.Loadouts;
using NavalWargame.Sensors.Emcon;
using NavalWargame.Sensors.Radar;
using NavalWargame.Ships;
using NavalWargame.Weapons.Aam;
using NavalWargame.Weapons.Doctrine;
using NavalWargame.Weapons.Ew;
using NavalWargame.World;

namespace NavalWargame.Dev.Airwing;

/// <summary>
/// Headless verification for Slice 5 Phase 3 (Kinematic BVR AAM Combat, Autonomous Flight
/// Crank/Notch/Pump Tactics, and Airborne Directional Standoff EW Escort):
///   `godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --bvr-fill`
///   `godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --bvr-selftest`
/// </summary>
public static class BvrSelfTest
{
    private static int _fails;

    private static void Check(bool ok, string what)
    {
        GD.Print($"{(ok ? "  ok  " : "  FAIL")} {what}");
        if (!ok) _fails++;
    }

    public static void Fill(SceneTree tree)
    {
        DirAccess.MakeDirRecursiveAbsolute("res://weapons/aam");
        foreach (string p in AamSettings.AllPresetPaths)
        {
            if (!ResourceLoader.Exists(p))
                ResourceSaver.Save(AamSettings.CreatePreset(p), p);
        }

        foreach (var f in Tuning.TuningCatalog.Discover())
        {
            if (AamSettings.AllPresetPaths.Contains(f.Path))
                GD.Print($"fill {f.Path}: {f.Save()}");
        }

        GameQuit.Request(tree);
    }

    public static async void Run(SceneTree tree)
    {
        _fails = 0;
        var pl15 = AamSettings.Load(AamSettings.Pl15Path);
        var pl12 = AamSettings.Load(AamSettings.Pl12Path);
        var pl10 = AamSettings.Load(AamSettings.Pl10Path);
        var aim120d = AamSettings.Load(AamSettings.Aim120dPath);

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
            PartA(tree, pl15, pl12, pl10, aim120d);
            await PartB(tree);

            GD.Print("\n--- Readouts ---");
            GD.Print($"\n[{pl15.DisplayName}]\n{pl15.Readout()}");
            GD.Print($"\n[{pl12.DisplayName}]\n{pl12.Readout()}");
            GD.Print($"\n[{pl10.DisplayName}]\n{pl10.Readout()}");
            GD.Print($"\n[{aim120d.DisplayName}]\n{aim120d.Readout()}");
        }
        catch (Exception e)
        {
            GD.Print("  FAIL exception: " + e);
            _fails++;
        }
        finally
        {
            AirWingRules.SetOverride(null);
            EmitterRegistry.Clear();
            TrackFiles.Clear();
            Conditions.Use(null);
            Engine.TimeScale = 1.0;
        }

        GD.Print(_fails == 0 ? "BVR SELFTEST PASS" : $"BVR SELFTEST FAILED ({_fails})");
        GameQuit.Request(tree, _fails == 0 ? 0 : 1);
    }

    // -------------------------------------------------------------------------
    // Part A: Pure Physics (High/Fast Range, Crank Gimbal/Closure, Pump Defeat, EW Corridor)
    // -------------------------------------------------------------------------
    private static void PartA(SceneTree tree, AamSettings pl15, AamSettings pl12, AamSettings pl10, AamSettings aim120d)
    {
        GD.Print("--- A: pure BVR AAM physics, crank/pump geometry & standoff EW corridor ---");

        bool presetsOk = AamSettings.AllPresetPaths.All(p => ResourceLoader.Exists(p))
            && ResourceLoader.Exists(pl15.ModelPath)
            && ResourceLoader.Exists(pl12.ModelPath)
            && ResourceLoader.Exists(pl10.ModelPath);
        Check(presetsOk, "all 4 AAM .tres presets & pl10/pl12/pl15 glTF models exist");

        // 1. High/fast launch beats low/slow range by >= 1.6x
        float lowSlowKm = pl15.SimulateKinematicRangeM(100f, 220f) / 1000f;
        float highFastKm = pl15.SimulateKinematicRangeM(10000f, 390f) / 1000f;
        float rangeGain = highFastKm / Mathf.Max(lowSlowKm, 0.1f);
        Check(rangeGain >= 1.6f,
            $"PL-15 high/fast launch (10 km / M1.3 = {highFastKm:0.0} km) beats low/slow ({lowSlowKm:0.0} km) by {rangeGain:0.00}x (>= 1.6x)");

        float amraamLow = aim120d.SimulateKinematicRangeM(100f, 220f) / 1000f;
        float amraamHigh = aim120d.SimulateKinematicRangeM(10000f, 390f) / 1000f;
        Check(amraamHigh / Mathf.Max(amraamLow, 0.1f) >= 1.6f,
            $"AIM-120D high/fast launch ({amraamHigh:0.0} km) beats low/slow ({amraamLow:0.0} km) by {amraamHigh / amraamLow:0.00}x");

        // 2. Crank keeps target inside 60° gimbal while roughly halving closure rate
        float bearing = 0f; // target due North
        float headOnClosure = BvrFlightAi.ComputeClosureRateMps(250f, 0f, 250f, 180f, bearing);
        float crankHdg = BvrFlightAi.ComputeCrankHeading(bearing, crankOffsetDeg: 58f, crankRight: true, gimbalHalfAngleDeg: 60f);
        bool inGimbal = BvrFlightAi.IsWithinRadarGimbal(crankHdg, bearing, 60f);
        float ownHeadOn = BvrFlightAi.ComputeClosureRateMps(250f, 0f, 0f, 0f, bearing);
        float ownCrank = BvrFlightAi.ComputeClosureRateMps(250f, crankHdg, 0f, 0f, bearing);
        float dualCrankClosure = BvrFlightAi.ComputeClosureRateMps(250f, crankHdg, 250f, BvrFlightAi.ComputeCrankHeading(180f, 58f, true, 60f), bearing);
        Check(inGimbal && ownCrank < ownHeadOn * 0.56f && dualCrankClosure < headOnClosure * 0.56f,
            $"Crank ({crankHdg:0}°) holds target inside 60° gimbal while cutting closure ({ownHeadOn:0}->{ownCrank:0} m/s own, {headOnClosure:0}->{dualCrankClosure:0} m/s dual)");

        // 3. Pumping target at long range kinematically defeats coasting AAM
        float rangeVsStaticKm = pl15.SimulateKinematicRangeM(8000f, 320f, avgTurnG: 2f, targetRecedeMps: 0f) / 1000f;
        float rangeVsPumpingKm = pl15.SimulateKinematicRangeM(8000f, 320f, avgTurnG: 14f, targetRecedeMps: 380f) / 1000f;
        Check(rangeVsPumpingKm < rangeVsStaticKm * 0.55f,
            $"High-G chase against pumping target cuts effective kinematic reach ({rangeVsStaticKm:0.0} km -> {rangeVsPumpingKm:0.0} km, stalls < {pl15.MinInterceptSpeedMps:0} m/s)");

        // 4. StandoffEwPod degrades radar inside its 22° corridor and leaves radars outside untouched
        var ewTestRoot = new Node3D { Name = "EwPartARoot" };
        tree.Root.AddChild(ewTestRoot);
        var pod = new StandoffEwPod
        {
            Name = "TestStandoffPod",
            SideOverride = 0,
            AimAzimuthDeg = 0f, // aiming due North (-Z)
            BeamHalfWidthDeg = 22f,
            JamStrength = 6.0f,
            MaxRangeM = 140000f,
            Position = new Vector3(0f, 8000f, 0f),
        };
        ewTestRoot.AddChild(pod);

        Vector3 inCorridorRadar = new(5000f, 25f, -50000f);   // ~5.7° off North -> inside ±22°
        Vector3 outsideRadar = new(45000f, 25f, -50000f);     // ~42° off North -> outside ±22°
        float shareInside = Ew.RangeShare(inCorridorRadar, EwBand.SearchRadar, resistance: 0.1f);
        float shareOutside = Ew.RangeShare(outsideRadar, EwBand.SearchRadar, resistance: 0.1f);
        Check(shareInside < 0.5f && Mathf.IsEqualApprox(shareOutside, 1.0f, 0.001f),
            $"StandoffEwPod (±22°) shrinks radar range share inside corridor ({shareInside:0.00}) and leaves off-axis radar untouched ({shareOutside:0.00})");

        ewTestRoot.QueueFree();
    }

    // -------------------------------------------------------------------------
    // Part B: Live BVR Duel (x8 time) + StandoffEwPod Ingress Corridor
    // -------------------------------------------------------------------------
    private static async Task PartB(SceneTree tree)
    {
        GD.Print("--- B: live 2v2 BVR duel (x8 time) & StandoffEwPod radar corridor ---");

        var airRules = (AirWingRules)AirWingRules.Load().Duplicate();
        airRules.EnforceFuelAndDeckOps = true;
        AirWingRules.SetOverride(airRules);

        var world = new Node3D { Name = "BvrLiveWorld" };
        tree.Root.AddChild(world);

        // 1. Spawn 2-ship Blue CAP (AIM-120D) at South vs 2-ship Red J-11B (PL-15) at North (~52 km apart at 9,500 m)
        var blue1 = SpawnFighter(world, 0, "BLUE_CAP_1", new Vector3(-600f, 9500f, 26000f), 0f, AircraftLoadout.J11BarcapPath);
        var blue2 = SpawnFighter(world, 0, "BLUE_CAP_2", new Vector3(600f, 9500f, 26400f), 0f, AircraftLoadout.J11BarcapPath);
        var red1 = SpawnFighter(world, 1, "RED_J11_1", new Vector3(-600f, 9500f, -26000f), 180f, AircraftLoadout.J11BarcapPath);
        var red2 = SpawnFighter(world, 1, "RED_J11_2", new Vector3(600f, 9500f, -26400f), 180f, AircraftLoadout.J11BarcapPath);

        var blueAi = new BvrFlightAi
        {
            Name = "BlueBvrAi",
            Side = 0,
            FlightCallsign = "BLUE-CAP",
            Roe = RoeState.WeaponsFree,
            AamSettingsPath = AamSettings.Aim120dPath,
            World = world,
            CrankRight = true,
            CommitAltitudeM = 9500f,
            LaunchRangeFactor = 0.70f,
        };
        world.AddChild(blueAi);
        blueAi.AddMember(blue1, 4);
        blueAi.AddMember(blue2, 4);

        var redAi = new BvrFlightAi
        {
            Name = "RedBvrAi",
            Side = 1,
            FlightCallsign = "RED-J11",
            Roe = RoeState.WeaponsFree,
            AamSettingsPath = AamSettings.Pl15Path,
            World = world,
            CrankRight = false,
            CommitAltitudeM = 9500f,
            LaunchRangeFactor = 0.70f,
        };
        world.AddChild(redAi);
        redAi.AddMember(red1, 4);
        redAi.AddMember(red2, 4);

        // 2. Spawn Blue Standoff EW Escort (J-16D / EA-18G) + ingressing Blue Striker vs 2 Red search-radar ships
        var redShipInCorridor = new Ship
        {
            Name = "RedRadar_InCorridor",
            Side = 1,
            Position = new Vector3(80000f, 0f, -45000f),
            HeadingDeg = 180f,
            Speed = 5f,
            RadarPath = "res://sensors/radar/classes/placeholder_warship_radar.tres",
        };
        var redShipOffAxis = new Ship
        {
            Name = "RedRadar_OffAxis",
            Side = 1,
            Position = new Vector3(120000f, 0f, -45000f),
            HeadingDeg = 180f,
            Speed = 5f,
            RadarPath = "res://sensors/radar/classes/placeholder_warship_radar.tres",
        };
        world.AddChild(redShipInCorridor);
        world.AddChild(redShipOffAxis);

        var blueStriker = SpawnFighter(world, 0, "BLUE_STRIKE_1", new Vector3(80000f, 1200f, -25000f), 0f, AircraftLoadout.Jh7MaritimeStrikePath);
        var blueEwEscort = SpawnFighter(world, 0, "BLUE_EW_1", new Vector3(80000f, 7500f, 5000f), 0f, AircraftLoadout.SeadEwEscortPath);
        var ewPod = StandoffEwPod.AttachTo(blueEwEscort, aimAzimuthDeg: 0f, beamHalfWidthDeg: 22f, jamStrength: 6.0f);
        ewPod.TargetNode = redShipInCorridor;

        await Frames(tree, 4);

        // Verify StandoffEwPod shrinks Red search-radar return against the ingressing striker inside ±22° while leaving off-axis radar unjammed
        var radarRules = RadarRules.Load();
        var searchSet = RadarSettings.Load("res://sensors/radar/sets/search_radar.tres");
        var strikeEcho = RadarEcho.For(blueStriker);
        if (strikeEcho != null)
        {
            ewPod.Active = false;
            var retUnjammed = RadarModel.Compute(radarRules, searchSet, redShipInCorridor.GlobalPosition + Vector3.Up * 25f, 25f, redShipInCorridor, strikeEcho);
            ewPod.Active = true;
            EmitterRegistry.Invalidate();
            var retJammed = RadarModel.Compute(radarRules, searchSet, redShipInCorridor.GlobalPosition + Vector3.Up * 25f, 25f, redShipInCorridor, strikeEcho);
            var retOffAxis = RadarModel.Compute(radarRules, searchSet, redShipOffAxis.GlobalPosition + Vector3.Up * 25f, 25f, redShipOffAxis, strikeEcho);

            Check(retJammed.JamDb > 6f && retJammed.Db < retUnjammed.Db - 6f && Mathf.IsEqualApprox(retOffAxis.JamDb, 0f, 0.01f),
                $"StandoffEwPod degraded Red in-corridor search radar by {retJammed.JamDb:0.0} dB ({retUnjammed.Db:0.0}->{retJammed.Db:0.0} dB) while off-axis radar stayed unjammed ({retOffAxis.JamDb:0.0} dB)");
        }
        else
        {
            Check(false, "RadarEcho missing on ingressing strike aircraft");
        }

        // Verify EmitterRegistry exposes StandoffEwPod directional Jammer
        bool ewRegistered = EmitterRegistry.Refresh().Any(e => e.Band == EmitterBand.Jammer && e.EmitterId == "standoff_ew_pod" && Mathf.IsEqualApprox(e.SectorHalfWidthDeg, 22f, 0.5f));
        Check(ewRegistered, "StandoffEwPod registered directional ±22° Jammer in EmitterRegistry");

        // 3. Run live 2v2 BVR duel at x8 speed
        Engine.TimeScale = 8.0;

        bool pitbullRegistered = false;
        bool blueCranked = false;
        bool redCranked = false;
        bool anyDefensive = false;

        ulong guard = Time.GetTicksMsec() + 45000;
        while (Time.GetTicksMsec() < guard)
        {
            await WaitGame(tree, 0.25);

            if (blueAi.CranksExecuted > 0) blueCranked = true;
            if (redAi.CranksExecuted > 0) redCranked = true;

            var emitters = EmitterRegistry.Active();
            for (int i = 0; i < emitters.Count; i++)
                if (emitters[i].Band == EmitterBand.ActiveSeeker)
                    pitbullRegistered = true;

            if (blueAi.NotchesExecuted + blueAi.PumpsExecuted + redAi.NotchesExecuted + redAi.PumpsExecuted > 0)
                anyDefensive = true;

            if (blueAi.ShotsFired > 0 && redAi.ShotsFired > 0 && blueCranked && redCranked && pitbullRegistered && anyDefensive)
                break;
        }

        Check(blueAi.ShotsFired > 0 && redAi.ShotsFired > 0,
            $"2v2 BVR duel launched Fox-3 salvos (Blue AIM-120D={blueAi.ShotsFired}, Red PL-15={redAi.ShotsFired})");
        Check(blueCranked && redCranked,
            $"Both flights executed Crank inside 60° gimbal after Fox-3 launch (Blue cranks={blueAi.CranksExecuted}, Red cranks={redAi.CranksExecuted})");
        Check(pitbullRegistered,
            "Active AAM seeker transitioned to Pitbull and registered ActiveSeeker in EmitterRegistry");
        Check(anyDefensive,
            $"Pitbull RWR warning triggered autonomous defensive Notch/Pump (Blue N={blueAi.NotchesExecuted}/P={blueAi.PumpsExecuted}, Red N={redAi.NotchesExecuted}/P={redAi.PumpsExecuted})");

        Engine.TimeScale = 1.0;
        world.QueueFree();
        await Frames(tree, 2);
    }

    private static NavalWargame.Aircraft.Aircraft SpawnFighter(Node world, int side, string callsign, Vector3 pos, float headingDeg, string loadoutPath)
    {
        var ac = new NavalWargame.Aircraft.Aircraft
        {
            Name = callsign,
            Side = side,
            Callsign = callsign,
            LoadoutPath = loadoutPath,
            HomePositionOverride = pos with { Y = 0f },
            World = world,
            Position = pos,
        };
        world.AddChild(ac);
        ac.GlobalPosition = pos;
        ac.SetHeadingImmediate(headingDeg);
        return ac;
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
