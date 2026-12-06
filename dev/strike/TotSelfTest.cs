using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using NavalWargame.Sensors.Link;
using NavalWargame.Sensors.Radar;
using NavalWargame.Ships;
using NavalWargame.Ships.Orders;
using NavalWargame.Weapons;
using NavalWargame.Weapons.Decoys;
using NavalWargame.Weapons.Doctrine;
using NavalWargame.Weapons.Sm6;
using NavalWargame.Weapons.Strike;
using NavalWargame.World;

namespace NavalWargame.Dev.Strike;

/// <summary>
/// Headless verification for Kill-Web Phase 5 (Multi-Platform TOT Strike Packages, Staged Numbered Fire Missions,
/// and AAWC Screen Sector Doctrine):
///   --tot-selftest  runs Part A (pure math: staggered TOT, -15 s MALD precursor, moving-target lead, staged/simultaneous/cancel,
///                   AawcSectorDoctrine wraparound &amp; 12 nm override) and Part B (live LCS-2 + DDG-51 TOT strike + 2-DDG sector split).
/// </summary>
public static class TotSelfTest
{
    private const string DdgModel = "res://assets/ships/ddg51/ddg51.gltf";
    private const string LcsModel = "res://assets/ships/lcs2/lcs2.gltf";
    private const string WarshipHull = "res://ships/hulls/placeholder_warship/placeholder_warship_hull.tres";
    private static readonly Vector3 Off = new(310_000f, 0f, 310_000f);

    private static int _failed;

    public static void Run(SceneTree tree) => _ = RunAsync(tree);

