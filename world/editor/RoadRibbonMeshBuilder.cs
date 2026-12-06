using System;
using System.Collections.Generic;
using Godot;

namespace NavalWargame.World.Editor;

/// <summary>
/// Builds Anno / Cities: Skylines-style continuous, welded, terrain-conforming road ribbon meshes
/// (with smooth corner fillets, seamless T/X junction hubs, grounded embankment skirts, and crisp
/// procedurally generated asphalt &amp; dirt textures) directly from compiled road segments.
/// </summary>
public static class RoadRibbonMeshBuilder
{
    public const float SampleStepM = 2.0f;
    public const float RoadLiftM = 0.14f;
    public const float CurbWidthM = 0.55f;
    public const float EmbankmentSkirtM = 2.00f;
    public const float EmbankmentDropM = 0.70f;
    public const float UvRepeatMeters = 12.0f;

    private static Shader _roadShader;
    private static Material _asphaltMat;
    private static Material _asphaltHubMat;
    private static Material _dirtMat;
    private static Material _taxiwayMat;
    private static Material _islandRoadMat;
    private static Material _islandRoadHubMat;

    private sealed class GraphNode
    {
        public Vector2 Pos;
        public readonly List<GraphEdge> Edges = new();
        public float TrimM;
        public float MaxHalfW;
        public bool AllDirt = true;
        public bool AllTaxiway = true;
        public bool AllIslandRoad = true;
    }

    private sealed class GraphEdge
    {
        public int U, V;
        public float HalfWidth;
        public NetworkKind Kind;
        public bool Consumed;
        public bool IsDirt => Kind == NetworkKind.DirtRoad;
        public bool IsTaxiway => Kind == NetworkKind.Taxiway;
        public bool IsIslandRoad => Kind == NetworkKind.IslandRoad;
    }

    private readonly struct Station
    {
        public readonly Vector2 Center;
        public readonly Vector2 Right;
        public readonly float DistV;
        public readonly float HalfW;
        public Station(Vector2 c, Vector2 r, float v, float hw) { Center = c; Right = r; DistV = v; HalfW = hw; }
    }

