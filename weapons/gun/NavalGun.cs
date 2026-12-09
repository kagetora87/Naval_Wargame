using System;
using System.Collections.Generic;
using Godot;
using NavalWargame.Ships;
using NavalWargame.Ships.Hulls;
using NavalWargame.Weapons.Damage;
using NavalWargame.Weapons.Parts;

namespace NavalWargame.Weapons.Gun;

/// <summary>
/// A deck gun on a ship's mount (first use: the 57 mm gun in the LCS 2's Mk110 mount;
/// spec docs/specs/gun_57mm_design_spec.md). Works on any model with `X_Train` / `X_Elev` mount nodes and an
/// `X_Muzzle` empty at the barrel tip.
///   order    <see cref="Engage"/> queues <see cref="NavalGunSettings.RoundsPerBurst"/> rounds at a target
///   aim      ballistic firing solution (drag, gravity, lead on the target's motion relative to the ship); the
///            mount slews at the published rates and fires once the barrel is within AimTolerance
///   parts    the round, the mount and the magazine are shared part files picked in the settings
///   fire     one round every 60/RateOfFire s: muzzle flash, faint smoke, the round with the mount's spread and aim
///            error, widened by the sea state (environment rules). Spread, range and target size decide hits.
///   flight   simulated shells (no drawn body: the 3P round has no tracer) with a heat-shimmer trail
///   fuze     small boats: proximity burst ProximityDistance short of the hull or when passing beside it;
///            ships: impact on the plating (small hole, no fire)
/// Results: <see cref="Fired"/>, <see cref="Hit"/> (fragments reached a boat, or a round struck a ship) and
/// <see cref="Missed"/>. Tuning lives in <see cref="NavalGunSettings"/> (inspector).
/// </summary>
public partial class NavalGun : Node
{
    public Ship Ship;
    public Node World;
    public string Mount = "Mk110";
    public NavalGunSettings Settings;

    /// <summary>shell, target</summary>
    public event Action<Shell, Ship> Fired;
    /// <summary>shell, target, point, damage (ships: share of a light-missile hit; boats: share of a kill, or 0
    /// when the boat is under the damage rules, which then keep the score)</summary>
    public event Action<Shell, Ship, Vector3, float> Hit;
    /// <summary>shell, target, point</summary>
    public event Action<Shell, Ship, Vector3> Missed;
    /// <summary>A small boat took its last needed burst, or (under the damage rules) the target is foundering.</summary>
    public event Action<Ship> BoatDisabled;

    public sealed class Shell
    {
        public Vector3 Pos, Vel;
        public float T;
        public Ship Target;
        public FuzeMode Fuze;
        public bool Done;
        public ShimmerTrail Trail;
        public float Closest = float.MaxValue;
        /// <summary>Burst/impact point once done.</summary>
        public Vector3 End;
        public bool Scored;
    }

    public readonly List<Shell> Shells = new();
    public static bool Debug = System.Environment.GetEnvironmentVariable("GUN_DEBUG") == "1";
    public int Rounds => _mag?.Rounds ?? 0;
    public Magazine Magazine => _mag;
    public int Queued => _queue;
    public Ship Target { get; private set; }
    public bool Reloading => _mag?.Reloading ?? false;
    private ProjectileSettings Round => Settings.Projectile;
    private MountSettings MountPart => Settings.MountPart;

    private ModelRig.Mount _mount;
    private Node3D _muzzle;
    private Vector3 _barrelLocal = Vector3.Forward;      // barrel axis in the Elev node's frame
    private int _queue;
    private float _sinceShot = 999f, _idle;
    private Magazine _mag;
    private readonly HashSet<Ship> _finished = new();
    private readonly RandomNumberGenerator _rng = new();
    private readonly Dictionary<Ship, (int bursts, int holes)> _boatDamage = new();
    private Vector3 _solution;      // world direction of the current firing solution
    private bool _haveSolution;

