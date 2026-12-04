using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using NavalWargame.Sensors.Radar;
using NavalWargame.Ships;
using NavalWargame.Ships.Vision;
using NavalWargame.Weapons;
using NavalWargame.Weapons.Ew;
using NavalWargame.World;

namespace NavalWargame.Dev.Radar;

/// <summary>
/// Headless check of radar detection and track files: `godot --headless --path . -- --radar-selftest`.
/// Part A checks the return-strength rule alone (range, power, gain, cross-section, aspect, weather, sea clutter, Doppler,
/// chance per scan, measuring error). Part B puts real ships of two sides in a scene with game time sped up (never
/// frozen) and checks the track files: opening, firming, quality by return strength, estimated position and speed,
/// coasting and dropping, the horizon, land, a knocked-out radar, jamming, own side left out, a flying contact and a
/// chaff cloud that gets its echo by itself. Part C checks the optional fog-of-war link. Prints the readouts.
/// Quits with exit code 1 on any failure. `-- --radar-fill` instead writes every field into the radar files.
/// </summary>
public static class RadarSelfTest
{
    private static int _fails;
    private static void Check(bool ok, string what)
    {
        GD.Print($"{(ok ? "  ok  " : "  FAIL")} {what}");
        if (!ok) _fails++;
    }

    private const string Lcs2 = "res://sensors/radar/classes/lcs2_radar.tres";
    private const string Warship = "res://sensors/radar/classes/placeholder_warship_radar.tres";
    private const string Boat = "res://sensors/radar/classes/small_boat_radar.tres";

    public static void Fill(SceneTree tree)
    {
        foreach (var f in Tuning.TuningCatalog.Discover())
            if (f.Path.StartsWith("res://sensors/radar/"))
                GD.Print($"fill {f.Path}: {f.Save()}");
        GameQuit.Request(tree);
    }

    public static async void Run(SceneTree tree)
    {
        var cond = (ConditionsSettings)ConditionsSettings.Load().Duplicate();
        cond.SeaStateFromWind = false; cond.SeaState = 3; cond.TimeOfDay = 12f; cond.HoursPerMinute = 0f;
        cond.WeatherFile = "res://world/conditions/weather/clear.tres";
        Conditions.Use(cond);
        var rules = RadarRules.Load();
        var saved = (RadarRules)rules.Duplicate();
        var vision = VisionRules.Load();
        bool savedHorizon = vision.UseHorizon, savedLand = vision.LandBlocks;
        RadarModel.Rng.Seed = 20261204;
        try
        {
            PartA(rules, cond);
            await PartB(tree, rules);
            await PartC(tree, rules);
            GD.Print("\n--- Readouts ---");
            GD.Print($"\n[{rules.DisplayName}]\n{rules.Readout()}");
            foreach (var s in RadarSettings.All()) GD.Print($"\n[{s.DisplayName}]\n{s.Readout()}");
            foreach (var f in RadarFit.All()) GD.Print($"\n[{f.DisplayName}]\n{f.Readout()}");
            foreach (var e in RadarEchoSettings.All()) GD.Print($"\n[{e.DisplayName}]\n{e.Readout()}");
        }
        catch (Exception e) { GD.Print("  FAIL exception: " + e); _fails++; }
        finally
        {
            foreach (var p in rules.GetPropertyList())
            {
                var name = p["name"].AsStringName();
                if (((PropertyUsageFlags)p["usage"].AsInt32() & PropertyUsageFlags.Storage) != 0 && name != "script" && name != "resource_path")
                    rules.Set(name, saved.Get(name));
            }
            vision.UseHorizon = savedHorizon; vision.LandBlocks = savedLand;
            Sight.LandHeight = null;
            Conditions.Use(null);
            Engine.TimeScale = 1.0;
        }
        GD.Print(_fails == 0 ? "RADAR SELFTEST PASS" : $"RADAR SELFTEST FAILED ({_fails})");
        GameQuit.Request(tree, _fails == 0 ? 0 : 1);
    }

    private static bool Near(float a, float b, float tol = 0.05f) => Mathf.Abs(a - b) <= tol;

