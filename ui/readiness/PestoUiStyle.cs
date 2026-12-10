using Godot;
using NavalWargame.Ships.Readiness;
using S = NavalWargame.Ui.Tactical.TacticalStyle;

namespace NavalWargame.Ui.Readiness;

/// <summary>
/// Shared Maritime Command System visual tokens, procedural PESTO vector icons,
/// and procedural side-profile warship silhouettes for all PESTO readiness interfaces.
/// </summary>
public static partial class PestoUiStyle
{
    // ---- Muted Readiness Palette (Section 7 of PESTO visual standard)
    public static readonly Color RatingC1 = new(0.475f, 0.776f, 0.639f, 1f); // #79C6A3
    public static readonly Color RatingC2 = new(0.839f, 0.769f, 0.482f, 1f); // #D6C47B
    public static readonly Color RatingC3 = new(0.851f, 0.604f, 0.400f, 1f); // #D99A66
    public static readonly Color RatingC4 = new(0.867f, 0.467f, 0.467f, 1f); // #DD7777
    public static readonly Color RatingNa = new(0.365f, 0.455f, 0.522f, 1f); // Slate gray #5D7485

    public static Color ColorFor(ReadinessRating rating) => rating switch
    {
        ReadinessRating.C1 => RatingC1,
        ReadinessRating.C2 => RatingC2,
        ReadinessRating.C3 => RatingC3,
        ReadinessRating.C4 => RatingC4,
        _ => RatingNa,
    };

    public static Color ColorFor(CasrepCategory cat) => cat switch
    {
        CasrepCategory.Cat4 => RatingC4,
        CasrepCategory.Cat3 => RatingC3,
        _ => RatingC2,
    };

    public static Color ColorFor(CasrepRepairStatus st) => st switch
    {
        CasrepRepairStatus.PortRequired => RatingC4,
        CasrepRepairStatus.AwaitingParts => RatingC3,
        CasrepRepairStatus.RepairInProgress => S.CommandCyan,
        CasrepRepairStatus.Restored => RatingC1,
        _ => S.TextMuted,
    };

    public static Color ColorForScore(float score01, PestoRules rules = null)
    {
        rules ??= PestoRules.Load();
        return ColorFor(rules.ScoreToRating(score01));
    }

    public static StyleBoxFlat CardBox(Color borderColor, Color bgColor, int padH = 10, int padV = 8)
    {
        var sb = new StyleBoxFlat
        {
            BgColor = bgColor,
            BorderColor = borderColor,
            BorderWidthLeft = 1,
            BorderWidthRight = 1,
            BorderWidthTop = 1,
            BorderWidthBottom = 1,
            CornerRadiusTopLeft = 2,
            CornerRadiusTopRight = 2,
            CornerRadiusBottomLeft = 2,
            CornerRadiusBottomRight = 2,
            ContentMarginLeft = padH,
            ContentMarginRight = padH,
            ContentMarginTop = padV,
            ContentMarginBottom = padV,
        };
        return sb;
    }

    /// <summary>
    /// Crisp procedural vector icon for each PESTO pillar (Personnel, Equipment, Supply, Training, Ordnance),
    /// used on the tactical readiness strip alongside the letters and in Ship Readiness tabs.
    /// </summary>
    public partial class PestoIconControl : Control
    {
        public PestoPillar Pillar;
        public Color Tint = S.CommandCyan;
        public float IconSize = 14f;

        public PestoIconControl() { }

        public PestoIconControl(PestoPillar pillar, float size = 14f, Color? tint = null)
        {
            Pillar = pillar;
            IconSize = size;
            Tint = tint ?? S.CommandCyan;
            CustomMinimumSize = new Vector2(size, size);
            MouseFilter = MouseFilterEnum.Ignore;
        }

