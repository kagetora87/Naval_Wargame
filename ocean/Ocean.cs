using Godot;

namespace NavalWargame.Water;

/// <summary>
/// Ocean surface node. Owns the FFT simulation, a camera-following LOD grid, and the material.
/// The grid is one connected mesh (no cracks) whose cell size grows exponentially from the centre,
/// snapped to world space so near vertices do not swim. Its base cell size doubles with camera height
/// so the same mesh covers close-up to strategic zoom.
/// </summary>
public partial class Ocean : Node3D
{
    [Export] public Camera3D Camera;
    [Export] public DirectionalLight3D Sun;
    [Export] public int HalfCells = 256;
    [Export] public float Growth = 0.022f;
    [Export] public float BaseCell = 0.5f;
    [Export] public float HorizonDistance = 120000f;

    public readonly OceanFft Fft = new();
    public readonly ShaderMaterial Material = new();

    public const string Group = "ocean";

    /// <summary>Boxes where the sea surface is not drawn (a ship's well deck open to the sea). Ship models carry
    /// them as WaterMask_* empties with glTF extras half_x / half_up / half_fwd (metres, local axes); ModelRig
    /// registers them here. Up to 8 (nearest the camera) are sent to the shader each frame.</summary>
    public static readonly System.Collections.Generic.HashSet<Node3D> DryVolumes = new();
    private readonly Vector4[] _dryRows = new Vector4[24];

    private readonly MeshInstance3D _meshInstance = new();
    private float _readbackTimer;

    public override void _Ready()
    {
        AddToGroup(Group);
        // Closing the window must also go through GameQuit (pending GPU readbacks would crash the exit).
        GetTree().AutoAcceptQuit = false;
        Material.Shader = GD.Load<Shader>("res://ocean/ocean_surface.gdshader");
        Material.RenderPriority = -1;
        _meshInstance.Mesh = BuildGrid();
        _meshInstance.MaterialOverride = Material;
        _meshInstance.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        _meshInstance.CustomAabb = new Aabb(new Vector3(-1e6f, -50, -1e6f), new Vector3(2e6f, 100, 2e6f));
        _meshInstance.TopLevel = true;
        AddChild(_meshInstance);

        Fft.Initialize();
        Material.SetShaderParameter("disp_tex", Fft.DisplacementTexture);
        Material.SetShaderParameter("deriv_tex", Fft.DerivativeTexture);
        Material.SetShaderParameter("tile_sizes", Fft.TileSizes);
        Material.SetShaderParameter("fft_size", (float)OceanFft.Size);
        Material.SetShaderParameter("foam_pattern", LoadOceanTexture("res://assets/ocean/foam_pattern.png") ?? MakeFoamTexture());
        Material.SetShaderParameter("wake_noise", LoadOceanTexture("res://assets/ocean/wake_noise.png") ?? MakeWakeNoise());
        Material.SetShaderParameter("detail_normal", MakeDetailNormal());
    }

    private static Texture2D LoadOceanTexture(string path) =>
        ResourceLoader.Exists(path) ? GD.Load<Texture2D>(path) : null;

    public override void _ExitTree() => Fft.FreeResources();

    public override void _Notification(int what)
    {
        if (what == NotificationWMCloseRequest) NavalWargame.World.GameQuit.Request(GetTree());
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        Fft.Update(dt);
        _readbackTimer -= dt;
        if (_readbackTimer <= 0f)
        {
            _readbackTimer = 0.1f;
            Fft.RequestReadback();
        }
        if (Camera != null) FollowCamera();
        UpdateDryVolumes();
        if (Sun != null)
        {
            Material.SetShaderParameter("sun_direction", Sun.GlobalTransform.Basis.Z.Normalized());
            Material.SetShaderParameter("sun_color", Sun.LightColor * Sun.LightEnergy);
        }
    }

    private void UpdateDryVolumes()
    {
        DryVolumes.RemoveWhere(n => !IsInstanceValid(n));
        Vector3 cam = Camera?.GlobalPosition ?? Vector3.Zero;
        int k = 0;
        foreach (var n in System.Linq.Enumerable.OrderBy(DryVolumes, n => n.IsInsideTree() ? n.GlobalPosition.DistanceSquaredTo(cam) : float.MaxValue))
        {
            if (k == 8 || !n.IsInsideTree() || !n.IsVisibleInTree()) break;
            Vector3 half = new((float)n.GetMeta("half_x", 1f), (float)n.GetMeta("half_up", 1f), (float)n.GetMeta("half_fwd", 1f));
            Transform3D g = n.GlobalTransform.Orthonormalized();
            Transform3D box = new(g.Basis * Basis.FromScale(half), g.Origin);
            Transform3D inv = box.AffineInverse();
            Vector3[] rows = { inv.Basis.Row0, inv.Basis.Row1, inv.Basis.Row2 };
            for (int r = 0; r < 3; r++)
                _dryRows[k * 3 + r] = new Vector4(rows[r].X, rows[r].Y, rows[r].Z, inv.Origin[r]);
            k++;
        }
        Material.SetShaderParameter("dry_count", k);
        if (k > 0) Material.SetShaderParameter("dry_rows", _dryRows);
    }

