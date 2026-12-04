using System;
using System.Collections.Generic;
using Godot;
using NavalWargame.Crew;
using NavalWargame.Ships;
using NavalWargame.Weapons.Damage;

namespace NavalWargame.Weapons.Mg;

/// <summary>
/// A crew-served machine gun on a pedestal at a ship's deck edge (first use: one each side of the LCS 2 foredeck,
/// between the Hellfire cells and the 57 mm gun). The model (`assets/weapons/mg/mg.gltf`) has the nodes
/// MG -> MG_Train (about up) -> MG_Elev (about across) and the empty MG_Muzzle; it is placed under the ship's model
/// at <see cref="Mount"/> (ship-model space), facing forward, and trains on an arc about the outboard side.
///   manned   it only fires while its <see cref="Gunner"/> stands at the grips; a gunner thrown overboard or killed
///            leaves it silent
///   order    <see cref="Engage"/> queues a burst at a target (Settings.AutoEngage picks boats in range itself)
///   fire     rounds are simulated points with drag; every Nth is a drawn tracer
///   result   boats: sparks, the odd small hole, damage that adds up to disable (never fire); ships: sparks only
/// Tuning lives in <see cref="MachineGunSettings"/> (inspector).
/// </summary>
public partial class MachineGun : Node
{
    public const string ModelPath = "res://assets/weapons/mg/mg.gltf";

    public Ship Ship;
    public Node World;
    /// <summary>Mount position and facing in the ship model's space (forward = -Z).</summary>
    public Transform3D Mount = Transform3D.Identity;
    /// <summary>+1 starboard, -1 port: the train arc is centred on this side.</summary>
    public float Side = 1f;
    public MachineGunSettings Settings;
    public CrewFigure Gunner;
    /// <summary>Candidate targets for AutoEngage (set by the scene).</summary>
    public Func<IEnumerable<Ship>> Targets;

    public event Action<Ship, Vector3> Hit;
    public event Action<Ship> BoatDisabled;
    public event Action Fired;

    public Node3D Model { get; private set; }
    public Node3D Train { get; private set; }
    public Node3D Elev { get; private set; }
    public Node3D Muzzle { get; private set; }
    public Node3D GunnerSpot { get; private set; }
    public Ship Target { get; private set; }
    public int Rounds { get; private set; }
    public int Queued => _queue;
    public bool Reloading => _reloadLeft > 0f;
    public bool Manned => Gunner != null && IsInstanceValid(Gunner) && Gunner.AtStation;
    /// <summary>Current train (deg, + = clockwise from forward seen from above) and elevation (deg).</summary>
    public float TrainDeg { get; private set; }
    public float ElevDeg { get; private set; }

    private sealed class Round
    {
        public Vector3 Pos, Prev, Vel;
        public float T;
        public bool Tracer;
        public Ship Target;
    }

    private readonly List<Round> _rounds = new();
    private readonly RandomNumberGenerator _rng = new();
    private readonly Dictionary<Ship, (float dmg, int holes)> _boatDamage = new();
    private int _queue, _fireCount;
    private float _sinceShot = 99f, _idle, _reloadLeft, _pause, _autoLook;
    private MgTracers _tracers;

    public override void _Ready()
    {
        Settings ??= MachineGunSettings.Load();
        _rng.Randomize();
        Rounds = Settings.BoxRounds;
        if (GD.Load<PackedScene>(ModelPath) is PackedScene ps && Ship?.Rig?.Model != null)
        {
            Model = ps.Instantiate<Node3D>();
            Model.Name = $"MG_Mount_{(Side > 0 ? "S" : "P")}";
            Ship.Rig.Model.AddChild(Model);
            Model.Transform = Mount;
            Train = Model.FindChild("MG_Train", true, false) as Node3D;
            Elev = Model.FindChild("MG_Elev", true, false) as Node3D;
            Muzzle = Model.FindChild("MG_Muzzle", true, false) as Node3D;
            GunnerSpot = Model.FindChild("MG_Gunner", true, false) as Node3D;
            foreach (var mi in Model.FindChildren("*", "MeshInstance3D", true, false))
                if (mi is MeshInstance3D m) { m.VisibilityRangeEnd = 900f; if (m.Name.ToString().Contains("Belt")) m.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off; }
        }
        _tracers = new MgTracers { Name = "MgTracers" };
        World.AddChild(_tracers);
        // at rest: trained square outboard (RestTrain toward the gun's own side)
        TrainDeg = RestTrainDeg; ElevDeg = 0f;
        ApplyPose();
        GD.Print($"MachineGun {Settings.DisplayName} on {Ship?.Name} {(Side > 0 ? "starboard" : "port")}: model {(Model != null ? "ok" : "MISSING")}, train {(Train != null)}, elev {(Elev != null)}, muzzle {(Muzzle != null)}");
    }

