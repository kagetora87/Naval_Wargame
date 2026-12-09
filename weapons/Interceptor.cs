using Godot;
using NavalWargame.Ships;
using F = NavalWargame.Weapons.Fx.Fx;

namespace NavalWargame.Weapons;

/// <summary>
/// Point-defence interceptor round in flight (spec: docs/specs/searam_design_spec.md).
///   Tube    ~0.12 s  slides out along the cell axis in the cell's frame, fins folded.
///   Boost   to 1.5 s ~450 m/s^2 up to 680 m/s, thin white trail, rolling airframe. Burnout ~510 m out.
///   Coast            no smoke, a faint glint; lead pursuit of the predicted intercept point (30 g).
///   Fuze             the hit roll is made 0.5 s before arrival. A hit destroys the projectile at closest
///                    approach (small airburst, debris falls on along its track). A miss visibly passes wide,
///                    flies on for a moment and self-destructs. If its target is already gone it does the same.
/// </summary>
public partial class Interceptor : Node3D
{
    public const float BurnTime = 1.5f, BoostAccel = 450f, MaxSpeed = 680f, TubeAccel = 460f;
    /// <summary>Model length (1.2x real, like the mount) and how much of it the launcher box can hold.</summary>
    public const float Length = 3.36f, TubeHolds = 2.3f;
    /// <summary>Optional custom settings (e.g. HHQ-10 / FL-3000N). Null uses stock RIM-116 RAM defaults.</summary>
    public PointDefenceSettings Settings;
    private float EffBurnTime => Settings?.BurnTime ?? BurnTime;
    private float EffBoostAccel => Settings?.BoostAccel ?? BoostAccel;
    private float EffMaxSpeed => Settings?.MaxSpeed ?? MaxSpeed;
    private float EffLength => Settings?.MissileLength ?? Length;
    private float EffTubeHolds => Settings?.TubeHolds ?? TubeHolds;
    private const float MaxG = 30f * 9.81f;
    private const float FarMinAngle = 0.0016f, BodyWidth = 0.152f;

    /// <summary>Seconds for a round to cover a distance from the tube (boost then coast), for lead prediction.</summary>
    public static float TimeToFly(float dist, PointDefenceSettings s = null)
    {
        float burn = s?.BurnTime ?? BurnTime;
        float accel = s?.BoostAccel ?? BoostAccel;
        float vmax = s?.MaxSpeed ?? MaxSpeed;
        float d1 = 0.5f * accel * burn * burn;
        return dist <= d1 ? Mathf.Sqrt(2f * dist / accel) : burn + (dist - d1) / (vmax * 0.96f);
    }

    public Track Track;
    public float Pk = 0.9f;
    public PointDefenceLauncher Owner;
    public Node3D TubeFrame;
    public Vector3 TubeDir, CarrierVelocity;
    public float Seed;

    public float T { get; private set; }
    public string Phase { get; private set; } = "tube";
    public Vector3 Velocity { get; private set; }
    public float Speed { get; private set; }
    /// <summary>Null until the fuze decides; then "hit", "miss" or "no target".</summary>
    public string Outcome { get; private set; }

    private Vector3 _dir, _tubeLocalPos, _tubeLocalDir, _missOffset;
    private float _s, _sinceEnd = -1f, _endDelay, _roll, _burnFade = 1f, _finT = -1f;
    private bool _rolled, _willHit, _resolved, _done;
    private readonly RandomNumberGenerator _rng = new();

    private Node3D _model, _nozzle;
    private readonly Node3D[] _fins = new Node3D[4];
    private readonly Quaternion[] _finRest = new Quaternion[4];
    private readonly System.Collections.Generic.List<MeshInstance3D> _farMeshes = new();
    private MeshInstance3D _flameOuter, _flameCore;
    private F.Emitter _trail, _sparks;
    private MeshInstance3D _glow, _glint;
    private F.FlashLight _light;
    private AudioStreamPlayer3D _flightSfx;

