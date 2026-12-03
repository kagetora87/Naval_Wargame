using Godot;
using NavalWargame.Ships;

namespace NavalWargame.Weapons;

/// <summary>The missile as an incoming projectile for ship defences (see Threats.cs).</summary>
public partial class Missile : IThreat
{
    /// <summary>NSM homes on an imaging infrared picture, so chaff does nothing to it.</summary>
    public SeekerKind Seeker { get; set; } = SeekerKind.ElectroOptical;
    public Vector3 ThreatPosition => GlobalPosition;
    public Vector3 ThreatVelocity => Velocity;
    public Ship ThreatTarget => Target;
    public bool ThreatAlive => IsInstanceValid(this) && !_done && IsInsideTree();

    public override void _EnterTree() => ThreatPicture.Register(this);
    public override void _ExitTree() => ThreatPicture.Unregister(this);

    /// <summary>Shot down: no warhead effect, trails are left to fade, the caller draws the burst and debris.</summary>
    public bool Destroy(Vector3 at)
    {
        if (!ThreatAlive) return false;
        GD.Print($"NSM destroyed in the air t={T:0.00} at {GlobalPosition} speed={Speed:0}");
        if (_trail != null && IsInstanceValid(_trail))
        {
            // still boosting: leave the booster trail in the world like a separation does
            Node world = GetParent();
            Transform3D tt = _trail.GlobalTransform;
            _trail.GetParent().RemoveChild(_trail);
            world.AddChild(_trail);
            _trail.GlobalTransform = tt;
            _trail.Emitting = false;
            Fx.Fx.FreeAfter(_trail, 26f);
            _trail = null;
            _sparks = null;
        }
        Impact = null;
        Finish(at, Velocity.LengthSquared() > 1f ? Velocity.Normalized() : -GlobalBasis.Z, false);
        return true;
    }
}
