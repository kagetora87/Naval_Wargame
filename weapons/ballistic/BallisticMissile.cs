using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using NavalWargame.Sensors.Radar;
using NavalWargame.Ships;
using NavalWargame.Ships.Hulls;
using NavalWargame.Weapons.Damage.Rules;
using NavalWargame.Weapons.Fx;
using F = NavalWargame.Weapons.Fx.Fx;

namespace NavalWargame.Weapons.Ballistic;

public enum BallisticFlightPhase
{
    VerticalLaunch,
    BoostClimb,
    MidcourseBallistic,
    ReentryTerminalDive,
    Done,
}

/// <summary>
/// Live multi-stage Anti-Ship Ballistic / Quasi-Ballistic Missile (SM-6 ASuW, YJ-20 / YJ-21, DF-21D, PrSM Inc 2).
/// Implements <see cref="IThreat"/> with <see cref="IsBallisticThreat"/> = true so ONLY dedicated BMD-capable
/// interceptors (SM-6 / SM-3 / HHQ-9B) can engage it, while CIWS/guns/RAM/ESSM have 0% intercept capability.
/// </summary>
public partial class BallisticMissile : Node3D, IThreat
{
    public static readonly List<BallisticMissile> All = new();
    public static event Action<BallisticMissile> AnyLaunched;
    public static event Action<BallisticMissile, Vector3, bool> AnyImpacted;

    public BallisticMissileSettings Settings { get; set; } = new();
    public Ship LauncherShip { get; set; }
    public Ship TargetShip { get; set; }
    public RadarTrack CuedTrack { get; set; }
    public int LaunchSide { get; set; } = -1;

    public BallisticFlightPhase Phase { get; private set; } = BallisticFlightPhase.VerticalLaunch;
    public Vector3 Velocity { get; private set; }
    public float Speed => Velocity.Length();
    public float Mach => Speed / 340.3f;
    public float FlightTime { get; private set; }
    public float ApogeeM { get; private set; }
    public float PeakAltitudeM { get; private set; }
    public int SeparatedStages { get; private set; }
    public int MidcourseUpdates { get; private set; }
    public bool ReentryPlasmaActive { get; private set; }
    public bool WillMissTerminal { get; private set; }
    public float EffectivePhit { get; private set; } = WeaponAccuracyModel.DefaultBasePhit;
    public bool WarheadDud { get; private set; }
    public Ship StruckShip { get; private set; }

    private Vector3 _launchPos;
    private Vector3 _aimPoint;
    private Vector3 _missOffsetLocal;
    private bool _terminalPhitRolled;
    private bool _willFailInFlight;
    private float _failAtTimeSec;
    private readonly RandomNumberGenerator _rng = new();
    private float _plannedRangeM;
    private float _progress01;
    private float _midcourseTimer;
    private bool _alive = true;
    private bool _seekerActive;
    private bool _seduced;
    private IDecoy _decoy;

    // Visual rig
    private Node3D _model;
    private Node3D _stage1Node;
    private Node3D _stage2Node;
    private MeshInstance3D _plumeMesh;
    private MeshInstance3D _plasmaMesh;
    private StandardMaterial3D _plasmaMat;
    private F.Emitter _trailEmitter;

    // ── IThreat Implementation ───────────────────────────────────────────────────────────────────
    public Vector3 ThreatPosition => GlobalPosition;
    public Vector3 ThreatVelocity => Velocity;
    public Ship ThreatTarget => TargetShip;
    public Ship ThreatLauncher => LauncherShip;
    public int ThreatSide => LaunchSide;
    public string SeekerType => Settings?.SeekerType ?? "active_rf";
    public float EccmGrade => Settings?.EccmGrade ?? 0.88f;
    public bool SeekerActive => _seekerActive;
    public bool ThreatAlive => _alive && IsInstanceValid(this);
    public bool Seduced => _seduced;
    public bool IsBallisticThreat => true;
    public float CurrentLateralG { get; private set; }
    private Vector3 _prevVelForG;

