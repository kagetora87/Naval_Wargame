using Godot;
using S = NavalWargame.Ui.Tactical.TacticalStyle;

namespace NavalWargame.Ui.Tactical;

/// <summary>
/// Procedural vector branding and command-level iconography for CWC: Composite Warfare Commander.
/// Drawn with antialiased CanvasItem vectors so emblems and wordmarks remain razor-sharp at any DPI.
/// </summary>
public static partial class CwcBrandAssets
{
    public enum CommandLevel
    {
        /// <summary>Tactical Action Officer — individual platform / unit command.</summary>
        Tao,
        /// <summary>Composite Warfare Commander — task group / force command.</summary>
        Cwc,
        /// <summary>Joint Force Maritime Component Commander / MOC — theater command.</summary>
        Jfmcc,
    }

    /// <summary>Draws the 4-node Composite Warfare Commander emblem (AMDC, SCC, IWC, STWC around central CWC).</summary>
    public static void DrawCwcEmblem(CanvasItem canvas, Vector2 center, float radius, Color? accent = null, Color? lineColor = null)
    {
        Color cy = accent ?? S.CommandCyan;
        Color steel = lineColor ?? S.TextMuted;
        Color ringOuter = new(steel.R, steel.G, steel.B, 0.72f);
        Color ringInner = new(steel.R, steel.G, steel.B, 0.32f);
        Color spoke = new(steel.R, steel.G, steel.B, 0.65f);

        float outerR = radius * 0.80f;
        float innerR = radius * 0.52f;
        float nodeR = Mathf.Max(2.2f, radius * 0.13f);
        float coreR = radius * 0.25f;
        float stroke = Mathf.Max(1.2f, radius * 0.048f);

        // Outer structural ring
        canvas.DrawArc(center, outerR, 0f, Mathf.Tau, 48, ringOuter, stroke, true);

        // Inner segmented dashed ring (8 subtle arcs)
        for (int i = 0; i < 8; i++)
        {
            float a0 = i * (Mathf.Tau / 8f) + 0.12f;
            float a1 = (i + 1) * (Mathf.Tau / 8f) - 0.12f;
            canvas.DrawArc(center, innerR, a0, a1, 8, ringInner, Mathf.Max(1f, stroke * 0.75f), true);
        }

        // Four subordinate warfare commander cardinal nodes (N=AMDC, E=SCC, S=IWC, W=STWC)
        Vector2[] dirs =
        {
            new(0f, -1f),
            new(1f, 0f),
            new(0f, 1f),
            new(-1f, 0f),
        };

        foreach (Vector2 d in dirs)
        {
            Vector2 nodePos = center + d * outerR;
            Vector2 coreEdge = center + d * coreR;
            canvas.DrawLine(coreEdge, nodePos - d * nodeR, spoke, stroke, true);
            canvas.DrawCircle(nodePos, nodeR, S.DeepOcean);
            canvas.DrawArc(nodePos, nodeR, 0f, Mathf.Tau, 20, steel, stroke, true);
        }

        // Central CWC command diamond
        Vector2[] diamond =
        {
            center + new Vector2(0f, -coreR),
            center + new Vector2(coreR, 0f),
            center + new Vector2(0f, coreR),
            center + new Vector2(-coreR, 0f),
        };
        canvas.DrawColoredPolygon(diamond, new Color(cy.R, cy.G, cy.B, 0.88f));
        Vector2[] diamondClosed = { diamond[0], diamond[1], diamond[2], diamond[3], diamond[0] };
        canvas.DrawPolyline(diamondClosed, cy, Mathf.Max(1f, stroke * 0.85f), true);
    }

    /// <summary>Draws the bespoke geometric angular CWC wordmark (Concept C) inside <paramref name="rect"/>.</summary>
    public static void DrawCwcWordmark(CanvasItem canvas, Rect2 rect, Color? color = null)
    {
        Color col = color ?? S.TextPrimary;
        float h = rect.Size.Y;
        float stroke = Mathf.Clamp(h * 0.155f, 2f, 8f);
        float half = stroke * 0.5f;

        // Maintain crisp geometric proportions (approx 3.7 : 1 total aspect)
        float letterW = Mathf.Min(h * 0.96f, rect.Size.X * 0.27f);
        float wWidth = letterW * 1.24f;
        float gap = Mathf.Min(h * 0.24f, rect.Size.X * 0.055f);
        float totalW = letterW + gap + wWidth + gap + letterW;
        float x0 = rect.Position.X + Mathf.Max(0f, (rect.Size.X - totalW) * 0.5f);
        float y0 = rect.Position.Y + half;
        float y1 = rect.End.Y - half;

        // First 'C' (angular open-right bracket)
        DrawAngularC(canvas, x0, y0, y1, letterW, stroke, col);

        // Center 'W' (angular geometric W)
        float wx0 = x0 + letterW + gap;
        float wx1 = wx0 + wWidth;
        float wMidX = (wx0 + wx1) * 0.5f;
        float wLeftBot = wx0 + wWidth * 0.24f;
        float wRightBot = wx1 - wWidth * 0.24f;
        float wPeakY = Mathf.Lerp(y0, y1, 0.36f);
        Vector2[] wPts =
        {
            new(wx0, y0),
            new(wLeftBot, y1),
            new(wMidX, wPeakY),
            new(wRightBot, y1),
            new(wx1, y0),
        };
        canvas.DrawPolyline(wPts, col, stroke, true);

        // Second 'C'
        float cx2 = wx1 + gap;
        DrawAngularC(canvas, cx2, y0, y1, letterW, stroke, col);
    }

