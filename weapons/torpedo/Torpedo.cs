using System.Collections.Generic;
using Godot;
using NavalWargame.Sensors.Radar;
using NavalWargame.Sensors.Sonar;
using NavalWargame.Ships;

namespace NavalWargame.Weapons.Torpedo;

/// <summary>
/// Wire-guided &amp; active/passive acoustic homing heavyweight torpedo (Mk 48 Mod 7 ADCAP).
/// Swims underwater at target depth, acquires targets via acoustic cone homing, leaves a visible bubble wake,
/// and detonates under the target's keel with heavy warhead damage.
/// </summary>
public partial class Torpedo : Node3D
{
    public static readonly List<Torpedo> All = new();

    public TorpedoSettings Settings = TorpedoSettings.Load();
    public int LaunchSide;
    public Ship Shooter;
    public RadarTrack CuedTrack;
    public Ship LockedShip { get; private set; }
    public float HeadingDeg { get; private set; }
    public float DepthMeters { get; private set; } = 12f;
    public float TargetDepthMeters = 8f;
    /// <summary>Recorded surface-projected trail points for the high-res FineWakeLayer torpedo bubble slick.</summary>
    public readonly List<Ships.TrailPoint> FineWakeTrail = new();
    public float FineWakeTime { get; private set; }
    public float FineWakeOdometer { get; private set; }
    private Vector3 _lastFineTrailPos;
    private bool _hasFineTrailPos;
    public float DistanceRun { get; private set; }
    public bool SeekerActive { get; private set; }
    public bool Detonated { get; private set; }

    private Vector3 _targetPoint;
    private bool _hasTargetPoint;
    private bool _airDropping;
    private Vector3 _dropVel;
    private Node3D _model, _chuteNode;
    private MeshInstance3D _wakeMesh, _surfaceWakeMesh;
    private ImmediateMesh _wakeImm, _surfaceWakeImm;
    private readonly List<Vector3> _wakePoints = new();
    private readonly List<Vector3> _surfaceWakePoints = new();
    private float _wakeTimer;

    public Vector3 Forward => new(Mathf.Sin(Mathf.DegToRad(HeadingDeg)), 0f, -Mathf.Cos(Mathf.DegToRad(HeadingDeg)));

    public override void _EnterTree() { if (!All.Contains(this)) All.Add(this); }
    public override void _ExitTree() { All.Remove(this); }

    public void Initialize(Vector3 startPos, float headingDeg, float startDepth, RadarTrack track, Ship shooter, int side, TorpedoSettings settings)
    {
        Settings = settings ?? TorpedoSettings.Load();
        Shooter = shooter;
        LaunchSide = side;
        CuedTrack = track;
        HeadingDeg = Mathf.Wrap(headingDeg, 0f, 360f);
        DepthMeters = Mathf.Max(startDepth, 4f);
        GlobalPosition = new Vector3(startPos.X, -DepthMeters, startPos.Z);
        Rotation = new Vector3(0f, -Mathf.DegToRad(HeadingDeg), 0f);

        if (track != null)
        {
            _targetPoint = TrackFiles.EstimateNow(track) with { Y = 0f };
            _hasTargetPoint = true;
            if (track.Echo?.Ship is Submarine sub) TargetDepthMeters = Mathf.Clamp(sub.CurrentDepthMeters, 6f, 360f);
            else TargetDepthMeters = 7.5f; // under-keel surface ship attack depth
        }
    }

    /// <summary>Initializes an air-dropped lightweight torpedo (e.g. MH-60R Mk 54) falling under drag chute until water entry.</summary>
    public void InitializeAirDropped(Vector3 dropPos, Vector3 initialVel, float headingDeg, RadarTrack track, Ship shooter, int side, TorpedoSettings settings)
    {
        Settings = settings ?? TorpedoSettings.Load();
        Shooter = shooter;
        LaunchSide = side;
        CuedTrack = track;
        HeadingDeg = Mathf.Wrap(headingDeg, 0f, 360f);
        _airDropping = true;
        _dropVel = initialVel;
        DepthMeters = 0f;
        GlobalPosition = dropPos;
        Rotation = new Vector3(-0.35f, -Mathf.DegToRad(HeadingDeg), 0f);

        if (track != null)
        {
            _targetPoint = TrackFiles.EstimateNow(track) with { Y = 0f };
            _hasTargetPoint = true;
            if (track.Echo?.Ship is Submarine sub) TargetDepthMeters = Mathf.Clamp(sub.CurrentDepthMeters, 6f, 360f);
            else TargetDepthMeters = 7.5f;
        }
        else
        {
            _targetPoint = (dropPos + Forward * 4000f) with { Y = 0f };
            _hasTargetPoint = true;
            TargetDepthMeters = 18f; // search depth for ASW/ASuW acquisition
        }
    }

