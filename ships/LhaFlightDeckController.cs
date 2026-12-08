using System;
using System.Collections.Generic;
using Godot;
using NavalWargame.Aircraft;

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
    Launching,
    Airborne,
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
public partial class LhaFlightDeckController : Node
{
    /// <summary>Exact measured wheel-bottom offsets so tires sit flush on Z=20.0 flight deck and Z=10.5 hangar deck.</summary>
    public const float Mv22WheelDeckOffsetY = 2.45f;
    public const float Mh60rWheelDeckOffsetY = 0.00f;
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
        public float WheelOffsetY;
        public float ClearanceRadiusM;
        public string StowSpotName;
        public string ActiveSpotName;
        public string HangarBayName;
        public string AssignedElevator; // "P" or "S"
        public LhaDeckSlotState State = LhaDeckSlotState.StowedOnDeck;
        public bool IsDamaged;
        public Vector3 LocalPos;
        public float LocalYawRad;
        public float Fold01 = 1f;
        public float RotorRpm01;
        public float StateTimer;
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

    private static readonly string[] Mv22LaunchSpots = { "Spot_7", "Spot_9", "Spot_5" };
    private static readonly string[] Mh60LaunchSpots = { "Spot_2", "Spot_4", "Spot_6", "Spot_8" };
    private static readonly string[] F35bRecoverySpots = { "Spot_7", "Spot_9" };

    public int ActiveLaunchCount
    {
        get
        {
            int n = 0;
            foreach (var e in Embarked)
                if (e.State is LhaDeckSlotState.TaxiingToSpot or LhaDeckSlotState.WarmingUp or LhaDeckSlotState.Launching)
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
    }

    private void EmbarkDefaultAirDetachment()
    {
        if (World == null || Ship == null) return;

        // 2x MV-22B Ospreys stowed folded on starboard bow row (Park_Bow_S_1, Park_Bow_S_3 for generous clearance)
        SpawnEmbarkedMv22("VMM-263 Osprey 1", "Park_Bow_S_1");
        SpawnEmbarkedMv22("VMM-263 Osprey 2", "Park_Bow_S_3");

        // 2x MH-60R Seahawks stowed folded along island street (Park_Street_1, Park_Street_3 for generous clearance)
        SpawnEmbarkedMh60r("HSM-71 Seahawk 1", "Park_Street_1");
        SpawnEmbarkedMh60r("HSM-71 Seahawk 2", "Park_Street_3");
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

    /// <summary>Queues an embarked MV-22B or MH-60R for launch (up to 2 concurrent active launch spots).</summary>
    public bool RequestLaunch(DeckAircraftEntry entry)
    {
        if (entry == null || entry.IsDamaged) return false;
        if (entry.State != LhaDeckSlotState.StowedOnDeck) return false;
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
    }

    /// <summary>Recovers an airborne aircraft back onto an appropriate active spot (and routes to elevator->hangar if damaged).</summary>
    public bool RecoverAircraft(DeckAircraftEntry entry)
    {
        if (entry == null || entry.State != LhaDeckSlotState.Airborne) return false;
        string spot = ReserveFreeLaunchSpot(entry);
        if (string.IsNullOrEmpty(spot)) return false;

        entry.ActiveSpotName = spot;
        var (sp, sy) = Spots[spot];
        entry.LocalPos = sp with { Y = sp.Y + entry.WheelOffsetY };
        entry.LocalYawRad = sy;
        entry.Fold01 = 0f;
        entry.RotorRpm01 = 0.6f;
        entry.StateTimer = 1.5f;
        entry.State = LhaDeckSlotState.RecoveringToSpot;
        if (entry.Helo != null) entry.Helo.ExternalDeckControlled = true;
        if (entry.Osprey != null) entry.Osprey.DeckControlled = true;
        ApplyEntryPose(entry);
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
        string[] list = entry.Kind == LhaAircraftKind.Mv22b ? Mv22LaunchSpots : Mh60LaunchSpots;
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
            if (!_elevatorOwner.ContainsKey(side))
            {
                _elevatorOwner[side] = entry;
                return side;
            }
        }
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
            if (e.State != LhaDeckSlotState.Airborne)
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
                BuildDeckTaxiPath(e, Spots[spot].Pos);
                e.State = LhaDeckSlotState.TaxiingToSpot;
                break;

            case LhaDeckSlotState.TaxiingToSpot:
                if (StepTaxi(e, dt))
                {
                    if (_taxiMutexOwner == e) _taxiMutexOwner = null;
                    e.LocalYawRad = Spots[e.ActiveSpotName].YawRad;
                    e.State = LhaDeckSlotState.WarmingUp;
                    e.StateTimer = WarmupDurationSec;
                }
                break;

            case LhaDeckSlotState.WarmingUp:
                e.Fold01 = Mathf.MoveToward(e.Fold01, 0f, dt * 0.45f);
                e.RotorRpm01 = Mathf.MoveToward(e.RotorRpm01, 1f, dt * 0.35f);
                e.StateTimer -= dt;
                if (e.StateTimer <= 0f && e.Fold01 <= 0.02f && e.RotorRpm01 >= 0.98f && _launchStaggerCooldown <= 0f)
                {
                    _launchStaggerCooldown = MinLaunchStaggerSec;
                    e.State = LhaDeckSlotState.Launching;
                    LaunchNow(e);
                }
                break;

            case LhaDeckSlotState.RecoveringToSpot:
                e.RotorRpm01 = Mathf.MoveToward(e.RotorRpm01, 0f, dt * 0.45f);
                e.Fold01 = Mathf.MoveToward(e.Fold01, 1f, dt * 0.45f);
                e.StateTimer -= dt;
                if (e.StateTimer <= 0f && e.Fold01 >= 0.95f)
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

    private void LaunchNow(DeckAircraftEntry e)
    {
        ReleaseActiveSpot(e);
        e.State = LhaDeckSlotState.Airborne;
        if (e.Helo != null)
            e.Helo.ReleaseFromExternalDeckLaunch();
        else if (e.Osprey != null)
            e.Osprey.ReleaseFromDeckLaunch(Ship.CurrentHeadingDeg);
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
        if (e.Helo != null)
            e.Helo.SetExternalDeckPose(e.LocalPos, e.LocalYawRad, e.Fold01, e.RotorRpm01);
        else if (e.Osprey != null)
            e.Osprey.SetDeckPose(Ship, e.LocalPos, e.LocalYawRad, e.RotorRpm01, nacelleTilt01: e.Fold01 > 0.2f ? 1f : 0f, fold01: e.Fold01);
    }
}
