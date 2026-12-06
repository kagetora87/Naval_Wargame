using System;
using System.Threading.Tasks;
using Godot;
using NavalWargame.Sensors.Emcon;
using NavalWargame.Sensors.Esm;
using NavalWargame.Sensors.Radar;
using NavalWargame.Sensors.Sonar;
using NavalWargame.Ships;
using NavalWargame.World;

namespace NavalWargame.Dev.Sonar;

/// <summary>
/// Headless check of Deep Acoustic Oceanography (sea-state &amp; shipping ambient noise, surface ducting,
/// convergence zones, towed-array turn stabilization) and opt-in passive bearing-only LOB output:
/// `godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --sonar-selftest`.
/// `-- --sonar-fill` writes all exported fields into `res://sensors/sonar/` `.tres` files.
/// </summary>
public static class SonarSelfTest
{
    private static int _fails;

    private static void Check(bool ok, string what)
    {
        GD.Print($"{(ok ? "  ok  " : "  FAIL")} {what}");
        if (!ok) _fails++;
    }

    private const string WarshipHull = "res://ships/hulls/placeholder_warship/placeholder_warship_hull.tres";
    private const string WarshipMob = "res://ships/mobility/placeholder_warship_mobility.tres";
    private const string WarshipRadar = "res://sensors/radar/classes/placeholder_warship_radar.tres";
    private const string DdgModel = "res://assets/ships/ddg51/ddg51.gltf";

    public static void Fill(SceneTree tree)
    {
        foreach (var f in Tuning.TuningCatalog.Discover())
            if (f.Path.StartsWith("res://sensors/sonar/"))
                GD.Print($"fill {f.Path}: {f.Save()}");
        GameQuit.Request(tree);
    }

    public static async void Run(SceneTree tree)
    {
        var cond = (ConditionsSettings)ConditionsSettings.Load().Duplicate();
        cond.SeaStateFromWind = false;
        cond.SeaState = 2;
        cond.TimeOfDay = 12f;
        cond.HoursPerMinute = 0f;
        cond.WeatherFile = "res://world/conditions/weather/clear.tres";
        Conditions.Use(cond);

        var rules = SonarRules.Load();
        var savedRules = (SonarRules)rules.Duplicate();

        if (tree.CurrentScene != null)
            tree.CurrentScene.ProcessMode = Node.ProcessModeEnum.Disabled;
        foreach (var r in ShipRadar.All.ToArray())
            r.ProcessMode = Node.ProcessModeEnum.Disabled;
        foreach (var e in ShipEsm.All.ToArray())
            e.ProcessMode = Node.ProcessModeEnum.Disabled;

        try
        {
            PartA(rules);
            await PartB(tree, rules);
            await PartC(tree, rules);
            GD.Print("\n--- Readouts ---");
            GD.Print($"\n[{rules.DisplayName}]\n{rules.Readout()}");
        }
        catch (Exception e)
        {
            GD.Print("  FAIL exception: " + e);
            _fails++;
        }
        finally
        {
            foreach (var p in rules.GetPropertyList())
            {
                var name = p["name"].AsStringName();
                if (((PropertyUsageFlags)p["usage"].AsInt32() & PropertyUsageFlags.Storage) != 0
                    && name != "script" && name != "resource_path")
                    rules.Set(name, savedRules.Get(name));
            }
            Conditions.Use(null);
            Engine.TimeScale = 1.0;
            TrackFiles.Clear();
            BearingTrackFiles.Clear();
            EmitterRegistry.Clear();
        }

        GD.Print(_fails == 0 ? "SONAR SELFTEST PASS" : $"SONAR SELFTEST FAILED ({_fails})");
        GameQuit.Request(tree, _fails == 0 ? 0 : 1);
    }

    private static bool Near(float a, float b, float tol = 0.05f) => Mathf.Abs(a - b) <= tol;

