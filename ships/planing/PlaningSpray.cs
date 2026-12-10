using System.Collections.Generic;
using Godot;

namespace NavalWargame.Ships.Planing;

/// <summary>
/// Spray for a planing craft (docs/specs/irgcn_jetski_design_spec.md section 4), sized from the craft's own length
/// and beam, not a ship's:
///   chine sheets  thin sheets peeling off each chine, thick and forward on the hump, low and aft when planing
///   jet tail      the pump's jet: a boiling mound on the hump; planing, a low flat plume left on the water astern
///   jet burst     a 1-1.5 m burst whenever the nozzle comes out of the water (skips, hard turns)
///   turn fan      a big curved sheet thrown to the outside of a hard carve, with a crescent of foam where it lands
///   bow burst     on a hard re-entry after a skip
///   spout         optional thin "visibility spout" (Yamaha only), off by default
/// GPU particles in world space with the shared spray shader and atlas, own materials (short near fade and soft
/// distance for a small craft), cut back by camera distance.
/// </summary>
public partial class PlaningSpray : Node3D
{
    public PlaningCraft Craft;
    /// <summary>Foam marks for the fine wake layer (turn crescents, burst landings), newest last.</summary>
    public readonly List<FoamStamp> Stamps = new();

    private readonly GpuParticles3D[] _chine = new GpuParticles3D[2];
    private readonly ParticleProcessMaterial[] _chinePm = new ParticleProcessMaterial[2];
    private readonly GpuParticles3D[] _fan = new GpuParticles3D[2];
    private GpuParticles3D _jet, _mound, _burst, _bow, _spout;
    private ParticleProcessMaterial _jetPm;
    private ShaderMaterial _aligned, _facing;
    private float _lod = 1f, _fanStamp, _burstCooldown;
    private bool _wasAir;
    /// <summary>For tests: bursts fired so far.</summary>
    public int Bursts { get; private set; }
    /// <summary>For tests: turn fan strength now (0-1) and side (+1 thrown to starboard, -1 to port).</summary>
    public float Fan { get; private set; }
    public float FanSide { get; private set; }

