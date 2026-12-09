using System.Collections.Generic;
using Godot;
using NavalWargame.Sensors.Radar;
using NavalWargame.Ships;
using F = NavalWargame.Weapons.Fx.Fx;

namespace NavalWargame.Weapons.Sm6;

/// <summary>
/// RIM-174 Standard ERAM (SM-6) surface-to-air / terminal BMD interceptor in flight:
///   - Tube (~0.18 s): exits Mk 41 VLS cell vertically
///   - Vertical (~1.0 s): climbs straight up to PitchOverAltitude (~60-75 m) on Mk 72 booster
///   - Boost (to 6.0 s): Mk 72 TVC pitches smoothly onto 3D lead-intercept vector, accelerating toward Mach 3.5
///   - Separation (6.3 s): physical SM6_Booster (Mk 72) detaches &amp; tumbles to sea; Mk 104 DTRM sustains Mach 3.5
///   - Terminal ARH: active radar homing within ActiveSeekerRange, 35-38 g endgame, Mk 125 proximity airburst
/// </summary>
public partial class Sm6Missile : Node3D
{
    public static readonly List<Sm6Missile> All = new();

    public Sm6Settings Settings = Sm6Settings.Load();
    public Ship LauncherShip;
    public int LaunchSide;
    public Track ThreatTrack;
    public RadarTrack AirTrack;
    public Node3D DirectTarget;
    public float Pk = 0.90f;
    public Sm6VlsLauncher OwnerLauncher;
    public float Seed;
    public bool SarhMode;
    public bool Illuminated { get; private set; }
    public bool SarhLostLock { get; private set; }

    public float T { get; private set; }
    public string Phase { get; private set; } = "tube";
    public Vector3 Velocity { get; private set; }
    public float Speed { get; private set; }
    public float Flown { get; private set; }
    public bool BoosterSeparated { get; private set; }
    public bool ActiveSeekerOn { get; private set; }
    public bool BoxLaunched => _boxLaunchDir.HasValue;
    public string Outcome { get; private set; }

    private Vector3 _launchPos, _dir = Vector3.Up;
    private Vector3? _boxLaunchDir;
    private float _psi, _gamma = Mathf.Pi * 0.495f;
    private float _burnFade = 1f, _endTimer = -1f, _sarhLossTimer;
    private bool _rolled, _willHit, _resolved, _done;
    private readonly RandomNumberGenerator _rng = new();

    private Node3D _model, _booster, _exB, _exS;
    private MeshInstance3D _flameOuter, _flameCore, _sustFlame;
    private F.Emitter _trail, _sparks, _sustTrail;
    private F.FlashLight _light;
    private AudioStreamPlayer3D _flightSfx;

    public override void _EnterTree() { if (!All.Contains(this)) All.Add(this); }
    public override void _ExitTree() { All.Remove(this); }

    public void Initialize(Vector3 cellPos, Ship launcher, Sm6Settings settings, Track threatTrack, RadarTrack airTrack, float pk, Sm6VlsLauncher owner, float seed, bool sarhMode = false, Vector3? boxLaunchDir = null)
    {
        Settings = settings ?? Sm6Settings.Load();
        LauncherShip = launcher;
        LaunchSide = launcher?.Side ?? 0;
        ThreatTrack = threatTrack;
        AirTrack = airTrack;
        DirectTarget = airTrack?.Echo?.Body;
        Pk = pk;
        OwnerLauncher = owner;
        Seed = seed;
        SarhMode = sarhMode;
        _launchPos = cellPos;
        _boxLaunchDir = boxLaunchDir.HasValue && boxLaunchDir.Value.LengthSquared() > 1e-4f
            ? boxLaunchDir.Value.Normalized()
            : null;
        _dir = _boxLaunchDir ?? Vector3.Up;
        Position = _boxLaunchDir.HasValue ? cellPos - _dir * 1.4f : cellPos - Vector3.Up * 3.2f;
    }

