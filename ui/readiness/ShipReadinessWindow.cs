using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using NavalWargame.Ships;
using NavalWargame.Ships.Readiness;
using P = NavalWargame.Ui.Readiness.PestoUiStyle;
using S = NavalWargame.Ui.Tactical.TacticalStyle;

namespace NavalWargame.Ui.Readiness;

/// <summary>
/// Movable CWC Unit Readiness Window for a single ship:
///   - Header with procedural warship silhouette, hull/class, and Overall Readiness C-rating + trend
///   - Overview + 5 dedicated PESTO tabs (Personnel, Equipment, Supply, Training, Ordnance) with PESTO icons
///   - Three-layer Mission Area breakdown (Training Proficiency vs Current Capability vs Effective Readiness)
///   - Active CASREPs displaying explicit overall Mission Impact alongside subsystem symptom and repair status
/// </summary>
public partial class ShipReadinessWindow : PanelContainer
{
    public const int TabOverview = 0;
    public const int TabPersonnel = 1;
    public const int TabEquipment = 2;
    public const int TabSupply = 3;
    public const int TabTraining = 4;
    public const int TabOrdnance = 5;
    public const int TabHistory = 6;

    public Ship TargetShip { get; private set; }
    public int ActiveTab { get; private set; } = TabOverview;
    public MissionArea? SelectedBreakdownArea { get; private set; }

    public event Action Closed;

    private Label _subHeaderLbl;
    private P.ShipSilhouetteControl _silhouette;
    private Label _shipNameLbl, _shipClassLbl, _shipDescLbl;
    private Label _overallRatingLbl, _overallDeltaLbl;
    private readonly Button[] _tabButtons = new Button[7];
    private VBoxContainer _bodyHost;
    private Label _footerLeftLbl;
    private float _refreshTimer;

    public override void _Ready()
    {
        CustomMinimumSize = new Vector2(880, 610);
        Size = new Vector2(900, 630);
        Position = new Vector2(180, 74);
        MouseFilter = MouseFilterEnum.Stop;
        Theme = S.GetBaseTheme();
        AddThemeStyleboxOverride("panel", S.PanelBox(S.PanelBorder, S.PanelBgDeep, 3, 14));

        BuildChrome();
        Visible = false;
    }

    public void OpenForShip(Ship ship, int initialTab = TabOverview)
    {
        TargetShip = ship;
        ActiveTab = Mathf.Clamp(initialTab, TabOverview, TabHistory);
        SelectedBreakdownArea = null;
        Visible = true;
        MoveToFront();
        CenterIfOffscreen();
        Refresh();
    }

    public void SelectTab(int tabIndex)
    {
        ActiveTab = Mathf.Clamp(tabIndex, TabOverview, TabHistory);
        Refresh();
    }

    public override void _Process(double delta)
    {
        if (!Visible) return;
        if (TargetShip == null || !IsInstanceValid(TargetShip))
        {
            Visible = false;
            return;
        }
        _refreshTimer -= (float)delta;
        if (_refreshTimer <= 0f)
        {
            _refreshTimer = 1.0f;
            Refresh();
        }
    }

    private void CenterIfOffscreen()
    {
        if (!IsInsideTree()) return;
        var vp = GetViewportRect().Size;
        if (vp.X < 400f || vp.Y < 300f) return;
        float x = Mathf.Clamp((vp.X - Size.X) * 0.5f, 16f, Mathf.Max(16f, vp.X - Size.X - 16f));
        float y = Mathf.Clamp((vp.Y - Size.Y) * 0.5f, 44f, Mathf.Max(44f, vp.Y - Size.Y - 16f));
        Position = new Vector2(x, y);
    }

