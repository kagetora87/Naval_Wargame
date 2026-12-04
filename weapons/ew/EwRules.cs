using Godot;
using NavalWargame.Weapons.Damage.Rules;

namespace NavalWargame.Weapons.Ew;

/// <summary>Kinds of sensor a jammer can work against.</summary>
public enum EwBand { SearchRadar, FireControlRadar, RadarSeeker, Datalink }

/// <summary>
/// Electronic warfare, kept abstract as in other naval strategy games: a jammer has a strength (jam units, 1 = the
/// reference jammer), a reach and the kinds of sensor it works against; a sensor has a resistance (0-1). Jamming
/// shrinks a sensor's range, but never below the burn-through share: targets that close are seen anyway.
/// Sensors and seekers ask <see cref="Ew.RangeShare"/> for their range share; jammers are <see cref="Jammer"/> nodes.
/// File: `res://weapons/ew/ew_rules.tres` (Tuning screen, F1). Every value is a neutral placeholder.
/// </summary>
[GlobalClass]
public partial class EwRules : Resource, IReadout
{
    public const string Path = "res://weapons/ew/ew_rules.tres";

    /// <summary>Name shown on the Tuning screen.</summary>
    [Export] public string DisplayName = "Electronic warfare";
    /// <summary>Turns jamming on or off (off: every sensor keeps its full range).</summary>
    [Export] public bool Enabled = true;
    /// <summary>How hard one jam unit bites (x): a sensor's range is divided by 1 + strength x this x (1 - resistance).
    /// Placeholder.</summary>
    [Export(PropertyHint.Range, "0,5,0.05")] public float EffectPerUnit = 1f;
    /// <summary>Share of its normal range a jammed sensor always keeps (0-1): burn-through. Placeholder.</summary>
    [Export(PropertyHint.Range, "0,1,0.01")] public float BurnThroughShare = 0.3f;
    /// <summary>Range (m) of the reference sensor used in the readouts.</summary>
    [Export] public float ReferenceSensorRange = 40000f;

    private static EwRules _loaded;

    public static EwRules Load()
    {
        if (_loaded != null) return _loaded;
        _loaded = ResourceLoader.Exists(Path) ? ResourceLoader.Load(Path) as EwRules : null;
        return _loaded ??= new EwRules();
    }

    /// <summary>Share of its normal range a sensor keeps against this total jamming strength (0-1).</summary>
    public float ShareFor(float strength, float resistance)
    {
        if (!Enabled || strength <= 0f) return 1f;
        float s = 1f / (1f + strength * Mathf.Max(EffectPerUnit, 0f) * (1f - Mathf.Clamp(resistance, 0f, 1f)));
        return Mathf.Max(s, Mathf.Clamp(BurnThroughShare, 0f, 1f));
    }

    public string Readout()
    {
        var sb = new System.Text.StringBuilder();
        float r = ReferenceSensorRange / 1000f;
        sb.Append($"Reference sensor, {r:0.#} km unjammed (resistance 0 / 0.5 / 0.9):\n");
        foreach (float j in new[] { 0.25f, 0.5f, 1f, 2f, 4f })
            sb.Append($"  {j:0.##} jam units: {r * ShareFor(j, 0f):0.#} / {r * ShareFor(j, 0.5f):0.#} / {r * ShareFor(j, 0.9f):0.#} km\n");
        sb.Append($"Burn-through: a jammed sensor always sees out to {r * BurnThroughShare:0.#} km.\n");
        sb.Append("\nJammers:\n");
        foreach (var (_, js) in JammerSettings.All())
            sb.Append($"  {js.DisplayName}: {js.Strength:0.##} units, reach {js.Range / 1000f:0.#} km, {js.Bands()}: reference sensor {r * ShareFor(js.Strength, 0f):0.#} km\n");
        return sb.ToString().TrimEnd();
    }
}