    public override void _Ready()
    {
        _rng.Seed = (ulong)(Seed * 1e9f) + 17;
        string modelPath = !string.IsNullOrEmpty(Settings?.ModelPath) && ResourceLoader.Exists(Settings.ModelPath)
            ? Settings.ModelPath
            : "res://assets/weapons/ram/ram.gltf";
        string finPrefix = !string.IsNullOrEmpty(Settings?.FinPrefix) ? Settings.FinPrefix : "RAM_Fin_";
        _model = GD.Load<PackedScene>(modelPath).Instantiate<Node3D>();
        AddChild(_model);
        _nozzle = _model.FindChild("Nozzle", true, false) as Node3D;
        for (int i = 0; i < 4; i++)
        {
            _fins[i] = _model.FindChild($"{finPrefix}{i + 1}", true, false) as Node3D;
            if (_fins[i] != null) _finRest[i] = _fins[i].Quaternion;
        }
        SetFins(0f);
        foreach (Node n in _model.FindChildren("*", "MeshInstance3D", true, false))
        {
            var mi = (MeshInstance3D)n;
            bool far = mi.Name.ToString().EndsWith("Far");
            if (far) _farMeshes.Add(mi);
            mi.VisibilityRangeBegin = far ? 100f : 0f;
            mi.VisibilityRangeEnd = far ? 0f : 100f;
            mi.VisibilityRangeBeginMargin = mi.VisibilityRangeEndMargin = 10f;
            mi.VisibilityRangeFadeMode = GeometryInstance3D.VisibilityRangeFadeModeEnum.Self;
            mi.CastShadow = far ? GeometryInstance3D.ShadowCastingSetting.Off : GeometryInstance3D.ShadowCastingSetting.On;
        }

        // booster flame: 2 m yellow plume with a 0.8 m near-white core (a quarter of the NSM's)
        _flameOuter = F.Flame(5f, new Color(1f, 0.92f, 0.72f), new Color(1f, 0.8f, 0.45f), new Color(1f, 0.59f, 0.24f), 0f);
        _flameOuter.Scale = new Vector3(0.15f, 0.15f, 2.0f);
        _nozzle.AddChild(_flameOuter);
        _flameCore = F.Flame(10f, new Color(1f, 0.98f, 0.92f), new Color(1f, 0.92f, 0.7f), new Color(1f, 0.7f, 0.3f), 1f);
        _flameCore.Scale = new Vector3(0.045f, 0.045f, 0.8f);
        _nozzle.AddChild(_flameCore);
        _flameOuter.Visible = _flameCore.Visible = false;

        // boost trail: thin, straight, cool white; 0.15 m at the nozzle to 1.5 m, gone at 4-5 s of age
        _trail = F.Make(new F.Spec
        {
            Amount = 6500, LifeMin = 3.6f, LifeMax = 5f, EmitBox = new Vector3(0.05f, 0, 0), Direction = Vector3.Back, Spread = 14f,
            SpeedMin = 1f, SpeedMax = 3f, Inherit = 0.04f, Tau = 1.0f, Wind = F.WindVelocity(0.8f), RiseStart = 0.1f, RiseEnd = 0.2f, Swirl = 0.25f,
            SizeStart = 0.8f, SizeEnd = 1.6f, SizeRand = 0.25f, GrowthPow = 1.0f, FadeIn = 0.03f, FadeOut = 0.75f, Opacity = 0.5f,
            ColorStart = new Color(0.86f, 0.86f, 0.85f), ColorEnd = new Color(0.86f, 0.86f, 0.85f),
            Emission = 0.8f, EmissionDecay = 0.05f, EmissionColor = new Color(1f, 0.8f, 0.55f), Roundness = 0.5f, Translucency = 0.6f,
            VisibleRadius = 700f, MinAngle = 0.0026f, SoftDistance = 0.4f, FixedFps = 60,
        }, "RamTrail");
        _nozzle.AddChild(_trail);
        _sparks = F.Make(new F.Spec
        {
            Amount = 4, LifeMin = 0.15f, LifeMax = 0.22f, EmitBox = new Vector3(0.03f, 0, 0), Direction = Vector3.Back, Spread = 10f,
            SpeedMin = 15f, SpeedMax = 30f, Inherit = 0.85f, Tau = 0.6f, SizeStart = 0.035f, SizeEnd = 0.02f, AlignVelocity = true, Stretch = 0.012f,
            Draw = F.Draw.Spark, Intensity = 8f, CoolTime = 0.25f, MinAngle = 0.0006f, VisibleRadius = 80f, FixedFps = 60,
        }, "RamSparks");
        _nozzle.AddChild(_sparks);
        // head glow: the brightest thing in the shot while the motor burns
        _glow = GlowQuad(new F.Spec
        {
            SizeStart = 0.6f, SizeEnd = 0.6f, Draw = F.Draw.Glow, Intensity = 7f, CoolTime = 10f, Flicker = 0.35f,
            HotColor = new Color(1f, 0.9f, 0.7f), ColdColor = new Color(1f, 0.9f, 0.7f), MinAngle = 0.004f,
        });
        _nozzle.AddChild(_glow);
        // coast glint: a 1-2 px cool-white point so the round can still be found after the trail ends
        _glint = GlowQuad(new F.Spec
        {
            SizeStart = 0.16f, SizeEnd = 0.16f, Draw = F.Draw.Glow, Intensity = 1.3f, CoolTime = 10f, Flicker = 0.7f,
            HotColor = new Color(0.9f, 0.95f, 1f), ColdColor = new Color(0.9f, 0.95f, 1f), MinAngle = 0.002f,
        });
        _model.AddChild(_glint);
        _glint.Position = new Vector3(0, 0, -Length * 0.5f);
        _light = new F.FlashLight
        {
            LightColor = new Color(1f, 0.8f, 0.5f), OmniRange = 9f, Peak = 4f, Hold = 0.08f, Decay = 0.2f, Steady = 2.5f, Flicker = 0.35f, Life = 1e9f,
            ShadowEnabled = false, OmniAttenuation = 1.4f,
        };
        _nozzle.AddChild(_light);
        _light.Position = new Vector3(0, 0, 0.5f);

        // start in the tube: nose 0.05 m inside the mouth, in the cell's frame
        _dir = TubeDir.Normalized();
        if (TubeFrame != null && IsInstanceValid(TubeFrame))
        {
            Transform3D inv = TubeFrame.GlobalTransform.AffineInverse();
            _tubeLocalPos = inv * (TubeFrame.GlobalPosition - _dir * 0.05f);
            _tubeLocalDir = (inv.Basis * _dir).Normalized();
        }
        _missOffset = Vector3.Zero;
        _endDelay = _rng.RandfRange(0.25f, 0.5f);
        PlaceInTube();
        _trail.ResetTrail();
    }

