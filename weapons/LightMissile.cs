using System;
using Godot;
using NavalWargame.Ships;
using NavalWargame.Weapons.Damage;
using F = NavalWargame.Weapons.Fx.Fx;

namespace NavalWargame.Weapons;

/// <summary>
/// Light vertical-launch missile in flight (spec: docs/specs/light_missile_design_spec.md section 3).
///   Tube      slides up the cell axis in the cell's own frame (rides the ship's roll and pitch).
///   Climb     straight up to <see cref="LightMissileSettings.TipOverHeight"/> above the cell.
///   Tip-over  a smooth elliptical arc from vertical to level at the apex, toward the target bearing.
///   Lateral   a short level run at the apex.
///   Dive      shallow descent to the midcourse altitude, flaring out (critically damped altitude hold).
///   Midcourse level at MidcourseAltitude, pursuing the predicted intercept point.
///   Terminal  inside TerminalRange: down to the hit height; the last 400 m go straight at the aim point.
///             Close targets are dived on directly from the apex.
/// The motor burns for BurnTime (thick white trail, flame one missile length); after that only a faint thin trail.
/// Whether the shot hits is decided by the launcher (<see cref="WillHit"/>): a miss is aimed at the sea beside the
/// target. <see cref="Impact"/> reports where it ended and whether it hit the ship.
/// </summary>
public partial class LightMissile : Node3D
{
    public const float Length = 1.78f, BodyWidth = 0.178f;
    public Ship Target;
    public LightMissileSettings S = new();
    /// <summary>Launcher's roll: false = aim at the sea <see cref="MissOffset"/> away from the target.</summary>
    public bool WillHit = true;
    public Vector3 MissOffset;
    /// <summary>Where along the target the missile aims, -0.5 (stern) .. 0.5 (bow) of its length x 0.5.</summary>
    public float AimAlong;
    /// <summary>missile, point, flight direction, hit the target?</summary>
    public Action<LightMissile, Vector3, Vector3, bool> Impact;
    public Vector3 CarrierVelocity;
    /// <summary>The launch cell: while in the tube the missile moves in this node's frame.</summary>
    public Node3D TubeFrame;
    public float TubeLength = 1.9f;
    /// <summary>Flight log for checks: t, x, y, z, lateral g, phase, speed, gamma (deg).</summary>
    public System.Text.StringBuilder Log;

    public float T { get; private set; }
    public string Phase { get; private set; } = "tube";
    public Vector3 Velocity { get; private set; }
    public float Speed { get; private set; }
    public float Apex { get; private set; }

    private Vector3 _tubeStart, _tubeDir, _drift, _apexAt;
    private Transform3D _tubeLocal;
    private bool _tubeInit, _done, _inFlight, _burnt;
    private float _psi, _gamma = Mathf.Pi * 0.5f, _aLat, _gammaRate;
    private float _h0, _apexH, _runH, _thrust, _vTerm, _closest = float.MaxValue, _burnFade = 1f, _glowT;

    private Node3D _model, _ex;
    private MeshInstance3D _far, _flameOuter, _flameCore;
    private F.Emitter _trail, _core, _sparks, _thin, _glow;
    private F.FlashLight _light;
    private AudioStreamPlayer3D _flightSfx;
    private const float FarMinAngle = 0.002f;

    public static LightMissile Create(Transform3D tube)
    {
        var m = new LightMissile { Name = "LightMissile" };
        m._tubeStart = tube.Origin;
        m._tubeDir = (-tube.Basis.Z).Normalized();
        return m;
    }

    /// <summary>A missile already on its run-in (motor burnt out) at a point, heading along dir.</summary>
    public static LightMissile CreateInFlight(Vector3 at, Vector3 dir, float speed = 300f)
    {
        var m = Create(new Transform3D(Basis.LookingAt(dir, Vector3.Up), at));
        m._inFlight = true;
        m.Speed = speed;
        return m;
    }