    public override void _Ready()
    {
        Settings ??= NavalGunSettings.Load();
        _rng.Randomize();
        _mag = new Magazine(Settings.MagazinePart);
        Node model = Ship.Rig.Model;
        Ship.Rig.Mounts.TryGetValue(Mount, out _mount);
        _muzzle = model.FindChild($"{Mount}_Muzzle", true, false) as Node3D;
        if (_mount != null)
        {
            var l = _mount.L;
            var mp = MountPart;
            bool own = !mp.LimitsFromModel;      // arcs from the mount file instead of the ship model's rig
            _mount.L = new ModelRig.MountLimits
            {
                TrainMin = own ? mp.TrainMin : l.TrainMin, TrainMax = own ? mp.TrainMax : l.TrainMax,
                ElevMin = own ? mp.ElevMin : l.ElevMin, ElevMax = own ? mp.ElevMax : l.ElevMax, StowYaw = l.StowYaw,
                TrainSpeed = mp.TrainSpeed, ElevSpeed = mp.ElevSpeed,
            };
            if (_mount.Elev != null && _muzzle != null)
            {
                // barrel axis: from the elevation pivot's line to the muzzle, in the Elev frame (the pivot sits on
                // the trunnion axis, so only the part across X matters)
                Vector3 m = _mount.Elev.GlobalTransform.AffineInverse() * _muzzle.GlobalPosition;
                _barrelLocal = new Vector3(0f, m.Y, m.Z).Normalized();
                if (Mathf.Abs(m.Z) > Mathf.Abs(m.Y) * 3f) _barrelLocal = new Vector3(0, 0, Mathf.Sign(m.Z));
            }
        }
        GD.Print($"NavalGun {Settings.DisplayName} on {Ship.Name}: mount {(_mount?.Train != null ? "found" : "MISSING")}, muzzle {(_muzzle != null ? "found" : "MISSING")}, barrel axis {_barrelLocal}");
    }

    // ---------------------------------------------------------------- orders
    public bool InRange(Ship target)
    {
        float d = (target.GlobalPosition - Ship.GlobalPosition).Length();
        return d >= Settings.MinRange && d <= Settings.MaxRange;
    }

    /// <summary>One fire order: a burst of RoundsPerBurst at the target (added to rounds still queued at it).</summary>
    public bool Engage(Ship target, int rounds = 0)
    {
        if (target == null || _mount?.Train == null) return false;
        if (!Ships.Hulls.DamageSystem.IsUp(Ship, Mount)) return false;
        if (!InRange(target))
        {
            GD.Print($"{Settings.DisplayName}: target out of range ({(target.GlobalPosition - Ship.GlobalPosition).Length():0} m)");
            return false;
        }
        if (target != Target) _queue = 0;
        Target = target;
        _queue += rounds > 0 ? rounds : Settings.RoundsPerBurst;
        return true;
    }

    public void CeaseFire() => _queue = 0;

    public bool IsSmallBoat(Ship s) => s != null && s.Length < Settings.SmallBoatLength;

    // ---------------------------------------------------------------- ballistics
    private Vector3 MuzzlePos => _muzzle != null ? _muzzle.GlobalPosition : Ship.GlobalPosition + Vector3.Up * 10f;

    /// <summary>Height (relative to the muzzle) and time at a horizontal distance, for a shot at elevation el.</summary>
    public (float h, float t) Trajectory(float el, float dist) { var r = Round.Trajectory(el, dist); return (r.h, r.t); }

    /// <summary>Elevation (rad) that puts the round dy above the muzzle at horizontal distance dist (low arc), and its time of flight.</summary>
    public (float el, float t) Solve(float dist, float dy) => Round.Solve(dist, dy);

    /// <summary>Where to aim on a target: just over a small boat, so the proximity burst stands clear above the water
    /// and its cone covers the boat; mid-hull on a ship.</summary>
    private Vector3 AimPoint(Ship t) => t.GlobalPosition + Vector3.Up * (IsSmallBoat(t) ? 3.2f : 4f);

