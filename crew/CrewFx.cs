using Godot;
using NavalWargame.Ships;
using NavalWargame.Weapons;
using NavalWargame.Weapons.Damage;
using F = NavalWargame.Weapons.Fx.Fx;

namespace NavalWargame.Crew;

/// <summary>Crew reaction effects: the splash of a figure landing in the sea, and the red splat left by a figure at a
/// direct hit (a stylised paint-like decal on the nearest bulkhead or the deck, drying darker).</summary>
public static class CrewFx
{
    /// <summary>A figure hitting the water: a white column about 1.5 m high and 2 m wide, a 3 m foam ring.</summary>
    public static void Splash(Node world, Vector3 at)
    {
        F.Burst(world, new F.Spec
        {
            Amount = 10, LifeMin = 0.5f, LifeMax = 0.8f, EmitBox = new Vector3(0.3f, 0, 0), Direction = Vector3.Up, Spread = 18f, SpeedMin = 3f, SpeedMax = 6f,
            Tau = 0.3f, Gravity = new Vector3(0, -9.8f, 0), SizeStart = 0.4f, SizeEnd = 0.8f, FadeIn = 0.01f, FadeOut = 0.6f, Opacity = 0.6f,
            ColorStart = new Color(0.93f, 0.95f, 0.97f), ColorEnd = new Color(0.9f, 0.92f, 0.95f), Roundness = 0.15f, Translucency = 0.9f,
            FloorY = at.Y - 0.3f, VisibleRadius = 10f, EmitTime = 0.04f, SoftDistance = 0.3f, MinAngle = 0.002f, FixedFps = 30,
        }, at, default, "CrewSplash");
        F.Burst(world, new F.Spec
        {
            Amount = 40, LifeMin = 0.4f, LifeMax = 0.8f, EmitBox = new Vector3(0.3f, 0, 0), Direction = Vector3.Up, Spread = 25f, SpeedMin = 2f, SpeedMax = 6f,
            Tau = 0.3f, Gravity = new Vector3(0, -9.8f, 0), SizeStart = 0.04f, SizeEnd = 0.03f, AlignVelocity = true, Stretch = 0.03f, Draw = F.Draw.Spark,
            Intensity = 1.1f, CoolTime = 100f, HotColor = new Color(0.9f, 0.93f, 0.96f), ColdColor = new Color(0.9f, 0.93f, 0.96f),
            MinAngle = 0.0012f, VisibleRadius = 10f, EmitTime = 0.04f, FloorY = at.Y - 0.1f, FixedFps = 60,
        }, at, default, "CrewSplashSpray");
        F.Burst(world, new F.Spec
        {
            Amount = 6, LifeMin = 2.5f, LifeMax = 3.5f, EmitSphere = false, EmitBox = new Vector3(1.0f, 0f, 1.0f), Direction = Vector3.Up, Spread = 85f, SpeedMin = 0.1f, SpeedMax = 0.3f,
            Tau = 0.5f, SizeStart = 0.9f, SizeEnd = 1.6f, FadeIn = 0.15f, FadeOut = 0.7f, Opacity = 0.4f, GrowthPow = 1f,
            ColorStart = new Color(0.92f, 0.94f, 0.96f), ColorEnd = new Color(0.9f, 0.92f, 0.95f), Roundness = 0.1f, Translucency = 0.9f, VisibleRadius = 10f, EmitTime = 0.2f,
            SoftDistance = 0.2f, MinAngle = 0.002f, FixedFps = 30,
        }, at, default, "CrewSplashFoam");
    }

    private static Texture2D[] _wall, _deck;

