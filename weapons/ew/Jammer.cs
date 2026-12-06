using System.Collections.Generic;
using Godot;
using NavalWargame.Sensors.Emcon;
using NavalWargame.Ships;
using NavalWargame.Ships.Hulls;
using NavalWargame.Weapons.Doctrine;

namespace NavalWargame.Weapons.Ew;

/// <summary>
/// A jammer on a ship (add as a child of the <see cref="Ship"/>). While <see cref="Active"/> and its ship system is up,
/// it counts against every sensor of the bands it works against within its reach. Sensors ask <see cref="Ew"/>.
/// </summary>
public partial class Jammer : Node3D
{
    /// <summary>Jammer settings file (res://weapons/ew/jammers/*.tres).</summary>
    [Export(PropertyHint.File, "*.tres")] public string SettingsPath = "res://weapons/ew/jammers/reference_jammer.tres";
    /// <summary>Switched on (the player's order).</summary>
    [Export] public bool Active = true;

    /// <summary>Optional in-memory settings override (tests); falls back to <see cref="SettingsPath"/>.</summary>
    public JammerSettings SettingsOverride;
    public JammerSettings Settings => SettingsOverride ?? JammerSettings.Load(SettingsPath);
    public Ship Ship => GetParent() as Ship;

    internal static readonly List<Jammer> All = new();

    public override void _EnterTree() { All.Add(this); EmitterRegistry.Invalidate(); }
    public override void _ExitTree() { All.Remove(this); EmitterRegistry.Invalidate(); }

    /// <summary>Jamming now: switched on, settings found, ship afloat, its system up, and permitted by EMCON.</summary>
    public bool Working
    {
        get
        {
            var s = Settings;
            if (!Active || s == null) return false;
            var ship = Ship;
            if (ship != null && (ship.Sunk || !ship.AecmPowerAvailable || (s.SystemName != "" && !DamageSystem.IsUp(ship, s.SystemName)))) return false;
            Node3D owner = (Node3D)ship ?? GetParent() as Node3D;
            var emcon = EmconController.Resolve(owner);
            if (emcon != null)
            {
                var doc = ship != null ? ShipDoctrineController.Find(ship) : null;
                bool reactiveOverride = doc != null && doc.DoctrineActive && doc.AecmTriggeredNow;
                if (!emcon.AllowsJammer(reactiveOverride)) return false;
            }
            return true;
        }
    }
}

/// <summary>What sensors ask: the share of their range jamming leaves them.</summary>
public static class Ew
{
    /// <summary>Total jamming strength (jam units) on a sensor at this point, for this band. Jammers on the sensor's own
    /// ship do not count.</summary>
    public static float StrengthAt(Vector3 sensorAt, EwBand band, Node3D ownShip = null)
    {
        float sum = 0f;
        foreach (var j in Jammer.All)
        {
            if (!GodotObject.IsInstanceValid(j) || !j.Working || (ownShip != null && j.Ship == ownShip)) continue;
            var s = j.Settings;
            if (!s.Works(band) || j.GlobalPosition.DistanceTo(sensorAt) > s.Range) continue;
            sum += Mathf.Max(s.Strength, 0f);
        }
        foreach (var pod in Aircraft.Bvr.StandoffEwPod.All)
        {
            if (!GodotObject.IsInstanceValid(pod)) continue;
            sum += pod.StrengthOn(sensorAt, band, ownShip);
        }
        return sum;
    }

    /// <summary>Share of its normal range a sensor at this point keeps (0-1), given its resistance (0-1).</summary>
    public static float RangeShare(Vector3 sensorAt, EwBand band, float resistance, Node3D ownShip = null) =>
        EwRules.Load().ShareFor(StrengthAt(sensorAt, band, ownShip), resistance);
}
