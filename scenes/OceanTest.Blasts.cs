using System;
using System.Threading.Tasks;
using Godot;
using NavalWargame.Ships;
using NavalWargame.Weapons;

namespace NavalWargame.Scenes;

/// <summary>
/// Explosion family review run (graphics only, nothing is reported to the damage rules):
/// `NSM_RUN=blast BLAST_PART=<part> -- --capture-nsm <tag>` with `--fixed-fps 30` so shot times are game seconds.
/// Parts: ship (S1-S5 one after another on the stopped Type 054B, timed shots), ladder (S1-S5 at once along the
/// hull, RTS view), uw (U2 under the keel, then U1, U3 and a missile bursting on the water in open sea),
/// splash (W1/W2/W3 salvos side by side and a missile skimming into the sea; foam afterwards).
/// </summary>
public partial class OceanTest
{
    private static void FreezeParticles(Node n)
    {
        if (n is GpuParticles3D g) g.SpeedScale = 0;
        foreach (Node c in n.GetChildren()) FreezeParticles(c);
    }

    private async Task RunBlastCapture(string tag, Func<string, bool> want)
    {
        string part = System.Environment.GetEnvironmentVariable("BLAST_PART") ?? "ship";
        var tg = _nsmTarget;
        tg.TargetSpeed = 0f;
        tg.Speed = 0f;
        await WaitFrames(5);
        Vector3 f = tg.Forward;
        Vector3 side = f.Cross(Vector3.Up).Normalized();     // starboard
        Vector3 c = tg.GlobalPosition;
        Vector3 into = (-side + f * 0.15f).Normalized();

        if (part == "ship")
        {
            var tiers = new[] { ShipBlastTier.Light, ShipBlastTier.Medium, ShipBlastTier.Heavy, ShipBlastTier.VeryHeavy, ShipBlastTier.Massive };
            float[] fw = { 52f, 30f, 6f, -20f, -38f };
            for (int i = 0; i < tiers.Length; i++)
            {
                var tier = tiers[i];
                string name = tier.ToString();
                Vector3 hit = c + f * fw[i] + side * 20f + Vector3.Up * 4.5f;
                Explosion.Visual(this, hit, into, tg, tier, secondary: false);
                GD.Print($"blast {name} at fw {fw[i]}");
                float t0 = _gameT;
                float z = BlastFx.SizeOf(tier);
                Vector3 focus = c + f * fw[i] + side * 6f + Vector3.Up * (12f + 22f * z);
                float dist = 90f + 130f * z;
                float yaw = YawTo(side + f * 0.35f);
                float[] times = tier == ShipBlastTier.Massive ? new[] { 0.1f, 0.45f, 1.0f, 2.0f, 4f, 10f } : new[] { 0.25f, 1.2f, 4f };
                foreach (float st in times)
                {
                    await UntilGame(t0 + st);
                    if (want(name)) await NsmShot($"{tag}_ship_{i + 1}{name}_T{st:0.00}", focus, yaw, dist, -8f);
                }
                if (tier == ShipBlastTier.Massive)
                {
                    await Wait(t0 + 14f, 3f);
                    await NsmShot($"{tag}_ship_5Massive_T14_rts", c, YawTo(side + f * 0.6f), 520f, -32f);
                }
                else await Wait(t0 + 12f, 6f);
            }
        }
        else if (part == "sixway")
        {
            // simulated six-way-lit smoke vs the painted-normal atlas on the Massive blast. One mode per launch
            // (FX_SIXWAY=0 old, unset new) with identical timing and framing; two camera sides so one looks into the sun.
            string mode = NavalWargame.Weapons.Fx.Fx.SixWayOn ? "new" : "old";
            Vector3 hit = c - f * 20f + side * 20f + Vector3.Up * 4.5f;
            Explosion.Visual(this, hit, into, tg, ShipBlastTier.Massive, secondary: false);
            float t0 = _gameT;
            Vector3 focus = c - f * 20f + side * 6f + Vector3.Up * 34f;
            foreach (float st in new[] { 0.45f, 1.0f, 2.0f, 4f, 7f })
            {
                await UntilGame(t0 + st);
                await NsmShot($"{tag}_six_{mode}_T{st:0.00}_a", focus, YawTo(side + f * 0.35f), 220f, -8f);
                await NsmShot($"{tag}_six_{mode}_T{st:0.00}_b", focus, YawTo(side - f * 0.9f), 220f, -8f);
            }
            await UntilGame(t0 + 9f);
            await NsmShot($"{tag}_six_{mode}_T9_rts", c, YawTo(side + f * 0.6f), 520f, -32f);
        }
        else if (part == "flicker")
        {
            // smoke-over-smoke flicker: two big blasts, then a slow orbit with every frame saved (FX_DEBUG_TINT=1|2 tints smoke by type/emitter)
            _rig.SetView(c + Vector3.Up * 50f, YawTo(side + f * 0.2f), 420f, -12f);
            await WaitFrames(2);
            Explosion.Visual(this, c + f * 10f + side * 20f + Vector3.Up * 4.5f, into, tg, ShipBlastTier.Massive, secondary: false);
            Explosion.Visual(this, c - f * 35f + side * 20f + Vector3.Up * 4.5f, into, tg, ShipBlastTier.VeryHeavy, secondary: false);
            float t0 = _gameT;
            await UntilGame(t0 + 6f);
            if (System.Environment.GetEnvironmentVariable("FX_SMOKE_FREEZE") == "1")
                FreezeParticles(this);   // flicker test: particles frozen, camera still orbits
            string mode = "new" + (System.Environment.GetEnvironmentVariable("FX_SMOKE_FREEZE") == "1" ? "_freeze" : "");
            float yaw0 = YawTo(side + f * 0.2f);
            for (int k = 0; k < 40; k++)
            {
                _rig.SetView(c + Vector3.Up * 50f, yaw0 + k * 0.35f, 420f, -12f);
                await WaitFrames(1);
                GetViewport().GetTexture().GetImage().SavePng($"res://captures/{tag}_flicker_{mode}_{k:00}.png");
                GD.Print($"flicker-frame {k} frame={Engine.GetProcessFrames()}");
            }
        }
        else if (part == "fragflicker")
        {
            // burning fragments falling through the smoke (Takeru 2026-12-09: they flicker): close camera, 30 frames in a
            // row from 0.8 s. FX_GLOW_TOP=0 gives the old draw order; the file names carry the mode.
            // b39 at 0.8 s showed only the fireball: the pieces fall back through the dark column from ~2 s
            float fs = float.TryParse(System.Environment.GetEnvironmentVariable("FRAG_START"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float v0) ? v0 : 2.5f;
            _rig.SetView(c + side * 20f + Vector3.Up * 40f, YawTo(side + f * 0.3f), 150f, -4f);
            await WaitFrames(2);
            Explosion.Visual(this, c + side * 20f + Vector3.Up * 4.5f, into, tg, ShipBlastTier.Massive, secondary: false);
            float t0 = _gameT;
            await UntilGame(t0 + fs);
            string mode = NavalWargame.Weapons.Fx.Fx.GlowOnTop ? "top" : "old";
            for (int k = 0; k < 60; k++)
            {
                await WaitFrames(1);
                GetViewport().GetTexture().GetImage().SavePng($"res://captures/{tag}_frag_{mode}_{k:00}.png");
            }
        }
        else if (part == "ladder")
        {
            var tiers = new[] { ShipBlastTier.Light, ShipBlastTier.Medium, ShipBlastTier.Heavy, ShipBlastTier.VeryHeavy, ShipBlastTier.Massive };
            float[] fw = { 52f, 30f, 6f, -20f, -42f };
            for (int i = 0; i < tiers.Length; i++)
                Explosion.Visual(this, c + f * fw[i] + side * 20f + Vector3.Up * 4.5f, into, tg, tiers[i], secondary: false);
            float t0 = _gameT;
            foreach (float st in new[] { 0.5f, 1.5f, 5f })
            {
                await UntilGame(t0 + st);
                await NsmShot($"{tag}_ladder_T{st:0.0}", c + Vector3.Up * 30f, YawTo(side + f * 0.1f), 470f, -14f);
            }
        }
        else if (part == "parts")
            await PartsRun(tag, want);
        else if (part == "heat")
            await HeatRun(tag);
        else if (part == "keel")
        {
            // keel break under the stopped Type 054B: KEEL_COLUMN=0 leaves out the eruption to judge the hull alone
            bool column = System.Environment.GetEnvironmentVariable("KEEL_COLUMN") != "0";
            if (System.Environment.GetEnvironmentVariable("KEEL_PREWARM") != "0")
            {
                // as a homing torpedo does on lock-on: skin the meshes over the frames before the hit
                KeelBreak.Prewarm(tg);
                float tw = _gameT;
                await UntilGame(tw + 2f);
            }
            if (column)
            {
                BlastFx.Underwater(this, c + side * 3f, UnderwaterBlastKind.Shallow);
                Sfx.Play(this, Sfx.TorpedoDetonation, c with { Y = 0.5f });
            }
            if (System.Environment.GetEnvironmentVariable("KEEL_FPS") == "1")
            {
                // frame times (real, not game) before and after the hit, from the RTS view, no screenshots
                _rig.SetView(c, YawTo(side - f * 0.4f), 550f, -35f);
                var ft = new System.Collections.Generic.List<double>();
                ulong last = Time.GetTicksUsec();
                void Tick() { ulong now = Time.GetTicksUsec(); ft.Add((now - last) / 1000.0); last = now; }
                async Task Span(string name, float secs)
                {
                    ft.Clear();
                    float te = _gameT + secs;
                    while (_gameT < te) { await WaitFrames(1); Tick(); }
                    ft.Sort();
                    double avg = 0; foreach (double x in ft) avg += x; avg /= Math.Max(ft.Count, 1);
                    GD.Print($"keel-fps {name}: frames {ft.Count} avg {avg:0.0} ms p95 {ft[(int)(ft.Count * 0.95)]:0.0} ms worst {ft[^1]:0.0} ms");
                }
                await Span("before", 3f);
                var kf = KeelBreak.Start(tg, c + Vector3.Down * 8f, 1f);
                GD.Print($"keel-fps hit frame prep {kf?.PrepMs:0.0} ms");
                await Span("0-3s", 3f);
                await Span("3-10s", 7f);
                await Span("10-20s", 10f);
                return;
            }
            var kb = KeelBreak.Start(tg, c + Vector3.Down * 8f, 1f);
            GD.Print($"keel prep {kb?.PrepMs:0.0} ms, {kb?.PrepVerts} verts");
            float t0 = _gameT;
            float qYaw = YawTo(side + f * 0.55f), pYaw = YawTo(side);
            foreach (float st in new[] { 0.1f, 0.35f, 0.6f, 0.9f, 1.3f, 1.7f, 2.4f, 3.5f, 6f })
            {
                await UntilGame(t0 + st);
                if (want("q")) await NsmShot($"{tag}_keel_T{st:0.00}_quarter", c + Vector3.Up * 6f, qYaw, 230f, -6f);
                if (want("p")) await NsmShot($"{tag}_keel_T{st:0.00}_profile", c + Vector3.Up * 4f, pYaw, 300f, -1.5f);
                if (want("r") && (st == 0.6f || st == 6f)) await NsmShot($"{tag}_keel_T{st:0.00}_rts", c, YawTo(side - f * 0.4f), 550f, -35f);
            }
            foreach (float st in new[] { 20f, 45f })
            {
                await Wait(t0 + st, 6f);
                if (want("q")) await NsmShot($"{tag}_keel_T{st:0}_quarter", c + Vector3.Up * 6f, qYaw, 230f, -6f);
                if (want("p")) await NsmShot($"{tag}_keel_T{st:0}_profile", c + Vector3.Up * 4f, pYaw, 300f, -1.5f);
                if (want("r")) await NsmShot($"{tag}_keel_T{st:0}_rts", c, YawTo(side - f * 0.4f), 550f, -35f);
            }
        }
        else if (part == "uw")
        {
            // U2 under the keel amidships
            BlastFx.Underwater(this, c + side * 3f, UnderwaterBlastKind.Shallow);
            Sfx.Play(this, Sfx.TorpedoDetonation, c with { Y = 0.5f });
            float t0 = _gameT;
            foreach (float st in new[] { 0.1f, 0.5f, 1.2f, 2.2f, 3.5f, 6f, 12f })
            {
                await UntilGame(t0 + st);
                await NsmShot($"{tag}_uw_U2_T{st:0.0}", c + Vector3.Up * 40f, YawTo(side + f * 0.3f), 380f, -9f);
                if (Math.Abs(st - 2.2f) < 0.01f) await NsmShot($"{tag}_uw_U2_T2.2_rts", c, YawTo(side - f * 0.4f), 650f, -35f);
            }
            await Wait(t0 + 30f, 6f);
            await NsmShot($"{tag}_uw_U2_T30_foam", c, YawTo(side), 420f, -45f);
            // U1, U3 and a missile bursting on the sea, side by side in open water off the starboard beam
            Vector3 o = c + side * 700f;
            Vector3 a = o - f * 160f, b = o, d = o + f * 160f;
            BlastFx.Underwater(this, a, UnderwaterBlastKind.NearMiss);
            BlastFx.Underwater(this, b, UnderwaterBlastKind.Deep);
            var water = new Explosion { OnShip = false, Size = 1f, TopLevel = true, Position = d + Vector3.Up * 1f, Dir = -side };
            AddChild(water);
            float t1 = _gameT;
            foreach (float st in new[] { 0.3f, 1.0f, 2.0f, 3.5f, 6f })
            {
                await UntilGame(t1 + st);
                await NsmShot($"{tag}_uw_U1-U3-burst_T{st:0.0}", o + Vector3.Up * 20f, YawTo(-side), 520f, -8f);
            }
            await Wait(t1 + 20f, 6f);
            await NsmShot($"{tag}_uw_U1-U3-burst_T20_foam", o, YawTo(-side), 520f, -40f);
        }
        else if (part == "stall")
        {
            // which part of the worst-case scene stalls ~0.4 s after it starts (b15: a 150-290 ms frame, main thread only
            // ~22 ms): each part alone, twice, 8 s apart, every frame over 50 ms logged against the time since its spawn
            _rig.SetView(c + side * 150f, YawTo(side + f * 0.3f), 650f, -35f);
            Rid vp = GetViewport().GetViewportRid();
            RenderingServer.ViewportSetMeasureRenderTime(vp, true);
            await WaitSeconds(3f);
            var parts = new (string name, Action go)[]
            {
                ("massive", () => Explosion.Visual(this, c + side * 20f + Vector3.Up * 4.5f, into, tg, ShipBlastTier.Massive, secondary: false)),
                ("underwater", () => BlastFx.Underwater(this, c + side * 300f + f * 120f, UnderwaterBlastKind.Shallow)),
                ("splashes", () => { for (int k = 0; k < 4; k++) BlastFx.Splash(this, c + side * (260f + 15f * k) - f * (100f + 20f * k), SplashTier.Heavy, 0.5f, -side); }),
                ("seafoam", () => NavalWargame.Weapons.Fx.SeaFoam.At(this, c + side * 300f - f * 120f, 36f, 50f, 0.85f, 0.7f, 1.2f)),
            };
            foreach (int round in new[] { 1, 2 })
                foreach (var (name, go) in parts)
                {
                    ulong t0u = Time.GetTicksUsec(), last = t0u;
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    go();
                    double spawn = sw.Elapsed.TotalMilliseconds;
                    double worst = 0; int n = 0; string spikes = "";
                    while (Time.GetTicksUsec() - t0u < 8_000_000UL)
                    {
                        await WaitFrames(1);
                        ulong now = Time.GetTicksUsec();
                        double ms = (now - last) / 1000.0;
                        worst = Math.Max(worst, ms); n++;
                        // with the render thread's view of the same frame: viewport cpu/gpu time and frame setup cpu
                        if (ms > 50.0) spikes += $" [{(now - t0u) / 1000.0:0} ms: {ms:0}, vp cpu {RenderingServer.ViewportGetMeasuredRenderTimeCpu(vp):0.0} gpu {RenderingServer.ViewportGetMeasuredRenderTimeGpu(vp):0.0} setup {RenderingServer.GetFrameSetupTimeCpu():0.0}, process {Performance.GetMonitor(Performance.Monitor.TimeProcess) * 1000:0.0}]";
                        last = now;
                    }
                    GD.Print($"blast-stall {name} #{round}: spawn {spawn:0.0} ms, worst {worst:0.0} ms over {n} frames, spikes:{(spikes == "" ? " none" : spikes)}");
                }
        }
        else if (part == "fps")
        {
            // effect cost (release build, real-time, no --fixed-fps): frame time before, then 0-3 s and 3-8 s after a
            // worst-case scene (Massive on the frigate, a U2 under the water 300 m off, a heavy splash salvo).
            // BLAST_VIEW=close|rts picks the camera; one view per launch.
            string view = System.Environment.GetEnvironmentVariable("BLAST_VIEW") ?? "rts";
            float dist = view == "close" ? 260f : 650f, pitch = view == "close" ? -12f : -35f;
            _rig.SetView(c + side * 150f, YawTo(side + f * 0.3f), dist, pitch);
            await WaitSeconds(2f);
            async Task<string> Window(string label, float secs)
            {
                ulong f0 = (ulong)Engine.GetFramesDrawn(), t0u = Time.GetTicksUsec();
                double cpu = 0, worst = 0; int n = 0; ulong last = t0u;
                string prevProbe = "";
                Rid vpw = GetViewport().GetViewportRid();
                RenderingServer.ViewportSetMeasureRenderTime(vpw, true);
                while (Time.GetTicksUsec() - t0u < (ulong)(secs * 1_000_000))
                {
                    await WaitFrames(1);
                    ulong now = Time.GetTicksUsec();
                    double ms = (now - last) / 1000.0;
                    worst = Math.Max(worst, ms);
                    // where a stall sits: its frame after the window start, and the main-thread process time of that frame
                    string probe = NavalWargame.Weapons.Fx.FrameProbe.Take();
                    // the frame before a spike too: what began drawing there shows up as render cost one frame later
                    if (ms > 60.0) GD.Print($"blast-spike {label} frame {n} at {(now - t0u) / 1000.0:0} ms: {ms:0.0} ms, process {Performance.GetMonitor(Performance.Monitor.TimeProcess) * 1000:0.0} ms, " +
                        $"vp cpu {RenderingServer.ViewportGetMeasuredRenderTimeCpu(vpw):0.0} gpu {RenderingServer.ViewportGetMeasuredRenderTimeGpu(vpw):0.0} setup {RenderingServer.GetFrameSetupTimeCpu():0.0}, prev frame [{prevProbe}], " +
                        $"physics {Performance.GetMonitor(Performance.Monitor.TimePhysicsProcess) * 1000:0.0} ms, " +
                        $"objects {Performance.GetMonitor(Performance.Monitor.RenderTotalObjectsInFrame)}, draws {Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame)}, nodes {Performance.GetMonitor(Performance.Monitor.ObjectNodeCount)}, {probe}");
                    prevProbe = probe;
                    last = now;
                    cpu += Performance.GetMonitor(Performance.Monitor.TimeProcess); n++;
                }
                double frame = (Time.GetTicksUsec() - t0u) / 1000.0 / Math.Max(1UL, (ulong)Engine.GetFramesDrawn() - f0);
                return $"{label} {frame:0.00} ms (worst {worst:0.0}, cpu {cpu / Math.Max(n, 1) * 1000:0.00})";
            }
            NavalWargame.Weapons.Fx.FrameProbe.On = true;
            string before = await Window("before", 3f);
            // the C# cost of spawning each part (the stall might be on the main thread before anything draws)
            var sw = System.Diagnostics.Stopwatch.StartNew();
            Explosion.Visual(this, c + side * 20f + Vector3.Up * 4.5f, into, tg, ShipBlastTier.Massive, secondary: false);
            double tMassive = sw.Elapsed.TotalMilliseconds; sw.Restart();
            BlastFx.Underwater(this, c + side * 300f + f * 120f, UnderwaterBlastKind.Shallow);
            double tUw = sw.Elapsed.TotalMilliseconds; sw.Restart();
            for (int k = 0; k < 4; k++) BlastFx.Splash(this, c + side * (260f + 15f * k) - f * (100f + 20f * k), SplashTier.Heavy, 0.5f, -side);
            GD.Print($"blast-spawn first: massive {tMassive:0.0} ms, underwater {tUw:0.0} ms, splashes {sw.Elapsed.TotalMilliseconds:0.0} ms");
            string early = await Window("0-3s", 3f);
            string late = await Window("3-8s", 5f);
            // the same scene again: its worst frame shows what is left once everything has been drawn once
            sw.Restart();
            Explosion.Visual(this, c + side * 20f - f * 30f + Vector3.Up * 4.5f, into, tg, ShipBlastTier.Massive, secondary: false);
            tMassive = sw.Elapsed.TotalMilliseconds; sw.Restart();
            BlastFx.Underwater(this, c + side * 300f - f * 60f, UnderwaterBlastKind.Shallow);
            GD.Print($"blast-spawn again: massive {tMassive:0.0} ms, underwater {sw.Elapsed.TotalMilliseconds:0.0} ms");
            string again = await Window("again 0-3s", 3f);
            GD.Print($"blast-fps {view} prewarm={(System.Environment.GetEnvironmentVariable("FX_PREWARM") == "0" ? "off" : "on")} sixway={(NavalWargame.Weapons.Fx.Fx.SixWayOn ? "on" : "off")}: {before}, {early}, {late}, {again}");
            GD.Print($"adapter: {RenderingServer.GetVideoAdapterName()}");
        }
        else if (part == "splash")
        {
            // three salvos side by side 450 m off the starboard beam: 57 mm (6), 127 mm (4), 155 mm+ (3)
            Vector3 o = c + side * 450f;
            var rng = new RandomNumberGenerator { Seed = 11 };
            Vector3 shotDir = (-side + Vector3.Down * 0.3f).Normalized();
            void Salvo(Vector3 at, SplashTier t, int n, float spread)
            {
                for (int k = 0; k < n; k++)
                {
                    Vector3 p = at + f * rng.RandfRange(-spread, spread) + side * rng.RandfRange(-spread, spread) * 0.5f;
                    BlastFx.Splash(this, p, t, rng.Randf(), shotDir);
                }
            }
            Salvo(o - f * 120f, SplashTier.Small, 6, 14f);
            Salvo(o, SplashTier.Medium, 4, 26f);
            Salvo(o + f * 130f, SplashTier.Heavy, 3, 35f);
            // a missile without warhead skimming into the sea at speed (raking sheet)
            Vector3 m = o + f * 260f;
            Splash.Water(this, m, 0.45f, f);
            BlastFx.Sheet(this, m, f, 45f, 9f);
            float t0 = _gameT;
            foreach (float st in new[] { 0.3f, 0.8f, 1.6f, 3.0f, 6f })
            {
                await UntilGame(t0 + st);
                await NsmShot($"{tag}_splash_T{st:0.0}", o + f * 70f + Vector3.Up * 12f, YawTo(-side - f * 0.15f), 330f, -7f);
                if (Math.Abs(st - 0.8f) < 0.01f)
                    await NsmShot($"{tag}_splash_W1_close_T0.8", o - f * 120f + Vector3.Up * 2f, YawTo(-side), 45f, -5f);
                if (Math.Abs(st - 1.6f) < 0.01f)
                    await NsmShot($"{tag}_splash_W3_close_T1.6", o + f * 130f + Vector3.Up * 15f, YawTo(-side), 150f, -5f);
            }
            await Wait(t0 + 15f, 6f);
            await NsmShot($"{tag}_splash_T15_foam", o + f * 70f, YawTo(-side - f * 0.15f), 380f, -40f);
        }
    }
}