    public override void _Ready()
    {
        Shader shader = GD.Load<Shader>("res://ships/spray.gdshader");
        Texture2D atlas = ShipSpray.SharedAtlas();
        _aligned = Mat(shader, atlas, true, 0f);
        _facing = Mat(shader, atlas, false, 0f);
        float L = Craft.Length, B = Craft.Beam;

        for (int i = 0; i < 2; i++)
        {
            float sgn = i == 0 ? -1f : 1f;
            _chinePm[i] = new ParticleProcessMaterial
            {
                EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box,
                EmissionBoxExtents = new Vector3(0.03f, 0.03f, L * 0.06f),
                Direction = new Vector3(sgn * 0.75f, 0.6f, 0.25f).Normalized(),
                Spread = 14f,
                InitialVelocityMin = 2f, InitialVelocityMax = 3.5f,
                Gravity = new Vector3(0f, -9.8f, 0f),
                InheritVelocityRatio = 0.85f,
                ScaleMin = 0.07f, ScaleMax = 0.18f,
                ScaleCurve = Curve(0f, 0.7f, 1f, 1.3f),
                ColorRamp = AlphaRamp(0.05f, 0.45f, 0.42f),
                AnimOffsetMin = 0f, AnimOffsetMax = 1f,
                ParticleFlagAlignY = true,
            };
            _chine[i] = Emitter(_chinePm[i], 160, 0.55f, _aligned, new Vector2(1f, 2.6f));

            // Turn fan: thrown up and out to one side; launch speed sets the height (v = sqrt(2 g h)).
            var fanPm = new ParticleProcessMaterial
            {
                EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box,
                EmissionBoxExtents = new Vector3(0.04f, 0.04f, L * 0.22f),
                Direction = new Vector3(sgn * 0.45f, 0.86f, 0.22f).Normalized(),
                Spread = 7f,
                InitialVelocityMin = 6.5f, InitialVelocityMax = 8.5f,
                Gravity = new Vector3(0f, -9.8f, 0f),
                DampingMin = 0.2f, DampingMax = 0.6f,
                InheritVelocityRatio = 0.85f,
                ScaleMin = 0.1f, ScaleMax = 0.3f,
                ScaleCurve = Curve(0f, 0.6f, 0.5f, 1.1f, 1f, 0.9f),
                ColorRamp = AlphaRamp(0.04f, 0.5f, 0.55f),
                AnimOffsetMin = 0f, AnimOffsetMax = 1f,
                ParticleFlagAlignY = true,
            };
            _fan[i] = Emitter(fanPm, 520, 1.4f, _aligned, new Vector2(1f, 3f));
            _fan[i].Position = new Vector3(sgn * B * 0.45f, -0.05f, L * 0.18f);
        }

        // Jet tail: water left nearly still on the sea while the craft runs away from it (no inherited velocity), lifted
        // 0.3-0.6 m: a low, flat plume that stretches with speed.
        _jetPm = new ParticleProcessMaterial
        {
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box,
            EmissionBoxExtents = new Vector3(B * 0.12f, 0.05f, 0.1f),
            Direction = new Vector3(0f, 0.9f, 0.45f).Normalized(),
            Spread = 18f,
            InitialVelocityMin = 2.2f, InitialVelocityMax = 3.2f,
            Gravity = new Vector3(0f, -9.8f, 0f),
            InheritVelocityRatio = 0.08f,
            ScaleMin = 0.05f, ScaleMax = 0.14f,
            ScaleCurve = Curve(0f, 0.6f, 1f, 1.4f),
            ColorRamp = AlphaRamp(0.05f, 0.4f, 0.45f),
            AnimOffsetMin = 0f, AnimOffsetMax = 1f,
            ParticleFlagAlignY = true,
        };
        _jet = Emitter(_jetPm, 600, 0.35f, _aligned, new Vector2(1f, 1.5f));   // short droplets: long quads read as leaves

        // Boiling mound behind a craft on the hump (nozzle buried): short-lived churn clumps at the transom.
        var moundPm = new ParticleProcessMaterial
        {
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box,
            EmissionBoxExtents = new Vector3(B * 0.3f, 0.05f, L * 0.2f),
            Direction = new Vector3(0f, 1f, 0.3f).Normalized(), Spread = 35f,
            InitialVelocityMin = 0.6f, InitialVelocityMax = 1.6f,
            Gravity = new Vector3(0f, -9.8f, 0f),
            InheritVelocityRatio = 0.6f,
            ScaleMin = 0.18f, ScaleMax = 0.4f,
            ScaleCurve = Curve(0f, 0.7f, 1f, 1.2f),
            ColorRamp = AlphaRamp(0.1f, 0.4f, 0.55f),
            AnimOffsetMin = 0f, AnimOffsetMax = 1f,
            AngleMin = -180f, AngleMax = 180f,
        };
        _mound = Emitter(moundPm, 90, 0.6f, _facing, Vector2.One);

        // Jet burst when the nozzle clears the water: a short tall shot of water up and aft.
        var burstPm = new ParticleProcessMaterial
        {
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box,
            EmissionBoxExtents = new Vector3(0.04f, 0.04f, 0.06f),
            Direction = new Vector3(0f, 0.8f, 0.6f).Normalized(), Spread = 10f,
            InitialVelocityMin = 4.5f, InitialVelocityMax = 5.6f,
            Gravity = new Vector3(0f, -9.8f, 0f),
            InheritVelocityRatio = 0.3f,
            ScaleMin = 0.08f, ScaleMax = 0.2f,
            ScaleCurve = Curve(0f, 0.6f, 1f, 1.3f),
            ColorRamp = AlphaRamp(0.03f, 0.45f, 0.5f),
            AnimOffsetMin = 0f, AnimOffsetMax = 1f,
            ParticleFlagAlignY = true,
        };
        _burst = Emitter(burstPm, 110, 0.6f, _aligned, new Vector2(1f, 2.2f), oneShot: true, explosiveness: 0.4f);

        // Bow burst on a hard re-entry: thrown out both sides and up, 1-1.5 m high, 2-3 beams wide.
        var bowPm = new ParticleProcessMaterial
        {
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box,
            EmissionBoxExtents = new Vector3(B * 0.3f, 0.05f, L * 0.08f),
            Direction = new Vector3(0f, 1f, 0.15f).Normalized(), Spread = 62f,
            InitialVelocityMin = 3.2f, InitialVelocityMax = 5.2f,
            Gravity = new Vector3(0f, -9.8f, 0f),
            InheritVelocityRatio = 0.35f,               // re-entry water stays where it hit, it does not chase the craft
            ScaleMin = 0.08f, ScaleMax = 0.22f,
            ScaleCurve = Curve(0f, 0.7f, 1f, 1.2f),
            ColorRamp = AlphaRamp(0.03f, 0.4f, 0.6f),
            AnimOffsetMin = 0f, AnimOffsetMax = 1f,
            ParticleFlagAlignY = true,
        };
        _bow = Emitter(bowPm, 150, 0.6f, _aligned, new Vector2(1f, 2.2f), oneShot: true, explosiveness: 0.85f);

        // Visibility spout (optional, off by default): thin arc 2-3 m high landing 3-5 m astern.
        var spoutPm = new ParticleProcessMaterial
        {
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Point,
            Direction = new Vector3(0f, 0.78f, 0.62f).Normalized(), Spread = 3f,
            InitialVelocityMin = 6.5f, InitialVelocityMax = 7.2f,
            Gravity = new Vector3(0f, -9.8f, 0f),
            InheritVelocityRatio = 0.92f,
            ScaleMin = 0.06f, ScaleMax = 0.12f,
            ColorRamp = AlphaRamp(0.03f, 0.7f, 0.85f),
            AnimOffsetMin = 0f, AnimOffsetMax = 1f,
            ParticleFlagAlignY = true,
        };
        _spout = Emitter(spoutPm, 80, 1.3f, _aligned, new Vector2(1f, 2.2f));
    }