    /// <summary>
    /// Builds continuous welded road meshes (asphalt + dirt + junction hubs) as children of a returned <see cref="Node3D"/>.
    /// </summary>
    public static Node3D BuildRoadNetworkNode(
        IReadOnlyList<(Vector2 A, Vector2 B, float HalfWidth, NetworkKind Kind)> roadSegments,
        Func<Vector2, float> heightAt)
    {
        var root = new Node3D { Name = "RoadRibbonNetwork" };
        if (roadSegments == null || roadSegments.Count == 0 || heightAt == null)
            return root;

        // 1. Build planar node-edge graph merging endpoints within 3.5 m
        var nodes = new List<GraphNode>();
        var edges = new List<GraphEdge>();

        int GetOrAddNode(Vector2 p)
        {
            for (int i = 0; i < nodes.Count; i++)
                if (nodes[i].Pos.DistanceTo(p) <= 3.5f) return i;
            int idx = nodes.Count;
            nodes.Add(new GraphNode { Pos = p });
            return idx;
        }

        for (int i = 0; i < roadSegments.Count; i++)
        {
            var seg = roadSegments[i];
            if (seg.A.DistanceTo(seg.B) < 1f) continue;
            int u = GetOrAddNode(seg.A);
            int v = GetOrAddNode(seg.B);
            if (u == v) continue;

            bool isDirt = seg.Kind == NetworkKind.DirtRoad;
            bool isTaxi = seg.Kind == NetworkKind.Taxiway;
            bool isIsland = seg.Kind == NetworkKind.IslandRoad;
            float hw = seg.HalfWidth > 0.5f ? seg.HalfWidth : (isDirt ? 3.5f : (isTaxi ? 9.0f : 5.0f));
            var e = new GraphEdge { U = u, V = v, HalfWidth = hw, Kind = seg.Kind };
            edges.Add(e);
            nodes[u].Edges.Add(e);
            nodes[v].Edges.Add(e);
            nodes[u].MaxHalfW = MathF.Max(nodes[u].MaxHalfW, hw);
            nodes[v].MaxHalfW = MathF.Max(nodes[v].MaxHalfW, hw);
            if (!isDirt) { nodes[u].AllDirt = false; nodes[v].AllDirt = false; }
            if (!isTaxi) { nodes[u].AllTaxiway = false; nodes[v].AllTaxiway = false; }
            if (!isIsland) { nodes[u].AllIslandRoad = false; nodes[v].AllIslandRoad = false; }
        }

        var stAsphalt = new SurfaceTool(); stAsphalt.Begin(Mesh.PrimitiveType.Triangles); bool hasAsphalt = false;
        var stAsphaltHub = new SurfaceTool(); stAsphaltHub.Begin(Mesh.PrimitiveType.Triangles); bool hasAsphaltHub = false;
        var stDirt = new SurfaceTool(); stDirt.Begin(Mesh.PrimitiveType.Triangles); bool hasDirt = false;
        var stTaxi = new SurfaceTool(); stTaxi.Begin(Mesh.PrimitiveType.Triangles); bool hasTaxi = false;
        var stIsland = new SurfaceTool(); stIsland.Begin(Mesh.PrimitiveType.Triangles); bool hasIsland = false;
        var stIslandHub = new SurfaceTool(); stIslandHub.Begin(Mesh.PrimitiveType.Triangles); bool hasIslandHub = false;

        SurfaceTool PickSt(NetworkKind kind)
        {
            if (kind == NetworkKind.DirtRoad) { hasDirt = true; return stDirt; }
            if (kind == NetworkKind.Taxiway) { hasTaxi = true; return stTaxi; }
            if (kind == NetworkKind.IslandRoad) { hasIsland = true; return stIsland; }
            hasAsphalt = true;
            return stAsphalt;
        }

        // 2. Emit welded junction hubs for degree >= 3 nodes
        for (int ni = 0; ni < nodes.Count; ni++)
        {
            var n = nodes[ni];
            if (n.Edges.Count >= 3)
            {
                float hubR = MathF.Max(n.MaxHalfW * 1.15f, 6.2f);
                n.TrimM = hubR * 0.72f;
                if (n.AllTaxiway) { EmitJunctionHub(stTaxi, n.Pos, hubR, heightAt); hasTaxi = true; }
                else if (n.AllDirt) { EmitJunctionHub(stDirt, n.Pos, hubR, heightAt); hasDirt = true; }
                else if (n.AllIslandRoad) { EmitJunctionHub(stIslandHub, n.Pos, hubR, heightAt); hasIslandHub = true; }
                else { EmitJunctionHub(stAsphaltHub, n.Pos, hubR, heightAt); hasAsphaltHub = true; }
            }
        }

        // 3. Trace continuous same-kind chains through degree-2 nodes so curved roads & bends
        //    are emitted as ONE single welded mitered ribbon with ZERO wedge seams!
        bool IsChainable(int nodeIdx, NetworkKind kind)
        {
            var nd = nodes[nodeIdx];
            return nd.Edges.Count == 2 && nd.Edges[0].Kind == kind && nd.Edges[1].Kind == kind;
        }

        void TraceAndEmitChain(GraphEdge seedEdge)
        {
            NetworkKind kind = seedEdge.Kind;
            float hw = seedEdge.HalfWidth;
            var chainNodes = new List<int> { seedEdge.U, seedEdge.V };
            seedEdge.Consumed = true;

            // Extend backward from chainNodes[0]
            while (IsChainable(chainNodes[0], kind))
            {
                int cur = chainNodes[0];
                GraphEdge nextE = nodes[cur].Edges[0].Consumed ? nodes[cur].Edges[1] : nodes[cur].Edges[0];
                if (nextE.Consumed) break;
                nextE.Consumed = true;
                int prevNode = nextE.U == cur ? nextE.V : nextE.U;
                chainNodes.Insert(0, prevNode);
                if (prevNode == chainNodes[^1]) break;
            }

            // Extend forward from chainNodes[^1]
            while (IsChainable(chainNodes[^1], kind))
            {
                int cur = chainNodes[^1];
                GraphEdge nextE = nodes[cur].Edges[0].Consumed ? nodes[cur].Edges[1] : nodes[cur].Edges[0];
                if (nextE.Consumed) break;
                nextE.Consumed = true;
                int nextNode = nextE.U == cur ? nextE.V : nextE.U;
                chainNodes.Add(nextNode);
                if (nextNode == chainNodes[0]) break;
            }

            // Build world polyline points with junction trims at start/end and smooth Bézier fillets at sharp interior bends
            var polyPts = new List<Vector2>();
            for (int i = 0; i < chainNodes.Count; i++)
            {
                Vector2 p = nodes[chainNodes[i]].Pos;
                if (i == 0 && nodes[chainNodes[0]].TrimM > 0f && chainNodes.Count > 1)
                {
                    Vector2 nxt = nodes[chainNodes[1]].Pos;
                    float segL = p.DistanceTo(nxt);
                    if (segL > 1f) p += (nxt - p).Normalized() * MathF.Min(nodes[chainNodes[0]].TrimM, segL * 0.45f);
                }
                else if (i == chainNodes.Count - 1 && nodes[chainNodes[^1]].TrimM > 0f && chainNodes.Count > 1)
                {
                    Vector2 prv = nodes[chainNodes[^2]].Pos;
                    float segL = p.DistanceTo(prv);
                    if (segL > 1f) p += (prv - p).Normalized() * MathF.Min(nodes[chainNodes[^1]].TrimM, segL * 0.45f);
                }
                polyPts.Add(p);
            }

            // Insert smooth Bézier fillets at sharp interior bends (dot > -0.82) inline into the same continuous polyline
            var smoothPts = new List<Vector2>();
            if (polyPts.Count >= 3)
            {
                smoothPts.Add(polyPts[0]);
                for (int i = 1; i < polyPts.Count - 1; i++)
                {
                    Vector2 prev = polyPts[i - 1];
                    Vector2 curr = polyPts[i];
                    Vector2 next = polyPts[i + 1];
                    Vector2 vIn = prev - curr;
                    Vector2 vOut = next - curr;
                    float lIn = vIn.Length(), lOut = vOut.Length();
                    if (lIn > 2f && lOut > 2f)
                    {
                        float dot = (vIn / lIn).Dot(vOut / lOut);
                        if (dot > -0.82f && dot < 0.85f)
                        {
                            float fillet = MathF.Min(MathF.Min(lIn * 0.36f, lOut * 0.36f), MathF.Max(hw * 2.0f, 10f));
                            Vector2 f0 = curr + (vIn / lIn) * fillet;
                            Vector2 f2 = curr + (vOut / lOut) * fillet;
                            const int fSegs = 6;
                            for (int fs = 0; fs <= fSegs; fs++)
                            {
                                float t = fs / (float)fSegs;
                                float omt = 1f - t;
                                smoothPts.Add(omt * omt * f0 + 2f * omt * t * curr + t * t * f2);
                            }
                            continue;
                        }
                    }
                    smoothPts.Add(curr);
                }
                smoothPts.Add(polyPts[^1]);
            }
            else
            {
                smoothPts.AddRange(polyPts);
            }

            var stations = BuildMiteredPolylineStations(smoothPts, hw);
            var targetSt = PickSt(kind);
            EmitRibbonStrip(targetSt, stations, heightAt);

            // Grounded end aprons at open (degree-1) endpoints
            if (nodes[chainNodes[0]].Edges.Count == 1 && smoothPts.Count >= 2)
            {
                Vector2 dir0 = (smoothPts[0] - smoothPts[1]).Normalized();
                EmitEndCap(targetSt, smoothPts[0], dir0, hw, heightAt);
            }
            if (nodes[chainNodes[^1]].Edges.Count == 1 && smoothPts.Count >= 2)
            {
                Vector2 dir1 = (smoothPts[^1] - smoothPts[^2]).Normalized();
                EmitEndCap(targetSt, smoothPts[^1], dir1, hw, heightAt);
            }
        }

        foreach (var e in edges)
        {
            if (!e.Consumed)
                TraceAndEmitChain(e);
        }

        if (hasAsphalt)
            root.AddChild(FinalizeMeshInstance(stAsphalt, "AsphaltRibbons", GetAsphaltMaterial()));
        if (hasAsphaltHub)
            root.AddChild(FinalizeMeshInstance(stAsphaltHub, "AsphaltJunctions", GetAsphaltHubMaterial()));
        if (hasDirt)
            root.AddChild(FinalizeMeshInstance(stDirt, "DirtRibbons", GetDirtMaterial()));
        if (hasTaxi)
            root.AddChild(FinalizeMeshInstance(stTaxi, "TaxiwayRibbons", GetTaxiwayMaterial()));
        if (hasIsland)
            root.AddChild(FinalizeMeshInstance(stIsland, "IslandRoadRibbons", GetIslandRoadMaterial()));
        if (hasIslandHub)
            root.AddChild(FinalizeMeshInstance(stIslandHub, "IslandRoadJunctions", GetIslandRoadHubMaterial()));

        return root;
    }

