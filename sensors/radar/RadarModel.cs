using Godot;
using NavalWargame.Ships;
using NavalWargame.Ships.Vision;
using NavalWargame.Weapons.Ew;
using NavalWargame.World;

namespace NavalWargame.Sensors.Radar;

/// <summary>One radar's return from one contact on one scan, with every term (dB) so readouts can show why.</summary>
public struct RadarReturn
{
    /// <summary>Return above the detection threshold (dB); detection chance comes from it.</summary>
    public float Db;
    public float Range, CrossSection;
    public float OwnDb, CrossDb, RangeDb, WeatherDb, ClutterDb, JamDb;
    /// <summary>Why the contact cannot be seen at all on this scan, or "" when it is in the radar's cover.</summary>
    public string Blocked;
    public bool InCover => Blocked == "";
}

/// <summary>
/// The return-strength rule. Return above the threshold (dB) =
/// own (10·log(power / reference power) + 2·(gain − reference gain) − the radar's losses)
/// + 10·log(cross-section / reference cross-section) + 40·log(reference range / range)
/// − weather − sea clutter − jamming.
/// The weather, sea-clutter and jamming terms come from the same environment values as the fog of war (a range share s
/// is a loss of −40·log s dB, so both agree), and the horizon and land checks are the fog of war's own.
/// </summary>
public static class RadarModel
{
    /// <summary>Random numbers for detection rolls and measurement noise. Tests seed it.</summary>
    public static readonly RandomNumberGenerator Rng = new();
    static RadarModel() => Rng.Randomize();

    /// <summary>Loss (dB) equal to keeping this share of range (fourth-power law).</summary>
    public static float ShareToDb(float share) => -40f * Mathf.Log(Mathf.Clamp(share, 1e-4f, 1f)) / Mathf.Log(10f);

    public static float Db10(float x) => 10f * Mathf.Log(Mathf.Max(x, 1e-9f)) / Mathf.Log(10f);

    /// <summary>The radar's own strength against the reference radar (dB).</summary>
    public static float OwnDb(RadarRules rules, RadarSettings r) =>
        Db10(r.Power / Mathf.Max(rules.ReferencePower, 1e-6f)) + 2f * (r.AntennaGain - rules.ReferenceGain) - r.Losses;

    public static float WeatherDb(RadarSettings r) => ShareToDb(Conditions.Settings.Weather.RadarRangeShare) * Mathf.Max(r.WeatherSensitivity, 0f);

    /// <summary>Sea-clutter loss (dB) on a contact this high (m) moving this fast (m/s), in today's sea state.</summary>
    public static float ClutterDb(RadarSettings r, float height, float speed)
    {
        var s = Conditions.Settings;
        if (height >= s.SeaClutterHeight) return 0f;
        float share = Mathf.Max(1e-4f, 1f - s.SeaClutterLossPerSeaState * s.RoughSteps(Conditions.SeaState));
        float db = ShareToDb(share);
        if (speed >= r.DopplerSpeed) db *= 1f - Mathf.Clamp(r.ClutterRejection, 0f, 1f);
        return db;
    }

    /// <summary>Return (dB above threshold) at this range with no jamming, horizon or land.</summary>
    public static float OpenDb(RadarRules rules, RadarSettings r, float range, float crossSection, float height, float speed) =>
        OwnDb(rules, r) + Db10(crossSection / Mathf.Max(rules.ReferenceCrossSection, 1e-6f))
        + 40f * Mathf.Log(Mathf.Max(rules.ReferenceRange, 0.001f) * 1000f / Mathf.Max(range, 1f)) / Mathf.Log(10f)
        - WeatherDb(r) - ClutterDb(r, height, speed);

