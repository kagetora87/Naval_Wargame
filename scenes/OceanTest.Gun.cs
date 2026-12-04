using System.Linq;
using System.Threading.Tasks;
using Godot;
using NavalWargame.Ships;
using NavalWargame.Testing;
using NavalWargame.Weapons.Gun;

namespace NavalWargame.Scenes;

/// <summary>
/// 57 mm gun test hooks. F8 orders a burst at the nearest intact TEST boat, Shift+F8 at the target ship.
/// `-- --capture-gun [tag]` takes the review shots (run with `--fixed-fps 30`); GUN_RUN picks the part:
/// fire (default), boat, ship, miss, path (headless numbers), fps. SHOTS limits the shot letters.
/// </summary>
public partial class OceanTest
{
    private NavalGun _gun;

    private void SetupGun()
    {
        Ship shooter = _ships[Lcs2Index];
        if (shooter.Rig == null) return;
        _gun = new NavalGun { Ship = shooter, World = this, Name = "NavalGun" };
        AddChild(_gun);
        _gun.Hit += (sh, tg, at, dmg) => GD.Print($"gun-event HIT {tg.Name} at {at} damage {dmg:0.00} t={sh.T:0.00}");
        _gun.Missed += (sh, tg, at) => GD.Print($"gun-event MISS {tg?.Name} at {at} t={sh.T:0.00}");
        _gun.BoatDisabled += b => { GD.Print($"gun-event DISABLED {b.Name}"); _boatsHit.Add(b); TestBoat.Disable(b); };
    }

    private void FireGun(bool atShip)
    {
        if (_gun == null) return;
        Ship s = _ships[Lcs2Index];
        Ship tg = atShip ? _nsmTarget : _testBoats.Where(b => !_boatsHit.Contains(b)).OrderBy(b => b.GlobalPosition.DistanceTo(s.GlobalPosition)).FirstOrDefault() ?? _testBoats.FirstOrDefault();
        if (tg != null) _gun.Engage(tg);
    }

    private string GunHud() => _gun == null ? "" : $"   F8 {_gun.Settings.DisplayName} at TEST boat, Shift+F8 at ship ({_gun.Rounds} rds{(_gun.Reloading ? ", reloading" : "")})";

