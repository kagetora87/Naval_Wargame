using System;
using System.Collections.Generic;
using Godot;
using NavalWargame.Sensors.Emcon;
using NavalWargame.Sensors.Link;
using NavalWargame.Sensors.Radar;
using NavalWargame.Vehicles.Eabo;
using NavalWargame.Vehicles.Gator;
using NavalWargame.World;
using NavalWargame.World.Theater;

namespace NavalWargame.Vehicles;

public enum GatorDeployState
{
    Packed,
    Deploying,
    Deployed,
    Packing,
}

/// <summary>
/// USMC AN/TPS-80 G/ATOR (Ground/Air Task Oriented Radar) towed on an Integrated Mobile Pallet
/// behind an Oshkosh MTVR MK23 6x6 prime mover:
///   - Inherits <see cref="GroundVehicleBase"/> (6x6 wheel spin/steer, road/off-road routing, headlights, engine audio)
///   - Road-mobile deploy/pack state machine extending trailer outriggers, raising the AESA array (+74 deg),
///     and spinning the 360-degree turntable when emplaced
///   - Integrates with <see cref="RoadNavigator"/>, <see cref="EmconController"/>, <see cref="EmitterRegistry"/>,
///     <see cref="TrackFiles"/>, <see cref="Link16"/>, <see cref="RadarEcho"/>, and <see cref="CecNetwork"/>.
/// </summary>
public partial class GatorVehicle : GroundVehicleBase
{
    public static new readonly List<GatorVehicle> All = new();

    public const string DefaultModelPath = "res://assets/vehicles/gator/gator_system.gltf";

    public string SettingsPath = GatorSettings.DefaultPath;
    public GatorSettings Settings => _settings ??= GatorSettings.Load(SettingsPath);
    private GatorSettings _settings;

    public string ModelPathOverride = "";
    public GatorDeployState DeployState { get; private set; } = GatorDeployState.Packed;
    public float Deploy01 { get; private set; }
    public bool RadarEnabled = true;
    public int Scans { get; private set; }
    public int Detections { get; private set; }
    public RoadNavigator Navigator { get; private set; }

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
    private RadarSettings _radarSet;
    private string _radarPath;

    public bool RadarWorking
    {
        get
        {
            if (Destroyed || Embarked || !IsInsideTree()) return false;
            if (DeployState != GatorDeployState.Deployed) return false;
            if (!RadarEnabled || RadarSet == null || !RadarRules.Load().Enabled) return false;
            var emcon = EmconController.Resolve(this);
            return emcon == null || emcon.AllowsRadar(RadarSet);
        }
    }

    public Vector3 AntennaWorldPosition =>
        (_sensorOrigin != null && IsInstanceValid(_sensorOrigin))
            ? _sensorOrigin.GlobalPosition
            : GlobalPosition + Vector3.Up * Settings.AntennaHeightM;

    public float AntennaElevationM =>
        Mathf.Max(AntennaWorldPosition.Y, GlobalPosition.Y + Settings.AntennaHeightM);

    public string MissionStatus => Destroyed ? "DESTROYED"
        : Embarked ? "EMBARKED ON SHUTTLE"
        : DeployState switch
        {
            GatorDeployState.Deploying => $"EMPLACING G/ATOR ({Deploy01 * 100f:0}%)",
            GatorDeployState.Deployed => RadarWorking ? "RADIATING · TPS-80 AESA" : "EMPLACED · RADAR SILENT (EMCON)",
            GatorDeployState.Packing => $"PACKING G/ATOR ({Deploy01 * 100f:0}%)",
            _ => DriveRoute.Count > RouteIndex ? $"{(OnRoadNow ? "ROAD" : "OFF-ROAD")} ({Speed * 3.6f:0} km/h)" : "PACKED · READY TO MARCH",
        };

    protected override bool CanDriveNow => !Destroyed && !Embarked && !_wantDeployed && Deploy01 <= 0.02f;

    private Node3D _trailerHitch, _azimuthPivot, _elevationPivot, _sensorOrigin;
    private readonly Node3D[] _outriggers = new Node3D[4];
    private readonly Quaternion[] _outriggerRestRot = new Quaternion[4];
    private readonly Vector3[] _outriggerRestScale = new Vector3[4];
    private RadarEcho _echo;
    private RadarEchoSettings _echoSettings;
    private bool _wantDeployed;
    private bool _deployExplicitlySet;
    private float _turntableYawRad;
    private float _trailerYawRad;
    private float _radarTimer = 0.25f;

    public override void _EnterTree()
    {
        base._EnterTree();
        if (!All.Contains(this)) All.Add(this);
        EmitterRegistry.Invalidate();
    }

    public override void _ExitTree()
    {
        All.Remove(this);
        EmitterRegistry.Invalidate();
        base._ExitTree();
    }

