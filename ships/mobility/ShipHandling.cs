using Godot;

namespace NavalWargame.Ships.Mobility;

/// <summary>
/// The handling rules running for one ship, plain C# (no nodes), so readouts and tests use the same code as the game.
/// Speed eases toward the ordered speed at the class's acceleration or deceleration, capped by the top speed for the
/// sea state and by damage. The rudder swings to its order over <see cref="MobilitySettings.RudderTime"/>; the rate of turn
/// at full rudder is speed over the turn radius, and turning costs speed. A heading order steers by itself and eases
/// the rudder off in time not to overshoot.
/// </summary>
public sealed class ShipHandling
{
    public MobilitySettings S;
    /// <summary>Speed through the water (m/s).</summary>
    public float Speed;
    /// <summary>Ordered speed (m/s), capped by the top speed.</summary>
    public float OrderedSpeed;
    /// <summary>Heading (deg, 0 = north, clockwise).</summary>
    public float HeadingDeg;
    /// <summary>Ordered heading (deg); NaN = keep the rudder order instead.</summary>
    public float OrderedHeadingDeg = float.NaN;
    /// <summary>Rudder order (-1 full port to 1 full starboard), used when there is no heading order.</summary>
    public float Rudder;
    /// <summary>Rudder angle now, as a share of full rudder (-1 to 1); swings toward the order over the rudder time.</summary>
    public float RudderNow { get; private set; }
    /// <summary>Rate of turn now (deg/s, positive = to starboard).</summary>
    public float TurnRateDeg { get; private set; }
    /// <summary>Top speed allowed this step (m/s): sea state and damage included.</summary>
    public float TopSpeedNow { get; private set; }

    public ShipHandling(MobilitySettings s) => S = s;

    /// <param name="seaState">Sea state now (0-9).</param>
    /// <param name="damageShare">Share of speed damage leaves (0-1).</param>
    public void Step(float dt, int seaState, float damageShare)
    {
        if (S == null || dt <= 0f) return;
        TopSpeedNow = S.TopSpeedMs(seaState) * Mathf.Clamp(damageShare, 0f, 1f);
        float maxRate = S.MaxTurnRateDeg(Speed, seaState);

        float order = Mathf.Clamp(Rudder, -1f, 1f);
        if (!float.IsNaN(OrderedHeadingDeg))
        {
            float err = Mathf.Wrap(OrderedHeadingDeg - HeadingDeg, -180f, 180f);
            // heading still covered while the rudder comes back to straight: rate falls linearly over RudderTime x |rudder|
            float lead = 0.5f * Mathf.Abs(TurnRateDeg) * Mathf.Max(S.RudderTime, 0f) * Mathf.Abs(RudderNow);
            float rem = Mathf.Abs(err) - lead;
            order = rem <= 0f ? 0f : Mathf.Sign(err) * Mathf.Clamp(rem / 3f, 0.05f, 1f);
            if (Mathf.Abs(err) < 0.05f && Mathf.Abs(TurnRateDeg) < 0.05f) order = 0f;
        }
        float swing = S.RudderTime > 0f ? dt / S.RudderTime : 1f;
        RudderNow = Mathf.MoveToward(RudderNow, order, swing);
        TurnRateDeg = RudderNow * maxRate;

        float turnShare = Mathf.Abs(RudderNow);
        float want = Mathf.Min(Mathf.Max(OrderedSpeed, 0f), TopSpeedNow) * (1f - Mathf.Clamp(S.TurnSpeedLoss, 0f, 1f) * turnShare);
        float rate = (want > Speed ? S.Acceleration : S.Deceleration) * MobilitySettings.Knot;
        Speed = Mathf.MoveToward(Speed, want, Mathf.Max(rate, 0f) * dt);
        HeadingDeg = Mathf.Wrap(HeadingDeg + TurnRateDeg * dt, 0f, 360f);
    }
}
