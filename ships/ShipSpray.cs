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
///   bow    - plunge splash (flare sheets + droplet fall, spindrift, foam patch) and a steady bow feather
///   stern  - transom churn, rooster tail crest spray and mist, and a stern hump (via the wake texture)
/// GPU particles in world space, sun-lit with backlight, soft where they meet the water, cut by
/// camera distance so a whole fleet stays cheap.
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

    private GpuParticles3D[] _sheet = new GpuParticles3D[2];
    private GpuParticles3D[] _feather = new GpuParticles3D[2];
    private GpuParticles3D _spindrift, _churn, _crest, _mist;
    private ParticleProcessMaterial[] _sheetMat = new ParticleProcessMaterial[2];
    private ParticleProcessMaterial _crestMat, _churnMat;
    private float _cooldown;
    private bool _wasAbove = true;
    private float _lod = 1f;

    private static Texture2D _atlas;
    public static Texture2D Atlas => _atlas;
    public void ResetCount() => SplashCount = 0;
    private static StandardMaterial3D _clumpMat, _mistMat;

    public override void _Ready()
    {
        EnsureShared();
        float L = Ship.Length, B = Ship.Beam;
        // Ship local: bow at -Z, stern at +Z, starboard at +X.
        for (int i = 0; i < 2; i++)
        {
            float sgn = i == 0 ? -1f : 1f;
            // A. flare sheet (+ B. droplet fall as the same particles age): fans 35-50 deg up, 60-70 deg out.
            _sheetMat[i] = new ParticleProcessMaterial
            {
                EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box,
                EmissionBoxExtents = new Vector3(1.2f, 1.5f, L * 0.04f),
                Direction = new Vector3(sgn * 0.62f, 0.72f, -0.3f).Normalized(),
                Spread = 24f,
                InitialVelocityMin = 9f, InitialVelocityMax = 13f,
                Gravity = new Vector3(0f, -9.8f, 0f),
                DampingMin = 0.4f, DampingMax = 0.9f,
                InheritVelocityRatio = 0.75f, // falls back 3-5 m/s relative to the ship
                ScaleMin = 4f, ScaleMax = 6.5f,
                ScaleCurve = Curve(0f, 0.55f, 0.35f, 1f, 1f, 1.5f),
                ColorRamp = AlphaRamp(0.06f, 0.55f, 1f),
                AnimOffsetMin = 0f, AnimOffsetMax = 0.49f,
                AngleMin = -25f, AngleMax = 25f,
                ParticleFlagAlignY = true,
            };
            _sheet[i] = Emitter(_sheetMat[i], 72, 2.2f, _clumpMat, new Vector2(1f, 1.6f), oneShot: true, explosiveness: 0.85f);
            _sheet[i].Position = new Vector3(sgn * B * 0.18f, 2f, -L * 0.44f);

            // Steady bow feather at speed in a calm sea: 1-2 m high, always on above 6 m/s.
            var featherMat = new ParticleProcessMaterial
            {
                EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box,
                EmissionBoxExtents = new Vector3(0.8f, 0.6f, L * 0.025f),
                Direction = new Vector3(sgn * 0.8f, 0.5f, -0.2f).Normalized(),
                Spread = 28f,
                InitialVelocityMin = 2.5f, InitialVelocityMax = 5.5f,
                Gravity = new Vector3(0f, -9.8f, 0f),
                InheritVelocityRatio = 0.9f,
                ScaleMin = 2.2f, ScaleMax = 3.6f,
                ScaleCurve = Curve(0f, 0.6f, 1f, 1.3f),
                ColorRamp = AlphaRamp(0.12f, 0.45f, 0.6f),
                AnimOffsetMin = 0f, AnimOffsetMax = 0.49f,
                ParticleFlagAlignY = true,
            };
            _feather[i] = Emitter(featherMat, 44, 0.8f, _clumpMat, new Vector2(1f, 1.4f));
            _feather[i].Position = new Vector3(sgn * B * 0.08f, 0.6f, -L * 0.47f);
        }

        // C. spindrift: fine mist carried aft over the forecastle, puffs 4 -> 15 m.
        var spinMat = new ParticleProcessMaterial
        {
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box,
            EmissionBoxExtents = new Vector3(B * 0.3f, 1f, L * 0.03f),
            Direction = new Vector3(0f, 1f, 0f), Spread = 70f,
            InitialVelocityMin = 2f, InitialVelocityMax = 5f,
            Gravity = new Vector3(0f, -0.6f, 0f),
            DampingMin = 0.5f, DampingMax = 1f,
            InheritVelocityRatio = 0.6f,
            ScaleMin = 13f, ScaleMax = 16f,
            ScaleCurve = Curve(0f, 0.27f, 1f, 1f),
            ColorRamp = AlphaRamp(0.1f, 0.3f, 0.5f),
            AnimOffsetMin = 0.5f, AnimOffsetMax = 0.99f,
            AngleMin = -180f, AngleMax = 180f,
        };
        _spindrift = Emitter(spinMat, 14, 4.5f, _mistMat, Vector2.One, oneShot: true, explosiveness: 0.7f);
        _spindrift.Position = new Vector3(0f, 5f, -L * 0.42f);

        // E. transom churn: boiling white water 0.8 B wide, 0.5-1 m high.
        _churnMat = new ParticleProcessMaterial
        {
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box,
            EmissionBoxExtents = new Vector3(B * 0.4f, 0.1f, L * 0.03f),
            Direction = new Vector3(0f, 1f, 0.3f).Normalized(), Spread = 25f,
            InitialVelocityMin = 1.5f, InitialVelocityMax = 3.5f,
            Gravity = new Vector3(0f, -9.8f, 0f),
            InheritVelocityRatio = 0.85f,
            ScaleMin = 3f, ScaleMax = 5f,
            ScaleCurve = Curve(0f, 0.7f, 1f, 1.4f),
            ColorRamp = AlphaRamp(0.1f, 0.5f, 0.8f),
            AnimOffsetMin = 0f, AnimOffsetMax = 0.49f,
            AngleMin = -180f, AngleMax = 180f,
        };
        _churn = Emitter(_churnMat, 28, 0.9f, _clumpMat, Vector2.One);
        _churn.Position = new Vector3(0f, 0.2f, L * 0.5f + L * 0.03f);

        // G. rooster tail crest spray: thrown up and aft off the stern hump.
        _crestMat = new ParticleProcessMaterial
        {
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box,
            EmissionBoxExtents = new Vector3(B * 0.25f, 0.6f, L * 0.04f),
            Direction = new Vector3(0f, 0.82f, 0.57f).Normalized(), Spread = 12f,
            InitialVelocityMin = 6f, InitialVelocityMax = 9f,
            Gravity = new Vector3(0f, -9.8f, 0f),
            DampingMin = 0.3f, DampingMax = 0.8f,
            InheritVelocityRatio = 0.55f,
            ScaleMin = 2.2f, ScaleMax = 4f,
            ScaleCurve = Curve(0f, 0.6f, 0.4f, 1f, 1f, 1.5f),
            ColorRamp = AlphaRamp(0.06f, 0.55f, 0.95f),
            AnimOffsetMin = 0f, AnimOffsetMax = 0.49f,
            AngleMin = -20f, AngleMax = 20f,
            ParticleFlagAlignY = true,
        };
        _crest = Emitter(_crestMat, 140, 2f, _clumpMat, new Vector2(1f, 1.8f));

        // H. mist trail behind a hard-driven stern.
        var mistMat = new ParticleProcessMaterial
        {
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box,
            EmissionBoxExtents = new Vector3(B * 0.3f, 1f, L * 0.04f),
            Direction = new Vector3(0f, 1f, 0.4f).Normalized(), Spread = 40f,
            InitialVelocityMin = 1f, InitialVelocityMax = 2.5f,
            Gravity = new Vector3(0f, -0.3f, 0f),
            InheritVelocityRatio = 0.7f,
            ScaleMin = 12f, ScaleMax = 16f,
            ScaleCurve = Curve(0f, 0.45f, 1f, 1f),
            ColorRamp = AlphaRamp(0.15f, 0.35f, 0.4f),
            AnimOffsetMin = 0.5f, AnimOffsetMax = 0.99f,
            AngleMin = -180f, AngleMax = 180f,
        };
        _mist = Emitter(mistMat, 24, 4f, _mistMat, Vector2.One);
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        float L = Ship.Length;
        float v = Ship.Speed;

        // LOD by camera distance (spec section 3).
        Camera3D cam = GetViewport().GetCamera3D();
        float d = cam != null ? cam.GlobalPosition.DistanceTo(Ship.GlobalPosition) : 0f;
        float lodTarget = d < 400f ? 1f : d < 1200f ? 0.5f : d < 3000f ? 0.2f : 0f;
        _lod = Mathf.MoveToward(_lod, lodTarget, dt * 2f);
        bool particlesOn = _lod > 0.01f;

        // Follow the hull's heave so emitters stay on the waterline.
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

        // Hump centre moves aft with speed: 0.06 -> 0.12 L behind the transom.
        float humpAft = L * Mathf.Lerp(0.06f, 0.12f, R);
        _crest.Position = new Vector3(0f, 0.4f + R * 1.5f, L * 0.5f + humpAft);
        _mist.Position = new Vector3(0f, 2f, L * 0.5f + humpAft + L * 0.05f);
        // Crest top at 2 + 6R m: vertical launch speed sqrt(2 g h) over the 0.82 up-component.
        float vy = Mathf.Sqrt(2f * 9.8f * (2f + 6f * R));
        _crestMat.InitialVelocityMin = vy / 0.82f * 0.8f;
        _crestMat.InitialVelocityMax = vy / 0.82f * 1.05f;
        _crestMat.ScaleMin = 3.5f + R * 2f;
        _crestMat.ScaleMax = 6f + R * 3f;
        _crest.Emitting = particlesOn && R > 0.02f;
        _crest.AmountRatio = Mathf.Clamp(R * 1.2f, 0f, 1f) * _lod;
        float mist = Mathf.Clamp((R - 0.6f) / 0.4f, 0f, 1f);
        _mist.Emitting = particlesOn && mist > 0.01f;
        _mist.AmountRatio = mist * _lod;

        // Drop old foam stamps.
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
                _sheetMat[i].InitialVelocityMin = (8f + 10f * I) * 0.6f;
                _sheetMat[i].InitialVelocityMax = (8f + 10f * I) * 1.1f;
                _sheet[i].AmountRatio = Mathf.Clamp(0.35f + 0.65f * I, 0f, 1f) * Mathf.Max(_lod, 0.3f);
                _sheet[i].Restart();
            }
            _spindrift.AmountRatio = Mathf.Clamp(0.3f + 0.7f * I, 0f, 1f) * _lod;
            _spindrift.Restart();
        }
        // D. foam patch: ellipse ~1.2 B wide x 0.12 L long each side of the bow.
        Vector3 fwd = Ship.Forward;
        Vector3 side = fwd.Cross(Vector3.Up).Normalized();
        Vector3 bow = Ship.GlobalPosition + fwd * L * 0.42f;
        foreach (float sgn in new[] { -1f, 1f })
        {
            Vector3 p = bow + side * sgn * B * 0.7f;
            Stamps.Add(new FoamStamp
            {
                P = new Vector3(p.X, 0f, p.Z), Forward = fwd, T = Ship.Time,
                Length = L * 0.12f, Width = B * 0.6f, Strength = 0.6f + 0.4f * I,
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
            Randomness = 0.5f,
            LocalCoords = false,
            FixedFps = 0,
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

    private static void EnsureShared()
    {
        if (_atlas != null) return;
        _atlas = SprayAtlas.Build();
        _clumpMat = SprayMaterial(BaseMaterial3D.BillboardModeEnum.FixedY, 0.95f);
        _mistMat = SprayMaterial(BaseMaterial3D.BillboardModeEnum.Particles, 0.9f);
    }

    private static StandardMaterial3D SprayMaterial(BaseMaterial3D.BillboardModeEnum billboard, float albedo)
    {
        return new StandardMaterial3D
        {
            AlbedoTexture = _atlas,
            AlbedoColor = new Color(albedo, albedo, albedo),
            VertexColorUseAsAlbedo = true,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BillboardMode = billboard,
            BillboardKeepScale = true,
            ParticlesAnimHFrames = 2,
            ParticlesAnimVFrames = 2,
            ParticlesAnimLoop = false,
            Roughness = 1f,
            MetallicSpecular = 0f,
            DiffuseMode = BaseMaterial3D.DiffuseModeEnum.LambertWrap,
            // Backlit translucency: spray glows when the sun is behind it.
            BacklightEnabled = true,
            Backlight = new Color(0.55f, 0.6f, 0.6f),
            DisableReceiveShadows = true,
            ShadowToOpacity = false,
            // Soft particles where spray meets water and hull, and a near-camera fade.
            ProximityFadeEnabled = true,
            ProximityFadeDistance = 1.5f,
            DistanceFadeMode = BaseMaterial3D.DistanceFadeModeEnum.PixelAlpha,
            DistanceFadeMinDistance = 3f,
            DistanceFadeMaxDistance = 8f,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic,
            RenderPriority = 1, // after the ocean, so spray below the surface is depth-hidden
        };
    }
}
