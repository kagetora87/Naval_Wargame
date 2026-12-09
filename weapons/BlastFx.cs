using System;
using Godot;
using NavalWargame.Ships;
using F = NavalWargame.Weapons.Fx.Fx;

namespace NavalWargame.Weapons;

/// <summary>Shipboard blast tiers (docs/specs/explosions_design_spec.md section 1). Each tier changes form, not only
/// scale: Heavy adds secondary bursts and a waterline splash, VeryHeavy a far-side blow-out, mushroom head and
/// pressure ring, Massive a vent column up through the decks, blow-outs both sides, high plates and many secondaries.</summary>
public enum ShipBlastTier { Light, Medium, Heavy, VeryHeavy, Massive }

/// <summary>Underwater blasts (spec section 2): NearMiss (shell/small charge just under the surface), Shallow
/// (heavyweight torpedo or contact mine under a keel), Deep (moored/bottom mine, depth charge).</summary>
public enum UnderwaterBlastKind { NearMiss, Shallow, Deep }

/// <summary>Projectile splashes on the sea by calibre (spec section 3).</summary>
public enum SplashTier { Small, Medium, Heavy }

/// <summary>
/// Graphics only: picks and plays the blast family. Nothing here reports to the damage rules (callers that
/// detonate a warhead still go through <see cref="Explosion.At"/> or <see cref="Blasts.Report"/>).
/// Water reads as water, not smoke: velocity-aligned streaked sprites (fx_water.gdshader) that tear into strings
/// and droplets as they age, ballistic rise and a real fall, and foam stamped onto the sea (<see cref="Fx.SeaFoam"/>).
/// </summary>
public static class BlastFx
{
    // ------------------------------------------------------------------ tiers and sizes

    /// <summary>Linear effect size (Explosion.Size) for a shipboard tier: 1 = heavy anti-ship missile, 30 m fireball.</summary>
    public static float SizeOf(ShipBlastTier t) => t switch
    {
        ShipBlastTier.Light => 0.3f,
        ShipBlastTier.Medium => 0.55f,
        ShipBlastTier.Heavy => 1f,
        ShipBlastTier.VeryHeavy => 1.5f,
        _ => 2.1f,
    };

    /// <summary>Tier for an effect size (older callers that pass only a size).</summary>
    public static ShipBlastTier TierOf(float size) =>
        size < 0.42f ? ShipBlastTier.Light : size < 0.78f ? ShipBlastTier.Medium : size < 1.25f ? ShipBlastTier.Heavy
        : size < 1.8f ? ShipBlastTier.VeryHeavy : ShipBlastTier.Massive;

    /// <summary>A starting point for picking a tier from warhead mass (kg of the whole warhead). Takeru picks per
    /// warhead in the end; this is only the default.</summary>
    public static ShipBlastTier TierForWarheadKg(float kg) =>
        kg < 50f ? ShipBlastTier.Light : kg < 180f ? ShipBlastTier.Medium : kg < 500f ? ShipBlastTier.Heavy
        : kg < 1000f ? ShipBlastTier.VeryHeavy : ShipBlastTier.Massive;

    /// <summary>Splash tier for a gun calibre in mm.</summary>
    public static SplashTier SplashForCalibre(float mm) => mm < 70f ? SplashTier.Small : mm < 140f ? SplashTier.Medium : SplashTier.Heavy;

    /// <summary>Column height (m) for a splash tier; size01 picks within the tier's range.</summary>
    public static float SplashHeight(SplashTier t, float size01 = 0.5f) => t switch
    {
        SplashTier.Small => Mathf.Lerp(3.5f, 6f, size01),
        SplashTier.Medium => Mathf.Lerp(12f, 22f, size01),
        _ => Mathf.Lerp(30f, 45f, size01),
    };

    // ------------------------------------------------------------------ splashes

    /// <summary>A projectile splash: narrow streaked column with a jagged crown of thin jets, side jets, droplets,
    /// a short mist skirt (medium and up) and a foam ring. dir = the round's flight direction (column leans with it).</summary>
    public static void Splash(Node world, Vector3 at, SplashTier tier, float size01 = 0.5f, Vector3 dir = default)
    {
        float h = SplashHeight(tier, size01);
        Vector3 lean = Horizontal(dir) * Mathf.Tan(Mathf.DegToRad(10f));
        Column(world, at with { Y = 0f }, h, h / 3.2f, lean, foam: true, mist: tier != SplashTier.Small);
    }

