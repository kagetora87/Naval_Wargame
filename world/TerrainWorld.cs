using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace NavalWargame.World;

/// <summary>
/// The landmasses: generates (or loads from cache) the heightmap, roads and texturing masks, uploads
/// them as textures, and draws the ground with a CDLOD quadtree (<see cref="TerrainLod"/>) plus road
/// ribbons. Exposes the height and shore-distance fields the ocean uses for shallows and surf.
/// </summary>
public partial class TerrainWorld : Node3D
{
    private const int CacheVersion = 13;

    /// <summary>Active terrain in the scene (for projectile/terrain collision).</summary>
    public static TerrainWorld Current { get; private set; }
    /// <summary>Optional ground-height override (m) for headless self-tests.</summary>
    public static Func<Vector2, float> GroundHeightOverride;

    public override void _EnterTree() => Current = this;
    public override void _ExitTree()
    {
        if (Current == this) Current = null;
        Theater.TheaterSiteRegistry.ClearIfBound(this);
    }

    /// <summary>Ground elevation (m) at world XZ; returns &lt; 0 over open sea or when no terrain is active.</summary>
    public static float SampleGroundHeight(Vector2 xz)
    {
        if (GroundHeightOverride != null) return GroundHeightOverride(xz);
        if (Current != null && GodotObject.IsInstanceValid(Current) && Current.Visible && Current.Gen != null)
            return Current.HeightAt(xz);
        return -999f;
    }

    /// <summary>
    /// Tests whether the segment <paramref name="from"/> -&gt; <paramref name="to"/> intersects solid land above sea
    /// level. Returns the exterior surface entry point in <paramref name="hitPoint"/> using sub-stepping + binary search.
    /// </summary>
    public static bool SegmentHitsLand(Vector3 from, Vector3 to, out Vector3 hitPoint)
    {
        hitPoint = to;
        if (GroundHeightOverride == null && (Current == null || !GodotObject.IsInstanceValid(Current) || !Current.Visible || Current.Gen == null))
            return false;
        float dist = from.DistanceTo(to);
        int steps = Mathf.Clamp(Mathf.CeilToInt(dist / 2f), 1, 16);
        float prevT = 0f;
        for (int i = 1; i <= steps; i++)
        {
            float t = (float)i / steps;
            Vector3 p = from.Lerp(to, t);
            float gh = SampleGroundHeight(new Vector2(p.X, p.Z));
            if (gh > 0.05f && p.Y <= gh)
            {
                // Binary search along [prevT, t] to pinpoint the exterior surface
                float lo = prevT, hi = t;
                for (int b = 0; b < 5; b++)
                {
                    float mid = 0.5f * (lo + hi);
                    Vector3 mp = from.Lerp(to, mid);
                    float mgh = SampleGroundHeight(new Vector2(mp.X, mp.Z));
                    if (mgh > 0.05f && mp.Y <= mgh) hi = mid;
                    else lo = mid;
                }
                Vector3 hp = from.Lerp(to, hi);
                float hgh = SampleGroundHeight(new Vector2(hp.X, hp.Z));
                hitPoint = new Vector3(hp.X, Mathf.Max(hp.Y, hgh), hp.Z);
                return true;
            }
            prevT = t;
        }
        return false;
    }

    public TerrainGenerator Gen;
    public Roads Roads;
    public ImageTexture HeightTexture;   // RF, metres
    public ImageTexture ShoreTexture;    // RF, metres to nearest land
    public ImageTexture NormalTexture;   // RGBA8: normal.xz, flow, deposit
    public ImageTexture MaskTexture;     // RGBA8: road, flat, forest, cliff
    public float[] Shore;
    public TerrainLod Lod;
    public Forest Forest;
    public ShaderMaterial Material;
    public float[] BaseHeights { get; private set; }
    public float[] BaseFlat { get; private set; }
    public Editor.IslandLayoutDefinition ActiveLayout { get; set; }
    public bool HasInstantiatedLayoutVisuals { get; set; }
    public List<Editor.PlacedBuildingSpec> ProceduralBuildings { get; } = new();
    private Image _heightImg;
    private Image _normalImg;
    private Image _maskImg;

    public float WorldSize => TerrainGenerator.WorldSize;
    public int Resolution => TerrainGenerator.Res;
    public Vector4 Rect => new(-WorldSize * 0.5f, -WorldSize * 0.5f, WorldSize, WorldSize);

