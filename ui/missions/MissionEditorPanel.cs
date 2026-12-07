using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using NavalWargame.World.Campaign;
using NavalWargame.World.Missions;
using NavalWargame.World.Scenarios;
using S = NavalWargame.Ui.Tactical.TacticalStyle;

namespace NavalWargame.Ui.Missions;

/// <summary>
/// Clean 4-tab visual-thumbnail Mission &amp; Campaign Editor UI (<c>ui/missions/MissionEditorPanel.cs</c>),
/// matching Slice 7's zero-clutter side-bar design (<see cref="Ui.Scenarios.IslandMapEditorPanel"/>)
/// and <see cref="Ui.Tactical.TacticalStyle"/>.
/// <list type="bullet">
///   <item><b>UNITS:</b> 80×80 visual <c>.gltf</c> thumbnail cards + 1 single faction selector (BLUE / RED / NEUTRAL).</item>
///   <item><b>ZONES &amp; ROUTES:</b> 1-click Circle Zone, Polygon Zone, Patrol Route, and Neutral Shipping Lane tools with live translucent 3D/projected overlays.</item>
///   <item><b>EVENTS:</b> Readable <c>WHEN → IF → DO</c> cards + 4 starter templates + direct map-pick pills.</item>
///   <item><b>CAMPAIGN:</b> Branching Mission node list with WIN / LOSS links, InterSortieHours, and Save / Play.</item>
/// </list>
/// </summary>
public partial class MissionEditorPanel : Control
{
    public const int TabUnits = 0;
    public const int TabZonesRoutes = 1;
    public const int TabEvents = 2;
    public const int TabCampaign = 3;

    private const float SidebarWidth = 376f;
    private const int ThumbSize = 80;

    public enum MapTool
    {
        None,
        PlaceUnit,
        DrawCircleZone,
        DrawPolygonZone,
        DrawPatrolRoute,
        DrawShippingLane,
        PickZoneForEvent,
        PickUnitForEvent,
    }

    private sealed record UnitCatalogEntry(
        string ClassId,
        string DisplayName,
        string RoleTag,
        int DefaultSide,
        string ModelPath,
        float DefaultSpeedKnots,
        float DefaultAltitudeM,
        Color Accent);

    private static readonly UnitCatalogEntry[] UnitCatalog =
    {
        // Blue (US)
        new("ddg51", "DDG-51", "AEGIS DDG", 0, "res://assets/ships/ddg51/ddg51.gltf", 18f, 0f, S.Friendly),
        new("lcs2", "LCS-2", "LITTORAL", 0, "res://assets/ships/lcs2/lcs2.gltf", 22f, 0f, S.Friendly),
        new("ssn774", "SSN-774", "ATTACK SUB", 0, "res://assets/ships/ssn774/ssn774.gltf", 12f, 0f, S.Friendly),
        new("p8", "P-8A", "MPA / ASW", 0, "res://assets/aircraft/p8/p8.gltf", 340f, 3500f, S.Friendly),
        new("mh60r", "MH-60R", "ASW HELO", 0, "res://assets/aircraft/mh60r/mh60r.gltf", 110f, 300f, S.Friendly),
        new("mv22", "MV-22", "TILTROTOR", 0, "res://assets/aircraft/mv22/mv22.gltf", 210f, 1200f, S.Friendly),
        new("nmesis", "NMESIS", "SHORE NSM", 0, "res://assets/vehicles/nmesis/nmesis.gltf", 0f, 0f, S.Friendly),
        new("jltv", "JLTV", "RECON", 0, "res://assets/vehicles/jltv/jltv.gltf", 0f, 0f, S.Friendly),
        new("gator", "G/ATOR", "AIR RADAR", 0, "res://assets/vehicles/gator/gator_system.gltf", 0f, 0f, S.Friendly),
        new("fuel_tanker", "TANKER", "LOGISTICS", 0, "res://assets/vehicles/support/fuel_tanker_6x6.gltf", 0f, 0f, S.Friendly),
        new("munitions_truck", "AMMO", "LOGISTICS", 0, "res://assets/vehicles/support/munitions_truck_6x6.gltf", 0f, 0f, S.Friendly),

        // Red (PLAN)
        new("houbei", "TYPE 022", "FAC MISSILE", 1, "res://assets/ships/houbei/houbei.gltf", 28f, 0f, S.Hostile),
        new("j11", "J-11B", "FIGHTER", 1, "res://assets/aircraft/j11/j11.gltf", 460f, 5000f, S.Hostile),
        new("jh7", "JH-7A", "STRIKE", 1, "res://assets/aircraft/jh7/jh7.gltf", 420f, 3800f, S.Hostile),
        new("h6", "H-6K", "BOMBER", 1, "res://assets/aircraft/h6/h6.gltf", 400f, 5500f, S.Hostile),
        new("yj83_tel", "YJ-83 TEL", "COASTAL ASM", 1, "res://assets/vehicles/yj83_tel/yj83_tel.gltf", 0f, 0f, S.Hostile),
        new("shahed_launcher", "OWA TEL", "DRONE SWARM", 1, "res://assets/vehicles/shahed_launcher/shahed_launcher.gltf", 0f, 0f, S.Hostile),

        // Neutral
        new("cargo_ship", "MERCHANT", "SHIPPING", 2, "res://assets/ships/cargo_ship/cargo_ship.gltf", 12f, 0f, S.Unknown),
    };

    private static readonly Dictionary<string, Texture2D> _thumbCache = new(StringComparer.OrdinalIgnoreCase);

    public Camera3D Camera { get; set; }
    public ScenarioDefinition WorkingDefinition { get; private set; }
    public CampaignChainDefinition WorkingCampaign { get; private set; }
    public string SourcePath { get; private set; } = "";
    public int ActiveTab { get; private set; } = TabUnits;
    public int ActiveFaction { get; private set; } = 0; // 0=Blue, 1=Red, 2=Neutral
    public MapTool ActiveTool { get; private set; } = MapTool.PlaceUnit;
    public string SelectedClassId { get; private set; } = "ddg51";
    public float PlacementHeadingDeg { get; private set; } = 0f;

    public event Action<ScenarioDefinition, string> MissionSaved;
    public event Action<ScenarioDefinition, string> LaunchMissionRequested;
    public event Action<CampaignChainDefinition, string> PlayCampaignRequested;
    public event Action DefinitionMutated;

    // UI references
    private MissionMapOverlay _overlay;
    private PanelContainer _sidebar;
    private Button[] _tabButtons = new Button[4];
    private Control[] _tabPages = new Control[4];

    // Units tab
    private Button[] _factionButtons = new Button[3];
    private GridContainer _unitGrid;
    private readonly Dictionary<string, Button> _unitCardButtons = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, TextureRect> _unitCardThumbs = new(StringComparer.OrdinalIgnoreCase);
    private Label _unitHintLabel;
    private VBoxContainer _placedUnitsList;

    // Zones & Routes tab
    private Button _btnToolCircle;
    private Button _btnToolPoly;
    private Button _btnToolPatrol;
    private Button _btnToolShipping;
    private Button _btnFinishDraw;
    private Label _zoneHintLabel;
    private VBoxContainer _zonesList;
    private VBoxContainer _routesList;

    // Events tab
    private Label _eventPickBanner;
    private VBoxContainer _eventsList;

    // Campaign tab
    private LineEdit _campaignTitleEdit;
    private VBoxContainer _campaignNodeList;

    // Footer
    private LineEdit _missionTitleEdit;
    private Label _statusLabel;

    // Interactive drawing / selection state
    private int _selectedUnitIndex = -1;
    private bool _draggingCircle;
    private Vector3 _circleStartWorld;
    private Vector3 _circleCurrentWorld;
    private readonly List<Vector3> _draftPoints = new();
    private string _pickTargetEventId = "";
    private bool _renderingThumbs;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        ProcessMode = ProcessModeEnum.Always;

        WorkingDefinition ??= CreateDefaultDefinition();
        WorkingCampaign ??= CreateDefaultCampaign();

        BuildOverlay();
        BuildSidebar();

