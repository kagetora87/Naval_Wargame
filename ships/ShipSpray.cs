using System.Collections.Generic;
using Godot;

namespace NavalWargame.Ships;

/// <summary>A foam mark left on the water by a spray event (drawn into the wake texture).</summary>
public struct FoamStamp
{
    public Vector3 P;
    public Vector3 Forward;
    public float T;
    public float Length;
    public float Width;
    public float Strength;
}

/// <summary>
/// Hull spray for one ship, built to docs/spray-spec.md:
///   bow    - plunge splash (two outward flare sheets that break into falling clumps, a thin spindrift
///            veil blown aft, a foam patch where the sheets land) and a steady bow feather at speed
///   stern  - transom churn, rooster tail (a low wedge of spray thrown aft off the stern hump) and mist,
///            plus the hump itself (drawn into the wake texture, raised by the ocean shader)
/// GPU particles in world space with a hand-lit spray shader, cut back by camera distance so a whole
/// fleet stays cheap.
/// </summary>
public partial class ShipSpray : Node3D
{
    public Ship Ship;
    /// <summary>Foam marks for the wake system, newest last.</summary>
    public readonly List<FoamStamp> Stamps = new();

    // Bow trigger (spec section 2).
    private const float PlungeThreshold = 1.5f; // m/s
    private const float Cooldown = 2.5f;        // s
    private const float StampLifetime = 15f;    // s

    /// <summary>Rooster tail intensity 0-1 (smoothed), exposed for the HUD and the wake hump.</summary>
    public float Rooster { get; private set; }
    public float LastSplashIntensity { get; private set; }
    public int SplashCount { get; private set; }
    public void ResetCount() => SplashCount = 0;

    private readonly GpuParticles3D[] _sheet = new GpuParticles3D[2];
    private readonly GpuParticles3D[] _feather = new GpuParticles3D[2];
    private readonly ParticleProcessMaterial[] _sheetPm = new ParticleProcessMaterial[2];
    private GpuParticles3D _spindrift, _churn, _crest, _mist;
    private ParticleProcessMaterial _crestPm;
    private float _cooldown;
    private bool _wasAbove = true;
    private float _lod = 1f;

    private static Texture2D _atlas;
    public static Texture2D Atlas => _atlas;
    private static ShaderMaterial _alignedClump, _facingClump, _facingMist;
    private static ulong _lightFrame = ulong.MaxValue;