    // ---------------------------------------------------------------- A: pure math
    private static void PartA(SonarRules rules)
    {
        GD.Print("--- A: thermocline, sea-state noise, surface duct, CZs, towed-array stabilization ---");
        Check(rules.ResourcePath == SonarRules.DefaultPath, $"sonar_rules.tres loaded ({rules.ResourcePath})");
        Check(!rules.PassiveSonarBearingOnly, "PassiveSonarBearingOnly defaults to false for backward compatibility");

        // 1. Thermocline cross-layer loss
        float tlBelow = SonarModel.TransmissionLossDb(10000f, 120f, 120f, rules.PassiveAbsorptionDbPerKm, rules, out bool crossSame, seaState: 2, waterDepthM: 4000f);
        float tlCross = SonarModel.TransmissionLossDb(10000f, 20f, 120f, rules.PassiveAbsorptionDbPerKm, rules, out bool crossDiff, seaState: 2, waterDepthM: 4000f);
        Check(!crossSame && crossDiff && Near(tlCross - tlBelow, rules.LayerLossDb, 0.1f),
            $"Thermocline cross-layer adds +{tlCross - tlBelow:0.#} dB loss (rule {rules.LayerLossDb:0.#} dB)");

        // 2. Sea-state ambient noise (SS 0 vs SS 6)
        float amb0 = SonarModel.EffectiveAmbientNoiseDb(0, 0f, rules);
        float amb6 = SonarModel.EffectiveAmbientNoiseDb(6, 0f, rules);
        Check(Near(amb6 - amb0, 6f * rules.SeaStateNoiseDbPerStep, 0.05f) && amb6 > amb0,
            $"Sea-state ambient noise increases from {amb0:0.#} dB (SS 0) to {amb6:0.#} dB (SS 6, +{amb6 - amb0:0.#} dB)");

        // 3. Surface duct above layer in calm sea vs no duct below layer or in SS 7
        float ductAbove = SonarModel.SurfaceDuctGainDb(8000f, 20f, 30f, 2, rules);
        float ductBelow = SonarModel.SurfaceDuctGainDb(8000f, 120f, 130f, 2, rules);
        float ductCross = SonarModel.SurfaceDuctGainDb(8000f, 20f, 120f, 2, rules);
        float ductRough = SonarModel.SurfaceDuctGainDb(8000f, 20f, 30f, 7, rules);
        Check(Near(ductAbove, rules.SurfaceDuctGainDb, 0.1f) && ductBelow == 0f && ductCross == 0f && ductRough == 0f,
            $"Surface duct: +{ductAbove:0.#} dB above layer (SS 2), 0 dB below layer, 0 dB cross-layer, 0 dB in SS 7");

        // 4. Convergence Zones at 1xCZ vs dead zone at 0.5xCZ vs shallow water
        float cz1 = SonarModel.ConvergenceZoneGainDb(rules.CzRangeKm * 1000f, 4000f, rules);
        float czDead = SonarModel.ConvergenceZoneGainDb(rules.CzRangeKm * 500f, 4000f, rules);
        float czShallow = SonarModel.ConvergenceZoneGainDb(rules.CzRangeKm * 1000f, 500f, rules);
        Check(Near(cz1, rules.CzGainDb, 0.1f) && czDead < 0.05f && czShallow == 0f,
            $"Convergence Zone: +{cz1:0.#} dB at 1xCZ ({rules.CzRangeKm:0} km), {czDead:0.00} dB at 0.5xCZ dead zone, 0 dB in 500 m shallow water");

        // 5. Towed-array stability drop during turn and recovery over TowedArraySettleSeconds
        float stab = 1f;
        for (int i = 0; i < 20; i++)
            stab = SonarModel.StepTowedArrayStability(stab, 2.0f, 10f, 1.0f, rules);
        Check(stab <= 0.01f, $"Towed array stability drops to {stab:0.00} during 2 deg/s turn");

        float halfRecover = stab;
        for (int i = 0; i < (int)(rules.TowedArraySettleSeconds * 0.5f); i++)
            halfRecover = SonarModel.StepTowedArrayStability(halfRecover, 0f, 10f, 1.0f, rules);
        float fullRecover = halfRecover;
        for (int i = 0; i < (int)(rules.TowedArraySettleSeconds * 0.6f); i++)
            fullRecover = SonarModel.StepTowedArrayStability(fullRecover, 0f, 10f, 1.0f, rules);
        Check(halfRecover > 0.35f && halfRecover < 0.65f && Near(fullRecover, 1f, 0.01f),
            $"Towed array recovers linearly on steady leg (mid={halfRecover:0.00}, settled={fullRecover:0.00})");

        // Stern baffles scaling with towed-array stability
        var bqq10 = ResourceLoader.Load<SonarSettings>("res://sensors/sonar/sets/virginia_bqq10.tres");
        var resStab1 = SonarModel.Evaluate(Vector3.Zero, 120f, Vector3.Forward, 8f, false, bqq10,
            new Vector3(0f, 0f, 12000f), 120f, Vector3.Forward, 118f, 12f, false, rules, towedArrayStability01: 1f, seaStateOverride: 2);
        var resStab0 = SonarModel.Evaluate(Vector3.Zero, 120f, Vector3.Forward, 8f, false, bqq10,
            new Vector3(0f, 0f, 12000f), 120f, Vector3.Forward, 118f, 12f, false, rules, towedArrayStability01: 0f, seaStateOverride: 2);
        Check(resStab1.SignalExcessDb > resStab0.SignalExcessDb + 20f && !resStab1.InBaffles && resStab0.InBaffles,
            $"Stern baffles cleared when towed array stabilized (SE={resStab1.SignalExcessDb:+0.#} dB) vs degraded (SE={resStab0.SignalExcessDb:+0.#} dB)");
    }

