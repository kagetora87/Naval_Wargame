using System;
using System.Collections.Generic;
using Godot;
using NavalWargame.Sensors.Emcon;
using NavalWargame.Sensors.Radar;
using NavalWargame.Ships;
using NavalWargame.Ships.Vision;
using F = NavalWargame.Weapons.Fx.Fx;

namespace NavalWargame.Weapons.Decoys;

/// <summary>
/// Airborne expendable RF decoy (MALD) or One-Way Attack (OWA) saturation drone.
/// Implements <see cref="IThreat"/> so Aegis SM-6, SeaRAM, CIWS, and Unit Doctrine evaluate it
/// alongside conventional AShMs, registers a <see cref="RadarEcho"/> (with emulated RCS for MALD),
/// and radiates in <see cref="EmitterRegistry"/> while its RF signature emulator is active.
/// </summary>
public partial class DecoyDrone : Node3D, IThreat
{
    public static readonly List<DecoyDrone> All = new();

    public string SettingsPath = DecoyDroneSettings.OwaDronePath;
    public DecoyDroneSettings SettingsOverride;
    public DecoyDroneSettings Settings => SettingsOverride ?? DecoyDroneSettings.Load(SettingsPath);

    public int LaunchSide = -1;
    public Ship LauncherShip;
    public Ship Target;
    /// <summary>Optional fixed ground/pad aimpoint for GPS/INS OWA counter-battery strikes (never tracks moving targets).</summary>
    public Vector3? GroundTargetPoint;
    public readonly List<Vector3> Waypoints = new();
    public Vector3 CruiseDirection = Vector3.Forward;
    public float? CruiseAltitudeOverride;

    public float Speed { get; private set; }
    public Vector3 Velocity { get; private set; }
    public float Flown { get; private set; }
    public float T { get; private set; }
    public string Outcome { get; private set; }
    public RadarEcho Echo { get; private set; }
    public Action<DecoyDrone, Vector3, bool> Impact;

    /// <summary>True while this vehicle is actively radiating an RF signature emulator (MALD).</summary>
    public bool EmittingRfEmulator =>
        ThreatAlive && Settings != null && Settings.IsDecoy && Settings.EmulatedCrossSectionM2 > 0f && Settings.EmulatorPowerKw > 0f;

    // ---- IThreat
    public Vector3 ThreatPosition => GlobalPosition;
    public Vector3 ThreatVelocity => Velocity;
    public Ship ThreatTarget => Seduced ? null : Target;
    public Ship ThreatLauncher => LauncherShip;
    public int ThreatSide => LaunchSide;
    public string SeekerType => Settings != null && Settings.IsDecoy ? "None" : "EO-IR";
    public bool SeekerActive => ThreatAlive && Settings != null && !Settings.IsDecoy && Target != null;
    public bool ThreatAlive => IsInstanceValid(this) && !_done && IsInsideTree() && !IsQueuedForDeletion();
    public bool Seduced => false;
    public bool Seduce(IDecoy decoy) => false;

    public bool SeekerSees(Vector3 point)
    {
        if (!SeekerActive) return false;
        Vector3 rel = point - GlobalPosition;
        float d = rel.Length();
        if (d > 4000f) return false;
        if (d < 1f) return true;
        Vector3 nose = Velocity.LengthSquared() > 1f ? Velocity.Normalized() : -GlobalBasis.Z;
        return nose.AngleTo(rel / d) <= Mathf.DegToRad(30f);
    }

    private float _psi;
    private int _wp;
    private bool _done;
    private bool _ditching;
    private float _wingDeploy01;
    private Node3D _model;
    private Node3D _wingL, _wingR, _exhaustNode, _propeller, _booster;
    private Quaternion _wingRestL = Quaternion.Identity, _wingRestR = Quaternion.Identity;
    private readonly List<MeshInstance3D> _farMeshes = new();
    private F.Emitter _trail;
    private AudioStreamPlayer3D _flightSfx;
    private const float FarMinAngle = 0.002f, BodyWidth = 0.28f;

