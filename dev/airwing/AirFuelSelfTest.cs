using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using NavalWargame.Aircraft;
using NavalWargame.Aircraft.Aar;
using NavalWargame.Aircraft.Airbase;
using NavalWargame.Aircraft.Loadouts;
using NavalWargame.Ships;
using NavalWargame.Ships.Logistics;
using NavalWargame.Ships.Mobility;
using NavalWargame.World;
using NavalWargame.World.Campaign;

namespace NavalWargame.Dev.Airwing;

/// <summary>
/// Headless verification for Slice 5 Phase 2 (Aircraft Fuel Endurance, Afterburner, Drop Tanks,
/// Modular Loadouts, Dynamic Joker/Bingo RTB, and Aerial Refueling TankerController):
///   `godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --airfuel-fill`
///   `godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --airfuel-selftest`
/// </summary>
public static class AirFuelSelfTest
{
    private const float Kn = MobilitySettings.Knot;

    private static int _fails;

    private static void Check(bool ok, string what)
    {
        GD.Print($"{(ok ? "  ok  " : "  FAIL")} {what}");
        if (!ok) _fails++;
    }

    public static void Fill(SceneTree tree)
    {
        DirAccess.MakeDirRecursiveAbsolute("res://aircraft");
        DirAccess.MakeDirRecursiveAbsolute("res://aircraft/loadouts");

        if (!ResourceLoader.Exists(AirWingRules.Path))
            ResourceSaver.Save(new AirWingRules { EnforceFuelAndDeckOps = false }, AirWingRules.Path);
        else if (ResourceLoader.Load<AirWingRules>(AirWingRules.Path) is { } r)
        {
            r.EnforceFuelAndDeckOps = false;
            ResourceSaver.Save(r, AirWingRules.Path);
        }

        foreach (string p in AircraftLoadout.AllPresetPaths)
        {
            if (!ResourceLoader.Exists(p))
                ResourceSaver.Save(AircraftLoadout.CreatePreset(p), p);
        }

        foreach (var f in Tuning.TuningCatalog.Discover())
        {
            if (f.Path == AirWingRules.Path || AircraftLoadout.AllPresetPaths.Contains(f.Path))
                GD.Print($"fill {f.Path}: {f.Save()}");
        }

        GameQuit.Request(tree);
    }

    public static async void Run(SceneTree tree)
    {
        _fails = 0;
        var defaultRules = AirWingRules.Load();
        var j11Loadout = AircraftLoadout.Load(AircraftLoadout.J11BarcapPath);
        var jh7Loadout = AircraftLoadout.Load(AircraftLoadout.Jh7MaritimeStrikePath);
        var h6Loadout = AircraftLoadout.Load(AircraftLoadout.H6kYj12StrikePath);
        var p8Loadout = AircraftLoadout.Load(AircraftLoadout.P8AswMaritimePath);
        var stobar = AirbaseSettings.Load(AirbaseSettings.StobarCarrierPath);

        Vector2 origWindDir = Wind.Direction;
        float origWindSpeed = Wind.Speed;

        var cond = (ConditionsSettings)ConditionsSettings.Load().Duplicate();
        cond.SeaStateFromWind = false;
        cond.SeaState = 3;
        cond.TimeOfDay = 12f;
        cond.HoursPerMinute = 0f;
        cond.WeatherFile = "res://world/conditions/weather/clear.tres";
        Conditions.Use(cond);

        if (tree.CurrentScene != null)
            tree.CurrentScene.ProcessMode = Node.ProcessModeEnum.Disabled;

        try
        {
            PartA(defaultRules, j11Loadout, jh7Loadout, h6Loadout, p8Loadout, stobar);
            await PartB(tree);

            GD.Print("\n--- Readouts ---");
            GD.Print($"\n[{j11Loadout.DisplayName}]\n{j11Loadout.Readout()}");
            GD.Print($"\n[{jh7Loadout.DisplayName}]\n{jh7Loadout.Readout()}");
            GD.Print($"\n[{h6Loadout.DisplayName}]\n{h6Loadout.Readout()}");
            GD.Print($"\n[{p8Loadout.DisplayName}]\n{p8Loadout.Readout()}");
        }
        catch (Exception e)
        {
            GD.Print("  FAIL exception: " + e);
            _fails++;
        }
        finally
        {
            AirWingRules.SetOverride(null);
            CampaignRules.SetOverride(null);
            LogisticsRules.SetOverride(null);
            Conditions.Use(null);
            Wind.Direction = origWindDir;
            Wind.Speed = origWindSpeed;
            Engine.TimeScale = 1.0;
        }

        GD.Print(_fails == 0 ? "AIRFUEL SELFTEST PASS" : $"AIRFUEL SELFTEST FAILED ({_fails})");
        GameQuit.Request(tree, _fails == 0 ? 0 : 1);
    }

