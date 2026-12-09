using System.Collections.Generic;
using Godot;
using NavalWargame.Sensors.Radar;
using NavalWargame.Ships;
using NavalWargame.Weapons;
using NavalWargame.Weapons.Aam;
using F = NavalWargame.Weapons.Fx.Fx;

namespace NavalWargame.Aircraft;

/// <summary>
/// USMC F-35B Lightning II (STOVL 5th-gen fighter) extending <see cref="Aircraft"/>:
///   - Participates in <see cref="Aircraft.All"/>, AN/APG-81 AESA Radar, EMCON/CEC, AAR, Fuel, and conventional land-airfield ops
///   - Full STOVL articulation on <c>f35b.gltf</c>: <c>LiftFan_Door</c>, spinning <c>LiftFan_Blades</c>,
///     <c>LiftFan_Ventral_L/R</c>, <c>AuxInlet_Door_L/R</c>, <c>Nozzle_3BSD</c> (0 deg cruise -&gt; 50 deg STO -&gt; 90 deg VL),
///     <c>Nozzle_Bay_Door_L/R</c>, retractable <c>Gear_*</c> + <c>Gear_Door_*</c>, and stealth <c>Bay_Door_L/R</c>
///   - Internal stealth ordnance: AIM-120D AMRAAM and JSM/NSM air-dropped cruise missiles
///   - Supports LHA-6 rolling Short Takeoff (STO) on the port tram line and sideways port-to-starboard Vertical Landing (VL)
///     onto heat-resistant Spot 7 / Spot 9.
/// </summary>
public partial class F35bAircraft : Aircraft
{
    public static new readonly List<F35bAircraft> All = new();

    public string F35bSettingsPath = F35bSettings.DefaultPath;
    public F35bSettings F35bSettingsOverride;
    public F35bSettings FighterSettings => F35bSettingsOverride ?? (_f35Settings ??= F35bSettings.Load(F35bSettingsPath));
    private F35bSettings _f35Settings;

    /// <summary>When true, an external flight-deck controller (e.g. LHA-6) drives deck parking, taxi, STO roll, sideways VL, and elevator stowage.</summary>
    public bool DeckControlled;
    /// <summary>Hook for damaged aircraft repair routing into LHA-6 hangar bay.</summary>
    public bool IsDamaged;

    /// <summary>0 = closed/cruise, 1 = open for STOVL lift-fan operation.</summary>
    public float StovlDoors01 { get; private set; }
    /// <summary>3-Bearing Swivel Module nozzle angle in degrees (0 = cruise, 50 = STO, 90 = VL hover).</summary>
    public float NozzleDeg { get; private set; }
    /// <summary>Internal stealth weapons bay door openness (0 = stealth closed, 1 = open for missile launch).</summary>
    public float BayDoors01 { get; private set; }
    public bool GearExtended => _gearDown01 >= 0.5f;

    public int Aim120Ready { get; private set; } = 4;
    public int NsmReady { get; private set; }

    public override float CruiseSpeed =>
        Loadout is { TransitSpeedKn: > 0f } lo ? lo.TransitSpeedKn * 0.514444f : FighterSettings.CruiseSpeed;
    public override float CruiseAltitude => FighterSettings.CruiseAltitude;
    protected override bool LoadModelInHeadless => true;
    protected override bool HasP8Launcher => false;
    protected override float DefaultFarModelDistance => FighterSettings.FarModelDistance;
    protected override float DefaultOrbitRadius => 2200f;
    protected override bool DefaultRadarOnAtStart => FighterSettings.RadarOnAtStart;
    protected override string DefaultRadarFile =>
        Loadout is { AewRadarOverridePath.Length: > 0 } lo ? lo.AewRadarOverridePath : FighterSettings.RadarFile;
    protected override string ResolveModelPath() =>
        !string.IsNullOrEmpty(ModelPathOverride) ? ModelPathOverride : FighterSettings.ModelPath;

