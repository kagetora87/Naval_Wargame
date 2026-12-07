using System.Collections.Generic;
using System.Text;
using Godot;
using NavalWargame.Weapons.Damage.Rules;

namespace NavalWargame.Aircraft.Airbase;

/// <summary>Classification of an airbase engine instance sharing the unified <see cref="AirbaseController"/>.</summary>
public enum AirbaseKind
{
    LandAirfield,
    StobarCarrier,
    CatobarEmalsCarrier,
}

/// <summary>
/// Per-type operational configuration for an airbase or carrier flight deck:
/// spotted-slot and hangar capacity, launch weight envelope (<see cref="MaxTakeoffWeightKg"/>),
/// minimum Wind-Over-Deck (<see cref="MinWodKnots"/>), sea-state ceiling, and cycle timers.
/// Files: <c>res://aircraft/airbase/{land_airfield,stobar_carrier,emals_carrier}.tres</c> (Tuning screen, F1).
/// </summary>
[GlobalClass]
public partial class AirbaseSettings : Resource, IReadout
{
    public const string LandAirfieldPath = "res://aircraft/airbase/land_airfield.tres";
    public const string StobarCarrierPath = "res://aircraft/airbase/stobar_carrier.tres";
    public const string EmalsCarrierPath = "res://aircraft/airbase/emals_carrier.tres";

    /// <summary>Name shown on the Tuning screen (F1).</summary>
    [Export] public string DisplayName = "Airbase · Land Airfield";

    [ExportGroup("Classification & Capacity")]
    /// <summary>Airbase architecture kind (LandAirfield, StobarCarrier, or CatobarEmalsCarrier).</summary>
    [Export] public AirbaseKind Kind = AirbaseKind.LandAirfield;
    /// <summary>Simultaneous aircraft spots available on the flight deck or concrete apron.</summary>
    [Export(PropertyHint.Range, "1,24,1")] public int SpottedSlots = 12;
    /// <summary>Sheltered hangar bay capacity below deck or in island revetments.</summary>
    [Export(PropertyHint.Range, "1,96,1")] public int HangarCapacity = 36;
    /// <summary>Whether parallel taxiways allow staggered launch/recovery without carrier foul-deck lockout.</summary>
    [Export] public bool ParallelTaxiways = true;
    /// <summary>Maximum aircraft takeoff weight permitted by this runway, ski-jump, or catapult (kg). Estimate.</summary>
    [Export(PropertyHint.Range, "10000,120000,500")] public float MaxTakeoffWeightKg = 95000f;
    /// <summary>Maximum taxi distance allowed between a hangar/parking slot and its bound land runway (m). Estimate (~450 m / 1,500 ft).</summary>
    [Export(PropertyHint.Range, "100,1500,25")] public float MaxHangarToRunwayDistanceM = 450f;

    [ExportGroup("Deck Cycle & Turnaround Timers")]
    /// <summary>Base time to move one airframe from hangar to a spotted launch position before LogisticsTimeScale (s). Estimate.</summary>
    [Export(PropertyHint.Range, "5,300,5")] public float ElevatorSec = 30f;
    /// <summary>Base interval between consecutive aircraft launches before LogisticsTimeScale (s). Estimate.</summary>
    [Export(PropertyHint.Range, "5,180,5")] public float LaunchIntervalSec = 20f;
    /// <summary>Base interval for one aircraft recovery / arrester trap before LogisticsTimeScale (s). Estimate.</summary>
    [Export(PropertyHint.Range, "5,180,5")] public float RecoveryIntervalSec = 25f;
    /// <summary>Base deck-clearing delay after a carrier trap before next launch or recovery before LogisticsTimeScale (s). Estimate.</summary>
    [Export(PropertyHint.Range, "1,120,1")] public float FoulDeckClearSec = 8f;
    /// <summary>Base post-recovery turnaround time to refuel and rearm before LogisticsTimeScale (s). Estimate.</summary>
    [Export(PropertyHint.Range, "30,3600,15")] public float TurnaroundSec = 480f;

    [ExportGroup("Wind-Over-Deck & Sea State")]
    /// <summary>Minimum axial headwind Wind-Over-Deck required for carrier launch and recovery (kn; 0 on land). Estimate.</summary>
    [Export(PropertyHint.Range, "0,40,1")] public float MinWodKnots = 0f;
    /// <summary>Maximum Sea State (0-9) permitting flight operations from this airbase. Estimate.</summary>
    [Export(PropertyHint.Range, "1,9,1")] public int MaxFlightOpsSeaState = 9;