    public override void _ExitTree() { if (IsInstanceValid(_tracers)) _tracers.QueueFree(); }

    // ---------------------------------------------------------------- orders
    public bool InRange(Ship t)
    {
        if (t == null || !IsInstanceValid(t) || Muzzle == null) return false;
        float d = (t.GlobalPosition - Muzzle.GlobalPosition).Length();
        return d >= Settings.MinRange && d <= Settings.MaxRange;
    }

    public bool Engage(Ship target, int rounds = 0)
    {
        if (target == null || Train == null) return false;
        if (!Ships.Hulls.DamageSystem.IsUp(Ship, Name)) return false;
        if (!InRange(target)) { GD.Print($"{Settings.DisplayName}: target out of range"); return false; }
        if (target != Target) _queue = 0;
        Target = target;
        _queue += rounds > 0 ? rounds : Settings.RoundsPerBurst;
        return true;
    }

    public void CeaseFire() => _queue = 0;

    public bool IsSmallBoat(Ship s) => s != null && s.Length < Settings.SmallBoatLength;

    // ---------------------------------------------------------------- aiming
    /// <summary>Train / elevation (deg) that points the barrel along a world direction, in the mount's frame.</summary>
    private (float train, float elev) Angles(Vector3 dir)
    {
        Vector3 d = (Model.GlobalBasis.Orthonormalized().Inverse() * dir).Normalized();
        float train = Mathf.RadToDeg(Mathf.Atan2(d.X, -d.Z));
        float elev = Mathf.RadToDeg(Mathf.Asin(Mathf.Clamp(d.Y, -1f, 1f)));
        return (train, elev);
    }

    /// <summary>Train limits (deg): from ArcAcrossBow across the bow to ArcAft on the mount's own side.</summary>
    private (float lo, float hi) Arc() => Side > 0 ? (-Settings.ArcAcrossBow, Settings.ArcAft) : (-Settings.ArcAft, Settings.ArcAcrossBow);

    public bool CanBear(Vector3 dir)
    {
        var (tr, el) = Angles(dir);
        var (lo, hi) = Arc();
        return tr >= lo && tr <= hi && el >= Settings.ElevMin && el <= Settings.ElevMax;
    }

    private Vector3 MuzzlePos => Muzzle != null ? Muzzle.GlobalPosition : Ship.GlobalPosition + Vector3.Up * 8f;

    private Vector3 BarrelDir => Elev != null ? (-Elev.GlobalBasis.Z).Normalized() : Ship.Forward;

    /// <summary>Lead and drop for a flat-shooting round: aim point = target + relative motion x time of flight,
    /// raised by the drop over that time.</summary>
    private Vector3 Solution(Ship t)
    {
        Vector3 from = MuzzlePos;
        Vector3 rel = t.Forward * t.Speed - Ship.Forward * Ship.Speed;
        Vector3 p = t.GlobalPosition + Vector3.Up * (IsSmallBoat(t) ? 0.9f : 3f);
        float tof = 0f;
        for (int i = 0; i < 3; i++)
        {
            float dist = (p + rel * tof - from).Length();
            // time of flight with quadratic drag: t = (e^(k d) - 1) / (k v0)
            float k = Mathf.Max(Settings.DragK, 1e-6f);
            tof = (Mathf.Exp(k * dist) - 1f) / (k * Settings.MuzzleVelocity);
        }
        Vector3 aim = p + rel * tof + Vector3.Up * (0.5f * 9.81f * tof * tof) - from;
        return aim.Normalized();
    }

    private void ApplyPose()
    {
        if (Train != null) Train.Rotation = new Vector3(0f, -Mathf.DegToRad(TrainDeg), 0f);
        if (Elev != null) Elev.Rotation = new Vector3(Mathf.DegToRad(ElevDeg), 0f, 0f);
        if (Gunner != null && IsInstanceValid(Gunner) && Gunner.AtStation) Gunner.GunElev01 = Mathf.Clamp((ElevDeg - Settings.ElevMin) / (Settings.ElevMax - Settings.ElevMin), 0f, 1f);
    }

