using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using NavalWargame.World;
using NavalWargame.Ships;
using NavalWargame.Weapons;

namespace NavalWargame.Scenes;

/// <summary>
/// Naval Strike Missile test hooks: F5 fires the next NSM from the LCS 2 at the target ship (one dog-leg
/// waypoint), and `-- --capture-nsm [tag]` takes the scripted review shots. Run it with `--fixed-fps 30` so the
/// shot times are game seconds on any GPU. NSM_RUN picks the part: launch (default), impact, path.
/// </summary>
public partial class OceanTest
{
    private NsmLauncher _nsm, _harpoon;
    private Ship _nsmTarget, _renhaiTarget, _harpoonShip;
    private Aircraft.Aircraft _p8;

    private void SetupNsm()
    {
        Ship shooter = _ships[Lcs2Index];
        if (shooter.Rig == null) return;
        _nsm = new NsmLauncher { Ship = shooter, World = this, Name = "NsmLauncher" };
        AddChild(_nsm);
        Ship flagship = _ships[0];
        Vector3 f = flagship.Forward, port = -f.Cross(Vector3.Up).Normalized();
        // Hostile PLAN Type 054B (Jiangkai III) frigate ~20 NM (~37 km) south of the Blue task force in open water.
        // Starts passive (Side 1 ASuW = WeaponsHold) until activated via the "054B: PASSIVE/ACTIVE" debug button.
        Vector3 best = flagship.GlobalPosition + new Vector3(0f, 0f, 37040f);
        float bestScore = float.MaxValue;
        for (int i = -6; i <= 6; i++)
        {
            float ang = Mathf.DegToRad(i * 8f);
            Vector3 d = new Vector3(Mathf.Sin(ang), 0f, Mathf.Cos(ang)); // Due south (+Z) ± 48 deg
            Vector3 cand = flagship.GlobalPosition + d * 37040f;
            float h = _islands.HeightAt(new Vector2(cand.X, cand.Z));
            float score = (h > -8f ? 1000f : 0f) + Mathf.Abs(i);
            if (score < bestScore) { bestScore = score; best = cand; }
        }
        int enemySide = System.Environment.GetEnvironmentVariable("FOG_SIDES") == "0"
            || (System.Environment.GetEnvironmentVariable("FOG_SIDES") != "1"
                && OS.GetCmdlineUserArgs().Any(a => a.StartsWith("--capture") || a.StartsWith("--fps") || a == "--flythrough")) ? 0 : 1;
        _nsmTarget = new Ship
        {
            Name = "PLAN Luohe (FFG-545 · Type 054B)",
            Position = best,
            HeadingDeg = 0f, // Steaming north toward the task force
            Length = 147f,
            Beam = 17.4f,
            Draft = 5.3f,
            Speed = 7.5f,
            ModelPath = "res://assets/ships/type054b/type054b.gltf",
            Ocean = _ocean,
            Islands = _islands,
            HullClassPath = "res://ships/hulls/placeholder_warship/placeholder_warship_hull.tres",
            MobilityPath = "res://ships/mobility/ddg51_mobility.tres",
            VisionPath = "res://ships/vision/classes/placeholder_warship_vision.tres",
            RadarPath = "res://sensors/radar/classes/placeholder_warship_radar.tres",
            Side = enemySide,
            Metal = Weapons.Damage.HullMetal.Steel,
        };
        AddChild(_nsmTarget);
        _nsmTarget.Prewarm(20f);
        _wakes.AddShip(_nsmTarget);
        // Wire full Type 054B Jiangkai III combat suite (100mm gun, 32x HHQ-16B, Type 1130 CIWS, 24x HHQ-10, 8x YJ-83J, 48x chaff, 6x Yu-7)
        Type054bWeaponSuite.Attach(_nsmTarget, this);

        // Spawn PLAN Type 055 Renhai-class cruiser flagship 1.2 km east of Jiangkai III to form a Red SAG!
        _renhaiTarget = new Ship
        {
            Name = "PLAN Nanchang (DDG-101 · Type 055)",
            Position = best + new Vector3(1200f, 0f, -350f),
            HeadingDeg = 0f,
            Length = 180f,
            Beam = 20.0f,
            Draft = 6.6f,
            Speed = 7.5f,
            ModelPath = RenhaiWeaponSuite.ModelPath,
            Ocean = _ocean,
            Islands = _islands,
            HullClassPath = RenhaiWeaponSuite.HullClassPath,
            MobilityPath = RenhaiWeaponSuite.MobilityPath,
            VisionPath = "res://ships/vision/classes/placeholder_warship_vision.tres",
            RadarPath = RenhaiWeaponSuite.RadarFitPath,
            Side = enemySide,
            Metal = Weapons.Damage.HullMetal.Steel,
        };
        AddChild(_renhaiTarget);
        _renhaiTarget.Prewarm(20f);
        _wakes.AddShip(_renhaiTarget);
        RenhaiWeaponSuite.Attach(_renhaiTarget, this);

        // Ensure Red SAG (Type 055 Renhai + Type 054B Jiangkai III) never executes land-attack strikes and starts passive until debug-activated
        var redCwc = Weapons.Doctrine.WarfareCommanderState.ForSide(1);
        redCwc.StrikePolicy = Weapons.Doctrine.StrikeReleasePolicy.StrikeHold;
        redCwc.AsuwWeaponsPolicy = Weapons.Doctrine.RoeState.WeaponsHold;
        GD.Print($"Threat Red SAG (Type 055 Renhai + Type 054B Jiangkai III) spawned ~20 NM south at {best} (clear water: {bestScore < 1000f})");

        bool interactive = !OS.GetCmdlineUserArgs().Any(a => a.StartsWith("--capture") || a.StartsWith("--fps") || a == "--flythrough" || a == "--tree-clip");
        if (interactive)
        {
            // Friendly Boeing P-8A Poseidon MPA starting in a surface patrol box with 4 underwing AGM-84D Harpoons
            Vector3 p8Center = flagship.GlobalPosition + f * 3500f + port * 2500f;
            _p8 = new Aircraft.Aircraft
            {
                Name = "P8_Poseidon",
                Callsign = "P-8A Poseidon",
                Side = 0,
                World = this,
                Position = new Vector3(p8Center.X - 3500f, 850f, p8Center.Z - 2500f),
            };
            AddChild(_p8);
            _p8.SetHeadingImmediate(shooter.HeadingDeg);
            _p8.OrderPatrolBox(
                new Vector3(p8Center.X - 5000f, 0f, p8Center.Z - 4000f),
                new Vector3(p8Center.X + 5000f, 0f, p8Center.Z + 4000f));
            GD.Print($"P8_Poseidon spawned at {_p8.GlobalPosition} on surface patrol box");
        }
        if (System.Environment.GetEnvironmentVariable("NSM_NOLAND") == "1")
        {
            // Cloud (software GPU) review runs: land and trees cost minutes per frame there, and the missile
            // shots are over open water anyway. Real-GPU captures keep the land.
            _islands.Visible = false;
            _islands.ProcessMode = ProcessModeEnum.Disabled;
        }
    }

