using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using NavalWargame.Ships;
using NavalWargame.Ships.Readiness;
using NavalWargame.Ships.Vision;
using P = NavalWargame.Ui.Readiness.PestoUiStyle;
using S = NavalWargame.Ui.Tactical.TacticalStyle;

namespace NavalWargame.Ui.Readiness;

/// <summary>
/// Movable MOC-level Fleet Readiness Matrix window:
///   - Top KPI strip (Assigned Units, C1/C2/C3/C4 counts, Active CASREPs)
///   - Filters by class &amp; readiness rating, plus Administrative (PESTO) vs Functional (Mission Area) view toggle
///   - Sortable columns, Primary Limitation column, double-click to inspect Ship Readiness
///   - Selection bar with Locate Unit, Ship Readiness, and View CASREPs
/// </summary>
public partial class FleetReadinessWindow : PanelContainer
{
    public event Action<Ship, int> OpenShipReadinessRequested;
    public event Action<Ship> OpenCasrepManagerRequested;
    public event Action<Ship> LocateShipRequested;
    public event Action Closed;

    public bool MissionAreaView { get; private set; }
    public Ship SelectedShip { get; private set; }

    private Label _kpiAssigned, _kpiC1, _kpiC2, _kpiC3, _kpiC4, _kpiCasreps;
    private OptionButton _classFilter, _ratingFilter;
    private Button _btnViewToggle;
    private Label _reportTimeLbl;
    private HBoxContainer _tableHeaderRow;
    private VBoxContainer _tableRowsHost;
    private Label _selTitleLbl, _selSubLbl, _selCasrepLbl;
    private Button _btnLocate, _btnShipReadiness, _btnViewCasreps;
    private string _sortKey = "UNIT";
    private bool _sortDesc;
    private float _refreshTimer;

    public override void _Ready()
    {
        CustomMinimumSize = new Vector2(960, 560);
        Size = new Vector2(980, 580);
        Position = new Vector2(140, 88);
        MouseFilter = MouseFilterEnum.Stop;
        Theme = S.GetBaseTheme();
        AddThemeStyleboxOverride("panel", S.PanelBox(S.PanelBorder, S.PanelBgDeep, 3, 14));

        BuildUi();
        Visible = false;
    }

    public void Open()
    {
        Visible = true;
        MoveToFront();
        if (IsInsideTree())
        {
            var vp = GetViewportRect().Size;
            if (vp.X > 400f && vp.Y > 300f)
            {
                Position = new Vector2(
                    Mathf.Clamp((vp.X - Size.X) * 0.5f, 16f, Mathf.Max(16f, vp.X - Size.X - 16f)),
                    Mathf.Clamp((vp.Y - Size.Y) * 0.5f, 44f, Mathf.Max(44f, vp.Y - Size.Y - 16f)));
            }
        }
        Refresh();
    }

    public override void _Process(double delta)
    {
        if (!Visible) return;
        _refreshTimer -= (float)delta;
        if (_refreshTimer <= 0f)
        {
            _refreshTimer = 1.25f;
            Refresh();
        }
    }

