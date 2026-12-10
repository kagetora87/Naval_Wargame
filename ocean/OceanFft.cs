using System;
using System.Collections.Generic;
using Godot;

namespace NavalWargame.Water;

/// <summary>
/// GPU FFT ocean simulation (Tessendorf). Runs on the main RenderingDevice so the results can be
/// sampled directly by the ocean material through Texture2DArrayRD, with no copies.
///
/// Per frame: evolve spectrum -> 2D inverse FFT (rows, then columns) -> assemble displacement,
/// derivatives and Jacobian foam -> build mipmaps. Cost is independent of ship count.
/// </summary>
public class OceanFft
{
    public const int Size = 256;
    public const int Log2Size = 8;
    public const int Cascades = 3;
    public const int MipLevels = 9; // 256 -> 1

    // RenderingDevice::TEXTURE_SLICE_2D_ARRAY is not exposed to scripts; the engine accepts its value.
    private const RenderingDevice.TextureSliceType Slice2DArray = (RenderingDevice.TextureSliceType)3;

    // Cascade tile sizes in metres. Non-commensurate so the tiling of one hides the others.
    public Vector4 TileSizes = new(733f, 151f, 31f, 1f);
    public Vector4 Choppiness = new(1.0f, 1.05f, 1.1f, 1.0f);

    public float WindSpeed = NavalWargame.World.Wind.Speed;          // shared with tree sway (world/Wind.cs)
    public Vector2 WindDirection = NavalWargame.World.Wind.Direction;
    public float FetchKm = 300f;
    public float Swell = 0.35f;
    public float Amplitude = 1f;
    public float WaterDepth = 200f;
    public float FoamBias = 0.8f;
    public float FoamGain = 2.2f;
    public float FoamDecay = 0.35f;
    public int Seed = 7;

    public readonly Texture2DArrayRD DisplacementTexture = new();
    public readonly Texture2DArrayRD DerivativeTexture = new();

    private RenderingDevice _rd;
    private Rid _h0Tex, _dispTex, _derivTex, _fftBuffer;
    private readonly Dictionary<string, Rid> _shaders = new();
    private readonly Dictionary<string, Rid> _pipelines = new();
    private readonly Dictionary<string, Rid> _sets = new();
    private readonly List<(Rid set, int size)> _mipSets = new();
    private readonly List<Rid> _owned = new();
    private float _time;
    private bool _initialized;
    private bool _spectrumDirty = true;

    // CPU copy of the two largest cascades' displacement for buoyancy queries. Read back in 64 KB strips into
    // two persistent buffers per cascade (front for queries, back being filled): a whole 256x256 layer per
    // readback was a fresh ~0.5 MB array ten times a second, straight onto the large-object heap, and those
    // force the blocking full collections that show as 100 ms stutters.
    private const int StripRows = 32, Strips = Size / StripRows, StripBytes = Size * StripRows * 8;
    private readonly byte[][] _readback = { new byte[Size * Size * 8], new byte[Size * Size * 8] };
    private readonly byte[][] _readbackBack = { new byte[Size * Size * 8], new byte[Size * Size * 8] };
    private readonly bool[] _readbackValid = { false, false };
    private readonly bool[] _readbackPending = { false, false };
    private readonly int[] _stripsLeft = { 0, 0 };
    private readonly Rid[,] _strips = new Rid[2, Strips];
    private bool _readbacksStopped;

    /// <summary>True when no async readback is in flight (see GameQuit for why that matters at exit).</summary>
    public bool ReadbackIdle => !_readbackPending[0] && !_readbackPending[1];

    /// <summary>No new readbacks from now on; pending ones still complete.</summary>
    public void StopReadbacks() => _readbacksStopped = true;

    public void Initialize() => RenderingServer.CallOnRenderThread(Callable.From(InitRd));

    public void Update(float delta)
    {
        _time += delta;
        float t = _time;
        RenderingServer.CallOnRenderThread(Callable.From(() => Simulate(t, delta)));
    }

    public void RequestReadback() => RenderingServer.CallOnRenderThread(Callable.From(RequestReadbackRt));

    public void MarkSpectrumDirty() => _spectrumDirty = true;

    /// <summary>Approximate surface height at a world XZ position from the CPU readback (largest two cascades).</summary>
    public float SampleHeight(Vector2 worldXZ)
    {
        float h = 0f;
        for (int c = 0; c < 2; c++)
        {
            if (!_readbackValid[c]) continue;
            byte[] bytes = _readback[c];
            h += BilinearY(bytes, worldXZ / TileSizes[c]);
        }
        return h;
    }

