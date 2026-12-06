using System;
using System.Collections.Generic;
using Godot;

namespace NavalWargame.World.Editor;

/// <summary>
/// Pure-C# terrain pad grading engine computing smooth C1 cosine-blended height overrides
/// from an immutable base heightmap plus active <see cref="PadGrade"/> specs, enabling lossless
/// undo/redo and flush building placement without floating corners or hillside clipping.
/// </summary>
public static class TerrainGrader
{
    /// <summary>
    /// Computes the horizontal XZ basis axes matching Godot's <c>Basis(Vector3.Up, DegToRad(yawDeg))</c>.
    /// </summary>
    public static void LocalAxesXZ(float yawDeg, out Vector2 axisX, out Vector2 axisZ)
    {
        float rad = Mathf.DegToRad(yawDeg);
        float c = MathF.Cos(rad);
        float s = MathF.Sin(rad);
        axisX = new Vector2(c, -s);
        axisZ = new Vector2(s, c);
    }

    /// <summary>
    /// Euclidean exterior distance (m) from <paramref name="worldXZ"/> to the oriented rectangle
    /// defined by <paramref name="pad"/>; returns <c>0</c> everywhere inside <see cref="PadGrade.HalfExtents"/>.
    /// </summary>
    public static float ExteriorDistanceToPad(Vector2 worldXZ, PadGrade pad)
    {
        if (pad == null) return float.MaxValue;
        LocalAxesXZ(pad.YawDeg, out Vector2 axisX, out Vector2 axisZ);
        Vector2 rel = worldXZ - (Vector2)pad.Center;
        float lx = rel.Dot(axisX);
        float lz = rel.Dot(axisZ);

        float hx = MathF.Max(pad.HalfExtents.X, 0.25f);
        float hz = MathF.Max(pad.HalfExtents.Y, 0.25f);
        float dx = MathF.Max(MathF.Abs(lx) - hx, 0f);
        float dz = MathF.Max(MathF.Abs(lz) - hz, 0f);
        return MathF.Sqrt(dx * dx + dz * dz);
    }

    /// <summary>
    /// Smooth C1 cosine blend weight in <c>[0, 1]</c>: <c>1</c> inside <see cref="PadGrade.HalfExtents"/>,
    /// C1-continuous <c>0.5 * (1 + cos(pi * d / BlendRadius))</c> across the embankment skirt, and <c>0</c> outside.
    /// </summary>
    public static float ComputeBlendWeight(Vector2 worldXZ, PadGrade pad)
    {
        if (pad == null) return 0f;
        float dist = ExteriorDistanceToPad(worldXZ, pad);
        if (dist <= 0f) return 1f;
        float radius = pad.BlendRadius;
        if (radius <= 1e-4f || dist >= radius) return 0f;
        float t = dist / radius;
        return 0.5f * (1f + MathF.Cos(MathF.PI * t));
    }

    /// <summary>Analytically evaluates the graded height at <paramref name="worldXZ"/> for one pad.</summary>
    public static float EvaluateHeightAt(Vector2 worldXZ, float baseHeight, PadGrade pad)
    {
        float w = ComputeBlendWeight(worldXZ, pad);
        return w <= 0f ? baseHeight : Mathf.Lerp(baseHeight, pad.TargetHeight, w);
    }

    /// <summary>Analytically evaluates the graded height at <paramref name="worldXZ"/> across ordered pads.</summary>
    public static float EvaluateHeightAt(Vector2 worldXZ, float baseHeight, IReadOnlyList<PadGrade> pads)
    {
        float h = baseHeight;
        if (pads == null) return h;
        for (int i = 0; i < pads.Count; i++)
        {
            var p = pads[i];
            if (p == null) continue;
            float w = ComputeBlendWeight(worldXZ, p);
            if (w > 0f)
                h = Mathf.Lerp(h, p.TargetHeight, w);
        }
        return h;
    }

