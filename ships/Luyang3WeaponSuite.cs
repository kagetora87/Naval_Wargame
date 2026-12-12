using System.Collections.Generic;
using Godot;
using NavalWargame.Aircraft;
using NavalWargame.Sensors.Radar;
using NavalWargame.Weapons;
using NavalWargame.Weapons.Ciws;
using NavalWargame.Weapons.Gun;
using NavalWargame.Weapons.Sm6;

namespace NavalWargame.Ships;

/// <summary>
/// Full real-world combat, sensor, and aviation suite for the PLAN Type 052D Luyang III-class guided-missile destroyer:
///   1. H/PJ-38 130 mm/70 naval gun (`Gun`)
///   2. Forward 32-cell Universal VLS (`VLS_F_Cell_01..32`, hinged `VLS_F_Lid_01..32`): 32x HHQ-9B Area Air Defense SAM
///   3. Aft 32-cell Universal VLS (`VLS_A_Cell_01..32`, hinged `VLS_A_Lid_01..32`): 16x YJ-18A ASCM + 16x HHQ-16B SARH SAM
///   4. Type 1130 (H/PJ-11) 11-barrel 30 mm CIWS (`CIWS_Fwd`)
///   5. 24-cell HHQ-10 (FL-3000N) point-defence SAM (`HHQ10`)
///   6. 4x24 Type 726-4 122 mm decoy/chaff launchers (`Decoy_1..4`)
///   7. Type 346A S-band AESA + Type 364 X-band Horizon Search (`luyang3_radar.tres`) + 4x ICWI illuminators
///   8. Single embarked helicopter (`Hangar_Spot_1` at (0, 5.6, 47.5) -> `Spot_1` at (0, 5.6, 68.3))
/// </summary>
public sealed class Luyang3WeaponSuite
{
    public const string ModelPath = "res://assets/ships/luyang3/luyang3.gltf";
    public const string HullClassPath = "res://ships/hulls/luyang3/luyang3_hull.tres";
    public const string MobilityPath = "res://ships/mobility/luyang3_mobility.tres";
    public const string RadarFitPath = "res://sensors/radar/classes/luyang3_radar.tres";
    public const string Gun130SettingsPath = "res://weapons/gun/gun_130mm_settings.tres";
    public const string Hhq9bSettingsPath = "res://weapons/sm6/hhq9b.tres";
    public const string Hhq16SettingsPath = "res://weapons/sm6/hhq16.tres";
    public const string Yj18aSettingsPath = "res://weapons/yj18a_settings.tres";
    public const string Ciws1130SettingsPath = "res://weapons/ciws/ciws_type1130.tres";
    public const string Hhq10SettingsPath = "res://weapons/hhq10_settings.tres";
    public const string Chaff726SettingsPath = "res://weapons/chaff_type726_settings.tres";

    public NavalGun Gun130;
    public Sm6VlsLauncher Hhq9bVls;
    public Sm6VlsLauncher Hhq16Vls;
    public NsmLauncher Yj18aVls;
    public CiwsMount Type1130Ciws;
    public PointDefenceLauncher Hhq10;
    public ChaffLauncher Type726Chaff;
    public ShipRadar Radar;
    public readonly List<Helicopter> Helos = new();

