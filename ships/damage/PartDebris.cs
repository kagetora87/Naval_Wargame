using Godot;
using NavalWargame.Weapons;

namespace NavalWargame.Ships.PartDamage;

/// <summary>
/// One loose piece of a ship (a whip, a rail section, a boat, a radar antenna, a mast top): waits in place for its
/// turn (blasts release pieces over a fraction of a second), flies on a ballistic arc with tumble and air drag, may
/// land on the ship (one small bounce, then it stays as wreckage riding the ship), or falls into the sea with a splash
/// and either sinks (metal) or floats and drifts (boats, rafts, composite) until it founders.
/// </summary>
public partial class PartDebris : Node3D
{
    public enum Weight { Light, Medium, Heavy }
    public Ship Ship;
    public Vector3 Velocity;          // world, set on release
    public Vector3 Spin;              // world axis * rad/s
    public float Delay;
    public bool Floats;
    public Weight W;
    /// <summary>Half the smallest extent (m): how far the origin sits above a deck it lies on.</summary>
    public float Rest = 0.2f;
    /// <summary>Largest extent (m), for the splash.</summary>
    public float Size = 1f;

    private enum State { Waiting, Flying, OnDeck, Floating, Sinking }
    public string StateName => _st.ToString();
    /// <summary>World direction of the piece's flattest side (tests).</summary>
    public Vector3 FlatAxis { get { Shape(out _, out var t, out _); return (GlobalBasis.Orthonormalized() * t).Normalized(); } }
    private State _st = State.Waiting;
    private Transform3D _local;       // relative to the ship visual while waiting
    private int _bounces;
    private bool _init;
    private float _t, _floatT;
    private Vector3 _drift;
    private readonly RandomNumberGenerator _rng = new();
    public static int Live;

    public override void _Ready()
    {
        _rng.Randomize();
        TopLevel = true;
        Name = "Debris";
        Live++;
    }

    public override void _ExitTree() => Live--;

    public override void _Process(double delta)
    {
        float dt = Mathf.Min((float)delta, 0.05f);
        _t += dt;
        switch (_st)
        {
            case State.Waiting:
                if (!_init) { _init = true; if (Ship?.Visual != null) _local = Ship.Visual.GlobalTransform.AffineInverse() * GlobalTransform; }
                else if (Ship?.Visual != null && IsInstanceValid(Ship)) GlobalTransform = Ship.Visual.GlobalTransform * _local;
                if (_t >= Delay) { _st = State.Flying; _t = 0f; }
                break;
            case State.Flying: Fly(dt); break;
            case State.Floating: Float(dt); break;
            case State.Sinking:
                GlobalPosition += Vector3.Down * 1.6f * dt;
                RotateObjectLocal(Vector3.Right, 0.3f * dt);
                if (GlobalPosition.Y < -25f) QueueFree();
                break;
        }
    }

    private void Fly(float dt)
    {
        float drag = W == Weight.Light ? 0.25f : W == Weight.Medium ? 0.12f : 0.04f;
        Velocity += Vector3.Down * 9.81f * dt;
        Velocity *= Mathf.Max(0f, 1f - drag * dt);
        Vector3 from = GlobalPosition, to = from + Velocity * dt;
        if (Spin.LengthSquared() > 1e-6f)
        {
            var b = new Basis(Spin.Normalized(), Spin.Length() * dt) * GlobalBasis;
            GlobalBasis = b.Orthonormalized();
        }
        // structure: only when the piece is near its ship
        if (!_clear && Ship != null && IsInstanceValid(Ship) && !Ship.Sunk && Ship.Visual != null)
        {
            var near = Ship.Visual.ToLocal(from);
            if (Mathf.Abs(near.Z) < Ship.Length * 0.6f && Mathf.Abs(near.X) < Ship.Beam && near.Y < 60f)
            {
                Vector3 dir = (to - from);
                Vector3 ext = dir.Normalized() * Rest;
                var h = ShipRay.Cast(Ship, from, to + ext, this);
                if (h.Ok)
                {
                    Land(h);
                    return;
                }
            }
        }
        GlobalPosition = to;
        if (to.Y <= 0.2f)
        {
            float sz = Mathf.Clamp(Size * 2.5f / 35f, 0.04f, 0.6f);
            Splash.Water(GetParent(), to with { Y = 0f }, sz, Velocity);
            if (Dbg) GD.Print($"debris water {Name} at {to} floats {Floats} size {Size:0.0}");
            if (Floats)
            {
                _st = State.Floating;
                _drift = new Vector3(Velocity.X, 0, Velocity.Z) * 0.1f;
                GlobalPosition = to with { Y = 0f };
            }
            else _st = State.Sinking;
            Velocity = Vector3.Zero;
        }
    }