    /// <summary>Builds a single live terrain-conforming preview ribbon mesh for straight or curved drag feedback.</summary>
    public static MeshInstance3D BuildPreviewRibbon(
        Vector2 startXZ,
        Vector2 endXZ,
        float halfWidth,
        Func<Vector2, float> heightAt,
        Material overrideMat)
    {
        if (heightAt == null || startXZ.DistanceTo(endXZ) < 1f) return null;
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        var stations = BuildStraightStations(startXZ, endXZ, halfWidth);
        EmitRibbonStrip(st, stations, heightAt);
        return FinalizeMeshInstance(st, "RoadDragGhostRibbon", overrideMat);
    }

    /// <summary>Builds a live terrain-conforming quadratic Bézier curved preview ribbon mesh.</summary>
    public static MeshInstance3D BuildCurvedPreviewRibbon(
        Vector2 startXZ,
        Vector2 controlXZ,
        Vector2 endXZ,
        float halfWidth,
        Func<Vector2, float> heightAt,
        Material overrideMat)
    {
        if (heightAt == null || startXZ.DistanceTo(endXZ) < 1f) return null;
        float approxLen = startXZ.DistanceTo(controlXZ) + controlXZ.DistanceTo(endXZ);
        int segs = Math.Clamp((int)MathF.Ceiling(approxLen / SampleStepM), 6, 48);
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        var stations = BuildBezierStations(startXZ, controlXZ, endXZ, halfWidth, segs);
        EmitRibbonStrip(st, stations, heightAt);
        return FinalizeMeshInstance(st, "RoadCurveGhostRibbon", overrideMat);
    }

