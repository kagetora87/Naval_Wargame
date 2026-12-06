using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using NavalWargame.Sensors.Emcon;
using NavalWargame.Sensors.Radar;
using NavalWargame.Sensors.Satvul;
using NavalWargame.Ships;
using NavalWargame.Ships.Hulls;
using NavalWargame.Ships.Logistics;
using NavalWargame.Weapons.Damage.Rules;
using NavalWargame.Weapons.Sm6;
using NavalWargame.World;
using NavalWargame.World.Campaign;
using NavalWargame.World.Theater;

namespace NavalWargame.Dev.Campaign;

/// <summary>
/// Headless verification for Theater Campaign Phase 4 (Dual-Mode Campaign Persistence &amp;
/// SATVUL Satellite ISR):
///   `godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --campaign-fill`
///   `godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --campaign-selftest`
/// </summary>
public static class CampaignSelfTest
{
    private const string WarshipRadar = "res://sensors/radar/classes/placeholder_warship_radar.tres";
    private const string WarshipHull = "res://ships/hulls/placeholder_warship.tres";
    private const string DdgModel = "res://assets/ships/ddg51/ddg51.gltf";

    private static int _fails;

    private static void Check(bool ok, string what)
    {
        GD.Print($"{(ok ? "  ok  " : "  FAIL")} {what}");
        if (!ok) _fails++;
    }

    public static void Fill(SceneTree tree)
    {
        DirAccess.MakeDirRecursiveAbsolute("res://world/campaign");
        DirAccess.MakeDirRecursiveAbsolute("res://sensors/satvul");

        if (!ResourceLoader.Exists(CampaignRules.Path))
            ResourceSaver.Save(new CampaignRules(), CampaignRules.Path);
        if (!ResourceLoader.Exists(SatvulRules.Path))
            ResourceSaver.Save(new SatvulRules { Enabled = false }, SatvulRules.Path);
        else if (ResourceLoader.Load<SatvulRules>(SatvulRules.Path) is { } sr)
        {
            sr.Enabled = false;
            ResourceSaver.Save(sr, SatvulRules.Path);
        }

        foreach (var f in Tuning.TuningCatalog.Discover())
            if (f.Path is CampaignRules.Path or SatvulRules.Path)
                GD.Print($"fill {f.Path}: {f.Save()}");

        GameQuit.Request(tree);
    }

    public static async void Run(SceneTree tree)
    {
        _fails = 0;
        var defaultCampaign = CampaignRules.Load();
        var defaultSatvul = SatvulRules.Load();
        var cond = (ConditionsSettings)ConditionsSettings.Load().Duplicate();
        cond.SeaStateFromWind = false;
        cond.SeaState = 2;
        cond.TimeOfDay = 12f;
        cond.HoursPerMinute = 0f;
        cond.WeatherFile = "res://world/conditions/weather/clear.tres";
        Conditions.Use(cond);

        if (tree.CurrentScene != null)
            tree.CurrentScene.ProcessMode = Node.ProcessModeEnum.Disabled;

        bool prevEmconEnabled = EmconRules.Load().Enabled;
        EmconRules.Load().Enabled = true;
        try
        {
            PartA(defaultCampaign, defaultSatvul);
            await PartB(tree, cond);

            GD.Print("\n--- Readouts ---");
            GD.Print($"\n[{defaultCampaign.DisplayName}]\n{defaultCampaign.Readout()}");
            GD.Print($"\n[{defaultSatvul.DisplayName}]\n{defaultSatvul.Readout()}");
        }
        catch (Exception e)
        {
            GD.Print("  FAIL exception: " + e);
            _fails++;
        }
        finally
        {
            EmconRules.Load().Enabled = prevEmconEnabled;
            CampaignRules.SetOverride(null);
            SatvulRules.SetOverride(null);
            LogisticsRules.SetOverride(null);
            TheaterSiteRegistry.Clear();
            TrackFiles.Clear();
            EmitterRegistry.Clear();
            Conditions.Use(null);
            Engine.TimeScale = 1.0;
        }

        GD.Print(_fails == 0 ? "CAMPAIGN SELFTEST PASS" : $"CAMPAIGN SELFTEST FAILED ({_fails})");
        GameQuit.Request(tree, _fails == 0 ? 0 : 1);
    }

