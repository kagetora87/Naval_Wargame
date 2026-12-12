using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using NavalWargame.Aircraft;
using NavalWargame.Aircraft.Airbase;
using NavalWargame.Aircraft.Loadouts;
using NavalWargame.Crew;
using NavalWargame.Ships;
using NavalWargame.Ships.Logistics;
using NavalWargame.Ships.Mobility;
using NavalWargame.Weapons;
using NavalWargame.World;
using NavalWargame.World.Campaign;
using NavalWargame.World.Theater;

namespace NavalWargame.Dev.Airwing;

/// <summary>
/// Headless verification for Slice 5 Phase 1 (Unified AirbaseController for Land Airfields +
/// STOBAR/EMALS Carrier Deck Cycles, MTOW Envelopes, WOD, Foul-Deck Lockout, and Turnaround):
///   `godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --airwing-fill`
///   `godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --airbase-selftest`
/// </summary>
public static class AirbaseSelfTest
{
    private const float Kn = MobilitySettings.Knot;
    private const string WarshipMob = "res://ships/mobility/placeholder_warship_mobility.tres";

    private static int _fails;

    private static void Check(bool ok, string what)
    {
        GD.Print($"{(ok ? "  ok  " : "  FAIL")} {what}");
        if (!ok) _fails++;
    }

    public static void Fill(SceneTree tree)
    {
        DirAccess.MakeDirRecursiveAbsolute("res://aircraft");
        DirAccess.MakeDirRecursiveAbsolute("res://aircraft/airbase");

        if (!ResourceLoader.Exists(AirWingRules.Path))
        {
            var r = new AirWingRules { EnforceFuelAndDeckOps = false };
            ResourceSaver.Save(r, AirWingRules.Path);
        }
        else if (ResourceLoader.Load<AirWingRules>(AirWingRules.Path) is { } loadedRules)
        {
            loadedRules.EnforceFuelAndDeckOps = false;
            ResourceSaver.Save(loadedRules, AirWingRules.Path);
        }

        string[] presetPaths =
        {
            AirbaseSettings.LandAirfieldPath,
            AirbaseSettings.StobarCarrierPath,
            AirbaseSettings.EmalsCarrierPath,
        };
        foreach (string p in presetPaths)
        {
            if (!ResourceLoader.Exists(p))
                ResourceSaver.Save(AirbaseSettings.CreatePreset(p), p);
        }

        foreach (var f in Tuning.TuningCatalog.Discover())
        {
            if (f.Path == AirWingRules.Path
                || f.Path == AirbaseSettings.LandAirfieldPath
                || f.Path == AirbaseSettings.StobarCarrierPath
                || f.Path == AirbaseSettings.EmalsCarrierPath)
            {
                GD.Print($"fill {f.Path}: {f.Save()}");
            }
        }

        GameQuit.Request(tree);
    }

    public static async void Run(SceneTree tree)
    {
        _fails = 0;
        var defaultRules = AirWingRules.Load();
        var landSettings = AirbaseSettings.Load(AirbaseSettings.LandAirfieldPath);
        var stobarSettings = AirbaseSettings.Load(AirbaseSettings.StobarCarrierPath);
        var emalsSettings = AirbaseSettings.Load(AirbaseSettings.EmalsCarrierPath);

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
            PartA(defaultRules, landSettings, stobarSettings, emalsSettings, cond);
            await PartB(tree, cond);
            await PartC_PhysicalAirfieldOps(tree, landSettings);

            GD.Print("\n--- Readouts ---");
            GD.Print($"\n[{defaultRules.DisplayName}]\n{defaultRules.Readout()}");
            GD.Print($"\n[{landSettings.DisplayName}]\n{landSettings.Readout()}");
            GD.Print($"\n[{stobarSettings.DisplayName}]\n{stobarSettings.Readout()}");
            GD.Print($"\n[{emalsSettings.DisplayName}]\n{emalsSettings.Readout()}");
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
            TheaterSiteRegistry.Clear();
            Conditions.Use(null);
            Wind.Direction = origWindDir;
            Wind.Speed = origWindSpeed;
            Engine.TimeScale = 1.0;
        }