    public override void _Ready()
    {
        _rng.Seed = (ulong)(Seed * 1e9f) + 174;
        string modelPath = !string.IsNullOrEmpty(Settings.ModelPath) ? Settings.ModelPath : "res://assets/weapons/sm6/sm6.gltf";
        if (DisplayServer.GetName() != "headless" && ResourceLoader.Exists(modelPath) && GD.Load<PackedScene>(modelPath) is PackedScene ps)
        {
            _model = ps.Instantiate<Node3D>();
            AddChild(_model);
            var boosterNode = _model.FindChild("SM6_Booster", true, false) as Node3D;
            if (Settings.SingleStage && boosterNode != null)
                boosterNode.Visible = false; // Single-stage Standard Missile (e.g. SM-2MR Block IIIB) has no Mk 72 booster
            _booster = Settings.SingleStage ? null : boosterNode;
            _exS = (_model.FindChild("Exhaust_Sustainer", true, false) ?? _model.FindChild("Nozzle", true, false)) as Node3D;
            _exB = Settings.SingleStage ? _exS : _model.FindChild("Exhaust_Booster", true, false) as Node3D;
            if (_exS == null) { _exS = new Node3D { Name = "Exhaust_Sustainer", Position = new Vector3(0f, 0f, 1.60f) }; _model.AddChild(_exS); }
            if (_exB == null) { _exB = Settings.SingleStage ? _exS : new Node3D { Name = "Exhaust_Booster", Position = new Vector3(0f, 0f, 3.28f) }; if (_exB.GetParent() == null) _model.AddChild(_exB); }

            // Mk 72 booster bright plume + dense white smoke trail + sparks
            _flameOuter = F.Flame(6f, new Color(1f, 0.92f, 0.72f), new Color(1f, 0.74f, 0.34f), new Color(1f, 0.45f, 0.14f), 0f);
            _flameOuter.Scale = new Vector3(0.42f, 0.42f, 6.8f);
            _exB.AddChild(_flameOuter);
            _flameCore = F.Flame(12f, new Color(1f, 0.99f, 0.94f), new Color(1f, 0.92f, 0.65f), new Color(1f, 0.65f, 0.25f), 1f);
            _flameCore.Scale = new Vector3(0.16f, 0.16f, 2.8f);
            _exB.AddChild(_flameCore);

            _trail = F.Make(new F.Spec
            {
                Amount = 600, LifeMin = 6f, LifeMax = 12f, EmitBox = new Vector3(0.24f, 0, 0), Direction = Vector3.Back, Spread = 6f,
                SpeedMin = 4f, SpeedMax = 10f, Inherit = 0.05f, Tau = 0.35f, Wind = F.WindVelocity(0.8f),
                SizeStart = 1.4f, SizeEnd = 8.5f, SizeRand = 0.35f, GrowthPow = 3.0f, FadeIn = 0.04f, FadeOut = 0.5f, Opacity = 0.88f,
                ColorStart = new Color(0.92f, 0.91f, 0.88f), ColorEnd = new Color(0.82f, 0.83f, 0.84f),
                Emission = 3.2f, EmissionDecay = 0.2f, EmissionColor = new Color(1f, 0.58f, 0.22f),
                VisibleRadius = 1500f, MinAngle = 0.003f, SoftDistance = 1f, FixedFps = 60,
            }, "Sm6BoosterTrail");
            _exB.AddChild(_trail);

            _sparks = F.Make(new F.Spec
            {
                Amount = 70, LifeMin = 0.18f, LifeMax = 0.40f, EmitBox = new Vector3(0.15f, 0, 0), Direction = Vector3.Back, Spread = 14f,
                SpeedMin = 25f, SpeedMax = 55f, Inherit = 0.85f, Tau = 0.6f, Gravity = new Vector3(0, -9.8f, 0),
                SizeStart = 0.07f, SizeEnd = 0.04f, AlignVelocity = true, Stretch = 0.015f, Draw = F.Draw.Spark,
                Intensity = 10f, CoolTime = 0.35f, MinAngle = 0.0008f, VisibleRadius = 250f, FixedFps = 60,
            }, "Sm6Sparks");
            _exB.AddChild(_sparks);

            // Mk 104 DTRM supersonic sustainer flame + thin contrail
            _sustFlame = F.Flame(8f, new Color(0.92f, 0.95f, 1.0f), new Color(1f, 0.78f, 0.42f), new Color(1f, 0.45f, 0.16f), 0.5f);
            _sustFlame.Scale = new Vector3(0.24f, 0.24f, 3.6f);
            _sustFlame.Visible = false;
            _exS.AddChild(_sustFlame);

            _sustTrail = F.Make(new F.Spec
            {
                Amount = 700, LifeMin = 6f, LifeMax = 12f, EmitBox = new Vector3(0.14f, 0, 0), Direction = Vector3.Back, Spread = 5f,
                SpeedMin = 1f, SpeedMax = 4f, Tau = 0.8f, Wind = F.WindVelocity(0.8f), SizeStart = 0.75f, SizeEnd = 4.2f, GrowthPow = 2f,
                FadeIn = 0.04f, FadeOut = 0.65f, Opacity = 0.68f, ColorStart = new Color(0.90f, 0.91f, 0.92f), ColorEnd = new Color(0.78f, 0.80f, 0.83f),
                VisibleRadius = 8000f, MinAngle = 0.0022f, FixedFps = 60,
            }, "Sm6SustainerTrail");
            _sustTrail.Emitting = false;
            _exS.AddChild(_sustTrail);

            _light = new F.FlashLight
            {
                LightColor = new Color(1f, 0.76f, 0.42f), OmniRange = 55f, Peak = 18f, Hold = 0.18f, Decay = 0.25f, Steady = 9f, Flicker = 0.35f, Life = 1e9f,
                ShadowEnabled = false, OmniAttenuation = 1.3f,
            };
            _exB.AddChild(_light);
            _light.Position = new Vector3(0, 0, 1.4f);

            if (_trail != null) { _trail.Emitting = true; _trail.ResetTrail(); }
            if (_sparks != null) _sparks.Emitting = true;
        }

        // Initial azimuth toward target so vertical TVC pitch-over turns cleanly toward the threat
        if (TryGetTargetState(out Vector3 tPos, out _))
        {
            Vector3 flat = (tPos - _launchPos) with { Y = 0f };
            if (flat.LengthSquared() > 1f) _psi = Mathf.Atan2(flat.X, -flat.Z);
        }
        Orient(_dir);
        Sfx.Play(GetParent() ?? this, Sfx.Launch, _launchPos);
        _flightSfx = Sfx.Play(this, Sfx.Flight, Vector3.Zero, attach: true, fadeIn: 0.6f);
    }

