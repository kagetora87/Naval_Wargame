using System;
using System.Collections.Generic;
using Godot;
using NavalWargame.Aircraft.Airbase;
using NavalWargame.Vehicles;
using NavalWargame.World;
using NavalWargame.World.Theater;

namespace NavalWargame.Aircraft;

public enum Mv22FlightMode
{
    Auto,
    Hover,
    Cruise,
}

public enum Mv22ShuttleState
{
    Idle,
    InboundToPickup,
    Loading,
    Transiting,
    ApproachingDropoff,
    Unloading,
    Completed,
}

/// <summary>
/// MV-22B Osprey tiltrotor aircraft extending <see cref="Aircraft"/>:
///   - Participates in <see cref="Aircraft.All"/>, Radar/EMCON/CEC, AAR, and Fuel systems
///   - Articulates <c>Nacelle_L</c>/<c>Nacelle_R</c> (0 deg vertical hover &lt;-&gt; -90 deg horizontal cruise),
///     counter-rotating proprotors (<c>Rotor_Hub_L/R</c>), retractable gear, and aft cargo ramp
///   - Executes automated EABO inter-island cargo/fuel/canister shuttles between bases, piers, depots, and helipads.
/// </summary>
public partial class Mv22Aircraft : Aircraft
{
    public static new readonly List<Mv22Aircraft> All = new();

    public string Mv22SettingsPath = Mv22Settings.DefaultPath;
    public Mv22Settings Mv22SettingsOverride;
    public bool StartInHover;
    /// <summary>When true, an external flight-deck controller (e.g. LHA-6) drives deck parking, taxi, warm-up, and elevator stowage.</summary>
    public bool DeckControlled;
    /// <summary>Hook for damaged aircraft repair routing into LHA-6 hangar bay.</summary>
    public bool IsDamaged;
    /// <summary>0.0 = flight spread, 1.0 = blades folded back, nacelles horizontal, wing rotated 90° inline along fuselage.</summary>
    public float Fold01 { get; private set; }
    private float _deckRotorRpm01;
    private float _launchClearAltY;

    /// <summary>Places this MV-22B flush on an LHA-6 deck or elevator (wheels grounded via +2.45 m gear offset).</summary>
    public void SetDeckPose(Ships.Ship hostShip, Vector3 modelLocalPos, float yawLocalRad, float rotorRpm01, float nacelleTilt01 = 0f, float fold01 = 0f)
    {
        DeckControlled = true;
        _deckRotorRpm01 = Mathf.Clamp(rotorRpm01, 0f, 1f);
        Fold01 = Mathf.Clamp(fold01, 0f, 1f);
        NacelleTilt01 = Mathf.Clamp(Mathf.Lerp(nacelleTilt01, 1f, Fold01), 0f, 1f);
        _gearDown01 = 1f;
        var host = (Node3D)hostShip?.Rig?.Model ?? hostShip;
        if (host != null && IsInstanceValid(host) && host.IsInsideTree())
        {
            GlobalTransform = host.GlobalTransform * new Transform3D(new Basis(Vector3.Up, yawLocalRad), modelLocalPos);
            HeadingDeg = Mathf.PosMod(hostShip.CurrentHeadingDeg - Mathf.RadToDeg(yawLocalRad), 360f);
        }
        ApplyOspreyRigPose();
    }

    /// <summary>Smoothly updates nacelles, gear, and proprotors while under external flight-deck airborne recovery guidance.</summary>
    public void UpdateExternalApproachRig(float targetTilt01, bool gearDown, float rotorRpm01, float dt)
    {
        DeckControlled = true;
        Fold01 = 0f;
        _deckRotorRpm01 = Mathf.Clamp(rotorRpm01, 0f, 1f);
        NacelleTilt01 = Mathf.MoveToward(NacelleTilt01, Mathf.Clamp(targetTilt01, 0f, 1f), dt * 0.25f);
        _gearDown01 = Mathf.MoveToward(_gearDown01, gearDown ? 1f : 0f, dt * 0.65f);
        _rotorSpinRad = Mathf.PosMod(_rotorSpinRad + dt * Mathf.Lerp(2f, 28f, _deckRotorRpm01), Mathf.Tau);
        ApplyOspreyRigPose();
    }

