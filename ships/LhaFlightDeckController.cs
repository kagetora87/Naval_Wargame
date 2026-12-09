using System;
using System.Collections.Generic;
using Godot;
using NavalWargame.Aircraft;
using NavalWargame.Weapons.Doctrine;

namespace NavalWargame.Ships;

public enum LhaAircraftKind
{
    Mh60r,
    Mv22b,
    F35bStovl,
}

public enum LhaDeckSlotState
{
    StowedOnDeck,
    QueuedForLaunch,
    TaxiingToSpot,
    WarmingUp,
    OnSpotReady,
    StoRollingTakeoff,
    Launching,
    Airborne,
    InboundToPattern,
    FinalApproach,
    VlPortHoverSlideIn,
    VlVerticalDescent,
    RecoveringToSpot,
    TaxiingToStow,
    TaxiingToElevator,
    ElevatorDescending,
    InHangarRepair,
    ElevatorAscending,
}

/// <summary>
/// Real-world USS America (LHA-6) flight deck, spot, taxi-lane, and deck-edge elevator coordinator.
/// Binds directly to the rigged empties on <c>lha.gltf</c>:
///   - MV-22B Osprey: stows on <c>Park_Bow_S_1..7</c> (flush wheel offset +2.45 m), launches/recovers on heat-resistant <c>Spot_7</c> &amp; <c>Spot_9</c> (backup <c>Spot_5</c>).
///   - MH-60R Seahawk: stows on <c>Park_Street_1..5</c> (flush wheel offset 0.00 m), launches/recovers on <c>Spot_2</c> &amp; <c>Spot_4</c> (backup <c>Spot_6</c>, <c>Spot_8</c>).
///   - Future F-35B STOVL hook: reserves <c>Lane_STO_Start_Long/Mid/Short</c> -&gt; <c>Lane_STO_End</c> and heat-resistant <c>Spot_7</c>/<c>Spot_9</c>.
///   - Enforces single-file taxi mutex, pairwise separation, up to 2 simultaneous warm-up &amp; back-to-back launches,
///     and automatic elevator-to-hangar (<c>Elevator_P/S</c> -&gt; <c>Hangar_Park_1..10</c>) repair routing for damaged returnees.
/// </summary>
public partial class LhaFlightDeckController : Node, IFlightDeckController
{
    /// <summary>Exact measured wheel-bottom offsets so tires sit flush on Z=20.0 flight deck and Z=10.5 hangar deck.</summary>
    public const float Mv22WheelDeckOffsetY = 2.45f;
    public const float Mh60rWheelDeckOffsetY = 0.00f;
    public const float F35bWheelDeckOffsetY = 1.72f;
    public const int MaxConcurrentLaunches = 2;
    public const float WarmupDurationSec = 6.0f;
    public const float MinLaunchStaggerSec = 4.0f;
    public const float TaxiSpeedMps = 7.5f;
    public const float ElevatorCycleSec = 5.0f;

    public Ship Ship { get; set; }
    public Node World { get; set; }

    public sealed class DeckAircraftEntry
    {
        public string Callsign;
        public LhaAircraftKind Kind;
        public Node3D AircraftNode;
        public Helicopter Helo => AircraftNode as Helicopter;
        public Mv22Aircraft Osprey => AircraftNode as Mv22Aircraft;
        public F35bAircraft Lightning => AircraftNode as F35bAircraft;
        public float WheelOffsetY;
        public float ClearanceRadiusM;
        public string StowSpotName;
        public string ActiveSpotName;
        public string HangarBayName;
        public string AssignedElevator; // "P" or "S"
        public LhaDeckSlotState State = LhaDeckSlotState.StowedOnDeck;
        public bool AutoLaunchWhenReady;
        public bool IsDamaged;
        public Vector3 LocalPos;
        public float LocalYawRad;
        public float Fold01 = 1f;
        public float RotorRpm01;
        public float StovlDoors01;
        public float NozzleDeg;
        public float StoRollSpeed;
        public float StateTimer;
        public float ApproachHeadingDeg;
        public float ApproachSpeedMps;
        public float ApproachBankDeg;
        public float TouchdownBounceTimer;
        public float TurbulencePhase;
        public readonly Queue<Vector3> TaxiPath = new();
    }

    public readonly List<DeckAircraftEntry> Embarked = new();
    public readonly Dictionary<string, (Vector3 Pos, float YawRad)> Spots = new();
    public readonly Dictionary<string, (Vector3 Pos, float YawRad)> ParkSpots = new();
    public readonly Dictionary<string, (Vector3 Pos, float YawRad)> HangarBays = new();

    private readonly Dictionary<string, DeckAircraftEntry> _reservedSpots = new();
    private readonly Dictionary<string, DeckAircraftEntry> _reservedHangars = new();
    private readonly Dictionary<string, DeckAircraftEntry> _elevatorOwner = new();
    private readonly Dictionary<string, float> _elevatorSlide = new() { ["P"] = 0f, ["S"] = 0f };
    private DeckAircraftEntry _taxiMutexOwner;
    private float _launchStaggerCooldown;
    private readonly RandomNumberGenerator _rng = new();
    private Vector3 _stoStartMidLocal = new(-9.5f, 20.0f, 60.0f);
    private Vector3 _stoEndLocal = new(-9.5f, 20.0f, -128.5f);

    public string LastAlert { get; private set; } = "";
    private bool IsHighAlr => Ship != null && IsInstanceValid(Ship) && WarfareCommanderState.ForSide(Ship.Side).AcceptableRiskOverride;
    private static string TypeTagFor(DeckAircraftEntry e) => e.Kind switch
    {
        LhaAircraftKind.F35bStovl => "F-35B",
        LhaAircraftKind.Mv22b => "MV-22B",
        _ => "MH-60R",
    };

    private static readonly string[] Mv22LaunchSpots = { "Spot_9", "Spot_7", "Spot_5" };
    private static readonly string[] Mh60LaunchSpots = { "Spot_9", "Spot_8", "Spot_6", "Spot_4", "Spot_2" };
    private static readonly string[] F35bRecoverySpots = { "Spot_9", "Spot_7" };

    public int EmbarkedCount => Embarked.Count;

