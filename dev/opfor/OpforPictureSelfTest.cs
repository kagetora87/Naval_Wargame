using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using NavalWargame.Ai.Opfor;
using NavalWargame.Sensors.Emcon;
using NavalWargame.Sensors.Esm;
using NavalWargame.Sensors.Radar;
using NavalWargame.Sensors.Sonar;
using NavalWargame.Ships;
using NavalWargame.Ships.Vision;
using NavalWargame.Weapons;
using NavalWargame.World;

namespace NavalWargame.Dev.Opfor;

/// <summary>
/// Headless verification for Slice 4 Phase 1 (Honest <see cref="OpforPicture"/> &amp;
/// <see cref="OpforDirector"/> posture state machine):
///   `godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --opfor-fill`
///   `godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --opfor-selftest`
/// </summary>
public static class OpforPictureSelfTest
{
    private const string WarshipHull = "res://ships/hulls/placeholder_warship/placeholder_warship_hull.tres";
    private const string WarshipRadar = "res://sensors/radar/classes/placeholder_warship_radar.tres";
    private const string DdgModel = "res://assets/ships/ddg51/ddg51.gltf";
    private const string LcsModel = "res://assets/ships/lcs2/lcs2.gltf";

    private static readonly Vector3 Off = new(650_000f, 0f, 0f);

    private static int _fails;

    private static void Check(bool ok, string what)
    {
        GD.Print($"{(ok ? "  ok  " : "  FAIL")} {what}");
        if (!ok) _fails++;
    }

    public static void Fill(SceneTree tree)
    {
        DirAccess.MakeDirRecursiveAbsolute("res://ai/opfor");
        if (!ResourceLoader.Exists(OpforRules.Path))
        {
            var r = new OpforRules { Enabled = false };
            ResourceSaver.Save(r, OpforRules.Path);
        }
        else if (ResourceLoader.Load<OpforRules>(OpforRules.Path) is { } loaded)
        {
            loaded.Enabled = false;
            ResourceSaver.Save(loaded, OpforRules.Path);
        }

        foreach (var f in Tuning.TuningCatalog.Discover())
            if (f.Path == OpforRules.Path)
                GD.Print($"fill {f.Path}: {f.Save()}");

        GameQuit.Request(tree);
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

        var defaultRules = OpforRules.Load();
        var vision = VisionRules.Load();
        bool savedHorizon = vision.UseHorizon, savedLand = vision.LandBlocks;
        RadarModel.Rng.Seed = 20261205;
        EsmModel.Rng.Seed = 20261205;

        if (tree.CurrentScene != null)
            tree.CurrentScene.ProcessMode = Node.ProcessModeEnum.Disabled;
        foreach (var r in ShipRadar.All.ToArray())
            r.ProcessMode = Node.ProcessModeEnum.Disabled;
        foreach (var e in ShipEsm.All.ToArray())
            e.ProcessMode = Node.ProcessModeEnum.Disabled;

        try
        {
            PartA(defaultRules);
            await PartB(tree);
            PartC(defaultRules);

            GD.Print("\n--- Readout ---");
            GD.Print($"\n[{defaultRules.DisplayName}]\n{defaultRules.Readout()}");
        }
        catch (Exception e)
        {
            GD.Print("  FAIL exception: " + e);
            _fails++;
        }
        finally
        {
            OpforRules.SetOverride(null);
            vision.UseHorizon = savedHorizon;
            vision.LandBlocks = savedLand;
            Sight.LandHeight = null;
            Conditions.Use(null);
            Engine.TimeScale = 1.0;
            TrackFiles.Clear();
            BearingTrackFiles.Clear();
            EmitterRegistry.Clear();
        }

        GD.Print(_fails == 0 ? "OPFOR SELFTEST PASS" : $"OPFOR SELFTEST FAILED ({_fails})");
        GameQuit.Request(tree, _fails == 0 ? 0 : 1);
    }

