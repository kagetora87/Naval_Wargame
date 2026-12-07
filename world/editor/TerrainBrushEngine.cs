using System;
using System.Collections.Generic;
using Godot;

namespace NavalWargame.World.Editor;

/// <summary>
/// Live terrain sculpting, pattern-stamping, and texture-painting engine for the Island Map Editor.
/// Operates incrementally on <see cref="TerrainWorld"/> heightmap and paint splat layers for smooth
/// 60 FPS interactive brushing, and replays <see cref="TerrainBrushStroke"/> lists deterministically
/// on layout load or Undo/Redo.
/// </summary>
public static class TerrainBrushEngine
{
    private static StandardMaterial3D _outerRingMat;
    private static StandardMaterial3D _innerRingMat;

    /// <summary>
    /// Computes smooth brush falloff in [0..1] for normalized radial distance <paramref name="normDist"/>
    /// given <paramref name="hardness"/> in [0 (soft Gaussian feather) .. 1 (sharp hard plateau)].
    /// </summary>
    public static float ComputeFalloff(float normDist, float hardness)
    {
        if (normDist >= 1f) return 0f;
        float h = Mathf.Clamp(hardness, 0f, 0.96f);
        if (normDist <= h) return 1f;
        float t = (normDist - h) / MathF.Max(1f - h, 0.04f);
        float c = 0.5f * (1f + MathF.Cos(MathF.PI * t));
        float exp = Mathf.Lerp(1.65f, 0.65f, h);
        return MathF.Pow(Mathf.Clamp(c, 0f, 1f), exp);
    }

