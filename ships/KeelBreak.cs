using System.Collections.Generic;
using Godot;
using NavalWargame.Weapons;
using F = NavalWargame.Weapons.Fx.Fx;

namespace NavalWargame.Ships;

/// <summary>
/// Keel snapped by an under-keel blast (graphics only, docs/specs/keel_break_design_spec.md): midships lifts and the
/// ends droop (hog), the hull drops back and whips, then sags into a broken-back V that deepens as it floods.
/// Works on any ship without new modelling: every plain mesh under <see cref="Ship.Visual"/> gets a skinned copy
/// with a two-bone keel (stern half, bow half) of its own, weighted by where each vertex lies along the hull with a
/// short blend zone at the break. Other visuals there (decals, holes, lights, particles, crew skeletons) follow the
/// half they sit in as a whole. Numbers: <see cref="KeelBreakSettings"/> (Tuning screen).
/// Call <see cref="Start"/>; a second call on the same ship returns the running break.
/// </summary>
public partial class KeelBreak : Node
{
    private Ship _ship;
    private Node3D _vis;
    private float _strength = 1f;
    private Vector3 _hitLocal;
    private float _t;
    private float _hz, _keelY, _deckY, _halfL;
    private readonly RandomNumberGenerator _rng = new();
    private float _asym, _rollSign, _yawSign;

    private sealed class Skinned { public MeshInstance3D Mi; public Skeleton3D Sk; }
    private sealed class Follow { public Node3D N; public Transform3D Rest, Applied; public float W; }
    private readonly List<Skinned> _skinned = new();
    private readonly List<Follow> _follow = new();
    private readonly Queue<MeshInstance3D> _toSkin = new();
    private readonly HashSet<ulong> _seen = new();
    private float _rescan;
    /// <summary>Milliseconds spent building skinned meshes (test runs).</summary>
    public double PrepMs;
    public int PrepVerts;
    public bool Ready => _toSkin.Count == 0;
    private static readonly bool Profile = System.Environment.GetEnvironmentVariable("FX_PROFILE") == "1";

    /// <summary>Starts the keel break on a ship hit at hitWorld (the blast point under the hull).
    /// strength 0-1.5 scales lift, angles and depths (1 = heavyweight torpedo).</summary>
    public static KeelBreak Start(Ship ship, Vector3 hitWorld, float strength = 1f, bool water = true)
    {
        var s = KeelBreakSettings.Shared;
        if (ship == null || !IsInstanceValid(ship) || !s.Enabled || ship.Visual == null || ship.Sunk) return null;
        if (ship.GetNodeOrNull<KeelBreak>("KeelBreak") is KeelBreak old) return old;
        var kb = new KeelBreak { Name = "KeelBreak", _ship = ship, _vis = ship.Visual, _strength = Mathf.Clamp(strength, 0f, 1.5f) };
        kb._hitLocal = ship.Visual.ToLocal(hitWorld);
        ship.AddChild(kb);
        kb.Prepare();
        if (water) kb.Water();
        return kb;
    }

    // ------------------------------------------------------------------ setup

    private void Prepare()
    {
        _rng.Randomize();
        _halfL = _ship.Length * 0.5f;
        _hz = Mathf.Clamp(_hitLocal.Z, -0.3f * _ship.Length, 0.3f * _ship.Length);
        _asym = _rng.RandfRange(-1f, 1f);
        _rollSign = _rng.Randf() < 0.5f ? -1f : 1f;
        _yawSign = _rng.Randf() < 0.5f ? -1f : 1f;
        // keel and main deck heights from the hull's meshes near the break
        float lo = float.MaxValue, hi = float.MinValue;
        Scan(_vis, true, ref lo, ref hi);
        _keelY = lo < float.MaxValue ? lo : -_ship.Draft;
        float deck = _keelY + 2.2f * Mathf.Max(_ship.Draft, 2f);
        _deckY = hi > float.MinValue ? Mathf.Min(deck, hi) : deck;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        SkinSome(1e9);   // all at once: the blast hides one long frame better than a hull that starts bending late
        PrepMs = sw.Elapsed.TotalMilliseconds;
        GD.Print($"KeelBreak: {_ship.Name} L={_ship.Length:0} break z={_hz:0.0} keel {_keelY:0.0} deck {_deckY:0.0}; "
            + $"skinned {_skinned.Count} meshes ({PrepVerts} verts) in {PrepMs:0.0} ms, {_follow.Count} followers");
    }

