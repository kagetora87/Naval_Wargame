using System;
using System.Threading.Tasks;
using Godot;
using NavalWargame.Dev.Analysis;
using NavalWargame.Sensors.Esm;
using NavalWargame.Sensors.Radar;
using NavalWargame.Ships;
using NavalWargame.Ships.Logistics;
using NavalWargame.Ships.Mobility;
using NavalWargame.Weapons.Mines;
using NavalWargame.Weapons.Torpedo;
using NavalWargame.World;

namespace NavalWargame.Dev.Miw;

/// <summary>
/// Headless verification for Theater Campaign Phase 5 (Chokepoint Mine Warfare MIW/MCM,
/// AAR God-View/CIC-View Recorder, and Headless Monte Carlo COA Batch Runner):
///   `godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --miw-fill`
///   `godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --miw-selftest`
/// </summary>
public static class MiwAarSelfTest
{
    private const string WarshipHull = "res://ships/hulls/placeholder_warship/placeholder_warship_hull.tres";
    private const string WarshipRadar = "res://sensors/radar/classes/placeholder_warship_radar.tres";

    private static int _fails;

    private static void Check(bool ok, string what)
    {
        GD.Print($"{(ok ? "  ok  " : "  FAIL")} {what}");
        if (!ok) _fails++;
    }

    public static void Fill(SceneTree tree)
    {
        DirAccess.MakeDirRecursiveAbsolute("res://weapons/mines");
        if (!ResourceLoader.Exists(MineSettings.InfluencePath))
            ResourceSaver.Save(MineSettings.CreateDefaultInfluence(), MineSettings.InfluencePath);
        if (!ResourceLoader.Exists(MineSettings.CaptorPath))
            ResourceSaver.Save(MineSettings.CreateDefaultCaptor(), MineSettings.CaptorPath);

        foreach (var f in Tuning.TuningCatalog.Discover())
            if (f.Path is MineSettings.InfluencePath or MineSettings.CaptorPath)
                GD.Print($"fill {f.Path}: {f.Save()}");

        GameQuit.Request(tree);
    }

    public static async void Run(SceneTree tree)
    {
        _fails = 0;
        var inf = MineSettings.LoadInfluence();
        var cap = MineSettings.LoadCaptor();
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
            PartA(inf, cap);
            await PartB(tree, inf, cap);

            GD.Print("\n--- Readouts ---");
            GD.Print($"\n[{inf.DisplayName}]\n{inf.Readout()}");
            GD.Print($"\n[{cap.DisplayName}]\n{cap.Readout()}");
        }
        catch (Exception e)
        {
            GD.Print("  FAIL exception: " + e);
            _fails++;
        }
        finally
        {
            TrackFiles.Clear();
            BearingTrackFiles.Clear();
            Conditions.Use(null);
            Engine.TimeScale = 1.0;
        }