    /// <summary>Releases this MV-22B from LHA-6 deck control into vertical liftoff, gradual nacelle conversion, and holding orbit near the ship.</summary>
    public void ReleaseFromDeckLaunch(float headingDeg, Vector3? orbitCenter = null)
    {
        DeckControlled = false;
        Fold01 = 0f;
        _deckRotorRpm01 = 1f;
        NacelleTilt01 = 0f;
        _gearDown01 = 1f;
        FlightMode = Mv22FlightMode.Cruise;
        ClearMoveWaypoints();
        HeadingDeg = headingDeg;
        _orbitCenter = (orbitCenter ?? GlobalPosition) with { Y = 0f };
        _orbitAngle = Mathf.DegToRad(headingDeg - 90f);
        _launchClearAltY = GlobalPosition.Y + 35f;
        GlobalPosition += Vector3.Up * 2.5f;
        Speed = 6f;
        AltitudeOverrideM = TiltrotorSettings.CruiseAltitude;
        ApplyOspreyRigPose();
    }

    public Mv22Settings TiltrotorSettings => Mv22SettingsOverride ?? (_mv22Settings ??= Mv22Settings.Load(Mv22SettingsPath));
    private Mv22Settings _mv22Settings;

    public Mv22FlightMode FlightMode { get; private set; } = Mv22FlightMode.Auto;
    public Mv22ShuttleState ShuttleState { get; private set; } = Mv22ShuttleState.Idle;

    /// <summary>0.0 = vertical helicopter nacelles (0 deg), 1.0 = horizontal airplane cruise (-90 deg around X).</summary>
    public float NacelleTilt01 { get; private set; } = 1.0f;
    public float NacelleAngleDeg => 90f * NacelleTilt01;
    public bool IsVerticalHoverPose => NacelleTilt01 <= 0.15f;
    public bool IsCruisePose => NacelleTilt01 >= 0.85f;
    public bool GearExtended => _gearDown01 >= 0.5f;
    public bool RampOpened => _rampOpen01 >= 0.5f;

    public TheaterSite ShuttleFromSite { get; private set; }
    public TheaterSite ShuttleToSite { get; private set; }
    public SiteAssetHooks.HelipadHook ShuttleFromPad { get; private set; }
    public SiteAssetHooks.HelipadHook ShuttleToPad { get; private set; }
    public Vector3 ShuttlePickupPoint { get; private set; }
    public Vector3 ShuttleDropoffPoint { get; private set; }

    public float CargoFuelTons { get; private set; }
    public int CargoCanisters { get; private set; }
    public int ShuttlesCompleted { get; private set; }
    public float TotalFuelShuttledTons { get; private set; }
    public int TotalCanistersShuttled { get; private set; }

    public event Action<Mv22Aircraft, TheaterSite, float, int> ShuttleDelivered;

    public override float CruiseSpeed =>
        Loadout is { TransitSpeedKn: > 0f } lo ? lo.TransitSpeedKn * 0.514444f : TiltrotorSettings.CruiseSpeed;
    public override float CruiseAltitude => TiltrotorSettings.CruiseAltitude;
    protected override bool LoadModelInHeadless => true;
    protected override bool HasP8Launcher => false;
    protected override float DefaultFarModelDistance => TiltrotorSettings.FarModelDistance;
    protected override float DefaultOrbitRadius => 1400f;
    protected override bool DefaultRadarOnAtStart => TiltrotorSettings.RadarOnAtStart;
    protected override string DefaultRadarFile =>
        Loadout is { AewRadarOverridePath.Length: > 0 } lo ? lo.AewRadarOverridePath : TiltrotorSettings.RadarFile;
    protected override string ResolveModelPath() =>
        !string.IsNullOrEmpty(ModelPathOverride) ? ModelPathOverride : TiltrotorSettings.ModelPath;

    public override string MissionStatus
    {
        get
        {
            if (ShuttleState != Mv22ShuttleState.Idle && ShuttleState != Mv22ShuttleState.Completed)
            {
                return ShuttleState switch
                {
                    Mv22ShuttleState.InboundToPickup => $"SHUTTLE PICKUP: {ShuttleFromSite?.Name ?? "LZ"} ({NacelleAngleDeg:0} deg)",
                    Mv22ShuttleState.Loading => $"LOADING EABO CARGO ({_shuttleTimer:0.0}s)",
                    Mv22ShuttleState.Transiting => $"CRUISE SHUTTLE -> {ShuttleToSite?.Name ?? "LZ"} ({Speed * 1.94384f:0} kn)",
                    Mv22ShuttleState.ApproachingDropoff => $"HOVER APPROACH -> {ShuttleToSite?.Name ?? "LZ"} ({NacelleAngleDeg:0} deg)",
                    Mv22ShuttleState.Unloading => $"OFFLOADING CARGO ({_shuttleTimer:0.0}s)",
                    _ => base.MissionStatus,
                };
            }
            if (FlightMode == Mv22FlightMode.Hover)
                return $"HOVER HOLD ({NacelleAngleDeg:0} deg · {GlobalPosition.Y:0} m)";
            if (FlightMode == Mv22FlightMode.Cruise)
                return $"TILTROTOR CRUISE ({Speed * 1.94384f:0} kn · {NacelleAngleDeg:0} deg)";
            return base.MissionStatus;
        }
    }

