using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using NavalWargame.Ships;
using NavalWargame.World;
using NavalWargame.World.Theater;

namespace NavalWargame.Aircraft.Airbase;

/// <summary>Flight-deck / airfield operational state machine.</summary>
public enum DeckState
{
    Ready,
    Launching,
    Recovering,
    FoulDeck,
    Damaged,
}

/// <summary>Result of evaluating whether an airbase or carrier can launch or recover an airframe.</summary>
public readonly struct DeckCheckResult
{
    public readonly bool Allowed;
    public readonly string Reason;
    public readonly float WodKnots;
    public readonly float HeadwindKnots;
    public readonly float RelOffBowDeg;
    public readonly float Operational01;

    public DeckCheckResult(
        bool allowed,
        string reason,
        float wodKnots = 0f,
        float headwindKnots = 0f,
        float relOffBowDeg = 0f,
        float operational01 = 1f)
    {
        Allowed = allowed;
        Reason = reason ?? "";
        WodKnots = wodKnots;
        HeadwindKnots = headwindKnots;
        RelOffBowDeg = relOffBowDeg;
        Operational01 = operational01;
    }

    public static DeckCheckResult Allow(string reason = "Cleared", float wodKnots = 0f, float headwindKnots = 0f, float relOffBowDeg = 0f, float operational01 = 1f)
        => new(true, reason, wodKnots, headwindKnots, relOffBowDeg, operational01);

    public static DeckCheckResult Deny(string reason, float wodKnots = 0f, float headwindKnots = 0f, float relOffBowDeg = 0f, float operational01 = 1f)
        => new(false, reason, wodKnots, headwindKnots, relOffBowDeg, operational01);
}

/// <summary>
/// Unified airbase engine powering both procedural land airfields (bound to <see cref="TheaterSite"/>)
/// and aircraft carriers (<see cref="AirbaseKind.StobarCarrier"/> &amp; <see cref="AirbaseKind.CatobarEmalsCarrier"/>).
/// Manages squadron roster, spotted-slot / hangar capacity, launch/recovery WOD &amp; MTOW envelopes,
/// foul-deck lockout vs. parallel-taxiway staggering, and logistics-scaled turnaround pipelines.
/// </summary>
public partial class AirbaseController : Node3D
{
    public static readonly List<AirbaseController> All = new();

    public int Side;
    public string AirbaseName = "";
    public string SettingsPath = AirbaseSettings.LandAirfieldPath;
    /// <summary>Optional direct override for headless unit tests; otherwise reads cached <see cref="AirbaseSettings"/>.</summary>
    public AirbaseSettings SettingsOverride;

    public AirbaseSettings Settings => SettingsOverride ?? AirbaseSettings.Load(SettingsPath);

    /// <summary>Bound procedural land site (<see cref="AirbaseKind.LandAirfield"/>).</summary>
    public TheaterSite HostSite;
    /// <summary>Bound carrier vessel (<see cref="AirbaseKind.StobarCarrier"/> / <see cref="AirbaseKind.CatobarEmalsCarrier"/>).</summary>
    public Ship HostShip;
    /// <summary>World node receiving launched <see cref="Aircraft"/> instances.</summary>
    public Node World;
    /// <summary>Runway centerline heading for land airfields (deg, 0 = North, clockwise).</summary>
    public float RunwayHeadingDeg;
    /// <summary>Optional physical runway/apron/hangar geometry for 3D taxi, takeoff, climb, and landing ops.</summary>
    public AirfieldGeometry Geometry { get; private set; }
    /// <summary>Optional explicit runway length override (m) when no <see cref="Geometry"/> is bound.</summary>
    public float RunwayLengthOverrideM { get; set; } = -1f;
    /// <summary>Usable runway length in meters offered by this land airfield.</summary>
    public float RunwayLengthM => Geometry != null ? Geometry.RunwayLengthM : (RunwayLengthOverrideM > 0f ? RunwayLengthOverrideM : 960f);
    /// <summary>True when this land airfield has physical 3D runway/apron/hangar geometry.</summary>
    public bool HasPhysicalAirfield => !IsCarrier && Geometry != null;
    /// <summary>Aircraft currently holding the active runway reservation (takeoff or final/rollout).</summary>
    public Aircraft ActiveRunwayUser { get; private set; }

    /// <summary>Carrier/airbase fallback fuel storage when not bound to a <see cref="TheaterSite"/> (t).</summary>
    public float AviationFuelTons { get; set; } = -1f;
    /// <summary>Carrier/airbase fallback ordnance count when not bound to a <see cref="TheaterSite"/>.</summary>
    public int AviationOrdnance { get; set; } = -1;

    public readonly List<SquadronEntry> Roster = new();

    private readonly List<(SquadronEntry Entry, Action<Aircraft> OnSpawned)> _launchQueue = new();
    private float _foulDeckTimerSec;
    private float _launchCooldownSec;
    private bool _manualDamageLock;

    public DeckState DeckState => ComputeDeckState();
    public AirbaseKind Kind => Settings.Kind;
    public bool IsCarrier => Kind != AirbaseKind.LandAirfield;

    public int SpottedSlotsUsed => Roster.Count(e => e.OccupiesSpottedSlot);
    public int FreeSpottedSlots => Mathf.Max(0, Settings.SpottedSlots - SpottedSlotsUsed);
    public int HangarUsed => Roster.Count(e => e.State == AirframeState.InHangar);
    public int FreeHangarCapacity => Mathf.Max(0, Settings.HangarCapacity - HangarUsed);

    public int LaunchesCompleted { get; private set; }
    public int RecoveriesCompleted { get; private set; }
    public int TurnaroundsCompleted { get; private set; }
    public string LastDenialReason { get; private set; } = "";

    public event Action<AirbaseController, SquadronEntry, Aircraft> AircraftLaunched;
    public event Action<AirbaseController, SquadronEntry> AircraftRecovered;
    public event Action<AirbaseController, SquadronEntry> TurnaroundCompleted;

    public string StatusSummary
    {
        get
        {
            string label = !string.IsNullOrEmpty(AirbaseName)
                ? AirbaseName
                : HostSite?.Name ?? HostShip?.Name ?? Name;
            int ready = CountInState(AirframeState.SpottedReady);
            int airborne = CountInState(AirframeState.Airborne);
            int turning = CountInState(AirframeState.TurningAround);
            string wodStr = IsCarrier
                ? $", WOD {EvaluateCarrierWod().HeadwindKnots:0.#}/{Settings.MinWodKnots:0} kn"
                : HostSite != null ? $", Op {HostSite.Operational01 * 100f:0}%" : "";
            return $"{label} ({Kind}): {DeckState}, spots {SpottedSlotsUsed}/{Settings.SpottedSlots}, rdy {ready}, air {airborne}, turn {turning}{wodStr}";
        }
    }

