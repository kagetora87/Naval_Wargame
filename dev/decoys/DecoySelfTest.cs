using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using NavalWargame.Sensors.Emcon;
using NavalWargame.Sensors.Radar;
using NavalWargame.Ships;
using NavalWargame.Ships.Vision;
using NavalWargame.Weapons;
using NavalWargame.Weapons.Ciws;
using NavalWargame.Weapons.Decoys;
using NavalWargame.Weapons.Doctrine;
using NavalWargame.Weapons.Sm6;
using NavalWargame.World;

namespace NavalWargame.Dev.Decoys;

/// <summary>
/// Headless verification for Kill-Web Phase 2 (Expendable RF Decoys MALD, OWA Saturation Drone Swarms,
/// and Threat-Cost Weapon-Target Allocation):
///   `godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --decoy-selftest`
///   `godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --decoy-fill`
/// </summary>
public static class DecoySelfTest
{
    private static int _fails;

    private static void Check(bool ok, string what)
    {
        GD.Print($"{(ok ? "  ok  " : "  FAIL")} {what}");
        if (!ok) _fails++;
    }

    private const string DdgModel = "res://assets/ships/ddg51/ddg51.gltf";
    private const string WarshipHull = "res://ships/hulls/placeholder_warship/placeholder_warship_hull.tres";
    private const string WarshipRadar = "res://sensors/radar/classes/placeholder_warship_radar.tres";
    private static readonly Vector3 Off = new(1_200_000f, 0f, 0f);

    private sealed class MockThreat : IThreat
    {
        public Vector3 ThreatPosition { get; set; }
        public Vector3 ThreatVelocity { get; set; }
        public Ship ThreatTarget { get; set; }
        public Ship ThreatLauncher { get; set; }
        public int ThreatSide { get; set; } = 1;
        public string SeekerType { get; set; } = "ActiveRadar";
        public bool SeekerActive => true;
        public bool SeekerSees(Vector3 point) => false;
        public bool ThreatAlive { get; set; } = true;
        public bool Destroy(Vector3 at) { ThreatAlive = false; return true; }
        public bool Seduced => false;
        public bool Seduce(IDecoy decoy) => false;
    }

    public static void Fill(SceneTree tree)
    {
        DirAccess.MakeDirRecursiveAbsolute("res://weapons/decoys");
        if (!ResourceLoader.Exists(DecoyDroneSettings.MaldPath))
            ResourceSaver.Save(DecoyDroneSettings.CreateMaldDefaults(), DecoyDroneSettings.MaldPath);
        if (!ResourceLoader.Exists(DecoyDroneSettings.OwaDronePath))
            ResourceSaver.Save(DecoyDroneSettings.CreateOwaDefaults(), DecoyDroneSettings.OwaDronePath);

        foreach (var f in Tuning.TuningCatalog.Discover())
            if (f.Path.StartsWith("res://weapons/decoys/"))
                GD.Print($"fill {f.Path}: {f.Save()}");
        GameQuit.Request(tree);
    }

    public static async void Run(SceneTree tree)
    {
        var cond = (ConditionsSettings)ConditionsSettings.Load().Duplicate();
        cond.SeaStateFromWind = false;
        cond.SeaState = 2;
        cond.TimeOfDay = 12f;
        cond.HoursPerMinute = 0f;
        cond.WeatherFile = "res://world/conditions/weather/clear.tres";
        Conditions.Use(cond);

        if (tree.CurrentScene != null)
            tree.CurrentScene.ProcessMode = Node.ProcessModeEnum.Disabled;
        foreach (var r in ShipRadar.All.ToArray())
            r.ProcessMode = Node.ProcessModeEnum.Disabled;

        try
        {
            await PartA(tree);
            await PartB(tree);
            await PartC(tree);

            GD.Print("\n--- Readouts ---");
            foreach (var s in DecoyDroneSettings.All())
                GD.Print($"\n[{s.DisplayName}]\n{s.Readout()}");
        }
        catch (Exception e)
        {
            GD.Print("  FAIL exception: " + e);
            _fails++;
        }
        finally
        {
            Sight.LandHeight = null;
            Sm6VlsLauncher.ClearFleetState();
            FireControlChannels.ClearAll();
            Conditions.Use(null);
            TrackFiles.Clear();
            EmitterRegistry.Clear();
            Engine.TimeScale = 1.0;
        }

        GD.Print(_fails == 0 ? "DECOY SELFTEST PASS" : $"DECOY SELFTEST FAILED ({_fails})");
        GameQuit.Request(tree, _fails == 0 ? 0 : 1);
    }