    private Node3D _wingPivot, _nacelleL, _nacelleR, _rotorL, _rotorR;
    private readonly Node3D[] _bladesL = new Node3D[3];
    private readonly Node3D[] _bladesR = new Node3D[3];
    private readonly float[] _bladesLRestYaw = new float[3];
    private readonly float[] _bladesRRestYaw = new float[3];
    private Node3D _gearNose, _gearMainL, _gearMainR, _rampLower, _doorUpper;
    private Vector3 _gearNoseRestPos, _gearMainLRestPos, _gearMainRRestPos;
    private Vector3 _rampLowerRestRot, _doorUpperRestRot;

    private float _rotorSpinRad;
    private float _gearDown01 = 1f;
    private float _rampOpen01;
    private float _shuttleTimer;
    private bool _shuttleLoop;
    private float _orderedFuelTons;
    private int _orderedCanisters;
    private Vector3? _hoverHoldPoint;

    public override void _EnterTree()
    {
        base._EnterTree();
        if (!All.Contains(this)) All.Add(this);
    }

    public override void _ExitTree()
    {
        All.Remove(this);
        base._ExitTree();
    }

    public override void _Ready()
    {
        if (string.IsNullOrEmpty(Callsign) || Callsign == "P-8A Poseidon")
            Callsign = TiltrotorSettings.DisplayName;

        bool spawnLow = StartInHover || Position.Y > 0.1f && Position.Y < 95f;
        Vector3 prePos = GlobalPosition;

        base._Ready();

        if (spawnLow)
        {
            FlightMode = Mv22FlightMode.Hover;
            NacelleTilt01 = 0f;
            Speed = TiltrotorSettings.HoverSpeed;
            _gearDown01 = 1f;
            if (prePos.Y > 0.1f && prePos.Y < 95f)
                GlobalPosition = new Vector3(prePos.X, prePos.Y, prePos.Z);
        }
        else
        {
            NacelleTilt01 = 1f;
            _gearDown01 = 0f;
        }

        BindOspreyNodes();
        ApplyOspreyRigPose();
    }

    private void BindOspreyNodes()
    {
        if (Model == null || !IsInstanceValid(Model)) return;
        _wingPivot = Model.FindChild("Wing_Pivot", true, false) as Node3D;
        _nacelleL = Model.FindChild("Nacelle_L", true, false) as Node3D;
        _nacelleR = Model.FindChild("Nacelle_R", true, false) as Node3D;
        _rotorL = Model.FindChild("Rotor_Hub_L", true, false) as Node3D;
        _rotorR = Model.FindChild("Rotor_Hub_R", true, false) as Node3D;
        for (int i = 0; i < 3; i++)
        {
            _bladesL[i] = Model.FindChild($"Blade_L_{i}", true, false) as Node3D;
            _bladesR[i] = Model.FindChild($"Blade_R_{i}", true, false) as Node3D;
            if (_bladesL[i] != null) _bladesLRestYaw[i] = _bladesL[i].Rotation.Y;
            if (_bladesR[i] != null) _bladesRRestYaw[i] = _bladesR[i].Rotation.Y;
        }
        _gearNose = Model.FindChild("Gear_Nose", true, false) as Node3D;
        _gearMainL = Model.FindChild("Gear_Main_L", true, false) as Node3D;
        _gearMainR = Model.FindChild("Gear_Main_R", true, false) as Node3D;
        _rampLower = Model.FindChild("Ramp_Aft_Lower", true, false) as Node3D;
        _doorUpper = Model.FindChild("Door_Aft_Upper", true, false) as Node3D;

        if (_gearNose != null) _gearNoseRestPos = _gearNose.Position;
        if (_gearMainL != null) _gearMainLRestPos = _gearMainL.Position;
        if (_gearMainR != null) _gearMainRRestPos = _gearMainR.Position;
        if (_rampLower != null) _rampLowerRestRot = _rampLower.Rotation;
        if (_doorUpper != null) _doorUpperRestRot = _doorUpper.Rotation;
    }

    public void OrderHoverMode(Vector3? hoverPoint = null, float? hoverAltM = null)
    {
        ShuttleState = Mv22ShuttleState.Idle;
        _shuttleLoop = false;
        FlightMode = Mv22FlightMode.Hover;
        AltitudeOverrideM = hoverAltM ?? TiltrotorSettings.HoverAltitude;
        _hoverHoldPoint = hoverPoint ?? new Vector3(GlobalPosition.X, 0f, GlobalPosition.Z);
        if (hoverPoint is Vector3 hp)
            _orbitCenter = hp with { Y = 0f };
        ClearMoveWaypoints();
    }