    /// <summary>Applies a single interactive brush dab to <paramref name="terrain"/> and uploads only the affected region.</summary>
    public static void ApplyDab(
        TerrainWorld terrain,
        TerrainBrushKind kind,
        Vector2 centerXZ,
        float radiusM,
        float strength,
        float hardness,
        float targetHeight = 0f,
        float patternScaleM = 18f,
        Vector2? prevCenterXZ = null,
        int treeSpecies = -1)
    {
        if (terrain?.Gen?.Heights == null) return;
        terrain.EnsureBaseHeightBackup();

        if (kind == TerrainBrushKind.PaintTrees)
        {
            terrain.PaintTreesInCircle(centerXZ, radiusM, strength, hardness, treeSpecies);
            return;
        }
        if (kind == TerrainBrushKind.DeleteBrush)
        {
            terrain.ClearTreesInCircle(centerXZ, radiusM);
            return;
        }
        if (IsPaintKind(kind))
        {
            ApplyPaintDab(terrain, kind, centerXZ, radiusM, strength, hardness);
            return;
        }

        if (kind == TerrainBrushKind.Ramp && prevCenterXZ.HasValue)
        {
            ApplyRampSegment(terrain, prevCenterXZ.Value, centerXZ, radiusM, strength, hardness);
            return;
        }

        int res = terrain.Resolution;
        float worldSize = terrain.WorldSize;
        float half = worldSize * 0.5f;
        float cell = worldSize / res;
        float[] heights = terrain.Gen.Heights;

        int x0 = Math.Clamp((int)MathF.Floor((centerXZ.X - radiusM + half) / cell) - 1, 1, res - 2);
        int x1 = Math.Clamp((int)MathF.Ceiling((centerXZ.X + radiusM + half) / cell) + 1, 1, res - 2);
        int z0 = Math.Clamp((int)MathF.Floor((centerXZ.Y - radiusM + half) / cell) - 1, 1, res - 2);
        int z1 = Math.Clamp((int)MathF.Ceiling((centerXZ.Y + radiusM + half) / cell) + 1, 1, res - 2);
        if (x1 < x0 || z1 < z0) return;

        int wRect = x1 - x0 + 1;
        int hRect = z1 - z0 + 1;
        float[] snapshot = null;
        if (kind == TerrainBrushKind.Smooth)
        {
            snapshot = new float[wRect * hRect];
            for (int z = z0; z <= z1; z++)
                Array.Copy(heights, z * res + x0, snapshot, (z - z0) * wRect, wRect);
        }

        float invR = 1f / MathF.Max(radiusM, 1f);
        float pScale = MathF.Max(patternScaleM, 4f);
        float str = Mathf.Clamp(strength, 0.02f, 1f);

        for (int z = z0; z <= z1; z++)
        {
            float wz = -half + (z + 0.5f) * cell;
            for (int x = x0; x <= x1; x++)
            {
                float wx = -half + (x + 0.5f) * cell;
                float dx = wx - centerXZ.X;
                float dz = wz - centerXZ.Y;
                float dist = MathF.Sqrt(dx * dx + dz * dz);
                float nd = dist * invR;
                if (nd >= 1f) continue;

                float w = ComputeFalloff(nd, hardness);
                if (w <= 1e-4f) continue;

                int idx = z * res + x;
                float cur = heights[idx];

                switch (kind)
                {
                    case TerrainBrushKind.Raise:
                        heights[idx] = MathF.Min(cur + w * str * 3.8f, 900f);
                        break;

                    case TerrainBrushKind.Lower:
                        heights[idx] = MathF.Max(cur - w * str * 3.8f, -120f);
                        break;

                    case TerrainBrushKind.Smooth:
                    {
                        float sum = 0f;
                        int cnt = 0;
                        for (int oz = -1; oz <= 1; oz++)
                        for (int ox = -1; ox <= 1; ox++)
                        {
                            int sx = x + ox - x0;
                            int sz = z + oz - z0;
                            if (sx >= 0 && sx < wRect && sz >= 0 && sz < hRect)
                            {
                                sum += snapshot[sz * wRect + sx];
                                cnt++;
                            }
                        }
                        float avg = cnt > 0 ? sum / cnt : cur;
                        heights[idx] = Mathf.Lerp(cur, avg, w * str * 0.72f);
                        break;
                    }

                    case TerrainBrushKind.Flatten:
                        heights[idx] = Mathf.Lerp(cur, targetHeight, w * str * 0.78f);
                        break;

                    case TerrainBrushKind.Ripples:
                    {
                        // Concentric + organic wave ripples radiating from brush center
                        float wave = MathF.Sin(dist * (MathF.Tau / pScale));
                        heights[idx] = Mathf.Clamp(cur + wave * w * str * 2.8f, -120f, 900f);
                        break;
                    }

                    case TerrainBrushKind.Ridges:
                    {
                        // Sharp ridged multi-octave mountain crest pattern
                        float n1 = 1f - MathF.Abs(2f * ValueNoise(wx / pScale, wz / pScale) - 1f);
                        float n2 = 1f - MathF.Abs(2f * ValueNoise(wx / (pScale * 0.45f) + 17.3f, wz / (pScale * 0.45f) + 9.1f) - 1f);
                        float ridge = (n1 * n1 * 0.7f + n2 * n2 * 0.3f) - 0.15f;
                        heights[idx] = MathF.Min(cur + ridge * w * str * 5.2f, 900f);
                        break;
                    }

                    case TerrainBrushKind.Terraces:
                    {
                        // Stepped plateau terracing
                        float stepM = MathF.Max(3.0f, pScale * 0.45f);
                        float quantized = MathF.Round(cur / stepM) * stepM;
                        heights[idx] = Mathf.Lerp(cur, quantized, w * str * 0.72f);
                        break;
                    }

                    case TerrainBrushKind.NoiseErode:
                    {
                        // Organic craggy hillside noise
                        float fbm = ValueNoise(wx / pScale, wz / pScale) * 0.55f
                                  + ValueNoise(wx / (pScale * 0.48f) + 31.7f, wz / (pScale * 0.48f) + 11.4f) * 0.30f
                                  + ValueNoise(wx / (pScale * 0.22f) + 5.2f, wz / (pScale * 0.22f) + 43.8f) * 0.15f;
                        heights[idx] = Mathf.Clamp(cur + (fbm - 0.48f) * w * str * 6.5f, -120f, 900f);
                        break;
                    }

                    case TerrainBrushKind.Crater:
                    {
                        // Realistic impact/volcanic bowl with raised ejecta rim
                        float delta;
                        if (nd < 0.65f)
                        {
                            float t = nd / 0.65f;
                            delta = -MathF.Cos(t * MathF.PI * 0.5f) * 5.5f;
                        }
                        else
                        {
                            float t = (nd - 0.65f) / 0.35f;
                            delta = MathF.Sin(t * MathF.PI) * 1.9f;
                        }
                        heights[idx] = Mathf.Clamp(cur + delta * str * Mathf.Lerp(0.65f, 1.15f, hardness), -120f, 900f);
                        break;
                    }
                }
            }
        }

        terrain.UpdateHeightRegion(x0, z0, x1, z1);
        terrain.SyncTreesToTerrainInCircle(centerXZ, radiusM + 8f);
    }

