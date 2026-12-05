using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using NavalWargame.Aircraft;
using NavalWargame.Dev.Tuning;
using NavalWargame.Sensors.Radar;
using NavalWargame.Ships;
using NavalWargame.Weapons;
using NavalWargame.World;

namespace NavalWargame.Dev.Nsm;

/// <summary>
/// Headless self-test for the Boeing P-8A Poseidon, AN/APY-10 over-the-horizon radar, RTS Move &amp; Combat Patrol Box
/// orders (Ship + Aircraft), and P-8 firing-angle manoeuvre before releasing air-launched AGM-84D Harpoons.
/// Run with: --headless --path . res://dev/tuning/tuning_preview.tscn -- --p8-selftest
/// </summary>
public static class P8SelfTest
{
    public static void Run(SceneTree tree)
    {
        var fails = new List<string>();
        void Check(bool ok, string msg)
        {
            if (ok) GD.Print($"  [PASS] {msg}");
            else { GD.PrintErr($"  [FAIL] {msg}"); fails.Add(msg); }
        }

        GD.Print("=== P8SelfTest ===");
        TrackFiles.Clear();
        RadarModel.Rng.Seed = 2026;
        var world = new Node3D { Name = "P8TestWorld" };
        tree.Root.AddChild(world);

        try
        {
            // 1. Spawn P-8A Poseidon at 850 m altitude with AN/APY-10 radar and 4 Harpoons
            var p8 = new Aircraft.Aircraft
            {
                Name = "P8_Test",
                Side = 0,
                World = world,
                Position = new Vector3(0f, 850f, 0f),
            };
            world.AddChild(p8);
            p8.SetHeadingImmediate(180f); // facing South (-Z is North, +Z is South)
            Check(p8.Launcher != null && p8.Launcher.ReadyCount == 4, $"P-8A starts with 4 ready AGM-84D Harpoons (got {p8.Launcher?.ReadyCount})");
            Check(p8.RadarSet != null && p8.RadarSet.ShortName == "AN/APY-10", $"P-8A loads AN/APY-10 radar ({p8.RadarSet?.ShortName})");

            // 1b. Tuning-screen settings files are the live source of these numbers
            Check(p8.Settings.ResourcePath == AircraftSettings.P8Path, $"P-8A reads its numbers from {AircraftSettings.P8Path} ({p8.Settings.ResourcePath})");
            Check(RouteRules.Load().ResourcePath == RouteRules.Path, "route warnings read from route_rules.tres");
            Check(Ships.Orders.RtsOrderRules.Load().ResourcePath == Ships.Orders.RtsOrderRules.Path, "ship orders read from rts_order_rules.tres");
            Check(NsmSettings.Harpoon.AirDropTime > 0f, $"Harpoon air-drop time read from harpoon_settings.tres ({NsmSettings.Harpoon.AirDropTime:0.00} s)");
            {
                var model = new Node3D { Name = "RigTestModel" };
                var mount = new Node3D { Name = "Mk45" };
                model.AddChild(mount);
                mount.AddChild(new Node3D { Name = "Mk45_Train" });
                var rig = new ModelRig { Model = model, MountsDir = "res://ships/mounts/ddg51/" };
                world.AddChild(model);
                world.AddChild(rig);
                bool found = rig.Mounts.TryGetValue("Mk45", out var mk45);
                Check(found && mk45.Settings != null && Mathf.IsEqualApprox(mk45.L.ElevMin, mk45.Settings.ElevMin),
                    $"DDG-51 Mk 45 limits come from ships/mounts/ddg51/mk45.tres (elev {mk45?.L.ElevMin:0}..{mk45?.L.ElevMax:0} deg)");
                if (found && mk45.Settings != null)
                {
                    float old = mk45.Settings.TrainSpeed;
                    mk45.Settings.TrainSpeed = 77f;   // what the Tuning screen does
                    rig._Process(0.016);
                    Check(Mathf.IsEqualApprox(mk45.L.TrainSpeed, 77f), $"editing the mount file applies live (train speed {mk45.L.TrainSpeed:0} deg/s)");
                    mk45.Settings.TrainSpeed = old;
                }
                rig.QueueFree();
                model.QueueFree();
            }

            // 2. Spawn enemy warship 42 km to the North (well over surface horizon, inside P-8's ~138 km horizon)
            var enemy = new Ship
            {
                Name = "EnemyCruiser",
                Side = 1,
                Position = new Vector3(0f, 0f, -42000f),
                HeadingDeg = 90f,
                Speed = 8f,
                Length = 150f,
                Beam = 20f,
                RadarPath = "res://sensors/radar/classes/lcs2_radar.tres",
            };
            world.AddChild(enemy);

            // Step 12 s so AN/APY-10 scans multiple times and builds a Firm track at 42 km
            p8.OrderPatrolBox(new Vector3(-4000f, 0f, -4000f), new Vector3(4000f, 0f, 4000f));
            Check(p8.PatrolBox.HasValue && p8.MissionStatus == "SURFACE PATROL", $"P-8A entered Surface Patrol Box ({p8.MissionStatus})");
            for (int i = 0; i < 240; i++) // 12 s at 20 Hz
            {
                p8._Process(0.05);
                enemy._Process(0.05);
            }
            var track = TrackFiles.Find(0, enemy);
            Check(track != null && track.Hits >= 2, $"AN/APY-10 detected enemy at 42 km over the horizon (hits={track?.Hits ?? 0})");

            // 3. Ship RTS Move Order & Combat Patrol Box
            var friendlyShip = new Ship
            {
                Name = "LCS_RTS",
                Side = 0,
                Position = new Vector3(2000f, 0f, 2000f),
                HeadingDeg = 180f,
                Speed = 10f,
                MobilityPath = "res://ships/mobility/lcs2_mobility.tres",
            };
            world.AddChild(friendlyShip);
            friendlyShip.OrderMoveTo(new Vector3(2000f, 0f, -6000f));
            Check(friendlyShip.MoveTarget.HasValue && friendlyShip.MissionStatus == "TRANSITING", "Ship accepted RTS Move Order");
            float hdgBefore = friendlyShip.CurrentHeadingDeg;
            for (int i = 0; i < 150; i++) friendlyShip._Process(0.1); // 15 s
            Check(Mathf.Abs(friendlyShip.CurrentHeadingDeg - hdgBefore) > 10f, $"Ship steers toward MoveTarget (hdg {hdgBefore:0}° -> {friendlyShip.CurrentHeadingDeg:0}°)");

            friendlyShip.OrderPatrolBox(new Vector3(0f, 0f, 0f), new Vector3(3000f, 0f, 3000f));
            Check(friendlyShip.PatrolBox.HasValue && friendlyShip.MissionStatus == "PATROL BOX", "Ship accepted Combat Patrol Box order");

            // 4. P-8A Firing-Angle Manoeuvre + Air-Launched Pop-Up Harpoon Full Flight to Hit
            // Move enemy to 10 km North so we can verify full air-drop -> smooth sea-skim flare -> Pop-Up climb/dive -> HIT!
            enemy.GlobalPosition = new Vector3(0f, 0f, -10000f);
            p8.GlobalPosition = new Vector3(0f, 850f, 0f);
            p8.SetHeadingImmediate(180f);
            // Refresh track at 10 km
            TrackFiles.Report(0, RadarEcho.For(enemy), new RadarReturn { Db = 22f, Range = 10000f, CrossSection = 1000f, Blocked = "" },
                enemy.GlobalPosition, 30f, "AN/APY-10", null, p8);
            track = TrackFiles.Find(0, enemy);
            if (track != null)
            {
                var fm = p8.Launcher.QueueRbl(track, 1, Array.Empty<Vector3>(), MissileTerminalProfile.PopUp, homeOnJam: false, seekerOnDistance: 4500f);
                Check(fm != null && p8.PendingFire != null, "P-8A queued RBL Pop-Up Harpoon fire mission");
                p8._Process(0.05);
                Check(p8.Launcher.ReadyCount == 4 && p8.MissionStatus == "ALIGNING FIRE ANGLE",
                    $"P-8A holds fire while turning onto firing heading ({p8.MissionStatus}, ready={p8.Launcher.ReadyCount})");

                // Simulate up to 20 s for P-8 to turn ~180° at 16 deg/s (~11.25 s) and drop the Harpoon
                for (int i = 0; i < 400 && p8.PendingFire != null; i++)
                {
                    p8._Process(0.05);
                    enemy._Process(0.05);
                }
                Check(p8.PendingFire == null && p8.Launcher.ReadyCount == 3 && fm.FiredMissiles.Count == 1,
                    $"P-8A aligned, dropped AGM-84D Harpoon, and resumed patrol (ready={p8.Launcher.ReadyCount}, status={p8.MissionStatus})");

                if (fm.FiredMissiles.Count == 1)
                {
                    var m = fm.FiredMissiles[0];
                    bool hitEnemy = false;
                    float maxPopApex = 0f;
                    m.Impact = (ms, at, d, hit) => { hitEnemy = hit && (ms.StruckShip == enemy || ms.LockedShip == enemy); };
                    Check(m.Phase == "drop" && m.GlobalPosition.Y > 500f, $"Air-launched Harpoon detaches in free-fall drop phase ({m.Phase}, alt={m.GlobalPosition.Y:0} m)");
                    // Step 1.2 s so gravity separation completes and J402 turbojet ignites into cruise
                    for (int i = 0; i < 24; i++) { m._Process(0.05); enemy._Process(0.05); }
                    Check(m.Phase == "cruise" && !m.EmittingRadar, $"After safe drop clearance, J402 turbojet ignites into cruise with seeker still OFF (phase={m.Phase}, emitting={m.EmittingRadar})");
                    // Step remaining flight (up to 65 s) to verify clean flare (no early splash), Pop-Up climb & dive, and HIT!
                    bool dippedLow = false;
                    for (int i = 0; i < 1300 && GodotObject.IsInstanceValid(m) && !hitEnemy; i++)
                    {
                        m._Process(0.05);
                        enemy._Process(0.05);
                        if (GodotObject.IsInstanceValid(m))
                        {
                            if (m.GlobalPosition.Y < 25f) dippedLow = true;
                            if (dippedLow && m.GlobalPosition.Y > maxPopApex) maxPopApex = m.GlobalPosition.Y;
                        }
                    }
                    Check(dippedLow, "Air-launched Harpoon flared smoothly to sea-skim without splashing early");
                    Check(maxPopApex > 55f, $"Air-launched Harpoon executed terminal Pop-Up climb (apex={maxPopApex:0} m)");
                    Check(hitEnemy, "Air-launched Pop-Up Harpoon dove onto and HIT EnemyCruiser (no splash short, no overfly)");
                }
            }

            // 6. Air-launch descent range feasibility warnings in RouteAnalyzer
            p8.GlobalPosition = new Vector3(0f, 850f, 0f);
            var closeEnemy = new Ship { Name = "CloseEnemy", Side = 1, Position = new Vector3(0f, 0f, -2500f), Speed = 0f, Length = 150f, Beam = 20f, RadarPath = "res://sensors/radar/classes/lcs2_radar.tres" };
            world.AddChild(closeEnemy);
            TrackFiles.Report(0, RadarEcho.For(closeEnemy), new RadarReturn { Db = 25f, Range = 2500f, CrossSection = 1000f, Blocked = "" },
                closeEnemy.GlobalPosition, 20f, "AN/APY-10", null, p8);
            var closeTrack = TrackFiles.Find(0, closeEnemy);
            var shortIssues = NavalWargame.Ui.Tactical.RouteAnalyzer.Analyze(p8, NsmSettings.Harpoon, MissileLaunchMode.Rbl, closeTrack, Array.Empty<Vector3>(), Vector3.Forward, 40000f);
            string diag = $"track={(closeTrack != null ? closeTrack.Name : "null")}, alt={p8.GlobalPosition.Y:0}, minSea={RouteRules.Load().MinAirDescentRun(p8.GlobalPosition.Y, NsmSettings.Harpoon):0}, issues={string.Join(",", shortIssues.ConvertAll(x => x.ShortTag))}";
            Check(shortIssues.Exists(i => i.Severity == NavalWargame.Ui.Tactical.RouteIssueSeverity.Danger && i.ShortTag == "TOO CLOSE / ALT"),
                $"RouteAnalyzer flags TOO CLOSE / ALT Danger when 850 m P-8 plans 2.5 km Harpoon shot ({diag})");
            var longIssues = NavalWargame.Ui.Tactical.RouteAnalyzer.Analyze(p8, NsmSettings.Harpoon, MissileLaunchMode.Rbl, track, Array.Empty<Vector3>(), Vector3.Forward, 40000f);
            Check(!longIssues.Exists(i => i.ShortTag == "TOO CLOSE / ALT"),
                "RouteAnalyzer clears TOO CLOSE / ALT on 10 km P-8 Harpoon shot");

            // 7. Shift+RMB queued movement waypoints on Aircraft & Ship
            p8.OrderMoveTo(new Vector3(0f, 0f, -600f));
            p8.AppendMoveWaypoint(new Vector3(1200f, 0f, -600f));
            Check(p8.MoveWaypoints.Count == 2, $"P-8A queued 2 movement waypoints ({p8.MoveWaypoints.Count})");
            for (int i = 0; i < 200 && p8.MoveWaypoints.Count > 1; i++) p8._Process(0.05);
            Check(p8.MoveWaypoints.Count == 1 && p8.MoveWaypoints[0].X > 1000f,
                $"P-8A advanced to second queued movement waypoint (remaining={p8.MoveWaypoints.Count})");

            var wpShip = new Ship { Name = "TestLcs", Side = 0, Position = Vector3.Zero, Speed = 20f, Length = 127f, Beam = 31f };
            world.AddChild(wpShip);
            wpShip.OrderMoveTo(new Vector3(0f, 0f, -120f));
            wpShip.AppendMoveWaypoint(new Vector3(500f, 0f, -120f));
            Check(wpShip.MoveWaypoints.Count == 2, $"Ship queued 2 movement waypoints ({wpShip.MoveWaypoints.Count})");
            for (int i = 0; i < 300 && wpShip.MoveWaypoints.Count > 1; i++) wpShip._Process(0.05);
            Check(wpShip.MoveWaypoints.Count == 1 && wpShip.MoveWaypoints[0].X > 400f,
                $"Ship advanced to second queued movement waypoint (remaining={wpShip.MoveWaypoints.Count})");

            // 8. UI SFX settings & organized asset paths
            var sfx = NavalWargame.Ui.Tactical.UiSfxSettings.Load();
            Check(sfx.Enabled && ResourceLoader.Exists(sfx.ClickSound) && ResourceLoader.Exists(sfx.WaypointSound) && ResourceLoader.Exists(sfx.MoveSound),
                "UiSfxSettings loads and all 3 UI audio clips exist in res://assets/audio/ui/");

            // 9. Ambient & gas turbine audio settings + ship speed control
            var amb = NavalWargame.World.Audio.AmbientAudioSettings.Load();
            Check(amb.Enabled && ResourceLoader.Exists(amb.SeaMediumSound) && ResourceLoader.Exists(amb.SeaHeavySound)
                && ResourceLoader.Exists(amb.BeachWavesSound) && ResourceLoader.Exists(amb.GasTurbineSound),
                "AmbientAudioSettings loads and all 4 ambient/gas-turbine clips exist in res://assets/audio/");
            wpShip.ModelPath = "res://assets/ships/ddg51/ddg51.gltf";
            wpShip.OrderSpeedKnots(24f);
            Check(wpShip.HasGasTurbine && Mathf.IsEqualApprox(wpShip.OrderedSpeedKnots, 24f, 0.2f),
                $"DDG-51 enables gas turbine audio and OrderSpeedKnots sets target speed ({wpShip.OrderedSpeedKnots:0.0} kn)");

            // 10. Multi-ship formation, custom template, station-keeping & collision avoidance
            var fShipA = new Ship { Name = "FormDDG1", Side = 0, Position = new Vector3(-300f, 0f, 0f), HeadingDeg = 0f, Speed = 10f, Length = 155f, Beam = 20f };
            var fShipB = new Ship { Name = "FormDDG2", Side = 0, Position = new Vector3(300f, 0f, 0f), HeadingDeg = 0f, Speed = 10f, Length = 155f, Beam = 20f };
            world.AddChild(fShipA);
            world.AddChild(fShipB);
            var grp = NavalWargame.Ships.Orders.FormationGroup.CreateFromShips(new[] { fShipA, fShipB }, "TestGroup");
            var customTpl = NavalWargame.Ships.Orders.FormationLibrary.SaveCustom("UnitTestScreen", new[] { new Vector2(300f, 0f), new Vector2(-300f, 0f) });
            Check(customTpl != null && NavalWargame.Ships.Orders.FormationLibrary.AllNames().Contains("UnitTestScreen"),
                "FormationLibrary saves and lists custom formations");
            // Intentionally swap stations so the two ships cross paths; verify collision avoidance keeps safe separation
            grp.SetShipStation(fShipA, new Vector2(300f, 200f));
            grp.SetShipStation(fShipB, new Vector2(-300f, 200f));
            grp.OrderMoveTo(new Vector3(0f, 0f, -3000f));
            float minSep = float.MaxValue;
            for (int i = 0; i < 400; i++)
            {
                fShipA._Process(0.05);
                fShipB._Process(0.05);
                float sep = (fShipA.GlobalPosition with { Y = 0f }).DistanceTo(fShipB.GlobalPosition with { Y = 0f });
                if (sep < minSep) minSep = sep;
            }
            Check(minSep > 90f, $"Crossing formation ships avoided collision (min separation = {minSep:0} m)");
            // Verify formation course change wheels the formation smoothly rather than snapping instantly
            float startC = grp.CourseDeg;
            grp.SetCourse(startC + 90f);
            Check(Mathf.IsEqualApprox(grp.CourseDeg, startC, 0.5f), "Formation SetCourse queues OrderedCourseDeg without snapping CourseDeg");
            for (int i = 0; i < 60; i++) { fShipA._Process(0.05); fShipB._Process(0.05); }
            float wheeled = Mathf.Abs(Mathf.PosMod(grp.CourseDeg - startC + 180f, 360f) - 180f);
            Check(wheeled > 5f && wheeled < 60f, $"Formation wheels smoothly on mass course change ({wheeled:0.0}° after 3 s)");
            grp.Disband();

            // 11. MH-60R Seahawk: settings, relative wind math, hangar rollout -> unfold -> spin-up -> launch -> Hellfire -> recover -> shutdown -> stow
            var mhCfg = Mh60rSettings.Load();
            Check(ResourceLoader.Exists(mhCfg.ModelPath) && ResourceLoader.Exists(mhCfg.RadarFile)
                && ResourceLoader.Exists(mhCfg.HellfireFile) && ResourceLoader.Exists(mhCfg.Mk54ModelPath),
                "MH-60R settings, model, AN/APS-153, Hellfire (light_missile.gltf), and Mk 54 assets all exist");

            // Relative wind math check: ship steaming North at 20 kn with zero true wind -> 0° dead on bow (in envelope)
            float savedWindSpd = World.Wind.Speed;
            Vector2 savedWindDir = World.Wind.Direction;
            World.Wind.Speed = 0f;
            wpShip.Position = Vector3.Zero;
            wpShip.Rotation = Vector3.Zero; // heading 000°
            wpShip.Speed = 10.3f; // ~20 kn
            var wBow = FlightDeckWind.Evaluate(wpShip, mhCfg);
            Check(wBow.InEnvelope && Mathf.Abs(wBow.RelAngleOffBowDeg) < 2f,
                $"FlightDeckWind: 20 kn headway into calm air gives {wBow.RelAngleOffBowDeg:0.0}° off bow (InEnvelope={wBow.InEnvelope})");
            World.Wind.Direction = new Vector2(1f, 0f); // blowing East -> from West (90° port beam)
            World.Wind.Speed = 18f;
            wpShip.Speed = 0f;
            var wBeam = FlightDeckWind.Evaluate(wpShip, mhCfg);
            Check(!wBeam.InEnvelope && Mathf.Abs(wBeam.RelAngleOffBowDeg) > 60f,
                $"FlightDeckWind: strong beam wind flags out-of-envelope ({wBeam.RelAngleOffBowDeg:0.0}°, InEnvelope={wBeam.InEnvelope})");
            World.Wind.Speed = 0f;
            wpShip.Speed = 10.3f;

            var helo = new Helicopter { Name = "MH60R_Test", HostShip = wpShip, World = world, Side = 0 };
            wpShip.EmbarkedHelos.Add(helo);
            world.AddChild(helo);
            Check(helo.State == HeloState.InHangar && helo.Fold01 > 0.9f && helo.HellfireReady == 3 && helo.Mk54Ready == 1,
                $"MH-60R starts folded in hangar with 3 Hellfires & 1 Mk 54 ({helo.State})");
            helo.OrderRollOutAndPrep();
            for (int i = 0; i < 900 && helo.State != HeloState.OnDeckReady; i++) helo._Process(0.05);
            Check(helo.State == HeloState.OnDeckReady && helo.Fold01 < 0.05f && helo.RotorRpm01 > 0.99f,
                $"MH-60R rolled out, unfolded blades/tail, and spun up to OnDeckReady ({helo.State})");
            helo.OrderLaunch();
            for (int i = 0; i < 200 && helo.State != HeloState.Airborne; i++) helo._Process(0.05);
            Check(helo.State == HeloState.Airborne && helo.GlobalPosition.Y > 25f,
                $"MH-60R launched cleanly to Airborne (alt={helo.GlobalPosition.Y:0} m)");
            var hfShot = helo.FireHellfire(closeTrack);
            Check(hfShot != null && helo.HellfireReady == 2,
                $"MH-60R detached and fired AGM-114R Hellfire ({helo.HellfireReady} remaining)");
            helo.OrderRecover();
            for (int i = 0; i < 900 && helo.State != HeloState.OnDeckHot; i++) helo._Process(0.05);
            Check(helo.State == HeloState.OnDeckHot && helo.RotorRpm01 > 0.99f,
                $"MH-60R recovered safely into bow wind and sits hot on deck ({helo.State})");
            helo.OrderShutdownAndStow();
            for (int i = 0; i < 1200 && helo.State != HeloState.InHangar; i++) helo._Process(0.05);
            Check(helo.State == HeloState.InHangar && helo.Fold01 > 0.95f && helo.RotorRpm01 < 0.01f && helo.HellfireReady == 3,
                $"MH-60R shut down, folded, stowed in hangar, and rearmed ({helo.State}, HF={helo.HellfireReady})");

            World.Wind.Speed = savedWindSpd;
            World.Wind.Direction = savedWindDir;
        }
        finally
        {
            world.QueueFree();
            TrackFiles.Clear();
        }

        if (fails.Count == 0) GD.Print("=== P8SelfTest: ALL PASSED ===");
        else GD.PrintErr($"=== P8SelfTest: {fails.Count} FAILED ===");
        GameQuit.Request(tree, fails.Count == 0 ? 0 : 1);
    }
}
