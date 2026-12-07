using System.Collections.Generic;
using System.Text;
using Godot;
using NavalWargame.Aircraft.Airbase;
using NavalWargame.Weapons.Damage.Rules;

namespace NavalWargame.Aircraft.Loadouts;

/// <summary>Tactical mission role configured by an <see cref="AircraftLoadout"/>.</summary>
public enum AirMissionRole
{
    Barcap,
    MaritimeStrike,
    SeadEw,
    Tanker,
    AewCec,
    AswMaritime,
}

/// <summary>
/// Modular aircraft mission loadout resource configuring pylon weapons, external drop tanks,
/// EW pod / AEW radar overrides, fuel endurance &amp; afterburner burn parameters, and total takeoff
/// weight validated against <see cref="AirbaseSettings.MaxTakeoffWeightKg"/>.
/// Files: <c>res://aircraft/loadouts/*.tres</c> (live-editable on the F1 Tuning screen).
/// </summary>
[GlobalClass]
public partial class AircraftLoadout : Resource, IReadout
{
    public const string J11BarcapPath = "res://aircraft/loadouts/j11_barcap.tres";
    public const string Jh7MaritimeStrikePath = "res://aircraft/loadouts/jh7_maritime_strike.tres";
    public const string H6kYj12StrikePath = "res://aircraft/loadouts/h6k_yj12_strike.tres";
    public const string P8AswMaritimePath = "res://aircraft/loadouts/p8_asw_maritime.tres";
    public const string SeadEwEscortPath = "res://aircraft/loadouts/sead_ew_escort.tres";
    public const string TankerBuddyPath = "res://aircraft/loadouts/tanker_buddy.tres";
    public const string AewCecRelayPath = "res://aircraft/loadouts/aew_cec_relay.tres";

    public static readonly string[] AllPresetPaths =
    {
        J11BarcapPath,
        Jh7MaritimeStrikePath,
        H6kYj12StrikePath,
        P8AswMaritimePath,
        SeadEwEscortPath,
        TankerBuddyPath,
        AewCecRelayPath,
    };

    /// <summary>Name shown on the Tuning screen (F1).</summary>
    [Export] public string DisplayName = "Loadout · J-11B BARCAP";

    [ExportGroup("Identity & Role")]
    /// <summary>Primary mission role for this loadout (BARCAP, MaritimeStrike, SeadEw, Tanker, AewCec, AswMaritime).</summary>
    [Export] public AirMissionRole Role = AirMissionRole.Barcap;
    /// <summary>Airframe class label (e.g., J-11B, JH-7A, H-6K, P-8A, MQ-25, KJ-600).</summary>
    [Export] public string AircraftType = "J-11B";
    /// <summary>Visual airframe glTF model path.</summary>
    [Export(PropertyHint.File, "*.gltf,*.glb")] public string ModelPath = "res://assets/aircraft/j11/j11.gltf";
    /// <summary>Base flight settings resource for this airframe.</summary>
    [Export(PropertyHint.File, "*.tres")] public string AircraftSettingsPath = AircraftSettings.P8Path;

    [ExportGroup("Weights & Fuel")]
    /// <summary>Empty airframe mass without fuel or stores (kg). Estimate.</summary>
    [Export(PropertyHint.Range, "2000,90000,100")] public float EmptyWeightKg = 16380f;
    /// <summary>Internal fuel capacity loaded at takeoff (kg). Estimate.</summary>
    [Export(PropertyHint.Range, "500,50000,100")] public float InternalFuelKg = 7200f;
    /// <summary>External fuel carried inside detachable drop tanks (kg). Estimate.</summary>
    [Export(PropertyHint.Range, "0,15000,100")] public float ExternalFuelKg = 0f;
    /// <summary>Empty structural weight of carried external drop tanks shed upon jettison (kg). Estimate.</summary>
    [Export(PropertyHint.Range, "0,2000,25")] public float DropTankDryKg = 0f;
    /// <summary>Extra fuel burn fraction (0-1) caused by external drop-tank drag until jettisoned. Estimate (0.10 = +10%).</summary>
    [Export(PropertyHint.Range, "0,0.5,0.01")] public float DropTankDragFactor = 0.10f;
    /// <summary>Total pylon and bay ordnance mass (kg). Estimate.</summary>
    [Export(PropertyHint.Range, "0,20000,50")] public float OrdnanceKg = 1600f;
    /// <summary>Dedicated aerial refueling offload fuel carried by Tanker loadouts (kg). Estimate.</summary>
    [Export(PropertyHint.Range, "0,40000,250")] public float OffloadFuelKg = 0f;