    public IReadOnlyList<FlightDeckAircraftInfo> GetEmbarkedAircraft()
    {
        var list = new List<FlightDeckAircraftInfo>(Embarked.Count);
        foreach (var e in Embarked)
        {
            string tag = e.Kind switch
            {
                LhaAircraftKind.F35bStovl => "F-35B",
                LhaAircraftKind.Mv22b => "MV-22B",
                _ => "MH-60R",
            };
            string status = e.State switch
            {
                LhaDeckSlotState.StowedOnDeck => $"STOWED ({e.StowSpotName})",
                LhaDeckSlotState.QueuedForLaunch => e.AutoLaunchWhenReady ? "QUEUED FOR LAUNCH" : "QUEUED FOR ROLL OUT",
                LhaDeckSlotState.TaxiingToSpot => e.Kind == LhaAircraftKind.F35bStovl ? "TAXIING TO STO TRAM LINE" : $"TAXIING TO {e.ActiveSpotName}",
                LhaDeckSlotState.WarmingUp => e.Kind == LhaAircraftKind.F35bStovl ? $"STOVL WARM-UP ({e.NozzleDeg:0}°)" : $"WARMING UP ({e.ActiveSpotName})",
                LhaDeckSlotState.OnSpotReady => e.IsDamaged
                    ? $"DAMAGED ON {e.ActiveSpotName} (SHUTDOWN TO REPAIR)"
                    : (e.Kind == LhaAircraftKind.F35bStovl ? $"HOT ON {e.ActiveSpotName ?? "STO TRAM LINE"}" : $"HOT ON {e.ActiveSpotName}"),
                LhaDeckSlotState.StoRollingTakeoff => $"STO ROLLING TAKEOFF ({e.StoRollSpeed * 1.94384f:0} kn)",
                LhaDeckSlotState.Launching => "LAUNCHING",
                LhaDeckSlotState.Airborne => e.Helo != null ? e.Helo.MissionStatus : (e.Lightning != null ? e.Lightning.MissionStatus : (e.Osprey != null ? e.Osprey.MissionStatus : "AIRBORNE")),
                LhaDeckSlotState.InboundToPattern => $"INBOUND TO RECOVERY PATTERN ({e.ActiveSpotName})",
                LhaDeckSlotState.FinalApproach => $"FINAL APPROACH -> {e.ActiveSpotName}",
                LhaDeckSlotState.VlPortHoverSlideIn => $"VL PORT SIDEWAYS SLIDE -> {e.ActiveSpotName}",
                LhaDeckSlotState.VlVerticalDescent => $"VL VERTICAL TOUCHDOWN ({e.ActiveSpotName})",
                LhaDeckSlotState.RecoveringToSpot => $"RECOVERING ({e.ActiveSpotName})",
                LhaDeckSlotState.TaxiingToStow => $"TAXIING TO STOW ({e.StowSpotName})",
                LhaDeckSlotState.TaxiingToElevator => $"DAMAGED · TAXIING TO ELEVATOR {e.AssignedElevator}",
                LhaDeckSlotState.ElevatorDescending => $"ELEVATOR {e.AssignedElevator} DESCENDING TO HANGAR",
                LhaDeckSlotState.InHangarRepair => $"IN HANGAR REPAIR ({e.HangarBayName ?? "BAY"})",
                LhaDeckSlotState.ElevatorAscending => $"ELEVATOR {e.AssignedElevator} ASCENDING TO DECK",
                _ => e.State.ToString(),
            };
            string fuel = e.Helo != null
                ? e.Helo.FuelReadout
                : (e.AircraftNode is Aircraft.Aircraft ac && ac.Fuel != null
                    ? $"FUEL {ac.Fuel.TotalFuelKg:0} kg"
                    : "FUEL 100%");
            string crewOrLoadout = e.Kind switch
            {
                LhaAircraftKind.F35bStovl => e.Lightning?.Loadout?.PylonWeaponName ?? $"{e.Lightning?.Aim120Ready ?? 4}x AIM-120D",
                LhaAircraftKind.Mv22b => "2 CREW · 24 PAX / EABO CARGO",
                _ => e.Helo != null ? $"{e.Helo.Settings.CrewCount} CREW · ASW / ASuW" : "MH-60R",
            };
            bool canRollOut = e.State == LhaDeckSlotState.StowedOnDeck && !e.IsDamaged;
            bool canLaunch = (e.State == LhaDeckSlotState.OnSpotReady || e.State == LhaDeckSlotState.StowedOnDeck) && !e.IsDamaged;
            bool canRecover = e.State == LhaDeckSlotState.Airborne;
            bool canStowOrRepair = e.State is LhaDeckSlotState.QueuedForLaunch or LhaDeckSlotState.OnSpotReady or LhaDeckSlotState.InHangarRepair;
            list.Add(new FlightDeckAircraftInfo(
                Key: e,
                Label: $"[{tag}] {e.Callsign}",
                TypeTag: tag,
                StatusText: status,
                FuelText: fuel,
                CrewOrLoadoutText: crewOrLoadout,
                CanRollOut: canRollOut,
                CanLaunch: canLaunch,
                CanRecover: canRecover,
                CanShutdownOrRepair: canStowOrRepair,
                IsAirborne: e.State == LhaDeckSlotState.Airborne,
                IsDamaged: e.IsDamaged,
                Helo: e.Helo,
                AircraftNode: e.AircraftNode));
        }
        return list;
    }

    public bool OrderRollOutOrPrep(object key) => key is DeckAircraftEntry e && RequestRollOutAndPrep(e);
    public bool OrderLaunch(object key) => key is DeckAircraftEntry e && RequestLaunch(e);
    public bool OrderRecover(object key) => key is DeckAircraftEntry e && RecoverAircraft(e);

    public bool OrderShutdownOrRepair(object key)
    {
        if (key is not DeckAircraftEntry e) return false;
        if (e.State == LhaDeckSlotState.InHangarRepair)
            return CompleteHangarRepair(e);
        if (e.State == LhaDeckSlotState.QueuedForLaunch)
        {
            e.AutoLaunchWhenReady = false;
            e.State = LhaDeckSlotState.StowedOnDeck;
            return true;
        }
        if (e.State == LhaDeckSlotState.OnSpotReady)
        {
            e.AutoLaunchWhenReady = false;
            e.StateTimer = 1.0f;
            e.State = LhaDeckSlotState.RecoveringToSpot;
            return true;
        }
        return false;
    }

    public int ActiveLaunchCount
    {
        get
        {
            int n = 0;
            foreach (var e in Embarked)
                if (e.State is LhaDeckSlotState.TaxiingToSpot or LhaDeckSlotState.WarmingUp or LhaDeckSlotState.OnSpotReady or LhaDeckSlotState.StoRollingTakeoff or LhaDeckSlotState.Launching)
                    n++;
            return n;
        }
    }

    public override void _Ready()
    {
        Ship ??= GetParent() as Ship;
        World ??= Ship?.GetParent() ?? GetTree()?.CurrentScene;
        if (Ship == null) return;

        DiscoverDeckGeometry();
        EmbarkDefaultAirDetachment();
    }

    private void DiscoverDeckGeometry()
    {
        var model = Ship?.Rig?.Model as Node3D;
        if (model == null) return;

        Transform3D inv = model.GlobalTransform.AffineInverse();
        void AddIfFound(Dictionary<string, (Vector3, float)> dst, string name, float fallbackYaw = 0f)
        {
            if (model.FindChild(name, true, false) is Node3D n)
            {
                Transform3D local = inv * n.GlobalTransform;
                Vector3 fwd = -local.Basis.Z;
                float yaw = fwd.LengthSquared() > 1e-4f ? Mathf.Atan2(-fwd.X, -fwd.Z) : fallbackYaw;
                dst[name] = (local.Origin, yaw);
            }
        }

        for (int i = 1; i <= 9; i++) AddIfFound(Spots, $"Spot_{i}");
        for (int i = 1; i <= 7; i++) AddIfFound(ParkSpots, $"Park_Bow_S_{i}", Mathf.DegToRad(90f));
        for (int i = 1; i <= 5; i++) AddIfFound(ParkSpots, $"Park_Street_{i}", 0f);
        for (int i = 1; i <= 4; i++) AddIfFound(ParkSpots, $"Park_Aft_S_{i}", Mathf.DegToRad(15f));
        for (int i = 1; i <= 10; i++) AddIfFound(HangarBays, $"Hangar_Park_{i}", 0f);
        if (model.FindChild("Lane_STO_Start_Mid", true, false) is Node3D stoStart)
            _stoStartMidLocal = (inv * stoStart.GlobalTransform).Origin;
        if (model.FindChild("Lane_STO_End", true, false) is Node3D stoEnd)
            _stoEndLocal = (inv * stoEnd.GlobalTransform).Origin;
    }