    public bool SeekerSees(Vector3 point)
    {
        if (!_seekerActive || !_alive) return false;
        Vector3 to = point - GlobalPosition;
        float dist = to.Length();
        if (dist > (Settings?.SeekerActivationRangeM ?? 22000f) * 1.15f) return false;
        if (dist < 1f) return true;
        Vector3 fwd = Velocity.LengthSquared() > 1f ? Velocity.Normalized() : -GlobalBasis.Z;
        float cosAng = fwd.Dot(to / dist);
        return cosAng >= Mathf.Cos(Mathf.DegToRad(Settings?.SeekerHalfAngleDeg ?? 35f));
    }

    public bool Seduce(IDecoy decoy)
    {
        // Steep plunging MaRVs with high ECCM strongly resist static chaff; only accept if not yet seduced
        if (!_alive || _seduced || !_seekerActive || decoy == null) return false;
        _seduced = true;
        _decoy = decoy;
        return true;
    }

    public bool Destroy(Vector3 at)
    {
        if (!_alive) return false;
        _alive = false;
        Phase = BallisticFlightPhase.Done;
        SpawnAirburstFx(at);
        AnyImpacted?.Invoke(this, at, false);
        QueueFree();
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
        _alive = false;
    }

    public override void _Ready()
    {
        Settings ??= new BallisticMissileSettings();
        _launchPos = GlobalPosition;

        // Resolve initial predicted aimpoint (leading moving target ship by estimated ballistic flight time)
        Vector3 rawTarget = ResolveCurrentTargetPoint(out Vector3 tgtVel);
        float initRange = new Vector2(rawTarget.X - _launchPos.X, rawTarget.Z - _launchPos.Z).Length();
        float estFlightSec = Mathf.Clamp(initRange / Mathf.Max(Settings.MidcourseSpeedMps * 0.78f, 400f), 8f, 420f);
        _aimPoint = (rawTarget + tgtVel * (estFlightSec * 0.65f)) with { Y = 4f };
        _plannedRangeM = Mathf.Max(new Vector2(_aimPoint.X - _launchPos.X, _aimPoint.Z - _launchPos.Z).Length(), 1000f);
        ApogeeM = Settings.ComputeApogeeM(_plannedRangeM);
        _rng.Randomize();
        if (!WeaponAccuracyModel.RollInFlightReliability(Settings.InFlightReliability, _rng))
        {
            _willFailInFlight = true;
            _failAtTimeSec = _rng.RandfRange(4.0f, 16.0f);
        }

        Velocity = Vector3.Up * (Settings.ColdLaunchPopSec > 0f ? Settings.ColdLaunchPopSpeed : 45f);
        BuildVisuals();
        AttachRadarEcho();
        AnyLaunched?.Invoke(this);
    }

    private void AttachRadarEcho()
    {
        var echo = new RadarEcho
        {
            Name = "BallisticRadarEcho",
            Side = LaunchSide,
            Settings = new RadarEchoSettings
            {
                CrossSection = Settings.ShortName.Contains("SM-6") ? 0.25f : 0.45f,
            },
        };
        AddChild(echo);
    }