    public override void _EnterTree()
    {
        if (!All.Contains(this)) All.Add(this);
    }

    public override void _ExitTree()
    {
        if (Geometry != null && Geometry.Airbase == this)
            AirfieldGeometry.Unregister(Geometry);
        All.Remove(this);
    }

    public override void _Ready()
    {
        var s = Settings;
        if (AviationFuelTons < 0f) AviationFuelTons = s.InitialAviationFuelTons;
        if (AviationOrdnance < 0) AviationOrdnance = s.InitialAviationOrdnance;
        SyncHostState();
    }

    // -------------------------------------------------------------------------
    // Lookup & Spawning Helpers
    // -------------------------------------------------------------------------

    public static AirbaseController For(Ship ship)
    {
        if (ship == null) return null;
        foreach (var ab in All)
            if (IsInstanceValid(ab) && ab.HostShip == ship) return ab;
        return null;
    }

    public static AirbaseController For(TheaterSite site)
    {
        if (site == null) return null;
        foreach (var ab in All)
            if (IsInstanceValid(ab) && ab.HostSite == site) return ab;
        return null;
    }

    public static AirbaseController CreateLandAirfield(
        Node parent,
        TheaterSite site,
        int? sideOverride = null,
        string settingsPath = AirbaseSettings.LandAirfieldPath,
        float runwayHeadingDeg = 0f)
    {
        if (parent == null || !IsInstanceValid(parent)) return null;
        var ab = new AirbaseController
        {
            Name = site != null ? $"Airbase_{site.Name.Replace(' ', '_')}" : "Airbase_Land",
            AirbaseName = site?.Name ?? "Land Airfield",
            Side = sideOverride ?? site?.Side ?? 0,
            SettingsPath = string.IsNullOrEmpty(settingsPath) ? AirbaseSettings.LandAirfieldPath : settingsPath,
            HostSite = site,
            World = parent,
            RunwayHeadingDeg = runwayHeadingDeg,
            Position = site?.WorldPos ?? Vector3.Zero,
        };
        parent.AddChild(ab);
        if (site != null) ab.GlobalPosition = site.WorldPos;
        return ab;
    }

    public static AirbaseController CreateCarrier(
        Ship hostShip,
        AirbaseKind carrierKind = AirbaseKind.CatobarEmalsCarrier,
        string settingsPath = null,
        Node world = null)
    {
        if (hostShip == null || !IsInstanceValid(hostShip)) return null;
        string path = settingsPath;
        if (string.IsNullOrEmpty(path))
            path = carrierKind == AirbaseKind.StobarCarrier
                ? AirbaseSettings.StobarCarrierPath
                : AirbaseSettings.EmalsCarrierPath;

        var ab = new AirbaseController
        {
            Name = "AirbaseController",
            AirbaseName = hostShip.Name,
            Side = hostShip.Side,
            SettingsPath = path,
            HostShip = hostShip,
            World = world ?? hostShip.GetParent(),
        };
        hostShip.AddChild(ab);
        return ab;
    }

    /// <summary>Binds physical 3D runway, taxiway, hangar, and bomber tarmac geometry to this land airfield.</summary>
    public void AttachGeometry(AirfieldGeometry geom)
    {
        if (geom == null) return;
        Geometry = geom;
        geom.Airbase = this;
        geom.HostSite ??= HostSite;
        geom.Side = Side;
        RunwayHeadingDeg = geom.RunwayHeadingDeg;
        AirfieldGeometry.Register(geom);
        geom.EnsureDefaultParkingSlots();

        // Spawn physical aircraft for any roster entries already added before geometry attached
        foreach (var e in Roster)
        {
            if (e.State != AirframeState.Lost && e.State != AirframeState.Airborne
                && (e.LiveAircraft == null || !IsInstanceValid(e.LiveAircraft)))
            {
                SpawnPhysicalParkedAircraft(e, readyAtHoldShort: e.State == AirframeState.SpottedReady);
            }
        }
    }

    public bool TryReserveRunway(Aircraft ac)
    {
        if (ac == null) return false;
        if (ActiveRunwayUser != null && !IsInstanceValid(ActiveRunwayUser))
            ActiveRunwayUser = null;
        if (ActiveRunwayUser == null || ActiveRunwayUser == ac)
        {
            ActiveRunwayUser = ac;
            return true;
        }
        return false;
    }

    public void ReleaseRunway(Aircraft ac)
    {
        if (ActiveRunwayUser == ac)
            ActiveRunwayUser = null;
    }

    public bool CanSupportRunwayLength(SquadronEntry entry) =>
        IsCarrier || entry == null || RunwayLengthM <= 0f || entry.MinRunwayLengthM <= RunwayLengthM;

    public bool CanSupportRunwayLength(Loadouts.AircraftLoadout loadout) =>
        IsCarrier || loadout == null || RunwayLengthM <= 0f || loadout.MinRunwayLengthM <= RunwayLengthM;

    // -------------------------------------------------------------------------
    // Roster, Spotting & Stowing
    // -------------------------------------------------------------------------

    public SquadronEntry AddAircraft(SquadronEntry entry, bool spotImmediately = false)
    {
        if (entry == null) return null;
        if (string.IsNullOrEmpty(entry.Id))
            entry.Id = $"{entry.AircraftType}_{Roster.Count + 1}";
        if (string.IsNullOrEmpty(entry.Callsign))
            entry.Callsign = entry.Id;

        if (!Roster.Contains(entry))
            Roster.Add(entry);

        if (spotImmediately && FreeSpottedSlots > 0)
        {
            entry.State = AirframeState.SpottedReady;
            entry.SpotSlotIndex = AllocateSpotIndex();
        }
        else
        {
            entry.State = AirframeState.InHangar;
            entry.SpotSlotIndex = -1;
        }

        if (HasPhysicalAirfield && (entry.LiveAircraft == null || !IsInstanceValid(entry.LiveAircraft)))
            SpawnPhysicalParkedAircraft(entry, readyAtHoldShort: entry.State == AirframeState.SpottedReady);

        return entry;
    }

    public int CountInState(AirframeState state)
    {
        int n = 0;
        foreach (var e in Roster)
            if (e.State == state) n++;
        return n;
    }