    /// <summary>
    /// One water column of apex height h (m) and width w (m), leaning by the horizontal vector lean (tan of the
    /// angle). Rises fast and falls under gravity; the crown is separate thin jets of uneven height.
    /// </summary>
    public static void Column(Node world, Vector3 at, float h, float w, Vector3 lean = default, bool foam = true, bool mist = true,
        float opacity = 1f, int crown = -1)
    {
        h = Mathf.Max(h, 1f);
        w = Mathf.Max(w, 0.4f);
        float tau = 0.8f + 0.03f * h;                       // air drag: rise is quicker than ballistic, fall stays fast
        const float g = 9.8f;
        float v0 = V0ForApex(h, tau, g);
        float tApex = tau * Mathf.Log(1f + v0 / (g * tau));
        float life = tApex * 2.6f + 0.3f;                   // the water surface (FloorY) ends most of them sooner
        Vector3 up = (Vector3.Up + lean).Normalized();
        Basis b = Explosion.BasisFromY(up);
        int nBody = Mathf.Clamp(Mathf.RoundToInt(4 + h * 0.3f), 4, 34);
        int nCrown = crown > 0 ? crown : Mathf.Clamp(Mathf.RoundToInt(2 + h / 8f), 2, 8);
        int nDrops = Mathf.Clamp(Mathf.RoundToInt(6 + h * 0.9f), 6, 70);
        float minAng = 0.0025f;

        // core: wide streaked chunks filling the column from the base to near the top
        float bs = w * 0.6f;
        F.Burst(world, new F.Spec
        {
            Amount = nBody, LifeMin = life * 0.8f, LifeMax = life, EmitBox = new Vector3(w * 0.18f, 0, 0), Direction = Vector3.Up, Spread = 3.5f,
            SpeedMin = v0 * 0.35f, SpeedMax = v0 * 0.95f, Tau = tau, Gravity = new Vector3(0, -g, 0), SizeStart = bs, SizeEnd = bs * 1.45f, SizeRand = 0.25f,
            GrowthPow = 1f, FadeIn = 0.02f, FadeOut = 0.5f, Opacity = 0.95f * opacity, ColorStart = new Color(0.97f, 0.98f, 0.99f), ColorEnd = new Color(0.94f, 0.96f, 0.97f),
            AlignVelocity = true, Stretch = 2.2f * bs / v0, Draw = F.Draw.Water, WaterFrames = F.WaterFrames.Body, Erode = 0.85f, Edge = 0.2f, Solid = 0.75f,
            Roundness = 0.45f, Translucency = 0.6f, SoftDistance = Mathf.Min(1.5f, w * 0.4f), MinAngle = minAng, Spin = 0f,
            FloorY = -0.4f, VisibleRadius = h * 2f + 30f, EmitTime = 0.06f + 0.004f * h, FixedFps = 60,
        }, at, b, "WaterColumn");
        // crown: thin tapering jets thrown highest, fanned a little, uneven heights
        float js = w * 0.32f;
        F.Burst(world, new F.Spec
        {
            Amount = nCrown, LifeMin = life * 0.85f, LifeMax = life, EmitBox = new Vector3(w * 0.25f, 0, 0), Direction = Vector3.Up, Spread = 9f,
            SpeedMin = v0 * 0.82f, SpeedMax = v0 * 1.05f, Tau = tau, Gravity = new Vector3(0, -g, 0), SizeStart = js, SizeEnd = js * 1.4f, SizeRand = 0.35f,
            GrowthPow = 1f, FadeIn = 0.02f, FadeOut = 0.45f, Opacity = 0.95f * opacity, ColorStart = new Color(0.97f, 0.98f, 0.99f), ColorEnd = new Color(0.93f, 0.95f, 0.97f),
            AlignVelocity = true, Stretch = 5f * js / v0, Draw = F.Draw.Water, WaterFrames = F.WaterFrames.Jet, Erode = 0.9f, Edge = 0.22f, Solid = 0.45f,
            Roundness = 0.35f, Translucency = 0.7f, SoftDistance = 0.8f, MinAngle = minAng, Spin = 0f,
            FloorY = -0.4f, VisibleRadius = h * 2f + 30f, EmitTime = 0.04f + 0.003f * h, FixedFps = 60,
        }, at, b, "WaterCrown");
        // side jets: thin streaks thrown outward at 20-50 deg to a third of the height
        if (h >= 8f)
        {
            F.Burst(world, new F.Spec
            {
                Amount = Mathf.Clamp(Mathf.RoundToInt(3 + h * 0.15f), 4, 12), LifeMin = tApex * 1.6f, LifeMax = tApex * 2.2f, EmitBox = new Vector3(w * 0.3f, 0, 0),
                Direction = Vector3.Up, Spread = 48f, SpeedMin = v0 * 0.45f, SpeedMax = v0 * 0.65f, Tau = tau * 1.4f, Gravity = new Vector3(0, -g, 0),
                SizeStart = js * 0.6f, SizeEnd = js * 0.8f, GrowthPow = 1f, FadeIn = 0.02f, FadeOut = 0.25f, Opacity = 0.8f * opacity,
                ColorStart = new Color(0.96f, 0.97f, 0.98f), ColorEnd = new Color(0.93f, 0.95f, 0.97f), AlignVelocity = true, Stretch = 4f * js * 0.6f / v0,
                Draw = F.Draw.Water, WaterFrames = F.WaterFrames.Jet, Erode = 0.85f, Edge = 0.22f, Solid = 0.4f, Roundness = 0.3f, Translucency = 0.75f,
                SoftDistance = 0.5f, MinAngle = minAng, Spin = 0f, FloorY = -0.3f, VisibleRadius = h * 2f + 30f, EmitTime = 0.05f, FixedFps = 60,
            }, at, b, "WaterSideJets");
        }
        // droplet grain: shed from the whole column, falling on their own arcs
        float ds = Mathf.Max(0.35f, w * 0.35f);
        F.Burst(world, new F.Spec
        {
            Amount = nDrops, LifeMin = life * 0.7f, LifeMax = life * 1.05f, EmitBox = new Vector3(w * 0.3f, 0, 0), Direction = Vector3.Up, Spread = 22f,
            SpeedMin = v0 * 0.3f, SpeedMax = v0 * 1.0f, Tau = tau * 1.6f, Gravity = new Vector3(0, -g, 0), SizeStart = ds, SizeEnd = ds * 1.2f, SizeRand = 0.4f,
            GrowthPow = 1f, FadeIn = 0.03f, FadeOut = 0.4f, Opacity = 0.85f * opacity, ColorStart = new Color(0.97f, 0.98f, 0.99f), ColorEnd = new Color(0.95f, 0.96f, 0.98f),
            AlignVelocity = true, Stretch = 3f * ds / v0, Draw = F.Draw.Water, WaterFrames = F.WaterFrames.Drops, Erode = 0.5f, Edge = 0.2f, Solid = 0.9f,
            Roundness = 0.2f, Translucency = 0.8f, SoftDistance = 0.4f, MinAngle = minAng * 0.8f, Spin = 0f,
            FloorY = -0.3f, VisibleRadius = h * 2f + 30f, EmitTime = 0.12f + 0.005f * h, FixedFps = 60,
        }, at, b, "WaterDrops");
        // short low mist skirt at the foot (gone within ~2 s): grainy, never a billowing cloud
        if (mist)
        {
            float ms = w * 1.1f;
            F.Burst(world, new F.Spec
            {
                Amount = Mathf.Clamp(Mathf.RoundToInt(3 + h * 0.15f), 3, 12), LifeMin = 1.2f + 0.03f * h, LifeMax = 2f + 0.05f * h, EmitBox = new Vector3(w * 0.5f, 0, 0),
                Direction = Vector3.Up, Spread = 60f, SpeedMin = 1f, SpeedMax = 2f + 0.15f * h, Tau = 0.6f, Gravity = new Vector3(0, -2.5f, 0), Wind = F.WindVelocity(0.5f),
                SizeStart = ms, SizeEnd = ms * 1.5f, GrowthPow = 1.5f, FadeIn = 0.05f, FadeOut = 0.6f, Opacity = 0.35f * opacity,
                ColorStart = new Color(0.86f, 0.9f, 0.93f), ColorEnd = new Color(0.86f, 0.9f, 0.93f), Draw = F.Draw.Water, WaterFrames = F.WaterFrames.Mist,
                Erode = 0.4f, Edge = 0.35f, Solid = 0f, Roundness = 0.6f, Translucency = 0.8f, SoftDistance = 1.5f, MinAngle = minAng, Spin = 0.1f,
                VisibleRadius = h * 2f + 30f, EmitTime = 0.3f, FixedFps = 30,
            }, at + Vector3.Up * (0.12f * h), b, "WaterSkirt");
        }
        if (foam) SeaFoam(world, at, h);
        // a bright low spray skirt at the foot (ref3): white water churned up round the base of the column
        if (h >= 8f) Billow(world, at, h * 0.15f, w * 1.0f, default, 0.7f, Mathf.Clamp(Mathf.RoundToInt(3 + h * 0.12f), 3, 8), 1.1f + 0.03f * h, g: 9.8f);
    }

