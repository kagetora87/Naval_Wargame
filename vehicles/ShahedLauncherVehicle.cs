using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using NavalWargame.Sensors.Radar;
using NavalWargame.Ships;
using NavalWargame.Vehicles.Eabo;
using NavalWargame.Weapons.Decoys;
using NavalWargame.World;
using NavalWargame.World.Theater;

namespace NavalWargame.Vehicles;

public enum ShahedLauncherState
{
    Stowed,
    Elevating,
    Ready,
    Firing,
    Stowing,
}

/// <summary>
/// 5-cell containerized Shahed-136 / OWA saturation drone launcher truck:
///   - Inherits <see cref="GroundVehicleBase"/> (6x6 wheel spin/steer, road/off-road driving, headlights, audio)
///   - Articulates outriggers, 5 roof panels, hydraulic lift cylinder, and 5-rail <c>NLU_Elev</c> container
///   - Binds directly to <see cref="SwarmLauncher"/> (firing <c>shahed136.gltf</c> waves) and <see cref="EaboShootAndScoot"/>.
/// </summary>
public partial class ShahedLauncherVehicle : GroundVehicleBase
{
    public static new readonly List<ShahedLauncherVehicle> All = new();

    public const string DefaultModelPath = "res://assets/vehicles/shahed_launcher/shahed_launcher.gltf";
    public const string DroneModelPath = DecoyDroneSettings.Shahed136ModelPath;
    public const float ElevateAngleDeg = 32f;
    public const float ElevateDurationSec = 6.0f;
    public const float ShahedWheelRadius = 0.52f;

    public sealed class DroneCell
    {
        public int Index;
        public Node3D Slot;
        public Node3D RoofPanel;
        public Node3D Visual;
        public bool Fired;
    }

    public string ModelPathOverride = "";
    public string DroneSettingsPath = DecoyDroneSettings.Shahed136Path;

    public readonly List<DroneCell> Cells = new();
    public int ReadyCount => Cells.Count(c => !c.Fired);
    public int ExpendedCount => Cells.Count - ReadyCount;
    public int MaxCells => Cells.Count;

    public ShahedLauncherState LauncherState { get; private set; } = ShahedLauncherState.Stowed;
    public float Elev01 { get; private set; }

    public SwarmLauncher Launcher { get; private set; }
    public EaboShootAndScoot ShootAndScoot { get; private set; }
    public RoadNavigator Navigator { get; private set; }

    public event Action<ShahedLauncherVehicle> SalvoCompleted;
    public event Action<DecoyDrone> DroneLaunched;

    public string MissionStatus => Destroyed ? "DESTROYED"
        : Embarked ? "EMBARKED"
        : LauncherState switch
        {
            ShahedLauncherState.Elevating => $"ELEVATING LAUNCHER ({Elev01 * 100f:0}%)",
            ShahedLauncherState.Ready => $"READY · {ReadyCount}/{MaxCells} SHAHED-136",
            ShahedLauncherState.Firing => $"LAUNCHING WAVE ({Launcher?.PendingCount ?? 0} QUEUED)",
            ShahedLauncherState.Stowing => $"STOWING LAUNCHER ({Elev01 * 100f:0}%)",
            _ => DriveRoute.Count > RouteIndex ? $"{(OnRoadNow ? "ROAD" : "OFF-ROAD")} ({Speed * 3.6f:0} km/h)" : $"STOWED · {ReadyCount}/{MaxCells} READY",
        };

    protected override float EffectiveWheelRadius => ShahedWheelRadius;
    protected override bool CanDriveNow => !Destroyed && !Embarked && !_wantDeployed && !_launching && Elev01 <= 0.02f;

    private sealed class QueuedWave
    {
        public Ship Target;
        public int Count;
        public List<Vector3> Waypoints;
        public string SettingsPathOverride;
        public Vector3? GroundTargetPoint;
    }

    private Node3D _nluElev, _hydraulicBarrel, _hydraulicPiston;
    private readonly Node3D[] _outriggers = new Node3D[4];
    private readonly Vector3[] _outriggerRestScale = new Vector3[4];
    private Vector3 _pistonRestPos;
    private RadarEcho _echo;
    private bool _wantDeployed;
    private bool _launching;
    private bool _waveHooked;
    private readonly Queue<QueuedWave> _pendingWaves = new();

    public override void _EnterTree()
    {
        base._EnterTree();
        if (!All.Contains(this)) All.Add(this);
    }

