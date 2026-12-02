using System;
using Godot;

namespace NavalWargame.World;

/// <summary>Debug output: a shaded relief map of the generated terrain (`-- --terrain-preview`).</summary>
public static class TerrainPreview
{
    public static void Write(TerrainGenerator g, string path, int size = 2048, Roads roads = null)
    {
        int n = TerrainGenerator.Res;
        int step = n / size;
        var img = Image.CreateEmpty(size, size, false, Image.Format.Rgb8);
        float cell = TerrainGenerator.WorldSize / n;
        var light = new Vector3(-0.6f, 0.7f, -0.4f).Normalized();
        for (int z = 0; z < size; z++)
        for (int x = 0; x < size; x++)
        {
            int sx = Math.Clamp(x * step, 1, n - 2), sz = Math.Clamp(z * step, 1, n - 2);
            int i = sz * n + sx;
            float h = g.Heights[i];
            float dx = (g.Heights[i + 1] - g.Heights[i - 1]) / (2 * cell);
            float dz = (g.Heights[i + n] - g.Heights[i - n]) / (2 * cell);
            var nrm = new Vector3(-dx, 1f, -dz).Normalized();
            float shade = Mathf.Clamp(nrm.Dot(light), 0f, 1f) * 0.8f + 0.2f;
            Color c;
            if (h < 0f)
            {
                float d = Mathf.Clamp(-h / 60f, 0f, 1f);
                c = new Color(0.45f, 0.75f, 0.8f).Lerp(new Color(0.08f, 0.2f, 0.35f), d);
            }
            else
            {
                float slope = 1f - nrm.Y;
                c = new Color(0.42f, 0.5f, 0.26f).Lerp(new Color(0.55f, 0.5f, 0.42f), Mathf.Clamp(h / 700f, 0f, 1f));
                c = c.Lerp(new Color(0.5f, 0.47f, 0.43f), Mathf.SmoothStep(0.12f, 0.3f, slope));
                c = c.Lerp(new Color(0.85f, 0.8f, 0.65f), (1f - Mathf.SmoothStep(1f, 4f, h)) * (1f - Mathf.SmoothStep(0.05f, 0.15f, slope)));
                c = c.Lerp(new Color(0.2f, 0.35f, 0.6f), g.Flow[i] * g.Flow[i] * 0.5f);
                c = c.Lerp(new Color(1f, 0.85f, 0.2f), g.Flat[i] * 0.35f);
                c *= shade;
            }
            img.SetPixel(x, z, c);
        }
        if (roads != null)
            foreach (var r in roads.List)
            {
                Color rc = r.Kind == Roads.Kind.Asphalt ? new Color(0.85f, 0.1f, 0.1f) : new Color(1f, 0.55f, 0.1f);
                int rad = r.Kind == Roads.Kind.Asphalt ? 1 : 0;
                foreach (Vector3 p in r.Points)
                {
                    int px = (int)((p.X / TerrainGenerator.WorldSize + 0.5f) * size), pz = (int)((p.Z / TerrainGenerator.WorldSize + 0.5f) * size);
                    for (int a = -rad; a <= rad; a++)
                    for (int b = -rad; b <= rad; b++)
                        if (px + a >= 0 && px + a < size && pz + b >= 0 && pz + b < size) img.SetPixel(px + a, pz + b, rc);
                }
            }
        foreach (var s in g.Sites)
        {
            Color sc = s.Kind switch
            {
                TerrainGenerator.SiteKind.Base => Colors.White,
                TerrainGenerator.SiteKind.Harbour => Colors.Cyan,
                TerrainGenerator.SiteKind.Shipyard => Colors.Blue,
                TerrainGenerator.SiteKind.Pier => Colors.DeepSkyBlue,
                TerrainGenerator.SiteKind.Depot => Colors.Yellow,
                TerrainGenerator.SiteKind.Radar => Colors.Lime,
                TerrainGenerator.SiteKind.Missile => Colors.Magenta,
                _ => Colors.Black,
            };
            int px = (int)((s.Pos.X / TerrainGenerator.WorldSize + 0.5f) * size);
            int pz = (int)((s.Pos.Y / TerrainGenerator.WorldSize + 0.5f) * size);
            for (int k = -7; k <= 7; k++)
            {
                for (int m = -1; m <= 1; m++)
                {
                    if (px + k >= 0 && px + k < size && pz + m >= 0 && pz + m < size) img.SetPixel(px + k, pz + m, sc);
                    if (pz + k >= 0 && pz + k < size && px + m >= 0 && px + m < size) img.SetPixel(px + m, pz + k, sc);
                }
            }
        }
        img.SavePng(path);
    }
}
