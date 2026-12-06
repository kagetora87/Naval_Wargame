using System;
using System.Collections.Generic;
using Godot;

namespace NavalWargame.World.Editor;

/// <summary>
/// Procedural terrain-conforming visual mesh builders for:
/// 1) Continuous welded security fences (<see cref="BuildFenceNetworkNode"/>) with vertical posts,
///    concrete foundation curb, chain-link panels, and barbed-wire top arms following any hill/curve.
/// 2) Pole-matched catenary power wires (<see cref="BuildPowerWiresNode"/>) attaching at exact
///    distribution-pole (7.6 m) or HV-pylon (16.5–25.5 m + marker balls) crossarm heights.
/// 3) Building ground aprons (<see cref="BuildBuildingGravelAoApron"/>) combining compacted gravel
///    with soft contact Ambient Occlusion and organic noise-feathered terrain blending.
/// </summary>
public static class InfrastructureMeshBuilder
{
    private static StandardMaterial3D _fenceMeshMat;
    private static StandardMaterial3D _fenceMetalMat;
    private static StandardMaterial3D _fenceCurbMat;
    private static StandardMaterial3D _fenceAoMat;
    private static StandardMaterial3D _wireMat;
    private static StandardMaterial3D _markerBallMat;
    private static Shader _gravelShader;
    private static Material _gravelAoMat;
    private static Material _contactAoOnlyMat;

    // =========================================================================
    // 1. Continuous Welded Terrain-Conforming Security Fences
    // =========================================================================

    public static Node3D BuildFenceNetworkNode(
        IReadOnlyList<NetworkPolylineSpec> networks,
        IReadOnlyList<(Vector2 A, Vector2 B, float HalfWidth, NetworkKind Kind)> roadSegments,
        Func<Vector2, float> heightAt)
    {
        var root = new Node3D { Name = "SecurityFenceNetwork" };
        if (networks == null || heightAt == null) return root;

        var stPanel = new SurfaceTool();
        stPanel.Begin(Mesh.PrimitiveType.Triangles);
        bool hasPanel = false;

        var stCurb = new SurfaceTool();
        stCurb.Begin(Mesh.PrimitiveType.Triangles);
        bool hasCurb = false;

        var stMetal = new SurfaceTool();
        stMetal.Begin(Mesh.PrimitiveType.Triangles);
        bool hasMetal = false;

        var stAo = new SurfaceTool();
        stAo.Begin(Mesh.PrimitiveType.Triangles);
        bool hasAo = false;

        foreach (var net in networks)
        {
            if (net == null || net.Kind != NetworkKind.PerimeterFence || net.Points == null || net.Points.Count < 2)
                continue;

            // Resample entire polyline at 4 m intervals for smooth terrain following
            var pts = new List<Vector2>();
            for (int i = 0; i < net.Points.Count - 1; i++)
            {
                Vector2 a = new(net.Points[i].X, net.Points[i].Z);
                Vector2 b = new(net.Points[i + 1].X, net.Points[i + 1].Z);
                float len = a.DistanceTo(b);
                if (len < 1f) continue;
                int steps = Math.Max(1, (int)MathF.Ceiling(len / 4.0f));
                for (int k = 0; k < steps; k++)
                    pts.Add(a.Lerp(b, k / (float)steps));
            }
            Vector3 last = net.Points[^1];
            pts.Add(new Vector2(last.X, last.Z));
            if (net.Closed && pts.Count >= 3)
                pts.Add(pts[0]);

            EmitFenceChain(pts, roadSegments, heightAt, stPanel, stCurb, stMetal, stAo, ref hasPanel, ref hasCurb, ref hasMetal, ref hasAo);
        }

        if (hasAo)
            root.AddChild(FinalizeMesh(stAo, "FenceContactAo", GetFenceAoMaterial(), shadows: false));
        if (hasCurb)
            root.AddChild(FinalizeMesh(stCurb, "FenceCurbs", GetFenceCurbMaterial(), shadows: true));
        if (hasPanel)
            root.AddChild(FinalizeMesh(stPanel, "FencePanels", GetFencePanelMaterial(), shadows: false));
        if (hasMetal)
            root.AddChild(FinalizeMesh(stMetal, "FencePostsAndRails", GetFenceMetalMaterial(), shadows: true));

        return root;
    }

    public static Node3D BuildFencePreview(
        IReadOnlyList<Vector2> controlPoints,
        Func<Vector2, float> heightAt,
        Material overrideMat)
    {
        var root = new Node3D { Name = "FencePreview" };
        if (controlPoints == null || controlPoints.Count < 2 || heightAt == null) return root;

        var pts = new List<Vector2>();
        for (int i = 0; i < controlPoints.Count - 1; i++)
        {
            float len = controlPoints[i].DistanceTo(controlPoints[i + 1]);
            if (len < 1f) continue;
            int steps = Math.Max(1, (int)MathF.Ceiling(len / 4.0f));
            for (int k = 0; k < steps; k++)
                pts.Add(controlPoints[i].Lerp(controlPoints[i + 1], k / (float)steps));
        }
        pts.Add(controlPoints[^1]);

        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        bool hasAny = false;
        EmitFenceChain(pts, null, heightAt, st, st, st, null, ref hasAny, ref hasAny, ref hasAny, ref hasAny);
        if (hasAny)
            root.AddChild(FinalizeMesh(st, "FencePreviewMesh", overrideMat, shadows: false));
        return root;
    }

