using Godot;

namespace NavalWargame.World;

/// <summary>
/// The environment as other systems read it: sea state, clock and light, weather, and the shares it leaves of each
/// sensor's range, plus the gun-spread factor. Everything is worked out from <see cref="ConditionsSettings"/> when it is
/// asked for, so Tuning-screen edits apply at once. Sensors (phase 3) and guns (phase 1) read these values; mobility
/// already does. <see cref="ConditionsClock"/> (autoload) runs the clock.
/// </summary>
public static class Conditions
{
    private static ConditionsSettings _override;

    /// <summary>The settings in use: the project file, or one set with <see cref="Use"/> (a scenario's own file).</summary>
    public static ConditionsSettings Settings => _override ?? ConditionsSettings.Load();

    /// <summary>Use another conditions file (a scenario's), or null to go back to the project file.</summary>
    public static void Use(ConditionsSettings s) => _override = s;

    /// <summary>Game seconds since the battle started (runs with game time).</summary>
    public static double Elapsed;

    /// <summary>Sea state now (0-9).</summary>
    public static int SeaState => SeaStateOf(Settings);
    private static int SeaStateOf(ConditionsSettings s) => s.SeaStateFromWind ? s.SeaStateForWind(Wind.Speed) : Mathf.Clamp(s.SeaState, 0, 9);

    /// <summary>Clock time now (h, 0-24).</summary>
    public static float Hour => HourOf(Settings);
    private static float HourOf(ConditionsSettings s) => Mathf.Wrap(s.TimeOfDay + (float)(Elapsed / 60.0) * s.HoursPerMinute, 0f, 24f);

    /// <summary>Light now (0 = night, 1 = clear day): daylight for the clock time, dimmed by cloud.</summary>
    public static float Light => LightOf(Settings, HourOf(Settings));
    private static float LightOf(ConditionsSettings s, float hour) => s.DaylightAt(hour) * (1f - Mathf.Clamp(s.Weather.Darkening, 0f, 1f));

    /// <summary>Visibility now (m): no visual sighting reaches beyond it.</summary>
    public static float Visibility => Settings.Weather.Visibility * 1000f;

    /// <summary>Range (m) at which eyes or a camera with this clear-day range (m) see a target of this height (m) now.</summary>
    public static float VisualRange(float clearDayRange, float targetHeight = 100f) => VisualRangeOf(Settings, HourOf(Settings), SeaStateOf(Settings), clearDayRange, targetHeight);
    private static float VisualRangeOf(ConditionsSettings s, float hour, int sea, float range, float height)
    {
        float light = Mathf.Lerp(Mathf.Clamp(s.NightVisualShare, 0f, 1f), 1f, LightOf(s, hour));
        float waves = height < s.SeaClutterHeight ? Mathf.Max(0f, 1f - s.WaveHidingPerSeaState * s.RoughSteps(sea)) : 1f;
        return Mathf.Min(range * light * waves, s.Weather.Visibility * 1000f);
    }

    /// <summary>Share of its normal range a radar keeps now against a target of this height (m): weather and sea clutter (0-1).</summary>
    public static float RadarShare(float targetHeight = 100f) => RadarShareOf(Settings, SeaStateOf(Settings), targetHeight);
    private static float RadarShareOf(ConditionsSettings s, int sea, float height)
    {
        float clutter = height < s.SeaClutterHeight ? Mathf.Max(0f, 1f - s.SeaClutterLossPerSeaState * s.RoughSteps(sea)) : 1f;
        return Mathf.Clamp(s.Weather.RadarRangeShare, 0f, 1f) * clutter;
    }

    /// <summary>Share of its normal range an infrared sensor keeps now: weather and night (0-1).</summary>
    public static float InfraredShare => InfraredShareOf(Settings, HourOf(Settings));
    private static float InfraredShareOf(ConditionsSettings s, float hour) =>
        Mathf.Clamp(s.Weather.InfraredRangeShare, 0f, 1f) * Mathf.Lerp(Mathf.Clamp(s.NightInfraredShare, 0f, 1f), 1f, s.DaylightAt(hour));

    /// <summary>Gun spread multiplier now (x, 1 = calm): rough seas move the ship under the gun.</summary>
    public static float GunSpreadFactor => 1f + Settings.GunSpreadPerSeaState * Settings.RoughSteps(SeaState);

    public static string Readout(ConditionsSettings s)
    {
        var sb = new System.Text.StringBuilder();
        var w = s.Weather;
        int sea = SeaStateOf(s);
        float hour = HourOf(s);
        sb.Append($"Now: sea state {sea}{(s.SeaStateFromWind ? $" (wind {Wind.Speed:0.#} m/s)" : " (fixed)")}, {(int)hour:00}:{(int)(hour % 1f * 60f):00}, ")
          .Append($"light {LightOf(s, hour):0.00}, {w.DisplayName}: visibility {w.Visibility:0.#} km\n");
        sb.Append($"  20 km lookout: {VisualRangeOf(s, hour, sea, 20000f, 100f) / 1000f:0.#} km against a tall ship, {VisualRangeOf(s, hour, sea, 20000f, 3f) / 1000f:0.#} km against a small boat\n");
        sb.Append($"  radar x{RadarShareOf(s, sea, 100f):0.00} (tall), x{RadarShareOf(s, sea, 3f):0.00} (low); infrared x{InfraredShareOf(s, hour):0.00}; gun spread x{1f + s.GunSpreadPerSeaState * s.RoughSteps(sea):0.00}\n");
        sb.Append("\n20 km lookout against a tall ship, noon / midnight, by weather:\n");
        foreach (var (_, ww) in WeatherSettings.All())
        {
            var t = (ConditionsSettings)s.Duplicate();
            t.WeatherFile = ww.ResourcePath;
            sb.Append($"  {ww.DisplayName}: {VisualRangeOf(t, 12f, sea, 20000f, 100f) / 1000f:0.#} / {VisualRangeOf(t, 0f, sea, 20000f, 100f) / 1000f:0.#} km, ")
              .Append($"radar x{RadarShareOf(t, sea, 100f):0.00}, infrared x{InfraredShareOf(t, 12f):0.00} / x{InfraredShareOf(t, 0f):0.00}\n");
        }
        sb.Append("\nBy sea state (radar on a low target / gun spread):\n  ");
        for (int k = 0; k <= 9; k++)
            sb.Append($"{k}: x{RadarShareOf(s, k, 3f):0.00} / x{1f + s.GunSpreadPerSeaState * s.RoughSteps(k):0.00}{(k == 4 ? "\n  " : "   ")}");
        sb.Append("\n\nLight through the day: ");
        for (int h = 0; h < 24; h += 3) sb.Append($"{h:00}h {LightOf(s, h):0.0}  ");
        return sb.ToString().TrimEnd();
    }
}
