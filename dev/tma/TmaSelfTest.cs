using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using NavalWargame.Aircraft;
using NavalWargame.Sensors.Emcon;
using NavalWargame.Sensors.Esm;
using NavalWargame.Sensors.Radar;
using NavalWargame.Sensors.Sonar;
using NavalWargame.Sensors.Tma;
using NavalWargame.Ships;
using NavalWargame.World;

namespace NavalWargame.Dev.Tma;

/// <summary>
/// Headless verification for Phase 4 (Bearing-Only TMA &amp; Sonobuoy Fields):
///   --tma-fill      generates/refreshes res://sensors/tma/tma_rules.tres, difar.tres, dicass.tres
///   --tma-selftest  runs Part A (pure TMA math + pattern geometry), Part B (live SSN TMA + MH-60R DIFAR barrier + P-8 DICASS),
///                   and Part C (opt-in TmaFeedsTrackFiles bridge), exiting 0 on pass or 1 on failure.
/// </summary>
public static class TmaSelfTest
{
    private const string DdgModel = "res://assets/ships/ddg51/ddg51.gltf";
    private const string WarshipHull = "res://ships/hulls/placeholder_warship/placeholder_warship_hull.tres";
    private const string SubMob = "res://ships/mobility/lcs2_mobility.tres";
    private const string WarshipRadar = "res://sensors/radar/classes/placeholder_warship_radar.tres";
    private static readonly Vector3 Off = new(220_000f, 0f, 220_000f);

    private static int _failed;

    public static void Fill(SceneTree tree)
    {
        DirAccess.MakeDirRecursiveAbsolute("res://sensors/tma");
        DirAccess.MakeDirRecursiveAbsolute("res://sensors/sonar/sets");

        SaveRes(TmaRules.DefaultPath, ResourceLoader.Exists(TmaRules.DefaultPath)
            ? ResourceLoader.Load<TmaRules>(TmaRules.DefaultPath)
            : new TmaRules());

        SaveRes(SonobuoySettings.DifarPath, ResourceLoader.Exists(SonobuoySettings.DifarPath)
            ? ResourceLoader.Load<SonobuoySettings>(SonobuoySettings.DifarPath)
            : SonobuoySettings.CreateDefaultDifar());

        SaveRes(SonobuoySettings.DicassPath, ResourceLoader.Exists(SonobuoySettings.DicassPath)
            ? ResourceLoader.Load<SonobuoySettings>(SonobuoySettings.DicassPath)
            : SonobuoySettings.CreateDefaultDicass());

        GameQuit.Request(tree, 0);
    }

    private static void SaveRes(string path, Resource r)
    {
        var err = ResourceSaver.Save(r, path);
        GD.Print($"  save {path} -> {err}");
    }

    public static void Run(SceneTree tree) => _ = RunAsync(tree);

    private static async Task RunAsync(SceneTree tree)
    {
        _failed = 0;
        var sonarRules = SonarRules.Load();
        var tmaRules = TmaRules.Load();
        bool origPassiveOnly = sonarRules.PassiveSonarBearingOnly;
        bool origTmaBridge = tmaRules.TmaFeedsTrackFiles;
        int origSeaState = Conditions.Settings.SeaState;
        int origMaxPhys = Engine.MaxPhysicsStepsPerFrame;
        Engine.MaxPhysicsStepsPerFrame = 60;

        try
        {
            PartA(tmaRules);
            await PartB(tree, sonarRules, tmaRules);
            await PartC(tree, tmaRules);

            GD.Print("\n--- Readouts ---");
            GD.Print($"\n[{tmaRules.DisplayName}]\n{tmaRules.Readout()}");
            var difar = SonobuoySettings.Load(SonobuoySettings.DifarPath);
            var dicass = SonobuoySettings.Load(SonobuoySettings.DicassPath);
            GD.Print($"\n[{difar.DisplayName}]\n{difar.Readout()}");
            GD.Print($"\n[{dicass.DisplayName}]\n{dicass.Readout()}");
        }
        catch (Exception ex)
        {
            _failed++;
            GD.PrintErr($"TMA SELFTEST EXCEPTION: {ex}");
        }
        finally
        {
            sonarRules.PassiveSonarBearingOnly = origPassiveOnly;
            tmaRules.TmaFeedsTrackFiles = origTmaBridge;
            Conditions.Settings.SeaState = origSeaState;
            Engine.TimeScale = 1.0;
            Engine.MaxPhysicsStepsPerFrame = origMaxPhys;
            TrackFiles.Clear();
            BearingTrackFiles.Clear();
        }

        GD.Print(_failed == 0 ? "TMA SELFTEST PASS" : $"TMA SELFTEST FAILED ({_failed})");
        GameQuit.Request(tree, _failed == 0 ? 0 : 1);
    }

