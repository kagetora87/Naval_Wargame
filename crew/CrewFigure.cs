using System;
using System.Collections.Generic;
using Godot;
using NavalWargame.Ships;
using NavalWargame.Water;

namespace NavalWargame.Crew;

/// <summary>
/// One crew figure (assets/crew/crew.gltf, spec docs/specs/crew_mg_design_spec.md): a skinned 'toy sailor' posed
/// procedurally. Each pose is a set of bone rotations given in the figure's own axes (X right, Y up, the figure faces
/// -Z) relative to the parent bone's rest, blended by 0-1 controls:
///   idle   arms hang, slow sway, head turns          walk   stride locked to distance walked (no foot slide)
///   gun    hands on the spade grips (GunElev01 follows the barrel), Recoil() shakes it
///   duck   bent low behind the gun                   flail  windmilling arms and kicking legs while thrown
///   float  on the back in the lifejacket, arms out
/// States: on deck (Idle / Walk / Gunner, a child of the ship model so it heaves with it), Thrown (top level,
/// ballistic, tumbling), Floating (bobbing on the sea, left behind by the ship), Down (lying on the deck), Gone.
/// FaceIndex (0-7) picks the face and skin tile of the atlas (instance shader parameter).
/// </summary>
public partial class CrewFigure : Node3D
{
    public const string ModelPath = "res://assets/crew/crew.gltf";
    public enum State { Idle, Walk, Gunner, Thrown, Floating, Down, Gone }

    public State Mode { get; private set; } = State.Idle;
    public int FaceIndex;
    public Ship Ship;
    public Ocean Ocean;
    public CrewSettings Settings;
    /// <summary>Barrel elevation of the gun this figure mans, 0 = lowest .. 1 = highest.</summary>
    public float GunElev01 = 0.3f;
    /// <summary>Set by ShipCrew: the machine gun this figure mans (null for deck crew).</summary>
    public Weapons.Mg.MachineGun Gun;
    /// <summary>When true, raises and waves both arms in an airfield marshaling/signalman pose.</summary>
    public bool IsSignaling;
    /// <summary>Standing rider on a jet ski (planing craft): crouched, leaning forward, hands on the bars.</summary>
    public bool Riding;
    /// <summary>Hull roll the rider leans with (deg, same sign as the craft's Z rotation); the rider leans a bit further.</summary>
    public float RideLean;
    /// <summary>Optional walk speed multiplier (e.g., briskly clearing an active runway).</summary>
    public float WalkSpeedScale = 1f;
    public bool AtStation => Mode == State.Gunner;
    public bool OnDeck => Mode is State.Idle or State.Walk or State.Gunner;
    public event Action<CrewFigure> Lost;

    private Skeleton3D _sk;
    private MeshInstance3D _mesh;
    private readonly Dictionary<string, int> _bone = new();
    private readonly Dictionary<int, Basis> _restG = new();       // global rest basis per bone (skeleton space)
    /// <summary>Hip to sole (m) and the leg swing each way (deg) while walking: one full stride cycle (two steps)
    /// covers 4 L sin A of deck.</summary>
    private const float LegLength = 0.62f, StrideAngle = 25f;
    private static readonly float StrideCycle = 4f * LegLength * Mathf.Sin(Mathf.DegToRad(StrideAngle));
    private float _walkDist;
    private float _t, _phase, _recoil, _duck, _duckLeft, _floatT, _walkBlend, _gunBlend, _signalBlend, _rideBlend;
    private Vector3 _vel, _spinAxis;
    private float _spinRate;
    private Vector3 _walkFrom, _walkTo;        // ship-model space
    private Action _onArrive;
    private readonly RandomNumberGenerator _rng = new();
    private static ShaderMaterial _mat;

