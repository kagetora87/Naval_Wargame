using System.Collections.Generic;
using Godot;
using NavalWargame.Weapons.Damage.Rules;

namespace NavalWargame.Ships.Vision;

/// <summary>
/// What one ship class sees and how easily it is seen. Kept at game level, as in other naval strategy games: a range
/// for each way of seeing (lookouts, radar, infrared camera) against a reference target, and a size for each that
/// scales the range others see this class at. The environment (weather, light, sea state, jamming), the horizon and
/// the land then cut those ranges; see <see cref="Sight"/>. A ship points at this file through
/// <see cref="Ship.VisionPath"/>. Files: `res://ships/vision/classes/&lt;class&gt;_vision.tres`.
/// Every value is a neutral placeholder for the designer to fill in.
/// </summary>
[GlobalClass]
public partial class VisionSettings : Resource, IReadout
{
    public const string Root = "res://ships/vision/classes";

    /// <summary>Name shown on the Tuning screen.</summary>
    [Export] public string DisplayName = "Vision";
    /// <summary>Short class name used in the readouts.</summary>
    [Export] public string ClassName = "Ship";

    [ExportGroup("Lookouts")]
    /// <summary>Range (km) at which lookouts see a reference target on a clear day; 0 = none. Placeholder.</summary>
    [Export] public float LookoutRange = 20f;
    /// <summary>Height of the lookouts' eyes above the water (m). Placeholder.</summary>
    [Export] public float LookoutHeight = 15f;

    [ExportGroup("Radar")]
    /// <summary>Range (km) at which the radar sees a reference target; 0 = no radar. Placeholder.</summary>
    [Export] public float RadarRange = 40f;
    /// <summary>Height of the radar above the water (m). Placeholder.</summary>
    [Export] public float RadarHeight = 25f;
    /// <summary>How well the radar resists jamming (0-1): 0 = takes the full effect, 1 = immune. Placeholder.</summary>
    [Export(PropertyHint.Range, "0,1,0.01")] public float RadarJamResistance;
    /// <summary>Ship system that must be working for the radar to see (damage rules); empty = always works.</summary>
    [Export] public string RadarSystem = "";

    [ExportGroup("Infrared")]
    /// <summary>Range (km) at which the infrared camera sees a reference target; 0 = none. Placeholder.</summary>
    [Export] public float InfraredRange;
    /// <summary>Height of the infrared camera above the water (m). Placeholder.</summary>
    [Export] public float InfraredHeight = 20f;
    /// <summary>Ship system that must be working for the infrared camera to see (damage rules); empty = always works.</summary>
    [Export] public string InfraredSystem = "";

    [ExportGroup("Being seen")]
    /// <summary>Height of this class above the water (m): sets how far over the horizon its top still shows, and whether
    /// waves and sea clutter hide it. Placeholder.</summary>
    [Export] public float Height = 25f;
    /// <summary>How easily lookouts see this class (x): multiplies the observer's lookout range; 1 = the reference target.
    /// Placeholder.</summary>
    [Export(PropertyHint.Range, "0,3,0.01")] public float VisualSize = 1f;
    /// <summary>How easily radar sees this class (x): multiplies the observer's radar range; 1 = the reference target.
    /// Placeholder.</summary>
    [Export(PropertyHint.Range, "0,3,0.01")] public float RadarSize = 1f;
    /// <summary>How easily infrared cameras see this class (x): multiplies the observer's infrared range; 1 = the
    /// reference target. Placeholder.</summary>
    [Export(PropertyHint.Range, "0,3,0.01")] public float InfraredSize = 1f;

    private static readonly Dictionary<string, VisionSettings> _cache = new();

    public static VisionSettings Load(string path)
    {
        if (string.IsNullOrEmpty(path)) return null;
        if (_cache.TryGetValue(path, out var v)) return v;
        v = ResourceLoader.Exists(path) ? ResourceLoader.Load(path) as VisionSettings : null;
        _cache[path] = v;
        return v;
    }

    /// <summary>Every vision file under res://ships/vision/classes/.</summary>
    public static IEnumerable<VisionSettings> All()
    {
        using var dir = DirAccess.Open(Root);
        if (dir == null) yield break;
        foreach (string f in dir.GetFiles())
            if (f.EndsWith(".tres") && Load(Root.PathJoin(f)) is { } v)
                yield return v;
    }

    /// <summary>Reference range (m), height (m) and the target's size (x) for one way of seeing.</summary>
    public float RangeOf(SightBy by) => 1000f * Mathf.Max(0f, by switch { SightBy.Lookout => LookoutRange, SightBy.Radar => RadarRange, SightBy.Infrared => InfraredRange, _ => 0f });
    public float HeightOf(SightBy by) => by switch { SightBy.Radar => RadarHeight, SightBy.Infrared => InfraredHeight, _ => LookoutHeight };
    public float SizeFor(SightBy by) => Mathf.Max(0f, by switch { SightBy.Lookout => VisualSize, SightBy.Radar => RadarSize, SightBy.Infrared => InfraredSize, _ => 0f });
    public string SystemOf(SightBy by) => by switch { SightBy.Radar => RadarSystem, SightBy.Infrared => InfraredSystem, _ => "" };

    public string Readout()
    {
        var rules = VisionRules.Load();
        var sb = new System.Text.StringBuilder();
        sb.Append("Right now (weather, light and sea state; jamming not counted). Range by lookouts / radar / infrared, in km;\n\"h\" marks a range cut by the horizon.\n\nThis class sees:\n");
        foreach (var t in All()) sb.Append($"  {t.ClassName}: {Line(rules, this, t)}\n");
        sb.Append("\nThis class is seen by:\n");
        foreach (var o in All()) sb.Append($"  {o.ClassName}: {Line(rules, o, this)}\n");
        return sb.ToString().TrimEnd();
    }

    private static string Line(VisionRules rules, VisionSettings o, VisionSettings t)
    {
        var parts = new List<string>();
        foreach (SightBy by in Sight.Ways)
        {
            if (o.RangeOf(by) <= 0f) { parts.Add("none"); continue; }
            float open = Sight.OpenRange(o, t, by);
            float r = Sight.Range(rules, o, t, by);
            parts.Add(VisionRules.Km(r) + (r < open - 0.5f ? " h" : ""));
        }
        float best = Sight.BestRange(rules, o, t, out SightBy way);
        return string.Join(" / ", parts) + (way == SightBy.None ? "  (never seen)" : $"  -> {VisionRules.Km(best)} km by {Sight.Word(way)}");
    }
}