    public override void _Process(double delta)
    {
        if (_done) return;
        float left = (float)delta;
        while (left > 1e-5f && !_done)
        {
            float h = Mathf.Min(left, 0.02f);
            left -= h;
            Step(h);
        }
        if (!IsInstanceValid(this) || IsQueuedForDeletion()) return;
        float fd = (float)delta;
        if (_trail != null && IsInstanceValid(_trail)) _trail.Trail(fd);
        if (_sparks != null && IsInstanceValid(_sparks)) _sparks.Trail(fd);
        if (_sustTrail != null && IsInstanceValid(_sustTrail)) _sustTrail.Trail(fd);
    }

    private void Step(float dt)
    {
        T += dt;
        var s = Settings;

        if (_endTimer >= 0f)
        {
            _endTimer -= dt;
            GlobalPosition += Velocity * dt;
            Orient(_dir);
            if (_endTimer <= 0f)
            {
                // Redundant / missed SM-6 self-destructs in midair with a real airburst & detonation sound!
                if (Outcome != "hit")
                    Airburst(GlobalPosition);
                DetachTrailsAndAudio();
                _done = true;
                QueueFree();
            }
            return;
        }

        // ---- 1. Launch exit: trainable box tube clearance (Mk 29 ESSM) OR Mk 41 VLS vertical climb
        if (Phase == "tube" || Phase == "vertical")
        {
            Speed = Mathf.Min(Speed + s.BoosterAccel * dt, s.MaxSpeed);
            if (_boxLaunchDir.HasValue)
            {
                _dir = _boxLaunchDir.Value;
                Velocity = _dir * Speed;
                GlobalPosition += Velocity * dt;
                Flown += Speed * dt;
                Orient(_dir);
                if (T >= 0.30f) Phase = "boost";
                return;
            }
            _dir = Vector3.Up;
            Velocity = _dir * Speed;
            GlobalPosition += Velocity * dt;
            Flown += Speed * dt;
            Orient(_dir);
            if (Phase == "tube" && GlobalPosition.Y >= _launchPos.Y + 3.5f)
                Phase = "vertical";
            if (GlobalPosition.Y >= _launchPos.Y + s.PitchOverAltitude)
                Phase = "boost";
            return;
        }

        // ---- 2. Propulsion (Mk 72 Booster -> Separation -> Mk 104 DTRM, or SingleStage TVC for HHQ-16B)
        if (!Settings.SingleStage && !BoosterSeparated && T >= s.BoosterSepTime)
            SeparateMk72Booster();

        float accel = T < s.BoosterBurnTime ? s.BoosterAccel : (T < 22f ? s.SustainerAccel : -12f);
        Speed = Mathf.Clamp(Speed + accel * dt, 180f, s.MaxSpeed);

        if (T > s.BoosterBurnTime - 0.2f && _burnFade > 0f && !BoosterSeparated)
        {
            _burnFade = Mathf.Max(0f, _burnFade - dt / 0.2f);
            if (_flameOuter != null) _flameOuter.Scale = new Vector3(0.42f, 0.42f, 6.8f * _burnFade);
            if (_flameCore != null) _flameCore.Scale = new Vector3(0.16f, 0.16f, 2.8f * _burnFade);
        }

        // ---- 3. Guidance: 3D Lead-Pursuit / Proportional Navigation (midcourse Aegis datalink -> terminal ARH)
        if (!TryGetTargetState(out Vector3 tPos, out Vector3 tVel))
        {
            Resolve("no target");
            return;
        }

        float dist = GlobalPosition.DistanceTo(tPos);
        if (!SarhMode && !ActiveSeekerOn && dist <= s.ActiveSeekerRange)
        {
            ActiveSeekerOn = true;
            OwnerLauncher?.OnActiveSeekerAcquired(this);
        }

        // Exact 3D quadratic lead-intercept solution (never extrapolates behind the launcher!)
        float projSpeed = Mathf.Max(Speed, Mathf.Min(s.MaxSpeed * 0.75f, 750f));
        float tGo = SolveInterceptTime(tPos - GlobalPosition, tVel, projSpeed);

        // SARH terminal illumination enforcement: during the final TerminalIllumSeconds window,
        // the firing ship must keep an unmasked, undamaged illuminator locked onto the target.
        if (SarhMode && !SarhLostLock && Sensors.Link.CecRules.Load().EnforceHorizonAndChannels && OwnerLauncher != null)
        {
            float illumWin = OwnerLauncher.Channels.EffectiveTerminalIllumSeconds;
            if (tGo <= illumWin)
            {
                bool hasIllum = OwnerLauncher.Channels.EnsureTerminalIllumination(this, tPos);
                Illuminated = hasIllum;
                if (!hasIllum)
                {
                    _sarhLossTimer += dt;
                    if (_sarhLossTimer >= 0.45f)
                        SarhLostLock = true;
                }
                else
                {
                    _sarhLossTimer = 0f;
                }
            }
        }

        if (SarhLostLock)
        {
            // Lost terminal illumination: missile flies ballistic and cannot steer onto the target
            Velocity = _dir * Speed;
            GlobalPosition += Velocity * dt;
            Flown += Speed * dt;
            Orient(_dir);
            if (Flown > s.MaxRange || GlobalPosition.Y < 0.5f || GlobalPosition.Y > s.MaxAltitude || T > 25f)
                Resolve("lost illum");
            return;
        }

        Vector3 interceptPt = tPos + tVel * tGo;
        interceptPt.Y = Mathf.Max(interceptPt.Y, 4f);
        Vector3 wantDir = (interceptPt - GlobalPosition).Normalized();

        // Update azimuth memory _psi so Orient() always uses a clean non-collinear up vector during vertical pitch-over
        Vector3 flatWant = wantDir with { Y = 0f };
        if (flatWant.LengthSquared() > 1e-4f) _psi = Mathf.Atan2(flatWant.X, -flatWant.Z);

        // Exact Rodrigues axis-angle rotation toward wantDir (clean direct pitch-over from vertical, zero Slerp flip!)
        float maxTurnRad = (s.MaxG * 9.81f) / Mathf.Max(Speed, 120f) * dt;
        float angle = Mathf.Acos(Mathf.Clamp(_dir.Dot(wantDir), -1f, 1f));
        if (angle > 1e-4f)
        {
            Vector3 axis = _dir.Cross(wantDir);
            if (axis.LengthSquared() < 1e-6f)
                axis = new Vector3(Mathf.Cos(_psi), 0f, Mathf.Sin(_psi));
            else
                axis = axis.Normalized();
            _dir = _dir.Rotated(axis, Mathf.Min(angle, maxTurnRad)).Normalized();
        }

        Velocity = _dir * Speed;
        GlobalPosition += Velocity * dt;
        Flown += Speed * dt;
        Orient(_dir);

        // ---- 4. Terminal Fuze & Intercept Resolution
        if (!_rolled && dist <= Mathf.Max(s.ProximityFuzeRadius * 8f, Speed * 0.35f))
        {
            _rolled = true;
            float penalty = Ew.CountermeasureRules.Load().EvaluateHardSoftPkPenaltyLive(OwnerLauncher?.Ship, GlobalPosition, tPos);
            float targetLatG = ThreatTrack?.Threat?.CurrentLateralG ?? (DirectTarget is Aircraft.Aircraft acT ? acT.CurrentLateralG : 0f);
            float manMult = TargetManeuverModel.EvaluatePkMultiplier(GlobalPosition, tPos, tVel, targetLatG, InterceptorKinematicsClass.AreaSamOrBvrAam, radarGuided: true);
            float effectivePk = Mathf.Clamp((Pk - penalty) * manMult, 0.05f, 1f);
            _willHit = _rng.Randf() < effectivePk;
        }
        if (dist <= Mathf.Max(s.ProximityFuzeRadius, Speed * dt * 1.4f))
        {
            if (_willHit)
            {
                Airburst(tPos);
                ThreatTrack?.Threat?.Destroy(tPos);
                if (DirectTarget is Aircraft.Aircraft hitAc && IsInstanceValid(hitAc) && !hitAc.IsDestroyed)
                    hitAc.ShootDown(tPos);
                Resolve("hit");
            }
            else
            {
                Resolve("miss");
            }
            return;
        }

        if (Flown > s.MaxRange || GlobalPosition.Y < 0.5f || GlobalPosition.Y > s.MaxAltitude || T > 240f)
            Resolve("miss");
    }