    /// <summary>Bilinearly samples a height array using <see cref="TerrainWorld.HeightAt"/> cell conventions.</summary>
    public static float SampleGridBilinear(float[] heights, int res, float worldSize, Vector2 xz)
    {
        if (heights == null || heights.Length < res * res || res < 2) return 0f;
        float cell = worldSize / res;
        float halfWorld = worldSize * 0.5f;
        float fx = (xz.X + halfWorld) / cell - 0.5f;
        float fz = (xz.Y + halfWorld) / cell - 0.5f;
        int x = Math.Clamp((int)MathF.Floor(fx), 0, res - 2);
        int z = Math.Clamp((int)MathF.Floor(fz), 0, res - 2);
        float tx = Mathf.Clamp(fx - x, 0f, 1f);
        float tz = Mathf.Clamp(fz - z, 0f, 1f);
        return Mathf.Lerp(
            Mathf.Lerp(heights[z * res + x], heights[z * res + x + 1], tx),
            Mathf.Lerp(heights[(z + 1) * res + x], heights[(z + 1) * res + x + 1], tx),
            tz);
    }

    /// <summary>
    /// Applies a single <see cref="PadGrade"/> directly to the local bounding region of <paramref name="heights"/>.
    /// </summary>
    public static void ApplyPadToGrid(
        float[] heights,
        int res,
        float worldSize,
        PadGrade pad,
        float[] flatMask = null,
        bool preserveSea = false)
    {
        if (heights == null || pad == null || res <= 0 || heights.Length < res * res) return;

        float cell = worldSize / res;
        float halfWorld = worldSize * 0.5f;
        float hx = MathF.Max(pad.HalfExtents.X, 0.25f);
        float hz = MathF.Max(pad.HalfExtents.Y, 0.25f);
        float blendR = MathF.Max(pad.BlendRadius, 0f);
        float boundR = MathF.Sqrt(hx * hx + hz * hz) + blendR + cell;

        Vector2 center = pad.Center;
        int x0 = Math.Clamp((int)MathF.Floor((center.X - boundR + halfWorld) / cell), 0, res - 1);
        int x1 = Math.Clamp((int)MathF.Ceiling((center.X + boundR + halfWorld) / cell), 0, res - 1);
        int z0 = Math.Clamp((int)MathF.Floor((center.Y - boundR + halfWorld) / cell), 0, res - 1);
        int z1 = Math.Clamp((int)MathF.Ceiling((center.Y + boundR + halfWorld) / cell), 0, res - 1);

        LocalAxesXZ(pad.YawDeg, out Vector2 axisX, out Vector2 axisZ);

        for (int z = z0; z <= z1; z++)
        {
            float wz = -halfWorld + (z + 0.5f) * cell;
            float relZ = wz - center.Y;
            int row = z * res;

            for (int x = x0; x <= x1; x++)
            {
                float wx = -halfWorld + (x + 0.5f) * cell;
                float relX = wx - center.X;

                float lx = relX * axisX.X + relZ * axisX.Y;
                float lz = relX * axisZ.X + relZ * axisZ.Y;
                float dx = MathF.Max(MathF.Abs(lx) - hx, 0f);
                float dz = MathF.Max(MathF.Abs(lz) - hz, 0f);
                float dist = MathF.Sqrt(dx * dx + dz * dz);

                float w;
                if (dist <= 0f)
                    w = 1f;
                else if (blendR <= 1e-4f || dist >= blendR)
                    continue;
                else
                    w = 0.5f * (1f + MathF.Cos(MathF.PI * (dist / blendR)));

                int idx = row + x;
                if (preserveSea && heights[idx] <= 0.0f && dist > 0f && pad.TargetHeight > 0f)
                    continue;

                heights[idx] = Mathf.Lerp(heights[idx], pad.TargetHeight, w);

                if (flatMask != null && idx < flatMask.Length)
                {
                    float padMask = MathF.Max(Mathf.SmoothStep(0.2f, 0.9f, w), 0.3f * Mathf.SmoothStep(0f, 0.12f, w));
                    flatMask[idx] = MathF.Max(flatMask[idx], padMask);
                }
            }
        }
    }

    /// <summary>
    /// Recomputes <paramref name="targetHeights"/> cleanly from <paramref name="baseHeights"/> plus
    /// all active <paramref name="pads"/> (used on initial load, pad edits, and undo/redo).
    /// </summary>
    public static void RecomputeGrid(
        float[] targetHeights,
        float[] baseHeights,
        int res,
        float worldSize,
        IReadOnlyList<PadGrade> pads,
        float[] targetFlat = null,
        float[] baseFlat = null,
        bool preserveSea = false)
    {
        if (targetHeights == null || baseHeights == null) return;
        int len = Math.Min(targetHeights.Length, baseHeights.Length);
        Array.Copy(baseHeights, targetHeights, len);

        if (targetFlat != null && baseFlat != null)
        {
            int flen = Math.Min(targetFlat.Length, baseFlat.Length);
            Array.Copy(baseFlat, targetFlat, flen);
        }

        if (pads == null) return;
        for (int i = 0; i < pads.Count; i++)
            ApplyPadToGrid(targetHeights, res, worldSize, pads[i], targetFlat, preserveSea);
    }

