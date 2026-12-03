using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using NavalWargame.Ships;
using NavalWargame.Testing;
using NavalWargame.Weapons;

namespace NavalWargame.Scenes;

/// <summary>
/// Light missile test hooks. F6 fires a salvo from the LCS 2's hatch module at the nearest intact TEST boat, F7 at
/// the target ship. `-- --capture-lm [tag]` takes the scripted review shots (run with `--fixed-fps 30`); LM_RUN
/// picks the part: launch (default), boat, ship, miss, cells, path, fps, sound. SHOTS limits the shot letters.
/// The orange boats are TEST assets (test/TestBoat.cs), spawned only by this test scene.
/// </summary>
public partial class OceanTest
{
    private LightMissileLauncher _lm;
    private readonly List<Ship> _testBoats = new();
    private readonly HashSet<Ship> _boatsHit = new();

    private void SetupLightMissile()
    {
        Ship shooter = _ships[Lcs2Index];
        if (shooter.Rig == null) return;
        _lm = new LightMissileLauncher { Ship = shooter, World = this, Name = "LightMissileLauncher" };
        AddChild(_lm);
        _lm.Hit += (m, tg, at) => { GD.Print($"lm-event HIT {tg.Name} at {at}"); if (TestBoat.IsTestBoat(tg)) { _boatsHit.Add(tg); TestBoat.Disable(tg); } };
        _lm.Missed += (m, tg, at) => GD.Print($"lm-event MISS {tg?.Name} splash at {at}");
        _lm.Launched += (m, tg) => GD.Print($"lm-event LAUNCH at {tg?.Name} willHit={m.WillHit} cells left {_lm.Remaining}");

        // TEST boats: three, 2.2-3 km off the starboard bow quarter on the clearest bearing, crossing slowly
        Vector3 f = shooter.Forward, stbd = f.Cross(Vector3.Up).Normalized();
        Vector3 best = stbd;
        float bestScore = float.MaxValue;
        for (int i = -5; i <= 5; i++)
        {
            Vector3 d = (stbd + f * 0.4f).Normalized().Rotated(Vector3.Up, Mathf.DegToRad(i * 10f));
            float worst = -999f;
            for (float r = 200f; r <= 3600f; r += 100f)
            {
                Vector3 q = shooter.GlobalPosition + d * r;
                worst = Mathf.Max(worst, _islands.HeightAt(new Vector2(q.X, q.Z)));
            }
            float score = (worst > -8f ? 1000f : 0f) + Mathf.Abs(i);
            if (score < bestScore) { bestScore = score; best = d; }
        }
        Vector3 across = best.Cross(Vector3.Up).Normalized();
        for (int k = 0; k < 3; k++)
        {
            Vector3 p = shooter.GlobalPosition + best * (2200f + 400f * k) + across * (k - 1) * 120f;
            float heading = Mathf.RadToDeg(Mathf.Atan2(across.X, -across.Z)) + 15f * (k - 1);
            Ship b = TestBoat.Spawn(this, p, heading, 6f + 2f * k, _ocean, _islands);
            b.Prewarm(20f);
            _wakes.AddShip(b);
            _testBoats.Add(b);
        }
        GD.Print($"TEST boats at {string.Join(" ", _testBoats.Select(b => b.GlobalPosition))} (path clear: {bestScore < 1000f})");
    }

    private void FireLightMissile(bool atShip)
    {
        if (_lm == null) return;
        Ship s = _ships[Lcs2Index];
        Ship tg = atShip ? _nsmTarget : _testBoats.Where(b => !_boatsHit.Contains(b)).OrderBy(b => b.GlobalPosition.DistanceTo(s.GlobalPosition)).FirstOrDefault() ?? _testBoats.FirstOrDefault();
        if (tg == null) return;
        if (_lm.Remaining == 0) { GD.Print($"{_lm.Settings.DisplayName}: all cells fired"); return; }
        _ = _lm.Engage(tg);
    }

