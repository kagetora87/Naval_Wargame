using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using NavalWargame.Sensors.Radar;
using NavalWargame.Weapons;
using F = NavalWargame.Weapons.Fx.Fx;

namespace NavalWargame.Vehicles;

public enum NmesisLauncherState
{
    Stowed,
    Elevating,
    Ready,
    Firing,
    Stowing,
}

/// <summary>
/// USMC NMESIS (Navy/Marine Expeditionary Ship Interdiction System):
///   - Inherits <see cref="GroundVehicleBase"/> (exact road surface height, hybrid road/off-road driving, 0.59 m wheels, headlights, truck audio)
///   - Launcher stowed flat while driving; elevates to +35° over 10 s with real hydraulic raise/lower audio
///   - Requires a friendly alive <see cref="JltvVehicle"/> Command Vehicle within 1 km to execute NSM Fire Missions
///   - Bottom-hinged canister flaps slam open downward (-100°) with real lid-slam sound, revealing the NSM inside,
///     then launches with full LCS NSM FX + overland terrain-clearance -> sea-skimming descent
/// </summary>
public partial class NmesisVehicle : GroundVehicleBase
{
    public static new readonly List<NmesisVehicle> All = new();

    public const string DefaultModelPath = "res://assets/vehicles/nmesis/nmesis.gltf";
    public const string Yj83TelModelPath = "res://assets/vehicles/yj83_tel/yj83_tel.gltf";
    public string ModelPathOverride = "";
    public const float ElevateAngleDeg = 35f;
    public const float ElevateDurationSec = 10.0f;
    public const float FlapOpenAngleDeg = -100f;

    public NsmSettings WeaponSettings = NsmSettings.Default;
    public NmesisLauncherState LauncherState { get; private set; } = NmesisLauncherState.Stowed;
    public float Elev01 { get; private set; }

    public sealed class TubeCell
    {
        public int Index;
        public Node3D Mouth, Round, Cover, Rear;
        public Basis CoverRest;
        public bool Fired;
    }
    public readonly List<TubeCell> Cells = new();
    public int ReadyCount => Cells.Count(c => !c.Fired);
    public int ExpendedCount => Cells.Count - ReadyCount;
    public int MaxCells => Cells.Count;
    public Eabo.EaboShootAndScoot ShootAndScoot { get; private set; }
    /// <summary>Raised when an NSM salvo finishes launching (feeds <see cref="Eabo.EaboShootAndScoot"/>).</summary>
    public event Action<NmesisVehicle> SalvoCompleted;

    private Node3D _nluElev;
    private AudioStreamPlayer3D _hydraulicSfx;
    private bool _wantDeployed;
    private bool _launching;
    private readonly Queue<Action> _pendingFires = new();

    protected override bool CanDriveNow => !Destroyed && !Embarked && !_wantDeployed && !_launching && Elev01 <= 0.02f;

    public string MissionStatus => LauncherState switch
    {
        NmesisLauncherState.Elevating => $"ELEVATING NLU ({Elev01 * 100f:0}%)",
        NmesisLauncherState.Ready => "LAUNCH READY (+35°)",
        NmesisLauncherState.Firing => "FIRING NSM SALVO",
        NmesisLauncherState.Stowing => $"STOWING NLU ({Elev01 * 100f:0}%)",
        _ => DriveRoute.Count > RouteIndex ? $"{(OnRoadNow ? "ROAD" : "OFF-ROAD")} ({Speed * 3.6f:0} km/h)" : "STOWED · STANDING BY",
    };

    /// <summary>Checks whether an alive friendly JLTV Command Vehicle is within 1,000 m (1 km) to authorize firing.</summary>
    public bool HasCommandLink(out JltvVehicle cmd, out float distMeters)
    {
        cmd = null;
        distMeters = float.PositiveInfinity;
        foreach (var j in JltvVehicle.All)
        {
            if (j == null || !IsInstanceValid(j) || j.Destroyed || j.Side != Side) continue;
            float d = GlobalPosition.DistanceTo(j.GlobalPosition);
            if (d < distMeters) { distMeters = d; cmd = j; }
        }
        return cmd != null && distMeters <= JltvVehicle.CommandRangeMeters;
    }

    public override void _EnterTree() { base._EnterTree(); if (!All.Contains(this)) All.Add(this); }
    public override void _ExitTree() { All.Remove(this); base._ExitTree(); }

