using System;
using System.Collections.Generic;
using Godot;
using NavalWargame.Sensors.Radar;
using NavalWargame.Ships;
using NavalWargame.Weapons.Fx;

namespace NavalWargame.Weapons;

/// <summary>
/// Naval Strike Missile in flight (spec: docs/specs/nsm_design_spec.md section 3).
///   Tube   0-0.35 s  rides the canister rails out (70 m/s^2), wings folded, booster lit.
///   Boost  to 2.9 s  ~100 m/s^2, holds the launch elevation 0.5 s, pitches over to an apex of ~45-50 m.
///   Burnout 2.9 s, booster separates 3.2 s (~400 m out) and tumbles into the sea; wings deploy, turbojet lights.
///   Cruise          altitude hold at 8 m (critically damped glide, max 5 deg down), 290 m/s, fly-by waypoints.
///   Terminal        last leg on proportional navigation (N 3.5), 4.5 m, a gentle random weave that stops 400 m out.
/// Lateral acceleration is jerk-limited (ramps over ~0.6 s) and capped at 4 g (8 g terminal), so there is never a
/// heading snap; the bank angle follows the lateral g with a capped roll rate.
/// </summary>
public partial class Missile : Node3D
{
    public const float G = 9.81f;
    /// <summary>Global missile launch/impact telemetry hooks for AAR and DoctrineGrader ROE tracking.</summary>
    public static event Action<Missile> AnyLaunched;
    public static event Action<Missile, Vector3, bool> AnyImpacted;
    public Ship Target;
    public readonly List<Vector3> Waypoints = new();
    public Water.Ocean Ocean;
    public Action<Missile, Vector3, Vector3, bool> Impact;   // missile, point, flight dir, hit ship?
    public float CruiseAlt = 8f, TerminalAlt = 4.5f, CruiseSpeed = 290f;
    public float Seed;
    /// <summary>Velocity of the launching ship; the missile rides it while in the canister.</summary>
    public Vector3 CarrierVelocity;
    /// <summary>Weapon settings resource (NSM by default, or Harpoon).</summary>
    public NsmSettings Settings = NsmSettings.Default;
    /// <summary>Distance (m) the missile can fly; past it the fuel is gone and it noses over into the sea.</summary>
    public float MaxRange = NsmSettings.Default.MaxRange;
    /// <summary>Distance flown so far (m).</summary>
    public float Flown { get; private set; }
    /// <summary>Called when the missile runs out of fuel and splashes (no warhead). Default: a water splash.</summary>
    public Action<Missile, Vector3> Ditched;
    /// <summary>Distance (m) from the expected target point at which the seeker switches on (0 = always on).</summary>
    public float SeekerOnDistance = NsmSettings.Default.SeekerOnDistance;
    /// <summary>Where the target was expected to be, worked out once at launch (its position then, led by its
    /// velocity over the flight time). The missile flies here blind until the seeker switches on.</summary>
    public Vector3? ExpectedTargetPoint { get; private set; }
    /// <summary>Full width (degrees) of the seeker's cone, and how far it sees (m). See <see cref="NsmSettings"/>.</summary>
    public float SeekerConeWidth = NsmSettings.Default.SeekerConeWidth, SeekerRange = NsmSettings.Default.SeekerRange;
    /// <summary>Track cueing: the radar track this missile was fired on (null = BOL or legacy direct-target mode).</summary>
    public RadarTrack CuedTrack { get; private set; }
    /// <summary>True when this missile was cued from a radar track or BOL instead of a direct ship reference.</summary>
    public bool TrackCued => _trackCued;
    /// <summary>Side that launched this missile (-1 = unknown).</summary>
    public int LaunchSide = -1;
    /// <summary>Launching ship (for datalink range, terrain lookup, and self-exclusion).</summary>
    public Ship LauncherShip;
    /// <summary>Midcourse guidance hook: FireAndForget vs MidcourseUpdate (defaults to <see cref="NsmSettings.GuidanceMode"/>).</summary>
    public MissileGuidanceMode GuidanceMode = NsmSettings.Default.GuidanceMode;
    /// <summary>RBL (Range &amp; Bearing Launch on a track) vs. BOL (Bearing-Only Launch down a corridor).</summary>
    public MissileLaunchMode LaunchMode = MissileLaunchMode.Rbl;
    /// <summary>Terminal attack profile: SeaSkim vs. PopUp dive.</summary>
    public MissileTerminalProfile TerminalProfile = MissileTerminalProfile.SeaSkim;
    /// <summary>Allow passive Home-On-Jam against RadarSeeker jammers (for active-radar seekers).</summary>
    public bool HomeOnJam;
    /// <summary>BOL mode: distance flown (m) before the active seeker switches on.</summary>
    public float BolEnableDistance = 12000f;
    /// <summary>BOL mode: unit horizontal bearing vector to fly after waypoints.</summary>
    public Vector3 BolDirection = Vector3.Forward;
    /// <summary>True while an active radar seeker is switched on and emitting RF energy (ESM/RWR hook).</summary>
    public bool EmittingRadar => _seekerOn && Settings != null && Settings.SeekerKind == MissileSeekerKind.ActiveRadar && _lure == DecoyState.None && !_done;
    /// <summary>Expected target size class (for ATR seeker pairing), copied from the cued track.</summary>
    public TrackSize ExpectedSize = TrackSize.Unknown;
    /// <summary>The ship the seeker actually paired onto (may differ from the cued track's ship).</summary>
    public Ship LockedShip { get; private set; }
    /// <summary>True if the current lock was acquired via passive Home-On-Jam.</summary>
    public bool LockedByHoj { get; private set; }
    /// <summary>The actual ship physically struck on impact (may be any ship in the missile's path, including friendlies).</summary>
    public Ship StruckShip { get; private set; }
    /// <summary>True when the missile physically impacted solid terrain (island/cliff).</summary>
    public bool HitLand { get; private set; }
    /// <summary>Number of midcourse datalink track updates received in flight.</summary>
    public int MidcourseUpdates { get; private set; }
    /// <summary>True once the missile has flown past <see cref="ExpectedTargetPoint"/> without locking any ship.</summary>
    public bool PassedExpected { get; private set; }
    private bool _trackCued, _seekerOn, _locked, _popUpDiving;
    private float _datalinkTimer, _candTime;
    private Ship _candShip;
    /// <summary>True when this missile failed its terminal P_hit roll and is steering along a physical miss offset past the hull.</summary>
    public bool WillMissTerminal { get; private set; }
    /// <summary>Live lateral maneuver G-load (from terminal weaves or hard turns).</summary>
    public float CurrentLateralG { get; private set; }
    private Vector3 _prevVelForG;
    /// <summary>Effective terminal P_hit evaluated on seeker lock.</summary>
    public float EffectivePhit { get; private set; } = WeaponAccuracyModel.DefaultBasePhit;
    /// <summary>True if the warhead fuze was a dud on impact (kinetic damage only).</summary>
    public bool WarheadDud { get; private set; }
    private bool _reliabilityRolled, _willFailInFlight;
    private float _failAtDistanceM;
    /// <summary>Normal-distribution aimpoint offset in target local space (Z along hull length, Y impact height).</summary>
    private Vector3 _aimOffsetLocal = new(0f, 3.5f, 0f);
    private bool _hasAimOffset;

    /// <summary>Applies weapon parameters from <paramref name="settings"/> to this missile instance.</summary>
    public void ApplySettings(NsmSettings settings)
    {
        Settings = settings ?? NsmSettings.Default;
        SeekerType = Settings.SeekerType;
        MaxRange = Settings.MaxRange;
        SeekerOnDistance = Settings.SeekerOnDistance;
        SeekerConeWidth = Settings.SeekerConeWidth;
        SeekerRange = Settings.SeekerRange;
        GuidanceMode = Settings.GuidanceMode;
        TerminalProfile = Settings.AllowPopUp ? Settings.DefaultTerminalProfile : MissileTerminalProfile.SeaSkim;
        HomeOnJam = Settings.AllowHomeOnJam && Settings.DefaultHomeOnJam;
        BolEnableDistance = Settings.BolEnableDistance;
        if (Settings.CruiseAltitude > 1f) CruiseAlt = Settings.CruiseAltitude;
        if (Settings.TerminalAltitude > 1f) TerminalAlt = Settings.TerminalAltitude;
        if (Settings.CruiseSpeed > 50f) CruiseSpeed = Settings.CruiseSpeed;
    }

