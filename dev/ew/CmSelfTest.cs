using System;
using System.Threading.Tasks;
using Godot;
using NavalWargame.Sensors.Emcon;
using NavalWargame.Ships;
using NavalWargame.Weapons;
using NavalWargame.Weapons.Doctrine;
using NavalWargame.Weapons.Ew;
using NavalWargame.Weapons.Nulka;
using NavalWargame.World;

namespace NavalWargame.Dev.Countermeasures;

/// <summary>
/// Headless verification for Kill-Web Phase 3 (Mk 53 Nulka active decoy, unified Seeker-vs-Countermeasure
/// ECCM matrix, and Hard-Kill / Soft-Kill deconfliction):
///   --cm-fill      generates/refreshes res://weapons/ew/cm_rules.tres and res://weapons/nulka/nulka_settings.tres
///   --cm-selftest  runs Part A (pure matrix + seduction turn + fratricide cone), Part B (live DDG + Nulka vs
///                  ActiveRf Harpoon &amp; PassiveIir NSM at x8 time), and Part C (opt-in Hard/Soft deconfliction).
/// </summary>
public static class CmSelfTest
{
    private const string DdgModel = "res://assets/ships/ddg51/ddg51.gltf";
    private const string WarshipHull = "res://ships/hulls/placeholder_warship/placeholder_warship_hull.tres";
    private static readonly Vector3 Off = new(275_000f, 0f, 275_000f);

    private static int _failed;

    public static void Fill(SceneTree tree)
    {
        DirAccess.MakeDirRecursiveAbsolute("res://weapons/ew");
        DirAccess.MakeDirRecursiveAbsolute("res://weapons/nulka");

        var cm = ResourceLoader.Exists(CountermeasureRules.DefaultPath)
            ? ResourceLoader.Load<CountermeasureRules>(CountermeasureRules.DefaultPath)
            : new CountermeasureRules();
        cm.EnforceHardSoftFratricide = false; // backward-compatibility gate default
        var err1 = ResourceSaver.Save(cm, CountermeasureRules.DefaultPath);
        GD.Print($"  save {CountermeasureRules.DefaultPath} -> {err1}");

        var nulka = ResourceLoader.Exists(NulkaSettings.DefaultPath)
            ? ResourceLoader.Load<NulkaSettings>(NulkaSettings.DefaultPath)
            : new NulkaSettings();
        var err2 = ResourceSaver.Save(nulka, NulkaSettings.DefaultPath);
        GD.Print($"  save {NulkaSettings.DefaultPath} -> {err2}");

        GameQuit.Request(tree, err1 == Error.Ok && err2 == Error.Ok ? 0 : 1);
    }

    public static void Run(SceneTree tree) => _ = RunAsync(tree);