    public bool CanSpot(SquadronEntry entry, out string reason)
    {
        if (entry == null || !Roster.Contains(entry))
        {
            reason = "Unknown airframe";
            return false;
        }
        if (entry.State != AirframeState.InHangar)
        {
            reason = $"Cannot spot from state {entry.State}";
            return false;
        }
        if (IsDeckOrSiteDamaged(out string dmgReason))
        {
            reason = dmgReason;
            return false;
        }
        if (FreeSpottedSlots <= 0)
        {
            reason = $"All {Settings.SpottedSlots} deck/apron spots occupied";
            return false;
        }
        if (HasPhysicalAirfield)
        {
            var slot = Geometry.FindSlotFor(entry.Id) ?? Geometry.AllocateSlotFor(entry);
            if (slot != null)
            {
                float distM = Geometry.DistanceToRunwayM(slot.ParkedPos);
                if (distM > Settings.MaxHangarToRunwayDistanceM)
                {
                    reason = $"Hangar too far from runway ({distM:0} m > {Settings.MaxHangarToRunwayDistanceM:0} m max)";
                    return false;
                }
            }
        }
        reason = "Ready to spot";
        return true;
    }

    public bool SpotAircraft(SquadronEntry entry, bool immediate = false)
    {
        if (!CanSpot(entry, out string reason))
        {
            LastDenialReason = reason;
            return false;
        }

        entry.SpotSlotIndex = AllocateSpotIndex();
        if (immediate)
        {
            entry.State = AirframeState.SpottedReady;
            entry.StateTimerSec = 0f;
            if (HasPhysicalAirfield)
            {
                EnsurePhysicalAircraft(entry, readyAtHoldShort: true);
                entry.LiveAircraft?.AirfieldOps?.PlaceInInitialParking(readyAtHoldShort: true);
            }
            return true;
        }

        entry.State = AirframeState.Elevating;
        if (HasPhysicalAirfield)
        {
            entry.StateTimerSec = 999f; // Driven by physical taxi arrival at hold-short
            EnsurePhysicalAircraft(entry, readyAtHoldShort: false);
            entry.LiveAircraft?.AirfieldOps?.BeginTaxiToReady();
            return true;
        }
        entry.StateTimerSec = ScaledTimer(Settings.ElevatorSec);
        return true;
    }

    public bool StowAircraft(SquadronEntry entry, bool immediate = true)
    {
        if (entry == null || !Roster.Contains(entry)) return false;
        if (entry.State is not (AirframeState.SpottedReady or AirframeState.TurningAround)) return false;
        if (FreeHangarCapacity <= 0)
        {
            LastDenialReason = "Hangar at capacity";
            return false;
        }
        if (HasPhysicalAirfield && !immediate && entry.LiveAircraft != null && IsInstanceValid(entry.LiveAircraft) && entry.LiveAircraft.AirfieldOps != null)
        {
            entry.State = AirframeState.TurningAround;
            entry.StateTimerSec = 999f;
            entry.LiveAircraft.AirfieldOps.BeginTaxiToParking();
            return true;
        }
        entry.State = AirframeState.InHangar;
        entry.StateTimerSec = 0f;
        entry.SpotSlotIndex = -1;
        if (HasPhysicalAirfield)
            entry.LiveAircraft?.AirfieldOps?.PlaceInInitialParking(readyAtHoldShort: false);
        return true;
    }

    // -------------------------------------------------------------------------
    // Pure Rules + Live Launch & Recovery Gates
    // -------------------------------------------------------------------------

    public CarrierWodReport EvaluateCarrierWod()
    {
        var rules = AirWingRules.Load();
        return FlightDeckWind.EvaluateCarrier(HostShip, Settings.MinWodKnots, rules.CarrierMaxWindOffBowDeg, rules.CarrierMaxWodKnots);
    }

    public DeckCheckResult CanLaunch(SquadronEntry entry) =>
        EvaluateLaunch(Settings, DeckState, entry, HostShip, HostSite, AirWingRules.Load(), _launchCooldownSec, ignoreLaunchBusy: false, runwayLengthM: IsCarrier ? -1f : RunwayLengthM);

    public DeckCheckResult CanRecover(SquadronEntry entry) =>
        EvaluateRecovery(Settings, DeckState, entry, HostShip, HostSite, FreeSpottedSlots, AirWingRules.Load());

    /// <summary>Pure-C# launch validation against MTOW, runway length, foul-deck/recovery lockout, WOD, sea state, and runway Operational01.</summary>
    public static DeckCheckResult EvaluateLaunch(
        AirbaseSettings settings,
        DeckState deckState,
        SquadronEntry entry,
        Ship hostShip,
        TheaterSite hostSite,
        AirWingRules rules = null,
        float launchCooldownSec = 0f,
        bool ignoreLaunchBusy = false,
        float runwayLengthM = -1f)
    {
        if (settings == null) return DeckCheckResult.Deny("Missing AirbaseSettings");
        if (entry == null) return DeckCheckResult.Deny("Missing SquadronEntry");
        rules ??= AirWingRules.Load();

        if (entry.State == AirframeState.Lost)
            return DeckCheckResult.Deny("Aircraft lost");
        if (entry.State != AirframeState.SpottedReady)
            return DeckCheckResult.Deny($"Aircraft state is {entry.State} (must be SpottedReady)");

        if (!EvaluateDeckEnvironment(settings, hostShip, hostSite, rules, out var wod, out float op01, out string envDeny))
            return DeckCheckResult.Deny(envDeny, wod.RelSpeedKn, wod.HeadwindKnots, wod.RelAngleOffBowDeg, op01);

        if (deckState == DeckState.Damaged)
            return DeckCheckResult.Deny("Airbase deck/runway damaged", wod.RelSpeedKn, wod.HeadwindKnots, wod.RelAngleOffBowDeg, op01);
        if (deckState == DeckState.FoulDeck)
            return DeckCheckResult.Deny("Foul deck lockout", wod.RelSpeedKn, wod.HeadwindKnots, wod.RelAngleOffBowDeg, op01);
        if (deckState == DeckState.Recovering && (settings.Kind != AirbaseKind.LandAirfield || !settings.ParallelTaxiways))
            return DeckCheckResult.Deny("Foul deck: carrier recovery in progress", wod.RelSpeedKn, wod.HeadwindKnots, wod.RelAngleOffBowDeg, op01);
        if (!ignoreLaunchBusy && (deckState == DeckState.Launching || launchCooldownSec > 0f))
            return DeckCheckResult.Deny("Launch cycle in progress", wod.RelSpeedKn, wod.HeadwindKnots, wod.RelAngleOffBowDeg, op01);

        float weightKg = entry.TotalTakeoffWeightKg;
        if (weightKg > settings.MaxTakeoffWeightKg)
            return DeckCheckResult.Deny(
                $"Overweight: {weightKg:0} kg exceeds {settings.MaxTakeoffWeightKg:0} kg {settings.Kind} limit",
                wod.RelSpeedKn, wod.HeadwindKnots, wod.RelAngleOffBowDeg, op01);

        if (settings.Kind == AirbaseKind.LandAirfield && runwayLengthM > 0f && entry.MinRunwayLengthM > runwayLengthM)
            return DeckCheckResult.Deny(
                $"Runway too short ({runwayLengthM:0} m < {entry.MinRunwayLengthM:0} m required for {entry.AircraftType})",
                wod.RelSpeedKn, wod.HeadwindKnots, wod.RelAngleOffBowDeg, op01);

        string msg = settings.Kind == AirbaseKind.LandAirfield ? "Cleared for runway launch" : "Cleared for carrier launch";
        return DeckCheckResult.Allow(msg, wod.RelSpeedKn, wod.HeadwindKnots, wod.RelAngleOffBowDeg, op01);
    }