    private static readonly bool Dbg = OS.GetEnvironment("PARTDMG_DEBUG") == "1";
    private void Land(Weapons.Damage.HullProbe.Hit h)
    {
        float speed = Velocity.Length();
        if (Dbg) GD.Print($"debris land {Name} at {h.Point} n {h.Normal} v {Velocity} bounces {_bounces} slides {_slides} rest {Rest} mesh {h.Mesh?.Name}");
        if (h.Normal.Y < 0.55f || (_bounces == 0 && speed > 6f))
        {
            // wall, or the first hard landing: lose most of the speed, glance off once
            Velocity = Velocity.Bounce(h.Normal) * (h.Normal.Y < 0.55f ? 0.25f : 0.22f);
            Spin *= 0.5f;
            GlobalPosition = h.Point + h.Normal * (Rest + 0.02f);
            _bounces++;
            // only a face it can lie on stops it: on a wall or a steep face (hx2: one settled on a 63 degree face and
            // stood on end) it slides down and off instead, and after many knocks it falls clear of the ship
            if (_bounces > 3 && h.Normal.Y >= 0.55f) Settle(h);
            else if (_bounces > 3)
            {
                Vector3 downSlope = (Vector3.Down - h.Normal * Vector3.Down.Dot(h.Normal)).Normalized();
                Velocity = downSlope * 2.5f + h.Normal * 1.2f;
                if (_bounces > 8) _clear = true;
            }
            return;
        }
        Settle(h);
    }

    private void Settle(Weapons.Damage.HullProbe.Hit h)
    {
        // lie down on its flattest side (from the shape of its vertices, not its box: a radar's box is a cube), keep its heading
        var b = GlobalBasis.Orthonormalized();
        Shape(out var meanL, out var thinL, out float half);
        Vector3 axis = (b * thinL).Normalized();
        var q = new Quaternion(axis.Dot(h.Normal) >= 0 ? axis : -axis, h.Normal);
        // knocked about on landing: it comes to rest turned, never squared up as it stood
        float yaw = (GD.Randf() * 2f - 1f) * Mathf.DegToRad(40f);
        var settled = (new Basis(h.Normal, yaw) * new Basis(q) * b).Orthonormalized();
        var pos = h.Point + h.Normal * half - settled * meanL;
        // it must rest on something under its middle and most of its footprint: one that would hang over an edge
        // tips toward the open side and keeps falling
        if (Ship != null && IsInstanceValid(Ship) && _slides < 3)
        {
            var mid = settled * meanL + pos;
            Vector3 drop = Vector3.Down * (half * 2f + 0.8f);
            bool Under(Vector3 p) => ShipRay.Cast(Ship, p + Vector3.Up * 0.3f, p + drop, this).Ok;
            Vector3 open = Vector3.Zero; int missing = 0;
            bool centre = Under(mid);
            for (int k = 0; k < 4; k++)
            {
                Vector3 c = mid + (settled * _ax1) * _h1 * 0.7f * (k < 2 ? 1f : -1f) + (settled * _ax2) * _h2 * 0.7f * (k % 2 == 0 ? 1f : -1f);
                if (!Under(c)) { missing++; open += c - mid; }
            }
            if (!centre || missing >= 2)
            {
                _slides++;
                Vector3 off = missing > 0 ? open : mid - h.Point; off.Y = 0;
                if (off.LengthSquared() < 1e-4f) off = mid - Ship.GlobalPosition; off.Y = 0;
                Velocity = off.Normalized() * 2.2f + Vector3.Down * 0.5f + Ship.Forward * Ship.Speed;
                Spin = off.Normalized().Cross(Vector3.Up) * -1.4f;
                GlobalPosition = h.Point + h.Normal * (Rest + 0.05f) + off.Normalized() * 0.3f;
                return;
            }
        }
        GlobalBasis = settled;
        GlobalPosition = pos;
        Velocity = Vector3.Zero; Spin = Vector3.Zero;
        _st = State.OnDeck;
        // ride the ship from now on
        var g = GlobalTransform;
        TopLevel = false;
        if (Ship?.Visual != null)
        {
            GetParent()?.RemoveChild(this);
            Ship.Visual.AddChild(this);
            GlobalTransform = g;
        }
        SetProcess(false);
    }

