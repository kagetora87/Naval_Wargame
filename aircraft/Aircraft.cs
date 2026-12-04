using System;
using System.Collections.Generic;
using Godot;
using NavalWargame.Sensors.Radar;
using NavalWargame.Weapons;

namespace NavalWargame.Aircraft;

/// <summary>Queued air-launched missile salvo waiting for the aircraft to align onto a clean firing heading.</summary>
public sealed class PendingAirFireMission
{
    public MissileLaunchMode LaunchMode = MissileLaunchMode.Rbl;
    public RadarTrack Track;
    public Vector3 BolDirection = Vector3.Forward;
    public float BolEnableDistance = 12000f;
    public float BolDestructRange = 125000f;
    public readonly List<Vector3> Waypoints = new();
    public MissileTerminalProfile? TerminalProfile;
    public bool? HomeOnJam;
    public float? SeekerOnDistance;
    public int RemainingRounds = 1;
    public float ReleaseCooldown;
    public readonly List<Missile> FiredMissiles = new();
}

/// <summary>
/// Maritime Patrol Aircraft (Boeing P-8A Poseidon): flies at patrol altitude with realistic turn rate and bank angle,
/// operates an airborne AN/APY-10 maritime surveillance radar feeding <see cref="TrackFiles"/> over the horizon,
/// executes RTS Move Orders and Combat Patrol Box patterns, and manoeuvres onto a firing heading before releasing
/// underwing AGM-84D Harpoons via <see cref="P8Launcher"/>.
/// </summary>
public partial class Aircraft : Node3D
{
    public static readonly List<Aircraft> All = new();

    public int Side;
    public string Callsign = "P-8A Poseidon";
    /// <summary>Class settings file (Tuning screen): flight, orders, weapon release, radar and model.</summary>
    public string SettingsPath = AircraftSettings.P8Path;
    /// <summary>World node where air-launched missiles and FX are spawned.</summary>
    public Node World;

    /// <summary>Live class settings (same cached instance the Tuning screen edits).</summary>
    public AircraftSettings Settings => _settings ??= AircraftSettings.Load(SettingsPath);
    private AircraftSettings _settings;

    public float CruiseSpeed => Settings.CruiseSpeed;
    public float CruiseAltitude => Settings.CruiseAltitude;

    /// <summary>Current heading (degrees clockwise from North / -Z, matching Ship convention).</summary>
    public float HeadingDeg { get; private set; }
    public float Speed { get; private set; }
    public float BankDeg { get; private set; }
    public Vector3 Forward => DirFromHeading(HeadingDeg);

    public Node3D Model { get; private set; }
    public P8Launcher Launcher { get; private set; }
    /// <summary>Radar set from <see cref="AircraftSettings.RadarFile"/> (re-read if the file is changed on the Tuning screen).</summary>
    public RadarSettings RadarSet
    {
        get
        {
            string path = Settings.RadarFile;
            if (path != _radarPath)
            {
                _radarPath = path;
                _radarSet = !string.IsNullOrEmpty(path) && ResourceLoader.Exists(path) ? ResourceLoader.Load<RadarSettings>(path) : null;
            }
            return _radarSet;
        }
    }
    private RadarSettings _radarSet;
    private string _radarPath;
    public bool RadarEnabled = true;
    /// <summary>Link 16 override: null = use Link16Rules.DefaultAircraftEquipped.</summary>
    public bool? Link16Equipped;
    /// <summary>Whether Link 16 is currently switched on for this aircraft.</summary>
    public bool Link16Enabled = true;
    public int RadarScans { get; private set; }

    // RTS Orders (queued movement waypoints + Combat Patrol Box)
    public readonly List<Vector3> MoveWaypoints = new();
    public Vector3? MoveTarget => MoveWaypoints.Count > 0 ? MoveWaypoints[0] : null;
    public Rect2? PatrolBox { get; private set; }
    public Vector3[] PatrolCorners { get; private set; }
    public int PatrolIndex { get; private set; }
    public PendingAirFireMission PendingFire { get; private set; }

    /// <summary>Human-readable current task for HUD/console.</summary>
    public string MissionStatus
    {
        get
        {
            if (PendingFire != null)
                return _inFireWindow ? $"DROPPING HARPOON ({PendingFire.RemainingRounds} LEFT)" : "ALIGNING FIRE ANGLE";
            if (PatrolBox.HasValue) return "SURFACE PATROL";
            if (MoveWaypoints.Count > 1) return $"TRANSITING ({MoveWaypoints.Count} WPs)";
            if (MoveWaypoints.Count == 1) return _orbitingMove ? "ORBITING WAYPOINT" : "TRANSITING";
            return "ORBITING";
        }
    }