    private static void DrawAngularC(CanvasItem canvas, float x0, float y0, float y1, float w, float stroke, Color col)
    {
        Vector2[] pts =
        {
            new(x0 + w, y0),
            new(x0, y0),
            new(x0, y1),
            new(x0 + w, y1),
        };
        canvas.DrawPolyline(pts, col, stroke, true);
    }

    /// <summary>Draws the recurring command-level symbol for TAO, CWC, or JFMCC/MOC.</summary>
    public static void DrawCommandLevelIcon(CanvasItem canvas, Vector2 center, float radius, CommandLevel level, Color? accent = null)
    {
        Color cy = accent ?? S.CommandCyan;
        Color steel = S.TextMuted;
        float stroke = Mathf.Max(1.1f, radius * 0.055f);

        switch (level)
        {
            case CommandLevel.Tao:
            {
                // Framing box + vertical warship silhouette (Unit Command)
                float box = radius * 0.82f;
                Rect2 frame = new(center - new Vector2(box, box), new Vector2(box * 2f, box * 2f));
                canvas.DrawRect(frame, new Color(steel.R, steel.G, steel.B, 0.45f), false, stroke);

                float hw = radius * 0.30f;
                float hh = radius * 0.60f;
                Vector2[] hull =
                {
                    center + new Vector2(0f, -hh),             // bow
                    center + new Vector2(hw, -hh * 0.22f),
                    center + new Vector2(hw * 0.86f, hh),      // stbd stern
                    center + new Vector2(-hw * 0.86f, hh),     // port stern
                    center + new Vector2(-hw, -hh * 0.22f),
                };
                canvas.DrawColoredPolygon(hull, new Color(cy.R, cy.G, cy.B, 0.20f));
                Vector2[] hullClosed = { hull[0], hull[1], hull[2], hull[3], hull[4], hull[0] };
                canvas.DrawPolyline(hullClosed, cy, stroke, true);
                canvas.DrawLine(center + new Vector2(0f, -hh * 0.45f), center + new Vector2(0f, hh * 0.65f), new Color(steel.R, steel.G, steel.B, 0.55f), 1f, true);
                break;
            }

            case CommandLevel.Cwc:
                DrawCwcEmblem(canvas, center, radius, cy, steel);
                break;

            case CommandLevel.Jfmcc:
            {
                // Operational theater globe with meridians and task-group nodes
                float r = radius * 0.82f;
                canvas.DrawArc(center, r, 0f, Mathf.Tau, 40, new Color(steel.R, steel.G, steel.B, 0.78f), stroke, true);

                // Equator and latitude lines
                canvas.DrawLine(center + new Vector2(-r, 0f), center + new Vector2(r, 0f), new Color(steel.R, steel.G, steel.B, 0.45f), 1f, true);
                float latY = r * 0.48f;
                float latX = Mathf.Sqrt(Mathf.Max(0f, r * r - latY * latY));
                canvas.DrawLine(center + new Vector2(-latX, -latY), center + new Vector2(latX, -latY), new Color(steel.R, steel.G, steel.B, 0.35f), 1f, true);
                canvas.DrawLine(center + new Vector2(-latX, latY), center + new Vector2(latX, latY), new Color(steel.R, steel.G, steel.B, 0.35f), 1f, true);

                // Elliptical longitude arc (drawn as polyline)
                var meridianL = new Vector2[17];
                var meridianR = new Vector2[17];
                for (int i = 0; i <= 16; i++)
                {
                    float a = Mathf.Lerp(-Mathf.Pi * 0.5f, Mathf.Pi * 0.5f, i / 16f);
                    float y = Mathf.Sin(a) * r;
                    float x = Mathf.Cos(a) * r * 0.46f;
                    meridianL[i] = center + new Vector2(-x, y);
                    meridianR[i] = center + new Vector2(x, y);
                }
                canvas.DrawPolyline(meridianL, new Color(steel.R, steel.G, steel.B, 0.40f), 1f, true);
                canvas.DrawPolyline(meridianR, new Color(steel.R, steel.G, steel.B, 0.40f), 1f, true);

                // Interconnected theater command nodes
                Vector2 n1 = center + new Vector2(-r * 0.42f, -r * 0.26f);
                Vector2 n2 = center + new Vector2(r * 0.40f, -r * 0.14f);
                Vector2 n3 = center + new Vector2(r * 0.06f, r * 0.42f);
                canvas.DrawLine(n1, n2, cy, stroke, true);
                canvas.DrawLine(n2, n3, cy, stroke, true);
                canvas.DrawLine(n3, n1, new Color(cy.R, cy.G, cy.B, 0.55f), 1f, true);
                float nr = Mathf.Max(2f, radius * 0.10f);
                canvas.DrawCircle(n1, nr, cy);
                canvas.DrawCircle(n2, nr, cy);
                canvas.DrawCircle(n3, nr, cy);
                break;
            }
        }
    }

