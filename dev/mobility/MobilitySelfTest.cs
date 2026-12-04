using System;
using System.Threading.Tasks;
using Godot;
using NavalWargame.Ships;
using NavalWargame.Ships.Mobility;
using NavalWargame.Weapons.Ew;
using NavalWargame.World;

namespace NavalWargame.Dev.Mobility;

/// <summary>
/// Headless check of the phase 4 rules: `godot --headless --path . -- --mobility-selftest`. Part A runs the handling
/// model alone (acceleration, top speed, turn circle, heading orders, turn speed loss, sea state, damage). Part B checks the
/// environment values (sea state from wind, light through the day, weather, sea clutter, gun spread, clock). Part C checks
/// jamming (rules, then Jammer nodes on ships). Part D puts real Ship nodes with mobility files in a scene and orders
/// turns, with game time sped up (never frozen). Prints the readouts. Quits with exit code 1 on any failure.
/// `-- --mobility-fill` instead writes every field into the phase 4 settings files (run once after adding fields).
/// </summary>
public static class MobilitySelfTest
{
    private static int _fails;
    private static void Check(bool ok, string what)
    {
        GD.Print($"{(ok ? "  ok  " : "  FAIL")} {what}");
        if (!ok) _fails++;
    }

    private const float Kn = MobilitySettings.Knot;
    private const string Lcs2 = "res://ships/mobility/lcs2_mobility.tres";
    private const string Warship = "res://ships/mobility/placeholder_warship_mobility.tres";
    private const string Boat = "res://ships/mobility/small_boat_mobility.tres";

    public static void Fill(SceneTree tree)
    {
        foreach (var f in Tuning.TuningCatalog.Discover())
            if (f.Path.StartsWith("res://ships/mobility/") || f.Path.StartsWith("res://world/conditions/") || f.Path.StartsWith("res://weapons/ew/"))
                GD.Print($"fill {f.Path}: {f.Save()}");
        GameQuit.Request(tree);
    }

    public static async void Run(SceneTree tree)
    {
        try
        {
            PartA();
            PartB();
            await PartC(tree);
            await PartD(tree);
            GD.Print("\n--- Readouts ---");
            foreach (var m in MobilitySettings.All()) GD.Print($"\n[{m.DisplayName}]\n{m.Readout()}");
            GD.Print($"\n[Environment]\n{ConditionsSettings.Load().Readout()}");
            GD.Print($"\n[Electronic warfare]\n{EwRules.Load().Readout()}");
        }
        catch (Exception e) { GD.Print("  FAIL exception: " + e); _fails++; }
        Engine.TimeScale = 1.0;
        GD.Print(_fails == 0 ? "MOBILITY SELFTEST PASS" : $"MOBILITY SELFTEST FAILED ({_fails})");
        GameQuit.Request(tree, _fails == 0 ? 0 : 1);
    }

    /// <summary>Runs a handling model for this long (s) at 20 steps a second; returns the path (x east, y south).</summary>
    private static Vector2 Run(ShipHandling h, float seconds, int sea, float dmg, Action<float, Vector2> each = null)
    {
        Vector2 p = Vector2.Zero;
        const float dt = 0.05f;
        for (float t = 0f; t < seconds; t += dt)
        {
            h.Step(dt, sea, dmg);
            float a = Mathf.DegToRad(h.HeadingDeg);
            p += new Vector2(Mathf.Sin(a), -Mathf.Cos(a)) * h.Speed * dt;
            each?.Invoke(t, p);
        }
        return p;
    }

