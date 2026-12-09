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
/// Movable MOC Theater-Wide Material Casualty Register (CASREP Management Window):
///   - Top KPI strip: Open Reports, Cat 4, Cat 3, Cat 2, Awaiting Parts
///   - Filter by status / unit and sort by Category, Unit, or Status
///   - Detail pane displaying explicit overall Mission Impact, required material, onboard stock,
///     repair progress, Prioritize/Defer/Resume controls, and Source Parts logistics dispatch
/// </summary>
public partial class CasrepManagementWindow : PanelContainer
{
    public event Action<Ship, int> OpenShipReadinessRequested;
    public event Action<Ship> LocateShipRequested;
    public event Action Closed;

    public Ship SelectedShip { get; private set; }
    public CasrepRecord SelectedCasrep { get; private set; }

    private Label _kpiOpen, _kpiCat4, _kpiCat3, _kpiCat2, _kpiAwaiting;
    private OptionButton _statusFilter, _sortSelect;
    private VBoxContainer _listHost;
    private VBoxContainer _detailHost;
    private bool _showSourcesDrawer;
    private float _refreshTimer;

    public override void _Ready()
    {
        CustomMinimumSize = new Vector2(960, 580);
        Size = new Vector2(980, 600);
        Position = new Vector2(150, 82);
        MouseFilter = MouseFilterEnum.Stop;
        Theme = S.GetBaseTheme();
        AddThemeStyleboxOverride("panel", S.PanelBox(S.PanelBorder, S.PanelBgDeep, 3, 14));

        BuildUi();
        Visible = false;
    }

