using System.Collections.Generic;
using System.Linq;
using Godot;
using NavalWargame.Weapons.Damage.Rules;

namespace NavalWargame.Ships.Hulls;

/// <summary>
/// The damage side of one ship class: its sections (separate files beside this one, listed by file name), its reserve
/// buoyancy, which systems drive it, and its damage-control crew. A ship points at this file through
/// <see cref="Ship.HullClassPath"/>. Folder: `res://ships/hulls/&lt;class&gt;/`, file `&lt;class&gt;_hull.tres`.
/// </summary>
[GlobalClass]
public partial class HullClassSettings : Resource, IReadout
{
    public const string Root = "res://ships/hulls";

    /// <summary>Name shown to the player and on the Tuning screen.</summary>
    [Export] public string DisplayName = "Hull class";
    /// <summary>Section files in this folder, bow to stern.</summary>
    [Export] public string[] Sections = System.Array.Empty<string>();
    /// <summary>Systems that drive the ship. Speed falls with the share of them knocked out; with none left the ship stops.</summary>
    [Export] public string[] PropulsionSystems = System.Array.Empty<string>();

    [ExportGroup("Buoyancy")]
    /// <summary>Flood water (t) the ship can take before it founders. Placeholder.</summary>
    [Export] public float ReserveBuoyancy = 1000f;
    /// <summary>Height of the hull and superstructure above the waterline (m): hits above it miss, and it sets how far the
    /// ship goes down when it sinks. Placeholder.</summary>
    [Export] public float HullHeight = 15f;

    [ExportGroup("Damage control")]
    /// <summary>Damage-control teams. Each works on one problem at a time: worst fire first, then worst breach, then
    /// knocked-out systems. Placeholder.</summary>
    [Export(PropertyHint.Range, "0,20,1")] public int DamageControlTeams = 2;
    /// <summary>Fire intensity (0-1) one team puts out per second. Placeholder.</summary>
    [Export(PropertyHint.Range, "0,0.5,0.001")] public float FireFightRate = 0.02f;
    /// <summary>Flood rate one team plugs per second of work (t/s each second). Placeholder.</summary>
    [Export] public float BreachRepairRate = 0.05f;
    /// <summary>Seconds one team needs to bring a knocked-out system back (0 = never). Systems in a destroyed section
    /// stay down. Placeholder.</summary>
    [Export] public float SystemRepairTime = 120f;
    /// <summary>Water the pumps remove (t/s) while the ship is afloat. Placeholder.</summary>
    [Export] public float PumpRate = 1f;

    private static readonly Dictionary<string, HullClassSettings> _cache = new();
    private List<HullSectionSettings> _sections;
    private string _sectionKey;

    public static HullClassSettings Load(string path)
    {
        if (string.IsNullOrEmpty(path)) return null;
        if (_cache.TryGetValue(path, out var h)) return h;
        h = ResourceLoader.Exists(path) ? ResourceLoader.Load(path) as HullClassSettings : null;
        _cache[path] = h;
        return h;
    }

    /// <summary>The section files, loaded (reloaded when the list of names changes).</summary>
    public List<HullSectionSettings> SectionList
    {
        get
        {
            string key = string.Join("|", Sections);
            if (_sections != null && key == _sectionKey) return _sections;
            string dir = ResourcePath.GetBaseDir();
            _sections = Sections.Select(f => ResourceLoader.Exists(dir.PathJoin(f)) ? ResourceLoader.Load(dir.PathJoin(f)) as HullSectionSettings : null)
                .Where(s => s != null).ToList();
            _sectionKey = key;
            return _sections;
        }
    }

    /// <summary>Every hull class under res://ships/hulls/ (one folder per class).</summary>
    public static IEnumerable<HullClassSettings> All()
    {
        using var root = DirAccess.Open(Root);
        if (root == null) yield break;
        foreach (string sub in root.GetDirectories())
        {
            using var dir = DirAccess.Open(Root.PathJoin(sub));
            if (dir == null) continue;
            foreach (string f in dir.GetFiles())
                if (f.EndsWith("_hull.tres") && Load(Root.PathJoin(sub).PathJoin(f)) is { } h) yield return h;
        }
    }

    // ---- readouts -----------------------------------------------------------------------------------------------

    /// <summary>Hits of this warhead needed to destroy the toughest section, and to sink the ship by flooding
    /// (direct hits on the waterline, spread over the sections from the middle out; random knock-outs and fires
    /// from a fixed seed).</summary>
    public string HitsSummary(WarheadSettings w)
    {
        var r = DamageRules.Load();
        var secs = SectionList;
        if (secs.Count == 0) return "no sections";
        float worst = 0f;
        foreach (var s in secs)
        {
            float dmg = r.ExplosionDamage(w, 0f, s.Armour, true) + r.KineticDamage(w, s.Armour);
            worst = Mathf.Max(worst, dmg > 0f ? s.HitPoints / dmg : float.PositiveInfinity);
        }
        string destroy = float.IsInfinity(worst) ? "never destroys a section" : $"{Mathf.CeilToInt(worst)} to destroy the toughest section";
        var (hits, t) = HitsToSink(w, 20);
        string sink = hits < 0 ? "does not sink it in 20 hits" : $"{hits} to sink (goes under {t / 60f:0.#} min after the hits)";
        return $"{destroy}, {sink}";
    }

    /// <summary>Smallest number of simultaneous waterline hits that sinks the ship, and the time it takes (s).</summary>
    public (int hits, float time) HitsToSink(WarheadSettings w, int maxHits)
    {
        for (int n = 1; n <= maxHits; n++)
        {
            var st = new HullState(this, DamageRules.Load(), 12345);
            var order = SectionOrderFromMiddle();
            for (int k = 0; k < n; k++) st.DirectHit(order[k % order.Count], w, belowBreachHeight: true);
            for (float t = 0f; t < 3600f; t += 5f)
            {
                st.Step(5f);
                if (st.Sunk) return (n, t);
                if (!st.Foundering && st.Quiet) break;
            }
        }
        return (-1, 0f);
    }

    private List<int> SectionOrderFromMiddle()
    {
        int n = SectionList.Count;
        return Enumerable.Range(0, n).OrderBy(i => Mathf.Abs(i - (n - 1) * 0.5f)).ToList();
    }

    public string Readout()
    {
        var sb = new System.Text.StringBuilder();
        var secs = SectionList;
        sb.Append($"{secs.Count} sections, {secs.Sum(s => s.HitPoints):0} HP in all, flood capacity {secs.Sum(s => s.FloodCapacity):0} t "
            + $"(founders at {ReserveBuoyancy:0} t)\n");
        foreach (var s in secs)
            sb.Append($"  {s.DisplayName} ({s.From:0.00}-{s.To:0.00}): {s.HitPoints:0} HP, {s.Armour}, {string.Join(", ", s.Systems)}\n");
        sb.Append("\nBy warhead:\n");
        foreach (var w in WarheadSettings.All())
            sb.Append($"  {w.DisplayName}: {HitsSummary(w)}\n");
        return sb.ToString().TrimEnd();
    }
}