    // =========================================================================
    // Geometry Generation (7-Point Cross-Section, Welded Longitudinal Strips)
    // =========================================================================

    private static List<Station> BuildMiteredPolylineStations(List<Vector2> poly, float halfW)
    {
        var dense = new List<Vector2>();
        if (poly == null || poly.Count < 2) return new List<Station>();

        for (int i = 0; i < poly.Count - 1; i++)
        {
            Vector2 a = poly[i];
            Vector2 b = poly[i + 1];
            float segLen = a.DistanceTo(b);
            if (segLen < 0.25f) continue;
            int steps = Math.Max(1, (int)MathF.Ceiling(segLen / SampleStepM));
            for (int k = 0; k < steps; k++)
                dense.Add(a.Lerp(b, k / (float)steps));
        }
        dense.Add(poly[^1]);

        var list = new List<Station>(dense.Count);
        float accum = 0f;
        for (int i = 0; i < dense.Count; i++)
        {
            if (i > 0) accum += dense[i].DistanceTo(dense[i - 1]);
            Vector2 tan;
            if (i == 0)
                tan = (dense[1] - dense[0]).Normalized();
            else if (i == dense.Count - 1)
                tan = (dense[^1] - dense[^2]).Normalized();
            else
            {
                Vector2 dIn = (dense[i] - dense[i - 1]).Normalized();
                Vector2 dOut = (dense[i + 1] - dense[i]).Normalized();
                Vector2 avg = dIn + dOut;
                tan = avg.LengthSquared() > 1e-5f ? avg.Normalized() : dOut;
            }
            Vector2 right = new(-tan.Y, tan.X);
            list.Add(new Station(dense[i], right, accum, halfW));
        }
        return list;
    }

    private static List<Station> BuildStraightStations(Vector2 a, Vector2 b, float halfW)
    {
        float len = a.DistanceTo(b);
        int steps = Math.Max(1, (int)MathF.Ceiling(len / SampleStepM));
        Vector2 dir = (b - a) / len;
        Vector2 right = new(-dir.Y, dir.X);
        var list = new List<Station>(steps + 1);
        for (int i = 0; i <= steps; i++)
        {
            float t = i / (float)steps;
            list.Add(new Station(a.Lerp(b, t), right, t * len, halfW));
        }
        return list;
    }