    private bool TryGetTargetState(out Vector3 pos, out Vector3 vel)
    {
        if (ThreatTrack != null && ThreatTrack.Alive)
        {
            pos = ThreatTrack.Threat.ThreatPosition;
            vel = ThreatTrack.Threat.ThreatVelocity;
            return true;
        }
        if (DirectTarget != null && IsInstanceValid(DirectTarget) && DirectTarget.IsInsideTree())
        {
            if (DirectTarget is Aircraft.Aircraft targetAc)
            {
                if (targetAc.IsDestroyed) { pos = Vector3.Zero; vel = Vector3.Zero; return false; }
                pos = targetAc.GlobalPosition;
                vel = targetAc.Forward * targetAc.Speed;
                return true;
            }
            pos = DirectTarget.GlobalPosition;
            vel = AirTrack?.Velocity ?? Vector3.Zero;
            return true;
        }
        pos = Vector3.Zero;
        vel = Vector3.Zero;
        return false;
    }

    private void SeparateMk72Booster()
    {
        BoosterSeparated = true;
        Phase = "intercept";
        if (_flameOuter != null) _flameOuter.Visible = false;
        if (_flameCore != null) _flameCore.Visible = false;
        if (_sustFlame != null) _sustFlame.Visible = true;
        if (_sustTrail != null) _sustTrail.Emitting = true;
        if (_light != null && IsInstanceValid(_light)) _light.Steady = 4f;

        if (_booster == null || !IsInstanceValid(_booster)) return;
        Node world = GetParent();
        if (world == null) return;

        Transform3D gt = _booster.GlobalTransform;
        var body = new Sm6TumblingBooster { Velocity = Velocity * 0.82f - GlobalBasis.Y * 5f, TopLevel = true, Transform = gt };
        world.AddChild(body);
        _booster.GetParent().RemoveChild(_booster);
        body.AddChild(_booster);
        _booster.Transform = Transform3D.Identity;

        if (_trail != null && IsInstanceValid(_trail))
        {
            Transform3D tt = _trail.GlobalTransform;
            _trail.Emitting = false;
            _trail.GetParent().RemoveChild(_trail);
            world.AddChild(_trail);
            _trail.GlobalTransform = tt;
            F.FreeAfter(_trail, 16f);
            _trail = null;
        }
        if (_sparks != null && IsInstanceValid(_sparks)) { _sparks.Emitting = false; _sparks = null; }

        // Booster separation smoke puff
        F.Burst(world, new F.Spec
        {
            Amount = 12, LifeMin = 2.0f, LifeMax = 3.5f, EmitBox = new Vector3(0.35f, 0, 0), Spread = 180f, SpeedMin = 2f, SpeedMax = 6f,
            Tau = 0.7f, Wind = F.WindVelocity(0.8f), SizeStart = 0.8f, SizeEnd = 3.2f, Opacity = 0.75f,
            ColorStart = new Color(0.92f, 0.91f, 0.88f), ColorEnd = new Color(0.85f, 0.86f, 0.87f), VisibleRadius = 150f,
        }, gt.Origin);
    }

