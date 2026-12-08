using Godot;
using NavalWargame.Ships;
using NavalWargame.World;

namespace NavalWargame.Aircraft;

/// <summary>
/// Snapshot of true wind and ship-relative wind across a host ship's flight deck,
/// evaluated against a helicopter's SHOL (Ship-Helicopter Operating Limits) bow recovery envelope.
/// </summary>
public readonly struct FlightDeckWindReport
{
    /// <summary>Direction true wind is blowing FROM (deg, 0 = North, clockwise).</summary>
    public readonly float TrueFromDeg;
    /// <summary>True wind speed (kn).</summary>
    public readonly float TrueSpeedKn;
    /// <summary>Direction relative wind is blowing FROM in world compass degrees (0 = North).</summary>
    public readonly float RelFromWorldDeg;
    /// <summary>Relative wind angle off the ship's bow (-180..+180 deg; 0 = dead on bow, + = starboard, - = port).</summary>
    public readonly float RelAngleOffBowDeg;
    /// <summary>Relative wind speed across the flight deck (kn).</summary>
    public readonly float RelSpeedKn;
    /// <summary>Allowed ± off-bow angle envelope (deg).</summary>
    public readonly float EnvelopeDeg;
    /// <summary>True when relative wind is within ±EnvelopeDeg of the bow and below max wind speed.</summary>
    public readonly bool InEnvelope;

    public FlightDeckWindReport(float trueFromDeg, float trueSpeedKn, float relFromWorldDeg, float relAngleOffBowDeg, float relSpeedKn, float envelopeDeg, bool inEnvelope)
    {
        TrueFromDeg = trueFromDeg;
        TrueSpeedKn = trueSpeedKn;
        RelFromWorldDeg = relFromWorldDeg;
        RelAngleOffBowDeg = relAngleOffBowDeg;
        RelSpeedKn = relSpeedKn;
        EnvelopeDeg = envelopeDeg;
        InEnvelope = inEnvelope;
    }

    public string BowSideText =>
        Mathf.Abs(RelAngleOffBowDeg) < 1f ? "ON BOW"
        : RelAngleOffBowDeg > 0f ? $"{RelAngleOffBowDeg:0}° STBD"
        : $"{-RelAngleOffBowDeg:0}° PORT";
}

/// <summary>
/// Snapshot of relative wind-over-deck (WOD) for fixed-wing carrier launch and recovery envelopes.
/// </summary>
public readonly struct CarrierWodReport
{
    /// <summary>Direction true wind is blowing FROM (deg, 0 = North, clockwise).</summary>
    public readonly float TrueFromDeg;
    /// <summary>True wind speed (kn).</summary>
    public readonly float TrueSpeedKn;
    /// <summary>Direction relative wind is blowing FROM in world compass degrees (0 = North).</summary>
    public readonly float RelFromWorldDeg;
    /// <summary>Relative wind angle off the ship's bow (-180..+180 deg; 0 = dead on bow, + = starboard, - = port).</summary>
    public readonly float RelAngleOffBowDeg;
    /// <summary>Total relative wind speed across the flight deck (kn).</summary>
    public readonly float RelSpeedKn;
    /// <summary>Axial headwind component along the carrier bow (kn; negative means tailwind).</summary>
    public readonly float HeadwindKnots;
    /// <summary>Required minimum headwind WOD (kn).</summary>
    public readonly float MinWodKnots;
    /// <summary>Allowed ± off-bow angle envelope (deg).</summary>
    public readonly float EnvelopeDeg;
    /// <summary>Maximum safe relative wind speed (kn).</summary>
    public readonly float MaxWodKnots;
    /// <summary>True when carrier deck is not list-locked, WOD angle is within ±EnvelopeDeg, and headwind meets [MinWodKnots, MaxWodKnots].</summary>
    public readonly bool InEnvelope;

    public CarrierWodReport(
        float trueFromDeg,
        float trueSpeedKn,
        float relFromWorldDeg,
        float relAngleOffBowDeg,
        float relSpeedKn,
        float headwindKnots,
        float minWodKnots,
        float envelopeDeg,
        float maxWodKnots,
        bool inEnvelope)
    {
        TrueFromDeg = trueFromDeg;
        TrueSpeedKn = trueSpeedKn;
        RelFromWorldDeg = relFromWorldDeg;
        RelAngleOffBowDeg = relAngleOffBowDeg;
        RelSpeedKn = relSpeedKn;
        HeadwindKnots = headwindKnots;
        MinWodKnots = minWodKnots;
        EnvelopeDeg = envelopeDeg;
        MaxWodKnots = maxWodKnots;
        InEnvelope = inEnvelope;
    }
}