    public override string MissionStatus
    {
        get
        {
            if (DeckControlled)
                return NozzleDeg > 10f ? $"STOVL OPS ({NozzleDeg:0}° NOZZLE)" : "DECK / HANGAR";
            if (StovlDoors01 > 0.1f)
                return $"STOVL TRANSITION ({NozzleDeg:0}° · {Speed * 1.94384f:0} kn)";
            return base.MissionStatus;
        }
    }

    private Node3D _liftFanDoor, _liftFanBlades, _ventralL, _ventralR, _auxInletL, _auxInletR;
    private Node3D _nozzle3bsd, _nozzleDoorL, _nozzleDoorR, _bayDoorL, _bayDoorR, _bayPylonL, _bayPylonR;
    private Node3D _gearNose, _gearMainL, _gearMainR, _gearDoorNose, _gearDoorMainL, _gearDoorMainR;
    private Node3D _exhaustEngine;
    private Vector3 _gearNoseRestPos, _gearMainLRestPos, _gearMainRRestPos;
    private MeshInstance3D _engineGlow;
    private ShaderMaterial _engineGlowShader;
    private StandardMaterial3D _engineGlowMat;
    private AudioStreamPlayer3D _jetAudio;

    private float _gearDown01 = 1f;
    private float _liftFanSpinRad;
    private float _bayOpenTimer;
    private float _deckThrust01;
    private float _afterburner01;
    private bool _altLaunchSide;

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
        base._Ready();
        if (Loadout != null && Loadout.PylonWeaponName.Contains("NSM", System.StringComparison.OrdinalIgnoreCase))
        {
            Aim120Ready = 2;
            NsmReady = 2;
        }
        else
        {
            Aim120Ready = 4;
            NsmReady = 0;
        }

