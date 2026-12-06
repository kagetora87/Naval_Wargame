using System;
using System.Collections.Generic;
using Godot;
using NavalWargame.Aircraft;
using NavalWargame.Ships;
using NavalWargame.Vehicles;
using NavalWargame.World.Scenarios;

namespace NavalWargame.World.Missions;

/// <summary>
/// Portable waypoint corridor / patrol / merchant shipping lane definition.
/// On scenario load (or wave spawn), automatically seeds move or looping patrol orders onto all
/// matching units in <see cref="AssignedUnitCallsigns"/>.
/// </summary>
public sealed class PatrolRoute
{
    public string Id = "";
    public string Label = "";
    public List<Vec3Spec> Waypoints = new();
    public bool Loop = true;
    public float SpeedKn = 14f;
    public List<string> AssignedUnitCallsigns = new();
    public bool IsShippingLane;
    public string ColorTag = "Cyan";

    public void AddWaypoint(Vector3 worldPos)
    {
        Waypoints ??= new List<Vec3Spec>();
        Waypoints.Add(worldPos);
    }

    /// <summary>Returns true if <paramref name="unit"/> matches one of <see cref="AssignedUnitCallsigns"/>.</summary>
    public bool MatchesUnit(TrackedUnitRef unit)
    {
        if (unit == null || AssignedUnitCallsigns == null || AssignedUnitCallsigns.Count == 0)
            return false;

        for (int i = 0; i < AssignedUnitCallsigns.Count; i++)
        {
            string cs = AssignedUnitCallsigns[i];
            if (string.IsNullOrWhiteSpace(cs)) continue;
            if (string.Equals(unit.Callsign, cs, StringComparison.OrdinalIgnoreCase)
                || string.Equals(unit.Id, cs, StringComparison.OrdinalIgnoreCase)
                || string.Equals(unit.NodeName, cs, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    /// <summary>Seeds this route's waypoints and speed onto a live unit node.</summary>
    public bool ApplyToUnit(Node3D node)
    {
        if (node == null || !GodotObject.IsInstanceValid(node) || Waypoints == null || Waypoints.Count == 0)
            return false;

        switch (node)
        {
            case Ship ship:
            {
                if (ship.Sunk) return false;
                ship.OrderMoveTo(Waypoints[0]);
                for (int i = 1; i < Waypoints.Count; i++)
                    ship.AppendMoveWaypoint(Waypoints[i]);
                if (SpeedKn > 0f)
                    ship.OrderSpeedKnots(SpeedKn);
                return true;
            }
            case Aircraft.Aircraft ac:
            {
                ac.OrderMoveTo(Waypoints[0]);
                for (int i = 1; i < Waypoints.Count; i++)
                    ac.AppendMoveWaypoint(Waypoints[i]);
                return true;
            }
            case Helicopter helo:
            {
                if (!helo.IsAirborne) return false;
                helo.OrderMoveTo(Waypoints[0]);
                for (int i = 1; i < Waypoints.Count; i++)
                    helo.AppendMoveWaypoint(Waypoints[i]);
                if (SpeedKn > 0f)
                    helo.OrderedSpeedKnots = SpeedKn;
                return true;
            }
            case GroundVehicleBase gv:
            {
                return !gv.Destroyed && gv.OrderDriveTo(Waypoints[0]);
            }
            default:
                return false;
        }
    }

    public PatrolRoute Clone()
    {
        var copy = new PatrolRoute
        {
            Id = Id,
            Label = Label,
            Loop = Loop,
            SpeedKn = SpeedKn,
            IsShippingLane = IsShippingLane,
            ColorTag = ColorTag,
            Waypoints = new List<Vec3Spec>(Waypoints?.Count ?? 0),
            AssignedUnitCallsigns = new List<string>(AssignedUnitCallsigns?.Count ?? 0),
        };
        if (Waypoints != null) copy.Waypoints.AddRange(Waypoints);
        if (AssignedUnitCallsigns != null) copy.AssignedUnitCallsigns.AddRange(AssignedUnitCallsigns);
        return copy;
    }
}