    private void BuildUi()
    {
        var root = new VBoxContainer();
        root.AddThemeConstantOverride("separation", 10);
        AddChild(root);

        // ---- Title bar
        var titleBar = new HBoxContainer();
        titleBar.AddThemeConstantOverride("separation", 10);
        var titleCol = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        titleCol.AddThemeConstantOverride("separation", 1);
        titleCol.AddChild(S.MakeHeading($"{S.GameShortTitle} / FLEET READINESS", 16, S.TextPrimary, bold: true));
        titleCol.AddChild(S.MakeMonoLabel("MARITIME OPERATIONS CENTER / READINESS REPORTING", 10, S.TextMuted));
        titleBar.AddChild(titleCol);

        var closeBtn = S.MakeNeutralButton("×");
        closeBtn.CustomMinimumSize = new Vector2(28, 24);
        closeBtn.Pressed += () => { Visible = false; Closed?.Invoke(); };
        titleBar.AddChild(closeBtn);
        S.MakeDraggable(this, titleBar);
        root.AddChild(titleBar);

        root.AddChild(S.MakeDivider());

        // ---- KPI Strip
        var kpiRow = new HBoxContainer();
        kpiRow.AddThemeConstantOverride("separation", 8);
        _kpiAssigned = AddKpiCard(kpiRow, "ASSIGNED UNITS", S.TextPrimary);
        _kpiC1 = AddKpiCard(kpiRow, "C1 / FULL", P.RatingC1);
        _kpiC2 = AddKpiCard(kpiRow, "C2 / SUBSTANTIAL", P.RatingC2);
        _kpiC3 = AddKpiCard(kpiRow, "C3 / LIMITED", P.RatingC3);
        _kpiC4 = AddKpiCard(kpiRow, "C4 / SEVERE", P.RatingC4);
        _kpiCasreps = AddKpiCard(kpiRow, "ACTIVE CASREPS", S.CommandCyan);
        root.AddChild(kpiRow);

        // ---- Filter & View Toggle Row
        var filterRow = new HBoxContainer();
        filterRow.AddThemeConstantOverride("separation", 8);

        _classFilter = new OptionButton { CustomMinimumSize = new Vector2(150, 26), FocusMode = FocusModeEnum.None };
        _classFilter.AddItem("ALL CLASSES");
        _classFilter.AddItem("SURFACE COMBATANT");
        _classFilter.AddItem("AMPHIBIOUS");
        _classFilter.AddItem("SUBMARINE");
        _classFilter.AddItem("AUXILIARY");
        _classFilter.ItemSelected += _ => Refresh();
        filterRow.AddChild(_classFilter);

        _ratingFilter = new OptionButton { CustomMinimumSize = new Vector2(150, 26), FocusMode = FocusModeEnum.None };
        _ratingFilter.AddItem("ALL READINESS");
        _ratingFilter.AddItem("C1 ONLY");
        _ratingFilter.AddItem("C2 OR WORSE");
        _ratingFilter.AddItem("C3 / C4 LIMITED");
        _ratingFilter.AddItem("WITH CASREPS");
        _ratingFilter.ItemSelected += _ => Refresh();
        filterRow.AddChild(_ratingFilter);

        _btnViewToggle = S.MakeNeutralButton("VIEW: PESTO (ADMIN)");
        _btnViewToggle.CustomMinimumSize = new Vector2(180, 26);
        _btnViewToggle.Pressed += () =>
        {
            MissionAreaView = !MissionAreaView;
            _btnViewToggle.Text = MissionAreaView ? "VIEW: MISSION AREAS" : "VIEW: PESTO (ADMIN)";
            Refresh();
        };
        filterRow.AddChild(_btnViewToggle);

        var spacer = new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        filterRow.AddChild(spacer);

        _reportTimeLbl = S.MakeMonoLabel("REPORT: 08 DEC / 1400Z", 10, S.TextMuted);
        filterRow.AddChild(_reportTimeLbl);
        root.AddChild(filterRow);

        // ---- Table Header + Scrollable Rows
        var tablePanel = new PanelContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        tablePanel.AddThemeStyleboxOverride("panel", P.CardBox(S.PanelBorder, S.PanelSurface, 8, 8));
        var tableCol = new VBoxContainer();
        tableCol.AddThemeConstantOverride("separation", 4);

        _tableHeaderRow = new HBoxContainer();
        _tableHeaderRow.AddThemeConstantOverride("separation", 6);
        tableCol.AddChild(_tableHeaderRow);
        tableCol.AddChild(S.MakeDivider());

        var scroll = new ScrollContainer
        {
            SizeFlagsVertical = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        _tableRowsHost = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _tableRowsHost.AddThemeConstantOverride("separation", 2);
        scroll.AddChild(_tableRowsHost);
        tableCol.AddChild(scroll);

        tablePanel.AddChild(tableCol);
        root.AddChild(tablePanel);

        // ---- Bottom Selection Footer
        var selPanel = new PanelContainer();
        selPanel.AddThemeStyleboxOverride("panel", P.CardBox(S.PanelBorder, S.PanelHeaderBg, 12, 8));
        var selRow = new HBoxContainer();
        selRow.AddThemeConstantOverride("separation", 12);

        var selInfo = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        selInfo.AddThemeConstantOverride("separation", 2);
        _selTitleLbl = S.MakeMonoLabel("SELECTED UNIT / NONE", 11, S.CommandCyan, medium: true);
        _selSubLbl = S.MakeLabel("Select a unit row to inspect readiness or locate in battlespace.", 12, S.TextPrimary);
        _selCasrepLbl = S.MakeMonoLabel("", 10, S.TextMuted);
        selInfo.AddChild(_selTitleLbl);
        selInfo.AddChild(_selSubLbl);
        selInfo.AddChild(_selCasrepLbl);
        selRow.AddChild(selInfo);

        _btnLocate = S.MakeNeutralButton("LOCATE UNIT");
        _btnLocate.CustomMinimumSize = new Vector2(115, 30);
        _btnLocate.Pressed += () => { if (SelectedShip != null && IsInstanceValid(SelectedShip)) LocateShipRequested?.Invoke(SelectedShip); };
        selRow.AddChild(_btnLocate);

        _btnShipReadiness = S.MakeNeutralButton("SHIP READINESS");
        _btnShipReadiness.CustomMinimumSize = new Vector2(135, 30);
        _btnShipReadiness.AddThemeStyleboxOverride("normal", S.ButtonBox(S.CommandCyan, true));
        _btnShipReadiness.Pressed += () =>
        {
            if (SelectedShip != null && IsInstanceValid(SelectedShip))
                OpenShipReadinessRequested?.Invoke(SelectedShip, ShipReadinessWindow.TabOverview);
        };
        selRow.AddChild(_btnShipReadiness);

        _btnViewCasreps = S.MakeNeutralButton("VIEW CASREPS");
        _btnViewCasreps.CustomMinimumSize = new Vector2(125, 30);
        _btnViewCasreps.Pressed += () =>
        {
            if (SelectedShip != null && IsInstanceValid(SelectedShip))
            {
                if (OpenCasrepManagerRequested != null)
                    OpenCasrepManagerRequested.Invoke(SelectedShip);
                else
                    OpenShipReadinessRequested?.Invoke(SelectedShip, ShipReadinessWindow.TabEquipment);
            }
        };
        selRow.AddChild(_btnViewCasreps);

        selPanel.AddChild(selRow);
        root.AddChild(selPanel);
    }

    private static Label AddKpiCard(HBoxContainer parent, string label, Color valueColor)
    {
        var panel = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        panel.AddThemeStyleboxOverride("panel", P.CardBox(S.PanelBorder, S.PanelSurface, 10, 6));
        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 1);
        var val = S.MakeHeading("00", 20, valueColor, bold: true);
        var cap = S.MakeMonoLabel(label, 9, S.TextMuted);
        col.AddChild(val);
        col.AddChild(cap);
        panel.AddChild(col);
        parent.AddChild(panel);
        return val;
    }

