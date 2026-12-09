using System;
using System.Collections.Generic;
using Godot;
using NavalWargame.Sensors.Emcon;
using NavalWargame.Ships;
using NavalWargame.Weapons.Ew;

namespace NavalWargame.Weapons.Aam;

/// <summary>
/// Kinematic Beyond-Visual-Range / WVR Air-to-Air Missile implementing <see cref="IThreat"/>.
/// Models boost-sustain-coast rocket propulsion, altitude-dependent aerodynamic drag,
/// midcourse radar datalink transitioning to an autonomous Pitbull active radar seeker
/// (registered in <see cref="EmitterRegistry"/> as <see cref="EmitterBand.ActiveSeeker"/>),
/// and high-G turn energy bleed / kinematic stall defeat.
/// </summary>
public partial class AamMissile : Node3D, IThreat
{
    public static readonly List<AamMissile> All = new();

    public int LaunchSide = -1;
    public string SettingsPath = AamSettings.Pl15Path;
    public AamSettings SettingsOverride;
    public AamSettings Settings => SettingsOverride ?? AamSettings.Load(SettingsPath);

    public Aircraft.Aircraft LauncherAircraft;
    public Aircraft.Aircraft TargetAircraft;
    public Node3D TargetNode;

    public float LauncherGimbalHalfAngleDeg = 60f;
    public Vector3 Velocity { get; private set; }
    public float Speed { get; private set; }
    public float FlightTime { get; private set; }
    public float DistanceFlownM { get; private set; }
    public float CurrentGLoad { get; private set; }
    public bool PitbullActive { get; private set; }
    public bool MidcourseDatalinkAlive { get; private set; } = true;
    public bool TargetNotching { get; private set; }
    public string Outcome { get; private set; }
    public bool Alive => Outcome == null;

    private Vector3 _lastKnownTargetPos;
    private Vector3 _lastKnownTargetVel;
    private IDecoy _seducedBy;
    private Node3D _visual;

    public event Action<AamMissile> WentPitbull;
    public event Action<AamMissile, string> Terminated;

    // ---- IThreat implementation ----
    public Vector3 ThreatPosition => GlobalPosition;
    public Vector3 ThreatVelocity => Velocity;
    public Ship ThreatTarget => TargetNode as Ship;
    public int ThreatSide => LaunchSide;
    public string SeekerType => Settings.SeekerKind == Ew.SeekerType.PassiveIir ? "ir" : "active_radar";
    public Ew.SeekerType SeekerFamily => Settings.SeekerKind;
    public float EccmGrade => Settings.EccmGrade;
    public bool SeekerActive => PitbullActive;
    public bool ThreatAlive => Alive && IsInsideTree();
    public bool Seduced => _seducedBy != null;

    public bool SeekerSees(Vector3 point)
    {
        if (!PitbullActive || !Alive) return false;
        Vector3 to = point - GlobalPosition;
        float dist = to.Length();
        if (dist > Settings.PitbullRangeM * 1.15f || dist < 1f) return false;
        Vector3 fwd = Velocity.LengthSquared() > 1f ? Velocity.Normalized() : -GlobalBasis.Z;
        float angDeg = Mathf.RadToDeg(Mathf.Acos(Mathf.Clamp(fwd.Dot(to / dist), -1f, 1f)));
        return angDeg <= Settings.SeekerConeHalfDeg;
    }

    public bool Destroy(Vector3 at)
    {
        if (!Alive) return false;
        Finish("DESTROYED");
        return true;
    }

    public bool Seduce(IDecoy decoy)
    {
        if (!Alive || decoy == null || _seducedBy != null || !PitbullActive) return false;
        _seducedBy = decoy;
        return true;
    }

    public override void _EnterTree()
    {
        if (!All.Contains(this)) All.Add(this);
        ThreatPicture.Register(this);
    }

    public override void _ExitTree()
    {
        All.Remove(this);
        ThreatPicture.Unregister(this);
        EmitterRegistry.Invalidate();
    }