    // -------------------------------------------------------------------------
    // Part A: Pure Rules (4.2x AB, External-First Drain, Bingo vs Distance, STOBAR Trim)
    // -------------------------------------------------------------------------
    private static void PartA(
        AirWingRules defaultRules,
        AircraftLoadout j11,
        AircraftLoadout jh7,
        AircraftLoadout h6,
        AircraftLoadout p8,
        AirbaseSettings stobar)
    {
        GD.Print("--- A: pure fuel, drop-tank, loadout & AAR rules ---");

        bool allExist = AircraftLoadout.AllPresetPaths.All(p => ResourceLoader.Exists(p));
        Check(allExist && !defaultRules.EnforceFuelAndDeckOps,
            $"all {AircraftLoadout.AllPresetPaths.Length} loadout .tres presets exist and AirWingRules.EnforceFuelAndDeckOps={defaultRules.EnforceFuelAndDeckOps}");

        // 1. Afterburner burns ~4.2x cruise rate
        var fuelJ11 = AirFuelState.FromLoadout(j11);
        float cruiseBurn = fuelJ11.CurrentBurnKgPerMin(afterburnerOverride: false);
        float abBurn = fuelJ11.CurrentBurnKgPerMin(afterburnerOverride: true);
        float ratio = abBurn / Mathf.Max(cruiseBurn, 0.01f);
        Check(Mathf.IsEqualApprox(ratio, 4.2f, 0.05f),
            $"afterburner burn ({abBurn:0.0} kg/min) is {ratio:0.00}x cruise burn ({cruiseBurn:0.0} kg/min)");

        // 2. External drop tank drains before internal fuel; jettison sheds drag & weight
        var fuelJh7 = AirFuelState.FromLoadout(jh7);
        float intStart = fuelJh7.InternalFuelKg;
        float extStart = fuelJh7.ExternalFuelKg;
        float burnWithTank = fuelJh7.CurrentBurnKgPerMin(false);
        float weightWithTank = fuelJh7.CurrentWeightKg;

        fuelJh7.Step(600f, afterburnerOverride: false); // 10 min cruise (~650 kg)
        Check(fuelJh7.ExternalFuelKg < extStart - 400f && Mathf.IsEqualApprox(fuelJh7.InternalFuelKg, intStart, 0.1f),
            $"external drop tank drained first ({extStart:0}->{fuelJh7.ExternalFuelKg:0} kg) while internal stayed untouched ({fuelJh7.InternalFuelKg:0} kg)");

        float shedKg = fuelJh7.JettisonDropTanks();
        float burnClean = fuelJh7.CurrentBurnKgPerMin(false);
        Check(!fuelJh7.HasDropTanks && shedKg > 0f && fuelJh7.CurrentWeightKg < weightWithTank - 1000f && burnClean < burnWithTank,
            $"jettisoning drop tank shed {shedKg:0} kg and reduced cruise burn ({burnWithTank:0.0}->{burnClean:0.0} kg/min)");

        // 3. Dynamic BingoFuelKg increases with distance from carrier; Joker = 1.25x Bingo
        float bingo20km = fuelJ11.ComputeBingoFuelKg(20_000f);
        float bingo250km = fuelJ11.ComputeBingoFuelKg(250_000f);
        float joker250km = fuelJ11.ComputeJokerFuelKg(250_000f);
        Check(bingo250km > bingo20km * 1.4f && Mathf.IsEqualApprox(joker250km, bingo250km * 1.25f, 0.5f),
            $"Bingo increases with distance (20 km={bingo20km:0} kg -> 250 km={bingo250km:0} kg) and Joker=1.25x Bingo ({joker250km:0} kg)");

        // 4. STOBAR weight check rejects overweight strike+tank loadout unless fuel is trimmed
        Wind.Direction = Vector2.Right;
        Wind.Speed = 6.0f;
        var cvMock = new Ship
        {
            Name = "CV_Stobar_FuelMock",
            HeadingDeg = 270f,
            Rotation = new Vector3(0f, -Mathf.DegToRad(270f), 0f),
            Speed = 20f * Kn,
        };

        var fullEntry = SquadronEntry.FromLoadout(AircraftLoadout.Jh7MaritimeStrikePath, "JH7_Full");
        fullEntry.State = AirframeState.SpottedReady;
        var fullCheck = AirbaseController.EvaluateLaunch(stobar, DeckState.Ready, fullEntry, cvMock, null, defaultRules);

        float trimmedFuel = jh7.MaxInternalFuelFor(stobar, withExternalTanks: true);
        var trimmedEntry = SquadronEntry.FromLoadout(AircraftLoadout.Jh7MaritimeStrikePath, "JH7_Trim", internalFuelOverrideKg: trimmedFuel);
        trimmedEntry.State = AirframeState.SpottedReady;
        var trimmedCheck = AirbaseController.EvaluateLaunch(stobar, DeckState.Ready, trimmedEntry, cvMock, null, defaultRules);

        Check(!fullCheck.Allowed && trimmedCheck.Allowed && trimmedFuel < jh7.InternalFuelKg,
            $"STOBAR rejected full JH-7A+tank ({fullEntry.TotalTakeoffWeightKg:0} kg) and cleared fuel-trimmed ({trimmedEntry.TotalTakeoffWeightKg:0} kg, int fuel {trimmedFuel:0} kg)");
        cvMock.Free();

        // 5. Pure AAR hookup envelope check
        var hookOk = TankerController.EvaluateHookup(new Vector3(0, 850, 0), 180f, new Vector3(250, 860, 0), 185f, 5000f, false, defaultRules);
        var hookFar = TankerController.EvaluateHookup(new Vector3(0, 850, 0), 180f, new Vector3(600, 850, 0), 180f, 5000f, false, defaultRules);
        var hookAlt = TankerController.EvaluateHookup(new Vector3(0, 850, 0), 180f, new Vector3(100, 1400, 0), 180f, 5000f, false, defaultRules);
        var hookBingo = TankerController.EvaluateHookup(new Vector3(0, 850, 0), 180f, new Vector3(100, 850, 0), 180f, 5000f, true, defaultRules);
        Check(hookOk.Eligible && !hookFar.Eligible && !hookAlt.Eligible && !hookBingo.Eligible,
            $"AAR hookup clears within {defaultRules.AarHookupRadiusM:0} m and rejects out-of-radius, alt mismatch, and tanker Bingo");
    }

