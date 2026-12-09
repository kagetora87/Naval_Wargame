using System.Collections.Generic;
using Godot;
using NavalWargame.World;

namespace NavalWargame.Weapons.Fx;

/// <summary>
/// Shared effect resources and an emitter builder. Every missile/explosion particle uses one process shader
/// (fx_particles.gdshader) with per-emitter uniforms, and one of three draw shaders: lit smoke puffs
/// (fx_smoke), the explosion flipbook (fx_fireball) or additive sparks/glows (fx_spark).
/// </summary>
public static partial class Fx
{
    public enum Draw { Smoke, Fireball, Spark, Glow, Water }

    /// <summary>Frame groups of the water atlas (tools/fx/watergen.py).</summary>
    public enum WaterFrames { Jet = 0, Body = 4, Drops = 8, Mist = 12 }

    private static Shader _proc, _smoke, _fire, _spark, _flame, _water;
    private static Texture2D _smokeAtlas, _flipbook, _noise, _waterAtlas;
    private static QuadMesh _quad;

    public static Shader ProcShader => _proc ??= GD.Load<Shader>("res://weapons/fx/fx_particles.gdshader");
    public static Texture2D SmokeAtlas => _smokeAtlas ??= GD.Load<Texture2D>("res://assets/effects/smoke_atlas.png");
    public static Texture2D WaterAtlas => _waterAtlas ??= GD.Load<Texture2D>("res://assets/effects/water_atlas.png");
    public static Texture2D Flipbook => _flipbook ??= GD.Load<Texture2D>("res://assets/effects/fire_flipbook.png");

    public static Texture2D Noise => _noise ??= new NoiseTexture2D
    {
        Width = 256, Height = 256, Seamless = true, GenerateMipmaps = true,
        Noise = new FastNoiseLite { NoiseType = FastNoiseLite.NoiseTypeEnum.SimplexSmooth, Frequency = 0.02f, FractalOctaves = 4 },
    };

    /// <summary>Wind as an air velocity (m/s, world).</summary>
    public static Vector3 WindVelocity(float scale = 1f) => new Vector3(Wind.Direction.X, 0f, Wind.Direction.Y) * Wind.Speed * scale;

    /// <summary>Parameters for one emitter. Field names match fx_particles.gdshader uniforms.</summary>
    public sealed class Spec
    {
        public int Amount = 32;
        public float LifeMin = 2f, LifeMax = 3f;
        public bool OneShot;
        public float Explosiveness;
        /// <summary>Bursts: seconds over which all particles are emitted. Godot's explosiveness is a fraction of
        /// the lifetime, so a fixed fraction spreads a long-lived burst over seconds; this keeps it a burst.</summary>
        public float EmitTime = -1f;
        public Vector3 EmitBox = new(0.2f, 0.2f, 0.2f);
        public bool EmitSphere = true;
        public Vector3 Direction = Vector3.Up;
        public float Spread = 30f, SpeedMin = 1f, SpeedMax = 2f, Inherit;
        /// <summary>Emitter velocity for bursts (e.g. the ship's), scaled by <see cref="Inherit"/>; moving emitters use Trail().</summary>
        public Vector3 Velocity;
        public float Tau = 1.5f;
        public Vector3 Gravity, Wind;
        public float RiseStart, RiseEnd, Swirl;
        /// <summary>Shared large-eddy velocity (m/s) and eddy size (m): columns meander and billow as a whole.</summary>
        public float Turb, TurbScale = 12f, Entrain;
        public float SizeStart = 1f, SizeEnd = 4f, SizeRand = 0.3f, GrowthPow = 2f;
        public float FadeIn = 0.1f, FadeOut = 0.4f, Opacity = 1f;
        public Color ColorStart = new(0.7f, 0.7f, 0.7f), ColorEnd = new(0.7f, 0.7f, 0.7f);
        public float Spin = 0.3f;
        public bool AlignVelocity;
        public float Stretch = 0.03f;
        public float FloorY = -1000f;
        /// <summary>Extra horizontal speed (m/s) outward from the emitter centre: base surge rings.</summary>
        public float Radial;
        public Draw Draw = Draw.Smoke;
        // draw-material parameters
        public float Emission, EmissionDecay = 0.5f, EmissionCore;
        /// <summary>Big explosion smoke: draw with the simulated six-way-lit flipbook (fx_smoke6) when
        /// <see cref="SixWayOn"/> is set. The flipbook holds the puff's own growth, so the card stays near full size.</summary>
        public bool SixWay;
        public Color EmissionColor = new(1f, 0.45f, 0.12f);
        public float Roundness = 0.45f, Translucency = 0.35f, Density = 1f, SoftDistance = 2f, MinAngle = 0.0025f;
        public float Heat = 9f, HeatBias;
        public float Intensity = 6f, CoolTime = 0.8f, Flicker;
        public Color HotColor = new(1f, 0.85f, 0.55f), ColdColor = new(0.9f, 0.22f, 0.03f);
        // water draw (Draw.Water): atlas frame group, erosion over life, edge softness, solidity
        public WaterFrames WaterFrames = WaterFrames.Jet;
        public float Erode = 0.6f, Edge = 0.18f, Solid = 0.7f;
        public float VisibleRadius = 120f;
        /// <summary>Godot only simulates GPU particles whose box passes camera culling, so a long-lived source
        /// nobody has looked at yet has emitted nothing and a column appears from scratch when the camera pans
        /// over. A box this large always contains the camera, so the system keeps running off screen.</summary>
        public bool AlwaysProcess;
        public int FixedFps = 30;
    }

