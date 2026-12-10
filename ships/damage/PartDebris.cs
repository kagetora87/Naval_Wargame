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
        if (Ship != null && IsInstanceValid(Ship) && !Ship.Sunk && Ship.Visual != null)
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

    private void Land(Weapons.Damage.HullProbe.Hit h)
    {
        float speed = Velocity.Length();
        if (h.Normal.Y < 0.55f || (_bounces == 0 && speed > 6f))
        {
            // wall, or the first hard landing: lose most of the speed, glance off once
            Velocity = Velocity.Bounce(h.Normal) * (h.Normal.Y < 0.55f ? 0.25f : 0.22f);
            Spin *= 0.5f;
            GlobalPosition = h.Point + h.Normal * (Rest + 0.02f);
            _bounces++;
            if (_bounces > 3) Settle(h);
            return;
        }
        Settle(h);
    }

    private void Settle(Weapons.Damage.HullProbe.Hit h)
    {
        // lie down: turn the piece so its thinnest side faces the deck, keep its heading
        var b = GlobalBasis.Orthonormalized();
        int thin = 0; var size = Extent();
        if (size.Y < size[thin]) thin = 1;
        if (size.Z < size[thin]) thin = 2;
        Vector3 axis = b[thin];
        var q = new Quaternion(axis.Dot(h.Normal) >= 0 ? axis : -axis, h.Normal);
        var settled = (new Basis(q) * b).Orthonormalized();
        var pos = h.Point + h.Normal * (size[thin] * 0.5f);
        // the piece's middle must sit on something: one that would hang over an edge slides off and keeps falling
        if (Ship != null && IsInstanceValid(Ship) && _slides < 3)
        {
            var mid = settled * _centre + pos;
            if (!ShipRay.Cast(Ship, mid + Vector3.Up * 0.3f, mid + Vector3.Down * (size[thin] + 0.8f), this).Ok)
            {
                _slides++;
                Vector3 off = mid - h.Point; off.Y = 0;
                if (off.LengthSquared() < 1e-4f) off = mid - Ship.GlobalPosition; off.Y = 0;
                Velocity = off.Normalized() * 1.8f + Vector3.Down * 0.5f + Ship.Forward * Ship.Speed;
                Spin = off.Normalized().Cross(Vector3.Up) * -1.2f;
                GlobalPosition = h.Point + h.Normal * (Rest + 0.05f) + off.Normalized() * 0.2f;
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
    private Vector3 _centre;
    private int _flat = -1;

    private Vector3 Extent()
    {
        var box = new Aabb();
        bool first = true;
        // every mesh below the piece (a torn-off radar or mount is a node tree), in the piece's own frame
        var inv = GlobalTransform.AffineInverse();
        var st = new System.Collections.Generic.Stack<Node>();
        foreach (Node c in GetChildren()) st.Push(c);
        while (st.Count > 0)
        {
            var c = st.Pop();
            foreach (Node k in c.GetChildren()) st.Push(k);
            if (c is VisualInstance3D vi && vi.Visible)
            {
                var a = (inv * vi.GlobalTransform) * vi.GetAabb();
                box = first ? a : box.Merge(a); first = false;
            }
        }
        _centre = first ? Vector3.Zero : box.GetCenter();
        return first ? Vector3.One * 0.4f : box.Size;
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
        if (_flat < 0)
        {
            var size = Extent(); _flat = 0;
            if (size.Y < size[_flat]) _flat = 1;
            if (size.Z < size[_flat]) _flat = 2;
        }
        var up = GlobalBasis[_flat].Normalized();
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
