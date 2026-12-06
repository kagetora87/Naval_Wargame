using System.Collections.Generic;
using Godot;
using NavalWargame.Ships;
using F = NavalWargame.Weapons.Fx.Fx;

namespace NavalWargame.Weapons;

/// <summary>
/// A seduction chaff cloud (spec: docs/specs/chaff_design_spec.md section 4). Bursts open to full size in
/// <see cref="ChaffSettings.BloomTime"/>, drifts with the wind, sinks, thins over the last quarter of
/// <see cref="ChaffSettings.HangTime"/>, then frees itself. Two layers: a thin silvery haze of torn wisps
/// (fx_smoke with assets/effects/chaff_haze.png) and thousands of tumbling fibre glints (fx_chaff.gdshader).
/// A seeker that is lured onto it steers at <see cref="DecoyPosition"/>.
/// </summary>
public partial class ChaffCloud : Node3D, IDecoy
{
    public static readonly List<ChaffCloud> All = new();
    public Ship OwnerShip;
    public ChaffSettings Settings = ChaffSettings.Default;
    /// <summary>Direction the cartridge was flying at the burst (the cloud is stretched a little along it).</summary>
    public Vector3 BurstDir = Vector3.Right;
    public float Age { get; private set; }
    /// <summary>0 at burst, 1 at full bloom (ease-out: 60 % at a fifth of the bloom time).</summary>
    public float Bloom => 1f - Mathf.Pow(1f - Mathf.Clamp(Age / Mathf.Max(Settings.BloomTime, 0.01f), 0f, 1f), 4f);

    public Vector3 DecoyPosition => GlobalPosition;
    public float DecoyRadius => Settings.CloudWidth * 0.5f * Mathf.Max(Bloom, 0.05f);
    public bool DecoyAlive => IsInstanceValid(this) && IsInsideTree() && Age < Settings.HangTime;

    private Vector3 _vel;
    private Vector3 _wind;
    private static Texture2D _hazeTex, _glintTex;
    private static Shader _glintShader;

    public static Texture2D HazeTex => _hazeTex ??= GD.Load<Texture2D>("res://assets/effects/chaff_haze.png");
    public static Texture2D GlintTex => _glintTex ??= GD.Load<Texture2D>("res://assets/effects/chaff_glint.png");

    public override void _EnterTree()
    {
        if (!All.Contains(this)) All.Add(this);
    }

    public override void _ExitTree()
    {
        All.Remove(this);
    }