    /// <summary>When false (default for air-launched MALD), wings unfold from folded carriage over 0.6 s after launch.</summary>
    public bool StartWithWingsDeployed;

    public override void _EnterTree()
    {
        if (!All.Contains(this)) All.Add(this);
        ThreatPicture.Register(this);
        EmitterRegistry.Invalidate();
    }

    public override void _ExitTree()
    {
        All.Remove(this);
        ThreatPicture.Unregister(this);
        EmitterRegistry.Invalidate();
    }

    public override void _Ready()
    {
        var s = Settings;
        Speed = Mathf.Max(s.CruiseSpeedMps, 20f);

        Vector3 initDir = CruiseDirection with { Y = 0f };
        if (Waypoints.Count > 0)
        {
            Vector3 toWp = (Waypoints[0] - GlobalPosition) with { Y = 0f };
            if (toWp.LengthSquared() > 1f) initDir = toWp;
        }
        else if (Target != null && IsInstanceValid(Target))
        {
            Vector3 toT = (Target.GlobalPosition - GlobalPosition) with { Y = 0f };
            if (toT.LengthSquared() > 1f) initDir = toT;
        }
        if (initDir.LengthSquared() < 1e-4f) initDir = Vector3.Forward;
        initDir = initDir.Normalized();
        _psi = Mathf.Atan2(initDir.X, -initDir.Z);
        Velocity = initDir * Speed;
        Orient(initDir);

        // Attach RadarEcho with emulated RCS (MALD) or actual small RCS (OWA drone)
        float echoRcs = s.IsDecoy && s.EmulatedCrossSectionM2 > 0f
            ? s.EmulatedCrossSectionM2
            : Mathf.Max(s.ActualCrossSectionM2, 0.005f);
        var echoSet = new RadarEchoSettings
        {
            DisplayName = $"{s.ShortName} · Echo",
            ContactName = s.IsDecoy ? "MALD RF Decoy" : "OWA Drone",
            CrossSection = echoRcs,
            BowOnFactor = 0.85f,
            Height = Mathf.Max(CruiseAltitudeOverride ?? s.CruiseAltitudeM, 5f),
            TypicalSpeed = Speed,
            GrowTime = 0f,
        };
        Echo = RadarEcho.Attach(this, echoSet, null, LaunchSide);

        if (DisplayServer.GetName() != "headless")
            BuildVisuals(s);

        EmitterRegistry.Invalidate();
    }

    /// <summary>
    /// Apparent radar cross-section (m^2) seen by an observer at <paramref name="observerPos"/>.
    /// </summary>
    public float EffectiveRcsFor(Vector3 observerPos, bool visualOrIrSight = false)
    {
        float rangeKm = new Vector2(GlobalPosition.X - observerPos.X, GlobalPosition.Z - observerPos.Z).Length() / 1000f;
        return Settings.EffectiveRcsAtRange(rangeKm, visualOrIrSight, out _);
    }

    /// <summary>
    /// True when this vehicle is an RF decoy (MALD) and <paramref name="observer"/> has discriminated it
    /// via close-in range (&lt;= <see cref="DecoyDroneSettings.DiscriminateRangeKm"/>) or visual/IR sight.
    /// </summary>
    public bool IsDiscriminatedBy(Ship observer)
    {
        var s = Settings;
        if (s == null || !s.IsDecoy) return false;
        if (observer == null || !IsInstanceValid(observer) || observer.Sunk) return false;

        float distM = new Vector2(GlobalPosition.X - observer.GlobalPosition.X, GlobalPosition.Z - observer.GlobalPosition.Z).Length();
        float rangeKm = distM / 1000f;

        bool visualOrIr = false;
        var vis = observer.GetNodeOrNull<ShipVision>("Vision");
        if (vis?.Settings is { } vs)
        {
            float visR = vs.LookoutRange > 0f ? World.Conditions.VisualRange(vs.LookoutRange * 1000f, Mathf.Max(GlobalPosition.Y, 5f)) : 0f;
            float irR = vs.InfraredRange > 0f ? vs.InfraredRange * 1000f * World.Conditions.InfraredShare : 0f;
            float maxOptical = Mathf.Max(visR, irR);
            if (maxOptical > 0f && distM <= maxOptical * 0.6f)
            {
                var vr = VisionRules.Load();
                if (distM <= vr.Horizon(Mathf.Max(vs.LookoutHeight, 12f), Mathf.Max(GlobalPosition.Y, 5f), SightBy.Lookout)
                    && !(vr.LandBlocks && Sight.LandBetween(vr, observer, observer.GlobalPosition with { Y = 0f }, vs.LookoutHeight, GlobalPosition with { Y = 0f }, GlobalPosition.Y)))
                    visualOrIr = true;
            }
        }

        s.EffectiveRcsAtRange(rangeKm, visualOrIr, out bool discriminated);
        return discriminated;
    }