    /// <summary>One dog-leg waypoint: out on the launch side, then a ~35 deg turn onto the target.</summary>
    private List<Vector3> NsmWaypoints(Vector3 from, Vector3 to)
    {
        Vector3 d = (to - from) with { Y = 0 };
        Vector3 side = d.Cross(Vector3.Up).Normalized();
        return new List<Vector3> { from + d * 0.35f + side * 1100f };
    }

    private async void FireNsm(float seed)
    {
        if (_nsm == null) return;
        var cell = _nsm.NextCell();
        if (cell == null) { GD.Print("NSM: all cells fired"); return; }
        Ship shooter = _ships[Lcs2Index];
        Vector3 p = shooter.GlobalPosition;
        var track = Sensors.Radar.TrackFiles.Find(shooter.Side, _nsmTarget);
        if (track != null && _nsm.CanFire(track).Allowed)
        {
            Vector3 est = Sensors.Radar.TrackFiles.EstimateNow(track);
            GD.Print($"NSM firing on track {track.Name} (q={track.Quality:0.00}, err=±{track.Error:0} m)");
            await _nsm.Fire(cell, track, NsmWaypoints(p, est), seed);
            return;
        }
        await _nsm.Fire(cell, _nsmTarget, NsmWaypoints(p, _nsmTarget.GlobalPosition), seed);
    }

    // ------------------------------------------------------------------ capture
    private async Task NsmShot(string name, Vector3 focus, float yaw, float dist, float pitch)
    {
        _rig.SetView(focus, yaw, dist, pitch);
        await WaitFrames(1);
        Image img = GetViewport().GetTexture().GetImage();
        string path = $"res://captures/{name}.png";
        img.SavePng(path);
        GD.Print($"captured {ProjectSettings.GlobalizePath(path)}  t={_gameT:0.00}");
    }

    private float _gameT;

    private async Task UntilGame(float t)
    {
        while (_gameT < t) await WaitFrames(1);
    }

