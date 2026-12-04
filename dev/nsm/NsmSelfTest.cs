using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using NavalWargame.Sensors.Radar;
using NavalWargame.Ships;
using NavalWargame.Ships.Vision;
using NavalWargame.Weapons;
using NavalWargame.Weapons.Ew;
using NavalWargame.World;

namespace NavalWargame.Dev.Nsm;

/// <summary>
/// Headless check of NSM sensor-to-track pairing, midcourse datalink / fire-and-forget hook, and terminal passive IR
/// seeker pairing: `godot --headless --path . -- --nsm-selftest`.
/// Part A checks the pure rules (launch gate, intercept prediction from track estimates, fire-and-forget vs datalink
/// update gating + EW jamming, ATR size-class scoring, weather/horizon/land/IFF). Part B runs real ships, radars,
/// track files, jammers, and flying missiles in a scene at sped-up game time.
/// Quits with exit code 1 on any failure. `-- --nsm-fill` writes every field into `res://weapons/nsm_settings.tres`.
/// </summary>
public static class NsmSelfTest
{
    private static int _fails;
    private static void Check(bool ok, string what)
    {
        GD.Print($"{(ok ? "  ok  " : "  FAIL")} {what}");
        if (!ok) _fails++;
    }

    private const string Lcs2Radar = "res://sensors/radar/classes/lcs2_radar.tres";
    private const string WarshipRadar = "res://sensors/radar/classes/placeholder_warship_radar.tres";
    private const string BoatRadar = "res://sensors/radar/classes/small_boat_radar.tres";
    private const string Lcs2Vision = "res://ships/vision/classes/lcs2_vision.tres";
    private const string WarshipVision = "res://ships/vision/classes/placeholder_warship_vision.tres";
    private const string BoatVision = "res://ships/vision/classes/small_boat_vision.tres";

    public static void Fill(SceneTree tree)
    {
        foreach (var f in Tuning.TuningCatalog.Discover())
            if (f.Path == "res://weapons/nsm_settings.tres" || f.Path == "res://weapons/harpoon_settings.tres")
                GD.Print($"fill {f.Path}: {f.Save()}");
        GameQuit.Request(tree);
    }

    public static async void Run(SceneTree tree)
    {
        var cond = (ConditionsSettings)ConditionsSettings.Load().Duplicate();
        cond.SeaStateFromWind = false; cond.SeaState = 2; cond.TimeOfDay = 12f; cond.HoursPerMinute = 0f;
        cond.WeatherFile = "res://world/conditions/weather/clear.tres";
        Conditions.Use(cond);
        var settings = NsmSettings.Default;
        var saved = (NsmSettings)settings.Duplicate();
        var radarRules = RadarRules.Load();
        var savedRadar = (RadarRules)radarRules.Duplicate();
        var vision = VisionRules.Load();
        bool savedHorizon = vision.UseHorizon, savedLand = vision.LandBlocks;
        RadarModel.Rng.Seed = 20261204;
        try
        {
            PartA(settings, cond);
            await PartB(tree, settings);
            GD.Print("\n--- Readout ---");
            GD.Print($"\n[{settings.DisplayName}]\n{settings.Readout()}");
        }
        catch (Exception e) { GD.Print("  FAIL exception: " + e); _fails++; }
        finally
        {
            Restore(settings, saved);
            Restore(radarRules, savedRadar);
            vision.UseHorizon = savedHorizon; vision.LandBlocks = savedLand;
            Sight.LandHeight = null;
            Conditions.Use(null);
            TrackFiles.Clear();
            Engine.TimeScale = 1.0;
        }
        GD.Print(_fails == 0 ? "NSM SELFTEST PASS" : $"NSM SELFTEST FAILED ({_fails})");
        GameQuit.Request(tree, _fails == 0 ? 0 : 1);
    }

