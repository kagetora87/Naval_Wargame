using System;
using Godot;
using NavalWargame.Ships;

namespace NavalWargame.Weapons;

/// <summary>
/// One place every detonation is announced, so things near it can react (crew thrown overboard or killed, later
/// anything else that cares about blast). Size is in the same units as <see cref="Explosion.Size"/>: 1 = heavy
/// anti-ship missile, ~0.3 = light missile, ~0.05 = a 57 mm shell. Ship is the ship that was hit (null for
/// a burst in the air or in the sea). The damage rules (ships/hulls/DamageSystem.cs) listen here too.
/// </summary>
public static class Blasts
{
    public readonly struct Blast
    {
        public readonly Node World;
        public readonly Vector3 At;
        public readonly float Size;
        public readonly Ship Ship;
        /// <summary>The warhead that burst (damage rules); null = a plain warhead of <see cref="Size"/> explosion units.</summary>
        public readonly Damage.Rules.WarheadSettings Warhead;
        public Blast(Node world, Vector3 at, float size, Ship ship, Damage.Rules.WarheadSettings warhead)
        { World = world; At = at; Size = size; Ship = ship; Warhead = warhead; }
    }

    public static event Action<Blast> Occurred;

    public static void Report(Node world, Vector3 at, float size, Ship ship = null, Damage.Rules.WarheadSettings warhead = null)
    {
        if (size <= 0f) return;
        Occurred?.Invoke(new Blast(world, at, size, ship, warhead));
    }
}
