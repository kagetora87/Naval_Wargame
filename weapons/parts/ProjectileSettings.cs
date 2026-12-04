using System.Collections.Generic;
using Godot;
using NavalWargame.Weapons.Damage.Rules;

namespace NavalWargame.Weapons.Parts;

/// <summary>
/// A gun round in game terms: how fast it leaves the barrel, how heavy and how wide it is (which together give its
/// drag), when it self-destructs, and which warhead it carries. Guns point at a projectile file by path, so a new gun
/// can reuse a round or get its own copy. Files live in `res://weapons/parts/projectiles/`. The flight is game-level:
/// gravity plus one drag factor worked out from mass and calibre, no wind or spin.
/// </summary>
[GlobalClass]
public partial class ProjectileSettings : Resource, IReadout
{
    public const string Folder = "res://weapons/parts/projectiles";
    /// <summary>Sea-level air density used by the drag factor (kg/m3).</summary>
    public const float AirDensity = 1.225f;
    public const float Gravity = 9.81f;

    /// <summary>Name shown to the player and on the Tuning screen.</summary>
    [Export] public string DisplayName = "Projectile";
    /// <summary>Speed leaving the barrel (m/s). Placeholder.</summary>
    [Export(PropertyHint.Range, "50,2000,1")] public float MuzzleVelocity = 800f;
    /// <summary>Mass of the projectile in flight (kg). Placeholder.</summary>
    [Export(PropertyHint.Range, "0.001,1000,0.001")] public float Mass = 1f;
    /// <summary>Calibre: the projectile's diameter (mm). Placeholder.</summary>
    [Export(PropertyHint.Range, "1,500,0.1")] public float Calibre = 40f;
    /// <summary>Drag shape factor (x): about 0.2 for a long pointed shell, 0.3 for a bullet, 1 for a blunt slug.
    /// Drag factor = 0.5 x air density x shape factor x cross-section / mass. Placeholder.</summary>
    [Export(PropertyHint.Range, "0.01,2,0.0001")] public float FormFactor = 0.25f;
    /// <summary>A round that has hit nothing self-destructs (or is removed, without a warhead) after this long (s). Placeholder.</summary>
    [Export(PropertyHint.Range, "0.5,200,0.5")] public float SelfDestructTime = 20f;
    /// <summary>Below this speed a round counts as spent and is removed (m/s; 0 = never). Placeholder.</summary>
    [Export(PropertyHint.Range, "0,500,1")] public float SpentSpeed = 0f;
    /// <summary>Warhead file for the damage rules (explosion units, blast and fragment shares, fire factor, kinetic
    /// hit points).</summary>
    [Export(PropertyHint.File, "*.tres")] public string WarheadFile = "";

    public WarheadSettings Warhead => WarheadSettings.Load(WarheadFile);

    /// <summary>Drag factor k in dv/dt = -k |v| v - g (1/m), from mass, calibre and shape.</summary>
    public float DragK
    {
        get
        {
            float r = Calibre * 0.0005f;
            return 0.5f * AirDensity * FormFactor * Mathf.Pi * r * r / Mathf.Max(Mass, 1e-6f);
        }
    }

    /// <summary>The shape factor that gives drag factor k at this mass and calibre (used when moving old settings over).</summary>
    public float FormFactorFor(float k)
    {
        float r = Calibre * 0.0005f;
        return k * Mathf.Max(Mass, 1e-6f) / (0.5f * AirDensity * Mathf.Pi * r * r);
    }

    // ---------------------------------------------------------------- flight

    /// <summary>One integration step of a round's flight (semi-implicit Euler, the same in every gun).</summary>
    public void Step(ref Vector3 pos, ref Vector3 vel, float h, float k)
    {
        float v = vel.Length();
        vel += (-k * v * vel + Vector3.Down * Gravity) * h;
        pos += vel * h;
    }

    /// <summary>Height (relative to the muzzle), time and speed at a horizontal distance, for a shot at elevation el
    /// (rad) from a still mount. reached = false when the round fell to dy = -drop or slowed to a stop first.</summary>
    public (float h, float t, float v, float fall, bool reached) Trajectory(float el, float dist, float drop = float.MaxValue)
    {
        float v0 = MuzzleVelocity, k = DragK;
        float vx = v0 * Mathf.Cos(el), vy = v0 * Mathf.Sin(el), x = 0f, y = 0f, t = 0f;
        const float Dt = 0.02f;
        while (x < dist && t < 200f)
        {
            float v = Mathf.Sqrt(vx * vx + vy * vy);
            float h = Mathf.Min(Dt, (dist - x) / Mathf.Max(vx, 1f));
            vx -= k * v * vx * h;
            vy -= (k * v * vy + Gravity) * h;
            x += vx * h; y += vy * h; t += h;
            if (vx < 1f || y < -drop) break;
        }
        return (y, t, Mathf.Sqrt(vx * vx + vy * vy), Mathf.Atan2(-vy, Mathf.Max(vx, 1e-3f)), x >= dist - 0.01f && y >= -drop);
    }

