using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using NavalWargame.Ships;
using NavalWargame.Weapons.Doctrine;
using S = NavalWargame.Ui.Tactical.TacticalStyle;

namespace NavalWargame.Ui.Tactical;

/// <summary>
/// Unit-Level Self-Defense Doctrine Manager + Threat Library + Attached Custom Threat Info Card.
/// Features:
///   - Threat category selector (Subsonic, Supersonic, High-Divers, Custom)
///   - Piecewise logarithmic 0..120 nm engagement timeline (0..10 nm expanded for fine close-in control)
///   - Mouse-wheel zoom + live dynamic Time-To-Go (TTG) cursor readout
///   - Right-click context menu to add/remove unit defensive systems (SM-6, SeaRAM, CIWS, Chaff, AECM, Nulka)
///   - Left-click drag on markers to fine-tune trigger ranges
///   - Salvo policy selector (SLS, SLSS, SSLS, SSLSS, SSS, Hold Fire)
///   - ARH EMCON policy selector (enabled exclusively for Custom threats with ARH homing)
///   - In-window transition to searchable/sortable Threat Library -> Custom Doctrine creation
///   - Docked top-right Custom Threat Info Card with vector silhouette &amp; characteristics
/// </summary>
public partial class DoctrineWindow : Control
{
    public const float MainWidth = 740f;
    public const float MainHeight = 490f;
    public const float InfoCardWidth = 252f;

    public Ship Ship { get; private set; }
    public ShipDoctrineController Controller { get; private set; }
    public event Action DoctrineUpdated;

    private PanelContainer _mainPanel;
    private PanelContainer _customInfoCard;

    // Header
    private Label _titleLbl, _presetLbl, _activeBadge;

    // Doctrine view containers
    private VBoxContainer _doctrineView;
    private OptionButton _threatDropdown, _customThreatPicker;
    private Label _threatSpeedLbl, _zoomLbl;
    private Button _btnResetZoom;
    private TimelineCanvas _timeline;
    private PopupMenu _contextMenu;
    private float _contextRangeNm;
    private TimelineTrigger _contextHoverTrigger;

    // Salvo & ARH EMCON
    private OptionButton _salvoDropdown;
    private Control _emconBox;
    private Label _emconHeaderLbl, _emconRangeVal;
    private OptionButton _emconDropdown;
    private HSlider _emconRangeSlider;
    private Label _emconHintLbl;
    private readonly Button[] _roeBtns = new Button[3];
    private Label _roeStatusLbl;

    // Threat Library view
    private VBoxContainer _libraryView;
    private LineEdit _searchEdit;
    private OptionButton _sortDropdown;
    private VBoxContainer _libraryList;
    private Button _btnCustomDoctrine;
    private ThreatProfile _selectedLibraryThreat;
    private readonly Dictionary<string, Button> _libraryRowBtns = new();

    // Attached Custom Threat Info Card widgets
    private ThreatSilhouetteCanvas _silhouetteCanvas;
    private Label _infoNameLbl, _infoNatoLbl, _infoCatVal, _infoSpeedVal, _infoRangeVal, _infoSeekerVal, _infoProfileVal, _infoWarheadVal, _infoDescLbl;

    // State
    private ThreatCategory _selectedCategory = ThreatCategory.Subsonic;
    private ThreatProfile _activeCustomThreat;
    private bool _syncingUi;

    public override void _Ready()
    {
        SetAnchorsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        Visible = false;

        BuildMainPanel();
        BuildCustomInfoCard();

        _contextMenu = new PopupMenu { Name = "TimelineContextMenu" };
        _contextMenu.IdPressed += OnContextMenuSelected;
        AddChild(_contextMenu);
    }

