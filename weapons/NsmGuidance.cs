using System.Collections.Generic;
using Godot;
using NavalWargame.Sensors.Radar;
using NavalWargame.Ships;
using NavalWargame.Ships.Vision;
using NavalWargame.Weapons.Ew;
using NavalWargame.World;

namespace NavalWargame.Weapons;

/// <summary>How a track-cued missile receives target updates after launch.</summary>
public enum MissileGuidanceMode
{
    FireAndForget,
    MidcourseUpdate,
}

/// <summary>Seeker physics family: passive imaging IR (NSM) vs. active emitting radar (Harpoon).</summary>
public enum MissileSeekerKind
{
    PassiveIir,
    ActiveRadar,
}

/// <summary>Launch targeting mode: Range &amp; Bearing Launch (RBL) on a track, or Bearing-Only Launch (BOL) down a corridor.</summary>
public enum MissileLaunchMode
{
    Rbl,
    Bol,
}

/// <summary>Terminal attack profile: sea-skimming into the hull side, or pop-up climb and steep dive onto the deck.</summary>
public enum MissileTerminalProfile
{
    SeaSkim,
    PopUp,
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
/// Pure sensor-to-track pairing, midcourse datalink, and terminal seeker rules for anti-ship missiles
/// (NSM passive IIR + datalink + ATR, and Harpoon active radar + fire-and-forget + RBL/BOL + HOJ).
/// </summary>
public static class NsmGuidance
{
    /// <summary>Can this radar track cue an RBL missile launch from <paramref name="launchPos"/>?</summary>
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
        var l16 = Sensors.Link.Link16Rules.Load();
        if (l16.MinLaunchTq > 0 && track.Hits > 0 && track.TrackQuality < l16.MinLaunchTq)
            return LaunchCheck.Deny($"track quality TQ{track.TrackQuality} < TQ{l16.MinLaunchTq}");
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

    /// <summary>Aspect-dependent radar cross-section (m^2) of a ship as seen from <paramref name="fromPos"/>.</summary>
    public static float ShipRcsFrom(Ship ship, Vector3 fromPos)
    {
        if (ship == null) return 0f;
        if (RadarEcho.For(ship) is { Settings: { } echo })
        {
            Vector3 toObs = (fromPos - ship.GlobalPosition) with { Y = 0f };
            float d = toObs.Length();
            float sinAspect = d > 1f ? Mathf.Abs(ship.Forward.Cross(toObs / d).Y) : 1f;
            float factor = Mathf.Lerp(echo.BowOnFactor, 1f, sinAspect);
            return Mathf.Max(echo.CrossSection * factor * echo.GrowthOrOne(RadarEcho.For(ship)), 0.05f);
        }
        return Mathf.Max(ship.Length * 5f, 10f);
    }

    private static float GrowthOrOne(this RadarEchoSettings _, RadarEcho echo) => echo != null ? echo.Growth : 1f;

    /// <summary>Height of a ship (m) for horizon and land checks.</summary>
    public static float ShipHeight(Ship ship)
    {
        if (ship == null) return 0f;
        if (VisionSettings.Load(ship.VisionPath) is { } vs) return vs.Height;
        if (RadarEcho.For(ship) is { Settings: { } echo }) return echo.Height;
        return 15f;
    }