    /// <summary>Pure-C# recovery validation against deck damage, foul-deck lockout, spotted capacity, WOD, and sea state.</summary>
    public static DeckCheckResult EvaluateRecovery(
        AirbaseSettings settings,
        DeckState deckState,
        SquadronEntry entry,
        Ship hostShip,
        TheaterSite hostSite,
        int freeSpottedSlots,
        AirWingRules rules = null)
    {
        if (settings == null) return DeckCheckResult.Deny("Missing AirbaseSettings");
        if (entry == null) return DeckCheckResult.Deny("Missing SquadronEntry");
        rules ??= AirWingRules.Load();

        if (entry.State != AirframeState.Airborne)
            return DeckCheckResult.Deny($"Aircraft state is {entry.State} (must be Airborne)");

        if (!EvaluateDeckEnvironment(settings, hostShip, hostSite, rules, out var wod, out float op01, out string envDeny))
            return DeckCheckResult.Deny(envDeny, wod.RelSpeedKn, wod.HeadwindKnots, wod.RelAngleOffBowDeg, op01);

        if (deckState == DeckState.Damaged)
            return DeckCheckResult.Deny("Airbase deck/runway damaged", wod.RelSpeedKn, wod.HeadwindKnots, wod.RelAngleOffBowDeg, op01);
        if (deckState == DeckState.FoulDeck)
            return DeckCheckResult.Deny("Foul deck", wod.RelSpeedKn, wod.HeadwindKnots, wod.RelAngleOffBowDeg, op01);
        if (deckState == DeckState.Recovering)
            return DeckCheckResult.Deny("Recovery trap already in progress", wod.RelSpeedKn, wod.HeadwindKnots, wod.RelAngleOffBowDeg, op01);
        if (deckState == DeckState.Launching && (settings.Kind != AirbaseKind.LandAirfield || !settings.ParallelTaxiways))
            return DeckCheckResult.Deny("Carrier launch cycle in progress", wod.RelSpeedKn, wod.HeadwindKnots, wod.RelAngleOffBowDeg, op01);
        if (freeSpottedSlots <= 0)
            return DeckCheckResult.Deny("No free spotted slots on deck/apron", wod.RelSpeedKn, wod.HeadwindKnots, wod.RelAngleOffBowDeg, op01);

        string msg = settings.Kind == AirbaseKind.LandAirfield ? "Cleared for runway recovery" : "Cleared for carrier recovery";
        return DeckCheckResult.Allow(msg, wod.RelSpeedKn, wod.HeadwindKnots, wod.RelAngleOffBowDeg, op01);
    }

    private static bool EvaluateDeckEnvironment(
        AirbaseSettings settings,
        Ship hostShip,
        TheaterSite hostSite,
        AirWingRules rules,
        out CarrierWodReport wod,
        out float operational01,
        out string denyReason)
    {
        wod = default;
        operational01 = hostSite?.Operational01 ?? 1f;

        if (settings.Kind == AirbaseKind.LandAirfield)
        {
            if (hostSite != null && (hostSite.IsDestroyed || hostSite.Operational01 < rules.LandAirfieldMinOperational))
            {
                denyReason = $"Runway cratered ({hostSite.Operational01 * 100f:0}% < {rules.LandAirfieldMinOperational * 100f:0}%)";
                return false;
            }
            denyReason = "";
            return true;
        }

        if (hostShip != null && GodotObject.IsInstanceValid(hostShip))
        {
            if (hostShip.Sunk)
            {
                operational01 = 0f;
                denyReason = "Host carrier sunk";
                return false;
            }
            if (hostShip.FlightDeckLockedByList)
            {
                denyReason = "Carrier deck locked by excessive list";
                return false;
            }
        }
        if (hostSite != null && (hostSite.IsDestroyed || hostSite.Operational01 < rules.LandAirfieldMinOperational))
        {
            denyReason = "Carrier flight deck disabled";
            return false;
        }

        int maxSs = Mathf.Min(settings.MaxFlightOpsSeaState, rules.MaxFlightOpsSeaState);
        if (Conditions.SeaState > maxSs)
        {
            denyReason = $"Sea State {Conditions.SeaState} exceeds carrier flight-ops limit ({maxSs})";
            return false;
        }

        wod = FlightDeckWind.EvaluateCarrier(hostShip, settings.MinWodKnots, rules.CarrierMaxWindOffBowDeg, rules.CarrierMaxWodKnots);
        if (Mathf.Abs(wod.RelAngleOffBowDeg) > rules.CarrierMaxWindOffBowDeg)
        {
            denyReason = $"Relative wind {Mathf.Abs(wod.RelAngleOffBowDeg):0}° off bow exceeds ±{rules.CarrierMaxWindOffBowDeg:0}° envelope";
            return false;
        }
        if (wod.HeadwindKnots < settings.MinWodKnots)
        {
            denyReason = $"Insufficient WOD ({wod.HeadwindKnots:0.0} kn < {settings.MinWodKnots:0.0} kn required)";
            return false;
        }
        if (wod.RelSpeedKn > rules.CarrierMaxWodKnots)
        {
            denyReason = $"Excessive WOD ({wod.RelSpeedKn:0.0} kn > {rules.CarrierMaxWodKnots:0.0} kn max)";
            return false;
        }

        denyReason = "";
        return true;
    }