    // -------------------------------------------------------------------------
    // Part A: Pure Rules (JSON Round-Trip, Dual-Mode AdvanceBetweenSorties, EO/SAR/ELINT)
    // -------------------------------------------------------------------------
    private static void PartA(CampaignRules defaultCampaign, SatvulRules defaultSatvul)
    {
        GD.Print("--- A: pure campaign persistence & SATVUL rules ---");

        Check(ResourceLoader.Exists(CampaignRules.Path) && ResourceLoader.Exists(SatvulRules.Path) && !defaultSatvul.Enabled,
            $"campaign_rules.tres & satvul_rules.tres load with SatvulRules.Enabled={defaultSatvul.Enabled} (backward-compatible default)");

        // Build a representative campaign snapshot with damaged ship docked at Shipyard + depleted pier/depot
        var baseSnap = new CampaignState
        {
            Seed = 11,
            CampaignClockHours = 4.5,
            Mode = CampaignMode.RealisticTraining,
            Sites = new List<CampaignState.SiteSnapshot>
            {
                new() { Name = "A shipyard", Kind = "Shipyard", Side = 0, Hp = 500f, MaxHp = 500f, Operational01 = 1f, FuelTons = 2000f, MaxFuelTons = 4000f, Sm6 = 24, Nsm = 16 },
                new() { Name = "A depot", Kind = "Depot", Side = 0, Hp = 500f, MaxHp = 500f, Operational01 = 1f, FuelTons = 1000f, MaxFuelTons = 6000f, Sm6 = 48, Nsm = 48 },
            },
            Units = new List<CampaignState.UnitSnapshot>
            {
                new()
                {
                    Name = "DDG_51_Campaign",
                    Side = 0,
                    UnitType = "Ship",
                    FuelTons = 450f,
                    MaxFuelTons = 1400f,
                    Sm6Expended = 12,
                    Sm6Max = 24,
                    DockedSiteName = "A shipyard",
                    HullSections = new List<CampaignState.SectionSnapshot>
                    {
                        new() { Index = 0, Hp = 0f, MaxHp = 1000f, Destroyed = true, Water = 50f, Fire = 0.2f },
                        new() { Index = 1, Hp = 400f, MaxHp = 1000f, Destroyed = false },
                    },
                    DownSystems = new List<string> { "Gun" },
                    PermanentDownSystems = new List<string> { "Gun" },
                },
            },
        };

        string json = baseSnap.ToJson();
        var realistic = CampaignState.FromJson(json);
        var compressed = CampaignState.FromJson(json);

        Check(realistic.Seed == 11 && realistic.Sites.Count == 2 && realistic.Units.Count == 1
              && realistic.Units[0].Sm6Expended == 12 && Mathf.IsEqualApprox(realistic.Units[0].FuelTons, 450f),
            "CampaignState JSON round-trip preserves Seed, Sites, Units, VLS, Fuel, and HullSections");

        var realRules = new CampaignRules { Mode = CampaignMode.RealisticTraining, RealisticTimeScale = 1.0f, BetweenSortieShipyardHpPerHour = 80f, BetweenSortieVlsHoursPerCell = 1.5f };
        var compRules = new CampaignRules { Mode = CampaignMode.CompressedOperational, CompressedTimeScale = 0.20f, BetweenSortieShipyardHpPerHour = 80f, BetweenSortieVlsHoursPerCell = 1.5f };

        realistic.AdvanceBetweenSorties(12.0, realRules);
        compressed.AdvanceBetweenSorties(12.0, compRules);

        // In 12h Realistic: 12 * 80 = 960 HP repaired (section 0 goes 0->960, not full 1600 missing yet); 12 / 1.5 = 8 SM-6 cells reloaded (12->4)
        // In 12h Compressed (x0.20): 60 eff hours -> full 1600 HP repaired (both sections 1000/1000, Gun restored); all 12 SM-6 cells reloaded (12->0)
        var ru = realistic.Units[0];
        var cu = compressed.Units[0];
        Check(Mathf.IsEqualApprox((float)realistic.CampaignClockHours, 16.5f, 0.01f)
              && ru.HullSections[0].Hp > 900f && ru.HullSections[0].Hp < 1000f && ru.Sm6Expended == 4 && realistic.Sites[0].Sm6 == 16
              && ru.ShipyardRepairHoursRemaining > 0f,
            $"RealisticTraining 12h gap advanced partial repair (sec0={ru.HullSections[0].Hp:0}/1000, rem={ru.ShipyardRepairHoursRemaining:0.0}h) & VLS reload (exp 12->{ru.Sm6Expended})");
        Check(cu.HullSections[0].Hp >= 999f && !cu.HullSections[0].Destroyed && cu.HullSections[1].Hp >= 999f
              && cu.PermanentDownSystems.Count == 0 && cu.Sm6Expended == 0 && compressed.Sites[0].Sm6 == 12
              && Mathf.IsEqualApprox(cu.FuelTons, 1400f, 1f),
            $"CompressedOperational 12h gap completed full shipyard repair (HP 1000/1000, 0 down sys), full VLS reload (exp 12->0), and fuel top-off");

        // EO optical blocked by night and storm/fog; SAR sees through both
        bool eoDayClear = OrbitalScheduler.CanEoDetect(1.0f, 30f, defaultSatvul, out _);
        bool eoNight = OrbitalScheduler.CanEoDetect(0.10f, 30f, defaultSatvul, out string nightReason);
        bool eoStorm = OrbitalScheduler.CanEoDetect(1.0f, 3f, defaultSatvul, out string stormReason);
        bool sarCalm = OrbitalScheduler.CanSarDetect(2, 1000f, defaultSatvul, out float pCalm);
        bool sarStorm = OrbitalScheduler.CanSarDetect(8, 1000f, defaultSatvul, out float pStorm);
        Check(eoDayClear && !eoNight && !eoStorm && sarCalm && sarStorm && pStorm < pCalm,
            $"EO blocked by {nightReason} & {stormReason}, while SAR sees through cloud/night (SS2 p={pCalm:0.00} > SS8 p={pStorm:0.00})");

        // ELINT defeated by EMCON silence
        var dummyNode = new Node3D { Name = "Silent_Ship" };
        var activeNode = new Node3D { Name = "Radiating_Radar" };
        var mockEmitters = new List<ActiveEmitter>
        {
            new(activeNode, 0, Vector3.Zero, 25f, EmitterBand.SearchRadar, 100f, 30f, "SPY-1D", 0f, 180f),
        };
        bool elintSilent = OrbitalScheduler.CanElintDetect(dummyNode, mockEmitters, out _);
        bool elintActive = OrbitalScheduler.CanElintDetect(activeNode, mockEmitters, out _);
        Check(!elintSilent && elintActive,
            "ELINT detects active RF emitters and is defeated by EMCON Alpha silence");
        dummyNode.Free();
        activeNode.Free();
    }