    /// <summary>Firing direction (world) at the target, with lead for its motion relative to the ship.</summary>
    public Vector3 FiringSolution(Ship t, out float tof)
    {
        Vector3 from = MuzzlePos;
        Vector3 rel = t.Forward * t.Speed - Ship.Forward * Ship.Speed;
        Vector3 p = AimPoint(t);
        tof = 0f;
        float el = 0f;
        for (int i = 0; i < 4; i++)
        {
            Vector3 q = p + rel * tof;
            Vector3 d = q - from;
            float dist = new Vector2(d.X, d.Z).Length();
            (el, tof) = Solve(dist, d.Y);
        }
        Vector3 aim = p + rel * tof - from;
        Vector3 flat = (aim with { Y = 0 }).Normalized();
        return (flat * Mathf.Cos(el) + Vector3.Up * Mathf.Sin(el)).Normalized();
    }

    // ---------------------------------------------------------------- mount
    private Vector3 BarrelDir => _mount?.Elev != null ? (_mount.Elev.GlobalBasis * _barrelLocal).Normalized() : _solution;

    private void AimAlong(Vector3 dir)
    {
        Node3D frame = _mount.Train.GetParent<Node3D>();
        Vector3 d = (frame.GlobalBasis.Orthonormalized().Inverse() * dir).Normalized();
        float yaw = Mathf.RadToDeg(Mathf.Atan2(d.X, -d.Z));
        float trainDeg = Mathf.Wrap(yaw - _mount.L.StowYaw, -180f, 180f);
        float elevDeg = Mathf.RadToDeg(Mathf.Asin(Mathf.Clamp(d.Y, -1f, 1f)));
        Ship.Rig.SetMount(Mount, Mathf.PosMod(trainDeg / 360f, 1f), elevDeg / _mount.L.ElevMax);
    }

    /// <summary>Can the mount bear on a world direction (train arcs and elevation limits)?</summary>
    public bool CanBear(Vector3 dir)
    {
        if (_mount?.Train == null) return false;
        Node3D frame = _mount.Train.GetParent<Node3D>();
        Vector3 d = (frame.GlobalBasis.Orthonormalized().Inverse() * dir).Normalized();
        float trainDeg = Mathf.Wrap(Mathf.RadToDeg(Mathf.Atan2(d.X, -d.Z)) - _mount.L.StowYaw, -180f, 180f);
        float elevDeg = Mathf.RadToDeg(Mathf.Asin(Mathf.Clamp(d.Y, -1f, 1f)));
        return trainDeg >= _mount.L.TrainMin && trainDeg <= _mount.L.TrainMax && elevDeg >= _mount.L.ElevMin && elevDeg <= _mount.L.ElevMax;
    }

    // ---------------------------------------------------------------- loop
    public override void _Process(double delta)
    {
        float dt = (float)delta;
        UpdateShells(dt);
        if (_mount?.Train == null) return;
        if (!Ships.Hulls.ShipSystemEffects.IsWeaponSystemUp(Ship, Mount) || !Ships.Hulls.ShipSystemEffects.IsWeaponSystemUp(Ship, Name)) return;
        _sinceShot += dt;
        if (_mag.Tick(dt)) GD.Print($"{Settings.DisplayName}: reloaded ({Rounds})");
        if (Target != null && (!IsInstanceValid(Target) || Target.Sunk || !InRange(Target))) { Target = null; _queue = 0; }
        if (Target != null && DamageSystem.Finished(Target)) { NoteFinished(Target); Target = null; _queue = 0; }
        if (_queue > 0 && !Ships.Hulls.DamageSystem.IsUp(Ship, Mount)) { GD.Print($"{Settings.DisplayName}: {Mount} is knocked out"); _queue = 0; }
        if (Target == null || _queue <= 0)
        {
            _haveSolution = false;
            _idle += dt;
            if (_idle > MountPart.StowAfter) Ship.Rig.SetMount(Mount, 0f, 0f);
            return;
        }
        _idle = 0f;
        _solution = FiringSolution(Target, out _);
        _haveSolution = CanBear(_solution);
        if (!_haveSolution) return;
        AimAlong(_solution);
        float interval = 60f / Mathf.Max(MountPart.RateOfFire, 1f);
        float err = Mathf.RadToDeg(BarrelDir.AngleTo(_solution));
        if (!_mag.Reloading && !_mag.Empty && _sinceShot >= interval && err < MountPart.AimTolerance)
        {
            bool burstStart = _sinceShot >= interval * 2f;
            _sinceShot = burstStart ? 0f : _sinceShot - interval;
            FireRound(burstStart);
        }
    }