    // -------------------------------------------------------------------------
    // Launch & Recovery Commands
    // -------------------------------------------------------------------------

    /// <summary>Launches one spotted airframe immediately if clear (denies and populates <paramref name="denialReason"/> if blocked).</summary>
    /// <summary>
    /// Orders a stowed/parked aircraft on a physical airfield to open its hangar doors, roll out, taxi to the runway,
    /// and launch automatically upon reaching hold-short (never teleporting to the runway).
    /// </summary>
    public bool OrderRolloutAndLaunch(SquadronEntry entry, out string denialReason)
    {
        if (entry == null || !Roster.Contains(entry))
        {
            denialReason = "Unknown airframe";
            return false;
        }
        if (entry.State == AirframeState.SpottedReady)
            return Launch(entry, out denialReason);

        if (!CanSupportRunwayLength(entry))
        {
            denialReason = $"Runway too short ({RunwayLengthM:0} m < {entry.MinRunwayLengthM:0} m required for {entry.AircraftType})";
            LastDenialReason = denialReason;
            return false;
        }

        if (entry.State == AirframeState.InHangar)
        {
            if (!SpotAircraft(entry, immediate: false))
            {
                denialReason = LastDenialReason;
                return false;
            }
            if (entry.LiveAircraft?.AirfieldOps != null)
                entry.LiveAircraft.AirfieldOps.AutoLaunchWhenReady = true;
            denialReason = "";
            return true;
        }

        if (entry.State == AirframeState.Elevating && entry.LiveAircraft?.AirfieldOps != null)
        {
            entry.LiveAircraft.AirfieldOps.AutoLaunchWhenReady = true;
            denialReason = "";
            return true;
        }

        denialReason = $"Cannot launch from state {entry.State}";
        return false;
    }

    public bool Launch(SquadronEntry entry, out string denialReason, Action<Aircraft> onSpawned = null)
    {
        var check = CanLaunch(entry);
        if (!check.Allowed)
        {
            denialReason = check.Reason;
            LastDenialReason = check.Reason;
            return false;
        }
        denialReason = "";
        BeginLaunchingEntry(entry, onSpawned);
        return true;
    }

    /// <summary>
    /// Validates and launches a multi-ship flight (e.g., 2-ship J-11B or P-8A section),
    /// starting the lead immediately and staggering wingmen at <see cref="AirbaseSettings.LaunchIntervalSec"/>.
    /// </summary>
    public bool LaunchFlight(IReadOnlyList<SquadronEntry> entries, out string denialReason, Action<Aircraft> onSpawned = null)
    {
        if (entries == null || entries.Count == 0)
        {
            denialReason = "Empty flight";
            return false;
        }

        for (int i = 0; i < entries.Count; i++)
        {
            var chk = EvaluateLaunch(Settings, DeckState, entries[i], HostShip, HostSite, AirWingRules.Load(), _launchCooldownSec, ignoreLaunchBusy: i > 0, runwayLengthM: IsCarrier ? -1f : RunwayLengthM);
            if (!chk.Allowed)
            {
                denialReason = $"{entries[i]?.Callsign ?? $"#{i + 1}"}: {chk.Reason}";
                LastDenialReason = denialReason;
                return false;
            }
        }

        denialReason = "";
        BeginLaunchingEntry(entries[0], onSpawned);
        for (int i = 1; i < entries.Count; i++)
            _launchQueue.Add((entries[i], onSpawned));
        return true;
    }

    /// <summary>Orders an airborne entry to RTB and enter the recovery queue (or realistic landing pattern on a physical airfield).</summary>
    public bool OrderRecover(SquadronEntry entry, bool immediateCapture = false)
    {
        if (entry == null || !Roster.Contains(entry) || entry.State != AirframeState.Airborne)
            return false;

        if (HasPhysicalAirfield && !immediateCapture && entry.LiveAircraft != null && IsInstanceValid(entry.LiveAircraft))
        {
            entry.LiveAircraft.AirfieldOps ??= new AirfieldFlightOps(entry.LiveAircraft, this, entry);
            if (!entry.LiveAircraft.AirfieldOps.IsInLandingPattern && !entry.LiveAircraft.AirfieldOps.IsOnGround)
            {
                entry.InboundToRecover = true;
                entry.State = AirframeState.Recovering;
                entry.StateTimerSec = 999f;
                if (entry.SpotSlotIndex < 0) entry.SpotSlotIndex = AllocateSpotIndex();
                entry.LiveAircraft.AirfieldOps.BeginRecoveryPattern();
            }
            return true;
        }

        entry.InboundToRecover = true;
        if (entry.LiveAircraft != null && IsInstanceValid(entry.LiveAircraft))
        {
            Vector3 target = GlobalPosition with { Y = 0f };
            entry.LiveAircraft.OrderMoveTo(target);
            entry.LastOrderedRecoverPos = target;
        }

        if (immediateCapture || IsWithinRecoveryRadius(entry))
        {
            var chk = CanRecover(entry);
            if (chk.Allowed)
                BeginRecoveringEntry(entry);
            else
                LastDenialReason = chk.Reason;
        }
        return true;
    }

    public int OrderRecoverFlight(IEnumerable<SquadronEntry> entries)
    {
        if (entries == null) return 0;
        int n = 0;
        foreach (var e in entries)
            if (OrderRecover(e)) n++;
        return n;
    }

    public void SetFoulDeck(float durationSec = -1f)
    {
        float raw = durationSec > 0f ? durationSec : Settings.FoulDeckClearSec;
        _foulDeckTimerSec = Mathf.Max(_foulDeckTimerSec, ScaledTimer(raw));
    }

    public void ClearFoulDeck() => _foulDeckTimerSec = 0f;

    public void SetManualDamageLock(bool damaged) => _manualDamageLock = damaged;

    public void MarkLost(SquadronEntry entry)
    {
        if (entry == null) return;
        entry.State = AirframeState.Lost;
        entry.StateTimerSec = 0f;
        entry.SpotSlotIndex = -1;
        entry.InboundToRecover = false;
        entry.LiveAircraft = null;
        entry.HadLiveAircraft = false;
        _launchQueue.RemoveAll(q => q.Entry == entry);
    }

    // -------------------------------------------------------------------------
    // Simulation Tick
    // -------------------------------------------------------------------------

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        if (dt <= 0f) return;

        SyncHostState();
        if (HasPhysicalAirfield)
            Geometry.StepAllHangarDoors(dt);