    // -------------------------------------------------------------------------
    // Part A: Pure Rules (Fog-of-War Isolation, Classes, Defense Weight, Posture State Machine)
    // -------------------------------------------------------------------------
    private static void PartA(OpforRules defaultRules)
    {
        GD.Print("--- A: pure OpforPicture & OpforDirector rules ---");

        Check(ResourceLoader.Exists(OpforRules.Path) && !defaultRules.Enabled && defaultRules.RedSide == 1,
            $"opfor_rules.tres loaded with Enabled={defaultRules.Enabled} (backward-compatible default) & RedSide={defaultRules.RedSide}");

        var rules = new OpforRules
        {
            Enabled = true,
            RedSide = 1,
            StrikeMaxErrorM = 2500f,
            FirmMinTrackQuality = 0.35f,
            FirmMinTq = 4,
            EscortDefenseWeight = 3f,
            HvuSelfDefenseWeight = 2f,
            BaseOtherDefenseWeight = 1f,
            MilitaryEmitterDefenseBonus = 1f,
            EscortSupportRadiusKm = 45f,
            NearbyEscortSupportShare = 0.75f,
            MinStrikeSalvoRatio = 1.0f,
            PreservationThreshold = 0.30f,
            ExploitationSpeedDropFraction = 0.35f,
            MinBaselineSpeedMps = 3.0f,
        };

        var pic = new OpforPicture();
        var fullForce = RedForceStatus.FromCounts(aliveCombatants: 2, initialCombatants: 2, strikeMissilesReady: 8, strikeMissilesMax: 8);

        // 1. Dark Blue force -> 0 contacts, Reconnaissance
        pic.Update(0.0, Array.Empty<RadarTrack>(), Array.Empty<BearingTrack>(), null, rules);
        var d0 = OpforDirector.Evaluate(pic, fullForce, rules);
        Check(pic.Contacts.Count == 0 && d0.Posture == OpforPosture.Reconnaissance,
            $"dark Blue ship -> 0 OpforContacts & posture={d0.Posture}");

        // 2. Single ESM LOB -> LobCueOnly & Stalking
        var lobTrack = new BearingTrack
        {
            Number = 1,
            Side = 1,
            State = BearingTrackState.BearingOnly,
            LatestSource = LobSource.Esm,
            LatestBearingDeg = 18f,
            LatestBearingErrorDeg = 2.0f,
            LatestOrigin = Vector3.Zero,
            EmitterClass = EmitterClass.MilitarySearch,
            EmitterId = "Search radar",
            ProbablePlatform = "Warship / DDG",
            LastCut = 1.0,
        };
        pic.Update(2.0, Array.Empty<RadarTrack>(), new[] { lobTrack }, null, rules);
        var dLob = OpforDirector.Evaluate(pic, fullForce, rules);
        var cLob = pic.Contacts.Count == 1 ? pic.Contacts[0] : null;
        Check(cLob != null
              && cLob.Quality == IntelQuality.LobCueOnly
              && cLob.EstimatedClass == EstimatedClass.Escort
              && !cLob.IsFireable
              && cLob.EstimatedDefenseWeight >= 4.0f
              && dLob.Posture == OpforPosture.Stalking,
            $"single ESM LOB -> {cLob?.Quality} ({cLob?.EstimatedClass}, defW={cLob?.EstimatedDefenseWeight:0.#}) & posture={dLob.Posture}");

        // 3. Satellite snapshot & Coasting track -> StaleFix & Stalking
        var satTrack = new RadarTrack
        {
            Number = 2,
            Side = 1,
            State = TrackState.Tentative,
            Quality = 0.09f,
            TrackQuality = 3,
            Error = 650f,
            Position = new Vector3(0f, 0f, -55_000f),
            LastRadar = "RED-SAR-1 (SAR)",
            LastUpdate = 4.0,
        };
        pic.Update(5.0, new[] { satTrack }, Array.Empty<BearingTrack>(), null, rules);
        var dSat = OpforDirector.Evaluate(pic, fullForce, rules);
        Check(pic.Contacts.Count == 1 && pic.Contacts[0].Quality == IntelQuality.StaleFix && !pic.Contacts[0].IsFireable && dSat.Posture == OpforPosture.Stalking,
            $"satellite snapshot -> {pic.Contacts[0].Quality} (not fireable) & posture={dSat.Posture}");

        var coastTrack = new RadarTrack
        {
            Number = 3,
            Side = 1,
            State = TrackState.Coasting,
            Quality = 0.70f,
            TrackQuality = 8,
            Error = 450f,
            Category = TrackCategory.Surface,
            Size = TrackSize.Medium,
            Position = new Vector3(0f, 0f, -35_000f),
            LastRadar = "Search radar",
            LastUpdate = 6.0,
        };
        pic.Update(7.0, new[] { coastTrack }, Array.Empty<BearingTrack>(), null, rules);
        var dCoast = OpforDirector.Evaluate(pic, fullForce, rules);
        Check(pic.Contacts.Count == 1 && pic.Contacts[0].Quality == IntelQuality.StaleFix && dCoast.Posture == OpforPosture.Stalking,
            $"coasting radar track -> {pic.Contacts[0].Quality} & posture={dCoast.Posture}");

        // 4. Launch datum -> LaunchDatum & EaboSite & Stalking
        var ld = pic.ReportLaunchDatum(new Vector3(12_000f, 0f, -28_000f), 195f, 8.0, 350f, EstimatedClass.EaboSite);
        pic.Update(9.0, Array.Empty<RadarTrack>(), Array.Empty<BearingTrack>(), null, rules);
        var dLd = OpforDirector.Evaluate(pic, fullForce, rules);
        Check(pic.Contacts.Count == 1 && pic.Contacts[0].Quality == IntelQuality.LaunchDatum
              && pic.Contacts[0].EstimatedClass == EstimatedClass.EaboSite && dLd.Posture == OpforPosture.Stalking,
            $"observed launch datum {ld.Id} -> {pic.Contacts[0].Quality} ({pic.Contacts[0].EstimatedClass}) & posture={dLd.Posture}");
        pic.Clear();

        // 5. Cross-fixed ESM (loose > StrikeMaxErrorM -> StaleFix, tight <= StrikeMaxErrorM -> FirmTrack -> StrikeCommit)
        var looseXfix = new BearingTrack
        {
            Number = 4,
            Side = 1,
            State = BearingTrackState.CrossFixed,
            HasFix = true,
            FixPosition = new Vector3(0f, 0f, -40_000f),
            SemiMajorM = 3600f,
            EmitterClass = EmitterClass.MilitarySearch,
            EmitterId = "Search radar",
            ProbablePlatform = "Warship / DDG",
            LastCut = 10.0,
        };
        pic.Update(10.0, Array.Empty<RadarTrack>(), new[] { looseXfix }, null, rules);
        Check(pic.Contacts[0].Quality == IntelQuality.StaleFix && OpforDirector.Evaluate(pic, fullForce, rules).Posture == OpforPosture.Stalking,
            $"cross-fix ±3600 m (> StrikeMaxErrorM 2500 m) stays {pic.Contacts[0].Quality}/Stalking");

        looseXfix.SemiMajorM = 900f;
        pic.Update(11.0, Array.Empty<RadarTrack>(), new[] { looseXfix }, null, rules);
        var dXfix = OpforDirector.Evaluate(pic, fullForce, rules);
        Check(pic.Contacts[0].Quality == IntelQuality.FirmTrack && pic.Contacts[0].IsFireable && dXfix.Posture == OpforPosture.StrikeCommit,
            $"tight cross-fix ±900 m (<= 2500 m) -> {pic.Contacts[0].Quality} & posture={dXfix.Posture}");

        // 6. Firm radar track: salvo ratio check & Preservation on depleted stock/combat power
        var firmDdg = new RadarTrack
        {
            Number = 5,
            Side = 1,
            State = TrackState.Firm,
            Quality = 0.85f,
            TrackQuality = 11,
            Error = 180f,
            Category = TrackCategory.Surface,
            Size = TrackSize.Medium,
            Position = new Vector3(0f, 0f, -22_000f),
            Velocity = new Vector3(15f, 0f, 0f),
            LastRadar = "Search radar",
            LastUpdate = 12.0,
        };
        var ddgToken = new Node3D { Name = "DdgCorrelator" };
        firmDdg.Echo = RadarEcho.Attach(ddgToken, new RadarEchoSettings { CrossSection = 1000f });
        lobTrack.TargetOwner = ddgToken;
        lobTrack.LastCut = 12.0;

        pic.Update(12.0, new[] { firmDdg }, new[] { lobTrack }, null, rules);
        var cDdg = pic.Find(ddgToken.GetInstanceId());

        // Under-strength salvo (3/8 = 37.5% >= 30% preservation, but < 4 required for defW=4) -> Stalking
        var lowSalvoForce = RedForceStatus.FromCounts(1, 1, strikeMissilesReady: 3, strikeMissilesMax: 8);
        var dUnder = OpforDirector.Evaluate(pic, lowSalvoForce, rules);
        // Full stock (8/8) -> StrikeCommit
        var dCommit = OpforDirector.Evaluate(pic, fullForce, rules);
        // Depleted stock (2/10 = 20% < 30%) -> Preservation
        var depletedAmmo = RedForceStatus.FromCounts(1, 1, strikeMissilesReady: 2, strikeMissilesMax: 10);
        var dPresAmmo = OpforDirector.Evaluate(pic, depletedAmmo, rules);
        // Depleted combat power (1/4 = 25% < 30%) -> Preservation
        var depletedPower = RedForceStatus.FromCounts(1, 4, strikeMissilesReady: 8, strikeMissilesMax: 8);
        var dPresPower = OpforDirector.Evaluate(pic, depletedPower, rules);

        Check(cDdg != null && cDdg.Quality == IntelQuality.FirmTrack && dUnder.Posture == OpforPosture.Stalking && dCommit.Posture == OpforPosture.StrikeCommit,
            $"firm DDG (defW={cDdg?.EstimatedDefenseWeight:0.#}): 3/8 stock holds in {dUnder.Posture}; 8/8 shifts to {dCommit.Posture}");
        Check(dPresAmmo.Posture == OpforPosture.Preservation && dPresPower.Posture == OpforPosture.Preservation,
            $"depleted Red stock (20%) -> {dPresAmmo.Posture}; depleted Red combat power (25%) -> {dPresPower.Posture}");

        // 7. Exploitation: SpeedDrop and emitter silence after strike
        pic.MarkStrikeCommitted(ddgToken.GetInstanceId(), 13.0);
        firmDdg.Velocity = new Vector3(5f, 0f, 0f); // 15 m/s -> 5 m/s (66.7% drop >= 35%)
        firmDdg.LastUpdate = 20.0;
        pic.Update(20.0, new[] { firmDdg }, new[] { lobTrack }, null, rules);
        var dExpSpeed = OpforDirector.Evaluate(pic, fullForce, rules);
        Check(cDdg.ObservedSpeedDrop && cDdg.IsDegraded && dExpSpeed.Posture == OpforPosture.Exploitation,
            $"post-strike speed drop (15->5 m/s) -> IsDegraded & posture={dExpSpeed.Posture}");

        // Emitter silent after strike (even with speed unchanged)
        firmDdg.Velocity = new Vector3(15f, 0f, 0f);
        lobTrack.State = BearingTrackState.Coasting;
        pic.Update(35.0, new[] { firmDdg }, new[] { lobTrack }, null, rules);
        var dExpSilent = OpforDirector.Evaluate(pic, fullForce, rules);
        Check(!cDdg.ObservedSpeedDrop && cDdg.ObservedEmitterSilentAfterStrike && cDdg.IsDegraded && dExpSilent.Posture == OpforPosture.Exploitation,
            $"post-strike emitter silence -> IsDegraded & posture={dExpSilent.Posture}");

        ddgToken.Free();
        pic.Clear();

        // 8. Class inference (HVU + Escort support, AirRelay, Missile filter, Submarine, Neutral exclusion)
        var hvuTrack = new RadarTrack
        {
            Number = 10, Side = 1, State = TrackState.Firm, Quality = 0.9f, TrackQuality = 12, Error = 150f,
            Category = TrackCategory.Surface, Size = TrackSize.Large,
            Position = new Vector3(0f, 0f, -30_000f), LastRadar = "Search radar", LastUpdate = 40.0,
        };
        var escortTrack = new RadarTrack
        {
            Number = 11, Side = 1, State = TrackState.Firm, Quality = 0.9f, TrackQuality = 12, Error = 150f,
            Category = TrackCategory.Surface, Size = TrackSize.Medium,
            Position = new Vector3(3_000f, 0f, -30_000f), LastRadar = "Search radar", LastUpdate = 40.0,
        };
        var airTrack = new RadarTrack
        {
            Number = 12, Side = 1, State = TrackState.Firm, Quality = 0.85f, TrackQuality = 10, Error = 200f,
            Category = TrackCategory.Air, Size = TrackSize.Small,
            Position = new Vector3(0f, 7000f, -35_000f), Velocity = new Vector3(185f, 0f, 0f),
            LastRadar = "Search radar", LastUpdate = 40.0,
        };
        var missileTrack = new RadarTrack
        {
            Number = 13, Side = 1, State = TrackState.Firm, Quality = 0.85f, TrackQuality = 10, Error = 120f,
            Category = TrackCategory.Air, Size = TrackSize.Small,
            Position = new Vector3(0f, 10f, -20_000f), Velocity = new Vector3(0f, 0f, 290f),
            LastRadar = "Search radar", LastUpdate = 40.0,
        };
        var neutralTrack = new RadarTrack
        {
            Number = 14, Side = 1, State = TrackState.Firm, Quality = 0.9f, TrackQuality = 12, Error = 100f,
            Category = TrackCategory.Surface, Size = TrackSize.Large, Disposition = TrackDisposition.Neutral,
            Position = new Vector3(-20_000f, 0f, -20_000f), LastRadar = "Search radar", LastUpdate = 40.0,
        };
        var subBearing = new BearingTrack
        {
            Number = 15, Side = 1, State = BearingTrackState.BearingOnly, LatestSource = LobSource.PassiveSonar,
            LatestBearingDeg = 270f, LatestBearingErrorDeg = 3f, EmitterClass = EmitterClass.Unknown, LastCut = 40.0,
        };

        pic.Update(40.0, new[] { hvuTrack, escortTrack, airTrack, missileTrack, neutralTrack }, new[] { subBearing }, null, rules);
        var cHvu = FindByLabel(pic, "T1010");
        var cEsc = FindByLabel(pic, "T1011");
        var cAir = FindByLabel(pic, "T1012");
        var cMsl = FindByLabel(pic, "T1013");
        var cNeu = FindByLabel(pic, "T1014");
        var cSub = FindByLabel(pic, "B1015");

        Check(cHvu?.EstimatedClass == EstimatedClass.HighValueUnit && cHvu.EstimatedDefenseWeight > rules.HvuSelfDefenseWeight
              && cEsc?.EstimatedClass == EstimatedClass.Escort
              && cAir?.EstimatedClass == EstimatedClass.AirRelay && !cAir.IsFireable
              && cMsl == null && cNeu == null
              && cSub?.EstimatedClass == EstimatedClass.Submarine && !cSub.IsFireable,
            $"classes: HVU(defW={cHvu?.EstimatedDefenseWeight:0.##}), Escort(defW={cEsc?.EstimatedDefenseWeight:0.##}), AirRelay(fireable={cAir?.IsFireable}), Sub, missile & neutral filtered");
    }

