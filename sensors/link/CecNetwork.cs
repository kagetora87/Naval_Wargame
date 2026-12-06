using Godot;
using NavalWargame.Aircraft;
using NavalWargame.Sensors.Emcon;
using NavalWargame.Sensors.Radar;
using NavalWargame.Ships;
using NavalWargame.Ships.Hulls;
using NavalWargame.Ships.Vision;
using NavalWargame.Vehicles;
using NavalWargame.Weapons;
using NavalWargame.Weapons.Ew;

namespace NavalWargame.Sensors.Link;

/// <summary>
/// Cooperative Engagement Capability (CEC) / NIFC-CA fire-control network:
///   1. Own-ship fire control: own active search/FC radar is up, threat is above <see cref="VisionRules.Horizon"/>,
///      and not land-masked (<see cref="Sight.LandBetween"/>).
///   2. Engage-on-Remote (CEC): any friendly platform (<see cref="Ship"/>, <see cref="Helicopter"/>,
///      <see cref="Aircraft.Aircraft"/>) holds the threat locally AND connects to the shooter via
///      <see cref="Link16.CanExchange"/> (direct or 1-hop airborne relay) with datalink
///      <see cref="Ew.RangeShare"/> &gt;= <see cref="CecRules.CecMinLinkShare"/>.
/// </summary>
public static class CecNetwork
{
    /// <summary>
    /// Evaluates whether <paramref name="shooter"/> has fire-control quality cueing on <paramref name="threat"/>,
    /// either via own-ship radar or via CEC Engage-on-Remote.
    /// </summary>
    public static (bool allowed, bool viaCec, Node3D cueSource, string reason) CanFireControl(Ship shooter, IThreat threat)
    {
        if (shooter == null || !GodotObject.IsInstanceValid(shooter) || shooter.Sunk)
            return (false, false, null, "SHOOTER UNAVAILABLE");
        if (threat == null || !threat.ThreatAlive)
            return (false, false, null, "NO THREAT");

        return CanFireControlAt(shooter, threat.ThreatPosition);
    }

    /// <summary>
    /// Pure geometric/state fire-control evaluation for <paramref name="shooter"/> against a threat at
    /// <paramref name="threatPos"/> (world coordinates, Y = altitude in metres).
    /// </summary>
    public static (bool allowed, bool viaCec, Node3D cueSource, string reason) CanFireControlAt(Ship shooter, Vector3 threatPos)
    {
        if (shooter == null || !GodotObject.IsInstanceValid(shooter) || shooter.Sunk)
            return (false, false, null, "SHOOTER UNAVAILABLE");

        if (HasLocalSensorTrack(shooter, threatPos, out string localReason))
            return (true, false, shooter, "LOCAL RADAR");

        var rules = CecRules.Load();
        if (!Link16.IsUp(shooter))
            return (false, false, null, $"{localReason} / LINK 16 DOWN");

        float shooterShare = DatalinkShareAt(shooter, rules);
        if (shooterShare < rules.CecMinLinkShare)
            return (false, false, null, $"CEC DATALINK JAMMED ({shooterShare:0.00} < {rules.CecMinLinkShare:0.00})");

        int side = shooter.Side;
        string bestDeny = localReason;

        // Prefer airborne elevated cues (P-8A, MH-60R) or connected ships holding the threat locally.
        for (int i = 0; i < Helicopter.All.Count; i++)
        {
            var h = Helicopter.All[i];
            if (!GodotObject.IsInstanceValid(h) || h.Side != side) continue;
            if (!HasLocalSensorTrack(h, threatPos, out _)) continue;
            if (AreConnected(shooter, h, out Node3D relay, out string linkReason))
            {
                string via = relay != null ? $"CEC RELAY ({h.Name} via {relay.Name})" : $"CEC ({h.Name})";
                return (true, true, h, via);
            }
            bestDeny = linkReason;
        }

        for (int i = 0; i < Aircraft.Aircraft.All.Count; i++)
        {
            var ac = Aircraft.Aircraft.All[i];
            if (!GodotObject.IsInstanceValid(ac) || ac.Side != side) continue;
            if (!HasLocalSensorTrack(ac, threatPos, out _)) continue;
            if (AreConnected(shooter, ac, out Node3D relay, out string linkReason))
            {
                string via = relay != null ? $"CEC RELAY ({ac.Name} via {relay.Name})" : $"CEC ({ac.Name})";
                return (true, true, ac, via);
            }
            bestDeny = linkReason;
        }

        for (int i = 0; i < Ship.All.Count; i++)
        {
            var other = Ship.All[i];
            if (!GodotObject.IsInstanceValid(other) || other == shooter || other.Side != side) continue;
            if (!HasLocalSensorTrack(other, threatPos, out _)) continue;
            if (AreConnected(shooter, other, out Node3D relay, out string linkReason))
            {
                string via = relay != null ? $"CEC RELAY ({other.Name} via {relay.Name})" : $"CEC ({other.Name})";
                return (true, true, other, via);
            }
            bestDeny = linkReason;
        }

        for (int i = 0; i < GatorVehicle.All.Count; i++)
        {
            var gv = GatorVehicle.All[i];
            if (!GodotObject.IsInstanceValid(gv) || gv.Side != side) continue;
            if (!HasLocalSensorTrack(gv, threatPos, out _)) continue;
            if (AreConnected(shooter, gv, out Node3D relay, out string linkReason))
            {
                string via = relay != null ? $"CEC RELAY ({gv.Name} via {relay.Name})" : $"CEC ({gv.Name})";
                return (true, true, gv, via);
            }
            bestDeny = linkReason;
        }

        return (false, false, null, bestDeny);
    }

