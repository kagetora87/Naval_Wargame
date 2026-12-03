using Godot;

namespace NavalWargame.Weapons.Gun;

/// <summary>
/// Draws heat shimmer as a post-process over the finished picture. A spatial shader's screen texture is copied
/// before the transparent pass, so it has no ocean in it (the ocean is transparent): a strip that refracts it
/// paints a pale band over the sea. Instead the <see cref="ShimmerTrail"/> strips are drawn on their own into a
/// strength map (a viewport with its own empty world and a camera that copies the main one), and one full-screen
/// rectangle above the 3D picture bends the final image, ocean included, where the map is lit.
/// Costs nothing while no trail exists: the map stops updating and the rectangle is hidden.
/// Limit: the map has no ships in it, so a trail passing behind a hull still wobbles the hull's pixels.
/// </summary>
public partial class ShimmerPost : CanvasLayer
{
    /// <summary>Off: rounds leave no trail (frame-rate comparisons).</summary>
    public static bool Enabled = true;
    private static ShimmerPost _inst;
    private SubViewport _map;
    private Camera3D _cam;
    private ColorRect _rect;
    private ShaderMaterial _mat;

    /// <summary>Adds a trail to the shimmer map of the scene <paramref name="world"/> belongs to.</summary>
    public static void Attach(Node world, ShimmerTrail trail, float offsetPx)
    {
        if (_inst == null || !IsInstanceValid(_inst))
        {
            _inst = new ShimmerPost { Name = "ShimmerPost" };
            world.AddChild(_inst);
        }
        _inst._mat.SetShaderParameter("offset_px", offsetPx);
        _inst._map.AddChild(trail);
    }

    public override void _Ready()
    {
        Layer = -1;                    // above the 3D picture, below the HUD
        ProcessPriority = 1000;        // after the camera rig has moved the camera
        _map = new SubViewport
        {
            Name = "ShimmerMap", OwnWorld3D = true, World3D = new World3D(), TransparentBg = false, Msaa3D = Viewport.Msaa.Disabled,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled, PositionalShadowAtlasSize = 0, HandleInputLocally = false,
        };
        AddChild(_map);
        _cam = new Camera3D
        {
            Environment = new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = Colors.Black, TonemapMode = Godot.Environment.ToneMapper.Linear },
        };
        _map.AddChild(_cam);
        _cam.Current = true;
        _mat = new ShaderMaterial { Shader = GD.Load<Shader>("res://weapons/gun/shimmer_post.gdshader") };
        _mat.SetShaderParameter("map_tex", _map.GetTexture());
        _mat.SetShaderParameter("noise_tex", Fx.Fx.Noise);
        // GUN_SHIMMER_DEBUG=1 paints the strength map (red) instead of bending the picture, to check where it acts
        if (System.Environment.GetEnvironmentVariable("GUN_SHIMMER_DEBUG") == "1") _mat.SetShaderParameter("debug_show", 1f);
        _rect = new ColorRect { Material = _mat, MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false };
        _rect.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_rect);
    }

    public override void _Process(double delta)
    {
        bool active = _map.GetChildCount() > 1;       // the camera is always there
        _rect.Visible = active;
        _map.RenderTargetUpdateMode = active ? SubViewport.UpdateMode.Always : SubViewport.UpdateMode.Disabled;
        if (!active) return;
        var main = GetViewport();
        var cam = main?.GetCamera3D();
        if (cam == null) return;
        var size = (Vector2I)main.GetVisibleRect().Size;
        if (_map.Size != size) _map.Size = size;
        _cam.GlobalTransform = cam.GlobalTransform;
        _cam.Fov = cam.Fov; _cam.Near = cam.Near; _cam.Far = cam.Far; _cam.KeepAspect = cam.KeepAspect;
    }
}