    public bool Destroy(Vector3 at)
    {
        if (!ThreatAlive) return false;
        Node world = GetParent();
        if (world != null && DisplayServer.GetName() != "headless")
        {
            Sfx.Play(world, Sfx.LightDetonation, at);
            F.Burst(world, new F.Spec
            {
                Amount = 14, LifeMin = 0.35f, LifeMax = 0.8f, EmitBox = new Vector3(1.0f, 1.0f, 1.0f),
                Spread = 180f, SpeedMin = 6f, SpeedMax = 24f, Tau = 0.5f,
                SizeStart = 3.5f, SizeEnd = 12f, Draw = F.Draw.Fireball,
                Heat = 10f, HeatBias = 0.2f, VisibleRadius = 5000f, MinAngle = 0.003f,
            }, at);
        }
        Finish("destroyed", hitShip: false, at);
        return true;
    }

    public override void _Process(double delta)
    {
        if (_done) return;
        float left = (float)delta;
        while (left > 1e-5f && !_done)
        {
            float h = Mathf.Min(left, 0.05f);
            left -= h;
            Step(h);
        }
        if (!IsInstanceValid(this) || IsQueuedForDeletion()) return;
        if (_trail != null && IsInstanceValid(_trail))
            _trail.Trail((float)delta);
        UpdateVisuals((float)delta);
    }