    public override void _Process(double delta)
    {
        long perf0 = PlaningPerf.Now;
        Step((float)delta);
        PlaningPerf.Spray += PlaningPerf.Ms(perf0);
    }

    private void Step(float dt)
    {
        PlaningSettings s = Craft.P;
        float L = Craft.Length, B = Craft.Beam, v = Craft.Speed, kn = v / PlaningSettings.Knot;
        Light();
        // follow the hull (heave, trim, roll)
        Transform = Craft.VisualTransform;

        Camera3D cam = GetViewport().GetCamera3D();
        float d = cam != null ? cam.GlobalPosition.DistanceTo(Craft.GlobalPosition) : 0f;
        float lodTarget = d <= s.SprayFullRange ? 1f
            : d < 600f ? Mathf.Lerp(1f, 0.35f, (d - s.SprayFullRange) / (600f - s.SprayFullRange))
            : Mathf.Lerp(0.35f, 0f, Mathf.Clamp((d - 600f) / Mathf.Max(s.SprayMaxRange - 600f, 1f), 0f, 1f));
        _lod = Mathf.MoveToward(_lod, lodTarget, dt * 2f);
        bool on = _lod > 0.01f && Craft.Shown > 0.01f;
        float plane = s.PlaningShare(v), hump = s.HumpShare(v);
        bool wet = !Craft.Airborne;
        bool wetish = wet || Craft.AirTime < 0.35f;          // short skips in a hard carve keep the fan going

        // chine sheets: origin slides from forward (hump) to mid-seat (planing); thick and high on the hump
        float X = Mathf.Lerp(0.78f, 0.30f, plane);         // share of L forward of the transom
        float chine = s.ChineSpray * Mathf.SmoothStep(4f, 9f, kn) * (wet ? 1f : 0f);
        for (int i = 0; i < 2; i++)
        {
            float sgn = i == 0 ? -1f : 1f;
            _chine[i].Position = new Vector3(sgn * B * 0.42f, -0.12f + 0.1f * (1f - plane), L * (0.5f - X));
            float up = Mathf.Lerp(3.2f, 2.2f, plane), outV = Mathf.Lerp(2.6f, 2f, plane);
            _chinePm[i].Direction = new Vector3(sgn * outV, up, 0.6f).Normalized();
            float sp = Mathf.Sqrt(up * up + outV * outV);
            _chinePm[i].InitialVelocityMin = sp * 0.8f;
            _chinePm[i].InitialVelocityMax = sp * 1.1f;
            _chinePm[i].ScaleMin = Mathf.Lerp(0.07f, 0.05f, plane);
            _chinePm[i].ScaleMax = Mathf.Lerp(0.16f, 0.12f, plane);
            _chine[i].Emitting = on && chine > 0.01f;
            _chine[i].AmountRatio = Mathf.Clamp(chine, 0f, 1f) * _lod;
        }

        // jet tail (planing) and boiling mound (hump); the plume flattens and stretches as speed rises
        Vector3 outlet = new Vector3(0f, -0.16f, L * 0.5f + 0.14f);
        _jet.Position = outlet;
        float jet = plane * (wet ? 1f : 0.2f);
        float lift = Mathf.Lerp(2.6f, 1.8f, Mathf.SmoothStep(20f, s.TopSpeedKn, kn));
        _jetPm.InitialVelocityMin = lift * 0.8f;
        _jetPm.InitialVelocityMax = lift * 1.05f;
        _jet.Emitting = on && jet > 0.01f;
        _jet.AmountRatio = Mathf.Clamp(jet, 0f, 1f) * _lod;
        _mound.Position = new Vector3(0f, -0.15f, L * 0.5f + L * 0.4f);
        _mound.Emitting = on && hump > 0.05f;
        _mound.AmountRatio = Mathf.Clamp(hump * 1.2f, 0f, 1f) * _lod;
        _spout.Position = new Vector3(0f, 0.2f, L * 0.5f - 0.05f);
        _spout.Emitting = on && s.VisibilitySpout && kn > 3f;
        _spout.AmountRatio = Mathf.Clamp(kn / 20f, 0f, 1f) * _lod;

        // turn fan: hard carve at speed, thrown to the outside of the turn
        float bank = Mathf.Abs(Craft.BankDeg);
        Fan = Mathf.SmoothStep(s.TurnFanMinKn - 2f, s.TurnFanMinKn + 4f, kn) * Mathf.SmoothStep(s.TurnFanMinBankDeg, s.TurnFanMinBankDeg + 10f, bank) * (wetish ? 1f : 0f);
        FanSide = Craft.TurnRate > 0f ? -1f : 1f;                     // starboard turn: thrown to port
        float fanV = Mathf.Sqrt(2f * 9.8f * Mathf.Max(s.TurnFanHeight, 0.3f)) / 0.86f;
        for (int i = 0; i < 2; i++)
        {
            bool side = (i == 0 ? -1f : 1f) == FanSide;
            var pm = (ParticleProcessMaterial)_fan[i].ProcessMaterial;
            pm.InitialVelocityMin = fanV * 0.8f;
            pm.InitialVelocityMax = fanV * 1.02f;
            _fan[i].Emitting = on && side && Fan > 0.02f;
            _fan[i].AmountRatio = Mathf.Clamp(Fan, 0f, 1f) * Mathf.Max(_lod, 0.4f);
        }
        // Emitters move a metre per frame at speed; all of a frame's particles would start at one point and the
        // trail would read as a dotted row of clumps. Stretch each box back over the path covered since last frame.
        float travel = v * dt;
        for (int i = 0; i < 2; i++)
        {
            Smear(_chinePm[i], L * 0.06f, travel);
            Smear((ParticleProcessMaterial)_fan[i].ProcessMaterial, L * 0.22f, travel);
        }
        Smear(_jetPm, 0.1f, travel);
        _fanStamp -= dt;
        if (Fan > 0.3f && _fanStamp <= 0f)
        {
            // crescent of foam where the fan lands: ~5 m out, a little aft, long along the track
            _fanStamp = Mathf.Max(0.06f, 2.5f / Mathf.Max(v, 1f));   // every ~2.5 m of track so the crescents overlap (0.25 s left 8-10 m gaps)
            Vector3 f = Craft.Forward, r = f.Cross(Vector3.Up).Normalized();
            Vector3 p = Craft.GlobalPosition + r * FanSide * (B * 0.5f + 0.6f * s.TurnFanHeight + 1.5f) - f * L * 0.6f;
            Stamps.Add(new FoamStamp { P = p with { Y = 0f }, Forward = f, T = Craft.Time, Length = L * 1.6f, Width = 2.2f, Strength = 0.45f * Fan });
        }

        // jet burst whenever the nozzle comes clear: leaving the water on a skip, or digging the outside chine in a
        // hard turn at speed
        _burstCooldown -= dt;
        bool clear = (Craft.Airborne && !_wasAir && v > 6f) || (Fan > 0.8f && _burstCooldown < -1.5f);
        if (clear && _burstCooldown <= 0f)
        {
            _burstCooldown = 0.6f;
            _burst.Position = outlet;
            if (_lod > 0.01f) _burst.Restart();
            Bursts++;
        }
        _wasAir = Craft.Airborne;

        float now = Craft.Time;
        Stamps.RemoveAll(st => now - st.T > 12f);
    }

