using Godot;
using NavalWargame.Sensors.Radar;
using NavalWargame.Ships.Hulls;

namespace NavalWargame.Ui.Tactical;

/// <summary>
/// Shared CIC tactical palette, StyleBox builders, and procedural NTDS / silhouette / hull-diagram drawing helpers.
/// Modernized NTDS look: dark translucent slate-navy glass, crisp high-contrast neon-tactical vectors, subtle glow rings.
/// </summary>
public static class TacticalStyle
{
    // ---- CIC Palette
    public static readonly Color PanelBg = new(0.045f, 0.068f, 0.095f, 0.90f);
    public static readonly Color PanelBgDeep = new(0.025f, 0.042f, 0.062f, 0.95f);
    public static readonly Color PanelHeaderBg = new(0.075f, 0.115f, 0.160f, 0.95f);
    public static readonly Color PanelBorder = new(0.20f, 0.56f, 0.72f, 0.65f);
    public static readonly Color Divider = new(0.22f, 0.44f, 0.56f, 0.35f);

    public static readonly Color TextPrimary = new(0.90f, 0.96f, 1.00f, 1.00f);
    public static readonly Color TextMuted = new(0.56f, 0.70f, 0.80f, 0.92f);
    public static readonly Color TextDim = new(0.40f, 0.52f, 0.62f, 0.85f);

    // ---- NTDS Affiliations (upgraded high-contrast tactical glow colors)
    public static readonly Color Friendly = new(0.22f, 0.90f, 1.00f, 1.00f);   // electric cyan
    public static readonly Color Hostile = new(1.00f, 0.24f, 0.31f, 1.00f);    // tactical crimson
    public static readonly Color Neutral = new(0.26f, 0.92f, 0.56f, 1.00f);    // emerald
    public static readonly Color Unknown = new(1.00f, 0.74f, 0.20f, 1.00f);    // amber-gold
    public static readonly Color RouteCyan = new(0.35f, 0.95f, 0.82f, 0.92f);  // waypoint/flight path

    // ---- Health / Status
    public static readonly Color HealthGood = new(0.22f, 0.86f, 0.52f, 1.00f);
    public static readonly Color HealthWarn = new(1.00f, 0.72f, 0.18f, 1.00f);
    public static readonly Color HealthCrit = new(1.00f, 0.24f, 0.28f, 1.00f);
    public static readonly Color HealthDead = new(0.24f, 0.24f, 0.28f, 0.95f);

    public static Color ColorFor(TrackDisposition d) => d switch
    {
        TrackDisposition.Friendly => Friendly,
        TrackDisposition.Hostile => Hostile,
        TrackDisposition.Neutral => Neutral,
        _ => Unknown,
    };

    public static Color HealthColor(float ratio, bool destroyed = false)
    {
        if (destroyed || ratio <= 0.01f) return HealthDead;
        if (ratio >= 0.65f) return HealthGood;
        if (ratio >= 0.30f) return HealthWarn;
        return HealthCrit;
    }

    public static StyleBoxFlat PanelBox(Color? border = null, Color? bg = null, int radius = 4, int pad = 8) => new()
    {
        BgColor = bg ?? PanelBg,
        BorderColor = border ?? PanelBorder,
        BorderWidthLeft = 1, BorderWidthTop = 1, BorderWidthRight = 1, BorderWidthBottom = 1,
        CornerRadiusTopLeft = radius, CornerRadiusTopRight = radius, CornerRadiusBottomLeft = radius, CornerRadiusBottomRight = radius,
        ContentMarginLeft = pad, ContentMarginRight = pad, ContentMarginTop = pad, ContentMarginBottom = pad,
    };

    public static StyleBoxFlat ButtonBox(Color accent, bool filled = false) => new()
    {
        BgColor = filled ? new Color(accent.R * 0.28f, accent.G * 0.28f, accent.B * 0.28f, 0.95f) : new Color(0.07f, 0.11f, 0.15f, 0.92f),
        BorderColor = new Color(accent.R, accent.G, accent.B, filled ? 0.95f : 0.55f),
        BorderWidthLeft = 1, BorderWidthTop = 1, BorderWidthRight = 1, BorderWidthBottom = 1,
        CornerRadiusTopLeft = 3, CornerRadiusTopRight = 3, CornerRadiusBottomLeft = 3, CornerRadiusBottomRight = 3,
        ContentMarginLeft = 8, ContentMarginRight = 8, ContentMarginTop = 5, ContentMarginBottom = 5,
    };