    private static void EmitFenceChain(
        List<Vector2> pts,
        IReadOnlyList<(Vector2 A, Vector2 B, float HalfWidth, NetworkKind Kind)> roadSegments,
        Func<Vector2, float> heightAt,
        SurfaceTool stPanel,
        SurfaceTool stCurb,
        SurfaceTool stMetal,
        SurfaceTool stAo,
        ref bool hasPanel,
        ref bool hasCurb,
        ref bool hasMetal,
        ref bool hasAo)
    {
        if (pts.Count < 2) return;

        float accumU = 0f;
        const float curbW = 0.22f;
        const float curbBot = -0.45f;
        const float curbTop = 0.35f;
        const float fenceTop = 2.65f;
        const float barbTop = 3.12f;
        const float barbOut = 0.42f;

        for (int i = 0; i < pts.Count - 1; i++)
        {
            Vector2 a = pts[i];
            Vector2 b = pts[i + 1];
            float segLen = a.DistanceTo(b);
            if (segLen < 0.4f) continue;

            // Skip fence spans inside a road crossing where checkpoint_gate sits
            if (IsInsideRoadCrossing(a, b, roadSegments))
                continue;

            Vector2 dir = (b - a) / segLen;
            Vector2 right = new(-dir.Y, dir.X);
            float ya = heightAt(a);
            float yb = heightAt(b);

            float u0 = accumU / 3.0f;
            float u1 = (accumU + segLen) / 3.0f;
            accumU += segLen;

            // Concrete foundation curb (left side, right side, top cap)
            Vector3 alBot = new(a.X - right.X * curbW, ya + curbBot, a.Y - right.Y * curbW);
            Vector3 arBot = new(a.X + right.X * curbW, ya + curbBot, a.Y + right.Y * curbW);
            Vector3 alTop = new(a.X - right.X * curbW, ya + curbTop, a.Y - right.Y * curbW);
            Vector3 arTop = new(a.X + right.X * curbW, ya + curbTop, a.Y + right.Y * curbW);

            Vector3 blBot = new(b.X - right.X * curbW, yb + curbBot, b.Y - right.Y * curbW);
            Vector3 brBot = new(b.X + right.X * curbW, yb + curbBot, b.Y + right.Y * curbW);
            Vector3 blTop = new(b.X - right.X * curbW, yb + curbTop, b.Y - right.Y * curbW);
            Vector3 brTop = new(b.X + right.X * curbW, yb + curbTop, b.Y + right.Y * curbW);

            AddQuad(stCurb, alBot, blBot, blTop, alTop, u0, 0f, u1, 1f);
            AddQuad(stCurb, brBot, arBot, arTop, brTop, u0, 0f, u1, 1f);
            AddQuad(stCurb, alTop, blTop, brTop, arTop, u0, 0f, u1, 1f);
            hasCurb = true;

            // Soft Contact AO skirt on both sides of the fence curb (works on grass AND foundation pads)
            if (stAo != null)
            {
                const float aoOuter = 1.05f;
                const float aoLift = 0.055f;
                Vector2 alOut2 = a - right * aoOuter;
                Vector2 arOut2 = a + right * aoOuter;
                Vector2 blOut2 = b - right * aoOuter;
                Vector2 brOut2 = b + right * aoOuter;
                Vector3 alIn = new(a.X - right.X * curbW, ya + aoLift, a.Y - right.Y * curbW);
                Vector3 arIn = new(a.X + right.X * curbW, ya + aoLift, a.Y + right.Y * curbW);
                Vector3 blIn = new(b.X - right.X * curbW, yb + aoLift, b.Y - right.Y * curbW);
                Vector3 brIn = new(b.X + right.X * curbW, yb + aoLift, b.Y + right.Y * curbW);
                Vector3 alOut = new(alOut2.X, heightAt(alOut2) + aoLift, alOut2.Y);
                Vector3 arOut = new(arOut2.X, heightAt(arOut2) + aoLift, arOut2.Y);
                Vector3 blOut = new(blOut2.X, heightAt(blOut2) + aoLift, blOut2.Y);
                Vector3 brOut = new(brOut2.X, heightAt(brOut2) + aoLift, brOut2.Y);
                AddAoQuad(stAo, alIn, blIn, blOut, alOut, 0.42f);
                AddAoQuad(stAo, brIn, arIn, arOut, brOut, 0.42f);
                hasAo = true;
            }

            // Welded chain-link panel following exact terrain slope
            Vector3 paBot = new(a.X, ya + curbTop, a.Y);
            Vector3 pbBot = new(b.X, yb + curbTop, b.Y);
            Vector3 paTop = new(a.X, ya + fenceTop, a.Y);
            Vector3 pbTop = new(b.X, yb + fenceTop, b.Y);
            AddQuad(stPanel, paBot, pbBot, pbTop, paTop, u0, 0f, u1, 1f);

            // Angled barbed-wire top skirt (outward overhang)
            Vector3 paBarb = new(a.X + right.X * barbOut, ya + barbTop, a.Y + right.Y * barbOut);
            Vector3 pbBarb = new(b.X + right.X * barbOut, yb + barbTop, b.Y + right.Y * barbOut);
            AddQuad(stPanel, paTop, pbTop, pbBarb, paBarb, u0, 0f, u1, 0.35f);
            hasPanel = true;

            // Top rail bar
            EmitBeam(stMetal, paTop, pbTop, 0.055f);
            EmitBeam(stMetal, paBarb, pbBarb, 0.04f);

            // Vertical steel post at station a (and final station b)
            EmitVerticalPost(stMetal, a, ya + curbBot, ya + fenceTop, 0.075f);
            if (i == pts.Count - 2)
                EmitVerticalPost(stMetal, b, yb + curbBot, yb + fenceTop, 0.075f);
            hasMetal = true;
        }
    }

