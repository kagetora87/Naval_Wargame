using System.Collections.Generic;
using Godot;

namespace NavalWargame.Ships.Markings;

/// <summary>
/// Paints a ship's hull number and name as decals on its hull, from its registry record, the class
/// layout (where) and the navy style (how). Repaints whenever the record or the files change.
/// The decals only land on the layout's target meshes (render layer <see cref="HullLayer"/>), so they
/// never spill onto water, crew or deck fittings. Rig is generic: any model with a layout file works.
/// </summary>
public partial class ShipMarkings : Node3D
{
    /// <summary>Render layer (1-based) that hull meshes join so only they receive marking decals.</summary>
    public const int HullLayer = 20;

    public Ship Ship;
    public Node3D Model;
    public string ClassId = "";
    public ClassMarkingLayout Layout;
    public ShipRecord Record;

    private readonly List<Decal> _decals = new();
    private List<Vector3[]> _tris;               // hull triangles in model space
    private string _stamp = "";

    /// <summary>Decals that are currently painted (for tests and readouts).</summary>
    public IReadOnlyList<Decal> Decals => _decals;

    public static ShipMarkings Attach(Ship ship, Node3D model, string classId)
    {
        var layout = ClassMarkingLayout.Load(classId);
        if (layout == null) return null;
        var m = new ShipMarkings { Name = "Markings", Ship = ship, Model = model, ClassId = classId, Layout = layout };
        model.AddChild(m);
        return m;
    }

    public override void _Ready()
    {
        foreach (var name in Layout.TargetMeshes)
            if (Model.FindChild(name, true, false) is GeometryInstance3D gi)
                gi.SetLayerMaskValue(HullLayer, true);
        Repaint();
    }

    public override void _Process(double delta)
    {
        // Live edits from the Tuning screen: repaint when any layout or style value changes.
        if (Engine.GetProcessFrames() % 30 != 0) return;
        if (Stamp() != _stamp) Repaint();
    }

    private string Stamp()
    {
        var L = Layout;
        var st = Record != null ? NavyMarkingStyle.Load(Record.Navy) : null;
        return $"{Record?.Name}|{Record?.HullNumber}|{Record?.Navy}|{L.FadeDistance}|{L.PixelsPerMetre}|{L.ProjectionDepth}"
             + $"|{L.BowEnabled}{L.BowKind}{L.BowStation}{L.BowHeight}{L.BowCharHeight}{L.BowMaxWidth}{L.BowScheme}"
             + $"|{L.QuarterEnabled}{L.QuarterKind}{L.QuarterStation}{L.QuarterHeight}{L.QuarterCharHeight}{L.QuarterMaxWidth}{L.QuarterScheme}"
             + $"|{L.TransomEnabled}{L.TransomKind}{L.TransomHeight}{L.TransomLateral}{L.TransomCharHeight}{L.TransomMaxWidth}{L.TransomScheme}"
             + $"|{L.DeckEnabled}{L.DeckKind}{L.DeckStation}{L.DeckLateral}{L.DeckCharHeight}{L.DeckMaxWidth}{L.DeckScheme}"
             + $"|{L.IslandEnabled}{L.IslandKind}{L.IslandStation}{L.IslandHeight}{L.IslandCharHeight}{L.IslandMaxWidth}{L.IslandScheme}"
             + (st == null ? "" : $"|{st.NumberSlant}{st.MainText}{st.MainShadow}{st.MainShadowOffset}{st.LowVisDarkText}{st.LowVisDarkEdge}{st.LowVisDarkEdgeOffset}{st.LowVisLightText}{st.NameDarkText}"
                 + $"{st.Dull}{st.Chipping}{st.GritShow}{st.LowVisPatchiness}{st.NumberFont}{st.NumberWeight}{st.NumberWidth}{st.NumberGap}{st.NameFont}{st.NameWeight}{st.NameWidth}{st.NameGap}{st.PaintRoughness}");
    }

    public void SetRecord(ShipRecord rec)
    {
        Record = rec;
        if (IsInsideTree()) Repaint();
    }