    private void EmbarkDefaultAirDetachment()
    {
        if (World == null || Ship == null) return;

        // 2x MV-22B Ospreys stowed folded on starboard bow row (Park_Bow_S_1, Park_Bow_S_3)
        SpawnEmbarkedMv22("VMM-263 Osprey 1", "Park_Bow_S_1");
        SpawnEmbarkedMv22("VMM-263 Osprey 2", "Park_Bow_S_3");

        // 2x F-35B Lightning II stowed on starboard bow row (Park_Bow_S_5, Park_Bow_S_7)
        SpawnEmbarkedF35b("VMFA-121 Lightning 1", "Park_Bow_S_5", "res://aircraft/loadouts/f35b_cap.tres");
        SpawnEmbarkedF35b("VMFA-121 Lightning 2", "Park_Bow_S_7", "res://aircraft/loadouts/f35b_maritime_strike.tres");

        // 2x MH-60R Seahawks stowed folded along island street (Park_Street_1, Park_Street_3)
        SpawnEmbarkedMh60r("HSM-71 Seahawk 1", "Park_Street_1");
        SpawnEmbarkedMh60r("HSM-71 Seahawk 2", "Park_Street_3");
    }

    private void SpawnEmbarkedF35b(string callsign, string parkName, string loadoutPath)
    {
        var (pos, yaw) = GetParkPose(parkName, new Vector3(10.5f, 20.0f, -65f), Mathf.DegToRad(90f));
        var f35 = new F35bAircraft
        {
            Name = callsign,
            Side = Ship.Side,
            DeckControlled = true,
            LoadoutPath = loadoutPath,
        };
        World.AddChild(f35);

        var entry = new DeckAircraftEntry
        {
            Callsign = callsign,
            Kind = LhaAircraftKind.F35bStovl,
            AircraftNode = f35,
            WheelOffsetY = F35bWheelDeckOffsetY,
            ClearanceRadiusM = 11.0f,
            StowSpotName = parkName,
            State = LhaDeckSlotState.StowedOnDeck,
            LocalPos = pos with { Y = pos.Y + F35bWheelDeckOffsetY },
            LocalYawRad = yaw,
            Fold01 = 0f,
            RotorRpm01 = 0f,
            StovlDoors01 = 0f,
            NozzleDeg = 0f,
        };
        Embarked.Add(entry);
        ApplyEntryPose(entry);
    }

    private void SpawnEmbarkedMv22(string callsign, string parkName)
    {
        var (pos, yaw) = GetParkPose(parkName, new Vector3(10.5f, 20.0f, -95f), Mathf.DegToRad(90f));
        var mv22 = new Mv22Aircraft
        {
            Name = callsign,
            Side = Ship.Side,
            StartInHover = true,
            DeckControlled = true,
        };
        World.AddChild(mv22);

        var entry = new DeckAircraftEntry
        {
            Callsign = callsign,
            Kind = LhaAircraftKind.Mv22b,
            AircraftNode = mv22,
            WheelOffsetY = Mv22WheelDeckOffsetY,
            ClearanceRadiusM = 15.0f,
            StowSpotName = parkName,
            State = LhaDeckSlotState.StowedOnDeck,
            LocalPos = pos with { Y = pos.Y + Mv22WheelDeckOffsetY },
            LocalYawRad = yaw,
            Fold01 = 1f,
            RotorRpm01 = 0f,
        };
        Embarked.Add(entry);
        ApplyEntryPose(entry);
    }

    private void SpawnEmbarkedMh60r(string callsign, string parkName)
    {
        var (pos, yaw) = GetParkPose(parkName, new Vector3(5.5f, 20.0f, 0f), 0f);
        var helo = new Helicopter
        {
            Name = callsign,
            HostShip = Ship,
            World = World,
            Side = Ship.Side,
            ExternalDeckControlled = true,
        };
        Ship.EmbarkedHelos.Add(helo);
        World.AddChild(helo);

        var entry = new DeckAircraftEntry
        {
            Callsign = callsign,
            Kind = LhaAircraftKind.Mh60r,
            AircraftNode = helo,
            WheelOffsetY = Mh60rWheelDeckOffsetY,
            ClearanceRadiusM = 11.0f,
            StowSpotName = parkName,
            State = LhaDeckSlotState.StowedOnDeck,
            LocalPos = pos with { Y = pos.Y + Mh60rWheelDeckOffsetY },
            LocalYawRad = yaw,
            Fold01 = 1f,
            RotorRpm01 = 0f,
        };
        Embarked.Add(entry);
        ApplyEntryPose(entry);
    }

    private (Vector3 Pos, float YawRad) GetParkPose(string name, Vector3 fallbackPos, float fallbackYaw)
    {
        if (ParkSpots.TryGetValue(name, out var p)) return p;
        return (fallbackPos, fallbackYaw);
    }

    /// <summary>Future F-35B STOVL hook: reserves a free heat-resistant vertical landing spot (Spot_7 or Spot_9).</summary>
    public bool TryReserveF35bRecoverySpot(out string spotName, out Vector3 localPos)
    {
        foreach (string s in F35bRecoverySpots)
        {
            if (!_reservedSpots.ContainsKey(s) && Spots.TryGetValue(s, out var pose))
            {
                spotName = s;
                localPos = pose.Pos;
                return true;
            }
        }
        spotName = "";
        localPos = Vector3.Zero;
        return false;
    }

    /// <summary>Rolls out and warms up an embarked aircraft onto the furthest-out free spot, then holds ready (does NOT auto-launch).</summary>
    public bool RequestRollOutAndPrep(DeckAircraftEntry entry)
    {
        if (entry == null || entry.IsDamaged) return false;
        if (!Hulls.ShipSystemEffects.IsFlightDeckUp(Ship))
        {
            LastAlert = "FLIGHT DECK DAMAGED — ROLL OUT LOCKED OUT.";
            return false;
        }
        if (entry.State != LhaDeckSlotState.StowedOnDeck) return false;
        entry.AutoLaunchWhenReady = false;
        entry.State = LhaDeckSlotState.QueuedForLaunch;
        return true;
    }

    /// <summary>Launches an aircraft that is ready on spot, or queues rollout + warm-up + launch if stowed.</summary>
    public bool RequestLaunch(DeckAircraftEntry entry)
    {
        if (entry == null || entry.IsDamaged) return false;
        if (!Hulls.ShipSystemEffects.IsFlightDeckUp(Ship))
        {
            LastAlert = "FLIGHT DECK DAMAGED — LAUNCHES LOCKED OUT.";
            return false;
        }
        if (entry.State == LhaDeckSlotState.OnSpotReady)
        {
            entry.AutoLaunchWhenReady = true;
            return true;
        }
        if (entry.State == LhaDeckSlotState.WarmingUp || entry.State == LhaDeckSlotState.TaxiingToSpot || entry.State == LhaDeckSlotState.QueuedForLaunch)
        {
            entry.AutoLaunchWhenReady = true;
            return true;
        }
        if (entry.State != LhaDeckSlotState.StowedOnDeck) return false;
        entry.AutoLaunchWhenReady = true;
        entry.State = LhaDeckSlotState.QueuedForLaunch;
        return true;
    }

    /// <summary>Marks an aircraft as damaged so upon recovery it routes to an elevator and into the hangar bay for repair.</summary>
    public void MarkDamaged(DeckAircraftEntry entry, bool damaged = true)
    {
        if (entry == null) return;
        entry.IsDamaged = damaged;
        if (entry.Helo != null) entry.Helo.IsDamaged = damaged;
        if (entry.Osprey != null) entry.Osprey.IsDamaged = damaged;
        if (entry.Lightning != null) entry.Lightning.IsDamaged = damaged;
    }