    private static bool IsInsideRoadCrossing(
        Vector2 a,
        Vector2 b,
        IReadOnlyList<(Vector2 A, Vector2 B, float HalfWidth, NetworkKind Kind)> roadSegments)
    {
        if (roadSegments == null || roadSegments.Count == 0) return false;
        Vector2 mid = (a + b) * 0.5f;
        for (int i = 0; i < roadSegments.Count; i++)
        {
            var rs = roadSegments[i];
            Vector2 ab = rs.B - rs.A;
            float lenSq = ab.LengthSquared();
            if (lenSq < 1e-4f) continue;
            float t = Mathf.Clamp((mid - rs.A).Dot(ab) / lenSq, 0f, 1f);
            Vector2 proj = rs.A + ab * t;
            if (mid.DistanceTo(proj) <= rs.HalfWidth + 2.5f)
                return true;
        }
        return false;
    }

    // =========================================================================
    // 2. Pole-Matched Catenary Power Wires (Distribution vs HV Transmission)
    // =========================================================================

    private enum PowerNodeKind { DistPole, HvPylon, Substation, Generator }

    public static Node3D BuildPowerWiresNode(
        IReadOnlyList<NetworkPolylineSpec> networks,
        Func<Vector2, float> heightAt,
        IReadOnlyList<PlacedBuildingSpec> buildings = null)
    {
        var root = new Node3D { Name = "PowerCatenaryWires" };
        if (networks == null || heightAt == null) return root;

        var stWire = new SurfaceTool();
        stWire.Begin(Mesh.PrimitiveType.Triangles);
        bool hasWires = false;

        var stBalls = new SurfaceTool();
        stBalls.Begin(Mesh.PrimitiveType.Triangles);
        bool hasBalls = false;

        // Resolve actual structure kind and rotated local axes (ax, az) at a world XZ point
        (PowerNodeKind kind, Vector2 ax, Vector2 az, Vector2 originXZ) ResolveNodeAt(Vector2 pt, bool defaultHv, Vector2 fallbackRight)
        {
            Vector2 fallbackFwd = new(fallbackRight.Y, -fallbackRight.X);
            if (buildings != null)
            {
                PlacedBuildingSpec best = null;
                float bestD = 8.5f;
                for (int i = 0; i < buildings.Count; i++)
                {
                    var b = buildings[i];
                    if (b == null) continue;
                    string id = IslandAssetCatalog.Resolve(b.AssetPath).Id;
                    if (!id.Contains("power_", StringComparison.OrdinalIgnoreCase))
                        continue;
                    float d = new Vector2(b.Position.X, b.Position.Z).DistanceTo(pt);
                    if (d < bestD) { bestD = d; best = b; }
                }
                if (best != null)
                {
                    string id = IslandAssetCatalog.Resolve(best.AssetPath).Id;
                    TerrainGrader.LocalAxesXZ(best.YawDeg, out Vector2 ax, out Vector2 az);
                    Vector2 bPos = new(best.Position.X, best.Position.Z);
                    if (id.Contains("substation", StringComparison.OrdinalIgnoreCase))
                        return (PowerNodeKind.Substation, ax, az, bPos);
                    if (id.Contains("hv", StringComparison.OrdinalIgnoreCase))
                        return (PowerNodeKind.HvPylon, ax, az, bPos);
                    return (PowerNodeKind.DistPole, ax, az, bPos);
                }
            }
            return (defaultHv ? PowerNodeKind.HvPylon : PowerNodeKind.DistPole, fallbackRight, fallbackFwd, pt);
        }

        static List<Vector3> GetHardpoints(Vector2 posXZ, float y, Vector2 crossAxis, Vector2 fwdAxis, PowerNodeKind kind, out Vector3? peakPoint)
        {
            peakPoint = null;
            var pts = new List<Vector3>();
            switch (kind)
            {
                case PowerNodeKind.HvPylon:
                    // Measured power_tower_hv.gltf crossarm tiers (Frag_Tower_Upper Y[13.55..28.32], X[-5.74..5.74])
                    pts.Add(new Vector3(posXZ.X - crossAxis.X * 4.4f, y + 18.0f, posXZ.Y - crossAxis.Y * 4.4f));
                    pts.Add(new Vector3(posXZ.X - crossAxis.X * 5.2f, y + 22.2f, posXZ.Y - crossAxis.Y * 5.2f));
                    pts.Add(new Vector3(posXZ.X - crossAxis.X * 3.8f, y + 25.4f, posXZ.Y - crossAxis.Y * 3.8f));
                    pts.Add(new Vector3(posXZ.X + crossAxis.X * 3.8f, y + 25.4f, posXZ.Y + crossAxis.Y * 3.8f));
                    pts.Add(new Vector3(posXZ.X + crossAxis.X * 5.2f, y + 22.2f, posXZ.Y + crossAxis.Y * 5.2f));
                    pts.Add(new Vector3(posXZ.X + crossAxis.X * 4.4f, y + 18.0f, posXZ.Y + crossAxis.Y * 4.4f));
                    peakPoint = new Vector3(posXZ.X, y + 28.2f, posXZ.Y);
                    break;
                case PowerNodeKind.Substation:
                    // Exact measured power_substation_small.gltf gantry insulators:
                    // Frag_Gantry sits at local X[-5.40..1.80] (center -1.80), Z[-3.48..-0.76] (center -2.12), Y[0.15..6.15]
                    Vector2 gantryCenter = posXZ + crossAxis * -1.80f + fwdAxis * -2.12f;
                    pts.Add(new Vector3(gantryCenter.X - crossAxis.X * 2.15f, y + 5.75f, gantryCenter.Y - crossAxis.Y * 2.15f));
                    pts.Add(new Vector3(gantryCenter.X, y + 5.75f, gantryCenter.Y));
                    pts.Add(new Vector3(gantryCenter.X + crossAxis.X * 2.15f, y + 5.75f, gantryCenter.Y + crossAxis.Y * 2.15f));
                    break;
                default: // DistPole — measured power_pole_dist.gltf top crossarm ceramic insulators (Y=11.25m, X=±1.38m)
                    pts.Add(new Vector3(posXZ.X - crossAxis.X * 1.38f, y + 11.25f, posXZ.Y - crossAxis.Y * 1.38f));
                    pts.Add(new Vector3(posXZ.X, y + 11.30f, posXZ.Y));
                    pts.Add(new Vector3(posXZ.X + crossAxis.X * 1.38f, y + 11.25f, posXZ.Y + crossAxis.Y * 1.38f));
                    break;
            }
            return pts;
        }

        foreach (var net in networks)
        {
            if (net == null || net.Kind != NetworkKind.PowerLine || net.Points == null || net.Points.Count < 2)
                continue;

            bool hv = net.UseHvTowers;
            float maxSpan = hv ? NetworkBuilder.MaxPowerHvSpanM : NetworkBuilder.MaxPowerDistSpanM;

            for (int seg = 0; seg < net.Points.Count - 1; seg++)
            {
                Vector3 pa = net.Points[seg];
                Vector3 pb = net.Points[seg + 1];
                Vector2 a2 = new(pa.X, pa.Z);
                Vector2 b2 = new(pb.X, pb.Z);
                float dist = a2.DistanceTo(b2);
                if (dist < 3f) continue;

                int spans = net.WiresOnly ? 1 : Math.Max(1, (int)MathF.Ceiling((dist - 0.5f) / maxSpan));
                Vector2 dir = (b2 - a2) / dist;
                Vector2 right = new(-dir.Y, dir.X);

                for (int s = 0; s < spans; s++)
                {
                    Vector2 p0 = a2.Lerp(b2, s / (float)spans);
                    Vector2 p1 = a2.Lerp(b2, (s + 1) / (float)spans);
                    float y0 = heightAt(p0);
                    float y1 = heightAt(p1);
                    float spanLen = p0.DistanceTo(p1);

                    var (kindA, axisA, fwdA, orgA) = ResolveNodeAt(p0, hv, right);
                    var (kindB, axisB, fwdB, orgB) = ResolveNodeAt(p1, hv, right);

                    // Keep crossarm axes aligned in the same hemisphere so wires NEVER twist into an X at any angle!
                    Vector2 pairAxisA = axisA;
                    Vector2 pairAxisB = axisA.Dot(axisB) < 0f ? -axisB : axisB;

                    var hpA = GetHardpoints(orgA, heightAt(orgA), pairAxisA, fwdA, kindA, out Vector3? peakA);
                    var hpB = GetHardpoints(orgB, heightAt(orgB), pairAxisB, fwdB, kindB, out Vector3? peakB);

                    bool isHvSpan = kindA == PowerNodeKind.HvPylon || kindB == PowerNodeKind.HvPylon;
                    float sag = isHvSpan ? MathF.Min(spanLen * 0.030f, 3.0f) : MathF.Min(spanLen * 0.024f, 1.35f);
                    float cableR = isHvSpan ? 0.062f : 0.045f;
                    int segs = isHvSpan ? 10 : 8;

                    int count = Math.Max(hpA.Count, hpB.Count);
                    for (int c = 0; c < count; c++)
                    {
                        // Map indices proportionally when pairing 6-conductor HV pylon to 3-bushing Substation
                        int idxA = hpA.Count == count ? c : (int)MathF.Round(c * (hpA.Count - 1) / (float)Math.Max(1, count - 1));
                        int idxB = hpB.Count == count ? c : (int)MathF.Round(c * (hpB.Count - 1) / (float)Math.Max(1, count - 1));
                        EmitCatenaryCable(stWire, hpA[idxA], hpB[idxB], sag, radius: cableR, segs: segs);
                        hasWires = true;
                    }

                    // Top shield wire + aviation marker balls between two HV pylons
                    if (peakA.HasValue && peakB.HasValue)
                    {
                        EmitCatenaryCable(stWire, peakA.Value, peakB.Value, sag * 0.65f, radius: 0.045f, segs: 10);
                        hasWires = true;
                        if (spanLen >= 28f)
                        {
                            foreach (float bt in new[] { 0.33f, 0.67f })
                            {
                                Vector3 bp = peakA.Value.Lerp(peakB.Value, bt);
                                bp.Y -= 4f * bt * (1f - bt) * (sag * 0.65f);
                                EmitMarkerOctahedron(stBalls, bp, 0.34f);
                                hasBalls = true;
                            }
                        }
                    }
                }
            }
        }

        if (hasWires)
            root.AddChild(FinalizeMesh(stWire, "PowerConductors", GetWireMaterial(), shadows: false));
        if (hasBalls)
            root.AddChild(FinalizeMesh(stBalls, "AviationMarkerBalls", GetMarkerBallMaterial(), shadows: false));

        return root;
    }

