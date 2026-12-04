using System.Collections.Generic;
using Godot;
using NavalWargame.Ships;
using NavalWargame.Ships.Hulls;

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

    public JammerSettings Settings => JammerSettings.Load(SettingsPath);
    public Ship Ship => GetParent() as Ship;

    internal static readonly List<Jammer> All = new();

    public override void _EnterTree() => All.Add(this);
    public override void _ExitTree() => All.Remove(this);

    /// <summary>Jamming now: switched on, settings found, ship afloat and its system up.</summary>
    public bool Working
    {
        get
        {
            var s = Settings;
            if (!Active || s == null) return false;
            var ship = Ship;
            if (ship != null && (ship.Sunk || (s.SystemName != "" && !DamageSystem.IsUp(ship, s.SystemName)))) return false;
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
        return sum;
    }

    /// <summary>Share of its normal range a sensor at this point keeps (0-1), given its resistance (0-1).</summary>
    public static float RangeShare(Vector3 sensorAt, EwBand band, float resistance, Node3D ownShip = null) =>
        EwRules.Load().ShareFor(StrengthAt(sensorAt, band, ownShip), resistance);
}