    public override void _Ready()
    {
        _rng.Randomize();
        _phase = _rng.Randf() * 10f;
        Settings ??= CrewSettings.Load();
        if (GD.Load<PackedScene>(ModelPath) is PackedScene ps)
        {
            var model = ps.Instantiate<Node3D>();
            AddChild(model);
            _sk = model.FindChildren("*", "Skeleton3D", true, false) is { Count: > 0 } s ? s[0] as Skeleton3D : null;
            _mesh = model.FindChildren("*", "MeshInstance3D", true, false) is { Count: > 0 } m ? m[0] as MeshInstance3D : null;
        }
        if (_mesh != null)
        {
            _mesh.MaterialOverride = Material();
            _mesh.SetInstanceShaderParameter("face_index", (float)FaceIndex);
            _mesh.VisibilityRangeEnd = Settings.VisibleRange;
            _mesh.CastShadow = GeometryInstance3D.ShadowCastingSetting.On;
        }
        if (_sk != null)
        {
            for (int i = 0; i < _sk.GetBoneCount(); i++)
            {
                _bone[_sk.GetBoneName(i)] = i;
                _restG[i] = _sk.GetBoneGlobalRest(i).Basis.Orthonormalized();
            }
        }
    }

    /// <summary>Shared material: atlas albedo / normal / ORM; face_index shifts the face-and-hands tile.</summary>
    private static ShaderMaterial Material()
    {
        if (_mat != null) return _mat;
        var sh = new Shader
        {
            Code = @"shader_type spatial;
render_mode cull_back;
uniform sampler2D albedo_tex : source_color, filter_linear_mipmap_anisotropic;
uniform sampler2D normal_tex : hint_normal, filter_linear_mipmap_anisotropic;
uniform sampler2D orm_tex : hint_default_white, filter_linear_mipmap;
instance uniform float face_index = 0.0;
void fragment() {
    vec2 uv = UV;
    // face row: v 384..448 px of 512; tile 0 is u 0..64, variants follow to the right
    if (uv.y >= 0.75 && uv.y < 0.875 && uv.x < 0.125) uv.x += face_index * 0.125;
    vec3 orm = texture(orm_tex, uv).rgb;
    ALBEDO = texture(albedo_tex, uv).rgb;
    ROUGHNESS = orm.g;
    METALLIC = orm.b;
    AO = orm.r;
    NORMAL_MAP = texture(normal_tex, uv).rgb;
}",
        };
        _mat = new ShaderMaterial { Shader = sh };
        _mat.SetShaderParameter("albedo_tex", GD.Load<Texture2D>("res://assets/crew/textures/crew_albedo.png"));
        _mat.SetShaderParameter("normal_tex", GD.Load<Texture2D>("res://assets/crew/textures/crew_normal.png"));
        _mat.SetShaderParameter("orm_tex", GD.Load<Texture2D>("res://assets/crew/textures/crew_orm.png"));
        return _mat;
    }

    // ---------------------------------------------------------------- orders
    public void SetGunner(bool on) { if (OnDeck) Mode = on ? State.Gunner : State.Idle; }

    /// <summary>Walk to a point on the deck (ship-model space), then run onArrive.</summary>
    public void WalkTo(Vector3 to, Action onArrive = null)
    {
        if (!OnDeck) return;
        _walkFrom = Position; _walkTo = to; _onArrive = onArrive;
        Mode = State.Walk;
    }

    public void Recoil() => _recoil = 1f;

    public void Duck(float seconds) { if (OnDeck) _duckLeft = Mathf.Max(_duckLeft, seconds); }

    /// <summary>Thrown by a blast: leaves the ship, flies on a ballistic arc, tumbling and flailing.</summary>
    public void Throw(Vector3 velocity)
    {
        if (!OnDeck) return;
        Vector3 p = GlobalPosition + GlobalBasis.Y * 0.9f;
        Basis b = GlobalBasis;
        TopLevel = true;
        GlobalTransform = new Transform3D(b, p - b.Y * 0.9f);
        Vector3 shipVel = Ship != null ? Ship.Forward * Ship.Speed : Vector3.Zero;
        _vel = velocity + shipVel;
        _spinAxis = velocity.Cross(Vector3.Up).Normalized();
        if (_spinAxis.LengthSquared() < 0.1f) _spinAxis = Vector3.Right;
        _spinRate = Mathf.Tau * _rng.RandfRange(1f, 2f);
        Mode = State.Thrown;
        Lost?.Invoke(this);
        Gun = null;
    }