    private void BuildVisuals()
    {
        if (DisplayServer.GetName() == "headless") return;

        if (!string.IsNullOrEmpty(Settings.ModelPath) && ResourceLoader.Exists(Settings.ModelPath)
            && GD.Load<PackedScene>(Settings.ModelPath) is PackedScene ps)
        {
            _model = ps.Instantiate<Node3D>();
            _model.Scale = Vector3.One * Settings.ModelScale;
            AddChild(_model);
            if (!string.IsNullOrEmpty(Settings.Stage1MeshNode))
                _stage1Node = _model.FindChild(Settings.Stage1MeshNode, true, false) as Node3D;
            if (!string.IsNullOrEmpty(Settings.Stage2MeshNode))
                _stage2Node = _model.FindChild(Settings.Stage2MeshNode, true, false) as Node3D;
        }
        else
        {
            var body = new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.12f, BottomRadius = 0.42f, Height = 8.5f, RadialSegments = 12 },
                Rotation = new Vector3(Mathf.Pi * 0.5f, 0f, 0f),
                MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.84f, 0.85f, 0.87f), Metallic = 0.25f, Roughness = 0.4f },
            };
            AddChild(body);
        }

        // Rocket exhaust plume
        _plumeMesh = F.Flame(12f, new Color(1f, 0.98f, 0.90f), new Color(1f, 0.72f, 0.26f), new Color(0.95f, 0.35f, 0.08f), 0.3f);
        _plumeMesh.Position = new Vector3(0f, 0f, 3.8f * Settings.ModelScale);
        _plumeMesh.Scale = new Vector3(0.55f, 0.55f, 4.2f) * Settings.ModelScale;
        AddChild(_plumeMesh);

        // Hypersonic atmospheric reentry plasma sheath glow (visible above ReentryPlasmaMinMach below 45 km)
        _plasmaMat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BlendMode = BaseMaterial3D.BlendModeEnum.Add,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            AlbedoColor = new Color(1.0f, 0.58f, 0.18f, 0f),
        };
        _plasmaMesh = new MeshInstance3D
        {
            Name = "ReentryPlasmaSheath",
            Mesh = new CylinderMesh { TopRadius = 0.05f, BottomRadius = 1.15f, Height = 5.2f, RadialSegments = 14 },
            MaterialOverride = _plasmaMat,
            Rotation = new Vector3(-Mathf.Pi * 0.5f, 0f, 0f),
            Position = new Vector3(0f, 0f, -1.2f * Settings.ModelScale),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Visible = false,
        };
        AddChild(_plasmaMesh);

        // High-altitude ballistic exhaust / contrail ribbon visible from RTS zoom
        _trailEmitter = F.Make(new F.Spec
        {
            Amount = 140, LifeMin = 8.0f, LifeMax = 14.0f,
            SpeedMin = 0.5f, SpeedMax = 2.0f, Spread = 12f,
            SizeStart = 3.2f, SizeEnd = 22.0f,
            ColorStart = new Color(0.94f, 0.95f, 0.97f, 0.75f),
            ColorEnd = new Color(0.86f, 0.88f, 0.92f, 0f),
            Draw = F.Draw.Smoke,
            AlwaysProcess = true,
            VisibleRadius = 120000f,
        }, "BallisticContrail");
        AddChild(_trailEmitter);
    }

    public override void _Process(double delta)
    {
        if (!_alive) return;
        float dt = (float)delta;
        if (dt <= 0f) return;

        FlightTime += dt;
        Vector3 prevVel = Velocity;
        if (_willFailInFlight && FlightTime >= _failAtTimeSec)
        {
            GD.Print($"{Settings.ShortName} in-flight boost/guidance failure at t={FlightTime:0.0} s — breaking up.");
            Destroy(GlobalPosition);
            return;
        }
        Vector3 prevPos = GlobalPosition;

        // 1. Multi-stage physical separation timers
        if (Settings.StageCount >= 2 && SeparatedStages == 0 && FlightTime >= Settings.ColdLaunchPopSec + Settings.Stage1BurnSec)
            SeparateStage(1, _stage1Node);
        if (Settings.StageCount >= 3 && SeparatedStages == 1 && FlightTime >= Settings.ColdLaunchPopSec + Settings.Stage1BurnSec + Settings.Stage2BurnSec)
            SeparateStage(2, _stage2Node);

        // 2. Periodic midcourse datalink updates while friendly sensors hold target ship
        if (Phase is BallisticFlightPhase.BoostClimb or BallisticFlightPhase.MidcourseBallistic)
        {
            _midcourseTimer += dt;
            if (_midcourseTimer >= Mathf.Max(Settings.MidcourseUpdateIntervalSec, 0.5f))
            {
                _midcourseTimer = 0f;
                TryReceiveMidcourseUpdate();
            }
        }

        // 3. Step phase kinematics
        switch (Phase)
        {
            case BallisticFlightPhase.VerticalLaunch:
                StepVerticalLaunch(dt);
                break;
            case BallisticFlightPhase.BoostClimb:
                StepBoostClimb(dt);
                break;
            case BallisticFlightPhase.MidcourseBallistic:
                StepMidcourseBallistic(dt);
                break;
            case BallisticFlightPhase.ReentryTerminalDive:
                StepReentryTerminalDive(dt);
                break;
        }

        if (GlobalPosition.Y > PeakAltitudeM) PeakAltitudeM = GlobalPosition.Y;
        float instG = TargetManeuverModel.ComputeLateralG(prevVel, Velocity, dt);
        CurrentLateralG = Mathf.Lerp(CurrentLateralG, instG, Mathf.Clamp(dt * 6f, 0f, 1f));

        // Orient nose along velocity vector
        if (Velocity.LengthSquared() > 1f)
        {
            Vector3 fwd = Velocity.Normalized();
            Vector3 up = Mathf.Abs(fwd.Dot(Vector3.Up)) > 0.96f ? Vector3.Right : Vector3.Up;
            LookAt(GlobalPosition + fwd * 100f, up);
        }

        UpdateVisualFx(dt);

        // 4. Swept-segment ship & sea impact check (high-speed plunging missiles must never tunnel through hulls!)
        if (FlightTime > 1.0f && CheckImpact(prevPos, GlobalPosition))
            return;

        if (GlobalPosition.Y <= 0.3f && FlightTime > 2.0f)
        {
            FinishImpact(new Vector3(GlobalPosition.X, 0f, GlobalPosition.Z), null);
        }
    }

    private void StepVerticalLaunch(float dt)
    {
        bool burning = FlightTime >= Settings.ColdLaunchPopSec;
        float accel = burning ? Settings.Stage1Accel : -4.5f;
        float spd = Mathf.Max(Velocity.Y + accel * dt, 10f);
        Velocity = Vector3.Up * spd;
        GlobalPosition += Velocity * dt;

        if (GlobalPosition.Y - _launchPos.Y >= Settings.PitchOverAltitudeM && burning)
            Phase = BallisticFlightPhase.BoostClimb;
    }

    private void StepBoostClimb(float dt)
    {
        float burnTotal = Settings.ColdLaunchPopSec + Settings.Stage1BurnSec + (Settings.StageCount >= 2 ? Settings.Stage2BurnSec * 0.5f : 0f);
        float accel = FlightTime < Settings.ColdLaunchPopSec + Settings.Stage1BurnSec ? Settings.Stage1Accel : Settings.Stage2Accel;
        float spd = Mathf.Min(Velocity.Length() + accel * dt, Settings.MidcourseSpeedMps);

        Vector3 flatToAim = (_aimPoint - GlobalPosition) with { Y = 0f };
        Vector3 horizDir = flatToAim.LengthSquared() > 1f ? flatToAim.Normalized() : Vector3.Forward;
        float climbAngleRad = Mathf.DegToRad(Mathf.Clamp(Settings.TerminalDiveAngleDeg * 0.92f, 38f, 70f));
        Vector3 desiredDir = (horizDir * Mathf.Cos(climbAngleRad) + Vector3.Up * Mathf.Sin(climbAngleRad)).Normalized();

        Vector3 curDir = Velocity.LengthSquared() > 1f ? Velocity.Normalized() : Vector3.Up;
        Vector3 nextDir = curDir.Slerp(desiredDir, Mathf.Clamp(dt * 1.4f, 0f, 1f)).Normalized();
        Velocity = nextDir * spd;
        GlobalPosition += Velocity * dt;

        if (FlightTime >= burnTotal || GlobalPosition.Y >= ApogeeM * 0.55f)
        {
            float flownHoriz = new Vector2(GlobalPosition.X - _launchPos.X, GlobalPosition.Z - _launchPos.Z).Length();
            _progress01 = Mathf.Clamp(flownHoriz / Mathf.Max(_plannedRangeM, 1000f), 0.05f, 0.45f);
            Phase = BallisticFlightPhase.MidcourseBallistic;
        }
    }

    private void StepMidcourseBallistic(float dt)
    {
        Vector3 flatPos = GlobalPosition with { Y = 0f };
        Vector3 flatAim = _aimPoint with { Y = 0f };
        Vector3 toAim = flatAim - flatPos;
        float remHoriz = toAim.Length();
        Vector3 horizDir = remHoriz > 1f ? toAim / remHoriz : Vector3.Forward;

        // Smooth lofted parabolic ballistic profile peaking at ApogeeM
        float totalRange = Mathf.Max(_plannedRangeM, remHoriz + 1f);
        float u = Mathf.Clamp(1f - remHoriz / totalRange, 0.05f, 0.99f);
        _progress01 = u;

        float nextHorizStep = Settings.MidcourseSpeedMps * Mathf.Cos(Mathf.DegToRad(22f)) * dt;
        float nextU = Mathf.Clamp(u + nextHorizStep / totalRange, 0.05f, 0.995f);
        float targetY = Mathf.Max(4f * ApogeeM * nextU * (1f - nextU), 60f);

        Vector3 nextPos = new(flatPos.X + horizDir.X * nextHorizStep, Mathf.MoveToward(GlobalPosition.Y, targetY, Settings.MidcourseSpeedMps * 0.85f * dt), flatPos.Z + horizDir.Z * nextHorizStep);
        Velocity = (nextPos - GlobalPosition) / dt;
        GlobalPosition = nextPos;

        // Transition into steep plunging terminal dive once past apogee & approaching terminal dive cone
        float slantToAim = GlobalPosition.DistanceTo(_aimPoint);
        if (u >= 0.58f && (slantToAim <= Settings.SeekerActivationRangeM * 1.45f || remHoriz <= GlobalPosition.Y / Mathf.Tan(Mathf.DegToRad(Mathf.Clamp(Settings.TerminalDiveAngleDeg, 35f, 75f)))))
        {
            Phase = BallisticFlightPhase.ReentryTerminalDive;
        }
    }

    private void StepReentryTerminalDive(float dt)
    {
        // Activate active RF terminal seeker within SeekerActivationRangeM -> triggers ESM warning on target!
        float distToAim = GlobalPosition.DistanceTo(_aimPoint);
        if (!_seekerActive && distToAim <= Settings.SeekerActivationRangeM)
            _seekerActive = true;

        // Resolve live terminal homing target (or decoy if seduced)
        Vector3 steerTarget = _aimPoint;
        if (_seduced && _decoy != null && _decoy.DecoyAlive)
        {
            steerTarget = _decoy.DecoyPosition;
        }
        else if (_seekerActive)
        {
            Ship locked = FindTerminalTargetShip();
            if (locked != null)
            {
                TargetShip = locked;
                if (!_terminalPhitRolled)
                {
                    _terminalPhitRolled = true;
                    EffectivePhit = WeaponAccuracyModel.EvaluateTerminalPhit(Settings.BasePhit, locked, isRadarSeeker: true, isBallistic: true, jamming01: 0f);
                    WillMissTerminal = _rng.Randf() >= EffectivePhit;
                    if (WillMissTerminal)
                        _missOffsetLocal = WeaponAccuracyModel.RollTerminalMissOffsetLocal(locked, _rng, isBallistic: true);
                }
                float ttg = GlobalPosition.DistanceTo(locked.GlobalPosition) / Mathf.Max(Speed, 400f);
                // Aim at topside deck / superstructure (or physical miss point just outside hull if P_hit missed!)
                float deckY = Settings.TopsideMissionKillFocus ? 10.0f : 5.5f;
                Vector3 baseAim = locked.GlobalPosition + locked.Forward * (locked.Speed * ttg * 0.85f) + Vector3.Up * deckY;
                steerTarget = WillMissTerminal
                    ? (locked.GlobalTransform * _missOffsetLocal) + locked.Forward * (locked.Speed * ttg * 0.85f)
                    : baseAim;
            }
        }

        // Accelerate/hold hypersonic plunging dive speed & pull MaRV nose onto target within MaxManeuverG
        float targetSpd = Mathf.MoveToward(Mathf.Max(Speed, Settings.MidcourseSpeedMps), Settings.TerminalDiveSpeedMps, 140f * dt);
        Vector3 curDir = Velocity.LengthSquared() > 1f ? Velocity.Normalized() : Vector3.Down;
        Vector3 desiredDir = (steerTarget - GlobalPosition).Normalized();

        // MaRV terminal evasive S-turn jink (stops inside 1.2 km so final impact stays accurate while defeating BMD prediction)
        if (Settings.TerminalJinkG > 0.5f && distToAim > 1200f && GlobalPosition.Y > 600f)
        {
            Vector3 rightAxis = desiredDir.Cross(Vector3.Up);
            if (rightAxis.LengthSquared() < 0.01f) rightAxis = Vector3.Right;
            rightAxis = rightAxis.Normalized();
            float jinkSin = Mathf.Sin(FlightTime * 2.4f);
            float jinkBias = Mathf.Clamp(Settings.TerminalJinkG / 36f, 0f, 0.35f) * jinkSin;
            desiredDir = (desiredDir + rightAxis * jinkBias).Normalized();
        }

        float maxTurnRad = (Settings.MaxManeuverG * 9.81f / Mathf.Max(targetSpd, 200f)) * dt;
        float angle = curDir.AngleTo(desiredDir);
        Vector3 nextDir = angle > 1e-4f
            ? curDir.Slerp(desiredDir, Mathf.Clamp(maxTurnRad / angle, 0f, 1f)).Normalized()
            : desiredDir;

        Velocity = nextDir * targetSpd;
        GlobalPosition += Velocity * dt;
    }

    private void TryReceiveMidcourseUpdate()
    {
        if (LaunchSide < 0) return;
        // Check if friendly sensor network still holds a live track on TargetShip (or CuedTrack)
        var tracks = TrackFiles.Of(LaunchSide);
        if (tracks == null) return;
        RadarTrack live = null;
        if (CuedTrack != null && tracks.Contains(CuedTrack))
            live = CuedTrack;
        else if (TargetShip != null && IsInstanceValid(TargetShip) && !TargetShip.Sunk)
        {
            foreach (var tr in tracks)
                if (tr.Echo?.Body == TargetShip) { live = tr; break; }
        }
        if (live == null) return;

        Vector3 est = TrackFiles.EstimateNow(live);
        float remDist = new Vector2(est.X - GlobalPosition.X, est.Z - GlobalPosition.Z).Length();
        float remSec = remDist / Mathf.Max(Speed, 600f);
        _aimPoint = (est + (live.Velocity with { Y = 0f }) * (remSec * 0.75f)) with { Y = 5f };
        MidcourseUpdates++;
    }

    private Ship FindTerminalTargetShip()
    {
        if (TargetShip != null && IsInstanceValid(TargetShip) && !TargetShip.Sunk && SeekerSees(TargetShip.GlobalPosition))
            return TargetShip;
        Ship best = null;
        float bestD2 = float.MaxValue;
        foreach (var sh in Ship.All)
        {
            if (sh == null || !IsInstanceValid(sh) || sh.Sunk || sh.Side == LaunchSide) continue;
            if (!SeekerSees(sh.GlobalPosition)) continue;
            float d2 = GlobalPosition.DistanceSquaredTo(sh.GlobalPosition);
            if (d2 < bestD2) { bestD2 = d2; best = sh; }
        }
        return best;
    }

    private Vector3 ResolveCurrentTargetPoint(out Vector3 vel)
    {
        vel = Vector3.Zero;
        if (CuedTrack != null)
        {
            vel = CuedTrack.Velocity with { Y = 0f };
            return TrackFiles.EstimateNow(CuedTrack);
        }
        if (TargetShip != null && IsInstanceValid(TargetShip))
        {
            vel = TargetShip.Forward * TargetShip.Speed;
            return TargetShip.GlobalPosition;
        }
        return _launchPos + Vector3.Forward * Settings.MinRangeM;
    }

    private void SeparateStage(int stageNum, Node3D stageMesh)
    {
        SeparatedStages = stageNum;
        if (DisplayServer.GetName() == "headless" || stageMesh == null || !IsInstanceValid(stageMesh)) return;
        Transform3D gt = stageMesh.GlobalTransform;
        stageMesh.Visible = false;

        var copy = stageMesh.Duplicate() as Node3D;
        if (copy == null) return;
        copy.Visible = true;
        var parent = GetParent();
        if (parent == null || !IsInstanceValid(parent)) { copy.QueueFree(); return; }

        var spent = new TumblingBooster
        {
            Name = $"{Settings.ShortName}_SpentStage{stageNum}",
            Velocity = Velocity * 0.72f - Velocity.Normalized() * 18f,
        };
        parent.AddChild(spent);
        spent.GlobalTransform = gt;
        spent.AddChild(copy);
        copy.Transform = Transform3D.Identity;
    }

    private void UpdateVisualFx(float dt)
    {
        if (DisplayServer.GetName() == "headless") return;
        bool burning = FlightTime >= Settings.ColdLaunchPopSec &&
            FlightTime < Settings.ColdLaunchPopSec + Settings.Stage1BurnSec + (Settings.StageCount >= 2 ? Settings.Stage2BurnSec : 0f);
        if (_plumeMesh != null && IsInstanceValid(_plumeMesh))
            _plumeMesh.Visible = burning;

        ReentryPlasmaActive = Phase == BallisticFlightPhase.ReentryTerminalDive
            && Mach >= Settings.ReentryPlasmaMinMach
            && GlobalPosition.Y < 45000f;
        if (_plasmaMesh != null && IsInstanceValid(_plasmaMesh) && _plasmaMat != null)
        {
            _plasmaMesh.Visible = ReentryPlasmaActive;
            if (ReentryPlasmaActive)
            {
                float heat01 = Mathf.Clamp((Mach - Settings.ReentryPlasmaMinMach) / 3.5f, 0.2f, 1.0f);
                float flicker = 0.85f + 0.15f * Mathf.Sin(FlightTime * 42f);
                _plasmaMat.AlbedoColor = new Color(1.0f, Mathf.Lerp(0.48f, 0.82f, heat01), 0.22f, heat01 * 0.72f * flicker);
            }
        }

        if (_trailEmitter != null && IsInstanceValid(_trailEmitter))
            _trailEmitter.Trail(dt, forcePerFrame: true);
    }

    private bool CheckImpact(Vector3 prevPos, Vector3 curPos)
    {
        foreach (var sh in Ship.All)
        {
            if (sh == null || !IsInstanceValid(sh) || !sh.IsInsideTree() || sh.Sunk) continue;
            if (FlightTime < 3.0f && sh == LauncherShip) continue;
            float maxRad = sh.Length + 120f;
            if (curPos.DistanceSquaredTo(sh.GlobalPosition) > maxRad * maxRad && prevPos.DistanceSquaredTo(sh.GlobalPosition) > maxRad * maxRad)
                continue;

            Transform3D inv = sh.GlobalTransform.AffineInverse();
            float hb = sh.Beam * 0.55f + 3.0f;
            float hl = sh.Length * 0.55f + 4.0f;
            for (int sub = 1; sub <= 8; sub++)
            {
                Vector3 sp = prevPos.Lerp(curPos, sub / 8f);
                Vector3 loc = inv * sp;
                if (Mathf.Abs(loc.X) <= hb && Mathf.Abs(loc.Z) <= hl && loc.Y >= -2f && loc.Y <= 26f)
                {
                    FinishImpact(sp, sh);
                    return true;
                }
            }
        }
        return false;
    }

    private void FinishImpact(Vector3 hitWorld, Ship struck)
    {
        if (!_alive) return;
        _alive = false;
        Phase = BallisticFlightPhase.Done;
        StruckShip = struck;

        if (struck != null && IsInstanceValid(struck) && struck.Damage?.State != null)
        {
            ApplyBallisticDamage(struck, hitWorld);
            SpawnImpactFx(hitWorld, hitShip: true);
        }
        else
        {
            SpawnImpactFx(hitWorld, hitShip: false);
        }

        AnyImpacted?.Invoke(this, hitWorld, struck != null);
        QueueFree();
    }

    private void ApplyBallisticDamage(Ship ship, Vector3 hitWorld)
    {
        var hull = ship.Damage?.State;
        if (hull == null) return;
        Transform3D inv = ship.GlobalTransform.AffineInverse();
        Vector3 loc = inv * hitWorld;
        float along = Mathf.Clamp((loc.Z / Mathf.Max(ship.Length, 40f)) + 0.5f, 0f, 1f);
        int centerSec = hull.SectionAt(along);

        WarheadSettings wh = (!string.IsNullOrEmpty(Settings.WarheadResourcePath) && ResourceLoader.Exists(Settings.WarheadResourcePath))
            ? GD.Load<WarheadSettings>(Settings.WarheadResourcePath)
            : WarheadSettings.Plain(Settings.WarheadKg >= 200f ? 2.2f : 1.1f);

        WarheadDud = WeaponAccuracyModel.RollWarheadDud(Settings.WarheadDudChance, _rng);
        // Top-down plunging warhead blast (unless dud!) + high-velocity kinetic penetration!
        if (!WarheadDud)
            hull.DirectHit(centerSec, wh, belowBreachHeight: !Settings.TopsideMissionKillFocus && Settings.PenetrationSections >= 2);
        hull.Kinetic(centerSec, wh, belowBreachHeight: !Settings.TopsideMissionKillFocus);

        // Heavy hypersonic ASBMs (e.g., YJ-20) punch through adjacent internal deck/hull sections!
        if (Settings.PenetrationSections >= 2 && hull.Sections.Count > 1)
        {
            int adj = centerSec + 1 < hull.Sections.Count ? centerSec + 1 : Mathf.Max(0, centerSec - 1);
            hull.Kinetic(adj, wh, belowBreachHeight: true);
        }
    }

    private void SpawnImpactFx(Vector3 at, bool hitShip)
    {
        if (DisplayServer.GetName() == "headless") return;
        Node parent = GetParent();
        if (parent == null || !IsInstanceValid(parent)) return;

        if (hitShip)
        {
            float scale = Settings.WarheadKg >= 200f ? 1.55f : 1.05f;
            F.Burst(parent, new F.Spec
            {
                Amount = 40, LifeMin = 1.6f, LifeMax = 2.8f, SpeedMin = 18f * scale, SpeedMax = 44f * scale, Spread = 120f, Gravity = new Vector3(0f, -7f, 0f),
                SizeStart = 7f * scale, SizeEnd = 22f * scale,
                ColorStart = new Color(1.0f, 0.72f, 0.25f, 0.98f),
                ColorEnd = new Color(0.15f, 0.12f, 0.10f, 0f),
                Draw = F.Draw.Fireball,
            }, at, Basis.Identity, "AsbmImpactFire");

            F.Burst(parent, new F.Spec
            {
                Amount = 32, LifeMin = 4.0f, LifeMax = 6.5f, SpeedMin = 10f, SpeedMax = 22f, Spread = 75f, Gravity = new Vector3(0f, 4f, 0f),
                SizeStart = 8f * scale, SizeEnd = 28f * scale,
                ColorStart = new Color(0.10f, 0.10f, 0.12f, 0.90f),
                ColorEnd = new Color(0.08f, 0.08f, 0.10f, 0f),
                Draw = F.Draw.Smoke,
            }, at + Vector3.Up * 4f, Basis.Identity, "AsbmImpactSmoke");

            F.Light(parent, at + Vector3.Up * 5f, new Color(1.0f, 0.68f, 0.25f), 420f * scale, 28f, 0.04f, 0.75f);
        }
        else
        {
            Splash.Water(parent, at, Settings.WarheadKg >= 200f ? 2.4f : 1.5f);
        }
    }

    private void SpawnAirburstFx(Vector3 at)
    {
        if (DisplayServer.GetName() == "headless") return;
        Node parent = GetParent();
        if (parent == null || !IsInstanceValid(parent)) return;
        F.Burst(parent, new F.Spec
        {
            Amount = 28, LifeMin = 1.2f, LifeMax = 2.2f, SpeedMin = 24f, SpeedMax = 55f, Spread = 180f, Gravity = new Vector3(0f, -4f, 0f),
            SizeStart = 7f, SizeEnd = 22f,
            ColorStart = new Color(1.0f, 0.85f, 0.45f, 0.96f),
            ColorEnd = new Color(0.25f, 0.25f, 0.28f, 0f),
            Draw = F.Draw.Fireball,
        }, at, Basis.Identity, "AsbmInterceptBurst");
        F.Light(parent, at, new Color(1.0f, 0.82f, 0.42f), 320f, 22f, 0.04f, 0.55f);
    }
}