        _gearDown01 = DeckControlled || IsOnGround ? 1f : 0f;
        BindF35bNodes();
        BuildJetFxAndAudio();
        ApplyF35bRigPose();
    }

    private void BindF35bNodes()
    {
        if (Model == null || !IsInstanceValid(Model)) return;
        _liftFanDoor = Model.FindChild("LiftFan_Door", true, false) as Node3D;
        _liftFanBlades = Model.FindChild("LiftFan_Blades", true, false) as Node3D;
        _ventralL = Model.FindChild("LiftFan_Ventral_L", true, false) as Node3D;
        _ventralR = Model.FindChild("LiftFan_Ventral_R", true, false) as Node3D;
        _auxInletL = Model.FindChild("AuxInlet_Door_L", true, false) as Node3D;
        _auxInletR = Model.FindChild("AuxInlet_Door_R", true, false) as Node3D;
        _nozzle3bsd = Model.FindChild("Nozzle_3BSD", true, false) as Node3D;
        _nozzleDoorL = Model.FindChild("Nozzle_Bay_Door_L", true, false) as Node3D;
        _nozzleDoorR = Model.FindChild("Nozzle_Bay_Door_R", true, false) as Node3D;
        _bayDoorL = Model.FindChild("Bay_Door_L", true, false) as Node3D;
        _bayDoorR = Model.FindChild("Bay_Door_R", true, false) as Node3D;
        _bayPylonL = Model.FindChild("Bay_Pylon_L", true, false) as Node3D;
        _bayPylonR = Model.FindChild("Bay_Pylon_R", true, false) as Node3D;
        _gearNose = Model.FindChild("Gear_Nose", true, false) as Node3D;
        _gearMainL = Model.FindChild("Gear_Main_L", true, false) as Node3D;
        _gearMainR = Model.FindChild("Gear_Main_R", true, false) as Node3D;
        _gearDoorNose = Model.FindChild("Gear_Door_Nose", true, false) as Node3D;
        _gearDoorMainL = Model.FindChild("Gear_Door_Main_L", true, false) as Node3D;
        _gearDoorMainR = Model.FindChild("Gear_Door_Main_R", true, false) as Node3D;
        _exhaustEngine = Model.FindChild("Exhaust_Engine", true, false) as Node3D;

        if (_gearNose != null) _gearNoseRestPos = _gearNose.Position;
        if (_gearMainL != null) _gearMainLRestPos = _gearMainL.Position;
        if (_gearMainR != null) _gearMainRRestPos = _gearMainR.Position;
    }

    private void BuildJetFxAndAudio()
    {
        if (DisplayServer.GetName() == "headless") return;
        if (_exhaustEngine != null && IsInstanceValid(_exhaustEngine))
        {
            _engineGlowMat = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                BlendMode = BaseMaterial3D.BlendModeEnum.Add,
                NoDepthTest = false,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled,
                AlbedoColor = new Color(1.0f, 0.62f, 0.22f, 0.10f),
            };
            _engineGlow = new MeshInstance3D
            {
                Name = "F35bAfterburnerPlume",
                Mesh = new CylinderMesh { TopRadius = 0.02f, BottomRadius = 0.38f, Height = 1.0f, RadialSegments = 12 },
                MaterialOverride = _engineGlowMat,
                Rotation = new Vector3(Mathf.Pi * 0.5f, 0f, 0f),
                Position = new Vector3(0f, 0f, 0.5f),
                Scale = new Vector3(0.22f, 0.45f, 0.22f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Visible = false,
            };
            _exhaustEngine.AddChild(_engineGlow);
        }

        string sfxPath = "res://assets/audio/aircraft/jet_airplane_flying.mp3";
        if (ResourceLoader.Exists(sfxPath) && ResourceLoader.Load<AudioStream>(sfxPath) is AudioStream stream)
        {
            if (stream is AudioStreamMP3 mp3) mp3.Loop = true;
            else if (stream is AudioStreamOggVorbis ogg) ogg.Loop = true;
            _jetAudio = new AudioStreamPlayer3D
            {
                Name = "F35bJetAudio",
                Stream = stream,
                UnitSize = 140f,
                MaxDistance = 6500f,
                VolumeDb = -20f,
                PitchScale = 0.85f,
            };
            AddChild(_jetAudio);
        }
    }

    /// <summary>Places this F-35B flush on an LHA-6 deck, tram line, hover point, or elevator.</summary>
    public void SetDeckStovlPose(Ship hostShip, Vector3 modelLocalPos, float yawLocalRad, float stovlDoors01, float nozzleDeg, float thrust01, bool gearDown = true)
    {
        DeckControlled = true;
        StovlDoors01 = Mathf.Clamp(stovlDoors01, 0f, 1f);
        NozzleDeg = Mathf.Clamp(nozzleDeg, 0f, 95f);
        _deckThrust01 = Mathf.Clamp(thrust01, 0f, 1f);
        _gearDown01 = gearDown ? 1f : 0f;
        var host = (Node3D)hostShip?.Rig?.Model ?? hostShip;
        if (host != null && IsInstanceValid(host) && host.IsInsideTree())
        {
            GlobalTransform = host.GlobalTransform * new Transform3D(new Basis(Vector3.Up, yawLocalRad), modelLocalPos);
            HeadingDeg = Mathf.PosMod(hostShip.CurrentHeadingDeg - Mathf.RadToDeg(yawLocalRad), 360f);
        }
        ApplyF35bRigPose();
        UpdateJetAudioAndPlume(_deckThrust01);
    }

    /// <summary>Smoothly updates STOVL doors, 3BSD nozzle, gear, and jet plume while under external airborne recovery guidance.</summary>
    public void UpdateExternalApproachRig(float targetStovl01, float targetNozzleDeg, bool gearDown, float thrust01, float dt)
    {
        DeckControlled = true;
        StovlDoors01 = Mathf.MoveToward(StovlDoors01, Mathf.Clamp(targetStovl01, 0f, 1f), dt * 0.55f);
        NozzleDeg = Mathf.MoveToward(NozzleDeg, Mathf.Clamp(targetNozzleDeg, 0f, 95f), dt * 32f);
        _gearDown01 = Mathf.MoveToward(_gearDown01, gearDown ? 1f : 0f, dt * 0.70f);
        _deckThrust01 = Mathf.Clamp(thrust01, 0f, 1f);
        if (StovlDoors01 > 0.05f && _deckThrust01 > 0.05f)
            _liftFanSpinRad = Mathf.PosMod(_liftFanSpinRad + dt * _deckThrust01 * 42f, Mathf.Tau);
        ApplyF35bRigPose();
        UpdateJetAudioAndPlume(_deckThrust01);
    }

    /// <summary>Releases this F-35B from LHA-6 bow edge at the end of a rolling STO takeoff into airborne climb and holding orbit near the ship.</summary>
    public void ReleaseFromStoLiftoff(float headingDeg, float speedMps, Vector3? orbitCenter = null)
    {
        DeckControlled = false;
        ClearMoveWaypoints();
        HeadingDeg = headingDeg;
        _orbitCenter = (orbitCenter ?? GlobalPosition) with { Y = 0f };
        _orbitAngle = Mathf.DegToRad(headingDeg - 90f);
        Speed = Mathf.Max(speedMps, FighterSettings.StoLiftoffSpeed);
        AltitudeOverrideM = FighterSettings.CruiseAltitude;
        GlobalPosition += Vector3.Up * 2.5f;
        ApplyF35bRigPose();
    }

    /// <summary>Opens internal stealth weapons bays and launches an AIM-120D AMRAAM at <paramref name="target"/>.</summary>
    public AamMissile FireInternalAim120(Aircraft target)
    {
        if (Aim120Ready <= 0 || target == null || !IsInstanceValid(target)) return null;
        Aim120Ready--;
        _bayOpenTimer = 2.4f;
        BayDoors01 = 1f;
        ApplyF35bRigPose();
        Node world = GetParent() ?? GetTree()?.CurrentScene;
        return AamMissile.Launch(world, this, target, FighterSettings.AamFile);
    }

    /// <summary>Opens internal weapons bay and air-drops an NSM/JSM anti-ship missile at <paramref name="track"/>.</summary>
    public Missile FireInternalNsm(RadarTrack track)
    {
        if (NsmReady <= 0 || track == null) return null;
        NsmReady--;
        _bayOpenTimer = 2.6f;
        BayDoors01 = 1f;
        ApplyF35bRigPose();

        var ws = ResourceLoader.Exists(FighterSettings.AntiShipWeaponFile)
            ? ResourceLoader.Load<NsmSettings>(FighterSettings.AntiShipWeaponFile)
            : NsmSettings.Default;
        Node3D pylon = _altLaunchSide ? _bayPylonR : _bayPylonL;
        _altLaunchSide = !_altLaunchSide;
        Vector3 spawnPos = pylon != null && IsInstanceValid(pylon) ? pylon.GlobalPosition : GlobalPosition - Vector3.Up * 1.2f;
        Vector3 aimPt = TrackFiles.EstimateNow(track);
        Vector3 dir = ((aimPt - spawnPos) with { Y = 0f }).Normalized();
        if (dir.LengthSquared() < 0.1f) dir = Forward;

        var m = Missile.CreateAirDropped(spawnPos, dir, Mathf.Max(Speed, ws.AirDropMinSpeed), ws.AirDropTime);
        m.Name = $"JSM_{Name}_{2 - NsmReady}";
        m.ApplySettings(ws);
        m.LaunchSide = Side;
        m.CueFromTrack(track, null, ws.GuidanceMode, ws);
        Node world = GetParent() ?? GetTree()?.CurrentScene;
        world?.AddChild(m);
        return m;
    }

    protected override bool StepCustomFlightKinematics(float dt)
    {
        if (_bayOpenTimer > 0f)
        {
            _bayOpenTimer = Mathf.Max(0f, _bayOpenTimer - dt);
            BayDoors01 = Mathf.MoveToward(BayDoors01, _bayOpenTimer > 0.35f ? 1f : 0f, dt * 3.5f);
        }
        else if (BayDoors01 > 0f)
        {
            BayDoors01 = Mathf.MoveToward(BayDoors01, 0f, dt * 3.0f);
        }

        if (DeckControlled)
        {
            if (StovlDoors01 > 0.1f && _deckThrust01 > 0.05f)
                _liftFanSpinRad = Mathf.PosMod(_liftFanSpinRad + dt * _deckThrust01 * 42f, Mathf.Tau);
            ApplyF35bRigPose();
            UpdateJetAudioAndPlume(_deckThrust01);
            return true;
        }

        // In normal airborne flight (or conventional land-airfield ops): smoothly close STOVL doors, swivel nozzle to 0 deg, retract gear
        bool onLandRunway = IsOnGround;
        StovlDoors01 = Mathf.MoveToward(StovlDoors01, 0f, dt * 0.45f);
        NozzleDeg = Mathf.MoveToward(NozzleDeg, 0f, dt * 28f);
        _gearDown01 = Mathf.MoveToward(_gearDown01, onLandRunway ? 1f : 0f, dt * 0.75f);
        if (StovlDoors01 > 0.05f)
            _liftFanSpinRad = Mathf.PosMod(_liftFanSpinRad + dt * 35f * StovlDoors01, Mathf.Tau);
        ApplyF35bRigPose();
        UpdateJetAudioAndPlume(onLandRunway ? Mathf.Clamp(Speed / 60f, 0.15f, 1f) : Mathf.Clamp(Speed / FighterSettings.CruiseSpeed, 0.45f, 1f));
        return false; // Let base Aircraft kinematics & land-airfield AirfieldOps drive normal flight and runway patterns!
    }

    private void ApplyF35bRigPose()
    {
        if (_liftFanDoor != null && IsInstanceValid(_liftFanDoor))
            _liftFanDoor.Rotation = new Vector3(Mathf.DegToRad(58f * StovlDoors01), 0f, 0f);
        if (_liftFanBlades != null && IsInstanceValid(_liftFanBlades))
            _liftFanBlades.Rotation = new Vector3(0f, _liftFanSpinRad, 0f);
        if (_ventralL != null && IsInstanceValid(_ventralL))
            _ventralL.Rotation = new Vector3(0f, 0f, Mathf.DegToRad(-75f * StovlDoors01));
        if (_ventralR != null && IsInstanceValid(_ventralR))
            _ventralR.Rotation = new Vector3(0f, 0f, Mathf.DegToRad(75f * StovlDoors01));
        if (_auxInletL != null && IsInstanceValid(_auxInletL))
            _auxInletL.Rotation = new Vector3(0f, 0f, Mathf.DegToRad(48f * StovlDoors01));
        if (_auxInletR != null && IsInstanceValid(_auxInletR))
            _auxInletR.Rotation = new Vector3(0f, 0f, Mathf.DegToRad(-48f * StovlDoors01));

        float noz01 = Mathf.Clamp(NozzleDeg / 90f, 0f, 1f);
        if (_nozzle3bsd != null && IsInstanceValid(_nozzle3bsd))
            _nozzle3bsd.Rotation = new Vector3(Mathf.DegToRad(NozzleDeg), 0f, 0f); // +X swivels aft +Z nozzle DOWNWARD toward deck
        if (_nozzleDoorL != null && IsInstanceValid(_nozzleDoorL))
            _nozzleDoorL.Rotation = new Vector3(0f, 0f, Mathf.DegToRad(-80f * noz01));
        if (_nozzleDoorR != null && IsInstanceValid(_nozzleDoorR))
            _nozzleDoorR.Rotation = new Vector3(0f, 0f, Mathf.DegToRad(80f * noz01));

        if (_bayDoorL != null && IsInstanceValid(_bayDoorL))
            _bayDoorL.Rotation = new Vector3(0f, 0f, Mathf.DegToRad(-88f * BayDoors01));
        if (_bayDoorR != null && IsInstanceValid(_bayDoorR))
            _bayDoorR.Rotation = new Vector3(0f, 0f, Mathf.DegToRad(88f * BayDoors01));

        float retract = 1f - _gearDown01;
        if (_gearNose != null && IsInstanceValid(_gearNose))
        {
            _gearNose.Visible = _gearDown01 > 0.05f;
            _gearNose.Position = _gearNoseRestPos + new Vector3(0f, retract * 0.85f, 0f);
        }
        if (_gearMainL != null && IsInstanceValid(_gearMainL))
        {
            _gearMainL.Visible = _gearDown01 > 0.05f;
            _gearMainL.Position = _gearMainLRestPos + new Vector3(0f, retract * 0.85f, 0f);
        }
        if (_gearMainR != null && IsInstanceValid(_gearMainR))
        {
            _gearMainR.Visible = _gearDown01 > 0.05f;
            _gearMainR.Position = _gearMainRRestPos + new Vector3(0f, retract * 0.85f, 0f);
        }
        if (_gearDoorNose != null && IsInstanceValid(_gearDoorNose))
            _gearDoorNose.Rotation = new Vector3(0f, 0f, Mathf.DegToRad(85f * _gearDown01));
        if (_gearDoorMainL != null && IsInstanceValid(_gearDoorMainL))
            _gearDoorMainL.Rotation = new Vector3(0f, 0f, Mathf.DegToRad(-85f * _gearDown01));
        if (_gearDoorMainR != null && IsInstanceValid(_gearDoorMainR))
            _gearDoorMainR.Rotation = new Vector3(0f, 0f, Mathf.DegToRad(85f * _gearDown01));
    }

    private void UpdateJetAudioAndPlume(float thrust01)
    {
        float dt = (float)GetProcessDeltaTime();
        bool buster = !DeckControlled && (AfterburnerOrdered || (Fuel != null && Fuel.AfterburnerActive) || Speed > CruiseSpeed * 1.06f);
        _afterburner01 = Mathf.MoveToward(_afterburner01, buster ? 1f : 0f, dt * 1.8f);

        if (_engineGlow != null && IsInstanceValid(_engineGlow))
        {
            bool vis = thrust01 > 0.15f && !IsDestroyed;
            _engineGlow.Visible = vis;
            if (vis)
            {
                float flicker = 1f + 0.06f * Mathf.Sin(Time.GetTicksMsec() * 0.048f);
                // ~10% subtle heat glow at normal cruise/hover, ramping smoothly into a bright afterburner cone at buster speed
                float alpha = Mathf.Lerp(0.10f * Mathf.Clamp(thrust01, 0.4f, 1f), 0.92f, _afterburner01);
                float len = Mathf.Lerp(0.45f, 3.6f, _afterburner01) * flicker;
                float rad = Mathf.Lerp(0.22f, 0.36f, _afterburner01);
                _engineGlow.Position = new Vector3(0f, 0f, len * 0.5f);
                _engineGlow.Scale = new Vector3(rad, len, rad);
                if (_engineGlowMat != null)
                {
                    Color normalCol = new(1.0f, 0.55f, 0.18f, alpha);
                    Color abCol = new(0.95f, 0.78f, 0.45f, alpha);
                    _engineGlowMat.AlbedoColor = normalCol.Lerp(abCol, _afterburner01);
                }
            }
        }
        if (_jetAudio == null || !IsInstanceValid(_jetAudio)) return;
        bool shouldPlay = thrust01 > 0.10f && !IsDestroyed;
        if (shouldPlay)
        {
            if (!_jetAudio.Playing) _jetAudio.Play();
            _jetAudio.PitchScale = Mathf.Lerp(0.75f, 1.22f, thrust01) + (NozzleDeg > 35f ? 0.12f : 0f);
            _jetAudio.VolumeDb = Mathf.Lerp(-22f, -2f, thrust01);
        }
        else if (_jetAudio.Playing)
        {
            _jetAudio.Stop();
        }
    }
}
