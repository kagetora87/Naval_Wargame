using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using NavalWargame.Vehicles;
using S = NavalWargame.Ui.Tactical.TacticalStyle;

namespace NavalWargame.Ui.Tactical;

public enum ConvoyFormationPattern
{
    Column,
    LineAbreast,
    Wedge,
    EchelonRight,
    EchelonLeft,
    Box,
}

/// <summary>
/// Draggable Convoy Leader window for USMC ground vehicles (JLTV-CMD + NMESIS battery):
///   - Interactive top-down formation plot showing live vehicle slots, order numbers, and facing arrow
///   - Formation pattern selector (Column, Line Abreast Firing Line, Wedge, Echelon R/L, Box)
///   - Reorderable convoy order list (▲ / ▼) controlling who leads (#1, #2, #3, #4)
///   - Spacing slider (12 m – 60 m) used for both road convoys and off-road RMB-drag formations
///   - Quick battery actions (Deploy All NLU, Stow All NLU, Headlights)
/// </summary>
public partial class ConvoyLeaderWindow : PanelContainer
{
    public const float WinWidth = 580f;
    public const float WinHeight = 420f;

    public ConvoyFormationPattern Pattern { get; private set; } = ConvoyFormationPattern.Column;
    public float SpacingMeters { get; private set; } = 18f;
    public readonly List<GroundVehicleBase> ConvoyOrder = new();

    public event Action ConfigChanged;

    private OptionButton _patternOpt;
    private HSlider _spacingSlider;
    private Label _spacingVal, _summaryLbl;
    private VBoxContainer _orderList;
    private ConvoyPlotCanvas _plotCanvas;
    private bool _syncing;