    private void Step(float dt)
    {
        T += dt;
        var s = Settings;
        Speed = Mathf.Max(s.CruiseSpeedMps, 20f);
        float targetAlt = CruiseAltitudeOverride ?? s.CruiseAltitudeM;

        Vector3 aimDir = DirOf(_psi);
        bool haveTarget = Target != null && IsInstanceValid(Target) && !Target.Sunk && Target.IsInsideTree();

        if (_wp < Waypoints.Count)
        {
            Vector3 toWp = (Waypoints[_wp] - GlobalPosition) with { Y = 0f };
            float dWp = toWp.Length();
            if (dWp < Mathf.Max(Speed * 2.5f, 180f))
            {
                _wp++;
            }
            else if (dWp > 1f)
            {
                aimDir = toWp / dWp;
            }
        }
        else if (haveTarget)
        {
            Vector3 toT = (Target.GlobalPosition - GlobalPosition) with { Y = 0f };
            float dT = toT.Length();
            if (dT > 1f) aimDir = toT / dT;

            if (!s.IsDecoy && s.DiveStartDistanceM > 0f && dT <= s.DiveStartDistanceM)
            {
                float frac = Mathf.Clamp(1f - dT / s.DiveStartDistanceM, 0f, 1f);
                targetAlt = Mathf.Lerp(targetAlt, s.TerminalAltitudeM, frac);
            }

            // OWA kinetic/explosive impact on target ship (MALD has zero warhead and never detonates)
            if (!s.IsDecoy && dT <= Mathf.Max(Target.Beam * 0.65f, 16f) && GlobalPosition.Y <= 28f)
            {
                Node world = GetParent();
                var wh = s.BuildWarhead();
                if (world != null && wh != null)
                    Explosion.At(world, GlobalPosition, Velocity.Normalized(), Target, size: 0.42f, warhead: wh);
                Finish("hit", hitShip: true, GlobalPosition);
                return;
            }
        }
        else if (!s.IsDecoy && GroundTargetPoint is Vector3 gp)
        {
            Vector3 toG = (gp - GlobalPosition) with { Y = 0f };
            float dG = toG.Length();
            if (dG > 1f) aimDir = toG / dG;

            if (s.DiveStartDistanceM > 0f && dG <= s.DiveStartDistanceM)
            {
                float frac = Mathf.Clamp(1f - dG / s.DiveStartDistanceM, 0f, 1f);
                targetAlt = Mathf.Lerp(targetAlt, Mathf.Max(gp.Y, s.TerminalAltitudeM), frac);
            }

            if (dG <= 35f)
            {
                Vector3 impactAt = new(gp.X, Mathf.Max(gp.Y, 0f), gp.Z);
                TriggerLandImpact(impactAt, s);
                Finish("pad_impact", hitShip: false, impactAt);
                return;
            }
        }

        float desiredPsi = Mathf.Atan2(aimDir.X, -aimDir.Z);
        float err = WrapRad(desiredPsi - _psi);
        float maxTurn = Mathf.DegToRad(Mathf.Max(s.TurnRateDegPerSec, 5f)) * dt;
        _psi += Mathf.Clamp(err, -maxTurn, maxTurn);

        Vector3 horizDir = DirOf(_psi);
        float climbRate;
        if (_ditching)
        {
            climbRate = -Mathf.Max(Speed * 0.22f, 22f);
        }
        else
        {
            float dy = targetAlt - GlobalPosition.Y;
            climbRate = Mathf.Clamp(dy * 0.45f, -Speed * 0.35f, Speed * 0.25f);
        }
        Velocity = new Vector3(horizDir.X * Speed, climbRate, horizDir.Z * Speed);

        Vector3 prevPos = GlobalPosition;
        Vector3 nextPos = prevPos + Velocity * dt;
        if (!_ditching && nextPos.Y < 2f) nextPos.Y = 2f;
        GlobalPosition = nextPos;
        Flown += Speed * dt;
        Orient(Velocity.Normalized());

        if (T > 0.5f && World.TerrainWorld.SegmentHitsLand(prevPos, nextPos, out Vector3 landHit))
        {
            TriggerLandImpact(landHit, s);
            Finish("land", hitShip: false, landHit);
            return;
        }
        if (_ditching && GlobalPosition.Y <= 0.4f)
        {
            TriggerWaterImpact(GlobalPosition with { Y = 0f }, s);
            Finish("fuel", hitShip: false, GlobalPosition with { Y = 0f });
            return;
        }
        if (!_ditching && Flown >= Mathf.Max(s.MaxRangeKm, 5f) * 1000f)
        {
            _ditching = true;
            if (_flightSfx != null && IsInstanceValid(_flightSfx)) _flightSfx.Stop();
        }
    }

    private void TriggerLandImpact(Vector3 at, DecoyDroneSettings s)
    {
        if (DisplayServer.GetName() == "headless" || GetParent() is not Node world) return;
        Vector3 dir = Velocity.LengthSquared() > 1f ? Velocity.Normalized() : Vector3.Forward;
        float size = s.IsDecoy ? 0.24f : 0.38f;
        Explosion.At(world, at, dir, null, size: size, onLand: true);
        Sfx.Play(world, Sfx.LightDetonation, at);
    }

    private void TriggerWaterImpact(Vector3 at, DecoyDroneSettings s)
    {
        if (DisplayServer.GetName() == "headless" || GetParent() is not Node world) return;
        Splash.Water(world, at, s.IsDecoy ? 0.28f : 0.35f);
        Sfx.Play(world, Sfx.WaterSplash, at);
    }

    private void Finish(string outcome, bool hitShip, Vector3 at)
    {
        if (_done) return;
        _done = true;
        Outcome = outcome;
        ThreatPicture.Unregister(this);
        EmitterRegistry.Invalidate();
        Impact?.Invoke(this, at, hitShip);

        if (_flightSfx != null && IsInstanceValid(_flightSfx))
            _flightSfx.Stop();

        if (_trail != null && IsInstanceValid(_trail))
        {
            Node world = GetParent();
            if (world != null)
            {
                Transform3D tt = _trail.GlobalTransform;
                _trail.GetParent().RemoveChild(_trail);
                world.AddChild(_trail);
                _trail.GlobalTransform = tt;
                _trail.Emitting = false;
                F.FreeAfter(_trail, 8f);
            }
            _trail = null;
        }
        QueueFree();
    }