    // ---- Reusable Godot Control wrappers

    public sealed partial class EmblemControl : Control
    {
        public Color Accent { get; set; } = S.CommandCyan;
        public Color LineColor { get; set; } = S.TextMuted;

        public EmblemControl(float size = 44f)
        {
            CustomMinimumSize = new Vector2(size, size);
            MouseFilter = MouseFilterEnum.Ignore;
        }

        public override void _Draw()
        {
            Vector2 sz = GetRect().Size;
            DrawCwcEmblem(this, sz * 0.5f, Mathf.Min(sz.X, sz.Y) * 0.5f, Accent, LineColor);
        }
    }

    public sealed partial class WordmarkControl : Control
    {
        public Color InkColor { get; set; } = S.TextPrimary;

        public WordmarkControl(float width = 148f, float height = 38f)
        {
            CustomMinimumSize = new Vector2(width, height);
            MouseFilter = MouseFilterEnum.Ignore;
        }

        public override void _Draw()
        {
            DrawCwcWordmark(this, new Rect2(Vector2.Zero, GetRect().Size), InkColor);
        }
    }

    public sealed partial class LevelIconControl : Control
    {
        public CommandLevel Level { get; set; } = CommandLevel.Cwc;
        public Color Accent { get; set; } = S.CommandCyan;

        public LevelIconControl(CommandLevel level = CommandLevel.Cwc, float size = 28f)
        {
            Level = level;
            CustomMinimumSize = new Vector2(size, size);
            MouseFilter = MouseFilterEnum.Ignore;
        }

        public override void _Draw()
        {
            Vector2 sz = GetRect().Size;
            DrawCommandLevelIcon(this, sz * 0.5f, Mathf.Min(sz.X, sz.Y) * 0.5f, Level, Accent);
        }
    }

    /// <summary>
    /// Builds a complete CWC logo lockup: Emblem + geometric CWC wordmark + full title + divider + subtitle.
    /// Set <paramref name="stacked"/> true for the centered stacked lockup (Main Menu / Pause / Loading).
    /// </summary>
    public static VBoxContainer CreateLogoLockup(bool stacked = true, bool showSubtitle = true)
    {
        var box = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        box.AddThemeConstantOverride("separation", stacked ? 7 : 5);

        if (stacked)
        {
            var embWrap = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            embWrap.AddChild(new EmblemControl(70f));
            box.AddChild(embWrap);

            var wmWrap = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            wmWrap.AddChild(new WordmarkControl(220f, 50f));
            box.AddChild(wmWrap);
        }
        else
        {
            var topRow = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            topRow.AddThemeConstantOverride("separation", 12);
            topRow.Alignment = BoxContainer.AlignmentMode.Begin;
            topRow.AddChild(new EmblemControl(46f));
            var wmCenter = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            wmCenter.AddChild(new WordmarkControl(156f, 38f));
            topRow.AddChild(wmCenter);
            box.AddChild(topRow);
        }

        var fullLbl = S.MakeHeading(S.GameFullTitle, stacked ? 13 : 13, S.TextPrimary);
        fullLbl.HorizontalAlignment = stacked ? HorizontalAlignment.Center : HorizontalAlignment.Left;
        box.AddChild(fullLbl);

        if (showSubtitle)
        {
            if (stacked)
            {
                var ruleWrap = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
                ruleWrap.AddChild(new ColorRect
                {
                    Color = new Color(S.StructuralSteel.R, S.StructuralSteel.G, S.StructuralSteel.B, 0.85f),
                    CustomMinimumSize = new Vector2(228f, 1f),
                    MouseFilter = Control.MouseFilterEnum.Ignore,
                });
                box.AddChild(ruleWrap);
            }

            var subLbl = S.MakeSectionHeader(S.GameSubtitle, S.CommandCyan);
            subLbl.HorizontalAlignment = stacked ? HorizontalAlignment.Center : HorizontalAlignment.Left;
            box.AddChild(subLbl);
        }

        return box;
    }
}