    /// <summary>
    /// True when <paramref name="a"/> and <paramref name="b"/> can exchange Link 16 / CEC data directly or
    /// via a 1-hop airborne relay with <see cref="Ew.RangeShare"/> &gt;= <see cref="CecRules.CecMinLinkShare"/>.
    /// </summary>
    public static bool AreConnected(Node3D a, Node3D b) =>
        AreConnected(a, b, out _, out _);

    /// <summary>
    /// Detailed connectivity check returning any 1-hop airborne <paramref name="relay"/> used and a reason label.
    /// </summary>
    public static bool AreConnected(Node3D a, Node3D b, out Node3D relay, out string reason)
    {
        relay = null;
        if (a == null || b == null || !GodotObject.IsInstanceValid(a) || !GodotObject.IsInstanceValid(b))
        {
            reason = "INVALID UNIT";
            return false;
        }
        if (a == b)
        {
            reason = "SELF";
            return IsUnitAlive(a);
        }

        int sideA = SideOf(a);
        int sideB = SideOf(b);
        if (sideA < 0 || sideA != sideB)
        {
            reason = "DIFFERENT SIDE";
            return false;
        }

        var rules = CecRules.Load();
        if (CanDirectCecLink(a, b, rules, out string directReason))
        {
            reason = "DIRECT CEC";
            return true;
        }

        if (!Link16.IsUp(a) || !Link16.IsUp(b))
        {
            reason = "LINK 16 DOWN";
            return false;
        }
        if (DatalinkShareAt(a, rules) < rules.CecMinLinkShare || DatalinkShareAt(b, rules) < rules.CecMinLinkShare)
        {
            reason = "CEC DATALINK JAMMED";
            return false;
        }

        if (rules.AllowAirborneRelay)
        {
            for (int i = 0; i < Helicopter.All.Count; i++)
            {
                var h = Helicopter.All[i];
                if (!GodotObject.IsInstanceValid(h) || h.Side != sideA || h.Crashed || !h.IsAirborne) continue;
                if (CanDirectCecLink(a, h, rules, out _) && CanDirectCecLink(h, b, rules, out _))
                {
                    relay = h;
                    reason = $"1-HOP RELAY ({h.Name})";
                    return true;
                }
            }

            for (int i = 0; i < Aircraft.Aircraft.All.Count; i++)
            {
                var ac = Aircraft.Aircraft.All[i];
                if (!GodotObject.IsInstanceValid(ac) || ac.Side != sideA) continue;
                if (CanDirectCecLink(a, ac, rules, out _) && CanDirectCecLink(ac, b, rules, out _))
                {
                    relay = ac;
                    reason = $"1-HOP RELAY ({ac.Name})";
                    return true;
                }
            }
        }

        reason = directReason;
        return false;
    }