    /// <summary>
    /// Cues this missile in RBL mode from a radar track instead of a ground-truth ship. The launch aimpoint is computed
    /// strictly from the track's estimated position and velocity; <see cref="Target"/> stays null until the seeker
    /// acquires and pairs onto a real ship in the terminal basket.
    /// </summary>
    public void CueFromTrack(RadarTrack track, Ship launcher = null, MissileGuidanceMode? mode = null, NsmSettings settings = null)
    {
        if (settings != null) ApplySettings(settings);
        _trackCued = true;
        LaunchMode = MissileLaunchMode.Rbl;
        CuedTrack = track;
        LauncherShip = launcher;
        LaunchSide = launcher != null ? launcher.Side : (track?.Side ?? -1);
        GuidanceMode = mode ?? Settings.GuidanceMode;
        ExpectedSize = track?.Size ?? TrackSize.Unknown;
        Target = null;
        LockedShip = null;
        LockedByHoj = false;
        _locked = false;
        _popUpDiving = false;
        PassedExpected = false;
        if (track != null)
        {
            Vector3 from = IsInsideTree() ? GlobalPosition : _tubeStart;
            Vector3 trackNow = TrackFiles.EstimateNow(track);
            if (Waypoints.Count > 0)
            {
                // Account for full waypoint route length when leading a moving target (critical for Fire-and-Forget Harpoon!)
                Vector3 ip = trackNow with { Y = 0f };
                float speed = Mathf.Max(CruiseSpeed, 50f);
                float maxT = Mathf.Max(MaxRange / speed, 10f);
                for (int iter = 0; iter < 3; iter++)
                {
                    float pathLen = Weapons.Strike.TotStrikePackage.ComputePathLengthM(from, Waypoints, ip);
                    float leadT = Mathf.Clamp(pathLen / speed, 0f, maxT);
                    ip = (trackNow with { Y = 0f }) + (track.Velocity with { Y = 0f }) * leadT;
                }
                ExpectedTargetPoint = ip;
            }
            else
            {
                ExpectedTargetPoint = NsmGuidance.PredictIntercept(from, trackNow, track.Velocity, CruiseSpeed, MaxRange);
            }
        }
    }

    /// <summary>
    /// Cues this missile in Bearing-Only Launch (BOL) mode: flies any waypoints, then down <paramref name="bearingDir"/>;
    /// enables its seeker after flying <paramref name="enableDistance"/> (m) and ditches at <paramref name="destructRange"/> (m).
    /// </summary>
    public void CueBol(Vector3 bearingDir, float enableDistance, float destructRange, Ship launcher = null, NsmSettings settings = null)
    {
        if (settings != null) ApplySettings(settings);
        _trackCued = true;
        LaunchMode = MissileLaunchMode.Bol;
        GuidanceMode = MissileGuidanceMode.FireAndForget;
        CuedTrack = null;
        LauncherShip = launcher;
        LaunchSide = launcher != null ? launcher.Side : -1;
        BolDirection = (bearingDir with { Y = 0f }).LengthSquared() > 1e-4f ? (bearingDir with { Y = 0f }).Normalized() : Vector3.Forward;
        BolEnableDistance = Mathf.Max(enableDistance, 500f);
        MaxRange = Mathf.Clamp(destructRange, BolEnableDistance + 1000f, Settings.MaxRange);
        ExpectedSize = TrackSize.Unknown;
        ExpectedTargetPoint = null;
        Target = null;
        LockedShip = null;
        LockedByHoj = false;
        _locked = false;
        _popUpDiving = false;
        PassedExpected = false;
    }

    // state
    public float T { get; private set; }
    public string Phase { get; private set; } = "tube";
    public Vector3 Velocity { get; private set; }
    public float Speed { get; private set; }
    private Vector3 _tubeStart, _tubeDir;
    /// <summary>The launch cell (rides with the ship, including its roll and pitch). While in the canister the
    /// missile slides along the cell's own axis, so it stays inside the canister whatever the ship does.</summary>
    public Node3D TubeFrame;
    private Transform3D _tubeLocal;
    private float _psi, _gamma;          // heading (rad, atan2(x, -z) i.e. 0 = -Z, clockwise) and flight path angle
    private float _aLat, _gammaRate, _bank;
    private int _wp;
    private float _apex;
    private Vector3 _prevLos;
    private bool _hasLos, _done, _onLine;
    private float _lineT;
    private Vector3 _lineU, _lineP;

    // model
    private Node3D _model, _wingL, _wingR, _booster, _exB, _exS;
    private readonly List<(Node3D Node, Quaternion RestRot, Vector3 FoldAxis)> _tailFins = new();
    private float _wingRestYL = 0.15f;
    private readonly System.Collections.Generic.List<MeshInstance3D> _farMeshes = new();
    private AudioStreamPlayer3D _flightSfx;
    /// <summary>Far LOD never drawn narrower than this angle (rad, ~2.5 px at 1080p): a 0.66 m body is under a
    /// pixel from RTS height, so without it the missile vanished once the booster trail ended.</summary>
    private const float FarMinAngle = 0.002f, BodyWidth = 0.66f;
    private MeshInstance3D _flameOuter, _flameCore;
    private Fx.Fx.Emitter _trail, _sparks, _sustTrail, _sustGlow;
    private Fx.Fx.FlashLight _light;
    private Quaternion _wingRestL, _wingRestR;

    public const float BurnTime = 2.9f, SepTime = 3.2f;
    public float TubeLength = 4.3f;
    private float _exitT;

    public static Missile Create(Transform3D tube)
    {
        var m = new Missile { Name = "NSM" };
        m._tubeStart = tube.Origin;
        m._tubeDir = (-tube.Basis.Z).Normalized();
        return m;
    }

    private bool _inFlight, _airDropped, _vlsPitchOver;
    /// <summary>When true (land-launched NSM from NMESIS), climbs over island terrain and descends to sea-skim over water.</summary>
    public bool OverlandTransit;
    private float _dropDuration = 0.9f, _dropTimer;

    /// <summary>A missile already in cruise (booster gone, wings out) at a point, heading along dir.</summary>
    public static Missile CreateInFlight(Vector3 at, Vector3 dir, float speed = 290f)
    {
        var m = Create(new Transform3D(Basis.LookingAt(dir, Vector3.Up), at));
        m._inFlight = true;
        m.Speed = speed;
        return m;
    }

    /// <summary>
    /// An air-launched boosterless missile (e.g. AGM-84D Harpoon from a P-8A pylon): detaches cleanly from the
    /// aircraft at its exact velocity, free-falls under gravity for <paramref name="dropDuration"/> s to safely clear
    /// the wing, then ignites its turbojet sustainer and glides down to sea-skim cruise.
    /// </summary>
    public static Missile CreateAirDropped(Vector3 at, Vector3 dir, float speed = 190f, float dropDuration = 0.9f)
    {
        var m = Create(new Transform3D(Basis.LookingAt(dir, Vector3.Up), at));
        m._airDropped = true;
        m._dropDuration = Mathf.Max(dropDuration, 0.2f);
        m.Speed = speed;
        return m;
    }

    /// <summary>Flight log for checks: t, x, y, z, lateral g, phase.</summary>
    public System.Text.StringBuilder Log;