    private void Airburst(Vector3 at)
    {
        Node world = GetParent();
        if (world == null) return;
        Sfx.Play(world, Sfx.Detonation, at);
        if (DisplayServer.GetName() == "headless") return;

        // 1. Bright orange-white airburst fireball flash (readable from RTS altitude out to 12 km)
        F.Burst(world, new F.Spec
        {
            Amount = 16, LifeMin = 0.45f, LifeMax = 0.95f, EmitBox = new Vector3(2.5f, 2.5f, 2.5f),
            Spread = 180f, SpeedMin = 10f, SpeedMax = 42f, Tau = 0.4f,
            SizeStart = 10f, SizeEnd = 30f, GrowthPow = 1.6f, FadeIn = 0.02f, FadeOut = 0.55f,
            Draw = F.Draw.Fireball, Heat = 14f, HeatBias = 0.25f, VisibleRadius = 12000f, MinAngle = 0.004f,
        }, at, default, "Sm6AirburstFlash");
        F.Light(world, at, new Color(1f, 0.85f, 0.55f), 140f, 18f, 0.08f, 0.35f);

        // 2. Lingering dark-grey/black flak airburst smoke puff that hangs in the sky for 14-24 s!
        F.Burst(world, new F.Spec
        {
            Amount = 32, LifeMin = 14f, LifeMax = 24f, EmitBox = new Vector3(3.5f, 3.5f, 3.5f),
            Spread = 180f, SpeedMin = 5f, SpeedMax = 22f, Tau = 1.4f,
            Wind = F.WindVelocity(0.8f), RiseStart = 3f, RiseEnd = 1f, Swirl = 1.2f,
            SizeStart = 9f, SizeEnd = 34f, SizeRand = 0.35f, GrowthPow = 2.2f,
            FadeIn = 0.12f, FadeOut = 0.55f, Opacity = 0.92f,
            ColorStart = new Color(0.14f, 0.13f, 0.12f), ColorEnd = new Color(0.36f, 0.35f, 0.34f),
            Emission = 3.5f, EmissionDecay = 0.35f, EmissionColor = new Color(1f, 0.48f, 0.14f),
            VisibleRadius = 12000f, MinAngle = 0.004f,
        }, at, default, "Sm6AirburstSmoke");

        // 3. Outward hot warhead fragmentation sparks
        F.Burst(world, new F.Spec
        {
            Amount = 40, LifeMin = 0.6f, LifeMax = 1.6f, EmitBox = new Vector3(1.5f, 1.5f, 1.5f),
            Spread = 180f, SpeedMin = 35f, SpeedMax = 110f, Tau = 1.6f, Gravity = new Vector3(0, -9.8f, 0),
            SizeStart = 0.25f, SizeEnd = 0.10f, AlignVelocity = true, Stretch = 0.025f,
            Draw = F.Draw.Spark, Intensity = 12f, CoolTime = 0.8f, VisibleRadius = 6000f, MinAngle = 0.002f,
        }, at, default, "Sm6AirburstSparks");
    }

