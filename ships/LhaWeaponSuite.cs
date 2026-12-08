using Godot;
using NavalWargame.Sensors.Radar;
using NavalWargame.Weapons;
using NavalWargame.Weapons.Ciws;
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
    public const string RadarFitPath = "res://sensors/radar/classes/lha_radar.tres";
    public const string MobilityPath = "res://ships/mobility/lha_mobility.tres";

    public Sm6VlsLauncher EssmFwd;
    public Sm6VlsLauncher EssmAft;
    public PointDefenceLauncher RamFwd;
    public PointDefenceLauncher RamAft;
    public CiwsMount CiwsFwd;
    public CiwsMount CiwsAft;
    public NulkaLauncher Nulka;
    public ShipRadar Radar;

    public static LhaWeaponSuite Attach(Ship ship, Node world)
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

        // 5. SSDS Radar Suite (AN/SPS-48G + AN/SPQ-9B + AN/SPS-49) if not already attached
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

        return suite;
    }
}