    /// <summary>
    /// Orders an airborne aircraft to fly a real astern recovery pattern and final approach back to its reserved spot
    /// (zero teleporting; F-35B flies to port-side stern hover then slides sideways onto Spot 9/7).
    /// </summary>
    public bool RecoverAircraft(DeckAircraftEntry entry)
    {
        if (entry == null || entry.State != LhaDeckSlotState.Airborne) return false;
        string spot = ReserveFreeLaunchSpot(entry);
        if (string.IsNullOrEmpty(spot)) return false;

        entry.ActiveSpotName = spot;
        // Take smooth airborne approach guidance from the aircraft's CURRENT airborne world position & heading (ZERO teleport / ZERO snap!)
        if (entry.Helo != null)
        {
            entry.Helo.MoveWaypoints.Clear();
            entry.Helo.ExternalDeckControlled = true;
            entry.ApproachHeadingDeg = entry.Helo.HeadingDeg;
            entry.ApproachSpeedMps = Mathf.Max(entry.Helo.Speed, 20f);
        }
        else if (entry.Osprey != null)
        {
            entry.Osprey.DeckControlled = true;
            entry.ApproachHeadingDeg = entry.Osprey.HeadingDeg;
            entry.ApproachSpeedMps = Mathf.Max(entry.Osprey.Speed, 25f);
        }
        else if (entry.Lightning != null)
        {
            entry.Lightning.DeckControlled = true;
            entry.ApproachHeadingDeg = entry.Lightning.HeadingDeg;
            entry.ApproachSpeedMps = Mathf.Max(entry.Lightning.Speed, 65f);
        }
        entry.ApproachBankDeg = 0f;
        Vector3 acPos = entry.AircraftNode.GlobalPosition;
        float distToShip = new Vector2(acPos.X - Ship.GlobalPosition.X, acPos.Z - Ship.GlobalPosition.Z).Length();
        // Always route through the astern-port pattern gate unless already well aft of the ship and lined up
        Vector3 fwd = Ship.Forward with { Y = 0f };
        if (fwd.LengthSquared() < 0.01f) fwd = Vector3.Forward;
        float aftDot = (acPos - Ship.GlobalPosition).Dot(-fwd);
        entry.State = (distToShip > 950f || aftDot < 250f) ? LhaDeckSlotState.InboundToPattern : LhaDeckSlotState.FinalApproach;
        return true;
    }

    /// <summary>Hook for completing hangar bay repairs and raising the aircraft back to the flight deck.</summary>
    public bool CompleteHangarRepair(DeckAircraftEntry entry)
    {
        if (entry == null || entry.State != LhaDeckSlotState.InHangarRepair) return false;
        string elev = ReserveFreeElevator(entry);
        if (string.IsNullOrEmpty(elev)) return false;
        entry.IsDamaged = false;
        if (entry.Helo != null) entry.Helo.IsDamaged = false;
        if (entry.Osprey != null) entry.Osprey.IsDamaged = false;
        if (entry.Lightning != null) entry.Lightning.IsDamaged = false;
        if (!string.IsNullOrEmpty(entry.HangarBayName))
        {
            _reservedHangars.Remove(entry.HangarBayName);
            entry.HangarBayName = null;
        }
        entry.AssignedElevator = elev;
        entry.State = LhaDeckSlotState.ElevatorAscending;
        entry.StateTimer = 0f;
        return true;
    }

    private string ReserveFreeLaunchSpot(DeckAircraftEntry entry)
    {
        string[] list = entry.Kind switch
        {
            LhaAircraftKind.Mv22b => Mv22LaunchSpots,
            LhaAircraftKind.F35bStovl => F35bRecoverySpots,
            _ => Mh60LaunchSpots,
        };
        foreach (string s in list)
        {
            if (!_reservedSpots.ContainsKey(s) && Spots.ContainsKey(s))
            {
                _reservedSpots[s] = entry;
                return s;
            }
        }
        return null;
    }

    private string ReserveFreeElevator(DeckAircraftEntry entry)
    {
        foreach (string side in new[] { "P", "S" })
        {
            if (!Hulls.ShipSystemEffects.IsElevatorUp(Ship, side)) continue;
            if (!_elevatorOwner.ContainsKey(side))
            {
                _elevatorOwner[side] = entry;
                return side;
            }
        }
        if (!Hulls.ShipSystemEffects.IsElevatorUp(Ship, "P") && !Hulls.ShipSystemEffects.IsElevatorUp(Ship, "S"))
            LastAlert = "AIRCRAFT ELEVATORS DESTROYED — HANGAR ACCESS UNAVAILABLE.";
        return null;
    }

    private string ReserveFreeHangarBay(DeckAircraftEntry entry)
    {
        for (int i = 1; i <= 10; i++)
        {
            string bay = $"Hangar_Park_{i}";
            if (!_reservedHangars.ContainsKey(bay) && HangarBays.ContainsKey(bay))
            {
                _reservedHangars[bay] = entry;
                return bay;
            }
        }
        return null;
    }

    public override void _Process(double delta)
    {
        if (Ship == null || !IsInstanceValid(Ship) || Ship.Sunk) return;
        float dt = (float)delta;
        if (_launchStaggerCooldown > 0f) _launchStaggerCooldown = Mathf.Max(0f, _launchStaggerCooldown - dt);

        foreach (var e in Embarked)
        {
            if (e.AircraftNode == null || !IsInstanceValid(e.AircraftNode)) continue;
            StepEntry(e, dt);
            if (e.State is not (LhaDeckSlotState.Airborne or LhaDeckSlotState.InboundToPattern or LhaDeckSlotState.FinalApproach))
                ApplyEntryPose(e);
        }
    }