    private void DetachTrailsAndAudio()
    {
        Node world = GetParent();
        if (world == null) return;
        foreach (var e in new[] { _trail, _sustTrail })
        {
            if (e == null || !IsInstanceValid(e)) continue;
            Transform3D tt = e.GlobalTransform;
            e.GetParent().RemoveChild(e);
            world.AddChild(e);
            e.GlobalTransform = tt;
            e.Emitting = false;
            F.FreeAfter(e, 12f);
        }
        _trail = null;
        _sustTrail = null;
        if (_flightSfx != null && IsInstanceValid(_flightSfx))
        {
            Sfx.Detach(_flightSfx, world);
            Sfx.FadeOut(_flightSfx, 0.15f);
            _flightSfx = null;
        }
    }

    private void Resolve(string outcome)
    {
        if (_resolved) return;
        _resolved = true;
        Outcome = outcome;
        OwnerLauncher?.OnResolved(this, outcome);
        if (outcome == "hit")
        {
            if (_flightSfx != null && IsInstanceValid(_flightSfx) && GetParent() != null)
            {
                Sfx.Detach(_flightSfx, GetParent());
                Sfx.FadeOut(_flightSfx, 0.15f);
                _flightSfx = null;
            }
            _endTimer = 0.02f;
        }
        else
        {
            // Keep flying straight for 2.5-4.0 s after target is gone or missed, then self-destruct!
            _endTimer = _rng.RandfRange(2.5f, 4.0f);
        }
    }

