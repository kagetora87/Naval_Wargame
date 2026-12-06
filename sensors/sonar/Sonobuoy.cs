using System;
using System.Collections.Generic;
using Godot;
using NavalWargame.Aircraft;
using NavalWargame.Sensors.Emcon;
using NavalWargame.Sensors.Esm;
using NavalWargame.Sensors.Link;
using NavalWargame.Sensors.Radar;
using NavalWargame.World;
using F = NavalWargame.Weapons.Fx.Fx;

namespace NavalWargame.Sensors.Sonar;

/// <summary>Standard air-dropped sonobuoy field patterns for MH-60R and P-8A.</summary>
public enum SonobuoyPattern
{
    Single,
    BarrierLine,
    Box4,
}

/// <summary>Physical deployment lifecycle of an air-dropped sonobuoy.</summary>
public enum SonobuoyPhase
{
    Launching,
    Parachuting,
    Deploying,
    Active,
}

/// <summary>
/// Air-deployed floating sonobuoy (`DIFAR` passive directional or `DICASS` active pinging) with selectable
/// hydrophone depth (above/below thermocline), finite battery lifetime, rigged ejection -> parachute descent ->
/// splashdown -> float/antenna/transducer deployment animation, and VHF relay to any friendly
/// airborne <see cref="Helicopter"/> or <see cref="Aircraft.Aircraft"/> with Link 16 up.
/// </summary>
public partial class Sonobuoy : Node3D
{
    public static readonly List<Sonobuoy> All = new();

    public int Side;
    public string SettingsPath = SonobuoySettings.DifarPath;
    public bool DeepSetting;
    public SonobuoyPhase Phase { get; private set; } = SonobuoyPhase.Active;
    public float HydrophoneDepthM { get; private set; }
    public float AgeSeconds { get; private set; }
    public float RemainingSeconds => Mathf.Max(Settings.LifeSeconds - AgeSeconds, 0f);
    public float BatteryFraction => Mathf.Clamp(RemainingSeconds / Mathf.Max(Settings.LifeSeconds, 1f), 0f, 1f);
    public bool Expired { get; private set; }
    public bool IsActive => !Expired && IsInsideTree() && Phase == SonobuoyPhase.Active;
    public bool IsPinging => IsActive && Settings.Type == SonobuoyType.Dicass && HasVhfRelay;

    /// <summary>Nearest friendly airborne Helicopter or Aircraft currently relaying this buoy over VHF (null if out of range).</summary>
    public Node3D ActiveRelayNode { get; private set; }
    public bool HasVhfRelay => ActiveRelayNode != null && GodotObject.IsInstanceValid(ActiveRelayNode);
    public int Scans { get; private set; }
    public int LastContacts { get; private set; }

    // Air-drop physics state
    public bool AirDropped;
    public Vector3 InitialVelocity;
    /// <summary>Optional target sea-surface drop point (ballistic release lead pulls parachute drift onto this spot).</summary>
    public Vector3? TargetSeaPos;
    private Vector3 _vel;
    private float _phaseTimer;
    private float _bobPhase;

    // Rigged visual nodes from sonobuoy_difar.gltf / sonobuoy_dicass.gltf
    private Node3D _canisterAsm, _parachuteAsm, _surfaceFloat, _antennaBase, _subsurfaceUnit, _cable, _farLod;
    private readonly Node3D[] _vanes = new Node3D[4];

    private SonobuoySettings _settings;
    private string _loadedPath;
    private SonarSettings _sonarAdapter;
    private float _scanTimer;
    private readonly RandomNumberGenerator _rng = new();

    public SonobuoySettings Settings
    {
        get
        {
            if (SettingsPath != _loadedPath || _settings == null)
            {
                _loadedPath = SettingsPath;
                _settings = SonobuoySettings.Load(SettingsPath);
                _sonarAdapter = _settings.ToSonarSettings();
            }
            return _settings;
        }
    }

    public override void _EnterTree()
    {
        if (!All.Contains(this)) All.Add(this);
    }

    public override void _ExitTree()
    {
        All.Remove(this);
    }