    public override void _Ready()
    {
        string modelPath = !string.IsNullOrEmpty(Settings?.ModelPath) ? Settings.ModelPath : "res://assets/weapons/nsm/nsm.gltf";
        if (DisplayServer.GetName() != "headless" && ResourceLoader.Exists(modelPath) && GD.Load<PackedScene>(modelPath) is PackedScene ps)
        {
            _model = ps.Instantiate<Node3D>();
            AddChild(_model);
            _wingL = (_model.FindChild("NSM_Wing_L", true, false) ?? _model.FindChild("Wing_L", true, false)) as Node3D;
            _wingR = (_model.FindChild("NSM_Wing_R", true, false) ?? _model.FindChild("Wing_R", true, false)) as Node3D;
            _booster = (_model.FindChild("NSM_Booster", true, false)
                ?? _model.FindChild("YJ18_Booster", true, false)
                ?? _model.FindChild("Booster", true, false)) as Node3D;
            _exB = _model.FindChild("Exhaust_Booster", true, false) as Node3D;
            _exS = _model.FindChild("Exhaust_Sustainer", true, false) as Node3D;
            if (_exB == null) { _exB = new Node3D { Name = "Exhaust_Booster", Position = new Vector3(0f, 0f, 2.75f) }; _model.AddChild(_exB); }
            if (_exS == null) { _exS = new Node3D { Name = "Exhaust_Sustainer", Position = new Vector3(0f, 0f, 2.75f) }; _model.AddChild(_exS); }
            _wingRestL = _wingL?.Quaternion ?? Quaternion.Identity;
            _wingRestR = _wingR?.Quaternion ?? Quaternion.Identity;
            if (_wingL != null) _wingRestYL = _wingL.Position.Y;
            _tailFins.Clear();
            // Optional folding cruciform tail fins (e.g. YJ-18 Fin_1..4: fold flat forward/aft in tube, snap out on deploy)
            for (int fi = 1; fi <= 4; fi++)
            {
                if ((_model.FindChild($"Fin_{fi}", true, false) ?? _model.FindChild($"TailFin_{fi}", true, false)) is Node3D fin)
                {
                    // Hinge axis is tangent to the missile body circumference at the fin root (so +82 deg folds fin flush forward along fuselage!)
                    Vector3 radial = new Vector3(fin.Position.X, fin.Position.Y, 0f);
                    Vector3 foldAxis = radial.LengthSquared() > 1e-5f
                        ? radial.Normalized().Cross(Vector3.Forward).Normalized()
                        : Vector3.Right;
                    _tailFins.Add((fin, fin.Quaternion, foldAxis));
                }
            }
            SetWings(0f);
            foreach (Node n in _model.FindChildren("*", "MeshInstance3D", true, false))
            {
                var mi = (MeshInstance3D)n;
                bool far = mi.Name.ToString().EndsWith("Far");
                if (far) _farMeshes.Add(mi);
                mi.VisibilityRangeBegin = far ? 500f : 0f;
                mi.VisibilityRangeEnd = far ? 0f : 500f;
                mi.VisibilityRangeBeginMargin = mi.VisibilityRangeEndMargin = 40f;
                mi.VisibilityRangeFadeMode = GeometryInstance3D.VisibilityRangeFadeModeEnum.Self;
                mi.CastShadow = far ? GeometryInstance3D.ShadowCastingSetting.Off : GeometryInstance3D.ShadowCastingSetting.On;
            }

            // Booster flame: outer plume ~7.5 m (two missile lengths, as in the launch photo) and a white core.
            _flameOuter = Fx.Fx.Flame(5f, new Color(1f, 0.92f, 0.75f), new Color(1f, 0.66f, 0.22f), new Color(1f, 0.3f, 0.05f), 0f);
            _flameOuter.Scale = new Vector3(0.36f, 0.36f, 7.5f);
            _exB.AddChild(_flameOuter);
            _flameCore = Fx.Fx.Flame(14f, new Color(1f, 0.97f, 0.9f), new Color(1f, 0.88f, 0.6f), new Color(1f, 0.6f, 0.2f), 1f);
            _flameCore.Scale = new Vector3(0.13f, 0.13f, 3f);
            _exB.AddChild(_flameCore);

            // Thick white-grey booster trail: lumpy puffs, 0.6 m at the nozzle -> ~6 m, lingering ~22 s in the wind.
            _trail = Fx.Fx.Make(new Fx.Fx.Spec
            {
                Amount = 7000, LifeMin = 16f, LifeMax = 24f, EmitBox = new Vector3(0.15f, 0, 0), Direction = Vector3.Back, Spread = 25f,
                SpeedMin = 2f, SpeedMax = 6f, Inherit = 0.08f, Tau = 1.2f, Wind = Fx.Fx.WindVelocity(0.8f), RiseStart = 0.4f, RiseEnd = 0.6f, Swirl = 0.5f,
                SizeStart = 1.3f, SizeEnd = 7.5f, SizeRand = 0.35f, GrowthPow = 3.5f, FadeIn = 0.05f, FadeOut = 0.45f, Opacity = 0.85f,
                ColorStart = new Color(0.86f, 0.85f, 0.82f), ColorEnd = new Color(0.8f, 0.8f, 0.79f),
                Emission = 3.5f, EmissionDecay = 0.18f, EmissionColor = new Color(1f, 0.55f, 0.2f), Roundness = 0.5f, Translucency = 0.5f,
                VisibleRadius = 900f, MinAngle = 0.004f, SoftDistance = 1f, FixedFps = 60,
            }, "BoosterTrail");
            _exB.AddChild(_trail);
            _sparks = Fx.Fx.Make(new Fx.Fx.Spec
            {
                Amount = 90, LifeMin = 0.2f, LifeMax = 0.45f, EmitBox = new Vector3(0.12f, 0, 0), Direction = Vector3.Back, Spread = 12f,
                SpeedMin = 20f, SpeedMax = 45f, Inherit = 0.85f, Tau = 0.6f, Gravity = new Vector3(0, -9.8f, 0),
                SizeStart = 0.06f, SizeEnd = 0.04f, AlignVelocity = true, Stretch = 0.015f, Draw = Fx.Fx.Draw.Spark,
                Intensity = 9f, CoolTime = 0.4f, MinAngle = 0.0008f, VisibleRadius = 200f, FixedFps = 60,
            }, "BoosterSparks");
            _exB.AddChild(_sparks);

            // Sustainer: very faint thin trail plus a dull nozzle glow.
            _sustTrail = Fx.Fx.Make(new Fx.Fx.Spec
            {
                Amount = 400, LifeMin = 2f, LifeMax = 3f, EmitBox = new Vector3(0.05f, 0, 0), Direction = Vector3.Back, Spread = 8f,
                SpeedMin = 1f, SpeedMax = 3f, Tau = 0.8f, Wind = Fx.Fx.WindVelocity(0.8f), SizeStart = 0.25f, SizeEnd = 1.6f, GrowthPow = 2f,
                FadeIn = 0.05f, FadeOut = 0.7f, Opacity = 0.18f, ColorStart = new Color(0.55f, 0.52f, 0.5f), ColorEnd = new Color(0.62f, 0.6f, 0.58f),
                VisibleRadius = 3000f, MinAngle = 0.0015f, FixedFps = 60,   // stays readable from RTS height
            }, "SustainerTrail");
            _exS.AddChild(_sustTrail);
            _sustGlow = Fx.Fx.Make(new Fx.Fx.Spec
            {
                Amount = 6, LifeMin = 0.15f, LifeMax = 0.2f, EmitBox = Vector3.Zero, SpeedMin = 0f, SpeedMax = 0f, Inherit = 1f, Tau = 100f,
                SizeStart = 0.22f, SizeEnd = 0.22f, Draw = Fx.Fx.Draw.Glow, Intensity = 1.6f, CoolTime = 10f, Flicker = 0.4f,
                HotColor = new Color(1f, 0.5f, 0.15f), ColdColor = new Color(1f, 0.5f, 0.15f), MinAngle = 0.0009f, VisibleRadius = 50f,
            }, "SustainerGlow");
            _exS.AddChild(_sustGlow);

            _light = new Fx.Fx.FlashLight
            {
                LightColor = new Color(1f, 0.72f, 0.38f), OmniRange = 40f, Peak = 14f, Hold = 0.15f, Decay = 0.25f, Steady = 7f, Flicker = 0.35f, Life = 1e9f,
                ShadowEnabled = false, OmniAttenuation = 1.4f,
            };
            _exB.AddChild(_light);
            _light.Position = new Vector3(0, 0, 1.2f);
        }

        GlobalPosition = _tubeStart;
        _psi = Mathf.Atan2(_tubeDir.X, -_tubeDir.Z);
        _gamma = Mathf.Asin(Mathf.Clamp(_tubeDir.Y, -1f, 1f));
        Velocity = Vector3.Zero;
        if (!_inFlight && !_airDropped && _tubeStart.Y < -0.5f)
        {
            // Submerged VLS launch (e.g. Virginia-class Tomahawk): broach vertically through the water column first!
            Phase = "broach";
            _tubeDir = Vector3.Up;
            _gamma = Mathf.DegToRad(88f);
            Vector3 aim0 = ExpectedTargetPoint ?? (Target?.GlobalPosition ?? (_tubeStart + Vector3.Forward * 5000f));
            Vector3 flat0 = (aim0 - _tubeStart) with { Y = 0f };
            if (flat0.LengthSquared() > 1f) _psi = Mathf.Atan2(flat0.X, -flat0.Z);
            if (_trail != null) _trail.Emitting = false;
            if (_sparks != null) _sparks.Emitting = false;
            if (_flameOuter != null) _flameOuter.Visible = false;
            if (_flameCore != null) _flameCore.Visible = false;
            if (_light != null) _light.Visible = false;
        }
        Orient(0f);
        if (Phase != "broach")
        {
            if (_trail != null) { _trail.Emitting = true; _trail.ResetTrail(); }
            if (_sparks != null) _sparks.Emitting = true;
        }
        if (_inFlight || _airDropped)
        {
            if (_trail != null) { _trail.Emitting = false; _trail.QueueFree(); _trail = null; }
            if (_sparks != null) { _sparks.Emitting = false; _sparks = null; }
            if (_flameOuter != null) _flameOuter.Visible = false;
            if (_flameCore != null) _flameCore.Visible = false;
            _burnFade = 0f;
            _light?.QueueFree();
            if (_booster != null) _booster.Visible = false;
            if (_model != null)
                foreach (Node n in _model.FindChildren("*Booster*", "", true, false))
                    if (n is Node3D b3) b3.Visible = false;
            SetWings(1f);
            Velocity = DirOf(_psi, _gamma) * Speed;
            if (_airDropped)
            {
                Phase = "drop";
                _dropTimer = 0f;
                T = SepTime + 1f;
                if (_sustTrail != null) _sustTrail.Emitting = false;
                if (_sustGlow != null) _sustGlow.Emitting = false;
            }
            else
            {
                T = SepTime + 1f;
                Phase = "cruise";
                if (_sustTrail != null) _sustTrail.Emitting = true;
                if (_sustGlow != null) _sustGlow.Emitting = true;
            }
        }
        AnyLaunched?.Invoke(this);
    }

    private void SetWings(float deploy01)
    {
        float k = 1f - Mathf.SmoothStep(0f, 1f, deploy01);
        float over = deploy01 > 0.85f ? Mathf.Sin((deploy01 - 0.85f) / 0.15f * Mathf.Pi) * 0.06f : 0f;   // small overshoot settle
        if (_wingL != null && _wingR != null)
        {
            // Wings fold aft over the top of the body (about the hinge's vertical axis); the left one rides 2.5 cm higher.
            _wingR.Quaternion = new Quaternion(Vector3.Up, -Mathf.Pi * 0.5f * k + over) * _wingRestR;
            _wingL.Quaternion = new Quaternion(Vector3.Up, Mathf.Pi * 0.5f * k - over) * _wingRestL;
            _wingL.Position = new Vector3(_wingL.Position.X, _wingRestYL + 0.025f * k, _wingL.Position.Z);
        }
        foreach (var (fin, rest, axis) in _tailFins)
            fin.Quaternion = new Quaternion(axis, Mathf.DegToRad(82f) * k) * rest;
    }

