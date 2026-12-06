using System;
using System.Threading.Tasks;
using Godot;
using NavalWargame.Ai.Opfor;
using NavalWargame.Sensors.Emcon;
using NavalWargame.Sensors.Esm;
using NavalWargame.Sensors.Radar;
using NavalWargame.Sensors.Satvul;
using NavalWargame.Sensors.Sonar;
using NavalWargame.Ships;
using NavalWargame.Ships.Ais;
using NavalWargame.Ships.Vision;
using NavalWargame.Weapons;
using NavalWargame.Weapons.Doctrine;
using NavalWargame.World;
using NavalWargame.World.Theater;

namespace NavalWargame.Dev.Opfor;

/// <summary>
/// Headless verification for Slice 4 Phase 2 (Layered Red ISR Commander, Maritime Militia Shadowers,
/// Red EMCON Discipline, and Genuine Blindness Degradation):
///   `godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --opfor-isr-selftest`
/// </summary>
public static class OpforIsrSelfTest
{
    private const string WarshipHull = "res://ships/hulls/placeholder_warship/placeholder_warship_hull.tres";
    private const string WarshipMob = "res://ships/mobility/placeholder_warship_mobility.tres";
    private const string WarshipRadar = "res://sensors/radar/classes/placeholder_warship_radar.tres";
    private const string WarshipVision = "res://ships/vision/classes/placeholder_warship_vision.tres";
    private const string DdgModel = "res://assets/ships/ddg51/ddg51.gltf";
    private const string LcsModel = "res://assets/ships/lcs2/lcs2.gltf";

    private static readonly Vector3 Off = new(720_000f, 0f, 0f);
    private static int _fails;

    private static void Check(bool ok, string what)
    {
        GD.Print($"{(ok ? "  ok  " : "  FAIL")} {what}");
        if (!ok) _fails++;
    }

    public static async void Run(SceneTree tree)
    {
        _fails = 0;
        var cond = (ConditionsSettings)ConditionsSettings.Load().Duplicate();
        cond.SeaStateFromWind = false;
        cond.SeaState = 2;
        cond.TimeOfDay = 12f;
        cond.HoursPerMinute = 0f;
        cond.WeatherFile = "res://world/conditions/weather/clear.tres";
        Conditions.Use(cond);

        var vision = VisionRules.Load();
        bool savedHorizon = vision.UseHorizon, savedLand = vision.LandBlocks;
        var roeRules = RoeRules.Load();
        bool savedRoeEnforced = roeRules.Enforced;
        RadarModel.Rng.Seed = 20261206;
        EsmModel.Rng.Seed = 20261206;

        if (tree.CurrentScene != null)
            tree.CurrentScene.ProcessMode = Node.ProcessModeEnum.Disabled;
        foreach (var r in ShipRadar.All.ToArray())
            r.ProcessMode = Node.ProcessModeEnum.Disabled;
        foreach (var e in ShipEsm.All.ToArray())
            e.ProcessMode = Node.ProcessModeEnum.Disabled;

        try
        {
            PartA();
            await PartB(tree);

            var defRules = OpforRules.Load();
            GD.Print("\n--- Readout ---");
            GD.Print($"\n[{defRules.DisplayName}]\n{defRules.Readout()}");
        }
        catch (Exception e)
        {
            GD.Print("  FAIL exception: " + e);
            _fails++;
        }
        finally
        {
            OpforRules.SetOverride(null);
            roeRules.Enforced = savedRoeEnforced;
            RoeEvaluator.ClearOverrides();
            PidLedger.Clear();
            vision.UseHorizon = savedHorizon;
            vision.LandBlocks = savedLand;
            Sight.LandHeight = null;
            Conditions.Use(null);
            Engine.TimeScale = 1.0;
            TrackFiles.Clear();
            BearingTrackFiles.Clear();
            EmitterRegistry.Clear();
        }

        GD.Print(_fails == 0 ? "OPFOR ISR SELFTEST PASS" : $"OPFOR ISR SELFTEST FAILED ({_fails})");
        GameQuit.Request(tree, _fails == 0 ? 0 : 1);
    }