    // ---------------------------------------------------------------- A: handling alone
    private static void PartA()
    {
        GD.Print("--- A: handling ---");
        var lcs = MobilitySettings.Load(Lcs2);
        var ws = MobilitySettings.Load(Warship);
        var boat = MobilitySettings.Load(Boat);
        Check(lcs != null && ws != null && boat != null, "mobility files load");

        // acceleration: 0 to top speed takes TopSpeed / Acceleration seconds
        var h = new ShipHandling(ws) { OrderedSpeed = 100f };
        float tTop = -1f;
        Run(h, 300f, 0, 1f, (t, _) => { if (tTop < 0f && h.Speed >= ws.TopSpeed * Kn - 1e-3f) tTop = t; });
        float expect = ws.TopSpeed / ws.Acceleration;
        Check(Mathf.Abs(tTop - expect) < 0.5f, $"0 to {ws.TopSpeed} kn in {tTop:0.0} s (rule {expect:0.0} s)");
        Check(Mathf.IsEqualApprox(h.Speed, ws.TopSpeed * Kn), $"an order above top speed stops at top speed ({h.Speed / Kn:0.0} kn)");
        h.OrderedSpeed = 0f;
        float tStop = -1f;
        Run(h, 300f, 0, 1f, (t, _) => { if (tStop < 0f && h.Speed <= 0f) tStop = t; });
        Check(Mathf.Abs(tStop - ws.TopSpeed / ws.Deceleration) < 0.5f, $"full stop in {tStop:0.0} s (rule {ws.TopSpeed / ws.Deceleration:0.0} s)");

        // full rudder: the path's width once settled equals the turn circle; speed settles at (1 - loss) of the order
        var c = new ShipHandling(lcs) { Speed = 20f * Kn, OrderedSpeed = 20f * Kn, Rudder = 1f };
        Run(c, 200f, 0, 1f);      // settle into the turn
        float minX = float.MaxValue, maxX = float.MinValue;
        float period = 360f / lcs.MaxTurnRateDeg(c.Speed, 0) + 5f;
        Run(c, period, 0, 1f, (_, p) => { minX = Mathf.Min(minX, p.X); maxX = Mathf.Max(maxX, p.X); });
        float dia = maxX - minX;
        Check(Mathf.Abs(dia - lcs.TurnCircle) < lcs.TurnCircle * 0.02f, $"full-rudder circle {dia:0} m (setting {lcs.TurnCircle:0} m)");
        Check(Mathf.Abs(c.Speed - 20f * Kn * (1f - lcs.TurnSpeedLoss)) < 0.05f, $"speed in the turn {c.Speed / Kn:0.0} kn (rule {20f * (1f - lcs.TurnSpeedLoss):0.0} kn)");

        // rudder time: full rate reached after RudderTime
        var r = new ShipHandling(lcs) { Speed = 20f * Kn, OrderedSpeed = 20f * Kn, Rudder = 1f };
        Run(r, lcs.RudderTime * 0.5f, 0, 1f);
        float half = Mathf.Abs(r.RudderNow);
        Run(r, lcs.RudderTime * 0.5f + 0.1f, 0, 1f);
        Check(Mathf.Abs(half - 0.5f) < 0.02f && Mathf.IsEqualApprox(r.RudderNow, 1f), $"rudder half over at half the rudder time ({half:0.00}), full at the rudder time");

        // heading orders: reach without overshoot, both ways round, the short way
        foreach (var (from, to) in new[] { (0f, 90f), (0f, 270f), (350f, 20f), (10f, 190f) })
        {
            var o = new ShipHandling(lcs) { Speed = 25f * Kn, OrderedSpeed = 25f * Kn, HeadingDeg = from, OrderedHeadingDeg = to };
            float over = 0f, tReach = -1f;
            float dir = Mathf.Sign(Mathf.Wrap(to - from, -180f, 180f));
            if (dir == 0f) dir = 1f;
            Run(o, 400f, 0, 1f, (t, _) =>
            {
                float e = Mathf.Wrap(o.HeadingDeg - to, -180f, 180f) * dir;   // > 0 = past the order
                if (tReach < 0f && Mathf.Abs(e) < 1f) tReach = t;
                if (tReach >= 0f) over = Mathf.Max(over, e);
            });
            float err = Mathf.Abs(Mathf.Wrap(o.HeadingDeg - to, -180f, 180f));
            Check(tReach > 0f && err < 0.5f && over < 1.5f && Mathf.Abs(o.TurnRateDeg) < 0.05f,
                $"heading {from:0} -> {to:0}: on course after {tReach:0} s, overshoot {over:0.0} deg, final error {err:0.00} deg");
        }

        // a stopped ship does not turn
        var still = new ShipHandling(lcs) { Rudder = 1f };
        Run(still, 30f, 0, 1f);
        Check(still.HeadingDeg == 0f, "a stopped ship does not turn");

        // sea state: no loss below the penalty sea state, losses above, never below the floor; the circle grows
        Check(lcs.SeaSpeedShare(lcs.SeaStatePenaltyFrom - 1) == 1f, $"sea state {lcs.SeaStatePenaltyFrom - 1}: full speed");
        float s9 = lcs.SeaSpeedShare(9);
        Check(s9 < 1f && s9 >= lcs.MinSeaSpeedShare && lcs.SeaSpeedShare(lcs.SeaStatePenaltyFrom) > s9, $"rougher seas cost more speed (sea state {lcs.SeaStatePenaltyFrom}: x{lcs.SeaSpeedShare(lcs.SeaStatePenaltyFrom):0.00}, 9: x{s9:0.00})");
        Check(boat.SeaSpeedShare(9) == Mathf.Max(boat.MinSeaSpeedShare, 1f - boat.SpeedLossPerSeaState * (10 - boat.SeaStatePenaltyFrom)), $"small boat in sea state 9: x{boat.SeaSpeedShare(9):0.00} (floor {boat.MinSeaSpeedShare})");
        Check(lcs.TurnRadius(9) > lcs.TurnRadius(0), $"turn circle grows in heavy seas ({lcs.TurnRadius(0) * 2f:0} -> {lcs.TurnRadius(9) * 2f:0} m)");
        var rough = new ShipHandling(lcs) { Speed = lcs.TopSpeed * Kn, OrderedSpeed = 100f };
        Run(rough, 120f, 9, 1f);
        Check(Mathf.Abs(rough.Speed - lcs.TopSpeedMs(9)) < 0.01f, $"at full order in sea state 9 the LCS 2 slows to {rough.Speed / Kn:0.0} kn");

        // damage: the share caps top speed; 0 stops the ship
        var dmg = new ShipHandling(lcs) { Speed = lcs.TopSpeed * Kn, OrderedSpeed = 100f };
        Run(dmg, 120f, 0, 0.5f);
        Check(Mathf.Abs(dmg.Speed - lcs.TopSpeed * Kn * 0.5f) < 0.01f, $"half propulsion: top speed {dmg.Speed / Kn:0.0} kn");
        Run(dmg, 120f, 0, 0f);
        Check(dmg.Speed == 0f, "no propulsion: the ship stops");
    }

