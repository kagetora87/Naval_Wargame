using Godot;
using NavalWargame.Sensors.Emcon;
using NavalWargame.Ships;
using NavalWargame.Ships.Hulls;
using NavalWargame.Ships.Vision;

namespace NavalWargame.Sensors.Link;

/// <summary>
/// Evaluates Link 16 operational status and unit-to-unit network connectivity for ships and aircraft.
/// </summary>
public static class Link16
{
    /// <summary>True when <paramref name="unit"/> has Link 16 equipped, enabled, and undamaged.</summary>
    public static bool IsUp(Node3D unit) => StatusOf(unit).up;

    /// <summary>Returns whether Link 16 is up on <paramref name="unit"/> plus a short HUD reason string.</summary>
    public static (bool up, string reason) StatusOf(Node3D unit)
    {
        var rules = Link16Rules.Load();
        if (!rules.Enabled) return (false, "NET OFF");
        if (unit == null || !GodotObject.IsInstanceValid(unit)) return (false, "NO UNIT");

        var (up, reason) = HardwareStatusOf(unit, rules);
        if (up && EmconController.Resolve(unit) is { } emcon && !emcon.AllowsLink16())
            return (false, "EMCON");
        return (up, reason);
    }

    private static (bool up, string reason) HardwareStatusOf(Node3D unit, Link16Rules rules)
    {
        if (unit is Ship sh)
        {
            if (sh.Sunk) return (false, "SUNK");
            bool equipped = sh.Link16Equipped ?? rules.DefaultShipsEquipped;
            if (!equipped) return (false, "NOT FITTED");
            if (!sh.Link16Enabled) return (false, "OFF");
            if (!string.IsNullOrEmpty(rules.DamageSystemName) && !DamageSystem.IsUp(sh, rules.DamageSystemName))
                return (false, "DAMAGED");
            return (true, "UP");
        }

        if (unit is Aircraft.Aircraft ac)
        {
            bool equipped = ac.Link16Equipped ?? rules.DefaultAircraftEquipped;
            if (!equipped) return (false, "NOT FITTED");
            if (!ac.Link16Enabled) return (false, "OFF");
            return (true, "UP");
        }

        if (unit is Aircraft.Helicopter helo)
        {
            if (helo.Crashed) return (false, "LOST");
            bool equipped = helo.Link16Equipped ?? rules.DefaultAircraftEquipped;
            if (!equipped) return (false, "NOT FITTED");
            if (!helo.Link16Enabled) return (false, "OFF");
            return (true, "UP");
        }

        if (unit is Vehicles.NmesisVehicle nm)
            return nm.Link16Enabled ? (true, "UP") : (false, "OFF");

        if (unit is Vehicles.JltvVehicle jltv)
        {
            if (jltv.Destroyed) return (false, "LOST");
            return jltv.Link16Enabled ? (true, "UP") : (false, "OFF");
        }

        if (unit is Vehicles.GatorVehicle gv)
        {
            if (gv.Destroyed) return (false, "LOST");
            return gv.Link16Enabled ? (true, "UP") : (false, "OFF");
        }

        if (unit is World.Theater.FixedRadarSite frs)
        {
            if (!frs.IsOperational) return (false, "DAMAGED");
            return frs.Link16Enabled ? (true, "UP") : (false, "OFF");
        }

        return (false, "NO LINK");
    }

    /// <summary>True if two friendly units can exchange Link 16 J-series track messages right now.</summary>
    public static bool CanExchange(Node3D a, Node3D b)
    {
        if (a == null || b == null || !GodotObject.IsInstanceValid(a) || !GodotObject.IsInstanceValid(b)) return false;
        if (a == b) return true;
        if (!IsUp(a) || !IsUp(b)) return false;

        var rules = Link16Rules.Load();
        float dist = new Vector2(a.GlobalPosition.X - b.GlobalPosition.X, a.GlobalPosition.Z - b.GlobalPosition.Z).Length();
        if (dist > rules.RelayRangeKm * 1000f) return false;

        if (rules.RespectRadioHorizon)
        {
            float ha = a is Aircraft.Aircraft or Aircraft.Helicopter ? Mathf.Max(a.GlobalPosition.Y, 30f)
                : a is World.Theater.FixedRadarSite fa ? fa.AntennaElevationM
                : a is Vehicles.GatorVehicle ga ? Mathf.Max(ga.AntennaElevationM, 6.4f)
                : Mathf.Max(a.GlobalPosition.Y + 25f, 25f);
            float hb = b is Aircraft.Aircraft or Aircraft.Helicopter ? Mathf.Max(b.GlobalPosition.Y, 30f)
                : b is World.Theater.FixedRadarSite fb ? fb.AntennaElevationM
                : b is Vehicles.GatorVehicle gb ? Mathf.Max(gb.AntennaElevationM, 6.4f)
                : Mathf.Max(b.GlobalPosition.Y + 25f, 25f);
            if (dist > VisionRules.Load().Horizon(ha, hb, SightBy.Radar)) return false;
        }
        return true;
    }
}
