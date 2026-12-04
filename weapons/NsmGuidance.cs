using System.Collections.Generic;
using Godot;
using NavalWargame.Sensors.Radar;
using NavalWargame.Ships;
using NavalWargame.Ships.Vision;
using NavalWargame.Weapons.Ew;
using NavalWargame.World;

namespace NavalWargame.Weapons;

/// <summary>
/// How a track-cued missile receives target updates after launch.
/// <see cref="FireAndForget"/> flies strictly on the launch-time track estimate (hook for fire-and-forget missiles);
/// <see cref="MidcourseUpdate"/> refreshes its expected target point from the launching side's track files over a
/// datalink until the terminal seeker activates.
/// </summary>
public enum MissileGuidanceMode
{
    FireAndForget,
    MidcourseUpdate,
}

/// <summary>Result of checking whether a radar track is good enough to cue a missile launch.</summary>
public readonly struct LaunchCheck
{
    public readonly bool Allowed;
    public readonly string Reason;

    public LaunchCheck(bool allowed, string reason)
    {
        Allowed = allowed;
        Reason = reason;
    }

    public static LaunchCheck Ok() => new(true, "ok");
    public static LaunchCheck Deny(string reason) => new(false, reason);
}

/// <summary>
/// Pure sensor-to-track pairing and terminal seeker rules for the Naval Strike Missile (and a reusable
/// fire-and-forget / midcourse-datalink hook for other track-cued missiles).
/// Nothing here reads a ship's true position during launch cueing or midcourse: launch and datalink updates use only
/// the launching side's <see cref="RadarTrack"/> estimates, while the terminal passive imaging IR seeker scans all
/// ships in its field of view and pairs onto the best match by rules (distance to expected point, ATR size class,
/// weather, horizon and land).
/// </summary>
public static class NsmGuidance
{
    /// <summary>Can this radar track cue an NSM launch from <paramref name="launchPos"/>?</summary>
    public static LaunchCheck CanFireOn(NsmSettings s, RadarTrack track, Vector3 launchPos)
    {
        if (s == null) return LaunchCheck.Deny("no settings");
        if (track == null) return LaunchCheck.Deny("no track");
        if (s.RequireFirmTrack)
        {
            if (track.State == TrackState.Tentative) return LaunchCheck.Deny("track tentative");
            if (track.State == TrackState.Coasting && !s.AllowCoastingTrack) return LaunchCheck.Deny("track coasting");
        }
        if (track.Quality < s.MinTrackQuality)
            return LaunchCheck.Deny($"quality {track.Quality:0.00} < {s.MinTrackQuality:0.00}");
        if (s.MaxTrackError > 0f && track.Error > s.MaxTrackError)
            return LaunchCheck.Deny($"error {track.Error:0} m > {s.MaxTrackError:0} m");
        if (s.RejectAirTracks && track.Category == TrackCategory.Air)
            return LaunchCheck.Deny("air track");
        Vector3 est = TrackFiles.EstimateNow(track);
        float range = new Vector2(est.X - launchPos.X, est.Z - launchPos.Z).Length();
        if (range > s.MaxRange)
            return LaunchCheck.Deny($"out of range ({range / 1000f:0.#} km > {s.MaxRange / 1000f:0.#} km)");
        return LaunchCheck.Ok();
    }

    /// <summary>
    /// Predicted horizontal intercept point built strictly from a track's estimated position and velocity (never the
    /// target's true state). Two-pass lead clamped to the missile's flight envelope.
    /// </summary>
    public static Vector3 PredictIntercept(Vector3 fromPos, Vector3 trackPos, Vector3 trackVel, float missileSpeed, float maxRange = 185000f)
    {
        float speed = Mathf.Max(missileSpeed, 50f);
        float maxT = Mathf.Max(maxRange / speed, 10f);
        Vector3 flatPos = trackPos with { Y = 0f };
        Vector3 flatVel = trackVel with { Y = 0f };
        float d = new Vector2(flatPos.X - fromPos.X, flatPos.Z - fromPos.Z).Length();
        float t = Mathf.Clamp(d / speed, 0f, maxT);
        Vector3 ip = flatPos + flatVel * t;
        d = new Vector2(ip.X - fromPos.X, ip.Z - fromPos.Z).Length();
        t = Mathf.Clamp(d / speed, 0f, maxT);
        return flatPos + flatVel * t;
    }