    private float Gauss() => Mathf.Sqrt(-2f * Mathf.Log(Mathf.Max(_rng.Randf(), 1e-6f))) * Mathf.Cos(Mathf.Tau * _rng.Randf());

    private void FireRound(bool burstStart)
    {
        Vector3 at = MuzzlePos;
        Vector3 dir = _solution;
        // spread and aim error (wider in a rough sea or heavy damage list): independent normal errors across the line of fire
        float sigma = HitRules.SpreadNow(MountPart) * (Ship?.GunListSpreadFactor ?? 1f) * 0.001f;
        Vector3 right = dir.Cross(Vector3.Up).Normalized(), up = right.Cross(dir).Normalized();
        dir = (dir + right * Gauss() * sigma + up * Gauss() * sigma).Normalized();
        Vector3 shipVel = Ship.Forward * Ship.Speed;
        var s = new Shell
        {
            Pos = at, Vel = dir * Round.MuzzleVelocity + shipVel, Target = Target,
            Fuze = IsSmallBoat(Target) ? Settings.BoatFuze : Settings.ShipFuze,
        };
        if (ShimmerPost.Enabled)
        {
            s.Trail = new ShimmerTrail
            {
                Life = Settings.ShimmerLife, WidthHead = Settings.ShimmerWidthHead, WidthTail = Settings.ShimmerWidthTail,
                MinPixels = Settings.ShimmerMinPixels, FadeDistance = Settings.ShimmerFadeDistance,
            };
            ShimmerPost.Attach(World, s.Trail, Settings.ShimmerPixels);
            s.Trail.Add(at + dir * 0.3f);
        }
        Shells.Add(s);
        GunFx.Muzzle(World, at, BarrelDir, shipVel, Settings, burstStart);
        _queue--;
        if (_mag.Take()) GD.Print($"{Settings.DisplayName}: ready rounds empty, reloading {_mag.S.ReloadTime:0} s");
        else if (_mag.OutOfAmmo) { _queue = 0; GD.Print($"{Settings.DisplayName}: out of ammunition"); }
        if (Debug) { FiringSolution(Target, out float tof); GD.Print($"gun-debug fire muzzle {at} sol {_solution} barrel {BarrelDir} tgt {Target.GlobalPosition} tof {tof:0.00} shipV {shipVel}"); }
        Fired?.Invoke(s, Target);
    }

    private void UpdateShells(float dt)
    {
        for (int i = Shells.Count - 1; i >= 0; i--)
        {
            var s = Shells[i];
            if (!s.Done) Step(s, dt);
            if (s.Done) { s.Trail?.Stop(); Shells.RemoveAt(i); }
            else s.Trail?.Add(s.Pos);
        }
    }

