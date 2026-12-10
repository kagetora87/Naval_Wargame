using System.Collections.Generic;
using Godot;
using NavalWargame.Ships;

namespace NavalWargame.Weapons.Damage;

/// <summary>
/// Fire spreading from a hit (spec section 8): it spreads inside the ship and breaks out through the skin. The vent
/// breach catches first (I+20 s), then patches at I+45/80/130/200 s, 3 m per minute from the hole, at most 8 R away,
/// biased up (60 %), aft/downwind (25 %) and forward (15 %), never below the waterline. Each patch blisters for 15 s
/// before flames show (the player sees where the fire is going); aluminium patches then slump open.
/// </summary>
public partial class FireSpread : Node
{
    public Ship Ship;
    public ImpactHole Origin;
    public ImpactHole Vent;
    public int Patches = 4;
    public float Rate = 0.05f;           // m/s along the hull
    private float _t;
    private readonly List<float> _times = new();
    private RandomNumberGenerator _rng;

    public override void _Ready()
    {
        _rng = new RandomNumberGenerator { Seed = Origin.Seed * 31u + 7u };
        float[] all = { 45f, 80f, 130f, 200f, 260f };
        for (int i = 0; i < Mathf.Min(Patches, all.Length); i++) _times.Add(all[i] - 15f);   // patch lead-in starts 15 s before flames
        if (Vent != null) _times.Insert(0, 20f);
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        if (Ship == null || !GodotObject.IsInstanceValid(Ship) || Ship.Sunk || !GodotObject.IsInstanceValid(Origin))
        {
            QueueFree();
            return;
        }

        // Tie visual fire patch spreading directly to HullState DC suppression
        var st = Ship.Damage?.State;
        float speedScale = 1f;
        if (st != null && Ships.Hulls.DamageSystem.Governs(Ship))
        {
            int secIdx = st.SectionAt(Ship.Damage.Along(Origin.GlobalPosition));
            if (secIdx >= 0 && secIdx < st.Sections.Count)
            {
                float secFire = st.Sections[secIdx].Fire;
                if (secFire <= 0.001f)
                {
                    if (_t > 2f) { QueueFree(); return; }
                    return;
                }
                // DC is containing the fire (< 0.30) -> halt new breakout patches
                if (secFire < 0.30f) return;
                // Uncontained raging fire spreads faster and can push extra blistering patches
                speedScale = Mathf.Lerp(0.55f, 1.55f, (secFire - 0.30f) / 0.70f);
                if (_times.Count == 0 && secFire >= 0.72f && _extraPatches < 3)
                {
                    _extraPatches++;
                    _times.Add(_t + _rng.RandfRange(65f, 110f));
                }
            }
        }
        else if (Origin.Fire == null || !GodotObject.IsInstanceValid(Origin.Fire) || !Origin.Fire.Burning)
        {
            if (_t > 5f) { QueueFree(); return; }
        }

        _t += dt * speedScale;
        while (_times.Count > 0 && _t >= _times[0])
        {
            _times.RemoveAt(0);
            if (Vent != null && GodotObject.IsInstanceValid(Vent) && Vent.Fire == null)
            {
                Vent.Ignite(0.35f * Origin.Spec.Fire, Origin.Spec.FireDuration - _t);
                continue;
            }
            SpawnPatch();
        }
        if (_times.Count == 0 && (st == null || !Ships.Hulls.DamageSystem.Governs(Ship))) QueueFree();
    }

    private int _extraPatches;

    private void SpawnPatch()
    {
        float R = Origin.R;
        float dist = Mathf.Clamp(Rate * (_t + 15f) + R * 1.5f, R * 2f, R * 8f) * _rng.RandfRange(0.7f, 1f);
        float roll = _rng.Randf();
        Vector3 aft = -Ship.Forward;
        Basis hb = Origin.GlobalBasis;
        Vector3 dir = roll < 0.6f ? (Vector3.Up + aft * _rng.RandfRange(-0.4f, 0.6f)) : roll < 0.85f ? aft : -aft;
        // in the hole's tangent plane
        Vector3 n = hb.Z;
        dir = (dir - n * dir.Dot(n)).Normalized();
        if (dir.LengthSquared() < 0.1f) dir = hb.Y;
        Vector3 guess = Origin.GlobalPosition + dir * dist;
        var hit = HullProbe.Ray(Ship, guess + n * 4f, -n, 10f);
        if (!hit.Ok)
            hit = HullProbe.Ray(Ship, guess + Vector3.Up * 12f, Vector3.Down, 20f);     // over the deck edge: onto the deck or superstructure
        if (!hit.Ok || hit.Point.Y < 0.8f) return;
        var spec = new HoleSpec
        {
            Name = "patch", DiameterMin = 0.3f * 2f * R, DiameterMax = 0.6f * 2f * R, AspectMin = 1f, AspectMax = 1.3f, PetalsMin = 4, PetalsMax = 5,
            PetalLenMin = 0.25f, PetalLenMax = 0.45f, InwardMin = 1f, InwardMax = 1f, RadialC = 3.8f, StreakMin = 5f, StreakMax = 8f,
            Smoke = 0.3f, Fire = 0.3f, Vent = false, Cavity = "Light", FireDuration = Mathf.Max(40f, Origin.Spec.FireDuration - _t - 15f),
        };
        var p = new ImpactHole
        {
            Ship = Ship, Spec = spec, Metal = Origin.Metal, FlightDir = Ship.Forward, FirePatch = true, StartDelay = 15f,
            FireScale = 0.25f * Origin.Spec.Fire, Seed = (uint)_rng.Randi(), Name = "HolePatch",
        };
        Vector3 nn = hit.Normal;
        Vector3 x = Vector3.Up.Cross(nn);
        if (x.LengthSquared() < 0.01f) x = Ship.Forward.Cross(nn);
        x = x.Normalized();
        hit.Mesh.AddChild(p);
        p.GlobalTransform = new Transform3D(new Basis(x, nn.Cross(x).Normalized(), nn), hit.Point);
        p.BuildDeferred();
        GD.Print($"Fire spread: patch at {hit.Point} t={_t:0}");
    }
}