    private void StepEntry(DeckAircraftEntry e, float dt)
    {
        switch (e.State)
        {
            case LhaDeckSlotState.StowedOnDeck:
                e.Fold01 = Mathf.MoveToward(e.Fold01, 1f, dt * 0.5f);
                e.RotorRpm01 = Mathf.MoveToward(e.RotorRpm01, 0f, dt * 0.5f);
                break;

            case LhaDeckSlotState.QueuedForLaunch:
                if (ActiveLaunchCount >= MaxConcurrentLaunches) break;
                if (_taxiMutexOwner != null && _taxiMutexOwner != e) break;
                string spot = ReserveFreeLaunchSpot(e);
                if (string.IsNullOrEmpty(spot)) break;
                e.ActiveSpotName = spot;
                _taxiMutexOwner = e;
                Vector3 targetLaunchPos = e.Kind == LhaAircraftKind.F35bStovl ? _stoStartMidLocal : Spots[spot].Pos;
                BuildDeckTaxiPath(e, targetLaunchPos);
                e.State = LhaDeckSlotState.TaxiingToSpot;
                break;

            case LhaDeckSlotState.TaxiingToSpot:
                if (StepTaxi(e, dt))
                {
                    if (_taxiMutexOwner == e) _taxiMutexOwner = null;
                    e.LocalYawRad = e.Kind == LhaAircraftKind.F35bStovl ? 0f : Spots[e.ActiveSpotName].YawRad;
                    e.State = LhaDeckSlotState.WarmingUp;
                    e.StateTimer = WarmupDurationSec;
                }
                break;

            case LhaDeckSlotState.WarmingUp:
                if (e.Kind == LhaAircraftKind.F35bStovl)
                {
                    var fs = e.Lightning?.FighterSettings ?? F35bSettings.Load();
                    e.StovlDoors01 = Mathf.MoveToward(e.StovlDoors01, 1f, dt * 0.55f);
                    e.NozzleDeg = Mathf.MoveToward(e.NozzleDeg, fs.StoNozzleDeg, dt * 25f);
                    e.RotorRpm01 = Mathf.MoveToward(e.RotorRpm01, 1f, dt * 0.45f);
                    e.StateTimer -= dt;
                    if (e.StateTimer <= 0f && e.StovlDoors01 >= 0.98f)
                        e.State = LhaDeckSlotState.OnSpotReady;
                    break;
                }
                e.Fold01 = Mathf.MoveToward(e.Fold01, 0f, dt * 0.45f);
                e.RotorRpm01 = Mathf.MoveToward(e.RotorRpm01, 1f, dt * 0.35f);
                e.StateTimer -= dt;
                if (e.StateTimer <= 0f && e.Fold01 <= 0.02f && e.RotorRpm01 >= 0.98f)
                    e.State = LhaDeckSlotState.OnSpotReady;
                break;

            case LhaDeckSlotState.OnSpotReady:
                // Hold hot & ready on active spot until the player explicitly orders LAUNCH (or AutoLaunchWhenReady is true)
                e.RotorRpm01 = 1f;
                if (e.TouchdownBounceTimer > 0f)
                    e.TouchdownBounceTimer = Mathf.Max(0f, e.TouchdownBounceTimer - dt);

                if (e.AutoLaunchWhenReady)
                {
                    var launchWind = FlightDeckWind.EvaluateForPlatform(Ship, TypeTagFor(e), e.Helo?.Settings);
                    if (launchWind.IsExtremelyDangerous && !IsHighAlr)
                    {
                        e.AutoLaunchWhenReady = false;
                        LastAlert = $"{e.Callsign}: LAUNCH HELD — DANGEROUS WINDS ({launchWind.BowSideText}, {launchWind.RelSpeedKn:0} kn). Turn into wind or enable High ALR.";
                        break;
                    }
                    if (e.Kind == LhaAircraftKind.F35bStovl)
                    {
                        var fs = e.Lightning?.FighterSettings ?? F35bSettings.Load();
                        e.StovlDoors01 = Mathf.MoveToward(e.StovlDoors01, 1f, dt * 0.65f);
                        e.NozzleDeg = Mathf.MoveToward(e.NozzleDeg, fs.StoNozzleDeg, dt * 35f);
                        if (e.StovlDoors01 < 0.96f || Mathf.Abs(e.NozzleDeg - fs.StoNozzleDeg) > 3f)
                            break;
                    }
                    if (_launchStaggerCooldown <= 0f)
                    {
                        _launchStaggerCooldown = MinLaunchStaggerSec;
                        e.AutoLaunchWhenReady = false;
                        if (!launchWind.InEnvelope)
                        {
                            LastAlert = $"{e.Callsign}: HIGH-ALR LAUNCH OUTSIDE WIND ENVELOPE ({launchWind.BowSideText}, {launchWind.RelSpeedKn:0} kn)!";
                            if (launchWind.IsExtremelyDangerous && _rng.Randf() < 0.25f)
                            {
                                MarkDamaged(e, true);
                                LastAlert = $"{e.Callsign}: DAMAGED ON HIGH-ALR OUT-OF-ENVELOPE LAUNCH!";
                            }
                        }
                        if (e.Kind == LhaAircraftKind.F35bStovl)
                        {
                            e.StoRollSpeed = 4f;
                            e.State = LhaDeckSlotState.StoRollingTakeoff;
                        }
                        else
                        {
                            e.State = LhaDeckSlotState.Launching;
                            LaunchNow(e);
                        }
                    }
                }
                else if (e.Kind == LhaAircraftKind.F35bStovl)
                {
                    // Return F-35B nozzle horizontal (0°) and close lift-fan doors while idling hot on spot after landing
                    e.NozzleDeg = Mathf.MoveToward(e.NozzleDeg, 0f, dt * 35f);
                    e.StovlDoors01 = Mathf.MoveToward(e.StovlDoors01, 0f, dt * 0.55f);
                }
                break;

            case LhaDeckSlotState.StoRollingTakeoff:
            {
                var fs = e.Lightning?.FighterSettings ?? F35bSettings.Load();
                e.StoRollSpeed = Mathf.Min(e.StoRollSpeed + fs.StoRollAccel * dt, fs.StoLiftoffSpeed);
                e.LocalPos = new Vector3(_stoEndLocal.X, _stoEndLocal.Y + e.WheelOffsetY, e.LocalPos.Z - e.StoRollSpeed * dt);
                e.LocalYawRad = 0f;
                e.RotorRpm01 = 1f;
                if (e.LocalPos.Z <= _stoEndLocal.Z + 2f)
                {
                    e.State = LhaDeckSlotState.Launching;
                    LaunchNow(e);
                }
                break;
            }

            case LhaDeckSlotState.InboundToPattern:
            {
                // Smooth rate-limited turn & flight to astern-port approach gate (~1,100 m astern, 240 m port, 130 m alt)
                Vector3 fwd = Ship.Forward with { Y = 0f };
                if (fwd.LengthSquared() < 0.01f) fwd = Vector3.Forward;
                Vector3 port = new(-fwd.Z, 0f, fwd.X);
                Vector3 gateWorld = Ship.GlobalPosition - fwd * 1100f + port * 240f + Vector3.Up * 130f;
                float patternSpd = e.Kind switch
                {
                    LhaAircraftKind.F35bStovl => 125f,
                    LhaAircraftKind.Mv22b => 72f,
                    _ => 52f,
                };
                StepAirborneApproach(e, gateWorld, targetSpeedMps: patternSpd, finalHoverMode: false, dt);
                float dGate = new Vector2(e.AircraftNode.GlobalPosition.X - gateWorld.X, e.AircraftNode.GlobalPosition.Z - gateWorld.Z).Length();
                if (dGate <= 260f)
                    e.State = LhaDeckSlotState.FinalApproach;
                break;
            }

            case LhaDeckSlotState.FinalApproach:
            {
                // Smooth velocity-matched glidepath from astern gate into the ship's live moving hover handoff point (ZERO teleport / ZERO snap!)
                var (sp, sy) = Spots[e.ActiveSpotName];
                var fs = e.Kind == LhaAircraftKind.F35bStovl ? (e.Lightning?.FighterSettings ?? F35bSettings.Load()) : null;
                Vector3 handoffLocal = e.Kind == LhaAircraftKind.F35bStovl
                    ? new Vector3(fs.VlPortHoverOffsetX, sp.Y + fs.VlHoverHeightAboveDeck + e.WheelOffsetY, sp.Z)
                    : new Vector3(sp.X, sp.Y + 12.0f + e.WheelOffsetY, sp.Z);
                var hostModel = (Node3D)Ship.Rig?.Model ?? Ship;
                Vector3 handoffWorld = hostModel.GlobalTransform * handoffLocal;
                float dist = e.AircraftNode.GlobalPosition.DistanceTo(handoffWorld);
                float horizDist = new Vector2(e.AircraftNode.GlobalPosition.X - handoffWorld.X, e.AircraftNode.GlobalPosition.Z - handoffWorld.Z).Length();

                // ALR Wind-Envelope Wave-Off: if winds are extremely dangerous and ALR is NOT elevated, wave off & orbit until ship turns into wind!
                var recWind = FlightDeckWind.EvaluateForPlatform(Ship, TypeTagFor(e), e.Helo?.Settings);
                if (horizDist <= 380f && recWind.IsExtremelyDangerous && !IsHighAlr)
                {
                    WaveOffToOrbit(e, recWind);
                    break;
                }

                float maxFinalSpd = e.Kind == LhaAircraftKind.F35bStovl ? 75f : 44f;
                float approachSpd = Mathf.Clamp(horizDist * 0.14f, 4.5f, maxFinalSpd);
                bool readyForHoverCapture = horizDist <= 160f && Mathf.Abs(e.AircraftNode.GlobalPosition.Y - handoffWorld.Y) <= 140f;
                StepAirborneApproach(e, handoffWorld, targetSpeedMps: approachSpd, finalHoverMode: readyForHoverCapture, dt);

                // Check smooth arrival & alignment (no 18 m pop!)
                float targetShipHdg = e.Kind == LhaAircraftKind.F35bStovl ? Ship.CurrentHeadingDeg : Mathf.PosMod(Ship.CurrentHeadingDeg - Mathf.RadToDeg(sy), 360f);
                float hdgErr = Mathf.Abs(Mathf.PosMod(targetShipHdg - e.ApproachHeadingDeg + 180f, 360f) - 180f);
                bool rigReady = e.Osprey == null || e.Osprey.NacelleTilt01 <= 0.15f;
                if (dist <= 2.2f && hdgErr <= 8f && rigReady)
                {
                    // Seamless handoff from exact current world position into ship-local coordinates (0.0 m pop)
                    e.LocalPos = hostModel.GlobalTransform.AffineInverse() * e.AircraftNode.GlobalPosition;
                    e.LocalYawRad = Mathf.DegToRad(Mathf.PosMod(Ship.CurrentHeadingDeg - e.ApproachHeadingDeg + 180f, 360f) - 180f);
                    if (e.Kind == LhaAircraftKind.F35bStovl)
                    {
                        e.StovlDoors01 = 1f;
                        e.NozzleDeg = fs.VlNozzleDeg;
                        e.RotorRpm01 = 0.85f;
                        if (e.Lightning != null) e.Lightning.DeckControlled = true;
                        e.State = LhaDeckSlotState.VlPortHoverSlideIn;
                    }
                    else
                    {
                        e.Fold01 = 0f;
                        e.RotorRpm01 = 0.85f;
                        if (e.Helo != null) e.Helo.ExternalDeckControlled = true;
                        if (e.Osprey != null) e.Osprey.DeckControlled = true;
                        e.State = LhaDeckSlotState.VlVerticalDescent;
                    }
                }
                break;
            }

            case LhaDeckSlotState.VlPortHoverSlideIn:
            {
                // Sideways lateral slide from port off-deck hover onto Spot 7 / Spot 9 (nose stays pointed forward!)
                var fs = e.Lightning?.FighterSettings ?? F35bSettings.Load();
                var (sp, _) = Spots[e.ActiveSpotName];
                e.LocalYawRad = Mathf.MoveToward(e.LocalYawRad, 0f, dt * 1.2f);
                e.StovlDoors01 = 1f;
                e.NozzleDeg = Mathf.MoveToward(e.NozzleDeg, fs.VlNozzleDeg, dt * 35f);
                e.RotorRpm01 = 0.85f;
                Vector3 targetHover = new(sp.X, sp.Y + fs.VlHoverHeightAboveDeck + e.WheelOffsetY, sp.Z);
                e.LocalPos = e.LocalPos.MoveToward(targetHover, fs.VlSlideSpeed * dt);
                if (e.LocalPos.DistanceTo(targetHover) <= 0.15f)
                    e.State = LhaDeckSlotState.VlVerticalDescent;
                break;
            }

            case LhaDeckSlotState.VlVerticalDescent:
            {
                var (sp, sy) = Spots[e.ActiveSpotName];
                float targetY = sp.Y + e.WheelOffsetY;
                float targetYaw = e.Kind == LhaAircraftKind.F35bStovl ? 0f : sy;
                var descWind = FlightDeckWind.EvaluateForPlatform(Ship, TypeTagFor(e), e.Helo?.Settings);
                float descentSpd = e.Kind == LhaAircraftKind.F35bStovl ? (e.Lightning?.FighterSettings ?? F35bSettings.Load()).VlDescentSpeed : 3.0f;
                float turbX = 0f;
                if (!descWind.InEnvelope)
                {
                    e.TurbulencePhase += dt * 7.5f;
                    turbX = Mathf.Sin(e.TurbulencePhase) * (descWind.IsExtremelyDangerous ? 1.15f : 0.45f);
                    descentSpd *= 0.65f;
                }
                Vector3 targetTouchdown = new(sp.X + turbX, targetY, sp.Z);
                e.LocalPos = e.LocalPos.MoveToward(targetTouchdown, descentSpd * dt);
                e.LocalYawRad = Mathf.MoveToward(e.LocalYawRad, targetYaw, dt * 1.2f);
                if (e.Kind == LhaAircraftKind.F35bStovl)
                {
                    e.StovlDoors01 = 1f;
                    e.NozzleDeg = (e.Lightning?.FighterSettings ?? F35bSettings.Load()).VlNozzleDeg;
                }
                e.RotorRpm01 = 0.80f;
                if (Mathf.Abs(e.LocalPos.Y - targetY) <= 0.06f)
                {
                    // Touchdown! Trigger crisp damped oleo-strut landing bounce & hold hot on active spot (OnSpotReady);
                    // player explicitly orders SHUTDOWN / STOW (or SHUTDOWN / REPAIR if damaged).
                    e.LocalPos = new Vector3(sp.X, targetY, sp.Z);
                    e.LocalYawRad = targetYaw;
                    e.AutoLaunchWhenReady = false;
                    e.RotorRpm01 = 1f;
                    e.TouchdownBounceTimer = 0.40f;
                    e.State = LhaDeckSlotState.OnSpotReady;

                    if (!descWind.InEnvelope)
                    {
                        float dmgChance = descWind.IsExtremelyDangerous ? 0.65f : 0.25f;
                        if (_rng.Randf() < dmgChance)
                        {
                            MarkDamaged(e, true);
                            LastAlert = $"{e.Callsign}: HARD LANDING IN OUT-OF-ENVELOPE WINDS ({descWind.BowSideText}, {descWind.RelSpeedKn:0} kn) — DAMAGED! Order Shutdown & Repair.";
                        }
                        else
                        {
                            LastAlert = $"{e.Callsign}: Rough touchdown outside wind envelope — hot on {e.ActiveSpotName}.";
                        }
                    }
                    else
                    {
                        LastAlert = $"{e.Callsign}: Recovered safely on {e.ActiveSpotName} — idling hot.";
                    }
                }
                break;
            }

            case LhaDeckSlotState.RecoveringToSpot:
                e.RotorRpm01 = Mathf.MoveToward(e.RotorRpm01, 0f, dt * 0.45f);
                if (e.Kind == LhaAircraftKind.F35bStovl)
                {
                    e.StovlDoors01 = Mathf.MoveToward(e.StovlDoors01, 0f, dt * 0.65f);
                    e.NozzleDeg = Mathf.MoveToward(e.NozzleDeg, 0f, dt * 45f);
                    e.Fold01 = 1f; // F-35B has no wing fold; ready once STOVL doors close
                }
                else
                {
                    e.Fold01 = Mathf.MoveToward(e.Fold01, 1f, dt * 0.45f);
                }
                e.StateTimer -= dt;
                if (e.StateTimer <= 0f && e.Fold01 >= 0.95f && e.StovlDoors01 <= 0.05f)
                {
                    if (e.IsDamaged)
                    {
                        if (_taxiMutexOwner != null && _taxiMutexOwner != e) break;
                        string elev = ReserveFreeElevator(e);
                        if (string.IsNullOrEmpty(elev)) break;
                        e.AssignedElevator = elev;
                        _taxiMutexOwner = e;
                        Vector3 elevPos = GetElevatorAttachLocal(elev);
                        BuildDeckTaxiPath(e, elevPos);
                        ReleaseActiveSpot(e);
                        e.State = LhaDeckSlotState.TaxiingToElevator;
                    }
                    else
                    {
                        if (_taxiMutexOwner != null && _taxiMutexOwner != e) break;
                        _taxiMutexOwner = e;
                        var (stowPos, _) = GetParkPose(e.StowSpotName, e.LocalPos, 0f);
                        BuildDeckTaxiPath(e, stowPos);
                        ReleaseActiveSpot(e);
                        e.State = LhaDeckSlotState.TaxiingToStow;
                    }
                }
                break;

            case LhaDeckSlotState.TaxiingToStow:
                if (StepTaxi(e, dt))
                {
                    if (_taxiMutexOwner == e) _taxiMutexOwner = null;
                    var (_, yaw) = GetParkPose(e.StowSpotName, e.LocalPos, 0f);
                    e.LocalYawRad = yaw;
                    e.State = LhaDeckSlotState.StowedOnDeck;
                }
                break;

            case LhaDeckSlotState.TaxiingToElevator:
                if (StepTaxi(e, dt))
                {
                    if (_taxiMutexOwner == e) _taxiMutexOwner = null;
                    e.State = LhaDeckSlotState.ElevatorDescending;
                    e.StateTimer = 0f;
                }
                break;

            case LhaDeckSlotState.ElevatorDescending:
            {
                string side = e.AssignedElevator ?? "P";
                float sVal = Mathf.MoveToward(_elevatorSlide[side], 1f, dt / ElevatorCycleSec);
                SetElevatorRig(side, sVal);
                Vector3 attach = GetElevatorAttachLocal(side);
                e.LocalPos = attach with { Y = attach.Y + e.WheelOffsetY };
                if (sVal >= 0.999f)
                {
                    string bay = ReserveFreeHangarBay(e);
                    e.HangarBayName = bay;
                    if (!string.IsNullOrEmpty(bay) && HangarBays.TryGetValue(bay, out var bp))
                    {
                        e.LocalPos = bp.Pos with { Y = bp.Pos.Y + e.WheelOffsetY };
                        e.LocalYawRad = bp.YawRad;
                    }
                    _elevatorOwner.Remove(side);
                    e.AssignedElevator = null;
                    e.State = LhaDeckSlotState.InHangarRepair;
                }
                break;
            }

            case LhaDeckSlotState.ElevatorAscending:
            {
                string side = e.AssignedElevator ?? "P";
                float sVal = Mathf.MoveToward(_elevatorSlide[side], 0f, dt / ElevatorCycleSec);
                SetElevatorRig(side, sVal);
                Vector3 attach = GetElevatorAttachLocal(side);
                e.LocalPos = attach with { Y = attach.Y + e.WheelOffsetY };
                if (sVal <= 0.001f)
                {
                    _elevatorOwner.Remove(side);
                    e.AssignedElevator = null;
                    var (stowPos, stowYaw) = GetParkPose(e.StowSpotName, attach, 0f);
                    e.LocalPos = stowPos with { Y = stowPos.Y + e.WheelOffsetY };
                    e.LocalYawRad = stowYaw;
                    e.State = LhaDeckSlotState.StowedOnDeck;
                }
                break;
            }
        }
    }

