using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using NavalWargame.World;
using NavalWargame.Ships;
using NavalWargame.Weapons;

namespace NavalWargame.Scenes;

/// <summary>
/// Chaff test hooks. The LCS 2 fires chaff by itself against F9 / F10 inbound missiles (NSM, whose seeker type is
/// on the chaff list for testing). F12 switches the LCS 2's SeaRAM off/on so the chaff can be watched alone;
/// F11 switches the target ship's defences (SeaRAM and chaff) against F5 strikes.
/// `-- --capture-chaff [tag]` (run with `--fixed-fps 30`; cloud adds NSM_NOLAND=1); CHAFF_RUN picks the part:
/// logic (headless: many slow and fast inbounds, lured / hit counts, splash range), launch (tube close-ups and the
/// round in flight), cloud (burst and bloom, hang at 300 / 800 / 1500 m, thinning), seduce (missile turns to the
/// cloud, flies through, runs on, splashes; MaxRange shortened so the splash is in frame), path (headless flight
/// log of a lured missile). SHOTS limits the shot letters.
/// </summary>
public partial class OceanTest
{
    private ChaffLauncher _chaff, _chaffTarget;

    private void SetupChaff()
    {
        Ship own = _ships[Lcs2Index];
        if (own.Rig != null)
        {
            _chaff = new ChaffLauncher { Ship = own, World = this, Name = "Chaff" };
            AddChild(_chaff);
        }
        // Also fit working Chaff on every other friendly LCS-2 (e.g. LCS_Harpoon)
        foreach (var sh in _ships)
        {
            if (sh == null || sh == own || sh == _nsmTarget || sh.Side != 0 || sh.Rig == null) continue;
            if (!sh.ModelPath.Contains("lcs2", System.StringComparison.OrdinalIgnoreCase)) continue;
            AddChild(new ChaffLauncher { Ship = sh, World = this, Name = $"Chaff_{sh.Name}" });
        }
        if (_nsmTarget?.Rig != null)
        {
            _chaffTarget = new ChaffLauncher { Ship = _nsmTarget, World = this, Name = "ChaffTarget", Enabled = false };
            AddChild(_chaffTarget);
            // Match _ramTarget/_chaffTarget: target ship starts with all defences OFF until F11 toggles them ON
            if (_nsmTarget.GetNodeOrNull<Weapons.Nulka.NulkaLauncher>("NulkaLauncher") is { } nl)
                nl.Enabled = false;
        }
    }

    private void ToggleOwnPointDefence()
    {
        if (_ram == null) return;
        _ram.Enabled = !_ram.Enabled;
        GD.Print($"LCS 2 SeaRAM {(_ram.Enabled ? "ON" : "OFF")}");
    }

    private string ChaffHud() =>
        _chaff == null ? "" : $"   F12 SeaRAM {(_ram is { Enabled: true } ? "on" : "off")}   {_chaff.Settings.DisplayName} {_chaff.Ready}/{_chaff.Tubes.Count} (lured {_chaff.Lured})";