    public override void _Ready()
    {
        if (!string.IsNullOrEmpty(Settings.ModelPath) && ResourceLoader.Exists(Settings.ModelPath) && GD.Load<PackedScene>(Settings.ModelPath) is PackedScene ps)
        {
            _model = ps.Instantiate<Node3D>();
            AddChild(_model);
        }

        // Stabilizing drogue parachute for air-dropped Mk 54 lightweight torpedoes
        if (_airDropping && DisplayServer.GetName() != "headless")
            BuildDrogueChute();

        // Underwater cavitation bubble wake ribbon behind pump-jet
        _wakeImm = new ImmediateMesh();
        var mat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            AlbedoColor = new Color(0.84f, 0.94f, 0.98f, 0.45f),
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        };
        _wakeMesh = new MeshInstance3D { Mesh = _wakeImm, MaterialOverride = mat, TopLevel = true, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        AddChild(_wakeMesh);

        // Visible white aerated surface wake streak on top of the ocean (Y = 0.22 m) so players can track ADCAP / Mk 54 from RTS view!
        _surfaceWakeImm = new ImmediateMesh();
        var sMat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            AlbedoColor = new Color(0.92f, 0.97f, 1.0f, 0.72f),
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        };
        // Surface wake is now rendered natively on the 3D FFT ocean surface via WakeSystem.FineWakeLayer (RebuildTorpedoWakes)
        _surfaceWakeMesh = new MeshInstance3D { Mesh = _surfaceWakeImm, MaterialOverride = sMat, TopLevel = true, Visible = false, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        AddChild(_surfaceWakeMesh);
    }