    /// <summary>
    /// Builds a <see cref="PadGrade"/> sized for <paramref name="asset"/>. The default <paramref name="padMarginM"/>
    /// of 8 m covers one terrain heightmap texel beyond the footprint so bilinear queries inside the
    /// building footprint always sample 100% flat <paramref name="targetHeight"/>.
    /// </summary>
    public static PadGrade CreatePadForBuilding(
        IslandAssetCatalog.Entry asset,
        Vector2 centerXZ,
        float yawDeg,
        float targetHeight,
        float padMarginM = 8f,
        float blendRadiusM = -1f,
        string id = "")
    {
        Vector2 half = (asset?.HalfExtents ?? new Vector2(8f, 8f)) + new Vector2(padMarginM, padMarginM);
        float maxHalf = MathF.Max(half.X, half.Y);
        float blend = blendRadiusM >= 0f
            ? blendRadiusM
            : Mathf.Clamp(maxHalf * 0.75f, 18f, 48f);

        return new PadGrade
        {
            Id = id ?? "",
            Center = centerXZ,
            HalfExtents = half,
            TargetHeight = targetHeight,
            BlendRadius = blend,
            YawDeg = yawDeg,
        };
    }

    /// <summary>Computes a natural ground-hugging pad height across the building footprint.</summary>
    public static float ComputeAutoTargetHeight(
        IslandAssetCatalog.Entry asset,
        Vector2 centerXZ,
        float yawDeg,
        Func<Vector2, float> sampleHeight)
    {
        if (sampleHeight == null) return 2f;
        Vector2 half = asset?.HalfExtents ?? new Vector2(8f, 8f);
        LocalAxesXZ(yawDeg, out Vector2 ax, out Vector2 az);

        float sum = sampleHeight(centerXZ) * 2f;
        int count = 2;
        for (int sx = -1; sx <= 1; sx += 2)
        for (int sz = -1; sz <= 1; sz += 2)
        {
            Vector2 p = centerXZ + ax * (half.X * sx * 0.85f) + az * (half.Y * sz * 0.85f);
            sum += sampleHeight(p);
            count++;
        }

        float mean = sum / count;
        return asset != null && asset.Domain == PlacementDomain.Land
            ? MathF.Max(mean, 1.2f)
            : mean;
    }