    private void StepAirborneApproach(DeckAircraftEntry e, Vector3 targetWorld, float targetSpeedMps, bool finalHoverMode, float dt)
    {
        var node = e.AircraftNode;
        if (node == null || !IsInstanceValid(node)) return;
        Vector3 pos = node.GlobalPosition;
        Vector3 to = targetWorld - pos;
        float dist = to.Length();
        Vector3 flatTo = to with { Y = 0f };
        float horizDist = flatTo.Length();
        float distToShip = new Vector2(pos.X - Ship.GlobalPosition.X, pos.Z - Ship.GlobalPosition.Z).Length();

        // 1. Smooth rate-limited heading turn (NEVER an instant 180° flip)
        float desiredHdg;
        if (finalHoverMode)
        {
            float sy = (!string.IsNullOrEmpty(e.ActiveSpotName) && Spots.TryGetValue(e.ActiveSpotName, out var sp)) ? sp.YawRad : 0f;
            desiredHdg = e.Kind == LhaAircraftKind.F35bStovl
                ? Ship.CurrentHeadingDeg
                : Mathf.PosMod(Ship.CurrentHeadingDeg - Mathf.RadToDeg(sy), 360f);
        }
        else if (horizDist > 6f)
        {
            desiredHdg = Mathf.PosMod(Mathf.RadToDeg(Mathf.Atan2(flatTo.X, -flatTo.Z)), 360f);
        }
        else
        {
            desiredHdg = Ship.CurrentHeadingDeg;
        }

        float turnRate = e.Kind == LhaAircraftKind.F35bStovl ? 38f : 44f;
        float hdgErr = Mathf.PosMod(desiredHdg - e.ApproachHeadingDeg + 180f, 360f) - 180f;
        float hdgStep = Mathf.Clamp(hdgErr, -turnRate * dt, turnRate * dt);
        e.ApproachHeadingDeg = Mathf.PosMod(e.ApproachHeadingDeg + hdgStep, 360f);

        float targetBank = finalHoverMode ? 0f : Mathf.Clamp(hdgErr * 0.55f, -30f, 30f);
        e.ApproachBankDeg = Mathf.MoveToward(e.ApproachBankDeg, targetBank, 48f * dt);

        // 2. Smooth velocity-matched motion (zero jerking or teleporting near the moving ship)
        if (finalHoverMode)
        {
            // Match ship deck velocity while closing smoothly onto the exact hover handoff point
            Vector3 shipFwd = Ship.Forward with { Y = 0f };
            if (shipFwd.LengthSquared() < 0.01f) shipFwd = Vector3.Forward;
            Vector3 shipVel = shipFwd.Normalized() * Ship.Speed;
            float closeSpd = Mathf.Clamp(dist * 0.45f, 4.0f, 28f);
            Vector3 relStep = dist > 0.01f ? (to / dist) * Mathf.Min(dist, closeSpd * dt) : Vector3.Zero;
            pos += shipVel * dt + relStep;
            e.ApproachSpeedMps = shipVel.Length() + closeSpd;
        }
        else
        {
            float decelRate = e.Kind == LhaAircraftKind.F35bStovl ? 22f : 14f;
            float goalSpd = Mathf.Max(targetSpeedMps, Ship.Speed + 10f);
            e.ApproachSpeedMps = Mathf.MoveToward(e.ApproachSpeedMps, goalSpd, decelRate * dt);
            Vector3 fwdDir = Aircraft.Aircraft.DirFromHeading(e.ApproachHeadingDeg);
            pos += fwdDir * (e.ApproachSpeedMps * dt);
            float altErr = Mathf.Abs(pos.Y - targetWorld.Y);
            float climbRate = e.Kind == LhaAircraftKind.F35bStovl
                ? Mathf.Clamp(altErr * 0.18f, 18f, 90f)
                : Mathf.Clamp(altErr * 0.14f, 10f, 38f);
            pos.Y = Mathf.MoveToward(pos.Y, targetWorld.Y, climbRate * dt);
        }
        node.GlobalPosition = pos;

        // 3. Apply smooth attitude & live approach rig articulation (MV-22B nacelle tilt to 0° hover, F-35B STOVL doors/nozzle, gear down)
        if (e.Helo != null)
        {
            e.Helo.Rotation = new Vector3(0f, -Mathf.DegToRad(e.ApproachHeadingDeg), -Mathf.DegToRad(e.ApproachBankDeg));
        }
        else if (e.AircraftNode is Aircraft.Aircraft ac)
        {
            ac.SetHeadingImmediate(e.ApproachHeadingDeg);
            ac.Rotation = new Vector3(0f, -Mathf.DegToRad(e.ApproachHeadingDeg), -Mathf.DegToRad(e.ApproachBankDeg));
            if (e.Osprey != null)
            {
                bool convertToHover = finalHoverMode || distToShip < 850f;
                e.Osprey.UpdateExternalApproachRig(targetTilt01: convertToHover ? 0f : 1f, gearDown: convertToHover, rotorRpm01: 1f, dt);
            }
            else if (e.Lightning != null)
            {
                var fs = e.Lightning.FighterSettings ?? F35bSettings.Load();
                bool openStovl = finalHoverMode || distToShip < 700f;
                float noz = finalHoverMode ? fs.VlNozzleDeg : (distToShip < 700f ? fs.StoNozzleDeg : 0f);
                e.Lightning.UpdateExternalApproachRig(targetStovl01: openStovl ? 1f : 0f, targetNozzleDeg: noz, gearDown: openStovl, thrust01: 0.85f, dt);
            }
        }
    }