    public void Generate() => Generate(MapSeed());

    public void Generate(int seed)
    {
        ulong t0 = Time.GetTicksMsec();
        Gen = new TerrainGenerator(seed);
        Roads = new Roads(Gen);
        string cache = ProjectSettings.GlobalizePath($"user://terrain_cache_v{CacheVersion}_s{Gen.Seed}.bin");
        if (!LoadCache(cache))
        {
            Gen.Generate(s => GD.Print("terrain: " + s));
            Roads.Build(s => GD.Print("terrain: " + s));
            SaveCache(cache);
        }
        GD.Print($"terrain ready in {Time.GetTicksMsec() - t0} ms");
        ActiveLayout = null;
        HasInstantiatedLayoutVisuals = false;
        ProceduralBuildings.Clear();
        BaseHeights = Gen.Heights != null ? (float[])Gen.Heights.Clone() : null;
        BaseFlat = Gen.Flat != null ? (float[])Gen.Flat.Clone() : null;
        Theater.TheaterSiteRegistry.EnsureFor(this);
        BuildTextures();
    }

    /// <summary>Ensures immutable base height/flat arrays exist before non-destructive pad grading.</summary>
    public void EnsureBaseHeightBackup()
    {
        if (Gen == null) return;
        if (BaseHeights == null && Gen.Heights != null)
            BaseHeights = (float[])Gen.Heights.Clone();
        if (BaseFlat == null && Gen.Flat != null)
            BaseFlat = (float[])Gen.Flat.Clone();
    }

    /// <summary>Rebuilds GPU textures and CDLOD bounds after full heightmap pad edits (e.g. layout load or undo).</summary>
    public void RefreshAfterHeightEdit()
    {
        if (Gen == null) return;
        BuildTextures();
        if (Material != null)
        {
            Material.SetShaderParameter("height_tex", HeightTexture);
            Material.SetShaderParameter("normal_tex", NormalTexture);
            Material.SetShaderParameter("mask_tex", MaskTexture);
        }
        Lod?.RebuildMinMax();
    }

    /// <summary>Hides forest trees overlapping a placed road segment.</summary>
    public void ClearTreesAlongSegment(Vector2 a, Vector2 b, float halfWidth) =>
        Forest?.ClearTreesAlongSegment(a, b, halfWidth);

    /// <summary>Hides forest trees inside a placed building or surface pad OBB.</summary>
    public void ClearTreesInObb(Vector2 center, Vector2 halfExtents, float yawDeg) =>
        Forest?.ClearTreesInObb(center, halfExtents, yawDeg);

    /// <summary>
    /// Fast incremental local height/normal/mask/LOD update for a single newly graded pad rect [x0..x1, z0..z1],
    /// avoiding full 16M-texel texture &amp; shore-distance rebuilds during live placement.
    /// </summary>
    public void UpdateHeightRegion(int x0, int z0, int x1, int z1)
    {
        if (Gen?.Heights == null || _heightImg == null || _normalImg == null || _maskImg == null
            || HeightTexture == null || NormalTexture == null || MaskTexture == null)
        {
            RefreshAfterHeightEdit();
            return;
        }

        int n = Resolution;
        float cell = WorldSize / n;
        float[] h = Gen.Heights;
        int rx0 = Math.Clamp(x0 - 1, 0, n - 1);
        int rx1 = Math.Clamp(x1 + 1, 0, n - 1);
        int rz0 = Math.Clamp(z0 - 1, 0, n - 1);
        int rz1 = Math.Clamp(z1 + 1, 0, n - 1);

        for (int z = rz0; z <= rz1; z++)
        {
            int zu = Math.Max(z - 1, 0), zd = Math.Min(z + 1, n - 1);
            for (int x = rx0; x <= rx1; x++)
            {
                int i = z * n + x;
                int xl = Math.Max(x - 1, 0), xr = Math.Min(x + 1, n - 1);
                float dx = (h[z * n + xr] - h[z * n + xl]) / ((xr - xl) * cell);
                float dz = (h[zd * n + x] - h[zu * n + x]) / ((zd - zu) * cell);
                var v = new Vector3(-dx, 1f, -dz).Normalized();

                _heightImg.SetPixel(x, z, new Color(h[i], 0f, 0f, 1f));
                _normalImg.SetPixel(x, z, new Color(v.X * 0.5f + 0.5f, v.Z * 0.5f + 0.5f, Gen.Flow[i], Gen.Deposit[i]));
                float oldForest = ForestMask != null ? ForestMask[i * 4 + 2] / 255f : 0f;
                float newForest = oldForest * (1f - Gen.Flat[i] * 0.85f);
                _maskImg.SetPixel(x, z, new Color(Roads.Mask[i], Gen.Flat[i], newForest, Gen.Cliff[i]));
            }
        }

        HeightTexture.Update(_heightImg);
        NormalTexture.Update(_normalImg);
        MaskTexture.Update(_maskImg);
        Lod?.RebuildMinMaxRegion(rx0, rz0, rx1, rz1);
    }

