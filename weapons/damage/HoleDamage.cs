using Godot;
using NavalWargame.Ships;

namespace NavalWargame.Weapons.Damage;

/// <summary>Entry point for weapons: one call leaves the hole, the vent breach, the fire and its spread.</summary>
public static class HoleDamage
{
    /// <summary>Most recent hole (test runs).</summary>
    public static ImpactHole Last;

    private static readonly bool Profile = System.Environment.GetEnvironmentVariable("FX_PROFILE") == "1";

    public static ImpactHole Apply(Ship ship, HullProbe.Hit entry, Vector3 dir, HoleSpec spec)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        string prof = "";
        void Mark(string step) { if (Profile) { prof += $" {step} {sw.Elapsed.TotalMilliseconds:0.0}"; sw.Restart(); } }
        var hole = ImpactHole.Make(ship, entry, dir, spec, ship.Metal);
        Mark($"hole[{hole.ProfLog}]");
        if (spec.Fire > 0f) hole.Ignite(spec.Fire, spec.FireDuration);
        Mark($"ignite[{ShipFire.ProfLog}]");
        ImpactHole vent = null;
        if (spec.Vent)
        {
            // the internal blast gets out through the deck above (or a panel 2-4 R further in)
            var rng = new RandomNumberGenerator { Seed = hole.Seed + 11u };
            Vector3 inPt = entry.Point + new Vector3(dir.X, 0, dir.Z).Normalized() * hole.R * rng.RandfRange(2f, 4f);
            var up = HullProbe.Ray(ship, inPt + Vector3.Up * 25f, Vector3.Down, 40f);
            if (up.Ok && up.Normal.Y > 0.6f && up.Point.Y > entry.Point.Y && up.Point.Y - entry.Point.Y < 12f)
            {
                var vs = new HoleSpec
                {
                    Name = "vent", DiameterMin = hole.R * 2f * 0.4f, DiameterMax = hole.R * 2f * 0.7f, AspectMin = 1f, AspectMax = 1.25f,
                    PetalsMin = spec.PetalsMin - 1, PetalsMax = spec.PetalsMax - 2, PetalLenMin = 0.22f, PetalLenMax = 0.38f,
                    RadialC = 3.5f, StreakMin = 0.5f, StreakMax = 1.5f, Smoke = 0.3f, Fire = 0.3f, Vent = false, Cavity = "Light",
                    FireDuration = spec.FireDuration,
                };
                vent = ImpactHole.Make(ship, up, dir, vs, ship.Metal, hole.Seed + 3u, outward: true);
            }
        }
        Mark(vent != null ? $"vent[{vent.ProfLog}]" : "vent(none)");
        int patches = new RandomNumberGenerator { Seed = hole.Seed + 5u }.RandiRange(spec.SecondaryMin, spec.SecondaryMax);
        if (spec.Fire > 0f && (patches > 0 || vent != null))
            ship.AddChild(new FireSpread { Ship = ship, Origin = hole, Vent = vent, Patches = patches, Name = "FireSpread" });
        Mark("spread");
        if (Profile) GD.Print($"fx-profile hole:{prof}");
        GD.Print($"Hole: {spec.Name} R={hole.R:0.00} aspect={hole.Aspect:0.00} at {entry.Point} on {entry.Mesh.Name} metal={ship.Metal} vent={(vent != null)} patches={patches}");
        Last = hole;
        return hole;
    }
}
