using System.Collections.Generic;
using Godot;
using NavalWargame.Water;
using NavalWargame.World;

namespace NavalWargame.Ships;

/// <summary>One recorded point of a ship's wake trail.</summary>
public struct TrailPoint
{
    public Vector3 P;
    public Vector3 Side;
    public float T;
    /// <summary>Distance the ship had travelled when this point was dropped (m).</summary>
    public float D;

    public TrailPoint(Vector3 p, Vector3 side, float t, float d)
    {
        P = p;
        Side = side;
        T = t;
        D = d;
    }
}

/// <summary>
/// Placeholder warship for the ocean prototype: procedural hull, steady course, buoyancy from the
/// ocean readback, and a recorded trail for the wake system. Real hulls will come from Blender.
/// </summary>
public partial class Ship : Node3D
{
    /// <summary>Every live ship currently in the scene tree (for sensors and seekers).</summary>
    public static readonly List<Ship> All = new();

    public override void _EnterTree() { if (!All.Contains(this)) All.Add(this); Sensors.Emcon.EmitterRegistry.Invalidate(); }
    public override void _ExitTree() { All.Remove(this); Sensors.Emcon.EmitterRegistry.Invalidate(); }

    [Export] public float Length = 150f;
    [Export] public float Beam = 20f;
    [Export] public float Draft = 7f;
    [Export] public float Speed = 11f;        // m/s (~21 kn)
    [Export] public float HeadingDeg;          // 0 = -Z (north), clockwise
    [Export] public Color HullColor = new(0.36f, 0.38f, 0.41f);
    /// <summary>Imported model (glb) to use instead of the placeholder hull; driven by a <see cref="ModelRig"/>.</summary>
    [Export] public string ModelPath = "";
    /// <summary>Folder of this class's turret/radar settings files (res://ships/mounts/&lt;class&gt;/). Empty = the folder
    /// named after the model's own folder (assets/ships/ddg51/ddg51.gltf -> res://ships/mounts/ddg51/).</summary>
    [Export] public string MountsDir = "";
    /// <summary>Hull plating: steel edges glow when holed, aluminium (LCS 2) slumps and beads.</summary>
    [Export] public Weapons.Damage.HullMetal Metal = Weapons.Damage.HullMetal.Steel;
    public ModelRig Rig { get; private set; }
    /// <summary>Ship database record to wear (res://ships/markings/ship_registry.json); empty = next free record of the class.</summary>
    [Export] public string RegistryId = "";
    /// <summary>Name and hull number from the ship database (null for ships without markings).</summary>
    public Markings.ShipRecord Record { get; private set; }
    public Markings.ShipMarkings Markings { get; private set; }
    /// <summary>"USS MUSTIN (DDG-89)", or the node name when the ship has no record.</summary>
    public string DisplayName => Record?.DisplayName ?? Name;
    /// <summary>Hull class file for the damage rules (res://ships/hulls/&lt;class&gt;/&lt;class&gt;_hull.tres); empty = visual damage only.</summary>
    [Export] public string HullClassPath = "";
    /// <summary>Damage state under the damage rules (null without a hull class).</summary>
    public Hulls.ShipDamage Damage { get; private set; }
    /// <summary>Set by the damage rules: how far the ship has settled from flooding or sinking (m), its trim from
    /// flooding (deg, positive = bow up), the share of ordered speed it can make, and whether it has gone under.</summary>
    public float DamageSettle, DamageTrimDeg;
    public float SpeedFactor = 1f;
    /// <summary>Fight-Hurt combat-degradation readouts (1.0 / healthy defaults when FightHurtRules.Enabled == false).</summary>
    public float RadarPowerFactor = 1f;
    public float VlsCadenceFactor = 1f;
    public bool AecmPowerAvailable = true;
    public float ListDeg;
    public bool FlightDeckLockedByList;
    public float GunListSpreadFactor = 1f;
    public float CookOffRisk01;
    public bool Sunk;
    private bool _lifeRaftsSpawned;

    public Ocean Ocean;
    public TerrainWorld Islands;
    /// <summary>Wake trail, newest first.</summary>
    public readonly List<TrailPoint> Trail = new();
    public float Time { get; private set; }
    /// <summary>Total distance travelled (m); Kelvin arm spread follows distance, not time.</summary>
    public float Odometer { get; private set; }
    /// <summary>Ordered speed; Speed eases toward it at Acceleration.</summary>
    public float TargetSpeed = float.NaN;
    /// <summary>Speed change rate for ships without a mobility file (m/s^2).</summary>
    [Export] public float Acceleration = 0.25f; // m/s^2
    /// <summary>Mobility file (res://ships/mobility/&lt;class&gt;_mobility.tres): top speed, acceleration, turn circle,
    /// sea-state penalty. Empty = the old fixed acceleration and no turning orders.</summary>
    [Export] public string MobilityPath = "";
    /// <summary>Handling rules running for this ship (null without a mobility file).</summary>
    public Mobility.ShipHandling Handling { get; private set; }
    /// <summary>Speed-cubed fuel tank &amp; endurance state for this ship.</summary>
    public Logistics.FuelState Fuel { get; private set; }
    /// <summary>Underway replenishment (UNREP) and Pier/Shipyard dock logistics controller.</summary>
    public Logistics.UnrepController Unrep { get; private set; }
    /// <summary>PESTO fleet readiness &amp; CASREP profile for this ship.</summary>
    public NavalWargame.Ships.Readiness.PestoState Readiness { get; private set; }
    private float _readinessRefreshTimer;
    public NavalWargame.Ships.Readiness.PestoState EnsureReadiness()
    {
        if (Readiness == null)
            Readiness = NavalWargame.Ships.Readiness.PestoState.GenerateForShip(this, NavalWargame.Ships.Readiness.PestoRules.Load());
        return Readiness;
    }
    /// <summary>Live USW sonar effectiveness factor from PESTO (1.0 when PESTO is disabled).</summary>
    public float UswSonarFactor => NavalWargame.Ships.Readiness.PestoRules.Load().Enabled && Readiness != null ? Readiness.UswSonarFactor : 1f;
    /// <summary>Live EW/ESM effectiveness factor from PESTO (1.0 when PESTO is disabled).</summary>
    public float EwEfficiencyFactor => NavalWargame.Ships.Readiness.PestoRules.Load().Enabled && Readiness != null ? Readiness.EwEfficiencyFactor : 1f;
    /// <summary>Live MOB-N handling responsiveness factor from PESTO (1.0 when PESTO is disabled).</summary>
    public float MobNHandlingFactor => NavalWargame.Ships.Readiness.PestoRules.Load().Enabled && Readiness != null ? Readiness.MobNHandlingFactor : 1f;
    /// <summary>Active CWC OPTASK autonomous mission executor, if assigned.</summary>
    public Orders.OptaskExecutor Optask => Orders.OptaskExecutor.Find(this);
    /// <summary>Assigns a standing CWC OPTASK mission to this ship (creating an OptaskExecutor if needed).</summary>
    public Orders.OptaskExecutor AssignOptask(Orders.OptaskOrder order)
    {
        var ex = Orders.OptaskExecutor.For(this);
        ex?.Assign(order);
        return ex;
    }
    /// <summary>Side the ship fights for. The player's side is <see cref="Vision.VisionRules.PlayerSide"/> (0 by default).</summary>
    [Export] public int Side;
    /// <summary>Vision file (res://ships/vision/classes/&lt;class&gt;_vision.tres): what the ship sees and how easily it is
    /// seen (fog of war). Empty = always drawn, and it gives its side no vision.</summary>
    [Export] public string VisionPath = "";
    /// <summary>Radar file (res://sensors/radar/classes/&lt;class&gt;_radar.tres): the class's radars and its echo (radar
    /// track files). Empty = no radar and invisible to radar.</summary>
    [Export] public string RadarPath = "";
    /// <summary>Passive ESM settings file (res://sensors/esm/sets/*.tres); empty = auto-fitted on DDG-51/LCS-2.</summary>
    [Export] public string EsmPath = "";
    /// <summary>Link 16 override: null = use Link16Rules.DefaultShipsEquipped.</summary>
    public bool? Link16Equipped;
    /// <summary>Whether Link 16 is currently switched on for this ship (can still be knocked out by battle damage).</summary>
    public bool Link16Enabled = true;
    /// <summary>Set by the fog of war: how much of the ship is drawn (0 hidden to 1). Its wake follows.</summary>
    public float Shown = 1f;
    /// <summary>Heading now (deg, 0 = north, clockwise).</summary>
    public float CurrentHeadingDeg => Mathf.Wrap(-Mathf.RadToDeg(Rotation.Y), 0f, 360f);
    /// <summary>Live yaw turn rate (deg/s) for evasive maneuvering impact on incoming missile accuracy.</summary>
    public float CurrentTurnRateDegPerSec { get; private set; }

