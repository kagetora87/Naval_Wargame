using System.Collections.Generic;
using Godot;
using NavalWargame.Weapons.Gun;
using F = NavalWargame.Weapons.Fx.Fx;

namespace NavalWargame.Weapons.Mg;

/// <summary>Machine-gun effects: muzzle flash, round striking metal, round landing in the sea.</summary>
public static class MgFx
{
    /// <summary>Muzzle flash: a camera-facing card on the frame of the shot (seen at once on a real GPU) and a short light.</summary>
    public static void Muzzle(Node world, Vector3 at, Vector3 dir, MachineGunSettings s)
    {
        float k = s.MuzzleFlashSize;
        GunFx.FlashCard(world, at + dir * 0.25f * k, 1.1f * k, s.MuzzleFlashTime, 5f);
        F.Light(world, at + dir * 0.3f, new Color(1f, 0.8f, 0.5f), 3f * k, 3f, s.MuzzleFlashTime * 0.4f, s.MuzzleFlashTime);
    }

    /// <summary>A round striking metal: a few sparks and a tiny grey puff.</summary>
    public static void Strike(Node world, Vector3 at, Vector3 normal)
    {
        var outward = Explosion.BasisFromY(normal);
        F.Burst(world, new F.Spec
        {
            Amount = 8, LifeMin = 0.08f, LifeMax = 0.25f, EmitBox = Vector3.Zero, Direction = Vector3.Up, Spread = 55f, SpeedMin = 5f, SpeedMax = 14f, Tau = 1f,
            Gravity = new Vector3(0, -9.8f, 0), SizeStart = 0.03f, SizeEnd = 0.02f, AlignVelocity = true, Stretch = 0.01f, Draw = F.Draw.Spark,
            Intensity = 8f, CoolTime = 0.2f, MinAngle = 0.0016f, VisibleRadius = 10f, EmitTime = 0.01f, FixedFps = 60,
        }, at + normal * 0.05f, outward, "MgSparks");
        F.Burst(world, new F.Spec
        {
            Amount = 2, LifeMin = 0.5f, LifeMax = 0.8f, EmitBox = Vector3.Zero, Direction = Vector3.Up, Spread = 30f, SpeedMin = 1f, SpeedMax = 2f,
            Tau = 0.4f, Wind = F.WindVelocity(), SizeStart = 0.25f, SizeEnd = 0.8f, GrowthPow = 1.5f, FadeIn = 0.02f, FadeOut = 0.6f, Opacity = 0.5f,
            ColorStart = new Color(0.45f, 0.45f, 0.44f), ColorEnd = new Color(0.6f, 0.6f, 0.6f), Translucency = 0.5f, VisibleRadius = 6f, EmitTime = 0.02f,
            SoftDistance = 0.1f, MinAngle = 0.002f, FixedFps = 30,
        }, at + normal * 0.15f, outward, "MgPuff");
    }

    /// <summary>A round landing in the sea: a thin white spout about 1.5 m high, gone in under a second.</summary>
    public static void Splash(Node world, Vector3 at)
    {
        at = at with { Y = 0f };
        F.Burst(world, new F.Spec
        {
            Amount = 14, LifeMin = 0.3f, LifeMax = 0.6f, EmitBox = new Vector3(0.05f, 0, 0), Direction = Vector3.Up, Spread = 8f, SpeedMin = 3f, SpeedMax = 9f,
            Tau = 0.3f, Gravity = new Vector3(0, -9.8f, 0), SizeStart = 0.03f, SizeEnd = 0.025f, AlignVelocity = true, Stretch = 0.03f, Draw = F.Draw.Spark,
            Intensity = 1.1f, CoolTime = 100f, HotColor = new Color(0.9f, 0.93f, 0.96f), ColdColor = new Color(0.9f, 0.93f, 0.96f),
            MinAngle = 0.0012f, VisibleRadius = 8f, EmitTime = 0.02f, FloorY = -0.1f, FixedFps = 60,
        }, at, default, "MgSplashSpray");
        F.Burst(world, new F.Spec
        {
            Amount = 4, LifeMin = 0.4f, LifeMax = 0.7f, EmitBox = new Vector3(0.1f, 0, 0), Direction = Vector3.Up, Spread = 6f, SpeedMin = 2f, SpeedMax = 6f,
            Tau = 0.2f, Gravity = new Vector3(0, -9.8f, 0), SizeStart = 0.15f, SizeEnd = 0.35f, FadeIn = 0.01f, FadeOut = 0.6f, Opacity = 0.55f,
            ColorStart = new Color(0.93f, 0.95f, 0.97f), ColorEnd = new Color(0.9f, 0.92f, 0.95f), Roundness = 0.15f, Translucency = 0.9f,
            FloorY = -0.2f, VisibleRadius = 8f, EmitTime = 0.02f, SoftDistance = 0.2f, MinAngle = 0.002f, FixedFps = 30,
        }, at, default, "MgSplashCore");
    }
}

