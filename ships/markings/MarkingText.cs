using System;
using System.Collections.Generic;
using Godot;

namespace NavalWargame.Ships.Markings;

/// <summary>
/// Paints hull-number and name images on the CPU from a font file: glyphs come from the font's own
/// rasteriser cache (FreeType through the TextServer), so it works in headless runs and needs no viewport.
/// The result is an RGBA image whose height is exactly the character (ink) height plus the shadow.
/// </summary>
public static class MarkingText
{
    private static readonly Dictionary<string, FontFile> _fonts = new();
    private static readonly Dictionary<string, Result> _cache = new();

    public sealed class Result
    {
        public ImageTexture Texture;
        /// <summary>Width / height of the painted image.</summary>
        public float Aspect;
        /// <summary>Image height divided by character height (shadow adds a little).</summary>
        public float HeightOverChar;
    }

    private static FontFile Font(string path, float weight, float width)
    {
        string key = $"{path}|{weight}|{width}";
        if (_fonts.TryGetValue(key, out var f)) return f;
        var src = ResourceLoader.Exists(path) ? GD.Load<FontFile>(path) : null;
        if (src == null) { GD.PushWarning($"MarkingText: font {path} missing"); return null; }
        f = (FontFile)src.Duplicate();
        f.Antialiasing = TextServer.FontAntialiasing.Gray;
        f.Hinting = TextServer.Hinting.None;
        f.SubpixelPositioning = TextServer.SubpixelPositioning.Disabled;
        f.MultichannelSignedDistanceField = false;
        f.GenerateMipmaps = false;
        f.FixedSize = 0;
        var coords = new Godot.Collections.Dictionary();
        var ts = TextServerManager.GetPrimaryInterface();
        if (weight > 0f) coords[ts.NameToTag("wght")] = weight;
        if (width > 0f) coords[ts.NameToTag("wdth")] = width;
        if (coords.Count > 0) f.SetVariationCoordinates(0, coords);
        _fonts[key] = f;
        return f;
    }

    /// <summary>Coverage mask (0-1) of the text, cropped to the ink height; returns width/height in pixels.</summary>
    public static float[] Mask(string fontPath, float weight, float width, string text, int charPx, float gapFrac, bool inkSpacing, out int w, out int h)
    {
        w = h = 0;
        var font = Font(fontPath, weight, width);
        if (font == null || string.IsNullOrEmpty(text)) return null;
        // Render at a size whose ink height is about charPx: first measure ink of "H" and "8".
        int size = charPx;
        var probe = Glyphs(font, "H8", size, 0f, true, out _, out _, out int inkTop, out int inkBot);
        if (probe == null || inkBot <= inkTop) return null;
        size = Mathf.Max(8, Mathf.RoundToInt(size * (float)charPx / (inkBot - inkTop)));
        var glyphs = Glyphs(font, text, size, gapFrac * charPx, inkSpacing, out int totalW, out _, out inkTop, out inkBot);
        if (glyphs == null) return null;
        // Crop vertically to the ink of capital letters and digits (descenders are clipped: marks are capitals).
        var capProbe = Glyphs(font, "H8", size, 0f, true, out _, out _, out int capTop, out int capBot);
        int top = Mathf.Min(capTop, inkTop), bot = Mathf.Max(capBot, inkBot);
        h = bot - top;
        w = totalW;
        var m = new float[w * h];
        foreach (var g in glyphs)
        {
            for (int y = 0; y < g.H; y++)
            {
                int ty = g.Y + y - top;
                if (ty < 0 || ty >= h) continue;
                for (int x = 0; x < g.W; x++)
                {
                    int tx = g.X + x;
                    if (tx < 0 || tx >= w) continue;
                    float a = g.Img.GetPixel(g.U + x, g.V + y).A;
                    int i = ty * w + tx;
                    m[i] = Mathf.Max(m[i], a);
                }
            }
        }
        return m;
    }

    private struct G { public Image Img; public int U, V, W, H, X, Y; }

