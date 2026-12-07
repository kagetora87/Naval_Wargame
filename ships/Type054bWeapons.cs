using Godot;
using NavalWargame.Weapons;
using NavalWargame.Weapons.Ciws;
using NavalWargame.Weapons.Gun;
using NavalWargame.Weapons.Sm6;
using NavalWargame.Weapons.Torpedo;

namespace NavalWargame.Ships;

/// <summary>
/// Ready-to-drop weapon rigging suite for the PLAN Type 054B (Jiangkai III) frigate (545 Luohe).
/// Call <see cref="Attach"/> once the Type 054B hull glTF is instantiated on a <see cref="Ship"/> to wire
/// all 7 combat systems to the exact Blender rig node names (docs/specs/type054b_design_spec.md):
///   1. H/PJ-87 100 mm/55 Naval Gun (`Gun100` -> `Gun100_Train` -> `Gun100_Elev` -> `Gun100_Muzzle`)
///   2. 32-cell H/AJK-16 VLS firing HHQ-16B (`VLS_Cell_01..32`, hinged `VLS_Lid_01..32`)
///   3. Type 1130 (H/PJ-11) 11-barrel 30 mm CIWS (`CIWS`, `CIWS_Train`, `CIWS_Elev`, `CIWS_Muzzle`, `CIWS_Radar_Elev`, `CIWS_EO_Elev`)
///   4. 24-cell HHQ-10 (FL-3000N) point-defence SAM (`HHQ10`, `HHQ10_Train`, `HHQ10_Elev`, `HHQ10_Muzzle`, stows aft 180 deg)
///   5. 2x4 YJ-83J anti-ship missile quad box launchers (`YJ83_P_Muzzle_1..4`, `YJ83_S_Muzzle_1..4`)
///   6. 2x24 Type 726-4 122 mm decoy/chaff launchers (`Decoy_P`, `Decoy_S`)
///   7. 2x3 324 mm ASW torpedo tubes firing Yu-7 (`Torpedo_P_Muzzle_1..3`, `Torpedo_S_Muzzle_1..3`)
/// </summary>
public sealed class Type054bWeaponSuite
{
    public const string Gun100SettingsPath = "res://weapons/gun/gun_100mm_settings.tres";
    public const string Hhq16SettingsPath = "res://weapons/sm6/hhq16.tres";
    public const string Ciws1130SettingsPath = "res://weapons/ciws/ciws_type1130.tres";
    public const string Hhq10SettingsPath = "res://weapons/hhq10_settings.tres";
    public const string Yj83jSettingsPath = "res://weapons/yj83j_settings.tres";
    public const string Chaff726SettingsPath = "res://weapons/chaff_type726_settings.tres";
    public const string Yu7SettingsPath = "res://weapons/torpedo/yu7_settings.tres";

    public NavalGun Gun100;
    public Sm6VlsLauncher Hhq16Vls;
    public CiwsMount Type1130Ciws;
    public PointDefenceLauncher Hhq10;
    public NsmLauncher Yj83j;
    public ChaffLauncher Type726Chaff;
    public TorpedoLauncher Yu7Torpedoes;

    public static Type054bWeaponSuite Attach(Ship ship, Node world)
    {
        var suite = new Type054bWeaponSuite();
        if (ship == null) return suite;
        world ??= ship.GetParent();

        // 1. H/PJ-87 100 mm/55 Naval Gun
        var gunSettings = ResourceLoader.Exists(Gun100SettingsPath)
            ? GD.Load<NavalGunSettings>(Gun100SettingsPath)
            : NavalGunSettings.Load();
        suite.Gun100 = new NavalGun
        {
            Name = "Gun100",
            Ship = ship,
            World = world,
            Mount = "Gun100",
            Settings = gunSettings,
        };
        ship.AddChild(suite.Gun100);

        // 2. 32-cell H/AJK-16 VLS (HHQ-16B)
        suite.Hhq16Vls = new Sm6VlsLauncher
        {
            Name = "Hhq16Vls",
            Ship = ship,
            World = world,
            CellCount = 32,
            CellPrefix = "VLS_Cell_",
            LidPrefix = "VLS_Cover_",
            SettingsPath = Hhq16SettingsPath,
            TargetMode = Sm6TargetMode.AutoAllAir,
        };
        ship.AddChild(suite.Hhq16Vls);

        // 3. Type 1130 (H/PJ-11) 11-barrel 30 mm CIWS (built-in mount on CIWS_House)
        suite.Type1130Ciws = new CiwsMount
        {
            Name = "Type1130Ciws",
            Ship = ship,
            World = world,
            MountNodeName = "CIWS",
            SettingsPath = Ciws1130SettingsPath,
            MaxTrainHalfArcDeg = 150f,
            RestBearingDeg = 0f,
        };
        ship.AddChild(suite.Type1130Ciws);

        // 4. 24-cell HHQ-10 (FL-3000N) Point-Defence SAM on hangar roof
        suite.Hhq10 = new PointDefenceLauncher
        {
            Name = "HHQ10",
            Ship = ship,
            World = world,
            Mount = "HHQ10",
            Settings = PointDefenceSettings.Load(Hhq10SettingsPath),
        };
        ship.AddChild(suite.Hhq10);

        // 5. 2x4 YJ-83J Quad-Box Anti-Ship Missiles in missile well
        var yj83Settings = ResourceLoader.Exists(Yj83jSettingsPath)
            ? GD.Load<NsmSettings>(Yj83jSettingsPath)
            : NsmSettings.Default;
        suite.Yj83j = new NsmLauncher
        {
            Name = "YJ83J",
            Ship = ship,
            World = world,
            WeaponSettings = yj83Settings,
        };
        ship.AddChild(suite.Yj83j);

        // 6. 2x24 Type 726-4 122 mm Decoy / Chaff Launchers
        var chaffSettings = ResourceLoader.Exists(Chaff726SettingsPath)
            ? GD.Load<ChaffSettings>(Chaff726SettingsPath)
            : ChaffSettings.Default;
        suite.Type726Chaff = new ChaffLauncher
        {
            Name = "Type726Chaff",
            Ship = ship,
            World = world,
            Launchers = new[] { "Decoy_S", "Decoy_P" },
            TubesPerSingleMuzzle = 24,
            Settings = chaffSettings,
        };
        ship.AddChild(suite.Type726Chaff);

        // 7. 2x3 324 mm ASW Torpedo Tubes (Yu-7)
        suite.Yu7Torpedoes = new TorpedoLauncher
        {
            Name = "Yu7Torpedoes",
            OwnerShip = ship,
            SettingsPath = Yu7SettingsPath,
            TubeCount = 6,
            TotalRounds = 6,
        };
        ship.AddChild(suite.Yu7Torpedoes);

        return suite;
    }
}