    // ---------------------------------------------------------------- helpers
    private static readonly Vector3 Off = new(1_000_000f, 0f, 0f);

    private static async Task Frames(SceneTree tree, int n = 2)
    {
        for (int i = 0; i < n; i++)
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
    }

    private static async Task WaitGame(SceneTree tree, double gameSeconds)
    {
        double elapsed = 0;
        ulong guard = Time.GetTicksMsec() + 45000;
        while (elapsed < gameSeconds && Time.GetTicksMsec() < guard)
        {
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
            elapsed += tree.Root.GetProcessDeltaTime();
        }
    }

    // ---------------------------------------------------------------- B: live DDG + Virginia SSN
    private static async Task PartB(SceneTree tree, SonarRules rules)
    {
        GD.Print("--- B: live DDG + Virginia SSN thermocline, cavitation, towed-array turn & settle ---");
        TrackFiles.Clear();
        BearingTrackFiles.Clear();
        var world = new Node3D { Name = "SonarWorld", Position = Off };
        tree.Root.AddChild(world);

        var ddg = new Ship
        {
            Name = "DDG_ASW", Side = 0, ModelPath = DdgModel, HullClassPath = WarshipHull, RadarPath = WarshipRadar,
            Length = 155.3f, Beam = 20.1f, Speed = 5f, HeadingDeg = 0f, Position = Vector3.Zero,
        };
        var sub = new Submarine
        {
            Name = "SSN_Virginia", Side = 1, MobilityPath = WarshipMob, RadarPath = WarshipRadar,
            CurrentDepthMeters = 20f, Speed = 3.5f, HeadingDeg = 0f, Position = new Vector3(0f, 0f, -8000f),
        };
        world.AddChild(ddg);
        world.AddChild(sub);
        await Frames(tree, 3);

        // 1. Above vs below thermocline layer
        var ddgSonar = ddg.GetNodeOrNull<SonarSensor>("SonarSensor");
        Check(ddgSonar != null && sub.Sonar != null && sub.AcousticEcho != null, "DDG and Virginia SSN have SonarSensor & SonarEcho");

        var seAbove = SonarModel.Evaluate(ddg.GlobalPosition, 5f, ddg.Forward, ddg.Speed / 0.514444f, false, ddgSonar.Settings,
            sub.GlobalPosition, 20f, sub.Forward, sub.AcousticEcho.RadiatedNoiseDb(rules), sub.AcousticEcho.BaseTargetStrengthDb, false, rules, seaStateOverride: 2);
        var seBelow = SonarModel.Evaluate(ddg.GlobalPosition, 5f, ddg.Forward, ddg.Speed / 0.514444f, false, ddgSonar.Settings,
            sub.GlobalPosition, 130f, sub.Forward, sub.AcousticEcho.RadiatedNoiseDb(rules), sub.AcousticEcho.BaseTargetStrengthDb, false, rules, seaStateOverride: 2);
        Check(!seAbove.CrossedLayer && seAbove.InSurfaceDuct && seBelow.CrossedLayer && seAbove.SignalExcessDb > seBelow.SignalExcessDb + rules.LayerLossDb,
            $"DDG vs SSN at 8 km: above layer SE={seAbove.SignalExcessDb:+0.#} dB (duct) vs below layer SE={seBelow.SignalExcessDb:+0.#} dB (cross-layer)");

        // 2. Cavitation speed crossing on Virginia SSN at 10 m depth (cavitation ~9.95 kn)
        sub.CurrentDepthMeters = 10f;
        sub.OrderDepth(10f);
        sub.Speed = 7f * 0.514444f;
        sub.TargetSpeed = sub.Speed;
        float noiseQuiet = sub.AcousticEcho.RadiatedNoiseDb(rules);
        bool cavQuiet = sub.IsCavitating;

        sub.Speed = 14f * 0.514444f;
        sub.TargetSpeed = sub.Speed;
        float noiseCav = sub.AcousticEcho.RadiatedNoiseDb(rules);
        bool cavLoud = sub.IsCavitating;
        Check(!cavQuiet && cavLoud && noiseCav - noiseQuiet >= rules.CavitationPenaltyDb,
            $"SSN cavitation crossing at 10 m (onset {sub.CavitationSpeedKnots:0.#} kn): 7 kn={noiseQuiet:0.#} dB -> 14 kn={noiseCav:0.#} dB (+{noiseCav - noiseQuiet:0.#} dB)");

        // 3. Live towed-array degradation during 90° turn and recovery on steady leg (x10 time)
        sub.Speed = 16f * 0.514444f;
        sub.TargetSpeed = sub.Speed;
        Engine.TimeScale = 10.0;
        await Frames(tree, 2);
        float stabBefore = sub.Sonar.TowedArrayStability01;
        sub.OrderHeading(90f);

        // Wait during the 90° turn (in physics time until the turn actually finishes)
        float minStabDuringTurn = stabBefore;
        float tTurnStart = sub.Time;
        ulong guard = Time.GetTicksMsec() + 30000;
        while (sub.Time - tTurnStart < 180f && Time.GetTicksMsec() < guard)
        {
            await tree.ToSignal(tree, SceneTree.SignalName.PhysicsFrame);
            if (sub.Sonar.TowedArrayStability01 < minStabDuringTurn)
                minStabDuringTurn = sub.Sonar.TowedArrayStability01;
            if (Mathf.Abs(Mathf.Wrap(sub.CurrentHeadingDeg - 90f, -180f, 180f)) < 1.5f && sub.Sonar.LastYawRateDegPerSec < 0.2f)
                break;
        }
        Check(minStabDuringTurn < 0.5f, $"Towed array degraded during 90° turn ({stabBefore:0.00} -> {minStabDuringTurn:0.00}, turnPhysDt={sub.Time - tTurnStart:0.#}s)");

        // Hold steady on 090° for TowedArraySettleSeconds (physics time, since _PhysicsProcess drives towed-array stability)
        float tSteadyStart = sub.Time;
        float tTarget = tSteadyStart + rules.TowedArraySettleSeconds + 5f;
        ulong settleGuard = Time.GetTicksMsec() + 30000;
        while (sub.Time < tTarget && Time.GetTicksMsec() < settleGuard)
            await tree.ToSignal(tree, SceneTree.SignalName.PhysicsFrame);
        Check(sub.Sonar.TowedArrayStability01 >= 0.95f,
            $"Towed array recovered on steady leg (stability={sub.Sonar.TowedArrayStability01:0.00}, physDt={sub.Time - tSteadyStart:0.#}s)");

        Engine.TimeScale = 1.0;
        world.QueueFree();
        await Frames(tree, 2);
        TrackFiles.Clear();
        BearingTrackFiles.Clear();
    }