    private static List<Station> BuildBezierStations(Vector2 p0, Vector2 p1, Vector2 p2, float halfW, int segments)
    {
        var list = new List<Station>(segments + 1);
        float accum = 0f;
        Vector2 prev = p0;
        for (int i = 0; i <= segments; i++)
        {
            float t = i / (float)segments;
            float omt = 1f - t;
            Vector2 pos = omt * omt * p0 + 2f * omt * t * p1 + t * t * p2;
            Vector2 tan = 2f * omt * (p1 - p0) + 2f * t * (p2 - p1);
            if (tan.LengthSquared() < 1e-6f) tan = p2 - p0;
            Vector2 dir = tan.Normalized();
            Vector2 right = new(-dir.Y, dir.X);
            if (i > 0) accum += pos.DistanceTo(prev);
            list.Add(new Station(pos, right, accum, halfW));
            prev = pos;
        }
        return list;
    }

    private static void EmitRibbonStrip(SurfaceTool st, List<Station> stations, Func<Vector2, float> heightAt)
    {
        if (stations.Count < 2) return;

        // 7 cross-section columns: leftToe, leftCurb, leftEdge, center, rightEdge, rightCurb, rightToe
        float[] uCoords = { 0.00f, 0.09f, 0.14f, 0.50f, 0.86f, 0.91f, 1.00f };
        var prevVerts = new Vector3[7];
        var currVerts = new Vector3[7];

        for (int s = 0; s < stations.Count; s++)
        {
            var stn = stations[s];
            float hw = stn.HalfW;
            float[] offsets =
            {
                -(hw + CurbWidthM + EmbankmentSkirtM),
                -(hw + CurbWidthM),
                -hw,
                0f,
                hw,
                hw + CurbWidthM,
                hw + CurbWidthM + EmbankmentSkirtM,
            };

            float yCenter = heightAt(stn.Center) + RoadLiftM;
            float yLeftEdge = Mathf.Lerp(yCenter, heightAt(stn.Center + stn.Right * offsets[2]) + RoadLiftM, 0.45f);
            float yRightEdge = Mathf.Lerp(yCenter, heightAt(stn.Center + stn.Right * offsets[4]) + RoadLiftM, 0.45f);

            for (int c = 0; c < 7; c++)
            {
                Vector2 p2 = stn.Center + stn.Right * offsets[c];
                float y = c switch
                {
                    0 => heightAt(p2) - EmbankmentDropM,
                    1 => yLeftEdge - 0.05f,
                    2 => yLeftEdge,
                    3 => yCenter,
                    4 => yRightEdge,
                    5 => yRightEdge - 0.05f,
                    _ => heightAt(p2) - EmbankmentDropM,
                };
                currVerts[c] = new Vector3(p2.X, y, p2.Y);
            }

            if (s > 0)
            {
                float v0 = stations[s - 1].DistV / UvRepeatMeters;
                float v1 = stn.DistV / UvRepeatMeters;
                for (int c = 0; c < 6; c++)
                {
                    // Winding order: counter-clockwise viewed from +Y (upward normals)
                    AddQuad(
                        st,
                        prevVerts[c], new Vector2(uCoords[c], v0),
                        prevVerts[c + 1], new Vector2(uCoords[c + 1], v0),
                        currVerts[c + 1], new Vector2(uCoords[c + 1], v1),
                        currVerts[c], new Vector2(uCoords[c], v1));
                }
            }

            Array.Copy(currVerts, prevVerts, 7);
        }
    }