    private float _radarTimer = 0.5f;
    private bool _orbitingMove;
    private bool _inFireWindow;
    private Vector3 _orbitCenter;
    private float _orbitAngle;
    private bool _echoSideSet;
    private AudioStreamPlayer3D _engineSfx;

    public override void _EnterTree()
    {
        if (!All.Contains(this)) All.Add(this);
    }

    public override void _ExitTree() => All.Remove(this);

    public override void _Ready()
    {
        var s = Settings;
        Speed = s.CruiseSpeed;
        RadarEnabled = s.RadarOnAtStart;
        if (GlobalPosition.Y < 50f)
            GlobalPosition = new Vector3(GlobalPosition.X, s.CruiseAltitude, GlobalPosition.Z);
        _orbitCenter = GlobalPosition with { Y = 0f };

        string modelPath = s.ModelPath;
        if (DisplayServer.GetName() != "headless" && !string.IsNullOrEmpty(modelPath)
            && ResourceLoader.Exists(modelPath) && GD.Load<PackedScene>(modelPath) is PackedScene ps)
        {
            Model = ps.Instantiate<Node3D>();
            AddChild(Model);
            float farAt = s.FarModelDistance;
            foreach (Node n in Model.FindChildren("*", "MeshInstance3D", true, false))
            {
                var mi = (MeshInstance3D)n;
                bool far = mi.Name.ToString().EndsWith("Far");
                mi.VisibilityRangeBegin = far ? farAt : 0f;
                mi.VisibilityRangeEnd = far ? 0f : farAt;
                mi.VisibilityRangeBeginMargin = mi.VisibilityRangeEndMargin = 250f;
                mi.VisibilityRangeFadeMode = GeometryInstance3D.VisibilityRangeFadeModeEnum.Self;
                mi.CastShadow = far ? GeometryInstance3D.ShadowCastingSetting.Off : GeometryInstance3D.ShadowCastingSetting.On;
            }
        }

        RadarEcho.Hook(GetTree());

        Launcher = new P8Launcher { Name = "P8Launcher", Aircraft = this, World = World ?? GetParent(), WeaponSettings = s.Weapon };
        AddChild(Launcher);

        if (DisplayServer.GetName() != "headless")
            _engineSfx = Sfx.Play(this, Sfx.JetEngine, Vector3.Zero, attach: true, fadeIn: 1.0f);

        ApplyTransform();
    }

    /// <summary>Sets initial heading immediately (degrees clockwise from North / -Z).</summary>
    public void SetHeadingImmediate(float headingDeg)
    {
        HeadingDeg = Mathf.PosMod(headingDeg, 360f);
        ApplyTransform();
    }

    /// <summary>RTS Move Order: replace current movement orders, fly to <paramref name="seaPos"/> and orbit on station.</summary>
    public void OrderMoveTo(Vector3 seaPos)
    {
        PatrolBox = null;
        PatrolCorners = null;
        MoveWaypoints.Clear();
        MoveWaypoints.Add(seaPos with { Y = 0f });
        _orbitingMove = false;
        _orbitCenter = seaPos with { Y = 0f };
    }

    /// <summary>Shift+Right-Click Move Waypoint: append <paramref name="seaPos"/> to the aircraft's movement sequence.</summary>
    public void AppendMoveWaypoint(Vector3 seaPos)
    {
        PatrolBox = null;
        PatrolCorners = null;
        if (_orbitingMove) MoveWaypoints.Clear();
        MoveWaypoints.Add(seaPos with { Y = 0f });
        _orbitingMove = false;
        _orbitCenter = seaPos with { Y = 0f };
    }

    /// <summary>RTS Combat Patrol Box: fly to the box spanned by two sea corners and patrol its perimeter.</summary>
    public void OrderPatrolBox(Vector3 cornerA, Vector3 cornerB)
    {
        float minX = Mathf.Min(cornerA.X, cornerB.X);
        float maxX = Mathf.Max(cornerA.X, cornerB.X);
        float minZ = Mathf.Min(cornerA.Z, cornerB.Z);
        float maxZ = Mathf.Max(cornerA.Z, cornerB.Z);
        // Grow small boxes so the aircraft has room to turn at cruise speed
        float minSide = Settings.MinPatrolBoxSize;
        if (maxX - minX < minSide) { float cx = 0.5f * (minX + maxX); minX = cx - minSide * 0.5f; maxX = cx + minSide * 0.5f; }
        if (maxZ - minZ < minSide) { float cz = 0.5f * (minZ + maxZ); minZ = cz - minSide * 0.5f; maxZ = cz + minSide * 0.5f; }

        PatrolBox = new Rect2(minX, minZ, maxX - minX, maxZ - minZ);
        float insetX = Mathf.Min(Settings.PatrolCornerInset, (maxX - minX) * 0.15f);
        float insetZ = Mathf.Min(Settings.PatrolCornerInset, (maxZ - minZ) * 0.15f);
        PatrolCorners = new[]
        {
            new Vector3(minX + insetX, 0f, minZ + insetZ),
            new Vector3(maxX - insetX, 0f, minZ + insetZ),
            new Vector3(maxX - insetX, 0f, maxZ - insetZ),
            new Vector3(minX + insetX, 0f, maxZ - insetZ),
        };
        // Start at the closest corner
        Vector3 flatPos = GlobalPosition with { Y = 0f };
        int best = 0;
        float bestD = float.MaxValue;
        for (int i = 0; i < PatrolCorners.Length; i++)
        {
            float d = flatPos.DistanceSquaredTo(PatrolCorners[i]);
            if (d < bestD) { bestD = d; best = i; }
        }
        PatrolIndex = best;
        MoveWaypoints.Clear();
        _orbitingMove = false;
    }

