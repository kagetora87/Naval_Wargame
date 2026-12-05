using Godot;

namespace NavalWargame.Ships;

/// <summary>
/// Tuning parameters for a submarine class (Tuning screen: res://ships/virginia_block5.tres).
/// </summary>
[GlobalClass]
public partial class SubmarineSettings : Resource
{
    public const string DefaultPath = "res://ships/virginia_block5.tres";

    [Export] public string DisplayName = "Virginia-class SSN (Block V)";
    [Export(PropertyHint.File, "*.gltf,*.glb")] public string ModelPath = "res://assets/ships/ssn774/ssn774.gltf";

    [ExportGroup("Depth & Diving")]
    /// <summary>Periscope &amp; photonics mast depth (m).</summary>
    [Export(PropertyHint.Range, "8,30,1")] public float PeriscopeDepthMeters = 16f;
    /// <summary>Maximum safe test depth (m). Virginia-class > 240 m public / ~360-480 m operational.</summary>
    [Export(PropertyHint.Range, "100,600,10")] public float TestDepthMeters = 360f;
    /// <summary>Vertical dive / climb rate (m/s).</summary>
    [Export(PropertyHint.Range, "0.5,8,0.1")] public float DiveRateMetersPerSec = 2.8f;
    /// <summary>Maximum diving/surfacing pitch angle (degrees).</summary>
    [Export(PropertyHint.Range, "3,25,1")] public float MaxDivePitchDeg = 12f;
    /// <summary>Maximum depth from which VLS Tomahawks can be launched (m).</summary>
    [Export(PropertyHint.Range, "15,120,5")] public float MaxVlsLaunchDepthMeters = 60f;

    [ExportGroup("Acoustics & Sonar")]
    [Export(PropertyHint.File, "*.tres")] public string SonarFile = "res://sensors/sonar/sets/virginia_bqq10.tres";
    /// <summary>Base broadband radiated noise at quiet creep speed (dB re 1 uPa @ 1 m).</summary>
    [Export(PropertyHint.Range, "80,140,1")] public float BaseNoiseDb = 96f;
    /// <summary>Extra radiated noise per knot above quiet speed (dB/kn).</summary>
    [Export(PropertyHint.Range, "0.2,3.0,0.05")] public float NoisePerKnotDb = 0.85f;
    /// <summary>Quiet creep speed threshold (knots).</summary>
    [Export(PropertyHint.Range, "2,12,0.5")] public float QuietSpeedKnots = 6f;
    /// <summary>Bow/stern active sonar Target Strength (dB).</summary>
    [Export(PropertyHint.Range, "0,25,0.5")] public float BaseTargetStrengthDb = 10f;

    [ExportGroup("Armament")]
    /// <summary>Total VLS Tomahawks (Virginia Block V: 2x6 VPT + 4x7 VPM = 40).</summary>
    [Export(PropertyHint.Range, "0,80,1")] public int TomahawkCapacity = 40;
    /// <summary>Total Mk 48 ADCAP torpedoes carried (4 in tubes + 22 in racks = 26).</summary>
    [Export(PropertyHint.Range, "0,50,1")] public int TorpedoCapacity = 26;
    /// <summary>Number of forward 533 mm torpedo tubes.</summary>
    [Export(PropertyHint.Range, "1,8,1")] public int TorpedoTubes = 4;

    private static SubmarineSettings _default;
    public static SubmarineSettings Load(string path = DefaultPath)
    {
        if (path == DefaultPath && _default != null) return _default;
        var res = !string.IsNullOrEmpty(path) && ResourceLoader.Exists(path)
            ? ResourceLoader.Load<SubmarineSettings>(path)
            : new SubmarineSettings();
        if (path == DefaultPath) _default = res;
        return res;
    }
}
