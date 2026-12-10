using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using NavalWargame.Ships;
using NavalWargame.Ships.Planing;
using NavalWargame.World;

namespace NavalWargame.Scenes;

/// <summary>
/// IRGCN jet ski (PLACEHOLDER model, tools/blender/jetski) and its planing wake and spray.
///   --jetski                 four jet skis carving near ship 0 (watch them; camera starts on the first)
///   --capture-jetski &lt;tag&gt;  model look at rest, hump, planing and 58 kn, the wake from above, a hard carve with the
///                            turn fan, RTS and far views, a swarm. SHOTS=abc picks shots. Quits by itself (~70 s on a PC).
///   --fps-jetski             frame time with a swarm of 8 shown / hidden / shown at a close and an RTS view
///   --jetski-selftest        headless numbers: trim and wake angle by speed, bank at full rudder (no rendering needed)
/// </summary>
public partial class OceanTest
{
    private readonly List<PlaningCraft> _jetskis = new();

    private PlaningCraft SpawnJetSki(Vector3 at, float headingDeg, float kn, string name)
    {
        var c = new PlaningCraft
        {
            Name = name, Position = at with { Y = 0f }, HeadingDeg = headingDeg, Length = 3.35f, Beam = 1.2f, Draft = 0.3f,
            Speed = kn * PlaningSettings.Knot, ModelPath = "res://assets/ships/jetski/jetski.gltf", Ocean = _ocean, Islands = _islands,
            MobilityPath = "res://ships/mobility/jetski_mobility.tres", Metal = Weapons.Damage.HullMetal.Aluminium, Side = 0,
        };
        AddChild(c);
        c.OrderSpeedKnots(kn);
        if (kn > 0f) c.Prewarm(4f);
        _wakes.AddShip(c);
        _jetskis.Add(c);
        return c;
    }

    /// <summary>Open water off ship 0's starboard beam, heading the same way.</summary>
    private (Vector3 at, float hdg) JetSkiStart(float abeam)
    {
        Ship s = _ships[0];
        Vector3 r = s.Forward.Cross(Vector3.Up).Normalized();
        return (s.GlobalPosition + r * abeam + s.Forward * 150f, s.HeadingDeg);
    }

    private void StartJetSkiDemo()
    {
        var (at, hdg) = JetSkiStart(350f);
        Vector3 f = _ships[0].Forward, r = f.Cross(Vector3.Up).Normalized();
        for (int i = 0; i < 4; i++)
        {
            PlaningCraft c = SpawnJetSki(at + r * (i * 25f) - f * (i * 15f), hdg, 35f + i * 6f, $"IRGCN_JetSki_{i + 1}");
            c.AddChild(new JetSkiWander { Craft = c, Seed = i * 17 + 3 });
        }
        _rig.SetView(_jetskis[0].GlobalPosition, YawTo(-f - r * 0.6f), 60f, -18f);
    }

    /// <summary>Test driver: random carves and speed changes so the craft never sits still.</summary>
    private partial class JetSkiWander : Node
    {
        public PlaningCraft Craft;
        public int Seed;
        private float _t, _next;
        private readonly RandomNumberGenerator _rng = new();
        public override void _Ready() => _rng.Seed = (ulong)(Seed + 1);
        public override void _Process(double delta)
        {
            _t += (float)delta;
            if (_t < _next) return;
            _next = _t + _rng.RandfRange(2.5f, 6f);
            Craft.OrderRudder(_rng.Randf() < 0.35f ? 0f : _rng.RandfRange(-1f, 1f));
            Craft.OrderSpeedKnots(_rng.RandfRange(25f, 58f));
        }
    }