    private static void ApplyRampSegment(
        TerrainWorld terrain,
        Vector2 startXZ,
        Vector2 endXZ,
        float radiusM,
        float strength,
        float hardness)
    {
        Vector2 ab = endXZ - startXZ;
        float lenSq = ab.LengthSquared();
        if (lenSq < 1f) return;

        float hStart = terrain.HeightAt(startXZ);
        float hEnd = terrain.HeightAt(endXZ);
        int res = terrain.Resolution;
        float worldSize = terrain.WorldSize;
        float half = worldSize * 0.5f;
        float cell = worldSize / res;
        float[] heights = terrain.Gen.Heights;

        float minX = MathF.Min(startXZ.X, endXZ.X) - radiusM;
        float maxX = MathF.Max(startXZ.X, endXZ.X) + radiusM;
        float minZ = MathF.Min(startXZ.Y, endXZ.Y) - radiusM;
        float maxZ = MathF.Max(startXZ.Y, endXZ.Y) + radiusM;

        int x0 = Math.Clamp((int)MathF.Floor((minX + half) / cell) - 1, 1, res - 2);
        int x1 = Math.Clamp((int)MathF.Ceiling((maxX + half) / cell) + 1, 1, res - 2);
        int z0 = Math.Clamp((int)MathF.Floor((minZ + half) / cell) - 1, 1, res - 2);
        int z1 = Math.Clamp((int)MathF.Ceiling((maxZ + half) / cell) + 1, 1, res - 2);
        float invR = 1f / MathF.Max(radiusM, 1f);
        float str = Mathf.Clamp(strength, 0.05f, 1f);

        for (int z = z0; z <= z1; z++)
        {
            float wz = -half + (z + 0.5f) * cell;
            for (int x = x0; x <= x1; x++)
            {
                float wx = -half + (x + 0.5f) * cell;
                Vector2 p = new(wx, wz);
                float t = Mathf.Clamp((p - startXZ).Dot(ab) / lenSq, 0f, 1f);
                Vector2 proj = startXZ + ab * t;
                float nd = p.DistanceTo(proj) * invR;
                if (nd >= 1f) continue;

                float w = ComputeFalloff(nd, hardness);
                float target = Mathf.Lerp(hStart, hEnd, t);
                int idx = z * res + x;
                heights[idx] = Mathf.Lerp(heights[idx], target, w * str * 0.85f);
            }
        }

        terrain.UpdateHeightRegion(x0, z0, x1, z1);
        Vector2 mid = (startXZ + endXZ) * 0.5f;
        terrain.SyncTreesToTerrainInCircle(mid, startXZ.DistanceTo(endXZ) * 0.5f + radiusM + 8f);
    }