    /// <summary>Maximum calm-water speed in knots (from mobility file, or 32 kn fallback).</summary>
    public float MaxSpeedKnots => Handling?.S?.TopSpeed ?? 32f;
    /// <summary>Maximum attainable speed in current sea state (m/s).</summary>
    public float MaxSpeedMs => Handling?.S?.TopSpeedMs(Conditions.SeaState) ?? MaxSpeedKnots * Mobility.MobilitySettings.Knot;
    /// <summary>Current ordered speed in knots.</summary>
    public float OrderedSpeedKnots => (float.IsNaN(TargetSpeed) ? Speed : TargetSpeed) / Mobility.MobilitySettings.Knot;
    /// <summary>Orders a new speed in knots, clamped to this ship's top speed (or 0 kn if empty under EnforceFuelAndAmmo).</summary>
    public void OrderSpeedKnots(float knots)
    {
        if (Logistics.LogisticsRules.Load().EnforceFuelAndAmmo && Fuel != null && Fuel.IsEmpty)
            knots = 0f;
        TargetSpeed = Mathf.Clamp(knots, 0f, MaxSpeedKnots) * Mobility.MobilitySettings.Knot;
    }

    /// <summary>Override for gas-turbine propulsion audio (null = auto-enabled for DDG-51 and LCS hulls).</summary>
    public bool? GasTurbineOverride;
    public bool HasGasTurbine => GasTurbineOverride ?? (
        ModelPath.Contains("ddg51", System.StringComparison.OrdinalIgnoreCase) ||
        ModelPath.Contains("lcs2", System.StringComparison.OrdinalIgnoreCase));
    private AudioStreamPlayer3D _turbineAudio;
    private float _turbinePitch = 1f;
    // Staggered, speed-first collision avoidance state
    private float _avoidTimer = -1f;
    private float _cachedAvoidSteerDeg;
    private float _cachedAvoidSpeedFactor = 1f;
    private float _smoothAvoidSpeedFactor = 1f;
    /// <summary>Current collision-avoidance speed share (1 = not yielding); read-only, for test readouts.</summary>
    public float AvoidSpeedShare => _smoothAvoidSpeedFactor;

    /// <summary>Orders a new heading (deg); the ship turns to it under its handling rules. Needs a mobility file.</summary>
    public void OrderHeading(float deg)
    {
        if (Handling == null) return;
        Handling.OrderedHeadingDeg = Mathf.Wrap(deg, 0f, 360f);
    }

    /// <summary>Orders a rudder angle (-1 full port to 1 full starboard) and drops any heading order. Needs a mobility file.</summary>
    public void OrderRudder(float rudder)
    {
        if (Handling == null) return;
        Handling.OrderedHeadingDeg = float.NaN;
        Handling.Rudder = Mathf.Clamp(rudder, -1f, 1f);
    }

    // ---- RTS Move (queued waypoints), Combat Patrol Box, & Formation orders ----
    public readonly List<Vector3> MoveWaypoints = new();
    public Vector3? MoveTarget => MoveWaypoints.Count > 0 ? MoveWaypoints[0] : null;
    public Rect2? PatrolBox { get; private set; }
    public Vector3[] PatrolCorners { get; private set; }
    public int PatrolIndex { get; private set; }
    public Orders.FormationGroup Formation;
    public Vector3? FormationStationWorld => Formation?.WorldStationFor(this);
    /// <summary>Embarked helicopters assigned to this ship's hangar / flight deck (LCS-2, DDG-51).</summary>
    public readonly List<Aircraft.Helicopter> EmbarkedHelos = new();

    public string MissionStatus =>
        Formation != null ? $"FORMATION ({Formation.Name})"
        : PatrolBox.HasValue ? "PATROL BOX"
        : MoveWaypoints.Count > 1 ? $"TRANSITING ({MoveWaypoints.Count} WPs)"
        : MoveWaypoints.Count == 1 ? "TRANSITING"
        : Speed > 0.5f ? "CRUISING"
        : "ALL STOP";

    public void LeaveFormation() => Formation?.RemoveShip(this);

    public void ClearIndividualMoveOrders()
    {
        MoveWaypoints.Clear();
        PatrolBox = null;
        PatrolCorners = null;
    }

    /// <summary>Orders this ship to station alongside a friendly <see cref="Logistics.ClfShip"/> and conduct UNREP.</summary>
    public bool OrderUnrep(Logistics.ClfShip clf) => Unrep != null && Unrep.BeginUnrep(clf);

    /// <summary>Orders this ship to transit to and moor at a friendly <see cref="World.Theater.TheaterSite"/> Pier or Shipyard.</summary>
    public void OrderDockAt(World.Theater.TheaterSite site)
    {
        if (site == null) return;
        OrderMoveTo(site.DockWorldPos);
        if (Unrep != null) Unrep.DockTargetSite = site;
    }

