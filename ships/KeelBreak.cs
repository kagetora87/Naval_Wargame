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
    private bool _active;
    private float _hz, _keelY, _deckY, _halfL;
    private readonly RandomNumberGenerator _rng = new();
    private float _asym, _rollSign, _yawSign;
    // stations: bones every BlendLength metres along the hull, so the meshes can be skinned before the hit point is
    // known (prewarm) and the break can fall anywhere; the kink spreads over one station gap
    private float _z0, _sp;
    private int _nSt;

    private sealed class Skinned { public MeshInstance3D Mi; public Skeleton3D Sk; public int S0, N; }
    private sealed class Follow { public Node3D N; public Transform3D Rest, Applied; public float Z; }
    private readonly List<Skinned> _skinned = new();
    private readonly List<Follow> _follow = new();
    private readonly Queue<MeshInstance3D> _toSkin = new();
    private readonly HashSet<ulong> _seen = new();
    private float _rescan;
    /// <summary>Milliseconds spent building skinned meshes in the hit frame (test runs).</summary>
    public double PrepMs;
    public int PrepVerts;
    public bool Ready => _toSkin.Count == 0;
    private static readonly bool Profile = System.Environment.GetEnvironmentVariable("FX_PROFILE") == "1";

    /// <summary>Skins the ship's meshes a few at a time ahead of a likely under-keel hit (a homing torpedo locking on),
    /// so the hit frame does not pay for it. The ship looks the same until <see cref="Start"/>.</summary>
    public static KeelBreak Prewarm(Ship ship)
    {
        var s = KeelBreakSettings.Shared;
        if (ship == null || !IsInstanceValid(ship) || !s.Enabled || ship.Visual == null || ship.Sunk) return null;
        if (ship.GetNodeOrNull<KeelBreak>("KeelBreak") is KeelBreak old) return old;
        var kb = new KeelBreak { Name = "KeelBreak", _ship = ship, _vis = ship.Visual };
        ship.AddChild(kb);
        kb.Setup();
        return kb;
    }

    /// <summary>Starts the keel break on a ship hit at hitWorld (the blast point under the hull).
    /// strength 0-1.5 scales lift, angles and depths (1 = heavyweight torpedo).</summary>
    public static KeelBreak Start(Ship ship, Vector3 hitWorld, float strength = 1f, bool water = true)
    {
        var kb = Prewarm(ship);
        if (kb == null || kb._active) return kb;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        kb._strength = Mathf.Clamp(strength, 0f, 1.5f);
        kb._hitLocal = ship.Visual.ToLocal(hitWorld);
        kb._hz = Mathf.Clamp(kb._hitLocal.Z, -0.3f * ship.Length, 0.3f * ship.Length);
        kb._active = true;
        float lo = 0, hi = 0;
        kb.Scan(kb._vis, false, ref lo, ref hi);
        kb.SkinSome(1e9);   // whatever the prewarm has not done yet (all of it for a mine): one long frame under the blast
        kb.PrepMs = sw.Elapsed.TotalMilliseconds;
        GD.Print($"KeelBreak: {ship.Name} L={ship.Length:0} break z={kb._hz:0.0} keel {kb._keelY:0.0} deck {kb._deckY:0.0}; "
            + $"{kb._skinned.Count} skinned meshes ({kb.PrepVerts} verts, {kb._nSt} stations), {kb._follow.Count} followers; hit frame {kb.PrepMs:0.0} ms");
        kb.Tears();
        if (water) kb.Water();
        return kb;
    }

    // ------------------------------------------------------------------ setup

    private void Setup()
    {
        _rng.Randomize();
        _halfL = _ship.Length * 0.5f;
        _asym = (_rng.Randf() < 0.5f ? -1f : 1f) * _rng.RandfRange(0.6f, 1f);
        _rollSign = _rng.Randf() < 0.5f ? -1f : 1f;
        _yawSign = _rng.Randf() < 0.5f ? -1f : 1f;
        _sp = Mathf.Max(KeelBreakSettings.Shared.BlendLength, 0.5f);
        _z0 = -_halfL * 1.15f;
        _nSt = Mathf.Clamp(Mathf.CeilToInt(_ship.Length * 1.3f / _sp) + 1, 4, 256);
        float lo = float.MaxValue, hi = float.MinValue;
        Scan(_vis, true, ref lo, ref hi);
        _keelY = lo < float.MaxValue ? lo : -_ship.Draft;
        float deck = _keelY + 2.2f * Mathf.Max(_ship.Draft, 2f);
        _deckY = hi > float.MinValue ? Mathf.Min(deck, hi) : deck;
    }

    /// <summary>Walks the visual tree: plain meshes are queued for skinning, other visuals follow rigidly.</summary>
    private void Scan(Node n, bool first, ref float lo, ref float hi)
    {
        foreach (Node c in n.GetChildren())
        {
            if (c is Skeleton3D sk0 && sk0.Name == "KeelSkel") continue;
            ulong id = c.GetInstanceId();
            bool fresh = _seen.Add(id);
            if (c is Node3D cn && c.GetType() != typeof(Node3D) && c is not VisualInstance3D && c is not Skeleton3D
                && c.GetChildCount() > 0 && SmallAlongHull(cn))
            {
                // a small add-on of its own type (impact hole, fire, crew figure): it rides its half as a whole
                if (fresh) AddFollow(cn);
                continue;
            }
            if (c.GetType() == typeof(MeshInstance3D) && c is MeshInstance3D mi && mi.Skin == null && mi.Mesh != null
                && (mi.Mesh is not ArrayMesh bam || bam.GetBlendShapeCount() == 0))
            {
                if (fresh)
                {
                    _toSkin.Enqueue(mi);
                    if (first)
                    {
                        Aabb a = VisAabb(mi);
                        if (Mathf.Abs(a.GetCenter().Z) < _halfL * 0.6f && a.Size.Z > _ship.Length * 0.25f)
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

    /// <summary>True when every visual under n spans less than two station gaps along the hull.</summary>
    private bool SmallAlongHull(Node3D n)
    {
        float lo = float.MaxValue, hi = float.MinValue;
        void Walk(Node x)
        {
            if (x is VisualInstance3D v)
            {
                Aabb a = VisAabb(v);
                lo = Mathf.Min(lo, a.Position.Z);
                hi = Mathf.Max(hi, a.End.Z);
            }
            foreach (Node c in x.GetChildren()) Walk(c);
        }
        Walk(n);
        return hi < lo || hi - lo < 2f * _sp;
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
        _follow.Add(new Follow { N = n, Rest = n.Transform, Applied = n.Transform, Z = z });
    }

    /// <summary>Station coordinate of z: integer part = station below, fraction = share of the next one.</summary>
    private float StationOf(float z) => Mathf.Clamp((z - _z0) / _sp, 0f, _nSt - 1.001f);

    /// <summary>Bow weight (0 stern half, 1 bow half; bow is -Z) of a station, and of any z between stations.</summary>
    private float StationW(int j) => _z0 + j * _sp < _hz ? 1f : 0f;
    private float BowWeight(float z)
    {
        float u = StationOf(z);
        int j = (int)u;
        return Mathf.Lerp(StationW(j), StationW(j + 1), u - j);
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
        int ns = src.GetSurfaceCount();
        var arrs = new Godot.Collections.Array[ns];
        int s0 = int.MaxValue, s1 = 0;
        for (int s = 0; s < ns; s++)
        {
            arrs[s] = src.SurfaceGetArrays(s);
            foreach (Vector3 v in arrs[s][(int)Mesh.ArrayType.Vertex].AsVector3Array())
            {
                int j = (int)StationOf((m * v).Z);
                s0 = Mathf.Min(s0, j);
                s1 = Mathf.Max(s1, j + 1);
            }
        }
        if (s0 == int.MaxValue) return;
        var am = new ArrayMesh { ResourceName = src.ResourceName + "_keel" };
        for (int s = 0; s < ns; s++)
        {
            var arr = arrs[s];
            Vector3[] v = arr[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            int n = v.Length;
            var bones = new int[n * 4];
            var wts = new float[n * 4];
            for (int i = 0; i < n; i++)
            {
                float u = StationOf((m * v[i]).Z);
                int j = (int)u;
                bones[i * 4] = j - s0; bones[i * 4 + 1] = j + 1 - s0;
                wts[i * 4] = 1f - (u - j); wts[i * 4 + 1] = u - j;
            }
            arr[(int)Mesh.ArrayType.Bones] = bones;
            arr[(int)Mesh.ArrayType.Weights] = wts;
            PrepVerts += n;
            Mesh.PrimitiveType prim = src is ArrayMesh sa ? sa.SurfaceGetPrimitiveType(s) : Mesh.PrimitiveType.Triangles;
            am.AddSurfaceFromArrays(prim, arr);
            am.SurfaceSetMaterial(s, src.SurfaceGetMaterial(s));
        }
        var sk = new Skeleton3D { Name = "KeelSkel" };
        var skin = new Skin();
        for (int j = s0; j <= s1; j++)
        {
            sk.AddBone($"st{j}");
            skin.AddBind(j - s0, Transform3D.Identity);
        }
        mi.AddChild(sk);
        _seen.Add(sk.GetInstanceId());
        mi.Mesh = am;
        mi.Skin = skin;
        mi.Skeleton = mi.GetPathTo(sk);
        _skinned.Add(new Skinned { Mi = mi, Sk = sk, S0 = s0, N = s1 - s0 + 1 });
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
        if (_active) _t += (float)delta;
        _rescan -= (float)delta;
        if (_rescan <= 0f)
        {
            // holes, fires and decals added after the break follow too
            _rescan = 0.5f;
            float lo = 0, hi = 0;
            Scan(_vis, false, ref lo, ref hi);
        }
        if (_toSkin.Count > 0) SkinSome(_active ? 4.0 : 2.5);
        if (_active) Apply(PoseAt(_t));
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
            Transform3D pS = mi * dS * m, pB = mi * dB * m;
            for (int b = 0; b < s.N; b++) SetBone(s.Sk, b, StationW(s.S0 + b) > 0.5f ? pB : pS);
        }
        foreach (var f in _follow)
        {
            if (!IsInstanceValid(f.N) || f.N.GetParent() is not Node3D par) continue;
            if (!f.N.Transform.IsEqualApprox(f.Applied)) f.Rest = f.N.Transform;   // its own code moved it
            Transform3D mp = visInv * par.GlobalTransform;
            Transform3D x = mp.AffineInverse() * D(p, BowWeight(f.Z)) * mp * f.Rest;
            f.N.Transform = x;
            f.Applied = x;
        }
    }

    private static void SetBone(Skeleton3D sk, int b, Transform3D x)
    {
        sk.SetBonePosePosition(b, x.Origin);
        sk.SetBonePoseRotation(b, x.Basis.Orthonormalized().GetRotationQuaternion());
    }

    // ------------------------------------------------------------------ tears

    /// <summary>Torn openings in both hull sides at the break (the hull hole system with a tall, cold, fireless tear),
    /// made in the hit frame before the hull moves; they are children of the hull mesh, so they bend with it.</summary>
    private void Tears()
    {
        var s = KeelBreakSettings.Shared;
        if (!s.Tears || DisplayServer.GetName() == "headless" || _ship.GetParent() == null) return;
        // the hole is built from the hull's rest shape and parented to the hull mesh, so it can be made after the
        // hull has moved and rides its half from then on: one side per frame, as the plating fails at the peak
        float tPeak = s.TimeToPeak + s.Hang * 0.5f;
        F.After(_ship.GetParent(), tPeak, () => { if (IsInstanceValid(_ship)) Tear(1f); });
        F.After(_ship.GetParent(), tPeak + 0.25f, () => { if (IsInstanceValid(_ship)) Tear(-1f); });
    }

    private void Tear(float sg)
    {
        var s = KeelBreakSettings.Shared;
        // ray in the hull's rest frame: the visual transform without the bend
        Transform3D g = _vis.GlobalTransform;
        float y = Mathf.Lerp(0f, _deckY, 0.35f);
        {
            Vector3 outside = g * new Vector3(sg * (_ship.Beam * 0.5f + 25f), y, _hz + _rng.RandfRange(-1f, 1f));
            Vector3 inward = g.Basis * new Vector3(-sg, 0f, 0f);
            var hit = Weapons.Damage.HullProbe.Ray(_ship, outside, inward, 60f);
            if (!hit.Ok) return;
            float d = s.TearWidth * Mathf.Sqrt(_ship.Length / s.RefLength) * Mathf.Max(_strength, 0.3f);
            var spec = new Weapons.Damage.HoleSpec
            {
                Name = "keel tear", DiameterMin = d * 0.85f, DiameterMax = d * 1.15f, AspectMin = s.TearAspect * 0.85f, AspectMax = s.TearAspect * 1.15f,
                PetalsMin = 5, PetalsMax = 8, PetalLenMin = 0.3f, PetalLenMax = 0.55f, InwardMin = 0.4f, InwardMax = 0.6f, RadialC = 2.2f,
                StreakMin = 1f, StreakMax = 2f, Smoke = 0.35f, Fire = 0f, SecondaryMin = 0, SecondaryMax = 0, Vent = false, Cavity = "Heavy",
                Glow = 0f, GlowRate = 1f,
            };
            // long axis of the hole follows the flight direction: a steep upward "flight" stands the tear up the side
            Vector3 dir = (inward * 0.35f + Vector3.Up).Normalized();
            Weapons.Damage.HoleDamage.Apply(_ship, hit, dir, spec);
            float lo = 0, hi = 0;
            Scan(_vis, false, ref lo, ref hi);   // pick the new hole up now, not at the next rescan
            Apply(PoseAt(_t));
        }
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

        // 1. sheets of water streaming off the lifted hull sides (0.1-1.5 s), foam fringe where they land
        F.After(world, 0.1f, () =>
        {
            foreach (float sg in new[] { -1f, 1f })
            {
                Vector3 at = Beside(hz, sg, peak * 0.55f, 0.3f);
                F.Burst(world, new F.Spec
                {
                    Amount = Mathf.Clamp(Mathf.RoundToInt(span * 6f), 80, 300), LifeMin = 0.6f, LifeMax = 1.0f, EmitSphere = false,
                    EmitBox = new Vector3(0.2f, peak * 0.45f, span * 0.5f), Direction = new Vector3(sg * 0.35f, -1f, 0f).Normalized(), Spread = 6f,
                    SpeedMin = 0.4f, SpeedMax = 1.2f, Tau = 3f, Gravity = new Vector3(0, -9.8f, 0), SizeStart = 3.5f, SizeEnd = 4.5f, SizeRand = 0.25f,
                    GrowthPow = 1f, FadeIn = 0.08f, FadeOut = 0.35f, Opacity = 0.55f, ColorStart = new Color(0.96f, 0.97f, 0.98f),
                    ColorEnd = new Color(0.94f, 0.96f, 0.97f), AlignVelocity = true, Stretch = 0.1f, Draw = F.Draw.Water, WaterFrames = F.WaterFrames.Jet,
                    Erode = 0.5f, Edge = 0.35f, Solid = 0.4f, Roundness = 0.25f, Translucency = 0.75f, SoftDistance = 0.6f, MinAngle = 0.0012f, Spin = 0f,
                    FloorY = -0.2f, VisibleRadius = span + 100f, EmitTime = 1.4f, FixedFps = 60,
                }, at, yawB, "KeelShed");
                for (int i = -1; i <= 1; i++)
                    Weapons.Fx.SeaFoam.At(world, Beside(hz + i * span * 0.33f, sg, 0f, 2f), span * 0.22f, 30f, 0.9f, 0.6f, 0.8f);
            }
        });
        // 2. slaps at bow and stern as the ends dip
        F.After(world, t1 * 0.85f, () =>
        {
            foreach (float zz in new[] { -_halfL * 0.85f, _halfL * 0.85f })
                foreach (float sg in new[] { -1f, 1f })
                {
                    var slap = SlamSpec(5f, 6f, 14, sg);
                    slap.Direction = new Vector3(sg * 0.9f, 0.45f, 0f).Normalized();
                    F.Burst(world, slap, Beside(zz, sg, 0.2f, 3f), yawB, "KeelSlap");
                    Weapons.Fx.SeaFoam.At(world, Beside(zz, sg, 0f, 2f), 8f, 20f, 0.8f, 0.6f, 0.5f);
                }
        });
        // 3. drop and slam: spray fans flung out from both sides along midships, rolling mist, foam ring
        F.After(world, t2 - 0.2f, () =>
        {
            foreach (float sg in new[] { -1f, 1f })
            {
                F.Burst(world, SlamSpec(s.SlamHeight * _strength, span * 0.5f, Mathf.Clamp(Mathf.RoundToInt(span * 2.5f), 30, 120), sg),
                    Beside(hz, sg, 0.5f, 0.5f), yawB, "KeelSlam");
                F.Burst(world, new F.Spec
                {
                    Amount = Mathf.Clamp(Mathf.RoundToInt(span * 0.3f), 6, 16), LifeMin = 3f, LifeMax = 4.5f, EmitSphere = false,
                    EmitBox = new Vector3(2f, 1f, span * 0.5f), Direction = new Vector3(sg, 0.35f, 0f).Normalized(), Spread = 15f,
                    SpeedMin = 4f, SpeedMax = 9f, Tau = 1.2f, Gravity = new Vector3(0, -0.6f, 0), Wind = F.WindVelocity(0.5f),
                    SizeStart = 10f, SizeEnd = 20f, SizeRand = 0.3f, GrowthPow = 1.4f, FadeIn = 0.1f, FadeOut = 0.6f, Opacity = 0.35f,
                    ColorStart = new Color(0.93f, 0.95f, 0.96f), ColorEnd = new Color(0.9f, 0.93f, 0.95f), Draw = F.Draw.Water,
                    WaterFrames = F.WaterFrames.Mist, Erode = 0.35f, Edge = 0.45f, Solid = 0.15f, Roundness = 0.7f, Translucency = 0.85f,
                    SoftDistance = 3f, MinAngle = 0.0018f, VisibleRadius = span + 150f, EmitTime = 0.4f, FixedFps = 30,
                }, Beside(hz, sg, 3f, 5f), yawB, "KeelSlamMist2");
                for (int i = -1; i <= 1; i++)
                    Weapons.Fx.SeaFoam.At(world, Beside(hz + i * span * 0.35f, sg, 0f, 8f), span * 0.3f, 45f, 0.95f, 0.8f, 1.5f);
            }
        });
        // 4. the break boils and vents: churned foam spreading over the awash deck, pulsing upwellings, a grey plume
        F.After(world, t2, () =>
        {
            if (!IsInstanceValid(_ship)) return;
            Vector3 mid = (_ship.GlobalTransform * new Vector3(0f, 0f, hz)) with { Y = 0f };
            Weapons.Fx.SeaFoam.At(world, mid, s.BoilRadius, s.BoilTime * 1.5f, 1f, 0.95f, 1.5f);
            // grey plume from the gap: one burst every 6 s (a burst cannot outlast its particles' life)
            int puffs = Mathf.Max(1, Mathf.CeilToInt(s.BoilTime * 0.8f / 6f));
            for (int i = 0; i < puffs; i++)
            {
                float fade = 1f - (float)i / puffs * 0.6f;
                F.After(world, i * 6f, () =>
                {
                    if (!IsInstanceValid(_ship) || !IsInstanceValid(_vis)) return;
                    Vector3 gap = _vis.GlobalTransform * (D(PoseAt(_t), 0.5f) * new Vector3(0f, _deckY, hz));
                    F.Burst(world, new F.Spec
                    {
                        Amount = 14, LifeMin = 8f, LifeMax = 12f, EmitBox = new Vector3(_ship.Beam * 0.3f, 0.5f, 2.5f),
                        Direction = Vector3.Up, Spread = 12f, SpeedMin = 2.5f, SpeedMax = 5f, Tau = 2.5f, RiseStart = 1.6f, RiseEnd = 0.4f,
                        Wind = F.WindVelocity(0.9f), Swirl = 0.6f, SizeStart = 7f, SizeEnd = 24f, SizeRand = 0.3f, GrowthPow = 1.4f, FadeIn = 0.12f,
                        FadeOut = 0.5f, Opacity = 0.6f * fade, ColorStart = new Color(0.55f, 0.55f, 0.54f), ColorEnd = new Color(0.7f, 0.7f, 0.69f),
                        Roundness = 0.55f, Translucency = 0.5f, Density = 1f, SoftDistance = 3f, MinAngle = 0.002f, Spin = 0.1f,
                        VisibleRadius = 300f, EmitTime = 6f, FixedFps = 30,
                    }, gap, default, "KeelVent");
                });
            }
            // upwellings: low, soft, scattered bursts of churned water on both sides, never one ball in one place
            int pulses = Mathf.Clamp(Mathf.RoundToInt(s.BoilTime * 0.8f / 0.8f), 0, 80);
            for (int i = 0; i < pulses; i++)
            {
                float sg = _rng.Randf() < 0.5f ? 1f : -1f;
                float dz = _rng.RandfRange(-12f, 12f);
                float o = _rng.RandfRange(1f, 9f);
                F.After(world, i * 0.8f + _rng.RandfRange(0f, 0.6f), () =>
                {
                    if (!IsInstanceValid(_ship)) return;
                    BlastFx.Billow(world, Beside(hz + dz, sg, 0f, o), 1.5f + _rng.RandfRange(0f, 1.5f), 4.5f, default, 0.45f, 3, 2.2f);
                });
            }
            // the deck goes awash from both edges: foam spreads along the sunken span as the V deepens,
            // and a foam line forms where each lifted end now cuts the surface
            float lateT = s.LateSagTime * Mathf.Sqrt(L / s.RefLength);
            for (int i = 1; i <= 4; i++)
            {
                float when = lateT * (0.15f + 0.22f * i);
                float reach = span * (0.15f + 0.12f * i);
                F.After(world, when, () =>
                {
                    if (!IsInstanceValid(_ship)) return;
                    foreach (float dz in new[] { -reach, reach })
                        Weapons.Fx.SeaFoam.At(world, (_ship.GlobalTransform * new Vector3(0f, 0f, hz + dz)) with { Y = 0f },
                            s.BoilRadius * 0.7f, s.BoilTime, 0.9f, 0.85f, 3f);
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
            Direction = new Vector3(sg * 0.8f, 0.6f, 0f).Normalized(), Spread = 16f, SpeedMin = v0 * 0.6f, SpeedMax = v0 * 1.25f,
            Tau = 1.2f, Gravity = new Vector3(0, -9.8f, 0), Wind = F.WindVelocity(0.5f), SizeStart = Mathf.Max(2.5f, h * 0.3f),
            SizeEnd = Mathf.Max(3.5f, h * 0.45f), SizeRand = 0.35f, GrowthPow = 1f, FadeIn = 0.03f, FadeOut = 0.4f, Opacity = 0.85f,
            ColorStart = new Color(0.97f, 0.98f, 0.99f), ColorEnd = new Color(0.93f, 0.95f, 0.97f), AlignVelocity = true, Stretch = 0.2f,
            Draw = F.Draw.Water, WaterFrames = F.WaterFrames.Jet, Erode = 0.7f, Edge = 0.3f, Solid = 0.45f, Roundness = 0.35f,
            Translucency = 0.7f, SoftDistance = 1f, MinAngle = 0.0018f, Spin = 0f, FloorY = -0.4f, VisibleRadius = halfSpan * 2f + 120f,
            EmitTime = 0.25f, FixedFps = 60,
        };
    }
}
