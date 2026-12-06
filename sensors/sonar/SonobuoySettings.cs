using System.Text;
using Godot;
using NavalWargame.Weapons.Damage.Rules;

namespace NavalWargame.Sensors.Sonar;

/// <summary>Operating mode of an air-deployed sonobuoy.</summary>
public enum SonobuoyType
{
    /// <summary>Passive directional listening buoy (AN/SSQ-53 DIFAR): emits bearing-only LOB cuts into BearingTrackFiles.</summary>
    Difar,
    /// <summary>Active command-activated pinging buoy (AN/SSQ-62 DICASS): reports range and bearing into TrackFiles.</summary>
    Dicass,
}

/// <summary>
/// Tuning parameters for one sonobuoy class (`res://sensors/sonar/sets/difar.tres` or `dicass.tres`).
/// Live-editable on the Tuning screen (F1).
/// </summary>
[GlobalClass]
public partial class SonobuoySettings : Resource, IReadout
{
    public const string DifarPath = "res://sensors/sonar/sets/difar.tres";
    public const string DicassPath = "res://sensors/sonar/sets/dicass.tres";

    /// <summary>Name shown on the Tuning screen.</summary>
    [Export] public string DisplayName = "Sonobuoy · AN/SSQ-53G DIFAR";
    /// <summary>Short sensor tag printed on tracks and HUD.</summary>
    [Export] public string ShortName = "DIFAR";
    /// <summary>Passive directional (DIFAR) or active pinging (DICASS).</summary>
    [Export] public SonobuoyType Type = SonobuoyType.Difar;

    [ExportGroup("Deployment & Relay")]
    /// <summary>Hydrophone depth when deployed above the thermocline (m). Estimate.</summary>
    [Export(PropertyHint.Range, "5,100,5")] public float ShallowDepthM = 30f;
    /// <summary>Hydrophone depth when deployed below the thermocline (m). Estimate.</summary>
    [Export(PropertyHint.Range, "80,400,10")] public float DeepDepthM = 150f;
    /// <summary>Battery endurance on station before the buoy scuttles (s). Real DIFAR: 0.5-8 hr; game default 30 min. Placeholder.</summary>
    [Export(PropertyHint.Range, "60,14400,60")] public float LifeSeconds = 1800f;
    /// <summary>Maximum VHF radio relay range to a friendly airborne helicopter or maritime patrol aircraft (km). Estimate.</summary>
    [Export(PropertyHint.Range, "5,150,5")] public float VhfRelayRangeKm = 45f;
    /// <summary>Time between sonar processing cycles (s). Placeholder.</summary>
    [Export(PropertyHint.Range, "0.5,10,0.5")] public float ScanPeriod = 2.0f;

    [ExportGroup("Passive Acoustic")]
    /// <summary>Passive hydrophone Directivity Index + narrowband array gain (dB). Estimate.</summary>
    [Export(PropertyHint.Range, "0,45,0.5")] public float PassiveDiDb = 34f;
    /// <summary>Effective Passive Detection Threshold including LOFAR/DIFAR FFT integration gain (dB; negative = narrowband processing gain). Estimate.</summary>
    [Export(PropertyHint.Range, "-20,15,0.5")] public float PassiveDtDb = -8f;
    /// <summary>Maximum passive detection range cap (km). Estimate.</summary>
    [Export(PropertyHint.Range, "2,60,1")] public float MaxPassiveRangeKm = 18f;
    /// <summary>Minimum bearing error floor for a directional DIFAR hydrophone (deg). Estimate.</summary>
    [Export(PropertyHint.Range, "0.5,10,0.25")] public float BearingErrorFloorDeg = 1.5f;

    [ExportGroup("Active Acoustic (DICASS)")]
    /// <summary>Active ping Source Level for DICASS buoys (dB re 1 uPa @ 1 m). Estimate.</summary>
    [Export(PropertyHint.Range, "180,235,1")] public float ActiveSourceLevelDb = 212f;
    /// <summary>Active Directivity Index for DICASS buoys (dB). Estimate.</summary>
    [Export(PropertyHint.Range, "0,28,0.5")] public float ActiveDiDb = 15f;
    /// <summary>Active Detection Threshold for DICASS buoys (dB). Estimate.</summary>
    [Export(PropertyHint.Range, "2,18,0.5")] public float ActiveDtDb = 8f;
    /// <summary>Maximum active detection range cap for DICASS buoys (km). Estimate.</summary>
    [Export(PropertyHint.Range, "1,25,1")] public float MaxActiveRangeKm = 10f;

