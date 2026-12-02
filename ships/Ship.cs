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

    public TrailPoint(Vector3 p, Vector3 side, float t)
    {
        P = p;
        Side = side;
        T = t;
    }
}

/// <summary>
/// Placeholder warship for the ocean prototype: procedural hull, steady course, buoyancy from the
/// ocean readback, and a recorded trail for the wake system. Real hulls will come from Blender.
/// </summary>
public partial class Ship : Node3D
{
    [Export] public float Length = 150f;
    [Export] public float Beam = 20f;
    [Export] public float Draft = 7f;
    [Export] public float Speed = 11f;        // m/s (~21 kn)
    [Export] public float HeadingDeg;          // 0 = -Z (north), clockwise
    [Export] public Color HullColor = new(0.36f, 0.38f, 0.41f);

    public Ocean Ocean;
    public Islands Islands;
    /// <summary>Wake trail, newest first.</summary>
    public readonly List<TrailPoint> Trail = new();
    public float Time { get; private set; }

    private const float TrailSpacing = 6f;
    private const float TrailLifetime = 100f;

    private Vector3 _lastDrop = Vector3.Inf;
    private float _heave, _pitch, _roll;
    private Node3D _visual;

    public override void _Ready()
    {
        _visual = new Node3D();
        AddChild(_visual);
        BuildVisual();
        Rotation = new Vector3(0f, -Mathf.DegToRad(HeadingDeg), 0f);
    }

    public Vector3 Forward => -GlobalTransform.Basis.Z;

    /// <summary>Fills the trail as if the ship had already been steaming for this long.</summary>
    public void Prewarm(float seconds)
    {
        Vector3 fwd = Forward;
        Vector3 side = fwd.Cross(Vector3.Up).Normalized();
        for (float t = -seconds; t < 0f; t += TrailSpacing / Speed)
        {
            Vector3 p = GlobalPosition + fwd * (t * Speed) - fwd * Length * 0.45f;
            Trail.Insert(0, new TrailPoint(new Vector3(p.X, 0f, p.Z), side, t));
        }
        _lastDrop = Trail[0].P;
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        Time += dt;
        Steer(dt);
        Vector3 pos = GlobalPosition + Forward * Speed * dt;
        GlobalPosition = new Vector3(pos.X, 0f, pos.Z);
        UpdateTrail();
        UpdateBuoyancy(dt);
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
            Trail.Insert(0, new TrailPoint(stern, Forward.Cross(Vector3.Up).Normalized(), Time));
            _lastDrop = stern;
        }
        while (Trail.Count > 2 && Time - Trail[^1].T > TrailLifetime)
            Trail.RemoveAt(Trail.Count - 1);
    }

    private void UpdateBuoyancy(float dt)
    {
        if (Ocean == null) return;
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
        _visual.Position = new Vector3(0f, _heave, 0f);
        _visual.Rotation = new Vector3(_pitch, 0f, _roll);
    }

    // --- placeholder geometry -----------------------------------------------------------------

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