    /// <summary>Map seed: `-- --seed=N`, else env MAP_SEED, else 11.</summary>
    public static int MapSeed()
    {
        foreach (string a in OS.GetCmdlineUserArgs())
            if (a.StartsWith("--seed=") && int.TryParse(a[7..], out int s)) return s;
        return int.TryParse(System.Environment.GetEnvironmentVariable("MAP_SEED"), out int e) ? e : 11;
    }

    // --- cache --------------------------------------------------------------------------------

    private void SaveCache(string path)
    {
        using var fs = File.Create(path);
        using var bw = new BinaryWriter(fs);
        bw.Write(CacheVersion);
        bw.Write(Gen.LayoutHash());
        foreach (float[] a in new[] { Gen.Heights, Gen.Flow, Gen.Deposit, Gen.Cliff, Gen.Flat, Roads.Mask })
        {
            var bytes = new byte[a.Length * 4];
            Buffer.BlockCopy(a, 0, bytes, 0, bytes.Length);
            bw.Write(bytes);
        }
        foreach (var s in Gen.Sites) bw.Write(s.Height);
        bw.Write(Roads.List.Count);
        foreach (var r in Roads.List)
        {
            bw.Write((int)r.Kind);
            bw.Write(r.HalfWidth);
            bw.Write(r.Length);
            bw.Write(r.Depth);
            bw.Write(r.Points.Count);
            foreach (Vector3 p in r.Points)
            {
                bw.Write(p.X);
                bw.Write(p.Y);
                bw.Write(p.Z);
            }
        }
    }