    // ---------------------------------------------------------------- A: the return-strength rule alone
    private static void PartA(RadarRules rules, ConditionsSettings cond)
    {
        GD.Print("--- A: return strength ---");
        Check(rules.ResourcePath == RadarRules.Path, "radar rules file loads");
        var lcs = RadarFit.Load(Lcs2);
        var ws = RadarFit.Load(Warship);
        var boat = RadarFit.Load(Boat);
        Check(lcs != null && ws != null && boat != null, "radar fits load for the LCS 2, the placeholder warship and the small boat");
        Check(lcs != null && System.Linq.Enumerable.Count(lcs.Mounts()) == 3 && lcs.EchoSettings != null, "the LCS 2 carries three radars and has an echo");
        Check(boat != null && !System.Linq.Enumerable.Any(boat.Mounts()) && boat.EchoSettings != null, "the small boat has no radar but has an echo");
        Check(System.Linq.Enumerable.Count(RadarEchoSettings.All()) >= 7, $"{System.Linq.Enumerable.Count(RadarEchoSettings.All())} echo files (ships, missiles, interceptor, chaff)");

        var refR = new RadarSettings { Power = rules.ReferencePower, AntennaGain = rules.ReferenceGain, MaxRange = 1000f };
        float R0 = rules.ReferenceRange * 1000f, cs0 = rules.ReferenceCrossSection;
        float at0 = RadarModel.OpenDb(rules, refR, R0, cs0, 100f, 0f);
        Check(Near(at0, 0f), $"reference radar, reference target, reference range: {at0:+0.00;-0.00} dB (the threshold)");
        Check(Near(RadarModel.OpenDb(rules, refR, R0 * 0.5f, cs0, 100f, 0f), 12.04f), "half the range: +12 dB (fourth-power law)");
        var strong = (RadarSettings)refR.Duplicate(); strong.Power *= 10f;
        Check(Near(RadarModel.OpenDb(rules, strong, R0, cs0, 100f, 0f), 10f), "ten times the power: +10 dB");
        strong = (RadarSettings)refR.Duplicate(); strong.AntennaGain += 3f;
        Check(Near(RadarModel.OpenDb(rules, strong, R0, cs0, 100f, 0f), 6f), "3 dB more antenna gain: +6 dB (send and receive)");
        strong = (RadarSettings)refR.Duplicate(); strong.Losses = 4f;
        Check(Near(RadarModel.OpenDb(rules, strong, R0, cs0, 100f, 0f), -4f), "4 dB of radar losses: −4 dB");
        Check(Near(RadarModel.OpenDb(rules, refR, R0, cs0 * 10f, 100f, 0f), 10f), "ten times the cross-section: +10 dB");

        var vision = VisionRules.Load();
        vision.UseHorizon = false;
        float det = RadarModel.DetectionRange(rules, refR, 25f, cs0, 100f, 0f, out _);
        Check(Near(det, R0, 2f), $"50% range of the reference pair: {det / 1000f:0.#} km");
        Check(Near(RadarModel.DetectionRange(rules, refR, 25f, cs0 / 16f, 100f, 0f, out _), R0 * 0.5f, 2f), "a target 16 times smaller is seen at half the range");
        vision.UseHorizon = true;
        float hz = vision.Horizon(25f, 2.5f, SightBy.Radar);
        var big = (RadarSettings)refR.Duplicate(); big.Power *= 1e6f;
        Check(Near(RadarModel.DetectionRange(rules, big, 25f, cs0, 2.5f, 0f, out string cut), hz, 2f) && cut == " h", $"a huge radar is cut to the horizon against a 2.5 m boat: {hz / 1000f:0.#} km");
        var nav = (RadarSettings)refR.Duplicate(); nav.MaxAltitude = 500f;
        Check(RadarModel.DetectionRange(rules, nav, 25f, cs0, 2000f, 0f, out _) == 0f, "a radar with a flat beam (500 m) does not see a contact at 2000 m");

        var echo = new RadarEchoSettings { CrossSection = 1000f, BowOnFactor = 0.3f };
        Check(Near(echo.CrossSectionAt(90f), 1000f, 0.5f) && Near(echo.CrossSectionAt(0f), 300f, 0.5f) && Near(echo.CrossSectionAt(180f), 300f, 0.5f), "aspect: 1000 m² from the beam, 300 m² bow-on and stern-on");

        // weather (environment file)
        cond.WeatherFile = "res://world/conditions/weather/fog.tres";
        float share = cond.Weather.RadarRangeShare;
        vision.UseHorizon = false;
        float fogRange = RadarModel.DetectionRange(rules, refR, 25f, cs0, 100f, 0f, out _);
        Check(Near(fogRange, Mathf.Min(R0 * share, 1e6f), 5f), $"fog (radar share {share:0.00}): {RadarModel.WeatherDb(refR):0.0} dB lost, range {fogRange / 1000f:0.#} km (the fog of war agrees)");
        var wet = (RadarSettings)refR.Duplicate(); wet.WeatherSensitivity = 2f;
        Check(Near(RadarModel.DetectionRange(rules, wet, 25f, cs0, 100f, 0f, out _), R0 * share * share, 5f), "a radar twice as sensitive to weather loses twice the dB");
        cond.WeatherFile = "res://world/conditions/weather/clear.tres";
        vision.UseHorizon = true;

        // sea clutter on low contacts; Doppler for fast ones
        cond.SeaState = 7;
        float low = RadarModel.ClutterDb(refR, 2.5f, 5f);
        Check(low > 0f && RadarModel.ClutterDb(refR, 25f, 5f) == 0f, $"sea state 7: {low:0.0} dB of clutter on a 2.5 m boat, none on a 25 m ship");
        var mti = (RadarSettings)refR.Duplicate(); mti.ClutterRejection = 0.75f; mti.DopplerSpeed = 50f;
        Check(Near(RadarModel.ClutterDb(mti, 5f, 290f), low * 0.25f, 0.01f) && Near(RadarModel.ClutterDb(mti, 5f, 10f), low, 0.01f), "clutter rejection 0.75 removes three quarters of it for a 290 m/s sea-skimmer, none for a 10 m/s boat");
        cond.SeaState = 3;
        Check(RadarModel.ClutterDb(refR, 2.5f, 5f) == 0f || cond.RoughSteps(3) > 0, "sea state 3 (calm by the environment file): no clutter");

        // chance per scan and measuring error
        Check(Near(rules.Chance(0f), 0.5f, 0.001f) && Near(rules.Chance(rules.Fluctuation), 0.9f, 0.001f) && Near(rules.Chance(-rules.Fluctuation), 0.1f, 0.001f),
            $"chance per scan: 50% at the threshold, 90% at +{rules.Fluctuation:0.#} dB, 10% at −{rules.Fluctuation:0.#} dB");
        float e0 = RadarModel.MeasureError(refR, 20000f, 0f), e20 = RadarModel.MeasureError(refR, 20000f, 20f);
        Check(Near(e20, e0 / 10f, 0.5f), $"measuring error at 20 km: ±{e0:0} m at the threshold, ±{e20:0} m at +20 dB");
        Check(rules.QualityOf(0f) < rules.QualityOf(10f) && Near(rules.QualityOf(rules.QualityFullAt), 1f, 0.001f), "quality of one detection rises with return strength");
    }

