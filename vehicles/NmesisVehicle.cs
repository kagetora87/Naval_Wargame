using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using NavalWargame.Sensors.Radar;
using NavalWargame.Ships;
using NavalWargame.Weapons;
using NavalWargame.World;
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
///   - Unmanned Oshkosh ROGUE-Fires JLTV 4×4 carrying the twin-canister Raytheon NSM Launch Unit (NLU)
///   - Drives along existing island roads (<see cref="TerrainWorld.Roads"/>) via A* road-network pathfinding
///   - Exact wheel rotation synchronized to ground travel distance (Δθ = d / WheelRadius, R = 0.59 m) + front steering
///   - Functioning LED headlights (SpotLight3D + emissive lenses)
///   - Launcher stowed flat while driving; elevates to +35° when ready to launch
///   - Bottom-hinged canister flaps slam open downward (-100°), revealing the NSM missile inside the tube,
///     then launches with full LCS NSM effects (alarm, front flame, rear backblast, smoke, flash light, Sfx)
///   - Overland high-altitude terrain clearance -> sea-skimming descent over open water
/// </summary>
public partial class NmesisVehicle : Node3D
{
    public static readonly List<NmesisVehicle> All = new();

    public const string DefaultModelPath = "res://assets/vehicles/nmesis/nmesis.gltf";
    /// <summary>Exact Michelin XZL 395/85R20 outer tire radius in nmesis.gltf (m).</summary>
    public const float WheelRadius = 0.59f;
    public const float ElevateAngleDeg = 35f;
    public const float FlapOpenAngleDeg = -100f;
    public const float MaxRoadSpeedMs = 16.5f; // ~59 km/h tactical convoy speed

    public Node World;
    public int Side = 0;
    public NsmSettings WeaponSettings = NsmSettings.Default;
    public bool Link16Enabled = true;

    public float HeadingDeg { get; private set; }
    public float Speed { get; private set; }
    public NmesisLauncherState LauncherState { get; private set; } = NmesisLauncherState.Stowed;
    public float Elev01 { get; private set; } // 0 = stowed flat, 1 = elevated +35 deg
    public bool HeadlightsOn { get; private set; } = true;
    public string LastAlert { get; private set; } = "Stowed on road.";

    public readonly List<Vector3> RoadRoute = new();
    public int RouteIndex { get; private set; }

    public Vector3 Forward => new(Mathf.Sin(Mathf.DegToRad(HeadingDeg)), 0f, -Mathf.Cos(Mathf.DegToRad(HeadingDeg)));

    public sealed class TubeCell
    {
        public int Index;
        public Node3D Mouth, Round, Cover, Rear;
        public Basis CoverRest;
        public bool Fired;
    }
    public readonly List<TubeCell> Cells = new();
    public int ReadyCount => Cells.Count(c => !c.Fired);
    public int MaxCells => Cells.Count;

    private Node3D _model, _nluElev;
    private Node3D _wheelFlSteer, _wheelFrSteer, _wheelFl, _wheelFr, _wheelRl, _wheelRr;
    private SpotLight3D _spotL, _spotR;
    private float _wheelSpinRad;
    private float _steerRad;
    private bool _wantDeployed;
    private bool _launching;
    private readonly Queue<Action> _pendingFires = new();

    public string MissionStatus => LauncherState switch
    {
        NmesisLauncherState.Elevating => "ELEVATING NLU (+35°)",
        NmesisLauncherState.Ready => "LAUNCH READY (+35°)",
        NmesisLauncherState.Firing => "FIRING NSM SALVO",
        NmesisLauncherState.Stowing => "STOWING NLU",
        _ => RoadRoute.Count > RouteIndex ? $"DRIVING ON ROAD ({Speed * 3.6f:0} km/h)" : "STOWED · STANDING BY",
    };

    public override void _EnterTree() { if (!All.Contains(this)) All.Add(this); }
    public override void _ExitTree() { All.Remove(this); }

