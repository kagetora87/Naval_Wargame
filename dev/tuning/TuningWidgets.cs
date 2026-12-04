using System;
using System.Globalization;
using Godot;

namespace NavalWargame.Dev.Tuning;

/// <summary>Colours, sizes and the theme of the Tuning screen (docs/specs/tuning_screen_design_spec.md, section 9).</summary>
public static class TuningStyle
{
    public static readonly Color Panel = new("151B23F0");
    public static readonly Color PanelEdge = new("3A4757");
    public static readonly Color RowAlt = new(1, 1, 1, 0.025f);
    public static readonly Color GroupBand = new("1F2833");
    public static readonly Color Text = new("E6EAF0");
    public static readonly Color Text2 = new("9AA7B5");
    public static readonly Color Accent = new("5AB0E0");
    public static readonly Color Unsaved = new("F0B040");
    public static readonly Color Placeholder = new("B49AE6");
    public static readonly Color Estimate = new("8FA3B8");
    public static readonly Color Error = new("E8695A");
    public static readonly Color Ok = new("6CC08B");
    public static readonly Color Field = new("0D1218");
    public const int Body = 15, Small = 13, Heading = 17, Row = 32;

    private static Font _bold;
    public static Font Bold => _bold ??= new FontVariation { BaseFont = ThemeDB.FallbackFont, VariationEmbolden = 0.7f };

    public static StyleBoxFlat Box(Color bg, Color border = default, int borderWidth = 0, int radius = 3, int padX = 6, int padY = 3)
    {
        var s = new StyleBoxFlat { BgColor = bg, BorderColor = border };
        s.SetBorderWidthAll(borderWidth);
        s.SetCornerRadiusAll(radius);
        s.ContentMarginLeft = s.ContentMarginRight = padX;
        s.ContentMarginTop = s.ContentMarginBottom = padY;
        return s;
    }

    public static Theme Build()
    {
        var t = new Theme { DefaultFontSize = Body };
        foreach (string type in new[] { "Label", "Button", "LineEdit", "CheckButton", "OptionButton", "PopupMenu" })
            t.SetColor("font_color", type, Text);
        t.SetColor("font_placeholder_color", "LineEdit", Text2);
        t.SetColor("caret_color", "LineEdit", Accent);
        t.SetColor("selection_color", "LineEdit", new Color(Accent, 0.35f));
        var field = Box(Field, PanelEdge, 1);
        var fieldFocus = Box(Field, Accent, 1);
        t.SetStylebox("normal", "LineEdit", field);
        t.SetStylebox("focus", "LineEdit", fieldFocus);
        t.SetStylebox("read_only", "LineEdit", Box(new Color(Field, 0.5f)));
        var btn = Box(new Color("26313D"), PanelEdge, 1, padX: 8);
        t.SetStylebox("normal", "Button", btn);
        t.SetStylebox("hover", "Button", Box(new Color("2F3C4A"), Accent, 1, padX: 8));
        t.SetStylebox("pressed", "Button", Box(new Color("1B4A66"), Accent, 1, padX: 8));
        t.SetStylebox("focus", "Button", Box(new Color(0, 0, 0, 0), Accent, 1, padX: 8));
        t.SetStylebox("disabled", "Button", Box(new Color("1C232C"), new Color("2A333E"), 1, padX: 8));
        t.SetColor("font_disabled_color", "Button", new Color(Text2, 0.5f));
        t.SetColor("font_hover_color", "Button", Text);
        t.SetColor("font_pressed_color", "Button", Text);
        t.SetColor("font_focus_color", "Button", Text);
        foreach (string type in new[] { "OptionButton" })
        {
            t.SetStylebox("normal", type, field);
            t.SetStylebox("hover", type, fieldFocus);
            t.SetStylebox("pressed", type, fieldFocus);
            t.SetStylebox("focus", type, fieldFocus);
        }
        t.SetStylebox("panel", "PopupMenu", Box(new Color("1F2833"), PanelEdge, 1));
        t.SetStylebox("hover", "PopupMenu", Box(new Color("1B4A66")));
        // Slider: thin track, accent fill up to the grabber.
        t.SetStylebox("slider", "HSlider", Box(new Color("2A3440"), radius: 2, padX: 0, padY: 2));
        t.SetStylebox("grabber_area", "HSlider", Box(new Color(Accent, 0.8f), radius: 2, padX: 0, padY: 2));
        t.SetStylebox("grabber_area_highlight", "HSlider", Box(Accent, radius: 2, padX: 0, padY: 2));
        t.SetStylebox("panel", "PanelContainer", Box(new Color(0, 0, 0, 0), padX: 0, padY: 0));
        t.SetStylebox("panel", "TooltipPanel", Box(new Color("1F2833"), PanelEdge, 1));
        t.SetConstant("separation", "HBoxContainer", 6);
        t.SetConstant("separation", "VBoxContainer", 0);
        // Scrollbars: slim and quiet.
        t.SetStylebox("scroll", "VScrollBar", Box(new Color(0, 0, 0, 0.2f), padX: 3, padY: 0));
        t.SetStylebox("grabber", "VScrollBar", Box(new Color("3A4757"), radius: 3));
        t.SetStylebox("grabber_highlight", "VScrollBar", Box(new Color("4E5F72"), radius: 3));
        t.SetStylebox("grabber_pressed", "VScrollBar", Box(Accent, radius: 3));
        return t;
    }