    private void WaveOffToOrbit(DeckAircraftEntry e, FlightDeckWindReport wind)
    {
        ReleaseActiveSpot(e);
        e.State = LhaDeckSlotState.Airborne;
        LastAlert = $"{e.Callsign}: WAVING OFF — DANGEROUS WINDS ({wind.BowSideText}, {wind.RelSpeedKn:0} kn)! Holding in orbit until ship turns into wind (or enable High ALR).";
        if (e.Helo != null)
            e.Helo.ReleaseFromExternalDeckLaunch();
        else if (e.Osprey != null)
            e.Osprey.ReleaseFromDeckLaunch(e.ApproachHeadingDeg, Ship.GlobalPosition);
        else if (e.Lightning != null)
            e.Lightning.ReleaseFromStoLiftoff(e.ApproachHeadingDeg, Mathf.Max(e.ApproachSpeedMps, 75f), Ship.GlobalPosition);
    }

    private void LaunchNow(DeckAircraftEntry e)
    {
        ReleaseActiveSpot(e);
        e.State = LhaDeckSlotState.Airborne;
        if (e.Helo != null)
            e.Helo.ReleaseFromExternalDeckLaunch();
        else if (e.Osprey != null)
            e.Osprey.ReleaseFromDeckLaunch(Ship.CurrentHeadingDeg, Ship.GlobalPosition);
        else if (e.Lightning != null)
            e.Lightning.ReleaseFromStoLiftoff(Ship.CurrentHeadingDeg, e.StoRollSpeed, Ship.GlobalPosition);
    }