    /// <summary>Spawns and launches a live kinematic AAM inheriting launcher velocity and altitude.</summary>
    public static AamMissile Launch(
        Node world,
        Aircraft.Aircraft launcher,
        Aircraft.Aircraft target,
        string settingsPath = AamSettings.Pl15Path,
        AamSettings settingsOverride = null)
    {
        if (world == null || !IsInstanceValid(world) || launcher == null || !IsInstanceValid(launcher))
            return null;

        var m = new AamMissile
        {
            Name = $"AAM_{(settingsOverride ?? AamSettings.Load(settingsPath)).ShortName.Replace('-', '_')}",
            LaunchSide = launcher.Side,
            SettingsPath = settingsPath,
            SettingsOverride = settingsOverride,
            LauncherAircraft = launcher,
            TargetAircraft = target,
            TargetNode = target,
            Position = launcher.GlobalPosition + launcher.Forward * 12f,
        };
        Vector3 initVel = launcher.Forward * Mathf.Max(launcher.Speed, 120f);
        m.Velocity = initVel;
        m.Speed = initVel.Length();
        if (target != null && IsInstanceValid(target))
        {
            m._lastKnownTargetPos = target.GlobalPosition;
            m._lastKnownTargetVel = target.Forward * target.Speed;
        }
        else
        {
            m._lastKnownTargetPos = launcher.GlobalPosition + launcher.Forward * 50000f;
        }

        world.AddChild(m);
        m.GlobalPosition = launcher.GlobalPosition + launcher.Forward * 12f;
        m.InitVisualAndSeeker();
        return m;
    }

    private void InitVisualAndSeeker()
    {
        var s = Settings;
        if (!s.RequiresMidcourseDatalink)
        {
            PitbullActive = true;
            EmitterRegistry.Invalidate();
        }
        if (DisplayServer.GetName() != "headless" && !string.IsNullOrEmpty(s.ModelPath)
            && ResourceLoader.Exists(s.ModelPath) && GD.Load<PackedScene>(s.ModelPath) is PackedScene ps)
        {
            _visual = ps.Instantiate<Node3D>();
            AddChild(_visual);
        }
        OrientAlongVelocity();
    }