    /// <summary>A camera-facing additive glow fixed to the airframe (the spark shader billboards and sizes it).
    /// Not a particle emitter: at 45 g, particles that inherit the emitter's velocity drift onto the body.</summary>
    private static MeshInstance3D GlowQuad(F.Spec s)
    {
        s.Draw = F.Draw.Glow;
        return new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = Vector2.One }, MaterialOverride = F.DrawMaterial(s), Scale = Vector3.One * s.SizeStart,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Visible = false, ExtraCullMargin = 50f,
        };
    }

    /// <summary>Fins: 0 = wrapped round the body (tangent), 1 = sprung out.</summary>
    private void SetFins(float deploy01)
    {
        float k = 1f - Mathf.SmoothStep(0f, 1f, deploy01);
        for (int i = 0; i < 4; i++)
            if (_fins[i] != null) _fins[i].Quaternion = _finRest[i] * new Quaternion(Vector3.Back, Mathf.DegToRad(82f) * k);
    }

    private void PlaceInTube()
    {
        Transform3D f = TubeFrame.GlobalTransform;
        _dir = (f.Basis * _tubeLocalDir).Normalized();
        Vector3 nose = f * _tubeLocalPos + _dir * _s;
        // the box is shorter than the round: only what fits behind the mouth is shown, the rest appears as it leaves
        float shown = Mathf.Clamp((EffTubeHolds + _s) / EffLength, 0.3f, 1f);
        _model.Scale = new Vector3(1f, 1f, shown);
        GlobalPosition = nose - _dir * EffLength * shown;
        Velocity = _dir * Speed + CarrierVelocity;
        Orient();
    }

    private void Orient()
    {
        Vector3 up = Mathf.Abs(_dir.Y) > 0.98f ? Vector3.Forward : Vector3.Up;
        GlobalBasis = Basis.LookingAt(_dir, up);
        _model.Rotation = new Vector3(0, 0, _roll);
    }

    public override void _Process(double delta)
    {
        float left = (float)delta;
        while (left > 1e-5f && !_done)
        {
            float h = Mathf.Min(left, 0.01f);
            left -= h;
            Step(h);
        }
        if (_done || !IsInstanceValid(this) || IsQueuedForDeletion()) return;
        float fd = (float)delta;
        foreach (var e in new[] { _trail, _sparks })
            if (e != null && IsInstanceValid(e)) e.Trail(fd);
        if (GetViewport().GetCamera3D() is Camera3D cam)
        {
            float k = Mathf.Max(1f, GlobalPosition.DistanceTo(cam.GlobalPosition) * FarMinAngle / BodyWidth);
            foreach (var mi in _farMeshes)
                if (IsInstanceValid(mi)) mi.Scale = new Vector3(k, k, 1f);
        }
    }

    private void Step(float dt)
    {
        T += dt;
        _roll += Mathf.Tau * 5f * dt;

        if (Phase == "tube")
        {
            Speed += TubeAccel * dt;
            _s += Speed * dt;
            if (TubeFrame == null || !IsInstanceValid(TubeFrame)) { End("no target", false); return; }
            PlaceInTube();
            if (_s > 0.25f && !_flameOuter.Visible)
            {
                // the nozzle is still deep in the tube: the flame shows at the mouth once the tail is nearly out
            }
            if (_s >= EffLength + 0.05f)
            {
                Phase = "boost";
                _model.Scale = Vector3.One;
                _flameOuter.Visible = _flameCore.Visible = true;
                _trail.Emitting = _sparks.Emitting = true;
                _glow.Visible = true;
                _trail.ResetTrail();
                _finT = T;
                _flightSfx = Sfx.Play(this, InterceptFx.FlightSfx, Vector3.Zero, attach: true, fadeIn: 0.15f);
            }
            return;
        }

        // ---------------------------------------------------------------- propulsion
        if (T < EffBurnTime) Speed = Mathf.Min(Speed + EffBoostAccel * dt, EffMaxSpeed);
        else Speed -= 0.00004f * Speed * Speed * dt;
        if (_finT >= 0f && T - _finT < 0.2f) SetFins((T - _finT - 0.04f) / 0.08f);
        if (Phase == "boost" && T >= EffBurnTime) Phase = "coast";
        UpdateFx(dt);

        // ---------------------------------------------------------------- guidance
        Vector3 pos = GlobalPosition + _dir * EffLength;      // nose
        bool live = Outcome == null && Track != null && Track.Alive;
        if (Outcome == null && !live) Resolve("no target");
        if (live)
        {
            Vector3 tp = Track.Threat.ThreatPosition, tv = Track.Threat.ThreatVelocity;
            Vector3 rel = tp - pos;
            Vector3 relVel = tv - _dir * Speed;
            float range = rel.Length();
            float closing = Mathf.Max(-relVel.Dot(rel) / Mathf.Max(range, 0.1f), 50f);
            float tgo = range / closing;

            // the hit roll, half a second out: a miss is steered visibly wide
            if (!_rolled && tgo < 0.5f)
            {
                _rolled = true;
                float penalty = Ew.CountermeasureRules.Load().EvaluateHardSoftPkPenaltyLive(Owner?.Ship, pos, tp);
                float manMult = TargetManeuverModel.EvaluatePkMultiplier(pos, tp, tv, Track?.Threat?.CurrentLateralG ?? 0f, InterceptorKinematicsClass.PointDefenseMissile, radarGuided: false);
                float effectivePk = Mathf.Clamp((Pk - penalty) * manMult, 0.05f, 1f);
                _willHit = _rng.Randf() < effectivePk;
                if (!_willHit)
                {
                    Vector3 side = rel.Cross(Vector3.Up).Normalized();
                    _missOffset = (side * (_rng.Randf() < 0.5f ? -1f : 1f) + Vector3.Up * _rng.RandfRange(0.2f, 0.8f)).Normalized() * _rng.RandfRange(9f, 16f);
                }
            }

            // closest approach inside this step?
            float v2 = relVel.LengthSquared();
            float tca = v2 > 1f ? -rel.Dot(relVel) / v2 : 0f;
            if (tca <= dt && range < 150f)
            {
                Vector3 at = tp + tv * Mathf.Max(tca, 0f);
                if (!_rolled)
                {
                    _rolled = true;
                    float penalty = Ew.CountermeasureRules.Load().EvaluateHardSoftPkPenaltyLive(Owner?.Ship, pos, tp);
                    _willHit = _rng.Randf() < Mathf.Clamp(Pk - penalty, 0.05f, 1f);
                }
                if (_willHit && Track.Threat.Destroy(at))
                {
                    Resolve("hit");
                    InterceptFx.Kill(GetParent(), at, tv);
                    Detonated();
                    return;
                }
                Resolve("miss");
            }
            else if (T > 0.3f)
            {
                Vector3 aim = tp + tv * tgo + _missOffset;
                if (aim.Y < 3f) aim.Y = 3f;
                Steer((aim - pos).Normalized(), dt);
            }
        }
        if (pos.Y < 5f && _dir.Y < 0f && Outcome == null) Steer(new Vector3(_dir.X, 0.02f, _dir.Z).Normalized(), dt);

        Vector3 prevPos = GlobalPosition;
        Velocity = _dir * Speed;
        GlobalPosition += Velocity * dt;
        Orient();

        // ---------------------------------------------------------------- ends
        if (Outcome != null && Outcome != "hit")
        {
            _sinceEnd += dt;
            if (_sinceEnd > _endDelay) { InterceptFx.SelfDestruct(GetParent(), GlobalPosition + _dir * Length * 0.5f, Velocity); Detonated(); return; }
        }
        if (T > 0.2f && World.TerrainWorld.SegmentHitsLand(prevPos, GlobalPosition, out Vector3 landHit))
        {
            if (Outcome == null) Resolve("miss");
            Explosion.At(GetParent(), landHit, _dir, null, size: 0.25f, onLand: true);
            Detonated();
            return;
        }
        if (GlobalPosition.Y < 0.2f)
        {
            if (Outcome == null) Resolve("miss");
            Splash.Water(GetParent(), new Vector3(GlobalPosition.X, 0, GlobalPosition.Z), 0.12f);
            Detonated();
            return;
        }
        if (T > 14f) { if (Outcome == null) Resolve("miss"); InterceptFx.SelfDestruct(GetParent(), GlobalPosition, Velocity); Detonated(); }
    }

    private void Steer(Vector3 want, float dt)
    {
        float err = _dir.AngleTo(want);
        if (err < 1e-5f) return;
        float rate = Mathf.Min(err / 0.2f, MaxG / Mathf.Max(Speed, 60f));
        _dir = _dir.Slerp(want, Mathf.Min(1f, rate * dt / err)).Normalized();
    }

    private void UpdateFx(float dt)
    {
        if (T > BurnTime - 0.1f && _burnFade > 0f)
        {
            _burnFade = Mathf.Max(0f, _burnFade - dt / 0.1f);
            foreach (var f in new[] { _flameOuter, _flameCore })
                ((ShaderMaterial)f.MaterialOverride).SetShaderParameter("throttle", _burnFade);
            _light.Steady = 2.5f * _burnFade;
            if (_burnFade <= 0f)
            {
                _trail.Emitting = _sparks.Emitting = false;
                _glow.Visible = false;
                _flameOuter.Visible = _flameCore.Visible = false;
                _light.QueueFree();
                _glint.Visible = true;
                if (_flightSfx != null) { Sfx.FadeOut(_flightSfx, 0.4f); _flightSfx = null; }
            }
        }
    }

    /// <summary>Books the result once, on the track and on the launcher.</summary>
    private void Resolve(string outcome)
    {
        if (_resolved) return;
        _resolved = true;
        Outcome = outcome;
        _sinceEnd = 0f;
        if (outcome == "miss") _endDelay = 1.0f;
        if (Track != null) { Track.Committed = Mathf.Max(0, Track.Committed - 1); Track.Resolved++; }
        if (Owner != null)
        {
            if (outcome == "hit") Owner.Kills++;
            else if (outcome == "miss") Owner.Misses++;
            else Owner.Wasted++;
        }
        GD.Print($"Interceptor {outcome} t={T:0.00} at {GlobalPosition} speed={Speed:0} pk={Pk:0.00}");
    }

    private void End(string outcome, bool fx)
    {
        Resolve(outcome);
        Detonated();
    }

    /// <summary>Leaves the trail to fade in the world and frees the round.</summary>
    private void Detonated()
    {
        if (_done) return;
        _done = true;
        if (!_resolved) Resolve("miss");
        Node world = GetParent();
        if (_trail != null && IsInstanceValid(_trail))
        {
            Transform3D tt = _trail.GlobalTransform;
            _trail.GetParent().RemoveChild(_trail);
            world.AddChild(_trail);
            _trail.GlobalTransform = tt;
            _trail.Emitting = false;
            F.FreeAfter(_trail, 6f);
        }
        if (_flightSfx != null && IsInstanceValid(_flightSfx)) { Sfx.Detach(_flightSfx, world); Sfx.FadeOut(_flightSfx, 0.1f); }
        QueueFree();
    }
}

