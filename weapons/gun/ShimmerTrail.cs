using System.Collections.Generic;
using Godot;

namespace NavalWargame.Weapons.Gun;

/// <summary>
/// The air distortion a fast round leaves behind it: a camera-facing strip through the points the round passed,
/// each shimmering for <see cref="Life"/> seconds and widening as it fades. The strip is drawn into the strength
/// map of <see cref="ShimmerPost"/>, which bends the finished picture (add trails with ShimmerPost.Attach). Never narrower than
/// <see cref="MinPixels"/> on screen, so it still reads from RTS height; fades out past <see cref="FadeDistance"/>.
/// The owner feeds points with <see cref="Add"/> and calls <see cref="Stop"/> when the round is gone; the strip
/// frees itself once its last point has faded.
/// </summary>
public partial class ShimmerTrail : MeshInstance3D
{
    public float Life = 0.25f, WidthHead = 0.4f, WidthTail = 1.2f, MinPixels = 1.5f, FadeDistance = 2500f;

    private struct P { public Vector3 Pos; public float T, S; }
    private readonly List<P> _pts = new();
    private float _t, _s;
    private bool _stopped;
    private ImmediateMesh _mesh;
    private static Shader _shader;
    private ShaderMaterial _mat;

    public override void _Ready()
    {
        TopLevel = true;
        CastShadow = ShadowCastingSetting.Off;
        _mesh = new ImmediateMesh();
        Mesh = _mesh;
        _shader ??= GD.Load<Shader>("res://weapons/gun/shimmer.gdshader");
        _mat = new ShaderMaterial { Shader = _shader };
        MaterialOverride = _mat;
        // the strip is rebuilt round the camera every frame; keep it out of culling trouble
        CustomAabb = new Aabb(new Vector3(-1e5f, -1e5f, -1e5f), new Vector3(2e5f, 2e5f, 2e5f));
        GlobalTransform = Transform3D.Identity;
    }

    public void Add(Vector3 p)
    {
        if (_pts.Count > 0) _s += (p - _pts[^1].Pos).Length();
        _pts.Add(new P { Pos = p, T = _t, S = _s });
    }

    public void Stop() => _stopped = true;

    public override void _Process(double delta)
    {
        _t += (float)delta;
        while (_pts.Count > 0 && _t - _pts[0].T > Life) _pts.RemoveAt(0);
        if (_stopped && _pts.Count < 2) { QueueFree(); return; }
        _mesh.ClearSurfaces();
        // the camera of the map viewport copies the main one
        var cam = GetViewport()?.GetCamera3D();
        if (cam == null || _pts.Count < 2) return;
        Vector3 eye = cam.GlobalPosition;
        float pxPerRad = GetViewport().GetVisibleRect().Size.Y / (2f * Mathf.Tan(Mathf.DegToRad(cam.Fov) * 0.5f));
        _mesh.SurfaceBegin(Mesh.PrimitiveType.TriangleStrip, _mat);
        for (int i = 0; i < _pts.Count; i++)
        {
            P p = _pts[i];
            Vector3 tan = (i == 0 ? _pts[1].Pos - p.Pos : p.Pos - _pts[i - 1].Pos).Normalized();
            Vector3 view = p.Pos - eye;
            float d = view.Length();
            Vector3 side = tan.Cross(view).Normalized();
            float age = Mathf.Clamp((_t - p.T) / Life, 0f, 1f);
            float w = Mathf.Max(Mathf.Lerp(WidthHead, WidthTail, age), MinPixels * d / pxPerRad);
            float fade = 1f - Mathf.SmoothStep(FadeDistance * 0.7f, FadeDistance, d);
            var c = new Color(1, 1, 1, fade);
            _mesh.SurfaceSetColor(c); _mesh.SurfaceSetUV(new Vector2(0f, age)); _mesh.SurfaceSetUV2(new Vector2(p.S, 0f));
            _mesh.SurfaceAddVertex(p.Pos - side * w * 0.5f);
            _mesh.SurfaceSetColor(c); _mesh.SurfaceSetUV(new Vector2(1f, age)); _mesh.SurfaceSetUV2(new Vector2(p.S, 0f));
            _mesh.SurfaceAddVertex(p.Pos + side * w * 0.5f);
        }
        _mesh.SurfaceEnd();
    }
}