    // ---------------------------------------------------------------- C: PassiveSonarBearingOnly toggle
    private static async Task PartC(SceneTree tree, SonarRules rules)
    {
        GD.Print("--- C: PassiveSonarBearingOnly toggle + active ping counter-detection ---");
        TrackFiles.Clear();
        BearingTrackFiles.Clear();
        var world = new Node3D { Name = "SonarPartCWorld", Position = Off };
        tree.Root.AddChild(world);

        var ddg = new Ship
        {
            Name = "DDG_BlueC", Side = 0, ModelPath = DdgModel, HullClassPath = WarshipHull, RadarPath = WarshipRadar,
            Length = 155.3f, Beam = 20.1f, Speed = 2f, HeadingDeg = 0f, Position = Vector3.Zero,
        };
        var redSub = new Submarine
        {
            Name = "SSN_RedC", Side = 1, RadarPath = WarshipRadar,
            CurrentDepthMeters = 25f, Speed = 18f * 0.514444f, HeadingDeg = 180f, Position = new Vector3(0f, 0f, -2400f),
        };
        world.AddChild(ddg);
        world.AddChild(redSub);
        await Frames(tree, 3);
        Conditions.Settings.SeaState = 0;

        // Silence DDG radar/ESM so only sonar runs
        EmconController.For(ddg).SetState(EmconState.Bravo);
        if (ddg.GetNodeOrNull<ShipEsm>("Esm") is { } esm) esm.Enabled = false;
        var ddgSonar = ddg.GetNode<SonarSensor>("SonarSensor");
        ddgSonar.PassiveEnabled = true;
        ddgSonar.ActiveEnabled = false;

        rules.PassiveSonarBearingOnly = true;
        Engine.TimeScale = 10.0;
        await WaitGame(tree, 6.0);

        var bt = BearingTrackFiles.Find(0, redSub);
        var rtPassive = TrackFiles.Find(0, redSub);
        Check(
            bt != null && bt.LatestSource == LobSource.PassiveSonar && !bt.HasFix && rtPassive == null,
            $"PassiveSonarBearingOnly=true: passive sonar creates BearingTrack LOB ({bt?.Name}, brg={bt?.LatestBearingDeg:000}°) without leaking range into TrackFiles");

        // Switch DDG to Delta & ActiveEnabled=true -> firm range track in TrackFiles AND target counter-detects!
        EmconController.For(ddg).SetState(EmconState.Delta);
        ddgSonar.ActiveEnabled = true;
        await WaitGame(tree, 10.0);

        var rtActive = TrackFiles.Find(0, redSub);
        var ddgEcho = ddg.GetNodeOrNull<SonarEcho>("SonarEcho");
        var subCounter = SonarModel.Evaluate(
            redSub.GlobalPosition, redSub.CurrentDepthMeters, redSub.Forward, redSub.Speed / 0.514444f, false, redSub.Sonar.Settings,
            ddg.GlobalPosition, 5f, ddg.Forward, ddgEcho.RadiatedNoiseDb(rules), ddgEcho.BaseTargetStrengthDb, ddgEcho.ActivePinging, rules, seaStateOverride: 2);
        Check(
            rtActive != null && rtActive.Live && rtActive.LastRadar.Contains("ACT") && ddgEcho.ActivePinging && subCounter.CounterDetected,
            $"ActiveEnabled=true creates firm range track ({rtActive?.Name} {rtActive?.State} \"{rtActive?.LastRadar}\") and triggers CounterDetected={subCounter.CounterDetected} on target");

        rules.PassiveSonarBearingOnly = false;
        Engine.TimeScale = 1.0;
        world.QueueFree();
        await Frames(tree, 2);
        TrackFiles.Clear();
        BearingTrackFiles.Clear();
    }
}