    public override void _Ready()
    {
        if (Target != null) Ships.PartDamage.ShipPartDamage.Prewarm(Target);   // open its breakable parts before the hit
        _model = GD.Load<PackedScene>("res://assets/weapons/light_missile/light_missile.gltf").Instantiate<Node3D>();
        AddChild(_model);
        _ex = _model.FindChild("Exhaust", true, false) as Node3D;
        foreach (Node n in _model.FindChildren("*", "MeshInstance3D", true, false))
        {
            var mi = (MeshInstance3D)n;
            string nm = mi.Name;
            // body to 60 m, middle LOD to 250 m, far LOD beyond (kept at a minimum angular size)
            (float b, float e) = nm.EndsWith("Far") ? (250f, 0f) : nm.EndsWith("Mid") ? (60f, 250f) : (0f, 60f);
            mi.VisibilityRangeBegin = b;
            mi.VisibilityRangeEnd = e;
            mi.VisibilityRangeBeginMargin = mi.VisibilityRangeEndMargin = b > 100f || e > 100f ? 25f : 8f;
            mi.VisibilityRangeFadeMode = GeometryInstance3D.VisibilityRangeFadeModeEnum.Self;
            mi.CastShadow = b == 0f ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off;
            if (nm.EndsWith("Far")) _far = mi;
        }

        // Motor flame: outer plume one missile length, yellow to orange, and a short near-white core.
        _flameOuter = F.Flame(5f, new Color(1f, 0.93f, 0.7f), new Color(1f, 0.7f, 0.25f), new Color(1f, 0.35f, 0.06f), 0f);
        _flameOuter.Scale = new Vector3(0.125f, 0.125f, 1.7f);
        _ex.AddChild(_flameOuter);
        _flameCore = F.Flame(14f, new Color(1f, 0.98f, 0.92f), new Color(1f, 0.9f, 0.65f), new Color(1f, 0.65f, 0.25f), 1f);
        _flameCore.Scale = new Vector3(0.045f, 0.045f, 0.6f);
        _ex.AddChild(_flameCore);

        // Boost trail: white to pale grey, clean and thin next to the heavy missile's booster trail:
        // 0.2 m at the nozzle -> ~2.5 m, hangs 8-10 s, slightly lumpy, bends with the wind.
        _trail = F.Make(new F.Spec
        {
            Amount = 8000, LifeMin = 7.5f, LifeMax = 10f, EmitBox = new Vector3(0.08f, 0, 0), Direction = Vector3.Back, Spread = 20f,
            SpeedMin = 1f, SpeedMax = 4f, Inherit = 0.05f, Tau = 0.9f, Wind = F.WindVelocity(0.8f), RiseStart = 0.2f, RiseEnd = 0.4f, Swirl = 0.35f,
            SizeStart = 0.55f, SizeEnd = 2.7f, SizeRand = 0.3f, GrowthPow = 3f, FadeIn = 0.04f, FadeOut = 0.5f, Opacity = 0.7f,
            ColorStart = new Color(0.86f, 0.86f, 0.84f), ColorEnd = new Color(0.82f, 0.82f, 0.81f),
            Emission = 3f, EmissionDecay = 0.02f, EmissionColor = new Color(1f, 0.6f, 0.25f), Roundness = 0.5f, Translucency = 0.55f,
            VisibleRadius = 700f, MinAngle = 0.0032f, SoftDistance = 0.5f, FixedFps = 60,
        }, "LightBoostTrail");
        _ex.AddChild(_trail);
        // The trail's young puffs are smaller than the gap between them at flight speed, so right behind the
        // missile they read as beads. A dense short-lived core fills the first ~100 m until the puffs have grown.
        _core = F.Make(new F.Spec
        {
            Amount = 1800, LifeMin = 0.45f, LifeMax = 0.7f, EmitBox = new Vector3(0.05f, 0, 0), Direction = Vector3.Back, Spread = 10f,
            SpeedMin = 1f, SpeedMax = 3f, Inherit = 0.05f, Tau = 0.9f, Wind = F.WindVelocity(0.8f),
            SizeStart = 0.5f, SizeEnd = 1.3f, SizeRand = 0.2f, GrowthPow = 2f, FadeIn = 0.02f, FadeOut = 0.6f, Opacity = 0.6f,
            ColorStart = new Color(0.9f, 0.89f, 0.86f), ColorEnd = new Color(0.84f, 0.84f, 0.83f),
            Emission = 3f, EmissionDecay = 0.03f, EmissionColor = new Color(1f, 0.6f, 0.25f), Roundness = 0.5f, Translucency = 0.55f,
            VisibleRadius = 700f, MinAngle = 0.0032f, SoftDistance = 0.5f, FixedFps = 60,
        }, "LightBoostCore");
        _ex.AddChild(_core);
        _sparks = F.Make(new F.Spec
        {
            Amount = 30, LifeMin = 0.15f, LifeMax = 0.35f, EmitBox = new Vector3(0.04f, 0, 0), Direction = Vector3.Back, Spread = 14f,
            SpeedMin = 15f, SpeedMax = 35f, Inherit = 0.85f, Tau = 0.6f, Gravity = new Vector3(0, -9.8f, 0),
            SizeStart = 0.035f, SizeEnd = 0.025f, AlignVelocity = true, Stretch = 0.015f, Draw = F.Draw.Spark,
            Intensity = 8f, CoolTime = 0.3f, MinAngle = 0.0008f, VisibleRadius = 100f, FixedFps = 60,
        }, "LightSparks");
        _ex.AddChild(_sparks);
        // After burnout: a faint grey-brown haze line, 2-3 s long, readable from RTS height as a 1 px line.
        _thin = F.Make(new F.Spec
        {
            Amount = 1800, LifeMin = 2f, LifeMax = 3f, EmitBox = new Vector3(0.03f, 0, 0), Direction = Vector3.Back, Spread = 8f,
            SpeedMin = 0.5f, SpeedMax = 2f, Tau = 0.8f, Wind = F.WindVelocity(0.8f), SizeStart = 0.4f, SizeEnd = 0.8f, GrowthPow = 2f,
            FadeIn = 0.05f, FadeOut = 0.7f, Opacity = 0.2f, ColorStart = new Color(0.56f, 0.53f, 0.5f), ColorEnd = new Color(0.62f, 0.6f, 0.58f),
            VisibleRadius = 3000f, MinAngle = 0.0014f, FixedFps = 60,
        }, "LightThinTrail");
        _ex.AddChild(_thin);
        // nozzle glow: orange in the burn, dull red for a second after
        _glow = F.Make(new F.Spec
        {
            Amount = 6, LifeMin = 0.12f, LifeMax = 0.16f, EmitBox = Vector3.Zero, SpeedMin = 0f, SpeedMax = 0f, Inherit = 0f, Tau = 100f,
            SizeStart = 0.45f, SizeEnd = 0.45f, Draw = F.Draw.Glow, Intensity = 5f, CoolTime = 10f, Flicker = 0.4f,
            HotColor = new Color(1f, 0.75f, 0.4f), ColdColor = new Color(1f, 0.75f, 0.4f), MinAngle = 0.0022f, VisibleRadius = 200f, FixedFps = 60,
        }, "LightNozzleGlow");
        // rides with the nozzle: world-space glows carried on at the old velocity and floated off the path in the turn
        _glow.LocalCoords = true;
        _ex.AddChild(_glow);
        _light = new F.FlashLight
        {
            LightColor = new Color(1f, 0.75f, 0.42f), OmniRange = 12f, Peak = 9f, Hold = 0.12f, Decay = 0.3f, Steady = 4f, Flicker = 0.3f, Life = 1e9f,
            ShadowEnabled = false, OmniAttenuation = 1.3f,
        };
        _ex.AddChild(_light);
        _light.Position = new Vector3(0, 0, 0.5f);

        // thrust so that the speed reaches MaxSpeed at burnout against quadratic drag
        _vTerm = S.MaxSpeed * 1.2f;
        _thrust = _vTerm / Mathf.Max(S.BurnTime, 0.5f) * 1.199f;

        GlobalPosition = _tubeStart;
        _h0 = _tubeStart.Y + Length + 0.1f;
        Vector3 to = Target != null ? (AimPoint(0f) - _tubeStart) with { Y = 0 } : _tubeDir with { Y = 0 };
        if (to.LengthSquared() > 1f) _psi = Mathf.Atan2(to.X, -to.Z);
        float range = to.Length();
        _apexH = _h0 + S.TipOverHeight + Mathf.Clamp(range * 0.05f, 30f, Mathf.Max(S.ApexHeight - S.TipOverHeight, 30f));
        _runH = S.TerminalAltitude > 0f ? S.TerminalAltitude : Target != null ? Mathf.Clamp(Target.Beam * 0.3f, 1.2f, 5f) : 3f;
        Orient(_tubeDir);
        _flameOuter.Visible = _flameCore.Visible = false;
        _trail.Emitting = _core.Emitting = _sparks.Emitting = _glow.Emitting = true;
        _trail.ResetTrail();
        if (_inFlight)
        {
            T = S.BurnTime + 2f;
            Phase = "terminal";
            _burnt = true;
            _burnFade = 0f;
            _glowT = 10f;
            _gamma = Mathf.Asin(Mathf.Clamp(_tubeDir.Y, -1f, 1f));
            _psi = Mathf.Atan2(_tubeDir.X, -_tubeDir.Z);
            _trail.Emitting = _core.Emitting = _sparks.Emitting = _glow.Emitting = false;
            _light.QueueFree();
            _light = null;
            _thin.Emitting = true;
            Velocity = DirOf(_psi, _gamma) * Speed;
            Orient(Velocity.Normalized());
            _flightSfx = Sfx.Play(this, Sfx.LightFlight, Vector3.Zero, attach: true, fadeIn: 0.5f);
        }
    }