    private static void Restore(Resource target, Resource from)
    {
        foreach (var p in target.GetPropertyList())
        {
            var name = p["name"].AsStringName();
            if (((PropertyUsageFlags)p["usage"].AsInt32() & PropertyUsageFlags.Storage) != 0 && name != "script" && name != "resource_path")
                target.Set(name, from.Get(name));
        }
    }

    private static bool Near(float a, float b, float tol = 1f) => Mathf.Abs(a - b) <= tol;

    // ---------------------------------------------------------------- A: pure pairing rules
    private static void PartA(NsmSettings s, ConditionsSettings cond)
    {
        GD.Print("--- A: launch gate, intercept, datalink & seeker pairing rules ---");
        Check(s.ResourcePath == "res://weapons/nsm_settings.tres", "nsm_settings.tres loads");

        // Launch gate checks
        Check(!NsmGuidance.CanFireOn(s, null, Vector3.Zero).Allowed, "null track denied");
        var t = new RadarTrack
        {
            Side = 0, Number = 1, State = TrackState.Tentative, Quality = 0.8f, Error = 100f,
            Category = TrackCategory.Surface, Size = TrackSize.Medium, Position = new Vector3(0, 0, -20000f),
        };
        Check(!NsmGuidance.CanFireOn(s, t, Vector3.Zero).Allowed, "tentative track denied when RequireFirmTrack is on");
        t.State = TrackState.Firm;
        Check(NsmGuidance.CanFireOn(s, t, Vector3.Zero).Allowed, "firm surface track in range allowed");

        t.Quality = 0.1f;
        Check(!NsmGuidance.CanFireOn(s, t, Vector3.Zero).Allowed, "low-quality track denied");
        t.Quality = 0.8f;

        t.Error = s.MaxTrackError + 500f;
        Check(!NsmGuidance.CanFireOn(s, t, Vector3.Zero).Allowed, "high-error track denied");
        t.Error = 100f;

        t.Category = TrackCategory.Air;
        Check(!NsmGuidance.CanFireOn(s, t, Vector3.Zero).Allowed, "air track denied");
        t.Category = TrackCategory.Surface;

        t.State = TrackState.Coasting;
        s.AllowCoastingTrack = false;
        Check(!NsmGuidance.CanFireOn(s, t, Vector3.Zero).Allowed, "coasting track denied when AllowCoastingTrack is off");
        s.AllowCoastingTrack = true;
        Check(NsmGuidance.CanFireOn(s, t, Vector3.Zero).Allowed, "coasting track allowed when AllowCoastingTrack is on");
        t.State = TrackState.Firm;

        t.Position = new Vector3(0, 0, -(s.MaxRange + 10000f));
        Check(!NsmGuidance.CanFireOn(s, t, Vector3.Zero).Allowed, "out-of-range track denied");

        // Intercept prediction uses track estimate + velocity
        Vector3 ip = NsmGuidance.PredictIntercept(Vector3.Zero, new Vector3(0, 0, -29000f), new Vector3(10f, 0, 0), 290f);
        Check(Near(ip.X, 1000f, 30f) && Near(ip.Z, -29000f, 30f), $"intercept prediction leads moving track ({ip.X:0} m east)");

        // Fire-and-forget vs MidcourseUpdate hook
        Check(!NsmGuidance.CanReceiveUpdate(s, MissileGuidanceMode.FireAndForget, t, Vector3.Zero, null, out _),
            "FireAndForget mode never accepts midcourse updates");

        // Weather affects IR seeker range
        var dummyShip = new Ship { Length = 130f, VisionPath = Lcs2Vision };
        float clearRange = NsmGuidance.SeekerEffectiveRange(s, s.SeekerRange, 8f, dummyShip);
        cond.WeatherFile = "res://world/conditions/weather/fog.tres";
        Conditions.Use(cond);
        float fogRange = NsmGuidance.SeekerEffectiveRange(s, s.SeekerRange, 8f, dummyShip);
        Check(fogRange < clearRange * 0.8f, $"fog shrinks passive IR seeker range ({clearRange / 1000f:0.#} km -> {fogRange / 1000f:0.#} km)");
        cond.WeatherFile = "res://world/conditions/weather/clear.tres";
        Conditions.Use(cond);
        dummyShip.Free();
    }