    /// <summary>
    /// Gently grades a smooth cut-and-fill roadbed along segment <paramref name="a"/> → <paramref name="b"/>:
    /// levels cross-slope across <paramref name="roadHalfWidth"/> to the smoothed longitudinal centerline
    /// height and blends C1-smoothly into the surrounding hillside over <paramref name="blendWidth"/>.
    /// </summary>
    public static void ApplyRoadbedToGrid(
        float[] heights,
        int res,
        float worldSize,
        Vector2 a,
        Vector2 b,
        float roadHalfWidth,
        float blendWidth = 7.0f,
        float[] flatMask = null,
        bool preserveSea = true)
    {
        if (heights == null || heights.Length < res * res || res <= 1) return;
        Vector2 ab = b - a;
        float len = ab.Length();
        if (len < 1f) return;

        float cell = worldSize / res;
        float halfWorld = worldSize * 0.5f;
        float hw = MathF.Max(roadHalfWidth, 2.5f);
        float bw = MathF.Max(blendWidth, 2f);
        float margin = hw + bw + cell;

        // Pre-sample a smoothed longitudinal centerline height profile so hills stay smooth
        int samples = Math.Max(4, (int)MathF.Ceiling(len / 2.0f)) + 1;
        float[] rawProfile = new float[samples];
        float[] smoothProfile = new float[samples];
        for (int i = 0; i < samples; i++)
        {
            float t = i / (float)(samples - 1);
            Vector2 pt = a.Lerp(b, t);
            rawProfile[i] = SampleGridBilinear(heights, res, worldSize, pt);
        }
        // 3-pass box smooth along interior points (endpoints stay anchored to connect seamlessly)
        Array.Copy(rawProfile, smoothProfile, samples);
        for (int pass = 0; pass < 3; pass++)
        {
            float[] prev = (float[])smoothProfile.Clone();
            for (int i = 1; i < samples - 1; i++)
                smoothProfile[i] = 0.25f * prev[i - 1] + 0.5f * prev[i] + 0.25f * prev[i + 1];
        }

        float minX = MathF.Min(a.X, b.X) - margin;
        float maxX = MathF.Max(a.X, b.X) + margin;
        float minZ = MathF.Min(a.Y, b.Y) - margin;
        float maxZ = MathF.Max(a.Y, b.Y) + margin;

        int x0 = Math.Clamp((int)MathF.Floor((minX + halfWorld) / cell), 0, res - 1);
        int x1 = Math.Clamp((int)MathF.Ceiling((maxX + halfWorld) / cell), 0, res - 1);
        int z0 = Math.Clamp((int)MathF.Floor((minZ + halfWorld) / cell), 0, res - 1);
        int z1 = Math.Clamp((int)MathF.Ceiling((maxZ + halfWorld) / cell), 0, res - 1);

        float lenSq = len * len;
        for (int z = z0; z <= z1; z++)
        {
            float wz = -halfWorld + (z + 0.5f) * cell;
            int row = z * res;
            for (int x = x0; x <= x1; x++)
            {
                float wx = -halfWorld + (x + 0.5f) * cell;
                float t = Mathf.Clamp(((wx - a.X) * ab.X + (wz - a.Y) * ab.Y) / lenSq, 0f, 1f);
                float px = a.X + ab.X * t;
                float pz = a.Y + ab.Y * t;
                float dx = wx - px;
                float dz = wz - pz;
                float dist = MathF.Sqrt(dx * dx + dz * dz);

                float edgeDist = dist - hw;
                if (edgeDist >= bw) continue;

                float w = edgeDist <= 0f
                    ? 1f
                    : 0.5f * (1f + MathF.Cos(MathF.PI * (edgeDist / bw)));

                // Interpolate smoothed centerline height at parameter t
                float fi = t * (samples - 1);
                int i0 = Math.Clamp((int)MathF.Floor(fi), 0, samples - 1);
                int i1 = Math.Min(i0 + 1, samples - 1);
                float targetH = Mathf.Lerp(smoothProfile[i0], smoothProfile[i1], fi - i0);
                if (preserveSea && targetH <= 0.1f) continue;

                int idx = row + x;
                if (preserveSea && heights[idx] <= 0.0f && edgeDist > 0f) continue;

                heights[idx] = Mathf.Lerp(heights[idx], targetH, w);

                if (flatMask != null && idx < flatMask.Length)
                {
                    float roadFlat = MathF.Max(Mathf.SmoothStep(0.35f, 0.95f, w), 0.25f * Mathf.SmoothStep(0f, 0.15f, w));
                    flatMask[idx] = MathF.Max(flatMask[idx], roadFlat);
                }
            }
        }
    }

    /// <summary>
    /// Fast incremental roadbed grading for a single dragged road segment, updating only the
    /// local dirty texel bounding box in GPU textures and CDLOD bounds.
    /// </summary>
    public static void ApplyRoadbedToTerrainWorldIncremental(
        TerrainWorld terrain,
        Vector2 a,
        Vector2 b,
        float roadHalfWidth,
        float blendWidth = 7.0f)
    {
        if (terrain?.Gen?.Heights == null) return;
        terrain.EnsureBaseHeightBackup();

        int res = terrain.Resolution;
        float worldSize = terrain.WorldSize;
        float cell = worldSize / res;
        float halfWorld = worldSize * 0.5f;
        float margin = MathF.Max(roadHalfWidth, 2.5f) + MathF.Max(blendWidth, 2f) + cell;

        int x0 = Math.Clamp((int)MathF.Floor((MathF.Min(a.X, b.X) - margin + halfWorld) / cell), 0, res - 1);
        int x1 = Math.Clamp((int)MathF.Ceiling((MathF.Max(a.X, b.X) + margin + halfWorld) / cell), 0, res - 1);
        int z0 = Math.Clamp((int)MathF.Floor((MathF.Min(a.Y, b.Y) - margin + halfWorld) / cell), 0, res - 1);
        int z1 = Math.Clamp((int)MathF.Ceiling((MathF.Max(a.Y, b.Y) + margin + halfWorld) / cell), 0, res - 1);

        ApplyRoadbedToGrid(terrain.Gen.Heights, res, worldSize, a, b, roadHalfWidth, blendWidth, terrain.Gen.Flat, preserveSea: true);
        if (terrain.Roads?.Mask != null && terrain.Roads.Mask.Length >= res * res)
            PaintRoadMaskOnGrid(terrain.Roads.Mask, res, worldSize, a, b, roadHalfWidth + 1.5f, blendWidth: 5.5f);
        if (terrain.Lod != null || terrain.Visible)
            terrain.UpdateHeightRegion(x0, z0, x1, z1);
    }