    public static Button MakeButton(string text, Color accent, bool primary = false)
    {
        var b = new Button { Text = text, FocusMode = Control.FocusModeEnum.None };
        b.AddThemeFontSizeOverride("font_size", 12);
        b.AddThemeColorOverride("font_color", primary ? TextPrimary : new Color(accent.R * 0.85f + 0.15f, accent.G * 0.85f + 0.15f, accent.B * 0.85f + 0.15f, 1f));
        b.AddThemeColorOverride("font_hover_color", Colors.White);
        b.AddThemeColorOverride("font_disabled_color", TextDim);
        b.AddThemeStyleboxOverride("normal", ButtonBox(accent, primary));
        b.AddThemeStyleboxOverride("hover", ButtonBox(accent, true));
        b.AddThemeStyleboxOverride("pressed", ButtonBox(Colors.White, true));
        b.AddThemeStyleboxOverride("disabled", ButtonBox(TextDim, false));
        b.Pressed += () => UiSfx.PlayClick(b);
        return b;
    }

    public static Label MakeLabel(string text, int size = 12, Color? color = null)
    {
        var l = new Label { Text = text };
        l.AddThemeFontSizeOverride("font_size", size);
        l.AddThemeColorOverride("font_color", color ?? TextPrimary);
        return l;
    }

    public static HBoxContainer MakeKvRow(string key, out Label valueLabel, Color? valueColor = null)
    {
        var row = new HBoxContainer();
        var k = MakeLabel(key, 11, TextMuted);
        k.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        valueLabel = MakeLabel("—", 12, valueColor ?? TextPrimary);
        valueLabel.HorizontalAlignment = HorizontalAlignment.Right;
        row.AddChild(k);
        row.AddChild(valueLabel);
        return row;
    }

    public static ColorRect MakeDivider() => new()
    {
        Color = Divider,
        CustomMinimumSize = new Vector2(0, 1),
        MouseFilter = Control.MouseFilterEnum.Ignore,
    };

    /// <summary>Makes a tactical panel draggable by its header handle, clamping it within the viewport.</summary>
    public static void MakeDraggable(Control window, Control dragHandle, System.Action<Vector2> onMoved = null)
    {
        if (window == null || dragHandle == null) return;
        dragHandle.MouseFilter = Control.MouseFilterEnum.Stop;
        dragHandle.MouseDefaultCursorShape = Control.CursorShape.Move;
        bool dragging = false;
        Vector2 grabOffset = Vector2.Zero;

        dragHandle.GuiInput += ev =>
        {
            if (ev is InputEventMouseButton mb && mb.ButtonIndex == MouseButton.Left)
            {
                if (mb.Pressed)
                {
                    // Switch from anchor-based preset to explicit TopLeft position while preserving exact visual rect
                    Vector2 curPos = window.Position;
                    Vector2 curSize = window.Size;
                    window.AnchorLeft = 0f;
                    window.AnchorTop = 0f;
                    window.AnchorRight = 0f;
                    window.AnchorBottom = 0f;
                    window.Position = curPos;
                    window.Size = curSize;
                    grabOffset = window.Position - dragHandle.GetViewport().GetMousePosition();
                    dragging = true;
                    window.MoveToFront();
                    dragHandle.AcceptEvent();
                }
                else if (dragging)
                {
                    dragging = false;
                    dragHandle.AcceptEvent();
                }
            }
            else if (ev is InputEventMouseMotion && dragging)
            {
                Vector2 vp = dragHandle.GetViewport().GetVisibleRect().Size;
                Vector2 next = dragHandle.GetViewport().GetMousePosition() + grabOffset;
                float maxX = Mathf.Max(vp.X - Mathf.Min(window.Size.X, vp.X - 16f) - 8f, 8f);
                float maxY = Mathf.Max(vp.Y - 44f, 8f);
                next.X = Mathf.Clamp(next.X, 8f, maxX);
                next.Y = Mathf.Clamp(next.Y, 8f, maxY);
                window.Position = next;
                onMoved?.Invoke(next);
                dragHandle.AcceptEvent();
            }
        };
    }

