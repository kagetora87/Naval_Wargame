using System.Collections.Generic;
using Godot;
using NavalWargame.Ships.Readiness;
using NavalWargame.Weapons.Damage.Rules;

namespace NavalWargame.Ships.Hulls;

/// <summary>
/// Puts a ship under the damage rules: added by <see cref="Ship"/> when its <see cref="Ship.HullClassPath"/> names a
/// hull class. Turns world-space bursts and strikes into section hits, runs the <see cref="HullState"/> each frame,
/// and shows the result on the ship: it settles and trims as it floods, slows as propulsion is lost, goes under when
/// it founders, and radars that are knocked out stop turning.
/// </summary>
public partial class ShipDamage : Node
{
    public Ship Ship;
    public HullClassSettings Hull;
    public HullState State { get; private set; }
    /// <summary>Print every hit, knock-out, fire and flooding event (on by default: the log is the test record).</summary>
    public bool Log = true;
    private readonly List<(int SectionIdx, float Delay)> _pendingFireVisuals = new();
    private readonly RandomNumberGenerator _fxRng = new();

    public override void _Ready()
    {
        _fxRng.Randomize();
        State = new HullState(Hull, DamageRules.Load());
        string n = Ship.Name;
        State.SystemChanged += (sys, up) =>
        {
            if (Log) GD.Print($"damage {n}: {sys} {(up ? "back up" : "knocked out")}");
            Ship.Rig?.SetSystemUp(sys, up);
        };
        State.SectionDestroyed += s => { if (Log) GD.Print($"damage {n}: {s.S.DisplayName} destroyed"); };
        State.FireStarted += s =>
        {
            if (Log) GD.Print($"damage {n}: fire in {s.S.DisplayName}");
            _pendingFireVisuals.Add((s.Index, 0.35f));
        };
        State.FireOut += s => { if (Log) GD.Print($"damage {n}: fire out in {s.S.DisplayName}"); };
        State.MagazineCookOff += s =>
        {
            if (Log) GD.Print($"damage {n}: MAGAZINE COOK-OFF in {s.S.DisplayName}!");
            Vector3 at = SectionWorldCenter(s);
            Node fxParent = Ship.GetParent() ?? Ship;
            if (GodotObject.IsInstanceValid(fxParent))
                Weapons.Explosion.Visual(fxParent, at, Vector3.Up, Ship, Weapons.ShipBlastTier.Massive, secondary: true);
            // Destroy embarked VLS & magazine cells
            foreach (Node ch in Ship.GetChildren())
            {
                if (ch is Weapons.Sm6.Sm6VlsLauncher vls)
                    vls.DestroyAllCells();
                else if (ch is Weapons.Ballistic.BallisticVlsLauncher bvls)
                    bvls.DestroyAllCells();
                else if (ch is Weapons.NsmLauncher nsm && nsm.IsVls && nsm.ReadyCount > 0)
                    nsm.ExpendCells(nsm.ReadyCount);
            }
        };
        State.Foundered += () => { if (Log) GD.Print($"damage {n}: foundering ({State.Water:0} t of water)"); };
        State.WentUnder += () => { if (Log) GD.Print($"damage {n}: sunk at t={State.Time:0} s"); };
        State.Damaged += (s, d) => { if (Log && d >= 1f) GD.Print($"damage {n}: {s.S.DisplayName} -{d:0} HP ({Mathf.Max(s.Hp - d, 0):0}/{s.MaxHp:0})"); };
        DamageSystem.Register(this);
    }

    public override void _ExitTree() => DamageSystem.Unregister(this);