    /// <summary>Hard re-entry after a skip: bow burst (intensity 0-1) and a foam patch either side of the bow.</summary>
    public void Reentry(float I)
    {
        float L = Craft.Length, B = Craft.Beam;
        if (_lod > 0.01f)
        {
            _bow.Position = new Vector3(0f, -0.1f, -L * 0.25f);
            _bow.AmountRatio = Mathf.Clamp(0.4f + 0.6f * I, 0f, 1f);
            _bow.Restart();
        }
        Vector3 f = Craft.Forward;
        Stamps.Add(new FoamStamp
        {
            P = (Craft.GlobalPosition + f * L * 0.1f) with { Y = 0f }, Forward = f, T = Craft.Time,
            Length = L * 1.2f, Width = B * 2.0f, Strength = 0.35f + 0.25f * I,
        });
    }

    private void Light()
    {
        if (Craft.Ocean == null) return;
        Variant dir = Craft.Ocean.Material.GetShaderParameter("sun_direction");
        Variant col = Craft.Ocean.Material.GetShaderParameter("sun_color");
        foreach (ShaderMaterial m in new[] { _aligned, _facing })
        {
            if (dir.VariantType != Variant.Type.Nil) m.SetShaderParameter("sun_direction", dir);
            if (col.VariantType != Variant.Type.Nil) { m.SetShaderParameter("sun_color", col); m.SetShaderParameter("sun_energy", 1f); }
        }
    }

