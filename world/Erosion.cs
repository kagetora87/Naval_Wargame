using System;
using System.Threading.Tasks;

namespace NavalWargame.World;

/// <summary>
/// Particle (droplet) hydraulic erosion on a square heightmap. Droplets run downhill, pick up
/// sediment where they speed up and drop it where they slow, carving gullies and V-valleys and
/// building fans at slope feet. Runs on all cores; small races between droplets are harmless.
/// Also records where water flowed (flow) and where sediment settled (deposit) for texturing.
/// </summary>
public static class Erosion
{
    public sealed class Settings
    {
        public int Droplets = 9_000_000;
        public int Lifetime = 70;
        public float Inertia = 0.06f;
        public float Capacity = 10f;
        public float MinCapacity = 0.01f;
        public float ErodeSpeed = 0.45f;
        public float DepositSpeed = 0.25f;
        public float Evaporate = 0.015f;
        public float Gravity = 9f;
        public int Radius = 3;
        public float MinHeight = -4f;   // droplets dying below this (in the sea) stop
        public int Seed = 7;
    }

    /// <param name="h">heights, n*n, metres; modified in place</param>
    /// <param name="cell">metres per texel</param>
    public static void Run(float[] h, int n, float cell, Settings s, float[] flow, float[] deposit)
    {
        // Brush offsets and weights (cone), used for erosion so gullies are smooth, not pits.
        int r = s.Radius;
        var bOff = new System.Collections.Generic.List<(int dx, int dz, float w)>();
        float wSum = 0f;
        for (int dz = -r; dz <= r; dz++)
        for (int dx = -r; dx <= r; dx++)
        {
            float d = MathF.Sqrt(dx * dx + dz * dz);
            if (d > r) continue;
            float w = 1f - d / r;
            bOff.Add((dx, dz, w));
            wSum += w;
        }
        var brush = bOff.ToArray();
        for (int i = 0; i < brush.Length; i++) brush[i].w /= wSum;

        // Height differences are in metres but the droplet moves in texels: scale slopes.
        float hScale = 1f / cell;
        int threads = Environment.ProcessorCount;
        int perThread = s.Droplets / threads;
        long steps = 0, started = 0;
        Parallel.For(0, threads, t =>
        {
            var rng = new Random(s.Seed * 7919 + t);
            for (int k = 0; k < perThread; k++)
            {
                float px = (float)rng.NextDouble() * (n - 2), pz = (float)rng.NextDouble() * (n - 2);
                if (h[(int)pz * n + (int)px] < 2f) continue; // only rain on land
                System.Threading.Interlocked.Increment(ref started);
                float dx = 0f, dz = 0f, speed = 1f, water = 1f, sediment = 0f;
                for (int life = 0; life < s.Lifetime; life++)
                {
                    int cx = (int)px, cz = (int)pz;
                    float fx = px - cx, fz = pz - cz;
                    int i = cz * n + cx;
                    (float height, float gx, float gz) = Gradient(h, n, px, pz);
                    dx = dx * s.Inertia - gx * (1f - s.Inertia);
                    dz = dz * s.Inertia - gz * (1f - s.Inertia);
                    float len = MathF.Sqrt(dx * dx + dz * dz);
                    if (len < 1e-6f) break;
                    dx /= len;
                    dz /= len;
                    px += dx;
                    pz += dz;
                    if (px < 1 || pz < 1 || px >= n - 2 || pz >= n - 2) break;
                    flow[i] += water;
                    float newH = Gradient(h, n, px, pz).h;
                    float dh = newH - height;
                    float cap = MathF.Max(-dh * hScale * speed * water * s.Capacity, s.MinCapacity);
                    if (sediment > cap || dh > 0f)
                    {
                        float amt = dh > 0f ? MathF.Min(dh, sediment) : (sediment - cap) * s.DepositSpeed;
                        sediment -= amt;
                        h[i] += amt * (1 - fx) * (1 - fz);
                        h[i + 1] += amt * fx * (1 - fz);
                        h[i + n] += amt * (1 - fx) * fz;
                        h[i + n + 1] += amt * fx * fz;
                        deposit[i] += amt;
                    }
                    else
                    {
                        float amt = MathF.Min((cap - sediment) * s.ErodeSpeed, -dh);
                        foreach (var (ox, oz, w) in brush)
                        {
                            int bx = cx + ox, bz = cz + oz;
                            if (bx < 0 || bz < 0 || bx >= n || bz >= n) continue;
                            int bi = bz * n + bx;
                            float e = amt * w;
                            float take = h[bi] < e ? h[bi] : e;
                            if (h[bi] <= 0f) continue;
                            h[bi] -= take;
                            sediment += take;
                        }
                    }
                    speed = MathF.Sqrt(MathF.Max(0f, speed * speed + -dh * hScale * s.Gravity));
                    water *= 1f - s.Evaporate;
                    if (newH < s.MinHeight) break;
                    System.Threading.Interlocked.Increment(ref steps);
                }
            }
        });
        Godot.GD.Print($"erosion: {started} droplets, {steps} steps");
    }

    private static (float h, float gx, float gz) Gradient(float[] h, int n, float px, float pz)
    {
        int cx = (int)px, cz = (int)pz;
        float fx = px - cx, fz = pz - cz;
        int i = cz * n + cx;
        float nw = h[i], ne = h[i + 1], sw = h[i + n], se = h[i + n + 1];
        float gx = (ne - nw) * (1 - fz) + (se - sw) * fz;
        float gz = (sw - nw) * (1 - fx) + (se - ne) * fx;
        float hh = nw * (1 - fx) * (1 - fz) + ne * fx * (1 - fz) + sw * (1 - fx) * fz + se * fx * fz;
        return (hh, gx, gz);
    }
}
