using System.Collections.Generic;
using Godot;
using NavalWargame.Ships;

namespace NavalWargame.Sensors.Sonar;

/// <summary>
/// Acoustic signature component attached to ships and submarines so sonar sensors can detect them.
/// </summary>
public partial class SonarEcho : Node
{
    public static readonly List<SonarEcho> All = new();

    public Ship Body;
    /// <summary>Base broadband radiated noise at quiet creep speed (dB re 1 uPa @ 1 m). Virginia SSN ~96 dB, surface warship ~128 dB.</summary>
    public float BaseNoiseDb = 128f;
    /// <summary>Extra radiated noise per knot above quiet speed (dB/kn).</summary>
    public float NoisePerKnotDb = 1.15f;
    /// <summary>Quiet creep threshold speed (knots).</summary>
    public float QuietSpeedKnots = 5f;
    /// <summary>Bow/stern active sonar Target Strength (dB). Beam aspect adds +8 dB automatically.</summary>
    public float BaseTargetStrengthDb = 12f;
    /// <summary>True for submarines (uses hydrostatic depth for cavitation onset).</summary>
    public bool IsSubmarine;
    /// <summary>Set true while this vessel's active sonar is pinging (enables passive counter-detection).</summary>
    public bool ActivePinging;
    /// <summary>Extra broadband radiated noise (dB) from temporary machinery ops (e.g. UNREP pumps/winches).</summary>
    public float ExtraNoiseDb;

    public float DepthMeters => Body is Submarine sub ? sub.CurrentDepthMeters : 4f;
    public float SpeedKnots => Body != null && IsInstanceValid(Body) ? Body.Speed / 0.514444f : 0f;

    public bool IsCavitating(SonarRules rules) =>
        SpeedKnots > SonarModel.CavitationSpeedKnots(DepthMeters, IsSubmarine, rules);

    public float RadiatedNoiseDb(SonarRules rules)
    {
        float kn = SpeedKnots;
        float speedNoise = Mathf.Max(kn - QuietSpeedKnots, 0f) * NoisePerKnotDb;
        float cav = IsCavitating(rules) ? rules.CavitationPenaltyDb : 0f;
        return BaseNoiseDb + speedNoise + cav + ExtraNoiseDb;
    }

    public override void _EnterTree() { if (!All.Contains(this)) All.Add(this); }
    public override void _ExitTree() { All.Remove(this); }
}