    public override void _Ready()
    {
        EnsureShared();
        float L = Ship.Length, B = Ship.Beam;
        // Ship local: bow at -Z, stern at +Z, starboard at +X. "Aft" is +Z.
        for (int i = 0; i < 2; i++)
        {
            float sgn = i == 0 ? -1f : 1f;
            // A + B. Flare sheet: a fan thrown ~37 deg up and well outboard (no forward component, so
            // the ship drives through it and it lands abeam), launched as large sprites that shrink as
            // the sheet breaks into clumps and falls back under gravity.
            _sheetPm[i] = new ParticleProcessMaterial
            {
                EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box,
                EmissionBoxExtents = new Vector3(0.8f, 0.4f, L * 0.065f),
                Direction = new Vector3(sgn * 0.8f, 0.6f, 0.12f).Normalized(),
                Spread = 18f,
                InitialVelocityMin = 8f, InitialVelocityMax = 15f,
                Gravity = new Vector3(0f, -13f, 0f), // heavy water: clumps are back in the sea by ~1.2 s
                DampingMin = 0.6f, DampingMax = 1.2f,
                InheritVelocityRatio = 0.65f,
                ScaleMin = 2.5f, ScaleMax = 7f,
                ScaleCurve = Curve(0f, 1.3f, 0.6f, 0.95f, 1f, 0.8f),
                ColorRamp = AlphaRamp(0.04f, 0.35f, 0.95f),
                AnimOffsetMin = 0f, AnimOffsetMax = 1f,
                ParticleFlagAlignY = true,
            };
            _sheet[i] = Emitter(_sheetPm[i], 60, 1.3f, _alignedClump, new Vector2(1f, 1.6f), oneShot: true, explosiveness: 0.8f);
            _sheet[i].Position = new Vector3(sgn * B * 0.3f, 0f, -L * 0.40f);

            // Steady bow feather at speed: low spray peeling outboard off the stem, 1-2 m high.
            var featherPm = new ParticleProcessMaterial
            {
                EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box,
                EmissionBoxExtents = new Vector3(0.5f, 0.4f, L * 0.02f),
                Direction = new Vector3(sgn * 0.85f, 0.5f, 0.2f).Normalized(),
                Spread = 25f,
                InitialVelocityMin = 2f, InitialVelocityMax = 4.5f,
                Gravity = new Vector3(0f, -9.8f, 0f),
                InheritVelocityRatio = 0.9f,
                ScaleMin = 1f, ScaleMax = 2.5f,
                ScaleCurve = Curve(0f, 0.8f, 1f, 1.2f),
                ColorRamp = AlphaRamp(0.1f, 0.4f, 0.7f),
                AnimOffsetMin = 0f, AnimOffsetMax = 1f,
                ParticleFlagAlignY = true,
            };
            _feather[i] = Emitter(featherPm, 36, 0.6f, _alignedClump, new Vector2(1f, 1.4f));
            _feather[i].Position = new Vector3(sgn * B * 0.16f, 0.1f, -L * 0.43f);
        }

        // C. Spindrift: a thin veil (low opacity) carried aft over the forecastle.
        var spinPm = new ParticleProcessMaterial
        {
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box,
            EmissionBoxExtents = new Vector3(B * 0.35f, 1.5f, L * 0.03f),
            Direction = new Vector3(0f, 1f, 0.3f).Normalized(), Spread = 50f,
            InitialVelocityMin = 1.5f, InitialVelocityMax = 4f,
            Gravity = new Vector3(0f, -1.2f, 0f),
            DampingMin = 0.5f, DampingMax = 1f,
            InheritVelocityRatio = 0.5f,
            ScaleMin = 10f, ScaleMax = 14f,
            ScaleCurve = Curve(0f, 0.5f, 1f, 1f),
            ColorRamp = AlphaRamp(0.1f, 0.3f, 0.22f),
            AnimOffsetMin = 0f, AnimOffsetMax = 1f,
            AngleMin = -180f, AngleMax = 180f,
        };
        _spindrift = Emitter(spinPm, 12, 2.5f, _facingMist, Vector2.One, oneShot: true, explosiveness: 0.6f);
        _spindrift.Position = new Vector3(0f, 4f, -L * 0.4f);

        // E. Transom churn: boiling white water, short-lived so its outline keeps changing.
        var churnPm = new ParticleProcessMaterial
        {
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box,
            EmissionBoxExtents = new Vector3(B * 0.35f, 0.2f, L * 0.04f),
            Direction = new Vector3(0f, 1f, 0.5f).Normalized(), Spread = 30f,
            InitialVelocityMin = 1f, InitialVelocityMax = 2.8f,
            Gravity = new Vector3(0f, -9.8f, 0f),
            InheritVelocityRatio = 0.85f,
            ScaleMin = 2f, ScaleMax = 5f,
            ScaleCurve = Curve(0f, 0.7f, 1f, 1.3f),
            ColorRamp = AlphaRamp(0.12f, 0.4f, 0.8f),
            AnimOffsetMin = 0f, AnimOffsetMax = 1f,
            AngleMin = -180f, AngleMax = 180f,
        };
        _churn = Emitter(churnPm, 40, 0.6f, _facingClump, Vector2.One);
        _churn.Position = new Vector3(0f, 0f, L * 0.55f);

        // G. Rooster tail: a low wedge of spray thrown steeply aft off the hump crest, densest at the
        // crest, arcing down to the water 2-3 beams aft. Little inherited velocity, so it streams aft.
        _crestPm = new ParticleProcessMaterial
        {
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box,
            EmissionBoxExtents = new Vector3(B * 0.12f, 0.3f, L * 0.03f),
            Direction = new Vector3(0f, 0.55f, 0.84f).Normalized(), Spread = 6f,
            InitialVelocityMin = 12f, InitialVelocityMax = 17f,
            Gravity = new Vector3(0f, -9.8f, 0f),
            DampingMin = 0.3f, DampingMax = 0.8f,
            InheritVelocityRatio = 0.35f,
            ScaleMin = 2.5f, ScaleMax = 6f,
            ScaleCurve = Curve(0f, 0.7f, 1f, 1.3f),
            ColorRamp = AlphaRamp(0.03f, 0.3f, 0.95f),
            AnimOffsetMin = 0f, AnimOffsetMax = 1f,
            ParticleFlagAlignY = true,
        };
        _crest = Emitter(_crestPm, 240, 1.6f, _alignedClump, new Vector2(1f, 1.8f));

        // H. Thin mist trail behind a hard-driven stern.
        var mistPm = new ParticleProcessMaterial
        {
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box,
            EmissionBoxExtents = new Vector3(B * 0.3f, 1f, L * 0.04f),
            Direction = new Vector3(0f, 1f, 0.6f).Normalized(), Spread = 35f,
            InitialVelocityMin = 1f, InitialVelocityMax = 2.5f,
            Gravity = new Vector3(0f, -0.5f, 0f),
            InheritVelocityRatio = 0.5f,
            ScaleMin = 8f, ScaleMax = 14f,
            ScaleCurve = Curve(0f, 0.5f, 1f, 1f),
            ColorRamp = AlphaRamp(0.15f, 0.35f, 0.2f),
            AnimOffsetMin = 0f, AnimOffsetMax = 1f,
            AngleMin = -180f, AngleMax = 180f,
        };
        _mist = Emitter(mistPm, 20, 2.5f, _facingMist, Vector2.One);
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        float L = Ship.Length;
        float v = Ship.Speed;
        UpdateLighting();

        // LOD by camera distance (spec section 3).
        Camera3D cam = GetViewport().GetCamera3D();
        float d = cam != null ? cam.GlobalPosition.DistanceTo(Ship.GlobalPosition) : 0f;
        float lodTarget = d < 400f ? 1f : d < 1200f ? 0.5f : d < 3000f ? 0.2f : 0f;
        _lod = Mathf.MoveToward(_lod, lodTarget, dt * 2f);
        bool particlesOn = _lod > 0.01f;

        // Follow the hull's heave and pitch so emitters stay on the flare and transom.
        Position = new Vector3(0f, Ship.Heave, 0f);
        Rotation = new Vector3(Ship.Pitch, 0f, 0f);

        // --- bow plunge splash
        _cooldown -= dt;
        float vp = Ship.StemPlungeSpeed;
        float imm = Ship.StemImmersion;
        if (imm < 0f) _wasAbove = true;
        if (_wasAbove && imm > 0.5f && vp > PlungeThreshold && v > 4f && _cooldown <= 0f)
        {
            float I = Mathf.Clamp((vp - PlungeThreshold) / 3.5f, 0f, 1f) * Mathf.Clamp(v / 10f, 0.3f, 1f);
            Splash(Mathf.Max(I, 0.15f));
            _wasAbove = false;
        }

        float feather = Mathf.Clamp((v - 6f) / 6f, 0f, 1f);
        for (int i = 0; i < 2; i++)
        {
            _feather[i].Emitting = particlesOn && feather > 0.01f;
            _feather[i].AmountRatio = feather * _lod;
        }

        // --- stern: churn always on with way, rooster tail blended in by speed
        float rTarget = Mathf.SmoothStep(11f, 17f, v) * Mathf.Clamp(150f / L, 0.6f, 1.2f);
        Rooster = Mathf.Lerp(Rooster, rTarget, 1f - Mathf.Exp(-dt / 1.5f));
        float R = Mathf.Min(Rooster, 1f);
        float churn = Mathf.Clamp(v / 8f, 0f, 1f);
        _churn.Emitting = particlesOn && churn > 0.01f;
        _churn.AmountRatio = churn * _lod;

        // Hump: centre 0.06 -> 0.12 L aft of the transom, height (1 + 4R) R m (matches WakeSystem).
        float humpAft = L * Mathf.Lerp(0.06f, 0.12f, R);
        float humpH = (1f + 4f * R) * R;
        _crest.Position = new Vector3(0f, humpH * 0.45f, L * 0.5f + humpAft);
        _mist.Position = new Vector3(0f, 2f, L * 0.5f + humpAft + L * 0.08f);
        // Plume top at 2 + 6R m above the sea: launch speed from the rise above the crest.
        float rise = Mathf.Max(2f + 6f * R - humpH * 0.45f, 1f);
        float launch = Mathf.Sqrt(2f * 9.8f * rise) / 0.55f;
        _crestPm.InitialVelocityMin = launch * 0.8f;
        _crestPm.InitialVelocityMax = launch * 1.05f;
        _crestPm.ScaleMin = 1.6f + R * 0.6f;
        _crestPm.ScaleMax = 3.2f + R;
        _crest.Emitting = particlesOn && R > 0.02f;
        _crest.AmountRatio = Mathf.Clamp(R * 1.2f, 0f, 1f) * _lod;
        float mist = Mathf.Clamp((R - 0.6f) / 0.4f, 0f, 1f);
        _mist.Emitting = particlesOn && mist > 0.01f;
        _mist.AmountRatio = mist * _lod;

        float now = Ship.Time;
        Stamps.RemoveAll(s => now - s.T > StampLifetime);
    }