    private static async Task Frames(SceneTree tree, int n = 2)
    {
        for (int i = 0; i < n; i++)
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
    }

    private static async Task WaitGame(SceneTree tree, double gameSeconds)
    {
        double elapsed = 0;
        ulong guard = Time.GetTicksMsec() + 45000;
        while (elapsed < gameSeconds && Time.GetTicksMsec() < guard)
        {
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
            elapsed += tree.Root.GetProcessDeltaTime();
        }
    }

    private static async Task<bool> WaitGameUntil(SceneTree tree, double maxGameSeconds, Func<bool> cond)
    {
        double elapsed = 0;
        ulong guard = Time.GetTicksMsec() + 45000;
        while (elapsed < maxGameSeconds && Time.GetTicksMsec() < guard)
        {
            if (cond()) return true;
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
            elapsed += tree.Root.GetProcessDeltaTime();
        }
        return cond();
    }

    // ---------------------------------------------------------------- A: pure rules
    private static async Task PartA(SceneTree tree)
    {
        GD.Print("--- A: ThreatCategory.DroneOrDecoy, MALD emulated RCS discrimination, ThreatPriorityScore, WTA presets ---");
        var mald = DecoyDroneSettings.Load(DecoyDroneSettings.MaldPath);
        var owa = DecoyDroneSettings.Load(DecoyDroneSettings.OwaDronePath);
        Check(mald.ResourcePath == DecoyDroneSettings.MaldPath && mald.IsDecoy && mald.ExplosionUnits <= 0f,
            $"mald.tres loaded (IsDecoy={mald.IsDecoy}, speed={mald.CruiseSpeedMps:0} m/s, warhead={mald.ExplosionUnits:0.##})");
        Check(owa.ResourcePath == DecoyDroneSettings.OwaDronePath && !owa.IsDecoy && owa.ExplosionUnits > 0f && owa.ActualCrossSectionM2 <= 0.1f,
            $"owa_drone.tres loaded (speed={owa.CruiseSpeedMps:0} m/s, RCS={owa.ActualCrossSectionM2:0.##} m², warhead={owa.ExplosionUnits:0.##})");

        // 1. ThreatLibrary.ClassifyCategory separates OWA drone from subsonic/supersonic AShMs
        var cOwa = ThreatLibrary.ClassifyCategory(owa.CruiseSpeedMps, owa.CruiseAltitudeM, 0f);
        var cSub = ThreatLibrary.ClassifyCategory(290f, 8f, 0f);
        var cSup = ThreatLibrary.ClassifyCategory(700f, 15f, 0f);
        var cHi = ThreatLibrary.ClassifyCategory(1800f, 4000f, -600f);
        var cMaldFar = ThreatLibrary.ClassifyCategory(mald.CruiseSpeedMps, mald.CruiseAltitudeM, 0f, discriminatedDecoy: false);
        var cMaldNear = ThreatLibrary.ClassifyCategory(mald.CruiseSpeedMps, mald.CruiseAltitudeM, 0f, discriminatedDecoy: true);
        Check(cOwa == ThreatCategory.DroneOrDecoy && cSub == ThreatCategory.Subsonic && cSup == ThreatCategory.Supersonic && cHi == ThreatCategory.HighDiver,
            $"ClassifyCategory separates OWA ({cOwa}), Subsonic ({cSub}), Supersonic ({cSup}), HighDiver ({cHi})");
        Check(cMaldFar == ThreatCategory.Subsonic && cMaldNear == ThreatCategory.DroneOrDecoy,
            $"MALD classifies as {cMaldFar} before discrimination and {cMaldNear} once discriminated");

        // 2. MALD emulated RCS beyond DiscriminateRangeKm vs revealed inside it / on visual sight
        float rcsFar = mald.EffectiveRcsAtRange(mald.DiscriminateRangeKm + 15f, false, out bool discFar);
        float rcsNear = mald.EffectiveRcsAtRange(mald.DiscriminateRangeKm * 0.5f, false, out bool discNear);
        float rcsVis = mald.EffectiveRcsAtRange(mald.DiscriminateRangeKm + 15f, true, out bool discVis);
        Check(!discFar && Mathf.IsEqualApprox(rcsFar, mald.EmulatedCrossSectionM2) && rcsFar >= 5f,
            $"MALD emulates {rcsFar:0.##} m² fighter/AShM RCS beyond {mald.DiscriminateRangeKm:0.#} km (discriminated={discFar})");
        Check(discNear && Mathf.IsEqualApprox(rcsNear, mald.ActualCrossSectionM2) && rcsNear < 1f,
            $"MALD reveals {rcsNear:0.##} m² actual RCS inside {mald.DiscriminateRangeKm:0.#} km (discriminated={discNear})");
        Check(discVis && Mathf.IsEqualApprox(rcsVis, mald.ActualCrossSectionM2),
            $"Visual/IR sight discriminates MALD even beyond radar discriminate range (RCS={rcsVis:0.##} m²)");

        // 3. ThreatPriorityScore ranks supersonic sea-skimmer above closer slow OWA drone
        var world = new Node3D { Name = "DecoyPartAWorld", Position = Off };
        tree.Root.AddChild(world);
        var ddg = new Ship { Name = "DDG_PartA", Side = 0, Position = Vector3.Zero, Speed = 0f, HeadingDeg = 0f };
        world.AddChild(ddg);
        await Frames(tree, 1);

        var closeDrone = new MockThreat
        {
            ThreatPosition = Off + new Vector3(0f, 60f, -4000f),
            ThreatVelocity = new Vector3(0f, 0f, 59f),
            ThreatTarget = ddg,
        };
        var farSupersonic = new MockThreat
        {
            ThreatPosition = Off + new Vector3(0f, 12f, -35000f),
            ThreatVelocity = new Vector3(0f, 0f, 700f),
            ThreatTarget = ddg,
        };
        float scoreDrone = ThreatLibrary.ThreatPriorityScore(closeDrone, ddg);
        float scoreSup = ThreatLibrary.ThreatPriorityScore(farSupersonic, ddg);
        Check(scoreSup > scoreDrone * 5f,
            $"ThreatPriorityScore ranks 35 km supersonic ({scoreSup:0.0000}) well above 4 km OWA drone ({scoreDrone:0.0000})");

        world.QueueFree();
        await Frames(tree, 1);
    }