    private void BuildVisuals(DecoyDroneSettings s)
    {
        bool loadedModel = false;
        if (!string.IsNullOrEmpty(s.ModelPath) && ResourceLoader.Exists(s.ModelPath)
            && GD.Load<PackedScene>(s.ModelPath) is PackedScene ps)
        {
            _model = ps.Instantiate<Node3D>();
            AddChild(_model);
            loadedModel = true;

            _wingL = _model.FindChild("Wing_L", true, false) as Node3D;
            _wingR = _model.FindChild("Wing_R", true, false) as Node3D;
            _exhaustNode = (_model.FindChild("Exhaust_Jet", true, false)
                ?? _model.FindChild("Exhaust_Engine", true, false)) as Node3D;
            _propeller = _model.FindChild("Propeller", true, false) as Node3D;
            _booster = _model.FindChild("Booster_RATO", true, false) as Node3D;
            _wingRestL = _wingL?.Quaternion ?? Quaternion.Identity;
            _wingRestR = _wingR?.Quaternion ?? Quaternion.Identity;
            _wingDeploy01 = StartWithWingsDeployed ? 1f : 0f;
            SetWings(_wingDeploy01);

            foreach (Node n in _model.FindChildren("*", "MeshInstance3D", true, false))
            {
                var mi = (MeshInstance3D)n;
                bool far = mi.Name.ToString().EndsWith("Far");
                if (far) _farMeshes.Add(mi);
                mi.VisibilityRangeBegin = far ? 500f : 0f;
                mi.VisibilityRangeEnd = far ? 0f : 500f;
                mi.VisibilityRangeBeginMargin = mi.VisibilityRangeEndMargin = 40f;
                mi.VisibilityRangeFadeMode = GeometryInstance3D.VisibilityRangeFadeModeEnum.Self;
                mi.CastShadow = far ? GeometryInstance3D.ShadowCastingSetting.Off : GeometryInstance3D.ShadowCastingSetting.On;
            }
        }

        if (!loadedModel)
            BuildProceduralAirframe(s);

        Node3D exhaustParent = _exhaustNode ?? (Node3D)this;
        Vector3 exhaustLocal = _exhaustNode != null ? Vector3.Zero : new Vector3(0f, 0f, 1.5f);

        // Micro-turbojet exhaust trail
        _trail = F.Make(new F.Spec
        {
            Amount = 220, LifeMin = 1.6f, LifeMax = 2.6f, EmitBox = new Vector3(0.05f, 0f, 0f),
            Direction = Vector3.Back, Spread = 6f, SpeedMin = 1f, SpeedMax = 2.5f, Tau = 0.8f,
            Wind = F.WindVelocity(0.8f), SizeStart = 0.22f, SizeEnd = 1.2f, GrowthPow = 1.8f,
            FadeIn = 0.04f, FadeOut = 0.7f, Opacity = s.IsDecoy ? 0.28f : 0.16f,
            ColorStart = new Color(0.82f, 0.83f, 0.84f), ColorEnd = new Color(0.76f, 0.77f, 0.78f),
            VisibleRadius = 2500f, MinAngle = 0.0014f, FixedFps = 60,
        }, "DecoyDroneTrail");
        _trail.Position = exhaustLocal;
        exhaustParent.AddChild(_trail);
        _trail.Emitting = true;
        _trail.ResetTrail();

        // Launch ignition puff + sound + looping flight audio
        if (GetParent() is Node world)
        {
            Vector3 exWorld = _exhaustNode != null ? _exhaustNode.GlobalPosition : GlobalPosition;
            Sfx.Play(world, s.IsDecoy ? Sfx.MaldLaunch : Sfx.LightLaunch, exWorld);
            F.Burst(world, new F.Spec
            {
                Amount = 10, LifeMin = 0.4f, LifeMax = 0.9f, EmitBox = new Vector3(0.12f, 0.12f, 0.12f),
                Direction = Vector3.Back, Spread = 24f, SpeedMin = 4f, SpeedMax = 12f, Tau = 0.3f,
                SizeStart = 0.35f, SizeEnd = 1.8f, Opacity = 0.48f,
                ColorStart = new Color(0.92f, 0.92f, 0.90f), ColorEnd = new Color(0.76f, 0.78f, 0.80f),
                VisibleRadius = 1500f,
            }, exWorld);
            F.Light(world, exWorld, new Color(1f, 0.78f, 0.45f), 4f, 8f, 0.05f, 0.18f);
        }
        _flightSfx = Sfx.Play(exhaustParent, s.IsDecoy ? Sfx.MaldFlight : Sfx.LightFlight, exhaustLocal, attach: true, fadeIn: 0.25f);
    }