    /// <summary>Height of the visible surface above a world point. The surface is displaced sideways as well as up
    /// (choppy waves), so the water seen at p comes from the lattice point q with q + disp(q) = p; two fixed-point
    /// steps find it. <see cref="SampleHeight"/> is the height at the lattice point, off by the sideways shift.</summary>
    public float SampleSurfaceHeight(Vector2 worldXZ)
    {
        Vector2 q = worldXZ;
        for (int it = 0; it < 2; it++)
        {
            Vector2 d = Vector2.Zero;
            for (int c = 0; c < 2; c++)
            {
                if (!_readbackValid[c]) continue;
                d += BilinearXZ(_readback[c], q / TileSizes[c]);
            }
            q = worldXZ - d;
        }
        return SampleHeight(q);
    }

    private static Vector2 BilinearXZ(byte[] bytes, Vector2 uv)
    {
        float fx = uv.X * Size - 0.5f, fy = uv.Y * Size - 0.5f;
        int x0 = Mathf.FloorToInt(fx), y0 = Mathf.FloorToInt(fy);
        float tx = fx - x0, ty = fy - y0;
        Vector2 T(int x, int y)
        {
            x = Mathf.PosMod(x, Size); y = Mathf.PosMod(y, Size);
            int o = (y * Size + x) * 8;
            return new Vector2((float)BitConverter.ToHalf(bytes, o), (float)BitConverter.ToHalf(bytes, o + 4));
        }
        return T(x0, y0).Lerp(T(x0 + 1, y0), tx).Lerp(T(x0, y0 + 1).Lerp(T(x0 + 1, y0 + 1), tx), ty);
    }

    private static float BilinearY(byte[] bytes, Vector2 uv)
    {
        float fx = uv.X * Size - 0.5f;
        float fy = uv.Y * Size - 0.5f;
        int x0 = Mathf.FloorToInt(fx);
        int y0 = Mathf.FloorToInt(fy);
        float tx = fx - x0, ty = fy - y0;
        float a = TexelY(bytes, x0, y0), b = TexelY(bytes, x0 + 1, y0);
        float c = TexelY(bytes, x0, y0 + 1), d = TexelY(bytes, x0 + 1, y0 + 1);
        return Mathf.Lerp(Mathf.Lerp(a, b, tx), Mathf.Lerp(c, d, tx), ty);
    }

    private static float TexelY(byte[] bytes, int x, int y)
    {
        x = Mathf.PosMod(x, Size);
        y = Mathf.PosMod(y, Size);
        return (float)BitConverter.ToHalf(bytes, (y * Size + x) * 8 + 2);
    }

    // --- render thread ------------------------------------------------------------------------

    private void LoadShader(string name)
    {
        var file = GD.Load<RDShaderFile>($"res://ocean/compute/{name}.glsl");
        var spirv = file.GetSpirV();
        if (!string.IsNullOrEmpty(spirv.CompileErrorCompute))
            GD.PushError($"Ocean shader {name}: {spirv.CompileErrorCompute}");
        Rid shader = _rd.ShaderCreateFromSpirV(spirv, name);
        _shaders[name] = shader;
        _pipelines[name] = _rd.ComputePipelineCreate(shader);
        _owned.Add(shader);
    }

    private Rid MakeArrayTexture(RenderingDevice.DataFormat format, int mips)
    {
        var tf = new RDTextureFormat
        {
            TextureType = RenderingDevice.TextureType.Type2DArray,
            Format = format,
            Width = Size,
            Height = Size,
            ArrayLayers = Cascades,
            Mipmaps = (uint)mips,
            UsageBits = RenderingDevice.TextureUsageBits.StorageBit
                | RenderingDevice.TextureUsageBits.SamplingBit
                | RenderingDevice.TextureUsageBits.CanUpdateBit
                | RenderingDevice.TextureUsageBits.CanCopyFromBit
                | RenderingDevice.TextureUsageBits.CanCopyToBit,
        };
        Rid tex = _rd.TextureCreate(tf, new RDTextureView());
        _owned.Add(tex);
        _rd.TextureClear(tex, new Color(0, 0, 0, 0), 0, (uint)mips, 0, Cascades);
        return tex;
    }

    private Rid SliceView(Rid tex, int mip)
    {
        Rid view = _rd.TextureCreateSharedFromSlice(new RDTextureView(), tex, 0, (uint)mip, 1, Slice2DArray);
        _owned.Add(view);
        return view;
    }

    private static RDUniform ImageUniform(int binding, Rid tex)
    {
        var u = new RDUniform { UniformType = RenderingDevice.UniformType.Image, Binding = binding };
        u.AddId(tex);
        return u;
    }