    public override void _PhysicsProcess(double delta)
    {
        if (Detonated) return;
        float dt = (float)delta;

        // Air-drop ballistic + stabilizing chute phase until water entry
        if (_airDropping)
        {
            _dropVel.X = Mathf.MoveToward(_dropVel.X, 0f, 4.5f * dt);
            _dropVel.Z = Mathf.MoveToward(_dropVel.Z, 0f, 4.5f * dt);
            _dropVel.Y = Mathf.Max(_dropVel.Y - 9.81f * dt, -18.5f); // Mk 54 drogue-chute terminal descent (faster than sonobuoy)
            GlobalPosition += _dropVel * dt;
            Vector3 horiz = new(_dropVel.X, 0f, _dropVel.Z);
            if (horiz.LengthSquared() > 1f)
                HeadingDeg = Mathf.PosMod(Mathf.RadToDeg(Mathf.Atan2(horiz.X, -horiz.Z)), 360f);
            float pitch = Mathf.Clamp(Mathf.Atan2(_dropVel.Y, Mathf.Max(horiz.Length(), 4f)), -1.1f, 0.1f);
            Rotation = new Vector3(pitch, -Mathf.DegToRad(HeadingDeg), 0f);

            if (GlobalPosition.Y <= 0f)
            {
                _airDropping = false;
                if (_chuteNode != null && IsInstanceValid(_chuteNode)) { _chuteNode.QueueFree(); _chuteNode = null; }
                DepthMeters = 5.5f;
                GlobalPosition = new Vector3(GlobalPosition.X, -DepthMeters, GlobalPosition.Z);
                SeekerActive = true; // Mk 54 begins active/passive acoustic search immediately on splashdown
                if (DisplayServer.GetName() != "headless" && GetParent() != null)
                {
                    Sfx.Play(GetParent(), Sfx.TorpedoSplash, new Vector3(GlobalPosition.X, 0.5f, GlobalPosition.Z));
                    Fx.Fx.Burst(GetParent(), new Fx.Fx.Spec
                    {
                        Amount = 24, LifeMin = 0.7f, LifeMax = 1.6f, EmitBox = new Vector3(1.2f, 0.3f, 1.2f),
                        Direction = Vector3.Up, Spread = 38f, SpeedMin = 5f, SpeedMax = 15f,
                        Gravity = new Vector3(0f, -12f, 0f), Tau = 1.4f,
                        SizeStart = 1.2f, SizeEnd = 4.2f, Opacity = 0.82f,
                        ColorStart = new Color(0.92f, 0.96f, 0.99f), ColorEnd = new Color(0.75f, 0.85f, 0.92f),
                        VisibleRadius = 1500f,
                    }, new Vector3(GlobalPosition.X, 0.2f, GlobalPosition.Z));
                }
            }
            return;
        }

        // Wire-guidance update while shooter is alive and within range
        if (CuedTrack != null && Shooter != null && IsInstanceValid(Shooter) && !Shooter.Sunk)
        {
            _targetPoint = TrackFiles.EstimateNow(CuedTrack) with { Y = 0f };
            _hasTargetPoint = true;
            if (CuedTrack.Echo?.Ship is Submarine sub && !sub.Sunk)
                TargetDepthMeters = Mathf.Clamp(sub.CurrentDepthMeters, 6f, 360f);
        }

        // Acoustic homing seeker check
        float distToAim = _hasTargetPoint ? new Vector2(_targetPoint.X - GlobalPosition.X, _targetPoint.Z - GlobalPosition.Z).Length() : 99999f;
        if (!SeekerActive && distToAim <= Settings.SeekerRangeMeters)
            SeekerActive = true;

        if (SeekerActive)
            AcquireAcousticTarget();

        Vector3 aimPos = _targetPoint;
        if (LockedShip != null && IsInstanceValid(LockedShip) && !LockedShip.Sunk)
        {
            aimPos = LockedShip.GlobalPosition with { Y = 0f };
            TargetDepthMeters = LockedShip is Submarine lsub ? Mathf.Clamp(lsub.CurrentDepthMeters, 6f, 360f) : 7.5f;
        }

        // Steer smoothly toward target / aim point
        Vector3 toAim = new Vector3(aimPos.X - GlobalPosition.X, 0f, aimPos.Z - GlobalPosition.Z);
        if (toAim.LengthSquared() > 4f)
        {
            float wantHdg = Mathf.PosMod(Mathf.RadToDeg(Mathf.Atan2(toAim.X, -toAim.Z)), 360f);
            float err = Mathf.PosMod(wantHdg - HeadingDeg + 180f, 360f) - 180f;
            HeadingDeg = Mathf.PosMod(HeadingDeg + Mathf.Clamp(err, -Settings.TurnRateDegPerSec * dt, Settings.TurnRateDegPerSec * dt), 360f);
        }

        float speedKn = LockedShip != null ? Settings.AttackSpeedKnots : Settings.CruiseSpeedKnots;
        float speedMs = speedKn * 0.514444f;
        float depthStep = Mathf.Clamp(TargetDepthMeters - DepthMeters, -Settings.DepthRateMetersPerSec * dt, Settings.DepthRateMetersPerSec * dt);
        DepthMeters = Mathf.Max(DepthMeters + depthStep, 3f);

        Vector3 step = Forward * (speedMs * dt);
        GlobalPosition = new Vector3(GlobalPosition.X + step.X, -DepthMeters, GlobalPosition.Z + step.Z);
        Rotation = new Vector3(Mathf.Clamp(-depthStep * 0.08f, -0.35f, 0.35f), -Mathf.DegToRad(HeadingDeg), 0f);
        DistanceRun += speedMs * dt;
        FineWakeTime += dt;
        FineWakeOdometer = DistanceRun;
        Vector3 flatNow = GlobalPosition with { Y = 0f };
        if (!_hasFineTrailPos || flatNow.DistanceTo(_lastFineTrailPos) >= 2.5f)
        {
            Vector3 side = Forward.Cross(Vector3.Up);
            if (side.LengthSquared() < 1e-4f) side = Vector3.Right;
            FineWakeTrail.Insert(0, new Ships.TrailPoint(flatNow, side.Normalized(), FineWakeTime, FineWakeOdometer));
            if (FineWakeTrail.Count > 140) FineWakeTrail.RemoveAt(FineWakeTrail.Count - 1);
            _lastFineTrailPos = flatNow;
            _hasFineTrailPos = true;
        }

        UpdateWake(dt);
        CheckImpact();

        if (DistanceRun >= Settings.MaxRangeMeters)
            QueueFree();
    }