    /// <summary>
    /// Paints the terrain shader's native ragged gravel/dirt verge (<see cref="Roads.Mask"/>) around
    /// a placed building footprint and refreshes only the local dirty GPU texel region.
    /// </summary>
    public static void PaintBuildingGravelMaskIncremental(
        TerrainWorld terrain,
        Vector2 centerXZ,
        Vector2 halfExtents,
        float yawDeg,
        float marginM = 8.0f)
    {
        if (terrain?.Roads?.Mask == null || terrain.Gen?.Heights == null) return;
        int res = terrain.Resolution;
        if (terrain.Roads.Mask.Length < res * res) return;

        float worldSize = terrain.WorldSize;
        float cell = worldSize / res;
        float halfWorld = worldSize * 0.5f;
        float hx = MathF.Max(halfExtents.X, 2f);
        float hz = MathF.Max(halfExtents.Y, 2f);
        float boundR = MathF.Sqrt(hx * hx + hz * hz) + marginM + cell;

        int x0 = Math.Clamp((int)MathF.Floor((centerXZ.X - boundR + halfWorld) / cell), 0, res - 1);
        int x1 = Math.Clamp((int)MathF.Ceiling((centerXZ.X + boundR + halfWorld) / cell), 0, res - 1);
        int z0 = Math.Clamp((int)MathF.Floor((centerXZ.Y - boundR + halfWorld) / cell), 0, res - 1);
        int z1 = Math.Clamp((int)MathF.Ceiling((centerXZ.Y + boundR + halfWorld) / cell), 0, res - 1);

        LocalAxesXZ(yawDeg, out Vector2 ax, out Vector2 az);
        float[] mask = terrain.Roads.Mask;

        for (int z = z0; z <= z1; z++)
        {
            float wz = -halfWorld + (z + 0.5f) * cell;
            float relZ = wz - centerXZ.Y;
            int row = z * res;
            for (int x = x0; x <= x1; x++)
            {
                float wx = -halfWorld + (x + 0.5f) * cell;
                float relX = wx - centerXZ.X;
                float lx = relX * ax.X + relZ * ax.Y;
                float lz = relX * az.X + relZ * az.Y;
                float dx = MathF.Max(MathF.Abs(lx) - (hx + 1.5f), 0f);
                float dz = MathF.Max(MathF.Abs(lz) - (hz + 1.5f), 0f);
                float dist = MathF.Sqrt(dx * dx + dz * dz);
                if (dist >= marginM) continue;

                float w = dist <= 0f ? 0.92f : 0.92f * 0.5f * (1f + MathF.Cos(MathF.PI * (dist / marginM)));
                int idx = row + x;
                if (terrain.Gen.Heights[idx] <= 0.2f) continue;
                mask[idx] = MathF.Max(mask[idx], w);
            }
        }

        if (terrain.Lod != null || terrain.Visible)
            terrain.UpdateHeightRegion(x0, z0, x1, z1);
    }