    private static List<G> Glyphs(FontFile font, string text, int size, float gapPx, bool inkSpacing, out int totalW, out int maxH, out int inkTop, out int inkBot)
    {
        totalW = 0; maxH = 0; inkTop = int.MaxValue; inkBot = int.MinValue;
        var list = new List<G>();
        var sz = new Vector2I(size, 0);
        float pen = 0f;
        float ascent = font.GetCacheAscent(0, size);
        int minX = int.MaxValue, maxX = int.MinValue;
        int lastInkRight = int.MinValue;
        var images = new Dictionary<int, Image>();
        foreach (char c in text)
        {
            int gi = (int)font.GetGlyphIndex(size, c, 0);
            font.RenderGlyph(0, sz, gi);
            float adv = font.GetGlyphAdvance(0, size, gi).X;
            if (c == ' ' || gi == 0)
            {
                float sp = c == ' ' ? adv : size * 0.5f;
                if (inkSpacing && lastInkRight != int.MinValue) { pen = lastInkRight + sp; lastInkRight = int.MinValue; }
                else pen += sp;
                continue;
            }
            int ti = font.GetGlyphTextureIdx(0, sz, gi);
            Rect2 uv = font.GetGlyphUVRect(0, sz, gi);
            Vector2 off = font.GetGlyphOffset(0, sz, gi);
            if (ti < 0 || uv.Size.X <= 0 || uv.Size.Y <= 0) { pen += adv; continue; }
            if (!images.TryGetValue(ti, out var img))
            {
                img = font.GetTextureImage(0, sz, ti);
                if (img != null)
                {
                    if (img.IsCompressed()) img.Decompress();
                    img.Convert(Image.Format.Rgba8);
                }
                images[ti] = img;
            }
            if (img == null) { pen += adv; continue; }
            var g = new G
            {
                Img = img, U = (int)uv.Position.X, V = (int)uv.Position.Y, W = (int)uv.Size.X, H = (int)uv.Size.Y,
                X = 0, Y = Mathf.RoundToInt(ascent + off.Y),
            };
            int trimX = TrimInk(ref g);
            if (g.W <= 0 || g.H <= 0) { pen += adv; continue; }
            if (inkSpacing)
            {
                // Block numerals: constant ink-to-ink gap, as painters space hull numbers.
                g.X = lastInkRight == int.MinValue ? Mathf.RoundToInt(pen) : Mathf.RoundToInt(lastInkRight + gapPx);
                pen = g.X + g.W;
            }
            else
            {
                // Names: font advances plus tracking.
                g.X = Mathf.RoundToInt(pen + off.X) + trimX;
                pen += adv + gapPx;
            }
            lastInkRight = g.X + g.W;
            list.Add(g);
            minX = Mathf.Min(minX, g.X); maxX = Mathf.Max(maxX, g.X + g.W);
            inkTop = Mathf.Min(inkTop, g.Y); inkBot = Mathf.Max(inkBot, g.Y + g.H);
        }
        if (list.Count == 0) return null;
        for (int i = 0; i < list.Count; i++) { var g = list[i]; g.X -= minX; list[i] = g; }
        totalW = maxX - minX;
        maxH = inkBot - inkTop;
        return list;
    }

    /// <summary>Shrinks the glyph rectangle to its ink (the cache pads glyphs with empty pixels).</summary>
    private static int TrimInk(ref G g)
    {
        int x0 = g.W, x1 = -1, y0 = g.H, y1 = -1;
        for (int y = 0; y < g.H; y++)
            for (int x = 0; x < g.W; x++)
                if (g.Img.GetPixel(g.U + x, g.V + y).A > 0.02f)
                {
                    if (x < x0) x0 = x; if (x > x1) x1 = x;
                    if (y < y0) y0 = y; if (y > y1) y1 = y;
                }
        if (x1 < 0) { g.W = g.H = 0; return 0; }
        g.U += x0; g.W = x1 - x0 + 1;
        g.V += y0; g.Y += y0; g.H = y1 - y0 + 1;
        return x0;
    }

