using System.Collections.Generic;
using Godot;
using NavalWargame.Ships;
using F = NavalWargame.Weapons.Fx.Fx;

namespace NavalWargame.Weapons;

/// <summary>Water splashes (booster, debris, misses, broaching): a streaked water column with a jagged crown,
/// droplets and a foam ring (see <see cref="BlastFx.Column"/>). For a gun round by calibre use <see cref="BlastFx.Splash"/>.</summary>
public static class Splash
{
    /// <param name="size">1 = a 30-40 m warhead column; 0.5 = booster; 0.1 = small debris. Column height = 35 m x size.</param>
    public static void Water(Node world, Vector3 at, float size, Vector3 dir = default)
    {
        float h = Mathf.Clamp(35f * size, 1.5f, 140f);
        Vector3 lean = new Vector3(dir.X, 0f, dir.Z);
        lean = lean.LengthSquared() > 1e-6f ? lean.Normalized() * 0.17f : Vector3.Zero;
        BlastFx.Column(world, at with { Y = 0f }, h, h / 3.2f, lean, foam: true, mist: h >= 8f);
    }
}

/// <summary>
/// Warhead detonation inside a ship (spec section 4): white flash and light, a directional fireball venting out
/// of the entry side and upward, 16 smoke-trailing burning fragments on ballistic arcs (the Defilade starburst),
/// tumbling hull plates, sparks, embers, a shock ring on the water, then a billowing black column fed by a fire
/// that keeps burning on the target, with a scorch decal at the hole.
/// </summary>
public partial class Explosion : Node3D
{
    public Ship TargetShip;
    public Vector3 Dir = Vector3.Forward;      // missile flight direction
    public bool OnShip = true;
    public bool OnLand;
    /// <summary>Hole the warhead leaves (null = NSM-class heavy missile).</summary>
    public Damage.HoleSpec HoleSpec;
    /// <summary>Linear size of the whole effect: 1 = heavy anti-ship missile (30 m fireball), ~0.3 = light missile.
    /// Sizes and throw speeds scale with it, particle and fragment counts with a gentler curve.</summary>
    public float Size = 1f;
    private Damage.HullProbe.Hit _entry;
    private readonly RandomNumberGenerator _rng = new();

    /// <summary>Visual tier (see <see cref="ShipBlastTier"/>): bigger tiers change form, not only size.</summary>
    public ShipBlastTier Tier = ShipBlastTier.Heavy;
    /// <summary>A secondary burst (cook-off) spawned by a bigger blast: visuals only, no hole, no report, no extras.</summary>
    public bool Secondary;

    /// <param name="size">Reported to the damage rules as before (and the visual size when no tier is given).</param>
    /// <param name="tier">Visual tier; when set, the effect is drawn at <see cref="BlastFx.SizeOf"/> of the tier.</param>
    public static Explosion At(Node world, Vector3 at, Vector3 dir, Ship ship, Damage.HoleSpec hole = null, float size = 1f,
        Damage.Rules.WarheadSettings warhead = null, bool onLand = false, ShipBlastTier? tier = null)
    {
        float vis = tier.HasValue ? BlastFx.SizeOf(tier.Value) : size;
        // find where the warhead actually enters the plating; the delay fuze fires just inside it
        var entry = ship != null ? Damage.HullProbe.Entry(ship, at, dir) : default;
        if (entry.Ok) at = entry.Point + dir.Normalized() * 1.2f * Mathf.Min(vis, 1f);
        var e = new Explosion
        {
            Dir = dir, TargetShip = ship, OnShip = ship != null, OnLand = onLand && ship == null, TopLevel = true, Position = at, HoleSpec = hole, _entry = entry,
            Size = Mathf.Clamp(vis, 0.05f, 3f), Tier = tier ?? BlastFx.TierOf(vis),
        };
        world.AddChild(e);      // _Ready runs inside AddChild, so the position is set first
        Blasts.Report(world, at, Mathf.Clamp(size, 0.05f, 3f), ship, warhead);
        return e;
    }

    /// <summary>Visual-only burst on a ship (secondaries, effect previews): never reported to the damage rules.
    /// With secondary false it is the full effect (hole, fires, tier extras) for previews and test runs.</summary>
    public static Explosion Visual(Node world, Vector3 at, Vector3 dir, Ship ship, ShipBlastTier tier, bool secondary = true)
    {
        float vis = BlastFx.SizeOf(tier);
        var entry = ship != null && !secondary ? Damage.HullProbe.Entry(ship, at, dir) : default;
        if (entry.Ok) at = entry.Point + dir.Normalized() * 1.2f * Mathf.Min(vis, 1f);
        var e = new Explosion
        {
            Dir = dir, TargetShip = ship, OnShip = ship != null, TopLevel = true, Position = at, Size = vis, Tier = tier, Secondary = secondary, _entry = entry,
        };
        world.AddChild(e);
        return e;
    }

    public override void _Ready()
    {
        _rng.Randomize();
        float z = Size;                                     // lengths, speeds
        float zt = Mathf.Lerp(1f, z, 0.6f);                 // lifetimes shrink less than sizes
        int Cnt(int n) => Mathf.Max(2, Mathf.RoundToInt(n * Mathf.Pow(z, 0.8f)));
        Sfx.Play(GetParent(), z < 0.6f ? Sfx.LightDetonation : Sfx.Detonation, GlobalPosition);
        if (!OnShip && !OnLand)
        {
            WaterBurst(z);
            Fx.Fx.FreeAfter(this, 1f);
            return;
        }
        if (OnLand)
        {
            Node landWorld = GetParent();
            Vector3 lp = GlobalPosition;
            Vector3 lBack = new Vector3(-Dir.X, 0, -Dir.Z).Normalized();
            Vector3 lVent = (lBack * 0.35f + Vector3.Up * 0.93f).Normalized();
            Basis lUp = BasisFromY(lVent);
            F.Light(landWorld, lp + lVent * 4f * z, new Color(1f, 0.82f, 0.55f), 120f * Mathf.Sqrt(z), 18f * Mathf.Sqrt(z), 0.15f, 1.0f * zt);
            F.Burst(landWorld, new F.Spec
            {
                Amount = Cnt(14), LifeMin = 1.8f * zt, LifeMax = 2.8f * zt, EmitBox = new Vector3(3.5f * z, 0, 0), Direction = Vector3.Up, Spread = 55f,
                SpeedMin = 8f * z, SpeedMax = 20f * z, Tau = 0.5f, Wind = F.WindVelocity(0.3f), RiseStart = 5f * z, RiseEnd = 2.5f * z, Swirl = 1f,
                SizeStart = 12f * z, SizeEnd = 28f * z, SizeRand = 0.35f, GrowthPow = 3f, FadeIn = 0.02f, FadeOut = 0.18f, Opacity = 1f,
                ColorStart = Colors.White, ColorEnd = Colors.White, Draw = F.Draw.Fireball, Heat = 7f, HeatBias = 0.05f, Spin = 0.4f,
                VisibleRadius = 90f, EmitTime = 0.2f * zt, SoftDistance = 2.5f * z, FixedFps = 60,
            }, lp + lVent * 2f * z, lUp, "LandFireball");
            // Earth / rock plume & dark smoke billow
            F.Burst(landWorld, new F.Spec
            {
                Amount = Cnt(40), LifeMin = 10f * zt, LifeMax = 18f * zt, EmitBox = new Vector3(4f * z, 0, 0), Direction = Vector3.Up, Spread = 45f,
                SpeedMin = 12f * z, SpeedMax = 28f * z, Tau = 1.8f * zt, Wind = F.WindVelocity(0.8f), RiseStart = 7f * Mathf.Sqrt(z), RiseEnd = 2f * Mathf.Sqrt(z), Swirl = 1.4f,
                SizeStart = 10f * z, SizeEnd = 38f * z, SizeRand = 0.35f, GrowthPow = 2.4f, FadeIn = 0.2f, FadeOut = 0.4f, Opacity = 0.95f,
                ColorStart = new Color(0.24f, 0.20f, 0.16f), ColorEnd = new Color(0.46f, 0.43f, 0.39f),
                Emission = 1.6f, EmissionDecay = 0.4f, EmissionCore = 0.5f, EmissionColor = new Color(1f, 0.38f, 0.1f),
                Roundness = 0.25f, Translucency = 0.12f, Density = 1.3f, VisibleRadius = 240f, EmitTime = 0.35f * zt, SoftDistance = 2.5f * z,
            }, lp + lVent * 3f * z, lUp, "LandPlume");
            F.Burst(landWorld, new F.Spec
            {
                Amount = Cnt(70), LifeMin = 1.2f, LifeMax = 3.5f * zt, EmitBox = new Vector3(2f * z, 0, 0), Direction = Vector3.Up, Spread = 65f,
                SpeedMin = 20f * Mathf.Sqrt(z), SpeedMax = 75f * Mathf.Sqrt(z), Tau = 3f, Gravity = new Vector3(0, -9.8f, 0),
                SizeStart = 0.3f * Mathf.Sqrt(z), SizeEnd = 0.3f * Mathf.Sqrt(z), FadeIn = 0.01f, FadeOut = 0.1f,
                ColorStart = new Color(0.18f, 0.15f, 0.12f), ColorEnd = new Color(0.14f, 0.12f, 0.10f), Roundness = 0.2f, Translucency = 0f, Density = 3f,
                MinAngle = 0.0012f, VisibleRadius = 160f, EmitTime = 0.1f,
            }, lp + lVent, lUp, "LandRocks");
            Fx.Fx.FreeAfter(this, 2f);
            return;
        }
        if (Tier == ShipBlastTier.Massive && !Secondary)
        {
            // a sequence, not a pop: the ship swallows the weapon (small entry flash), then the main burst vents
            EntryFlash();
            Fx.Fx.After(GetParent(), 0.22f, () => { if (IsInstanceValid(this)) ShipBurst(); });
            Fx.Fx.FreeAfter(this, 3f);
            return;
        }
        ShipBurst();
    }

