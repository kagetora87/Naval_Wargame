using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using NavalWargame.Aircraft;
using NavalWargame.Aircraft.Airbase;
using NavalWargame.Aircraft.Ato;
using NavalWargame.Aircraft.Loadouts;
using NavalWargame.Sensors.Radar;
using NavalWargame.Ships;
using NavalWargame.Ships.Mobility;
using NavalWargame.Weapons;
using NavalWargame.Weapons.Strike;
using NavalWargame.World;
using NavalWargame.World.Campaign;
using NavalWargame.World.Theater;

namespace NavalWargame.Dev.Airwing;

/// <summary>
/// Headless verification for Slice 5 Phase 4 (ATO Scheduler, Standing Orbits with Relief-on-Station,
/// Coordinated Alpha Strike Packages + TOT integration, and Alert-5 Scramble):
///   `godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --ato-selftest`
/// </summary>
public static class AtoSelfTest
{
    private const float Kn = MobilitySettings.Knot;
    private const string WarshipMob = "res://ships/mobility/placeholder_warship_mobility.tres";

    private static int _passed;
    private static int _failed;

    public static void Run(SceneTree tree) => _ = RunAsync(tree);

    private static async Task RunAsync(SceneTree tree)
    {
        _passed = 0;
        _failed = 0;

        GD.Print("=== ATO & RELIEF-ON-STATION SELFTEST (--ato-selftest) ===");

        if (tree.CurrentScene != null)
            tree.CurrentScene.ProcessMode = Node.ProcessModeEnum.Disabled;

        try
        {
            RunPartA();
            await RunPartB(tree);
        }
        catch (Exception ex)
        {
            Fail($"Unhandled exception: {ex}");
        }
        finally
        {
            Engine.TimeScale = 1.0;
            AirWingRules.SetOverride(null);
            CampaignRules.SetOverride(null);
            Conditions.Use(null);
            TotScheduler.Shared.Reset();
            TrackFiles.Clear();
            TheaterSiteRegistry.Clear();
        }

        GD.Print($"=== ATO SELFTEST SUMMARY: {_passed} passed, {_failed} failed ===");
        GD.Print(_failed == 0 ? "ATO SELFTEST PASS" : $"ATO SELFTEST FAILED ({_failed})");
        GameQuit.Request(tree, _failed == 0 ? 0 : 1);
    }

    // =========================================================================
    // PART A: Pure Scheduling (Relief-on-Station, Foul/Damaged Lockout, Stagger)
    // =========================================================================