    [ExportGroup("Visual")]
    /// <summary>3D glTF model path for the floating sonobuoy.</summary>
    [Export(PropertyHint.File, "*.gltf,*.glb")] public string ModelPath = "res://assets/weapons/sonobuoy_difar/sonobuoy_difar.gltf";

    private static readonly System.Collections.Generic.Dictionary<string, SonobuoySettings> _cache = new();

    public static SonobuoySettings Load(string path)
    {
        if (!string.IsNullOrEmpty(path) && _cache.TryGetValue(path, out var cached) && cached != null)
            return cached;
        if (!string.IsNullOrEmpty(path) && ResourceLoader.Exists(path) && ResourceLoader.Load<SonobuoySettings>(path) is { } s)
        {
            _cache[path] = s;
            return s;
        }
        return path == DicassPath ? CreateDefaultDicass() : CreateDefaultDifar();
    }

    public static SonobuoySettings CreateDefaultDifar() => new()
    {
        DisplayName = "Sonobuoy · AN/SSQ-53G DIFAR",
        ShortName = "DIFAR",
        Type = SonobuoyType.Difar,
        ShallowDepthM = 30f,
        DeepDepthM = 150f,
        LifeSeconds = 1800f,
        VhfRelayRangeKm = 45f,
        ScanPeriod = 2.0f,
        PassiveDiDb = 34f,
        PassiveDtDb = -8f,
        MaxPassiveRangeKm = 18f,
        BearingErrorFloorDeg = 1.5f,
        ActiveSourceLevelDb = 190f,
        ActiveDiDb = 10f,
        ActiveDtDb = 8f,
        MaxActiveRangeKm = 1f,
        ModelPath = "res://assets/weapons/sonobuoy_difar/sonobuoy_difar.gltf",
    };

    public static SonobuoySettings CreateDefaultDicass() => new()
    {
        DisplayName = "Sonobuoy · AN/SSQ-62E DICASS",
        ShortName = "DICASS",
        Type = SonobuoyType.Dicass,
        ShallowDepthM = 30f,
        DeepDepthM = 150f,
        LifeSeconds = 1200f,
        VhfRelayRangeKm = 45f,
        ScanPeriod = 2.5f,
        PassiveDiDb = 10f,
        PassiveDtDb = 7f,
        MaxPassiveRangeKm = 10f,
        BearingErrorFloorDeg = 3.0f,
        ActiveSourceLevelDb = 212f,
        ActiveDiDb = 15f,
        ActiveDtDb = 8f,
        MaxActiveRangeKm = 10f,
        ModelPath = "res://assets/weapons/sonobuoy_dicass/sonobuoy_dicass.gltf",
    };

    /// <summary>Builds a zero-self-noise, omni-cleared <see cref="SonarSettings"/> adapter for <see cref="SonarModel.Evaluate"/>.</summary>
    public SonarSettings ToSonarSettings() => new()
    {
        DisplayName = DisplayName,
        ShortName = ShortName,
        PassiveDiDb = PassiveDiDb,
        PassiveDtDb = PassiveDtDb,
        HasTowedArray = true,        // clears stern baffles (buoys are omnidirectional)
        TowedArrayBonusDb = 0f,      // no extra towed-array DI gain
        MaxPassiveRangeKm = MaxPassiveRangeKm,
        HasActive = Type == SonobuoyType.Dicass,
        ActiveSourceLevelDb = ActiveSourceLevelDb,
        ActiveDiDb = ActiveDiDb,
        ActiveDtDb = ActiveDtDb,
        MaxActiveRangeKm = MaxActiveRangeKm,
        SelfNoisePerKnotDb = 0f,     // stationary buoy has zero flow noise
        ScanPeriod = ScanPeriod,
    };

    public string Readout()
    {
        var sb = new StringBuilder();
        sb.Append($"{ShortName} ({Type}): depths {ShallowDepthM:0} m shallow / {DeepDepthM:0} m deep · battery {LifeSeconds / 60f:0} min · VHF relay {VhfRelayRangeKm:0} km.\n");
        if (Type == SonobuoyType.Difar)
            sb.Append($"Passive directional: DI {PassiveDiDb:0.#} dB, DT {PassiveDtDb:0.#} dB, max {MaxPassiveRangeKm:0} km, bearing floor ±{BearingErrorFloorDeg:0.#}°.");
        else
            sb.Append($"Active pinging: SL {ActiveSourceLevelDb:0} dB, DI {ActiveDiDb:0.#} dB, DT {ActiveDtDb:0.#} dB, max {MaxActiveRangeKm:0} km.");
        return sb.ToString();
    }
}
