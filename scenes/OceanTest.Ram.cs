using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using NavalWargame.World;
using NavalWargame.Ships;
using NavalWargame.Weapons;

namespace NavalWargame.Scenes;

/// <summary>
/// Point-defence (SeaRAM) test hooks. F9 sends a slow test missile at the LCS 2, F10 a fast one, and the ship's
/// mount defends by itself. F11 switches the point defence of the F5 target ship on or off (off at start, so F5
/// strikes still land). `-- --capture-ram [tag]` takes scripted review shots; RAM_RUN picks the part:
/// launch (default), intercept, miss, salvo, burst (the airburst alone, DIST = camera distance), logic (headless
/// hit-chance and salvo statistics), sound.
/// </summary>
public partial class OceanTest
{
    private PointDefenceLauncher _ram, _ramTarget;

    private void SetupPointDefence()
    {
        Ship own = _ships[Lcs2Index];
        if (own.Rig != null)
        {
            _ram = new PointDefenceLauncher { Ship = own, World = this, Name = "PointDefence" };
            AddChild(_ram);
        }
        // Also fit working SeaRAM on every other friendly LCS-2 (e.g. LCS_Harpoon)
        foreach (var sh in _ships)
        {
            if (sh == null || sh == own || sh == _nsmTarget || sh.Side != 0 || sh.Rig == null) continue;
            if (!sh.ModelPath.Contains("lcs2", System.StringComparison.OrdinalIgnoreCase)) continue;
            AddChild(new PointDefenceLauncher { Ship = sh, World = this, Name = $"PointDefence_{sh.Name}" });
        }
        if (_nsmTarget?.Rig != null)
        {
            _ramTarget = new PointDefenceLauncher { Ship = _nsmTarget, World = this, Name = "PointDefenceTarget", Enabled = false };
            AddChild(_ramTarget);
        }
    }

    /// <summary>A test missile already in sea-skimming flight toward the LCS 2, from the open-water side.</summary>
    private Missile SpawnInbound(bool fast, float range = 7000f)
    {
        Ship own = _ships[Lcs2Index];
        Vector3 from = ((_nsmTarget != null ? _nsmTarget.GlobalPosition : own.GlobalPosition + own.Forward.Cross(Vector3.Up) * -1f) - own.GlobalPosition) with { Y = 0 };
        Vector3 dir = from.Normalized().Rotated(Vector3.Up, Mathf.DegToRad(22f));
        float speed = fast ? 680f : 290f;
        var m = Missile.CreateInFlight(own.GlobalPosition + dir * range + Vector3.Up * 8f, -dir, speed);
        m.CruiseSpeed = speed;
        m.Target = own;
        m.Seed = GD.Randf();
        m.Impact = (ms, at, d, hit) => Explosion.At(this, at, d, hit ? (ms.StruckShip ?? own) : null);
        AddChild(m);
        GD.Print($"Inbound test missile: {(fast ? "fast" : "slow")} {speed:0} m/s from {range:0} m");
        return m;
    }

    private void ToggleTargetDefence()
    {
        if (_ramTarget == null) return;
        _ramTarget.Enabled = !_ramTarget.Enabled;
        if (_chaffTarget != null) _chaffTarget.Enabled = _ramTarget.Enabled;
        foreach (var sh in Ship.All)
            if (sh != null && IsInstanceValid(sh) && sh.Side != 0 && sh.GetNodeOrNull<Weapons.Nulka.NulkaLauncher>("NulkaLauncher") is { } nl)
                nl.Enabled = _ramTarget.Enabled;
        GD.Print($"Target ship point defence (SeaRAM/Chaff/Nulka) {(_ramTarget.Enabled ? "ON" : "OFF")}");
    }

    private string RamHud() =>
        _ram == null ? "" : $"   SeaRAM {_ram.Ready}/{_ram.Cells.Count} (kills {_ram.Kills}, misses {_ram.Misses})   target defence {(_ramTarget is { Enabled: true } ? "on" : "off")}";