    public void Refresh()
    {
        if (_tableRowsHost == null) return;

        var rules = PestoRules.Load();
        int playerSide = VisionRules.Load().PlayerSide;
        var friendlyShips = Ship.All
            .Where(s => s != null && IsInstanceValid(s) && !s.Sunk && s.Side == playerSide)
            .ToList();

        foreach (var ch in _tableHeaderRow.GetChildren()) ch.QueueFree();
        foreach (var ch in _tableRowsHost.GetChildren()) ch.QueueFree();

        if (!rules.Enabled)
        {
            _kpiAssigned.Text = friendlyShips.Count.ToString("00");
            _kpiC1.Text = "--";
            _kpiC2.Text = "--";
            _kpiC3.Text = "--";
            _kpiC4.Text = "--";
            _kpiCasreps.Text = "--";
            var banner = S.MakeHeading("PESTO DISABLED  —  ENABLE IN F1 TUNING OR SCENARIO RULESET TO VIEW FLEET READINESS", 13, P.RatingNa, bold: true);
            _tableRowsHost.AddChild(banner);
            UpdateSelectionFooter(rules);
            return;
        }

        // Refresh all friendly readiness states
        var rows = new List<(Ship ship, PestoState state)>();
        foreach (var sh in friendlyShips)
        {
            var st = sh.EnsureReadiness();
            st.RefreshFromShip(sh, rules);
            rows.Add((sh, st));
        }

        // KPI counts across all assigned friendly ships
        _kpiAssigned.Text = rows.Count.ToString("00");
        _kpiC1.Text = rows.Count(r => r.state.OverallRating == ReadinessRating.C1).ToString("00");
        _kpiC2.Text = rows.Count(r => r.state.OverallRating == ReadinessRating.C2).ToString("00");
        _kpiC3.Text = rows.Count(r => r.state.OverallRating == ReadinessRating.C3).ToString("00");
        _kpiC4.Text = rows.Count(r => r.state.OverallRating == ReadinessRating.C4).ToString("00");
        _kpiCasreps.Text = rows.Sum(r => r.state.OpenCasrepCount).ToString("00");

        // Apply filters
        int clsIdx = _classFilter.Selected;
        int ratIdx = _ratingFilter.Selected;
        var filtered = rows.Where(r =>
        {
            if (clsIdx == 1 && r.state.Archetype is not (PestoShipArchetype.MajorSurfaceCombatant or PestoShipArchetype.LightCombatant)) return false;
            if (clsIdx == 2 && r.state.Archetype != PestoShipArchetype.Amphibious) return false;
            if (clsIdx == 3 && r.state.Archetype != PestoShipArchetype.Submarine) return false;
            if (clsIdx == 4 && r.state.Archetype != PestoShipArchetype.Auxiliary) return false;

            if (ratIdx == 1 && r.state.OverallRating != ReadinessRating.C1) return false;
            if (ratIdx == 2 && (int)r.state.OverallRating < (int)ReadinessRating.C2) return false;
            if (ratIdx == 3 && (int)r.state.OverallRating < (int)ReadinessRating.C3) return false;
            if (ratIdx == 4 && r.state.OpenCasrepCount == 0) return false;
            return true;
        }).ToList();

        // Sort
        filtered = ApplySort(filtered);

        // Build header row
        AddSortHeader("UNIT", 130);
        AddSortHeader("OVERALL", 74);
        if (!MissionAreaView)
        {
            AddSortHeader("P", 48);
            AddSortHeader("E", 48);
            AddSortHeader("S", 48);
            AddSortHeader("T", 48);
            AddSortHeader("O", 48);
            AddSortHeader("CASREPS", 72);
        }
        else
        {
            AddSortHeader("AW", 58);
            AddSortHeader("SUW", 58);
            AddSortHeader("USW", 58);
            AddSortHeader("EW", 58);
            AddSortHeader("MOB-D", 60);
            AddSortHeader("MOB-E", 60);
        }
        var primHdr = S.MakeMonoLabel("PRIMARY LIMITATION", 10, S.TextMuted, medium: true);
        primHdr.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _tableHeaderRow.AddChild(primHdr);

        if (SelectedShip == null || !IsInstanceValid(SelectedShip) || !filtered.Any(x => x.ship == SelectedShip))
            SelectedShip = filtered.FirstOrDefault().ship;

        foreach (var (ship, st) in filtered)
            _tableRowsHost.AddChild(BuildShipRow(ship, st));

        UpdateSelectionFooter(rules);
    }