    public override void _ExitTree()
    {
        if (_waveHooked && Launcher != null && IsInstanceValid(Launcher))
            Launcher.DroneLaunched -= OnSwarmDroneLaunched;
        _waveHooked = false;
        All.Remove(this);
        base._ExitTree();
    }

    public override void _Ready()
    {
        Link16Enabled = false;
        string modelPath = !string.IsNullOrEmpty(ModelPathOverride) ? ModelPathOverride : DefaultModelPath;
        if (ResourceLoader.Exists(modelPath) && GD.Load<PackedScene>(modelPath) is PackedScene ps)
        {
            var model = ps.Instantiate<Node3D>();
            AddChild(model);
            BindChassisNodes(model);

            _nluElev = model.FindChild("NLU_Elev", true, false) as Node3D;
            _hydraulicBarrel = model.FindChild("Hydraulic_Barrel", true, false) as Node3D;
            _hydraulicPiston = model.FindChild("Hydraulic_Piston", true, false) as Node3D;
            _pistonRestPos = _hydraulicPiston?.Position ?? Vector3.Zero;

            string[] outNames = { "Outrigger_FL", "Outrigger_FR", "Outrigger_RL", "Outrigger_RR" };
            for (int i = 0; i < 4; i++)
            {
                _outriggers[i] = model.FindChild(outNames[i], true, false) as Node3D;
                _outriggerRestScale[i] = _outriggers[i]?.Scale ?? Vector3.One;
            }

            PackedScene droneScene = ResourceLoader.Exists(DroneModelPath) ? GD.Load<PackedScene>(DroneModelPath) : null;
            for (int k = 1; k <= 5; k++)
            {
                var slot = model.FindChild($"Drone_Slot_{k}", true, false) as Node3D;
                var panel = model.FindChild($"Roof_Panel_{k}", true, false) as Node3D;
                Node3D vis = null;
                if (slot != null && droneScene != null)
                {
                    vis = droneScene.Instantiate<Node3D>();
                    vis.Name = $"StowedShahed_{k}";
                    vis.Scale = Vector3.One * 0.85f;
                    slot.AddChild(vis);
                }
                if (slot != null)
                {
                    Cells.Add(new DroneCell
                    {
                        Index = k,
                        Slot = slot,
                        RoofPanel = panel,
                        Visual = vis,
                    });
                }
            }
        }

        if (Cells.Count == 0)
        {
            for (int k = 1; k <= 5; k++)
                Cells.Add(new DroneCell { Index = k, Slot = this });
        }

        Launcher = new SwarmLauncher
        {
            Name = "SwarmLauncher",
            World = World ?? GetParent(),
            Side = Side,
            SettingsPath = DroneSettingsPath,
            WaveSize = MaxCells,
            LaunchIntervalSec = 0.8f,
            AzimuthSpreadDeg = 22f,
            AltitudeMinM = 45f,
            AltitudeMaxM = 85f,
            LateralSpacingM = 120f,
        };
        AddChild(Launcher);
        Launcher.DroneLaunched += OnSwarmDroneLaunched;
        _waveHooked = true;

        Navigator = RoadNavigator.For(this);
        ShootAndScoot = EaboShootAndScoot.For(this);

        RadarEcho.Hook(GetTree());
        _echo = RadarEcho.Attach(this, new RadarEchoSettings
        {
            DisplayName = "Shahed-136 Launcher · Echo",
            ContactName = "OWA TEL Truck",
            CrossSection = 10f,
            BowOnFactor = 0.7f,
            Height = 3.2f,
            TypicalSpeed = 0f,
            GrowTime = 0f,
        }, null, Side);

        AlignToTerrain();
    }

    public Vector3 LaunchOrigin
    {
        get
        {
            var ready = Cells.FirstOrDefault(c => !c.Fired && c.Slot != null && IsInstanceValid(c.Slot));
            if (ready != null) return ready.Slot.GlobalPosition + Vector3.Up * 4f;
            return GlobalPosition + Vector3.Up * 5f;
        }
    }

    public void OrderDeployLauncher()
    {
        if (Destroyed || Embarked) return;
        DriveRoute.Clear();
        RouteIndex = 0;
        _wantDeployed = true;
        LastAlert = "Halting, deploying outriggers, and elevating 5-cell Shahed launcher...";
    }

    public void OrderStowLauncher()
    {
        if (_launching) return;
        _wantDeployed = false;
        LastAlert = "Stowing Shahed launcher container for road march...";
    }