    private Vector3 DirOf(float psi, float gamma) =>
        new Vector3(Mathf.Sin(psi) * Mathf.Cos(gamma), Mathf.Sin(gamma), -Mathf.Cos(psi) * Mathf.Cos(gamma));

    private void Orient(float dt)
    {
        // in the canister the body lies along the tube; the ship's own speed must not swing the nose
        Vector3 f = Phase == "tube" || Phase == "broach" || Velocity.LengthSquared() <= 1f ? _tubeDir : Velocity.Normalized();
        // Safe non-collinear up vector when pointing nearly straight up (vertical VLS broach/boost!)
        Vector3 up = Mathf.Abs(f.Dot(Vector3.Up)) > 0.94f
            ? new Vector3(-Mathf.Sin(_psi), 0f, Mathf.Cos(_psi))
            : Vector3.Up;
        var basis = Basis.LookingAt(f, up);
        float bankTarget = Phase == "broach" || _vlsPitchOver ? 0f : -Mathf.Atan2(_aLat, G);
        float maxRoll = Mathf.DegToRad(150f) * dt;
        _bank = Mathf.MoveToward(_bank, bankTarget, maxRoll);
        basis = new Basis(f, _bank) * basis;
        GlobalBasis = basis;
    }

    private static float Wrap(float a) => Mathf.PosMod(a + Mathf.Pi, Mathf.Tau) - Mathf.Pi;

    public override void _Process(double delta)
    {
        // fixed sub-steps so guidance and timing do not depend on the frame rate or time scale
        float left = (float)delta;
        while (left > 1e-5f && !_done)
        {
            float h = Mathf.Min(left, 0.02f);
            left -= h;
            Step(h);
        }
        // trails once per rendered frame with the whole frame's movement, so the puffs of one frame spread
        // over the full segment (per-sub-step calls left only the last 20 ms covered: beaded trails)
        if (!IsInstanceValid(this) || IsQueuedForDeletion()) return;
        float fd = (float)delta;
        foreach (var e in new[] { _trail, _sparks, _sustTrail })
            if (e != null && IsInstanceValid(e)) e.Trail(fd);
        if (GetViewport().GetCamera3D() is Camera3D cam)
        {
            float k = Mathf.Max(1f, GlobalPosition.DistanceTo(cam.GlobalPosition) * FarMinAngle / BodyWidth);
            foreach (var mi in _farMeshes)
                if (IsInstanceValid(mi)) mi.Scale = new Vector3(k, k, k);
        }
    }