    public void OrderCruiseMode(Vector3? cruiseTarget = null, float? cruiseAltM = null)
    {
        ShuttleState = Mv22ShuttleState.Idle;
        _shuttleLoop = false;
        _hoverHoldPoint = null;
        FlightMode = Mv22FlightMode.Cruise;
        AltitudeOverrideM = cruiseAltM ?? TiltrotorSettings.CruiseAltitude;
        if (cruiseTarget is Vector3 ct)
            OrderMoveTo(ct);
    }

    public bool OrderShuttle(
        TheaterSite fromSite,
        TheaterSite toSite,
        float fuelTons = -1f,
        int canisters = -1,
        bool loopRoundTrip = false)
    {
        if (toSite == null) return false;
        var fromPad = ResolveBestHelipadFor(fromSite);
        var toPad = ResolveBestHelipadFor(toSite);
        return OrderShuttleHelipads(fromPad, toPad, fromSite, toSite, fuelTons, canisters, loopRoundTrip);
    }

    public bool OrderShuttleHelipads(
        SiteAssetHooks.HelipadHook fromPad,
        SiteAssetHooks.HelipadHook toPad,
        TheaterSite fromSite = null,
        TheaterSite toSite = null,
        float fuelTons = -1f,
        int canisters = -1,
        bool loopRoundTrip = false)
    {
        var ts = TiltrotorSettings;
        ShuttleFromPad = fromPad;
        ShuttleToPad = toPad;
        ShuttleFromSite = fromSite ?? fromPad?.Site;
        ShuttleToSite = toSite ?? toPad?.Site;
        if (ShuttleToSite == null && ShuttleToPad == null) return false;

        ShuttlePickupPoint = ResolvePadWorldPos(ShuttleFromPad, ShuttleFromSite, GlobalPosition);
        ShuttleDropoffPoint = ResolvePadWorldPos(ShuttleToPad, ShuttleToSite, GlobalPosition);

        _orderedFuelTons = fuelTons >= 0f ? Mathf.Min(fuelTons, ts.MaxFuelCargo) : ts.MaxFuelCargo;
        _orderedCanisters = canisters >= 0 ? Math.Min(canisters, ts.MaxCanisterCargo) : ts.MaxCanisterCargo;
        _shuttleLoop = loopRoundTrip;
        _hoverHoldPoint = null;
        FlightMode = Mv22FlightMode.Auto;
        ClearMoveWaypoints();

        if (ShuttleFromSite != null || ShuttleFromPad != null)
        {
            ShuttleState = Mv22ShuttleState.InboundToPickup;
            CargoFuelTons = 0f;
            CargoCanisters = 0;
        }
        else
        {
            CargoFuelTons = _orderedFuelTons;
            CargoCanisters = _orderedCanisters;
            float distXz = HorizontalDistance(GlobalPosition, ShuttleDropoffPoint);
            ShuttleState = distXz <= ts.ApproachTransitionDist
                ? Mv22ShuttleState.ApproachingDropoff
                : Mv22ShuttleState.Transiting;
        }
        return true;
    }

