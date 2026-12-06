using System;
using System.Threading.Tasks;
using Godot;
using NavalWargame.Sensors.Emcon;
using NavalWargame.Sensors.Esm;
using NavalWargame.Sensors.Radar;
using NavalWargame.Ships;
using NavalWargame.Ships.Ais;
using NavalWargame.Ships.Vision;
using NavalWargame.Weapons.Doctrine;
using NavalWargame.World;

namespace NavalWargame.Dev.Roe;

/// <summary>
/// Headless verification for Phase 5 (Neutral Shipping Clutter, AIS &amp; ROE / PID Matrix):
///   --roe-fill      generates/refreshes res://ships/ais/ais_settings.tres and res://weapons/doctrine/roe_rules.tres
///   --roe-selftest  runs Part A (pure ROE/PID truth table, spoofing mismatch, overrides) and
///                   Part B (live Neutral merchant + spoofing Red DDG + Blue DDG under WeaponsTight),
///                   exiting 0 on pass or 1 on failure.
/// </summary>
public static class RoeSelfTest
{
    private const string DdgModel = "res://assets/ships/ddg51/ddg51.gltf";
    private const string WarshipHull = "res://ships/hulls/placeholder_warship/placeholder_warship_hull.tres";
    private const string WarshipMob = "res://ships/mobility/placeholder_warship_mobility.tres";
    private const string WarshipRadar = "res://sensors/radar/classes/placeholder_warship_radar.tres";
    private static readonly Vector3 Off = new(240_000f, 0f, 240_000f);

    private static int _failed;

    public static void Fill(SceneTree tree)
    {
        DirAccess.MakeDirRecursiveAbsolute("res://ships/ais");
        DirAccess.MakeDirRecursiveAbsolute("res://weapons/doctrine");

        SaveRes(AisSettings.DefaultPath, ResourceLoader.Exists(AisSettings.DefaultPath)
            ? ResourceLoader.Load<AisSettings>(AisSettings.DefaultPath)
            : new AisSettings());

        SaveRes(RoeRules.DefaultPath, ResourceLoader.Exists(RoeRules.DefaultPath)
            ? ResourceLoader.Load<RoeRules>(RoeRules.DefaultPath)
            : new RoeRules());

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
        var roeRules = RoeRules.Load();
        var aisSettings = AisSettings.Load();
        bool origEnforced = roeRules.Enforced;

        try
        {
            await PartA(tree, roeRules, aisSettings);
            await PartB(tree, roeRules);

            GD.Print("\n--- Readouts ---");
            GD.Print($"\n[{aisSettings.DisplayName}]\n{aisSettings.Readout()}");
            GD.Print($"\n[{roeRules.DisplayName}]\n{roeRules.Readout()}");
        }
        catch (Exception ex)
        {
            _failed++;
            GD.PrintErr($"ROE SELFTEST EXCEPTION: {ex}");
        }
        finally
        {
            roeRules.Enforced = origEnforced;
            RoeEvaluator.ClearOverrides();
            PidLedger.Clear();
            TrackFiles.Clear();
            BearingTrackFiles.Clear();
            Engine.TimeScale = 1.0;
        }

        GD.Print(_failed == 0 ? "ROE SELFTEST PASS" : $"ROE SELFTEST FAILED ({_failed})");
        GameQuit.Request(tree, _failed == 0 ? 0 : 1);
    }

