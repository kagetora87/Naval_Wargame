using Godot;

namespace NavalWargame.Ships;

/// <summary>
/// Builds the 2x2 spray sprite atlas (512 px): frames 0-1 are "clumps" (ragged, torn-edged white mass
/// with a dense core breaking into strings and separate droplets at the rim), frames 2-3 are "mist"
/// (soft, wispy, low contrast, peak alpha about 0.5). Colour is white everywhere so mip and filtered
/// edges never darken; the shape is all in alpha.
/// </summary>
public static class SprayAtlas
{
    private const int Frame = 256;

    public static Texture2D Build()
    {
        var img = Image.CreateEmpty(Frame * 2, Frame * 2, false, Image.Format.Rgba8);
        Clump(img, 0, 0, 101, 0f);
        Clump(img, Frame, 0, 202, 1f);
        Mist(img, 0, Frame, 303);
        Mist(img, Frame, Frame, 404);
        img.GenerateMipmaps();
        return ImageTexture.CreateFromImage(img);
    }

    /// <param name="flecked">0 = dense clump; 1 = grainy spray: eroded core, many more droplets.</param>
    private static void Clump(Image img, int ox, int oy, int seed, float flecked)
    {
        var grain = new FastNoiseLite { NoiseType = FastNoiseLite.NoiseTypeEnum.SimplexSmooth, Seed = seed + 31, Frequency = 0.09f, FractalOctaves = 2 };
        var body = new FastNoiseLite { NoiseType = FastNoiseLite.NoiseTypeEnum.SimplexSmooth, Seed = seed, Frequency = 0.018f, FractalOctaves = 5, FractalGain = 0.55f };
        var warp = new FastNoiseLite { NoiseType = FastNoiseLite.NoiseTypeEnum.SimplexSmooth, Seed = seed + 7, Frequency = 0.01f, FractalOctaves = 2 };
        var drops = new FastNoiseLite
        {
            NoiseType = FastNoiseLite.NoiseTypeEnum.Cellular, Seed = seed + 13, Frequency = 0.085f,
            CellularDistanceFunction = FastNoiseLite.CellularDistanceFunctionEnum.Euclidean,
            CellularReturnType = FastNoiseLite.CellularReturnTypeEnum.Distance,
        };
        var gate = new FastNoiseLite { NoiseType = FastNoiseLite.NoiseTypeEnum.Cellular, Seed = seed + 21, Frequency = 0.085f, CellularReturnType = FastNoiseLite.CellularReturnTypeEnum.CellValue };
        for (int y = 0; y < Frame; y++)
        for (int x = 0; x < Frame; x++)
        {
            float u = (x + 0.5f) / Frame * 2f - 1f;
            float v = (y + 0.5f) / Frame * 2f - 1f;
            // Domain warp tears the outline into strings.
            // Gentle warp only: strong warp drew thin hairline strings that read as scratches.
            float wx = x + warp.GetNoise2D(x, y) * 18f, wy = y + warp.GetNoise2D(x + 500, y) * 18f;
            float n = body.GetNoise2D(wx, wy) * 0.5f + 0.5f;
            // Dense core, slightly heavier toward the bottom (the leading, thicker end).
            float r = Mathf.Sqrt(u * u * 1.15f + (v - 0.08f) * (v - 0.08f) * 0.85f);
            // Broad, soft-shouldered mass so overlapping sprites merge into one sheet; the noise gives
            // internal density variation instead of a hard outline.
            float mass = (1f - r * 1.05f) + (n - 0.5f) * 0.9f;
            float core = Mathf.SmoothStep(-0.1f, 0.5f, mass) * (0.55f + 0.45f * n);
            // Separate droplets in a ring around the mass, gated so only some cells hold one.
            float cd = drops.GetNoise2D(x, y);
            float dropShape = 1f - Mathf.SmoothStep(0.06f, 0.2f, cd + 1f);
            float ring = Mathf.SmoothStep(0.35f - 0.3f * flecked, 0.6f - 0.3f * flecked, r) * (1f - Mathf.SmoothStep(0.85f, 0.98f, r));
            float g = gate.GetNoise2D(x, y);
            float drop = dropShape * ring * (g > 0.1f - 0.5f * flecked ? 1f : 0f);
            // Grainy frame: erode the core with fine noise so it reads as droplets, not a soft lobe.
            float erode = Mathf.Lerp(1f, Mathf.SmoothStep(-0.15f, 0.35f, grain.GetNoise2D(x, y)), flecked);
            float a = Mathf.Max(core * erode * (1f - 0.25f * flecked), drop * 0.85f);
            a *= 1f - Mathf.SmoothStep(0.9f, 1f, Mathf.Max(Mathf.Abs(u), Mathf.Abs(v)));
            img.SetPixel(ox + x, oy + y, new Color(1f, 1f, 1f, Mathf.Clamp(a, 0f, 1f)));
        }
    }

    private static void Mist(Image img, int ox, int oy, int seed)
    {
        var n1 = new FastNoiseLite { NoiseType = FastNoiseLite.NoiseTypeEnum.SimplexSmooth, Seed = seed, Frequency = 0.012f, FractalOctaves = 5, FractalGain = 0.5f };
        var warp = new FastNoiseLite { NoiseType = FastNoiseLite.NoiseTypeEnum.SimplexSmooth, Seed = seed + 3, Frequency = 0.008f, FractalOctaves = 2 };
        for (int y = 0; y < Frame; y++)
        for (int x = 0; x < Frame; x++)
        {
            float u = (x + 0.5f) / Frame * 2f - 1f;
            float v = (y + 0.5f) / Frame * 2f - 1f;
            float wx = x + warp.GetNoise2D(x, y) * 60f, wy = y + warp.GetNoise2D(x, y + 700) * 60f;
            float n = n1.GetNoise2D(wx, wy) * 0.5f + 0.5f;
            float r = Mathf.Sqrt(u * u + v * v);
            float fall = 1f - Mathf.SmoothStep(0.2f, 1f, r);
            float a = 0.5f * fall * Mathf.SmoothStep(0.25f, 0.75f, n * (0.6f + 0.4f * fall));
            img.SetPixel(ox + x, oy + y, new Color(1f, 1f, 1f, Mathf.Clamp(a, 0f, 1f)));
        }
    }
}