    public static Luyang3WeaponSuite Attach(Ship ship, Node world, bool embarkHelos = true)
    {
        var suite = new Luyang3WeaponSuite();
        if (ship == null) return suite;
        world ??= ship.GetParent();

        // 1. H/PJ-38 130 mm/70 Naval Gun
        var gunSettings = ResourceLoader.Exists(Gun130SettingsPath)
            ? GD.Load<NavalGunSettings>(Gun130SettingsPath)
            : NavalGunSettings.Load();
        suite.Gun130 = new NavalGun
        {
            Name = "Gun130",
            Ship = ship,
            World = world,
            Mount = "Gun",
            Settings = gunSettings,
        };
        ship.AddChild(suite.Gun130);

        // 2. Forward 32-cell Universal VLS: 32x HHQ-9B Area Air Defense SAM
        suite.Hhq9bVls = new Sm6VlsLauncher
        {
            Name = "Hhq9bVls",
            Ship = ship,
            World = world,
            CellStartIndex = 1,
            CellCount = 32,
            CellPrefix = "VLS_F_Cell_",
            LidPrefix = "VLS_F_Lid_",
            SettingsPath = Hhq9bSettingsPath,
            TargetMode = Sm6TargetMode.AutoAllAir,
        };
        ship.AddChild(suite.Hhq9bVls);

        // 3a. Aft Universal VLS Cells 01..16: 16x YJ-18A Anti-Ship Cruise Missiles
        var yj18Settings = ResourceLoader.Exists(Yj18aSettingsPath)
            ? GD.Load<NsmSettings>(Yj18aSettingsPath)
            : NsmSettings.Default;
        suite.Yj18aVls = new NsmLauncher
        {
            Name = "Yj18aVls",
            Ship = ship,
            World = world,
            WeaponSettings = yj18Settings,
            VlsCellPrefix = "VLS_A_Cell_",
            VlsCellCount = 16,
        };
        ship.AddChild(suite.Yj18aVls);

        // 3b. Aft Universal VLS Cells 17..32: 16x HHQ-16B SARH Medium-Range SAM
        suite.Hhq16Vls = new Sm6VlsLauncher
        {
            Name = "Hhq16Vls",
            Ship = ship,
            World = world,
            CellStartIndex = 17,
            CellCount = 16,
            CellPrefix = "VLS_A_Cell_",
            LidPrefix = "VLS_A_Lid_",
            SettingsPath = Hhq16SettingsPath,
            TargetMode = Sm6TargetMode.AutoAllAir,
        };
        ship.AddChild(suite.Hhq16Vls);

        // 4. Type 1130 (H/PJ-11) 11-barrel 30 mm CIWS forward of bridge
        suite.Type1130Ciws = new CiwsMount
        {
            Name = "Type1130Ciws",
            Ship = ship,
            World = world,
            MountNodeName = "CIWS_Fwd",
            SettingsPath = Ciws1130SettingsPath,
            MaxTrainHalfArcDeg = 140f,
            RestBearingDeg = 0f,
        };
        ship.AddChild(suite.Type1130Ciws);

        // 5. 24-cell HHQ-10 (FL-3000N) Point-Defence SAM on hangar roof
        suite.Hhq10 = new PointDefenceLauncher
        {
            Name = "HHQ10",
            Ship = ship,
            World = world,
            Mount = "HHQ10",
            Settings = PointDefenceSettings.Load(Hhq10SettingsPath),
        };
        ship.AddChild(suite.Hhq10);

        // 6. 4x24 Type 726-4 122 mm Decoy / Chaff Launchers
        var chaffSettings = ResourceLoader.Exists(Chaff726SettingsPath)
            ? GD.Load<ChaffSettings>(Chaff726SettingsPath)
            : ChaffSettings.Default;
        suite.Type726Chaff = new ChaffLauncher
        {
            Name = "Type726Chaff",
            Ship = ship,
            World = world,
            Launchers = new[] { "Decoy_1", "Decoy_2", "Decoy_3", "Decoy_4" },
            Settings = chaffSettings,
        };
        ship.AddChild(suite.Type726Chaff);

        // 7. Type 346A AESA + Type 364 Horizon Search Radar Suite if not already attached
        ShipRadar existingRadar = null;
        foreach (Node ch in ship.GetChildren())
            if (ch is ShipRadar sr) { existingRadar = sr; break; }
        if (existingRadar == null && ResourceLoader.Exists(RadarFitPath))
        {
            var fit = ResourceLoader.Load<RadarFit>(RadarFitPath);
            if (fit != null)
            {
                suite.Radar = new ShipRadar { Name = "Radar", Ship = ship, Fit = fit };
                ship.AddChild(suite.Radar);
            }
        }
        else
        {
            suite.Radar = existingRadar;
        }

        // 8. Single embarked helicopter (centerline Hangar_Spot_1 -> Spot_1)
        if (embarkHelos && world != null)
        {
            var helo = new Helicopter
            {
                Name = $"Z-20F ({ship.Name})",
                HostShip = ship,
                World = world,
                Side = ship.Side,
                HangarBay = 0,
            };
            ship.EmbarkedHelos.Add(helo);
            world.AddChild(helo);
            suite.Helos.Add(helo);
        }

        return suite;
    }
}