    private static void EmitCatenaryCable(SurfaceTool st, Vector3 a, Vector3 b, float sag, float radius, int segs)
    {
        Vector3 prev = a;
        for (int i = 1; i <= segs; i++)
        {
            float t = i / (float)segs;
            Vector3 curr = a.Lerp(b, t);
            curr.Y -= 4f * t * (1f - t) * sag;
            EmitBeam(st, prev, curr, radius);
            prev = curr;
        }
    }

    private static void EmitMarkerOctahedron(SurfaceTool st, Vector3 c, float r)
    {
        Vector3 top = c + new Vector3(0, r, 0);
        Vector3 bot = c + new Vector3(0, -r, 0);
        Vector3 px = c + new Vector3(r, 0, 0);
        Vector3 nx = c + new Vector3(-r, 0, 0);
        Vector3 pz = c + new Vector3(0, 0, r);
        Vector3 nz = c + new Vector3(0, 0, -r);

        void Tri(Vector3 v0, Vector3 v1, Vector3 v2)
        {
            st.SetUV(Vector2.Zero); st.AddVertex(v0);
            st.SetUV(Vector2.Right); st.AddVertex(v1);
            st.SetUV(Vector2.One); st.AddVertex(v2);
        }

        Tri(top, px, pz); Tri(top, pz, nx); Tri(top, nx, nz); Tri(top, nz, px);
        Tri(bot, pz, px); Tri(bot, nx, pz); Tri(bot, nz, nx); Tri(bot, px, nz);
    }