    private static RDUniform BufferUniform(int binding, Rid buf)
    {
        var u = new RDUniform { UniformType = RenderingDevice.UniformType.StorageBuffer, Binding = binding };
        u.AddId(buf);
        return u;
    }

    private Rid MakeSet(string shader, params RDUniform[] uniforms)
        => _rd.UniformSetCreate(new Godot.Collections.Array<RDUniform>(uniforms), _shaders[shader], 0);

    private void InitRd()
    {
        _rd = RenderingServer.GetRenderingDevice();
        if (_rd == null)
        {
            GD.PushError("OceanFft needs the Forward+ or Mobile renderer (RenderingDevice).");
            return;
        }
        foreach (var n in new[] { "spectrum_init", "spectrum_evolve", "fft", "assemble", "mipgen" })
            LoadShader(n);

        _h0Tex = MakeArrayTexture(RenderingDevice.DataFormat.R32G32B32A32Sfloat, 1);
        _dispTex = MakeArrayTexture(RenderingDevice.DataFormat.R16G16B16A16Sfloat, MipLevels);
        _derivTex = MakeArrayTexture(RenderingDevice.DataFormat.R16G16B16A16Sfloat, MipLevels);

        var stripFormat = new RDTextureFormat
        {
            TextureType = RenderingDevice.TextureType.Type2D, Format = RenderingDevice.DataFormat.R16G16B16A16Sfloat,
            Width = Size, Height = StripRows, Mipmaps = 1,
            UsageBits = RenderingDevice.TextureUsageBits.SamplingBit | RenderingDevice.TextureUsageBits.CanCopyToBit
                | RenderingDevice.TextureUsageBits.CanCopyFromBit,
        };
        for (int c = 0; c < 2; c++)
            for (int k = 0; k < Strips; k++)
            {
                _strips[c, k] = _rd.TextureCreate(stripFormat, new RDTextureView());
                _owned.Add(_strips[c, k]);
            }

        uint bufBytes = Size * Size * 4 * Cascades * 8;
        _fftBuffer = _rd.StorageBufferCreate(bufBytes, new byte[bufBytes]);
        _owned.Add(_fftBuffer);

        // Mip 0 views for storage writes (storage images must bind a single mip).
        Rid dispM0 = SliceView(_dispTex, 0);
        Rid derivM0 = SliceView(_derivTex, 0);

        _sets["spectrum_init"] = MakeSet("spectrum_init", ImageUniform(0, _h0Tex));
        _sets["spectrum_evolve"] = MakeSet("spectrum_evolve", ImageUniform(0, _h0Tex), BufferUniform(1, _fftBuffer));
        _sets["fft"] = MakeSet("fft", BufferUniform(0, _fftBuffer));
        _sets["assemble"] = MakeSet("assemble", BufferUniform(0, _fftBuffer), ImageUniform(1, dispM0), ImageUniform(2, derivM0));

        foreach (Rid tex in new[] { _dispTex, _derivTex })
        {
            Rid prev = SliceView(tex, 0);
            for (int mip = 1; mip < MipLevels; mip++)
            {
                Rid view = SliceView(tex, mip);
                _mipSets.Add((MakeSet("mipgen", ImageUniform(0, prev), ImageUniform(1, view)), Size >> mip));
                prev = view;
            }
        }

        DisplacementTexture.TextureRdRid = _dispTex;
        DerivativeTexture.TextureRdRid = _derivTex;
        _initialized = true;
    }

    /// <summary>Packs push-constant values; ints and floats are both 4 bytes.</summary>
    private sealed class Push
    {
        private readonly List<byte> _bytes = new();
        public Push F(params float[] v) { foreach (var x in v) _bytes.AddRange(BitConverter.GetBytes(x)); return this; }
        public Push I(params int[] v) { foreach (var x in v) _bytes.AddRange(BitConverter.GetBytes(x)); return this; }
        public byte[] Bytes => _bytes.ToArray();
    }

    private static float SpreadNorm(float spreadPow)
    {
        // Normalise cos(theta/2)^pow over [-pi, pi] numerically.
        double sum = 0;
        const int steps = 512;
        for (int i = 0; i < steps; i++)
        {
            double th = -Math.PI + (i + 0.5) * Math.Tau / steps;
            sum += Math.Pow(Math.Abs(Math.Cos(th * 0.5)), spreadPow);
        }
        return (float)(1.0 / (sum * Math.Tau / steps));
    }

