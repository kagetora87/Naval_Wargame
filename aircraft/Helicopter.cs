using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using NavalWargame.Crew;
using NavalWargame.Sensors.Emcon;
using NavalWargame.Sensors.Radar;
using NavalWargame.Sensors.Sonar;
using NavalWargame.Ships;
using NavalWargame.Ships.Vision;
using NavalWargame.Weapons;
using NavalWargame.Weapons.Damage;
using NavalWargame.Weapons.Mg;

namespace NavalWargame.Aircraft;

/// <summary>Lifecycle state of an embarked naval helicopter (MH-60R Seahawk).</summary>
public enum HeloState
{
    InHangar,
    RollingOut,
    Unfolding,
    SpinningUp,
    OnDeckReady,
    Launching,
    Airborne,
    Recovering,
    OnDeckHot,
    ShuttingDown,
    Folding,
    Stowing,
    Crashed,
}

/// <summary>
/// Embarked Sikorsky MH-60R Seahawk helicopter operating from LCS-2 and DDG-51 flight decks:
///   - Hangar rollout -> deck crew unfolds tail &amp; blades -> rotor spin-up -> sits hot on deck until Launch
///   - Hover at end of movement waypoints, Combat Patrol Box, speed &amp; altitude control, fuel burn, passengers
///   - True/Relative wind recovery envelope (±20° off bow): struggles or risks deck crash outside envelope
///   - Sits hot on deck after landing until Shutdown -> rotor coast-down -> crew folds -> stows in hangar
///   - Sensors: AN/APS-153(V) maritime radar (Link 16), AN/AAS-44C FLIR turret, AN/AQS-22 dipping sonar
///   - Weapons: Detachable AGM-114R Hellfire (real light_missile.gltf), detachable Mk 54 torpedo,
///     and crew-manned M240D door machine gun (real mg.gltf + CrewFigure gunner)
/// </summary>
public partial class Helicopter : Node3D
{
    public static readonly List<Helicopter> All = new();

    public Ship HostShip;
    public Node World;
    public int Side;
    public string Callsign = "MH-60R Seahawk";
    public string SettingsPath = Mh60rSettings.DefaultPath;
    /// <summary>0 = port hangar bay, 1 = starboard hangar bay.</summary>
    public int HangarBay = 0;

    public Mh60rSettings Settings => _settings ??= Mh60rSettings.Load(SettingsPath);
    private Mh60rSettings _settings;

    public HeloState State { get; private set; } = HeloState.InHangar;
    public float HeadingDeg { get; private set; }
    public float Speed { get; private set; }
    public float OrderedSpeedKnots { get; set; }
    public float OrderedAltitude { get; set; }
    public float FuelLbs { get; private set; }
    public float FuelFraction => Mathf.Clamp(FuelLbs / Mathf.Max(Settings.FuelCapacityLbs, 1f), 0f, 1f);
    public void SetFuelFraction(float share) => FuelLbs = Mathf.Clamp(share, 0f, 1f) * Settings.FuelCapacityLbs;
    public int Passengers { get; set; }
    public float RotorRpm01 { get; private set; }
    public float Fold01 { get; private set; } = 1f; // 1 = folded for hangar, 0 = unfolded for flight
    public bool Crashed => State == HeloState.Crashed;
    public bool IsAirborne => State is HeloState.Launching or HeloState.Airborne or HeloState.Recovering;
    public bool IsOnDeck => State is HeloState.InHangar or HeloState.RollingOut or HeloState.Unfolding or HeloState.SpinningUp
        or HeloState.OnDeckReady or HeloState.OnDeckHot or HeloState.ShuttingDown or HeloState.Folding or HeloState.Stowing;

    // Sensors & Link 16
    public bool RadarEnabled = true;
    public bool FlirEnabled = true;
    public bool DippingSonarDeployed { get; private set; }
    public bool? Link16Equipped;
    public bool Link16Enabled = true;
    public int RadarScans { get; private set; }
    public bool RecoveryWindDanger { get; private set; }
    public string LastAlert { get; private set; } = "";

    // Movement waypoints (hover at end) & patrol box
    public readonly List<Vector3> MoveWaypoints = new();
    public Vector3? MoveTarget => MoveWaypoints.Count > 0 ? MoveWaypoints[0] : null;
    public Rect2? PatrolBox { get; private set; }
    public Vector3[] PatrolCorners { get; private set; }
    public int PatrolIndex { get; private set; }

    // Ordnance
    public int HellfireReady => _hellfirePylons.Count(p => !p.Fired);
    public int HellfireMax => _hellfirePylons.Count;
    public int Mk54Ready => _mk54Pylon != null && !_mk54Pylon.Fired ? 1 : 0;
    public int DoorGunRounds { get; private set; } = 600;
    public bool DoorGunAutoEngage = true;
    /// <summary>Remaining sonobuoys in the MH-60R pneumatic launcher (25-buoy loadout).</summary>
    public int SonobuoyCapacity { get; set; } = 25;
    public int SonobuoysRemaining { get; private set; } = 25;
    /// <summary>Queued sonobuoy drop points the MH-60R will fly over and eject in sequence.</summary>
    public readonly List<(Vector3 SeaPos, SonobuoyType Type, bool Deep)> PendingSonobuoyDrops = new();
    /// <summary>Target track for an active Mk 54 maneuver-and-drop attack run.</summary>
    public RadarTrack PendingMk54Track { get; private set; }

    public Vector3 Forward => new(Mathf.Sin(Mathf.DegToRad(HeadingDeg)), 0f, -Mathf.Cos(Mathf.DegToRad(HeadingDeg)));

    public string MissionStatus => State switch
    {
        HeloState.InHangar => "STOWED IN HANGAR",
        HeloState.RollingOut => "ROLLING OUT TO SPOT",
        HeloState.Unfolding => "CREW UNFOLDING BLADES",
        HeloState.SpinningUp => $"ROTORS SPINNING UP ({RotorRpm01 * 100f:0}%)",
        HeloState.OnDeckReady => "READY ON DECK (ROTORS HOT)",
        HeloState.Launching => "LAUNCHING",
        HeloState.Recovering => RecoveryWindDanger ? "RECOVERING · WIND DANGER!" : "RECOVERING TO DECK",
        HeloState.OnDeckHot => "ON DECK · ROTORS SPINNING",
        HeloState.ShuttingDown => $"SHUTTING DOWN ({RotorRpm01 * 100f:0}%)",
        HeloState.Folding => "CREW FOLDING FOR HANGAR",
        HeloState.Stowing => "STOWING INTO HANGAR",
        HeloState.Crashed => "CRASHED ON FLIGHT DECK",
        _ => PendingMk54Track != null ? $"MK 54 ATTACK RUN ({PendingMk54Track.Name})"
            : DippingSonarDeployed ? "HOVER · DIPPING SONAR"
            : PatrolBox.HasValue ? "SURFACE PATROL"
            : MoveWaypoints.Count > 1 ? $"TRANSITING ({MoveWaypoints.Count} WPs)"
            : MoveWaypoints.Count == 1 ? "TRANSITING"
            : Speed < 3f ? "HOVERING"
            : "AIRBORNE",
    };

    public string FuelReadout
    {
        get
        {
            float burn = Speed < 5f ? Settings.FuelBurnHoverLbsPerHr : Settings.FuelBurnCruiseLbsPerHr;
            float hrs = FuelLbs / Mathf.Max(burn, 1f);
            int mins = Mathf.RoundToInt(hrs * 60f);
            return $"{FuelFraction * 100f:0}% ({FuelLbs:0} lb · {mins / 60}h {mins % 60:00}m)";
        }
    }

    // Internal scene nodes
    private Node3D _model, _mainRotor, _tailFold, _tailRotor, _stabilatorFold, _flirTurret, _doorGunMount;
    private readonly Node3D[] _blades = new Node3D[4];
    private readonly float[] _unfoldedBladeYaw = new float[4];
    private readonly float[] _foldedBladeYaw = { Mathf.DegToRad(-82f), Mathf.DegToRad(-86f), Mathf.DegToRad(-89f), Mathf.DegToRad(-85f) };
    private MeshInstance3D _sonarCable;

    private sealed class PylonSlot
    {
        public Node3D Mount;
        public Node3D Visual;
        public bool Fired;
    }
    private readonly List<PylonSlot> _hellfirePylons = new();
    private PylonSlot _mk54Pylon;

    // Door gun & gunner
    private Node3D _mgModel, _mgTrain, _mgElev, _mgMuzzle;
    private CrewFigure _doorGunner;
    private MgTracers _mgTracers;
    private float _mgCooldown, _mgSfxCooldown;
    private AudioStreamPlayer3D _rotorAudio;
    private readonly List<(Vector3 pos, Vector3 prev, Vector3 vel, float t, Ship target)> _mgRounds = new();
    private readonly Dictionary<ulong, int> _mgHolesPerShip = new();

    // Deck handling crew (little people who walk out & mill around during unfold/fold)
    private readonly List<CrewFigure> _deckCrew = new();
    private float _crewMillTimer;

    // Host deck geometry in ship-model local space (never reparents Helicopter — avoids SceneTree mutation crashes!)
    private Vector3 _hangarLocal, _spotLocal, _deckLocalPos;
    private string _doorName;
    private float _stateTimer, _scanTimer, _dipSonarTimer, _turbulencePhase, _touchdownBounceTimer;
    private SonarSettings _dipSonarSet;
    private bool _recoveryCrashRolled, _willCrashOnTouchdown;
    private Vector3 _vel;
    private readonly RandomNumberGenerator _rng = new();

    public override void _EnterTree() { if (!All.Contains(this)) All.Add(this); EmitterRegistry.Invalidate(); }
    public override void _ExitTree()
    {
        All.Remove(this);
        EmitterRegistry.Invalidate();
        DismissDeckCrew();
    }

    public override void _Ready()
    {
        _rng.Randomize();
        var s = Settings;
        FuelLbs = s.FuelCapacityLbs;
        SonobuoysRemaining = SonobuoyCapacity;
        OrderedSpeedKnots = s.CruiseSpeedKnots;
        OrderedAltitude = s.DefaultAltitude;
        ResolveHostDeckGeometry();
        BuildModel();
        BuildOrdnance();
        BuildDoorGun();
        BuildSonarCable();
        BuildRotorAudio();

        // Start stowed & folded inside host ship's hangar bay
        State = HeloState.InHangar;
        Fold01 = 1f;
        RotorRpm01 = 0f;
        ApplyArticulation(0f);
        AttachToHostDeck(_hangarLocal);
    }