    public override void _Ready()
    {
        var s = Settings;
        Link16Enabled = s.Link16Equipped;
        string modelPath = !string.IsNullOrEmpty(ModelPathOverride) ? ModelPathOverride : s.ModelPath;
        if (string.IsNullOrEmpty(modelPath)) modelPath = DefaultModelPath;

        if (ResourceLoader.Exists(modelPath) && GD.Load<PackedScene>(modelPath) is PackedScene ps)
        {
            var model = ps.Instantiate<Node3D>();
            AddChild(model);
            BindChassisNodes(model);

            if (model.FindChild("Wheel_Trailer_L", true, false) is Node3D wtl)
                ExtraSpinWheels.Add((wtl, s.TrailerWheelRadiusM));
            if (model.FindChild("Wheel_Trailer_R", true, false) is Node3D wtr)
                ExtraSpinWheels.Add((wtr, s.TrailerWheelRadiusM));

            _trailerHitch = model.FindChild("Trailer_Hitch_Pivot", true, false) as Node3D;
            _azimuthPivot = model.FindChild("Radar_Azimuth_Pivot", true, false) as Node3D;
            _elevationPivot = model.FindChild("Radar_Elevation_Pivot", true, false) as Node3D;
            _sensorOrigin = model.FindChild("Sensor_Radar_Origin", true, false) as Node3D;

            string[] outriggerNames = { "Outrigger_FL", "Outrigger_FR", "Outrigger_RL", "Outrigger_RR" };
            for (int i = 0; i < 4; i++)
            {
                _outriggers[i] = model.FindChild(outriggerNames[i], true, false) as Node3D;
                _outriggerRestRot[i] = _outriggers[i]?.Quaternion ?? Quaternion.Identity;
                _outriggerRestScale[i] = _outriggers[i]?.Scale ?? Vector3.One;
            }
        }

        Navigator = RoadNavigator.For(this);
        RadarEcho.Hook(GetTree());
        _echoSettings = new RadarEchoSettings
        {
            DisplayName = "AN/TPS-80 G/ATOR · Echo",
            ContactName = "G/ATOR Radar",
            CrossSection = Mathf.Max(s.RadarCrossSectionM2, 1f),
            BowOnFactor = 0.7f,
            Height = s.AntennaHeightM,
            TypicalSpeed = 0f,
            GrowTime = 0f,
        };
        _echo = RadarEcho.Attach(this, _echoSettings, null, Side);

        if (!_deployExplicitlySet)
        {
            if (s.StartDeployed) DeployImmediate();
            else PackImmediate();
        }
        else
        {
            ApplyDeploymentPose();
        }

        AlignToTerrain();
        EmitterRegistry.Invalidate();
    }

    /// <summary>Halts road movement, extends trailer outriggers, and raises the AESA array.</summary>
    public void OrderDeployRadar()
    {
        if (Destroyed || Embarked) return;
        DriveRoute.Clear();
        RouteIndex = 0;
        _wantDeployed = true;
        _deployExplicitlySet = true;
        RadarEnabled = Settings.RadarOnWhenDeployed;
        LastAlert = "Emplacing outriggers and elevating AN/TPS-80 G/ATOR array...";
        EmitterRegistry.Invalidate();
    }

    /// <summary>Stows the AESA array and retracts outriggers so the MTVR can march.</summary>
    public void OrderPackRadar()
    {
        _wantDeployed = false;
        _deployExplicitlySet = true;
        LastAlert = "Packing AN/TPS-80 G/ATOR trailer for road march...";
        EmitterRegistry.Invalidate();
    }

    /// <summary>Immediately sets the G/ATOR into its fully deployed, radiating pose (for scenarios &amp; tests).</summary>
    public void DeployImmediate()
    {
        DriveRoute.Clear();
        RouteIndex = 0;
        _wantDeployed = true;
        _deployExplicitlySet = true;
        Deploy01 = 1f;
        DeployState = GatorDeployState.Deployed;
        RadarEnabled = Settings.RadarOnWhenDeployed;
        ApplyDeploymentPose();
        EmitterRegistry.Invalidate();
    }

    /// <summary>Immediately sets the G/ATOR into its stowed, road-march pose.</summary>
    public void PackImmediate()
    {
        _wantDeployed = false;
        _deployExplicitlySet = true;
        Deploy01 = 0f;
        DeployState = GatorDeployState.Packed;
        _turntableYawRad = 0f;
        ApplyDeploymentPose();
        EmitterRegistry.Invalidate();
    }

    public bool OrderDriveToSite(TheaterSite site, Roads roads = null)
    {
        if (Destroyed || Embarked || site == null) return false;
        _wantDeployed = false;
        _deployExplicitlySet = true;
        Navigator ??= RoadNavigator.For(this);
        bool ok = Navigator != null && Navigator.RouteToSite(site, roads: roads);
        if (ok) EmitterRegistry.Invalidate();
        return ok;
    }

    public override bool OrderDriveTo(Vector3 destWorld)
    {
        _wantDeployed = false;
        _deployExplicitlySet = true;
        EmitterRegistry.Invalidate();
        return base.OrderDriveTo(destWorld);
    }

