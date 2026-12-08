using Godot;
using NavalWargame.Sensors.Radar;
using NavalWargame.Ships.Hulls;

namespace NavalWargame.Ui.Tactical;

/// <summary>
/// Shared "Maritime Command System" CIC design tokens, typography helpers, StyleBox builders,
/// and procedural NTDS / silhouette / hull-diagram drawing helpers.
/// Modern, utilitarian naval command workstation look: deep ocean surfaces, muted structural steel borders,
/// semantic command cyan / caution amber / alert red reserved for meaning, and tabular monospace telemetry.
/// </summary>
public static partial class TacticalStyle
{
    // ---- Brand Identity
    public const string GameShortTitle = "CWC";
    public const string GameFullTitle = "COMPOSITE WARFARE COMMANDER";
    public const string GameSubtitle = "CONTESTED DOMAIN";

    // ---- Maritime Command System Surfaces & Borders
    public static readonly Color DeepOcean = new(0.043f, 0.078f, 0.114f, 1.00f);       // #0B141D
    public static readonly Color PanelSurface = new(0.078f, 0.133f, 0.180f, 1.00f);    // #14222E
    public static readonly Color StructuralSteel = new(0.188f, 0.271f, 0.322f, 1.00f); // #304552

    public static readonly Color PanelBg = new(0.043f, 0.078f, 0.114f, 0.96f);         // #0B141D @ 96%
    public static readonly Color PanelBgDeep = new(0.031f, 0.059f, 0.088f, 0.97f);     // #080F16 @ 97%
    public static readonly Color PanelHeaderBg = new(0.078f, 0.133f, 0.180f, 0.98f);   // #14222E @ 98%
    public static readonly Color PanelBorder = new(0.188f, 0.271f, 0.322f, 0.92f);     // #304552 muted default
    public static readonly Color SelectedBorder = new(0.396f, 0.773f, 0.839f, 1.00f);  // #65C5D6 active focus
    public static readonly Color Divider = new(0.188f, 0.271f, 0.322f, 0.55f);

    // ---- Typography Colors
    public static readonly Color TextPrimary = new(0.843f, 0.890f, 0.914f, 1.00f);     // #D7E3E9
    public static readonly Color TextMuted = new(0.553f, 0.651f, 0.718f, 1.00f);       // #8DA6B7
    public static readonly Color TextDim = new(0.365f, 0.455f, 0.522f, 0.92f);         // #5D7485

    // ---- Semantic Command Colors (UI Chrome)
    public static readonly Color CommandCyan = new(0.396f, 0.773f, 0.839f, 1.00f);     // #65C5D6 active/selected
    public static readonly Color CautionAmber = new(0.867f, 0.690f, 0.322f, 1.00f);    // #DDB052 warning/debug
    public static readonly Color AlertRed = new(0.839f, 0.412f, 0.439f, 1.00f);        // #D66970 critical/offline
    public static readonly Color StatusReady = new(0.345f, 0.722f, 0.549f, 1.00f);     // #58B88C ready/nominal
    public static readonly Color UiFriendlyBlue = new(0.439f, 0.624f, 0.761f, 1.00f);  // #709FC2 muted blue
    public static readonly Color UiHostileRed = new(0.729f, 0.384f, 0.357f, 1.00f);    // #BA625B muted red

    // ---- NTDS Map Affiliations (higher contrast for legibility over sunlit 3D ocean)
    public static readonly Color Friendly = new(0.365f, 0.784f, 0.878f, 1.00f);        // crisp tactical cyan
    public static readonly Color Hostile = new(0.898f, 0.353f, 0.376f, 1.00f);         // crisp tactical crimson
    public static readonly Color Neutral = new(0.330f, 0.788f, 0.541f, 1.00f);         // crisp tactical emerald
    public static readonly Color Unknown = new(0.910f, 0.706f, 0.298f, 1.00f);         // crisp tactical amber
    public static readonly Color RouteCyan = new(0.373f, 0.831f, 0.769f, 0.94f);       // waypoint/flight path