    private void AddSortHeader(string key, float width)
    {
        string arrow = _sortKey == key ? (_sortDesc ? " ▾" : " ▴") : "";
        var btn = new Button
        {
            Text = key + arrow,
            Flat = true,
            CustomMinimumSize = new Vector2(width, 22),
            FocusMode = FocusModeEnum.None,
            Alignment = HorizontalAlignment.Left,
        };
        btn.AddThemeColorOverride("font_color", _sortKey == key ? S.CommandCyan : S.TextMuted);
        btn.AddThemeFontSizeOverride("font_size", 10);
        btn.Pressed += () =>
        {
            if (_sortKey == key) _sortDesc = !_sortDesc;
            else { _sortKey = key; _sortDesc = false; }
            Refresh();
        };
        _tableHeaderRow.AddChild(btn);
    }

    private List<(Ship ship, PestoState state)> ApplySort(List<(Ship ship, PestoState state)> list)
    {
        IOrderedEnumerable<(Ship ship, PestoState state)> ordered = _sortKey switch
        {
            "OVERALL" => _sortDesc ? list.OrderByDescending(x => (int)x.state.OverallRating) : list.OrderBy(x => (int)x.state.OverallRating),
            "P" => _sortDesc ? list.OrderByDescending(x => (int)x.state.PillarRatings[PestoPillar.Personnel]) : list.OrderBy(x => (int)x.state.PillarRatings[PestoPillar.Personnel]),
            "E" => _sortDesc ? list.OrderByDescending(x => (int)x.state.PillarRatings[PestoPillar.Equipment]) : list.OrderBy(x => (int)x.state.PillarRatings[PestoPillar.Equipment]),
            "S" => _sortDesc ? list.OrderByDescending(x => (int)x.state.PillarRatings[PestoPillar.Supply]) : list.OrderBy(x => (int)x.state.PillarRatings[PestoPillar.Supply]),
            "T" => _sortDesc ? list.OrderByDescending(x => (int)x.state.PillarRatings[PestoPillar.Training]) : list.OrderBy(x => (int)x.state.PillarRatings[PestoPillar.Training]),
            "O" => _sortDesc ? list.OrderByDescending(x => (int)x.state.PillarRatings[PestoPillar.Ordnance]) : list.OrderBy(x => (int)x.state.PillarRatings[PestoPillar.Ordnance]),
            "CASREPS" => _sortDesc ? list.OrderByDescending(x => x.state.OpenCasrepCount) : list.OrderBy(x => x.state.OpenCasrepCount),
            _ => _sortDesc ? list.OrderByDescending(x => x.state.HullNumber) : list.OrderBy(x => x.state.HullNumber),
        };
        return ordered.ToList();
    }

