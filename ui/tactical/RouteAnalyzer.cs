using System.Collections.Generic;
using Godot;
using NavalWargame.Sensors.Radar;
using NavalWargame.Ships;
using NavalWargame.Weapons;

namespace NavalWargame.Ui.Tactical;

public enum RouteIssueSeverity { None, Caution, Danger }

/// <summary>One geometric or tactical warning along a planned missile route.</summary>
public readonly struct RouteIssue
{
    /// <summary>Leg index (0 = launcher -> WP1, etc.) or -1 for route-wide.</summary>
    public readonly int LegIndex;
    /// <summary>Waypoint index (0-based) if the issue is at a turn vertex, else -1.</summary>
    public readonly int WaypointIndex;
    public readonly RouteIssueSeverity Severity;
    public readonly string ShortTag;
    public readonly string Message;

    public RouteIssue(int legIndex, int waypointIndex, RouteIssueSeverity severity, string shortTag, string message)
    {
        LegIndex = legIndex;
        WaypointIndex = waypointIndex;
        Severity = severity;
        ShortTag = shortTag;
        Message = message;
    }
}

/// <summary>
/// Pure physics-based validation of a planned missile waypoint route:
///   - Turn overshoot: checks 4 g cruise turn lead R * tan(|theta|/2) against adjacent leg lengths (R ≈ 2,143 m at 290 m/s)
///   - Terminal rollout: checks that the final leg from the last WP to the predicted IP is long enough for turn rollout + seeker lock
///   - Terrain collision: checks island elevation along every leg against cruise altitude (8 m)
///   - Friendly / neutral ship corridor hazard: flags legs passing within 350 m of a friendly ship (blue-on-blue collision risk)
///   - Fuel / max range: flags legs that exceed the missile's MaxRange
/// </summary>
public static class RouteAnalyzer
{
    /// <summary>Thresholds live from <see cref="RouteRules"/> (route_rules.tres, Tuning screen).</summary>
    private static RouteRules R => RouteRules.Load();
    public static float CruiseSpeed => R.PlanningSpeed;
    public static float CruiseTurnRadius => R.CruiseTurnRadius;
    public static float MinFinalLeg => R.MinFinalLeg;
    public static float FriendlyCorridorMargin => R.FriendlyClearance;

