using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using NavalWargame.Ai.Opfor;
using NavalWargame.Sensors.Esm;
using NavalWargame.Sensors.Radar;
using NavalWargame.Ships;
using NavalWargame.Ships.Mobility;
using NavalWargame.Vehicles;
using NavalWargame.Weapons;
using NavalWargame.Weapons.Decoys;
using NavalWargame.Weapons.Doctrine;
using NavalWargame.Weapons.Strike;
using NavalWargame.World;

namespace NavalWargame.Dev.Opfor;

/// <summary>
/// Headless verification for Slice 4 Phase 3 (Multi-Axis TOT Strike AI &amp; Counter-Battery vs. Blue EABO):
///   <c>godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --opfor-strike-selftest</c>
/// </summary>
public static class OpforStrikeSelfTest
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

    public static async void Run(SceneTree tree)
    {
        _fails = 0;
        var defaultRules = OpforRules.Load();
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
            PartA(defaultRules);
            await PartB(tree);

            GD.Print("\n--- Readout ---");
            GD.Print($"\n[{defaultRules.DisplayName}]\n{defaultRules.Readout()}");
        }
        catch (Exception e)
        {
            GD.Print("  FAIL exception: " + e);
            _fails++;
        }
        finally
        {
            OpforRules.SetOverride(null);
            TrackFiles.Clear();
            BearingTrackFiles.Clear();
            Conditions.Use(null);
            Engine.TimeScale = 1.0;
        }

        GD.Print(_fails == 0 ? "OPFOR STRIKE SELFTEST PASS" : $"OPFOR STRIKE SELFTEST FAILED ({_fails})");
        GameQuit.Request(tree, _fails == 0 ? 0 : 1);
    }

    // -------------------------------------------------------------------------
    // Part A: Pure Rules (HVU priority, salvo sizing, multi-axis >=45°, LaunchDatum CB)
    // -------------------------------------------------------------------------
    private static void PartA(OpforRules rules)
    {
        GD.Print("--- A: pure Strike Commander & Counter-Battery rules ---");

        // 1. HVU prioritized over lone radiating escort
        var pic = new OpforPicture();
        var rtEscort = new RadarTrack
        {
            Number = 101,
            Side = 1,
            State = TrackState.Firm,
            Category = TrackCategory.Surface,
            Size = TrackSize.Medium,
            Quality = 0.90f,
            Position = new Vector3(10_000f, 0f, 0f),
            Error = 300f,
            LastUpdate = 10.0,
        };
        var rtHvu = new RadarTrack
        {
            Number = 102,
            Side = 1,
            State = TrackState.Firm,
            Category = TrackCategory.Surface,
            Size = TrackSize.Large,
            Quality = 0.85f,
            Position = new Vector3(11_500f, 0f, 0f),
            Error = 350f,
            LastUpdate = 10.0,
        };
        pic.Update(10.0, new[] { rtEscort, rtHvu }, Array.Empty<BearingTrack>(), rules: rules);

        var picked = OpforStrikeCommander.SelectStrikeTarget(pic);
        Check(picked != null && picked.EstimatedClass == EstimatedClass.HighValueUnit,
            $"HVU prioritized over lone escort (picked={picked?.EstimatedClass}, track={picked?.TrackLabel})");

        // 2. Salvo size scales with EstimatedDefenseWeight * SaturationFactor
        var lightTarget = new OpforContact { EstimatedClass = EstimatedClass.HighValueUnit, EstimatedDefenseWeight = 2.0f };
        var heavyTarget = new OpforContact { EstimatedClass = EstimatedClass.HighValueUnit, EstimatedDefenseWeight = 6.5f };
        int salvoLight = OpforStrikeCommander.ComputeRequiredSalvo(lightTarget, availableMissiles: 16, rules);
        int salvoHeavy = OpforStrikeCommander.ComputeRequiredSalvo(heavyTarget, availableMissiles: 16, rules);
        int salvoCapped = OpforStrikeCommander.ComputeRequiredSalvo(heavyTarget, availableMissiles: 4, rules);
        Check(salvoLight >= 2 && salvoHeavy > salvoLight && salvoCapped == 4,
            $"salvo scales with EstimatedDefenseWeight (light={salvoLight}, heavy={salvoHeavy}, capped={salvoCapped})");

        // 3. Multi-axis waypoint generator produces >= 45° arrival separation for clustered AND separated shooters
        Vector3 targetPos = Vector3.Zero;
        var clustered = new List<Vector3>
        {
            new(0f, 0f, 30_000f),
            new(500f, 0f, 30_000f),
        };
        var clusteredWps = OpforStrikeCommander.GenerateMultiAxisWaypoints(clustered, targetPos, rules);
        float az0 = OpforStrikeCommander.ComputeArrivalAzimuthDeg(clustered[0], clusteredWps[0], targetPos);
        float az1 = OpforStrikeCommander.ComputeArrivalAzimuthDeg(clustered[1], clusteredWps[1], targetPos);
        float sepClustered = OpforStrikeCommander.AngularSeparationDeg(az0, az1);
        Check(clusteredWps[0].Count > 0 && clusteredWps[1].Count > 0 && sepClustered >= rules.MultiAxisMinSeparationDeg,
            $"clustered shooters get dogleg waypoints with ≥{rules.MultiAxisMinSeparationDeg:0}° arrival separation (sep={sepClustered:0.0}°)");

        var wide = new List<Vector3>
        {
            new(0f, 0f, 30_000f),
            new(30_000f, 0f, 0f),
        };
        var wideWps = OpforStrikeCommander.GenerateMultiAxisWaypoints(wide, targetPos, rules);
        float sepWide = OpforStrikeCommander.AngularSeparationDeg(
            OpforStrikeCommander.ComputeArrivalAzimuthDeg(wide[0], wideWps[0], targetPos),
            OpforStrikeCommander.ComputeArrivalAzimuthDeg(wide[1], wideWps[1], targetPos));
        Check(sepWide >= 85f,
            $"already-separated shooters keep clean ≥45° multi-axis separation (sep={sepWide:0.0}°)");

        // 4. Counter-battery targets recorded LaunchDatum (NOT scooted NMESIS live position)
        Vector3 padPos = new(1000f, 40f, 1000f);
        Vector3 scootedPos = new(2200f, 40f, 1000f);
        pic.ReportLaunchDatum(padPos, observedBearingDeg: 45f, timestampSec: 12.0, errorM: 120f, estimatedClass: EstimatedClass.EaboSite);
        pic.Update(12.5, new[] { rtEscort, rtHvu }, Array.Empty<BearingTrack>(), rules: rules);

        var cbTargets = OpforStrikeCommander.SelectCounterBatteryTargets(pic);
        Vector3 cbAim = cbTargets.Count > 0 ? OpforStrikeCommander.PlanCounterBatteryAimpoint(cbTargets[0]) : Vector3.Zero;
        float errToPad = ((cbAim - padPos) with { Y = 0f }).Length();
        float distToScooted = ((cbAim - scootedPos) with { Y = 0f }).Length();
        Check(cbTargets.Count >= 1 && errToPad < 1f && distToScooted > 1000f,
            $"counter-battery targets recorded LaunchDatum pad (padErr={errToPad:0.0} m, distToScooted={distToScooted:0} m)");
    }

    // -------------------------------------------------------------------------
    // Part B: Live Engagement (x10 time)
    //   1. Firm track on Blue DDG + CLF Oiler -> precursor (T-15s) + 2-axis AShM TOT package
    //   2. Blue NMESIS fires & scoots 1.1 km -> Red counter-battery impacts empty pad, misses moved NMESIS
    // -------------------------------------------------------------------------
    private static async Task PartB(SceneTree tree)
    {
        GD.Print("--- B: live multi-axis TOT raid & counter-battery vs. scooted NMESIS (x10 time) ---");

        TrackFiles.Clear();
        BearingTrackFiles.Clear();

        var world = new Node3D { Name = "OpforStrikeTestWorld" };
        tree.Root.AddChild(world);

        var rules = new OpforRules
        {
            Enabled = true,
            RedSide = 1,
            UpdateIntervalSec = 0.5f,
            StrikeMaxErrorM = 2500f,
            MinStrikeSalvoRatio = 1.0f,
            SaturationFactor = 1.25f,
            PrecursorArrivalOffsetSec = -15f,
            PrecursorWaveCount = 2,
            MultiAxisMinSeparationDeg = 45f,
            MultiAxisDoglegKm = 6f,
            StrikeReplanCooldownSec = 90f,
            CounterBatterySalvoCount = 2,
            CounterBatteryCooldownSec = 60f,
        };
        OpforRules.SetOverride(rules);

        var director = new OpforDirector { Name = "OpforDirector" };
        world.AddChild(director);

        // Blue Task Group: DDG escort + CLF Oiler HVU (large hull RCS -> TrackSize.Large -> HighValueUnit)
        var blueDdg = SpawnShip(world, "Blue_DDG_51", side: 0, new Vector3(0f, 0f, 0f),
            length: 155f, beam: 20f, withRadar: true, modelPath: DdgModel);
        var blueOiler = SpawnShip(world, "Blue_CLF_Oiler", side: 0, new Vector3(1200f, 0f, 0f),
            length: 230f, beam: 34f, withRadar: false, modelPath: DdgModel);

        // Two Red missile combatants separated along south-west and south-east bearings (~33° apart,
        // forcing multi-axis dogleg waypoints to achieve >= 45° arrival separation)
        var red1 = SpawnShip(world, "Red_Houbei_1", side: 1, new Vector3(-6000f, 0f, 20_000f),
            length: 43f, beam: 12f, withRadar: true, modelPath: LcsModel);
        var red2 = SpawnShip(world, "Red_Houbei_2", side: 1, new Vector3(6000f, 0f, 20_000f),
            length: 43f, beam: 12f, withRadar: false, modelPath: LcsModel);

        await Frames(tree, 3);
        // Give CLF Oiler its large auxiliary hull radar cross-section so Red radar classifies it as TrackSize.Large
        var oilerEcho = blueOiler.GetNodeOrNull<RadarEcho>("RadarEcho");
        if (oilerEcho != null) oilerEcho.SignatureMultiplier = 10f;
        else RadarEcho.Attach(blueOiler, new RadarEchoSettings { ContactName = "CLF Oiler", CrossSection = 18_000f, Height = 26f }, blueOiler, 0);

        AttachNsmLauncher(world, red1);
        AttachNsmLauncher(world, red2);

        // Red SwarmLauncher (Shahed-136 OWA precursor / counter-battery drones) on Red_Houbei_1
        var swarm = new SwarmLauncher
        {
            Name = "Red_SwarmLauncher",
            World = world,
            Side = 1,
            LauncherShip = red1,
            SettingsPath = DecoyDroneSettings.OwaDronePath,
            WaveSize = 2,
        };
        red1.AddChild(swarm);
        await Frames(tree, 2);

        RoeEvaluator.ClearOverrides();

        Engine.TimeScale = 10.0;

        // Wait until Red radar holds firm classified tracks on both Blue DDG and CLF Oiler HVU
        await WaitUntil(tree, () =>
            director.Picture.Contacts.Any(c => c.Quality == IntelQuality.FirmTrack && c.EstimatedClass == EstimatedClass.HighValueUnit)
            && director.Picture.Contacts.Count(c => c.Quality == IntelQuality.FirmTrack) >= 2
            && director.Posture == OpforPosture.StrikeCommit,
            maxWallMs: 12000, stepGameSec: 1.0);

        var strikeCmd = new OpforStrikeCommander { Name = "OpforStrikeCommander" };
        world.AddChild(strikeCmd);

        TotStrikePackage scheduledRaid = null;
        OpforContact scheduledTarget = null;
        strikeCmd.StrikePackageScheduled += (pkg, contact) =>
        {
            scheduledRaid ??= pkg;
            scheduledTarget ??= contact;
        };

        // Wait for Red radar to hold firm track on Blue DDG + Oiler and schedule TOT raid
        bool raidScheduled = await WaitUntil(tree, () => scheduledRaid != null, maxWallMs: 12000, stepGameSec: 1.0);
        Check(raidScheduled,
            $"OpforStrikeCommander scheduled live TOT raid (posture={director.Posture}, target={scheduledTarget?.TrackLabel}/{scheduledTarget?.EstimatedClass})");

        if (scheduledRaid != null)
        {
            Check(scheduledTarget?.EstimatedClass == EstimatedClass.HighValueUnit,
                $"live TOT raid prioritized Blue CLF Oiler HVU over DDG escort (target={scheduledTarget?.EstimatedClass})");

            var precursorOrder = scheduledRaid.Orders.FirstOrDefault(o => o.IsDecoyPrecursor);
            var mainOrders = scheduledRaid.Orders.Where(o => !o.IsDecoyPrecursor).ToList();

            Check(precursorOrder != null && Mathf.IsEqualApprox(precursorOrder.ArrivalOffsetSec, -15f, 0.5f),
                $"raid includes precursor drone wave at T{precursorOrder?.ArrivalOffsetSec:0} s ({precursorOrder?.DisplayName})");

            Check(mainOrders.Count >= 2,
                $"raid splits main AShM wave across ≥2 Red shooters (mainOrders={mainOrders.Count})");

            if (mainOrders.Count >= 2)
            {
                Vector3 aim = mainOrders[0].PredictedAimpoint;
                float azA = OpforStrikeCommander.ComputeArrivalAzimuthDeg(mainOrders[0].ShooterPosition, mainOrders[0].Waypoints, aim);
                float azB = OpforStrikeCommander.ComputeArrivalAzimuthDeg(mainOrders[1].ShooterPosition, mainOrders[1].Waypoints, aim);
                float sep = OpforStrikeCommander.AngularSeparationDeg(azA, azB);
                double arrivalSpread = mainOrders.Max(o => o.PredictedArrivalTime) - mainOrders.Min(o => o.PredictedArrivalTime);

                Check(sep >= rules.MultiAxisMinSeparationDeg - 0.5f,
                    $"live 2-axis AShM arrival separation ≥{rules.MultiAxisMinSeparationDeg:0}° (azA={azA:0.0}°, azB={azB:0.0}°, sep={sep:0.0}°)");
                Check(arrivalSpread <= 4.0,
                    $"live 2-axis AShM TOT arrival spread ≤4.0 s (spread={arrivalSpread:0.2} s)");
            }

            // Wait for precursor wave to launch (and verify TotScheduler fires orders)
            bool precursorLaunched = await WaitUntil(tree,
                () => precursorOrder != null && precursorOrder.State == ShooterOrderState.Launched,
                maxWallMs: 12000, stepGameSec: 1.0);
            Check(precursorLaunched,
                $"TotScheduler launched precursor drone wave (launched={precursorOrder?.LaunchedProjectiles.Count ?? 0})");
        }

        // ---------------------------------------------------------------------
        // Part B.2: Blue NMESIS fires & scoots 1.1 km -> Red counter-battery hits empty pad
        // ---------------------------------------------------------------------
        Vector3 padPos = new(-18_000f, 2f, 20_000f);
        Vector3 scootedPos = padPos + new Vector3(1100f, 0f, 0f);

        // Position a dedicated Red coastal/ship drone launcher 3.5 km from padPos for fast counter-battery verification
        var redCbShip = SpawnShip(world, "Red_CB_Launcher", side: 1, padPos + new Vector3(-3500f, 0f, 0f),
            length: 43f, beam: 12f, withRadar: false, modelPath: LcsModel);
        // Move SwarmLauncher onto redCbShip so CB launches from 3.5 km away (~67 s flight = ~6.7 s wall time at x10)
        swarm.LauncherShip = redCbShip;
        swarm.Reparent(redCbShip, keepGlobalTransform: false);

        var jltv = new JltvVehicle { Name = "Blue_JLTV_C2", Side = 0, World = world };
        var nmesis = new NmesisVehicle { Name = "Blue_NMESIS_1", Side = 0, World = world };
        world.AddChild(jltv);
        world.AddChild(nmesis);
        await Frames(tree, 2);

        jltv.GlobalPosition = padPos + new Vector3(15f, 0f, 0f);
        nmesis.GlobalPosition = padPos;

        // Blue NMESIS fires a BOL NSM from padPos
        bool nmesisFired = nmesis.QueueFireMission(null, 1, null, null, MissileLaunchMode.Bol, Vector3.Right, 3000f, 40_000f);
        Check(nmesisFired, "Blue NMESIS fired NSM from EABO launch pad");

        // Red honestly observes the boost-phase LaunchDatum at padPos (NOT NMESIS's future position)
        director.Picture.ReportLaunchDatum(padPos, observedBearingDeg: 90f,
            timestampSec: director.SimClockSec, errorM: 40f, estimatedClass: EstimatedClass.EaboSite);

        // Blue NMESIS immediately scoots 1.1 km away from the launch pad!
        nmesis.GlobalPosition = scootedPos;
        jltv.GlobalPosition = scootedPos + new Vector3(15f, 0f, 0f);

        TotStrikePackage cbPkg = null;
        Vector3 cbRecordedAim = Vector3.Zero;
        strikeCmd.CounterBatteryScheduled += (pkg, _, aim) =>
        {
            cbPkg ??= pkg;
            cbRecordedAim = aim;
        };

        bool cbScheduled = await WaitUntil(tree, () => cbPkg != null, maxWallMs: 8000, stepGameSec: 0.5);
        float cbAimErr = ((cbRecordedAim - padPos) with { Y = 0f }).Length();
        Check(cbScheduled && cbAimErr < 1f,
            $"OpforStrikeCommander scheduled counter-battery on recorded pad coords (err={cbAimErr:0.0} m)");

        Vector3? firstImpactPos = null;
        bool hookAttached = false;
        bool cbImpacted = await WaitUntil(tree, () =>
        {
            if (cbPkg == null) return false;
            if (!hookAttached)
            {
                foreach (var o in cbPkg.Orders)
                {
                    foreach (var proj in o.LaunchedProjectiles)
                    {
                        if (proj is DecoyDrone dd)
                        {
                            dd.Impact += (_, at, _) => firstImpactPos ??= at;
                            hookAttached = true;
                        }
                    }
                }
            }
            return firstImpactPos.HasValue;
        }, maxWallMs: 20_000, stepGameSec: 1.0);

        float impactToPadM = firstImpactPos.HasValue
            ? ((firstImpactPos.Value - padPos) with { Y = 0f }).Length()
            : float.MaxValue;
        float impactToNmesisM = firstImpactPos.HasValue
            ? ((firstImpactPos.Value - nmesis.GlobalPosition) with { Y = 0f }).Length()
            : 0f;

        Check(cbImpacted && impactToPadM < 100f && impactToNmesisM > 800f && !nmesis.Destroyed,
            $"Red counter-battery OWA drone impacted empty launch pad (padDist={impactToPadM:0} m, movedNmesisDist={impactToNmesisM:0} m, nmesisAlive={!nmesis.Destroyed})");

        RoeEvaluator.ClearOverrides();
        world.QueueFree();
        await Frames(tree, 2);
    }

    private static Ship SpawnShip(Node world, string name, int side, Vector3 pos, float length, float beam, bool withRadar, string modelPath)
    {
        var ship = new Ship
        {
            Name = name,
            Side = side,
            ModelPath = modelPath,
            Length = length,
            Beam = beam,
            Speed = 0f,
            Position = pos,
            MobilityPath = WarshipMob,
            RadarPath = withRadar ? WarshipRadar : "",
        };
        world.AddChild(ship);
        return ship;
    }

    private static void AttachNsmLauncher(Node world, Ship ship)
    {
        var nsm = new NsmLauncher
        {
            Name = "NsmLauncher",
            Ship = ship,
            World = world,
            WeaponSettings = NsmSettings.Default,
        };
        ship.AddChild(nsm);
        if (nsm.Cells.Count == 0)
        {
            for (int k = 1; k <= 4; k++)
            {
                var mouth = new Node3D { Name = $"Cell_{k}", Position = new Vector3(0f, 6f, -6f) };
                ship.AddChild(mouth);
                nsm.Cells.Add(new NsmLauncher.Cell { Launcher = "YJ", Index = k, Mouth = mouth });
            }
        }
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