    public override void _Ready()
    {
        if (ResourceLoader.Exists(DefaultModelPath) && GD.Load<PackedScene>(DefaultModelPath) is PackedScene ps)
        {
            _model = ps.Instantiate<Node3D>();
            AddChild(_model);

            _wheelFlSteer = _model.FindChild("Wheel_FL_Steer", true, false) as Node3D;
            _wheelFrSteer = _model.FindChild("Wheel_FR_Steer", true, false) as Node3D;
            _wheelFl = _model.FindChild("Wheel_FL", true, false) as Node3D;
            _wheelFr = _model.FindChild("Wheel_FR", true, false) as Node3D;
            _wheelRl = _model.FindChild("Wheel_RL", true, false) as Node3D;
            _wheelRr = _model.FindChild("Wheel_RR", true, false) as Node3D;
            _nluElev = _model.FindChild("NLU_Elev", true, false) as Node3D;

            for (int k = 1; k <= 2; k++)
            {
                var mouth = _model.FindChild($"NSM_{k}", true, false) as Node3D;
                var round = _model.FindChild($"NSM_Round_{k}", true, false) as Node3D;
                var cover = _model.FindChild($"NSM_Cover_{k}", true, false) as Node3D;
                var rear = _model.FindChild($"NSM_Rear_{k}", true, false) as Node3D;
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

            SetupHeadlights();
        }
        AlignToTerrain();
    }

    private void SetupHeadlights()
    {
        if (DisplayServer.GetName() == "headless" || _model == null) return;
        var hlL = _model.FindChild("Headlight_L", true, false) as Node3D;
        var hlR = _model.FindChild("Headlight_R", true, false) as Node3D;
        _spotL = CreateHeadlightSpot(hlL, new Vector3(-0.78f, 1.18f, -2.85f));
        _spotR = CreateHeadlightSpot(hlR, new Vector3(0.78f, 1.18f, -2.85f));
        ApplyHeadlights();
    }

    private SpotLight3D CreateHeadlightSpot(Node3D anchor, Vector3 fallbackLocal)
    {
        var spot = new SpotLight3D
        {
            LightColor = new Color(1.0f, 0.96f, 0.88f),
            LightEnergy = 5.5f,
            SpotRange = 95f,
            SpotAngle = 36f,
            SpotAttenuation = 1.4f,
            ShadowEnabled = false,
            RotationDegrees = new Vector3(-6f, 0f, 0f), // slight downward road dip
        };
        if (anchor != null)
        {
            anchor.AddChild(spot);
            spot.Position = Vector3.Zero;
        }
        else
        {
            _model.AddChild(spot);
            spot.Position = fallbackLocal;
        }
        return spot;
    }

    public void SetHeadlights(bool on)
    {
        HeadlightsOn = on;
        ApplyHeadlights();
    }

    private void ApplyHeadlights()
    {
        if (_spotL != null && IsInstanceValid(_spotL)) _spotL.Visible = HeadlightsOn;
        if (_spotR != null && IsInstanceValid(_spotR)) _spotR.Visible = HeadlightsOn;
    }

    // ========================================================================= DEPLOY / STOW & MOVEMENT
    public void PlaceOnRoad(Vector3 worldPos, float headingDeg)
    {
        HeadingDeg = Mathf.Wrap(headingDeg, 0f, 360f);
        float gh = TerrainWorld.SampleGroundHeight(new Vector2(worldPos.X, worldPos.Z));
        GlobalPosition = new Vector3(worldPos.X, gh > -100f ? gh : worldPos.Y, worldPos.Z);
        AlignToTerrain();
    }

    public void OrderDeployLauncher()
    {
        RoadRoute.Clear();
        RouteIndex = 0;
        _wantDeployed = true;
        LastAlert = "Halting and elevating NSM Launch Unit (+35°).";
    }

    public void OrderStowLauncher()
    {
        if (_launching) return;
        _wantDeployed = false;
        LastAlert = "Stowing NSM Launch Unit for road transit.";
    }

    /// <summary>Plans a path along the island's existing road network to the closest road point near <paramref name="destWorld"/>.</summary>
    public bool OrderDriveTo(Vector3 destWorld)
    {
        if (_launching) return false;
        var path = PlanRoadPath(GlobalPosition, destWorld);
        if (path == null || path.Count < 2)
        {
            LastAlert = "No island road route found to destination.";
            return false;
        }
        _wantDeployed = false; // always stow launcher while driving!
        RoadRoute.Clear();
        RoadRoute.AddRange(path);
        RouteIndex = 1;
        LastAlert = $"Road march ordered ({path.Count * 4} m along island road).";
        return true;
    }

    // ========================================================================= MAIN TICK
    public override void _Process(double delta)
    {
        float dt = (float)delta;
        StepLauncherArticulation(dt);
        StepRoadDriving(dt);
    }

    private void StepLauncherArticulation(float dt)
    {
        float target = _wantDeployed ? 1f : 0f;
        // Wait until vehicle stops before elevating
        if (_wantDeployed && Speed > 0.35f) target = 0f;

        if (!_launching)
        {
            if (Mathf.Abs(Elev01 - target) > 0.001f)
            {
                Elev01 = Mathf.MoveToward(Elev01, target, dt / 2.2f);
                LauncherState = target > 0.5f ? NmesisLauncherState.Elevating : NmesisLauncherState.Stowing;
            }
            else
            {
                LauncherState = Elev01 >= 0.99f ? NmesisLauncherState.Ready : NmesisLauncherState.Stowed;
            }
        }

        if (_nluElev != null && IsInstanceValid(_nluElev))
            _nluElev.Rotation = new Vector3(Mathf.DegToRad(ElevateAngleDeg * Elev01), 0f, 0f);

        if (LauncherState == NmesisLauncherState.Ready && !_launching && _pendingFires.Count > 0)
        {
            var next = _pendingFires.Dequeue();
            next?.Invoke();
        }
    }

    private void StepRoadDriving(float dt)
    {
        bool hasRoute = RoadRoute.Count > RouteIndex && !_wantDeployed && !_launching;
        // Must be stowed before rolling
        if (hasRoute && Elev01 > 0.02f)
        {
            Speed = Mathf.MoveToward(Speed, 0f, 9f * dt);
            return;
        }

        if (!hasRoute)
        {
            Speed = Mathf.MoveToward(Speed, 0f, 9f * dt);
            _steerRad = Mathf.MoveToward(_steerRad, 0f, 2.5f * dt);
            ApplyWheelTransforms(Speed * dt);
            return;
        }

        // Advance along road waypoints
        Vector3 target = RoadRoute[RouteIndex];
        Vector3 toT = (target - GlobalPosition) with { Y = 0f };
        float dist = toT.Length();
        while (dist < 4.5f && RouteIndex < RoadRoute.Count - 1)
        {
            RouteIndex++;
            target = RoadRoute[RouteIndex];
            toT = (target - GlobalPosition) with { Y = 0f };
            dist = toT.Length();
        }

        if (RouteIndex == RoadRoute.Count - 1 && dist < 3.0f)
        {
            RoadRoute.Clear();
            RouteIndex = 0;
            Speed = 0f;
            LastAlert = "Arrived at firing position on road.";
            return;
        }

        float wantHdg = Mathf.PosMod(Mathf.RadToDeg(Mathf.Atan2(toT.X, -toT.Z)), 360f);
        float errDeg = Mathf.PosMod(wantHdg - HeadingDeg + 180f, 360f) - 180f;

        // Slow down cleanly for sharp road hairpins & final approach
        float curveFactor = Mathf.Clamp(1f - Mathf.Abs(errDeg) / 70f, 0.28f, 1f);
        float endDist = (RoadRoute[^1] - GlobalPosition).Length();
        float approachSpd = Mathf.Clamp(endDist * 0.45f, 2.5f, MaxRoadSpeedMs);
        float wantSpeed = Mathf.Min(MaxRoadSpeedMs * curveFactor, approachSpd);

        Speed = Mathf.MoveToward(Speed, wantSpeed, (wantSpeed > Speed ? 4.5f : 8.5f) * dt);

        // Steer front wheels & turn chassis proportionally to road speed
        float maxTurnRate = Mathf.Clamp(Speed * 7.2f, 0f, 48f);
        float turnStep = Mathf.Clamp(errDeg, -maxTurnRate * dt, maxTurnRate * dt);
        HeadingDeg = Mathf.PosMod(HeadingDeg + turnStep, 360f);
        float wantSteer = Mathf.Clamp(Mathf.DegToRad(-errDeg * 0.8f), -0.55f, 0.55f);
        _steerRad = Mathf.MoveToward(_steerRad, wantSteer, 3.2f * dt);

        float moveDist = Speed * dt;
        Vector3 nextPos = GlobalPosition + Forward * moveDist;
        float gh = TerrainWorld.SampleGroundHeight(new Vector2(nextPos.X, nextPos.Z));
        if (gh > 0.2f)
            GlobalPosition = new Vector3(nextPos.X, gh, nextPos.Z);
        else
        {
            // Never drive into the sea
            RoadRoute.Clear();
            RouteIndex = 0;
            Speed = 0f;
            return;
        }

        AlignToTerrain();
        ApplyWheelTransforms(moveDist);
    }

    private void ApplyWheelTransforms(float distanceTraveled)
    {
        // Exact arc-length -> angle mapping: Δθ = d / R (negative X rolls forward along -Z in Godot)
        _wheelSpinRad = Mathf.Wrap(_wheelSpinRad - distanceTraveled / WheelRadius, -Mathf.Tau, Mathf.Tau);

        if (_wheelFlSteer != null) _wheelFlSteer.Rotation = new Vector3(0f, _steerRad, 0f);
        if (_wheelFrSteer != null) _wheelFrSteer.Rotation = new Vector3(0f, _steerRad, 0f);
        if (_wheelFl != null) _wheelFl.Rotation = new Vector3(_wheelSpinRad, 0f, 0f);
        if (_wheelFr != null) _wheelFr.Rotation = new Vector3(_wheelSpinRad, 0f, 0f);
        if (_wheelRl != null) _wheelRl.Rotation = new Vector3(_wheelSpinRad, 0f, 0f);
        if (_wheelRr != null) _wheelRr.Rotation = new Vector3(_wheelSpinRad, 0f, 0f);
    }

    private void AlignToTerrain()
    {
        Vector3 p = GlobalPosition;
        Vector3 f = Forward;
        Vector3 r = new Vector3(-f.Z, 0f, f.X);
        float hF = TerrainWorld.SampleGroundHeight(new Vector2(p.X + f.X * 1.9f, p.Z + f.Z * 1.9f));
        float hB = TerrainWorld.SampleGroundHeight(new Vector2(p.X - f.X * 1.9f, p.Z - f.Z * 1.9f));
        float hR = TerrainWorld.SampleGroundHeight(new Vector2(p.X + r.X * 1.0f, p.Z + r.Z * 1.0f));
        float hL = TerrainWorld.SampleGroundHeight(new Vector2(p.X - r.X * 1.0f, p.Z - r.Z * 1.0f));
        float hC = TerrainWorld.SampleGroundHeight(new Vector2(p.X, p.Z));
        if (hC > -100f) GlobalPosition = new Vector3(p.X, hC, p.Z);

        Vector3 up = Vector3.Up;
        if (hF > -100f && hB > -100f && hR > -100f && hL > -100f)
        {
            Vector3 slopeF = (f * 3.8f + Vector3.Up * (hF - hB)).Normalized();
            Vector3 slopeR = (r * 2.0f + Vector3.Up * (hR - hL)).Normalized();
            up = slopeR.Cross(slopeF).Normalized();
            if (up.Y < 0.5f) up = Vector3.Up;
        }
        Vector3 orthoF = (f - up * f.Dot(up)).Normalized();
        if (orthoF.LengthSquared() > 0.01f)
            GlobalBasis = Basis.LookingAt(orthoF, up);
    }

    // ========================================================================= NSM LAUNCH (EXACT LCS FX!)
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

        // 1. Slam front canister flap open DOWNWARD (-100 deg around local +X)
        if (cell.Cover != null && IsInstanceValid(cell.Cover))
        {
            Basis openBasis = cell.CoverRest * new Basis(Vector3.Right, Mathf.DegToRad(FlapOpenAngleDeg));
            var tw = CreateTween();
            tw.TweenProperty(cell.Cover, "basis", openBasis, 0.42f).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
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

        // 3. Exact LCS NSM launch effects: front ignition flame, fiery rear backblast, membrane fragments, rolling smoke, flash light & sound!
        if (world != null && DisplayServer.GetName() != "headless")
        {
            Sfx.Play(world, Sfx.Launch, mouth);

            // Fiery front exhaust around missile exit
            F.Burst(world, new F.Spec
            {
                Amount = 22, LifeMin = 0.25f, LifeMax = 0.55f, EmitBox = new Vector3(0.28f, 0.28f, 0.1f),
                Direction = axis, Spread = 24f, SpeedMin = 12f, SpeedMax = 28f, Tau = 0.5f,
                SizeStart = 0.7f, SizeEnd = 2.6f, Opacity = 0.92f,
                ColorStart = new Color(1f, 0.88f, 0.52f), ColorEnd = new Color(0.95f, 0.52f, 0.18f),
                Emission = 7.5f, EmissionDecay = 0.35f, EmissionColor = new Color(1f, 0.65f, 0.22f), VisibleRadius = 600f,
            }, mouth);

            // Intense fiery BACKBLAST out the rear exhaust vent (matching ref3_side_launch.jpg & LCS NSM!)
            F.Burst(world, new F.Spec
            {
                Amount = 32, LifeMin = 0.30f, LifeMax = 0.70f, EmitBox = new Vector3(0.32f, 0.32f, 0.1f),
                Direction = -axis, Spread = 30f, SpeedMin = 18f, SpeedMax = 42f, Tau = 0.45f,
                SizeStart = 0.9f, SizeEnd = 3.8f, Opacity = 0.95f,
                ColorStart = new Color(1f, 0.85f, 0.45f), ColorEnd = new Color(0.92f, 0.48f, 0.15f),
                Emission = 8.0f, EmissionDecay = 0.38f, EmissionColor = new Color(1f, 0.60f, 0.20f), VisibleRadius = 900f,
            }, rear);

            // Rolling warm-grey launch smoke cloud at rear & muzzle
            F.Burst(world, new F.Spec
            {
                Amount = 34, LifeMin = 5.0f, LifeMax = 11.0f, EmitBox = new Vector3(1.4f, 0.5f, 1.4f),
                Direction = -axis, Spread = 65f, SpeedMin = 3f, SpeedMax = 11f, Tau = 0.65f,
                Wind = F.WindVelocity(0.8f), SizeStart = 1.4f, SizeEnd = 8.2f, Opacity = 0.80f,
                ColorStart = new Color(0.88f, 0.86f, 0.82f), ColorEnd = new Color(0.75f, 0.76f, 0.78f), VisibleRadius = 1200f,
            }, rear - axis * 0.8f);

            // Flash light at muzzle
            var fl = new F.FlashLight
            {
                LightColor = new Color(1f, 0.76f, 0.38f), OmniRange = 45f, Peak = 14f, Hold = 0.14f, Decay = 0.35f,
                Life = 0.6f, ShadowEnabled = false,
            };
            world.AddChild(fl);
            fl.GlobalPosition = mouth + axis * 0.6f;
        }

        // 4. Spawn real existing NSM Missile sliding out of the canister tube!
        Transform3D tubeXf = new(Basis.LookingAt(axis, Vector3.Up), rear);
        var m = Missile.Create(tubeXf);
        m.Name = $"NSM_{Name}_{cell.Index}";
        m.TubeFrame = cell.Mouth;
        m.TubeLength = NsmLauncher.CanisterLength;
        m.OverlandTransit = true; // Climb/terrain-follow over island ridges, then descend to sea-skim over water!
        m.ApplySettings(WeaponSettings);
        m.TerminalProfile = profile;
        m.LaunchSide = Side;

        if (launchMode == MissileLaunchMode.Bol)
            m.CueBol(bolDir ?? axis, bolEnable, bolDestruct, null);
        else if (track != null)
            m.CueFromTrack(track, null, MissileGuidanceMode.FireAndForget, WeaponSettings);

        if (waypoints != null && waypoints.Count > 0)
            m.Waypoints.AddRange(waypoints);
        if (seekerOnOverride.HasValue)
            m.SeekerOnDistance = seekerOnOverride.Value;

        var wh = WeaponSettings?.Warhead;
        m.Impact = (ms, at, d, hit) => Explosion.At(world, at, d, hit ? (ms.StruckShip ?? ms.LockedShip) : null, warhead: wh, onLand: ms.HitLand);

        world?.AddChild(m);
        if (cell.Round != null && IsInstanceValid(cell.Round))
            cell.Round.Visible = false;
    }

    // ========================================================================= ISLAND ROAD A* PATHFINDING
    private static List<Vector3> PlanRoadPath(Vector3 startWorld, Vector3 endWorld)
    {
        var roads = TerrainWorld.Current?.Roads?.List;
        if (roads == null || roads.Count == 0) return null;

        // Build lightweight road-point graph (subsampled every 3rd point = 12 m spacing for instant A*)
        var nodes = new List<Vector3>();
        var adj = new List<List<int>>();

        void AddEdge(int a, int b)
        {
            if (a == b) return;
            if (!adj[a].Contains(b)) adj[a].Add(b);
            if (!adj[b].Contains(a)) adj[b].Add(a);
        }

        foreach (var r in roads)
        {
            if (r.Points == null || r.Points.Count < 2) continue;
            int prev = -1;
            for (int i = 0; i < r.Points.Count; i++)
            {
                if (i != 0 && i != r.Points.Count - 1 && i % 3 != 0) continue;
                int idx = nodes.Count;
                nodes.Add(r.Points[i]);
                adj.Add(new List<int>(4));
                if (prev >= 0) AddEdge(prev, idx);
                prev = idx;
            }
        }
        if (nodes.Count < 2) return null;

        // Link road junctions (nodes from different roads within 18 m of each other)
        const float juncSq = 18f * 18f;
        for (int i = 0; i < nodes.Count; i++)
        {
            Vector3 pi = nodes[i];
            for (int j = i + 1; j < nodes.Count; j++)
            {
                Vector3 d = nodes[j] - pi;
                if (d.X * d.X + d.Z * d.Z <= juncSq)
                    AddEdge(i, j);
            }
        }

        int startIdx = NearestNode(nodes, startWorld);
        int goalIdx = NearestNode(nodes, endWorld);
        if (startIdx < 0 || goalIdx < 0 || startIdx == goalIdx) return null;

        // A* search
        var gScore = new float[nodes.Count];
        var cameFrom = new int[nodes.Count];
        var closed = new bool[nodes.Count];
        Array.Fill(gScore, float.PositiveInfinity);
        Array.Fill(cameFrom, -1);
        gScore[startIdx] = 0f;

        var open = new PriorityQueue<int, float>();
        open.Enqueue(startIdx, nodes[startIdx].DistanceTo(nodes[goalIdx]));

        while (open.Count > 0)
        {
            int cur = open.Dequeue();
            if (cur == goalIdx) break;
            if (closed[cur]) continue;
            closed[cur] = true;

            foreach (int nb in adj[cur])
            {
                if (closed[nb]) continue;
                float ng = gScore[cur] + nodes[cur].DistanceTo(nodes[nb]);
                if (ng < gScore[nb])
                {
                    gScore[nb] = ng;
                    cameFrom[nb] = cur;
                    open.Enqueue(nb, ng + nodes[nb].DistanceTo(nodes[goalIdx]));
                }
            }
        }

        if (cameFrom[goalIdx] < 0) return null;
        var path = new List<Vector3>();
        for (int cur = goalIdx; cur >= 0; cur = cameFrom[cur])
            path.Add(nodes[cur]);
        path.Reverse();
        return path;
    }

    private static int NearestNode(List<Vector3> nodes, Vector3 pt)
    {
        int best = -1;
        float bestSq = float.PositiveInfinity;
        for (int i = 0; i < nodes.Count; i++)
        {
            float dx = nodes[i].X - pt.X, dz = nodes[i].Z - pt.Z;
            float d2 = dx * dx + dz * dz;
            if (d2 < bestSq) { bestSq = d2; best = i; }
        }
        return best;
    }
}
