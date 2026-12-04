using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;
using NavalWargame.Weapons.Damage.Rules;

namespace NavalWargame.Weapons.Parts;

/// <summary>
/// How hits are decided, in game terms (Takeru's rule, Game Rules Systems plan):
///   guns      every round really flies: it leaves the barrel with the mount's spread and aiming error, follows the
///             projectile's flight, and hits if its path meets the target's hull (or bursts close enough, with a
///             proximity fuze). So spread, range and target size decide hits, with no dice.
///   missiles  keep a rolled hit chance in their own settings (LightMissileSettings.HitChance, the interceptor's Pk).
/// This file holds the readout ranges, and its readout explains the gun chance used in every gun's table.
/// </summary>
[GlobalClass]
public partial class HitRules : Resource, IReadout
{
    public const string Path = "res://weapons/parts/hit_rules.tres";

    /// <summary>Name shown on the Tuning screen.</summary>
    [Export] public string DisplayName = "Hit rules";
    /// <summary>Ranges (m) the readout tables use, comma separated.</summary>
    [Export] public string ReadoutRanges = "500, 1000, 2000, 4000, 8000";

    public IEnumerable<float> Ranges =>
        (ReadoutRanges ?? "").Split(',').Select(s => float.TryParse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : 0f)
            .Where(v => v > 0f);

    public static HitRules Load() =>
        ResourceLoader.Exists(Path) ? ResourceLoader.Load(Path) as HitRules ?? new HitRules() : new HitRules();

    // ---------------------------------------------------------------- the gun hit chance (readouts and AI)

    /// <summary>Average width a hull of length L and beam B shows from a random bearing (m): (2/pi)(L + B).</summary>
    public static float PresentedWidth(float length, float beam) => 2f / Mathf.Pi * (length + beam);

    /// <summary>Chance that one round hits: its error across and up (normal, one standard deviation = spread x range)
    /// must fall inside the target's outline seen along the line of fire. The window is the presented width by the
    /// height plus the depth the falling round crosses (depth x tan fall angle); a proximity fuze widens both by
    /// twice its stand-off. Matches the flown rounds (checked by the parts self-test).</summary>
    public static float GunChance(float spreadMrad, float range, float length, float beam, float height, float fallRad, float standoff = 0f)
    {
        float sigma = Mathf.Max(spreadMrad * 0.001f * range, 1e-4f);
        float width = PresentedWidth(length, beam) + 2f * standoff;
        float tall = height + PresentedWidth(length, beam) * Mathf.Tan(Mathf.Clamp(fallRad, 0f, 1.4f)) + 2f * standoff;
        return Erf(width / (2f * Mathf.Sqrt2 * sigma)) * Erf(tall / (2f * Mathf.Sqrt2 * sigma));
    }

    /// <summary>Error function (Abramowitz and Stegun 7.1.26, error under 1.5e-7).</summary>
    public static float Erf(float x)
    {
        float s = Mathf.Sign(x);
        x = Mathf.Abs(x);
        float t = 1f / (1f + 0.3275911f * x);
        float y = 1f - (((((1.061405429f * t - 1.453152027f) * t) + 1.421413741f) * t - 0.284496736f) * t + 0.254829592f) * t * Mathf.Exp(-x * x);
        return s * y;
    }

    /// <summary>Table of one gun's chance per round against every reference target at the readout ranges.</summary>
    public static string GunTable(ProjectileSettings p, MountSettings m, float maxRange, System.Func<TargetSizeSettings, float> standoff = null)
    {
        var rules = Load();
        var targets = TargetSizeSettings.All();
        if (p == null || m == null) return "Pick a projectile and a mount to see hit chances.";
        if (targets.Count == 0) return "No reference targets in " + TargetSizeSettings.Folder + ".";
        var sb = new System.Text.StringBuilder();
        sb.Append($"Chance per round (rounds per hit), spread {m.TotalSpreadMrad:0.##} mrad, average bearing:\n");
        sb.Append("  range    ");
        foreach (var t in targets) sb.Append($"{t.DisplayName,-22}");
        sb.Append('\n');
        float pmax = p.MaxRange().range;
        foreach (float r in rules.Ranges)
        {
            sb.Append($"  {r / 1000f,4:0.0} km  ");
            if (r > maxRange || r > pmax) { sb.Append("beyond the gun's range\n"); continue; }
            var (el, _) = p.Solve(r, 0f);
            float fall = p.Trajectory(el, r).fall;
            foreach (var t in targets)
            {
                float c = GunChance(m.TotalSpreadMrad, r, t.Length, t.Beam, t.Height, fall, standoff?.Invoke(t) ?? 0f);
                string cell = c >= 0.995f ? "99%+ (1)" : $"{c * 100f:0.#}% ({(c > 0f ? 1f / c : float.PositiveInfinity):0.#})";
                sb.Append($"{cell,-22}");
            }
            sb.Append('\n');
        }
        return sb.ToString().TrimEnd();
    }

    public string Readout()
    {
        var sb = new System.Text.StringBuilder();
        sb.Append("Guns: every round flies; spread, range and target size decide hits (no dice).\n");
        sb.Append("Missiles: rolled hit chance in each missile's settings.\n\nReference targets:\n");
        foreach (var t in TargetSizeSettings.All())
            sb.Append($"  {t.DisplayName}: {t.Length:0.#} x {t.Beam:0.#} m, {t.Height:0.#} m high; shows {PresentedWidth(t.Length, t.Beam):0.#} m wide on average\n");
        sb.Append($"Readout ranges: {string.Join(", ", Ranges.Select(r => $"{r:0} m"))}");
        return sb.ToString();
    }
}