    /// <summary>RTS Move Order: replace movement queue and steer smoothly to <paramref name="seaPos"/>.</summary>
    public void OrderMoveTo(Vector3 seaPos)
    {
        Optask?.NotifyCommanderOverride("move order");
        Unrep?.CancelAutoStation("move order");
        if (Unrep != null) Unrep.DockTargetSite = null;
        LeaveFormation();
        PatrolBox = null;
        PatrolCorners = null;
        MoveWaypoints.Clear();
        MoveWaypoints.Add(seaPos with { Y = 0f });
        if (float.IsNaN(TargetSpeed) || TargetSpeed < 4f)
            TargetSpeed = Mathf.Max(Speed, Orders.RtsOrderRules.Load().TransitSpeed);
    }

    /// <summary>Shift+Right-Click Move Waypoint: append <paramref name="seaPos"/> to the movement sequence.</summary>
    public void AppendMoveWaypoint(Vector3 seaPos)
    {
        Optask?.NotifyCommanderOverride("waypoint order");
        Unrep?.CancelAutoStation("waypoint order");
        if (Unrep != null) Unrep.DockTargetSite = null;
        LeaveFormation();
        PatrolBox = null;
        PatrolCorners = null;
        MoveWaypoints.Add(seaPos with { Y = 0f });
        if (float.IsNaN(TargetSpeed) || TargetSpeed < 4f)
            TargetSpeed = Mathf.Max(Speed, Orders.RtsOrderRules.Load().TransitSpeed);
    }

    /// <summary>RTS Combat Patrol Box: transit to the box spanned by two sea corners and patrol its perimeter.</summary>
    public void OrderPatrolBox(Vector3 cornerA, Vector3 cornerB)
    {
        Optask?.NotifyCommanderOverride("patrol order");
        Unrep?.CancelAutoStation("patrol order");
        if (Unrep != null) Unrep.DockTargetSite = null;
        LeaveFormation();
        var rules = Orders.RtsOrderRules.Load();
        float minX = Mathf.Min(cornerA.X, cornerB.X);
        float maxX = Mathf.Max(cornerA.X, cornerB.X);
        float minZ = Mathf.Min(cornerA.Z, cornerB.Z);
        float maxZ = Mathf.Max(cornerA.Z, cornerB.Z);
        float minSide = rules.MinPatrolBoxSize;
        if (maxX - minX < minSide) { float cx = 0.5f * (minX + maxX); minX = cx - minSide * 0.5f; maxX = cx + minSide * 0.5f; }
        if (maxZ - minZ < minSide) { float cz = 0.5f * (minZ + maxZ); minZ = cz - minSide * 0.5f; maxZ = cz + minSide * 0.5f; }

        PatrolBox = new Rect2(minX, minZ, maxX - minX, maxZ - minZ);
        float ix = Mathf.Min(rules.PatrolCornerInset, (maxX - minX) * 0.15f);
        float iz = Mathf.Min(rules.PatrolCornerInset, (maxZ - minZ) * 0.15f);
        PatrolCorners = new[]
        {
            new Vector3(minX + ix, 0f, minZ + iz),
            new Vector3(maxX - ix, 0f, minZ + iz),
            new Vector3(maxX - ix, 0f, maxZ - iz),
            new Vector3(minX + ix, 0f, maxZ - iz),
        };
        Vector3 flat = GlobalPosition with { Y = 0f };
        int best = 0;
        float bestD = float.MaxValue;
        for (int i = 0; i < PatrolCorners.Length; i++)
        {
            float d = flat.DistanceSquaredTo(PatrolCorners[i]);
            if (d < bestD) { bestD = d; best = i; }
        }
        PatrolIndex = best;
        MoveWaypoints.Clear();
        if (float.IsNaN(TargetSpeed) || TargetSpeed < 4f)
            TargetSpeed = Mathf.Max(Speed, rules.PatrolSpeed);
    }

    public void ClearOrders()
    {
        Optask?.NotifyCommanderOverride("orders cleared");
        Unrep?.CancelAutoStation("orders cleared");
        if (Unrep != null) Unrep.DockTargetSite = null;
        LeaveFormation();
        ClearIndividualMoveOrders();
    }
    /// <summary>How far the stem is below the local water surface (m, positive = immersed).</summary>
    public float StemImmersion { get; private set; }
    /// <summary>Rate the stem is plunging into the water (m/s, positive = going deeper).</summary>
    public float StemPlungeSpeed { get; private set; }
    /// <summary>Visual (wave-following) heave and pitch, for effects attached to the hull.</summary>
    public float Heave => _heave;
    public float Pitch => _pitch;
    private readonly Queue<(float t, float v)> _immHistory = new();
    /// <summary>Water surface height at the stem (m), from the ocean readback.</summary>
    public float StemWater { get; private set; }

    private static float Slope(Queue<(float t, float v)> samples)
    {
        int n = samples.Count;
        if (n < 3) return 0f;
        float mt = 0f, mv = 0f;
        foreach (var s in samples) { mt += s.t; mv += s.v; }
        mt /= n; mv /= n;
        float num = 0f, den = 0f;
        foreach (var s in samples) { num += (s.t - mt) * (s.v - mv); den += (s.t - mt) * (s.t - mt); }
        return den > 1e-6f ? num / den : 0f;
    }
    public ShipSpray Spray { get; private set; }

    /// <summary>Distance between wake trail points (m) and how long a point lives (s). Small fast craft (planing
    /// craft) drop points closer so their thin wake follows a tight turn.</summary>
    protected virtual float TrailSpacing => 6f;
    protected virtual float TrailLifetime => 100f;
    /// <summary>False for craft that make their own spray (planing craft): no ship-sized bow splash or rooster tail.</summary>
    protected virtual bool UsesShipSpray => true;

    private Vector3 _lastDrop = Vector3.Inf;
    private float _heave, _pitch, _roll;
    protected Node3D _visual;
    /// <summary>Node holding the ship's model (heave, pitch and damage settle are applied to it).</summary>
    public Node3D Visual => _visual;