    private static void RunPartA()
    {
        GD.Print("--- Part A: Pure ATO scheduling, foul-deck relief lockout & package stagger ---");

        var rules = (AirWingRules)AirWingRules.Load().Duplicate();
        rules.EnforceFuelAndDeckOps = true;
        AirWingRules.SetOverride(rules);

        var prevWindDir = Wind.Direction;
        var prevWindSpeed = Wind.Speed;
        Wind.Direction = Vector2.Right;
        Wind.Speed = 7.5f; // ~14.6 kn

        var cond = (ConditionsSettings)ConditionsSettings.Load().Duplicate();
        cond.SeaStateFromWind = false;
        cond.SeaState = 2;
        cond.TimeOfDay = 12f;
        cond.HoursPerMinute = 0f;
        cond.WeatherFile = "res://world/conditions/weather/clear.tres";
        Conditions.Use(cond);

        try
        {
            var emals = AirbaseSettings.Load(AirbaseSettings.EmalsCarrierPath);
            var aewLo = AircraftLoadout.Load(AircraftLoadout.AewCecRelayPath);
            var j11Lo = AircraftLoadout.Load(AircraftLoadout.J11BarcapPath);
            var ewLo = AircraftLoadout.Load(AircraftLoadout.SeadEwEscortPath);
            var jh7Lo = AircraftLoadout.Load(AircraftLoadout.Jh7MaritimeStrikePath);
            var tankerLo = AircraftLoadout.Load(AircraftLoadout.TankerBuddyPath);

            // Mock EMALS carrier steaming West into East-blowing wind -> WOD ~32.6 kn
            var carrierShip = new Ship
            {
                Name = "MockEmals",
                HeadingDeg = 270f,
                Rotation = new Vector3(0f, -Mathf.DegToRad(270f), 0f),
                Speed = 18f * Kn,
            };
            var carrierAb = new AirbaseController
            {
                Name = "MockEmalsAb",
                SettingsOverride = emals,
                HostShip = carrierShip,
            };

            var aew1 = carrierAb.AddAircraft(SquadronEntry.FromLoadout(AircraftLoadout.AewCecRelayPath, "AEW_1"), spotImmediately: true);
            aew1.State = AirframeState.Airborne;
            var aew2 = carrierAb.AddAircraft(SquadronEntry.FromLoadout(AircraftLoadout.AewCecRelayPath, "AEW_2"), spotImmediately: true);

            // Attach a mock aircraft and trip JokerReachedFlag naturally
            var mockAc1 = new NavalWargame.Aircraft.Aircraft { Name = "MockAew1", LoadoutOverride = aewLo };
            mockAc1.Fuel = AirFuelState.FromLoadout(aewLo);
            float jokerKg = mockAc1.Fuel.ComputeJokerFuelKg(25_000f);
            mockAc1.Fuel.InternalFuelKg = Mathf.Max(jokerKg - 100f, 500f);
            mockAc1.Fuel.EvaluateThresholds(25_000f);
            aew1.LiveAircraft = mockAc1;

            var mission = new AtoMission
            {
                Id = "ATO-AEW-1",
                Name = "CEC AEW Orbit",
                Kind = AtoMissionKind.AewCecOrbit,
                FlightsOnStation = 1,
                AircraftPerFlight = 1,
                KeepContinuous = true,
            };
            mission.AssignedAirbases.Add(carrierAb);
            mission.ActiveEntries.Add(aew1);

            var ato = new AtoScheduler();

            // 1. JokerReached triggers relief launch selection
            bool canRelieve = ato.EvaluateMissionRelief(mission, out var chosenAb, out var chosenEntry, out string r1);
            Check(mockAc1.Fuel.JokerReachedFlag && canRelieve && chosenAb == carrierAb && chosenEntry == aew2,
                $"JokerReached on AEW_1 triggers relief launch of AEW_2 ({r1})");

            // 2. Foul deck delays relief -> real coverage gap risk
            carrierAb.SetFoulDeck(120f);
            bool blockedFoul = !ato.EvaluateMissionRelief(mission, out _, out _, out string rFoul);
            Check(blockedFoul && rFoul.Contains("Foul", StringComparison.OrdinalIgnoreCase),
                $"Foul carrier deck blocks AEW relief ({rFoul})");

            // 3. Damaged deck also delays relief
            carrierAb.ClearFoulDeck();
            carrierAb.SetManualDamageLock(true);
            bool blockedDmg = !ato.EvaluateMissionRelief(mission, out _, out _, out string rDmg);
            Check(blockedDmg && rDmg.Contains("damaged", StringComparison.OrdinalIgnoreCase),
                $"Damaged carrier deck blocks AEW relief ({rDmg})");

            // 4. AtoPackage computes staggered push times (Tanker/Sweep/EW ahead of Strikers)
            var pkg = new AtoPackage
            {
                Id = "ALPHA-01",
                Name = "Alpha Strike Test",
                PushTime = 100.0,
                FallbackTargetPos = new Vector3(120_000f, 0f, 0f),
                SweepLeadSec = 120f,
                EwLeadSec = 60f,
                TankerLeadSec = 150f,
                StrikeReleaseRangeM = 50_000f,
            };

            var sweepEl = pkg.AddElement(AtoPackageRole.SweepEscort, null,
                new[] { SquadronEntry.FromLoadout(AircraftLoadout.J11BarcapPath, "SWEEP_1") });
            sweepEl.OriginOverride = Vector3.Zero;

            var ewEl = pkg.AddElement(AtoPackageRole.EwEscort, null,
                new[] { SquadronEntry.FromLoadout(AircraftLoadout.SeadEwEscortPath, "EW_1") });
            ewEl.OriginOverride = Vector3.Zero;

            var tankerEl = pkg.AddElement(AtoPackageRole.SupportTanker, null,
                new[] { SquadronEntry.FromLoadout(AircraftLoadout.TankerBuddyPath, "TANKER_1") });
            tankerEl.OriginOverride = Vector3.Zero;

            var strikerEl = pkg.AddElement(AtoPackageRole.Strikers, null,
                new[] { SquadronEntry.FromLoadout(AircraftLoadout.Jh7MaritimeStrikePath, "STRIKE_1") });
            strikerEl.OriginOverride = Vector3.Zero;

            pkg.ComputeStaggeredSchedule(now: 100.0);

            double ewLeadActual = strikerEl.ScheduledArriveTime - ewEl.ScheduledArriveTime;
            double sweepLeadActual = strikerEl.ScheduledArriveTime - sweepEl.ScheduledArriveTime;
            Check(sweepEl.ScheduledArriveTime < ewEl.ScheduledArriveTime && ewEl.ScheduledArriveTime < strikerEl.ScheduledArriveTime,
                $"Staggered arrival order: Sweep ({sweepEl.ScheduledArriveTime:0.0}s) < EW ({ewEl.ScheduledArriveTime:0.0}s) < Strikers ({strikerEl.ScheduledArriveTime:0.0}s)");
            Check(Math.Abs(ewLeadActual - 60.0) < 0.1 && Math.Abs(sweepLeadActual - 120.0) < 0.1,
                $"Lead offsets exact: EW T-{ewLeadActual:0.0}s, Sweep T-{sweepLeadActual:0.0}s");
            Check(sweepEl.ScheduledLaunchTime < strikerEl.ScheduledLaunchTime && ewEl.ScheduledLaunchTime < strikerEl.ScheduledLaunchTime,
                $"Staggered launch times: Sweep ({sweepEl.ScheduledLaunchTime:0.0}s) & EW ({ewEl.ScheduledLaunchTime:0.0}s) launch before Strikers ({strikerEl.ScheduledLaunchTime:0.0}s)");

            mockAc1.Free();
            carrierAb.Free();
            carrierShip.Free();
            ato.Free();
        }
        finally
        {
            Wind.Direction = prevWindDir;
            Wind.Speed = prevWindSpeed;
        }
    }