    // -------------------------------------------------------------------------
    // Part B: Live Flights (x15 time) — Joker -> AAR Top-Off -> Extended Reach -> Tanker Down -> Bingo RTB
    // -------------------------------------------------------------------------
    private static async Task PartB(SceneTree tree)
    {
        GD.Print("--- B: live strike flight, Joker -> AAR top-off -> tanker shot down -> Bingo RTB (x15 time) ---");

        var campRules = new CampaignRules
        {
            Mode = CampaignMode.CompressedOperational,
            CompressedTimeScale = 0.04f, // 25x faster AAR transfer (625 kg/s effective) for brisk x15 test
        };
        CampaignRules.SetOverride(campRules);

        var airRules = (AirWingRules)AirWingRules.Load().Duplicate();
        airRules.EnforceFuelAndDeckOps = true;
        airRules.AarHookupRadiusM = 400f;
        airRules.AarTransferRateKgPerSec = 25f;
        AirWingRules.SetOverride(airRules);

        var world = new Node3D { Name = "AirFuelLiveWorld" };
        tree.Root.AddChild(world);

        // Orbiting tanker along the outbound strike corridor (12 km North of carrier/base at origin)
        var tanker = TankerController.Spawn(
            world,
            side: 0,
            anchorA: new Vector3(-2500f, 0f, -12000f),
            anchorB: new Vector3(2500f, 0f, -12000f),
            offloadFuelKg: 7000f,
            callsign: "TEXACO_1");
        tanker.TankerAircraft.HomePositionOverride = Vector3.Zero;

        // Strike aircraft (JH-7A Maritime Strike without external tanks, starting with 2600 kg so afterburner hits Joker quickly outbound)
        var striker = new NavalWargame.Aircraft.Aircraft
        {
            Name = "JH7_Strike_1",
            Side = 0,
            Callsign = "JH7_Strike_1",
            LoadoutPath = AircraftLoadout.Jh7MaritimeStrikePath,
            InitialInternalFuelKgOverride = 2300f,
            MountExternalTanks = false,
            HomePositionOverride = Vector3.Zero,
            World = world,
            Position = new Vector3(0f, 850f, -2000f),
        };
        world.AddChild(striker);
        striker.SetHeadingImmediate(0f); // North toward target & tanker
        striker.OrderMoveTo(new Vector3(0f, 0f, -95000f));
        striker.AfterburnerOrdered = true;

        bool jokerFired = false;
        bool refuelDone = false;
        bool bingoFiredAfterTankerLoss = false;
        float fuelAtJoker = 0f;
        float fuelAfterAar = 0f;

        striker.JokerReached += _ =>
        {
            if (!jokerFired)
            {
                jokerFired = true;
                fuelAtJoker = striker.Fuel.InternalFuelKg;
                striker.OrderRefuelFrom(tanker);
            }
        };
        striker.RefuelCompleted += (_, _) =>
        {
            refuelDone = true;
            fuelAfterAar = striker.Fuel.InternalFuelKg;
            // Resume outbound strike push to prove extended reach!
            striker.OrderMoveTo(new Vector3(0f, 0f, -95000f));
            striker.AfterburnerOrdered = true;
        };

        await Frames(tree, 2);
        Engine.TimeScale = 15.0;

        // 1. Fly outbound on afterburner -> hit Joker -> hook up with TankerController -> top off InternalFuelKg
        ulong guard = Time.GetTicksMsec() + 35000;
        while (Time.GetTicksMsec() < guard)
        {
            await WaitGame(tree, 0.25);
            if (jokerFired && refuelDone) break;
        }

        Check(jokerFired && fuelAtJoker > 0f,
            $"strike aircraft hit JokerReached outbound ({fuelAtJoker:0} kg remaining) and diverted to orbiting TEXACO_1");
        Check(refuelDone && tanker.HookupCount >= 1 && tanker.TotalOffloadedKg > 2000f && fuelAfterAar >= striker.Fuel.MaxInternalFuelKg - 50f,
            $"hooked up with TankerController, topped off InternalFuelKg ({fuelAtJoker:0}->{fuelAfterAar:0} kg, offloaded {tanker.TotalOffloadedKg:0} kg)");

        // 2. Extend reach outbound past the tanker corridor (> 22 km North of base)
        float maxNorthDist = 0f;
        guard = Time.GetTicksMsec() + 20000;
        while (Time.GetTicksMsec() < guard)
        {
            await WaitGame(tree, 0.25);
            maxNorthDist = Mathf.Max(maxNorthDist, (striker.GlobalPosition with { Y = 0f }).Length());
            if (maxNorthDist >= 22000f) break;
        }
        Check(maxNorthDist >= 22000f && !striker.IsRtbBingo,
            $"topped-off striker extended reach outbound to {maxNorthDist / 1000f:0.0} km north of base");

        // 3. Shoot down the tanker while striker is outbound & at Bingo (relying on the closer tanker) -> immediate Bingo RTB!
        striker.Fuel.InternalFuelKg = striker.Fuel.ComputeBingoFuelKg(maxNorthDist) - 20f;
        striker.OrderRefuelFrom(tanker); // dependent on tanker!
        await Frames(tree, 2);

        // Shoot down tanker (QueueFree removes TankerAircraft & TankerController -> OnAssignedTankerUnavailable triggers Bingo RTB immediately)
        striker.BingoReached += _ => bingoFiredAfterTankerLoss = true;
        tanker.TankerAircraft.QueueFree();
        await Frames(tree, 3);

        Check(striker.AssignedTanker == null && (bingoFiredAfterTankerLoss || striker.Fuel.BingoReachedFlag) && striker.IsRtbBingo,
            $"shooting down tanker immediately forced dependent striker to recompute Bingo and initiate RTB ({striker.MissionStatus}, fuel={striker.Fuel.InternalFuelKg:0} kg)");

        // Verify striker turns back South toward HomeBasePosition (0,0,0)
        float distAtRtb = (striker.GlobalPosition with { Y = 0f }).Length();
        await WaitGame(tree, 25.0);
        float distAfterRtb = (striker.GlobalPosition with { Y = 0f }).Length();
        Check(distAfterRtb < distAtRtb - 1500f,
            $"Bingo RTB turned striker homeward (distance to base {distAtRtb / 1000f:0.0} km -> {distAfterRtb / 1000f:0.0} km)");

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
