using Godot;

namespace NavalWargame.Aircraft.Airbase;

/// <summary>Lifecycle state of a single airframe tracked by an <see cref="AirbaseController"/>.</summary>
public enum AirframeState
{
    InHangar,
    Elevating,
    SpottedReady,
    Launching,
    Airborne,
    Recovering,
    TurningAround,
    Lost,
}

/// <summary>
/// One aircraft entry in an airbase or carrier squadron roster.
/// Tracks airframe identity, takeoff weight breakdown (<see cref="TotalTakeoffWeightKg"/>),
/// turnaround logistics costs, live spawned <see cref="Aircraft"/> node, and <see cref="AirframeState"/>.
/// </summary>
public sealed class SquadronEntry
{
    public string Id { get; set; } = "";
    public string Callsign { get; set; } = "";
    public string SquadronName { get; set; } = "";
    public string AircraftType { get; set; } = "J-11B";
    public string RoleTag { get; set; } = "CAP";

    /// <summary>Optional modular mission loadout path (<c>res://aircraft/loadouts/*.tres</c>).</summary>
    public string LoadoutPath { get; set; } = "";
    /// <summary>Optional direct loadout reference (overrides <see cref="LoadoutPath"/>).</summary>
    public Loadouts.AircraftLoadout Loadout { get; set; }
    /// <summary>Whether external drop tanks defined by the loadout are mounted for this sortie.</summary>
    public bool WithExternalTanks { get; set; } = true;
    /// <summary>Settings resource passed to <see cref="Aircraft"/> when launched.</summary>
    public string SettingsPath { get; set; } = AircraftSettings.P8Path;
    /// <summary>Optional visual model override (e.g., <c>res://assets/aircraft/j11/j11.gltf</c>).</summary>
    public string ModelPathOverride { get; set; } = "";

    /// <summary>Empty airframe mass (kg).</summary>
    public float EmptyWeightKg { get; set; } = 16380f;
    /// <summary>Internal fuel loaded for takeoff (kg).</summary>
    public float InternalFuelKg { get; set; } = 7200f;
    /// <summary>External drop-tank weight (kg).</summary>
    public float DropTanksKg { get; set; } = 0f;
    /// <summary>Carried pylon/bay ordnance mass (kg).</summary>
    public float OrdnanceKg { get; set; } = 1600f;

    /// <summary>Locked Decision #2 takeoff weight sum (kg).</summary>
    public float TotalTakeoffWeightKg => Mathf.Max(0f, EmptyWeightKg + InternalFuelKg + DropTanksKg + OrdnanceKg);

    /// <summary>Minimum land runway length required for takeoff and recovery (m).</summary>
    public float MinRunwayLengthM { get; set; } = 700f;
    /// <summary>True when this airframe parks outdoors on the tarmac in orderly rows instead of inside fighter hangars (e.g., H-6 bombers).</summary>
    public bool ParksOnOutdoorTarmac { get; set; } = false;
    /// <summary>True for heavy bomber / maritime patrol airframes using standard wide traffic patterns instead of fighter overhead breaks.</summary>
    public bool IsHeavyAirframe => ParksOnOutdoorTarmac
        || AircraftType.Contains("H-6", System.StringComparison.OrdinalIgnoreCase)
        || AircraftType.Contains("P-8", System.StringComparison.OrdinalIgnoreCase);

    /// <summary>Aviation fuel drawn from host airbase/carrier during post-flight turnaround (t). Negative uses <see cref="AirWingRules.TurnaroundFuelTonsPerSortie"/>.</summary>
    public float SortieFuelTons { get; set; } = -1f;
    /// <summary>Ordnance stock units drawn from host <c>TheaterSite.VlsStocks</c> or carrier magazine during turnaround. Negative uses <see cref="AirWingRules.TurnaroundOrdnancePerSortie"/>.</summary>
    public int SortieOrdnanceCount { get; set; } = -1;
    /// <summary>Preferred VlsStocks bucket consumed on turnaround (<c>Sm6</c>, <c>Nsm</c>, <c>Tomahawk</c>, <c>Torpedo</c>, or <c>Any</c>).</summary>
    public string OrdnanceStockKind { get; set; } = "Sm6";

    public AirframeState State { get; internal set; } = AirframeState.InHangar;
    public float StateTimerSec { get; internal set; }
    public int SpotSlotIndex { get; internal set; } = -1;
    public bool Alert5 { get; set; }
    public bool InboundToRecover { get; internal set; }
    public int SortiesFlown { get; internal set; }
    public float LastFuelConsumedTons { get; internal set; }
    public int LastOrdnanceConsumed { get; internal set; }
    public bool TurnaroundShortage { get; internal set; }