    [ExportGroup("Propulsion & Endurance")]
    /// <summary>Clean economical cruise fuel burn rate (kg/min). Estimate.</summary>
    [Export(PropertyHint.Range, "5,300,1")] public float CruiseBurnKgPerMin = 55f;
    /// <summary>Afterburner / combat-dash fuel burn multiplier relative to cruise burn (x). Estimate (4.2x).</summary>
    [Export(PropertyHint.Range, "1,8,0.1")] public float AfterburnerMultiplier = 4.2f;
    /// <summary>Economical transit and patrol airspeed (kn). Estimate.</summary>
    [Export(PropertyHint.Range, "150,700,5")] public float TransitSpeedKn = 450f;
    /// <summary>Afterburner or maximum combat dash airspeed (kn). Estimate.</summary>
    [Export(PropertyHint.Range, "200,1400,10")] public float DashSpeedKn = 900f;
    /// <summary>Landing and holding reserve fuel margin added to Bingo calculation (0-1). Estimate (0.15 = 15%).</summary>
    [Export(PropertyHint.Range, "0.05,0.4,0.01")] public float ReserveFuelMargin = 0.15f;
    /// <summary>Minimum land runway length required to launch and recover this aircraft (m). Estimate.</summary>
    [Export(PropertyHint.Range, "200,3000,25")] public float MinRunwayLengthM = 700f;
    /// <summary>True for heavy bombers / large maritime patrol aircraft parked in orderly rows on outdoor tarmac instead of fighter hangars.</summary>
    [Export] public bool ParksOnOutdoorTarmac = false;

    [ExportGroup("Pylons, Drop Tanks & Mission Pods")]
    /// <summary>Short label for carried pylon ordnance (e.g., PL-15/PL-10, YJ-83, YJ-12, AGM-84D).</summary>
    [Export] public string PylonWeaponName = "PL-15 / PL-10";
    /// <summary>Pylon weapon 3D model path (glTF).</summary>
    [Export(PropertyHint.File, "*.gltf,*.glb")] public string PylonWeaponModelPath = "res://assets/weapons/pl15/pl15.gltf";
    /// <summary>Number of pylon weapon rounds carried on this loadout.</summary>
    [Export(PropertyHint.Range, "0,12,1")] public int PylonWeaponCount = 6;
    /// <summary>Detachable external drop tank 3D model path (glTF, empty if none).</summary>
    [Export(PropertyHint.File, "*.gltf,*.glb")] public string DropTankModelPath = "";
    /// <summary>True when equipped with a standoff electronic-warfare jamming pod (SEAD/EW escort).</summary>
    [Export] public bool HasEwPod = false;
    /// <summary>Optional elevated AEW radar settings override file (empty = use airframe default radar).</summary>
    [Export(PropertyHint.File, "*.tres")] public string AewRadarOverridePath = "";

    /// <summary>Weight of external fuel, drop tanks, ordnance, and tanker offload payload (kg).</summary>
    public float LoadoutWeightKg => Mathf.Max(0f, ExternalFuelKg + DropTankDryKg + OrdnanceKg + OffloadFuelKg);

    /// <summary>Total takeoff weight validated against <see cref="AirbaseSettings.MaxTakeoffWeightKg"/> (kg).</summary>
    public float TotalTakeoffWeightKg => Mathf.Max(0f, EmptyWeightKg + InternalFuelKg + LoadoutWeightKg);

    public float ComputeTakeoffWeightKg(float internalFuelKg, bool withExternalTanks = true)
    {
        float ext = withExternalTanks ? (ExternalFuelKg + DropTankDryKg) : 0f;
        return Mathf.Max(0f, EmptyWeightKg + Mathf.Max(0f, internalFuelKg) + ext + OrdnanceKg + OffloadFuelKg);
    }