    // ---------------------------------------------------------------- A: Pure Math
    private static void PartA(TmaRules rules)
    {
        GD.Print("--- A: TMA observability gate, 2-leg convergence, target maneuver guard, buoy patterns ---");
        Check(ResourceLoader.Exists(TmaRules.DefaultPath), $"tma_rules.tres loaded ({TmaRules.DefaultPath})");
        Check(ResourceLoader.Exists(SonobuoySettings.DifarPath) && ResourceLoader.Exists(SonobuoySettings.DicassPath),
            "difar.tres and dicass.tres loaded");
        Check(!rules.TmaFeedsTrackFiles, "TmaFeedsTrackFiles defaults to false for backward compatibility");

        // 1. Constant-course own-ship stays BearingOnly (no range collapse)
        var straightHist = BuildSyntheticHistory(
            Vector3.Zero,
            ownSpeedKn: 12f, leg1Hdg: 315f, leg2Hdg: 315f, turnAtSec: 999f, totalSec: 120f, stepSec: 4f,
            tgtStart: new Vector3(4200f, 0f, -2500f), tgtSpeedKn: 8f, tgtHdg1: 180f, tgtZigAtSec: 999f, tgtHdg2: 180f, tgtSpeed2Kn: 8f,
            sigmaDeg: 0.5f, addNoise: true);
        var solStraight = TmaSolver.Solve(straightHist, 120.0, rules);
        Check(solStraight.State == TmaState.BearingOnly && float.IsInfinity(solStraight.SemiMajorM),
            $"Constant-course own-ship stays BearingOnly (state={solStraight.State}, brgRate={solStraight.BearingRateDegPerSec:0.000} deg/s)");

        // 2. 45° own-ship leg maneuver converges within 10% range error on steady 8-kn target
        Vector3 tgtStart = new(0f, 0f, -3800f);
        float tgtSpdMs = 8f * 0.514444f;
        var twoLegHist = BuildSyntheticHistory(
            Vector3.Zero,
            ownSpeedKn: 14f, leg1Hdg: 300f, leg2Hdg: 60f, turnAtSec: 90f, totalSec: 190f, stepSec: 4f,
            tgtStart: tgtStart, tgtSpeedKn: 8f, tgtHdg1: 180f, tgtZigAtSec: 999f, tgtHdg2: 180f, tgtSpeed2Kn: 8f,
            sigmaDeg: 0.35f, addNoise: true);
        Vector3 trueEndPos = tgtStart + Dir(180f) * (tgtSpdMs * 190f);
        Vector3 ownEndPos = twoLegHist[^1].ObserverPos;
        float trueRange = ownEndPos.DistanceTo(trueEndPos);

        var solSteady = TmaSolver.Solve(twoLegHist, 190.0, rules);
        float estRange = ownEndPos.DistanceTo(solSteady.Position);
        float rangeErrPct = Mathf.Abs(estRange - trueRange) / Mathf.Max(trueRange, 1f) * 100f;
        float posErrM = solSteady.Position.DistanceTo(trueEndPos);
        Check(solSteady.State == TmaState.FireControlSolution && rangeErrPct < 10f && !solSteady.TargetManeuverDetected,
            $"Own-ship leg maneuver converges on 8-kn target: {solSteady.State}, rangeErr={rangeErrPct:0.0}% (posErr={posErrM:0} m, SMA={solSteady.SemiMajorM:0} m, Q={solSteady.SolutionQuality01:0.00})");

        // 3. Target 90° zig spikes residual and degrades solution quality
        var zigHist = BuildSyntheticHistory(
            Vector3.Zero,
            ownSpeedKn: 14f, leg1Hdg: 300f, leg2Hdg: 60f, turnAtSec: 90f, totalSec: 190f, stepSec: 4f,
            tgtStart: tgtStart, tgtSpeedKn: 8f, tgtHdg1: 180f, tgtZigAtSec: 130f, tgtHdg2: 90f, tgtSpeed2Kn: 18f,
            sigmaDeg: 0.35f, addNoise: true);
        var solZig = TmaSolver.Solve(zigHist, 190.0, rules);
        Check(solZig.TargetManeuverDetected && solZig.SolutionQuality01 < solSteady.SolutionQuality01 * 0.5f && solZig.State != TmaState.FireControlSolution,
            $"Target 90° zig triggers maneuver guard & degrades solution (maneuver={solZig.TargetManeuverDetected}, rms={solSteady.RmsResidualDeg:0.00}° -> {solZig.RmsResidualDeg:0.00}°, Q={solSteady.SolutionQuality01:0.00} -> {solZig.SolutionQuality01:0.00}, state={solZig.State})");

        // 4. Sonobuoy pattern geometry
        var pSingle = Sonobuoy.ComputePatternPositions(SonobuoyPattern.Single, Vector3.Zero);
        var pBarrier = Sonobuoy.ComputePatternPositions(SonobuoyPattern.BarrierLine, Vector3.Zero, 3, 2500f, 90f);
        var pBox = Sonobuoy.ComputePatternPositions(SonobuoyPattern.Box4, Vector3.Zero, 4, 3000f, 0f);
        Check(pSingle.Length == 1 && pBarrier.Length == 3 && Mathf.Abs(pBarrier[0].DistanceTo(pBarrier[1]) - 2500f) < 1f && pBox.Length == 4,
            $"Sonobuoy patterns: Single={pSingle.Length}, Barrier={pBarrier.Length} (spacing {pBarrier[0].DistanceTo(pBarrier[1]):0} m), Box4={pBox.Length}");
    }

