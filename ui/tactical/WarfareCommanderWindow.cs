using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using NavalWargame.Sensors.Radar;
using NavalWargame.Ships;
using NavalWargame.Weapons.Doctrine;
using S = NavalWargame.Ui.Tactical.TacticalStyle;

namespace NavalWargame.Ui.Tactical;

/// <summary>
/// Tabbed Composite Warfare Commander (CWC) menu:
///   - _B (CWC): Composite Warfare Commander overview, Flagship &amp; HVU designation, force readiness
///   - _W (AMDC / Whiskey): AAW weapons posture (Hold/Tight/Free), auto-engage track dispositions,
///     Primary/Alternate AMDC &amp; Primary/Secondary Area Air Defense (Winchester failover),
///     VA / CIEA / SA defense zones, AEW/CAP strip, and Top-10 threat-sorted Air Tracks + All-Tracks popup
///   - _Z (SCC / Zulu): Sea Combat Commander tab (placeholder for next phase)
/// Also hosts the floating AMDC Winchester/Loss Warning Box when both Primary &amp; Secondary AAD ships are exhausted.
/// </summary>
public partial class WarfareCommanderWindow : Control
{
    public int Side { get; set; } = 0;

    /// <summary>Raised when the player clicks an air track in the _W list or All-Tracks popup.</summary>
    public event Action<RadarTrack> AirTrackSelected;
    /// <summary>Raised when the player clicks a friendly airborne aircraft in the AEW/CAP strip.</summary>
    public event Action<Aircraft.Aircraft> FriendlyAircraftSelected;
    /// <summary>Raised for brief tactical status notifications.</summary>
    public event Action<string> StatusMessage;

    private enum TabKind { BravoCwc, WhiskeyAmdc, ZuluScc }
    private TabKind _activeTab = TabKind.BravoCwc;

    private PanelContainer _mainPanel;
    private Button _tabBBtn, _tabWBtn, _tabZBtn;
    private Control _tabBContent, _tabWContent, _tabZContent;

    // _B controls
    private OptionButton _bFlagshipOpt, _bHvuOpt;
    private Label _bAmdcSummaryLbl, _bAadSummaryLbl, _bSccSummaryLbl, _bReadinessLbl;
    private readonly List<Ship> _bFlagshipList = new();
    private readonly List<Ship> _bHvuList = new();

    // _W controls
    private OptionButton _wAmdcPriOpt, _wAmdcAltOpt, _wAadPriOpt, _wAadSecOpt;
    private readonly List<Ship> _wAmdcPriList = new();
    private readonly List<Ship> _wAmdcAltList = new();
    private readonly List<Ship> _wAadPriList = new();
    private readonly List<Ship> _wAadSecList = new();
    private Label _wAadStatusLbl;
    private Button _wHoldBtn, _wTightBtn, _wFreeBtn;
    private CheckBox _wChkHostile, _wChkSuspect, _wChkUnknown, _wChkNeutral;
    private SpinBox _wVaSpin, _wCieaSpin, _wSaSpin;
    private CheckBox _wShowZonesChk;
    private VBoxContainer _wAewBox;
    private VBoxContainer _wTop10Box;
    private Button _wAllTracksBtn;

    // Separate All Air Tracks popup
    private PanelContainer _allTracksPanel;
    private VBoxContainer _allTracksListBox;
    private Label _allTracksHeaderLbl;

    // AMDC Winchester / Loss Warning Box (visible even when main CWC window is closed)
    private PanelContainer _aadAlertPanel;
    private Label _aadAlertBodyLbl;

    private bool _suppressSignals;
    private float _refreshTimer;

    public bool IsMenuOpen => _mainPanel != null && _mainPanel.Visible;

    public override void _Ready()
    {
        SetAnchorsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;

        BuildMainPanel();
        BuildAllTracksPopup();
        BuildAadExhaustedAlert();

        _mainPanel.Visible = false;
        _allTracksPanel.Visible = false;
        _aadAlertPanel.Visible = false;
        SelectTab(TabKind.BravoCwc);
    }

    public void ToggleMenu()
    {
        if (_mainPanel == null) return;
        _mainPanel.Visible = !_mainPanel.Visible;
        if (_mainPanel.Visible)
            RefreshAll();
        else
            _allTracksPanel.Visible = false;
    }

    public void OpenToWhiskey()
    {
        if (_mainPanel == null) return;
        _mainPanel.Visible = true;
        SelectTab(TabKind.WhiskeyAmdc);
        RefreshAll();
    }

    public void CloseMenu()
    {
        if (_mainPanel != null) _mainPanel.Visible = false;
        if (_allTracksPanel != null) _allTracksPanel.Visible = false;
    }

