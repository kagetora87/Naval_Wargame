using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using NavalWargame.Aircraft;
using NavalWargame.Aircraft.Airbase;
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