    public override void _Process(double delta)
    {
        if (!DamageRules.Load().Enabled || State == null) return;
        var pesto = PestoRules.Load();
        bool pestoOn = pesto.Enabled && Ship.Readiness != null;
        // Always apply PESTO DC efficiency whenever the ship has readiness data (MOB-D, locker staffing & DC consumables)
        State.DcEfficiencyMultiplier = Ship.Readiness != null ? Ship.Readiness.EffectiveDcEfficiencyFactor : 1f;
        State.Services.ChilledWaterCapFactor = pestoOn ? Ship.Readiness.CasrepChilledWaterCap : 1f;
        State.Step((float)delta);
        StepPendingFireVisuals((float)delta);
        Ship.DamageSettle = State.Settle(Ship.Draft);
        Ship.DamageTrimDeg = State.TrimDeg;
        Ship.SpeedFactor = State.SpeedFactor;
        var fh = FightHurtRules.Load();
        if (fh.Enabled)
        {
            Ship.RadarPowerFactor = State.Services.RadarPowerFactor;
            Ship.VlsCadenceFactor = State.Services.VlsCadenceFactor;
            Ship.AecmPowerAvailable = State.Services.AecmAvailable;
            Ship.ListDeg = State.Services.ListDeg;
            Ship.FlightDeckLockedByList = State.Services.FlightDeckLockedByList;
            Ship.GunListSpreadFactor = State.Services.GunSpreadListFactor;
            Ship.CookOffRisk01 = State.Services.CookOffRisk01;
        }
        else
        {
            Ship.RadarPowerFactor = 1f;
            Ship.VlsCadenceFactor = 1f;
            Ship.AecmPowerAvailable = true;
            Ship.ListDeg = 0f;
            Ship.FlightDeckLockedByList = false;
            Ship.GunListSpreadFactor = 1f;
            Ship.CookOffRisk01 = 0f;
        }

        // Universal system-destruction effects (active regardless of Fight-Hurt toggle)
        if (!ShipSystemEffects.IsGeneratorsUp(Ship))
        {
            Ship.RadarPowerFactor = Mathf.Min(Ship.RadarPowerFactor, 0.50f);
            Ship.VlsCadenceFactor = Mathf.Min(Ship.VlsCadenceFactor, 0.50f);
            Ship.AecmPowerAvailable = false;
        }
        if (!ShipSystemEffects.IsFlightDeckUp(Ship))
            Ship.FlightDeckLockedByList = true;
        Ship.GunListSpreadFactor *= ShipSystemEffects.GunAimPenaltyFactor(Ship);
        if (pestoOn)
        {
            var r = Ship.Readiness;
            Ship.RadarPowerFactor = Mathf.Min(Ship.RadarPowerFactor, r.CasrepRadarPowerCap);
            Ship.VlsCadenceFactor = Mathf.Clamp(Ship.VlsCadenceFactor * r.AwCadenceFactor * r.CasrepVlsCadenceMult, 0.25f, 1.10f);
            Ship.SpeedFactor = Mathf.Min(Ship.SpeedFactor, r.CasrepSpeedCap);
            Ship.GunListSpreadFactor *= r.SuwGunSpreadFactor;
            if (r.CasrepFlightDeckLocked) Ship.FlightDeckLockedByList = true;
        }
        if (State.Sunk && !Ship.Sunk)
        {
            Ship.Sunk = true;
            Ship.SpawnLifeRaftsIfNeeded();
            Ship.Visible = false;
        }
    }

    // ---- geometry: the hull as a box per section ---------------------------------------------------------------

    private Vector3 Local(Vector3 world) => Ship.GlobalTransform.AffineInverse() * world;

    /// <summary>Share of the hull length at a world point (0 = stem, 1 = stern).</summary>
    public float Along(Vector3 world) => (Local(world).Z + Ship.Length * 0.5f) / Mathf.Max(Ship.Length, 0.1f);

    /// <summary>World-space center of hull section <paramref name="s"/> above the waterline.</summary>
    public Vector3 SectionWorldCenter(HullState.Section s)
    {
        float midAlong = (s.S.From + s.S.To) * 0.5f;
        float z = -Ship.Length * 0.5f + midAlong * Ship.Length;
        float y = Mathf.Clamp(Hull.HullHeight * 0.42f, 3.5f, 11f);
        return Ship.GlobalTransform * new Vector3(0f, y, z);
    }

    private void StepPendingFireVisuals(float dt)
    {
        if (_pendingFireVisuals.Count == 0 || Ship == null || Ship.Sunk) return;
        for (int i = _pendingFireVisuals.Count - 1; i >= 0; i--)
        {
            var item = _pendingFireVisuals[i];
            float rem = item.Delay - dt;
            if (rem > 0f)
            {
                _pendingFireVisuals[i] = (item.SectionIdx, rem);
                continue;
            }
            _pendingFireVisuals.RemoveAt(i);
            if (item.SectionIdx < 0 || item.SectionIdx >= State.Sections.Count) continue;
            var sec = State.Sections[item.SectionIdx];
            if (sec.Fire <= 0.01f || Weapons.ShipFire.HasActiveFireInSection(Ship, sec.Index)) continue;
            SpawnSectionSpreadVisual(sec);
        }
    }