    public override void _Ready()
    {
        CustomMinimumSize = new Vector2(WinWidth, WinHeight);
        Size = new Vector2(WinWidth, WinHeight);
        MouseFilter = MouseFilterEnum.Stop;
        AddThemeStyleboxOverride("panel", S.PanelBox(S.PanelBorder, S.PanelBgDeep, 3, 12));

        var root = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        root.AddThemeConstantOverride("separation", 8);
        AddChild(root);

        // ---- Header (draggable!)
        var hdr = new HBoxContainer();
        hdr.AddThemeConstantOverride("separation", 8);
        var title = S.MakeLabel("CONVOY LEADER · GROUND FORMATION", 14, S.HealthGood);
        title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        var closeBtn = S.MakeButton("×", S.TextMuted);
        closeBtn.CustomMinimumSize = new Vector2(26, 22);
        closeBtn.Pressed += () => Visible = false;
        hdr.AddChild(title);
        hdr.AddChild(closeBtn);
        S.MakeDraggable(this, hdr);
        root.AddChild(hdr);
        root.AddChild(S.MakeDivider());

        // ---- Main split: Left = Formation Plot, Right = Controls & Order List
        var body = new HBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        body.AddThemeConstantOverride("separation", 10);
        root.AddChild(body);

        // Left: Top-down formation preview plot
        var leftCol = new VBoxContainer { CustomMinimumSize = new Vector2(250, 0) };
        leftCol.AddThemeConstantOverride("separation", 5);
        leftCol.AddChild(S.MakeLabel("FORMATION PLOT (HEADING UP)", 10, S.Friendly));
        var plotFrame = new PanelContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        plotFrame.AddThemeStyleboxOverride("panel", S.PanelBox(S.Divider, new Color(0.025f, 0.045f, 0.075f, 0.96f), 4, 4));
        _plotCanvas = new ConvoyPlotCanvas(this) { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        plotFrame.AddChild(_plotCanvas);
        leftCol.AddChild(plotFrame);
        _summaryLbl = S.MakeLabel("RMB road: Road column · RMB drag: Aim formation", 10, S.TextDim);
        _summaryLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        leftCol.AddChild(_summaryLbl);
        body.AddChild(leftCol);

        // Right: Pattern, Spacing, Reorderable Vehicle List, Battery Quick Actions
        var rightCol = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        rightCol.AddThemeConstantOverride("separation", 6);
        body.AddChild(rightCol);

        rightCol.AddChild(S.MakeLabel("FORMATION PATTERN", 10, S.Friendly));
        _patternOpt = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill, FocusMode = FocusModeEnum.None };
        _patternOpt.AddItem("Column (Road Convoy)", (int)ConvoyFormationPattern.Column);
        _patternOpt.AddItem("Line Abreast (Firing Line)", (int)ConvoyFormationPattern.LineAbreast);
        _patternOpt.AddItem("Wedge (Spearhead)", (int)ConvoyFormationPattern.Wedge);
        _patternOpt.AddItem("Echelon Right", (int)ConvoyFormationPattern.EchelonRight);
        _patternOpt.AddItem("Echelon Left", (int)ConvoyFormationPattern.EchelonLeft);
        _patternOpt.AddItem("Tactical Box (2×2)", (int)ConvoyFormationPattern.Box);
        _patternOpt.ItemSelected += idx =>
        {
            if (_syncing) return;
            Pattern = (ConvoyFormationPattern)_patternOpt.GetItemId((int)idx);
            _plotCanvas.QueueRedraw();
            ConfigChanged?.Invoke();
        };
        rightCol.AddChild(_patternOpt);

        var spRow = new HBoxContainer();
        spRow.AddThemeConstantOverride("separation", 6);
        spRow.AddChild(S.MakeLabel("Spacing", 11, S.TextMuted));
        _spacingSlider = new HSlider { MinValue = 12f, MaxValue = 60f, Step = 2f, Value = SpacingMeters, SizeFlagsHorizontal = SizeFlags.ExpandFill, FocusMode = FocusModeEnum.None };
        _spacingSlider.ValueChanged += v =>
        {
            if (_syncing) return;
            SpacingMeters = (float)v;
            _spacingVal.Text = $"{v:0} m";
            _plotCanvas.QueueRedraw();
            ConfigChanged?.Invoke();
        };
        _spacingVal = S.MakeLabel($"{SpacingMeters:0} m", 11, S.RouteCyan);
        _spacingVal.CustomMinimumSize = new Vector2(44, 0);
        _spacingVal.HorizontalAlignment = HorizontalAlignment.Right;
        spRow.AddChild(_spacingSlider);
        spRow.AddChild(_spacingVal);
        rightCol.AddChild(spRow);

        rightCol.AddChild(S.MakeDivider());
        rightCol.AddChild(S.MakeLabel("CONVOY ORDER (LEAD = #1)", 10, S.Friendly));

        var listScroll = new ScrollContainer
        {
            SizeFlagsVertical = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        _orderList = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _orderList.AddThemeConstantOverride("separation", 4);
        listScroll.AddChild(_orderList);
        rightCol.AddChild(listScroll);

        rightCol.AddChild(S.MakeDivider());
        var actRow = new HBoxContainer();
        actRow.AddThemeConstantOverride("separation", 5);
        var btnDeployAll = S.MakeButton("DEPLOY ALL NLU", S.HealthGood, primary: true);
        btnDeployAll.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        btnDeployAll.AddThemeFontSizeOverride("font_size", 10);
        btnDeployAll.Pressed += () =>
        {
            foreach (var v in ConvoyOrder)
                if (v is NmesisVehicle nm && IsInstanceValid(nm)) nm.OrderDeployLauncher();
        };
        var btnStowAll = S.MakeButton("STOW ALL NLU", S.Unknown);
        btnStowAll.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        btnStowAll.AddThemeFontSizeOverride("font_size", 10);
        btnStowAll.Pressed += () =>
        {
            foreach (var v in ConvoyOrder)
                if (v is NmesisVehicle nm && IsInstanceValid(nm)) nm.OrderStowLauncher();
        };
        actRow.AddChild(btnDeployAll);
        actRow.AddChild(btnStowAll);
        rightCol.AddChild(actRow);

        Visible = false;
    }

    public void OpenForVehicles(IReadOnlyList<GroundVehicleBase> vehicles)
    {
        SyncOrderList(vehicles);
        CenterWindow();
        Visible = true;
        MoveToFront();
        RebuildOrderRows();
        _plotCanvas.QueueRedraw();
    }

    /// <summary>Keeps user's custom convoy ordering while syncing with the currently selected vehicles.</summary>
    public List<GroundVehicleBase> GetOrderedVehicles(IReadOnlyList<GroundVehicleBase> selected)
    {
        SyncOrderList(selected);
        var validSet = new HashSet<GroundVehicleBase>(selected.Where(v => v != null && IsInstanceValid(v) && !v.Destroyed));
        var ordered = new List<GroundVehicleBase>();
        foreach (var v in ConvoyOrder)
            if (validSet.Contains(v)) ordered.Add(v);
        return ordered;
    }

    private void SyncOrderList(IReadOnlyList<GroundVehicleBase> vehicles)
    {
        ConvoyOrder.RemoveAll(v => v == null || !IsInstanceValid(v) || v.Destroyed);
        if (vehicles == null) return;
        foreach (var v in vehicles)
        {
            if (v == null || !IsInstanceValid(v) || v.Destroyed) continue;
            if (!ConvoyOrder.Contains(v))
            {
                // Default JLTV-CMD to lead (#1) when first added
                if (v is JltvVehicle) ConvoyOrder.Insert(0, v);
                else ConvoyOrder.Add(v);
            }
        }
    }

    private void CenterWindow()
    {
        Vector2 vp = GetViewport()?.GetVisibleRect().Size ?? new Vector2(1920f, 1080f);
        Position = new Vector2(
            Mathf.Clamp((vp.X - WinWidth) * 0.5f, 16f, Mathf.Max(vp.X - WinWidth - 16f, 16f)),
            Mathf.Clamp((vp.Y - WinHeight) * 0.5f, 16f, Mathf.Max(vp.Y - WinHeight - 16f, 16f)));
    }

    private void RebuildOrderRows()
    {
        foreach (Node ch in _orderList.GetChildren()) ch.QueueFree();
        for (int i = 0; i < ConvoyOrder.Count; i++)
        {
            int idx = i;
            var v = ConvoyOrder[i];
            var rowPanel = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            rowPanel.AddThemeStyleboxOverride("panel", S.PanelBox(v is JltvVehicle ? S.HealthGood : S.Divider, S.PanelBg, 3, 5));

            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 6);
            var num = S.MakeLabel($"#{i + 1}", 11, S.RouteCyan);
            num.CustomMinimumSize = new Vector2(24, 0);
            var name = S.MakeLabel(v.Name, 11, v is JltvVehicle ? S.HealthGood : S.TextPrimary);
            name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            var role = S.MakeLabel(v is JltvVehicle ? "C2" : "NSM", 10, S.TextMuted);

            var up = S.MakeButton("▲", S.Friendly);
            up.CustomMinimumSize = new Vector2(24, 20);
            up.AddThemeFontSizeOverride("font_size", 10);
            up.Disabled = idx == 0;
            up.Pressed += () =>
            {
                if (idx <= 0) return;
                (ConvoyOrder[idx - 1], ConvoyOrder[idx]) = (ConvoyOrder[idx], ConvoyOrder[idx - 1]);
                RebuildOrderRows();
                _plotCanvas.QueueRedraw();
                ConfigChanged?.Invoke();
            };

            var dn = S.MakeButton("▼", S.Friendly);
            dn.CustomMinimumSize = new Vector2(24, 20);
            dn.AddThemeFontSizeOverride("font_size", 10);
            dn.Disabled = idx >= ConvoyOrder.Count - 1;
            dn.Pressed += () =>
            {
                if (idx >= ConvoyOrder.Count - 1) return;
                (ConvoyOrder[idx + 1], ConvoyOrder[idx]) = (ConvoyOrder[idx], ConvoyOrder[idx + 1]);
                RebuildOrderRows();
                _plotCanvas.QueueRedraw();
                ConfigChanged?.Invoke();
            };

            row.AddChild(num); row.AddChild(name); row.AddChild(role); row.AddChild(up); row.AddChild(dn);
            rowPanel.AddChild(row);
            _orderList.AddChild(rowPanel);
        }
    }