    /// <summary>Walks the visual tree: plain meshes are queued for skinning, other visuals follow rigidly.</summary>
    private void Scan(Node n, bool first, ref float lo, ref float hi)
    {
        foreach (Node c in n.GetChildren())
        {
            if (c is Skeleton3D sk0 && sk0.Name == "KeelSkel") continue;
            ulong id = c.GetInstanceId();
            bool fresh = _seen.Add(id);
            if (c.GetType() == typeof(MeshInstance3D) && c is MeshInstance3D mi && mi.Skin == null && mi.Mesh != null
                && (mi.Mesh is not ArrayMesh bam || bam.GetBlendShapeCount() == 0))
            {
                if (fresh)
                {
                    _toSkin.Enqueue(mi);
                    if (first)
                    {
                        Aabb a = VisAabb(mi);
                        if (Mathf.Abs(a.GetCenter().Z - _hz) < _halfL * 0.6f && a.Size.Z > _ship.Length * 0.25f)
                        {
                            lo = Mathf.Min(lo, a.Position.Y);
                            hi = Mathf.Max(hi, a.End.Y);
                        }
                    }
                }
                Scan(c, first, ref lo, ref hi);
            }
            else if (c is MeshInstance3D own && own.GetNodeOrNull("KeelSkel") != null)
                Scan(c, first, ref lo, ref hi);   // already skinned by us: holes and decals get added under hull meshes
            else if (c is VisualInstance3D || c is Skeleton3D)
            {
                if (fresh && c is Node3D n3) AddFollow(n3);
            }
            else if (c is Node3D || c.GetType() == typeof(Node))
                Scan(c, first, ref lo, ref hi);
        }
    }

    private Aabb VisAabb(VisualInstance3D v)
    {
        Transform3D m = _vis.GlobalTransform.AffineInverse() * v.GlobalTransform;
        return m * v.GetAabb();
    }

    private void AddFollow(Node3D n)
    {
        Transform3D m = _vis.GlobalTransform.AffineInverse() * n.GlobalTransform;
        float z = n is VisualInstance3D v ? (m * v.GetAabb()).GetCenter().Z : m.Origin.Z;
        _follow.Add(new Follow { N = n, Rest = n.Transform, Applied = n.Transform, W = BowWeight(z) });
    }

    /// <summary>0 = stern half, 1 = bow half (bow is -Z), smooth across the blend zone at the break.</summary>
    private float BowWeight(float z)
    {
        float b = Mathf.Max(KeelBreakSettings.Shared.BlendLength, 0.1f) * 0.5f;
        return 1f - Mathf.SmoothStep(_hz - b, _hz + b, z);
    }