        if (HostShip != null && IsInstanceValid(HostShip) && HostShip.Sunk)
        {
            foreach (var e in Roster)
            {
                if (e.State is not (AirframeState.Airborne or AirframeState.Lost))
                    MarkLost(e);
            }
            return;
        }

        if (_foulDeckTimerSec > 0f)
            _foulDeckTimerSec = Mathf.Max(0f, _foulDeckTimerSec - dt);
        if (_launchCooldownSec > 0f)
            _launchCooldownSec = Mathf.Max(0f, _launchCooldownSec - dt);

        var rules = AirWingRules.Load();

        // Advance per-airframe timers and monitor live airborne nodes
        foreach (var e in Roster)
        {
            if (e.State == AirframeState.Lost) continue;

            if (e.State == AirframeState.Airborne)
            {
                if (e.HadLiveAircraft && (e.LiveAircraft == null || !IsInstanceValid(e.LiveAircraft)))
                {
                    MarkLost(e);
                    continue;
                }

                if (e.InboundToRecover)
                {
                    if (e.LiveAircraft != null && IsInstanceValid(e.LiveAircraft))
                    {
                        Vector3 curAirbaseXz = GlobalPosition with { Y = 0f };
                        if (e.LastOrderedRecoverPos.DistanceTo(curAirbaseXz) > 150f || e.LiveAircraft.MoveWaypoints.Count == 0)
                        {
                            e.LiveAircraft.OrderMoveTo(curAirbaseXz);
                            e.LastOrderedRecoverPos = curAirbaseXz;
                        }
                    }

                    if (IsWithinRecoveryRadius(e) && CanRecover(e).Allowed)
                        BeginRecoveringEntry(e);
                }
                continue;
            }

            if (e.StateTimerSec > 0f)
                e.StateTimerSec = Mathf.Max(0f, e.StateTimerSec - dt);

            switch (e.State)
            {
                case AirframeState.Elevating:
                    if (e.StateTimerSec <= 0f)
                    {
                        e.State = AirframeState.SpottedReady;
                    }
                    break;

                case AirframeState.Launching:
                    if (e.StateTimerSec <= 0f)
                        CompleteLaunch(e);
                    break;

                case AirframeState.Recovering:
                    if (e.StateTimerSec <= 0f)
                        CompleteRecovery(e, rules);
                    break;

                case AirframeState.TurningAround:
                    if (e.StateTimerSec <= 0f)
                    {
                        if (!rules.BlockTurnaroundWhenDry || HasTurnaroundStocksAvailable(e, rules))
                        {
                            ConsumeTurnaroundStocks(e, rules);
                            e.State = AirframeState.SpottedReady;
                            TurnaroundsCompleted++;
                            TurnaroundCompleted?.Invoke(this, e);
                        }
                    }
                    break;
            }
        }