    private async Task RunJetSkiCapture()
    {
        await WaitFrames(30);
        string[] args = OS.GetCmdlineUserArgs();
        string tag = args.Length > 1 ? args[^1] : "js1";
        string only = System.Environment.GetEnvironmentVariable("SHOTS") ?? "";
        bool Want(string k) => only == "" || only.Contains(k);
        _rig.HoldFocusY = true;
        // well clear of the ships: at 350 m abeam the collision avoidance held the craft at about half its ordered speed
        var (at, hdg) = JetSkiStart(1500f);
        PlaningCraft c = SpawnJetSki(at, hdg, 0f, "IRGCN_JetSki_1");
        await WaitSeconds(2f);
        Vector3 F() => c.Forward;
        Vector3 R() => c.Forward.Cross(Vector3.Up).Normalized();
        Vector3 C() => c.GlobalPosition;
        Vector3 U(float h) => Vector3.Up * (c.HullY + h);   // follow the heave, not the sea-level origin
        float YawFrom(Vector3 view) => YawTo(-view);
        void Stats(string at_) => GD.Print($"jetski {at_}: {c.Speed / PlaningSettings.Knot:0.0} kn trim {c.TrimDeg:0.0} deg bank {c.BankDeg:0.0} deg "
            + $"turn {c.TurnRate:0.0} deg/s air {c.Airborne} skips {c.Reentries} bursts {c.PSpray?.Bursts} fan {c.PSpray?.Fan:0.00} y {c.HullY:0.00} "
            + $"| ordered {c.TargetSpeed / PlaningSettings.Knot:0.0} top {c.Handling?.TopSpeedNow / PlaningSettings.Knot:0.0} factor {c.SpeedFactor:0.00} avoid {c.AvoidSpeedShare:0.00} sea {World.Conditions.SeaState}");

        // model look at rest
        if (Want("a")) await Track($"{tag}_a_rest_bowquarter", () => C() + U(0.6f), YawFrom(-F() * 0.7f + R() * 0.7f), 6f, -17f);
        if (Want("a")) await Track($"{tag}_a2_rest_side", () => C() + U(0.5f), YawFrom(R()), 6.5f, -12f);
        if (Want("a")) await Track($"{tag}_a3_rest_sternquarter", () => C() + U(0.6f), YawFrom(F() * 0.7f - R() * 0.7f), 5.5f, -16f);
        if (Want("a")) await Track($"{tag}_a4_rest_rider", () => C() + U(1.0f), YawFrom(F() * 0.85f + R() * 0.5f), 4f, -24f);
        Stats("rest");
        // hump
        c.OrderSpeedKnots(10f);
        await WaitSeconds(3f);
        Stats("hump");
        if (Want("b")) await Track($"{tag}_b_hump_side", () => C() + U(0.5f), YawFrom(R()), 10f, -11f);
        if (Want("b")) await Track($"{tag}_b2_hump_astern", () => C() - F() * 2f + U(0.5f), YawFrom(F() * 0.9f + R() * 0.4f), 14f, -14f);
        // planing
        c.OrderSpeedKnots(30f);
        await WaitSeconds(4f);
        Stats("30 kn");
        if (Want("c")) await Track($"{tag}_c_30kn_side", () => C() + U(0.5f), YawFrom(R()), 11f, -11f);
        if (Want("c")) await Track($"{tag}_c2_30kn_chase", () => C() - F() * 4f + U(0.5f), YawFrom(F() * 0.95f + R() * 0.3f), 18f, -16f);
        // top speed
        c.OrderSpeedKnots(58f);
        await WaitSeconds(6f);
        Stats("58 kn");
        if (Want("d")) await Track($"{tag}_d_58kn_side", () => C() + U(0.5f), YawFrom(R()), 13f, -10f);
        if (Want("d")) await Track($"{tag}_d2_58kn_chase", () => C() - F() * 6f + U(0.5f), YawFrom(F() * 0.95f + R() * 0.3f), 22f, -14f);
        if (Want("d")) await Track($"{tag}_d3_58kn_bowquarter", () => C() + U(0.5f), YawFrom(-F() * 0.6f + R() * 0.8f), 16f, -10f);
        if (Want("e")) await Track($"{tag}_e_wake_top", () => C() - F() * 45f, YawFrom(F()), 110f, -80f);
        if (Want("e")) await Track($"{tag}_e2_wake_quarter", () => C() - F() * 25f, YawFrom(F() * 0.7f + R() * 0.7f), 70f, -28f);
        if (Want("e")) await Track($"{tag}_e3_wake_low", () => C() - F() * 15f + U(0.5f), YawFrom(F()), 32f, -11f);
        // hard carve to starboard: fan thrown to port
        if (Want("f"))
        {
            c.OrderRudder(1f);
            await WaitSeconds(1.0f);
            Stats("carve");
            await Track($"{tag}_f_carve_outside", () => C() + U(0.8f), YawFrom(-R() * 0.9f - F() * 0.4f), 15f, -12f);
            await Track($"{tag}_f4_carve_astern", () => C() + U(0.8f), YawFrom(F()), 12f, -8f);   // bank reads best from astern
            await Track($"{tag}_f2_carve_high", () => C(), YawFrom(-R() * 0.6f + F() * 0.6f), 30f, -35f);
            await WaitSeconds(1.5f);
            await Track($"{tag}_f3_carve_track_top", () => C(), YawFrom(F()), 90f, -75f);
            c.OrderRudder(0f);
            c.OrderSpeedKnots(58f);
            await WaitSeconds(3f);
        }
        // RTS and far
        if (Want("g")) await Track($"{tag}_g_rts300", () => C(), YawFrom(-F() * 0.6f + R() * 0.8f), 300f, _rig.PitchFor(300f));
        if (Want("g")) await Track($"{tag}_g2_rts150", () => C(), YawFrom(F() * 0.5f + R() * 0.8f), 150f, _rig.PitchFor(150f));
        if (Want("h")) await Track($"{tag}_h_far900", () => C(), YawFrom(-F() * 0.6f + R() * 0.8f), 900f, _rig.PitchFor(900f));
        // swarm in loose line abreast
        if (Want("k"))
        {
            for (int i = 1; i <= 5; i++)
            {
                PlaningCraft w = SpawnJetSki(C() + R() * (i * 18f * (i % 2 == 0 ? 1 : -1) / 2f) - F() * (8f + i * 6f), c.CurrentHeadingDeg, 50f, $"IRGCN_JetSki_{i + 1}");
                w.AddChild(new JetSkiWander { Craft = w, Seed = i * 7 });
            }
            c.AddChild(new JetSkiWander { Craft = c, Seed = 99 });
            await WaitSeconds(6f);
            await Track($"{tag}_k_swarm_rts300", () => C() - F() * 30f, YawFrom(-F() * 0.5f + R() * 0.85f), 300f, _rig.PitchFor(300f));
            await Track($"{tag}_k2_swarm_120", () => C() - F() * 30f, YawFrom(F() * 0.6f + R() * 0.8f), 120f, -30f);
        }
        Stats("end");
        _rig.HoldFocusY = false;
        GameQuit.Request(GetTree());
    }