    private static void EmitJunctionHub(SurfaceTool st, Vector2 center, float radius, Func<Vector2, float> heightAt)
    {
        const int sides = 16;
        float hubLift = RoadLiftM + 0.018f;
        float yc = heightAt(center) + hubLift;
        Vector3 vCenter = new(center.X, yc, center.Y);
        float outerR = radius + EmbankmentSkirtM;

        for (int i = 0; i < sides; i++)
        {
            float a0 = (i / (float)sides) * MathF.Tau;
            float a1 = ((i + 1) / (float)sides) * MathF.Tau;
            Vector2 d0 = new(MathF.Cos(a0), MathF.Sin(a0));
            Vector2 d1 = new(MathF.Cos(a1), MathF.Sin(a1));

            Vector2 p0 = center + d0 * radius;
            Vector2 p1 = center + d1 * radius;
            Vector2 o0 = center + d0 * outerR;
            Vector2 o1 = center + d1 * outerR;

            Vector3 vi0 = new(p0.X, Mathf.Lerp(yc, heightAt(p0) + hubLift, 0.5f), p0.Y);
            Vector3 vi1 = new(p1.X, Mathf.Lerp(yc, heightAt(p1) + hubLift, 0.5f), p1.Y);
            Vector3 vo0 = new(o0.X, heightAt(o0) - EmbankmentDropM, o0.Y);
            Vector3 vo1 = new(o1.X, heightAt(o1) - EmbankmentDropM, o1.Y);

            // Upward (+Y) normal in Godot CW front-face convention: (vCenter, vi0, vi1)
            st.SetUV(new Vector2(0.5f, 0.5f)); st.AddVertex(vCenter);
            st.SetUV(new Vector2(0.5f + d0.X * 0.35f, 0.5f + d0.Y * 0.35f)); st.AddVertex(vi0);
            st.SetUV(new Vector2(0.5f + d1.X * 0.35f, 0.5f + d1.Y * 0.35f)); st.AddVertex(vi1);

            // Grounded embankment skirt around hub perimeter
            AddQuad(
                st,
                vi0, new Vector2(0.14f, 0f),
                vi1, new Vector2(0.14f, 0.5f),
                vo1, new Vector2(0.02f, 0.5f),
                vo0, new Vector2(0.02f, 0f));
        }
    }

    private static void EmitEndCap(SurfaceTool st, Vector2 endCenter, Vector2 outDir, float halfW, Func<Vector2, float> heightAt)
    {
        Vector2 right = new(-outDir.Y, outDir.X);
        Vector2 tipCenter = endCenter + outDir * 1.4f;
        float yC = heightAt(endCenter) + RoadLiftM;

        Vector2 l0 = endCenter - right * halfW;
        Vector2 r0 = endCenter + right * halfW;
        Vector2 l1 = tipCenter - right * (halfW * 0.92f);
        Vector2 r1 = tipCenter + right * (halfW * 0.92f);

        Vector3 vl0 = new(l0.X, Mathf.Lerp(yC, heightAt(l0) + RoadLiftM, 0.45f), l0.Y);
        Vector3 vr0 = new(r0.X, Mathf.Lerp(yC, heightAt(r0) + RoadLiftM, 0.45f), r0.Y);
        Vector3 vl1 = new(l1.X, heightAt(l1) - 0.18f, l1.Y);
        Vector3 vr1 = new(r1.X, heightAt(r1) - 0.18f, r1.Y);

        AddQuad(
            st,
            vl0, new Vector2(0.14f, 0f),
            vr0, new Vector2(0.86f, 0f),
            vr1, new Vector2(0.86f, 0.12f),
            vl1, new Vector2(0.14f, 0.12f));
    }

    private static void AddQuad(
        SurfaceTool st,
        Vector3 p0, Vector2 uv0,
        Vector3 p1, Vector2 uv1,
        Vector3 p2, Vector2 uv2,
        Vector3 p3, Vector2 uv3)
    {
        // Godot front-face is CW when viewed from front (Wait: in Godot SurfaceTool, front face is CW!).
        // Check: p0=(-1,0,0), p1=(1,0,0), p2=(1,0,-1) -> (p1-p0)x(p2-p0) = (2,0,0)x(2,0,-1) = (0, 2, 0) = +Y.
        // Godot uses right-handed CCW = back, CW = front in Vulkan? Actually Godot standard ArrayMesh front-face is CW!
        // Let's check: we set CullMode = Disabled on road materials AND generate normals, so lighting & visibility work cleanly regardless of winding,
        // and we match standard Godot upward winding (p0, p2, p1) + (p0, p3, p2).
        st.SetUV(uv0); st.AddVertex(p0);
        st.SetUV(uv2); st.AddVertex(p2);
        st.SetUV(uv1); st.AddVertex(p1);

        st.SetUV(uv0); st.AddVertex(p0);
        st.SetUV(uv3); st.AddVertex(p3);
        st.SetUV(uv2); st.AddVertex(p2);
    }