    private void BuildChrome()
    {
        var root = new VBoxContainer();
        root.AddThemeConstantOverride("separation", 10);
        AddChild(root);

        // ---- Top Title Bar (draggable)
        var titleBar = new HBoxContainer();
        titleBar.AddThemeConstantOverride("separation", 10);
        var titleCol = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        titleCol.AddThemeConstantOverride("separation", 1);
        titleCol.AddChild(S.MakeHeading($"{S.GameShortTitle} / OWN SHIP CONSOLE", 15, S.TextPrimary, bold: true));
        _subHeaderLbl = S.MakeMonoLabel("UNIT READINESS / --", 10, S.TextMuted);
        titleCol.AddChild(_subHeaderLbl);
        titleBar.AddChild(titleCol);

        var closeBtn = S.MakeNeutralButton("×");
        closeBtn.CustomMinimumSize = new Vector2(28, 24);
        closeBtn.Pressed += () => { Visible = false; Closed?.Invoke(); };
        titleBar.AddChild(closeBtn);
        S.MakeDraggable(this, titleBar);
        root.AddChild(titleBar);

        root.AddChild(S.MakeDivider());

        // ---- Ship Identity + Silhouette + Overall C-Rating Header
        var heroPanel = new PanelContainer();
        heroPanel.AddThemeStyleboxOverride("panel", P.CardBox(S.PanelBorder, S.PanelSurface, 12, 10));
        var heroRow = new HBoxContainer();
        heroRow.AddThemeConstantOverride("separation", 16);

        _silhouette = new P.ShipSilhouetteControl();
        heroRow.AddChild(_silhouette);

        var idCol = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, Alignment = BoxContainer.AlignmentMode.Center };
        idCol.AddThemeConstantOverride("separation", 2);
        _shipNameLbl = S.MakeHeading("DDG-00", 20, S.TextPrimary, bold: true);
        _shipClassLbl = S.MakeMonoLabel("GUIDED MISSILE DESTROYER", 11, S.TextMuted);
        _shipDescLbl = S.MakeMonoLabel("FULL MISSION READINESS", 11, P.RatingC1, medium: true);
        idCol.AddChild(_shipNameLbl);
        idCol.AddChild(_shipClassLbl);
        idCol.AddChild(_shipDescLbl);
        heroRow.AddChild(idCol);

        var ovCol = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        ovCol.AddThemeConstantOverride("separation", 2);
        var ovTag = S.MakeMonoLabel("OVERALL READINESS", 10, S.TextMuted);
        ovTag.HorizontalAlignment = HorizontalAlignment.Right;
        ovCol.AddChild(ovTag);