    /// <summary>Range (m) at which the return is at the threshold (50% per scan) now, no jamming, cut by the horizon and the
    /// display limit; <paramref name="cut"/> says which cut it (" h", " max") or "".</summary>
    public static float DetectionRange(RadarRules rules, RadarSettings r, float mastHeight, float crossSection, float height, float speed, out string cut)
    {
        cut = "";
        if (crossSection <= 0f) return 0f;
        float atRef = OpenDb(rules, r, rules.ReferenceRange * 1000f, crossSection, height, speed);
        float range = rules.ReferenceRange * 1000f * Mathf.Pow(10f, atRef / 40f);
        float hz = VisionRules.Load().Horizon(mastHeight, height, SightBy.Radar);
        float max = r.MaxRange * 1000f;
        if (r.MaxAltitude > 0f && height > r.MaxAltitude) { cut = " (above the beam)"; return 0f; }
        if (hz < range && hz <= max) { cut = " h"; range = hz; }
        if (max < range) { cut = " max"; range = max; }
        return range;
    }

    /// <summary>The full return from one contact for a radar at this point (antenna height included) on this ship.</summary>
    public static RadarReturn Compute(RadarRules rules, RadarSettings r, Vector3 antenna, float antennaHeight, Ship own, RadarEcho echo)
    {
        var ret = new RadarReturn { Blocked = "" };
        var es = echo.Settings;
        Vector3 tp = echo.Body.GlobalPosition;
        float height = echo.TopHeight;
        Vector2 d = new(tp.X - antenna.X, tp.Z - antenna.Z);
        float range = d.Length();
        ret.Range = range;
        if (range < r.MinRange) { ret.Blocked = "inside the blind zone"; return ret; }
        if (range > r.MaxRange * 1000f) { ret.Blocked = "beyond the display range"; return ret; }
        if (r.MaxAltitude > 0f && height > r.MaxAltitude) { ret.Blocked = "above the beam"; return ret; }
        var vision = VisionRules.Load();
        if (range > vision.Horizon(antennaHeight, height, SightBy.Radar)) { ret.Blocked = "below the horizon"; return ret; }

        // aspect: angle between the contact's heading and the line of sight
        Vector3 fwd = -echo.Body.GlobalBasis.Z;
        Vector2 f = new(fwd.X, fwd.Z);
        float off = f.LengthSquared() > 1e-6f && range > 1f ? Mathf.RadToDeg(f.Normalized().AngleTo(-d / range)) : 90f;
        float cs = es.CrossSectionAt(off) * echo.Growth * Mathf.Max(echo.SignatureMultiplier, 0f);
        ret.CrossSection = cs;
        if (cs <= 0f) { ret.Blocked = "no echo"; return ret; }

        ret.OwnDb = OwnDb(rules, r);
        ret.CrossDb = Db10(cs / Mathf.Max(rules.ReferenceCrossSection, 1e-6f));
        ret.RangeDb = 40f * Mathf.Log(Mathf.Max(rules.ReferenceRange, 0.001f) * 1000f / Mathf.Max(range, 1f)) / Mathf.Log(10f);
        ret.WeatherDb = WeatherDb(r);
        ret.ClutterDb = ClutterDb(r, height, echo.Speed);
        ret.JamDb = ShareToDb(Ew.RangeShare(antenna, EwBand.SearchRadar, r.JamResistance, own));
        ret.Db = ret.OwnDb + ret.CrossDb + ret.RangeDb - ret.WeatherDb - ret.ClutterDb - ret.JamDb;

        if (vision.LandBlocks && Sight.LandBetween(vision, own, antenna with { Y = 0f }, antennaHeight, tp with { Y = 0f }, height))
            ret.Blocked = "land in between";
        return ret;
    }

    /// <summary>Position error (m, one standard deviation) of one detection: bearing and range error at the threshold,
    /// shrinking with the square root of the signal-to-noise ratio.</summary>
    public static float MeasureError(RadarSettings r, float range, float marginDb)
    {
        float atThreshold = Mathf.Sqrt(Mathf.Pow(range * r.BearingErrorMrad * 0.001f, 2f) + r.RangeError * r.RangeError);
        return atThreshold / Mathf.Sqrt(Mathf.Max(1f, Mathf.Pow(10f, marginDb / 10f)));
    }

    /// <summary>A measured position: the true one plus a random error of this size (horizontal).</summary>
    public static Vector3 Measure(Vector3 truth, float error)
    {
        float a = Rng.RandfRange(0f, Mathf.Tau);
        float g = Rng.Randfn(0f, error);
        return truth + new Vector3(Mathf.Cos(a) * g, 0f, Mathf.Sin(a) * g);
    }
}