    private void AcquireAcousticTarget()
    {
        if (LockedShip != null && (!IsInstanceValid(LockedShip) || LockedShip.Sunk))
            LockedShip = null;

        float bestScore = float.MaxValue;
        Ship best = null;
        float halfCone = Settings.SeekerConeDeg * 0.5f;

        foreach (var se in SonarEcho.All)
        {
            if (se == null || !IsInstanceValid(se) || se.Body == null || se.Body.Sunk) continue;
            if (se.Body == Shooter || se.Body.Side == LaunchSide) continue;
            Vector3 d = (se.Body.GlobalPosition - GlobalPosition) with { Y = 0f };
            float r = d.Length();
            if (r > Settings.SeekerRangeMeters) continue;
            float ang = Mathf.RadToDeg(Mathf.Acos(Mathf.Clamp(Forward.Dot(d.Normalized()), -1f, 1f)));
            if (ang > halfCone && r > 220f) continue;
            if (r < bestScore) { bestScore = r; best = se.Body; }
        }
        if (best != null)
        {
            // skin the target's meshes for the keel break over the next frames, not in the hit frame
            if (best != LockedShip && DisplayServer.GetName() != "headless") KeelBreak.Prewarm(best);
            if (best != LockedShip) Ships.PartDamage.ShipPartDamage.Prewarm(best);
            LockedShip = best;
        }
    }

    private void CheckImpact()
    {
        foreach (var sh in Ship.All)
        {
            if (sh == null || !IsInstanceValid(sh) || sh.Sunk || sh == Shooter) continue;
            if (sh.Side == LaunchSide && DistanceRun < 400f) continue;
            float shDepth = sh is Submarine sub ? sub.CurrentDepthMeters : 6f;
            float horiz = new Vector2(sh.GlobalPosition.X - GlobalPosition.X, sh.GlobalPosition.Z - GlobalPosition.Z).Length();
            float vert = Mathf.Abs(shDepth - DepthMeters);
            float hitR = Mathf.Max(sh.Beam * 1.15f, 14f);
            if (horiz <= hitR && vert <= 16f)
            {
                Detonate(sh);
                return;
            }
        }
    }

    private void Detonate(Ship target)
    {
        Detonated = true;
        Vector3 surfPos = new(GlobalPosition.X, 0f, GlobalPosition.Z);
        // Deep muffled underwater detonation sound (follows 3 nm / frustum distant-muffled rule)
        Sfx.Play(GetParent(), Sfx.TorpedoDetonation, surfPos);
        if (target is Submarine sub && sub.CurrentDepthMeters > 4f)
        {
            // underwater hit on a submarine: water eruption only (no fire or smoke)
            BlastFx.Underwater(GetParent(), surfPos, sub.CurrentDepthMeters > 25f ? UnderwaterBlastKind.Deep : UnderwaterBlastKind.Shallow);
            sub.OnTorpedoHit(this);
        }
        else
        {
            // surface ship, under-keel: the eruption round the hull, and a fire burst inside the water mass
            BlastFx.Underwater(GetParent(), surfPos, UnderwaterBlastKind.Shallow);
            Vector3 hitPos = new(GlobalPosition.X, -2f, GlobalPosition.Z);
            bool heavyTorp = Settings != null && (Settings.DisplayName.Contains("Mk 48", System.StringComparison.OrdinalIgnoreCase) || (Settings.Warhead != null && Settings.Warhead.ExplosionUnits >= 1.5f));
            Explosion.At(GetParent(), hitPos, Forward, target, warhead: Settings.Warhead, tier: heavyTorp ? ShipBlastTier.Heavy : ShipBlastTier.Medium);
            // graphics: heavy under-keel bubble lifts and snaps the keel scaled realistically by warhead mass & ship size
            float kbStrength = ComputeKeelBreakStrength(target, heavyTorp);
            if (kbStrength > 0.05f && DisplayServer.GetName() != "headless")
                KeelBreak.Start(target, hitPos, kbStrength);
        }
        QueueFree();
    }

