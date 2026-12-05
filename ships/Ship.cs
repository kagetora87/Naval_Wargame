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

    public override void _EnterTree() { if (!All.Contains(this)) All.Add(this); }
    public override void _ExitTree() => All.Remove(this);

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
    /// <summary>Hull class file for the damage rules (res://ships/hulls/&lt;class&gt;/&lt;class&gt;_hull.tres); empty = visual damage only.</summary>
    [Export] public string HullClassPath = "";
    /// <summary>Damage state under the damage rules (null without a hull class).</summary>
    public Hulls.ShipDamage Damage { get; private set; }
    /// <summary>Set by the damage rules: how far the ship has settled from flooding or sinking (m), its trim from
    /// flooding (deg, positive = bow up), the share of ordered speed it can make, and whether it has gone under.</summary>
    public float DamageSettle, DamageTrimDeg;
    public float SpeedFactor = 1f;
    public bool Sunk;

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
    /// <summary>Side the ship fights for. The player's side is <see cref="Vision.VisionRules.PlayerSide"/> (0 by default).</summary>
    [Export] public int Side;
    /// <summary>Vision file (res://ships/vision/classes/&lt;class&gt;_vision.tres): what the ship sees and how easily it is
    /// seen (fog of war). Empty = always drawn, and it gives its side no vision.</summary>
    [Export] public string VisionPath = "";
    /// <summary>Radar file (res://sensors/radar/classes/&lt;class&gt;_radar.tres): the class's radars and its echo (radar
    /// track files). Empty = no radar and invisible to radar.</summary>
    [Export] public string RadarPath = "";
    /// <summary>Link 16 override: null = use Link16Rules.DefaultShipsEquipped.</summary>
    public bool? Link16Equipped;
    /// <summary>Whether Link 16 is currently switched on for this ship (can still be knocked out by battle damage).</summary>
    public bool Link16Enabled = true;
    /// <summary>Set by the fog of war: how much of the ship is drawn (0 hidden to 1). Its wake follows.</summary>
    public float Shown = 1f;
    /// <summary>Heading now (deg, 0 = north, clockwise).</summary>
    public float CurrentHeadingDeg => Mathf.Wrap(-Mathf.RadToDeg(Rotation.Y), 0f, 360f);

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

    // ---- RTS Move (queued waypoints) & Combat Patrol Box orders ----
    public readonly List<Vector3> MoveWaypoints = new();
    public Vector3? MoveTarget => MoveWaypoints.Count > 0 ? MoveWaypoints[0] : null;
    public Rect2? PatrolBox { get; private set; }
    public Vector3[] PatrolCorners { get; private set; }
    public int PatrolIndex { get; private set; }

    public string MissionStatus =>
        PatrolBox.HasValue ? "PATROL BOX"
        : MoveWaypoints.Count > 1 ? $"TRANSITING ({MoveWaypoints.Count} WPs)"
        : MoveWaypoints.Count == 1 ? "TRANSITING"
        : Speed > 0.5f ? "CRUISING"
        : "ALL STOP";

    /// <summary>RTS Move Order: replace movement queue and steer smoothly to <paramref name="seaPos"/>.</summary>
    public void OrderMoveTo(Vector3 seaPos)
    {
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
        PatrolBox = null;
        PatrolCorners = null;
        MoveWaypoints.Add(seaPos with { Y = 0f });
        if (float.IsNaN(TargetSpeed) || TargetSpeed < 4f)
            TargetSpeed = Mathf.Max(Speed, Orders.RtsOrderRules.Load().TransitSpeed);
    }

    /// <summary>RTS Combat Patrol Box: transit to the box spanned by two sea corners and patrol its perimeter.</summary>
    public void OrderPatrolBox(Vector3 cornerA, Vector3 cornerB)
    {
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
        MoveWaypoints.Clear();
        PatrolBox = null;
        PatrolCorners = null;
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

    private const float TrailSpacing = 6f;
    private const float TrailLifetime = 100f;

    private Vector3 _lastDrop = Vector3.Inf;
    private float _heave, _pitch, _roll;
    private Node3D _visual;

    public override void _Ready()
    {
        _visual = new Node3D();
        AddChild(_visual);
        if (ModelPath != "" && GD.Load<PackedScene>(ModelPath) is PackedScene ps)
        {
            var model = ps.Instantiate<Node3D>();
            _visual.AddChild(model);
            Rig = new ModelRig { Model = model, Ship = this, MountsDir = ResolveMountsDir() };
            AddChild(Rig);
        }
        else
            BuildVisual();
        Rotation = new Vector3(0f, -Mathf.DegToRad(HeadingDeg), 0f);
        if (Mobility.MobilitySettings.Load(MobilityPath) is { } mob)
            Handling = new Mobility.ShipHandling(mob) { HeadingDeg = HeadingDeg, Speed = Speed };
        Spray = new ShipSpray { Ship = this };
        AddChild(Spray);
        if (Vision.VisionSettings.Load(VisionPath) is { } vis)
            AddChild(new Vision.ShipVision { Ship = this, Settings = vis, Name = "Vision" });
        if (Sensors.Radar.RadarFit.Load(RadarPath) is { } radarFit)
        {
            if (radarFit.EchoSettings is { } echo) Sensors.Radar.RadarEcho.Attach(this, echo, this);
            if (System.Linq.Enumerable.Any(radarFit.Mounts()))
                AddChild(new Sensors.Radar.ShipRadar { Ship = this, Fit = radarFit, Name = "Radar" });
        }
        if (Hulls.HullClassSettings.Load(HullClassPath) is { } hull)
        {
            Damage = new Hulls.ShipDamage { Ship = this, Hull = hull, Name = "Damage" };
            AddChild(Damage);
        }
    }

    public Vector3 Forward => -GlobalTransform.Basis.Z;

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
        if (float.IsNaN(TargetSpeed)) TargetSpeed = Speed;
        StepOrders(dt);
        if (Handling != null)
        {
            // Speed and heading may also be set from outside (test scenes, island steering): pick them up, then step the rules.
            Handling.Speed = Speed;
            Handling.HeadingDeg = CurrentHeadingDeg;
            Handling.OrderedSpeed = TargetSpeed;
            Handling.Step(dt, Conditions.SeaState, SpeedFactor);
            Speed = Handling.Speed;
            Rotation = new Vector3(0f, -Mathf.DegToRad(Handling.HeadingDeg), 0f);
        }
        else
            Speed = Mathf.MoveToward(Speed, TargetSpeed * Mathf.Clamp(SpeedFactor, 0f, 1f), Acceleration * dt);
        Odometer += Speed * dt;
        Steer(dt);
        Vector3 pos = GlobalPosition + Forward * Speed * dt;
        GlobalPosition = new Vector3(pos.X, 0f, pos.Z);
        UpdateTrail();
        UpdateBuoyancy(dt);
    }

    private void StepOrders(float dt)
    {
        if (Sunk) return;
        if (PatrolCorners == null && MoveWaypoints.Count == 0) return;
        var rules = Orders.RtsOrderRules.Load();
        Vector3 flat = GlobalPosition with { Y = 0f };
        Vector3? dest = null;
        if (PatrolCorners != null && PatrolCorners.Length > 0)
        {
            if (flat.DistanceTo(PatrolCorners[PatrolIndex]) < rules.PatrolCornerRadius)
                PatrolIndex = (PatrolIndex + 1) % PatrolCorners.Length;
            dest = PatrolCorners[PatrolIndex];
        }
        else if (MoveWaypoints.Count > 0)
        {
            Vector3 mt = MoveWaypoints[0];
            if (flat.DistanceTo(mt) < rules.ArrivalRadius)
            {
                MoveWaypoints.RemoveAt(0);
                if (MoveWaypoints.Count == 0)
                {
                    if (rules.StopOnArrival) TargetSpeed = 0f;
                    return;
                }
                mt = MoveWaypoints[0];
            }
            dest = mt;
        }
        if (dest is not Vector3 d) return;
        Vector3 to = d - flat;
        if (to.LengthSquared() < 1f) return;
        float desired = Mathf.PosMod(Mathf.RadToDeg(Mathf.Atan2(to.X, -to.Z)), 360f);
        if (Handling != null)
            OrderHeading(desired);
        else
        {
            float err = Mathf.PosMod(desired - CurrentHeadingDeg + 180f, 360f) - 180f;
            float turn = rules.FallbackTurnRate * dt;
            float step = Mathf.Clamp(err, -turn, turn);
            Rotation = new Vector3(0f, -Mathf.DegToRad(CurrentHeadingDeg + step), 0f);
        }
    }

    private void Steer(float dt)
    {
        if (Islands == null) return;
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

    private void UpdateBuoyancy(float dt)
    {
        if (Ocean == null)
        {
            _visual.Position = new Vector3(0f, -DamageSettle, 0f);
            _visual.Rotation = new Vector3(Mathf.DegToRad(DamageTrimDeg), 0f, 0f);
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
        _visual.Position = new Vector3(0f, _heave - DamageSettle, 0f);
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
        _visual.Rotation = new Vector3(_pitch + Mathf.DegToRad(DamageTrimDeg), 0f, _roll);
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
