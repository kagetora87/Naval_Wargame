using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using NavalWargame.Sensors.Emcon;
using NavalWargame.Sensors.Esm;
using NavalWargame.Sensors.Link;
using NavalWargame.Sensors.Radar;
using NavalWargame.Ships;
using NavalWargame.Ships.Vision;
using NavalWargame.World;

namespace NavalWargame.Dev.Esm;

/// <summary>
/// Headless check of Passive ESM propagation, emitter classification, multi-platform LOB cross-fixing,
/// Link 16 gating, EMCON coast/drop, terrain occlusion, and optional TrackFiles promotion:
/// `godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --esm-selftest`.
/// `-- --esm-fill` writes all exported fields into `res://sensors/esm/` `.tres` files.
/// </summary>
public static class EsmSelfTest
{
    private static int _fails;

    private static void Check(bool ok, string what)
    {
        GD.Print($"{(ok ? "  ok  " : "  FAIL")} {what}");
        if (!ok) _fails++;
    }

    private const string WarshipHull = "res://ships/hulls/placeholder_warship/placeholder_warship_hull.tres";
    private const string WarshipRadar = "res://sensors/radar/classes/placeholder_warship_radar.tres";
    private const string DdgModel = "res://assets/ships/ddg51/ddg51.gltf";

    public static void Fill(SceneTree tree)
    {
        foreach (var f in Tuning.TuningCatalog.Discover())
            if (f.Path.StartsWith("res://sensors/esm/"))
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

        var rules = EsmRules.Load();
        var savedRules = (EsmRules)rules.Duplicate();
        var vision = VisionRules.Load();
        bool savedHorizon = vision.UseHorizon, savedLand = vision.LandBlocks;
        EsmModel.Rng.Seed = 20261205;
        RadarModel.Rng.Seed = 20261205;

        if (tree.CurrentScene != null)
            tree.CurrentScene.ProcessMode = Node.ProcessModeEnum.Disabled;
        foreach (var r in ShipRadar.All.ToArray())
            r.ProcessMode = Node.ProcessModeEnum.Disabled;
        foreach (var e in ShipEsm.All.ToArray())
            e.ProcessMode = Node.ProcessModeEnum.Disabled;

        try
        {
            PartA(rules, cond, vision);
            await PartB(tree, rules);
            await PartC(tree, rules);
            GD.Print("\n--- Readouts ---");
            GD.Print($"\n[{rules.DisplayName}]\n{rules.Readout()}");
            foreach (var s in EsmSettings.All()) GD.Print($"\n[{s.DisplayName}]\n{s.Readout()}");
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
            vision.UseHorizon = savedHorizon;
            vision.LandBlocks = savedLand;
            Sight.LandHeight = null;
            Conditions.Use(null);
            Engine.TimeScale = 1.0;
            TrackFiles.Clear();
            BearingTrackFiles.Clear();
            EmitterRegistry.Clear();
        }

        GD.Print(_fails == 0 ? "ESM SELFTEST PASS" : $"ESM SELFTEST FAILED ({_fails})");
        GameQuit.Request(tree, _fails == 0 ? 0 : 1);
    }

    private static bool Near(float a, float b, float tol = 0.05f) => Mathf.Abs(a - b) <= tol;