    // =========================================================================
    // PART B: Live ATO Ops (x20 time)
    // =========================================================================

    private static async Task RunPartB(SceneTree tree)
    {
        GD.Print("--- Part B: Live ATO Ops (x20 time) ---");

        var rules = (AirWingRules)AirWingRules.Load().Duplicate();
        rules.EnforceFuelAndDeckOps = true;
        rules.RecoveryCaptureRadiusM = 3000f;
        AirWingRules.SetOverride(rules);

        var campRules = new CampaignRules
        {
            Mode = CampaignMode.CompressedOperational,
            CompressedTimeScale = 0.04f,
            RealisticTimeScale = 1.0f,
        };
        CampaignRules.SetOverride(campRules);

        var prevWindDir = Wind.Direction;
        var prevWindSpeed = Wind.Speed;
        Wind.Direction = Vector2.Right;
        Wind.Speed = 7.5f; // ~14.6 kn

        var cond = (ConditionsSettings)ConditionsSettings.Load().Duplicate();
        cond.SeaStateFromWind = false;
        cond.SeaState = 2;
        cond.TimeOfDay = 12f;
        cond.HoursPerMinute = 0f;
        cond.WeatherFile = "res://world/conditions/weather/clear.tres";
        Conditions.Use(cond);

        TotScheduler.Shared.Reset();
        TrackFiles.Clear();

        var world = new Node3D { Name = "AtoLiveWorld" };
        tree.Root.AddChild(world);

        var ato = new AtoScheduler
        {
            Name = "AtoScheduler",
            World = world,
            TotScheduler = TotScheduler.Shared,
        };
        world.AddChild(ato);

        Engine.TimeScale = 20.0;

        try
        {
            // -----------------------------------------------------------------
            // Live Test 1: Continuous AewCecOrbit Joker -> Relief -> Recover -> Turnaround
            // -----------------------------------------------------------------
            var carrier = new Ship
            {
                Name = "CVN_Emals",
                Side = 0,
                Length = 315f,
                Beam = 78f,
                Draft = 11f,
                HeadingDeg = 270f, // steaming West into East-blowing wind -> WOD ~32.6 kn
                Rotation = new Vector3(0f, -Mathf.DegToRad(270f), 0f),
                Speed = 18f * Kn,
                TargetSpeed = 18f * Kn,
                MobilityPath = WarshipMob,
                Position = new Vector3(0f, 0f, 0f),
            };
            world.AddChild(carrier);
            var carrierAb = AirbaseController.CreateCarrier(carrier, AirbaseKind.CatobarEmalsCarrier, world: world);
            await Frames(tree, 2);

            var aew1 = carrierAb.AddAircraft(SquadronEntry.FromLoadout(AircraftLoadout.AewCecRelayPath, "AEW_1"), spotImmediately: true);
            var aew2 = carrierAb.AddAircraft(SquadronEntry.FromLoadout(AircraftLoadout.AewCecRelayPath, "AEW_2"), spotImmediately: true);

            var aewMission = new AtoMission
            {
                Id = "ATO-AEW-LIVE",
                Name = "Fleet CEC Orbit",
                Side = 0,
                Kind = AtoMissionKind.AewCecOrbit,
                OrbitAnchorA = new Vector3(-3000f, 3500f, 0f),
                OrbitAnchorB = new Vector3(3000f, 3500f, 0f),
                OrbitAltitudeM = 3500f,
                FlightsOnStation = 1,
                AircraftPerFlight = 1,
                KeepContinuous = true,
            };
            aewMission.AssignedAirbases.Add(carrierAb);
            ato.AddMission(aewMission);

            // Wait for AEW_1 to launch and reach Airborne
            await WaitUntil(tree, () => aew1.State == AirframeState.Airborne && aew1.LiveAircraft != null, timeoutRealSec: 5.0);
            Check(aew1.State == AirframeState.Airborne && aew1.LiveAircraft != null,
                $"Continuous AewCecOrbit auto-launched AEW_1 (state={aew1.State})");

            // Trip Joker fuel on AEW_1 naturally
            bool reliefLaunched = false;
            bool aew1RecoveredAndTurnedAround = false;
            if (aew1.LiveAircraft?.Fuel != null)
            {
                float distToHome = aew1.LiveAircraft.GlobalPosition.DistanceTo(carrier.GlobalPosition);
                float jokerKg = aew1.LiveAircraft.Fuel.ComputeJokerFuelKg(distToHome);
                float bingoKg = aew1.LiveAircraft.Fuel.ComputeBingoFuelKg(distToHome);
                aew1.LiveAircraft.Fuel.InternalFuelKg = Mathf.Max(jokerKg - 80f, bingoKg + 200f);
                // Keep AEW_1 close enough to carrier so recovery happens promptly once relieved
                aew1.LiveAircraft.GlobalPosition = carrier.GlobalPosition + new Vector3(1200f, 600f, 0f);

                await WaitUntil(tree, () => aew2.State == AirframeState.Airborne && aewMission.ActiveEntries.Contains(aew2), timeoutRealSec: 6.0);
                reliefLaunched = aew2.State == AirframeState.Airborne && aewMission.ActiveEntries.Contains(aew2);

                // Wait for AEW_1 to recover and complete turnaround back to SpottedReady
                await WaitUntil(tree, () => aew1.State == AirframeState.SpottedReady, timeoutRealSec: 12.0);
                aew1RecoveredAndTurnedAround = aew1.State == AirframeState.SpottedReady;
            }

            Check(reliefLaunched && aewMission.ReliefLaunchesTriggered >= 2,
                $"Joker on AEW_1 auto-launched relief AEW_2 and promoted it on station (reliefs={aewMission.ReliefLaunchesTriggered})");
            Check(aew1RecoveredAndTurnedAround,
                $"Relieved AEW_1 recovered onto carrier and completed turnaround back to SpottedReady (state={aew1.State})");

            // -----------------------------------------------------------------
            // Live Test 2: Coordinated AtoPackage (J-11B sweep + JH-7A/H-6K strikers) + TotStrikePackage
            // -----------------------------------------------------------------
            var alphaSite = new TheaterSite
            {
                Name = "Alpha_Airfield",
                Kind = TerrainGenerator.SiteKind.Base,
                Side = 0,
                Pos = new Vector2(100_000f, 0f),
                Hp = 2000f,
                MaxHp = 2000f,
                FuelTons = 4000f,
                MaxFuelTons = 4000f,
            };
            var landBase = AirbaseController.CreateLandAirfield(world, alphaSite, sideOverride: 0);

            var sweep1 = landBase.AddAircraft(SquadronEntry.FromLoadout(AircraftLoadout.J11BarcapPath, "J11_SWEEP_1"), spotImmediately: true);
            var strike1 = landBase.AddAircraft(SquadronEntry.FromLoadout(AircraftLoadout.Jh7MaritimeStrikePath, "JH7_STRIKE_1"), spotImmediately: true);
            var strike2 = landBase.AddAircraft(SquadronEntry.FromLoadout(AircraftLoadout.H6kYj12StrikePath, "H6K_STRIKE_2"), spotImmediately: true);

            // Red surface target ship at 38 km east of landBase (inside 55 km standoff release range once airborne)
            var redTarget = new Ship
            {
                Name = "Red_Cruiser_Target",
                Side = 1,
                HeadingDeg = 180f,
                Rotation = new Vector3(0f, -Mathf.DegToRad(180f), 0f),
                Speed = 0f,
                Position = new Vector3(138_000f, 0f, 0f),
            };
            world.AddChild(redTarget);

            var targetTrack = new RadarTrack
            {
                Number = 9001,
                Side = 0,
                State = TrackState.Firm,
                Category = TrackCategory.Surface,
                Quality = 0.95f,
                Position = redTarget.GlobalPosition,
                Velocity = Vector3.Zero,
                Error = 150f,
                LastUpdate = TrackFiles.Now,
            };

            var alphaPkg = new AtoPackage
            {
                Id = "ALPHA-LIVE-01",
                Name = "Coordinated Maritime Alpha Strike",
                Side = 0,
                TargetTrack = targetTrack,
                SweepLeadSec = 10f, // brisk x20 stagger while preserving strict order
                EwLeadSec = 5f,
                StrikeReleaseRangeM = 55_000f,
                RoundsPerStriker = 2,
            };
            var pkgSweep = alphaPkg.AddElement(AtoPackageRole.SweepEscort, landBase, new[] { sweep1 });
            var pkgStrikers = alphaPkg.AddElement(AtoPackageRole.Strikers, landBase, new[] { strike1, strike2 });

            bool committed = ato.CommitPackage(alphaPkg);
            Check(committed && pkgSweep.ScheduledLaunchTime < pkgStrikers.ScheduledLaunchTime,
                $"Alpha Strike committed with Sweep launching ahead of Strikers (sweep t={pkgSweep.ScheduledLaunchTime:0.0}s < strikers t={pkgStrikers.ScheduledLaunchTime:0.0}s)");

            await WaitUntil(tree, () => alphaPkg.TotReleased && alphaPkg.TotPackage != null, timeoutRealSec: 8.0);
            Check(alphaPkg.TotReleased && alphaPkg.TotPackage != null && alphaPkg.TotPackage.Orders.Count == 2,
                $"Coordinated strikers (JH-7A + H-6K) triggered shared TotStrikePackage ({alphaPkg.TotPackage?.Orders.Count ?? 0} striker orders)");

            // Wait for TotScheduler to execute orders and spawn air-launched missiles
            await WaitUntil(tree, () =>
                alphaPkg.TotPackage != null
                && alphaPkg.TotPackage.Orders.All(o => o.State == ShooterOrderState.Launched)
                && CountMissiles(world) >= 1,
                timeoutRealSec: 8.0);

            int launchedOrders = alphaPkg.TotPackage?.Orders.Count(o => o.State == ShooterOrderState.Launched) ?? 0;
            int missilesInWorld = CountMissiles(world);
            Check(launchedOrders == 2 && missilesInWorld >= 1,
                $"TotStrikePackage fired both striker orders ({launchedOrders}/2) and spawned {missilesInWorld} live missile(s)");

            // -----------------------------------------------------------------
            // Live Test 3: Alert-5 Scramble
            // -----------------------------------------------------------------
            var alertSite = new TheaterSite
            {
                Name = "Alert5_Airfield",
                Kind = TerrainGenerator.SiteKind.Base,
                Side = 0,
                Pos = new Vector2(200_000f, 0f),
                Hp = 2000f,
                MaxHp = 2000f,
                FuelTons = 4000f,
                MaxFuelTons = 4000f,
            };
            var alertBase = AirbaseController.CreateLandAirfield(world, alertSite, sideOverride: 0);

            var alert1 = alertBase.AddAircraft(SquadronEntry.FromLoadout(AircraftLoadout.J11BarcapPath, "ALERT5_1"), spotImmediately: true);
            var alert2 = alertBase.AddAircraft(SquadronEntry.FromLoadout(AircraftLoadout.J11BarcapPath, "ALERT5_2"), spotImmediately: true);
            alert1.Alert5 = true;
            alert2.Alert5 = true;

            Vector3 threatPos = new Vector3(240_000f, 4000f, 0f);
            var scrambled = ato.ScrambleAlert(alertBase, threatPos, out string scrambleReason, maxAircraft: 2);
            Check(scrambled.Count == 2, $"ScrambleAlert launched 2 Alert-5 CAP immediately ({scrambleReason})");

            await WaitUntil(tree, () =>
                alert1.State == AirframeState.Airborne
                && alert2.State == AirframeState.Airborne
                && alert1.LiveAircraft != null
                && alert2.LiveAircraft != null,
                timeoutRealSec: 6.0);

            bool abEngaged = alert1.LiveAircraft?.AfterburnerOrdered == true && alert2.LiveAircraft?.AfterburnerOrdered == true;
            Check(alert1.State == AirframeState.Airborne && alert2.State == AirframeState.Airborne && abEngaged,
                $"Alert-5 CAP pair airborne on afterburner intercept (states={alert1.State}/{alert2.State}, AB={abEngaged})");
        }
        finally
        {
            Engine.TimeScale = 1.0;
            Wind.Direction = prevWindDir;
            Wind.Speed = prevWindSpeed;
            world.QueueFree();
            await Frames(tree, 2);
        }
    }

    private static int CountMissiles(Node root)
    {
        int n = 0;
        foreach (var child in root.GetChildren())
            if (child is Missile) n++;
        return n;
    }

    private static async Task Frames(SceneTree tree, int count)
    {
        for (int i = 0; i < count; i++)
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
    }

    private static async Task WaitUntil(SceneTree tree, Func<bool> predicate, double timeoutRealSec)
    {
        double deadline = Time.GetTicksMsec() / 1000.0 + timeoutRealSec;
        while (!predicate() && Time.GetTicksMsec() / 1000.0 < deadline)
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
    }

    private static void Check(bool cond, string msg)
    {
        if (cond) { _passed++; GD.Print($"  [PASS] {msg}"); }
        else { _failed++; GD.PrintErr($"  [FAIL] {msg}"); }
    }

    private static void Fail(string msg)
    {
        _failed++;
        GD.PrintErr($"  [FAIL] {msg}");
    }
}