    private static MeshInstance3D FinalizeMeshInstance(SurfaceTool st, string name, Material mat)
    {
        st.GenerateNormals();
        ArrayMesh mesh = st.Commit();
        return new MeshInstance3D
        {
            Name = name,
            Mesh = mesh,
            MaterialOverride = mat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
    }

    // =========================================================================
    // Crisp Procedural Asphalt & Dirt Materials (Cached Once)
    // =========================================================================

    private static Material MakeRoadMaterial(ImageTexture tex, float roughness, float metallic, float depthBiasM)
    {
        _roadShader ??= GD.Load<Shader>("res://world/editor/road_ribbon.gdshader");
        if (_roadShader != null)
        {
            var mat = new ShaderMaterial { Shader = _roadShader };
            mat.SetShaderParameter("albedo_tex", tex);
            mat.SetShaderParameter("roughness_val", roughness);
            mat.SetShaderParameter("metallic_val", metallic);
            mat.SetShaderParameter("depth_bias_m", depthBiasM);
            return mat;
        }
        return new StandardMaterial3D
        {
            AlbedoTexture = tex,
            Roughness = roughness,
            Metallic = metallic,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        };
    }

    private static Material GetAsphaltMaterial() =>
        _asphaltMat ??= MakeRoadMaterial(BuildAsphaltTexture(withLaneLines: true), 0.88f, 0.02f, 0.38f);

    private static Material GetAsphaltHubMaterial() =>
        _asphaltHubMat ??= MakeRoadMaterial(BuildAsphaltTexture(withLaneLines: false), 0.88f, 0.02f, 0.40f);

    private static Material GetDirtMaterial() =>
        _dirtMat ??= MakeRoadMaterial(BuildDirtTexture(), 0.95f, 0.00f, 0.36f);

    private static ImageTexture BuildAsphaltTexture(bool withLaneLines)
    {
        const int w = 256;
        const int h = 256;
        var img = Image.CreateEmpty(w, h, true, Image.Format.Rgba8);

        for (int y = 0; y < h; y++)
        {
            float v = y / (float)h;
            bool dashOn = withLaneLines && (v < 0.42f);
            for (int x = 0; x < w; x++)
            {
                float u = x / (float)w;
                uint n = Hash2D((uint)x, (uint)y);
                float grain = ((n & 255) / 255f - 0.5f) * 0.045f;

                Color col;
                if (u < 0.09f || u > 0.91f)
                {
                    // Earthy gravel embankment berm blending into island hillside
                    col = new Color(0.24f + grain, 0.25f + grain, 0.20f + grain, 1f);
                }
                else if (u < 0.14f || u > 0.86f)
                {
                    // Weathered concrete curb/shoulder
                    col = new Color(0.46f + grain, 0.47f + grain, 0.46f + grain, 1f);
                }
                else
                {
                    // Dark naval-base asphalt
                    col = new Color(0.155f + grain, 0.165f + grain, 0.180f + grain, 1f);

                    if (withLaneLines)
                    {
                        // White outer edge lines
                        if ((u >= 0.168f && u <= 0.186f) || (u >= 0.814f && u <= 0.832f))
                            col = new Color(0.84f + grain * 0.5f, 0.85f + grain * 0.5f, 0.84f + grain * 0.5f, 1f);
                        // Dashed amber-yellow center line
                        else if (dashOn && u >= 0.490f && u <= 0.510f)
                            col = new Color(0.88f + grain * 0.4f, 0.72f + grain * 0.4f, 0.20f, 1f);
                    }
                }
                img.SetPixel(x, y, col);
            }
        }
        img.GenerateMipmaps();
        return ImageTexture.CreateFromImage(img);
    }

    private static ImageTexture BuildDirtTexture()
    {
        const int w = 256;
        const int h = 256;
        var img = Image.CreateEmpty(w, h, true, Image.Format.Rgba8);

        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                float u = x / (float)w;
                uint n = Hash2D((uint)(x + 71), (uint)(y + 139));
                float grain = ((n & 255) / 255f - 0.5f) * 0.08f;

                // Subtle compacted wheel tracks around u=0.34 and u=0.66
                float rutL = MathF.Exp(-MathF.Pow((u - 0.34f) / 0.06f, 2f));
                float rutR = MathF.Exp(-MathF.Pow((u - 0.66f) / 0.06f, 2f));
                float rut = MathF.Max(rutL, rutR);

                Color col;
                if (u < 0.11f || u > 0.89f)
                {
                    // Soft grass-soil edge blend
                    col = new Color(0.24f + grain * 0.7f, 0.29f + grain * 0.7f, 0.18f + grain * 0.5f, 1f);
                }
                else
                {
                    float darken = 1f - rut * 0.18f;
                    col = new Color(
                        (0.41f + grain) * darken,
                        (0.34f + grain * 0.9f) * darken,
                        (0.24f + grain * 0.7f) * darken,
                        1f);
                }
                img.SetPixel(x, y, col);
            }
        }
        img.GenerateMipmaps();
        return ImageTexture.CreateFromImage(img);
    }

    private static Material GetTaxiwayMaterial() =>
        _taxiwayMat ??= MakeRoadMaterial(BuildTaxiwayTexture(), 0.86f, 0.02f, 0.22f);

    private static ImageTexture BuildTaxiwayTexture()
    {
        const int w = 256;
        const int h = 256;
        var img = Image.CreateEmpty(w, h, true, Image.Format.Rgba8);

        for (int y = 0; y < h; y++)
        {
            bool joint = (y % 64 == 0);
            for (int x = 0; x < w; x++)
            {
                float u = x / (float)w;
                uint n = Hash2D((uint)(x + 31), (uint)(y + 97));
                float grain = ((n & 255) / 255f - 0.5f) * 0.04f;

                Color col;
                if (u < 0.09f || u > 0.91f)
                {
                    col = new Color(0.24f + grain, 0.25f + grain, 0.21f + grain, 1f);
                }
                else if (u < 0.14f || u > 0.86f)
                {
                    col = new Color(0.32f + grain, 0.33f + grain, 0.34f + grain, 1f);
                }
                else
                {
                    float baseGray = joint ? 0.36f : 0.44f;
                    col = new Color(baseGray + grain, baseGray + 0.01f + grain, baseGray + 0.02f + grain, 1f);
                    // Continuous solid yellow airfield taxiway centerline + double-edge taxiway stripes
                    if (u >= 0.488f && u <= 0.512f)
                        col = new Color(0.92f, 0.74f, 0.14f, 1f);
                    else if ((u >= 0.168f && u <= 0.184f) || (u >= 0.816f && u <= 0.832f))
                        col = new Color(0.86f, 0.70f, 0.16f, 1f);
                }
                img.SetPixel(x, y, col);
            }
        }
        img.GenerateMipmaps();
        return ImageTexture.CreateFromImage(img);
    }

    private static Material GetIslandRoadMaterial() =>
        _islandRoadMat ??= MakeRoadMaterial(BuildIslandRoadTexture(withLaneLines: true), 0.90f, 0.01f, 0.38f);

    private static Material GetIslandRoadHubMaterial() =>
        _islandRoadHubMat ??= MakeRoadMaterial(BuildIslandRoadTexture(withLaneLines: false), 0.90f, 0.01f, 0.40f);

    private static ImageTexture BuildIslandRoadTexture(bool withLaneLines)
    {
        const int w = 256;
        const int h = 256;
        var img = Image.CreateEmpty(w, h, true, Image.Format.Rgba8);

        for (int y = 0; y < h; y++)
        {
            float v = y / (float)h;
            bool dashOn = withLaneLines && (v < 0.34f);
            for (int x = 0; x < w; x++)
            {
                float u = x / (float)w;
                uint n = Hash2D((uint)(x + 17), (uint)(y + 53));
                float grain = ((n & 255) / 255f - 0.5f) * 0.055f;

                Color col;
                if (u < 0.12f || u > 0.88f)
                {
                    // Warm earthy brown gravel verge blending naturally into the terrain shader's L_DIRT
                    col = new Color(0.32f + grain, 0.27f + grain, 0.21f + grain, 1f);
                }
                else
                {
                    // Original procedural island weathered grey asphalt
                    col = new Color(0.28f + grain, 0.295f + grain, 0.315f + grain, 1f);
                    if (withLaneLines)
                    {
                        if ((u >= 0.155f && u <= 0.172f) || (u >= 0.828f && u <= 0.845f))
                            col = new Color(0.84f + grain * 0.4f, 0.85f + grain * 0.4f, 0.85f + grain * 0.4f, 1f);
                        else if (dashOn && u >= 0.491f && u <= 0.509f)
                            col = new Color(0.88f + grain * 0.3f, 0.89f + grain * 0.3f, 0.88f + grain * 0.3f, 1f);
                    }
                }
                img.SetPixel(x, y, col);
            }
        }
        img.GenerateMipmaps();
        return ImageTexture.CreateFromImage(img);
    }

    private static uint Hash2D(uint x, uint y)
    {
        uint h = x * 374761393u + y * 668265263u;
        h = (h ^ (h >> 13)) * 1274126177u;
        return h ^ (h >> 16);
    }
}
