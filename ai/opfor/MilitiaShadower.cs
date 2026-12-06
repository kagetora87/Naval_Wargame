using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using NavalWargame.Sensors.Emcon;
using NavalWargame.Sensors.Esm;
using NavalWargame.Sensors.Radar;
using NavalWargame.Ships;
using NavalWargame.Ships.Ais;
using NavalWargame.Ships.Mobility;
using NavalWargame.Ships.Vision;

namespace NavalWargame.Ai.Opfor;

/// <summary>Operational state of a Red Maritime Militia civilian-hull shadower.</summary>
public enum MilitiaShadowerState
{
    Patrolling = 0,
    Shadowing = 1,
}

/// <summary>
/// Red Maritime Militia shadower attached to a civilian-hull vessel (<c>cargo_ship.gltf</c> or trawler)
/// broadcasting <see cref="AisMode.Normal"/> civilian AIS while patrolling shipping lanes passively.
/// Upon visually/IR spotting (via <see cref="Sight.Sees"/>) or passively ESM-intercepting an opposing
/// task group, shadows at <see cref="OpforRules.ShadowRangeKm"/> (default 14 km) at civilian speed
/// and relays noisy position updates over covert datalink into Red <see cref="TrackFiles"/>.
/// </summary>
public partial class MilitiaShadower : Node
{
    public const string CargoShipModelPath = "res://assets/ships/cargo_ship/cargo_ship.gltf";
    private const string DefaultMobilityPath = "res://ships/mobility/placeholder_warship_mobility.tres";
    private const string DefaultVisionPath = "res://ships/vision/classes/placeholder_warship_vision.tres";
    private const string DefaultEchoRadarPath = "res://sensors/radar/classes/small_boat_radar.tres";

    public static readonly List<MilitiaShadower> All = new();

    public Ship Ship { get; set; }
    public MilitiaShadowerState State { get; private set; } = MilitiaShadowerState.Patrolling;
    public readonly List<Vector3> ShippingLaneWaypoints = new();
    public int LaneIndex { get; private set; }
    public int RelaysSent { get; private set; }
    public RadarTrack ShadowedTrack { get; private set; }
    public BearingTrack ShadowedBearing { get; private set; }
    public Vector3? LastShadowWaypoint { get; private set; }
    public double LastSpotTimeSec { get; private set; } = -1000.0;

    private float _relayTimer;
    private double _clockSec;

    public static MilitiaShadower Find(Ship ship)
    {
        if (ship == null || !IsInstanceValid(ship)) return null;
        int n = ship.GetChildCount();
        for (int i = 0; i < n; i++)
            if (ship.GetChild(i) is MilitiaShadower ms) return ms;
        return null;
    }

    public override void _EnterTree()
    {
        if (!All.Contains(this)) All.Add(this);
    }

    public override void _ExitTree() => All.Remove(this);

    public override void _Ready()
    {
        Ship ??= GetParent() as Ship;
        _relayTimer = 0.25f;
        EnsurePassiveSensorPosture();
    }

    /// <summary>
    /// Spawns a civilian-hull Red Maritime Militia vessel (<c>cargo_ship.gltf</c>) with
    /// <see cref="AisMode.Normal"/> AIS, passive lookout/ESM, silent radar (<see cref="EmconState.Bravo"/>),
    /// and a <see cref="MilitiaShadower"/> controller.
    /// </summary>
    public static MilitiaShadower Spawn(
        Node parent,
        Vector3 worldPos,
        float headingDeg,
        float patrolSpeedKn = 14f,
        int redSide = 1,
        string vesselName = "MV DONG HAI 01",
        string mmsi = "412000101",
        AisVesselType vesselType = AisVesselType.Merchant,
        IEnumerable<Vector3> shippingLane = null)
    {
        if (parent == null || !GodotObject.IsInstanceValid(parent)) return null;
        var rules = OpforRules.Load();
        float cappedKn = Mathf.Clamp(patrolSpeedKn, 4f, rules.MilitiaMaxSpeedKn);
        float speedMs = cappedKn * MobilitySettings.Knot;

        var ship = new Ship
        {
            Name = vesselName.Replace(' ', '_'),
            Side = redSide,
            ModelPath = ResourceLoader.Exists(CargoShipModelPath) ? CargoShipModelPath : "",
            Length = 145f,
            Beam = 23f,
            Draft = 8f,
            Speed = speedMs,
            TargetSpeed = speedMs,
            HeadingDeg = headingDeg,
            MobilityPath = DefaultMobilityPath,
            VisionPath = DefaultVisionPath,
            RadarPath = DefaultEchoRadarPath,
            EsmPath = EsmSettings.Slq32Path,
            GasTurbineOverride = false,
            Position = worldPos with { Y = 0f },
        };
        parent.AddChild(ship);
        ship.GlobalPosition = worldPos with { Y = 0f };
        ship.OrderHeading(headingDeg);
        ship.OrderSpeedKnots(cappedKn);

        // Civilian cover: keep radars off (EmconState.Bravo) and broadcast Normal civilian AIS
        EmconController.For(ship).SetState(EmconState.Bravo);

        var ais = new AisTransponder
        {
            Name = "AisTransponder",
            OwnerShip = ship,
            Mode = AisMode.Normal,
            VesselType = vesselType,
            Mmsi = mmsi,
            VesselName = vesselName,
        };
        ship.AddChild(ais);

        var shadower = new MilitiaShadower
        {
            Name = "MilitiaShadower",
            Ship = ship,
        };
        if (shippingLane != null)
            shadower.ShippingLaneWaypoints.AddRange(shippingLane);
        ship.AddChild(shadower);
        shadower.EnsurePassiveSensorPosture();
        return shadower;
    }