    /// <summary>Draws a stylized side-profile contact silhouette inside <paramref name="rect"/> for the Contact Card.</summary>
    public static void DrawContactSilhouette(CanvasItem canvas, Rect2 rect, TrackCategory cat, TrackSize size, Color accent)
    {
        // Subtle dark radar-grid backdrop
        canvas.DrawRect(rect, PanelBgDeep, true);
        Color grid = new(accent.R, accent.G, accent.B, 0.10f);
        for (float x = rect.Position.X + 20f; x < rect.End.X; x += 24f)
            canvas.DrawLine(new Vector2(x, rect.Position.Y), new Vector2(x, rect.End.Y), grid, 1f);
        for (float y = rect.Position.Y + 16f; y < rect.End.Y; y += 16f)
            canvas.DrawLine(new Vector2(rect.Position.X, y), new Vector2(rect.End.X, y), grid, 1f);
        canvas.DrawRect(rect, new Color(accent.R, accent.G, accent.B, 0.45f), false, 1f);

        Vector2 c = rect.GetCenter();
        float w = rect.Size.X * 0.68f;
        float h = rect.Size.Y * 0.54f;
        Color fill = new(accent.R, accent.G, accent.B, 0.22f);
        Color glow = new(accent.R, accent.G, accent.B, 0.45f);
        Color line = accent;

        if (cat == TrackCategory.Air)
        {
            // Sleek missile / fast-air profile
            float s = size == TrackSize.Large ? 1.0f : size == TrackSize.Small ? 0.65f : 0.85f;
            Vector2[] pts =
            {
                c + new Vector2(w * 0.45f * s, 0f),
                c + new Vector2(w * 0.12f * s, -h * 0.18f * s),
                c + new Vector2(-w * 0.05f * s, -h * 0.55f * s),
                c + new Vector2(-w * 0.18f * s, -h * 0.16f * s),
                c + new Vector2(-w * 0.42f * s, -h * 0.32f * s),
                c + new Vector2(-w * 0.46f * s, 0f),
                c + new Vector2(-w * 0.42f * s, h * 0.26f * s),
                c + new Vector2(-w * 0.16f * s, h * 0.14f * s),
                c + new Vector2(w * 0.12f * s, h * 0.16f * s),
            };
            canvas.DrawColoredPolygon(pts, fill);
            canvas.DrawPolyline(AppendFirst(pts), glow, 3.5f, true);
            canvas.DrawPolyline(AppendFirst(pts), line, 1.5f, true);
        }
        else if (cat == TrackCategory.Surface)
        {
            // Waterline
            float wy = c.Y + h * 0.36f;
            canvas.DrawLine(new Vector2(rect.Position.X + 12f, wy), new Vector2(rect.End.X - 12f, wy), new Color(accent.R, accent.G, accent.B, 0.30f), 1f);

            float sx = size == TrackSize.Large ? 1.05f : size == TrackSize.Small ? 0.52f : 0.82f;
            float sy = size == TrackSize.Large ? 1.05f : size == TrackSize.Small ? 0.62f : 0.88f;
            Vector2[] hull = size == TrackSize.Small
                ? new[]
                {
                    new Vector2(c.X - w * 0.42f * sx, wy),
                    new Vector2(c.X + w * 0.48f * sx, wy),
                    new Vector2(c.X + w * 0.38f * sx, wy - h * 0.24f * sy),
                    new Vector2(c.X + w * 0.08f * sx, wy - h * 0.28f * sy),
                    new Vector2(c.X - w * 0.05f * sx, wy - h * 0.55f * sy),
                    new Vector2(c.X - w * 0.26f * sx, wy - h * 0.52f * sy),
                    new Vector2(c.X - w * 0.32f * sx, wy - h * 0.24f * sy),
                    new Vector2(c.X - w * 0.44f * sx, wy - h * 0.22f * sy),
                }
                : new[]
                {
                    new Vector2(c.X - w * 0.46f * sx, wy),
                    new Vector2(c.X + w * 0.48f * sx, wy),
                    new Vector2(c.X + w * 0.38f * sx, wy - h * 0.28f * sy),
                    new Vector2(c.X + w * 0.18f * sx, wy - h * 0.28f * sy),
                    new Vector2(c.X + w * 0.10f * sx, wy - h * 0.60f * sy),
                    new Vector2(c.X - w * 0.04f * sx, wy - h * 0.60f * sy),
                    new Vector2(c.X - w * 0.08f * sx, wy - h * 0.92f * sy), // mast
                    new Vector2(c.X - w * 0.13f * sx, wy - h * 0.56f * sy),
                    new Vector2(c.X - w * 0.28f * sx, wy - h * 0.52f * sy),
                    new Vector2(c.X - w * 0.33f * sx, wy - h * 0.30f * sy),
                    new Vector2(c.X - w * 0.47f * sx, wy - h * 0.26f * sy),
                };
            canvas.DrawColoredPolygon(hull, fill);
            canvas.DrawPolyline(AppendFirst(hull), glow, 3.2f, true);
            canvas.DrawPolyline(AppendFirst(hull), line, 1.5f, true);
        }
        else
        {
            // Unclassified radar return: stylized pulsing reticle rings
            canvas.DrawArc(c, h * 0.48f, 0f, Mathf.Tau, 32, glow, 3f, true);
            canvas.DrawArc(c, h * 0.48f, 0f, Mathf.Tau, 32, line, 1.4f, true);
            canvas.DrawArc(c, h * 0.24f, 0f, Mathf.Tau, 24, new Color(accent.R, accent.G, accent.B, 0.55f), 1.2f, true);
            canvas.DrawLine(c + new Vector2(-h * 0.65f, 0), c + new Vector2(-h * 0.32f, 0), line, 1.5f);
            canvas.DrawLine(c + new Vector2(h * 0.32f, 0), c + new Vector2(h * 0.65f, 0), line, 1.5f);
            canvas.DrawLine(c + new Vector2(0, -h * 0.65f), c + new Vector2(0, -h * 0.32f), line, 1.5f);
            canvas.DrawLine(c + new Vector2(0, h * 0.32f), c + new Vector2(0, h * 0.65f), line, 1.5f);
        }
    }