    public void DeployImmediate()
    {
        DriveRoute.Clear();
        RouteIndex = 0;
        _wantDeployed = true;
        Elev01 = 1f;
        LauncherState = ShahedLauncherState.Ready;
        ApplyLauncherPose();
    }

    public void StowImmediate()
    {
        _wantDeployed = false;
        _launching = false;
        Elev01 = 0f;
        LauncherState = ShahedLauncherState.Stowed;
        ApplyLauncherPose();
    }

    public override bool OrderDriveTo(Vector3 destWorld)
    {
        if (_launching) return false;
        _wantDeployed = false;
        return base.OrderDriveTo(destWorld);
    }

    public override bool OrderFollowRoadPath(List<Vector3> path, float? finalHeadingDeg = null)
    {
        if (_launching) return false;
        _wantDeployed = false;
        return base.OrderFollowRoadPath(path, finalHeadingDeg);
    }

    public bool OrderDriveToSite(TheaterSite site, Roads roads = null)
    {
        if (_launching || Destroyed || Embarked || site == null) return false;
        _wantDeployed = false;
        Navigator ??= RoadNavigator.For(this);
        return Navigator != null && Navigator.RouteToSite(site, roads: roads);
    }

    /// <summary>Reloads one expended drone rail at a Depot or Pier. Returns true if a cell was reloaded.</summary>
    public bool ReloadOneDrone()
    {
        foreach (var c in Cells)
        {
            if (!c.Fired) continue;
            c.Fired = false;
            if (c.Visual != null && IsInstanceValid(c.Visual)) c.Visual.Visible = true;
            if (c.RoofPanel != null && IsInstanceValid(c.RoofPanel)) c.RoofPanel.Rotation = Vector3.Zero;
            return true;
        }
        return false;
    }

    /// <summary>Marks up to <paramref name="count"/> drone cells as expended.</summary>
    public int ExpendDrones(int count)
    {
        int n = 0;
        foreach (var c in Cells)
        {
            if (n >= count) break;
            if (c.Fired) continue;
            c.Fired = true;
            if (c.Visual != null && IsInstanceValid(c.Visual)) c.Visual.Visible = false;
            n++;
        }
        return n;
    }

    /// <summary>
    /// Elevates the 5-cell launcher and fires a staggered <c>shahed136</c> wave via <see cref="SwarmLauncher"/>.
    /// </summary>
    public bool QueueWaveMission(
        Ship target,
        int count = 0,
        IReadOnlyList<Vector3> waypoints = null,
        string settingsPathOverride = null,
        Vector3? groundTargetPoint = null)
    {
        if (Destroyed || Embarked || ReadyCount <= 0) return false;
        int shots = Mathf.Clamp(count > 0 ? count : MaxCells, 1, ReadyCount);
        _pendingWaves.Enqueue(new QueuedWave
        {
            Target = target,
            Count = shots,
            Waypoints = waypoints != null ? new List<Vector3>(waypoints) : null,
            SettingsPathOverride = settingsPathOverride ?? DroneSettingsPath,
            GroundTargetPoint = groundTargetPoint,
        });
        OrderDeployLauncher();
        LastAlert = $"Preparing {shots}x Shahed-136 OWA wave...";
        return true;
    }

    /// <summary>Immediately elevates and spawns an in-flight <c>shahed136</c> wave via <see cref="SwarmLauncher"/>.</summary>
    public List<DecoyDrone> LaunchWaveImmediate(
        Ship target,
        int count = 0,
        IReadOnlyList<Vector3> waypoints = null,
        string settingsPathOverride = null)
    {
        var list = new List<DecoyDrone>();
        if (Destroyed || Embarked || ReadyCount <= 0 || Launcher == null) return list;

        DeployImmediate();
        SyncLauncherContext();
        int shots = Mathf.Clamp(count > 0 ? count : ReadyCount, 1, ReadyCount);
        list = Launcher.SpawnWaveInFlight(
            LaunchOrigin,
            target,
            shots,
            alongTrackSpacingM: 180f,
            waypoints: waypoints,
            settingsPathOverride: settingsPathOverride ?? DroneSettingsPath);
        FinishSalvo($"Launched {list.Count}x Shahed-136 OWA wave ({ReadyCount}/{MaxCells} remaining).");
        return list;
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        if (dt <= 0f) return;

        if (_echo != null && IsInstanceValid(_echo))
            _echo.Side = Side;
        SyncLauncherContext();

        StepLauncherArticulation(dt);
        StepGroundDriving(dt);
    }