    // ---- Health / Status
    public static readonly Color HealthGood = StatusReady;
    public static readonly Color HealthWarn = CautionAmber;
    public static readonly Color HealthCrit = AlertRed;
    public static readonly Color HealthDead = new(0.239f, 0.294f, 0.337f, 0.95f);

    public enum ButtonKind
    {
        Neutral,
        Active,
        Ready,
        Caution,
        Alert,
    }

    // ---- Cached UI Fonts (SIL Open Font License, loaded lazily with safe fallback)
    private static bool _fontsInitialized;
    private static Font _fontHeading;
    private static Font _fontHeadingBold;
    private static Font _fontBody;
    private static Font _fontBodyMedium;
    private static Font _fontBodySemiBold;
    private static Font _fontMono;
    private static Font _fontMonoMedium;
    private static Theme _baseTheme;

    private static void EnsureFontsLoaded()
    {
        if (_fontsInitialized) return;
        _fontsInitialized = true;
        _fontHeading = TryLoadFont("res://assets/fonts/ui/BarlowSemiCondensed-SemiBold.ttf");
        _fontHeadingBold = TryLoadFont("res://assets/fonts/ui/BarlowSemiCondensed-Bold.ttf") ?? _fontHeading;
        _fontBody = TryLoadFont("res://assets/fonts/ui/IBMPlexSans-Regular.ttf");
        _fontBodyMedium = TryLoadFont("res://assets/fonts/ui/IBMPlexSans-Medium.ttf") ?? _fontBody;
        _fontBodySemiBold = TryLoadFont("res://assets/fonts/ui/IBMPlexSans-SemiBold.ttf") ?? _fontBodyMedium;
        _fontMono = TryLoadFont("res://assets/fonts/ui/IBMPlexMono-Regular.ttf");
        _fontMonoMedium = TryLoadFont("res://assets/fonts/ui/IBMPlexMono-Medium.ttf") ?? _fontMono;
    }

    private static Font TryLoadFont(string resPath)
    {
        if (!ResourceLoader.Exists(resPath)) return null;
        return ResourceLoader.Load<Font>(resPath);
    }

    public static Font FontHeading { get { EnsureFontsLoaded(); return _fontHeading; } }
    public static Font FontHeadingBold { get { EnsureFontsLoaded(); return _fontHeadingBold; } }
    public static Font FontBody { get { EnsureFontsLoaded(); return _fontBody; } }
    public static Font FontBodyMedium { get { EnsureFontsLoaded(); return _fontBodyMedium; } }
    public static Font FontBodySemiBold { get { EnsureFontsLoaded(); return _fontBodySemiBold; } }
    public static Font FontMono { get { EnsureFontsLoaded(); return _fontMono; } }
    public static Font FontMonoMedium { get { EnsureFontsLoaded(); return _fontMonoMedium; } }

