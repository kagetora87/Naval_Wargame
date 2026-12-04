using System.Collections.Generic;
using Godot;
using NavalWargame.Weapons.Damage.Rules;

namespace NavalWargame.Weapons.Ew;

/// <summary>
/// One jammer type: strength in jam units (1 = the reference jammer), reach, and the kinds of sensor it works against.
/// A <see cref="Jammer"/> node on a ship points at one of these. Files: `res://weapons/ew/jammers/*.tres`.
/// Every value is a neutral placeholder for the designer to fill in.
/// </summary>
[GlobalClass]
public partial class JammerSettings : Resource, IReadout
{
    public const string Root = "res://weapons/ew/jammers";

    /// <summary>Name shown to the player and on the Tuning screen.</summary>
    [Export] public string DisplayName = "Jammer";
    /// <summary>Jamming strength in jam units (x): 1 = the reference jammer. Strengths of several jammers add up. Placeholder.</summary>
    [Export(PropertyHint.Range, "0,10,0.05")] public float Strength = 1f;
    /// <summary>Sensors farther than this from the jammer (m) are not affected. Placeholder.</summary>
    [Export] public float Range = 60000f;
    /// <summary>Ship system that must be working for the jammer to work (damage rules); empty = always works.</summary>
    [Export] public string SystemName = "";

    [ExportGroup("Works against")]
    /// <summary>Works against search radars.</summary>
    [Export] public bool SearchRadars = true;
    /// <summary>Works against fire-control radars.</summary>
    [Export] public bool FireControlRadars = true;
    /// <summary>Works against radar seekers on missiles.</summary>
    [Export] public bool RadarSeekers = true;
    /// <summary>Works against datalinks.</summary>
    [Export] public bool Datalinks;

    private static readonly Dictionary<string, JammerSettings> _cache = new();

    public static JammerSettings Load(string path)
    {
        if (string.IsNullOrEmpty(path)) return null;
        if (_cache.TryGetValue(path, out var j)) return j;
        j = ResourceLoader.Exists(path) ? ResourceLoader.Load(path) as JammerSettings : null;
        _cache[path] = j;
        return j;
    }

    public static IEnumerable<(string path, JammerSettings j)> All()
    {
        using var dir = DirAccess.Open(Root);
        if (dir == null) yield break;
        foreach (string f in dir.GetFiles())
            if (f.EndsWith(".tres") && Load(Root.PathJoin(f)) is { } j)
                yield return (Root.PathJoin(f), j);
    }

    public bool Works(EwBand band) => band switch
    {
        EwBand.SearchRadar => SearchRadars,
        EwBand.FireControlRadar => FireControlRadars,
        EwBand.RadarSeeker => RadarSeekers,
        EwBand.Datalink => Datalinks,
        _ => false,
    };

    public string Bands()
    {
        var l = new List<string>();
        if (SearchRadars) l.Add("search radars");
        if (FireControlRadars) l.Add("fire-control radars");
        if (RadarSeekers) l.Add("radar seekers");
        if (Datalinks) l.Add("datalinks");
        return l.Count == 0 ? "nothing" : string.Join(", ", l);
    }

    public string Readout()
    {
        var r = EwRules.Load();
        float km = r.ReferenceSensorRange / 1000f;
        return $"Against the {km:0.#} km reference sensor inside {Range / 1000f:0.#} km: {km * r.ShareFor(Strength, 0f):0.#} km (resistance 0), "
            + $"{km * r.ShareFor(Strength, 0.5f):0.#} km (0.5), {km * r.ShareFor(Strength, 0.9f):0.#} km (0.9)\nWorks against: {Bands()}";
    }
}