    private void Step(float dt)
    {
        T += dt;
        float t = T;

        // ---------------------------------------------------------------- propulsion
        if (Phase == "broach")
        {
            // Submerged capsule rises straight up vertically through the ocean until broaching the surface!
            Speed = 26f;
            _tubeDir = Vector3.Up;
            Velocity = Vector3.Up * Speed;
            GlobalPosition += Velocity * dt;
            _gamma = Mathf.DegToRad(88f);
            Orient(dt);
            if (GlobalPosition.Y >= 0.4f)
            {
                Vector3 surf = new(GlobalPosition.X, 0f, GlobalPosition.Z);
                Node world = GetParent() ?? this;
                // Big unmistakable broach water splash + dense white launch steam/smoke plume!
                Splash.Water(world, surf, 2.4f);
                Splash.Water(world, surf + new Vector3(1.8f, 0f, -1.5f), 1.7f);
                Fx.Fx.Burst(world, new Fx.Fx.Spec
                {
                    Amount = 22, LifeMin = 3.5f, LifeMax = 6.0f, EmitBox = new Vector3(1.2f, 0.5f, 1.2f),
                    Direction = Vector3.Up, Spread = 48f, SpeedMin = 6f, SpeedMax = 18f,
                    Tau = 0.65f, Wind = Fx.Fx.WindVelocity(0.8f), SizeStart = 2.0f, SizeEnd = 10.5f, Opacity = 0.88f,
                    ColorStart = new Color(0.95f, 0.96f, 0.98f), ColorEnd = new Color(0.86f, 0.88f, 0.90f), VisibleRadius = 600f,
                }, surf + Vector3.Up * 1.2f);

                T = 0.20f;
                _exitT = 0.20f;
                Phase = "boost";
                _vlsPitchOver = true;
                Speed = 38f;
                Vector3 aim0 = ExpectedTargetPoint ?? (Target?.GlobalPosition ?? (GlobalPosition + Vector3.Forward * 5000f));
                Vector3 flat0 = (aim0 - GlobalPosition) with { Y = 0f };
                if (flat0.LengthSquared() > 1f) _psi = Mathf.Atan2(flat0.X, -flat0.Z);
                _gamma = Mathf.DegToRad(82f);
                Velocity = DirOf(_psi, _gamma) * Speed;
                if (_trail != null) { _trail.Emitting = true; _trail.ResetTrail(); }
                if (_sparks != null) _sparks.Emitting = true;
                if (_flameOuter != null) _flameOuter.Visible = true;
                if (_flameCore != null) _flameCore.Visible = true;
                if (_light != null) _light.Visible = true;
                Sfx.Play(world, Sfx.Launch, GlobalPosition);
                _flightSfx = Sfx.Play(this, Sfx.Flight, Vector3.Zero, attach: true, fadeIn: 1.0f);
            }
            return;
        }
        if (Phase == "drop")
        {
            _dropTimer += dt;
            Velocity += Vector3.Down * G * dt;
            GlobalPosition += Velocity * dt;
            Speed = Velocity.Length();
            _psi = Mathf.Atan2(Velocity.X, -Velocity.Z);
            _gamma = Mathf.Asin(Mathf.Clamp(Velocity.Y / Mathf.Max(Speed, 1f), -1f, 1f));
            Orient(dt);
            if (_dropTimer >= _dropDuration)
            {
                Phase = "cruise";
                if (_sustTrail != null) _sustTrail.Emitting = true;
                if (_sustGlow != null) _sustGlow.Emitting = true;
                Sfx.Play(GetParent() ?? this, Sfx.AirLaunch, GlobalPosition);
                _flightSfx = Sfx.Play(this, Sfx.Flight, Vector3.Zero, attach: true, fadeIn: 0.8f);
            }
            return;
        }
        if (Phase == "tube")
        {
            float s = 0.5f * 70f * t * t;
            Speed = 70f * t;
            if (TubeFrame != null && IsInstanceValid(TubeFrame))
            {
                if (t <= dt + 1e-4f)
                {
                    Vector3 safeUp = Mathf.Abs(_tubeDir.Dot(Vector3.Up)) > 0.98f ? Vector3.Forward : Vector3.Up;
                    _tubeLocal = TubeFrame.GlobalTransform.AffineInverse() * new Transform3D(Basis.LookingAt(_tubeDir, safeUp), _tubeStart);
                }
                Transform3D cur = TubeFrame.GlobalTransform * _tubeLocal;
                _tubeDir = (-cur.Basis.Z).Normalized();
                Velocity = _tubeDir * Speed + CarrierVelocity;
                GlobalPosition = cur.Origin + _tubeDir * s;
                if (Mathf.Abs(_tubeDir.Dot(Vector3.Up)) <= 0.98f)
                    _psi = Mathf.Atan2(_tubeDir.X, -_tubeDir.Z);
                _gamma = Mathf.Asin(Mathf.Clamp(_tubeDir.Y, -0.99f, 0.99f));
            }
            else
            {
                Velocity = _tubeDir * Speed + CarrierVelocity;
                GlobalPosition = _tubeStart + CarrierVelocity * t + _tubeDir * s;
            }
            if (s >= TubeLength)
            {
                Phase = "boost";
                if (_tubeDir.Y > 0.85f)
                {
                    _vlsPitchOver = true;
                    _gamma = Mathf.DegToRad(82f);
                    Vector3 aim0 = ExpectedTargetPoint ?? (Target?.GlobalPosition ?? (GlobalPosition + Vector3.Forward * 5000f));
                    Vector3 flat0 = (aim0 - GlobalPosition) with { Y = 0f };
                    if (flat0.LengthSquared() > 1f) _psi = Mathf.Atan2(flat0.X, -flat0.Z);
                    Velocity = DirOf(_psi, _gamma) * Mathf.Max(Speed, 38f);
                }
                _flightSfx = Sfx.Play(this, Sfx.Flight, Vector3.Zero, attach: true, fadeIn: 1.5f);
            }
            Orient(dt);
            UpdateFx(dt);
            return;
        }
        float targetCruiseSpd = Settings != null && Settings.CruiseSpeed > 50f ? Settings.CruiseSpeed : CruiseSpeed;
        if (t < BurnTime) Speed += (100f - 0.0008f * Speed * Speed) * dt;
        else Speed += (targetCruiseSpd - Speed) * dt / 7f - (t < SepTime + 1f ? 0.0006f * Speed * Speed * dt : 0f);

        // ---------------------------------------------------------------- guidance
        Vector3 pos = GlobalPosition;
        UpdateSeeker(pos, t, dt);
        // until the seeker has paired onto a ship, fly to the expected target point
        Vector3 homeOn = _locked && Target != null ? Target.GlobalPosition
            : ExpectedTargetPoint ?? (Target?.GlobalPosition ?? pos);
        bool terminal = false;
        Vector3 aim;
        float distT = 1e9f;
        float? hOverride = null;
        if (_lure != DecoyState.None)
        {
            aim = DecoyGuidance(pos, out float hDecoy);
            hOverride = hDecoy;
        }
        else if (_wp < Waypoints.Count)
        {
            aim = Waypoints[_wp];
            Vector2 to = new(aim.X - pos.X, aim.Z - pos.Z);
            // fly-by: switch early by the turn lead R tan(theta/2) so the arc rolls out on the next leg
            Vector3 next = _wp + 1 < Waypoints.Count ? Waypoints[_wp + 1] : (Target != null || ExpectedTargetPoint != null ? homeOn : aim);
            Vector2 leg = new(next.X - aim.X, next.Z - aim.Z);
            float theta = to.Length() > 1f && leg.Length() > 1f ? to.AngleTo(leg) : 0f;
            float wpCruiseG = Mathf.Max(Settings?.CruiseMaxG ?? 8f, 4f);
            float aMax = wpCruiseG * G;
            float lead = Mathf.Min(Speed * Speed / aMax * Mathf.Tan(Mathf.Abs(theta) * 0.5f), 900f);
            if (to.Length() < Mathf.Max(lead, 60f)) _wp++;
        }
        else if (!_locked && LaunchMode == MissileLaunchMode.Bol)
        {
            aim = pos + BolDirection * 2000f;
        }
        else if (!_locked && ExpectedTargetPoint is Vector3 exp)
        {
            Vector3 toExp = (exp - pos) with { Y = 0f };
            float dExp = toExp.Length();
            Vector3 fwdFlat = DirOf(_psi, 0f);
            if (!PassedExpected && (dExp < 150f || (dExp < 600f && toExp.Dot(fwdFlat) < 0f)))
                PassedExpected = true;
            aim = PassedExpected ? pos + fwdFlat * 1000f : exp;     // once past an empty basket, fly straight until lock or fuel out
        }
        else if (Target != null && _locked)
        {
            aim = TargetAimWorld(Target);
            terminal = true;
        }
        else
        {
            aim = pos + DirOf(_psi, 0) * 1000f;
        }
        if (Target != null && _lure == DecoyState.None)
        {
            Vector3 tRef = _locked ? TargetAimWorld(Target) : Target.GlobalPosition;
            distT = new Vector2(tRef.X - pos.X, tRef.Z - pos.Z).Length();
        }

        float cruiseG = Mathf.Max(Settings?.CruiseMaxG ?? 8f, 4f);
        float termG = Mathf.Max(Settings?.TerminalMaxG ?? 12f, cruiseG);
        float aLimit = (terminal ? termG : cruiseG) * G;
        float aCmd;
        if (t < 0.5f)
            aCmd = 0f;                                         // hold the launch line while the missile clears the ship
        else if (_lure is DecoyState.Through or DecoyState.Ditching)
            aCmd = 0f;                                         // straight on along the line through the cloud
        else if (terminal && Target != null)
        {
            // Two-pass predicted intercept point against the missile's normal-distributed hull aimpoint.
            Vector3 tv = Target.Forward * Target.Speed;
            Vector3 aimPos = TargetAimWorld(Target);
            float tgo = distT / Mathf.Max(Speed, 50f);
            Vector3 ip = aimPos + tv * tgo;
            tgo = new Vector2(ip.X - pos.X, ip.Z - pos.Z).Length() / Mathf.Max(Speed, 50f);
            ip = aimPos + tv * tgo;
            Vector3 to = (ip - pos) with { Y = 0 };
            float err = Wrap(Mathf.Atan2(to.X, -to.Z) - _psi);
            bool doWeave = Settings?.TerminalWeave ?? true;

            if (!doWeave)
            {
                // Direct high-authority proportional navigation + intercept lead (Harpoon RGM-84D)
                Vector3 los = (aimPos - pos) with { Y = 0 };
                float losDist = los.Length();
                float losRate = 0f;
                if (losDist > 5f)
                {
                    Vector3 vRel = (tv - Velocity) with { Y = 0 };
                    losRate = (-los.Z * vRel.X + los.X * vRel.Z) / (losDist * losDist);
                }
                float pnCmd = 4.0f * Speed * losRate;
                float leadCmd = err * Speed / 0.65f;
                aCmd = Mathf.Abs(err) > Mathf.DegToRad(8f) ? leadCmd : pnCmd + err * Speed / 1.2f;
            }
            else
            {
                if (!_onLine && Mathf.Abs(err) < Mathf.DegToRad(1.5f) && Mathf.Abs(_aLat) < 1.2f * G && to.LengthSquared() > 1f)
                {
                    _onLine = true;
                    _lineT = t;
                    _lineU = to.Normalized();
                    _lineP = ip;
                }
                if (!_onLine || distT < 380f)
                {
                    aCmd = err * Speed / 0.75f;                    // crisp intercept pursuit onto the target
                }
                else
                {
                    // Cross-track tracking of the live intercept line with an evasive weave (NSM)
                    if (to.LengthSquared() > 1f) { _lineU = to.Normalized(); _lineP = ip; }
                    Vector3 u = _lineU;
                    Vector3 n = new Vector3(-u.Z, 0, u.X);         // right of the line
                    Vector3 rel = pos - _lineP;
                    float e = rel.Dot(n);
                    float eDot = Velocity.Dot(n);
                    float fade = Mathf.Clamp((distT - 400f) / 1000f, 0f, 1f);
                    float W(float tt) => 15f * Mathf.SmoothStep(0f, 1f, (tt - _lineT) / 2f) * fade
                        * Mathf.Sin((tt - _lineT) * Mathf.Tau / 3.6f + Seed * 6.28f) * (0.75f + 0.25f * Mathf.Sin(tt * 0.7f + Seed * 3f));
                    const float h2 = 0.02f, wn = 1.2f, zeta = 0.95f;
                    float w0 = W(t), wd = (W(t + h2) - W(t - h2)) / (2 * h2), wdd = (W(t + h2) - 2 * w0 + W(t - h2)) / (h2 * h2);
                    float track = wn * wn * (w0 - e) + 2f * zeta * wn * (wd - eDot) + wdd;
                    aCmd = Mathf.Lerp(err * Speed / 0.75f, track, Mathf.SmoothStep(0f, 1f, (t - _lineT) / 1.5f));
                }
            }
        }
        else
        {
            float psiD = Mathf.Atan2(aim.X - pos.X, -(aim.Z - pos.Z));
            aCmd = Wrap(psiD - _psi) * Speed / 0.95f;
        }
        aCmd = Mathf.Clamp(aCmd, -aLimit, aLimit);
        float jerkTau = terminal ? 0.14f : 0.28f;
        _aLat = Mathf.MoveToward(_aLat, aCmd, aLimit / jerkTau * dt);   // jerk limit: g ramps smoothly in and out
        _psi += _aLat / Mathf.Max(Speed, 30f) * dt;

        // Overland terrain-clearance -> sea-skimming descent for land-based launchers (NMESIS)
        if (OverlandTransit && !terminal && _lure == DecoyState.None && t >= 0.4f)
        {
            Vector3 fwdFlat = new(Mathf.Sin(_psi), 0f, -Mathf.Cos(_psi));
            float maxLand = -999f;
            foreach (float look in new[] { 0f, 220f, 550f, 1050f, 1750f })
            {
                Vector3 sp = pos + fwdFlat * look;
                float gh = World.TerrainWorld.SampleGroundHeight(new Vector2(sp.X, sp.Z));
                if (gh > maxLand) maxLand = gh;
            }
            if (maxLand > 0.5f)
                hOverride = Mathf.Max(140f, maxLand + 85f);
        }

        // vertical: pitch program in boost, then critically damped altitude hold (or Harpoon Pop-Up climb & dive)
        float h = pos.Y;
        float cruiseAlt = Settings != null && Settings.CruiseAltitude > 1f ? Settings.CruiseAltitude : CruiseAlt;
        float gammaCmd;
        // Never initiate a fresh Pop-Up climb if already too close to the ship (< 1150 m) — stay sea-skimming into the hull!
        bool canPopUp = terminal && Target != null && TerminalProfile == MissileTerminalProfile.PopUp
            && Settings != null && Settings.AllowPopUp && distT < Settings.PopUpStartDistance
            && (_popUpDiving || h > cruiseAlt + 12f || distT > 1150f);
        bool popUpActive = canPopUp;
        if (_lure == DecoyState.Ditching)
            gammaCmd = Mathf.DegToRad(-12f);                     // fuel gone: nose over into the sea
        else if (_vlsPitchOver)
        {
            // Crisp vertical VLS pitch-over: tilt smoothly from 82° vertical to level (0°) cruise over ~2.0 s!
            float pFrac = Mathf.Clamp((t - 0.35f) / 2.0f, 0f, 1f);
            gammaCmd = Mathf.Lerp(Mathf.DegToRad(82f), 0f, Mathf.SmoothStep(0f, 1f, pFrac));
            if (pFrac >= 1f && _gamma <= Mathf.DegToRad(6f)) _vlsPitchOver = false;
        }
        else if (hOverride is float hd && (t >= 1.6f || OverlandTransit))
            gammaCmd = Mathf.Clamp(Mathf.Atan2(hd - h, Speed * (OverlandTransit ? 1.6f : 2.5f)), Mathf.DegToRad(-10f), Mathf.DegToRad(OverlandTransit ? 22f : 8f));
        else if (t < 0.3f) gammaCmd = _gamma;
        else if (t < 1.6f)
            gammaCmd = Mathf.Lerp(Mathf.DegToRad(22f), 0f, Mathf.SmoothStep(0f, 1f, (t - 0.3f) / 1.3f));
        else if (popUpActive)
        {
            float apex = Mathf.Max(Settings.PopUpApexHeight, 40f);
            // Begin pitch-over early enough to crest cleanly and dive onto the deck (never overfly!)
            if (!_popUpDiving && (h >= apex * 0.65f || distT < Mathf.Max(Settings.PopUpStartDistance * 0.65f, 1100f)))
                _popUpDiving = true;
            if (!_popUpDiving)
                gammaCmd = Mathf.Clamp(Mathf.Atan2(apex - h, Mathf.Max(distT * 0.28f, 160f)), Mathf.DegToRad(10f), Mathf.DegToRad(26f));
            else
            {
                // Track exact 3D elevation angle to the target's deck/superstructure with steep terminal authority
                float targetY = Mathf.Clamp(_aimOffsetLocal.Y + 1.5f, 3.0f, 6.5f);
                gammaCmd = Mathf.Clamp(Mathf.Atan2(targetY - h, Mathf.Max(distT, 10f)), Mathf.DegToRad(-52f), Mathf.DegToRad(0f));
            }
        }
        else
        {
            float termAlt = Settings != null && Settings.TerminalAltitude > 1f ? Settings.TerminalAltitude : TerminalAlt;
            float hT = terminal && distT < 4500f ? termAlt : cruiseAlt;
            if (terminal && Target != null && distT < 350f) hT = Mathf.Lerp(_aimOffsetLocal.Y, hT, distT / 350f);
            // Smooth proportional descent to cruise altitude; predictive flare prevents ever overshooting into the ocean
            float maxDownDeg = Settings != null && h > Settings.AirDescentAbove
                ? -Mathf.Lerp(7f, Settings.AirDescentMaxDive, Mathf.Clamp((h - Settings.AirDescentAbove) / 140f, 0f, 1f))
                : h > hT + 20f ? -7f : -4f;
            gammaCmd = Mathf.Clamp(Mathf.Atan2(hT - h, Speed * (h > hT + 20f ? 2.6f : 3.0f)), Mathf.DegToRad(maxDownDeg), Mathf.DegToRad(8f));
            float vY = Speed * Mathf.Sin(_gamma);
            if (vY < -1f && h + vY * 2.2f < hT - 1f)
                gammaCmd = Mathf.Max(gammaCmd, Mathf.DegToRad(h < hT ? 6f : 1f));
        }
        float sinkRate = Speed * Mathf.Sin(_gamma);
        bool urgentFlare = !popUpActive && _lure != DecoyState.Ditching && sinkRate < -2f && h + sinkRate * 2.2f < cruiseAlt;
        bool flaring = urgentFlare || (h < 180f && _gamma < Mathf.DegToRad(-4f) && gammaCmd > _gamma);
        float gRate = (gammaCmd - _gamma) / (_vlsPitchOver ? 0.14f : popUpActive ? 0.10f : urgentFlare ? 0.16f : flaring ? 0.25f : 0.5f);
        float gLimit = _vlsPitchOver ? 14f : popUpActive ? 16f : urgentFlare ? 9f : flaring ? 6f : gammaCmd > _gamma ? 2.5f : (t < SepTime ? 3f : 1.5f);
        float gRateMax = gLimit * G / Mathf.Max(Speed, 30f);
        gRate = Mathf.Clamp(gRate, -gRateMax, gRateMax);
        _gammaRate = Mathf.MoveToward(_gammaRate, gRate, gRateMax / (popUpActive ? 0.08f : 0.35f) * dt);
        _gamma += _gammaRate * dt;
        _apex = Mathf.Max(_apex, h);

        Vector3 prevPos = pos;
        Velocity = DirOf(_psi, _gamma) * Speed;
        pos += Velocity * dt;
        GlobalPosition = pos;
        Orient(dt);
        if (Phase != "tube") Flown += Speed * dt;
        if (Flown >= MaxRange && _lure != DecoyState.Ditching)
        {
            _lure = DecoyState.Ditching;
            GD.Print($"NSM fuel out t={t:0.00} flown={Flown:0} m at {pos}");
        }

        Log?.AppendLine($"{t:0.000},{pos.X:0.00},{pos.Y:0.00},{pos.Z:0.00},{_aLat / G:0.000},{Phase},{Speed:0.0},{Mathf.RadToDeg(_bank):0.0}");

        // ---------------------------------------------------------------- events
        if (Phase == "boost" && t >= BurnTime) { Phase = "coast"; GD.Print($"NSM burnout t={t:0.00} alt={h:0.0} speed={Speed:0} apex={_apex:0.0}"); }
        if (Phase == "coast" && t >= SepTime) SeparateBooster();
        if (Phase == "cruise" && t < SepTime + 0.45f) SetWings((t - SepTime - 0.1f) / 0.3f);
        UpdateFx(dt);

        if (Phase != "tube")
        {
            float instG = TargetManeuverModel.ComputeLateralG(_prevVelForG, Velocity, dt);
            CurrentLateralG = Mathf.Lerp(CurrentLateralG, instG, Mathf.Clamp(dt * 6f, 0f, 1f));
        }
        _prevVelForG = Velocity;

        if (!_reliabilityRolled && Settings != null)
        {
            _reliabilityRolled = true;
            var r = new RandomNumberGenerator();
            r.Randomize();
            if (!WeaponAccuracyModel.RollInFlightReliability(Settings.InFlightReliability, r))
            {
                _willFailInFlight = true;
                _failAtDistanceM = r.RandfRange(1200f, Mathf.Max(2500f, Mathf.Min(MaxRange * 0.45f, 12000f)));
            }
        }
        if (_willFailInFlight && Flown >= _failAtDistanceM && Phase != "tube")
        {
            GD.Print($"{Settings?.ShortName ?? "Missile"} in-flight guidance/propulsion failure at {Flown:0} m — ditching.");
            Ditch(new Vector3(pos.X, 0f, pos.Z));
            return;
        }

        // impact / water — swept segment check against EVERY live ship so high-speed diving missiles never step over hulls!
        if (Phase != "tube")
        {
            float maxHitY = _popUpDiving ? 20f : 16f;
            foreach (var sh in Ship.All)
            {
                if (sh == null || !IsInstanceValid(sh) || !sh.IsInsideTree() || sh.Sunk) continue;
                if (sh == LauncherShip && Flown < 250f) continue;   // safe clearance off own launcher
                if (Flown < 250f && sh.Side == LaunchSide) continue; // warhead arming safety off friendly formation
                if (pos.DistanceSquaredTo(sh.GlobalPosition) > (sh.Length + 60f) * (sh.Length + 60f)) continue;
                Transform3D inv = sh.GlobalTransform.AffineInverse();
                float hb = sh.Beam * 0.5f, hl = sh.Length * 0.5f;
                for (int sub = 1; sub <= 4; sub++)
                {
                    Vector3 sp = prevPos.Lerp(pos, sub * 0.25f);
                    Vector3 lp = inv * sp;
                    if (lp.Y < maxHitY && (lp.X * lp.X) / (hb * hb * 0.65f) + (lp.Z * lp.Z) / (hl * hl * 0.85f) < 1f)
                    {
                        StruckShip = sh;
                        if (sh != Target) GD.Print($"{Settings?.ShortName ?? "Missile"} struck {sh.Name} (unintended/blocking hull!) t={t:0.00}");
                        Finish(sp, Velocity.Normalized(), true);
                        return;
                    }
                }
            }
        }
        // solid land impact (exterior terrain surface)
        if (Phase != "tube" && t > 0.5f && World.TerrainWorld.SegmentHitsLand(prevPos, pos, out Vector3 landHit))
        {
            HitLand = true;
            GD.Print($"{Settings?.ShortName ?? "Missile"} IMPACTED TERRAIN t={t:0.00} at {landHit}");
            Finish(landHit, Velocity.Normalized(), false);
            return;
        }
        if (pos.Y < 0.3f && t > 1f)
        {
            if (_lure == DecoyState.Ditching) Ditch(new Vector3(pos.X, 0, pos.Z));
            else Finish(new Vector3(pos.X, 0, pos.Z), Velocity.Normalized(), false);
        }
    }