/// <summary>Computes True Wind and Relative Wind across a ship's flight deck from <see cref="Wind"/> and ship velocity.</summary>
public static class FlightDeckWind
{
    private const float MpsToKnots = 1.9438445f;

    public static FlightDeckWindReport Evaluate(Ship hostShip, Mh60rSettings settings = null)
    {
        return EvaluateForPlatform(hostShip, "MH-60R", settings);
    }

    /// <summary>
    /// Evaluates ship-class &amp; aircraft-specific flight-deck wind envelopes (SHOL / STOVL) for every aviation-capable ship:
    ///   - LHA-6 + F-35B STOVL: ±20° off bow, 10–45 kn relative WOD
    ///   - LHA-6 + MV-22B / MH-60R: ±30° off bow, 0–45 kn relative wind
    ///   - DDG-51 / Type 054B / LCS-2 + MH-60R: ±25° off bow, 0–40 kn relative wind
    /// </summary>
    public static FlightDeckWindReport EvaluateForPlatform(Ship hostShip, string aircraftTypeTag = "MH-60R", Mh60rSettings heloFallback = null)
    {
        ComputeRelativeWind(hostShip, out float trueFromDeg, out float trueSpeedKn, out float relFromWorldDeg, out float relOffBow, out float relSpeedKn, out float headwindKn, out bool listLocked);
        string mp = hostShip?.ModelPath ?? "";
        bool isLha = mp.Contains("lha", System.StringComparison.OrdinalIgnoreCase);
        bool isF35 = !string.IsNullOrEmpty(aircraftTypeTag) && aircraftTypeTag.Contains("F-35", System.StringComparison.OrdinalIgnoreCase);

        float maxOffBowDeg;
        float minWodKn = 0f;
        float maxRelKn;
        if (isLha && isF35)
        {
            maxOffBowDeg = 20f;
            minWodKn = 10f;
            maxRelKn = 45f;
        }
        else if (isLha)
        {
            maxOffBowDeg = 30f;
            maxRelKn = 45f;
        }
        else
        {
            maxOffBowDeg = heloFallback != null ? Mathf.Max(heloFallback.RecoveryWindMaxOffBowDeg, 25f) : 25f;
            maxRelKn = heloFallback != null ? heloFallback.RecoveryMaxRelWindKn : 40f;
        }

        bool inEnv = !listLocked
            && Mathf.Abs(relOffBow) <= maxOffBowDeg
            && headwindKn >= minWodKn
            && relSpeedKn <= maxRelKn;
        return new FlightDeckWindReport(trueFromDeg, trueSpeedKn, relFromWorldDeg, relOffBow, relSpeedKn, maxOffBowDeg, inEnv);
    }

    public static CarrierWodReport EvaluateCarrier(Ship hostShip, float minWodKnots, float maxOffBowDeg, float maxWodKnots)
    {
        ComputeRelativeWind(hostShip, out float trueFromDeg, out float trueSpeedKn, out float relFromWorldDeg, out float relOffBow, out float relSpeedKn, out float headwindKn, out bool listLocked);
        return BuildCarrierReport(trueFromDeg, trueSpeedKn, relFromWorldDeg, relOffBow, relSpeedKn, headwindKn, minWodKnots, maxOffBowDeg, maxWodKnots, listLocked);
    }

    public static CarrierWodReport EvaluateCarrier(float shipHeadingDeg, float shipSpeedKnots, bool listLocked, float minWodKnots, float maxOffBowDeg, float maxWodKnots)
    {
        float shipHdg = Mathf.PosMod(shipHeadingDeg, 360f);
        Vector3 shipFwd = Aircraft.DirFromHeading(shipHdg);
        Vector3 shipVel = shipFwd * (shipSpeedKnots / MpsToKnots);
        ComputeRelativeWindFromVector(shipHdg, shipFwd, shipVel, out float trueFromDeg, out float trueSpeedKn, out float relFromWorldDeg, out float relOffBow, out float relSpeedKn, out float headwindKn);
        return BuildCarrierReport(trueFromDeg, trueSpeedKn, relFromWorldDeg, relOffBow, relSpeedKn, headwindKn, minWodKnots, maxOffBowDeg, maxWodKnots, listLocked);
    }