/// <summary>Sounds and bursts of the interceptor: the kill airburst and the self-destruct puff.</summary>
public static class InterceptFx
{
    // no recordings of its own yet: the NSM takes, higher and quieter (spec section 6)
    public static readonly Sfx.Def LaunchSfx = new() { Takes = Sfx.Launch.Takes, Db = -8f, UnitSize = 70f, MaxDistance = 4000f, Pitch = 1.45f, PitchRand = 0.04f };
    public static readonly Sfx.Def FlightSfx = new() { Takes = Sfx.Flight.Takes, Db = -10f, UnitSize = 25f, MaxDistance = 2000f, Pitch = 1.6f, Loop = true };
    public static readonly Sfx.Def KillSfx = new() { Takes = Sfx.Detonation.Takes, Db = -8f, UnitSize = 120f, MaxDistance = 7000f, Pitch = 1.6f };
    public static readonly Sfx.Def MissSfx = new() { Takes = Sfx.Detonation.Takes, Db = -14f, UnitSize = 120f, MaxDistance = 5000f, Pitch = 1.8f };

    private static readonly RandomNumberGenerator Rng = new();
    /// <summary>Raised for every burst: where, and whether it destroyed its target (true) or was a self-destruct.</summary>
    public static event System.Action<Vector3, bool> Burst;