    private void SpawnSectionSpreadVisual(HullState.Section sec)
    {
        if (Ship == null || !GodotObject.IsInstanceValid(Ship) || Ship.Sunk) return;
        float frac = Mathf.Lerp(sec.S.From, sec.S.To, _fxRng.RandfRange(0.25f, 0.75f));
        float z = -Ship.Length * 0.5f + frac * Ship.Length;
        float sideSign = _fxRng.Randf() < 0.5f ? -1f : 1f;
        float yProbe = Mathf.Clamp(Hull.HullHeight * _fxRng.RandfRange(0.25f, 0.55f), 2.5f, 10f);
        Vector3 sideStart = Ship.GlobalTransform * new Vector3(sideSign * (Ship.Beam * 0.5f + 12f), yProbe, z);
        Vector3 sideTarget = Ship.GlobalTransform * new Vector3(0f, yProbe, z);
        Vector3 sideDir = (sideTarget - sideStart).Normalized();

        var hit = Weapons.Damage.HullProbe.Ray(Ship, sideStart, sideDir, Ship.Beam + 16f);
        if (!hit.Ok || hit.Point.Y < 0.8f)
        {
            Vector3 topStart = Ship.GlobalTransform * new Vector3(_fxRng.RandfRange(-Ship.Beam * 0.2f, Ship.Beam * 0.2f), Hull.HullHeight + 18f, z);
            hit = Weapons.Damage.HullProbe.Ray(Ship, topStart, Vector3.Down, Hull.HullHeight + 24f);
        }

        if (hit.Ok && hit.Point.Y >= 0.8f && hit.Mesh != null && GodotObject.IsInstanceValid(hit.Mesh))
        {
            var spec = new Weapons.Damage.HoleSpec
            {
                Name = "spread", DiameterMin = 1.6f, DiameterMax = 2.6f, AspectMin = 1f, AspectMax = 1.35f,
                PetalsMin = 4, PetalsMax = 5, PetalLenMin = 0.25f, PetalLenMax = 0.45f,
                InwardMin = 1f, InwardMax = 1f, RadialC = 4.2f, StreakMin = 6f, StreakMax = 9f,
                Smoke = 0.65f, Fire = 0.65f, Vent = false, Cavity = "Light", FireDuration = 600f,
            };
            var patch = new Weapons.Damage.ImpactHole
            {
                Ship = Ship, Spec = spec, Metal = Ship.Metal, FlightDir = Ship.Forward,
                FirePatch = true, StartDelay = 6f, FireScale = 0.65f,
                Seed = (uint)_fxRng.Randi(), Name = $"SpreadFire_S{sec.Index}",
            };
            Vector3 nn = hit.Normal.Normalized();
            Vector3 x = Vector3.Up.Cross(nn);
            if (x.LengthSquared() < 0.01f) x = Ship.Forward.Cross(nn);
            x = x.Normalized();
            hit.Mesh.AddChild(patch);
            patch.GlobalTransform = new Transform3D(new Basis(x, nn.Cross(x).Normalized(), nn), hit.Point);
            patch.BuildDeferred();
            Ship.AddChild(new Weapons.Damage.FireSpread
            {
                Ship = Ship, Origin = patch, Patches = 3, Name = $"FireSpread_S{sec.Index}",
            });
        }
        else
        {
            // Placeholder hull fallback: attach a ShipFire directly at the section center
            var fire = new Weapons.ShipFire
            {
                Ship = Ship, HullSectionIndex = sec.Index, Strength = 0.7f, Duration = 600f,
                Name = $"SectionFire_S{sec.Index}",
            };
            Ship.AddChild(fire);
            fire.GlobalPosition = SectionWorldCenter(sec);
        }
    }

    /// <summary>Distance (m) from a world point to a section's box (0 inside it).</summary>
    public float DistanceTo(int section, Vector3 world)
    {
        var s = State.Sections[section].S;
        Vector3 l = Local(world);
        float L = Ship.Length, hb = Ship.Beam * 0.5f;
        float settle = Ship.DamageSettle;
        Vector3 min = new(-hb, -Ship.Draft - settle, -L * 0.5f + s.From * L);
        Vector3 max = new(hb, Hull.HullHeight - settle, -L * 0.5f + s.To * L);
        Vector3 c = l.Clamp(min, max);
        return (l - c).Length();
    }

    private bool LowEnough(Vector3 world) => Local(world).Y < DamageRules.Load().BreachHeight;

    /// <summary>Rough reach check before the per-section work.</summary>
    public bool InReach(Vector3 world, float radius) =>
        (world - Ship.GlobalPosition).Length() < Ship.Length * 0.5f + Ship.Beam + Hull.HullHeight + radius;

    public void Explosion(Vector3 at, WarheadSettings w, bool direct)
    {
        if (State.Foundering) return;
        int inside = direct ? State.SectionAt(Along(at)) : -1;
        if (Log) GD.Print($"damage {Ship.Name}: {w.DisplayName} {(direct ? $"hit in {State.Sections[inside].S.DisplayName}" : "burst nearby")}");
        State.Explosion(w, i => DistanceTo(i, at), inside, LowEnough(at));
    }

    public void Kinetic(Vector3 at, WarheadSettings w)
    {
        if (State.Foundering) return;
        State.Kinetic(State.SectionAt(Along(at)), w, LowEnough(at));
    }
}
