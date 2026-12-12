using System;
using System.Collections.Generic;
using Godot;
using NavalWargame.Sensors.Emcon;
using NavalWargame.Sensors.Radar;
using NavalWargame.Sensors.Sonar;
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
    /// <summary>Optional visual glTF path override when sharing a base settings file across airframes.</summary>
    public string ModelPathOverride = "";
    /// <summary>Optional modular mission loadout file (<c>res://aircraft/loadouts/*.tres</c>).</summary>
    public string LoadoutPath = "";
    /// <summary>Optional direct loadout reference (overrides <see cref="LoadoutPath"/>).</summary>
    public Loadouts.AircraftLoadout LoadoutOverride;
    /// <summary>Optional trimmed takeoff internal fuel (kg); null uses loadout default.</summary>
    public float? InitialInternalFuelKgOverride;
    /// <summary>Whether external drop tanks defined by <see cref="Loadout"/> are mounted.</summary>
    public bool MountExternalTanks = true;
    /// <summary>Optional home airbase or carrier deck controller that launched this aircraft.</summary>
    public Airbase.AirbaseController HomeAirbase;
    /// <summary>Identifier of the <see cref="Airbase.SquadronEntry"/> bound to this aircraft.</summary>
    public string AirbaseEntryId = "";
    /// <summary>Optional fallback home position for standalone flights without a bound <see cref="HomeAirbase"/>.</summary>
    public Vector3? HomePositionOverride;
    /// <summary>World node where air-launched missiles and FX are spawned.</summary>
    public Node World;

    /// <summary>Active modular loadout, if assigned.</summary>
    public Loadouts.AircraftLoadout Loadout => LoadoutOverride ?? (!string.IsNullOrEmpty(LoadoutPath) ? Loadouts.AircraftLoadout.Load(LoadoutPath) : null);
    /// <summary>Fuel endurance, drop-tank, afterburner, and Joker/Bingo state (active when <c>AirWingRules.EnforceFuelAndDeckOps</c> is true).</summary>
    public AirFuelState Fuel { get; internal set; }
    /// <summary>When true (and <c>EnforceFuelAndDeckOps</c> is active), flies at <see cref="AirFuelState.DashSpeedMps"/> burning afterburner fuel.</summary>
    public bool AfterburnerOrdered { get; set; }
    /// <summary>Optional tactical heading override driven by <see cref="Bvr.BvrFlightAi"/> (deg, null = normal waypoint/patrol steering).</summary>
    public float? HeadingOverrideDeg { get; set; }
    /// <summary>Optional tactical altitude override driven by <see cref="Bvr.BvrFlightAi"/> (m, null = cruise altitude).</summary>
    public float? AltitudeOverrideM { get; set; }
    /// <summary>Active friendly tanker assigned for aerial refueling, if any.</summary>
    public Aar.TankerController AssignedTanker { get; private set; }
    /// <summary>When true, reaching Bingo automatically diverts to a closer tanker or initiates RTB.</summary>
    public bool AutoRtbOnBingo { get; set; } = true;
    /// <summary>True once this aircraft has initiated automatic Bingo RTB.</summary>
    public bool IsRtbBingo { get; private set; }

    public Vector3 HomeBasePosition =>
        HomeAirbase != null && IsInstanceValid(HomeAirbase) ? HomeAirbase.GlobalPosition : (HomePositionOverride ?? _spawnOrigin);

    public event Action<Aircraft> JokerReached;
    public event Action<Aircraft> BingoReached;
    public event Action<Aircraft, Aar.TankerController> RefuelCompleted;

    /// <summary>Live class settings (same cached instance the Tuning screen edits).</summary>
    public AircraftSettings Settings => _settings ??= AircraftSettings.Load(SettingsPath);
    private AircraftSettings _settings;

    public virtual float CruiseSpeed => Settings.CruiseSpeed;
    public virtual float CruiseAltitude => Settings.CruiseAltitude;

    /// <summary>Current heading (degrees clockwise from North / -Z, matching Ship convention).</summary>
    public float HeadingDeg { get; protected set; }
    public float Speed { get; protected set; }
    /// <summary>Live lateral maneuver G-load (e.g. fighter defensive break-turns).</summary>
    public float CurrentLateralG { get; private set; }
    private float _prevHeadingForG;
    private bool _hasPrevHeadingForG;
    public float PitchDeg { get; protected set; }
    public float BankDeg { get; protected set; }
    public Vector3 Forward => DirFromHeading(HeadingDeg);

    /// <summary>Physical airfield ground/takeoff/landing controller when operating from a land airfield with <see cref="Airbase.AirfieldGeometry"/>.</summary>
    public Airbase.AirfieldFlightOps AirfieldOps { get; internal set; }
    /// <summary>True when starting parked on a land airfield so _Ready does not snap altitude to cruise.</summary>
    public bool SpawnOnGround { get; set; }
    public bool IsOnGround => AirfieldOps != null && AirfieldOps.IsOnGround;
    /// <summary>True once this aircraft has been shot down and is falling/destroyed.</summary>
    public bool IsDestroyed { get; private set; }
    /// <summary>True while tumbling downward in flames toward water/terrain impact.</summary>
    public bool IsFalling { get; private set; }
    /// <summary>Minimum land runway length required for takeoff and landing (m).</summary>
    public float MinRunwayLengthM => Loadout != null && Loadout.MinRunwayLengthM > 0f
        ? Loadout.MinRunwayLengthM
        : Settings.MinRunwayLengthM;

    public Node3D Model { get; private set; }
    public P8Launcher Launcher { get; private set; }
    protected virtual string DefaultRadarFile => Loadout is { AewRadarOverridePath.Length: > 0 } lo ? lo.AewRadarOverridePath : Settings.RadarFile;
    /// <summary>Radar set from <see cref="AircraftSettings.RadarFile"/> (re-read if the file is changed on the Tuning screen).</summary>
    public RadarSettings RadarSet
    {
        get
        {
            string path = DefaultRadarFile;
            if (path != _radarPath)
            {
                _radarPath = path;
                _radarSet = RadarSettings.Load(path);
            }
            return _radarSet;
        }
    }
    private RadarSettings _radarSet;
    private string _radarPath;
    public bool RadarEnabled = true;
    public bool RadarWorking
    {
        get
        {
            if (!IsInsideTree() || !RadarEnabled || RadarSet == null) return false;
            var emcon = EmconController.Resolve(this);
            return emcon == null || emcon.AllowsRadar(RadarSet);
        }
    }
    /// <summary>Link 16 override: null = use Link16Rules.DefaultAircraftEquipped.</summary>
    public bool? Link16Equipped;
    /// <summary>Whether Link 16 is currently switched on for this aircraft.</summary>
    public bool Link16Enabled = true;
    public int RadarScans { get; private set; }
    /// <summary>Remaining sonobuoys in the P-8A rotary launchers (60-buoy tactical loadout).</summary>
    public int SonobuoyCapacity { get; set; } = 60;
    public int SonobuoysRemaining { get; private set; } = 60;
    /// <summary>Queued sonobuoy drop points the P-8A will fly over and eject in sequence.</summary>
    public readonly List<(Vector3 SeaPos, SonobuoyType Type, bool Deep)> PendingSonobuoyDrops = new();

    // RTS Orders (queued movement waypoints + Combat Patrol Box)
    public readonly List<Vector3> MoveWaypoints = new();
    public Vector3? MoveTarget => MoveWaypoints.Count > 0 ? MoveWaypoints[0] : null;
    public Rect2? PatrolBox { get; private set; }
    public Vector3[] PatrolCorners { get; private set; }
    public int PatrolIndex { get; private set; }
    public PendingAirFireMission PendingFire { get; private set; }

    /// <summary>Human-readable current task for HUD/console.</summary>
    public virtual string MissionStatus
    {
        get
        {
            if (IsDestroyed) return "SHOT DOWN";
            if (AirfieldOps != null && !string.IsNullOrEmpty(AirfieldOps.PhaseStatusLabel))
                return AirfieldOps.PhaseStatusLabel;
            if (AssignedTanker != null && IsInstanceValid(AssignedTanker)) return "AAR REFUELING";
            if (IsRtbBingo) return "RTB (BINGO FUEL)";
            if (PendingFire != null)
                return _inFireWindow ? $"DROPPING HARPOON ({PendingFire.RemainingRounds} LEFT)" : "ALIGNING FIRE ANGLE";
            if (PatrolBox.HasValue)
            {
                var cwc = Weapons.Doctrine.WarfareCommanderState.ForSide(Side);
                return cwc.ScarZone.HasValue && cwc.ScarAssignedAircraft.Contains(this) ? "SCAR PATROL" : "SURFACE PATROL";
            }
            if (MoveWaypoints.Count > 1) return $"TRANSITING ({MoveWaypoints.Count} WPs)";
            if (MoveWaypoints.Count == 1) return _orbitingMove ? "ORBITING WAYPOINT" : "TRANSITING";
            return "ORBITING";
        }
    }

    /// <summary>
    /// Raised when a friendly aircraft deviates from its patrol/transit route to stay clear of a hostile warship's SAM envelope.
    /// Args: (aircraft, owningCommanderTag e.g. "_Z (SCC)", threatTrack, dangerRadiusNm).
    /// </summary>
    public static event Action<Aircraft, string, RadarTrack, float> SamAvoidanceDeviation;

    private double _lastSamWarnTime = -100.0;
    private float _radarTimer = 0.5f;
    protected bool _orbitingMove;
    private bool _inFireWindow;
    private bool _buoyExtendingOutbound;
    private float _buoyExtendHeadingDeg;
    private Vector3 _buoyExtendTarget;
    protected Vector3 _orbitCenter;
    private Vector3 _lastSpeedPos;
    private bool _hasSpeedPos;
    private readonly List<(MeshInstance3D Mesh, StandardMaterial3D Mat)> _jetPlumes = new();
    private float _jetAfterburner01;
    protected Vector3 _spawnOrigin;
    protected float _orbitAngle;
    private bool _echoSideSet;
    private AudioStreamPlayer3D _engineSfx;
    private Vector3 _fallVel;
    private Vector3 _fallSpinDegPerSec;
    private float _fallSmokeTimer;
    private bool _impacted;

    public override void _EnterTree()
    {
        if (!All.Contains(this)) All.Add(this);
        EmitterRegistry.Invalidate();
    }

    public override void _ExitTree()
    {
        AirfieldOps?.ReleaseRunwayLock();
        All.Remove(this);
        EmitterRegistry.Invalidate();
    }

    public override void _Ready()
    {
        var s = Settings;
        var lo = Loadout;
        Fuel = lo != null
            ? AirFuelState.FromLoadout(lo, InitialInternalFuelKgOverride, MountExternalTanks)
            : AirFuelState.FromAircraftSettings(s);
        Fuel.JokerReached += _ => JokerReached?.Invoke(this);
        Fuel.BingoReached += _ => BingoReached?.Invoke(this);

        Speed = SpawnOnGround ? 0f : (Airbase.AirWingRules.Load().EnforceFuelAndDeckOps && lo != null ? Fuel.TransitSpeedMps : CruiseSpeed);
        SonobuoysRemaining = SonobuoyCapacity;
        RadarEnabled = DefaultRadarOnAtStart;
        if (!SpawnOnGround && GlobalPosition.Y < 50f)
            GlobalPosition = new Vector3(GlobalPosition.X, CruiseAltitude, GlobalPosition.Z);
        _spawnOrigin = GlobalPosition with { Y = 0f };
        _orbitCenter = _spawnOrigin;

        string modelPath = ResolveModelPath();
        if ((LoadModelInHeadless || DisplayServer.GetName() != "headless") && !string.IsNullOrEmpty(modelPath)
            && ResourceLoader.Exists(modelPath) && GD.Load<PackedScene>(modelPath) is PackedScene ps)
        {
            Model = ps.Instantiate<Node3D>();
            AddChild(Model);
            NavalWargame.Ships.ModelRig.SetupAircraftMaterials(Model);
            float farAt = DefaultFarModelDistance;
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
            if (this is not F35bAircraft && this is not Mv22Aircraft && DisplayServer.GetName() != "headless")
                AttachGenericJetPlumes();
        }

        RadarEcho.Hook(GetTree());

        if (HasP8Launcher)
        {
            Launcher = new P8Launcher { Name = "P8Launcher", Aircraft = this, World = World ?? GetParent(), WeaponSettings = s.Weapon };
            AddChild(Launcher);
        }

        if (DisplayServer.GetName() != "headless")
            _engineSfx = Sfx.Play(this, Sfx.JetEngine, Vector3.Zero, attach: true, fadeIn: 1.0f);

        ApplyTransform();
    }

    /// <summary>Assigns this aircraft to intercept and hook up with an orbiting friendly <see cref="Aar.TankerController"/>.</summary>
    public bool OrderRefuelFrom(Aar.TankerController tanker)
    {
        if (tanker == null || !IsInstanceValid(tanker) || !tanker.IsAvailableForAar) return false;
        if (tanker.TankerAircraft == this || tanker.Side != Side) return false;
        AssignedTanker = tanker;
        AfterburnerOrdered = false;
        IsRtbBingo = false;
        return true;
    }

    public void CancelRefuel() => AssignedTanker = null;

    /// <summary>Jettisons external drop tanks to shed drag and weight in combat.</summary>
    public float JettisonDropTanks() => Fuel?.JettisonDropTanks() ?? 0f;

    internal void OnRefuelComplete(Aar.TankerController tanker)
    {
        if (AssignedTanker == tanker)
            AssignedTanker = null;
        IsRtbBingo = false;
        RecomputeFuelThresholds();
        RefuelCompleted?.Invoke(this, tanker);
    }

    internal void OnAssignedTankerUnavailable(Aar.TankerController tanker)
    {
        if (AssignedTanker == tanker)
            AssignedTanker = null;
        RecomputeFuelThresholds();
    }

    /// <summary>Recomputes dynamic Bingo/Joker fuel thresholds and initiates tanker diversion or RTB when enforced.</summary>
    public void RecomputeFuelThresholds()
    {
        if (Fuel == null) return;
        float distHomeM = (GlobalPosition with { Y = 0f }).DistanceTo(HomeBasePosition with { Y = 0f });
        Fuel.EvaluateThresholds(distHomeM);

        if (!Airbase.AirWingRules.Load().EnforceFuelAndDeckOps) return;
        if (!AutoRtbOnBingo || !Fuel.BingoReachedFlag) return;
        if (AssignedTanker != null && IsInstanceValid(AssignedTanker) && AssignedTanker.IsAvailableForAar) return;
        if (IsRtbBingo) return;

        bool isTanker = GetNodeOrNull<Aar.TankerController>("TankerController") != null;
        if (!isTanker)
        {
            var tanker = Aar.TankerController.FindNearestAvailable(Side, GlobalPosition, minOffloadKg: 300f);
            if (tanker != null && tanker.TankerAircraft != null)
            {
                float distTankerM = (GlobalPosition with { Y = 0f }).DistanceTo(tanker.TankerAircraft.GlobalPosition with { Y = 0f });
                if (distTankerM < distHomeM)
                {
                    OrderRefuelFrom(tanker);
                    return;
                }
            }
        }

        InitiateBingoRtb();
    }

    private void InitiateBingoRtb()
    {
        IsRtbBingo = true;
        AfterburnerOrdered = false;
        AssignedTanker = null;
        if (HomeAirbase != null && IsInstanceValid(HomeAirbase) && !string.IsNullOrEmpty(AirbaseEntryId))
        {
            foreach (var e in HomeAirbase.Roster)
            {
                if (e.Id == AirbaseEntryId && e.State == Airbase.AirframeState.Airborne)
                {
                    HomeAirbase.OrderRecover(e);
                    return;
                }
            }
        }
        OrderMoveTo(HomeBasePosition);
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

    /// <summary>Drops a single DIFAR or DICASS sonobuoy from the P-8A rotary launcher.</summary>
    public Sonobuoy DropSonobuoy(SonobuoyType type, bool deep, Vector3? seaPos = null)
    {
        if (!IsInsideTree() || SonobuoysRemaining <= 0) return null;
        Node parent = World ?? GetParent();
        if (parent == null || !IsInstanceValid(parent)) return null;
        SonobuoysRemaining--;
        Vector3 pos = (seaPos ?? GlobalPosition) with { Y = 0f };
        return Sonobuoy.Spawn(parent, Side, pos, type, deep);
    }

    /// <summary>Drops a standard sonobuoy pattern (Single, BarrierLine, or Box4) consuming available P-8A buoys.</summary>
    public List<Sonobuoy> DropSonobuoyPattern(
        SonobuoyPattern pattern,
        SonobuoyType type,
        bool deep,
        Vector3? center = null,
        int count = 3,
        float spacingM = 2500f,
        float bearingDeg = 0f)
    {
        var dropped = new List<Sonobuoy>();
        if (!IsInsideTree() || SonobuoysRemaining <= 0) return dropped;
        var pts = Sonobuoy.ComputePatternPositions(pattern, (center ?? GlobalPosition) with { Y = 0f }, count, spacingM, bearingDeg);
        for (int i = 0; i < pts.Length && SonobuoysRemaining > 0; i++)
        {
            var b = DropSonobuoy(type, deep, pts[i]);
            if (b != null) dropped.Add(b);
        }
        return dropped;
    }

    /// <summary>Queues a fly-and-drop sonobuoy mission; the P-8A flies over each point and physically ejects each buoy.</summary>
    public void OrderSonobuoyDrop(IReadOnlyList<Vector3> seaPoints, SonobuoyType type, bool deep)
    {
        if (seaPoints == null || seaPoints.Count == 0 || SonobuoysRemaining <= 0) return;
        PendingSonobuoyDrops.Clear();
        PatrolBox = null;
        PatrolCorners = null;
        MoveWaypoints.Clear();
        _orbitingMove = false;
        var ordered = Sonobuoy.OptimizeDropOrder(GlobalPosition, Forward, seaPoints, turnPenaltyM: 350f);
        int n = Math.Min(ordered.Count, SonobuoysRemaining);
        for (int i = 0; i < n; i++)
        {
            Vector3 pt = ordered[i] with { Y = 0f };
            PendingSonobuoyDrops.Add((pt, type, deep));
            MoveWaypoints.Add(pt);
        }
        _orbitCenter = MoveWaypoints[^1];
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        if (dt <= 0f) return;

        if (IsFalling)
        {
            StepShotDownFall(dt);
            return;
        }
        if (IsDestroyed) return;

        // Release queued sonobuoys directly over each drop point
        if (PendingSonobuoyDrops.Count > 0 && SonobuoysRemaining > 0)
        {
            var next = PendingSonobuoyDrops[0];
            Vector3 flat = GlobalPosition with { Y = 0f };
            float dist = flat.DistanceTo(next.SeaPos);
            // Drop when passing directly overhead (within 280 m; or within 450 m if already passing abeam)
            bool passingAbeam = dist <= 450f && (next.SeaPos - flat).Dot(Forward) <= 0f;
            if (dist <= 280f || passingAbeam)
            {
                PendingSonobuoyDrops.RemoveAt(0);
                _buoyExtendingOutbound = false;
                if (MoveWaypoints.Count > 0 && MoveWaypoints[0].DistanceTo(next.SeaPos) < 5f)
                    MoveWaypoints.RemoveAt(0);
                Node parent = World ?? GetParent();
                if (parent != null && IsInstanceValid(parent))
                {
                    SonobuoysRemaining--;
                    Vector3 dropPos = GlobalPosition + Vector3.Down * 2.5f;
                    Vector3 initVel = Forward * (Speed * 0.25f) + Vector3.Down * 8f;
                    Sonobuoy.SpawnAirDropped(parent, Side, dropPos, initVel, next.Type, next.Deep, next.SeaPos);
                }
            }
        }

        // Tag our own RadarEcho with our Side once RadarEcho.Hook attaches it
        if (!_echoSideSet && RadarEcho.For(this) is { } ownEcho)
        {
            ownEcho.Side = Side;
            _echoSideSet = true;
        }

        if (AirfieldOps != null && AirfieldOps.Step(dt))
        {
            UpdateAirfieldAudio();
            if (!AirfieldOps.IsOnGround)
            {
                StepPendingFire(dt);
                StepRadar(dt);
            }
            return;
        }

        if (!StepCustomFlightKinematics(dt))
        {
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

            // 3. Advance aircraft position & smoothly hold cruise/AAR altitude and speed
            bool enforceFuel = Airbase.AirWingRules.Load().EnforceFuelAndDeckOps;
            float targetSpeed = s.CruiseSpeed;
            float targetAlt = AltitudeOverrideM ?? s.CruiseAltitude;

            if (enforceFuel && Fuel != null)
            {
                bool tanking = AssignedTanker != null && IsInstanceValid(AssignedTanker) && AssignedTanker.IsAvailableForAar && AssignedTanker.TankerAircraft != null;
                if (tanking)
                {
                    var ta = AssignedTanker.TankerAircraft;
                    float distXz = (GlobalPosition with { Y = 0f }).DistanceTo(ta.GlobalPosition with { Y = 0f });
                    targetAlt = ta.GlobalPosition.Y;
                    if (distXz <= 180f) targetSpeed = ta.Speed;
                    else if (distXz <= 1200f) targetSpeed = Mathf.Max(ta.Speed + 30f, Fuel.TransitSpeedMps);
                    else targetSpeed = Fuel.TransitSpeedMps;
                }
                else
                {
                    if (AssignedTanker != null) AssignedTanker = null;
                    targetSpeed = (AfterburnerOrdered && !IsRtbBingo && !Fuel.IsEmpty) ? Fuel.DashSpeedMps : Fuel.TransitSpeedMps;
                }

                Fuel.AfterburnerActive = AfterburnerOrdered && !tanking && !IsRtbBingo && !Fuel.IsEmpty;
                Fuel.Step(dt);
                RecomputeFuelThresholds();
            }

            // Slow to realistic ~185 kn (95 m/s) ASW patrol speed when closing on or running a sonobuoy drop pattern
            if (PendingSonobuoyDrops.Count > 0 && !IsRtbBingo && (AssignedTanker == null || !IsInstanceValid(AssignedTanker)))
            {
                Vector3 flatNow = GlobalPosition with { Y = 0f };
                if (flatNow.DistanceTo(PendingSonobuoyDrops[0].SeaPos) <= 6000f)
                    targetSpeed = Mathf.Min(targetSpeed, 95f);
            }

            Speed = Mathf.MoveToward(Speed, targetSpeed, s.SpeedChangeRate * dt);
            Vector3 fwd = Forward;
            Vector3 pos = GlobalPosition + fwd * (Speed * dt);
            pos.Y = Mathf.MoveToward(pos.Y, targetAlt, s.ClimbRate * dt);
            GlobalPosition = pos;
            ApplyTransform();
        }
        else if (_hasSpeedPos && dt > 1e-4f)
        {
            // Universal physical speed tracking whenever an external controller (e.g. flight deck) moves the aircraft
            float disp = new Vector2(GlobalPosition.X - _lastSpeedPos.X, GlobalPosition.Z - _lastSpeedPos.Z).Length();
            float measured = disp / dt;
            Speed = measured < 0.15f ? 0f : Mathf.Lerp(Speed, measured, Mathf.Clamp(dt * 8f, 0f, 1f));
        }

        _lastSpeedPos = GlobalPosition;
        _hasSpeedPos = true;
        if (_hasPrevHeadingForG && dt > 1e-4f)
        {
            float dHdgRad = Mathf.DegToRad(Mathf.Abs(Mathf.PosMod(HeadingDeg - _prevHeadingForG + 180f, 360f) - 180f));
            float instG = (dHdgRad / dt) * Speed / 9.81f;
            CurrentLateralG = Mathf.Lerp(CurrentLateralG, instG, Mathf.Clamp(dt * 6f, 0f, 1f));
        }
        _prevHeadingForG = HeadingDeg;
        _hasPrevHeadingForG = true;
        UpdateGenericJetPlumes(dt);

        // 4. Execute pending fire mission release when aligned (and auto-engage SCAR targets if assigned)
        StepScarAutoEngage(dt);
        StepPendingFire(dt);

        // 5. AN/APY-10 airborne maritime surveillance radar scan
        StepRadar(dt);
    }

    protected virtual bool LoadModelInHeadless => false;
    protected virtual bool HasP8Launcher => true;
    protected virtual float DefaultFarModelDistance => Settings.FarModelDistance;
    protected virtual float DefaultOrbitRadius => Settings.OrbitRadius;
    protected virtual bool DefaultRadarOnAtStart => Settings.RadarOnAtStart;

    protected virtual string ResolveModelPath() => !string.IsNullOrEmpty(ModelPathOverride)
        ? ModelPathOverride
        : (!string.IsNullOrEmpty(Loadout?.ModelPath) ? Loadout.ModelPath : Settings.ModelPath);

    protected virtual bool StepCustomFlightKinematics(float dt) => false;

    private void AttachGenericJetPlumes()
    {
        if (Model == null || !IsInstanceValid(Model)) return;
        foreach (Node n in Model.FindChildren("*", "Node3D", true, false))
        {
            string nm = n.Name.ToString();
            if (!nm.Contains("Exhaust", System.StringComparison.OrdinalIgnoreCase) && !nm.Contains("Afterburner", System.StringComparison.OrdinalIgnoreCase))
                continue;
            var mat = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                BlendMode = BaseMaterial3D.BlendModeEnum.Add,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled,
                AlbedoColor = new Color(1.0f, 0.55f, 0.18f, 0.10f),
            };
            var plume = new MeshInstance3D
            {
                Name = $"{nm}_Plume",
                Mesh = new CylinderMesh { TopRadius = 0.02f, BottomRadius = 0.35f, Height = 1.0f, RadialSegments = 10 },
                MaterialOverride = mat,
                Rotation = new Vector3(Mathf.Pi * 0.5f, 0f, 0f),
                Position = new Vector3(0f, 0f, 0.25f),
                Scale = new Vector3(0.20f, 0.45f, 0.20f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Visible = false,
            };
            n.AddChild(plume);
            _jetPlumes.Add((plume, mat));
        }
    }

    private void UpdateGenericJetPlumes(float dt)
    {
        if (_jetPlumes.Count == 0) return;
        bool buster = !IsOnGround && (AfterburnerOrdered || (Fuel != null && Fuel.AfterburnerActive) || Speed > CruiseSpeed * 1.06f);
        _jetAfterburner01 = Mathf.MoveToward(_jetAfterburner01, buster ? 1f : 0f, dt * 1.8f);
        bool vis = !IsDestroyed && Speed > 5f;
        float flicker = 1f + 0.06f * Mathf.Sin(Time.GetTicksMsec() * 0.048f);
        float alpha = Mathf.Lerp(0.10f, 0.92f, _jetAfterburner01);
        float len = Mathf.Lerp(0.45f, 3.6f, _jetAfterburner01) * flicker;
        float rad = Mathf.Lerp(0.20f, 0.35f, _jetAfterburner01);
        Color col = new Color(1.0f, 0.55f, 0.18f, alpha).Lerp(new Color(0.95f, 0.78f, 0.45f, alpha), _jetAfterburner01);
        foreach (var (plume, mat) in _jetPlumes)
        {
            if (plume == null || !IsInstanceValid(plume)) continue;
            plume.Visible = vis;
            if (!vis) continue;
            plume.Position = new Vector3(0f, 0f, len * 0.5f);
            plume.Scale = new Vector3(rad, len, rad);
            mat.AlbedoColor = col;
        }
    }

    protected void ClearMoveWaypoints()
    {
        MoveWaypoints.Clear();
        PatrolBox = null;
        PatrolCorners = null;
        _orbitingMove = false;
    }

    protected static float WrapAngleDeg(float deg) => WrapDeg(deg);

    protected float ComputeDesiredHeading(float dt)
    {
        if (HeadingOverrideDeg is float hdgOverride)
            return Mathf.PosMod(hdgOverride, 360f);

        Vector3 flatPos = GlobalPosition with { Y = 0f };

        if (AssignedTanker != null && IsInstanceValid(AssignedTanker) && AssignedTanker.IsAvailableForAar && AssignedTanker.TankerAircraft != null)
        {
            var ta = AssignedTanker.TankerAircraft;
            Vector3 tPos = ta.GlobalPosition with { Y = 0f };
            float dist = flatPos.DistanceTo(tPos);
            if (dist <= 220f)
            {
                Vector3 blend = ta.Forward * 240f + (tPos - flatPos);
                if (blend.LengthSquared() > 1f) return HeadingOf(blend);
                return ta.HeadingDeg;
            }
            Vector3 intercept = tPos + ta.Forward * Mathf.Min(dist * 0.25f, 350f);
            Vector3 toTanker = intercept - flatPos;
            if (toTanker.LengthSquared() > 1f) return HeadingOf(toTanker);
        }

        if (PendingFire != null)
        {
            Vector3 aimDir = DesiredFireDirection(PendingFire, flatPos);
            if (aimDir.LengthSquared() > 1e-4f)
                return HeadingOf(aimDir);
        }

        // Universal SAM-envelope avoidance for ALL friendly aircraft (overridable by _B CWC ALR button)
        if (!IsRtbBingo && PendingSonobuoyDrops.Count == 0)
        {
            var cwc = Weapons.Doctrine.WarfareCommanderState.ForSide(Side);
            if (!cwc.AcceptableRiskOverride)
            {
                bool isScar = cwc.ScarZone.HasValue && cwc.ScarAssignedAircraft.Contains(this);
                float scarMinStandoff = isScar
                    ? ComputeMinAirLaunchRangeM(GlobalPosition.Y, Speed, Launcher?.WeaponSettings) * 1.45f
                    : 0f;

                RadarTrack threatTrack = null;
                Vector3 threatPos = Vector3.Zero;
                float threatDangerR = 0f;
                float worstPenetration = 0f;

                foreach (var t in TrackFiles.Of(Side))
                {
                    if (t == null || !t.Live || t.Category != TrackCategory.Surface) continue;
                    var (tier, isFriendly, hostileAct, _) = cwc.ClassifyAirTrack(t);
                    if (isFriendly) continue;
                    bool isHostileThreat = tier == Weapons.Doctrine.PidTier.Hostile || hostileAct || cwc.CanAutoEngageSurfaceTrack(t);
                    if (!isHostileThreat) continue;

                    float dangerR = Mathf.Max(cwc.EstimateWarshipSamDangerRadiusM(t, GlobalPosition.Y), scarMinStandoff);
                    if (dangerR <= 100f) continue;

                    Vector3 est = TrackFiles.EstimateNow(t) with { Y = 0f };
                    float d = flatPos.DistanceTo(est);
                    if (d < dangerR)
                    {
                        float pen = dangerR - d;
                        if (pen > worstPenetration)
                        {
                            worstPenetration = pen;
                            threatTrack = t;
                            threatPos = est;
                            threatDangerR = dangerR;
                        }
                    }
                }

                if (threatTrack != null)
                {
                    // Notify owning warfare commander if avoiding the SAM envelope forces us out of our patrol sector / route
                    bool leavingPatrol = PatrolBox is Rect2 pb && !pb.HasPoint(new Vector2(flatPos.X, flatPos.Z));
                    if ((leavingPatrol || PatrolBox.HasValue || MoveWaypoints.Count > 0) && TrackFiles.Now - _lastSamWarnTime >= 45.0)
                    {
                        _lastSamWarnTime = TrackFiles.Now;
                        string ownerCmd = (isScar || SonobuoyCapacity > 0) ? $"{cwc.Callsign('Z')} (SCC)" : $"{cwc.Callsign('W')} (AMDC)";
                        SamAvoidanceDeviation?.Invoke(this, ownerCmd, threatTrack, threatDangerR / Weapons.Doctrine.WarfareCommanderState.NmToMeters);
                    }
                    Vector3 away = flatPos - threatPos;
                    if (away.LengthSquared() > 1f)
                        return HeadingOf(away);
                }
            }
        }

        // Fly straight over the next queued sonobuoy drop point (do not turn away early at 1200 m ArrivalRadius!)
        if (PendingSonobuoyDrops.Count > 0)
        {
            Vector3 wp = PendingSonobuoyDrops[0].SeaPos;
            Vector3 toWp = wp - flatPos;
            float distToWp = toWp.Length();
            float directHdg = HeadingOf(toWp);
            float turnRateRad = Mathf.DegToRad(Mathf.Max(Settings.TurnRate, 4f));
            float minTurnR = Mathf.Max(Speed / turnRateRad, 280f);

            // Reset outbound leg if the active drop target changed
            if (_buoyExtendingOutbound && _buoyExtendTarget.DistanceTo(wp) > 20f)
                _buoyExtendingOutbound = false;

            if (_buoyExtendingOutbound)
            {
                // Hold straight outbound until far enough out (> 2.25 * minTurnR) to turn back onto a clean straight-in pass
                if (distToWp >= minTurnR * 2.25f)
                    _buoyExtendingOutbound = false;
                else
                    return _buoyExtendHeadingDeg;
            }

            Vector3 fwd = Forward;
            Vector3 right = new(-fwd.Z, 0f, fwd.X);
            bool insideTurnCircle =
                wp.DistanceTo(flatPos + right * minTurnR) < minTurnR * 1.15f ||
                wp.DistanceTo(flatPos - right * minTurnR) < minTurnR * 1.15f;
            if (insideTurnCircle && Mathf.Abs(WrapDeg(directHdg - HeadingDeg)) > 15f)
            {
                Vector3 away = -toWp;
                float awayHdg = away.LengthSquared() > 1f ? HeadingOf(away) : HeadingDeg;
                // If already heading mostly away from the drop point, keep current heading to avoid wasted turning
                _buoyExtendHeadingDeg = Mathf.Abs(WrapDeg(awayHdg - HeadingDeg)) <= 65f ? HeadingDeg : awayHdg;
                _buoyExtendTarget = wp;
                _buoyExtendingOutbound = true;
                return _buoyExtendHeadingDeg;
            }
            return directHdg;
        }
        _buoyExtendingOutbound = false;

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
        float orbitRadius = Mathf.Max(DefaultOrbitRadius, 200f);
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

    private float _scarCheckTimer;
    private double _scarLastEngageTime = -100.0;

    /// <summary>
    /// Computes physics-derived minimum horizontal launch range (m) for an air-launched anti-ship missile
    /// given current aircraft altitude, speed, and the weapon's drop time / max dive angle / seeker lock margin.
    /// </summary>
    public static float ComputeMinAirLaunchRangeM(float altM, float speedMps, NsmSettings ws)
    {
        float spd = Mathf.Max(speedMps, 120f);
        float dropRun = spd * (ws?.AirDropTime ?? 0.9f);
        float diveRad = Mathf.DegToRad(Mathf.Clamp(ws?.AirDescentMaxDive ?? 18f, 6f, 45f));
        float descentHoriz = Mathf.Max(altM - 15f, 0f) / Mathf.Tan(diveRad);
        float seekerAndPullout = spd * ((ws?.LockConfirmTime ?? 0.4f) + 6.5f) + 2200f;
        return Mathf.Max(dropRun + descentHoriz + seekerAndPullout, 5800f);
    }

    private void StepScarAutoEngage(float dt)
    {
        if (PendingFire != null || Launcher == null || Launcher.ReadyCount <= 0 || IsOnGround || IsDestroyed || IsRtbBingo)
            return;
        _scarCheckTimer -= dt;
        if (_scarCheckTimer > 0f) return;
        _scarCheckTimer = 1.5f;

        var cwc = Weapons.Doctrine.WarfareCommanderState.ForSide(Side);
        if (cwc.ScarZone is not Rect2 || !cwc.ScarAssignedAircraft.Contains(this)) return;
        if (TrackFiles.Now - _scarLastEngageTime < 25.0) return;

        Vector3 flatPos = GlobalPosition with { Y = 0f };
        var ws = Launcher.WeaponSettings;
        float maxR = ws?.MaxRange ?? 125000f;
        float minR = ComputeMinAirLaunchRangeM(GlobalPosition.Y, Speed, ws);
        RadarTrack best = null;
        float bestDist = float.MaxValue;

        foreach (var t in TrackFiles.Of(Side))
        {
            if (!cwc.CanAutoEngageSurfaceTrack(t)) continue;
            Vector3 est = TrackFiles.EstimateNow(t) with { Y = 0f };
            if (!cwc.IsPointInScarZone(est)) continue;
            float d = flatPos.DistanceTo(est);
            if (d < minR || d > maxR || d >= bestDist) continue;
            bestDist = d;
            best = t;
        }

        if (best != null)
        {
            _scarLastEngageTime = TrackFiles.Now;
            int salvo = Mathf.Min(Weapons.Doctrine.WarfareCommanderState.RecommendedAsuwSalvoSize(best), Launcher.ReadyCount);
            PendingFire = new PendingAirFireMission
            {
                Track = best,
                LaunchMode = MissileLaunchMode.Rbl,
                RemainingRounds = salvo,
                ReleaseCooldown = 0f,
            };
        }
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

        // Check both altitude-derived minimum effective range and max range for RBL
        bool inRange = true;
        if (PendingFire.LaunchMode == MissileLaunchMode.Rbl && PendingFire.Track != null)
        {
            Vector3 est = TrackFiles.EstimateNow(PendingFire.Track) with { Y = 0f };
            var ws = Launcher.WeaponSettings;
            float maxR = ws?.MaxRange ?? 125000f;
            float minR = ComputeMinAirLaunchRangeM(GlobalPosition.Y, Speed, ws);
            float d = flatPos.DistanceTo(est);
            if (d < minR || d > maxR) inRange = false;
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

    private float _eoIrTimer;

    protected void StepRadar(float dt)
    {
        TrackFiles.Tick(dt);
        StepEoIrVision(dt);
        var radarSet = RadarSet;
        if (!RadarEnabled || radarSet == null) return;
        var rules = RadarRules.Load();
        if (!rules.Enabled) return;

        _radarTimer -= dt;
        if (_radarTimer > 0f) return;
        _radarTimer += Mathf.Max(radarSet.ScanPeriod, 0.5f);
        if (_radarTimer < 0f) _radarTimer = radarSet.ScanPeriod;
        var emcon = EmconController.Resolve(this);
        if (emcon != null && !emcon.AllowsRadar(radarSet)) return;
        RadarScans++;

        Vector3 at = GlobalPosition;
        float alt = Mathf.Max(at.Y, 20f);
        foreach (var e in RadarEcho.All.ToArray())
        {
            if (!e.Alive || e.Body == this || (e.Side >= 0 && e.Side == Side)) continue;
            if (e.Body is Aircraft groundAc && groundAc.IsOnGround) continue;
            if (emcon != null && emcon.SectorBlankHalfWidthDeg > 0f && emcon.IsBearingBlanked(EmconRules.BearingDeg(at, e.Body.GlobalPosition))) continue;
            var ret = RadarModel.Compute(rules, radarSet, at, alt, null, e);
            if (!ret.InCover) continue;
            if (RadarModel.Rng.Randf() >= rules.Chance(ret.Db)) continue;
            float err = RadarModel.MeasureError(radarSet, ret.Range, ret.Db);
            TrackFiles.Report(Side, e, ret, RadarModel.Measure(e.Body.GlobalPosition, err), err, radarSet.ShortName, null, this);
        }
    }

    private void StepEoIrVision(float dt)
    {
        _eoIrTimer -= dt;
        if (_eoIrTimer > 0f) return;
        _eoIrTimer = 1.5f;

        var vRules = Ships.Vision.VisionRules.Load();
        float obsH = Mathf.Max(GlobalPosition.Y, 30f);
        foreach (var s in Ships.Ship.All)
        {
            if (s == null || !IsInstanceValid(s) || s.Sunk || s.Side == Side) continue;
            if (Ships.Vision.Sight.IsDeepSubmerged(s)) continue;
            float targetH = Ships.Vision.ShipVision.For(s)?.Settings?.Height ?? 12f;
            var by = Ships.Vision.Sight.EvaluateOpticalOrIr(vRules, GlobalPosition, obsH, s.GlobalPosition, targetH, 22000f, 14000f, s);
            if (by == Ships.Vision.SightBy.None) continue;

            var tr = TrackFiles.Find(Side, s);
            if (tr == null && s.GetNodeOrNull<RadarEcho>("RadarEcho") is { } re)
            {
                float rng = new Vector2(s.GlobalPosition.X - GlobalPosition.X, s.GlobalPosition.Z - GlobalPosition.Z).Length();
                var ret = new RadarReturn { Db = 28f, Range = rng, CrossSection = 200f, Blocked = "" };
                TrackFiles.Report(Side, re, ret, s.GlobalPosition, 50f, by == Ships.Vision.SightBy.Infrared ? "EO/IR" : "VISUAL", null, this);
                tr = TrackFiles.Find(Side, s);
            }
            if (tr != null)
            {
                tr.VisuallySighted = true;
                tr.TrackQuality = Mathf.Max(tr.TrackQuality, 13);
                Weapons.Doctrine.PidLedger.SyncFromSensors(Side, tr);
            }
        }
    }

    /// <summary>
    /// Shoots down this aircraft in midair: triggers an explosion flash/smoke puff like a missile intercept,
    /// marks it lost on its home airbase, and puts it into a burning/tumbling dive until water or terrain impact.
    /// </summary>
    public void ShootDown(Vector3? hitPos = null)
    {
        if (IsDestroyed) return;
        IsDestroyed = true;
        IsFalling = true;
        RadarEnabled = false;
        AirfieldOps?.ReleaseRunwayLock();

        Vector3 at = hitPos ?? GlobalPosition;
        if (HomeAirbase != null && IsInstanceValid(HomeAirbase))
        {
            var entry = HomeAirbase.Roster.Find(e => e.LiveAircraft == this || (!string.IsNullOrEmpty(AirbaseEntryId) && e.Id == AirbaseEntryId));
            if (entry != null) HomeAirbase.MarkLost(entry);
        }

        if (_engineSfx != null && IsInstanceValid(_engineSfx))
        {
            Sfx.FadeOut(_engineSfx, 0.25f);
            _engineSfx = null;
        }

        _fallVel = Forward * Mathf.Max(Speed * 0.65f, 35f) + Vector3.Down * 12f;
        _fallSpinDegPerSec = new Vector3(-28f, 18f, 95f);

        Node world = World ?? GetParent();
        if (world != null && IsInstanceValid(world))
        {
            Sfx.Play(world, Sfx.Detonation, at);
            if (DisplayServer.GetName() != "headless")
            {
                // Midair fireball + smoke burst (readable from RTS altitude)
                Weapons.Fx.Fx.Burst(world, new Weapons.Fx.Fx.Spec
                {
                    Amount = 22, LifeMin = 0.55f, LifeMax = 1.25f, EmitBox = new Vector3(3.5f, 2.5f, 3.5f),
                    Spread = 180f, SpeedMin = 12f, SpeedMax = 48f, Tau = 0.45f,
                    SizeStart = 12f, SizeEnd = 36f, GrowthPow = 1.5f, FadeIn = 0.02f, FadeOut = 0.55f,
                    Draw = Weapons.Fx.Fx.Draw.Fireball, Heat = 15f, HeatBias = 0.28f, VisibleRadius = 14000f, MinAngle = 0.004f,
                }, at, default, "AircraftShootdownFireball");
                Weapons.Fx.Fx.Light(world, at, new Color(1f, 0.78f, 0.42f), 160f, 22f, 0.1f, 0.45f);

                Weapons.Fx.Fx.Burst(world, new Weapons.Fx.Fx.Spec
                {
                    Amount = 34, LifeMin = 10f, LifeMax = 18f, EmitBox = new Vector3(4f, 3f, 4f),
                    Spread = 180f, SpeedMin = 6f, SpeedMax = 24f, Tau = 1.3f,
                    Wind = Weapons.Fx.Fx.WindVelocity(0.8f), RiseStart = 2.5f, RiseEnd = 0.8f, Swirl = 1.2f,
                    SizeStart = 10f, SizeEnd = 38f, SizeRand = 0.35f, GrowthPow = 2.0f,
                    FadeIn = 0.1f, FadeOut = 0.55f, Opacity = 0.90f,
                    ColorStart = new Color(0.12f, 0.11f, 0.10f), ColorEnd = new Color(0.32f, 0.31f, 0.30f),
                    Emission = 4.0f, EmissionDecay = 0.4f, EmissionColor = new Color(1f, 0.45f, 0.12f),
                    VisibleRadius = 14000f, MinAngle = 0.004f,
                }, at, default, "AircraftShootdownSmoke");
            }
        }
    }

    private void StepShotDownFall(float dt)
    {
        if (_impacted) return;
        _fallVel += Vector3.Down * 18.5f * dt; // Gravity + drag dive
        _fallVel *= 1f - 0.12f * dt;
        GlobalPosition += _fallVel * dt;
        PitchDeg = Mathf.Clamp(PitchDeg + _fallSpinDegPerSec.X * dt, -85f, 85f);
        HeadingDeg = Mathf.PosMod(HeadingDeg + _fallSpinDegPerSec.Y * dt, 360f);
        BankDeg = Mathf.PosMod(BankDeg + _fallSpinDegPerSec.Z * dt, 360f);
        ApplyTransform();

        Node world = World ?? GetParent();
        _fallSmokeTimer -= dt;
        if (_fallSmokeTimer <= 0f && world != null && IsInstanceValid(world) && DisplayServer.GetName() != "headless")
        {
            _fallSmokeTimer = 0.12f;
            Weapons.Fx.Fx.Burst(world, new Weapons.Fx.Fx.Spec
            {
                Amount = 4, LifeMin = 3.5f, LifeMax = 6.5f, EmitBox = new Vector3(1.5f, 1.5f, 1.5f),
                Spread = 45f, SpeedMin = 2f, SpeedMax = 7f, Tau = 0.9f,
                Wind = Weapons.Fx.Fx.WindVelocity(0.7f), SizeStart = 4.5f, SizeEnd = 16f, Opacity = 0.85f,
                ColorStart = new Color(0.12f, 0.11f, 0.10f), ColorEnd = new Color(0.30f, 0.30f, 0.30f),
                Emission = 2.8f, EmissionDecay = 0.6f, EmissionColor = new Color(1f, 0.42f, 0.10f),
                VisibleRadius = 12000f, MinAngle = 0.003f,
            }, GlobalPosition, default, "AircraftFallSmoke");
        }

        float groundY = World?.GetTree()?.CurrentScene != null
            ? NavalWargame.World.TerrainWorld.SampleGroundHeight(new Vector2(GlobalPosition.X, GlobalPosition.Z))
            : -10f;
        float impactY = Mathf.Max(0.2f, groundY);
        if (GlobalPosition.Y <= impactY)
        {
            _impacted = true;
            IsFalling = false;
            Vector3 hitPt = GlobalPosition with { Y = impactY };
            bool hitWater = groundY <= 0.15f;
            if (world != null && IsInstanceValid(world))
            {
                if (hitWater)
                {
                    Sfx.Play(world, Sfx.Detonation, hitPt);
                    if (DisplayServer.GetName() != "headless")
                    {
                        // Tall white water splash plume + foam spray ring on sea impact!
                        Weapons.Fx.Fx.Burst(world, new Weapons.Fx.Fx.Spec
                        {
                            Amount = 36, LifeMin = 1.6f, LifeMax = 3.2f, EmitBox = new Vector3(4.5f, 0.8f, 4.5f),
                            Spread = 28f, SpeedMin = 18f, SpeedMax = 52f, Tau = 1.1f, Gravity = new Vector3(0, -18f, 0),
                            SizeStart = 5.5f, SizeEnd = 18f, FadeIn = 0.04f, FadeOut = 0.55f, Opacity = 0.88f,
                            ColorStart = new Color(0.95f, 0.97f, 1.0f), ColorEnd = new Color(0.78f, 0.85f, 0.90f),
                            VisibleRadius = 12000f, MinAngle = 0.003f,
                        }, hitPt, Basis.Identity, "AircraftWaterSplashPlume");
                        Weapons.Fx.Fx.Burst(world, new Weapons.Fx.Fx.Spec
                        {
                            Amount = 24, LifeMin = 2.5f, LifeMax = 5.0f, EmitBox = new Vector3(8f, 0.4f, 8f),
                            Spread = 160f, SpeedMin = 6f, SpeedMax = 18f, Tau = 1.4f,
                            SizeStart = 7f, SizeEnd = 24f, FadeIn = 0.08f, FadeOut = 0.65f, Opacity = 0.65f,
                            ColorStart = new Color(0.90f, 0.94f, 0.98f), ColorEnd = new Color(0.70f, 0.80f, 0.86f),
                            VisibleRadius = 12000f, MinAngle = 0.003f,
                        }, hitPt, Basis.Identity, "AircraftWaterSplashRing");
                    }
                }
                else
                {
                    Sfx.Play(world, Sfx.Detonation, hitPt);
                    if (DisplayServer.GetName() != "headless")
                    {
                        Weapons.Fx.Fx.Burst(world, new Weapons.Fx.Fx.Spec
                        {
                            Amount = 24, LifeMin = 0.8f, LifeMax = 1.8f, EmitBox = new Vector3(4f, 2f, 4f),
                            Spread = 140f, SpeedMin = 10f, SpeedMax = 38f, Tau = 0.7f,
                            SizeStart = 12f, SizeEnd = 34f, Draw = Weapons.Fx.Fx.Draw.Fireball,
                            Heat = 12f, HeatBias = 0.25f, VisibleRadius = 12000f, MinAngle = 0.004f,
                        }, hitPt, Basis.Identity, "AircraftGroundCrash");
                    }
                }
            }
            QueueFree();
        }
    }

    internal void SetAirfieldKinematics(Vector3 pos, float headingDeg, float speed, float pitchDeg, float bankDeg)
    {
        GlobalPosition = pos;
        HeadingDeg = Mathf.PosMod(headingDeg, 360f);
        Speed = Mathf.Max(0f, speed);
        PitchDeg = pitchDeg;
        BankDeg = bankDeg;
        ApplyTransform();
    }

    internal float ComputeMissionDesiredHeading(float dt) => ComputeDesiredHeading(dt);

    private void UpdateAirfieldAudio()
    {
        if (_engineSfx == null || !IsInstanceValid(_engineSfx) || AirfieldOps == null) return;
        if (AirfieldOps.IsStowedOrParked)
        {
            _engineSfx.VolumeDb = -60f;
            _engineSfx.PitchScale = 0.6f;
        }
        else if (AirfieldOps.IsOnGround)
        {
            float spool = Mathf.Clamp(AirfieldOps.Spool01, 0f, 1f);
            _engineSfx.VolumeDb = Mathf.Lerp(-24f, -2f, spool);
            _engineSfx.PitchScale = Mathf.Lerp(0.68f, 1.18f, spool);
        }
        else
        {
            _engineSfx.VolumeDb = -4f;
            _engineSfx.PitchScale = 1.0f;
        }
    }

    protected void ApplyTransform()
    {
        // Heading 0 = -Z, clockwise toward +X; Pitch > 0 lifts nose up; Bank > 0 rolls right wing down
        var yaw = new Basis(Vector3.Up, Mathf.DegToRad(-HeadingDeg));
        var pitch = new Basis(Vector3.Right, Mathf.DegToRad(PitchDeg));
        var roll = new Basis(Vector3.Forward, Mathf.DegToRad(-BankDeg));
        GlobalBasis = yaw * pitch * roll;
    }

    public static Vector3 DirFromHeading(float deg)
    {
        float r = Mathf.DegToRad(deg);
        return new Vector3(Mathf.Sin(r), 0f, -Mathf.Cos(r));
    }

    public static float HeadingOf(Vector3 dir) => Mathf.PosMod(Mathf.RadToDeg(Mathf.Atan2(dir.X, -dir.Z)), 360f);

    private static float WrapDeg(float deg) => Mathf.PosMod(deg + 180f, 360f) - 180f;
}