    // ------------------------------------------------------------------ capture
    private async Task RunGunCapture()
    {
        string[] args = OS.GetCmdlineUserArgs();
        string tag = args.Length > 1 ? args[^1] : "g1";
        string run = System.Environment.GetEnvironmentVariable("GUN_RUN") ?? "fire";
        string only = System.Environment.GetEnvironmentVariable("SHOTS") ?? "";
        bool Want(string k) => only == "" || only.Contains(k);
        Ship s = _ships[Lcs2Index];
        await WaitFrames(20);
        GetTree().ProcessFrame += () => _gameT += (float)GetProcessDeltaTime();
        var set = _gun.Settings;
        Ship boat = _testBoats[0];
        Vector3 f = s.Forward, r = f.Cross(Vector3.Up).Normalized();
        var muzzle = s.Rig.Model.FindChild("Mk110_Muzzle", true, false) as Node3D;

        int fired = 0;
        NavalGun.Shell last = null;
        _gun.Fired += (sh, tg) => { fired++; last = sh; };
        async Task UntilFired(int n) { while (fired < n) await WaitFrames(1); }
        // saves the last rendered frame as it is (the camera must already be in place)
        void Grab(string name)
        {
            GetViewport().GetTexture().GetImage().SavePng($"res://captures/{tag}_{name}.png");
            GD.Print($"captured {tag}_{name} t={_gameT:0.000}");
        }

        if (run == "path")
        {
            // numbers check, no pictures
            for (float deg = 5f; deg <= 45f; deg += 10f)
            {
                float lo = 100f, hi = 30000f;
                for (int i = 0; i < 30; i++) { float mid = (lo + hi) * 0.5f; if (_gun.Trajectory(Mathf.DegToRad(deg), mid).h > -10f) lo = mid; else hi = mid; }
                GD.Print($"gun-path elev {deg:0} deg: range {lo:0} m, flight {_gun.Trajectory(Mathf.DegToRad(deg), lo).t:0.0} s");
            }
            foreach (float d in new[] { 1000f, 2000f, 4000f, 8500f })
            {
                var (el, t) = _gun.Solve(d, -10f);
                GD.Print($"gun-path {d:0} m: elevation {Mathf.RadToDeg(el):0.00} deg, time of flight {t:0.00} s");
            }
            Engine.TimeScale = 2.0;
            int hits = 0, misses = 0;
            _gun.Hit += (sh, tg, at, dmg) => hits++;
            _gun.Missed += (sh, tg, at) => misses++;
            foreach (Ship tg in new[] { boat, _testBoats[1], _testBoats[2], _nsmTarget })
            {
                hits = misses = 0;
                float t0 = _gameT;
                _gun.Engage(tg, tg == _nsmTarget ? 10 : 15);
                await WaitSeconds(1f);
                while ((_gun.Queued > 0 || _gun.Shells.Count > 0) && _gameT < t0 + 60f) await WaitFrames(1);
                GD.Print($"gun-path target {tg.Name} at {(tg.GlobalPosition - s.GlobalPosition).Length():0} m: hits {hits} misses {misses} disabled {_boatsHit.Contains(tg)} rounds left {_gun.Rounds} ({_gameT - t0:0.0} s)");
            }
        }
        else if (run == "fire")
        {
            // a burst at the first boat, watched at the mount
            Vector3 toB = ((boat.GlobalPosition - s.GlobalPosition) with { Y = 0 }).Normalized();
            Vector3 sideB = toB.Cross(Vector3.Up).Normalized();
            _gun.Engage(boat, 8);
            // The flash lives 2-3 frames: keep the camera on the muzzle until the shot, then save the frames as
            // rendered (a picture taken after moving the camera is already a frame late).
            async Task FlashFrames(int shot, string name, Vector3 from, float dist, float pitch, int frames)
            {
                while (fired < shot) { _rig.SetView(muzzle.GlobalPosition, YawTo(from), dist, pitch); await WaitFrames(1); }
                for (int i = 0; i < frames; i++)
                {
                    if (Want(name[..1]))
                    {
                        GetViewport().GetTexture().GetImage().SavePng($"res://captures/{tag}_{name}_F{i}.png");
                        GD.Print($"captured {tag}_{name}_F{i} t={_gameT:0.000}");
                    }
                    await WaitFrames(1);
                }
            }
            await FlashFrames(1, "a_flash_side18", sideB * 0.8f - toB * 0.6f, 18f, -8f, 3);
            await FlashFrames(2, "b_flash_front30", toB + sideB * 0.5f, 30f, -10f, 2);
            await UntilFired(3);
            await WaitFrames(3);
            if (Want("c") && last != null) await NsmShot($"{tag}_c_shimmer_side30", last.Pos - toB * 20f, YawTo(sideB), 30f, -4f);
            await UntilFired(4);
            await WaitFrames(2);
            if (Want("d") && last != null) await NsmShot($"{tag}_d_shimmer_over60", last.Pos - toB * 30f, YawTo(sideB * 0.6f - toB * 0.5f), 60f, -25f);
            // from RTS height: the shot's own frame and the one two frames later
            while (fired < 5) { _rig.SetView(s.GlobalPosition + toB * 60f, YawTo(-f * 0.6f - r * 0.7f), 300f, -35f); await WaitFrames(1); }
            if (Want("e")) { Grab("e_rts300_F0"); await WaitFrames(2); Grab("e_rts300_F2"); }
            while (fired < 6) { _rig.SetView(s.GlobalPosition + toB * 200f, YawTo(-f * 0.6f - r * 0.7f), 800f, -40f); await WaitFrames(1); }
            if (Want("f")) { Grab("f_rts800_F0"); await WaitFrames(2); Grab("f_rts800_F2"); }
            await UntilFired(8);
            await WaitSeconds(0.6f);
            if (Want("g")) await NsmShot($"{tag}_g_haze_T0.6", muzzle.GlobalPosition, YawTo(sideB * 0.8f - toB * 0.6f), 25f, -10f);
            await WaitSeconds(1.5f);
            if (Want("h")) await NsmShot($"{tag}_h_haze_T2.1", muzzle.GlobalPosition, YawTo(sideB * 0.8f - toB * 0.6f), 25f, -10f);
        }
        else if (run == "boat")
        {
            // bursts at a boat until it is disabled
            Vector3 toB = ((boat.GlobalPosition - s.GlobalPosition) with { Y = 0 }).Normalized();
            Vector3 sideB = toB.Cross(Vector3.Up).Normalized();
            float yawV = YawTo(sideB * 0.7f - toB * 0.7f);       // from the shooter's side, off the line of fire
            int bursts = 0; float tb = -1f; Vector3 at = Vector3.Zero;
            _gun.Hit += (sh, tg, p, dmg) => { if (tg == boat) { bursts++; tb = _gameT; at = p; } };
            _gun.Missed += (sh, tg, p) => { if (tg == boat && tb < 0f) { tb = _gameT; at = p; } };
            _gun.Engage(boat, 5);
            _rig.SetView(boat.GlobalPosition, yawV, 70f, -14f);
            while (tb < 0f) { _rig.SetView(boat.GlobalPosition, yawV, 70f, -14f); await WaitFrames(1); }
            float t1 = tb;
            // the camera is already on the boat: save the burst frame itself, not the one after
            if (Want("a")) { GetViewport().GetTexture().GetImage().SavePng($"res://captures/{tag}_boat_a_burst70.png"); GD.Print($"captured {tag}_boat_a_burst70 t={_gameT:0.00}"); }
            await WaitFrames(2); if (Want("a")) Grab("boat_a2_burst70_F2");
            await UntilGame(t1 + 0.12f); if (Want("b")) await NsmShot($"{tag}_boat_b_T0.12", boat.GlobalPosition, yawV, 70f, -14f);
            await UntilGame(t1 + 0.35f); if (Want("c")) await NsmShot($"{tag}_boat_c_T0.35", boat.GlobalPosition, yawV, 70f, -14f);
            await UntilGame(t1 + 0.6f); if (Want("d")) await NsmShot($"{tag}_boat_d_rts300", boat.GlobalPosition, yawV, 300f, -35f);
            await UntilGame(t1 + 1.0f); if (Want("e")) await NsmShot($"{tag}_boat_e_rts800", boat.GlobalPosition, yawV, 800f, -40f);
            await UntilGame(t1 + 1.5f); if (Want("f")) await NsmShot($"{tag}_boat_f_T1.5_side", boat.GlobalPosition + Vector3.Up * 3f, YawTo(sideB), 60f, -5f);
            while (!_boatsHit.Contains(boat) && _gameT < t1 + 40f)
            {
                if (_gun.Queued == 0 && _gun.Shells.Count == 0) _gun.Engage(boat, 5);
                await WaitFrames(1);
            }
            GD.Print($"gun-boat bursts {bursts} disabled {_boatsHit.Contains(boat)} after {_gameT - t1:0.0} s, rounds left {_gun.Rounds}");
            _gun.CeaseFire();
            float tk = _gameT;
            await UntilGame(tk + 3f); if (Want("g")) await NsmShot($"{tag}_boat_g_kill_close25", boat.GlobalPosition, yawV, 25f, -20f);
            await UntilGame(tk + 4f); if (Want("h")) await NsmShot($"{tag}_boat_h_kill_other_side", boat.GlobalPosition, YawTo(-sideB * 0.7f + toB * 0.7f), 20f, -15f);
            await UntilGame(tk + 8f); if (Want("i")) await NsmShot($"{tag}_boat_i_T8_rts300", boat.GlobalPosition, yawV, 300f, -35f);
        }
        else if (run == "ship")
        {
            Ship tg = _nsmTarget;
            Vector3 toT = ((tg.GlobalPosition - s.GlobalPosition) with { Y = 0 }).Normalized();
            Vector3 sideT = toT.Cross(Vector3.Up).Normalized();
            float yawV = YawTo(-toT * 0.8f + sideT * 0.6f);
            float th = -1f; Vector3 local = Vector3.Zero; int hits = 0;
            _gun.Hit += (sh, t, p, dmg) => { if (t == tg) { hits++; if (th < 0f) { th = _gameT; local = tg.ToLocal(p); } } };
            _gun.Engage(tg, 8);
            while (th < 0f && _gameT < 40f) { _rig.SetView(tg.GlobalPosition + Vector3.Up * 4f, yawV, 60f, -12f); await WaitFrames(1); }
            Vector3 P() => tg.ToGlobal(local);
            // the camera is already on the aim point: save the hit frame itself
            if (Want("a")) { GetViewport().GetTexture().GetImage().SavePng($"res://captures/{tag}_ship_a_hit60.png"); GD.Print($"captured {tag}_ship_a_hit60 t={_gameT:0.00}"); }
            await WaitFrames(2); if (Want("a")) Grab("ship_a2_hit60_F2");
            await UntilGame(th + 0.5f); if (Want("b")) await NsmShot($"{tag}_ship_b_T0.5", P(), yawV, 40f, -12f);
            await UntilGame(th + 1.5f); if (Want("c")) await NsmShot($"{tag}_ship_c_T1.5_rts300", P(), yawV, 300f, -35f);
            while (_gun.Queued > 0 || _gun.Shells.Count > 0) await WaitFrames(1);
            GD.Print($"gun-ship hits {hits} of 8");
            await WaitSeconds(3f);
            if (Want("d")) await NsmShot($"{tag}_ship_d_holes12", P(), yawV, 12f, -8f);
            if (Want("e")) await NsmShot($"{tag}_ship_e_holes30", P(), yawV, 30f, -10f);
        }
        else if (run == "miss")
        {
            // wide aim error: rounds land in the sea and burst over open water around the second boat
            Ship tg = _testBoats[1];
            set.MountPart.AimErrorMrad = 12f;
            Vector3 toB = ((tg.GlobalPosition - s.GlobalPosition) with { Y = 0 }).Normalized();
            Vector3 sideB = toB.Cross(Vector3.Up).Normalized();
            float yawV = YawTo(sideB * 0.7f - toB * 0.7f);
            float tm = -1f; Vector3 pm = Vector3.Zero; float ts = -1f; Vector3 ps = Vector3.Zero;
            _gun.Missed += (sh, t, p) =>
            {
                if (tm < 0f) { tm = _gameT; pm = p; }
                if (ts < 0f && p.Y < 0.5f && _gameT > tm + 1.3f) { ts = _gameT; ps = p; }      // a later shell into the sea, for its own close look
            };
            _gun.Engage(tg, 8);
            while (tm < 0f && _gameT < 40f) { _rig.SetView(tg.GlobalPosition, yawV, 150f, -18f); await WaitFrames(1); }
            if (Want("a")) await NsmShot($"{tag}_miss_a_first150", tg.GlobalPosition, yawV, 150f, -18f);
            await UntilGame(tm + 0.3f); if (Want("b")) await NsmShot($"{tag}_miss_b_T0.3", tg.GlobalPosition, yawV, 150f, -18f);
            await UntilGame(tm + 1.2f); if (Want("c")) await NsmShot($"{tag}_miss_c_T1.2", tg.GlobalPosition, yawV, 150f, -18f);
            await UntilGame(tm + 1.6f); if (Want("d")) await NsmShot($"{tag}_miss_d_rts600", tg.GlobalPosition, yawV, 600f, -38f);
            _gun.Engage(tg, 8);
            while (ts < 0f && _gameT < tm + 12f) await WaitFrames(1);
            if (ts >= 0f)
            {
                // the splash through its life, close, then from RTS height
                foreach (float dtS in new[] { 0.1f, 0.2f, 0.35f, 0.5f, 0.8f, 1.2f })
                {
                    await UntilGame(ts + dtS);
                    if (Want("e")) await NsmShot($"{tag}_miss_e_splash50_T{dtS:0.00}", ps + Vector3.Up * 2f, yawV, 50f, -10f);
                }
                await UntilGame(ts + 2.2f); if (Want("g")) await NsmShot($"{tag}_miss_g_foam50_T2.2", ps + Vector3.Up * 2f, yawV, 50f, -10f);
            }
        }
        else if (run == "fps")
        {
            // cost in one run (no fixed fps): idle, a 20-round burst at the boats, the bursts arriving, idle after
            async Task Measure(string name, float secs)
            {
                float sum = 0f; int n = 0; float t0 = _gameT;
                while (_gameT < t0 + secs) { await WaitFrames(1); sum += (float)GetProcessDeltaTime(); n++; }
                GD.Print($"gun-fps {name} {sum / Mathf.Max(n, 1) * 1000f:0.00} ms");
            }
            _rig.SetView(s.GlobalPosition + f * 300f, YawTo(-f * 0.6f - r * 0.7f), 900f, -40f);
            await WaitSeconds(2f);
            await Measure("idle", 4f);
            _gun.Engage(boat, 20);
            await Measure("firing", 5f);
            await Measure("after", 5f);
            await Measure("idle-after", 4f);
            // the shimmer trail on its own: the same wide-scatter burst at open water with and without it
            set.MountPart.AimErrorMrad = 12f;
            _gun.Engage(_testBoats[1], 20);
            await Measure("wide-shimmer", 8f);
            await Measure("idle-2", 3f);
            ShimmerPost.Enabled = false;
            _gun.Engage(_testBoats[1], 20);
            await Measure("wide-no-shimmer", 8f);
            ShimmerPost.Enabled = true;
        }
        NavalWargame.World.GameQuit.Request(GetTree());
    }
}