        public override void _Draw()
        {
            float s = Mathf.Min(Size.X, Size.Y);
            if (s <= 2f) s = IconSize;
            Vector2 o = (Size - new Vector2(s, s)) * 0.5f;
            float lw = Mathf.Max(1.1f, s * 0.11f);
            Color c = Tint;

            switch (Pillar)
            {
                case PestoPillar.Personnel:
                    // Primary person + secondary shoulder
                    DrawArc(o + new Vector2(s * 0.38f, s * 0.30f), s * 0.16f, 0f, Mathf.Tau, 14, c, lw, true);
                    DrawArc(o + new Vector2(s * 0.38f, s * 0.86f), s * 0.28f, Mathf.Pi, Mathf.Tau, 14, c, lw, true);
                    DrawArc(o + new Vector2(s * 0.72f, s * 0.36f), s * 0.12f, 0f, Mathf.Tau, 12, c with { A = c.A * 0.78f }, lw * 0.9f, true);
                    DrawArc(o + new Vector2(s * 0.72f, s * 0.86f), s * 0.20f, Mathf.Pi * 1.1f, Mathf.Tau * 0.95f, 10, c with { A = c.A * 0.78f }, lw * 0.9f, true);
                    break;

                case PestoPillar.Equipment:
                    // Diagonal wrench / spanner
                    DrawLine(o + new Vector2(s * 0.24f, s * 0.78f), o + new Vector2(s * 0.64f, s * 0.38f), c, lw * 1.3f, true);
                    DrawArc(o + new Vector2(s * 0.72f, s * 0.28f), s * 0.18f, 0.65f, Mathf.Tau - 0.55f, 14, c, lw, true);
                    DrawCircle(o + new Vector2(s * 0.22f, s * 0.80f), s * 0.08f, c);
                    break;

                case PestoPillar.Supply:
                    // Isometric crate / cube
                    Vector2 top = o + new Vector2(s * 0.50f, s * 0.14f);
                    Vector2 mid = o + new Vector2(s * 0.50f, s * 0.50f);
                    Vector2 bot = o + new Vector2(s * 0.50f, s * 0.86f);
                    Vector2 tl = o + new Vector2(s * 0.18f, s * 0.32f);
                    Vector2 tr = o + new Vector2(s * 0.82f, s * 0.32f);
                    Vector2 bl = o + new Vector2(s * 0.18f, s * 0.68f);
                    Vector2 br = o + new Vector2(s * 0.82f, s * 0.68f);
                    DrawPolyline(new[] { top, tr, br, bot, bl, tl, top }, c, lw, true);
                    DrawLine(tl, mid, c, lw, true);
                    DrawLine(tr, mid, c, lw, true);
                    DrawLine(mid, bot, c, lw, true);
                    break;

                case PestoPillar.Training:
                    // Graduation cap / mortarboard
                    Vector2 capT = o + new Vector2(s * 0.50f, s * 0.20f);
                    Vector2 capR = o + new Vector2(s * 0.88f, s * 0.40f);
                    Vector2 capB = o + new Vector2(s * 0.50f, s * 0.60f);
                    Vector2 capL = o + new Vector2(s * 0.12f, s * 0.40f);
                    DrawPolyline(new[] { capT, capR, capB, capL, capT }, c, lw, true);
                    DrawPolyline(new[]
                    {
                        o + new Vector2(s * 0.28f, s * 0.50f),
                        o + new Vector2(s * 0.28f, s * 0.72f),
                        o + new Vector2(s * 0.50f, s * 0.82f),
                        o + new Vector2(s * 0.72f, s * 0.72f),
                        o + new Vector2(s * 0.72f, s * 0.50f),
                    }, c, lw, true);
                    DrawLine(capR, o + new Vector2(s * 0.88f, s * 0.68f), c, lw * 0.9f, true);
                    break;

                case PestoPillar.Ordnance:
                    // Stacked magazine / missile cells
                    var r1 = new Rect2(o + new Vector2(s * 0.18f, s * 0.20f), new Vector2(s * 0.64f, s * 0.22f));
                    var r2 = new Rect2(o + new Vector2(s * 0.18f, s * 0.54f), new Vector2(s * 0.64f, s * 0.24f));
                    DrawRect(r1, c, false, lw);
                    DrawRect(r2, c, false, lw);
                    DrawLine(o + new Vector2(s * 0.36f, s * 0.31f), o + new Vector2(s * 0.64f, s * 0.31f), c, lw, true);
                    DrawLine(o + new Vector2(s * 0.36f, s * 0.66f), o + new Vector2(s * 0.64f, s * 0.66f), c, lw, true);
                    break;
            }
        }
    }