    // ---------------------------------------------------------------- B: ships, track files
    private static Ship _p, _e, _friend;
    private static Node3D _world;

    private static async Task Frames(SceneTree tree, int n = 2)
    {
        for (int i = 0; i < n; i++) await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
    }

    private static async Task Wait(SceneTree tree, double gameSeconds)
    {
        double end = TrackFiles.Now + gameSeconds;
        ulong guard = Time.GetTicksMsec() + 60000;
        while (TrackFiles.Now < end && Time.GetTicksMsec() < guard) await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
    }

    private static readonly Vector3 Off = new(1_000_000f, 0f, 0f);
    private static void EnemyAt(float km) => _e.Position = new Vector3(km * 1000f, 0f, 0f);
    private static RadarTrack Held(Ship s, int side = 0) => TrackFiles.Find(side, s);
    private static float ScanTime => 2.5f * Mathf.Max(RadarSettings.Load("res://sensors/radar/sets/sea_giraffe.tres").ScanPeriod,
        RadarSettings.Load("res://sensors/radar/sets/search_radar.tres").ScanPeriod);

    private static async Task PartB(SceneTree tree, RadarRules rules)
    {
        GD.Print("--- B: track files ---");
        // far from anything the main scene may have put up, whose radars are paused for the test
        _world = new Node3D { Name = "RadarWorld", Position = Off };
        tree.Root.AddChild(_world);
        foreach (var r in ShipRadar.All.ToArray()) r.ProcessMode = Node.ProcessModeEnum.Disabled;
        _p = new Ship { Name = "Player", Side = 0, RadarPath = Lcs2, HullClassPath = "res://ships/hulls/lcs2/lcs2_hull.tres", Length = 127f, Beam = 22f, Speed = 0f, HeadingDeg = 0f };
        _e = new Ship { Name = "Enemy", Side = 1, RadarPath = Warship, Length = 135f, Beam = 17f, Speed = 0f, HeadingDeg = 0f, Position = new Vector3(10000f, 0f, 0f) };
        _friend = new Ship { Name = "Friend", Side = 0, RadarPath = Warship, Length = 135f, Beam = 17f, Speed = 0f, Position = new Vector3(0f, 0f, 3000f) };
        foreach (var s in new[] { _p, _e, _friend }) _world.AddChild(s);
        await Frames(tree);
        Check(_p.GetNodeOrNull<ShipRadar>("Radar") != null && RadarEcho.For(_e) != null && RadarEcho.For(_e).Side == 1, "ships get their radars and echoes from the radar file; the echo takes the ship's side");
        TrackFiles.Clear();
        Engine.TimeScale = 8.0;

        // close: firm, high quality, accurate
        int[] opened = { 0 }, firmed = { 0 };
        Action<RadarTrack> onOpen = _ => opened[0]++, onFirm = _ => firmed[0]++;
        TrackFiles.Opened += onOpen; TrackFiles.Firmed += onFirm;
        await Wait(tree, 4f * ScanTime);
        var t = Held(_e);
        Check(t != null && t.State == TrackState.Firm, $"enemy beam-on at 10 km: track {t?.Name} {t?.State}, after {t?.Hits} detections");
        Check(opened[0] >= 1 && firmed[0] >= 1, "opened and firmed events fire");
        float off = t == null ? 1e9f : new Vector2(TrackFiles.EstimateNow(t).X - _e.GlobalPosition.X, TrackFiles.EstimateNow(t).Z - _e.GlobalPosition.Z).Length();
        Check(t != null && t.Quality > 0.7f && off < 4f * t.Error + 30f, $"quality {t?.Quality:0.00} (last return {t?.LastDb:+0;-0} dB), estimate {off:0} m off, error ±{t?.Error:0} m");
        Check(t != null && t.Category == TrackCategory.Surface && t.Size == TrackSize.Medium, $"classified {t?.Category} {t?.Size}");
        Check(Held(_p, 1) is { Live: true }, "the enemy's radar holds a track on the player's ship too");
        Check(Held(_friend) == null && Held(_p) == null, "no track on own-side ships (or on itself)");
        float closeQ = t?.Quality ?? 0f;
        TrackFiles.Opened -= onOpen; TrackFiles.Firmed -= onFirm;

        // far: return a few dB over the threshold -> lower quality, larger error
        TrackFiles.Clear();
        var giraffe = RadarSettings.Load("res://sensors/radar/sets/sea_giraffe.tres");
        float r50 = RadarModel.DetectionRange(rules, giraffe, 25f, RadarEchoSettings.Load("res://sensors/radar/echoes/placeholder_warship_echo.tres").CrossSection, 25f, 0f, out string cut);
        float farKm = r50 * Mathf.Pow(10f, -4f / 40f) / 1000f;
        EnemyAt(farKm);
        await Wait(tree, 8f * ScanTime);
        t = Held(_e);
        Check(t != null && t.Quality < closeQ && t.Quality < 0.6f, $"enemy at {farKm:0.#} km (about +4 dB{cut}): quality {t?.Quality:0.00}, error ±{t?.Error:0} m (close: {closeQ:0.00})");

        // out of cover -> coasting, then dropped
        EnemyAt(150f);
        await Wait(tree, rules.CoastAfter + ScanTime);
        t = Held(_e);
        float coastErr = t?.Error ?? 0f;
        Check(t != null && t.State == TrackState.Coasting, $"enemy taken beyond the horizon: track {t?.State}, quality {t?.Quality:0.00}, error grown to ±{coastErr:0} m");
        await Wait(tree, rules.DropAfter - rules.CoastAfter + ScanTime);
        Check(Held(_e) == null, $"and dropped {rules.DropAfter:0} s after the last detection");

        // land in between
        EnemyAt(10f);
        Sight.LandHeight = w => Mathf.Abs(w.X - Off.X - 5000f) < 400f ? 300f : -50f;
        await Wait(tree, 3f * ScanTime);
        Check(Held(_e) == null, "a 300 m ridge between the ships: no track");
        Sight.LandHeight = null;

        // knocked-out radars
        var sys = _p.Damage?.State?.Systems;
        if (sys != null && sys.ContainsKey("SeaGiraffe") && sys.ContainsKey("NavRadar_Mast") && sys.ContainsKey("NavRadar_Fwd"))
        {
            foreach (var n in new[] { "SeaGiraffe", "NavRadar_Mast", "NavRadar_Fwd" }) sys[n].Down = true;
            _friend.Sunk = true;   // a sunk ship's radar does not scan either
            int before = _p.GetNode<ShipRadar>("Radar").ScansOf(1);
            await Wait(tree, 3f * ScanTime);
            Check(Held(_e) == null && _p.GetNode<ShipRadar>("Radar").ScansOf(1) == before, "the player's three radars knocked out and the friend sunk: no scans, no track");
            foreach (var n in new[] { "SeaGiraffe", "NavRadar_Mast", "NavRadar_Fwd" }) sys[n].Down = false;
            _friend.Sunk = false;
        }
        else Check(false, "radar knock-out check needs the LCS 2 hull's radar systems");

        // the friend is now the one who holds it (shared side files)
        await Wait(tree, 4f * ScanTime);
        t = Held(_e);
        Check(t != null && t.Live && TrackFiles.Of(0).Count(x => x.Echo?.Ship == _e) == 1, $"one track per contact per side, fed by both ships' radars: last by {t?.LastShip?.Name} {t?.LastRadar}");

        // jamming
        TrackFiles.Clear();
        EnemyAt(farKm);
        var jam = new Jammer { Name = "Jammer", SettingsPath = "res://weapons/ew/jammers/reference_jammer.tres" };
        _e.AddChild(jam);
        await Frames(tree);
        var ret = RadarModel.Compute(rules, giraffe, Off + new Vector3(0f, 25f, 0f), 25f, _p, RadarEcho.For(_e));
        Check(ret.JamDb > 0f, $"the enemy's jammer takes {ret.JamDb:0.0} dB off the return ({ret.Db:+0.0;-0.0} dB left at {farKm:0.#} km)");
        jam.QueueFree();
        await Frames(tree);

        // a moving contact: estimated speed
        TrackFiles.Clear();
        EnemyAt(8f);
        _e.Speed = 10f; _e.TargetSpeed = 10f; _e.HeadingDeg = 0f;
        await Wait(tree, 10f * ScanTime);
        t = Held(_e);
        float kn = t == null ? 0f : new Vector2(t.Velocity.X, t.Velocity.Z).Length();
        float trueSpeed = RadarEcho.For(_e).Speed;
        Check(t != null && trueSpeed > 1f && Mathf.Abs(kn - trueSpeed) < 0.35f * trueSpeed + 1f, $"moving enemy: estimated {kn:0.0} m/s, true {trueSpeed:0.0} m/s");
        _e.Speed = 0f; _e.TargetSpeed = 0f;

        // a contact of another sort: something flying
        var plane = new Node3D { Name = "TestAircraft", Position = new Vector3(-3000f, 300f, 0f) };
        _world.AddChild(plane);
        RadarEcho.Attach(plane, new RadarEchoSettings { ContactName = "Test aircraft", CrossSection = 50f, BowOnFactor = 1f, Height = 300f });
        await Wait(tree, 5f * ScanTime);
        t = TrackFiles.Find(0, RadarEcho.For(plane));
        Check(t != null && t.Live && t.Category == TrackCategory.Air && t.Size == TrackSize.Small, $"a 50 m² contact at 300 m up: {t?.Name} {t?.State} {t?.Category} {t?.Size}, tracked by both sides: {TrackFiles.Find(1, RadarEcho.For(plane)) != null}");
        plane.QueueFree();
        await Frames(tree);
        var planeTrack = t;
        await Wait(tree, rules.CoastAfter + 2f * ScanTime);
        Check(planeTrack != null && !System.Linq.Enumerable.Contains(TrackFiles.Of(0), planeTrack), "a contact that leaves the battle is dropped once its track would coast");

        // a chaff cloud gets its echo by itself (no weapon code involved), grows as it blooms
        var cloud = new ChaffCloud { Name = "TestChaff", Position = new Vector3(0f, 30f, -4000f) };
        _world.AddChild(cloud);
        await Frames(tree, 3);
        var ce = RadarEcho.For(cloud);
        Check(ce != null && ce.Settings.AttachTo == "ChaffCloud", "a ChaffCloud entering the scene is given the chaff echo file");
        Check(ce != null && ce.Growth < 1f, $"its echo is still growing ({(ce?.Growth ?? 0f):0.00} of full)");
        await Wait(tree, 4f * ScanTime);
        t = ce == null ? null : TrackFiles.Find(0, ce);
        float ccs = ce?.Settings.CrossSection ?? 0f;
        var want = ccs < rules.SmallBelow ? TrackSize.Small : ccs > rules.LargeAbove ? TrackSize.Large : TrackSize.Medium;
        Check(t != null && t.Live && t.Size == want, $"and shows as a track the size of a {ccs:0} m² echo: {t?.Name} {t?.State} {t?.Size} q {t?.Quality:0.00}");
        cloud.QueueFree();
        await Frames(tree);
        GD.Print("\n" + TrackFiles.Readout());
    }