    /// <summary>Killed outright (direct hit): the figure is removed; the splat is made by ShipCrew.</summary>
    public void Remove()
    {
        if (Mode == State.Gone) return;
        bool wasOn = OnDeck;
        Mode = State.Gone;
        if (wasOn) Lost?.Invoke(this);
        QueueFree();
    }

    // ---------------------------------------------------------------- loop
    public override void _Process(double delta)
    {
        long perf0 = Riding ? NavalWargame.Ships.Planing.PlaningPerf.Now : 0;
        StepFigure(delta);
        if (Riding) NavalWargame.Ships.Planing.PlaningPerf.Rider += NavalWargame.Ships.Planing.PlaningPerf.Ms(perf0);
    }

    private void StepFigure(double delta)
    {
        float dt = (float)delta;
        _t += dt;
        _recoil = Mathf.Max(0f, _recoil - dt * 12f);
        _duckLeft -= dt;
        _duck = Mathf.MoveToward(_duck, _duckLeft > 0f ? 1f : 0f, dt * 5f);
        switch (Mode)
        {
            case State.Walk: StepWalk(dt); break;
            case State.Thrown: StepThrown(dt); break;
            case State.Floating: StepFloat(dt); break;
        }
        _walkBlend = Mathf.MoveToward(_walkBlend, Mode == State.Walk ? 1f : 0f, dt * 4f);
        _gunBlend = Mathf.MoveToward(_gunBlend, Mode == State.Gunner ? 1f : 0f, dt * 3f);
        _signalBlend = Mathf.MoveToward(_signalBlend, (OnDeck && IsSignaling) ? 1f : 0f, dt * 4f);
        _rideBlend = Mathf.MoveToward(_rideBlend, (OnDeck && Riding) ? 1f : 0f, dt * 4f);
        Pose();
    }

    private void StepWalk(float dt)
    {
        Vector3 d = _walkTo - Position;
        d.Y = 0f;
        float step = Settings.WalkSpeed * Mathf.Clamp(WalkSpeedScale, 0.4f, 2.5f) * dt;
        if (d.Length() <= step)
        {
            Position = _walkTo;
            Mode = State.Idle;
            var a = _onArrive; _onArrive = null; a?.Invoke();
            return;
        }
        Vector3 n = d.Normalized();
        Vector3 p = Position + n * step;
        // deck height: interpolate between the two ends (both were found on the deck)
        float total = (_walkTo - _walkFrom).Length();
        float f = total > 0.01f ? 1f - (_walkTo - p).Length() / total : 1f;
        p.Y = Mathf.Lerp(_walkFrom.Y, _walkTo.Y, Mathf.Clamp(f, 0f, 1f));
        _walkDist += (p - Position).Length();
        Position = p;
        float yaw = Mathf.Atan2(-n.X, -n.Z);
        Rotation = new Vector3(0f, Mathf.LerpAngle(Rotation.Y, yaw, Mathf.Min(1f, dt * 8f)), 0f);
    }