    private bool LoadCache(string path)
    {
        if (!File.Exists(path)) return false;
        try
        {
            using var fs = File.OpenRead(path);
            using var br = new BinaryReader(fs);
            if (br.ReadInt32() != CacheVersion) return false;
            if (br.ReadInt32() != Gen.LayoutHash()) return false; // layout changed (sites moved, added or removed)
            int n = TerrainGenerator.Res * TerrainGenerator.Res;
            float[] Read()
            {
                var a = new float[n];
                byte[] b = br.ReadBytes(n * 4);
                Buffer.BlockCopy(b, 0, a, 0, b.Length);
                return a;
            }
            Gen.Heights = Read();
            Gen.Flow = Read();
            Gen.Deposit = Read();
            Gen.Cliff = Read();
            Gen.Flat = Read();
            Roads.Mask = Read();
            foreach (var s in Gen.Sites) s.Height = br.ReadSingle();
            int rc = br.ReadInt32();
            for (int k = 0; k < rc; k++)
            {
                var r = new Roads.Road { Kind = (Roads.Kind)br.ReadInt32(), HalfWidth = br.ReadSingle(), Length = br.ReadSingle(), Depth = br.ReadInt32() };
                int pc = br.ReadInt32();
                for (int j = 0; j < pc; j++) r.Points.Add(new Vector3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle()));
                Roads.List.Add(r);
            }
            GD.Print("terrain: loaded cache " + path);
            return true;
        }
        catch (Exception e)
        {
            GD.Print("terrain: cache unreadable, regenerating: " + e.Message);
            return false;
        }
    }

    // --- textures -----------------------------------------------------------------------------

    private static byte[] ToBytes(float[] data)
    {
        var bytes = new byte[data.Length * 4];
        Buffer.BlockCopy(data, 0, bytes, 0, bytes.Length);
        return bytes;
    }

    private void BuildTextures()
    {
        int n = Resolution;
        float cell = WorldSize / n;
        float[] h = Gen.Heights;
        var hImg = Image.CreateFromData(n, n, false, Image.Format.Rf, ToBytes(h));
        _heightImg = hImg;
        HeightTexture = ImageTexture.CreateFromImage(hImg);

        var nrm = new byte[n * n * 4];
        var mask = new byte[n * n * 4];
        var forest = new Noise2D(5);
        Parallel.For(0, n, z =>
        {
            for (int x = 0; x < n; x++)
            {
                int i = z * n + x;
                int xl = Math.Max(x - 1, 0), xr = Math.Min(x + 1, n - 1);
                int zu = Math.Max(z - 1, 0), zd = Math.Min(z + 1, n - 1);
                float dx = (h[z * n + xr] - h[z * n + xl]) / ((xr - xl) * cell);
                float dz = (h[zd * n + x] - h[zu * n + x]) / ((zd - zu) * cell);
                var v = new Vector3(-dx, 1f, -dz).Normalized();
                nrm[i * 4] = (byte)Math.Clamp((int)((v.X * 0.5f + 0.5f) * 255f + 0.5f), 0, 255);
                nrm[i * 4 + 1] = (byte)Math.Clamp((int)((v.Z * 0.5f + 0.5f) * 255f + 0.5f), 0, 255);
                nrm[i * 4 + 2] = (byte)(Gen.Flow[i] * 255f);
                nrm[i * 4 + 3] = (byte)(Gen.Deposit[i] * 255f);

                // Forest: clumps in sheltered, watered, gentle ground below 450 m; never on pads or roads.
                float wx = -WorldSize / 2 + (x + 0.5f) * cell, wz = -WorldSize / 2 + (z + 0.5f) * cell;
                float clump = forest.Fbm(wx / 700f, wz / 700f, 4) * 0.5f + 0.5f;
                float f = Mathf.SmoothStep(0.6f, 0.74f, clump + Gen.Flow[i] * 0.2f);
                f *= Mathf.SmoothStep(14f, 30f, h[i]) * (1f - Mathf.SmoothStep(380f, 460f, h[i]));
                f *= 1f - Mathf.SmoothStep(0.12f, 0.22f, 1f - v.Y); // no trees on rock
                f *= 1f - Gen.Flat[i] * 0.85f;
                f *= 1f - Mathf.Clamp(Roads.Mask[i] * 2f, 0f, 1f);
                mask[i * 4] = (byte)(Roads.Mask[i] * 255f);
                mask[i * 4 + 1] = (byte)(Gen.Flat[i] * 255f);
                mask[i * 4 + 2] = (byte)(Mathf.Clamp(f, 0f, 1f) * 255f);
                mask[i * 4 + 3] = (byte)(Gen.Cliff[i] * 255f);
            }
        });
        var nImg = Image.CreateFromData(n, n, false, Image.Format.Rgba8, nrm);
        _normalImg = nImg;
        NormalTexture = ImageTexture.CreateFromImage(nImg);
        var mImg = Image.CreateFromData(n, n, false, Image.Format.Rgba8, mask);
        _maskImg = mImg;
        MaskTexture = ImageTexture.CreateFromImage(mImg);
        ForestMask = mask;
        BuildShoreDistance();
    }

    public byte[] ForestMask; // RGBA8 mask bytes, B = forest density

    private void BuildShoreDistance()
    {
        // Two-pass chamfer distance transform (metres to nearest land) for the ocean's surf bands.
        int n = Resolution;
        float px = WorldSize / n;
        const float big = 1e6f, a = 1f, b = 1.4142f;
        float[] hh = Gen.Heights;
        var d = new float[n * n];
        for (int i = 0; i < n * n; i++) d[i] = hh[i] > 0f ? 0f : big;
        for (int z = 0; z < n; z++)
        for (int x = 0; x < n; x++)
        {
            int i = z * n + x;
            float v = d[i];
            if (v == 0f) continue;
            if (x > 0) v = MathF.Min(v, d[i - 1] + a);
            if (z > 0)
            {
                v = MathF.Min(v, d[i - n] + a);
                if (x > 0) v = MathF.Min(v, d[i - n - 1] + b);
                if (x < n - 1) v = MathF.Min(v, d[i - n + 1] + b);
            }
            d[i] = v;
        }
        for (int z = n - 1; z >= 0; z--)
        for (int x = n - 1; x >= 0; x--)
        {
            int i = z * n + x;
            float v = d[i];
            if (v == 0f) continue;
            if (x < n - 1) v = MathF.Min(v, d[i + 1] + a);
            if (z < n - 1)
            {
                v = MathF.Min(v, d[i + n] + a);
                if (x < n - 1) v = MathF.Min(v, d[i + n + 1] + b);
                if (x > 0) v = MathF.Min(v, d[i + n - 1] + b);
            }
            d[i] = v;
        }
        for (int i = 0; i < n * n; i++) d[i] = MathF.Min(d[i] * px, 10000f);
        Shore = d;
        ShoreTexture = ImageTexture.CreateFromImage(Image.CreateFromData(n, n, false, Image.Format.Rf, ToBytes(d)));
    }

    // --- scene --------------------------------------------------------------------------------

    public void BuildMesh(Camera3D camera)
    {
        Material = new ShaderMaterial { Shader = GD.Load<Shader>("res://world/terrain.gdshader") };
        Material.SetShaderParameter("height_tex", HeightTexture);
        Material.SetShaderParameter("normal_tex", NormalTexture);
        Material.SetShaderParameter("mask_tex", MaskTexture);
        Material.SetShaderParameter("terrain_rect", Rect);
        Material.SetShaderParameter("texel_world", WorldSize / Resolution);
        Material.SetShaderParameter("macro_noise", new NoiseTexture2D
        {
            Width = 512, Height = 512, Seamless = true, GenerateMipmaps = true,
            Noise = new FastNoiseLite { Frequency = 0.012f, FractalOctaves = 4, Seed = 3 },
        });
        TerrainTextures.Apply(Material);
        Lod = new TerrainLod { Terrain = this, Camera = camera, Material = Material };
        AddChild(Lod);

        if (!OS.GetCmdlineUserArgs().Contains("--no-trees"))
        {
            Forest = new Forest { Terrain = this };
            AddChild(Forest);
        }

        var roadMat = new ShaderMaterial { Shader = GD.Load<Shader>("res://world/road.gdshader") };
        TerrainTextures.ApplyRoad(roadMat);
        foreach (Roads.Kind k in new[] { Roads.Kind.Asphalt, Roads.Kind.Track })
        {
            ArrayMesh mesh = Roads.BuildMesh(k);
            if (mesh == null) continue;
            var mat = (ShaderMaterial)roadMat.Duplicate();
            mat.SetShaderParameter("is_track", k == Roads.Kind.Track);
            AddChild(new MeshInstance3D { Mesh = mesh, MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        }
        if (!OS.GetCmdlineUserArgs().Contains("--no-sites")) AddChild(new SitePlaceholders { Terrain = this });
    }

    // --- queries ------------------------------------------------------------------------------

    /// <summary>Terrain height at a world position (bilinear), for placing things.</summary>
    public float HeightAt(Vector2 w)
    {
        int n = Resolution;
        float cell = WorldSize / n;
        float fx = (w.X + WorldSize / 2) / cell - 0.5f, fz = (w.Y + WorldSize / 2) / cell - 0.5f;
        int x = Math.Clamp((int)MathF.Floor(fx), 0, n - 2), z = Math.Clamp((int)MathF.Floor(fz), 0, n - 2);
        float tx = Mathf.Clamp(fx - x, 0f, 1f), tz = Mathf.Clamp(fz - z, 0f, 1f);
        float[] h = Gen.Heights;
        return Mathf.Lerp(Mathf.Lerp(h[z * n + x], h[z * n + x + 1], tx), Mathf.Lerp(h[(z + 1) * n + x], h[(z + 1) * n + x + 1], tx), tz);
    }

    /// <summary>Nearest coastline point (water within ~25 m of land) to a world position, for framing shots.</summary>
    public Vector2 CoastNear(Vector2 w, float radius = 6000f)
    {
        int n = Resolution;
        float cell = WorldSize / n;
        Vector2 best = w;
        float bestD = float.MaxValue;
        int r = (int)(radius / cell);
        int cx = (int)((w.X + WorldSize / 2) / cell), cz = (int)((w.Y + WorldSize / 2) / cell);
        for (int z = Math.Max(0, cz - r); z < Math.Min(n, cz + r); z += 2)
        for (int x = Math.Max(0, cx - r); x < Math.Min(n, cx + r); x += 2)
        {
            float sd = Shore[z * n + x];
            if (sd < cell || sd > cell * 3f) continue;
            var p = new Vector2(-WorldSize / 2 + (x + 0.5f) * cell, -WorldSize / 2 + (z + 0.5f) * cell);
            float d = p.DistanceSquaredTo(w);
            if (d < bestD)
            {
                bestD = d;
                best = p;
            }
        }
        return best;
    }
}
