using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;
using NavalWargame.Weapons.Damage.Rules;
using NavalWargame.World;

namespace NavalWargame.Weapons.Parts;

/// <summary>
/// How hits are decided, in game terms (Takeru's rule, Game Rules Systems plan):
///   guns      every round really flies: it leaves the barrel with the mount's spread and aiming error (wider in a
///             rough sea, from the environment rules), follows the projectile's flight, and hits if its path meets
///             the target's hull (or bursts close enough, with a proximity fuze). So spread, range and target size
///             decide hits, with no dice.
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

    /// <summary>Spread a mount's rounds have right now (mrad, one standard deviation): the mount's spread and aiming
    /// error, times the sea-state factor from the environment rules (1 in a calm sea).</summary>
    public static float SpreadNow(MountSettings m) => m.TotalSpreadMrad * Conditions.GunSpreadFactor;

    /// <summary>Chance that one round hits. Its error across and up is normal (one standard deviation = spread x
    /// range) and must fall inside the target's outline seen along the falling round's path: the width it shows by
    /// the height it shows plus the deck area a round coming down can strike. Averaged over eight bearings; a
    /// proximity fuze widens the outline by its stand-off on every side. Matches rounds flown at a box of the same
    /// size (checked by the parts self-test).</summary>
    public static float GunChance(float spreadMrad, float range, float length, float beam, float height, float fallRad, float standoff = 0f)
    {
        float sigma = Mathf.Max(spreadMrad * 0.001f * range, 1e-4f);
        float fall = Mathf.Clamp(fallRad, 0f, 1.4f);
        float sum = 0f;
        const int N = 8;
        for (int i = 0; i < N; i++)
        {
            float a = (i + 0.5f) / N * Mathf.Pi * 0.5f;       // one quadrant covers every bearing by symmetry
            float across = length * Mathf.Sin(a) + beam * Mathf.Cos(a);
            float wide = across + 2f * standoff;
            // the deck seen from above the line of fire adds its area (length x beam x sin fall), spread over the width
            float deep = length * beam / Mathf.Max(across, 0.01f);
            float tall = height * Mathf.Cos(fall) + deep * Mathf.Sin(fall) + 2f * standoff;
            sum += Erf(wide / (2f * Mathf.Sqrt2 * sigma)) * Erf(tall / (2f * Mathf.Sqrt2 * sigma));
        }
        return sum / N;
    }

    /// <summary>Chance that at least one of n rounds hits.</summary>
    public static float BurstChance(float perRound, int n) => 1f - Mathf.Pow(1f - Mathf.Clamp(perRound, 0f, 1f), Mathf.Max(n, 0));

    /// <summary>Error function (Abramowitz and Stegun 7.1.26, error under 1.5e-7).</summary>
    public static float Erf(float x)
    {
        float s = Mathf.Sign(x);
        x = Mathf.Abs(x);
        float t = 1f / (1f + 0.3275911f * x);
        float y = 1f - (((((1.061405429f * t - 1.453152027f) * t) + 1.421413741f) * t - 0.284496736f) * t + 0.254829592f) * t * Mathf.Exp(-x * x);
        return s * y;
    }

    /// <summary>Table of one gun's chance per round against every reference target at the readout ranges, with
    /// the spread as it is now (sea state included). burst > 1 adds the chance that a burst of that many scores.</summary>
    public static string GunTable(ProjectileSettings p, MountSettings m, float maxRange, System.Func<TargetSizeSettings, float> standoff = null, int burst = 0)
    {
        var rules = Load();
        var targets = TargetSizeSettings.All();
        if (p == null || m == null) return "Pick a projectile and a mount to see hit chances.";
        if (targets.Count == 0) return "No reference targets in " + TargetSizeSettings.Folder + ".";
        float spread = SpreadNow(m);
        float sea = Conditions.GunSpreadFactor;
        var sb = new System.Text.StringBuilder();
        sb.Append($"Spread now {spread:0.##} mrad" + (sea > 1.001f ? $" (x{sea:0.##} for sea state {Conditions.SeaState})" : " (calm-sea value)") + "\n");
        sb.Append(burst > 1 ? $"Chance per round, and that a burst of {burst} scores at least once:\n" : "Chance per round:\n");
        sb.Append("  range    ");
        foreach (var t in targets) sb.Append($"{PartFiles.Short(t.DisplayName),-22}");
        sb.Append('\n');
        float pmax = p.MaxRange().range;
        foreach (float r in rules.Ranges)
        {
            sb.Append($"  {r / 1000f,4:0.0} km  ");
            if (r > maxRange) { sb.Append("beyond the gun's longest shot\n"); continue; }
            if (r > pmax) { sb.Append("beyond the round's reach\n"); continue; }
            var (el, _) = p.Solve(r, 0f);
            float fall = p.Trajectory(el, r).fall;
            foreach (var t in targets)
            {
                float c = GunChance(spread, r, t.Length, t.Beam, t.Height, fall, standoff?.Invoke(t) ?? 0f);
                string cell = Pct(c) + (burst > 1 ? $" / {Pct(BurstChance(c, burst))}" : "");
                sb.Append($"{cell,-22}");
            }
            sb.Append('\n');
        }
        return sb.ToString().TrimEnd();
    }

    private static string Pct(float c) => c >= 0.995f ? "99%+" : c < 0.0005f ? "0%" : $"{c * 100f:0.#}%";

    public string Readout()
    {
        var sb = new System.Text.StringBuilder();
        sb.Append("Guns: every round flies; spread, range and target size decide hits (no dice).\n");
        sb.Append("Missiles: rolled hit chance in each missile's settings.\n\nReference targets:\n");
        foreach (var t in TargetSizeSettings.All())
            sb.Append($"  {PartFiles.Short(t.DisplayName)}: {t.Length:0.#} x {t.Beam:0.#} m, {t.Height:0.#} m high; shows {PresentedWidth(t.Length, t.Beam):0.#} m wide on average\n");
        sb.Append($"Readout ranges: {string.Join(", ", Ranges.Select(r => $"{r:0} m"))}\n");
        float sea = Conditions.GunSpreadFactor;
        sb.Append($"Sea state {Conditions.SeaState}: gun spread x{sea:0.##} (set under Environment)");
        return sb.ToString();
    }
}