    public Aircraft LiveAircraft { get; internal set; }
    internal bool HadLiveAircraft;
    internal Vector3 LastOrderedRecoverPos;

    public bool IsReadyToLaunch => State == AirframeState.SpottedReady;
    public bool IsAlive => State != AirframeState.Lost;
    public bool OccupiesSpottedSlot => State is AirframeState.Elevating
        or AirframeState.SpottedReady
        or AirframeState.Launching
        or AirframeState.Recovering
        or AirframeState.TurningAround;

    /// <summary>Applies an <see cref="Loadouts.AircraftLoadout"/> (with optional fuel trim / drop-tank toggle) to this roster entry.</summary>
    public void ApplyLoadout(Loadouts.AircraftLoadout loadout, float? internalFuelOverrideKg = null, bool withExternalTanks = true)
    {
        if (loadout == null) return;
        Loadout = loadout;
        if (!string.IsNullOrEmpty(loadout.ResourcePath)) LoadoutPath = loadout.ResourcePath;
        WithExternalTanks = withExternalTanks;
        AircraftType = loadout.AircraftType;
        RoleTag = loadout.Role.ToString().ToUpperInvariant();
        SettingsPath = string.IsNullOrEmpty(loadout.AircraftSettingsPath) ? AircraftSettings.P8Path : loadout.AircraftSettingsPath;
        ModelPathOverride = loadout.ModelPath ?? "";
        EmptyWeightKg = loadout.EmptyWeightKg;
        InternalFuelKg = internalFuelOverrideKg.HasValue
            ? Mathf.Clamp(internalFuelOverrideKg.Value, 0f, loadout.InternalFuelKg)
            : loadout.InternalFuelKg;
        DropTanksKg = withExternalTanks ? (loadout.ExternalFuelKg + loadout.DropTankDryKg) : 0f;
        OrdnanceKg = loadout.OrdnanceKg + loadout.OffloadFuelKg;
        MinRunwayLengthM = loadout.MinRunwayLengthM > 0f ? loadout.MinRunwayLengthM : InferDefaultMinRunwayM(loadout.AircraftType);
        ParksOnOutdoorTarmac = loadout.ParksOnOutdoorTarmac || InferOutdoorTarmac(loadout.AircraftType);
    }

    public static float InferDefaultMinRunwayM(string aircraftType)
    {
        if (string.IsNullOrWhiteSpace(aircraftType)) return 700f;
        if (aircraftType.Contains("H-6", System.StringComparison.OrdinalIgnoreCase) || aircraftType.Contains("P-8", System.StringComparison.OrdinalIgnoreCase))
            return 900f;
        if (aircraftType.Contains("JH-7", System.StringComparison.OrdinalIgnoreCase))
            return 750f;
        if (aircraftType.Contains("J-11", System.StringComparison.OrdinalIgnoreCase) || aircraftType.Contains("J-15", System.StringComparison.OrdinalIgnoreCase) || aircraftType.Contains("J-16", System.StringComparison.OrdinalIgnoreCase))
            return 700f;
        return 600f;
    }