    private static Vector3 DirOf(float psi, float gamma) =>
        new(Mathf.Sin(psi) * Mathf.Cos(gamma), Mathf.Sin(gamma), -Mathf.Cos(psi) * Mathf.Cos(gamma));

    private static float Wrap(float a) => Mathf.PosMod(a + Mathf.Pi, Mathf.Tau) - Mathf.Pi;

    /// <summary>Nose along f with no roll: the right wing plane stays square to the heading even when f is vertical.</summary>
    private void Orient(Vector3 f)
    {
        Vector3 z = -f.Normalized();
        Vector3 r = new(Mathf.Cos(_psi), 0f, Mathf.Sin(_psi));
        Vector3 y = z.Cross(r);
        if (y.LengthSquared() < 1e-4f) y = Vector3.Up;
        y = y.Normalized();
        GlobalBasis = new Basis(y.Cross(z).Normalized(), y, z);
    }

    /// <summary>Where the missile is trying to go: the target's side at run-in height, led by the target's own
    /// movement over the time to go; for a rolled miss, the sea beside the target.</summary>
    private Vector3 AimPoint(float timeToGo)
    {
        if (Target == null || !IsInstanceValid(Target)) return GlobalPosition + DirOf(_psi, 0f) * 1000f;
        Vector3 p = Target.GlobalPosition + Target.Forward * (Target.Speed * timeToGo + AimAlong * Target.Length * 0.5f);
        if (!WillHit) return (p + MissOffset) with { Y = 0f };
        return p with { Y = Mathf.Max(_runH + Target.Heave, 0.9f) };      // never aimed into the wave tops
    }

