using System;
using System.Collections.Generic;
using Godot;

namespace NavalWargame.World.Editor;

/// <summary>
/// Builds player-placed ground surface foundation pads (<see cref="SurfacePadSpec"/>) on a
/// unified 4 m × 4 m tile grid.
/// <para>
/// When a new pad intersects or snaps to an existing pad, it automatically conforms to the
/// existing pad's grid origin &amp; tile orientation so expansion joints align seamlessly in one
/// direction, while overlapping or non-fitting edge cells are omitted (zero Z-fighting).
/// </para>
/// </summary>
public static class SurfacePadMeshBuilder
{
    public const float TileSizeM = 4.0f;
    public const float SurfaceLiftM = 0.085f;
    public const float SkirtDropM = 0.55f;
    public const float PadSnapRangeM = 10.0f;

    private static Shader _roadShader;
    private static readonly Dictionary<SurfacePadKind, Material> _materials = new();
    private static StandardMaterial3D _curbMat;

    private sealed class GridCluster
    {
        public Vector2 Origin;
        public float YawDeg;
        public Vector2 Ax, Az;
        public readonly Dictionary<(int ix, int iz), SurfacePadKind> Cells = new();
    }

    /// <summary>
    /// Builds all <paramref name="pads"/> as unified, conformed 4 m tile-grid meshes with grounded outer curbs.
    /// </summary>
    public static Node3D BuildSurfacePadsNode(
        IReadOnlyList<SurfacePadSpec> pads,
        Func<Vector2, float> heightAt)
    {
        var root = new Node3D { Name = "SurfacePadNetwork" };
        if (pads == null || pads.Count == 0 || heightAt == null)
            return root;

        var clusters = BuildConformedClusters(pads);

        var surfaceTools = new Dictionary<SurfacePadKind, SurfaceTool>();
        var stCurb = new SurfaceTool();
        stCurb.Begin(Mesh.PrimitiveType.Triangles);
        bool hasCurbs = false;

        foreach (var cluster in clusters)
        {
            foreach (var kv in cluster.Cells)
            {
                int ix = kv.Key.ix;
                int iz = kv.Key.iz;
                SurfacePadKind kind = kv.Value;

                if (!surfaceTools.TryGetValue(kind, out var st))
                {
                    st = new SurfaceTool();
                    st.Begin(Mesh.PrimitiveType.Triangles);
                    surfaceTools[kind] = st;
                }

                // 4 corners of this 4m x 4m tile in world XZ
                Vector2 c00 = cluster.Origin + cluster.Ax * (ix * TileSizeM) + cluster.Az * (iz * TileSizeM);
                Vector2 c10 = cluster.Origin + cluster.Ax * ((ix + 1) * TileSizeM) + cluster.Az * (iz * TileSizeM);
                Vector2 c11 = cluster.Origin + cluster.Ax * ((ix + 1) * TileSizeM) + cluster.Az * ((iz + 1) * TileSizeM);
                Vector2 c01 = cluster.Origin + cluster.Ax * (ix * TileSizeM) + cluster.Az * ((iz + 1) * TileSizeM);

                Vector3 v00 = new(c00.X, heightAt(c00) + SurfaceLiftM, c00.Y);
                Vector3 v10 = new(c10.X, heightAt(c10) + SurfaceLiftM, c10.Y);
                Vector3 v11 = new(c11.X, heightAt(c11) + SurfaceLiftM, c11.Y);
                Vector3 v01 = new(c01.X, heightAt(c01) + SurfaceLiftM, c01.Y);

                // Top tile quad (UV 0..1 per 4 m slab so concrete joints line up cleanly)
                AddTopQuad(st, v00, v10, v11, v01);

                // Grounded curb skirt ONLY on exposed perimeter edges where neighbor cell is empty
                if (!cluster.Cells.ContainsKey((ix, iz - 1)))
                {
                    EmitSkirt(stCurb, c00, c10, v00.Y, v10.Y, heightAt);
                    hasCurbs = true;
                }
                if (!cluster.Cells.ContainsKey((ix + 1, iz)))
                {
                    EmitSkirt(stCurb, c10, c11, v10.Y, v11.Y, heightAt);
                    hasCurbs = true;
                }
                if (!cluster.Cells.ContainsKey((ix, iz + 1)))
                {
                    EmitSkirt(stCurb, c11, c01, v11.Y, v01.Y, heightAt);
                    hasCurbs = true;
                }
                if (!cluster.Cells.ContainsKey((ix - 1, iz)))
                {
                    EmitSkirt(stCurb, c01, c00, v01.Y, v00.Y, heightAt);
                    hasCurbs = true;
                }
            }
        }

        foreach (var kv in surfaceTools)
        {
            kv.Value.GenerateNormals();
            root.AddChild(new MeshInstance3D
            {
                Name = $"Surface_{kv.Key}",
                Mesh = kv.Value.Commit(),
                MaterialOverride = GetSurfaceMaterial(kv.Key),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            });
        }

        if (hasCurbs)
        {
            stCurb.GenerateNormals();
            root.AddChild(new MeshInstance3D
            {
                Name = "SurfacePadCurbs",
                Mesh = stCurb.Commit(),
                MaterialOverride = GetCurbMaterial(),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            });
        }

        return root;
    }