    private async Task RunNsmCapture()
    {
        string[] args = OS.GetCmdlineUserArgs();
        string tag = args.Length > 1 ? args[^1] : "n1";
        string run = System.Environment.GetEnvironmentVariable("NSM_RUN") ?? "launch";
        string only = System.Environment.GetEnvironmentVariable("SHOTS") ?? "";
        bool Want(string k) => only == "" || only.Contains(k);
        Ship s = _ships[Lcs2Index];
        await WaitFrames(20);
        GetTree().ProcessFrame += () => _gameT += (float)GetProcessDeltaTime();

        if (run == "blast")
        {
            await RunBlastCapture(tag, Want);
            GameQuit.Request(GetTree());
            return;
        }
        if (run == "hole")
        {
            await RunHoleCapture(tag, Want);
            GameQuit.Request(GetTree());
            return;
        }
        if (run == "column")
        {
            // ship fire + smoke column alone on the target, side views: does the column climb as specified?
            var fire = new Weapons.ShipFire { Ship = _nsmTarget };
            _nsmTarget.AddChild(fire);
            fire.GlobalPosition = _nsmTarget.GlobalPosition + Vector3.Up * 5f;
            Vector3 side = _nsmTarget.Forward.Cross(Vector3.Up).Normalized();
            float t1 = _gameT;
            foreach (float st in new[] { 8f, 20f })
            {
                await UntilGame(t1 + st);
                await NsmShot($"{tag}_col_{st:0}", _nsmTarget.GlobalPosition + Vector3.Up * 80f, YawTo(side), 700f, -3f);
            }
            GameQuit.Request(GetTree());
            return;
        }
        if (run == "fps")
        {
            // salvo cost, in one run (no fixed fps): idle, then 8 missiles launched 0.4 s apart, then the impacts.
            // 3 s windows, frame ms and CPU process ms.
            async Task<string> Window(string name)
            {
                ulong f0 = (ulong)Engine.GetFramesDrawn(), t0 = Time.GetTicksUsec();
                double cpu = 0; int n = 0;
                while (Time.GetTicksUsec() - t0 < 3_000_000) { await WaitFrames(1); cpu += Performance.GetMonitor(Performance.Monitor.TimeProcess); n++; }
                double ms = (Time.GetTicksUsec() - t0) / 1000.0 / ((ulong)Engine.GetFramesDrawn() - f0);
                string r = $"{name} {ms:0.00} ms (cpu {cpu / n * 1000:0.00})";
                GD.Print("nsm-fps " + r);
                return r;
            }
            Vector3 fw = s.Forward;
            _rig.SetView(s.GlobalPosition, YawTo(-fw + fw.Cross(Vector3.Up) * 0.8f), 650f, float.NaN);
            await WaitSeconds(2f);
            await Window("launch-view idle");
            var tg = _nsmTarget;
            var salvo = new List<Missile>();
            foreach (var c in _nsm.Cells)
            {
                _ = _nsm.Fire(c, tg, NsmWaypoints(s.GlobalPosition, tg.GlobalPosition), salvo.Count * 0.13f).ContinueWith(t => { });
                salvo.Add(null);
                await WaitSeconds(0.4f);
            }
            await Window("launch-view salvo");
            await Window("launch-view salvo +3s");
            _rig.SetView(tg.GlobalPosition, YawTo(-fw), 650f, float.NaN);
            await WaitSeconds(2f);
            await Window("target-view before impact");
            while (GetChildren().OfType<Missile>().Any()) await WaitFrames(1);
            await WaitSeconds(1f);
            await Window("target-view impacts +1s");
            await WaitSeconds(6f);
            await Window("target-view impacts +10s");
            GD.Print($"adapter: {RenderingServer.GetVideoAdapterName()}");
            GameQuit.Request(GetTree());
            return;
        }
        if (run == "probe")
        {
            // geometry check: each cell's mouth frame, round origin and mesh bounds, cover
            foreach (var c in _nsm.Cells)
            {
                var t = c.Mouth.GlobalTransform;
                GD.Print($"{c.Launcher}_{c.Index} mouth {t.Origin} -Z {-t.Basis.Z} Y {t.Basis.Y} axis {NsmLauncher.Axis(c)}");
                if (c.Round != null)
                {
                    GD.Print($"   round origin {c.Round.GlobalPosition} -Z {-c.Round.GlobalBasis.Z}");
                    foreach (var mi in c.Round.FindChildren("*", "MeshInstance3D", true, false).Cast<MeshInstance3D>().Prepend(c.Round as MeshInstance3D).Where(x => x != null))
                    {
                        Aabb a = mi.GlobalTransform * mi.GetAabb();
                        GD.Print($"   round mesh {mi.Name} center {a.GetCenter()} size {a.Size}");
                    }
                }
                if (c.Cover != null) GD.Print($"   cover {c.Cover.GlobalPosition}");
            }
            foreach (var n in s.Rig.Model.FindChildren("NSM*", "", true, false).Cast<Node>().Take(80))
                if (n is MeshInstance3D mi && !mi.Name.ToString().Contains("Round") && !mi.Name.ToString().Contains("Cover"))
                {
                    Aabb a = mi.GlobalTransform * mi.GetAabb();
                    GD.Print($"mesh {mi.Name} center {a.GetCenter()} size {a.Size} -Z {-mi.GlobalBasis.Z}");
                }
            if (System.Environment.GetEnvironmentVariable("NSM_DECALTEST") == "1")
            {
                var c2 = _nsm.Cells.First(c => c.Launcher == "NSM_S" && c.Index == 2);
                Vector3 ax = NsmLauncher.Axis(c2);
                var tex = GD.Load<Texture2D>("res://assets/effects/soot_ring.png");
                var d1 = new Decal { TextureAlbedo = tex, Size = new Vector3(1.6f, 0.9f, 1.6f) };
                c2.Mouth.AddChild(d1);
                d1.GlobalTransform = new Transform3D(Weapons.Explosion.BasisFromY(ax), c2.Mouth.GlobalPosition - ax * 0.1f);
                var d2 = new Decal { TextureAlbedo = tex, Size = new Vector3(4f, 4f, 4f) };
                s.AddChild(d2);
                d2.GlobalPosition = c2.Mouth.GlobalPosition + Vector3.Down * 2f + s.Forward * 3f;
                Vector3 fl = new Vector3(ax.X, 0, ax.Z).Normalized();
                await NsmShot($"{tag}_decal", c2.Mouth.GlobalPosition, YawTo(fl + s.Forward * 0.25f), 7f, -12f);
                await NsmShot($"{tag}_decal_deck", d2.GlobalPosition, YawTo(fl), 9f, -45f);
            }
            GameQuit.Request(GetTree());
            return;
        }
        if (run == "alloc")
        {
            // Where do the per-frame .NET allocations come from? KB allocated per frame with each system paused.
            async Task<double> Kb(string name)
            {
                await WaitFrames(10);
                long a0 = System.GC.GetTotalAllocatedBytes(true);
                await WaitFrames(120);
                double kb = (System.GC.GetTotalAllocatedBytes(true) - a0) / 1024.0 / 120.0;
                GD.Print($"nsm-alloc {name}: {kb:0.0} KB/frame");
                return kb;
            }
            Vector3 fw = s.Forward;
            _rig.SetView(s.GlobalPosition, YawTo(-fw + fw.Cross(Vector3.Up) * 0.8f), 650f, float.NaN);
            await WaitSeconds(2f);
            GD.Print($"ocean heights: {_ocean.HeightAt(new Vector2(10, 20)):0.000} {_ocean.HeightAt(new Vector2(300, -150)):0.000} {_ocean.HeightAt(new Vector2(-777, 512)):0.000} t={_gameT:0.00}");
            await Kb("all");
            var parts = new List<(string, Node)> { ("wakes", _wakes), ("ocean", _ocean), ("hud", _hud), ("camera-rig", _rig) };
            if (_islands?.Lod != null) parts.Add(("terrain-lod", _islands.Lod));
            parts.Add(("islands", _islands));
            for (int i = 0; i < _ships.Count; i++) parts.Add(($"ship{i}", _ships[i]));
            foreach (var (name, n) in parts)
            {
                if (n == null) continue;
                var pm = n.ProcessMode;
                n.ProcessMode = ProcessModeEnum.Disabled;
                await Kb($"without-{name}");
                n.ProcessMode = pm;
            }
            ProcessMode = ProcessModeEnum.Inherit;
            GameQuit.Request(GetTree());
            return;
        }
        if (run == "hitch")
        {
            // Frame pacing (no fixed fps): every frame's time and the .NET GC counts, in windows; spikes are frames
            // over 1.3x the window median, tagged with the GC generation that ran in that frame (if any).
            var csv = new System.Text.StringBuilder("window,frame,ms,gc0,gc1,gc2,alloc_kb\n");
            async Task Window(string name, float seconds)
            {
                var ms = new List<double>();
                int spikesGc = 0;
                ulong t0 = Time.GetTicksUsec(), prev = t0;
                int g0 = System.GC.CollectionCount(0), g1 = System.GC.CollectionCount(1), g2 = System.GC.CollectionCount(2);
                long a0 = System.GC.GetTotalAllocatedBytes();
                var rows = new List<(double ms, int c0, int c1, int c2, long kb)>();
                while (Time.GetTicksUsec() - t0 < (ulong)(seconds * 1e6))
                {
                    int p0 = System.GC.CollectionCount(0), p1 = System.GC.CollectionCount(1), p2 = System.GC.CollectionCount(2);
                    long pa = System.GC.GetTotalAllocatedBytes();
                    await WaitFrames(1);
                    ulong now = Time.GetTicksUsec();
                    double d = (now - prev) / 1000.0; prev = now;
                    ms.Add(d);
                    rows.Add((d, System.GC.CollectionCount(0) - p0, System.GC.CollectionCount(1) - p1, System.GC.CollectionCount(2) - p2, (System.GC.GetTotalAllocatedBytes() - pa) / 1024));
                }
                var sorted = ms.OrderBy(x => x).ToList();
                double med = sorted[sorted.Count / 2], p99 = sorted[(int)(sorted.Count * 0.99)], max = sorted[^1];
                int spikes = 0;
                for (int i = 0; i < rows.Count; i++)
                {
                    var r = rows[i];
                    if (r.ms > med * 1.3) { spikes++; if (r.c0 + r.c1 + r.c2 > 0) spikesGc++; }
                    csv.Append($"{name},{i},{r.ms:0.000},{r.c0},{r.c1},{r.c2},{r.kb}\n");
                }
                long akb = (System.GC.GetTotalAllocatedBytes() - a0) / 1024;
                GD.Print($"nsm-hitch {name}: frames {ms.Count} median {med:0.00} ms p99 {p99:0.00} max {max:0.00} spikes(>1.3x) {spikes} with-GC {spikesGc} | GC gen0 {System.GC.CollectionCount(0) - g0} gen1 {System.GC.CollectionCount(1) - g1} gen2 {System.GC.CollectionCount(2) - g2} | alloc {akb / seconds:0} KB/s | draws {Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame)} objs {Performance.GetMonitor(Performance.Monitor.RenderTotalObjectsInFrame)}");
            }
            Vector3 fw = s.Forward;
            float yaw = YawTo(-fw + fw.Cross(Vector3.Up) * 0.8f);
            _rig.SetView(s.GlobalPosition, yaw, 650f, float.NaN);
            await WaitSeconds(3f);
            await Window("idle", 10f);
            var tg = _nsmTarget;
            var mt = _nsm.Fire(_nsm.Cells[0], tg, NsmWaypoints(s.GlobalPosition, tg.GlobalPosition), 0.4f);
            await WaitSeconds(NsmLauncher.OrderToIgnition + 0.5f);
            await Window("launch+flight", 8f);
            _rig.SetView(tg.GlobalPosition, YawTo(-fw), 650f, float.NaN);
            while (GetChildren().OfType<Missile>().Any()) await WaitFrames(1);
            await WaitSeconds(1f);
            await Window("impact+fire", 8f);
            await Window("fire", 8f);
            // what the fire costs, part by part, same view
            var fire = tg.FindChildren("*", "", true, false).OfType<Weapons.ShipFire>().FirstOrDefault()
                       ?? GetChildren().OfType<Weapons.ShipFire>().FirstOrDefault();
            if (fire != null)
            {
                foreach (Node3D part in fire.GetChildren().OfType<Node3D>())
                {
                    part.Visible = false;
                    await WaitSeconds(0.5f);
                    await Window($"fire-without-{part.Name}", 4f);
                    part.Visible = true;
                }
                fire.Visible = false;
                await WaitSeconds(0.5f);
                await Window("fire-hidden", 4f);
            }
            else GD.Print("nsm-hitch: no ShipFire found");
            System.IO.File.WriteAllText(ProjectSettings.GlobalizePath($"res://captures/{tag}_hitch.csv"), csv.ToString());
            GD.Print($"adapter: {RenderingServer.GetVideoAdapterName()}  window {DisplayServer.WindowGetSize()}");
            GameQuit.Request(GetTree());
            return;
        }
        if (run == "sound")
        {
            // audio wiring check (no shots): which players exist and play when, and their audible level at the camera
            Vector3 f0 = s.Forward;
            _rig.SetView(s.GlobalPosition, YawTo(-f0), 600f, -55f);
            float tOrder = _gameT;
            var cell = _nsm.Cells.First(c => c.Launcher == "NSM_S" && c.Index == 1);
            _ = _nsm.Fire(cell, _nsmTarget, NsmWaypoints(s.GlobalPosition, _nsmTarget.GlobalPosition), 0.5f).ContinueWith(t => { });
            var seen = new HashSet<ulong>();
            while (_gameT < tOrder + 40f)
            {
                await WaitFrames(3);
                foreach (var p in GetTree().Root.FindChildren("*", "AudioStreamPlayer3D", true, false).Cast<AudioStreamPlayer3D>())
                    if (p.Playing && seen.Add(p.GetInstanceId()))
                        GD.Print($"sound t={_gameT - tOrder:0.00} {p.Stream.ResourcePath.GetFile()} parent {p.GetParent().Name} dist {p.GlobalPosition.DistanceTo(_rig.Camera.GlobalPosition):0} db {p.VolumeDb:0.0}");
                if (!GetChildren().OfType<Missile>().Any() && _gameT > tOrder + 10f && seen.Count >= 5) break;
            }
            await WaitSeconds(1f);
            foreach (var p in GetTree().Root.FindChildren("*", "AudioStreamPlayer3D", true, false).Cast<AudioStreamPlayer3D>())
                GD.Print($"still t={_gameT - tOrder:0.00} {p.Stream.ResourcePath.GetFile()} playing {p.Playing} db {p.VolumeDb:0.0} parent {p.GetParent().Name}");
            GameQuit.Request(GetTree());
            return;
        }
        if (run == "track")
        {
            // RTS overhead like a player's view: is the missile readable after the booster drops, and does the
            // launch smoke stay in the air or ride along with the ship? Fixed view over the launch spot.
            var cell = _nsm.Cells.First(c => c.Launcher == "NSM_S" && c.Index == 2);
            Vector3 f = s.Forward, r = f.Cross(Vector3.Up).Normalized();
            Vector3 launchAt = s.GlobalPosition;
            float t0 = _gameT + NsmLauncher.OrderToIgnition;
            var mt = _nsm.Fire(cell, _nsmTarget, NsmWaypoints(s.GlobalPosition, _nsmTarget.GlobalPosition), 0.3f);
            Missile m = await mt;
            Vector3 port = -r;
            foreach (float st in new[] { 3f, 6f, 10f, 16f })
            {
                await UntilGame(t0 + st);
                Vector3 focus = launchAt + f * 60f + port * 200f;
                if (Want(((int)st).ToString())) await NsmShot($"{tag}_track_{st:0}", focus, YawTo(-f * 0.3f + port), 600f, -62f);
                if (IsInstanceValid(m) && Want("m"))
                {
                    Vector3 mid = ((m.GlobalPosition + s.GlobalPosition) * 0.5f) with { Y = 0 };
                    float sep = (m.GlobalPosition - s.GlobalPosition).Length();
                    await NsmShot($"{tag}_trackm_{st:0}", mid, YawTo(-f * 0.3f + port), Mathf.Max(600f, sep * 1.1f), -60f);
                }
                if (IsInstanceValid(m))
                {
                    float d = m.GlobalPosition.DistanceTo(_rig.Camera.GlobalPosition);
                    Vector2 px = _rig.Camera.UnprojectPosition(m.GlobalPosition);
                    GD.Print($"track t={st:0} missile {m.GlobalPosition} phase {m.Phase} camdist {d:0} screen {px} ship {s.GlobalPosition}");
                }
                else GD.Print($"track t={st:0} missile gone");
            }
        }
        else if (run == "launch")
        {
            var cell = _nsm.Cells.First(c => c.Launcher == "NSM_S" && c.Index == 2);
            Vector3 axis = NsmLauncher.Axis(cell);
            Vector3 mouth = cell.Mouth.GlobalPosition;
            GD.Print($"NSM axis {axis} elev {Mathf.RadToDeg(Mathf.Asin(axis.Y)):0.0} deg");
            Vector3 f = s.Forward, r = f.Cross(Vector3.Up).Normalized();
            Vector3 flat = new Vector3(axis.X, 0, axis.Z).Normalized();
            if (Want("0")) await NsmShot($"{tag}_00_ready", mouth, YawTo(-flat * 0.5f - f * 0.9f + r * 0.2f), 26f, -12f);
            float t0 = _gameT + NsmLauncher.OrderToIgnition;   // alarm, then cover 0.8 + 0.6 + 0.1
            var fire = _nsm.Fire(cell, _nsmTarget, NsmWaypoints(s.GlobalPosition, _nsmTarget.GlobalPosition), 0.3f);
            // ref1-like view: the racks sit forward of the superstructure, so look from the forward quarter on the
            // firing side, across the rack face, with the missile leaving across the frame
            // (the ship moves ~11 m/s, so read the mouth position at each shot)
            float yaw1 = YawTo(f * 0.8f + flat * 0.6f);
            await UntilGame(t0 + 0.08f); if (Want("a")) await NsmShot($"{tag}_01_ignition", cell.Mouth.GlobalPosition + Vector3.Up * 1f, yaw1, 18f, -8f);
            await UntilGame(t0 + 0.25f); if (Want("b")) await NsmShot($"{tag}_02_exit", cell.Mouth.GlobalPosition + flat * 3f + Vector3.Up * 1.5f, yaw1, 24f, -8f);
            await UntilGame(t0 + 0.6f); if (Want("c")) await NsmShot($"{tag}_03_clear", cell.Mouth.GlobalPosition + flat * 10f + Vector3.Up * 4f, yaw1, 50f, -8f);
            if (only != "" && only.All(ch => ch <= 'c')) { GameQuit.Request(GetTree()); return; }
            Missile m = GetChildren().OfType<Missile>().LastOrDefault();
            await UntilGame(t0 + 1.6f);
            if (m != null && Want("d")) await NsmShot($"{tag}_04_boost_side", (m.GlobalPosition + cell.Mouth.GlobalPosition) * 0.5f, YawTo(-f + flat * 0.1f), 320f, -6f);
            await UntilGame(t0 + 2.6f);
            if (m != null && Want("e")) await NsmShot($"{tag}_05_apex_side", (m.GlobalPosition + cell.Mouth.GlobalPosition) * 0.5f + Vector3.Up * 10f, YawTo(-f), 460f, -4f);
            await UntilGame(t0 + 3.5f);
            if (m != null && Want("f")) await NsmShot($"{tag}_06_separation", m.GlobalPosition - m.Velocity.Normalized() * 25f, YawTo(-m.Velocity.Normalized() + r * 0.0f) + 70f, 45f, -10f);
            await UntilGame(t0 + 4.5f);
            if (Want("g")) await NsmShot($"{tag}_07_rts_t4", s.GlobalPosition + flat * 250f, YawTo(-f - r * 0.5f), 900f, -35f);
            await UntilGame(t0 + 8f);
            if (Want("h")) await NsmShot($"{tag}_08_launcher_t8", s.GlobalPosition + f * 14f, YawTo(-f * 0.6f + flat * 0.8f) , 70f, -22f);
            if (Want("i")) await NsmShot($"{tag}_09_cell_t8", cell.Mouth.GlobalPosition, YawTo(flat * 1f + f * 0.25f), 7f, -12f);
            await UntilGame(t0 + 14f);
            if (Want("j")) await NsmShot($"{tag}_10_cloud_t14", s.GlobalPosition + f * 5f, YawTo(-f * 0.4f + flat), 120f, -25f);
            if (m != null && IsInstanceValid(m) && Want("k")) await NsmShot($"{tag}_11_cruise", m.GlobalPosition, YawTo(-m.Velocity.Normalized() + r * 0.3f), 35f, -12f);
            await UntilGame(t0 + 24f);
            if (Want("l")) await NsmShot($"{tag}_12_cloud_t24", s.GlobalPosition + f * 5f, YawTo(-f * 0.4f + flat), 120f, -25f);
            if (Want("m")) await NsmShot($"{tag}_13_cell_after", cell.Mouth.GlobalPosition, YawTo(flat * 1f + f * 0.25f), 7f, -12f);
        }
        else if (run == "impact")
        {
            Ship tg = _nsmTarget;
            Vector3 toT = (tg.GlobalPosition - s.GlobalPosition) with { Y = 0 };
            Vector3 dir = toT.Normalized();
            var m = Missile.CreateInFlight(tg.GlobalPosition - dir * 1700f + Vector3.Up * 4.5f, dir);
            m.Target = tg;
            m.Seed = 0.6f;
            Vector3 hitAt = Vector3.Zero;
            m.Impact = (ms, at, d, hit) => { hitAt = at; Explosion.At(this, at, d, hit ? tg : null); };
            AddChild(m);
            Vector3 side = dir.Cross(Vector3.Up).Normalized();
            float ti = 0f;
            while (IsInstanceValid(m)) { ti = _gameT; await WaitFrames(1); }
            if (hitAt == Vector3.Zero) { GD.Print("NSM impact run: no hit"); GameQuit.Request(GetTree()); return; }
            float yawR = YawTo(-dir * 0.6f + side * 0.8f);     // RTS angle from the attacker's quarter
            float yawT = YawTo(side);
            foreach (var (dt, nm, dist, pitch, yaw) in new (float, string, float, float, float)[]
            {
                (0.04f, "20_I0.04", 300f, -38f, yawR), (0.2f, "21_I0.2", 300f, -38f, yawR), (0.6f, "22_I0.6", 300f, -38f, yawR),
                (1.5f, "23_I1.5", 300f, -40f, yawR), (3f, "24_I3", 320f, -45f, yawR), (3.2f, "25_I3_top", 300f, -80f, yawT),
                (6f, "26_I6", 380f, -38f, yawR), (10f, "27_I10_side", 420f, -8f, yawT), (16f, "28_I16_800m", 800f, -38f, yawR),
                (24f, "29_I24_2km", 2000f, -30f, yawR), (24.1f, "30_I24_2km_side", 2000f, -3f, yawT),
            })
            {
                await UntilGame(ti + dt);
                if (Want(nm[..2])) await NsmShot($"{tag}_{nm}", hitAt + Vector3.Up * (pitch > -20f ? 25f : 5f), yaw, dist, pitch);
            }
        }
        else if (run == "fxtest")
        {
            // Isolated effect check: the same specs side by side in open water.
            Vector3 c = _nsmTarget.GlobalPosition + new Vector3(0, 0, 400f);
            var specs = new (string, Weapons.Fx.Fx.Spec)[]
            {
                ("billow", new Weapons.Fx.Fx.Spec
                {
                    Amount = 26, LifeMin = 14f, LifeMax = 26f, EmitBox = new Vector3(4f, 0, 0), Direction = Vector3.Up, Spread = 50f,
                    SpeedMin = 8f, SpeedMax = 18f, Tau = 2.2f, Wind = Weapons.Fx.Fx.WindVelocity(0.9f), RiseStart = 8f, RiseEnd = 3f, Swirl = 1.5f,
                    SizeStart = 7f, SizeEnd = 28f, SizeRand = 0.35f, GrowthPow = 2.5f, FadeIn = 0.5f, FadeOut = 0.5f, Opacity = 1f,
                    ColorStart = new Color(0.07f, 0.06f, 0.055f), ColorEnd = new Color(0.2f, 0.185f, 0.17f),
                    Emission = 2.2f, EmissionDecay = 1.2f, EmissionCore = 0.8f, EmissionColor = new Color(1f, 0.35f, 0.08f),
                    Roundness = 0.35f, Translucency = 0.1f, Density = 1.3f, VisibleRadius = 260f, Explosiveness = 0.75f, SoftDistance = 3f,
                }),
                ("billow_noexpl", new Weapons.Fx.Fx.Spec
                {
                    Amount = 26, LifeMin = 14f, LifeMax = 26f, EmitBox = new Vector3(4f, 0, 0), Direction = Vector3.Up, Spread = 50f,
                    SpeedMin = 8f, SpeedMax = 18f, Tau = 2.2f, RiseStart = 8f, RiseEnd = 3f,
                    SizeStart = 7f, SizeEnd = 28f, FadeIn = 0.5f, FadeOut = 0.5f, ColorStart = new Color(0.3f, 0.3f, 0.3f), ColorEnd = new Color(0.3f, 0.3f, 0.3f),
                    VisibleRadius = 260f, Explosiveness = 1f,
                }),
                ("short_life", new Weapons.Fx.Fx.Spec
                {
                    Amount = 26, LifeMin = 4f, LifeMax = 5f, EmitBox = new Vector3(4f, 0, 0), Direction = Vector3.Up, Spread = 50f,
                    SpeedMin = 8f, SpeedMax = 18f, Tau = 2.2f, RiseStart = 8f, RiseEnd = 3f,
                    SizeStart = 7f, SizeEnd = 28f, FadeIn = 0.5f, FadeOut = 0.5f, ColorStart = new Color(0.3f, 0.3f, 0.3f), ColorEnd = new Color(0.3f, 0.3f, 0.3f),
                    VisibleRadius = 260f, Explosiveness = 0.75f,
                }),
            };
            for (int i = 0; i < specs.Length; i++)
                Weapons.Fx.Fx.Burst(this, specs[i].Item2, c + new Vector3((i - 1f) * 90f, 5f, 0), default, specs[i].Item1);
            float t1 = _gameT;
            foreach (float st in new[] { 0.1f, 0.4f, 0.8f, 1.5f, 2.5f })
            {
                await UntilGame(t1 + st);
                await NsmShot($"{tag}_fx_{st:0.0}", c + Vector3.Up * 20f, 0f, 400f, -20f);
            }
        }
        else if (run == "path")
        {
            // Full flight from launch to impact, logged for the smoothness check (no shots); 4x time.
            var cell = _nsm.Cells.First(c => c.Launcher == "NSM_S" && c.Index == 3);
            var log = new System.Text.StringBuilder("t,x,y,z,glat,phase,speed,bank\n");
            Engine.TimeScale = 4.0;
            _rig.SetView(s.GlobalPosition, 0f, 3000f, -60f);
            var mt = _nsm.Fire(cell, _nsmTarget, NsmWaypoints(s.GlobalPosition, _nsmTarget.GlobalPosition), 0.8f);
            Missile m = await mt;
            m.Log = log;
            GD.Print($"waypoints: {string.Join(" ", m.Waypoints)} target {_nsmTarget.GlobalPosition}");
            while (IsInstanceValid(m)) await WaitFrames(1);
            System.IO.File.WriteAllText(ProjectSettings.GlobalizePath($"res://captures/{tag}_path.csv"), log.ToString());
            await WaitFrames(5);
        }
        GameQuit.Request(GetTree());
    }
}