    protected override bool StepCustomFlightKinematics(float dt)
    {
        if (DeckControlled)
        {
            Speed = 0f;
            _gearDown01 = 1f;
            _rotorSpinRad = Mathf.Wrap(_rotorSpinRad + dt * _deckRotorRpm01 * 22f, 0f, Mathf.Tau);
            ApplyOspreyRigPose();
            return true;
        }
        var ts = TiltrotorSettings;
        var s = Settings;
        float desiredHeading = HeadingDeg;
        float targetTilt01 = NacelleTilt01;
        float targetSpeed = CruiseSpeed;
        float targetAlt = AltitudeOverrideM ?? CruiseAltitude;
        bool wantGearDown = false;
        bool wantRampOpen = false;
        Vector3? hoverStationTarget = null;

        if (ShuttleState != Mv22ShuttleState.Idle && ShuttleState != Mv22ShuttleState.Completed)
        {
            switch (ShuttleState)
            {
                case Mv22ShuttleState.InboundToPickup:
                {
                    Vector3 dst = ShuttlePickupPoint;
                    desiredHeading = HeadingToPoint(dst);
                    float d = HorizontalDistance(GlobalPosition, dst);
                    if (d > ts.ApproachTransitionDist)
                    {
                        targetTilt01 = 1f;
                        targetSpeed = CruiseSpeed;
                        targetAlt = ts.CruiseAltitude;
                    }
                    else
                    {
                        targetTilt01 = 0f;
                        float frac = Mathf.Clamp(d / Mathf.Max(ts.ApproachTransitionDist, 1f), 0f, 1f);
                        targetSpeed = Mathf.Lerp(4f, ts.HoverSpeed, frac);
                        targetAlt = Mathf.Max(dst.Y + ts.TouchdownHeight, dst.Y + ts.HoverAltitude * frac);
                        wantGearDown = true;
                        hoverStationTarget = dst;
                        if (d <= ts.PadArrivalRadius && Mathf.Abs(GlobalPosition.Y - targetAlt) <= 18f)
                            BeginShuttleLoad(ts);
                    }
                    break;
                }

                case Mv22ShuttleState.Loading:
                    targetTilt01 = 0f;
                    targetSpeed = 0f;
                    targetAlt = ShuttlePickupPoint.Y + ts.TouchdownHeight;
                    wantGearDown = true;
                    wantRampOpen = true;
                    hoverStationTarget = ShuttlePickupPoint;
                    _shuttleTimer -= dt;
                    if (_shuttleTimer <= 0f)
                    {
                        LoadCargoFromSite();
                        float dropDist = HorizontalDistance(GlobalPosition, ShuttleDropoffPoint);
                        ShuttleState = dropDist <= ts.ApproachTransitionDist
                            ? Mv22ShuttleState.ApproachingDropoff
                            : Mv22ShuttleState.Transiting;
                    }
                    break;

                case Mv22ShuttleState.Transiting:
                {
                    Vector3 dst = ShuttleDropoffPoint;
                    desiredHeading = HeadingToPoint(dst);
                    float d = HorizontalDistance(GlobalPosition, dst);
                    targetTilt01 = 1f;
                    targetSpeed = CruiseSpeed;
                    targetAlt = ts.CruiseAltitude;
                    if (d <= ts.ApproachTransitionDist)
                        ShuttleState = Mv22ShuttleState.ApproachingDropoff;
                    break;
                }

                case Mv22ShuttleState.ApproachingDropoff:
                {
                    Vector3 dst = ShuttleDropoffPoint;
                    desiredHeading = HeadingToPoint(dst);
                    float d = HorizontalDistance(GlobalPosition, dst);
                    float frac = Mathf.Clamp(d / Mathf.Max(ts.ApproachTransitionDist, 1f), 0f, 1f);
                    targetTilt01 = 0f;
                    targetSpeed = Mathf.Lerp(2f, ts.HoverSpeed, frac);
                    targetAlt = Mathf.Max(dst.Y + ts.TouchdownHeight, dst.Y + ts.HoverAltitude * frac);
                    wantGearDown = true;
                    hoverStationTarget = dst;
                    if (d <= ts.PadArrivalRadius && Mathf.Abs(GlobalPosition.Y - (dst.Y + ts.TouchdownHeight)) <= 18f)
                        BeginShuttleUnload(ts);
                    break;
                }

                case Mv22ShuttleState.Unloading:
                    targetTilt01 = 0f;
                    targetSpeed = 0f;
                    targetAlt = ShuttleDropoffPoint.Y + ts.TouchdownHeight;
                    wantGearDown = true;
                    wantRampOpen = true;
                    hoverStationTarget = ShuttleDropoffPoint;
                    _shuttleTimer -= dt;
                    if (_shuttleTimer <= 0f)
                    {
                        DeliverCargoToSite();
                        if (_shuttleLoop && (ShuttleFromSite != null || ShuttleFromPad != null))
                        {
                            ShuttleState = Mv22ShuttleState.InboundToPickup;
                        }
                        else
                        {
                            ShuttleState = Mv22ShuttleState.Completed;
                            FlightMode = Mv22FlightMode.Hover;
                            AltitudeOverrideM = ShuttleDropoffPoint.Y + ts.HoverAltitude;
                            _hoverHoldPoint = ShuttleDropoffPoint;
                        }
                    }
                    break;
            }
        }
        else
        {
            desiredHeading = ComputeDesiredHeading(dt);
            bool enforceFuel = AirWingRules.Load().EnforceFuelAndDeckOps;
            float baseCruiseSpeed = (enforceFuel && Fuel != null) ? Fuel.TransitSpeedMps : CruiseSpeed;

            if (FlightMode == Mv22FlightMode.Hover)
            {
                targetTilt01 = 0f;
                targetAlt = AltitudeOverrideM ?? ts.HoverAltitude;
                wantGearDown = targetAlt < 85f;
                if (_hoverHoldPoint is Vector3 hp)
                {
                    float d = HorizontalDistance(GlobalPosition, hp);
                    targetSpeed = d > 12f ? Mathf.Min(ts.HoverSpeed, d * 0.5f) : 0f;
                    hoverStationTarget = hp;
                    if (d > 10f) desiredHeading = HeadingToPoint(hp);
                }
                else
                {
                    targetSpeed = ts.HoverSpeed;
                }
            }
            else if (FlightMode == Mv22FlightMode.Cruise)
            {
                targetTilt01 = 1f;
                targetSpeed = baseCruiseSpeed;
                targetAlt = AltitudeOverrideM ?? ts.CruiseAltitude;
            }
            else
            {
                // Auto mode: cruise during transit/patrol, convert vertical when within ApproachTransitionDist of final move target
                Vector3? finalWp = MoveWaypoints.Count == 1 ? MoveWaypoints[0] : _hoverHoldPoint;
                if (finalWp.HasValue && HorizontalDistance(GlobalPosition, finalWp.Value) <= ts.ApproachTransitionDist && PatrolBox == null)
                {
                    targetTilt01 = 0f;
                    targetSpeed = ts.HoverSpeed;
                    targetAlt = AltitudeOverrideM ?? ts.HoverAltitude;
                    wantGearDown = targetAlt < 85f;
                }
                else
                {
                    targetTilt01 = 1f;
                    targetSpeed = baseCruiseSpeed;
                    targetAlt = AltitudeOverrideM ?? ts.CruiseAltitude;
                }
            }
        }

        // Fuel integration when AirWing fuel rules are active
        if (AirWingRules.Load().EnforceFuelAndDeckOps && Fuel != null)
        {
            bool tanking = AssignedTanker != null && IsInstanceValid(AssignedTanker) && AssignedTanker.IsAvailableForAar && AssignedTanker.TankerAircraft != null;
            if (tanking)
            {
                var ta = AssignedTanker.TankerAircraft;
                float distXz = (GlobalPosition with { Y = 0f }).DistanceTo(ta.GlobalPosition with { Y = 0f });
                targetTilt01 = 1f;
                targetAlt = ta.GlobalPosition.Y;
                targetSpeed = distXz <= 180f ? ta.Speed : Mathf.Max(ta.Speed + 30f, Fuel.TransitSpeedMps);
            }
            Fuel.Step(dt);
            RecomputeFuelThresholds();
        }

        // Hold vertical helicopter climb until clearing deck height (+35 m), then convert nacelles gradually over ~10 s
        if (_launchClearAltY > 0f && GlobalPosition.Y < _launchClearAltY)
        {
            targetTilt01 = 0f;
            targetSpeed = Mathf.Min(targetSpeed, ts.HoverSpeed);
            wantGearDown = true;
        }
        else
        {
            _launchClearAltY = 0f;
        }

        // Smooth tiltrotor nacelle conversion (~10 s full 0 -> 90 deg conversion)
        float tiltStep = dt / Mathf.Max(ts.NacelleTiltDuration, 10.0f);
        NacelleTilt01 = Mathf.MoveToward(NacelleTilt01, targetTilt01, tiltStep);

        // Smooth turn and bank (reduced bank in helicopter mode)
        float err = WrapAngleDeg(desiredHeading - HeadingDeg);
        float maxTurn = Mathf.Lerp(ts.TurnRate * 1.4f, ts.TurnRate, NacelleTilt01);
        HeadingDeg = Mathf.PosMod(HeadingDeg + Mathf.Clamp(err, -maxTurn * dt, maxTurn * dt), 360f);

        float maxBankHere = Mathf.Lerp(10f, ts.MaxBank, NacelleTilt01);
        float targetBank = targetSpeed < 2f ? 0f : Mathf.Clamp(err * ts.BankPerHeadingError, -maxBankHere, maxBankHere);
        BankDeg = Mathf.MoveToward(BankDeg, targetBank, ts.RollRate * dt);

        // Cap airspeed smoothly by nacelle tilt angle so Ospreys accelerate realistically through conversion instead of jumping to >200 kn!
        float maxAllowedForTilt = Mathf.Lerp(ts.HoverSpeed * 1.35f, CruiseSpeed, NacelleTilt01 * NacelleTilt01);
        float cappedTargetSpeed = Mathf.Min(targetSpeed, maxAllowedForTilt);
        float accelRate = NacelleTilt01 < 0.9f ? 6.0f : Mathf.Min(ts.SpeedChangeRate, 10.0f);
        Speed = Mathf.MoveToward(Speed, cappedTargetSpeed, accelRate * dt);

        Vector3 pos = GlobalPosition;
        if (hoverStationTarget is Vector3 hst && NacelleTilt01 < 0.45f)
        {
            Vector3 toPad = (hst with { Y = 0f }) - (pos with { Y = 0f });
            float d = toPad.Length();
            if (d > 0.5f)
            {
                float moveDist = Mathf.Min(d, Mathf.Max(Speed, ts.HoverSpeed * 0.65f) * dt);
                pos += (toPad / d) * moveDist;
            }
        }
        else
        {
            pos += Forward * (Speed * dt);
        }

        pos.Y = Mathf.MoveToward(pos.Y, targetAlt, ts.ClimbRate * dt);
        GlobalPosition = pos;
        ApplyTransform();

        // Animate rotors, gear, and aft cargo ramp
        float revPerSec = Mathf.Lerp(ts.RotorHoverRate, ts.RotorCruiseRate, NacelleTilt01);
        _rotorSpinRad = Mathf.PosMod(_rotorSpinRad + dt * revPerSec * Mathf.Tau, Mathf.Tau);
        _gearDown01 = Mathf.MoveToward(_gearDown01, wantGearDown ? 1f : 0f, dt * 0.65f);
        _rampOpen01 = Mathf.MoveToward(_rampOpen01, wantRampOpen ? 1f : 0f, dt * 0.85f);
        ApplyOspreyRigPose();

        return true;
    }