    // ---------------------------------------------------------------- B: live engagement (8 OWA drones + 2 supersonic AShMs)
    private static async Task PartB(SceneTree tree)
    {
        GD.Print("--- B: live DDG under Standard AAW vs 8-drone OWA wave + 2 supersonic AShMs (x8 time) ---");
        Sight.LandHeight = _ => -50f;
        Sm6VlsLauncher.ClearFleetState();
        Engine.TimeScale = 8.0;

        var world = new Node3D { Name = "DecoyPartBWorld", Position = Off };
        tree.Root.AddChild(world);

        var ddg = new Ship
        {
            Name = "DDG_WtaBlue",
            Side = 0,
            ModelPath = DdgModel,
            HullClassPath = WarshipHull,
            RadarPath = WarshipRadar,
            Length = 155.3f,
            Beam = 20.1f,
            Speed = 0f,
            HeadingDeg = 0f,
            Position = Vector3.Zero,
        };
        world.AddChild(ddg);

        var vls = new Sm6VlsLauncher { Name = "Sm6Vls", Ship = ddg, World = world, CellCount = 24 };
        var ciwsFwd = new CiwsMount
        {
            Name = "CiwsFwd",
            Ship = ddg,
            World = world,
            MountNodeName = "CIWS_Fwd",
            RestBearingDeg = 0f,
            MaxTrainHalfArcDeg = 150f,
        };
        ddg.AddChild(vls);
        ddg.AddChild(ciwsFwd);
        await Frames(tree, 2);

        // Attach UnitDoctrine AFTER weapons are fitted so BuildDefaultPresets sees SM-6 and CIWS!
        var doc = ShipDoctrineController.For(ddg);
        doc.BuildDefaultPresets();
        doc.SetActivePreset(0); // Standard AAW
        doc.SetDoctrineActive(true);
        await Frames(tree, 2);

        var droneRule = doc.ActivePreset.GetCategoryRule(ThreatCategory.DroneOrDecoy);
        Check(!droneRule.HasWeapon(WeaponSystemKind.Sm6) && droneRule.HasWeapon(WeaponSystemKind.Ciws),
            "Standard AAW DroneOrDecoy preset holds SM-6 and routes to CIWS/SeaRAM/Gun");

        int sm6AtSupersonic = 0;
        int sm6AtDrones = 0;
        vls.Launched += m =>
        {
            if (m.ThreatTrack?.Threat is DecoyDrone) sm6AtDrones++;
            else sm6AtSupersonic++;
        };

        // Launch 8-drone OWA wave closing from 1.9 km bow-on (enters 1 nm CIWS range immediately)
        var swarm = new SwarmLauncher
        {
            Name = "RedSwarm",
            World = world,
            Side = 1,
            SettingsPath = DecoyDroneSettings.OwaDronePath,
            WaveSize = 8,
            AzimuthSpreadDeg = 22f,
            LateralSpacingM = 120f,
        };
        world.AddChild(swarm);
        var owaWave = swarm.SpawnWaveInFlight(Off + new Vector3(0f, 60f, -1900f), ddg, count: 8, alongTrackSpacingM: 140f);
        Check(owaWave.Count == 8, $"SwarmLauncher spawned 8-drone OWA wave (count={owaWave.Count})");

        // Launch 2 supersonic AShMs (Mach 2.1 = 700 m/s) from 22 km & 24 km
        var sup1 = Missile.CreateInFlight(Off + new Vector3(-600f, 15f, -22000f), Vector3.Back, 700f);
        sup1.Name = "Red_YJ18_1";
        sup1.CruiseSpeed = 700f;
        sup1.LaunchSide = 1;
        sup1.Target = ddg;
        var sup2 = Missile.CreateInFlight(Off + new Vector3(600f, 15f, -24000f), Vector3.Back, 700f);
        sup2.Name = "Red_YJ18_2";
        sup2.CruiseSpeed = 700f;
        sup2.LaunchSide = 1;
        sup2.Target = ddg;
        world.AddChild(sup1);
        world.AddChild(sup2);

        int ciwsStartAmmo = ciwsFwd.AmmoRemaining;
        bool done = await WaitGameUntil(tree, 10.0, () => sm6AtSupersonic >= 4 && (ciwsFwd.AmmoRemaining < ciwsStartAmmo || ciwsFwd.Kills > 0));
        await WaitGame(tree, 1.5);

        int ciwsFiredRounds = ciwsStartAmmo - ciwsFwd.AmmoRemaining;
        Check(sm6AtSupersonic >= 4 && sm6AtDrones == 0,
            $"SM-6 engaged both supersonic AShMs (sm6Sup={sm6AtSupersonic}) and held fire on all 8 OWA drones (sm6Drones={sm6AtDrones})");
        Check(done && (ciwsFiredRounds > 0 || ciwsFwd.Kills > 0),
            $"CIWS engaged OWA drone wave under Standard AAW (rounds={ciwsFiredRounds}, kills={ciwsFwd.Kills})");

        ClearWave(world);
        world.QueueFree();
        await Frames(tree, 2);
    }