    // ---------------------------------------------------------------- A: Pure ROE & PID Rules
    private static async Task PartA(SceneTree tree, RoeRules roeRules, AisSettings aisSettings)
    {
        GD.Print("--- A: ROE truth table, 1-vs-2 PID sources, HostileAct, AIS spoofing mismatch, TAO override ---");
        Check(ResourceLoader.Exists(AisSettings.DefaultPath), $"ais_settings.tres loaded ({AisSettings.DefaultPath})");
        Check(ResourceLoader.Exists(RoeRules.DefaultPath), $"roe_rules.tres loaded ({RoeRules.DefaultPath})");
        Check(!roeRules.Enforced, "RoeRules.Enforced defaults to false for backward compatibility");

        PidLedger.Clear();
        RoeEvaluator.ClearOverrides();
        var world = new Node3D { Name = "RoePartAWorld", Position = Off };
        tree.Root.AddChild(world);

        var blue = new Ship { Name = "Blue_A", Side = 0, Position = Vector3.Zero };
        var unk = new Ship { Name = "Unk_A", Side = 1, Speed = 14f * 0.514444f, Position = new Vector3(0f, 0f, -8000f) };
        var neut = new Ship { Name = "Neut_A", Side = VisionRules.NeutralSide, Speed = 12f * 0.514444f, Position = new Vector3(4000f, 0f, -8000f) };
        var spoof = new Ship { Name = "Spoof_A", Side = 1, Speed = 28f * 0.514444f, Position = new Vector3(-4000f, 0f, -8000f) };
        world.AddChild(blue);
        world.AddChild(unk);
        world.AddChild(neut);
        world.AddChild(spoof);
        await Frames(tree, 2);

        var echoUnk = RadarEcho.Attach(unk, new RadarEchoSettings(), unk, unk.Side);
        var echoNeut = RadarEcho.Attach(neut, new RadarEchoSettings(), neut, neut.Side);
        var echoSpoof = RadarEcho.Attach(spoof, new RadarEchoSettings(), spoof, spoof.Side);
        var trkUnk = new RadarTrack { Number = 1, Side = 0, Echo = echoUnk, State = TrackState.Firm, Position = unk.GlobalPosition };
        var trkNeut = new RadarTrack { Number = 2, Side = 0, Echo = echoNeut, State = TrackState.Firm, Position = neut.GlobalPosition };
        var trkSpoof = new RadarTrack { Number = 3, Side = 0, Echo = echoSpoof, State = TrackState.Firm, Position = spoof.GlobalPosition, Velocity = new Vector3(0f, 0f, -28f * 0.514444f) };

        // 0. Enforced = false -> always allowed
        roeRules.Enforced = false;
        Check(RoeEvaluator.CanEngage(blue, trkUnk, out string r0), $"Enforced=false allows engagement ({r0})");

        roeRules.Enforced = true;

        // 1. Neutral vessel with AisCivilian -> Neutral disposition, blocked under Tight & Free & Hold
        PidLedger.AddEvidence(0, neut, PidSource.AisCivilian, trkNeut);
        RoeEvaluator.SetSideRoe(0, RoeState.WeaponsTight);
        bool neutTight = RoeEvaluator.CanEngage(blue, trkNeut, out string rNeutT);
        RoeEvaluator.SetSideRoe(0, RoeState.WeaponsFree);
        bool neutFree = RoeEvaluator.CanEngage(blue, trkNeut, out string rNeutF);
        Check(!neutTight && !neutFree && trkNeut.Disposition == TrackDisposition.Neutral && rNeutT.Contains("NEUTRAL"),
            $"Neutral vessel blocked under Tight & Free (disp={trkNeut.Disposition}, reason=\"{rNeutT}\")");

        // 2. Unknown contact: WeaponsHold=deny, WeaponsTight=deny, WeaponsFree=allow
        RoeEvaluator.SetSideRoe(0, RoeState.WeaponsHold);
        bool unkHold = RoeEvaluator.CanEngage(blue, trkUnk, out string rHold);
        RoeEvaluator.SetSideRoe(0, RoeState.WeaponsTight);
        bool unkTight0 = RoeEvaluator.CanEngage(blue, trkUnk, out string rTight0);
        RoeEvaluator.SetSideRoe(0, RoeState.WeaponsFree);
        bool unkFree = RoeEvaluator.CanEngage(blue, trkUnk, out string rFree);
        Check(!unkHold && !unkTight0 && unkFree,
            $"Unknown truth table: Hold={unkHold} (\"{rHold}\"), Tight={unkTight0} (\"{rTight0}\"), Free={unkFree} (\"{rFree}\")");

        // 3. WeaponsTight: 1 hostile source (Suspect) -> still denied; 2 hostile sources -> Hostile & cleared
        RoeEvaluator.SetSideRoe(0, RoeState.WeaponsTight);
        PidLedger.AddEvidence(0, unk, PidSource.EsmMilitaryEmitter, trkUnk);
        bool tight1 = RoeEvaluator.CanEngage(blue, trkUnk, out string rTight1);
        PidLedger.AddEvidence(0, unk, PidSource.AcousticWarshipSignature, trkUnk);
        bool tight2 = RoeEvaluator.CanEngage(blue, trkUnk, out string rTight2);
        Check(!tight1 && tight2 && trkUnk.Disposition == TrackDisposition.Hostile,
            $"WeaponsTight 1 vs 2 PID sources: 1-src={tight1} (\"{rTight1}\") -> 2-src={tight2} (\"{rTight2}\")");

        // 4. HostileAct immediate clearance even under WeaponsHold and WeaponsTight (with 1 source)
        PidLedger.Clear();
        trkUnk.Disposition = TrackDisposition.Unknown;
        PidLedger.AddEvidence(0, unk, PidSource.HostileAct, trkUnk);
        RoeEvaluator.SetSideRoe(0, RoeState.WeaponsHold);
        bool holdAct = RoeEvaluator.CanEngage(blue, trkUnk, out string rHoldAct);
        RoeEvaluator.SetSideRoe(0, RoeState.WeaponsTight);
        bool tightAct = RoeEvaluator.CanEngage(blue, trkUnk, out string rTightAct);
        Check(holdAct && tightAct, $"HostileAct clears immediately under Hold & Tight (\"{rHoldAct}\" / \"{rTightAct}\")");

        // 5. 28-kn spoofing warship claiming AisCivilian -> AisMismatch flagged automatically by SyncFromSensors
        PidLedger.AddEvidence(0, spoof, PidSource.AisCivilian, trkSpoof);
        var recSpoof = PidLedger.SyncFromSensors(0, trkSpoof);
        Check(recSpoof != null && recSpoof.HasAisMismatch && recSpoof.Tier == PidTier.Suspect,
            $"28-kn spoofing warship flags AisMismatch automatically (sources={recSpoof?.Sources}, tier={recSpoof?.Tier})");

        // 6. TAO ForceAuthorize override clears engagement even under WeaponsHold
        RoeEvaluator.SetSideRoe(0, RoeState.WeaponsHold);
        bool beforeForce = RoeEvaluator.CanEngage(blue, trkSpoof, out _);
        PidLedger.SetForceAuthorize(0, spoof, true);
        bool afterForce = RoeEvaluator.CanEngage(blue, trkSpoof, out string rForce);
        Check(!beforeForce && afterForce, $"TAO ForceAuthorize override under Hold: {beforeForce} -> {afterForce} (\"{rForce}\")");

        world.QueueFree();
        await Frames(tree, 2);
    }