    public override void _Ready()
    {
        _wind = F.WindVelocity();
        _vel = _wind;
        Node world = GetParent();
        float w = Settings.CloudWidth;
        float hang = Settings.HangTime;
        float bloom = Settings.BloomTime;
        float sink = Settings.SinkRate;
        Basis along = Explosion.BasisFromY(BurstDir.LengthSquared() > 0.01f ? BurstDir.Normalized() : Vector3.Right);

        // burst charge: a small pale flash (2 m, 0.06 s) and a dirty-grey puff, 4 m -> 8 m over 2 s
        F.Burst(world, new F.Spec
        {
            Amount = 2, LifeMin = 0.06f, LifeMax = 0.08f, EmitBox = Vector3.Zero, SpeedMin = 0f, SpeedMax = 0f, Tau = 100f,
            SizeStart = 2f, SizeEnd = 2.4f, Draw = F.Draw.Glow, Intensity = 4f, CoolTime = 0.1f, HotColor = new Color(1f, 0.96f, 0.85f),
            ColdColor = new Color(1f, 0.85f, 0.6f), VisibleRadius = 2500f, EmitTime = 0f, FixedFps = 60, MinAngle = 0.004f,
        }, GlobalPosition, default, "ChaffBurstFlash");
        F.Light(world, GlobalPosition, new Color(1f, 0.92f, 0.75f), 18f, 4f, 0.06f, 0.2f);
        var burstSmoke = F.Burst(world, new F.Spec
        {
            Amount = 8, LifeMin = 1.6f, LifeMax = 2.4f, EmitBox = new Vector3(0.6f, 0, 0), Spread = 180f, SpeedMin = 4f, SpeedMax = 9f,
            Tau = 0.25f, Wind = _wind, SizeStart = 3.5f, SizeEnd = 8f, SizeRand = 0.3f, GrowthPow = 3f, FadeIn = 0.02f, FadeOut = 0.7f,
            Opacity = 0.55f, ColorStart = new Color(0.6f, 0.6f, 0.58f), ColorEnd = new Color(0.7f, 0.7f, 0.68f), Translucency = 0.4f,
            VisibleRadius = 2500f, EmitTime = 0.05f, MinAngle = 0.003f, SoftDistance = 1f,
        }, GlobalPosition, default, "ChaffBurstSmoke");
        Silver(burstSmoke.DrawMat);

        // fibre bundles opening: short bright hairline streaks flung out in the first moments
        F.Burst(world, new F.Spec
        {
            Amount = 90, LifeMin = 0.4f, LifeMax = 0.7f, EmitBox = new Vector3(0.5f, 0, 0), Spread = 180f, SpeedMin = 18f, SpeedMax = 34f,
            Tau = 0.3f, Wind = _wind, SizeStart = 0.05f, SizeEnd = 0.03f, AlignVelocity = true, Stretch = 0.06f, Draw = F.Draw.Spark,
            Intensity = 5f, CoolTime = 10f, HotColor = new Color(1f, 0.98f, 0.92f), ColdColor = new Color(0.85f, 0.9f, 1f),
            VisibleRadius = 2500f, EmitTime = 0.05f, FixedFps = 60, MinAngle = 0.0009f,
        }, GlobalPosition, default, "ChaffStreaks");

        // haze body: torn silvery wisps, thrown out fast and stopped by the air (distance ~ speed x tau), then
        // growing slowly; thin (see-through), fading from ~3/4 of the hang time
        float tau = bloom * 0.22f;
        // 2-3 lobes of different size, offset across the burst, so the outline is lumpy, not one round puff
        var rng = new RandomNumberGenerator();
        rng.Randomize();
        var lobes = new System.Collections.Generic.List<F.Emitter>();
        Vector3 side = along.X.Normalized(), fwd = along.Y.Normalized();
        (Vector3 off, float k)[] plan =
        {
            (Vector3.Zero, 1f),
            (fwd * w * 0.22f + side * w * rng.RandfRange(-0.12f, 0.12f) + Vector3.Up * w * 0.06f, 0.7f),
            (-fwd * w * 0.18f + side * w * rng.RandfRange(-0.15f, 0.15f) - Vector3.Up * w * 0.05f, 0.6f),
        };
        foreach (var (off, k) in plan)
        {
            var haze = F.Make(new F.Spec
            {
                Amount = (int)(34 * k), LifeMin = hang * 0.95f, LifeMax = hang * 1.03f, EmitBox = new Vector3(w * 0.1f * k, 0, 0), Spread = 180f,
                SpeedMin = w * 0.08f * k / tau, SpeedMax = w * 0.32f * k / tau, Tau = tau, Wind = _wind, RiseStart = -sink, RiseEnd = -sink,
                Swirl = 0.35f, Turb = 0.5f, TurbScale = 18f,
                SizeStart = w * 0.22f * k, SizeEnd = w * 0.45f * k, SizeRand = 0.35f, GrowthPow = 1.6f, FadeIn = bloom * 0.1f, FadeOut = 0.22f, Opacity = 0.36f,
                // a cool grey-silver: lighter than smoke over the dark sea, still darker than the sunlit sea glitter
                ColorStart = new Color(0.6f, 0.65f, 0.7f), ColorEnd = new Color(0.64f, 0.68f, 0.72f), Roundness = 0.25f, Translucency = 0.9f,
                Density = 1f, VisibleRadius = 3000f, MinAngle = 0.006f, SoftDistance = 3f, Spin = 0.05f,
            }, "ChaffHaze");
            Burst(haze, along, off);
            haze.DrawMat.SetShaderParameter("atlas", HazeTex);
            haze.DrawMat.SetShaderParameter("atlas_grid", 2f);
            haze.DrawMat.SetShaderParameter("far_boost", Settings.FarBoost);
            Silver(haze.DrawMat);
            lobes.Add(haze);
        }

        // glints: fibre clumps, dense in the core, sparse and sinking faster at the edge; half gone by 25 s
        var glints = F.Make(new F.Spec
        {
            Amount = 3600, LifeMin = hang * 0.72f, LifeMax = hang * 1.06f, EmitBox = new Vector3(w * 0.06f, 0, 0), Spread = 180f,
            SpeedMin = w * 0.02f / tau, SpeedMax = w * 0.5f / tau, Tau = tau, Wind = _wind, RiseStart = -sink, RiseEnd = -sink * 2.2f,
            Swirl = 0.5f, Turb = 0.4f, TurbScale = 18f, SizeStart = 0.07f, SizeEnd = 0.07f, SizeRand = 0.3f, FadeIn = 0.05f, FadeOut = 0.2f,
            Opacity = 1f, VisibleRadius = 3000f, Spin = 0f,
        }, "ChaffGlints");
        glints.DrawMat = GlintMaterial(Settings.FarBoost);
        ((QuadMesh)glints.DrawPass1).Material = glints.DrawMat;
        Burst(glints, along, Vector3.Zero);
        lobes.Add(glints);
        _emitters = lobes.ToArray();
    }