    private void FollowCamera()
    {
        Vector3 camPos = Camera.GlobalPosition;
        float height = Mathf.Max(Mathf.Abs(camPos.Y), 1f);
        int level = Mathf.Max(0, Mathf.FloorToInt(Mathf.Log(height / 70f) / Mathf.Log(2f)));
        float cell = BaseCell * Mathf.Pow(2f, level);
        float snap = cell * 2f;
        var center = new Vector3(Mathf.Snapped(camPos.X, snap), 0f, Mathf.Snapped(camPos.Z, snap));
        // Push the grid centre ahead of the camera so the dense area sits where the camera looks.
        Vector3 fwd = -Camera.GlobalTransform.Basis.Z;
        var flat = new Vector2(fwd.X, fwd.Z);
        if (flat.Length() > 0.01f && fwd.Y < -0.01f)
        {
            float lookDist = Mathf.Min(height / -fwd.Y, height * 4f);
            Vector2 ahead = flat.Normalized() * lookDist * 0.6f;
            center = new Vector3(Mathf.Snapped(camPos.X + ahead.X, snap), 0f, Mathf.Snapped(camPos.Z + ahead.Y, snap));
        }
        _meshInstance.GlobalTransform = new Transform3D(Basis.Identity.Scaled(new Vector3(cell, 1f, cell)), center);
    }

    /// <summary>Approximate water height for buoyancy (CPU readback, ~0.1 s latency).</summary>
    public float HeightAt(Vector2 worldXZ) => Fft.SampleHeight(worldXZ);
    /// <summary>Height of the visible (sideways-displaced) surface above a world point; for small hulls whose length
    /// is shorter than the choppy shift.</summary>
    public float SurfaceHeightAt(Vector2 worldXZ) => Fft.SampleSurfaceHeight(worldXZ);

    private float Coord(int i)
    {
        int a = Mathf.Abs(i);
        float v = (Mathf.Exp(Growth * a) - 1f) / Growth;
        if (a >= HalfCells) v = HorizonDistance / BaseCell;
        return Mathf.Sign(i) * v;
    }

    private float Spacing(int i) => Mathf.Exp(Growth * Mathf.Min(Mathf.Abs(i), HalfCells - 1));

    private ArrayMesh BuildGrid()
    {
        int n = HalfCells * 2 + 1;
        var coords = new float[n];
        var spacing = new float[n];
        for (int i = 0; i < n; i++)
        {
            coords[i] = Coord(i - HalfCells);
            spacing[i] = Spacing(i - HalfCells);
        }
        var verts = new Vector3[n * n];
        var uv2 = new Vector2[n * n];
        var normals = new Vector3[n * n];
        for (int z = 0; z < n; z++)
        for (int x = 0; x < n; x++)
        {
            verts[z * n + x] = new Vector3(coords[x], 0f, coords[z]);
            uv2[z * n + x] = new Vector2(spacing[x], spacing[z]);
            normals[z * n + x] = Vector3.Up;
        }
        var indices = new int[(n - 1) * (n - 1) * 6];
        int k = 0;
        for (int z = 0; z < n - 1; z++)
        for (int x = 0; x < n - 1; x++)
        {
            int a = z * n + x, b = a + 1, c = a + n, d = c + 1;
            // Alternate the diagonal by quadrant for symmetric triangulation.
            if ((x < HalfCells) == (z < HalfCells))
            {
                indices[k] = a; indices[k + 1] = b; indices[k + 2] = d;
                indices[k + 3] = a; indices[k + 4] = d; indices[k + 5] = c;
            }
            else
            {
                indices[k] = a; indices[k + 1] = b; indices[k + 2] = c;
                indices[k + 3] = b; indices[k + 4] = d; indices[k + 5] = c;
            }
            k += 6;
        }
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = verts;
        arrays[(int)Mesh.ArrayType.Normal] = normals;
        arrays[(int)Mesh.ArrayType.TexUV2] = uv2;
        arrays[(int)Mesh.ArrayType.Index] = indices;
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }

    private static NoiseTexture2D MakeFoamTexture()
    {
        var noise = new FastNoiseLite
        {
            NoiseType = FastNoiseLite.NoiseTypeEnum.Cellular,
            CellularDistanceFunction = FastNoiseLite.CellularDistanceFunctionEnum.Euclidean,
            CellularReturnType = FastNoiseLite.CellularReturnTypeEnum.Distance2Sub,
            Frequency = 0.035f,
            FractalType = FastNoiseLite.FractalTypeEnum.Fbm,
            FractalOctaves = 3,
            FractalGain = 0.45f,
            Seed = 11,
        };
        return new NoiseTexture2D { Width = 512, Height = 512, Seamless = true, GenerateMipmaps = true, Noise = noise };
    }

    /// <summary>Smooth blob noise (values centred on 0.5) for breaking wake foam into islands.</summary>
    private static NoiseTexture2D MakeWakeNoise()
    {
        var noise = new FastNoiseLite
        {
            NoiseType = FastNoiseLite.NoiseTypeEnum.SimplexSmooth,
            Frequency = 0.03f,
            FractalOctaves = 3,
            FractalGain = 0.5f,
            Seed = 29,
        };
        return new NoiseTexture2D { Width = 256, Height = 256, Seamless = true, GenerateMipmaps = true, Noise = noise };
    }

    private static NoiseTexture2D MakeDetailNormal()
    {
        var noise = new FastNoiseLite
        {
            NoiseType = FastNoiseLite.NoiseTypeEnum.SimplexSmooth,
            Frequency = 0.02f,
            FractalOctaves = 4,
            Seed = 3,
        };
        return new NoiseTexture2D
        {
            Width = 512, Height = 512, Seamless = true, AsNormalMap = true, BumpStrength = 4f,
            GenerateMipmaps = true, Noise = noise,
        };
    }
}