    private void Step(Shell s, float dt)
    {
        var round = Round;
        float k = round.DragK;
        int n = Mathf.Max(1, Mathf.CeilToInt(dt * 120f));
        float h = dt / n;
        Ship t = s.Target != null && IsInstanceValid(s.Target) ? s.Target : null;
        for (int i = 0; i < n && !s.Done; i++)
        {
            Vector3 p0 = s.Pos;
            round.Step(ref s.Pos, ref s.Vel, h, k);
            s.T += h;
            Vector3 seg = s.Pos - p0;
            float segLen = seg.Length();
            Vector3 dir = seg / Mathf.Max(segLen, 1e-4f);

            if (t != null && (t.GlobalPosition - s.Pos).Length() < t.Length * 0.5f + 60f)
            {
                if (s.Fuze == FuzeMode.Proximity)
                {
                    float sd = Settings.ProximityDistance;
                    var hit = HullProbe.Ray(t, p0, dir, segLen + sd);
                    if (hit.Ok)
                    {
                        float back = Mathf.Max((hit.Point - p0).Length() - sd, 0f);
                        Burst(s, t, p0 + dir * back, dir);
                        return;
                    }
                    // passing beside or over: the fuze sees the boat once its closest approach will be within sd,
                    // and bursts sd short of the hull (measured along the flight path)
                    Vector3 c = t.GlobalPosition + Vector3.Up * 0.8f;
                    float a1 = (c - s.Pos).Dot(dir);
                    float clear = ClearanceTo(t, s.Pos + dir * a1);
                    if (clear < sd)
                    {
                        Vector3 side = t.Forward.Cross(Vector3.Up);
                        float e = Mathf.Abs(t.Forward.Dot(dir)) * t.Length * 0.5f + Mathf.Abs(side.Dot(dir)) * t.Beam * 0.5f;
                        float lead = a1 - e - sd;       // metres still to fly at the end of this step
                        if (lead <= 0f)
                        {
                            Burst(s, t, s.Pos + dir * Mathf.Max(lead, -segLen), dir);
                            return;
                        }
                    }
                }
                else
                {
                    var hit = HullProbe.Ray(t, p0, dir, segLen);
                    if (hit.Ok) { ShipHit(s, t, hit, dir); return; }
                }
            }
            if (s.Pos.Y <= 0f)
            {
                float f = p0.Y / Mathf.Max(p0.Y - s.Pos.Y, 1e-4f);
                Vector3 at = p0 + seg * f;
                s.Done = true; s.End = at;
                GunFx.SeaSplash(World, at, SplashTier.Small, seg);
                Blasts.Report(World, at, Settings.BlastSize * 0.6f, null, Settings.Warhead);
                if (Debug && t != null) GD.Print($"gun-debug splash t={s.T:0.00} at {at} boat now {t.GlobalPosition} off {(at - t.GlobalPosition)}");
                Missed?.Invoke(s, t, at);
                return;
            }
            if (s.T > round.SelfDestructTime || (round.SpentSpeed > 0f && s.Vel.Length() < round.SpentSpeed))
            {
                s.Done = true; s.End = s.Pos;
                GunFx.Airburst(World, s.Pos, dir, Settings.FragmentConeAngle, Settings.FragmentReach);
                Blasts.Report(World, s.Pos, Settings.BlastSize, null, Settings.Warhead);
                Missed?.Invoke(s, t, s.Pos);
                return;
            }
        }
    }

    /// <summary>Rough distance from a point to a boat's hull: its centre line at deck height, minus the half beam.</summary>
    private static float ClearanceTo(Ship t, Vector3 p)
    {
        Vector3 c = t.GlobalPosition + Vector3.Up * 0.8f, f = t.Forward;
        float along = Mathf.Clamp((p - c).Dot(f), -t.Length * 0.5f, t.Length * 0.5f);
        return Mathf.Max((p - (c + f * along)).Length() - t.Beam * 0.5f, 0f);
    }