    /// <summary>
    /// Shared Godot Theme applying IBM Plex Sans and Maritime Command System styling to standard controls
    /// (OptionButton, LineEdit, SpinBox, CheckBox, PopupMenu, TooltipPanel, ScrollBar).
    /// Attach to root UI overlays so child controls inherit consistent typography and surfaces.
    /// </summary>
    public static Theme GetBaseTheme()
    {
        if (_baseTheme != null) return _baseTheme;
        EnsureFontsLoaded();

        var t = new Theme();
        if (_fontBody != null) t.DefaultFont = _fontBody;
        t.DefaultFontSize = 12;

        // Input fields (LineEdit, SpinBox)
        var inputNormal = new StyleBoxFlat
        {
            BgColor = new Color(0.055f, 0.098f, 0.137f, 0.96f),
            BorderColor = StructuralSteel,
            BorderWidthLeft = 1, BorderWidthTop = 1, BorderWidthRight = 1, BorderWidthBottom = 1,
            CornerRadiusTopLeft = 3, CornerRadiusTopRight = 3, CornerRadiusBottomLeft = 3, CornerRadiusBottomRight = 3,
            ContentMarginLeft = 8, ContentMarginRight = 8, ContentMarginTop = 4, ContentMarginBottom = 4,
        };
        var inputFocus = (StyleBoxFlat)inputNormal.Duplicate();
        inputFocus.BorderColor = CommandCyan;
        t.SetStylebox("normal", "LineEdit", inputNormal);
        t.SetStylebox("focus", "LineEdit", inputFocus);
        t.SetColor("font_color", "LineEdit", TextPrimary);
        t.SetColor("font_placeholder_color", "LineEdit", TextDim);

        // OptionButton & PopupMenu
        t.SetStylebox("normal", "OptionButton", ButtonBox(StructuralSteel, false));
        t.SetStylebox("hover", "OptionButton", ButtonBox(CommandCyan, false));
        t.SetStylebox("pressed", "OptionButton", ButtonBox(CommandCyan, true));
        t.SetColor("font_color", "OptionButton", TextPrimary);
        t.SetColor("font_hover_color", "OptionButton", Colors.White);

        var popupBg = PanelBox(StructuralSteel, PanelBgDeep, 3, 6);
        t.SetStylebox("panel", "PopupMenu", popupBg);
        var popupHover = new StyleBoxFlat
        {
            BgColor = new Color(CommandCyan.R * 0.24f, CommandCyan.G * 0.24f, CommandCyan.B * 0.24f, 0.95f),
            CornerRadiusTopLeft = 2, CornerRadiusTopRight = 2, CornerRadiusBottomLeft = 2, CornerRadiusBottomRight = 2,
        };
        t.SetStylebox("hover", "PopupMenu", popupHover);
        t.SetColor("font_color", "PopupMenu", TextPrimary);
        t.SetColor("font_hover_color", "PopupMenu", Colors.White);

        // Tooltip
        t.SetStylebox("panel", "TooltipPanel", PanelBox(StructuralSteel, PanelBgDeep, 3, 8));
        t.SetColor("font_color", "TooltipLabel", TextPrimary);

        // CheckBox
        t.SetColor("font_color", "CheckBox", TextPrimary);
        t.SetColor("font_hover_color", "CheckBox", Colors.White);
        t.SetColor("font_pressed_color", "CheckBox", CommandCyan);

        _baseTheme = t;
        return _baseTheme;
    }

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

    public static StyleBoxFlat PanelBox(Color? border = null, Color? bg = null, int radius = 3, int pad = 8) => new()
    {
        BgColor = bg ?? PanelBg,
        BorderColor = border ?? PanelBorder,
        BorderWidthLeft = 1, BorderWidthTop = 1, BorderWidthRight = 1, BorderWidthBottom = 1,
        CornerRadiusTopLeft = radius, CornerRadiusTopRight = radius, CornerRadiusBottomLeft = radius, CornerRadiusBottomRight = radius,
        ContentMarginLeft = pad, ContentMarginRight = pad, ContentMarginTop = pad, ContentMarginBottom = pad,
        ShadowColor = new Color(0f, 0f, 0f, 0.32f),
        ShadowSize = 6,
    };

    /// <summary>Standardized Maritime Command System card container (12 px padding, 3 px radius, muted steel border).</summary>
    public static StyleBoxFlat CardBox(bool selected = false, Color? bg = null) =>
        PanelBox(selected ? SelectedBorder : PanelBorder, bg ?? PanelBg, 3, 12);

    /// <summary>Subtle inset surface box (e.g., metric tile or sub-card inside a panel).</summary>
    public static StyleBoxFlat InsetBox(Color? border = null, int pad = 8) => new()
    {
        BgColor = new Color(0.059f, 0.102f, 0.141f, 0.92f),
        BorderColor = border ?? new Color(StructuralSteel.R, StructuralSteel.G, StructuralSteel.B, 0.70f),
        BorderWidthLeft = 1, BorderWidthTop = 1, BorderWidthRight = 1, BorderWidthBottom = 1,
        CornerRadiusTopLeft = 3, CornerRadiusTopRight = 3, CornerRadiusBottomLeft = 3, CornerRadiusBottomRight = 3,
        ContentMarginLeft = pad, ContentMarginRight = pad, ContentMarginTop = pad, ContentMarginBottom = pad,
    };