    private static void ApplyPaintDab(
        TerrainWorld terrain,
        TerrainBrushKind kind,
        Vector2 centerXZ,
        float radiusM,
        float strength,
        float hardness)
    {
        terrain.EnsurePaintLayers();
        int pRes = TerrainWorld.PaintResolution;
        float worldSize = terrain.WorldSize;
        float half = worldSize * 0.5f;
        float cell = worldSize / pRes;

        int x0 = Math.Clamp((int)MathF.Floor((centerXZ.X - radiusM + half) / cell) - 1, 0, pRes - 1);
        int x1 = Math.Clamp((int)MathF.Ceiling((centerXZ.X + radiusM + half) / cell) + 1, 0, pRes - 1);
        int z0 = Math.Clamp((int)MathF.Floor((centerXZ.Y - radiusM + half) / cell) - 1, 0, pRes - 1);
        int z1 = Math.Clamp((int)MathF.Ceiling((centerXZ.Y + radiusM + half) / cell) + 1, 0, pRes - 1);
        if (x1 < x0 || z1 < z0) return;

        // Target weights: (Grass, Dirt, Sand, Rock, Dry)
        float tGrass = kind == TerrainBrushKind.PaintGrass ? 1f : 0f;
        float tDirt = kind == TerrainBrushKind.PaintDirt ? 1f : 0f;
        float tSand = kind == TerrainBrushKind.PaintSand ? 1f : 0f;
        float tRock = kind == TerrainBrushKind.PaintRock ? 1f : 0f;
        float tDry = kind == TerrainBrushKind.PaintDry ? 1f : 0f;
        bool erase = kind == TerrainBrushKind.PaintErase;

        float invR = 1f / MathF.Max(radiusM, 1f);
        float str = Mathf.Clamp(strength, 0.05f, 1f);

        for (int z = z0; z <= z1; z++)
        {
            float wz = -half + (z + 0.5f) * cell;
            for (int x = x0; x <= x1; x++)
            {
                float wx = -half + (x + 0.5f) * cell;
                float dx = wx - centerXZ.X;
                float dz = wz - centerXZ.Y;
                float nd = MathF.Sqrt(dx * dx + dz * dz) * invR;
                if (nd >= 1f) continue;

                float a = ComputeFalloff(nd, hardness) * str * 0.85f;
                if (a <= 1e-4f) continue;

                terrain.BlendPaintTexel(x, z, tGrass, tDirt, tSand, tRock, tDry, a, erase);
            }
        }

        terrain.UploadPaintTextures();
    }

    /// <summary>Replays all recorded <see cref="TerrainBrushStroke"/>s cleanly on top of the base terrain.</summary>
    public static void ReplayStrokes(TerrainWorld terrain, IReadOnlyList<TerrainBrushStroke> strokes)
    {
        if (terrain == null || strokes == null || strokes.Count == 0) return;
        for (int i = 0; i < strokes.Count; i++)
        {
            var s = strokes[i];
            if (s?.Points == null || s.Points.Count == 0) continue;
            if (s.Kind == TerrainBrushKind.Ramp && s.Points.Count >= 2)
            {
                ApplyRampSegment(terrain, s.Points[0], s.Points[^1], s.RadiusM, s.Strength, s.Hardness);
                continue;
            }
            for (int p = 0; p < s.Points.Count; p++)
            {
                ApplyDab(
                    terrain,
                    s.Kind,
                    s.Points[p],
                    s.RadiusM,
                    s.Strength,
                    s.Hardness,
                    s.TargetHeight,
                    s.PatternScaleM,
                    treeSpecies: s.TreeSpecies);
            }
        }
    }

    public static bool IsPaintKind(TerrainBrushKind kind) =>
        kind is TerrainBrushKind.PaintGrass or TerrainBrushKind.PaintDry
            or TerrainBrushKind.PaintDirt or TerrainBrushKind.PaintSand
            or TerrainBrushKind.PaintRock or TerrainBrushKind.PaintErase;

    /// <summary>
    /// Builds a live terrain-conforming 3D brush cursor showing both the outer brush radius and
    /// the inner hardness plateau ring.
    /// </summary>
    public static Node3D BuildBrushCursor(
        Vector2 centerXZ,
        float radiusM,
        float hardness,
        Func<Vector2, float> heightAt,
        Color accentColor)
    {
        var root = new Node3D { Name = "TerrainBrushCursor" };
        if (heightAt == null || radiusM < 1f) return root;

        _outerRingMat ??= new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            NoDepthTest = true,
            RenderPriority = 10,
        };
        _outerRingMat.AlbedoColor = new Color(accentColor.R, accentColor.G, accentColor.B, 0.92f);