    // ---------------------------------------------------------------- B: Live Sub + Helo + P-8 (x10 time)
    private static async Task PartB(SceneTree tree, SonarRules sonarRules, TmaRules tmaRules)
    {
        GD.Print("--- B: Live SSN 2-leg TMA + MH-60R DIFAR barrier + VHF cutoff + P-8 DICASS ---");
        TrackFiles.Clear();
        BearingTrackFiles.Clear();
        var world = new Node3D { Name = "TmaPartBWorld", Position = Off };
        tree.Root.AddChild(world);

        Conditions.Settings.SeaState = 0;
        sonarRules.PassiveSonarBearingOnly = true;
        RadarEcho.Hook(tree);

        // 1. Blue SSN passively tracks Red SSN on leg 1 -> BearingOnly, then executes 80° cross-LOS maneuver -> FireControlSolution
        var blueSub = new Submarine
        {
            Name = "SSN_BlueTma", Side = 0, MobilityPath = SubMob, RadarPath = WarshipRadar,
            CurrentDepthMeters = 130f, Speed = 14f * 0.514444f, TargetSpeed = 14f * 0.514444f, HeadingDeg = 250f, Position = Vector3.Zero,
        };
        var redSub = new Submarine
        {
            Name = "SSN_RedTma", Side = 1, MobilityPath = SubMob, RadarPath = WarshipRadar,
            CurrentDepthMeters = 130f, Speed = 8f * 0.514444f, TargetSpeed = 8f * 0.514444f, HeadingDeg = 90f, Position = new Vector3(-2200f, 0f, -2600f),
        };
        world.AddChild(blueSub);
        world.AddChild(redSub);
        await Frames(tree, 3);
        blueSub.OrderDepth(130f);
        redSub.OrderDepth(130f);
        blueSub.OrderHeading(250f);
        redSub.OrderHeading(90f);
        blueSub.Sonar.SeedRng(1337);
        redSub.AcousticEcho.BaseNoiseDb = 152f; // high-SNR passive contact (SE >= 28 dB -> crisp 0.4° towed-array bearings)
        blueSub.Sonar.PassiveEnabled = true;
        blueSub.Sonar.ActiveEnabled = false;
        redSub.Sonar.PassiveEnabled = false;
        redSub.Sonar.ActiveEnabled = false;

        Engine.TimeScale = 10.0;
        // Leg 1: steady 250° for 65 s physics time
        await WaitPhys(tree, blueSub, 65f);
        var btLeg1 = BearingTrackFiles.Find(0, redSub);
        Check(btLeg1 != null && btLeg1.Tma.State == TmaState.BearingOnly && !btLeg1.HasTmaSolution,
            $"Live SSN Leg 1 (steady 250°): BearingTrack {btLeg1?.Name} stays BearingOnly (samples={btLeg1?.Tma.SamplesUsed})");

        // Turn 60° across the line of sight to 310° and hold leg 2 so the towed array settles to 0.4° & TMA converges cleanly
        blueSub.OrderHeading(310f);
        await WaitPhys(tree, blueSub, 185f);

        var btLeg2 = BearingTrackFiles.Find(0, redSub);
        float liveTrueRange = blueSub.GlobalPosition.DistanceTo(redSub.GlobalPosition);
        float liveEstRange = btLeg2 != null ? blueSub.GlobalPosition.DistanceTo(btLeg2.Tma.Position) : 0f;
        float liveRangeErrPct = liveTrueRange > 1f ? Mathf.Abs(liveEstRange - liveTrueRange) / liveTrueRange * 100f : 999f;
        bool obsGate = btLeg2 != null && btLeg2.TmaHistory.TryGetValue(blueSub, out var bHist) && TmaSolver.HasObservableLegManeuver(bHist, tmaRules);
        float hSpan = btLeg2 != null && btLeg2.TmaHistory.TryGetValue(blueSub, out var bh) && bh.Count > 1 ? (float)(bh[^1].Timestamp - bh[0].Timestamp) : 0f;
        float s0 = btLeg2 != null && btLeg2.TmaHistory.TryGetValue(blueSub, out var bh2) && bh2.Count > 0 ? bh2[0].BearingErrorDeg : -1f;
        float sN = btLeg2 != null && btLeg2.TmaHistory.TryGetValue(blueSub, out var bh3) && bh3.Count > 0 ? bh3[^1].BearingErrorDeg : -1f;
        Check(btLeg2 != null && btLeg2.Tma.State == TmaState.FireControlSolution && liveRangeErrPct < 20f,
            $"Live SSN Leg 2: {btLeg2?.Tma.State} (rangeErr={liveRangeErrPct:0.0}%, SMA={btLeg2?.Tma.SemiMajorM:0} m, Q={btLeg2?.Tma.SolutionQuality01:0.00}, n={btLeg2?.Tma.SamplesUsed}, rms={btLeg2?.Tma.RmsResidualDeg:0.00}°, s0={s0:0.0}°, sN={sN:0.0}°, hSpan={hSpan:0}s, physT={blueSub.Time:0}s, redHdg={redSub.CurrentHeadingDeg:0}°, redKn={redSub.Speed / 0.514444f:0.#})");

        // 2. MH-60R drops 3-buoy DIFAR barrier below thermocline -> detects deep Red SSN and cross-fixes
        blueSub.Sonar.PassiveEnabled = false;
        BearingTrackFiles.Clear();
        TrackFiles.Clear();

        var hostDdg = new Ship
        {
            Name = "DDG_Host", Side = 0, ModelPath = DdgModel, HullClassPath = WarshipHull, RadarPath = WarshipRadar,
            Length = 155.3f, Beam = 20.1f, Speed = 0f, HeadingDeg = 0f, Position = new Vector3(-20000f, 0f, 0f),
        };
        world.AddChild(hostDdg);
        await Frames(tree, 2);
        // Bravo keeps Link 16 up (Alpha would silence embarked helo's Link 16 via host EMCON inheritance)
        EmconController.For(hostDdg).SetState(EmconState.Bravo);

        var helo = new Helicopter { Name = "MH60R_Blue", Side = 0, HostShip = hostDdg, World = world };
        world.AddChild(helo);
        await Frames(tree, 2);

        Vector3 subPos = redSub.GlobalPosition;
        helo.LaunchImmediateAt(subPos + new Vector3(0f, 150f, 3000f), 0f);
        helo.RadarEnabled = false;
        helo.FlirEnabled = false;
        helo.Link16Enabled = true;

        var barrierCenter = subPos + new Vector3(0f, 0f, 2200f);
        var buoys = helo.DropSonobuoyPattern(SonobuoyPattern.BarrierLine, SonobuoyType.Difar, deep: true, center: barrierCenter, count: 3, spacingM: 2200f, bearingDeg: 90f);
        await Frames(tree, 2);
        Check(buoys.Count == 3 && helo.SonobuoysRemaining == 22 && buoys[0].HydrophoneDepthM >= 100f && buoys[0].HasVhfRelay,
            $"MH-60R dropped 3 deep DIFAR buoys (depth={buoys[0].HydrophoneDepthM:0} m, remaining={helo.SonobuoysRemaining}, VHF relay={buoys[0].HasVhfRelay})");

        await WaitGame(tree, 8.0);
        var btBuoy = BearingTrackFiles.Find(0, redSub);
        float xfixErrM = btBuoy != null && btBuoy.HasFix ? btBuoy.FixPosition.DistanceTo(redSub.GlobalPosition) : 99999f;
        Check(btBuoy != null && btBuoy.State == BearingTrackState.CrossFixed && btBuoy.HasFix && xfixErrM < 1500f,
            $"3-buoy DIFAR barrier cross-fixed deep Red SSN ({btBuoy?.Name}, err={xfixErrM:0} m, SMA={btBuoy?.SemiMajorM:0} m, angle={btBuoy?.MaxIntersectionAngleDeg:0}°)");

        // Fly helo out of VHF range (60 km > 45 km) -> buoys lose VHF relay & cross-fix degrades
        helo.GlobalPosition = barrierCenter + new Vector3(60_000f, 150f, 0f);
        await WaitGame(tree, 2.5);
        bool allLostVhf = true;
        foreach (var b in buoys) if (b.HasVhfRelay) allLostVhf = false;
        var btNoVhf = BearingTrackFiles.Find(0, redSub);
        Check(allLostVhf && (btNoVhf == null || !btNoVhf.HasFix),
            $"MH-60R out of VHF range (60 km): relays lost={allLostVhf}, cross-fix degraded (hasFix={btNoVhf?.HasFix})");

        // Buoy battery expiration cleanup
        var difarSet = SonobuoySettings.Load(SonobuoySettings.DifarPath);
        float origLife = difarSet.LifeSeconds;
        difarSet.LifeSeconds = 1f;
        await WaitGame(tree, 2.0);
        difarSet.LifeSeconds = origLife;
        int aliveCount = 0;
        foreach (var b in buoys) if (GodotObject.IsInstanceValid(b) && b.IsInsideTree()) aliveCount++;
        Check(aliveCount == 0, $"Expired DIFAR buoys cleaned up cleanly (alive={aliveCount})");

        // 3. P-8A drops deep DICASS buoy -> firm active track in TrackFiles
        TrackFiles.Clear();
        var p8 = new Aircraft.Aircraft { Name = "P8_Blue", Side = 0, World = world, Position = redSub.Position + new Vector3(0f, 850f, 4000f) };
        world.AddChild(p8);
        await Frames(tree, 2);
        p8.RadarEnabled = false;
        var dicass = p8.DropSonobuoy(SonobuoyType.Dicass, deep: true, seaPos: redSub.GlobalPosition + new Vector3(0f, 0f, 1500f));
        await WaitGame(tree, 8.0);
        var rtDicass = TrackFiles.Find(0, redSub);
        Check(dicass != null && p8.SonobuoysRemaining == 59 && rtDicass != null && rtDicass.LastRadar.Contains("DICASS"),
            $"P-8A DICASS buoy produced active range track ({rtDicass?.Name} \"{rtDicass?.LastRadar}\", P-8 buoys={p8.SonobuoysRemaining}, relay={dicass?.HasVhfRelay}, scans={dicass?.Scans}, contacts={dicass?.LastContacts})");

        Engine.TimeScale = 1.0;
        world.QueueFree();
        await Frames(tree, 2);
        TrackFiles.Clear();
        BearingTrackFiles.Clear();
    }