    // ---------------------------------------------------------------- C: fog of war link (optional)
    private static async Task PartC(SceneTree tree, RadarRules rules)
    {
        GD.Print("--- C: fog of war link ---");
        var vr = VisionRules.Load();
        var vEnemy = new Ship { Name = "FogEnemy", Side = 1, VisionPath = "res://ships/vision/classes/placeholder_warship_vision.tres", RadarPath = Warship, Length = 135f, Beam = 17f, Speed = 0f };
        var vPlayer = new Ship { Name = "FogPlayer", Side = 0, VisionPath = "res://ships/vision/classes/placeholder_warship_vision.tres", RadarPath = Warship, Length = 135f, Beam = 17f, Speed = 0f, Position = new Vector3(0f, 0f, 40000f) };
        _world.AddChild(vPlayer);
        _world.AddChild(vEnemy);
        // between the lookout range and the fog of war's own radar range
        var vs = VisionSettings.Load(vPlayer.VisionPath);
        float look = Sight.Range(vr, vs, vs, SightBy.Lookout), fogRadar = Sight.Range(vr, vs, vs, SightBy.Radar);
        float d = (look + fogRadar) * 0.5f;
        vEnemy.Position = vPlayer.Position + new Vector3(d, 0f, 0f);
        await Frames(tree);
        var ev = ShipVision.For(vEnemy);
        Check(Sight.SideSees(0, ev, out _) == SightBy.Radar, $"link off: the fog of war's own radar range sees the enemy at {d / 1000f:0.#} km");
        rules.FogUsesTracks = true;
        TrackFiles.Clear();
        Check(Sight.SideSees(0, ev, out _) == SightBy.None, "link on: the fog of war's own radar range no longer counts");
        await Wait(tree, 5f * ScanTime);
        var t = TrackFiles.Find(0, vEnemy);
        await Wait(tree, 2f * vr.CheckInterval);
        Check(t != null && t.Live && ev.SeenNow && ev.SeenBy == SightBy.Radar, $"a firm radar track ({t?.Name}, q {t?.Quality:0.00}) shows the enemy: seen {ev.SeenNow} by {Sight.Word(ev.SeenBy)}");
        rules.FogMinQuality = 1.01f;
        await Wait(tree, 2f * vr.CheckInterval);
        Check(!ev.SeenNow, "a track below the fog's minimum quality does not show it");
        rules.FogUsesTracks = false;
        rules.FogMinQuality = 0f;
        Engine.TimeScale = 1.0;
        _world.QueueFree();
        await Frames(tree);
        TrackFiles.Clear();
    }
}