    private void SyncLauncherContext()
    {
        if (Launcher == null || !IsInstanceValid(Launcher)) return;
        Launcher.Side = Side;
        if (World != null && IsInstanceValid(World))
            Launcher.World = World;
        else if (GetParent() is Node parent && IsInstanceValid(parent))
            Launcher.World = parent;
    }

    private void StepLauncherArticulation(float dt)
    {
        float target = (_wantDeployed && !Destroyed && !Embarked && Speed <= 0.35f) ? 1f : 0f;
        if (!_launching)
        {
            if (Mathf.Abs(Elev01 - target) > 0.001f)
            {
                Elev01 = Mathf.MoveToward(Elev01, target, dt / ElevateDurationSec);
                LauncherState = target > 0.5f ? ShahedLauncherState.Elevating : ShahedLauncherState.Stowing;
            }
            else
            {
                LauncherState = Elev01 >= 0.99f ? ShahedLauncherState.Ready : ShahedLauncherState.Stowed;
            }
        }

        ApplyLauncherPose();

        if (LauncherState == ShahedLauncherState.Ready && !_launching && _pendingWaves.Count > 0 && Launcher != null)
        {
            var wave = _pendingWaves.Dequeue();
            _launching = true;
            LauncherState = ShahedLauncherState.Firing;
            SyncLauncherContext();
            var wps = wave.Waypoints;
            if ((wps == null || wps.Count == 0) && wave.GroundTargetPoint is Vector3 gp)
                wps = new List<Vector3> { gp };
            Launcher.OrderWave(LaunchOrigin, wave.Target, wave.Count, wps, wave.SettingsPathOverride);
        }
    }

    private void ApplyLauncherPose()
    {
        if (_nluElev != null && IsInstanceValid(_nluElev))
            _nluElev.Rotation = new Vector3(Mathf.DegToRad(ElevateAngleDeg * Elev01), 0f, 0f);

        if (_hydraulicBarrel != null && IsInstanceValid(_hydraulicBarrel))
            _hydraulicBarrel.Rotation = new Vector3(Mathf.DegToRad(22f * Elev01), 0f, 0f);

        if (_hydraulicPiston != null && IsInstanceValid(_hydraulicPiston))
            _hydraulicPiston.Position = _pistonRestPos + new Vector3(0f, Elev01 * 0.85f, 0f);

        float jack01 = Mathf.Clamp(Elev01 * 1.5f, 0f, 1f);
        for (int i = 0; i < 4; i++)
        {
            if (_outriggers[i] == null || !IsInstanceValid(_outriggers[i])) continue;
            Vector3 deployed = new(_outriggerRestScale[i].X, 1.95f, _outriggerRestScale[i].Z);
            _outriggers[i].Scale = _outriggerRestScale[i].Lerp(deployed, jack01);
        }

        float lidOpen01 = _launching || LauncherState == ShahedLauncherState.Ready ? Mathf.Clamp((Elev01 - 0.7f) / 0.3f, 0f, 1f) : 0f;
        foreach (var c in Cells)
        {
            if (c.RoofPanel == null || !IsInstanceValid(c.RoofPanel)) continue;
            float openFrac = c.Fired ? 1f : lidOpen01;
            c.RoofPanel.Rotation = new Vector3(Mathf.DegToRad(-82f * openFrac), 0f, 0f);
        }
    }

    private void OnSwarmDroneLaunched(DecoyDrone drone)
    {
        var cell = Cells.FirstOrDefault(c => !c.Fired);
        if (cell != null)
        {
            cell.Fired = true;
            if (cell.Visual != null && IsInstanceValid(cell.Visual))
                cell.Visual.Visible = false;
            if (cell.RoofPanel != null && IsInstanceValid(cell.RoofPanel))
                cell.RoofPanel.Rotation = new Vector3(Mathf.DegToRad(-82f), 0f, 0f);
        }

        DroneLaunched?.Invoke(drone);

        if (Launcher != null && Launcher.PendingCount == 0)
        {
            _launching = false;
            LauncherState = Elev01 >= 0.99f ? ShahedLauncherState.Ready : ShahedLauncherState.Stowed;
            FinishSalvo($"Shahed-136 wave launched ({ReadyCount}/{MaxCells} remaining).");
        }
    }

    private void FinishSalvo(string alert)
    {
        LastAlert = alert;
        ShootAndScoot?.NotifySalvoFired(GlobalPosition);
        SalvoCompleted?.Invoke(this);
    }
}