    // =========================================================================
    // 3. Feathered Gravel Apron + Foundation Contact AO Under Buildings
    // =========================================================================

    /// <summary>
    /// Hides wide attached ground-apron slabs (<c>Foundation_Base</c>) on buildings whose walls
    /// extend down below Y=0 so players can lay custom foundation surfaces underneath without
    /// overlapping slabs or floating walls. Preserves structural footings on pylons, poles, and pads.
    /// </summary>
    public static void StripBuiltInGroundSlab(Node3D buildingNode, string assetId)
    {
        if (buildingNode == null || string.IsNullOrWhiteSpace(assetId)) return;
        bool shouldStrip = assetId.Contains("warehouse", StringComparison.OrdinalIgnoreCase)
            || assetId.Contains("hangar", StringComparison.OrdinalIgnoreCase)
            || assetId.Contains("barracks", StringComparison.OrdinalIgnoreCase)
            || assetId.Contains("military_hq", StringComparison.OrdinalIgnoreCase)
            || assetId.Contains("ammo_igloo", StringComparison.OrdinalIgnoreCase)
            || assetId.Contains("atc_tower", StringComparison.OrdinalIgnoreCase)
            || assetId.Contains("coastal_house", StringComparison.OrdinalIgnoreCase);
        if (!shouldStrip) return;

        void Walk(Node n)
        {
            if (n is MeshInstance3D mi && mi.Name.ToString().StartsWith("Foundation_Base", StringComparison.OrdinalIgnoreCase))
                mi.Visible = false;
            foreach (Node ch in n.GetChildren())
                Walk(ch);
        }
        Walk(buildingNode);
    }