    public override void _Ready()
    {
        _rng.Randomize();
        var s = Settings;
        HydrophoneDepthM = DeepSetting ? s.DeepDepthM : s.ShallowDepthM;
        _scanTimer = _rng.RandfRange(0.2f, Math.Min(s.ScanPeriod, 1.0f));
        _bobPhase = _rng.RandfRange(0f, Mathf.Tau);

        if (AirDropped && GlobalPosition.Y > 2f)
        {
            Phase = SonobuoyPhase.Launching;
            _vel = InitialVelocity;
            _phaseTimer = 0f;
        }
        else
        {
            Phase = SonobuoyPhase.Active;
            GlobalPosition = GlobalPosition with { Y = 0f };
        }

        if (DisplayServer.GetName() != "headless" && !string.IsNullOrEmpty(s.ModelPath)
            && ResourceLoader.Exists(s.ModelPath) && GD.Load<PackedScene>(s.ModelPath) is PackedScene ps)
        {
            var visual = ps.Instantiate<Node3D>();
            AddChild(visual);
            BindRigNodes(visual);
            ApplyPhaseVisuals(Phase == SonobuoyPhase.Active ? 1f : 0f);
        }

        ActiveRelayNode = FindVhfRelay();
    }

    private void BindRigNodes(Node3D root)
    {
        _canisterAsm = root.FindChild("Canister_Assembly", true, false) as Node3D;
        _parachuteAsm = root.FindChild("Parachute_Assembly", true, false) as Node3D;
        _surfaceFloat = root.FindChild("Surface_Float_Unit", true, false) as Node3D;
        _antennaBase = root.FindChild("Antenna_Base", true, false) as Node3D;
        _subsurfaceUnit = root.FindChild("Subsurface_Transducer_Unit", true, false) as Node3D;
        _cable = root.FindChild("Suspension_Cable", true, false) as Node3D;
        _farLod = root.FindChild("Sonobuoy_Far", true, false) as Node3D;
        for (int i = 0; i < 4; i++)
            _vanes[i] = root.FindChild($"Vane_{i + 1}", true, false) as Node3D;
    }

    private void ApplyPhaseVisuals(float deployT)
    {
        bool airborne = Phase is SonobuoyPhase.Launching or SonobuoyPhase.Parachuting;
        if (_canisterAsm != null) _canisterAsm.Visible = airborne;
        if (_parachuteAsm != null)
        {
            _parachuteAsm.Visible = Phase == SonobuoyPhase.Parachuting;
            if (Phase == SonobuoyPhase.Parachuting)
            {
                float inflate = Mathf.Clamp(_phaseTimer / 0.55f, 0.12f, 1f);
                _parachuteAsm.Scale = new Vector3(inflate, inflate, inflate);
            }
        }
        if (_surfaceFloat != null) _surfaceFloat.Visible = !airborne;
        if (_subsurfaceUnit != null) _subsurfaceUnit.Visible = !airborne;
        if (_cable != null) _cable.Visible = !airborne;
        if (_farLod != null) _farLod.Visible = !airborne;

        if (!airborne)
        {
            float t = Mathf.Clamp(deployT, 0f, 1f);
            // Erect antenna from 90 deg stowed to 0 deg vertical
            if (_antennaBase != null)
                _antennaBase.Rotation = new Vector3(Mathf.DegToRad(Mathf.Lerp(90f, 0f, t)), 0f, 0f);
            // Fold out 4 stabilization vanes
            float vaneRad = Mathf.DegToRad(Mathf.Lerp(0f, 90f, t));
            for (int i = 0; i < 4; i++)
                if (_vanes[i] != null) _vanes[i].Rotation = new Vector3(vaneRad, _vanes[i].Rotation.Y, 0f);
            // Lower subsurface transducer & stretch suspension tether
            float visDepth = Mathf.Lerp(0.82f, Mathf.Min(HydrophoneDepthM, 30f), t);
            if (_subsurfaceUnit != null) _subsurfaceUnit.Position = new Vector3(0f, -visDepth, 0f);
            if (_cable != null)
            {
                float cableTop = -0.22f;
                float cableLen = Mathf.Max(visDepth - 0.22f, 0.1f);
                _cable.Position = new Vector3(0f, cableTop - cableLen * 0.5f, 0f);
                _cable.Scale = new Vector3(1f, cableLen, 1f);
            }
        }
    }

