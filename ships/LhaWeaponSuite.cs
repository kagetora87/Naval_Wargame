using System.Collections.Generic;
using Godot;
using NavalWargame.Crew;
using NavalWargame.Sensors.Radar;
using NavalWargame.Water;
using NavalWargame.Weapons;
using NavalWargame.Weapons.Ciws;
using NavalWargame.Weapons.Gun;
using NavalWargame.Weapons.Mg;
using NavalWargame.Weapons.Nulka;
using NavalWargame.Weapons.Sm6;

namespace NavalWargame.Ships;

/// <summary>
/// Full real-world self-defense &amp; sensor suite for USS America (LHA-6, Flight 0):
///   1. 2x Mk 29 8-cell ESSM Block 1 trainable box launchers (`ESSM_Fwd`, `ESSM_Aft`, 16x RIM-162 SARH via 2x Mk 95 illuminators)
///   2. 2x Mk 49 21-cell RAM point-defense launchers (`RAM_Fwd`, `RAM_Aft`, 42x RIM-116 fire-and-forget)
///   3. 2x Mk 15 Phalanx Block 1B 20 mm CIWS (`CIWS_Fwd`, `CIWS_Aft`)
///   4. 2x Mk 53 Nulka 4-tube decoy launchers (`Nulka_P_Muzzle_1..4`, `Nulka_S_Muzzle_1..4`, 8 rounds total)
///   5. SSDS Radar Suite (`lha_radar.tres`: AN/SPS-48G 3D air, AN/SPQ-9B X-band sea-skimmer, AN/SPS-49 2D air)
/// </summary>
public sealed class LhaWeaponSuite
{
    public const string EssmSettingsPath = "res://weapons/sm6/essm_blk1.tres";
    public const string Gun25mmSettingsPath = "res://weapons/gun/gun_25mm_settings.tres";
    public const string RadarFitPath = "res://sensors/radar/classes/lha_radar.tres";
    public const string MobilityPath = "res://ships/mobility/lha_mobility.tres";
    public const string HullClassPath = "res://ships/hulls/lha/lha_hull.tres";

    public Sm6VlsLauncher EssmFwd;
    public Sm6VlsLauncher EssmAft;
    public PointDefenceLauncher RamFwd;
    public PointDefenceLauncher RamAft;
    public CiwsMount CiwsFwd;
    public CiwsMount CiwsAft;
    public readonly List<NavalGun> Mk38Guns = new();
    public readonly List<MachineGun> Mgs = new();
    public ShipCrew Crew;
    public NulkaLauncher Nulka;
    public ShipRadar Radar;
    public LhaFlightDeckController FlightDeck;