    // ---------------------------------------------------------------- C: MALD EmitterRegistry + RadarEcho + staggered OrderWave
    private static async Task PartC(SceneTree tree)
    {
        GD.Print("--- C: MALD EmitterRegistry & RadarEcho discrimination + staggered SwarmLauncher.OrderWave ---");
        Sight.LandHeight = _ => -50f;
        Engine.TimeScale = 8.0;

        var world = new Node3D { Name = "DecoyPartCWorld", Position = Off };
        tree.Root.AddChild(world);

        var ddg = new Ship
        {
            Name = "DDG_PartC",
            Side = 0,
            HullClassPath = WarshipHull,
            RadarPath = WarshipRadar,
            Position = Vector3.Zero,
        };
        world.AddChild(ddg);
        await Frames(tree, 2);

        var mald = new DecoyDrone
        {
            Name = "MALD_Test_01",
            SettingsPath = DecoyDroneSettings.MaldPath,
            LaunchSide = 1,
            Target = ddg,
            CruiseDirection = Vector3.Back,
        };
        world.AddChild(mald);
        mald.GlobalPosition = Off + new Vector3(0f, 120f, -30000f);
        await Frames(tree, 2);

        bool foundEmitter = false;
        var emitters = EmitterRegistry.Refresh();
        for (int i = 0; i < emitters.Count; i++)
            if (emitters[i].Owner == mald && emitters[i].EmitterId == "mald_rf")
                foundEmitter = true;

        Check(foundEmitter && mald.Echo != null && mald.Echo.Settings.CrossSection >= 5f,
            $"MALD registers ActiveEmitter (mald_rf={foundEmitter}) and emulated RadarEcho (RCS={mald.Echo?.Settings?.CrossSection ?? 0f:0.##} m²)");
        Check(!mald.IsDiscriminatedBy(ddg) && ThreatLibrary.ClassifyThreat(mald, ddg) == ThreatCategory.Subsonic,
            "At 30 km (> 18 km), MALD is undiscriminated and classifies as Subsonic AShM");

        mald.GlobalPosition = Off + new Vector3(0f, 120f, -10000f);
        Check(mald.IsDiscriminatedBy(ddg) && ThreatLibrary.ClassifyThreat(mald, ddg) == ThreatCategory.DroneOrDecoy,
            "At 10 km (<= 18 km), MALD is discriminated as DroneOrDecoy");

        // Staggered OrderWave launches 4 drones over time
        var stagger = new SwarmLauncher
        {
            Name = "StaggerLauncher",
            World = world,
            Side = 1,
            SettingsPath = DecoyDroneSettings.OwaDronePath,
            LaunchIntervalSec = 0.6f,
        };
        world.AddChild(stagger);
        stagger.OrderWave(Off + new Vector3(5000f, 60f, -12000f), ddg, count: 4);
        bool allLaunched = await WaitGameUntil(tree, 5.0, () => stagger.LaunchedCount == 4);
        Check(allLaunched && stagger.PendingCount == 0,
            $"SwarmLauncher.OrderWave launched staggered 4-drone wave (launched={stagger.LaunchedCount}, pending={stagger.PendingCount})");

        ClearWave(world);
        world.QueueFree();
        await Frames(tree, 2);
    }

    private static void ClearWave(Node3D world)
    {
        foreach (Node ch in world.GetChildren())
        {
            if (ch is IThreat th) ThreatPicture.Unregister(th);
            if (ch is Missile or Sm6Missile or Interceptor or DecoyDrone)
                ch.QueueFree();
        }
    }
}
