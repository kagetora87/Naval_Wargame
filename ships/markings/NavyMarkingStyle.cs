using Godot;

namespace NavalWargame.Ships.Markings;

/// <summary>Colour scheme of one painted mark (see the navy style for the colours).</summary>
public enum MarkScheme { Main, LowVisDark, LowVisLight, NameDark }

/// <summary>
/// How one navy paints hull numbers and names: fonts, colours, drop shadow and wear.
/// Files: res://ships/markings/styles/&lt;navy&gt;_markings.tres. Spec: docs/specs/hull_markings_design_spec.md.
/// Colours are hex RGB strings ("E8EAE8") so they show on the Tuning screen.
/// </summary>
[GlobalClass]
public partial class NavyMarkingStyle : Resource
{
    [Export] public string DisplayName = "Hull markings";

    [ExportGroup("Numbers")]
    /// <summary>Font file for hull numbers (res:// path to a .ttf/.otf).</summary>
    [Export] public string NumberFont = "res://assets/fonts/markings/RussoOne-Regular.ttf";
    /// <summary>Weight axis of a variable font (100-900); 0 = font default.</summary>
    [Export] public float NumberWeight;
    /// <summary>Width axis of a variable font (percent, 100 = normal); 0 = font default.</summary>
    [Export] public float NumberWidth;
    /// <summary>Gap between digits (fraction of character height).</summary>
    [Export] public float NumberGap = 0.18f;
    /// <summary>Forward lean of hull numbers: top shifted right by this fraction of the height (0 = upright; China Coast Guard ~0.2).</summary>
    [Export(PropertyHint.Range, "0,0.5,0.01")] public float NumberSlant;

    [ExportGroup("Names")]
    /// <summary>Font file for ship names (res:// path).</summary>
    [Export] public string NameFont = "res://assets/fonts/markings/Archivo-Variable.ttf";
    /// <summary>Weight axis of a variable font (100-900); 0 = font default.</summary>
    [Export] public float NameWeight = 700f;
    /// <summary>Width axis of a variable font (percent, 100 = normal); 0 = font default.</summary>
    [Export] public float NameWidth = 125f;
    /// <summary>Extra gap between letters (fraction of character height).</summary>
    [Export] public float NameGap = 0.15f;

    [ExportGroup("Main scheme")]
    /// <summary>Main text colour (hex RGB).</summary>
    [Export] public string MainText = "E8EAE8";
    /// <summary>Main drop shadow colour (hex RGB).</summary>
    [Export] public string MainShadow = "1C1E21";
    /// <summary>Drop shadow offset to the reader's right and down (fraction of character height).</summary>
    [Export] public float MainShadowOffset = 0.09f;

    [ExportGroup("Low-visibility dark scheme")]
    /// <summary>Low-visibility dark text colour (hex RGB).</summary>
    [Export] public string LowVisDarkText = "585C60";
    /// <summary>Low-visibility dark edge colour (hex RGB).</summary>
    [Export] public string LowVisDarkEdge = "1E2023";
    /// <summary>Edge offset to the reader's lower right (fraction of character height).</summary>
    [Export] public float LowVisDarkEdgeOffset = 0.03f;

    [ExportGroup("Low-visibility light scheme")]
    /// <summary>Low-visibility light text colour, no shadow (hex RGB).</summary>
    [Export] public string LowVisLightText = "B2B6B8";

    [ExportGroup("Name scheme")]
    /// <summary>Dark name text colour, no shadow (hex RGB).</summary>
    [Export] public string NameDarkText = "1A1C1F";

    [ExportGroup("Wear")]
    /// <summary>How much the paint is dulled toward the hull grey (0-1).</summary>
    [Export(PropertyHint.Range, "0,1,0.01")] public float Dull = 0.08f;
    /// <summary>Share of the mark's area chipped away, mostly on lower edges (0-1).</summary>
    [Export(PropertyHint.Range, "0,0.2,0.005")] public float Chipping = 0.025f;
    /// <summary>How much hull grit and streaks show through the paint (0-1).</summary>
    [Export(PropertyHint.Range, "0,1,0.01")] public float GritShow = 0.12f;
    /// <summary>Extra patchiness of low-visibility marks (0-1).</summary>
    [Export(PropertyHint.Range, "0,1,0.01")] public float LowVisPatchiness = 0.25f;
    /// <summary>Roughness of the paint (0-1).</summary>
    [Export(PropertyHint.Range, "0,1,0.01")] public float PaintRoughness = 0.7f;

    private static readonly System.Collections.Generic.Dictionary<string, NavyMarkingStyle> _loaded = new();

    /// <summary>Shared instance per navy (kept alive, so Tuning screen edits stay live).</summary>
    public static NavyMarkingStyle Load(string navy)
    {
        navy = string.IsNullOrEmpty(navy) ? "usn" : navy;
        if (_loaded.TryGetValue(navy, out var st) && IsInstanceValid(st)) return st;
        string p = $"res://ships/markings/styles/{navy}_markings.tres";
        st = ResourceLoader.Exists(p) ? GD.Load<NavyMarkingStyle>(p) : null;
        _loaded[navy] = st;
        return st;
    }

    public static Color Hex(string hex, Color fallback) =>
        string.IsNullOrWhiteSpace(hex) ? fallback : Color.FromString(hex.StartsWith('#') ? hex : "#" + hex, fallback);
}
