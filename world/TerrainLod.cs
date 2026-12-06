using System;
using System.Collections.Generic;
using Godot;

namespace NavalWargame.World;

/// <summary>
/// CDLOD terrain renderer (Strugar 2010). A quadtree over the map picks, each frame, nodes whose
/// detail suits their distance from the camera; every node is the same 32x32 grid, drawn as one
/// MultiMesh instance (origin, size, LOD in the instance data). In the shader each vertex morphs
/// toward the next coarser grid as it nears its LOD's range, so LOD changes are continuous: no
/// popping, no cracks. Finest cells are 2 m (detail displacement adds rock relief there).
/// </summary>
public partial class TerrainLod : Node3D
{
    public TerrainWorld Terrain;
    public Camera3D Camera;
    public ShaderMaterial Material;

    public const int GridN = 32;
    public const float LeafSize = 64f;
    public const float Range0 = 256f;
    public const float MorphStart = 0.68f;

    private int _levels;               // LOD count (0 = finest)
    private float[] _ranges;
    private float[][] _minH, _maxH;    // per LOD level: min/max height of every node
    private int[] _nodesPerSide;
    private MultiMesh _mm;
    private MultiMeshInstance3D _mmi;
    private readonly List<(Vector2 origin, float size, int lod)> _sel = new();
    private float[] _buffer = Array.Empty<float>();
    private Godot.Collections.Array<Plane> _frustum;