    /// <summary>A GPU particle emitter driven by fx_particles.gdshader; call <see cref="Trail"/> each frame on a
    /// moving emitter to keep its trail continuous.</summary>
    public partial class Emitter : GpuParticles3D
    {
        public ShaderMaterial Proc;
        public ShaderMaterial DrawMat;
        /// <summary>Set on emitters from <see cref="Rent"/>.</summary>
        public string PoolKey;
        private Vector3 _last;
        private bool _hasLast;

        /// <summary>Spawn spread along this frame's movement, with inherited velocity.</summary>
        public void Trail(float dt, bool forcePerFrame = true)
        {
            // a fast moving emitter (missile, fragment) must step with the rendered frame: with a fixed particle rate,
            // frames that run no particle step leave their segment empty and the trail breaks into beads. Slow emitters
            // (burning ship smoke columns) pass forcePerFrame=false to keep their FixedFps budget.
            if (forcePerFrame && FixedFps != 0) FixedFps = 0;
            Vector3 p = GlobalPosition;
            Vector3 d = _hasLast ? p - _last : Vector3.Zero;
            _last = p;
            _hasLast = true;
            Proc.SetShaderParameter("emitter_delta", d);
            Proc.SetShaderParameter("emitter_velocity", dt > 0f ? d / dt : Vector3.Zero);
        }

        public void ResetTrail() => _hasLast = false;
    }

    /// <summary>FX_DEBUG_TINT=1: smoke emitters tinted by type (=2: each emitter its own hue), with emitter create/free
    /// frames in the log. For hunting effects that pop or flicker (docs/workflows/explosion-effects.md).</summary>
    /// <summary>Six-way smoke for specs that ask for it (FX_SIXWAY=0 off). Test runs flip it between blasts for A/B.</summary>
    public static bool SixWayOn = System.Environment.GetEnvironmentVariable("FX_SIXWAY") != "0"
        && ResourceLoader.Exists("res://assets/effects/smoke6_a.png");
    private static Shader _smoke6;
    private static Texture2D _six_a, _six_b;
    private static bool UseSixWay(Spec s) => s.SixWay && SixWayOn && s.Draw == Draw.Smoke;

    /// <summary>Emitters built so far (profiling).</summary>
    public static int MadeCount;

    public static readonly bool DebugTint = (System.Environment.GetEnvironmentVariable("FX_DEBUG_TINT") ?? "") != "";
    public static readonly bool TintPerEmitter = System.Environment.GetEnvironmentVariable("FX_DEBUG_TINT") == "2";
    private static int _tintN;
    private static readonly System.Collections.Generic.HashSet<string> _tinted = new();