        GD.Print(_fails == 0 ? "AIRBASE SELFTEST PASS" : $"AIRBASE SELFTEST FAILED ({_fails})");
        GameQuit.Request(tree, _fails == 0 ? 0 : 1);
    }

    // -------------------------------------------------------------------------
    // Part A: Pure Rules (STOBAR vs EMALS MTOW, Foul-Deck, WOD, Runway Damage)
    // -------------------------------------------------------------------------
    private static void PartA(
        AirWingRules defaultRules,
        AirbaseSettings land,
        AirbaseSettings stobar,
        AirbaseSettings emals,
        ConditionsSettings cond)
    {
        GD.Print("--- A: pure airbase & carrier deck rules ---");

        Check(ResourceLoader.Exists(AirWingRules.Path)
              && ResourceLoader.Exists(AirbaseSettings.LandAirfieldPath)
              && ResourceLoader.Exists(AirbaseSettings.StobarCarrierPath)
              && ResourceLoader.Exists(AirbaseSettings.EmalsCarrierPath)
              && !defaultRules.EnforceFuelAndDeckOps,
            $"airwing_rules.tres & 3 airbase presets load with EnforceFuelAndDeckOps={defaultRules.EnforceFuelAndDeckOps} (backward-compatible default)");

        // 1. STOBAR vs EMALS vs Land MTOW envelopes
        var j11Cap = SquadronEntry.CreateJ11Cap("J11_CAP");
        j11Cap.State = AirframeState.SpottedReady;
        var heavyStrike = SquadronEntry.CreateHeavyStrike("STRIKE_1");
        heavyStrike.State = AirframeState.SpottedReady;
        var heavyAew = SquadronEntry.CreateHeavyAew("KJ600_1");
        heavyAew.State = AirframeState.SpottedReady;
        var p8Mpa = SquadronEntry.CreateP8Mpa("P8_1");
        p8Mpa.State = AirframeState.SpottedReady;

        // Provide strong headwind into bow so WOD passes while isolating weight checks
        Wind.Direction = Vector2.Right; // blowing East (from 270° West)
        Wind.Speed = 5.0f;              // 9.72 kn
        var cvHeadwind = new Ship
        {
            Name = "CV_Headwind_Mock",
            HeadingDeg = 270f,
            Rotation = new Vector3(0f, -Mathf.DegToRad(270f), 0f),
            Speed = 20f * Kn, // +20 kn -> ~29.7 kn WOD on bow
        };

        var stobarCap = AirbaseController.EvaluateLaunch(stobar, DeckState.Ready, j11Cap, cvHeadwind, null, defaultRules);
        var stobarStrike = AirbaseController.EvaluateLaunch(stobar, DeckState.Ready, heavyStrike, cvHeadwind, null, defaultRules);
        var stobarAew = AirbaseController.EvaluateLaunch(stobar, DeckState.Ready, heavyAew, cvHeadwind, null, defaultRules);
        var emalsStrike = AirbaseController.EvaluateLaunch(emals, DeckState.Ready, heavyStrike, cvHeadwind, null, defaultRules);
        var emalsAew = AirbaseController.EvaluateLaunch(emals, DeckState.Ready, heavyAew, cvHeadwind, null, defaultRules);
        var emalsP8 = AirbaseController.EvaluateLaunch(emals, DeckState.Ready, p8Mpa, cvHeadwind, null, defaultRules);
        var landP8 = AirbaseController.EvaluateLaunch(land, DeckState.Ready, p8Mpa, null, null, defaultRules);

        Check(stobarCap.Allowed, $"StobarCarrier clears light CAP J-11B ({j11Cap.TotalTakeoffWeightKg:0} <= {stobar.MaxTakeoffWeightKg:0} kg)");
        Check(!stobarStrike.Allowed && !stobarAew.Allowed,
            $"StobarCarrier rejects overweight heavy strike ({heavyStrike.TotalTakeoffWeightKg:0} kg) & fixed-wing AEW ({heavyAew.TotalTakeoffWeightKg:0} kg)");
        Check(emalsStrike.Allowed && emalsAew.Allowed,
            $"CatobarEmalsCarrier accepts full-load strike ({heavyStrike.TotalTakeoffWeightKg:0} kg) & heavy AEW ({heavyAew.TotalTakeoffWeightKg:0} kg)");
        Check(!emalsP8.Allowed && landP8.Allowed,
            $"LandAirfield accepts heavy P-8A ({p8Mpa.TotalTakeoffWeightKg:0} kg) while carrier rejects it");

        // 2. Foul-Deck lockout on carriers vs parallel-taxiway staggering on land airfields
        var carrierDuringRec = AirbaseController.EvaluateLaunch(emals, DeckState.Recovering, j11Cap, cvHeadwind, null, defaultRules);
        var carrierFoul = AirbaseController.EvaluateLaunch(stobar, DeckState.FoulDeck, j11Cap, cvHeadwind, null, defaultRules);
        var landDuringRec = AirbaseController.EvaluateLaunch(land, DeckState.Recovering, p8Mpa, null, null, defaultRules);
        var landFoul = AirbaseController.EvaluateLaunch(land, DeckState.FoulDeck, p8Mpa, null, null, defaultRules);

        Check(!carrierDuringRec.Allowed && !carrierFoul.Allowed,
            $"Carrier launch blocked during Recovering ({carrierDuringRec.Reason}) and FoulDeck ({carrierFoul.Reason})");
        Check(landDuringRec.Allowed && !landFoul.Allowed,
            "LandAirfield with parallel taxiways allows staggered launch during Recovering while blocking FoulDeck");

        // 3. Insufficient WOD blocks carrier launch until ship turns into wind and speeds up
        var cvDownwind = new Ship
        {
            Name = "CV_Downwind_Mock",
            HeadingDeg = 90f,
            Rotation = new Vector3(0f, -Mathf.DegToRad(90f), 0f), // steaming East WITH the wind
            Speed = 15f * Kn,
        };
        var cvStopped = new Ship
        {
            Name = "CV_Stopped_Mock",
            HeadingDeg = 270f,
            Rotation = new Vector3(0f, -Mathf.DegToRad(270f), 0f),
            Speed = 0f, // only 9.72 kn true wind < 25 kn STOBAR & 18 kn EMALS
        };

        var stobarDownwind = AirbaseController.EvaluateLaunch(stobar, DeckState.Ready, j11Cap, cvDownwind, null, defaultRules);
        var stobarStopped = AirbaseController.EvaluateLaunch(stobar, DeckState.Ready, j11Cap, cvStopped, null, defaultRules);
        var emalsStopped = AirbaseController.EvaluateLaunch(emals, DeckState.Ready, heavyStrike, cvStopped, null, defaultRules);

        Check(!stobarDownwind.Allowed && !stobarStopped.Allowed && !emalsStopped.Allowed,
            $"Insufficient/tailwind WOD blocks carrier launches (downwind: {stobarDownwind.Reason}; stopped: {stobarStopped.Reason})");

        // Now turn CV_Downwind into wind (270° West) and speed up to 18 kn -> ~27.7 kn WOD
        cvDownwind.HeadingDeg = 270f;
        cvDownwind.Rotation = new Vector3(0f, -Mathf.DegToRad(270f), 0f);
        cvDownwind.Speed = 18f * Kn;
        var stobarTurned = AirbaseController.EvaluateLaunch(stobar, DeckState.Ready, j11Cap, cvDownwind, null, defaultRules);
        Check(stobarTurned.Allowed && stobarTurned.HeadwindKnots >= stobar.MinWodKnots,
            $"Turning carrier into wind at 18 kn raises WOD to {stobarTurned.HeadwindKnots:0.0} kn and clears launch");

        // Sea State > 6 blocks carrier flight ops while LandAirfield stays open
        cond.SeaState = 7;
        var stobarSs7 = AirbaseController.EvaluateLaunch(stobar, DeckState.Ready, j11Cap, cvHeadwind, null, defaultRules);
        var landSs7 = AirbaseController.EvaluateLaunch(land, DeckState.Ready, p8Mpa, null, null, defaultRules);
        Check(!stobarSs7.Allowed && landSs7.Allowed,
            $"Sea State 7 locks carrier deck ({stobarSs7.Reason}) while LandAirfield remains operational");
        cond.SeaState = 3;

        // 4. Cratering LandAirfield TheaterSite Operational01 < 0.4 halts launches
        var baseSite = new TheaterSite
        {
            Name = "Test_Airbase",
            Kind = TerrainGenerator.SiteKind.Base,
            Side = 0,
            Hp = 2000f,
            MaxHp = 2000f,
            FuelTons = 2000f,
            MaxFuelTons = 2000f,
        };
        var landOk = AirbaseController.EvaluateLaunch(land, DeckState.Ready, p8Mpa, null, baseSite, defaultRules);
        baseSite.SetOperational(0.45f);
        var landDamagedPass = AirbaseController.EvaluateLaunch(land, DeckState.Ready, p8Mpa, null, baseSite, defaultRules);
        baseSite.SetOperational(0.35f);
        var landCratered = AirbaseController.EvaluateLaunch(land, DeckState.Ready, p8Mpa, null, baseSite, defaultRules);
        Check(landOk.Allowed && landDamagedPass.Allowed && !landCratered.Allowed,
            $"LandAirfield launches at Op 1.0 & 0.45 and halts when cratered Op < 0.40 ({landCratered.Reason})");

        // 5. CampaignRules scaling (CompressedOperational vs RealisticTraining) & SpottedSlots capacity
        CampaignRules.SetOverride(new CampaignRules { Mode = CampaignMode.CompressedOperational, CompressedTimeScale = 0.15f });
        float compScale = AirWingRules.EffectiveLogisticsTimeScale;
        CampaignRules.SetOverride(new CampaignRules { Mode = CampaignMode.RealisticTraining, RealisticTimeScale = 1.0f });
        float realScale = AirWingRules.EffectiveLogisticsTimeScale;
        CampaignRules.SetOverride(null);
        Check(Mathf.IsEqualApprox(compScale, 0.15f, 0.001f) && Mathf.IsEqualApprox(realScale, 1.0f, 0.001f),
            $"AirWingRules scales cycle timers by CampaignRules (Compressed x{compScale:0.##} vs Realistic x{realScale:0.##})");

        var spotMock = new AirbaseController { SettingsPath = AirbaseSettings.StobarCarrierPath };
        for (int i = 0; i < stobar.SpottedSlots; i++)
            spotMock.AddAircraft(SquadronEntry.CreateJ11Cap($"Spot_{i + 1}"), spotImmediately: true);
        var hangarExtra = spotMock.AddAircraft(SquadronEntry.CreateJ11Cap("Hangar_Extra"), spotImmediately: false);
        bool blockedFull = !spotMock.SpotAircraft(hangarExtra);
        bool freedAndSpotted = spotMock.StowAircraft(spotMock.Roster[0], immediate: true)
            && spotMock.SpotAircraft(hangarExtra, immediate: true);
        spotMock.Free();
        Check(blockedFull && freedAndSpotted,
            $"SpottedSlots ({stobar.SpottedSlots}) blocks over-spotting until StowAircraft frees a deck spot");

        cvHeadwind.Free();
        cvDownwind.Free();
        cvStopped.Free();
    }

    // -------------------------------------------------------------------------
    // Part B: Live Nodes (x15 time) — Land Airfield + Carrier Deck 2-Ship Cycle
    // -------------------------------------------------------------------------
    private static async Task PartB(SceneTree tree, ConditionsSettings cond)
    {
        GD.Print("--- B: live land airfield + carrier deck 2-ship cycles (x15 time) ---");

        var campRules = new CampaignRules
        {
            Mode = CampaignMode.CompressedOperational,
            CompressedTimeScale = 0.04f, // brisk compressed ops for x15 live verification
            RealisticTimeScale = 1.0f,
        };
        CampaignRules.SetOverride(campRules);

        var airRules = (AirWingRules)AirWingRules.Load().Duplicate();
        airRules.EnforceFuelAndDeckOps = true;
        airRules.RecoveryCaptureRadiusM = 2800f;
        AirWingRules.SetOverride(airRules);

        Wind.Direction = Vector2.Right; // blowing East (from 270° West)
        Wind.Speed = 7.5f;              // ~14.6 kn true wind
        cond.SeaState = 3;

        var world = new Node3D { Name = "AirbaseLiveWorld" };
        tree.Root.AddChild(world);

        // 1. Land Airfield bound to procedural seed-11 TheaterSite ("A base")
        var gen = new TerrainGenerator(11);
        var reg = TheaterSiteRegistry.Build(gen);
        world.AddChild(reg);
        var aBaseSite = reg.Find("A base");
        Check(aBaseSite != null && aBaseSite.FuelTons > 0f && aBaseSite.VlsStocks.Nsm > 0,
            $"procedural seed-11 A base initialized (fuel={aBaseSite?.FuelTons:0} t, NSM={aBaseSite?.VlsStocks.Nsm})");
        if (aBaseSite == null)
        {
            world.QueueFree();
            await Frames(tree, 2);
            return;
        }

        var landAirbase = AirbaseController.CreateLandAirfield(world, aBaseSite, sideOverride: 0);
        var p8_1 = landAirbase.AddAircraft(SquadronEntry.CreateP8Mpa("P8_Alpha_1"), spotImmediately: true);
        var p8_2 = landAirbase.AddAircraft(SquadronEntry.CreateP8Mpa("P8_Alpha_2"), spotImmediately: true);
        var p8_hangar = landAirbase.AddAircraft(SquadronEntry.CreateP8Mpa("P8_Hangar_3"), spotImmediately: false);

        Check(landAirbase.SpotAircraft(p8_hangar) && p8_hangar.State == AirframeState.Elevating,
            $"LandAirfield began elevating hangar airframe ({p8_hangar.State}, timer={p8_hangar.StateTimerSec:0.0} s)");

        bool landLaunchOk = landAirbase.LaunchFlight(new[] { p8_1, p8_2 }, out string landDeny);
        Check(landLaunchOk && landAirbase.DeckState == DeckState.Launching && p8_1.State == AirframeState.Launching,
            $"LandAirfield queued 2-ship P-8A launch ({landDeny})");

        // 2. Carrier Deck (STOBAR) initially steaming downwind (denied), then turned into wind
        var carrier = new Ship
        {
            Name = "CV_17_Shandong",
            Side = 0,
            Length = 305f,
            Beam = 75f,
            Draft = 10f,
            HeadingDeg = 90f,
            Rotation = new Vector3(0f, -Mathf.DegToRad(90f), 0f), // steaming East downwind initially
            Speed = 15f * Kn,
            TargetSpeed = 15f * Kn,
            MobilityPath = WarshipMob,
            Position = new Vector3(12000f, 0f, 12000f),
        };
        world.AddChild(carrier);
        var carrierAirbase = AirbaseController.CreateCarrier(carrier, AirbaseKind.StobarCarrier, world: world);
        await Frames(tree, 3);

        var j11_1 = carrierAirbase.AddAircraft(SquadronEntry.CreateJ11Cap("J11_RedFox_1"), spotImmediately: true);
        var j11_2 = carrierAirbase.AddAircraft(SquadronEntry.CreateJ11Cap("J11_RedFox_2"), spotImmediately: true);
        var j11_spare = carrierAirbase.AddAircraft(SquadronEntry.CreateJ11Cap("J11_Spare_3"), spotImmediately: true);

        var badWod = carrierAirbase.CanLaunch(j11_1);
        Check(!badWod.Allowed, $"Carrier steaming downwind blocked launch ({badWod.Reason})");

        // Turn carrier into the wind (270° West) at 18 kn -> ~32.6 kn WOD on bow
        carrier.Rotation = new Vector3(0f, -Mathf.DegToRad(270f), 0f);
        carrier.HeadingDeg = 270f;
        carrier.OrderHeading(270f);
        carrier.Speed = 18f * Kn;
        carrier.OrderSpeedKnots(18f);
        await Frames(tree, 2);

        bool cvLaunchOk = carrierAirbase.LaunchFlight(new[] { j11_1, j11_2 }, out string cvDeny);
        Check(cvLaunchOk && carrierAirbase.DeckState == DeckState.Launching,
            $"Carrier turned into wind ({carrierAirbase.EvaluateCarrierWod().HeadwindKnots:0.0} kn WOD) and started 2-ship J-11B launch ({cvDeny})");

        // Run simulation at x15 speed
        Engine.TimeScale = 15.0;

        // Wait for both 2-ship flights (P-8A and J-11B) to lift off and fly outbound (~4 s game time)
        ulong guard = Time.GetTicksMsec() + 30000;
        while (Time.GetTicksMsec() < guard)
        {
            await WaitGame(tree, 0.5);
            if (p8_1.State == AirframeState.Airborne && p8_2.State == AirframeState.Airborne
                && j11_1.State == AirframeState.Airborne && j11_2.State == AirframeState.Airborne
                && p8_hangar.State == AirframeState.SpottedReady)
                break;
        }
        Check(p8_1.State == AirframeState.Airborne && p8_2.State == AirframeState.Airborne
              && p8_1.LiveAircraft != null && p8_2.LiveAircraft != null
              && p8_hangar.State == AirframeState.SpottedReady,
            $"LandAirfield launched 2-ship P-8A flight and finished elevating P8_Hangar_3 to SpottedReady");
        Check(j11_1.State == AirframeState.Airborne && j11_2.State == AirframeState.Airborne
              && j11_1.LiveAircraft != null && j11_2.LiveAircraft != null,
            $"Carrier launched 2-ship J-11B flight (spots free={carrierAirbase.FreeSpottedSlots}/{carrierAirbase.Settings.SpottedSlots})");

        // Fly outbound until at least one aircraft per flight exceeds RecoveryCaptureRadiusM (2.8 km), proving live RTB transit
        ulong outboundGuard = Time.GetTicksMsec() + 20000;
        float p8MaxDist = 0f, j11MaxDist = 0f;
        while (Time.GetTicksMsec() < outboundGuard)
        {
            await WaitGame(tree, 0.5);
            if (p8_1.LiveAircraft != null)
                p8MaxDist = Mathf.Max(p8MaxDist, (p8_1.LiveAircraft.GlobalPosition with { Y = 0f }).DistanceTo(landAirbase.GlobalPosition with { Y = 0f }));
            if (j11_1.LiveAircraft != null)
                j11MaxDist = Mathf.Max(j11MaxDist, (j11_1.LiveAircraft.GlobalPosition with { Y = 0f }).DistanceTo(carrierAirbase.GlobalPosition with { Y = 0f }));
            if (p8MaxDist >= airRules.RecoveryCaptureRadiusM + 400f && j11MaxDist >= airRules.RecoveryCaptureRadiusM + 400f)
                break;
        }
        Check(p8MaxDist > airRules.RecoveryCaptureRadiusM && j11MaxDist > airRules.RecoveryCaptureRadiusM,
            $"Launched flights transited past recovery capture radius (P-8A {p8MaxDist:0} m, J-11B {j11MaxDist:0} m)");

        float baseFuelBefore = aBaseSite.FuelTons;
        int baseNsmBefore = aBaseSite.VlsStocks.Nsm;
        float cvFuelBefore = carrierAirbase.AviationFuelTons;
        int cvOrdBefore = carrierAirbase.AviationOrdnance;

        landAirbase.OrderRecoverFlight(new[] { p8_1, p8_2 });
        carrierAirbase.OrderRecoverFlight(new[] { j11_1, j11_2 });

        bool sawCarrierLockout = false;
        bool sawLandTurning = false;
        bool sawCarrierTurning = false;
        float observedLandTurnTimer = 0f;
        float observedCvTurnTimer = 0f;

        guard = Time.GetTicksMsec() + 45000;
        while (Time.GetTicksMsec() < guard)
        {
            await WaitGame(tree, 0.25);

            if (carrierAirbase.DeckState is DeckState.Recovering or DeckState.FoulDeck)
            {
                if (!carrierAirbase.CanLaunch(j11_spare).Allowed)
                    sawCarrierLockout = true;
            }
            if (p8_1.State == AirframeState.TurningAround || p8_2.State == AirframeState.TurningAround)
            {
                sawLandTurning = true;
                observedLandTurnTimer = Mathf.Max(observedLandTurnTimer, Mathf.Max(p8_1.StateTimerSec, p8_2.StateTimerSec));
            }
            if (j11_1.State == AirframeState.TurningAround || j11_2.State == AirframeState.TurningAround)
            {
                sawCarrierTurning = true;
                observedCvTurnTimer = Mathf.Max(observedCvTurnTimer, Mathf.Max(j11_1.StateTimerSec, j11_2.StateTimerSec));
            }

            if (p8_1.State == AirframeState.SpottedReady && p8_2.State == AirframeState.SpottedReady
                && j11_1.State == AirframeState.SpottedReady && j11_2.State == AirframeState.SpottedReady
                && carrierAirbase.DeckState == DeckState.Ready)
                break;
        }

        Check(sawCarrierLockout,
            "Carrier enforced Foul-Deck lockout on spare J-11B while recovering flight / clearing wires");
        Check(sawLandTurning && observedLandTurnTimer > 1f
              && p8_1.State == AirframeState.SpottedReady && p8_2.State == AirframeState.SpottedReady,
            $"LandAirfield recovered 2-ship P-8A, ran turnaround (~{observedLandTurnTimer:0.0} s scaled), and returned both to SpottedReady");
        Check(sawCarrierTurning && observedCvTurnTimer > 1f
              && j11_1.State == AirframeState.SpottedReady && j11_2.State == AirframeState.SpottedReady,
            $"Carrier recovered 2-ship J-11B, ran turnaround (~{observedCvTurnTimer:0.0} s scaled), and returned both to SpottedReady");
        Check(aBaseSite.FuelTons < baseFuelBefore && aBaseSite.VlsStocks.Nsm < baseNsmBefore,
            $"LandAirfield turnaround consumed site fuel ({baseFuelBefore:0.0}->{aBaseSite.FuelTons:0.0} t) & VlsStocks.Nsm ({baseNsmBefore}->{aBaseSite.VlsStocks.Nsm})");
        Check(carrierAirbase.AviationFuelTons < cvFuelBefore && carrierAirbase.AviationOrdnance < cvOrdBefore,
            $"Carrier turnaround consumed bunker fuel ({cvFuelBefore:0.0}->{carrierAirbase.AviationFuelTons:0.0} t) & ordnance ({cvOrdBefore}->{carrierAirbase.AviationOrdnance})");

        // Blast A base below 0.40 Operational01 -> verify live runway cratering locks launches
        Blasts.Report(null, aBaseSite.WorldPos, 6.0f);
        Check(aBaseSite.Operational01 < 0.40f
              && landAirbase.DeckState == DeckState.Damaged
              && !landAirbase.CanLaunch(p8_1).Allowed,
            $"Live blast cratered A base (Op={aBaseSite.Operational01:0.00}) -> DeckState={landAirbase.DeckState}, launch halted");

        Engine.TimeScale = 1.0;
        world.QueueFree();
        await Frames(tree, 2);
    }

    private static async Task PartC_PhysicalAirfieldOps(SceneTree tree, AirbaseSettings landSettings)
    {
        GD.Print("\n--- Part C: Physical Red Airfield (Runway Length, Hangar/Tarmac, Takeoff/Climb, Overhead Break & Crew) ---");

        // 1. Runway length rules per aircraft class
        var j11 = SquadronEntry.FromLoadout(AircraftLoadout.J11BarcapPath, "Red J-11 #1");
        var jh7 = SquadronEntry.FromLoadout(AircraftLoadout.Jh7MaritimeStrikePath, "Red JH-7 #1");
        var h6 = SquadronEntry.FromLoadout(AircraftLoadout.H6kYj12StrikePath, "Red H-6K #1");
        j11.State = jh7.State = h6.State = AirframeState.SpottedReady;

        Check(!AirbaseController.EvaluateLaunch(landSettings, DeckState.Ready, j11, null, null, runwayLengthM: 480f).Allowed,
            $"480 m runway denies J-11B (requires {j11.MinRunwayLengthM:0} m)");
        Check(AirbaseController.EvaluateLaunch(landSettings, DeckState.Ready, j11, null, null, runwayLengthM: 720f).Allowed,
            $"720 m runway clears J-11B ({j11.MinRunwayLengthM:0} m)");
        Check(!AirbaseController.EvaluateLaunch(landSettings, DeckState.Ready, jh7, null, null, runwayLengthM: 720f).Allowed,
            $"720 m runway denies JH-7A (requires {jh7.MinRunwayLengthM:0} m)");
        Check(!AirbaseController.EvaluateLaunch(landSettings, DeckState.Ready, h6, null, null, runwayLengthM: 780f).Allowed,
            $"780 m runway denies H-6K (requires {h6.MinRunwayLengthM:0} m)");
        Check(AirbaseController.EvaluateLaunch(landSettings, DeckState.Ready, h6, null, null, runwayLengthM: 960f).Allowed,
            $"960 m runway clears H-6K ({h6.MinRunwayLengthM:0} m)");

        // 2. Physical Red Airfield (960 m) with J-11B & JH-7A in hangars, H-6K on outdoor bomber tarmac, and AirfieldCrew
        var world = new Node3D { Name = "PhysicalAirfieldTestWorld" };
        tree.Root.AddChild(world);

        var redSite = new TheaterSite
        {
            Name = "Red_Main_Airfield",
            Kind = TerrainGenerator.SiteKind.Base,
            Side = 1,
            Pos = new Vector2(0f, 0f),
            HeightY = 12f,
            MaxHp = 100f,
            Hp = 100f,
            MaxFuelTons = 4000f,
            FuelTons = 4000f,
        };
        var geom = AirfieldGeometry.CreateFromRunway(
            id: "test_red_rwy_960",
            name: "Red Main Airfield",
            side: 1,
            runwayStart: new Vector3(-480f, 12f, 0f),
            runwayEnd: new Vector3(480f, 12f, 0f),
            deckY: 12f,
            apronSideHint: new Vector3(0f, 0f, 1f));
        geom.HostSite = redSite;

        var ab = AirbaseController.CreateLandAirfield(world, redSite, sideOverride: 1, runwayHeadingDeg: geom.RunwayHeadingDeg);
        ab.World = world;
        ab.AttachGeometry(geom);

        var eJ11 = ab.AddAircraft(SquadronEntry.FromLoadout(AircraftLoadout.J11BarcapPath, "Red J-11 #1"), spotImmediately: false);
        var eJh7 = ab.AddAircraft(SquadronEntry.FromLoadout(AircraftLoadout.Jh7MaritimeStrikePath, "Red JH-7 #1"), spotImmediately: false);
        var eH6 = ab.AddAircraft(SquadronEntry.FromLoadout(AircraftLoadout.H6kYj12StrikePath, "Red H-6K #1"), spotImmediately: false);

        var crew = new AirfieldCrew { Airbase = ab, Geometry = geom, CrewCount = 8, AllowHeadlessSpawn = true };
        world.AddChild(crew);
        await Frames(tree, 2);

        Check(eJ11.LiveAircraft?.AirfieldOps?.Phase == AirfieldFlightPhase.StowedInHangar
              && eJh7.LiveAircraft?.AirfieldOps?.Phase == AirfieldFlightPhase.StowedInHangar,
            "J-11B and JH-7A start physically stowed in hangars");
        Check(eH6.LiveAircraft?.AirfieldOps?.Phase == AirfieldFlightPhase.ParkedOnTarmac,
            "H-6K bomber starts parked outdoors on bomber tarmac row");
        Check(crew.Figures.Count == 8, $"AirfieldCrew spawned {crew.Figures.Count} ground crew figures");

        // 3. Step physical takeoff, climb, overhead break landing & crew safety for J-11B
        ab.SpotAircraft(eJ11, immediate: false);
        var seenPhases = new HashSet<AirfieldFlightPhase>();
        bool sawSignalman = false;
        bool crewRunOver = false;
        bool orderedLaunch = false;
        bool orderedRecover = false;
        float maxClimbAlt = 0f;

        const float simDt = 0.05f;
        for (int step = 0; step < 8000; step++)
        {
            var ac = eJ11.LiveAircraft;
            var ops = ac.AirfieldOps;
            seenPhases.Add(ops.Phase);
            maxClimbAlt = Mathf.Max(maxClimbAlt, ac.GlobalPosition.Y);

            ab._Process(simDt);
            ac._Process(simDt);
            crew._Process(simDt);
            seenPhases.Add(ops.Phase);

            foreach (var f in crew.Figures)
            {
                if (f.IsSignaling) sawSignalman = true;
                if (ops.IsOnGround && ac.Speed > 1f)
                {
                    Vector3 rel = (f.GlobalPosition - ac.GlobalPosition) with { Y = 0f };
                    float along = MathF.Abs(rel.Dot(ac.Forward));
                    float across = MathF.Abs(rel.Dot(new Vector3(-ac.Forward.Z, 0f, ac.Forward.X)));
                    if (along < ops.HalfLengthM * 0.8f && across < ops.HalfWingspanM * 0.8f)
                        crewRunOver = true;
                }
            }

            if (!orderedLaunch && eJ11.State == AirframeState.SpottedReady)
            {
                orderedLaunch = ab.Launch(eJ11, out _);
            }
            if (!orderedRecover && ops.Phase == AirfieldFlightPhase.Airborne)
            {
                orderedRecover = ab.OrderRecover(eJ11);
            }
            if (orderedRecover && ops.Phase == AirfieldFlightPhase.StowedInHangar && eJ11.State == AirframeState.InHangar)
                break;
        }

        Check(seenPhases.Contains(AirfieldFlightPhase.TaxiToReady) && seenPhases.Contains(AirfieldFlightPhase.ReadyHoldShort),
            "J-11B physically rolled out of hangar and taxied to ready hold-short");
        Check(seenPhases.Contains(AirfieldFlightPhase.SpoolUp) && seenPhases.Contains(AirfieldFlightPhase.TakeoffRoll)
              && seenPhases.Contains(AirfieldFlightPhase.RotationAndLiftoff) && seenPhases.Contains(AirfieldFlightPhase.InitialClimb),
            $"J-11B completed spool-up, takeoff roll, rotation/liftoff, and gradual climb (peak alt {maxClimbAlt:0} m)");
        Check(seenPhases.Contains(AirfieldFlightPhase.ApproachInitial) && seenPhases.Contains(AirfieldFlightPhase.OverheadBreak)
              && seenPhases.Contains(AirfieldFlightPhase.PatternDownwind) && seenPhases.Contains(AirfieldFlightPhase.FinalApproach)
              && seenPhases.Contains(AirfieldFlightPhase.FlareAndTouchdown) && seenPhases.Contains(AirfieldFlightPhase.LandingRollout)
              && eJ11.LiveAircraft.AirfieldOps.Phase == AirfieldFlightPhase.StowedInHangar,
            $"J-11B flew overhead break -> downwind -> base/final -> flare/touchdown -> rollout -> taxied back to hangar (final={eJ11.LiveAircraft.AirfieldOps.Phase})");
        Check(sawSignalman, "Airfield ground crew marshaled moving aircraft as signalmen");
        Check(!crewRunOver, "No ground crew figure was run over by moving aircraft");

        // 4. Verify H-6K bomber takeoff + standard wide traffic pattern landing back to tarmac row
        ab.SpotAircraft(eH6, immediate: true);
        bool h6Launched = ab.Launch(eH6, out _);
        var h6Phases = new HashSet<AirfieldFlightPhase>();
        bool h6Recovered = false;
        for (int step = 0; step < 6000; step++)
        {
            var ac = eH6.LiveAircraft;
            var ops = ac.AirfieldOps;
            h6Phases.Add(ops.Phase);
            ab._Process(simDt);
            ac._Process(simDt);
            if (!h6Recovered && ops.Phase == AirfieldFlightPhase.Airborne)
                h6Recovered = ab.OrderRecover(eH6);
            if (h6Recovered && ops.Phase == AirfieldFlightPhase.ParkedOnTarmac && eH6.State == AirframeState.InHangar)
                break;
        }
        Check(h6Launched && h6Phases.Contains(AirfieldFlightPhase.TakeoffRoll) && h6Phases.Contains(AirfieldFlightPhase.PatternDownwind)
              && h6Phases.Contains(AirfieldFlightPhase.FinalApproach) && h6Phases.Contains(AirfieldFlightPhase.FlareAndTouchdown)
              && !h6Phases.Contains(AirfieldFlightPhase.OverheadBreak)
              && eH6.LiveAircraft.AirfieldOps.Phase == AirfieldFlightPhase.ParkedOnTarmac,
            "H-6K launched from 960 m runway, flew wide standard traffic pattern (no fighter break), landed, and returned to tarmac row");

        // 5. Lifecycle guard: simulate Main Menu -> ClearSandboxForScenario(false) wiping AirbaseController + Aircraft,
        //    then verify re-registering/re-attaching AirfieldGeometry restores clickable runway + live parked aircraft
        ab.QueueFree();
        foreach (var ac in Aircraft.Aircraft.All.ToArray())
            if (ac != null && GodotObject.IsInstanceValid(ac) && ac.HomeAirbase == ab) ac.QueueFree();
        await Frames(tree, 2);
        Check(AirfieldGeometry.FindContainingRunway(new Vector2(0f, 0f)) == null,
            "Lifecycle check: freeing AirbaseController unregisters stale AirfieldGeometry");

        var abRestored = AirbaseController.CreateLandAirfield(world, redSite, sideOverride: 1, runwayHeadingDeg: geom.RunwayHeadingDeg);
        abRestored.World = world;
        abRestored.AttachGeometry(geom);
        var eRestoredH6 = abRestored.AddAircraft(SquadronEntry.FromLoadout(AircraftLoadout.H6kYj12StrikePath, "Red H-6K Restored"), spotImmediately: false);
        await Frames(tree, 1);
        Check(AirfieldGeometry.FindContainingRunway(new Vector2(0f, 0f)) == geom
              && eRestoredH6.LiveAircraft != null && GodotObject.IsInstanceValid(eRestoredH6.LiveAircraft)
              && eRestoredH6.LiveAircraft.AirfieldOps?.Phase == AirfieldFlightPhase.ParkedOnTarmac,
            "Lifecycle restore: re-attaching AirfieldGeometry after sandbox clear restores clickable runway & parked H-6K");

        // 6. Max hangar-to-runway taxi distance & hangar runway rebinding
        var geomB = AirfieldGeometry.CreateFromRunway("test_rwy_b", "Runway Bravo", 1, new Vector3(-480f, 12f, 260f), new Vector3(480f, 12f, 260f), 12f);
        var abB = AirbaseController.CreateLandAirfield(world, null, sideOverride: 1, runwayHeadingDeg: geomB.RunwayHeadingDeg);
        abB.World = world;
        abB.AttachGeometry(geomB);

        var geomFar = AirfieldGeometry.CreateFromRunway("test_rwy_far", "Runway Far", 1, new Vector3(-480f, 12f, 950f), new Vector3(480f, 12f, 950f), 12f);
        AirfieldGeometry.Register(geomFar);

        var rebindSlot = new AirfieldParkingSlot
        {
            Index = geom.HangarSlots.Count,
            IsOutdoorTarmac = false,
            Label = "Hangar Rebind Test",
            ParkedPos = new Vector3(0f, 12f, 120f),
            ApronExitPos = new Vector3(0f, 12f, 95f),
            FacingHeadingDeg = 0f,
            HangarBuildingId = "hangar_test_1",
        };
        geom.HangarSlots.Add(rebindSlot);

        bool farBlocked = !AirfieldGeometry.RebindHangarToRunway("hangar_test_1", rebindSlot.ParkedPos, geomFar, 450f, out string farMsg);
        Check(farBlocked && farMsg.Contains("too far", StringComparison.OrdinalIgnoreCase),
            $"Max taxi distance blocks rebinding hangar to 830 m away runway ({farMsg})");

        bool rebindOk = AirfieldGeometry.RebindHangarToRunway("hangar_test_1", rebindSlot.ParkedPos, geomB, 450f, out string rebindMsg);
        Check(rebindOk && AirfieldGeometry.FindBoundRunwayForHangar("hangar_test_1", rebindSlot.ParkedPos) == geomB,
            $"Hangar dynamically rebound from Runway A to Runway Bravo within 450 m ({rebindMsg})");

        // Verify SpotAircraft denies a slot placed beyond MaxHangarToRunwayDistanceM
        var farSlot = new AirfieldParkingSlot
        {
            Index = geomB.HangarSlots.Count,
            IsOutdoorTarmac = false,
            Label = "Too Far Bay",
            ParkedPos = new Vector3(0f, 12f, 920f),
            ApronExitPos = new Vector3(0f, 12f, 890f),
            FacingHeadingDeg = 0f,
            AssignedEntryId = "far_jet",
        };
        geomB.HangarSlots.Add(farSlot);
        var eFar = abB.AddAircraft(SquadronEntry.FromLoadout(AircraftLoadout.J11BarcapPath, "Far Jet", id: "far_jet"), spotImmediately: false);
        Check(!abB.CanSpot(eFar, out string spotFarReason) && spotFarReason.Contains("too far", StringComparison.OrdinalIgnoreCase),
            $"CanSpot enforces MaxHangarToRunwayDistanceM ({spotFarReason})");

        // 7. Verify Aircraft.ShootDown triggers midair destruction, falling state, and marks entry Lost on home airbase
        var shootEntry = abRestored.AddAircraft(SquadronEntry.FromLoadout(AircraftLoadout.J11BarcapPath, "Red J-11 Target"), spotImmediately: true);
        var shootAc = shootEntry.LiveAircraft;
        shootAc.GlobalPosition = new Vector3(0f, 350f, 0f);
        shootAc.ShootDown(shootAc.GlobalPosition);
        Check(shootAc.IsDestroyed && shootAc.IsFalling && shootEntry.State == AirframeState.Lost,
            "Aircraft.ShootDown triggers midair destruction, burning dive, and marks SquadronEntry Lost");

        // 8. Verify CWC _W (AMDC) Area Air Defense Winchester failover & exhaustion alert + auto-assign
        Weapons.Doctrine.WarfareCommanderState.ClearAll();
        var ddg1 = new Ships.Ship { Name = "DDG-1", Side = 0 };
        var ddg2 = new Ships.Ship { Name = "DDG-2", Side = 0 };
        var ddg3 = new Ships.Ship { Name = "DDG-3", Side = 0 };
        world.AddChild(ddg1); world.AddChild(ddg2); world.AddChild(ddg3);
        var vls1 = new Weapons.Sm6.Sm6VlsLauncher { Ship = ddg1, World = world, CellCount = 8 };
        var vls2 = new Weapons.Sm6.Sm6VlsLauncher { Ship = ddg2, World = world, CellCount = 8 };
        var vls3 = new Weapons.Sm6.Sm6VlsLauncher { Ship = ddg3, World = world, CellCount = 16 };
        ddg1.AddChild(vls1); ddg2.AddChild(vls2); ddg3.AddChild(vls3);
        await Frames(tree, 2);

        var cwc = Weapons.Doctrine.WarfareCommanderState.ForSide(0);
        cwc.SetAadPrimary(ddg1);
        cwc.SetAadSecondary(ddg2);
        Check(cwc.ResolveActiveAadShooter(out bool ex0) == ddg1 && !ex0 && !cwc.AadExhaustedAlertActive,
            "_W AMDC: Primary AAD ship holds exclusive firing authority while armed");
        vls1.DestroyAllCells();
        Check(cwc.ResolveActiveAadShooter(out bool ex1) == ddg2 && !ex1 && !cwc.AadExhaustedAlertActive,
            "_W AMDC: Secondary AAD automatically takes over when Primary goes Winchester");
        vls2.DestroyAllCells();
        Check(cwc.ResolveActiveAadShooter(out bool ex2) == null && ex2 && cwc.AadExhaustedAlertActive,
            "_W AMDC: Exhausting both Primary & Secondary triggers AMDC Winchester warning alert");
        string autoMsg = cwc.AutoAssignBestAadShips();
        Check(cwc.AadPrimary == ddg3 && !cwc.AadExhaustedAlertActive && autoMsg.Contains("DDG-3"),
            $"_W AMDC: Auto-assign selects best armed ship ({autoMsg})");

        // 9. Verify _Z (SCC) SAG designation & SCAR mission zone assignment
        var sag = cwc.DesignateSag(new[] { ddg1, ddg2 }, "SAG Alpha");
        Check(sag != null && cwc.SagGroup == sag && sag.Stations.Count == 2,
            "_Z SCC: DesignateSag forms named SAG with selected surface ships");
        cwc.SetScarZone(new Vector3(5000f, 0f, -5000f), new Vector3(15000f, 0f, 5000f));
        Check(cwc.ScarZone.HasValue && cwc.IsPointInScarZone(new Vector3(10000f, 0f, 0f)) && !cwc.IsPointInScarZone(new Vector3(0f, 0f, 0f)),
            "_Z SCC: SCAR mission zone bounds & containment check");
        Check(Weapons.Doctrine.WarfareCommanderState.RecommendedAsuwSalvoSize(new Sensors.Radar.RadarTrack { Size = Sensors.Radar.TrackSize.Small }) == 1
              && Weapons.Doctrine.WarfareCommanderState.RecommendedAsuwSalvoSize(new Sensors.Radar.RadarTrack { Size = Sensors.Radar.TrackSize.Medium }) == 2
              && Weapons.Doctrine.WarfareCommanderState.RecommendedAsuwSalvoSize(new Sensors.Radar.RadarTrack { Size = Sensors.Radar.TrackSize.Large }) == 4,
            "_Z SCC: ASuW salvo table scales by target size (Small=1, Medium=2, Large=4)");
        ddg1.GlobalPosition = Vector3.Zero;
        ddg2.GlobalPosition = new Vector3(0f, 0f, -10000f); // Friendly directly between shooter and target
        var dogleg = cwc.PlanSafeAntiShipWaypoints(ddg1, new Vector3(0f, 0f, -25000f));
        Check(dogleg.Count == 1 && Mathf.Abs(dogleg[0].X) >= 3500f,
            $"_Z SCC: Auto-ASuW programs safe dogleg waypoint around friendly ship ({dogleg.Count} wp, offset={Mathf.Abs(dogleg.Count > 0 ? dogleg[0].X : 0f):0} m)");
        float min850 = Aircraft.Aircraft.ComputeMinAirLaunchRangeM(850f, 190f, Weapons.NsmSettings.Default);
        float min3000 = Aircraft.Aircraft.ComputeMinAirLaunchRangeM(3000f, 190f, Weapons.NsmSettings.Default);
        Check(min850 > 3704f && min3000 > min850 + 3000f,
            $"SCAR air-launch min-range physics rejects 2 NM shot (850m->{min850 / 1852f:0.0} NM, 3000m->{min3000 / 1852f:0.0} NM)");

        // 10. Verify radar-horizon SAM danger radius, BDA auto-fire hold, and CWC ALR override
        var redLcs = new Ships.Ship { Name = "Red LCS", Side = 1 };
        world.AddChild(redLcs);
        var redEcho = new Sensors.Radar.RadarEcho { Body = redLcs, Side = 1 };
        var redTr = new Sensors.Radar.RadarTrack
        {
            Side = 0, Number = 99, Echo = redEcho, State = Sensors.Radar.TrackState.Firm,
            Category = Sensors.Radar.TrackCategory.Surface, Size = Sensors.Radar.TrackSize.Large,
            Disposition = Sensors.Radar.TrackDisposition.Hostile, VisuallySighted = true,
        };
        float samLow = cwc.EstimateWarshipSamDangerRadiusM(redTr, 30f);
        float samHigh = cwc.EstimateWarshipSamDangerRadiusM(redTr, 5000f);
        Check(samLow > 10000f && samHigh > samLow + 50000f,
            $"SAM danger radius scales with radar horizon (30m->{samLow / 1852f:0.0} NM, 5000m->{samHigh / 1852f:0.0} NM)");
        cwc.AsuwWeaponsPolicy = Weapons.Doctrine.RoeState.WeaponsFree;
        Check(cwc.CanAutoEngageSurfaceTrack(redTr), "BDA: Undamaged visually-sighted hostile warship remains engageable");
        redLcs.Sunk = true;
        var bdaAfter = Weapons.Doctrine.BdaTracker.Evaluate(0, redTr);
        Check(!bdaAfter.IsStillThreat && !cwc.CanAutoEngageSurfaceTrack(redTr) && cwc.EstimateWarshipSamDangerRadiusM(redTr, 850f) == 0f,
            $"BDA: Confirmed {bdaAfter.Detail} halts auto-ASuW fire & clears SAM danger ring");

        // 11. Verify custom Task Force Callsign Prefix & {X}Q (IWC) fleet EMCON command
        Weapons.Doctrine.WarfareCommanderState.PlayerCallsignPrefix = "R";
        Check(cwc.Callsign('B') == "RB" && cwc.Callsign('W') == "RW" && cwc.Callsign('Z') == "RZ" && cwc.Callsign('Q') == "RQ",
            "CWC Callsign Prefix dynamically formats RB / RW / RZ / RQ");
        int emconUpdated = cwc.ApplyFleetEmcon(Sensors.Emcon.EmconState.Alpha);
        Check(emconUpdated >= 3 && Sensors.Emcon.EmconController.Find(ddg1)?.State == Sensors.Emcon.EmconState.Alpha,
            $"{cwc.Callsign('Q')} IWC: Fleet EMCON Alpha applied to {emconUpdated} friendly units");
        Check(!vls3.HasRadarOrCecCueForEngagement(),
            "EMCON Alpha silences SM-6 radar/CEC cueing (cannot fire while dark)");
        cwc.ApplyFleetEmcon(Sensors.Emcon.EmconState.Delta);
        Check(vls3.HasRadarOrCecCueForEngagement(),
            "EMCON Delta restores SM-6 radar/CEC cueing");

        // 12. Verify {X}P (STWC) hardness salvo table & Master Target List strike authorization gate
        var testAirfield = new World.Theater.TheaterSite { Name = "Red Airfield North", Kind = World.TerrainGenerator.SiteKind.Base, Side = 1, Hp = 100f, MaxHp = 100f };
        Check(Weapons.Doctrine.WarfareCommanderState.RecommendedStrikeSalvoSize(World.TerrainGenerator.SiteKind.Base) == 4
              && Weapons.Doctrine.WarfareCommanderState.RecommendedStrikeSalvoSize(World.TerrainGenerator.SiteKind.Radar) == 2,
            $"{cwc.Callsign('P')} STWC: Hardness salvo table scales by target kind (Base/Airfield=4, Radar=2)");
        cwc.StrikePolicy = Weapons.Doctrine.StrikeReleasePolicy.AuthorizedOnly;
        string deniedMsg = cwc.ExecuteTlamStrike(testAirfield);
        Check(deniedMsg.Contains("not authorized", StringComparison.OrdinalIgnoreCase),
            $"{cwc.Callsign('P')} STWC: AuthorizedOnly blocks unapproved target ({deniedMsg})");

        // 13. Verify Maritime Strike Tomahawk (MST) vertical VLS launch pitches over cleanly and cruises at ~40 m without ocean impact
        var tlamSet = ResourceLoader.Load<Weapons.NsmSettings>("res://weapons/tomahawk_settings.tres");
        var mst = Weapons.Missile.Create(new Transform3D(Basis.LookingAt(Vector3.Up, Vector3.Forward), new Vector3(0f, 3f, 0f)));
        mst.Name = "MST_SelfTest";
        mst.Settings = tlamSet;
        mst.LauncherShip = ddg1;
        mst.LaunchSide = 0;
        mst.BolDirection = Vector3.Forward;
        mst.BolEnableDistance = 12000f;
        mst.Waypoints.Add(new Vector3(0f, 0f, -45000f));
        world.AddChild(mst);
        float mstMinPostBoostY = float.MaxValue;
        float mstPeakY = 0f;
        for (int f = 0; f < 30; f++)
        {
            await WaitGame(tree, 0.5);
            if (!GodotObject.IsInstanceValid(mst) || mst.IsQueuedForDeletion()) break;
            if (mst.Phase != "tube")
            {
                mstPeakY = Mathf.Max(mstPeakY, mst.GlobalPosition.Y);
                if (f >= 5) mstMinPostBoostY = Mathf.Min(mstMinPostBoostY, mst.GlobalPosition.Y);
            }
        }
        bool mstAlive = GodotObject.IsInstanceValid(mst) && !mst.IsQueuedForDeletion();
        float mstFinalY = mstAlive ? mst.GlobalPosition.Y : -1f;
        Check(mstAlive && mstMinPostBoostY >= 28f && mstFinalY >= 32f && mstFinalY <= 52f,
            $"MST vertical VLS launch survives pitch-over & settles cleanly to ~40 m cruise (peak={mstPeakY:0} m, post-boost min={mstMinPostBoostY:0} m, cruise={mstFinalY:0} m)");
        if (GodotObject.IsInstanceValid(mst)) mst.QueueFree();

        // 14. Verify per-hull illuminators (DDG-51=3, Type 054B=4, LHA-6=2), SARH seeker profiles, EMCON illum gate, and LHA-6 suite
        var ffg545 = new Ships.Ship { Name = "FFG-545_Test", Side = 1, ModelPath = "res://assets/ships/type054b/type054b.gltf" };
        var lha6 = new Ships.Ship { Name = "LHA-6_Test", Side = 0, ModelPath = "res://assets/ships/lha/lha.gltf", HullClassPath = Ships.LhaWeaponSuite.HullClassPath, MobilityPath = Ships.LhaWeaponSuite.MobilityPath, RadarPath = Ships.LhaWeaponSuite.RadarFitPath };
        world.AddChild(ffg545);
        world.AddChild(lha6);
        var lhaSuite = Ships.LhaWeaponSuite.Attach(lha6, world);
        await Frames(tree, 2);

        var chDdg = Weapons.FireControlChannels.For(ddg1);
        var ch054 = Weapons.FireControlChannels.For(ffg545);
        var chLha = Weapons.FireControlChannels.For(lha6);
        Check(chDdg.EffectiveMaxTerminalIlluminators == 3 && ch054.EffectiveMaxTerminalIlluminators == 4 && chLha.EffectiveMaxTerminalIlluminators == 2,
            $"Per-hull illuminators scale correctly (DDG-51={chDdg.EffectiveMaxTerminalIlluminators}, Type 054B={ch054.EffectiveMaxTerminalIlluminators}, LHA-6={chLha.EffectiveMaxTerminalIlluminators})");

        var sm6Set = Weapons.Sm6.Sm6Settings.Load(Weapons.Sm6.Sm6Settings.DefaultPath);
        var sm2Set = Weapons.Sm6.Sm6Settings.Load("res://weapons/sm6/sm2_mr.tres");
        var essmSet = Weapons.Sm6.Sm6Settings.Load("res://weapons/sm6/essm_blk1.tres");
        var hhq16Set = Weapons.Sm6.Sm6Settings.Load("res://weapons/sm6/hhq16.tres");
        Check(sm6Set.SeekerProfile == Weapons.Ew.SeekerType.ActiveRf
              && sm2Set.SeekerProfile == Weapons.Ew.SeekerType.SemiActiveRf
              && essmSet.SeekerProfile == Weapons.Ew.SeekerType.SemiActiveRf
              && hhq16Set.SeekerProfile == Weapons.Ew.SeekerType.SemiActiveRf,
            "SAM seeker profiles correctly distinguish ARH (SM-6) vs SARH (SM-2MR, ESSM Blk 1, HHQ-16B)");

        Check(lhaSuite.EssmFwd != null && lhaSuite.EssmFwd.EffectiveSarhMode && lhaSuite.EssmFwd.Ready == 8
              && lhaSuite.EssmAft != null && lhaSuite.EssmAft.EffectiveSarhMode && lhaSuite.EssmAft.Ready == 8
              && lhaSuite.RamFwd != null && lhaSuite.RamAft != null && lhaSuite.CiwsFwd != null && lhaSuite.CiwsAft != null && lhaSuite.Nulka != null && lhaSuite.Radar != null,
            $"LhaWeaponSuite rigs LHA-6 ESSM ({lhaSuite.EssmFwd?.Ready}+{lhaSuite.EssmAft?.Ready} SARH), 2x RAM, 2x CIWS, Nulka & SSDS radar");

        var dummySarhKey = new object();
        chLha.TryAllocateOrQueue(dummySarhKey, null, 6f, sarhMode: true, out _, out _, lha6.GlobalPosition + Vector3.Forward * 5000f, ignoreRipple: true);
        cwc.ApplyFleetEmcon(Sensors.Emcon.EmconState.Alpha);
        bool illumBlockedAlpha = !chLha.EnsureTerminalIllumination(dummySarhKey, lha6.GlobalPosition + Vector3.Forward * 5000f);
        cwc.ApplyFleetEmcon(Sensors.Emcon.EmconState.Delta);
        bool illumRestoredDelta = chLha.EnsureTerminalIllumination(dummySarhKey, lha6.GlobalPosition + Vector3.Forward * 5000f);
        chLha.Release(dummySarhKey);
        Check(illumBlockedAlpha && illumRestoredDelta,
            "Live SARH terminal illumination drops under EMCON Alpha and restores under EMCON Delta");

        // 15. Verify LHA-6 dedicated 6-section hull, 3x Mk 38, 7x crewed .50 cal, flush wheels, 2-ship launch queue, and elevator-to-hangar repair
        var lhaHull = lha6.Damage?.Hull;
        Check(lhaHull != null && lhaHull.Sections.Length == 6 && lhaHull.DamageControlTeams == 4 && lhaHull.ReserveBuoyancy >= 6000f,
            $"LHA-6 dedicated hull model loaded ({lhaHull?.Sections.Length ?? 0} sections, {lhaHull?.DamageControlTeams ?? 0} DC teams, buoyancy={lhaHull?.ReserveBuoyancy:0})");

        int mannedMgs = 0;
        foreach (var mg in lhaSuite.Mgs) if (mg.Gunner != null) mannedMgs++;
        Check(lhaSuite.Mk38Guns.Count == 3 && lhaSuite.Mgs.Count == 7 && mannedMgs == 7 && lhaSuite.Crew != null && lhaSuite.Crew.Figures.Count >= 7,
            $"LHA-6 close-in guns & crew rigged ({lhaSuite.Mk38Guns.Count}x Mk 38 25mm, {lhaSuite.Mgs.Count}x .50 cal, {mannedMgs} Navy gunners)");

        var fd = lhaSuite.FlightDeck;
        string f35Spot = "";
        bool f35Ok = fd != null && fd.TryReserveF35bRecoverySpot(out f35Spot, out _);
        Check(fd != null && fd.Spots.Count == 9 && fd.Embarked.Count == 6 && f35Ok,
            $"LHA-6 FlightDeck bound ({fd?.Spots.Count ?? 0} spots, {fd?.Embarked.Count ?? 0} embarked MV-22/F-35B/MH-60R, F-35B hook={f35Spot})");

        float minParkSpacing = float.MaxValue;
        bool wheelsFlush = true;
        for (int a = 0; a < fd.Embarked.Count; a++)
        {
            var ea = fd.Embarked[a];
            float expectedY = 20.0f + ea.WheelOffsetY;
            if (Mathf.Abs(ea.LocalPos.Y - expectedY) > 0.15f) wheelsFlush = false;
            for (int b = a + 1; b < fd.Embarked.Count; b++)
            {
                float d = new Vector2(ea.LocalPos.X - fd.Embarked[b].LocalPos.X, ea.LocalPos.Z - fd.Embarked[b].LocalPos.Z).Length();
                if (d < minParkSpacing) minParkSpacing = d;
            }
        }
        Check(wheelsFlush && minParkSpacing >= 18f,
            $"LHA-6 deck stowage has flush wheels and zero clipping (min spacing={minParkSpacing:0.0} m)");

        // Set clean bow headwind (23.3 kn WOD) for in-envelope LHA-6 flight-deck ops
        Vector2 prevWindDir = World.Wind.Direction;
        float prevWindSpd = World.Wind.Speed;
        World.Wind.Direction = Vector2.Down;
        World.Wind.Speed = 12f;

        // Request 3 launches simultaneously -> max 2 active at once; #3 stays queued until a spot frees
        double prevScale = Engine.TimeScale;
        Engine.TimeScale = 15.0;
        fd.RequestLaunch(fd.Embarked[0]); // MV-22 #1 -> Spot_7
        fd.RequestLaunch(fd.Embarked[1]); // MV-22 #2 -> Spot_9
        fd.RequestLaunch(fd.Embarked[2]); // MH-60R #1 -> queued until slot opens
        await WaitGame(tree, 75.0);
        int launchedCount = 0;
        foreach (var e in fd.Embarked) if (e.State == Ships.LhaDeckSlotState.Airborne) launchedCount++;
        Check(launchedCount >= 2,
            $"LHA-6 concurrent 2-spot warm-up & staggered launch lifted off cleanly ({launchedCount}/3 airborne)");

        // Mark Osprey #1 damaged -> recover via real airborne pattern -> holds hot on spot -> explicit shutdown sends to elevator -> hangar repair
        var osp1 = fd.Embarked[0];
        fd.MarkDamaged(osp1, true);
        bool recOk = fd.RecoverAircraft(osp1);
        bool ospNoTeleport = recOk && osp1.State is Ships.LhaDeckSlotState.InboundToPattern or Ships.LhaDeckSlotState.FinalApproach;
        float maxApproachSpd = 0f;
        for (int k = 0; k < 40; k++)
        {
            await WaitGame(tree, 5.0);
            if (osp1.Osprey != null && osp1.Osprey.Speed > maxApproachSpd) maxApproachSpd = osp1.Osprey.Speed;
            if (osp1.State == Ships.LhaDeckSlotState.OnSpotReady) break;
        }
        bool heldOnSpot = osp1.State == Ships.LhaDeckSlotState.OnSpotReady;
        bool inHangar = false;
        bool repairRaised = false;
        if (heldOnSpot)
        {
            fd.OrderShutdownOrRepair(osp1);
            for (int k = 0; k < 15; k++)
            {
                await WaitGame(tree, 4.0);
                if (osp1.State == Ships.LhaDeckSlotState.InHangarRepair) break;
            }
            inHangar = osp1.State == Ships.LhaDeckSlotState.InHangarRepair && osp1.LocalPos.Y < 15.0f;
        }
        if (inHangar)
        {
            fd.CompleteHangarRepair(osp1);
            await WaitGame(tree, 12.0);
            repairRaised = osp1.State == Ships.LhaDeckSlotState.StowedOnDeck && !osp1.IsDamaged && osp1.LocalPos.Y >= 20.0f;
        }
        Engine.TimeScale = prevScale;
        Check(ospNoTeleport && maxApproachSpd > 10f && heldOnSpot && inHangar && repairRaised,
            $"LHA-6 damaged MV-22B airborne recovery (spd={maxApproachSpd:0.0} m/s), hot-spot hold & manual shutdown -> hangar repair succeeded (final={osp1.State}, Y={osp1.LocalPos.Y:0.0} m)");

        // 16. Verify F-35B STOVL: short expeditionary runway clearance, internal bay AIM-120D launch, rolling STO launch & sideways port-to-starboard VL landing
        var f35Entry = fd.Embarked[2]; // VMFA-121 Lightning 1 (CAP)
        var f35 = f35Entry.Lightning;
        var f35Echo = ResourceLoader.Load<Sensors.Radar.RadarEchoSettings>("res://sensors/radar/echoes/f35b_echo.tres");
        Check(f35 != null && f35.MinRunwayLengthM <= 300f && f35Echo != null && f35Echo.CrossSection <= 0.01f && f35.Aim120Ready == 4,
            $"F-35B configured for VLO stealth & short airfields (RCS={f35Echo?.CrossSection:0.000} m^2, minRwy={f35?.MinRunwayLengthM:0} m, AIM-120D={f35?.Aim120Ready})");

        Engine.TimeScale = 15.0;
        fd.RequestLaunch(f35Entry);
        await WaitGame(tree, 55.0);
        bool f35Launched = f35Entry.State == Ships.LhaDeckSlotState.Airborne;
        var dummyBandit = new Aircraft.Aircraft { Name = "Bandit_F35_Test", Side = 1, Position = f35.GlobalPosition + Vector3.Forward * 35000f + Vector3.Up * 3000f };
        world.AddChild(dummyBandit);
        var aim120 = f35.FireInternalAim120(dummyBandit);
        bool bayFired = aim120 != null && f35.Aim120Ready == 3 && f35.BayDoors01 > 0.5f;
        if (GodotObject.IsInstanceValid(aim120)) aim120.QueueFree();
        if (GodotObject.IsInstanceValid(dummyBandit)) dummyBandit.QueueFree();

        bool vlStarted = fd.RecoverAircraft(f35Entry);
        bool noTeleportPattern = vlStarted && f35Entry.State is Ships.LhaDeckSlotState.InboundToPattern or Ships.LhaDeckSlotState.FinalApproach;
        for (int k = 0; k < 35; k++)
        {
            await WaitGame(tree, 5.0);
            if (f35Entry.State == Ships.LhaDeckSlotState.OnSpotReady) break;
        }
        bool vlHeldHot = f35Entry.State == Ships.LhaDeckSlotState.OnSpotReady && Mathf.Abs(f35Entry.LocalPos.Y - 21.72f) < 0.15f;
        bool nozzleReturnedHorizontal = false;
        if (vlHeldHot)
        {
            await WaitGame(tree, 4.0);
            nozzleReturnedHorizontal = f35Entry.NozzleDeg <= 5f;
            fd.OrderShutdownOrRepair(f35Entry);
            for (int k = 0; k < 12; k++)
            {
                await WaitGame(tree, 4.0);
                if (f35Entry.State == Ships.LhaDeckSlotState.StowedOnDeck) break;
            }
        }
        bool vlLandedAndStowed = vlHeldHot && nozzleReturnedHorizontal && f35Entry.State == Ships.LhaDeckSlotState.StowedOnDeck && Mathf.Abs(f35Entry.LocalPos.Y - 21.72f) < 0.15f;

        // Verify ALR Wind-Envelope Wave-Off: under severe stern tailwind & Standard ALR, airborne MV-22B #2 waves off into orbit
        var osp2 = fd.Embarked[1];
        World.Wind.Direction = Vector2.Up;
        World.Wind.Speed = 18f;
        Weapons.Doctrine.WarfareCommanderState.ForSide(0).AcceptableRiskOverride = false;
        bool waveOffTriggered = false;
        if (osp2.State == Ships.LhaDeckSlotState.Airborne)
        {
            fd.RecoverAircraft(osp2);
            for (int k = 0; k < 35; k++)
            {
                await WaitGame(tree, 5.0);
                if (osp2.State == Ships.LhaDeckSlotState.Airborne && fd.LastAlert.Contains("WAVING OFF", System.StringComparison.OrdinalIgnoreCase))
                {
                    waveOffTriggered = true;
                    break;
                }
            }
        }
        World.Wind.Direction = prevWindDir;
        World.Wind.Speed = prevWindSpd;
        Engine.TimeScale = prevScale;

        Check(f35Launched && bayFired,
            $"F-35B rolling STO tram-line takeoff & internal bay AIM-120D launch succeeded (launched={f35Launched}, bayFired={bayFired})");
        Check(noTeleportPattern && vlLandedAndStowed,
            $"F-35B airborne recovery pattern -> sideways VL hot-spot hold, horizontal nozzle ({f35Entry.NozzleDeg:0}°) & manual stow succeeded (noTeleport={noTeleportPattern}, final={f35Entry.State}, Y={f35Entry.LocalPos.Y:0.00} m)");
        Check(waveOffTriggered,
            $"Severe out-of-envelope crosswind triggered automatic ALR wave-off into orbit (alert='{fd.LastAlert}')");

        // 17. Verify PLAN Type 055 Renhai cruiser: 6-section hull, 6x ICWI illuminators, 112 VLS cells, guns/CIWS/HHQ-10/chaff, and 2x dual-hangar helos
        var cg101 = new Ships.Ship
        {
            Name = "CG-101_Renhai_Test",
            Side = 1,
            ModelPath = Ships.RenhaiWeaponSuite.ModelPath,
            HullClassPath = Ships.RenhaiWeaponSuite.HullClassPath,
            MobilityPath = Ships.RenhaiWeaponSuite.MobilityPath,
            RadarPath = Ships.RenhaiWeaponSuite.RadarFitPath,
        };
        world.AddChild(cg101);
        var renhaiSuite = Ships.RenhaiWeaponSuite.Attach(cg101, world);
        await Frames(tree, 2);
        var chRenhai = Weapons.FireControlChannels.For(cg101);
        Check(cg101.Damage?.Hull != null && cg101.Damage.Hull.Sections.Length == 6 && chRenhai.EffectiveMaxTerminalIlluminators == 6 && chRenhai.EffectiveMaxActiveUplinks == 16,
            $"Type 055 Renhai hull & fire control loaded ({cg101.Damage?.Hull?.Sections.Length ?? 0} sections, {chRenhai.EffectiveMaxTerminalIlluminators} ICWI illum, {chRenhai.EffectiveMaxActiveUplinks} uplinks)");
        int renhaiTotalVls = (renhaiSuite.Hhq9bVls?.Ready ?? 0) + (renhaiSuite.Hhq16Vls?.Ready ?? 0) + (renhaiSuite.Yj18aVls?.ReadyCount ?? 0) + (renhaiSuite.Yj20Vls?.ReadyCount ?? 0);
        Check(renhaiTotalVls == 112 && renhaiSuite.Gun130 != null && renhaiSuite.Type1130Ciws != null && renhaiSuite.Hhq10 != null && renhaiSuite.Type726Chaff != null && renhaiSuite.Helos.Count == 2,
            $"Type 055 Renhai combat suite wired ({renhaiSuite.Hhq9bVls?.Ready} HHQ-9B + {renhaiSuite.Yj18aVls?.ReadyCount} YJ-18A + {renhaiSuite.Yj20Vls?.ReadyCount} YJ-20 + {renhaiSuite.Hhq16Vls?.Ready} HHQ-16B = {renhaiTotalVls} VLS, 130mm, CIWS, HHQ-10, 4x Chaff, {renhaiSuite.Helos.Count} helos)");

        // 17b. Verify PLAN Type 052D Luyang III DDG: 6-section hull, 4x ICWI illuminators, 12 uplinks, 64 VLS cells, modular radars & weapons, and 1x hangar helo
        var ddg172 = new Ships.Ship
        {
            Name = "DDG-172_Luyang3_Test",
            Side = 1,
            ModelPath = Ships.Luyang3WeaponSuite.ModelPath,
            HullClassPath = Ships.Luyang3WeaponSuite.HullClassPath,
            MobilityPath = Ships.Luyang3WeaponSuite.MobilityPath,
            RadarPath = Ships.Luyang3WeaponSuite.RadarFitPath,
        };
        world.AddChild(ddg172);
        var luyangSuite = Ships.Luyang3WeaponSuite.Attach(ddg172, world);
        await Frames(tree, 2);
        var chLuyang = Weapons.FireControlChannels.For(ddg172);
        Check(ddg172.Damage?.Hull != null && ddg172.Damage.Hull.Sections.Length == 6 && chLuyang.EffectiveMaxTerminalIlluminators == 4 && chLuyang.EffectiveMaxActiveUplinks == 12,
            $"Type 052D Luyang III hull & fire control loaded ({ddg172.Damage?.Hull?.Sections.Length ?? 0} sections, {chLuyang.EffectiveMaxTerminalIlluminators} ICWI illum, {chLuyang.EffectiveMaxActiveUplinks} uplinks)");
        int luyangTotalVls = (luyangSuite.Hhq9bVls?.Ready ?? 0) + (luyangSuite.Hhq16Vls?.Ready ?? 0) + (luyangSuite.Yj18aVls?.ReadyCount ?? 0);
        bool luyangRadarsFitted = ddg172.Rig != null
            && ddg172.Rig.MountKinds.ContainsKey("Radar_Air")
            && ddg172.Rig.MountKinds.ContainsKey("Radar_Surface")
            && ddg172.Rig.MountKinds.ContainsKey("Radar_GunFC")
            && ddg172.Rig.MountKinds.ContainsKey("Radar_Targeting");
        Check(luyangTotalVls == 64 && luyangSuite.Gun130 != null && luyangSuite.Type1130Ciws != null && luyangSuite.Hhq10 != null && luyangSuite.Type726Chaff != null && luyangSuite.Helos.Count == 1 && luyangRadarsFitted,
            $"Type 052D Luyang III combat suite & modular radars wired ({luyangSuite.Hhq9bVls?.Ready} HHQ-9B + {luyangSuite.Yj18aVls?.ReadyCount} YJ-18A + {luyangSuite.Hhq16Vls?.Ready} HHQ-16B = {luyangTotalVls} VLS, 130mm, CIWS, HHQ-10, 4x Chaff, 4x radars={luyangRadarsFitted}, {luyangSuite.Helos.Count} helo)");

        // 18. Verify Ballistic / Quasi-Ballistic ASuW Missiles (YJ-20 & SM-6 ASuW): min-range enforcement, multi-stage boost & separation, lofted ballistic apogee, and BMD-only defense rules
        var farTargetShip = new Ships.Ship
        {
            Name = "Target_ASBM_Test",
            Side = 0,
            Position = cg101.GlobalPosition + Vector3.Forward * 65000f,
            HullClassPath = Ships.RenhaiWeaponSuite.HullClassPath,
        };
        world.AddChild(farTargetShip);
        var tooCloseShip = new Ships.Ship
        {
            Name = "TooClose_ASBM_Test",
            Side = 0,
            Position = cg101.GlobalPosition + Vector3.Forward * 12000f,
        };
        world.AddChild(tooCloseShip);
        await Frames(tree, 2);

        // Deterministic reliability for the flight-profile test (reliability roll itself is verified below)
        var yj20TestSet = (Weapons.Ballistic.BallisticMissileSettings)renhaiSuite.Yj20Vls.Settings.Duplicate();
        yj20TestSet.InFlightReliability = 1.0f;
        renhaiSuite.Yj20Vls.SettingsOverride = yj20TestSet;
        bool yj20BlockedClose = renhaiSuite.Yj20Vls.FireAtShip(tooCloseShip) == null;
        var yj20 = renhaiSuite.Yj20Vls.FireAtShip(farTargetShip);

        var sm6TestSet = (Weapons.Ballistic.BallisticMissileSettings)Weapons.Ballistic.BallisticMissileSettings.Load(Weapons.Ballistic.BallisticMissileSettings.Sm6AsuwPath).Duplicate();
        sm6TestSet.InFlightReliability = 1.0f;
        var sm6AsuwLauncher = new Weapons.Ballistic.BallisticVlsLauncher
        {
            Name = "Sm6Asuw_Test",
            Ship = farTargetShip,
            World = world,
            SettingsOverride = sm6TestSet,
            CellCount = 8,
        };
        farTargetShip.AddChild(sm6AsuwLauncher);
        var tooCloseSm6 = new Ships.Ship { Name = "TooClose_SM6_Test", Side = 1, Position = farTargetShip.GlobalPosition + Vector3.Forward * 10000f };
        world.AddChild(tooCloseSm6);
        await Frames(tree, 1);
        bool sm6BlockedClose = sm6AsuwLauncher.FireAtShip(tooCloseSm6) == null;
        var sm6Asuw = sm6AsuwLauncher.FireAtShip(cg101);

        Engine.TimeScale = 15.0;
        await WaitGame(tree, 22.0);
        bool yj20LoftedAndStaged = yj20 != null && GodotObject.IsInstanceValid(yj20) && yj20.SeparatedStages >= 1 && yj20.PeakAltitudeM >= 14000f && yj20.Mach >= 4.5f;
        bool sm6LoftedAndStaged = sm6Asuw != null && GodotObject.IsInstanceValid(sm6Asuw) && sm6Asuw.SeparatedStages >= 1 && sm6Asuw.PeakAltitudeM >= 6000f && sm6Asuw.Mach >= 2.8f;

        // BMD-only interception rule: RAM/HHQ-10 & non-BMD HHQ-16B cannot engage BallisticMissile, while BMD-capable SAM classifies it as ASBM
        var asbmTrack = new Weapons.Track { Threat = sm6Asuw, Position = sm6Asuw.GlobalPosition, Velocity = sm6Asuw.Velocity, Range = 25000f, Speed = sm6Asuw.Speed };
        bool hhq10Blocked = !renhaiSuite.Hhq10.CanEngage(asbmTrack);
        bool hhq16Blocked = !renhaiSuite.Hhq16Vls.CanEngage(asbmTrack);
        bool classifiedAsbm = Weapons.Sm6.Sm6VlsLauncher.IsAsbmTrack(asbmTrack);
        Engine.TimeScale = prevScale;

        Check(yj20BlockedClose && sm6BlockedClose && yj20LoftedAndStaged && sm6LoftedAndStaged,
            $"Ballistic ASuW profiles verified (YJ-20 peak={yj20?.PeakAltitudeM / 1000f:0.0} km M{yj20?.Mach:0.0} stg={yj20?.SeparatedStages}, SM-6 ASuW peak={sm6Asuw?.PeakAltitudeM / 1000f:0.0} km M{sm6Asuw?.Mach:0.0} stg={sm6Asuw?.SeparatedStages}, minRangeBlocked={yj20BlockedClose && sm6BlockedClose})");
        Check(hhq10Blocked && hhq16Blocked && classifiedAsbm,
            $"BMD-only defense rules enforced (HHQ-10 blocked={hhq10Blocked}, HHQ-16B blocked={hhq16Blocked}, IsAsbmTrack={classifiedAsbm})");

        // 19. Verify universal WeaponAccuracyModel (P_hit scales with target size/speed/jamming & physical miss offsets clear the hull)
        var tinyFac = new Ships.Ship { Length = 32f, Beam = 7f, Speed = 18f };
        var bigLha = new Ships.Ship { Length = 257f, Beam = 32f, Speed = 8f };
        float pSmall = Weapons.WeaponAccuracyModel.EvaluateTerminalPhit(0.85f, tinyFac, isRadarSeeker: true, isBallistic: false, jamming01: 0f);
        float pLarge = Weapons.WeaponAccuracyModel.EvaluateTerminalPhit(0.85f, bigLha, isRadarSeeker: true, isBallistic: false, jamming01: 0f);
        float pJammed = Weapons.WeaponAccuracyModel.EvaluateTerminalPhit(0.85f, bigLha, isRadarSeeker: true, isBallistic: false, jamming01: 0.7f);
        var missRng = new RandomNumberGenerator { Seed = 42 };
        Vector3 missOff = Weapons.WeaponAccuracyModel.RollTerminalMissOffsetLocal(bigLha, missRng, isBallistic: false);
        bool missClearsHull = Mathf.Abs(missOff.X) > bigLha.Beam * 0.5f || Mathf.Abs(missOff.Z) > bigLha.Length * 0.5f;
        tinyFac.Free();
        bigLha.Free();
        Check(pSmall < pLarge && pJammed < pLarge && missClearsHull,
            $"Universal WeaponAccuracyModel verified (P_small={pSmall:0.00} < P_large={pLarge:0.00}, P_jammed={pJammed:0.00}, missClearsHull={missClearsHull})");

        // 20. Verify universal ShipSystemEffects destruction consequences (Bridge, Illuminators, VLS bank, Hangar bay)
        cg101.Damage.State.Systems["Bridge"].Down = true;
        float bridgeTurn = Ships.Hulls.ShipSystemEffects.TurnAuthorityFactor(cg101);
        float bridgeAimPen = Ships.Hulls.ShipSystemEffects.GunAimPenaltyFactor(cg101);

        lha6.Damage.State.Systems["Mk95_Fwd"].Down = true;
        int lhaIllumAfterHit = Weapons.FireControlChannels.For(lha6).EffectiveMaxTerminalIlluminators;

        cg101.Damage.State.Systems["VLS_A"].Down = true;
        bool yj20OfflineWhenVlsDown = renhaiSuite.Yj20Vls.FireAtShip(farTargetShip) == null;

        cg101.Damage.State.Systems["Hangar_P"].Down = true;
        bool portHeloTrapped = !renhaiSuite.Helos[0].OrderRollOutAndPrep();
        bool stbdHeloStillRolls = renhaiSuite.Helos[1].OrderRollOutAndPrep();

        Check(Mathf.Abs(bridgeTurn - 0.50f) < 0.01f && bridgeAimPen > 1.3f && lhaIllumAfterHit == 1 && yj20OfflineWhenVlsDown && portHeloTrapped && stbdHeloStillRolls,
            $"Universal ShipSystemEffects verified (bridgeTurn={bridgeTurn:0.00}, aimPen={bridgeAimPen:0.00}, lhaIllum={lhaIllumAfterHit}/2, vlsOffline={yj20OfflineWhenVlsDown}, portTrapped={portHeloTrapped}, stbdOk={stbdHeloStillRolls})");

        // 21. Verify unified TargetManeuverModel (high-G terminal weaves degrade CIWS & SAM Pk; Doppler notch hits radar SAMs but not IR/EO)
        Vector3 shooterP = Vector3.Zero;
        Vector3 headOnPos = new(0f, 10f, -2000f);
        Vector3 headOnVel = new(0f, 0f, 300f);
        float ciwsStraight = Weapons.TargetManeuverModel.EvaluatePkMultiplier(shooterP, headOnPos, headOnVel, 0f, Weapons.InterceptorKinematicsClass.GunfireCiws, radarGuided: true);
        float ciwsWeave10g = Weapons.TargetManeuverModel.EvaluatePkMultiplier(shooterP, headOnPos, headOnVel, 10f, Weapons.InterceptorKinematicsClass.GunfireCiws, radarGuided: true);
        Vector3 beamVel = new(300f, 0f, 10f); // 90° crossing beam -> Doppler notch!
        float samRadarBeam = Weapons.TargetManeuverModel.EvaluatePkMultiplier(shooterP, headOnPos, beamVel, 0f, Weapons.InterceptorKinematicsClass.AreaSamOrBvrAam, radarGuided: true);
        float pdIrBeam = Weapons.TargetManeuverModel.EvaluatePkMultiplier(shooterP, headOnPos, beamVel, 0f, Weapons.InterceptorKinematicsClass.PointDefenseMissile, radarGuided: false);
        Check(ciwsWeave10g < ciwsStraight - 0.30f && samRadarBeam < pdIrBeam,
            $"TargetManeuverModel verified (CIWS straight={ciwsStraight:0.00} vs 10G weave={ciwsWeave10g:0.00}, radar beam={samRadarBeam:0.00} < IR beam={pdIrBeam:0.00})");

        // 22. Verify KeelBreak tonnage scaling & Torpedo FineWakeLayer trail recording
        var ddgDummy = new Ships.Ship { Length = 155f };
        float kbDdgHeavy = Weapons.Torpedo.Torpedo.ComputeKeelBreakStrength(ddgDummy, heavyTorpedo: true);
        float kbRenhaiHeavy = Weapons.Torpedo.Torpedo.ComputeKeelBreakStrength(cg101, heavyTorpedo: true);
        float kbLhaFresh = Weapons.Torpedo.Torpedo.ComputeKeelBreakStrength(lha6, heavyTorpedo: true);
        float kbCruiserLight = Weapons.Torpedo.Torpedo.ComputeKeelBreakStrength(cg101, heavyTorpedo: false);
        ddgDummy.Free();
        Check(kbDdgHeavy >= 1.0f && kbRenhaiHeavy >= 0.85f && kbLhaFresh <= 0.55f && kbCruiserLight == 0f,
            $"KeelBreak torpedo tonnage scaling verified (DDG={kbDdgHeavy:0.00}, Renhai={kbRenhaiHeavy:0.00}, LHA_fresh={kbLhaFresh:0.00}, lightOnCruiser={kbCruiserLight:0.00})");

        // 23. Verify unified fire spreading, realistic ~2 min DC response delay, PESTO DC containment vs uncontained magazine cook-off
        var fireRules = Weapons.Damage.Rules.DamageRules.Load();
        var renhaiHull = cg101.Damage.Hull;
        var stGoodDc = new Ships.Hulls.HullState(renhaiHull, fireRules, seed: 4242) { DcEfficiencyMultiplier = 1.15f };
        stGoodDc.IgniteSection(2, 0.30f);
        for (int s = 0; s < 30; s++) stGoodDc.Step(1f); // 30 s: RRT still responding, fire should still be burning!
        bool stillBurningDuringResponse = stGoodDc.Sections[2].Fire > 0.30f;
        for (int s = 0; s < 420; s++) stGoodDc.Step(1f); // +7 min: high-DC crew knocks it out before cook-off
        bool goodDcExtinguished = stGoodDc.Sections[2].Fire <= 0.001f && !stGoodDc.Sections.Exists(x => x.MagazineCookedOff);

        var stBadDc = new Ships.Hulls.HullState(renhaiHull, fireRules, seed: 4243) { DcEfficiencyMultiplier = 0.30f };
        bool badDcCookedOff = false;
        int badDcSpreadCount = 0;
        stBadDc.MagazineCookOff += _ => badDcCookedOff = true;
        stBadDc.FireStarted += _ => badDcSpreadCount++;
        stBadDc.IgniteSection(2, 0.40f); // bridge/mast adjacent to fwd VLS magazine (sec 1)
        for (int s = 0; s < 1400 && !badDcCookedOff; s++) stBadDc.Step(1f);
        Check(stillBurningDuringResponse && goodDcExtinguished && badDcCookedOff && badDcSpreadCount >= 2,
            $"Unified fire/DC/magazine cook-off verified (respDelayOk={stillBurningDuringResponse}, highDcOut={goodDcExtinguished}, lowDcCookOff={badDcCookedOff}, spreadSections={badDcSpreadCount})");

        Weapons.Doctrine.WarfareCommanderState.PlayerCallsignPrefix = "P";
        Weapons.Doctrine.BdaTracker.ClearAll();
        Weapons.Doctrine.WarfareCommanderState.ClearAll();

        AirfieldGeometry.Unregister(geomFar);
        AirfieldGeometry.Unregister(geomB);
        AirfieldGeometry.Unregister(geom);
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