    /// <summary>
    /// Can a missile in flight receive a midcourse datalink update from <paramref name="track"/> right now?
    /// Respects <paramref name="mode"/> (fire-and-forget always returns false), track liveness/quality,
    /// <see cref="NsmSettings.UseNetworkTracks"/>, and <see cref="EwBand.Datalink"/> jamming.
    /// </summary>
    public static bool CanReceiveUpdate(
        NsmSettings s,
        MissileGuidanceMode mode,
        RadarTrack track,
        Vector3 missilePos,
        Ship launcher,
        out float effectiveRange)
    {
        effectiveRange = 0f;
        if (s == null || mode != MissileGuidanceMode.MidcourseUpdate || track == null) return false;
        // Track must still be held by its side (not dropped).
        var sideTracks = TrackFiles.Of(track.Side);
        bool held = false;
        for (int i = 0; i < sideTracks.Count; i++)
            if (sideTracks[i] == track) { held = true; break; }
        if (!held) return false;
        if (!track.Live || track.Quality < s.DatalinkMinQuality) return false;
        if (s.MaxTrackError > 0f && track.Error > s.MaxTrackError * 1.5f) return false;

        Ship sender = s.UseNetworkTracks && track.LastShip != null && GodotObject.IsInstanceValid(track.LastShip) && !track.LastShip.Sunk
            ? track.LastShip
            : launcher;
        if (!s.UseNetworkTracks && (launcher == null || !GodotObject.IsInstanceValid(launcher) || launcher.Sunk || track.LastShip != launcher))
            return false;
        if (sender == null || !GodotObject.IsInstanceValid(sender) || sender.Sunk)
            return false;

        float jamShare = Weapons.Ew.Ew.RangeShare(missilePos, EwBand.Datalink, s.DatalinkJamResistance, launcher);
        effectiveRange = s.DatalinkRange * jamShare;
        float d = new Vector2(missilePos.X - sender.GlobalPosition.X, missilePos.Z - sender.GlobalPosition.Z).Length();
        return d <= effectiveRange;
    }

    /// <summary>Maps a real ship to the same size class (<see cref="TrackSize"/>) used by radar track classification.</summary>
    public static TrackSize ShipSizeClass(Ship ship, RadarRules rules = null)
    {
        if (ship == null) return TrackSize.Unknown;
        rules ??= RadarRules.Load();
        if (RadarEcho.For(ship) is { Settings: { } echo })
        {
            float cs = echo.CrossSection;
            return cs < rules.SmallBelow ? TrackSize.Small : cs > rules.LargeAbove ? TrackSize.Large : TrackSize.Medium;
        }
        return ship.Length < 60f ? TrackSize.Small : ship.Length > 160f ? TrackSize.Large : TrackSize.Medium;
    }

    /// <summary>Height of a ship (m) for IR horizon and land checks.</summary>
    public static float ShipHeight(Ship ship)
    {
        if (ship == null) return 0f;
        if (VisionSettings.Load(ship.VisionPath) is { } vs) return vs.Height;
        if (RadarEcho.For(ship) is { Settings: { } echo }) return echo.Height;
        return 15f;
    }

