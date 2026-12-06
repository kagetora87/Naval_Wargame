using System.Collections.Generic;
using Godot;

namespace NavalWargame.Sensors.Sonar;

/// <summary>
/// Per-sonar-suite tuning parameters (e.g. AN/BQQ-10, AN/SQS-53C, AN/AQS-22).
/// </summary>
[GlobalClass]
public partial class SonarSettings : Resource
{
    [Export] public string DisplayName = "AN/BQQ-10(V)4";
    [Export] public string ShortName = "BQQ-10";

    [ExportGroup("Passive Array")]
    /// <summary>Passive array Directivity Index (dB) — higher = better rejection of ambient noise.</summary>
    [Export(PropertyHint.Range, "5,35,0.5")] public float PassiveDiDb = 24f;
    /// <summary>Passive Detection Threshold (dB).</summary>
    [Export(PropertyHint.Range, "0,15,0.5")] public float PassiveDtDb = 6f;
    /// <summary>True if fitted with a stern towed array (TB-29A / TB-34) that clears stern baffles.</summary>
    [Export] public bool HasTowedArray = true;
    /// <summary>Additional towed-array passive DI bonus (dB) when cruising smoothly.</summary>
    [Export(PropertyHint.Range, "0,12,0.5")] public float TowedArrayBonusDb = 5f;
    /// <summary>Maximum passive detection range cap (km).</summary>
    [Export(PropertyHint.Range, "5,120,1")] public float MaxPassiveRangeKm = 55f;

    [ExportGroup("Active Sonar")]
    [Export] public bool HasActive = true;
    /// <summary>Active ping Source Level (dB re 1 uPa @ 1 m).</summary>
    [Export(PropertyHint.Range, "190,245,1")] public float ActiveSourceLevelDb = 228f;
    /// <summary>Active Directivity Index (dB).</summary>
    [Export(PropertyHint.Range, "8,32,0.5")] public float ActiveDiDb = 22f;
    /// <summary>Active Detection Threshold (dB).</summary>
    [Export(PropertyHint.Range, "2,18,0.5")] public float ActiveDtDb = 8f;
    /// <summary>Maximum active sonar range cap (km).</summary>
    [Export(PropertyHint.Range, "2,40,1")] public float MaxActiveRangeKm = 24f;

    [ExportGroup("Scan & Noise")]
    /// <summary>Own-platform flow noise coefficient (dB increase per knot above 6 kn).</summary>
    [Export(PropertyHint.Range, "0,3.0,0.05")] public float SelfNoisePerKnotDb = 0.85f;
    /// <summary>Update interval between sonar processing cycles (s).</summary>
    [Export(PropertyHint.Range, "0.5,10,0.5")] public float ScanPeriod = 2.0f;

    private static readonly Dictionary<string, SonarSettings> _cache = new();

    /// <summary>Loads and caches a <see cref="SonarSettings"/> resource so C# wrappers are never GC-collected while in Godot's ResourceCache.</summary>
    public static SonarSettings Load(string path)
    {
        if (string.IsNullOrEmpty(path)) return new SonarSettings();
        if (_cache.TryGetValue(path, out var cached) && cached != null) return cached;
        var loaded = ResourceLoader.Exists(path) ? ResourceLoader.Load<SonarSettings>(path) : null;
        loaded ??= new SonarSettings();
        _cache[path] = loaded;
        return loaded;
    }
}