    public static float ComputeKeelBreakStrength(Ship target, bool heavyTorpedo)
    {
        if (target == null) return 0f;
        float len = Mathf.Max(target.Length, 20f);
        float rb = target.Damage?.Hull?.ReserveBuoyancy ?? 0f;
        if (!heavyTorpedo)
        {
            // Lightweight ASW torpedoes (Mk 54 / Yu-7 ~45 kg) can only snap small patrol craft / corvettes (<= 75 m / <= 800 t reserve buoyancy)
            bool smallCraft = rb > 0f ? rb <= 800f : len <= 75f;
            return smallCraft ? 0.85f : 0f;
        }
        // Heavyweight torpedo (Mk 48 ADCAP ~295 kg under-keel bubble):
        //   - Small/medium warships (FFG/DDG/LCS: rb <= 2800 or len <= 165 m) -> full keel break (1.10)
        //   - Large cruisers (Type 055 Renhai rb=3400, CG: rb <= 4500 or len <= 195 m) -> heavy break (0.90)
        //   - Capital ships (LHA-6 rb=6500, CVN: rb > 4500 or len > 195 m) -> 0.50 whip on fresh hull, full 1.0 break if already heavily damaged (< 55% HP)
        bool isSmallOrMedium = rb > 0f ? rb <= 2800f : len <= 165f;
        if (isSmallOrMedium) return 1.10f;
        bool isCruiser = rb > 0f ? rb <= 4500f : len <= 195f;
        if (isCruiser) return 0.90f;
        float integrity = 1f;
        var st = target.Damage?.State;
        if (st != null && st.Sections.Count > 0)
        {
            float hpSum = 0f, maxSum = 0f;
            foreach (var sec in st.Sections) { hpSum += sec.Hp; maxSum += sec.MaxHp; }
            if (maxSum > 1f) integrity = hpSum / maxSum;
        }
        return integrity < 0.55f ? 1.0f : 0.50f;
    }

    private void BuildDrogueChute()
    {
        _chuteNode = new Node3D { Name = "Mk54DrogueChute", Position = new Vector3(0f, 0f, 1.4f) };
        var canopyMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.94f, 0.94f, 0.91f),
            Roughness = 0.85f,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        };
        var canopy = new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.85f, BottomRadius = 1.35f, Height = 0.75f, RadialSegments = 10 },
            MaterialOverride = canopyMat,
            Position = new Vector3(0f, 0f, 2.1f),
            Rotation = new Vector3(Mathf.Pi * 0.5f, 0f, 0f),
        };
        _chuteNode.AddChild(canopy);

        var cordMat = new StandardMaterial3D { AlbedoColor = new Color(0.75f, 0.75f, 0.72f), Roughness = 0.9f };
        for (int i = 0; i < 4; i++)
        {
            float a = i * Mathf.Pi * 0.5f + Mathf.Pi * 0.25f;
            var cord = new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.015f, BottomRadius = 0.015f, Height = 1.9f, RadialSegments = 4 },
                MaterialOverride = cordMat,
                Position = new Vector3(Mathf.Cos(a) * 0.55f, Mathf.Sin(a) * 0.55f, 1.0f),
                Rotation = new Vector3(Mathf.Pi * 0.5f - Mathf.Sin(a) * 0.35f, Mathf.Cos(a) * 0.35f, 0f),
            };
            _chuteNode.AddChild(cord);
        }
        AddChild(_chuteNode);
    }

    private void UpdateWake(float dt)
    {
        _wakeTimer -= dt;
        if (_wakeTimer <= 0f)
        {
            _wakeTimer = 0.20f;
            _wakePoints.Insert(0, GlobalPosition);
            if (_wakePoints.Count > 36) _wakePoints.RemoveAt(_wakePoints.Count - 1);

            // Surface aerated bubble trail visible above the opaque ocean mesh
            _surfaceWakePoints.Insert(0, new Vector3(GlobalPosition.X, 0.22f, GlobalPosition.Z));
            if (_surfaceWakePoints.Count > 44) _surfaceWakePoints.RemoveAt(_surfaceWakePoints.Count - 1);
        }
        DrawWakeRibbon(_wakeImm, _wakePoints, 0.35f, 1.8f);
        DrawWakeRibbon(_surfaceWakeImm, _surfaceWakePoints, 0.85f, 3.6f);
    }

    private static void DrawWakeRibbon(ImmediateMesh imm, List<Vector3> pts, float startW, float endW)
    {
        if (imm == null) return;
        imm.ClearSurfaces();
        if (pts.Count < 2) return;
        imm.SurfaceBegin(Mesh.PrimitiveType.TriangleStrip);
        for (int i = 0; i < pts.Count; i++)
        {
            Vector3 p = pts[i];
            Vector3 dir = i < pts.Count - 1 ? (pts[i] - pts[i + 1]) : (pts[i - 1] - pts[i]);
            Vector3 side = dir.Cross(Vector3.Up).Normalized();
            if (side.LengthSquared() < 0.01f) side = Vector3.Right;
            float w = Mathf.Lerp(startW, endW, i / (float)pts.Count);
            imm.SurfaceAddVertex(p - side * w);
            imm.SurfaceAddVertex(p + side * w);
        }
        imm.SurfaceEnd();
    }
}