    public override void _Ready()
    {
        float world = Terrain.WorldSize;
        _levels = (int)MathF.Round(MathF.Log2(world / LeafSize)) + 1;
        _ranges = new float[_levels];
        for (int l = 0; l < _levels; l++) _ranges[l] = Range0 * MathF.Pow(2f, l);
        BuildMinMax();

        var morph = new Godot.Collections.Array<Vector2>();
        for (int l = 0; l < 16; l++)
        {
            int k = Math.Min(l, _levels - 1);
            float end = _ranges[k];
            float prev = k == 0 ? 0f : _ranges[k - 1];
            float start = prev + (end - prev) * MorphStart;
            morph.Add(new Vector2(start, end));
        }
        Material.SetShaderParameter("morph_ranges", morph);
        Material.SetShaderParameter("grid_n", (float)GridN);

        _mm = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseCustomData = true,
            Mesh = BuildGrid(),
        };
        _mmi = new MultiMeshInstance3D
        {
            Multimesh = _mm,
            MaterialOverride = Material,
            CustomAabb = new Aabb(new Vector3(-world, -1000f, -world), new Vector3(world * 2f, 4000f, world * 2f)),
        };
        AddChild(_mmi);
    }

    private static ArrayMesh BuildGrid()
    {
        int n = GridN;
        var verts = new Vector3[(n + 1) * (n + 1)];
        var uvs = new Vector2[verts.Length];
        for (int z = 0; z <= n; z++)
        for (int x = 0; x <= n; x++)
        {
            verts[z * (n + 1) + x] = new Vector3((float)x / n, 0f, (float)z / n);
            uvs[z * (n + 1) + x] = new Vector2(x, z);
        }
        var idx = new int[n * n * 6];
        int k = 0;
        for (int z = 0; z < n; z++)
        for (int x = 0; x < n; x++)
        {
            int a = z * (n + 1) + x, b = a + 1, c = a + n + 1, d = c + 1;
            // Alternate the diagonal so slopes do not show a directional grain.
            if (((x + z) & 1) == 0)
            {
                idx[k++] = a; idx[k++] = b; idx[k++] = d;
                idx[k++] = a; idx[k++] = d; idx[k++] = c;
            }
            else
            {
                idx[k++] = a; idx[k++] = b; idx[k++] = c;
                idx[k++] = b; idx[k++] = d; idx[k++] = c;
            }
        }
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = verts;
        arrays[(int)Mesh.ArrayType.TexUV] = uvs;
        arrays[(int)Mesh.ArrayType.Index] = idx;
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }

    /// <summary>Recomputes per-node min/max culling bounds after heightmap pad edits.</summary>
    public void RebuildMinMax() => BuildMinMax();

    /// <summary>Incrementally updates CDLOD min/max bounds only for leaves intersecting texel rect [x0..x1, z0..z1].</summary>
    public void RebuildMinMaxRegion(int x0, int z0, int x1, int z1)
    {
        if (_minH == null || _maxH == null || _nodesPerSide == null || Terrain?.Gen?.Heights == null)
            return;

        int res = Terrain.Resolution;
        float[] h = Terrain.Gen.Heights;
        int per = (int)(LeafSize / (Terrain.WorldSize / res));
        int leaves = _nodesPerSide[0];

        int nx0 = Math.Clamp((x0 - 1) / per, 0, leaves - 1);
        int nx1 = Math.Clamp((x1 + 1) / per, 0, leaves - 1);
        int nz0 = Math.Clamp((z0 - 1) / per, 0, leaves - 1);
        int nz1 = Math.Clamp((z1 + 1) / per, 0, leaves - 1);

        for (int nz = nz0; nz <= nz1; nz++)
        for (int nx = nx0; nx <= nx1; nx++)
        {
            float mn = float.MaxValue, mx = float.MinValue;
            for (int z = Math.Max(0, nz * per - 1); z <= Math.Min(res - 1, (nz + 1) * per + 1); z++)
            for (int x = Math.Max(0, nx * per - 1); x <= Math.Min(res - 1, (nx + 1) * per + 1); x++)
            {
                float v = h[z * res + x];
                if (v < mn) mn = v;
                if (v > mx) mx = v;
            }
            _minH[0][nz * leaves + nx] = mn - 4f;
            _maxH[0][nz * leaves + nx] = mx + 4f;
        }

        int lx0 = nx0, lx1 = nx1, lz0 = nz0, lz1 = nz1;
        for (int l = 1; l < _levels; l++)
        {
            int s = _nodesPerSide[l];
            int ps = _nodesPerSide[l - 1];
            lx0 /= 2; lx1 /= 2; lz0 /= 2; lz1 /= 2;
            for (int z = lz0; z <= lz1; z++)
            for (int x = lx0; x <= lx1; x++)
            {
                int c = (z * 2) * ps + x * 2;
                _minH[l][z * s + x] = MathF.Min(MathF.Min(_minH[l - 1][c], _minH[l - 1][c + 1]), MathF.Min(_minH[l - 1][c + ps], _minH[l - 1][c + ps + 1]));
                _maxH[l][z * s + x] = MathF.Max(MathF.Max(_maxH[l - 1][c], _maxH[l - 1][c + 1]), MathF.Max(_maxH[l - 1][c + ps], _maxH[l - 1][c + ps + 1]));
            }
        }
    }

    private void BuildMinMax()
    {
        int res = Terrain.Resolution;
        float[] h = Terrain.Gen.Heights;
        _minH = new float[_levels][];
        _maxH = new float[_levels][];
        _nodesPerSide = new int[_levels];
        int per = (int)(LeafSize / (Terrain.WorldSize / res)); // texels per leaf
        int leaves = res / per;
        _nodesPerSide[0] = leaves;
        _minH[0] = new float[leaves * leaves];
        _maxH[0] = new float[leaves * leaves];
        for (int nz = 0; nz < leaves; nz++)
        for (int nx = 0; nx < leaves; nx++)
        {
            float mn = float.MaxValue, mx = float.MinValue;
            for (int z = Math.Max(0, nz * per - 1); z <= Math.Min(res - 1, (nz + 1) * per + 1); z++)
            for (int x = Math.Max(0, nx * per - 1); x <= Math.Min(res - 1, (nx + 1) * per + 1); x++)
            {
                float v = h[z * res + x];
                mn = MathF.Min(mn, v);
                mx = MathF.Max(mx, v);
            }
            _minH[0][nz * leaves + nx] = mn - 4f;  // room for detail displacement
            _maxH[0][nz * leaves + nx] = mx + 4f;
        }
        for (int l = 1; l < _levels; l++)
        {
            int s = _nodesPerSide[l - 1] / 2;
            _nodesPerSide[l] = s;
            _minH[l] = new float[s * s];
            _maxH[l] = new float[s * s];
            int ps = _nodesPerSide[l - 1];
            for (int z = 0; z < s; z++)
            for (int x = 0; x < s; x++)
            {
                int c = (z * 2) * ps + x * 2;
                _minH[l][z * s + x] = MathF.Min(MathF.Min(_minH[l - 1][c], _minH[l - 1][c + 1]), MathF.Min(_minH[l - 1][c + ps], _minH[l - 1][c + ps + 1]));
                _maxH[l][z * s + x] = MathF.Max(MathF.Max(_maxH[l - 1][c], _maxH[l - 1][c + 1]), MathF.Max(_maxH[l - 1][c + ps], _maxH[l - 1][c + ps + 1]));
            }
        }
    }

    public override void _Process(double delta)
    {
        if (Camera == null) return;
        Vector3 cam = Camera.GlobalPosition;
        _frustum = Camera.GetFrustum();
        Material.SetShaderParameter("lod_camera", cam);
        _sel.Clear();
        Select(_levels - 1, 0, 0, cam);
        int count = _sel.Count;
        if (_buffer.Length < count * 16) _buffer = new float[Math.Max(count * 16, 1024)];
        for (int i = 0; i < count; i++)
        {
            var (o, size, lod) = _sel[i];
            int b = i * 16;
            // Transform3D rows: basis scaled by node size, origin at the node corner.
            _buffer[b + 0] = size; _buffer[b + 1] = 0; _buffer[b + 2] = 0; _buffer[b + 3] = o.X;
            _buffer[b + 4] = 0; _buffer[b + 5] = 1; _buffer[b + 6] = 0; _buffer[b + 7] = 0;
            _buffer[b + 8] = 0; _buffer[b + 9] = 0; _buffer[b + 10] = size; _buffer[b + 11] = o.Y;
            _buffer[b + 12] = lod; _buffer[b + 13] = size / GridN; _buffer[b + 14] = 0; _buffer[b + 15] = 0;
        }
        if (_mm.InstanceCount != count) _mm.InstanceCount = count;
        if (count > 0)
        {
            var span = new float[count * 16];
            Array.Copy(_buffer, span, count * 16);
            _mm.Buffer = span;
        }
        SelectedCount = count;
    }

    public int SelectedCount;

    private Aabb NodeBox(int lod, int nx, int nz)
    {
        float size = LeafSize * (1 << lod);
        int s = _nodesPerSide[lod];
        float mn = _minH[lod][nz * s + nx], mx = _maxH[lod][nz * s + nx];
        return new Aabb(new Vector3(-Terrain.WorldSize / 2 + nx * size, mn, -Terrain.WorldSize / 2 + nz * size), new Vector3(size, mx - mn, size));
    }

    private static bool BoxInSphere(Aabb box, Vector3 c, float r)
    {
        Vector3 q = c.Clamp(box.Position, box.End);
        return q.DistanceSquaredTo(c) <= r * r;
    }

    private bool InFrustum(Aabb box)
    {
        foreach (Plane p in _frustum)
        {
            // Positive vertex test: box is outside when its farthest corner along the normal is in front.
            Vector3 v = new(p.Normal.X < 0 ? box.Position.X : box.End.X, p.Normal.Y < 0 ? box.Position.Y : box.End.Y, p.Normal.Z < 0 ? box.Position.Z : box.End.Z);
            Vector3 vn = new(p.Normal.X >= 0 ? box.Position.X : box.End.X, p.Normal.Y >= 0 ? box.Position.Y : box.End.Y, p.Normal.Z >= 0 ? box.Position.Z : box.End.Z);
            if (p.DistanceTo(vn) > 0f) return false;
            _ = v;
        }
        return true;
    }

    /// <summary>Returns false when the node is outside its LOD range (the parent then covers it).</summary>
    private bool Select(int lod, int nx, int nz, Vector3 cam)
    {
        Aabb box = NodeBox(lod, nx, nz);
        if (!BoxInSphere(box, cam, _ranges[lod])) return false;
        if (!InFrustum(box)) return true; // handled (culled)
        float size = LeafSize * (1 << lod);
        Vector2 origin = new(box.Position.X, box.Position.Z);
        if (lod == 0 || !BoxInSphere(box, cam, _ranges[lod - 1]))
        {
            _sel.Add((origin, size, lod));
            return true;
        }
        for (int c = 0; c < 4; c++)
        {
            int cx = nx * 2 + (c & 1), cz = nz * 2 + (c >> 1);
            if (!Select(lod - 1, cx, cz, cam))
            {
                // Child out of its range: draw that quarter at this LOD.
                Aabb cb = NodeBox(lod - 1, cx, cz);
                if (InFrustum(cb)) _sel.Add((new Vector2(cb.Position.X, cb.Position.Z), size * 0.5f, lod));
            }
        }
        return true;
    }
}