    /// <summary>
    /// Painted mark: text in the scheme's colours with shadow or edge and wear, as a texture.
    /// <paramref name="maxAspect"/> squeezes the text horizontally when it would be wider than allowed.
    /// </summary>
    public static Result Paint(NavyMarkingStyle st, MarkKind kind, MarkScheme scheme, string text, int charPx, float maxAspect, int seed)
    {
        if (st == null || string.IsNullOrWhiteSpace(text)) return null;
        text = text.Trim();
        string key = $"{st.ResourcePath}|{st.GetInstanceId()}|{StyleStamp(st)}|{kind}|{scheme}|{text}|{charPx}|{maxAspect:0.00}|{seed}";
        bool isName = kind == MarkKind.Name;
        string font = isName ? st.NameFont : st.NumberFont;
        float wgt = isName ? st.NameWeight : st.NumberWeight, wid = isName ? st.NameWidth : st.NumberWidth;
        float gap = isName ? st.NameGap : st.NumberGap;
        float slant = isName ? 0f : st.NumberSlant;
        if (_cache.TryGetValue(key, out var cached)) return cached;
        var mask = Mask(font, wgt, wid, text, charPx, gap, !isName, out int mw, out int mh);
        if (mask == null) return null;

        Color text_, shade = default;
        float off = 0f;
        bool lowVis = false;
        switch (scheme)
        {
            case MarkScheme.Main: text_ = NavyMarkingStyle.Hex(st.MainText, Colors.White); shade = NavyMarkingStyle.Hex(st.MainShadow, Colors.Black); off = st.MainShadowOffset; break;
            case MarkScheme.LowVisDark: text_ = NavyMarkingStyle.Hex(st.LowVisDarkText, Colors.Gray); shade = NavyMarkingStyle.Hex(st.LowVisDarkEdge, Colors.Black); off = st.LowVisDarkEdgeOffset; lowVis = true; break;
            case MarkScheme.LowVisLight: text_ = NavyMarkingStyle.Hex(st.LowVisLightText, Colors.LightGray); lowVis = true; break;
            default: text_ = NavyMarkingStyle.Hex(st.NameDarkText, Colors.Black); break;
        }
        // Dull toward a mid hull grey.
        if (text_.Luminance > 0.5f) text_ = text_.Lerp(new Color(0.5f, 0.5f, 0.49f), st.Dull);   // dark names stay dark

        int sOff = Mathf.RoundToInt(off * mh);
        int pad = 2;
        int slantPx = Mathf.RoundToInt(slant * mh);
        int W = mw + sOff + slantPx + pad * 2, H = mh + sOff + pad * 2;
        // Squeeze horizontally if the painted text is wider than the box allows.
        float squeeze = maxAspect > 0f && (float)W / H > maxAspect ? maxAspect * H / W : 1f;
        int outW = Mathf.Max(4, Mathf.RoundToInt(W * squeeze));

        var rng = new RandomNumberGenerator { Seed = (ulong)seed };
        var noise = new FastNoiseLite { Seed = seed, NoiseType = FastNoiseLite.NoiseTypeEnum.Simplex, Frequency = 0.9f / Mathf.Max(8, charPx) * 8f };
        var grain = new FastNoiseLite { Seed = seed + 7, NoiseType = FastNoiseLite.NoiseTypeEnum.Value, Frequency = 0.35f };
        var chipN = new FastNoiseLite { Seed = seed + 21, NoiseType = FastNoiseLite.NoiseTypeEnum.Simplex, Frequency = 0.16f };
        var streak = new FastNoiseLite { Seed = seed + 13, NoiseType = FastNoiseLite.NoiseTypeEnum.Simplex, Frequency = 0.06f };
        float px = Mathf.Max(1f, charPx / 100f);

        // Distance-to-edge proxy: a blurred copy of the mask (1 deep inside a stroke, 0.5 at the edge).
        float[] soft = Blur(mask, mw, mh, Mathf.Max(2, mh / 30));
        var img = Image.CreateEmpty(outW, H, false, Image.Format.Rgba8);
        for (int y = 0; y < H; y++)
        {
            for (int ox = 0; ox < outW; ox++)
            {
                // Slant: the top row shifts right by slantPx, the bottom row stays put.
                float x = ox / squeeze - slantPx * (1f - Mathf.Clamp((float)(y - pad) / mh, 0f, 1f));
                float t = Sample(mask, mw, mh, x - pad, y - pad);
                float s = sOff > 0 ? Sample(mask, mw, mh, x - pad - sOff, y - pad - sOff) : 0f;
                // Solid extrusion: shadow fills every step between the digit and the offset copy.
                if (sOff > 1)
                    for (int k = 1; k < sOff; k++)
                        s = Mathf.Max(s, Sample(mask, mw, mh, x - pad - k, y - pad - k));
                float a = Mathf.Max(t, s);
                if (a <= 0.001f) { img.SetPixel(ox, y, new Color(text_, 0f)); continue; }
                Color c = s > 0f ? shade.Lerp(text_, t) : text_;
                // Wear: chips on lower edges, grit and vertical streaks showing through, patchy low-vis.
                float n = noise.GetNoise2D(x / px, y / px) * 0.5f + 0.5f;
                float edge = Mathf.Clamp(1f - (Sample(soft, mw, mh, x - pad, y - pad) - 0.5f) * 2.5f, 0f, 1f);   // 1 at stroke edges
                float lower = Mathf.Clamp((float)y / H, 0f, 1f);
                float cn = chipN.GetNoise2D(x / px, y / px) * 0.5f + 0.5f;
                float chip = t > 0.5f && cn > 1f - st.Chipping * edge * edge * (0.5f + 1.5f * lower) * 4f ? 1f : 0f;
                float g = grain.GetNoise2D(x / px * 3f, y / px * 3f) * 0.5f + 0.5f;
                float sk = Mathf.Clamp(streak.GetNoise2D(x / px * 0.25f, y / px * 0.02f) * 0.5f + 0.5f, 0f, 1f);
                float show = st.GritShow * (0.6f + 0.8f * g) + st.GritShow * 0.6f * Mathf.Clamp(sk - 0.55f, 0f, 1f) * 2f;
                if (lowVis) show += st.LowVisPatchiness * Mathf.Clamp(n - 0.35f, 0f, 1f);
                a *= Mathf.Clamp(1f - show, 0f, 1f) * (1f - chip);
                c = c.Darkened(0.06f * Mathf.Clamp(sk - 0.5f, 0f, 1f) * 2f);
                img.SetPixel(ox, y, new Color(c, a));
            }
        }
        img.GenerateMipmaps();
        var tex = ImageTexture.CreateFromImage(img);
        var res = new Result { Texture = tex, Aspect = (float)outW / H, HeightOverChar = (float)H / mh };
        _cache[key] = res;
        return res;
    }