    public static MeshInstance3D BuildBuildingGravelAoApron(
        Vector2 centerXZ,
        Vector2 footprintSize,
        float yawDeg,
        Func<Vector2, float> heightAt,
        bool frontEntranceOnly = false,
        IReadOnlyList<SurfacePadSpec> surfacePads = null)
    {
        if (heightAt == null) return null;

        TerrainGrader.LocalAxesXZ(yawDeg, out Vector2 ax, out Vector2 az);
        Vector2 apronCenter = centerXZ;
        float hx, hz;
        if (frontEntranceOnly)
        {
            // Earth-bermed bunkers (ammo igloo): place gravel/AO only in front of the blast door
            // so the grassy earth berm sides and rear blend naturally into the island grass.
            hx = footprintSize.X * 0.48f + 2.5f;
            hz = footprintSize.Y * 0.30f + 2.5f;
            apronCenter = centerXZ - az * (footprintSize.Y * 0.48f);
        }
        else
        {
            float margin = Mathf.Clamp(MathF.Max(footprintSize.X, footprintSize.Y) * 0.25f, 3.2f, 7.5f);
            hx = footprintSize.X * 0.5f + margin;
            hz = footprintSize.Y * 0.5f + margin;
        }

        // Subdivide into a 6x6 grid so the apron conforms cleanly to the terrain pad
        const int grid = 6;
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        var verts = new Vector3[(grid + 1) * (grid + 1)];
        var uvs = new Vector2[(grid + 1) * (grid + 1)];

        for (int gz = 0; gz <= grid; gz++)
        {
            float tz = gz / (float)grid;
            float lz = Mathf.Lerp(-hz, hz, tz);
            for (int gx = 0; gx <= grid; gx++)
            {
                float tx = gx / (float)grid;
                float lx = Mathf.Lerp(-hx, hx, tx);
                Vector2 wp = apronCenter + ax * lx + az * lz;
                float wy = heightAt(wp) + 0.025f;
                int idx = gz * (grid + 1) + gx;
                verts[idx] = new Vector3(wp.X, wy, wp.Y);
                uvs[idx] = new Vector2(tx, tz);
            }
        }

        bool hasAnyQuad = false;
        for (int gz = 0; gz < grid; gz++)
        {
            for (int gx = 0; gx < grid; gx++)
            {
                int i00 = gz * (grid + 1) + gx;
                int i10 = i00 + 1;
                int i01 = i00 + (grid + 1);
                int i11 = i01 + 1;

                // Automatically omit gravel cells wherever a player foundation surface pad sits underneath!
                if (surfacePads != null && surfacePads.Count > 0)
                {
                    Vector3 mid = (verts[i00] + verts[i10] + verts[i01] + verts[i11]) * 0.25f;
                    if (SurfacePadMeshBuilder.IsPointCoveredBySurfacePad(new Vector2(mid.X, mid.Z), surfacePads))
                        continue;
                }

                st.SetUV(uvs[i00]); st.AddVertex(verts[i00]);
                st.SetUV(uvs[i10]); st.AddVertex(verts[i10]);
                st.SetUV(uvs[i11]); st.AddVertex(verts[i11]);

                st.SetUV(uvs[i00]); st.AddVertex(verts[i00]);
                st.SetUV(uvs[i11]); st.AddVertex(verts[i11]);
                st.SetUV(uvs[i01]); st.AddVertex(verts[i01]);
                hasAnyQuad = true;
            }
        }

        if (!hasAnyQuad) return null;
        return FinalizeMesh(st, "BuildingGravelAoApron", GetGravelAoMaterial(), shadows: false);
    }

    /// <summary>
    /// Builds a pure Contact Ambient Occlusion grounding shadow right around a building or pole's base
    /// so structures cast soft wall-to-ground AO on BOTH foundation surface pads AND bare terrain.
    /// </summary>
    public static MeshInstance3D BuildBuildingContactAoOnly(
        Vector2 centerXZ,
        Vector2 footprintSize,
        float yawDeg,
        Func<Vector2, float> heightAt,
        bool onSurfacePad)
    {
        if (heightAt == null) return null;

        float margin = Mathf.Clamp(MathF.Max(footprintSize.X, footprintSize.Y) * 0.14f, 1.2f, 3.2f);
        float hx = MathF.Max(footprintSize.X * 0.5f, 0.8f) + margin;
        float hz = MathF.Max(footprintSize.Y * 0.5f, 0.8f) + margin;
        TerrainGrader.LocalAxesXZ(yawDeg, out Vector2 ax, out Vector2 az);
        float lift = onSurfacePad ? (SurfacePadMeshBuilder.SurfaceLiftM + 0.025f) : 0.032f;

        const int grid = 4;
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        var verts = new Vector3[(grid + 1) * (grid + 1)];
        var uvs = new Vector2[(grid + 1) * (grid + 1)];
        for (int gz = 0; gz <= grid; gz++)
        {
            float tz = gz / (float)grid;
            float lz = Mathf.Lerp(-hz, hz, tz);
            for (int gx = 0; gx <= grid; gx++)
            {
                float tx = gx / (float)grid;
                float lx = Mathf.Lerp(-hx, hx, tx);
                Vector2 wp = centerXZ + ax * lx + az * lz;
                verts[gz * (grid + 1) + gx] = new Vector3(wp.X, heightAt(wp) + lift, wp.Y);
                uvs[gz * (grid + 1) + gx] = new Vector2(tx, tz);
            }
        }
        for (int gz = 0; gz < grid; gz++)
        for (int gx = 0; gx < grid; gx++)
        {
            int i00 = gz * (grid + 1) + gx, i10 = i00 + 1, i01 = i00 + (grid + 1), i11 = i01 + 1;
            st.SetUV(uvs[i00]); st.AddVertex(verts[i00]);
            st.SetUV(uvs[i10]); st.AddVertex(verts[i10]);
            st.SetUV(uvs[i11]); st.AddVertex(verts[i11]);
            st.SetUV(uvs[i00]); st.AddVertex(verts[i00]);
            st.SetUV(uvs[i11]); st.AddVertex(verts[i11]);
            st.SetUV(uvs[i01]); st.AddVertex(verts[i01]);
        }

        return FinalizeMesh(st, "BuildingContactAo", GetContactAoOnlyMaterial(), shadows: false);
    }