    private void SlewTo(float train, float elev, float dt)
    {
        TrainDeg = Mathf.MoveToward(TrainDeg, train, Settings.TrainSpeed * dt);
        ElevDeg = Mathf.MoveToward(ElevDeg, elev, Settings.ElevSpeed * dt);
        ApplyPose();
    }

    // ---------------------------------------------------------------- loop
    public override void _Process(double delta)
    {
        float dt = (float)delta;
        StepRounds(dt);
        _tracers.Draw(_rounds.FindAll(r => r.Tracer).ConvertAll(r => (r.Pos, r.Vel)), Settings);
        if (Train == null) return;
        _sinceShot += dt;
        SoundIdle();
        if (_reloadLeft > 0f)
        {
            if (Manned) _reloadLeft -= dt;      // only a gunner fits a new box
            if (_reloadLeft <= 0f) Rounds = Settings.BoxRounds;
        }
        if (Target != null && (!IsInstanceValid(Target) || Target.Sunk || !InRange(Target))) { Target = null; _queue = 0; }
        if (_queue > 0 && !Ships.Hulls.DamageSystem.IsUp(Ship, Name)) _queue = 0;
        if (Settings.AutoEngage && Manned && (Target == null || _queue <= 0) && Targets != null)
        {
            _autoLook -= dt;
            if (_autoLook <= 0f)
            {
                _autoLook = 1f;
                foreach (var t in Targets())
                    if (IsInstanceValid(t) && !t.Sunk && IsSmallBoat(t) && InRange(t) && !(_boatDamage.TryGetValue(t, out var d) && d.dmg >= 1f) && CanBear(Solution(t)))
                    { Engage(t); break; }
            }
        }
        if (!Manned) return;            // an unmanned gun stays where it was left
        if (Target == null || _queue <= 0)
        {
            _idle += dt;
            if (_idle > Settings.StowAfter) SlewTo(RestTrainDeg, 0f, dt);
            return;
        }
        _idle = 0f;
        Vector3 sol = Solution(Target);
        if (!CanBear(sol)) return;
        var (tr, el) = Angles(sol);
        SlewTo(tr, el, dt);
        if (_pause > 0f) { _pause -= dt; return; }
        float interval = 60f / Mathf.Max(Settings.RateOfFire, 1f);
        float err = Mathf.RadToDeg(BarrelDir.AngleTo(sol));
        while (_reloadLeft <= 0f && _sinceShot >= interval && err < Settings.AimTolerance && _queue > 0)
        {
            _sinceShot = _sinceShot >= interval * 2f ? 0f : _sinceShot - interval;
            FireRound(sol);
            if (_queue <= 0) _pause = Settings.BurstPause;
        }
    }

    private float Gauss() => Mathf.Sqrt(-2f * Mathf.Log(Mathf.Max(_rng.Randf(), 1e-6f))) * Mathf.Cos(Mathf.Tau * _rng.Randf());

    private float RestTrainDeg => Mathf.Clamp(Settings.RestTrain * Side, Arc().lo, Arc().hi);

    // ---------------------------------------------------------------- sound: one loop per gun while it fires,
    // dying away over FireSoundFadeOut once no round has gone for a little over one interval
    private AudioStreamPlayer3D _fireSound;
    private static readonly Sfx.Def FireSfxDef = new() { Takes = new[] { "" }, Loop = true, UnitSize = 30f, MaxDistance = 2500f, PitchRand = 0.03f };

    private void SoundShot()
    {
        if (string.IsNullOrEmpty(Settings.FireSound) || Model == null) return;
        if (_fireSound != null && IsInstanceValid(_fireSound) && !_fireSound.HasMeta("fading")) return;
        FireSfxDef.Takes[0] = Settings.FireSound; FireSfxDef.Db = Settings.FireSoundDb;
        _fireSound = Sfx.Play(Muzzle ?? Model, FireSfxDef, Vector3.Zero, attach: true);
        if (_fireSound != null) _fireSound.Play(0f);          // start of the take: the first shot's crack, not mid-burst
    }