    // ---------------------------------------------------------------- A: pure math
    private static void PartA(EsmRules rules, ConditionsSettings cond, VisionRules vision)
    {
        GD.Print("--- A: one-way propagation, bearing error, classification, 2D LOB cross-fix ---");
        Check(rules.ResourcePath == EsmRules.Path, $"esm_rules.tres loaded ({rules.ResourcePath})");
        Check(rules.Enabled && !rules.EsmFeedsTrackFiles, "ESM enabled and EsmFeedsTrackFiles defaults to false");

        var slq32 = EsmSettings.Load(EsmSettings.Slq32Path);
        var alr67 = EsmSettings.Load(EsmSettings.Alr67Path);
        Check(slq32 != null && alr67 != null, "SLQ-32(V)6 and ALR-67 ESM sets load");
        Check(EmitterLibrary.All().Count >= 7, $"EmitterLibrary loaded ({EmitterLibrary.All().Count} signatures)");

        // 1. 20 log R one-way scaling & 1.6-2.0x radar range advantage
        var radarRules = RadarRules.Load();
        var refEsm = new EsmSettings { AntennaGainDb = rules.ReferenceEsmGainDb, LossesDb = 0f, MaxRangeKm = 500f };
        float rRefM = rules.ReferenceRangeKm * 1000f;
        float dbAtRef = EsmModel.OpenDb(rules, refEsm, radarRules.ReferencePower, radarRules.ReferenceGain, rRefM);
        float dbAtHalf = EsmModel.OpenDb(rules, refEsm, radarRules.ReferencePower, radarRules.ReferenceGain, rRefM * 0.5f);
        Check(Near(dbAtRef, 0f) && Near(dbAtHalf, 6.02f), $"20·log R scaling: {dbAtRef:+0.00;-0.00} dB at ref range, {dbAtHalf:+0.00;-0.00} dB at half range");

        vision.UseHorizon = false;
        float esmRange = EsmModel.InterceptRange(rules, slq32, radarRules.ReferencePower, radarRules.ReferenceGain, 25f, 25f, out _);
        float ratio = esmRange / (radarRules.ReferenceRange * 1000f);
        Check(ratio >= 1.6f && ratio <= 2.0f, $"SLQ-32 intercepts reference radar at {esmRange / 1000f:0.#} km ({ratio:0.00}x radar range)");

        // One-way weather loss is half of radar's two-way weather loss
        cond.WeatherFile = "res://world/conditions/weather/storm.tres";
        var refRadar = new RadarSettings { WeatherSensitivity = 1f };
        float esmWx = EsmModel.WeatherDb(refEsm);
        float radWx = RadarModel.WeatherDb(refRadar);
        Check(esmWx > 0f && Near(esmWx, radWx * 0.5f, 0.05f), $"One-way storm weather loss {esmWx:0.00} dB = half of radar {radWx:0.00} dB");
        cond.WeatherFile = "res://world/conditions/weather/clear.tres";

        // 2. Radio horizon cutoff & land blocking
        vision.UseHorizon = true;
        var dummyOwner = new Node3D();
        float hz = vision.Horizon(25f, 25f, SightBy.Radar);
        var farEmitter = new ActiveEmitter(dummyOwner, 1, new Vector3(hz + 5000f, 25f, 0f), 25f, EmitterBand.SearchRadar, 100f, 30f, "Search radar", 0f, 180f);
        var hzRes = EsmModel.Compute(rules, slq32, new Vector3(0f, 25f, 0f), 25f, null, in farEmitter);
        Check(!hzRes.InCover && hzRes.Blocked == "below radio horizon", $"Beyond radio horizon ({(hz + 5000f) / 1000f:0.#} km > {hz / 1000f:0.#} km): blocked ({hzRes.Blocked})");

        var closeEmitter = new ActiveEmitter(dummyOwner, 1, new Vector3(15000f, 25f, 0f), 25f, EmitterBand.SearchRadar, 100f, 30f, "Search radar", 0f, 180f);
        Sight.LandHeight = w => Mathf.Abs(w.X - 7500f) < 400f ? 300f : -50f;
        var landRes = EsmModel.Compute(rules, slq32, new Vector3(0f, 25f, 0f), 25f, null, in closeEmitter);
        Check(!landRes.InCover && landRes.Blocked == "land in between", $"300 m ridge between ESM and emitter: blocked ({landRes.Blocked})");
        Sight.LandHeight = null;
        dummyOwner.Free();

        // 3. Bearing error tightens with SNR and respects clamps
        float b0 = EsmModel.BearingErrorDeg(slq32, 0f);
        float b10 = EsmModel.BearingErrorDeg(slq32, 10f);
        float b30 = EsmModel.BearingErrorDeg(slq32, 30f);
        float bNeg = EsmModel.BearingErrorDeg(slq32, -20f);
        Check(b30 <= b10 && b10 < b0 && Near(b30, slq32.MinBearingErrorDeg, 0.01f) && Near(bNeg, slq32.MaxBearingErrorDeg, 0.01f),
            $"Bearing error tightens with SNR: -20 dB=±{bNeg:0.0}°, 0 dB=±{b0:0.0}°, +10 dB=±{b10:0.00}°, +30 dB=±{b30:0.0}°");

        // 4. Emitter classification
        var (clsSearch, platSearch) = EmitterLibrary.Classify("Search radar", EmitterBand.SearchRadar);
        var (clsNav, _) = EmitterLibrary.Classify("Nav radar", EmitterBand.SearchRadar);
        var (clsJam, _) = EmitterLibrary.Classify("Reference jammer", EmitterBand.Jammer);
        Check(clsSearch == EmitterClass.MilitarySearch && platSearch.Contains("DDG") && clsNav == EmitterClass.Navigation && clsJam == EmitterClass.Jammer,
            $"EmitterLibrary classifies Search radar ({clsSearch}/{platSearch}), Nav radar ({clsNav}), Jammer ({clsJam})");

        // 5. 2-cut 90° cross-fix accuracy
        Vector3 truth = new(0f, 0f, -20000f);
        var cuts90 = new List<LobCut>
        {
            new(null, new Vector3(0f, 0f, 0f), 0f, 1.0f, 0.0, LobSource.Esm),
            new(null, new Vector3(20000f, 0f, -20000f), 270f, 1.0f, 0.0, LobSource.Esm),
        };
        var fix90 = BearingTrackFiles.SolveCrossFix(cuts90, rules.MinIntersectionAngleDeg);
        float expectedSigma = 20000f * Mathf.DegToRad(1.0f);
        float posErr = (fix90.FixPosition - truth).Length();
        Check(fix90.Valid && posErr < 1f && Near(fix90.SemiMajorM, expectedSigma, 5f) && Near(fix90.SemiMinorM, expectedSigma, 5f),
            $"2-cut 90° cross-fix: err={posErr:0.00} m, ellipse=±{fix90.SemiMajorM:0}×{fix90.SemiMinorM:0} m (expected ±{expectedSigma:0} m)");

        // 6. Acute-angle (< 12°) rejection
        var cutsAcute = new List<LobCut>
        {
            new(null, new Vector3(0f, 0f, 0f), 0f, 1.0f, 0.0, LobSource.Esm),
            new(null, new Vector3(2800f, 0f, 0f), 352f, 1.0f, 0.0, LobSource.Esm),
        };
        var fixAcute = BearingTrackFiles.SolveCrossFix(cutsAcute, rules.MinIntersectionAngleDeg);
        Check(!fixAcute.Valid && fixAcute.MaxIntersectionAngleDeg < rules.MinIntersectionAngleDeg,
            $"Acute 8° geometry rejected (angle={fixAcute.MaxIntersectionAngleDeg:0.0}° < {rules.MinIntersectionAngleDeg:0}°)");

        // 7. 3-cut weighted ellipse shrinkage
        var cuts3 = new List<LobCut>
        {
            cuts90[0],
            cuts90[1],
            new(null, new Vector3(-20000f, 0f, 0f), 45f, 1.0f, 0.0, LobSource.Esm),
        };
        var fix3 = BearingTrackFiles.SolveCrossFix(cuts3, rules.MinIntersectionAngleDeg);
        float area2 = fix90.SemiMajorM * fix90.SemiMinorM;
        float area3 = fix3.SemiMajorM * fix3.SemiMinorM;
        Check(fix3.Valid && area3 < area2 * 0.9f && fix3.SemiMinorM < fix90.SemiMinorM,
            $"3-cut cross-fix shrinks error ellipse (±{fix90.SemiMajorM:0}×{fix90.SemiMinorM:0} m -> ±{fix3.SemiMajorM:0}×{fix3.SemiMinorM:0} m)");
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
        double end = BearingTrackFiles.Now + gameSeconds;
        ulong guard = Time.GetTicksMsec() + 45000;
        while (BearingTrackFiles.Now < end && Time.GetTicksMsec() < guard)
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
    }

