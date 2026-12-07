using System;
using Godot;

namespace NavalWargame.World.Editor;

/// <summary>
/// Builds live 3D tactical editor overlays:
/// 360° terrain-masked Radar / SAM Line-of-Sight (LOS) coverage fan showing clear direct-sight
/// sectors (green) vs. terrain-shadowed radar dead zones (red).
/// </summary>
public static class TacticalOverlayBuilder
{
    private static StandardMaterial3D _losMat;

    /// <summary>
    /// Computes a 360° terrain-masked LOS fan from <paramref name="originXZ"/> at <paramref name="mastHeightM"/>
    /// above local ground out to <paramref name="maxRangeM"/>, returning a terrain-conforming overlay node.
    /// </summary>
    public static Node3D BuildRadarLosFan(
        Vector2 originXZ,
        float mastHeightM,
        float maxRangeM,
        Func<Vector2, float> heightAt)
    {
        var root = new Node3D { Name = "RadarLosOverlay" };
        if (heightAt == null || maxRangeM < 50f) return root;

        const int rayCount = 96;
        const int ringCount = 36;
        float stepR = maxRangeM / ringCount;
        float originY = MathF.Max(heightAt(originXZ), 0f) + mastHeightM;

        // Precompute visibility & terrain elevation for every (ray, ring) sample
        var pts = new Vector3[rayCount, ringCount + 1];
        var vis = new bool[rayCount, ringCount + 1];
        var dirs = new Vector2[rayCount];

        for (int a = 0; a < rayCount; a++)
        {
            float rad = a / (float)rayCount * MathF.Tau;
            dirs[a] = new Vector2(MathF.Cos(rad), MathF.Sin(rad));
            pts[a, 0] = new Vector3(originXZ.X, MathF.Max(heightAt(originXZ), 0f) + 0.65f, originXZ.Y);
            vis[a, 0] = true;

            float maxElevSlope = float.NegativeInfinity;
            for (int r = 1; r <= ringCount; r++)
            {
                float dist = r * stepR;
                Vector2 p2 = originXZ + dirs[a] * dist;
                float gh = MathF.Max(heightAt(p2), 0f);
                // Account for Earth curvature drop (R_eff = 4/3 * 6371 km ≈ 8.49e6 m for RF radar horizon)
                float curveDrop = (dist * dist) / (2f * 8494000f);
                float targetSlope = (gh + 12f - curveDrop - originY) / dist;
                float terrainSlope = (gh - curveDrop - originY) / dist;

                bool visible = targetSlope >= maxElevSlope;
                if (terrainSlope > maxElevSlope)
                    maxElevSlope = terrainSlope;

                vis[a, r] = visible;
                pts[a, r] = new Vector3(p2.X, gh + 0.75f, p2.Y);
            }
        }

        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        Color colVis = new(0.14f, 0.90f, 0.42f, 0.28f);
        Color colBlocked = new(0.92f, 0.18f, 0.18f, 0.26f);

        for (int a = 0; a < rayCount; a++)
        {
            int aNext = (a + 1) % rayCount;
            for (int r = 0; r < ringCount; r++)
            {
                float edgeFade = r >= ringCount - 3 ? 1f - (r - (ringCount - 3)) / 4f : 1f;
                bool cellVis = vis[a, r + 1] && vis[aNext, r + 1];
                Color c = cellVis ? colVis : colBlocked;
                c.A *= edgeFade;

                Vector3 p00 = pts[a, r];
                Vector3 p10 = pts[aNext, r];
                Vector3 p01 = pts[a, r + 1];
                Vector3 p11 = pts[aNext, r + 1];

                st.SetColor(c); st.AddVertex(p00);
                st.SetColor(c); st.AddVertex(p10);
                st.SetColor(c); st.AddVertex(p11);

                st.SetColor(c); st.AddVertex(p00);
                st.SetColor(c); st.AddVertex(p11);
                st.SetColor(c); st.AddVertex(p01);
            }
        }

        _losMat ??= new StandardMaterial3D
        {
            AlbedoColor = Colors.White,
            VertexColorUseAsAlbedo = true,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            RenderPriority = 6,
        };

        root.AddChild(new MeshInstance3D
        {
            Name = "LosFanMesh",
            Mesh = st.Commit(),
            MaterialOverride = _losMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });

        // Outer range ring & emitter mast marker
        var outerRing = TerrainBrushEngine.BuildBrushCursor(originXZ, maxRangeM, 0.98f, p => MathF.Max(heightAt(p), 0f), new Color(0.22f, 0.96f, 0.55f));
        if (outerRing != null) root.AddChild(outerRing);
        var centerRing = TerrainBrushEngine.BuildBrushCursor(originXZ, 16f, 0.95f, p => MathF.Max(heightAt(p), 0f), new Color(1.0f, 0.85f, 0.25f));
        if (centerRing != null) root.AddChild(centerRing);

        return root;
    }
}
