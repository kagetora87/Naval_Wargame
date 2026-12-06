using System.Collections.Generic;
using Godot;
using NavalWargame.Sensors.Radar;
using NavalWargame.Weapons.Damage.Rules;

namespace NavalWargame.Aircraft;

[GlobalClass]
public partial class Mv22Settings : Resource, IReadout
{
    public const string DefaultPath = "res://aircraft/mv22_settings.tres";

    /// <summary>Human-readable aircraft type designation.</summary>
    [Export] public string DisplayName = "MV-22B Osprey";

    [ExportGroup("Tiltrotor Flight")]
    /// <summary>Published: ~270 kt airplane-mode cruise speed [m/s].</summary>
    [Export] public float CruiseSpeed = 139.0f;

    /// <summary>Estimate: low-speed helicopter-mode approach and departure speed [m/s].</summary>
    [Export] public float HoverSpeed = 18.0f;

    /// <summary>Estimate: conversion acceleration/deceleration rate per second [m/s].</summary>
    [Export] public float SpeedChangeRate = 18.0f;

    /// <summary>Estimate: nominal over-water EABO transit altitude [m].</summary>
    [Export] public float CruiseAltitude = 1200.0f;

    /// <summary>Estimate: terminal hover-conversion altitude above landing zone [m].</summary>
    [Export] public float HoverAltitude = 45.0f;

    /// <summary>Published: vertical climb/descent rate (~2,320 ft/min) [m/s].</summary>
    [Export] public float ClimbRate = 12.0f;

    /// <summary>Estimate: maximum steady turn rate [deg/s].</summary>
    [Export] public float TurnRate = 28.0f;

    /// <summary>Estimate: maximum cruise bank angle [deg].</summary>
    [Export] public float MaxBank = 35.0f;

    /// <summary>Placeholder: proportional bank gain per degree of heading error [0-1].</summary>
    [Export] public float BankPerHeadingError = 0.85f;

    /// <summary>Estimate: maximum lateral roll rate [deg/s].</summary>
    [Export] public float RollRate = 48.0f;

    /// <summary>Estimate: nacelle conversion duration between vertical hover and horizontal cruise [s].</summary>
    [Export] public float NacelleTiltDuration = 6.0f;

    /// <summary>Estimate: slant distance at which cruise mode converts back to helicopter hover [m].</summary>
    [Export] public float ApproachTransitionDist = 900.0f;

    /// <summary>Published: hover proprotor rotation rate (397 RPM) [1/s].</summary>
    [Export] public float RotorHoverRate = 6.6f;

    /// <summary>Published: cruise proprotor rotation rate (333 RPM) [1/s].</summary>
    [Export] public float RotorCruiseRate = 5.55f;

    [ExportGroup("EABO Cargo Shuttle")]
    /// <summary>Estimate: internal auxiliary bladder fuel transfer per shuttle sortie [t].</summary>
    [Export] public float MaxFuelCargo = 3.5f;

    /// <summary>Estimate: internal cabin NSM canister / pallet slots per sortie [x].</summary>
    [Export] public int MaxCanisterCargo = 4;

    /// <summary>Estimate: ramp load/unload dwell duration on destination helipad [s].</summary>
    [Export] public float PadLoadDuration = 8.0f;

    /// <summary>Estimate: horizontal helipad / LZ capture radius [m].</summary>
    [Export] public float PadArrivalRadius = 75.0f;

    /// <summary>Estimate: fuselage clearance height above pad surface while unloading [m].</summary>
    [Export] public float TouchdownHeight = 2.0f;

    [ExportGroup("Sensors & Model")]
    /// <summary>Default airborne surface search radar file (.tres) when not overridden by Loadout.</summary>
    [Export(PropertyHint.File, "*.tres")] public string RadarFile = "res://sensors/radar/sets/aps153.tres";

    /// <summary>Whether weather/surface radar begins radiating on spawn.</summary>
    [Export] public bool RadarOnAtStart = true;

    /// <summary>3D tiltrotor model path.</summary>
    [Export] public string ModelPath = "res://assets/aircraft/mv22/mv22.gltf";

    /// <summary>Estimate: distance threshold at which detail mesh swaps to MV22_Far [m].</summary>
    [Export] public float FarModelDistance = 4500.0f;

    private static readonly Dictionary<string, Mv22Settings> Cache = new();

    public static Mv22Settings Load(string path = DefaultPath)
    {
        if (string.IsNullOrEmpty(path)) path = DefaultPath;
        if (Cache.TryGetValue(path, out var cached) && IsInstanceValid(cached))
            return cached;
        var loaded = ResourceLoader.Exists(path) ? ResourceLoader.Load<Mv22Settings>(path) : null;
        loaded ??= new Mv22Settings();
        Cache[path] = loaded;
        return loaded;
    }

    public string Readout() =>
        $"Cruise {CruiseSpeed:0} m/s ({CruiseSpeed * 1.94384f:0} kn) · Hover {HoverSpeed:0} m/s ({HoverSpeed * 1.94384f:0} kn) · " +
        $"Nacelle {NacelleTiltDuration:0.#} s conversion (0 deg <-> 90 deg) · " +
        $"Proprotor {RotorHoverRate:0.00} 1/s hover / {RotorCruiseRate:0.00} 1/s cruise · " +
        $"EABO Shuttle {MaxFuelCargo:0.0} t fuel, {MaxCanisterCargo} canisters.";
}