    /// <summary>Computes local formation offsets (right = +X, forward = +Y) in meters for <paramref name="count"/> vehicles.</summary>
    public List<Vector2> ComputeLocalOffsets(int count)
    {
        var pts = new List<Vector2>(count);
        float s = SpacingMeters;
        for (int i = 0; i < count; i++)
        {
            switch (Pattern)
            {
                case ConvoyFormationPattern.LineAbreast:
                {
                    float x = (i - (count - 1) * 0.5f) * s;
                    pts.Add(new Vector2(x, 0f));
                    break;
                }
                case ConvoyFormationPattern.Wedge:
                {
                    if (i == 0) pts.Add(Vector2.Zero);
                    else
                    {
                        int rank = (i + 1) / 2;
                        float side = (i % 2 == 1) ? -1f : 1f;
                        pts.Add(new Vector2(side * rank * s * 0.85f, -rank * s * 0.85f));
                    }
                    break;
                }
                case ConvoyFormationPattern.EchelonRight:
                    pts.Add(new Vector2(i * s * 0.78f, -i * s * 0.78f));
                    break;
                case ConvoyFormationPattern.EchelonLeft:
                    pts.Add(new Vector2(-i * s * 0.78f, -i * s * 0.78f));
                    break;
                case ConvoyFormationPattern.Box:
                {
                    int col = i % 2;
                    int row = i / 2;
                    pts.Add(new Vector2((col - 0.5f) * s, -row * s));
                    break;
                }
                default: // Column
                    pts.Add(new Vector2(0f, -i * s));
                    break;
            }
        }
        return pts;
    }