    // ---------------------------------------------------------------- decoys
    private enum DecoyState { None, Lured, Through, Ditching }
    private DecoyState _lure = DecoyState.None;
    private IDecoy _decoy;
    private Vector3 _decoyLast;

    public bool Seduced => _lure != DecoyState.None;

    public bool Seduce(IDecoy decoy)
    {
        if (_done || _lure != DecoyState.None || decoy == null || !decoy.DecoyAlive) return false;
        _decoy = decoy;
        _decoyLast = decoy.DecoyPosition;
        _lure = DecoyState.Lured;
        _onLine = false;
        GD.Print($"NSM seduced by decoy t={T:0.00} at {GlobalPosition} decoy {_decoyLast} range {GlobalPosition.DistanceTo(_decoyLast):0} m");
        return true;
    }

    /// <summary>Steers at the decoy's centre (climbing to it if needed); once the cloud is behind, holds the
    /// heading it flew through on at cruise height until the fuel is gone.</summary>
    /// <summary>Seeker and midcourse datalink: in track-cued mode, refreshes <see cref="ExpectedTargetPoint"/> over
    /// the datalink when <see cref="GuidanceMode"/> is <see cref="MissileGuidanceMode.MidcourseUpdate"/>, activates the
    /// passive IR seeker within <see cref="SeekerOnDistance"/>, and scans all live ships to pair onto the best match by
    /// <see cref="NsmGuidance"/> rules. Legacy direct-target mode keeps the pre-assigned <see cref="Target"/>.</summary>
    private void UpdateSeeker(Vector3 pos, float t, float dt)
    {
        var settings = Settings ?? NsmSettings.Default;
        if (!_trackCued && ExpectedTargetPoint == null && Target != null)
        {
            float d = new Vector2(Target.GlobalPosition.X - pos.X, Target.GlobalPosition.Z - pos.Z).Length();
            ExpectedTargetPoint = Target.GlobalPosition + Target.Forward * Target.Speed * (d / Mathf.Max(CruiseSpeed, 50f));
        }

        // Midcourse datalink updates (RBL only, before the terminal seeker switches on)
        if (_trackCued && LaunchMode == MissileLaunchMode.Rbl && !_seekerOn && _lure == DecoyState.None && GuidanceMode == MissileGuidanceMode.MidcourseUpdate && CuedTrack != null)
        {
            _datalinkTimer += dt;
            if (_datalinkTimer >= Mathf.Max(settings.DatalinkInterval, 0.2f))
            {
                _datalinkTimer = 0f;
                if (NsmGuidance.CanReceiveUpdate(settings, GuidanceMode, CuedTrack, pos, LauncherShip, out _))
                {
                    ExpectedTargetPoint = NsmGuidance.PredictIntercept(pos, TrackFiles.EstimateNow(CuedTrack), CuedTrack.Velocity, CruiseSpeed, MaxRange);
                    if (CuedTrack.Size != TrackSize.Unknown) ExpectedSize = CuedTrack.Size;
                    PassedExpected = false;
                    MidcourseUpdates++;
                    GD.Print($"{settings.ShortName} datalink update #{MidcourseUpdates} t={t:0.00} expected={ExpectedTargetPoint.Value:0}");
                }
            }
        }

        if (!_seekerOn)
        {
            // Keep seeker off until cruise, after planned waypoints, descended out of high-altitude air-drop,
            // and past minimum arming distance; ship-launched missiles arm immediately on cruise regardless of boost apex.
            bool atCruiseAlt = !_airDropped || pos.Y <= Mathf.Max(CruiseAlt * 5f, 65f);
            bool armed = !_trackCued || (Phase == "cruise" && _wp >= Waypoints.Count && atCruiseAlt && Flown >= 600f);
            if (LaunchMode == MissileLaunchMode.Bol)
            {
                if (armed && Flown >= BolEnableDistance)
                {
                    _seekerOn = true;
                    GD.Print($"{settings.ShortName} BOL seeker on t={t:0.00} flown={Flown:0} m (emitting={EmittingRadar})");
                }
            }
            else
            {
                float dE = ExpectedTargetPoint is Vector3 e ? new Vector2(e.X - pos.X, e.Z - pos.Z).Length() : 0f;
                if (armed && (SeekerOnDistance <= 0f || ExpectedTargetPoint == null || dE <= Mathf.Max(SeekerOnDistance, 300f)))
                {
                    _seekerOn = true;
                    GD.Print($"{settings.ShortName} seeker on t={t:0.00} {dE:0} m from expected point (emitting={EmittingRadar})");
                }
            }
        }

        if (!_seekerOn || _lure != DecoyState.None) return;

        if (_trackCued)
        {
            Vector3 nose = Velocity.LengthSquared() > 1f ? Velocity.Normalized() : DirOf(_psi, _gamma);
            if (_locked)
            {
                bool dead = LockedShip == null || !IsInstanceValid(LockedShip) || !LockedShip.IsInsideTree() || LockedShip.Sunk;
                bool lost = !dead && !LockedByHoj && settings.ReacquireOnLoss && pos.DistanceTo(LockedShip.GlobalPosition) > 250f
                    && !NsmGuidance.SeekerCanSeeShip(settings, pos, nose, SeekerRange, SeekerConeWidth, LockedShip, LauncherShip);
                if (dead || lost)
                {
                    GD.Print($"{settings.ShortName} seeker lost lock on {(LockedShip != null && IsInstanceValid(LockedShip) ? LockedShip.Name : "?")} t={t:0.00}");
                    _locked = false;
                    LockedShip = null;
                    LockedByHoj = false;
                    Target = null;
                    _onLine = false;
                    _popUpDiving = false;
                    _candShip = null;
                    _candTime = 0f;
                }
            }
            if (!_locked)
            {
                Ship cand = NsmGuidance.SelectTarget(settings, pos, nose, SeekerRange, SeekerConeWidth,
                    ExpectedTargetPoint ?? (pos + nose * 5000f), ExpectedSize, LaunchSide, LauncherShip, HomeOnJam, out float score, out bool hoj);
                if (cand != null)
                {
                    if (cand == _candShip) _candTime += dt;
                    else { _candShip = cand; _candTime = dt; }
                    if (_candTime >= settings.LockConfirmTime)
                    {
                        _locked = true;
                        LockedShip = cand;
                        LockedByHoj = hoj;
                        Target = cand;
                        Ships.PartDamage.ShipPartDamage.Prewarm(cand);   // open its breakable parts before the hit
                        RollAimOffset(cand, settings);
                        _candShip = null;
                        _candTime = 0f;
                        GD.Print($"{settings.ShortName} seeker paired onto {cand.Name}{(hoj ? " [HOJ]" : "")} t={t:0.00} range={pos.DistanceTo(cand.GlobalPosition):0} m score={score:0} m aimZ={_aimOffsetLocal.Z:+0;-0} m");
                    }
                }
                else
                {
                    _candShip = null;
                    _candTime = 0f;
                }
            }
        }
        else if (!_locked && Target != null && SeekerSees(Target.GlobalPosition))
        {
            _locked = true;
            LockedShip = Target;
            Ships.PartDamage.ShipPartDamage.Prewarm(Target);   // open its breakable parts before the hit
            RollAimOffset(Target, settings);
            GD.Print($"{settings.ShortName} seeker locked the ship t={t:0.00} at {pos.DistanceTo(Target.GlobalPosition):0} m aimZ={_aimOffsetLocal.Z:+0;-0} m");
        }
    }