    private static async Task RunAsync(SceneTree tree)
    {
        _failed = 0;
        var cm = CountermeasureRules.Load();
        var nulkaCfg = NulkaSettings.Load();

        try
        {
            // ================================================================= PART A: Pure Rules
            GD.Print("--- A: Unified Seeker-vs-Countermeasure matrix, seduction turn, hard/soft fratricide ---");
            Check(ResourceLoader.Exists(CountermeasureRules.DefaultPath) && !cm.EnforceHardSoftFratricide,
                $"cm_rules.tres loaded with EnforceHardSoftFratricide={cm.EnforceHardSoftFratricide} (backward-compatible default)");

            // 1. PassiveIir (NSM) immune to Chaff, Nulka, and RF AECM
            float iirChaff = cm.EvaluateChaffSeduction(SeekerType.PassiveIir, 0.25f);
            float iirNulka = cm.EvaluateNulkaSeduction(SeekerType.PassiveIir, 0.25f, 45f);
            var (iirAecmScale, iirHoj) = cm.EvaluateAecmEffect(SeekerType.PassiveIir, 0.25f, true, true);
            Check(iirChaff == 0f && iirNulka == 0f && Mathf.IsEqualApprox(iirAecmScale, 1f) && !iirHoj,
                $"PassiveIir ignores Chaff ({iirChaff:0.00}), Nulka ({iirNulka:0.00}), and RF AECM (scale={iirAecmScale:0.00}, hoj={iirHoj})");

            // 2. ActiveRf: Nulka >> static Chaff, and ECCM Doppler gate degrades static Chaff
            float rfChaffLowEccm = cm.EvaluateChaffSeduction(SeekerType.ActiveRf, 0.10f);
            float rfChaffHighEccm = cm.EvaluateChaffSeduction(SeekerType.ActiveRf, 0.80f);
            float rfNulkaNoTurn = cm.EvaluateNulkaSeduction(SeekerType.ActiveRf, 0.25f, 0f);
            float rfChaffMidEccm = cm.EvaluateChaffSeduction(SeekerType.ActiveRf, 0.25f);
            Check(rfNulkaNoTurn > rfChaffMidEccm * 2f && rfChaffHighEccm < rfChaffLowEccm,
                $"ActiveRf seduced much more strongly by Nulka ({rfNulkaNoTurn:0.00}) than Chaff ({rfChaffMidEccm:0.00}); ECCM Doppler gate degrades Chaff ({rfChaffLowEccm:0.00} -> {rfChaffHighEccm:0.00})");

            // 3. ActiveRf HOJ vs non-HOJ under active ship jammer
            var (rfAecmNoHoj, rfLocksNoHoj) = cm.EvaluateAecmEffect(SeekerType.ActiveRf, 0.25f, false, true);
            var (rfAecmHoj, rfLocksHoj) = cm.EvaluateAecmEffect(SeekerType.ActiveRf, 0.25f, true, true);
            Check(rfAecmNoHoj < 0.85f && !rfLocksNoHoj && Mathf.IsEqualApprox(rfAecmHoj, 1f) && rfLocksHoj,
                $"ActiveRf AECM degrades non-HOJ ({rfAecmNoHoj:0.00}) while HOJ locks jammer (scale={rfAecmHoj:0.00}, hoj={rfLocksHoj})");

            // 4. DualRfIir takes half seduction from RF-only decoys
            float dualNulka = cm.EvaluateNulkaSeduction(SeekerType.DualRfIir, 0.25f, 0f);
            float dualChaff = cm.EvaluateChaffSeduction(SeekerType.DualRfIir, 0.25f);
            Check(Mathf.Abs(dualNulka - rfNulkaNoTurn * cm.NulkaDualMultiplier) < 0.01f
                  && Mathf.Abs(dualChaff - rfChaffMidEccm * cm.ChaffDualMultiplier) < 0.01f,
                $"DualRfIir receives half RF-only seduction (Nulka={dualNulka:0.00}, Chaff={dualChaff:0.00})");

            // 5. AntiRadiation homes when emitting and loses lock under EMCON silence
            bool armEmit = cm.EvaluateAntiRadiationLock(targetEmitting: true, randomRoll01: 0.5f);
            bool armSilent = cm.EvaluateAntiRadiationLock(targetEmitting: false, randomRoll01: 0.5f);
            Check(armEmit && !armSilent,
                $"AntiRadiation locks emitting ship ({armEmit}) and misses/coasts under EMCON silence ({armSilent})");

            // 6. Seduction turn bonus increases Nulka seduction chance
            Vector3 shipPos = Vector3.Zero;
            Vector3 threatPos = new(0f, 10f, -6000f);  // threat approaching from north (-Z)
            Vector3 decoyPos = new(120f, 68f, 0f);     // Nulka hovering off starboard (+X)
            Vector3 fwdAway = new Vector3(-0.7071f, 0f, -0.7071f).Normalized(); // 45° port turn away from stbd Nulka
            Vector3 fwdToward = new Vector3(0.7071f, 0f, -0.7071f).Normalized(); // turning toward Nulka
            float turnAwayDeg = CountermeasureRules.ComputeSeductionTurnAngleDeg(shipPos, fwdAway, 12f, decoyPos, threatPos);
            float turnTowardDeg = CountermeasureRules.ComputeSeductionTurnAngleDeg(shipPos, fwdToward, 12f, decoyPos, threatPos);
            float nulkaWithTurn = cm.EvaluateNulkaSeduction(SeekerType.ActiveRf, 0.45f, turnAwayDeg);
            float nulkaBase = cm.EvaluateNulkaSeduction(SeekerType.ActiveRf, 0.45f, 0f);
            Check(turnAwayDeg >= 40f && turnTowardDeg == 0f && nulkaWithTurn > nulkaBase + 0.15f,
                $"Seduction turn away ({turnAwayDeg:0.0}°, toward={turnTowardDeg:0.0}°) boosts Nulka seduction ({nulkaBase:0.00} -> {nulkaWithTurn:0.00})");

            // 7. Hard-Kill / Soft-Kill fratricide cone & opt-in gate
            var chaffInCone = new[] { new Vector3(100f, 30f, -1500f) };
            var chaffOutCone = new[] { new Vector3(1500f, 30f, 100f) };
            Vector3 intPos = new(0f, 40f, -1200f);
            float penDefaultOff = cm.EvaluateHardSoftPkPenalty(shipPos, intPos, threatPos, chaffInCone, false);
            var cmStrict = new CountermeasureRules { EnforceHardSoftFratricide = true };
            float penInCone = cmStrict.EvaluateHardSoftPkPenalty(shipPos, intPos, threatPos, chaffInCone, false);
            float penOutCone = cmStrict.EvaluateHardSoftPkPenalty(shipPos, intPos, threatPos, chaffOutCone, false);
            Check(penDefaultOff == 0f && Mathf.IsEqualApprox(penInCone, cmStrict.HardSoftPkPenalty) && penOutCone == 0f,
                $"Hard/Soft fratricide gate: defaultOff={penDefaultOff:0.00}, inCone={penInCone:0.00}, outCone={penOutCone:0.00}");

            // ================================================================= PART B: Live DDG + Nulka (x8 time)
            GD.Print("--- B: Live DDG-51 Nulka vs ActiveRf Harpoon & PassiveIir NSM (x8 time) ---");
            var world = new Node3D { Name = "CmTestWorld", Position = Off };
            tree.Root.AddChild(world);

            var ddg = new Ship
            {
                Name = "DDG_CmBlue",
                Side = 0,
                ModelPath = DdgModel,
                HullClassPath = WarshipHull,
                Length = 155.3f,
                Beam = 20.1f,
                Position = Vector3.Zero,
                Speed = 12f,
            };
            world.AddChild(ddg);
            await Frames(tree, 3);

            // Verify UnitDoctrine reports Nulka as Fitted = true
            var doc = ShipDoctrineController.For(ddg);
            await Frames(tree, 1);
            bool nulkaFittedInDoctrine = false;
            foreach (var f in doc.GetFittedSystems())
                if (f.Kind == WeaponSystemKind.Nulka && f.Fitted) { nulkaFittedInDoctrine = true; break; }
            Check(doc.HasNulka && nulkaFittedInDoctrine,
                $"UnitDoctrine.GetFittedSystems() reports Mk 53 Nulka as Fitted={nulkaFittedInDoctrine}");

            var nulkaLauncher = ddg.GetNodeOrNull<NulkaLauncher>("NulkaLauncher");
            Check(nulkaLauncher != null && nulkaLauncher.Ready == 4,
                $"DDG-51 auto-fitted with NulkaLauncher (ready={nulkaLauncher?.Ready}/4)");

            // Fire Nulka and execute a 45° seduction turn away from its bearing
            if (nulkaLauncher != null) nulkaLauncher.RollOverride = 0.99f; // deterministic seduction check for eligible seekers
            var decoy = nulkaLauncher?.FireManual();
            ddg.RotationDegrees = new Vector3(0f, 45f, 0f); // turn 45° port away from decoy

            Engine.TimeScale = 8.0;
            await WaitGame(tree, 4.5);

            bool inEmitterReg = false;
            foreach (var em in EmitterRegistry.Active())
                if (em.Owner == decoy && em.EmitterId == "nulka_rf") { inEmitterReg = true; break; }
            float decoyRcs = decoy?.Echo?.Settings?.CrossSection ?? 0f;
            Check(decoy != null && decoy.Radiating && decoyRcs >= 3500f && inEmitterReg,
                $"Nulka hovering & radiating (alt={decoy?.GlobalPosition.Y:0} m, RadarEcho RCS={decoyRcs:0} m², EmitterRegistry={inEmitterReg})");

            // Spawn incoming ActiveRf Harpoon at 4.5 km heading straight at DDG
            var harpoon = Missile.CreateInFlight(ddg.GlobalPosition + new Vector3(0f, 10f, -4500f), Vector3.Back, 280f);
            harpoon.ApplySettings(NsmSettings.Harpoon);
            harpoon.Target = ddg;
            harpoon.LaunchSide = 1;
            harpoon.SeekerOnDistance = 0f; // seeker active immediately
            world.AddChild(harpoon);

            // Spawn incoming PassiveIir NSM at 4.5 km heading straight at DDG
            var nsm = Missile.CreateInFlight(ddg.GlobalPosition + new Vector3(200f, 10f, -4500f), Vector3.Back, 280f);
            nsm.ApplySettings(NsmSettings.Default);
            nsm.Target = ddg;
            nsm.LaunchSide = 1;
            nsm.SeekerOnDistance = 0f; // seeker active immediately
            world.AddChild(nsm);

            await WaitGame(tree, 5.0);

            Check(harpoon.Seduced,
                $"ActiveRf Harpoon seduced onto hovering Nulka (Seduced={harpoon.Seduced}, Lured={nulkaLauncher?.Lured})");
            Check(!nsm.Seduced,
                $"PassiveIir NSM ignored hovering Nulka and flew straight past (Seduced={nsm.Seduced})");

            // ================================================================= PART C: Opt-in Hard/Soft Deconfliction
            GD.Print("--- C: Opt-in Hard-Kill / Soft-Kill deconfliction & live penalty ---");
            Engine.TimeScale = 1.0;
            CountermeasureRules.SetOverride(cmStrict);

            var mockTrack = new Track
            {
                Threat = harpoon,
                Committed = 1,
                TimeToGo = 3.0f,
            };
            bool inhibitClose = doc.SoftKillInhibitedByHardKill(mockTrack);
            mockTrack.TimeToGo = 15.0f;
            bool inhibitFar = doc.SoftKillInhibitedByHardKill(mockTrack);
            Check(inhibitClose && !inhibitFar,
                $"ShipDoctrineController.SoftKillInhibitedByHardKill holds chaff in terminal window (tgo=3s -> {inhibitClose}, tgo=15s -> {inhibitFar})");

            var jammer = new Jammer { Name = "TestAecm", Active = true };
            ddg.AddChild(jammer);
            await Frames(tree, 2);
            Vector3 liveThreatPos = ddg.GlobalPosition + new Vector3(0f, 15f, -3000f);
            Vector3 liveIntPos = ddg.GlobalPosition + new Vector3(0f, 30f, -1500f);
            float livePenJamOn = cmStrict.EvaluateHardSoftPkPenaltyLive(ddg, liveIntPos, liveThreatPos);
            jammer.Active = false;
            float livePenJamOff = cmStrict.EvaluateHardSoftPkPenaltyLive(ddg, liveIntPos, liveThreatPos);
            Check(Mathf.IsEqualApprox(livePenJamOn, cmStrict.HardSoftPkPenalty) && livePenJamOff == 0f,
                $"Live Hard/Soft Pk penalty with friendly jammer ON={livePenJamOn:0.00}, OFF={livePenJamOff:0.00}");

            // Readouts
            GD.Print("\n--- Readouts ---");
            GD.Print($"\n[{cm.DisplayName}]\n{cm.Readout()}");
            GD.Print($"\n[{nulkaCfg.DisplayName}]\n{nulkaCfg.Readout()}");

            world.QueueFree();
            await Frames(tree, 2);
        }
        catch (Exception ex)
        {
            _failed++;
            GD.PrintErr($"CM SELFTEST EXCEPTION: {ex}");
        }
        finally
        {
            CountermeasureRules.SetOverride(null);
            Engine.TimeScale = 1.0;
        }

        GD.Print(_failed == 0 ? "CM SELFTEST PASS" : $"CM SELFTEST FAILED ({_failed})");
        GameQuit.Request(tree, _failed == 0 ? 0 : 1);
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
