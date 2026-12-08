using System;
using Godot;
using S = NavalWargame.Ui.Tactical.TacticalStyle;

namespace NavalWargame.Ui.Tactical;

/// <summary>Live display filter and range settings for <see cref="NtdsOverlay"/>.</summary>
public sealed class NtdsDisplaySettings
{
    public bool ShowEsmLobs = true;
    public bool ShowAcousticLobs = true;
    public bool ShowErrorEllipses = true;
    public bool ShowSonobuoys = true;
    public bool ShowRadarTracks = true;
    public bool ShowAisLabels = true;
    public bool ShowRoutesAndOrders = true;
    public bool ShowCecLinks = true;
    public bool ShowNulkaDecoys = true;
    public bool ShowBlindArcs = false;
    public bool ShowAawcSectors = false;
    public bool ShowTheaterLayer = true;
    /// <summary>Display length of bearing-only LOB rays on the sea plane (km).</summary>
    public float LobRangeKm = 45f;
    /// <summary>Maximum distance from camera focus to render NTDS tracks &amp; overlays (km).</summary>
    public float MaxDisplayRangeKm = 180f;
}

/// <summary>
/// Compact toggleable NTDS Display Filter &amp; Range Control Panel.
/// Opened via the top-left `NTDS` button in <see cref="TacticalHud"/>.
/// </summary>
public partial class NtdsDisplayPanel : PanelContainer
{
    public const float PanelWidth = 275f;
    public NtdsDisplaySettings Settings { get; } = new();

    private Label _lobRangeVal, _maxRangeVal;

    public override void _Ready()
    {
        CustomMinimumSize = new Vector2(PanelWidth, 0);
        SetAnchorsPreset(LayoutPreset.TopLeft);
        Position = new Vector2(14f, 44f);
        MouseFilter = MouseFilterEnum.Stop;
        AddThemeStyleboxOverride("panel", S.PanelBox(S.PanelBorder, S.PanelBg, 3, 10));

        var root = new VBoxContainer();
        root.AddThemeConstantOverride("separation", 5);
        AddChild(root);

        // Header
        var hdr = new HBoxContainer();
        var title = S.MakeLabel("NTDS DISPLAY FILTERS", 12, S.Friendly);
        title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        var close = S.MakeButton("×", S.TextMuted);
        close.CustomMinimumSize = new Vector2(24, 20);
        close.Pressed += () => Visible = false;
        hdr.AddChild(title);
        hdr.AddChild(close);
        S.MakeDraggable(this, hdr);
        root.AddChild(hdr);
        root.AddChild(S.MakeDivider());

        // Element toggles
        AddToggle(root, "ESM Bearing Lines (LOB)", Settings.ShowEsmLobs, v => Settings.ShowEsmLobs = v);
        AddToggle(root, "Acoustic / DIFAR LOBs", Settings.ShowAcousticLobs, v => Settings.ShowAcousticLobs = v);
        AddToggle(root, "Cross-Fix & TMA Ellipses", Settings.ShowErrorEllipses, v => Settings.ShowErrorEllipses = v);
        AddToggle(root, "Sonobuoy Markers", Settings.ShowSonobuoys, v => Settings.ShowSonobuoys = v);
        AddToggle(root, "Radar Tracks", Settings.ShowRadarTracks, v => Settings.ShowRadarTracks = v);
        AddToggle(root, "AIS Tags & Names", Settings.ShowAisLabels, v => Settings.ShowAisLabels = v);
        AddToggle(root, "Routes & Patrol Boxes", Settings.ShowRoutesAndOrders, v => Settings.ShowRoutesAndOrders = v);
        AddToggle(root, "CEC / NIFC-CA Links", Settings.ShowCecLinks, v => Settings.ShowCecLinks = v);
        AddToggle(root, "Mk 53 Nulka Decoys", Settings.ShowNulkaDecoys, v => Settings.ShowNulkaDecoys = v);
        AddToggle(root, "Superstructure Blind Arcs", Settings.ShowBlindArcs, v => Settings.ShowBlindArcs = v);
        AddToggle(root, "AAWC Escort Sectors", Settings.ShowAawcSectors, v => Settings.ShowAawcSectors = v);
        AddToggle(root, "Theater Layer (COGs / WSM / Q-Route / SATVUL)", Settings.ShowTheaterLayer, v => Settings.ShowTheaterLayer = v);

        root.AddChild(S.MakeDivider());

        // LOB Ray Range slider
        var lobHdr = new HBoxContainer();
        var l1 = S.MakeLabel("LOB Ray Range", 11, S.TextMuted);
        l1.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _lobRangeVal = S.MakeLabel($"{Settings.LobRangeKm:0} km", 11, S.Unknown);
        lobHdr.AddChild(l1);
        lobHdr.AddChild(_lobRangeVal);
        root.AddChild(lobHdr);

        var lobSlider = new HSlider { MinValue = 5f, MaxValue = 150f, Step = 5f, Value = Settings.LobRangeKm, FocusMode = FocusModeEnum.None };
        lobSlider.ValueChanged += v => { Settings.LobRangeKm = (float)v; _lobRangeVal.Text = $"{v:0} km"; };
        root.AddChild(lobSlider);

        // Max Display Range slider
        var maxHdr = new HBoxContainer();
        var l2 = S.MakeLabel("Max NTDS Range", 11, S.TextMuted);
        l2.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _maxRangeVal = S.MakeLabel($"{Settings.MaxDisplayRangeKm:0} km", 11, S.Friendly);
        maxHdr.AddChild(l2);
        maxHdr.AddChild(_maxRangeVal);
        root.AddChild(maxHdr);

        var maxSlider = new HSlider { MinValue = 20f, MaxValue = 300f, Step = 10f, Value = Settings.MaxDisplayRangeKm, FocusMode = FocusModeEnum.None };
        maxSlider.ValueChanged += v => { Settings.MaxDisplayRangeKm = (float)v; _maxRangeVal.Text = $"{v:0} km"; };
        root.AddChild(maxSlider);

        Visible = false;
    }

    private static void AddToggle(VBoxContainer parent, string label, bool initial, Action<bool> onToggle)
    {
        var cb = new CheckBox
        {
            Text = label,
            ButtonPressed = initial,
            FocusMode = FocusModeEnum.None,
        };
        cb.AddThemeFontSizeOverride("font_size", 11);
        cb.AddThemeColorOverride("font_color", S.TextPrimary);
        cb.Toggled += v => { UiSfx.PlayClick(cb); onToggle(v); };
        parent.AddChild(cb);
    }
}