    public override void _Process(double delta)
    {
        BearingTrackFiles.Tick(delta);
        TrackFiles.Tick(delta);
        if (Expired) return;

        float dt = (float)delta;
        if (dt <= 0f) return;

        // Handle air-drop descent & deployment phases before starting battery/acoustic scanning
        if (Phase != SonobuoyPhase.Active)
        {
            StepDeployment(dt);
            return;
        }

        // Gentle floating wave bob & antenna sway when active in non-headless mode
        if (_surfaceFloat != null)
        {
            _bobPhase += dt * 2.1f;
            _surfaceFloat.Position = new Vector3(0f, Mathf.Sin(_bobPhase) * 0.10f, 0f);
            if (_antennaBase != null)
                _antennaBase.Rotation = new Vector3(Mathf.Sin(_bobPhase * 0.85f) * 0.12f, 0f, Mathf.Cos(_bobPhase * 0.65f) * 0.10f);
        }

        var s = Settings;
        AgeSeconds += dt;
        if (AgeSeconds >= s.LifeSeconds)
        {
            Expired = true;
            ActiveRelayNode = null;
            QueueFree();
            return;
        }

        ActiveRelayNode = FindVhfRelay();
        if (!HasVhfRelay)
        {
            LastContacts = 0;
            return;
        }

        _scanTimer -= dt;
        if (_scanTimer > 0f) return;

        _scanTimer = Mathf.Max(s.ScanPeriod, 0.5f);
        Scans++;
        ScanOnce();
    }

    private void StepDeployment(float dt)
    {
        _phaseTimer += dt;
        if (Phase == SonobuoyPhase.Launching)
        {
            // Ballistic ejection away from aircraft before chute pops at 0.75 s
            _vel.Y -= 9.81f * dt;
            GlobalPosition += _vel * dt;
            Rotation = new Vector3(Mathf.Lerp(0.35f, 0.1f, Mathf.Clamp(_phaseTimer / 0.75f, 0f, 1f)), Rotation.Y, Mathf.Sin(_phaseTimer * 6f) * 0.2f);
            if (_phaseTimer >= 0.75f || GlobalPosition.Y <= 12f)
            {
                Phase = SonobuoyPhase.Parachuting;
                _phaseTimer = 0f;
            }
            ApplyPhaseVisuals(0f);
            if (GlobalPosition.Y <= 0f) BeginWaterDeploy();
            return;
        }

        if (Phase == SonobuoyPhase.Parachuting)
        {
            // Cruciform canopy stabilizes descent (~11.5 m/s terminal velocity) & steers horizontal drift cleanly onto TargetSeaPos
            float drag = Mathf.Exp(-2.4f * dt);
            _vel.X *= drag;
            _vel.Z *= drag;
            _vel.Y = Mathf.MoveToward(_vel.Y, -11.5f, 18f * dt);
            GlobalPosition += _vel * dt;
            if (TargetSeaPos.HasValue && GlobalPosition.Y > 0.5f)
            {
                float timeLeft = Mathf.Max(GlobalPosition.Y / Mathf.Max(-_vel.Y, 6f), 0.25f);
                Vector3 err = (TargetSeaPos.Value - GlobalPosition) with { Y = 0f };
                GlobalPosition += err * Mathf.Clamp(dt / timeLeft * 1.4f, 0f, 1f);
            }
            Rotation = new Vector3(Mathf.Sin(_phaseTimer * 2.2f) * 0.14f, Rotation.Y, Mathf.Cos(_phaseTimer * 1.9f) * 0.12f);
            ApplyPhaseVisuals(0f);
            if (GlobalPosition.Y <= 0f) BeginWaterDeploy();
            return;
        }

        if (Phase == SonobuoyPhase.Deploying)
        {
            float t = Mathf.Clamp(_phaseTimer / 2.0f, 0f, 1f);
            ApplyPhaseVisuals(t);
            if (t >= 1f)
            {
                Phase = SonobuoyPhase.Active;
                ActiveRelayNode = FindVhfRelay();
            }
        }
    }

    private void BeginWaterDeploy()
    {
        if (TargetSeaPos.HasValue)
            GlobalPosition = new Vector3(TargetSeaPos.Value.X, 0f, TargetSeaPos.Value.Z);
        else
            GlobalPosition = GlobalPosition with { Y = 0f };
        Rotation = Vector3.Zero;
        _vel = Vector3.Zero;
        Phase = SonobuoyPhase.Deploying;
        _phaseTimer = 0f;
        ApplyPhaseVisuals(0f);

        if (DisplayServer.GetName() != "headless" && GetParent() is Node w)
        {
            F.Burst(w, new F.Spec
            {
                Amount = 14, LifeMin = 0.5f, LifeMax = 1.2f, EmitBox = new Vector3(0.4f, 0.1f, 0.4f),
                Direction = Vector3.Up, Spread = 38f, SpeedMin = 3f, SpeedMax = 8f,
                Tau = 0.4f, SizeStart = 0.6f, SizeEnd = 2.4f, Opacity = 0.85f,
                ColorStart = new Color(0.92f, 0.96f, 1.0f), ColorEnd = new Color(0.75f, 0.86f, 0.92f),
            }, GlobalPosition + Vector3.Up * 0.3f);
        }
    }