    /// <summary>Maximum internal fuel (kg) that keeps this loadout within <paramref name="airbase"/> MTOW.</summary>
    public float MaxInternalFuelFor(AirbaseSettings airbase, bool withExternalTanks = true)
    {
        if (airbase == null) return InternalFuelKg;
        float fixedMass = EmptyWeightKg + OrdnanceKg + OffloadFuelKg + (withExternalTanks ? ExternalFuelKg + DropTankDryKg : 0f);
        return Mathf.Clamp(airbase.MaxTakeoffWeightKg - fixedMass, 0f, InternalFuelKg);
    }

    private static readonly Dictionary<string, AircraftLoadout> Cache = new();

    public static AircraftLoadout Load(string path)
    {
        if (string.IsNullOrEmpty(path)) return null;
        if (Cache.TryGetValue(path, out var cached)) return cached;
        var loaded = ResourceLoader.Exists(path) ? ResourceLoader.Load<AircraftLoadout>(path) : null;
        if (loaded == null) return CreatePreset(path);
        Cache[path] = loaded;
        return loaded;
    }

    public static AircraftLoadout CreatePreset(string path) => path switch
    {
        Jh7MaritimeStrikePath => new AircraftLoadout
        {
            DisplayName = "Loadout · JH-7A Maritime Strike",
            Role = AirMissionRole.MaritimeStrike,
            AircraftType = "JH-7A",
            ModelPath = "res://assets/aircraft/jh7/jh7.gltf",
            AircraftSettingsPath = AircraftSettings.P8Path,
            EmptyWeightKg = 14500f,
            InternalFuelKg = 6800f,
            ExternalFuelKg = 3300f,
            DropTankDryKg = 400f,
            DropTankDragFactor = 0.12f,
            OrdnanceKg = 3400f,
            OffloadFuelKg = 0f,
            CruiseBurnKgPerMin = 58f,
            AfterburnerMultiplier = 4.2f,
            TransitSpeedKn = 440f,
            DashSpeedKn = 760f,
            ReserveFuelMargin = 0.15f,
            MinRunwayLengthM = 750f,
            ParksOnOutdoorTarmac = false,
            PylonWeaponName = "4x YJ-83 + 1400L Drop Tank",
            PylonWeaponModelPath = "res://assets/weapons/yj83/yj83.gltf",
            PylonWeaponCount = 4,
            DropTankModelPath = "res://assets/weapons/jh7_tank/jh7_tank.gltf",
            HasEwPod = false,
            AewRadarOverridePath = "",
        },
        H6kYj12StrikePath => new AircraftLoadout
        {
            DisplayName = "Loadout · H-6K YJ-12 Heavy Strike",
            Role = AirMissionRole.MaritimeStrike,
            AircraftType = "H-6K",
            ModelPath = "res://assets/aircraft/h6/h6.gltf",
            AircraftSettingsPath = AircraftSettings.P8Path,
            EmptyWeightKg = 37200f,
            InternalFuelKg = 34000f,
            ExternalFuelKg = 0f,
            DropTankDryKg = 0f,
            DropTankDragFactor = 0.0f,
            OrdnanceKg = 7800f,
            OffloadFuelKg = 0f,
            CruiseBurnKgPerMin = 125f,
            AfterburnerMultiplier = 2.0f,
            TransitSpeedKn = 420f,
            DashSpeedKn = 510f,
            ReserveFuelMargin = 0.15f,
            MinRunwayLengthM = 900f,
            ParksOnOutdoorTarmac = true,
            PylonWeaponName = "6x YJ-12 Supersonic AShM",
            PylonWeaponModelPath = "res://assets/weapons/yj12/yj12.gltf",
            PylonWeaponCount = 6,
            DropTankModelPath = "",
            HasEwPod = false,
            AewRadarOverridePath = "",
        },
        P8AswMaritimePath => new AircraftLoadout
        {
            DisplayName = "Loadout · P-8A ASW & Maritime Patrol",
            Role = AirMissionRole.AswMaritime,
            AircraftType = "P-8A",
            ModelPath = "res://assets/aircraft/p8/p8.gltf",
            AircraftSettingsPath = AircraftSettings.P8Path,
            EmptyWeightKg = 62730f,
            InternalFuelKg = 20000f,
            ExternalFuelKg = 0f,
            DropTankDryKg = 0f,
            DropTankDragFactor = 0.0f,
            OrdnanceKg = 2270f,
            OffloadFuelKg = 0f,
            CruiseBurnKgPerMin = 48f,
            AfterburnerMultiplier = 1.6f,
            TransitSpeedKn = 370f,
            DashSpeedKn = 450f,
            ReserveFuelMargin = 0.15f,
            MinRunwayLengthM = 900f,
            ParksOnOutdoorTarmac = true,
            PylonWeaponName = "4x AGM-84D Harpoon + 60 Sonobuoys",
            PylonWeaponModelPath = "res://assets/weapons/harpoon/harpoon.gltf",
            PylonWeaponCount = 4,
            DropTankModelPath = "",
            HasEwPod = false,
            AewRadarOverridePath = "",
        },
        SeadEwEscortPath => new AircraftLoadout
        {
            DisplayName = "Loadout · Standoff SEAD / EW Escort",
            Role = AirMissionRole.SeadEw,
            AircraftType = "J-16D/EA-18G",
            ModelPath = "res://assets/aircraft/j11/j11.gltf",
            AircraftSettingsPath = AircraftSettings.P8Path,
            EmptyWeightKg = 16500f,
            InternalFuelKg = 7600f,
            ExternalFuelKg = 1800f,
            DropTankDryKg = 300f,
            DropTankDragFactor = 0.10f,
            OrdnanceKg = 1800f,
            OffloadFuelKg = 0f,
            CruiseBurnKgPerMin = 56f,
            AfterburnerMultiplier = 4.2f,
            TransitSpeedKn = 430f,
            DashSpeedKn = 820f,
            ReserveFuelMargin = 0.15f,
            MinRunwayLengthM = 700f,
            ParksOnOutdoorTarmac = false,
            PylonWeaponName = "EW Jamming Pods + 2x Self-Def AAM",
            PylonWeaponModelPath = "res://assets/weapons/pl12/pl12.gltf",
            PylonWeaponCount = 2,
            DropTankModelPath = "res://assets/weapons/jh7_tank/jh7_tank.gltf",
            HasEwPod = true,
            AewRadarOverridePath = "",
        },
        TankerBuddyPath => new AircraftLoadout
        {
            DisplayName = "Loadout · Carrier AAR Buddy Tanker",
            Role = AirMissionRole.Tanker,
            AircraftType = "MQ-25 / Buddy",
            ModelPath = "res://assets/aircraft/mv22/mv22.gltf",
            AircraftSettingsPath = AircraftSettings.P8Path,
            EmptyWeightKg = 15000f,
            InternalFuelKg = 5500f,
            ExternalFuelKg = 0f,
            DropTankDryKg = 0f,
            DropTankDragFactor = 0.0f,
            OrdnanceKg = 0f,
            OffloadFuelKg = 7000f,
            CruiseBurnKgPerMin = 32f,
            AfterburnerMultiplier = 1.5f,
            TransitSpeedKn = 340f,
            DashSpeedKn = 410f,
            ReserveFuelMargin = 0.15f,
            MinRunwayLengthM = 600f,
            ParksOnOutdoorTarmac = false,
            PylonWeaponName = "Aerial Refueling Drogue Pod",
            PylonWeaponModelPath = "",
            PylonWeaponCount = 0,
            DropTankModelPath = "",
            HasEwPod = false,
            AewRadarOverridePath = "",
        },
        AewCecRelayPath => new AircraftLoadout
        {
            DisplayName = "Loadout · Fixed-Wing AEW / CEC Hub",
            Role = AirMissionRole.AewCec,
            AircraftType = "KJ-600 / E-2D",
            ModelPath = "res://assets/aircraft/mv22/mv22.gltf",
            AircraftSettingsPath = AircraftSettings.P8Path,
            EmptyWeightKg = 20500f,
            InternalFuelKg = 8000f,
            ExternalFuelKg = 0f,
            DropTankDryKg = 0f,
            DropTankDragFactor = 0.0f,
            OrdnanceKg = 1500f,
            OffloadFuelKg = 0f,
            CruiseBurnKgPerMin = 38f,
            AfterburnerMultiplier = 1.4f,
            TransitSpeedKn = 300f,
            DashSpeedKn = 350f,
            ReserveFuelMargin = 0.15f,
            MinRunwayLengthM = 600f,
            ParksOnOutdoorTarmac = false,
            PylonWeaponName = "AEW Rotodome & CEC Relay",
            PylonWeaponModelPath = "",
            PylonWeaponCount = 0,
            DropTankModelPath = "",
            HasEwPod = false,
            AewRadarOverridePath = "res://sensors/radar/sets/apy10.tres",
        },
        _ => new AircraftLoadout
        {
            DisplayName = "Loadout · J-11B BARCAP",
            Role = AirMissionRole.Barcap,
            AircraftType = "J-11B",
            ModelPath = "res://assets/aircraft/j11/j11.gltf",
            AircraftSettingsPath = AircraftSettings.P8Path,
            EmptyWeightKg = 16380f,
            InternalFuelKg = 7200f,
            ExternalFuelKg = 0f,
            DropTankDryKg = 0f,
            DropTankDragFactor = 0.10f,
            OrdnanceKg = 1600f,
            OffloadFuelKg = 0f,
            CruiseBurnKgPerMin = 55f,
            AfterburnerMultiplier = 4.2f,
            TransitSpeedKn = 450f,
            DashSpeedKn = 900f,
            ReserveFuelMargin = 0.15f,
            MinRunwayLengthM = 700f,
            ParksOnOutdoorTarmac = false,
            PylonWeaponName = "4x PL-15 + 2x PL-10",
            PylonWeaponModelPath = "res://assets/weapons/pl15/pl15.gltf",
            PylonWeaponCount = 6,
            DropTankModelPath = "",
            HasEwPod = false,
            AewRadarOverridePath = "",
        },
    };