    public static Emitter Make(Spec s, string name = "Fx")
    {
        MadeCount++;
        FrameProbe.Made(name);
        var proc = new ShaderMaterial { Shader = ProcShader };
        ConfigureProc(proc, s, name);
        ShaderMaterial draw = DrawMaterial(s);
        _quad ??= new QuadMesh { Size = Vector2.One };
        var mesh = new QuadMesh { Size = Vector2.One, Material = draw };
        var e = new Emitter
        {
            Name = name,
            Amount = s.Amount,
            ProcessMaterial = proc,
            DrawPass1 = mesh,
            LocalCoords = false,
            DrawOrder = GpuParticles3D.DrawOrderEnum.ViewDepth,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Interpolate = true,
            Proc = proc,
            DrawMat = draw,
            Emitting = false,
        };
        ConfigureEmitter(e, s);
        return e;
    }

    private static void ConfigureEmitter(Emitter e, Spec s)
    {
        float r = s.AlwaysProcess ? 6000f : s.VisibleRadius;
        // a one-shot emitter stops at the end of its first cycle and Godot drops the particles still due to restart
        // then: give the cycle room for the emission spread so late-emitted particles live their full life
        e.Lifetime = s.LifeMax + (s.OneShot ? s.LifeMax * (1f - s.Explosiveness) : 0f);
        e.OneShot = s.OneShot;
        e.Explosiveness = s.Explosiveness;
        e.VisibilityAabb = new Aabb(new Vector3(-r, -r * 0.3f, -r), new Vector3(2 * r, 2 * r, 2 * r));
        e.FixedFps = s.FixedFps;
    }

    private static void ConfigureProc(ShaderMaterial proc, Spec s, string name)
    {
        proc.SetShaderParameter("emit_box", s.EmitBox);
        proc.SetShaderParameter("emit_sphere", s.EmitSphere);
        proc.SetShaderParameter("direction", s.Direction.Normalized());
        proc.SetShaderParameter("spread", s.Spread);
        proc.SetShaderParameter("speed_min", s.SpeedMin);
        proc.SetShaderParameter("speed_max", s.SpeedMax);
        proc.SetShaderParameter("inherit", s.Inherit);
        proc.SetShaderParameter("emitter_velocity", s.Velocity);
        proc.SetShaderParameter("life_min", s.LifeMin);
        proc.SetShaderParameter("life_max", s.LifeMax);
        proc.SetShaderParameter("tau", s.Tau);
        proc.SetShaderParameter("gravity", s.Gravity);
        proc.SetShaderParameter("wind", s.Wind);
        proc.SetShaderParameter("rise_start", s.RiseStart);
        proc.SetShaderParameter("rise_end", s.RiseEnd);
        proc.SetShaderParameter("swirl", s.Swirl);
        proc.SetShaderParameter("turb", s.Turb);
        proc.SetShaderParameter("turb_scale", s.TurbScale);
        proc.SetShaderParameter("entrain", s.Entrain);
        // the simulated puff grows inside its frame, so the card starts near full size (b16 at 1.15/1.35 drew it ~1.7x the
        // old smoke; b23 frames the body tightly, so the puff fills most of the card). Start near the old size: at 0.45 of
        // the end size (b26) the early puffs were ~1.7x the old ones and hid the fireball at 1-2 s
        proc.SetShaderParameter("size_start", UseSixWay(s) ? s.SizeStart * 1.2f : s.SizeStart);
        proc.SetShaderParameter("size_end", UseSixWay(s) ? s.SizeEnd * 0.7f : s.SizeEnd);
        proc.SetShaderParameter("size_rand", s.SizeRand);
        proc.SetShaderParameter("growth_pow", s.GrowthPow);
        proc.SetShaderParameter("fade_in", s.FadeIn);
        proc.SetShaderParameter("fade_out", s.FadeOut);
        proc.SetShaderParameter("opacity", s.Opacity);
        Color c0 = s.ColorStart, c1 = s.ColorEnd;
        if (DebugTint && s.Draw == Draw.Smoke)
        {
            // FX_DEBUG_TINT=1: each smoke emitter type in its own hue, to tell which one drops out in the flicker frames
            uint hsh = 2166136261u; foreach (char ch in name) hsh = (hsh ^ ch) * 16777619u;   // stable across runs (string.GetHashCode is not)
            float hue = (hsh % 997u) / 997f;
            if (TintPerEmitter) hue = (_tintN++ * 0.618034f) % 1f;
            c0 = c1 = Color.FromHsv(hue, 0.85f, 0.9f);
            if (TintPerEmitter) GD.Print($"fx-tint {name} #{_tintN} hue={hue:0.000} frame={Engine.GetProcessFrames()}");
            else if (_tinted.Add(name)) GD.Print($"fx-tint {name} hue={hue:0.000}");
        }
        proc.SetShaderParameter("color_start", c0);
        proc.SetShaderParameter("color_end", c1);
        proc.SetShaderParameter("frames", s.Draw == Draw.Smoke ? 16f : 4f);
        proc.SetShaderParameter("spin", s.Spin);
        proc.SetShaderParameter("align_velocity", s.AlignVelocity);
        proc.SetShaderParameter("stretch", s.Stretch);
        proc.SetShaderParameter("floor_y", s.FloorY);
        proc.SetShaderParameter("radial", s.Radial);
        proc.SetShaderParameter("emitter_delta", Vector3.Zero);
    }