    private void BeginShuttleLoad(Mv22Settings ts)
    {
        ShuttleState = Mv22ShuttleState.Loading;
        _shuttleTimer = Mathf.Max(0.2f, ts.PadLoadDuration);
        Speed = 0f;
    }

    private void BeginShuttleUnload(Mv22Settings ts)
    {
        ShuttleState = Mv22ShuttleState.Unloading;
        _shuttleTimer = Mathf.Max(0.2f, ts.PadLoadDuration);
        Speed = 0f;
    }

    private void LoadCargoFromSite()
    {
        if (ShuttleFromSite != null && _orderedFuelTons > 0f)
        {
            if (ShuttleFromSite.FuelTons > 0f)
            {
                float draw = Mathf.Min(_orderedFuelTons, ShuttleFromSite.FuelTons);
                ShuttleFromSite.FuelTons -= draw;
                CargoFuelTons = draw;
            }
            else if (ShuttleFromSite.IsOperational)
            {
                CargoFuelTons = _orderedFuelTons;
            }
        }
        else
        {
            CargoFuelTons = _orderedFuelTons;
        }

        if (ShuttleFromSite != null && _orderedCanisters > 0)
        {
            if (ShuttleFromSite.VlsStocks.Nsm > 0)
            {
                int draw = Math.Min(_orderedCanisters, ShuttleFromSite.VlsStocks.Nsm);
                ShuttleFromSite.VlsStocks.Nsm -= draw;
                CargoCanisters = draw;
            }
            else if (ShuttleFromSite.IsOperational)
            {
                CargoCanisters = _orderedCanisters;
            }
        }
        else
        {
            CargoCanisters = _orderedCanisters;
        }
    }