    public override void _Ready()
    {
        PartDamage.ShipPartDamage.Hook();      // parts come off near blasts (ships/damage)
        _visual = new Node3D();
        AddChild(_visual);
        if (ModelPath != "" && GD.Load<PackedScene>(ModelPath) is PackedScene ps)
        {
            var model = ps.Instantiate<Node3D>();
            _visual.AddChild(model);
            Rig = new ModelRig { Model = model, Ship = this, MountsDir = ResolveMountsDir() };
            AddChild(Rig);
            if (ModelPath.Contains("cargo_ship", System.StringComparison.OrdinalIgnoreCase))
                CargoContainerStack.Attach(this, model);
            string cls = ModelPath.GetBaseDir().GetFile();
            Markings = Ships.Markings.ShipMarkings.Attach(this, model, cls);
            if (Markings != null) ApplyRegistryRecord(Ships.Markings.ShipRegistry.Claim(this, cls));
        }
        else
            BuildVisual();
        Rotation = new Vector3(0f, -Mathf.DegToRad(HeadingDeg), 0f);
        if (Mobility.MobilitySettings.Load(MobilityPath) is { } mob)
            Handling = new Mobility.ShipHandling(mob) { HeadingDeg = HeadingDeg, Speed = Speed };
        if (UsesShipSpray)
        {
            Spray = new ShipSpray { Ship = this };
            AddChild(Spray);
        }
        if (Vision.VisionSettings.Load(VisionPath) is { } vis)
            AddChild(new Vision.ShipVision { Ship = this, Settings = vis, Name = "Vision" });
        Sensors.Emcon.EmconController.For(this);
        if (Sensors.Radar.RadarFit.Load(RadarPath) is { } radarFit)
        {
            if (radarFit.EchoSettings is { } echo) Sensors.Radar.RadarEcho.Attach(this, echo, this);
            if (System.Linq.Enumerable.Any(radarFit.Mounts()))
                AddChild(new Sensors.Radar.ShipRadar { Ship = this, Fit = radarFit, Name = "Radar" });
        }
        string esmPath = !string.IsNullOrEmpty(EsmPath)
            ? EsmPath
            : (ModelPath.Contains("ddg51", System.StringComparison.OrdinalIgnoreCase)
               || ModelPath.Contains("lcs2", System.StringComparison.OrdinalIgnoreCase)
               || ModelPath.Contains("lha", System.StringComparison.OrdinalIgnoreCase)
               || ModelPath.Contains("renhai", System.StringComparison.OrdinalIgnoreCase)
               || ModelPath.Contains("luyang3", System.StringComparison.OrdinalIgnoreCase))
                ? Sensors.Esm.EsmSettings.Slq32Path
                : "";
        if (!string.IsNullOrEmpty(esmPath) && GetNodeOrNull<Sensors.Esm.ShipEsm>("Esm") == null)
            AddChild(new Sensors.Esm.ShipEsm { Ship = this, SettingsPath = esmPath, Name = "Esm" });
        if (Hulls.HullClassSettings.Load(HullClassPath) is { } hull)
        {
            Damage = new Hulls.ShipDamage { Ship = this, Hull = hull, Name = "Damage" };
            AddChild(Damage);
        }
        SetupGasTurbineAudio();
        SetupDefaultSonar();
        Fuel = Logistics.FuelState.CreateFor(this);
        Unrep = Logistics.UnrepController.For(this);
        Readiness = NavalWargame.Ships.Readiness.PestoState.GenerateForShip(this, NavalWargame.Ships.Readiness.PestoRules.Load());
    }

    private void SetupDefaultSonar()
    {
        if (GetNodeOrNull<Sensors.Sonar.SonarEcho>("SonarEcho") == null)
        {
            var echo = new Sensors.Sonar.SonarEcho
            {
                Name = "SonarEcho",
                Body = this,
                IsSubmarine = false,
                BaseNoiseDb = Length > 100f ? 130f : Length > 50f ? 124f : 116f,
                NoisePerKnotDb = 1.25f,
                QuietSpeedKnots = 5f,
                BaseTargetStrengthDb = Length > 100f ? 16f : 10f,
            };
            AddChild(echo);
        }
        // DDG-51 destroyers carry AN/SQS-53C bow hull sonar for ASW!
        if (ModelPath.Contains("ddg51", System.StringComparison.OrdinalIgnoreCase) && GetNodeOrNull<Sensors.Sonar.SonarSensor>("SonarSensor") == null)
        {
            AddChild(new Sensors.Sonar.SonarSensor
            {
                Name = "SonarSensor",
                OwnerShip = this,
                SettingsPath = "res://sensors/sonar/sets/sqs53c.tres",
                PassiveEnabled = true,
                ActiveEnabled = false,
            });
        }
        // Modular Mk 53 Nulka DLS twin launchers on DDG-51 and LCS-2!
        if ((ModelPath.Contains("ddg51", System.StringComparison.OrdinalIgnoreCase)
             || ModelPath.Contains("lcs2", System.StringComparison.OrdinalIgnoreCase))
            && GetNodeOrNull<Weapons.Nulka.NulkaLauncher>("NulkaLauncher") == null)
        {
            AddChild(new Weapons.Nulka.NulkaLauncher
            {
                Name = "NulkaLauncher",
                Ship = this,
                World = GetParent(),
            });
        }
    }

    private void SetupGasTurbineAudio()
    {
        if (DisplayServer.GetName() == "headless" || !HasGasTurbine) return;
        var s = World.Audio.AmbientAudioSettings.Load();
        if (string.IsNullOrEmpty(s.GasTurbineSound) || !ResourceLoader.Exists(s.GasTurbineSound)) return;
        var stream = ResourceLoader.Load<AudioStream>(s.GasTurbineSound);
        if (stream == null) return;
        if (stream is AudioStreamMP3 mp3) mp3.Loop = true;
        else if (stream is AudioStreamOggVorbis ogg) ogg.Loop = true;

        _turbineAudio = new AudioStreamPlayer3D
        {
            Name = "GasTurbineAudio",
            Stream = stream,
            Position = new Vector3(0f, 6f, 0f),
            AttenuationModel = AudioStreamPlayer3D.AttenuationModelEnum.InverseDistance,
            UnitSize = s.GasTurbineUnitSize,
            MaxDistance = s.GasTurbineMaxDistance,
            VolumeDb = s.GasTurbineDb,
            PitchScale = s.GasTurbineMinPitch,
            Bus = "Master",
        };
        AddChild(_turbineAudio);
        _turbinePitch = s.GasTurbineMinPitch;
        _turbineAudio.Play();
    }

    private void UpdateGasTurbineAudio(float dt)
    {
        if (_turbineAudio == null || !IsInstanceValid(_turbineAudio)) return;
        var s = World.Audio.AmbientAudioSettings.Load();
        if (!s.Enabled || Sunk)
        {
            if (!_turbineAudio.StreamPaused) _turbineAudio.StreamPaused = true;
            return;
        }
        if (_turbineAudio.StreamPaused) _turbineAudio.StreamPaused = false;
        else if (!_turbineAudio.Playing) _turbineAudio.Play();

        float refMax = Mathf.Max(Handling?.S != null ? MaxSpeedMs : s.GasTurbineRefSpeed, 4f);
        float frac = Mathf.Clamp(Speed / refMax, 0f, 1.15f);
        float targetPitch = Mathf.Lerp(s.GasTurbineMinPitch, s.GasTurbineMaxPitch, Mathf.Clamp(frac, 0f, 1f));
        _turbinePitch = Mathf.Lerp(_turbinePitch, targetPitch, 1f - Mathf.Exp(-dt * 3.5f));
        _turbineAudio.PitchScale = Mathf.Clamp(_turbinePitch, 0.3f, 2.5f);
        _turbineAudio.VolumeDb = s.GasTurbineDb + frac * s.GasTurbineThrottleDbBoost;
        _turbineAudio.MaxDistance = s.GasTurbineMaxDistance;
        _turbineAudio.UnitSize = s.GasTurbineUnitSize;
    }

    public Vector3 Forward => -GlobalTransform.Basis.Z;

