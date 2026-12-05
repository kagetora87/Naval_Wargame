using Godot;

namespace NavalWargame.Sensors.Sonar;

/// <summary>
/// Ocean acoustic environment &amp; sonar equation constants (Tuning screen: res://sensors/sonar/sonar_rules.tres).
/// Models spherical-to-cylindrical spreading, Thorp absorption, thermocline layer attenuation,
/// speed-dependent flow/radiated noise, hydrostatic cavitation depth, and stern baffles.
/// </summary>
[GlobalClass]
public partial class SonarRules : Resource
{
    public const string DefaultPath = "res://sensors/sonar/sonar_rules.tres";

    [ExportGroup("Ocean Acoustics")]
    /// <summary>Depth of the seasonal thermocline layer (m). Sound crossing this boundary suffers LayerLossDb.</summary>
    [Export(PropertyHint.Range, "20,300,5")] public float ThermoclineDepthMeters = 80f;
    /// <summary>One-way acoustic attenuation when sound crosses the thermocline layer (dB).</summary>
    [Export(PropertyHint.Range, "0,30,0.5")] public float LayerLossDb = 14f;
    /// <summary>Transition range from spherical (20 log R) to cylindrical (10 log R) spreading (m).</summary>
    [Export(PropertyHint.Range, "500,8000,100")] public float SpreadingTransitionMeters = 2000f;
    /// <summary>Thorp absorption at low passive broadband frequency (~1 kHz, dB/km).</summary>
    [Export(PropertyHint.Range, "0.01,1.0,0.01")] public float PassiveAbsorptionDbPerKm = 0.06f;
    /// <summary>Thorp absorption at mid-frequency active sonar (~3.5 kHz, dB/km).</summary>
    [Export(PropertyHint.Range, "0.05,3.0,0.05")] public float ActiveAbsorptionDbPerKm = 0.45f;
    /// <summary>Ambient deep-water sea noise at calm sea (dB re 1 uPa).</summary>
    [Export(PropertyHint.Range, "45,95,1")] public float AmbientNoiseDb = 66f;

    [ExportGroup("Noise & Cavitation")]
    /// <summary>Extra radiated noise when a vessel cavitates (dB).</summary>
    [Export(PropertyHint.Range, "5,30,1")] public float CavitationPenaltyDb = 18f;
    /// <summary>Cavitation onset speed at surface (knots) for a modern pump-jet submarine.</summary>
    [Export(PropertyHint.Range, "4,20,0.5")] public float SubSurfaceCavitationKnots = 9f;
    /// <summary>Additional cavitation speed margin per 100 m of hydrostatic depth (knots / 100 m).</summary>
    [Export(PropertyHint.Range, "2,20,0.5")] public float CavitationKnotsPer100m = 9.5f;
    /// <summary>Half-angle of the hull-mounted stern acoustic baffles dead zone (degrees).</summary>
    [Export(PropertyHint.Range, "10,45,1")] public float BafflesHalfAngleDeg = 28f;
    /// <summary>Attenuation inside stern baffles when no towed array is deployed (dB).</summary>
    [Export(PropertyHint.Range, "10,40,1")] public float BafflesLossDb = 24f;

    private static SonarRules _cached;
    public static SonarRules Load()
    {
        if (_cached != null) return _cached;
        _cached = ResourceLoader.Exists(DefaultPath) ? ResourceLoader.Load<SonarRules>(DefaultPath) : new SonarRules();
        return _cached;
    }
}