    private void DeliverCargoToSite()
    {
        TheaterSite dest = ShuttleToSite;
        float deliveredFuel = CargoFuelTons;
        int deliveredCan = 0;

        if (dest != null)
        {
            if (deliveredFuel > 0f)
            {
                float headroom = dest.MaxFuelTons > 0f ? Mathf.Max(0f, dest.MaxFuelTons - dest.FuelTons) : deliveredFuel;
                float added = headroom > 0.01f ? Mathf.Min(deliveredFuel, headroom) : deliveredFuel;
                dest.FuelTons += added;
                if (dest.MaxFuelTons > 0f)
                    dest.FuelTons = Mathf.Min(dest.FuelTons, dest.MaxFuelTons);
                else
                    dest.MaxFuelTons = dest.FuelTons;
                deliveredFuel = added;
                if (AirbaseController.For(dest) is { } ab && ab.HostSite == null)
                    ab.AviationFuelTons += added;
            }

            int remaining = CargoCanisters;
            foreach (var nmesis in NmesisVehicle.All)
            {
                if (remaining <= 0) break;
                if (!IsInstanceValid(nmesis) || nmesis.Destroyed || nmesis.Side != Side) continue;
                if (nmesis.GlobalPosition.DistanceTo(dest.WorldPos) > 400f) continue;
                while (remaining > 0 && nmesis.ReloadOneCanister())
                {
                    remaining--;
                    deliveredCan++;
                }
            }
            foreach (var shahed in ShahedLauncherVehicle.All)
            {
                if (remaining <= 0) break;
                if (!IsInstanceValid(shahed) || shahed.Destroyed || shahed.Side != Side) continue;
                if (shahed.GlobalPosition.DistanceTo(dest.WorldPos) > 400f) continue;
                while (remaining > 0 && shahed.ReloadOneDrone())
                {
                    remaining--;
                    deliveredCan++;
                }
            }
            if (remaining > 0)
            {
                dest.VlsStocks.Nsm += remaining;
                deliveredCan += remaining;
                if (AirbaseController.For(dest) is { } ab && ab.HostSite == null)
                    ab.AviationOrdnance += remaining;
            }
        }
        else
        {
            deliveredCan = CargoCanisters;
        }

        CargoFuelTons = 0f;
        CargoCanisters = 0;
        ShuttlesCompleted++;
        TotalFuelShuttledTons += deliveredFuel;
        TotalCanistersShuttled += deliveredCan;
        ShuttleDelivered?.Invoke(this, dest, deliveredFuel, deliveredCan);
    }