    /// <summary>Foam ring and patch for a column of height h.</summary>
    private static void SeaFoam(Node world, Vector3 at, float h) =>
        Fx.SeaFoam.At(world, at, 0.3f * h + 1.5f, 0.6f * h + 8f, 2.2f, 0.45f, 0.4f + 0.02f * h);

    /// <summary>A raking sheet thrown along dir where something fast skims or blasts across the water (blow-outs,
    /// shallow misses): a line of short leaning jets 'length' long and about 'height' high.</summary>
    public static void Sheet(Node world, Vector3 at, Vector3 dir, float length, float height)
    {
        Vector3 d = Horizontal(dir);
        if (d == Vector3.Zero) d = Vector3.Forward;
        float tau = 0.8f;
        float v0 = V0ForApex(height, tau, 9.8f);
        Vector3 up = (Vector3.Up + d * 0.6f).Normalized();
        // emitter basis: Y = jet direction, Z along the sheet so the box spreads the jets along the line
        Vector3 side = d.Cross(Vector3.Up).Normalized();
        var b = new Basis(side, up, side.Cross(up));
        Vector3 mid = (at + d * length * 0.5f) with { Y = 0f };
        Vector3 box = new(1.5f, 0f, length * 0.5f);
        float js = Mathf.Max(1f, height * 0.3f);
        F.Burst(world, new F.Spec
        {
            Amount = Mathf.Clamp(Mathf.RoundToInt(length * 0.6f), 6, 40), LifeMin = 1.4f, LifeMax = 2.4f, EmitSphere = false, EmitBox = box,
            Direction = Vector3.Up, Spread = 14f, SpeedMin = v0 * 0.6f, SpeedMax = v0, Tau = tau, Gravity = new Vector3(0, -9.8f, 0),
            SizeStart = js, SizeEnd = js * 1.4f, SizeRand = 0.35f, GrowthPow = 1f, FadeIn = 0.02f, FadeOut = 0.25f, Opacity = 0.88f,
            ColorStart = new Color(0.96f, 0.97f, 0.98f), ColorEnd = new Color(0.93f, 0.95f, 0.97f), AlignVelocity = true, Stretch = 3f * js / v0,
            Draw = F.Draw.Water, WaterFrames = F.WaterFrames.Jet, Erode = 0.7f, Edge = 0.16f, Solid = 0.75f, Roundness = 0.35f, Translucency = 0.7f,
            SoftDistance = 0.8f, MinAngle = 0.0018f, Spin = 0f, FloorY = -0.3f, VisibleRadius = length + 60f, EmitTime = 0.25f, FixedFps = 60,
        }, mid, b, "WaterSheet");
        F.Burst(world, new F.Spec
        {
            Amount = Mathf.Clamp(Mathf.RoundToInt(length * 1.2f), 10, 70), LifeMin = 1.2f, LifeMax = 2.2f, EmitSphere = false, EmitBox = box,
            Direction = Vector3.Up, Spread = 25f, SpeedMin = v0 * 0.4f, SpeedMax = v0 * 1.05f, Tau = tau * 1.5f, Gravity = new Vector3(0, -9.8f, 0),
            SizeStart = js * 0.8f, SizeEnd = js, SizeRand = 0.4f, GrowthPow = 1f, FadeIn = 0.02f, FadeOut = 0.2f, Opacity = 0.85f,
            ColorStart = new Color(0.97f, 0.98f, 0.99f), ColorEnd = new Color(0.95f, 0.96f, 0.98f), AlignVelocity = true, Stretch = 1.5f * js / v0,
            Draw = F.Draw.Water, WaterFrames = F.WaterFrames.Drops, Erode = 0.5f, Edge = 0.2f, Solid = 0.9f, Roundness = 0.2f, Translucency = 0.8f,
            SoftDistance = 0.4f, MinAngle = 0.0015f, Spin = 0f, FloorY = -0.3f, VisibleRadius = length + 60f, EmitTime = 0.25f, FixedFps = 60,
        }, mid, b, "WaterSheetDrops");
        Fx.SeaFoam.At(world, mid, length * 0.55f, 8f + length * 0.15f, 0.8f, 0.3f, 0.5f);
    }