    /// <summary>
    /// Finds the nearest friendly airborne <see cref="Helicopter"/> or <see cref="Aircraft.Aircraft"/>
    /// with Link 16 up within <see cref="SonobuoySettings.VhfRelayRangeKm"/>.
    /// </summary>
    public Node3D FindVhfRelay()
    {
        if (!IsActive) return null;
        float maxDistSq = Settings.VhfRelayRangeKm * 1000f;
        maxDistSq *= maxDistSq;
        Vector3 p = GlobalPosition;

        Node3D best = null;
        float bestD2 = maxDistSq;

        var helos = Helicopter.All;
        for (int i = 0; i < helos.Count; i++)
        {
            var h = helos[i];
            if (h == null || !GodotObject.IsInstanceValid(h) || h.Side != Side || !h.IsAirborne || h.Crashed) continue;
            if (!Link16.IsUp(h)) continue;
            float dx = h.GlobalPosition.X - p.X;
            float dz = h.GlobalPosition.Z - p.Z;
            float d2 = dx * dx + dz * dz;
            if (d2 <= bestD2) { bestD2 = d2; best = h; }
        }

        var aircraft = Aircraft.Aircraft.All;
        for (int i = 0; i < aircraft.Count; i++)
        {
            var ac = aircraft[i];
            if (ac == null || !GodotObject.IsInstanceValid(ac) || ac.Side != Side) continue;
            if (!Link16.IsUp(ac)) continue;
            float dx = ac.GlobalPosition.X - p.X;
            float dz = ac.GlobalPosition.Z - p.Z;
            float d2 = dx * dx + dz * dz;
            if (d2 <= bestD2) { bestD2 = d2; best = ac; }
        }

        return best;
    }