    private void ApplyOspreyRigPose()
    {
        // Wing stowage rotation: 0 deg flight spread -> -90 deg inline over fuselage when stowed
        if (_wingPivot != null && IsInstanceValid(_wingPivot))
            _wingPivot.Rotation = new Vector3(0f, Mathf.Lerp(0f, Mathf.DegToRad(-90f), Fold01), 0f);

        float tiltRad = -Mathf.DegToRad(90f * NacelleTilt01);
        if (_nacelleL != null && IsInstanceValid(_nacelleL))
            _nacelleL.Rotation = new Vector3(tiltRad, 0f, 0f);
        if (_nacelleR != null && IsInstanceValid(_nacelleR))
            _nacelleR.Rotation = new Vector3(tiltRad, 0f, 0f);

        if (_rotorL != null && IsInstanceValid(_rotorL))
            _rotorL.Rotation = new Vector3(0f, Fold01 > 0.05f ? 0f : _rotorSpinRad, 0f);
        if (_rotorR != null && IsInstanceValid(_rotorR))
            _rotorR.Rotation = new Vector3(0f, Fold01 > 0.05f ? 0f : -_rotorSpinRad, 0f);

        // Blade fold: sweep all 6 proprotor blades cleanly back along the nacelles (-Y of hub)
        float bladeFoldZ = Mathf.Lerp(0f, Mathf.DegToRad(-86f), Fold01);
        for (int i = 0; i < 3; i++)
        {
            if (_bladesL[i] != null && IsInstanceValid(_bladesL[i]))
                _bladesL[i].Rotation = new Vector3(0f, Mathf.Lerp(_bladesLRestYaw[i], 0f, Fold01), bladeFoldZ);
            if (_bladesR[i] != null && IsInstanceValid(_bladesR[i]))
                _bladesR[i].Rotation = new Vector3(0f, Mathf.Lerp(_bladesRRestYaw[i], Mathf.Pi, Fold01), bladeFoldZ);
        }

        float retract = 1f - _gearDown01;
        if (_gearNose != null && IsInstanceValid(_gearNose))
        {
            _gearNose.Visible = _gearDown01 > 0.05f;
            _gearNose.Position = _gearNoseRestPos + new Vector3(0f, retract * 0.95f, 0f);
        }
        if (_gearMainL != null && IsInstanceValid(_gearMainL))
        {
            _gearMainL.Visible = _gearDown01 > 0.05f;
            _gearMainL.Position = _gearMainLRestPos + new Vector3(0f, retract * 0.90f, 0f);
        }
        if (_gearMainR != null && IsInstanceValid(_gearMainR))
        {
            _gearMainR.Visible = _gearDown01 > 0.05f;
            _gearMainR.Position = _gearMainRRestPos + new Vector3(0f, retract * 0.90f, 0f);
        }

        if (_rampLower != null && IsInstanceValid(_rampLower))
            _rampLower.Rotation = _rampLowerRestRot + new Vector3(Mathf.DegToRad(28f * _rampOpen01), 0f, 0f);
        if (_doorUpper != null && IsInstanceValid(_doorUpper))
            _doorUpper.Rotation = _doorUpperRestRot + new Vector3(Mathf.DegToRad(-45f * _rampOpen01), 0f, 0f);
    }

    private float HeadingToPoint(Vector3 target)
    {
        Vector3 flat = (target - GlobalPosition) with { Y = 0f };
        return flat.LengthSquared() > 1f ? HeadingOf(flat) : HeadingDeg;
    }

    private static float HorizontalDistance(Vector3 a, Vector3 b) =>
        new Vector2(a.X - b.X, a.Z - b.Z).Length();

    private static SiteAssetHooks.HelipadHook ResolveBestHelipadFor(TheaterSite site)
    {
        if (site == null) return null;
        var pads = SiteAssetHooks.GetHelipads(site);
        return pads.Count > 0 ? pads[0] : null;
    }

    private static Vector3 ResolvePadWorldPos(SiteAssetHooks.HelipadHook pad, TheaterSite site, Vector3 fallback)
    {
        if (pad != null && pad.IsValid) return pad.WorldPos;
        if (site != null)
        {
            float y = TerrainWorld.SampleGroundHeight(site.Pos);
            return new Vector3(site.Pos.X, y > -100f ? y : site.HeightY, site.Pos.Y);
        }
        return fallback;
    }
}