    private void BuildMainPanel()
    {
        _mainPanel = new PanelContainer
        {
            Name = "CwcMainPanel",
            CustomMinimumSize = new Vector2(540f, 620f),
            MouseFilter = MouseFilterEnum.Stop,
        };
        _mainPanel.AddThemeStyleboxOverride("panel", S.PanelBox(S.Friendly, S.PanelBgDeep, 10, 12));
        _mainPanel.AnchorLeft = 0f;
        _mainPanel.AnchorTop = 0f;
        _mainPanel.OffsetLeft = 16f;
        _mainPanel.OffsetTop = 58f;
        _mainPanel.OffsetRight = 566f;
        _mainPanel.OffsetBottom = 710f;
        AddChild(_mainPanel);

        var root = new VBoxContainer { MouseFilter = MouseFilterEnum.Pass };
        root.AddThemeConstantOverride("separation", 6);
        _mainPanel.AddChild(root);

        // Header + Close
        var hdr = new HBoxContainer();
        hdr.AddThemeConstantOverride("separation", 6);
        root.AddChild(hdr);

        var title = MakeLbl("WARFARE COMMANDER (CWC)", 13, S.Friendly);
        title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        hdr.AddChild(title);

        var closeBtn = S.MakeButton("✕", S.Hostile);
        closeBtn.CustomMinimumSize = new Vector2(28, 24);
        closeBtn.Pressed += CloseMenu;
        hdr.AddChild(closeBtn);
        S.MakeDraggable(_mainPanel, hdr);

        // Tab Bar: _B (CWC) | _W (AMDC) | _Z (SCC)
        var tabBar = new HBoxContainer();
        tabBar.AddThemeConstantOverride("separation", 4);
        root.AddChild(tabBar);

        _tabBBtn = S.MakeButton("_B  CWC", S.Friendly);
        _tabBBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _tabBBtn.Pressed += () => SelectTab(TabKind.BravoCwc);
        tabBar.AddChild(_tabBBtn);

        _tabWBtn = S.MakeButton("_W  AMDC (AAW)", S.RouteCyan);
        _tabWBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _tabWBtn.Pressed += () => SelectTab(TabKind.WhiskeyAmdc);
        tabBar.AddChild(_tabWBtn);

        _tabZBtn = S.MakeButton("_Z  SCC", S.TextMuted);
        _tabZBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _tabZBtn.Pressed += () => SelectTab(TabKind.ZuluScc);
        tabBar.AddChild(_tabZBtn);

        root.AddChild(MakeRule());

        // Scrollable tab content host
        var scroll = new ScrollContainer
        {
            SizeFlagsVertical = SizeFlags.ExpandFill,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        root.AddChild(scroll);

        var host = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        host.AddThemeConstantOverride("separation", 6);
        scroll.AddChild(host);

        _tabBContent = BuildBravoTab();
        _tabWContent = BuildWhiskeyTab();
        _tabZContent = BuildZuluTab();

        host.AddChild(_tabBContent);
        host.AddChild(_tabWContent);
        host.AddChild(_tabZContent);
    }

    private Control BuildBravoTab()
    {
        var box = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        box.AddThemeConstantOverride("separation", 8);

        box.AddChild(MakeLbl("_B · COMPOSITE WARFARE COMMANDER (CWC)", 12, S.Friendly));
        var desc = MakeLbl("Overall force commander. Designate the CWC Flagship and High Value Unit (HVU) anchoring _W defense zones.", 10, S.TextMuted);
        desc.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        box.AddChild(desc);

        // Flagship & HVU selectors
        var grid = new GridContainer { Columns = 2 };
        grid.AddThemeConstantOverride("h_separation", 8);
        grid.AddThemeConstantOverride("v_separation", 6);
        box.AddChild(grid);

        grid.AddChild(MakeLbl("CWC Flagship (_B):", 11, S.TextPrimary));
        _bFlagshipOpt = MakeOptionButton();
        _bFlagshipOpt.ItemSelected += idx =>
        {
            if (_suppressSignals) return;
            var cwc = WarfareCommanderState.ForSide(Side);
            cwc.Flagship = PickShip(_bFlagshipList, (int)idx);
            RefreshAll();
        };
        grid.AddChild(_bFlagshipOpt);

        grid.AddChild(MakeLbl("High Value Unit (HVU):", 11, S.TextPrimary));
        _bHvuOpt = MakeOptionButton();
        _bHvuOpt.ItemSelected += idx =>
        {
            if (_suppressSignals) return;
            var cwc = WarfareCommanderState.ForSide(Side);
            cwc.Hvu = PickShip(_bHvuList, (int)idx);
            StatusMessage?.Invoke(cwc.Hvu != null ? $"_B CWC: HVU set to {cwc.Hvu.Name} (defense zone anchor)." : "_B CWC: HVU cleared.");
            RefreshAll();
        };
        grid.AddChild(_bHvuOpt);

        box.AddChild(MakeRule());
        box.AddChild(MakeLbl("SUBORDINATE WARFARE COMMANDERS", 11, S.RouteCyan));

        _bAmdcSummaryLbl = MakeLbl("_W (AMDC): —", 11, S.TextPrimary);
        _bAmdcSummaryLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        box.AddChild(_bAmdcSummaryLbl);

        _bAadSummaryLbl = MakeLbl("_W Area Air Defense: —", 11, S.TextPrimary);
        _bAadSummaryLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        box.AddChild(_bAadSummaryLbl);

        var openWBtn = S.MakeButton("OPEN _W (AMDC) COMMAND MENU →", S.RouteCyan);
        openWBtn.Pressed += () => SelectTab(TabKind.WhiskeyAmdc);
        box.AddChild(openWBtn);

        _bSccSummaryLbl = MakeLbl("_Z (SCC): —", 11, S.TextMuted);
        _bSccSummaryLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        box.AddChild(_bSccSummaryLbl);

        box.AddChild(MakeRule());
        box.AddChild(MakeLbl("FORCE READINESS SNAPSHOT", 11, S.Friendly));
        _bReadinessLbl = MakeLbl("—", 11, S.TextPrimary);
        _bReadinessLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        box.AddChild(_bReadinessLbl);

        return box;
    }

    private Control BuildWhiskeyTab()
    {
        var box = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        box.AddThemeConstantOverride("separation", 7);

        box.AddChild(MakeLbl("_W · AIR & MISSILE DEFENSE COMMANDER (AMDC)", 12, S.RouteCyan));

        // 1. Weapons Posture
        box.AddChild(MakeLbl("AAW WEAPONS POLICY", 10, S.TextMuted));
        var roeRow = new HBoxContainer();
        roeRow.AddThemeConstantOverride("separation", 4);
        box.AddChild(roeRow);

        _wHoldBtn = S.MakeButton("WEAPONS HOLD", S.Friendly);
        _wHoldBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _wHoldBtn.Pressed += () => SetAawPolicy(RoeState.WeaponsHold);
        roeRow.AddChild(_wHoldBtn);

        _wTightBtn = S.MakeButton("WEAPONS TIGHT", S.Unknown);
        _wTightBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _wTightBtn.Pressed += () => SetAawPolicy(RoeState.WeaponsTight);
        roeRow.AddChild(_wTightBtn);

        _wFreeBtn = S.MakeButton("WEAPONS FREE", S.Hostile);
        _wFreeBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _wFreeBtn.Pressed += () => SetAawPolicy(RoeState.WeaponsFree);
        roeRow.AddChild(_wFreeBtn);

        // 2. Auto-Engage Track Dispositions
        box.AddChild(MakeLbl("AUTO-ENGAGE AIR TRACK TYPES (UNDER WEAPONS TIGHT)", 10, S.TextMuted));
        var dispRow = new HBoxContainer();
        dispRow.AddThemeConstantOverride("separation", 10);
        box.AddChild(dispRow);

        _wChkHostile = MakeCheck("Hostile", S.Hostile, on => { WarfareCommanderState.ForSide(Side).AutoEngageHostile = on; });
        _wChkSuspect = MakeCheck("Suspect", S.Unknown, on => { WarfareCommanderState.ForSide(Side).AutoEngageSuspect = on; });
        _wChkUnknown = MakeCheck("Unknown", S.TextPrimary, on => { WarfareCommanderState.ForSide(Side).AutoEngageUnknown = on; });
        _wChkNeutral = MakeCheck("Neutral", S.Neutral, on => { WarfareCommanderState.ForSide(Side).AutoEngageNeutral = on; });
        dispRow.AddChild(_wChkHostile);
        dispRow.AddChild(_wChkSuspect);
        dispRow.AddChild(_wChkUnknown);
        dispRow.AddChild(_wChkNeutral);

        box.AddChild(MakeRule());

        // 3. AMDC Primary/Alt & Area Air Defense Primary/Secondary
        box.AddChild(MakeLbl("AMDC & AREA AIR DEFENSE COVERAGE", 10, S.TextMuted));
        var cmdGrid = new GridContainer { Columns = 2 };
        cmdGrid.AddThemeConstantOverride("h_separation", 8);
        cmdGrid.AddThemeConstantOverride("v_separation", 5);
        box.AddChild(cmdGrid);

        cmdGrid.AddChild(MakeLbl("AMDC Primary (_W):", 11, S.TextPrimary));
        _wAmdcPriOpt = MakeOptionButton();
        _wAmdcPriOpt.ItemSelected += idx =>
        {
            if (_suppressSignals) return;
            WarfareCommanderState.ForSide(Side).AmdcPrimary = PickShip(_wAmdcPriList, (int)idx);
            RefreshAll();
        };
        cmdGrid.AddChild(_wAmdcPriOpt);

        cmdGrid.AddChild(MakeLbl("AMDC Alternate:", 11, S.TextPrimary));
        _wAmdcAltOpt = MakeOptionButton();
        _wAmdcAltOpt.ItemSelected += idx =>
        {
            if (_suppressSignals) return;
            WarfareCommanderState.ForSide(Side).AmdcAlternate = PickShip(_wAmdcAltList, (int)idx);
            RefreshAll();
        };
        cmdGrid.AddChild(_wAmdcAltOpt);

        cmdGrid.AddChild(MakeLbl("Area Air Def Primary:", 11, S.RouteCyan));
        _wAadPriOpt = MakeOptionButton();
        _wAadPriOpt.ItemSelected += idx =>
        {
            if (_suppressSignals) return;
            var chosen = PickShip(_wAadPriList, (int)idx);
            WarfareCommanderState.ForSide(Side).SetAadPrimary(chosen);
            if (chosen != null)
                StatusMessage?.Invoke($"_W AMDC: {chosen.Name} designated Primary Area Air Defense.");
            RefreshAll();
        };
        cmdGrid.AddChild(_wAadPriOpt);

        cmdGrid.AddChild(MakeLbl("Area Air Def Secondary:", 11, S.RouteCyan));
        _wAadSecOpt = MakeOptionButton();
        _wAadSecOpt.ItemSelected += idx =>
        {
            if (_suppressSignals) return;
            var chosen = PickShip(_wAadSecList, (int)idx);
            WarfareCommanderState.ForSide(Side).SetAadSecondary(chosen);
            if (chosen != null)
                StatusMessage?.Invoke($"_W AMDC: {chosen.Name} designated Secondary Area Air Defense.");
            RefreshAll();
        };
        cmdGrid.AddChild(_wAadSecOpt);

        var aadStatusRow = new HBoxContainer();
        aadStatusRow.AddThemeConstantOverride("separation", 6);
        box.AddChild(aadStatusRow);

        _wAadStatusLbl = MakeLbl("Active AAD: —", 10, S.HealthGood);
        _wAadStatusLbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _wAadStatusLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        aadStatusRow.AddChild(_wAadStatusLbl);

        var autoAadBtn = S.MakeButton("AUTO-ASSIGN", S.Friendly);
        autoAadBtn.Pressed += () =>
        {
            string msg = WarfareCommanderState.ForSide(Side).AutoAssignBestAadShips();
            StatusMessage?.Invoke($"_W AMDC: {msg}");
            RefreshAll();
        };
        aadStatusRow.AddChild(autoAadBtn);

        box.AddChild(MakeRule());

        // 4. Defense Zones (VA / CIEA / SA)
        var zoneHdr = new HBoxContainer();
        zoneHdr.AddThemeConstantOverride("separation", 8);
        box.AddChild(zoneHdr);
        var zLbl = MakeLbl("DEFENSE ZONES AROUND HVU (NM)", 10, S.TextMuted);
        zLbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        zoneHdr.AddChild(zLbl);

        _wShowZonesChk = MakeCheck("Show on Map", S.RouteCyan, on =>
        {
            WarfareCommanderState.ForSide(Side).ShowDefenseZonesOnMap = on;
        });
        zoneHdr.AddChild(_wShowZonesChk);

        var zoneRow = new HBoxContainer();
        zoneRow.AddThemeConstantOverride("separation", 8);
        box.AddChild(zoneRow);

        zoneRow.AddChild(MakeLbl("VA:", 11, S.Hostile));
        _wVaSpin = MakeNmSpin(2, 40, 12, val =>
        {
            var c = WarfareCommanderState.ForSide(Side);
            c.VitalAreaNm = val;
            if (c.CieaNm < val + 2f) { c.CieaNm = val + 2f; _wCieaSpin.SetValueNoSignal(c.CieaNm); }
        });
        zoneRow.AddChild(_wVaSpin);

        zoneRow.AddChild(MakeLbl("CIEA:", 11, S.Unknown));
        _wCieaSpin = MakeNmSpin(5, 120, 45, val =>
        {
            var c = WarfareCommanderState.ForSide(Side);
            c.CieaNm = val;
            if (c.SurveillanceAreaNm < val + 5f) { c.SurveillanceAreaNm = val + 5f; _wSaSpin.SetValueNoSignal(c.SurveillanceAreaNm); }
        });
        zoneRow.AddChild(_wCieaSpin);

        zoneRow.AddChild(MakeLbl("SA:", 11, S.RouteCyan));
        _wSaSpin = MakeNmSpin(15, 250, 100, val =>
        {
            WarfareCommanderState.ForSide(Side).SurveillanceAreaNm = val;
        });
        zoneRow.AddChild(_wSaSpin);

        box.AddChild(MakeRule());

        // 5. Airborne AEW / CAP Assets
        box.AddChild(MakeLbl("AIRBORNE AEW / CAP ASSETS", 10, S.TextMuted));
        _wAewBox = new VBoxContainer();
        _wAewBox.AddThemeConstantOverride("separation", 3);
        box.AddChild(_wAewBox);

        box.AddChild(MakeRule());

        // 6. Top 10 Air Tracks by Threat & Distance
        box.AddChild(MakeLbl("TOP 10 AIR TRACKS (THREAT PRIORITY & DISTANCE)", 10, S.Hostile));
        _wTop10Box = new VBoxContainer();
        _wTop10Box.AddThemeConstantOverride("separation", 3);
        box.AddChild(_wTop10Box);

        _wAllTracksBtn = S.MakeButton("VIEW ALL AIR TRACKS (0)", S.RouteCyan);
        _wAllTracksBtn.Pressed += () =>
        {
            _allTracksPanel.Visible = !_allTracksPanel.Visible;
            if (_allTracksPanel.Visible) RefreshAirTrackLists();
        };
        box.AddChild(_wAllTracksBtn);

        return box;
    }

    private Control BuildZuluTab()
    {
        var box = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        box.AddThemeConstantOverride("separation", 8);

        box.AddChild(MakeLbl("_Z · SEA COMBAT COMMANDER (SCC)", 12, S.TextPrimary));
        var msg = MakeLbl("Sea Combat Commander (ASUW / ASW ROE, surface & subsurface threat picture, primary/alternate SCC, and screen tasking) will be built in the next phase.", 11, S.TextMuted);
        msg.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        box.AddChild(msg);
        return box;
    }

    private void BuildAllTracksPopup()
    {
        _allTracksPanel = new PanelContainer
        {
            Name = "AllAirTracksPopup",
            CustomMinimumSize = new Vector2(460f, 520f),
            MouseFilter = MouseFilterEnum.Stop,
        };
        _allTracksPanel.AddThemeStyleboxOverride("panel", S.PanelBox(S.RouteCyan, S.PanelBgDeep, 10, 12));
        _allTracksPanel.AnchorLeft = 0f;
        _allTracksPanel.AnchorTop = 0f;
        _allTracksPanel.OffsetLeft = 578f;
        _allTracksPanel.OffsetTop = 58f;
        _allTracksPanel.OffsetRight = 1048f;
        _allTracksPanel.OffsetBottom = 610f;
        AddChild(_allTracksPanel);

        var root = new VBoxContainer();
        root.AddThemeConstantOverride("separation", 6);
        _allTracksPanel.AddChild(root);

        var hdr = new HBoxContainer();
        root.AddChild(hdr);

        _allTracksHeaderLbl = MakeLbl("ALL KNOWN AIR TRACKS (0)", 12, S.RouteCyan);
        _allTracksHeaderLbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        hdr.AddChild(_allTracksHeaderLbl);

        var closeBtn = S.MakeButton("✕", S.Hostile);
        closeBtn.CustomMinimumSize = new Vector2(26, 22);
        closeBtn.Pressed += () => _allTracksPanel.Visible = false;
        hdr.AddChild(closeBtn);
        S.MakeDraggable(_allTracksPanel, hdr);

        root.AddChild(MakeRule());

        var scroll = new ScrollContainer
        {
            SizeFlagsVertical = SizeFlags.ExpandFill,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        root.AddChild(scroll);

        _allTracksListBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _allTracksListBox.AddThemeConstantOverride("separation", 3);
        scroll.AddChild(_allTracksListBox);
    }

    private void BuildAadExhaustedAlert()
    {
        _aadAlertPanel = new PanelContainer
        {
            Name = "AmdcAadExhaustedAlert",
            MouseFilter = MouseFilterEnum.Stop,
        };
        _aadAlertPanel.AddThemeStyleboxOverride("panel", S.PanelBox(S.Hostile, new Color(0.14f, 0.04f, 0.05f, 0.96f), 12, 14));
        _aadAlertPanel.AnchorLeft = 0.5f;
        _aadAlertPanel.AnchorRight = 0.5f;
        _aadAlertPanel.AnchorTop = 0f;
        _aadAlertPanel.OffsetLeft = -270f;
        _aadAlertPanel.OffsetRight = 270f;
        _aadAlertPanel.OffsetTop = 64f;
        _aadAlertPanel.OffsetBottom = 212f;
        AddChild(_aadAlertPanel);

        var vb = new VBoxContainer();
        vb.AddThemeConstantOverride("separation", 8);
        _aadAlertPanel.AddChild(vb);

        var alertTitle = MakeLbl("⚠  AMDC ALERT (_W): AREA AIR DEFENSE EXHAUSTED", 13, S.Hostile);
        vb.AddChild(alertTitle);
        S.MakeDraggable(_aadAlertPanel, alertTitle);

        _aadAlertBodyLbl = MakeLbl(
            "Both Primary and Secondary Area Air Defense ships are Winchester (0 SM-6) or lost.\n" +
            "Remaining ships are holding area fire (Vital Area self-defense only). Designate a new Area Air Defense ship or let AMDC auto-assign.",
            11, S.TextPrimary);
        _aadAlertBodyLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        vb.AddChild(_aadAlertBodyLbl);

        var btnRow = new HBoxContainer();
        btnRow.AddThemeConstantOverride("separation", 8);
        vb.AddChild(btnRow);

        var autoBtn = S.MakeButton("AUTO-ASSIGN BEST SHIP", S.HealthGood, primary: true);
        autoBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        autoBtn.Pressed += () =>
        {
            string msg = WarfareCommanderState.ForSide(Side).AutoAssignBestAadShips();
            _aadAlertPanel.Visible = false;
            StatusMessage?.Invoke($"_W AMDC: {msg}");
            RefreshAll();
        };
        btnRow.AddChild(autoBtn);

        var openWBtn = S.MakeButton("DESIGNATE IN _W MENU", S.Unknown);
        openWBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        openWBtn.Pressed += () =>
        {
            WarfareCommanderState.ForSide(Side).AcknowledgeAadAlert();
            _aadAlertPanel.Visible = false;
            OpenToWhiskey();
        };
        btnRow.AddChild(openWBtn);

        var dismissBtn = S.MakeButton("DISMISS", S.TextMuted);
        dismissBtn.Pressed += () =>
        {
            WarfareCommanderState.ForSide(Side).AcknowledgeAadAlert();
            _aadAlertPanel.Visible = false;
        };
        btnRow.AddChild(dismissBtn);
    }

    private void SelectTab(TabKind tab)
    {
        _activeTab = tab;
        _tabBContent.Visible = tab == TabKind.BravoCwc;
        _tabWContent.Visible = tab == TabKind.WhiskeyAmdc;
        _tabZContent.Visible = tab == TabKind.ZuluScc;

        StyleTabBtn(_tabBBtn, tab == TabKind.BravoCwc, S.Friendly);
        StyleTabBtn(_tabWBtn, tab == TabKind.WhiskeyAmdc, S.RouteCyan);
        StyleTabBtn(_tabZBtn, tab == TabKind.ZuluScc, S.Unknown);

        if (_mainPanel.Visible) RefreshAll();
    }

    private static void StyleTabBtn(Button btn, bool active, Color accent)
    {
        if (btn == null) return;
        btn.AddThemeStyleboxOverride("normal", S.ButtonBox(active ? accent : S.PanelBorder, active));
        btn.AddThemeColorOverride("font_color", active ? S.TextPrimary : S.TextMuted);
    }

    private void SetAawPolicy(RoeState state)
    {
        var cwc = WarfareCommanderState.ForSide(Side);
        cwc.AawWeaponsPolicy = state;
        string lbl = state switch
        {
            RoeState.WeaponsHold => "WEAPONS HOLD",
            RoeState.WeaponsFree => "WEAPONS FREE",
            _ => "WEAPONS TIGHT",
        };
        StatusMessage?.Invoke($"_W AMDC: AAW policy set to {lbl}.");
        RefreshPolicyButtons();
    }

    private void RefreshPolicyButtons()
    {
        var pol = WarfareCommanderState.ForSide(Side).AawWeaponsPolicy;
        StyleTabBtn(_wHoldBtn, pol == RoeState.WeaponsHold, S.Friendly);
        StyleTabBtn(_wTightBtn, pol == RoeState.WeaponsTight, S.Unknown);
        StyleTabBtn(_wFreeBtn, pol == RoeState.WeaponsFree, S.Hostile);
    }

    public override void _Process(double delta)
    {
        _refreshTimer -= (float)delta;
        if (_refreshTimer > 0f) return;
        _refreshTimer = 0.45f;

        var cwc = WarfareCommanderState.ForSide(Side);
        cwc.ResolveActiveAadShooter(out _);
        _aadAlertPanel.Visible = cwc.AadExhaustedAlertActive;

        if (_mainPanel.Visible || _allTracksPanel.Visible)
            RefreshAll();
    }

    public void RefreshAll()
    {
        var cwc = WarfareCommanderState.ForSide(Side);
        cwc.EnsureDefaults();
        var allShips = cwc.GetFriendlyShips();
        var aawShips = cwc.GetAawCapableShips();

        _suppressSignals = true;
        try
        {
            // _B dropdowns
            SyncShipDropdown(_bFlagshipOpt, _bFlagshipList, allShips, cwc.Flagship, includeSm6Count: false);
            SyncShipDropdown(_bHvuOpt, _bHvuList, allShips, cwc.Hvu, includeSm6Count: false);

            // _W dropdowns
            SyncShipDropdown(_wAmdcPriOpt, _wAmdcPriList, allShips, cwc.AmdcPrimary, includeSm6Count: false);
            SyncShipDropdown(_wAmdcAltOpt, _wAmdcAltList, allShips, cwc.AmdcAlternate, includeSm6Count: false);
            SyncShipDropdown(_wAadPriOpt, _wAadPriList, aawShips, cwc.AadPrimary, includeSm6Count: true);
            SyncShipDropdown(_wAadSecOpt, _wAadSecList, aawShips, cwc.AadSecondary, includeSm6Count: true);

            // _W checkboxes & zone spinboxes
            _wChkHostile.SetPressedNoSignal(cwc.AutoEngageHostile);
            _wChkSuspect.SetPressedNoSignal(cwc.AutoEngageSuspect);
            _wChkUnknown.SetPressedNoSignal(cwc.AutoEngageUnknown);
            _wChkNeutral.SetPressedNoSignal(cwc.AutoEngageNeutral);
            _wShowZonesChk.SetPressedNoSignal(cwc.ShowDefenseZonesOnMap);
            _wVaSpin.SetValueNoSignal(cwc.VitalAreaNm);
            _wCieaSpin.SetValueNoSignal(cwc.CieaNm);
            _wSaSpin.SetValueNoSignal(cwc.SurveillanceAreaNm);
        }
        finally
        {
            _suppressSignals = false;
        }

        RefreshPolicyButtons();

        // Active AMDC & AAD summaries
        Ship activeAmdc = cwc.ResolveActiveAmdc();
        Ship activeAad = cwc.ResolveActiveAadShooter(out bool bothExhausted);
        string amdcText = activeAmdc != null
            ? $"_W (AMDC): {activeAmdc.Name}" + (activeAmdc == cwc.AmdcAlternate && cwc.AmdcPrimary != null ? " (ALT ACTIVE)" : "")
            : "_W (AMDC): UNASSIGNED";
        string aadText;
        if (activeAad != null)
        {
            string role = activeAad == cwc.AadPrimary ? "PRIMARY" : "SECONDARY (PRIMARY WINCHESTER/LOST)";
            aadText = $"Active AAD: {activeAad.Name} · {WarfareCommanderState.GetSm6ReadyCount(activeAad)} SM-6 [{role}]";
            _wAadStatusLbl.AddThemeColorOverride("font_color", activeAad == cwc.AadPrimary ? S.HealthGood : S.Unknown);
        }
        else if (bothExhausted)
        {
            aadText = "Active AAD: NONE — PRIMARY & SECONDARY EXHAUSTED (VA self-defense only)";
            _wAadStatusLbl.AddThemeColorOverride("font_color", S.Hostile);
        }
        else
        {
            aadText = "Active AAD: NONE ASSIGNED";
            _wAadStatusLbl.AddThemeColorOverride("font_color", S.TextMuted);
        }
        _wAadStatusLbl.Text = aadText;

        _bAmdcSummaryLbl.Text = amdcText;
        _bAadSummaryLbl.Text = "_W " + aadText;
        _bSccSummaryLbl.Text = cwc.SccPrimary != null && WarfareCommanderState.IsAliveShip(cwc.SccPrimary)
            ? $"_Z (SCC): {cwc.SccPrimary.Name}"
            : "_Z (SCC): Unassigned (next phase)";

        // Force readiness snapshot on _B
        int totalSm6 = aawShips.Sum(WarfareCommanderState.GetSm6ReadyCount);
        int airborneFriendly = Aircraft.Aircraft.All.Count(a => a != null && IsInstanceValid(a) && !a.IsDestroyed && !a.IsOnGround && a.Side == Side);
        var sortedAir = cwc.GetSortedAirTracks();
        int airHostile = sortedAir.Count(x => x.Tier == PidTier.Hostile && !x.IsFriendly);
        int airSuspect = sortedAir.Count(x => x.Tier == PidTier.Suspect && !x.IsFriendly);
        _bReadinessLbl.Text =
            $"Friendly Ships: {allShips.Count} ({aawShips.Count} AAW)  ·  Total SM-6 Ready: {totalSm6}\n" +
            $"Airborne Friendly Aircraft: {airborneFriendly}  ·  Air Tracks: {sortedAir.Count} ({airHostile} Hostile, {airSuspect} Suspect)";

        RefreshAewStrip();
        RefreshAirTrackLists(sortedAir);
    }

    private void RefreshAewStrip()
    {
        if (!_tabWContent.Visible) return;
        foreach (Node ch in _wAewBox.GetChildren()) ch.QueueFree();

        var friendlyAir = Aircraft.Aircraft.All
            .Where(a => a != null && IsInstanceValid(a) && !a.IsDestroyed && !a.IsOnGround && a.Side == Side)
            .ToList();

        if (friendlyAir.Count == 0)
        {
            _wAewBox.AddChild(MakeLbl("No friendly aircraft currently airborne.", 10, S.TextMuted));
            return;
        }

        foreach (var ac in friendlyAir.Take(5))
        {
            string rdr = ac.RadarEnabled ? "RDR ON" : "EMCON";
            float fuelFrac = ac.Fuel != null
                ? (ac.Fuel.InternalFuelKg + ac.Fuel.ExternalFuelKg) / Mathf.Max(ac.Fuel.MaxInternalFuelKg + ac.Fuel.MaxExternalFuelKg, 1f)
                : 0f;
            string fuelStr = ac.Fuel != null ? $" · FUEL {fuelFrac * 100f:0}%" : "";
            var btn = S.MakeButton($"{ac.Callsign}  [{rdr}{fuelStr}]  {ac.MissionStatus}", S.Friendly);
            btn.Alignment = HorizontalAlignment.Left;
            btn.CustomMinimumSize = new Vector2(0, 22);
            var captured = ac;
            btn.Pressed += () => FriendlyAircraftSelected?.Invoke(captured);
            _wAewBox.AddChild(btn);
        }
    }

    private void RefreshAirTrackLists(List<(RadarTrack Track, PidTier Tier, bool IsFriendly, float RangeNm, string Zone)> sorted = null)
    {
        var cwc = WarfareCommanderState.ForSide(Side);
        sorted ??= cwc.GetSortedAirTracks();

        _wAllTracksBtn.Text = sorted.Count > 10
            ? $"VIEW ALL AIR TRACKS ({sorted.Count} TOTAL · {sorted.Count - 10} MORE)"
            : $"VIEW ALL AIR TRACKS ({sorted.Count})";

        if (_tabWContent.Visible)
        {
            foreach (Node ch in _wTop10Box.GetChildren()) ch.QueueFree();
            if (sorted.Count == 0)
            {
                _wTop10Box.AddChild(MakeLbl("No live air tracks on picture.", 10, S.TextMuted));
            }
            else
            {
                foreach (var entry in sorted.Take(10))
                    _wTop10Box.AddChild(BuildAirTrackRow(entry.Track, entry.Tier, entry.IsFriendly, entry.RangeNm, entry.Zone));
            }
        }

        if (_allTracksPanel.Visible)
        {
            _allTracksHeaderLbl.Text = $"ALL KNOWN AIR TRACKS ({sorted.Count})";
            foreach (Node ch in _allTracksListBox.GetChildren()) ch.QueueFree();
            if (sorted.Count == 0)
            {
                _allTracksListBox.AddChild(MakeLbl("No live air tracks on picture.", 10, S.TextMuted));
            }
            else
            {
                for (int i = 0; i < sorted.Count; i++)
                {
                    var e = sorted[i];
                    _allTracksListBox.AddChild(BuildAirTrackRow(e.Track, e.Tier, e.IsFriendly, e.RangeNm, e.Zone, indexPrefix: $"{i + 1,2}. "));
                }
            }
        }
    }

    private Button BuildAirTrackRow(RadarTrack t, PidTier tier, bool isFriendly, float rangeNm, string zone, string indexPrefix = "")
    {
        Color col = isFriendly ? S.Friendly : tier switch
        {
            PidTier.Hostile => S.Hostile,
            PidTier.Suspect => S.Unknown,
            PidTier.Neutral => S.Neutral,
            _ => S.TextPrimary,
        };
        string tierStr = WarfareCommanderState.TierLabel(tier, isFriendly);
        float altFt = t.AltitudeM * 3.28084f;
        float spdKn = t.Velocity.Length() * 1.94384f;
        string txt = $"{indexPrefix}{t.Name}  [{tierStr,-7}]  {zone,-4}  {rangeNm,5:0.1} NM  {altFt,5:0} ft  {spdKn,3:0} kn  TQ{t.TrackQuality}";
        var btn = S.MakeButton(txt, col);
        btn.Alignment = HorizontalAlignment.Left;
        btn.CustomMinimumSize = new Vector2(0, 22);
        var captured = t;
        btn.Pressed += () => AirTrackSelected?.Invoke(captured);
        return btn;
    }

    private static void SyncShipDropdown(OptionButton opt, List<Ship> backing, List<Ship> ships, Ship selected, bool includeSm6Count)
    {
        if (opt == null) return;
        // Skip rebuilding while user has the popup open to prevent dropdown flicker
        if (opt.GetPopup().Visible) return;

        bool listChanged = backing.Count != ships.Count;
        if (!listChanged)
        {
            for (int i = 0; i < ships.Count; i++)
                if (backing[i] != ships[i]) { listChanged = true; break; }
        }

        if (listChanged || opt.ItemCount != ships.Count + 1)
        {
            backing.Clear();
            backing.AddRange(ships);
            opt.Clear();
            opt.AddItem("(None)", 0);
            for (int i = 0; i < ships.Count; i++)
                opt.AddItem(FormatShipOption(ships[i], includeSm6Count), i + 1);
        }
        else if (includeSm6Count)
        {
            // Update SM-6 counts in-place without closing/flickering
            for (int i = 0; i < ships.Count; i++)
                opt.SetItemText(i + 1, FormatShipOption(ships[i], true));
        }

        int targetIdx = 0;
        if (selected != null)
        {
            int found = backing.IndexOf(selected);
            if (found >= 0) targetIdx = found + 1;
        }
        if (opt.Selected != targetIdx)
            opt.Select(targetIdx);
    }

    private static string FormatShipOption(Ship s, bool includeSm6Count)
    {
        if (!includeSm6Count) return s.Name;
        int sm6 = WarfareCommanderState.GetSm6ReadyCount(s);
        return sm6 > 0 ? $"{s.Name} ({sm6} SM-6)" : $"{s.Name} (WINCHESTER)";
    }

    private static Ship PickShip(List<Ship> backing, int optIndex)
    {
        int i = optIndex - 1;
        return (i >= 0 && i < backing.Count) ? backing[i] : null;
    }

    private static Label MakeLbl(string text, int size, Color col) => S.MakeLabel(text, size, col);

    private static Control MakeRule() => new ColorRect
    {
        Color = S.Divider,
        CustomMinimumSize = new Vector2(0, 1),
        SizeFlagsHorizontal = SizeFlags.ExpandFill,
    };

    private static OptionButton MakeOptionButton()
    {
        var opt = new OptionButton
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(180, 24),
        };
        opt.AddThemeFontSizeOverride("font_size", 11);
        return opt;
    }

    private static CheckBox MakeCheck(string text, Color col, Action<bool> onChanged)
    {
        var cb = new CheckBox { Text = text };
        cb.AddThemeFontSizeOverride("font_size", 11);
        cb.AddThemeColorOverride("font_color", col);
        cb.Toggled += on => onChanged(on);
        return cb;
    }

    private static SpinBox MakeNmSpin(float min, float max, float initial, Action<float> onChanged)
    {
        var sp = new SpinBox
        {
            MinValue = min,
            MaxValue = max,
            Step = 1,
            Value = initial,
            CustomMinimumSize = new Vector2(64, 24),
        };
        sp.ValueChanged += v => onChanged((float)v);
        return sp;
    }
}
