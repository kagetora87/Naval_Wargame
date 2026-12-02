using Godot;

namespace NavalWargame.World;

/// <summary>
/// Procedural placeholder islands (rocky cliffs, some beaches, low mountains) for the ocean prototype.
/// Produces the heightmap and shore-distance field that the ocean shader uses for shoreline foam,
/// wave attenuation and water colour. The landmass milestone will replace the generator.
/// </summary>
public partial class Islands : Node3D
{
    [Export] public float WorldSize = 8000f;
    [Export] public int Resolution = 512;
    [Export] public int Seed = 21;

    public Image HeightImage;
    public Image ShoreImage;
    public ImageTexture HeightTexture;
    public ImageTexture ShoreTexture;
    public float[] Heights;

    // Island centres in normalised [0,1] map space: x, z, radius.
    private static readonly Vector3[] IslandSpecs =
    {
        new(0.64f, 0.30f, 0.085f),
        new(0.74f, 0.42f, 0.05f),
        new(0.30f, 0.24f, 0.06f),
        new(0.84f, 0.22f, 0.035f),
        new(0.40f, 0.72f, 0.07f),
        new(0.18f, 0.56f, 0.03f),
    };

    public Vector4 Rect => new(-WorldSize * 0.5f, -WorldSize * 0.5f, WorldSize, WorldSize);

    public void Generate()
    {
        int n = Resolution;
        var baseNoise = new FastNoiseLite { Seed = Seed, Frequency = 0.012f, FractalOctaves = 5 };
        var warp = new FastNoiseLite { Seed = Seed + 1, Frequency = 0.006f };
        var ridge = new FastNoiseLite
        {
            Seed = Seed + 2, Frequency = 0.01f, FractalType = FastNoiseLite.FractalTypeEnum.Ridged, FractalOctaves = 5,
        };
        var cliffs = new FastNoiseLite { Seed = Seed + 3, Frequency = 0.008f };

        Image imgBase = baseNoise.GetImage(n, n, false, false, false);
        Image imgWarp = warp.GetImage(n, n, false, false, false);
        Image imgRidge = ridge.GetImage(n, n, false, false, false);
        Image imgCliff = cliffs.GetImage(n, n, false, false, false);

        Heights = new float[n * n];
        for (int z = 0; z < n; z++)
        for (int x = 0; x < n; x++)
        {
            float u = (x + 0.5f) / n;
            float v = (z + 0.5f) / n;
            float w = imgWarp.GetPixel(x, z).R * 2f - 1f;
            float mask = -10f;
            foreach (Vector3 isl in IslandSpecs)
            {
                float d = new Vector2(u - isl.X, v - isl.Y).Length() / isl.Z;
                d += w * 0.7f;
                mask = Mathf.Max(mask, 1f - d);
            }
            float b = imgBase.GetPixel(x, z).R * 2f - 1f;
            float land = mask + b * 0.42f - 0.1f;
            float h;
            if (land > 0f)
            {
                float r = imgRidge.GetPixel(x, z).R;
                float cliffAmt = Mathf.SmoothStep(0.3f, 0.6f, imgCliff.GetPixel(x, z).R);
                float cliffH = Mathf.Lerp(2.5f, 38f, cliffAmt);
                h = Mathf.SmoothStep(0f, Mathf.Lerp(0.08f, 0.025f, cliffAmt), land) * cliffH;
                // Ridged noise carves the interior into ridges and valleys instead of cones.
                h += Mathf.Pow(land, 1.05f) * 300f * (0.15f + 0.85f * r * r);
            }
            else
            {
                h = -Mathf.Min(65f, 1.5f + Mathf.Pow(-land, 0.75f) * 220f);
            }
            Heights[z * n + x] = h;
        }

        HeightImage = Image.CreateFromData(n, n, false, Image.Format.Rf, ToBytes(Heights));
        HeightTexture = ImageTexture.CreateFromImage(HeightImage);
        BuildShoreDistance();
    }

    private static byte[] ToBytes(float[] data)
    {
        var bytes = new byte[data.Length * 4];
        System.Buffer.BlockCopy(data, 0, bytes, 0, bytes.Length);
        return bytes;
    }