    public override void _Ready()
    {
        string modelPath = !string.IsNullOrEmpty(ModelPathOverride) ? ModelPathOverride : DefaultModelPath;
        if (ResourceLoader.Exists(modelPath) && GD.Load<PackedScene>(modelPath) is PackedScene ps)
        {
            var model = ps.Instantiate<Node3D>();
            AddChild(model);
            BindChassisNodes(model);

            _nluElev = model.FindChild("NLU_Elev", true, false) as Node3D;
            for (int k = 1; k <= 3; k++)
            {
                var mouth = (model.FindChild($"NSM_{k}", true, false) ?? model.FindChild($"Missile_Spawn_{k}", true, false)) as Node3D;
                var round = model.FindChild($"NSM_Round_{k}", true, false) as Node3D;
                var cover = (model.FindChild($"NSM_Cover_{k}", true, false) ?? model.FindChild($"Canister_Cap_{k}", true, false)) as Node3D;
                var rear = (model.FindChild($"NSM_Rear_{k}", true, false) ?? model.FindChild($"Backblast_{k}", true, false)) as Node3D;
                if (mouth != null)
                {
                    Cells.Add(new TubeCell
                    {
                        Index = k,
                        Mouth = mouth,
                        Round = round,
                        Cover = cover,
                        Rear = rear,
                        CoverRest = cover?.Basis ?? Basis.Identity,
                    });
                }
            }
        }
        if (Cells.Count == 0)
        {
            for (int k = 1; k <= 2; k++)
                Cells.Add(new TubeCell { Index = k, Mouth = this, CoverRest = Basis.Identity });
        }
        ShootAndScoot = Eabo.EaboShootAndScoot.For(this);
        SetupHydraulicAudio();
        AlignToTerrain();
    }

    /// <summary>Reloads one expended NSM canister at a Depot or Pier. Returns true if a canister was reloaded.</summary>
    public bool ReloadOneCanister()
    {
        foreach (var c in Cells)
        {
            if (!c.Fired) continue;
            c.Fired = false;
            if (c.Round != null && IsInstanceValid(c.Round)) c.Round.Visible = true;
            if (c.Cover != null && IsInstanceValid(c.Cover)) c.Cover.Basis = c.CoverRest;
            return true;
        }
        return false;
    }

    /// <summary>Marks up to <paramref name="count"/> canisters as expended (for EABO tests/scenarios).</summary>
    public int ExpendCanisters(int count)
    {
        int n = 0;
        foreach (var c in Cells)
        {
            if (n >= count) break;
            if (c.Fired) continue;
            c.Fired = true;
            if (c.Round != null && IsInstanceValid(c.Round)) c.Round.Visible = false;
            n++;
        }
        return n;
    }

    private void SetupHydraulicAudio()
    {
        if (DisplayServer.GetName() == "headless") return;
        const string path = "res://assets/audio/vehicles/launcher_raise_lower.mp3";
        if (!ResourceLoader.Exists(path) || ResourceLoader.Load<AudioStream>(path) is not AudioStream st) return;
        if (st is AudioStreamMP3 mp3) mp3.Loop = true;
        _hydraulicSfx = new AudioStreamPlayer3D
        {
            Name = "LauncherHydraulicAudio",
            Stream = st,
            UnitSize = 75f,
            MaxDistance = 2200f,
            VolumeDb = -2f,
        };
        AddChild(_hydraulicSfx);
    }

    public void OrderDeployLauncher()
    {
        DriveRoute.Clear();
        RouteIndex = 0;
        _wantDeployed = true;
        LastAlert = "Halting and elevating NSM Launch Unit (10 s)...";
    }

    public void OrderStowLauncher()
    {
        if (_launching) return;
        _wantDeployed = false;
        LastAlert = "Stowing NSM Launch Unit (10 s)...";
    }

    public override bool OrderDriveTo(Vector3 destWorld)
    {
        if (_launching) return false;
        _wantDeployed = false;
        return base.OrderDriveTo(destWorld);
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        StepLauncherArticulation(dt);
        StepGroundDriving(dt);
    }

    private void StepLauncherArticulation(float dt)
    {
        float target = _wantDeployed ? 1f : 0f;
        if (_wantDeployed && Speed > 0.35f) target = 0f;

        bool movingNlu = false;
        if (!_launching)
        {
            if (Mathf.Abs(Elev01 - target) > 0.001f)
            {
                Elev01 = Mathf.MoveToward(Elev01, target, dt / ElevateDurationSec);
                LauncherState = target > 0.5f ? NmesisLauncherState.Elevating : NmesisLauncherState.Stowing;
                movingNlu = true;
            }
            else
            {
                LauncherState = Elev01 >= 0.99f ? NmesisLauncherState.Ready : NmesisLauncherState.Stowed;
            }
        }

        if (_hydraulicSfx != null && IsInstanceValid(_hydraulicSfx))
        {
            if (movingNlu && !_hydraulicSfx.Playing) _hydraulicSfx.Play();
            else if (!movingNlu && _hydraulicSfx.Playing) _hydraulicSfx.Stop();
        }

        if (_nluElev != null && IsInstanceValid(_nluElev))
            _nluElev.Rotation = new Vector3(Mathf.DegToRad(ElevateAngleDeg * Elev01), 0f, 0f);

        if (LauncherState == NmesisLauncherState.Ready && !_launching && _pendingFires.Count > 0)
            _pendingFires.Dequeue()?.Invoke();
    }