    /// <summary>
    /// Procedural side-profile naval silhouette for the Ship Readiness header (reusable across CWC UI).
    /// </summary>
    public partial class ShipSilhouetteControl : Control
    {
        public PestoShipArchetype Archetype = PestoShipArchetype.MajorSurfaceCombatant;

        public ShipSilhouetteControl()
        {
            CustomMinimumSize = new Vector2(180, 56);
            MouseFilter = MouseFilterEnum.Ignore;
        }

        public override void _Draw()
        {
            float w = Size.X;
            float h = Size.Y;
            if (w < 20f || h < 16f) return;

            // Subtle waterline
            float wl = h * 0.82f;
            DrawLine(new Vector2(6f, wl), new Vector2(w - 6f, wl), S.StructuralSteel, 1.0f, true);

            Color fill = new(0.35f, 0.45f, 0.52f, 0.92f);
            Color edge = new(0.55f, 0.68f, 0.76f, 0.75f);

            Vector2[] poly = Archetype switch
            {
                PestoShipArchetype.Submarine => new[]
                {
                    new Vector2(w * 0.10f, wl),
                    new Vector2(w * 0.14f, h * 0.60f),
                    new Vector2(w * 0.36f, h * 0.56f),
                    new Vector2(w * 0.38f, h * 0.28f),
                    new Vector2(w * 0.47f, h * 0.28f),
                    new Vector2(w * 0.49f, h * 0.56f),
                    new Vector2(w * 0.84f, h * 0.62f),
                    new Vector2(w * 0.90f, h * 0.44f),
                    new Vector2(w * 0.92f, wl),
                },
                PestoShipArchetype.Amphibious => new[]
                {
                    new Vector2(w * 0.08f, wl),
                    new Vector2(w * 0.10f, h * 0.44f),
                    new Vector2(w * 0.50f, h * 0.44f),
                    new Vector2(w * 0.52f, h * 0.22f),
                    new Vector2(w * 0.60f, h * 0.22f),
                    new Vector2(w * 0.62f, h * 0.14f),
                    new Vector2(w * 0.66f, h * 0.22f),
                    new Vector2(w * 0.72f, h * 0.44f),
                    new Vector2(w * 0.92f, h * 0.44f),
                    new Vector2(w * 0.90f, wl),
                },
                PestoShipArchetype.Auxiliary => new[]
                {
                    new Vector2(w * 0.08f, wl),
                    new Vector2(w * 0.11f, h * 0.54f),
                    new Vector2(w * 0.24f, h * 0.54f),
                    new Vector2(w * 0.26f, h * 0.36f),
                    new Vector2(w * 0.30f, h * 0.54f),
                    new Vector2(w * 0.48f, h * 0.54f),
                    new Vector2(w * 0.50f, h * 0.34f),
                    new Vector2(w * 0.54f, h * 0.54f),
                    new Vector2(w * 0.72f, h * 0.54f),
                    new Vector2(w * 0.74f, h * 0.26f),
                    new Vector2(w * 0.88f, h * 0.26f),
                    new Vector2(w * 0.91f, wl),
                },
                _ => new[] // DDG / CG / FFG / LCS modern surface combatant
                {
                    new Vector2(w * 0.07f, wl),
                    new Vector2(w * 0.13f, h * 0.58f),
                    new Vector2(w * 0.24f, h * 0.58f),
                    new Vector2(w * 0.26f, h * 0.48f),
                    new Vector2(w * 0.32f, h * 0.48f),
                    new Vector2(w * 0.36f, h * 0.34f),
                    new Vector2(w * 0.45f, h * 0.34f),
                    new Vector2(w * 0.48f, h * 0.14f),
                    new Vector2(w * 0.51f, h * 0.34f),
                    new Vector2(w * 0.60f, h * 0.38f),
                    new Vector2(w * 0.65f, h * 0.24f),
                    new Vector2(w * 0.68f, h * 0.42f),
                    new Vector2(w * 0.78f, h * 0.46f),
                    new Vector2(w * 0.80f, h * 0.62f),
                    new Vector2(w * 0.92f, h * 0.62f),
                    new Vector2(w * 0.90f, wl),
                },
            };

            DrawColoredPolygon(poly, fill);
            DrawPolyline(poly, edge, 1.0f, true);
        }
    }