    private static OpforContact FindByLabel(OpforPicture pic, string label)
    {
        for (int i = 0; i < pic.Contacts.Count; i++)
            if (pic.Contacts[i].TrackLabel == label) return pic.Contacts[i];
        return null;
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
    // Part B: Live Ships (x8 time): EMCON Alpha empty -> Delta ESM LOB Stalking -> Picket FirmTrack StrikeCommit -> Depleted Preservation
    // -------------------------------------------------------------------------
    private static async Task PartB(SceneTree tree)
    {
        GD.Print("--- B: live ships (x8 time) EMCON Alpha -> Delta LOB Stalking -> FirmTrack StrikeCommit -> Preservation ---");
        TrackFiles.Clear();
        BearingTrackFiles.Clear();
        EmitterRegistry.Clear();

        var liveRules = new OpforRules
        {
            Enabled = true,
            RedSide = 1,
            UpdateIntervalSec = 0.5f,
            StrikeMaxErrorM = 2500f,
            FirmMinTrackQuality = 0.35f,
            FirmMinTq = 4,
            EscortDefenseWeight = 3f,
            MilitaryEmitterDefenseBonus = 1f,
            MinStrikeSalvoRatio = 1.0f,
            PreservationThreshold = 0.30f,
        };
        OpforRules.SetOverride(liveRules);

        var world = new Node3D { Name = "OpforLiveWorld", Position = Off };
        tree.Root.AddChild(world);

        // Blue DDG 48 km north of Red picket (beyond 41.05 km surface radar horizon!)
        var blueDdg = new Ship
        {
            Name = "DDG_Blue",
            Side = 0,
            ModelPath = DdgModel,
            HullClassPath = WarshipHull,
            RadarPath = WarshipRadar,
            Length = 155.3f,
            Beam = 20.1f,
            Speed = 0f,
            HeadingDeg = 180f,
            Position = new Vector3(0f, 0f, -48_000f),
        };
        // Red picket ship with LCS-2 8-cell NSM launcher and passive SLQ-32 ESM
        var redPicket = new Ship
        {
            Name = "Red_Picket",
            Side = 1,
            ModelPath = LcsModel,
            HullClassPath = WarshipHull,
            RadarPath = WarshipRadar,
            Length = 127.4f,
            Beam = 31.6f,
            Speed = 0f,
            HeadingDeg = 0f,
            Position = Vector3.Zero,
        };
        // Elevated Red unarmed ISR scout at 300 m alt (30 km from Blue DDG, EMCON Bravo: passive ESM only)
        var redScout = new Aircraft.Aircraft
        {
            Name = "Red_Esm_Scout",
            Callsign = "Red ISR-1",
            Side = 1,
            World = world,
            Position = new Vector3(0f, 300f, -18_000f),
            RadarEnabled = false,
        };
        var redScoutEsm = new ShipEsm
        {
            Name = "Esm",
            SettingsPath = EsmSettings.Alr67Path,
        };

        world.AddChild(blueDdg);
        world.AddChild(redPicket);
        world.AddChild(redScout);
        redScout.AddChild(redScoutEsm);
        await Frames(tree, 3);

        // Keep Red scout unarmed so Red picket's 8-cell NsmLauncher represents Red's strike stock cleanly
        redScout.Launcher?.Pylons.Clear();
        var redLauncher = new NsmLauncher { Name = "NsmLauncher", Ship = redPicket, World = world };
        redPicket.AddChild(redLauncher);

        var director = new OpforDirector { Name = "OpforDirector" };
        world.AddChild(director);
        var transitions = new List<OpforPosture>();
        director.PostureChanged += (_, next, _) => transitions.Add(next);
        await Frames(tree, 2);

        // Disable sonar so this test exercises pure Radar + ESM fog-of-war
        foreach (var sh in new[] { blueDdg, redPicket })
            if (sh.GetNodeOrNull<SonarSensor>("SonarSensor") is { } sn) { sn.PassiveEnabled = false; sn.ActiveEnabled = false; }

        EmconController.For(redScout).SetState(EmconState.Bravo);
        EmconController.For(blueDdg).SetState(EmconState.Alpha);

        Engine.TimeScale = 8.0;

        // 1. Blue DDG in EMCON Alpha beyond Red radar horizon -> OpforPicture stays empty
        await WaitUntil(tree, 8.0, () => false);
        Check(TrackFiles.Of(1).Count == 0
              && BearingTrackFiles.Of(1).Count == 0
              && director.Picture.Contacts.Count == 0
              && director.Posture == OpforPosture.Reconnaissance,
            $"Blue DDG in EMCON Alpha @ 48 km: Red picture empty ({director.Picture.Contacts.Count} contacts), posture={director.Posture}");

        // 2. Blue DDG switches to EMCON Delta -> Red ESM intercepts LOB & classifies emitter -> Stalking
        EmconController.For(blueDdg).SetState(EmconState.Delta);
        await WaitUntil(tree, 14.0, () =>
            director.Posture == OpforPosture.Stalking
            && director.Picture.Contacts.Count > 0
            && director.Picture.Contacts[0].EstimatedClass == EstimatedClass.Escort);
        var cLob = director.Picture.Contacts.Count > 0 ? director.Picture.Contacts[0] : null;
        Check(BearingTrackFiles.Of(1).Count >= 1
              && TrackFiles.Of(1).Count == 0
              && cLob != null
              && cLob.Quality == IntelQuality.LobCueOnly
              && cLob.EstimatedClass == EstimatedClass.Escort
              && director.Posture == OpforPosture.Stalking,
            $"Blue DDG in EMCON Delta: Red ESM LOB -> {cLob?.TrackLabel} {cLob?.Quality} ({cLob?.EstimatedClass}), posture={director.Posture}");

        // 3. Red picket closes into radar range (22 km from Blue DDG) -> FirmTrack -> StrikeCommit
        redPicket.Position = new Vector3(0f, 0f, -26_000f);
        await WaitUntil(tree, 16.0, () => director.Posture == OpforPosture.StrikeCommit);
        var rt = TrackFiles.Find(1, blueDdg);
        var cFirm = director.Picture.Contacts.Count > 0 ? director.Picture.Contacts[0] : null;
        Check(rt != null
              && rt.State == TrackState.Firm
              && cFirm != null
              && cFirm.Quality == IntelQuality.FirmTrack
              && cFirm.IsFireable
              && redLauncher.ReadyCount == 8
              && director.Posture == OpforPosture.StrikeCommit,
            $"Red picket @ 22 km acquires {rt?.Name} {rt?.State} -> {cFirm?.Quality} (defW={cFirm?.EstimatedDefenseWeight:0.#}, stock={redLauncher.ReadyCount}) -> posture={director.Posture}");

        // 4. Deplete Red picket missiles below 30% (2 / 8 = 25%) -> Preservation
        redLauncher.ExpendCells(6);
        await WaitUntil(tree, 4.0, () => director.Posture == OpforPosture.Preservation);
        Check(redLauncher.ReadyCount == 2 && director.Posture == OpforPosture.Preservation
              && transitions.Contains(OpforPosture.Stalking)
              && transitions.Contains(OpforPosture.StrikeCommit)
              && transitions.Contains(OpforPosture.Preservation),
            $"Red strike stock depleted to {redLauncher.ReadyCount}/{redLauncher.Cells.Count} (25% < 30%) -> posture={director.Posture}");

        Engine.TimeScale = 1.0;
        world.QueueFree();
        await Frames(tree, 2);
        TrackFiles.Clear();
        BearingTrackFiles.Clear();
        EmitterRegistry.Clear();
        OpforRules.SetOverride(null);
    }

    // -------------------------------------------------------------------------
    // Part C: Backward Compatibility (Enabled = false) & Readout
    // -------------------------------------------------------------------------
    private static void PartC(OpforRules defaultRules)
    {
        GD.Print("--- C: backward-compatibility gate (Enabled=false) & Readout ---");
        OpforRules.SetOverride(null);
        TrackFiles.Clear();
        BearingTrackFiles.Clear();

        var dir = new OpforDirector();
        var dummyShip = new Ship { Name = "CompatDummy", Side = 0 };
        var echo = RadarEcho.Attach(dummyShip, new RadarEchoSettings { CrossSection = 1000f }, dummyShip, side: 0);
        TrackFiles.Report(1, echo, new RadarReturn { Db = 20f, Range = 15000f, CrossSection = 1000f, Blocked = "" },
            new Vector3(0f, 0f, -15_000f), 100f, "Search radar", from: null);
        TrackFiles.Report(1, echo, new RadarReturn { Db = 20f, Range = 15000f, CrossSection = 1000f, Blocked = "" },
            new Vector3(0f, 0f, -15_000f), 100f, "Search radar", from: null);
        TrackFiles.Report(1, echo, new RadarReturn { Db = 20f, Range = 15000f, CrossSection = 1000f, Blocked = "" },
            new Vector3(0f, 0f, -15_000f), 100f, "Search radar", from: null);

        // When OpforRules.Enabled == false, _Process must do nothing and stay Reconnaissance
        dir._Process(1.0);
        string readout = defaultRules.Readout();
        Check(!defaultRules.Enabled
              && dir.Posture == OpforPosture.Reconnaissance
              && dir.Picture.Contacts.Count == 0
              && readout.Contains("OFF (opt-in default)"),
            $"Enabled=false keeps OpforDirector idle (posture={dir.Posture}, contacts={dir.Picture.Contacts.Count}) & Readout valid");

        dir.Free();
        dummyShip.Free();
        TrackFiles.Clear();
    }
}
