using Godot;
using NavalWargame.Ships;

namespace NavalWargame.Weapons;

/// <summary>The missile as an incoming projectile for ship defences (see Threats.cs).</summary>
public partial class Missile : IThreat
{
    /// <summary>Seeker-type hook: a free-text type from the weapon's settings (<see cref="NsmSettings.SeekerType"/>).
    /// Decoys fool a missile only when its type is on their list.</summary>
    public string SeekerType { get; set; } = NsmSettings.Default.SeekerType;
    /// <summary>Unified seeker family for <see cref="Ew.CountermeasureRules"/> (optional per-instance override; defaults to <see cref="Settings"/>).</summary>
    public Ew.SeekerType? SeekerFamilyOverride { get; set; }
    public Ew.SeekerType SeekerFamily => SeekerFamilyOverride ?? (Settings != null ? Settings.EffectiveSeekerType() : Ew.CountermeasureRules.ParseSeekerType(SeekerType));
    /// <summary>Seeker ECCM grade (0-1) from <see cref="Settings"/> (or optional override).</summary>
    public float? EccmGradeOverride { get; set; }
    public float EccmGrade => EccmGradeOverride ?? Settings?.EccmGrade ?? 0.25f;
    public bool HomeOnJamEnabled => HomeOnJam;
    /// <summary>See <see cref="NsmSettings.SeekerOnDistance"/>. Latches on once switched on.</summary>
    public bool SeekerActive => _seekerOn;
    public bool SeekerSees(Vector3 point)
    {
        if (!_seekerOn) return false;
        Vector3 rel = point - GlobalPosition;
        float d = rel.Length();
        if (d > SeekerRange) return false;
        if (d < 1f) return true;
        Vector3 nose = Velocity.LengthSquared() > 1f ? Velocity.Normalized() : -GlobalBasis.Z;
        return nose.AngleTo(rel / d) <= Mathf.DegToRad(SeekerConeWidth * 0.5f);
    }
    public Vector3 ThreatPosition => GlobalPosition;
    public Vector3 ThreatVelocity => Velocity;
    /// <summary>Null once a decoy has pulled the missile off, or before a track-cued missile has paired onto a ship.</summary>
    public Ship ThreatTarget => Seduced ? null : (LockedShip ?? Target);
    public Ship ThreatLauncher => LauncherShip;
    public int ThreatSide => LaunchSide;
    public bool ThreatAlive => IsInstanceValid(this) && !_done && IsInsideTree() && !IsQueuedForDeletion();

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