    // ------------------------------------------------------------------ capture
    private async Task RunChaffCapture()
    {
        string[] args = OS.GetCmdlineUserArgs();
        string tag = args.Length > 1 ? args[^1] : "c1";
        string run = System.Environment.GetEnvironmentVariable("CHAFF_RUN") ?? "seduce";
        string only = System.Environment.GetEnvironmentVariable("SHOTS") ?? "";
        bool Want(string k) => only == "" || only.Split(',').Contains(k);
        Ship s = _ships[Lcs2Index];
        await WaitFrames(20);
        GetTree().ProcessFrame += () => _gameT += (float)GetProcessDeltaTime();
        if (_ram != null) _ram.Enabled = false;          // chaff alone
        _chaff.RollOverride = 1f;

        bool fastBetween = System.Environment.GetEnvironmentVariable("NSM_NOLAND") == "1" && System.Environment.GetEnvironmentVariable("CHAFF_FAST") != "0";
        if (fastBetween) GetViewport().Scaling3DScale = 0.1f;
        async Task CShot(string name, Vector3 focus, float yaw, float dist, float pitch)
        {
            GetViewport().Scaling3DScale = 1f;
            await NsmShot(name, focus, yaw, dist, pitch);
            if (fastBetween) GetViewport().Scaling3DScale = 0.1f;
        }

        var rounds = new List<ChaffRound>();
        var clouds = new List<ChaffCloud>();
        var cloudT = new List<float>();
        _chaff.Launched += r => rounds.Add(r);
        _chaff.CloudFormed += c => { clouds.Add(c); cloudT.Add(_gameT); };
        Vector3 f = s.Forward;
        Vector3 Flat(Vector3 v) => (v with { Y = 0 }).Normalized();

        if (run == "logic" || run == "path")
        {
            Engine.TimeScale = run == "logic" ? 4.0 : 1.0;
            int trials = run == "path" ? 1 : int.TryParse(System.Environment.GetEnvironmentVariable("TRIALS"), out int tr) ? tr : 6;
            foreach (var (fast, other) in new[] { (false, false), (true, false), (false, true) })
            {
                if (run == "path" && other) break;
                int hits = 0, lured = 0, ditched = 0;
                var missRanges = new List<float>();
                var ditchAt = new List<float>();
                for (int i = 0; i < trials; i++)
                {
                    _chaff.Reload();
                    // CHAFF_EFFECTIVE=<full s>,<zero s> overrides the luring window
                    if (System.Environment.GetEnvironmentVariable("CHAFF_EFFECTIVE") is string ce && ce.Split(',') is { Length: 2 } cp
                        && float.TryParse(cp[0], out float ce0) && float.TryParse(cp[1], out float ce1))
                    { _chaff.Settings = (ChaffSettings)_chaff.Settings.Duplicate(); _chaff.Settings.EffectiveTime = ce0; _chaff.Settings.FadeOutTime = ce1; }
                    _chaff.ClearClouds();
                    int lured0 = _chaff.Lured;
                    bool hit = false, ditch = false;
                    Missile m = SpawnInbound(fast, fast ? 11000f : 7000f);
                    if (other) m.SeekerType = "Test: not on the chaff list";
                    // seeker overrides for tests: CHAFF_SEEKER_ON=<m from expected point>, CHAFF_SEEKER_CONE=<deg>
                    if (float.TryParse(System.Environment.GetEnvironmentVariable("CHAFF_SEEKER_ON"), out float son)) m.SeekerOnDistance = son;
                    if (float.TryParse(System.Environment.GetEnvironmentVariable("CHAFF_SEEKER_CONE"), out float scone)) m.SeekerConeWidth = scone;
                    m.MaxRange = (fast ? 11000f : 7000f) + 5000f;    // short fuel so a lured missile splashes within the run
                    m.Impact = (ms, at, d, h) => hit = h;
                    m.Ditched = (ms, at) => { ditch = true; ditchAt.Add(at.DistanceTo(s.GlobalPosition)); Splash.Water(this, at, 0.7f); };
                    if (run == "path") m.Log = new System.Text.StringBuilder("t,x,y,z,glat,phase,speed,bank\n");
                    float closest = 1e9f;
                    float t0 = _gameT;
                    while (IsInstanceValid(m) && _gameT < t0 + 90f)
                    {
                        closest = Mathf.Min(closest, m.GlobalPosition.DistanceTo(s.GlobalPosition));
                        await WaitFrames(1);
                    }
                    if (run == "path" && m.Log != null)
                    {
                        using var fa = FileAccess.Open($"res://captures/{tag}_{(fast ? "fast" : "slow")}_path.csv", FileAccess.ModeFlags.Write);
                        fa.StoreString(m.Log.ToString());
                    }
                    if (hit) hits++;
                    if (_chaff.Lured > lured0) lured++;
                    if (ditch) ditched++;
                    missRanges.Add(closest);
                    GD.Print($"chaff-trial {(fast ? "fast" : "slow")}{(other ? " unaffected" : "")} {i}: lured {_chaff.Lured > lured0} hit {hit} ditched {ditch} closest to ship {closest:0} m flown {m.Flown:0} m");
                }
                GD.Print($"chaff-logic {(fast ? "fast" : "slow")}{(other ? " unaffected-seeker" : "")}: trials {trials} lured {lured} ship hits {hits} ditched {ditched} | closest pass to the ship min {missRanges.Min():0} m mean {missRanges.Average():0} m | splash from ship {(ditchAt.Count > 0 ? ditchAt.Average() : 0f):0} m");
            }
            GameQuit.Request(GetTree());
            return;
        }

        if (run == "fps")
        {
            // cost of chaff in one run (no fixed fps): idle, then two clouds (slow and fast inbounds) at 650 m
            async Task Window(string name)
            {
                ulong f0 = (ulong)Engine.GetFramesDrawn(), t0 = Time.GetTicksUsec();
                while (Time.GetTicksUsec() - t0 < 3_000_000) await WaitFrames(1);
                double ms = (Time.GetTicksUsec() - t0) / 1000.0 / ((ulong)Engine.GetFramesDrawn() - f0);
                GD.Print($"chaff-fps {name} {ms:0.00} ms");
            }
            _rig.SetView(s.GlobalPosition, YawTo(-f + f.Cross(Vector3.Up) * 0.8f), 650f, float.NaN);
            await WaitSeconds(2f);
            await Window("idle");
            SpawnInbound(false, 5540f).MaxRange = 1e9f;
            SpawnInbound(true, 9200f).MaxRange = 1e9f;
            while (clouds.Count < 2 && _gameT < 30f) await WaitFrames(1);
            await Window("two clouds blooming");
            await WaitSeconds(5f);
            await Window("two clouds +8s");
            await WaitSeconds(12f);
            await Window("two clouds +23s");
            GD.Print($"adapter: {RenderingServer.GetVideoAdapterName()}");
            GameQuit.Request(GetTree());
            return;
        }

        if (run == "launch")
        {
            // a slow inbound from far: chaff fires at 3 nm
            SpawnInbound(false, 6200f);
            while (rounds.Count == 0) await WaitFrames(1);
            ChaffRound r0 = rounds[0];
            Vector3 mouth = r0.GlobalPosition;
            Vector3 dir = Flat(r0.Velocity - f * s.Speed);
            Vector3 side = dir.Cross(Vector3.Up).Normalized();
            float tFire = _gameT;
            float yawQ = YawTo(dir * 0.6f - f * 0.8f);              // from aft and outboard, looking at the tube
            if (Want("a")) await CShot($"{tag}_a_T0.03", mouth, yawQ, 9f, -12f);
            await UntilGame(tFire + 0.12f); if (Want("b") && IsInstanceValid(r0)) await CShot($"{tag}_b_T0.12", mouth + dir * 2f, yawQ, 12f, -10f);
            await UntilGame(tFire + 0.35f); if (Want("c") && IsInstanceValid(r0)) await CShot($"{tag}_c_round15", r0.GlobalPosition, YawTo(side + dir * 0.2f), 15f, -6f);
            await UntilGame(tFire + 1.2f); if (Want("d")) await CShot($"{tag}_d_T1.2_smoke", mouth, yawQ, 18f, -14f);
            await UntilGame(tFire + 2.0f); if (Want("e") && IsInstanceValid(r0)) await CShot($"{tag}_e_arc300", s.GlobalPosition + dir * 40f + Vector3.Up * 15f, YawTo(-f * 0.4f + side), 300f, -12f);
            while (clouds.Count == 0) await WaitFrames(1);
            await UntilGame(cloudT[0] + 0.05f); if (Want("f")) await CShot($"{tag}_f_burst300", clouds[0].GlobalPosition, YawTo(-f * 0.4f + side), 300f, -12f);
            await UntilGame(tFire + 5.5f); if (Want("g")) await CShot($"{tag}_g_tube_after", s.Rig.Model.FindChild("Chaff_S_Muzzle_1", true, false) is Node3D mz ? mz.GlobalPosition : mouth, yawQ, 6f, -22f);
            GameQuit.Request(GetTree());
            return;
        }

        if (run == "cloud")
        {
            SpawnInbound(false, 6200f).MaxRange = 1e9f;
            while (clouds.Count == 0) await WaitFrames(1);
            ChaffCloud c = clouds[0];
            float tb = cloudT[0];
            Vector3 toSun = Flat(ChaffCloud.SunDir());
            float yawSun = YawTo(-toSun);              // camera on the far side, looking toward the sun: fibres glint
            float yawAway = YawTo(toSun);              // sun behind the camera
            (float dt, string nm, float dist, float yaw, float pitch)[] plan =
            {
                (0.1f, "a_B0.1_80", 80f, yawSun, -10f), (0.4f, "b_B0.4_80", 80f, yawSun, -10f), (2f, "c_B2_80", 80f, yawSun, -10f),
                (3f, "d_B3_300", 300f, yawSun, -14f), (4f, "e_B4_300_away", 300f, yawAway, -14f), (6f, "f_B6_40_inside", 40f, yawSun, -6f),
                (8f, "g_B8_800", 800f, yawSun, -20f), (10f, "h_B10_1500", 1500f, yawSun, -30f), (12f, "i_B12_ship300", 300f, yawSun, -25f),
                (22f, "j_B22_300", 300f, yawSun, -14f), (27f, "k_B27_300", 300f, yawSun, -14f), (31f, "l_B31_300", 300f, yawSun, -14f),
            };
            foreach (var (dt, nm, dist, yaw, pitch) in plan)
            {
                await UntilGame(tb + dt);
                Vector3 focus = IsInstanceValid(c) ? c.GlobalPosition : s.GlobalPosition;
                if (nm.StartsWith("i")) focus = (focus + s.GlobalPosition) * 0.5f;
                if (Want(nm[..1])) await CShot($"{tag}_{nm}", focus, yaw, dist, pitch);
            }
            GameQuit.Request(GetTree());
            return;
        }

        if (run == "seduce")
        {
            bool fast = System.Environment.GetEnvironmentVariable("CHAFF_FAST_MISSILE") == "1";
            float r0 = fast ? 9200f : 5540f;            // just inside the trigger range: chaff fires at once
            Missile m = SpawnInbound(fast, r0);
            m.MaxRange = r0 + 1300f;                     // short fuel so the splash comes ~1 km past the cloud
            Vector3 ditchAt = Vector3.Zero;
            float ditchT = -1f;
            m.Ditched = (ms, at) => { ditchAt = at; ditchT = _gameT; Splash.Water(this, at, 0.7f); };
            Vector3 throughAt = Vector3.Zero;
            float throughT = -1f;
            while (clouds.Count == 0) await WaitFrames(1);
            ChaffCloud c = clouds[0];
            Vector3 inDir = Flat(-m.Velocity);
            // wait for the lure
            while (IsInstanceValid(m) && !m.Seduced) await WaitFrames(1);
            float tl = _gameT;
            Vector3 side = Flat(m.Velocity).Cross(Vector3.Up).Normalized();
            Vector3 mid = (m.GlobalPosition + c.GlobalPosition) * 0.5f;
            if (Want("a")) await CShot($"{tag}_a_lured_wide", (mid + s.GlobalPosition) * 0.5f, YawTo(-side), 1900f, -45f);
            // the turn: from above and behind the missile as it bends toward the cloud
            await UntilGame(tl + 1.5f);
            if (Want("b") && IsInstanceValid(m)) await CShot($"{tag}_b_turn_top", m.GlobalPosition + m.Velocity * 0.6f, YawTo(-Flat(m.Velocity) + side * 0.3f), 450f, -55f);
            // approach and the fly-through, near the cloud
            while (IsInstanceValid(m) && m.GlobalPosition.DistanceTo(c.GlobalPosition) > 260f) await WaitFrames(1);
            if (Want("c") && IsInstanceValid(m)) await CShot($"{tag}_c_approach", c.GlobalPosition, YawTo(side + Flat(m.Velocity) * 0.3f), 160f, -8f);
            while (IsInstanceValid(m) && (c.GlobalPosition - m.GlobalPosition).Dot(m.Velocity) > 0f) await WaitFrames(1);
            throughT = _gameT; throughAt = m.GlobalPosition;
            await UntilGame(throughT + 0.15f);
            if (Want("d")) await CShot($"{tag}_d_through", c.GlobalPosition, YawTo(side), 140f, -6f);
            await UntilGame(throughT + 1.2f);
            if (Want("e")) await CShot($"{tag}_e_wake_T1.2", c.GlobalPosition, YawTo(side), 140f, -6f);
            await UntilGame(throughT + 4f);
            if (Want("f")) await CShot($"{tag}_f_after_300", (c.GlobalPosition + s.GlobalPosition) * 0.5f, YawTo(side - Flat(m.Velocity) * 0.3f), 450f, -25f);
            if (Want("g") && IsInstanceValid(m)) await CShot($"{tag}_g_runout", m.GlobalPosition, YawTo(side), 120f, -6f);
            while (ditchT < 0f && _gameT < throughT + 40f) await WaitFrames(1);
            if (ditchT > 0f)
            {
                await UntilGame(ditchT + 0.3f); if (Want("h")) await CShot($"{tag}_h_splash_T0.3", ditchAt, YawTo(side), 120f, -6f);
                await UntilGame(ditchT + 1.5f); if (Want("i")) await CShot($"{tag}_i_splash_T1.5", ditchAt, YawTo(side), 160f, -8f);
            }
            GameQuit.Request(GetTree());
            return;
        }
        GameQuit.Request(GetTree());
    }
}
