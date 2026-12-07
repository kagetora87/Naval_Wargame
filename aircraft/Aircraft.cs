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
    public float PitchDeg { get; protected set; }
    public float BankDeg { get; protected set; }
    public Vector3 Forward => DirFromHeading(HeadingDeg);

    /// <summary>Physical airfield ground/takeoff/landing controller when operating from a land airfield with <see cref="Airbase.AirfieldGeometry"/>.</summary>
    public Airbase.AirfieldFlightOps AirfieldOps { get; internal set; }
    /// <summary>True when starting parked on a land airfield so _Ready does not snap altitude to cruise.</summary>
    public bool SpawnOnGround { get; set; }
    public bool IsOnGround => AirfieldOps != null && AirfieldOps.IsOnGround;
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
            if (AirfieldOps != null && !string.IsNullOrEmpty(AirfieldOps.PhaseStatusLabel))
                return AirfieldOps.PhaseStatusLabel;
            if (AssignedTanker != null && IsInstanceValid(AssignedTanker)) return "AAR REFUELING";
            if (IsRtbBingo) return "RTB (BINGO FUEL)";
            if (PendingFire != null)
                return _inFireWindow ? $"DROPPING HARPOON ({PendingFire.RemainingRounds} LEFT)" : "ALIGNING FIRE ANGLE";
            if (PatrolBox.HasValue) return "SURFACE PATROL";
            if (MoveWaypoints.Count > 1) return $"TRANSITING ({MoveWaypoints.Count} WPs)";
            if (MoveWaypoints.Count == 1) return _orbitingMove ? "ORBITING WAYPOINT" : "TRANSITING";
            return "ORBITING";
        }
    }

    private float _radarTimer = 0.5f;
    protected bool _orbitingMove;
    private bool _inFireWindow;
    protected Vector3 _orbitCenter;
    protected Vector3 _spawnOrigin;
    protected float _orbitAngle;
    private bool _echoSideSet;
    private AudioStreamPlayer3D _engineSfx;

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

            Speed = Mathf.MoveToward(Speed, targetSpeed, s.SpeedChangeRate * dt);
            Vector3 fwd = Forward;
            Vector3 pos = GlobalPosition + fwd * (Speed * dt);
            pos.Y = Mathf.MoveToward(pos.Y, targetAlt, s.ClimbRate * dt);
            GlobalPosition = pos;
            ApplyTransform();
        }

        // 4. Execute pending fire mission release when aligned
        StepPendingFire(dt);

        // 5. AN/APY-10 airborne maritime surveillance radar scan
        StepRadar(dt);
    }

    protected virtual bool LoadModelInHeadless => false;
    protected virtual bool HasP8Launcher => true;
    protected virtual float DefaultFarModelDistance => Settings.FarModelDistance;
    protected virtual bool DefaultRadarOnAtStart => Settings.RadarOnAtStart;

    protected virtual string ResolveModelPath() => !string.IsNullOrEmpty(ModelPathOverride)
        ? ModelPathOverride
        : (!string.IsNullOrEmpty(Loadout?.ModelPath) ? Loadout.ModelPath : Settings.ModelPath);

    protected virtual bool StepCustomFlightKinematics(float dt) => false;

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

        // Fly straight over the next queued sonobuoy drop point (do not turn away early at 1200 m ArrivalRadius!)
        if (PendingSonobuoyDrops.Count > 0)
        {
            Vector3 wp = PendingSonobuoyDrops[0].SeaPos;
            Vector3 toWp = wp - flatPos;
            float directHdg = HeadingOf(toWp);
            // If the drop point lies inside our minimum turning circle, extend straight first so we don't orbit it forever!
            float turnRateRad = Mathf.DegToRad(Mathf.Max(Settings.TurnRate, 4f));
            float minTurnR = Mathf.Max(Speed / turnRateRad, 350f);
            Vector3 fwd = Forward;
            Vector3 right = new(-fwd.Z, 0f, fwd.X);
            bool insideTurnCircle =
                wp.DistanceTo(flatPos + right * minTurnR) < minTurnR * 0.98f ||
                wp.DistanceTo(flatPos - right * minTurnR) < minTurnR * 0.98f;
            if (insideTurnCircle && Mathf.Abs(WrapDeg(directHdg - HeadingDeg)) > 12f)
                return HeadingDeg;
            return directHdg;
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