    private void EnsurePassiveSensorPosture()
    {
        if (Ship == null || !IsInstanceValid(Ship)) return;
        // Ensure passive lookout/IR vision never uses active radar inside Sight.Sees
        var vis = ShipVision.For(Ship) ?? Ship.GetNodeOrNull<ShipVision>("Vision");
        if (vis != null && vis.Settings != null && vis.Settings.RadarRange > 0f)
        {
            var passiveVis = (VisionSettings)vis.Settings.Duplicate();
            passiveVis.RadarRange = 0f;
            if (passiveVis.InfraredRange <= 0f) passiveVis.InfraredRange = 12f;
            vis.Settings = passiveVis;
        }
        EmconController.For(Ship)?.SetState(EmconState.Bravo);
    }

    /// <summary>
    /// Pure C# helper computing a safe standoff waypoint at <paramref name="shadowRangeKm"/>
    /// from <paramref name="estimatedTargetPos"/> along the bearing back toward <paramref name="shadowerPos"/>.
    /// </summary>
    public static Vector3 ComputeShadowWaypoint(Vector3 shadowerPos, Vector3 estimatedTargetPos, float shadowRangeKm)
    {
        float standoffM = Mathf.Max(shadowRangeKm, 1f) * 1000f;
        Vector3 flatTarget = estimatedTargetPos with { Y = 0f };
        Vector3 flatSelf = shadowerPos with { Y = 0f };
        Vector3 away = flatSelf - flatTarget;
        if (away.LengthSquared() < 1f) away = Vector3.Back;
        else away = away.Normalized();
        return flatTarget + away * standoffM;
    }

    public override void _Process(double delta)
    {
        if (delta <= 0.0 || Ship == null || !IsInstanceValid(Ship) || Ship.Sunk) return;
        var rules = OpforRules.Load();
        if (!rules.Enabled) return;

        _clockSec += delta;
        _relayTimer -= (float)delta;
        if (_relayTimer > 0f) return;
        _relayTimer = Mathf.Max(rules.MilitiaRelayIntervalSec, 0.5f);

        Step(rules);
    }

    /// <summary>Runs one passive visual/ESM spotting, covert datalink relay, and standoff-maneuver pass.</summary>
    public void Step(OpforRules rules = null)
    {
        if (Ship == null || !IsInstanceValid(Ship) || Ship.Sunk) return;
        rules ??= OpforRules.Load();
        EnsurePassiveSensorPosture();

        // 1. Passive visual/IR spotting via game physics Sight.Sees (never radar) -> relay into Red TrackFiles
        RadarTrack visualRelayed = ScanVisualAndRelay(rules);

        // 2. Check own-vessel passive ESM cuts in Red's BearingTrackFiles
        BearingTrack ownEsmCut = FindOwnEsmCut(Ship.Side);

        // 3. Select track to shadow strictly from Red's own TrackFiles / BearingTrackFiles
        if (visualRelayed != null)
        {
            ShadowedTrack = visualRelayed;
            ShadowedBearing = ownEsmCut;
            LastSpotTimeSec = _clockSec;
            State = MilitiaShadowerState.Shadowing;
        }
        else if (ShadowedTrack != null && TrackFiles.Of(Ship.Side).Contains(ShadowedTrack))
        {
            ShadowedBearing = ownEsmCut;
            State = MilitiaShadowerState.Shadowing;
        }
        else if (ownEsmCut != null)
        {
            ShadowedTrack = null;
            ShadowedBearing = ownEsmCut;
            LastSpotTimeSec = _clockSec;
            State = MilitiaShadowerState.Shadowing;
        }
        else
        {
            ShadowedTrack = null;
            ShadowedBearing = null;
            State = MilitiaShadowerState.Patrolling;
        }

        // 4. Issue movement order at civilian speed cap (never exceeding MilitiaMaxSpeedKn)
        if (State == MilitiaShadowerState.Shadowing)
            StepShadowingManeuver(rules);
        else
            StepShippingLanePatrol(rules);
    }