    /// <summary>
    /// True when <paramref name="unit"/> (<see cref="Ship"/>, <see cref="Helicopter"/>, or
    /// <see cref="Aircraft.Aircraft"/>) holds a threat at <paramref name="threatPos"/> with its own active radar
    /// above the radar horizon and unobstructed by terrain.
    /// </summary>
    public static bool HasLocalSensorTrack(Node3D unit, Vector3 threatPos, out string reason)
    {
        reason = "NO SENSOR";
        if (unit == null || !GodotObject.IsInstanceValid(unit)) return false;

        var vision = VisionRules.Load();
        float threatAlt = Mathf.Max(threatPos.Y, 0f);
        float horizDist = HorizontalDist(unit.GlobalPosition, threatPos);
        var emcon = EmconController.Resolve(unit);
        if (emcon != null && emcon.EffectiveSectorBlankHalfWidthDeg > 0f
            && emcon.IsBearingBlanked(EmconRules.BearingDeg(unit.GlobalPosition, threatPos)))
        {
            reason = "SECTOR BLANKED";
            return false;
        }

        if (unit is Ship sh)
        {
            if (sh.Sunk) { reason = "SUNK"; return false; }
            if (sh is Submarine sub && sub.CurrentDepthMeters > 19f) { reason = "SUBMERGED"; return false; }

            var sr = FindShipRadar(sh);
            if (sr != null && sr.AntennaCount > 0)
            {
                string fail = "RADAR OFF";
                for (int i = 0; i < sr.AntennaCount; i++)
                {
                    var m = sr.AntennaMount(i);
                    if (!sr.Working(m)) { fail = "RADAR OFF"; continue; }
                    if (CheckRadarGeometry(vision, sh, sh.GlobalPosition, m.Height, m.Set, threatPos, threatAlt, horizDist, out fail))
                    {
                        reason = "LOCAL RADAR";
                        return true;
                    }
                }
                reason = fail;
                return false;
            }

            if (!string.IsNullOrEmpty(sh.RadarPath) && RadarFit.Load(sh.RadarPath) is { } fit)
            {
                string fail = "NO RADAR";
                foreach (var m in fit.Mounts())
                {
                    bool sysUp = m.System == "" || DamageSystem.IsUp(sh, m.System);
                    bool emconOk = emcon == null || emcon.AllowsRadar(m.Set);
                    if (!sysUp || !emconOk) { fail = "RADAR OFF"; continue; }
                    if (CheckRadarGeometry(vision, sh, sh.GlobalPosition, m.Height, m.Set, threatPos, threatAlt, horizDist, out fail))
                    {
                        reason = "LOCAL RADAR";
                        return true;
                    }
                }
                reason = fail;
                return false;
            }

            if (sh.GetNodeOrNull<ShipVision>("Vision") is { Settings: { } vs } && vs.RadarRange > 0f)
            {
                if (vs.RadarSystem != "" && !DamageSystem.IsUp(sh, vs.RadarSystem))
                {
                    reason = "RADAR DAMAGED";
                    return false;
                }
                if (emcon != null && !emcon.AllowsRadar(null))
                {
                    reason = "EMCON";
                    return false;
                }
                float h = vs.RadarHeight > 0f ? vs.RadarHeight : CecRules.Load().DefaultShipRadarHeightM;
                if (horizDist > vision.Horizon(h, threatAlt, SightBy.Radar))
                {
                    reason = "BELOW HORIZON";
                    return false;
                }
                if (vision.LandBlocks && Sight.LandBetween(vision, sh, sh.GlobalPosition with { Y = 0f }, h, threatPos with { Y = 0f }, threatAlt))
                {
                    reason = "LAND MASKED";
                    return false;
                }
                reason = "LOCAL RADAR";
                return true;
            }

            reason = "NO RADAR";
            return false;
        }

        if (unit is Helicopter helo)
        {
            if (helo.Crashed || !helo.IsAirborne) { reason = "NOT AIRBORNE"; return false; }
            if (!helo.RadarWorking) { reason = "HELO RADAR OFF"; return false; }
            float h = Mathf.Max(helo.GlobalPosition.Y, 1f);
            return CheckRadarGeometry(vision, null, helo.GlobalPosition, h, helo.RadarSet, threatPos, threatAlt, horizDist, out reason);
        }

        if (unit is Aircraft.Aircraft ac)
        {
            if (!ac.RadarWorking) { reason = "AIRCRAFT RADAR OFF"; return false; }
            float h = Mathf.Max(ac.GlobalPosition.Y, 20f);
            return CheckRadarGeometry(vision, null, ac.GlobalPosition, h, ac.RadarSet, threatPos, threatAlt, horizDist, out reason);
        }

        if (unit is GatorVehicle gv)
        {
            if (gv.Destroyed || gv.Embarked) { reason = "UNAVAILABLE"; return false; }
            if (!gv.RadarWorking) { reason = "GATOR RADAR OFF"; return false; }
            float h = Mathf.Max(gv.AntennaElevationM, 4f);
            return CheckRadarGeometry(vision, null, gv.AntennaWorldPosition, h, gv.RadarSet, threatPos, threatAlt, horizDist, out reason);
        }

        return false;
    }

