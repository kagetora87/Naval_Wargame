using Godot;
using NavalWargame.Weapons.Damage.Rules;

namespace NavalWargame.World;

/// <summary>
/// The environment for a battle: sea state, weather, time of day, and how each of them changes what sensors see,
/// how well guns shoot and how fast ships go. Other systems read the results through <see cref="Conditions"/>
/// (sea state, light, visual range, radar and infrared shares, gun spread). Game-level modifiers, as in other naval
/// strategy games. File: `res://world/conditions/conditions.tres` (Tuning screen, F1).
/// </summary>
[GlobalClass]
public partial class ConditionsSettings : Resource, IReadout
{
    public const string Path = "res://world/conditions/conditions.tres";

    /// <summary>Name shown on the Tuning screen.</summary>
    [Export] public string DisplayName = "Environment";

    [ExportGroup("Sea state")]
    /// <summary>On: the sea state follows the theatre's wind (the same wind that drives the waves and the trees). Off: the
    /// fixed sea state below.</summary>
    [Export] public bool SeaStateFromWind = true;
    /// <summary>Fixed sea state (0-9) when it does not follow the wind.</summary>
    [Export(PropertyHint.Range, "0,9,1")] public int SeaState = 3;
    /// <summary>Lowest wind (m/s) for each sea state, 1 to 9. Defaults follow the public Beaufort scale and its usual sea
    /// states; edit freely.</summary>
    [Export] public float WindForSeaState1 = 0.5f;
    [Export] public float WindForSeaState2 = 3.4f;
    [Export] public float WindForSeaState3 = 5.5f;
    [Export] public float WindForSeaState4 = 8f;
    [Export] public float WindForSeaState5 = 10.8f;
    [Export] public float WindForSeaState6 = 13.9f;
    [Export] public float WindForSeaState7 = 20.8f;
    [Export] public float WindForSeaState8 = 28.5f;
    [Export] public float WindForSeaState9 = 32.7f;

    [ExportGroup("Weather")]
    /// <summary>Weather file (res://world/conditions/weather/): visibility, cloud, radar and infrared shares.</summary>
    [Export(PropertyHint.File, "*.tres")] public string WeatherFile = "res://world/conditions/weather/clear.tres";

    [ExportGroup("Time of day")]
    /// <summary>Clock time at the start of the battle (h, 0-24).</summary>
    [Export(PropertyHint.Range, "0,24,0.25")] public float TimeOfDay = 12f;
    /// <summary>Game hours that pass per real minute (h); 0 = the clock stands still. Placeholder.</summary>
    [Export] public float HoursPerMinute;
    /// <summary>Sunrise (h). Placeholder.</summary>
    [Export(PropertyHint.Range, "0,24,0.25")] public float Sunrise = 6f;
    /// <summary>Sunset (h). Placeholder.</summary>
    [Export(PropertyHint.Range, "0,24,0.25")] public float Sunset = 18f;
    /// <summary>Length of dawn and of dusk (h): light rises and falls over this time, centred on sunrise and sunset. Placeholder.</summary>
    [Export(PropertyHint.Range, "0,4,0.05")] public float Twilight = 1f;

    [ExportGroup("Light")]
    /// <summary>Share of their daylight range eyes and cameras keep at full night (0-1). Placeholder.</summary>
    [Export(PropertyHint.Range, "0,1,0.01")] public float NightVisualShare = 0.25f;
    /// <summary>Share of their daylight range infrared sensors keep at full night (0-1). Placeholder.</summary>
    [Export(PropertyHint.Range, "0,1,0.01")] public float NightInfraredShare = 1f;

    [ExportGroup("Sea state effects")]
    /// <summary>Highest sea state (0-9) that has no effect on gunnery, radar or lookouts. Placeholder.</summary>
    [Export(PropertyHint.Range, "0,9,1")] public int CalmSeaState = 3;
    /// <summary>Extra gun spread for each sea state above the calm one (x): 0.1 = 10 % wider per state. Placeholder.</summary>
    [Export(PropertyHint.Range, "0,1,0.01")] public float GunSpreadPerSeaState = 0.1f;
    /// <summary>Share of radar range lost against low targets for each sea state above the calm one (0-1): waves hide
    /// them in clutter. Placeholder.</summary>
    [Export(PropertyHint.Range, "0,0.3,0.005")] public float SeaClutterLossPerSeaState = 0.05f;
    /// <summary>Targets lower than this above the water (m) suffer sea clutter. Placeholder.</summary>
    [Export] public float SeaClutterHeight = 10f;
    /// <summary>Share of visual range lost against low targets for each sea state above the calm one (0-1). Placeholder.</summary>
    [Export(PropertyHint.Range, "0,0.3,0.005")] public float WaveHidingPerSeaState = 0.03f;

    private static ConditionsSettings _loaded;

    public static ConditionsSettings Load()
    {
        if (_loaded != null) return _loaded;
        _loaded = ResourceLoader.Exists(Path) ? ResourceLoader.Load(Path) as ConditionsSettings : null;
        return _loaded ??= new ConditionsSettings();
    }

    public WeatherSettings Weather => WeatherSettings.Load(WeatherFile) ?? _clear;
    private static readonly WeatherSettings _clear = new() { DisplayName = "Clear (built in)" };

    /// <summary>Sea state for a wind speed (m/s), from the thresholds above.</summary>
    public int SeaStateForWind(float wind)
    {
        float[] t = { WindForSeaState1, WindForSeaState2, WindForSeaState3, WindForSeaState4, WindForSeaState5,
                      WindForSeaState6, WindForSeaState7, WindForSeaState8, WindForSeaState9 };
        int s = 0;
        for (int i = 0; i < t.Length; i++) if (wind >= t[i]) s = i + 1;
        return s;
    }

    /// <summary>Daylight at a clock time (0 = night, 1 = full day), before cloud.</summary>
    public float DaylightAt(float hour)
    {
        float h = Mathf.Wrap(hour, 0f, 24f);
        float tw = Mathf.Max(Twilight, 0.001f) * 0.5f;
        float up = Mathf.SmoothStep(Sunrise - tw, Sunrise + tw, h);
        float down = 1f - Mathf.SmoothStep(Sunset - tw, Sunset + tw, h);
        return Sunrise <= Sunset ? Mathf.Min(up, down) : Mathf.Max(up, down);
    }

    /// <summary>Steps of sea state above the calm one.</summary>
    public int RoughSteps(int seaState) => Mathf.Max(0, seaState - CalmSeaState);

    public string Readout() => Conditions.Readout(this);
}
