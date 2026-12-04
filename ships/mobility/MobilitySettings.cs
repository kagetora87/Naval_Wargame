using System.Collections.Generic;
using Godot;
using NavalWargame.Weapons.Damage.Rules;

namespace NavalWargame.Ships.Mobility;

/// <summary>
/// How one ship class moves: top speed, how fast it gains and loses speed, its turn circle, and what rough seas cost it.
/// Game-level handling, as in other naval strategy games: every number is a speed, a time or a distance the player sees.
/// A ship points at this file through <see cref="Ship.MobilityPath"/>. Files: `res://ships/mobility/&lt;class&gt;_mobility.tres`.
/// The running model is <see cref="ShipHandling"/> (plain C#), so the readout and the tests use the game's own code.
/// </summary>
[GlobalClass]
public partial class MobilitySettings : Resource, IReadout
{
    public const string Root = "res://ships/mobility";
    public const float Knot = 0.514444f;

    /// <summary>Name shown to the player and on the Tuning screen.</summary>
    [Export] public string DisplayName = "Mobility";

    [ExportGroup("Speed")]
    /// <summary>Top speed in calm water (kn). Placeholder.</summary>
    [Export] public float TopSpeed = 30f;
    /// <summary>Speed gained per second when speeding up (kn/s). Placeholder.</summary>
    [Export] public float Acceleration = 0.5f;
    /// <summary>Speed lost per second when slowing down (kn/s). Placeholder.</summary>
    [Export] public float Deceleration = 0.5f;

    [ExportGroup("Turning")]
    /// <summary>Diameter of the circle the ship turns in with full rudder (m). Rate of turn is speed over radius, so a
    /// slow ship turns slowly in the same circle and a stopped ship does not turn. Placeholder.</summary>
    [Export] public float TurnCircle = 800f;
    /// <summary>Seconds from a rudder order to the full rate of turn (and from full rate back to straight). Placeholder.</summary>
    [Export] public float RudderTime = 8f;
    /// <summary>Share of speed lost while turning at the full rate (0-1); a gentler turn loses less. Placeholder.</summary>
    [Export(PropertyHint.Range, "0,0.9,0.01")] public float TurnSpeedLoss = 0.3f;

    [ExportGroup("Sea state")]
    /// <summary>First sea state (0-9) that costs this ship speed. Placeholder.</summary>
    [Export(PropertyHint.Range, "0,9,1")] public int SeaStatePenaltyFrom = 7;
    /// <summary>Share of top speed lost for each sea state from that one up (0-1). Placeholder.</summary>
    [Export(PropertyHint.Range, "0,0.5,0.01")] public float SpeedLossPerSeaState = 0.1f;
    /// <summary>Share the turn circle grows for each sea state from that one up (0-1). Placeholder.</summary>
    [Export(PropertyHint.Range, "0,0.5,0.01")] public float TurnCircleGrowthPerSeaState = 0.1f;
    /// <summary>Smallest share of top speed the ship keeps in any sea (0-1). Placeholder.</summary>
    [Export(PropertyHint.Range, "0,1,0.01")] public float MinSeaSpeedShare = 0.3f;

    private static readonly Dictionary<string, MobilitySettings> _cache = new();

    public static MobilitySettings Load(string path)
    {
        if (string.IsNullOrEmpty(path)) return null;
        if (_cache.TryGetValue(path, out var m)) return m;
        m = ResourceLoader.Exists(path) ? ResourceLoader.Load(path) as MobilitySettings : null;
        _cache[path] = m;
        return m;
    }

    /// <summary>Every mobility file under res://ships/mobility/.</summary>
    public static IEnumerable<MobilitySettings> All()
    {
        using var dir = DirAccess.Open(Root);
        if (dir == null) yield break;
        foreach (string f in dir.GetFiles())
            if (f.EndsWith(".tres") && Load(Root.PathJoin(f)) is { } m)
                yield return m;
    }