    public void Repaint()
    {
        foreach (var d in _decals) { RemoveChild(d); d.QueueFree(); }
        _decals.Clear();
        _stamp = Stamp();
        if (Record == null) return;
        var st = NavyMarkingStyle.Load(Record.Navy);
        if (st == null) { GD.PushWarning($"ShipMarkings: no style for navy '{Record.Navy}'"); return; }
        var L = Layout;
        int seed = (int)(Record.Id.Hash() & 0x7fffffff);
        if (L.BowEnabled)
        {
            Place("Bow", st, L.BowKind, L.BowScheme, Face.Port, L.BowStation, L.BowHeight, 0f, L.BowCharHeight, L.BowMaxWidth, seed + 1);
            Place("Bow", st, L.BowKind, L.BowScheme, Face.Starboard, L.BowStation, L.BowHeight, 0f, L.BowCharHeight, L.BowMaxWidth, seed + 2);
        }
        if (L.QuarterEnabled)
        {
            Place("Quarter", st, L.QuarterKind, L.QuarterScheme, Face.Port, L.QuarterStation, L.QuarterHeight, 0f, L.QuarterCharHeight, L.QuarterMaxWidth, seed + 3);
            Place("Quarter", st, L.QuarterKind, L.QuarterScheme, Face.Starboard, L.QuarterStation, L.QuarterHeight, 0f, L.QuarterCharHeight, L.QuarterMaxWidth, seed + 4);
        }
        if (L.TransomEnabled)
            Place("Transom", st, L.TransomKind, L.TransomScheme, Face.Transom, 0f, L.TransomHeight, L.TransomLateral, L.TransomCharHeight, L.TransomMaxWidth, seed + 5);
        if (L.DeckEnabled)
            Place("Deck", st, L.DeckKind, L.DeckScheme, Face.Deck, L.DeckStation, 0f, L.DeckLateral, L.DeckCharHeight, L.DeckMaxWidth, seed + 6);
        if (L.IslandEnabled)
            Place("Island", st, L.IslandKind, L.IslandScheme, Face.Port, L.IslandStation, L.IslandHeight, 0f, L.IslandCharHeight, L.IslandMaxWidth, seed + 7);
    }

    private enum Face { Port, Starboard, Transom, Deck }

    private void Place(string spot, NavyMarkingStyle st, MarkKind kind, MarkScheme scheme, Face face, float station, float height, float lateral,
                       float charH, float maxW, int seed)
    {
        string text = kind == MarkKind.Name ? Record.Name?.ToUpperInvariant() : Record.HullNumber;
        if (string.IsNullOrWhiteSpace(text) || charH <= 0f) return;
        // Model frame: bow is -Z, starboard +X, up +Y.
        Vector3 from, dir, readRight;
        switch (face)
        {
            case Face.Port: from = new Vector3(-60f, height, -station); dir = Vector3.Right; readRight = Vector3.Back; break;
            case Face.Starboard: from = new Vector3(60f, height, -station); dir = Vector3.Left; readRight = Vector3.Forward; break;
            case Face.Transom: from = new Vector3(lateral, height, 200f); dir = Vector3.Forward; readRight = Vector3.Right; break;
            default: from = new Vector3(lateral, 60f, -station); dir = Vector3.Down; readRight = Vector3.Right; break;
        }
        if (!Raycast(from, dir, face == Face.Deck ? 120f : 400f, out Vector3 hit, out Vector3 nrm))
        {
            GD.PushWarning($"ShipMarkings {ClassId}: no hull at {face} station {station} height {height}");
            return;
        }
        int charPx = Mathf.Clamp(Mathf.RoundToInt(charH * Layout.PixelsPerMetre), 96, 288);
        var res = MarkingText.Paint(st, kind, scheme, text, charPx, maxW > 0f ? maxW / charH : 0f, seed);
        if (res == null) return;
        float boxH = charH * res.HeightOverChar;
        float boxW = boxH * res.Aspect;
        // Decal frame: local -Y projects into the hull, +X is the reader's right, +Z the text's down.
        // The frame follows the plating as a painter's stencil lies on it: Y is the hull normal averaged over the
        // mark, X the level line along the plating, Z down the plating. On a flared, tapering bow a straight
        // athwartship projection keeps the strokes in a frame plane, which leans them against the plating
        // (italic one side, back-slanted the other); the plating frame keeps them upright on both sides.
        Vector3 y = AverageNormal(hit, face == Face.Deck ? nrm : -dir, boxW, boxH, readRight);
        Vector3 x = (readRight - y * readRight.Dot(y)).Normalized();
        if (face != Face.Deck) { x = Vector3.Up.Cross(y).Normalized(); if (x.Dot(readRight) < 0f) x = -x; }
        Vector3 z = x.Cross(y).Normalized();
        // The image includes the shadow to the lower right: shift the box so the characters sit on the spot.
        float shift = (boxH - charH) * 0.5f;
        Vector3 centre = hit + x * shift + z * shift;
        // How far the plating sits along the projection across the mark (taper, flare): centre the box on that
        // range and make it deep enough, plus the layout's margin either side.
        float lo = 0f, hi = 0f;
        for (int iu = -2; iu <= 2; iu++)
            for (int iv = -1; iv <= 1; iv++)
            {
                Vector3 p = centre + x * (iu * 0.25f * boxW) + z * (iv * 0.5f * boxH);
                if (Raycast(p + y * 20f, -y, 40f, out Vector3 h, out _))
                {
                    float o = (h - p).Dot(y);
                    lo = Mathf.Min(lo, o); hi = Mathf.Max(hi, o);
                }
            }
        centre += y * ((lo + hi) * 0.5f);
        float depth = (hi - lo) + Layout.ProjectionDepth * 2f;
        var d = new Decal
        {
            Name = $"Mark_{spot}_{face}_{kind}",
            TextureAlbedo = res.Texture,
            Size = new Vector3(boxW, depth, boxH),
            Transform = new Transform3D(new Basis(x, y, z), centre),
            CullMask = 1u << (HullLayer - 1),
            NormalFade = 0.35f,
            UpperFade = 0.3f,
            LowerFade = 0.3f,
            AlbedoMix = 1f,
            DistanceFadeEnabled = true,
            DistanceFadeBegin = Layout.FadeDistance * 0.8f,
            DistanceFadeLength = Layout.FadeDistance * 0.2f,
        };
        AddChild(d);
        _decals.Add(d);
    }