    private static readonly bool Profile = System.Environment.GetEnvironmentVariable("FX_PROFILE") == "1";
    private System.Diagnostics.Stopwatch _prof;
    private string _profLog = "";
    /// <summary>FX_PROFILE=1: main-thread time of each step of the burst (the Massive stall hunt, b16).</summary>
    private void Mark(string step)
    {
        if (!Profile) return;
        _profLog += $" {step} {_prof.Elapsed.TotalMilliseconds:0.0}";
        _prof.Restart();
    }

    /// <summary>FX_SKIP=light,flash,ring,frags,plates,hole,extras: leaves those parts out of a ship burst, to bisect
    /// the render-side hitch on the frame a Massive blast starts (b34/b35). Test runs only.</summary>
    private static readonly System.Collections.Generic.HashSet<string> Skip =
        new((System.Environment.GetEnvironmentVariable("FX_SKIP") ?? "").Split(',', System.StringSplitOptions.RemoveEmptyEntries));

    /// <summary>A big burst starts its parts over a few frames, not all in one (b36: the Massive start frame cost
    /// 100-160 ms, a sum over its parts: the hole and fire ~35-45 ms, the 82 fragment emitters ~45-90 ms, the rest
    /// smaller; with all of them off it was 25 ms). Two frames apart is ~30 ms at 60 fps: hidden in the flash.
    /// FX_STAGGER=0 starts everything at once (for the A/B).</summary>
    private static readonly bool Stagger = System.Environment.GetEnvironmentVariable("FX_STAGGER") != "0";

    private async System.Threading.Tasks.Task<bool> NextFrame()
    {
        // every tier: a Light blast made 24 emitters in one 47 ms frame (part damage hx9, Zumwalt)
        if (!Stagger) return true;
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        return IsInstanceValid(this) && IsInsideTree();
    }