    // ---------------------------------------------------------------- emitter pool
    // Building an emitter (two materials, a mesh, a particle buffer) costs little alone, but a Massive blast makes ~110
    // at once (82 of them fragment trails and glows) and that frame took 100-165 ms (b34). Pooled emitters keep their
    // materials and buffers: renting one only resets its parameters. Opt-in (Rent/Return), so callers that set extra
    // material parameters of their own (chaff) never get a dirty emitter.
    private static readonly Dictionary<string, Stack<Emitter>> _pool = new();
    private static Node3D _poolHolder;
    public const int PoolCapPerKey = 96;

    private static string PoolKey(Spec s, string name) => $"{name}|{s.Amount}|{(int)s.Draw}|{UseSixWay(s)}";

    /// <summary>Like <see cref="Make"/>, from the pool when one of the same kind and size is free. Give it back with
    /// <see cref="Return"/> once its particles are gone (never QueueFree it).</summary>
    public static Emitter Rent(Spec s, string name)
    {
        string key = PoolKey(s, name);
        if (_pool.TryGetValue(key, out var stack))
            while (stack.Count > 0)
            {
                var e = stack.Pop();
                if (!GodotObject.IsInstanceValid(e)) continue;
                FrameProbe.Made(name + "(pooled)");
                e.GetParent()?.RemoveChild(e);
                ConfigureEmitter(e, s);
                ConfigureProc(e.Proc, s, name);
                ApplyDraw(e.DrawMat, s);
                e.ResetTrail();
                e.Transform = Transform3D.Identity;
                e.Visible = true;
                e.PoolKey = key;
                return e;
            }
        var n = Make(s, name);
        n.PoolKey = key;
        return n;
    }

    /// <summary>Stops a rented emitter and parks it for reuse (frees it if its kind's pool is full).</summary>
    public static void Return(Emitter e)
    {
        if (e == null || !GodotObject.IsInstanceValid(e)) return;
        e.Emitting = false;
        if (e.PoolKey == null) { e.QueueFree(); return; }
        if (!_pool.TryGetValue(e.PoolKey, out var stack)) _pool[e.PoolKey] = stack = new Stack<Emitter>();
        if (stack.Count >= PoolCapPerKey) { e.QueueFree(); return; }
        if (_poolHolder == null || !GodotObject.IsInstanceValid(_poolHolder))
        {
            _poolHolder = new Node3D { Name = "FxPool" };
            ((SceneTree)Engine.GetMainLoop()).Root.AddChild(_poolHolder);
        }
        e.Visible = false;
        e.GetParent()?.RemoveChild(e);
        _poolHolder.AddChild(e);
        stack.Push(e);
    }

    /// <summary>Pooled emitters free right now, by kind (profiling).</summary>
    public static int PooledCount { get { int n = 0; foreach (var st in _pool.Values) n += st.Count; return n; } }

    private static Shader ShaderFor(Spec s)
    {
        switch (s.Draw)
        {
            case Draw.Fireball:
                return _fire ??= GD.Load<Shader>("res://weapons/fx/fx_fireball.gdshader");
            case Draw.Spark:
            case Draw.Glow:
                return _spark ??= GD.Load<Shader>("res://weapons/fx/fx_spark.gdshader");
            case Draw.Water:
                return _water ??= GD.Load<Shader>("res://weapons/fx/fx_water.gdshader");
            case Draw.Smoke when UseSixWay(s):
                return _smoke6 ??= GD.Load<Shader>("res://weapons/fx/fx_smoke6.gdshader");
            default:
                return _smoke ??= GD.Load<Shader>("res://weapons/fx/fx_smoke.gdshader");
        }
    }