    public static LhaWeaponSuite Attach(Ship ship, Node world, Ocean ocean = null)
    {
        var suite = new LhaWeaponSuite();
        if (ship == null) return suite;
        world ??= ship.GetParent();

        // 1. 2x Mk 29 8-cell ESSM Block 1 trainable box launchers (SARH guided by 2x Mk 95 illuminators)
        suite.EssmFwd = new Sm6VlsLauncher
        {
            Name = "EssmFwd",
            Ship = ship,
            World = world,
            CellCount = 8,
            CellStartIndex = 1,
            CellPrefix = "ESSM_Fwd_Muzzle_",
            TrainableMount = "ESSM_Fwd",
            SettingsPath = EssmSettingsPath,
            TargetMode = Sm6TargetMode.AutoAllAir,
        };
        ship.AddChild(suite.EssmFwd);

        suite.EssmAft = new Sm6VlsLauncher
        {
            Name = "EssmAft",
            Ship = ship,
            World = world,
            CellCount = 8,
            CellStartIndex = 1,
            CellPrefix = "ESSM_Aft_Muzzle_",
            TrainableMount = "ESSM_Aft",
            SettingsPath = EssmSettingsPath,
            TargetMode = Sm6TargetMode.AutoAllAir,
        };
        ship.AddChild(suite.EssmAft);

        // 2. 2x Mk 49 21-cell RAM point-defense launchers (fire-and-forget passive RF/IR)
        suite.RamFwd = new PointDefenceLauncher
        {
            Name = "RamFwd",
            Ship = ship,
            World = world,
            Mount = "RAM_Fwd",
        };
        ship.AddChild(suite.RamFwd);

        suite.RamAft = new PointDefenceLauncher
        {
            Name = "RamAft",
            Ship = ship,
            World = world,
            Mount = "RAM_Aft",
        };
        ship.AddChild(suite.RamAft);

        // 3. 2x Mk 15 Phalanx CIWS (Block 1B)
        suite.CiwsFwd = new CiwsMount
        {
            Name = "CiwsFwd",
            Ship = ship,
            World = world,
            MountNodeName = "CIWS_Fwd",
            RestBearingDeg = 0f,
            MaxTrainHalfArcDeg = 130f,
        };
        ship.AddChild(suite.CiwsFwd);

        suite.CiwsAft = new CiwsMount
        {
            Name = "CiwsAft",
            Ship = ship,
            World = world,
            MountNodeName = "CIWS_Aft",
            RestBearingDeg = 180f,
            MaxTrainHalfArcDeg = 130f,
        };
        ship.AddChild(suite.CiwsAft);

        // 4. 2x Mk 53 Nulka 4-tube decoy launchers (binds directly to built-in Nulka_P/S_Muzzle_1..4)
        suite.Nulka = new NulkaLauncher
        {
            Name = "Nulka",
            Ship = ship,
            World = world,
        };
        ship.AddChild(suite.Nulka);

        // 5. 3x Mk 38 Mod 2 25 mm autocannons (Mk38_Aft_C, Mk38_Aft_S, Mk38_Fwd_P)
        var mk38Settings = ResourceLoader.Exists(Gun25mmSettingsPath)
            ? GD.Load<NavalGunSettings>(Gun25mmSettingsPath)
            : NavalGunSettings.Load();
        foreach (string mk38Mount in new[] { "Mk38_Aft_C", "Mk38_Aft_S", "Mk38_Fwd_P" })
        {
            var g = new NavalGun
            {
                Name = mk38Mount,
                Ship = ship,
                World = world,
                Mount = mk38Mount,
                Settings = mk38Settings,
            };
            ship.AddChild(g);
            suite.Mk38Guns.Add(g);
        }

        // 6. 7x Twin .50 cal mounts (MG_1..7) manned by Navy ShipCrew figures on catwalks & fantail
        suite.Crew = new ShipCrew
        {
            Name = "LhaCrew",
            Ship = ship,
            Ocean = ocean ?? ship.Ocean,
            World = world,
        };
        ship.AddChild(suite.Crew);

        var mgSettings = MachineGunSettings.Load();
        var mgDefs = new (string name, float side)[]
        {
            ("MG_1", -1f), ("MG_2", 1f), ("MG_3", -1f), ("MG_4", 1f),
            ("MG_5", -1f), ("MG_6", 1f), ("MG_7", -1f),
        };
        foreach (var (mgName, side) in mgDefs)
        {
            var mg = new MachineGun
            {
                Name = mgName,
                Ship = ship,
                World = world,
                Side = side,
                BuiltInMountName = mgName,
                Settings = mgSettings,
            };
            ship.AddChild(mg);
            suite.Mgs.Add(mg);
            suite.Crew.ManGun(mg);
        }

        // 7. SSDS Radar Suite (AN/SPS-48G + AN/SPQ-9B + AN/SPS-49) if not already attached
        ShipRadar existingRadar = null;
        foreach (Node ch in ship.GetChildren())
            if (ch is ShipRadar sr) { existingRadar = sr; break; }
        if (existingRadar == null && ResourceLoader.Exists(RadarFitPath))
        {
            var fit = ResourceLoader.Load<RadarFit>(RadarFitPath);
            if (fit != null)
            {
                suite.Radar = new ShipRadar
                {
                    Name = "Radar",
                    Ship = ship,
                    Fit = fit,
                };
                ship.AddChild(suite.Radar);
            }
        }
        else
        {
            suite.Radar = existingRadar;
        }

        // 8. Flight Deck Coordinator: embarks 2x MV-22B + 2x MH-60R, handles 2-ship launch queue, F-35B STOVL hook & elevator repair cycle
        suite.FlightDeck = new LhaFlightDeckController
        {
            Name = "LhaFlightDeck",
            Ship = ship,
            World = world,
        };
        ship.AddChild(suite.FlightDeck);

        // 9. Runtime radar geometry fixes (no Blender re-bake required):
        //    - SPS48_Rot: flip tilt +30 deg around X so the planar array leans BACK 15 deg looking skyward
        //    - SPQ9B_Rot: replace flat slab mesh with authentic cylindrical domed AN/SPQ-9B radome drum
        ApplyRadarGeometryFixes(ship);

        return suite;
    }