    /// <summary>Wears a ship database record (repaints hull number and name). Use ShipRegistry.Assign to switch records.</summary>
    public void ApplyRegistryRecord(Markings.ShipRecord rec)
    {
        Record = rec;
        if (rec != null) RegistryId = rec.Id;
        Markings?.SetRecord(rec);
    }

    private string ResolveMountsDir()
    {
        if (!string.IsNullOrEmpty(MountsDir)) return MountsDir;
        string cls = ModelPath.GetBaseDir().GetFile();   // res://assets/ships/ddg51/ddg51.gltf -> "ddg51"
        return string.IsNullOrEmpty(cls) ? "" : $"res://ships/mounts/{cls}/";
    }

    /// <summary>Fills the trail as if the ship had already been steaming for this long.</summary>
    public void Prewarm(float seconds)
    {
        Vector3 fwd = Forward;
        Vector3 side = fwd.Cross(Vector3.Up).Normalized();
        for (float t = -seconds; t < 0f; t += TrailSpacing / Speed)
        {
            Vector3 p = GlobalPosition + fwd * (t * Speed) - fwd * Length * 0.45f;
            Trail.Insert(0, new TrailPoint(new Vector3(p.X, 0f, p.Z), side, t, t * Speed));
        }
        _lastDrop = Trail[0].P;
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        Time += dt;
        if (Sunk && !_lifeRaftsSpawned)
            SpawnLifeRaftsIfNeeded();
        var pestoRules = NavalWargame.Ships.Readiness.PestoRules.Load();
        if (Readiness != null)
        {
            if (pestoRules.Enabled)
                Readiness.StepLifecycle(dt, this, pestoRules);
            _readinessRefreshTimer -= dt;
            if (_readinessRefreshTimer <= 0f)
            {
                _readinessRefreshTimer = 1.0f;
                Readiness.RefreshFromShip(this, pestoRules);
            }
            if (pestoRules.Enabled && Damage == null)
            {
                SpeedFactor = Readiness.CasrepSpeedCap;
                RadarPowerFactor = Readiness.CasrepRadarPowerCap;
                VlsCadenceFactor = Mathf.Clamp(Readiness.AwCadenceFactor * Readiness.CasrepVlsCadenceMult, 0.25f, 1.10f);
                GunListSpreadFactor = Readiness.SuwGunSpreadFactor;
                FlightDeckLockedByList = Readiness.CasrepFlightDeckLocked;
            }
        }
        if (float.IsNaN(TargetSpeed)) TargetSpeed = Speed;
        StepOrders(dt);
        var logRules = Logistics.LogisticsRules.Load();
        if (!Sunk && logRules.EnforceFuelAndAmmo)
            Fuel?.Step(dt, Speed / Mobility.MobilitySettings.Knot);
        bool fuelDry = logRules.EnforceFuelAndAmmo && Fuel != null && Fuel.IsEmpty;
        if (fuelDry) TargetSpeed = 0f;
        float moveFactor = fuelDry ? 0f : SpeedFactor;
        if (Handling != null)
        {
            // Speed and heading may also be set from outside (test scenes, island steering): pick them up, then step the rules.
            Handling.Speed = Speed;
            float prevHdg = CurrentHeadingDeg;
            Handling.HeadingDeg = prevHdg;
            Handling.OrderedSpeed = fuelDry ? 0f : TargetSpeed * _smoothAvoidSpeedFactor;
            Handling.Step(dt, Conditions.SeaState, moveFactor);
            Speed = Handling.Speed;
            float turnAuth = Hulls.ShipSystemEffects.TurnAuthorityFactor(this) * MobNHandlingFactor;
            float dHdg = Mathf.PosMod(Handling.HeadingDeg - prevHdg + 180f, 360f) - 180f;
            if (turnAuth < 0.999f)
            {
                dHdg *= turnAuth;
                Handling.HeadingDeg = Mathf.PosMod(prevHdg + dHdg, 360f);
            }
            if (dt > 1e-4f) CurrentTurnRateDegPerSec = Mathf.Abs(dHdg) / dt;
            Rotation = new Vector3(0f, -Mathf.DegToRad(Handling.HeadingDeg), 0f);
        }
        else
            Speed = Mathf.MoveToward(Speed, (fuelDry ? 0f : TargetSpeed * _smoothAvoidSpeedFactor) * Mathf.Clamp(moveFactor, 0f, 1f), Acceleration * dt);
        Odometer += Speed * dt;
        Steer(dt);
        Vector3 pos = GlobalPosition + Forward * Speed * dt;
        GlobalPosition = new Vector3(pos.X, 0f, pos.Z);
        UpdateTrail();
        UpdateBuoyancy(dt);
        UpdateGasTurbineAudio(dt);
    }

    private void StepOrders(float dt)
    {
        if (Sunk) return;
        var rts = Orders.RtsOrderRules.Load();
        var fr = Orders.FormationRules.Load();
        Vector3 flat = GlobalPosition with { Y = 0f };

        // Staggered periodic collision-risk check for ALL moving ships (runs at staggered intervals, never all at once)
        StepStaggeredCollisionAvoidance(dt, fr);

        if (Unrep != null && Unrep.IsStationKeeping)
        {
            Unrep.StepOrders(dt);
            return;
        }

        // 1. Formation station-keeping (best speed: speed up or slow down while turning, with collision avoidance)
        if (Formation != null)
        {
            Formation.StepOnce(dt, Engine.GetProcessFrames());
            if (Formation == null) return;
            Vector3 station = Formation.WorldStationFor(this);
            Vector3 to = station - flat;
            float dist = to.Length();
            float desiredHdg;
            float desiredSpd;

            if (dist <= fr.StationLockRadius)
            {
                desiredHdg = Formation.CourseDeg;
                desiredSpd = Formation.SpeedMs;
            }
            else
            {
                float along = to.Dot(Formation.Forward);
                float cross = to.Dot(Formation.Right);
                float leadDist = Mathf.Clamp(dist * 0.45f, 0f, Formation.SpeedMs * fr.StationLeadTime);
                Vector3 aim = (station + Formation.Forward * leadDist) - flat;
                desiredHdg = aim.LengthSquared() > 1f
                    ? Mathf.PosMod(Mathf.RadToDeg(Mathf.Atan2(aim.X, -aim.Z)), 360f)
                    : Formation.CourseDeg;

                if (along < -40f && Mathf.Abs(cross) < 350f && Formation.SpeedMs > 1f)
                {
                    // Station is behind us: slow down smoothly so our slot catches up while we turn into it
                    desiredSpd = Mathf.Clamp(Formation.SpeedMs + along * fr.CatchUpGain, Formation.SpeedMs * fr.MinSlowdownShare, MaxSpeedMs);
                }
                else
                {
                    // Station is ahead or abeam: make best speed to get on station promptly
                    float baseSpd = Mathf.Max(Formation.SpeedMs, 4f);
                    desiredSpd = Mathf.Clamp(baseSpd + dist * fr.CatchUpGain, baseSpd, MaxSpeedMs);
                }
            }

            TargetSpeed = desiredSpd;
            ApplyDesiredHeading(Mathf.PosMod(desiredHdg + _cachedAvoidSteerDeg, 360f), rts, dt);
            return;
        }

        if (PatrolCorners == null && MoveWaypoints.Count == 0)
        {
            // Even when cruising steadily without waypoints, apply gentle secondary steer if a crossing ship is very close
            if (Mathf.Abs(_cachedAvoidSteerDeg) > 0.5f && Speed > 1f)
                ApplyDesiredHeading(Mathf.PosMod(CurrentHeadingDeg + _cachedAvoidSteerDeg, 360f), rts, dt);
            return;
        }
        Vector3? dest = null;
        if (PatrolCorners != null && PatrolCorners.Length > 0)
        {
            if (flat.DistanceTo(PatrolCorners[PatrolIndex]) < rts.PatrolCornerRadius)
                PatrolIndex = (PatrolIndex + 1) % PatrolCorners.Length;
            dest = PatrolCorners[PatrolIndex];
        }
        else if (MoveWaypoints.Count > 0)
        {
            Vector3 mt = MoveWaypoints[0];
            if (flat.DistanceTo(mt) < rts.ArrivalRadius)
            {
                MoveWaypoints.RemoveAt(0);
                if (MoveWaypoints.Count == 0)
                {
                    if (rts.StopOnArrival) TargetSpeed = 0f;
                    return;
                }
                mt = MoveWaypoints[0];
            }
            dest = mt;
        }
        if (dest is not Vector3 d) return;
        Vector3 toDest = d - flat;
        if (toDest.LengthSquared() < 1f) return;
        float desired = Mathf.PosMod(Mathf.RadToDeg(Mathf.Atan2(toDest.X, -toDest.Z)), 360f);
        ApplyDesiredHeading(Mathf.PosMod(desired + _cachedAvoidSteerDeg, 360f), rts, dt);
    }