    private void RollAimOffset(Ship ship, NsmSettings s)
    {
        if (ship == null || s == null) return;
        var rng = new RandomNumberGenerator();
        if (Seed != 0f) rng.Seed = (ulong)Mathf.Abs(Seed * 1_000_000f) ^ (ulong)GetInstanceId();
        else rng.Randomize();
        float halfLen = ship.Length * 0.44f;
        bool isRadarSeeker = !string.Equals(s.SeekerType, "iir", StringComparison.OrdinalIgnoreCase);
        EffectivePhit = WeaponAccuracyModel.EvaluateTerminalPhit(s.BasePhit, ship, isRadarSeeker, isBallistic: false, jamming01: 0f);
        WillMissTerminal = rng.Randf() >= EffectivePhit;
        if (WillMissTerminal)
        {
            _aimOffsetLocal = WeaponAccuracyModel.RollTerminalMissOffsetLocal(ship, rng, isBallistic: false);
            _hasAimOffset = true;
            GD.Print($"{s.ShortName} terminal P_hit miss (P={EffectivePhit:0.00}) -> offset ({_aimOffsetLocal.X:+0;-0}, {_aimOffsetLocal.Z:+0;-0}) m");
            return;
        }
        float alongZ = s.AimpointSpread > 0.01f ? Mathf.Clamp(rng.Randfn(0f, s.AimpointSpread), -halfLen, halfLen) : 0f;
        float heightY = s.AimpointVerticalSpread > 0.01f ? Mathf.Clamp(3.5f + rng.Randfn(0f, s.AimpointVerticalSpread), 1.2f, 8.5f) : 3.5f;
        _aimOffsetLocal = new Vector3(0f, heightY, alongZ);
        _hasAimOffset = true;
    }

    private Vector3 TargetAimWorld(Ship ship) =>
        _hasAimOffset ? ship.GlobalTransform * new Vector3(_aimOffsetLocal.X, 0f, _aimOffsetLocal.Z) : ship.GlobalPosition;

    private Vector3 DecoyGuidance(Vector3 pos, out float hTarget)
    {
        hTarget = CruiseAlt;
        if (_lure != DecoyState.Lured) return pos + DirOf(_psi, 0) * 1000f;
        if (_decoy != null && _decoy.DecoyAlive) _decoyLast = _decoy.DecoyPosition;
        Vector3 c = _decoyLast;
        Vector3 fwd = DirOf(_psi, _gamma);
        Vector3 rel = c - pos;
        float r = _decoy?.DecoyRadius ?? 10f;
        hTarget = Mathf.Clamp(c.Y, CruiseAlt, 80f);
        // behind us now (or we are inside it and it starts to fall behind): through
        if (rel.Dot(fwd) < 0f && rel.Length() < Mathf.Max(3f * r, 60f) || rel.Dot(fwd) < -200f)
        {
            _lure = DecoyState.Through;
            GD.Print($"NSM through decoy t={T:0.00} at {pos} miss {(rel - fwd * rel.Dot(fwd)).Length():0.0} m from centre");
            if (_decoy != null && _decoy.DecoyAlive) _decoy.Passed(pos, fwd, Speed);
            _decoy = null;
            hTarget = CruiseAlt;
            return pos + DirOf(_psi, 0) * 1000f;
        }
        return c;
    }