    /// <summary>
    /// The billowing white spray mass of an underwater eruption (ref2): lit cauliflower puffs in sea-spray white
    /// filling a plume of apex h and width w, thrown up with the jet, then hanging and sinking slowly (spray is light)
    /// while it swells. The streaked jets and droplets of <see cref="Column"/> give it its hard edges and fall.
    /// </summary>
    public static void Billow(Node world, Vector3 at, float h, float w, Vector3 lean = default, float opacity = 0.9f, int count = -1, float life = -1f,
        float g = 3.5f)
    {
        float tau = 0.7f + 0.02f * h;
        float v0 = V0ForApex(h, tau, g);
        int n = count > 0 ? count : Mathf.Clamp(Mathf.RoundToInt(6 + h * 0.22f), 6, 30);
        float lf = life > 0f ? life : 4f + h * 0.05f;
        Basis b = Explosion.BasisFromY((Vector3.Up + lean).Normalized());
        F.Burst(world, new F.Spec
        {
            Amount = n, LifeMin = lf * 0.75f, LifeMax = lf, EmitBox = new Vector3(w * 0.25f, 0, 0), Direction = Vector3.Up, Spread = 7f,
            SpeedMin = v0 * 0.3f, SpeedMax = v0 * 0.98f, Tau = tau, Gravity = new Vector3(0, -g, 0), Wind = F.WindVelocity(0.4f), Swirl = 0.8f,
            Entrain = w * 0.06f, SizeStart = w * 0.75f, SizeEnd = w * 1.7f, SizeRand = 0.3f, GrowthPow = 1.6f, FadeIn = 0.04f, FadeOut = 0.45f,
            Opacity = opacity, ColorStart = new Color(0.96f, 0.97f, 0.98f), ColorEnd = new Color(0.9f, 0.93f, 0.95f), Roundness = 0.45f,
            Translucency = 0.55f, Density = 1.15f, SoftDistance = 3f, MinAngle = 0.002f, Spin = 0.15f, VisibleRadius = h * 2f + 80f,
            EmitTime = 0.12f + 0.003f * h, FloorY = -2f, FixedFps = 30,
        }, at, b, "SprayBillow");
    }