    public override void _Process(double delta)
    {
        if (!Alive) return;
        float dt = (float)delta;
        if (dt <= 0f) return;

        var s = Settings;
        FlightTime += dt;
        if (FlightTime >= s.MaxFlightTimeSec)
        {
            Finish("TIMEOUT");
            return;
        }

        // 1. Resolve live target state & midcourse datalink / Pitbull transition
        Node3D liveTarget = TargetAircraft != null && IsInstanceValid(TargetAircraft) ? TargetAircraft : TargetNode;
        bool hasLiveTarget = liveTarget != null && IsInstanceValid(liveTarget) && liveTarget.IsInsideTree();
        Vector3 livePos = hasLiveTarget ? liveTarget.GlobalPosition : _lastKnownTargetPos;
        Vector3 liveVel = TargetAircraft != null && IsInstanceValid(TargetAircraft)
            ? TargetAircraft.Forward * TargetAircraft.Speed
            : Vector3.Zero;

        float distToTarget = GlobalPosition.DistanceTo(livePos);

        if (!PitbullActive && hasLiveTarget && distToTarget <= s.PitbullRangeM)
        {
            PitbullActive = true;
            EmitterRegistry.Invalidate();
            WentPitbull?.Invoke(this);
        }

        if (!PitbullActive && s.RequiresMidcourseDatalink)
        {
            MidcourseDatalinkAlive = IsLauncherDatalinkValid(livePos);
            if (MidcourseDatalinkAlive && hasLiveTarget)
            {
                _lastKnownTargetPos = livePos;
                _lastKnownTargetVel = liveVel;
            }
            else
            {
                _lastKnownTargetPos += _lastKnownTargetVel * dt;
            }
        }
        else if (PitbullActive && hasLiveTarget)
        {
            // Check Doppler notch degradation against look-down active RF seeker
            TargetNotching = IsTargetInDopplerNotch(GlobalPosition, livePos, liveVel, s.SeekerKind);
            if (!TargetNotching)
            {
                _lastKnownTargetPos = livePos;
                _lastKnownTargetVel = liveVel;
            }
            else
            {
                // Notch degrades seeker update (noisy/coasted aimpoint)
                _lastKnownTargetPos += _lastKnownTargetVel * dt * 0.5f;
            }
        }

        // 2. Determine aimpoint (decoy if seduced, else lead intercept)
        Vector3 aimPoint;
        if (_seducedBy != null && _seducedBy.DecoyAlive)
        {
            aimPoint = _seducedBy.DecoyPosition;
        }
        else
        {
            float tti = Mathf.Clamp(distToTarget / Mathf.Max(Speed, 200f), 0f, 12f);
            aimPoint = _lastKnownTargetPos + _lastKnownTargetVel * tti * 0.75f;
        }

        // 3. Proportional turn with G-limit & induced turn energy bleed
        Vector3 curDir = Velocity.LengthSquared() > 1f ? Velocity.Normalized() : -GlobalBasis.Z;
        Vector3 desiredDir = (aimPoint - GlobalPosition);
        desiredDir = desiredDir.LengthSquared() > 1f ? desiredDir.Normalized() : curDir;

        float maxTurnRad = (s.MaxG * 9.81f / Mathf.Max(Speed, 80f)) * dt;
        float dot = Mathf.Clamp(curDir.Dot(desiredDir), -1f, 1f);
        float angleRad = Mathf.Acos(dot);
        Vector3 newDir = curDir;
        float actualTurnRad = 0f;
        if (angleRad > 1e-4f)
        {
            actualTurnRad = Mathf.Min(angleRad, maxTurnRad);
            Vector3 axis = curDir.Cross(desiredDir);
            if (axis.LengthSquared() > 1e-6f)
                newDir = curDir.Rotated(axis.Normalized(), actualTurnRad).Normalized();
        }
        CurrentGLoad = (actualTurnRad / dt) * Speed / 9.81f;

        // 4. Boost-sustain-coast energy update + altitude-density drag + turn bleed
        float thrustAccel = 0f;
        if (FlightTime <= s.BoostDurationSec && s.BoostDurationSec > 0.01f)
            thrustAccel = s.BoostDeltaVMps / s.BoostDurationSec;
        else if (FlightTime <= s.BoostDurationSec + s.SustainDurationSec && s.SustainDurationSec > 0.01f)
            thrustAccel = s.SustainDeltaVMps / s.SustainDurationSec;

        float rho = AamSettings.AirDensityRatio(GlobalPosition.Y);
        float paraDrag = s.BaseDragCoeff * rho * Speed * Speed;
        float turnDrag = s.TurnEnergyBleedPer10GSq * (CurrentGLoad / 10f) * (CurrentGLoad / 10f);
        Speed = Mathf.Clamp(Speed + (thrustAccel - paraDrag - turnDrag) * dt, 0f, s.MaxSpeedMps);

        if (FlightTime > s.BoostDurationSec && Speed < s.MinInterceptSpeedMps)
        {
            Finish("STALL_DEFEAT");
            return;
        }

        Vector3 prevPos = GlobalPosition;
        Velocity = newDir * Speed;
        GlobalPosition = prevPos + Velocity * dt;
        DistanceFlownM += Speed * dt;
        OrientAlongVelocity();

        // 5. Proximity fuze intercept check (factored by target break-turn G & pulse-Doppler beaming!)
        if (hasLiveTarget && _seducedBy == null)
        {
            float dSeg = SegmentPointDistance(prevPos, GlobalPosition, livePos);
            if (dSeg <= s.KillRadiusM)
            {
                float targetG = TargetAircraft != null && IsInstanceValid(TargetAircraft) ? TargetAircraft.CurrentLateralG : 0f;
                Vector3 tgtVel = TargetAircraft != null && IsInstanceValid(TargetAircraft) ? TargetAircraft.Forward * TargetAircraft.Speed : Vector3.Zero;
                bool radarGuided = s.SeekerKind != Ew.SeekerType.PassiveIir;
                var cls = radarGuided ? InterceptorKinematicsClass.AreaSamOrBvrAam : InterceptorKinematicsClass.PointDefenseMissile;
                float manMult = TargetManeuverModel.EvaluatePkMultiplier(prevPos, livePos, tgtVel, targetG, cls, radarGuided);
                if (GD.Randf() <= Mathf.Clamp(0.92f * manMult, 0.15f, 0.98f))
                    Finish("HIT");
                else
                    Finish("MISS_EVADED");
                return;
            }
        }
        else if (_seducedBy != null && _seducedBy.DecoyAlive)
        {
            if (SegmentPointDistance(prevPos, GlobalPosition, _seducedBy.DecoyPosition) <= _seducedBy.DecoyRadius + 15f)
            {
                _seducedBy.Passed(GlobalPosition, newDir, Speed);
                Finish("SEDUCED");
                return;
            }
        }
    }