    /// <summary>Queues a Harpoon fire mission; the P-8 manoeuvres onto the firing heading first, drops the salvo, then resumes patrol.</summary>
    public void QueueFireMission(PendingAirFireMission mission)
    {
        PendingFire = mission;
        _inFireWindow = false;
    }

    public void CancelFireMission()
    {
        PendingFire = null;
        _inFireWindow = false;
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        if (dt <= 0f) return;

        // Tag our own RadarEcho with our Side once RadarEcho.Hook attaches it
        if (!_echoSideSet && RadarEcho.For(this) is { } ownEcho)
        {
            ownEcho.Side = Side;
            _echoSideSet = true;
        }

        // 1. Choose desired heading from active order / fire-mission alignment
        float desiredHeading = ComputeDesiredHeading(dt);

        // 2. Smooth turn + realistic bank roll
        var s = Settings;
        float err = WrapDeg(desiredHeading - HeadingDeg);
        float maxStep = s.TurnRate * dt;
        float step = Mathf.Clamp(err, -maxStep, maxStep);
        HeadingDeg = Mathf.PosMod(HeadingDeg + step, 360f);

        float targetBank = Mathf.Clamp(err * s.BankPerHeadingError, -s.MaxBank, s.MaxBank);
        BankDeg = Mathf.MoveToward(BankDeg, targetBank, s.RollRate * dt);

        // 3. Advance aircraft position & smoothly hold cruise altitude
        Speed = Mathf.MoveToward(Speed, s.CruiseSpeed, s.SpeedChangeRate * dt);
        Vector3 fwd = Forward;
        Vector3 pos = GlobalPosition + fwd * (Speed * dt);
        pos.Y = Mathf.MoveToward(pos.Y, s.CruiseAltitude, s.ClimbRate * dt);
        GlobalPosition = pos;
        ApplyTransform();

        // 4. Execute pending fire mission release when aligned
        StepPendingFire(dt);

        // 5. AN/APY-10 airborne maritime surveillance radar scan
        StepRadar(dt);
    }

    private float ComputeDesiredHeading(float dt)
    {
        Vector3 flatPos = GlobalPosition with { Y = 0f };

        if (PendingFire != null)
        {
            Vector3 aimDir = DesiredFireDirection(PendingFire, flatPos);
            if (aimDir.LengthSquared() > 1e-4f)
                return HeadingOf(aimDir);
        }

        float arrive = Settings.ArrivalRadius;
        if (PatrolCorners != null && PatrolCorners.Length > 0)
        {
            Vector3 wp = PatrolCorners[PatrolIndex];
            if (flatPos.DistanceTo(wp) < arrive)
                PatrolIndex = (PatrolIndex + 1) % PatrolCorners.Length;
            return HeadingOf(PatrolCorners[PatrolIndex] - flatPos);
        }

        if (MoveWaypoints.Count > 0)
        {
            Vector3 mt = MoveWaypoints[0];
            float d = flatPos.DistanceTo(mt);
            if (!_orbitingMove && d < arrive)
            {
                if (MoveWaypoints.Count > 1)
                {
                    MoveWaypoints.RemoveAt(0);
                    mt = MoveWaypoints[0];
                }
                else
                {
                    _orbitingMove = true;
                    _orbitCenter = mt;
                    _orbitAngle = Mathf.Atan2(flatPos.Z - mt.Z, flatPos.X - mt.X);
                }
            }
            if (!_orbitingMove)
                return HeadingOf(mt - flatPos);
        }

        // Gentle circular holding orbit around _orbitCenter
        float orbitRadius = Mathf.Max(Settings.OrbitRadius, 200f);
        _orbitAngle += (Speed / orbitRadius) * dt * Settings.OrbitPace;
        Vector3 tangentPt = _orbitCenter + new Vector3(Mathf.Cos(_orbitAngle + 0.5f) * orbitRadius, 0f, Mathf.Sin(_orbitAngle + 0.5f) * orbitRadius);
        return HeadingOf(tangentPt - flatPos);
    }