    private async void ShipBurst()
    {
        if (Profile) { _prof = System.Diagnostics.Stopwatch.StartNew(); _profLog = ""; }
        int emit0 = Fx.Fx.MadeCount;
        // the hole is cut a few frames later (Stagger): keep its point and normal on the moving hull
        Transform3D? entryMesh0 = _entry.Ok && IsInstanceValid(_entry.Mesh) ? _entry.Mesh.GlobalTransform : null;
        float z = Size;
        float zt = Mathf.Lerp(1f, z, 0.6f);
        int Cnt(int n) => Mathf.Max(2, Mathf.RoundToInt(n * Mathf.Pow(z, 0.8f)));
        Node world = GetParent();
        Vector3 p = GlobalPosition;
        // vent direction: back out of the entry hole (against the flight) and up
        Vector3 back = new Vector3(-Dir.X, 0, -Dir.Z).Normalized();
        Vector3 vent = (back * 0.55f + Vector3.Up * 0.85f).Normalized();
        Basis up = BasisFromY(vent);

        // flash + light
        if (!Skip.Contains("light")) F.Light(world, p + vent * 4f * z, new Color(1f, 0.85f, 0.6f), 140f * Mathf.Sqrt(z), 22f * Mathf.Sqrt(z), 0.18f, 1.2f * zt);
        if (!Skip.Contains("flash"))
        {
        F.Burst(world, new F.Spec
        {
            Amount = 3, LifeMin = 0.12f, LifeMax = 0.16f, EmitBox = Vector3.Zero, SpeedMin = 0, SpeedMax = 0, Tau = 100f,
            SizeStart = 34f * z, SizeEnd = 46f * z, Draw = F.Draw.Glow, Intensity = 6f, CoolTime = 0.15f, HotColor = new Color(1f, 0.95f, 0.85f),
            ColdColor = new Color(1f, 0.6f, 0.25f), VisibleRadius = 60f, EmitTime = 0f, FixedFps = 60,
        }, p + vent * 3f * z, default, "Flash");

        // fireball: 14 flipbook billboards, directional, staggered (explosiveness < 1)
        F.Burst(world, new F.Spec
        {
            // many smaller lobes (none over ~45% of the ball) instead of a few ball-sized cards: reads as a lumpy fireball, not tiles
            Amount = Cnt(30), LifeMin = 2.2f * zt, LifeMax = 3.4f * zt, EmitBox = new Vector3(5f * z, 0, 0), Direction = Vector3.Up, Spread = 60f,
            SpeedMin = 8f * z, SpeedMax = 24f * z, Tau = 0.45f, Wind = F.WindVelocity(0.3f), RiseStart = 5f * z, RiseEnd = 3f * z, Swirl = 1f,
            SizeStart = 8f * z, SizeEnd = 19f * z, SizeRand = 0.35f, GrowthPow = 3f, FadeIn = 0.02f, FadeOut = 0.12f, Opacity = 1f,
            ColorStart = Colors.White, ColorEnd = Colors.White, Draw = F.Draw.Fireball, Heat = 7f, HeatBias = 0.05f, Spin = 0.4f,
            VisibleRadius = 80f, EmitTime = 0.25f * zt, SoftDistance = 3f * z, FixedFps = 60,
        }, p + vent * 2f * z, up, "Fireball");
        // inner bright core puffs (short, hotter)
        F.Burst(world, new F.Spec
        {
            Amount = Cnt(6), LifeMin = 0.7f * zt, LifeMax = 1.1f * zt, EmitBox = new Vector3(1.5f * z, 0, 0), Direction = Vector3.Up, Spread = 40f,
            SpeedMin = 4f * z, SpeedMax = 12f * z, Tau = 0.4f, RiseStart = 3f * z, SizeStart = 6f * z, SizeEnd = 11f * z, GrowthPow = 3f, FadeIn = 0.01f, FadeOut = 0.3f,
            Draw = F.Draw.Fireball, Heat = 9f, HeatBias = 0.1f, VisibleRadius = 50f, EmitTime = 0f, FixedFps = 60,
        }, p + vent * 1.5f * z, up, "FireCore");

        // sparks
        F.Burst(world, new F.Spec
        {
            Amount = Cnt(130), LifeMin = 0.4f, LifeMax = 1.3f * zt, EmitBox = new Vector3(1.5f * z, 0, 0), Direction = Vector3.Up, Spread = 80f,
            SpeedMin = 40f * Mathf.Sqrt(Mathf.Min(z, 1f)), SpeedMax = 120f * Mathf.Sqrt(Mathf.Min(z, 1f)), Tau = 1.2f, Gravity = new Vector3(0, -9.8f, 0), SizeStart = 0.12f, SizeEnd = 0.07f,
            AlignVelocity = true, Stretch = 0.008f, Draw = F.Draw.Spark, Intensity = 10f, CoolTime = 1.1f, MinAngle = 0.0009f,
            VisibleRadius = 160f, EmitTime = 0.05f, FloorY = -0.5f, FixedFps = 60,
        }, p + vent * z, up, "Sparks");
        // embers drifting up in the smoke
        F.Burst(world, new F.Spec
        {
            Amount = Cnt(70), LifeMin = 3f * zt, LifeMax = 8f * zt, EmitBox = new Vector3(5f * z, 0, 0), Direction = Vector3.Up, Spread = 60f, SpeedMin = 3f * z, SpeedMax = 10f * z,
            Tau = 1.2f, Wind = F.WindVelocity(0.8f), RiseStart = 6f * z, RiseEnd = 3f * z, Swirl = 2f, SizeStart = 0.12f, SizeEnd = 0.08f,
            Draw = F.Draw.Glow, Intensity = 5f, CoolTime = 6f, Flicker = 0.6f, MinAngle = 0.0007f, VisibleRadius = 120f, EmitTime = 1.2f,
        }, p + vent * 3f * z, up, "Embers");
        // small debris: dark flecks falling into the sea
        F.Burst(world, new F.Spec
        {
            Amount = Cnt(55), LifeMin = 1.5f, LifeMax = 4f * zt, EmitBox = new Vector3(1.5f * z, 0, 0), Direction = Vector3.Up, Spread = 70f,
            SpeedMin = 30f * Mathf.Sqrt(z), SpeedMax = 90f * Mathf.Sqrt(z), Tau = 3f, Gravity = new Vector3(0, -9.8f, 0), SizeStart = 0.25f * Mathf.Sqrt(z), SizeEnd = 0.25f * Mathf.Sqrt(z), FadeIn = 0.01f, FadeOut = 0.05f,
            ColorStart = new Color(0.05f, 0.045f, 0.04f), ColorEnd = new Color(0.05f, 0.045f, 0.04f), Roundness = 0.2f, Translucency = 0f, Density = 3f,
            MinAngle = 0.0012f, VisibleRadius = 160f, EmitTime = 0.1f, FloorY = -0.3f,
        }, p + vent, up, "Flecks");

        // initial black billow (the burst that the column grows from)
        F.Burst(world, new F.Spec
        {
            Amount = Cnt(44), LifeMin = 14f * zt, LifeMax = 26f * zt, EmitBox = new Vector3(4f * z, 0, 0), Direction = Vector3.Up, Spread = 50f,
            SpeedMin = 10f * z, SpeedMax = 26f * z, Tau = 2.2f * zt, Wind = F.WindVelocity(0.9f), RiseStart = 9f * Mathf.Sqrt(z), RiseEnd = 3f * Mathf.Sqrt(z), Swirl = 1.5f,
            SizeStart = 12f * z, SizeEnd = 46f * z, SizeRand = 0.35f, GrowthPow = 2.5f, FadeIn = 0.25f, FadeOut = 0.3f, Opacity = 1f,
            // small hits give a lighter grey-brown puff, big ones the dense black
            ColorStart = new Color(0.17f, 0.15f, 0.13f).Lerp(new Color(0.34f, 0.31f, 0.28f), Mathf.Clamp(1f - z, 0f, 0.8f)),
            ColorEnd = new Color(0.42f, 0.39f, 0.36f).Lerp(new Color(0.58f, 0.56f, 0.53f), Mathf.Clamp(1f - z, 0f, 0.8f)),
            Emission = 2.5f, EmissionDecay = 0.45f, EmissionCore = 0.6f, EmissionColor = new Color(1f, 0.35f, 0.08f),
            Roundness = 0.2f, Translucency = 0.1f, Density = 1.3f, VisibleRadius = 260f, EmitTime = 0.35f * zt, SoftDistance = 3f * z, SixWay = Tier == ShipBlastTier.Massive,
        }, p + vent * 4f * z, up, "Billow");

        }
        Mark("fire+smoke");
        if (!await NextFrame()) return;
        // shock ring on the water
        if (!Secondary && !Skip.Contains("ring"))
        {
            var ring = new ShockRing { Scale = new Vector3(z, 1f, z) };
            world.AddChild(ring);
            ring.GlobalPosition = new Vector3(p.X, 0.3f, p.Z);
        }

        Mark("ring");
        // burning fragments with smoke trails, and tumbling hull plates (some trailing too)
        var debris = GD.Load<PackedScene>("res://assets/effects/debris/debris.gltf");
        for (int i = 0, nf = Skip.Contains("frags") ? 0 : Cnt(30); i < nf; i++)
        {
            Vector3 d = RandomCone(vent, _rng.RandfRange(30f, 85f));
            // uneven speeds (many slow, a few fast) so the streaks are not a regular starburst
            // range goes with speed squared: z^0.75 keeps a small hit's streaks near its own fireball, not mast-high
            float sp = Mathf.Lerp(18f, 95f, Mathf.Pow(_rng.Randf(), 1.6f)) * Mathf.Pow(z, 0.75f);
            var f = new Fragment { Velocity = d * sp, Trail = i % 3 == 0, Hot = true, Seed = _rng.Randf(), Size = Mathf.Sqrt(z) };   // most are chunks, only some trail (ref1)
            world.AddChild(f);
            f.GlobalPosition = p + d * 1.5f * z;
            // a few per frame: each brings its own trail/glow emitters, and all of a heavy hit's at once made one
            // 57 ms frame (hx6f, no shader compiles, no GC). Later ones start a frame or two on, still in the flash.
            // (every tier: the LCS's 48 ms frame in hx7 was a lighter, later blast that NextFrame does not stagger)
            if (i % 6 == 5 && Stagger)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                if (!IsInstanceValid(this) || !IsInsideTree()) return;
            }
        }
        if (!await NextFrame()) return;
        for (int i = 0, np = Skip.Contains("plates") ? 0 : Cnt(11); i < np; i++)
        {
            Vector3 d = RandomCone(vent, 60f);
            var chunk = debris.Instantiate<Node3D>();
            var meshes = chunk.FindChildren("Debris_*", "MeshInstance3D", true, false);
            var pick = (MeshInstance3D)meshes[_rng.RandiRange(0, meshes.Count - 1)];
            var f = new Fragment
            {
                Velocity = d * _rng.RandfRange(20f, 50f) * Mathf.Pow(z, 0.75f), Trail = i < np / 2, Hot = false, Seed = _rng.Randf(), Size = Mathf.Sqrt(z),
                Mesh = pick.Mesh, MeshScale = _rng.RandfRange(0.8f, 1.6f) * Mathf.Sqrt(z),
            };
            chunk.QueueFree();
            world.AddChild(f);
            f.GlobalPosition = p + d * 2f * z;
        }