    /// <summary>Projects formation slots into 3D world space anchored at <paramref name="anchorWorld"/> facing <paramref name="headingDeg"/>.</summary>
    public List<(GroundVehicleBase vehicle, Vector3 worldPos)> ComputeWorldFormationSlots(
        Vector3 anchorWorld, float headingDeg, IReadOnlyList<GroundVehicleBase> selected)
    {
        var ordered = GetOrderedVehicles(selected);
        var local = ComputeLocalOffsets(ordered.Count);
        float rad = Mathf.DegToRad(headingDeg);
        Vector3 fwd = new(Mathf.Sin(rad), 0f, -Mathf.Cos(rad));
        Vector3 right = new(Mathf.Cos(rad), 0f, Mathf.Sin(rad));

        var res = new List<(GroundVehicleBase, Vector3)>(ordered.Count);
        for (int i = 0; i < ordered.Count; i++)
        {
            Vector3 p = anchorWorld + right * local[i].X + fwd * local[i].Y;
            float sy = GroundVehicleBase.SampleDriveSurfaceHeight(new Vector2(p.X, p.Z), out _);
            if (sy > -100f) p.Y = sy;
            res.Add((ordered[i], p));
        }
        return res;
    }

    // ---- Top-Down Formation Plot Canvas ----
    private sealed partial class ConvoyPlotCanvas : Control
    {
        private readonly ConvoyLeaderWindow _win;
        public ConvoyPlotCanvas(ConvoyLeaderWindow win) => _win = win;

        public override void _Draw()
        {
            float w = Size.X, h = Size.Y;
            Vector2 c = new(w * 0.5f, h * 0.36f);
            var font = ThemeDB.FallbackFont;
            Color grid = new(0.20f, 0.32f, 0.42f, 0.30f);

            // Subtle tactical range rings
            DrawArc(c, 45f, 0f, Mathf.Tau, 32, grid, 1f, true);
            DrawArc(c, 90f, 0f, Mathf.Tau, 32, grid, 1f, true);
            DrawLine(new Vector2(c.X, 12f), new Vector2(c.X, h - 12f), grid, 1f);
            DrawLine(new Vector2(12f, c.Y), new Vector2(w - 12f, c.Y), grid, 1f);

            // Forward heading arrow
            DrawLine(new Vector2(c.X, 26f), new Vector2(c.X, 10f), S.RouteCyan, 2f);
            DrawPolygon(new[] { new Vector2(c.X, 6f), new Vector2(c.X - 5f, 14f), new Vector2(c.X + 5f, 14f) }, new[] { S.RouteCyan });

            int n = _win.ConvoyOrder.Count;
            if (n == 0) return;
            var offsets = _win.ComputeLocalOffsets(n);

            // Auto-scale so all vehicles fit cleanly in the plot
            float maxExtent = 35f;
            foreach (var o in offsets)
                maxExtent = Mathf.Max(maxExtent, Mathf.Max(Mathf.Abs(o.X), Mathf.Abs(o.Y)) + 16f);
            float scale = Mathf.Min(w * 0.42f, h * 0.52f) / maxExtent;

            for (int i = 0; i < n; i++)
            {
                var v = _win.ConvoyOrder[i];
                Vector2 pt = new(c.X + offsets[i].X * scale, c.Y - offsets[i].Y * scale);
                Color col = v is JltvVehicle ? S.HealthGood : S.Friendly;
                var box = new Rect2(pt - new Vector2(9, 12), new Vector2(18, 24));
                DrawRect(box, new Color(0.05f, 0.10f, 0.14f, 0.92f), true);
                DrawRect(box, col, false, 1.8f);
                DrawString(font, pt + new Vector2(-6, 4), $"#{i + 1}", HorizontalAlignment.Left, -1, 10, col);
                DrawString(font, pt + new Vector2(13, 4), v.Name, HorizontalAlignment.Left, -1, 9, S.TextPrimary);
            }
        }
    }
}
