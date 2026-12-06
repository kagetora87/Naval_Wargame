using System;
using System.Threading.Tasks;
using Godot;
using NavalWargame.Sensors.Radar;
using NavalWargame.Sensors.Sonar;
using NavalWargame.Ships;
using NavalWargame.Ships.Logistics;
using NavalWargame.Ships.Mobility;
using NavalWargame.Ships.Orders;
using NavalWargame.Ships.Wsm;
using NavalWargame.World;

namespace NavalWargame.Dev.Wsm;

/// <summary>
/// Headless verification for Theater Campaign Phase 3 (Delegated CWC OPTASK Command-by-Negation
/// &amp; True WSM Submarine Comms Windows):
///   `godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --wsm-fill`
///   `godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --wsm-selftest`
/// </summary>
public static class WsmSelfTest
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
        DirAccess.MakeDirRecursiveAbsolute("res://ships/wsm");
        if (!ResourceLoader.Exists(WsmRules.Path))
        {
            var r = new WsmRules { EnforceSubComms = false };
            ResourceSaver.Save(r, WsmRules.Path);
        }
        else if (ResourceLoader.Load<WsmRules>(WsmRules.Path) is { } loaded)
        {
            loaded.EnforceSubComms = false;
            ResourceSaver.Save(loaded, WsmRules.Path);
        }

        foreach (var f in Tuning.TuningCatalog.Discover())
            if (f.Path == WsmRules.Path)
                GD.Print($"fill {f.Path}: {f.Save()}");

        GameQuit.Request(tree);
    }

    public static async void Run(SceneTree tree)
    {
        _fails = 0;
        var defaultRules = WsmRules.Load();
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
            PartA(tree, defaultRules);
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
            WsmRules.SetOverride(null);
            LogisticsRules.SetOverride(null);
            TrackFiles.Clear();
            Conditions.Use(null);
            Engine.TimeScale = 1.0;
        }

        GD.Print(_fails == 0 ? "WSM SELFTEST PASS" : $"WSM SELFTEST FAILED ({_fails})");
        GameQuit.Request(tree, _fails == 0 ? 0 : 1);
    }

    // -------------------------------------------------------------------------
    // Part A: Pure Rules (WSM lockout gate, OPTASK leg transition, quiet ASW speed, override)
    // -------------------------------------------------------------------------
    private static void PartA(SceneTree tree, WsmRules defaultRules)
    {
        GD.Print("--- A: pure WSM & OPTASK rules ---");

        Check(ResourceLoader.Exists(WsmRules.Path) && !defaultRules.EnforceSubComms,
            $"wsm_rules.tres loads with EnforceSubComms={defaultRules.EnforceSubComms} (backward-compatible default)");

        var enforced = new WsmRules
        {
            EnforceSubComms = true,
            PeriscopeDepthMaxM = 20f,
            PeriscopeSyncDepthM = 15f,
            PatrolDepthBelowLayerM = 140f,
        };

        bool deepOk = SubmarineComms.CanReceiveDirectOrder(140f, enforced, out string deepReason, "T+12:00");
        bool pdOk = SubmarineComms.CanReceiveDirectOrder(15f, enforced, out string pdReason);
        bool offOk = SubmarineComms.CanReceiveDirectOrder(140f, defaultRules, out _);
        Check(!deepOk && deepReason.Contains("WSM LOCKED") && pdOk && offOk,
            $"WSM lockout rejects deep sub orders ({deepReason}) and accepts at periscope depth ({pdReason}) or when off");

        // BarrierPatrol leg transitions cleanly between A and B
        Vector3 a = new(0f, 0f, 0f);
        Vector3 b = new(4000f, 0f, 0f);
        int legMid = OptaskExecutor.EvaluateBarrierLeg(new Vector3(2000f, 0f, 0f), a, b, 1, 350f, out bool revMid);
        int legEnd = OptaskExecutor.EvaluateBarrierLeg(new Vector3(3800f, 0f, 0f), a, b, 1, 350f, out bool revEnd);
        int legBack = OptaskExecutor.EvaluateBarrierLeg(new Vector3(150f, 0f, 0f), a, b, 0, 350f, out bool revBack);
        Check(!revMid && legMid == 1 && revEnd && legEnd == 0 && revBack && legBack == 1,
            "BarrierPatrol transitions cleanly between leg A->B and B->A at endpoint turn radius");

        // ASW prosecution quiet speed drops below cavitation threshold
        float cavSurface = SonarModel.CavitationSpeedKnots(5f, false, SonarRules.Load());
        float quietKn = OptaskExecutor.ComputeQuietAswSpeedKn(22f, 5f, false, enforced);
        Check(quietKn < cavSurface,
            $"AswProsecutionBox slows below cavitation speed ({quietKn:0.0} kn < {cavSurface:0.0} kn cavitation)");

        // Command by Negation override and resume
        var dummyShip = new Ship { Name = "Optask_UnitTest_Ship", Side = 0, Position = Vector3.Zero };
        tree.Root.AddChild(dummyShip);
        var exec = dummyShip.AssignOptask(OptaskOrder.BarrierPatrol(a, b, 15f));
        bool runningBefore = exec.IsExecuting && !exec.OverriddenByCommander;
        dummyShip.OrderMoveTo(new Vector3(1500f, 0f, 1500f));
        bool pausedAfterManual = exec.OverriddenByCommander && !exec.IsExecuting;
        exec.ResumeOptask();
        bool resumedAfter = !exec.OverriddenByCommander && exec.IsExecuting;
        Check(runningBefore && pausedAfterManual && resumedAfter,
            "OptaskExecutor yields immediately on manual commander override and resumes via ResumeOptask()");
        dummyShip.QueueFree();
    }

    // -------------------------------------------------------------------------
    // Part B: Live Sub + Escorts (x20 time)
    // -------------------------------------------------------------------------
    private static async Task PartB(SceneTree tree)
    {
        GD.Print("--- B: live Virginia SSN WSM comms & 2-ship BarrierPatrol (x20 time) ---");

        var wsm = new WsmRules
        {
            EnforceSubComms = true,
            PeriscopeDepthMaxM = 20f,
            PeriscopeSyncDepthM = 15f,
            PatrolDepthBelowLayerM = 140f,
            DefaultBroadcastIntervalSec = 3600f, // keep scheduled window far out so VLF Bell-Ringer drives sync
            BroadcastWindowSec = 40f,
            VlfAckDelaySec = 6f,
            OverheadThreatClearRadiusM = 3500f,
            WaypointTurnRadiusM = 400f,
        };
        var log = new LogisticsRules
        {
            EnforceFuelAndAmmo = false,
            LogisticsTimeScale = 0.25f, // 40s window -> 10s game time; 6s VLF ack -> 1.5s game time
        };
        WsmRules.SetOverride(wsm);
        LogisticsRules.SetOverride(log);
        TrackFiles.Clear();

        var world = new Node3D { Name = "WsmLiveWorld" };
        tree.Root.AddChild(world);

        // 1. Blue Virginia SSN deep below thermocline (140 m) in a WSM zone
        var sub = new Submarine
        {
            Name = "SSN_Virginia_774",
            Side = 0,
            CurrentDepthMeters = 140f,
            Speed = 4f,
            TargetSpeed = 4f,
            RadarPath = WarshipRadar,
            MobilityPath = WarshipMob,
            Position = new Vector3(0f, 0f, 0f),
        };
        world.AddChild(sub);

        // Red surface warship at 5.5 km (loud at 22 kn -> strong passive sonar detection, outside 3.5 km overhead threat hold)
        var redShip = new Ship
        {
            Name = "Red_Surface_Contact",
            Side = 1,
            Length = 155f,
            Beam = 20f,
            Speed = 22f * MobilitySettings.Knot,
            TargetSpeed = 22f * MobilitySettings.Knot,
            RadarPath = WarshipRadar,
            MobilityPath = WarshipMob,
            Position = new Vector3(5500f, 0f, 0f),
        };
        world.AddChild(redShip);
        await Frames(tree, 3);

        var zone = WsmZone.Create("WSM-NORTH", new Rect2(-4000f, -4000f, 8000f, 8000f),
            OptaskOrder.AswProsecutionBox(new Rect2(-4000f, -4000f, 8000f, 8000f), 8f),
            patrolDepthM: 140f, broadcastIntervalSec: 3600f, broadcastWindowSec: 40f);
        sub.Comms.AssignZone(zone);

        Engine.TimeScale = 20.0;

        // Wait for passive sonar scan while deep
        ulong guard = Time.GetTicksMsec() + 15000;
        while (sub.Comms.PendingContactReports.Count == 0 && Time.GetTicksMsec() < guard)
            await WaitGame(tree, 1.5);

        bool bufferedWhileDeep = sub.Comms.PendingContactReports.Count > 0;
        bool notInTrackFilesYet = TrackFiles.Find(0, redShip) == null;
        var subRadarEcho = sub.GetNodeOrNull<RadarEcho>("RadarEcho");
        bool radarHiddenDeep = subRadarEcho == null || subRadarEcho.RadarInvisible;
        Check(bufferedWhileDeep && notInTrackFilesYet && radarHiddenDeep,
            $"deep Virginia SSN ({sub.CurrentDepthMeters:0} m) buffered Red sonar contact locally ({sub.Comms.PendingContactReports.Count} pending, 0 in Blue TrackFiles, radar-hidden)");

        // Direct order while deep must be rejected
        var queuedOrder = OptaskOrder.TransitAndStage(new Vector3(-6000f, 0f, -2000f), 10f, "RELOCATE WEST");
        bool directAccepted = SubmarineComms.TryIssueOrder(sub, queuedOrder, out string lockReason);
        Check(!directAccepted && lockReason.Contains("WSM LOCKED"),
            $"direct order rejected while deep ({lockReason})");

        // Send VLF Bell-Ringer with queued order -> sub ascends to periscope depth, exposes mast, flushes track, accepts order, dives back deep
        SubmarineComms.SendVlfBellRinger(sub, queuedOrder);
        bool reachedPeriscope = false;
        bool mastExposedAtPd = false;
        bool flushedToTracks = false;
        bool orderApplied = false;
        bool divedBackDeep = false;

        guard = Time.GetTicksMsec() + 25000;
        while (Time.GetTicksMsec() < guard)
        {
            await WaitGame(tree, 1.0);
            if (sub.CurrentDepthMeters <= wsm.PeriscopeDepthMaxM)
            {
                reachedPeriscope = true;
                if (subRadarEcho == null || !subRadarEcho.RadarInvisible) mastExposedAtPd = true;
            }
            if (TrackFiles.Find(0, redShip) != null && sub.Comms.ReportsFlushed > 0)
                flushedToTracks = true;
            if (sub.Optask?.ActiveOrder == queuedOrder)
                orderApplied = true;
            if (reachedPeriscope && flushedToTracks && orderApplied
                && sub.CurrentDepthMeters > 80f && sub.Comms.State == WsmCommsState.DeepAutonomous)
            {
                divedBackDeep = true;
                break;
            }
        }

        Check(reachedPeriscope && mastExposedAtPd,
            $"VLF Bell-Ringer brought SSN to periscope depth (mast exposed, syncs={sub.Comms.SyncsCompleted})");
        Check(flushedToTracks && orderApplied,
            $"periscope sync flushed buffered contact into Blue TrackFiles ({sub.Comms.ReportsFlushed} uploaded) and activated queued OPTASK");
        Check(divedBackDeep,
            $"SSN dived back below thermocline after sync ({sub.CurrentDepthMeters:0} m, state={sub.Comms.State})");

        // 2. Two-ship Blue BarrierPatrol paces patrol line autonomously
        Vector3 pA = new(-12000f, 0f, 8000f);
        Vector3 pB = new(-10200f, 0f, 8000f); // 1.8 km barrier line for brisk multi-leg verification
        var escort1 = new Ship
        {
            Name = "DDG_Barrier_1",
            Side = 0,
            Length = 155f,
            Beam = 20f,
            Speed = 16f * MobilitySettings.Knot,
            TargetSpeed = 16f * MobilitySettings.Knot,
            Acceleration = 2.0f,
            Position = pA,
        };
        var escort2 = new Ship
        {
            Name = "DDG_Barrier_2",
            Side = 0,
            Length = 155f,
            Beam = 20f,
            Speed = 16f * MobilitySettings.Knot,
            TargetSpeed = 16f * MobilitySettings.Knot,
            Acceleration = 2.0f,
            Position = pB,
        };
        world.AddChild(escort1);
        world.AddChild(escort2);
        await Frames(tree, 2);

        var ex1 = escort1.AssignOptask(OptaskOrder.BarrierPatrol(pA, pB, 18f, engageHostile: false));
        var ex2 = escort2.AssignOptask(OptaskOrder.BarrierPatrol(pA, pB, 18f, engageHostile: false));

        guard = Time.GetTicksMsec() + 20000;
        while ((ex1.LegsCompleted < 2 || ex2.LegsCompleted < 2) && Time.GetTicksMsec() < guard)
            await WaitGame(tree, 2.0);

        Check(ex1.LegsCompleted >= 2 && ex2.LegsCompleted >= 2,
            $"2-ship BarrierPatrol paced line autonomously (escort1 legs={ex1.LegsCompleted}, escort2 legs={ex2.LegsCompleted})");

        // Command by Negation on live escort
        escort1.OrderMoveTo(new Vector3(-15000f, 0f, 12000f));
        Check(ex1.OverriddenByCommander && !ex1.IsExecuting,
            "manual move order paused escort1 OPTASK (Command by Negation)");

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
        ulong guard = Time.GetTicksMsec() + 30000;
        while (elapsed < gameSeconds && Time.GetTicksMsec() < guard)
        {
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
            elapsed += tree.Root.GetProcessDeltaTime();
        }
    }
}