        Mark("fragments+plates");
        if (!await NextFrame()) return;
        if (TargetShip != null && !IsInstanceValid(TargetShip)) TargetShip = null;
        if (entryMesh0 is Transform3D m0 && IsInstanceValid(_entry.Mesh))
        {
            Transform3D carry = _entry.Mesh.GlobalTransform * m0.AffineInverse();
            _entry.Point = carry * _entry.Point;
            _entry.Normal = (carry.Basis * _entry.Normal).Normalized();
        }
        // fire that keeps burning on the target, feeding the column
        if (Secondary || Skip.Contains("hole")) { }
        else if (TargetShip != null && _entry.Ok)
            Damage.HoleDamage.Apply(TargetShip, _entry, Dir, HoleSpec ?? DefaultHole(Tier));
        else if (TargetShip != null)
        {
            var fire = new ShipFire { Ship = TargetShip, Strength = Mathf.Clamp(z * z * 2f, 0.1f, 1f) };
            TargetShip.AddChild(fire);
            fire.GlobalPosition = p + Vector3.Up * 0.5f;
            AddScorch(TargetShip, p, Dir);
        }
        Mark("hole/fire");
        if (!await NextFrame()) return;
        if (!Secondary && !Skip.Contains("extras")) TierExtras(world, p, vent, back);
        Mark("tier extras");
        if (Profile) GD.Print($"fx-profile {Tier} frame {Engine.GetProcessFrames()}:{_profLog}, emitters made {Fx.Fx.MadeCount - emit0}");
        if (Tier != ShipBlastTier.Massive || Secondary) Fx.Fx.FreeAfter(this, 2f);
    }

    /// <summary>Hole (and so the fire and smoke column it feeds) for a tier when the caller gives none:
    /// a light hit must not leave a heavy missile's black column.</summary>
    private static Damage.HoleSpec DefaultHole(ShipBlastTier t) => t switch
    {
        ShipBlastTier.Light => Damage.HoleSpec.LightMissile(),
        ShipBlastTier.Medium => Damage.HoleSpec.ForWarhead(120f),
        _ => Damage.HoleSpec.HeavyMissile(),
    };

    // ------------------------------------------------------------------ tier forms (docs/specs/explosions_design_spec.md)

    /// <summary>A warhead bursting on the sea (a miss that detonates): near-miss underwater eruption, a short
    /// fire flash and a dark smoke core in the water column.</summary>
    private void WaterBurst(float z)
    {
        Node world = GetParent();
        Vector3 p = GlobalPosition with { Y = 0f };
        BlastFx.Underwater(world, p, UnderwaterBlastKind.NearMiss, Mathf.Clamp((z - 0.3f) / 1.2f, 0f, 1f));
        F.Light(world, p + Vector3.Up * 3f, new Color(1f, 0.85f, 0.6f), 70f * Mathf.Sqrt(z), 10f, 0.1f, 0.4f);
        float zr = Mathf.Sqrt(z);
        F.Burst(world, new F.Spec
        {
            Amount = Mathf.Max(3, Mathf.RoundToInt(7 * zr)), LifeMin = 0.5f, LifeMax = 0.9f, EmitBox = new Vector3(2f * z, 0, 0), Direction = Vector3.Up, Spread = 40f,
            SpeedMin = 4f * z, SpeedMax = 12f * z, Tau = 0.4f, RiseStart = 3f * z, SizeStart = 6f * z, SizeEnd = 12f * z, GrowthPow = 3f, FadeIn = 0.01f, FadeOut = 0.3f,
            Draw = F.Draw.Fireball, Heat = 8f, HeatBias = 0.05f, VisibleRadius = 60f, EmitTime = 0.06f, SoftDistance = 2f, FixedFps = 60,
        }, p + Vector3.Up * 2f, default, "WaterFlash");
        F.Burst(world, new F.Spec
        {
            Amount = Mathf.Max(4, Mathf.RoundToInt(10 * zr)), LifeMin = 5f, LifeMax = 9f, EmitBox = new Vector3(2.5f * z, 0, 0), Direction = Vector3.Up, Spread = 25f,
            SpeedMin = 8f * z, SpeedMax = 18f * z, Tau = 1.2f, Wind = F.WindVelocity(0.9f), RiseStart = 5f * zr, RiseEnd = 2f * zr, Swirl = 1f,
            SizeStart = 5f * z, SizeEnd = 16f * z, SizeRand = 0.3f, GrowthPow = 2.2f, FadeIn = 0.15f, FadeOut = 0.5f, Opacity = 0.8f,
            ColorStart = new Color(0.16f, 0.15f, 0.14f), ColorEnd = new Color(0.45f, 0.44f, 0.43f), Emission = 1.5f, EmissionDecay = 0.4f, EmissionCore = 0.6f,
            Roundness = 0.25f, Translucency = 0.15f, Density = 1.2f, VisibleRadius = 200f, EmitTime = 0.3f, SoftDistance = 2f,
        }, p + Vector3.Up * 3f, default, "WaterSmokeCore");
    }

    /// <summary>Massive tier, t = 0: the weapon disappears into the ship with only a small flash and spark spray.</summary>
    private void EntryFlash()
    {
        Node world = GetParent();
        Vector3 p = GlobalPosition;
        Vector3 back = new Vector3(-Dir.X, 0, -Dir.Z).Normalized();
        F.Light(world, p + back * 2f, new Color(1f, 0.85f, 0.6f), 40f, 8f, 0.06f, 0.25f);
        F.Burst(world, new F.Spec
        {
            Amount = 2, LifeMin = 0.08f, LifeMax = 0.12f, EmitBox = Vector3.Zero, SpeedMin = 0, SpeedMax = 0, Tau = 100f, SizeStart = 9f, SizeEnd = 12f,
            Draw = F.Draw.Glow, Intensity = 6f, CoolTime = 0.12f, HotColor = new Color(1f, 0.95f, 0.85f), ColdColor = new Color(1f, 0.6f, 0.25f),
            VisibleRadius = 40f, EmitTime = 0f, FixedFps = 60,
        }, p + back * 1.5f, default, "EntryFlash");
        F.Burst(world, new F.Spec
        {
            Amount = 45, LifeMin = 0.3f, LifeMax = 0.8f, EmitBox = new Vector3(0.6f, 0, 0), Direction = Vector3.Up, Spread = 60f, SpeedMin = 30f, SpeedMax = 80f, Tau = 1.2f,
            Gravity = new Vector3(0, -9.8f, 0), SizeStart = 0.12f, SizeEnd = 0.07f, AlignVelocity = true, Stretch = 0.008f, Draw = F.Draw.Spark, Intensity = 10f,
            CoolTime = 0.8f, MinAngle = 0.0009f, VisibleRadius = 120f, EmitTime = 0.04f, FloorY = -0.5f, FixedFps = 60,
        }, p + back * 1.5f, BasisFromY((back + Vector3.Up * 0.6f).Normalized()), "EntrySparks");
    }

    /// <summary>What each tier adds on top of the fireball, billow, fragments and fire (form, not only scale).</summary>
    private void TierExtras(Node world, Vector3 p, Vector3 vent, Vector3 back)
    {
        float z = Size;
        Vector3 through = -back;                                     // on through the hull: the far side
        float beam = TargetShip != null ? TargetShip.Beam : 16f;
        switch (Tier)
        {
            case ShipBlastTier.Heavy:
                Secondaries(world, p, _rng.RandiRange(1, 2), 0.6f, 2f, 15f, ShipBlastTier.Light, ShipBlastTier.Light);
                WaterlineSplash(world, p, back, z);
                break;
            case ShipBlastTier.VeryHeavy:
                Secondaries(world, p, _rng.RandiRange(2, 4), 0.5f, 4f, 20f, ShipBlastTier.Light, ShipBlastTier.Medium);
                WaterlineSplash(world, p, back, z);
                F.After(world, 0.12f, () => Blowout(world, p + through * (beam - 2f), through, 30f, z));
                Mushroom(world, p + Vector3.Up * 30f * z, 1.1f, z);
                PressureRing(world, p, 70f);
                ExtraFires(p, 1);
                break;
            case ShipBlastTier.Massive:
                VentColumn(world, p, z);
                F.After(world, 0.05f, () =>
                {
                    Blowout(world, p + through * (beam - 2f), through, 42f, z);
                    Blowout(world, p + back * 2f, back, 36f, z);
                });
                Mushroom(world, p + Vector3.Up * 105f, 0.7f, z);
                Plates(world, p, _rng.RandiRange(5, 8));
                Secondaries(world, p, _rng.RandiRange(4, 7), 1f, 8f, 40f, ShipBlastTier.Light, ShipBlastTier.Medium);
                WaterlineSplash(world, p, back, z);
                PressureRing(world, p, 135f);
                ExtraFires(p, 2);
                break;
        }
    }

    /// <summary>Cook-offs: smaller visual-only bursts at points along the hull, riding with the ship.</summary>
    private void Secondaries(Node world, Vector3 p, int n, float t0, float t1, float along, ShipBlastTier small, ShipBlastTier big)
    {
        if (TargetShip == null) return;
        Ship ship = TargetShip;
        for (int i = 0; i < n; i++)
        {
            float t = _rng.RandfRange(t0, t1);
            Vector3 fwd = ship.GlobalBasis.Z.Normalized();
            Vector3 w = p + fwd * _rng.RandfRange(-along, along) + Vector3.Up * _rng.RandfRange(0f, 4f);
            Vector3 local = ship.ToLocal(w);
            var tier = _rng.Randf() < 0.35f ? big : small;
            float a = _rng.Randf() * Mathf.Tau;
            Vector3 d = new(Mathf.Cos(a), -0.2f, Mathf.Sin(a));
            F.After(world, t, () =>
            {
                if (!IsInstanceValid(ship) || ship.Sunk) return;
                Explosion.Visual(world, ship.ToGlobal(local), d, ship, tier);
            });
        }
    }

    /// <summary>A hit within 5 m of the sea throws a water column up the hull side.</summary>
    private static void WaterlineSplash(Node world, Vector3 p, Vector3 back, float z)
    {
        if (p.Y > 5f) return;
        Vector3 w = (p + back * (2.5f + 2f * z)) with { Y = 0f };
        BlastFx.Column(world, w, 14f + 8f * z, (14f + 8f * z) / 3f, back * 0.25f);
    }

    /// <summary>Blow-out: a flat jet of fire, sparks and smoke out of the far side of the hull (len metres), raking
    /// the water with a sheet of spray where it is low.</summary>
    private void Blowout(Node world, Vector3 exit, Vector3 dirOut, float len, float z)
    {
        float zr = Mathf.Sqrt(z);
        Vector3 d = (dirOut + Vector3.Up * 0.18f).Normalized();
        Basis b = BasisFromY(d);
        float v = len / 0.4f;
        F.Burst(world, new F.Spec
        {
            Amount = Mathf.RoundToInt(14 * zr), LifeMin = 0.9f, LifeMax = 1.5f, EmitBox = new Vector3(1.5f * zr, 0, 0), Direction = Vector3.Up, Spread = 12f,
            SpeedMin = v * 0.5f, SpeedMax = v, Tau = 0.4f, Wind = F.WindVelocity(0.3f), RiseStart = 3f, RiseEnd = 3f, SizeStart = 5f * zr, SizeEnd = 13f * zr,
            SizeRand = 0.35f, GrowthPow = 2.5f, FadeIn = 0.02f, FadeOut = 0.25f, Draw = F.Draw.Fireball, Heat = 8f, HeatBias = 0.05f, Spin = 0.4f,
            VisibleRadius = 120f, EmitTime = 0.12f, SoftDistance = 2f, FixedFps = 60,
        }, exit, b, "BlowoutFire");
        F.Burst(world, new F.Spec
        {
            Amount = Mathf.RoundToInt(70 * zr), LifeMin = 0.4f, LifeMax = 1.2f, EmitBox = new Vector3(1f, 0, 0), Direction = Vector3.Up, Spread = 22f,
            SpeedMin = 40f, SpeedMax = 110f, Tau = 1.2f, Gravity = new Vector3(0, -9.8f, 0), SizeStart = 0.12f, SizeEnd = 0.07f, AlignVelocity = true, Stretch = 0.008f,
            Draw = F.Draw.Spark, Intensity = 10f, CoolTime = 1f, MinAngle = 0.0009f, VisibleRadius = 160f, EmitTime = 0.05f, FloorY = -0.5f, FixedFps = 60,
        }, exit, b, "BlowoutSparks");
        F.Burst(world, new F.Spec
        {
            Amount = Mathf.RoundToInt(16 * zr), LifeMin = 8f, LifeMax = 14f, EmitBox = new Vector3(2f * zr, 0, 0), Direction = Vector3.Up, Spread = 15f,
            SpeedMin = v * 0.3f, SpeedMax = v * 0.7f, Tau = 0.8f, Wind = F.WindVelocity(0.9f), RiseStart = 5f * zr, RiseEnd = 2f * zr, Swirl = 1.2f,
            SizeStart = 6f * zr, SizeEnd = 22f * zr, SizeRand = 0.35f, GrowthPow = 2.4f, FadeIn = 0.15f, FadeOut = 0.4f, Opacity = 0.95f,
            ColorStart = new Color(0.14f, 0.13f, 0.12f), ColorEnd = new Color(0.4f, 0.38f, 0.36f), Emission = 1.3f, EmissionDecay = 0.45f, EmissionCore = 0.9f,
            Roundness = 0.2f, Translucency = 0.1f, Density = 1.3f, VisibleRadius = 260f, EmitTime = 0.2f, SoftDistance = 2.5f, SixWay = true,
        }, exit, b, "BlowoutSmoke");
        if (exit.Y < 9f) BlastFx.Sheet(world, exit with { Y = 0f }, dirOut, len * 1.2f, 7f + 4f * zr);
    }

    /// <summary>The fireball head rolling up into a dark mushroom with fire still showing in its folds.</summary>
    private void Mushroom(Node world, Vector3 at, float delay, float z)
    {
        float zr = Mathf.Sqrt(z);
        F.After(world, delay, () =>
        {
            F.Burst(world, new F.Spec
            {
                Amount = Mathf.RoundToInt(22 * Mathf.Pow(z, 0.8f)), LifeMin = 16f * zr, LifeMax = 28f * zr, EmitBox = new Vector3(7f * z, 0, 0), Direction = Vector3.Up,
                Spread = 75f, SpeedMin = 5f * z, SpeedMax = 13f * z, Tau = 2f, Wind = F.WindVelocity(0.9f), RiseStart = 7f * zr, RiseEnd = 2f * zr, Swirl = 1.5f,
                Entrain = 4f * z, SizeStart = 13f * z, SizeEnd = 38f * z, SizeRand = 0.3f, GrowthPow = 2.5f, FadeIn = 0.2f, FadeOut = 0.35f, Opacity = 1f,
                ColorStart = new Color(0.13f, 0.12f, 0.11f), ColorEnd = new Color(0.38f, 0.36f, 0.34f), Emission = 1.3f, EmissionDecay = 0.6f, EmissionCore = 0.92f,
                EmissionColor = new Color(1f, 0.5f, 0.16f), Roundness = 0.2f, Translucency = 0.1f, Density = 1.3f, VisibleRadius = 400f, EmitTime = 0.5f, SoftDistance = 3f * z, SixWay = true,
            }, at, default, "MushroomHead");
            F.Burst(world, new F.Spec
            {
                Amount = Mathf.RoundToInt(9 * zr), LifeMin = 1.1f, LifeMax = 1.8f, EmitBox = new Vector3(5f * z, 0, 0), Direction = Vector3.Up, Spread = 70f,
                SpeedMin = 4f * z, SpeedMax = 9f * z, Tau = 0.6f, RiseStart = 6f * zr, SizeStart = 9f * z, SizeEnd = 17f * z, SizeRand = 0.3f, GrowthPow = 2.5f,
                FadeIn = 0.03f, FadeOut = 0.3f, Draw = F.Draw.Fireball, Heat = 6f, HeatBias = 0.02f, Spin = 0.3f, VisibleRadius = 300f, EmitTime = 0.3f,
                SoftDistance = 3f, FixedFps = 60,
            }, at, default, "MushroomFire");
        });
    }

    /// <summary>Massive tier: fire punching straight up through the decks as a ragged column, with a dark stem.</summary>
    private void VentColumn(Node world, Vector3 p, float z)
    {
        Basis up = Basis.Identity;
        F.Burst(world, new F.Spec
        {
            Amount = 44, LifeMin = 1.6f, LifeMax = 2.6f, EmitBox = new Vector3(6.5f, 0, 0), Direction = Vector3.Up, Spread = 5f, SpeedMin = 45f, SpeedMax = 190f,
            Tau = 0.7f, RiseStart = 6f, RiseEnd = 4f, Wind = F.WindVelocity(0.3f), Swirl = 1f, SizeStart = 9f, SizeEnd = 21f, SizeRand = 0.35f, GrowthPow = 2.5f,
            FadeIn = 0.02f, FadeOut = 0.2f, Draw = F.Draw.Fireball, Heat = 8f, HeatBias = 0.06f, Spin = 0.4f, VisibleRadius = 260f, EmitTime = 0.28f,
            SoftDistance = 3f, FixedFps = 60,
        }, p + Vector3.Up * 4f, up, "VentFire");
        F.Burst(world, new F.Spec
        {
            Amount = 54, LifeMin = 18f, LifeMax = 30f, EmitBox = new Vector3(7f, 0, 0), Direction = Vector3.Up, Spread = 6f, SpeedMin = 35f, SpeedMax = 160f,
            Tau = 0.85f, Wind = F.WindVelocity(0.9f), RiseStart = 8f, RiseEnd = 3f, Swirl = 1.5f, Turb = 2.5f, TurbScale = 20f, Entrain = 2f,
            SizeStart = 10f, SizeEnd = 34f, SizeRand = 0.35f, GrowthPow = 2.4f, FadeIn = 0.25f, FadeOut = 0.35f, Opacity = 1f,
            ColorStart = new Color(0.12f, 0.11f, 0.1f), ColorEnd = new Color(0.38f, 0.36f, 0.34f), Emission = 1.4f, EmissionDecay = 0.5f, EmissionCore = 0.9f,
            EmissionColor = new Color(1f, 0.5f, 0.16f), Roundness = 0.2f, Translucency = 0.1f, Density = 1.3f, VisibleRadius = 500f, EmitTime = 0.7f, SoftDistance = 3f, SixWay = true,
        }, p + Vector3.Up * 5f, up, "VentStem");
        F.Burst(world, new F.Spec
        {
            Amount = 140, LifeMin = 0.6f, LifeMax = 1.8f, EmitBox = new Vector3(4f, 0, 0), Direction = Vector3.Up, Spread = 18f, SpeedMin = 60f, SpeedMax = 170f,
            Tau = 1.5f, Gravity = new Vector3(0, -9.8f, 0), SizeStart = 0.14f, SizeEnd = 0.08f, AlignVelocity = true, Stretch = 0.008f, Draw = F.Draw.Spark,
            Intensity = 10f, CoolTime = 1.3f, MinAngle = 0.0009f, VisibleRadius = 300f, EmitTime = 0.1f, FloorY = -0.5f, FixedFps = 60,
        }, p + Vector3.Up * 4f, up, "VentSparks");
        F.Light(world, p + Vector3.Up * 30f, new Color(1f, 0.75f, 0.45f), 220f, 14f, 0.35f, 2.2f);
    }

    /// <summary>Massive tier: large plates and fittings on high arcs (apex ~200 m, 10-13 s in the air) with thin
    /// smoke trails, landing as splashes round the ship.</summary>
    private void Plates(Node world, Vector3 p, int n)
    {
        var debris = GD.Load<PackedScene>("res://assets/effects/debris/debris.gltf");
        for (int i = 0; i < n; i++)
        {
            var chunk = debris.Instantiate<Node3D>();
            var meshes = chunk.FindChildren("Debris_*", "MeshInstance3D", true, false);
            var pick = (MeshInstance3D)meshes[_rng.RandiRange(0, meshes.Count - 1)];
            float a = _rng.Randf() * Mathf.Tau;
            Vector3 v = Vector3.Up * _rng.RandfRange(52f, 66f) + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * _rng.RandfRange(8f, 20f);
            var f = new Fragment
            {
                Velocity = v, Trail = false, Hot = false, Seed = _rng.Randf(), Size = 1.3f, Mesh = pick.Mesh, MeshScale = _rng.RandfRange(2.4f, 4f),
                Drag = 0.0004f, MaxFlight = 16f,
            };
            chunk.QueueFree();
            world.AddChild(f);
            f.GlobalPosition = p + Vector3.Up * 6f;
        }
    }

    /// <summary>Whitened pressure ring racing over the water round the ship.</summary>
    private static void PressureRing(Node world, Vector3 p, float radius)
    {
        var ring = new ShockRing { Scale = new Vector3(radius / 60f, 1f, radius / 60f) };
        world.AddChild(ring);
        ring.GlobalPosition = new Vector3(p.X, 0.3f, p.Z);
        Fx.SeaFoam.At(world, p, radius * 0.55f, 2.5f, 0.7f, 0.5f, 0.3f);
    }

    /// <summary>More fires along the hull for the bigger tiers.</summary>
    private void ExtraFires(Vector3 p, int n)
    {
        if (TargetShip == null) return;
        Vector3 fwd = TargetShip.GlobalBasis.Z.Normalized();
        for (int i = 0; i < n; i++)
        {
            var fire = new ShipFire { Ship = TargetShip, Strength = _rng.RandfRange(0.55f, 0.8f) };
            TargetShip.AddChild(fire);
            float off = (i % 2 == 0 ? 1f : -1f) * _rng.RandfRange(8f, 14f);
            fire.GlobalPosition = p + fwd * off + Vector3.Up * _rng.RandfRange(0.5f, 2.5f);
        }
    }

    private Vector3 RandomCone(Vector3 axis, float deg)
    {
        Basis b = BasisFromY(axis);
        float a = Mathf.DegToRad(deg) * Mathf.Sqrt(_rng.Randf());
        float ph = _rng.Randf() * Mathf.Tau;
        return (b * new Vector3(Mathf.Sin(a) * Mathf.Cos(ph), Mathf.Cos(a), Mathf.Sin(a) * Mathf.Sin(ph))).Normalized();
    }

    public static Basis BasisFromY(Vector3 y)
    {
        y = y.Normalized();
        Vector3 x = (Mathf.Abs(y.Y) < 0.95f ? y.Cross(Vector3.Up) : y.Cross(Vector3.Right)).Normalized();
        Vector3 z = x.Cross(y);
        return new Basis(x, y, z);
    }

    /// <summary>Burn mark with the torn entry hole, projected onto the hull side the missile came from.</summary>
    public static void AddScorch(Ship ship, Vector3 at, Vector3 dir)
    {
        var tex = GD.Load<Texture2D>("res://assets/effects/hit_scorch.png");
        var d = new Decal
        {
            TextureAlbedo = tex, Size = new Vector3(10f, 8f, 10f), CullMask = 1, AlbedoMix = 1f, UpperFade = 0.2f, LowerFade = 0.2f,
            NormalFade = 0.2f,
        };
        ship.AddChild(d);
        // Decal projects along its local -Y: point -Y along the flight direction (into the hull side).
        Vector3 into = new Vector3(dir.X, 0, dir.Z).Normalized();
        d.GlobalBasis = BasisFromY(-into);
        d.GlobalPosition = at - into * 1f;
        // a second, larger soot halo on the deck above the hole
        var d2 = new Decal { TextureAlbedo = tex, Size = new Vector3(14f, 6f, 14f), AlbedoMix = 0.7f, Modulate = new Color(1, 1, 1, 0.75f) };
        ship.AddChild(d2);
        d2.GlobalPosition = at + Vector3.Up * 2f;
    }
}