    /// <summary>Sea states counted against the ship (0 below the penalty sea state).</summary>
    private int SeaSteps(int seaState) => Mathf.Max(0, seaState - SeaStatePenaltyFrom + 1);

    /// <summary>Share of top speed the ship can make in this sea state (0-1).</summary>
    public float SeaSpeedShare(int seaState) => Mathf.Max(Mathf.Min(MinSeaSpeedShare, 1f), 1f - SpeedLossPerSeaState * SeaSteps(seaState));

    /// <summary>Top speed in this sea state (m/s).</summary>
    public float TopSpeedMs(int seaState) => TopSpeed * Knot * SeaSpeedShare(seaState);

    /// <summary>Full-rudder turn radius in this sea state (m).</summary>
    public float TurnRadius(int seaState) => Mathf.Max(TurnCircle, 1f) * 0.5f * (1f + TurnCircleGrowthPerSeaState * SeaSteps(seaState));

    /// <summary>Full-rudder rate of turn at this speed (deg/s).</summary>
    public float MaxTurnRateDeg(float speedMs, int seaState) => Mathf.RadToDeg(Mathf.Max(speedMs, 0f) / TurnRadius(seaState));

    public string Readout()
    {
        var sb = new System.Text.StringBuilder();
        float top = TopSpeed;
        float tUp = Acceleration > 0f ? top / Acceleration : float.PositiveInfinity;
        float tDown = Deceleration > 0f ? top / Deceleration : float.PositiveInfinity;
        sb.Append($"Calm water: 0 to {top:0.#} kn in {tUp:0} s ({0.5f * top * Knot * tUp:0} m run); full stop from top speed in {tDown:0} s ({0.5f * top * Knot * tDown:0} m)\n");

        // a 180 and a 360 at full rudder from top speed, run through the game's own handling model
        var h = new ShipHandling(this) { Speed = top * Knot, OrderedSpeed = top * Knot, Rudder = 1f };
        float t = 0f, turned = 0f, t180 = -1f, minSpeed = h.Speed;
        Vector2 pos = Vector2.Zero, far = Vector2.Zero;
        while (t < 3600f && turned < 360f)
        {
            float before = h.HeadingDeg;
            h.Step(0.1f, 0, 1f);
            turned += Mathf.Abs(Mathf.Wrap(h.HeadingDeg - before, -180f, 180f));
            float a = Mathf.DegToRad(h.HeadingDeg);
            pos += new Vector2(Mathf.Sin(a), -Mathf.Cos(a)) * h.Speed * 0.1f;
            if (Mathf.Abs(pos.X) > Mathf.Abs(far.X)) far = pos;
            minSpeed = Mathf.Min(minSpeed, h.Speed);
            t += 0.1f;
            if (t180 < 0f && turned >= 180f) t180 = t;
        }
        sb.Append($"Full-rudder turn from top speed: circle {TurnCircle:0} m ({Mathf.Abs(far.X):0} m across on the run, rudder time included), ")
          .Append($"180 deg in {t180:0} s, 360 deg in {t:0} s, speed falls to {minSpeed / Knot:0.#} kn\n");
        sb.Append($"Rate of turn at full rudder: {MaxTurnRateDeg(top * Knot, 0):0.00} deg/s at {top:0} kn, {MaxTurnRateDeg(top * 0.5f * Knot, 0):0.00} deg/s at {top * 0.5f:0} kn\n");
        sb.Append("\nTop speed and turn circle by sea state:\n");
        int from = 0;
        for (int s = 1; s <= 10; s++)
        {
            if (s <= 9 && TopSpeedMs(s) == TopSpeedMs(from) && TurnRadius(s) == TurnRadius(from)) continue;
            string states = s - 1 == from ? $"{from}" : $"{from}-{s - 1}";
            sb.Append($"  sea state {states}: {TopSpeedMs(from) / Knot:0.#} kn, circle {TurnRadius(from) * 2f:0} m\n");
            from = s;
        }
        return sb.ToString().TrimEnd();
    }
}
