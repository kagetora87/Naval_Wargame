using Godot;
using F = NavalWargame.Weapons.Fx.Fx;

namespace NavalWargame.Weapons.Gun;

/// <summary>
/// Effects of the 57 mm gun (docs/specs/gun_57mm_design_spec.md): muzzle flash and faint smoke, the 3P proximity
/// airburst with its fragment cone and peppered water, an impact on a ship, and a shell landing in the sea.
/// Sizes are the spec's estimates; the muzzle flash and smoke scale with the Look settings.
/// </summary>
public static class GunFx
{
    // Takeru's generated takes (Generated Assets/57mm on his PC), trimmed and levelled to mono ogg.
    /// <summary>One shot heard close to the gun.</summary>
    public static readonly Sfx.Def Report = new() { Takes = new[] { "gun57_report_1.ogg", "gun57_report_2.ogg", "gun57_report_3.ogg" }, Db = 0f, UnitSize = 110f, MaxDistance = 6000f, PitchRand = 0.05f };
    /// <summary>The rolling sound of a burst from far off: played once when a burst starts, carries further than the shots.</summary>
    public static readonly Sfx.Def BurstFar = new() { Takes = new[] { "gun57_burst_far_1.ogg", "gun57_burst_far_2.ogg" }, Db = -6f, UnitSize = 220f, MaxDistance = 9000f, PitchRand = 0.04f };
    public static readonly Sfx.Def BurstSound = new() { Takes = new[] { "gun57_airburst_1.ogg", "gun57_airburst_2.ogg", "gun57_airburst_3.ogg" }, Db = -3f, UnitSize = 90f, MaxDistance = 5000f, PitchRand = 0.08f };
    public static readonly Sfx.Def HullHit = new() { Takes = new[] { "gun57_hull_hit_1.ogg", "gun57_hull_hit_2.ogg", "gun57_hull_hit_3.ogg" }, Db = -2f, UnitSize = 100f, MaxDistance = 5000f, PitchRand = 0.08f };
    public static readonly Sfx.Def SplashSound = new() { Takes = new[] { "gun57_splash_1.ogg", "gun57_splash_2.ogg", "gun57_splash_3.ogg" }, Db = -6f, UnitSize = 60f, MaxDistance = 3000f, PitchRand = 0.1f };

    private static GradientTexture2D _flashTex;
    private static GradientTexture2D FlashTex => _flashTex ??= new GradientTexture2D
    {
        Width = 64, Height = 64, Fill = GradientTexture2D.FillEnum.Radial, FillFrom = new Vector2(0.5f, 0.5f), FillTo = new Vector2(1f, 0.5f),
        Gradient = new Gradient
        {
            Offsets = new[] { 0f, 0.22f, 0.55f, 1f },
            Colors = new[] { new Color(1f, 1f, 1f), new Color(1f, 0.95f, 0.8f), new Color(0.75f, 0.33f, 0.08f), new Color(0f, 0f, 0f) },
        },
    };