    public override void _Process(double delta)
    {
        float left = (float)delta;
        while (left > 1e-5f && !_done)
        {
            float h = Mathf.Min(left, 0.01f);      // 10 ms sub-steps: the tip-over arc is tight
            left -= h;
            Step(h);
        }
        if (_done || !IsInstanceValid(this) || IsQueuedForDeletion()) return;
        float fd = (float)delta;
        if (_trail != null && IsInstanceValid(_trail)) _trail.Trail(fd);
        if (_core != null && IsInstanceValid(_core)) _core.Trail(fd);
        if (_sparks != null && IsInstanceValid(_sparks)) _sparks.Trail(fd);
        _thin.Trail(fd);
        if (_far != null && GetViewport().GetCamera3D() is Camera3D cam)
        {
            float k = Mathf.Max(1f, GlobalPosition.DistanceTo(cam.GlobalPosition) * FarMinAngle / BodyWidth);
            _far.Scale = new Vector3(k, k, Mathf.Min(k, 4f));
        }
    }

    private void Step(float dt)
    {
        T += dt;
        if (Phase == "tube")
        {
            float s = 0.5f * _thrust * T * T;
            Speed = _thrust * T;
            if (TubeFrame != null && IsInstanceValid(TubeFrame))
            {
                if (!_tubeInit)
                {
                    _tubeInit = true;
                    _tubeLocal = TubeFrame.GlobalTransform.AffineInverse() * new Transform3D(Basis.LookingAt(_tubeDir, Mathf.Abs(_tubeDir.Y) > 0.9f ? Vector3.Forward : Vector3.Up), _tubeStart);
                }
                Transform3D cur = TubeFrame.GlobalTransform * _tubeLocal;
                _tubeDir = (-cur.Basis.Z).Normalized();
                _tubeStart = cur.Origin;
            }
            else
                _tubeStart += CarrierVelocity * dt;
            Velocity = _tubeDir * Speed + CarrierVelocity;
            GlobalPosition = _tubeStart + _tubeDir * s;
            Orient(_tubeDir);
            if (s >= TubeLength)
            {
                Phase = "climb";
                _drift = CarrierVelocity;
                _gamma = Mathf.Asin(Mathf.Clamp(_tubeDir.Y, -1f, 1f));
                _flameOuter.Visible = _flameCore.Visible = true;
                _flightSfx = Sfx.Play(this, Sfx.LightFlight, Vector3.Zero, attach: true, fadeIn: 0.4f);
            }
            return;
        }

        // ---------------------------------------------------------------- propulsion
        if (T < S.BurnTime) Speed += _thrust * (1f - Speed * Speed / (_vTerm * _vTerm)) * dt;
        else Speed += (S.CoastSpeed - Speed) * dt / Mathf.Max(S.SlowdownTime, 0.5f);

        Vector3 pos = GlobalPosition;
        float h = pos.Y;
        Apex = Mathf.Max(Apex, h);
        Vector3 aim0 = AimPoint(0f);
        float distH = new Vector2(aim0.X - pos.X, aim0.Z - pos.Z).Length();
        Vector3 aim = AimPoint(distH / Mathf.Max(Speed, 80f));
        Vector3 to = (aim - pos) with { Y = 0 };
        distH = to.Length();

        // ---------------------------------------------------------------- heading: pursue the predicted intercept
        float aLimit = S.MaxTurnG * G;
        float aCmd = 0f;
        if (Phase != "climb" && distH > 60f)
            aCmd = Wrap(Mathf.Atan2(to.X, -to.Z) - _psi) * Speed / 0.9f;
        else if (Phase == "climb" && distH > 1f)
            _psi = Mathf.Atan2(to.X, -to.Z);        // still vertical: the heading only picks the tip-over plane
        aCmd = Mathf.Clamp(aCmd, -aLimit, aLimit);
        _aLat = Mathf.MoveToward(_aLat, aCmd, aLimit / 0.35f * dt);
        _psi += _aLat / Mathf.Max(Speed * Mathf.Max(Mathf.Cos(_gamma), 0.3f), 30f) * dt;

        // ---------------------------------------------------------------- pitch
        float gLos = Mathf.Atan2(aim.Y - h, Mathf.Max(distH, 1f));
        float dive = Mathf.DegToRad(S.DiveAngle);
        float gammaCmd = _gamma, lag = 0.08f, gMax = 60f;
        if (Phase == "climb")
        {
            if (h - _h0 >= S.TipOverHeight) Phase = "tip";
        }
        if (Phase == "tip")
        {
            // elliptical arc: vertical at the tip-over height, level at the apex ~1.8 x further downrange than up
            float b = Mathf.Max(_apexH - (_h0 + S.TipOverHeight), 10f), a = b * 1.8f;
            float sn = Mathf.Clamp((h - _h0 - S.TipOverHeight) / b, 0f, 1f);
            gammaCmd = Mathf.Atan2(b * Mathf.Sqrt(1f - sn * sn), a * Mathf.Max(sn, 1e-3f));
            if (gammaCmd < Mathf.DegToRad(4f) || gLos < -gammaCmd - dive) { Phase = "lateral"; _apexAt = pos; }
        }
        else if (Phase == "lateral")
        {
            gammaCmd = 0f;
            lag = 0.25f;
            float run = Mathf.Clamp(distH * 0.04f, 30f, 130f);
            if ((pos - _apexAt).Length() > run || gLos < -dive * 0.6f) Phase = "dive";
        }
        if (Phase == "dive" || Phase == "midcourse" || Phase == "terminal")
        {
            // critically damped glide onto the run-in height, never steeper than the dive angle
            // midcourse altitude until the terminal range, then down to the hit height
            float hT = distH > S.TerminalRange ? Mathf.Max(S.MidcourseAltitude, _runH) : _runH;
            float hold = Mathf.Clamp(Mathf.Atan2(hT - h, Speed * 1.3f), -dive, Mathf.DegToRad(6f));
            // close in (or when the target is nearer than the glide can reach): straight down the line of sight
            bool direct = distH < 400f || gLos < -dive * 0.8f;
            gammaCmd = direct ? gLos : hold;
            lag = 0.3f;
            gMax = direct ? 25f : 10f;
            if (Phase == "dive" && Mathf.Abs(h - hT) < 1.5f) Phase = "midcourse";
            if (Phase == "midcourse" && distH <= S.TerminalRange) Phase = "terminal";
        }
        float gRate = (gammaCmd - _gamma) / lag;
        float gRateMax = gMax * G / Mathf.Max(Speed, 30f);
        gRate = Mathf.Clamp(gRate, -gRateMax, gRateMax);
        _gammaRate = Mathf.MoveToward(_gammaRate, gRate, gRateMax / 0.12f * dt);
        _gamma += _gammaRate * dt;

        Velocity = DirOf(_psi, _gamma) * Speed;
        _drift *= Mathf.Exp(-dt / 0.8f);            // the ship's own speed bleeds off in the first second
        Vector3 prev = pos;
        pos += (Velocity + _drift) * dt;
        GlobalPosition = pos;
        Orient(Velocity);
        Log?.AppendLine($"{T:0.000},{pos.X:0.00},{pos.Y:0.00},{pos.Z:0.00},{_aLat / G:0.000},{Phase},{Speed:0.0},{Mathf.RadToDeg(_gamma):0.0}");

        UpdateFx(dt);

        // ---------------------------------------------------------------- hit / miss
        if (Target != null && IsInstanceValid(Target))
        {
            float d = pos.DistanceTo(Target.GlobalPosition);
            if (d < Target.Length * 0.6f + 40f)
            {
                Vector3 seg = pos - prev;
                var hit = HullProbe.Ray(Target, prev, seg, seg.Length() + 0.3f);
                if (hit.Ok) { Finish(hit.Point - Velocity.Normalized() * 0.3f, Velocity.Normalized(), true); return; }
                if (WillHit)
                {
                    // rolled a hit but slid past the plating (a wave lifted a small boat, a gap between masts):
                    // it still counts, at the closest point
                    float da = pos.DistanceTo(aim0);
                    if (da > _closest + 0.05f && _closest < Mathf.Max(Target.Beam, 6f)) { Finish(prev, Velocity.Normalized(), true); return; }
                    _closest = Mathf.Min(_closest, da);
                }
            }
        }
        if (T > 0.5f && World.TerrainWorld.SegmentHitsLand(prev, pos, out Vector3 landHit))
        {
            Explosion.At(GetParent(), landHit, Velocity.Normalized(), null, size: 0.3f, onLand: true);
            Action<LightMissile, Vector3, Vector3, bool> keep = Impact;
            Impact = null;
            Finish(landHit, Velocity.Normalized(), false);
            Impact = keep;
            return;
        }
        if (pos.Y < 0.2f && T > 1f) Finish(new Vector3(pos.X, 0f, pos.Z), Velocity.Normalized(), false);
        else if (T > 90f) Finish(pos, Velocity.Normalized(), false);
    }