    /// <summary>Builds a live preview mesh for a candidate pad conformed against existing pads.</summary>
    public static MeshInstance3D BuildPreviewPad(
        SurfacePadSpec candidate,
        IReadOnlyList<SurfacePadSpec> existingPads,
        Func<Vector2, float> heightAt,
        Material overrideMat)
    {
        if (candidate == null || heightAt == null) return null;

        // Determine if candidate intersects any existing pad — if so, preview on that pad's grid!
        Vector2 origin = candidate.Center;
        float yaw = candidate.YawDeg;
        var occupied = new HashSet<(int, int)>();

        if (existingPads != null && existingPads.Count > 0)
        {
            int hitIdx = FindFirstIntersectingPad(candidate, existingPads);
            if (hitIdx >= 0)
            {
                var clusters = BuildConformedClusters(existingPads);
                // Find the cluster containing hitIdx's center
                foreach (var cl in clusters)
                {
                    Vector2 rel = existingPads[hitIdx].Center - cl.Origin;
                    int gx = (int)MathF.Floor(rel.Dot(cl.Ax) / TileSizeM);
                    int gz = (int)MathF.Floor(rel.Dot(cl.Az) / TileSizeM);
                    if (cl.Cells.ContainsKey((gx, gz)))
                    {
                        origin = cl.Origin;
                        yaw = cl.YawDeg;
                        foreach (var k in cl.Cells.Keys) occupied.Add(k);
                        break;
                    }
                }
            }
        }

        TerrainGrader.LocalAxesXZ(yaw, out Vector2 ax, out Vector2 az);
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        bool any = false;

        foreach (var (ix, iz) in EnumerateFittingTiles(candidate, origin, ax, az))
        {
            if (occupied.Contains((ix, iz))) continue;
            Vector2 c00 = origin + ax * (ix * TileSizeM) + az * (iz * TileSizeM);
            Vector2 c10 = origin + ax * ((ix + 1) * TileSizeM) + az * (iz * TileSizeM);
            Vector2 c11 = origin + ax * ((ix + 1) * TileSizeM) + az * ((iz + 1) * TileSizeM);
            Vector2 c01 = origin + ax * (ix * TileSizeM) + az * ((iz + 1) * TileSizeM);

            AddTopQuad(
                st,
                new Vector3(c00.X, heightAt(c00) + SurfaceLiftM + 0.04f, c00.Y),
                new Vector3(c10.X, heightAt(c10) + SurfaceLiftM + 0.04f, c10.Y),
                new Vector3(c11.X, heightAt(c11) + SurfaceLiftM + 0.04f, c11.Y),
                new Vector3(c01.X, heightAt(c01) + SurfaceLiftM + 0.04f, c01.Y));
            any = true;
        }

        if (!any) return null;
        st.GenerateNormals();
        return new MeshInstance3D
        {
            Name = "SurfacePadPreview",
            Mesh = st.Commit(),
            MaterialOverride = overrideMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
    }

    /// <summary>Returns true if world XZ point <paramref name="xz"/> lies inside any placed <see cref="SurfacePadSpec"/>.</summary>
    public static bool IsPointCoveredBySurfacePad(Vector2 xz, IReadOnlyList<SurfacePadSpec> pads)
    {
        if (pads == null || pads.Count == 0) return false;
        for (int i = 0; i < pads.Count; i++)
        {
            var p = pads[i];
            if (p == null) continue;
            if (IsPointInsideObb(xz, p.Center, p.HalfExtents, p.YawDeg, marginM: 0.4f))
                return true;
        }
        return false;
    }

    /// <summary>
    /// Optionally snaps a candidate pad's edge and rotation flush against the nearest existing pad
    /// within <see cref="PadSnapRangeM"/>.
    /// </summary>
    public static (bool snapped, Vector2 center, float yawDeg) SnapPadToExisting(
        Vector2 center,
        Vector2 halfExtents,
        float yawDeg,
        IReadOnlyList<SurfacePadSpec> existingPads)
    {
        if (existingPads == null || existingPads.Count == 0)
            return (false, center, yawDeg);

        float bestDist = PadSnapRangeM;
        Vector2 bestCenter = center;
        float bestYaw = yawDeg;
        bool snapped = false;

        foreach (var ex in existingPads)
        {
            if (ex == null) continue;
            TerrainGrader.LocalAxesXZ(ex.YawDeg, out Vector2 ax, out Vector2 az);
            Vector2 rel = center - (Vector2)ex.Center;
            float lx = rel.Dot(ax);
            float lz = rel.Dot(az);
            float exHx = ex.HalfExtents.X;
            float exHz = ex.HalfExtents.Y;

            // Check snapping flush to each of the 4 sides (+X, -X, +Z, -Z) of the existing pad
            float[] candLx = { exHx + halfExtents.X, -(exHx + halfExtents.X), lx, lx };
            float[] candLz = { lz, lz, exHz + halfExtents.Y, -(exHz + halfExtents.Y) };

            for (int side = 0; side < 4; side++)
            {
                float sx = side < 2 ? candLx[side] : MathF.Round(candLx[side] / TileSizeM) * TileSizeM;
                float sz = side >= 2 ? candLz[side] : MathF.Round(candLz[side] / TileSizeM) * TileSizeM;

                // Must overlap along the tangent axis
                if (side < 2 && MathF.Abs(sz) > exHz + halfExtents.Y) continue;
                if (side >= 2 && MathF.Abs(sx) > exHx + halfExtents.X) continue;

                Vector2 snappedPos = (Vector2)ex.Center + ax * sx + az * sz;
                float d = snappedPos.DistanceTo(center);
                if (d < bestDist)
                {
                    bestDist = d;
                    bestCenter = snappedPos;
                    bestYaw = ex.YawDeg;
                    snapped = true;
                }
            }
        }

        return (snapped, bestCenter, bestYaw);
    }

    // =========================================================================
    // Grid Clustering & Conformance Logic
    // =========================================================================

    private static List<GridCluster> BuildConformedClusters(IReadOnlyList<SurfacePadSpec> pads)
    {
        var clusters = new List<GridCluster>();
        var padClusterIdx = new int[pads.Count];
        Array.Fill(padClusterIdx, -1);

        for (int i = 0; i < pads.Count; i++)
        {
            var pad = pads[i];
            if (pad == null) continue;

            // Check if this pad intersects any earlier pad -> adopt that earlier pad's grid cluster!
            int targetCluster = -1;
            for (int j = 0; j < i; j++)
            {
                if (pads[j] == null || padClusterIdx[j] < 0) continue;
                if (ObbsIntersect(pad, pads[j]))
                {
                    targetCluster = padClusterIdx[j];
                    break;
                }
            }

            if (targetCluster < 0)
            {
                TerrainGrader.LocalAxesXZ(pad.YawDeg, out Vector2 ax, out Vector2 az);
                targetCluster = clusters.Count;
                clusters.Add(new GridCluster
                {
                    Origin = pad.Center,
                    YawDeg = pad.YawDeg,
                    Ax = ax,
                    Az = az,
                });
            }

            padClusterIdx[i] = targetCluster;
            var cl = clusters[targetCluster];
            foreach (var cell in EnumerateFittingTiles(pad, cl.Origin, cl.Ax, cl.Az))
            {
                // Earlier pads keep priority (zero overlapping tiles / zero Z-fighting!)
                if (!cl.Cells.ContainsKey(cell))
                    cl.Cells[cell] = pad.Kind;
            }
        }

        return clusters;
    }

    private static IEnumerable<(int ix, int iz)> EnumerateFittingTiles(
        SurfacePadSpec pad,
        Vector2 gridOrigin,
        Vector2 gridAx,
        Vector2 gridAz)
    {
        TerrainGrader.LocalAxesXZ(pad.YawDeg, out Vector2 pax, out Vector2 paz);
        float hx = MathF.Max(pad.HalfExtents.X, TileSizeM * 0.5f);
        float hz = MathF.Max(pad.HalfExtents.Y, TileSizeM * 0.5f);
        Vector2 pc = pad.Center;

        // Project the 4 corners of the pad into the cluster's grid coordinates
        float minGx = float.MaxValue, maxGx = float.MinValue;
        float minGz = float.MaxValue, maxGz = float.MinValue;
        for (int sx = -1; sx <= 1; sx += 2)
        for (int sz = -1; sz <= 1; sz += 2)
        {
            Vector2 corner = pc + pax * (hx * sx) + paz * (hz * sz);
            Vector2 rel = corner - gridOrigin;
            float gx = rel.Dot(gridAx) / TileSizeM;
            float gz = rel.Dot(gridAz) / TileSizeM;
            if (gx < minGx) minGx = gx;
            if (gx > maxGx) maxGx = gx;
            if (gz < minGz) minGz = gz;
            if (gz > maxGz) maxGz = gz;
        }

        int ix0 = (int)MathF.Floor(minGx);
        int ix1 = (int)MathF.Ceiling(maxGx);
        int iz0 = (int)MathF.Floor(minGz);
        int iz1 = (int)MathF.Ceiling(maxGz);

        // Guard against runaway sizes
        if ((ix1 - ix0) > 120 || (iz1 - iz0) > 120) yield break;

        for (int iz = iz0; iz <= iz1; iz++)
        for (int ix = ix0; ix <= ix1; ix++)
        {
            Vector2 tileCenter = gridOrigin + gridAx * ((ix + 0.5f) * TileSizeM) + gridAz * ((iz + 0.5f) * TileSizeM);
            if (IsPointInsideObb(tileCenter, pc, new Vector2(hx, hz), pad.YawDeg, marginM: 0.1f))
                yield return (ix, iz);
        }
    }

    private static int FindFirstIntersectingPad(SurfacePadSpec candidate, IReadOnlyList<SurfacePadSpec> existing)
    {
        for (int i = 0; i < existing.Count; i++)
        {
            if (existing[i] != null && ObbsIntersect(candidate, existing[i]))
                return i;
        }
        return -1;
    }

    private static bool ObbsIntersect(SurfacePadSpec a, SurfacePadSpec b)
    {
        // Conservative quick radius reject + 4-axis SAT overlap test (with 1.5 m snap-touch tolerance)
        float ra = MathF.Sqrt(a.HalfExtents.X * a.HalfExtents.X + a.HalfExtents.Y * a.HalfExtents.Y);
        float rb = MathF.Sqrt(b.HalfExtents.X * b.HalfExtents.X + b.HalfExtents.Y * b.HalfExtents.Y);
        if (((Vector2)a.Center).DistanceTo(b.Center) > ra + rb + 1.5f) return false;

        TerrainGrader.LocalAxesXZ(a.YawDeg, out Vector2 ax, out Vector2 az);
        TerrainGrader.LocalAxesXZ(b.YawDeg, out Vector2 bx, out Vector2 bz);
        Vector2 d = (Vector2)b.Center - (Vector2)a.Center;

        bool Separated(Vector2 axis)
        {
            float dist = MathF.Abs(d.Dot(axis));
            float projA = MathF.Abs(ax.Dot(axis)) * (a.HalfExtents.X + 0.6f) + MathF.Abs(az.Dot(axis)) * (a.HalfExtents.Y + 0.6f);
            float projB = MathF.Abs(bx.Dot(axis)) * (b.HalfExtents.X + 0.6f) + MathF.Abs(bz.Dot(axis)) * (b.HalfExtents.Y + 0.6f);
            return dist > projA + projB;
        }

        return !Separated(ax) && !Separated(az) && !Separated(bx) && !Separated(bz);
    }

    private static bool IsPointInsideObb(Vector2 pt, Vector2 center, Vector2 halfExtents, float yawDeg, float marginM)
    {
        TerrainGrader.LocalAxesXZ(yawDeg, out Vector2 ax, out Vector2 az);
        Vector2 rel = pt - center;
        return MathF.Abs(rel.Dot(ax)) <= halfExtents.X + marginM
            && MathF.Abs(rel.Dot(az)) <= halfExtents.Y + marginM;
    }

    // =========================================================================
    // Geometry & Crisp Procedural Tile Materials
    // =========================================================================

    private static void AddTopQuad(SurfaceTool st, Vector3 v00, Vector3 v10, Vector3 v11, Vector3 v01)
    {
        st.SetUV(new Vector2(0f, 0f)); st.AddVertex(v00);
        st.SetUV(new Vector2(1f, 0f)); st.AddVertex(v10);
        st.SetUV(new Vector2(1f, 1f)); st.AddVertex(v11);

        st.SetUV(new Vector2(0f, 0f)); st.AddVertex(v00);
        st.SetUV(new Vector2(1f, 1f)); st.AddVertex(v11);
        st.SetUV(new Vector2(0f, 1f)); st.AddVertex(v01);
    }

    private static void EmitSkirt(SurfaceTool st, Vector2 a, Vector2 b, float yaTop, float ybTop, Func<Vector2, float> heightAt)
    {
        Vector3 ta = new(a.X, yaTop, a.Y);
        Vector3 tb = new(b.X, ybTop, b.Y);
        Vector3 ba = new(a.X, heightAt(a) - SkirtDropM, a.Y);
        Vector3 bb = new(b.X, heightAt(b) - SkirtDropM, b.Y);

        st.SetUV(new Vector2(0f, 0f)); st.AddVertex(ta);
        st.SetUV(new Vector2(1f, 0f)); st.AddVertex(tb);
        st.SetUV(new Vector2(1f, 1f)); st.AddVertex(bb);

        st.SetUV(new Vector2(0f, 0f)); st.AddVertex(ta);
        st.SetUV(new Vector2(1f, 1f)); st.AddVertex(bb);
        st.SetUV(new Vector2(0f, 1f)); st.AddVertex(ba);
    }

    private static Material GetSurfaceMaterial(SurfacePadKind kind)
    {
        if (_materials.TryGetValue(kind, out var cached)) return cached;
        var tex = BuildSurfaceTexture(kind);
        _roadShader ??= GD.Load<Shader>("res://world/editor/road_ribbon.gdshader");
        Material mat;
        if (_roadShader != null)
        {
            var sm = new ShaderMaterial { Shader = _roadShader };
            sm.SetShaderParameter("albedo_tex", tex);
            sm.SetShaderParameter("roughness_val", kind == SurfacePadKind.ConcreteApron ? 0.86f : 0.93f);
            sm.SetShaderParameter("metallic_val", 0.01f);
            sm.SetShaderParameter("depth_bias_m", 0.18f);
            mat = sm;
        }
        else
        {
            mat = new StandardMaterial3D
            {
                AlbedoTexture = tex,
                Roughness = 0.90f,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            };
        }
        _materials[kind] = mat;
        return mat;
    }

    private static StandardMaterial3D GetCurbMaterial() =>
        _curbMat ??= new StandardMaterial3D
        {
            AlbedoColor = new Color(0.36f, 0.37f, 0.36f, 1f),
            Roughness = 0.92f,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        };

    private static ImageTexture BuildSurfaceTexture(SurfacePadKind kind)
    {
        const int s = 128;
        var img = Image.CreateEmpty(s, s, true, Image.Format.Rgba8);

        for (int y = 0; y < s; y++)
        for (int x = 0; x < s; x++)
        {
            uint h = ((uint)(x * 374761393 + y * 668265263) ^ ((uint)kind * 1442695041u));
            h = (h ^ (h >> 13)) * 1274126177u;
            float grain = ((h & 255) / 255f - 0.5f) * 0.06f;
            bool seam = x <= 1 || y <= 1 || x >= s - 2 || y >= s - 2;

            Color col = kind switch
            {
                SurfacePadKind.ConcreteApron => seam
                    ? new Color(0.35f + grain * 0.5f, 0.36f + grain * 0.5f, 0.37f + grain * 0.5f, 1f)
                    : new Color(0.51f + grain, 0.52f + grain, 0.53f + grain, 1f),
                SurfacePadKind.BaseTarmac => seam
                    ? new Color(0.14f + grain * 0.5f, 0.15f + grain * 0.5f, 0.16f + grain * 0.5f, 1f)
                    : new Color(0.19f + grain, 0.20f + grain, 0.22f + grain, 1f),
                SurfacePadKind.CompactedGravel => new Color(0.34f + grain * 1.4f, 0.32f + grain * 1.3f, 0.28f + grain * 1.2f, 1f),
                _ => new Color(0.39f + grain * 1.3f, 0.32f + grain * 1.1f, 0.23f + grain, 1f),
            };
            img.SetPixel(x, y, col);
        }

        img.GenerateMipmaps();
        return ImageTexture.CreateFromImage(img);
    }
}