    // ---------------------------------------------------------------- C: Opt-in TmaFeedsTrackFiles bridge
    private static async Task PartC(SceneTree tree, TmaRules tmaRules)
    {
        GD.Print("--- C: Opt-in TmaFeedsTrackFiles promotion into TrackFiles ---");
        TrackFiles.Clear();
        BearingTrackFiles.Clear();
        var world = new Node3D { Name = "TmaPartCWorld", Position = Off };
        tree.Root.AddChild(world);

        var obs = new Submarine { Name = "SSN_BlueC", Side = 0, RadarPath = WarshipRadar, Position = Vector3.Zero };
        var tgt = new Ship
        {
            Name = "DDG_RedC", Side = 1, ModelPath = DdgModel, HullClassPath = WarshipHull, RadarPath = WarshipRadar,
            Length = 155.3f, Beam = 20.1f, Speed = 0f, HeadingDeg = 180f, Position = new Vector3(5000f, 0f, -3500f),
        };
        world.AddChild(obs);
        world.AddChild(tgt);
        await Frames(tree, 2);

        tmaRules.TmaFeedsTrackFiles = true;
        var hist = BuildSyntheticHistory(
            obs.GlobalPosition,
            ownSpeedKn: 14f, leg1Hdg: 300f, leg2Hdg: 60f, turnAtSec: 90f, totalSec: 190f, stepSec: 5f,
            tgtStart: obs.GlobalPosition + new Vector3(0f, 0f, -3800f), tgtSpeedKn: 8f, tgtHdg1: 180f, tgtZigAtSec: 999f, tgtHdg2: 180f, tgtSpeed2Kn: 8f,
            sigmaDeg: 0.35f, addNoise: false);

        double prevT = 0.0;
        for (int i = 0; i < hist.Count; i++)
        {
            var s = hist[i];
            if (i > 0)
            {
                await Frames(tree, 1);
                BearingTrackFiles.Tick(s.Timestamp - prevT);
            }
            prevT = s.Timestamp;
            obs.GlobalPosition = s.ObserverPos;
            obs.HeadingDeg = s.ObserverHeadingDeg;
            obs.Rotation = new Vector3(0f, -Mathf.DegToRad(s.ObserverHeadingDeg), 0f);
            var cut = new LobCut(obs, s.ObserverPos, s.BearingDeg, s.BearingErrorDeg, BearingTrackFiles.Now, LobSource.PassiveSonar);
            BearingTrackFiles.ReportCut(0, tgt, in cut, 14f, "", EmitterBand.SearchRadar, "BQQ-10");
        }

        var rt = TrackFiles.Find(0, tgt);
        Check(rt != null && rt.LastRadar == "TMA",
            $"TmaFeedsTrackFiles=true promotes converged TMA track into TrackFiles ({rt?.Name} \"{rt?.LastRadar}\" ±{rt?.Error:0} m)");

        world.QueueFree();
        await Frames(tree, 2);
    }

