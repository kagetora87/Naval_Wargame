using System.Collections.Generic;
using Godot;

namespace NavalWargame.World;

/// <summary>
/// One kind of weather, picked by <see cref="ConditionsSettings.WeatherFile"/>: how far the eye can see, how dark the
/// cloud makes the day, and how much it takes off radar and infrared ranges. Files: `res://world/conditions/weather/*.tres`.
/// Every value is a neutral placeholder for the designer to fill in.
/// </summary>
[GlobalClass]
public partial class WeatherSettings : Resource
{
    public const string Root = "res://world/conditions/weather";

    /// <summary>Name shown to the player and on the Tuning screen.</summary>
    [Export] public string DisplayName = "Weather";
    /// <summary>How far the eye can see in daylight (km): no visual sighting reaches beyond it. Placeholder.</summary>
    [Export] public float Visibility = 30f;
    /// <summary>How much the cloud darkens the day (0-1): 0 = clear sky, 1 = as dark as night. Placeholder.</summary>
    [Export(PropertyHint.Range, "0,1,0.01")] public float Darkening;
    /// <summary>Share of their normal range radars keep in this weather (0-1). Placeholder.</summary>
    [Export(PropertyHint.Range, "0,1,0.01")] public float RadarRangeShare = 1f;
    /// <summary>Share of their normal range infrared sensors keep in this weather (0-1). Placeholder.</summary>
    [Export(PropertyHint.Range, "0,1,0.01")] public float InfraredRangeShare = 1f;

    private static readonly Dictionary<string, WeatherSettings> _cache = new();

    public static WeatherSettings Load(string path)
    {
        if (string.IsNullOrEmpty(path)) return null;
        if (_cache.TryGetValue(path, out var w)) return w;
        w = ResourceLoader.Exists(path) ? ResourceLoader.Load(path) as WeatherSettings : null;
        _cache[path] = w;
        return w;
    }

    /// <summary>Every weather file under res://world/conditions/weather/.</summary>
    public static IEnumerable<(string path, WeatherSettings w)> All()
    {
        using var dir = DirAccess.Open(Root);
        if (dir == null) yield break;
        foreach (string f in dir.GetFiles())
            if (f.EndsWith(".tres") && Load(Root.PathJoin(f)) is { } w)
                yield return (Root.PathJoin(f), w);
    }
}
