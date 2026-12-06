using System;
using Godot;
using NavalWargame.Ships.Hulls;
using NavalWargame.Weapons.Ew;
using NavalWargame.World;

namespace NavalWargame.Ships.Vision;

/// <summary>The ways a ship can see another.</summary>
public enum SightBy { None, Lookout, Radar, Infrared }

/// <summary>
/// Who sees whom. A way of seeing reaches: its reference range x the target's size for that way x the environment's
/// share (<see cref="Conditions"/>: weather, light, waves hiding low targets, sea clutter; <see cref="Ew"/>: jamming on
/// radar), never beyond the horizon of the two heights, and not through land. The best of the three ways counts.
/// </summary>
public static class Sight
{
    public static readonly SightBy[] Ways = { SightBy.Lookout, SightBy.Radar, SightBy.Infrared };

    public static string Word(SightBy by) => by switch { SightBy.Lookout => "lookouts", SightBy.Radar => "radar", SightBy.Infrared => "infrared", _ => "nothing" };

    /// <summary>Height of the land at a world point (m). Null = ask the observer ship's own terrain. Tests set their own.</summary>
    public static Func<Vector2, float> LandHeight;

    /// <summary>Range (m) of one way of seeing in the environment as it is now, before the horizon. Jam share 1 = no jamming.</summary>
    public static float OpenRange(VisionSettings observer, VisionSettings target, SightBy by, float jamShare = 1f)
    {
        float r = observer.RangeOf(by) * target.SizeFor(by);
        if (r <= 0f) return 0f;
        return by switch
        {
            SightBy.Lookout => Conditions.VisualRange(r, target.Height),
            SightBy.Radar => r * Conditions.RadarShare(target.Height) * Mathf.Clamp(jamShare, 0f, 1f),
            SightBy.Infrared => r * Conditions.InfraredShare,
            _ => 0f,
        };
    }

    /// <summary>Range (m) of one way of seeing now, cut by the horizon.</summary>
    public static float Range(VisionRules rules, VisionSettings observer, VisionSettings target, SightBy by, float jamShare = 1f) =>
        Mathf.Min(OpenRange(observer, target, by, jamShare), rules.Horizon(observer.HeightOf(by), target.Height, by));

    /// <summary>The longest range (m) of the three ways now, and which way gives it.</summary>
    public static float BestRange(VisionRules rules, VisionSettings observer, VisionSettings target, out SightBy way)
    {
        float best = 0f;
        way = SightBy.None;
        foreach (SightBy by in Ways)
        {
            float r = Range(rules, observer, target, by);
            if (r > best) { best = r; way = by; }
        }
        return best;
    }

    /// <summary>Does this ship see that one right now, and by which way? Ships without a vision file see nothing.</summary>
    public static SightBy Sees(ShipVision observer, ShipVision target)
    {
        if (observer == null || target == null || observer == target) return SightBy.None;
        Ship o = observer.Ship, t = target.Ship;
        VisionSettings os = observer.Settings, ts = target.Settings;
        if (o == null || t == null || os == null || ts == null || o.Sunk) return SightBy.None;
        if (IsDeepSubmerged(o) || IsDeepSubmerged(t)) return SightBy.None;
        var rules = VisionRules.Load();
        Vector3 op = o.GlobalPosition, tp = t.GlobalPosition;
        float d = new Vector2(tp.X - op.X, tp.Z - op.Z).Length();
        foreach (SightBy by in Ways)
        {
            if (os.RangeOf(by) <= 0f) continue;
            if (by == SightBy.Radar && Sensors.Radar.RadarRules.Load().FogUsesTracks) continue; // radar track files decide instead
            string sys = os.SystemOf(by);
            if (sys != "" && !DamageSystem.IsUp(o, sys)) continue;
            float jam = by == SightBy.Radar ? Ew.RangeShare(op + Vector3.Up * os.RadarHeight, EwBand.SearchRadar, os.RadarJamResistance, o) : 1f;
            if (d > Range(rules, os, ts, by, jam)) continue;
            if (rules.LandBlocks && LandBetween(rules, o, op, os.HeightOf(by), tp, ts.Height)) return SightBy.None; // land hides it from every way
            return by;
        }
        return SightBy.None;
    }

    /// <summary>Is land in the straight line from the observer's height to the target's top?</summary>
    public static bool LandBetween(VisionRules rules, Ship observer, Vector3 from, float fromHeight, Vector3 to, float toHeight)
    {
        Func<Vector2, float> land = LandHeight;
        if (land == null)
        {
            var islands = observer?.Islands ?? TerrainWorld.Current;
            if (islands == null || !GodotObject.IsInstanceValid(islands)) return false;
            land = islands.HeightAt;
        }
        var a = new Vector2(from.X, from.Z);
        var b = new Vector2(to.X, to.Z);
        float d = a.DistanceTo(b);
        int n = Mathf.Clamp(Mathf.CeilToInt(d / Mathf.Max(rules.LandCheckSpacing, 20f)), 2, 400);
        for (int i = 1; i < n; i++)
        {
            float k = (float)i / n;
            if (land(a.Lerp(b, k)) > Mathf.Lerp(fromHeight, toHeight, k)) return true;
        }
        return false;
    }