        // Advance staggered launch queue (wait until runway is free on physical airfields)
        bool runwayClearForQueue = !HasPhysicalAirfield || ActiveRunwayUser == null || !IsInstanceValid(ActiveRunwayUser);
        if (_launchQueue.Count > 0 && _launchCooldownSec <= 0f && runwayClearForQueue && !Roster.Any(e => e.State == AirframeState.Launching))
        {
            var next = _launchQueue[0];
            var chk = CanLaunch(next.Entry);
            if (chk.Allowed)
            {
                _launchQueue.RemoveAt(0);
                BeginLaunchingEntry(next.Entry, next.OnSpawned);
            }
            else if (DeckState == DeckState.Damaged || next.Entry.State != AirframeState.SpottedReady)
            {
                LastDenialReason = chk.Reason;
                _launchQueue.RemoveAt(0);
            }
        }
    }

    // -------------------------------------------------------------------------
    // Internal Transitions & Logistics
    // -------------------------------------------------------------------------

    private void SyncHostState()
    {
        if (HostShip != null && IsInstanceValid(HostShip))
        {
            GlobalPosition = HostShip.GlobalPosition;
            Side = HostShip.Side;
        }
        else if (HostSite != null)
        {
            GlobalPosition = HostSite.WorldPos;
            Side = HostSite.Side;
        }
    }

    private DeckState ComputeDeckState()
    {
        if (IsDeckOrSiteDamaged(out _)) return DeckState.Damaged;
        if (_foulDeckTimerSec > 0f) return DeckState.FoulDeck;

        bool anyLaunching = false;
        bool anyRecovering = false;
        foreach (var e in Roster)
        {
            if (e.State == AirframeState.Launching) anyLaunching = true;
            else if (e.State == AirframeState.Recovering) anyRecovering = true;
        }

        if (anyRecovering && !anyLaunching) return DeckState.Recovering;
        if (anyLaunching) return DeckState.Launching;
        if (anyRecovering) return DeckState.Recovering;
        return DeckState.Ready;
    }

    private bool IsDeckOrSiteDamaged(out string reason)
    {
        var rules = AirWingRules.Load();
        if (_manualDamageLock)
        {
            reason = "Airbase damaged";
            return true;
        }
        if (IsCarrier)
        {
            if (HostShip != null && IsInstanceValid(HostShip))
            {
                if (HostShip.Sunk) { reason = "Host carrier sunk"; return true; }
                if (HostShip.FlightDeckLockedByList) { reason = "Carrier deck locked by list"; return true; }
            }
            if (HostSite != null && (HostSite.IsDestroyed || HostSite.Operational01 < rules.LandAirfieldMinOperational))
            {
                reason = "Carrier flight deck damaged";
                return true;
            }
        }
        else if (HostSite != null && (HostSite.IsDestroyed || HostSite.Operational01 < rules.LandAirfieldMinOperational))
        {
            reason = $"Runway cratered ({HostSite.Operational01 * 100f:0}% < {rules.LandAirfieldMinOperational * 100f:0}%)";
            return true;
        }
        reason = "";
        return false;
    }

    private readonly Dictionary<SquadronEntry, Action<Aircraft>> _pendingLaunchCallbacks = new();

    private void BeginLaunchingEntry(SquadronEntry entry, Action<Aircraft> onSpawned)
    {
        entry.State = AirframeState.Launching;
        entry.InboundToRecover = false;
        if (onSpawned != null)
            _pendingLaunchCallbacks[entry] = onSpawned;

        if (HasPhysicalAirfield)
        {
            entry.StateTimerSec = 999f; // Driven by physical lineup -> spool-up -> takeoff roll -> liftoff
            _launchCooldownSec = 4f;
            EnsurePhysicalAircraft(entry, readyAtHoldShort: true);
            entry.LiveAircraft?.AirfieldOps?.BeginTakeoffSequence();
            return;
        }

        entry.StateTimerSec = ScaledTimer(Settings.LaunchIntervalSec);
        _launchCooldownSec = entry.StateTimerSec;
    }

    internal void NotifyPhysicalReadyAtHoldShort(SquadronEntry entry)
    {
        if (entry == null) return;
        if (entry.State == AirframeState.Elevating)
        {
            entry.State = AirframeState.SpottedReady;
            entry.StateTimerSec = 0f;
            if (entry.LiveAircraft?.AirfieldOps is { AutoLaunchWhenReady: true } ops)
            {
                ops.AutoLaunchWhenReady = false;
                if (!Launch(entry, out _))
                {
                    // Another aircraft is currently launching or using the runway — queue cleanly so it launches next!
                    if (!_launchQueue.Any(q => q.Entry == entry))
                        _launchQueue.Add((entry, null));
                }
            }
        }
    }

    internal void NotifyPhysicalAirborne(SquadronEntry entry)
    {
        if (entry == null || entry.State != AirframeState.Launching) return;
        entry.State = AirframeState.Airborne;
        entry.StateTimerSec = 0f;
        entry.SpotSlotIndex = -1;
        entry.InboundToRecover = false;
        entry.SortiesFlown++;
        LaunchesCompleted++;
        _launchCooldownSec = 3f;

        if (_pendingLaunchCallbacks.TryGetValue(entry, out var cb))
        {
            _pendingLaunchCallbacks.Remove(entry);
            cb?.Invoke(entry.LiveAircraft);
        }
        AircraftLaunched?.Invoke(this, entry, entry.LiveAircraft);
    }

    internal void NotifyPhysicalParked(SquadronEntry entry)
    {
        if (entry == null) return;
        var rules = AirWingRules.Load();
        if (entry.State == AirframeState.Recovering)
        {
            RecoveriesCompleted++;
            AircraftRecovered?.Invoke(this, entry);
            if (!rules.BlockTurnaroundWhenDry || HasTurnaroundStocksAvailable(entry, rules))
            {
                ConsumeTurnaroundStocks(entry, rules);
                TurnaroundsCompleted++;
                TurnaroundCompleted?.Invoke(this, entry);
            }
        }
        entry.State = AirframeState.InHangar;
        entry.StateTimerSec = 0f;
        entry.SpotSlotIndex = -1;
        entry.InboundToRecover = false;
    }

    private Aircraft EnsurePhysicalAircraft(SquadronEntry entry, bool readyAtHoldShort)
    {
        if (entry.LiveAircraft != null && IsInstanceValid(entry.LiveAircraft))
            return entry.LiveAircraft;
        return SpawnPhysicalParkedAircraft(entry, readyAtHoldShort);
    }

    private Aircraft SpawnPhysicalParkedAircraft(SquadronEntry entry, bool readyAtHoldShort)
    {
        Node world = World ?? HostShip?.GetParent() ?? GetParent() ?? GetTree()?.CurrentScene;
        if (world == null || !IsInstanceValid(world)) return null;

        var ac = new Aircraft
        {
            Name = SanitizeNodeName(entry.Callsign),
            Side = Side,
            Callsign = entry.Callsign,
            SettingsPath = string.IsNullOrEmpty(entry.SettingsPath) ? AircraftSettings.P8Path : entry.SettingsPath,
            ModelPathOverride = entry.ModelPathOverride ?? "",
            LoadoutPath = entry.LoadoutPath ?? "",
            LoadoutOverride = entry.Loadout,
            InitialInternalFuelKgOverride = entry.InternalFuelKg,
            MountExternalTanks = entry.WithExternalTanks,
            HomeAirbase = this,
            AirbaseEntryId = entry.Id,
            World = world,
            SpawnOnGround = true,
        };
        var ops = new AirfieldFlightOps(ac, this, entry);
        ac.AirfieldOps = ops;
        world.AddChild(ac);
        ops.PlaceInInitialParking(readyAtHoldShort);

        entry.LiveAircraft = ac;
        entry.HadLiveAircraft = true;
        return ac;
    }

    private void CompleteLaunch(SquadronEntry entry)
    {
        entry.State = AirframeState.Airborne;
        entry.StateTimerSec = 0f;
        entry.SpotSlotIndex = -1;
        entry.InboundToRecover = false;
        entry.SortiesFlown++;
        LaunchesCompleted++;

        Aircraft spawned = SpawnLiveAircraft(entry);
        entry.LiveAircraft = spawned;
        entry.HadLiveAircraft = spawned != null;

        if (_pendingLaunchCallbacks.TryGetValue(entry, out var cb))
        {
            _pendingLaunchCallbacks.Remove(entry);
            cb?.Invoke(spawned);
        }
        AircraftLaunched?.Invoke(this, entry, spawned);
    }

    private Aircraft SpawnLiveAircraft(SquadronEntry entry)
    {
        Node world = World ?? HostShip?.GetParent() ?? GetParent() ?? GetTree()?.CurrentScene;
        if (world == null || !IsInstanceValid(world)) return null;

        float launchHdg = IsCarrier && HostShip != null && IsInstanceValid(HostShip)
            ? HostShip.CurrentHeadingDeg
            : RunwayHeadingDeg;
        Vector3 dir = Aircraft.DirFromHeading(launchHdg);
        float spawnY = Mathf.Max(GlobalPosition.Y + 80f, 120f);
        Vector3 spawnPos = new(GlobalPosition.X + dir.X * 90f, spawnY, GlobalPosition.Z + dir.Z * 90f);

        var ac = new Aircraft
        {
            Name = SanitizeNodeName(entry.Callsign),
            Side = Side,
            Callsign = entry.Callsign,
            SettingsPath = string.IsNullOrEmpty(entry.SettingsPath) ? AircraftSettings.P8Path : entry.SettingsPath,
            ModelPathOverride = entry.ModelPathOverride ?? "",
            LoadoutPath = entry.LoadoutPath ?? "",
            LoadoutOverride = entry.Loadout,
            InitialInternalFuelKgOverride = entry.InternalFuelKg,
            MountExternalTanks = entry.WithExternalTanks,
            HomeAirbase = this,
            AirbaseEntryId = entry.Id,
            World = world,
            Position = spawnPos,
        };
        world.AddChild(ac);
        ac.GlobalPosition = spawnPos;
        ac.SetHeadingImmediate(launchHdg);
        return ac;
    }

    private void BeginRecoveringEntry(SquadronEntry entry)
    {
        entry.State = AirframeState.Recovering;
        entry.StateTimerSec = ScaledTimer(Settings.RecoveryIntervalSec);
        entry.InboundToRecover = false;
        if (entry.SpotSlotIndex < 0)
            entry.SpotSlotIndex = AllocateSpotIndex();
    }

    private void CompleteRecovery(SquadronEntry entry, AirWingRules rules)
    {
        if (entry.LiveAircraft != null && IsInstanceValid(entry.LiveAircraft))
            entry.LiveAircraft.QueueFree();
        entry.LiveAircraft = null;
        entry.HadLiveAircraft = false;
        entry.InboundToRecover = false;

        if (entry.SpotSlotIndex < 0)
            entry.SpotSlotIndex = AllocateSpotIndex();

        float throughput = HostSite != null ? Mathf.Clamp(TheaterSiteRegistry.ThroughputFor(HostSite), 0.1f, 1f) : 1f;
        entry.State = AirframeState.TurningAround;
        entry.StateTimerSec = ScaledTimer(Settings.TurnaroundSec / throughput);
        RecoveriesCompleted++;

        // Carriers enter FoulDeck after arresting gear / landing area engagement until cleared
        if (IsCarrier && Settings.FoulDeckClearSec > 0f)
            SetFoulDeck(Settings.FoulDeckClearSec);

        AircraftRecovered?.Invoke(this, entry);
    }

    private bool HasTurnaroundStocksAvailable(SquadronEntry entry, AirWingRules rules)
    {
        float fuelNeed = entry.SortieFuelTons >= 0f ? entry.SortieFuelTons : rules.TurnaroundFuelTonsPerSortie;
        int ordNeed = entry.SortieOrdnanceCount >= 0 ? entry.SortieOrdnanceCount : rules.TurnaroundOrdnancePerSortie;

        if (HostSite != null)
        {
            bool fuelOk = fuelNeed <= 0f || HostSite.FuelTons >= fuelNeed;
            bool ordOk = ordNeed <= 0f || HostSite.VlsStocks.Total >= ordNeed;
            return fuelOk && ordOk;
        }
        bool carrierFuelOk = fuelNeed <= 0f || AviationFuelTons >= fuelNeed;
        bool carrierOrdOk = ordNeed <= 0f || AviationOrdnance >= ordNeed;
        return carrierFuelOk && carrierOrdOk;
    }

    private void ConsumeTurnaroundStocks(SquadronEntry entry, AirWingRules rules)
    {
        float fuelNeed = entry.SortieFuelTons >= 0f ? entry.SortieFuelTons : rules.TurnaroundFuelTonsPerSortie;
        int ordNeed = entry.SortieOrdnanceCount >= 0 ? entry.SortieOrdnanceCount : rules.TurnaroundOrdnancePerSortie;

        if (HostSite != null)
        {
            float drawnFuel = Mathf.Min(HostSite.FuelTons, fuelNeed);
            HostSite.FuelTons -= drawnFuel;
            int drawnOrd = DrawFromVlsStocks(HostSite.VlsStocks, ordNeed, entry.OrdnanceStockKind);
            entry.LastFuelConsumedTons = drawnFuel;
            entry.LastOrdnanceConsumed = drawnOrd;
            entry.TurnaroundShortage = drawnFuel + 0.01f < fuelNeed || drawnOrd < ordNeed;
            return;
        }

        float cFuel = Mathf.Min(AviationFuelTons, fuelNeed);
        AviationFuelTons -= cFuel;
        int cOrd = Mathf.Min(AviationOrdnance, ordNeed);
        AviationOrdnance -= cOrd;
        entry.LastFuelConsumedTons = cFuel;
        entry.LastOrdnanceConsumed = cOrd;
        entry.TurnaroundShortage = cFuel + 0.01f < fuelNeed || cOrd < ordNeed;
    }

    private static int DrawFromVlsStocks(VlsStock stocks, int needed, string preferredKind)
    {
        if (stocks == null || needed <= 0) return 0;
        int taken = 0;

        int TakeSm6(int max) { int d = Math.Min(stocks.Sm6, max); stocks.Sm6 -= d; return d; }
        int TakeNsm(int max) { int d = Math.Min(stocks.Nsm, max); stocks.Nsm -= d; return d; }
        int TakeTomahawk(int max) { int d = Math.Min(stocks.Tomahawk, max); stocks.Tomahawk -= d; return d; }
        int TakeTorpedo(int max) { int d = Math.Min(stocks.Torpedo, max); stocks.Torpedo -= d; return d; }

        switch (preferredKind)
        {
            case "Nsm": taken += TakeNsm(needed - taken); break;
            case "Tomahawk": taken += TakeTomahawk(needed - taken); break;
            case "Torpedo": taken += TakeTorpedo(needed - taken); break;
            case "Sm6": taken += TakeSm6(needed - taken); break;
        }

        if (taken < needed) taken += TakeNsm(needed - taken);
        if (taken < needed) taken += TakeSm6(needed - taken);
        if (taken < needed) taken += TakeTomahawk(needed - taken);
        if (taken < needed) taken += TakeTorpedo(needed - taken);
        return taken;
    }

    private bool IsWithinRecoveryRadius(SquadronEntry entry)
    {
        if (entry.LiveAircraft == null || !IsInstanceValid(entry.LiveAircraft)) return true;
        Vector3 acXz = entry.LiveAircraft.GlobalPosition with { Y = 0f };
        Vector3 baseXz = GlobalPosition with { Y = 0f };
        return acXz.DistanceTo(baseXz) <= AirWingRules.Load().RecoveryCaptureRadiusM;
    }

    private int AllocateSpotIndex()
    {
        int cap = Mathf.Max(Settings.SpottedSlots, 1);
        for (int idx = 0; idx < cap; idx++)
        {
            bool used = false;
            foreach (var e in Roster)
                if (e.OccupiesSpottedSlot && e.SpotSlotIndex == idx) { used = true; break; }
            if (!used) return idx;
        }
        return 0;
    }

    private float ScaledTimer(float baseSec)
    {
        float scale = AirWingRules.EffectiveLogisticsTimeScale;
        float minSec = AirWingRules.Load().MinCycleTimerSec;
        return Mathf.Max(baseSec * scale, minSec);
    }

    private static string SanitizeNodeName(string s)
    {
        if (string.IsNullOrWhiteSpace(s)) return "Airframe";
        return s.Replace(' ', '_').Replace('/', '_').Replace(':', '_');
    }
}