    private void Dispatch(long cl, string pipeline, Rid set, byte[] push, uint x, uint y, uint z)
    {
        _rd.ComputeListBindComputePipeline(cl, _pipelines[pipeline]);
        _rd.ComputeListBindUniformSet(cl, set, 0);
        _rd.ComputeListSetPushConstant(cl, push, (uint)push.Length);
        _rd.ComputeListDispatch(cl, x, y, z);
        _rd.ComputeListAddBarrier(cl);
    }

    private void BuildSpectrum(long cl)
    {
        float spreadPow = Mathf.Lerp(4f, 30f, Swell);
        float norm = SpreadNorm(spreadPow);
        for (int c = 0; c < Cascades; c++)
        {
            float l = TileSizes[c];
            // Cascade c owns wavelengths from L[c-1]/4 down to L[c]/4 (the last one down to its Nyquist).
            float kMin = c == 0 ? 0f : Mathf.Tau / l * 4f;
            float kMax = c == Cascades - 1 ? 1e9f : Mathf.Tau / TileSizes[c + 1] * 4f;
            byte[] pc = new Push()
                .F(WindDirection.X, WindDirection.Y, WindSpeed, FetchKm, l, kMin, kMax, Swell, norm, spreadPow, Amplitude, 0.02f)
                .I(c, Size, Seed)
                .F(WaterDepth).Bytes;
            Dispatch(cl, "spectrum_init", _sets["spectrum_init"], pc, Size / 16, Size / 16, 1);
        }
    }

    private void Simulate(float t, float dt)
    {
        if (!_initialized) return;
        long cl = _rd.ComputeListBegin();
        if (_spectrumDirty)
        {
            BuildSpectrum(cl);
            _spectrumDirty = false;
        }

        byte[] pe = new Push().F(TileSizes.X, TileSizes.Y, TileSizes.Z, TileSizes.W, t).I(Size).F(WaterDepth, 0f).Bytes;
        Dispatch(cl, "spectrum_evolve", _sets["spectrum_evolve"], pe, Size / 16, Size / 16, Cascades);

        for (int vertical = 0; vertical < 2; vertical++)
        {
            byte[] pf = new Push().I(vertical, Size, Log2Size, 0).Bytes;
            Dispatch(cl, "fft", _sets["fft"], pf, 1, Size, Cascades * 4);
        }

        byte[] pa = new Push().F(Choppiness.X, Choppiness.Y, Choppiness.Z, Choppiness.W, FoamBias, FoamGain, FoamDecay, dt)
            .I(Size).F(0f, 0f, 0f).Bytes;
        Dispatch(cl, "assemble", _sets["assemble"], pa, Size / 16, Size / 16, Cascades);

        foreach (var (set, size) in _mipSets)
        {
            uint groups = (uint)Math.Max(1, Mathf.CeilToInt(size / 8f));
            Dispatch(cl, "mipgen", set, new Push().I(size, 0, 0, 0).Bytes, groups, groups, Cascades);
        }
        _rd.ComputeListEnd();
    }

    private void RequestReadbackRt()
    {
        if (!_initialized || _readbacksStopped) return;
        for (int c = 0; c < 2; c++)
        {
            if (_readbackPending[c]) continue;
            _readbackPending[c] = true;
            _stripsLeft[c] = Strips;
            int cascade = c;
            for (int k = 0; k < Strips; k++)
            {
                int strip = k;
                _rd.TextureCopy(_dispTex, _strips[c, k], new Vector3(0, k * StripRows, 0), Vector3.Zero, new Vector3(Size, StripRows, 1), 0, 0, (uint)c, 0);
                _rd.TextureGetDataAsync(_strips[c, k], 0, Callable.From((byte[] data) =>
                {
                    Buffer.BlockCopy(data, 0, _readbackBack[cascade], strip * StripBytes, Math.Min(data.Length, StripBytes));
                    if (--_stripsLeft[cascade] > 0) return;
                    (_readback[cascade], _readbackBack[cascade]) = (_readbackBack[cascade], _readback[cascade]);
                    _readbackValid[cascade] = true;
                    _readbackPending[cascade] = false;
                }));
            }
        }
    }

    public void FreeResources()
    {
        if (_rd == null) return;
        var rd = _rd;
        var owned = new List<Rid>(_owned);
        _initialized = false;
        DisplacementTexture.TextureRdRid = new Rid();
        DerivativeTexture.TextureRdRid = new Rid();
        RenderingServer.CallOnRenderThread(Callable.From(() =>
        {
            for (int i = owned.Count - 1; i >= 0; i--)
                rd.FreeRid(owned[i]);
        }));
    }
}