    private static async Task RunAsync(SceneTree tree)
    {
        _failed = 0;
        var scheduler = new TotScheduler();

        try
        {
            // ================================================================= PART A: Pure Math
            GD.Print("--- A: Pure TOT math, MALD precursor, staged/simultaneous modes, AAWC sector doctrine ---");

            Vector3 targetPt = Vector3.Zero;
            var pkg = scheduler.CreateStagedPackage(null, StrikeCoordinationMode.TimeOnTarget, bufferSec: 2.0f);
            pkg.FallbackTargetPoint = targetPt;

            var s1 = pkg.AddOrder(new ShooterOrder
            {
                Label = "LCS_25km",
                PositionOverride = new Vector3(0f, 5f, 25_000f),
                CruiseSpeedOverrideMps = 260f,
                LaunchPrepOverrideSec = 5f,
            });
            var s2 = pkg.AddOrder(new ShooterOrder
            {
                Label = "DDG_45km",
                PositionOverride = new Vector3(45_000f, 5f, 0f),
                CruiseSpeedOverrideMps = 290f,
                LaunchPrepOverrideSec = 5f,
            });
            var s3 = pkg.AddOrder(new ShooterOrder
            {
                Label = "P8_70km",
                PositionOverride = new Vector3(-70_000f, 800f, 0f),
                CruiseSpeedOverrideMps = 340f,
                LaunchPrepOverrideSec = 1f,
            });
            var mald = pkg.AddOrder(new ShooterOrder
            {
                Label = "MALD_Precursor",
                PositionOverride = new Vector3(30_000f, 120f, 10_000f),
                DecoySettings = DecoyDroneSettings.CreateMaldDefaults(),
                ArrivalOffsetSec = -15f,
            });

            pkg.ComputeSchedule(now: 100.0);

            double spreadMain = Math.Max(s1.PredictedArrivalTime, Math.Max(s2.PredictedArrivalTime, s3.PredictedArrivalTime))
                              - Math.Min(s1.PredictedArrivalTime, Math.Min(s2.PredictedArrivalTime, s3.PredictedArrivalTime));
            double maldDelta = pkg.TotTime - mald.PredictedArrivalTime;
            Check(pkg.MissionLabel == "Fire Mission 01" && spreadMain <= 0.5 && s3.LaunchAtTime < s2.LaunchAtTime && s2.LaunchAtTime < s1.LaunchAtTime,
                $"3 shooters (25/45/70 km, 260/290/340 m/s) staggered cleanly (launch t={s3.LaunchAtTime:0.0}/{s2.LaunchAtTime:0.0}/{s1.LaunchAtTime:0.0} s, arrival spread={spreadMain:0.00} s)");
            Check(Math.Abs(maldDelta - 15.0) <= 0.5,
                $"MALD precursor (-15 s offset) arrives {maldDelta:0.0} s before main TOT");

            // Iterative moving-target lead
            var movingTrack = new RadarTrack
            {
                Number = 99,
                Side = 0,
                State = TrackState.Firm,
                Category = TrackCategory.Surface,
                Quality = 0.9f,
                Position = Vector3.Zero,
                Velocity = new Vector3(15f, 0f, 0f), // moving east at 15 m/s
                Error = 200f,
                LastUpdate = TrackFiles.Now,
            };
            var pkgLead = new TotStrikePackage { TargetTrack = movingTrack, BufferSec = 2f };
            var leadOrd = pkgLead.AddOrder(new ShooterOrder
            {
                PositionOverride = new Vector3(0f, 5f, 29_000f),
                CruiseSpeedOverrideMps = 290f,
                LaunchPrepOverrideSec = 0f,
            });
            pkgLead.ComputeSchedule(0.0);
            Check(leadOrd.PredictedAimpoint.X > 1200f,
                $"Moving-target iterative lead shifts aimpoint east (+X={leadOrd.PredictedAimpoint.X:0} m for 15 m/s target)");

            // SimultaneousLaunch mode + per-order cancel + whole-mission scrap
            var pkgSim = scheduler.CreateStagedPackage(null, StrikeCoordinationMode.SimultaneousLaunch);
            pkgSim.FallbackTargetPoint = targetPt;
            var simA = pkgSim.AddOrder(new ShooterOrder { PositionOverride = new Vector3(0f, 5f, 20_000f), CruiseSpeedOverrideMps = 290f, LaunchPrepOverrideSec = 5f });
            var simB = pkgSim.AddOrder(new ShooterOrder { PositionOverride = new Vector3(40_000f, 5f, 0f), CruiseSpeedOverrideMps = 290f, LaunchPrepOverrideSec = 5f });
            pkgSim.ComputeSchedule(50.0);
            bool simSameLaunch = Math.Abs(simA.LaunchAtTime - 50.0) < 0.01 && Math.Abs(simB.LaunchAtTime - 50.0) < 0.01;
            scheduler.CancelOrder(pkgSim, simA);
            scheduler.ScrapPackage(pkgSim);
            Check(simSameLaunch && simA.State == ShooterOrderState.Cancelled && pkgSim.State == StrikePackageState.Cancelled,
                $"SimultaneousLaunch fires all at Execute (t=50s), CancelOrder & ScrapPackage cancel cleanly");

            // AawcSectorDoctrine: wraparound, 12 nm override, class filter
            var sec = new AawcSectorDoctrine
            {
                SectorEnabled = true,
                SectorCenterDeg = 350f,
                SectorHalfWidthDeg = 30f, // covers 320°..020°
                EngageAsbm = false,
                SelfDefenseOverrideNm = 12f,
            };
            Vector3 escortPos = Vector3.Zero;
            bool inWrapEast = sec.CoversPoint(escortPos, 0f, new Vector3(Mathf.Sin(Mathf.DegToRad(10f)) * 40_000f, 20f, -Mathf.Cos(Mathf.DegToRad(10f)) * 40_000f), ThreatCategory.Supersonic);
            bool inWrapWest = sec.CoversPoint(escortPos, 0f, new Vector3(Mathf.Sin(Mathf.DegToRad(330f)) * 40_000f, 20f, -Mathf.Cos(Mathf.DegToRad(330f)) * 40_000f), ThreatCategory.Supersonic);
            bool outSouth = sec.CoversPoint(escortPos, 0f, new Vector3(0f, 20f, 40_000f), ThreatCategory.Supersonic);
            bool asbmFarBlocked = sec.CoversPoint(escortPos, 0f, new Vector3(0f, 5000f, -40_000f), ThreatCategory.HighDiver);
            bool selfDefOverride = sec.CoversPoint(escortPos, 0f, new Vector3(0f, 20f, 18_000f), ThreatCategory.HighDiver); // ~9.7 nm south, outside sector & ASBM off -> still allowed!
            Check(inWrapEast && inWrapWest && !outSouth && !asbmFarBlocked && selfDefOverride,
                $"AawcSectorDoctrine: 350°±30° wraparound (010°={inWrapEast}, 330°={inWrapWest}, 180°={outSouth}), ASBM filter ({!asbmFarBlocked}), 12 nm override ({selfDefOverride})");

            // ================================================================= PART B: Live Package & Sector Split
            GD.Print("--- B: Live LCS-2 (25 km S) + DDG-51 (40 km E) TOT Package & 2-DDG AAWC Sector Split ---");
            var world = new Node3D { Name = "TotTestWorld", Position = Off };
            tree.Root.AddChild(world);

            var redTarget = new Ship
            {
                Name = "Red_Target",
                Side = 1,
                ModelPath = DdgModel,
                HullClassPath = WarshipHull,
                Length = 155.3f,
                Beam = 20.1f,
                Speed = 0f,
                Position = Vector3.Zero,
            };
            var lcs = new Ship
            {
                Name = "LCS_South",
                Side = 0,
                ModelPath = LcsModel,
                HullClassPath = WarshipHull,
                Length = 127.4f,
                Beam = 31.6f,
                Speed = 0f,
                Position = new Vector3(0f, 0f, 25_000f), // 25 km south
            };
            var ddgStrike = new Ship
            {
                Name = "DDG_East",
                Side = 0,
                ModelPath = DdgModel,
                HullClassPath = WarshipHull,
                Length = 155.3f,
                Beam = 20.1f,
                Speed = 0f,
                Position = new Vector3(40_000f, 0f, 0f), // 40 km east
            };
            world.AddChild(redTarget);
            world.AddChild(lcs);
            world.AddChild(ddgStrike);
            await Frames(tree, 3);

            var lcsNsm = new NsmLauncher { Name = "NsmLauncher", Ship = lcs, World = world, WeaponSettings = NsmSettings.Default };
            var ddgNsm = new NsmLauncher { Name = "NsmLauncher", Ship = ddgStrike, World = world, WeaponSettings = NsmSettings.Harpoon };
            lcs.AddChild(lcsNsm);
            ddgStrike.AddChild(ddgNsm);
            await Frames(tree, 2);

            // Ensure DDG has at least 2 cells if model doesn't have NSM_S/P racks
            if (ddgNsm.Cells.Count == 0)
            {
                for (int k = 1; k <= 4; k++)
                {
                    var mouth = new Node3D { Name = $"Cell_{k}", Position = new Vector3(0f, 8f, -10f) };
                    ddgStrike.AddChild(mouth);
                    ddgNsm.Cells.Add(new NsmLauncher.Cell { Launcher = "Mk141", Index = k, Mouth = mouth });
                }
            }

            var liveTrack = new RadarTrack
            {
                Number = 71,
                Side = 0,
                State = TrackState.Firm,
                Category = TrackCategory.Surface,
                Quality = 0.95f,
                Position = redTarget.GlobalPosition,
                Velocity = Vector3.Zero,
                Error = 100f,
                LastUpdate = TrackFiles.Now,
            };

            var liveSched = new TotScheduler();
            var livePkg = liveSched.CreateStagedPackage(liveTrack, StrikeCoordinationMode.TimeOnTarget, bufferSec: 1.5f);
            var ordLcs = livePkg.AddOrder(new ShooterOrder { Ship = lcs, ExplicitNsmLauncher = lcsNsm, WeaponSettings = NsmSettings.Default, SalvoCount = 1 });
            var ordDdg = livePkg.AddOrder(new ShooterOrder { Ship = ddgStrike, ExplicitNsmLauncher = ddgNsm, WeaponSettings = NsmSettings.Harpoon, SalvoCount = 1 });
            var ordMald = livePkg.AddOrder(new ShooterOrder { Ship = ddgStrike, DecoySettings = DecoyDroneSettings.CreateMaldDefaults(), SalvoCount = 1, ArrivalOffsetSec = -15f });

            double lcsLaunchT = -1, ddgLaunchT = -1, maldLaunchT = -1;
            liveSched.OrderLaunched += (_, o) =>
            {
                if (o == ordLcs) lcsLaunchT = liveSched.Now;
                if (o == ordDdg) ddgLaunchT = liveSched.Now;
                if (o == ordMald) maldLaunchT = liveSched.Now;
            };

            liveSched.ExecutePackage(livePkg);

            // Step scheduler in x12 time until both main salvos launch and reach target vicinity
            Engine.TimeScale = 12.0;
            double lcsArrT = -1, ddgArrT = -1;
            double simElapsed = 0;
            ulong guard = Time.GetTicksMsec() + 30000;
            while (simElapsed < 170.0 && Time.GetTicksMsec() < guard)
            {
                await Frames(tree, 1);
                float dt = (float)tree.Root.GetProcessDeltaTime();
                simElapsed += dt;
                liveSched.Tick(dt, world);

                if (lcsArrT < 0 && ordLcs.LaunchedProjectiles.Count > 0)
                {
                    var m = ordLcs.LaunchedProjectiles[0];
                    if (!GodotObject.IsInstanceValid(m) || m.GlobalPosition.DistanceTo(redTarget.GlobalPosition) < 1200f)
                        lcsArrT = liveSched.Now;
                }
                if (ddgArrT < 0 && ordDdg.LaunchedProjectiles.Count > 0)
                {
                    var m = ordDdg.LaunchedProjectiles[0];
                    if (!GodotObject.IsInstanceValid(m) || m.GlobalPosition.DistanceTo(redTarget.GlobalPosition) < 1200f)
                        ddgArrT = liveSched.Now;
                }
                if (lcsArrT > 0 && ddgArrT > 0) break;
            }

            double arrSpread = (lcsArrT > 0 && ddgArrT > 0) ? Math.Abs(lcsArrT - ddgArrT) : 999.0;
            Check(maldLaunchT >= 0 && ddgLaunchT >= 0 && lcsLaunchT > ddgLaunchT + 30.0,
                $"Staggered live launches: MALD t={maldLaunchT:0.0}s, DDG (40km) t={ddgLaunchT:0.0}s, LCS (25km) t={lcsLaunchT:0.0}s");
            Check(arrSpread < 3.0,
                $"Simultaneous TOT arrival window: LCS t={lcsArrT:0.0}s, DDG t={ddgArrT:0.0}s (spread={arrSpread:0.2}s < 3.0s)");

            // ---- Live 2-DDG AAWC Sector Split (000°-180° East vs 180°-360° West + 12 nm override)
            Engine.TimeScale = 1.0;
            Sm6VlsLauncher.ClearFleetState();
            AawcSectorDoctrine.ClearAll();

            var ddgEast = new Ship { Name = "DDG_SectorEast", Side = 0, ModelPath = DdgModel, HullClassPath = WarshipHull, Length = 155.3f, Beam = 20.1f, Position = new Vector3(0f, 0f, 60_000f) };
            var ddgWest = new Ship { Name = "DDG_SectorWest", Side = 0, ModelPath = DdgModel, HullClassPath = WarshipHull, Length = 155.3f, Beam = 20.1f, Position = new Vector3(200f, 0f, 60_000f) };
            world.AddChild(ddgEast);
            world.AddChild(ddgWest);
            await Frames(tree, 2);

            var vlsEast = new Sm6VlsLauncher { Name = "Sm6Vls", Ship = ddgEast, World = world };
            var vlsWest = new Sm6VlsLauncher { Name = "Sm6Vls", Ship = ddgWest, World = world };
            ddgEast.AddChild(vlsEast);
            ddgWest.AddChild(vlsWest);
            await Frames(tree, 2);

            var docEast = AawcSectorDoctrine.For(ddgEast);
            docEast.SectorEnabled = true; docEast.SectorCenterDeg = 90f; docEast.SectorHalfWidthDeg = 90f; // 000°-180°
            var docWest = AawcSectorDoctrine.For(ddgWest);
            docWest.SectorEnabled = true; docWest.SectorCenterDeg = 270f; docWest.SectorHalfWidthDeg = 90f; // 180°-360°

            // Threat east at 35 km
            var thEast = Missile.CreateInFlight(ddgEast.GlobalPosition + new Vector3(35_000f, 200f, 0f), Vector3.Left, 600f);
            thEast.LaunchSide = 1; thEast.Target = ddgEast;
            world.AddChild(thEast);
            var trEast = new Track { Threat = thEast, Position = thEast.GlobalPosition, Velocity = thEast.Velocity, Speed = 600f, Range = 35_000f };

            // Threat west at 35 km
            var thWest = Missile.CreateInFlight(ddgEast.GlobalPosition + new Vector3(-35_000f, 200f, 0f), Vector3.Right, 600f);
            thWest.LaunchSide = 1; thWest.Target = ddgWest;
            world.AddChild(thWest);
            var trWest = new Track { Threat = thWest, Position = thWest.GlobalPosition, Velocity = thWest.Velocity, Speed = 600f, Range = 35_000f };

            // Threat west at 10 nm (18.5 km — inside 12 nm self-defense override!)
            var thClose = Missile.CreateInFlight(ddgEast.GlobalPosition + new Vector3(-18_500f, 200f, 0f), Vector3.Right, 600f);
            thClose.LaunchSide = 1; thClose.Target = ddgEast;
            world.AddChild(thClose);
            var trClose = new Track { Threat = thClose, Position = thClose.GlobalPosition, Velocity = thClose.Velocity, Speed = 600f, Range = 18_500f };

            Check(vlsEast.CanEngage(trEast) && !vlsWest.CanEngage(trEast),
                $"East threat (35 km): East DDG engages ({vlsEast.CanEngage(trEast)}), West DDG holds ({!vlsWest.CanEngage(trEast)})");
            Check(!vlsEast.CanEngage(trWest) && vlsWest.CanEngage(trWest),
                $"West threat (35 km): West DDG engages ({vlsWest.CanEngage(trWest)}), East DDG holds ({!vlsEast.CanEngage(trWest)})");
            Check(vlsEast.CanEngage(trClose),
                $"West threat inside 12 nm (18.5 km): East DDG self-defense override engages ({vlsEast.CanEngage(trClose)})");

            // ---- Part C: 2-LCS combined TOT with dog-leg waypoints + Harpoon Pop-Up hit check
            GD.Print("--- C: 2-LCS combined TOT with dog-leg waypoints (NSM + Harpoon Pop-Up) ---");
            var redC = new Ship
            {
                Name = "Red_PopUpTarget",
                Side = 1,
                ModelPath = DdgModel,
                HullClassPath = WarshipHull,
                Length = 155.3f,
                Beam = 20.1f,
                Speed = 0f,
                Position = new Vector3(0f, 0f, -15_000f),
            };
            var lcsNsmC = new Ship
            {
                Name = "LCS_NsmWp",
                Side = 0,
                ModelPath = LcsModel,
                HullClassPath = WarshipHull,
                Length = 127.4f,
                Beam = 31.6f,
                Speed = 0f,
                Position = new Vector3(400f, 0f, 0f),
            };
            var lcsHarpC = new Ship
            {
                Name = "LCS_HarpWp",
                Side = 0,
                ModelPath = LcsModel,
                HullClassPath = WarshipHull,
                Length = 127.4f,
                Beam = 31.6f,
                Speed = 0f,
                Position = new Vector3(-400f, 0f, 0f),
            };
            world.AddChild(redC);
            world.AddChild(lcsNsmC);
            world.AddChild(lcsHarpC);
            await Frames(tree, 2);
            if (redC.GetNodeOrNull<Weapons.Nulka.NulkaLauncher>("NulkaLauncher") is { } redNulka)
                redNulka.Enabled = false; // test pure Harpoon Pop-Up impact without Red Nulka seduction

            var lnNsmC = new NsmLauncher { Name = "NsmLauncher", Ship = lcsNsmC, World = world, WeaponSettings = NsmSettings.Default };
            var lnHarpC = new NsmLauncher { Name = "NsmLauncher", Ship = lcsHarpC, World = world, WeaponSettings = NsmSettings.Harpoon };
            lcsNsmC.AddChild(lnNsmC);
            lcsHarpC.AddChild(lnHarpC);
            await Frames(tree, 2);

            var trackC = new RadarTrack
            {
                Number = 72,
                Side = 0,
                State = TrackState.Firm,
                Category = TrackCategory.Surface,
                Quality = 0.95f,
                Position = redC.GlobalPosition,
                Velocity = Vector3.Zero,
                Error = 80f,
                LastUpdate = TrackFiles.Now,
            };

            var schedC = new TotScheduler();
            var pkgC = schedC.CreateStagedPackage(trackC, StrikeCoordinationMode.TimeOnTarget, bufferSec: 1.0f);
            var ordNsmC = pkgC.AddOrder(new ShooterOrder
            {
                Ship = lcsNsmC,
                ExplicitNsmLauncher = lnNsmC,
                WeaponSettings = NsmSettings.Default,
                SalvoCount = 1,
                TerminalProfile = MissileTerminalProfile.SeaSkim,
            });
            ordNsmC.Waypoints.Add(redC.GlobalPosition + new Vector3(4000f, 0f, 7500f)); // 4 km east dog-leg

            var ordHarpC = pkgC.AddOrder(new ShooterOrder
            {
                Ship = lcsHarpC,
                ExplicitNsmLauncher = lnHarpC,
                WeaponSettings = NsmSettings.Harpoon,
                SalvoCount = 1,
                TerminalProfile = MissileTerminalProfile.PopUp,
                GuidanceMode = MissileGuidanceMode.FireAndForget,
            });
            ordHarpC.Waypoints.Add(redC.GlobalPosition + new Vector3(-4000f, 0f, 7500f)); // 4 km west dog-leg

            schedC.ExecutePackage(pkgC);

            Engine.TimeScale = 10.0;
            float nsmMaxX = float.MinValue, harpMinX = float.MaxValue;
            bool nsmHit = false, harpHit = false;
            Missile mNsm = null, mHarp = null;
            double tC = 0;
            ulong guardC = Time.GetTicksMsec() + 25000;
            while (tC < 100.0 && Time.GetTicksMsec() < guardC)
            {
                await Frames(tree, 1);
                float dt = (float)tree.Root.GetProcessDeltaTime();
                tC += dt;
                schedC.Tick(dt, world);

                if (mNsm == null && ordNsmC.LaunchedProjectiles.Count > 0 && ordNsmC.LaunchedProjectiles[0] is Missile mn)
                    mNsm = mn;
                if (mHarp == null && ordHarpC.LaunchedProjectiles.Count > 0 && ordHarpC.LaunchedProjectiles[0] is Missile mh)
                    mHarp = mh;

                if (mNsm != null)
                {
                    if (GodotObject.IsInstanceValid(mNsm) && mNsm.IsInsideTree())
                        nsmMaxX = Mathf.Max(nsmMaxX, mNsm.GlobalPosition.X - redC.GlobalPosition.X);
                    if (mNsm.StruckShip == redC) nsmHit = true;
                }
                if (mHarp != null)
                {
                    if (GodotObject.IsInstanceValid(mHarp) && mHarp.IsInsideTree())
                        harpMinX = Mathf.Min(harpMinX, mHarp.GlobalPosition.X - redC.GlobalPosition.X);
                    if (mHarp.StruckShip == redC) harpHit = true;
                }
                if (nsmHit && harpHit) break;
            }

            Check(nsmMaxX > 2500f && harpMinX < -2500f,
                $"Both staged LCS salvos followed their dog-leg waypoints (NSM max +X={nsmMaxX:0} m, Harpoon min -X={harpMinX:0} m)");
            Check(nsmHit && harpHit,
                $"Both NSM (hit={nsmHit}) and Pop-Up Harpoon (hit={harpHit}) struck Red target without overflying");

            world.QueueFree();
            await Frames(tree, 2);
        }
        catch (Exception ex)
        {
            _failed++;
            GD.PrintErr($"TOT SELFTEST EXCEPTION: {ex}");
        }
        finally
        {
            Engine.TimeScale = 1.0;
            Sm6VlsLauncher.ClearFleetState();
            AawcSectorDoctrine.ClearAll();
        }

        GD.Print(_failed == 0 ? "TOT SELFTEST PASS" : $"TOT SELFTEST FAILED ({_failed})");
        GameQuit.Request(tree, _failed == 0 ? 0 : 1);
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