    private static Material GetContactAoOnlyMaterial()
    {
        if (_contactAoOnlyMat != null) return _contactAoOnlyMat;
        const int s = 128;
        var img = Image.CreateEmpty(s, s, true, Image.Format.Rgba8);
        for (int y = 0; y < s; y++)
        {
            float dy = MathF.Abs(y / (float)(s - 1) - 0.5f) * 2f;
            for (int x = 0; x < s; x++)
            {
                float dx = MathF.Abs(x / (float)(s - 1) - 0.5f) * 2f;
                float bx = MathF.Max(dx - 0.62f, 0f);
                float bz = MathF.Max(dy - 0.62f, 0f);
                float edgeD = MathF.Sqrt(bx * bx + bz * bz) / 0.38f;
                float a = (1f - Mathf.SmoothStep(0.0f, 0.95f, edgeD)) * 0.44f;
                img.SetPixel(x, y, new Color(0.02f, 0.02f, 0.03f, a));
            }
        }
        img.GenerateMipmaps();
        var tex = ImageTexture.CreateFromImage(img);
        _gravelShader ??= GD.Load<Shader>("res://world/editor/gravel_apron.gdshader");
        if (_gravelShader != null)
        {
            var sm = new ShaderMaterial { Shader = _gravelShader, RenderPriority = 1 };
            sm.SetShaderParameter("albedo_tex", tex);
            sm.SetShaderParameter("roughness_val", 0.98f);
            sm.SetShaderParameter("depth_bias_m", 0.12f);
            _contactAoOnlyMat = sm;
        }
        else
        {
            _contactAoOnlyMat = new StandardMaterial3D
            {
                AlbedoTexture = tex,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled,
                RenderPriority = 1,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            };
        }
        return _contactAoOnlyMat;
    }

    // =========================================================================
    // Low-Level Geometry & Procedural Materials
    // =========================================================================

    private static void EmitBeam(SurfaceTool st, Vector3 a, Vector3 b, float r)
    {
        Vector3 d = b - a;
        if (d.LengthSquared() < 1e-6f) return;
        Vector3 dir = d.Normalized();
        Vector3 side = dir.Cross(Vector3.Up);
        if (side.LengthSquared() < 1e-4f) side = Vector3.Right;
        side = side.Normalized() * r;
        Vector3 up = side.Cross(dir).Normalized() * r;

        // Crossed ribbon quad (visible from every angle, super low poly)
        AddQuad(st, a - side, b - side, b + side, a + side, 0, 0, 1, 1);
        AddQuad(st, a - up, b - up, b + up, a + up, 0, 0, 1, 1);
    }

    private static void EmitVerticalPost(SurfaceTool st, Vector2 xz, float yBot, float yTop, float r)
    {
        Vector3 a = new(xz.X - r, yBot, xz.Y);
        Vector3 b = new(xz.X + r, yBot, xz.Y);
        Vector3 c = new(xz.X + r, yTop, xz.Y);
        Vector3 d = new(xz.X - r, yTop, xz.Y);
        AddQuad(st, a, b, c, d, 0, 0, 1, 1);

        Vector3 e = new(xz.X, yBot, xz.Y - r);
        Vector3 f = new(xz.X, yBot, xz.Y + r);
        Vector3 g = new(xz.X, yTop, xz.Y + r);
        Vector3 h = new(xz.X, yTop, xz.Y - r);
        AddQuad(st, e, f, g, h, 0, 0, 1, 1);
    }

    private static void AddQuad(SurfaceTool st, Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float u0, float v0, float u1, float v1)
    {
        st.SetUV(new Vector2(u0, v0)); st.AddVertex(p0);
        st.SetUV(new Vector2(u1, v0)); st.AddVertex(p1);
        st.SetUV(new Vector2(u1, v1)); st.AddVertex(p2);

        st.SetUV(new Vector2(u0, v0)); st.AddVertex(p0);
        st.SetUV(new Vector2(u1, v1)); st.AddVertex(p2);
        st.SetUV(new Vector2(u0, v1)); st.AddVertex(p3);
    }

    private static MeshInstance3D FinalizeMesh(SurfaceTool st, string name, Material mat, bool shadows)
    {
        st.GenerateNormals();
        return new MeshInstance3D
        {
            Name = name,
            Mesh = st.Commit(),
            MaterialOverride = mat,
            CastShadow = shadows ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off,
        };
    }

    private static StandardMaterial3D GetFencePanelMaterial()
    {
        if (_fenceMeshMat != null) return _fenceMeshMat;
        const int s = 128;
        var img = Image.CreateEmpty(s, s, true, Image.Format.Rgba8);
        for (int y = 0; y < s; y++)
        for (int x = 0; x < s; x++)
        {
            int d1 = (x + y) % 16;
            int d2 = (x - y + s * 4) % 16;
            bool wire = d1 <= 1 || d2 <= 1;
            img.SetPixel(x, y, wire ? new Color(0.56f, 0.60f, 0.62f, 0.92f) : new Color(0.25f, 0.28f, 0.30f, 0.08f));
        }
        img.GenerateMipmaps();
        _fenceMeshMat = new StandardMaterial3D
        {
            AlbedoTexture = ImageTexture.CreateFromImage(img),
            Transparency = BaseMaterial3D.TransparencyEnum.AlphaScissor,
            AlphaScissorThreshold = 0.35f,
            Metallic = 0.55f,
            Roughness = 0.48f,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        };
        return _fenceMeshMat;
    }

    private static StandardMaterial3D GetFenceMetalMaterial()
    {
        return _fenceMetalMat ??= new StandardMaterial3D
        {
            AlbedoColor = new Color(0.46f, 0.50f, 0.53f, 1f),
            Metallic = 0.65f,
            Roughness = 0.42f,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        };
    }

    private static StandardMaterial3D GetFenceCurbMaterial()
    {
        return _fenceCurbMat ??= new StandardMaterial3D
        {
            AlbedoColor = new Color(0.42f, 0.43f, 0.41f, 1f),
            Roughness = 0.92f,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        };
    }