    private void SkinSome(double budgetMs)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (_toSkin.Count > 0 && sw.Elapsed.TotalMilliseconds < budgetMs)
        {
            var mi = _toSkin.Dequeue();
            if (IsInstanceValid(mi) && mi.IsInsideTree()) MakeSkinned(mi);
        }
    }

    private void MakeSkinned(MeshInstance3D mi)
    {
        Mesh src = mi.Mesh;
        Transform3D m = _vis.GlobalTransform.AffineInverse() * mi.GlobalTransform;
        var am = new ArrayMesh { ResourceName = src.ResourceName + "_keel" };
        int ns = src.GetSurfaceCount();
        for (int s = 0; s < ns; s++)
        {
            var arr = src.SurfaceGetArrays(s);
            Vector3[] v = arr[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            int n = v.Length;
            var bones = new int[n * 4];
            var wts = new float[n * 4];
            for (int i = 0; i < n; i++)
            {
                float w = BowWeight((m * v[i]).Z);
                bones[i * 4] = 0; bones[i * 4 + 1] = 1;
                wts[i * 4] = 1f - w; wts[i * 4 + 1] = w;
            }
            arr[(int)Mesh.ArrayType.Bones] = bones;
            arr[(int)Mesh.ArrayType.Weights] = wts;
            PrepVerts += n;
            Mesh.PrimitiveType prim = src is ArrayMesh sa ? sa.SurfaceGetPrimitiveType(s) : Mesh.PrimitiveType.Triangles;
            am.AddSurfaceFromArrays(prim, arr);
            am.SurfaceSetMaterial(s, src.SurfaceGetMaterial(s));
        }
        var sk = new Skeleton3D { Name = "KeelSkel" };
        sk.AddBone("stern");
        sk.AddBone("bow");
        mi.AddChild(sk);
        _seen.Add(sk.GetInstanceId());
        var skin = new Skin();
        skin.AddBind(0, Transform3D.Identity);
        skin.AddBind(1, Transform3D.Identity);
        mi.Mesh = am;
        mi.Skin = skin;
        mi.Skeleton = mi.GetPathTo(sk);
        _skinned.Add(new Skinned { Mi = mi, Sk = sk });
    }

    // ------------------------------------------------------------------ motion

    private struct Pose { public float Lift, PivY, Roll, Yaw, ABow, AStern; }

    private static float EaseOut3(float u) { u = Mathf.Clamp(u, 0f, 1f); return 1f - (1f - u) * (1f - u) * (1f - u); }

    /// <summary>Hull pose at t seconds after the blast. Angles in radians; A* positive = hog (ends down).</summary>
    private Pose PoseAt(float t)
    {
        var s = KeelBreakSettings.Shared;
        float L = Mathf.Max(_ship.Length, 20f);
        float k = s.RefLength / L;
        float sl = Mathf.Sqrt(L / s.RefLength);
        float st = _strength;
        float peak = Mathf.Clamp(s.PeakLift * k, s.LiftMin, s.LiftMax) * st;
        float hog = Mathf.DegToRad(s.HogDeg * k * st);
        float over = s.Overshoot * k * st;
        float sag1 = Mathf.DegToRad(s.FirstSagDeg * k * st);
        float breakF = 1f - Mathf.SmoothStep(s.BreakMaxLength, s.BreakMaxLength * 1.4f, L);
        float sagEnd = Mathf.Lerp(sag1 * 0.3f, Mathf.DegToRad(s.LateSagDeg * k * st), breakF);
        float settle = Mathf.Lerp(over * 0.3f, s.SettleDepth * sl * st, breakF);
        float f = Mathf.Clamp(s.WhipHzLength / L, s.WhipHzMin, s.WhipHzMax);
        float whipA = Mathf.DegToRad(s.WhipDeg * k * st);
        float tau = s.WhipTau * sl;
        float lateT = s.LateSagTime * sl;
        float t1 = Mathf.Max(s.TimeToPeak, 0.1f), t1h = t1 + s.Hang, t2 = t1h + Mathf.Max(s.DropTime, 0.1f);

        var p = new Pose();
        // lift of the break: jolt, fast ease-out rise, short hang, gravity fall, overshoot bounce, flooding settle
        if (t < 0.05f) p.Lift = s.ShockJolt * st * t / 0.05f;
        else if (t < t1) p.Lift = Mathf.Lerp(s.ShockJolt * st, peak, EaseOut3((t - 0.05f) / (t1 - 0.05f)));
        else if (t < t1h) p.Lift = peak * (1f + 0.03f * (t - t1) / Mathf.Max(s.Hang, 0.01f));
        else if (t < t2) { float u = (t - t1h) / (t2 - t1h); p.Lift = Mathf.Lerp(peak * 1.03f, -over, u * u); }
        else
        {
            float late = Mathf.SmoothStep(0f, 1f, (t - t2) / lateT);
            float b0 = -over * 0.5f;
            float baseL = Mathf.Lerp(b0, -Mathf.Max(settle, over * 0.5f * breakF), late);
            if (breakF < 1f) baseL = Mathf.Lerp(b0 * (1f - late), baseL, breakF);
            p.Lift = baseL + (-over - b0) * Mathf.Exp(-(t - t2) / 0.7f) * Mathf.Cos(Mathf.Tau * 0.6f * (t - t2));
        }
        // bend: hog to the peak, ends still dropping in the hang, flips to sag in the fall, flooding deepens the V
        float a;
        if (t < t1) a = hog * EaseOut3(t / t1);
        else if (t < t1h) a = hog * (1f + 0.1f * (t - t1) / Mathf.Max(s.Hang, 0.01f));
        else if (t < t2) a = Mathf.Lerp(hog * 1.1f, -sag1, Mathf.SmoothStep(0f, 1f, (t - t1h) / (t2 - t1h)));
        else a = -Mathf.Lerp(sag1, sagEnd, Mathf.SmoothStep(0f, 1f, (t - t2) / lateT));
        float wb = 0f, ws = 0f;
        if (t > 0.05f)
        {
            float e0 = 0.4f * whipA * Mathf.Exp(-(t - 0.05f) / tau);
            wb += e0 * Mathf.Sin(Mathf.Tau * f * (t - 0.05f));
            ws += e0 * Mathf.Sin(Mathf.Tau * f * (t - 0.05f) + 0.6f);
        }
        if (t > t2)
        {
            float e1 = whipA * Mathf.Exp(-(t - t2) / tau);
            wb += e1 * Mathf.Sin(Mathf.Tau * f * (t - t2));
            ws += e1 * Mathf.Sin(Mathf.Tau * f * 1.07f * (t - t2) + 0.6f);
        }
        p.ABow = a * (1f + s.Asymmetry * _asym) + wb;
        p.AStern = a * (1f - s.Asymmetry * _asym) + ws;
        p.PivY = Mathf.Lerp(_keelY, _deckY, Mathf.SmoothStep(t1h, t2, t));
        float after = Mathf.SmoothStep(t2 - 0.3f, t2 + 3f, t);
        p.Roll = Mathf.DegToRad(s.RollDeg * st) * _rollSign * after * Mathf.Lerp(0.6f, 1f, Mathf.SmoothStep(0f, 1f, (t - t2) / lateT));
        p.Yaw = Mathf.DegToRad(s.YawDeg * st) * _yawSign * Mathf.SmoothStep(t2, t2 + 4f, t) * Mathf.Max(breakF, 0.2f);
        return p;
    }

    /// <summary>Deformation in visual space for a point with bow weight w (0 stern half, 1 bow half).</summary>
    private Transform3D D(in Pose p, float w)
    {
        // rotation about +X by +x raises the bow (-Z) end: the bow droops on -ABow, the stern on +AStern
        float xAng = Mathf.Lerp(p.AStern, -p.ABow, w);
        float yAng = Mathf.Lerp(p.Yaw, -p.Yaw, w);
        var piv = new Vector3(0f, p.PivY, _hz);
        Transform3D bend = new Transform3D(Basis.Identity, piv)
            * new Transform3D(new Basis(Vector3.Up, yAng) * new Basis(Vector3.Right, xAng), Vector3.Zero)
            * new Transform3D(Basis.Identity, -piv);
        var roll = new Transform3D(new Basis(Vector3.Back, p.Roll), Vector3.Zero);
        return new Transform3D(Basis.Identity, new Vector3(0f, p.Lift, 0f)) * roll * bend;
    }

    public override void _Process(double delta)
    {
        if (_ship == null || !IsInstanceValid(_ship) || !IsInstanceValid(_vis)) { QueueFree(); return; }
        _t += (float)delta;
        _rescan -= (float)delta;
        if (_rescan <= 0f)
        {
            // holes, fires and decals added after the break follow too
            _rescan = 0.5f;
            float lo = 0, hi = 0;
            Scan(_vis, false, ref lo, ref hi);
        }
        if (_toSkin.Count > 0) SkinSome(4.0);
        Apply(PoseAt(_t));
    }

    private void Apply(in Pose p)
    {
        Transform3D dS = D(p, 0f), dB = D(p, 1f);
        Transform3D visInv = _vis.GlobalTransform.AffineInverse();
        foreach (var s in _skinned)
        {
            if (!IsInstanceValid(s.Mi) || !IsInstanceValid(s.Sk)) continue;
            Transform3D m = visInv * s.Mi.GlobalTransform;
            Transform3D mi = m.AffineInverse();
            SetBone(s.Sk, 0, mi * dS * m);
            SetBone(s.Sk, 1, mi * dB * m);
        }
        foreach (var f in _follow)
        {
            if (!IsInstanceValid(f.N) || f.N.GetParent() is not Node3D par) continue;
            if (!f.N.Transform.IsEqualApprox(f.Applied)) f.Rest = f.N.Transform;   // its own code moved it
            Transform3D mp = visInv * par.GlobalTransform;
            Transform3D x = mp.AffineInverse() * D(p, f.W) * mp * f.Rest;
            f.N.Transform = x;
            f.Applied = x;
        }
    }

    private static void SetBone(Skeleton3D sk, int b, Transform3D x)
    {
        sk.SetBonePosePosition(b, x.Origin);
        sk.SetBonePoseRotation(b, x.Basis.Orthonormalized().GetRotationQuaternion());
    }

    // ------------------------------------------------------------------ water

    private float HalfBeam(float z)
    {
        float u = Mathf.Clamp(Mathf.Abs(z) / Mathf.Max(_halfL, 1f), 0f, 1f);
        return _ship.Beam * 0.5f * Mathf.Sqrt(Mathf.Max(0f, 1f - u * u * u * u));
    }

    /// <summary>World point beside the hull at local z on side sgn (+1 starboard), height y above the sea.</summary>
    private Vector3 Beside(float z, float sgn, float y, float out_ = 0f)
    {
        Vector3 w = _ship.GlobalTransform * new Vector3(sgn * (HalfBeam(z) + out_), 0f, z);
        return w with { Y = y };
    }

    private void Water()
    {
        var s = KeelBreakSettings.Shared;
        Node world = _ship.GetParent();
        if (world == null || DisplayServer.GetName() == "headless") return;
        float L = _ship.Length;
        float k = s.RefLength / Mathf.Max(L, 20f);
        float peak = Mathf.Clamp(s.PeakLift * k, s.LiftMin, s.LiftMax) * _strength;
        float span = L * s.SpanFraction;
        float t1 = s.TimeToPeak, t2 = s.TimeToPeak + s.Hang + s.DropTime;
        Basis yawB = _ship.GlobalTransform.Basis.Orthonormalized();   // x starboard, z aft
        float hz = _hz;

        // 1. sheets of water streaming off the lifted hull sides (0.15-1.5 s), foam fringe where they land
        F.After(world, 0.12f, () =>
        {
            foreach (float sg in new[] { -1f, 1f })
            {
                Vector3 at = Beside(hz, sg, peak * 0.45f, 0.4f);
                F.Burst(world, new F.Spec
                {
                    Amount = Mathf.Clamp(Mathf.RoundToInt(span * 1.6f), 24, 90), LifeMin = 0.5f, LifeMax = 0.95f, EmitSphere = false,
                    EmitBox = new Vector3(0.3f, peak * 0.4f, span * 0.5f), Direction = new Vector3(sg, -0.6f, 0f).Normalized(), Spread = 12f,
                    SpeedMin = 0.6f, SpeedMax = 2.2f, Tau = 3f, Gravity = new Vector3(0, -9.8f, 0), SizeStart = 1.1f, SizeEnd = 1.6f, SizeRand = 0.35f,
                    GrowthPow = 1f, FadeIn = 0.05f, FadeOut = 0.3f, Opacity = 0.75f, ColorStart = new Color(0.95f, 0.97f, 0.98f),
                    ColorEnd = new Color(0.93f, 0.95f, 0.97f), AlignVelocity = true, Stretch = 0.16f, Draw = F.Draw.Water, WaterFrames = F.WaterFrames.Jet,
                    Erode = 0.6f, Edge = 0.2f, Solid = 0.55f, Roundness = 0.25f, Translucency = 0.8f, SoftDistance = 0.6f, MinAngle = 0.0015f, Spin = 0f,
                    FloorY = -0.2f, VisibleRadius = span + 80f, EmitTime = 1.3f, FixedFps = 60,
                }, at, yawB, "KeelShed");
                Weapons.Fx.SeaFoam.At(world, Beside(hz, sg, 0f, 3f), span * 0.35f, 25f, 0.7f, 0.5f, 0.8f);
            }
        });
        // 2. slaps at bow and stern as the ends dip
        F.After(world, t1 * 0.9f, () =>
        {
            foreach (float zz in new[] { -_halfL * 0.85f, _halfL * 0.85f })
                foreach (float sg in new[] { -1f, 1f })
                    F.Burst(world, SlamSpec(6f, 8f, 14, sg), Beside(zz, sg, 0.3f), yawB, "KeelSlap");
        });
        // 3. drop and slam: flat spray fans thrown out from both sides along midships, mist, foam ring
        F.After(world, t2 - 0.2f, () =>
        {
            foreach (float sg in new[] { -1f, 1f })
            {
                F.Burst(world, SlamSpec(s.SlamHeight * _strength, span * 0.5f, Mathf.Clamp(Mathf.RoundToInt(span * 1.8f), 20, 90), sg),
                    Beside(hz, sg, 0.5f, 0.5f), yawB, "KeelSlam");
                F.Burst(world, new F.Spec
                {
                    Amount = Mathf.Clamp(Mathf.RoundToInt(span * 0.35f), 6, 20), LifeMin = 3f, LifeMax = 4.5f, EmitSphere = false,
                    EmitBox = new Vector3(1f, 0.5f, span * 0.5f), Direction = new Vector3(sg, 0.5f, 0f).Normalized(), Spread = 20f,
                    SpeedMin = 3f, SpeedMax = 8f, Tau = 1.2f, Gravity = new Vector3(0, -0.8f, 0), Wind = F.WindVelocity(0.5f),
                    SizeStart = 6f, SizeEnd = 13f, SizeRand = 0.3f, GrowthPow = 1.5f, FadeIn = 0.05f, FadeOut = 0.55f, Opacity = 0.5f,
                    ColorStart = new Color(0.93f, 0.95f, 0.96f), ColorEnd = new Color(0.9f, 0.93f, 0.95f), Draw = F.Draw.Water,
                    WaterFrames = F.WaterFrames.Mist, Erode = 0.4f, Edge = 0.3f, Solid = 0.2f, Roundness = 0.6f, Translucency = 0.8f,
                    SoftDistance = 2f, MinAngle = 0.0018f, VisibleRadius = span + 120f, EmitTime = 0.3f, FixedFps = 30,
                }, Beside(hz, sg, 2f, 4f), yawB, "KeelSlamMist");
                for (int i = -1; i <= 1; i++)
                    Weapons.Fx.SeaFoam.At(world, Beside(hz + i * span * 0.35f, sg, 0f, 6f), span * 0.3f, 35f, 0.85f, 0.7f, 1.2f);
            }
        });
        // 4. the break boils and vents: churned foam, pulsing upwellings, grey steam and smoke from the gap
        F.After(world, t2, () =>
        {
            Weapons.Fx.SeaFoam.At(world, _ship.GlobalTransform * new Vector3(0f, 0f, hz) with { Y = 0f }, s.BoilRadius, s.BoilTime, 1f, 0.9f, 1.5f);
            Vector3 gap = _vis.GlobalTransform * new Vector3(0f, _deckY, hz);
            F.Burst(world, new F.Spec
            {
                Amount = Mathf.Clamp(Mathf.RoundToInt(s.BoilTime * 0.9f), 12, 60), LifeMin = 6f, LifeMax = 9f, EmitBox = new Vector3(_ship.Beam * 0.35f, 0.5f, 2f),
                Direction = Vector3.Up, Spread = 15f, SpeedMin = 1.5f, SpeedMax = 3.5f, Tau = 2f, RiseStart = 1.2f, RiseEnd = 0.3f,
                Wind = F.WindVelocity(0.9f), Swirl = 0.6f, SizeStart = 4f, SizeEnd = 14f, SizeRand = 0.3f, GrowthPow = 1.4f, FadeIn = 0.15f,
                FadeOut = 0.5f, Opacity = 0.55f, ColorStart = new Color(0.62f, 0.62f, 0.6f), ColorEnd = new Color(0.72f, 0.72f, 0.71f),
                Roundness = 0.5f, Translucency = 0.5f, Density = 1f, SoftDistance = 3f, MinAngle = 0.002f, Spin = 0.1f,
                VisibleRadius = 200f, EmitTime = s.BoilTime * 0.6f, FixedFps = 30,
            }, gap, default, "KeelVent");
            int pulses = Mathf.Clamp(Mathf.RoundToInt(s.BoilTime * 0.5f / 1.6f), 0, 20);
            for (int i = 0; i < pulses; i++)
            {
                float sg = (i & 1) == 0 ? 1f : -1f;
                float dz = _rng.RandfRange(-4f, 4f);
                F.After(world, i * 1.6f + _rng.RandfRange(0f, 0.6f), () =>
                {
                    if (!IsInstanceValid(_ship)) return;
                    BlastFx.Billow(world, Beside(hz + dz, sg, 0f, 2f), 3f + _rng.RandfRange(0f, 2.5f), 6f, default, 0.75f, 4, 3f);
                });
            }
        });
    }

    private static F.Spec SlamSpec(float h, float halfSpan, int amount, float sg)
    {
        float v0 = BlastFx.V0ForApex(h, 1.2f, 9.8f);
        return new F.Spec
        {
            Amount = amount, LifeMin = 1.6f, LifeMax = 2.6f, EmitSphere = false, EmitBox = new Vector3(0.5f, 0.3f, halfSpan),
            Direction = new Vector3(sg * 0.75f, 0.66f, 0f).Normalized(), Spread = 14f, SpeedMin = v0 * 0.55f, SpeedMax = v0,
            Tau = 1.2f, Gravity = new Vector3(0, -9.8f, 0), Wind = F.WindVelocity(0.5f), SizeStart = Mathf.Max(1.5f, h * 0.14f),
            SizeEnd = Mathf.Max(2f, h * 0.2f), SizeRand = 0.35f, GrowthPow = 1f, FadeIn = 0.03f, FadeOut = 0.3f, Opacity = 0.85f,
            ColorStart = new Color(0.97f, 0.98f, 0.99f), ColorEnd = new Color(0.93f, 0.95f, 0.97f), AlignVelocity = true, Stretch = 0.12f,
            Draw = F.Draw.Water, WaterFrames = F.WaterFrames.Jet, Erode = 0.65f, Edge = 0.16f, Solid = 0.7f, Roundness = 0.35f,
            Translucency = 0.7f, SoftDistance = 1f, MinAngle = 0.0018f, Spin = 0f, FloorY = -0.4f, VisibleRadius = halfSpan * 2f + 120f,
            EmitTime = 0.25f, FixedFps = 60,
        };
    }
}