    private void StepThrown(float dt)
    {
        Vector3 p0 = GlobalPosition + GlobalBasis.Y * 0.9f;
        _vel += Vector3.Down * 9.81f * dt;
        _vel *= 1f - 0.05f * dt;
        Vector3 p1 = p0 + _vel * dt;
        // landing on the ship (deck or superstructure roof) instead of the sea
        if (Ship != null && IsInstanceValid(Ship) && _vel.Y < 0f && (p1 - Ship.GlobalPosition).Length() < Ship.Length)
        {
            Vector3 seg = p1 - p0;
            var hit = Weapons.Damage.HullProbe.Ray(Ship, p0, seg, seg.Length() + 0.9f);
            if (hit.Ok && hit.Normal.Y > 0.6f) { LandOnDeck(hit.Point); return; }
        }
        float water = Ocean != null ? Ocean.HeightAt(new Vector2(p1.X, p1.Z)) : 0f;
        Basis b = (new Basis(_spinAxis, _spinRate * dt) * GlobalBasis).Orthonormalized();
        GlobalTransform = new Transform3D(b, p1 - b.Y * 0.9f);
        if (p1.Y <= water)
        {
            CrewFx.Splash(GetParent(), new Vector3(p1.X, water, p1.Z));
            Mode = State.Floating;
            _floatT = 0f;
            _vel = (_vel with { Y = 0f }) * 0.1f;
        }
    }

    private void LandOnDeck(Vector3 at)
    {
        Mode = State.Down;
        Vector3 fwd = (_vel with { Y = 0f });
        if (fwd.LengthSquared() < 0.01f) fwd = Vector3.Forward;
        // lying face down along the throw: the figure's up axis lies along the flight, its front faces the deck
        Vector3 up = fwd.Normalized(), back = Vector3.Up, right = up.Cross(back).Normalized();
        Basis b = new Basis(right, up, back);
        // keep it on the ship: back under the ship's model so it heaves with the deck
        var model = Ship.Rig?.Model as Node3D ?? Ship;
        TopLevel = false;
        Reparent(model, false);
        GlobalTransform = new Transform3D(b, at + Vector3.Up * 0.15f - up * 0.9f);
    }

    private void StepFloat(float dt)
    {
        _floatT += dt;
        Vector3 p = GlobalPosition;
        p += _vel * dt;
        _vel *= 1f - 0.5f * dt;
        float water = Ocean != null ? Ocean.HeightAt(new Vector2(p.X, p.Z)) : 0f;
        // under for 0.6 s, then up into the floating pose: on the back, 30 deg from horizontal, chest at the surface
        float sink = _floatT < 0.6f ? 1.2f * Mathf.Sin(_floatT / 0.6f * Mathf.Pi) : 0f;
        float yaw = _phase + _floatT * 0.05f;
        Basis b = new Basis(Vector3.Up, yaw) * new Basis(Vector3.Right, Mathf.DegToRad(60f));
        Vector3 chest = b * new Vector3(0f, 1.0f, 0f);
        float bob = 0.08f * Mathf.Sin(_floatT * Mathf.Tau / 3f + _phase);
        p.X += 0f;
        GlobalTransform = new Transform3D(b, new Vector3(p.X, water + bob - sink + 0.12f - chest.Y, p.Z));
        if (Settings.FloatTime > 0f && _floatT > Settings.FloatTime) { Mode = State.Gone; QueueFree(); }
    }

    /// <summary>Sole of a foot (side -1 left, +1 right) in world space, as posed (walk checks).</summary>
    public Vector3 Sole(int side)
    {
        if (_sk == null || !_bone.TryGetValue(side < 0 ? "Leg_L" : "Leg_R", out int i)) return GlobalPosition;
        Vector3 rest = new(side * 0.115f, 0f, 0f);
        Vector3 posed = _sk.GetBoneGlobalPose(i) * (_sk.GetBoneGlobalRest(i).AffineInverse() * rest);
        return _sk.ToGlobal(posed);
    }

    // ---------------------------------------------------------------- pose
    private static Basis Rx(float deg) => new(Vector3.Right, Mathf.DegToRad(deg));
    private static Basis Ry(float deg) => new(Vector3.Up, Mathf.DegToRad(deg));
    private static Basis Rz(float deg) => new(Vector3.Back, Mathf.DegToRad(deg));