    private int _slides;
    /// <summary>For review logs: state, position, size and how upright the piece's flat side stands.</summary>
    public string Describe() => $"{Name} {_st} at {GlobalPosition} size {Size:0.0} floats {Floats} bounces {_bounces} slides {_slides} thin-axis up {(GlobalBasis.Orthonormalized() * _thinL).Normalized().Y:0.00}";
    private bool _clear;   // knocked about too often on steep faces: falls clear of the ship
    private bool _shaped;
    private Vector3 _meanL, _thinL = Vector3.Up;
    private float _half = 0.2f, _h1 = 0.2f, _h2 = 0.2f;
    private Vector3 _ax1 = Vector3.Right, _ax2 = Vector3.Back;

    /// <summary>The piece's flattest direction in its own frame: smallest spread of its vertices (Jacobi on the
    /// covariance), with the half thickness along it and the vertex centre. Computed once.</summary>
    private void Shape(out Vector3 mean, out Vector3 thin, out float half)
    {
        if (!_shaped)
        {
            _shaped = true;
            var pts = new System.Collections.Generic.List<Vector3>();
            var inv = GlobalTransform.AffineInverse();
            var st = new System.Collections.Generic.Stack<Node>();
            foreach (Node c in GetChildren()) st.Push(c);
            while (st.Count > 0)
            {
                var c = st.Pop();
                foreach (Node k in c.GetChildren()) st.Push(k);
                if (c is not MeshInstance3D mi || mi.Mesh == null || !mi.Visible || mi.Name.ToString().EndsWith("_Far")) continue;
                var xf = inv * mi.GlobalTransform;
                for (int si = 0; si < mi.Mesh.GetSurfaceCount(); si++)
                {
                    var arr = mi.Mesh.SurfaceGetArrays(si);
                    var v = arr[(int)Mesh.ArrayType.Vertex].AsVector3Array();
                    int step = Mathf.Max(1, v.Length / 1500);
                    for (int i = 0; i < v.Length; i += step) pts.Add(xf * v[i]);
                }
            }
            if (pts.Count >= 4)
            {
                Vector3 m = Vector3.Zero; foreach (var p in pts) m += p; m /= pts.Count;
                var a = new double[3, 3];
                foreach (var p in pts)
                {
                    var d = p - m;
                    for (int i = 0; i < 3; i++) for (int j = 0; j < 3; j++) a[i, j] += d[i] * d[j];
                }
                var ev = Jacobi(a, out var vec);
                int k = 0; if (ev[1] < ev[k]) k = 1; if (ev[2] < ev[k]) k = 2;
                _thinL = new Vector3((float)vec[0, k], (float)vec[1, k], (float)vec[2, k]).Normalized();
                _meanL = m;
                float lo = 0f, hi = 0f;
                foreach (var p in pts) { float t = (p - m).Dot(_thinL); lo = Mathf.Min(lo, t); hi = Mathf.Max(hi, t); }
                _half = Mathf.Max(0.03f, (hi - lo) * 0.5f);
                _meanL += _thinL * (hi + lo) * 0.5f;   // centre of the slab, so it rests on its face
                int k1 = (k + 1) % 3, k2 = (k + 2) % 3;
                _ax1 = new Vector3((float)vec[0, k1], (float)vec[1, k1], (float)vec[2, k1]).Normalized();
                _ax2 = new Vector3((float)vec[0, k2], (float)vec[1, k2], (float)vec[2, k2]).Normalized();
                float m1 = 0f, m2 = 0f;
                foreach (var p in pts) { var d = p - m; m1 = Mathf.Max(m1, Mathf.Abs(d.Dot(_ax1))); m2 = Mathf.Max(m2, Mathf.Abs(d.Dot(_ax2))); }
                _h1 = m1; _h2 = m2;
            }
        }
        mean = _meanL; thin = _thinL; half = _half;
    }

