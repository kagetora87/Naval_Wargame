using System.Collections.Generic;
using Godot;
using NavalWargame.Weapons.Damage.Rules;

namespace NavalWargame.Sensors.Radar;

/// <summary>
/// A ship class's radars and its own echo: up to three radar sets with the height they are mounted at and the ship
/// system (damage rules) each needs, and the echo file others see the class by. A ship points at this file through
/// <c>Ship.RadarPath</c>. Files: `res://sensors/radar/classes/&lt;class&gt;_radar.tres`. Placeholders throughout.
/// </summary>
[GlobalClass]
public partial class RadarFit : Resource, IReadout
{
    public const string Root = "res://sensors/radar/classes";

    /// <summary>Name shown on the Tuning screen.</summary>
    [Export] public string DisplayName = "Radar fit";
    /// <summary>Short class name used in the readouts.</summary>
    [Export] public string ClassName = "Ship";
    /// <summary>Echo file others see this class by (res://sensors/radar/echoes/...); empty = invisible to radar.</summary>
    [Export(PropertyHint.File, "*.tres")] public string Echo = "";

    [ExportGroup("Radar 1")]
    /// <summary>Radar set file (res://sensors/radar/sets/...); empty = none.</summary>
    [Export(PropertyHint.File, "*.tres")] public string Radar1 = "";
    /// <summary>Height of the antenna above the water (m). Placeholder.</summary>
    [Export] public float Radar1Height = 25f;
    /// <summary>Ship system that must be working for this radar to scan (damage rules); empty = always works.</summary>
    [Export] public string Radar1System = "";

    [ExportGroup("Radar 2")]
    /// <summary>Radar set file (res://sensors/radar/sets/...); empty = none.</summary>
    [Export(PropertyHint.File, "*.tres")] public string Radar2 = "";
    /// <summary>Height of the antenna above the water (m). Placeholder.</summary>
    [Export] public float Radar2Height = 20f;
    /// <summary>Ship system that must be working for this radar to scan (damage rules); empty = always works.</summary>
    [Export] public string Radar2System = "";

    [ExportGroup("Radar 3")]
    /// <summary>Radar set file (res://sensors/radar/sets/...); empty = none.</summary>
    [Export(PropertyHint.File, "*.tres")] public string Radar3 = "";
    /// <summary>Height of the antenna above the water (m). Placeholder.</summary>
    [Export] public float Radar3Height = 15f;
    /// <summary>Ship system that must be working for this radar to scan (damage rules); empty = always works.</summary>
    [Export] public string Radar3System = "";

    public readonly record struct Mount(int Slot, RadarSettings Set, float Height, string System);

    /// <summary>The radars this class carries.</summary>
    public IEnumerable<Mount> Mounts()
    {
        if (RadarSettings.Load(Radar1) is { } a) yield return new Mount(1, a, Radar1Height, Radar1System ?? "");
        if (RadarSettings.Load(Radar2) is { } b) yield return new Mount(2, b, Radar2Height, Radar2System ?? "");
        if (RadarSettings.Load(Radar3) is { } c) yield return new Mount(3, c, Radar3Height, Radar3System ?? "");
    }

    public RadarEchoSettings EchoSettings => RadarEchoSettings.Load(Echo);

    private static readonly Dictionary<string, RadarFit> _cache = new();

    public static RadarFit Load(string path)
    {
        if (string.IsNullOrEmpty(path)) return null;
        if (_cache.TryGetValue(path, out var v)) return v;
        v = ResourceLoader.Exists(path) ? ResourceLoader.Load(path) as RadarFit : null;
        _cache[path] = v;
        return v;
    }

    public static IEnumerable<RadarFit> All()
    {
        using var dir = DirAccess.Open(Root);
        if (dir == null) yield break;
        foreach (string f in dir.GetFiles())
            if (f.EndsWith(".tres") && Load(Root.PathJoin(f)) is { } v)
                yield return v;
    }

    public string Readout()
    {
        var rules = RadarRules.Load();
        var sb = new System.Text.StringBuilder();
        var echo = EchoSettings;
        sb.Append(echo != null ? $"Seen by others as: {echo.ContactName} ({echo.CrossSection:0.##} m², top {echo.Height:0.#} m).\n" : "No echo file: invisible to radar.\n");
        bool any = false;
        foreach (var m in Mounts())
        {
            any = true;
            sb.Append($"\n{m.Set.ShortName} at {m.Height:0.#} m{(m.System != "" ? $" (needs {m.System})" : "")}: 50% range now, beam-on\n");
            foreach (var e in RadarEchoSettings.All())
                sb.Append($"  {e.ContactName}: {RadarRules.Km(RadarModel.DetectionRange(rules, m.Set, m.Height, e.CrossSection, e.Height, e.TypicalSpeed, out string cut))} km{cut}\n");
        }
        if (!any) sb.Append("\nNo radar.\n");
        if (echo != null)
        {
            sb.Append($"\nThis class is seen (beam-on, best radar of each class) by:\n");
            foreach (var o in All())
            {
                float best = 0f; string bestCut = ""; string by = "";
                foreach (var m in o.Mounts())
                {
                    float r = RadarModel.DetectionRange(rules, m.Set, m.Height, echo.CrossSection, echo.Height, echo.TypicalSpeed, out string cut);
                    if (r > best) { best = r; bestCut = cut; by = m.Set.ShortName; }
                }
                sb.Append($"  {o.ClassName}: {(best > 0f ? $"{RadarRules.Km(best)} km{bestCut} by {by}" : "never")}\n");
            }
        }
        return sb.ToString().TrimEnd();
    }
}