    private void ApplyDesiredHeading(float desired, Orders.RtsOrderRules rts, float dt)
    {
        if (Handling != null)
            OrderHeading(desired);
        else
        {
            float err = Mathf.PosMod(desired - CurrentHeadingDeg + 180f, 360f) - 180f;
            float turn = rts.FallbackTurnRate * Hulls.ShipSystemEffects.TurnAuthorityFactor(this) * dt;
            float step = Mathf.Clamp(err, -turn, turn);
            Rotation = new Vector3(0f, -Mathf.DegToRad(CurrentHeadingDeg + step), 0f);
        }
    }

    /// <summary>Intended horizontal velocity (toward formation station, move waypoint, or current course).</summary>
    private Vector3 IntendedVelocity()
    {
        float spd = float.IsNaN(TargetSpeed) ? Speed : Mathf.Max(TargetSpeed, Speed);
        Vector3 flat = GlobalPosition with { Y = 0f };
        Vector3? goal = Formation != null ? Formation.WorldStationFor(this)
            : MoveWaypoints.Count > 0 ? MoveWaypoints[0]
            : PatrolCorners != null && PatrolCorners.Length > 0 ? PatrolCorners[PatrolIndex]
            : null;
        if (goal is Vector3 g)
        {
            Vector3 d = (g with { Y = 0f }) - flat;
            if (d.LengthSquared() > 2500f) return d.Normalized() * Mathf.Max(spd, 2f);
        }
        return Forward * spd;
    }

    /// <summary>
    /// Staggered, speed-first CPA collision check. Each ship checks on its own staggered phase every
    /// <see cref="Orders.FormationRules.AvoidanceCheckInterval"/> seconds so ships never all check on the same frame.
    /// Primarily adjusts speed gently to let crossing ships pass cleanly, speeding back up once danger is past.
    /// </summary>
    private void StepStaggeredCollisionAvoidance(float dt, Orders.FormationRules fr)
    {
        float interval = Mathf.Max(fr.AvoidanceCheckInterval, 0.1f);
        if (_avoidTimer < 0f)
        {
            // Deterministic per-ship phase stagger across [0, interval)
            _avoidTimer = ((GetInstanceId() % 97UL) / 97f) * interval;
        }
        _avoidTimer -= dt;
        if (_avoidTimer <= 0f)
        {
            _avoidTimer += interval;
            EvaluateCollisionRisk(fr, out _cachedAvoidSteerDeg, out _cachedAvoidSpeedFactor);
        }
        // Smoothly ease speed down when yielding and back up to 1.0 when danger is past
        float rate = _cachedAvoidSpeedFactor < _smoothAvoidSpeedFactor ? 3.2f : 1.8f;
        _smoothAvoidSpeedFactor = Mathf.Lerp(_smoothAvoidSpeedFactor, _cachedAvoidSpeedFactor, 1f - Mathf.Exp(-dt * rate));
    }

    /// <summary>Clearance this hull keeps from another; small fast craft override it (a fleet-size radius made a
    /// jet ski swarm yield to itself at a third of its speed).</summary>
    protected virtual float AvoidanceRadiusFor(Orders.FormationRules fr, Ship other) => fr.AvoidanceRadius;