    private F.Emitter[] _emitters;

    private void Burst(F.Emitter e, Basis along, Vector3 offset)
    {
        e.OneShot = true;
        e.Explosiveness = 1f;
        AddChildTopLevel(e, along, offset);
        e.Restart();
        e.Emitting = true;
    }

    /// <summary>Emitters sit in the world (world-space particles), not under the drifting node.</summary>
    private void AddChildTopLevel(Node3D n, Basis along, Vector3 offset)
    {
        GetParent().AddChild(n);
        // stretch the throw ~1.2x along the cartridge's flight
        n.GlobalTransform = new Transform3D(along * Basis.FromScale(new Vector3(1f, 1.2f, 1f)), GlobalPosition + offset);
    }

    /// <summary>Haze lighting: a silver floor (no dark shadow side) and forward scatter toward the sun.</summary>
    private void Silver(ShaderMaterial m)
    {
        m.SetShaderParameter("glow_floor", Settings.HazeGlowFloor);
        m.SetShaderParameter("scatter", Settings.HazeSunScatter);
        m.SetShaderParameter("scatter_pow", 1.5f); // broad lobe: with a 38 deg sun and a camera looking a little down
                                                    // the angle to the sun is still ~50 deg
        m.SetShaderParameter("sun_dir", SunDir());
    }

    public static ShaderMaterial GlintMaterial(float farBoost)
    {
        var m = new ShaderMaterial { Shader = _glintShader ??= GD.Load<Shader>("res://weapons/fx/fx_chaff.gdshader"), RenderPriority = 3 };
        m.SetShaderParameter("glint_tex", GlintTex);
        m.SetShaderParameter("far_boost", farBoost);
        m.SetShaderParameter("sun_dir", SunDir());
        return m;
    }

    /// <summary>World direction toward the sun (the scene's first directional light).</summary>
    public static Vector3 SunDir()
    {
        if (Engine.GetMainLoop() is SceneTree tree)
            foreach (Node n in tree.Root.FindChildren("*", "DirectionalLight3D", true, false))
                if (n is DirectionalLight3D l && l.Visible) return l.GlobalBasis.Z.Normalized();
        return new Vector3(0.4f, 0.6f, 0.3f).Normalized();
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        Age += dt;
        // the cloud centre: stops in the air almost at once (fibres), then rides the wind and sinks
        _vel += (_wind + Vector3.Down * Settings.SinkRate - _vel) * (1f - Mathf.Exp(-dt / Mathf.Max(Settings.BloomTime * 0.3f, 0.05f)));
        GlobalPosition += _vel * dt;
        if (Age > Settings.HangTime + 4f) Remove();
    }