    /// <summary>Changes whenever a style value changes (Tuning screen edits are live).</summary>
    private static string StyleStamp(NavyMarkingStyle s) =>
        $"{s.NumberFont}{s.NumberWeight}{s.NumberWidth}{s.NumberGap}{s.NumberSlant}{s.NameFont}{s.NameWeight}{s.NameWidth}{s.NameGap}{s.MainText}{s.MainShadow}{s.MainShadowOffset}"
        + $"{s.LowVisDarkText}{s.LowVisDarkEdge}{s.LowVisDarkEdgeOffset}{s.LowVisLightText}{s.NameDarkText}{s.Dull}{s.Chipping}{s.GritShow}{s.LowVisPatchiness}";

    private static float[] Blur(float[] m, int w, int h, int r)
    {
        var a = new float[m.Length]; var b = new float[m.Length];
        for (int y = 0; y < h; y++)
        {
            float acc = 0f; int row = y * w;
            for (int x = -r; x < w + r; x++)
            {
                if (x + r < w && x + r >= 0) acc += m[row + x + r];
                if (x - r - 1 >= 0 && x - r - 1 < w) acc -= m[row + x - r - 1];
                if (x >= 0 && x < w) a[row + x] = acc / (2 * r + 1);
            }
        }
        for (int x = 0; x < w; x++)
        {
            float acc = 0f;
            for (int y = -r; y < h + r; y++)
            {
                if (y + r < h && y + r >= 0) acc += a[(y + r) * w + x];
                if (y - r - 1 >= 0 && y - r - 1 < h) acc -= a[(y - r - 1) * w + x];
                if (y >= 0 && y < h) b[y * w + x] = acc / (2 * r + 1);
            }
        }
        return b;
    }

    private static float Sample(float[] m, int w, int h, float x, float y)
    {
        int ix = (int)MathF.Floor(x), iy = (int)MathF.Floor(y);
        float fx = x - ix, fy = y - iy;
        float P(int px, int py) => px < 0 || py < 0 || px >= w || py >= h ? 0f : m[py * w + px];
        return Mathf.Lerp(Mathf.Lerp(P(ix, iy), P(ix + 1, iy), fx), Mathf.Lerp(P(ix, iy + 1), P(ix + 1, iy + 1), fx), fy);
    }
}