    private Vector3 DesiredFireDirection(PendingAirFireMission fm, Vector3 flatPos)
    {
        if (fm.Waypoints.Count > 0)
        {
            Vector3 toWp = (fm.Waypoints[0] with { Y = 0f }) - flatPos;
            if (toWp.LengthSquared() > 100f) return toWp.Normalized();
        }
        if (fm.LaunchMode == MissileLaunchMode.Bol)
        {
            Vector3 bd = fm.BolDirection with { Y = 0f };
            return bd.LengthSquared() > 1e-4f ? bd.Normalized() : Forward;
        }
        if (fm.Track != null)
        {
            Vector3 est = TrackFiles.EstimateNow(fm.Track) with { Y = 0f };
            Vector3 toT = est - flatPos;
            if (toT.LengthSquared() > 100f) return toT.Normalized();
        }
        return Forward;
    }

    private void StepPendingFire(float dt)
    {
        if (PendingFire == null) { _inFireWindow = false; return; }
        if (Launcher == null || Launcher.ReadyCount <= 0 || PendingFire.RemainingRounds <= 0)
        {
            PendingFire = null;
            _inFireWindow = false;
            return;
        }

        Vector3 flatPos = GlobalPosition with { Y = 0f };
        Vector3 fireDir = DesiredFireDirection(PendingFire, flatPos);
        float fireHeading = HeadingOf(fireDir);
        float err = Mathf.Abs(WrapDeg(fireHeading - HeadingDeg));

        // Check max range for RBL
        bool inRange = true;
        if (PendingFire.LaunchMode == MissileLaunchMode.Rbl && PendingFire.Track != null)
        {
            Vector3 est = TrackFiles.EstimateNow(PendingFire.Track) with { Y = 0f };
            float maxR = Launcher.WeaponSettings?.MaxRange ?? 125000f;
            if (flatPos.DistanceTo(est) > maxR) inRange = false;
        }

        _inFireWindow = err <= Settings.FireAlignTolerance && inRange;
        if (!_inFireWindow) return;

        PendingFire.ReleaseCooldown -= dt;
        if (PendingFire.ReleaseCooldown > 0f) return;

        var m = Launcher.ReleaseRound(PendingFire);
        if (m != null) PendingFire.FiredMissiles.Add(m);
        PendingFire.RemainingRounds--;
        PendingFire.ReleaseCooldown = Settings.ReleaseInterval;

        if (PendingFire.RemainingRounds <= 0 || Launcher.ReadyCount <= 0)
        {
            PendingFire = null;
            _inFireWindow = false;
        }
    }

    private void StepRadar(float dt)
    {
        TrackFiles.Tick(dt);
        var radarSet = RadarSet;
        if (!RadarEnabled || radarSet == null) return;
        var rules = RadarRules.Load();
        if (!rules.Enabled) return;

        _radarTimer -= dt;
        if (_radarTimer > 0f) return;
        _radarTimer += Mathf.Max(radarSet.ScanPeriod, 0.5f);
        if (_radarTimer < 0f) _radarTimer = radarSet.ScanPeriod;
        RadarScans++;

        Vector3 at = GlobalPosition;
        float alt = Mathf.Max(at.Y, 20f);
        foreach (var e in RadarEcho.All.ToArray())
        {
            if (!e.Alive || e.Body == this || (e.Side >= 0 && e.Side == Side)) continue;
            var ret = RadarModel.Compute(rules, radarSet, at, alt, null, e);
            if (!ret.InCover) continue;
            if (RadarModel.Rng.Randf() >= rules.Chance(ret.Db)) continue;
            float err = RadarModel.MeasureError(radarSet, ret.Range, ret.Db);
            TrackFiles.Report(Side, e, ret, RadarModel.Measure(e.Body.GlobalPosition, err), err, radarSet.ShortName, null, this);
        }
    }

    private void ApplyTransform()
    {
        // Heading 0 = -Z, clockwise toward +X; Bank > 0 rolls right wing down
        var yaw = new Basis(Vector3.Up, Mathf.DegToRad(-HeadingDeg));
        var roll = new Basis(Vector3.Forward, Mathf.DegToRad(-BankDeg));
        GlobalBasis = yaw * roll;
    }

    public static Vector3 DirFromHeading(float deg)
    {
        float r = Mathf.DegToRad(deg);
        return new Vector3(Mathf.Sin(r), 0f, -Mathf.Cos(r));
    }

    public static float HeadingOf(Vector3 dir) => Mathf.PosMod(Mathf.RadToDeg(Mathf.Atan2(dir.X, -dir.Z)), 360f);

    private static float WrapDeg(float deg) => Mathf.PosMod(deg + 180f, 360f) - 180f;
}