    // ---------------------------------------------------------------- Helpers
    private static List<TmaSample> BuildSyntheticHistory(
        Vector3 ownStart,
        float ownSpeedKn, float leg1Hdg, float leg2Hdg, float turnAtSec, float totalSec, float stepSec,
        Vector3 tgtStart, float tgtSpeedKn, float tgtHdg1, float tgtZigAtSec, float tgtHdg2, float tgtSpeed2Kn,
        float sigmaDeg, bool addNoise)
    {
        var list = new List<TmaSample>();
        Vector3 ownPos = ownStart;
        Vector3 tgtPos = tgtStart;
        float ownSpd = ownSpeedKn * 0.514444f;
        var rng = new Random(4242);

        for (float t = 0f; t <= totalSec + 0.01f; t += stepSec)
        {
            float ownHdg = t < turnAtSec ? leg1Hdg : leg2Hdg;
            float trueBrg = EmconRules.BearingDeg(ownPos, tgtPos);
            float noise = 0f;
            if (addNoise)
            {
                // Deterministic Box-Muller Gaussian noise
                double u1 = Math.Max(1.0 - rng.NextDouble(), 1e-6);
                double u2 = 1.0 - rng.NextDouble();
                double z = Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);
                noise = (float)(z * sigmaDeg * 0.7);
            }
            list.Add(new TmaSample(ownPos, ownHdg, Mathf.PosMod(trueBrg + noise, 360f), sigmaDeg, t));

            ownPos += Dir(ownHdg) * (ownSpd * stepSec);
            float tHdg = t < tgtZigAtSec ? tgtHdg1 : tgtHdg2;
            float tSpd = (t < tgtZigAtSec ? tgtSpeedKn : tgtSpeed2Kn) * 0.514444f;
            tgtPos += Dir(tHdg) * (tSpd * stepSec);
        }
        return list;
    }

    private static Vector3 Dir(float hdgDeg)
    {
        float rad = Mathf.DegToRad(hdgDeg);
        return new Vector3(Mathf.Sin(rad), 0f, -Mathf.Cos(rad));
    }

    private static async Task WaitPhys(SceneTree tree, Ship ship, float physSeconds)
    {
        float target = ship.Time + physSeconds;
        ulong guard = Time.GetTicksMsec() + 25000;
        while (ship.Time < target && Time.GetTicksMsec() < guard)
            await tree.ToSignal(tree, SceneTree.SignalName.PhysicsFrame);
    }

    private static async Task WaitGame(SceneTree tree, double gameSeconds)
    {
        double elapsed = 0;
        ulong guard = Time.GetTicksMsec() + 25000;
        while (elapsed < gameSeconds && Time.GetTicksMsec() < guard)
        {
            await Frames(tree, 1);
            elapsed += tree.Root.GetProcessDeltaTime();
        }
    }

    private static async Task Frames(SceneTree tree, int n)
    {
        for (int i = 0; i < n; i++)
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
    }

    private static void Check(bool cond, string msg)
    {
        if (cond) GD.Print($"  ok   {msg}");
        else { _failed++; GD.Print($"  FAIL {msg}"); }
    }
}