    public static StyleBoxFlat ButtonBox(Color accent, bool filled = false) => new()
    {
        BgColor = filled
            ? new Color(accent.R * 0.24f + 0.03f, accent.G * 0.24f + 0.05f, accent.B * 0.24f + 0.07f, 0.96f)
            : new Color(0.078f, 0.133f, 0.180f, 0.92f),
        BorderColor = filled
            ? new Color(accent.R, accent.G, accent.B, 0.95f)
            : new Color(accent.R * 0.72f + 0.06f, accent.G * 0.72f + 0.08f, accent.B * 0.72f + 0.10f, 0.68f),
        BorderWidthLeft = 1, BorderWidthTop = 1, BorderWidthRight = 1, BorderWidthBottom = 1,
        CornerRadiusTopLeft = 3, CornerRadiusTopRight = 3, CornerRadiusBottomLeft = 3, CornerRadiusBottomRight = 3,
        ContentMarginLeft = 10, ContentMarginRight = 10, ContentMarginTop = 5, ContentMarginBottom = 5,
    };

    public static Button MakeButton(string text, Color accent, bool primary = false)
    {
        var b = new Button { Text = text, FocusMode = Control.FocusModeEnum.None };
        if (FontBodyMedium != null) b.AddThemeFontOverride("font", FontBodyMedium);
        b.AddThemeFontSizeOverride("font_size", 12);
        Color idleText = primary
            ? TextPrimary
            : accent == StructuralSteel || accent == TextMuted
                ? TextPrimary
                : new Color(accent.R * 0.65f + 0.35f, accent.G * 0.65f + 0.35f, accent.B * 0.65f + 0.35f, 1f);
        b.AddThemeColorOverride("font_color", idleText);
        b.AddThemeColorOverride("font_hover_color", Colors.White);
        b.AddThemeColorOverride("font_pressed_color", Colors.White);
        b.AddThemeColorOverride("font_disabled_color", TextDim);
        b.AddThemeStyleboxOverride("normal", ButtonBox(accent, primary));
        b.AddThemeStyleboxOverride("hover", ButtonBox(accent == StructuralSteel ? CommandCyan : accent, true));
        b.AddThemeStyleboxOverride("pressed", ButtonBox(CommandCyan, true));
        b.AddThemeStyleboxOverride("disabled", ButtonBox(TextDim, false));
        b.Pressed += () => UiSfx.PlayClick(b);
        return b;
    }

    /// <summary>Creates a standardized Maritime Command System button using neutral or semantic roles.</summary>
    public static Button MakeSemanticButton(string text, ButtonKind kind = ButtonKind.Neutral)
    {
        return kind switch
        {
            ButtonKind.Active => MakeButton(text, CommandCyan, primary: true),
            ButtonKind.Ready => MakeButton(text, StatusReady, primary: true),
            ButtonKind.Caution => MakeButton(text, CautionAmber, primary: true),
            ButtonKind.Alert => MakeButton(text, AlertRed, primary: true),
            _ => MakeButton(text, StructuralSteel, primary: false),
        };
    }

    public static Button MakeNeutralButton(string text, bool active = false) =>
        MakeSemanticButton(text, active ? ButtonKind.Active : ButtonKind.Neutral);

    public static Label MakeLabel(string text, int size = 12, Color? color = null)
    {
        var l = new Label { Text = text };
        if (FontBody != null) l.AddThemeFontOverride("font", FontBody);
        l.AddThemeFontSizeOverride("font_size", size);
        l.AddThemeColorOverride("font_color", color ?? TextPrimary);
        return l;
    }

    /// <summary>Industrial semi-condensed heading (Barlow Semi Condensed).</summary>
    public static Label MakeHeading(string text, int size = 18, Color? color = null, bool bold = false)
    {
        var l = new Label { Text = text };
        Font f = bold ? FontHeadingBold : FontHeading;
        if (f != null) l.AddThemeFontOverride("font", f);
        l.AddThemeFontSizeOverride("font_size", size);
        l.AddThemeColorOverride("font_color", color ?? TextPrimary);
        return l;
    }

    /// <summary>Muted uppercase section label (e.g. "COMMAND DESIGNATION", "TRACK SOLUTION").</summary>
    public static Label MakeSectionHeader(string text, Color? color = null)
    {
        var l = new Label { Text = text.ToUpperInvariant() };
        if (FontHeading != null) l.AddThemeFontOverride("font", FontHeading);
        l.AddThemeFontSizeOverride("font_size", 11);
        l.AddThemeColorOverride("font_color", color ?? TextMuted);
        return l;
    }