    // ------------------------------------------------------------------ capture
    private async Task RunLightMissileCapture()
    {
        string[] args = OS.GetCmdlineUserArgs();
        string tag = args.Length > 1 ? args[^1] : "lm1";
        string run = System.Environment.GetEnvironmentVariable("LM_RUN") ?? "launch";
        string only = System.Environment.GetEnvironmentVariable("SHOTS") ?? "";
        bool Want(string k) => only == "" || only.Contains(k);
        Ship s = _ships[Lcs2Index];
        await WaitFrames(20);
        GetTree().ProcessFrame += () => _gameT += (float)GetProcessDeltaTime();
        var set = _lm.Settings;
        Ship boat = _testBoats[0];
        Vector3 f = s.Forward, r = f.Cross(Vector3.Up).Normalized();
        Vector3 Module() => _lm.Cells.Aggregate(Vector3.Zero, (a, c) => a + c.Mouth.GlobalPosition) / _lm.Cells.Count;
        async Task<LightMissile> FireAt(LightMissileLauncher.Cell c, Ship tg) => await _lm.Fire(c, tg);

        if (run == "path")
        {
            // full flights logged for the smoothness check (no shots), 4x time: boat at ~2.2 km, ship at ~5.5 km,
            // and a boat dragged in to 1 km for the short-range arc
            Engine.TimeScale = 4.0;
            _rig.SetView(s.GlobalPosition, 0f, 3000f, -60f);
            _testBoats[2].GlobalPosition = s.GlobalPosition + (boat.GlobalPosition - s.GlobalPosition).Normalized() * 1000f + r * 300f;
            int k = 0;
            foreach (Ship tg in new[] { boat, _nsmTarget, _testBoats[2] })
            {
                var m = await FireAt(_lm.NextCell(), tg);
                var log = new System.Text.StringBuilder("t,x,y,z,glat,phase,speed,gamma\n");
                m.Log = log;
                float range = (tg.GlobalPosition - s.GlobalPosition).Length();
                float t0 = _gameT;
                while (IsInstanceValid(m)) await WaitFrames(1);
                GD.Print($"lm-path {tg.Name} range {range:0} flight {_gameT - t0:0.0} s");
                System.IO.File.WriteAllText(ProjectSettings.GlobalizePath($"res://captures/{tag}_path{k++}.csv"), log.ToString());
            }
            await WaitFrames(5);
        }
        else if (run == "launch")
        {
            var cell = _lm.Cells[8];
            Vector3 toT = ((boat.GlobalPosition - s.GlobalPosition) with { Y = 0 }).Normalized();
            Vector3 sideV = toT.Cross(Vector3.Up).Normalized();
            float yawQ = YawTo(-f * 0.75f + r * 0.65f);          // from off the bow quarter, looking aft across the module
            float t0 = _gameT + set.OrderToIgnition;
            var fire = _lm.Fire(cell, boat);
            await UntilGame(t0 - 0.3f); if (Want("a")) await NsmShot($"{tag}_a_ready", cell.Mouth.GlobalPosition, yawQ, 9f, -28f);
            await UntilGame(t0 + 0.07f); if (Want("b")) await NsmShot($"{tag}_b_T0.07", cell.Mouth.GlobalPosition + Vector3.Up * 0.8f, yawQ, 12f, -18f);
            await UntilGame(t0 + 0.17f); if (Want("c")) await NsmShot($"{tag}_c_T0.17", cell.Mouth.GlobalPosition + Vector3.Up * 1.5f, yawQ, 16f, -14f);
            await UntilGame(t0 + 0.33f); if (Want("d")) await NsmShot($"{tag}_d_T0.33", cell.Mouth.GlobalPosition + Vector3.Up * 5f, yawQ, 34f, -10f);
            LightMissile m = GetChildren().OfType<LightMissile>().LastOrDefault();
            await UntilGame(t0 + 1.0f);
            if (Want("e")) await NsmShot($"{tag}_e_T1_deck", Module() + Vector3.Up * 1f, yawQ, 22f, -20f);
            if (m != null && IsInstanceValid(m) && Want("f")) await NsmShot($"{tag}_f_T1_missile", m.GlobalPosition, YawTo(sideV) , 15f, -5f);
            await UntilGame(t0 + 2.2f);
            if (Want("g")) await NsmShot($"{tag}_g_T2.2_arc_side", s.GlobalPosition + toT * 150f + Vector3.Up * 50f, YawTo(sideV), 420f, -3f);
            await UntilGame(t0 + 4.0f);
            if (Want("h")) await NsmShot($"{tag}_h_T4_trail_side", s.GlobalPosition + toT * 330f + Vector3.Up * 45f, YawTo(sideV), 820f, -3f);
            if (Want("i")) await NsmShot($"{tag}_i_T4_rts800", s.GlobalPosition + toT * 150f, YawTo(-f * 0.6f - r * 0.7f), 800f, -40f);
            await UntilGame(t0 + 5.0f);
            if (Want("j")) await NsmShot($"{tag}_j_T5_rts1500", s.GlobalPosition + toT * 400f, YawTo(-f * 0.6f - r * 0.7f), 1500f, -42f);
            if (m != null && IsInstanceValid(m) && Want("k")) await NsmShot($"{tag}_k_T5_runin", m.GlobalPosition, YawTo(-m.Velocity.Normalized() + sideV * 0.5f), 14f, -8f);
            await UntilGame(t0 + 6.0f);
            if (Want("l")) await NsmShot($"{tag}_l_T6_deck", Module() + Vector3.Up * 1f, yawQ, 22f, -20f);
            await UntilGame(t0 + 9.0f);
            if (Want("m")) await NsmShot($"{tag}_m_T9_cell", cell.Mouth.GlobalPosition, yawQ, 7f, -35f);
        }
        else if (run == "cells")
        {
            // three shots, then the module at 15 m and 300 m: three empty sooted cells among 21 with rounds
            float yawQ = YawTo(-f * 0.75f + r * 0.65f);
            foreach (int ci in new[] { 8, 9, 15 }) { _ = _lm.Fire(_lm.Cells[ci], boat); await WaitSeconds(0.5f); }
            await WaitSeconds(set.OrderToIgnition + 5f);
            if (Want("a")) await NsmShot($"{tag}_cells_15m", Module(), yawQ, 15f, -40f);
            if (Want("b")) await NsmShot($"{tag}_cells_6m_top", Module(), yawQ, 6f, -75f);
            if (Want("c")) await NsmShot($"{tag}_cells_300m", Module(), yawQ, 300f, -40f);
            await WaitSeconds(set.DoorsCloseAfter + 3f);
            if (Want("d")) await NsmShot($"{tag}_cells_doors_closed", Module(), yawQ, 15f, -40f);
        }
        else if (run == "boat" || run == "ship" || run == "miss")
        {
            // a missile on its run-in, spawned 1.2 km out: impact set on a TEST boat, on the ship, or a rolled miss
            Ship tg = run == "ship" ? _nsmTarget : boat;
            Vector3 dir = ((tg.GlobalPosition - s.GlobalPosition) with { Y = 0 }).Normalized();
            Vector3 side = dir.Cross(Vector3.Up).Normalized();
            float runH = run == "ship" ? 5f : 1.2f;   // already at terminal altitude
            var m = LightMissile.CreateInFlight(tg.GlobalPosition - dir * 1200f + Vector3.Up * runH, dir);
            m.S = set;
            m.Target = tg;
            m.WillHit = run != "miss";
            m.MissOffset = side * 14f;
            Vector3 hitAt = Vector3.Zero;
            bool wasHit = false;
            Vector3 hitLocal = Vector3.Zero;
            m.Impact = (ms, at, d, hit) =>
            {
                hitAt = at; wasHit = hit; hitLocal = tg.ToLocal(at);
                Explosion.At(this, at, d, hit ? tg : null, hit ? Weapons.Damage.HoleSpec.LightMissile() : null, set.ExplosionSize);
                if (hit) TestBoat.Disable(tg);
            };
            AddChild(m);
            float yawR = YawTo(-dir * 0.6f + side * 0.8f), yawT = YawTo(side);
            if (Want("0")) { await WaitSeconds(2.2f); await NsmShot($"{tag}_{run}_0_runin", m.GlobalPosition, YawTo(-dir + side * 0.6f), 12f, -8f); }
            float ti = 0f;
            while (IsInstanceValid(m)) { ti = _gameT; await WaitFrames(1); }
            GD.Print($"lm-impact run {run}: hit={wasHit} at {hitAt}");
            foreach (var (dt, nm, dist, pitch, yaw) in new (float, string, float, float, float)[]
            {
                (0.04f, "1_I0.04", 60f, -25f, yawR), (0.15f, "2_I0.15", 60f, -25f, yawR), (0.4f, "3_I0.4", 60f, -25f, yawR),
                (1.0f, "4_I1", 80f, -25f, yawR), (2.5f, "5_I2.5_300m", 300f, -38f, yawR), (4f, "6_I4_side", 120f, -6f, yawT),
                (8f, "7_I8_800m", 800f, -38f, yawR), (14f, "8_I14_close", 25f, -18f, yawR), (20f, "9_I20_300m", 300f, -38f, yawR),
            })
            {
                await UntilGame(ti + dt);
                Vector3 focus = wasHit ? tg.ToGlobal(hitLocal) : hitAt + Vector3.Up * 2f;      // the hit point rides with the target
                if (Want(nm[..1])) await NsmShot($"{tag}_{run}_{nm}", focus + Vector3.Up * (pitch > -10f ? 6f : 0f), yaw, dist, pitch);
            }
        }
        else if (run == "salvo")
        {
            // logic check (headless): six missiles at each TEST boat in turn; every rolled hit must score a hit
            Engine.TimeScale = 4.0;
            int hits = 0, misses = 0, launched = 0;
            _lm.Hit += (m, tg, at) => hits++;
            _lm.Missed += (m, tg, at) => misses++;
            for (int i = 0; i < 6; i++) { _ = _lm.Fire(_lm.NextCell(), _testBoats[i % 3], i * 0.5f); launched++; }
            await WaitSeconds(6f);
            while (GetChildren().OfType<LightMissile>().Any()) await WaitFrames(1);
            GD.Print($"lm-salvo launched {launched} hits {hits} misses {misses} cells left {_lm.Remaining}");
        }
        else if (run == "sound")
        {
            _rig.SetView(s.GlobalPosition, YawTo(-f), 600f, -55f);
            float tOrder = _gameT;
            _ = _lm.Fire(_lm.Cells[0], boat);
            var seen = new HashSet<ulong>();
            while (_gameT < tOrder + 30f)
            {
                await WaitFrames(3);
                foreach (var p in GetTree().Root.FindChildren("*", "AudioStreamPlayer3D", true, false).Cast<AudioStreamPlayer3D>())
                    if (p.Playing && seen.Add(p.GetInstanceId()))
                        GD.Print($"sound t={_gameT - tOrder:0.00} {p.Stream.ResourcePath.GetFile()} pitch {p.PitchScale:0.00} parent {p.GetParent().Name} db {p.VolumeDb:0.0}");
                if (!GetChildren().OfType<LightMissile>().Any() && _gameT > tOrder + 8f) break;
            }
        }
        else if (run == "fps")
        {
            // salvo cost in one run (no fixed fps): idle, 8 missiles 0.5 s apart, then their impacts on the ship
            async Task Window(string name)
            {
                ulong f0 = (ulong)Engine.GetFramesDrawn(), t0 = Time.GetTicksUsec();
                while (Time.GetTicksUsec() - t0 < 3_000_000) await WaitFrames(1);
                double ms = (Time.GetTicksUsec() - t0) / 1000.0 / ((ulong)Engine.GetFramesDrawn() - f0);
                GD.Print($"lm-fps {name} {ms:0.00} ms");
            }
            Ship tg = _nsmTarget;
            _rig.SetView(s.GlobalPosition, YawTo(-f + r * 0.8f), 650f, float.NaN);
            await WaitSeconds(2f);
            await Window("launch-view idle");
            for (int i = 0; i < 8; i++) _ = _lm.Fire(_lm.Cells[i], tg, i * 0.5f);
            await WaitSeconds(set.OrderToIgnition);
            await Window("launch-view salvo");
            await Window("launch-view salvo +3s");
            _rig.SetView(tg.GlobalPosition, YawTo(-f), 650f, float.NaN);
            await WaitSeconds(2f);
            await Window("target-view before impact");
            while (GetChildren().OfType<LightMissile>().Count() > 4) await WaitFrames(1);
            await Window("target-view impacts");
            while (GetChildren().OfType<LightMissile>().Any()) await WaitFrames(1);
            await WaitSeconds(1f);
            await Window("target-view impacts +1s");
            await WaitSeconds(6f);
            await Window("target-view impacts +10s");
            GD.Print($"adapter: {RenderingServer.GetVideoAdapterName()}");
        }
        NavalWargame.World.GameQuit.Request(GetTree());
    }
}