    /// <summary>Current datalink EW range share (0-1) at <paramref name="unit"/>'s position.</summary>
    public static float DatalinkShareAt(Node3D unit, CecRules rules = null)
    {
        if (unit == null || !GodotObject.IsInstanceValid(unit)) return 0f;
        rules ??= CecRules.Load();
        Node3D ownShip = unit as Ship ?? (unit as Helicopter)?.HostShip;
        return Ew.RangeShare(unit.GlobalPosition, EwBand.Datalink, rules.DatalinkJamResistance, ownShip);
    }

    private static bool CanDirectCecLink(Node3D a, Node3D b, CecRules rules, out string reason)
    {
        if (!Link16.IsUp(a) || !Link16.IsUp(b))
        {
            reason = "LINK 16 DOWN";
            return false;
        }
        if (!Link16.CanExchange(a, b))
        {
            reason = "OUT OF LINK 16 COVER";
            return false;
        }
        if (DatalinkShareAt(a, rules) < rules.CecMinLinkShare || DatalinkShareAt(b, rules) < rules.CecMinLinkShare)
        {
            reason = "CEC DATALINK JAMMED";
            return false;
        }
        reason = "DIRECT CEC";
        return true;
    }

    private static bool CheckRadarGeometry(
        VisionRules vision,
        Ship ownShip,
        Vector3 sensorPos,
        float radarHeight,
        RadarSettings set,
        Vector3 threatPos,
        float threatAlt,
        float horizDist,
        out string reason)
    {
        float h = radarHeight > 0f ? radarHeight : CecRules.Load().DefaultShipRadarHeightM;
        if (set != null)
        {
            if (horizDist < set.MinRange) { reason = "INSIDE BLIND ZONE"; return false; }
            if (horizDist > set.MaxRange * 1000f) { reason = "BEYOND RADAR RANGE"; return false; }
            if (set.MaxAltitude > 0f && threatAlt > set.MaxAltitude) { reason = "ABOVE RADAR BEAM"; return false; }
        }
        if (horizDist > vision.Horizon(h, threatAlt, SightBy.Radar))
        {
            reason = "BELOW HORIZON";
            return false;
        }
        if (vision.LandBlocks && Sight.LandBetween(vision, ownShip, sensorPos with { Y = 0f }, h, threatPos with { Y = 0f }, threatAlt))
        {
            reason = "LAND MASKED";
            return false;
        }
        reason = "LOCAL RADAR";
        return true;
    }

    private static ShipRadar FindShipRadar(Ship sh)
    {
        for (int i = 0; i < ShipRadar.All.Count; i++)
            if (ShipRadar.All[i].Ship == sh) return ShipRadar.All[i];
        return sh.GetNodeOrNull<ShipRadar>("Radar");
    }

    private static float HorizontalDist(Vector3 a, Vector3 b) =>
        new Vector2(b.X - a.X, b.Z - a.Z).Length();

    private static int SideOf(Node3D unit) => unit switch
    {
        Ship sh => sh.Side,
        Helicopter h => h.Side,
        Aircraft.Aircraft ac => ac.Side,
        GroundVehicleBase gv => gv.Side,
        _ => -1,
    };

    private static bool IsUnitAlive(Node3D unit) => unit switch
    {
        Ship sh => !sh.Sunk,
        Helicopter h => !h.Crashed,
        GroundVehicleBase gv => !gv.Destroyed,
        _ => true,
    };
}