    private void ReleaseActiveSpot(DeckAircraftEntry e)
    {
        if (!string.IsNullOrEmpty(e.ActiveSpotName))
        {
            _reservedSpots.Remove(e.ActiveSpotName);
            e.ActiveSpotName = null;
        }
    }

    private void BuildDeckTaxiPath(DeckAircraftEntry e, Vector3 targetDeckPos)
    {
        e.TaxiPath.Clear();
        // Route cleanly via centerline street (X = -2.0 m) to clear the island and parked rows
        float deckY = targetDeckPos.Y + e.WheelOffsetY;
        Vector3 midA = new(-2.0f, deckY, e.LocalPos.Z);
        Vector3 midB = new(-2.0f, deckY, targetDeckPos.Z);
        e.TaxiPath.Enqueue(midA);
        e.TaxiPath.Enqueue(midB);
        e.TaxiPath.Enqueue(new Vector3(targetDeckPos.X, deckY, targetDeckPos.Z));
    }

    private bool StepTaxi(DeckAircraftEntry e, float dt)
    {
        if (e.TaxiPath.Count == 0) return true;
        Vector3 dst = e.TaxiPath.Peek();
        Vector3 delta = dst - e.LocalPos;
        float dist = delta.Length();
        if (dist <= TaxiSpeedMps * dt + 0.05f)
        {
            e.LocalPos = dst;
            e.TaxiPath.Dequeue();
            return e.TaxiPath.Count == 0;
        }
        Vector3 stepDir = delta / dist;
        e.LocalPos += stepDir * (TaxiSpeedMps * dt);
        if (Mathf.Abs(stepDir.X) + Mathf.Abs(stepDir.Z) > 1e-3f)
            e.LocalYawRad = Mathf.Atan2(-stepDir.X, -stepDir.Z);
        return false;
    }

    private Vector3 GetElevatorAttachLocal(string side)
    {
        var model = Ship?.Rig?.Model as Node3D;
        if (model != null && model.FindChild($"Elevator_{side}_Attach", true, false) is Node3D att)
            return model.GlobalTransform.AffineInverse() * att.GlobalPosition;
        float y = Mathf.Lerp(20.0f, 10.5f, _elevatorSlide[side]);
        return side == "P" ? new Vector3(-24.0f, y, 45.0f) : new Vector3(24.0f, y, 80.0f);
    }

    private void SetElevatorRig(string side, float lower01)
    {
        _elevatorSlide[side] = Mathf.Clamp(lower01, 0f, 1f);
        if (Ship?.Rig == null) return;
        Ship.Rig.SetDeploy($"Elevator_{side}_Slide_Lift", _elevatorSlide[side], instant: true);
        Ship.Rig.SetDeploy($"Elevator_{side}_Slide_Guard", _elevatorSlide[side] > 0.02f ? 1f : 0f, instant: true);
        Ship.Rig.SetDeploy($"Elevator_{side}_Slide_Sill", _elevatorSlide[side] > 0.90f ? 1f : 0f, instant: true);
        Ship.Rig.SetDeploy($"HangarDoor_{side}", _elevatorSlide[side] > 0.85f ? 1f : 0f, instant: true);
    }

    private void ApplyEntryPose(DeckAircraftEntry e)
    {
        Vector3 posePos = e.LocalPos;
        if (e.TouchdownBounceTimer > 0f)
        {
            float elapsed = 0.40f - e.TouchdownBounceTimer;
            // Quick damped oleo-strut compression dip & rebound bounce
            float bounceY = -Mathf.Sin(elapsed / 0.40f * Mathf.Pi * 2f) * Mathf.Exp(-elapsed * 6.5f) * 0.30f;
            posePos.Y += bounceY;
        }
        if (e.Helo != null)
            e.Helo.SetExternalDeckPose(posePos, e.LocalYawRad, e.Fold01, e.RotorRpm01);
        else if (e.Osprey != null)
            e.Osprey.SetDeckPose(Ship, posePos, e.LocalYawRad, e.RotorRpm01, nacelleTilt01: e.Fold01 > 0.2f ? 1f : 0f, fold01: e.Fold01);
        else if (e.Lightning != null)
            e.Lightning.SetDeckStovlPose(Ship, posePos, e.LocalYawRad, e.StovlDoors01, e.NozzleDeg, e.RotorRpm01, gearDown: true);
    }
}