    // -------------------------------------------------------------------------
    // Part A: Pure Rules (Datum Prioritization, SAM Standoff, Red EMCON Mapping, Militia Standoff)
    // -------------------------------------------------------------------------
    private static void PartA()
    {
        GD.Print("--- A: pure ISR datum prioritization, SAM standoff, Red EMCON mapping, militia standoff ---");

        var rules = new OpforRules
        {
            Enabled = true,
            RedSide = 1,
            LobInvestigateRangeKm = 28f,
            EstimatedBlueSamEnvelopeKm = 24f,
            ShadowRangeKm = 14f,
            MilitiaMaxSpeedKn = 16f,
        };

        // 1. Dark / empty picture -> 0 scout assignments
        var pic = new OpforPicture();
        pic.Update(0.0, Array.Empty<RadarTrack>(), Array.Empty<BearingTrack>(), null, rules);
        var scouts = new[]
        {
            new RedScoutCandidate(101, "RedHelo_Near", RedScoutKind.Helicopter, new Vector3(4_000f, 150f, -20_000f), true),
            new RedScoutCandidate(102, "RedMpa_Far", RedScoutKind.Aircraft, new Vector3(45_000f, 600f, -5_000f), true),
        };
        var emptyPlan = OpforIsrCommander.PlanAssignments(pic, scouts, rules);
        Check(emptyPlan.Count == 0, "empty OpforPicture produces 0 scout dispatches (dark Blue never chased)");

        // 2. Datum prioritization: closest scout assigned to freshest LobCueOnly/StaleFix
        var olderStale = new RadarTrack
        {
            Number = 1, Side = 1, State = TrackState.Coasting, Quality = 0.6f, Error = 900f,
            Category = TrackCategory.Surface, Size = TrackSize.Medium,
            Position = new Vector3(40_000f, 0f, -40_000f), LastRadar = "Search radar", LastUpdate = 10.0,
        };
        var fresherLob = new BearingTrack
        {
            Number = 2, Side = 1, State = BearingTrackState.BearingOnly, LatestSource = LobSource.Esm,
            LatestOrigin = Vector3.Zero, LatestBearingDeg = 0f, LatestBearingErrorDeg = 2f,
            EmitterClass = EmitterClass.MilitarySearch, EmitterId = "Search radar", ProbablePlatform = "Warship / DDG",
            LastCut = 25.0,
        };
        // Seed older stale first at t=10, then add fresher LOB at t=25
        pic.Update(10.0, new[] { olderStale }, Array.Empty<BearingTrack>(), null, rules);
        // Keep olderStale's LastUpdatedSec at 10 while fresherLob arrives at 25: update both and set explicit timestamps
        pic.Update(25.0, new[] { olderStale }, new[] { fresherLob }, null, rules);
        foreach (var c in pic.Contacts)
            if (c.Quality == IntelQuality.StaleFix) c.LastUpdatedSec = 10.0;

        var plan = OpforIsrCommander.PlanAssignments(pic, scouts, rules);
        Check(plan.Count == 2
              && plan[0].ContactQuality == IntelQuality.LobCueOnly
              && plan[0].ScoutName == "RedHelo_Near"
              && plan[1].ContactQuality == IntelQuality.StaleFix
              && plan[1].ScoutName == "RedMpa_Far",
            $"datum prioritization: freshest {plan[0].ContactQuality} -> {plan[0].ScoutName}, older {plan[1].ContactQuality} -> {plan[1].ScoutName}");

        // 3. SAM envelope standoff for Escort StaleFix
        OpforContact staleEscort = null;
        foreach (var c in pic.Contacts)
            if (c.Quality == IntelQuality.StaleFix) staleEscort = c;
        Vector3 invWp = OpforIsrCommander.ComputeInvestigationWaypoint(staleEscort, new Vector3(40_000f, 0f, 0f), rules);
        float standoffKm = invWp.DistanceTo(staleEscort.EstimatedPosition) / 1000f;
        Check(standoffKm >= rules.EstimatedBlueSamEnvelopeKm,
            $"Escort investigation waypoint holds outside Blue SAM envelope ({standoffKm:0.#} km >= {rules.EstimatedBlueSamEnvelopeKm:0} km)");

        // 4. Red EMCON mapping: Reconnaissance -> Bravo, Stalking -> Charlie, StrikeCommit -> Delta (+ missile defense override)
        var eRecon = OpforIsrCommander.DesiredEmconFor(OpforPosture.Reconnaissance);
        var eStalk = OpforIsrCommander.DesiredEmconFor(OpforPosture.Stalking);
        var eCommit = OpforIsrCommander.DesiredEmconFor(OpforPosture.StrikeCommit, defendingAgainstMissiles: false, closingToLaunch: true);
        var eCommitFar = OpforIsrCommander.DesiredEmconFor(OpforPosture.StrikeCommit, defendingAgainstMissiles: false, closingToLaunch: false);
        var ePres = OpforIsrCommander.DesiredEmconFor(OpforPosture.Preservation);
        var eDefend = OpforIsrCommander.DesiredEmconFor(OpforPosture.Reconnaissance, defendingAgainstMissiles: true);
        Check(eRecon == EmconState.Bravo
              && eStalk == EmconState.Charlie
              && eCommit == EmconState.Delta
              && eCommitFar == EmconState.Charlie
              && ePres == EmconState.Bravo
              && eDefend == EmconState.Delta,
            $"Red EMCON map: Recon={eRecon}, Stalk={eStalk}, Commit={eCommit} (far={eCommitFar}), Pres={ePres}, Defend={eDefend}");

        // 5. MilitiaShadower 14 km standoff waypoint
        Vector3 shadowWp = MilitiaShadower.ComputeShadowWaypoint(Vector3.Zero, new Vector3(0f, 0f, -18_000f), rules.ShadowRangeKm);
        float shadowDistKm = shadowWp.DistanceTo(new Vector3(0f, 0f, -18_000f)) / 1000f;
        Check(Mathf.Abs(shadowDistKm - rules.ShadowRangeKm) < 0.05f,
            $"MilitiaShadower standoff waypoint = {shadowDistKm:0.#} km (target {rules.ShadowRangeKm:0} km)");
    }

