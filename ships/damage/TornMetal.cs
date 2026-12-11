using Godot;

namespace NavalWargame.Ships.PartDamage;

/// <summary>
/// Materials for torn structure: the inside of a torn mast or casing (soot-blackened plating with a ragged lighter
/// band of scorched primer near the tear) and loose wreckage. Textures are generated once from layered noise and
/// mapped triplanar, so they need no UVs on cut geometry. Spec section 3: soot near-black (not pure black), burnt
/// paint brown-grey, bright torn steel only in a thin rim.
/// </summary>
public static class TornMetal
{
    private static StandardMaterial3D _inside;
    private static ImageTexture _alb, _nrm;

    /// <summary>Inside faces of torn hollow parts (a back-facing shell just inside the plating).</summary>
    public static StandardMaterial3D Inside => _inside ??= Make();

    private static StandardMaterial3D Make()
    {
        Build();
        return new StandardMaterial3D
        {
            ResourceName = "M_TornInside",
            AlbedoTexture = _alb,
            NormalEnabled = true, NormalTexture = _nrm, NormalScale = 0.8f,
            // little metal and a wrapped diffuse: soot reads dim grey from the shaded side too, not as a black hole
            Roughness = 0.88f, Metallic = 0.1f, DiffuseMode = BaseMaterial3D.DiffuseModeEnum.LambertWrap,
            Uv1Triplanar = true, Uv1Scale = new Vector3(0.6f, 0.6f, 0.6f), Uv1TriplanarSharpness = 2f,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic,
        };
    }

    private static void Build()
    {
        if (_alb != null) return;
        const int N = 256;
        var a = Image.CreateEmpty(N, N, false, Image.Format.Rgba8);
        var hgt = new float[N * N];
        var soot = new FastNoiseLite { Seed = 11, Frequency = 0.012f, FractalOctaves = 5, NoiseType = FastNoiseLite.NoiseTypeEnum.Simplex };
        var scale = new FastNoiseLite { Seed = 23, Frequency = 0.05f, FractalOctaves = 3, NoiseType = FastNoiseLite.NoiseTypeEnum.Cellular };
        var grain = new FastNoiseLite { Seed = 37, Frequency = 0.25f, FractalOctaves = 2 };
        for (int y = 0; y < N; y++)
        for (int x = 0; x < N; x++)
        {
            // tileable: sample on a torus
            float u = x / (float)N * Mathf.Tau, v = y / (float)N * Mathf.Tau;
            float S(FastNoiseLite n, float r) => n.GetNoise3D(Mathf.Cos(u) * r, Mathf.Sin(u) * r, Mathf.Cos(v) * r + Mathf.Sin(v) * r * 0.7f);
            float s = S(soot, 40f) * 0.5f + 0.5f;
            float sc = S(scale, 40f) * 0.5f + 0.5f;
            float g = S(grain, 40f);
            // soot-black base, patches of burnt brown primer and grey mill scale, faint rust bloom
            var col = new Color(0.17f, 0.165f, 0.16f);
            col = col.Lerp(new Color(0.24f, 0.17f, 0.12f), Mathf.SmoothStep(0.55f, 0.8f, s) * 0.8f);
            col = col.Lerp(new Color(0.34f, 0.33f, 0.31f), Mathf.SmoothStep(0.7f, 0.95f, sc) * 0.5f);
            col = col.Lerp(new Color(0.32f, 0.17f, 0.09f), Mathf.SmoothStep(0.78f, 0.95f, s * sc) * 0.6f);
            col *= 0.9f + 0.2f * g;
            col.A = 1f;
            a.SetPixel(x, y, col);
            hgt[y * N + x] = sc * 0.7f + g * 0.15f + s * 0.15f;
        }
        var n = Image.CreateEmpty(N, N, false, Image.Format.Rgba8);
        for (int y = 0; y < N; y++)
        for (int x = 0; x < N; x++)
        {
            float dx = hgt[y * N + (x + 1) % N] - hgt[y * N + (x + N - 1) % N];
            float dy = hgt[((y + 1) % N) * N + x] - hgt[((y + N - 1) % N) * N + x];
            var nn = new Vector3(-dx * 4f, -dy * 4f, 1f).Normalized();
            n.SetPixel(x, y, new Color(nn.X * 0.5f + 0.5f, nn.Y * 0.5f + 0.5f, nn.Z * 0.5f + 0.5f));
        }
        a.GenerateMipmaps(); n.GenerateMipmaps();
        _alb = ImageTexture.CreateFromImage(a);
        _nrm = ImageTexture.CreateFromImage(n);
    }
}