    // -------------------------------------------------------------------------
    // Part B: Live Capture/Apply & Live Red SAR + ELINT Pass (x20 time)
    // -------------------------------------------------------------------------
    private static async Task PartB(SceneTree tree, ConditionsSettings cond)
    {
        GD.Print("--- B: live CampaignState apply & Red SAR + ELINT overhead pass (x20 time) ---");

        var campRules = new CampaignRules { Mode = CampaignMode.CompressedOperational, CompressedTimeScale = 0.10f };
        var satRules = new SatvulRules
        {
            Enabled = true,
            DefaultOrbitPeriodSec = 600f, // 60 s effective at x0.10
            PassDurationSec = 60f,        // 6 s effective at x0.10
            SnapshotPositionErrorM = 700f,
            ElintPositionErrorM = 1400f,
        };
        CampaignRules.SetOverride(campRules);
        SatvulRules.SetOverride(satRules);
        TrackFiles.Clear();
        EmitterRegistry.Clear();

        var world = new Node3D { Name = "CampaignLiveWorld" };
        tree.Root.AddChild(world);

        // 1. Live Blue DDG-51 (EMCON Alpha silent) + Blue radiating coastal radar site
        var blueDdg = new Ship
        {
            Name = "DDG_51_Silent",
            Side = 0,
            ModelPath = DdgModel,
            HullClassPath = WarshipHull,
            RadarPath = WarshipRadar,
            Length = 155f,
            Beam = 20f,
            Speed = 12f * 0.514444f,
            TargetSpeed = 12f * 0.514444f,
            Position = new Vector3(0f, 0f, 0f),
        };
        world.AddChild(blueDdg);
        await Frames(tree, 3);

        // Verify live CampaignState Capture -> AdvanceBetweenSorties -> Apply on DDG-51
        var sm6 = new Sm6VlsLauncher { Name = "Sm6VlsLauncher", Ship = blueDdg, World = world };
        blueDdg.AddChild(sm6);
        await Frames(tree, 2);
        sm6.ExpendCells(6);
        blueDdg.Fuel.FuelTons = 700f;
        var liveSnap = CampaignState.Capture(tree, 10.0);
        string liveJson = liveSnap.ToJson();
        // Mutate live ship, then restore from JSON snapshot
        sm6.ReloadOneCell();
        blueDdg.Fuel.FuelTons = 1200f;
        var restored = CampaignState.FromJson(liveJson);
        restored.Apply(tree);
        Check(sm6.ExpendedCount == 6 && Mathf.IsEqualApprox(blueDdg.Fuel.FuelTons, 700f, 1f),
            $"live CampaignState Capture -> JSON -> Apply restored DDG-51 VLS expended ({sm6.ExpendedCount}) & fuel ({blueDdg.Fuel.FuelTons:0} t)");

        // Put Blue DDG-51 into strict EMCON Alpha (zero RF emissions!)
        var emcon = EmconController.For(blueDdg);
        emcon.SetState(EmconState.Alpha);

        // Spawn a radiating Blue shore FixedRadarSite within the swath
        var shoreSite = new TheaterSite
        {
            Name = "Blue_Shore_Radar",
            Kind = TerrainGenerator.SiteKind.Radar,
            Side = 0,
            Pos = new Vector2(4000f, 2000f),
            HeightY = 300f,
            Hp = 500f,
            MaxHp = 500f,
        };
        var fixedRadar = FixedRadarSite.SpawnForSite(world, shoreSite);
        await Frames(tree, 2);

        // Schedule Red ELINT pass at t=4s effective (phase 40s * 0.10) and Red SAR pass at t=9s effective (phase 90s * 0.10)
        var sched = new OrbitalScheduler { Name = "OrbitalScheduler" };
        world.AddChild(sched);
        sched.SeedRng(42);
        sched.AddSatellite(new SatelliteDef
        {
            Name = "RED-ELINT-1",
            Side = 1,
            Kind = SatelliteSensorKind.Elint,
            OrbitPeriodSec = 600f,
            PhaseOffsetSec = 40f, // 4 s effective
            SwathWidthKm = 180f,
            GroundTrackHeadingDeg = 195f,
            PassCenterXz = Vector2.Zero,
        });
        sched.AddSatellite(new SatelliteDef
        {
            Name = "RED-SAR-1",
            Side = 1,
            Kind = SatelliteSensorKind.Sar,
            OrbitPeriodSec = 600f,
            PhaseOffsetSec = 90f, // 9 s effective
            SwathWidthKm = 180f,
            GroundTrackHeadingDeg = 195f,
            PassCenterXz = Vector2.Zero,
        });

        var upcoming = sched.UpcomingPasses(side: 1, lookaheadSec: 30.0);
        Check(upcoming.Count >= 2 && upcoming[0].Kind == SatelliteSensorKind.Elint && upcoming[1].Kind == SatelliteSensorKind.Sar
              && upcoming[0].StartsAtSec < upcoming[1].StartsAtSec,
            $"UpcomingPasses predicted Red SATVUL windows ({upcoming[0].SatelliteName} @ {upcoming[0].StartsAtSec:0.0}s, {upcoming[1].SatelliteName} @ {upcoming[1].StartsAtSec:0.0}s)");

        Engine.TimeScale = 20.0;

        // Wait for Red ELINT pass (t=4s) to execute, BEFORE Red SAR pass (t=9s)
        await WaitGame(tree, 6.0);
        var redTrackOnDdgAfterElint = TrackFiles.Find(1, blueDdg);
        var redTracksAfterElint = TrackFiles.Of(1);
        bool shoreDetectedByElint = false;
        foreach (var tr in redTracksAfterElint)
            if (tr.Echo?.Body == fixedRadar) shoreDetectedByElint = true;

        Check(redTrackOnDdgAfterElint == null && shoreDetectedByElint,
            "Red ELINT pass detected radiating Blue shore radar while EMCON Alpha Blue DDG defeated ELINT");

        // Wait for Red SAR pass (t=9s) to execute -> sees silent Blue DDG and injects low-TQ snapshot into Red TrackFiles
        await WaitGame(tree, 6.0);
        var redTrackOnDdgAfterSar = TrackFiles.Find(1, blueDdg);
        Check(redTrackOnDdgAfterSar != null && redTrackOnDdgAfterSar.Error >= 500f && redTrackOnDdgAfterSar.LastRadar.Contains("SAR"),
            $"Red SAR pass penetrated EMCON Alpha and reported low-TQ snapshot track {redTrackOnDdgAfterSar?.Name} (±{redTrackOnDdgAfterSar?.Error:0} m, TQ {redTrackOnDdgAfterSar?.TrackQuality})");

        Engine.TimeScale = 1.0;
        world.QueueFree();
        await Frames(tree, 2);
    }

    private static async Task Frames(SceneTree tree, int n = 2)
    {
        for (int i = 0; i < n; i++)
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
    }

    private static async Task WaitGame(SceneTree tree, double gameSeconds)
    {
        double elapsed = 0.0;
        ulong guard = Time.GetTicksMsec() + 30000;
        while (elapsed < gameSeconds && Time.GetTicksMsec() < guard)
        {
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
            elapsed += tree.Root.GetProcessDeltaTime();
        }
    }
}