    private static ShaderMaterial Mat(Shader shader, Texture2D atlas, bool aligned, float firstFrame)
    {
        var m = new ShaderMaterial { Shader = shader, RenderPriority = 1 };
        m.SetShaderParameter("atlas", atlas);
        m.SetShaderParameter("velocity_aligned", aligned);
        m.SetShaderParameter("frame_first", firstFrame);
        // a small craft: soft only right at the water, and spray close to a close camera stays drawn
        m.SetShaderParameter("soft_distance", 0.35f);
        m.SetShaderParameter("near_fade_start", 0.4f);
        m.SetShaderParameter("near_fade_end", 1.5f);
        m.SetShaderParameter("far_opacity_boost", 0.3f);
        // thin water sheets and droplets, not lumps: flatter shading (round shading reads as cotton wool)
        m.SetShaderParameter("roundness", 0.35f);
        return m;
    }

    private static void Smear(ParticleProcessMaterial pm, float baseZ, float travel)
    {
        pm.EmissionBoxExtents = pm.EmissionBoxExtents with { Z = baseZ + travel * 0.5f };
        pm.EmissionShapeOffset = new Vector3(0f, 0f, travel * 0.5f);      // +Z is aft
    }

    private GpuParticles3D Emitter(ParticleProcessMaterial pm, int amount, float lifetime, Material mat, Vector2 quad,
        bool oneShot = false, float explosiveness = 0f)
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
            FixedFps = 0,                 // emit every frame: at 30 Hz a 20 m/s craft leaves its spray in separate clumps
            DrawOrder = GpuParticles3D.DrawOrderEnum.ViewDepth,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            VisibilityAabb = new Aabb(new Vector3(-40, -5, -40), new Vector3(80, 20, 80)),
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
}