    private static CarrierWodReport BuildCarrierReport(
        float trueFromDeg,
        float trueSpeedKn,
        float relFromWorldDeg,
        float relOffBow,
        float relSpeedKn,
        float headwindKn,
        float minWodKnots,
        float maxOffBowDeg,
        float maxWodKnots,
        bool listLocked)
    {
        bool inEnv = !listLocked
            && Mathf.Abs(relOffBow) <= maxOffBowDeg
            && headwindKn >= minWodKnots
            && relSpeedKn <= maxWodKnots;
        return new CarrierWodReport(trueFromDeg, trueSpeedKn, relFromWorldDeg, relOffBow, relSpeedKn, headwindKn, minWodKnots, maxOffBowDeg, maxWodKnots, inEnv);
    }

    private static void ComputeRelativeWind(
        Ship hostShip,
        out float trueFromDeg,
        out float trueSpeedKn,
        out float relFromWorldDeg,
        out float relOffBowDeg,
        out float relSpeedKn,
        out float headwindKnots,
        out bool listLocked)
    {
        Vector3 shipVel = Vector3.Zero;
        Vector3 shipFwd = Vector3.Forward;
        float shipHdg = 0f;
        listLocked = false;
        if (hostShip != null && GodotObject.IsInstanceValid(hostShip))
        {
            if (hostShip.IsInsideTree())
            {
                Vector3 fwd = hostShip.Forward with { Y = 0f };
                shipFwd = fwd.LengthSquared() > 1e-6f ? fwd.Normalized() : Vector3.Forward;
                shipHdg = hostShip.CurrentHeadingDeg;
            }
            else
            {
                shipHdg = hostShip.Rotation.LengthSquared() > 1e-6f ? hostShip.CurrentHeadingDeg : Mathf.PosMod(hostShip.HeadingDeg, 360f);
                shipFwd = Aircraft.DirFromHeading(shipHdg);
            }
            shipVel = shipFwd * hostShip.Speed;
            listLocked = hostShip.FlightDeckLockedByList;
        }

        ComputeRelativeWindFromVector(shipHdg, shipFwd, shipVel, out trueFromDeg, out trueSpeedKn, out relFromWorldDeg, out relOffBowDeg, out relSpeedKn, out headwindKnots);
    }

    private static void ComputeRelativeWindFromVector(
        float shipHdg,
        Vector3 shipFwd,
        Vector3 shipVel,
        out float trueFromDeg,
        out float trueSpeedKn,
        out float relFromWorldDeg,
        out float relOffBowDeg,
        out float relSpeedKn,
        out float headwindKnots)
    {
        Vector2 wDir = Wind.Direction.LengthSquared() > 1e-6f ? Wind.Direction.Normalized() : Vector2.Right;
        // Air mass velocity vector (blowing TOWARD wDir)
        Vector3 trueAirVel = new(wDir.X * Wind.Speed, 0f, wDir.Y * Wind.Speed);
        trueSpeedKn = Wind.Speed * MpsToKnots;
        Vector3 trueFromDir = -trueAirVel;
        trueFromDeg = trueFromDir.LengthSquared() > 1e-6f
            ? Mathf.PosMod(Mathf.RadToDeg(Mathf.Atan2(trueFromDir.X, -trueFromDir.Z)), 360f)
            : 0f;

        // Relative airflow felt on deck = air velocity - ship velocity
        Vector3 relAirVel = trueAirVel - shipVel;
        relSpeedKn = relAirVel.Length() * MpsToKnots;
        Vector3 relFromDir = -relAirVel;
        relFromWorldDeg = relFromDir.LengthSquared() > 1e-6f
            ? Mathf.PosMod(Mathf.RadToDeg(Mathf.Atan2(relFromDir.X, -relFromDir.Z)), 360f)
            : shipHdg;
        relOffBowDeg = Mathf.PosMod(relFromWorldDeg - shipHdg + 180f, 360f) - 180f;
        headwindKnots = relFromDir.Dot(shipFwd) * MpsToKnots;
    }
}