    /// <summary>Normal of the plane the plating makes across the mark (as a stencil laid on it), facing `outward`:
    /// from hull points either side of the hit, across and down the mark's box.</summary>
    private Vector3 AverageNormal(Vector3 hit, Vector3 outward, float w, float h, Vector3 readRight)
    {
        Vector3 y0 = outward.Normalized();
        Vector3 x0 = (readRight - y0 * readRight.Dot(y0)).Normalized();
        Vector3 z0 = x0.Cross(y0).Normalized();
        bool At(float u, float v, out Vector3 p)
        {
            Vector3 f = hit + x0 * u + z0 * v + y0 * 20f;
            bool ok = Raycast(f, -y0, 40f, out p, out _);
            return ok;
        }
        float hu = w * SpanFraction, hv = h * SpanFraction;
        if (At(hu, 0f, out var r) && At(-hu, 0f, out var l) && At(0f, hv, out var dn) && At(0f, -hv, out var up))
        {
            Vector3 n = (r - l).Cross(dn - up).Normalized();
            if (n.Dot(y0) < 0f) n = -n;
            if (n.Dot(y0) > 0.3f) return n;
        }
        return y0;
    }

    /// <summary>Half-span of the plating plane fit, as a fraction of the mark's box (self-test measures the same).</summary>
    public const float SpanFraction = 0.4f;

    // ------------------------------------------------------------ hull surface search
    private void CollectTris()
    {
        _tris = new List<Vector3[]>();
        var inv = Model.GlobalTransform.AffineInverse();
        foreach (var name in Layout.TargetMeshes)
        {
            if (Model.FindChild(name, true, false) is not MeshInstance3D mi || mi.Mesh == null) continue;
            var xf = inv * mi.GlobalTransform;
            for (int s = 0; s < mi.Mesh.GetSurfaceCount(); s++)
            {
                var arr = mi.Mesh.SurfaceGetArrays(s);
                if (arr.Count == 0) continue;
                var v = arr[(int)Mesh.ArrayType.Vertex].AsVector3Array();
                var idx = arr[(int)Mesh.ArrayType.Index].AsInt32Array();
                if (v == null || v.Length == 0) continue;
                if (idx == null || idx.Length == 0) { idx = new int[v.Length]; for (int i = 0; i < idx.Length; i++) idx[i] = i; }
                for (int i = 0; i + 2 < idx.Length; i += 3)
                    _tris.Add(new[] { xf * v[idx[i]], xf * v[idx[i + 1]], xf * v[idx[i + 2]] });
            }
        }
    }

    /// <summary>First hull surface along a ray in model space; normal faces back toward the ray.</summary>
    public bool Raycast(Vector3 from, Vector3 dir, float len, out Vector3 hit, out Vector3 normal)
    {
        if (_tris == null) CollectTris();
        hit = normal = Vector3.Zero;
        float best = len;
        bool found = false;
        foreach (var t in _tris)
        {
            if (Geometry3D.RayIntersectsTriangle(from, dir, t[0], t[1], t[2]).Obj is Vector3 p)
            {
                float dd = (p - from).Length();
                if (dd < best)
                {
                    best = dd; hit = p; found = true;
                    normal = (t[1] - t[0]).Cross(t[2] - t[0]).Normalized();
                    if (normal.Dot(dir) > 0f) normal = -normal;
                }
            }
        }
        return found;
    }
}