    // ---------------------------------------------------------------- B: live ships, radars, tracks & missiles
    private static Ship MakeShip(Node root, string name, int side, Vector3 pos, float headingDeg, float speed, float length, string radarPath, string visionPath)
    {
        var ship = new Ship
        {
            Name = name, Side = side, Position = pos, HeadingDeg = headingDeg, Speed = speed,
            Length = length, Beam = length * 0.14f, Draft = 4.5f,
            RadarPath = radarPath, VisionPath = visionPath,
        };
        root.AddChild(ship);
        return ship;
    }

    private static async Task WaitGame(SceneTree tree, float gameSeconds)
    {
        double t = 0;
        ulong guard = Time.GetTicksMsec() + 30000;
        while (t < gameSeconds && Time.GetTicksMsec() < guard)
        {
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
            t += tree.Root.GetProcessDeltaTime();
        }
    }

    private static readonly Vector3 Off = new(1_000_000f, 0f, 0f);

    private static async Task PartB(SceneTree tree, NsmSettings s)
    {
        GD.Print("--- B: live radar track cueing, datalink & terminal seeker pairing ---");
        if (tree.CurrentScene != null) tree.CurrentScene.ProcessMode = Node.ProcessModeEnum.Disabled;
        foreach (var r in ShipRadar.All.ToArray()) r.ProcessMode = Node.ProcessModeEnum.Disabled;
        var root = new Node3D { Name = "NsmTestRoot", Position = Off };
        tree.Root.AddChild(root);
        Engine.TimeScale = 8.0;

        try
        {
            // ---- 1. Radar detects enemy ship -> firm track -> track-cued NSM acquires & hits
            TrackFiles.Clear();
            var shooter = MakeShip(root, "BlueLCS", 0, Vector3.Zero, 0f, 0f, 127f, Lcs2Radar, Lcs2Vision);
            var enemy = MakeShip(root, "RedLCS", 1, new Vector3(0, 0, -14000f), 90f, 6f, 127f, Lcs2Radar, Lcs2Vision);
            await WaitGame(tree, 25f);
            var track = TrackFiles.Find(0, enemy);
            Check(track != null && track.State == TrackState.Firm, $"blue radar firmed track on enemy ({track?.Name}, q={track?.Quality:0.00})");
            Check(track != null && NsmGuidance.CanFireOn(s, track, shooter.GlobalPosition).Allowed, "firm track passes NSM launch gate");

            var m1 = Missile.CreateInFlight(Off + new Vector3(0, 8f, -500f), Vector3.Forward, 290f);
            m1.CueFromTrack(track, shooter, MissileGuidanceMode.MidcourseUpdate);
            bool m1Hit = false;
            Ship m1Struck = null;
            m1.Impact = (ms, at, dir, hit) => { m1Hit = hit; m1Struck = ms.LockedShip; };
            root.AddChild(m1);
            Check(m1.Target == null && m1.TrackCued && m1.ExpectedTargetPoint != null,
                "track-cued NSM launches without ground-truth Target reference");

            float elapsed = 0f;
            while (GodotObject.IsInstanceValid(m1) && elapsed < 90f)
            {
                await WaitGame(tree, 1f);
                elapsed += 1f;
            }
            Check(m1Hit && m1Struck == enemy, $"track-cued NSM paired onto {m1Struck?.Name ?? "none"} and hit={m1Hit}");

            // ---- 2. Midcourse datalink vs Fire-and-Forget hook (target manoeuvres out of launch basket)
            TrackFiles.Clear();
            shooter.QueueFree(); enemy.QueueFree();
            await WaitGame(tree, 0.2f);
            shooter = MakeShip(root, "BlueLCS2", 0, Vector3.Zero, 0f, 0f, 127f, Lcs2Radar, Lcs2Vision);
            enemy = MakeShip(root, "RedRunner", 1, new Vector3(0, 0, -24000f), 90f, 14f, 127f, Lcs2Radar, Lcs2Vision);
            await WaitGame(tree, 25f);
            track = TrackFiles.Find(0, enemy);
            Check(track != null && track.State == TrackState.Firm, "firm track established at 24 km");

            // Fire two missiles: one MidcourseUpdate, one FireAndForget, with seeker turning on late (5 km)
            var mDl = Missile.CreateInFlight(Off + new Vector3(0, 8f, -500f), Vector3.Forward, 290f);
            mDl.SeekerOnDistance = 5000f; mDl.SeekerRange = 5000f;
            mDl.CueFromTrack(track, shooter, MissileGuidanceMode.MidcourseUpdate);
            bool dlHit = false;
            mDl.Impact = (ms, at, dir, hit) => { dlHit = hit; };
            root.AddChild(mDl);

            var mFaf = Missile.CreateInFlight(Off + new Vector3(50f, 8f, -500f), Vector3.Forward, 290f);
            mFaf.SeekerOnDistance = 5000f; mFaf.SeekerRange = 5000f; mFaf.MaxRange = 35000f;
            mFaf.CueFromTrack(track, shooter, MissileGuidanceMode.FireAndForget);
            bool fafHit = false, fafDitched = false;
            mFaf.Impact = (ms, at, dir, hit) => { fafHit = hit; };
            mFaf.Ditched = (ms, at) => { fafDitched = true; };
            root.AddChild(mFaf);

            // Target immediately reverses course (270 deg) at high speed so the launch-time lead point is miles east
            enemy.HeadingDeg = 270f;
            enemy.Rotation = new Vector3(0f, -Mathf.DegToRad(270f), 0f);
            enemy.Speed = 22f;

            int dlUpdates = 0, fafUpdates = 0;
            elapsed = 0f;
            while ((GodotObject.IsInstanceValid(mDl) || GodotObject.IsInstanceValid(mFaf)) && elapsed < 160f)
            {
                if (GodotObject.IsInstanceValid(mDl)) dlUpdates = mDl.MidcourseUpdates;
                if (GodotObject.IsInstanceValid(mFaf)) fafUpdates = mFaf.MidcourseUpdates;
                await WaitGame(tree, 1f);
                elapsed += 1f;
            }
            Check(dlUpdates > 0 && dlHit, $"MidcourseUpdate NSM received {dlUpdates} datalink updates and hit manoeuvring target");
            Check(fafUpdates == 0 && !fafHit && fafDitched, $"FireAndForget NSM received 0 updates, missed empty basket, and ditched (hit={fafHit}, ditched={fafDitched})");

            // ---- 3. Datalink EW jamming blocks midcourse updates outside burn-through
            var jammer = new Jammer { SettingsPath = "res://weapons/ew/jammers/reference_jammer.tres", Active = true };
            enemy.AddChild(jammer);
            float origDlRange = s.DatalinkRange;
            bool origDlBand = jammer.Settings.Datalinks;
            s.DatalinkRange = 20000f;
            s.DatalinkJamResistance = 0f;
            jammer.Settings.Datalinks = true;
            // Enemy is within 60 km jammer reach; missile at 15 km from shooter is > jammed range (20 / 2 = 10 km)
            bool blockedByJam = !NsmGuidance.CanReceiveUpdate(s, MissileGuidanceMode.MidcourseUpdate, track, Off + new Vector3(0, 8f, -15000f), shooter, out float jamEff);
            Check(blockedByJam && jamEff < 15000f, $"EW datalink jammer cut update range to {jamEff / 1000f:0.#} km (blocked at 15 km)");
            bool burnThrough = NsmGuidance.CanReceiveUpdate(s, MissileGuidanceMode.MidcourseUpdate, track, Off + new Vector3(0, 8f, -4000f), shooter, out _);
            Check(burnThrough, "datalink still works inside burn-through range (4 km)");
            jammer.Settings.Datalinks = origDlBand;
            s.DatalinkRange = origDlRange;
            jammer.QueueFree();

            // ---- 4. Terminal ATR size matching & friendly-in-basket (no IFF)
            shooter.QueueFree(); enemy.QueueFree();
            await WaitGame(tree, 0.2f);
            var blueLaunch = MakeShip(root, "BlueLaunch", 0, Vector3.Zero, 0f, 0f, 127f, Lcs2Radar, Lcs2Vision);
            var smallBoat = MakeShip(root, "RedBoat", 1, new Vector3(0, 0, -6000f), 0f, 0f, 25f, BoatRadar, BoatVision);
            var bigShip = MakeShip(root, "RedCruiser", 1, new Vector3(500f, 0, -6800f), 0f, 0f, 180f, WarshipRadar, WarshipVision);
            await WaitGame(tree, 0.2f);

            // Expected point is right on top of the small boat, but track size is Medium/Large -> ATR prefers bigShip
            TrackSize bigSize = NsmGuidance.ShipSizeClass(bigShip);
            s.SeekerMatchSize = true;
            s.SizeMismatchPenalty = 3000f;
            var pickedAtr = NsmGuidance.SelectTarget(s, Off + new Vector3(0, 8f, -2000f), Vector3.Forward, 10000f, 40f,
                smallBoat.GlobalPosition, bigSize, 0, blueLaunch, out _);
            Check(pickedAtr == bigShip, $"ATR size matching paired onto {pickedAtr?.Name ?? "none"} ({bigSize}) over closer small boat");

            // With ATR off, closest ship to expected point wins
            s.SeekerMatchSize = false;
            var pickedClosest = NsmGuidance.SelectTarget(s, Off + new Vector3(0, 8f, -2000f), Vector3.Forward, 10000f, 40f,
                smallBoat.GlobalPosition, bigSize, 0, blueLaunch, out _);
            Check(pickedClosest == smallBoat, $"with ATR off, closest ship ({pickedClosest?.Name ?? "none"}) wins");

            // Land between missile and ship blocks passive IR seeker
            Sight.LandHeight = p => p.Y < -4000f && p.Y > -5000f ? 200f : -10f;
            var blockedLand = NsmGuidance.SelectTarget(s, Off + new Vector3(0, 8f, -2000f), Vector3.Forward, 10000f, 40f,
                smallBoat.GlobalPosition, TrackSize.Unknown, 0, blueLaunch, out _);
            Check(blockedLand == null, "island between missile and target blocks passive IR seeker");
            Sight.LandHeight = null;

            // Friendly ship in the basket: IgnoreOwnSide=false can lock friendly, IgnoreOwnSide=true skips it
            smallBoat.QueueFree(); bigShip.QueueFree();
            await WaitGame(tree, 0.2f);
            var friendly = MakeShip(root, "BlueEscort", 0, new Vector3(0, 0, -6000f), 0f, 0f, 127f, Lcs2Radar, Lcs2Vision);
            await WaitGame(tree, 0.2f);
            s.IgnoreOwnSide = false;
            var pickedFriendly = NsmGuidance.SelectTarget(s, Off + new Vector3(0, 8f, -2000f), Vector3.Forward, 10000f, 40f,
                friendly.GlobalPosition, TrackSize.Unknown, 0, blueLaunch, out _);
            Check(pickedFriendly == friendly, "with IgnoreOwnSide=false, passive IR seeker can lock friendly ship in basket");
            s.IgnoreOwnSide = true;
            var skippedFriendly = NsmGuidance.SelectTarget(s, Off + new Vector3(0, 8f, -2000f), Vector3.Forward, 10000f, 40f,
                friendly.GlobalPosition, TrackSize.Unknown, 0, blueLaunch, out _);
            Check(skippedFriendly == null, "with IgnoreOwnSide=true, seeker ignores friendly ship in basket");
        }
        finally
        {
            root.QueueFree();
            Engine.TimeScale = 1.0;
        }
    }
}