    private RadarTrack ScanVisualAndRelay(OpforRules rules)
    {
        var ownVis = ShipVision.For(Ship) ?? Ship.GetNodeOrNull<ShipVision>("Vision");
        if (ownVis == null || ownVis.Settings == null) return null;

        RadarTrack bestTrack = null;
        float bestRangeSq = float.MaxValue;
        float errM = Mathf.Max(rules.MilitiaRelayErrorM, 25f);

        foreach (var targetVis in ShipVision.All)
        {
            if (targetVis == null || !IsInstanceValid(targetVis) || targetVis == ownVis) continue;
            var targetShip = targetVis.Ship;
            if (targetShip == null || !IsInstanceValid(targetShip) || targetShip.Sunk) continue;
            if (targetShip.Side == Ship.Side || targetShip.Side == VisionRules.NeutralSide || targetShip.Side < 0) continue;

            SightBy by = Sight.Sees(ownVis, targetVis);
            if (by is not (SightBy.Lookout or SightBy.Infrared)) continue;

            var echo = RadarEcho.For(targetShip);
            if (echo == null || !echo.Alive) continue;

            Vector3 measured = RadarModel.Measure(targetShip.GlobalPosition, errM);
            float rangeM = new Vector2(measured.X - Ship.GlobalPosition.X, measured.Z - Ship.GlobalPosition.Z).Length();
            var ret = new RadarReturn
            {
                Db = 12f, // clear optical/IR sighting -> reliable covert datalink report
                Range = rangeM,
                CrossSection = echo.Settings?.CrossSection ?? 1000f,
                Blocked = "",
            };
            var trk = TrackFiles.Report(Ship.Side, echo, ret, measured, errM, "Militia Datalink", Ship, Ship);
            RelaysSent++;

            float dSq = rangeM * rangeM;
            if (trk != null && dSq < bestRangeSq)
            {
                bestRangeSq = dSq;
                bestTrack = trk;
            }
        }

        return bestTrack;
    }

    private BearingTrack FindOwnEsmCut(int side)
    {
        var list = BearingTrackFiles.Of(side);
        BearingTrack best = null;
        for (int i = 0; i < list.Count; i++)
        {
            var bt = list[i];
            if (bt == null || bt.State == BearingTrackState.Coasting) continue;
            if (!bt.Cuts.ContainsKey(Ship)) continue;
            if (best == null || bt.LastCut > best.LastCut)
                best = bt;
        }
        return best;
    }

    private void StepShadowingManeuver(OpforRules rules)
    {
        Vector3? wp = null;
        if (ShadowedTrack != null)
        {
            Vector3 estPos = TrackFiles.EstimateNow(ShadowedTrack);
            wp = ComputeShadowWaypoint(Ship.GlobalPosition, estPos, rules.ShadowRangeKm);
        }
        else if (ShadowedBearing != null)
        {
            if (ShadowedBearing.HasFix)
                wp = ComputeShadowWaypoint(Ship.GlobalPosition, ShadowedBearing.FixPosition, rules.ShadowRangeKm);
            else
            {
                float rad = Mathf.DegToRad(ShadowedBearing.LatestBearingDeg);
                Vector3 ray = new(Mathf.Sin(rad), 0f, -Mathf.Cos(rad));
                wp = (Ship.GlobalPosition with { Y = 0f }) + ray * (Mathf.Max(rules.ShadowRangeKm, 4f) * 500f);
            }
        }

        if (wp is Vector3 targetWp)
        {
            LastShadowWaypoint = targetWp;
            Ship.OrderMoveTo(targetWp);
            Ship.OrderSpeedKnots(Mathf.Clamp(rules.MilitiaMaxSpeedKn, 4f, 20f));
        }
    }

    private void StepShippingLanePatrol(OpforRules rules)
    {
        LastShadowWaypoint = null;
        if (ShippingLaneWaypoints.Count == 0) return;

        Vector3 flat = Ship.GlobalPosition with { Y = 0f };
        Vector3 goal = ShippingLaneWaypoints[LaneIndex % ShippingLaneWaypoints.Count] with { Y = 0f };
        if (flat.DistanceTo(goal) < 800f)
        {
            LaneIndex = (LaneIndex + 1) % ShippingLaneWaypoints.Count;
            goal = ShippingLaneWaypoints[LaneIndex] with { Y = 0f };
        }
        if (Ship.MoveWaypoints.Count == 0 || Ship.MoveWaypoints[0].DistanceTo(goal) > 200f)
        {
            Ship.OrderMoveTo(goal);
            Ship.OrderSpeedKnots(Mathf.Clamp(rules.MilitiaMaxSpeedKn * 0.85f, 4f, rules.MilitiaMaxSpeedKn));
        }
    }
}