    [ExportGroup("Internal Bunker & Magazine Defaults")]
    /// <summary>Initial aviation fuel stored when operating without a bound TheaterSite (t). Estimate.</summary>
    [Export(PropertyHint.Range, "100,20000,100")] public float InitialAviationFuelTons = 4000f;
    /// <summary>Initial aviation ordnance rounds stored when operating without a bound TheaterSite. Estimate.</summary>
    [Export(PropertyHint.Range, "0,500,4")] public int InitialAviationOrdnance = 120;

    private static readonly Dictionary<string, AirbaseSettings> Cache = new();

    public static AirbaseSettings Load(string path = LandAirfieldPath)
    {
        if (string.IsNullOrEmpty(path)) path = LandAirfieldPath;
        if (Cache.TryGetValue(path, out var cached)) return cached;
        var loaded = ResourceLoader.Exists(path) ? ResourceLoader.Load<AirbaseSettings>(path) : null;
        if (loaded == null)
        {
            loaded = CreatePreset(path);
            return loaded;
        }
        Cache[path] = loaded;
        return loaded;
    }

    public static AirbaseSettings CreatePreset(string path)
    {
        if (path == StobarCarrierPath)
        {
            return new AirbaseSettings
            {
                DisplayName = "Airbase · STOBAR Carrier (Liaoning/Shandong)",
                Kind = AirbaseKind.StobarCarrier,
                SpottedSlots = 8,
                HangarCapacity = 24,
                ParallelTaxiways = false,
                MaxTakeoffWeightKg = 28000f,
                ElevatorSec = 55f,
                LaunchIntervalSec = 45f,
                RecoveryIntervalSec = 45f,
                FoulDeckClearSec = 18f,
                TurnaroundSec = 720f,
                MinWodKnots = 25f,
                MaxFlightOpsSeaState = 6,
                InitialAviationFuelTons = 3500f,
                InitialAviationOrdnance = 96,
            };
        }
        if (path == EmalsCarrierPath)
        {
            return new AirbaseSettings
            {
                DisplayName = "Airbase · EMALS/CATOBAR Carrier (Fujian/CVN)",
                Kind = AirbaseKind.CatobarEmalsCarrier,
                SpottedSlots = 12,
                HangarCapacity = 48,
                ParallelTaxiways = false,
                MaxTakeoffWeightKg = 40000f,
                ElevatorSec = 40f,
                LaunchIntervalSec = 25f,
                RecoveryIntervalSec = 35f,
                FoulDeckClearSec = 12f,
                TurnaroundSec = 540f,
                MinWodKnots = 18f,
                MaxFlightOpsSeaState = 6,
                InitialAviationFuelTons = 6000f,
                InitialAviationOrdnance = 160,
            };
        }
        return new AirbaseSettings
        {
            DisplayName = "Airbase · Land Airfield",
            Kind = AirbaseKind.LandAirfield,
            SpottedSlots = 12,
            HangarCapacity = 36,
            ParallelTaxiways = true,
            MaxTakeoffWeightKg = 95000f,
            ElevatorSec = 30f,
            LaunchIntervalSec = 20f,
            RecoveryIntervalSec = 25f,
            FoulDeckClearSec = 8f,
            TurnaroundSec = 480f,
            MinWodKnots = 0f,
            MaxFlightOpsSeaState = 9,
            InitialAviationFuelTons = 4000f,
            InitialAviationOrdnance = 120,
        };
    }

    public string Readout()
    {
        float scale = AirWingRules.EffectiveLogisticsTimeScale;
        var sb = new StringBuilder();
        sb.Append($"{Kind}: {SpottedSlots} spotted slots, {HangarCapacity} hangar capacity, ");
        sb.Append($"MTOW {MaxTakeoffWeightKg:0} kg, parallel taxiways {(ParallelTaxiways ? "YES" : "NO (carrier foul-deck lockout)")}.\n");
        if (Kind != AirbaseKind.LandAirfield)
            sb.Append($"Carrier limits: Min WOD {MinWodKnots:0} kn, max Sea State {MaxFlightOpsSeaState}.\n");
        sb.Append($"Effective timers (scale x{scale:0.##}): elevator {ElevatorSec * scale:0.#} s, ");
        sb.Append($"launch {LaunchIntervalSec * scale:0.#} s, recovery {RecoveryIntervalSec * scale:0.#} s, ");
        sb.Append($"foul clear {FoulDeckClearSec * scale:0.#} s, turnaround {TurnaroundSec * scale:0.#} s.");
        return sb.ToString();
    }
}