    public static Label Label(string text, Color color, int size = Body, bool bold = false)
    {
        var l = new Label { Text = text, VerticalAlignment = VerticalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Pass };
        l.AddThemeColorOverride("font_color", color);
        l.AddThemeFontSizeOverride("font_size", size);
        if (bold) l.AddThemeFontOverride("font", Bold);
        return l;
    }
}

/// <summary>
/// Number box: digits grouped with a thin space (185 000), Up/Down steps (Shift ×10, Alt ×0.1), Enter or leaving
/// the box applies, Esc cancels typing. The mouse wheel never changes it.
/// </summary>
public partial class NumberBox : LineEdit
{
    public bool IsInt;
    public double Min = double.NegativeInfinity, Max = double.PositiveInfinity, Step;
    public Action<double> Committed;
    private double _value;

    public double Value
    {
        get => _value;
        set { _value = value; if (!HasFocus() || !_editing) Text = Format(value, IsInt); }
    }
    private bool _editing;

    public NumberBox()
    {
        Alignment = HorizontalAlignment.Right;
        CustomMinimumSize = new Vector2(92, 28);
        SelectAllOnFocus = true;
        TextChanged += _ => _editing = true;
        TextSubmitted += _ => Commit();
        FocusExited += Commit;
    }

    /// <summary>True while the box holds typed text that is not yet applied.</summary>
    public bool Editing => _editing;

    public void Commit()
    {
        if (!_editing) return;
        _editing = false;
        if (TryParse(Text, out double v)) Apply(v);
        else Text = Format(_value, IsInt);
    }

    public void Cancel() { _editing = false; Text = Format(_value, IsInt); }

    private void Apply(double v)
    {
        v = Math.Clamp(v, Min, Max);
        if (IsInt) v = Math.Round(v);
        _value = v;
        Text = Format(v, IsInt);
        Committed?.Invoke(v);
    }

    public override void _GuiInput(InputEvent e)
    {
        if (e is InputEventKey { Pressed: true } k)
        {
            if (k.Keycode is Key.Up or Key.Down)
            {
                if (_editing && TryParse(Text, out double typed)) _value = typed;
                _editing = false;
                double s = StepFor(_value);
                if (k.ShiftPressed) s *= 10; else if (k.AltPressed) s /= 10;
                if (IsInt) s = Math.Max(1, Math.Round(s));
                double nv = _value + (k.Keycode == Key.Up ? s : -s);
                // Snap to the step grid so repeated presses give round numbers.
                if (s > 0) nv = Math.Round(nv / s) * s;
                Apply(Math.Round(nv, 9));
                SelectAll();
                AcceptEvent();
            }
            else if (k.Keycode == Key.Escape && _editing) { Cancel(); AcceptEvent(); }
        }
    }

    /// <summary>The range hint's step when there is one; otherwise about 1% of the value as a 1-2-5 figure.</summary>
    public double StepFor(double v)
    {
        if (Step > 0) return Step;
        double raw = Math.Abs(v) * 0.01;
        if (raw <= 0) return IsInt ? 1 : 0.1;
        double p = Math.Pow(10, Math.Floor(Math.Log10(raw)));
        double m = raw / p;
        double nice = m < 1.41 ? 1 : m < 3.16 ? 2 : m < 7.07 ? 5 : 10;   // nearest 1-2-5 figure on a log scale
        return Math.Max(nice * p, IsInt ? 1 : 0);
    }

    public const char Thin = ' ';

    public static string Format(double v, bool isInt)
    {
        // settings fields are 32-bit floats: 20.8f reads back as 20.799999237, so round to float precision first
        if (!isInt && Math.Abs(v) < 1e15 && !double.IsNaN(v)) v = (double)(decimal)(float)v;
        string s = isInt ? Math.Round(v).ToString("0", CultureInfo.InvariantCulture)
            : v.ToString("0.######", CultureInfo.InvariantCulture);   // whole numbers without ".0"
        bool neg = s.StartsWith('-');
        if (neg) s = s[1..];
        int dot = s.IndexOf('.');
        string ip = dot >= 0 ? s[..dot] : s, fp = dot >= 0 ? s[dot..] : "";
        if (ip.Length >= 4)
        {
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < ip.Length; i++)
            {
                if (i > 0 && (ip.Length - i) % 3 == 0) sb.Append(Thin);
                sb.Append(ip[i]);
            }
            ip = sb.ToString();
        }
        return (neg ? "-" : "") + ip + fp;
    }

    public static bool TryParse(string text, out double v)
    {
        string t = text.Replace(Thin.ToString(), "").Replace(" ", "").Replace(" ", "").Replace(" ", "").Replace(",", "").Replace("_", "");
        return double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out v);
    }
}