/// <summary>All tracers of one gun drawn as camera-facing glowing streaks in one mesh (one draw call), rebuilt every
/// frame. A streak trails behind the round, bright at the head; it is never thinner than 1.5 px on screen.</summary>
public partial class MgTracers : MeshInstance3D
{
    private ImmediateMesh _mesh;
    private ShaderMaterial _mat;
    private static Shader _shader;

    public override void _Ready()
    {
        _mesh = new ImmediateMesh();
        Mesh = _mesh;
        _shader ??= new Shader
        {
            Code = @"shader_type spatial;
render_mode unshaded, blend_add, cull_disabled, depth_draw_never, fog_disabled;
uniform vec3 hot : source_color = vec3(1.0, 0.62, 0.32);
uniform float glow = 8.0;
void fragment() {
    // UV.x 0 = head .. 1 = tail, UV.y across
    float across = 1.0 - abs(UV.y * 2.0 - 1.0);
    float along = pow(1.0 - UV.x, 1.6);
    float a = smoothstep(0.0, 0.8, across) * along;
    ALBEDO = mix(hot, vec3(1.0, 0.9, 0.75), smoothstep(0.6, 1.0, across) * (1.0 - UV.x)) * glow * a;
}",
        };
        _mat = new ShaderMaterial { Shader = _shader };
        MaterialOverride = _mat;
        CastShadow = ShadowCastingSetting.Off;
        TopLevel = true;
        ExtraCullMargin = 16384f;
    }

    public void Draw(List<(Vector3 pos, Vector3 vel)> rounds, MachineGunSettings s)
    {
        if (_mesh == null) return;
        _mesh.ClearSurfaces();
        var cam = GetViewport()?.GetCamera3D();
        if (rounds.Count == 0 || cam == null) return;
        _mat.SetShaderParameter("glow", s.TracerGlow);
        Vector3 eye = cam.GlobalPosition;
        float pxAngle = Mathf.DegToRad(cam.Fov) / Mathf.Max(GetViewport().GetVisibleRect().Size.Y, 1f);
        _mesh.SurfaceBegin(Mesh.PrimitiveType.Triangles);
        foreach (var (p, v) in rounds)
        {
            Vector3 d = v.Normalized();
            Vector3 tail = p - d * s.TracerLength;
            Vector3 view = (p - eye).Normalized();
            Vector3 side = d.Cross(view).Normalized();
            float w = Mathf.Max(s.TracerWidth, 1.5f * pxAngle * (p - eye).Length()) * 0.5f;
            Vector3 a = p + side * w, b = p - side * w, c = tail - side * w, e = tail + side * w;
            _mesh.SurfaceSetUV(new Vector2(0, 0)); _mesh.SurfaceAddVertex(a);
            _mesh.SurfaceSetUV(new Vector2(0, 1)); _mesh.SurfaceAddVertex(b);
            _mesh.SurfaceSetUV(new Vector2(1, 1)); _mesh.SurfaceAddVertex(c);
            _mesh.SurfaceSetUV(new Vector2(0, 0)); _mesh.SurfaceAddVertex(a);
            _mesh.SurfaceSetUV(new Vector2(1, 1)); _mesh.SurfaceAddVertex(c);
            _mesh.SurfaceSetUV(new Vector2(1, 0)); _mesh.SurfaceAddVertex(e);
        }
        _mesh.SurfaceEnd();
    }
}