    public void Remove()
    {
        if (_emitters != null)
            foreach (var e in _emitters)
                if (IsInstanceValid(e)) e.QueueFree();
        Age = Settings.HangTime + 10f;
        QueueFree();
    }

    /// <summary>A missile punched through: fibres dragged along its path curl into a wake out of the exit side,
    /// with a brief flare of extra glints as they are stirred into the light.</summary>
    public void Passed(Vector3 at, Vector3 dir, float speed)
    {
        if (Age > Settings.HangTime * 0.95f) return;
        Node world = GetParent();
        Basis along = Explosion.BasisFromY(dir);
        float fade = 1f - Mathf.Clamp((Age - Settings.HangTime * 0.73f) / (Settings.HangTime * 0.27f), 0f, 1f);
        // the stirred fibres lie along the tunnel through the cloud: spread them along the path's last ~30 m
        for (int k = 0; k < 4; k++)
        {
            Vector3 p = at - dir * (4f + 10f * k);
            var wake = F.Burst(world, new F.Spec
            {
                Amount = 10, LifeMin = 3.5f, LifeMax = 5f, EmitBox = new Vector3(3f, 0, 0), Direction = Vector3.Up, Spread = 30f,
                SpeedMin = 10f, SpeedMax = 26f, Tau = 0.8f, Wind = _wind, Swirl = 1.6f, SizeStart = 4f, SizeEnd = 12f, GrowthPow = 2f,
                FadeIn = 0.05f, FadeOut = 0.6f, Opacity = 0.5f * fade, ColorStart = new Color(0.8f, 0.83f, 0.86f), ColorEnd = new Color(0.8f, 0.83f, 0.86f),
                Roundness = 0.25f, Translucency = 0.6f, VisibleRadius = 3000f, EmitTime = 0.05f, MinAngle = 0.004f, SoftDistance = 2f,
            }, p, along, "ChaffWake");
            // same soft torn wisps as the cloud body: the haze atlas is 2x2 (with the smoke default of 4 each card
            // showed a quarter of a wisp, cut off with straight edges)
            wake.DrawMat.SetShaderParameter("atlas", HazeTex);
            wake.DrawMat.SetShaderParameter("atlas_grid", 2f);
            Silver(wake.DrawMat);
        }
        var flare = F.Make(new F.Spec
        {
            Amount = 1400, LifeMin = 0.8f, LifeMax = 1.4f, EmitBox = new Vector3(4f, 0, 0), Direction = Vector3.Up, Spread = 40f,
            SpeedMin = 4f, SpeedMax = 16f, Tau = 0.5f, Wind = _wind, Swirl = 1f, SizeStart = 0.07f, SizeEnd = 0.07f, FadeIn = 0.02f, FadeOut = 0.5f,
            Opacity = fade, VisibleRadius = 3000f, Spin = 0f,
        }, "ChaffFlare");
        flare.DrawMat = GlintMaterial(Settings.FarBoost);
        flare.DrawMat.SetShaderParameter("intensity", 45f);
        flare.DrawMat.SetShaderParameter("sharpness", 0.25f);
        ((QuadMesh)flare.DrawPass1).Material = flare.DrawMat;
        flare.OneShot = true;
        flare.Explosiveness = 0.9f;
        world.AddChild(flare);
        flare.GlobalTransform = new Transform3D(along * Basis.FromScale(new Vector3(1f, 5f, 1f)), at - dir * 18f);
        flare.Restart();
        flare.Emitting = true;
        F.FreeAfter(flare, 2.5f);
    }
}