    /// <summary>Bow plunge event with intensity 0-1. Public so tests and the debug key can fire one.</summary>
    public void Splash(float I)
    {
        _cooldown = Cooldown;
        LastSplashIntensity = I;
        SplashCount++;
        float L = Ship.Length, B = Ship.Beam;
        if (_lod > 0.01f)
        {
            for (int i = 0; i < 2; i++)
            {
                _sheetPm[i].InitialVelocityMin = (8f + 8f * I) * 0.7f;
                _sheetPm[i].InitialVelocityMax = (8f + 8f * I) * 1.1f;
                _sheet[i].AmountRatio = Mathf.Clamp(0.35f + 0.65f * I, 0f, 1f) * Mathf.Max(_lod, 0.3f);
                _sheet[i].Restart();
            }
            _spindrift.AmountRatio = Mathf.Clamp(0.3f + 0.7f * I, 0f, 1f) * _lod;
            _spindrift.Restart();
        }
        // D. Foam patch where each sheet lands: ~1.2 B wide x 0.12 L long, abeam of the bow.
        Vector3 fwd = Ship.Forward;
        Vector3 side = fwd.Cross(Vector3.Up).Normalized();
        Vector3 bow = Ship.GlobalPosition + fwd * L * 0.36f;
        foreach (float sgn in new[] { -1f, 1f })
        {
            Vector3 p = bow + side * sgn * B * 0.85f;
            Stamps.Add(new FoamStamp
            {
                P = new Vector3(p.X, 0f, p.Z), Forward = fwd, T = Ship.Time,
                Length = L * 0.14f, Width = B * 0.7f, Strength = 0.85f + 0.15f * I,
            });
        }
    }

