using System.Collections.Generic;
using Godot;

namespace NavalWargame.Weapons.Gun;

/// <summary>
/// Draws heat shimmer over the finished picture. A spatial shader's screen texture is copied before the
/// transparent pass, so it has no ocean in it (the ocean is transparent): a strip in the scene that refracts it
/// paints a pale band over the sea. Instead each <see cref="ShimmerTrail"/> is projected to the screen and drawn
/// as a 2D strip above the 3D picture, with a shader that reads the finished image a few pixels to the side
/// (shimmer_post.gdshader). Only the strips' own pixels are shaded, and nothing is drawn while no trail exists.
/// (A first version drew the strips into a full-screen map viewport: 5-6 ms a frame on Takeru's PC.)
/// Limit: the strips are not hidden by a hull in front of them.
/// </summary>
public partial class ShimmerPost : CanvasLayer
{
    /// <summary>Off: rounds leave no trail (frame-rate comparisons).</summary>
    public static bool Enabled = true;
    private static ShimmerPost _inst;
    private readonly List<ShimmerTrail> _trails = new();
    private Strips _strips;
    private ShaderMaterial _mat;

    /// <summary>Adds a trail to the scene <paramref name="world"/> belongs to.</summary>
    public static void Attach(Node world, ShimmerTrail trail, float offsetPx)
    {
        if (_inst == null || !IsInstanceValid(_inst))
        {
            _inst = new ShimmerPost { Name = "ShimmerPost" };
            world.AddChild(_inst);
        }
        _inst._mat.SetShaderParameter("offset_px", offsetPx);
        _inst._trails.Add(trail);
    }

    public override void _Ready()
    {
        Layer = -1;                    // above the 3D picture, below the HUD
        ProcessPriority = 1000;        // after the camera rig and the guns have moved
        _mat = new ShaderMaterial { Shader = GD.Load<Shader>("res://weapons/gun/shimmer_post.gdshader") };
        _mat.SetShaderParameter("noise_tex", Fx.Fx.Noise);
        // GUN_SHIMMER_DEBUG=1 paints the strips (red) instead of bending the picture, to check where they act
        if (System.Environment.GetEnvironmentVariable("GUN_SHIMMER_DEBUG") == "1") _mat.SetShaderParameter("debug_show", 1f);
        _strips = new Strips { Owner_ = this, Material = _mat, Visible = false };
        AddChild(_strips);
    }

    public override void _Process(double delta)
    {
        for (int i = _trails.Count - 1; i >= 0; i--)
            if (!_trails[i].Step((float)delta)) _trails.RemoveAt(i);
        _strips.Visible = _trails.Count > 0;
        if (_strips.Visible) _strips.QueueRedraw();
    }

    private partial class Strips : Node2D
    {
        public ShimmerPost Owner_;
        private readonly Vector2[] _pts = new Vector2[4];
        private readonly Color[] _cols = new Color[4];
        private readonly Vector2[] _uvs = new Vector2[4];

        public override void _Draw()
        {
            var vp = GetViewport();
            var cam = vp?.GetCamera3D();
            if (cam == null) return;
            Vector3 eye = cam.GlobalPosition;
            float pxPerRad = vp.GetVisibleRect().Size.Y / (2f * Mathf.Tan(Mathf.DegToRad(cam.Fov) * 0.5f));
            foreach (var tr in Owner_._trails)
            {
                var pts = tr.Points;
                bool have = false;
                Vector2 l0 = default, r0 = default; float age0 = 0f, a0 = 0f;
                for (int i = 0; i < pts.Count; i++)
                {
                    var p = pts[i];
                    if (cam.IsPositionBehind(p.Pos)) { have = false; continue; }
                    // screen tangent from the neighbouring point
                    Vector3 q = i == 0 ? (pts.Count > 1 ? pts[1].Pos : p.Pos) : pts[i - 1].Pos;
                    if (cam.IsPositionBehind(q)) { have = false; continue; }
                    Vector2 s = cam.UnprojectPosition(p.Pos), sq = cam.UnprojectPosition(q);
                    Vector2 tan = i == 0 ? sq - s : s - sq;
                    if (tan.LengthSquared() < 1e-6f) tan = Vector2.Right;
                    Vector2 side = tan.Normalized().Orthogonal();
                    float d = (p.Pos - eye).Length();
                    float age = Mathf.Clamp((tr.T - p.T) / tr.Life, 0f, 1f);
                    float w = Mathf.Max(Mathf.Lerp(tr.WidthHead, tr.WidthTail, age) / Mathf.Max(d, 0.1f) * pxPerRad, tr.MinPixels);
                    float fade = 1f - Mathf.SmoothStep(tr.FadeDistance * 0.7f, tr.FadeDistance, d);
                    Vector2 l = s - side * w * 0.5f, r = s + side * w * 0.5f;
                    if (have)
                    {
                        _pts[0] = l0; _pts[1] = r0; _pts[2] = r; _pts[3] = l;
                        _cols[0] = _cols[1] = new Color(1, 1, 1, a0); _cols[2] = _cols[3] = new Color(1, 1, 1, fade);
                        _uvs[0] = new Vector2(0f, age0); _uvs[1] = new Vector2(1f, age0); _uvs[2] = new Vector2(1f, age); _uvs[3] = new Vector2(0f, age);
                        DrawPolygon(_pts, _cols, _uvs);
                    }
                    l0 = l; r0 = r; age0 = age; a0 = fade; have = true;
                }
            }
        }
    }
}