    /// <summary>Effective passive IR seeker detection range (m) against <paramref name="candidate"/> right now.</summary>
    public static float SeekerEffectiveRange(NsmSettings s, float baseRange, float missileAlt, Ship candidate)
    {
        if (s == null || candidate == null) return 0f;
        float r = baseRange;
        if (s.SeekerUsesWeather) r *= Conditions.InfraredShare;
        if (VisionSettings.Load(candidate.VisionPath) is { } vs) r *= vs.InfraredSize;
        if (s.SeekerUsesHorizon)
        {
            var vr = VisionRules.Load();
            float hz = vr.Horizon(Mathf.Max(missileAlt, 1f), ShipHeight(candidate), SightBy.Infrared);
            r = Mathf.Min(r, hz);
        }
        return Mathf.Max(r, 0f);
    }

    /// <summary>Can the seeker physically see <paramref name="candidate"/> right now (cone, effective range, horizon, land)?</summary>
    public static bool SeekerCanSeeShip(
        NsmSettings s,
        Vector3 missilePos,
        Vector3 missileForward,
        float baseRange,
        float coneWidthDeg,
        Ship candidate,
        Ship terrainOwner = null)
    {
        if (candidate == null || !GodotObject.IsInstanceValid(candidate) || !candidate.IsInsideTree() || candidate.Sunk)
            return false;
        Vector3 targetPos = candidate.GlobalPosition;
        Vector3 rel = targetPos - missilePos;
        float d = rel.Length();
        float effRange = SeekerEffectiveRange(s, baseRange, missilePos.Y, candidate);
        if (d > effRange) return false;
        if (d >= 1f)
        {
            Vector3 dir = rel / d;
            if (missileForward.AngleTo(dir) > Mathf.DegToRad(coneWidthDeg * 0.5f))
                return false;
        }
        if (s.SeekerUsesHorizon)
        {
            var vr = VisionRules.Load();
            if (vr.LandBlocks && Sight.LandBetween(vr, terrainOwner ?? candidate, missilePos, Mathf.Max(missilePos.Y, 1f), targetPos, ShipHeight(candidate)))
                return false;
        }
        return true;
    }

    /// <summary>
    /// Scans <paramref name="candidates"/> (defaults to <see cref="Ship.All"/>) and picks the best ship for the
    /// passive IR seeker to pair onto. Lower score wins: horizontal distance from <paramref name="expectedPoint"/>,
    /// plus <see cref="NsmSettings.SizeMismatchPenalty"/> when ATR size matching is on and the candidate's size class
    /// does not match <paramref name="expectedSize"/>.
    /// </summary>
    public static Ship SelectTarget(
        NsmSettings s,
        Vector3 missilePos,
        Vector3 missileForward,
        float baseRange,
        float coneWidthDeg,
        Vector3 expectedPoint,
        TrackSize expectedSize,
        int launchSide,
        Ship launcher,
        out float bestScore,
        IEnumerable<Ship> candidates = null)
    {
        bestScore = float.MaxValue;
        if (s == null) return null;
        Ship best = null;
        var radarRules = RadarRules.Load();
        foreach (var ship in candidates ?? Ship.All)
        {
            if (ship == null || !GodotObject.IsInstanceValid(ship) || !ship.IsInsideTree() || ship.Sunk) continue;
            if (launcher != null && ship == launcher) continue;
            if (s.IgnoreOwnSide && launchSide >= 0 && ship.Side == launchSide) continue;
            if (!SeekerCanSeeShip(s, missilePos, missileForward, baseRange, coneWidthDeg, ship, launcher)) continue;

            float distToExpected = new Vector2(ship.GlobalPosition.X - expectedPoint.X, ship.GlobalPosition.Z - expectedPoint.Z).Length();
            float penalty = 0f;
            if (s.SeekerMatchSize && expectedSize != TrackSize.Unknown)
            {
                TrackSize actual = ShipSizeClass(ship, radarRules);
                if (actual != TrackSize.Unknown && actual != expectedSize)
                    penalty = s.SizeMismatchPenalty;
            }
            float score = distToExpected + penalty;
            if (score < bestScore)
            {
                bestScore = score;
                best = ship;
            }
        }
        return best;
    }
}