    private async Task RunJetSkiFps()
    {
        await WaitFrames(30);
        var (at, hdg) = JetSkiStart(1500f);
        Vector3 f = _ships[0].Forward, r = f.Cross(Vector3.Up).Normalized();
        for (int i = 0; i < 8; i++)
        {
            PlaningCraft c = SpawnJetSki(at + r * ((i % 4) * 20f) - f * ((i / 4) * 25f), hdg, 50f, $"IRGCN_JetSki_{i + 1}");
            c.AddChild(new JetSkiWander { Craft = c, Seed = i * 13 });
        }
        await WaitSeconds(4f);
        var res = new List<string>();
        foreach (var (label, dist, pitch) in new[] { ("close", 60f, -20f), ("rts", 400f, -40f) })
        {
            foreach (bool on in new[] { true, false, true })
            {
                foreach (PlaningCraft c in _jetskis)
                {
                    c.Visible = on;
                    c.Shown = on ? 1f : 0f;
                }
                for (int k = 0; k < 30; k++) { _rig.SetView(_jetskis[0].GlobalPosition, YawTo(-f - r * 0.6f), dist, pitch); await WaitFrames(1); }
                ulong f0 = (ulong)Engine.GetFramesDrawn(), t0 = Time.GetTicksUsec();
                double cpu = 0;
                Ships.Planing.PlaningPerf.Reset();
                for (int k = 0; k < 180; k++)
                {
                    _rig.SetView(_jetskis[0].GlobalPosition, YawTo(-f - r * 0.6f), dist, pitch);
                    await WaitFrames(1);
                    cpu += Performance.GetMonitor(Performance.Monitor.TimeProcess);
                }
                double ms = (Time.GetTicksUsec() - t0) / 1000.0 / ((ulong)Engine.GetFramesDrawn() - f0);
                res.Add($"{label} {(on ? "on" : "off")} {ms:0.00} ms (process {cpu / 180 * 1000:0.00} ms; craft {Ships.Planing.PlaningPerf.Craft / 180:0.00} spray {Ships.Planing.PlaningPerf.Spray / 180:0.00} wake {Ships.Planing.PlaningPerf.Wake / 180:0.00} rider {Ships.Planing.PlaningPerf.Rider / 180:0.00})");
            }
        }
        GD.Print($"jetski-fps (8 craft): {string.Join(", ", res)} (adapter: {RenderingServer.GetVideoAdapterName()})");
        GameQuit.Request(GetTree());
    }