    // ---------------------------------------------------------------- B: Live Ships (x8 time)
    private static async Task PartB(SceneTree tree, RoeRules roeRules)
    {
        GD.Print("--- B: Live Neutral merchant + AIS-spoofing Red DDG + Blue DDG under WeaponsTight ---");
        PidLedger.Clear();
        RoeEvaluator.ClearOverrides();
        TrackFiles.Clear();
        BearingTrackFiles.Clear();

        var world = new Node3D { Name = "RoePartBWorld", Position = Off };
        tree.Root.AddChild(world);

        roeRules.Enforced = true;
        RoeEvaluator.SetSideRoe(0, RoeState.WeaponsTight);

        var blueDdg = new Ship
        {
            Name = "DDG_BlueRoe", Side = 0, ModelPath = DdgModel, HullClassPath = WarshipHull,
            MobilityPath = WarshipMob, RadarPath = WarshipRadar,
            Length = 155.3f, Beam = 20.1f, Speed = 10f * 0.514444f, TargetSpeed = 10f * 0.514444f,
            HeadingDeg = 0f, Position = Vector3.Zero,
        };
        var redDdg = new Ship
        {
            Name = "DDG_RedSpoof", Side = 1, ModelPath = DdgModel, HullClassPath = WarshipHull,
            MobilityPath = WarshipMob, RadarPath = WarshipRadar,
            Length = 155.3f, Beam = 20.1f, Speed = 14f * 0.514444f, TargetSpeed = 14f * 0.514444f,
            HeadingDeg = 90f, Position = new Vector3(0f, 0f, -18000f),
        };
        world.AddChild(blueDdg);
        world.AddChild(redDdg);
        await Frames(tree, 2);

        // Spawn Neutral merchant via NeutralVessel helper (Side = 2, AIS Normal)
        var merchant = NeutralVessel.Spawn(world, AisVesselType.Merchant, Off + new Vector3(6000f, 0f, -15000f), 90f, 13f, "MV CORAL STAR", "366123456");

        // Red DDG starts in Bravo (radars silent) at 14 kn, spoofing civilian AIS!
        EmconController.For(redDdg).SetState(EmconState.Bravo);
        var redSpoofAis = new AisTransponder
        {
            Name = "AisTransponder",
            OwnerShip = redDdg,
            Mode = AisMode.Spoofing,
            VesselType = AisVesselType.Merchant,
            Mmsi = "366999888",
            VesselName = "MV FALSE FLAG",
        };
        redDdg.AddChild(redSpoofAis);

        await Frames(tree, 3);
        Engine.TimeScale = 8.0;
        await WaitGame(tree, 14.0);

        var trkMerch = TrackFiles.Find(0, merchant);
        var trkRed = TrackFiles.Find(0, redDdg);
        Check(trkMerch != null && trkRed != null,
            $"Blue DDG holds live radar tracks on Neutral merchant ({trkMerch?.Name}) and spoofing Red DDG ({trkRed?.Name})");

        bool canFireMerch = RoeEvaluator.CanEngage(blueDdg, trkMerch, out string rMerch);
        bool canFireRed1 = RoeEvaluator.CanEngage(blueDdg, trkRed, out string rRed1);
        Check(!canFireMerch && trkMerch?.Disposition == TrackDisposition.Neutral,
            $"Blue DDG blocked from engaging Neutral merchant ({trkMerch?.Disposition}, \"{rMerch}\")");
        Check(!canFireRed1,
            $"Blue DDG initially blocked on 14-kn silent AIS-spoofing Red DDG (disp={trkRed?.Disposition}, \"{rRed1}\")");

        // Red DDG turns on military search radar (Delta -> Blue ESM intercepts EsmMilitaryEmitter) AND accelerates to 26 kn (> 22 kn -> AisMismatch)
        EmconController.For(redDdg).SetState(EmconState.Delta);
        redDdg.Speed = 26f * 0.514444f;
        redDdg.TargetSpeed = 26f * 0.514444f;
        await WaitGame(tree, 12.0);

        bool canFireRed2 = RoeEvaluator.CanEngage(blueDdg, trkRed, out string rRed2);
        var recRed = PidLedger.Find(0, redDdg);
        Check(canFireRed2 && trkRed?.Disposition == TrackDisposition.Hostile && recRed != null && recRed.HasAisMismatch && (recRed.Sources & PidSource.EsmMilitaryEmitter) != 0,
            $"Red DDG radiates military radar + runs 26 kn -> PID clears to Hostile & CanEngage=True (sources={recRed?.Sources}, \"{rRed2}\")");

        Engine.TimeScale = 1.0;
        world.QueueFree();
        await Frames(tree, 2);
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