    public void Open(Ship focusShip = null, CasrepRecord focusCasrep = null)
    {
        if (focusShip != null) SelectedShip = focusShip;
        if (focusCasrep != null) SelectedCasrep = focusCasrep;
        _showSourcesDrawer = false;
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
            _refreshTimer = 1.0f;
            Refresh();
        }
    }

    private void BuildUi()
    {
        var root = new VBoxContainer();
        root.AddThemeConstantOverride("separation", 10);
        AddChild(root);

        // ---- Header
        var titleBar = new HBoxContainer();
        titleBar.AddThemeConstantOverride("separation", 10);
        var titleCol = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        titleCol.AddThemeConstantOverride("separation", 1);
        titleCol.AddChild(S.MakeHeading($"{S.GameShortTitle} / CASREP MANAGEMENT", 16, S.TextPrimary, bold: true));
        titleCol.AddChild(S.MakeMonoLabel("THEATER MATERIAL CASUALTY REGISTER", 10, S.TextMuted));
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
        _kpiOpen = AddKpi(kpiRow, "OPEN REPORTS", S.TextPrimary);
        _kpiCat4 = AddKpi(kpiRow, "CAT 4", P.RatingC4);
        _kpiCat3 = AddKpi(kpiRow, "CAT 3", P.RatingC3);
        _kpiCat2 = AddKpi(kpiRow, "CAT 2", P.RatingC2);
        _kpiAwaiting = AddKpi(kpiRow, "AWAITING PARTS", P.RatingC3);
        root.AddChild(kpiRow);

        // ---- Filter / Sort Bar
        var filtRow = new HBoxContainer();
        filtRow.AddThemeConstantOverride("separation", 8);

        _statusFilter = new OptionButton { CustomMinimumSize = new Vector2(180, 26), FocusMode = FocusModeEnum.None };
        _statusFilter.AddItem("OPEN REPORTS");
        _statusFilter.AddItem("AWAITING PARTS");
        _statusFilter.AddItem("REPAIR IN PROGRESS");
        _statusFilter.AddItem("PORT REQUIRED");
        _statusFilter.AddItem("ALL (INCL. RESTORED)");
        _statusFilter.ItemSelected += _ => Refresh();
        filtRow.AddChild(_statusFilter);

        _sortSelect = new OptionButton { CustomMinimumSize = new Vector2(165, 26), FocusMode = FocusModeEnum.None };
        _sortSelect.AddItem("SORT: CATEGORY");
        _sortSelect.AddItem("SORT: UNIT");
        _sortSelect.AddItem("SORT: STATUS");
        _sortSelect.ItemSelected += _ => Refresh();
        filtRow.AddChild(_sortSelect);

        root.AddChild(filtRow);

        // ---- Split Body: Left Register Table, Right Detail Pane
        var split = new HBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        split.AddThemeConstantOverride("separation", 12);

        var leftPanel = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsStretchRatio = 1.25f };
        leftPanel.AddThemeStyleboxOverride("panel", P.CardBox(S.PanelBorder, S.PanelSurface, 8, 8));
        var leftCol = new VBoxContainer();
        leftCol.AddThemeConstantOverride("separation", 4);

        var hdr = new HBoxContainer();
        hdr.AddThemeConstantOverride("separation", 6);
        hdr.AddChild(FixedMono("CAT", 54, S.TextMuted));
        hdr.AddChild(FixedMono("UNIT", 90, S.TextMuted));
        var casH = S.MakeMonoLabel("CASUALTY", 10, S.TextMuted, medium: true);
        casH.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        hdr.AddChild(casH);
        hdr.AddChild(FixedMono("STATUS", 125, S.TextMuted));
        leftCol.AddChild(hdr);
        leftCol.AddChild(S.MakeDivider());

        var scroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        _listHost = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _listHost.AddThemeConstantOverride("separation", 2);
        scroll.AddChild(_listHost);
        leftCol.AddChild(scroll);
        leftPanel.AddChild(leftCol);
        split.AddChild(leftPanel);

        var rightPanel = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsStretchRatio = 0.95f };
        rightPanel.AddThemeStyleboxOverride("panel", P.CardBox(S.PanelBorder, S.PanelSurface, 12, 10));
        var rScroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        _detailHost = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _detailHost.AddThemeConstantOverride("separation", 8);
        rScroll.AddChild(_detailHost);
        rightPanel.AddChild(rScroll);
        split.AddChild(rightPanel);

        root.AddChild(split);
    }

    private static Label AddKpi(HBoxContainer parent, string caption, Color color)
    {
        var panel = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        panel.AddThemeStyleboxOverride("panel", P.CardBox(S.PanelBorder, S.PanelSurface, 10, 6));
        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 1);
        var val = S.MakeHeading("00", 20, color, bold: true);
        col.AddChild(val);
        col.AddChild(S.MakeMonoLabel(caption, 9, S.TextMuted));
        panel.AddChild(col);
        parent.AddChild(panel);
        return val;
    }

    public void Refresh()
    {
        if (_listHost == null || _detailHost == null) return;

        foreach (var ch in _listHost.GetChildren()) ch.QueueFree();
        foreach (var ch in _detailHost.GetChildren()) ch.QueueFree();

        var rules = PestoRules.Load();
        if (!rules.Enabled)
        {
            _kpiOpen.Text = "--"; _kpiCat4.Text = "--"; _kpiCat3.Text = "--"; _kpiCat2.Text = "--"; _kpiAwaiting.Text = "--";
            _listHost.AddChild(S.MakeHeading("PESTO DISABLED — ENABLE IN F1 TUNING OR SCENARIO RULESET", 12, P.RatingNa, bold: true));
            return;
        }

        int playerSide = VisionRules.Load().PlayerSide;
        var entries = new List<(Ship ship, PestoState state, CasrepRecord casrep)>();
        foreach (var sh in Ship.All)
        {
            if (sh == null || !IsInstanceValid(sh) || sh.Sunk || sh.Side != playerSide) continue;
            var st = sh.EnsureReadiness();
            st.RefreshFromShip(sh, rules);
            foreach (var c in st.Casreps)
                entries.Add((sh, st, c));
        }

        var openAll = entries.Where(e => e.casrep.IsOpen).ToList();
        _kpiOpen.Text = openAll.Count.ToString("00");
        _kpiCat4.Text = openAll.Count(e => e.casrep.Category == CasrepCategory.Cat4).ToString("00");
        _kpiCat3.Text = openAll.Count(e => e.casrep.Category == CasrepCategory.Cat3).ToString("00");
        _kpiCat2.Text = openAll.Count(e => e.casrep.Category == CasrepCategory.Cat2).ToString("00");
        _kpiAwaiting.Text = openAll.Count(e => e.casrep.Status == CasrepRepairStatus.AwaitingParts).ToString("00");

        int fIdx = _statusFilter.Selected;
        var filtered = entries.Where(e => fIdx switch
        {
            0 => e.casrep.IsOpen,
            1 => e.casrep.IsOpen && e.casrep.Status == CasrepRepairStatus.AwaitingParts,
            2 => e.casrep.IsOpen && e.casrep.Status == CasrepRepairStatus.RepairInProgress,
            3 => e.casrep.IsOpen && e.casrep.Status == CasrepRepairStatus.PortRequired,
            _ => true,
        }).ToList();

        filtered = _sortSelect.Selected switch
        {
            1 => filtered.OrderBy(e => e.state.HullNumber).ThenByDescending(e => (int)e.casrep.Category).ToList(),
            2 => filtered.OrderBy(e => (int)e.casrep.Status).ThenByDescending(e => (int)e.casrep.Category).ToList(),
            _ => filtered.OrderByDescending(e => (int)e.casrep.Category).ThenBy(e => e.state.HullNumber).ToList(),
        };

        if (SelectedCasrep == null || !filtered.Any(e => ReferenceEquals(e.casrep, SelectedCasrep)))
        {
            var first = filtered.FirstOrDefault();
            SelectedShip = first.ship;
            SelectedCasrep = first.casrep;
            _showSourcesDrawer = false;
        }

        if (filtered.Count == 0)
        {
            _listHost.AddChild(S.MakeLabel("No CASREPs matching current filter.", 12, P.RatingC1));
        }
        else
        {
            foreach (var item in filtered)
                _listHost.AddChild(BuildRow(item.ship, item.state, item.casrep));
        }

        BuildDetailPane();
    }

    private Control BuildRow(Ship ship, PestoState st, CasrepRecord c)
    {
        bool sel = ReferenceEquals(c, SelectedCasrep);
        var panel = new PanelContainer { CustomMinimumSize = new Vector2(0, 30) };
        panel.AddThemeStyleboxOverride("panel", P.CardBox(
            sel ? S.SelectedBorder : new Color(0, 0, 0, 0),
            sel ? new Color(0.11f, 0.21f, 0.28f, 0.92f) : new Color(0.06f, 0.10f, 0.14f, 0.55f),
            6, 4));

        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 6);
        row.AddChild(FixedMono(c.Category.Code(), 54, P.ColorFor(c.Category)));
        row.AddChild(FixedMono(st.HullNumber, 90, S.TextPrimary));
        string titleTxt = c.Prioritized ? $"★ {c.Title}" : c.Title;
        var casLbl = S.MakeLabel(titleTxt, 11, S.TextPrimary);
        casLbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        casLbl.ClipText = true;
        row.AddChild(casLbl);
        row.AddChild(FixedMono(c.Status.Label(), 125, P.ColorFor(c.Status)));
        panel.AddChild(row);

        panel.GuiInput += ev =>
        {
            if (ev is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Left)
            {
                SelectedShip = ship;
                SelectedCasrep = c;
                _showSourcesDrawer = false;
                if (mb.DoubleClick)
                    OpenShipReadinessRequested?.Invoke(ship, ShipReadinessWindow.TabEquipment);
                else
                    Refresh();
            }
        };
        return panel;
    }

    private void BuildDetailPane()
    {
        if (SelectedShip == null || !IsInstanceValid(SelectedShip) || SelectedCasrep == null)
        {
            var emptyLbl = S.MakeLabel("Select a CASREP from the register to view details, mission impact, and logistics options.", 12, S.TextMuted);
            emptyLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            _detailHost.AddChild(emptyLbl);
            return;
        }

        var st = SelectedShip.EnsureReadiness();
        var c = SelectedCasrep;
        Color catCol = P.ColorFor(c.Category);

        _detailHost.AddChild(S.MakeMonoLabel($"CASREP DETAIL / {c.Id}", 10, S.CommandCyan, medium: true));
        _detailHost.AddChild(S.MakeMonoLabel($"{c.Category.Code()}  /  {st.HullNumber}  ({st.ShipName})", 11, catCol, medium: true));
        _detailHost.AddChild(S.MakeHeading(c.Title, 17, S.TextPrimary, bold: true));

        // Explicit overall Mission Impact card (user refinement)
        var impactCard = new PanelContainer();
        impactCard.AddThemeStyleboxOverride("panel", P.CardBox(catCol with { A = 0.7f }, S.PanelBgDeep, 10, 8));
        var impCol = new VBoxContainer();
        impCol.AddThemeConstantOverride("separation", 3);
        impCol.AddChild(S.MakeMonoLabel($"OVERALL MISSION IMPACT  ·  {c.OverallRatingDeltaText}", 10, catCol, medium: true));
        impCol.AddChild(S.MakeMonoLabel(c.AreaReadinessDeltaText, 11, S.TextPrimary, medium: true));
        var tacLbl = S.MakeLabel(c.TacticalEffectSummary, 11, S.TextMuted);
        tacLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        impCol.AddChild(tacLbl);
        impactCard.AddChild(impCol);
        _detailHost.AddChild(impactCard);

        // Metadata table
        AddKv("MISSION AREA", $"{c.PrimaryArea.Code()} ({c.PrimaryArea.DisplayName()})");
        AddKv("ORIGIN", c.Origin);
        AddKv("REPAIR CAPABILITY", c.RepairCapability);
        AddKv("REQUIRED MATERIAL", c.RequiredMaterial);
        AddKv("ONBOARD STOCK", $"{c.PartsOnHand} of {c.PartsRequired} required");
        string estText = c.Status == CasrepRepairStatus.Restored ? "RESTORED"
            : c.Status == CasrepRepairStatus.AwaitingParts ? (c.PartsRequisitioned ? $"Requisitioned ({c.RequisitionSource})" : "Pending part delivery")
            : c.Status == CasrepRepairStatus.PortRequired ? "Friendly Shipyard required"
            : $"{c.RepairProgress01 * 100f:0}% complete (~{Mathf.Max(0.1f, c.EstRestorationHours * (1f - c.RepairProgress01)):0.0}h rem)";
        AddKv("EST. RESTORATION", estText);

        // Status banner
        string bannerText = c.Status switch
        {
            CasrepRepairStatus.AwaitingParts => "REPAIR BLOCKED — MATERIAL UNAVAILABLE",
            CasrepRepairStatus.PortRequired => "PORT / SHIPYARD AVAILABILITY REQUIRED",
            CasrepRepairStatus.RepairInProgress => c.Prioritized ? "★ PRIORITY SHIP'S FORCE REPAIR IN PROGRESS" : "SHIP'S FORCE REPAIR IN PROGRESS",
            CasrepRepairStatus.Deferred => "REPAIR DEFERRED BY COMMANDER",
            _ => "EQUIPMENT RESTORED — CASREP CLOSED",
        };
        var banner = new PanelContainer();
        Color stCol = P.ColorFor(c.Status);
        banner.AddThemeStyleboxOverride("panel", P.CardBox(stCol, new Color(stCol.R * 0.14f, stCol.G * 0.14f, stCol.B * 0.14f, 0.9f), 8, 6));
        var bLbl = S.MakeMonoLabel(bannerText, 10, stCol, medium: true);
        bLbl.HorizontalAlignment = HorizontalAlignment.Center;
        banner.AddChild(bLbl);
        _detailHost.AddChild(banner);

        // Repair Prioritization Controls
        if (c.IsOpen)
        {
            var prioRow = new HBoxContainer();
            prioRow.AddThemeConstantOverride("separation", 6);
            if (!c.Prioritized && c.Status is CasrepRepairStatus.RepairInProgress or CasrepRepairStatus.AwaitingParts or CasrepRepairStatus.Deferred)
            {
                var btnPrio = S.MakeNeutralButton("PRIORITIZE REPAIR");
                btnPrio.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                btnPrio.Pressed += () => { st.PrioritizeCasrep(c.Id); Refresh(); };
                prioRow.AddChild(btnPrio);
            }
            if (c.Status == CasrepRepairStatus.RepairInProgress)
            {
                var btnDef = S.MakeNeutralButton("DEFER");
                btnDef.CustomMinimumSize = new Vector2(85, 28);
                btnDef.Pressed += () => { st.DeferCasrep(c.Id); Refresh(); };
                prioRow.AddChild(btnDef);
            }
            else if (c.Status == CasrepRepairStatus.Deferred)
            {
                var btnRes = S.MakeNeutralButton("RESUME REPAIR");
                btnRes.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                btnRes.Pressed += () => { st.ResumeCasrep(c.Id); Refresh(); };
                prioRow.AddChild(btnRes);
            }
            if (prioRow.GetChildCount() > 0)
                _detailHost.AddChild(prioRow);
        }

        // Primary Action Row: SOURCE PARTS + LOCATE UNIT + SHIP READINESS
        var actRow = new HBoxContainer();
        actRow.AddThemeConstantOverride("separation", 6);
        if (c.IsOpen && c.Status is CasrepRepairStatus.AwaitingParts or CasrepRepairStatus.PortRequired)
        {
            var btnSrc = S.MakeNeutralButton(_showSourcesDrawer ? "HIDE SOURCES" : "SOURCE PARTS");
            btnSrc.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            btnSrc.AddThemeStyleboxOverride("normal", S.ButtonBox(S.CommandCyan, true));
            btnSrc.Pressed += () => { _showSourcesDrawer = !_showSourcesDrawer; Refresh(); };
            actRow.AddChild(btnSrc);
        }
        var btnLoc = S.MakeNeutralButton("LOCATE UNIT");
        btnLoc.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        btnLoc.Pressed += () => LocateShipRequested?.Invoke(SelectedShip);
        actRow.AddChild(btnLoc);

        var btnUnit = S.MakeNeutralButton("SHIP READINESS");
        btnUnit.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        btnUnit.Pressed += () => OpenShipReadinessRequested?.Invoke(SelectedShip, ShipReadinessWindow.TabEquipment);
        actRow.AddChild(btnUnit);
        _detailHost.AddChild(actRow);

        // Inline Theater Logistics Source Drawer
        if (_showSourcesDrawer && c.IsOpen)
        {
            var srcBox = new PanelContainer();
            srcBox.AddThemeStyleboxOverride("panel", P.CardBox(S.CommandCyan, S.PanelBgDeep, 8, 8));
            var scol = new VBoxContainer();
            scol.AddThemeConstantOverride("separation", 5);
            scol.AddChild(S.MakeMonoLabel("AVAILABLE THEATER LOGISTICS SOURCES", 10, S.CommandCyan, medium: true));

            var sources = PestoState.FindPartsSources(SelectedShip, c);
            if (sources.Count == 0)
            {
                var noSrcLbl = S.MakeLabel("No operational friendly CLF ships or Piers/Shipyards available in theater.", 11, P.RatingC4);
                noSrcLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                scol.AddChild(noSrcLbl);
            }
            else
            {
                foreach (var src in sources.Take(4))
                {
                    var srow = new HBoxContainer();
                    srow.AddThemeConstantOverride("separation", 6);
                    var slbl = S.MakeLabel($"{src.Name} · {src.Kind} ({src.DistanceNm:0.1} nm)", 11, S.TextPrimary);
                    slbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                    srow.AddChild(slbl);

                    var captured = src;
                    var goBtn = S.MakeNeutralButton(captured.Clf != null ? "DISPATCH UNREP" : "ROUTE TO PORT");
                    goBtn.CustomMinimumSize = new Vector2(115, 24);
                    goBtn.Pressed += () =>
                    {
                        st.RequisitionParts(c.Id, captured.Name);
                        if (captured.Clf != null && SelectedShip.Unrep != null)
                            SelectedShip.Unrep.BeginUnrep(captured.Clf);
                        else if (captured.Site != null && SelectedShip.Unrep != null)
                        {
                            SelectedShip.Unrep.DockTargetSite = captured.Site;
                            SelectedShip.MoveWaypoints.Clear();
                            SelectedShip.MoveWaypoints.Add(new Vector3(captured.Site.DockPos.X, 0f, captured.Site.DockPos.Y));
                        }
                        Refresh();
                    };
                    srow.AddChild(goBtn);
                    scol.AddChild(srow);
                }
            }
            srcBox.AddChild(scol);
            _detailHost.AddChild(srcBox);
        }
    }

    private void AddKv(string key, string value)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 8);
        var k = S.MakeMonoLabel(key, 10, S.TextMuted);
        k.CustomMinimumSize = new Vector2(130, 0);
        var v = S.MakeMonoLabel(value, 10, S.TextPrimary, medium: true);
        v.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        v.HorizontalAlignment = HorizontalAlignment.Right;
        row.AddChild(k);
        row.AddChild(v);
        _detailHost.AddChild(row);
    }

    private static Label FixedMono(string text, float minW, Color color)
    {
        var l = S.MakeMonoLabel(text, 10, color, medium: true);
        l.CustomMinimumSize = new Vector2(minW, 0);
        return l;
    }
}