    private static double[] Jacobi(double[,] a, out double[,] v)
    {
        v = new double[3, 3] { { 1, 0, 0 }, { 0, 1, 0 }, { 0, 0, 1 } };
        for (int sweep = 0; sweep < 24; sweep++)
        {
            int p = 0, q = 1; double big = System.Math.Abs(a[0, 1]);
            if (System.Math.Abs(a[0, 2]) > big) { p = 0; q = 2; big = System.Math.Abs(a[0, 2]); }
            if (System.Math.Abs(a[1, 2]) > big) { p = 1; q = 2; big = System.Math.Abs(a[1, 2]); }
            if (big < 1e-12) break;
            double th = 0.5 * System.Math.Atan2(2 * a[p, q], a[q, q] - a[p, p]);
            double c = System.Math.Cos(th), s = System.Math.Sin(th);
            for (int k = 0; k < 3; k++)
            {
                double akp = a[k, p], akq = a[k, q];
                a[k, p] = c * akp - s * akq; a[k, q] = s * akp + c * akq;
            }
            for (int k = 0; k < 3; k++)
            {
                double apk = a[p, k], aqk = a[q, k];
                a[p, k] = c * apk - s * aqk; a[q, k] = s * apk + c * aqk;
            }
            for (int k = 0; k < 3; k++)
            {
                double vkp = v[k, p], vkq = v[k, q];
                v[k, p] = c * vkp - s * vkq; v[k, q] = s * vkp + c * vkq;
            }
        }
        return new[] { a[0, 0], a[1, 1], a[2, 2] };
    }

    private void Float(float dt)
    {
        _floatT += dt;
        var p = GlobalPosition;
        float sea = 0f;
        if (Ship?.Ocean != null && IsInstanceValid(Ship.Ocean)) sea = Ship.Ocean.HeightAt(new Vector2(p.X, p.Z));
        _drift = _drift.MoveToward(Vector3.Zero, 0.3f * dt);
        p += _drift * dt;
        float ride = -Rest * 0.6f;
        p.Y = Mathf.Lerp(p.Y, sea + ride, Mathf.Min(1f, 3f * dt));
        GlobalPosition = p;
        // lie flat on the swell: the piece's thinnest side faces up (plates, boats and spars float flat, never on end)
        Shape(out _, out var thinL, out _);
        var up = (GlobalBasis.Orthonormalized() * thinL).Normalized();
        if (up.Y < 0f) up = -up;
        var target = new Basis(new Quaternion(up, Vector3.Up)) * GlobalBasis;
        GlobalBasis = GlobalBasis.Slerp(target.Orthonormalized(), Mathf.Min(1f, 0.6f * dt)).Orthonormalized();
        if (_floatT > PartDamageSettings.Shared.FloatTime) _st = State.Sinking;
    }

    /// <summary>A mesh instance for a loose piece, with the draw settings of the part it came from.</summary>
    public static MeshInstance3D MakeVisual(ArrayMesh mesh, MeshInstance3D from)
    {
        var mi = new MeshInstance3D { Mesh = mesh, Name = "Piece" };
        if (from != null && IsInstanceValid(from))
        {
            mi.CastShadow = from.CastShadow;
            mi.VisibilityRangeEnd = from.VisibilityRangeEnd;
            mi.VisibilityRangeEndMargin = from.VisibilityRangeEndMargin;
            mi.VisibilityRangeFadeMode = from.VisibilityRangeFadeMode;
            mi.Layers = from.Layers;
        }
        return mi;
    }
}
