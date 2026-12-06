using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using NavalWargame.Ai.Opfor;
using NavalWargame.Dev.Analysis;
using NavalWargame.Sensors.Esm;
using NavalWargame.Sensors.Radar;
using NavalWargame.Ships;
using NavalWargame.Weapons;
using NavalWargame.Weapons.Decoys;
using NavalWargame.Weapons.Doctrine;
using NavalWargame.World;

namespace NavalWargame.Dev.Opfor;

/// <summary>
/// Headless verification for Slice 4 Phase 5 (OpFor Doctrines, AAR Event Logging &amp; Monte Carlo COA Integration):
///   <c>godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --opfor-presets-fill</c>
///   <c>godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --opfor-doctrine-selftest</c>
/// </summary>
public static class OpforDoctrineSelfTest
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

    public static void Fill(SceneTree tree)
    {
        foreach (string line in OpforPresets.SaveAllPresets())
            GD.Print($"preset-fill {line}");
        GameQuit.Request(tree, 0);
    }

    public static async void Run(SceneTree tree)
    {
        _fails = 0;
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
            OpforRules.SetOverride(null);
            RoeEvaluator.ClearOverrides();
            TrackFiles.Clear();
            BearingTrackFiles.Clear();
            Conditions.Use(null);
            Engine.TimeScale = 1.0;
        }

        GD.Print(_fails == 0 ? "OPFOR DOCTRINE SELFTEST PASS" : $"OPFOR DOCTRINE SELFTEST FAILED ({_fails})");
        GameQuit.Request(tree, _fails == 0 ? 0 : 1);
    }

    // -------------------------------------------------------------------------
    // Part A: Doctrine Presets (.tres) & 3-Run Headless CoaBatchRunner Comparison
    // -------------------------------------------------------------------------
    private static void PartA()
    {
        GD.Print("--- A: OpFor doctrine presets & 3-run CoaBatchRunner metrics ---");

        // 1. All 3 presets exist on disk and load cleanly with distinct parameters
        foreach (var d in OpforPresets.AllDoctrines)
        {
            string path = OpforPresets.PathFor(d);
            bool exists = ResourceLoader.Exists(path);
            var loaded = OpforPresets.Load(d);
            Check(exists && loaded != null && loaded.Doctrine == d && !loaded.Enabled,
                $"preset {path} exists & loads cleanly (doctrine={loaded?.Doctrine}, sat={loaded?.SaturationFactor:0.00}×, tq≥{loaded?.FirmMinTq}, retreat<{loaded?.PreservationThreshold * 100f:0}%)");
        }

        var cautious = OpforPresets.Load(OpforDoctrine.CautiousBastion);
        var aggressive = OpforPresets.Load(OpforDoctrine.AggressiveSaturation);
        var asymmetric = OpforPresets.Load(OpforDoctrine.AsymmetricGrayZone);

        Check(cautious.FirmMinTq > aggressive.FirmMinTq
              && cautious.ManageRedEmcon && !aggressive.ManageRedEmcon
              && cautious.PreservationThreshold > aggressive.PreservationThreshold,
            "CautiousBastion has stricter TQ/EMCON and earlier preservation retreat than AggressiveSaturation");

        Check(Mathf.IsEqualApprox(aggressive.SaturationFactor, 1.60f, 0.01f)
              && asymmetric.PrecursorWaveCount >= aggressive.PrecursorWaveCount
              && asymmetric.MilitiaRelayIntervalSec < cautious.MilitiaRelayIntervalSec,
            "AggressiveSaturation uses 1.6× saturation; AsymmetricGrayZone maximizes drone swarms & fast militia relay");

        // 2. CLI parser round-trip
        Check(OpforPresets.TryParse("cautious_bastion", out var p1) && p1 == OpforDoctrine.CautiousBastion
              && OpforPresets.TryParse("aggressive_saturation", out var p2) && p2 == OpforDoctrine.AggressiveSaturation
              && OpforPresets.TryParse("asymmetric_gray_zone", out var p3) && p3 == OpforDoctrine.AsymmetricGrayZone,
            "OpforPresets.TryParse resolves all 3 CLI doctrine names");

        // 3. 3-run headless CoaBatchRunner across all 3 doctrines produces distinct metrics & deterministic replay
        var batchCautious = CoaBatchRunner.RunBatch(3, "chokepoint_transit", baseSeed: 2026, opforDoctrine: "cautious_bastion");
        var batchAggressive = CoaBatchRunner.RunBatch(3, "chokepoint_transit", baseSeed: 2026, opforDoctrine: "aggressive_saturation");
        var batchAsymmetric = CoaBatchRunner.RunBatch(3, "chokepoint_transit", baseSeed: 2026, opforDoctrine: "asymmetric_gray_zone");
        var batchAggRepeat = CoaBatchRunner.RunBatch(3, "chokepoint_transit", baseSeed: 2026, opforDoctrine: "aggressive_saturation");

        Check(batchAggressive.MeanSm6Expended > batchCautious.MeanSm6Expended,
            $"AggressiveSaturation forces higher Blue SM-6 expenditure than CautiousBastion ({batchAggressive.MeanSm6Expended:0.0} vs {batchCautious.MeanSm6Expended:0.0})");
        Check(batchAsymmetric.MeanNsmExpended != batchCautious.MeanNsmExpended || batchAsymmetric.MeanSm6Expended != batchAggressive.MeanSm6Expended,
            $"AsymmetricGrayZone produces distinct COA metrics (SM6={batchAsymmetric.MeanSm6Expended:0.0}, NSM={batchAsymmetric.MeanNsmExpended:0.0}, RedLost={batchAsymmetric.MeanRedShipsLost:0.2})");
        Check(Mathf.IsEqualApprox(batchAggressive.MeanSm6Expended, batchAggRepeat.MeanSm6Expended, 0.001f)
              && Mathf.IsEqualApprox(batchAggressive.WinRate, batchAggRepeat.WinRate, 0.001f),
            "seeded CoaBatchRunner with --opfor-doctrine is 100% reproducible");
    }

    // -------------------------------------------------------------------------
    // Part B: Live AAR Event Logging (God-View-Only OpFor Decision Markers in JSON)
    // -------------------------------------------------------------------------
    private static async Task PartB(SceneTree tree)
    {
        GD.Print("--- B: live AarRecorder Red AI telemetry JSON (God View only, hidden in CIC View) ---");

        TrackFiles.Clear();
        BearingTrackFiles.Clear();
        RoeEvaluator.ClearOverrides();

        var world = new Node3D { Name = "OpforDoctrineAarWorld" };
        tree.Root.AddChild(world);

        var rules = (OpforRules)OpforPresets.Load(OpforDoctrine.AggressiveSaturation).Duplicate();
        rules.Enabled = true;
        rules.UpdateIntervalSec = 0.4f;
        OpforRules.SetOverride(rules);

        var aar = new AarRecorder { Name = "AarRecorder", ScenarioName = "OpforDoctrineCheck", SampleIntervalSec = 2.0f };
        var director = new OpforDirector { Name = "OpforDirector" };
        var strikeCmd = new OpforStrikeCommander { Name = "OpforStrikeCommander" };
        var bda = new OpforBdaAndLogistics { Name = "OpforBdaAndLogistics" };
        world.AddChild(aar);
        world.AddChild(director);
        world.AddChild(strikeCmd);
        world.AddChild(bda);

        var blueDdg = new Ship
        {
            Name = "Blue_DDG_AAR",
            Side = 0,
            ModelPath = DdgModel,
            MobilityPath = WarshipMob,
            RadarPath = WarshipRadar,
            Length = 155f,
            Beam = 20f,
            Speed = 10f,
            TargetSpeed = 10f,
            Position = new Vector3(0f, 0f, 0f),
        };
        var red1 = new Ship
        {
            Name = "Red_DDG_AAR_1",
            Side = 1,
            ModelPath = LcsModel,
            MobilityPath = WarshipMob,
            RadarPath = WarshipRadar,
            Length = 43f,
            Beam = 12f,
            Speed = 0f,
            Position = new Vector3(-5000f, 0f, 18_000f),
        };
        var red2 = new Ship
        {
            Name = "Red_DDG_AAR_2",
            Side = 1,
            ModelPath = LcsModel,
            MobilityPath = WarshipMob,
            Length = 43f,
            Beam = 12f,
            Speed = 0f,
            Position = new Vector3(5000f, 0f, 18_000f),
        };
        world.AddChild(blueDdg);
        world.AddChild(red1);
        world.AddChild(red2);
        await Frames(tree, 3);

        var nsm1 = new NsmLauncher { Name = "NsmLauncher", Ship = red1, World = world, WeaponSettings = NsmSettings.Default };
        var nsm2 = new NsmLauncher { Name = "NsmLauncher", Ship = red2, World = world, WeaponSettings = NsmSettings.Default };
        red1.AddChild(nsm1);
        red2.AddChild(nsm2);
        var swarm = new SwarmLauncher { Name = "SwarmLauncher", World = world, Side = 1, LauncherShip = red1, SettingsPath = DecoyDroneSettings.OwaDronePath };
        red1.AddChild(swarm);
        await Frames(tree, 2);

        Engine.TimeScale = 10.0;

        // Wait for Red to detect Blue DDG, shift posture (OpforPostureChanged), and plan a TOT raid (OpforStrikePlanned)
        bool strikeLogged = await WaitUntil(tree, () =>
            aar.Data.Events.Any(e => e.Kind == AarEventKind.OpforPostureChanged)
            && aar.Data.Events.Any(e => e.Kind == AarEventKind.OpforStrikePlanned),
            maxWallMs: 12_000, stepGameSec: 1.0);

        // Also trigger a LaunchDatum counter-battery event (OpforCounterBattery)
        director.Picture.ReportLaunchDatum(new Vector3(-12_000f, 0f, 10_000f), 90f, director.SimClockSec, 50f, EstimatedClass.EaboSite);
        await WaitUntil(tree, () => aar.Data.Events.Any(e => e.Kind == AarEventKind.OpforCounterBattery),
            maxWallMs: 6_000, stepGameSec: 0.5);

        // Serialize & round-trip AarRecorder JSON
        string json = aar.Data.ToJson();
        var roundTrip = AarReplayData.FromJson(json);

        var postureEv = roundTrip.Events.FirstOrDefault(e => e.Kind == AarEventKind.OpforPostureChanged);
        var strikeEv = roundTrip.Events.FirstOrDefault(e => e.Kind == AarEventKind.OpforStrikePlanned);
        var cbEv = roundTrip.Events.FirstOrDefault(e => e.Kind == AarEventKind.OpforCounterBattery);

        Check(strikeLogged && postureEv != null && strikeEv != null,
            $"AarRecorder JSON emitted OpforPostureChanged & OpforStrikePlanned (posture='{postureEv?.Summary}')");
        Check(cbEv != null,
            $"AarRecorder JSON emitted OpforCounterBattery ('{cbEv?.Summary}')");

        bool allHiddenInCic = roundTrip.Events
            .Where(e => AarRecorder.IsOpforGodViewOnly(e.Kind))
            .All(e => !e.VisibleInCic);
        Check(allHiddenInCic,
            "all OpFor AI AAR telemetry markers are hidden in Blue CIC View (VisibleInCic=false, God View only)");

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
