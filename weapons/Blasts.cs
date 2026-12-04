using System;
using Godot;
using NavalWargame.Ships;

namespace NavalWargame.Weapons;

/// <summary>
/// One place every detonation is announced, so things near it can react (crew thrown overboard or killed, later
/// anything else that cares about blast). Size is in the same units as <see cref="Explosion.Size"/>: 1 = heavy
/// anti-ship missile, ~0.3 = light missile, ~0.05 = a 57 mm shell. Ship is the ship that was hit (null for
/// a burst in the air or in the sea).
/// </summary>
public static class Blasts
{
    public readonly struct Blast
    {
        public readonly Node World;
        public readonly Vector3 At;
        public readonly float Size;
        public readonly Ship Ship;
        public Blast(Node world, Vector3 at, float size, Ship ship) { World = world; At = at; Size = size; Ship = ship; }
    }

    public static event Action<Blast> Occurred;

    public static void Report(Node world, Vector3 at, float size, Ship ship = null)
    {
        if (size <= 0f) return;
        Occurred?.Invoke(new Blast(world, at, size, ship));
    }
}
