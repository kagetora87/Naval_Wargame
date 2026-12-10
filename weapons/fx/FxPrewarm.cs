using Godot;

namespace NavalWargame.Weapons.Fx;

/// <summary>
/// Autoload: when a scene with a camera comes up, draws one near-invisible emitter of every effect kind
/// (smoke, fireball, spark, glow, water, shock ring, sea foam, flash light) right in front of the camera
/// for a few frames, so their shaders and pipelines are compiled before the first real explosion.
/// Without it the first blast of a session stalled for about a third of a second (b13 FPS run).
/// FX_PREWARM=0 turns it off (for the A/B).
/// </summary>
public partial class FxPrewarm : Node
{
    private static readonly bool Off = System.Environment.GetEnvironmentVariable("FX_PREWARM") == "0";
    private Node _warmed;
    private int _wait;

    public override void _Ready() => ProcessMode = ProcessModeEnum.Always;

    public override void _Process(double delta)
    {
        if (Off || DisplayServer.GetName() == "headless") return;
        Node scene = GetTree().CurrentScene;
        if (scene == null || scene == _warmed) return;
        Camera3D cam = GetViewport().GetCamera3D();
        if (cam == null) return;
        if (++_wait < 3) return;    // let the scene settle its camera first
        _wait = 0;
        _warmed = scene;
        Warm(scene, cam);
    }

    /// <summary>Spawns the warm-up set in front of the camera. Safe to call again for a new scene.</summary>
    public static void Warm(Node world, Camera3D cam)
    {
        Vector3 at = cam.GlobalPosition - cam.GlobalBasis.Z * 40f;
        Fx.Spec Base(Fx.Draw d) => new Fx.Spec
        {
            Draw = d, Amount = 2, LifeMin = 0.25f, LifeMax = 0.3f, EmitBox = Vector3.Zero, SpeedMin = 0f, SpeedMax = 0f,
            SizeStart = 0.5f, SizeEnd = 0.5f, Opacity = 0.004f, FadeIn = 0f, FadeOut = 0f, EmitTime = 0f, VisibleRadius = 20f,
            Intensity = 0.01f, Heat = 0.01f, ColorStart = new Color(0.5f, 0.5f, 0.5f), ColorEnd = new Color(0.5f, 0.5f, 0.5f),
        };
        foreach (Fx.Draw d in System.Enum.GetValues<Fx.Draw>())
        {
            var s = Base(d);
            if (d == Fx.Draw.Spark || d == Fx.Draw.Water) s.AlignVelocity = true;
            Fx.Burst(world, s, at, default, "Prewarm" + d);
        }
        { var s6 = Base(Fx.Draw.Smoke); s6.SixWay = true; Fx.Burst(world, s6, at, default, "PrewarmSmoke6"); }
        // the trail path (per-frame stepping) and the smoke emission branch use the same shaders; the mesh effects
        // have their own: shock ring (main camera) and sea foam (wake viewport)
        var ring = new ShockRing { Scale = Vector3.One * 0.01f };
        world.AddChild(ring);
        ring.GlobalPosition = at;
        SeaFoam.At(world, at, 0.5f, 0.3f, 0.001f, 0.001f, 0.1f);
        // hull-hole shaders: one set per stencil ref (b17: compiling them at the hit froze the Massive blast ~200 ms)
        var sw = System.Diagnostics.Stopwatch.StartNew();
        Damage.HoleShaders.Warm(world, at);
        // first-use loads of the models a big hit instantiates (b18/b19: cavity model 13 ms at the first hit)
        Damage.HoleTex.Cavity("Light", 0)?.QueueFree();
        GD.Load<PackedScene>("res://assets/effects/debris/debris.gltf");
        // part-damage heat marks: one material overlay per ship, first drawn at the first hit (compile there otherwise)
        {
            var heat = new ShaderMaterial { Shader = GD.Load<Shader>("res://ships/damage/heat_overlay.gdshader") };
            heat.SetShaderParameter("count", 1);
            heat.SetShaderParameter("noise_tex", Fx.Noise);
            var box = new MeshInstance3D { Mesh = new BoxMesh { Size = Vector3.One * 0.01f }, MaterialOverlay = heat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Name = "PrewarmHeat" };
            world.AddChild(box);
            box.GlobalPosition = at;
            Fx.FreeAfter(box, 0.3f);
        }
        GD.Print($"fx-prewarm holes {sw.Elapsed.TotalMilliseconds:0.0} ms (main thread)");
        Fx.Light(world, at, new Color(1f, 0.8f, 0.6f), 1f, 0.001f, 0.05f, 0.2f);
    }
}