    public override bool OrderFollowRoadPath(List<Vector3> path, float? finalHeadingDeg = null)
    {
        _wantDeployed = false;
        _deployExplicitlySet = true;
        EmitterRegistry.Invalidate();
        return base.OrderFollowRoadPath(path, finalHeadingDeg);
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        if (dt <= 0f) return;

        StepDeployment(dt);
        StepGroundDriving(dt);
        StepTrailerHitch(dt);

        if (_echo != null && IsInstanceValid(_echo))
        {
            _echo.Side = Side;
            _echoSettings.Height = DeployState == GatorDeployState.Deployed ? Settings.AntennaHeightM : 3.5f;
        }

        StepRadar(dt);
    }

    private void StepDeployment(float dt)
    {
        var s = Settings;
        var prevState = DeployState;
        float target = (_wantDeployed && !Destroyed && !Embarked && Speed <= 0.35f) ? 1f : 0f;

        if (Mathf.Abs(Deploy01 - target) > 0.001f)
        {
            float dur = target > Deploy01 ? Mathf.Max(s.DeployDurationSec, 0.25f) : Mathf.Max(s.PackDurationSec, 0.25f);
            Deploy01 = Mathf.MoveToward(Deploy01, target, dt / dur);
            DeployState = target > 0.5f ? GatorDeployState.Deploying : GatorDeployState.Packing;
        }
        else
        {
            DeployState = Deploy01 >= 0.99f ? GatorDeployState.Deployed : GatorDeployState.Packed;
        }

        if (DeployState == GatorDeployState.Deployed && RadarWorking)
        {
            float radPerSec = Mathf.DegToRad(Mathf.Max(s.TurntableSlewDegPerSec, 0f));
            _turntableYawRad = Mathf.Wrap(_turntableYawRad - radPerSec * dt, -Mathf.Tau, Mathf.Tau);
        }
        else if (DeployState != GatorDeployState.Deployed)
        {
            _turntableYawRad = Mathf.MoveToward(_turntableYawRad, 0f, Mathf.DegToRad(90f) * dt);
        }

        ApplyDeploymentPose();

        if (DeployState != prevState)
            EmitterRegistry.Invalidate();
    }

    private void ApplyDeploymentPose()
    {
        var s = Settings;
        if (_elevationPivot != null && IsInstanceValid(_elevationPivot))
            _elevationPivot.Rotation = new Vector3(Mathf.DegToRad(s.ArrayElevAngleDeg * Deploy01), 0f, 0f);

        if (_azimuthPivot != null && IsInstanceValid(_azimuthPivot))
            _azimuthPivot.Rotation = new Vector3(0f, _turntableYawRad, 0f);

        // Extend outrigger jacks from stowed angled-up pose down to vertical ground pads
        float jack01 = Mathf.Clamp(Deploy01 * 1.4f, 0f, 1f);
        for (int i = 0; i < 4; i++)
        {
            if (_outriggers[i] == null || !IsInstanceValid(_outriggers[i])) continue;
            _outriggers[i].Quaternion = _outriggerRestRot[i].Slerp(Quaternion.Identity, jack01);
            Vector3 deployedScale = new(_outriggerRestScale[i].X, 1.88f, _outriggerRestScale[i].Z);
            _outriggers[i].Scale = _outriggerRestScale[i].Lerp(deployedScale, jack01);
        }
    }

    private void StepTrailerHitch(float dt)
    {
        if (_trailerHitch == null || !IsInstanceValid(_trailerHitch)) return;
        float wantYaw = Speed > 0.25f ? -SteerRad * 0.45f : 0f;
        _trailerYawRad = Mathf.MoveToward(_trailerYawRad, wantYaw, 1.2f * dt);
        _trailerHitch.Rotation = new Vector3(0f, _trailerYawRad, 0f);
    }

    private void StepRadar(float dt)
    {
        TrackFiles.Tick(dt);
        var set = RadarSet;
        if (set == null || !RadarWorking) return;

        var rules = RadarRules.Load();
        _radarTimer -= dt;
        if (_radarTimer > 0f) return;
        _radarTimer += Mathf.Max(set.ScanPeriod, 0.2f);
        if (_radarTimer < 0f) _radarTimer = set.ScanPeriod;

        var emcon = EmconController.Resolve(this);
        if (emcon != null && !emcon.AllowsRadar(set)) return;

        Scans++;
        Vector3 at = AntennaWorldPosition;
        float antH = AntennaElevationM;
        float blankHalf = emcon?.EffectiveSectorBlankHalfWidthDeg ?? 0f;

        foreach (var e in RadarEcho.All.ToArray())
        {
            if (!e.Alive || e.RadarInvisible || e.Body == this || (e.Side >= 0 && e.Side == Side)) continue;
            if (blankHalf > 0f && emcon.IsBearingBlanked(EmconRules.BearingDeg(at, e.Body.GlobalPosition))) continue;

            var ret = RadarModel.Compute(rules, set, at, antH, own: null, e);
            if (!ret.InCover) continue;
            if (RadarModel.Rng.Randf() >= rules.Chance(ret.Db)) continue;

            float err = RadarModel.MeasureError(set, ret.Range, ret.Db);
            TrackFiles.Report(Side, e, ret, RadarModel.Measure(e.Body.GlobalPosition, err), err, set.ShortName, from: null, reporter: this);
            Detections++;
        }
    }
}