    /// <summary>Out of fuel: a plain splash where it hits the sea, no warhead.</summary>
    private void Ditch(Vector3 at)
    {
        Node world = GetParent();
        if (Ditched != null) Ditched(this, at);
        else
        {
            // no warhead: a fast shallow hit rakes a sheet of spray along the flight, with a short column where it went in
            Splash.Water(world, at, 0.45f, Velocity);
            BlastFx.Sheet(world, at, Velocity, 45f, 9f);
        }
        Action<Missile, Vector3, Vector3, bool> keep = Impact;
        Impact = null;                       // not a warhead impact
        Finish(at, Velocity.Normalized(), false);
        Impact = keep;
    }

    private float _burnFade = 1f;

    private void UpdateFx(float dt)
    {
        if (_inFlight || _model == null) return;
        if (T > BurnTime - 0.2f && _burnFade > 0f)
        {
            _burnFade = Mathf.Max(0f, _burnFade - dt / 0.2f);
            foreach (var f in new[] { _flameOuter, _flameCore })
                ((ShaderMaterial)f.MaterialOverride).SetShaderParameter("throttle", _burnFade);
            _light.Steady = 7f * _burnFade;
            if (_burnFade <= 0f)
            {
                if (_trail != null) _trail.Emitting = false;
                if (_sparks != null) _sparks.Emitting = false;
                _flameOuter.Visible = _flameCore.Visible = false;
                _light.QueueFree();
            }
        }
        else if (Phase == "tube")
        {
            // inside the canister the jet is hidden: the backblast fire puffs out of the rear show it; the cone
            // appears as the nozzle clears the mouth and stretches out over 0.25 s
            _flameOuter.Visible = _flameCore.Visible = false;
            _flameOuter.Scale = new Vector3(0.45f, 0.45f, 2.2f);
            _flameCore.Scale = new Vector3(0.16f, 0.16f, 1f);
            _exitT = T;
        }
        else if (T - _exitT < 0.25f)
        {
            _flameOuter.Visible = _flameCore.Visible = true;
            float k = Mathf.Clamp((T - _exitT) / 0.25f, 0f, 1f);
            _flameOuter.Scale = new Vector3(Mathf.Lerp(0.45f, 0.36f, k), Mathf.Lerp(0.45f, 0.36f, k), Mathf.Lerp(2.2f, 7.5f, k));
            _flameCore.Scale = new Vector3(Mathf.Lerp(0.16f, 0.13f, k), Mathf.Lerp(0.16f, 0.13f, k), Mathf.Lerp(1f, 3f, k));
        }
    }

    private void SeparateBooster()
    {
        Phase = "cruise";
        GD.Print($"NSM booster separation t={T:0.00} alt={GlobalPosition.Y:0.0} speed={Speed:0} downrange={(GlobalPosition - _tubeStart).Length():0}");
        if (_booster == null) return;
        Node world = GetParent();
        Transform3D gt = _booster.GlobalTransform;
        // The booster keeps its trail node (burnt out) and the flame; detach it as a tumbling body.
        var body = new TumblingBooster { Velocity = Velocity * 0.96f - GlobalBasis.Y * 4f, Ocean = Ocean, TopLevel = true, Transform = gt };
        world.AddChild(body);
        _booster.GetParent().RemoveChild(_booster);
        body.AddChild(_booster);
        _booster.Transform = Transform3D.Identity;
        // the trail emitter stays where it is (on the nozzle) so its puffs keep living; move it to the world
        var trail = _trail;
        Transform3D tt = trail.GlobalTransform;
        trail.GetParent().RemoveChild(trail);
        world.AddChild(trail);
        trail.GlobalTransform = tt;
        Fx.Fx.FreeAfter(trail, 26f);
        _trail = null;      // the trail and sparks now belong to the world / the falling booster
        _sparks = null;
        // separation puff and turbojet start puff
        Fx.Fx.Burst(world, new Fx.Fx.Spec
        {
            Amount = 10, LifeMin = 2f, LifeMax = 3.5f, EmitBox = new Vector3(0.3f, 0, 0), Spread = 180f, SpeedMin = 2f, SpeedMax = 5f,
            Inherit = 0f, Tau = 0.7f, Wind = Fx.Fx.WindVelocity(0.8f), SizeStart = 0.6f, SizeEnd = 2.5f, Opacity = 0.7f,
            ColorStart = new Color(0.9f, 0.9f, 0.88f), ColorEnd = new Color(0.85f, 0.85f, 0.84f), VisibleRadius = 40f,
        }, gt.Origin);
        Fx.Fx.Burst(world, new Fx.Fx.Spec
        {
            Amount = 6, LifeMin = 1.5f, LifeMax = 2.5f, EmitBox = new Vector3(0.1f, 0, 0), Spread = 60f, Direction = Vector3.Up, SpeedMin = 1f, SpeedMax = 2f,
            Tau = 0.7f, Wind = Fx.Fx.WindVelocity(0.8f), SizeStart = 0.4f, SizeEnd = 1.8f, Opacity = 0.6f,
            ColorStart = new Color(0.3f, 0.29f, 0.28f), ColorEnd = new Color(0.45f, 0.44f, 0.43f), VisibleRadius = 40f,
        }, _exS.GlobalPosition);
        _sustTrail.Emitting = true;
        _sustGlow.Emitting = true;
        SetWings(0f);
    }

    private void Finish(Vector3 at, Vector3 dir, bool hit)
    {
        _done = true;
        GD.Print($"NSM {(hit ? "HIT" : "splash")} t={T:0.00} at {at} apex={_apex:0.0}");
        // leave the faint sustainer trail to fade in the world
        Node world = GetParent();
        foreach (var e in new[] { _sustTrail })
        {
            if (e == null || !IsInstanceValid(e)) continue;
            Transform3D tt = e.GlobalTransform;
            e.GetParent().RemoveChild(e);
            world.AddChild(e);
            e.GlobalTransform = tt;
            e.Emitting = false;
            Fx.Fx.FreeAfter(e, 3f);
        }
        if (_flightSfx != null) { Sfx.Detach(_flightSfx, world); Sfx.FadeOut(_flightSfx, 0.12f); }
        AnyImpacted?.Invoke(this, at, hit);
        Impact?.Invoke(this, at, dir, hit);
        QueueFree();
    }
}

/// <summary>Spent booster: ballistic with heavy drag, tumbling end over end, a short grey wisp, then a splash.</summary>
public partial class TumblingBooster : Node3D
{
    public Vector3 Velocity;
    public Water.Ocean Ocean;
    private float _t;
    private Vector3 _spinAxis;
    private float _spin;
    private Fx.Fx.Emitter _wisp;
    private bool _splashed;

    public override void _Ready()
    {
        var rng = new RandomNumberGenerator();
        rng.Randomize();
        _spinAxis = (GlobalBasis.X + GlobalBasis.Y * rng.RandfRange(-0.25f, 0.25f)).Normalized();
        _spin = Mathf.Tau * rng.RandfRange(1.5f, 2.6f);
        _wisp = Fx.Fx.Make(new Fx.Fx.Spec
        {
            Amount = 120, LifeMin = 3f, LifeMax = 5f, EmitBox = new Vector3(0.12f, 0, 0), Spread = 40f, SpeedMin = 0.5f, SpeedMax = 1.5f,
            Tau = 0.8f, Wind = Fx.Fx.WindVelocity(0.8f), SizeStart = 0.35f, SizeEnd = 2.2f, Opacity = 0.4f, FadeOut = 0.6f,
            ColorStart = new Color(0.72f, 0.71f, 0.69f), ColorEnd = new Color(0.78f, 0.77f, 0.76f), VisibleRadius = 300f, FixedFps = 60,
        }, "BoosterWisp");
        AddChild(_wisp);
        _wisp.Emitting = true;
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        _t += dt;
        if (_splashed)
        {
            if (_t > 8f) QueueFree();
            return;
        }
        Velocity += Vector3.Down * Missile.G * dt;
        Velocity -= Velocity * (Velocity.Length() * 0.0035f) * dt;      // empty case: high drag
        Vector3 prevB = GlobalPosition;
        GlobalPosition += Velocity * dt;
        GlobalBasis = new Basis(_spinAxis, _spin * dt) * GlobalBasis;
        _wisp.Trail(dt);
        if (_t > 1.5f) _wisp.Emitting = false;
        if (World.TerrainWorld.SegmentHitsLand(prevB, GlobalPosition, out Vector3 bLand))
        {
            _splashed = true;
            _t = 0f;
            GlobalPosition = bLand;
            foreach (Node c in GetChildren())
                if (c is Node3D n && c != _wisp) n.Visible = false;
        }
        else if (GlobalPosition.Y < 0f)
        {
            _splashed = true;
            _t = 0f;
            Splash.Water(GetParent(), new Vector3(GlobalPosition.X, 0f, GlobalPosition.Z), 0.5f);
            foreach (Node c in GetChildren())
                if (c is Node3D n && c != _wisp) n.Visible = false;
        }
    }
}