    // ========================================================================= NSM LAUNCH (EXACT LCS FX + LID SLAM!)
    public bool QueueFireMission(
        RadarTrack track,
        int salvoCount,
        IReadOnlyList<Vector3> waypoints = null,
        float? seekerOnOverride = null,
        MissileLaunchMode launchMode = MissileLaunchMode.Rbl,
        Vector3? bolDir = null,
        float bolEnable = 4000f,
        float bolDestruct = 80000f,
        MissileTerminalProfile profile = MissileTerminalProfile.SeaSkim)
    {
        if (ReadyCount <= 0) return false;
        if (!HasCommandLink(out _, out float cmdDist))
        {
            LastAlert = $"FIRE DENIED: No JLTV Command Vehicle within 1 km ({(float.IsInfinity(cmdDist) ? "NONE" : $"{cmdDist:0} m")}).";
            return false;
        }
        int shots = Mathf.Clamp(salvoCount, 1, ReadyCount);
        var wps = waypoints != null ? new List<Vector3>(waypoints) : null;

        OrderDeployLauncher();
        _pendingFires.Enqueue(() => _ = FireSalvoAsync(track, shots, wps, seekerOnOverride, launchMode, bolDir, bolEnable, bolDestruct, profile));
        LastAlert = $"Preparing {shots}× NSM salvo ({(track != null ? track.Name : "BOL")}).";
        return true;
    }

    private async Task FireSalvoAsync(
        RadarTrack track,
        int shots,
        List<Vector3> waypoints,
        float? seekerOnOverride,
        MissileLaunchMode launchMode,
        Vector3? bolDir,
        float bolEnable,
        float bolDestruct,
        MissileTerminalProfile profile)
    {
        _launching = true;
        LauncherState = NmesisLauncherState.Firing;
        Node world = World ?? GetTree()?.CurrentScene;

        Sfx.Play(this, Sfx.Alarm, Vector3.Up * 2f, attach: true);
        await ToSignal(GetTree().CreateTimer(1.2f, false), SceneTreeTimer.SignalName.Timeout);

        for (int s = 0; s < shots; s++)
        {
            var cell = Cells.FirstOrDefault(c => !c.Fired);
            if (cell == null) break;
            await FireCellAsync(cell, track, waypoints, seekerOnOverride, launchMode, bolDir, bolEnable, bolDestruct, profile, world);
            if (s < shots - 1)
                await ToSignal(GetTree().CreateTimer(1.4f, false), SceneTreeTimer.SignalName.Timeout);
        }

        _launching = false;
        LauncherState = NmesisLauncherState.Ready;
        LastAlert = $"NSM salvo complete ({ReadyCount}/{MaxCells} remaining).";
        SalvoCompleted?.Invoke(this);
    }