    /// <summary>Elevation (rad) that puts the round dy above the muzzle at horizontal distance dist (low arc), and
    /// its time of flight. Secant search, a few trajectory runs.</summary>
    public (float el, float t) Solve(float dist, float dy)
    {
        float a = Mathf.Atan2(dy, dist), b = a + 0.02f;
        float fa = Trajectory(a, dist).h - dy, fb = Trajectory(b, dist).h - dy;
        for (int i = 0; i < 8 && Mathf.Abs(fb) > 0.05f; i++)
        {
            float c = b - fb * (b - a) / (fb - fa == 0f ? 1e-6f : fb - fa);
            c = Mathf.Clamp(c, -0.3f, 0.78f);
            a = b; fa = fb; b = c; fb = Trajectory(b, dist).h - dy;
        }
        return (b, Trajectory(b, dist).t);
    }

    /// <summary>Horizontal distance where a round fired at elevation el (rad) from height h0 comes back down to sea
    /// level, and its time of flight then. Stops at the self-destruct time.</summary>
    public (float range, float t) RangeAt(float el, float h0 = 0f)
    {
        float k = DragK;
        float vx = MuzzleVelocity * Mathf.Cos(el), vy = MuzzleVelocity * Mathf.Sin(el), x = 0f, y = h0, t = 0f;
        const float Dt = 0.01f;
        while (t < SelfDestructTime)
        {
            float v = Mathf.Sqrt(vx * vx + vy * vy);
            float px = x, py = y;
            vx -= k * v * vx * Dt;
            vy -= (k * v * vy + Gravity) * Dt;
            x += vx * Dt; y += vy * Dt; t += Dt;
            if (y <= 0f && vy < 0f) return (px + (x - px) * py / Mathf.Max(py - y, 1e-5f), t);
            if (SpentSpeed > 0f && v < SpentSpeed) return (x, t);
        }
        return (x, t);
    }

    /// <summary>Longest range before the self-destruct time, and the elevation (deg) that gives it.</summary>
    public (float range, float elevDeg, float t) MaxRange(float h0 = 0f)
    {
        float best = 0f, bestEl = 0f, bestT = 0f;
        for (float e = 0f; e <= 60f; e += 1f)
        {
            var (r, t) = RangeAt(Mathf.DegToRad(e), h0);
            if (r > best) { best = r; bestEl = e; bestT = t; }
        }
        for (float e = bestEl - 1f; e <= bestEl + 1f; e += 0.1f)
        {
            var (r, t) = RangeAt(Mathf.DegToRad(Mathf.Max(e, 0f)), h0);
            if (r > best) { best = r; bestEl = e; bestT = t; }
        }
        return (best, bestEl, bestT);
    }

    // ---------------------------------------------------------------- files

    private static readonly Dictionary<string, ProjectileSettings> _cache = new();

    /// <summary>The projectile file at path (cached, the same instance the Tuning screen edits; null when missing).</summary>
    public static ProjectileSettings Load(string path)
    {
        if (string.IsNullOrEmpty(path)) return null;
        if (_cache.TryGetValue(path, out var p) && p != null) return p;
        p = ResourceLoader.Exists(path) ? ResourceLoader.Load(path) as ProjectileSettings : null;
        _cache[path] = p;
        return p;
    }

    public string Readout()
    {
        var sb = new System.Text.StringBuilder();
        var rules = HitRules.Load();
        sb.Append($"Drag factor {DragK * 1000f:0.0000} per km (from {Mass:0.###} kg, {Calibre:0.#} mm, shape {FormFactor:0.###})\n");
        var (max, el, tmax) = MaxRange();
        sb.Append($"Longest range {max / 1000f:0.0} km at {el:0.#} deg elevation, {tmax:0.0} s flight"
            + (tmax >= SelfDestructTime - 0.05f ? " (cut short by the self-destruct time)" : "") + "\n");
        sb.Append("Flat-fire table (to a point at muzzle height):\n");
        sb.Append("  range      elevation   flight time   speed left   falling at\n");
        foreach (float r in rules.Ranges)
        {
            if (r > max) { sb.Append($"  {r / 1000f,5:0.0} km   out of range\n"); continue; }
            var (e, _) = Solve(r, 0f);
            var tr = Trajectory(e, r);
            sb.Append($"  {r / 1000f,5:0.0} km   {Mathf.RadToDeg(e),6:0.00} deg   {tr.t,7:0.00} s   {tr.v,6:0} m/s   {Mathf.RadToDeg(tr.fall),6:0.0} deg\n");
        }
        if (Warhead is { } w) sb.Append($"Warhead: {w.DisplayName} ({w.ExplosionUnits:0.###} explosion units, {w.KineticDamage:0} HP kinetic)");
        else sb.Append("No warhead file: the round does no damage under the rules.");
        return sb.ToString().TrimEnd();
    }
}