    // ---------------------------------------------------------------- results
    private void Burst(Shell s, Ship t, Vector3 at, Vector3 dir)
    {
        s.Done = true; s.End = at;
        GunFx.Airburst(World, at, dir, Settings.FragmentConeAngle, Settings.FragmentReach);
        Blasts.Report(World, at, Settings.BlastSize, null, Settings.Warhead);
        // do the fragments reach the boat? it must lie within the cone (allowing for its size) and the reach
        Vector3 to = t.GlobalPosition + Vector3.Up * 0.8f - at;
        float dist = Mathf.Max(to.Length() - t.Length * 0.25f, 0f);
        float halfSize = Mathf.RadToDeg(Mathf.Atan2(t.Length * 0.5f, Mathf.Max(to.Length(), 0.1f)));
        float off = Mathf.RadToDeg(dir.AngleTo(to.Normalized()));
        bool reached = dist <= Settings.FragmentReach && off <= Settings.FragmentConeAngle + halfSize;
        if (!reached) { Missed?.Invoke(s, t, at); return; }

        // under the damage rules the burst already went to the boat through Blasts.Report; the older burst
        // counter only decides boats that have no hull class
        bool rules = DamageSystem.Governs(t);
        _boatDamage.TryGetValue(t, out var dmg);
        if (!rules) dmg.bursts++;
        // a few of the fragments' holes: rays from the burst at random points of the boat's side and deck
        int holes = Mathf.Min(Settings.HolesPerBurst, Settings.MaxHolesPerBoat - dmg.holes);
        for (int i = 0; i < Settings.HolesPerBurst * 3 && holes > 0; i++)
        {
            Vector3 aimAt = t.GlobalPosition + t.Forward * _rng.RandfRange(-0.45f, 0.45f) * t.Length + Vector3.Up * _rng.RandfRange(0.1f, 1.6f)
                + t.Forward.Cross(Vector3.Up) * _rng.RandfRange(-0.5f, 0.5f) * t.Beam;
            Vector3 rd = (aimAt - at).Normalized();
            if (Mathf.RadToDeg(rd.AngleTo(dir)) > Settings.FragmentConeAngle + halfSize) continue;
            var hit = HullProbe.Ray(t, at, rd, Settings.FragmentReach + t.Length);
            if (!hit.Ok) continue;
            GunFx.FragmentStrike(World, hit.Point, hit.Normal);
            var spec = HoleSpec.Gun();
            spec.Name = "fragment"; spec.DiameterMin = 0.05f; spec.DiameterMax = 0.12f; spec.RadialC = 2f; spec.StreakMin = 0.5f; spec.StreakMax = 1.5f;
            HoleDamage.Apply(t, hit, rd, spec);
            holes--; dmg.holes++;
        }
        bool disabled = !rules && dmg.bursts == Settings.BurstsToDisableBoat;
        _boatDamage[t] = dmg;
        Hit?.Invoke(s, t, at, rules ? 0f : 1f / Mathf.Max(Settings.BurstsToDisableBoat, 1));
        if (rules && DamageSystem.Finished(t)) NoteFinished(t);
        if (disabled)
        {
            // dead in the water: a small fire takes hold in the hull
            var hit = HullProbe.Entry(t, t.GlobalPosition + Vector3.Up * 1f, (t.GlobalPosition - at) with { Y = 0 });
            if (hit.Ok)
            {
                var spec = HoleSpec.Gun();
                spec.Name = "boat fire"; spec.DiameterMin = 0.15f; spec.DiameterMax = 0.25f; spec.Fire = 0.15f; spec.Smoke = 0.25f; spec.FireDuration = 90f;
                HoleDamage.Apply(t, hit, (t.GlobalPosition - at).Normalized(), spec);
            }
            BoatDisabled?.Invoke(t);
        }
    }

    /// <summary>Under the damage rules: the target is foundering or sunk. Raised once per target as BoatDisabled.</summary>
    private void NoteFinished(Ship t)
    {
        if (!_finished.Add(t)) return;
        GD.Print($"{Settings.DisplayName}: {t.Name} is finished (damage rules)");
        BoatDisabled?.Invoke(t);
    }

    private void ShipHit(Shell s, Ship t, HullProbe.Hit hit, Vector3 dir)
    {
        s.Done = true; s.End = hit.Point;
        GunFx.ShipImpact(World, hit.Point, hit.Normal);
        Blasts.Report(World, hit.Point, Settings.BlastSize, t, Settings.Warhead);
        HoleDamage.Apply(t, hit, dir, HoleSpec.Gun());
        Hit?.Invoke(s, t, hit.Point, Settings.ShipDamagePerHit);
    }
}