    /// <summary>Headless numbers for the planing settings (no ocean or rendering needed).</summary>
    public static bool JetSkiSelfTest()
    {
        var s = PlaningSettings.Load("res://ships/planing/jetski_planing.tres");
        var mob = Ships.Mobility.MobilitySettings.Load("res://ships/mobility/jetski_mobility.tres");
        bool ok = true;
        foreach (float kn in new[] { 0f, 4f, 7f, 10f, 14f, 17f, 20f, 30f, 45f, 58f })
        {
            float v = kn * PlaningSettings.Knot;
            float ang = Mathf.RadToDeg(s.WakeHalfAngle(v, 3.35f));
            GD.Print($"jetski-selftest {kn,4:0} kn: trim {s.TrimDeg(v),5:0.0} deg planing {s.PlaningShare(v):0.00} hump {s.HumpShare(v):0.00} "
                + $"wake half-angle {ang,5:0.0} deg, ridges {2f * (0.6f + 100f * Mathf.Tan(Mathf.DegToRad(ang))),5:0.0} m apart 100 m astern");
        }
        // spec checks: hump trim 8-12 deg at 10 kn, 2.5-3 at 58 kn; wake 2.2 deg at 58 kn, Kelvin when slow
        ok &= Mathf.Abs(s.TrimDeg(10f * PlaningSettings.Knot) - 10f) < 2f;
        ok &= Mathf.Abs(s.TrimDeg(58f * PlaningSettings.Knot) - 2.8f) < 0.5f;
        ok &= Mathf.Abs(Mathf.RadToDeg(s.WakeHalfAngle(58f * PlaningSettings.Knot, 3.35f)) - 2.2f) < 0.4f;
        ok &= Mathf.Abs(Mathf.RadToDeg(s.WakeHalfAngle(3f * PlaningSettings.Knot, 3.35f)) - 19.47f) < 0.1f;
        if (mob != null)
        {
            float vt = mob.TopSpeed * PlaningSettings.Knot * (1f - mob.TurnSpeedLoss);
            float rate = mob.MaxTurnRateDeg(vt, 0);
            float bank = Mathf.RadToDeg(Mathf.Atan(vt * Mathf.DegToRad(rate) / 9.81f));
            GD.Print($"jetski-selftest full rudder at {vt / PlaningSettings.Knot:0} kn: {rate:0} deg/s, radius {mob.TurnRadius(0):0.0} m "
                + $"({mob.TurnRadius(0) / 3.35f:0.0} L), lean {Mathf.Min(bank, s.MaxBankDeg):0} deg (uncapped {bank:0})");
            ok &= mob.TurnRadius(0) / 3.35f is > 4f and < 9f;   // about 1.5 g at 40 kn
        }
        GD.Print(ok ? "jetski-selftest PASS" : "jetski-selftest FAIL");
        return ok;
    }
}