    private static StandardMaterial3D _spqRadomeMat, _spqPedestalMat, _spqBandMat;

    private static void ApplyRadarGeometryFixes(Ship ship)
    {
        if (DisplayServer.GetName() == "headless") return;
        var model = ship?.Rig?.Model as Node3D;
        if (model == null) return;

        // 1. AN/SPS-48G: re-host its mesh under a centered +30 deg X-pitch pivot so -15 deg forward tilt becomes +15 deg skyward tilt
        if (model.FindChild("SPS48_Rot", true, false) is MeshInstance3D sps48
            && sps48.Mesh != null
            && sps48.FindChild("SPS48_TiltFix", false, false) == null)
        {
            var pivot = new Node3D
            {
                Name = "SPS48_TiltFix",
                Position = new Vector3(0f, 3.4f, 0f),
                Rotation = new Vector3(Mathf.DegToRad(30f), 0f, 0f),
            };
            var fixedMesh = new MeshInstance3D
            {
                Name = "SPS48_ArrayMesh",
                Mesh = sps48.Mesh,
                Position = new Vector3(0f, -3.4f, 0f),
            };
            for (int s = 0; s < sps48.GetSurfaceOverrideMaterialCount(); s++)
                fixedMesh.SetSurfaceOverrideMaterial(s, sps48.GetSurfaceOverrideMaterial(s));
            pivot.AddChild(fixedMesh);
            sps48.Mesh = null;
            sps48.AddChild(pivot);
        }

        // 2. AN/SPQ-9B: replace thin slab with cylindrical domed radome drum (2.1 m dia x 1.35 m drum + dome cap)
        if (model.FindChild("SPQ9B_Rot", true, false) is MeshInstance3D spq9b
            && spq9b.FindChild("SPQ9B_RadomeDrum", false, false) == null)
        {
            _spqRadomeMat ??= new StandardMaterial3D { AlbedoColor = new Color(0.86f, 0.87f, 0.88f), Roughness = 0.42f, Metallic = 0.05f };
            _spqPedestalMat ??= new StandardMaterial3D { AlbedoColor = new Color(0.46f, 0.49f, 0.52f), Roughness = 0.65f, Metallic = 0.25f };
            _spqBandMat ??= new StandardMaterial3D { AlbedoColor = new Color(0.28f, 0.30f, 0.33f), Roughness = 0.55f, Metallic = 0.20f };

            spq9b.Mesh = null;

            var pedestal = new MeshInstance3D
            {
                Name = "SPQ9B_Pedestal",
                Mesh = new CylinderMesh { TopRadius = 0.48f, BottomRadius = 0.58f, Height = 0.62f, RadialSegments = 16 },
                MaterialOverride = _spqPedestalMat,
                Position = new Vector3(0f, 0.31f, 0f),
            };
            var drum = new MeshInstance3D
            {
                Name = "SPQ9B_RadomeDrum",
                Mesh = new CylinderMesh { TopRadius = 1.05f, BottomRadius = 1.05f, Height = 1.25f, RadialSegments = 24 },
                MaterialOverride = _spqRadomeMat,
                Position = new Vector3(0f, 1.22f, 0f),
            };
            var dome = new MeshInstance3D
            {
                Name = "SPQ9B_RadomeCap",
                Mesh = new SphereMesh { Radius = 1.05f, Height = 0.72f, RadialSegments = 24, Rings = 10 },
                MaterialOverride = _spqRadomeMat,
                Position = new Vector3(0f, 1.84f, 0f),
            };
            var band = new MeshInstance3D
            {
                Name = "SPQ9B_Band",
                Mesh = new CylinderMesh { TopRadius = 1.065f, BottomRadius = 1.065f, Height = 0.14f, RadialSegments = 24 },
                MaterialOverride = _spqBandMat,
                Position = new Vector3(0f, 0.65f, 0f),
            };
            spq9b.AddChild(pedestal);
            spq9b.AddChild(drum);
            spq9b.AddChild(dome);
            spq9b.AddChild(band);
        }
    }
}