/// <summary>Expanding white-grey ring on the sea around a blast (decelerating, 60 m in 0.3 s, then fading).</summary>
public partial class ShockRing : MeshInstance3D
{
    private float _t;
    private ShaderMaterial _m;

    public override void _Ready()
    {
        _m = new ShaderMaterial { Shader = new Shader { Code = @"
shader_type spatial;
render_mode blend_mix, depth_draw_never, unshaded, cull_disabled, shadows_disabled;
uniform float radius = 0.1;
uniform float alpha = 0.5;
uniform sampler2D noise : repeat_enable, filter_linear;
void fragment() {
	vec2 c = UV * 2.0 - 1.0;
	float r = length(c);
	float band = exp(-pow((r - radius) / 0.07, 2.0)) * smoothstep(0.0, 0.3, radius);
	float inner = smoothstep(radius, 0.0, r) * 0.25 * (1.0 - radius);
	float n = texture(noise, vec2(atan(c.y, c.x) / 6.283 * 3.0, r * 2.0)).r;
	ALBEDO = vec3(0.92, 0.93, 0.95);
	ALPHA = clamp((band + inner) * n * n * 1.6 * alpha, 0.0, 1.0);
}" }, RenderPriority = 1 };
        _m.SetShaderParameter("noise", Fx.Fx.Noise);
        Mesh = new PlaneMesh { Size = new Vector2(130f, 130f) };
        MaterialOverride = _m;
        CastShadow = ShadowCastingSetting.Off;
    }

    public override void _Process(double delta)
    {
        _t += (float)delta;
        float r = 1f - Mathf.Exp(-_t / 0.12f);
        _m.SetShaderParameter("radius", r * 0.92f);
        _m.SetShaderParameter("alpha", 0.3f * Mathf.Clamp(1f - (_t - 0.15f) / 0.6f, 0f, 1f));
        if (_t > 1f) QueueFree();
    }
}

/// <summary>
/// One piece thrown by the blast: ballistic with drag, tumbling. Hot fragments are glowing heads that leave a
/// ribbon of smoke puffs (orange-lit for the first moments, then dark grey-brown) that lingers and bends in the
/// wind: the radial streak starburst. Plates are modelled chunks (assets/effects/debris). Both splash on landing.
/// </summary>
public partial class Fragment : Node3D
{
    public Vector3 Velocity;
    public bool Trail, Hot;
    /// <summary>Trail particle budget: raise it for fast fragments (about 3 x speed in m/s) or the trail turns into dots.</summary>
    public int TrailAmount = 320;
    public float Seed;
    public Mesh Mesh;
    public float MeshScale = 1f;
    /// <summary>Trail and glow scale (1 = heavy missile fragments).</summary>
    public float Size = 1f;
    /// <summary>Quadratic air drag (per metre); below 0 = default (hot 0.012, plates 0.006). Big plates fly far higher.</summary>
    public float Drag = -1f;
    /// <summary>Seconds before a fragment still in the air is dropped.</summary>
    public float MaxFlight = 9f;
    private float _t, _drag;
    private Fx.Fx.Emitter _trail, _glow;
    private Vector3 _spinAxis;
    private float _spin;
    private bool _landed;

    public override void _Ready()
    {
        _drag = Drag >= 0f ? Drag : Hot ? 0.012f : 0.006f;
        _spinAxis = new Vector3(Mathf.Sin(Seed * 40f), Mathf.Cos(Seed * 17f), Mathf.Sin(Seed * 9f + 1f)).Normalized();
        _spin = 4f + 10f * Seed;
        if (Mesh != null)
            AddChild(new MeshInstance3D { Mesh = Mesh, Scale = Vector3.One * MeshScale });
        if (Trail)
        {
            _trail = Fx.Fx.Make(new Fx.Fx.Spec
            {
                Amount = TrailAmount, LifeMin = 1.2f, LifeMax = 2.2f, EmitBox = new Vector3(0.1f, 0, 0), Spread = 60f, SpeedMin = 0.3f, SpeedMax = 1f,
                Inherit = 0.04f, Tau = 0.9f, Wind = Fx.Fx.WindVelocity(0.9f), RiseStart = 0.6f, RiseEnd = 1f, Swirl = 0.4f,
                SizeStart = Mathf.Lerp(0.3f, 0.75f, Seed) * Size, SizeEnd = Mathf.Lerp(1.1f, 2.6f, Seed) * Size, SizeRand = 0.45f, GrowthPow = 2.2f, FadeIn = 0.03f, FadeOut = 0.75f,
                Opacity = 0.5f, ColorStart = new Color(0.18f, 0.165f, 0.15f), ColorEnd = new Color(0.42f, 0.4f, 0.38f),
                Emission = Hot ? 4f : 0f, EmissionDecay = 0.25f, EmissionColor = new Color(1f, 0.42f, 0.1f), Roundness = 0.4f, Translucency = 0.15f,
                Density = 1.2f, VisibleRadius = 200f, MinAngle = 0.0022f, FixedFps = 60,
            }, "FragTrail");
            AddChild(_trail);
            _trail.Emitting = true;
        }
        if (Hot)
        {
            _glow = Fx.Fx.Make(new Fx.Fx.Spec
            {
                Amount = 8, LifeMin = 0.08f, LifeMax = 0.12f, EmitBox = Vector3.Zero, SpeedMin = 0, SpeedMax = 0, Inherit = 1f, Tau = 100f,
                SizeStart = 0.7f * Size, SizeEnd = 0.5f * Size, Draw = Fx.Fx.Draw.Glow, Intensity = 6f, CoolTime = 100f, Flicker = 0.5f,
                HotColor = new Color(1f, 0.7f, 0.3f), ColdColor = new Color(1f, 0.7f, 0.3f), MinAngle = 0.0015f, VisibleRadius = 50f, FixedFps = 60,
            }, "FragGlow");
            AddChild(_glow);
            _glow.Emitting = true;
        }
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        _t += dt;
        if (_landed)
        {
            if (_t > 8f) QueueFree();
            return;
        }
        Velocity += Vector3.Down * Missile.G * dt;
        Velocity -= Velocity * Velocity.Length() * _drag * dt;
        GlobalPosition += Velocity * dt;
        Basis = new Basis(_spinAxis, _spin * dt) * Basis;
        _trail?.Trail(dt);
        _glow?.Trail(dt);
        // fragments burn out: the glow and the orange in their trail cool within ~1-2 s (no firework streaks)
        float burn = Mathf.Exp(-_t / Mathf.Lerp(0.5f, 1.1f, Seed));
        if (_trail != null && Hot) _trail.DrawMat.SetShaderParameter("emission", 4f * burn);
        if (_glow != null) _glow.DrawMat.SetShaderParameter("intensity", 6f * burn);
        if (_glow != null && burn < 0.08f) _glow.Emitting = false;
        if (GlobalPosition.Y < 0f || _t > MaxFlight)
        {
            _landed = true;
            _t = 0f;
            if (_trail != null) _trail.Emitting = false;
            if (_glow != null) _glow.Emitting = false;
            foreach (Node c in GetChildren())
                if (c is MeshInstance3D m) m.Visible = false;
            if (GlobalPosition.Y < 0.5f) Splash.Water(GetParent(), new Vector3(GlobalPosition.X, 0, GlobalPosition.Z), Mesh != null ? 0.12f * MeshScale : 0.06f);
        }
    }
}

/// <summary>
/// Fire left burning in the hit ship: flames licking from the hole, a flickering light, and the billowing dark
/// column (heavy for the first 90 s, then tapering). With a <see cref="Damage.ImpactHole"/> the fire sits just inside
/// the opening: smoke rolls out of its upper half, turns up within about one hole radius and climbs the hull side,
/// and the flames lick out and up along the plating. Parented to the ship (or the hole) so the source moves with
/// it; the smoke itself is world-space, so the column trails behind a moving ship and leans with the wind.
/// </summary>
public partial class ShipFire : Node3D
{
    public Ship Ship;
    public Damage.ImpactHole Hole;
    public int HullSectionIndex = -1;
    public float Strength = 1f;     // 1 = NSM hit; Hellfire ~0.2; patches 0.3-0.6
    public float Duration = 240f;
    public bool Burning => _t < Duration;
    /// <summary>Current fire level 0..1 (for the glow inside the hole).</summary>
    public float Level { get; private set; } = 1f;
    private float _t;
    private Fx.Fx.Emitter _flames, _column, _low;
    private Fx.Fx.FlashLight _light;
    private AudioStreamPlayer3D _sfx;
    private static readonly List<ShipFire> _active = new();
    /// <summary>Fires alight now (any ship); part damage reads them for heat marks.</summary>
    public static IReadOnlyList<ShipFire> Active => _active;

    public static bool HasActiveFireInSection(Ship ship, int sectionIndex)
    {
        if (ship == null || sectionIndex < 0) return false;
        for (int i = 0; i < _active.Count; i++)
        {
            var f = _active[i];
            if (IsInstanceValid(f) && f.Ship == ship && f.Burning && f.HullSectionIndex == sectionIndex)
                return true;
        }
        return false;
    }

    public override void _EnterTree() { if (!_active.Contains(this)) _active.Add(this); }
    public override void _ExitTree() => _active.Remove(this);

    /// <summary>FX_PROFILE=1: main-thread ms of each step of the last fire's setup (the repeat-blast 68 ms "ignite", b32).</summary>
    public static string ProfLog = "";
    private static readonly bool Profile = System.Environment.GetEnvironmentVariable("FX_PROFILE") == "1";

    public override void _Ready()
    {
        var psw = System.Diagnostics.Stopwatch.StartNew();
        ProfLog = "";
        void M(string step) { if (Profile) { ProfLog += $" {step} {psw.Elapsed.TotalMilliseconds:0.0}"; psw.Restart(); } }
        if (HullSectionIndex < 0 && Ship?.Damage?.State != null)
            HullSectionIndex = Ship.Damage.State.SectionAt(Ship.Damage.Along(GlobalPosition));
        // Cap secondary smoke budgets when a ship already has multiple active fires (multi-missile salvos)
        int sameShip = 0;
        if (Ship != null)
            for (int i = 0; i < _active.Count; i++)
                if (_active[i] != this && IsInstanceValid(_active[i]) && _active[i].Ship == Ship && _active[i].Burning) sameShip++;
        float crowd = sameShip >= 3 ? 0.35f : sameShip >= 1 ? 0.65f : 1f;
        float k = Mathf.Clamp(Strength, 0.05f, 2f);
        float ks = Mathf.Sqrt(k);
        // emitter frame: on a hole, local Z is out of the hull and Y up the plating; out-and-up is the vent direction
        Vector3 vent = Vector3.Up;
        Vector3 box = new Vector3(2.2f, 0.5f, 1.5f) * ks, colBox = new Vector3(2.5f, 0, 0) * ks;
        if (Hole != null)
        {
            float r = Hole.R;
            vent = new Vector3(0f, 0.55f, 0.85f).Normalized();
            box = new Vector3(0.6f * r * Hole.Aspect, 0.2f * r, 0.1f * r);        // the upper half of the opening
            colBox = new Vector3(0.6f * r * Hole.Aspect, 0.25f * r, 0.05f);
        }
        _flames = Fx.Fx.Make(new Fx.Fx.Spec
        {
            Amount = (int)Mathf.Max(6, 36 * k * crowd), LifeMin = 0.8f * ks, LifeMax = 1.4f * ks, EmitBox = box, EmitSphere = false, Direction = vent, Spread = 15f,
            SpeedMin = 2f * ks, SpeedMax = 5f * ks, Tau = 0.5f, Wind = Fx.Fx.WindVelocity(0.4f), RiseStart = 5f * ks, RiseEnd = 7f * ks,
            // on a hole: tongues the size of the opening licking out of the upper lip, not a ball covering it
            SizeStart = Hole != null ? 0.4f * Hole.R : 2.2f * ks, SizeEnd = Hole != null ? 1.2f * Hole.R : 4.5f * ks, GrowthPow = 1.5f, FadeIn = 0.05f, FadeOut = 0.3f,
            Draw = Fx.Fx.Draw.Fireball, Heat = 9f, HeatBias = 0.12f, SoftDistance = Hole != null ? 0.3f : 2f,
            VisibleRadius = 40f * ks, FixedFps = 24,
        }, "Flames");
        M("flames make");
        AddChild(_flames);
        M("flames add");
        if (Hole != null) _flames.Position = new Vector3(0f, 0.6f * Hole.R, -0.25f * Hole.R);   // inside, under the upper lip: the lip hides their base and they never hang below the lower lip
        _column = Fx.Fx.Make(new Fx.Fx.Spec
        {
            // a small fire still needs its puffs to overlap (at 40 they trailed off a moving ship as separate specks)
            Amount = (int)Mathf.Max(60, (k < 0.2f ? 180f : Mathf.Max(140f, 300f * k)) * crowd), LifeMin = 40f * ks, LifeMax = 60f * ks, EmitBox = colBox, Direction = vent, Spread = Hole != null ? 35f : 20f,
            // out of the opening at 3-6 m/s, slowed within ~1 R (short Tau), then buoyancy takes it up the side
            SpeedMin = Hole != null ? 3f * ks : 6f, SpeedMax = Hole != null ? 6f * ks : 10f, Tau = Hole != null ? 0.6f : 4f, Wind = Fx.Fx.WindVelocity(1f),
            RiseStart = 9f * ks, RiseEnd = 2f * ks, Swirl = 1.2f * ks, Turb = 3.2f * ks, TurbScale = 12f * ks, Entrain = 2.6f * ks,
            SizeStart = Hole != null ? Mathf.Max(3f * Hole.R * ks, 1.3f) : 8f, SizeEnd = 55f * k, SizeRand = 0.3f, GrowthPow = 1.8f, FadeIn = 0.4f, FadeOut = 0.45f, Opacity = 1f,
            ColorStart = new Color(0.17f, 0.15f, 0.13f), ColorEnd = new Color(0.5f, 0.47f, 0.43f),
            // from a hole only the first moments glow (strong, slow-decaying glow turned the column into salmon-orange cotton)
            Emission = Hole != null ? 0.6f * Mathf.Clamp(k * 1.5f, 0.2f, 1f) : 1.6f, EmissionDecay = Hole != null ? 0.3f : 1.5f, EmissionCore = 0.9f, EmissionColor = new Color(1f, 0.35f, 0.08f),
            Roundness = 0.2f, Translucency = 0.12f, Density = 1.25f, VisibleRadius = 450f * ks, SoftDistance = Hole != null ? 0.4f : 3f * ks, MinAngle = 0.003f, FixedFps = 20,
        }, "SmokeColumn");
        M("column make");
        AddChild(_column);
        M("column add");
        _low = Fx.Fx.Make(new Fx.Fx.Spec
        {
            // small fires: enough puffs to overlap on a ship under way (10 gave separate dark blobs along the hull)
            Amount = (int)Mathf.Max(8, (k < 0.2f ? 32f : Mathf.Max(10f, 36f * k)) * crowd), LifeMin = 6f * ks, LifeMax = 9f * ks, EmitBox = box * 1.2f, EmitSphere = false, Direction = vent, Spread = 30f,
            SpeedMin = 2f * ks, SpeedMax = 4f * ks, Tau = 1.5f, Wind = Fx.Fx.WindVelocity(0.9f), RiseStart = 4f * ks, RiseEnd = 4f * ks, Swirl = 0.8f * ks,
            SizeStart = 3f * ks, SizeEnd = 9f * ks, FadeIn = 0.3f, FadeOut = 0.5f, Opacity = 0.9f,
            ColorStart = new Color(0.1f, 0.09f, 0.08f), ColorEnd = new Color(0.2f, 0.19f, 0.18f),
            // a small fire lights its smoke only faintly (at full strength a light-missile hole gave salmon-pink puffs)
            Emission = 3f * Mathf.Clamp(k * 1.5f, 0.2f, 1f), EmissionDecay = 0.6f * Mathf.Max(ks, 0.4f), EmissionCore = 0.7f, EmissionColor = new Color(1f, 0.4f, 0.1f), Translucency = 0.1f,
            SoftDistance = Hole != null ? 0.3f : 2f, VisibleRadius = 80f * ks, FixedFps = 24,
        }, "SmokeLow");
        AddChild(_low);
        M("low");
        foreach (var e in new[] { _flames, _column, _low }) e.Emitting = true;
        M("emit");
        if (k >= 0.5f) _sfx = Sfx.Play(this, Sfx.ShipFire, Vector3.Up * 3f, attach: true, fadeIn: 2.5f);
        M("sfx");
        // with a hole the warm light is inside it (Damage.ImpactHole); outside, a weaker one lights the smoke base
        _light = new Fx.Fx.FlashLight { LightColor = new Color(1f, 0.55f, 0.22f), OmniRange = 32f * ks, Peak = 6f, Steady = Hole != null ? 2.5f : 4f, Decay = 2f, Flicker = 0.5f, Life = Duration, ShadowEnabled = false };
        AddChild(_light);
        _light.Position = Hole != null ? new Vector3(0, 1.5f * Hole.R, 1.2f * Hole.R + 1f) : Vector3.Up * 3f;
        M("light");
    }

    private readonly float _ph = GD.Randf() * Mathf.Tau;

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        _t += dt;
        if (Ship != null && (!IsInstanceValid(Ship) || Ship.Sunk))
        {
            Level = 0f;
            Sfx.FadeOut(_sfx, 1.5f);
            foreach (var e in new[] { _flames, _column, _low }) e.Emitting = false;
            Fx.Fx.FreeAfter(this, 10f);
            SetProcess(false);
            return;
        }
        _column.Trail(dt, forcePerFrame: false);
        _low.Trail(dt, forcePerFrame: false);
        float k;
        var st = Ship?.Damage?.State;
        if (st != null && Ships.Hulls.DamageSystem.Governs(Ship) && HullSectionIndex >= 0 && HullSectionIndex < st.Sections.Count)
        {
            float secFire = st.Sections[HullSectionIndex].Fire;
            if (secFire > 0.001f)
            {
                // Keep visual fire alive and proportional to live HullState fire intensity
                _t = Mathf.Min(_t, Duration - 5f);
                k = Mathf.Clamp(secFire, 0.14f, 1f);
            }
            else if (_t > 1.5f)
            {
                // DC extinguished this section's fire — taper out cleanly
                k = 0f;
                _t = Duration + 1f;
            }
            else
            {
                k = 0.25f;
            }
        }
        else
        {
            // Legacy/unmanaged hull: heavy output 90 s, then taper with the fire
            float heavy = Mathf.Min(90f, Duration * 0.4f);
            k = _t < heavy ? 1f : Mathf.Clamp(1f - (_t - heavy) / (Duration - heavy), 0f, 1f);
        }
        Level = k;
        // a fire breathes: output swells and drops every few seconds, so the column comes out in puffs
        float puff = 0.6f + 0.4f * Mathf.Clamp(0.6f * Mathf.Sin(_t * 1.9f + _ph) + 0.4f * Mathf.Sin(_t * 0.73f + 2f * _ph), -1f, 1f);
        _column.AmountRatio = Mathf.Max(k, 0.15f) * puff;
        _flames.AmountRatio = Mathf.Max(k, 0.15f);
        if (_light != null && IsInstanceValid(_light)) _light.Steady = (Hole != null ? 2.5f : 4f) * Mathf.Max(k, 0.08f);
        if (_t > 3f && _sfx != null && IsInstanceValid(_sfx)) _sfx.VolumeDb = Sfx.ShipFire.Db + Mathf.LinearToDb(Mathf.Max(k, 0.12f));
        if (_t > Duration)
        {
            Level = 0f;
            Sfx.FadeOut(_sfx, 4f);
            foreach (var e in new[] { _flames, _column, _low }) e.Emitting = false;
            Fx.Fx.FreeAfter(this, 60f);
            SetProcess(false);
        }
    }
}