    /// <summary>A figure at a direct hit: a short dark red mist puff and one splat on the nearest bulkhead within 4 m
    /// (thrown away from the blast), or on the deck under it if there is none.</summary>
    public static void Splat(Node world, Ship ship, Vector3 figure, Vector3 blast, CrewSettings s)
    {
        var rng = new RandomNumberGenerator(); rng.Randomize();
        Vector3 chest = figure + Vector3.Up * 1.0f;
        F.Burst(world, new F.Spec
        {
            Amount = 6, LifeMin = 0.25f, LifeMax = 0.35f, EmitBox = new Vector3(0.2f, 0.3f, 0.2f), Direction = Vector3.Up, Spread = 90f, SpeedMin = 1f, SpeedMax = 3f,
            Tau = 0.3f, SizeStart = 0.6f, SizeEnd = 1.5f, GrowthPow = 1.4f, FadeIn = 0.01f, FadeOut = 0.6f, Opacity = 0.7f,
            ColorStart = new Color(0.35f, 0.04f, 0.04f), ColorEnd = new Color(0.3f, 0.05f, 0.05f), Translucency = 0.4f,
            VisibleRadius = 6f, EmitTime = 0.02f, SoftDistance = 0.2f, MinAngle = 0.002f, FixedFps = 30,
        }, chest, default, "CrewMist");
        if (ship == null || !GodotObject.IsInstanceValid(ship)) return;
        _wall ??= new[] { GD.Load<Texture2D>("res://assets/crew/textures/splat_wall_1.png"), GD.Load<Texture2D>("res://assets/crew/textures/splat_wall_2.png") };
        _deck ??= new[] { GD.Load<Texture2D>("res://assets/crew/textures/splat_deck_1.png"), GD.Load<Texture2D>("res://assets/crew/textures/splat_deck_2.png") };
        // nearest vertical surface within SplatWallRange: the direction away from the blast first, then around
        Vector3 away = (chest - blast) with { Y = 0f };
        away = away.LengthSquared() > 0.01f ? away.Normalized() : Vector3.Forward;
        HullProbe.Hit best = default;
        float bestD = s.SplatWallRange;
        for (int k = 0; k < 8; k++)
        {
            Vector3 d = away.Rotated(Vector3.Up, k * Mathf.Tau / 8f * (k % 2 == 0 ? 1 : -1) * 0.5f);
            var h = HullProbe.Ray(ship, chest, d, bestD);
            if (h.Ok && Mathf.Abs(h.Normal.Y) < 0.5f) { float dd = (h.Point - chest).Length(); if (dd < bestD) { bestD = dd; best = h; } }
        }
        bool wall = best.Ok;
        if (!wall) best = HullProbe.Ray(ship, chest, Vector3.Down, 3f);
        if (!best.Ok) return;
        float size = rng.RandfRange(s.SplatSizeMin, s.SplatSizeMax);
        var tex = wall ? _wall[rng.RandiRange(0, 1)] : _deck[rng.RandiRange(0, 1)];
        var decal = new Decal
        {
            Name = "CrewSplat", TextureAlbedo = tex, Size = new Vector3(size, 0.8f, size * (wall ? 1.5f : 1f)),
            AlbedoMix = 1f, NormalFade = 0.3f, UpperFade = 0.1f, LowerFade = 0.1f,
            CullMask = 1u, DistanceFadeEnabled = true, DistanceFadeBegin = 700f, DistanceFadeLength = 200f,
        };
        Node3D parent = (Node3D)ship.Rig?.Model ?? ship;
        parent.AddChild(decal);
        // a Decal projects along its -Y: Y = surface normal; on a wall keep the drips pointing down (texture down = +Z)
        Vector3 n = best.Normal;
        Vector3 zAxis = wall ? Vector3.Down : Vector3.Forward.Rotated(Vector3.Up, rng.Randf() * Mathf.Tau);
        zAxis = (zAxis - n * zAxis.Dot(n)).Normalized();
        Vector3 xAxis = n.Cross(zAxis).Normalized();
        Vector3 centre = best.Point + (wall ? Vector3.Down * size * 0.2f : Vector3.Zero);
        decal.GlobalTransform = new Transform3D(new Basis(xAxis, n, zAxis), centre);
        // the decal is lit by the sun on a pale deck, so the texture's blood red is darkened here: fresh dark red
        // drying to a brown-red over SplatDryTime
        decal.Modulate = new Color(0.62f, 0.58f, 0.58f);
        decal.CreateTween().TweenProperty(decal, "modulate", new Color(0.36f, 0.42f, 0.4f), s.SplatDryTime).SetEase(Tween.EaseType.Out);
        GD.Print($"crew-event SPLAT-DECAL {(wall ? "wall" : "deck")} size={size:0.0}");
    }
}
