using System.Collections.Generic;
using Godot;
using NavalWargame.Aircraft;

namespace NavalWargame.Ships;

/// <summary>
/// Platform-agnostic view-model describing one embarked aircraft managed by any <see cref="IFlightDeckController"/>
/// (LHA-6 flight deck, future CVN/STOBAR carrier decks, amphibious decks, etc.).
/// </summary>
public readonly record struct FlightDeckAircraftInfo(
    object Key,
    string Label,
    string TypeTag,
    string StatusText,
    string FuelText,
    string CrewOrLoadoutText,
    bool CanRollOut,
    bool CanLaunch,
    bool CanRecover,
    bool CanShutdownOrRepair,
    bool IsAirborne,
    bool IsDamaged,
    Helicopter Helo,
    Node3D AircraftNode);

/// <summary>
/// Unified contract implemented by any shipboard flight-deck controller so <c>AircraftControlWindow</c> and
/// <c>OwnShipConsole</c> automatically discover and operate all embarked aircraft on any ship class without
/// per-ship UI hardcoding.
/// </summary>
public interface IFlightDeckController
{
    int EmbarkedCount { get; }
    string LastAlert { get; }
    IReadOnlyList<FlightDeckAircraftInfo> GetEmbarkedAircraft();
    bool OrderRollOutOrPrep(object key);
    bool OrderLaunch(object key);
    bool OrderRecover(object key);
    bool OrderShutdownOrRepair(object key);
}

/// <summary>Discovers any <see cref="IFlightDeckController"/> attached to a <see cref="Ship"/>.</summary>
public static class FlightDeckLocator
{
    public static IFlightDeckController FindOn(Ship ship)
    {
        if (ship == null || !GodotObject.IsInstanceValid(ship)) return null;
        foreach (Node ch in ship.GetChildren())
            if (ch is IFlightDeckController fdc) return fdc;
        return null;
    }

    public static int EmbarkedCountOn(Ship ship)
    {
        if (ship == null || !GodotObject.IsInstanceValid(ship)) return 0;
        var fdc = FindOn(ship);
        return fdc != null ? fdc.EmbarkedCount : ship.EmbarkedHelos.Count;
    }
}