    // --- construction helpers ----------------------------------------------------------------

    private GpuParticles3D Emitter(ParticleProcessMaterial pm, int amount, float lifetime, Material mat,
        Vector2 quad, bool oneShot = false, float explosiveness = 0f)
    {
        var p = new GpuParticles3D
        {
            ProcessMaterial = pm,
            Amount = amount,
            Lifetime = lifetime,
            OneShot = oneShot,
            Emitting = false,
            Explosiveness = explosiveness,
            Randomness = 0.6f,
            LocalCoords = false,
            Interpolate = true,
            DrawOrder = GpuParticles3D.DrawOrderEnum.ViewDepth,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            VisibilityAabb = new Aabb(new Vector3(-150, -20, -150), new Vector3(300, 80, 300)),
            DrawPass1 = new QuadMesh { Size = quad, Material = mat },
        };
        AddChild(p);
        return p;
    }

    private static CurveTexture Curve(params float[] xy)
    {
        var c = new Curve { MaxValue = 2f };
        for (int i = 0; i + 1 < xy.Length; i += 2)
            c.AddPoint(new Vector2(xy[i], xy[i + 1]));
        return new CurveTexture { Curve = c };
    }

    /// <summary>White, alpha: fade in to `peak` by `inEnd`, hold to `outStart`, fade out by end of life.</summary>
    private static GradientTexture1D AlphaRamp(float inEnd, float outStart, float peak)
    {
        var g = new Gradient();
        g.SetColor(0, new Color(1, 1, 1, 0));
        g.SetOffset(0, 0f);
        g.SetColor(1, new Color(1, 1, 1, 0));
        g.SetOffset(1, 1f);
        g.AddPoint(inEnd, new Color(1, 1, 1, peak));
        g.AddPoint(outStart, new Color(1, 1, 1, peak * 0.85f));
        return new GradientTexture1D { Gradient = g };
    }

    /// <summary>The spray atlas, built on first use (also for spray owners that are not ShipSpray).</summary>
    public static Texture2D SharedAtlas()
    {
        EnsureShared();
        return _atlas;
    }

    private static void EnsureShared()
    {
        if (_atlas != null) return;
        _atlas = SprayAtlas.Build();
        var shader = GD.Load<Shader>("res://ships/spray.gdshader");
        _alignedClump = SprayMaterial(shader, true, 0f);
        _facingClump = SprayMaterial(shader, false, 0f);
        _facingMist = SprayMaterial(shader, false, 2f);
        _facingMist.SetShaderParameter("roundness", 0.4f);
    }

    private static ShaderMaterial SprayMaterial(Shader shader, bool aligned, float firstFrame)
    {
        var m = new ShaderMaterial { Shader = shader, RenderPriority = 1 }; // after the ocean (depth-hidden below it)
        m.SetShaderParameter("atlas", _atlas);
        m.SetShaderParameter("velocity_aligned", aligned);
        m.SetShaderParameter("frame_first", firstFrame);
        return m;
    }

    /// <summary>Copies the sun from the ocean's material into the shared spray materials (once per frame).</summary>
    private void UpdateLighting()
    {
        ulong frame = Engine.GetProcessFrames();
        if (frame == _lightFrame || Ship.Ocean == null) return;
        _lightFrame = frame;
        Variant dir = Ship.Ocean.Material.GetShaderParameter("sun_direction");
        Variant col = Ship.Ocean.Material.GetShaderParameter("sun_color");
        foreach (ShaderMaterial m in new[] { _alignedClump, _facingClump, _facingMist })
        {
            if (dir.VariantType != Variant.Type.Nil) m.SetShaderParameter("sun_direction", dir);
            if (col.VariantType != Variant.Type.Nil) { m.SetShaderParameter("sun_color", col); m.SetShaderParameter("sun_energy", 1f); }
        }
    }
}
