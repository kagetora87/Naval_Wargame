using System.Collections.Generic;
using Godot;
using NavalWargame.Ships.Hulls;

namespace NavalWargame.Weapons.Damage.Rules;

/// <summary>
/// One warhead or round, in game terms: its size in explosion units (1 = heavy anti-ship missile) and how that size
/// splits between blast, fragments and fire, plus the kinetic hit points of the round itself. Weapons point at a
/// warhead file by path, so a new weapon can reuse one or get its own copy. Files live in `res://weapons/warheads/`.
/// The visual size of each weapon's explosion stays in that weapon's own settings.
/// </summary>
[GlobalClass]
public partial class WarheadSettings : Resource, IReadout
{
    public const string Folder = "res://weapons/warheads";

    /// <summary>Name shown to the player and on the Tuning screen.</summary>
    [Export] public string DisplayName = "Warhead";
    /// <summary>Warhead size in explosion units: 1 = heavy anti-ship missile, 0 = no explosive (a solid round). Placeholder.</summary>
    [Export(PropertyHint.Range, "0,10,0.001")] public float ExplosionUnits = 1f;
    /// <summary>Share of the full blast damage this warhead deals (0-1). Placeholder.</summary>
    [Export(PropertyHint.Range, "0,2,0.01")] public float BlastShare = 1f;
    /// <summary>Share of the full fragment damage (0-1); a pre-fragmented warhead sets this high. Placeholder.</summary>
    [Export(PropertyHint.Range, "0,2,0.01")] public float FragmentShare = 1f;
    /// <summary>Multiplier (x) on the chance to start a fire (below 1 less, above 1 more; leftover fuel raises it). Placeholder.</summary>
    [Export(PropertyHint.Range, "0,5,0.05")] public float FireFactor = 1f;
    /// <summary>Hit points (HP) the round itself deals to the section it strikes (bullets, solid shot, a missile body). Placeholder.</summary>
    [Export] public float KineticDamage = 0f;

    private static readonly Dictionary<string, WarheadSettings> _cache = new();

    /// <summary>The warhead file at <paramref name="path"/> (cached; null when the path is empty or missing).</summary>
    public static WarheadSettings Load(string path)
    {
        if (string.IsNullOrEmpty(path)) return null;
        if (_cache.TryGetValue(path, out var w)) return w;
        w = ResourceLoader.Exists(path) ? ResourceLoader.Load(path) as WarheadSettings : null;
        _cache[path] = w;
        return w;
    }

    /// <summary>A plain warhead of the given size, for detonations that name no warhead file (scripted tests).</summary>
    public static WarheadSettings Plain(float units) => new() { DisplayName = $"{units:0.##}-unit warhead", ExplosionUnits = units };

    /// <summary>Every warhead file in the warheads folder.</summary>
    public static IEnumerable<WarheadSettings> All()
    {
        using var dir = DirAccess.Open(Folder);
        if (dir == null) yield break;
        foreach (string f in dir.GetFiles())
            if (f.EndsWith(".tres") && Load(Folder.PathJoin(f)) is { } w) yield return w;
    }

    public string Readout()
    {
        var r = DamageRules.Load();
        var sb = new System.Text.StringBuilder();
        float u = ExplosionUnits;
        if (u > 0f)
            sb.Append($"Blast radius {r.BlastRadius(u):0.#} m, fragment radius {r.FragmentRadius(u):0.#} m, fire radius {r.FireRadius(u):0.#} m\n"
                + $"Fire chance at the centre {r.FireChance(this, 0f) * 100f:0}%\n");
        sb.Append("Damage on a direct hit, by armour class:\n");
        foreach (ArmourClass a in System.Enum.GetValues<ArmourClass>())
            sb.Append($"  {a}: {r.ExplosionDamage(this, 0f, a, true) + r.KineticDamage(this, a):0} HP\n");
        sb.Append("\nHits to destroy a section, then to sink by flooding (direct hits on the waterline):\n");
        foreach (var h in HullClassSettings.All())
            sb.Append($"  {h.DisplayName}: {h.HitsSummary(this)}\n");
        return sb.ToString().TrimEnd();
    }
}