    public static ShaderMaterial DrawMaterial(Spec s)
    {
        var m = new ShaderMaterial { Shader = ShaderFor(s) };
        ApplyDraw(m, s);
        return m;
    }

    public static void ApplyDraw(ShaderMaterial m, Spec s)
    {
        switch (s.Draw)
        {
            case Draw.Fireball:
                m.SetShaderParameter("flipbook", Flipbook);
                m.SetShaderParameter("heat", s.Heat);
                m.SetShaderParameter("heat_bias", s.HeatBias);
                m.SetShaderParameter("min_angle", s.MinAngle);
                m.SetShaderParameter("soft_distance", s.SoftDistance);
                break;
            case Draw.Spark:
            case Draw.Glow:
                m.SetShaderParameter("intensity", s.Intensity);
                m.SetShaderParameter("cool_time", s.CoolTime);
                m.SetShaderParameter("aligned", s.Draw == Draw.Spark);
                m.SetShaderParameter("hot_color", s.HotColor);
                m.SetShaderParameter("cold_color", s.ColdColor);
                m.SetShaderParameter("flicker", s.Flicker);
                m.SetShaderParameter("min_angle", s.MinAngle);
                break;
            case Draw.Water:
                m.SetShaderParameter("atlas", WaterAtlas);
                m.SetShaderParameter("frame_first", (float)(int)s.WaterFrames);
                m.SetShaderParameter("aligned", s.AlignVelocity);
                m.SetShaderParameter("erode", s.Erode);
                m.SetShaderParameter("edge", s.Edge);
                m.SetShaderParameter("solid", s.Solid);
                m.SetShaderParameter("roundness", s.Roundness);
                m.SetShaderParameter("translucency", s.Translucency);
                m.SetShaderParameter("soft_distance", s.SoftDistance);
                m.SetShaderParameter("min_angle", s.MinAngle);
                break;
            case Draw.Smoke when UseSixWay(s):
                m.SetShaderParameter("map_a", _six_a ??= GD.Load<Texture2D>("res://assets/effects/smoke6_a.png"));
                m.SetShaderParameter("map_b", _six_b ??= GD.Load<Texture2D>("res://assets/effects/smoke6_b.png"));
                m.SetShaderParameter("emission", s.Emission);
                m.SetShaderParameter("emission_decay", s.EmissionDecay);
                m.SetShaderParameter("emission_core", s.EmissionCore);
                m.SetShaderParameter("emission_color", s.EmissionColor);
                m.SetShaderParameter("density", s.Density * 1.4f);   // the sim's soft edges read thinner than the atlas puffs (b17 RTS)
                m.SetShaderParameter("soft_distance", s.SoftDistance);
                m.SetShaderParameter("min_angle", s.MinAngle);
                break;
            default:
                m.SetShaderParameter("atlas", SmokeAtlas);
                m.SetShaderParameter("emission", s.Emission);
                m.SetShaderParameter("emission_decay", s.EmissionDecay);
                m.SetShaderParameter("emission_core", s.EmissionCore);
                m.SetShaderParameter("emission_color", s.EmissionColor);
                m.SetShaderParameter("roundness", s.Roundness);
                m.SetShaderParameter("translucency", s.Translucency);
                m.SetShaderParameter("density", s.Density);
                m.SetShaderParameter("soft_distance", s.SoftDistance);
                m.SetShaderParameter("min_angle", s.MinAngle);
                break;
        }
        m.RenderPriority = 2;   // after the ocean
    }

    /// <summary>Fires a one-shot burst emitter at a world point and frees it after its life.</summary>
    public static Emitter Burst(Node parent, Spec s, Vector3 at, Basis basis = default, string name = "Burst")
    {
        s.OneShot = true;
        float emit = s.EmitTime >= 0f ? s.EmitTime : Mathf.Min(0.1f * s.LifeMax, 0.25f);
        s.Explosiveness = Mathf.Clamp(1f - emit / Mathf.Max(s.LifeMax, 0.01f), 0f, 1f);
        var e = Make(s, name);
        if (DebugTint) GD.Print($"fx-burst {name} frame={Engine.GetProcessFrames()} amount={s.Amount}");
        parent.AddChild(e);
        e.GlobalTransform = new Transform3D(basis == default ? Basis.Identity : basis, at);
        e.Restart();
        e.Emitting = true;
        FreeAfter(e, s.LifeMax + 1f);
        return e;
    }

