using System;

namespace NavalWargame.World;

/// <summary>
/// Managed 2D gradient noise (improved Perlin) with fBm and ridged variants. Pure C#, thread safe,
/// full float precision (Godot's FastNoiseLite images are 8-bit, which terraces heightmaps).
/// </summary>
public sealed class Noise2D
{
    private readonly int[] _perm = new int[512];
    private static readonly float[] GradX = { 1, -1, 1, -1, 1.414f, -1.414f, 0, 0, 1, -1, 1, -1 };
    private static readonly float[] GradY = { 1, 1, -1, -1, 0, 0, 1.414f, -1.414f, 1, 1, -1, -1 };

    public Noise2D(int seed)
    {
        var p = new int[256];
        for (int i = 0; i < 256; i++) p[i] = i;
        var rng = new Random(seed);
        for (int i = 255; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (p[i], p[j]) = (p[j], p[i]);
        }
        for (int i = 0; i < 512; i++) _perm[i] = p[i & 255];
    }

    private static float Fade(float t) => t * t * t * (t * (t * 6f - 15f) + 10f);

    private float Grad(int h, float x, float y)
    {
        h %= 12;
        return GradX[h] * x + GradY[h] * y;
    }

    /// <summary>Single octave, roughly in [-1, 1].</summary>
    public float Sample(float x, float y)
    {
        int xi = (int)MathF.Floor(x), yi = (int)MathF.Floor(y);
        float xf = x - xi, yf = y - yi;
        xi &= 255;
        yi &= 255;
        float u = Fade(xf), v = Fade(yf);
        int aa = _perm[_perm[xi] + yi], ab = _perm[_perm[xi] + yi + 1];
        int ba = _perm[_perm[xi + 1] + yi], bb = _perm[_perm[xi + 1] + yi + 1];
        float x1 = Lerp(Grad(aa, xf, yf), Grad(ba, xf - 1f, yf), u);
        float x2 = Lerp(Grad(ab, xf, yf - 1f), Grad(bb, xf - 1f, yf - 1f), u);
        return Lerp(x1, x2, v) * 0.97f;
    }

    private static float Lerp(float a, float b, float t) => a + (b - a) * t;

    /// <summary>Fractal Brownian motion, roughly in [-1, 1]. Octaves are rotated to hide grid alignment.</summary>
    public float Fbm(float x, float y, int octaves, float lacunarity = 2f, float gain = 0.5f)
    {
        float sum = 0f, amp = 1f, norm = 0f;
        for (int o = 0; o < octaves; o++)
        {
            sum += Sample(x + o * 17.3f, y - o * 9.1f) * amp;
            norm += amp;
            amp *= gain;
            (x, y) = (x * 0.8f - y * 0.6f, x * 0.6f + y * 0.8f);
            x *= lacunarity;
            y *= lacunarity;
        }
        return sum / norm;
    }

    /// <summary>Ridged multifractal in [0, 1]: sharp crests, each octave weighted by the previous one.</summary>
    public float Ridged(float x, float y, int octaves, float lacunarity = 2.05f, float gain = 0.5f)
    {
        float sum = 0f, amp = 1f, norm = 0f, weight = 1f;
        for (int o = 0; o < octaves; o++)
        {
            float n = 1f - MathF.Abs(Sample(x + o * 31.7f, y + o * 12.9f));
            n *= n;
            n *= weight;
            weight = Math.Clamp(n * 2f, 0f, 1f);
            sum += n * amp;
            norm += amp;
            amp *= gain;
            (x, y) = (x * 0.8f - y * 0.6f, x * 0.6f + y * 0.8f);
            x *= lacunarity;
            y *= lacunarity;
        }
        return sum / norm;
    }
}