        _innerRingMat ??= new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            NoDepthTest = true,
            RenderPriority = 10,
        };
        _innerRingMat.AlbedoColor = new Color(accentColor.R, accentColor.G, accentColor.B, 0.45f);

        float thick = Mathf.Clamp(radiusM * 0.035f, 0.35f, 1.8f);
        root.AddChild(BuildRing(centerXZ, radiusM, thick, heightAt, _outerRingMat, "OuterRing"));

        float innerR = radiusM * Mathf.Clamp(hardness, 0.08f, 0.95f);
        if (innerR >= 1.2f && radiusM - innerR >= 1.2f)
            root.AddChild(BuildRing(centerXZ, innerR, thick * 0.55f, heightAt, _innerRingMat, "HardnessRing"));

        return root;
    }

    private static MeshInstance3D BuildRing(
        Vector2 center,
        float radius,
        float halfThickness,
        Func<Vector2, float> heightAt,
        Material mat,
        string name)
    {
        const int segs = 48;
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        float rIn = MathF.Max(0.2f, radius - halfThickness);
        float rOut = radius + halfThickness;

        for (int i = 0; i < segs; i++)
        {
            float a0 = i / (float)segs * MathF.Tau;
            float a1 = (i + 1) / (float)segs * MathF.Tau;
            Vector2 d0 = new(MathF.Cos(a0), MathF.Sin(a0));
            Vector2 d1 = new(MathF.Cos(a1), MathF.Sin(a1));

            Vector2 p0In = center + d0 * rIn;
            Vector2 p0Out = center + d0 * rOut;
            Vector2 p1In = center + d1 * rIn;
            Vector2 p1Out = center + d1 * rOut;

            Vector3 v0In = new(p0In.X, heightAt(p0In) + 0.35f, p0In.Y);
            Vector3 v0Out = new(p0Out.X, heightAt(p0Out) + 0.35f, p0Out.Y);
            Vector3 v1In = new(p1In.X, heightAt(p1In) + 0.35f, p1In.Y);
            Vector3 v1Out = new(p1Out.X, heightAt(p1Out) + 0.35f, p1Out.Y);

            st.AddVertex(v0In); st.AddVertex(v0Out); st.AddVertex(v1Out);
            st.AddVertex(v0In); st.AddVertex(v1Out); st.AddVertex(v1In);
        }

        return new MeshInstance3D
        {
            Name = name,
            Mesh = st.Commit(),
            MaterialOverride = mat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
    }

    private static float ValueNoise(float x, float y)
    {
        int x0 = (int)MathF.Floor(x), y0 = (int)MathF.Floor(y);
        float fx = x - x0, fy = y - y0;
        fx = fx * fx * (3f - 2f * fx);
        fy = fy * fy * (3f - 2f * fy);
        float h00 = (Hash2D((uint)(x0 + 4096), (uint)(y0 + 4096)) & 1023) / 1023f;
        float h10 = (Hash2D((uint)(x0 + 4097), (uint)(y0 + 4096)) & 1023) / 1023f;
        float h01 = (Hash2D((uint)(x0 + 4096), (uint)(y0 + 4097)) & 1023) / 1023f;
        float h11 = (Hash2D((uint)(x0 + 4097), (uint)(y0 + 4097)) & 1023) / 1023f;
        return Mathf.Lerp(Mathf.Lerp(h00, h10, fx), Mathf.Lerp(h01, h11, fx), fy);
    }

    private static uint Hash2D(uint x, uint y)
    {
        uint h = x * 374761393u + y * 668265263u;
        h = (h ^ (h >> 13)) * 1274126177u;
        return h ^ (h >> 16);
    }
}