    private void EvaluateCollisionRisk(Orders.FormationRules fr, out float steerOffset, out float speedFactor)
    {
        steerOffset = 0f;
        speedFactor = 1f;
        if (Speed < 0.5f && (float.IsNaN(TargetSpeed) || TargetSpeed < 0.5f)) return;

        Vector3 myPos = GlobalPosition with { Y = 0f };
        Vector3 myVel = IntendedVelocity();
        float bestThreat = 0f;

        foreach (var other in All)
        {
            if (other == null || other == this || !IsInstanceValid(other) || other.Sunk) continue;
            if (IsUnrepPairedWith(other)) continue;
            Vector3 relPos = (other.GlobalPosition with { Y = 0f }) - myPos;
            float dist = relPos.Length();
            float safeR = Mathf.Max(AvoidanceRadiusFor(fr, other), (Length + other.Length) * 1.15f);
            if (dist > safeR * 3.5f || dist < 1f) continue;

            // Check both current and intended paths so ships notice a nearby ship heading to its new station
            Vector3 otherVel = other.IntendedVelocity();
            Vector3 relVel = myVel - otherVel;
            float relVel2 = relVel.LengthSquared();
            float tCpa = relVel2 > 0.25f ? Mathf.Clamp(relPos.Dot(relVel) / relVel2, 0f, fr.AvoidanceLookahead) : 0f;
            float cpaDist = (relPos - relVel * tCpa).Length();
            float minClear = Mathf.Min(dist, cpaDist);
            if (minClear >= safeR) continue;

            float threat = 1f - minClear / safeR;
            float otherBrg = Mathf.PosMod(Mathf.RadToDeg(Mathf.Atan2(relPos.X, -relPos.Z)), 360f);
            float relBrg = Mathf.PosMod(otherBrg - CurrentHeadingDeg + 180f, 360f) - 180f;

            // Ignore ships safely astern
            if (Mathf.Abs(relBrg) > 105f && dist > safeR * 0.65f) continue;

            // COLREGS give-way bias: vessel with threat on starboard (relBrg >= -10°) yields primarily via speed;
            // vessel with threat on port only yields gently if threat is urgent or right across the bow
            bool giveWay = relBrg >= -10f || (Mathf.Abs(relBrg) < 35f && dist < fr.YieldDistance);
            if (giveWay)
            {
                float targetYield = Mathf.Lerp(0.85f, fr.AvoidanceSpeedYield, Mathf.Clamp(threat * 1.25f, 0f, 1f));
                if (Mathf.Abs(relBrg) < 40f && dist < fr.YieldDistance)
                    targetYield = Mathf.Min(targetYield, Mathf.Clamp((dist - Length * 0.9f) / Mathf.Max(fr.YieldDistance - Length * 0.9f, 40f), 0.25f, 0.85f));
                speedFactor = Mathf.Min(speedFactor, targetYield);
            }
            else if (threat > 0.55f)
            {
                // Stand-on ship makes only a mild speed adjustment if very close
                speedFactor = Mathf.Min(speedFactor, Mathf.Lerp(0.95f, 0.72f, (threat - 0.55f) / 0.45f));
            }

            // Secondary gentle rudder bias only when separation is tight (speed change does the main work)
            if (threat > 0.45f && threat > bestThreat)
            {
                bestThreat = threat;
                float turnDir = Mathf.Abs(relBrg) < 12f ? 1f : (relBrg >= 0f ? -1f : 1f);
                steerOffset = turnDir * fr.AvoidanceMaxTurnDeg * Mathf.Clamp((threat - 0.45f) / 0.55f, 0.15f, 1f);
            }
        }
    }

    private bool IsUnrepPairedWith(Ship other) =>
        (Unrep?.TargetClf?.Ship == other) || (other?.Unrep?.TargetClf?.Ship == this);

    private void Steer(float dt)
    {
        if (Islands == null) return;
        bool dockApproach = Unrep?.DockTargetSite != null
            || Unrep?.DockedSite != null
            || (World.Theater.TheaterSiteRegistry.Current?.IsDockApproach(this, MoveTarget) ?? false);
        if (dockApproach)
        {
            Vector3 aheadShort = GlobalPosition + Forward * 40f;
            float stopHeight = this is LandingCraft ? 0.35f : -1.2f;
            if (Islands.HeightAt(new Vector2(aheadShort.X, aheadShort.Z)) > stopHeight)
            {
                Speed = 0f;
                TargetSpeed = 0f;
            }
            return;
        }
        Vector3 ahead = GlobalPosition + Forward * 700f;
        if (Islands.HeightAt(new Vector2(ahead.X, ahead.Z)) > -6f)
            Rotation += new Vector3(0f, dt * 0.08f, 0f);
    }

    private void UpdateTrail()
    {
        Vector3 stern = GlobalPosition - Forward * Length * 0.45f;
        stern.Y = 0f;
        if (_lastDrop == Vector3.Inf || stern.DistanceTo(_lastDrop) >= TrailSpacing)
        {
            Trail.Insert(0, new TrailPoint(stern, Forward.Cross(Vector3.Up).Normalized(), Time, Odometer));
            _lastDrop = stern;
        }
        while (Trail.Count > 2 && Time - Trail[^1].T > TrailLifetime)
            Trail.RemoveAt(Trail.Count - 1);
    }

    protected virtual void UpdateBuoyancy(float dt)
    {
        if (Ocean == null)
        {
            _visual.Position = new Vector3(0f, -DamageSettle - (Rig?.BallastSettle ?? 0f), 0f);
            _visual.Rotation = new Vector3(Mathf.DegToRad(DamageTrimDeg + (Rig?.BallastTrimDeg ?? 0f)), 0f, 0f);
            return;
        }
        Vector3 f = Forward;
        Vector3 s = f.Cross(Vector3.Up).Normalized();
        var p = new Vector2(GlobalPosition.X, GlobalPosition.Z);
        var f2 = new Vector2(f.X, f.Z);
        var s2 = new Vector2(s.X, s.Z);
        float bow = Ocean.HeightAt(p + f2 * Length * 0.35f);
        float stern = Ocean.HeightAt(p - f2 * Length * 0.35f);
        float port = Ocean.HeightAt(p - s2 * Beam * 0.45f);
        float stbd = Ocean.HeightAt(p + s2 * Beam * 0.45f);
        float heave = (bow + stern + port + stbd) * 0.25f;
        // A large hull averages the waves: damp the response.
        float k = 1f - Mathf.Exp(-dt * 1.5f);
        _heave = Mathf.Lerp(_heave, heave * 0.8f, k);
        _pitch = Mathf.Lerp(_pitch, Mathf.Atan2(bow - stern, Length * 0.7f) * 0.7f, k);
        _roll = Mathf.Lerp(_roll, Mathf.Atan2(stbd - port, Beam * 0.9f) * 0.35f + Mathf.Sin(Time * 0.55f) * 0.01f, k);
        _visual.Position = new Vector3(0f, _heave - DamageSettle - (Rig?.BallastSettle ?? 0f), 0f);
        // Stem tip (local z = -L/2) after pitch: y = heave + (L/2) sin(pitch).
        // The water height comes from an async GPU readback whose two cascades update in steps on
        // different frames, so a frame-to-frame difference spikes. The plunge rate is the least-squares
        // slope of immersion over the last 0.35 s instead (encounter periods are several seconds).
        float stemY = _heave + Length * 0.5f * Mathf.Sin(_pitch);
        float water = Ocean.HeightAt(p + f2 * Length * 0.5f);
        StemWater = water;
        StemImmersion = water - stemY;
        _immHistory.Enqueue((Time, StemImmersion));
        while (_immHistory.Count > 2 && Time - _immHistory.Peek().t > 0.35f)
            _immHistory.Dequeue();
        StemPlungeSpeed = Slope(_immHistory);
        _visual.Rotation = new Vector3(_pitch + Mathf.DegToRad(DamageTrimDeg + (Rig?.BallastTrimDeg ?? 0f)), 0f, _roll);
    }