    private bool IsLauncherDatalinkValid(Vector3 targetPos)
    {
        if (LauncherAircraft == null || !IsInstanceValid(LauncherAircraft) || !LauncherAircraft.IsInsideTree())
            return false;
        if (!LauncherAircraft.RadarWorking)
            return false;
        float bearingDeg = EmconRules.BearingDeg(LauncherAircraft.GlobalPosition, targetPos);
        float off = Mathf.Abs(Mathf.PosMod(bearingDeg - LauncherAircraft.HeadingDeg + 180f, 360f) - 180f);
        return off <= LauncherGimbalHalfAngleDeg;
    }

    /// <summary>True when target flies within ±15° of perpendicular beam aspect (Doppler notch) against an active RF seeker.</summary>
    public static bool IsTargetInDopplerNotch(Vector3 missilePos, Vector3 targetPos, Vector3 targetVel, Ew.SeekerType seekerKind)
    {
        if (seekerKind != Ew.SeekerType.ActiveRf) return false;
        float spd = targetVel.Length();
        if (spd < 40f) return false;
        Vector3 los = (targetPos - missilePos) with { Y = 0f };
        Vector3 velXz = targetVel with { Y = 0f };
        if (los.LengthSquared() < 1f || velXz.LengthSquared() < 1f) return false;
        float cosAspect = Mathf.Abs(los.Normalized().Dot(velXz.Normalized()));
        return cosAspect <= Mathf.Cos(Mathf.DegToRad(75f)); // within 75°..105° beam notch
    }

    private void Finish(string outcome)
    {
        if (Outcome != null) return;
        Outcome = outcome;
        PitbullActive = false;
        ThreatPicture.Unregister(this);
        EmitterRegistry.Invalidate();
        Terminated?.Invoke(this, outcome);
        QueueFree();
    }

    private void OrientAlongVelocity()
    {
        if (Velocity.LengthSquared() < 1f) return;
        Vector3 dir = Velocity.Normalized();
        Vector3 up = Mathf.Abs(dir.Y) > 0.98f ? Vector3.Right : Vector3.Up;
        GlobalBasis = Basis.LookingAt(dir, up);
    }

    private static float SegmentPointDistance(Vector3 a, Vector3 b, Vector3 p)
    {
        Vector3 ab = b - a;
        float lenSq = ab.LengthSquared();
        if (lenSq < 1e-6f) return a.DistanceTo(p);
        float t = Mathf.Clamp((p - a).Dot(ab) / lenSq, 0f, 1f);
        return (a + ab * t).DistanceTo(p);
    }
}