    /// <summary>The incoming projectile is destroyed at <paramref name="at"/>: flash, a 4-5 m fireball gone in half a
    /// second, sparks, a grey-black puff that drifts with the wind, and its wreckage falling on along its track.</summary>
    public static void Kill(Node world, Vector3 at, Vector3 threatVel)
    {
        Vector3 fwd = threatVel.LengthSquared() > 1f ? threatVel.Normalized() : Vector3.Forward;
        Basis along = Explosion.BasisFromY(fwd);
        Vector3 wind = F.WindVelocity();
        Burst?.Invoke(at, true);
        Sfx.Play(world, KillSfx, at);
        F.Light(world, at, new Color(1f, 0.85f, 0.6f), 40f, 10f, 0.12f, 0.5f);
        // sized up from the spec's first numbers: the burst usually happens 2-3 km from the ship, and at the spec size
        // it was a few pixels from the RTS camera. Still about a third of the NSM hit's fireball and no column.
        // Every part also has an on-screen size floor (MinAngle; 0.01 rad is ~13 px at 1080p) so the burst reads
        // from RTS height at any range: flash ~40 px, fireball ~15 px a sprite, puff ~12 px a sprite.
        F.Burst(world, new F.Spec
        {
            Amount = 2, LifeMin = 0.16f, LifeMax = 0.2f, EmitBox = Vector3.Zero, SpeedMin = 0, SpeedMax = 0, Tau = 100f,
            SizeStart = 8f, SizeEnd = 11f, Draw = F.Draw.Glow, Intensity = 7f, CoolTime = 0.12f, HotColor = new Color(1f, 0.95f, 0.85f),
            ColdColor = new Color(1f, 0.6f, 0.25f), VisibleRadius = 30f, EmitTime = 0f, FixedFps = 60, MinAngle = 0.028f,
        }, at, default, "KillFlash");
        // fireball, smeared along the incoming heading
        F.Burst(world, new F.Spec
        {
            Amount = 5, LifeMin = 0.38f, LifeMax = 0.52f, EmitBox = new Vector3(1.2f, 0, 0), Direction = Vector3.Up, Spread = 50f,
            SpeedMin = 4f, SpeedMax = 18f, Tau = 0.3f, Wind = wind, RiseStart = 1f, SizeStart = 4f, SizeEnd = 9f, SizeRand = 0.3f, GrowthPow = 3f,
            FadeIn = 0.01f, FadeOut = 0.3f, Draw = F.Draw.Fireball, Heat = 14f, HeatBias = 0.22f, Spin = 0.5f,
            Velocity = threatVel * 0.12f, Inherit = 1f, VisibleRadius = 40f, EmitTime = 0.04f, SoftDistance = 1f, FixedFps = 60, MinAngle = 0.018f,
        }, at, along, "KillFireball");
        F.Burst(world, new F.Spec
        {
            Amount = 48, LifeMin = 0.3f, LifeMax = 0.9f, EmitBox = new Vector3(0.8f, 0, 0), Direction = Vector3.Up, Spread = 75f,
            SpeedMin = 30f, SpeedMax = 90f, Tau = 1.2f, Gravity = new Vector3(0, -9.8f, 0), SizeStart = 0.1f, SizeEnd = 0.06f,
            AlignVelocity = true, Stretch = 0.008f, Draw = F.Draw.Spark, Intensity = 9f, CoolTime = 0.8f, MinAngle = 0.0014f,
            VisibleRadius = 110f, EmitTime = 0.03f, FloorY = -0.5f, FixedFps = 60,
        }, at, along, "KillSparks");
        // grey puff: ~8 m at once, ~14 m by 4 s, gone by 9-11 s; belongs to the air, not to any ship. Light grey, not
        // black: measured from 1000 m, a dark grey puff (albedo 0.26-0.55) could not be told from the dark sea.
        F.Burst(world, new F.Spec
        {
            Amount = 22, LifeMin = 7.5f, LifeMax = 11f, EmitBox = new Vector3(1.8f, 0, 0), Direction = Vector3.Up, Spread = 180f,
            SpeedMin = 2f, SpeedMax = 9f, Tau = 0.6f, Wind = wind, RiseStart = 0.8f, RiseEnd = 0.4f, Swirl = 0.6f,
            SizeStart = 3.5f, SizeEnd = 9f, SizeRand = 0.35f, GrowthPow = 2.5f, FadeIn = 0.03f, FadeOut = 0.55f, Opacity = 1f,
            ColorStart = new Color(0.46f, 0.45f, 0.44f), ColorEnd = new Color(0.78f, 0.77f, 0.75f),
            Emission = 0.6f, EmissionDecay = 0.1f, EmissionCore = 1f, EmissionColor = new Color(1f, 0.5f, 0.15f),
            Roundness = 0.3f, Translucency = 0.25f, Density = 1.7f, Velocity = threatVel * 0.05f, Inherit = 1f,
            VisibleRadius = 80f, EmitTime = 0.1f, SoftDistance = 1.5f, MinAngle = 0.016f,
        }, at, along, "KillPuff");

        // wreckage keeps 30-60 % of its speed and falls on along the track: the biggest piece trails smoke
        var debris = GD.Load<PackedScene>("res://assets/effects/debris/debris.gltf").Instantiate<Node3D>();
        var meshes = debris.FindChildren("Debris_*", "MeshInstance3D", true, false);
        Basis b = Explosion.BasisFromY(fwd);
        for (int i = 0; i < 5; i++)
        {
            var pick = (MeshInstance3D)meshes[Rng.RandiRange(0, meshes.Count - 1)];
            Vector3 scatter = b * new Vector3(Rng.RandfRange(-1f, 1f), 0f, Rng.RandfRange(-1f, 1f)) * 14f + Vector3.Up * Rng.RandfRange(-2f, 9f);
            var f = new Fragment
            {
                Velocity = threatVel * Rng.RandfRange(0.3f, 0.6f) + scatter, Trail = i == 0, Hot = false, TrailAmount = 1000, Seed = Rng.Randf() * 0.4f,
                Mesh = pick.Mesh, MeshScale = i == 0 ? 1.1f : Rng.RandfRange(0.35f, 0.8f),
            };
            world.AddChild(f);
            f.GlobalPosition = at + scatter.Normalized() * 0.8f;
        }
        debris.QueueFree();
    }