    /// <summary>
    /// Stepped C1–C4 deployment Readiness History timeline chart (Page 5 of PESTO visual spec):
    /// subtle C1–C4 bands, crisp cyan stepped line, and numbered milestone markers.
    /// </summary>
    public partial class ReadinessHistoryChart : Control
    {
        public System.Collections.Generic.List<ReadinessHistoryPoint> Points = new();

        public ReadinessHistoryChart()
        {
            CustomMinimumSize = new Vector2(460, 195);
            MouseFilter = MouseFilterEnum.Ignore;
        }

        public override void _Draw()
        {
            float w = Size.X;
            float h = Size.Y;
            if (w < 80f || h < 80f) return;

            float padL = 42f, padR = 18f, padT = 12f, padB = 26f;
            float plotW = Mathf.Max(40f, w - padL - padR);
            float plotH = Mathf.Max(40f, h - padT - padB);
            float bandH = plotH / 4f;

            ReadinessRating[] levels = { ReadinessRating.C1, ReadinessRating.C2, ReadinessRating.C3, ReadinessRating.C4 };
            var font = ThemeDB.FallbackFont;

            for (int i = 0; i < 4; i++)
            {
                float y0 = padT + i * bandH;
                Color bc = ColorFor(levels[i]);
                DrawRect(new Rect2(padL, y0, plotW, bandH), bc with { A = 0.08f }, true);
                if (i > 0)
                    DrawDashedLine(new Vector2(padL, y0), new Vector2(padL + plotW, y0), S.StructuralSteel with { A = 0.65f }, 1f, 5f);
                DrawString(font, new Vector2(8f, y0 + bandH * 0.58f), levels[i].Code(), HorizontalAlignment.Left, -1, 11, bc);
            }
            DrawRect(new Rect2(padL, padT, plotW, plotH), S.PanelBorder, false, 1f);

            if (Points == null || Points.Count == 0) return;

            float minDay = Points[0].Day;
            float maxDay = Mathf.Max(minDay + 1f, Points[^1].Day);
            float span = Mathf.Max(1f, maxDay - minDay);

            float XFor(float day) => padL + ((day - minDay) / span) * (plotW - 24f) + 12f;
            float YFor(ReadinessRating r)
            {
                int idx = r switch
                {
                    ReadinessRating.C1 => 0,
                    ReadinessRating.C2 => 1,
                    ReadinessRating.C3 => 2,
                    _ => 3,
                };
                return padT + (idx + 0.5f) * bandH;
            }

            // Stepped cyan polyline
            var poly = new System.Collections.Generic.List<Vector2>();
            for (int i = 0; i < Points.Count; i++)
            {
                float x = XFor(Points[i].Day);
                float y = YFor(Points[i].Rating);
                if (i > 0)
                    poly.Add(new Vector2(x, poly[^1].Y));
                poly.Add(new Vector2(x, y));
            }
            if (poly.Count == 1)
                poly.Add(new Vector2(padL + plotW - 10f, poly[0].Y));

            if (poly.Count >= 2)
                DrawPolyline(poly.ToArray(), S.CommandCyan, 2.2f, true);

            // Numbered event markers
            for (int i = 0; i < Points.Count; i++)
            {
                Vector2 p = new(XFor(Points[i].Day), YFor(Points[i].Rating));
                Color mc = ColorFor(Points[i].Rating);
                DrawCircle(p, 8.5f, mc);
                DrawString(font, p + new Vector2(-3.5f, 4f), (i + 1).ToString(), HorizontalAlignment.Left, -1, 10, S.DeepOcean);
            }

            // Day axis labels
            DrawString(font, new Vector2(padL, h - 6f), $"Day {minDay:0}", HorizontalAlignment.Left, -1, 10, S.TextMuted);
            DrawString(font, new Vector2(padL + plotW - 44f, h - 6f), $"Day {maxDay:0.#}", HorizontalAlignment.Left, -1, 10, S.TextMuted);
        }
    }
}