        var ovValRow = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.End };
        ovValRow.AddThemeConstantOverride("separation", 8);
        _overallRatingLbl = S.MakeHeading("C1", 28, P.RatingC1, bold: true);
        _overallDeltaLbl = S.MakeMonoLabel("", 11, S.TextMuted);
        ovValRow.AddChild(_overallRatingLbl);
        ovValRow.AddChild(_overallDeltaLbl);
        ovCol.AddChild(ovValRow);
        heroRow.AddChild(ovCol);

        heroPanel.AddChild(heroRow);
        root.AddChild(heroPanel);

        // ---- Tab Strip (Overview + P E S T O with icons + History/Forecast)
        var tabRow = new HBoxContainer();
        tabRow.AddThemeConstantOverride("separation", 4);
        string[] tabLabels = { "OVERVIEW", "PERSONNEL", "EQUIPMENT", "SUPPLY", "TRAINING", "ORDNANCE", "HISTORY" };
        for (int i = 0; i < 7; i++)
        {
            int idx = i;
            var btn = new Button
            {
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                CustomMinimumSize = new Vector2(0, 30),
                FocusMode = FocusModeEnum.None,
            };
            var h = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center, MouseFilter = MouseFilterEnum.Ignore };
            h.SetAnchorsPreset(LayoutPreset.FullRect);
            h.AddThemeConstantOverride("separation", 5);
            if (idx >= 1 && idx <= 5)
                h.AddChild(new P.PestoIconControl((PestoPillar)(idx - 1), 13f, S.CommandCyan));
            var lbl = S.MakeMonoLabel(tabLabels[idx], 10, S.TextPrimary, medium: true);
            lbl.MouseFilter = MouseFilterEnum.Ignore;
            h.AddChild(lbl);
            btn.AddChild(h);
            btn.Pressed += () => SelectTab(idx);
            _tabButtons[idx] = btn;
            tabRow.AddChild(btn);
        }
        root.AddChild(tabRow);

        // ---- Scrollable Body
        var scroll = new ScrollContainer
        {
            SizeFlagsVertical = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        _bodyHost = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _bodyHost.AddThemeConstantOverride("separation", 10);
        scroll.AddChild(_bodyHost);
        root.AddChild(scroll);

        // ---- Footer
        root.AddChild(S.MakeDivider());
        var foot = new HBoxContainer();
        _footerLeftLbl = S.MakeMonoLabel("REPORT 1400Z / 0 READINESS LIMITATIONS / 0 OPEN CASREPS", 10, S.TextMuted);
        _footerLeftLbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        foot.AddChild(_footerLeftLbl);
        var histBtn = new Button { Text = "READINESS HISTORY ›", Flat = true, FocusMode = FocusModeEnum.None };
        histBtn.AddThemeFontSizeOverride("font_size", 10);
        histBtn.AddThemeColorOverride("font_color", S.CommandCyan);
        histBtn.Pressed += () => SelectTab(TabHistory);
        foot.AddChild(histBtn);
        root.AddChild(foot);
    }

    public void Refresh()
    {
        if (TargetShip == null || !IsInstanceValid(TargetShip) || _bodyHost == null) return;

        var rules = PestoRules.Load();
        var state = TargetShip.EnsureReadiness();
        state.RefreshFromShip(TargetShip, rules);

        _subHeaderLbl.Text = $"UNIT READINESS / {state.HullNumber}";
        _silhouette.Archetype = state.Archetype;
        _silhouette.QueueRedraw();
        _shipNameLbl.Text = state.ShipName;
        _shipClassLbl.Text = state.ClassLabel;

        // Style tabs
        for (int i = 0; i < _tabButtons.Length; i++)
        {
            bool active = i == ActiveTab;
            _tabButtons[i].AddThemeStyleboxOverride("normal", S.ButtonBox(active ? S.CommandCyan : S.StructuralSteel, active));
            _tabButtons[i].AddThemeStyleboxOverride("hover", S.ButtonBox(S.CommandCyan, active));
        }

        foreach (var ch in _bodyHost.GetChildren()) ch.QueueFree();

        if (!rules.Enabled)
        {
            _shipDescLbl.Text = "PESTO READINESS REPORTING DISABLED";
            _shipDescLbl.AddThemeColorOverride("font_color", P.RatingNa);
            _overallRatingLbl.Text = "OFF";
            _overallRatingLbl.AddThemeColorOverride("font_color", P.RatingNa);
            _overallDeltaLbl.Text = "";
            _footerLeftLbl.Text = "PESTO DISABLED  ·  ENABLE IN F1 TUNING OR SCENARIO RULESET";

            var disabledPanel = new PanelContainer();
            disabledPanel.AddThemeStyleboxOverride("panel", P.CardBox(S.StructuralSteel, S.PanelSurface, 16, 16));
            var col = new VBoxContainer();
            col.AddThemeConstantOverride("separation", 6);
            col.AddChild(S.MakeHeading("PESTO DISABLED", 16, P.RatingNa, bold: true));
            var msg = S.MakeLabel(
                "PESTO readiness reporting and CASREP degradation are currently turned off. " +
                "All ships operate at nominal baseline capability. Enable PESTO in the F1 Tuning screen " +
                "or scenario ruleset to activate live P/E/S/T/O ratings, mission-area performance scaling, and CASREPs.",
                12, S.TextMuted);
            msg.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            col.AddChild(msg);
            disabledPanel.AddChild(col);
            _bodyHost.AddChild(disabledPanel);
            return;
        }

        Color ovCol = P.ColorFor(state.OverallRating);
        _shipDescLbl.Text = state.OverallRating.Descriptor();
        _shipDescLbl.AddThemeColorOverride("font_color", ovCol);
        _overallRatingLbl.Text = state.OverallRating.Code();
        _overallRatingLbl.AddThemeColorOverride("font_color", ovCol);
        if (state.PreviousOverallRating != state.OverallRating && state.PreviousOverallRating != ReadinessRating.NotApplicable)
        {
            string arrow = (int)state.OverallRating > (int)state.PreviousOverallRating ? "↓" : "↑";
            _overallDeltaLbl.Text = $"{arrow} FROM {state.PreviousOverallRating.Code()}";
            _overallDeltaLbl.AddThemeColorOverride("font_color", ovCol);
        }
        else
        {
            _overallDeltaLbl.Text = "";
        }

        int limCount = PestoLabels.AllPillars.Count(p => state.PillarRatings[p] >= ReadinessRating.C3);
        _footerLeftLbl.Text = $"REPORT {state.ReportTimeLabel}  /  {limCount} READINESS LIMITATION{(limCount == 1 ? "" : "S")}  /  {state.OpenCasrepCount} OPEN CASREP{(state.OpenCasrepCount == 1 ? "" : "S")}";

        switch (ActiveTab)
        {
            case TabOverview: BuildOverviewTab(state, rules); break;
            case TabPersonnel: BuildPersonnelTab(state, rules); break;
            case TabEquipment: BuildEquipmentTab(state, rules); break;
            case TabSupply: BuildSupplyTab(state, rules); break;
            case TabTraining: BuildTrainingTab(state, rules); break;
            case TabOrdnance: BuildOrdnanceTab(state, rules); break;
            case TabHistory: BuildHistoryAndForecastTab(state, rules); break;
        }
    }

    private void BuildOverviewTab(PestoState state, PestoRules rules)
    {
        // 5 PESTO Summary Cards
        var cardsRow = new HBoxContainer();
        cardsRow.AddThemeConstantOverride("separation", 8);
        foreach (var pillar in PestoLabels.AllPillars)
        {
            var r = state.PillarRatings[pillar];
            Color rc = P.ColorFor(r);
            var card = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            card.AddThemeStyleboxOverride("panel", P.CardBox(S.PanelBorder, S.PanelSurface, 10, 8));

            var col = new VBoxContainer();
            col.AddThemeConstantOverride("separation", 3);

            var hdr = new HBoxContainer();
            hdr.AddThemeConstantOverride("separation", 5);
            hdr.AddChild(new P.PestoIconControl(pillar, 13f, rc));
            hdr.AddChild(S.MakeMonoLabel(pillar.DisplayName(), 10, S.TextMuted, medium: true));
            col.AddChild(hdr);

            col.AddChild(S.MakeHeading(r.Code(), 22, rc, bold: true));
            var sub = S.MakeMonoLabel(state.PillarSubtitles[pillar], 9, S.TextMuted);
            sub.ClipText = true;
            col.AddChild(sub);

            card.AddChild(col);
            cardsRow.AddChild(card);
        }
        _bodyHost.AddChild(cardsRow);

        // Two-Column Body: Mission Area Readiness (left) + Active CASREPs with Mission Impact (right)
        var split = new HBoxContainer();
        split.AddThemeConstantOverride("separation", 12);

        // Left: Mission Area Readiness
        var leftPanel = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        leftPanel.AddThemeStyleboxOverride("panel", P.CardBox(S.PanelBorder, S.PanelSurface, 12, 10));
        var leftCol = new VBoxContainer();
        leftCol.AddThemeConstantOverride("separation", 6);
        leftCol.AddChild(S.MakeSectionHeader("MISSION AREA READINESS  (CLICK FOR 3-LAYER BREAKDOWN)", S.CommandCyan));

        foreach (var area in PestoLabels.AllAreas)
        {
            var ar = state.Areas[area];
            var rowBtn = new Button
            {
                Flat = true,
                CustomMinimumSize = new Vector2(0, 24),
                FocusMode = FocusModeEnum.None,
                MouseFilter = MouseFilterEnum.Stop,
            };
            var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            row.SetAnchorsPreset(LayoutPreset.FullRect);
            row.AddThemeConstantOverride("separation", 8);

            var codeLbl = S.MakeMonoLabel(area.Code(), 11, ar.Applicable ? S.TextPrimary : P.RatingNa, medium: true);
            codeLbl.CustomMinimumSize = new Vector2(68, 0);
            row.AddChild(codeLbl);

            if (ar.Applicable)
            {
                var bar = BuildProgressBar(ar.EffectiveReadiness01, P.ColorFor(ar.Rating));
                row.AddChild(bar);
                var pct = S.MakeMonoLabel($"{ar.EffectiveReadiness01 * 100f:0}%", 11, P.ColorFor(ar.Rating), medium: true);
                pct.CustomMinimumSize = new Vector2(36, 0);
                pct.HorizontalAlignment = HorizontalAlignment.Right;
                row.AddChild(pct);
            }
            else
            {
                var naLbl = S.MakeMonoLabel("N/A", 10, P.RatingNa);
                naLbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                row.AddChild(naLbl);
            }

            rowBtn.AddChild(row);
            if (ar.Applicable)
            {
                var captured = area;
                rowBtn.Pressed += () =>
                {
                    SelectedBreakdownArea = SelectedBreakdownArea == captured ? null : captured;
                    Refresh();
                };
            }
            leftCol.AddChild(rowBtn);

            // Expand inline 3-layer breakdown if selected
            if (SelectedBreakdownArea == area && ar.Applicable)
                leftCol.AddChild(BuildThreeLayerBreakdownCard(ar));
        }
        leftPanel.AddChild(leftCol);
        split.AddChild(leftPanel);

        // Right: Active CASREPs (with explicit Mission Impact!)
        var rightPanel = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        rightPanel.AddThemeStyleboxOverride("panel", P.CardBox(S.PanelBorder, S.PanelSurface, 12, 10));
        var rightCol = new VBoxContainer();
        rightCol.AddThemeConstantOverride("separation", 8);
        rightCol.AddChild(S.MakeSectionHeader("ACTIVE CASREPS & MISSION IMPACT", S.CommandCyan));

        var openCasreps = state.Casreps.Where(c => c.IsOpen).OrderByDescending(c => (int)c.Category).ToList();
        if (openCasreps.Count == 0)
        {
            rightCol.AddChild(S.MakeLabel("No active material casualties reported.", 12, P.RatingC1));
        }
        else
        {
            foreach (var c in openCasreps)
                rightCol.AddChild(BuildCasrepCard(c, showFullDetails: false));
        }
        rightPanel.AddChild(rightCol);
        split.AddChild(rightPanel);

        _bodyHost.AddChild(split);
    }

    private Control BuildThreeLayerBreakdownCard(MissionAreaReadiness ar)
    {
        var panel = new PanelContainer();
        panel.AddThemeStyleboxOverride("panel", P.CardBox(S.CommandCyan, S.PanelBgDeep, 10, 8));
        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 4);

        col.AddChild(S.MakeMonoLabel($"{ar.Area.DisplayName().ToUpperInvariant()} — 3-LAYER READINESS BREAKDOWN", 10, S.CommandCyan, medium: true));
        col.AddChild(BuildLayerBarRow("Training proficiency (crew)", ar.TrainingProficiency01));
        col.AddChild(BuildLayerBarRow("Qualified personnel (P)", ar.PersonnelFactor01));
        col.AddChild(BuildLayerBarRow("Equipment capability (E)", ar.EquipmentCapability01));
        if (ar.UsesOrdnance)
            col.AddChild(BuildLayerBarRow("Ordnance readiness (O)", ar.OrdnanceFactor01));
        col.AddChild(S.MakeDivider());
        col.AddChild(BuildLayerBarRow($"Effective {ar.Area.Code()} readiness", ar.EffectiveReadiness01));
        col.AddChild(S.MakeMonoLabel($"Primary limiting factor: {ar.PrimaryLimitingFactor}", 10, P.ColorFor(ar.Rating)));

        panel.AddChild(col);
        return panel;
    }

    private Control BuildLayerBarRow(string label, float value01)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 8);
        var l = S.MakeLabel(label, 11, S.TextPrimary);
        l.CustomMinimumSize = new Vector2(180, 0);
        row.AddChild(l);
        Color c = P.ColorForScore(value01);
        row.AddChild(BuildProgressBar(value01, c, 7f));
        var p = S.MakeMonoLabel($"{value01 * 100f:0}%", 10, c, medium: true);
        p.CustomMinimumSize = new Vector2(34, 0);
        p.HorizontalAlignment = HorizontalAlignment.Right;
        row.AddChild(p);
        return row;
    }

    private Control BuildCasrepCard(CasrepRecord c, bool showFullDetails)
    {
        var card = new PanelContainer();
        Color catColor = P.ColorFor(c.Category);
        card.AddThemeStyleboxOverride("panel", P.CardBox(S.PanelBorder, S.PanelBgDeep, 10, 8));
        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 3);

        var top = new HBoxContainer();
        top.AddThemeConstantOverride("separation", 8);
        top.AddChild(S.MakeMonoLabel(c.Category.Code(), 11, catColor, medium: true));
        var title = S.MakeLabel(c.Title, 12, S.TextPrimary);
        title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        top.AddChild(title);
        top.AddChild(S.MakeMonoLabel(c.Status.Label(), 10, P.ColorFor(c.Status), medium: true));
        col.AddChild(top);

        var sym = S.MakeLabel(c.Symptom, 11, S.TextMuted);
        sym.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        col.AddChild(sym);

        // User's explicit refinement: Overall Mission Impact readout for the CASREP'd equipment
        var impactBox = new PanelContainer();
        impactBox.AddThemeStyleboxOverride("panel", P.CardBox(catColor with { A = 0.55f }, S.PanelSurface, 8, 5));
        var impCol = new VBoxContainer();
        impCol.AddThemeConstantOverride("separation", 2);
        impCol.AddChild(S.MakeMonoLabel($"MISSION IMPACT  ·  {c.OverallRatingDeltaText}  ·  {c.AreaReadinessDeltaText}", 10, catColor, medium: true));
        var effLbl = S.MakeLabel(c.TacticalEffectSummary, 11, S.TextPrimary);
        effLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        impCol.AddChild(effLbl);
        impactBox.AddChild(impCol);
        col.AddChild(impactBox);

        if (showFullDetails)
        {
            var meta = S.MakeMonoLabel(
                $"ID {c.Id}  ·  ORIGIN: {c.Origin}  ·  REPAIR: {c.RepairCapability}  ·  PARTS: {c.PartsOnHand}/{c.PartsRequired} ({c.RequiredMaterial})",
                10, S.TextMuted);
            meta.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            col.AddChild(meta);
        }

        card.AddChild(col);
        return card;
    }

    private void BuildPersonnelTab(PestoState state, PestoRules rules)
    {
        var panel = new PanelContainer();
        panel.AddThemeStyleboxOverride("panel", P.CardBox(S.PanelBorder, S.PanelSurface, 12, 10));
        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 8);
        col.AddChild(S.MakeSectionHeader("PERSONNEL FIT, FILL & WATCHBILL", S.CommandCyan));

        col.AddChild(BuildLayerBarRow("Billet Fit (Qualified Watchstanders)", state.PersonnelFit01));
        col.AddChild(BuildLayerBarRow("Billet Fill (Total Manning)", state.PersonnelFill01));
        col.AddChild(BuildLayerBarRow("Repair Locker Staffing", state.RepairLockerStaffing01));

        col.AddChild(S.MakeDivider());
        col.AddChild(S.MakeMonoLabel($"ONBOARD: {state.BilletOnboard} / {state.BilletAuthorized} AUTHORIZED   ·   CASUALTIES SUSTAINED: {state.CasualtiesSustained}", 11, S.TextPrimary));
        var pNote = S.MakeLabel(
            $"Gameplay effect: Effective Damage Control efficiency is {state.DcEfficiencyFactor:0.00}x (combining MOB-D, repair locker staffing, and DC consumables). " +
            "Personnel shortages cannot be resolved underway and require mooring at a friendly pier or base.",
            12, S.TextMuted);
        pNote.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        col.AddChild(pNote);

        panel.AddChild(col);
        _bodyHost.AddChild(panel);
    }

    private void BuildEquipmentTab(PestoState state, PestoRules rules)
    {
        var panel = new PanelContainer();
        panel.AddThemeStyleboxOverride("panel", P.CardBox(S.PanelBorder, S.PanelSurface, 12, 10));
        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 8);
        col.AddChild(S.MakeSectionHeader("MATERIAL CONDITION & ACTIVE CASREPS", S.CommandCyan));
        col.AddChild(BuildLayerBarRow("Baseline Material Condition", state.BaselineMaterial01));
        col.AddChild(S.MakeMonoLabel(
            $"LIVE CAPS: RADAR {state.CasrepRadarPowerCap * 100f:0}% · CW {state.CasrepChilledWaterCap * 100f:0}% · VLS CADENCE {state.CasrepVlsCadenceMult * 100f:0}% · MAX SPEED {state.CasrepSpeedCap * 100f:0}% · DECK {(state.CasrepFlightDeckLocked ? "LOCKED" : "OPEN")}",
            10, S.TextMuted));
        col.AddChild(S.MakeDivider());

        var open = state.Casreps.Where(c => c.IsOpen).OrderByDescending(c => (int)c.Category).ToList();
        if (open.Count == 0)
            col.AddChild(S.MakeLabel("All shipboard equipment nominal — zero open CASREPs.", 12, P.RatingC1));
        else
            foreach (var c in open)
                col.AddChild(BuildCasrepCard(c, showFullDetails: true));

        panel.AddChild(col);
        _bodyHost.AddChild(panel);
    }

    private void BuildSupplyTab(PestoState state, PestoRules rules)
    {
        var panel = new PanelContainer();
        panel.AddThemeStyleboxOverride("panel", P.CardBox(S.PanelBorder, S.PanelSurface, 12, 10));
        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 8);
        col.AddChild(S.MakeSectionHeader("COSAL SPARES & DAMAGE-CONTROL STORES", S.CommandCyan));
        col.AddChild(BuildLayerBarRow("COSAL Allowance Depth", state.CosalAvailability01));
        col.AddChild(BuildLayerBarRow("Engineering Spares", state.EngineeringSpares01));
        col.AddChild(BuildLayerBarRow("Electronic Components", state.ElectronicsSpares01));
        col.AddChild(BuildLayerBarRow("DC Consumables (AFFF / Shoring)", state.DcConsumables01));
        col.AddChild(S.MakeDivider());

        var awaiting = state.Casreps.Where(c => c.IsOpen && c.Status == CasrepRepairStatus.AwaitingParts).ToList();
        col.AddChild(S.MakeMonoLabel($"OUTSTANDING PARTS REQUISITIONS: {awaiting.Count}", 11, awaiting.Count > 0 ? P.RatingC3 : P.RatingC1, medium: true));
        foreach (var c in awaiting)
        {
            var reqLbl = S.MakeLabel($"• [{c.Category.Code()}] {c.Title} — Requires {c.PartsRequired}x {c.RequiredMaterial} ({c.MissionImpactSummary})", 11, S.TextPrimary);
            reqLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            col.AddChild(reqLbl);
        }

        panel.AddChild(col);
        _bodyHost.AddChild(panel);
    }

    private void BuildTrainingTab(PestoState state, PestoRules rules)
    {
        var panel = new PanelContainer();
        panel.AddThemeStyleboxOverride("panel", P.CardBox(S.PanelBorder, S.PanelSurface, 12, 10));
        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 6);
        col.AddChild(S.MakeSectionHeader("MISSION-AREA TRAINING PROFICIENCY VS EFFECTIVE READINESS", S.CommandCyan));

        var hdr = new HBoxContainer();
        hdr.AddThemeConstantOverride("separation", 8);
        hdr.AddChild(FixedMono("AREA", 70, S.TextMuted));
        hdr.AddChild(FixedMono("TRAINING (CREW)", 115, S.TextMuted));
        hdr.AddChild(FixedMono("CAPABILITY", 95, S.TextMuted));
        hdr.AddChild(FixedMono("EFFECTIVE", 95, S.TextMuted));
        hdr.AddChild(FixedMono("CERTIFICATION", 105, S.TextMuted));
        var limH = S.MakeMonoLabel("PRIMARY LIMITER", 10, S.TextMuted);
        limH.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        hdr.AddChild(limH);
        col.AddChild(hdr);
        col.AddChild(S.MakeDivider());

        foreach (var area in PestoLabels.AllAreas)
        {
            var ar = state.Areas[area];
            var r = new HBoxContainer();
            r.AddThemeConstantOverride("separation", 8);
            r.AddChild(FixedMono(area.Code(), 70, ar.Applicable ? S.TextPrimary : P.RatingNa));
            if (!ar.Applicable)
            {
                r.AddChild(S.MakeMonoLabel("N/A — NOT APPLICABLE TO HULL CLASS", 10, P.RatingNa));
            }
            else
            {
                r.AddChild(FixedMono($"{ar.TrainingProficiency01 * 100f:0}%", 115, P.ColorForScore(ar.TrainingProficiency01, rules)));
                r.AddChild(FixedMono($"{ar.CurrentCapability01 * 100f:0}%", 95, P.ColorForScore(ar.CurrentCapability01, rules)));
                r.AddChild(FixedMono($"{ar.EffectiveReadiness01 * 100f:0}% ({ar.Rating.Code()})", 95, P.ColorFor(ar.Rating)));
                r.AddChild(FixedMono(ar.CertificationStatus, 105, P.ColorForScore(ar.TrainingProficiency01, rules)));
                var lim = S.MakeMonoLabel(ar.PrimaryLimitingFactor, 10, S.TextMuted);
                lim.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                r.AddChild(lim);
            }
            col.AddChild(r);
        }

        panel.AddChild(col);
        _bodyHost.AddChild(panel);
    }

    private void BuildOrdnanceTab(PestoState state, PestoRules rules)
    {
        var panel = new PanelContainer();
        panel.AddThemeStyleboxOverride("panel", P.CardBox(S.PanelBorder, S.PanelSurface, 12, 10));
        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 8);
        col.AddChild(S.MakeSectionHeader("LIVE MAGAZINE ALLOWANCE & ORDNANCE READINESS", S.CommandCyan));

        if (!state.HasOrdnance)
        {
            col.AddChild(S.MakeLabel("Auxiliary / logistics hull — combat ordnance allowance not applicable (N/A).", 12, P.RatingNa));
        }
        else
        {
            col.AddChild(BuildLayerBarRow("Overall Magazine Fill", state.OrdnanceFill01));
            col.AddChild(S.MakeMonoLabel($"VLS CELLS: {state.VlsRemaining} / {state.VlsCapacity}   ·   DECOYS (CHAFF/NULKA): {state.DecoysRemaining} / {state.DecoysCapacity}   ·   TORPEDOES: {state.TorpedoesRemaining} / {state.TorpedoesCapacity}", 11, S.TextPrimary));
            var ordNote = S.MakeLabel("Reads directly from live shipboard weapon magazines. VLS and torpedo replenishment require mooring at an operational friendly Pier; chaff/Nulka/gun stores can replenish via CLF UNREP.", 11, S.TextMuted);
            ordNote.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            col.AddChild(ordNote);
        }

        panel.AddChild(col);
        _bodyHost.AddChild(panel);
    }

    private void BuildHistoryAndForecastTab(PestoState state, PestoRules rules)
    {
        // 1. Readiness Forecast Panel
        var fc = state.ComputeForecast(rules, TargetShip?.Damage?.State);
        var fcPanel = new PanelContainer();
        fcPanel.AddThemeStyleboxOverride("panel", P.CardBox(S.CommandCyan with { A = 0.65f }, S.PanelSurface, 12, 10));
        var fcCol = new VBoxContainer();
        fcCol.AddThemeConstantOverride("separation", 6);
        fcCol.AddChild(S.MakeSectionHeader("READINESS FORECAST — PROJECTED RESTORATION HORIZONS", S.CommandCyan));

        var horizons = new HBoxContainer();
        horizons.AddThemeConstantOverride("separation", 8);
        AddForecastCard(horizons, "CURRENT", fc.CurrentRating, "Live status");
        AddForecastCard(horizons, "AFTER ACTIVE REPAIRS", fc.AfterActiveRepairs, fc.HoursToActiveRepairs > 0.05f ? $"~{fc.HoursToActiveRepairs:0.0}h underway" : "No active repairs");
        AddForecastCard(horizons, "AFTER PARTS DELIVERY", fc.AfterPartsAndRepairs, "UNREP / Pier spares");
        AddForecastCard(horizons, "AFTER PORT AVAILABILITY", fc.AfterPortAvailability, "Shipyard + P/S top-off");
        fcCol.AddChild(horizons);

        var sumLbl = S.MakeLabel(fc.Summary, 11, S.TextPrimary);
        sumLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        fcCol.AddChild(sumLbl);
        fcPanel.AddChild(fcCol);
        _bodyHost.AddChild(fcPanel);

        // 2. Stepped Deployment Readiness History Chart
        var histPanel = new PanelContainer();
        histPanel.AddThemeStyleboxOverride("panel", P.CardBox(S.PanelBorder, S.PanelSurface, 12, 10));
        var hCol = new VBoxContainer();
        hCol.AddThemeConstantOverride("separation", 8);
        hCol.AddChild(S.MakeSectionHeader($"{state.HullNumber} / DEPLOYMENT READINESS HISTORY (DAY {state.DeploymentDay:0.#})", S.CommandCyan));

        var chart = new P.ReadinessHistoryChart { Points = new List<ReadinessHistoryPoint>(state.History) };
        hCol.AddChild(chart);

        for (int i = 0; i < state.History.Count; i++)
        {
            var pt = state.History[i];
            var lrow = new HBoxContainer();
            lrow.AddThemeConstantOverride("separation", 8);
            lrow.AddChild(FixedMono($"[{i + 1}]", 28, P.ColorFor(pt.Rating)));
            lrow.AddChild(FixedMono($"Day {pt.Day:0.#}", 56, S.TextMuted));
            lrow.AddChild(FixedMono(pt.Rating.Code(), 34, P.ColorFor(pt.Rating)));
            var desc = S.MakeLabel(pt.Summary, 11, S.TextPrimary);
            desc.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            lrow.AddChild(desc);
            hCol.AddChild(lrow);
        }

        histPanel.AddChild(hCol);
        _bodyHost.AddChild(histPanel);
    }

    private static void AddForecastCard(HBoxContainer parent, string title, ReadinessRating rating, string sub)
    {
        var card = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        Color c = P.ColorFor(rating);
        card.AddThemeStyleboxOverride("panel", P.CardBox(S.PanelBorder, S.PanelBgDeep, 8, 6));
        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 2);
        col.AddChild(S.MakeMonoLabel(title, 9, S.TextMuted));
        col.AddChild(S.MakeHeading(rating.Code(), 20, c, bold: true));
        col.AddChild(S.MakeMonoLabel(sub, 9, S.TextMuted));
        card.AddChild(col);
        parent.AddChild(card);
    }

    private static Label FixedMono(string text, float minW, Color color)
    {
        var l = S.MakeMonoLabel(text, 10, color, medium: true);
        l.CustomMinimumSize = new Vector2(minW, 0);
        return l;
    }

    private static Control BuildProgressBar(float fill01, Color fillColor, float height = 9f)
    {
        var host = new Control
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(80, height + 6f),
            MouseFilter = MouseFilterEnum.Ignore,
        };
        var bg = new ColorRect
        {
            Color = new Color(0.11f, 0.16f, 0.21f, 1f),
            MouseFilter = MouseFilterEnum.Ignore,
        };
        bg.SetAnchorsPreset(LayoutPreset.FullRect);
        bg.OffsetTop = 3f;
        bg.OffsetBottom = -3f;
        host.AddChild(bg);

        var fg = new ColorRect
        {
            Color = fillColor,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        fg.AnchorLeft = 0f;
        fg.AnchorRight = Mathf.Clamp(fill01, 0f, 1f);
        fg.AnchorTop = 0f;
        fg.AnchorBottom = 1f;
        fg.OffsetTop = 3f;
        fg.OffsetBottom = -3f;
        host.AddChild(fg);
        return host;
    }
}