    /// <summary>Draws a top-down warship hull health diagram partitioned by <see cref="HullState.Sections"/>.</summary>
    public static void DrawHullDiagram(CanvasItem canvas, Rect2 rect, HullState state)
    {
        canvas.DrawRect(rect, PanelBgDeep, true);
        canvas.DrawRect(rect, new Color(Friendly.R, Friendly.G, Friendly.B, 0.35f), false, 1f);

        float padX = 18f;
        float x0 = rect.Position.X + padX;
        float x1 = rect.End.X - padX;
        float len = Mathf.Max(x1 - x0, 20f);
        float cy = rect.GetCenter().Y;
        float halfBeam = rect.Size.Y * 0.32f;

        // Hull half-width profile along normalized bow(0)..stern(1)
        float WidthAt(float t)
        {
            if (t < 0.22f) return halfBeam * Mathf.Pow(t / 0.22f, 0.68f); // pointed bow
            if (t > 0.88f) return halfBeam * Mathf.Lerp(1f, 0.68f, (t - 0.88f) / 0.12f); // transom taper
            return halfBeam;
        }

        // Draw bow at RIGHT (+X), stern at LEFT (-X) so ship reads left-to-right forward
        float XOf(float along) => Mathf.Lerp(x1, x0, Mathf.Clamp(along, 0f, 1f));

        if (state != null && state.Sections.Count > 0)
        {
            foreach (var sec in state.Sections)
            {
                float ratio = sec.MaxHp > 0f ? sec.Hp / sec.MaxHp : 0f;
                Color c = HealthColor(ratio, sec.Destroyed);
                Color fill = new(c.R, c.G, c.B, sec.Destroyed ? 0.35f : 0.42f);
                const int steps = 8;
                var poly = new Vector2[(steps + 1) * 2];
                for (int i = 0; i <= steps; i++)
                {
                    float a = Mathf.Lerp(sec.S.From, sec.S.To, (float)i / steps);
                    float x = XOf(a);
                    float w = WidthAt(a);
                    poly[i] = new Vector2(x, cy - w);
                    poly[poly.Length - 1 - i] = new Vector2(x, cy + w);
                }
                canvas.DrawColoredPolygon(poly, fill);
                canvas.DrawPolyline(AppendFirst(poly), c, 1.4f, true);

                // Fire / flooding indicators inside section center
                float midA = (sec.S.From + sec.S.To) * 0.5f;
                Vector2 mid = new(XOf(midA), cy);
                if (sec.Fire > 0.05f)
                    canvas.DrawCircle(mid + new Vector2(0, -5f), 4.5f, new Color(1f, 0.45f, 0.10f, 0.95f));
                if (sec.Water > 1f || sec.Breach > 0.01f)
                    canvas.DrawCircle(mid + new Vector2(0, 6f), 4f, new Color(0.20f, 0.65f, 1f, 0.95f));
            }
        }
        else
        {
            // Generic intact hull outline when a ship has no HullState
            const int steps = 20;
            var poly = new Vector2[(steps + 1) * 2];
            for (int i = 0; i <= steps; i++)
            {
                float a = (float)i / steps;
                float x = XOf(a);
                float w = WidthAt(a);
                poly[i] = new Vector2(x, cy - w);
                poly[poly.Length - 1 - i] = new Vector2(x, cy + w);
            }
            canvas.DrawColoredPolygon(poly, new Color(HealthGood.R, HealthGood.G, HealthGood.B, 0.28f));
            canvas.DrawPolyline(AppendFirst(poly), HealthGood, 1.5f, true);
        }

        // Subtle centerline & bow indicator
        canvas.DrawLine(new Vector2(x0, cy), new Vector2(x1, cy), new Color(Friendly.R, Friendly.G, Friendly.B, 0.20f), 1f);
        canvas.DrawLine(new Vector2(x1 + 3f, cy), new Vector2(x1 + 10f, cy), Friendly, 1.5f);
    }

    private static Vector2[] AppendFirst(Vector2[] pts)
    {
        var r = new Vector2[pts.Length + 1];
        System.Array.Copy(pts, r, pts.Length);
        r[pts.Length] = pts[0];
        return r;
    }
}