    private static float SolveInterceptTime(Vector3 relPos, Vector3 targetVel, float interceptorSpeed)
    {
        // Solve |relPos + targetVel * t|^2 = (interceptorSpeed * t)^2 for smallest positive t
        float a = targetVel.LengthSquared() - interceptorSpeed * interceptorSpeed;
        float b = 2f * relPos.Dot(targetVel);
        float c = relPos.LengthSquared();
        float dist = Mathf.Sqrt(c);
        float maxT = dist / Mathf.Max(interceptorSpeed, 150f);
        if (Mathf.Abs(a) < 1e-3f)
            return b < -1e-3f ? Mathf.Clamp(-c / b, 0f, maxT) : maxT;
        float disc = b * b - 4f * a * c;
        if (disc < 0f) return Mathf.Clamp(maxT * 0.5f, 0f, 6f);
        float sqrtD = Mathf.Sqrt(disc);
        float t1 = (-b - sqrtD) / (2f * a);
        float t2 = (-b + sqrtD) / (2f * a);
        float best = float.MaxValue;
        if (t1 > 0.01f && t1 < best) best = t1;
        if (t2 > 0.01f && t2 < best) best = t2;
        return best < float.MaxValue ? Mathf.Min(best, 12f) : Mathf.Min(maxT, 6f);
    }

    private void Orient(Vector3 f)
    {
        if (f.LengthSquared() < 1e-6f) f = Vector3.Up;
        f = f.Normalized();
        Vector3 up = Mathf.Abs(f.Dot(Vector3.Up)) > 0.94f
            ? new Vector3(-Mathf.Sin(_psi), 0f, Mathf.Cos(_psi))
            : Vector3.Up;
        GlobalBasis = Basis.LookingAt(f, up);
    }
}

/// <summary>Spent Mk 72 booster tumbling away after stage separation until splashing into the sea.</summary>
public partial class Sm6TumblingBooster : Node3D
{
    public Vector3 Velocity;
    private float _t;
    private bool _splashed;
    private Vector3 _spin = new(2.4f, 0.8f, 1.9f);

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        _t += dt;
        if (_splashed) { if (_t > 1f) QueueFree(); return; }
        Velocity += Vector3.Down * 9.81f * dt;
        Velocity *= Mathf.Exp(-dt * 0.14f);
        GlobalPosition += Velocity * dt;
        RotateObjectLocal(Vector3.Right, _spin.X * dt);
        RotateObjectLocal(Vector3.Up, _spin.Y * dt);
        if (GlobalPosition.Y <= 0f || _t > 45f)
        {
            _splashed = true;
            _t = 0f;
            if (GlobalPosition.Y <= 0.5f)
                Splash.Water(GetParent(), new Vector3(GlobalPosition.X, 0f, GlobalPosition.Z), 0.7f);
            Visible = false;
        }
    }
}