    // ---------------------------------------------------------------- B: environment
    private static void PartB()
    {
        GD.Print("--- B: environment ---");
        var file = ConditionsSettings.Load();
        Check(file != null && file.ResourcePath == ConditionsSettings.Path, "environment file loads");
        Check(file.Weather != null && file.Weather.DisplayName == "Clear", $"default weather file: {file.Weather?.DisplayName}");
        float wind0 = Wind.Speed;
        double el0 = Conditions.Elapsed;
        var s = (ConditionsSettings)file.Duplicate();
        Conditions.Use(s);
        try
        {
            Wind.Speed = 7.5f;
            Check(Conditions.SeaState == 3, $"7.5 m/s wind (the game's default): sea state {Conditions.SeaState}");
            Wind.Speed = 15f;
            Check(Conditions.SeaState == 6, $"15 m/s wind: sea state {Conditions.SeaState}");
            Wind.Speed = 0f;
            Check(Conditions.SeaState == 0, "no wind: sea state 0");
            s.SeaStateFromWind = false; s.SeaState = 5;
            Check(Conditions.SeaState == 5, "fixed sea state");

            s.TimeOfDay = 12f; Conditions.Elapsed = 0;
            float noon = Conditions.Light;
            s.TimeOfDay = 0f;
            float night = Conditions.Light;
            s.TimeOfDay = s.Sunrise;
            float dawn = Conditions.Light;
            Check(noon == 1f && night == 0f && dawn > 0.3f && dawn < 0.7f, $"light: noon {noon:0.00}, midnight {night:0.00}, sunrise {dawn:0.00}");
            s.TimeOfDay = 12f; s.HoursPerMinute = 1f; Conditions.Elapsed = 6.5 * 60.0;
            Check(Mathf.Abs(Conditions.Hour - 18.5f) < 1e-3f && Conditions.Light < 0.5f, $"clock at 1 h per minute: 6.5 min after noon it is {Conditions.Hour:0.00} h, light {Conditions.Light:0.00}");
            s.HoursPerMinute = 0f; Conditions.Elapsed = 0;

            s.SeaState = 3; s.TimeOfDay = 12f;
            float dayRange = Conditions.VisualRange(20000f);
            s.TimeOfDay = 0f;
            float nightRange = Conditions.VisualRange(20000f);
            Check(dayRange == 20000f && Mathf.IsEqualApprox(nightRange, 20000f * s.NightVisualShare), $"20 km lookout: {dayRange / 1000f:0.#} km by day, {nightRange / 1000f:0.#} km at night");
            s.TimeOfDay = 12f;
            s.WeatherFile = "res://world/conditions/weather/fog.tres";
            Check(Conditions.VisualRange(20000f) <= s.Weather.Visibility * 1000f && Conditions.VisualRange(20000f) < dayRange, $"fog: lookout limited to {Conditions.VisualRange(20000f) / 1000f:0.#} km");
            s.WeatherFile = "res://world/conditions/weather/storm.tres";
            Check(Conditions.RadarShare() < 1f && Conditions.Light < 1f, $"storm: radar x{Conditions.RadarShare():0.00}, light {Conditions.Light:0.00}");
            s.WeatherFile = "res://world/conditions/weather/clear.tres";

            Check(Conditions.RadarShare(3f) == 1f && Conditions.GunSpreadFactor == 1f, "calm sea (3): no clutter, no extra gun spread");
            s.SeaState = 7;
            Check(Conditions.RadarShare(3f) < 1f && Conditions.RadarShare(30f) == 1f, $"sea state 7: radar on a low target x{Conditions.RadarShare(3f):0.00}, on a tall one x{Conditions.RadarShare(30f):0.00}");
            Check(Conditions.VisualRange(20000f, 3f) < Conditions.VisualRange(20000f, 30f), "sea state 7: small boats hide in the waves");
            Check(Conditions.GunSpreadFactor > 1f, $"sea state 7: gun spread x{Conditions.GunSpreadFactor:0.00}");
        }
        finally
        {
            Conditions.Use(null);
            Wind.Speed = wind0;
            Conditions.Elapsed = el0;
        }
        Check(Conditions.Settings == file, "back on the project file");
    }

