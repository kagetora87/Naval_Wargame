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

/// <summary>Computes True Wind and Relative Wind across a ship's flight deck from <see cref="Wind"/> and ship velocity.</summary>
public static class FlightDeckWind
{
    private const float MpsToKnots = 1.9438445f;

    public static FlightDeckWindReport Evaluate(Ship hostShip, Mh60rSettings settings = null)
    {
        settings ??= Mh60rSettings.Load();
        Vector2 wDir = Wind.Direction.LengthSquared() > 1e-6f ? Wind.Direction.Normalized() : Vector2.Right;
        // Air mass velocity vector (blowing TOWARD wDir)
        Vector3 trueAirVel = new(wDir.X * Wind.Speed, 0f, wDir.Y * Wind.Speed);
        float trueSpeedKn = Wind.Speed * MpsToKnots;
        Vector3 trueFromDir = -trueAirVel;
        float trueFromDeg = trueFromDir.LengthSquared() > 1e-6f
            ? Mathf.PosMod(Mathf.RadToDeg(Mathf.Atan2(trueFromDir.X, -trueFromDir.Z)), 360f)
            : 0f;

        Vector3 shipVel = Vector3.Zero;
        float shipHdg = 0f;
        if (hostShip != null && GodotObject.IsInstanceValid(hostShip))
        {
            shipVel = (hostShip.Forward with { Y = 0f }).Normalized() * hostShip.Speed;
            shipHdg = hostShip.CurrentHeadingDeg;
        }

        // Relative airflow felt on deck = air velocity - ship velocity
        Vector3 relAirVel = trueAirVel - shipVel;
        float relSpeedKn = relAirVel.Length() * MpsToKnots;
        Vector3 relFromDir = -relAirVel;
        float relFromWorldDeg = relFromDir.LengthSquared() > 1e-6f
            ? Mathf.PosMod(Mathf.RadToDeg(Mathf.Atan2(relFromDir.X, -relFromDir.Z)), 360f)
            : shipHdg;
        float relOffBow = Mathf.PosMod(relFromWorldDeg - shipHdg + 180f, 360f) - 180f;

        bool inEnv = Mathf.Abs(relOffBow) <= settings.RecoveryWindMaxOffBowDeg && relSpeedKn <= settings.RecoveryMaxRelWindKn;
        return new FlightDeckWindReport(trueFromDeg, trueSpeedKn, relFromWorldDeg, relOffBow, relSpeedKn, settings.RecoveryWindMaxOffBowDeg, inEnv);
    }
}