    private static StandardMaterial3D GetWireMaterial()
    {
        return _wireMat ??= new StandardMaterial3D
        {
            AlbedoColor = new Color(0.11f, 0.12f, 0.13f, 1f),
            Roughness = 0.72f,
            Metallic = 0.35f,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        };
    }

    private static StandardMaterial3D GetMarkerBallMaterial()
    {
        return _markerBallMat ??= new StandardMaterial3D
        {
            AlbedoColor = new Color(0.95f, 0.38f, 0.08f, 1f),
            Roughness = 0.45f,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        };
    }

    private static StandardMaterial3D GetFenceAoMaterial()
    {
        return _fenceAoMat ??= new StandardMaterial3D
        {
            AlbedoColor = Colors.White,
            VertexColorUseAsAlbedo = true,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            RenderPriority = 1,
        };
    }

    private static void AddAoQuad(SurfaceTool st, Vector3 inA, Vector3 inB, Vector3 outB, Vector3 outA, float innerAlpha)
    {
        Color cIn = new(0f, 0f, 0f, innerAlpha);
        Color cOut = new(0f, 0f, 0f, 0f);
        st.SetColor(cIn); st.AddVertex(inA);
        st.SetColor(cIn); st.AddVertex(inB);
        st.SetColor(cOut); st.AddVertex(outB);

        st.SetColor(cIn); st.AddVertex(inA);
        st.SetColor(cOut); st.AddVertex(outB);
        st.SetColor(cOut); st.AddVertex(outA);
    }

    private static Material GetGravelAoMaterial()
    {
        if (_gravelAoMat != null) return _gravelAoMat;
        const int s = 256;
        var img = Image.CreateEmpty(s, s, true, Image.Format.Rgba8);

        for (int y = 0; y < s; y++)
        {
            float v = y / (float)(s - 1);
            float dy = MathF.Abs(v - 0.5f) * 2f; // 0 at center, 1 at outer apron edge
            for (int x = 0; x < s; x++)
            {
                float u = x / (float)(s - 1);
                float dx = MathF.Abs(u - 0.5f) * 2f;

                float bx = MathF.Max(dx - 0.52f, 0f);
                float bz = MathF.Max(dy - 0.52f, 0f);
                float edgeD = MathF.Sqrt(bx * bx + bz * bz) / 0.48f;

                float macro = ValueNoise(u * 9f, v * 9f) * 0.65f + ValueNoise(u * 23f, v * 23f) * 0.35f;
                float fine = ((Hash2D((uint)x, (uint)y) & 255) / 255f - 0.5f) * 0.11f;

                float noisyEdge = edgeD + (macro - 0.5f) * 0.24f;
                float alpha = 1f - Mathf.SmoothStep(0.52f, 0.96f, noisyEdge);

                float ao = Mathf.Lerp(0.46f, 1.0f, Mathf.SmoothStep(0.05f, 0.42f, edgeD));

                float r = (0.31f + fine + (macro - 0.5f) * 0.06f) * ao;
                float g = (0.28f + fine + (macro - 0.5f) * 0.05f) * ao;
                float b = (0.23f + fine * 0.85f + (macro - 0.5f) * 0.04f) * ao;

                img.SetPixel(x, y, new Color(Mathf.Clamp(r, 0f, 1f), Mathf.Clamp(g, 0f, 1f), Mathf.Clamp(b, 0f, 1f), Mathf.Clamp(alpha * 0.88f, 0f, 1f)));
            }
        }
        img.GenerateMipmaps();
        var tex = ImageTexture.CreateFromImage(img);
        _gravelShader ??= GD.Load<Shader>("res://world/editor/gravel_apron.gdshader");
        if (_gravelShader != null)
        {
            var sm = new ShaderMaterial { Shader = _gravelShader, RenderPriority = -1 };
            sm.SetShaderParameter("albedo_tex", tex);
            sm.SetShaderParameter("roughness_val", 0.95f);
            sm.SetShaderParameter("depth_bias_m", 0.08f);
            _gravelAoMat = sm;
        }
        else
        {
            _gravelAoMat = new StandardMaterial3D
            {
                AlbedoTexture = tex,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                Roughness = 0.95f,
                DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled,
                RenderPriority = -1,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            };
        }
        return _gravelAoMat;
    }

    private static float ValueNoise(float x, float y)
    {
        int x0 = (int)MathF.Floor(x), y0 = (int)MathF.Floor(y);
        float fx = x - x0, fy = y - y0;
        fx = fx * fx * (3f - 2f * fx);
        fy = fy * fy * (3f - 2f * fy);
        float h00 = (Hash2D((uint)(x0 + 1000), (uint)(y0 + 1000)) & 1023) / 1023f;
        float h10 = (Hash2D((uint)(x0 + 1001), (uint)(y0 + 1000)) & 1023) / 1023f;
        float h01 = (Hash2D((uint)(x0 + 1000), (uint)(y0 + 1001)) & 1023) / 1023f;
        float h11 = (Hash2D((uint)(x0 + 1001), (uint)(y0 + 1001)) & 1023) / 1023f;
        return Mathf.Lerp(Mathf.Lerp(h00, h10, fx), Mathf.Lerp(h01, h11, fx), fy);
    }

    private static uint Hash2D(uint x, uint y)
    {
        uint h = x * 374761393u + y * 668265263u;
        h = (h ^ (h >> 13)) * 1274126177u;
        return h ^ (h >> 16);
    }
}