    // ------------------------------------------------------------------ underwater

    /// <summary>
    /// Underwater explosion seen from above: flash through the water, shock ring, spray dome, fingered jets of uneven
    /// height, mist body, curtain fall-back and rain, base surge ring rolling out on the surface, foam patch.
    /// at = burst point (only X/Z are used; the effect sits on the surface). size01 picks within the kind's range.
    /// Graphics only: the caller reports the blast to the damage rules if it is a warhead.
    /// </summary>
    public static void Underwater(Node world, Vector3 at, UnderwaterBlastKind kind, float size01 = 0.5f)
    {
        Vector3 s = at with { Y = 0f };
        var rng = new RandomNumberGenerator();
        rng.Randomize();
        float H, baseR, domeR, domeH, surgeR, foamR, foamLife, plumeDelay, jetW;
        int jets;
        bool flash = true;
        switch (kind)
        {
            case UnderwaterBlastKind.NearMiss:
                H = Mathf.Lerp(15f, 30f, size01); jets = rng.RandiRange(3, 5); baseR = 3f; jetW = H * 0.28f; domeR = 5f; domeH = 2f;
                surgeR = 22f; foamR = 9f; foamLife = 13f; plumeDelay = 0.05f;
                break;
            case UnderwaterBlastKind.Deep:
                H = Mathf.Lerp(30f, 55f, size01); jets = rng.RandiRange(1, 3); baseR = 6f; jetW = H * 0.32f; domeR = 25f; domeH = 4f;
                surgeR = 110f; foamR = 48f; foamLife = 55f; plumeDelay = rng.RandfRange(1.1f, 1.6f); flash = false;
                break;
            default:
                H = Mathf.Lerp(80f, 120f, size01); jets = rng.RandiRange(6, 9); baseR = 16f; jetW = 10f; domeR = 20f; domeH = 9f;
                surgeR = 100f; foamR = 36f; foamLife = 50f; plumeDelay = 0.2f;
                break;
        }
        float scale = H / 100f;

        // 1. flash through the water (cyan-white, not fire) and the shock ring racing out
        if (flash)
            F.Light(world, s + Vector3.Up * 2f, new Color(0.72f, 0.93f, 1f), 30f + 50f * scale, 5f + 4f * scale, 0.08f, 0.35f);
        float ringR = kind == UnderwaterBlastKind.NearMiss ? 25f : 90f;
        var ring = new ShockRing { Scale = new Vector3(ringR / 60f, 1f, ringR / 60f) };
        world.AddChild(ring);
        ring.GlobalPosition = s + Vector3.Up * 0.3f;
        Fx.SeaFoam.At(world, s, ringR * 0.5f, 1.2f, 0.9f, 0.6f, 0.25f);

        // 2. spray dome: a low mound of short radial jets with a bright rim, and mist in it
        float dv = V0ForApex(domeH, 0.6f, 9.8f);
        F.Burst(world, new F.Spec
        {
            Amount = Mathf.Clamp(Mathf.RoundToInt(domeR * 2.2f), 12, 60), LifeMin = 0.9f, LifeMax = 1.5f, EmitBox = new Vector3(domeR * 0.55f, 0, 0),
            Direction = Vector3.Up, Spread = 65f, SpeedMin = dv * 0.6f, SpeedMax = dv * 1.1f, Tau = 0.6f, Gravity = new Vector3(0, -9.8f, 0),
            SizeStart = domeR * 0.22f, SizeEnd = domeR * 0.3f, SizeRand = 0.35f, GrowthPow = 1f, FadeIn = 0.02f, FadeOut = 0.3f, Opacity = 0.9f,
            ColorStart = new Color(0.97f, 0.98f, 0.99f), ColorEnd = new Color(0.93f, 0.95f, 0.97f), AlignVelocity = true, Stretch = 0.12f,
            Draw = F.Draw.Water, WaterFrames = F.WaterFrames.Jet, Erode = 0.65f, Edge = 0.16f, Solid = 0.75f, Roundness = 0.4f, Translucency = 0.7f,
            SoftDistance = 1f, MinAngle = 0.0018f, Spin = 0f, FloorY = -0.5f, VisibleRadius = 200f, EmitTime = 0.12f, FixedFps = 60,
        }, s, default, "UwDome");
        F.Burst(world, new F.Spec
        {
            Amount = Mathf.Clamp(Mathf.RoundToInt(domeR * 0.6f), 4, 16), LifeMin = 1.2f, LifeMax = 2.2f, EmitBox = new Vector3(domeR * 0.5f, 0, 0),
            Direction = Vector3.Up, Spread = 50f, SpeedMin = dv * 0.3f, SpeedMax = dv * 0.7f, Tau = 0.5f, Gravity = new Vector3(0, -2f, 0),
            SizeStart = domeR * 0.5f, SizeEnd = domeR * 0.75f, GrowthPow = 1.5f, FadeIn = 0.03f, FadeOut = 0.5f, Opacity = 0.55f,
            ColorStart = new Color(0.9f, 0.93f, 0.95f), ColorEnd = new Color(0.88f, 0.92f, 0.94f), Draw = F.Draw.Water, WaterFrames = F.WaterFrames.Mist,
            Erode = 0.4f, Edge = 0.3f, Solid = 0.2f, Roundness = 0.6f, Translucency = 0.8f, SoftDistance = 2f, MinAngle = 0.0018f,
            VisibleRadius = 200f, EmitTime = 0.15f, FixedFps = 30,
        }, s + Vector3.Up * domeH * 0.4f, default, "UwDomeMist");
        if (kind == UnderwaterBlastKind.Deep)
            Fx.SeaFoam.At(world, s, domeR * 1.1f, foamLife, 0.9f, 0.9f, 0.7f);   // the boil appears with the dome
        // the dome itself: a white mound heaving up at once (U3 slow and broad)
        Billow(world, s, domeH * 1.6f, domeR * 0.9f, default, 0.9f, Mathf.Clamp(Mathf.RoundToInt(domeR * 0.5f), 4, 14), 2.5f + domeR * 0.05f);

        // 3. jets: fingers of uneven height bursting through the dome, fanning outward
        for (int i = 0; i < jets; i++)
        {
            float ang = rng.Randf() * Mathf.Tau;
            float rr = i == 0 ? baseR * 0.25f * rng.Randf() : baseR * Mathf.Sqrt(rng.RandfRange(0.15f, 1f));
            Vector3 off = new(Mathf.Cos(ang) * rr, 0f, Mathf.Sin(ang) * rr);
            float hj = i == 0 ? H : H * rng.RandfRange(0.5f, 0.88f);
            float wj = jetW * rng.RandfRange(0.8f, 1.25f) * (i == 0 ? 1.15f : 1f);
            Vector3 lean = baseR > 0f ? off / baseR * Mathf.Tan(Mathf.DegToRad(rng.RandfRange(8f, 15f))) : Vector3.Zero;
            float delay = plumeDelay + rng.RandfRange(0f, 0.12f);
            int crown = kind == UnderwaterBlastKind.Deep ? 5 : 3;
            F.After(world, delay, () =>
            {
                Column(world, s + off, hj, wj, lean, foam: false, mist: false, crown: crown, opacity: 0.85f);
                Billow(world, s + off, hj * 0.6f, wj * 1.1f, lean, 0.8f, -1, 3.2f + hj * 0.02f, g: 7f);
            });
        }

        // 4. spray body: a broad billowing white mass round the jets' feet, swelling and partly enveloping a ship
        float bodyW = kind == UnderwaterBlastKind.NearMiss ? 16f : kind == UnderwaterBlastKind.Deep ? 70f : 115f;
        float bodyH = H * (kind == UnderwaterBlastKind.Deep ? 0.6f : 0.45f);
        F.After(world, plumeDelay + 0.1f, () =>
        {
            Billow(world, s, bodyH * 0.7f, bodyW * 0.4f, default, 0.85f, Mathf.Clamp(Mathf.RoundToInt(bodyW * 0.25f), 6, 28), 4.5f + 2f * scale, g: 6f);
            F.Burst(world, new F.Spec
            {
                Amount = Mathf.Clamp(Mathf.RoundToInt(bodyW * 0.2f), 5, 22), LifeMin = 5f + 2f * scale, LifeMax = 7f + 3f * scale, EmitBox = new Vector3(bodyW * 0.45f, 0, 0),
                Direction = Vector3.Up, Spread = 40f, SpeedMin = bodyH * 0.2f, SpeedMax = bodyH * 0.5f, Tau = 1.2f, Gravity = new Vector3(0, -1.5f, 0),
                Wind = F.WindVelocity(0.5f), Swirl = 1f, SizeStart = bodyW * 0.35f, SizeEnd = bodyW * 0.6f, SizeRand = 0.3f, GrowthPow = 1.5f, FadeIn = 0.1f,
                FadeOut = 0.55f, Opacity = 0.45f, ColorStart = new Color(0.93f, 0.95f, 0.96f), ColorEnd = new Color(0.88f, 0.91f, 0.93f), Roundness = 0.5f,
                Translucency = 0.6f, Density = 1f, SoftDistance = 4f, MinAngle = 0.002f, Spin = 0.1f, VisibleRadius = H * 2f + 80f, EmitTime = 0.5f, FixedFps = 30,
            }, s + Vector3.Up * 4f, default, "SprayBody");
        });

        // 5. curtain fall-back: the column collapses outward, so its sheets and rain are thrown out and down on
        //    diagonal arcs (outward speed + wind), staggered over ~1.5 s, never a straight vertical rain
        float tRise = plumeDelay + 0.75f * Mathf.Sqrt(H / 9.8f);
        F.After(world, tRise, () =>
        {
            float rw = Mathf.Max(baseR * 1.4f, jetW);
            F.Burst(world, new F.Spec
            {
                Amount = Mathf.Clamp(Mathf.RoundToInt(H * 0.25f), 6, 30), LifeMin = 2.5f, LifeMax = 3.5f + 1.5f * scale, EmitSphere = false,
                EmitBox = new Vector3(rw, H * 0.3f, rw), Direction = Vector3.Up, Spread = 40f, SpeedMin = 0f, SpeedMax = 5f, Radial = 6f + 0.08f * H,
                Tau = 2.5f, Wind = F.WindVelocity(0.6f), Gravity = new Vector3(0, -9.8f, 0), SizeStart = jetW * 0.35f, SizeEnd = jetW * 0.4f, SizeRand = 0.35f, GrowthPow = 1f, FadeIn = 0.15f,
                FadeOut = 0.25f, Opacity = 0.6f, ColorStart = new Color(0.94f, 0.96f, 0.97f), ColorEnd = new Color(0.92f, 0.94f, 0.96f),
                AlignVelocity = true, Stretch = 0.12f, Draw = F.Draw.Water, WaterFrames = F.WaterFrames.Jet, Erode = 0.65f, Edge = 0.18f, Solid = 0.6f,
                Roundness = 0.3f, Translucency = 0.8f, SoftDistance = 1f, MinAngle = 0.0018f, Spin = 0f, FloorY = -0.3f, VisibleRadius = H * 2f + 60f,
                EmitTime = 1.6f, FixedFps = 60,
            }, s + Vector3.Up * (H * 0.55f), default, "UwCurtain");
            F.Burst(world, new F.Spec
            {
                Amount = Mathf.Clamp(Mathf.RoundToInt(H * 0.5f), 10, 50), LifeMin = 2f, LifeMax = 3.5f + scale, EmitSphere = false,
                EmitBox = new Vector3(rw * 1.3f, H * 0.35f, rw * 1.3f), Direction = Vector3.Up, Spread = 55f, SpeedMin = 0f, SpeedMax = 6f, Radial = 8f + 0.12f * H,
                Tau = 2.5f, Wind = F.WindVelocity(0.6f), Gravity = new Vector3(0, -9.8f, 0), SizeStart = Mathf.Max(0.8f, jetW * 0.3f), SizeEnd = Mathf.Max(0.9f, jetW * 0.32f), SizeRand = 0.4f,
                GrowthPow = 1f, FadeIn = 0.1f, FadeOut = 0.2f, Opacity = 0.7f, ColorStart = new Color(0.96f, 0.97f, 0.98f), ColorEnd = new Color(0.95f, 0.96f, 0.98f),
                AlignVelocity = true, Stretch = 0.08f, Draw = F.Draw.Water, WaterFrames = F.WaterFrames.Drops, Erode = 0.5f, Edge = 0.2f, Solid = 0.9f,
                Roundness = 0.2f, Translucency = 0.85f, SoftDistance = 0.5f, MinAngle = 0.0015f, Spin = 0f, FloorY = -0.3f, VisibleRadius = H * 2f + 60f,
                EmitTime = 1.5f, FixedFps = 60,
            }, s + Vector3.Up * (H * 0.45f), default, "UwRain");
        });

        // 6. base surge: a ring of low dense mist rolling outward over the surface and slowing
        F.After(world, tRise + 0.5f, () =>
        {
            float r0 = Mathf.Max(baseR * 1.2f, surgeR * 0.25f);
            float tauS = 3f;
            F.Burst(world, new F.Spec
            {
                Amount = Mathf.Clamp(Mathf.RoundToInt(surgeR * 0.3f), 8, 32), LifeMin = 7f * Mathf.Max(scale, 0.5f), LifeMax = 11f * Mathf.Max(scale, 0.5f),
                EmitBox = new Vector3(r0, 0, 0), Direction = Vector3.Up, Spread = 20f, SpeedMin = 0.5f, SpeedMax = 2f, Radial = (surgeR - r0) / tauS,
                Tau = tauS, Gravity = new Vector3(0, -0.4f, 0), Wind = F.WindVelocity(0.6f), SizeStart = surgeR * 0.14f, SizeEnd = surgeR * 0.24f, SizeRand = 0.3f,
                GrowthPow = 1.5f, FadeIn = 0.4f, FadeOut = 0.6f, Opacity = 0.55f, ColorStart = new Color(0.92f, 0.94f, 0.96f), ColorEnd = new Color(0.88f, 0.92f, 0.94f),
                Roundness = 0.5f, Translucency = 0.6f, Density = 0.9f, SoftDistance = 4f, MinAngle = 0.0018f, Spin = 0.05f, Swirl = 1f,
                VisibleRadius = surgeR * 2f + 60f, EmitTime = 0.4f, FixedFps = 30,
            }, s + Vector3.Up * (surgeR * 0.04f), default, "UwSurge");
        });

        // 7. foam patch: pale churned disc with a ragged edge, pitted by the fall-back
        F.After(world, plumeDelay + 0.3f, () => Fx.SeaFoam.At(world, s, foamR, foamLife, 0.85f, 0.7f, 1.2f));
    }

    // ------------------------------------------------------------------ helpers

    private static Vector3 Horizontal(Vector3 v)
    {
        v.Y = 0f;
        return v.LengthSquared() > 1e-6f ? v.Normalized() : Vector3.Zero;
    }

    /// <summary>Launch speed that reaches apex height h with linear drag toward rest (time constant tau) and gravity g:
    /// h = tau v0 - g tau^2 ln(1 + v0 / (g tau)), solved by bisection.</summary>
    public static float V0ForApex(float h, float tau, float g)
    {
        float lo = 0f, hi = 2000f;
        for (int i = 0; i < 40; i++)
        {
            float m = 0.5f * (lo + hi);
            float hm = tau * m - g * tau * tau * Mathf.Log(1f + m / (g * tau));
            if (hm < h) lo = m; else hi = m;
        }
        return 0.5f * (lo + hi);
    }
}