    private void SetWings(float deploy01)
    {
        float folded = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp(deploy01, 0f, 1f));
        // Per mald_design_spec.md: exported deployed (0°); fold flush aft around Godot +Y (Wing_L: +82°, Wing_R: -82°)
        if (_wingL != null) _wingL.Quaternion = _wingRestL * new Quaternion(Vector3.Up, Mathf.DegToRad(82f) * folded);
        if (_wingR != null) _wingR.Quaternion = _wingRestR * new Quaternion(Vector3.Up, Mathf.DegToRad(-82f) * folded);
    }

    private void UpdateVisuals(float dt)
    {
        if (DisplayServer.GetName() == "headless") return;
        if (_wingDeploy01 < 1f && (_wingL != null || _wingR != null))
        {
            _wingDeploy01 = Mathf.Min(_wingDeploy01 + dt / 0.6f, 1f);
            SetWings(_wingDeploy01);
        }
        if (_propeller != null && IsInstanceValid(_propeller))
            _propeller.RotateZ(Mathf.DegToRad(2400f * dt));
        if (_booster != null && IsInstanceValid(_booster) && _booster.Visible && T > 1.5f)
            _booster.Visible = false;
        if (_farMeshes.Count > 0 && GetViewport()?.GetCamera3D() is Camera3D cam)
        {
            float d = GlobalPosition.DistanceTo(cam.GlobalPosition);
            float s = Mathf.Max(1f, d * FarMinAngle / BodyWidth);
            var scale = new Vector3(s, s, s);
            foreach (var fm in _farMeshes)
                if (IsInstanceValid(fm)) fm.Scale = scale;
        }
    }

    private void BuildProceduralAirframe(DecoyDroneSettings s)
    {
        var mat = new StandardMaterial3D
        {
            AlbedoColor = s.IsDecoy ? new Color(0.72f, 0.75f, 0.78f) : new Color(0.32f, 0.34f, 0.30f),
            Roughness = 0.65f,
        };
        var body = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = s.IsDecoy ? new Vector3(0.28f, 0.28f, 2.8f) : new Vector3(0.35f, 0.30f, 3.2f) },
            MaterialOverride = mat,
        };
        var wing = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = s.IsDecoy ? new Vector3(1.8f, 0.06f, 0.45f) : new Vector3(2.5f, 0.08f, 1.4f) },
            MaterialOverride = mat,
            Position = new Vector3(0f, 0f, 0.25f),
        };
        AddChild(body);
        AddChild(wing);
    }

    private void Orient(Vector3 forward)
    {
        if (forward.LengthSquared() < 1e-6f) forward = Vector3.Forward;
        Vector3 up = Mathf.Abs(forward.Y) > 0.96f ? Vector3.Right : Vector3.Up;
        GlobalBasis = Basis.LookingAt(forward.Normalized(), up);
    }

    private static Vector3 DirOf(float psi) => new(Mathf.Sin(psi), 0f, -Mathf.Cos(psi));
    private static float WrapRad(float a) => Mathf.PosMod(a + Mathf.Pi, Mathf.Tau) - Mathf.Pi;
}