    /// <summary>Effective seeker detection range (m) against <paramref name="candidate"/> right now.</summary>
    public static float SeekerEffectiveRange(NsmSettings s, float baseRange, float missileAlt, Ship candidate, Vector3? missilePos = null, Ship launcher = null)
    {
        if (s == null || candidate == null) return 0f;
        float r = baseRange;
        if (s.SeekerKind == MissileSeekerKind.ActiveRadar)
        {
            Vector3 mPos = missilePos ?? new Vector3(0, missileAlt, 0);
            float rcs = ShipRcsFrom(candidate, mPos);
            r *= Mathf.Pow(rcs / Mathf.Max(s.SeekerReferenceRcs, 1f), 0.25f);
            if (s.SeekerUsesWeather)
            {
                float w = Mathf.Clamp(Conditions.RadarShare(ShipHeight(candidate)), 0.05f, 1f);
                r *= Mathf.Pow(w, Mathf.Max(s.SeekerWeatherSensitivity, 0f));
            }
            float jamShare = Weapons.Ew.Ew.RangeShare(mPos, EwBand.RadarSeeker, s.SeekerJamResistance, launcher);
            r *= jamShare;
            if (s.SeekerUsesHorizon)
            {
                var vr = VisionRules.Load();
                r = Mathf.Min(r, vr.Horizon(Mathf.Max(missileAlt, 1f), ShipHeight(candidate), SightBy.Radar));
            }
            return Mathf.Max(r, 0f);
        }

        // Passive IIR
        if (s.SeekerUsesWeather) r *= Conditions.InfraredShare;
        if (VisionSettings.Load(candidate.VisionPath) is { } vs) r *= vs.InfraredSize;
        if (s.SeekerUsesHorizon)
        {
            var vr = VisionRules.Load();
            r = Mathf.Min(r, vr.Horizon(Mathf.Max(missileAlt, 1f), ShipHeight(candidate), SightBy.Infrared));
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
        float effRange = SeekerEffectiveRange(s, baseRange, missilePos.Y, candidate, missilePos, terrainOwner);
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
    /// Scans <paramref name="candidates"/> (defaults to <see cref="Ship.All"/>) and picks the best ship for the seeker
    /// to pair onto.
    /// - Passive IIR (NSM): lowest score = horizontal distance to <paramref name="expectedPoint"/> + ATR size mismatch penalty.
    /// - Active Radar (Harpoon): strongest radar return (largest RCS / range^4) inside the cone; if <paramref name="homeOnJam"/>
    ///   is enabled and no active return is visible (or a jammer is stronger), passively homes on a <see cref="EwBand.RadarSeeker"/> jammer.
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
        IEnumerable<Ship> candidates = null) =>
        SelectTarget(s, missilePos, missileForward, baseRange, coneWidthDeg, expectedPoint, expectedSize, launchSide, launcher,
            homeOnJam: s != null && s.AllowHomeOnJam && s.DefaultHomeOnJam, out bestScore, out _, candidates);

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
        bool homeOnJam,
        out float bestScore,
        out bool lockedByHoj,
        IEnumerable<Ship> candidates = null)
    {
        bestScore = float.MaxValue;
        lockedByHoj = false;
        if (s == null) return null;
        Ship best = null;

        if (s.SeekerKind == MissileSeekerKind.ActiveRadar)
        {
            float bestReturn = -1f;
            foreach (var ship in candidates ?? Ship.All)
            {
                if (ship == null || !GodotObject.IsInstanceValid(ship) || !ship.IsInsideTree() || ship.Sunk) continue;
                if (launcher != null && ship == launcher) continue;
                if (s.IgnoreOwnSide && launchSide >= 0 && ship.Side == launchSide) continue;
                if (!SeekerCanSeeShip(s, missilePos, missileForward, baseRange, coneWidthDeg, ship, launcher)) continue;

                float d = Mathf.Max(missilePos.DistanceTo(ship.GlobalPosition), 50f);
                float rcs = ShipRcsFrom(ship, missilePos);
                // Radar return strength proportional to RCS / R^4
                float ret = rcs / Mathf.Pow(d / 1000f, 4f);
                if (ret > bestReturn)
                {
                    bestReturn = ret;
                    best = ship;
                    bestScore = d;
                }
            }

            // Home-On-Jam fallback: if active radar acquired nothing and HOJ is enabled, lock the strongest RadarSeeker jammer in cone
            if (best == null && homeOnJam && s.AllowHomeOnJam)
            {
                float bestJam = 0f;
                var vr = VisionRules.Load();
                foreach (var j in Jammer.All)
                {
                    if (!GodotObject.IsInstanceValid(j) || !j.Working) continue;
                    Ship jShip = j.Ship;
                    if (jShip == null || !GodotObject.IsInstanceValid(jShip) || jShip.Sunk) continue;
                    if (launcher != null && jShip == launcher) continue;
                    if (s.IgnoreOwnSide && launchSide >= 0 && jShip.Side == launchSide) continue;
                    var js = j.Settings;
                    if (!js.Works(EwBand.RadarSeeker)) continue;
                    Vector3 rel = jShip.GlobalPosition - missilePos;
                    float d = rel.Length();
                    if (d > js.Range) continue;
                    if (d >= 1f && missileForward.AngleTo(rel / d) > Mathf.DegToRad(coneWidthDeg * 0.5f)) continue;
                    if (s.SeekerUsesHorizon)
                    {
                        if (d > vr.Horizon(Mathf.Max(missilePos.Y, 1f), ShipHeight(jShip), SightBy.Radar)) continue;
                        if (vr.LandBlocks && Sight.LandBetween(vr, launcher ?? jShip, missilePos, Mathf.Max(missilePos.Y, 1f), jShip.GlobalPosition, ShipHeight(jShip))) continue;
                    }
                    float power = js.Strength / Mathf.Max((d / 1000f) * (d / 1000f), 0.1f);
                    if (power > bestJam)
                    {
                        bestJam = power;
                        best = jShip;
                        bestScore = d;
                        lockedByHoj = true;
                    }
                }
            }
            return best;
        }

        // Passive IIR (NSM): closest to expected point + ATR size-class preference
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