    // ---------------------------------------------------------------- B: live ships LOB -> cross-fix -> Link16 off -> island -> EMCON Alpha drop
    private static async Task PartB(SceneTree tree, EsmRules rules)
    {
        GD.Print("--- B: live DDGs passive LOB, cross-fix, Link 16 degradation, island occlusion, EMCON drop ---");
        TrackFiles.Clear();
        BearingTrackFiles.Clear();
        EmitterRegistry.Clear();

        var world = new Node3D { Name = "EsmWorld", Position = Off };
        tree.Root.AddChild(world);

        // Two Blue DDGs (36 km baseline) in EMCON Bravo (radars silent, Link 16 up) + Red DDG at 38.5 km from each (56° cut angle)
        var blue1 = new Ship
        {
            Name = "DDG_Blue1", Side = 0, ModelPath = DdgModel, HullClassPath = WarshipHull, RadarPath = WarshipRadar,
            Length = 155.3f, Beam = 20.1f, Speed = 0f, HeadingDeg = 0f, Position = new Vector3(-18000f, 0f, 0f),
        };
        var blue2 = new Ship
        {
            Name = "DDG_Blue2", Side = 0, ModelPath = DdgModel, HullClassPath = WarshipHull, RadarPath = WarshipRadar,
            Length = 155.3f, Beam = 20.1f, Speed = 0f, HeadingDeg = 0f, Position = new Vector3(18000f, 0f, 0f),
        };
        var red = new Ship
        {
            Name = "DDG_Red", Side = 1, ModelPath = DdgModel, HullClassPath = WarshipHull, RadarPath = WarshipRadar,
            Length = 155.3f, Beam = 20.1f, Speed = 0f, HeadingDeg = 180f, Position = new Vector3(0f, 0f, -34000f),
        };
        world.AddChild(blue1);
        world.AddChild(blue2);
        world.AddChild(red);
        await Frames(tree, 3);

        // Blue DDGs run dark (EMCON Bravo: passive ESM + Link 16 only); disable sonar so only ESM operates
        EmconController.For(blue1).SetState(EmconState.Bravo);
        EmconController.For(blue2).SetState(EmconState.Bravo);
        foreach (var sh in new[] { blue1, blue2, red })
            if (sh.GetNodeOrNull<Sensors.Sonar.SonarSensor>("SonarSensor") is { } sn) { sn.PassiveEnabled = false; sn.ActiveEnabled = false; }

        var esm1 = blue1.GetNodeOrNull<ShipEsm>("Esm");
        var esm2 = blue2.GetNodeOrNull<ShipEsm>("Esm");
        Check(esm1 != null && esm2 != null, "DDG-51 ships auto-equip AN/SLQ-32(V)6 passive ESM");

        // 1. Single-ship LOB first (blue2 ESM temporarily disabled)
        esm2.Enabled = false;
        Engine.TimeScale = 8.0;
        await WaitGame(tree, 6.0);

        var bt = BearingTrackFiles.Find(0, red);
        Check(
            bt != null && bt.State == BearingTrackState.BearingOnly && !bt.HasFix && bt.Cuts.Count == 1
            && TrackFiles.Find(0, red) == null,
            $"Single Blue DDG holds passive LOB ({bt?.Name} {bt?.State}, brg={bt?.LatestBearingDeg:000}° ±{bt?.LatestBearingErrorDeg:0.0}°, no active radar track)");
        Check(
            bt != null && bt.EmitterClass == EmitterClass.MilitarySearch && bt.ProbablePlatform.Contains("DDG"),
            $"ESM classified Red emitter: {bt?.EmitterId} -> {bt?.EmitterClass} ({bt?.ProbablePlatform})");

        // 2. Enable Blue DDG #2 ESM -> multi-platform Link-16 cross-fix convergence
        esm2.Enabled = true;
        await WaitGame(tree, 6.0);
        bt = BearingTrackFiles.Find(0, red);
        float fixErr = bt != null && bt.HasFix ? new Vector2(bt.FixPosition.X - red.GlobalPosition.X, bt.FixPosition.Z - red.GlobalPosition.Z).Length() : 1e9f;
        Check(
            bt != null && bt.State == BearingTrackState.CrossFixed && bt.HasFix
            && fixErr < Mathf.Max(4f * bt.SemiMajorM, 3500f),
            $"Two Blue DDGs cross-fixed Red DDG: err={fixErr:0} m, ellipse=±{bt?.SemiMajorM:0}×{bt?.SemiMinorM:0} m (cut {bt?.MaxIntersectionAngleDeg:0}°)");

        // 3. Switch Blue DDG #2 Link 16 OFF -> cross-fix degrades back to single-ship LOB
        blue2.Link16Enabled = false;
        await WaitGame(tree, 1.0);
        Check(
            bt != null && bt.State == BearingTrackState.BearingOnly && !bt.HasFix,
            "Blue DDG #2 Link 16 OFF degrades cross-fix back to single-ship BearingOnly LOB");

        // Restore Link 16 -> cross-fix resumes
        blue2.Link16Enabled = true;
        await WaitGame(tree, 5.0);
        Check(bt != null && bt.State == BearingTrackState.CrossFixed && bt.HasFix,
            "Restoring Blue DDG #2 Link 16 recovers cross-fix");

        // 4. Island occlusion between Blue ships and Red DDG
        Sight.LandHeight = w => Mathf.Abs(w.Y - (Off.Z - 17000f)) < 500f ? 350f : -50f;
        int hitsBeforeIsland = bt.Hits;
        await WaitGame(tree, 5.0);
        Check(bt.Hits == hitsBeforeIsland, $"350 m island ridge occludes Red emitter (hits stayed {hitsBeforeIsland})");
        Sight.LandHeight = null;
        await WaitGame(tree, 5.0);
        Check(bt.Hits > hitsBeforeIsland, $"Removing island resumes ESM intercepts ({hitsBeforeIsland} -> {bt.Hits})");

        // 5. Red DDG switches to EMCON Alpha -> ESM track coasts and drops
        EmconController.For(red).SetState(EmconState.Alpha);
        await WaitGame(tree, rules.CoastAfter + 2.5);
        bt = BearingTrackFiles.Find(0, red);
        Check(bt != null && bt.State == BearingTrackState.Coasting, $"Red DDG in EMCON Alpha: bearing track coasts ({bt?.State})");

        await WaitGame(tree, rules.DropAfter - rules.CoastAfter + 3.0);
        Check(BearingTrackFiles.Find(0, red) == null, $"Red DDG silent past DropAfter ({rules.DropAfter:0} s): bearing track dropped");

        Engine.TimeScale = 1.0;
        world.QueueFree();
        await Frames(tree, 2);
        TrackFiles.Clear();
        BearingTrackFiles.Clear();
        EmitterRegistry.Clear();
    }