    private Control BuildShipRow(Ship ship, PestoState st)
    {
        bool selected = ship == SelectedShip;
        var rowPanel = new PanelContainer { CustomMinimumSize = new Vector2(0, 30) };
        rowPanel.AddThemeStyleboxOverride("panel", P.CardBox(
            selected ? S.SelectedBorder : new Color(0, 0, 0, 0),
            selected ? new Color(0.11f, 0.21f, 0.28f, 0.92f) : new Color(0.06f, 0.10f, 0.14f, 0.55f),
            6, 4));

        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 6);

        var unitLbl = S.MakeMonoLabel(st.HullNumber, 11, S.TextPrimary, medium: true);
        unitLbl.CustomMinimumSize = new Vector2(130, 0);
        unitLbl.ClipText = true;
        row.AddChild(unitLbl);

        row.AddChild(RatingCell(st.OverallRating, 74, bold: true));

        if (!MissionAreaView)
        {
            foreach (var p in PestoLabels.AllPillars)
                row.AddChild(RatingCell(st.PillarRatings[p], 48, bold: false));
            var cas = S.MakeMonoLabel(st.OpenCasrepCount.ToString("00"), 11, st.OpenCasrepCount > 0 ? P.RatingC3 : S.TextMuted);
            cas.CustomMinimumSize = new Vector2(72, 0);
            row.AddChild(cas);
        }
        else
        {
            MissionArea[] cols = { MissionArea.Aw, MissionArea.Suw, MissionArea.Usw, MissionArea.Ew, MissionArea.MobD, MissionArea.MobE };
            foreach (var area in cols)
            {
                var ar = st.Areas[area];
                string txt = ar.Applicable ? $"{ar.EffectiveReadiness01 * 100f:0}%" : "—";
                Color c = ar.Applicable ? P.ColorFor(ar.Rating) : P.RatingNa;
                var l = S.MakeMonoLabel(txt, 11, c, medium: ar.Applicable);
                l.CustomMinimumSize = new Vector2(area is MissionArea.MobD or MissionArea.MobE ? 60 : 58, 0);
                row.AddChild(l);
            }
        }

        var lim = S.MakeLabel(st.PrimaryLimitation, 11, st.OverallRating == ReadinessRating.C1 ? S.TextMuted : S.TextPrimary);
        lim.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        lim.ClipText = true;
        row.AddChild(lim);

        rowPanel.AddChild(row);
        rowPanel.GuiInput += ev =>
        {
            if (ev is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Left)
            {
                SelectedShip = ship;
                if (mb.DoubleClick)
                    OpenShipReadinessRequested?.Invoke(ship, ShipReadinessWindow.TabOverview);
                else
                    Refresh();
            }
        };
        return rowPanel;
    }

    private static Label RatingCell(ReadinessRating r, float width, bool bold)
    {
        string text = r == ReadinessRating.NotApplicable ? "—" : r.Code();
        var l = S.MakeMonoLabel(text, 11, P.ColorFor(r), medium: bold);
        l.CustomMinimumSize = new Vector2(width, 0);
        return l;
    }

    private void UpdateSelectionFooter(PestoRules rules)
    {
        bool valid = rules.Enabled && SelectedShip != null && IsInstanceValid(SelectedShip);
        _btnLocate.Disabled = !valid;
        _btnShipReadiness.Disabled = !valid;
        _btnViewCasreps.Disabled = !valid;

        if (!valid)
        {
            _selTitleLbl.Text = "SELECTED UNIT / NONE";
            _selSubLbl.Text = rules.Enabled ? "No assigned friendly units in battlespace." : "PESTO readiness reporting is disabled.";
            _selCasrepLbl.Text = "";
            return;
        }

        var st = SelectedShip.EnsureReadiness();
        _selTitleLbl.Text = $"SELECTED UNIT / {st.HullNumber}  ({st.ShipName})";
        _selSubLbl.Text = $"{st.OverallRating.Descriptor()}  —  {st.PrimaryLimitation}";
        int c4 = st.CountOpenByCategory(CasrepCategory.Cat4);
        int c3 = st.CountOpenByCategory(CasrepCategory.Cat3);
        int c2 = st.CountOpenByCategory(CasrepCategory.Cat2);
        int aw = st.CountAwaitingParts();
        _selCasrepLbl.Text = $"{c4} CAT 4 · {c3} CAT 3 · {c2} CAT 2 · {aw} AWAITING PARTS";
    }
}