    private static void PaintRoadMaskOnGrid(float[] mask, int res, float worldSize, Vector2 a, Vector2 b, float halfW, float blendWidth)
    {
        Vector2 ab = b - a;
        float lenSq = ab.LengthSquared();
        if (lenSq < 1f) return;
        float cell = worldSize / res;
        float halfWorld = worldSize * 0.5f;
        float margin = halfW + blendWidth + cell;

        int x0 = Math.Clamp((int)MathF.Floor((MathF.Min(a.X, b.X) - margin + halfWorld) / cell), 0, res - 1);
        int x1 = Math.Clamp((int)MathF.Ceiling((MathF.Max(a.X, b.X) + margin + halfWorld) / cell), 0, res - 1);
        int z0 = Math.Clamp((int)MathF.Floor((MathF.Min(a.Y, b.Y) - margin + halfWorld) / cell), 0, res - 1);
        int z1 = Math.Clamp((int)MathF.Ceiling((MathF.Max(a.Y, b.Y) + margin + halfWorld) / cell), 0, res - 1);

        for (int z = z0; z <= z1; z++)
        {
            float wz = -halfWorld + (z + 0.5f) * cell;
            int row = z * res;
            for (int x = x0; x <= x1; x++)
            {
                float wx = -halfWorld + (x + 0.5f) * cell;
                float t = Mathf.Clamp(((wx - a.X) * ab.X + (wz - a.Y) * ab.Y) / lenSq, 0f, 1f);
                float dx = wx - (a.X + ab.X * t);
                float dz = wz - (a.Y + ab.Y * t);
                float edgeD = MathF.Sqrt(dx * dx + dz * dz) - halfW;
                if (edgeD >= blendWidth) continue;
                float w = edgeD <= 0f ? 0.90f : 0.90f * 0.5f * (1f + MathF.Cos(MathF.PI * (edgeD / blendWidth)));
                mask[row + x] = MathF.Max(mask[row + x], w);
            }
        }
    }

    /// <summary>
    /// Fast incremental single-pad application onto <paramref name="terrain"/> updating ONLY the local
    /// texel bounding box in GPU textures and CDLOD bounds (eliminates placement FPS spikes).
    /// </summary>
    public static void ApplyPadToTerrainWorldIncremental(TerrainWorld terrain, PadGrade pad)
    {
        if (terrain?.Gen?.Heights == null || pad == null) return;
        terrain.EnsureBaseHeightBackup();

        int res = terrain.Resolution;
        float worldSize = terrain.WorldSize;
        float cell = worldSize / res;
        float halfWorld = worldSize * 0.5f;
        float hx = MathF.Max(pad.HalfExtents.X, 0.25f);
        float hz = MathF.Max(pad.HalfExtents.Y, 0.25f);
        float boundR = MathF.Sqrt(hx * hx + hz * hz) + MathF.Max(pad.BlendRadius, 0f) + cell;
        Vector2 center = pad.Center;
        int x0 = Math.Clamp((int)MathF.Floor((center.X - boundR + halfWorld) / cell), 0, res - 1);
        int x1 = Math.Clamp((int)MathF.Ceiling((center.X + boundR + halfWorld) / cell), 0, res - 1);
        int z0 = Math.Clamp((int)MathF.Floor((center.Y - boundR + halfWorld) / cell), 0, res - 1);
        int z1 = Math.Clamp((int)MathF.Ceiling((center.Y + boundR + halfWorld) / cell), 0, res - 1);

        ApplyPadToGrid(terrain.Gen.Heights, res, worldSize, pad, terrain.Gen.Flat, preserveSea: true);
        if (terrain.Lod != null || terrain.Visible)
            terrain.UpdateHeightRegion(x0, z0, x1, z1);
    }

    /// <summary>
    /// Non-destructively restores <paramref name="terrain"/> to its un-graded base seed heightmap,
    /// applies <paramref name="pads"/>, and refreshes textures/LOD bounds when needed.
    /// </summary>
    public static void ApplyToTerrainWorld(
        TerrainWorld terrain,
        IReadOnlyList<PadGrade> pads,
        bool rebuildTextures = true,
        IReadOnlyList<(Vector2 A, Vector2 B, float HalfWidth, NetworkKind Kind)> roadSegments = null)
    {
        if (terrain?.Gen?.Heights == null) return;
        terrain.EnsureBaseHeightBackup();

        RecomputeGrid(
            terrain.Gen.Heights,
            terrain.BaseHeights,
            terrain.Resolution,
            terrain.WorldSize,
            pads,
            terrain.Gen.Flat,
            terrain.BaseFlat,
            preserveSea: true);

        if (roadSegments != null)
        {
            for (int i = 0; i < roadSegments.Count; i++)
            {
                var seg = roadSegments[i];
                ApplyRoadbedToGrid(
                    terrain.Gen.Heights,
                    terrain.Resolution,
                    terrain.WorldSize,
                    seg.A,
                    seg.B,
                    seg.HalfWidth + 1.0f,
                    blendWidth: 7.0f,
                    terrain.Gen.Flat,
                    preserveSea: true);
            }
        }

        if (rebuildTextures || terrain.Lod != null)
            terrain.RefreshAfterHeightEdit();
    }
}
