using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using NavalWargame.Aircraft.Airbase;
using NavalWargame.Sensors.Emcon;
using NavalWargame.Sensors.Esm;
using NavalWargame.Sensors.Radar;
using NavalWargame.Sensors.Sonar;
using NavalWargame.Ships;
using NavalWargame.Ships.Ais;
using NavalWargame.Ships.Vision;
using NavalWargame.Weapons.Doctrine;
using NavalWargame.World;
using NavalWargame.World.Theater;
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

    /// <summary>Raised when the player clicks an air or surface track in the _W / _Z lists or popups.</summary>
    public event Action<RadarTrack> AirTrackSelected;
    /// <summary>Raised when the player clicks a friendly airborne aircraft in the AEW/CAP/ASW strip.</summary>
    public event Action<Aircraft.Aircraft> FriendlyAircraftSelected;
    /// <summary>Raised when the player clicks a friendly ship/sub in the _Z ASW/SAG strip.</summary>
    public event Action<Ship> FriendlyShipSelected;
    /// <summary>Raised when the player clicks a friendly helicopter in the _Z ASW strip.</summary>
    public event Action<Aircraft.Helicopter> FriendlyHeloSelected;
    /// <summary>Raised when the player clicks a subsurface bearing datum without a radar track.</summary>
    public event Action<Vector3> WorldFocusRequested;
    /// <summary>Raised when the player clicks DESIGNATE SAG in _Z.</summary>
    public event Action DesignateSagRequested;
    /// <summary>Raised when the player clicks SELECT SAG in _Z.</summary>
    public event Action SelectSagRequested;
    /// <summary>Raised when the player clicks DEFINE SCAR ZONE (DRAG ON MAP) in _Z.</summary>
    public event Action ScarZoneDrawRequested;
    /// <summary>Raised when the player clicks OPEN ATO BOARD inside {X}P (STWC).</summary>
    public event Action OpenAtoBoardRequested;
    /// <summary>Raised when the player clicks OPEN FIRE MISSION PLANNER inside {X}P (STWC).</summary>
    public event Action OpenFirePlannerRequested;
    /// <summary>Raised for brief tactical status notifications.</summary>
    public event Action<string> StatusMessage;

    private enum TabKind { BravoCwc, WhiskeyAmdc, ZuluScc, QuebecIwc, PapaStwc }
    private enum ZuluSubTab { PolicyCmd, AsuwSagScar, AswSonar }
    private enum QuebecSubTab { EmconCmd, EwElint, IsrLinksMetoc }
    private enum PapaSubTab { CmdRoe, TargetsTlam, AirStrikeSead }
    private TabKind _activeTab = TabKind.BravoCwc;
    private ZuluSubTab _zSubTab = ZuluSubTab.PolicyCmd;
    private QuebecSubTab _qSubTab = QuebecSubTab.EmconCmd;
    private PapaSubTab _pSubTab = PapaSubTab.CmdRoe;

    private PanelContainer _mainPanel;
    private Button _tabBBtn, _tabWBtn, _tabZBtn, _tabQBtn, _tabPBtn;
    private Control _tabBContent, _tabWContent, _tabZContent, _tabQContent, _tabPContent;

    // _B controls
    private Label _bHeaderLbl, _bFlagshipLbl, _wHeaderLbl, _zHeaderLbl, _qHeaderLbl, _pHeaderLbl, _wAmdcPriLbl, _zSccPriLbl, _qIwcPriLbl, _pStwcPriLbl, _aadAlertTitleLbl;
    private Button _bOpenWBtn, _bOpenZBtn, _bOpenQBtn, _bOpenPBtn;
    private OptionButton _bFlagshipOpt, _bHvuOpt;
    private Button _bAlrBtn;
    private Label _bAmdcSummaryLbl, _bAadSummaryLbl, _bSccSummaryLbl, _bIwcSummaryLbl, _bStwcSummaryLbl, _bReadinessLbl;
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

    // _Z (SCC) controls
    private Button _zSubPolicyBtn, _zSubAsuwBtn, _zSubAswBtn;
    private Control _zSubPolicyContent, _zSubAsuwContent, _zSubAswContent;
    private OptionButton _zSccPriOpt, _zSccAltOpt, _zAsuwPriOpt, _zAsuwSecOpt;
    private readonly List<Ship> _zSccPriList = new();
    private readonly List<Ship> _zSccAltList = new();
    private readonly List<Ship> _zAsuwPriList = new();
    private readonly List<Ship> _zAsuwSecList = new();
    private Button _zAsuwHoldBtn, _zAsuwTightBtn, _zAsuwFreeBtn;
    private CheckBox _zChkSurfHostile, _zChkSurfSuspect, _zChkSurfUnknown, _zChkSurfNeutral;
    private Button _zAswHoldBtn, _zAswTightBtn, _zAswFreeBtn;
    private Button _zSonarPassiveBtn, _zSonarDipBtn, _zSonarActiveBtn;
    private SpinBox _zAswScreenSpin, _zSurfExclSpin;
    private CheckBox _zShowSeaZonesChk;
    private Label _zSagSummaryLbl, _zScarSummaryLbl;
    private OptionButton _zScarAcOpt;
    private readonly List<Aircraft.Aircraft> _zScarAcList = new();
    private VBoxContainer _zScarAssignedBox;
    private VBoxContainer _zTop10SurfBox;
    private Button _zAllSurfBtn;
    private VBoxContainer _zAswAssetsBox, _zSubContactsBox;

    // Separate All Surface Tracks popup
    private PanelContainer _allSurfPanel;
    private VBoxContainer _allSurfListBox;
    private Label _allSurfHeaderLbl;

    // {X}Q (IWC) controls
    private Button _qSubEmconBtn, _qSubEwBtn, _qSubIsrBtn;
    private Control _qSubEmconContent, _qSubEwContent, _qSubIsrContent;
    private OptionButton _qIwcPriOpt, _qIwcAltOpt, _qNfuPriOpt, _qNfuSecOpt;
    private readonly List<Ship> _qIwcPriList = new();
    private readonly List<Ship> _qIwcAltList = new();
    private readonly List<Ship> _qNfuPriList = new();
    private readonly List<Ship> _qNfuSecList = new();
    private Button _qEmconAlphaBtn, _qEmconBravoBtn, _qEmconCharlieBtn, _qEmconDeltaBtn;
    private Button _qAisDarkBtn, _qAisNormBtn, _qAisSpoofBtn;
    private Button _qEaHoldBtn, _qEaDefBtn, _qEaOffBtn;
    private Button _qChaffHoldBtn, _qChaffDefBtn;
    private VBoxContainer _qTop10ElintBox;
    private Button _qAllElintBtn;
    private Label _qLinksLbl, _qSatvulLbl, _qMetocLbl;

    // Separate All ELINT Emitters popup
    private PanelContainer _allElintPanel;
    private VBoxContainer _allElintListBox;
    private Label _allElintHeaderLbl;

    // {X}P (STWC) controls
    private Button _pSubCmdBtn, _pSubTargetsBtn, _pSubAirBtn;
    private Control _pSubCmdContent, _pSubTargetsContent, _pSubAirContent;
    private OptionButton _pStwcPriOpt, _pStwcAltOpt;
    private readonly List<Ship> _pStwcPriList = new();
    private readonly List<Ship> _pStwcAltList = new();
    private Button _pStrikeHoldBtn, _pStrikeAuthBtn, _pStrikeFreeBtn;
    private Button _pColStrictBtn, _pColRelaxBtn;
    private CheckBox _pTotChk;
    private VBoxContainer _pTlamShootersBox, _pTop10TargetsBox, _pAirbasesBox;
    private Button _pAllTargetsBtn;
    private Label _pStrikeBdaLbl;

    // Separate All Shore Targets popup
    private PanelContainer _allTargetsPanel;
    private VBoxContainer _allTargetsListBox;
    private Label _allTargetsHeaderLbl;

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
        BuildAllSurfaceTracksPopup();
        BuildAllElintPopup();
        BuildAllTargetsPopup();
        BuildAadExhaustedAlert();

        _mainPanel.Visible = false;
        _allTracksPanel.Visible = false;
        _allSurfPanel.Visible = false;
        _allElintPanel.Visible = false;
        _allTargetsPanel.Visible = false;
        _aadAlertPanel.Visible = false;
        SelectTab(TabKind.BravoCwc);
        SelectZuluSubTab(ZuluSubTab.PolicyCmd);
        SelectQuebecSubTab(QuebecSubTab.EmconCmd);
        SelectPapaSubTab(PapaSubTab.CmdRoe);
    }

    public void ToggleMenu()
    {
        if (_mainPanel == null) return;
        _mainPanel.Visible = !_mainPanel.Visible;
        if (_mainPanel.Visible)
            RefreshAll();
        else
        {
            _allTracksPanel.Visible = false;
            _allSurfPanel.Visible = false;
            _allElintPanel.Visible = false;
            _allTargetsPanel.Visible = false;
        }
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
        if (_allSurfPanel != null) _allSurfPanel.Visible = false;
        if (_allElintPanel != null) _allElintPanel.Visible = false;
        if (_allTargetsPanel != null) _allTargetsPanel.Visible = false;
    }

    private void BuildMainPanel()
    {
        _mainPanel = new PanelContainer
        {
            Name = "CwcMainPanel",
            CustomMinimumSize = new Vector2(540f, 620f),
            MouseFilter = MouseFilterEnum.Stop,
        };
        _mainPanel.AddThemeStyleboxOverride("panel", S.PanelBox(S.PanelBorder, S.PanelBgDeep, 4, 0));
        _mainPanel.AnchorLeft = 0f;
        _mainPanel.AnchorTop = 0f;
        _mainPanel.OffsetLeft = 16f;
        _mainPanel.OffsetTop = 48f;
        _mainPanel.OffsetRight = 566f;
        _mainPanel.OffsetBottom = 710f;
        AddChild(_mainPanel);

        var outer = new VBoxContainer { MouseFilter = MouseFilterEnum.Pass };
        outer.AddThemeConstantOverride("separation", 0);
        _mainPanel.AddChild(outer);

        // Draggable Maritime Command System Header Bar
        var closeBtn = S.MakeNeutralButton("×");
        closeBtn.CustomMinimumSize = new Vector2(28, 26);
        closeBtn.Pressed += CloseMenu;

        var hdrBar = new PanelContainer();
        hdrBar.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = S.PanelHeaderBg,
            BorderColor = S.Divider,
            BorderWidthBottom = 1,
            ContentMarginLeft = 12, ContentMarginRight = 10, ContentMarginTop = 8, ContentMarginBottom = 8,
        });
        var hdr = new HBoxContainer();
        hdr.AddThemeConstantOverride("separation", 10);
        var embWrap = new CenterContainer { CustomMinimumSize = new Vector2(28, 28) };
        embWrap.AddChild(new CwcBrandAssets.EmblemControl(26f));
        hdr.AddChild(embWrap);
        var titleCol = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        titleCol.AddThemeConstantOverride("separation", 1);
        titleCol.AddChild(S.MakeSectionHeader("TASK GROUP COMMAND  /  CWC", S.CommandCyan));
        titleCol.AddChild(S.MakeHeading("Composite Warfare Commander", 18, S.TextPrimary, bold: true));
        hdr.AddChild(titleCol);
        hdr.AddChild(closeBtn);
        hdrBar.AddChild(hdr);
        S.MakeDraggable(_mainPanel, hdrBar);
        outer.AddChild(hdrBar);

        var bodyMargin = new MarginContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        bodyMargin.AddThemeConstantOverride("margin_left", 12);
        bodyMargin.AddThemeConstantOverride("margin_right", 12);
        bodyMargin.AddThemeConstantOverride("margin_top", 10);
        bodyMargin.AddThemeConstantOverride("margin_bottom", 12);
        outer.AddChild(bodyMargin);

        var root = new VBoxContainer { MouseFilter = MouseFilterEnum.Pass, SizeFlagsVertical = SizeFlags.ExpandFill };
        root.AddThemeConstantOverride("separation", 8);
        bodyMargin.AddChild(root);

        // Tab Bar: PB (CWC) | PW (AMDC) | PZ (SCC) | PQ (IWC) | PP (STWC) — neutral chrome, cyan active state
        var tabBar = new HBoxContainer();
        tabBar.AddThemeConstantOverride("separation", 4);
        root.AddChild(tabBar);

        _tabBBtn = S.MakeNeutralButton("_B  CWC", active: true);
        _tabBBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _tabBBtn.Pressed += () => SelectTab(TabKind.BravoCwc);
        tabBar.AddChild(_tabBBtn);

        _tabWBtn = S.MakeNeutralButton("_W  AMDC");
        _tabWBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _tabWBtn.Pressed += () => SelectTab(TabKind.WhiskeyAmdc);
        tabBar.AddChild(_tabWBtn);

        _tabZBtn = S.MakeNeutralButton("PZ  SCC");
        _tabZBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _tabZBtn.Pressed += () => SelectTab(TabKind.ZuluScc);
        tabBar.AddChild(_tabZBtn);

        _tabQBtn = S.MakeNeutralButton("PQ  IWC");
        _tabQBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _tabQBtn.Pressed += () => SelectTab(TabKind.QuebecIwc);
        tabBar.AddChild(_tabQBtn);

        _tabPBtn = S.MakeNeutralButton("PP  STWC");
        _tabPBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _tabPBtn.Pressed += () => SelectTab(TabKind.PapaStwc);
        tabBar.AddChild(_tabPBtn);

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
        _tabQContent = BuildQuebecTab();
        _tabPContent = BuildPapaTab();

        host.AddChild(_tabBContent);
        host.AddChild(_tabWContent);
        host.AddChild(_tabZContent);
        host.AddChild(_tabQContent);
        host.AddChild(_tabPContent);
    }

    private Control BuildBravoTab()
    {
        var box = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        box.AddThemeConstantOverride("separation", 10);

        _bHeaderLbl = S.MakeSectionHeader("PB  ·  COMPOSITE WARFARE COMMANDER (CWC)", S.CommandCyan);
        box.AddChild(_bHeaderLbl);
        var desc = MakeLbl("Overall force commander. Designate the CWC Flagship and High Value Unit (HVU) anchoring defense zones.", 11, S.TextMuted);
        desc.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        box.AddChild(desc);

        // Command Designation card
        var desigCard = new PanelContainer();
        desigCard.AddThemeStyleboxOverride("panel", S.InsetBox(pad: 10));
        var desigCol = new VBoxContainer();
        desigCol.AddThemeConstantOverride("separation", 6);
        desigCol.AddChild(S.MakeSectionHeader("COMMAND DESIGNATION", S.TextMuted));

        var grid = new GridContainer { Columns = 2 };
        grid.AddThemeConstantOverride("h_separation", 8);
        grid.AddThemeConstantOverride("v_separation", 6);
        desigCol.AddChild(grid);

        _bFlagshipLbl = MakeLbl("CWC Flagship (PB):", 11, S.TextPrimary);
        grid.AddChild(_bFlagshipLbl);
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
        desigCard.AddChild(desigCol);
        box.AddChild(desigCard);

        box.AddChild(S.MakeSectionHeader("ACCEPTABLE LEVEL OF RISK (ALR)", S.TextMuted));
        _bAlrBtn = S.MakeSemanticButton("ALR: STANDARD (AIRCRAFT AVOID HOSTILE SAMs)", S.ButtonKind.Ready);
        _bAlrBtn.Pressed += () =>
        {
            var cwc = WarfareCommanderState.ForSide(Side);
            cwc.AcceptableRiskOverride = !cwc.AcceptableRiskOverride;
            StatusMessage?.Invoke(cwc.AcceptableRiskOverride
                ? "_B CWC: ALR OVERRIDE ACTIVE — Aircraft authorized to press inside hostile SAM envelopes."
                : "_B CWC: ALR STANDARD — Aircraft will stay clear of hostile warship SAM envelopes.");
            RefreshAll();
        };
        box.AddChild(_bAlrBtn);

        box.AddChild(MakeRule());
        box.AddChild(S.MakeSectionHeader("SUBORDINATE WARFARE COMMANDERS", S.TextMuted));

        // Clean neutral subordinate commander cards (no red/green/amber role colors)
        var wCard = new PanelContainer();
        wCard.AddThemeStyleboxOverride("panel", S.InsetBox(pad: 8));
        var wCol = new VBoxContainer();
        wCol.AddThemeConstantOverride("separation", 4);
        _bAmdcSummaryLbl = MakeLbl("_W (AMDC): —", 11, S.TextPrimary);
        _bAmdcSummaryLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        wCol.AddChild(_bAmdcSummaryLbl);
        _bAadSummaryLbl = MakeLbl("_W Area Air Defense: —", 11, S.TextMuted);
        _bAadSummaryLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        wCol.AddChild(_bAadSummaryLbl);
        _bOpenWBtn = S.MakeNeutralButton("OPEN PW (AMDC) COMMAND MENU  ›");
        _bOpenWBtn.Alignment = HorizontalAlignment.Left;
        _bOpenWBtn.Pressed += () => SelectTab(TabKind.WhiskeyAmdc);
        wCol.AddChild(_bOpenWBtn);
        wCard.AddChild(wCol);
        box.AddChild(wCard);

        var zCard = new PanelContainer();
        zCard.AddThemeStyleboxOverride("panel", S.InsetBox(pad: 8));
        var zCol = new VBoxContainer();
        zCol.AddThemeConstantOverride("separation", 4);
        _bSccSummaryLbl = MakeLbl("PZ (SCC): —", 11, S.TextPrimary);
        _bSccSummaryLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        zCol.AddChild(_bSccSummaryLbl);
        _bOpenZBtn = S.MakeNeutralButton("OPEN PZ (SCC) COMMAND MENU  ›");
        _bOpenZBtn.Alignment = HorizontalAlignment.Left;
        _bOpenZBtn.Pressed += () => SelectTab(TabKind.ZuluScc);
        zCol.AddChild(_bOpenZBtn);
        zCard.AddChild(zCol);
        box.AddChild(zCard);

        var qCard = new PanelContainer();
        qCard.AddThemeStyleboxOverride("panel", S.InsetBox(pad: 8));
        var qCol = new VBoxContainer();
        qCol.AddThemeConstantOverride("separation", 4);
        _bIwcSummaryLbl = MakeLbl("PQ (IWC): —", 11, S.TextPrimary);
        _bIwcSummaryLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        qCol.AddChild(_bIwcSummaryLbl);
        _bOpenQBtn = S.MakeNeutralButton("OPEN PQ (IWC) COMMAND MENU  ›");
        _bOpenQBtn.Alignment = HorizontalAlignment.Left;
        _bOpenQBtn.Pressed += () => SelectTab(TabKind.QuebecIwc);
        qCol.AddChild(_bOpenQBtn);
        qCard.AddChild(qCol);
        box.AddChild(qCard);

        var pCard = new PanelContainer();
        pCard.AddThemeStyleboxOverride("panel", S.InsetBox(pad: 8));
        var pCol = new VBoxContainer();
        pCol.AddThemeConstantOverride("separation", 4);
        _bStwcSummaryLbl = MakeLbl("PP (STWC): —", 11, S.TextPrimary);
        _bStwcSummaryLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        pCol.AddChild(_bStwcSummaryLbl);
        _bOpenPBtn = S.MakeNeutralButton("OPEN PP (STWC) COMMAND MENU  ›");
        _bOpenPBtn.Alignment = HorizontalAlignment.Left;
        _bOpenPBtn.Pressed += () => SelectTab(TabKind.PapaStwc);
        pCol.AddChild(_bOpenPBtn);
        pCard.AddChild(pCol);
        box.AddChild(pCard);

        var readyCard = new PanelContainer();
        readyCard.AddThemeStyleboxOverride("panel", S.InsetBox(pad: 10));
        var readyCol = new VBoxContainer();
        readyCol.AddThemeConstantOverride("separation", 4);
        readyCol.AddChild(S.MakeSectionHeader("FORCE READINESS", S.TextMuted));
        _bReadinessLbl = S.MakeMonoLabel("—", 11, S.TextPrimary);
        _bReadinessLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        readyCol.AddChild(_bReadinessLbl);
        readyCard.AddChild(readyCol);
        box.AddChild(readyCard);

        return box;
    }

    private Control BuildWhiskeyTab()
    {
        var box = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        box.AddThemeConstantOverride("separation", 7);

        _wHeaderLbl = MakeLbl("PW · AIR & MISSILE DEFENSE COMMANDER (AMDC)", 12, S.RouteCyan);
        box.AddChild(_wHeaderLbl);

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

        _wAmdcPriLbl = MakeLbl("AMDC Primary (PW):", 11, S.TextPrimary);
        cmdGrid.AddChild(_wAmdcPriLbl);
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
        box.AddThemeConstantOverride("separation", 6);

        _zHeaderLbl = MakeLbl("PZ · SEA COMBAT COMMANDER (SCC)", 12, S.Unknown);
        box.AddChild(_zHeaderLbl);

        // Sub-tab bar to keep _Z compact and scannable
        var subBar = new HBoxContainer();
        subBar.AddThemeConstantOverride("separation", 4);
        box.AddChild(subBar);

        _zSubPolicyBtn = S.MakeButton("POLICY & CMD", S.Unknown);
        _zSubPolicyBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _zSubPolicyBtn.Pressed += () => SelectZuluSubTab(ZuluSubTab.PolicyCmd);
        subBar.AddChild(_zSubPolicyBtn);

        _zSubAsuwBtn = S.MakeButton("ASuW · SAG · SCAR", S.Hostile);
        _zSubAsuwBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _zSubAsuwBtn.Pressed += () => SelectZuluSubTab(ZuluSubTab.AsuwSagScar);
        subBar.AddChild(_zSubAsuwBtn);

        _zSubAswBtn = S.MakeButton("ASW & SONAR", S.RouteCyan);
        _zSubAswBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _zSubAswBtn.Pressed += () => SelectZuluSubTab(ZuluSubTab.AswSonar);
        subBar.AddChild(_zSubAswBtn);

        box.AddChild(MakeRule());

        _zSubPolicyContent = BuildZuluPolicySubTab();
        _zSubAsuwContent = BuildZuluAsuwSubTab();
        _zSubAswContent = BuildZuluAswSubTab();

        box.AddChild(_zSubPolicyContent);
        box.AddChild(_zSubAsuwContent);
        box.AddChild(_zSubAswContent);
        return box;
    }

    private Control BuildZuluPolicySubTab()
    {
        var box = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        box.AddThemeConstantOverride("separation", 6);

        // SCC Primary & Alternate
        var cmdGrid = new GridContainer { Columns = 2 };
        cmdGrid.AddThemeConstantOverride("h_separation", 8);
        cmdGrid.AddThemeConstantOverride("v_separation", 5);
        box.AddChild(cmdGrid);

        _zSccPriLbl = MakeLbl("SCC Primary (PZ):", 11, S.TextPrimary);
        cmdGrid.AddChild(_zSccPriLbl);
        _zSccPriOpt = MakeOptionButton();
        _zSccPriOpt.ItemSelected += idx =>
        {
            if (_suppressSignals) return;
            WarfareCommanderState.ForSide(Side).SccPrimary = PickShip(_zSccPriList, (int)idx);
            RefreshAll();
        };
        cmdGrid.AddChild(_zSccPriOpt);

        cmdGrid.AddChild(MakeLbl("SCC Alternate:", 11, S.TextPrimary));
        _zSccAltOpt = MakeOptionButton();
        _zSccAltOpt.ItemSelected += idx =>
        {
            if (_suppressSignals) return;
            WarfareCommanderState.ForSide(Side).SccAlternate = PickShip(_zSccAltList, (int)idx);
            RefreshAll();
        };
        cmdGrid.AddChild(_zSccAltOpt);

        cmdGrid.AddChild(MakeLbl("ASuW Firing Primary:", 11, S.Unknown));
        _zAsuwPriOpt = MakeOptionButton();
        _zAsuwPriOpt.ItemSelected += idx =>
        {
            if (_suppressSignals) return;
            var chosen = PickShip(_zAsuwPriList, (int)idx);
            WarfareCommanderState.ForSide(Side).SetAsuwPrimary(chosen);
            if (chosen != null) StatusMessage?.Invoke($"_Z SCC: {chosen.Name} designated Primary ASuW firing unit.");
            RefreshAll();
        };
        cmdGrid.AddChild(_zAsuwPriOpt);

        cmdGrid.AddChild(MakeLbl("ASuW Firing Secondary:", 11, S.Unknown));
        _zAsuwSecOpt = MakeOptionButton();
        _zAsuwSecOpt.ItemSelected += idx =>
        {
            if (_suppressSignals) return;
            var chosen = PickShip(_zAsuwSecList, (int)idx);
            WarfareCommanderState.ForSide(Side).SetAsuwSecondary(chosen);
            if (chosen != null) StatusMessage?.Invoke($"_Z SCC: {chosen.Name} designated Secondary ASuW firing unit.");
            RefreshAll();
        };
        cmdGrid.AddChild(_zAsuwSecOpt);

        box.AddChild(MakeRule());

        // ASuW Weapons Policy
        box.AddChild(MakeLbl("ASuW WEAPONS POLICY (SURFACE)", 10, S.TextMuted));
        var asuwRow = new HBoxContainer();
        asuwRow.AddThemeConstantOverride("separation", 4);
        box.AddChild(asuwRow);
        _zAsuwHoldBtn = S.MakeButton("WEAPONS HOLD", S.Friendly);
        _zAsuwTightBtn = S.MakeButton("WEAPONS TIGHT", S.Unknown);
        _zAsuwFreeBtn = S.MakeButton("WEAPONS FREE", S.Hostile);
        _zAsuwHoldBtn.SizeFlagsHorizontal = _zAsuwTightBtn.SizeFlagsHorizontal = _zAsuwFreeBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _zAsuwHoldBtn.Pressed += () => { WarfareCommanderState.ForSide(Side).AsuwWeaponsPolicy = RoeState.WeaponsHold; RefreshPolicyButtons(); };
        _zAsuwTightBtn.Pressed += () => { WarfareCommanderState.ForSide(Side).AsuwWeaponsPolicy = RoeState.WeaponsTight; RefreshPolicyButtons(); };
        _zAsuwFreeBtn.Pressed += () => { WarfareCommanderState.ForSide(Side).AsuwWeaponsPolicy = RoeState.WeaponsFree; RefreshPolicyButtons(); };
        asuwRow.AddChild(_zAsuwHoldBtn);
        asuwRow.AddChild(_zAsuwTightBtn);
        asuwRow.AddChild(_zAsuwFreeBtn);

        var surfDispRow = new HBoxContainer();
        surfDispRow.AddThemeConstantOverride("separation", 10);
        box.AddChild(surfDispRow);
        _zChkSurfHostile = MakeCheck("Hostile", S.Hostile, on => { WarfareCommanderState.ForSide(Side).AutoEngageSurfaceHostile = on; });
        _zChkSurfSuspect = MakeCheck("Suspect", S.Unknown, on => { WarfareCommanderState.ForSide(Side).AutoEngageSurfaceSuspect = on; });
        _zChkSurfUnknown = MakeCheck("Unknown", S.TextPrimary, on => { WarfareCommanderState.ForSide(Side).AutoEngageSurfaceUnknown = on; });
        _zChkSurfNeutral = MakeCheck("Neutral", S.Neutral, on => { WarfareCommanderState.ForSide(Side).AutoEngageSurfaceNeutral = on; });
        surfDispRow.AddChild(_zChkSurfHostile);
        surfDispRow.AddChild(_zChkSurfSuspect);
        surfDispRow.AddChild(_zChkSurfUnknown);
        surfDispRow.AddChild(_zChkSurfNeutral);

        box.AddChild(MakeRule());

        // ASW Weapons Policy
        box.AddChild(MakeLbl("ASW WEAPONS POLICY (SUBSURFACE)", 10, S.TextMuted));
        var aswRow = new HBoxContainer();
        aswRow.AddThemeConstantOverride("separation", 4);
        box.AddChild(aswRow);
        _zAswHoldBtn = S.MakeButton("WEAPONS HOLD", S.Friendly);
        _zAswTightBtn = S.MakeButton("WEAPONS TIGHT", S.Unknown);
        _zAswFreeBtn = S.MakeButton("WEAPONS FREE", S.Hostile);
        _zAswHoldBtn.SizeFlagsHorizontal = _zAswTightBtn.SizeFlagsHorizontal = _zAswFreeBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _zAswHoldBtn.Pressed += () => { WarfareCommanderState.ForSide(Side).AswWeaponsPolicy = RoeState.WeaponsHold; RefreshPolicyButtons(); };
        _zAswTightBtn.Pressed += () => { WarfareCommanderState.ForSide(Side).AswWeaponsPolicy = RoeState.WeaponsTight; RefreshPolicyButtons(); };
        _zAswFreeBtn.Pressed += () => { WarfareCommanderState.ForSide(Side).AswWeaponsPolicy = RoeState.WeaponsFree; RefreshPolicyButtons(); };
        aswRow.AddChild(_zAswHoldBtn);
        aswRow.AddChild(_zAswTightBtn);
        aswRow.AddChild(_zAswFreeBtn);

        // Active Sonar Policy
        box.AddChild(MakeLbl("ACTIVE SONAR EMISSION POLICY", 10, S.TextMuted));
        var sonarRow = new HBoxContainer();
        sonarRow.AddThemeConstantOverride("separation", 4);
        box.AddChild(sonarRow);
        _zSonarPassiveBtn = S.MakeButton("PASSIVE ONLY", S.Friendly);
        _zSonarDipBtn = S.MakeButton("DIPPING / BUOYS", S.RouteCyan);
        _zSonarActiveBtn = S.MakeButton("ACTIVE AUTH", S.Unknown);
        _zSonarPassiveBtn.SizeFlagsHorizontal = _zSonarDipBtn.SizeFlagsHorizontal = _zSonarActiveBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _zSonarPassiveBtn.Pressed += () => SetSonarPolicy(ActiveSonarPolicy.PassiveOnly);
        _zSonarDipBtn.Pressed += () => SetSonarPolicy(ActiveSonarPolicy.DippingAndBuoysOnly);
        _zSonarActiveBtn.Pressed += () => SetSonarPolicy(ActiveSonarPolicy.ActiveAuthorized);
        sonarRow.AddChild(_zSonarPassiveBtn);
        sonarRow.AddChild(_zSonarDipBtn);
        sonarRow.AddChild(_zSonarActiveBtn);

        box.AddChild(MakeRule());

        // Sea Defense Zones
        var seaHdr = new HBoxContainer();
        box.AddChild(seaHdr);
        var seaLbl = MakeLbl("SEA DEFENSE ZONES AROUND HVU (NM)", 10, S.TextMuted);
        seaLbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        seaHdr.AddChild(seaLbl);
        _zShowSeaZonesChk = MakeCheck("Show on Map", S.Unknown, on => { WarfareCommanderState.ForSide(Side).ShowSeaZonesOnMap = on; });
        seaHdr.AddChild(_zShowSeaZonesChk);

        var seaRow = new HBoxContainer();
        seaRow.AddThemeConstantOverride("separation", 8);
        box.AddChild(seaRow);
        seaRow.AddChild(MakeLbl("ASW Screen:", 11, S.RouteCyan));
        _zAswScreenSpin = MakeNmSpin(3, 60, 15, v => WarfareCommanderState.ForSide(Side).AswScreenNm = v);
        seaRow.AddChild(_zAswScreenSpin);
        seaRow.AddChild(MakeLbl("Surface Excl:", 11, S.Unknown));
        _zSurfExclSpin = MakeNmSpin(10, 150, 40, v => WarfareCommanderState.ForSide(Side).SurfaceExclusionNm = v);
        seaRow.AddChild(_zSurfExclSpin);

        return box;
    }

    private Control BuildZuluAsuwSubTab()
    {
        var box = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        box.AddThemeConstantOverride("separation", 6);

        // 1. Surface Action Group (SAG)
        box.AddChild(MakeLbl("SURFACE ACTION GROUP (SAG)", 10, S.Unknown));
        _zSagSummaryLbl = MakeLbl("No SAG designated.", 11, S.TextPrimary);
        _zSagSummaryLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        box.AddChild(_zSagSummaryLbl);

        var sagRow = new HBoxContainer();
        sagRow.AddThemeConstantOverride("separation", 4);
        box.AddChild(sagRow);

        var desSagBtn = S.MakeButton("DESIGNATE SAG", S.Unknown, primary: true);
        desSagBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        desSagBtn.Pressed += () => DesignateSagRequested?.Invoke();
        sagRow.AddChild(desSagBtn);

        var selSagBtn = S.MakeButton("SELECT SAG", S.Friendly);
        selSagBtn.Pressed += () => SelectSagRequested?.Invoke();
        sagRow.AddChild(selSagBtn);

        var clrSagBtn = S.MakeButton("CLEAR", S.TextMuted);
        clrSagBtn.Pressed += () =>
        {
            WarfareCommanderState.ForSide(Side).SagGroup = null;
            StatusMessage?.Invoke("_Z SCC: SAG designation cleared.");
            RefreshAll();
        };
        sagRow.AddChild(clrSagBtn);

        box.AddChild(MakeRule());

        // 2. SCAR Mission Zone
        box.AddChild(MakeLbl("SCAR MISSION ZONE (STRIKE COORDINATION & RECON)", 10, S.Hostile));
        _zScarSummaryLbl = MakeLbl("No SCAR zone defined.", 11, S.TextPrimary);
        _zScarSummaryLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        box.AddChild(_zScarSummaryLbl);

        var scarBtnRow = new HBoxContainer();
        scarBtnRow.AddThemeConstantOverride("separation", 4);
        box.AddChild(scarBtnRow);

        var drawScarBtn = S.MakeButton("DEFINE SCAR ZONE (DRAG ON MAP)", S.Hostile, primary: true);
        drawScarBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        drawScarBtn.Pressed += () => ScarZoneDrawRequested?.Invoke();
        scarBtnRow.AddChild(drawScarBtn);

        var clrScarBtn = S.MakeButton("CLEAR SCAR", S.TextMuted);
        clrScarBtn.Pressed += () =>
        {
            WarfareCommanderState.ForSide(Side).ClearScarZone();
            StatusMessage?.Invoke("_Z SCC: SCAR mission zone cleared.");
            RefreshAll();
        };
        scarBtnRow.AddChild(clrScarBtn);

        var scarAssignRow = new HBoxContainer();
        scarAssignRow.AddThemeConstantOverride("separation", 4);
        box.AddChild(scarAssignRow);

        _zScarAcOpt = MakeOptionButton();
        scarAssignRow.AddChild(_zScarAcOpt);

        var assignScarBtn = S.MakeButton("ASSIGN TO SCAR", S.RouteCyan);
        assignScarBtn.Pressed += () =>
        {
            int idx = _zScarAcOpt.Selected - 1;
            if (idx >= 0 && idx < _zScarAcList.Count)
            {
                var ac = _zScarAcList[idx];
                var cwc = WarfareCommanderState.ForSide(Side);
                cwc.AssignAircraftToScar(ac);
                StatusMessage?.Invoke($"_Z SCC: {ac.Callsign} assigned to SCAR mission.");
                RefreshAll();
            }
        };
        scarAssignRow.AddChild(assignScarBtn);

        _zScarAssignedBox = new VBoxContainer();
        _zScarAssignedBox.AddThemeConstantOverride("separation", 2);
        box.AddChild(_zScarAssignedBox);

        box.AddChild(MakeRule());

        // 3. Top 10 Surface Tracks
        box.AddChild(MakeLbl("TOP 10 SURFACE TRACKS (THREAT PRIORITY & DISTANCE)", 10, S.Hostile));
        _zTop10SurfBox = new VBoxContainer();
        _zTop10SurfBox.AddThemeConstantOverride("separation", 3);
        box.AddChild(_zTop10SurfBox);

        _zAllSurfBtn = S.MakeButton("VIEW ALL SURFACE TRACKS (0)", S.Unknown);
        _zAllSurfBtn.Pressed += () =>
        {
            _allSurfPanel.Visible = !_allSurfPanel.Visible;
            if (_allSurfPanel.Visible) RefreshSurfaceTrackLists();
        };
        box.AddChild(_zAllSurfBtn);

        return box;
    }

    private Control BuildZuluAswSubTab()
    {
        var box = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        box.AddThemeConstantOverride("separation", 6);

        box.AddChild(MakeLbl("ASW ASSETS (SSN · MH-60R · P-8A)", 10, S.RouteCyan));
        _zAswAssetsBox = new VBoxContainer();
        _zAswAssetsBox.AddThemeConstantOverride("separation", 3);
        box.AddChild(_zAswAssetsBox);

        box.AddChild(MakeRule());

        box.AddChild(MakeLbl("SUBSURFACE / SONAR CONTACTS", 10, S.Hostile));
        _zSubContactsBox = new VBoxContainer();
        _zSubContactsBox.AddThemeConstantOverride("separation", 3);
        box.AddChild(_zSubContactsBox);

        return box;
    }

    private void BuildAllSurfaceTracksPopup()
    {
        _allSurfPanel = new PanelContainer
        {
            Name = "AllSurfaceTracksPopup",
            CustomMinimumSize = new Vector2(460f, 520f),
            MouseFilter = MouseFilterEnum.Stop,
        };
        _allSurfPanel.AddThemeStyleboxOverride("panel", S.PanelBox(S.Unknown, S.PanelBgDeep, 10, 12));
        _allSurfPanel.AnchorLeft = 0f;
        _allSurfPanel.AnchorTop = 0f;
        _allSurfPanel.OffsetLeft = 578f;
        _allSurfPanel.OffsetTop = 58f;
        _allSurfPanel.OffsetRight = 1048f;
        _allSurfPanel.OffsetBottom = 610f;
        AddChild(_allSurfPanel);

        var root = new VBoxContainer();
        root.AddThemeConstantOverride("separation", 6);
        _allSurfPanel.AddChild(root);

        var hdr = new HBoxContainer();
        root.AddChild(hdr);

        _allSurfHeaderLbl = MakeLbl("ALL KNOWN SURFACE TRACKS (0)", 12, S.Unknown);
        _allSurfHeaderLbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        hdr.AddChild(_allSurfHeaderLbl);

        var closeBtn = S.MakeButton("✕", S.Hostile);
        closeBtn.CustomMinimumSize = new Vector2(26, 22);
        closeBtn.Pressed += () => _allSurfPanel.Visible = false;
        hdr.AddChild(closeBtn);
        S.MakeDraggable(_allSurfPanel, hdr);

        root.AddChild(MakeRule());

        var scroll = new ScrollContainer
        {
            SizeFlagsVertical = SizeFlags.ExpandFill,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        root.AddChild(scroll);

        _allSurfListBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _allSurfListBox.AddThemeConstantOverride("separation", 3);
        scroll.AddChild(_allSurfListBox);
    }

    private void SelectZuluSubTab(ZuluSubTab sub)
    {
        _zSubTab = sub;
        _zSubPolicyContent.Visible = sub == ZuluSubTab.PolicyCmd;
        _zSubAsuwContent.Visible = sub == ZuluSubTab.AsuwSagScar;
        _zSubAswContent.Visible = sub == ZuluSubTab.AswSonar;

        StyleTabBtn(_zSubPolicyBtn, sub == ZuluSubTab.PolicyCmd, S.Unknown);
        StyleTabBtn(_zSubAsuwBtn, sub == ZuluSubTab.AsuwSagScar, S.Hostile);
        StyleTabBtn(_zSubAswBtn, sub == ZuluSubTab.AswSonar, S.RouteCyan);

        if (_mainPanel.Visible) RefreshAll();
    }

    private void SetSonarPolicy(ActiveSonarPolicy pol)
    {
        var cwc = WarfareCommanderState.ForSide(Side);
        cwc.SonarPolicy = pol;
        cwc.ApplyActiveSonarPolicy();
        StatusMessage?.Invoke($"{cwc.Callsign('Z')} SCC: Active sonar policy set to {pol}.");
        RefreshPolicyButtons();
    }

    private Control BuildQuebecTab()
    {
        var box = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        box.AddThemeConstantOverride("separation", 6);

        _qHeaderLbl = MakeLbl("PQ · INFORMATION WARFARE COMMANDER (IWC)", 12, S.Neutral);
        box.AddChild(_qHeaderLbl);

        var subBar = new HBoxContainer();
        subBar.AddThemeConstantOverride("separation", 4);
        box.AddChild(subBar);

        _qSubEmconBtn = S.MakeButton("EMCON & CMD", S.Neutral);
        _qSubEmconBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _qSubEmconBtn.Pressed += () => SelectQuebecSubTab(QuebecSubTab.EmconCmd);
        subBar.AddChild(_qSubEmconBtn);

        _qSubEwBtn = S.MakeButton("EW & ELINT", S.RouteCyan);
        _qSubEwBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _qSubEwBtn.Pressed += () => SelectQuebecSubTab(QuebecSubTab.EwElint);
        subBar.AddChild(_qSubEwBtn);

        _qSubIsrBtn = S.MakeButton("ISR · LINKS · METOC", S.Friendly);
        _qSubIsrBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _qSubIsrBtn.Pressed += () => SelectQuebecSubTab(QuebecSubTab.IsrLinksMetoc);
        subBar.AddChild(_qSubIsrBtn);

        box.AddChild(MakeRule());

        _qSubEmconContent = BuildQuebecEmconSubTab();
        _qSubEwContent = BuildQuebecEwSubTab();
        _qSubIsrContent = BuildQuebecIsrSubTab();

        box.AddChild(_qSubEmconContent);
        box.AddChild(_qSubEwContent);
        box.AddChild(_qSubIsrContent);
        return box;
    }

    private Control BuildQuebecEmconSubTab()
    {
        var box = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        box.AddThemeConstantOverride("separation", 6);

        var cmdGrid = new GridContainer { Columns = 2 };
        cmdGrid.AddThemeConstantOverride("h_separation", 8);
        cmdGrid.AddThemeConstantOverride("v_separation", 5);
        box.AddChild(cmdGrid);

        _qIwcPriLbl = MakeLbl("IWC Primary (PQ):", 11, S.TextPrimary);
        cmdGrid.AddChild(_qIwcPriLbl);
        _qIwcPriOpt = MakeOptionButton();
        _qIwcPriOpt.ItemSelected += idx =>
        {
            if (_suppressSignals) return;
            WarfareCommanderState.ForSide(Side).IwcPrimary = PickShip(_qIwcPriList, (int)idx);
            RefreshAll();
        };
        cmdGrid.AddChild(_qIwcPriOpt);

        cmdGrid.AddChild(MakeLbl("IWC Alternate:", 11, S.TextPrimary));
        _qIwcAltOpt = MakeOptionButton();
        _qIwcAltOpt.ItemSelected += idx =>
        {
            if (_suppressSignals) return;
            WarfareCommanderState.ForSide(Side).IwcAlternate = PickShip(_qIwcAltList, (int)idx);
            RefreshAll();
        };
        cmdGrid.AddChild(_qIwcAltOpt);

        box.AddChild(MakeRule());

        box.AddChild(MakeLbl("FLEET EMCON POSTURE (ALL FRIENDLY SHIPS & AIRCRAFT)", 10, S.TextMuted));
        var emconRow = new HBoxContainer();
        emconRow.AddThemeConstantOverride("separation", 4);
        box.AddChild(emconRow);

        _qEmconAlphaBtn = S.MakeButton("ALPHA · SILENT", S.Hostile);
        _qEmconBravoBtn = S.MakeButton("BRAVO · L16 ONLY", S.Unknown);
        _qEmconCharlieBtn = S.MakeButton("CHARLIE · BLINK", S.RouteCyan);
        _qEmconDeltaBtn = S.MakeButton("DELTA · FREE", S.HealthGood);
        _qEmconAlphaBtn.SizeFlagsHorizontal = _qEmconBravoBtn.SizeFlagsHorizontal =
            _qEmconCharlieBtn.SizeFlagsHorizontal = _qEmconDeltaBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _qEmconAlphaBtn.Pressed += () => SetFleetEmcon(EmconState.Alpha);
        _qEmconBravoBtn.Pressed += () => SetFleetEmcon(EmconState.Bravo);
        _qEmconCharlieBtn.Pressed += () => SetFleetEmcon(EmconState.Charlie);
        _qEmconDeltaBtn.Pressed += () => SetFleetEmcon(EmconState.Delta);
        emconRow.AddChild(_qEmconAlphaBtn);
        emconRow.AddChild(_qEmconBravoBtn);
        emconRow.AddChild(_qEmconCharlieBtn);
        emconRow.AddChild(_qEmconDeltaBtn);

        box.AddChild(MakeRule());

        box.AddChild(MakeLbl("FRIENDLY AIS TRANSPONDER POLICY", 10, S.TextMuted));
        var aisRow = new HBoxContainer();
        aisRow.AddThemeConstantOverride("separation", 4);
        box.AddChild(aisRow);

        _qAisDarkBtn = S.MakeButton("AIS DARK", S.Friendly);
        _qAisNormBtn = S.MakeButton("AIS NORMAL", S.Neutral);
        _qAisSpoofBtn = S.MakeButton("AIS DECEPTIVE", S.Unknown);
        _qAisDarkBtn.SizeFlagsHorizontal = _qAisNormBtn.SizeFlagsHorizontal = _qAisSpoofBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _qAisDarkBtn.Pressed += () => { WarfareCommanderState.ForSide(Side).ApplyFriendlyAisPolicy(AisMode.Dark); RefreshPolicyButtons(); };
        _qAisNormBtn.Pressed += () => { WarfareCommanderState.ForSide(Side).ApplyFriendlyAisPolicy(AisMode.Normal); RefreshPolicyButtons(); };
        _qAisSpoofBtn.Pressed += () => { WarfareCommanderState.ForSide(Side).ApplyFriendlyAisPolicy(AisMode.Spoofing); RefreshPolicyButtons(); };
        aisRow.AddChild(_qAisDarkBtn);
        aisRow.AddChild(_qAisNormBtn);
        aisRow.AddChild(_qAisSpoofBtn);

        return box;
    }

    private Control BuildQuebecEwSubTab()
    {
        var box = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        box.AddThemeConstantOverride("separation", 6);

        box.AddChild(MakeLbl("ELECTRONIC ATTACK (EA / JAMMING) POLICY", 10, S.TextMuted));
        var eaRow = new HBoxContainer();
        eaRow.AddThemeConstantOverride("separation", 4);
        box.AddChild(eaRow);

        _qEaHoldBtn = S.MakeButton("EA HOLD", S.Friendly);
        _qEaDefBtn = S.MakeButton("SELF-DEFENSE", S.Unknown);
        _qEaOffBtn = S.MakeButton("OFFENSIVE JAM", S.Hostile);
        _qEaHoldBtn.SizeFlagsHorizontal = _qEaDefBtn.SizeFlagsHorizontal = _qEaOffBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _qEaHoldBtn.Pressed += () => { WarfareCommanderState.ForSide(Side).EaPolicy = ElectronicAttackPolicy.Hold; RefreshPolicyButtons(); };
        _qEaDefBtn.Pressed += () => { WarfareCommanderState.ForSide(Side).EaPolicy = ElectronicAttackPolicy.SelfDefenseOnly; RefreshPolicyButtons(); };
        _qEaOffBtn.Pressed += () => { WarfareCommanderState.ForSide(Side).EaPolicy = ElectronicAttackPolicy.OffensiveJamming; RefreshPolicyButtons(); };
        eaRow.AddChild(_qEaHoldBtn);
        eaRow.AddChild(_qEaDefBtn);
        eaRow.AddChild(_qEaOffBtn);

        box.AddChild(MakeRule());

        // Nulka Firing Unit (NFU) & Chaff Policy
        box.AddChild(MakeLbl("NULKA FIRING UNIT (NFU) & CHAFF POLICY", 10, S.TextMuted));
        var nfuGrid = new GridContainer { Columns = 2 };
        nfuGrid.AddThemeConstantOverride("h_separation", 8);
        nfuGrid.AddThemeConstantOverride("v_separation", 4);
        box.AddChild(nfuGrid);

        nfuGrid.AddChild(MakeLbl("NFU Primary:", 11, S.RouteCyan));
        _qNfuPriOpt = MakeOptionButton();
        _qNfuPriOpt.ItemSelected += idx =>
        {
            if (_suppressSignals) return;
            var chosen = PickShip(_qNfuPriList, (int)idx);
            WarfareCommanderState.ForSide(Side).SetNfuPrimary(chosen);
            if (chosen != null) StatusMessage?.Invoke($"{WarfareCommanderState.ForSide(Side).Callsign('Q')} IWC: {chosen.Name} designated Primary NFU.");
            RefreshAll();
        };
        nfuGrid.AddChild(_qNfuPriOpt);

        nfuGrid.AddChild(MakeLbl("NFU Secondary:", 11, S.RouteCyan));
        _qNfuSecOpt = MakeOptionButton();
        _qNfuSecOpt.ItemSelected += idx =>
        {
            if (_suppressSignals) return;
            var chosen = PickShip(_qNfuSecList, (int)idx);
            WarfareCommanderState.ForSide(Side).SetNfuSecondary(chosen);
            RefreshAll();
        };
        nfuGrid.AddChild(_qNfuSecOpt);

        var chaffRow = new HBoxContainer();
        chaffRow.AddThemeConstantOverride("separation", 4);
        box.AddChild(chaffRow);
        _qChaffHoldBtn = S.MakeButton("CHAFF HOLD", S.Friendly);
        _qChaffDefBtn = S.MakeButton("CHAFF SELF-DEFENSE", S.Unknown);
        _qChaffHoldBtn.SizeFlagsHorizontal = _qChaffDefBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _qChaffHoldBtn.Pressed += () => { WarfareCommanderState.ForSide(Side).FleetChaffPolicy = ChaffPolicy.Hold; RefreshPolicyButtons(); };
        _qChaffDefBtn.Pressed += () => { WarfareCommanderState.ForSide(Side).FleetChaffPolicy = ChaffPolicy.SelfDefense; RefreshPolicyButtons(); };
        chaffRow.AddChild(_qChaffHoldBtn);
        chaffRow.AddChild(_qChaffDefBtn);

        box.AddChild(MakeRule());

        box.AddChild(MakeLbl("TOP 10 PASSIVE ELINT / ESM EMITTERS (BY THREAT CLASS)", 10, S.RouteCyan));
        _qTop10ElintBox = new VBoxContainer();
        _qTop10ElintBox.AddThemeConstantOverride("separation", 3);
        box.AddChild(_qTop10ElintBox);

        _qAllElintBtn = S.MakeButton("VIEW ALL ELINT EMITTERS (0)", S.RouteCyan);
        _qAllElintBtn.Pressed += () =>
        {
            _allElintPanel.Visible = !_allElintPanel.Visible;
            if (_allElintPanel.Visible) RefreshElintLists();
        };
        box.AddChild(_qAllElintBtn);

        return box;
    }

    private Control BuildQuebecIsrSubTab()
    {
        var box = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        box.AddThemeConstantOverride("separation", 7);

        box.AddChild(MakeLbl("TACTICAL DATA LINKS (LINK 16 / CEC)", 10, S.Friendly));
        _qLinksLbl = MakeLbl("—", 11, S.TextPrimary);
        _qLinksLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        box.AddChild(_qLinksLbl);

        box.AddChild(MakeRule());

        box.AddChild(MakeLbl("SATVUL & ISR / BDA COVERAGE", 10, S.Unknown));
        _qSatvulLbl = MakeLbl("—", 11, S.TextPrimary);
        _qSatvulLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        box.AddChild(_qSatvulLbl);

        box.AddChild(MakeRule());

        box.AddChild(MakeLbl("METOC & OCEANOGRAPHY", 10, S.RouteCyan));
        _qMetocLbl = MakeLbl("—", 11, S.TextPrimary);
        _qMetocLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        box.AddChild(_qMetocLbl);

        return box;
    }

    private void BuildAllElintPopup()
    {
        _allElintPanel = new PanelContainer
        {
            Name = "AllElintPopup",
            CustomMinimumSize = new Vector2(460f, 520f),
            MouseFilter = MouseFilterEnum.Stop,
        };
        _allElintPanel.AddThemeStyleboxOverride("panel", S.PanelBox(S.Neutral, S.PanelBgDeep, 10, 12));
        _allElintPanel.AnchorLeft = 0f;
        _allElintPanel.AnchorTop = 0f;
        _allElintPanel.OffsetLeft = 578f;
        _allElintPanel.OffsetTop = 58f;
        _allElintPanel.OffsetRight = 1048f;
        _allElintPanel.OffsetBottom = 610f;
        AddChild(_allElintPanel);

        var root = new VBoxContainer();
        root.AddThemeConstantOverride("separation", 6);
        _allElintPanel.AddChild(root);

        var hdr = new HBoxContainer();
        root.AddChild(hdr);

        _allElintHeaderLbl = MakeLbl("ALL PASSIVE ELINT / ESM EMITTERS (0)", 12, S.Neutral);
        _allElintHeaderLbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        hdr.AddChild(_allElintHeaderLbl);

        var closeBtn = S.MakeButton("✕", S.Hostile);
        closeBtn.CustomMinimumSize = new Vector2(26, 22);
        closeBtn.Pressed += () => _allElintPanel.Visible = false;
        hdr.AddChild(closeBtn);
        S.MakeDraggable(_allElintPanel, hdr);

        root.AddChild(MakeRule());

        var scroll = new ScrollContainer
        {
            SizeFlagsVertical = SizeFlags.ExpandFill,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        root.AddChild(scroll);

        _allElintListBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _allElintListBox.AddThemeConstantOverride("separation", 3);
        scroll.AddChild(_allElintListBox);
    }

    private void SelectQuebecSubTab(QuebecSubTab sub)
    {
        _qSubTab = sub;
        _qSubEmconContent.Visible = sub == QuebecSubTab.EmconCmd;
        _qSubEwContent.Visible = sub == QuebecSubTab.EwElint;
        _qSubIsrContent.Visible = sub == QuebecSubTab.IsrLinksMetoc;

        StyleTabBtn(_qSubEmconBtn, sub == QuebecSubTab.EmconCmd, S.Neutral);
        StyleTabBtn(_qSubEwBtn, sub == QuebecSubTab.EwElint, S.RouteCyan);
        StyleTabBtn(_qSubIsrBtn, sub == QuebecSubTab.IsrLinksMetoc, S.Friendly);

        if (_mainPanel.Visible) RefreshAll();
    }

    private void SetFleetEmcon(EmconState st)
    {
        var cwc = WarfareCommanderState.ForSide(Side);
        int units = cwc.ApplyFleetEmcon(st);
        StatusMessage?.Invoke($"{cwc.Callsign('Q')} IWC: Fleet EMCON set to {st.ToString().ToUpper()} ({units} units updated).");
        RefreshPolicyButtons();
        RefreshAll();
    }

    private Control BuildPapaTab()
    {
        var box = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        box.AddThemeConstantOverride("separation", 6);

        _pHeaderLbl = MakeLbl("PP · STRIKE WARFARE COMMANDER (STWC)", 12, S.Hostile);
        box.AddChild(_pHeaderLbl);

        var subBar = new HBoxContainer();
        subBar.AddThemeConstantOverride("separation", 4);
        box.AddChild(subBar);

        _pSubCmdBtn = S.MakeButton("CMD & STRIKE ROE", S.Hostile);
        _pSubCmdBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _pSubCmdBtn.Pressed += () => SelectPapaSubTab(PapaSubTab.CmdRoe);
        subBar.AddChild(_pSubCmdBtn);

        _pSubTargetsBtn = S.MakeButton("TARGETS & TLAM", S.Unknown);
        _pSubTargetsBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _pSubTargetsBtn.Pressed += () => SelectPapaSubTab(PapaSubTab.TargetsTlam);
        subBar.AddChild(_pSubTargetsBtn);

        _pSubAirBtn = S.MakeButton("AIR STRIKE & SEAD", S.RouteCyan);
        _pSubAirBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _pSubAirBtn.Pressed += () => SelectPapaSubTab(PapaSubTab.AirStrikeSead);
        subBar.AddChild(_pSubAirBtn);

        box.AddChild(MakeRule());

        _pSubCmdContent = BuildPapaCmdSubTab();
        _pSubTargetsContent = BuildPapaTargetsSubTab();
        _pSubAirContent = BuildPapaAirSubTab();

        box.AddChild(_pSubCmdContent);
        box.AddChild(_pSubTargetsContent);
        box.AddChild(_pSubAirContent);
        return box;
    }

    private Control BuildPapaCmdSubTab()
    {
        var box = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        box.AddThemeConstantOverride("separation", 6);

        var cmdGrid = new GridContainer { Columns = 2 };
        cmdGrid.AddThemeConstantOverride("h_separation", 8);
        cmdGrid.AddThemeConstantOverride("v_separation", 5);
        box.AddChild(cmdGrid);

        _pStwcPriLbl = MakeLbl("STWC Primary (PP):", 11, S.TextPrimary);
        cmdGrid.AddChild(_pStwcPriLbl);
        _pStwcPriOpt = MakeOptionButton();
        _pStwcPriOpt.ItemSelected += idx =>
        {
            if (_suppressSignals) return;
            WarfareCommanderState.ForSide(Side).StwcPrimary = PickShip(_pStwcPriList, (int)idx);
            RefreshAll();
        };
        cmdGrid.AddChild(_pStwcPriOpt);

        cmdGrid.AddChild(MakeLbl("STWC Alternate:", 11, S.TextPrimary));
        _pStwcAltOpt = MakeOptionButton();
        _pStwcAltOpt.ItemSelected += idx =>
        {
            if (_suppressSignals) return;
            WarfareCommanderState.ForSide(Side).StwcAlternate = PickShip(_pStwcAltList, (int)idx);
            RefreshAll();
        };
        cmdGrid.AddChild(_pStwcAltOpt);

        box.AddChild(MakeRule());

        box.AddChild(MakeLbl("STRIKE RELEASE POLICY", 10, S.TextMuted));
        var relRow = new HBoxContainer();
        relRow.AddThemeConstantOverride("separation", 4);
        box.AddChild(relRow);
        _pStrikeHoldBtn = S.MakeButton("STRIKE HOLD", S.Friendly);
        _pStrikeAuthBtn = S.MakeButton("AUTH TARGETS ONLY", S.Unknown);
        _pStrikeFreeBtn = S.MakeButton("STRIKE FREE", S.Hostile);
        _pStrikeHoldBtn.SizeFlagsHorizontal = _pStrikeAuthBtn.SizeFlagsHorizontal = _pStrikeFreeBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _pStrikeHoldBtn.Pressed += () => { WarfareCommanderState.ForSide(Side).StrikePolicy = StrikeReleasePolicy.StrikeHold; RefreshPolicyButtons(); };
        _pStrikeAuthBtn.Pressed += () => { WarfareCommanderState.ForSide(Side).StrikePolicy = StrikeReleasePolicy.AuthorizedOnly; RefreshPolicyButtons(); };
        _pStrikeFreeBtn.Pressed += () => { WarfareCommanderState.ForSide(Side).StrikePolicy = StrikeReleasePolicy.StrikeFree; RefreshPolicyButtons(); };
        relRow.AddChild(_pStrikeHoldBtn);
        relRow.AddChild(_pStrikeAuthBtn);
        relRow.AddChild(_pStrikeFreeBtn);

        box.AddChild(MakeLbl("COLLATERAL DAMAGE / NO-STRIKE POLICY", 10, S.TextMuted));
        var colRow = new HBoxContainer();
        colRow.AddThemeConstantOverride("separation", 4);
        box.AddChild(colRow);
        _pColStrictBtn = S.MakeButton("STRICT (NO CIVILIANS)", S.HealthGood);
        _pColRelaxBtn = S.MakeButton("RELAXED", S.Unknown);
        _pColStrictBtn.SizeFlagsHorizontal = _pColRelaxBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _pColStrictBtn.Pressed += () => { WarfareCommanderState.ForSide(Side).StrikeCollateral = CollateralPolicy.StrictNoCivilians; RefreshPolicyButtons(); };
        _pColRelaxBtn.Pressed += () => { WarfareCommanderState.ForSide(Side).StrikeCollateral = CollateralPolicy.Relaxed; RefreshPolicyButtons(); };
        colRow.AddChild(_pColStrictBtn);
        colRow.AddChild(_pColRelaxBtn);

        _pTotChk = MakeCheck("Synchronized Time-on-Target (TOT) Salvos", S.RouteCyan, on =>
        {
            WarfareCommanderState.ForSide(Side).SynchronizedTotEnabled = on;
        });
        box.AddChild(_pTotChk);

        box.AddChild(MakeRule());

        var toolsRow = new HBoxContainer();
        toolsRow.AddThemeConstantOverride("separation", 6);
        box.AddChild(toolsRow);

        var openAto = S.MakeButton("OPEN ATO BOARD", S.Friendly);
        openAto.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        openAto.Pressed += () => OpenAtoBoardRequested?.Invoke();
        toolsRow.AddChild(openAto);

        var openPlanner = S.MakeButton("OPEN FIRE PLANNER", S.Hostile);
        openPlanner.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        openPlanner.Pressed += () => OpenFirePlannerRequested?.Invoke();
        toolsRow.AddChild(openPlanner);

        return box;
    }

    private Control BuildPapaTargetsSubTab()
    {
        var box = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        box.AddThemeConstantOverride("separation", 6);

        box.AddChild(MakeLbl("TLAM / TOMAHAWK SHOOTERS", 10, S.Friendly));
        _pTlamShootersBox = new VBoxContainer();
        _pTlamShootersBox.AddThemeConstantOverride("separation", 3);
        box.AddChild(_pTlamShootersBox);

        box.AddChild(MakeRule());

        var hdrRow = new HBoxContainer();
        hdrRow.AddThemeConstantOverride("separation", 6);
        box.AddChild(hdrRow);
        var tLbl = MakeLbl("MASTER TARGET LIST (JIPTL · TOP 10 SHORE SITES)", 10, S.Hostile);
        tLbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        hdrRow.AddChild(tLbl);

        var execAllBtn = S.MakeButton("STRIKE AUTH", S.Hostile, primary: true);
        execAllBtn.Pressed += () =>
        {
            var cwc = WarfareCommanderState.ForSide(Side);
            int launched = 0;
            foreach (var e in cwc.GetEnemyShoreTargets())
            {
                if (!e.Authorized || e.Site.Operational01 <= 0.05f) continue;
                string msg = cwc.ExecuteTlamStrike(e.Site);
                StatusMessage?.Invoke(msg);
                if (msg.Contains("launching")) launched++;
            }
            if (launched == 0)
                StatusMessage?.Invoke($"{cwc.Callsign('P')} STWC: No authorized intact targets launched (check AUTH boxes & Strike Policy).");
            RefreshAll();
        };
        hdrRow.AddChild(execAllBtn);

        _pTop10TargetsBox = new VBoxContainer();
        _pTop10TargetsBox.AddThemeConstantOverride("separation", 3);
        box.AddChild(_pTop10TargetsBox);

        _pAllTargetsBtn = S.MakeButton("VIEW ALL SHORE TARGETS (0)", S.Unknown);
        _pAllTargetsBtn.Pressed += () =>
        {
            _allTargetsPanel.Visible = !_allTargetsPanel.Visible;
            if (_allTargetsPanel.Visible) RefreshShoreTargetLists();
        };
        box.AddChild(_pAllTargetsBtn);

        return box;
    }

    private Control BuildPapaAirSubTab()
    {
        var box = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        box.AddThemeConstantOverride("separation", 6);

        box.AddChild(MakeLbl("STRIKE BDA SUMMARY", 10, S.Unknown));
        _pStrikeBdaLbl = MakeLbl("—", 11, S.TextPrimary);
        _pStrikeBdaLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        box.AddChild(_pStrikeBdaLbl);

        box.AddChild(MakeRule());

        box.AddChild(MakeLbl("FRIENDLY AIRBASES & READY STRIKE / SEAD ASSETS", 10, S.RouteCyan));
        _pAirbasesBox = new VBoxContainer();
        _pAirbasesBox.AddThemeConstantOverride("separation", 3);
        box.AddChild(_pAirbasesBox);

        var atoBtn = S.MakeButton("OPEN ATO & AIR STRIKE BOARD →", S.Friendly);
        atoBtn.Pressed += () => OpenAtoBoardRequested?.Invoke();
        box.AddChild(atoBtn);

        return box;
    }

    private void BuildAllTargetsPopup()
    {
        _allTargetsPanel = new PanelContainer
        {
            Name = "AllShoreTargetsPopup",
            CustomMinimumSize = new Vector2(500f, 520f),
            MouseFilter = MouseFilterEnum.Stop,
        };
        _allTargetsPanel.AddThemeStyleboxOverride("panel", S.PanelBox(S.Hostile, S.PanelBgDeep, 10, 12));
        _allTargetsPanel.AnchorLeft = 0f;
        _allTargetsPanel.AnchorTop = 0f;
        _allTargetsPanel.OffsetLeft = 578f;
        _allTargetsPanel.OffsetTop = 58f;
        _allTargetsPanel.OffsetRight = 1088f;
        _allTargetsPanel.OffsetBottom = 610f;
        AddChild(_allTargetsPanel);

        var root = new VBoxContainer();
        root.AddThemeConstantOverride("separation", 6);
        _allTargetsPanel.AddChild(root);

        var hdr = new HBoxContainer();
        root.AddChild(hdr);

        _allTargetsHeaderLbl = MakeLbl("MASTER TARGET LIST · ALL SHORE TARGETS (0)", 12, S.Hostile);
        _allTargetsHeaderLbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        hdr.AddChild(_allTargetsHeaderLbl);

        var closeBtn = S.MakeButton("✕", S.Hostile);
        closeBtn.CustomMinimumSize = new Vector2(26, 22);
        closeBtn.Pressed += () => _allTargetsPanel.Visible = false;
        hdr.AddChild(closeBtn);
        S.MakeDraggable(_allTargetsPanel, hdr);

        root.AddChild(MakeRule());

        var scroll = new ScrollContainer
        {
            SizeFlagsVertical = SizeFlags.ExpandFill,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        root.AddChild(scroll);

        _allTargetsListBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _allTargetsListBox.AddThemeConstantOverride("separation", 3);
        scroll.AddChild(_allTargetsListBox);
    }

    private void SelectPapaSubTab(PapaSubTab sub)
    {
        _pSubTab = sub;
        _pSubCmdContent.Visible = sub == PapaSubTab.CmdRoe;
        _pSubTargetsContent.Visible = sub == PapaSubTab.TargetsTlam;
        _pSubAirContent.Visible = sub == PapaSubTab.AirStrikeSead;

        StyleTabBtn(_pSubCmdBtn, sub == PapaSubTab.CmdRoe, S.Hostile);
        StyleTabBtn(_pSubTargetsBtn, sub == PapaSubTab.TargetsTlam, S.Unknown);
        StyleTabBtn(_pSubAirBtn, sub == PapaSubTab.AirStrikeSead, S.RouteCyan);

        if (_mainPanel.Visible) RefreshAll();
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

        _aadAlertTitleLbl = MakeLbl("⚠  AMDC ALERT (PW): AREA AIR DEFENSE EXHAUSTED", 13, S.Hostile);
        vb.AddChild(_aadAlertTitleLbl);
        S.MakeDraggable(_aadAlertPanel, _aadAlertTitleLbl);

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
        _tabQContent.Visible = tab == TabKind.QuebecIwc;
        _tabPContent.Visible = tab == TabKind.PapaStwc;

        StyleTabBtn(_tabBBtn, tab == TabKind.BravoCwc, S.CommandCyan);
        StyleTabBtn(_tabWBtn, tab == TabKind.WhiskeyAmdc, S.CommandCyan);
        StyleTabBtn(_tabZBtn, tab == TabKind.ZuluScc, S.CommandCyan);
        StyleTabBtn(_tabQBtn, tab == TabKind.QuebecIwc, S.CommandCyan);
        StyleTabBtn(_tabPBtn, tab == TabKind.PapaStwc, S.CommandCyan);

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

        // Update dynamic callsign labels from the player's chosen Task Force prefix (e.g. PB / PW / PZ / PQ / PP)
        string csB = cwc.Callsign('B');
        string csW = cwc.Callsign('W');
        string csZ = cwc.Callsign('Z');
        string csQ = cwc.Callsign('Q');
        string csP = cwc.Callsign('P');
        if (_tabBBtn != null) _tabBBtn.Text = $"{csB}  CWC";
        if (_tabWBtn != null) _tabWBtn.Text = $"{csW}  AMDC";
        if (_tabZBtn != null) _tabZBtn.Text = $"{csZ}  SCC";
        if (_tabQBtn != null) _tabQBtn.Text = $"{csQ}  IWC";
        if (_tabPBtn != null) _tabPBtn.Text = $"{csP}  STWC";
        if (_bHeaderLbl != null) _bHeaderLbl.Text = $"{csB} · COMPOSITE WARFARE COMMANDER (CWC)";
        if (_bFlagshipLbl != null) _bFlagshipLbl.Text = $"CWC Flagship ({csB}):";
        if (_bOpenWBtn != null) _bOpenWBtn.Text = $"OPEN {csW} (AMDC) COMMAND MENU →";
        if (_bOpenZBtn != null) _bOpenZBtn.Text = $"OPEN {csZ} (SCC) COMMAND MENU →";
        if (_bOpenQBtn != null) _bOpenQBtn.Text = $"OPEN {csQ} (IWC) COMMAND MENU →";
        if (_bOpenPBtn != null) _bOpenPBtn.Text = $"OPEN {csP} (STWC) COMMAND MENU →";
        if (_wHeaderLbl != null) _wHeaderLbl.Text = $"{csW} · AIR & MISSILE DEFENSE COMMANDER (AMDC)";
        if (_wAmdcPriLbl != null) _wAmdcPriLbl.Text = $"AMDC Primary ({csW}):";
        if (_zHeaderLbl != null) _zHeaderLbl.Text = $"{csZ} · SEA COMBAT COMMANDER (SCC)";
        if (_zSccPriLbl != null) _zSccPriLbl.Text = $"SCC Primary ({csZ}):";
        if (_qHeaderLbl != null) _qHeaderLbl.Text = $"{csQ} · INFORMATION WARFARE COMMANDER (IWC)";
        if (_qIwcPriLbl != null) _qIwcPriLbl.Text = $"IWC Primary ({csQ}):";
        if (_pHeaderLbl != null) _pHeaderLbl.Text = $"{csP} · STRIKE WARFARE COMMANDER (STWC)";
        if (_pStwcPriLbl != null) _pStwcPriLbl.Text = $"STWC Primary ({csP}):";
        if (_aadAlertTitleLbl != null) _aadAlertTitleLbl.Text = $"⚠  AMDC ALERT ({csW}): AREA AIR DEFENSE EXHAUSTED";

        // Update _B ALR button state
        if (_bAlrBtn != null)
        {
            bool alr = cwc.AcceptableRiskOverride;
            _bAlrBtn.Text = alr
                ? "ALR: OVERRIDE ACTIVE — FORCE AIRCRAFT INSIDE SAMs"
                : "ALR: STANDARD — AIRCRAFT AVOID HOSTILE SAMs";
            _bAlrBtn.AddThemeStyleboxOverride("normal", S.ButtonBox(alr ? S.Hostile : S.HealthGood, alr));
            _bAlrBtn.AddThemeColorOverride("font_color", alr ? S.TextPrimary : S.HealthGood);
        }
    }

    private void RefreshPolicyButtons()
    {
        var cwc = WarfareCommanderState.ForSide(Side);
        var pol = cwc.AawWeaponsPolicy;
        StyleTabBtn(_wHoldBtn, pol == RoeState.WeaponsHold, S.Friendly);
        StyleTabBtn(_wTightBtn, pol == RoeState.WeaponsTight, S.Unknown);
        StyleTabBtn(_wFreeBtn, pol == RoeState.WeaponsFree, S.Hostile);

        StyleTabBtn(_zAsuwHoldBtn, cwc.AsuwWeaponsPolicy == RoeState.WeaponsHold, S.Friendly);
        StyleTabBtn(_zAsuwTightBtn, cwc.AsuwWeaponsPolicy == RoeState.WeaponsTight, S.Unknown);
        StyleTabBtn(_zAsuwFreeBtn, cwc.AsuwWeaponsPolicy == RoeState.WeaponsFree, S.Hostile);

        StyleTabBtn(_zAswHoldBtn, cwc.AswWeaponsPolicy == RoeState.WeaponsHold, S.Friendly);
        StyleTabBtn(_zAswTightBtn, cwc.AswWeaponsPolicy == RoeState.WeaponsTight, S.Unknown);
        StyleTabBtn(_zAswFreeBtn, cwc.AswWeaponsPolicy == RoeState.WeaponsFree, S.Hostile);

        StyleTabBtn(_zSonarPassiveBtn, cwc.SonarPolicy == ActiveSonarPolicy.PassiveOnly, S.Friendly);
        StyleTabBtn(_zSonarDipBtn, cwc.SonarPolicy == ActiveSonarPolicy.DippingAndBuoysOnly, S.RouteCyan);
        StyleTabBtn(_zSonarActiveBtn, cwc.SonarPolicy == ActiveSonarPolicy.ActiveAuthorized, S.Unknown);

        StyleTabBtn(_qEmconAlphaBtn, cwc.FleetEmconState == EmconState.Alpha, S.Hostile);
        StyleTabBtn(_qEmconBravoBtn, cwc.FleetEmconState == EmconState.Bravo, S.Unknown);
        StyleTabBtn(_qEmconCharlieBtn, cwc.FleetEmconState == EmconState.Charlie, S.RouteCyan);
        StyleTabBtn(_qEmconDeltaBtn, cwc.FleetEmconState == EmconState.Delta, S.HealthGood);

        StyleTabBtn(_qAisDarkBtn, cwc.FriendlyAisPolicy == AisMode.Dark, S.Friendly);
        StyleTabBtn(_qAisNormBtn, cwc.FriendlyAisPolicy == AisMode.Normal, S.Neutral);
        StyleTabBtn(_qAisSpoofBtn, cwc.FriendlyAisPolicy == AisMode.Spoofing, S.Unknown);

        StyleTabBtn(_qEaHoldBtn, cwc.EaPolicy == ElectronicAttackPolicy.Hold, S.Friendly);
        StyleTabBtn(_qEaDefBtn, cwc.EaPolicy == ElectronicAttackPolicy.SelfDefenseOnly, S.Unknown);
        StyleTabBtn(_qEaOffBtn, cwc.EaPolicy == ElectronicAttackPolicy.OffensiveJamming, S.Hostile);

        StyleTabBtn(_qChaffHoldBtn, cwc.FleetChaffPolicy == ChaffPolicy.Hold, S.Friendly);
        StyleTabBtn(_qChaffDefBtn, cwc.FleetChaffPolicy == ChaffPolicy.SelfDefense, S.Unknown);

        StyleTabBtn(_pStrikeHoldBtn, cwc.StrikePolicy == StrikeReleasePolicy.StrikeHold, S.Friendly);
        StyleTabBtn(_pStrikeAuthBtn, cwc.StrikePolicy == StrikeReleasePolicy.AuthorizedOnly, S.Unknown);
        StyleTabBtn(_pStrikeFreeBtn, cwc.StrikePolicy == StrikeReleasePolicy.StrikeFree, S.Hostile);

        StyleTabBtn(_pColStrictBtn, cwc.StrikeCollateral == CollateralPolicy.StrictNoCivilians, S.HealthGood);
        StyleTabBtn(_pColRelaxBtn, cwc.StrikeCollateral == CollateralPolicy.Relaxed, S.Unknown);
    }

    public override void _Process(double delta)
    {
        _refreshTimer -= (float)delta;
        if (_refreshTimer > 0f) return;
        _refreshTimer = 0.45f;

        var cwc = WarfareCommanderState.ForSide(Side);
        cwc.ResolveActiveAadShooter(out _);
        _aadAlertPanel.Visible = cwc.AadExhaustedAlertActive;

        if (_mainPanel.Visible || _allTracksPanel.Visible || _allSurfPanel.Visible || _allElintPanel.Visible || _allTargetsPanel.Visible)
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

            // _Z dropdowns, checkboxes & spinboxes
            var asuwShips = cwc.GetAsuwCapableShips();
            SyncShipDropdown(_zSccPriOpt, _zSccPriList, allShips, cwc.SccPrimary, includeSm6Count: false);
            SyncShipDropdown(_zSccAltOpt, _zSccAltList, allShips, cwc.SccAlternate, includeSm6Count: false);
            SyncShipDropdown(_zAsuwPriOpt, _zAsuwPriList, asuwShips, cwc.AsuwPrimary, includeSm6Count: false, includeAsuwCount: true);
            SyncShipDropdown(_zAsuwSecOpt, _zAsuwSecList, asuwShips, cwc.AsuwSecondary, includeSm6Count: false, includeAsuwCount: true);
            _zChkSurfHostile.SetPressedNoSignal(cwc.AutoEngageSurfaceHostile);
            _zChkSurfSuspect.SetPressedNoSignal(cwc.AutoEngageSurfaceSuspect);
            _zChkSurfUnknown.SetPressedNoSignal(cwc.AutoEngageSurfaceUnknown);
            _zChkSurfNeutral.SetPressedNoSignal(cwc.AutoEngageSurfaceNeutral);
            _zShowSeaZonesChk.SetPressedNoSignal(cwc.ShowSeaZonesOnMap);
            _zAswScreenSpin.SetValueNoSignal(cwc.AswScreenNm);
            _zSurfExclSpin.SetValueNoSignal(cwc.SurfaceExclusionNm);

            // {X}Q dropdowns
            var nulkaShips = cwc.GetNulkaCapableShips();
            SyncShipDropdown(_qIwcPriOpt, _qIwcPriList, allShips, cwc.IwcPrimary, includeSm6Count: false);
            SyncShipDropdown(_qIwcAltOpt, _qIwcAltList, allShips, cwc.IwcAlternate, includeSm6Count: false);
            SyncShipDropdown(_qNfuPriOpt, _qNfuPriList, nulkaShips, cwc.NfuPrimary, includeSm6Count: false, includeAsuwCount: false, includeNulkaCount: true);
            SyncShipDropdown(_qNfuSecOpt, _qNfuSecList, nulkaShips, cwc.NfuSecondary, includeSm6Count: false, includeAsuwCount: false, includeNulkaCount: true);

            // {X}P dropdowns & checkboxes
            SyncShipDropdown(_pStwcPriOpt, _pStwcPriList, allShips, cwc.StwcPrimary, includeSm6Count: false);
            SyncShipDropdown(_pStwcAltOpt, _pStwcAltList, allShips, cwc.StwcAlternate, includeSm6Count: false);
            _pTotChk.SetPressedNoSignal(cwc.SynchronizedTotEnabled);
        }
        finally
        {
            _suppressSignals = false;
        }

        RefreshPolicyButtons();

        // Update dynamic callsign labels from the player's chosen Task Force prefix (e.g. PB / PW / PZ / PQ / PP)
        string csB = cwc.Callsign('B');
        string csW = cwc.Callsign('W');
        string csZ = cwc.Callsign('Z');
        string csQ = cwc.Callsign('Q');
        string csP = cwc.Callsign('P');
        if (_tabBBtn != null) _tabBBtn.Text = $"{csB}  CWC";
        if (_tabWBtn != null) _tabWBtn.Text = $"{csW}  AMDC";
        if (_tabZBtn != null) _tabZBtn.Text = $"{csZ}  SCC";
        if (_tabQBtn != null) _tabQBtn.Text = $"{csQ}  IWC";
        if (_tabPBtn != null) _tabPBtn.Text = $"{csP}  STWC";
        if (_bHeaderLbl != null) _bHeaderLbl.Text = $"{csB} · COMPOSITE WARFARE COMMANDER (CWC)";
        if (_bFlagshipLbl != null) _bFlagshipLbl.Text = $"CWC Flagship ({csB}):";
        if (_bOpenWBtn != null) _bOpenWBtn.Text = $"OPEN {csW} (AMDC) COMMAND MENU →";
        if (_bOpenZBtn != null) _bOpenZBtn.Text = $"OPEN {csZ} (SCC) COMMAND MENU →";
        if (_bOpenQBtn != null) _bOpenQBtn.Text = $"OPEN {csQ} (IWC) COMMAND MENU →";
        if (_bOpenPBtn != null) _bOpenPBtn.Text = $"OPEN {csP} (STWC) COMMAND MENU →";
        if (_wHeaderLbl != null) _wHeaderLbl.Text = $"{csW} · AIR & MISSILE DEFENSE COMMANDER (AMDC)";
        if (_wAmdcPriLbl != null) _wAmdcPriLbl.Text = $"AMDC Primary ({csW}):";
        if (_zHeaderLbl != null) _zHeaderLbl.Text = $"{csZ} · SEA COMBAT COMMANDER (SCC)";
        if (_zSccPriLbl != null) _zSccPriLbl.Text = $"SCC Primary ({csZ}):";
        if (_qHeaderLbl != null) _qHeaderLbl.Text = $"{csQ} · INFORMATION WARFARE COMMANDER (IWC)";
        if (_qIwcPriLbl != null) _qIwcPriLbl.Text = $"IWC Primary ({csQ}):";
        if (_pHeaderLbl != null) _pHeaderLbl.Text = $"{csP} · STRIKE WARFARE COMMANDER (STWC)";
        if (_pStwcPriLbl != null) _pStwcPriLbl.Text = $"STWC Primary ({csP}):";
        if (_aadAlertTitleLbl != null) _aadAlertTitleLbl.Text = $"⚠  AMDC ALERT ({csW}): AREA AIR DEFENSE EXHAUSTED";

        // Update _B ALR button state
        if (_bAlrBtn != null)
        {
            bool alr = cwc.AcceptableRiskOverride;
            _bAlrBtn.Text = alr
                ? "ALR: OVERRIDE ACTIVE — FORCE AIRCRAFT INSIDE SAMs"
                : "ALR: STANDARD — AIRCRAFT AVOID HOSTILE SAMs";
            _bAlrBtn.AddThemeStyleboxOverride("normal", S.ButtonBox(alr ? S.Hostile : S.HealthGood, alr));
            _bAlrBtn.AddThemeColorOverride("font_color", alr ? S.TextPrimary : S.HealthGood);
        }

        // Active AMDC & AAD summaries
        Ship activeAmdc = cwc.ResolveActiveAmdc();
        Ship activeAad = cwc.ResolveActiveAadShooter(out bool bothExhausted);
        string amdcText = activeAmdc != null
            ? $"{csW} (AMDC): {activeAmdc.Name}" + (activeAmdc == cwc.AmdcAlternate && cwc.AmdcPrimary != null ? " (ALT ACTIVE)" : "")
            : $"{csW} (AMDC): UNASSIGNED";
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
        _bAadSummaryLbl.Text = $"{csW} " + aadText;
        Ship activeScc = cwc.ResolveActiveScc();
        _bSccSummaryLbl.Text = activeScc != null
            ? $"{csZ} (SCC): {activeScc.Name}" + (activeScc == cwc.SccAlternate && cwc.SccPrimary != null ? " (ALT ACTIVE)" : "")
            : $"{csZ} (SCC): UNASSIGNED";
        Ship activeIwc = cwc.ResolveActiveIwc();
        _bIwcSummaryLbl.Text = activeIwc != null
            ? $"{csQ} (IWC): {activeIwc.Name} · EMCON {cwc.FleetEmconState.ToString().ToUpper()}"
            : $"{csQ} (IWC): UNASSIGNED · EMCON {cwc.FleetEmconState.ToString().ToUpper()}";
        Ship activeStwc = cwc.ResolveActiveStwc();
        int totalTlam = cwc.GetTlamShooters().Sum(x => x.Ready);
        _bStwcSummaryLbl.Text = activeStwc != null
            ? $"{csP} (STWC): {activeStwc.Name} · {totalTlam} TLAM Ready"
            : $"{csP} (STWC): UNASSIGNED · {totalTlam} TLAM Ready";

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
        RefreshZuluPanels();
        RefreshQuebecPanels();
        RefreshPapaPanels();
    }

    private void RefreshPapaPanels()
    {
        RefreshShoreTargetLists();

        var cwc = WarfareCommanderState.ForSide(Side);
        if (_tabPContent.Visible && _pSubTargetsContent.Visible)
        {
            foreach (Node ch in _pTlamShootersBox.GetChildren()) ch.QueueFree();
            var shooters = cwc.GetTlamShooters();
            if (shooters.Count == 0)
            {
                _pTlamShootersBox.AddChild(MakeLbl("No armed TLAM shooters in task group.", 10, S.TextMuted));
            }
            else
            {
                foreach (var (ship, _, ready) in shooters)
                {
                    string depthTag = ship is Submarine sub
                        ? (sub.CurrentDepthMeters > 60f ? $" · TOO DEEP ({sub.CurrentDepthMeters:0}m > 60m!)" : $" · {sub.DepthBandName} (CLEAR)")
                        : " · SURFACE READY";
                    Color col = (ship is Submarine s2 && s2.CurrentDepthMeters > 60f) ? S.Unknown : S.Friendly;
                    var btn = S.MakeButton($"{ship.Name}  [{ready} TLAM{depthTag}]", col);
                    btn.Alignment = HorizontalAlignment.Left;
                    btn.CustomMinimumSize = new Vector2(0, 22);
                    var capShip = ship;
                    btn.Pressed += () => FriendlyShipSelected?.Invoke(capShip);
                    _pTlamShootersBox.AddChild(btn);
                }
            }
        }

        if (_tabPContent.Visible && _pSubAirContent.Visible)
        {
            var targets = cwc.GetEnemyShoreTargets();
            int total = targets.Count;
            int cratered = targets.Count(t => t.Site.Kind == TerrainGenerator.SiteKind.Base && t.Site.Operational01 < 0.40f);
            int destroyed = targets.Count(t => t.Site.Operational01 <= 0.05f);
            int auth = targets.Count(t => t.Authorized);
            _pStrikeBdaLbl.Text =
                $"Known Enemy Shore Sites: {total}  ·  Authorized on JIPTL: {auth}\n" +
                $"Cratered Airfields: {cratered}  ·  Destroyed Sites: {destroyed}";

            foreach (Node ch in _pAirbasesBox.GetChildren()) ch.QueueFree();
            var bases = AirbaseController.All.Where(a => a != null && IsInstanceValid(a) && a.Side == Side).ToList();
            if (bases.Count == 0)
            {
                _pAirbasesBox.AddChild(MakeLbl("No friendly airbases or carriers active in theater.", 10, S.TextMuted));
            }
            else
            {
                foreach (var ab in bases)
                {
                    int readyCount = ab.Roster.Count(e => e.State is AirframeState.SpottedReady or AirframeState.InHangar);
                    int airborneCount = ab.Roster.Count(e => e.State == AirframeState.Airborne);
                    _pAirbasesBox.AddChild(MakeLbl($"• {ab.Name}: {readyCount} ready / {airborneCount} airborne  [{ab.DeckState}]", 10, S.RouteCyan));
                }
            }
        }
    }

    private void RefreshShoreTargetLists()
    {
        var cwc = WarfareCommanderState.ForSide(Side);
        var targets = cwc.GetEnemyShoreTargets();

        _pAllTargetsBtn.Text = targets.Count > 10
            ? $"VIEW ALL SHORE TARGETS ({targets.Count} TOTAL · {targets.Count - 10} MORE)"
            : $"VIEW ALL SHORE TARGETS ({targets.Count})";

        if (_tabPContent.Visible && _pSubTargetsContent.Visible)
        {
            foreach (Node ch in _pTop10TargetsBox.GetChildren()) ch.QueueFree();
            if (targets.Count == 0)
                _pTop10TargetsBox.AddChild(MakeLbl("No enemy shore sites discovered in theater.", 10, S.TextMuted));
            else
                foreach (var e in targets.Take(10))
                    _pTop10TargetsBox.AddChild(BuildShoreTargetRow(e.Site, e.RangeNm, e.Authorized, e.Bda));
        }

        if (_allTargetsPanel.Visible)
        {
            _allTargetsHeaderLbl.Text = $"MASTER TARGET LIST · ALL SHORE TARGETS ({targets.Count})";
            foreach (Node ch in _allTargetsListBox.GetChildren()) ch.QueueFree();
            if (targets.Count == 0)
                _allTargetsListBox.AddChild(MakeLbl("No enemy shore sites discovered in theater.", 10, S.TextMuted));
            else
                foreach (var e in targets)
                    _allTargetsListBox.AddChild(BuildShoreTargetRow(e.Site, e.RangeNm, e.Authorized, e.Bda));
        }
    }

    private Control BuildShoreTargetRow(TheaterSite site, float rangeNm, bool authorized, string bda)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 4);

        var chk = new CheckBox { ButtonPressed = authorized, TooltipText = "Authorize on Master Target List (JIPTL)" };
        var capSite = site;
        chk.Toggled += on =>
        {
            var cwc = WarfareCommanderState.ForSide(Side);
            if (on) cwc.AuthorizedStrikeSites.Add(capSite.Name);
            else cwc.AuthorizedStrikeSites.Remove(capSite.Name);
        };
        row.AddChild(chk);

        Color col = site.Operational01 <= 0.05f ? S.TextMuted
            : (site.Operational01 < 0.40f ? S.Unknown : S.Hostile);
        int salvo = WarfareCommanderState.RecommendedStrikeSalvoSize(site.Kind);
        var focusBtn = S.MakeButton($"{site.Name} [{site.Kind}]  {rangeNm,4:0.1} NM  {bda}", col);
        focusBtn.Alignment = HorizontalAlignment.Left;
        focusBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        focusBtn.CustomMinimumSize = new Vector2(0, 22);
        focusBtn.Pressed += () => WorldFocusRequested?.Invoke(capSite.WorldPos);
        row.AddChild(focusBtn);

        var tlamBtn = S.MakeButton($"TLAM ({salvo}x)", S.Hostile);
        tlamBtn.CustomMinimumSize = new Vector2(74, 22);
        tlamBtn.Disabled = site.Operational01 <= 0.05f;
        tlamBtn.Pressed += () =>
        {
            var cwc = WarfareCommanderState.ForSide(Side);
            string msg = cwc.ExecuteTlamStrike(capSite);
            StatusMessage?.Invoke(msg);
            RefreshAll();
        };
        row.AddChild(tlamBtn);

        return row;
    }

    private void RefreshQuebecPanels()
    {
        RefreshElintLists();

        if (!_tabQContent.Visible || !_qSubIsrContent.Visible) return;
        var cwc = WarfareCommanderState.ForSide(Side);
        var ships = cwc.GetFriendlyShips();
        int link16Units = ships.Count + Aircraft.Aircraft.All.Count(a => a != null && IsInstanceValid(a) && !a.IsDestroyed && !a.IsOnGround && a.Side == Side && a.Link16Enabled);
        bool l16Allowed = EmconRules.Load().AllowsLink16(cwc.FleetEmconState);
        int liveTracks = TrackFiles.Of(Side).Count(t => t != null && t.Live);
        _qLinksLbl.Text =
            $"Link 16 / CEC Network: {(l16Allowed ? "ACTIVE" : "SILENCED (EMCON ALPHA)")}\n" +
            $"Participating Units: {link16Units}  ·  Shared Track Picture: {liveTracks} live tracks";

        bool satProtected = cwc.FleetEmconState is EmconState.Alpha or EmconState.Bravo;
        int bdaAssessed = 0, bdaDisabled = 0;
        foreach (var t in TrackFiles.Of(Side))
        {
            if (t == null || !t.Live || t.Category != TrackCategory.Surface) continue;
            var rep = BdaTracker.Evaluate(Side, t);
            if (rep.Status != BdaStatus.Unassessed) bdaAssessed++;
            if (!rep.IsStillThreat) bdaDisabled++;
        }
        _qSatvulLbl.Text =
            $"RF Signature Posture: {(satProtected ? "LOW / PROTECTED (EMCON " + cwc.FleetEmconState + ")" : "EMITTING — VULNERABLE TO SATVUL")}\n" +
            $"BDA Assessed Surface Contacts: {bdaAssessed} ({bdaDisabled} disabled / mission-killed)";

        var sr = SonarRules.Load();
        var vr = VisionRules.Load();
        _qMetocLbl.Text =
            $"Thermocline Layer Depth: {sr.ThermoclineDepthMeters:0} m (below layer attenuates surface sonar)\n" +
            $"Optical / Radar Horizon: {(vr.LandBlocks ? "Terrain-occluded" : "Open")}  ·  Fog/Weather Active";
    }

    private void RefreshElintLists()
    {
        var cwc = WarfareCommanderState.ForSide(Side);
        var sorted = cwc.GetSortedElintTracks();

        _qAllElintBtn.Text = sorted.Count > 10
            ? $"VIEW ALL ELINT EMITTERS ({sorted.Count} TOTAL · {sorted.Count - 10} MORE)"
            : $"VIEW ALL ELINT EMITTERS ({sorted.Count})";

        if (_tabQContent.Visible && _qSubEwContent.Visible)
        {
            foreach (Node ch in _qTop10ElintBox.GetChildren()) ch.QueueFree();
            if (sorted.Count == 0)
                _qTop10ElintBox.AddChild(MakeLbl("No passive ESM / ELINT emitters intercepted.", 10, S.TextMuted));
            else
                foreach (var e in sorted.Take(10))
                    _qTop10ElintBox.AddChild(BuildElintRow(e.Track, e.RangeNm, e.AgeSec));
        }

        if (_allElintPanel.Visible)
        {
            _allElintHeaderLbl.Text = $"ALL PASSIVE ELINT / ESM EMITTERS ({sorted.Count})";
            foreach (Node ch in _allElintListBox.GetChildren()) ch.QueueFree();
            if (sorted.Count == 0)
                _allElintListBox.AddChild(MakeLbl("No passive ESM / ELINT emitters intercepted.", 10, S.TextMuted));
            else
                for (int i = 0; i < sorted.Count; i++)
                    _allElintListBox.AddChild(BuildElintRow(sorted[i].Track, sorted[i].RangeNm, sorted[i].AgeSec, $"{i + 1,2}. "));
        }
    }

    private Button BuildElintRow(BearingTrack bt, float rangeNm, double ageSec, string prefix = "")
    {
        Color col = bt.EmitterClass switch
        {
            EmitterClass.FireControl => S.Hostile,
            EmitterClass.Jammer => S.Unknown,
            EmitterClass.MilitarySearch => S.RouteCyan,
            EmitterClass.Navigation => S.Neutral,
            _ => S.TextPrimary,
        };
        string id = !string.IsNullOrEmpty(bt.EmitterId) ? bt.EmitterId : bt.EmitterClass.ToString();
        string fix = bt.HasFix ? $"FIX {rangeNm:0.1} NM" : $"LOB {bt.LatestBearingDeg:000}°";
        string age = ageSec < 60.0 ? $"{ageSec:0}s" : $"{(int)(ageSec / 60):00}:{(int)(ageSec % 60):00}";
        var btn = S.MakeButton($"{prefix}{bt.Name}  [{id}]  {bt.ProbablePlatform}  ·  {fix}  ·  {age} ago", col);
        btn.Alignment = HorizontalAlignment.Left;
        btn.CustomMinimumSize = new Vector2(0, 22);
        var cap = bt;
        btn.Pressed += () =>
        {
            if (cap.TargetOwner is Ship sh && TrackFiles.Find(Side, sh) is { } rt)
                AirTrackSelected?.Invoke(rt);
            else
                WorldFocusRequested?.Invoke(cap.HasFix ? cap.FixPosition : cap.LatestOrigin);
        };
        return btn;
    }

    private void RefreshZuluPanels()
    {
        var cwc = WarfareCommanderState.ForSide(Side);
        if (_tabZContent.Visible && _zSubAsuwContent.Visible)
        {
            // SAG summary
            if (cwc.SagGroup != null && cwc.SagGroup.Stations.Count > 0)
            {
                var aliveMembers = cwc.SagGroup.Stations.Keys.Where(WarfareCommanderState.IsAliveShip).ToList();
                string names = string.Join(", ", aliveMembers.Select(s => s.Name));
                _zSagSummaryLbl.Text = $"{cwc.SagGroup.Name} ({aliveMembers.Count} ships): {names}";
            }
            else
            {
                _zSagSummaryLbl.Text = "No SAG designated. Select surface ships and press DESIGNATE SAG.";
            }

            // SCAR summary & aircraft dropdown
            cwc.PruneScarAircraft();
            if (cwc.ScarZone is Rect2 r)
            {
                float wNm = r.Size.X / WarfareCommanderState.NmToMeters;
                float hNm = r.Size.Y / WarfareCommanderState.NmToMeters;
                _zScarSummaryLbl.Text = $"SCAR Zone Active: {wNm:0.1} × {hNm:0.1} NM · {cwc.ScarAssignedAircraft.Count} aircraft assigned";
            }
            else
            {
                _zScarSummaryLbl.Text = "No SCAR zone defined. Press DEFINE SCAR ZONE and drag a box on the map.";
            }

            // Friendly airborne aircraft dropdown (flicker-free)
            var friendlyAir = Aircraft.Aircraft.All
                .Where(a => a != null && IsInstanceValid(a) && !a.IsDestroyed && !a.IsOnGround && a.Side == Side)
                .ToList();
            if (!_zScarAcOpt.GetPopup().Visible)
            {
                bool changed = _zScarAcList.Count != friendlyAir.Count;
                if (!changed)
                {
                    for (int i = 0; i < friendlyAir.Count; i++)
                        if (_zScarAcList[i] != friendlyAir[i]) { changed = true; break; }
                }
                if (changed || _zScarAcOpt.ItemCount != friendlyAir.Count + 1)
                {
                    int prevSel = _zScarAcOpt.Selected;
                    _zScarAcList.Clear();
                    _zScarAcList.AddRange(friendlyAir);
                    _zScarAcOpt.Clear();
                    _zScarAcOpt.AddItem("(Select Aircraft)", 0);
                    for (int i = 0; i < friendlyAir.Count; i++)
                        _zScarAcOpt.AddItem($"{friendlyAir[i].Callsign} ({friendlyAir[i].Launcher?.ReadyCount ?? 0} AShM)", i + 1);
                    if (prevSel >= 0 && prevSel < _zScarAcOpt.ItemCount) _zScarAcOpt.Select(prevSel);
                    else if (_zScarAcOpt.ItemCount > 1) _zScarAcOpt.Select(1);
                }
            }

            foreach (Node ch in _zScarAssignedBox.GetChildren()) ch.QueueFree();
            foreach (var ac in cwc.ScarAssignedAircraft)
            {
                var row = new HBoxContainer();
                row.AddThemeConstantOverride("separation", 4);
                var lbl = MakeLbl($"• {ac.Callsign} ({ac.Launcher?.ReadyCount ?? 0} AShM) — {ac.MissionStatus}", 10, S.RouteCyan);
                lbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                row.AddChild(lbl);
                var unBtn = S.MakeButton("✕", S.Hostile);
                unBtn.CustomMinimumSize = new Vector2(22, 18);
                var capAc = ac;
                unBtn.Pressed += () => { cwc.UnassignAircraftFromScar(capAc); RefreshAll(); };
                row.AddChild(unBtn);
                _zScarAssignedBox.AddChild(row);
            }
        }

        RefreshSurfaceTrackLists();

        if (_tabZContent.Visible && _zSubAswContent.Visible)
        {
            foreach (Node ch in _zAswAssetsBox.GetChildren()) ch.QueueFree();
            bool anyAsset = false;

            foreach (var sub in Submarine.AllSubs)
            {
                if (sub == null || !IsInstanceValid(sub) || sub.Sunk || sub.Side != Side) continue;
                anyAsset = true;
                string cav = sub.IsCavitating ? "CAVITATING!" : "QUIET";
                int torps = sub.Torpedoes?.RemainingRounds ?? 0;
                var btn = S.MakeButton($"SUB {sub.Name}  [{sub.DepthBandName} · {cav} · {torps} Mk48]", S.Friendly);
                btn.Alignment = HorizontalAlignment.Left;
                btn.CustomMinimumSize = new Vector2(0, 22);
                var capSub = sub;
                btn.Pressed += () => FriendlyShipSelected?.Invoke(capSub);
                _zAswAssetsBox.AddChild(btn);
            }
            foreach (var h in Aircraft.Helicopter.All)
            {
                if (h == null || !IsInstanceValid(h) || h.Crashed || h.Side != Side) continue;
                anyAsset = true;
                string state = h.IsAirborne ? (h.DippingSonarDeployed ? "DIPPING" : "AIRBORNE") : "DECK";
                var btn = S.MakeButton($"HELO {h.Name}  [{state} · {h.Mk54Ready} Mk54]", S.RouteCyan);
                btn.Alignment = HorizontalAlignment.Left;
                btn.CustomMinimumSize = new Vector2(0, 22);
                var capH = h;
                btn.Pressed += () => FriendlyHeloSelected?.Invoke(capH);
                _zAswAssetsBox.AddChild(btn);
            }
            foreach (var ac in Aircraft.Aircraft.All)
            {
                if (ac == null || !IsInstanceValid(ac) || ac.IsDestroyed || ac.IsOnGround || ac.Side != Side) continue;
                if (ac.SonobuoyCapacity <= 0) continue;
                anyAsset = true;
                var btn = S.MakeButton($"MPA {ac.Callsign}  [{ac.SonobuoysRemaining} BUOYS · {ac.MissionStatus}]", S.Friendly);
                btn.Alignment = HorizontalAlignment.Left;
                btn.CustomMinimumSize = new Vector2(0, 22);
                var capA = ac;
                btn.Pressed += () => FriendlyAircraftSelected?.Invoke(capA);
                _zAswAssetsBox.AddChild(btn);
            }
            if (!anyAsset)
                _zAswAssetsBox.AddChild(MakeLbl("No friendly ASW assets active.", 10, S.TextMuted));

            foreach (Node ch in _zSubContactsBox.GetChildren()) ch.QueueFree();
            var subs = cwc.GetSubsurfaceContacts();
            if (subs.Count == 0)
            {
                _zSubContactsBox.AddChild(MakeLbl("No subsurface / sonar contacts held.", 10, S.TextMuted));
            }
            else
            {
                foreach (var c in subs)
                {
                    string scr = c.InsideScreen ? " [IN SCREEN!]" : "";
                    var btn = S.MakeButton($"{c.Label}  {c.RangeNm,5:0.1} NM  {c.DepthBand}{scr}", c.InsideScreen ? S.Hostile : S.Unknown);
                    btn.Alignment = HorizontalAlignment.Left;
                    btn.CustomMinimumSize = new Vector2(0, 22);
                    var cap = c;
                    btn.Pressed += () =>
                    {
                        if (cap.RadarTrack != null) AirTrackSelected?.Invoke(cap.RadarTrack);
                        else WorldFocusRequested?.Invoke(cap.WorldPos);
                    };
                    _zSubContactsBox.AddChild(btn);
                }
            }
        }
    }

    private void RefreshSurfaceTrackLists()
    {
        var cwc = WarfareCommanderState.ForSide(Side);
        var sorted = cwc.GetSortedSurfaceTracks();

        _zAllSurfBtn.Text = sorted.Count > 10
            ? $"VIEW ALL SURFACE TRACKS ({sorted.Count} TOTAL · {sorted.Count - 10} MORE)"
            : $"VIEW ALL SURFACE TRACKS ({sorted.Count})";

        if (_tabZContent.Visible && _zSubAsuwContent.Visible)
        {
            foreach (Node ch in _zTop10SurfBox.GetChildren()) ch.QueueFree();
            if (sorted.Count == 0)
            {
                _zTop10SurfBox.AddChild(MakeLbl("No live surface tracks on picture.", 10, S.TextMuted));
            }
            else
            {
                foreach (var e in sorted.Take(10))
                    _zTop10SurfBox.AddChild(BuildSurfaceTrackRow(e.Track, e.Tier, e.IsFriendly, e.RangeNm, e.Zone));
            }
        }

        if (_allSurfPanel.Visible)
        {
            _allSurfHeaderLbl.Text = $"ALL KNOWN SURFACE TRACKS ({sorted.Count})";
            foreach (Node ch in _allSurfListBox.GetChildren()) ch.QueueFree();
            if (sorted.Count == 0)
            {
                _allSurfListBox.AddChild(MakeLbl("No live surface tracks on picture.", 10, S.TextMuted));
            }
            else
            {
                for (int i = 0; i < sorted.Count; i++)
                {
                    var e = sorted[i];
                    _allSurfListBox.AddChild(BuildSurfaceTrackRow(e.Track, e.Tier, e.IsFriendly, e.RangeNm, e.Zone, $"{i + 1,2}. "));
                }
            }
        }
    }

    private Button BuildSurfaceTrackRow(RadarTrack t, PidTier tier, bool isFriendly, float rangeNm, string zone, string indexPrefix = "")
    {
        Color col = isFriendly ? S.Friendly : tier switch
        {
            PidTier.Hostile => S.Hostile,
            PidTier.Suspect => S.Unknown,
            PidTier.Neutral => S.Neutral,
            _ => S.TextPrimary,
        };
        string tierStr = WarfareCommanderState.TierLabel(tier, isFriendly);
        float spdKn = t.Velocity.Length() * 1.94384f;
        string txt = $"{indexPrefix}{t.Name}  [{tierStr,-7}]  {zone,-4}  {rangeNm,5:0.1} NM  {t.Size,-6}  {spdKn,3:0} kn  TQ{t.TrackQuality}";
        var btn = S.MakeButton(txt, col);
        btn.Alignment = HorizontalAlignment.Left;
        btn.CustomMinimumSize = new Vector2(0, 22);
        var captured = t;
        btn.Pressed += () => AirTrackSelected?.Invoke(captured);
        return btn;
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

    private static void SyncShipDropdown(OptionButton opt, List<Ship> backing, List<Ship> ships, Ship selected, bool includeSm6Count, bool includeAsuwCount = false, bool includeNulkaCount = false)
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
                opt.AddItem(FormatShipOption(ships[i], includeSm6Count, includeAsuwCount, includeNulkaCount), i + 1);
        }
        else if (includeSm6Count || includeAsuwCount || includeNulkaCount)
        {
            // Update missile/decoy counts in-place without closing/flickering
            for (int i = 0; i < ships.Count; i++)
                opt.SetItemText(i + 1, FormatShipOption(ships[i], includeSm6Count, includeAsuwCount, includeNulkaCount));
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

    private static string FormatShipOption(Ship s, bool includeSm6Count, bool includeAsuwCount = false, bool includeNulkaCount = false)
    {
        if (includeSm6Count)
        {
            int sm6 = WarfareCommanderState.GetSm6ReadyCount(s);
            return sm6 > 0 ? $"{s.Name} ({sm6} SM-6)" : $"{s.Name} (WINCHESTER)";
        }
        if (includeAsuwCount)
        {
            int ashm = WarfareCommanderState.GetAsuwReadyCount(s);
            return ashm > 0 ? $"{s.Name} ({ashm} AShM)" : $"{s.Name} (WINCHESTER)";
        }
        if (includeNulkaCount)
        {
            int nk = WarfareCommanderState.GetNulkaReadyCount(s);
            return nk > 0 ? $"{s.Name} ({nk} Nulka)" : $"{s.Name} (WINCHESTER)";
        }
        return s.Name;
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