    private void ResolveHostDeckGeometry()
    {
        string mp = HostShip?.ModelPath ?? "";
        if (mp.Contains("ddg51", StringComparison.OrdinalIgnoreCase))
        {
            float bx = HangarBay == 0 ? -6.6f : 6.6f;
            _hangarLocal = new Vector3(bx, 3.70f, 45.5f);
            _spotLocal = new Vector3(0f, 3.70f, 63.0f);
            _doorName = HangarBay == 0 ? "Hangar_Door_P" : "Hangar_Door_S";
        }
        else if (mp.Contains("/lha/", StringComparison.OrdinalIgnoreCase))
        {
            // LHA (America class): no elevator/hangar logic yet, so the helo parks folded on flight deck spot 6
            // (Blender -7.5, -10, deck Z 20) and lifts off from there. The model's Spot_*, Park_*, Lane_* and
            // Elevator_*_Attach empties are the hooks for real deck handling later.
            _hangarLocal = new Vector3(-7.5f, 20.0f, 10.0f);
            _spotLocal = _hangarLocal;
            _doorName = "";
        }
        else if (mp.Contains("renhai", StringComparison.OrdinalIgnoreCase))
        {
            // Type 055 Renhai: dual side-by-side hangars at X = +-4.4, Y = 4.80, Z = 54.0 -> center flight deck Spot_1 at (0, 4.80, 78.0)
            float bx = HangarBay == 0 ? -4.4f : 4.4f;
            _hangarLocal = new Vector3(bx, 4.80f, 54.0f);
            _spotLocal = new Vector3(0f, 4.80f, 78.0f);
            _doorName = HangarBay == 0 ? "HangarDoor_P" : "HangarDoor_S";
        }
        else if (mp.Contains("type054b", StringComparison.OrdinalIgnoreCase))
        {
            // Type 054B: one centreline hangar (floor Z 5.16, Y -47..-31) and the flight deck circle at Y -61
            _hangarLocal = new Vector3(0f, 5.16f, 40.0f);
            _spotLocal = new Vector3(0f, 5.11f, 61.0f);
            _doorName = "Hangar";
        }
        else if (mp.Contains("renhai", StringComparison.OrdinalIgnoreCase))
        {
            // Type 055 Renhai: two hangars side by side (floor Z 4.8, Blender X -/+4.4, Y -54) with roll-up doors,
            // flight deck circle at Y -78
            float hx = HangarBay == 0 ? -4.4f : 4.4f;
            _hangarLocal = new Vector3(hx, 4.9f, 54.0f);
            _spotLocal = new Vector3(0f, 4.9f, 78.0f);
            _doorName = HangarBay == 0 ? "HangarDoor_P" : "HangarDoor_S";
        }
        else if (mp.Contains("/luyang3/", StringComparison.OrdinalIgnoreCase))
        {
            // Type 052D Luyang III: one centreline hangar (floor Z 5.5, Blender Y -55.5 .. -39.5) behind a roll-up door,
            // flight deck circle at Y -68.3
            _hangarLocal = new Vector3(0f, 5.6f, 47.5f);
            _spotLocal = new Vector3(0f, 5.6f, 68.3f);
            _doorName = "HangarDoor";
        }
        else if (mp.Contains("/zumwalt/", StringComparison.OrdinalIgnoreCase))
        {
            // DDG-1000 Zumwalt: one centreline hangar (floor Z 7.5, Blender Y -46 .. -29) behind a roll-up door,
            // landing circle at Y -62
            _hangarLocal = new Vector3(0f, 7.55f, 37.5f);
            _spotLocal = new Vector3(0f, 7.55f, 62.0f);
            _doorName = "Hangar";
        }
        else if (mp.Contains("/taoe/", StringComparison.OrdinalIgnoreCase))
        {
            // T-AOE-6 Supply: two hangar bays (floor Z 11.5, Blender X -/+4.7, Y -85 .. -66) behind roll-up doors
            // (groups Hangar_P / Hangar_S), landing circle Spot_1 at Y -100
            float hx = HangarBay == 0 ? -4.7f : 4.7f;
            _hangarLocal = new Vector3(hx, 11.55f, 76.5f);
            _spotLocal = new Vector3(0f, 11.55f, 100.0f);
            _doorName = HangarBay == 0 ? "Hangar_P" : "Hangar_S";
        }
        else if (mp.Contains("/yuzhao/", StringComparison.OrdinalIgnoreCase))
        {
            // Type 071 Yuzhao: one wide hangar on the 10.2 m flight deck with two roll-up doors (port/starboard
            // halves, Blender X -/+3.3, forward spots at Y -24); bay 0 lifts off from spot 1 (X -4.0, Y -53.7),
            // bay 1 from spot 2 (X 4.0, Y -89.0)
            float hx = HangarBay == 0 ? -3.3f : 3.3f;
            _hangarLocal = new Vector3(hx, 10.3f, 24.0f);
            _spotLocal = HangarBay == 0 ? new Vector3(-4.0f, 10.3f, 53.7f) : new Vector3(4.0f, 10.3f, 89.0f);
            _doorName = HangarBay == 0 ? "HangarDoor_P" : "HangarDoor_S";
        }
        else // LCS-2 Independence default
        {
            float bx = HangarBay == 0 ? -5.0f : 2.5f;
            _hangarLocal = new Vector3(bx, 9.02f, 22.0f);
            _spotLocal = new Vector3(0f, 9.02f, 44.5f);
            _doorName = HangarBay == 0 ? "Hangar_Door_P" : "Hangar_Door_S";
        }
    }

    private Node3D HostModelNode => (Node3D)HostShip?.Rig?.Model ?? HostShip;

    private void AttachToHostDeck(Vector3 localPos)
    {
        _deckLocalPos = localPos;
        SyncTransformToHostDeck();
        Speed = 0f;
        _vel = Vector3.Zero;
    }

    /// <summary>When true, an external flight-deck controller (e.g. LHA-6) drives deck parking, taxi, warm-up, and elevator stowage.</summary>
    public bool ExternalDeckControlled;
    private Vector3 _lastExternalPos;
    private bool _hasExternalPos;
    /// <summary>Hook for damaged aircraft repair routing into LHA-6 hangar bay.</summary>
    public bool IsDamaged;

    /// <summary>Places this MH-60R flush on an external ship flight deck or elevator with exact local pose, fold, and RPM.</summary>
    public void SetExternalDeckPose(Vector3 modelLocalPos, float yawLocalRad, float fold01, float rotorRpm01)
    {
        ExternalDeckControlled = true;
        State = HeloState.InHangar;
        _deckLocalPos = modelLocalPos;
        Fold01 = Mathf.Clamp(fold01, 0f, 1f);
        RotorRpm01 = Mathf.Clamp(rotorRpm01, 0f, 1f);
        _vel = Vector3.Zero;
        var host = HostModelNode;
        if (host != null && IsInstanceValid(host) && host.IsInsideTree())
        {
            GlobalTransform = host.GlobalTransform * new Transform3D(new Basis(Vector3.Up, yawLocalRad), _deckLocalPos);
            HeadingDeg = HostShip != null && IsInstanceValid(HostShip)
                ? Mathf.PosMod(HostShip.CurrentHeadingDeg - Mathf.RadToDeg(yawLocalRad), 360f)
                : HeadingDeg;
        }
        ApplyArticulation(0f);
    }

    /// <summary>Releases this MH-60R from external deck control into liftoff and an immediate departure orbit around the host ship.</summary>
    public void ReleaseFromExternalDeckLaunch()
    {
        ExternalDeckControlled = false;
        Fold01 = 0f;
        RotorRpm01 = 1f;
        DetachToWorld();
        State = HeloState.Airborne;
        OrderedAltitude = Mathf.Max(OrderedAltitude, 140f);
        OrderedSpeedKnots = Mathf.Max(OrderedSpeedKnots, Settings.CruiseSpeedKnots);
        GlobalPosition += Vector3.Up * 3.5f;
        Speed = 10f;
        // Depart cleanly off the port bow and enter a ship-escort patrol orbit so the helo never hovers over the spot
        Vector3 anchor = HostShip != null && IsInstanceValid(HostShip) ? HostShip.GlobalPosition with { Y = 0f } : GlobalPosition with { Y = 0f };
        Vector3 fwd = Forward with { Y = 0f };
        if (fwd.LengthSquared() < 0.01f) fwd = Vector3.Forward;
        Vector3 port = new(-fwd.Z, 0f, fwd.X);
        MoveWaypoints.Clear();
        MoveWaypoints.Add(anchor + fwd * 650f + port * 500f);
        float r = 1600f;
        PatrolCorners = new[]
        {
            anchor + new Vector3(-r, 0f, -r),
            anchor + new Vector3( r, 0f, -r),
            anchor + new Vector3( r, 0f,  r),
            anchor + new Vector3(-r, 0f,  r),
        };
        PatrolIndex = 0;
        ApplyArticulation(0f);
    }

    private void SyncTransformToHostDeck()
    {
        var host = HostModelNode;
        if (host == null || !IsInstanceValid(host) || !host.IsInsideTree()) return;
        GlobalTransform = host.GlobalTransform * new Transform3D(Basis.Identity, _deckLocalPos);
        HeadingDeg = HostShip != null && IsInstanceValid(HostShip) ? HostShip.CurrentHeadingDeg : HeadingDeg;
    }

    private void DetachToWorld()
    {
        // Helicopter is already a permanent child of World — just keep its current GlobalTransform & level pitch/roll!
        Vector3 pos = GlobalPosition;
        HeadingDeg = HostShip != null && IsInstanceValid(HostShip) ? HostShip.CurrentHeadingDeg : HeadingDeg;
        GlobalPosition = pos;
        Rotation = new Vector3(0f, -Mathf.DegToRad(HeadingDeg), 0f);
    }