    private async Task FireCellAsync(
        TubeCell cell,
        RadarTrack track,
        List<Vector3> waypoints,
        float? seekerOnOverride,
        MissileLaunchMode launchMode,
        Vector3? bolDir,
        float bolEnable,
        float bolDestruct,
        MissileTerminalProfile profile,
        Node world)
    {
        cell.Fired = true;

        // 1. Slam front canister flap open DOWNWARD (-100 deg) with real lid-slam sound!
        if (cell.Cover != null && IsInstanceValid(cell.Cover))
        {
            Basis openBasis = cell.CoverRest * new Basis(Vector3.Right, Mathf.DegToRad(FlapOpenAngleDeg));
            var tw = CreateTween();
            tw.TweenProperty(cell.Cover, "basis", openBasis, 0.36f).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
            Sfx.Play(world ?? this, VehicleSfx.LidSlam, cell.Mouth.GlobalPosition);
        }
        await ToSignal(GetTree().CreateTimer(0.55f, false), SceneTreeTimer.SignalName.Timeout);
        if (!IsInstanceValid(this) || !IsInsideTree()) return;

        // 2. Compute launch axis & rear exhaust vent
        Vector3 mouth = cell.Mouth.GlobalPosition;
        Vector3 axis = cell.Round != null && IsInstanceValid(cell.Round)
            ? (mouth - cell.Round.GlobalPosition).Normalized()
            : (-cell.Mouth.GlobalBasis.Z).Normalized();
        Vector3 rear = cell.Rear != null && IsInstanceValid(cell.Rear)
            ? cell.Rear.GlobalPosition
            : mouth - axis * NsmLauncher.CanisterLength;

        // 3. Exact LCS NSM launch FX: front flame, fiery rear backblast, smoke cloud, flash light & Sfx
        if (world != null && DisplayServer.GetName() != "headless")
        {
            Sfx.Play(world, Sfx.Launch, mouth);

            F.Burst(world, new F.Spec
            {
                Amount = 22, LifeMin = 0.25f, LifeMax = 0.55f, EmitBox = new Vector3(0.28f, 0.28f, 0.1f),
                Direction = axis, Spread = 24f, SpeedMin = 12f, SpeedMax = 28f, Tau = 0.5f,
                SizeStart = 0.7f, SizeEnd = 2.6f, Opacity = 0.92f,
                ColorStart = new Color(1f, 0.88f, 0.52f), ColorEnd = new Color(0.95f, 0.52f, 0.18f),
                Emission = 7.5f, EmissionDecay = 0.35f, EmissionColor = new Color(1f, 0.65f, 0.22f), VisibleRadius = 600f,
            }, mouth);

            F.Burst(world, new F.Spec
            {
                Amount = 32, LifeMin = 0.30f, LifeMax = 0.70f, EmitBox = new Vector3(0.32f, 0.32f, 0.1f),
                Direction = -axis, Spread = 30f, SpeedMin = 18f, SpeedMax = 42f, Tau = 0.45f,
                SizeStart = 0.9f, SizeEnd = 3.8f, Opacity = 0.95f,
                ColorStart = new Color(1f, 0.85f, 0.45f), ColorEnd = new Color(0.92f, 0.48f, 0.15f),
                Emission = 8.0f, EmissionDecay = 0.38f, EmissionColor = new Color(1f, 0.60f, 0.20f), VisibleRadius = 900f,
            }, rear);

            F.Burst(world, new F.Spec
            {
                Amount = 34, LifeMin = 5.0f, LifeMax = 11.0f, EmitBox = new Vector3(1.4f, 0.5f, 1.4f),
                Direction = -axis, Spread = 65f, SpeedMin = 3f, SpeedMax = 11f, Tau = 0.65f,
                Wind = F.WindVelocity(0.8f), SizeStart = 1.4f, SizeEnd = 8.2f, Opacity = 0.80f,
                ColorStart = new Color(0.88f, 0.86f, 0.82f), ColorEnd = new Color(0.75f, 0.76f, 0.78f), VisibleRadius = 1200f,
            }, rear - axis * 0.8f);

            var fl = new F.FlashLight
            {
                LightColor = new Color(1f, 0.76f, 0.38f), OmniRange = 45f, Peak = 14f, Hold = 0.14f, Decay = 0.35f,
                Life = 0.6f, ShadowEnabled = false,
            };
            world.AddChild(fl);
            fl.GlobalPosition = mouth + axis * 0.6f;
        }

        // 4. Spawn real existing NSM Missile with OverlandTransit = true
        Transform3D tubeXf = new(Basis.LookingAt(axis, Vector3.Up), rear);
        var m = Missile.Create(tubeXf);
        m.Name = $"NSM_{Name}_{cell.Index}";
        m.TubeFrame = cell.Mouth;
        m.TubeLength = NsmLauncher.CanisterLength;
        m.OverlandTransit = true;
        m.ApplySettings(WeaponSettings);
        m.TerminalProfile = profile;
        m.LaunchSide = Side;

        if (launchMode == MissileLaunchMode.Bol)
            m.CueBol(bolDir ?? axis, bolEnable, bolDestruct, null);
        else if (track != null)
            m.CueFromTrack(track, null, MissileGuidanceMode.FireAndForget, WeaponSettings);

        if (waypoints != null && waypoints.Count > 0) m.Waypoints.AddRange(waypoints);
        if (seekerOnOverride.HasValue) m.SeekerOnDistance = seekerOnOverride.Value;

        var wh = WeaponSettings?.Warhead;
        m.Impact = (ms, at, d, hit) => Explosion.At(world, at, d, hit ? (ms.StruckShip ?? ms.LockedShip) : null, warhead: wh, onLand: ms.HitLand);

        world?.AddChild(m);
        if (cell.Round != null && IsInstanceValid(cell.Round))
            cell.Round.Visible = false;
    }
}