    public const float G = 9.81f;

    private void UpdateFx(float dt)
    {
        if (_burnt)
        {
            // dull red nozzle for a second after burnout
            if (_glowT < 1f && _glow != null)
            {
                _glowT += dt;
                float k = Mathf.Clamp(1f - _glowT, 0f, 1f);
                _glow.DrawMat.SetShaderParameter("intensity", 1.6f * k);
                _glow.DrawMat.SetShaderParameter("hot_color", new Color(1f, 0.3f, 0.1f));
                _glow.DrawMat.SetShaderParameter("cold_color", new Color(1f, 0.3f, 0.1f));
                if (k <= 0f) _glow.Emitting = false;
            }
            return;
        }
        if (T > S.BurnTime - 0.15f)
        {
            _burnFade = Mathf.Max(0f, _burnFade - dt / 0.15f);
            foreach (var f in new[] { _flameOuter, _flameCore })
                ((ShaderMaterial)f.MaterialOverride).SetShaderParameter("throttle", _burnFade);
            if (_light != null) _light.Steady = 4f * _burnFade;
            if (_burnFade <= 0f)
            {
                _burnt = true;
                _trail.Emitting = _core.Emitting = _sparks.Emitting = false;
                _flameOuter.Visible = _flameCore.Visible = false;
                _light?.QueueFree();
                _light = null;
                _thin.Emitting = true;
                GD.Print($"LightMissile burnout t={T:0.00} alt={GlobalPosition.Y:0.0} speed={Speed:0} apex={Apex:0.0} downrange={(GlobalPosition - _tubeStart).Length():0}");
            }
        }
        else if (_sparks.Emitting && T > 0.6f) _sparks.Emitting = false;      // sparks at ignition only
    }

    private void Finish(Vector3 at, Vector3 dir, bool hit)
    {
        _done = true;
        GD.Print($"LightMissile {(hit ? "HIT" : "splash")} t={T:0.00} at {at} apex={Apex:0.0} speed={Speed:0}");
        // the trails stay in the world to fade
        Node world = GetParent();
        foreach (var e in new[] { _trail, _thin })
        {
            if (e == null || !IsInstanceValid(e)) continue;
            Transform3D tt = e.GlobalTransform;
            e.GetParent().RemoveChild(e);
            world.AddChild(e);
            e.GlobalTransform = tt;
            e.Emitting = false;
            F.FreeAfter(e, e == _trail ? 11f : 3.5f);
        }
        if (_flightSfx != null) { Sfx.Detach(_flightSfx, world); Sfx.FadeOut(_flightSfx, 0.1f); }
        Impact?.Invoke(this, at, dir, hit);
        QueueFree();
    }
}