    private void BuildMainPanel()
    {
        _mainPanel = new PanelContainer
        {
            CustomMinimumSize = new Vector2(MainWidth, MainHeight),
            Size = new Vector2(MainWidth, MainHeight),
            MouseFilter = MouseFilterEnum.Stop,
        };
        _mainPanel.AddThemeStyleboxOverride("panel", S.PanelBox(S.PanelBorder, S.PanelBg, 3, 12));
        AddChild(_mainPanel);

        var root = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        root.AddThemeConstantOverride("separation", 8);
        _mainPanel.AddChild(root);

        // ---- Header
        var hdr = new HBoxContainer();
        hdr.AddThemeConstantOverride("separation", 8);
        var titleCol = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        titleCol.AddThemeConstantOverride("separation", 0);
        _titleLbl = S.MakeLabel("UNIT SELF-DEFENSE DOCTRINE", 15, S.Friendly);
        _presetLbl = S.MakeLabel("Preset: Standard AAW", 10, S.TextMuted);
        titleCol.AddChild(_titleLbl);
        titleCol.AddChild(_presetLbl);

        _activeBadge = S.MakeLabel("ACTIVE", 11, S.HealthGood);
        _activeBadge.VerticalAlignment = VerticalAlignment.Center;

        var closeBtn = S.MakeButton("×", S.TextMuted);
        closeBtn.CustomMinimumSize = new Vector2(28, 24);
        closeBtn.Pressed += () => Visible = false;

        hdr.AddChild(titleCol);
        hdr.AddChild(_activeBadge);
        hdr.AddChild(closeBtn);
        S.MakeDraggable(_mainPanel, hdr, _ => SyncInfoCardPosition());
        root.AddChild(hdr);
        root.AddChild(S.MakeDivider());

        // ===================================================================== DOCTRINE VIEW
        _doctrineView = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        _doctrineView.AddThemeConstantOverride("separation", 8);
        root.AddChild(_doctrineView);

        // Standing ROE bar (HOLD / TIGHT / FREE)
        var roeBar = new HBoxContainer();
        roeBar.AddThemeConstantOverride("separation", 6);
        roeBar.AddChild(S.MakeLabel("STANDING ROE:", 11, S.Unknown));
        RoeState[] roeStates = { RoeState.WeaponsHold, RoeState.WeaponsTight, RoeState.WeaponsFree };
        string[] roeLabels = { "HOLD", "TIGHT", "FREE" };
        for (int i = 0; i < 3; i++)
        {
            var rs = roeStates[i];
            var b = S.MakeButton(roeLabels[i], rs == RoeState.WeaponsFree ? S.Hostile : rs == RoeState.WeaponsTight ? S.Unknown : S.RouteCyan);
            b.CustomMinimumSize = new Vector2(68, 24);
            b.AddThemeFontSizeOverride("font_size", 10);
            b.Pressed += () =>
            {
                if (Controller?.Ship != null && IsInstanceValid(Controller.Ship))
                    RoeEvaluator.SetUnitRoe(Controller.Ship, rs);
                else
                    RoeEvaluator.SetSideRoe(0, rs);
                RefreshRoeBar();
            };
            _roeBtns[i] = b;
            roeBar.AddChild(b);
        }
        _roeStatusLbl = S.MakeLabel("", 10, S.TextMuted);
        _roeStatusLbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _roeStatusLbl.HorizontalAlignment = HorizontalAlignment.Right;
        roeBar.AddChild(_roeStatusLbl);
        _doctrineView.AddChild(roeBar);

        // Top threat selector bar
        var topBar = new HBoxContainer();
        topBar.AddThemeConstantOverride("separation", 8);
        topBar.AddChild(S.MakeLabel("THREAT TYPE:", 11, S.TextMuted));

        _threatDropdown = new OptionButton { CustomMinimumSize = new Vector2(150, 26), FocusMode = FocusModeEnum.None };
        _threatDropdown.AddItem("Subsonic", (int)ThreatCategory.Subsonic);
        _threatDropdown.AddItem("Supersonic", (int)ThreatCategory.Supersonic);
        _threatDropdown.AddItem("High-Divers", (int)ThreatCategory.HighDiver);
        _threatDropdown.AddItem("Drone / Decoy", (int)ThreatCategory.DroneOrDecoy);
        _threatDropdown.AddItem("Custom", (int)ThreatCategory.Custom);
        _threatDropdown.ItemSelected += idx =>
        {
            if (_syncingUi) return;
            _selectedCategory = (ThreatCategory)_threatDropdown.GetItemId((int)idx);
            if (_selectedCategory == ThreatCategory.Custom && _activeCustomThreat == null)
                _activeCustomThreat = ThreatLibrary.All[0];
            RefreshDoctrineView();
        };
        topBar.AddChild(_threatDropdown);

        _customThreatPicker = new OptionButton { CustomMinimumSize = new Vector2(190, 26), Visible = false, FocusMode = FocusModeEnum.None };
        _customThreatPicker.ItemSelected += idx =>
        {
            if (_syncingUi) return;
            string id = _customThreatPicker.GetItemMetadata((int)idx).AsString();
            _activeCustomThreat = ThreatLibrary.ById(id);
            RefreshDoctrineView();
        };
        topBar.AddChild(_customThreatPicker);

        _threatSpeedLbl = S.MakeLabel("Assumed Speed: Mach 0.88 (582 kn)", 11, S.RouteCyan);
        _threatSpeedLbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _threatSpeedLbl.HorizontalAlignment = HorizontalAlignment.Right;
        topBar.AddChild(_threatSpeedLbl);
        _doctrineView.AddChild(topBar);

        // Timeline header row
        var tlHdr = new HBoxContainer();
        tlHdr.AddThemeConstantOverride("separation", 8);
        var tlTitle = S.MakeLabel("ENGAGEMENT TIMELINE (0 – 120 nm)  ·  RMB: Add/Remove System  ·  Drag: Adjust  ·  Wheel: Zoom", 10, S.TextMuted);
        tlTitle.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _zoomLbl = S.MakeLabel("VIEW: 0 – 120 nm", 10, S.Friendly);
        _btnResetZoom = S.MakeButton("RESET ZOOM", S.TextMuted);
        _btnResetZoom.AddThemeFontSizeOverride("font_size", 10);
        _btnResetZoom.CustomMinimumSize = new Vector2(82, 20);
        _btnResetZoom.Pressed += () => { _timeline.ResetZoom(); UpdateZoomLabel(); };
        tlHdr.AddChild(tlTitle);
        tlHdr.AddChild(_zoomLbl);
        tlHdr.AddChild(_btnResetZoom);
        _doctrineView.AddChild(tlHdr);

        // Interactive algorithmic timeline canvas
        var tlPanel = new PanelContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, 172),
        };
        tlPanel.AddThemeStyleboxOverride("panel", S.PanelBox(S.Divider, new Color(0.03f, 0.055f, 0.09f, 0.96f), 4, 4));
        _timeline = new TimelineCanvas
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, 162),
        };
        _timeline.RightClicked += OnTimelineRightClicked;
        _timeline.ZoomChanged += UpdateZoomLabel;
        _timeline.TriggerMoved += () => { Controller?.NotifyChanged(); DoctrineUpdated?.Invoke(); };
        tlPanel.AddChild(_timeline);
        _doctrineView.AddChild(tlPanel);

        // Salvo Policy + ARH EMCON row
        var policyGrid = new HBoxContainer();
        policyGrid.AddThemeConstantOverride("separation", 12);

        // Left: Salvo Policy
        var salvoPanel = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        salvoPanel.AddThemeStyleboxOverride("panel", S.PanelBox(S.Divider, S.PanelBgDeep, 4, 8));
        var salvoCol = new VBoxContainer();
        salvoCol.AddThemeConstantOverride("separation", 5);
        salvoCol.AddChild(S.MakeLabel("SALVO POLICY (HARD-KILL)", 10, S.Friendly));
        _salvoDropdown = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill, FocusMode = FocusModeEnum.None };
        foreach (SalvoPolicy sp in Enum.GetValues<SalvoPolicy>())
            _salvoDropdown.AddItem(ShipDoctrineController.SalvoLabel(sp), (int)sp);
        _salvoDropdown.ItemSelected += idx =>
        {
            if (_syncingUi) return;
            var rule = CurrentRule();
            if (rule == null) return;
            rule.Salvo = (SalvoPolicy)_salvoDropdown.GetItemId((int)idx);
            Controller?.NotifyChanged();
            DoctrineUpdated?.Invoke();
        };
        salvoCol.AddChild(_salvoDropdown);
        salvoCol.AddChild(S.MakeLabel("Controls rounds fired per volley & assessment pause.", 10, S.TextDim));
        salvoPanel.AddChild(salvoCol);
        policyGrid.AddChild(salvoPanel);

        // Right: ARH EMCON Policy (Custom ARH threats only!)
        var emconPanel = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        emconPanel.AddThemeStyleboxOverride("panel", S.PanelBox(S.Divider, S.PanelBgDeep, 4, 8));
        var emconCol = new VBoxContainer();
        emconCol.AddThemeConstantOverride("separation", 5);
        _emconHeaderLbl = S.MakeLabel("ARH THREAT EMCON POLICY", 10, S.Unknown);
        emconCol.AddChild(_emconHeaderLbl);

        _emconDropdown = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill, FocusMode = FocusModeEnum.None };
        foreach (ArhEmconPolicy ep in Enum.GetValues<ArhEmconPolicy>())
            _emconDropdown.AddItem(ShipDoctrineController.EmconLabel(ep), (int)ep);
        _emconDropdown.ItemSelected += idx =>
        {
            if (_syncingUi) return;
            var rule = CurrentRule();
            if (rule == null) return;
            rule.EmconPolicy = (ArhEmconPolicy)_emconDropdown.GetItemId((int)idx);
            Controller?.NotifyChanged();
            DoctrineUpdated?.Invoke();
            RefreshDoctrineView();
        };
        emconCol.AddChild(_emconDropdown);

        var emconRngRow = new HBoxContainer();
        emconRngRow.AddThemeConstantOverride("separation", 6);
        emconRngRow.AddChild(S.MakeLabel("EMCON Range:", 10, S.TextMuted));
        _emconRangeSlider = new HSlider { MinValue = 4f, MaxValue = 45f, Step = 1f, SizeFlagsHorizontal = SizeFlags.ExpandFill, FocusMode = FocusModeEnum.None };
        _emconRangeSlider.ValueChanged += v =>
        {
            if (_syncingUi) return;
            var rule = CurrentRule();
            if (rule == null) return;
            rule.EmconRangeNm = (float)v;
            _emconRangeVal.Text = $"{v:0} nm";
            Controller?.NotifyChanged();
        };
        _emconRangeVal = S.MakeLabel("15 nm", 10, S.Unknown);
        _emconRangeVal.CustomMinimumSize = new Vector2(40, 0);
        emconRngRow.AddChild(_emconRangeSlider);
        emconRngRow.AddChild(_emconRangeVal);
        emconCol.AddChild(emconRngRow);

        _emconHintLbl = S.MakeLabel("Available only for Custom threats with ARH homing.", 10, S.TextDim);
        emconCol.AddChild(_emconHintLbl);

        _emconBox = emconPanel;
        emconPanel.AddChild(emconCol);
        policyGrid.AddChild(emconPanel);
        _doctrineView.AddChild(policyGrid);

        // Spacer
        _doctrineView.AddChild(new Control { SizeFlagsVertical = SizeFlags.ExpandFill });

        // Bottom bar
        _doctrineView.AddChild(S.MakeDivider());
        var botBar = new HBoxContainer();
        botBar.AddThemeConstantOverride("separation", 8);

        var btnLibrary = S.MakeButton("THREAT LIBRARY", S.RouteCyan, primary: true);
        btnLibrary.CustomMinimumSize = new Vector2(155, 28);
        btnLibrary.Pressed += ShowLibraryView;

        var btnClearTl = S.MakeButton("CLEAR TIMELINE", S.Unknown);
        btnClearTl.CustomMinimumSize = new Vector2(125, 28);
        btnClearTl.Pressed += () =>
        {
            var rule = CurrentRule();
            if (rule == null) return;
            rule.Triggers.Clear();
            Controller?.NotifyChanged();
            DoctrineUpdated?.Invoke();
            RefreshDoctrineView();
        };

        var btnResetDef = S.MakeButton("RESET PRESET", S.TextMuted);
        btnResetDef.CustomMinimumSize = new Vector2(115, 28);
        btnResetDef.Pressed += () =>
        {
            if (Controller == null) return;
            int idx = Controller.ActivePresetIndex;
            Controller.BuildDefaultPresets();
            Controller.SetActivePreset(idx);
            DoctrineUpdated?.Invoke();
            RefreshDoctrineView();
        };

        var spacer = new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        var btnDone = S.MakeButton("CLOSE", S.Friendly);
        btnDone.CustomMinimumSize = new Vector2(90, 28);
        btnDone.Pressed += () => Visible = false;

        botBar.AddChild(btnLibrary);
        botBar.AddChild(btnClearTl);
        botBar.AddChild(btnResetDef);
        botBar.AddChild(spacer);
        botBar.AddChild(btnDone);
        _doctrineView.AddChild(botBar);

        // ===================================================================== THREAT LIBRARY VIEW
        _libraryView = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            Visible = false,
        };
        _libraryView.AddThemeConstantOverride("separation", 8);
        root.AddChild(_libraryView);

        // Search & Sort row
        var libTop = new HBoxContainer();
        libTop.AddThemeConstantOverride("separation", 8);
        libTop.AddChild(S.MakeLabel("SEARCH:", 11, S.TextMuted));
        _searchEdit = new LineEdit
        {
            PlaceholderText = "Filter by name, seeker, NATO code...",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            ClearButtonEnabled = true,
        };
        _searchEdit.TextChanged += _ => RebuildLibraryList();
        libTop.AddChild(_searchEdit);

        libTop.AddChild(S.MakeLabel("SORT:", 11, S.TextMuted));
        _sortDropdown = new OptionButton { CustomMinimumSize = new Vector2(155, 26), FocusMode = FocusModeEnum.None };
        _sortDropdown.AddItem("Name (A-Z)", 0);
        _sortDropdown.AddItem("Speed (Fastest)", 1);
        _sortDropdown.AddItem("Max Range (Longest)", 2);
        _sortDropdown.AddItem("Seeker Type", 3);
        _sortDropdown.AddItem("Category", 4);
        _sortDropdown.ItemSelected += _ => RebuildLibraryList();
        libTop.AddChild(_sortDropdown);
        _libraryView.AddChild(libTop);

        // Column headers
        var colHdr = new HBoxContainer();
        colHdr.AddThemeConstantOverride("separation", 6);
        AddColHeader(colHdr, "THREAT NAME", 215);
        AddColHeader(colHdr, "CLASS", 90);
        AddColHeader(colHdr, "MAX RANGE", 85);
        AddColHeader(colHdr, "SEEKER TYPE", 170);
        AddColHeader(colHdr, "SPEED", 110);
        _libraryView.AddChild(colHdr);

        // Scrollable threat rows
        var libScroll = new ScrollContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        _libraryList = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _libraryList.AddThemeConstantOverride("separation", 3);
        libScroll.AddChild(_libraryList);
        _libraryView.AddChild(libScroll);

        // Bottom bar of Threat Library
        _libraryView.AddChild(S.MakeDivider());
        var libBot = new HBoxContainer();
        libBot.AddThemeConstantOverride("separation", 8);

        var btnBack = S.MakeButton("← BACK TO DOCTRINE", S.TextMuted);
        btnBack.CustomMinimumSize = new Vector2(160, 28);
        btnBack.Pressed += ShowDoctrineView;

        var libSpacer = new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill };

        _btnCustomDoctrine = S.MakeButton("CUSTOM DOCTRINE", S.Hostile, primary: true);
        _btnCustomDoctrine.CustomMinimumSize = new Vector2(170, 28);
        _btnCustomDoctrine.Disabled = true; // greyed out unless a threat is selected!
        _btnCustomDoctrine.Pressed += OnOpenCustomDoctrineFromLibrary;

        libBot.AddChild(btnBack);
        libBot.AddChild(libSpacer);
        libBot.AddChild(_btnCustomDoctrine);
        _libraryView.AddChild(libBot);
    }

    private void RefreshRoeBar()
    {
        var sh = Controller?.Ship;
        var cur = sh != null && IsInstanceValid(sh) ? RoeEvaluator.GetRoe(sh) : RoeEvaluator.GetSideRoe(0);
        RoeState[] roeStates = { RoeState.WeaponsHold, RoeState.WeaponsTight, RoeState.WeaponsFree };
        for (int i = 0; i < 3; i++)
        {
            bool active = cur == roeStates[i];
            Color c = roeStates[i] == RoeState.WeaponsFree ? S.Hostile : roeStates[i] == RoeState.WeaponsTight ? S.Unknown : S.RouteCyan;
            _roeBtns[i].AddThemeStyleboxOverride("normal", S.ButtonBox(c, active));
        }
        bool enforced = RoeRules.Load().Enforced;
        _roeStatusLbl.Text = enforced ? $"ENFORCED · {cur.ToString().ToUpper()}" : "NOT ENFORCED (F1 -> ROE)";
        _roeStatusLbl.AddThemeColorOverride("font_color", enforced ? S.HealthGood : S.TextDim);
    }

    private void BuildCustomInfoCard()
    {
        _customInfoCard = new PanelContainer
        {
            CustomMinimumSize = new Vector2(InfoCardWidth, 0),
            Size = new Vector2(InfoCardWidth, 340f),
            MouseFilter = MouseFilterEnum.Stop,
            Visible = false,
        };
        _customInfoCard.AddThemeStyleboxOverride("panel", S.PanelBox(S.PanelBorder, S.PanelBg, 3, 10));
        AddChild(_customInfoCard);

        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 5);
        _customInfoCard.AddChild(col);

        col.AddChild(S.MakeLabel("CUSTOM THREAT INTEL", 10, S.Hostile));

        // Vector silhouette picture box
        var picPanel = new PanelContainer { CustomMinimumSize = new Vector2(0, 74) };
        picPanel.AddThemeStyleboxOverride("panel", S.PanelBox(S.Divider, new Color(0.025f, 0.045f, 0.075f, 0.95f), 4, 4));
        _silhouetteCanvas = new ThreatSilhouetteCanvas { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        picPanel.AddChild(_silhouetteCanvas);
        col.AddChild(picPanel);

        _infoNameLbl = S.MakeLabel("THREAT NAME", 13, S.TextPrimary);
        _infoNatoLbl = S.MakeLabel("NATO CODE", 10, S.TextMuted);
        col.AddChild(_infoNameLbl);
        col.AddChild(_infoNatoLbl);
        col.AddChild(S.MakeDivider());

        col.AddChild(S.MakeKvRow("Class", out _infoCatVal));
        col.AddChild(S.MakeKvRow("Speed", out _infoSpeedVal, S.RouteCyan));
        col.AddChild(S.MakeKvRow("Max Range", out _infoRangeVal));
        col.AddChild(S.MakeKvRow("Seeker", out _infoSeekerVal, S.Unknown));
        col.AddChild(S.MakeKvRow("Profile", out _infoProfileVal));
        col.AddChild(S.MakeKvRow("Warhead", out _infoWarheadVal));

        col.AddChild(S.MakeDivider());
        _infoDescLbl = S.MakeLabel("", 10, S.TextMuted);
        _infoDescLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        col.AddChild(_infoDescLbl);
    }

    private static void AddColHeader(HBoxContainer row, string text, float width)
    {
        var l = S.MakeLabel(text, 10, S.Friendly);
        l.CustomMinimumSize = new Vector2(width, 0);
        row.AddChild(l);
    }

    private void CenterWindow()
    {
        Vector2 vp = GetViewport()?.GetVisibleRect().Size ?? new Vector2(1920f, 1080f);
        float w = Mathf.Max(_mainPanel.Size.X, MainWidth);
        float h = Mathf.Max(_mainPanel.Size.Y, MainHeight);
        float x = Mathf.Clamp((vp.X - w) * 0.5f, 16f, Mathf.Max(vp.X - w - 16f, 16f));
        float y = Mathf.Clamp((vp.Y - h) * 0.5f, 16f, Mathf.Max(vp.Y - h - 16f, 16f));
        _mainPanel.Position = new Vector2(x, y);
        SyncInfoCardPosition();
    }

    private void SyncInfoCardPosition()
    {
        if (_customInfoCard == null || _mainPanel == null) return;
        Vector2 vp = GetViewport()?.GetVisibleRect().Size ?? new Vector2(1920f, 1080f);
        float mainW = Mathf.Max(_mainPanel.Size.X, MainWidth);
        float cardX = _mainPanel.Position.X + mainW + 8f;
        // If card would go off right edge, dock it cleanly to the left edge or clamp inside viewport
        if (cardX + InfoCardWidth > vp.X - 8f)
            cardX = Mathf.Max(8f, vp.X - InfoCardWidth - 8f);
        float cardY = Mathf.Clamp(_mainPanel.Position.Y, 8f, Mathf.Max(vp.Y - 360f, 8f));
        _customInfoCard.Position = new Vector2(cardX, cardY);
    }

    // ========================================================================= PUBLIC API
    public void OpenForShip(Ship ship)
    {
        if (ship == null || !IsInstanceValid(ship)) return;
        Ship = ship;
        Controller = ShipDoctrineController.For(ship);
        _titleLbl.Text = $"UNIT SELF-DEFENSE DOCTRINE · {ship.Name.ToString().ToUpperInvariant()}";
        ShowDoctrineView();
        Visible = true;
        CenterWindow();
        MoveToFront();
    }

    public void ShowDoctrineView()
    {
        _doctrineView.Visible = true;
        _libraryView.Visible = false;
        RefreshDoctrineView();
    }

    public void ShowLibraryView()
    {
        _doctrineView.Visible = false;
        _libraryView.Visible = true;
        _customInfoCard.Visible = false;
        _selectedLibraryThreat = null;
        _btnCustomDoctrine.Disabled = true;
        RebuildLibraryList();
    }

    private void OnOpenCustomDoctrineFromLibrary()
    {
        if (_selectedLibraryThreat == null || Controller?.ActivePreset == null) return;
        _activeCustomThreat = _selectedLibraryThreat;
        _selectedCategory = ThreatCategory.Custom;
        // Reopen Doctrine Manager with a clean/fresh custom rule if not yet configured (no pre-populated selections)
        Controller.ActivePreset.GetOrCreateCustomRule(_activeCustomThreat.Id, clearIfNew: true);
        Controller.NotifyChanged();
        DoctrineUpdated?.Invoke();
        ShowDoctrineView();
    }

    private ThreatDoctrineRule CurrentRule()
    {
        var preset = Controller?.ActivePreset;
        if (preset == null) return null;
        if (_selectedCategory == ThreatCategory.Custom)
        {
            if (_activeCustomThreat == null) return null;
            return preset.GetOrCreateCustomRule(_activeCustomThreat.Id, clearIfNew: true);
        }
        return preset.GetCategoryRule(_selectedCategory);
    }

    private void RefreshDoctrineView()
    {
        RefreshRoeBar();
        if (Controller == null || Controller.ActivePreset == null) return;
        _syncingUi = true;

        _presetLbl.Text = $"Preset: {Controller.ActivePreset.Name}";
        _activeBadge.Text = Controller.DoctrineActive ? "● DOCTRINE ACTIVE" : "○ DOCTRINE OFF";
        _activeBadge.AddThemeColorOverride("font_color", Controller.DoctrineActive ? S.HealthGood : S.TextDim);

        // Select threat category in dropdown
        for (int i = 0; i < _threatDropdown.ItemCount; i++)
            if (_threatDropdown.GetItemId(i) == (int)_selectedCategory) { _threatDropdown.Selected = i; break; }

        bool isCustom = _selectedCategory == ThreatCategory.Custom;
        _customThreatPicker.Visible = isCustom;
        if (isCustom)
        {
            _customThreatPicker.Clear();
            int selIdx = 0;
            for (int i = 0; i < ThreatLibrary.All.Count; i++)
            {
                var tp = ThreatLibrary.All[i];
                bool hasRule = Controller.ActivePreset.CustomRules.ContainsKey(tp.Id);
                _customThreatPicker.AddItem(hasRule ? $"★ {tp.Name}" : tp.Name, i);
                _customThreatPicker.SetItemMetadata(i, tp.Id);
                if (_activeCustomThreat != null && tp.Id == _activeCustomThreat.Id) selIdx = i;
            }
            if (_activeCustomThreat == null && ThreatLibrary.All.Count > 0)
                _activeCustomThreat = ThreatLibrary.All[0];
            _customThreatPicker.Selected = selIdx;
        }

        // Speed assumption readout
        float speedMps = isCustom && _activeCustomThreat != null
            ? _activeCustomThreat.SpeedMetersPerSec
            : ThreatLibrary.StandardSpeedMps(_selectedCategory);
        float mach = speedMps / 340.3f;
        float knots = speedMps * 1.94384f;
        _threatSpeedLbl.Text = isCustom && _activeCustomThreat != null
            ? $"{_activeCustomThreat.Name} · Mach {mach:0.00} ({knots:0} kn)"
            : $"Assumed Speed: Mach {mach:0.00} ({knots:0} kn)";

        // Timeline bindings
        var rule = CurrentRule();
        _timeline.Rule = rule;
        _timeline.FittedSystems = Controller.GetFittedSystems();
        _timeline.ThreatSpeedMps = speedMps;
        _timeline.QueueRedraw();
        UpdateZoomLabel();

        // Salvo dropdown
        if (rule != null)
        {
            for (int i = 0; i < _salvoDropdown.ItemCount; i++)
                if (_salvoDropdown.GetItemId(i) == (int)rule.Salvo) { _salvoDropdown.Selected = i; break; }
        }

        // ARH EMCON policy (ONLY available for Custom threats with ARH homing!)
        bool emconEnabled = isCustom && _activeCustomThreat != null && _activeCustomThreat.IsArh;
        _emconDropdown.Disabled = !emconEnabled;
        _emconRangeSlider.Editable = emconEnabled && rule != null && rule.EmconPolicy != ArhEmconPolicy.None;
        _emconHeaderLbl.AddThemeColorOverride("font_color", emconEnabled ? S.Unknown : S.TextDim);
        if (rule != null)
        {
            for (int i = 0; i < _emconDropdown.ItemCount; i++)
                if (_emconDropdown.GetItemId(i) == (int)rule.EmconPolicy) { _emconDropdown.Selected = i; break; }
            _emconRangeSlider.Value = rule.EmconRangeNm;
            _emconRangeVal.Text = $"{rule.EmconRangeNm:0} nm";
        }
        _emconHintLbl.Text = emconEnabled
            ? "ARH homing detected: ship will silence vulnerable radars inside EMCON range."
            : "Available only for Custom threats with ARH homing.";

        // Attached Top-Right Custom Threat Info Card
        _customInfoCard.Visible = _doctrineView.Visible && isCustom && _activeCustomThreat != null;
        if (_customInfoCard.Visible && _activeCustomThreat != null)
        {
            PopulateCustomInfoCard(_activeCustomThreat);
            SyncInfoCardPosition();
        }

        _syncingUi = false;
    }

    private void PopulateCustomInfoCard(ThreatProfile p)
    {
        _silhouetteCanvas.Kind = p.Silhouette;
        _silhouetteCanvas.IsArh = p.IsArh;
        _silhouetteCanvas.QueueRedraw();
        _infoNameLbl.Text = p.Name;
        _infoNatoLbl.Text = p.NatoCode;
        _infoCatVal.Text = ThreatLibrary.CategoryLabel(p.Category);
        _infoSpeedVal.Text = $"Mach {p.SpeedMach:0.00} ({p.SpeedKnots:0} kn)";
        _infoRangeVal.Text = $"{p.MaxRangeNm:0} nm";
        _infoSeekerVal.Text = p.IsArh ? $"{p.SeekerType} [ARH]" : p.SeekerType;
        _infoSeekerVal.AddThemeColorOverride("font_color", p.IsArh ? S.Unknown : S.TextPrimary);
        _infoProfileVal.Text = p.FlightProfile;
        _infoWarheadVal.Text = $"{p.WarheadKg} kg HE";
        _infoDescLbl.Text = p.Description;
    }

    private void UpdateZoomLabel()
    {
        _zoomLbl.Text = $"VIEW: {_timeline.ViewMinNm:0.#} – {_timeline.ViewMaxNm:0.#} nm";
    }

    // ========================================================================= TIMELINE CONTEXT MENU
    private void OnTimelineRightClicked(Vector2 screenPos, float rangeNm, TimelineTrigger hitTrigger)
    {
        if (Controller == null || CurrentRule() == null) return;
        _contextRangeNm = Mathf.Clamp(rangeNm, 0.2f, 120f);
        _contextHoverTrigger = hitTrigger;

        _contextMenu.Clear();
        int id = 0;

        if (hitTrigger != null)
        {
            _contextMenu.AddItem($"✕ Remove {ShipDoctrineController.WeaponShortName(hitTrigger.Weapon)} ({hitTrigger.RangeNm:0.0} nm)", 900);
            _contextMenu.AddSeparator();
        }

        var systems = Controller.GetFittedSystems();
        foreach (var sys in systems)
        {
            string label = sys.Fitted
                ? $"+ Add {sys.Label} at {_contextRangeNm:0.0} nm"
                : $"{sys.Label} (Not Fitted)";
            _contextMenu.AddItem(label, 100 + (int)sys.Kind);
            int itemIdx = _contextMenu.ItemCount - 1;
            if (!sys.Fitted)
                _contextMenu.SetItemDisabled(itemIdx, true);
            else if (_contextRangeNm > sys.MaxRangeNm)
                _contextMenu.SetItemText(itemIdx, $"+ Add {sys.Label} at {_contextRangeNm:0.0} nm (Max {sys.MaxRangeNm:0.#} nm)");
            id++;
        }

        _contextMenu.Position = new Vector2I((int)screenPos.X, (int)screenPos.Y);
        _contextMenu.Popup();
    }

    private void OnContextMenuSelected(long id)
    {
        var rule = CurrentRule();
        if (rule == null) return;

        if (id == 900 && _contextHoverTrigger != null)
        {
            rule.Triggers.Remove(_contextHoverTrigger);
        }
        else if (id >= 100 && id < 200)
        {
            var kind = (WeaponSystemKind)(id - 100);
            rule.Triggers.Add(new TimelineTrigger(kind, _contextRangeNm));
            rule.SortTriggers();
        }

        Controller?.NotifyChanged();
        DoctrineUpdated?.Invoke();
        _timeline.QueueRedraw();
    }

    // ========================================================================= THREAT LIBRARY LIST
    private void RebuildLibraryList()
    {
        foreach (Node ch in _libraryList.GetChildren()) ch.QueueFree();
        _libraryRowBtns.Clear();

        string q = (_searchEdit?.Text ?? "").Trim().ToLowerInvariant();
        IEnumerable<ThreatProfile> items = ThreatLibrary.All;
        if (!string.IsNullOrEmpty(q))
        {
            items = items.Where(t =>
                t.Name.ToLowerInvariant().Contains(q)
                || t.NatoCode.ToLowerInvariant().Contains(q)
                || t.SeekerType.ToLowerInvariant().Contains(q)
                || ThreatLibrary.CategoryLabel(t.Category).ToLowerInvariant().Contains(q));
        }

        int sortId = _sortDropdown?.GetSelectedId() ?? 0;
        items = sortId switch
        {
            1 => items.OrderByDescending(t => t.SpeedMach),
            2 => items.OrderByDescending(t => t.MaxRangeNm),
            3 => items.OrderBy(t => t.SeekerType),
            4 => items.OrderBy(t => t.Category).ThenBy(t => t.Name),
            _ => items.OrderBy(t => t.Name),
        };

        foreach (var tp in items)
        {
            var profile = tp;
            bool selected = _selectedLibraryThreat?.Id == profile.Id;
            bool hasCustom = Controller?.ActivePreset?.CustomRules.ContainsKey(profile.Id) == true;

            var btn = new Button
            {
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                CustomMinimumSize = new Vector2(0, 28),
                FocusMode = FocusModeEnum.None,
                Alignment = HorizontalAlignment.Left,
            };
            Color border = selected ? S.Hostile : (hasCustom ? S.Friendly : S.Divider);
            Color bg = selected ? new Color(0.24f, 0.11f, 0.12f, 0.90f) : S.PanelBgDeep;
            btn.AddThemeStyleboxOverride("normal", S.PanelBox(border, bg, 3, 6));
            btn.AddThemeStyleboxOverride("hover", S.PanelBox(S.RouteCyan, new Color(0.10f, 0.16f, 0.24f, 0.92f), 3, 6));
            btn.AddThemeStyleboxOverride("pressed", S.PanelBox(S.Hostile, new Color(0.26f, 0.12f, 0.12f, 0.95f), 3, 6));

            var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            row.AddThemeConstantOverride("separation", 6);
            row.SetAnchorsPreset(LayoutPreset.FullRect);
            row.OffsetLeft = 6; row.OffsetRight = -6;

            AddCell(row, hasCustom ? $"★ {profile.Name}" : profile.Name, 215, selected ? Colors.White : S.TextPrimary);
            AddCell(row, ThreatLibrary.CategoryLabel(profile.Category), 90, S.TextMuted);
            AddCell(row, $"{profile.MaxRangeNm:0} nm", 85, S.TextPrimary);
            AddCell(row, profile.IsArh ? $"{profile.SeekerType} [ARH]" : profile.SeekerType, 170, profile.IsArh ? S.Unknown : S.TextMuted);
            AddCell(row, $"M {profile.SpeedMach:0.0} ({profile.SpeedKnots:0} kn)", 110, S.RouteCyan);

            btn.AddChild(row);
            btn.Pressed += () =>
            {
                _selectedLibraryThreat = profile;
                _btnCustomDoctrine.Disabled = false;
                RebuildLibraryList();
            };

            _libraryList.AddChild(btn);
            _libraryRowBtns[profile.Id] = btn;
        }
    }

    private static void AddCell(HBoxContainer row, string text, float width, Color color)
    {
        var l = S.MakeLabel(text, 11, color);
        l.CustomMinimumSize = new Vector2(width, 0);
        l.VerticalAlignment = VerticalAlignment.Center;
        l.ClipText = true;
        l.MouseFilter = MouseFilterEnum.Ignore;
        row.AddChild(l);
    }

    // ========================================================================= ALGORITHMIC TIMELINE CANVAS
    private sealed partial class TimelineCanvas : Control
    {
        public const float MinNm = 0f;
        public const float MaxNm = 120f;

        public ThreatDoctrineRule Rule;
        public List<FittedDefenceSystem> FittedSystems = new();
        public float ThreatSpeedMps = 300f;

        public float ViewMinNm { get; private set; } = 0f;
        public float ViewMaxNm { get; private set; } = 120f;

        public event Action<Vector2, float, TimelineTrigger> RightClicked;
        public event Action ZoomChanged;
        public event Action TriggerMoved;

        private bool _hovering;
        private Vector2 _mousePos;
        private TimelineTrigger _dragging;

        public void ResetZoom()
        {
            ViewMinNm = 0f;
            ViewMaxNm = 120f;
            QueueRedraw();
        }

        /// <summary>
        /// Piecewise algorithmic mapping: 0..10 nm gets 45% of total non-linear scale;
        /// 10..120 nm is logarithmically compressed into the remaining 55%.
        /// </summary>
        private static float RangeToNorm(float nm)
        {
            nm = Mathf.Clamp(nm, MinNm, MaxNm);
            if (nm <= 10f)
                return 0.45f * (nm / 10f);
            float logPart = Mathf.Log(1f + (nm - 10f) / 10f) / Mathf.Log(12f); // 10->0, 120->1
            return 0.45f + 0.55f * logPart;
        }

        private static float NormToRange(float u)
        {
            u = Mathf.Clamp(u, 0f, 1f);
            if (u <= 0.45f)
                return (u / 0.45f) * 10f;
            float t = (u - 0.45f) / 0.55f;
            return 10f + 10f * (Mathf.Pow(12f, t) - 1f);
        }

        private float RangeToX(float nm, float padL, float plotW)
        {
            float uMin = RangeToNorm(ViewMinNm);
            float uMax = RangeToNorm(ViewMaxNm);
            float u = RangeToNorm(nm);
            float frac = (u - uMin) / Mathf.Max(uMax - uMin, 0.0001f);
            return padL + frac * plotW;
        }

        private float XToRange(float x, float padL, float plotW)
        {
            float frac = Mathf.Clamp((x - padL) / Mathf.Max(plotW, 1f), 0f, 1f);
            float uMin = RangeToNorm(ViewMinNm);
            float uMax = RangeToNorm(ViewMaxNm);
            float u = Mathf.Lerp(uMin, uMax, frac);
            return NormToRange(u);
        }

        private TimelineTrigger FindTriggerNear(Vector2 pos, float padL, float plotW, float axisY)
        {
            if (Rule == null) return null;
            TimelineTrigger best = null;
            float bestD = 18f;
            foreach (var tr in Rule.Triggers)
            {
                float tx = RangeToX(tr.RangeNm, padL, plotW);
                float d = Mathf.Abs(pos.X - tx);
                if (d < bestD && pos.Y >= axisY - 58f && pos.Y <= axisY + 24f)
                {
                    bestD = d;
                    best = tr;
                }
            }
            return best;
        }

        public override void _GuiInput(InputEvent @event)
        {
            const float padL = 34f, padR = 18f;
            float plotW = Mathf.Max(Size.X - padL - padR, 40f);
            float axisY = Size.Y - 38f;

            if (@event is InputEventMouseMotion mm)
            {
                _hovering = true;
                _mousePos = mm.Position;
                if (_dragging != null)
                {
                    float nm = XToRange(mm.Position.X, padL, plotW);
                    _dragging.RangeNm = Mathf.Clamp(nm, 0.2f, 120f);
                    Rule?.SortTriggers();
                    TriggerMoved?.Invoke();
                }
                QueueRedraw();
            }
            else if (@event is InputEventMouseButton mb)
            {
                if (mb.ButtonIndex == MouseButton.WheelUp && mb.Pressed)
                {
                    ZoomAt(mmPos: mb.Position.X, factor: 0.72f, padL, plotW);
                    AcceptEvent();
                }
                else if (mb.ButtonIndex == MouseButton.WheelDown && mb.Pressed)
                {
                    ZoomAt(mmPos: mb.Position.X, factor: 1.38f, padL, plotW);
                    AcceptEvent();
                }
                else if (mb.ButtonIndex == MouseButton.Right && mb.Pressed)
                {
                    float nm = XToRange(mb.Position.X, padL, plotW);
                    var hit = FindTriggerNear(mb.Position, padL, plotW, axisY);
                    RightClicked?.Invoke(GetScreenPosition() + mb.Position, nm, hit);
                    AcceptEvent();
                }
                else if (mb.ButtonIndex == MouseButton.Left)
                {
                    if (mb.Pressed)
                    {
                        _dragging = FindTriggerNear(mb.Position, padL, plotW, axisY);
                    }
                    else if (_dragging != null)
                    {
                        _dragging = null;
                        TriggerMoved?.Invoke();
                    }
                    QueueRedraw();
                }
            }
        }

        private void ZoomAt(float mmPos, float factor, float padL, float plotW)
        {
            float frac = Mathf.Clamp((mmPos - padL) / Mathf.Max(plotW, 1f), 0f, 1f);
            float uMin = RangeToNorm(ViewMinNm);
            float uMax = RangeToNorm(ViewMaxNm);
            float uCenter = Mathf.Lerp(uMin, uMax, frac);
            float span = Mathf.Clamp((uMax - uMin) * factor, 0.08f, 1.0f);
            float newMin = Mathf.Clamp(uCenter - frac * span, 0f, 1f - span);
            float newMax = Mathf.Clamp(newMin + span, span, 1f);
            ViewMinNm = NormToRange(newMin);
            ViewMaxNm = NormToRange(newMax);
            if (ViewMaxNm - ViewMinNm > 118f) { ViewMinNm = 0f; ViewMaxNm = 120f; }
            ZoomChanged?.Invoke();
            QueueRedraw();
        }

        public override void _Notification(int what)
        {
            if (what == (int)NotificationMouseExit)
            {
                _hovering = false;
                _dragging = null;
                QueueRedraw();
            }
        }

        public override void _Draw()
        {
            const float padL = 34f, padR = 18f;
            float w = Size.X, h = Size.Y;
            float plotW = Mathf.Max(w - padL - padR, 40f);
            float axisY = h - 38f;
            var font = ThemeDB.FallbackFont;

            // Subtle fitted weapon max-range envelope bands
            int bandIdx = 0;
            foreach (var sys in FittedSystems)
            {
                if (!sys.Fitted) continue;
                float x0 = Mathf.Clamp(RangeToX(0f, padL, plotW), padL, padL + plotW);
                float x1 = Mathf.Clamp(RangeToX(Mathf.Min(sys.MaxRangeNm, 120f), padL, plotW), padL, padL + plotW);
                float by = axisY - 12f - bandIdx * 7f;
                if (x1 > x0 + 1f && by > 16f)
                {
                    DrawRect(new Rect2(x0, by, x1 - x0, 4f), new Color(sys.BadgeColor.R, sys.BadgeColor.G, sys.BadgeColor.B, 0.18f), true);
                }
                bandIdx++;
            }

            // Main horizontal axis
            DrawLine(new Vector2(padL, axisY), new Vector2(padL + plotW, axisY), S.Friendly, 2f);

            // Own ship icon at 0 nm (left)
            if (ViewMinNm <= 0.1f)
            {
                Vector2 shipPt = new(padL, axisY);
                DrawCircle(shipPt, 5f, S.Friendly);
                DrawString(font, new Vector2(6f, axisY + 4f), "SHIP", HorizontalAlignment.Left, -1, 9, S.Friendly);
            }

            // Algorithmic ticks (fine 1..10 nm, then 10 nm steps out to 120 nm)
            float[] ticks = { 0f, 1f, 2f, 3f, 4f, 5f, 6f, 8f, 10f, 20f, 30f, 40f, 50f, 60f, 80f, 100f, 120f };
            float lastLblX = -999f;
            foreach (float nm in ticks)
            {
                if (nm < ViewMinNm - 0.01f || nm > ViewMaxNm + 0.01f) continue;
                float x = RangeToX(nm, padL, plotW);
                bool major = nm == 0f || nm == 1f || nm == 5f || nm == 10f || nm % 20f == 0f;
                float tickH = major ? 9f : 5f;
                DrawLine(new Vector2(x, axisY - tickH * 0.5f), new Vector2(x, axisY + tickH), major ? S.TextMuted : S.Divider, major ? 1.5f : 1f);
                if (major || (ViewMaxNm - ViewMinNm < 22f))
                {
                    if (x - lastLblX >= 28f)
                    {
                        DrawString(font, new Vector2(x - 10f, axisY + 21f), $"{nm:0}", HorizontalAlignment.Left, -1, 10, major ? S.TextPrimary : S.TextMuted);
                        lastLblX = x;
                    }
                }
            }
            DrawString(font, new Vector2(padL + plotW - 22f, axisY + 33f), "nm", HorizontalAlignment.Left, -1, 9, S.TextDim);

            // Draw weapon trigger markers on the timeline
            if (Rule != null)
            {
                // Stagger vertical heights slightly when markers are close so labels never overlap
                var placed = new List<(float x, int tier)>();
                foreach (var tr in Rule.Triggers)
                {
                    if (tr.RangeNm < ViewMinNm || tr.RangeNm > ViewMaxNm) continue;
                    float x = RangeToX(tr.RangeNm, padL, plotW);
                    int tier = 0;
                    foreach (var p in placed)
                        if (Mathf.Abs(p.x - x) < 58f && p.tier == tier) tier = (tier + 1) % 3;
                    placed.Add((x, tier));

                    Color col = ShipDoctrineController.WeaponColor(tr.Weapon);
                    float flagY = axisY - 26f - tier * 26f;

                    DrawLine(new Vector2(x, axisY), new Vector2(x, flagY + 8f), col, 1.8f);
                    // Diamond on axis
                    DrawPolygon(new[]
                    {
                        new Vector2(x, axisY - 5f),
                        new Vector2(x + 5f, axisY),
                        new Vector2(x, axisY + 5f),
                        new Vector2(x - 5f, axisY),
                    }, new[] { col });

                    // Flag pill
                    string tag = $"{ShipDoctrineController.WeaponShortName(tr.Weapon)} {tr.RangeNm:0.#}";
                    float pillW = Mathf.Max(54f, tag.Length * 6.2f + 10f);
                    float px = Mathf.Clamp(x - pillW * 0.5f, padL, padL + plotW - pillW);
                    var pillRect = new Rect2(px, flagY - 12f, pillW, 18f);
                    DrawRect(pillRect, new Color(0.05f, 0.08f, 0.13f, 0.94f), true);
                    DrawRect(pillRect, col, false, 1.3f);
                    DrawString(font, new Vector2(px + 5f, flagY + 1f), tag, HorizontalAlignment.Left, -1, 10, col);
                }
            }

            // Dynamic mouse-hover vertical reticle + live Time-To-Go (TTG) tooltip
            if (_hovering && _mousePos.X >= padL && _mousePos.X <= padL + plotW)
            {
                float hoverNm = XToRange(_mousePos.X, padL, plotW);
                float rangeM = hoverNm * ThreatLibrary.MetersPerNm;
                float ttgSec = rangeM / Mathf.Max(ThreatSpeedMps, 10f);
                string ttgStr = FormatTtg(ttgSec);

                DrawLine(new Vector2(_mousePos.X, 12f), new Vector2(_mousePos.X, axisY + 6f), new Color(0.35f, 0.90f, 1.0f, 0.65f), 1.2f);

                string tip = $"{hoverNm:0.0} nm  ·  TTG {ttgStr}";
                float tipW = tip.Length * 6.5f + 16f;
                float tx = _mousePos.X + 12f;
                if (tx + tipW > w - 6f) tx = _mousePos.X - tipW - 12f;
                float ty = Mathf.Clamp(_mousePos.Y - 26f, 8f, axisY - 30f);

                var tipRect = new Rect2(tx, ty, tipW, 22f);
                DrawRect(tipRect, new Color(0.03f, 0.06f, 0.10f, 0.96f), true);
                DrawRect(tipRect, S.RouteCyan, false, 1.2f);
                DrawString(font, new Vector2(tx + 8f, ty + 15f), tip, HorizontalAlignment.Left, -1, 11, S.RouteCyan);
            }
        }

        private static string FormatTtg(float sec)
        {
            if (sec < 60f) return $"{sec:0.0} s";
            int total = Mathf.RoundToInt(sec);
            int m = total / 60;
            int s = total % 60;
            return $"{m:00}:{s:00}";
        }
    }

    // ========================================================================= THREAT SILHOUETTE CANVAS
    private sealed partial class ThreatSilhouetteCanvas : Control
    {
        public ThreatSilhouetteKind Kind = ThreatSilhouetteKind.SubsonicCruise;
        public bool IsArh;

        public override void _Draw()
        {
            float w = Size.X, h = Size.Y;
            float cx = w * 0.5f, cy = h * 0.52f;
            Color body = new(0.82f, 0.87f, 0.92f);
            Color accent = IsArh ? S.Unknown : S.Hostile;
            Color grid = new(0.18f, 0.28f, 0.38f, 0.35f);

            // Subtle tactical radar reticle grid
            DrawLine(new Vector2(8f, cy), new Vector2(w - 8f, cy), grid, 1f);
            DrawLine(new Vector2(cx, 6f), new Vector2(cx, h - 6f), grid, 1f);

            switch (Kind)
            {
                case ThreatSilhouetteKind.BallisticAsbm:
                    // Steep diving ballistic reentry vehicle
                    DrawPolygon(new[]
                    {
                        new Vector2(cx + 58f, cy - 18f),
                        new Vector2(cx + 10f, cy - 6f),
                        new Vector2(cx - 56f, cy + 16f),
                        new Vector2(cx - 50f, cy + 22f),
                        new Vector2(cx + 16f, cy + 4f),
                    }, new[] { body });
                    // Aft stabilizing flares
                    DrawLine(new Vector2(cx - 52f, cy + 18f), new Vector2(cx - 66f, cy + 12f), accent, 2.5f);
                    DrawLine(new Vector2(cx - 48f, cy + 21f), new Vector2(cx - 56f, cy + 30f), accent, 2.5f);
                    break;

                case ThreatSilhouetteKind.SupersonicRamjet:
                    // Sleek ramjet nose cone + chin inlet + clipped delta fins
                    DrawPolygon(new[]
                    {
                        new Vector2(cx + 68f, cy),
                        new Vector2(cx + 32f, cy - 6f),
                        new Vector2(cx - 60f, cy - 6f),
                        new Vector2(cx - 64f, cy),
                        new Vector2(cx - 60f, cy + 6f),
                        new Vector2(cx + 32f, cy + 6f),
                    }, new[] { body });
                    // Ramjet intake & fins
                    DrawPolygon(new[] { new Vector2(cx + 14f, cy + 6f), new Vector2(cx - 12f, cy + 12f), new Vector2(cx - 24f, cy + 6f) }, new[] { accent });
                    DrawPolygon(new[] { new Vector2(cx - 34f, cy - 6f), new Vector2(cx - 54f, cy - 18f), new Vector2(cx - 60f, cy - 6f) }, new[] { accent });
                    DrawPolygon(new[] { new Vector2(cx - 34f, cy + 6f), new Vector2(cx - 54f, cy + 18f), new Vector2(cx - 60f, cy + 6f) }, new[] { accent });
                    break;

                case ThreatSilhouetteKind.LoiteringDrone:
                    // Delta-wing OWA-UAV
                    DrawPolygon(new[]
                    {
                        new Vector2(cx + 48f, cy),
                        new Vector2(cx - 36f, cy - 22f),
                        new Vector2(cx - 42f, cy - 20f),
                        new Vector2(cx - 28f, cy),
                        new Vector2(cx - 42f, cy + 20f),
                        new Vector2(cx - 36f, cy + 22f),
                    }, new[] { body });
                    DrawLine(new Vector2(cx - 40f, cy - 22f), new Vector2(cx - 40f, cy - 12f), accent, 2.5f);
                    DrawLine(new Vector2(cx - 40f, cy + 22f), new Vector2(cx - 40f, cy + 12f), accent, 2.5f);
                    break;

                default:
                    // Subsonic sea-skimming cruise missile (mid-wings + tail fins)
                    DrawPolygon(new[]
                    {
                        new Vector2(cx + 62f, cy),
                        new Vector2(cx + 42f, cy - 6f),
                        new Vector2(cx - 56f, cy - 6f),
                        new Vector2(cx - 60f, cy),
                        new Vector2(cx - 56f, cy + 6f),
                        new Vector2(cx + 42f, cy + 6f),
                    }, new[] { body });
                    // Mid-body swept wings
                    DrawPolygon(new[] { new Vector2(cx + 6f, cy - 6f), new Vector2(cx - 12f, cy - 22f), new Vector2(cx - 20f, cy - 6f) }, new[] { accent });
                    DrawPolygon(new[] { new Vector2(cx + 6f, cy + 6f), new Vector2(cx - 12f, cy + 22f), new Vector2(cx - 20f, cy + 6f) }, new[] { accent });
                    // Tail fins
                    DrawPolygon(new[] { new Vector2(cx - 44f, cy - 6f), new Vector2(cx - 56f, cy - 14f), new Vector2(cx - 58f, cy - 6f) }, new[] { body });
                    DrawPolygon(new[] { new Vector2(cx - 44f, cy + 6f), new Vector2(cx - 56f, cy + 14f), new Vector2(cx - 58f, cy + 6f) }, new[] { body });
                    break;
            }
        }
    }
}