    /// <summary>Runs one acoustic detection cycle against <see cref="SonarEcho.All"/>.</summary>
    public void ScanOnce()
    {
        if (!IsActive) return;
        ActiveRelayNode = FindVhfRelay();
        if (!HasVhfRelay)
        {
            LastContacts = 0;
            return;
        }

        var s = Settings;
        _sonarAdapter ??= s.ToSonarSettings();
        var rules = SonarRules.Load();
        bool activeMode = s.Type == SonobuoyType.Dicass;
        Vector3 ownPos = GlobalPosition;
        int seaState = Conditions.SeaState;
        float baseAmb = rules.AmbientNoiseDb + seaState * rules.SeaStateNoiseDbPerStep;
        float shippingDb = SonarModel.ShippingNoisePenaltyDb(ownPos, null, baseAmb, rules);
        float waterDepthM = SonarModel.WaterDepthAt(ownPos);
        int hits = 0;

        foreach (var echo in SonarEcho.All)
        {
            if (echo == null || !GodotObject.IsInstanceValid(echo) || echo.Body == null || !IsInstanceValid(echo.Body)) continue;
            if (echo.Body.Sunk || echo.Body.Side == Side) continue;

            var res = SonarModel.Evaluate(
                ownPos, HydrophoneDepthM, Vector3.Forward, 0f, activeMode, _sonarAdapter,
                echo.Body.GlobalPosition, echo.DepthMeters, echo.Body.Forward,
                echo.RadiatedNoiseDb(rules), echo.BaseTargetStrengthDb, echo.ActivePinging,
                rules, towedArrayStability01: 1f, seaStateOverride: seaState, shippingNoiseDb: shippingDb, waterDepthM: waterDepthM);

            if (!res.Detected) continue;
            hits++;

            if (s.Type == SonobuoyType.Difar)
            {
                float brgErr = Mathf.Max(res.BearingErrorDeg, s.BearingErrorFloorDeg);
                float trueBrg = EmconRules.BearingDeg(ownPos, echo.Body.GlobalPosition);
                float noisyBrg = Mathf.PosMod(trueBrg + _rng.Randfn(0f, brgErr), 360f);
                var cut = new LobCut(this, ownPos, noisyBrg, brgErr, BearingTrackFiles.Now, LobSource.Sonobuoy);
                BearingTrackFiles.ReportCut(Side, echo.Body, in cut, res.SignalExcessDb, "", EmitterBand.SearchRadar, s.ShortName);
            }
            else
            {
                var rEcho = RadarEcho.For(echo.Body);
                if (rEcho == null) continue;
                float posErr = Mathf.Clamp(res.RangeMeters * 0.02f, 20f, 250f);
                float ang = _rng.Randf() * Mathf.Tau;
                Vector3 reportedPos = echo.Body.GlobalPosition + new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)) * (posErr * 0.35f);
                var ret = new RadarReturn
                {
                    Db = Mathf.Clamp(res.SignalExcessDb + 8f, 4f, 40f),
                    Range = res.RangeMeters,
                    CrossSection = echo.IsSubmarine ? 180f : 600f,
                    Blocked = "",
                };
                TrackFiles.Report(Side, rEcho, ret, reportedPos, posErr, s.ShortName, null, ActiveRelayNode);
            }
        }
        LastContacts = hits;
    }

    /// <summary>Computes world sea-surface drop positions for a standard sonobuoy pattern.</summary>
    public static Vector3[] ComputePatternPositions(
        SonobuoyPattern pattern,
        Vector3 center,
        int count = 3,
        float spacingM = 2500f,
        float bearingDeg = 0f)
    {
        Vector3 c = center with { Y = 0f };
        float rad = Mathf.DegToRad(bearingDeg);
        Vector3 axis = new(Mathf.Sin(rad), 0f, -Mathf.Cos(rad));
        Vector3 perp = new(Mathf.Cos(rad), 0f, Mathf.Sin(rad));

        if (pattern == SonobuoyPattern.Single || (pattern == SonobuoyPattern.BarrierLine && count <= 1))
            return new[] { c };

        if (pattern == SonobuoyPattern.Box4)
        {
            float half = Mathf.Max(spacingM, 200f) * 0.5f;
            return new[]
            {
                c + axis * half + perp * half,
                c + axis * half - perp * half,
                c - axis * half - perp * half,
                c - axis * half + perp * half,
            };
        }

        int n = Math.Max(count, 2);
        float step = Mathf.Max(spacingM, 200f);
        float start = -0.5f * (n - 1) * step;
        var pts = new Vector3[n];
        for (int i = 0; i < n; i++)
            pts[i] = c + axis * (start + i * step);
        return pts;
    }

    /// <summary>
    /// Orders a set of sonobuoy drop points for the shortest, smoothest flight path starting from
    /// <paramref name="startPos"/> / <paramref name="startForward"/> (closest-approach entry, no criss-crossing).
    /// Uses exact branch-and-bound for up to 7 points and nearest-neighbor + 2-opt for larger sets.
    /// </summary>
    public static List<Vector3> OptimizeDropOrder(
        Vector3 startPos,
        Vector3 startForward,
        IReadOnlyList<Vector3> points,
        float turnPenaltyM = 250f)
    {
        var result = new List<Vector3>();
        if (points == null || points.Count == 0) return result;
        int n = points.Count;
        var flat = new Vector3[n];
        for (int i = 0; i < n; i++) flat[i] = points[i] with { Y = 0f };
        if (n == 1) { result.Add(flat[0]); return result; }

        Vector3 start = startPos with { Y = 0f };
        Vector3 fwd = startForward with { Y = 0f };
        fwd = fwd.LengthSquared() > 1e-4f ? fwd.Normalized() : Vector3.Zero;

        int[] bestOrder = new int[n];
        if (n <= 7)
        {
            float bestCost = float.MaxValue;
            int[] cur = new int[n];
            bool[] used = new bool[n];

            void Search(int depth, Vector3 prev, Vector3 prevDir, float costSoFar)
            {
                if (depth == n)
                {
                    if (costSoFar < bestCost)
                    {
                        bestCost = costSoFar;
                        Array.Copy(cur, bestOrder, n);
                    }
                    return;
                }
                for (int i = 0; i < n; i++)
                {
                    if (used[i]) continue;
                    Vector3 next = flat[i];
                    Vector3 seg = next - prev;
                    float dist = seg.Length();
                    float stepCost = dist;
                    Vector3 nextDir = prevDir;
                    if (dist > 1f)
                    {
                        nextDir = seg / dist;
                        if (prevDir.LengthSquared() > 0.5f)
                        {
                            float turn01 = (1f - Mathf.Clamp(prevDir.Dot(nextDir), -1f, 1f)) * 0.5f;
                            stepCost += turnPenaltyM * turn01;
                        }
                    }
                    float nc = costSoFar + stepCost;
                    if (nc >= bestCost) continue;
                    used[i] = true;
                    cur[depth] = i;
                    Search(depth + 1, next, nextDir, nc);
                    used[i] = false;
                }
            }

            Search(0, start, fwd, 0f);
        }
        else
        {
            // Nearest-neighbor seed + 2-opt refinement
            bool[] used = new bool[n];
            Vector3 prev = start, prevDir = fwd;
            for (int k = 0; k < n; k++)
            {
                int pick = -1;
                float bestC = float.MaxValue;
                for (int i = 0; i < n; i++)
                {
                    if (used[i]) continue;
                    Vector3 seg = flat[i] - prev;
                    float dist = seg.Length();
                    float c = dist;
                    if (dist > 1f && prevDir.LengthSquared() > 0.5f)
                        c += turnPenaltyM * (1f - Mathf.Clamp(prevDir.Dot(seg / dist), -1f, 1f)) * 0.5f;
                    if (c < bestC) { bestC = c; pick = i; }
                }
                used[pick] = true;
                bestOrder[k] = pick;
                Vector3 step = flat[pick] - prev;
                if (step.LengthSquared() > 1f) prevDir = step.Normalized();
                prev = flat[pick];
            }

            float PathCost(int[] ord)
            {
                float total = 0f;
                Vector3 p = start, d = fwd;
                for (int k = 0; k < n; k++)
                {
                    Vector3 seg = flat[ord[k]] - p;
                    float dist = seg.Length();
                    total += dist;
                    if (dist > 1f)
                    {
                        Vector3 nd = seg / dist;
                        if (d.LengthSquared() > 0.5f)
                            total += turnPenaltyM * (1f - Mathf.Clamp(d.Dot(nd), -1f, 1f)) * 0.5f;
                        d = nd;
                    }
                    p = flat[ord[k]];
                }
                return total;
            }

            float bestC2 = PathCost(bestOrder);
            bool improved = true;
            while (improved)
            {
                improved = false;
                for (int i = 0; i < n - 1; i++)
                {
                    for (int j = i + 1; j < n; j++)
                    {
                        Array.Reverse(bestOrder, i, j - i + 1);
                        float c = PathCost(bestOrder);
                        if (c + 1f < bestC2) { bestC2 = c; improved = true; }
                        else Array.Reverse(bestOrder, i, j - i + 1);
                    }
                }
            }
        }

        for (int i = 0; i < n; i++) result.Add(flat[bestOrder[i]]);
        return result;
    }

    /// <summary>Spawns one live sonobuoy directly on the sea surface (instant active, used by headless tests).</summary>
    public static Sonobuoy Spawn(Node parent, int side, Vector3 seaPos, SonobuoyType type, bool deep)
    {
        if (parent == null || !GodotObject.IsInstanceValid(parent)) return null;
        string path = type == SonobuoyType.Dicass ? SonobuoySettings.DicassPath : SonobuoySettings.DifarPath;
        var buoy = new Sonobuoy
        {
            Name = $"{(type == SonobuoyType.Dicass ? "DICASS" : "DIFAR")}_{side}_{All.Count + 1}",
            Side = side,
            SettingsPath = path,
            DeepSetting = deep,
            AirDropped = false,
            Position = seaPos with { Y = 0f },
        };
        parent.AddChild(buoy);
        buoy.GlobalPosition = seaPos with { Y = 0f };
        return buoy;
    }

    /// <summary>Launches one sonobuoy from an airborne aircraft/helicopter so it falls, deploys its chute, splashes down, and unfolds.</summary>
    public static Sonobuoy SpawnAirDropped(Node parent, int side, Vector3 dropFromPos, Vector3 initialVel, SonobuoyType type, bool deep, Vector3? targetSeaPos = null)
    {
        if (parent == null || !GodotObject.IsInstanceValid(parent)) return null;
        string path = type == SonobuoyType.Dicass ? SonobuoySettings.DicassPath : SonobuoySettings.DifarPath;
        var buoy = new Sonobuoy
        {
            Name = $"{(type == SonobuoyType.Dicass ? "DICASS" : "DIFAR")}_{side}_{All.Count + 1}",
            Side = side,
            SettingsPath = path,
            DeepSetting = deep,
            AirDropped = true,
            InitialVelocity = initialVel,
            TargetSeaPos = targetSeaPos,
            Position = dropFromPos,
        };
        parent.AddChild(buoy);
        buoy.GlobalPosition = dropFromPos;
        return buoy;
    }
}