    private void SoundIdle()
    {
        if (_fireSound == null || !IsInstanceValid(_fireSound) || _fireSound.HasMeta("fading")) return;
        float interval = 60f / Mathf.Max(Settings.RateOfFire, 1f);
        if (_sinceShot < interval * 1.6f + 0.03f) return;
        _fireSound.SetMeta("fading", true);
        Sfx.FadeOut(_fireSound, Settings.FireSoundFadeOut);
        _fireSound = null;
    }

    private void FireRound(Vector3 sol)
    {
        Vector3 at = MuzzlePos;
        float sigma = Settings.DispersionMrad * 0.001f;
        Vector3 right = sol.Cross(Vector3.Up).Normalized(), up = right.Cross(sol).Normalized();
        Vector3 dir = (sol + right * Gauss() * sigma + up * Gauss() * sigma).Normalized();
        _fireCount++;
        var r = new Round
        {
            Pos = at, Prev = at, Vel = dir * Settings.MuzzleVelocity + Ship.Forward * Ship.Speed, Target = Target,
            Tracer = Settings.TracerEvery > 0 && _fireCount % Settings.TracerEvery == 0,
        };
        _rounds.Add(r);
        MgFx.Muzzle(World, at, BarrelDir, Settings);
        Gunner?.Recoil();
        SoundShot();
        Rounds--; _queue--;
        if (Rounds <= 0) { _reloadLeft = Settings.ReloadTime; _queue = 0; GD.Print($"{Settings.DisplayName}: box empty, reloading"); }
        Fired?.Invoke();
    }

    private void StepRounds(float dt)
    {
        float k = Settings.DragK;
        for (int i = _rounds.Count - 1; i >= 0; i--)
        {
            var r = _rounds[i];
            int n = Mathf.Max(1, Mathf.CeilToInt(dt * 120f));
            float h = dt / n;
            bool done = false;
            for (int j = 0; j < n && !done; j++)
            {
                Vector3 p0 = r.Pos;
                float v = r.Vel.Length();
                r.Vel += (-k * v * r.Vel + Vector3.Down * 9.81f) * h;
                r.Pos += r.Vel * h;
                r.T += h;
                Vector3 seg = r.Pos - p0;
                float len = seg.Length();
                Vector3 dir = seg / Mathf.Max(len, 1e-4f);
                Ship t = r.Target != null && IsInstanceValid(r.Target) ? r.Target : null;
                if (t != null && (t.GlobalPosition - r.Pos).Length() < t.Length * 0.6f + 30f)
                {
                    var hit = HullProbe.Ray(t, p0, dir, len);
                    if (hit.Ok) { Strike(t, hit, dir); done = true; break; }
                }
                if (r.Pos.Y <= 0f)
                {
                    float f = p0.Y / Mathf.Max(p0.Y - r.Pos.Y, 1e-4f);
                    MgFx.Splash(World, p0 + seg * f);
                    done = true; break;
                }
                if (r.T > 6f || v < 120f) { done = true; break; }
            }
            if (done) _rounds.RemoveAt(i);
        }
    }

    private void Strike(Ship t, HullProbe.Hit hit, Vector3 dir)
    {
        MgFx.Strike(World, hit.Point, hit.Normal);
        Ships.Hulls.DamageSystem.Kinetic(t, hit.Point, Settings.Warhead);
        if (!IsSmallBoat(t))
        {
            Hit?.Invoke(t, hit.Point);      // ShipDamagePerHit is 0 by design: sparks only
            return;
        }
        _boatDamage.TryGetValue(t, out var d);
        bool wasDisabled = d.dmg >= 1f;
        d.dmg += Settings.BoatDamagePerHit;
        if (d.holes < Settings.MaxHolesPerBoat && _rng.Randf() < Settings.HoleChance)
        {
            var spec = HoleSpec.Gun();
            spec.Name = "bullet"; spec.DiameterMin = 0.03f; spec.DiameterMax = 0.06f; spec.RadialC = 1.6f; spec.StreakMin = 0.3f; spec.StreakMax = 0.8f;
            spec.Glow = 0f; spec.Fire = 0f; spec.Smoke = 0f; spec.FireDuration = 0f;
            HoleDamage.Apply(t, hit, dir, spec);
            d.holes++;
        }
        _boatDamage[t] = d;
        Hit?.Invoke(t, hit.Point);
        if (!wasDisabled && d.dmg >= 1f)
        {
            _queue = 0;
            BoatDisabled?.Invoke(t);
        }
    }
}