        SelectTab(TabUnits);
        SelectFaction(0);
        RebuildAllLists();
        _ = EnsureVisibleThumbnailsAsync();
    }

    public override void _Process(double delta)
    {
        if (Visible && _overlay != null)
            _overlay.QueueRedraw();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!Visible) return;

        if (@event is InputEventKey { Pressed: true, Echo: false } key)
        {
            if (key.Keycode == Key.Q)
            {
                PlacementHeadingDeg = (PlacementHeadingDeg - 15f + 360f) % 360f;
                RotateSelectedUnit(-15f);
                GetViewport().SetInputAsHandled();
                return;
            }
            if (key.Keycode == Key.E)
            {
                PlacementHeadingDeg = (PlacementHeadingDeg + 15f) % 360f;
                RotateSelectedUnit(15f);
                GetViewport().SetInputAsHandled();
                return;
            }
            if (key.Keycode == Key.Delete)
            {
                DeleteSelectedUnit();
                GetViewport().SetInputAsHandled();
                return;
            }
            if (key.Keycode == Key.Escape)
            {
                CancelDraftTool();
                GetViewport().SetInputAsHandled();
                return;
            }
        }

        if (@event is InputEventMouseButton mb)
        {
            if (IsMouseOverSidebar(mb.Position)) return;
            HandleMapMouseButton(mb);
        }
        else if (@event is InputEventMouseMotion mm && _draggingCircle)
        {
            if (TryRaycastOcean(mm.Position, out Vector3 worldPos))
            {
                _circleCurrentWorld = worldPos;
                _overlay?.QueueRedraw();
            }
        }
    }

    /// <summary>Binds an existing <see cref="ScenarioDefinition"/> to edit in place.</summary>
    public void BindDefinition(ScenarioDefinition def, string sourcePath = null)
    {
        WorkingDefinition = def ?? CreateDefaultDefinition();
        WorkingDefinition.SchemaVersion = Math.Max(WorkingDefinition.SchemaVersion, ScenarioDefinition.CurrentSchemaVersion);
        WorkingDefinition.Meta ??= new ScenarioMeta();
        WorkingDefinition.Units ??= new List<UnitSpawnSpec>();
        WorkingDefinition.TriggerZones ??= new List<TriggerZone>();
        WorkingDefinition.PatrolRoutes ??= new List<PatrolRoute>();
        WorkingDefinition.MissionEvents ??= new List<MissionEvent>();
        SourcePath = sourcePath ?? "";
        _selectedUnitIndex = -1;

        if (_missionTitleEdit != null)
            _missionTitleEdit.Text = string.IsNullOrWhiteSpace(WorkingDefinition.Meta.Title) ? "Custom Mission" : WorkingDefinition.Meta.Title;

        RebuildAllLists();
        QueueOverlayRedraw();
    }

    public void QueueOverlayRedraw() => _overlay?.QueueRedraw();

    // ------------------------------------------------------------------
    // UI Construction
    // ------------------------------------------------------------------

    private void BuildOverlay()
    {
        _overlay = new MissionMapOverlay(this)
        {
            Name = "MissionMapOverlay",
            MouseFilter = MouseFilterEnum.Ignore,
        };
        _overlay.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(_overlay);
    }

    private void BuildSidebar()
    {
        _sidebar = new PanelContainer
        {
            Name = "MissionEditorSidebar",
            MouseFilter = MouseFilterEnum.Stop,
        };
        _sidebar.AnchorLeft = 0f;
        _sidebar.AnchorTop = 0f;
        _sidebar.AnchorRight = 0f;
        _sidebar.AnchorBottom = 1f;
        _sidebar.OffsetLeft = 10f;
        _sidebar.OffsetTop = 68f;
        _sidebar.OffsetRight = 10f + SidebarWidth;
        _sidebar.OffsetBottom = -12f;
        _sidebar.AddThemeStyleboxOverride("panel", S.PanelBox(S.PanelBorder, null, 4, 10));
        AddChild(_sidebar);

        var root = new VBoxContainer();
        root.AddThemeConstantOverride("separation", 8);
        _sidebar.AddChild(root);

        // 4 Clean Tabs
        var tabRow = new HBoxContainer { Name = "MissionEditorTabs" };
        tabRow.AddThemeConstantOverride("separation", 4);
        root.AddChild(tabRow);

        string[] labels = { "UNITS", "ZONES & ROUTES", "EVENTS", "CAMPAIGN" };
        for (int i = 0; i < 4; i++)
        {
            int idx = i;
            var btn = S.MakeButton(labels[i], S.Friendly);
            btn.Name = $"MissionTab_{i}";
            btn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            btn.CustomMinimumSize = new Vector2(0f, 28f);
            btn.AddThemeFontSizeOverride("font_size", 10);
            btn.Pressed += () => SelectTab(idx);
            tabRow.AddChild(btn);
            _tabButtons[i] = btn;
        }

        root.AddChild(S.MakeDivider());

        // Tab content pages (direct children of root VBox so ExpandFill allocates full height cleanly)
        _tabPages[TabUnits] = BuildUnitsTab();
        _tabPages[TabZonesRoutes] = BuildZonesRoutesTab();
        _tabPages[TabEvents] = BuildEventsTab();
        _tabPages[TabCampaign] = BuildCampaignTab();

        for (int i = 0; i < 4; i++)
        {
            _tabPages[i].SizeFlagsHorizontal = SizeFlags.ExpandFill;
            _tabPages[i].SizeFlagsVertical = SizeFlags.ExpandFill;
            root.AddChild(_tabPages[i]);
        }

        root.AddChild(S.MakeDivider());

        // Footer: mission title + Save / Play
        var titleRow = new HBoxContainer();
        titleRow.AddThemeConstantOverride("separation", 6);
        root.AddChild(titleRow);

        titleRow.AddChild(S.MakeLabel("MISSION", 10, S.TextMuted));
        _missionTitleEdit = new LineEdit
        {
            Name = "MissionTitleEdit",
            Text = WorkingDefinition?.Meta?.Title ?? "Strait Ambush Mission",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0f, 24f),
        };
        _missionTitleEdit.AddThemeFontSizeOverride("font_size", 11);
        _missionTitleEdit.TextChanged += t =>
        {
            if (WorkingDefinition?.Meta != null) WorkingDefinition.Meta.Title = t;
        };
        titleRow.AddChild(_missionTitleEdit);

        var actionRow = new HBoxContainer();
        actionRow.AddThemeConstantOverride("separation", 6);
        root.AddChild(actionRow);

        var saveBtn = S.MakeButton("SAVE MISSION", S.Friendly);
        saveBtn.Name = "SaveMissionBtn";
        saveBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        saveBtn.CustomMinimumSize = new Vector2(0f, 28f);
        saveBtn.Pressed += () => SaveMission();
        actionRow.AddChild(saveBtn);

        var playBtn = S.MakeButton("PLAY MISSION", S.RouteCyan);
        playBtn.Name = "PlayMissionBtn";
        playBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        playBtn.CustomMinimumSize = new Vector2(0f, 28f);
        playBtn.Pressed += () =>
        {
            string saved = SaveMission();
            LaunchMissionRequested?.Invoke(WorkingDefinition, saved);
        };
        actionRow.AddChild(playBtn);

        _statusLabel = S.MakeLabel("Select a unit card and click the map to place.", 10, S.TextMuted);
        _statusLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        root.AddChild(_statusLabel);
    }

    private Control BuildUnitsTab()
    {
        var vbox = new VBoxContainer { Name = "UnitsTabPage" };
        vbox.AddThemeConstantOverride("separation", 6);

        // Single Faction Selector Row: BLUE (US) / RED (PLAN) / NEUTRAL
        var facRow = new HBoxContainer { Name = "FactionSelectorRow" };
        facRow.AddThemeConstantOverride("separation", 4);
        vbox.AddChild(facRow);

        (string label, Color col, int side)[] factions =
        {
            ("BLUE (US)", S.Friendly, 0),
            ("RED (PLAN)", S.Hostile, 1),
            ("NEUTRAL", S.Unknown, 2),
        };
        for (int i = 0; i < factions.Length; i++)
        {
            var f = factions[i];
            var btn = S.MakeButton(f.label, f.col);
            btn.Name = $"FactionBtn_{f.side}";
            btn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            btn.CustomMinimumSize = new Vector2(0f, 26f);
            btn.AddThemeFontSizeOverride("font_size", 10);
            btn.Pressed += () => SelectFaction(f.side);
            facRow.AddChild(btn);
            _factionButtons[i] = btn;
        }

        _unitHintLabel = S.MakeLabel("1 click picks a unit -> click map to place · Q/E rotate · Del remove", 10, S.TextMuted);
        _unitHintLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        vbox.AddChild(_unitHintLabel);

        // 80x80 Visual Thumbnail Card Grid
        var scroll = new ScrollContainer
        {
            SizeFlagsVertical = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        vbox.AddChild(scroll);

        _unitGrid = new GridContainer
        {
            Name = "UnitThumbnailGrid",
            Columns = 3,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        _unitGrid.AddThemeConstantOverride("h_separation", 6);
        _unitGrid.AddThemeConstantOverride("v_separation", 6);
        scroll.AddChild(_unitGrid);

        vbox.AddChild(S.MakeDivider());

        // Compact placed-units strip
        vbox.AddChild(S.MakeLabel("PLACED UNITS", 10, S.TextMuted));
        var placedScroll = new ScrollContainer
        {
            CustomMinimumSize = new Vector2(0f, 110f),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        vbox.AddChild(placedScroll);

        _placedUnitsList = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _placedUnitsList.AddThemeConstantOverride("separation", 3);
        placedScroll.AddChild(_placedUnitsList);

        return vbox;
    }

    private Control BuildZonesRoutesTab()
    {
        var vbox = new VBoxContainer { Name = "ZonesRoutesTabPage" };
        vbox.AddThemeConstantOverride("separation", 6);

        // 4 One-Click Visual Tools
        var toolGrid = new GridContainer { Columns = 2 };
        toolGrid.AddThemeConstantOverride("h_separation", 5);
        toolGrid.AddThemeConstantOverride("v_separation", 5);
        vbox.AddChild(toolGrid);

        _btnToolCircle = S.MakeButton("+ CIRCLE ZONE", S.RouteCyan);
        _btnToolCircle.CustomMinimumSize = new Vector2(0f, 28f);
        _btnToolCircle.Pressed += () => SetMapTool(MapTool.DrawCircleZone);
        toolGrid.AddChild(_btnToolCircle);

        _btnToolPoly = S.MakeButton("+ POLYGON ZONE", S.RouteCyan);
        _btnToolPoly.CustomMinimumSize = new Vector2(0f, 28f);
        _btnToolPoly.Pressed += () => SetMapTool(MapTool.DrawPolygonZone);
        toolGrid.AddChild(_btnToolPoly);

        _btnToolPatrol = S.MakeButton("+ PATROL ROUTE", S.Friendly);
        _btnToolPatrol.CustomMinimumSize = new Vector2(0f, 28f);
        _btnToolPatrol.Pressed += () => SetMapTool(MapTool.DrawPatrolRoute);
        toolGrid.AddChild(_btnToolPatrol);

        _btnToolShipping = S.MakeButton("+ SHIPPING LANE", S.Unknown);
        _btnToolShipping.CustomMinimumSize = new Vector2(0f, 28f);
        _btnToolShipping.Pressed += () => SetMapTool(MapTool.DrawShippingLane);
        toolGrid.AddChild(_btnToolShipping);

        var finishRow = new HBoxContainer();
        finishRow.AddThemeConstantOverride("separation", 6);
        vbox.AddChild(finishRow);

        _zoneHintLabel = S.MakeLabel("Click-drag on ocean for Circle Zone, or click points for Polygon / Route.", 10, S.TextMuted);
        _zoneHintLabel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _zoneHintLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        finishRow.AddChild(_zoneHintLabel);

        _btnFinishDraw = S.MakeButton("FINISH", S.Friendly);
        _btnFinishDraw.Visible = false;
        _btnFinishDraw.CustomMinimumSize = new Vector2(64f, 24f);
        _btnFinishDraw.Pressed += FinishDraftShape;
        finishRow.AddChild(_btnFinishDraw);

        vbox.AddChild(S.MakeDivider());

        var scroll = new ScrollContainer
        {
            SizeFlagsVertical = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        vbox.AddChild(scroll);

        var inner = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        inner.AddThemeConstantOverride("separation", 6);
        scroll.AddChild(inner);

        inner.AddChild(S.MakeLabel("TRIGGER ZONES", 10, S.RouteCyan));
        _zonesList = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _zonesList.AddThemeConstantOverride("separation", 4);
        inner.AddChild(_zonesList);

        inner.AddChild(S.MakeDivider());

        inner.AddChild(S.MakeLabel("PATROL ROUTES & SHIPPING LANES", 10, S.Unknown));
        _routesList = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _routesList.AddThemeConstantOverride("separation", 4);
        inner.AddChild(_routesList);

        return vbox;
    }

    private Control BuildEventsTab()
    {
        var vbox = new VBoxContainer { Name = "EventsTabPage" };
        vbox.AddThemeConstantOverride("separation", 6);

        vbox.AddChild(S.MakeLabel("STARTER TEMPLATES (1-CLICK)", 10, S.TextMuted));

        var tplGrid = new GridContainer { Columns = 2 };
        tplGrid.AddThemeConstantOverride("h_separation", 4);
        tplGrid.AddThemeConstantOverride("v_separation", 4);
        vbox.AddChild(tplGrid);

        AddTemplateBtn(tplGrid, "Ambush on Zone Entry", "ambush_zone", S.Hostile);
        AddTemplateBtn(tplGrid, "Timed Air Raid", "timed_air_raid", S.Hostile);
        AddTemplateBtn(tplGrid, "CIC Flash Intel", "cic_flash_intel", S.Friendly);
        AddTemplateBtn(tplGrid, "Mid-Battle Storm Shift", "storm_shift", S.Unknown);

        _eventPickBanner = S.MakeLabel("", 10, S.RouteCyan);
        _eventPickBanner.Visible = false;
        _eventPickBanner.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        vbox.AddChild(_eventPickBanner);

        vbox.AddChild(S.MakeDivider());
        vbox.AddChild(S.MakeLabel("EVENT CARDS (WHEN -> IF -> DO)", 10, S.Friendly));

        var scroll = new ScrollContainer
        {
            SizeFlagsVertical = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        vbox.AddChild(scroll);

        _eventsList = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _eventsList.AddThemeConstantOverride("separation", 6);
        scroll.AddChild(_eventsList);

        return vbox;
    }

    private void AddTemplateBtn(GridContainer grid, string label, string key, Color accent)
    {
        var b = S.MakeButton(label, accent);
        b.CustomMinimumSize = new Vector2(0f, 26f);
        b.AddThemeFontSizeOverride("font_size", 10);
        b.Pressed += () => AddTemplateEvent(key);
        grid.AddChild(b);
    }

    private Control BuildCampaignTab()
    {
        var vbox = new VBoxContainer { Name = "CampaignTabPage" };
        vbox.AddThemeConstantOverride("separation", 6);

        var hdr = new HBoxContainer();
        hdr.AddThemeConstantOverride("separation", 6);
        vbox.AddChild(hdr);

        hdr.AddChild(S.MakeLabel("CAMPAIGN", 10, S.TextMuted));
        _campaignTitleEdit = new LineEdit
        {
            Text = WorkingCampaign?.Title ?? "First Island Chain",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0f, 24f),
        };
        _campaignTitleEdit.AddThemeFontSizeOverride("font_size", 11);
        _campaignTitleEdit.TextChanged += t =>
        {
            if (WorkingCampaign != null) WorkingCampaign.Title = t;
        };
        hdr.AddChild(_campaignTitleEdit);

        var addNodeBtn = S.MakeButton("+ ADD SORTIE NODE", S.Friendly);
        addNodeBtn.CustomMinimumSize = new Vector2(0f, 24f);
        addNodeBtn.Pressed += () =>
        {
            int nextIdx = (WorkingCampaign?.Nodes?.Count ?? 0) + 1;
            AddCampaignNode($"sortie_{nextIdx}", $"res://scenarios/0{Math.Min(nextIdx, 5)}_dark_ocean_pid.json", 12f);
        };
        vbox.AddChild(addNodeBtn);

        var scroll = new ScrollContainer
        {
            SizeFlagsVertical = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        vbox.AddChild(scroll);

        _campaignNodeList = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _campaignNodeList.AddThemeConstantOverride("separation", 6);
        scroll.AddChild(_campaignNodeList);

        var btnRow = new HBoxContainer();
        btnRow.AddThemeConstantOverride("separation", 6);
        vbox.AddChild(btnRow);

        var saveCampBtn = S.MakeButton("SAVE CAMPAIGN", S.Friendly);
        saveCampBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        saveCampBtn.CustomMinimumSize = new Vector2(0f, 26f);
        saveCampBtn.Pressed += () => SaveCampaign();
        btnRow.AddChild(saveCampBtn);

        var playCampBtn = S.MakeButton("PLAY CAMPAIGN", S.Unknown);
        playCampBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        playCampBtn.CustomMinimumSize = new Vector2(0f, 26f);
        playCampBtn.Pressed += () =>
        {
            string path = SaveCampaign();
            PlayCampaignRequested?.Invoke(WorkingCampaign, path);
        };
        btnRow.AddChild(playCampBtn);

        return vbox;
    }

    // ------------------------------------------------------------------
    // Tab / Faction / Tool Selection
    // ------------------------------------------------------------------

    public void SelectTab(int index)
    {
        ActiveTab = Mathf.Clamp(index, 0, 3);
        for (int i = 0; i < 4; i++)
        {
            if (_tabPages[i] != null) _tabPages[i].Visible = i == ActiveTab;
            if (_tabButtons[i] != null)
            {
                bool active = i == ActiveTab;
                _tabButtons[i].AddThemeStyleboxOverride("normal",
                    S.ButtonBox(active ? S.Friendly : S.PanelBorder, active));
            }
        }

        if (ActiveTab == TabUnits)
        {
            SetMapTool(MapTool.PlaceUnit);
            _ = EnsureVisibleThumbnailsAsync();
        }
        else if (ActiveTab == TabZonesRoutes)
        {
            if (ActiveTool == MapTool.PlaceUnit || ActiveTool == MapTool.None)
                SetMapTool(MapTool.DrawCircleZone);
        }
        else
        {
            if (ActiveTool != MapTool.PickZoneForEvent && ActiveTool != MapTool.PickUnitForEvent)
                SetMapTool(MapTool.None);
        }
    }

    public void SelectFaction(int side)
    {
        ActiveFaction = Mathf.Clamp(side, 0, 2);
        Color[] cols = { S.Friendly, S.Hostile, S.Unknown };
        for (int i = 0; i < 3; i++)
        {
            if (_factionButtons[i] == null) continue;
            bool active = i == ActiveFaction;
            _factionButtons[i].AddThemeStyleboxOverride("normal",
                S.ButtonBox(active ? cols[i] : S.PanelBorder, active));
        }

        RebuildUnitCardGrid();
        _ = EnsureVisibleThumbnailsAsync();
    }

    public void SelectUnitClass(string classId)
    {
        if (string.IsNullOrWhiteSpace(classId)) return;
        SelectedClassId = classId.Trim();
        SetMapTool(MapTool.PlaceUnit);
        UpdateUnitCardHighlights();
        SetStatus($"Selected {SelectedClassId.ToUpperInvariant()} — click ocean/map to place (Q/E rotate).");
    }

    public void SetMapTool(MapTool tool)
    {
        ActiveTool = tool;
        _draggingCircle = false;
        _draftPoints.Clear();
        if (_btnFinishDraw != null) _btnFinishDraw.Visible = false;
        if (_eventPickBanner != null)
            _eventPickBanner.Visible = tool == MapTool.PickZoneForEvent || tool == MapTool.PickUnitForEvent;

        HighlightToolBtn(_btnToolCircle, tool == MapTool.DrawCircleZone, S.RouteCyan);
        HighlightToolBtn(_btnToolPoly, tool == MapTool.DrawPolygonZone, S.RouteCyan);
        HighlightToolBtn(_btnToolPatrol, tool == MapTool.DrawPatrolRoute, S.Friendly);
        HighlightToolBtn(_btnToolShipping, tool == MapTool.DrawShippingLane, S.Unknown);

        if (_zoneHintLabel != null)
        {
            _zoneHintLabel.Text = tool switch
            {
                MapTool.DrawCircleZone => "Click-drag on map to draw a Circle Zone.",
                MapTool.DrawPolygonZone => "Click 3+ vertices on map, then right-click or press FINISH.",
                MapTool.DrawPatrolRoute => "Click waypoints on map, then right-click or press FINISH.",
                MapTool.DrawShippingLane => "Click waypoints for Neutral Shipping Lane, then FINISH.",
                _ => "Pick a tool above to draw zones or routes directly on the map.",
            };
        }

        QueueOverlayRedraw();
    }

    private static void HighlightToolBtn(Button btn, bool active, Color accent)
    {
        if (btn == null) return;
        btn.AddThemeStyleboxOverride("normal", S.ButtonBox(active ? accent : S.PanelBorder, active));
    }

    // ------------------------------------------------------------------
    // Visual 80x80 Thumbnail Grid (Reusing Slice 7 SubViewport Cache Pattern)
    // ------------------------------------------------------------------

    private void RebuildUnitCardGrid()
    {
        if (_unitGrid == null) return;
        foreach (Node child in _unitGrid.GetChildren())
            child.QueueFree();
        _unitCardButtons.Clear();
        _unitCardThumbs.Clear();

        var entries = UnitCatalog.Where(u => u.DefaultSide == ActiveFaction).ToList();
        if (entries.Count == 0) entries = UnitCatalog.ToList();

        if (!entries.Any(e => e.ClassId.Equals(SelectedClassId, StringComparison.OrdinalIgnoreCase)))
            SelectedClassId = entries[0].ClassId;

        foreach (var entry in entries)
        {
            var cardBtn = new Button
            {
                Name = $"UnitCard_{entry.ClassId}",
                CustomMinimumSize = new Vector2(106f, 114f),
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                MouseFilter = MouseFilterEnum.Stop,
                ClipText = true,
            };
            cardBtn.AddThemeStyleboxOverride("normal", S.ButtonBox(S.PanelBorder, false));
            cardBtn.AddThemeStyleboxOverride("hover", S.ButtonBox(entry.Accent, true));
            cardBtn.AddThemeStyleboxOverride("pressed", S.ButtonBox(entry.Accent, true));

            var inner = new VBoxContainer
            {
                MouseFilter = MouseFilterEnum.Ignore,
                Alignment = BoxContainer.AlignmentMode.Center,
            };
            inner.SetAnchorsPreset(LayoutPreset.FullRect);
            inner.AddThemeConstantOverride("separation", 2);
            cardBtn.AddChild(inner);

            var thumb = new TextureRect
            {
                CustomMinimumSize = new Vector2(ThumbSize, ThumbSize),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
                MouseFilter = MouseFilterEnum.Ignore,
                Texture = _thumbCache.TryGetValue(entry.ClassId, out var cached)
                    ? cached
                    : BuildFallbackThumbnail(entry),
            };
            inner.AddChild(thumb);

            var nameLbl = S.MakeLabel(entry.DisplayName, 10, S.TextPrimary);
            nameLbl.HorizontalAlignment = HorizontalAlignment.Center;
            nameLbl.MouseFilter = MouseFilterEnum.Ignore;
            inner.AddChild(nameLbl);

            var roleLbl = S.MakeLabel(entry.RoleTag, 9, entry.Accent);
            roleLbl.HorizontalAlignment = HorizontalAlignment.Center;
            roleLbl.MouseFilter = MouseFilterEnum.Ignore;
            inner.AddChild(roleLbl);

            string cid = entry.ClassId;
            cardBtn.Pressed += () => SelectUnitClass(cid);

            _unitGrid.AddChild(cardBtn);
            _unitCardButtons[entry.ClassId] = cardBtn;
            _unitCardThumbs[entry.ClassId] = thumb;
        }

        UpdateUnitCardHighlights();
    }

    private void UpdateUnitCardHighlights()
    {
        foreach (var kv in _unitCardButtons)
        {
            bool sel = kv.Key.Equals(SelectedClassId, StringComparison.OrdinalIgnoreCase);
            Color accent = ActiveFaction == 0 ? S.Friendly : ActiveFaction == 1 ? S.Hostile : S.Unknown;
            kv.Value.AddThemeStyleboxOverride("normal",
                S.ButtonBox(sel ? accent : S.PanelBorder, sel));
        }
    }

    /// <summary>Renders 80×80 offscreen <see cref="SubViewport"/> thumbnails for visible unit cards.</summary>
    public async Task EnsureVisibleThumbnailsAsync()
    {
        if (_renderingThumbs || !IsInsideTree()) return;
        if (DisplayServer.GetName().Equals("headless", StringComparison.OrdinalIgnoreCase))
            return;

        _renderingThumbs = true;
        try
        {
            foreach (var entry in UnitCatalog)
            {
                if (!IsInsideTree()) break;
                if (!_unitCardThumbs.TryGetValue(entry.ClassId, out var rect) || !IsInstanceValid(rect))
                    continue;
                if (_thumbCache.TryGetValue(entry.ClassId, out var cached))
                {
                    rect.Texture = cached;
                    continue;
                }

                Texture2D rendered = await RenderGltfThumbnailAsync(entry);
                _thumbCache[entry.ClassId] = rendered;
                if (IsInstanceValid(rect))
                    rect.Texture = rendered;
            }
        }
        finally
        {
            _renderingThumbs = false;
        }
    }

    private async Task<Texture2D> RenderGltfThumbnailAsync(UnitCatalogEntry entry)
    {
        if (string.IsNullOrWhiteSpace(entry.ModelPath) || !ResourceLoader.Exists(entry.ModelPath))
            return BuildFallbackThumbnail(entry);

        PackedScene packed = ResourceLoader.Load<PackedScene>(entry.ModelPath);
        if (packed == null) return BuildFallbackThumbnail(entry);

        Node3D instance = packed.Instantiate<Node3D>();
        if (instance == null) return BuildFallbackThumbnail(entry);

        var vp = new SubViewport
        {
            Size = new Vector2I(ThumbSize * 2, ThumbSize * 2),
            TransparentBg = false,
            OwnWorld3D = true,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Once,
            Msaa3D = Viewport.Msaa.Msaa4X,
        };
        var worldRoot = new Node3D();
        vp.AddChild(worldRoot);

        var env = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color,
            BackgroundColor = new Color(0.055f, 0.095f, 0.145f),
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            AmbientLightColor = new Color(0.76f, 0.85f, 0.96f),
            AmbientLightEnergy = 1.15f,
        };
        worldRoot.AddChild(new WorldEnvironment { Environment = env });

        var sun = new DirectionalLight3D
        {
            LightEnergy = 1.35f,
            RotationDegrees = new Vector3(-38f, 35f, 0f),
        };
        worldRoot.AddChild(sun);
        worldRoot.AddChild(instance);

        Aabb bounds = ComputeHierarchyAabb(instance);
        Vector3 center = bounds.GetCenter();
        float radius = Mathf.Max(2f, bounds.Size.Length() * 0.5f);
        float dist = radius * 2.15f;

        var cam = new Camera3D
        {
            Fov = 36f,
            Near = Mathf.Max(0.1f, dist * 0.02f),
            Far = Mathf.Max(500f, dist * 12f),
        };
        worldRoot.AddChild(cam);
        cam.LookAtFromPosition(center + new Vector3(dist * 0.72f, dist * 0.42f, dist * 0.72f), center, Vector3.Up);

        AddChild(vp);
        try
        {
            vp.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

            Image img = vp.GetTexture()?.GetImage();
            if (img == null || img.IsEmpty())
                return BuildFallbackThumbnail(entry);
            img.Resize(ThumbSize, ThumbSize, Image.Interpolation.Bilinear);
            return ImageTexture.CreateFromImage(img);
        }
        finally
        {
            if (IsInstanceValid(vp)) vp.QueueFree();
        }
    }

    private static Aabb ComputeHierarchyAabb(Node3D root)
    {
        bool any = false;
        Aabb total = new(Vector3.Zero, Vector3.One);
        var stack = new Stack<Node>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            var n = stack.Pop();
            if (n is VisualInstance3D vi)
            {
                Aabb local = vi.GetAabb();
                if (local.Size.LengthSquared() > 1e-6f)
                {
                    if (!any) { total = local; any = true; }
                    else total = total.Merge(local);
                }
            }
            foreach (Node c in n.GetChildren())
                stack.Push(c);
        }
        return total;
    }

    private static Texture2D BuildFallbackThumbnail(UnitCatalogEntry entry)
    {
        var img = Image.CreateEmpty(ThumbSize, ThumbSize, false, Image.Format.Rgba8);
        Color bg = new(0.06f, 0.10f, 0.15f, 1f);
        Color accent = entry.Accent;
        img.Fill(bg);

        // Simple crisp naval silhouette diamond/chevron
        int cx = ThumbSize / 2;
        int cy = ThumbSize / 2;
        for (int y = 0; y < ThumbSize; y++)
        {
            for (int x = 0; x < ThumbSize; x++)
            {
                if (x == 0 || y == 0 || x == ThumbSize - 1 || y == ThumbSize - 1)
                {
                    img.SetPixel(x, y, accent with { A = 0.65f });
                    continue;
                }
                int dx = Math.Abs(x - cx);
                int dy = Math.Abs(y - cy);
                if (dx * 1.1f + dy * 1.6f < 22f)
                    img.SetPixel(x, y, accent with { A = 0.85f });
            }
        }
        return ImageTexture.CreateFromImage(img);
    }

    // ------------------------------------------------------------------
    // Authoring API (Units, Zones, Routes, Events, Campaign)
    // ------------------------------------------------------------------

    public UnitSpawnSpec PlaceUnitAt(Vector3 worldPos, float headingDeg = 0f)
    {
        WorkingDefinition ??= CreateDefaultDefinition();
        var cat = UnitCatalog.FirstOrDefault(u => u.ClassId.Equals(SelectedClassId, StringComparison.OrdinalIgnoreCase))
            ?? UnitCatalog[0];

        int count = WorkingDefinition.Units.Count(u => u.ClassId.Equals(cat.ClassId, StringComparison.OrdinalIgnoreCase)) + 1;
        string prefix = ActiveFaction == 0 ? "USN" : ActiveFaction == 1 ? "PLAN" : "MV";
        var spec = new UnitSpawnSpec
        {
            Callsign = $"{prefix}-{cat.ClassId.ToUpperInvariant()}-{count}",
            ClassId = cat.ClassId,
            Side = ActiveFaction,
            Position = new Vec3Spec(worldPos.X, cat.DefaultAltitudeM, worldPos.Z),
            HeadingDeg = headingDeg,
            SpeedKn = cat.DefaultSpeedKnots,
        };
        WorkingDefinition.Units.Add(spec);
        _selectedUnitIndex = WorkingDefinition.Units.Count - 1;
        RebuildPlacedUnitsList();
        QueueOverlayRedraw();
        DefinitionMutated?.Invoke();
        SetStatus($"Placed {spec.Callsign} at ({worldPos.X:0}, {worldPos.Z:0}).");
        return spec;
    }

    private void RotateSelectedUnit(float deltaDeg)
    {
        if (WorkingDefinition == null || _selectedUnitIndex < 0 || _selectedUnitIndex >= WorkingDefinition.Units.Count)
            return;
        var u = WorkingDefinition.Units[_selectedUnitIndex];
        u.HeadingDeg = (u.HeadingDeg + deltaDeg + 360f) % 360f;
        QueueOverlayRedraw();
        SetStatus($"Rotated {u.Callsign} to {u.HeadingDeg:0}°.");
    }

    private void DeleteSelectedUnit()
    {
        if (WorkingDefinition == null || _selectedUnitIndex < 0 || _selectedUnitIndex >= WorkingDefinition.Units.Count)
            return;
        string cs = WorkingDefinition.Units[_selectedUnitIndex].Callsign;
        WorkingDefinition.Units.RemoveAt(_selectedUnitIndex);
        _selectedUnitIndex = Math.Min(_selectedUnitIndex, WorkingDefinition.Units.Count - 1);
        RebuildPlacedUnitsList();
        QueueOverlayRedraw();
        DefinitionMutated?.Invoke();
        SetStatus($"Removed {cs}.");
    }

    public TriggerZone AddCircleZone(string name, Vector3 center, float radiusM, string colorTag = "")
    {
        WorkingDefinition ??= CreateDefaultDefinition();
        int idx = WorkingDefinition.TriggerZones.Count + 1;
        string cleanName = string.IsNullOrWhiteSpace(name) ? $"Zone {idx}" : name.Trim();
        var zone = new TriggerZone
        {
            Id = Slugify(cleanName, $"zone_{idx}"),
            Label = cleanName,
            Shape = TriggerZoneShape.Circle,
            Center = new Vec3Spec(center.X, 0f, center.Z),
            RadiusM = Mathf.Max(150f, radiusM),
            ColorTag = string.IsNullOrWhiteSpace(colorTag) ? "Cyan" : colorTag,
        };
        WorkingDefinition.TriggerZones.Add(zone);
        RebuildZonesRoutesLists();
        QueueOverlayRedraw();
        DefinitionMutated?.Invoke();
        SetStatus($"Added Circle Zone '{zone.Label}' (r={zone.RadiusM:0} m).");
        return zone;
    }

    public TriggerZone AddPolygonZone(string name, IEnumerable<Vector3> vertices, string colorTag = "")
    {
        WorkingDefinition ??= CreateDefaultDefinition();
        int idx = WorkingDefinition.TriggerZones.Count + 1;
        string cleanName = string.IsNullOrWhiteSpace(name) ? $"Poly Zone {idx}" : name.Trim();
        var zone = new TriggerZone
        {
            Id = Slugify(cleanName, $"poly_{idx}"),
            Label = cleanName,
            Shape = TriggerZoneShape.Polygon,
            ColorTag = string.IsNullOrWhiteSpace(colorTag) ? "Amber" : colorTag,
        };
        if (vertices != null)
        {
            foreach (var v in vertices)
                zone.AddVertex(new Vector3(v.X, 0f, v.Z));
        }
        WorkingDefinition.TriggerZones.Add(zone);
        RebuildZonesRoutesLists();
        QueueOverlayRedraw();
        DefinitionMutated?.Invoke();
        SetStatus($"Added Polygon Zone '{zone.Label}' ({zone.Vertices.Count} pts).");
        return zone;
    }

    public PatrolRoute AddPatrolRoute(
        string name,
        IEnumerable<Vector3> waypoints,
        bool isShippingLane = false,
        string assignedCallsign = "")
    {
        WorkingDefinition ??= CreateDefaultDefinition();
        int idx = WorkingDefinition.PatrolRoutes.Count + 1;
        string cleanName = string.IsNullOrWhiteSpace(name)
            ? (isShippingLane ? $"Shipping Lane {idx}" : $"Patrol Route {idx}")
            : name.Trim();

        var route = new PatrolRoute
        {
            Id = Slugify(cleanName, $"route_{idx}"),
            Label = cleanName,
            Loop = true,
            SpeedKn = isShippingLane ? 12f : 18f,
            IsShippingLane = isShippingLane,
            ColorTag = isShippingLane ? "Amber" : "Cyan",
        };
        if (waypoints != null)
        {
            foreach (var wp in waypoints)
                route.AddWaypoint(new Vector3(wp.X, 0f, wp.Z));
        }
        if (!string.IsNullOrWhiteSpace(assignedCallsign))
            route.AssignedUnitCallsigns.Add(assignedCallsign.Trim());

        WorkingDefinition.PatrolRoutes.Add(route);
        RebuildZonesRoutesLists();
        QueueOverlayRedraw();
        DefinitionMutated?.Invoke();
        SetStatus($"Added {(isShippingLane ? "Shipping Lane" : "Patrol Route")} '{route.Label}' ({route.Waypoints.Count} WPs).");
        return route;
    }

    public MissionEvent AddEvent(MissionEvent ev)
    {
        WorkingDefinition ??= CreateDefaultDefinition();
        if (ev == null) return null;
        if (string.IsNullOrWhiteSpace(ev.Id))
            ev.Id = $"evt_{WorkingDefinition.MissionEvents.Count + 1}";
        WorkingDefinition.MissionEvents.Add(ev);
        RebuildEventsList();
        DefinitionMutated?.Invoke();
        SetStatus($"Added Event '{ev.Name}'.");
        return ev;
    }

    /// <summary>Creates one of the 4 one-click starter templates.</summary>
    public MissionEvent AddTemplateEvent(string templateKey)
    {
        WorkingDefinition ??= CreateDefaultDefinition();
        int idx = WorkingDefinition.MissionEvents.Count + 1;
        string firstZoneId = WorkingDefinition.TriggerZones.FirstOrDefault()?.Id ?? "strait_zone";
        Vector3 zonePos = WorkingDefinition.TriggerZones.FirstOrDefault()?.EffectiveCenter ?? new Vector3(1200f, 0f, -1200f);

        MissionEvent ev = (templateKey ?? "").ToLowerInvariant() switch
        {
            "ambush_zone" => new MissionEvent
            {
                Id = $"evt_ambush_{idx}",
                Name = "Ambush on Zone Entry",
                FireOnce = true,
                Trigger = MissionTriggerSpec.UnitEntersZone(firstZoneId, side: 0),
                Actions = new List<MissionActionSpec>
                {
                    MissionActionSpec.SendFlashTraffic(
                        "SATINT",
                        "2x HOUBEI DETECTED EXITING NORTH HARBOUR",
                        FlashSeverity.Flash),
                    MissionActionSpec.SpawnWave(new[]
                    {
                        new UnitSpawnSpec
                        {
                            Callsign = $"AMBUSH-HOUBEI-{idx}A",
                            ClassId = "houbei",
                            Side = 1,
                            Position = new Vec3Spec(zonePos.X + 900f, 0f, zonePos.Z - 900f),
                            HeadingDeg = 210f,
                            SpeedKn = 28f,
                        },
                        new UnitSpawnSpec
                        {
                            Callsign = $"AMBUSH-HOUBEI-{idx}B",
                            ClassId = "houbei",
                            Side = 1,
                            Position = new Vec3Spec(zonePos.X + 1150f, 0f, zonePos.Z - 750f),
                            HeadingDeg = 210f,
                            SpeedKn = 28f,
                        },
                    }),
                },
            },
            "timed_air_raid" => new MissionEvent
            {
                Id = $"evt_raid_{idx}",
                Name = "Timed Air Raid",
                FireOnce = true,
                Trigger = MissionTriggerSpec.TimeElapsed(180f),
                Actions = new List<MissionActionSpec>
                {
                    MissionActionSpec.SendFlashTraffic(
                        "AIR WARNING",
                        "H-6K BOMBER FLIGHT INBOUND BEARING 045",
                        FlashSeverity.Flash),
                    MissionActionSpec.SpawnWave(new[]
                    {
                        new UnitSpawnSpec
                        {
                            Callsign = $"RAID-H6-{idx}",
                            ClassId = "h6",
                            Side = 1,
                            Position = new Vec3Spec(4200f, 4500f, -4200f),
                            HeadingDeg = 225f,
                            SpeedKn = 420f,
                        },
                    }),
                },
            },
            "storm_shift" => new MissionEvent
            {
                Id = $"evt_storm_{idx}",
                Name = "Mid-Battle Storm Shift",
                FireOnce = true,
                Trigger = MissionTriggerSpec.TimeElapsed(240f),
                Actions = new List<MissionActionSpec>
                {
                    MissionActionSpec.ShiftWeather("storm", windSpeedMs: 26f),
                    MissionActionSpec.SendFlashTraffic(
                        "METOC",
                        "SQUALL LINE ARRIVING — SEA STATE RISING, EO VISIBILITY DEGRADED",
                        FlashSeverity.Warning),
                },
            },
            _ => new MissionEvent
            {
                Id = $"evt_intel_{idx}",
                Name = "CIC Flash Intel",
                FireOnce = true,
                Trigger = MissionTriggerSpec.TimeElapsed(30f),
                Actions = new List<MissionActionSpec>
                {
                    MissionActionSpec.SendFlashTraffic(
                        "CIC INTEL",
                        "NEUTRAL MERCHANT TRANSITING STRAIT — MAINTAIN STRICT PID",
                        FlashSeverity.Info),
                },
            },
        };

        return AddEvent(ev);
    }

    public CampaignNode AddCampaignNode(
        string nodeId,
        string scenarioPath,
        float interSortieHours = 12f,
        string nextWin = null,
        string nextLoss = null)
    {
        WorkingCampaign ??= CreateDefaultCampaign();
        var node = new CampaignNode
        {
            NodeId = string.IsNullOrWhiteSpace(nodeId) ? $"sortie_{WorkingCampaign.Nodes.Count + 1}" : nodeId.Trim(),
            ScenarioPath = scenarioPath ?? "res://scenarios/01_dark_ocean_pid.json",
            InterSortieHours = Math.Max(0f, interSortieHours),
            NextOnVictoryNodeId = nextWin,
            NextOnPartialNodeId = nextWin,
            NextOnDefeatNodeId = nextLoss,
        };
        WorkingCampaign.Nodes.Add(node);
        if (string.IsNullOrWhiteSpace(WorkingCampaign.StartNodeId))
            WorkingCampaign.StartNodeId = node.NodeId;
        RebuildCampaignList();
        SetStatus($"Added campaign node '{node.NodeId}'.");
        return node;
    }

    public string SaveMission(string pathOverride = null)
    {
        WorkingDefinition ??= CreateDefaultDefinition();
        WorkingDefinition.Meta ??= new ScenarioMeta();
        WorkingDefinition.SchemaVersion = ScenarioDefinition.CurrentSchemaVersion;
        if (_missionTitleEdit != null && !string.IsNullOrWhiteSpace(_missionTitleEdit.Text))
            WorkingDefinition.Meta.Title = _missionTitleEdit.Text.Trim();
        if (string.IsNullOrWhiteSpace(WorkingDefinition.Meta.Id))
            WorkingDefinition.Meta.Id = Slugify(WorkingDefinition.Meta.Title, "custom_mission");

        string path = !string.IsNullOrWhiteSpace(pathOverride)
            ? pathOverride
            : (!string.IsNullOrWhiteSpace(SourcePath) && SourcePath.StartsWith("user://", StringComparison.OrdinalIgnoreCase)
                ? SourcePath
                : $"user://scenarios/{Slugify(WorkingDefinition.Meta.Id, "custom_mission")}.json");

        WorkingDefinition.SaveToFile(path);
        SourcePath = path;
        MissionSaved?.Invoke(WorkingDefinition, path);
        SetStatus($"Saved v2 mission -> {path}");
        return path;
    }

    public string SaveCampaign(string pathOverride = null)
    {
        WorkingCampaign ??= CreateDefaultCampaign();
        if (_campaignTitleEdit != null && !string.IsNullOrWhiteSpace(_campaignTitleEdit.Text))
            WorkingCampaign.Title = _campaignTitleEdit.Text.Trim();
        if (string.IsNullOrWhiteSpace(WorkingCampaign.Id))
            WorkingCampaign.Id = Slugify(WorkingCampaign.Title, "custom_campaign");

        string path = !string.IsNullOrWhiteSpace(pathOverride)
            ? pathOverride
            : $"user://campaigns/{Slugify(WorkingCampaign.Id, "custom_campaign")}.json";

        WorkingCampaign.SaveToFile(path);
        SetStatus($"Saved campaign -> {path}");
        return path;
    }

    // ------------------------------------------------------------------
    // Sidebar List Builders
    // ------------------------------------------------------------------

    private void RebuildAllLists()
    {
        RebuildPlacedUnitsList();
        RebuildZonesRoutesLists();
        RebuildEventsList();
        RebuildCampaignList();
    }

    private void RebuildPlacedUnitsList()
    {
        if (_placedUnitsList == null || WorkingDefinition == null) return;
        foreach (Node c in _placedUnitsList.GetChildren()) c.QueueFree();

        if (WorkingDefinition.Units.Count == 0)
        {
            _placedUnitsList.AddChild(S.MakeLabel("No units placed yet.", 10, S.TextMuted));
            return;
        }

        for (int i = 0; i < WorkingDefinition.Units.Count; i++)
        {
            int idx = i;
            var u = WorkingDefinition.Units[i];
            Color col = u.Side == 0 ? S.Friendly : u.Side == 1 ? S.Hostile : S.Unknown;

            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 4);
            _placedUnitsList.AddChild(row);

            var selBtn = S.MakeButton($"{u.Callsign} ({u.ClassId.ToUpperInvariant()})", col);
            selBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            selBtn.CustomMinimumSize = new Vector2(0f, 22f);
            selBtn.AddThemeFontSizeOverride("font_size", 10);
            selBtn.Pressed += () =>
            {
                _selectedUnitIndex = idx;
                QueueOverlayRedraw();
            };
            row.AddChild(selBtn);

            var delBtn = S.MakeButton("×", S.Hostile);
            delBtn.CustomMinimumSize = new Vector2(24f, 22f);
            delBtn.Pressed += () =>
            {
                if (idx >= 0 && idx < WorkingDefinition.Units.Count)
                {
                    WorkingDefinition.Units.RemoveAt(idx);
                    RebuildPlacedUnitsList();
                    QueueOverlayRedraw();
                    DefinitionMutated?.Invoke();
                }
            };
            row.AddChild(delBtn);
        }
    }

    private void RebuildZonesRoutesLists()
    {
        if (_zonesList == null || _routesList == null || WorkingDefinition == null) return;
        foreach (Node c in _zonesList.GetChildren()) c.QueueFree();
        foreach (Node c in _routesList.GetChildren()) c.QueueFree();

        if (WorkingDefinition.TriggerZones.Count == 0)
            _zonesList.AddChild(S.MakeLabel("No trigger zones yet.", 10, S.TextMuted));

        for (int i = 0; i < WorkingDefinition.TriggerZones.Count; i++)
        {
            int idx = i;
            var z = WorkingDefinition.TriggerZones[i];
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 4);
            _zonesList.AddChild(row);

            var badge = S.MakeLabel(z.Shape == TriggerZoneShape.Circle ? "CIR" : "PLY", 9, S.RouteCyan);
            badge.CustomMinimumSize = new Vector2(28f, 0f);
            row.AddChild(badge);

            var edit = new LineEdit
            {
                Text = z.Label,
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                CustomMinimumSize = new Vector2(0f, 22f),
            };
            edit.AddThemeFontSizeOverride("font_size", 10);
            edit.TextChanged += t => { z.Label = t; QueueOverlayRedraw(); };
            row.AddChild(edit);

            var del = S.MakeButton("×", S.Hostile);
            del.CustomMinimumSize = new Vector2(24f, 22f);
            del.Pressed += () =>
            {
                WorkingDefinition.TriggerZones.RemoveAt(idx);
                RebuildZonesRoutesLists();
                QueueOverlayRedraw();
                DefinitionMutated?.Invoke();
            };
            row.AddChild(del);
        }

        if (WorkingDefinition.PatrolRoutes.Count == 0)
            _routesList.AddChild(S.MakeLabel("No patrol routes or shipping lanes yet.", 10, S.TextMuted));

        for (int i = 0; i < WorkingDefinition.PatrolRoutes.Count; i++)
        {
            int idx = i;
            var r = WorkingDefinition.PatrolRoutes[i];
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 4);
            _routesList.AddChild(row);

            var badge = S.MakeLabel(r.IsShippingLane ? "LANE" : "PTRL", 9, r.IsShippingLane ? S.Unknown : S.Friendly);
            badge.CustomMinimumSize = new Vector2(34f, 0f);
            row.AddChild(badge);

            var edit = new LineEdit
            {
                Text = r.Label,
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                CustomMinimumSize = new Vector2(0f, 22f),
            };
            edit.AddThemeFontSizeOverride("font_size", 10);
            edit.TextChanged += t => { r.Label = t; QueueOverlayRedraw(); };
            row.AddChild(edit);

            var del = S.MakeButton("×", S.Hostile);
            del.CustomMinimumSize = new Vector2(24f, 22f);
            del.Pressed += () =>
            {
                WorkingDefinition.PatrolRoutes.RemoveAt(idx);
                RebuildZonesRoutesLists();
                QueueOverlayRedraw();
                DefinitionMutated?.Invoke();
            };
            row.AddChild(del);
        }
    }

    private void RebuildEventsList()
    {
        if (_eventsList == null || WorkingDefinition == null) return;
        foreach (Node c in _eventsList.GetChildren()) c.QueueFree();

        if (WorkingDefinition.MissionEvents.Count == 0)
        {
            _eventsList.AddChild(S.MakeLabel("Click a starter template above to add a WHEN -> IF -> DO card.", 10, S.TextMuted));
            return;
        }

        for (int i = 0; i < WorkingDefinition.MissionEvents.Count; i++)
        {
            int idx = i;
            var ev = WorkingDefinition.MissionEvents[i];
            var card = new PanelContainer();
            card.AddThemeStyleboxOverride("panel", S.PanelBox(S.PanelBorder, null, 4, 6));
            _eventsList.AddChild(card);

            var cv = new VBoxContainer();
            cv.AddThemeConstantOverride("separation", 4);
            card.AddChild(cv);

            // Header row: name + delete
            var hdr = new HBoxContainer();
            hdr.AddThemeConstantOverride("separation", 4);
            cv.AddChild(hdr);

            var nameEdit = new LineEdit
            {
                Text = ev.Name,
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                CustomMinimumSize = new Vector2(0f, 22f),
            };
            nameEdit.AddThemeFontSizeOverride("font_size", 11);
            nameEdit.TextChanged += t => ev.Name = t;
            hdr.AddChild(nameEdit);

            var del = S.MakeButton("×", S.Hostile);
            del.CustomMinimumSize = new Vector2(24f, 22f);
            del.Pressed += () =>
            {
                WorkingDefinition.MissionEvents.RemoveAt(idx);
                RebuildEventsList();
                DefinitionMutated?.Invoke();
            };
            hdr.AddChild(del);

            // WHEN row + map-pick pill
            var whenRow = new HBoxContainer();
            whenRow.AddThemeConstantOverride("separation", 4);
            cv.AddChild(whenRow);

            whenRow.AddChild(S.MakeLabel("WHEN", 9, S.RouteCyan));
            var whenLbl = S.MakeLabel(DescribeTrigger(ev.Trigger), 10, S.TextPrimary);
            whenLbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            whenLbl.ClipText = true;
            whenRow.AddChild(whenLbl);

            if (ev.Trigger?.Kind is MissionTriggerKind.UnitEntersZone or MissionTriggerKind.UnitLeavesZone)
            {
                string evId = ev.Id;
                var pickZoneBtn = S.MakeButton("PICK ZONE", S.RouteCyan);
                pickZoneBtn.CustomMinimumSize = new Vector2(68f, 20f);
                pickZoneBtn.AddThemeFontSizeOverride("font_size", 9);
                pickZoneBtn.Pressed += () => StartMapPickForEvent(evId, pickZone: true);
                whenRow.AddChild(pickZoneBtn);
            }
            else if (ev.Trigger?.Kind is MissionTriggerKind.UnitDamagedOrSunk or MissionTriggerKind.UnitDetectedBySide)
            {
                string evId = ev.Id;
                var pickUnitBtn = S.MakeButton("PICK UNIT", S.Friendly);
                pickUnitBtn.CustomMinimumSize = new Vector2(68f, 20f);
                pickUnitBtn.AddThemeFontSizeOverride("font_size", 9);
                pickUnitBtn.Pressed += () => StartMapPickForEvent(evId, pickZone: false);
                whenRow.AddChild(pickUnitBtn);
            }

            // IF row
            string ifSummary = ev.Conditions == null || ev.Conditions.Count == 0
                ? "Always"
                : string.Join(" AND ", ev.Conditions.Select(c => $"{c.Kind}({c.FlagName}{c.TargetCallsign})"));
            var ifRow = new HBoxContainer();
            ifRow.AddThemeConstantOverride("separation", 6);
            cv.AddChild(ifRow);
            ifRow.AddChild(S.MakeLabel("IF", 9, S.Unknown));
            ifRow.AddChild(S.MakeLabel(ifSummary, 10, S.TextMuted));

            // DO row
            string doSummary = ev.Actions == null || ev.Actions.Count == 0
                ? "(none)"
                : string.Join(" + ", ev.Actions.Select(DescribeAction));
            var doRow = new HBoxContainer();
            doRow.AddThemeConstantOverride("separation", 6);
            cv.AddChild(doRow);
            doRow.AddChild(S.MakeLabel("DO", 9, S.Friendly));
            var doLbl = S.MakeLabel(doSummary, 10, S.TextPrimary);
            doLbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            doLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            doRow.AddChild(doLbl);
        }
    }

    private void RebuildCampaignList()
    {
        if (_campaignNodeList == null || WorkingCampaign == null) return;
        foreach (Node c in _campaignNodeList.GetChildren()) c.QueueFree();

        for (int i = 0; i < WorkingCampaign.Nodes.Count; i++)
        {
            int idx = i;
            var node = WorkingCampaign.Nodes[i];
            var card = new PanelContainer();
            card.AddThemeStyleboxOverride("panel", S.PanelBox(S.PanelBorder, null, 4, 6));
            _campaignNodeList.AddChild(card);

            var cv = new VBoxContainer();
            cv.AddThemeConstantOverride("separation", 4);
            card.AddChild(cv);

            var row1 = new HBoxContainer();
            row1.AddThemeConstantOverride("separation", 6);
            cv.AddChild(row1);

            var idLbl = S.MakeLabel($"#{i + 1} {node.NodeId}", 11, S.Friendly);
            idLbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            row1.AddChild(idLbl);

            row1.AddChild(S.MakeLabel("REST (h)", 9, S.TextMuted));
            var hrs = new SpinBox
            {
                MinValue = 0,
                MaxValue = 168,
                Step = 1,
                Value = node.InterSortieHours,
                CustomMinimumSize = new Vector2(64f, 22f),
            };
            hrs.ValueChanged += v => node.InterSortieHours = (float)v;
            row1.AddChild(hrs);

            var scenLbl = S.MakeLabel(node.ScenarioPath, 9, S.TextMuted);
            scenLbl.ClipText = true;
            cv.AddChild(scenLbl);

            var branchRow = new HBoxContainer();
            branchRow.AddThemeConstantOverride("separation", 6);
            cv.AddChild(branchRow);

            var winBtn = S.MakeButton($"WIN -> {node.NextOnVictoryNodeId ?? "END"}", S.Friendly);
            winBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            winBtn.CustomMinimumSize = new Vector2(0f, 20f);
            winBtn.AddThemeFontSizeOverride("font_size", 9);
            winBtn.Pressed += () =>
            {
                node.NextOnVictoryNodeId = CycleNextNodeId(node.NextOnVictoryNodeId, idx);
                node.NextOnPartialNodeId = node.NextOnVictoryNodeId;
                RebuildCampaignList();
            };
            branchRow.AddChild(winBtn);

            var lossBtn = S.MakeButton($"LOSS -> {node.NextOnDefeatNodeId ?? "END"}", S.Hostile);
            lossBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            lossBtn.CustomMinimumSize = new Vector2(0f, 20f);
            lossBtn.AddThemeFontSizeOverride("font_size", 9);
            lossBtn.Pressed += () =>
            {
                node.NextOnDefeatNodeId = CycleNextNodeId(node.NextOnDefeatNodeId, idx);
                RebuildCampaignList();
            };
            branchRow.AddChild(lossBtn);
        }
    }

    private string CycleNextNodeId(string current, int selfIdx)
    {
        var ids = new List<string> { null };
        for (int i = 0; i < WorkingCampaign.Nodes.Count; i++)
            if (i != selfIdx) ids.Add(WorkingCampaign.Nodes[i].NodeId);
        int curIdx = ids.FindIndex(id => string.Equals(id, current, StringComparison.OrdinalIgnoreCase));
        return ids[(curIdx + 1) % ids.Count];
    }

    // ------------------------------------------------------------------
    // Direct Map Interaction (Placement, Drawing, Map-Pick)
    // ------------------------------------------------------------------

    private void StartMapPickForEvent(string eventId, bool pickZone)
    {
        _pickTargetEventId = eventId;
        SetMapTool(pickZone ? MapTool.PickZoneForEvent : MapTool.PickUnitForEvent);
        if (_eventPickBanner != null)
        {
            _eventPickBanner.Text = pickZone
                ? "MAP PICK: Click any Trigger Zone on the ocean to bind to this event."
                : "MAP PICK: Click any Unit on the ocean to bind to this event.";
            _eventPickBanner.Visible = true;
        }
    }

    private void HandleMapMouseButton(InputEventMouseButton mb)
    {
        if (mb.ButtonIndex == MouseButton.Right && mb.Pressed)
        {
            if (_draftPoints.Count >= 2)
                FinishDraftShape();
            else
                CancelDraftTool();
            GetViewport().SetInputAsHandled();
            return;
        }

        if (mb.ButtonIndex != MouseButton.Left) return;
        if (!TryRaycastOcean(mb.Position, out Vector3 worldPos)) return;

        switch (ActiveTool)
        {
            case MapTool.PlaceUnit when mb.Pressed:
                PlaceUnitAt(worldPos, PlacementHeadingDeg);
                GetViewport().SetInputAsHandled();
                break;

            case MapTool.DrawCircleZone:
                if (mb.Pressed)
                {
                    _draggingCircle = true;
                    _circleStartWorld = worldPos;
                    _circleCurrentWorld = worldPos;
                    GetViewport().SetInputAsHandled();
                }
                else if (_draggingCircle)
                {
                    _draggingCircle = false;
                    float dist = _circleStartWorld.DistanceTo(worldPos);
                    AddCircleZone("", _circleStartWorld, dist < 120f ? 1200f : dist);
                    GetViewport().SetInputAsHandled();
                }
                break;

            case MapTool.DrawPolygonZone when mb.Pressed:
            case MapTool.DrawPatrolRoute when mb.Pressed:
            case MapTool.DrawShippingLane when mb.Pressed:
                _draftPoints.Add(worldPos);
                if (_btnFinishDraw != null) _btnFinishDraw.Visible = _draftPoints.Count >= 2;
                QueueOverlayRedraw();
                GetViewport().SetInputAsHandled();
                break;

            case MapTool.PickZoneForEvent when mb.Pressed:
                TryPickZoneAt(worldPos);
                GetViewport().SetInputAsHandled();
                break;

            case MapTool.PickUnitForEvent when mb.Pressed:
                TryPickUnitAt(worldPos);
                GetViewport().SetInputAsHandled();
                break;
        }
    }

    private void TryPickZoneAt(Vector3 worldPos)
    {
        var ev = WorkingDefinition?.MissionEvents.FirstOrDefault(e => e.Id == _pickTargetEventId);
        if (ev?.Trigger == null) { SetMapTool(MapTool.None); return; }

        TriggerZone best = null;
        float bestDist = float.MaxValue;
        foreach (var z in WorkingDefinition.TriggerZones)
        {
            float d = z.Contains(worldPos) ? 0f : z.EffectiveCenter.DistanceTo(worldPos);
            if (d < bestDist) { bestDist = d; best = z; }
        }
        if (best != null)
        {
            ev.Trigger.ZoneId = best.Id;
            RebuildEventsList();
            SetStatus($"Bound event '{ev.Name}' to zone '{best.Label}'.");
        }
        SetMapTool(MapTool.None);
    }

    private void TryPickUnitAt(Vector3 worldPos)
    {
        var ev = WorkingDefinition?.MissionEvents.FirstOrDefault(e => e.Id == _pickTargetEventId);
        if (ev?.Trigger == null) { SetMapTool(MapTool.None); return; }

        UnitSpawnSpec best = null;
        float bestDist = float.MaxValue;
        foreach (var u in WorkingDefinition.Units)
        {
            float d = new Vector3(u.Position.X, 0f, u.Position.Z).DistanceTo(worldPos);
            if (d < bestDist) { bestDist = d; best = u; }
        }
        if (best != null)
        {
            ev.Trigger.TargetCallsign = best.Callsign;
            RebuildEventsList();
            SetStatus($"Bound event '{ev.Name}' to unit '{best.Callsign}'.");
        }
        SetMapTool(MapTool.None);
    }

    private void FinishDraftShape()
    {
        if (ActiveTool == MapTool.DrawPolygonZone && _draftPoints.Count >= 3)
            AddPolygonZone("", _draftPoints);
        else if (ActiveTool == MapTool.DrawPatrolRoute && _draftPoints.Count >= 2)
            AddPatrolRoute("", _draftPoints, isShippingLane: false);
        else if (ActiveTool == MapTool.DrawShippingLane && _draftPoints.Count >= 2)
            AddPatrolRoute("", _draftPoints, isShippingLane: true);

        _draftPoints.Clear();
        if (_btnFinishDraw != null) _btnFinishDraw.Visible = false;
        QueueOverlayRedraw();
    }

    private void CancelDraftTool()
    {
        _draggingCircle = false;
        _draftPoints.Clear();
        if (_btnFinishDraw != null) _btnFinishDraw.Visible = false;
        if (ActiveTool == MapTool.PickZoneForEvent || ActiveTool == MapTool.PickUnitForEvent)
            SetMapTool(MapTool.None);
        QueueOverlayRedraw();
    }

    private bool IsMouseOverSidebar(Vector2 screenPos)
    {
        if (_sidebar == null || !_sidebar.Visible) return false;
        return _sidebar.GetGlobalRect().HasPoint(screenPos);
    }

    private bool TryRaycastOcean(Vector2 screenPos, out Vector3 worldPos)
    {
        worldPos = Vector3.Zero;
        if (Camera == null || !IsInstanceValid(Camera)) return false;
        Vector3 origin = Camera.ProjectRayOrigin(screenPos);
        Vector3 dir = Camera.ProjectRayNormal(screenPos);
        if (Mathf.Abs(dir.Y) < 1e-4f) return false;
        float t = -origin.Y / dir.Y;
        if (t < 0f || t > 250_000f) return false;
        worldPos = origin + dir * t;
        worldPos.Y = 0f;
        return true;
    }

    // ------------------------------------------------------------------
    // Helpers
    // ------------------------------------------------------------------

    private static string DescribeTrigger(MissionTriggerSpec t)
    {
        if (t == null) return "(none)";
        return t.Kind switch
        {
            MissionTriggerKind.TimeElapsed => $"T + {t.ElapsedSec:0}s",
            MissionTriggerKind.UnitEntersZone => $"{SideLabel(t.Side)} enters [{t.ZoneId}]",
            MissionTriggerKind.UnitLeavesZone => $"{SideLabel(t.Side)} leaves [{t.ZoneId}]",
            MissionTriggerKind.UnitDetectedBySide => $"Detected by {SideLabel(t.Side)}",
            MissionTriggerKind.UnitDamagedOrSunk => $"{t.TargetCallsign} HP < {t.Threshold01 * 100f:0}%",
            MissionTriggerKind.SiteOperationalBelow => $"Site {t.SiteId} < {t.Threshold01 * 100f:0}%",
            MissionTriggerKind.RoeViolated => $"ROE Violated ({SideLabel(t.Side)})",
            MissionTriggerKind.FlagChanged => $"Flag '{t.FlagName}' changed",
            MissionTriggerKind.ManualInstructorInject => "White-Cell Manual Inject",
            _ => t.Kind.ToString(),
        };
    }

    private static string DescribeAction(MissionActionSpec a)
    {
        if (a == null) return "";
        return a.Kind switch
        {
            MissionActionKind.SendFlashTraffic => $"FLASH [{a.Severity.ToString().ToUpperInvariant()}]: {a.Headline}",
            MissionActionKind.SpawnWave => $"SPAWN {a.SpawnUnits?.Count ?? 0}x UNIT(S)",
            MissionActionKind.ShiftWeather => $"WEATHER -> {(a.WeatherFile ?? "custom").ToUpperInvariant()}",
            MissionActionKind.SetFlag => $"SET FLAG {a.FlagName}={a.FlagBoolValue}",
            MissionActionKind.SetOpforDoctrine => $"OPFOR -> {a.OpforDoctrine}",
            MissionActionKind.EndMission => $"END ({a.Outcome})",
            _ => a.Kind.ToString(),
        };
    }

    private static string SideLabel(int? side) => side switch
    {
        0 => "BLUE",
        1 => "RED",
        2 => "NEUTRAL",
        _ => "ANY",
    };

    private static string Slugify(string raw, string fallback)
    {
        if (string.IsNullOrWhiteSpace(raw)) return fallback;
        var chars = raw.Trim().ToLowerInvariant()
            .Select(c => char.IsLetterOrDigit(c) ? c : '_')
            .ToArray();
        string s = new string(chars).Trim('_');
        return string.IsNullOrEmpty(s) ? fallback : s;
    }

    private void SetStatus(string msg)
    {
        if (_statusLabel != null) _statusLabel.Text = msg;
    }

    private static ScenarioDefinition CreateDefaultDefinition() => new()
    {
        SchemaVersion = ScenarioDefinition.CurrentSchemaVersion,
        Meta = new ScenarioMeta
        {
            Id = "custom_mission",
            Title = "Strait Ambush Mission",
            Description = "Custom dynamic mission authored in the Mission Editor.",
        },
        Environment = new ScenarioEnvironment { MapSeed = 7 },
        Ruleset = new RulesetConfig { CampaignMode = CampaignMode.CompressedOperational },
        Units = new List<UnitSpawnSpec>(),
        TriggerZones = new List<TriggerZone>(),
        PatrolRoutes = new List<PatrolRoute>(),
        MissionEvents = new List<MissionEvent>(),
    };

    private static CampaignChainDefinition CreateDefaultCampaign() => new()
    {
        Id = "custom_campaign",
        Title = "First Island Chain",
        Description = "Multi-sortie branching naval campaign.",
        DefaultMode = CampaignMode.CompressedOperational,
        StartNodeId = "sortie_1",
        Nodes = new List<CampaignNode>
        {
            new()
            {
                NodeId = "sortie_1",
                ScenarioPath = "res://scenarios/01_dark_ocean_pid.json",
                InterSortieHours = 0f,
                NextOnVictoryNodeId = "sortie_2",
                NextOnPartialNodeId = "sortie_2",
                NextOnDefeatNodeId = null,
            },
            new()
            {
                NodeId = "sortie_2",
                ScenarioPath = "res://scenarios/02_saturation_fight_hurt.json",
                InterSortieHours = 12f,
                NextOnVictoryNodeId = "sortie_3",
                NextOnPartialNodeId = "sortie_3",
                NextOnDefeatNodeId = null,
            },
            new()
            {
                NodeId = "sortie_3",
                ScenarioPath = "res://scenarios/05_joint_maritime_campaign.json",
                InterSortieHours = 24f,
                NextOnVictoryNodeId = null,
                NextOnPartialNodeId = null,
                NextOnDefeatNodeId = null,
            },
        },
    };

    // ------------------------------------------------------------------
    // 3D-Projected Translucent Overlay (Zones, Patrol Routes, Placed Units)
    // ------------------------------------------------------------------

    private partial class MissionMapOverlay : Control
    {
        private readonly MissionEditorPanel _owner;

        public MissionMapOverlay(MissionEditorPanel owner)
        {
            _owner = owner;
        }

        public override void _Draw()
        {
            var cam = _owner.Camera;
            var def = _owner.WorkingDefinition;
            if (cam == null || !IsInstanceValid(cam) || def == null) return;

            var font = ThemeDB.FallbackFont;

            // 1. Trigger Zones (translucent cyan/amber fills + crisp outlines + labels)
            foreach (var z in def.TriggerZones)
            {
                Color col = ParseZoneColor(z.ColorTag, z.Shape == TriggerZoneShape.Circle ? S.RouteCyan : S.Unknown);
                if (z.Shape == TriggerZoneShape.Circle)
                {
                    Vector3 center = z.EffectiveCenter;
                    DrawProjectedCircle(cam, center, z.RadiusM, col, z.Label, font);
                }
                else if (z.Vertices != null && z.Vertices.Count >= 3)
                {
                    var pts = new List<Vector2>();
                    foreach (var v in z.Vertices)
                    {
                        if (TryProject(cam, new Vector3(v.X, 0f, v.Z), out Vector2 sp))
                            pts.Add(sp);
                    }
                    if (pts.Count >= 3)
                    {
                        DrawColoredPolygon(pts.ToArray(), col with { A = 0.16f });
                        pts.Add(pts[0]);
                        DrawPolyline(pts.ToArray(), col with { A = 0.92f }, 2.2f, true);
                        if (TryProject(cam, z.EffectiveCenter, out Vector2 cp))
                            DrawZoneLabel(font, cp, z.Label, col);
                    }
                }
            }

            // Active drag preview for circle zone
            if (_owner._draggingCircle)
            {
                float r = Mathf.Max(150f, _owner._circleStartWorld.DistanceTo(_owner._circleCurrentWorld));
                DrawProjectedCircle(cam, _owner._circleStartWorld, r, S.RouteCyan, $"NEW ZONE ({r:0} m)", font);
            }

            // 2. Patrol Routes & Neutral Shipping Lanes
            foreach (var r in def.PatrolRoutes)
            {
                if (r.Waypoints == null || r.Waypoints.Count < 2) continue;
                Color col = r.IsShippingLane ? S.Unknown : S.Friendly;
                var pts = new List<Vector2>();
                foreach (var wp in r.Waypoints)
                {
                    if (TryProject(cam, new Vector3(wp.X, 0f, wp.Z), out Vector2 sp))
                        pts.Add(sp);
                }
                if (pts.Count >= 2)
                {
                    DrawPolyline(pts.ToArray(), col with { A = 0.9f }, r.IsShippingLane ? 2.5f : 2f, true);
                    for (int i = 0; i < pts.Count; i++)
                    {
                        DrawCircle(pts[i], 4.5f, col);
                        DrawString(font, pts[i] + new Vector2(7f, -5f), $"WP{i + 1}", HorizontalAlignment.Left, -1, 10, col);
                    }
                    DrawZoneLabel(font, pts[0] + new Vector2(0f, -16f), r.Label, col);
                }
            }

            // Active draft polygon/route preview
            if (_owner._draftPoints.Count > 0)
            {
                var pts = new List<Vector2>();
                foreach (var w in _owner._draftPoints)
                    if (TryProject(cam, w, out Vector2 sp)) pts.Add(sp);
                Color col = _owner.ActiveTool == MapTool.DrawShippingLane ? S.Unknown : S.RouteCyan;
                if (pts.Count >= 2)
                    DrawPolyline(pts.ToArray(), col, 2f, true);
                foreach (var p in pts)
                    DrawCircle(p, 4f, col);
            }

            // 3. Placed Unit Markers
            for (int i = 0; i < def.Units.Count; i++)
            {
                var u = def.Units[i];
                Vector3 wp = u.Position.ToVector3();
                if (!TryProject(cam, wp, out Vector2 sp)) continue;

                Color col = u.Side == 0 ? S.Friendly : u.Side == 1 ? S.Hostile : S.Unknown;
                bool sel = i == _owner._selectedUnitIndex;
                DrawCircle(sp, sel ? 8f : 6f, col with { A = 0.28f });
                DrawArc(sp, sel ? 8f : 6f, 0f, Mathf.Tau, 20, col, sel ? 2.4f : 1.6f, true);

                float rad = Mathf.DegToRad(u.HeadingDeg);
                Vector2 dir = new(Mathf.Sin(rad), -Mathf.Cos(rad));
                DrawLine(sp, sp + dir * 16f, col, 1.8f, true);
                DrawString(font, sp + new Vector2(10f, 4f), u.Callsign, HorizontalAlignment.Left, -1, 10, col);
            }
        }

        private void DrawProjectedCircle(Camera3D cam, Vector3 center, float radiusM, Color col, string label, Font font)
        {
            const int segments = 40;
            var pts = new List<Vector2>(segments + 1);
            for (int i = 0; i < segments; i++)
            {
                float a = Mathf.Tau * i / segments;
                Vector3 worldPt = center + new Vector3(Mathf.Cos(a) * radiusM, 0f, Mathf.Sin(a) * radiusM);
                if (TryProject(cam, worldPt, out Vector2 sp))
                    pts.Add(sp);
            }
            if (pts.Count < 3) return;
            DrawColoredPolygon(pts.ToArray(), col with { A = 0.16f });
            pts.Add(pts[0]);
            DrawPolyline(pts.ToArray(), col with { A = 0.92f }, 2.2f, true);
            if (TryProject(cam, center, out Vector2 cp))
                DrawZoneLabel(font, cp, label, col);
        }

        private void DrawZoneLabel(Font font, Vector2 pos, string text, Color col)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            Vector2 sz = font.GetStringSize(text, HorizontalAlignment.Center, -1, 11);
            var bgRect = new Rect2(pos.X - sz.X * 0.5f - 6f, pos.Y - sz.Y * 0.5f - 3f, sz.X + 12f, sz.Y + 6f);
            DrawRect(bgRect, new Color(0.04f, 0.06f, 0.09f, 0.82f), true);
            DrawRect(bgRect, col with { A = 0.7f }, false, 1f);
            DrawString(font, new Vector2(pos.X - sz.X * 0.5f, pos.Y + sz.Y * 0.3f), text, HorizontalAlignment.Left, -1, 11, col);
        }

        private static bool TryProject(Camera3D cam, Vector3 worldPos, out Vector2 screenPos)
        {
            screenPos = Vector2.Zero;
            if (cam.IsPositionBehind(worldPos)) return false;
            screenPos = cam.UnprojectPosition(worldPos);
            return true;
        }

        private static Color ParseZoneColor(string tag, Color fallback)
        {
            if (string.IsNullOrWhiteSpace(tag)) return fallback;
            return tag.Trim().ToLowerInvariant() switch
            {
                "cyan" => S.RouteCyan,
                "amber" or "yellow" => S.Unknown,
                "red" or "hostile" => S.Hostile,
                "green" or "neutral" => S.Neutral,
                "blue" or "friendly" => S.Friendly,
                _ => fallback,
            };
        }
    }
}