    public static List<RouteIssue> Analyze(
        Node3D shooter,
        NsmSettings settings,
        MissileLaunchMode mode,
        RadarTrack targetTrack,
        IReadOnlyList<Vector3> waypoints,
        Vector3 bolDir,
        float bolDestructRange,
        float bolEnableDistance = 0f)
    {
        var issues = new List<RouteIssue>();
        if (shooter == null || !GodotObject.IsInstanceValid(shooter) || settings == null) return issues;
        Ship shooterShip = shooter as Ship;
        int shooterSide = shooterShip != null ? shooterShip.Side : (shooter is Aircraft.Aircraft ac ? ac.Side : -1);

        var pts = new List<Vector3> { shooter.GlobalPosition with { Y = 0f } };
        if (waypoints != null)
            for (int i = 0; i < waypoints.Count; i++) pts.Add(waypoints[i] with { Y = 0f });

        bool hasIp = mode == MissileLaunchMode.Rbl && targetTrack != null;
        if (hasIp)
        {
            Vector3 ip = NsmGuidance.PredictIntercept(pts[^1], TrackFiles.EstimateNow(targetTrack), targetTrack.Velocity, CruiseSpeed, settings.MaxRange) with { Y = 0f };
            pts.Add(ip);
        }
        else if (mode == MissileLaunchMode.Bol)
        {
            float wpLen = FireMissionPlanner.ComputeWaypointChainLength(shooter.GlobalPosition, waypoints);
            float rem = Mathf.Max(bolDestructRange - wpLen, 1000f);
            pts.Add(pts[^1] + (bolDir with { Y = 0f }).Normalized() * rem);
        }

        if (pts.Count < 2) return issues;

        // 1. Per-leg checks: terrain, friendly hull proximity, and cumulative max range
        float cumDist = 0f;
        var islands = shooterShip?.Islands ?? World.TerrainWorld.Current;
        bool hasIslands = islands != null && GodotObject.IsInstanceValid(islands);
        for (int leg = 0; leg < pts.Count - 1; leg++)
        {
            Vector3 a = pts[leg], b = pts[leg + 1];
            float len = a.DistanceTo(b);
            cumDist += len;
            if (cumDist > settings.MaxRange)
                issues.Add(new RouteIssue(leg, -1, RouteIssueSeverity.Danger, "OUT OF FUEL", $"Leg {leg + 1} exceeds {settings.ShortName} max range ({settings.MaxRange / 1000f:0} km)"));

            // Terrain collision along leg (cruise alt = 8 m)
            if (hasIslands && len > 100f)
            {
                int steps = Mathf.Clamp(Mathf.CeilToInt(len / Mathf.Max(R.TerrainSampleSpacing, 10f)), 2, 400);
                for (int s = 1; s < steps; s++)
                {
                    Vector3 p = a.Lerp(b, (float)s / steps);
                    if (islands.HeightAt(new Vector2(p.X, p.Z)) > R.TerrainHeight)
                    {
                        issues.Add(new RouteIssue(leg, -1, RouteIssueSeverity.Danger, "TERRAIN", $"Leg {leg + 1} crosses land (missile will impact terrain)"));
                        break;
                    }
                }
            }

            // Friendly ship collision hazard along leg
            foreach (var sh in Ship.All)
            {
                if (sh == null || !GodotObject.IsInstanceValid(sh) || sh.Sunk || sh == shooterShip || (shooterSide >= 0 && sh.Side != shooterSide)) continue;
                float dist = PointToSegmentDist2D(sh.GlobalPosition, a, b);
                if (dist < FriendlyCorridorMargin)
                {
                    issues.Add(new RouteIssue(leg, -1, RouteIssueSeverity.Caution, $"BLUE: {sh.Name}", $"Leg {leg + 1} passes within {dist:0} m of friendly {sh.Name}"));
                    break;
                }
            }
        }

        // 2. Turn-radius & overshoot checks at every waypoint vertex
        int wpCount = waypoints?.Count ?? 0;
        for (int wi = 0; wi < wpCount; wi++)
        {
            int vIdx = wi + 1;
            if (vIdx + 1 >= pts.Count) break;
            Vector2 inLeg = new(pts[vIdx].X - pts[vIdx - 1].X, pts[vIdx].Z - pts[vIdx - 1].Z);
            Vector2 outLeg = new(pts[vIdx + 1].X - pts[vIdx].X, pts[vIdx + 1].Z - pts[vIdx].Z);
            float inLen = inLeg.Length();
            float outLen = outLeg.Length();
            if (inLen < R.MinLegLength || outLen < R.MinLegLength)
            {
                issues.Add(new RouteIssue(vIdx, wi, RouteIssueSeverity.Danger, "TOO CLOSE", $"WP{wi + 1} is too close to an adjacent point (will overshoot)"));
                continue;
            }
            float theta = Mathf.Abs(inLeg.AngleTo(outLeg)); // 0 = straight, Pi = 180 deg U-turn
            float lead = theta >= Mathf.DegToRad(155f) ? 1e6f : CruiseTurnRadius * Mathf.Tan(theta * 0.5f);

            if (theta > Mathf.DegToRad(R.SharpTurnAngle))
            {
                issues.Add(new RouteIssue(vIdx, wi, RouteIssueSeverity.Danger, "SHARP TURN", $"WP{wi + 1} turn ({Mathf.RadToDeg(theta):0}°) is too sharp — missile will overshoot"));
            }
            else if (lead > inLen * R.TurnRoomShare || lead > outLen * R.TurnRoomShare)
            {
                bool isLastToTarget = hasIp && wi == wpCount - 1;
                string why = isLastToTarget
                    ? $"WP{wi + 1} turn ({Mathf.RadToDeg(theta):0}°, needs {lead / 1000f:0.0} km) is too tight before target — likely miss"
                    : $"WP{wi + 1} turn ({Mathf.RadToDeg(theta):0}°, needs {lead / 1000f:0.0} km) exceeds leg length — will overshoot";
                issues.Add(new RouteIssue(vIdx, wi, RouteIssueSeverity.Danger, "OVERSHOOT", why));
            }

            // Final leg from last WP to target IP needs enough straight-in distance for seeker lock & terminal manoeuvre
            if (hasIp && wi == wpCount - 1 && outLen < MinFinalLeg)
            {
                issues.Add(new RouteIssue(vIdx, wi, RouteIssueSeverity.Danger, "SHORT FINAL", $"Final leg from WP{wi + 1} to target is only {outLen:0} m (< {MinFinalLeg:0} m) — seeker may miss"));
            }
        }

        // 3. Air-launch minimum descent / sea-skim range feasibility check
        if (shooter is Aircraft.Aircraft launchAc)
        {
            float alt = launchAc.GlobalPosition.Y;
            float minSeaSkim = R.MinAirDescentRun(alt, settings);
            float minRecommended = R.MinAirLaunchRange(alt, settings);
            if (minSeaSkim > 0f)
            {
                if (hasIp)
                {
                    if (cumDist < minSeaSkim)
                    {
                        issues.Add(new RouteIssue(0, -1, RouteIssueSeverity.Danger, "TOO CLOSE / ALT",
                            $"Route ({cumDist / 1000f:0.0} km) is too short for {alt:0} m air drop — needs ≥ {minSeaSkim / 1000f:0.0} km to reach sea-skim (will overshoot)"));
                    }
                    else if (cumDist < minRecommended)
                    {
                        issues.Add(new RouteIssue(0, -1, RouteIssueSeverity.Caution, "SHORT AIR DROP",
                            $"Route ({cumDist / 1000f:0.0} km) leaves minimal sea-skim run after {alt:0} m descent (recommend ≥ {minRecommended / 1000f:0.0} km)"));
                    }
                }
                else if (mode == MissileLaunchMode.Bol)
                {
                    if (bolDestructRange < minRecommended)
                    {
                        issues.Add(new RouteIssue(0, -1, RouteIssueSeverity.Danger, "TOO CLOSE / ALT",
                            $"BOL destruct ({bolDestructRange / 1000f:0.0} km) is shorter than {alt:0} m descent + terminal run ({minRecommended / 1000f:0.0} km)"));
                    }
                    else if (bolEnableDistance > 0f && bolEnableDistance < minSeaSkim)
                    {
                        issues.Add(new RouteIssue(0, -1, RouteIssueSeverity.Caution, "EARLY SEEKER",
                            $"BOL seeker enable ({bolEnableDistance / 1000f:0.0} km) occurs before {alt:0} m descent reaches sea-skim (~{minSeaSkim / 1000f:0.0} km)"));
                    }
                }
            }
        }

        return issues;
    }

    private static float PointToSegmentDist2D(Vector3 p, Vector3 a, Vector3 b)
    {
        Vector2 p2 = new(p.X, p.Z), a2 = new(a.X, a.Z), b2 = new(b.X, b.Z);
        Vector2 ab = b2 - a2;
        float len2 = ab.LengthSquared();
        if (len2 < 1e-4f) return p2.DistanceTo(a2);
        float t = Mathf.Clamp((p2 - a2).Dot(ab) / len2, 0f, 1f);
        return p2.DistanceTo(a2 + ab * t);
    }
}