    public string Readout()
    {
        float totalFuel = InternalFuelKg + ExternalFuelKg;
        float cruiseHrs = totalFuel / Mathf.Max(CruiseBurnKgPerMin * 60f, 1f);
        float dashBurn = CruiseBurnKgPerMin * AfterburnerMultiplier;
        var sb = new StringBuilder();
        sb.Append($"{AircraftType} [{Role}]: MTOW {TotalTakeoffWeightKg:0} kg (empty {EmptyWeightKg:0} + int {InternalFuelKg:0} + loadout {LoadoutWeightKg:0} kg).\n");
        sb.Append($"Fuel {totalFuel:0} kg ({InternalFuelKg:0} int / {ExternalFuelKg:0} ext) · ");
        sb.Append($"Cruise {TransitSpeedKn:0} kn @ {CruiseBurnKgPerMin:0.#} kg/min (~{cruiseHrs:0.0} h) · ");
        sb.Append($"Dash {DashSpeedKn:0} kn @ {dashBurn:0.#} kg/min (x{AfterburnerMultiplier:0.#}).\n");
        sb.Append($"Clearance: STOBAR(28t) {(TotalTakeoffWeightKg <= 28000f ? "OK" : "OVERWEIGHT")} · ");
        sb.Append($"EMALS(40t) {(TotalTakeoffWeightKg <= 40000f ? "OK" : "OVERWEIGHT")} · ");
        sb.Append($"Land(95t) {(TotalTakeoffWeightKg <= 95000f ? "OK" : "OVERWEIGHT")} · ");
        sb.Append($"Min Runway {MinRunwayLengthM:0} m ({(ParksOnOutdoorTarmac ? "Outdoor Tarmac" : "Hangar")}).");
        if (OffloadFuelKg > 0f) sb.Append($" AAR Offload: {OffloadFuelKg:0} kg.");
        if (HasEwPod) sb.Append(" Standoff EW Pod fitted.");
        return sb.ToString();
    }
}