    // ---------------------------------------------------------------- C: electronic warfare
    private static async Task PartC(SceneTree tree)
    {
        GD.Print("--- C: electronic warfare ---");
        var r = EwRules.Load();
        Check(r != null && r.ResourcePath == EwRules.Path, "EW rules file loads");
        Check(r.ShareFor(0f, 0f) == 1f, "no jamming: full range");
        Check(r.ShareFor(1f, 0f) < 1f && r.ShareFor(2f, 0f) < r.ShareFor(1f, 0f) || r.ShareFor(2f, 0f) == r.BurnThroughShare, $"more jamming, less range (1 unit x{r.ShareFor(1f, 0f):0.00}, 2 units x{r.ShareFor(2f, 0f):0.00})");
        Check(r.ShareFor(1f, 0.5f) > r.ShareFor(1f, 0f), $"resistance helps (0.5: x{r.ShareFor(1f, 0.5f):0.00})");
        Check(r.ShareFor(100f, 0f) == r.BurnThroughShare, $"burn-through floor x{r.BurnThroughShare:0.00}");
        Check(r.ShareFor(1f, 1f) == 1f, "a fully resistant sensor ignores jamming");

        var world = new Node3D { Name = "EwWorld" };
        tree.Root.AddChild(world);
        var jamShip = new Ship { Name = "JamShip", Length = 135f, Beam = 17f, Speed = 0f, Position = Vector3.Zero };
        var sensorShip = new Ship { Name = "SensorShip", Length = 135f, Beam = 17f, Speed = 0f, Position = new Vector3(30000f, 0f, 0f) };
        world.AddChild(jamShip);
        world.AddChild(sensorShip);
        var jam = new Jammer { Name = "Jammer" };
        jamShip.AddChild(jam);
        await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        var js = jam.Settings;
        Check(js != null, $"reference jammer file loads ({js?.DisplayName})");
        Vector3 at = sensorShip.GlobalPosition;
        float share = Ew.RangeShare(at, EwBand.SearchRadar, 0f, sensorShip);
        Check(Mathf.IsEqualApprox(share, r.ShareFor(js.Strength, 0f)) && share < 1f, $"search radar 30 km from the jammer: range x{share:0.00}");
        Check(Ew.RangeShare(jamShip.GlobalPosition, EwBand.SearchRadar, 0f, jamShip) == 1f, "a jammer does not jam its own ship's sensors");
        Check(Ew.RangeShare(new Vector3(js.Range + 1000f, 0f, 0f), EwBand.SearchRadar, 0f) == 1f, "beyond the jammer's reach: full range");
        Check(Ew.RangeShare(at, EwBand.Datalink, 0f, sensorShip) == (js.Datalinks ? share : 1f), "bands the jammer does not work against are untouched");
        var j2 = new Jammer { Name = "Jammer2" };
        jamShip.AddChild(j2);
        Check(Ew.RangeShare(at, EwBand.SearchRadar, 0f, sensorShip) < share || Ew.RangeShare(at, EwBand.SearchRadar, 0f, sensorShip) == r.BurnThroughShare, "two jammers add up");
        jamShip.RemoveChild(j2);
        j2.QueueFree();
        jam.Active = false;
        Check(Ew.RangeShare(at, EwBand.SearchRadar, 0f, sensorShip) == 1f, "switched off: no jamming");
        jam.Active = true;
        jamShip.Sunk = true;
        Check(Ew.RangeShare(at, EwBand.SearchRadar, 0f, sensorShip) == 1f, "a sunk ship's jammer stops");
        world.QueueFree();
        await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
    }

