using System.Collections.Generic;
using Godot;
using NavalWargame.Weapons.Damage.Rules;

namespace NavalWargame.Sensors.Radar;

/// <summary>
/// One radar set (a model of radar, shared by every ship that carries it): power, antenna, scan rate, coverage, how it
/// copes with weather, sea clutter and jamming, and how accurately it measures. A ship class mounts up to three sets
/// through its <see cref="RadarFit"/>. Files: `res://sensors/radar/sets/&lt;name&gt;.tres`. Every value is a neutral
/// placeholder for the designer to fill in.
/// </summary>
[GlobalClass]
public partial class RadarSettings : Resource, IReadout
{
    public const string Root = "res://sensors/radar/sets";

    /// <summary>Name shown on the Tuning screen.</summary>
    [Export] public string DisplayName = "Radar set";
    /// <summary>Short name used in the readouts and track files.</summary>
    [Export] public string ShortName = "Radar";

    [ExportGroup("Power and antenna")]
    /// <summary>Transmitter power (kW); compared with the reference radar's in the radar rules. Placeholder.</summary>
    [Export] public float Power = 100f;
    /// <summary>Antenna gain (dB); compared with the reference radar's. Placeholder.</summary>
    [Export] public float AntennaGain = 30f;
    /// <summary>Losses inside the radar and its processing (dB), taken off every return. Placeholder.</summary>
    [Export] public float Losses;

    [ExportGroup("Coverage")]
    /// <summary>Seconds per full turn of the antenna: each contact gets one chance of detection per scan. Placeholder.</summary>
    [Export(PropertyHint.Range, "0.2,30,0.1")] public float ScanPeriod = 2f;
    /// <summary>Longest range the radar displays (km), whatever the return. Placeholder.</summary>
    [Export] public float MaxRange = 200f;
    /// <summary>Contacts closer than this are not seen (m): the radar's blind zone. Placeholder.</summary>
    [Export] public float MinRange = 100f;
    /// <summary>Highest contact the beam covers (m); 0 = no limit. Navigation radars have a flat beam. Placeholder.</summary>
    [Export] public float MaxAltitude;

    [ExportGroup("Environment")]
    /// <summary>How much the weather hurts this radar (x): multiplies the weather's radar loss; higher frequencies suffer
    /// more from rain and fog. Placeholder.</summary>
    [Export(PropertyHint.Range, "0,3,0.05")] public float WeatherSensitivity = 1f;
    /// <summary>Share of the sea-clutter loss removed for contacts moving faster than the Doppler speed (0-1). Placeholder.</summary>
    [Export(PropertyHint.Range, "0,1,0.01")] public float ClutterRejection;
    /// <summary>Speed above which a contact stands out from sea clutter by its Doppler shift (m/s). Placeholder.</summary>
    [Export] public float DopplerSpeed = 50f;
    /// <summary>How well the radar resists jamming (0-1): 0 = takes the full effect, 1 = immune. Placeholder.</summary>
    [Export(PropertyHint.Range, "0,1,0.01")] public float JamResistance;

    [ExportGroup("Accuracy")]
    /// <summary>Bearing error of one detection at the threshold (mrad); shrinks as the return grows. Placeholder.</summary>
    [Export] public float BearingErrorMrad = 10f;
    /// <summary>Range error of one detection at the threshold (m); shrinks as the return grows. Placeholder.</summary>
    [Export] public float RangeError = 50f;

    private static readonly Dictionary<string, RadarSettings> _cache = new();

    public static RadarSettings Load(string path)
    {
        if (string.IsNullOrEmpty(path)) return null;
        if (_cache.TryGetValue(path, out var v)) return v;
        v = ResourceLoader.Exists(path) ? ResourceLoader.Load(path) as RadarSettings : null;
        _cache[path] = v;
        return v;
    }

    /// <summary>Every radar set under res://sensors/radar/sets/.</summary>
    public static IEnumerable<RadarSettings> All()
    {
        using var dir = DirAccess.Open(Root);
        if (dir == null) yield break;
        foreach (string f in dir.GetFiles())
            if (f.EndsWith(".tres") && Load(Root.PathJoin(f)) is { } v)
                yield return v;
    }

    /// <summary>Readout mast height (m).</summary>
    private const float ReadoutHeight = 25f;

    public string Readout()
    {
        var rules = RadarRules.Load();
        var sb = new System.Text.StringBuilder();
        float own = RadarModel.OwnDb(rules, this);
        sb.Append($"{ShortName}: {own:+0.0;-0.0} dB against the reference radar, before range and environment. One scan every {ScanPeriod:0.#} s.\n");
        sb.Append($"Range for a 50% chance per scan right now, from a {ReadoutHeight:0} m mast (\"h\" = cut by the horizon, \"max\" = display limit):\n");
        foreach (var e in RadarEchoSettings.All())
        {
            float open = RadarModel.DetectionRange(rules, this, ReadoutHeight, e.CrossSection, e.Height, e.TypicalSpeed, out string cut);
            sb.Append($"  {e.ContactName} ({e.CrossSection:0.##} m², {e.Height:0.#} m): {RadarRules.Km(open)} km{cut}\n");
        }
        sb.Append($"\nBearing error ±{BearingErrorMrad:0.#} mrad and range error ±{RangeError:0} m at the threshold; at +10 dB a third of that, at +20 dB a tenth.");
        return sb.ToString().TrimEnd();
    }
}