    /// <summary>A round with nothing left to hit destroys itself: a blink and a small pale puff, about half the kill burst.</summary>
    public static void SelfDestruct(Node world, Vector3 at, Vector3 vel)
    {
        Vector3 fwd = vel.LengthSquared() > 1f ? vel.Normalized() : Vector3.Forward;
        Basis along = Explosion.BasisFromY(fwd);
        Burst?.Invoke(at, false);
        Sfx.Play(world, MissSfx, at);
        F.Light(world, at, new Color(1f, 0.85f, 0.6f), 12f, 5f, 0.08f, 0.3f);
        F.Burst(world, new F.Spec
        {
            Amount = 2, LifeMin = 0.1f, LifeMax = 0.14f, EmitBox = Vector3.Zero, SpeedMin = 0, SpeedMax = 0, Tau = 100f,
            SizeStart = 3f, SizeEnd = 4f, Draw = F.Draw.Glow, Intensity = 5f, CoolTime = 0.14f, HotColor = new Color(1f, 0.97f, 0.9f),
            ColdColor = new Color(1f, 0.75f, 0.4f), VisibleRadius = 12f, EmitTime = 0f, FixedFps = 60, MinAngle = 0.012f,
        }, at, default, "MissFlash");
        F.Burst(world, new F.Spec
        {
            Amount = 11, LifeMin = 0.2f, LifeMax = 0.5f, EmitBox = new Vector3(0.2f, 0, 0), Direction = Vector3.Up, Spread = 60f,
            SpeedMin = 25f, SpeedMax = 60f, Tau = 1.2f, Gravity = new Vector3(0, -9.8f, 0), SizeStart = 0.07f, SizeEnd = 0.04f,
            AlignVelocity = true, Stretch = 0.008f, Draw = F.Draw.Spark, Intensity = 8f, CoolTime = 0.5f, MinAngle = 0.0007f,
            Velocity = vel * 0.1f, Inherit = 1f, VisibleRadius = 50f, EmitTime = 0.02f, FixedFps = 60,
        }, at, along, "MissSparks");
        F.Burst(world, new F.Spec
        {
            Amount = 7, LifeMin = 2.2f, LifeMax = 3.2f, EmitBox = new Vector3(0.4f, 0, 0), Spread = 180f, SpeedMin = 1f, SpeedMax = 3f,
            Tau = 0.5f, Wind = F.WindVelocity(), RiseStart = 0.3f, SizeStart = 1.0f, SizeEnd = 2.6f, GrowthPow = 2.5f, FadeIn = 0.03f, FadeOut = 0.6f,
            Opacity = 0.8f, ColorStart = new Color(0.6f, 0.59f, 0.58f), ColorEnd = new Color(0.8f, 0.79f, 0.78f), Translucency = 0.4f,
            Velocity = vel * 0.04f, Inherit = 1f, VisibleRadius = 30f, EmitTime = 0.05f, MinAngle = 0.011f, SoftDistance = 0.8f,
        }, at, along, "MissPuff");
    }
}