    private void Set(string bone, Basis r)
    {
        if (_sk == null || !_bone.TryGetValue(bone, out int i)) return;
        int p = _sk.GetBoneParent(i);
        Basis gp = p >= 0 ? _restG[p] : Basis.Identity;
        // local = parent_rest_global^-1 * R * rest_global: R is a rotation in the figure's axes about the bone's
        // pivot, relative to its parent; chains compose (child total = parent R * child R)
        Basis local = gp.Inverse() * r * _restG[i];
        _sk.SetBonePoseRotation(i, local.GetRotationQuaternion());
    }

    private void Pose()
    {
        if (_sk == null) return;
        float t = _t + _phase;
        // ---- idle
        float sway = 2f * Mathf.Sin(t * Mathf.Tau / 3f);
        float look = 15f * Mathf.Sin(t * Mathf.Tau / 7f) * Mathf.Sin(t * 0.37f);
        float spineX = sway * 0.5f, spineZ = sway, headY = look, headX = 0f;
        float aL = 0f, aR = 0f, aLout = -8f, aRout = 8f, fL = 8f, fR = 8f;
        float lL = 0f, lR = 0f, lLout = 0f, lRout = 0f, bob = 0f;

        // ---- walk, driven by distance walked so the planted foot never slides: the stance leg's foot moves back
        // under the hip at exactly the walking speed (foot offset L sin(theta) runs linearly from +L sin A to
        // -L sin A over half a stride), and the body vaults over the stiff stance leg (no knee) so that foot stays
        // on the deck
        if (_walkBlend > 0f)
        {
            float k = _walkBlend;
            float u = Mathf.PosMod(_walkDist / StrideCycle, 1f);
            float tri = u < 0.5f ? 1f - 4f * u : -3f + 4f * u;                     // left leg: stance 0-0.5, swing 0.5-1
            float th = Mathf.RadToDeg(Mathf.Asin(Mathf.Sin(Mathf.DegToRad(StrideAngle)) * tri));
            lL = Mathf.Lerp(lL, th, k); lR = Mathf.Lerp(lR, -th, k);
            aL = Mathf.Lerp(aL, -th * 1.2f, k); aR = Mathf.Lerp(aR, th * 1.2f, k);
            fL = Mathf.Lerp(fL, 20f, k); fR = Mathf.Lerp(fR, 20f, k);
            spineX = Mathf.Lerp(spineX, -4f, k);
            bob = LegLength * (Mathf.Cos(Mathf.DegToRad(th)) - Mathf.Cos(Mathf.DegToRad(StrideAngle))) * k;
        }
        // ---- on the gun: hands on the grips 0.42 ahead of the chest; the grips drop as the barrel rises
        if (_gunBlend > 0f)
        {
            float k = _gunBlend, e = GunElev01;
            float up = Mathf.Lerp(52f, 40f, e), fore = Mathf.Lerp(64f, 66f, e);
            aL = Mathf.Lerp(aL, up, k); aR = Mathf.Lerp(aR, up, k);
            aLout = Mathf.Lerp(aLout, 16f, k); aRout = Mathf.Lerp(aRout, -16f, k);
            fL = Mathf.Lerp(fL, fore, k); fR = Mathf.Lerp(fR, fore, k);
            spineX = Mathf.Lerp(spineX, -5f, k);
            spineZ *= 1f - k * 0.7f;
            headY *= 1f - k * 0.8f;
            lLout = Mathf.Lerp(lLout, -6f, k); lRout = Mathf.Lerp(lRout, 6f, k);
            lL = Mathf.Lerp(lL, 8f, k); lR = Mathf.Lerp(lR, -10f, k);
            if (_recoil > 0f) spineX += 1.5f * _recoil * Mathf.Sin(_t * 50f);
        }
        if (_signalBlend > 0f)
        {
            float k = _signalBlend;
            float wave = Mathf.Sin(t * Mathf.Tau / 1.15f);
            aL = Mathf.Lerp(aL, 128f + 16f * wave, k);
            aR = Mathf.Lerp(aR, 128f - 16f * wave, k);
            aLout = Mathf.Lerp(aLout, -32f + 14f * wave, k);
            aRout = Mathf.Lerp(aRout, 32f + 14f * wave, k);
            fL = Mathf.Lerp(fL, 38f + 12f * wave, k);
            fR = Mathf.Lerp(fR, 38f - 12f * wave, k);
            headY *= 1f - k * 0.85f;
        }
        // ---- riding a jet ski standing: feet apart in the footwells, body leaned well forward, hands down on the bars,
        // head up to look ahead, leaning into turns a little more than the hull
        if (_rideBlend > 0f)
        {
            float k = _rideBlend;
            float jig = 1.5f * Mathf.Sin(t * Mathf.Tau / 0.9f);
            spineX = Mathf.Lerp(spineX, -34f + jig, k);
            spineZ = Mathf.Lerp(spineZ, RideLean * 0.35f, k);
            headX = Mathf.Lerp(headX, 26f, k); headY *= 1f - k * 0.9f;
            aL = Mathf.Lerp(aL, 8f, k); aR = Mathf.Lerp(aR, 8f, k);
            aLout = Mathf.Lerp(aLout, -14f, k); aRout = Mathf.Lerp(aRout, 14f, k);
            fL = Mathf.Lerp(fL, 34f, k); fR = Mathf.Lerp(fR, 34f, k);
            lL = Mathf.Lerp(lL, 9f, k); lR = Mathf.Lerp(lR, -5f, k);
            lLout = Mathf.Lerp(lLout, -11f, k); lRout = Mathf.Lerp(lRout, 11f, k);
        }
        if (_duck > 0f)
        {
            spineX = Mathf.Lerp(spineX, -45f, _duck);
            headX = Mathf.Lerp(headX, 20f, _duck);
            aL = Mathf.Lerp(aL, 20f, _duck); aR = Mathf.Lerp(aR, 20f, _duck);
        }
        Basis root = Basis.Identity;
        // ---- thrown: windmill arms, kicking legs, head back
        if (Mode == State.Thrown)
        {
            float w = t * Mathf.Tau / 0.5f;
            aL = 80f * Mathf.Sin(w); aR = 80f * Mathf.Sin(w + Mathf.Pi);
            aLout = -60f; aRout = 60f; fL = 30f; fR = 30f;
            lL = 40f * Mathf.Sin(w * 1.3f); lR = -40f * Mathf.Sin(w * 1.3f);
            headX = 15f; spineX = 10f; headY = 0f;
        }
        else if (Mode == State.Floating)
        {
            float w = Mathf.Sin(t * Mathf.Tau / 6f);
            aL = 10f; aR = 10f; aLout = -60f - 15f * Mathf.Max(0f, w); aRout = 60f; fL = 10f; fR = 10f;
            lL = 10f; lR = 4f; lLout = -8f; lRout = 8f; headX = -25f; spineX = 0f; headY = 0f;
        }
        else if (Mode == State.Down)
        {
            aL = 160f; aR = 150f; aLout = -20f; aRout = 25f; fL = 10f; fR = 5f; lL = 0f; lR = 5f; headY = 70f; headX = 0f; spineX = 0f;
        }
        Set("Pelvis", Basis.Identity);
        Set("Spine", Rx(spineX) * Rz(spineZ));
        Set("Head", Ry(headY) * Rx(headX));
        Set("UpperArm_L", Rz(aLout) * Rx(aL));
        Set("UpperArm_R", Rz(aRout) * Rx(aR));
        Set("Forearm_L", Rx(fL));
        Set("Forearm_R", Rx(fR));
        Set("Leg_L", Rz(lLout) * Rx(lL));
        Set("Leg_R", Rz(lRout) * Rx(lR));
        if (_bone.TryGetValue("Root", out int ri)) _sk.SetBonePosePosition(ri, _sk.GetBoneRest(ri).Origin + new Vector3(0f, bob, 0f));
    }
}