    /// <summary>Spawns 1-2 seeded survivor life rafts onto the ocean near a sunken hull.</summary>
    public void SpawnLifeRaftsIfNeeded()
    {
        if (_lifeRaftsSpawned) return;
        Node parent = GetParent();
        if (parent == null || !IsInsideTree()) return;
        _lifeRaftsSpawned = true;

        const string RaftPath = "res://assets/props/maritime/life_raft_orange.gltf";
        var rng = World.Theater.SiteAssetHooks.MakeRng(11, $"liferaft:{Name}");
        int count = Length >= 90f ? 2 : 1;
        Vector3 origin = GlobalPosition with { Y = 0f };
        Vector3 sideAxis = GlobalBasis.X with { Y = 0f };
        Vector3 fwdAxis = (-GlobalBasis.Z) with { Y = 0f };
        if (sideAxis.LengthSquared() < 1e-6f) sideAxis = Vector3.Right; else sideAxis = sideAxis.Normalized();
        if (fwdAxis.LengthSquared() < 1e-6f) fwdAxis = Vector3.Forward; else fwdAxis = fwdAxis.Normalized();

        for (int i = 0; i < count; i++)
        {
            float latSign = i == 0 ? 1f : -1f;
            float latDist = Beam * 0.65f + rng.RandfRange(6f, 15f);
            float lonOff = rng.RandfRange(-Length * 0.22f, Length * 0.22f);
            Vector3 raftPos = (origin + sideAxis * (latSign * latDist) + fwdAxis * lonOff) with { Y = 0f };
            float yaw = rng.RandfRange(0f, Mathf.Tau);

            var raft = World.Theater.SiteAssetHooks.InstantiateAsset(
                RaftPath,
                raftPos,
                new Basis(Vector3.Up, yaw),
                visibilityEndM: 2800f);
            if (raft == null) break;

            raft.Name = $"{Name}_LifeRaft_{i + 1}";
            parent.AddChild(raft);
            World.Theater.SiteAssetHooks.BindAssetHooks(
                raft,
                site: null,
                phaseSeed: World.Theater.SiteAssetHooks.MakeSeed(11, raft.Name, i),
                beaconColor: new Color(1.0f, 0.52f, 0.12f),
                label: raft.Name);
            raft.AddChild(new World.Theater.SiteAssetHooks.WaterHeaveController
            {
                Name = "WaterHeave",
                HeaveAmplitude = 0.24f,
                TiltDeg = 5.5f,
                Phase = rng.RandfRange(0f, Mathf.Tau),
            });
        }
    }

    // --- placeholder geometry -----------------------------------------------------------------

    /// <summary>Waterline half-beam at hull station t (0 = transom, 1 = stem).</summary>
    public float HalfBeamAt(float t) => Mathf.Max(HalfBeam(t), 0.15f);

    private float HalfBeam(float t)
    {
        float bowTaper = 1f - Mathf.Pow(Mathf.Max(t - 0.5f, 0f) / 0.5f, 1.7f);
        float sternCut = 0.86f + 0.14f * Mathf.SmoothStep(0f, 0.25f, t);
        return Beam * 0.5f * bowTaper * sternCut;
    }

    private static Vector3 Mirror(Vector3 v) => new(-v.X, v.Y, v.Z);

    private void BuildVisual()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        const int stations = 40, ring = 10;
        var rings = new Vector3[stations + 1][];
        for (int i = 0; i <= stations; i++)
        {
            float t = (float)i / stations;
            float z = Mathf.Lerp(Length * 0.5f, -Length * 0.5f, t); // stern at +Z, bow at -Z
            float hb = Mathf.Max(HalfBeam(t), 0.15f);
            float deck = 5.5f + 3f * Mathf.SmoothStep(0.6f, 1f, t);
            float keel = -Draft * (1f - 0.6f * Mathf.SmoothStep(0.85f, 1f, t)) * (0.75f + 0.25f * Mathf.SmoothStep(0f, 0.2f, t));
            rings[i] = new Vector3[ring + 1];
            for (int j = 0; j <= ring; j++)
            {
                float a = (float)j / ring; // 0 = deck edge, 1 = keel
                float y = Mathf.Lerp(deck, keel, a);
                float depthFrac = Mathf.Clamp(-y / Mathf.Max(-keel, 0.1f), 0f, 1f);
                float w = hb * (1f - 0.75f * Mathf.Pow(depthFrac, 2.2f)) * (1f + 0.06f * (1f - a));
                rings[i][j] = new Vector3(w, y, z);
            }
        }
        for (int i = 0; i < stations; i++)
        for (int j = 0; j < ring; j++)
        {
            Vector3 a = rings[i][j], b = rings[i + 1][j], c = rings[i][j + 1], d = rings[i + 1][j + 1];
            AddQuad(st, a, b, d, c);
            AddQuad(st, Mirror(a), Mirror(c), Mirror(d), Mirror(b));
        }
        // Deck and transom.
        for (int i = 0; i < stations; i++)
            AddQuad(st, rings[i][0], Mirror(rings[i][0]), Mirror(rings[i + 1][0]), rings[i + 1][0]);
        for (int j = 0; j < ring; j++)
            AddQuad(st, rings[0][j], rings[0][j + 1], Mirror(rings[0][j + 1]), Mirror(rings[0][j]));
        st.GenerateNormals();
        var hull = new MeshInstance3D
        {
            Mesh = st.Commit(),
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = HullColor, Roughness = 0.7f, CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            },
        };
        _visual.AddChild(hull);

        var deckMat = new StandardMaterial3D
        {
            AlbedoColor = HullColor.Darkened(0.12f), Roughness = 0.8f, CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        };
        // Stealth-style superstructure blocks and mast (placeholders).
        AddBlock(new Vector3(0, 9.5f, -8), new Vector3(Beam * 0.62f, 8f, Length * 0.22f), deckMat, 0.75f);
        AddBlock(new Vector3(0, 15.5f, -14), new Vector3(Beam * 0.45f, 5f, Length * 0.1f), deckMat, 0.7f);
        AddBlock(new Vector3(0, 9f, 30), new Vector3(Beam * 0.55f, 6f, Length * 0.16f), deckMat, 0.8f);
        AddBlock(new Vector3(0, 22f, -10), new Vector3(2.5f, 14f, 3f), deckMat, 0.4f);
        AddBlock(new Vector3(0, 7.2f, -48), new Vector3(4f, 3f, 6f), deckMat, 0.8f);
    }

    private static void AddQuad(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
    {
        st.AddVertex(a); st.AddVertex(b); st.AddVertex(c);
        st.AddVertex(a); st.AddVertex(c); st.AddVertex(d);
    }

    private void AddBlock(Vector3 center, Vector3 size, Material mat, float topScale)
    {
        // Tapered box: sloped sides like modern low-RCS superstructures.
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        Vector3 h = size * 0.5f;
        Vector3[] b = { new(-h.X, -h.Y, -h.Z), new(h.X, -h.Y, -h.Z), new(h.X, -h.Y, h.Z), new(-h.X, -h.Y, h.Z) };
        var t = new Vector3[4];
        for (int i = 0; i < 4; i++)
            t[i] = new Vector3(b[i].X * topScale, h.Y, b[i].Z * Mathf.Lerp(1f, topScale, 0.5f));
        for (int i = 0; i < 4; i++)
        {
            int j = (i + 1) % 4;
            AddQuad(st, b[i], t[i], t[j], b[j]);
        }
        AddQuad(st, t[0], t[3], t[2], t[1]);
        st.GenerateNormals();
        _visual.AddChild(new MeshInstance3D { Mesh = st.Commit(), MaterialOverride = mat, Position = center });
    }
}