    private void BuildModel()
    {
        string path = Settings.ModelPath;
        if (!string.IsNullOrEmpty(path) && ResourceLoader.Exists(path) && GD.Load<PackedScene>(path) is PackedScene ps)
        {
            _model = ps.Instantiate<Node3D>();
            AddChild(_model);
            NavalWargame.Ships.ModelRig.SetupAircraftMaterials(_model);
            _mainRotor = _model.FindChild("MainRotor", true, false) as Node3D;
            _tailFold = _model.FindChild("TailFold", true, false) as Node3D;
            _tailRotor = _model.FindChild("TailRotor", true, false) as Node3D;
            _stabilatorFold = _model.FindChild("StabilatorFold", true, false) as Node3D;
            _flirTurret = _model.FindChild("FlirTurret", true, false) as Node3D;
            _doorGunMount = _model.FindChild("DoorGun_Mount", true, false) as Node3D;
            for (int i = 0; i < 4; i++)
            {
                _blades[i] = _model.FindChild($"Blade_{i + 1}", true, false) as Node3D;
                _unfoldedBladeYaw[i] = _blades[i] != null ? _blades[i].Rotation.Y : (i * Mathf.Pi * 0.5f + Mathf.Pi * 0.25f);
            }
        }
        else
        {
            _model = new Node3D { Name = "FallbackMH60R" };
            AddChild(_model);
        }
    }

    private void BuildOrdnance()
    {
        if (_model == null) return;
        // Real in-game Hellfire model (res://assets/weapons/light_missile/light_missile.gltf) on port M299 2x2 quad rack
        var hfSettings = HellfireWeaponSettings;
        var hfScene = !string.IsNullOrEmpty(hfSettings?.ModelPath) && ResourceLoader.Exists(hfSettings.ModelPath)
            ? GD.Load<PackedScene>(hfSettings.ModelPath) : null;
        foreach (string pName in new[] { "Pylon_L1", "Pylon_L2", "Pylon_L3", "Pylon_L4" })
        {
            var mount = _model.FindChild(pName, true, false) as Node3D;
            if (mount == null) continue;
            Node3D vis = null;
            if (hfScene != null)
            {
                vis = hfScene.Instantiate<Node3D>();
                vis.Position = Vector3.Zero; // Pylon_* empty is placed at the exact tail-origin of light_missile.gltf
                ConfigureOrdnanceLod(vis);
                mount.AddChild(vis);
            }
            _hellfirePylons.Add(new PylonSlot { Mount = mount, Visual = vis, Fired = false });
        }

        // Real Mk 54 Lightweight Torpedo on starboard inboard BRU-14 pylon
        var r1 = _model.FindChild("Pylon_R1", true, false) as Node3D;
        if (r1 != null)
        {
            Node3D vis = null;
            if (!string.IsNullOrEmpty(Settings.Mk54ModelPath) && ResourceLoader.Exists(Settings.Mk54ModelPath) && GD.Load<PackedScene>(Settings.Mk54ModelPath) is PackedScene ts)
            {
                vis = ts.Instantiate<Node3D>();
                vis.Position = Vector3.Zero;
                r1.AddChild(vis);
            }
            _mk54Pylon = new PylonSlot { Mount = r1, Visual = vis, Fired = false };
        }
    }

    private static void ConfigureOrdnanceLod(Node3D root)
    {
        foreach (Node n in root.FindChildren("*", "MeshInstance3D", true, false))
        {
            var mi = (MeshInstance3D)n;
            string nm = mi.Name;
            if (nm.EndsWith("Far")) { mi.VisibilityRangeBegin = 250f; mi.VisibilityRangeEnd = 0f; mi.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off; }
            else if (nm.EndsWith("Mid")) { mi.VisibilityRangeBegin = 60f; mi.VisibilityRangeEnd = 250f; mi.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off; }
            else { mi.VisibilityRangeBegin = 0f; mi.VisibilityRangeEnd = 60f; }
        }
    }

    private void BuildDoorGun()
    {
        if (_doorGunMount == null) return;
        if (ResourceLoader.Exists(MachineGun.ModelPath) && GD.Load<PackedScene>(MachineGun.ModelPath) is PackedScene mgPs)
        {
            _mgModel = mgPs.Instantiate<Node3D>();
            // Scale pedestal to 0.68 so receiver sits at ~0.85 m above the cabin floor inside the 1.08 m doorway
            _mgModel.Scale = Vector3.One * 0.68f;
            _mgModel.Position = Vector3.Zero;
            _mgModel.Rotation = new Vector3(0f, -Mathf.Pi * 0.5f, 0f); // aimed outboard starboard
            _doorGunMount.AddChild(_mgModel);
            _mgTrain = _mgModel.FindChild("MG_Train", true, false) as Node3D;
            _mgElev = _mgModel.FindChild("MG_Elev", true, false) as Node3D;
            _mgMuzzle = _mgModel.FindChild("MG_Muzzle", true, false) as Node3D;
            var gunnerSpot = _mgModel.FindChild("MG_Gunner", true, false) as Node3D;

            // Real CrewFigure door gunner standing/crouching on the cabin floor at MG_Gunner, traversing with the gun!
            _doorGunner = new CrewFigure
            {
                Name = "DoorGunner",
                FaceIndex = _rng.RandiRange(0, 7),
                Position = Vector3.Zero,
                Rotation = Vector3.Zero,
                Scale = Vector3.One * 1.15f, // compensate for 0.68 mount scale -> ~0.78 crouched gunner height inside cabin
            };
            if (gunnerSpot != null) gunnerSpot.AddChild(_doorGunner);
            else _doorGunMount.AddChild(_doorGunner);
            _doorGunner.SetGunner(true);
        }
        // Attach MgTracers to Helicopter directly (MgTracers sets TopLevel = true in _Ready, avoiding World.AddChild during _Ready!)
        _mgTracers = new MgTracers { Name = $"{Name}_DoorMgTracers" };
        AddChild(_mgTracers);
    }