    // -------------------------------------------------------------------------
    // helpers
    // -------------------------------------------------------------------------
    private static async Task Frames(SceneTree tree, int n = 2)
    {
        for (int i = 0; i < n; i++)
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
    }

    private static async Task WaitUntil(SceneTree tree, double maxGameSeconds, Func<bool> predicate)
    {
        double elapsed = 0.0;
        ulong guard = Time.GetTicksMsec() + 45000;
        while (elapsed < maxGameSeconds && Time.GetTicksMsec() < guard)
        {
            if (predicate != null && predicate()) break;
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
            elapsed += tree.Root.GetProcessDeltaTime();
        }
    }

    // -------------------------------------------------------------------------
    // Part B: Live Units (x12 time)
    //   1. Blue DDG emits briefly then goes silent -> Red scout dispatched to LOB & re-acquires Blue
    //   2. Destroy Red mountain FixedRadarSite + recall scout -> Red loses firm track & drops to Reconnaissance
    //   3. MilitiaShadower passive visual spotting, 14 km standoff, covert relay, and Blue ROE dilemma
    // -------------------------------------------------------------------------
    private static async Task PartB(SceneTree tree)
    {
        GD.Print("--- B: live units (x12 time) LOB dispatch -> re-acquire -> blindness degradation -> MilitiaShadower ROE ---");
        TrackFiles.Clear();
        BearingTrackFiles.Clear();
        EmitterRegistry.Clear();
        PidLedger.Clear();
        RoeEvaluator.ClearOverrides();

        var liveRules = new OpforRules
        {
            Enabled = true,
            RedSide = 1,
            UpdateIntervalSec = 0.4f,
            StrikeMaxErrorM = 2500f,
            FirmMinTrackQuality = 0.35f,
            FirmMinTq = 4,
            EscortDefenseWeight = 3f,
            MilitaryEmitterDefenseBonus = 1f,
            MinStrikeSalvoRatio = 1.0f,
            PreservationThreshold = 0.30f,
            LobInvestigateRangeKm = 28f,
            EstimatedBlueSamEnvelopeKm = 24f,
            ScoutReassignCooldownSec = 4f,
            ShadowRangeKm = 14f,
            MilitiaMaxSpeedKn = 16f,
            MilitiaRelayIntervalSec = 2f,
            RedLaunchEmconRangeKm = 80f,
            ManageRedEmcon = true,
        };
        OpforRules.SetOverride(liveRules);

        var world = new Node3D { Name = "OpforIsrWorld", Position = Off };
        tree.Root.AddChild(world);

        var blueDdg = new Ship
        {
            Name = "DDG_Blue_ISR",
            Side = 0,
            ModelPath = DdgModel,
            HullClassPath = WarshipHull,
            MobilityPath = WarshipMob,
            RadarPath = WarshipRadar,
            VisionPath = WarshipVision,
            Length = 155.3f,
            Beam = 20.1f,
            Speed = 0f,
            HeadingDeg = 180f,
            Position = new Vector3(0f, 0f, -48_000f),
        };
        var redPicket = new Ship
        {
            Name = "Red_Picket_ISR",
            Side = 1,
            ModelPath = LcsModel,
            HullClassPath = WarshipHull,
            MobilityPath = WarshipMob,
            RadarPath = WarshipRadar,
            Length = 127.4f,
            Beam = 31.6f,
            Speed = 0f,
            HeadingDeg = 0f,
            Position = Vector3.Zero, // 48 km south (beyond 41.05 km radar horizon)
        };
        var redScout = new Aircraft.Aircraft
        {
            Name = "Red_Scout_MPA",
            Callsign = "Red ISR-1",
            Side = 1,
            World = world,
            Position = new Vector3(0f, 300f, -18_000f), // 30 km from Blue DDG
            RadarEnabled = false,
        };
        var redScoutEsm = new ShipEsm { Name = "Esm", SettingsPath = EsmSettings.Alr67Path };

        var orb = new OrbitalScheduler { Name = "OrbitalScheduler" };
        world.AddChild(orb);
        orb.SpawnDefaultConstellation();

        world.AddChild(blueDdg);
        world.AddChild(redPicket);
        world.AddChild(redScout);
        redScout.AddChild(redScoutEsm);
        await Frames(tree, 3);

        // Keep scout unarmed so redPicket's 8-cell NsmLauncher is Red's strike stock
        redScout.Launcher?.Pylons.Clear();
        var redLauncher = new NsmLauncher { Name = "NsmLauncher", Ship = redPicket, World = world };
        redPicket.AddChild(redLauncher);

        var director = new OpforDirector { Name = "OpforDirector" };
        var isr = new OpforIsrCommander { Name = "OpforIsrCommander", Director = director };
        world.AddChild(director);
        world.AddChild(isr);
        await Frames(tree, 2);

        foreach (var sh in new[] { blueDdg, redPicket })
            if (sh.GetNodeOrNull<SonarSensor>("SonarSensor") is { } sn) { sn.PassiveEnabled = false; sn.ActiveEnabled = false; }

        EmconController.For(blueDdg).SetState(EmconState.Alpha);
        EmconController.For(redScout).SetState(EmconState.Bravo);

        Engine.TimeScale = 12.0;

        // Step 0: Reconnaissance -> Red surface combatant runs EmconState.Bravo
        await WaitUntil(tree, 3.0, () => EmconController.For(redPicket).State == EmconState.Bravo);
        Check(director.Posture == OpforPosture.Reconnaissance
              && EmconController.For(redPicket).State == EmconState.Bravo
              && isr.DispatchesIssued == 0,
            $"Reconnaissance: Red picket EMCON={EmconController.For(redPicket).State}, dispatches={isr.DispatchesIssued}");

        // Step 1: Blue DDG emits briefly (Delta), Red ESM grabs LOB, then Blue DDG goes completely silent (Alpha)
        EmconController.For(blueDdg).SetState(EmconState.Delta);
        await WaitUntil(tree, 10.0, () => BearingTrackFiles.Of(1).Count >= 1 && director.Posture == OpforPosture.Stalking);
        bool gotLob = BearingTrackFiles.Of(1).Count >= 1;
        EmconController.For(blueDdg).SetState(EmconState.Alpha); // Blue goes dark!

        // OpforIsrCommander dispatches Red scout along LOB & shifts picket EMCON to Charlie
        await WaitUntil(tree, 8.0, () => isr.DispatchesIssued >= 1 && redScout.MoveTarget.HasValue);
        EmconState emconDuringStalk = EmconController.For(redPicket).State;
        bool dispatched = isr.DispatchesIssued >= 1 && redScout.MoveTarget.HasValue && redScout.RadarEnabled;
        Check(gotLob && dispatched && emconDuringStalk is EmconState.Charlie or EmconState.Delta,
            $"Blue emitted then went Alpha -> Red scout dispatched to LOB (dispatches={isr.DispatchesIssued}, picket EMCON={emconDuringStalk})");

        // Scout re-acquires silent Blue DDG on radar -> FirmTrack -> StrikeCommit -> picket EMCON Delta
        await WaitUntil(tree, 25.0, () => director.Posture == OpforPosture.StrikeCommit && EmconController.For(redPicket).State == EmconState.Delta);
        var firmTrack = TrackFiles.Find(1, blueDdg);
        Check(firmTrack != null
              && firmTrack.State == TrackState.Firm
              && director.Posture == OpforPosture.StrikeCommit
              && EmconController.For(redPicket).State == EmconState.Delta,
            $"Red scout re-acquired silent Blue DDG ({firmTrack?.Name} {firmTrack?.State}) -> posture={director.Posture}, picket EMCON={EmconController.For(redPicket).State}");

        // Step 2: Add Red mountain FixedRadarSite (600 m elev), then destroy it + recall scout -> Red loses firm track & drops to Reconnaissance
        var redMountainSite = new TheaterSite
        {
            Name = "B mountain radar",
            Kind = TerrainGenerator.SiteKind.Radar,
            Side = 1,
            Pos = new Vector2(Off.X, Off.Z),
            HeightY = 600f,
            MaxHp = 500f,
            Hp = 500f,
        };
        var redFixedRadar = FixedRadarSite.SpawnForSite(world, redMountainSite);
        await WaitUntil(tree, 6.0, () => redFixedRadar.Scans >= 1 && director.Posture == OpforPosture.StrikeCommit);
        Check(redFixedRadar.IsOperational && director.Posture == OpforPosture.StrikeCommit,
            $"Red mountain FixedRadarSite online (elev {redFixedRadar.AntennaElevationM:0} m, scans={redFixedRadar.Scans}) holding StrikeCommit");

        // Destroy mountain radar AND recall scout -> genuine blindness!
        redMountainSite.ApplyBlast(redMountainSite.WorldPos, 2.0f);
        isr.RecallAllScouts(1, Off);
        double dropWait = RadarRules.Load().DropAfter + 8.0;
        await WaitUntil(tree, dropWait, () =>
            TrackFiles.Find(1, blueDdg) == null
            && BearingTrackFiles.Of(1).Count == 0
            && director.Posture == OpforPosture.Reconnaissance);

        Check(!redFixedRadar.IsOperational
              && TrackFiles.Find(1, blueDdg) == null
              && director.Picture.Contacts.Count == 0
              && director.Posture == OpforPosture.Reconnaissance
              && isr.WaitingForSatellitePass
              && EmconController.For(redPicket).State == EmconState.Bravo,
            $"Mountain radar destroyed + scout recalled -> Red blind (tracks=0, posture={director.Posture}, waitSat={isr.WaitingForSatellitePass}, picket EMCON={EmconController.For(redPicket).State})");

        // Step 3: Maritime MilitiaShadower spots dark Blue DDG visually, shadows at 14 km, relays into Red TrackFiles, and creates Blue ROE dilemma
        var militia = MilitiaShadower.Spawn(
            world,
            Off + new Vector3(0f, 0f, -32_000f), // 16 km south of Blue DDG (inside 20 km visual lookout range)
            headingDeg: 0f,
            patrolSpeedKn: 14f,
            redSide: 1,
            vesselName: "MV DONG HAI 01",
            mmsi: "412000101");
        await Frames(tree, 3);

        await WaitUntil(tree, 10.0, () => militia.RelaysSent >= 3 && TrackFiles.Find(1, blueDdg)?.State == TrackState.Firm);
        var militiaRelayed = TrackFiles.Find(1, blueDdg);
        float wpStandoffKm = militia.LastShadowWaypoint.HasValue && militiaRelayed != null
            ? militia.LastShadowWaypoint.Value.DistanceTo(TrackFiles.EstimateNow(militiaRelayed)) / 1000f
            : -1f;
        Check(militia.State == MilitiaShadowerState.Shadowing
              && militia.RelaysSent >= 3
              && militiaRelayed != null
              && militiaRelayed.LastRadar == "Militia Datalink"
              && Mathf.Abs(wpStandoffKm - liveRules.ShadowRangeKm) < 1.0f,
            $"MilitiaShadower spotted dark Blue DDG visually -> {militia.State} @ {wpStandoffKm:0.#} km, relayed {militia.RelaysSent} updates ({militiaRelayed?.Name} {militiaRelayed?.State})");

        // Verify ROE dilemma for Blue under WeaponsTight: civilian AIS + 14 kn + silent radar -> Blue cannot fire!
        var roeRules = RoeRules.Load();
        roeRules.Enforced = true;
        RoeEvaluator.SetSideRoe(0, RoeState.WeaponsTight);
        militia.Ship.GetNodeOrNull<AisTransponder>("AisTransponder")?.BroadcastOnce();
        var militiaEcho = RadarEcho.For(militia.Ship);
        var blueTrackOnMilitia = new RadarTrack
        {
            Number = 901, Side = 0, Echo = militiaEcho, State = TrackState.Firm,
            Position = militia.Ship.GlobalPosition, Velocity = militia.Ship.Forward * militia.Ship.Speed,
            Hits = 10, Quality = 0.9f,
        };
        bool blueCanFire = RoeEvaluator.CanEngage(blueDdg, blueTrackOnMilitia, out string roeReason);
        Check(!blueCanFire && blueTrackOnMilitia.Disposition == TrackDisposition.Neutral,
            $"Blue ROE dilemma under WeaponsTight: blocked from firing on MilitiaShadower (disp={blueTrackOnMilitia.Disposition}, reason=\"{roeReason}\")");

        Engine.TimeScale = 1.0;
        world.QueueFree();
        await Frames(tree, 2);
        TrackFiles.Clear();
        BearingTrackFiles.Clear();
        EmitterRegistry.Clear();
        OpforRules.SetOverride(null);
    }
}
