using System.Collections.Generic;
using Godot;
using NavalWargame.Weapons;
using NavalWargame.Weapons.Damage.Rules;

namespace NavalWargame.Ships.Hulls;

/// <summary>
/// Where weapons meet the damage rules. Every detonation already goes through <see cref="Blasts.Report"/>; this
/// listens there and hands the burst to every ship in reach (a direct hit to the ship that was struck, a near miss to
/// any ship inside the fragment radius). Rounds with no explosive call <see cref="Kinetic"/>. Weapons ask
/// <see cref="IsUp"/> before firing. Ships with no hull class are left alone (visual damage only, as before).
/// </summary>
public static class DamageSystem
{
    private static readonly List<ShipDamage> _ships = new();

    static DamageSystem() => Blasts.Occurred += OnBlast;

    public static void Register(ShipDamage d) { if (!_ships.Contains(d)) _ships.Add(d); }
    public static void Unregister(ShipDamage d) => _ships.Remove(d);

    public static ShipDamage For(Ship s)
    {
        if (s == null) return null;
        foreach (var d in _ships)
            if (d.Ship == s) return d;
        return null;
    }

    /// <summary>Is this system on this ship working? True for ships without damage rules and for unknown names.</summary>
    public static bool IsUp(Ship s, string system)
    {
        if (!DamageRules.Load().Enabled) return true;
        var d = For(s);
        return d?.State == null || d.State.IsUp(system);
    }

    /// <summary>Is this ship under the damage rules (it has a hull class and the rules are on)? Weapons then leave
    /// its fate to the rules and skip their own older hit counters.</summary>
    public static bool Governs(Ship s) => DamageRules.Load().Enabled && For(s)?.State != null;

    /// <summary>Under the rules: is this ship finished (foundering or sunk), so not worth more rounds?</summary>
    public static bool Finished(Ship s) => Governs(s) && (s.Sunk || For(s).State.Foundering);

    private static void OnBlast(Blasts.Blast b)
    {
        var rules = DamageRules.Load();
        if (!rules.Enabled) return;
        var w = b.Warhead ?? WarheadSettings.Plain(b.Size);
        float reach = Mathf.Max(rules.BlastRadius(w.ExplosionUnits), rules.FragmentRadius(w.ExplosionUnits));
        foreach (var d in _ships.ToArray())
        {
            if (!GodotObject.IsInstanceValid(d) || d.State == null || d.Ship.Sunk) continue;
            bool direct = b.Ship == d.Ship;
            if (!direct && !d.InReach(b.At, reach)) continue;
            d.Explosion(b.At, w, direct);
        }
    }

    /// <summary>A round with no explosive (bullets, solid shot) striking a ship at a world point.</summary>
    public static void Kinetic(Ship s, Vector3 at, WarheadSettings w)
    {
        if (w == null || !DamageRules.Load().Enabled) return;
        var d = For(s);
        if (d?.State != null && !s.Sunk) d.Kinetic(at, w);
    }
}