    private void BuildSonarCable()
    {
        _sonarCable = new MeshInstance3D
        {
            Name = "DippingSonarCable",
            Mesh = new CylinderMesh { TopRadius = 0.03f, BottomRadius = 0.03f, Height = 1f },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.15f, 0.16f, 0.18f) },
            Visible = false,
        };
        AddChild(_sonarCable);
    }

    private void BuildRotorAudio()
    {
        if (DisplayServer.GetName() == "headless") return;
        string path = "res://assets/audio/aircraft/helicopter_flying.mp3";
        if (!ResourceLoader.Exists(path)) return;
        var stream = ResourceLoader.Load<AudioStream>(path);
        if (stream is AudioStreamMP3 mp3) mp3.Loop = true;
        else if (stream is AudioStreamOggVorbis ogg) ogg.Loop = true;
        if (stream == null) return;
        _rotorAudio = new AudioStreamPlayer3D
        {
            Name = "HeloRotorAudio",
            Stream = stream,
            UnitSize = 115f,
            MaxDistance = 4200f,
            VolumeDb = -24f,
            PitchScale = 0.65f,
        };
        AddChild(_rotorAudio);
    }

    private void UpdateRotorAudio()
    {
        if (_rotorAudio == null || !IsInstanceValid(_rotorAudio)) return;
        bool shouldPlay = RotorRpm01 > 0.08f && State != HeloState.Crashed;
        if (shouldPlay)
        {
            if (!_rotorAudio.Playing) _rotorAudio.Play();
            _rotorAudio.PitchScale = Mathf.Lerp(0.55f, 1.04f, RotorRpm01);
            _rotorAudio.VolumeDb = Mathf.Lerp(-20f, -1f, RotorRpm01);
        }
        else if (_rotorAudio.Playing)
        {
            _rotorAudio.Stop();
        }
    }

    // Cached resource references (never call ResourceLoader.Load / GD.Load per-frame — avoids Godot .NET GC handle race!)
    private RadarSettings _radarSet;
    private string _radarPath;
    private NsmSettings _hellfireSet;
    private string _hellfirePath;
    private MachineGunSettings _mgSettings;

    public bool RadarWorking
    {
        get
        {
            if (Crashed || !IsAirborne || !RadarEnabled || RadarSet == null) return false;
            var emcon = EmconController.Resolve(this);
            return emcon == null || emcon.AllowsRadar(RadarSet);
        }
    }

    public RadarSettings RadarSet
    {
        get
        {
            string path = Settings.RadarFile;
            if (path != _radarPath)
            {
                _radarPath = path;
                _radarSet = RadarSettings.Load(path);
            }
            return _radarSet;
        }
    }

    public NsmSettings HellfireWeaponSettings
    {
        get
        {
            string path = Settings.HellfireFile;
            if (path != _hellfirePath)
            {
                _hellfirePath = path;
                _hellfireSet = NsmSettings.Load(path);
            }
            return _hellfireSet;
        }
    }

    private MachineGunSettings MgSettings => _mgSettings ??= MachineGunSettings.Load();

    // ========================================================================= PLAYER ORDERS
    /// <summary>Starts deck prep: opens hangar door, rolls helo out, crew unfolds, spins up rotors to OnDeckReady.</summary>
    public bool OrderRollOutAndPrep()
    {
        if (State != HeloState.InHangar) return false;
        if (HostShip != null && IsInstanceValid(HostShip))
        {
            if (!Ships.Hulls.ShipSystemEffects.IsFlightDeckUp(HostShip))
            {
                LastAlert = "FLIGHT DECK DAMAGED — CANNOT ROLL OUT.";
                return false;
            }
            string baySide = _hangarLocal.X <= 0f ? "P" : "S";
            if (!Ships.Hulls.ShipSystemEffects.IsHangarUp(HostShip, baySide))
            {
                LastAlert = $"HANGAR BAY {baySide} DESTROYED — AIRCRAFT TRAPPED.";
                return false;
            }
        }
        State = HeloState.RollingOut;
        _stateTimer = 0f;
        SetHangarDoor(1f);
        LastAlert = "Opening hangar door and rolling MH-60R to flight deck spot.";
        return true;
    }

    /// <summary>Launches the helicopter off the flight deck (requires OnDeckReady or OnDeckHot).</summary>
    public bool OrderLaunch()
    {
        if (State == HeloState.InHangar) { OrderRollOutAndPrep(); return false; }
        if (State is not (HeloState.OnDeckReady or HeloState.OnDeckHot)) return false;
        if (HostShip != null && IsInstanceValid(HostShip))
        {
            if (!Ships.Hulls.ShipSystemEffects.IsFlightDeckUp(HostShip))
            {
                LastAlert = "FLIGHT DECK DAMAGED — LAUNCHES LOCKED OUT.";
                return false;
            }
            var launchWind = FlightDeckWind.Evaluate(HostShip, Settings);
            bool highAlr = Weapons.Doctrine.WarfareCommanderState.ForSide(HostShip.Side).AcceptableRiskOverride;
            if (launchWind.IsExtremelyDangerous && !highAlr)
            {
                LastAlert = $"LAUNCH HELD — DANGEROUS WINDS ({launchWind.BowSideText}, {launchWind.RelSpeedKn:0} kn). Turn into wind or enable High ALR.";
                return false;
            }
        }
        DismissDeckCrew();
        SetHangarDoor(0f);
        DetachToWorld();
        State = HeloState.Launching;
        _stateTimer = 0f;
        LastAlert = "MH-60R lifting off flight deck.";
        return true;
    }

    /// <summary>Orders an airborne helicopter to return and recover on its host ship's flight deck.</summary>
    public bool OrderRecover()
    {
        if (State != HeloState.Airborne && State != HeloState.Launching) return false;
        if (HostShip == null || !IsInstanceValid(HostShip) || HostShip.Sunk) return false;
        DippingSonarDeployed = false;
        MoveWaypoints.Clear();
        PatrolBox = null;
        PatrolCorners = null;
        _recoveryCrashRolled = false;
        _willCrashOnTouchdown = false;
        State = HeloState.Recovering;
        _stateTimer = 0f;
        LastAlert = "MH-60R inbound for host flight deck recovery.";
        return true;
    }

    /// <summary>Shuts down rotors on deck, calls deck crew to fold blades &amp; tail, and stows back into hangar.</summary>
    public bool OrderShutdownAndStow()
    {
        if (State is not (HeloState.OnDeckHot or HeloState.OnDeckReady)) return false;
        State = HeloState.ShuttingDown;
        _stateTimer = 0f;
        LastAlert = "Shutting down engines — rotors coasting to stop.";
        return true;
    }

    public void OrderMoveTo(Vector3 seaPos)
    {
        if (State != HeloState.Airborne) return;
        DippingSonarDeployed = false;
        PatrolBox = null;
        PatrolCorners = null;
        MoveWaypoints.Clear();
        MoveWaypoints.Add(seaPos with { Y = 0f });
    }

    public void AppendMoveWaypoint(Vector3 seaPos)
    {
        if (State != HeloState.Airborne) return;
        DippingSonarDeployed = false;
        PatrolBox = null;
        PatrolCorners = null;
        MoveWaypoints.Add(seaPos with { Y = 0f });
    }

    public void OrderPatrolBox(Vector3 cornerA, Vector3 cornerB)
    {
        if (State != HeloState.Airborne) return;
        DippingSonarDeployed = false;
        float minX = Mathf.Min(cornerA.X, cornerB.X), maxX = Mathf.Max(cornerA.X, cornerB.X);
        float minZ = Mathf.Min(cornerA.Z, cornerB.Z), maxZ = Mathf.Max(cornerA.Z, cornerB.Z);
        if (maxX - minX < 1500f) { float c = 0.5f * (minX + maxX); minX = c - 750f; maxX = c + 750f; }
        if (maxZ - minZ < 1500f) { float c = 0.5f * (minZ + maxZ); minZ = c - 750f; maxZ = c + 750f; }
        PatrolBox = new Rect2(minX, minZ, maxX - minX, maxZ - minZ);
        PatrolCorners = new[]
        {
            new Vector3(minX + 250f, 0f, minZ + 250f),
            new Vector3(maxX - 250f, 0f, minZ + 250f),
            new Vector3(maxX - 250f, 0f, maxZ - 250f),
            new Vector3(minX + 250f, 0f, maxZ - 250f),
        };
        Vector3 flatPos = GlobalPosition with { Y = 0f };
        int best = 0; float bestD = float.MaxValue;
        for (int i = 0; i < PatrolCorners.Length; i++)
        {
            float d = flatPos.DistanceSquaredTo(PatrolCorners[i]);
            if (d < bestD) { bestD = d; best = i; }
        }
        PatrolIndex = best;
        MoveWaypoints.Clear();
    }

    public bool ToggleDippingSonar()
    {
        if (State != HeloState.Airborne) return false;
        if (DippingSonarDeployed) { DippingSonarDeployed = false; return true; }
        // Descend to hover dip altitude and deploy AQS-22 ALFS
        MoveWaypoints.Clear();
        PatrolBox = null;
        PatrolCorners = null;
        OrderedAltitude = Mathf.Min(OrderedAltitude, Settings.DippingSonarMaxAlt);
        DippingSonarDeployed = true;
        LastAlert = "Deploying AN/AQS-22 ALFS dipping sonar in hover.";
        return true;
    }

    /// <summary>Fires a real detachable AGM-114R Hellfire off a wing pylon at <paramref name="track"/>.</summary>
    public Missile FireHellfire(RadarTrack track, IReadOnlyList<Vector3> waypoints = null, float? seekerOnOverride = null)
    {
        if (State != HeloState.Airborne || track == null) return null;
        var slot = _hellfirePylons.FirstOrDefault(p => !p.Fired);
        var ws = HellfireWeaponSettings;
        if (slot == null || ws == null) return null;

        slot.Fired = true;
        if (slot.Visual != null && IsInstanceValid(slot.Visual))
            slot.Visual.Visible = false;

        Vector3 spawnPos = slot.Mount != null ? slot.Mount.GlobalPosition : GlobalPosition;
        Vector3 firstPt = waypoints != null && waypoints.Count > 0 ? waypoints[0] : TrackFiles.EstimateNow(track);
        Vector3 toT = (firstPt - spawnPos) with { Y = 0f };
        Vector3 dir = toT.LengthSquared() > 1f ? toT.Normalized() : Forward;
        var m = Missile.CreateAirDropped(spawnPos, dir, Mathf.Max(Speed, ws.AirDropMinSpeed), dropDuration: ws.AirDropTime);
        m.Name = $"Hellfire_{Name}_{_hellfirePylons.IndexOf(slot) + 1}";
        m.ApplySettings(ws);
        m.CueFromTrack(track, null, MissileGuidanceMode.FireAndForget, ws);
        if (waypoints != null && waypoints.Count > 0) m.Waypoints.AddRange(waypoints);
        m.LaunchSide = Side;
        float distToTarget = ((TrackFiles.EstimateNow(track) - spawnPos) with { Y = 0f }).Length();
        m.SeekerOnDistance = seekerOnOverride.HasValue
            ? Mathf.Min(seekerOnOverride.Value, Mathf.Max(distToTarget * 0.85f, 800f))
            : Mathf.Min(ws.SeekerOnDistance, Mathf.Max(distToTarget * 0.55f, 800f));
        Node w = World ?? GetTree()?.CurrentScene;
        w?.AddChild(m);
        var wh = ws.Warhead;
        m.Impact = (ms, at, d, hit) => Explosion.At(w, at, d, hit ? (ms.StruckShip ?? ms.LockedShip) : null, warhead: wh, onLand: ms.HitLand);

        // Play real Hellfire launch sound (takes 1 & 2, with 3 nm / camera-overlook muffled floor)
        Sfx.Play(w ?? this, Sfx.HellfireLaunch, spawnPos);
        LastAlert = $"Fired AGM-114R Hellfire at {track.Name} ({HellfireReady} remaining).";
        return m;
    }

    /// <summary>Detaches and drops a real physical Mk 54 Lightweight Torpedo from starboard pylon.</summary>
    public bool DropMk54(RadarTrack cuedTrack = null)
    {
        if (State != HeloState.Airborne || _mk54Pylon == null || _mk54Pylon.Fired) return false;
        _mk54Pylon.Fired = true;
        if (_mk54Pylon.Visual != null && IsInstanceValid(_mk54Pylon.Visual))
            _mk54Pylon.Visual.Visible = false;

        Vector3 dropPos = _mk54Pylon.Mount != null && IsInstanceValid(_mk54Pylon.Mount)
            ? _mk54Pylon.Mount.GlobalPosition
            : GlobalPosition + Vector3.Down * 1.5f;

        float dropHdg = HeadingDeg;
        if (cuedTrack != null)
        {
            Vector3 toT = (TrackFiles.EstimateNow(cuedTrack) - dropPos) with { Y = 0f };
            if (toT.LengthSquared() > 4f)
                dropHdg = Mathf.PosMod(Mathf.RadToDeg(Mathf.Atan2(toT.X, -toT.Z)), 360f);
        }

        var mk54Set = new Weapons.Torpedo.TorpedoSettings
        {
            DisplayName = "Mk 54 Lightweight Torpedo",
            ModelPath = Settings.Mk54ModelPath,
            WarheadFile = "res://weapons/warheads/mk48_warhead.tres",
            CruiseSpeedKnots = 38f,
            AttackSpeedKnots = 45f,
            MaxRangeMeters = 9100f,
            TurnRateDegPerSec = 26f,
            DepthRateMetersPerSec = 10f,
            SeekerRangeMeters = 1850f,
            SeekerConeDeg = 95f,
        };

        var torp = new Weapons.Torpedo.Torpedo { Name = $"Mk54_{Name}" };
        Node w = World ?? GetTree()?.CurrentScene;
        w?.AddChild(torp);
        Vector3 initVel = _vel + Vector3.Down * 4f;
        torp.InitializeAirDropped(dropPos, initVel, dropHdg, cuedTrack, HostShip, Side, mk54Set);

        LastAlert = cuedTrack != null
            ? $"Dropped Mk 54 Lightweight Torpedo cued on {cuedTrack.Name}!"
            : "Dropped Mk 54 Lightweight Torpedo (entering water acoustic search).";
        return true;
    }

    /// <summary>Places this helicopter immediately airborne at <paramref name="worldPos"/> (for scenarios &amp; headless tests).</summary>
    public void LaunchImmediateAt(Vector3 worldPos, float headingDeg = 0f)
    {
        DismissDeckCrew();
        Fold01 = 0f;
        RotorRpm01 = 1f;
        State = HeloState.Airborne;
        HeadingDeg = Mathf.PosMod(headingDeg, 360f);
        GlobalPosition = new Vector3(worldPos.X, Mathf.Max(worldPos.Y, Settings.DefaultAltitude), worldPos.Z);
        Rotation = new Vector3(0f, -Mathf.DegToRad(HeadingDeg), 0f);
        Speed = 0f;
        _vel = Vector3.Zero;
        EmitterRegistry.Invalidate();
    }

    /// <summary>Drops a single DIFAR or DICASS sonobuoy from the MH-60R (must be airborne with buoys remaining).</summary>
    public Sonobuoy DropSonobuoy(SonobuoyType type, bool deep, Vector3? seaPos = null)
    {
        if (!IsAirborne || Crashed || SonobuoysRemaining <= 0) return null;
        Node parent = World ?? GetParent();
        if (parent == null || !IsInstanceValid(parent)) return null;
        SonobuoysRemaining--;
        Vector3 pos = (seaPos ?? GlobalPosition) with { Y = 0f };
        var buoy = Sonobuoy.Spawn(parent, Side, pos, type, deep);
        LastAlert = $"Dropped {(type == SonobuoyType.Dicass ? "DICASS" : "DIFAR")} ({(deep ? "DEEP" : "SHALLOW")}) · {SonobuoysRemaining} left.";
        return buoy;
    }

    /// <summary>Drops a standard sonobuoy pattern (Single, BarrierLine, or Box4) consuming available MH-60R buoys.</summary>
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
        if (!IsAirborne || Crashed || SonobuoysRemaining <= 0) return dropped;
        var pts = Sonobuoy.ComputePatternPositions(pattern, (center ?? GlobalPosition) with { Y = 0f }, count, spacingM, bearingDeg);
        for (int i = 0; i < pts.Length && SonobuoysRemaining > 0; i++)
        {
            var b = DropSonobuoy(type, deep, pts[i]);
            if (b != null) dropped.Add(b);
        }
        return dropped;
    }

    /// <summary>Orders the MH-60R to maneuver to an optimal standoff release point &amp; heading for <paramref name="track"/> before dropping its Mk 54.</summary>
    public bool OrderMk54Attack(RadarTrack track)
    {
        if (State != HeloState.Airborne || Mk54Ready <= 0 || track == null) return false;
        DippingSonarDeployed = false;
        PatrolBox = null;
        PatrolCorners = null;
        PendingSonobuoyDrops.Clear();
        PendingMk54Track = track;
        OrderedAltitude = Mathf.Min(OrderedAltitude, 65f);
        LastAlert = $"Maneuvering for Mk 54 torpedo attack on {track.Name}.";
        return true;
    }

    /// <summary>Queues a fly-and-drop sonobuoy mission; the MH-60R flies over each point and physically ejects each buoy.</summary>
    public void OrderSonobuoyDrop(IReadOnlyList<Vector3> seaPoints, SonobuoyType type, bool deep)
    {
        if (!IsAirborne || Crashed || seaPoints == null || seaPoints.Count == 0 || SonobuoysRemaining <= 0) return;
        DippingSonarDeployed = false;
        PendingSonobuoyDrops.Clear();
        PatrolBox = null;
        PatrolCorners = null;
        MoveWaypoints.Clear();
        var ordered = Sonobuoy.OptimizeDropOrder(GlobalPosition, Forward, seaPoints, turnPenaltyM: 150f);
        int n = Math.Min(ordered.Count, SonobuoysRemaining);
        for (int i = 0; i < n; i++)
        {
            Vector3 pt = ordered[i] with { Y = 0f };
            PendingSonobuoyDrops.Add((pt, type, deep));
            MoveWaypoints.Add(pt);
        }
        LastAlert = $"Inbound to drop {n} {(type == SonobuoyType.Dicass ? "DICASS" : "DIFAR")} ({(deep ? "DEEP" : "SHALLOW")}).";
    }

    // ========================================================================= MAIN TICK
    public override void _Process(double delta)
    {
        float dt = (float)delta;
        if (State == HeloState.Crashed) return;
        if (ExternalDeckControlled)
        {
            if (_hasExternalPos && dt > 1e-4f)
            {
                float disp = new Vector2(GlobalPosition.X - _lastExternalPos.X, GlobalPosition.Z - _lastExternalPos.Z).Length();
                float measured = disp / dt;
                Speed = measured < 0.15f ? 0f : Mathf.Lerp(Speed, measured, Mathf.Clamp(dt * 8f, 0f, 1f));
            }
            _lastExternalPos = GlobalPosition;
            _hasExternalPos = true;
            ApplyArticulation(dt);
            UpdateRotorAudio();
            return;
        }
        _lastExternalPos = GlobalPosition;
        _hasExternalPos = true;

        // Execute pending Mk 54 torpedo attack run: maneuver to optimal release standoff & heading, then drop
        if (State == HeloState.Airborne && PendingMk54Track != null)
        {
            var t = PendingMk54Track;
            bool stillHeld = TrackFiles.Of(Side).Contains(t);
            if (!stillHeld || Mk54Ready <= 0)
            {
                PendingMk54Track = null;
            }
            else
            {
                Vector3 tgtEst = TrackFiles.EstimateNow(t) with { Y = 0f };
                Vector3 leadPt = tgtEst + (t.Velocity with { Y = 0f }) * 12f;
                Vector3 flat = GlobalPosition with { Y = 0f };
                Vector3 toLead = leadPt - flat;
                float dist = toLead.Length();

                // Fly toward a release point ~450 m short of leadPt along approach line
                Vector3 dir = dist > 10f ? toLead / dist : Forward;
                Vector3 releasePt = dist > 500f ? leadPt - dir * 450f : leadPt;
                MoveWaypoints.Clear();
                MoveWaypoints.Add(releasePt);
                OrderedAltitude = Mathf.Min(OrderedAltitude, 65f);

                float desiredHdg = Mathf.PosMod(Mathf.RadToDeg(Mathf.Atan2(dir.X, -dir.Z)), 360f);
                float hdgErr = Mathf.Abs(Mathf.Wrap(desiredHdg - HeadingDeg, -180f, 180f));
                if (dist <= 780f && hdgErr <= 25f && GlobalPosition.Y <= 95f)
                {
                    PendingMk54Track = null;
                    MoveWaypoints.Clear();
                    DropMk54(t);
                }
            }
        }

        // Release queued sonobuoys directly over each drop point
        if (State == HeloState.Airborne && PendingSonobuoyDrops.Count > 0 && SonobuoysRemaining > 0)
        {
            var next = PendingSonobuoyDrops[0];
            Vector3 flat = GlobalPosition with { Y = 0f };
            if (flat.DistanceTo(next.SeaPos) <= 130f)
            {
                PendingSonobuoyDrops.RemoveAt(0);
                Node parent = World ?? GetParent();
                if (parent != null && IsInstanceValid(parent))
                {
                    SonobuoysRemaining--;
                    // Eject from port LAU-126/A pneumatic launcher
                    Vector3 port = -GlobalBasis.X;
                    Vector3 dropPos = GlobalPosition + port * 1.6f + Vector3.Down * 1.0f;
                    Vector3 initVel = _vel * 0.35f + port * 3.5f + Vector3.Down * 5f;
                    Sonobuoy.SpawnAirDropped(parent, Side, dropPos, initVel, next.Type, next.Deep, next.SeaPos);
                    LastAlert = $"Ejected {(next.Type == SonobuoyType.Dicass ? "DICASS" : "DIFAR")} ({SonobuoysRemaining} left).";
                }
            }
        }

        switch (State)
        {
            case HeloState.InHangar:
                FuelLbs = Settings.FuelCapacityLbs;
                break;
            case HeloState.RollingOut:
                StepRollingOut(dt);
                break;
            case HeloState.Unfolding:
                StepUnfolding(dt);
                break;
            case HeloState.SpinningUp:
                StepSpinningUp(dt);
                break;
            case HeloState.OnDeckReady:
            case HeloState.OnDeckHot:
                RotorRpm01 = 1f;
                FuelLbs = Mathf.Min(FuelLbs + dt * 120f, Settings.FuelCapacityLbs);
                HeadingDeg = HostShip != null && IsInstanceValid(HostShip) ? HostShip.CurrentHeadingDeg : HeadingDeg;
                break;
            case HeloState.Launching:
                StepLaunching(dt);
                break;
            case HeloState.Airborne:
                StepAirborne(dt);
                break;
            case HeloState.Recovering:
                StepRecovering(dt);
                break;
            case HeloState.ShuttingDown:
                StepShuttingDown(dt);
                break;
            case HeloState.Folding:
                StepFolding(dt);
                break;
            case HeloState.Stowing:
                StepStowing(dt);
                break;
        }

        if (IsOnDeck)
        {
            SyncTransformToHostDeck();
            if (_touchdownBounceTimer > 0f)
            {
                _touchdownBounceTimer = Mathf.Max(0f, _touchdownBounceTimer - dt);
                float elapsed = 0.38f - _touchdownBounceTimer;
                float bounceY = -Mathf.Sin(elapsed / 0.38f * Mathf.Pi * 2f) * Mathf.Exp(-elapsed * 6.5f) * 0.28f;
                GlobalPosition += Vector3.Up * bounceY;
            }
        }

        ApplyArticulation(dt);
        UpdateRotorAudio();
        if (IsAirborne)
        {
            StepSensors(dt);
            StepDoorGun(dt);
        }
        UpdateSonarCable();
    }

    private void StepRollingOut(float dt)
    {
        // L-shaped rollout out of hangar bay: roll STRAIGHT aft through the doorway first (at _hangarLocal.X),
        // then translate laterally to the center flight-deck spot so blades/fuselage never clip the hangar bulkhead!
        float clearZ = Mathf.Min(_spotLocal.Z, _hangarLocal.Z + 11.5f);
        Vector3 target = Mathf.Abs(_deckLocalPos.X - _hangarLocal.X) < 0.25f && _deckLocalPos.Z < clearZ - 0.1f
            ? new Vector3(_hangarLocal.X, _spotLocal.Y, clearZ)
            : _spotLocal;
        _deckLocalPos = _deckLocalPos.MoveToward(target, Settings.RolloutSpeed * dt);
        if (_deckLocalPos.DistanceTo(_spotLocal) < 0.08f)
        {
            _deckLocalPos = _spotLocal;
            State = HeloState.Unfolding;
            _stateTimer = 0f;
            SpawnDeckCrewAroundSpot();
            LastAlert = "Deck crew unfolding MH-60R tail pylon and rotor blades.";
        }
    }

    private void StepUnfolding(float dt)
    {
        _stateTimer += dt;
        Fold01 = Mathf.Clamp(1f - _stateTimer / Mathf.Max(Settings.UnfoldDuration, 0.5f), 0f, 1f);
        UpdateDeckCrewMilling(dt);
        if (Fold01 <= 0.001f)
        {
            Fold01 = 0f;
            State = HeloState.SpinningUp;
            _stateTimer = 0f;
            SendDeckCrewClear();
            SetHangarDoor(0f);
            LastAlert = "Blades unfolded — deck clear, spinning up rotors.";
        }
    }

    private void StepSpinningUp(float dt)
    {
        _stateTimer += dt;
        RotorRpm01 = Mathf.Clamp(_stateTimer / Mathf.Max(Settings.SpinUpDuration, 0.5f), 0f, 1f);
        if (RotorRpm01 >= 0.999f)
        {
            RotorRpm01 = 1f;
            DismissDeckCrew();
            State = HeloState.OnDeckReady;
            LastAlert = "MH-60R rotors at 100% RPM — ready on flight deck for Launch.";
        }
    }

    private void StepLaunching(float dt)
    {
        _stateTimer += dt;
        RotorRpm01 = 1f;
        float targetY = Mathf.Max(OrderedAltitude, 30f);
        Vector3 pos = GlobalPosition;
        float climb = Mathf.Min(Settings.ClimbRate * 0.85f, targetY - pos.Y);
        pos.Y += Mathf.Max(climb, 3f) * dt;
        pos += Forward * (12f * Mathf.Clamp(_stateTimer * 0.35f, 0f, 1f)) * dt;
        GlobalPosition = pos;
        Speed = 12f * Mathf.Clamp(_stateTimer * 0.35f, 0f, 1f);
        BurnFuel(dt, hovering: true);
        if (_stateTimer > 3.5f || pos.Y >= targetY - 2f)
        {
            State = HeloState.Airborne;
            LastAlert = "MH-60R airborne and on station.";
        }
    }

    private void StepAirborne(float dt)
    {
        RotorRpm01 = 1f;
        Vector3 pos = GlobalPosition;
        Vector3 flat = pos with { Y = 0f };
        Vector3? dest = null;

        if (PatrolCorners != null && PatrolCorners.Length > 0)
        {
            if (flat.DistanceTo(PatrolCorners[PatrolIndex]) < 140f)
                PatrolIndex = (PatrolIndex + 1) % PatrolCorners.Length;
            dest = PatrolCorners[PatrolIndex];
        }
        else if (MoveWaypoints.Count > 0)
        {
            if (flat.DistanceTo(MoveWaypoints[0]) < 55f)
            {
                MoveWaypoints.RemoveAt(0);
            }
            if (MoveWaypoints.Count > 0) dest = MoveWaypoints[0];
        }

        float maxSpdMs = Mathf.Clamp(OrderedSpeedKnots, 0f, Settings.MaxSpeedKnots) * 0.514444f;
        float desiredSpd = 0f;
        float bankTarget = 0f;

        if (dest is Vector3 d && !DippingSonarDeployed)
        {
            Vector3 to = d - flat;
            float dist = to.Length();
            if (dist > 5f)
            {
                float desiredHdg = Mathf.PosMod(Mathf.RadToDeg(Mathf.Atan2(to.X, -to.Z)), 360f);
                float err = Mathf.PosMod(desiredHdg - HeadingDeg + 180f, 360f) - 180f;
                float step = Mathf.Clamp(err, -Settings.TurnRate * dt, Settings.TurnRate * dt);
                HeadingDeg = Mathf.PosMod(HeadingDeg + step, 360f);
                bankTarget = Mathf.Clamp(err * 0.45f, -Settings.MaxBankDeg, Settings.MaxBankDeg);
                // Smoothly decelerate into hover at the final movement waypoint (unless patrolling)
                float stopDist = PatrolBox.HasValue ? 0f : Mathf.Min(dist, 320f);
                desiredSpd = PatrolBox.HasValue ? maxSpdMs : Mathf.Min(maxSpdMs, Mathf.Max(dist * 0.28f, 3f));
            }
        }
        else
        {
            // Hover smoothly at current position!
            desiredSpd = 0f;
        }

        Speed = Mathf.MoveToward(Speed, desiredSpd, Settings.Acceleration * dt);
        float targetAlt = DippingSonarDeployed ? Mathf.Min(OrderedAltitude, Settings.DippingSonarMaxAlt) : Mathf.Clamp(OrderedAltitude, 12f, Settings.MaxAltitude);
        float newY = Mathf.MoveToward(pos.Y, targetAlt, Settings.ClimbRate * dt);

        _vel = Forward * Speed;
        GlobalPosition = new Vector3(pos.X + _vel.X * dt, newY, pos.Z + _vel.Z * dt);

        float pitchRad = -Mathf.DegToRad(Settings.MaxPitchDeg * Mathf.Clamp(Speed / Mathf.Max(Settings.MaxSpeedKnots * 0.514444f, 1f), 0f, 1f));
        float bankRad = -Mathf.DegToRad(bankTarget);
        Rotation = new Vector3(
            Mathf.Lerp(Rotation.X, pitchRad, 1f - Mathf.Exp(-dt * 4f)),
            -Mathf.DegToRad(HeadingDeg),
            Mathf.Lerp(Rotation.Z, bankRad, 1f - Mathf.Exp(-dt * 4f)));

        BurnFuel(dt, hovering: Speed < 6f);
        if (FuelLbs <= 0f && HostShip != null && IsInstanceValid(HostShip) && !HostShip.Sunk)
            OrderRecover();
    }

    private void StepRecovering(float dt)
    {
        if (HostShip == null || !IsInstanceValid(HostShip) || HostShip.Sunk)
        {
            State = HeloState.Airborne;
            return;
        }
        RotorRpm01 = 1f;
        BurnFuel(dt, hovering: true);

        var wind = FlightDeckWind.Evaluate(HostShip, Settings);
        RecoveryWindDanger = !wind.InEnvelope;

        Vector3 spotWorld = HostModelNode.GlobalTransform * _spotLocal;
        Vector3 hoverPt = spotWorld + Vector3.Up * 14f;
        Vector3 toSpot = spotWorld - GlobalPosition;
        float horizDist = new Vector2(toSpot.X, toSpot.Z).Length();

        bool highAlr = Weapons.Doctrine.WarfareCommanderState.ForSide(HostShip.Side).AcceptableRiskOverride;
        if (horizDist <= 240f && wind.IsExtremelyDangerous && !highAlr)
        {
            State = HeloState.Airborne;
            RecoveryWindDanger = false;
            MoveWaypoints.Clear();
            LastAlert = $"WAVING OFF — DANGEROUS WINDS ({wind.BowSideText}, {wind.RelSpeedKn:0} kn)! Orbiting until ship turns into wind (or enable High ALR).";
            return;
        }

        if (horizDist > 12f)
        {
            // Fly smoothly to hover above the moving flight deck spot
            Vector3 target = hoverPt;
            Vector3 to = target - GlobalPosition;
            float desiredHdg = Mathf.PosMod(Mathf.RadToDeg(Mathf.Atan2(to.X, -to.Z)), 360f);
            float err = Mathf.PosMod(desiredHdg - HeadingDeg + 180f, 360f) - 180f;
            HeadingDeg = Mathf.PosMod(HeadingDeg + Mathf.Clamp(err, -Settings.TurnRate * dt, Settings.TurnRate * dt), 360f);
            float approachSpd = Mathf.Clamp(horizDist * 0.35f + HostShip.Speed, HostShip.Speed + 4f, Settings.CruiseSpeedKnots * 0.514444f);
            Speed = Mathf.MoveToward(Speed, approachSpd, Settings.Acceleration * dt);
            Vector3 horizDir = (new Vector3(to.X, 0f, to.Z)).Normalized();
            float newY = Mathf.MoveToward(GlobalPosition.Y, target.Y, Settings.ClimbRate * dt);
            GlobalPosition = new Vector3(GlobalPosition.X + horizDir.X * Speed * dt, newY, GlobalPosition.Z + horizDir.Z * Speed * dt);
            Rotation = new Vector3(0f, -Mathf.DegToRad(HeadingDeg), 0f);
            return;
        }

        // Final vertical descent onto flight deck spot
        _stateTimer += dt;
        float shipHdg = HostShip.CurrentHeadingDeg;
        float hErr = Mathf.PosMod(shipHdg - HeadingDeg + 180f, 360f) - 180f;
        HeadingDeg = Mathf.PosMod(HeadingDeg + Mathf.Clamp(hErr, -Settings.TurnRate * dt, Settings.TurnRate * dt), 360f);

        float turbX = 0f, turbRoll = 0f;
        float descentRate = 3.2f;
        if (RecoveryWindDanger)
        {
            // Out-of-envelope crosswind/tailwind: struggle with turbulence & roll, roll crash risk once!
            if (!_recoveryCrashRolled)
            {
                _recoveryCrashRolled = true;
                _willCrashOnTouchdown = _rng.Randf() < Settings.OutOfEnvelopeCrashChance;
            }
            _turbulencePhase += dt * 7.5f;
            turbX = Mathf.Sin(_turbulencePhase) * 2.2f;
            turbRoll = Mathf.Sin(_turbulencePhase * 1.3f) * Mathf.DegToRad(14f);
            descentRate = 1.6f; // struggling to settle onto the deck
        }

        float nextY = Mathf.MoveToward(GlobalPosition.Y, spotWorld.Y, descentRate * dt);
        GlobalPosition = new Vector3(
            Mathf.Lerp(GlobalPosition.X, spotWorld.X + turbX, 1f - Mathf.Exp(-dt * 5f)),
            nextY,
            Mathf.Lerp(GlobalPosition.Z, spotWorld.Z, 1f - Mathf.Exp(-dt * 5f)));
        Rotation = new Vector3(0f, -Mathf.DegToRad(HeadingDeg), turbRoll);

        if (Mathf.Abs(GlobalPosition.Y - spotWorld.Y) < 0.25f)
        {
            if (RecoveryWindDanger && _willCrashOnTouchdown)
            {
                TriggerDeckCrash(spotWorld);
                return;
            }
            AttachToHostDeck(_spotLocal);
            _touchdownBounceTimer = 0.38f;
            State = HeloState.OnDeckHot;
            RecoveryWindDanger = false;
            LastAlert = "MH-60R recovered safely — rotors spinning on deck until Shutdown.";
        }
    }

    private void TriggerDeckCrash(Vector3 at)
    {
        State = HeloState.Crashed;
        RotorRpm01 = 0f;
        RecoveryWindDanger = false;
        LastAlert = "CRASH! MH-60R lost control in out-of-envelope winds on flight deck!";
        GD.PrintErr($"[MH-60R] {Name} CRASHED on {HostShip?.Name} flight deck (out-of-envelope relative wind)!");
        if (World != null && IsInstanceValid(World))
        {
            Explosion.At(World, at + Vector3.Up * 1.2f, Vector3.Down, HostShip, warhead: null, onLand: false);
            Blasts.Report(World, at, 1.0f, HostShip);
        }
        Visible = false;
    }

    private void StepShuttingDown(float dt)
    {
        _stateTimer += dt;
        RotorRpm01 = Mathf.Clamp(1f - _stateTimer / Mathf.Max(Settings.SpinDownDuration, 0.5f), 0f, 1f);
        if (RotorRpm01 <= 0.001f)
        {
            RotorRpm01 = 0f;
            State = HeloState.Folding;
            _stateTimer = 0f;
            SpawnDeckCrewAroundSpot();
            LastAlert = "Rotors stopped — deck crew folding blades and tail pylon.";
        }
    }

    private void StepFolding(float dt)
    {
        _stateTimer += dt;
        Fold01 = Mathf.Clamp(_stateTimer / Mathf.Max(Settings.FoldDuration, 0.5f), 0f, 1f);
        UpdateDeckCrewMilling(dt);
        if (Fold01 >= 0.999f)
        {
            Fold01 = 1f;
            State = HeloState.Stowing;
            _stateTimer = 0f;
            SetHangarDoor(1f);
            SendDeckCrewClear();
            LastAlert = "Folded — rolling MH-60R back into hangar.";
        }
    }

    private void StepStowing(float dt)
    {
        // Reverse L-shaped stow path: align laterally in front of the hangar doorway first, then roll straight in!
        float clearZ = Mathf.Min(_spotLocal.Z, _hangarLocal.Z + 11.5f);
        Vector3 target = Mathf.Abs(_deckLocalPos.X - _hangarLocal.X) > 0.15f && _deckLocalPos.Z > clearZ - 0.5f
            ? new Vector3(_hangarLocal.X, _hangarLocal.Y, clearZ)
            : _hangarLocal;
        _deckLocalPos = _deckLocalPos.MoveToward(target, Settings.RolloutSpeed * dt);
        if (_deckLocalPos.DistanceTo(_hangarLocal) < 0.08f)
        {
            _deckLocalPos = _hangarLocal;
            DismissDeckCrew();
            SetHangarDoor(0f);
            RearmAndRefuel();
            State = HeloState.InHangar;
            LastAlert = "MH-60R stowed in hangar (refueled & rearmed).";
        }
    }

    private void RearmAndRefuel()
    {
        FuelLbs = Settings.FuelCapacityLbs;
        DoorGunRounds = 600;
        foreach (var p in _hellfirePylons)
        {
            p.Fired = false;
            if (p.Visual != null && IsInstanceValid(p.Visual)) p.Visual.Visible = true;
        }
        if (_mk54Pylon != null)
        {
            _mk54Pylon.Fired = false;
            if (_mk54Pylon.Visual != null && IsInstanceValid(_mk54Pylon.Visual)) _mk54Pylon.Visual.Visible = true;
        }
    }

    private void BurnFuel(float dt, bool hovering)
    {
        float burnHr = hovering ? Settings.FuelBurnHoverLbsPerHr : Settings.FuelBurnCruiseLbsPerHr;
        FuelLbs = Mathf.Max(FuelLbs - burnHr * (dt / 3600f), 0f);
    }

    // ========================================================================= ARTICULATION & DECK CREW
    private void ApplyArticulation(float dt)
    {
        // Spin main & tail rotors smoothly proportional to RotorRpm01
        if (_mainRotor != null && RotorRpm01 > 0.001f)
            _mainRotor.RotateY(RotorRpm01 * 24f * dt);
        if (_tailRotor != null && RotorRpm01 > 0.001f)
            _tailRotor.RotateX(RotorRpm01 * 55f * dt);

        // Smooth blade, tail pylon & starboard stabilator fold
        if (_tailFold != null)
            _tailFold.Rotation = new Vector3(0f, Mathf.Lerp(0f, Mathf.DegToRad(-175f), Fold01), 0f);
        if (_stabilatorFold != null)
            _stabilatorFold.Rotation = new Vector3(0f, 0f, Mathf.Lerp(0f, Mathf.DegToRad(84f), Fold01));
        for (int i = 0; i < 4; i++)
        {
            if (_blades[i] != null)
                _blades[i].Rotation = new Vector3(0f, Mathf.Lerp(_unfoldedBladeYaw[i], _foldedBladeYaw[i], Fold01), 0f);
        }
    }

    private void SetHangarDoor(float open01)
    {
        if (HostShip?.Rig == null || string.IsNullOrEmpty(_doorName)) return;
        HostShip.Rig.SetDeploy(_doorName, open01);
    }

    private void SpawnDeckCrewAroundSpot()
    {
        DismissDeckCrew();
        var hostModel = HostModelNode;
        if (hostModel == null || !IsInstanceValid(hostModel)) return;
        Vector3[] offsets = { new(-3.2f, 0f, -1.8f), new(3.2f, 0f, -1.5f), new(2.4f, 0f, 5.2f) };
        for (int i = 0; i < offsets.Length; i++)
        {
            var fig = new CrewFigure
            {
                Name = $"HeloDeckCrew_{i + 1}",
                Ship = HostShip,
                Ocean = HostShip?.Ocean,
                FaceIndex = (i * 2 + 1) % 8,
                Position = _hangarLocal + new Vector3(i - 1f, 0f, 4.5f),
            };
            hostModel.AddChild(fig);
            fig.WalkTo(_spotLocal + offsets[i]);
            _deckCrew.Add(fig);
        }
        _crewMillTimer = 2.4f;
    }

    private void UpdateDeckCrewMilling(float dt)
    {
        _crewMillTimer -= dt;
        if (_crewMillTimer > 0f) return;
        _crewMillTimer = 2.6f;
        for (int i = 0; i < _deckCrew.Count; i++)
        {
            var f = _deckCrew[i];
            if (f == null || !IsInstanceValid(f)) continue;
            float ang = _rng.Randf() * Mathf.Tau;
            float r = _rng.RandfRange(2.8f, 4.8f);
            f.WalkTo(_spotLocal + new Vector3(Mathf.Cos(ang) * r, 0f, Mathf.Sin(ang) * r));
        }
    }

    private void SendDeckCrewClear()
    {
        for (int i = 0; i < _deckCrew.Count; i++)
        {
            var f = _deckCrew[i];
            if (f == null || !IsInstanceValid(f)) continue;
            f.WalkTo(_hangarLocal + new Vector3((i - 1) * 1.4f, 0f, 4.0f));
        }
    }

    private void DismissDeckCrew()
    {
        foreach (var f in _deckCrew)
            if (f != null && IsInstanceValid(f)) f.QueueFree();
        _deckCrew.Clear();
    }

    // ========================================================================= SENSORS & DOOR GUN
    private void StepSensors(float dt)
    {
        var radarSet = RadarSet;
        var emcon = EmconController.Resolve(this);
        if (RadarEnabled && radarSet != null)
        {
            _scanTimer -= dt;
            if (_scanTimer <= 0f)
            {
                _scanTimer = Mathf.Max(radarSet.ScanPeriod, 1f);
                if (emcon == null || emcon.AllowsRadar(radarSet))
                {
                    RadarScans++;
                    foreach (var echo in RadarEcho.All)
                    {
                        if (echo == null || !IsInstanceValid(echo) || echo.RadarInvisible || echo.Body == null || echo.Body == HostShip) continue;
                        if (echo.Body is Ship sh && (sh.Sunk || sh.Side == Side)) continue;
                        Vector3 ePos = echo.Body.GlobalPosition;
                        if (emcon != null && emcon.SectorBlankHalfWidthDeg > 0f && emcon.IsBearingBlanked(EmconRules.BearingDeg(GlobalPosition, ePos))) continue;
                        Vector3 delta = ePos - GlobalPosition;
                        float range = delta.Length();
                        if (range < radarSet.MinRange || range > radarSet.MaxRange * 1000f) continue;
                        // Horizon check from helo altitude
                        float horizon = 4120f * (Mathf.Sqrt(Mathf.Max(GlobalPosition.Y, 1f)) + Mathf.Sqrt(Mathf.Max(ePos.Y + 8f, 1f)));
                        if (range > horizon) continue;
                        var ret = new RadarReturn { Db = 18f, Range = range, CrossSection = 250f, Blocked = "" };
                        TrackFiles.Report(Side, echo, ret, ePos, 28f, radarSet.ShortName, null, this);
                    }
                }
            }
        }

        // AN/AQS-22 ALFS dipping sonar: detects submerged submarines below/above layer!
        if (DippingSonarDeployed && State == HeloState.Airborne && GlobalPosition.Y <= Settings.DippingSonarMaxAlt + 8f)
        {
            _dipSonarTimer -= dt;
            if (_dipSonarTimer <= 0f)
            {
                _dipSonarTimer = 2.0f;
                _dipSonarSet ??= SonarSettings.Load("res://sensors/sonar/sets/aqs22_dip.tres");
                var sRules = SonarRules.Load();
                float dipDepth = sRules.ThermoclineDepthMeters + 25f; // dips below thermocline layer!
                bool allowActiveDip = emcon == null || emcon.AllowsActiveSonar();
                foreach (var se in SonarEcho.All)
                {
                    if (se == null || !IsInstanceValid(se) || se.Body == null || se.Body.Sunk || se.Body.Side == Side) continue;
                    var res = SonarModel.Evaluate(
                        GlobalPosition, dipDepth, Forward, 0f, allowActiveDip, _dipSonarSet,
                        se.Body.GlobalPosition, se.DepthMeters, se.Body.Forward,
                        se.RadiatedNoiseDb(sRules), se.BaseTargetStrengthDb, se.ActivePinging, sRules);
                    if (!res.Detected) continue;
                    var re = se.Body.GetNodeOrNull<RadarEcho>("RadarEcho");
                    if (re == null) continue;
                    var ret = new RadarReturn { Db = Mathf.Clamp(res.SignalExcessDb + 10f, 6f, 38f), Range = res.RangeMeters, CrossSection = 180f, Blocked = "" };
                    TrackFiles.Report(Side, re, ret, se.Body.GlobalPosition, 65f, "AQS-22 DIP", null, this);
                }
            }
        }

        // AN/AAS-44C FLIR: passively sights & visually classifies all nearby hostile and neutral surface ships
        if (FlirEnabled)
        {
            var vRules = VisionRules.Load();
            float flirBase = Settings?.FlirRange ?? 16000f;
            float obsH = Mathf.Max(GlobalPosition.Y, 15f);
            Ship nearestForTurret = null;
            float bestDistSq = float.MaxValue;

            foreach (var s in Ship.All)
            {
                if (s == null || !IsInstanceValid(s) || s.Sunk || s.Side == Side) continue;
                if (Sight.IsDeepSubmerged(s)) continue;
                float targetH = ShipVision.For(s)?.Settings?.Height ?? 12f;
                SightBy by = Sight.EvaluateOpticalOrIr(vRules, GlobalPosition, obsH, s.GlobalPosition, targetH, flirBase, 12000f, s);
                if (by == SightBy.None) continue;

                float d2 = GlobalPosition.DistanceSquaredTo(s.GlobalPosition);
                if (d2 < bestDistSq) { bestDistSq = d2; nearestForTurret = s; }

                var tr = TrackFiles.Find(Side, s);
                if (tr == null && s.GetNodeOrNull<RadarEcho>("RadarEcho") is { } re)
                {
                    var ret = new RadarReturn { Db = 28f, Range = Mathf.Sqrt(d2), CrossSection = 200f, Blocked = "" };
                    TrackFiles.Report(Side, re, ret, s.GlobalPosition, 45f, by == SightBy.Infrared ? "AN/AAS-44C FLIR" : "VISUAL", null, this);
                    tr = TrackFiles.Find(Side, s);
                }
                if (tr != null)
                {
                    tr.VisuallySighted = true;
                    tr.TrackQuality = Mathf.Max(tr.TrackQuality, 13);
                    Weapons.Doctrine.PidLedger.SyncFromSensors(Side, tr);
                }
            }

            if (_flirTurret != null && nearestForTurret != null)
            {
                Vector3 localDir = GlobalTransform.AffineInverse() * nearestForTurret.GlobalPosition;
                float yaw = Mathf.Atan2(-localDir.X, -localDir.Z);
                _flirTurret.Rotation = new Vector3(0f, yaw, 0f);
            }
        }
    }

    private void StepDoorGun(float dt)
    {
        // Step flying tracer rounds
        for (int i = _mgRounds.Count - 1; i >= 0; i--)
        {
            var r = _mgRounds[i];
            r.prev = r.pos;
            r.vel += Vector3.Down * 9.81f * dt;
            r.pos += r.vel * dt;
            r.t += dt;
            bool done = r.pos.Y <= 0f || r.t > 2.2f;
            if (!done && r.target != null && IsInstanceValid(r.target) && !r.target.Sunk)
            {
                Vector3 seg = r.pos - r.prev;
                float segLen = seg.Length();
                Vector3 segDir = segLen > 1e-4f ? seg / segLen : r.vel.Normalized();
                var probe = HullProbe.Ray(r.target, r.prev, segDir, Mathf.Max(segLen, 1f));
                if (probe.Ok)
                {
                    if (World != null && IsInstanceValid(World))
                        MgFx.Strike(World, probe.Point, probe.Normal);
                    Ships.Hulls.DamageSystem.Kinetic(r.target, probe.Point, MgSettings.Warhead);
                    ulong sid = r.target.GetInstanceId();
                    int holes = _mgHolesPerShip.GetValueOrDefault(sid);
                    if (holes < 18 && _rng.Randf() < 0.35f)
                    {
                        var spec = HoleSpec.Gun();
                        spec.Name = "bullet"; spec.DiameterMin = 0.03f; spec.DiameterMax = 0.06f; spec.RadialC = 1.6f;
                        spec.StreakMin = 0.3f; spec.StreakMax = 0.8f;
                        spec.Glow = 0f; spec.Fire = 0f; spec.Smoke = 0f; spec.FireDuration = 0f;
                        HoleDamage.Apply(r.target, probe, segDir, spec);
                        _mgHolesPerShip[sid] = holes + 1;
                    }
                    done = true;
                }
                else if (r.pos.DistanceTo(r.target.GlobalPosition + Vector3.Up * 3f) < Mathf.Max(r.target.Beam * 0.55f, 6f))
                {
                    if (World != null && IsInstanceValid(World))
                        MgFx.Strike(World, r.pos, Vector3.Up);
                    Ships.Hulls.DamageSystem.Kinetic(r.target, r.pos, MgSettings.Warhead);
                    done = true;
                }
            }
            if (done) _mgRounds.RemoveAt(i);
            else _mgRounds[i] = r;
        }
        if (_mgTracers != null && IsInstanceValid(_mgTracers))
            _mgTracers.Draw(_mgRounds.ConvertAll(r => (r.pos, r.vel)), MgSettings);

        if (!DoorGunAutoEngage || DoorGunRounds <= 0 || _mgMuzzle == null) return;
        _mgCooldown -= dt;
        if (_mgSfxCooldown > 0f) _mgSfxCooldown -= dt;
        var tgt = FindNearestHostileShip(Settings.DoorGunRange);
        if (tgt == null) return;

        // Train & elevate real M240D gun + animate door gunner
        Vector3 toTgt = (tgt.GlobalPosition + Vector3.Up * 3f) - _mgMuzzle.GlobalPosition;
        Vector3 localTgt = _doorGunMount.GlobalTransform.Basis.Inverse() * toTgt.Normalized();
        // Only fire on starboard arc (+X in helo space)
        if (localTgt.X < 0.15f) return;

        if (_mgTrain != null)
            _mgTrain.Rotation = new Vector3(0f, Mathf.Clamp(Mathf.Atan2(-localTgt.Z, localTgt.X), -0.95f, 0.95f), 0f);
        float elev = Mathf.Clamp(Mathf.Asin(Mathf.Clamp(localTgt.Y, -0.9f, 0.4f)), -0.85f, 0.35f);
        if (_mgElev != null)
            _mgElev.Rotation = new Vector3(elev, 0f, 0f);
        if (_doorGunner != null)
            _doorGunner.GunElev01 = Mathf.InverseLerp(-0.85f, 0.35f, elev);

        if (_mgCooldown <= 0f)
        {
            _mgCooldown = 0.11f;
            DoorGunRounds--;
            Vector3 spread = new Vector3(_rng.RandfRange(-0.018f, 0.018f), _rng.RandfRange(-0.015f, 0.015f), _rng.RandfRange(-0.018f, 0.018f));
            Vector3 shotVel = (toTgt.Normalized() + spread).Normalized() * 780f;
            _mgRounds.Add((_mgMuzzle.GlobalPosition, _mgMuzzle.GlobalPosition, shotVel, 0f, tgt));
            _doorGunner?.Recoil();
            if (_mgSfxCooldown <= 0f)
            {
                _mgSfxCooldown = 0.55f;
                Sfx.Play(World ?? this, Sfx.M240D, _mgMuzzle.GlobalPosition);
            }
        }
    }

    private void UpdateSonarCable()
    {
        if (_sonarCable == null) return;
        bool show = DippingSonarDeployed && State == HeloState.Airborne && GlobalPosition.Y <= Settings.DippingSonarMaxAlt + 8f;
        _sonarCable.Visible = show;
        if (show)
        {
            float len = Mathf.Max(GlobalPosition.Y, 1f);
            _sonarCable.Scale = new Vector3(1f, len, 1f);
            _sonarCable.Position = new Vector3(0f, -len * 0.5f, 0f);
        }
    }

    private Ship FindNearestHostileShip(float maxRange)
    {
        Ship best = null;
        float bestD = maxRange * maxRange;
        foreach (var sh in Ship.All)
        {
            if (sh == null || !IsInstanceValid(sh) || sh.Sunk || sh.Side == Side || sh.Side == Ships.Vision.VisionRules.NeutralSide) continue;
            // Never fire M240D door machine gun at submerged submarines!
            if (sh is Submarine sub && sub.CurrentDepthMeters > 4f) continue;
            float d2 = GlobalPosition.DistanceSquaredTo(sh.GlobalPosition);
            if (d2 < bestD) { bestD = d2; best = sh; }
        }
        return best;
    }

    private void PlayOneShot3D(string path, Vector3 pos, float db)
    {
        if (DisplayServer.GetName() == "headless" || !ResourceLoader.Exists(path)) return;
        var stream = ResourceLoader.Load<AudioStream>(path);
        if (stream == null) return;
        var p = new AudioStreamPlayer3D { Stream = stream, VolumeDb = db, MaxDistance = 4000f, UnitSize = 80f, GlobalPosition = pos };
        p.Finished += p.QueueFree;
        (World ?? GetTree()?.CurrentScene)?.AddChild(p);
        p.Play();
    }
}