    // ------------------------------------------------------------------ capture
    private async Task RunRamCapture()
    {
        string[] args = OS.GetCmdlineUserArgs();
        string tag = args.Length > 1 ? args[^1] : "r1";
        string run = System.Environment.GetEnvironmentVariable("RAM_RUN") ?? "launch";
        string only = System.Environment.GetEnvironmentVariable("SHOTS") ?? "";
        bool Want(string k) => only == "" || only.Split(',').Contains(k);
        Ship s = _ships[Lcs2Index];
        await WaitFrames(20);
        GetTree().ProcessFrame += () => _gameT += (float)GetProcessDeltaTime();

        // The cloud's software renderer needs seconds per full frame: draw the frames between shots at a tenth of
        // the resolution and only the shot frames at full size. Cloud runs only (NSM_NOLAND=1; RAM_FAST=0 turns it off):
        // on a real GPU the window would just look broken to anyone watching.
        bool fastBetween = System.Environment.GetEnvironmentVariable("NSM_NOLAND") == "1" && System.Environment.GetEnvironmentVariable("RAM_FAST") != "0";
        if (fastBetween) GetViewport().Scaling3DScale = 0.1f;
        async Task RShot(string name, Vector3 focus, float yaw, float dist, float pitch)
        {
            GetViewport().Scaling3DScale = 1f;
            await NsmShot(name, focus, yaw, dist, pitch);
            if (fastBetween) GetViewport().Scaling3DScale = 0.1f;
        }

        var rounds = new List<Interceptor>();
        var launchT = new List<float>();
        _ram.Launched += i => { rounds.Add(i); launchT.Add(_gameT); };
        Vector3 burstAt = Vector3.Zero;
        float burstT = -1f;
        bool burstKill = false;
        InterceptFx.Burst += (at, kill) => { if (burstT < 0f || kill) { burstAt = at; burstT = _gameT; burstKill = kill; } };

        if (run == "logic")
        {
            // statistics, headless: many engagements per speed class; hit chance per round, salvo sizes, leakers
            Engine.TimeScale = 4.0;
            int trials = int.TryParse(System.Environment.GetEnvironmentVariable("TRIALS"), out int tr) ? tr : 40;
            foreach (bool fast in new[] { false, true })
            {
                int k0 = _ram.Kills, m0 = _ram.Misses, w0 = _ram.Wasted, f0 = _ram.Fired, leak = 0, killed = 0;
                var salvos = new Dictionary<int, int>();
                for (int i = 0; i < trials; i++)
                {
                    if (_ram.Ready < 6) _ram.Reload();
                    int fired0 = _ram.Fired;
                    bool hitShip = false;
                    Missile m = SpawnInbound(fast, 6500f);
                    m.Impact = (ms, at, d, hit) => hitShip = hit;
                    int firstSalvo = 0;
                    float t0 = _gameT;
                    while (IsInstanceValid(m) && _gameT < t0 + 60f)
                    {
                        await WaitFrames(1);
                        if (firstSalvo == 0 && _ram.Fired > fired0 && _gameT - launchT[^1] > 0.7f) firstSalvo = _ram.Fired - fired0;
                    }
                    if (firstSalvo == 0) firstSalvo = _ram.Fired - fired0;
                    salvos[firstSalvo] = salvos.GetValueOrDefault(firstSalvo) + 1;
                    if (hitShip) leak++; else killed++;
                    while (GetChildren().OfType<Interceptor>().Any()) await WaitFrames(1);
                }
                int kills = _ram.Kills - k0, misses = _ram.Misses - m0;
                GD.Print($"ram-logic {(fast ? "fast" : "slow")}: trials {trials} destroyed {killed} leaked {leak} | rounds fired {_ram.Fired - f0} hits {kills} misses {misses} no-target {_ram.Wasted - w0} | " +
                         $"hit chance per resolved round {(kills + misses > 0 ? (float)kills / (kills + misses) : 0f):0.000} | first salvo sizes {string.Join(", ", salvos.OrderBy(p => p.Key).Select(p => $"{p.Key}x{p.Value}"))}");
            }
            GameQuit.Request(GetTree());
            return;
        }

        // aim the mount out toward the threat side before the shots so the "before" picture shows the tube face
        Vector3 f = s.Forward, r = f.Cross(Vector3.Up).Normalized();
        Vector3 threatDir = ((_nsmTarget.GlobalPosition - s.GlobalPosition) with { Y = 0 }).Normalized();
        Node3D muzzle = s.Rig.Model.FindChild("SeaRAM_Muzzle", true, false) as Node3D;
        Node3D elev = s.Rig.Mounts["SeaRAM"].Elev;
        Vector3 Axis() => (-elev.GlobalBasis.Z).Normalized();
        Vector3 Flat(Vector3 v) => (v with { Y = 0 }).Normalized();

        if (run == "sound")
        {
            _rig.SetView(s.GlobalPosition, YawTo(-f), 600f, -55f);
            SpawnInbound(false, 4000f);
            float t0 = _gameT;
            var seen = new HashSet<ulong>();
            while (_gameT < t0 + 14f)
            {
                await WaitFrames(2);
                foreach (var p in GetTree().Root.FindChildren("*", "AudioStreamPlayer3D", true, false).Cast<AudioStreamPlayer3D>())
                    if (p.Playing && seen.Add(p.GetInstanceId()))
                        GD.Print($"sound t={_gameT - t0:0.00} {p.Stream.ResourcePath.GetFile()} pitch {p.PitchScale:0.00} db {p.VolumeDb:0.0} parent {p.GetParent().Name}");
            }
            GameQuit.Request(GetTree());
            return;
        }

        if (run == "launch")
        {
            _ram.RollOverride = 1f;
            _ram.Enabled = false;
            // pre-point: a far threat is tracked (mount slews onto it) but not yet engaged
            Missile m = SpawnInbound(false, 4200f);
            await UntilGame(_gameT + 2.2f);
            Vector3 side = Flat(Axis()).Cross(Vector3.Up).Normalized();
            float yawFace = YawTo(Flat(Axis()) + side * 0.45f);          // in front of the tube face, a little to one side
            float yawSide = YawTo(side + Flat(Axis()) * 0.25f);           // across the line of fire
            if (Want("00")) await RShot($"{tag}_00_ready", muzzle.GlobalPosition, yawFace, 5f, -8f);
            if (Want("00")) await RShot($"{tag}_00b_mount", muzzle.GlobalPosition + Vector3.Up * 0.5f, yawSide, 11f, -10f);
            _ram.Enabled = true;
            while (rounds.Count == 0) await WaitFrames(1);
            float t0 = launchT[0];
            await UntilGame(t0 + 0.034f); if (Want("01")) await RShot($"{tag}_01_ignition", muzzle.GlobalPosition + Axis() * 1.5f, yawSide, 11f, -8f);
            await UntilGame(t0 + 0.13f); if (Want("02")) await RShot($"{tag}_02_exit", muzzle.GlobalPosition + Axis() * 4f, yawSide, 17f, -8f);
            await UntilGame(t0 + 0.30f); if (Want("03")) await RShot($"{tag}_03_puff", muzzle.GlobalPosition + Axis() * 5f, yawSide, 26f, -8f);
            await UntilGame(t0 + 0.50f); if (Want("04")) await RShot($"{tag}_04_second", muzzle.GlobalPosition + Axis() * 2f, yawSide, 14f, -8f);
            await UntilGame(t0 + 1.3f); if (Want("05")) await RShot($"{tag}_05_boost", muzzle.GlobalPosition + Axis() * 60f, yawSide, 170f, -8f);
            await UntilGame(t0 + 3f); if (Want("06")) await RShot($"{tag}_06_mount_t3", muzzle.GlobalPosition, yawSide, 26f, -12f);
            await UntilGame(t0 + 8f); if (Want("07")) await RShot($"{tag}_07_mount_t8", muzzle.GlobalPosition, yawSide, 26f, -12f);
            if (Want("08")) await RShot($"{tag}_08_cells_after", muzzle.GlobalPosition, YawTo(Flat(Axis()) + Flat(Axis()).Cross(Vector3.Up).Normalized() * 0.45f), 5f, -8f);
            GameQuit.Request(GetTree());
            return;
        }

        if (run == "intercept" || run == "miss")
        {
            _ram.RollOverride = run == "miss" ? 0f : 1f;
            Missile m = SpawnInbound(false, 3600f);
            while (rounds.Count == 0) await WaitFrames(1);
            float t0 = launchT[0];
            Interceptor i1 = rounds[0];
            Vector3 side = threatDir.Cross(Vector3.Up).Normalized();
            // the round itself, close: under boost and coasting
            foreach (var (dt, nm) in new[] { (0.5f, "10_model_boost"), (1.9f, "11_model_coast") })
            {
                await UntilGame(t0 + dt);
                if (!IsInstanceValid(i1)) break;
                Vector3 v = i1.Velocity.Normalized();
                if (Want(nm[..2])) await RShot($"{tag}_{nm}", i1.GlobalPosition + v * 1.7f + i1.Velocity / 30f, YawTo(Flat(v).Cross(Vector3.Up) + Flat(v) * 0.35f), 6.5f, -10f);
            }
            float yawR = YawTo(side * 0.85f - threatDir * 0.5f);
            if (run == "miss")
            {
                // follow the first round past the target until it destroys itself
                Vector3 last = Vector3.Zero;
                while (IsInstanceValid(i1)) { last = i1.GlobalPosition; _rig.SetView(last, yawR, 260f, -30f); await WaitFrames(1); }
                float tm = _gameT;
                foreach (var (dt, nm) in new[] { (0.0f, "30_miss_I0"), (0.3f, "31_miss_I0.3"), (1.5f, "32_miss_I1.5") })
                {
                    await UntilGame(tm + dt);
                    if (Want(nm[..2])) await RShot($"{tag}_{nm}", last, yawR, 260f, -30f);
                }
                GameQuit.Request(GetTree());
                return;
            }
            while (burstT < 0f && IsInstanceValid(m)) { _rig.SetView(m.GlobalPosition, yawR, 300f, -32f); await WaitFrames(1); }
            if (burstT < 0f) { GD.Print("ram intercept run: no burst"); GameQuit.Request(GetTree()); return; }
            float ti = burstT;
            foreach (var (dt, nm, dist, pitch) in new (float, string, float, float)[]
            {
                (0.0f, "20_I0.03", 300f, -32f), (0.2f, "21_I0.2", 300f, -32f), (0.6f, "22_I0.6", 300f, -32f), (1.2f, "23_I1.2_debris", 420f, -32f),
                (2.5f, "24_I2.5_splashes", 420f, -40f), (5f, "25_I5", 300f, -32f), (5.1f, "26_I5_1000m", 1000f, -35f), (12f, "27_I12", 300f, -32f),
            })
            {
                await UntilGame(ti + dt);
                Vector3 focus = burstAt + (nm.Contains("debris") || nm.Contains("splashes") ? -threatDir * 110f : Vector3.Zero);
                if (Want(nm[..2])) await RShot($"{tag}_{nm}", focus, yawR, dist, pitch);
            }
            GameQuit.Request(GetTree());
            return;
        }

        if (run == "fps")
        {
            // cost of a busy defence, in one run (no fixed fps): idle, four fast threats 0.5 s apart drawing salvoes
            // of 3, then idle again (A/B/A). 3 s windows of frame time.
            async Task Window(string name)
            {
                ulong f0 = (ulong)Engine.GetFramesDrawn(), t0 = Time.GetTicksUsec();
                while (Time.GetTicksUsec() - t0 < 3_000_000) await WaitFrames(1);
                GD.Print($"ram-fps {name} {(Time.GetTicksUsec() - t0) / 1000.0 / ((ulong)Engine.GetFramesDrawn() - f0):0.00} ms");
            }
            _rig.SetView(s.GlobalPosition + threatDir * 250f, YawTo(threatDir.Cross(Vector3.Up) * 0.9f - threatDir * 0.25f), 800f, -38f);
            await WaitSeconds(2f);
            await Window("idle before");
            _ram.MinRange = 150f;
            for (int i = 0; i < 4; i++) { SpawnInbound(true, 3200f + 340f * i); }
            while (rounds.Count == 0) await WaitFrames(1);
            await Window("defending 0-3s");
            await Window("defending 3-6s");
            await Window("defending 6-9s");
            await WaitSeconds(8f);
            await Window("idle after");
            GD.Print($"ram-fps rounds fired {_ram.Fired}, kills {_ram.Kills}; adapter: {RenderingServer.GetVideoAdapterName()}");
            GameQuit.Request(GetTree());
            return;
        }

        if (run == "burst")
        {
            // the kill airburst and the self-destruct puff by themselves (no flight to wait for), at RTS ranges
            Vector3 at = s.GlobalPosition + threatDir * 700f + Vector3.Up * 10f;
            Vector3 side = threatDir.Cross(Vector3.Up).Normalized();
            float yawB = YawTo(side * 0.85f - threatDir * 0.5f);
            float.TryParse(System.Environment.GetEnvironmentVariable("DIST") ?? "1000", out float dist);
            _rig.SetView(at, yawB, dist, -35f);
            await WaitFrames(4);
            float tb = _gameT;
            InterceptFx.Kill(this, at, -threatDir * 290f);
            InterceptFx.SelfDestruct(this, at + side * dist * 0.2f, threatDir * 600f);
            foreach (var (dt, nm) in new[] { (0.04f, "50_I0.04"), (0.15f, "51_I0.15"), (0.4f, "52_I0.4"), (1.5f, "53_I1.5"), (5f, "54_I5"), (11f, "55_I11") })
            {
                await UntilGame(tb + dt);
                if (Want(nm[..2])) await RShot($"{tag}_{nm}_{dist:0}m", at, yawB, dist, -35f);
            }
            GameQuit.Request(GetTree());
            return;
        }

        if (run == "salvo")
        {
            // a fast threat draws a salvo of 3: RTS views of the launch streaks, the coast and the burst
            _ram.RollOverride = 1f;
            Missile m = SpawnInbound(true, 5200f);
            while (rounds.Count == 0) await WaitFrames(1);
            float t0 = launchT[0];
            Vector3 mid = muzzle.GlobalPosition + threatDir * 330f;
            float yaw = YawTo(threatDir.Cross(Vector3.Up) * 0.9f - threatDir * 0.25f);
            await UntilGame(t0 + 1.25f); if (Want("40")) await RShot($"{tag}_40_salvo_800m", mid with { Y = 0 }, yaw, 800f, -38f);
            await UntilGame(t0 + 1.7f); if (Want("41")) await RShot($"{tag}_41_salvo_t1.7", mid with { Y = 0 }, yaw, 800f, -38f);
            await UntilGame(t0 + 2.4f);
            if (rounds.Count > 0 && IsInstanceValid(rounds[0]) && Want("42")) await RShot($"{tag}_42_coast_800m", rounds[0].GlobalPosition with { Y = 0 }, yaw, 800f, -38f);
            while (burstT < 0f && IsInstanceValid(m)) await WaitFrames(1);
            float ti = burstT;
            await UntilGame(ti + 0.12f); if (Want("43")) await RShot($"{tag}_43_burst_1000m", burstAt, yaw, 1000f, -35f);
            await UntilGame(ti + 1.5f); if (Want("44")) await RShot($"{tag}_44_burst_I1.5_1000m", burstAt, yaw, 1000f, -35f);
            await UntilGame(t0 + 9f); if (Want("45")) await RShot($"{tag}_45_ship_t9", s.GlobalPosition, YawTo(-f + r * 0.6f), 420f, -30f);
            GameQuit.Request(GetTree());
            return;
        }
        GameQuit.Request(GetTree());
    }
}