    // ---------------------------------------------------------------- D: ships in a scene
    private static async Task PartD(SceneTree tree)
    {
        GD.Print("--- D: ships in a scene ---");
        var world = new Node3D { Name = "MobilityWorld" };
        tree.Root.AddChild(world);
        var lcs = new Ship { Name = "Lcs2", MobilityPath = Lcs2, Length = 127.4f, Beam = 22f, Draft = 4.5f, Speed = 12f, HeadingDeg = 0f, Position = Vector3.Zero };
        var boat = new Ship { Name = "Boat", MobilityPath = Boat, Length = 9f, Beam = 2.6f, Draft = 0.6f, Speed = 15f, HeadingDeg = 45f, Position = new Vector3(-600, 0, 0) };
        var plain = new Ship { Name = "NoMobility", Length = 135f, Beam = 17f, Speed = 11f, HeadingDeg = 0f, Position = new Vector3(1200, 0, 0) };
        foreach (var s in new[] { lcs, boat, plain }) world.AddChild(s);
        await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        Check(lcs.Handling != null && boat.Handling != null && plain.Handling == null, "ships with a mobility file get handling rules, others do not");

        float wind0 = Wind.Speed;
        Wind.Speed = 7.5f;
        lcs.TargetSpeed = 20f * Kn;
        lcs.OrderHeading(90f);
        boat.OrderHeading(270f);
        plain.OrderHeading(90f);          // ignored: no mobility file
        Engine.TimeScale = 20.0;
        ulong t0 = Time.GetTicksMsec();
        Vector3 start = lcs.GlobalPosition;
        while (Time.GetTicksMsec() - t0 < 30000)
        {
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
            if (Mathf.Abs(Mathf.Wrap(lcs.CurrentHeadingDeg - 90f, -180f, 180f)) < 0.5f && Mathf.Abs(lcs.Handling.TurnRateDeg) < 0.05f
                && Mathf.Abs(Mathf.Wrap(boat.CurrentHeadingDeg - 270f, -180f, 180f)) < 0.5f && lcs.Time > 60f) break;
        }
        Engine.TimeScale = 1.0;
        Check(Mathf.Abs(Mathf.Wrap(lcs.CurrentHeadingDeg - 90f, -180f, 180f)) < 0.5f, $"LCS 2 ordered to 090: heading {lcs.CurrentHeadingDeg:0.0} after {lcs.Time:0} s of game time");
        Vector3 moved = lcs.GlobalPosition - start;
        Check(moved.X > 0f && moved.Z < 0f, $"it moved north then east ({moved.X:0} m east, {-moved.Z:0} m north)");
        Check(Mathf.Abs(Mathf.Wrap(boat.CurrentHeadingDeg - 270f, -180f, 180f)) < 0.5f, $"small boat ordered from 045 to 270: heading {boat.CurrentHeadingDeg:0.0}");
        Check(Mathf.Abs(plain.CurrentHeadingDeg) < 0.01f && Mathf.IsEqualApprox(plain.Speed, 11f), "ship without a mobility file: course and speed as before");
        Check(Mathf.Abs(lcs.Speed - 20f * Kn) < 0.3f, $"LCS 2 back up to the ordered speed after the turn ({lcs.Speed / Kn:0.0} kn)");

        // rough sea from the wind: the ordered top speed falls to the sea-state share
        var mob = lcs.Handling.S;
        lcs.TargetSpeed = 100f;
        lcs.Speed = mob.TopSpeed * Kn;
        Wind.Speed = 40f;            // sea state 9
        Engine.TimeScale = 20.0;
        t0 = Time.GetTicksMsec();
        while (Time.GetTicksMsec() - t0 < 20000 && lcs.Speed > mob.TopSpeedMs(9) + 0.01f)
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        Engine.TimeScale = 1.0;
        Check(Mathf.Abs(lcs.Speed - mob.TopSpeedMs(9)) < 0.05f, $"storm wind (sea state {Conditions.SeaState}): LCS 2 at full order makes {lcs.Speed / Kn:0.0} kn of {mob.TopSpeed:0} kn");
        Wind.Speed = wind0;
        world.QueueFree();
        await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
    }
}