    private void BuildShoreDistance()
    {
        // Two-pass chamfer distance transform (metres to nearest land), good enough for foam bands.
        int n = Resolution;
        float px = WorldSize / n;
        const float big = 1e6f, a = 1f, b = 1.4142f;
        var d = new float[n * n];
        for (int i = 0; i < n * n; i++) d[i] = Heights[i] > 0f ? 0f : big;
        for (int z = 0; z < n; z++)
        for (int x = 0; x < n; x++)
        {
            int i = z * n + x;
            float v = d[i];
            if (v == 0f) continue;
            if (x > 0) v = Mathf.Min(v, d[i - 1] + a);
            if (z > 0)
            {
                v = Mathf.Min(v, d[i - n] + a);
                if (x > 0) v = Mathf.Min(v, d[i - n - 1] + b);
                if (x < n - 1) v = Mathf.Min(v, d[i - n + 1] + b);
            }
            d[i] = v;
        }
        for (int z = n - 1; z >= 0; z--)
        for (int x = n - 1; x >= 0; x--)
        {
            int i = z * n + x;
            float v = d[i];
            if (v == 0f) continue;
            if (x < n - 1) v = Mathf.Min(v, d[i + 1] + a);
            if (z < n - 1)
            {
                v = Mathf.Min(v, d[i + n] + a);
                if (x < n - 1) v = Mathf.Min(v, d[i + n + 1] + b);
                if (x > 0) v = Mathf.Min(v, d[i + n - 1] + b);
            }
            d[i] = v;
        }
        for (int i = 0; i < n * n; i++) d[i] = Mathf.Min(d[i] * px, 10000f);
        ShoreImage = Image.CreateFromData(n, n, false, Image.Format.Rf, ToBytes(d));
        ShoreTexture = ImageTexture.CreateFromImage(ShoreImage);
    }

    public void BuildMesh()
    {
        var plane = new PlaneMesh
        {
            Size = new Vector2(WorldSize, WorldSize),
            SubdivideWidth = Resolution - 1,
            SubdivideDepth = Resolution - 1,
        };
        var mat = new ShaderMaterial { Shader = GD.Load<Shader>("res://world/terrain.gdshader") };
        mat.SetShaderParameter("height_tex", HeightTexture);
        mat.SetShaderParameter("terrain_rect", Rect);
        mat.SetShaderParameter("texel_world", WorldSize / Resolution);
        var detail = new NoiseTexture2D
        {
            Width = 512, Height = 512, Seamless = true, GenerateMipmaps = true,
            Noise = new FastNoiseLite { Frequency = 0.03f, FractalOctaves = 5 },
        };
        mat.SetShaderParameter("detail_tex", detail);
        var mi = new MeshInstance3D
        {
            Mesh = plane,
            MaterialOverride = mat,
            CustomAabb = new Aabb(new Vector3(-WorldSize, -100, -WorldSize), new Vector3(WorldSize * 2, 700, WorldSize * 2)),
        };
        AddChild(mi);
    }

    /// <summary>Nearest coastline point (water within ~40 m of land) to a world position, for framing shots.</summary>
    public Vector2 CoastNear(Vector2 worldXZ)
    {
        Vector4 r = Rect;
        Vector2 best = worldXZ;
        float bestD = float.MaxValue;
        float px = WorldSize / Resolution;
        for (int z = 0; z < Resolution; z += 2)
        for (int x = 0; x < Resolution; x += 2)
        {
            float sd = ShoreImage.GetPixel(x, z).R;
            if (sd < px || sd > px * 3f) continue;
            var p = new Vector2(r.X + (x + 0.5f) * px, r.Y + (z + 0.5f) * px);
            float d = p.DistanceSquaredTo(worldXZ);
            if (d < bestD)
            {
                bestD = d;
                best = p;
            }
        }
        return best;
    }

    /// <summary>Terrain height at a world position (nearest texel), for placing things.</summary>
    public float HeightAt(Vector2 worldXZ)
    {
        Vector4 r = Rect;
        int u = Mathf.Clamp((int)((worldXZ.X - r.X) / r.Z * Resolution), 0, Resolution - 1);
        int v = Mathf.Clamp((int)((worldXZ.Y - r.Y) / r.W * Resolution), 0, Resolution - 1);
        return Heights[v * Resolution + u];
    }
}