    /// <summary>Tabular monospaced numeric readout (IBM Plex Mono) for bearings, speeds, ranges, coordinates, clocks.</summary>
    public static Label MakeMonoLabel(string text, int size = 12, Color? color = null, bool medium = false)
    {
        var l = new Label { Text = text };
        Font f = medium ? FontMonoMedium : FontMono;
        if (f != null) l.AddThemeFontOverride("font", f);
        l.AddThemeFontSizeOverride("font_size", size);
        l.AddThemeColorOverride("font_color", color ?? TextPrimary);
        return l;
    }

    /// <summary>Small colored status dot paired with descriptive text (e.g. ONLINE, DEGRADED, OFFLINE).</summary>
    public static HBoxContainer MakeStatusIndicator(string text, Color dotColor, int size = 11, bool mono = false)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 6);
        var dot = new StatusDotControl { DotColor = dotColor, CustomMinimumSize = new Vector2(8, 12) };
        row.AddChild(dot);
        var lbl = mono ? MakeMonoLabel(text, size, dotColor, medium: true) : MakeLabel(text, size, dotColor);
        row.AddChild(lbl);
        return row;
    }

    private sealed partial class StatusDotControl : Control
    {
        public Color DotColor = StatusReady;
        public override void _Draw()
        {
            Vector2 c = GetRect().Size * 0.5f;
            DrawCircle(c, 3.2f, DotColor);
        }
    }

    /// <summary>Standardized panel header bar (#14222E surface, muted eyebrow + Barlow Semi Condensed title).</summary>
    public static PanelContainer MakePanelHeaderBar(string eyebrow, string title, Control rightContent = null)
    {
        var bar = new PanelContainer();
        bar.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = PanelHeaderBg,
            BorderColor = Divider,
            BorderWidthBottom = 1,
            ContentMarginLeft = 12, ContentMarginRight = 12, ContentMarginTop = 8, ContentMarginBottom = 8,
        });

        var hbox = new HBoxContainer();
        hbox.AddThemeConstantOverride("separation", 10);
        bar.AddChild(hbox);

        var titleCol = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        titleCol.AddThemeConstantOverride("separation", 1);
        if (!string.IsNullOrEmpty(eyebrow))
            titleCol.AddChild(MakeSectionHeader(eyebrow, CommandCyan));
        titleCol.AddChild(MakeHeading(title, 18, TextPrimary, bold: true));
        hbox.AddChild(titleCol);

        if (rightContent != null)
            hbox.AddChild(rightContent);

        return bar;
    }

    public static HBoxContainer MakeKvRow(string key, out Label valueLabel, Color? valueColor = null)
    {
        var row = new HBoxContainer();
        var k = MakeLabel(key, 11, TextMuted);
        k.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        valueLabel = MakeMonoLabel("—", 12, valueColor ?? TextPrimary);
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
        // Subtle dark radar-grid backdrop (thin wireframe aesthetic = estimated contact)
        canvas.DrawRect(rect, PanelBgDeep, true);
        Color grid = new(StructuralSteel.R, StructuralSteel.G, StructuralSteel.B, 0.24f);
        for (float x = rect.Position.X + 20f; x < rect.End.X; x += 24f)
            canvas.DrawLine(new Vector2(x, rect.Position.Y), new Vector2(x, rect.End.Y), grid, 1f);
        for (float y = rect.Position.Y + 16f; y < rect.End.Y; y += 16f)
            canvas.DrawLine(new Vector2(rect.Position.X, y), new Vector2(rect.End.X, y), grid, 1f);
        canvas.DrawRect(rect, new Color(StructuralSteel.R, StructuralSteel.G, StructuralSteel.B, 0.70f), false, 1f);

        Vector2 c = rect.GetCenter();
        float w = rect.Size.X * 0.68f;
        float h = rect.Size.Y * 0.54f;
        Color fill = new(accent.R, accent.G, accent.B, 0.06f);
        Color glow = new(accent.R, accent.G, accent.B, 0.22f);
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