    /// <summary>A flash that is on screen on the very frame it is made: a camera-facing additive card with a white-hot
    /// core and an orange rim, at full size at once, fading over life. (Particle bursts start a frame or two late on a
    /// real GPU, so a flash made only of particles has no bright first instant.)</summary>
    public static void FlashCard(Node world, Vector3 at, float size, float life, float energy = 6f)
    {
        var mat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, BlendMode = BaseMaterial3D.BlendModeEnum.Add,
            BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled, AlbedoTexture = FlashTex,
            AlbedoColor = new Color(energy, energy, energy), DisableReceiveShadows = true, DisableFog = true,
        };
        var card = new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = new Vector2(size, size) }, MaterialOverride = mat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Name = "GunFlashCard",
        };
        world.AddChild(card);
        card.GlobalPosition = at;
        var tw = card.CreateTween();
        tw.TweenProperty(mat, "albedo_color", new Color(0f, 0f, 0f), life).SetEase(Tween.EaseType.In).SetTrans(Tween.TransitionType.Quad);
        tw.TweenCallback(Callable.From(card.QueueFree));
    }

    /// <summary>Flash, light and a faint puff at the muzzle. dir = barrel axis; shipVel is carried by the smoke.
    /// burstStart = first round after a pause (adds the far-off burst sound).</summary>
    public static void Muzzle(Node world, Vector3 at, Vector3 dir, Vector3 shipVel, NavalGunSettings s, bool burstStart = false)
    {
        float k = s.MuzzleFlashSize, ft = Mathf.Max(s.MuzzleFlashTime, 0.03f);
        Basis along = Explosion.BasisFromY(dir);
        // flash: a 1 m ball at the muzzle and a 2 m by 0.7 m spike ahead of it, seen for MuzzleFlashTime
        F.Burst(world, new F.Spec
        {
            Amount = 1, LifeMin = ft * 0.9f, LifeMax = ft, EmitBox = Vector3.Zero, SpeedMin = 0, SpeedMax = 0, Tau = 100f,
            SizeStart = 1.1f * k, SizeEnd = 1.3f * k, Draw = F.Draw.Glow, Intensity = 7f, CoolTime = ft, HotColor = new Color(1f, 0.97f, 0.88f),
            ColdColor = new Color(1f, 0.75f, 0.4f), VisibleRadius = 15f, EmitTime = 0f, FixedFps = 60, Velocity = shipVel, Inherit = 1f, MinAngle = 0.004f,
        }, at + dir * 0.3f * k, default, "GunFlashBall");
        var spike = F.Flame(16f, new Color(1f, 0.98f, 0.9f), new Color(1f, 0.88f, 0.55f), new Color(1f, 0.6f, 0.2f), 0f);
        world.AddChild(spike);
        // the flame cone runs base z=0 -> tip z=1; point +Z along the barrel
        spike.GlobalTransform = new Transform3D(Basis.LookingAt(-dir, Vector3.Up) * Basis.FromScale(new Vector3(0.3f * k, 0.3f * k, 2.0f * k)), at);   // scale along the cone's own axes (Basis.Scaled scales in world axes and flattens it to a disc)
        F.FreeAfter(spike, ft);      // particle bursts start a frame or two late on a real GPU: the cone covers the gap
        F.Light(world, at + dir * 0.6f, new Color(1f, 0.85f, 0.6f), 12f * k, 5f, ft * 0.4f, ft);
        // faint smoke: a pale puff, 1 m growing to 3 m, gone in about 1.5 s, carried a little by the muzzle blast
        if (s.MuzzleSmoke > 0.01f)
            F.Burst(world, new F.Spec
            {
                Amount = 9, LifeMin = 1.0f, LifeMax = 1.5f, EmitSphere = false, EmitBox = new Vector3(0.2f, 1.6f, 0.2f), Direction = Vector3.Up, Spread = 14f, SpeedMin = 2f, SpeedMax = 4f,
                Tau = 0.25f, Wind = F.WindVelocity(), Velocity = shipVel, Inherit = 0.8f, RiseStart = 0.4f, RiseEnd = 0.3f, Swirl = 0.4f,
                SizeStart = 0.9f, SizeEnd = 2.6f, SizeRand = 0.3f, GrowthPow = 1.6f, FadeIn = 0.05f, FadeOut = 0.8f, Opacity = s.MuzzleSmoke,
                ColorStart = new Color(0.62f, 0.62f, 0.61f), ColorEnd = new Color(0.7f, 0.7f, 0.7f), Translucency = 0.8f, Roundness = 0.1f,
                VisibleRadius = 12f, EmitTime = 0.06f, SoftDistance = 0.3f, FixedFps = 30,
            }, at + dir * 2.2f, along, "GunSmoke");
        Sfx.Play(world, Report, at);
        if (burstStart) Sfx.Play(world, BurstFar, at);
    }

    /// <summary>3P proximity airburst at p, flying along dir: flash, dark puff, forward fragment cone and the
    /// peppered patch where the fragments reach the sea. reach = the fragments' damaging distance (m).</summary>
    public static void Airburst(Node world, Vector3 p, Vector3 dir, float coneDeg, float reach)
    {
        Basis along = Explosion.BasisFromY(dir);
        F.Light(world, p, new Color(1f, 0.82f, 0.55f), 9f, 4f, 0.03f, 0.08f);
        FlashCard(world, p, 3.2f, 0.1f);
        F.Burst(world, new F.Spec
        {
            Amount = 2, LifeMin = 0.08f, LifeMax = 0.09f, EmitBox = Vector3.Zero, SpeedMin = 0, SpeedMax = 0, Tau = 100f,
            SizeStart = 1.3f, SizeEnd = 1.8f, Draw = F.Draw.Glow, Intensity = 6f, CoolTime = 0.09f, HotColor = new Color(1f, 0.93f, 0.8f),
            ColdColor = new Color(1f, 0.6f, 0.25f), VisibleRadius = 15f, EmitTime = 0f, FixedFps = 60, MinAngle = 0.005f,
        }, p, default, "GunBurstFlash");
        // dark grey puff, 1.5 m growing to 4 m, gone in about 3 s
        F.Burst(world, new F.Spec
        {
            Amount = 7, LifeMin = 2.4f, LifeMax = 3.2f, EmitBox = new Vector3(0.3f, 0, 0), Direction = Vector3.Up, Spread = 80f, SpeedMin = 1f, SpeedMax = 3f,
            Tau = 0.4f, Wind = F.WindVelocity(), RiseStart = 0.3f, RiseEnd = 0.2f, Swirl = 0.4f, SizeStart = 1.4f, SizeEnd = 4f, SizeRand = 0.3f, GrowthPow = 1.5f,
            FadeIn = 0.02f, FadeOut = 0.7f, Opacity = 0.6f, ColorStart = new Color(0.3f, 0.29f, 0.28f), ColorEnd = new Color(0.46f, 0.45f, 0.44f),
            Translucency = 0.5f, VisibleRadius = 20f, EmitTime = 0.03f, SoftDistance = 0.5f,
            FixedFps = 30, MinAngle = 0.005f,
        }, p, along, "GunBurstSmoke");
        // fragments: fast short streaks in the forward cone
        F.Burst(world, new F.Spec
        {
            Amount = 70, LifeMin = 0.08f, LifeMax = 0.15f, EmitBox = Vector3.Zero, Direction = Vector3.Up, Spread = coneDeg, SpeedMin = 150f, SpeedMax = 260f,
            Tau = 0.3f, SizeStart = 0.06f, SizeEnd = 0.03f, AlignVelocity = true, Stretch = 0.007f, Draw = F.Draw.Spark, Intensity = 9f, CoolTime = 0.1f,
            MinAngle = 0.002f, VisibleRadius = reach + 10f, EmitTime = 0f, FloorY = 0f, FixedFps = 60,
        }, p, along, "GunFragments");
        Pepper(world, p, dir, coneDeg, reach * 1.7f);
        Sfx.Play(world, BurstSound, p);
    }

    /// <summary>Pin splashes where the fragment cone meets the sea: an elliptical patch ahead of the burst,
    /// thrown up over 0.15 s and gone within about 0.7 s.</summary>
    public static void Pepper(Node world, Vector3 p, Vector3 dir, float coneDeg, float maxReach)
    {
        float h = Mathf.Max(p.Y, 0.3f);
        Vector3 flat = (dir with { Y = 0 }).Normalized();
        if (flat.LengthSquared() < 0.01f) flat = Vector3.Forward;
        // the cone axis dips with the flight path; its lower edge reaches the water first
        float dip = Mathf.Asin(Mathf.Clamp(-dir.Normalized().Y, -1f, 1f));
        float lowEdge = dip + Mathf.DegToRad(coneDeg);
        float near = lowEdge > 0.05f ? Mathf.Min(h / Mathf.Tan(lowEdge), maxReach * 0.5f) : maxReach * 0.4f;
        float far = maxReach;
        float len = Mathf.Max(far - near, 4f);
        float wid = Mathf.Max(len * 0.45f, 4f);
        Vector3 centre = (p with { Y = 0.05f }) + flat * (near + len * 0.5f);
        var basis = new Basis(flat.Cross(Vector3.Up), Vector3.Up, -flat);
        F.Burst(world, new F.Spec
        {
            Amount = 700, LifeMin = 0.2f, LifeMax = 0.42f, EmitSphere = false, EmitBox = new Vector3(wid * 0.5f, 0f, len * 0.5f), Direction = Vector3.Up, Spread = 12f,
            SpeedMin = 1.5f, SpeedMax = 4.5f, Tau = 6f, Gravity = new Vector3(0, -9.8f, 0), SizeStart = 0.1f, SizeEnd = 0.26f, SizeRand = 0.7f, GrowthPow = 1f,
            FadeIn = 0.02f, FadeOut = 0.5f, Opacity = 0.9f, ColorStart = new Color(0.95f, 0.96f, 0.98f), ColorEnd = new Color(0.92f, 0.94f, 0.96f),
            Roundness = 0.5f, Translucency = 0.6f, VisibleRadius = far + 10f, EmitTime = 0.15f, FloorY = -0.1f, MinAngle = 0.002f, FixedFps = 30,
        }, centre, basis, "GunPepper");
        F.Burst(world, new F.Spec
        {
            Amount = 14, LifeMin = 0.5f, LifeMax = 0.8f, EmitSphere = false, EmitBox = new Vector3(wid * 0.4f, 0f, len * 0.4f), Direction = Vector3.Up, Spread = 30f,
            SpeedMin = 0.3f, SpeedMax = 0.8f, Tau = 1f, SizeStart = 2.2f, SizeEnd = 3.6f, SizeRand = 0.3f, GrowthPow = 1f, FadeIn = 0.1f, FadeOut = 0.7f, Opacity = 0.16f,
            ColorStart = new Color(0.93f, 0.95f, 0.97f), ColorEnd = new Color(0.93f, 0.95f, 0.97f), Roundness = 0.1f, Translucency = 0.9f,
            VisibleRadius = far + 10f, EmitTime = 0.12f, SoftDistance = 0.6f, MinAngle = 0.002f, FixedFps = 30,
        }, centre + Vector3.Up * 0.3f, basis, "GunPepperMist");
    }

    /// <summary>Fragments striking a boat: a few sparks and chips at a point on its hull.</summary>
    public static void FragmentStrike(Node world, Vector3 at, Vector3 normal)
    {
        F.Burst(world, new F.Spec
        {
            Amount = 12, LifeMin = 0.1f, LifeMax = 0.3f, EmitBox = Vector3.Zero, Direction = Vector3.Up, Spread = 60f, SpeedMin = 4f, SpeedMax = 12f, Tau = 1f,
            Gravity = new Vector3(0, -9.8f, 0), SizeStart = 0.03f, SizeEnd = 0.02f, AlignVelocity = true, Stretch = 0.01f, Draw = F.Draw.Spark,
            Intensity = 8f, CoolTime = 0.25f, MinAngle = 0.0016f, VisibleRadius = 12f, EmitTime = 0.02f, FixedFps = 60,
        }, at, Explosion.BasisFromY(normal), "FragSparks");
    }

    /// <summary>Impact-fuzed round bursting on a ship's plating: 1.5 m flash, a grey puff growing to 5 m, sparks.</summary>
    public static void ShipImpact(Node world, Vector3 at, Vector3 normal)
    {
        Basis outward = Explosion.BasisFromY(normal);
        F.Light(world, at + normal * 0.8f, new Color(1f, 0.82f, 0.55f), 5f, 4f, 0.03f, 0.08f);
        FlashCard(world, at + normal * 0.5f, 3.4f, 0.1f);
        F.Burst(world, new F.Spec
        {
            Amount = 2, LifeMin = 0.08f, LifeMax = 0.09f, EmitBox = Vector3.Zero, SpeedMin = 0, SpeedMax = 0, Tau = 100f,
            SizeStart = 1.5f, SizeEnd = 2f, Draw = F.Draw.Glow, Intensity = 6f, CoolTime = 0.09f, HotColor = new Color(1f, 0.93f, 0.8f),
            ColdColor = new Color(1f, 0.6f, 0.25f), VisibleRadius = 15f, EmitTime = 0f, FixedFps = 60, MinAngle = 0.005f,
        }, at + normal * 0.4f, default, "GunHitFlash");
        F.Burst(world, new F.Spec
        {
            Amount = 8, LifeMin = 2.4f, LifeMax = 3.2f, EmitBox = new Vector3(0.3f, 0, 0), Direction = Vector3.Up, Spread = 35f, SpeedMin = 3f, SpeedMax = 7f,
            Tau = 0.5f, Wind = F.WindVelocity(), RiseStart = 0.5f, RiseEnd = 0.4f, Swirl = 0.4f, SizeStart = 1.6f, SizeEnd = 5f, SizeRand = 0.3f, GrowthPow = 1.6f,
            FadeIn = 0.02f, FadeOut = 0.6f, Opacity = 0.7f, ColorStart = new Color(0.42f, 0.42f, 0.42f), ColorEnd = new Color(0.56f, 0.56f, 0.56f),
            Translucency = 0.35f, VisibleRadius = 25f, EmitTime = 0.05f, SoftDistance = 0.4f,
            FixedFps = 30, MinAngle = 0.003f, AlwaysProcess = true,
        }, at + normal * 0.8f, outward, "GunHitSmoke");
        F.Burst(world, new F.Spec
        {
            Amount = 24, LifeMin = 0.2f, LifeMax = 0.6f, EmitBox = Vector3.Zero, Direction = Vector3.Up, Spread = 60f, SpeedMin = 10f, SpeedMax = 30f, Tau = 1f,
            Gravity = new Vector3(0, -9.8f, 0), SizeStart = 0.05f, SizeEnd = 0.03f, AlignVelocity = true, Stretch = 0.008f, Draw = F.Draw.Spark,
            Intensity = 9f, CoolTime = 0.4f, MinAngle = 0.0016f, VisibleRadius = 30f, EmitTime = 0.03f, FloorY = -0.3f, FixedFps = 60,
        }, at + normal * 0.2f, outward, "GunHitSparks");
        Sfx.Play(world, HullHit, at);
    }

    /// <summary>A shell landing in the sea: a thin white column about 4 m high that is up within 0.3 s and has
    /// fallen back by about 1 s (fine spray streaks around a soft core), and a low patch of foam that lingers about 2.5 s.</summary>
    public static void SeaSplash(Node world, Vector3 at)
    {
        at = at with { Y = 0f };
        // core: small soft puffs thrown up hard and braked by the air, so the column stands at once and then falls
        F.Burst(world, new F.Spec
        {
            Amount = 26, LifeMin = 0.55f, LifeMax = 0.95f, EmitBox = new Vector3(0.25f, 0, 0), Direction = Vector3.Up, Spread = 5f, SpeedMin = 8f, SpeedMax = 26f,
            Tau = 0.16f, Gravity = new Vector3(0, -9.8f, 0), SizeStart = 0.35f, SizeEnd = 0.8f, SizeRand = 0.4f, GrowthPow = 1f, FadeIn = 0.01f, FadeOut = 0.6f,
            Opacity = 0.6f, ColorStart = new Color(0.93f, 0.95f, 0.97f), ColorEnd = new Color(0.9f, 0.92f, 0.95f), Roundness = 0.15f, Translucency = 0.9f,
            FloorY = -0.3f, VisibleRadius = 25f, EmitTime = 0.05f, SoftDistance = 0.3f, MinAngle = 0.003f, FixedFps = 30,
        }, at, default, "GunSplashColumn");
        // spray: thin white streaks along their own flight, which is what makes it read as water and not smoke
        F.Burst(world, new F.Spec
        {
            Amount = 90, LifeMin = 0.45f, LifeMax = 0.9f, EmitBox = new Vector3(0.3f, 0, 0), Direction = Vector3.Up, Spread = 9f, SpeedMin = 6f, SpeedMax = 30f,
            Tau = 0.2f, Gravity = new Vector3(0, -9.8f, 0), SizeStart = 0.05f, SizeEnd = 0.035f, AlignVelocity = true, Stretch = 0.035f, Draw = F.Draw.Spark,
            Intensity = 1.1f, CoolTime = 100f, HotColor = new Color(0.9f, 0.93f, 0.96f), ColdColor = new Color(0.9f, 0.93f, 0.96f),
            MinAngle = 0.0012f, VisibleRadius = 25f, EmitTime = 0.06f, FloorY = -0.1f, FixedFps = 60,
        }, at, default, "GunSplashSpray");
        // foam: a low flat patch on the water
        F.Burst(world, new F.Spec
        {
            Amount = 8, LifeMin = 2.0f, LifeMax = 2.8f, EmitSphere = false, EmitBox = new Vector3(1.2f, 0f, 1.2f), Direction = Vector3.Up, Spread = 85f, SpeedMin = 0.1f, SpeedMax = 0.3f,
            Tau = 0.5f, SizeStart = 0.9f, SizeEnd = 1.5f, FadeIn = 0.15f, FadeOut = 0.7f, Opacity = 0.4f, GrowthPow = 1f,
            ColorStart = new Color(0.92f, 0.94f, 0.96f), ColorEnd = new Color(0.9f, 0.92f, 0.95f), Roundness = 0.1f, Translucency = 0.9f, VisibleRadius = 25f, EmitTime = 0.2f,
            SoftDistance = 0.2f, MinAngle = 0.003f, FixedFps = 30,
        }, at, default, "GunSplashFoam");
        Sfx.Play(world, SplashSound, at);
    }
}
