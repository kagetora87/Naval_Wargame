using System.Collections.Generic;
using Godot;
using NavalWargame.Weapons.Damage.Rules;

namespace NavalWargame.Sensors.Radar;

/// <summary>
/// How a kind of contact shows on radar: its radar cross-section, how that changes with aspect, its height, and (for
/// things that are not ships) which node type it is attached to automatically. Ship classes point at one through their
/// <see cref="RadarFit"/>; any other object (missiles, chaff clouds, aircraft later) gets one when a node of the type
/// named in <see cref="AttachTo"/> enters the scene, so no weapon code knows about radar.
/// Files: `res://sensors/radar/echoes/&lt;name&gt;.tres`. Every value is a neutral placeholder.
/// </summary>
[GlobalClass]
public partial class RadarEchoSettings : Resource, IReadout
{
    public const string Root = "res://sensors/radar/echoes";

    /// <summary>Name shown on the Tuning screen.</summary>
    [Export] public string DisplayName = "Echo";
    /// <summary>Name of the kind of contact in the readouts.</summary>
    [Export] public string ContactName = "Contact";
    /// <summary>Node class name this echo attaches itself to when such a node enters the scene (for example Missile,
    /// ChaffCloud); empty for ship classes, which point at their echo through their radar fit.</summary>
    [Export] public string AttachTo = "";

    [ExportGroup("Echo")]
    /// <summary>Radar cross-section seen from the beam (m^2). Placeholder.</summary>
    [Export] public float CrossSection = 1000f;
    /// <summary>Cross-section seen from straight ahead or astern, as a share of the beam figure (x). Placeholder.</summary>
    [Export(PropertyHint.Range, "0,2,0.01")] public float BowOnFactor = 0.5f;
    /// <summary>Height of the top of the contact above the water (m): the horizon and sea clutter use it. Flying contacts
    /// use their real height when it is greater. Placeholder.</summary>
    [Export] public float Height = 25f;
    /// <summary>Seconds over which a new contact's echo grows to full size (a chaff cloud blooming); 0 = at once.
    /// Placeholder.</summary>
    [Export] public float GrowTime;
    /// <summary>Usual speed of this kind of contact (m/s); only used for the readouts (sea-clutter rejection). Placeholder.</summary>
    [Export] public float TypicalSpeed = 10f;

    private static readonly Dictionary<string, RadarEchoSettings> _cache = new();

    public static RadarEchoSettings Load(string path)
    {
        if (string.IsNullOrEmpty(path)) return null;
        if (_cache.TryGetValue(path, out var v)) return v;
        v = ResourceLoader.Exists(path) ? ResourceLoader.Load(path) as RadarEchoSettings : null;
        _cache[path] = v;
        return v;
    }

    /// <summary>Every echo file under res://sensors/radar/echoes/.</summary>
    public static IEnumerable<RadarEchoSettings> All()
    {
        using var dir = DirAccess.Open(Root);
        if (dir == null) yield break;
        foreach (string f in dir.GetFiles())
            if (f.EndsWith(".tres") && Load(Root.PathJoin(f)) is { } v)
                yield return v;
    }

    /// <summary>Cross-section (m^2) seen at this angle off the bow (0 = bow-on, 90 = beam).</summary>
    public float CrossSectionAt(float offBowDeg)
    {
        float s = Mathf.Abs(Mathf.Sin(Mathf.DegToRad(offBowDeg)));
        return Mathf.Max(0f, CrossSection) * Mathf.Lerp(Mathf.Max(BowOnFactor, 0f), 1f, s);
    }

    public string Readout()
    {
        var rules = RadarRules.Load();
        var sb = new System.Text.StringBuilder();
        sb.Append($"{ContactName}: {CrossSection:0.##} m² from the beam, {CrossSection * BowOnFactor:0.##} m² bow-on; top {Height:0.#} m above the water");
        sb.Append(AttachTo != "" ? $"; attached to every {AttachTo} node.\n" : ".\n");
        sb.Append("Range at which each radar set has a 50% chance per scan right now, beam-on, from a 25 m mast:\n");
        foreach (var r in RadarSettings.All())
            sb.Append($"  {r.ShortName}: {RadarRules.Km(RadarModel.DetectionRange(rules, r, 25f, CrossSection, Height, TypicalSpeed, out string cut))} km{cut}\n");
        return sb.ToString().TrimEnd();
    }
}