    /// <summary>Does any ship, aircraft, helicopter, or coastal ground unit of this side see that ship right now?</summary>
    public static SightBy SideSees(int side, ShipVision target, out Ship from) =>
        SideSees(side, target, out from, out _);

    /// <summary>Does any unit of <paramref name="side"/> see <paramref name="target"/> right now? Returns the spotting ship (if any) and reporter node.</summary>
    public static SightBy SideSees(int side, ShipVision target, out Ship from, out Node3D reporter)
    {
        from = null;
        reporter = null;
        if (target == null || target.Ship == null || !GodotObject.IsInstanceValid(target.Ship) || target.Ship.Sunk)
            return SightBy.None;
        if (IsDeepSubmerged(target.Ship))
            return SightBy.None;

        // 1. Friendly surface ships / periscope submarines
        foreach (var v in ShipVision.All)
        {
            if (!GodotObject.IsInstanceValid(v) || v.Ship == null || v.Ship.Side != side) continue;
            SightBy by = Sees(v, target);
            if (by != SightBy.None)
            {
                from = v.Ship;
                reporter = v.Ship;
                return by;
            }
        }

        var rules = VisionRules.Load();
        var ts = target.Settings;
        Vector3 tp = target.Ship.GlobalPosition;
        float targetH = ts?.Height ?? 12f;

        // 2. Airborne friendly helicopters (FLIR + visual lookout)
        foreach (var h in Aircraft.Helicopter.All)
        {
            if (h == null || !GodotObject.IsInstanceValid(h) || h.Crashed || h.Side != side) continue;
            if (h.State != Aircraft.HeloState.Airborne) continue;
            float flirBase = h.FlirEnabled ? (h.Settings?.FlirRange ?? 16000f) : 0f;
            SightBy by = EvaluateOpticalOrIr(rules, h.GlobalPosition, Mathf.Max(h.GlobalPosition.Y, 15f), tp, targetH, flirBase, 12000f, target.Ship);
            if (by != SightBy.None)
            {
                reporter = h;
                return by;
            }
        }

        // 3. Airborne friendly fixed-wing aircraft (EO/IR turret + visual lookout)
        foreach (var ac in Aircraft.Aircraft.All)
        {
            if (ac == null || !GodotObject.IsInstanceValid(ac) || ac.Side != side) continue;
            SightBy by = EvaluateOpticalOrIr(rules, ac.GlobalPosition, Mathf.Max(ac.GlobalPosition.Y, 30f), tp, targetH, 22000f, 14000f, target.Ship);
            if (by != SightBy.None)
            {
                reporter = ac;
                return by;
            }
        }

        // 4. Operational friendly coastal ground vehicles & fixed radar sites (coastal visual lookout)
        foreach (var gv in Vehicles.GroundVehicleBase.All)
        {
            if (gv == null || !GodotObject.IsInstanceValid(gv) || gv.Destroyed || gv.Side != side) continue;
            SightBy by = EvaluateOpticalOrIr(rules, gv.GlobalPosition, Mathf.Max(gv.GlobalPosition.Y + 4f, 4f), tp, targetH, 0f, 8000f, target.Ship);
            if (by != SightBy.None)
            {
                reporter = gv;
                return by;
            }
        }
        foreach (var fr in World.Theater.FixedRadarSite.All)
        {
            if (fr == null || !GodotObject.IsInstanceValid(fr) || !fr.IsOperational || fr.Side != side) continue;
            SightBy by = EvaluateOpticalOrIr(rules, fr.GlobalPosition, Mathf.Max(fr.GlobalPosition.Y + 12f, 12f), tp, targetH, 0f, 10000f, target.Ship);
            if (by != SightBy.None)
            {
                reporter = fr;
                return by;
            }
        }

        return SightBy.None;
    }

    /// <summary>Evaluates whether an elevated/airborne observer sees a surface target via FLIR/EO or visual lookout.</summary>
    public static SightBy EvaluateOpticalOrIr(
        VisionRules rules,
        Vector3 observerPos,
        float observerHeightM,
        Vector3 targetPos,
        float targetHeightM,
        float flirBaseRangeM,
        float visualBaseRangeM,
        Ship landContextShip = null)
    {
        float d = new Vector2(targetPos.X - observerPos.X, targetPos.Z - observerPos.Z).Length();

        if (flirBaseRangeM > 0f)
        {
            float irRange = Mathf.Min(
                flirBaseRangeM * Conditions.InfraredShare,
                rules.Horizon(observerHeightM, targetHeightM, SightBy.Infrared));
            if (d <= irRange)
            {
                if (!rules.LandBlocks || !LandBetween(rules, landContextShip, observerPos, observerHeightM, targetPos, targetHeightM))
                    return SightBy.Infrared;
            }
        }

        if (visualBaseRangeM > 0f)
        {
            float visRange = Mathf.Min(
                Conditions.VisualRange(visualBaseRangeM, targetHeightM),
                rules.Horizon(observerHeightM, targetHeightM, SightBy.Lookout));
            if (d <= visRange)
            {
                if (!rules.LandBlocks || !LandBetween(rules, landContextShip, observerPos, observerHeightM, targetPos, targetHeightM))
                    return SightBy.Lookout;
            }
        }

        return SightBy.None;
    }

    public static bool IsDeepSubmerged(Ship s) =>
        s is Submarine sub && !sub.AtPeriscopeOrSurface;
}