    /// <summary>Runs an action after a delay in game time (pauses with the game). Skipped if the world is gone.</summary>
    public static void After(Node world, float seconds, System.Action a)
    {
        if (seconds <= 0f) { a(); return; }
        var t = world.GetTree().CreateTimer(seconds, false);
        t.Timeout += () => { if (GodotObject.IsInstanceValid(world)) a(); };
    }

    public static void FreeAfter(Node n, float seconds)
    {
        var t = n.GetTree().CreateTimer(seconds, false);
        t.Timeout += () =>
        {
            if (!GodotObject.IsInstanceValid(n)) return;
            if (DebugTint) GD.Print($"fx-free {n.Name} frame={Engine.GetProcessFrames()}");
            n.QueueFree();
        };
    }

    // ---------------------------------------------------------------- flame cone
    private static ArrayMesh _cone;

    /// <summary>Flame mesh: base at z=0 (radius 1), bulging then tapering to the tip at z=1. Scale it to size.
    /// UV.x runs round the flame.</summary>
    public static ArrayMesh FlameCone()
    {
        if (_cone != null) return _cone;
        const int Seg = 20, Rings = 16;
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        var verts = new List<Vector3>();
        for (int k = 0; k <= Rings; k++)
        {
            float z = (float)k / Rings;
            float r = Mathf.Lerp(1f, 1.35f, Mathf.Sin(Mathf.Min(z * 3f, 1f) * Mathf.Pi * 0.5f)) * Mathf.Pow(1f - z, 0.75f) + 0.02f;
            for (int i = 0; i <= Seg; i++)
            {
                float a = Mathf.Tau * i / Seg;
                var p = new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r, z);
                st.SetUV(new Vector2((float)i / Seg, z));
                st.SetNormal(new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0.25f).Normalized());
                st.AddVertex(p);
            }
        }
        for (int k = 0; k < Rings; k++)
        for (int i = 0; i < Seg; i++)
        {
            int a = k * (Seg + 1) + i, b = a + 1, c = a + Seg + 1, d = c + 1;
            st.AddIndex(a); st.AddIndex(c); st.AddIndex(b);
            st.AddIndex(b); st.AddIndex(c); st.AddIndex(d);
        }
        _cone = st.Commit();
        return _cone;
    }

    public static MeshInstance3D Flame(float intensity, Color core, Color mid, Color edge, float diamonds)
    {
        var m = new ShaderMaterial { Shader = _flame ??= GD.Load<Shader>("res://weapons/fx/fx_flame.gdshader"), RenderPriority = 3 };
        m.SetShaderParameter("noise", Noise);
        m.SetShaderParameter("intensity", intensity);
        m.SetShaderParameter("core_color", core);
        m.SetShaderParameter("mid_color", mid);
        m.SetShaderParameter("edge_color", edge);
        m.SetShaderParameter("diamonds", diamonds);
        return new MeshInstance3D { Mesh = FlameCone(), MaterialOverride = m, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
    }

    /// <summary>Short-lived flickering omni light.</summary>
    public partial class FlashLight : OmniLight3D
    {
        public float Peak = 8f, Hold = 0.05f, Decay = 0.3f, Steady, Flicker;
        private float _t;
        public float Life = 1f;

        public override void _Process(double delta)
        {
            _t += (float)delta;
            float e = _t < Hold ? Peak : Steady + (Peak - Steady) * Mathf.Exp(-(_t - Hold) / Mathf.Max(Decay, 0.01f));
            if (Flicker > 0f) e *= 1f - Flicker * 0.5f * (1f + Mathf.Sin(_t * 31f) * Mathf.Sin(_t * 17f + 1f));
            LightEnergy = e;
            if (_t > Life) QueueFree();
        }
    }

    public static FlashLight Light(Node parent, Vector3 at, Color c, float range, float peak, float decay, float life, float steady = 0f, float flicker = 0f)
    {
        var l = new FlashLight
        {
            LightColor = c, OmniRange = range, Peak = peak, Decay = decay, Life = life, Steady = steady, Flicker = flicker,
            ShadowEnabled = false, OmniAttenuation = 1.2f, LightEnergy = peak,
        };
        parent.AddChild(l);
        l.GlobalPosition = at;
        return l;
    }
}