    // ---------------------------------------------------------------- C: optional TrackFiles bridge
    private static async Task PartC(SceneTree tree, EsmRules rules)
    {
        GD.Print("--- C: opt-in EsmFeedsTrackFiles bridge ---");
        TrackFiles.Clear();
        BearingTrackFiles.Clear();
        EmitterRegistry.Clear();

        var world = new Node3D { Name = "EsmBridgeWorld", Position = Off };
        tree.Root.AddChild(world);

        var blue1 = new Ship
        {
            Name = "BridgeBlue1", Side = 0, ModelPath = DdgModel, HullClassPath = WarshipHull, RadarPath = WarshipRadar,
            Length = 155.3f, Beam = 20.1f, Speed = 0f, Position = new Vector3(-16000f, 0f, 0f),
        };
        var blue2 = new Ship
        {
            Name = "BridgeBlue2", Side = 0, ModelPath = DdgModel, HullClassPath = WarshipHull, RadarPath = WarshipRadar,
            Length = 155.3f, Beam = 20.1f, Speed = 0f, Position = new Vector3(16000f, 0f, 0f),
        };
        var red = new Ship
        {
            Name = "BridgeRed", Side = 1, ModelPath = DdgModel, HullClassPath = WarshipHull, RadarPath = WarshipRadar,
            Length = 155.3f, Beam = 20.1f, Speed = 0f, Position = new Vector3(0f, 0f, -30000f),
        };
        world.AddChild(blue1);
        world.AddChild(blue2);
        world.AddChild(red);
        await Frames(tree, 3);

        EmconController.For(blue1).SetState(EmconState.Bravo);
        EmconController.For(blue2).SetState(EmconState.Bravo);
        foreach (var sh in new[] { blue1, blue2, red })
            if (sh.GetNodeOrNull<Sensors.Sonar.SonarSensor>("SonarSensor") is { } sn) { sn.PassiveEnabled = false; sn.ActiveEnabled = false; }

        rules.EsmFeedsTrackFiles = true;
        Engine.TimeScale = 8.0;
        await WaitGame(tree, 10.0);

        var bt = BearingTrackFiles.Find(0, red);
        var rt = TrackFiles.Find(0, red);
        Check(
            bt != null && bt.State == BearingTrackState.CrossFixed
            && rt != null && rt.LastRadar == "SLQ-32 XFIX",
            $"EsmFeedsTrackFiles=true promotes cross-fix into TrackFiles ({rt?.Name} {rt?.State}, tag=\"{rt?.LastRadar}\", err=±{rt?.Error:0} m)");

        rules.EsmFeedsTrackFiles = false;
        Engine.TimeScale = 1.0;
        world.QueueFree();
        await Frames(tree, 2);
        TrackFiles.Clear();
        BearingTrackFiles.Clear();
        EmitterRegistry.Clear();
    }
}