    public static bool InferOutdoorTarmac(string aircraftType)
    {
        if (string.IsNullOrWhiteSpace(aircraftType)) return false;
        return aircraftType.Contains("H-6", System.StringComparison.OrdinalIgnoreCase)
            || aircraftType.Contains("P-8", System.StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Creates a <see cref="SquadronEntry"/> configured from a modular <see cref="Loadouts.AircraftLoadout"/> preset.</summary>
    public static SquadronEntry FromLoadout(string loadoutPath, string callsign, float? internalFuelOverrideKg = null, bool withExternalTanks = true, string id = "")
    {
        var lo = Loadouts.AircraftLoadout.Load(loadoutPath);
        var e = new SquadronEntry
        {
            Id = string.IsNullOrEmpty(id) ? callsign : id,
            Callsign = callsign,
            LoadoutPath = loadoutPath ?? "",
        };
        e.ApplyLoadout(lo, internalFuelOverrideKg, withExternalTanks);
        return e;
    }

    // -------------------------------------------------------------------------
    // Phase 1 Airframe Weight/Asset Presets (used by scenarios & selftests)
    // -------------------------------------------------------------------------

    /// <summary>Light/CAP Flanker (~25,180 kg) — fits within STOBAR ski-jump MTOW.</summary>
    public static SquadronEntry CreateJ11Cap(string callsign, string id = "") => new()
    {
        Id = string.IsNullOrEmpty(id) ? callsign : id,
        Callsign = callsign,
        SquadronName = "Planaf Fighter Sqdn",
        AircraftType = "J-11B",
        RoleTag = "CAP",
        SettingsPath = AircraftSettings.P8Path,
        ModelPathOverride = "res://assets/aircraft/j11/j11.gltf",
        EmptyWeightKg = 16380f,
        InternalFuelKg = 7200f,
        DropTanksKg = 0f,
        OrdnanceKg = 1600f,
        SortieFuelTons = 4.5f,
        SortieOrdnanceCount = 2,
        OrdnanceStockKind = "Sm6",
    };

    /// <summary>Full-load heavy strike fighter (~33,000 kg) — rejected by STOBAR, cleared on EMALS/Land.</summary>
    public static SquadronEntry CreateHeavyStrike(string callsign, string id = "") => new()
    {
        Id = string.IsNullOrEmpty(id) ? callsign : id,
        Callsign = callsign,
        SquadronName = "Strike Fighter Sqdn",
        AircraftType = "JH-7A/J-15",
        RoleTag = "STRIKE",
        SettingsPath = AircraftSettings.P8Path,
        ModelPathOverride = "res://assets/aircraft/jh7/jh7.gltf",
        EmptyWeightKg = 17500f,
        InternalFuelKg = 9400f,
        DropTanksKg = 2400f,
        OrdnanceKg = 3700f,
        SortieFuelTons = 6.5f,
        SortieOrdnanceCount = 2,
        OrdnanceStockKind = "Nsm",
    };

    /// <summary>Heavy carrier-based fixed-wing AEW (~30,000 kg) — rejected by STOBAR, cleared on EMALS/Land.</summary>
    public static SquadronEntry CreateHeavyAew(string callsign, string id = "") => new()
    {
        Id = string.IsNullOrEmpty(id) ? callsign : id,
        Callsign = callsign,
        SquadronName = "VAW / KJ-600 AEW",
        AircraftType = "KJ-600",
        RoleTag = "AEW",
        SettingsPath = AircraftSettings.P8Path,
        ModelPathOverride = "res://assets/aircraft/mv22/mv22.gltf",
        EmptyWeightKg = 20500f,
        InternalFuelKg = 8000f,
        DropTanksKg = 0f,
        OrdnanceKg = 1500f,
        SortieFuelTons = 5.0f,
        SortieOrdnanceCount = 0,
        OrdnanceStockKind = "Any",
    };

    /// <summary>Land-based P-8A Poseidon MPA (~85,000 kg) — cleared on LandAirfield only.</summary>
    public static SquadronEntry CreateP8Mpa(string callsign, string id = "") => new()
    {
        Id = string.IsNullOrEmpty(id) ? callsign : id,
        Callsign = callsign,
        SquadronName = "VP Maritime Patrol",
        AircraftType = "P-8A",
        RoleTag = "MPA",
        SettingsPath = AircraftSettings.P8Path,
        ModelPathOverride = "res://assets/aircraft/p8/p8.gltf",
        EmptyWeightKg = 62730f,
        InternalFuelKg = 20000f,
        DropTanksKg = 0f,
        OrdnanceKg = 2270f,
        SortieFuelTons = 10.0f,
        SortieOrdnanceCount = 2,
        OrdnanceStockKind = "Nsm",
    };

    /// <summary>Land-based H-6K maritime strike bomber (~79,000 kg) — cleared on LandAirfield only.</summary>
    public static SquadronEntry CreateH6Strike(string callsign, string id = "") => new()
    {
        Id = string.IsNullOrEmpty(id) ? callsign : id,
        Callsign = callsign,
        SquadronName = "PLANAF Bomber Regt",
        AircraftType = "H-6K",
        RoleTag = "STRIKE",
        SettingsPath = AircraftSettings.P8Path,
        ModelPathOverride = "res://assets/aircraft/h6/h6.gltf",
        EmptyWeightKg = 37200f,
        InternalFuelKg = 34000f,
        DropTanksKg = 0f,
        OrdnanceKg = 7800f,
        SortieFuelTons = 14.0f,
        SortieOrdnanceCount = 4,
        OrdnanceStockKind = "Nsm",
    };
}