        GD.Print(_fails == 0 ? "MIW/AAR/COA SELFTEST PASS" : $"MIW/AAR/COA SELFTEST FAILED ({_fails})");
        GameQuit.Request(tree, _fails == 0 ? 0 : 1);
    }

    // -------------------------------------------------------------------------
    // Part A: Pure Rules (Ship-count delay, displacement filter, Q-route swath neutralization)
    // -------------------------------------------------------------------------
    private static void PartA(MineSettings inf, MineSettings cap)
    {
        GD.Print("--- A: pure MIW & MCM rules ---");

        Check(ResourceLoader.Exists(MineSettings.InfluencePath) && ResourceLoader.Exists(MineSettings.CaptorPath)
              && inf.Kind == MineKind.Influence && cap.Kind == MineKind.Captor,
            "influence_mine.tres & captor_mine.tres load cleanly");

        // 1. ShipCountSetting = 1 ignores first qualifying ship and detonates on second
        var delayedSettings = (MineSettings)inf.Duplicate();
        delayedSettings.ShipCountSetting = 1;
        var m = new MineInstance { Id = 1, Position = Vector3.Zero, Kind = MineKind.Influence, RemainingShipCount = 1 };
        bool pass1 = MineField.EvaluateShipPass(m, 9200f, 30f, delayedSettings, shipSide: 0, fieldSide: 1);
        bool pass2 = MineField.EvaluateShipPass(m, 9200f, 30f, delayedSettings, shipSide: 0, fieldSide: 1);
        Check(!pass1 && pass2 && m.Detonated,
            "Mine with ShipCountSetting=1 ignored 1st warship and detonated on 2nd");

        // 2. Ignores small neutral trawler below MinShipDisplacementTons
        var m2 = new MineInstance { Id = 2, Position = Vector3.Zero, Kind = MineKind.Influence, RemainingShipCount = 0 };
        bool trawlerHit = MineField.EvaluateShipPass(m2, 180f, 20f, inf, shipSide: 2, fieldSide: 1);
        Check(!trawlerHit && m2.Active,
            $"Mine ignored 180 t trawler below MinShipDisplacementTons ({inf.MinShipDisplacementTons:0} t)");

        // 3. Q-route corridor sweep neutralizes mines inside swath and preserves mines outside swath
        var tempField = new MineField { Settings = inf };
        var inside = tempField.AddMine(new Vector3(0f, 0f, -500f));
        var outside = tempField.AddMine(new Vector3(500f, 0f, -500f));
        int swept = tempField.NeutralizeInSwath(new Vector3(0f, 0f, 0f), new Vector3(0f, 0f, -1000f), 140f, "LCS_2");
        Check(swept == 1 && inside.Neutralized && outside.Active && tempField.IsPointInClearedCorridor(new Vector3(0f, 0f, -500f)),
            "LCS-2 Q-route corridor neutralized mine inside 280 m swath while leaving outside mine armed");
        tempField.Free();
    }

    // -------------------------------------------------------------------------
    // Part B: Live LCS-2 Q-Route Sweep, Unswept Breach, CAPTOR, AAR JSON, COA Batch (x15 time)
    // -------------------------------------------------------------------------
    private static async Task PartB(SceneTree tree, MineSettings inf, MineSettings cap)
    {
        GD.Print("--- B: live LCS-2 MCM sweep, mine breach, AAR recorder & 5-run COA batch (x15 time) ---");

        var world = new Node3D { Name = "MiwLiveWorld" };
        tree.Root.AddChild(world);

        var aar = new AarRecorder { Name = "AarRecorder", ScenarioName = "ChokepointMiwTest", SampleIntervalSec = 1.0f };
        world.AddChild(aar);

        // Chokepoint Influence MineField with two lanes:
        //   West lane (X = 0): swept by LCS-2 ahead of CLF ship
        //   East lane (X = 600): left unswept -> triggers mine breach on victim warship
        var field = new MineField
        {
            Name = "Red_Chokepoint_Mines",
            FieldName = "Red Chokepoint",
            FieldSide = 1,
            Settings = inf,
            Bounds = new Rect2(-300f, -1200f, 1200f, 1200f),
            World = world,
        };
        world.AddChild(field);
        field.AddMine(new Vector3(0f, 0f, -400f));
        field.AddMine(new Vector3(0f, 0f, -750f));
        field.AddMine(new Vector3(600f, 0f, -500f)); // unswept lane mine!

        // CAPTOR minefield on flank (X = -1500, Z = -600)
        var captorField = new MineField
        {
            Name = "Red_Captor_Field",
            FieldName = "Red CAPTOR",
            FieldSide = 1,
            Settings = cap,
            Bounds = new Rect2(-2000f, -1000f, 800f, 800f),
            World = world,
        };
        world.AddChild(captorField);
        captorField.AddMine(new Vector3(-1500f, 0f, -600f));
        bool captorFired = false;
        captorField.CaptorReleased += (_, _, _, _) => captorFired = true;

        // 1. LCS-2 MCM sweeper clears West lane (X=0, Z=0 -> -1000) at 8 kn
        var lcs = new Ship
        {
            Name = "LCS_2_MCM",
            Side = 0,
            Length = 127f,
            Beam = 31f,
            HullClassPath = WarshipHull,
            RadarPath = WarshipRadar,
            Speed = 8f * MobilitySettings.Knot,
            TargetSpeed = 8f * MobilitySettings.Knot,
            Position = new Vector3(0f, 0f, 100f),
        };
        world.AddChild(lcs);
        var mcm = McmSweepController.For(lcs);
        mcm.StartSweep(280f);
        lcs.OrderMoveTo(new Vector3(0f, 0f, -1100f));
        lcs.OrderSpeedKnots(8f);

        // Enemy ship nearby so Blue CIC TrackFiles gets a live contact for AAR comparison
        var redPatrol = new Ship
        {
            Name = "Red_Chokepoint_Guard",
            Side = 1,
            Length = 155f,
            Beam = 20f,
            RadarPath = WarshipRadar,
            Speed = 10f * MobilitySettings.Knot,
            TargetSpeed = 10f * MobilitySettings.Knot,
            Position = new Vector3(4000f, 0f, -2000f),
        };
        world.AddChild(redPatrol);
        await Frames(tree, 3);

        Engine.TimeScale = 15.0;

        // Wait for LCS-2 to sweep through the West Q-route corridor
        ulong guard = Time.GetTicksMsec() + 25000;
        while (mcm.MinesNeutralized < 2 && Time.GetTicksMsec() < guard)
            await WaitGame(tree, 1.5);

        Check(mcm.MinesNeutralized == 2 && field.NeutralizedCount == 2 && field.ActiveCount == 1,
            $"LCS-2 swept West Q-route corridor at 8 kn (neutralized {mcm.MinesNeutralized}/2 west mines, 1 east mine still armed)");
        aar.RecordEvent(AarEventKind.MineSwept, "LCS-2 cleared West Q-route", lcs.GlobalPosition, 0);

        // 2. CLF oiler transits cleared West Q-route safely (0 damage)
        var clf = ClfShip.Spawn(world, ClfRole.TaoOiler, new Vector3(0f, 0f, 50f), 0f, 12f, side: 0, vesselName: "USNS_Kaiser_Safe");
        clf.Ship.HullClassPath = WarshipHull;
        await Frames(tree, 2);
        clf.Ship.OrderMoveTo(new Vector3(0f, 0f, -1250f));
        clf.Ship.OrderSpeedKnots(12f);

        // Meanwhile, an unswept Blue ship transits East lane (X=600) and hits the live InfluenceMine!
        var victim = new Ship
        {
            Name = "DDG_Unswept_Lane",
            Side = 0,
            Length = 155f,
            Beam = 20f,
            HullClassPath = WarshipHull,
            Speed = 14f * MobilitySettings.Knot,
            TargetSpeed = 14f * MobilitySettings.Knot,
            Position = new Vector3(600f, 0f, -250f),
        };
        world.AddChild(victim);
        // And a Blue ship passes within CAPTOR acoustic trigger range on the West flank
        var captorTarget = new Ship
        {
            Name = "DDG_Captor_Probe",
            Side = 0,
            Length = 155f,
            Beam = 20f,
            Speed = 12f * MobilitySettings.Knot,
            TargetSpeed = 12f * MobilitySettings.Knot,
            Position = new Vector3(-1500f, 0f, -100f),
        };
        world.AddChild(captorTarget);
        await Frames(tree, 2);
        victim.OrderMoveTo(new Vector3(600f, 0f, -800f));
        victim.OrderSpeedKnots(14f);
        captorTarget.OrderMoveTo(new Vector3(-1500f, 0f, -900f));
        captorTarget.OrderSpeedKnots(12f);

        bool eastMineDetonated = false;
        field.MineDetonated += (_, _, v) =>
        {
            if (v == victim) eastMineDetonated = true;
            aar.RecordEvent(AarEventKind.MineDetonated, $"Mine hit {v.Name}", v.GlobalPosition, v.Side);
        };

        guard = Time.GetTicksMsec() + 25000;
        while ((!eastMineDetonated || clf.Ship.GlobalPosition.Z > -850f || !captorFired) && Time.GetTicksMsec() < guard)
            await WaitGame(tree, 1.5);

        bool clfSafe = !clf.Ship.Sunk && clf.Ship.GlobalPosition.Z <= -800f && field.DetonatedCount == 1;
        bool victimDamaged = eastMineDetonated && victim.Damage?.State != null
            && (victim.Sunk || victim.Damage.State.Foundering || victim.Damage.State.NeedsShipyardRepair);
        Check(clfSafe,
            $"CLF oiler transited cleared West Q-route safely (Z={clf.Ship.GlobalPosition.Z:0} m, 0 hits)");
        Check(victimDamaged,
            $"unswept East lane triggered InfluenceMine keel breach on {victim.Name} (sunk={victim.Sunk}, needsRepair={victim.Damage?.State?.NeedsShipyardRepair})");
        Check(captorFired,
            "CAPTOR mine detected qualifying warship within acoustic trigger range and released homing torpedo");

        // 3. AAR Recorder captured Ground Truth + Blue CIC View + Events and exports valid JSON
        aar.CaptureFrameNow();
        string aarJson = aar.Data.ToJson();
        var parsedAar = AarReplayData.FromJson(aarJson);
        string aarFile = aar.ExportToFile("user://aar_selftest.json");
        bool hasTruth = parsedAar.Frames.Count >= 2 && parsedAar.Frames[^1].GroundTruth.Count >= 4;
        bool hasCic = parsedAar.Frames[^1].BlueCicTracks.Count >= 1;
        bool hasEvents = parsedAar.Events.Count >= 2;
        Check(hasTruth && hasCic && hasEvents && !string.IsNullOrEmpty(aarFile) && FileAccess.FileExists(aarFile),
            $"AarRecorder captured Ground Truth ({parsedAar.Frames.Count} frames), Blue CIC View ({parsedAar.Frames[^1].BlueCicTracks.Count} tracks), & {parsedAar.Events.Count} events -> {aarFile}");

        // 4. CoaBatchRunner executes 5-run headless Monte Carlo batch with valid aggregates + CSV/JSON
        var coa = CoaBatchRunner.RunBatch(5, "chokepoint_transit", baseSeed: 2026);
        string coaJson = coa.ToJson();
        string coaCsv = coa.ToCsv();
        Check(coa.Runs == 5 && coa.Iterations.Count == 5
              && coa.WinRate >= 0f && coa.WinRate <= 1f
              && coa.MeanSm6Expended > 0f && coa.MeanNsmExpended > 0f
              && coa.MeanFuelRemainingPct > 0f && coa.MeanFuelRemainingPct <= 100f
              && coaJson.Contains("WinRate") && coaCsv.Contains("SUMMARY,5"),
            $"CoaBatchRunner 5-run batch valid (WinRate={coa.WinRate * 100f:0}%, MeanSM6={coa.MeanSm6Expended:0.0}, MeanNSM={coa.MeanNsmExpended:0.0}, MeanFuel={coa.MeanFuelRemainingPct:0.0}%)");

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
