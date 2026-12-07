using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using NavalWargame.World;
using NavalWargame.World.Editor;
using NavalWargame.World.Scenarios;
using NavalWargame.World.Theater;
using NavalWargame.Ui.Tactical;
using S = NavalWargame.Ui.Tactical.TacticalStyle;

namespace NavalWargame.Ui.Scenarios;

/// <summary>
/// Docked Cities: Skylines-style Island Map &amp; Infrastructure Editor panel inside <see cref="ScenarioEditor"/>.
/// Provides a clean 4-tab left palette (INFRASTRUCTURE / BUILDINGS / NATURE / MILITARY) with a single
/// faction filter per tab, 80x80 SubViewport-rendered thumbnail cards, compact bottom icon toggles,
/// live green/red 3D placement &amp; network drag ghosts, 1-click compound stamps, and seamless
/// <c>user://layouts/</c> export into <see cref="ScenarioDefinition.IslandLayoutPath"/>.
/// </summary>
public partial class IslandMapEditorPanel : Control
{
    public const string UserLayoutsDir = "user://layouts";
    public const int ThumbnailSizePx = 80;

    public enum PaletteTab
    {
        Infrastructure = 0,
        Buildings = 1,
        Nature = 2,
        Military = 3,
        Surfaces = 4,
        Terrain = 5,
    }

    public enum FactionFilter
    {
        All = 0,
        Blue = 1,
        Red = 2,
        Neutral = 3,
    }

    public enum ToolKind
    {
        None = 0,
        Asset = 1,
        Network = 2,
        Stamp = 3,
        Bulldoze = 4,
        SurfacePad = 5,
        TerrainBrush = 6,
        StampSelect = 7,
        MoveBuilding = 8,
        Eyedropper = 9,
        Ruler = 10,
        LosPreview = 11,
    }

    public sealed class PaletteItem
    {
        public string Id { get; init; } = "";
        public string Label { get; init; } = "";
        public PaletteTab Tab { get; init; }
        public ToolKind Kind { get; init; }
        public string AssetPath { get; init; } = "";
        public NetworkKind NetworkKind { get; init; }
        public bool NetworkUseHv { get; init; }
        public bool NetworkIsQuay { get; init; }
        public bool NetworkNoEndcap { get; init; }
        public SurfacePadKind SurfaceKind { get; init; }
        public TerrainBrushKind BrushKind { get; init; }
        public string StampId { get; init; } = "";
        public bool IsNeutralOnly { get; init; }
        public Color AccentColor { get; init; } = S.Friendly;
    }

    public Camera3D Camera { get; set; }
    public TerrainWorld Terrain { get; set; }
    public ScenarioDefinition BoundDraft { get; set; }

    public IslandLayoutDefinition Layout { get; private set; } = new();
    public LayoutUndoStack UndoStack { get; } = new();

    public PaletteTab ActiveTab { get; private set; } = PaletteTab.Infrastructure;
    public FactionFilter ActiveFaction { get; private set; } = FactionFilter.All;
    public PaletteItem ActiveTool { get; private set; }
    public float GhostYawDeg { get; private set; }
    public string LastSavedLayoutPath { get; private set; } = "";

    public bool SnapEnabled { get; private set; } = true;
    public bool CurbSnapEnabled { get; private set; } = true;
    public float AngleSnapStepDeg { get; private set; } = 0f; // FREE by default; cycles FREE -> 15 -> 90
    public bool AutoFlattenEnabled { get; private set; } = true;
    public bool BulldozeMode { get; private set; }
    public bool CurvedMode { get; private set; }
    public bool FlipSide { get; private set; }

    public int CachedThumbnailCount => _thumbCache.Count;
    public BuildingCard BuildingCard { get; private set; }

    public static Texture2D GetCachedThumbnail(string assetPath, Color accent)
    {
        if (!string.IsNullOrWhiteSpace(assetPath) && _thumbCache.TryGetValue(assetPath, out var cached) && cached != null)
            return cached;
        string key = string.IsNullOrWhiteSpace(assetPath) ? "building" : IslandAssetCatalog.Resolve(assetPath).Id;
        return BuildFallbackThumbnail(key, accent);
    }

    public event Action<string, IslandLayoutDefinition> LayoutSaved;
    public event Action<string> StatusChanged;
    public event Action<int> LoadMapSeedRequested;
    public event Action MainMenuRequested;

    public bool StandaloneMode { get; private set; }

    // Offscreen SubViewport thumbnail cache shared across editor sessions
    private static readonly Dictionary<string, Texture2D> _thumbCache = new(StringComparer.OrdinalIgnoreCase);

    private readonly List<PaletteItem> _items = new();
    private readonly Button[] _tabBtns = new Button[6];
    private readonly Button[] _factionBtns = new Button[4];
    private readonly Dictionary<string, Button> _cardButtons = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, TextureRect> _cardThumbRects = new(StringComparer.OrdinalIgnoreCase);

    private PanelContainer _standaloneTopBar;
    private Label _standaloneStatusLbl;
    private SpinBox _seedSpin;
    private PanelContainer _loadLayoutPopup;
    private VBoxContainer _loadLayoutListBox;

    private GridContainer _cardGrid;
    private Label _paletteCountLbl;
    private PanelContainer _tooltipPanel;
    private Label _tooltipLbl;

    private Button _btnSnap, _btnCurb, _btnAngle, _btnCurveMode, _btnFlip, _btnFlatten, _btnBulldoze, _btnRuler, _btnUndo, _btnRedo;
    private bool _freeRotateActive;

    private enum NetworkChainState { Idle, HasStart, HasControl }
    private NetworkChainState _chainState = NetworkChainState.Idle;
    private Vector3 _chainStartWorld;
    private Vector3 _chainControlWorld;
    private Vector2 _lastMouseScreenPos;
    private bool _placingSurfacePad;
    private Vector3 _surfaceAnchorWorld;

    // Terrain Sculpt & Paint Brush state
    public float BrushRadiusM { get; private set; } = 36f;
    public float BrushStrength { get; private set; } = 0.55f;
    public float BrushHardness { get; private set; } = 0.35f;
    public float BrushPatternScaleM { get; private set; } = 18f;
    private bool _brushingTerrain;
    private TerrainBrushStroke _activeTerrainStroke;
    private Vector2 _lastBrushDabXZ;
    private Vector2 _rampStartXZ;
    private VBoxContainer _terrainBrushPanel;
    private HSlider _sliderBrushRadius, _sliderBrushStrength, _sliderBrushHardness, _sliderBrushPattern;
    private Label _lblBrushRadius, _lblBrushStrength, _lblBrushHardness, _lblBrushPattern;
    private OptionButton _optTreeSpecies;
    private int _selectedTreeSpecies = -1; // -1 = Mixed, 0 = Alder, 1 = Spruce, 2 = Poplar
    private bool _warnDestroyBuildings = true;
    private CheckBox _chkWarnDestroyPanel;
    private PanelContainer _destroyWarnPopup;
    private Label _destroyWarnTitleLbl;
    private Label _destroyWarnLbl;
    private CheckBox _chkWarnDestroyModal;
    private Action _pendingConfirmAction;
    private float _shiftHoldSec;
    private float _shiftDabAccum;
    private bool _draggingBulldoze;
    private bool _anyBuildingMovedDuringStroke;

    // Box-Select Save Stamp tool state
    private bool _stampBoxHasCorner1;
    private Vector2 _stampBoxCorner1;
    private Vector2 _stampBoxCorner2;
    private readonly List<PlacedBuildingSpec> _stampSelectedBuildings = new();
    private readonly List<NetworkPolylineSpec> _stampSelectedNetworks = new();
    private PanelContainer _saveStampPopup;
    private Label _saveStampCountLbl;
    private LineEdit _saveStampNameEdit;

    // Move Building & Distance/Bearing Ruler state
    private PlacedBuildingSpec _movingBuilding;
    private bool _rulerHasStart;
    private Vector3 _rulerStartWorld;
    private bool _rulerPinned;

    // Phase 2 Tactical & Hydrographic Overlays state
    public bool BathymetryOverlayEnabled { get; private set; }
    public bool ContourOverlayEnabled { get; private set; }
    private Button _btnOverlayDepth, _btnOverlayContour, _btnOverlayLos;
    private Button _btnEnvPreview, _btnBlankOcean, _btnValidateMap;
    private PanelContainer _envPreviewPopup;
    private HSlider _sliderTimeOfDay, _sliderFogDensity, _sliderSeaWind;
    private Label _lblTimeOfDay, _lblFogDensity, _lblSeaWind;
    private PanelContainer _validatePopup;
    private VBoxContainer _validateListBox;
    private Label _overlayLegendLbl;
    private Node3D _losOverlayNode;

    // 3D Ghost & network drag preview nodes
    private Node3D _ghostRoot;
    private Node3D _ghostModel;
    private string _ghostLoadedAsset = "";
    private StandardMaterial3D _ghostValidMat;
    private StandardMaterial3D _ghostInvalidMat;

    private bool _draggingNetwork;
    private Vector3 _dragStartWorld;
    private Vector3 _lastCursorWorld;
    private bool _hasCursorWorld;
    private bool _lastGhostValid;
    private string _lastGhostReason = "";

    private SubViewport _thumbViewport;
    private Node3D _thumbStage;
    private Camera3D _thumbCam;
    private bool _thumbGenRunning;
    private int _thumbGenVersion;

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;

        BuildGhostMaterials();
        BuildPaletteCatalog();
        BuildUi();
        BuildThumbnailViewport();

        UndoStack.Changed += RefreshToolbarState;
        SelectTab(PaletteTab.Infrastructure);
        SelectFaction(FactionFilter.All);
        RefreshToolbarState();
    }

    public override void _Process(double delta)
    {
        if (!Visible || !IsVisibleInTree()) return;
        if (!_brushingTerrain || _activeTerrainStroke == null || !_hasCursorWorld || Terrain?.Gen == null)
        {
            _shiftHoldSec = 0f;
            _shiftDabAccum = 0f;
            return;
        }
        if (_activeTerrainStroke.Kind == TerrainBrushKind.Ramp) return;
        if (_destroyWarnPopup != null && _destroyWarnPopup.Visible) return;

        // Holding Shift while holding LMB continuously applies the brush in place,
        // starting slowly (~2.5 dabs/s) and easing up to a steady medium pace (~11 dabs/s).
        if (Input.IsKeyPressed(Key.Shift))
        {
            float dt = (float)delta;
            _shiftHoldSec += dt;
            float ramp = Mathf.SmoothStep(0f, 1.8f, _shiftHoldSec);
            float rate = Mathf.Lerp(2.5f, 11.0f, ramp);
            _shiftDabAccum += dt * rate;
            if (_shiftDabAccum >= 1f)
            {
                _shiftDabAccum -= 1f;
                Vector2 p2 = new(_lastCursorWorld.X, _lastCursorWorld.Z);
                _activeTerrainStroke.Points.Add(p2);
                ApplyTerrainBrushDabLive(_activeTerrainStroke, p2);
            }
        }
        else
        {
            _shiftHoldSec = 0f;
            _shiftDabAccum = 0f;
        }
    }

    public override void _ExitTree()
    {
        UndoStack.Changed -= RefreshToolbarState;
        ClearAllOverlays();
        if (_ghostRoot != null && GodotObject.IsInstanceValid(_ghostRoot) && !_ghostRoot.IsQueuedForDeletion())
            _ghostRoot.QueueFree();
        _ghostRoot = null;
        _ghostModel = null;
    }

    // =========================================================================
    // Public / Programmatic API (used by ScenarioEditor, selftests & captures)
    // =========================================================================

    public void SetStandaloneMode(bool standalone)
    {
        StandaloneMode = standalone;
        if (_standaloneTopBar != null)
            _standaloneTopBar.Visible = standalone;
        if (_seedSpin != null && Terrain?.Gen != null)
            _seedSpin.SetValueNoSignal(Terrain.Gen.Seed);
    }

    public void BindContext(TerrainWorld terrain, Camera3D camera, ScenarioDefinition draft)
    {
        Terrain = terrain ?? TerrainWorld.Current;
        Camera = camera;
        BoundDraft = draft;

        int seed = Terrain?.Gen?.Seed ?? draft?.Environment?.MapSeed ?? 11;
        if (Layout == null)
            Layout = new IslandLayoutDefinition { BaseMapSeed = seed };
        else
            Layout.BaseMapSeed = seed;

        if (_seedSpin != null)
            _seedSpin.SetValueNoSignal(seed);

        if (draft != null && !string.IsNullOrWhiteSpace(draft.IslandLayoutPath))
        {
            var loaded = IslandLayoutLoader.LoadFromFile(draft.IslandLayoutPath);
            if (loaded != null)
                Layout = loaded;
        }

        // Import original map seed buildings into Layout.Buildings so they behave 100% identically
        // to editor-placed buildings (Building Cards, rotate/delete, surface-pad gravel clipping).
        if (Layout.Buildings.Count == 0 && Terrain?.ProceduralBuildings != null && Terrain.ProceduralBuildings.Count > 0)
        {
            foreach (var pb in Terrain.ProceduralBuildings)
            {
                if (pb == null) continue;
                Layout.Buildings.Add(new PlacedBuildingSpec
                {
                    Id = string.IsNullOrWhiteSpace(pb.Id) ? Layout.NextBuildingId() : pb.Id,
                    AssetPath = pb.AssetPath,
                    Position = pb.Position,
                    YawDeg = pb.YawDeg,
                    Scale = pb.Scale,
                    SiteRole = pb.SiteRole,
                    Side = pb.Side,
                    SiteName = pb.SiteName,
                    Landmass = pb.Landmass,
                    LockExplicitY = pb.LockExplicitY,
                });
            }
            Layout.ReplaceAllProceduralSites = true;
            ApplyLayoutLive(skipTerrainRegrade: true);
        }
    }

    public void ResetLayout(int mapSeed = 11, string layoutId = "custom_island_layout")
    {
        Layout = new IslandLayoutDefinition
        {
            LayoutId = string.IsNullOrWhiteSpace(layoutId) ? "custom_island_layout" : layoutId,
            Name = "Custom Island Layout",
            BaseMapSeed = mapSeed,
            ReplaceAllProceduralSites = true,
        };
        UndoStack.Clear();
        RefreshToolbarState();
    }

    public void SelectTab(PaletteTab tab)
    {
        ActiveTab = tab;
        for (int i = 0; i < _tabBtns.Length; i++)
        {
            bool active = i == (int)tab;
            if (_tabBtns[i] != null)
            {
                _tabBtns[i].AddThemeStyleboxOverride("normal", S.ButtonBox(active ? S.Friendly : S.PanelBorder, active));
                _tabBtns[i].AddThemeColorOverride("font_color", active ? S.TextPrimary : S.TextMuted);
            }
        }
        RebuildCardGrid();
        if (_terrainBrushPanel != null)
            _terrainBrushPanel.Visible = ActiveTab == PaletteTab.Terrain;
    }

    public void SelectFaction(FactionFilter filter)
    {
        ActiveFaction = filter;
        Color[] cols = { S.RouteCyan, S.Friendly, S.Hostile, S.Neutral };
        for (int i = 0; i < 4; i++)
        {
            bool active = i == (int)filter;
            if (_factionBtns[i] != null)
            {
                _factionBtns[i].AddThemeStyleboxOverride("normal", S.ButtonBox(cols[i], active));
                _factionBtns[i].AddThemeColorOverride("font_color", active ? S.TextPrimary : S.TextMuted);
            }
        }
        RebuildCardGrid();
        if (_terrainBrushPanel != null)
            _terrainBrushPanel.Visible = ActiveTab == PaletteTab.Terrain;
    }

    public int ActivePlacementSide => ActiveFaction switch
    {
        FactionFilter.Blue => 0,
        FactionFilter.Red => 1,
        FactionFilter.Neutral => -1,
        _ => 0,
    };

    public bool SelectToolById(string itemId)
    {
        var item = _items.FirstOrDefault(i => string.Equals(i.Id, itemId, StringComparison.OrdinalIgnoreCase));
        if (item == null) return false;
        SelectTool(item);
        return true;
    }

    public void SelectTool(PaletteItem item)
    {
        ActiveTool = item;
        BulldozeMode = item?.Kind == ToolKind.Bulldoze;
        _draggingNetwork = false;
        _chainState = NetworkChainState.Idle;
        _placingSurfacePad = false;
        _brushingTerrain = false;
        _draggingBulldoze = false;
        _stampBoxHasCorner1 = false;
        _stampSelectedBuildings.Clear();
        _stampSelectedNetworks.Clear();
        if (_saveStampPopup != null) _saveStampPopup.Visible = false;
        if (item?.Kind != ToolKind.MoveBuilding) _movingBuilding = null;
        if (item?.Kind != ToolKind.Ruler) { _rulerHasStart = false; _rulerPinned = false; }
        _activeTerrainStroke = null;
        HighlightSelectedCard();
        RefreshToolbarState();

        if (item == null)
        {
            ClearGhostNodes();
            HideTooltip();
            EmitStatus("Tool cleared (Right-click).");
        }
        else if (item.Kind == ToolKind.Network)
        {
            string modeHint = SupportsCurve(item.NetworkKind)
                ? $"Mode: {(CurvedMode ? "CURVED (3-click)" : "STRAIGHT (click-to-chain)")} · C toggle curve · F flip side · Right-click finish chain"
                : "Click points to chain · F flip side · Right-click finish chain";
            EmitStatus($"Selected: {item.Label} ({modeHint})");
        }
        else
        {
            EmitStatus($"Selected: {item.Label} (Left-click to place · R/Shift+R or Shift+Wheel rotate · F flip · Right-click cancel)");
        }
    }

    public void DropTool() => SelectTool(null);

    /// <summary>Programmatically places a single building/asset with validation, incremental pad flattening, and undo.</summary>
    public PlacedBuildingSpec PlaceAssetAt(string assetPathOrId, Vector3 worldPos, float yawDeg, int? sideOverride = null)
    {
        var entry = IslandAssetCatalog.Resolve(assetPathOrId);
        Func<Vector2, float> heightAt = Terrain?.Gen != null ? Terrain.HeightAt : TerrainWorld.SampleGroundHeight;

        var opts = BuildSnapOptions();
        var check = SnapEngine.ValidatePlacement(entry, worldPos, yawDeg, heightAt, Layout.Buildings, opts);
        Vector3 finalPos = check.snappedPos;
        float finalYaw = check.snappedYawDeg;

        PadGrade pad = null;
        if (AutoFlattenEnabled && entry.AutoFlattenPad && entry.Domain == PlacementDomain.Land)
        {
            float targetY = TerrainGrader.ComputeAutoTargetHeight(entry, new Vector2(finalPos.X, finalPos.Z), finalYaw, heightAt);
            finalPos.Y = targetY;
            pad = TerrainGrader.CreatePadForBuilding(entry, new Vector2(finalPos.X, finalPos.Z), finalYaw, targetY, padMarginM: 14f, id: Layout.NextPadId());
        }

        int side = sideOverride ?? (entry.DefaultSiteRole == SiteRole.Civilian ? -1 : ActivePlacementSide);
        var b = new PlacedBuildingSpec
        {
            Id = Layout.NextBuildingId(),
            AssetPath = entry.AssetPath,
            Position = finalPos,
            YawDeg = finalYaw,
            SiteRole = entry.DefaultSiteRole,
            Side = side,
            PadGradeId = pad?.Id ?? "",
        };

        UndoStack.Execute(new AddBuildingCommand(b, pad), Layout);
        if (Terrain != null && GodotObject.IsInstanceValid(Terrain))
        {
            if (pad != null)
                TerrainGrader.ApplyPadToTerrainWorldIncremental(Terrain, pad);
            Node parent = Terrain.GetParent() ?? Terrain;
            IslandLayoutLoader.InstantiateSingleBuilding(b, Layout, Terrain, parent);
        }
        EmitStatus($"Placed {entry.DisplayName} at ({finalPos.X:0}, {finalPos.Z:0}) · Yaw {finalYaw:000}°.");
        return b;
    }

    /// <summary>Programmatically stamps any built-in or user compound stamp at <paramref name="worldPos"/>.</summary>
    public bool StampCompoundAt(string stampId, Vector3 worldPos, float yawDeg, int? sideOverride = null, string siteNameOverride = "")
    {
        var stamp = CompoundStamps.Find(stampId);
        if (stamp == null) return false;
        Func<Vector2, float> heightAt = Terrain?.Gen != null ? Terrain.HeightAt : TerrainWorld.SampleGroundHeight;
        int side = sideOverride ?? ActivePlacementSide;

        int prevBld = Layout.Buildings.Count;
        int prevPad = Layout.PadGrades.Count;
        int prevNet = Layout.Networks.Count;

        CompoundStamps.StampIntoLayout(stamp, Layout, worldPos, yawDeg, side, heightAt, siteNameOverride, UndoStack);

        if (Terrain != null && GodotObject.IsInstanceValid(Terrain))
        {
            for (int i = prevPad; i < Layout.PadGrades.Count; i++)
                TerrainGrader.ApplyPadToTerrainWorldIncremental(Terrain, Layout.PadGrades[i]);

            if (Layout.Networks.Count == prevNet)
            {
                Node parent = Terrain.GetParent() ?? Terrain;
                for (int i = prevBld; i < Layout.Buildings.Count; i++)
                    IslandLayoutLoader.InstantiateSingleBuilding(Layout.Buildings[i], Layout, Terrain, parent);
            }
            else
            {
                ApplyLayoutLive(skipTerrainRegrade: true);
            }
        }
        EmitStatus($"Stamped compound '{stamp.DisplayName}' ({stamp.Buildings.Count} buildings).");
        return true;
    }

    /// <summary>Programmatically commits a dragged or click-chained network segment onto the layout and rebuilds live roads.</summary>
    public NetworkDragResult CommitNetworkDrag(NetworkKind kind, Vector3 start, Vector3 end, bool? snap15Override = null, bool useHv = false, bool isQuay = false, bool noEndcap = false, bool flipped = false, bool freeLength = false, bool wiresOnly = false)
    {
        Func<Vector2, float> heightAt = Terrain?.Gen != null ? Terrain.HeightAt : TerrainWorld.SampleGroundHeight;
        var compiled = Layout.Networks.Count > 0 ? NetworkBuilder.CompileNetworks(Layout.Networks, heightAt) : null;
        bool snap15 = snap15Override ?? (AngleSnapStepDeg > 0f);
        var sockets = GetSocketsForKind(compiled, kind);

        var drag = NetworkBuilder.SolveDrag(
            kind,
            start,
            end,
            snap15,
            heightAt,
            SnapEnabled ? sockets : null,
            useHv,
            isQuay,
            ActivePlacementSide,
            noEndcap: noEndcap,
            flipped: flipped,
            freeLength: freeLength,
            wiresOnly: wiresOnly);

        CommitSolvedNetwork(drag, kind);
        EmitStatus($"Built {kind}: {drag.LengthM:0} m ({drag.TileCount} tiles).");
        return drag;
    }

    /// <summary>Commits a Cities: Skylines-style curved quadratic Bézier network segment onto the layout.</summary>
    public NetworkDragResult CommitCurvedNetwork(NetworkKind kind, Vector3 start, Vector3 control, Vector3 end, bool useHv = false, bool isQuay = false, bool noEndcap = false, bool flipped = false)
    {
        Func<Vector2, float> heightAt = Terrain?.Gen != null ? Terrain.HeightAt : TerrainWorld.SampleGroundHeight;
        var compiled = Layout.Networks.Count > 0 ? NetworkBuilder.CompileNetworks(Layout.Networks, heightAt) : null;
        var sockets = GetSocketsForKind(compiled, kind);

        var drag = NetworkBuilder.SolveCurve(
            kind,
            start,
            control,
            end,
            heightAt,
            SnapEnabled ? sockets : null,
            useHv,
            isQuay,
            ActivePlacementSide,
            noEndcap: noEndcap,
            flipped: flipped);

        CommitSolvedNetwork(drag, kind);
        EmitStatus($"Built curved {kind}: {drag.LengthM:0} m ({drag.Polyline.Points.Count - 1} segments).");
        return drag;
    }

    private void CommitSolvedNetwork(NetworkDragResult drag, NetworkKind kind)
    {
        drag.Polyline.Id = Layout.NextNetworkId();
        UndoStack.Execute(new AddNetworkCommand(drag.Polyline, drag.GeneratedPads), Layout);
        if (Terrain != null && GodotObject.IsInstanceValid(Terrain))
        {
            foreach (var p in drag.GeneratedPads)
                TerrainGrader.ApplyPadToTerrainWorldIncremental(Terrain, p);
            if (IsRibbonRoadKind(kind))
            {
                float halfW = GetRoadHalfWidth(kind);
                for (int i = 0; i < drag.Polyline.Points.Count - 1; i++)
                {
                    Vector3 pa = drag.Polyline.Points[i];
                    Vector3 pb = drag.Polyline.Points[i + 1];
                    Vector2 a2 = new(pa.X, pa.Z);
                    Vector2 b2 = new(pb.X, pb.Z);
                    TerrainGrader.ApplyRoadbedToTerrainWorldIncremental(
                        Terrain,
                        a2,
                        b2,
                        halfW + 1.0f,
                        blendWidth: 7.0f);
                    Terrain.ClearTreesAlongSegment(a2, b2, halfW + 4.5f);
                }
            }
            ApplyLayoutLive(skipTerrainRegrade: true);
        }
    }

    private static bool IsRibbonRoadKind(NetworkKind kind) =>
        kind is NetworkKind.AsphaltRoad or NetworkKind.DirtRoad or NetworkKind.Taxiway or NetworkKind.IslandRoad;

    private static bool SupportsCurve(NetworkKind kind) =>
        kind is NetworkKind.AsphaltRoad or NetworkKind.DirtRoad or NetworkKind.Taxiway or NetworkKind.IslandRoad
            or NetworkKind.PerimeterFence or NetworkKind.Breakwater or NetworkKind.PierQuay;

    private static float GetRoadHalfWidth(NetworkKind kind) => kind switch
    {
        NetworkKind.DirtRoad => SnapEngine.DefaultDirtRoadHalfWidthM,
        NetworkKind.Taxiway => NetworkBuilder.TaxiwayHalfWidthM,
        _ => SnapEngine.DefaultAsphaltRoadHalfWidthM,
    };

    private IReadOnlyList<Vector3> GetSocketsForKind(CompiledNetworkSet compiled, NetworkKind kind)
    {
        if (kind == NetworkKind.PerimeterFence)
        {
            var list = new List<Vector3>();
            if (compiled?.FenceSockets != null)
                list.AddRange(compiled.FenceSockets);
            // Snap security fences cleanly to the left & right ends of placed Security Gates (checkpoint_gate)
            if (Layout?.Buildings != null)
            {
                Func<Vector2, float> hAt = Terrain?.Gen != null ? Terrain.HeightAt : TerrainWorld.SampleGroundHeight;
                foreach (var b in Layout.Buildings)
                {
                    if (b == null) continue;
                    string id = IslandAssetCatalog.Resolve(b.AssetPath).Id;
                    if (!id.Contains("checkpoint_gate", StringComparison.OrdinalIgnoreCase)) continue;
                    TerrainGrader.LocalAxesXZ(b.YawDeg, out Vector2 ax, out _);
                    Vector2 c = new(b.Position.X, b.Position.Z);
                    Vector2 left = c - ax * 8.5f;
                    Vector2 right = c + ax * 8.5f;
                    list.Add(new Vector3(left.X, hAt(left), left.Y));
                    list.Add(new Vector3(right.X, hAt(right), right.Y));
                }
            }
            return list;
        }
        if (compiled == null) return null;
        return kind is NetworkKind.PierQuay or NetworkKind.Breakwater
            ? compiled.WaterlineSockets
            : compiled.RoadSockets;
    }

    /// <summary>Saves the active layout to <c>user://layouts/&lt;name&gt;.json</c> and binds it to <see cref="BoundDraft"/>.</summary>
    public string SaveLayout(string layoutName = "")
    {
        string safeName = SanitizeFileName(string.IsNullOrWhiteSpace(layoutName)
            ? (string.IsNullOrWhiteSpace(BoundDraft?.Meta?.Id) ? Layout.LayoutId : $"{BoundDraft.Meta.Id}_layout")
            : layoutName);

        Layout.LayoutId = safeName;
        if (Terrain?.Gen != null) Layout.BaseMapSeed = Terrain.Gen.Seed;

        string path = $"{UserLayoutsDir}/{safeName}.json";
        Error err = Layout.SaveToFile(path);
        if (err != Error.Ok)
        {
            EmitStatus($"Failed to save layout ({err}).");
            return "";
        }

        LastSavedLayoutPath = path;
        if (BoundDraft != null)
        {
            BoundDraft.IslandLayoutPath = path;
            BoundDraft.Environment.MapSeed = Layout.BaseMapSeed;
        }
        LayoutSaved?.Invoke(path, Layout);
        EmitStatus($"Saved layout to {path} and bound to active Scenario draft.");
        return path;
    }

    /// <summary>Saves current layout buildings/networks as a reusable compound stamp in <c>user://stamps/</c>.</summary>
    public string SaveCurrentAsStamp(string stampName = "") =>
        SaveSelectedAsStamp(stampName, Layout.Buildings, Layout.Networks);

    /// <summary>Saves a chosen subset of buildings/networks as a named reusable compound stamp in <c>user://stamps/</c>.</summary>
    public string SaveSelectedAsStamp(
        string stampName,
        IReadOnlyList<PlacedBuildingSpec> buildings,
        IReadOnlyList<NetworkPolylineSpec> networks)
    {
        if ((buildings == null || buildings.Count == 0) && (networks == null || networks.Count == 0))
        {
            EmitStatus("No buildings or roads selected to save as a stamp.");
            return "";
        }
        string name = string.IsNullOrWhiteSpace(stampName) ? $"Custom_Base_{DateTime.Now:HHmmss}" : stampName.Trim();
        var stamp = CompoundStamps.CreateFromSelection(name, buildings ?? Array.Empty<PlacedBuildingSpec>(), networks ?? Array.Empty<NetworkPolylineSpec>(), "MILITARY");
        string path = CompoundStamps.SaveUserStamp(stamp);
        if (!string.IsNullOrEmpty(path))
        {
            BuildPaletteCatalog();
            RebuildCardGrid();
            EmitStatus($"Saved custom stamp '{stamp.DisplayName}' ({stamp.Buildings.Count} bld, {stamp.Networks.Count} net) to MILITARY tab.");
        }
        return path;
    }

    private void StartStampSelectTool()
    {
        SelectTool(new PaletteItem
        {
            Id = "stamp_select",
            Label = "Select Stamp Area",
            Kind = ToolKind.StampSelect,
            AccentColor = S.RouteCyan,
        });
        EmitStatus("SAVE STAMP: Click first corner of the area to select buildings & roads (Right-click to cancel).");
    }

    private void HandleStampSelectClick(Vector3 hit, Vector2 screenPos)
    {
        if (_saveStampPopup != null && _saveStampPopup.Visible) return;
        Vector2 p2 = new(hit.X, hit.Z);
        if (!_stampBoxHasCorner1)
        {
            _stampBoxCorner1 = p2;
            _stampBoxCorner2 = p2;
            _stampBoxHasCorner1 = true;
            UpdateStampSelectPreview(hit, screenPos);
            EmitStatus("Corner 1 set · Move mouse to box-select buildings & roads, then Left-click to confirm.");
            return;
        }

        _stampBoxCorner2 = p2;
        CollectStampSelection(_stampBoxCorner1, _stampBoxCorner2);
        RenderStampSelectionVisuals(_stampBoxCorner1, _stampBoxCorner2);
        HideTooltip();

        if (_stampSelectedBuildings.Count == 0 && _stampSelectedNetworks.Count == 0)
        {
            _stampBoxHasCorner1 = false;
            ClearGhostChildren();
            EmitStatus("No buildings or roads inside that box — click again to select a different area.");
            return;
        }

        ShowSaveStampNamePopup();
    }

    private void GetCameraBasisXZ(out Vector2 camRight, out Vector2 camFwd)
    {
        if (Camera != null && GodotObject.IsInstanceValid(Camera))
        {
            Vector3 r3 = Camera.GlobalBasis.X;
            camRight = new Vector2(r3.X, r3.Z);
            if (camRight.LengthSquared() > 1e-4f)
            {
                camRight = camRight.Normalized();
                camFwd = new Vector2(-camRight.Y, camRight.X);
                return;
            }
        }
        camRight = Vector2.Right;
        camFwd = Vector2.Down;
    }

    private void CollectStampSelection(Vector2 c1, Vector2 c2)
    {
        _stampSelectedBuildings.Clear();
        _stampSelectedNetworks.Clear();
        GetCameraBasisXZ(out Vector2 camRight, out Vector2 camFwd);
        Vector2 diff = c2 - c1;
        float du = diff.Dot(camRight);
        float dv = diff.Dot(camFwd);
        float minU = MathF.Min(0f, du), maxU = MathF.Max(0f, du);
        float minV = MathF.Min(0f, dv), maxV = MathF.Max(0f, dv);

        bool Inside(Vector2 pt)
        {
            Vector2 rel = pt - c1;
            float u = rel.Dot(camRight);
            float v = rel.Dot(camFwd);
            return u >= minU && u <= maxU && v >= minV && v <= maxV;
        }

        foreach (var b in Layout.Buildings)
        {
            if (b != null && Inside(new Vector2(b.Position.X, b.Position.Z)))
                _stampSelectedBuildings.Add(b);
        }
        foreach (var n in Layout.Networks)
        {
            if (n?.Points == null || n.Points.Count < 2) continue;
            bool inside = false;
            foreach (var pt in n.Points)
            {
                if (Inside(new Vector2(pt.X, pt.Z))) { inside = true; break; }
            }
            if (inside) _stampSelectedNetworks.Add(n);
        }
    }

    private void UpdateStampSelectPreview(Vector3 hit, Vector2 screenPos)
    {
        Vector2 p2 = new(hit.X, hit.Z);
        if (!_stampBoxHasCorner1)
        {
            ClearGhostChildren();
            ShowTooltip("STAMP SELECT · CLICK FIRST CORNER", S.RouteCyan);
            PositionTooltipNear(screenPos);
            return;
        }

        _stampBoxCorner2 = p2;
        CollectStampSelection(_stampBoxCorner1, _stampBoxCorner2);
        RenderStampSelectionVisuals(_stampBoxCorner1, _stampBoxCorner2);
        ShowTooltip($"SELECTING: {_stampSelectedBuildings.Count} BLD · {_stampSelectedNetworks.Count} NET · CLICK SECOND CORNER", S.HealthGood);
        PositionTooltipNear(screenPos);
    }

    private void RenderStampSelectionVisuals(Vector2 c1, Vector2 c2)
    {
        EnsureGhostRoot();
        if (_ghostRoot == null) return;
        ClearGhostChildren();
        _ghostLoadedAsset = "";

        Func<Vector2, float> heightAt = Terrain?.Gen != null ? Terrain.HeightAt : TerrainWorld.SampleGroundHeight;
        GetCameraBasisXZ(out Vector2 camRight, out Vector2 camFwd);
        Vector2 diff = c2 - c1;
        Vector2 du = camRight * diff.Dot(camRight);
        Vector2 dv = camFwd * diff.Dot(camFwd);

        // Draw terrain-conforming selection rectangle aligned parallel & perpendicular to camera view
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        const float thick = 0.85f;
        Vector2[] corners =
        {
            c1,
            c1 + du,
            c1 + du + dv,
            c1 + dv,
        };
        for (int e = 0; e < 4; e++)
        {
            Vector2 a = corners[e];
            Vector2 b = corners[(e + 1) % 4];
            float len = a.DistanceTo(b);
            if (len < 0.5f) continue;
            int segs = Math.Clamp((int)MathF.Ceiling(len / 8f), 1, 24);
            Vector2 dir = (b - a) / len;
            Vector2 right = new Vector2(-dir.Y, dir.X) * thick;
            for (int i = 0; i < segs; i++)
            {
                Vector2 p0 = a.Lerp(b, i / (float)segs);
                Vector2 p1 = a.Lerp(b, (i + 1) / (float)segs);
                Vector3 v0L = new(p0.X - right.X, heightAt(p0 - right) + 0.45f, p0.Y - right.Y);
                Vector3 v0R = new(p0.X + right.X, heightAt(p0 + right) + 0.45f, p0.Y + right.Y);
                Vector3 v1L = new(p1.X - right.X, heightAt(p1 - right) + 0.45f, p1.Y - right.Y);
                Vector3 v1R = new(p1.X + right.X, heightAt(p1 + right) + 0.45f, p1.Y + right.Y);
                st.AddVertex(v0L); st.AddVertex(v0R); st.AddVertex(v1R);
                st.AddVertex(v0L); st.AddVertex(v1R); st.AddVertex(v1L);
            }
        }
        var boxMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.20f, 0.92f, 1.0f, 0.92f),
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            NoDepthTest = true,
            RenderPriority = 12,
        };
        _ghostRoot.AddChild(new MeshInstance3D { Name = "StampSelectionBox", Mesh = st.Commit(), MaterialOverride = boxMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });

        // Highlight every selected building with a bright green ring
        foreach (var b in _stampSelectedBuildings)
        {
            var entry = IslandAssetCatalog.Resolve(b.AssetPath);
            float r = MathF.Max(MathF.Max(entry.FootprintSize.X, entry.FootprintSize.Y) * 0.6f, 6f);
            var ring = TerrainBrushEngine.BuildBrushCursor(new Vector2(b.Position.X, b.Position.Z), r, 0.95f, heightAt, S.HealthGood);
            if (ring != null) _ghostRoot.AddChild(ring);
        }
    }

    private void ShowSaveStampNamePopup()
    {
        if (_saveStampPopup == null)
        {
            _saveStampPopup = new PanelContainer
            {
                Name = "SaveStampNamePopup",
                MouseFilter = MouseFilterEnum.Stop,
                ZIndex = 92,
            };
            _saveStampPopup.SetAnchorsAndOffsetsPreset(LayoutPreset.Center);
            _saveStampPopup.CustomMinimumSize = new Vector2(390, 155);
            _saveStampPopup.AddThemeStyleboxOverride("panel", S.PanelBox(S.RouteCyan, S.PanelBgDeep, 6, 14));

            var col = new VBoxContainer();
            col.AddThemeConstantOverride("separation", 8);
            _saveStampPopup.AddChild(col);

            col.AddChild(S.MakeLabel("SAVE CUSTOM STAMP", 13, S.RouteCyan));
            _saveStampCountLbl = S.MakeLabel("", 11, S.TextPrimary);
            col.AddChild(_saveStampCountLbl);

            _saveStampNameEdit = new LineEdit
            {
                PlaceholderText = "Enter stamp name (e.g. Fuel Depot, SAM Battery)...",
                CustomMinimumSize = new Vector2(0, 30),
            };
            _saveStampNameEdit.TextSubmitted += _ => CommitSaveStampPopup();
            col.AddChild(_saveStampNameEdit);

            var btnRow = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.End };
            btnRow.AddThemeConstantOverride("separation", 8);
            var btnCancel = S.MakeButton("CANCEL", S.TextMuted);
            btnCancel.Pressed += () =>
            {
                _saveStampPopup.Visible = false;
                _stampBoxHasCorner1 = false;
                _stampSelectedBuildings.Clear();
                _stampSelectedNetworks.Clear();
                ClearGhostChildren();
            };
            var btnSave = S.MakeButton("SAVE STAMP", S.HealthGood, primary: true);
            btnSave.Pressed += CommitSaveStampPopup;
            btnRow.AddChild(btnCancel);
            btnRow.AddChild(btnSave);
            col.AddChild(btnRow);
            AddChild(_saveStampPopup);
        }

        _saveStampCountLbl.Text = $"Selected {_stampSelectedBuildings.Count} building(s) and {_stampSelectedNetworks.Count} network(s).";
        _saveStampNameEdit.Text = $"Custom_Compound_{DateTime.Now:HHmm}";
        _saveStampPopup.Visible = true;
        _saveStampNameEdit.GrabFocus();
        _saveStampNameEdit.SelectAll();
    }

    private void CommitSaveStampPopup()
    {
        string name = _saveStampNameEdit?.Text?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(name))
            name = $"Custom_Compound_{DateTime.Now:HHmmss}";

        SaveSelectedAsStamp(name, _stampSelectedBuildings, _stampSelectedNetworks);
        if (_saveStampPopup != null) _saveStampPopup.Visible = false;
        _stampBoxHasCorner1 = false;
        _stampSelectedBuildings.Clear();
        _stampSelectedNetworks.Clear();
        DropTool();
        SelectTab(PaletteTab.Military);
    }

    // =========================================================================
    // Phase 1 QoL: Move Existing Building, Eyedropper (Alt+Click / I), Ruler (U)
    // =========================================================================

    private void BeginMoveBuilding(PlacedBuildingSpec b)
    {
        if (b == null) return;
        var entry = IslandAssetCatalog.Resolve(b.AssetPath);
        _movingBuilding = b;
        GhostYawDeg = b.YawDeg;
        BuildingCard?.HideCard();
        SelectTool(new PaletteItem
        {
            Id = "move_building",
            Label = $"Move {entry.DisplayName}",
            Kind = ToolKind.MoveBuilding,
            AssetPath = b.AssetPath,
            AccentColor = S.HealthGood,
        });
        EmitStatus($"MOVING {entry.DisplayName}: Click new position (R / Shift+Wheel to rotate, Right-click to cancel).");
    }

    private void CommitMoveBuildingAt(Vector3 hit)
    {
        if (_movingBuilding == null) { DropTool(); return; }
        SetGhostPreviewAt(hit);
        if (!_lastGhostValid)
        {
            EmitStatus($"Blocked: {_lastGhostReason}");
            return;
        }

        var b = _movingBuilding;
        var entry = IslandAssetCatalog.Resolve(b.AssetPath);
        Func<Vector2, float> heightAt = Terrain?.Gen != null ? Terrain.HeightAt : TerrainWorld.SampleGroundHeight;
        Vector3 newPos = _lastCursorWorld;
        float newYaw = GhostYawDeg;

        PadGrade oldPad = null, newPad = null;
        if (!string.IsNullOrWhiteSpace(b.PadGradeId))
            oldPad = Layout.PadGrades.FirstOrDefault(p => p != null && string.Equals(p.Id, b.PadGradeId, StringComparison.OrdinalIgnoreCase));

        if (AutoFlattenEnabled && entry.AutoFlattenPad && entry.Domain == PlacementDomain.Land)
        {
            float targetY = TerrainGrader.ComputeAutoTargetHeight(entry, new Vector2(newPos.X, newPos.Z), newYaw, heightAt);
            newPos.Y = targetY;
            string padId = oldPad?.Id ?? Layout.NextPadId();
            newPad = TerrainGrader.CreatePadForBuilding(entry, new Vector2(newPos.X, newPos.Z), newYaw, targetY, padMarginM: 14f, id: padId);
        }

        UndoStack.Execute(new MoveOrRotateBuildingCommand(b.Id, b.Position, b.YawDeg, newPos, newYaw, oldPad, newPad), Layout);
        if (Terrain != null && GodotObject.IsInstanceValid(Terrain))
        {
            if (newPad != null)
                TerrainGrader.ApplyPadToTerrainWorldIncremental(Terrain, newPad);
            ApplyLayoutLive(skipTerrainRegrade: oldPad == null);
        }

        _movingBuilding = null;
        DropTool();
        ShowBuildingCardFor(b);
        EmitStatus($"Moved {entry.DisplayName} to ({newPos.X:0}, {newPos.Z:0}) · Yaw {newYaw:000}°.");
    }

    private bool SampleEyedropperAt(Vector3 worldPos)
    {
        Vector2 p2 = new(worldPos.X, worldPos.Z);

        // 1. Check placed buildings first
        PlacedBuildingSpec bestBld = null;
        float bestDist = float.MaxValue;
        foreach (var b in Layout.Buildings)
        {
            if (b == null) continue;
            var entry = IslandAssetCatalog.Resolve(b.AssetPath);
            float pickR = MathF.Max(MathF.Max(entry.FootprintSize.X, entry.FootprintSize.Y) * 0.65f + 8f, 22f);
            float d = new Vector2(b.Position.X, b.Position.Z).DistanceTo(p2);
            if (d <= pickR && d < bestDist) { bestDist = d; bestBld = b; }
        }
        if (bestBld != null)
        {
            var match = _items.FirstOrDefault(i => i.Kind == ToolKind.Asset && string.Equals(i.AssetPath, bestBld.AssetPath, StringComparison.OrdinalIgnoreCase));
            if (match != null)
            {
                SelectFaction(bestBld.Side == 0 ? FactionFilter.Blue : (bestBld.Side == 1 ? FactionFilter.Red : FactionFilter.Neutral));
                SelectTab(match.Tab);
                GhostYawDeg = bestBld.YawDeg;
                SelectTool(match);
                EmitStatus($"Eyedropper sampled '{match.Label}' (Yaw {GhostYawDeg:000}°).");
                return true;
            }
        }

        // 2. Check surface pads
        for (int i = Layout.SurfacePads.Count - 1; i >= 0; i--)
        {
            var sp = Layout.SurfacePads[i];
            if (sp != null && SurfacePadMeshBuilder.IsPointCoveredBySurfacePad(p2, new[] { sp }))
            {
                var match = _items.FirstOrDefault(it => it.Kind == ToolKind.SurfacePad && it.SurfaceKind == sp.Kind);
                if (match != null)
                {
                    SelectTab(PaletteTab.Surfaces);
                    GhostYawDeg = sp.YawDeg;
                    SelectTool(match);
                    EmitStatus($"Eyedropper sampled '{match.Label}' (Yaw {GhostYawDeg:000}°).");
                    return true;
                }
            }
        }

        // 3. Check networks (roads, fences, power lines, etc.)
        NetworkPolylineSpec bestNet = null;
        float bestNetDist = 20f;
        foreach (var n in Layout.Networks)
        {
            if (n?.Points == null || n.Points.Count < 2) continue;
            for (int i = 0; i < n.Points.Count - 1; i++)
            {
                Vector2 a = new(n.Points[i].X, n.Points[i].Z);
                Vector2 b = new(n.Points[i + 1].X, n.Points[i + 1].Z);
                Vector2 ab = b - a;
                float lenSq = ab.LengthSquared();
                float t = lenSq > 1e-4f ? Mathf.Clamp((p2 - a).Dot(ab) / lenSq, 0f, 1f) : 0f;
                float d = p2.DistanceTo(a + ab * t);
                if (d < bestNetDist) { bestNetDist = d; bestNet = n; }
            }
        }
        if (bestNet != null)
        {
            var match = _items.FirstOrDefault(it => it.Kind == ToolKind.Network && it.NetworkKind == bestNet.Kind
                && it.NetworkUseHv == bestNet.UseHvTowers && it.NetworkIsQuay == bestNet.IsQuay);
            if (match != null)
            {
                SelectTab(PaletteTab.Infrastructure);
                SelectTool(match);
                EmitStatus($"Eyedropper sampled '{match.Label}'.");
                return true;
            }
        }

        EmitStatus("Eyedropper: nothing found under cursor to sample.");
        return false;
    }

    private void ToggleRulerTool()
    {
        if (ActiveTool?.Kind == ToolKind.Ruler)
        {
            DropTool();
            return;
        }
        _rulerHasStart = false;
        _rulerPinned = false;
        SelectTool(new PaletteItem
        {
            Id = "ruler",
            Label = "Distance & Bearing Ruler",
            Kind = ToolKind.Ruler,
            AccentColor = S.RouteCyan,
        });
        EmitStatus("RULER: Click point A, then move mouse to measure distance (m / nm), bearing, and elevation delta.");
    }

    private void HandleRulerClick(Vector3 hit, Vector2 screenPos)
    {
        if (!_rulerHasStart || _rulerPinned)
        {
            _rulerStartWorld = hit;
            _rulerHasStart = true;
            _rulerPinned = false;
            UpdateRulerPreview(hit, screenPos);
            EmitStatus("Ruler origin set · Move mouse and Left-click to pin measurement (Right-click to exit).");
        }
        else
        {
            _rulerPinned = true;
            UpdateRulerPreview(hit, screenPos);
            Vector2 d2 = new(hit.X - _rulerStartWorld.X, hit.Z - _rulerStartWorld.Z);
            float distM = d2.Length();
            float brg = Mathf.PosMod(Mathf.RadToDeg(Mathf.Atan2(d2.X, -d2.Y)), 360f);
            float dAlt = hit.Y - _rulerStartWorld.Y;
            EmitStatus($"Measured: {distM:0} m ({distM / 1852f:0.00} nm) · BRG {brg:000}° · ΔALT {(dAlt >= 0 ? "+" : "")}{dAlt:0.#} m");
        }
    }

    private void UpdateRulerPreview(Vector3 endWorld, Vector2 screenPos)
    {
        if (!_rulerHasStart)
        {
            ClearGhostChildren();
            ShowTooltip("RULER · CLICK START POINT", S.RouteCyan);
            PositionTooltipNear(screenPos);
            return;
        }

        EnsureGhostRoot();
        if (_ghostRoot == null) return;
        ClearGhostChildren();
        _ghostLoadedAsset = "";

        Func<Vector2, float> heightAt = Terrain?.Gen != null ? Terrain.HeightAt : TerrainWorld.SampleGroundHeight;
        Vector2 a = new(_rulerStartWorld.X, _rulerStartWorld.Z);
        Vector2 b = new(endWorld.X, endWorld.Z);
        float distM = a.DistanceTo(b);
        float brg = distM > 0.5f ? Mathf.PosMod(Mathf.RadToDeg(Mathf.Atan2(b.X - a.X, -(b.Y - a.Y))), 360f) : 0f;
        float dAlt = endWorld.Y - _rulerStartWorld.Y;

        if (distM >= 1f)
        {
            var st = new SurfaceTool();
            st.Begin(Mesh.PrimitiveType.Triangles);
            int segs = Math.Clamp((int)MathF.Ceiling(distM / 10f), 1, 64);
            Vector2 dir = (b - a) / distM;
            Vector2 right = new Vector2(-dir.Y, dir.X) * Mathf.Clamp(distM * 0.004f, 0.55f, 2.2f);
            for (int i = 0; i < segs; i++)
            {
                Vector2 p0 = a.Lerp(b, i / (float)segs);
                Vector2 p1 = a.Lerp(b, (i + 1) / (float)segs);
                Vector3 v0L = new(p0.X - right.X, MathF.Max(heightAt(p0 - right), 0f) + 0.55f, p0.Y - right.Y);
                Vector3 v0R = new(p0.X + right.X, MathF.Max(heightAt(p0 + right), 0f) + 0.55f, p0.Y + right.Y);
                Vector3 v1L = new(p1.X - right.X, MathF.Max(heightAt(p1 - right), 0f) + 0.55f, p1.Y - right.Y);
                Vector3 v1R = new(p1.X + right.X, MathF.Max(heightAt(p1 + right), 0f) + 0.55f, p1.Y + right.Y);
                st.AddVertex(v0L); st.AddVertex(v0R); st.AddVertex(v1R);
                st.AddVertex(v0L); st.AddVertex(v1R); st.AddVertex(v1L);
            }
            var mat = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.20f, 0.95f, 1.0f, 0.95f),
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled,
                NoDepthTest = true,
                RenderPriority = 14,
            };
            _ghostRoot.AddChild(new MeshInstance3D { Name = "RulerLine", Mesh = st.Commit(), MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        }

        var rStart = TerrainBrushEngine.BuildBrushCursor(a, 3.5f, 0.9f, heightAt, S.HealthGood);
        var rEnd = TerrainBrushEngine.BuildBrushCursor(b, 3.5f, 0.9f, heightAt, S.RouteCyan);
        if (rStart != null) _ghostRoot.AddChild(rStart);
        if (rEnd != null) _ghostRoot.AddChild(rEnd);

        string pinTag = _rulerPinned ? " · PINNED (CLICK FOR NEW)" : "";
        ShowTooltip($"{distM:0} m ({distM / 1852f:0.00} nm) · BRG {brg:000}° · ΔALT {(dAlt >= 0 ? "+" : "")}{dAlt:0.#} m{pinTag}", S.RouteCyan);
        PositionTooltipNear(screenPos);
    }

    // =========================================================================
    // Phase 2 Tactical & Hydrographic Overlays (Bathymetry, Contours, Radar LOS)
    // =========================================================================

    private NavalWargame.Water.Ocean FindOceanNode()
    {
        Node parent = Terrain?.GetParent() ?? GetTree()?.CurrentScene;
        if (parent == null) return null;
        foreach (Node ch in parent.GetChildren())
            if (ch is NavalWargame.Water.Ocean oc) return oc;
        return null;
    }

    private void ToggleBathymetryOverlay()
    {
        BathymetryOverlayEnabled = !BathymetryOverlayEnabled;
        var oc = FindOceanNode();
        oc?.Material?.SetShaderParameter("bathymetry_overlay", BathymetryOverlayEnabled ? 1 : 0);
        RefreshOverlayLegend();
        RefreshToolbarState();
        EmitStatus(BathymetryOverlayEnabled
            ? "Bathymetry Depth Overlay ON: Red <5m shoals · Amber 5-12m amphib · Cyan 12-25m DDG · Navy >25m deep."
            : "Bathymetry Depth Overlay OFF.");
    }

    private void ToggleContourOverlay()
    {
        ContourOverlayEnabled = !ContourOverlayEnabled;
        Terrain?.Material?.SetShaderParameter("editor_overlay", ContourOverlayEnabled ? 1 : 0);
        RefreshOverlayLegend();
        RefreshToolbarState();
        EmitStatus(ContourOverlayEnabled
            ? "Topographic Contour & Slope Overlay ON: 20m/100m contours · Green <18° · Amber 18-32° · Red >32°."
            : "Topographic Contour & Slope Overlay OFF.");
    }

    private void ToggleLosPreviewTool()
    {
        if (ActiveTool?.Kind == ToolKind.LosPreview)
        {
            ClearLosOverlay();
            DropTool();
            RefreshOverlayLegend();
            return;
        }
        SelectTool(new PaletteItem
        {
            Id = "los_preview",
            Label = "Radar LOS Preview",
            Kind = ToolKind.LosPreview,
            AccentColor = S.HealthGood,
        });
        EmitStatus("RADAR LOS: Click any radar site, SAM battery, or mountain peak to project 360° terrain-masked coverage.");
    }

    private void ProjectRadarLosAt(Vector3 hit)
    {
        ClearLosOverlay();
        Node world = Terrain?.GetParent() ?? GetTree()?.CurrentScene;
        if (world == null) return;

        Func<Vector2, float> heightAt = Terrain?.Gen != null ? Terrain.HeightAt : TerrainWorld.SampleGroundHeight;
        Vector2 origin2 = new(hit.X, hit.Z);
        float mastH = 18f;
        float rangeM = 4500f;

        // If clicking near a placed radar/tower building, match its realistic mast height!
        foreach (var b in Layout.Buildings)
        {
            if (b == null) continue;
            if (new Vector2(b.Position.X, b.Position.Z).DistanceTo(origin2) <= 28f)
            {
                string id = IslandAssetCatalog.Resolve(b.AssetPath).Id;
                if (id.Contains("radome_tower_tall", StringComparison.OrdinalIgnoreCase)) { mastH = 34f; rangeM = 6000f; origin2 = new(b.Position.X, b.Position.Z); break; }
                if (id.Contains("radome", StringComparison.OrdinalIgnoreCase) || id.Contains("atc", StringComparison.OrdinalIgnoreCase)) { mastH = 24f; rangeM = 5500f; origin2 = new(b.Position.X, b.Position.Z); break; }
            }
        }

        _losOverlayNode = TacticalOverlayBuilder.BuildRadarLosFan(origin2, mastH, rangeM, heightAt);
        world.AddChild(_losOverlayNode);
        RefreshOverlayLegend();
        RefreshToolbarState();
        EmitStatus($"Projected {rangeM / 1000f:0.#} km Radar LOS from ({origin2.X:0}, {origin2.Y:0}) · Mast +{mastH:0} m (Green=Clear, Red=Terrain Shadow).");
    }

    private void ClearLosOverlay()
    {
        if (_losOverlayNode != null && GodotObject.IsInstanceValid(_losOverlayNode))
        {
            _losOverlayNode.GetParent()?.RemoveChild(_losOverlayNode);
            _losOverlayNode.QueueFree();
        }
        _losOverlayNode = null;
    }

    private void ClearAllOverlays()
    {
        if (BathymetryOverlayEnabled)
        {
            BathymetryOverlayEnabled = false;
            FindOceanNode()?.Material?.SetShaderParameter("bathymetry_overlay", 0);
        }
        if (ContourOverlayEnabled)
        {
            ContourOverlayEnabled = false;
            Terrain?.Material?.SetShaderParameter("editor_overlay", 0);
        }
        ClearLosOverlay();
    }

    private void RefreshOverlayLegend()
    {
        if (_overlayLegendLbl == null) return;
        var parts = new List<string>();
        if (BathymetryOverlayEnabled) parts.Add("DEPTH: <5m Red | 5-12m Amb | 12-25m Cyn | >25m Deep");
        if (ContourOverlayEnabled) parts.Add("SLOPE: <18° Grn | 18-32° Amb | >32° Red (20m/100m)");
        if (_losOverlayNode != null && GodotObject.IsInstanceValid(_losOverlayNode)) parts.Add("LOS: Grn=Clear | Red=Shadow");
        _overlayLegendLbl.Text = string.Join("  ·  ", parts);
        _overlayLegendLbl.Visible = parts.Count > 0;
    }

    // =========================================================================
    // Phase 3: Blank Ocean Start, Time-of-Day/Weather Preview & Map Validator
    // =========================================================================

    private void RequestBlankOceanStart()
    {
        ConfirmDestructiveAction(
            "START FROM BLANK OCEAN",
            "Clear all islands, trees, and buildings to open deep ocean so you can sculpt custom islands from scratch?",
            () =>
            {
                if (Terrain == null || !GodotObject.IsInstanceValid(Terrain)) return;
                ResetLayout(Terrain.Gen?.Seed ?? 11, "custom_archipelago");
                Layout.BlankOceanStart = true;
                Layout.ReplaceAllProceduralSites = true;
                Terrain.ApplyBlankOcean(-38f);
                ApplyLayoutLive(skipTerrainRegrade: true);
                SelectTab(PaletteTab.Terrain);
                SelectToolById("ter_raise");
                SetBrushRadius(110f);
                EmitStatus("Blank Ocean Canvas ready! Hold Shift+LMB with RAISE to sculpt your first island.");
            });
    }

    private void ToggleEnvPreviewPopup()
    {
        if (_envPreviewPopup == null)
        {
            _envPreviewPopup = new PanelContainer
            {
                Name = "EnvPreviewPopup",
                MouseFilter = MouseFilterEnum.Stop,
                ZIndex = 75,
            };
            _envPreviewPopup.SetAnchorsAndOffsetsPreset(LayoutPreset.TopRight);
            _envPreviewPopup.OffsetLeft = -320;
            _envPreviewPopup.OffsetRight = -12;
            _envPreviewPopup.OffsetTop = 112;
            _envPreviewPopup.OffsetBottom = 310;
            _envPreviewPopup.AddThemeStyleboxOverride("panel", S.PanelBox(S.Friendly, S.PanelBgDeep, 6, 12));

            var col = new VBoxContainer();
            col.AddThemeConstantOverride("separation", 6);
            _envPreviewPopup.AddChild(col);

            var hdr = new HBoxContainer();
            var title = S.MakeLabel("SKY & WEATHER PREVIEW", 12, S.Friendly);
            title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            hdr.AddChild(title);
            var closeBtn = S.MakeButton("×", S.TextMuted);
            closeBtn.CustomMinimumSize = new Vector2(24, 22);
            closeBtn.Pressed += () => _envPreviewPopup.Visible = false;
            hdr.AddChild(closeBtn);
            col.AddChild(hdr);

            // Quick Time-of-Day presets
            var preRow = new HBoxContainer();
            preRow.AddThemeConstantOverride("separation", 4);
            foreach (var (lbl, hr) in new[] { ("DAWN", 6.2f), ("NOON", 12.5f), ("DUSK", 18.4f), ("NIGHT", 22.5f) })
            {
                float hVal = hr;
                var b = S.MakeButton(lbl, S.RouteCyan);
                b.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                b.CustomMinimumSize = new Vector2(0, 22);
                b.AddThemeFontSizeOverride("font_size", 10);
                b.Pressed += () => { _sliderTimeOfDay.Value = hVal; };
                preRow.AddChild(b);
            }
            col.AddChild(preRow);

            _lblTimeOfDay = S.MakeLabel("TIME OF DAY: 12:30 (NOON)", 10, S.TextPrimary);
            col.AddChild(_lblTimeOfDay);
            _sliderTimeOfDay = new HSlider { MinValue = 0, MaxValue = 24, Step = 0.25, Value = 12.5, CustomMinimumSize = new Vector2(0, 14) };
            _sliderTimeOfDay.ValueChanged += v => ApplyEnvTimeOfDay((float)v);
            col.AddChild(_sliderTimeOfDay);

            _lblFogDensity = S.MakeLabel("FOG DENSITY: CLEAR (15%)", 10, S.TextPrimary);
            col.AddChild(_lblFogDensity);
            _sliderFogDensity = new HSlider { MinValue = 0, MaxValue = 1, Step = 0.05, Value = 0.15, CustomMinimumSize = new Vector2(0, 14) };
            _sliderFogDensity.ValueChanged += v => ApplyEnvFog((float)v);
            col.AddChild(_sliderFogDensity);

            _lblSeaWind = S.MakeLabel("WIND / SEA STATE: 8 m/s", 10, S.TextPrimary);
            col.AddChild(_lblSeaWind);
            _sliderSeaWind = new HSlider { MinValue = 2, MaxValue = 22, Step = 1, Value = Wind.Speed, CustomMinimumSize = new Vector2(0, 14) };
            _sliderSeaWind.ValueChanged += v => ApplyEnvWind((float)v);
            col.AddChild(_sliderSeaWind);

            AddChild(_envPreviewPopup);
            _envPreviewPopup.Visible = true;
            return;
        }
        _envPreviewPopup.Visible = !_envPreviewPopup.Visible;
    }

    private void ApplyEnvTimeOfDay(float hour)
    {
        int hInt = (int)MathF.Floor(hour) % 24;
        int mInt = (int)MathF.Round((hour - MathF.Floor(hour)) * 60f) % 60;
        string tag = hour is >= 5.5f and < 8f ? "DAWN" : (hour is >= 8f and < 17f ? "DAY" : (hour is >= 17f and < 20f ? "DUSK" : "NIGHT"));
        if (_lblTimeOfDay != null) _lblTimeOfDay.Text = $"TIME OF DAY: {hInt:00}:{mInt:00} ({tag})";

        Node scene = Terrain?.GetParent() ?? GetTree()?.CurrentScene;
        if (scene == null) return;
        DirectionalLight3D sun = null;
        WorldEnvironment we = null;
        foreach (Node ch in scene.GetChildren())
        {
            if (ch is DirectionalLight3D dl) sun = dl;
            else if (ch is WorldEnvironment w) we = w;
        }

        // Map hour [0..24] to sun elevation angle (-12° at midnight -> +58° at noon)
        float phase = (hour - 6f) / 12f * MathF.PI;
        float elevDeg = MathF.Sin(phase) * 58f;
        float azimDeg = Mathf.Lerp(-75f, 75f, Mathf.Clamp((hour - 6f) / 12f, 0f, 1f));
        float dayK = Mathf.Clamp((elevDeg + 4f) / 28f, 0f, 1f);
        float goldenK = 1f - Mathf.Clamp(MathF.Abs(elevDeg - 6f) / 16f, 0f, 1f);

        if (sun != null)
        {
            sun.RotationDegrees = new Vector3(-MathF.Max(elevDeg, 4f), azimDeg, 0f);
            sun.LightEnergy = Mathf.Lerp(0.14f, 1.55f, dayK);
            Color noonCol = new(1.0f, 0.97f, 0.92f);
            Color goldCol = new(1.0f, 0.62f, 0.34f);
            Color nightCol = new(0.28f, 0.38f, 0.62f);
            sun.LightColor = dayK < 0.15f ? nightCol : noonCol.Lerp(goldCol, goldenK * 0.85f);
        }
        if (we?.Environment != null)
        {
            we.Environment.AmbientLightEnergy = Mathf.Lerp(0.18f, 0.72f, dayK);
            we.Environment.FogLightColor = new Color(0.12f, 0.16f, 0.24f).Lerp(new Color(0.62f, 0.74f, 0.86f), dayK).Lerp(new Color(0.82f, 0.56f, 0.38f), goldenK * 0.45f);
        }
    }

    private void ApplyEnvFog(float density01)
    {
        string tag = density01 < 0.25f ? "CLEAR" : (density01 < 0.6f ? "HAZY" : "HEAVY SEA FOG");
        if (_lblFogDensity != null) _lblFogDensity.Text = $"FOG DENSITY: {tag} ({density01 * 100f:0}%)";
        Node scene = Terrain?.GetParent() ?? GetTree()?.CurrentScene;
        if (scene == null) return;
        foreach (Node ch in scene.GetChildren())
        {
            if (ch is WorldEnvironment we && we.Environment != null)
            {
                we.Environment.FogEnabled = density01 > 0.01f;
                we.Environment.FogDensity = Mathf.Lerp(0.000005f, 0.00038f, density01 * density01);
                break;
            }
        }
    }

    private void ApplyEnvWind(float windMs)
    {
        if (_lblSeaWind != null) _lblSeaWind.Text = $"WIND / SEA STATE: {windMs:0} m/s";
        Wind.Speed = windMs;
        Terrain?.Forest?.ApplyWind();
        var oc = FindOceanNode();
        if (oc != null)
            oc.Fft.WindSpeed = windMs;
    }

    private void OpenMapReadinessCheck()
    {
        if (_validatePopup == null)
        {
            _validatePopup = new PanelContainer
            {
                Name = "MapReadinessPopup",
                MouseFilter = MouseFilterEnum.Stop,
                ZIndex = 88,
            };
            _validatePopup.SetAnchorsAndOffsetsPreset(LayoutPreset.Center);
            _validatePopup.CustomMinimumSize = new Vector2(480, 340);
            _validatePopup.AddThemeStyleboxOverride("panel", S.PanelBox(S.HealthGood, S.PanelBgDeep, 6, 14));

            var col = new VBoxContainer();
            col.AddThemeConstantOverride("separation", 8);
            _validatePopup.AddChild(col);

            var hdr = new HBoxContainer();
            var t = S.MakeLabel("MAP READINESS VALIDATOR", 13, S.HealthGood);
            t.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            hdr.AddChild(t);
            var close = S.MakeButton("CLOSE", S.TextMuted);
            close.Pressed += () => _validatePopup.Visible = false;
            hdr.AddChild(close);
            col.AddChild(hdr);
            col.AddChild(S.MakeDivider());

            var scroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
            _validateListBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            _validateListBox.AddThemeConstantOverride("separation", 6);
            scroll.AddChild(_validateListBox);
            col.AddChild(scroll);
            AddChild(_validatePopup);
        }

        for (int i = _validateListBox.GetChildCount() - 1; i >= 0; i--)
            _validateListBox.GetChild(i).QueueFree();

        Func<Vector2, float> heightAt = Terrain?.Gen != null ? Terrain.HeightAt : TerrainWorld.SampleGroundHeight;
        var issues = new List<(string Severity, string Message, Vector3? FocusPos)>();

        // 1. Check land buildings for submersion or severe slope
        int submerged = 0, steep = 0;
        foreach (var b in Layout.Buildings)
        {
            if (b == null) continue;
            var entry = IslandAssetCatalog.Resolve(b.AssetPath);
            if (entry.Domain != PlacementDomain.Land) continue;
            Vector2 p2 = new(b.Position.X, b.Position.Z);
            float gh = heightAt(p2);
            if (gh < 0.4f)
            {
                submerged++;
                issues.Add(("FAIL", $"Submerged building: {entry.DisplayName} at ({p2.X:0}, {p2.Y:0}) is underwater ({gh:0.#} m).", new Vector3(p2.X, 0f, p2.Y)));
                continue;
            }
            float h1 = heightAt(p2 + new Vector2(entry.HalfExtents.X, 0));
            float h2 = heightAt(p2 - new Vector2(entry.HalfExtents.X, 0));
            if (MathF.Abs(h1 - h2) > MathF.Max(5.5f, entry.FootprintSize.X * 0.30f))
            {
                steep++;
                issues.Add(("WARN", $"Steep foundation: {entry.DisplayName} sits on a steep grade (Δ{MathF.Abs(h1 - h2):0.#} m).", new Vector3(p2.X, gh, p2.Y)));
            }
        }

        // 2. Check Pier / Quay depth for naval ship draft (>= 7 m recommended for frigates/DDGs)
        foreach (var net in Layout.Networks)
        {
            if (net == null || net.Points == null || net.Points.Count < 2) continue;
            if (net.Kind == NetworkKind.PierQuay)
            {
                Vector3 tip = net.Points[^1];
                float depth = -heightAt(new Vector2(tip.X, tip.Z));
                if (depth < 7.0f)
                    issues.Add(("WARN", $"Shallow pier tip ({depth:0.#} m): Frigates/DDGs need ≥ 7 m draft. Lower seabed with LOWER brush.", new Vector3(tip.X, 0f, tip.Z)));
            }
            else if (net.Kind == NetworkKind.Runway)
            {
                float len = 0f;
                for (int i = 0; i < net.Points.Count - 1; i++)
                    len += new Vector2(net.Points[i].X, net.Points[i].Z).DistanceTo(new Vector2(net.Points[i + 1].X, net.Points[i + 1].Z));
                if (len < 420f)
                {
                    Vector3 mid = net.Points[0];
                    issues.Add(("WARN", $"Short runway ({len:0} m): Jet fighters require ≥ 450 m runway length.", mid));
                }
            }
        }

        // 3. Check unlinked power substations / pylons if power infrastructure exists
        int isolatedPower = 0;
        foreach (var b in Layout.Buildings)
        {
            if (b == null) continue;
            string id = IslandAssetCatalog.Resolve(b.AssetPath).Id;
            if (BuildingCard.IsPowerAssetId(id) && CountPowerLinksAt(b.Position) == 0)
            {
                isolatedPower++;
                if (isolatedPower <= 4)
                    issues.Add(("INFO", $"Disconnected power node: {IslandAssetCatalog.Resolve(b.AssetPath).DisplayName} has 0 overhead wires.", b.Position));
            }
        }

        if (issues.Count == 0)
        {
            var okLbl = S.MakeLabel("ALL CHECKS PASSED · Map is clean and gameplay-ready!", 12, S.HealthGood);
            _validateListBox.AddChild(okLbl);
        }
        else
        {
            foreach (var (sev, msg, pos) in issues)
            {
                var row = new HBoxContainer();
                row.AddThemeConstantOverride("separation", 8);
                Color c = sev == "FAIL" ? S.Hostile : (sev == "WARN" ? S.Unknown : S.RouteCyan);
                var badge = S.MakeLabel($"[{sev}]", 10, c);
                badge.CustomMinimumSize = new Vector2(46, 0);
                var lbl = S.MakeLabel(msg, 10, S.TextPrimary);
                lbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                lbl.AutowrapMode = TextServer.AutowrapMode.Word;
                row.AddChild(badge);
                row.AddChild(lbl);
                if (pos.HasValue)
                {
                    Vector3 target = pos.Value;
                    var jump = S.MakeButton("JUMP", S.RouteCyan);
                    jump.CustomMinimumSize = new Vector2(54, 24);
                    jump.AddThemeFontSizeOverride("font_size", 10);
                    jump.Pressed += () =>
                    {
                        if (Camera?.GetParent() is NavalWargame.CameraRig.RtsCamera rts)
                            rts.SetView(target, Mathf.RadToDeg(rts.Yaw), 320f);
                        _validatePopup.Visible = false;
                    };
                    row.AddChild(jump);
                }
                _validateListBox.AddChild(row);
            }
        }

        _validatePopup.Visible = true;
    }

    /// <summary>Positions the live 3D green/red ghost preview at <paramref name="worldPos"/> (for cursor &amp; capture look checks).</summary>
    public void SetGhostPreviewAt(Vector3 worldPos, float? yawDegOverride = null)
    {
        if (ActiveTool == null || ActiveTool.Kind is ToolKind.None or ToolKind.Bulldoze)
        {
            ClearGhostNodes();
            return;
        }

        if (yawDegOverride.HasValue)
            GhostYawDeg = SnapEngine.NormalizeYawDeg(yawDegOverride.Value);

        Func<Vector2, float> heightAt = Terrain?.Gen != null ? Terrain.HeightAt : TerrainWorld.SampleGroundHeight;
        string assetPath = ActiveTool.Kind == ToolKind.MoveBuilding && _movingBuilding != null
            ? _movingBuilding.AssetPath
            : ResolvePreviewAssetPath(ActiveTool);
        var entry = IslandAssetCatalog.Resolve(assetPath);
        IReadOnlyList<PlacedBuildingSpec> others = ActiveTool.Kind == ToolKind.MoveBuilding && _movingBuilding != null
            ? Layout.Buildings.Where(x => x != null && x.Id != _movingBuilding.Id).ToList()
            : Layout.Buildings;
        var check = SnapEngine.ValidatePlacement(entry, worldPos, GhostYawDeg, heightAt, others, BuildSnapOptions());

        _lastGhostValid = check.valid;
        _lastGhostReason = check.reason;
        _lastCursorWorld = check.snappedPos;
        _hasCursorWorld = true;

        UpdateSingleGhostMesh(assetPath, check.snappedPos, check.snappedYawDeg, check.valid);
        if (!check.valid)
            ShowTooltip(check.reason, S.Hostile);
        else
            HideTooltip();
    }

    /// <summary>Generates and caches an 80x80 preview texture for <paramref name="assetPath"/> via the offscreen SubViewport.</summary>
    public async Task<Texture2D> GetOrGenerateThumbnailAsync(string assetPath, Color accent)
    {
        if (string.IsNullOrWhiteSpace(assetPath))
            return BuildFallbackThumbnail("ITEM", accent);

        if (_thumbCache.TryGetValue(assetPath, out var cached) && cached != null)
            return cached;

        bool headless = string.Equals(DisplayServer.GetName(), "headless", StringComparison.OrdinalIgnoreCase);
        if (!headless && _thumbViewport != null && GodotObject.IsInstanceValid(_thumbViewport) && ResourceLoader.Exists(assetPath))
        {
            var tex = await RenderGltfThumbnailAsync(assetPath);
            if (tex != null)
            {
                _thumbCache[assetPath] = tex;
                return tex;
            }
        }

        var fallback = BuildFallbackThumbnail(IslandAssetCatalog.Resolve(assetPath).Id, accent);
        _thumbCache[assetPath] = fallback;
        return fallback;
    }

    /// <summary>Ensures every visible card in the active tab has a cached 80x80 texture (headless-safe).</summary>
    public async Task EnsureVisibleThumbnailsAsync()
    {
        if (!IsInsideTree() || !IsVisibleInTree()) return;
        int myVer = _thumbGenVersion;

        if (_thumbGenRunning)
        {
            int guard = 0;
            while (_thumbGenRunning && myVer == _thumbGenVersion && guard++ < 120)
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (myVer != _thumbGenVersion) return;
        }

        _thumbGenRunning = true;
        try
        {
            foreach (var kv in _cardThumbRects.ToArray())
            {
                if (myVer != _thumbGenVersion || !IsInsideTree()) break;
                if (!GodotObject.IsInstanceValid(kv.Value)) continue;
                var item = _items.FirstOrDefault(i => i.Id == kv.Key);
                if (item == null) continue;
                string path = ResolvePreviewAssetPath(item);
                if (string.IsNullOrWhiteSpace(path)) continue;
                var tex = await GetOrGenerateThumbnailAsync(path, item.AccentColor);
                if (myVer != _thumbGenVersion) break;
                if (GodotObject.IsInstanceValid(kv.Value) && tex != null)
                    kv.Value.Texture = tex;
            }
        }
        finally
        {
            _thumbGenRunning = false;
        }
    }

    public void PerformUndo()
    {
        if (!UndoStack.Undo(Layout)) return;
        ApplyLayoutLive();
        EmitStatus($"Undo: {UndoStack.NextRedoDescription}");
    }

    public void PerformRedo()
    {
        if (!UndoStack.Redo(Layout)) return;
        ApplyLayoutLive();
        EmitStatus($"Redo: {UndoStack.NextUndoDescription}");
    }

    // =========================================================================
    // Input Handling (3D Viewport Ghost, Click-to-Place, Drag-to-Build, Hotkeys)
    // =========================================================================

    public override void _Input(InputEvent @event)
    {
        if (!Visible || !IsVisibleInTree()) return;

        // Keep Map Seed SpinBox from hijacking WASD camera controls:
        // release focus whenever the user presses Escape or clicks outside the SpinBox.
        if (_seedSpin != null && GodotObject.IsInstanceValid(_seedSpin))
        {
            var le = _seedSpin.GetLineEdit();
            if (le != null && le.HasFocus())
            {
                if (@event is InputEventKey ek && ek.Pressed && ek.Keycode == Key.Escape)
                {
                    ReleaseSeedSpinFocus();
                    GetViewport().SetInputAsHandled();
                    return;
                }
                if (@event is InputEventMouseButton emb && emb.Pressed)
                {
                    if (!_seedSpin.GetGlobalRect().HasPoint(emb.Position))
                        ReleaseSeedSpinFocus();
                }
            }
        }

        if (ActiveTool == null || ActiveTool.Kind == ToolKind.None) return;
        if (GetViewport()?.GuiGetFocusOwner() is LineEdit or TextEdit) return;

        // C key: toggle Straight <-> Curved placement mode for connectable networks
        if (@event is InputEventKey cKey && cKey.Pressed && !cKey.Echo
            && cKey.Keycode == Key.C && !cKey.CtrlPressed && !cKey.AltPressed
            && ActiveTool.Kind == ToolKind.Network && SupportsCurve(ActiveTool.NetworkKind))
        {
            ToggleCurveMode();
            if (_hasCursorWorld && _chainState != NetworkChainState.Idle)
                UpdateNetworkDragGhost(_lastCursorWorld, _lastMouseScreenPos);
            GetViewport().SetInputAsHandled();
            return;
        }

        // F key: flip non-symmetrical side (Breakwater / QuayWall) or flip asset 180°
        if (@event is InputEventKey fKey && fKey.Pressed && !fKey.Echo
            && fKey.Keycode == Key.F && !fKey.CtrlPressed && !fKey.AltPressed)
        {
            ToggleFlipSide();
            if (ActiveTool.Kind == ToolKind.Network && _hasCursorWorld && _chainState != NetworkChainState.Idle)
                UpdateNetworkDragGhost(_lastCursorWorld, _lastMouseScreenPos);
            else if (ActiveTool.Kind is ToolKind.Asset or ToolKind.Stamp)
            {
                GhostYawDeg = SnapEngine.NormalizeYawDeg(GhostYawDeg + 180f);
                if (_hasCursorWorld) SetGhostPreviewAt(_lastCursorWorld, GhostYawDeg);
            }
            GetViewport().SetInputAsHandled();
            return;
        }

        if (ActiveTool.Kind == ToolKind.TerrainBrush)
        {
            if (@event is InputEventMouseButton tmb && tmb.Pressed && tmb.ShiftPressed
                && (tmb.ButtonIndex == MouseButton.WheelUp || tmb.ButtonIndex == MouseButton.WheelDown))
            {
                float nextR = Mathf.Clamp(BrushRadiusM + (tmb.ButtonIndex == MouseButton.WheelUp ? 4f : -4f), 8f, 160f);
                SetBrushRadius(nextR);
                if (_hasCursorWorld) UpdateTerrainBrushCursor(_lastCursorWorld, tmb.Position);
                GetViewport().SetInputAsHandled();
                return;
            }
            if (@event is InputEventKey tkey && tkey.Pressed && !tkey.CtrlPressed && !tkey.AltPressed
                && (tkey.Keycode == Key.Bracketleft || tkey.Keycode == Key.Bracketright))
            {
                float nextR = Mathf.Clamp(BrushRadiusM + (tkey.Keycode == Key.Bracketright ? 6f : -6f), 8f, 160f);
                SetBrushRadius(nextR);
                if (_hasCursorWorld) UpdateTerrainBrushCursor(_lastCursorWorld, _lastMouseScreenPos);
                GetViewport().SetInputAsHandled();
                return;
            }
            return;
        }

        if (ActiveTool.Kind is not (ToolKind.Asset or ToolKind.Stamp or ToolKind.SurfacePad or ToolKind.MoveBuilding)) return;

        // Shift + Mouse Wheel Up/Down: smooth CCW / CW rotation without zooming the camera
        if (@event is InputEventMouseButton mb && mb.Pressed && mb.ShiftPressed
            && (mb.ButtonIndex == MouseButton.WheelUp || mb.ButtonIndex == MouseButton.WheelDown))
        {
            _freeRotateActive = true;
            float delta = mb.ButtonIndex == MouseButton.WheelUp ? 4f : -4f;
            GhostYawDeg = SnapEngine.NormalizeYawDeg(GhostYawDeg + delta);
            if (_hasCursorWorld)
            {
                if (ActiveTool.Kind == ToolKind.SurfacePad) UpdateSurfacePadGhost(_lastCursorWorld, mb.Position);
                else SetGhostPreviewAt(_lastCursorWorld, GhostYawDeg);
            }
            ShowTooltip($"YAW {GhostYawDeg:000}° · SMOOTH", S.RouteCyan);
            PositionTooltipNear(mb.Position);
            GetViewport().SetInputAsHandled();
            return;
        }

        // R (CW 15°) / Shift+R (CCW 15°) discrete rotation
        if (@event is InputEventKey key && key.Pressed && !key.Echo
            && key.Keycode == Key.R && !key.CtrlPressed && !key.AltPressed)
        {
            _freeRotateActive = false;
            float step = AngleSnapStepDeg > 0f ? AngleSnapStepDeg : 15f;
            float next = key.ShiftPressed ? GhostYawDeg + step : GhostYawDeg - step;
            GhostYawDeg = SnapEngine.NormalizeYawDeg(MathF.Round(next / step) * step);
            if (_hasCursorWorld)
            {
                if (ActiveTool.Kind == ToolKind.SurfacePad) UpdateSurfacePadGhost(_lastCursorWorld, _lastMouseScreenPos);
                else SetGhostPreviewAt(_lastCursorWorld, GhostYawDeg);
            }
            ShowTooltip($"YAW {GhostYawDeg:000}° ({step:0}°)", S.RouteCyan);
            GetViewport().SetInputAsHandled();
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!Visible || !IsVisibleInTree()) return;

        if (@event is InputEventKey key && key.Pressed && !key.Echo)
        {
            if (GetViewport()?.GuiGetFocusOwner() is LineEdit or TextEdit) return;
            if (key.CtrlPressed && key.Keycode == Key.Z)
            {
                PerformUndo();
                GetViewport().SetInputAsHandled();
                return;
            }
            if (key.CtrlPressed && key.Keycode == Key.Y)
            {
                PerformRedo();
                GetViewport().SetInputAsHandled();
                return;
            }
            if (key.Keycode == Key.Escape)
            {
                DropTool();
                GetViewport().SetInputAsHandled();
                return;
            }
            if (key.Keycode == Key.U && !key.CtrlPressed && !key.AltPressed)
            {
                ToggleRulerTool();
                GetViewport().SetInputAsHandled();
                return;
            }
            if (key.Keycode == Key.I && !key.CtrlPressed && !key.AltPressed)
            {
                SelectTool(new PaletteItem { Id = "eyedropper", Label = "Eyedropper", Kind = ToolKind.Eyedropper, AccentColor = S.RouteCyan });
                EmitStatus("EYEDROPPER: Click any building, surface pad, or road to copy its tool & rotation (or Alt+Click anytime).");
                GetViewport().SetInputAsHandled();
                return;
            }
            if (key.Keycode == Key.M && !key.CtrlPressed && !key.AltPressed && BuildingCard?.Visible == true && BuildingCard.SelectedBuilding != null)
            {
                BeginMoveBuilding(BuildingCard.SelectedBuilding);
                GetViewport().SetInputAsHandled();
                return;
            }
        }

        if (Camera == null || !GodotObject.IsInstanceValid(Camera)) return;

        if (@event is InputEventMouseMotion mm)
        {
            _lastMouseScreenPos = mm.Position;
            if (ActiveTool == null || ActiveTool.Kind == ToolKind.None) return;
            if (TryRaycastTerrain(mm.Position, out Vector3 hit))
            {
                _lastCursorWorld = hit;
                _hasCursorWorld = true;
                if (ActiveTool.Kind == ToolKind.Network)
                {
                    if (_chainState != NetworkChainState.Idle)
                        UpdateNetworkDragGhost(hit, mm.Position);
                    else
                    {
                        ShowTooltip($"CLICK TO START {ActiveTool.Label.ToUpperInvariant()} · {(CurvedMode && SupportsCurve(ActiveTool.NetworkKind) ? "CURVED (C)" : "STRAIGHT (C)")}", S.RouteCyan);
                        PositionTooltipNear(mm.Position);
                    }
                }
                else if (ActiveTool.Kind == ToolKind.SurfacePad)
                {
                    UpdateSurfacePadGhost(hit, mm.Position);
                }
                else if (ActiveTool.Kind == ToolKind.TerrainBrush)
                {
                    UpdateTerrainBrushCursor(hit, mm.Position);
                    if (_brushingTerrain)
                        ContinueTerrainBrushStroke(hit);
                }
                else if (ActiveTool.Kind == ToolKind.Bulldoze)
                {
                    UpdateBulldozeCursor(hit, mm.Position);
                    if (_draggingBulldoze)
                        DeleteAnythingInRadius(new Vector2(hit.X, hit.Z), MathF.Max(BrushRadiusM * 0.5f, 14f));
                }
                else if (ActiveTool.Kind == ToolKind.StampSelect)
                {
                    if (_saveStampPopup == null || !_saveStampPopup.Visible)
                        UpdateStampSelectPreview(hit, mm.Position);
                }
                else if (ActiveTool.Kind == ToolKind.MoveBuilding)
                {
                    SetGhostPreviewAt(hit);
                    PositionTooltipNear(mm.Position);
                }
                else if (ActiveTool.Kind == ToolKind.Eyedropper)
                {
                    ShowTooltip("EYEDROPPER · CLICK ANY BUILDING, PAD, OR ROAD TO SAMPLE", S.RouteCyan);
                    PositionTooltipNear(mm.Position);
                }
                else if (ActiveTool.Kind == ToolKind.Ruler)
                {
                    if (!_rulerPinned)
                        UpdateRulerPreview(hit, mm.Position);
                }
                else if (ActiveTool.Kind == ToolKind.LosPreview)
                {
                    ShowTooltip("RADAR LOS · CLICK ANY PEAK, RADAR, OR SAM SITE TO PROJECT 360° COVERAGE", S.HealthGood);
                    PositionTooltipNear(mm.Position);
                }
                else if (ActiveTool.Kind is ToolKind.Asset or ToolKind.Stamp)
                {
                    SetGhostPreviewAt(hit);
                    PositionTooltipNear(mm.Position);
                }
            }
        }
        else if (@event is InputEventMouseButton mb)
        {
            if (mb.ButtonIndex == MouseButton.Right && mb.Pressed)
            {
                if (_chainState == NetworkChainState.HasControl)
                {
                    _chainState = NetworkChainState.HasStart;
                    if (_hasCursorWorld) UpdateNetworkDragGhost(_lastCursorWorld, mb.Position);
                }
                else if (_chainState == NetworkChainState.HasStart)
                {
                    _chainState = NetworkChainState.Idle;
                    _draggingNetwork = false;
                    ClearGhostNodes();
                    HideTooltip();
                    EmitStatus($"Chain ended · Click to start a new {ActiveTool?.Label ?? "network"} or Right-click again to cancel tool.");
                }
                else if (_placingSurfacePad)
                {
                    _placingSurfacePad = false;
                    ClearGhostNodes();
                    HideTooltip();
                    EmitStatus("Cancelled surface pad sizing.");
                }
                else
                {
                    DropTool();
                }
                GetViewport().SetInputAsHandled();
                return;
            }

            if (mb.ButtonIndex == MouseButton.Left && mb.Pressed)
            {
                if (!TryRaycastTerrain(mb.Position, out Vector3 hit)) return;

                // Alt + Left-Click anywhere acts as instant Eyedropper
                if (mb.AltPressed || ActiveTool?.Kind == ToolKind.Eyedropper)
                {
                    if (SampleEyedropperAt(hit))
                        GetViewport().SetInputAsHandled();
                    return;
                }

                if (ActiveTool == null || ActiveTool.Kind == ToolKind.None)
                {
                    if (InspectNearestAt(hit))
                        GetViewport().SetInputAsHandled();
                    return;
                }

                if (ActiveTool.Kind == ToolKind.Bulldoze)
                {
                    _draggingBulldoze = true;
                    BulldozeNearest(hit);
                    GetViewport().SetInputAsHandled();
                }
                else if (ActiveTool.Kind == ToolKind.Asset)
                {
                    SetGhostPreviewAt(hit);
                    if (_lastGhostValid)
                        PlaceAssetAt(ActiveTool.AssetPath, hit, GhostYawDeg);
                    else
                        EmitStatus($"Blocked: {_lastGhostReason}");
                    GetViewport().SetInputAsHandled();
                }
                else if (ActiveTool.Kind == ToolKind.Stamp)
                {
                    StampCompoundAt(ActiveTool.StampId, hit, GhostYawDeg);
                    GetViewport().SetInputAsHandled();
                }
                else if (ActiveTool.Kind == ToolKind.Network)
                {
                    HandleNetworkChainClick(hit, mb.Position);
                    GetViewport().SetInputAsHandled();
                }
                else if (ActiveTool.Kind == ToolKind.SurfacePad)
                {
                    HandleSurfacePadClick(hit, mb.Position);
                    GetViewport().SetInputAsHandled();
                }
                else if (ActiveTool.Kind == ToolKind.TerrainBrush)
                {
                    BeginTerrainBrushStroke(hit, mb.Position);
                    GetViewport().SetInputAsHandled();
                }
                else if (ActiveTool.Kind == ToolKind.StampSelect)
                {
                    HandleStampSelectClick(hit, mb.Position);
                    GetViewport().SetInputAsHandled();
                }
                else if (ActiveTool.Kind == ToolKind.MoveBuilding)
                {
                    CommitMoveBuildingAt(hit);
                    GetViewport().SetInputAsHandled();
                }
                else if (ActiveTool.Kind == ToolKind.Ruler)
                {
                    HandleRulerClick(hit, mb.Position);
                    GetViewport().SetInputAsHandled();
                }
                else if (ActiveTool.Kind == ToolKind.LosPreview)
                {
                    ProjectRadarLosAt(hit);
                    GetViewport().SetInputAsHandled();
                }
            }
            else if (mb.ButtonIndex == MouseButton.Left && !mb.Pressed)
            {
                if (_draggingBulldoze)
                {
                    _draggingBulldoze = false;
                    GetViewport().SetInputAsHandled();
                }
                else if (_brushingTerrain)
                {
                    if (TryRaycastTerrain(mb.Position, out Vector3 endHit))
                        EndTerrainBrushStroke(endHit);
                    else
                        EndTerrainBrushStroke(_lastCursorWorld);
                    GetViewport().SetInputAsHandled();
                }
            }
        }
    }

    private void HandleNetworkChainClick(Vector3 hit, Vector2 screenPos)
    {
        if (ActiveTool == null || ActiveTool.Kind != ToolKind.Network) return;
        Func<Vector2, float> heightAt = Terrain?.Gen != null ? Terrain.HeightAt : TerrainWorld.SampleGroundHeight;

        if (_chainState == NetworkChainState.Idle)
        {
            Vector3 startPt = hit;
            if (SnapEnabled)
            {
                var compiled = Layout.Networks.Count > 0 ? NetworkBuilder.CompileNetworks(Layout.Networks, heightAt) : null;
                var sockets = GetSocketsForKind(compiled, ActiveTool.NetworkKind);
                if (sockets != null && sockets.Count > 0)
                {
                    var snap = SnapEngine.SnapToNearestSocket(hit, sockets, NetworkBuilder.SocketSnapRadiusM);
                    if (snap.snapped) startPt = snap.snappedPos;
                }
            }
            _chainStartWorld = startPt;
            _dragStartWorld = startPt;
            _chainState = NetworkChainState.HasStart;
            UpdateNetworkDragGhost(hit, screenPos);
            EmitStatus(CurvedMode && SupportsCurve(ActiveTool.NetworkKind)
                ? $"Start set · Click curve bend point (Right-click to finish chain)."
                : $"Start set · Click next point to place & continue chaining (Right-click to finish chain).");
        }
        else if (_chainState == NetworkChainState.HasStart)
        {
            float dist = new Vector2(hit.X - _chainStartWorld.X, hit.Z - _chainStartWorld.Z).Length();
            if (dist < 4f) return;

            if (CurvedMode && SupportsCurve(ActiveTool.NetworkKind))
            {
                _chainControlWorld = hit;
                _chainState = NetworkChainState.HasControl;
                UpdateNetworkDragGhost(hit, screenPos);
                EmitStatus("Bend point set · Click end point to complete curve (Right-click to undo bend).");
            }
            else
            {
                bool freeLen = ActiveTool.NetworkKind is NetworkKind.PowerLine or NetworkKind.PerimeterFence
                    or NetworkKind.AsphaltRoad or NetworkKind.IslandRoad or NetworkKind.DirtRoad or NetworkKind.Taxiway;
                var drag = CommitNetworkDrag(
                    ActiveTool.NetworkKind,
                    _chainStartWorld,
                    hit,
                    null,
                    ActiveTool.NetworkUseHv,
                    ActiveTool.NetworkIsQuay,
                    ActiveTool.NetworkNoEndcap,
                    FlipSide,
                    freeLength: freeLen);
                // Automatically chain from the end of the segment just placed!
                _chainStartWorld = drag.SnappedEnd;
                _dragStartWorld = drag.SnappedEnd;
                _chainState = NetworkChainState.HasStart;
                UpdateNetworkDragGhost(hit, screenPos);
            }
        }
        else if (_chainState == NetworkChainState.HasControl)
        {
            float dist = new Vector2(hit.X - _chainStartWorld.X, hit.Z - _chainStartWorld.Z).Length();
            if (dist < 6f) return;

            var drag = CommitCurvedNetwork(
                ActiveTool.NetworkKind,
                _chainStartWorld,
                _chainControlWorld,
                hit,
                ActiveTool.NetworkUseHv,
                ActiveTool.NetworkIsQuay,
                ActiveTool.NetworkNoEndcap,
                FlipSide);
            // Automatically chain from the end of the curve just placed!
            _chainStartWorld = drag.SnappedEnd;
            _dragStartWorld = drag.SnappedEnd;
            _chainState = NetworkChainState.HasStart;
            UpdateNetworkDragGhost(hit, screenPos);
        }
    }

    private void HandleSurfacePadClick(Vector3 hit, Vector2 screenPos)
    {
        if (ActiveTool == null || ActiveTool.Kind != ToolKind.SurfacePad) return;
        if (!_placingSurfacePad)
        {
            _surfaceAnchorWorld = hit;
            _placingSurfacePad = true;
            UpdateSurfacePadGhost(hit, screenPos);
            EmitStatus($"Corner set · Move mouse to size {ActiveTool.Label}, R/Shift+Wheel to rotate, Left-click to place.");
            return;
        }

        var spec = BuildCandidateSurfacePad(hit);
        _placingSurfacePad = false;
        ClearGhostNodes();
        HideTooltip();

        Func<Vector2, float> heightAt = Terrain?.Gen != null ? Terrain.HeightAt : TerrainWorld.SampleGroundHeight;
        spec.TargetHeight = MathF.Max(heightAt(spec.Center), 1.2f);
        spec.Id = Layout.NextSurfacePadId();

        PadGrade padGrade = null;
        if (AutoFlattenEnabled)
        {
            padGrade = new PadGrade
            {
                Id = Layout.NextPadId(),
                Center = spec.Center,
                HalfExtents = new Vector2(spec.HalfExtents.X + 4f, spec.HalfExtents.Y + 4f),
                TargetHeight = spec.TargetHeight,
                BlendRadius = 12f,
                YawDeg = spec.YawDeg,
            };
        }

        UndoStack.Execute(new AddSurfacePadCommand(spec, padGrade), Layout);
        if (Terrain != null && GodotObject.IsInstanceValid(Terrain))
        {
            if (padGrade != null)
                TerrainGrader.ApplyPadToTerrainWorldIncremental(Terrain, padGrade);
            Terrain.ClearTreesInObb(spec.Center, spec.HalfExtents + new Vector2(2f, 2f), spec.YawDeg);
            ApplyLayoutLive(skipTerrainRegrade: true);
        }
        EmitStatus($"Placed {ActiveTool.Label} ({spec.HalfExtents.X * 2f:0}×{spec.HalfExtents.Y * 2f:0} m).");
    }

    private SurfacePadSpec BuildCandidateSurfacePad(Vector3 cursorWorld)
    {
        float yaw = GhostYawDeg;
        Vector2 center;
        Vector2 half;
        if (!_placingSurfacePad)
        {
            // Preview a default 24x24 m square centered under the cursor before first click
            center = new Vector2(cursorWorld.X, cursorWorld.Z);
            half = new Vector2(12f, 12f);
        }
        else
        {
            Vector2 a = new(_surfaceAnchorWorld.X, _surfaceAnchorWorld.Z);
            Vector2 b = new(cursorWorld.X, cursorWorld.Z);
            center = (a + b) * 0.5f;
            TerrainGrader.LocalAxesXZ(yaw, out Vector2 ax, out Vector2 az);
            Vector2 diff = b - a;
            float w = MathF.Max(MathF.Abs(diff.Dot(ax)), SurfacePadMeshBuilder.TileSizeM * 2f);
            float d = MathF.Max(MathF.Abs(diff.Dot(az)), SurfacePadMeshBuilder.TileSizeM * 2f);
            // Quantize to clean 4 m tile multiples
            w = MathF.Max(SurfacePadMeshBuilder.TileSizeM * 2f, MathF.Round(w / SurfacePadMeshBuilder.TileSizeM) * SurfacePadMeshBuilder.TileSizeM);
            d = MathF.Max(SurfacePadMeshBuilder.TileSizeM * 2f, MathF.Round(d / SurfacePadMeshBuilder.TileSizeM) * SurfacePadMeshBuilder.TileSizeM);
            half = new Vector2(w * 0.5f, d * 0.5f);
        }

        if (SnapEnabled && Layout.SurfacePads.Count > 0)
        {
            var snap = SurfacePadMeshBuilder.SnapPadToExisting(center, half, yaw, Layout.SurfacePads);
            if (snap.snapped)
            {
                center = snap.center;
                yaw = snap.yawDeg;
            }
        }

        return new SurfacePadSpec
        {
            Kind = ActiveTool?.SurfaceKind ?? SurfacePadKind.ConcreteApron,
            Center = center,
            HalfExtents = half,
            YawDeg = yaw,
        };
    }

    private void UpdateSurfacePadGhost(Vector3 cursorWorld, Vector2 screenPos)
    {
        if (ActiveTool == null || ActiveTool.Kind != ToolKind.SurfacePad) return;
        EnsureGhostRoot();
        if (_ghostRoot == null) return;

        Func<Vector2, float> heightAt = Terrain?.Gen != null ? Terrain.HeightAt : TerrainWorld.SampleGroundHeight;
        var spec = BuildCandidateSurfacePad(cursorWorld);

        ClearGhostChildren();
        _ghostLoadedAsset = "";
        var prev = SurfacePadMeshBuilder.BuildPreviewPad(spec, Layout.SurfacePads, heightAt, _ghostValidMat);
        if (prev != null)
            _ghostRoot.AddChild(prev);

        string phase = _placingSurfacePad ? "CLICK TO PLACE" : "CLICK FIRST CORNER";
        ShowTooltip($"{phase} · {spec.HalfExtents.X * 2f:0}×{spec.HalfExtents.Y * 2f:0} m · {spec.YawDeg:000}°", S.HealthGood);
        PositionTooltipNear(screenPos);
    }

    private void SetBrushRadius(float radiusM)
    {
        BrushRadiusM = Mathf.Clamp(radiusM, 8f, 160f);
        if (_sliderBrushRadius != null) _sliderBrushRadius.SetValueNoSignal(BrushRadiusM);
        if (_lblBrushRadius != null) _lblBrushRadius.Text = $"RADIUS: {BrushRadiusM:0} m";
    }

    private void BuildTerrainBrushSliders(VBoxContainer parent)
    {
        var panel = new PanelContainer();
        panel.AddThemeStyleboxOverride("panel", S.PanelBox(S.RouteCyan, S.PanelBgDeep, 4, 6));
        parent.AddChild(panel);

        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 3);
        panel.AddChild(col);

        (HSlider slider, Label lbl) AddSliderRow(string title, float min, float max, float step, float val, Func<float, string> fmt, Action<float> onChanged)
        {
            var row = new VBoxContainer();
            row.AddThemeConstantOverride("separation", 1);
            var lbl = S.MakeLabel(fmt(val), 10, S.TextPrimary);
            row.AddChild(lbl);
            var sl = new HSlider
            {
                MinValue = min,
                MaxValue = max,
                Step = step,
                Value = val,
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                CustomMinimumSize = new Vector2(0, 14),
            };
            sl.ValueChanged += v =>
            {
                float fv = (float)v;
                lbl.Text = fmt(fv);
                onChanged(fv);
            };
            row.AddChild(sl);
            col.AddChild(row);
            return (sl, lbl);
        }

        (_sliderBrushRadius, _lblBrushRadius) = AddSliderRow(
            "RADIUS", 8f, 160f, 2f, BrushRadiusM,
            v => $"RADIUS: {v:0} m  ([ / ] or Shift+Wheel)",
            v => BrushRadiusM = v);
        _sliderBrushRadius.TooltipText = "Brush radius in meters (shortcuts: [ / ] or Shift + Mouse Wheel).";

        (_sliderBrushStrength, _lblBrushStrength) = AddSliderRow(
            "STRENGTH", 0.05f, 1.0f, 0.05f, BrushStrength,
            v => $"INTENSITY: {v * 100f:0}%",
            v => BrushStrength = v);
        _sliderBrushStrength.TooltipText = "Brush intensity: sculpt speed, paint opacity, or tree density.";

        (_sliderBrushHardness, _lblBrushHardness) = AddSliderRow(
            "HARDNESS", 0.0f, 1.0f, 0.05f, BrushHardness,
            v => $"FALLOFF: {(v <= 0.25f ? "SOFT" : v >= 0.75f ? "HARD" : "MED")} ({v * 100f:0}%)",
            v => BrushHardness = v);
        _sliderBrushHardness.TooltipText = "Soft feathered edge (0%) vs. sharp hard-edged plateau (100%).";

        (_sliderBrushPattern, _lblBrushPattern) = AddSliderRow(
            "PATTERN", 8f, 60f, 2f, BrushPatternScaleM,
            v => $"PATTERN SCALE: {v:0} m",
            v => BrushPatternScaleM = v);
        _sliderBrushPattern.TooltipText = "Feature size for Ripples, Ridges, Terraces, and Noise/Erode brushes.";

        // Tree species dropdown for Paint Trees brush
        var spRow = new HBoxContainer();
        spRow.AddThemeConstantOverride("separation", 4);
        spRow.AddChild(S.MakeLabel("TREES:", 10, S.TextMuted));
        _optTreeSpecies = new OptionButton
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, 22),
            TooltipText = "Species used by the Paint Trees brush.",
        };
        _optTreeSpecies.AddItem("Mixed Woodland", 0);
        _optTreeSpecies.AddItem("Alder (Broadleaf)", 1);
        _optTreeSpecies.AddItem("Spruce (Conifer)", 2);
        _optTreeSpecies.AddItem("Poplar (Tall)", 3);
        _optTreeSpecies.AddThemeFontSizeOverride("font_size", 10);
        _optTreeSpecies.ItemSelected += idx => _selectedTreeSpecies = idx == 0 ? -1 : (int)idx - 1;
        spRow.AddChild(_optTreeSpecies);
        col.AddChild(spRow);

        _chkWarnDestroyPanel = new CheckBox
        {
            Text = "Confirm before deleting buildings / stamps",
            ButtonPressed = _warnDestroyBuildings,
        };
        _chkWarnDestroyPanel.AddThemeFontSizeOverride("font_size", 10);
        _chkWarnDestroyPanel.Toggled += on =>
        {
            _warnDestroyBuildings = on;
            if (_chkWarnDestroyModal != null) _chkWarnDestroyModal.SetPressedNoSignal(on);
        };
        col.AddChild(_chkWarnDestroyPanel);
    }

    private void UpdateBulldozeCursor(Vector3 cursorWorld, Vector2 screenPos)
    {
        EnsureGhostRoot();
        if (_ghostRoot == null) return;
        Func<Vector2, float> heightAt = Terrain?.Gen != null ? Terrain.HeightAt : TerrainWorld.SampleGroundHeight;
        ClearGhostChildren();
        _ghostLoadedAsset = "";
        float r = MathF.Max(BrushRadiusM * 0.5f, 14f);
        var ring = TerrainBrushEngine.BuildBrushCursor(new Vector2(cursorWorld.X, cursorWorld.Z), r, 0.9f, heightAt, S.Hostile);
        if (ring != null) _ghostRoot.AddChild(ring);
        ShowTooltip("DELETE / BULLDOZE · CLICK OR HOLD LMB TO SWEEP-DELETE", S.Hostile);
        PositionTooltipNear(screenPos);
    }

    private void DeleteAnythingInRadius(Vector2 p2, float radiusM)
    {
        Terrain?.ClearTreesInCircle(p2, radiusM);

        var hitBuildings = new List<PlacedBuildingSpec>();
        for (int i = Layout.Buildings.Count - 1; i >= 0; i--)
        {
            var b = Layout.Buildings[i];
            if (b != null && new Vector2(b.Position.X, b.Position.Z).DistanceTo(p2) <= radiusM)
                hitBuildings.Add(b);
        }

        if (hitBuildings.Count > 0 && _warnDestroyBuildings)
        {
            _brushingTerrain = false;
            _draggingBulldoze = false;
            ConfirmDestructiveAction(
                "CONFIRM DELETE BUILDINGS",
                $"Delete Brush will remove {hitBuildings.Count} building(s) in this area. Proceed?",
                () =>
                {
                    foreach (var b in hitBuildings)
                        UndoStack.Execute(new RemoveBuildingCommand(b.Id), Layout);
                    ApplyLayoutLive(skipTerrainRegrade: true);
                    EmitStatus($"Deleted {hitBuildings.Count} building(s).");
                });
            return;
        }

        bool changed = false;
        foreach (var b in hitBuildings)
        {
            UndoStack.Execute(new RemoveBuildingCommand(b.Id), Layout);
            changed = true;
        }
        for (int i = Layout.Networks.Count - 1; i >= 0; i--)
        {
            var n = Layout.Networks[i];
            if (n?.Points == null || n.Points.Count < 2) continue;
            bool hitNet = false;
            for (int k = 0; k < n.Points.Count - 1; k++)
            {
                Vector2 a = new(n.Points[k].X, n.Points[k].Z);
                Vector2 b = new(n.Points[k + 1].X, n.Points[k + 1].Z);
                Vector2 ab = b - a;
                float lenSq = ab.LengthSquared();
                float t = lenSq > 1e-4f ? Mathf.Clamp((p2 - a).Dot(ab) / lenSq, 0f, 1f) : 0f;
                if (p2.DistanceTo(a + ab * t) <= radiusM) { hitNet = true; break; }
            }
            if (hitNet)
            {
                UndoStack.Execute(new RemoveNetworkCommand(n.Id), Layout);
                changed = true;
            }
        }
        for (int i = Layout.SurfacePads.Count - 1; i >= 0; i--)
        {
            var sp = Layout.SurfacePads[i];
            if (sp != null && SurfacePadMeshBuilder.IsPointCoveredBySurfacePad(p2, new[] { sp }))
            {
                UndoStack.Execute(new RemoveSurfacePadCommand(sp.Id), Layout);
                changed = true;
            }
        }
        if (changed)
            ApplyLayoutLive(skipTerrainRegrade: true);
    }

    private void ApplyTerrainBrushDabLive(TerrainBrushStroke stroke, Vector2 p2)
    {
        if (stroke == null || Terrain?.Gen == null) return;
        if (stroke.Kind == TerrainBrushKind.DeleteBrush)
        {
            DeleteAnythingInRadius(p2, stroke.RadiusM);
            return;
        }
        TerrainBrushEngine.ApplyDab(
            Terrain,
            stroke.Kind,
            p2,
            stroke.RadiusM,
            stroke.Strength,
            stroke.Hardness,
            stroke.TargetHeight,
            stroke.PatternScaleM,
            treeSpecies: stroke.TreeSpecies);

        if (!stroke.IsPaintBrush)
            SyncBuildingsAfterTerrainEdit(p2, stroke.RadiusM);
    }

    /// <summary>
    /// Moves non-foundation buildings vertically to follow sculpted terrain, and checks whether any
    /// building has become submerged or stranded on an untenable slope (prompting a warning if enabled).
    /// </summary>
    private void SyncBuildingsAfterTerrainEdit(Vector2 centerXZ, float radiusM)
    {
        if (Terrain?.Gen == null || Layout?.Buildings == null || Layout.Buildings.Count == 0) return;
        Node parent = Terrain.GetParent() ?? Terrain;
        var visRoot = parent.GetNodeOrNull<Node3D>(IslandLayoutLoader.VisualsNodeName);

        var untenable = new List<PlacedBuildingSpec>();
        for (int i = 0; i < Layout.Buildings.Count; i++)
        {
            var b = Layout.Buildings[i];
            if (b == null) continue;
            var entry = IslandAssetCatalog.Resolve(b.AssetPath);
            if (entry.Domain != PlacementDomain.Land) continue;

            Vector2 bp = new(b.Position.X, b.Position.Z);
            float maxFoot = MathF.Max(entry.FootprintSize.X, entry.FootprintSize.Y);
            if (bp.DistanceTo(centerXZ) > radiusM + maxFoot * 0.6f + 6f) continue;

            // Buildings sitting on a concrete/tarmac foundation stay anchored to their foundation
            if (SurfacePadMeshBuilder.IsPointCoveredBySurfacePad(bp, Layout.SurfacePads)) continue;

            float gh = Terrain.HeightAt(bp);
            float hx = entry.HalfExtents.X;
            float hz = entry.HalfExtents.Y;
            TerrainGrader.LocalAxesXZ(b.YawDeg, out Vector2 ax, out Vector2 az);
            float minH = gh, maxH = gh;
            foreach (Vector2 corner in new[]
            {
                bp + ax * hx + az * hz, bp - ax * hx + az * hz,
                bp + ax * hx - az * hz, bp - ax * hx - az * hz,
            })
            {
                float ch = Terrain.HeightAt(corner);
                if (ch < minH) minH = ch;
                if (ch > maxH) maxH = ch;
            }

            float maxAllowedDiff = MathF.Max(4.5f, maxFoot * 0.28f);
            if (gh < 0.5f || (maxH - minH) > maxAllowedDiff)
            {
                untenable.Add(b);
                continue;
            }

            // Follow the terrain smoothly in real time
            b.Position = new Vec3Spec(b.Position.X, gh, b.Position.Z);
            _anyBuildingMovedDuringStroke = true;
            if (visRoot != null)
            {
                float visualLift = maxFoot >= 5f ? 0.04f : 0f;
                var node = visRoot.GetNodeOrNull<Node3D>(b.Id);
                if (node != null && GodotObject.IsInstanceValid(node))
                    node.GlobalPosition = new Vector3(b.Position.X, gh + visualLift, b.Position.Z);
            }
        }

        if (untenable.Count == 0) return;

        if (_warnDestroyBuildings)
        {
            _brushingTerrain = false;
            ConfirmDestructiveAction(
                "BUILDING STABILITY WARNING",
                $"Modifying terrain here made {untenable.Count} building(s) untenable (submerged or excessive slope) and will remove them. Proceed?",
                () => RemoveUntenableBuildings(untenable));
        }
        else
        {
            RemoveUntenableBuildings(untenable);
        }
    }

    private void RemoveUntenableBuildings(List<PlacedBuildingSpec> list)
    {
        if (list == null || list.Count == 0) return;
        foreach (var b in list)
            UndoStack.Execute(new RemoveBuildingCommand(b.Id, "Terrain Destroyed Building"), Layout);
        ApplyLayoutLive(skipTerrainRegrade: true);
        EmitStatus($"Removed {list.Count} untenable building(s) after terrain modification.");
    }

    private void ConfirmDestructiveAction(string title, string message, Action onConfirm)
    {
        if (!_warnDestroyBuildings)
        {
            onConfirm?.Invoke();
            return;
        }
        if (_destroyWarnPopup == null)
        {
            _destroyWarnPopup = new PanelContainer
            {
                Name = "DestroyBuildingWarningPopup",
                MouseFilter = MouseFilterEnum.Stop,
                ZIndex = 90,
            };
            _destroyWarnPopup.SetAnchorsAndOffsetsPreset(LayoutPreset.Center);
            _destroyWarnPopup.CustomMinimumSize = new Vector2(410, 165);
            _destroyWarnPopup.AddThemeStyleboxOverride("panel", S.PanelBox(S.Hostile, S.PanelBgDeep, 6, 14));

            var col = new VBoxContainer();
            col.AddThemeConstantOverride("separation", 10);
            _destroyWarnPopup.AddChild(col);

            _destroyWarnTitleLbl = S.MakeLabel(title, 13, S.Hostile);
            col.AddChild(_destroyWarnTitleLbl);
            _destroyWarnLbl = S.MakeLabel("", 11, S.TextPrimary);
            _destroyWarnLbl.AutowrapMode = TextServer.AutowrapMode.Word;
            col.AddChild(_destroyWarnLbl);

            _chkWarnDestroyModal = new CheckBox
            {
                Text = "Show confirmation before deleting buildings or stamps",
                ButtonPressed = _warnDestroyBuildings,
            };
            _chkWarnDestroyModal.AddThemeFontSizeOverride("font_size", 11);
            _chkWarnDestroyModal.Toggled += on =>
            {
                _warnDestroyBuildings = on;
                if (_chkWarnDestroyPanel != null) _chkWarnDestroyPanel.SetPressedNoSignal(on);
            };
            col.AddChild(_chkWarnDestroyModal);

            var btnRow = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.End };
            btnRow.AddThemeConstantOverride("separation", 8);
            var btnCancel = S.MakeButton("CANCEL", S.TextMuted);
            btnCancel.Pressed += () =>
            {
                _pendingConfirmAction = null;
                _destroyWarnPopup.Visible = false;
            };
            var btnDestroy = S.MakeButton("CONFIRM DELETE", S.Hostile, primary: true);
            btnDestroy.Pressed += () =>
            {
                var act = _pendingConfirmAction;
                _pendingConfirmAction = null;
                _destroyWarnPopup.Visible = false;
                act?.Invoke();
            };
            btnRow.AddChild(btnCancel);
            btnRow.AddChild(btnDestroy);
            col.AddChild(btnRow);
            AddChild(_destroyWarnPopup);
        }

        _pendingConfirmAction = onConfirm;
        _destroyWarnTitleLbl.Text = title;
        _destroyWarnLbl.Text = message;
        _chkWarnDestroyModal.SetPressedNoSignal(_warnDestroyBuildings);
        _destroyWarnPopup.Visible = true;
    }

    private void UpdateTerrainBrushCursor(Vector3 cursorWorld, Vector2 screenPos)
    {
        if (ActiveTool == null || ActiveTool.Kind != ToolKind.TerrainBrush) return;
        EnsureGhostRoot();
        if (_ghostRoot == null) return;

        Func<Vector2, float> heightAt = Terrain?.Gen != null ? Terrain.HeightAt : TerrainWorld.SampleGroundHeight;
        ClearGhostChildren();
        _ghostLoadedAsset = "";

        Vector2 c2 = new(cursorWorld.X, cursorWorld.Z);
        var ring = TerrainBrushEngine.BuildBrushCursor(c2, BrushRadiusM, BrushHardness, heightAt, ActiveTool.AccentColor);
        if (ring != null)
            _ghostRoot.AddChild(ring);

        string modeHint = ActiveTool.BrushKind == TerrainBrushKind.Ramp
            ? (_brushingTerrain ? "DRAG TO RAMP END · RELEASE" : "DRAG START → END")
            : (_brushingTerrain ? "SCULPTING..." : "HOLD LMB TO BRUSH · SHIFT+LMB AUTO-HOLD");
        ShowTooltip($"{ActiveTool.Label.ToUpperInvariant()} · R={BrushRadiusM:0}m · {BrushStrength * 100f:0}% · {modeHint}", ActiveTool.AccentColor);
        PositionTooltipNear(screenPos);
    }

    private void BeginTerrainBrushStroke(Vector3 hit, Vector2 screenPos)
    {
        if (ActiveTool == null || ActiveTool.Kind != ToolKind.TerrainBrush || Terrain?.Gen == null) return;
        Vector2 p2 = new(hit.X, hit.Z);
        float h = Terrain.HeightAt(p2);

        _brushingTerrain = true;
        _anyBuildingMovedDuringStroke = false;
        _shiftHoldSec = 0f;
        _shiftDabAccum = 0f;
        _lastBrushDabXZ = p2;
        _rampStartXZ = p2;
        _activeTerrainStroke = new TerrainBrushStroke
        {
            Id = Layout.NextStrokeId(),
            Kind = ActiveTool.BrushKind,
            RadiusM = BrushRadiusM,
            Strength = BrushStrength,
            Hardness = BrushHardness,
            TargetHeight = h,
            PatternScaleM = BrushPatternScaleM,
            TreeSpecies = _selectedTreeSpecies,
        };
        _activeTerrainStroke.Points.Add(p2);

        if (ActiveTool.BrushKind != TerrainBrushKind.Ramp)
            ApplyTerrainBrushDabLive(_activeTerrainStroke, p2);
        UpdateTerrainBrushCursor(hit, screenPos);
    }

    private void ContinueTerrainBrushStroke(Vector3 hit)
    {
        if (!_brushingTerrain || _activeTerrainStroke == null || Terrain?.Gen == null) return;
        if (_activeTerrainStroke.Kind == TerrainBrushKind.Ramp) return;

        Vector2 p2 = new(hit.X, hit.Z);
        float minStep = MathF.Max(BrushRadiusM * 0.22f, 3.0f);
        if (p2.DistanceTo(_lastBrushDabXZ) < minStep) return;

        _lastBrushDabXZ = p2;
        _activeTerrainStroke.Points.Add(p2);
        ApplyTerrainBrushDabLive(_activeTerrainStroke, p2);
    }

    private void EndTerrainBrushStroke(Vector3 endHit)
    {
        if (!_brushingTerrain || _activeTerrainStroke == null) return;
        _brushingTerrain = false;
        _shiftHoldSec = 0f;
        _shiftDabAccum = 0f;

        if (_activeTerrainStroke.Kind == TerrainBrushKind.Ramp && Terrain?.Gen != null)
        {
            Vector2 end2 = new(endHit.X, endHit.Z);
            if (end2.DistanceTo(_rampStartXZ) >= 3f)
            {
                _activeTerrainStroke.Points.Add(end2);
                TerrainBrushEngine.ApplyDab(
                    Terrain,
                    TerrainBrushKind.Ramp,
                    end2,
                    _activeTerrainStroke.RadiusM,
                    _activeTerrainStroke.Strength,
                    _activeTerrainStroke.Hardness,
                    _activeTerrainStroke.TargetHeight,
                    _activeTerrainStroke.PatternScaleM,
                    prevCenterXZ: _rampStartXZ);
                SyncBuildingsAfterTerrainEdit((_rampStartXZ + end2) * 0.5f, _rampStartXZ.DistanceTo(end2) * 0.5f + _activeTerrainStroke.RadiusM);
            }
        }

        if (_activeTerrainStroke.Points.Count > 0 && _activeTerrainStroke.Kind != TerrainBrushKind.DeleteBrush)
        {
            var finished = _activeTerrainStroke;
            UndoStack.Execute(new AddTerrainStrokeCommand(finished), Layout);
            EmitStatus($"Applied {finished.Kind} brush ({finished.Points.Count} dabs, R={finished.RadiusM:0} m).");
        }
        if (_anyBuildingMovedDuringStroke)
        {
            _anyBuildingMovedDuringStroke = false;
            ApplyLayoutLive(skipTerrainRegrade: true);
        }
        _activeTerrainStroke = null;
    }

    private bool TryRaycastTerrain(Vector2 screenPos, out Vector3 hit)
    {
        hit = Vector3.Zero;
        if (Camera == null) return false;
        Vector3 origin = Camera.ProjectRayOrigin(screenPos);
        Vector3 dir = Camera.ProjectRayNormal(screenPos);
        if (dir.Y >= -1e-4f) return false;

        // Intersect sea plane first, then refine against terrain height along the ray
        float tSea = -origin.Y / dir.Y;
        if (tSea <= 0f || tSea > 60000f) return false;

        Func<Vector2, float> heightAt = Terrain?.Gen != null ? Terrain.HeightAt : TerrainWorld.SampleGroundHeight;
        float tMax = tSea;
        const int steps = 48;
        float prevT = 0f;
        for (int i = 1; i <= steps; i++)
        {
            float t = tMax * (i / (float)steps);
            Vector3 p = origin + dir * t;
            float gh = heightAt(new Vector2(p.X, p.Z));
            if (p.Y <= gh)
            {
                float lo = prevT, hi = t;
                for (int b = 0; b < 6; b++)
                {
                    float mid = 0.5f * (lo + hi);
                    Vector3 mp = origin + dir * mid;
                    if (mp.Y <= heightAt(new Vector2(mp.X, mp.Z))) hi = mid;
                    else lo = mid;
                }
                Vector3 hp = origin + dir * hi;
                float hgh = heightAt(new Vector2(hp.X, hp.Z));
                hit = new Vector3(hp.X, MathF.Max(hgh, 0f), hp.Z);
                return true;
            }
            prevT = t;
        }

        Vector3 seaPt = origin + dir * tSea;
        hit = new Vector3(seaPt.X, 0f, seaPt.Z);
        return true;
    }

    private void BulldozeNearest(Vector3 worldPos)
    {
        Vector2 p2 = new(worldPos.X, worldPos.Z);
        string bestBld = null;
        float bestDist = 45f;
        foreach (var b in Layout.Buildings)
        {
            if (b == null) continue;
            float d = new Vector2(b.Position.X, b.Position.Z).DistanceTo(p2);
            if (d < bestDist)
            {
                bestDist = d;
                bestBld = b.Id;
            }
        }
        if (bestBld != null)
        {
            string bId = bestBld;
            _draggingBulldoze = false;
            ConfirmDestructiveAction(
                "CONFIRM DELETE BUILDING",
                $"Delete building '{bId}'?",
                () =>
                {
                    UndoStack.Execute(new RemoveBuildingCommand(bId), Layout);
                    ApplyLayoutLive();
                    EmitStatus($"Deleted building '{bId}'.");
                });
            return;
        }

        string bestNet = null;
        float bestNetDist = 35f;
        foreach (var n in Layout.Networks)
        {
            if (n?.Points == null || n.Points.Count < 2) continue;
            for (int i = 0; i < n.Points.Count - 1; i++)
            {
                Vector2 a = new(n.Points[i].X, n.Points[i].Z);
                Vector2 b = new(n.Points[i + 1].X, n.Points[i + 1].Z);
                Vector2 ab = b - a;
                float lenSq = ab.LengthSquared();
                float t = lenSq > 1e-4f ? Mathf.Clamp((p2 - a).Dot(ab) / lenSq, 0f, 1f) : 0f;
                float d = p2.DistanceTo(a + ab * t);
                if (d < bestNetDist)
                {
                    bestNetDist = d;
                    bestNet = n.Id;
                }
            }
        }
        if (bestNet != null)
        {
            UndoStack.Execute(new RemoveNetworkCommand(bestNet), Layout);
            ApplyLayoutLive();
            EmitStatus($"Bulldozed network '{bestNet}'.");
            return;
        }

        // Check surface foundation pads
        for (int i = Layout.SurfacePads.Count - 1; i >= 0; i--)
        {
            var sp = Layout.SurfacePads[i];
            if (sp != null && SurfacePadMeshBuilder.IsPointCoveredBySurfacePad(p2, new[] { sp }))
            {
                UndoStack.Execute(new RemoveSurfacePadCommand(sp.Id), Layout);
                ApplyLayoutLive();
                EmitStatus($"Bulldozed surface pad '{sp.Kind}'.");
                return;
            }
        }

        // Also clear any trees under the click point
        Terrain?.ClearTreesInCircle(p2, 14f);
        EmitStatus("Cleared trees / area.");
    }

    private void ApplyLayoutLive(bool skipTerrainRegrade = false)
    {
        if (Terrain == null || !GodotObject.IsInstanceValid(Terrain)) return;
        Node parent = Terrain.GetParent() ?? Terrain;
        IslandLayoutLoader.ApplyLayout(Layout, Terrain, parent, instantiateVisuals: true, bindControllers: true, skipTerrainRegrade: skipTerrainRegrade);
    }

    // =========================================================================
    // Live 3D Ghost & Spline Visuals
    // =========================================================================

    private void BuildGhostMaterials()
    {
        _ghostValidMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.18f, 0.96f, 0.45f, 0.52f),
            EmissionEnabled = true,
            Emission = new Color(0.12f, 0.85f, 0.35f),
            EmissionEnergyMultiplier = 0.85f,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            NoDepthTest = false,
        };
        _ghostInvalidMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(1.00f, 0.22f, 0.24f, 0.56f),
            EmissionEnabled = true,
            Emission = new Color(0.95f, 0.15f, 0.18f),
            EmissionEnergyMultiplier = 0.95f,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            NoDepthTest = false,
        };
    }

    private void EnsureGhostRoot()
    {
        if (_ghostRoot != null && GodotObject.IsInstanceValid(_ghostRoot) && _ghostRoot.IsInsideTree())
            return;
        Node world = Terrain?.GetParent() ?? GetTree()?.CurrentScene ?? GetTree()?.Root;
        if (world == null) return;
        _ghostRoot = new Node3D { Name = "IslandEditorGhostRoot" };
        world.AddChild(_ghostRoot);
    }

    private void UpdateSingleGhostMesh(string assetPath, Vector3 pos, float yawDeg, bool valid)
    {
        EnsureGhostRoot();
        if (_ghostRoot == null) return;

        if (_ghostModel == null || !GodotObject.IsInstanceValid(_ghostModel) || _ghostLoadedAsset != assetPath)
        {
            ClearGhostChildren();
            _ghostLoadedAsset = assetPath;
            _ghostModel = SiteAssetHooks.InstantiateAsset(assetPath, pos, new Basis(Vector3.Up, Mathf.DegToRad(yawDeg)));
            if (_ghostModel != null)
                _ghostRoot.AddChild(_ghostModel);
        }

        if (_ghostModel != null)
        {
            _ghostModel.GlobalPosition = pos;
            _ghostModel.GlobalBasis = new Basis(Vector3.Up, Mathf.DegToRad(yawDeg));
            ApplyMaterialRecursive(_ghostModel, valid ? _ghostValidMat : _ghostInvalidMat);
        }
    }

    private void UpdateNetworkDragGhost(Vector3 endWorld, Vector2 mouseScreenPos)
    {
        if (ActiveTool == null || ActiveTool.Kind != ToolKind.Network) return;
        EnsureGhostRoot();
        if (_ghostRoot == null) return;

        Func<Vector2, float> heightAt = Terrain?.Gen != null ? Terrain.HeightAt : TerrainWorld.SampleGroundHeight;
        var compiled = Layout.Networks.Count > 0 ? NetworkBuilder.CompileNetworks(Layout.Networks, heightAt) : null;
        var sockets = GetSocketsForKind(compiled, ActiveTool.NetworkKind);
        bool isCurveStep = _chainState == NetworkChainState.HasControl && CurvedMode && SupportsCurve(ActiveTool.NetworkKind);
        bool freeLen = ActiveTool.NetworkKind is NetworkKind.PowerLine or NetworkKind.PerimeterFence
            or NetworkKind.AsphaltRoad or NetworkKind.IslandRoad or NetworkKind.DirtRoad or NetworkKind.Taxiway;

        NetworkDragResult drag = isCurveStep
            ? NetworkBuilder.SolveCurve(
                ActiveTool.NetworkKind,
                _chainStartWorld,
                _chainControlWorld,
                endWorld,
                heightAt,
                SnapEnabled ? sockets : null,
                ActiveTool.NetworkUseHv,
                ActiveTool.NetworkIsQuay,
                noEndcap: ActiveTool.NetworkNoEndcap,
                flipped: FlipSide)
            : NetworkBuilder.SolveDrag(
                ActiveTool.NetworkKind,
                _chainStartWorld,
                endWorld,
                AngleSnapStepDeg > 0f,
                heightAt,
                SnapEnabled ? sockets : null,
                ActiveTool.NetworkUseHv,
                ActiveTool.NetworkIsQuay,
                noEndcap: ActiveTool.NetworkNoEndcap,
                flipped: FlipSide,
                freeLength: freeLen);

        ClearGhostChildren();
        _ghostLoadedAsset = "";
        if (IsRibbonRoadKind(ActiveTool.NetworkKind))
        {
            float halfW = GetRoadHalfWidth(ActiveTool.NetworkKind);
            MeshInstance3D ribbon = isCurveStep
                ? RoadRibbonMeshBuilder.BuildCurvedPreviewRibbon(
                    new Vector2(drag.SnappedStart.X, drag.SnappedStart.Z),
                    new Vector2(_chainControlWorld.X, _chainControlWorld.Z),
                    new Vector2(drag.SnappedEnd.X, drag.SnappedEnd.Z),
                    halfW,
                    heightAt,
                    _ghostValidMat)
                : RoadRibbonMeshBuilder.BuildPreviewRibbon(
                    new Vector2(drag.SnappedStart.X, drag.SnappedStart.Z),
                    new Vector2(drag.SnappedEnd.X, drag.SnappedEnd.Z),
                    halfW,
                    heightAt,
                    _ghostValidMat);
            if (ribbon != null)
                _ghostRoot.AddChild(ribbon);
        }
        else if (ActiveTool.NetworkKind == NetworkKind.PerimeterFence)
        {
            var pts2 = new List<Vector2>(drag.Polyline.Points.Count);
            foreach (var p in drag.Polyline.Points)
            {
                Vector3 v = p;
                pts2.Add(new Vector2(v.X, v.Z));
            }
            var fencePrev = InfrastructureMeshBuilder.BuildFencePreview(pts2, heightAt, _ghostValidMat);
            if (fencePrev != null)
                _ghostRoot.AddChild(fencePrev);
        }
        else if (ActiveTool.NetworkKind == NetworkKind.PowerLine)
        {
            // Preview exact poles + pole-matched catenary wires (no floating HV wires on small poles)
            foreach (var t in drag.Tiles)
            {
                if (t.IsSpan) continue;
                var inst = SiteAssetHooks.InstantiateAsset(t.AssetPath, t.Position, t.BuildBasis());
                if (inst == null) continue;
                ApplyMaterialRecursive(inst, _ghostValidMat);
                _ghostRoot.AddChild(inst);
            }
            var wirePrev = InfrastructureMeshBuilder.BuildPowerWiresNode(new[] { drag.Polyline }, heightAt);
            ApplyMaterialRecursive(wirePrev, _ghostValidMat);
            _ghostRoot.AddChild(wirePrev);
        }
        else
        {
            int maxPreview = Math.Min(drag.Tiles.Count, 32);
            for (int i = 0; i < maxPreview; i++)
            {
                var t = drag.Tiles[i];
                var inst = SiteAssetHooks.InstantiateAsset(t.AssetPath, t.Position, t.BuildBasis());
                if (inst == null) continue;
                if (MathF.Abs(t.LengthScale - 1f) > 0.002f)
                    inst.Scale = new Vector3(1f, 1f, t.LengthScale);
                ApplyMaterialRecursive(inst, _ghostValidMat);
                _ghostRoot.AddChild(inst);
            }
        }

        string flipTag = FlipSide ? " · FLIPPED" : "";
        string modeTag = isCurveStep
            ? "CURVE END"
            : (CurvedMode && SupportsCurve(ActiveTool.NetworkKind) ? "SET BEND" : "STRAIGHT");
        if (ActiveTool.NetworkKind == NetworkKind.PowerLine)
        {
            float maxSpan = ActiveTool.NetworkUseHv ? NetworkBuilder.MaxPowerHvSpanM : NetworkBuilder.MaxPowerDistSpanM;
            int autoPoles = Math.Max(0, (int)MathF.Ceiling((drag.LengthM - 0.5f) / maxSpan) - 1);
            string autoTag = autoPoles > 0 ? $" · +{autoPoles} AUTO PYLON{(autoPoles > 1 ? "S" : "")}" : "";
            ShowTooltip($"{drag.LengthM:0} m (max {maxSpan:0} m){autoTag}", S.HealthGood);
        }
        else
        {
            ShowTooltip($"{modeTag} · {drag.LengthM:0} m · {drag.HeadingDeg:000}°{flipTag}", S.HealthGood);
        }
        PositionTooltipNear(mouseScreenPos);
    }

    private static void ApplyMaterialRecursive(Node root, Material mat)
    {
        if (root is MeshInstance3D mi)
            mi.MaterialOverride = mat;
        foreach (Node ch in root.GetChildren())
            ApplyMaterialRecursive(ch, mat);
    }

    private void ClearGhostChildren()
    {
        _ghostModel = null;
        _ghostLoadedAsset = "";
        if (_ghostRoot == null || !GodotObject.IsInstanceValid(_ghostRoot)) return;
        for (int i = _ghostRoot.GetChildCount() - 1; i >= 0; i--)
        {
            var c = _ghostRoot.GetChild(i);
            _ghostRoot.RemoveChild(c);
            c.QueueFree();
        }
    }

    private void ClearGhostNodes()
    {
        ClearGhostChildren();
        if (_ghostRoot != null && GodotObject.IsInstanceValid(_ghostRoot))
        {
            _ghostRoot.GetParent()?.RemoveChild(_ghostRoot);
            _ghostRoot.QueueFree();
        }
        _ghostRoot = null;
    }

    // =========================================================================
    // UI Construction (4-Tab Left Drawer + 80x80 Visual Cards + Bottom Strip)
    // =========================================================================

    private void BuildUi()
    {
        // 0. Standalone Top Action Bar (only visible when opened as its own Map Editor instance)
        _standaloneTopBar = new PanelContainer
        {
            Name = "MapEditorStandaloneTopBar",
            Visible = StandaloneMode,
            MouseFilter = MouseFilterEnum.Stop,
        };
        _standaloneTopBar.SetAnchorsAndOffsetsPreset(LayoutPreset.TopWide);
        _standaloneTopBar.OffsetLeft = 8;
        _standaloneTopBar.OffsetRight = -8;
        _standaloneTopBar.OffsetTop = 8;
        _standaloneTopBar.OffsetBottom = 60;
        _standaloneTopBar.AddThemeStyleboxOverride("panel", S.PanelBox(S.HealthGood, S.PanelBgDeep, 5, 8));
        AddChild(_standaloneTopBar);

        var topRow = new HBoxContainer();
        topRow.AddThemeConstantOverride("separation", 8);
        _standaloneTopBar.AddChild(topRow);

        var titleCol = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        titleCol.AddThemeConstantOverride("separation", 0);
        titleCol.AddChild(S.MakeLabel("ISLAND MAP & INFRASTRUCTURE EDITOR", 15, S.HealthGood));
        _standaloneStatusLbl = S.MakeLabel("Left-click place · R / Shift+R (15°) or Shift+Wheel (smooth) rotate · Right-click cancel", 10, S.TextMuted);
        titleCol.AddChild(_standaloneStatusLbl);
        topRow.AddChild(titleCol);

        topRow.AddChild(S.MakeLabel("MAP SEED:", 11, S.TextMuted));
        _seedSpin = new SpinBox
        {
            MinValue = 1,
            MaxValue = 9999,
            Step = 1,
            Value = Terrain?.Gen?.Seed ?? 11,
            CustomMinimumSize = new Vector2(88, 30),
            UpdateOnTextChanged = false,
            FocusMode = FocusModeEnum.None,
        };
        _seedSpin.ValueChanged += _ => Callable.From(ReleaseSeedSpinFocus).CallDeferred();
        var seedEdit = _seedSpin.GetLineEdit();
        if (seedEdit != null)
        {
            seedEdit.FocusMode = FocusModeEnum.Click;
            seedEdit.TextSubmitted += _ => ReleaseSeedSpinFocus();
        }
        topRow.AddChild(_seedSpin);

        var btnLoadSeed = S.MakeButton("LOAD MAP", S.RouteCyan);
        btnLoadSeed.CustomMinimumSize = new Vector2(96, 32);
        btnLoadSeed.Pressed += () =>
        {
            ReleaseSeedSpinFocus();
            int seed = (int)_seedSpin.Value;
            ResetLayout(seed, $"island_seed_{seed}");
            LoadMapSeedRequested?.Invoke(seed);
            EmitStatus($"Loaded physical island map (Seed {seed}).");
        };
        topRow.AddChild(btnLoadSeed);

        var btnLoadLayout = S.MakeButton("LOAD LAYOUT", S.Friendly);
        btnLoadLayout.CustomMinimumSize = new Vector2(110, 32);
        btnLoadLayout.Pressed += OpenLoadLayoutPopup;
        topRow.AddChild(btnLoadLayout);

        var btnTopSave = S.MakeButton("SAVE LAYOUT", S.HealthGood, primary: true);
        btnTopSave.CustomMinimumSize = new Vector2(110, 32);
        btnTopSave.Pressed += () => SaveLayout();
        topRow.AddChild(btnTopSave);

        var btnMenu = S.MakeButton("MAIN MENU", S.Unknown);
        btnMenu.CustomMinimumSize = new Vector2(104, 32);
        btnMenu.Pressed += () =>
        {
            DropTool();
            MainMenuRequested?.Invoke();
        };
        topRow.AddChild(btnMenu);

        // Load Layout Modal Popup
        _loadLayoutPopup = new PanelContainer
        {
            Name = "LoadLayoutPopup",
            Visible = false,
            MouseFilter = MouseFilterEnum.Stop,
            ZIndex = 50,
        };
        _loadLayoutPopup.SetAnchorsAndOffsetsPreset(LayoutPreset.Center);
        _loadLayoutPopup.OffsetLeft = -240;
        _loadLayoutPopup.OffsetRight = 240;
        _loadLayoutPopup.OffsetTop = -210;
        _loadLayoutPopup.OffsetBottom = 210;
        _loadLayoutPopup.AddThemeStyleboxOverride("panel", S.PanelBox(S.Friendly, S.PanelBgDeep, 6, 12));
        AddChild(_loadLayoutPopup);

        var lpCol = new VBoxContainer();
        lpCol.AddThemeConstantOverride("separation", 8);
        _loadLayoutPopup.AddChild(lpCol);
        var lpHdr = new HBoxContainer();
        lpHdr.AddChild(S.MakeLabel("LOAD SAVED ISLAND LAYOUT", 13, S.Friendly));
        lpHdr.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
        var lpClose = S.MakeButton("×", S.TextMuted);
        lpClose.CustomMinimumSize = new Vector2(28, 26);
        lpClose.Pressed += () => _loadLayoutPopup.Visible = false;
        lpHdr.AddChild(lpClose);
        lpCol.AddChild(lpHdr);
        lpCol.AddChild(S.MakeDivider());
        var lpScroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        _loadLayoutListBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _loadLayoutListBox.AddThemeConstantOverride("separation", 5);
        lpScroll.AddChild(_loadLayoutListBox);
        lpCol.AddChild(lpScroll);

        // 1. Docked Left Side Drawer (clean 4-tab palette)
        var drawer = new PanelContainer
        {
            Name = "IslandEditorDrawer",
            MouseFilter = MouseFilterEnum.Stop,
        };
        drawer.SetAnchorsAndOffsetsPreset(LayoutPreset.LeftWide);
        drawer.OffsetLeft = 8;
        drawer.OffsetRight = 374;
        drawer.OffsetTop = 68;
        drawer.OffsetBottom = -66;
        drawer.AddThemeStyleboxOverride("panel", S.PanelBox(S.Friendly, S.PanelBgDeep, 5, 10));
        AddChild(drawer);

        var rootCol = new VBoxContainer();
        rootCol.AddThemeConstantOverride("separation", 6);
        drawer.AddChild(rootCol);

        // Header + 6 Clean Tabs (3x2 grid: INFRA | SURFACES | TERRAIN / BUILDINGS | NATURE | MILITARY)
        var tabGrid = new GridContainer { Columns = 3 };
        tabGrid.AddThemeConstantOverride("h_separation", 4);
        tabGrid.AddThemeConstantOverride("v_separation", 4);
        (string Label, PaletteTab Tab, string Tip)[] tabDefs =
        {
            ("INFRA", PaletteTab.Infrastructure, "Roads, power lines, security fences, gates, piers, runways & utilities."),
            ("SURFACES", PaletteTab.Surfaces, "Placeable concrete, tarmac, gravel, and dirt foundation pads (unified 4 m tile grid)."),
            ("TERRAIN", PaletteTab.Terrain, "Sculpt elevation, stamp patterns, paint terrain textures, paint trees, or sweep-delete."),
            ("BUILDINGS", PaletteTab.Buildings, "Base HQs, barracks, hangars, depots, radar domes, shipyards & civilian buildings."),
            ("NATURE", PaletteTab.Nature, "Lighthouses, channel buoys, harbor craft & coastal props."),
            ("MILITARY", PaletteTab.Military, "Revetments, helipads, guard towers, checkpoints & reusable compound stamps."),
        };
        for (int i = 0; i < tabDefs.Length; i++)
        {
            var def = tabDefs[i];
            var btn = S.MakeButton(def.Label, S.Friendly, def.Tab == PaletteTab.Infrastructure);
            btn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            btn.CustomMinimumSize = new Vector2(0, 26);
            btn.AddThemeFontSizeOverride("font_size", 10);
            btn.TooltipText = def.Tip;
            btn.Pressed += () => SelectTab(def.Tab);
            _tabBtns[(int)def.Tab] = btn;
            tabGrid.AddChild(btn);
        }
        rootCol.AddChild(tabGrid);

        // Terrain Sculpt & Paint Brush Controls (only visible when TERRAIN tab is active)
        _terrainBrushPanel = new VBoxContainer { Visible = false };
        _terrainBrushPanel.AddThemeConstantOverride("separation", 4);
        BuildTerrainBrushSliders(_terrainBrushPanel);
        rootCol.AddChild(_terrainBrushPanel);

        // Single Faction Filter Row per Tab (ALL / BLUE / RED / NEUTRAL)
        var factionRow = new HBoxContainer();
        factionRow.AddThemeConstantOverride("separation", 4);
        string[] facLabels = { "ALL", "BLUE (US)", "RED (PLAN)", "NEUTRAL" };
        string[] facTips =
        {
            "Show all assets (new military placements default to Blue).",
            "Filter & place assets belonging to Blue (US / Allied) forces.",
            "Filter & place assets belonging to Red (PLAN / OpFor) forces.",
            "Show & place neutral civilian/coastal structures.",
        };
        Color[] facCols = { S.RouteCyan, S.Friendly, S.Hostile, S.Neutral };
        for (int i = 0; i < 4; i++)
        {
            int idx = i;
            var fb = S.MakeButton(facLabels[i], facCols[i], i == 0);
            fb.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            fb.CustomMinimumSize = new Vector2(0, 24);
            fb.AddThemeFontSizeOverride("font_size", 10);
            fb.TooltipText = facTips[i];
            fb.Pressed += () => SelectFaction((FactionFilter)idx);
            _factionBtns[i] = fb;
            factionRow.AddChild(fb);
        }
        rootCol.AddChild(factionRow);
        rootCol.AddChild(S.MakeDivider());

        _paletteCountLbl = S.MakeLabel("0 ITEMS · 1-CLICK TO PLACE", 10, S.TextMuted);
        rootCol.AddChild(_paletteCountLbl);

        // 80x80 Visual Thumbnail Card Grid (3 columns)
        var scroll = new ScrollContainer
        {
            SizeFlagsVertical = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        _cardGrid = new GridContainer { Columns = 3, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _cardGrid.AddThemeConstantOverride("h_separation", 8);
        _cardGrid.AddThemeConstantOverride("v_separation", 8);
        scroll.AddChild(_cardGrid);
        rootCol.AddChild(scroll);

        // 1b. Floating Top-Center Tactical Overlays & Map Authoring Bar
        var ovPanel = new PanelContainer
        {
            Name = "IslandEditorOverlayBar",
            MouseFilter = MouseFilterEnum.Stop,
        };
        ovPanel.SetAnchorsAndOffsetsPreset(LayoutPreset.CenterTop);
        ovPanel.OffsetLeft = -370;
        ovPanel.OffsetRight = 370;
        ovPanel.OffsetTop = 68;
        ovPanel.OffsetBottom = 104;
        ovPanel.AddThemeStyleboxOverride("panel", S.PanelBox(S.PanelBorder, S.PanelBgDeep, 5, 5));
        AddChild(ovPanel);

        var ovCol = new VBoxContainer();
        ovCol.AddThemeConstantOverride("separation", 3);
        ovPanel.AddChild(ovCol);

        var ovRow = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        ovRow.AddThemeConstantOverride("separation", 5);
        ovRow.AddChild(S.MakeLabel("OVERLAYS:", 10, S.TextMuted));

        _btnOverlayDepth = MakeStripButton("DEPTH", S.RouteCyan, ToggleBathymetryOverlay);
        _btnOverlayDepth.CustomMinimumSize = new Vector2(64, 24);
        _btnOverlayDepth.AddThemeFontSizeOverride("font_size", 10);
        _btnOverlayDepth.TooltipText = "Bathymetry / Draft Depth: Red <5m shoals, Amber 5-12m amphib, Cyan 12-25m DDG, Navy >25m deep.";

        _btnOverlayContour = MakeStripButton("CONTOUR", S.Unknown, ToggleContourOverlay);
        _btnOverlayContour.CustomMinimumSize = new Vector2(72, 24);
        _btnOverlayContour.AddThemeFontSizeOverride("font_size", 10);
        _btnOverlayContour.TooltipText = "Topographic 20m/100m contour lines + vehicle slope passability (Green driveable, Amber steep, Red cliff).";

        _btnOverlayLos = MakeStripButton("RADAR LOS", S.HealthGood, ToggleLosPreviewTool);
        _btnOverlayLos.CustomMinimumSize = new Vector2(78, 24);
        _btnOverlayLos.AddThemeFontSizeOverride("font_size", 10);
        _btnOverlayLos.TooltipText = "Click any radar site, SAM battery, or mountain peak to project a 360° terrain-masked coverage fan.";

        _btnEnvPreview = MakeStripButton("SKY / FX", S.Friendly, ToggleEnvPreviewPopup);
        _btnEnvPreview.CustomMinimumSize = new Vector2(68, 24);
        _btnEnvPreview.AddThemeFontSizeOverride("font_size", 10);
        _btnEnvPreview.TooltipText = "Preview Time-of-Day (Dawn / Noon / Dusk / Night), Fog Density, and Wind / Sea State live.";

        _btnBlankOcean = MakeStripButton("BLANK SEA", S.RouteCyan, RequestBlankOceanStart);
        _btnBlankOcean.CustomMinimumSize = new Vector2(78, 24);
        _btnBlankOcean.AddThemeFontSizeOverride("font_size", 10);
        _btnBlankOcean.TooltipText = "Clear the map to open deep ocean so you can sculpt custom islands & atolls from scratch.";

        _btnValidateMap = MakeStripButton("VALIDATE", S.HealthGood, OpenMapReadinessCheck);
        _btnValidateMap.CustomMinimumSize = new Vector2(72, 24);
        _btnValidateMap.AddThemeFontSizeOverride("font_size", 10);
        _btnValidateMap.TooltipText = "Run a one-click gameplay readiness check (pier drafts, runway clearance, slopes & power).";

        ovRow.AddChild(_btnOverlayDepth);
        ovRow.AddChild(_btnOverlayContour);
        ovRow.AddChild(_btnOverlayLos);
        ovRow.AddChild(new VSeparator());
        ovRow.AddChild(_btnEnvPreview);
        ovRow.AddChild(_btnBlankOcean);
        ovRow.AddChild(_btnValidateMap);
        ovCol.AddChild(ovRow);

        _overlayLegendLbl = S.MakeLabel("", 9, S.TextPrimary);
        _overlayLegendLbl.HorizontalAlignment = HorizontalAlignment.Center;
        _overlayLegendLbl.Visible = false;
        ovCol.AddChild(_overlayLegendLbl);

        // 2. Compact Bottom Icon Strip (Toggles & Actions Only)
        var strip = new PanelContainer
        {
            Name = "IslandEditorBottomStrip",
            MouseFilter = MouseFilterEnum.Stop,
        };
        strip.SetAnchorsAndOffsetsPreset(LayoutPreset.BottomWide);
        strip.OffsetLeft = 8;
        strip.OffsetRight = -8;
        strip.OffsetTop = -56;
        strip.OffsetBottom = -8;
        strip.AddThemeStyleboxOverride("panel", S.PanelBox(S.PanelBorder, S.PanelBgDeep, 5, 6));
        AddChild(strip);

        var stripRow = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        stripRow.AddThemeConstantOverride("separation", 6);
        strip.AddChild(stripRow);

        _btnSnap = MakeStripButton("SNAP", S.Friendly, () => { SnapEnabled = !SnapEnabled; RefreshToolbarState(); });
        _btnSnap.TooltipText = "Snap buildings to grid, roads/fences to endpoints & gates, and surface pads to adjacent pads.";
        _btnCurb = MakeStripButton("CURB", S.Friendly, () => { CurbSnapEnabled = !CurbSnapEnabled; RefreshToolbarState(); });
        _btnCurb.TooltipText = "Auto-align buildings flush along nearby road curbs.";
        _btnAngle = MakeStripButton("15°", S.RouteCyan, CycleAngleSnap);
        _btnAngle.TooltipText = "Cycle rotation snap: FREE (smooth), 15° steps, or 90° steps (R / Shift+Wheel to rotate).";
        _btnCurveMode = MakeStripButton("STRAIGHT (C)", S.RouteCyan, ToggleCurveMode);
        _btnCurveMode.TooltipText = "Toggle Straight vs. Curved Bézier mode for roads, fences, breakwaters & piers (shortcut: C).";
        _btnFlip = MakeStripButton("FLIP (F)", S.Unknown, ToggleFlipSide);
        _btnFlip.TooltipText = "Flip orientation of directional pieces like quay walls or fences (shortcut: F).";
        _btnFlatten = MakeStripButton("FLATTEN", S.HealthGood, () => { AutoFlattenEnabled = !AutoFlattenEnabled; RefreshToolbarState(); });
        _btnFlatten.TooltipText = "Automatically grade a smooth flat pad under newly placed buildings and surface foundations.";
        _btnBulldoze = MakeStripButton("DELETE", S.Hostile, ToggleBulldoze);
        _btnBulldoze.TooltipText = "Click to delete buildings, roads, fences, pads or trees; hold LMB to sweep-delete in a radius.";
        _btnRuler = MakeStripButton("RULER (U)", S.RouteCyan, ToggleRulerTool);
        _btnRuler.TooltipText = "Measure distance (m & nm), true bearing, and elevation change between two points (shortcut: U).";
        _btnUndo = MakeStripButton("UNDO (Ctrl+Z)", S.TextPrimary, PerformUndo);
        _btnUndo.TooltipText = "Undo the last placement, deletion, or terrain brush stroke (Ctrl+Z).";
        _btnRedo = MakeStripButton("REDO (Ctrl+Y)", S.TextPrimary, PerformRedo);
        _btnRedo.TooltipText = "Redo the previously undone action (Ctrl+Y).";
        var btnSaveStamp = MakeStripButton("SAVE STAMP", S.Unknown, StartStampSelectTool);
        btnSaveStamp.TooltipText = "Drag a selection box over buildings & roads to name and save them as a reusable stamp in MILITARY.";
        var btnSaveLayout = MakeStripButton("SAVE LAYOUT", S.HealthGood, () => SaveLayout(), primary: true);
        btnSaveLayout.TooltipText = "Save this entire island layout (buildings, roads, surfaces & terrain edits) to JSON.";

        foreach (var b in new[] { _btnSnap, _btnCurb, _btnAngle, _btnCurveMode, _btnFlip, _btnFlatten, _btnBulldoze, _btnRuler, _btnUndo, _btnRedo, btnSaveStamp, btnSaveLayout })
            stripRow.AddChild(b);

        // 3. Floating Cursor Tooltip (blocked reason / drag readout)
        _tooltipPanel = new PanelContainer
        {
            Name = "GhostTooltip",
            Visible = false,
            MouseFilter = MouseFilterEnum.Ignore,
            ZIndex = 40,
        };
        _tooltipPanel.AddThemeStyleboxOverride("panel", S.PanelBox(S.HealthGood, S.PanelBgDeep, 4, 6));
        _tooltipLbl = S.MakeLabel("", 11, S.TextPrimary);
        _tooltipPanel.AddChild(_tooltipLbl);
        AddChild(_tooltipPanel);

        // 4. Top-Right Building Inspector Card (click any placed building when no tool is active)
        BuildingCard = new BuildingCard
        {
            Name = "MapEditorBuildingCard",
            EditorMode = true,
        };
        BuildingCard.ConnectPowerRequested += (pos, hv) => ConnectPowerNodeAt(pos, hv);
        BuildingCard.DisconnectPowerRequested += DisconnectPowerNodeAt;
        BuildingCard.RotateBuildingRequested += (b, deltaYaw) =>
        {
            if (b == null) return;
            float newYaw = SnapEngine.NormalizeYawDeg(b.YawDeg + deltaYaw);
            UndoStack.Execute(new MoveOrRotateBuildingCommand(b.Id, b.Position, b.YawDeg, b.Position, newYaw), Layout);
            ApplyLayoutLive(skipTerrainRegrade: true);
            ShowBuildingCardFor(b);
            EmitStatus($"Rotated {IslandAssetCatalog.Resolve(b.AssetPath).DisplayName} to {newYaw:000}°.");
        };
        BuildingCard.MoveBuildingRequested += BeginMoveBuilding;
        BuildingCard.CycleFactionRequested += b =>
        {
            if (b == null) return;
            b.Side = b.Side == 0 ? 1 : (b.Side == 1 ? -1 : 0);
            ApplyLayoutLive(skipTerrainRegrade: true);
            ShowBuildingCardFor(b);
        };
        BuildingCard.DeleteBuildingRequested += b =>
        {
            if (b == null) return;
            string name = IslandAssetCatalog.Resolve(b.AssetPath).DisplayName;
            ConfirmDestructiveAction(
                "CONFIRM DELETE BUILDING",
                $"Delete '{name}'?",
                () =>
                {
                    UndoStack.Execute(new RemoveBuildingCommand(b.Id), Layout);
                    ApplyLayoutLive();
                    BuildingCard.HideCard();
                    EmitStatus($"Deleted {name}.");
                });
        };
        AddChild(BuildingCard);
    }

    /// <summary>Inspects the nearest placed building or power pole near <paramref name="worldPos"/> and opens <see cref="BuildingCard"/>.</summary>
    public bool InspectNearestAt(Vector3 worldPos)
    {
        if (BuildingCard == null) return false;
        Vector2 p2 = new(worldPos.X, worldPos.Z);

        // 0. Check placed Runway networks (select entire runway as one card showing its length parameter)
        if (Layout?.Networks != null)
        {
            foreach (var net in Layout.Networks)
            {
                if (net == null || net.Kind != NetworkKind.Runway || net.Points == null || net.Points.Count < 2) continue;
                Vector3 rStart = net.Points[0];
                Vector3 rEnd = net.Points[^1];
                float deckY = MathF.Max(rStart.Y, rEnd.Y);
                var g = Aircraft.Airbase.AirfieldGeometry.CreateFromRunway(
                    $"editor_rwy_{net.SiteName}",
                    string.IsNullOrWhiteSpace(net.SiteName) ? "Runway Strip" : net.SiteName,
                    net.Side < 0 ? 0 : net.Side,
                    rStart,
                    rEnd,
                    deckY);
                if (g.IsOnRunwayXZ(p2, 16f))
                {
                    var rwyEntry = IslandAssetCatalog.Resolve("runway_threshold");
                    BuildingCard.ShowForRunway(g, GetCachedThumbnail(rwyEntry.AssetPath, S.Friendly));
                    return true;
                }
            }
        }
        var existingRwy = Aircraft.Airbase.AirfieldGeometry.FindContainingRunway(p2, 16f);
        if (existingRwy != null)
        {
            var rwyEntry = IslandAssetCatalog.Resolve("runway_threshold");
            BuildingCard.ShowForRunway(existingRwy, GetCachedThumbnail(rwyEntry.AssetPath, S.Friendly));
            return true;
        }

        PlacedBuildingSpec bestBld = null;
        float bestBldDist = float.MaxValue;
        foreach (var b in Layout.Buildings)
        {
            if (b == null) continue;
            var entry = IslandAssetCatalog.Resolve(b.AssetPath);
            float pickR = MathF.Max(MathF.Max(entry.FootprintSize.X, entry.FootprintSize.Y) * 0.65f + 8f, 24f);
            float d = new Vector2(b.Position.X, b.Position.Z).DistanceTo(p2);
            if (d <= pickR && d < bestBldDist)
            {
                bestBldDist = d;
                bestBld = b;
            }
        }

        if (bestBld != null)
        {
            ShowBuildingCardFor(bestBld);
            return true;
        }

        // Check ALL compiled PowerLine network poles/pylons (including intermediate auto-placed poles)
        Vector3 bestPole = Vector3.Zero;
        bool bestPoleHv = false;
        float bestPoleDist = 18f;
        if (Layout.Networks.Count > 0)
        {
            Func<Vector2, float> hAt = Terrain?.Gen != null ? Terrain.HeightAt : TerrainWorld.SampleGroundHeight;
            var compiled = NetworkBuilder.CompileNetworks(Layout.Networks, hAt);
            foreach (var tile in compiled.Tiles)
            {
                if (tile.NetworkKind != NetworkKind.PowerLine || tile.IsSpan) continue;
                float d = new Vector2(tile.Position.X, tile.Position.Z).DistanceTo(p2);
                if (d < bestPoleDist)
                {
                    bestPoleDist = d;
                    bestPole = tile.Position;
                    bestPoleHv = tile.AssetPath == NetworkBuilder.PowerTowerHv;
                }
            }
        }

        if (bestPoleDist < 18f)
        {
            string assetPath = bestPoleHv ? NetworkBuilder.PowerTowerHv : NetworkBuilder.PowerPoleDist;
            int links = CountPowerLinksAt(bestPole);
            BuildingCard.ShowForPowerNetworkNode(bestPole, bestPoleHv, GetCachedThumbnail(assetPath, S.RouteCyan), links);
            return true;
        }

        BuildingCard.HideCard();
        return false;
    }

    private void ShowBuildingCardFor(PlacedBuildingSpec b)
    {
        if (b == null || BuildingCard == null) return;
        var entry = IslandAssetCatalog.Resolve(b.AssetPath);
        TheaterSite site = null;
        if (TheaterSiteRegistry.Current != null)
        {
            if (!string.IsNullOrWhiteSpace(b.SiteName))
                site = TheaterSiteRegistry.Current.Find(b.SiteName);
            if (site == null)
            {
                Vector2 p2 = new(b.Position.X, b.Position.Z);
                foreach (var s in TheaterSiteRegistry.Current.Sites)
                {
                    if (s.Pos.DistanceTo(p2) <= 35f) { site = s; break; }
                }
            }
        }
        int links = BuildingCard.IsPowerAssetId(entry.Id) ? CountPowerLinksAt(b.Position) : 0;
        BuildingCard.ShowForBuilding(b, site, GetCachedThumbnail(entry.AssetPath, S.Friendly), links);
    }

    /// <summary>
    /// Connects a power pole, HV pylon, substation, or generator to the nearest compatible existing
    /// power node (including intermediate poles along existing power lines!) at any angle using wires only
    /// (never spawns duplicate pylons). Emits a clear error message if no compatible node is in range.
    /// </summary>
    public int ConnectPowerNodeAt(Vector3 nodePos, bool preferHv)
    {
        bool sourceIsSub = false;
        if (BuildingCard?.SelectedBuilding != null)
        {
            string sid = IslandAssetCatalog.Resolve(BuildingCard.SelectedBuilding.AssetPath).Id;
            sourceIsSub = sid.Contains("substation", StringComparison.OrdinalIgnoreCase);
        }

        // Generous interactive connect spans: 65 m for distribution poles, 140 m for HV pylons/substations
        float maxDistSpan = 65f;
        float maxHvSpan = 140f;
        Vector2 origin2 = new(nodePos.X, nodePos.Z);
        var candidates = new List<(Vector3 Pos, float Dist, bool UseHvWire)>();

        void Consider(Vector3 p, bool candIsHv, bool candIsSub)
        {
            float d = new Vector2(p.X, p.Z).DistanceTo(origin2);
            if (d < 4f) return;

            bool compatible;
            bool useHvWire;
            float allowedSpan;

            if (sourceIsSub)
            {
                // Substations accept BOTH HV transmission incoming lines AND local distribution outgoing lines
                compatible = true;
                useHvWire = candIsHv;
                allowedSpan = candIsHv ? maxHvSpan : maxDistSpan;
            }
            else if (preferHv)
            {
                // HV Pylons connect to HV pylons and substations
                compatible = candIsHv || candIsSub;
                useHvWire = true;
                allowedSpan = maxHvSpan;
            }
            else
            {
                // Small distribution poles connect to distribution poles and substations
                compatible = !candIsHv || candIsSub;
                useHvWire = false;
                allowedSpan = maxDistSpan;
            }

            if (!compatible || d > allowedSpan) return;
            if (HasDirectPowerLink(nodePos, p)) return;
            for (int i = 0; i < candidates.Count; i++)
                if (new Vector2(candidates[i].Pos.X - p.X, candidates[i].Pos.Z - p.Z).Length() < 4f) return;
            candidates.Add((p, d, useHvWire));
        }

        // 1. All standalone power buildings with overhead terminals (poles, HV pylons, substations)
        foreach (var b in Layout.Buildings)
        {
            if (b == null) continue;
            var entry = IslandAssetCatalog.Resolve(b.AssetPath);
            if (!BuildingCard.IsPowerAssetId(entry.Id)) continue;
            bool isHv = entry.Id.Contains("hv", StringComparison.OrdinalIgnoreCase);
            bool isSub = entry.Id.Contains("substation", StringComparison.OrdinalIgnoreCase);
            Consider(b.Position, isHv, isSub);
        }

        // 2. ALL compiled power poles & intermediate pylons along existing PowerLine networks
        if (Layout.Networks.Count > 0)
        {
            Func<Vector2, float> hAt = Terrain?.Gen != null ? Terrain.HeightAt : TerrainWorld.SampleGroundHeight;
            var compiled = NetworkBuilder.CompileNetworks(Layout.Networks, hAt);
            foreach (var tile in compiled.Tiles)
            {
                if (tile.NetworkKind != NetworkKind.PowerLine || tile.IsSpan) continue;
                bool isHv = tile.AssetPath == NetworkBuilder.PowerTowerHv;
                Consider(tile.Position, isHv, candIsSub: false);
            }
        }

        if (candidates.Count == 0)
        {
            float shownSpan = (preferHv || sourceIsSub) ? maxHvSpan : maxDistSpan;
            string msg = $"Cannot connect: no compatible power node within {shownSpan:0} m.";
            EmitStatus(msg);
            ShowTooltip(msg, S.Hostile);
            return 0;
        }

        candidates.Sort((a, b) => a.Dist.CompareTo(b.Dist));
        CommitNetworkDrag(
            NetworkKind.PowerLine,
            nodePos,
            candidates[0].Pos,
            snap15Override: false,
            useHv: candidates[0].UseHvWire,
            freeLength: true,
            wiresOnly: true);

        if (BuildingCard != null && BuildingCard.Visible)
        {
            if (BuildingCard.SelectedBuilding != null)
                ShowBuildingCardFor(BuildingCard.SelectedBuilding);
            else if (BuildingCard.SelectedIsPowerNode)
            {
                string path = preferHv ? NetworkBuilder.PowerTowerHv : NetworkBuilder.PowerPoleDist;
                BuildingCard.ShowForPowerNetworkNode(nodePos, preferHv, GetCachedThumbnail(path, S.RouteCyan), CountPowerLinksAt(nodePos));
            }
        }

        EmitStatus($"Connected power wire ({candidates[0].Dist:0} m span).");
        return 1;
    }

    private void DisconnectPowerNodeAt(Vector3 nodePos)
    {
        Vector2 p2 = new(nodePos.X, nodePos.Z);
        var toRemove = new List<string>();
        foreach (var net in Layout.Networks)
        {
            if (net == null || net.Kind != NetworkKind.PowerLine || net.Points == null) continue;
            foreach (var pt in net.Points)
            {
                Vector3 v = pt;
                if (new Vector2(v.X, v.Z).DistanceTo(p2) <= 5f)
                {
                    toRemove.Add(net.Id);
                    break;
                }
            }
        }
        foreach (string id in toRemove)
            UndoStack.Execute(new RemoveNetworkCommand(id), Layout);
        if (toRemove.Count > 0)
        {
            ApplyLayoutLive(skipTerrainRegrade: true);
            if (BuildingCard?.SelectedBuilding != null) ShowBuildingCardFor(BuildingCard.SelectedBuilding);
            else BuildingCard?.HideCard();
            EmitStatus($"Disconnected {toRemove.Count} power line(s).");
        }
    }

    private int CountPowerLinksAt(Vector3 nodePos)
    {
        Vector2 p2 = new(nodePos.X, nodePos.Z);
        int count = 0;
        foreach (var net in Layout.Networks)
        {
            if (net == null || net.Kind != NetworkKind.PowerLine || net.Points == null) continue;
            foreach (var pt in net.Points)
            {
                Vector3 v = pt;
                if (new Vector2(v.X, v.Z).DistanceTo(p2) <= 5f)
                {
                    count++;
                    break;
                }
            }
        }
        return count;
    }

    private bool HasDirectPowerLink(Vector3 a, Vector3 b)
    {
        Vector2 a2 = new(a.X, a.Z);
        Vector2 b2 = new(b.X, b.Z);
        foreach (var net in Layout.Networks)
        {
            if (net == null || net.Kind != NetworkKind.PowerLine || net.Points == null || net.Points.Count < 2) continue;
            bool hasA = false, hasB = false;
            foreach (var pt in net.Points)
            {
                Vector3 v = pt;
                if (new Vector2(v.X, v.Z).DistanceTo(a2) <= 5f) hasA = true;
                if (new Vector2(v.X, v.Z).DistanceTo(b2) <= 5f) hasB = true;
            }
            if (hasA && hasB) return true;
        }
        return false;
    }

    private static Button MakeStripButton(string text, Color accent, Action onPressed, bool primary = false)
    {
        var b = S.MakeButton(text, accent, primary);
        b.CustomMinimumSize = new Vector2(76, 32);
        b.AddThemeFontSizeOverride("font_size", 11);
        b.Pressed += onPressed;
        return b;
    }

    private void ReleaseSeedSpinFocus()
    {
        if (_seedSpin == null || !GodotObject.IsInstanceValid(_seedSpin)) return;
        _seedSpin.Apply();
        _seedSpin.GetLineEdit()?.ReleaseFocus();
        _seedSpin.ReleaseFocus();
    }

    private void ToggleCurveMode()
    {
        CurvedMode = !CurvedMode;
        if (!CurvedMode && _chainState == NetworkChainState.HasControl)
            _chainState = NetworkChainState.HasStart;
        RefreshToolbarState();
        EmitStatus(CurvedMode ? "Road/Network mode: CURVED (Start → Bend → End)" : "Road/Network mode: STRAIGHT (Start → End)");
    }

    private void ToggleFlipSide()
    {
        FlipSide = !FlipSide;
        RefreshToolbarState();
        EmitStatus($"Side orientation: {(FlipSide ? "FLIPPED" : "NORMAL")} (F)");
    }

    private void CycleAngleSnap()
    {
        _freeRotateActive = false;
        AngleSnapStepDeg = AngleSnapStepDeg switch
        {
            15f => 90f,
            90f => 0f,
            _ => 15f,
        };
        RefreshToolbarState();
    }

    private void OpenLoadLayoutPopup()
    {
        if (_loadLayoutPopup == null || _loadLayoutListBox == null) return;
        for (int i = _loadLayoutListBox.GetChildCount() - 1; i >= 0; i--)
            _loadLayoutListBox.GetChild(i).QueueFree();

        DirAccess.MakeDirRecursiveAbsolute(UserLayoutsDir);
        var files = new List<string>();
        using (var dir = DirAccess.Open(UserLayoutsDir))
        {
            if (dir != null)
            {
                dir.ListDirBegin();
                string fn = dir.GetNext();
                while (!string.IsNullOrEmpty(fn))
                {
                    if (!dir.CurrentIsDir() && fn.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                        files.Add($"{UserLayoutsDir}/{fn}");
                    fn = dir.GetNext();
                }
                dir.ListDirEnd();
            }
        }

        if (files.Count == 0)
        {
            _loadLayoutListBox.AddChild(S.MakeLabel("No saved island layouts found in user://layouts/.", 11, S.TextMuted));
        }
        else
        {
            files.Sort(StringComparer.OrdinalIgnoreCase);
            foreach (string path in files)
            {
                string p = path;
                string label = System.IO.Path.GetFileNameWithoutExtension(p);
                var btn = S.MakeButton(label, S.RouteCyan);
                btn.CustomMinimumSize = new Vector2(0, 32);
                btn.Pressed += () =>
                {
                    var loaded = IslandLayoutLoader.LoadFromFile(p);
                    if (loaded != null)
                    {
                        Layout = loaded;
                        UndoStack.Clear();
                        if (_seedSpin != null) _seedSpin.SetValueNoSignal(loaded.BaseMapSeed);
                        if (Terrain?.Gen == null || Terrain.Gen.Seed != loaded.BaseMapSeed)
                            LoadMapSeedRequested?.Invoke(loaded.BaseMapSeed);
                        ApplyLayoutLive();
                        RefreshToolbarState();
                        EmitStatus($"Loaded layout '{loaded.Name}' (Seed {loaded.BaseMapSeed}).");
                    }
                    _loadLayoutPopup.Visible = false;
                };
                _loadLayoutListBox.AddChild(btn);
            }
        }
        _loadLayoutPopup.Visible = true;
    }

    private void ToggleBulldoze()
    {
        if (BulldozeMode)
            DropTool();
        else
            SelectTool(new PaletteItem { Id = "bulldoze", Label = "Bulldoze", Kind = ToolKind.Bulldoze, AccentColor = S.Hostile });
    }

    private void RefreshToolbarState()
    {
        StyleToggle(_btnSnap, SnapEnabled, S.Friendly);
        StyleToggle(_btnCurb, CurbSnapEnabled, S.Friendly);
        if (_btnAngle != null)
        {
            _btnAngle.Text = AngleSnapStepDeg > 0f ? $"{AngleSnapStepDeg:0}°" : "FREE";
            StyleToggle(_btnAngle, AngleSnapStepDeg > 0f, S.RouteCyan);
        }
        if (_btnCurveMode != null)
        {
            _btnCurveMode.Text = CurvedMode ? "CURVED (C)" : "STRAIGHT (C)";
            StyleToggle(_btnCurveMode, CurvedMode, S.RouteCyan);
        }
        if (_btnFlip != null)
        {
            _btnFlip.Text = FlipSide ? "FLIPPED (F)" : "FLIP (F)";
            StyleToggle(_btnFlip, FlipSide, S.Unknown);
        }
        StyleToggle(_btnFlatten, AutoFlattenEnabled, S.HealthGood);
        StyleToggle(_btnBulldoze, BulldozeMode, S.Hostile);
        StyleToggle(_btnRuler, ActiveTool?.Kind == ToolKind.Ruler, S.RouteCyan);
        StyleToggle(_btnOverlayDepth, BathymetryOverlayEnabled, S.RouteCyan);
        StyleToggle(_btnOverlayContour, ContourOverlayEnabled, S.Unknown);
        StyleToggle(_btnOverlayLos, ActiveTool?.Kind == ToolKind.LosPreview || (_losOverlayNode != null && GodotObject.IsInstanceValid(_losOverlayNode)), S.HealthGood);

        if (_btnUndo != null) _btnUndo.Disabled = !UndoStack.CanUndo;
        if (_btnRedo != null) _btnRedo.Disabled = !UndoStack.CanRedo;
    }

    private static void StyleToggle(Button b, bool active, Color accent)
    {
        if (b == null) return;
        b.AddThemeStyleboxOverride("normal", S.ButtonBox(active ? accent : S.PanelBorder, active));
        b.AddThemeColorOverride("font_color", active ? S.TextPrimary : S.TextMuted);
    }

    private void RebuildCardGrid()
    {
        if (_cardGrid == null) return;
        _thumbGenVersion++;
        _cardButtons.Clear();
        _cardThumbRects.Clear();
        for (int i = _cardGrid.GetChildCount() - 1; i >= 0; i--)
            _cardGrid.GetChild(i).QueueFree();

        var filtered = _items.Where(it =>
        {
            if (it.Tab != ActiveTab) return false;
            if (ActiveFaction == FactionFilter.Neutral)
                return it.IsNeutralOnly || it.Tab is PaletteTab.Nature or PaletteTab.Terrain || it.Kind is ToolKind.Network or ToolKind.SurfacePad or ToolKind.TerrainBrush;
            if (ActiveFaction is FactionFilter.Blue or FactionFilter.Red)
                return !it.IsNeutralOnly;
            return true;
        }).ToList();

        if (_paletteCountLbl != null)
            _paletteCountLbl.Text = $"{filtered.Count} ITEMS · 1-CLICK TO PLACE";

        foreach (var item in filtered)
        {
            var cardBtn = new Button
            {
                CustomMinimumSize = new Vector2(96, 108),
                FocusMode = FocusModeEnum.None,
                TooltipText = GetItemTooltip(item),
            };
            bool selected = ActiveTool != null && string.Equals(ActiveTool.Id, item.Id, StringComparison.OrdinalIgnoreCase);
            cardBtn.AddThemeStyleboxOverride("normal", S.ButtonBox(selected ? S.HealthGood : S.PanelBorder, selected));
            cardBtn.AddThemeStyleboxOverride("hover", S.ButtonBox(item.AccentColor, true));
            cardBtn.AddThemeStyleboxOverride("pressed", S.ButtonBox(Colors.White, true));

            var vbox = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            vbox.SetAnchorsPreset(LayoutPreset.FullRect);
            vbox.OffsetLeft = 4;
            vbox.OffsetRight = -4;
            vbox.OffsetTop = 4;
            vbox.OffsetBottom = -4;
            vbox.AddThemeConstantOverride("separation", 3);
            cardBtn.AddChild(vbox);

            string previewPath = ResolvePreviewAssetPath(item);
            Texture2D initialTex = _thumbCache.TryGetValue(previewPath, out var cached)
                ? cached
                : BuildFallbackThumbnail(item.Id, item.AccentColor);

            var thumb = new TextureRect
            {
                CustomMinimumSize = new Vector2(ThumbnailSizePx, ThumbnailSizePx),
                SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                Texture = initialTex,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            vbox.AddChild(thumb);

            var lbl = S.MakeLabel(item.Label, 9, S.TextPrimary);
            lbl.HorizontalAlignment = HorizontalAlignment.Center;
            lbl.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            lbl.ClipText = true;
            lbl.CustomMinimumSize = new Vector2(88, 15);
            lbl.MouseFilter = MouseFilterEnum.Ignore;
            vbox.AddChild(lbl);

            var captured = item;
            cardBtn.Pressed += () => SelectTool(captured);

            // Allow one-click deletion of custom user-saved stamps
            if (item.Kind == ToolKind.Stamp && CompoundStamps.IsUserStamp(item.StampId))
            {
                var delBtn = new Button
                {
                    Text = "×",
                    FocusMode = FocusModeEnum.None,
                    TooltipText = $"Delete custom stamp '{item.Label}'",
                    CustomMinimumSize = new Vector2(18, 18),
                };
                delBtn.SetAnchorsAndOffsetsPreset(LayoutPreset.TopRight);
                delBtn.OffsetLeft = -20;
                delBtn.OffsetTop = 2;
                delBtn.OffsetRight = -2;
                delBtn.OffsetBottom = 20;
                delBtn.AddThemeStyleboxOverride("normal", S.ButtonBox(S.Hostile, true));
                delBtn.AddThemeFontSizeOverride("font_size", 11);
                string sid = item.StampId;
                string slbl = item.Label;
                delBtn.Pressed += () =>
                {
                    ConfirmDestructiveAction(
                        "CONFIRM DELETE STAMP",
                        $"Permanently delete custom stamp '{slbl}'?",
                        () =>
                        {
                            if (CompoundStamps.DeleteUserStamp(sid))
                            {
                                if (ActiveTool?.StampId == sid) DropTool();
                                BuildPaletteCatalog();
                                RebuildCardGrid();
                                EmitStatus($"Deleted custom stamp '{slbl}'.");
                            }
                        });
                };
                cardBtn.AddChild(delBtn);
            }

            _cardGrid.AddChild(cardBtn);
            _cardButtons[item.Id] = cardBtn;
            _cardThumbRects[item.Id] = thumb;
        }

        if (IsInsideTree() && IsVisibleInTree())
            Callable.From(() => { _ = EnsureVisibleThumbnailsAsync(); }).CallDeferred();
    }

    private void HighlightSelectedCard()
    {
        foreach (var kv in _cardButtons)
        {
            if (!GodotObject.IsInstanceValid(kv.Value)) continue;
            bool selected = ActiveTool != null && string.Equals(ActiveTool.Id, kv.Key, StringComparison.OrdinalIgnoreCase);
            kv.Value.AddThemeStyleboxOverride("normal", S.ButtonBox(selected ? S.HealthGood : S.PanelBorder, selected));
        }
    }

    private void ShowTooltip(string text, Color border)
    {
        if (_tooltipPanel == null || _tooltipLbl == null) return;
        _tooltipLbl.Text = text;
        _tooltipPanel.AddThemeStyleboxOverride("panel", S.PanelBox(border, S.PanelBgDeep, 4, 6));
        _tooltipPanel.Visible = true;
    }

    private void HideTooltip()
    {
        if (_tooltipPanel != null) _tooltipPanel.Visible = false;
    }

    private void PositionTooltipNear(Vector2 mousePos)
    {
        if (_tooltipPanel == null || !_tooltipPanel.Visible) return;
        Vector2 sz = _tooltipPanel.GetCombinedMinimumSize();
        float tipW = MathF.Max(MathF.Max(_tooltipPanel.Size.X, sz.X), 120f);
        float tipH = MathF.Max(MathF.Max(_tooltipPanel.Size.Y, sz.Y), 26f);
        Vector2 vp = GetViewportRect().Size;
        float x = Mathf.Clamp(mousePos.X + 18f, 8f, MathF.Max(8f, vp.X - tipW - 8f));
        float y = Mathf.Clamp(mousePos.Y - tipH - 12f, 8f, MathF.Max(8f, vp.Y - tipH - 8f));
        _tooltipPanel.Position = new Vector2(x, y);
    }

    private void EmitStatus(string msg)
    {
        if (_standaloneStatusLbl != null)
            _standaloneStatusLbl.Text = msg;
        StatusChanged?.Invoke(msg);
    }

    private SnapOptions BuildSnapOptions()
    {
        Func<Vector2, float> heightAt = Terrain?.Gen != null ? Terrain.HeightAt : TerrainWorld.SampleGroundHeight;
        var compiled = CurbSnapEnabled && Layout.Networks.Count > 0
            ? NetworkBuilder.CompileNetworks(Layout.Networks, heightAt)
            : null;
        return new SnapOptions
        {
            GridStepM = SnapEnabled ? 2f : 0f,
            SnapAngleStepDeg = _freeRotateActive ? 0f : AngleSnapStepDeg,
            SnapToRoadCurb = CurbSnapEnabled && compiled != null && compiled.RoadSegments.Count > 0,
            RoadSegments = compiled?.RoadSegments,
        };
    }

    // =========================================================================
    // Offscreen SubViewport 80x80 glTF Thumbnail Renderer
    // =========================================================================

    private void BuildThumbnailViewport()
    {
        _thumbViewport = new SubViewport
        {
            Name = "ThumbSubViewport",
            Size = new Vector2I(ThumbnailSizePx, ThumbnailSizePx),
            OwnWorld3D = true,
            TransparentBg = false,
            RenderTargetClearMode = SubViewport.ClearMode.Always,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled,
            Msaa3D = Viewport.Msaa.Msaa2X,
        };

        var env = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color,
            BackgroundColor = new Color(0.055f, 0.088f, 0.125f, 1f),
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            AmbientLightColor = new Color(0.75f, 0.85f, 0.95f),
            AmbientLightEnergy = 1.0f,
        };
        _thumbViewport.AddChild(new WorldEnvironment { Environment = env });

        var sun = new DirectionalLight3D
        {
            LightEnergy = 1.5f,
            RotationDegrees = new Vector3(-42f, 38f, 0f),
        };
        _thumbViewport.AddChild(sun);

        _thumbCam = new Camera3D
        {
            Fov = 32f,
            Near = 0.2f,
            Far = 1000f,
        };
        _thumbViewport.AddChild(_thumbCam);

        _thumbStage = new Node3D { Name = "ThumbStage" };
        _thumbViewport.AddChild(_thumbStage);
        AddChild(_thumbViewport);
    }

    private async Task<Texture2D> RenderGltfThumbnailAsync(string assetPath)
    {
        if (_thumbViewport == null || !GodotObject.IsInstanceValid(_thumbViewport) || !IsInsideTree())
            return null;

        for (int i = _thumbStage.GetChildCount() - 1; i >= 0; i--)
        {
            var c = _thumbStage.GetChild(i);
            _thumbStage.RemoveChild(c);
            c.QueueFree();
        }

        var inst = SiteAssetHooks.InstantiateAsset(assetPath, Vector3.Zero);
        if (inst == null) return null;
        _thumbStage.AddChild(inst);

        Aabb bounds = ComputeHierarchyAabb(inst);
        Vector3 center = bounds.GetCenter();
        float radius = MathF.Max(bounds.Size.Length() * 0.5f, 2f);
        float dist = radius / MathF.Tan(Mathf.DegToRad(_thumbCam.Fov * 0.5f)) * 1.15f;

        Vector3 camDir = new Vector3(0.68f, 0.52f, 0.68f).Normalized();
        _thumbCam.GlobalPosition = center + camDir * dist;
        _thumbCam.LookAt(center, Vector3.Up);
        _thumbCam.Current = true;

        _thumbViewport.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

        Image img = _thumbViewport.GetTexture()?.GetImage();
        _thumbStage.RemoveChild(inst);
        inst.QueueFree();

        if (img == null || img.IsEmpty() || img.GetWidth() <= 0)
            return null;

        return ImageTexture.CreateFromImage(img);
    }

    private static Aabb ComputeHierarchyAabb(Node3D root)
    {
        bool hasAny = false;
        Aabb combined = new(Vector3.Zero, Vector3.One);
        Transform3D invRoot = root.GlobalTransform.AffineInverse();

        void Walk(Node n)
        {
            if (n is MeshInstance3D mi && mi.Visible && mi.Mesh != null)
            {
                Aabb local = mi.Mesh.GetAabb();
                Transform3D rel = invRoot * mi.GlobalTransform;
                Aabb xform = rel * local;
                combined = hasAny ? combined.Merge(xform) : xform;
                hasAny = true;
            }
            foreach (Node ch in n.GetChildren())
                Walk(ch);
        }

        Walk(root);
        return combined;
    }

    private static Texture2D BuildFallbackThumbnail(string key, Color accent)
    {
        var img = Image.CreateEmpty(ThumbnailSizePx, ThumbnailSizePx, false, Image.Format.Rgba8);
        Color bg = new(0.055f, 0.088f, 0.125f, 1f);
        Color border = new(accent.R * 0.65f, accent.G * 0.65f, accent.B * 0.65f, 1f);
        Color grid = new(0.11f, 0.18f, 0.24f, 1f);
        Color fill = new(accent.R * 0.85f, accent.G * 0.85f, accent.B * 0.85f, 1f);

        img.Fill(bg);
        for (int x = 0; x < ThumbnailSizePx; x++)
        {
            img.SetPixel(x, 0, border);
            img.SetPixel(x, ThumbnailSizePx - 1, border);
            if (x % 16 == 0)
                for (int y = 2; y < ThumbnailSizePx - 2; y++) img.SetPixel(x, y, grid);
        }
        for (int y = 0; y < ThumbnailSizePx; y++)
        {
            img.SetPixel(0, y, border);
            img.SetPixel(ThumbnailSizePx - 1, y, border);
            if (y % 16 == 0)
                for (int x = 2; x < ThumbnailSizePx - 2; x++) img.SetPixel(x, y, grid);
        }

        // Draw descriptive shape icons for Terrain Sculpt, Pattern, Paint, Tree, and Delete brushes
        if (key != null && key.StartsWith("ter_", StringComparison.OrdinalIgnoreCase))
        {
            DrawTerrainBrushIcon(img, key, fill, Colors.White);
            return ImageTexture.CreateFromImage(img);
        }

        // Draw deterministic isometric icon block representing the asset silhouette
        uint hash = SiteAssetHooks.StableHash(key ?? "asset");
        int w = 22 + (int)(hash % 24);
        int h = 18 + (int)((hash >> 8) % 24);
        int x0 = (ThumbnailSizePx - w) / 2;
        int y0 = (ThumbnailSizePx - h) / 2;
        for (int y = y0; y < y0 + h; y++)
        for (int x = x0; x < x0 + w; x++)
            img.SetPixel(x, y, (x == x0 || y == y0 || x == x0 + w - 1 || y == y0 + h - 1) ? Colors.White : fill);

        return ImageTexture.CreateFromImage(img);
    }

    private static void DrawTerrainBrushIcon(Image img, string key, Color fill, Color hi)
    {
        int s = ThumbnailSizePx;
        Color dim = new(fill.R * 0.45f, fill.G * 0.45f, fill.B * 0.45f, 1f);

        void Plot(int x, int y, Color c)
        {
            if (x >= 2 && x < s - 2 && y >= 2 && y < s - 2)
                img.SetPixel(x, y, c);
        }
        void FillUnder(Func<int, int> yOfX)
        {
            for (int x = 8; x < s - 8; x++)
            {
                int topY = Math.Clamp(yOfX(x), 12, s - 12);
                for (int y = topY; y < s - 10; y++)
                    Plot(x, y, y <= topY + 2 ? hi : (y <= topY + 6 ? fill : dim));
            }
        }
        void DrawArrow(int cx, int cy, bool up)
        {
            int dir = up ? -1 : 1;
            for (int i = 0; i < 16; i++)
            {
                int y = cy + dir * i;
                Plot(cx, y, hi); Plot(cx - 1, y, hi); Plot(cx + 1, y, hi);
            }
            int tipY = cy + dir * 16;
            for (int d = 0; d <= 7; d++)
            {
                int y = tipY - dir * d;
                for (int dx = -d; dx <= d; dx++)
                    Plot(cx + dx, y, hi);
            }
        }
        void DrawCircle(int cx, int cy, int r, Color c, bool filled)
        {
            for (int y = cy - r; y <= cy + r; y++)
            for (int x = cx - r; x <= cx + r; x++)
            {
                int d2 = (x - cx) * (x - cx) + (y - cy) * (y - cy);
                if (filled ? d2 <= r * r : (d2 <= r * r && d2 >= (r - 2) * (r - 2)))
                    Plot(x, y, c);
            }
        }

        switch (key.ToLowerInvariant())
        {
            case "ter_raise":
                FillUnder(x => { float t = (x - s * 0.5f) / 24f; return (int)(62 - 26f * MathF.Exp(-t * t * 1.4f)); });
                DrawArrow(s / 2, 32, up: true);
                break;
            case "ter_lower":
                FillUnder(x => { float t = (x - s * 0.5f) / 22f; return (int)(38 + 24f * MathF.Exp(-t * t * 1.5f)); });
                DrawArrow(s / 2, 16, up: false);
                break;
            case "ter_smooth":
                FillUnder(x => (int)(46 + 10f * MathF.Sin((x - 8) / 14f)));
                break;
            case "ter_flatten":
                FillUnder(x => { float d = MathF.Abs(x - s * 0.5f); return d < 18f ? 42 : (int)(42 + (d - 18f) * 1.1f); });
                for (int x = 16; x < s - 16; x++) { Plot(x, 34, hi); Plot(x, 35, hi); }
                break;
            case "ter_ramp":
                FillUnder(x => (int)Mathf.Lerp(64f, 22f, (x - 8f) / (s - 16f)));
                break;
            case "ter_ripples":
                DrawCircle(s / 2, s / 2, 28, fill, false);
                DrawCircle(s / 2, s / 2, 19, hi, false);
                DrawCircle(s / 2, s / 2, 10, fill, false);
                DrawCircle(s / 2, s / 2, 3, hi, true);
                break;
            case "ter_ridges":
                FillUnder(x =>
                {
                    float u = (x - 8f) / (s - 16f);
                    float p1 = MathF.Max(0f, 1f - MathF.Abs(u - 0.30f) * 3.8f);
                    float p2 = MathF.Max(0f, 1f - MathF.Abs(u - 0.68f) * 3.4f);
                    return (int)(64 - MathF.Max(p1, p2) * 42f);
                });
                break;
            case "ter_terraces":
                FillUnder(x =>
                {
                    int step = (x - 8) / 16;
                    return 62 - step * 11;
                });
                break;
            case "ter_noise":
                FillUnder(x => (int)(48 - 14f * MathF.Sin(x * 0.25f) - 9f * MathF.Cos(x * 0.63f) - 5f * MathF.Sin(x * 1.1f)));
                break;
            case "ter_crater":
                FillUnder(x =>
                {
                    float nd = MathF.Abs(x - s * 0.5f) / 26f;
                    if (nd < 0.62f) return (int)(48 + MathF.Cos(nd / 0.62f * MathF.PI * 0.5f) * 16f);
                    if (nd < 1.0f) return (int)(48 - MathF.Sin((nd - 0.62f) / 0.38f * MathF.PI) * 14f);
                    return 48;
                });
                break;
            case "ter_paint_trees":
                void DrawPine(int cx, int baseY, int h, int w)
                {
                    for (int dy = 0; dy < 8; dy++) { Plot(cx, baseY - dy, new Color(0.45f, 0.30f, 0.18f)); Plot(cx + 1, baseY - dy, new Color(0.45f, 0.30f, 0.18f)); }
                    for (int row = 0; row < h; row++)
                    {
                        int halfW = Math.Max(1, (int)(w * (1f - row / (float)h)));
                        int y = baseY - 6 - row;
                        for (int dx = -halfW; dx <= halfW; dx++)
                            Plot(cx + dx, y, row % 4 == 0 ? hi : fill);
                    }
                }
                DrawPine(26, 62, 28, 12);
                DrawPine(54, 62, 26, 11);
                DrawPine(40, 66, 36, 15);
                break;
            case "ter_delete_brush":
                DrawCircle(s / 2, s / 2, 26, fill, false);
                for (int i = -16; i <= 16; i++)
                {
                    for (int t = -2; t <= 2; t++)
                    {
                        Plot(s / 2 + i + t, s / 2 + i, hi);
                        Plot(s / 2 + i + t, s / 2 - i, hi);
                    }
                }
                break;
            default:
                // Texture paint swatch circle + subtle stipple + border
                DrawCircle(s / 2, s / 2, 24, fill, true);
                DrawCircle(s / 2, s / 2, 25, hi, false);
                if (key.Contains("erase", StringComparison.OrdinalIgnoreCase))
                {
                    for (int i = -14; i <= 14; i++)
                    {
                        Plot(s / 2 + i, s / 2 - i, hi);
                        Plot(s / 2 + i + 1, s / 2 - i, hi);
                    }
                }
                break;
        }
    }

    private static string GetItemTooltip(PaletteItem item)
    {
        if (item == null) return "";
        if (item.Kind == ToolKind.TerrainBrush)
        {
            return item.BrushKind switch
            {
                TerrainBrushKind.Raise => "Raise terrain height (hold Shift+LMB to auto-raise in place).",
                TerrainBrushKind.Lower => "Lower terrain height to carve valleys, lakes, or harbors (Shift+LMB to hold).",
                TerrainBrushKind.Smooth => "Smooth out jagged slopes and rough ridges.",
                TerrainBrushKind.Flatten => "Level terrain smoothly to the elevation clicked on press.",
                TerrainBrushKind.Ramp => "Drag from start elevation to end elevation to grade a smooth ramp.",
                TerrainBrushKind.Ripples => "Stamp concentric wave/dune ripples (uses Pattern Scale slider).",
                TerrainBrushKind.Ridges => "Sculpt sharp mountain ridges and crests.",
                TerrainBrushKind.Terraces => "Step terrain into tiered plateau terraces.",
                TerrainBrushKind.NoiseErode => "Add organic craggy hillside roughness and erosion.",
                TerrainBrushKind.Crater => "Stamp an impact or volcanic crater with a raised rim.",
                TerrainBrushKind.PaintGrass => "Paint lush green meadow grass onto the terrain.",
                TerrainBrushKind.PaintDry => "Paint dry golden meadow / scrub grass.",
                TerrainBrushKind.PaintDirt => "Paint compacted dirt / gravel ground texture.",
                TerrainBrushKind.PaintSand => "Paint coastal beach sand texture.",
                TerrainBrushKind.PaintRock => "Paint exposed grey-brown cliff rock texture.",
                TerrainBrushKind.PaintErase => "Erase painted texture overrides back to natural island terrain.",
                TerrainBrushKind.PaintTrees => "Paint live trees using the selected Species dropdown & Intensity density.",
                TerrainBrushKind.DeleteBrush => "Hold LMB to sweep-delete trees, buildings, roads, fences & surface pads.",
                _ => item.Label,
            };
        }
        if (item.Kind == ToolKind.SurfacePad)
            return $"{item.Label}: Click two corners to lay a unified 4 m tile foundation pad (R / Shift+Wheel to rotate).";
        if (item.Kind == ToolKind.Network)
            return $"{item.Label}: Click to start & chain segments (C toggles Straight/Curved, F flips, Right-click ends).";
        if (item.Kind == ToolKind.Stamp)
            return $"{item.Label}: One-click reusable compound prefab stamp (R / Shift+Wheel to rotate).";
        return $"{item.Label}: Click to place (R / Shift+Wheel to rotate, Right-click to cancel).";
    }

    private static string ResolvePreviewAssetPath(PaletteItem item)
    {
        if (item == null) return "";
        if (!string.IsNullOrEmpty(item.AssetPath)) return item.AssetPath;
        if (item.Kind == ToolKind.Stamp)
        {
            var stamp = CompoundStamps.Find(item.StampId);
            return stamp?.PreviewAssetPath ?? "";
        }
        return "";
    }

    private static string SanitizeFileName(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "custom_layout";
        var chars = new List<char>(raw.Length);
        foreach (char c in raw.Trim().ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(c) || c == '_' || c == '-')
                chars.Add(c);
            else if (c == ' ')
                chars.Add('_');
        }
        return chars.Count > 0 ? new string(chars.ToArray()) : "custom_layout";
    }

    // =========================================================================
    // 4-Tab Palette Catalog Definition
    // =========================================================================

    private void BuildPaletteCatalog()
    {
        _items.Clear();

        void Net(string id, string label, NetworkKind kind, string previewAsset, bool hv = false, bool quay = false, bool noEndcap = false)
            => _items.Add(new PaletteItem
            {
                Id = id, Label = label, Tab = PaletteTab.Infrastructure, Kind = ToolKind.Network,
                NetworkKind = kind, AssetPath = previewAsset, NetworkUseHv = hv, NetworkIsQuay = quay, NetworkNoEndcap = noEndcap,
                AccentColor = S.RouteCyan,
            });

        void Asset(string id, string label, PaletteTab tab, string assetId, Color accent, bool neutralOnly = false)
            => _items.Add(new PaletteItem
            {
                Id = id, Label = label, Tab = tab, Kind = ToolKind.Asset,
                AssetPath = IslandAssetCatalog.Resolve(assetId).AssetPath,
                AccentColor = accent, IsNeutralOnly = neutralOnly,
            });

        // --- TAB 0: INFRASTRUCTURE ---
        Net("net_island_road", "Island Road", NetworkKind.IslandRoad, NetworkBuilder.RoadAsphaltStraight);
        Net("net_asphalt", "Asphalt Road", NetworkKind.AsphaltRoad, NetworkBuilder.RoadAsphaltStraight);
        Net("net_dirt", "Dirt Track", NetworkKind.DirtRoad, NetworkBuilder.RoadDirtStraight);
        Net("net_power", "Power Line", NetworkKind.PowerLine, NetworkBuilder.PowerPoleDist);
        Net("net_power_hv", "HV Pylon Line", NetworkKind.PowerLine, NetworkBuilder.PowerTowerHv, hv: true);
        Asset("infra_pole_dist", "Power Pole", PaletteTab.Infrastructure, "power_pole_dist", S.RouteCyan);
        Asset("infra_tower_hv", "HV Pylon", PaletteTab.Infrastructure, "power_tower_hv", S.RouteCyan);
        Net("net_fence", "Security Fence", NetworkKind.PerimeterFence, NetworkBuilder.FenceStraight20m);
        Asset("infra_gate", "Security Gate", PaletteTab.Infrastructure, "checkpoint_gate", S.RouteCyan);
        Net("net_pier", "Pier Finger", NetworkKind.PierQuay, NetworkBuilder.PierStraight);
        Net("net_quay", "Quay Wall", NetworkKind.PierQuay, NetworkBuilder.QuayWallStraight, quay: true);
        Net("net_breakwater", "Breakwater", NetworkKind.Breakwater, NetworkBuilder.BreakwaterStraight, noEndcap: true);
        Asset("infra_bw_endcap", "Breakwater Light", PaletteTab.Infrastructure, "breakwater_endcap", S.RouteCyan);
        Net("net_runway", "Runway Strip", NetworkKind.Runway, NetworkBuilder.RunwayThreshold);
        Net("net_taxiway", "Taxiway", NetworkKind.Taxiway, NetworkBuilder.TaxiwayStraight);
        Asset("infra_substation", "Substation", PaletteTab.Infrastructure, "power_substation_small", S.RouteCyan);
        Asset("infra_gen_lg", "Diesel Gen L", PaletteTab.Infrastructure, "diesel_generator_large", S.RouteCyan);
        Asset("infra_apron", "Apron Pad", PaletteTab.Infrastructure, "apron_pad", S.RouteCyan);

        // --- TAB 4: SURFACES / FOUNDATION PADS ---
        void Surface(string id, string label, SurfacePadKind kind, string previewAssetId, Color accent)
            => _items.Add(new PaletteItem
            {
                Id = id, Label = label, Tab = PaletteTab.Surfaces, Kind = ToolKind.SurfacePad,
                SurfaceKind = kind, AssetPath = IslandAssetCatalog.Resolve(previewAssetId).AssetPath,
                AccentColor = accent,
            });
        Surface("surf_concrete", "Concrete Apron", SurfacePadKind.ConcreteApron, "apron_pad", S.RouteCyan);
        Surface("surf_tarmac", "Base Tarmac", SurfacePadKind.BaseTarmac, "road_asphalt_straight_20m", S.Friendly);
        Surface("surf_gravel", "Gravel Yard", SurfacePadKind.CompactedGravel, "road_dirt_straight_20m", S.Unknown);
        Surface("surf_dirt", "Hardpack Dirt", SurfacePadKind.HardpackDirt, "road_dirt_straight_20m", S.Neutral);

        // --- TAB 5: TERRAIN SCULPT, PATTERNS & TEXTURE PAINT ---
        void Brush(string id, string label, TerrainBrushKind kind, Color accent)
            => _items.Add(new PaletteItem
            {
                Id = id, Label = label, Tab = PaletteTab.Terrain, Kind = ToolKind.TerrainBrush,
                BrushKind = kind, AccentColor = accent,
            });
        Brush("ter_raise", "Raise", TerrainBrushKind.Raise, S.HealthGood);
        Brush("ter_lower", "Lower", TerrainBrushKind.Lower, S.Hostile);
        Brush("ter_smooth", "Smooth", TerrainBrushKind.Smooth, S.RouteCyan);
        Brush("ter_flatten", "Flatten", TerrainBrushKind.Flatten, S.Friendly);
        Brush("ter_ramp", "Ramp / Slope", TerrainBrushKind.Ramp, S.Unknown);
        Brush("ter_ripples", "Ripples", TerrainBrushKind.Ripples, S.RouteCyan);
        Brush("ter_ridges", "Ridges", TerrainBrushKind.Ridges, S.Unknown);
        Brush("ter_terraces", "Terraces", TerrainBrushKind.Terraces, S.Friendly);
        Brush("ter_noise", "Noise / Erode", TerrainBrushKind.NoiseErode, S.Neutral);
        Brush("ter_crater", "Crater", TerrainBrushKind.Crater, S.Hostile);
        Brush("ter_p_grass", "Paint Grass", TerrainBrushKind.PaintGrass, S.HealthGood);
        Brush("ter_p_dry", "Paint Dry", TerrainBrushKind.PaintDry, S.Unknown);
        Brush("ter_p_dirt", "Paint Dirt", TerrainBrushKind.PaintDirt, new Color(0.72f, 0.52f, 0.32f));
        Brush("ter_p_sand", "Paint Sand", TerrainBrushKind.PaintSand, new Color(0.92f, 0.84f, 0.56f));
        Brush("ter_p_rock", "Paint Rock", TerrainBrushKind.PaintRock, new Color(0.65f, 0.68f, 0.72f));
        Brush("ter_p_erase", "Erase Paint", TerrainBrushKind.PaintErase, S.TextMuted);
        Brush("ter_paint_trees", "Paint Trees", TerrainBrushKind.PaintTrees, new Color(0.24f, 0.76f, 0.34f));
        Brush("ter_delete_brush", "Delete Brush", TerrainBrushKind.DeleteBrush, S.Hostile);

        // --- TAB 1: BUILDINGS ---
        Asset("bld_hq", "Command HQ", PaletteTab.Buildings, "military_hq", S.Friendly);
        Asset("bld_barracks_l", "Barracks L", PaletteTab.Buildings, "barracks_large", S.Friendly);
        Asset("bld_barracks_m", "Barracks L-Shp", PaletteTab.Buildings, "barracks_lshape", S.Friendly);
        Asset("bld_barracks_s", "Barracks S", PaletteTab.Buildings, "barracks_small", S.Friendly);
        Asset("bld_hangar_l", "Hangar Large", PaletteTab.Buildings, "hangar_large", S.Friendly);
        Asset("bld_hangar_m", "Hangar Med", PaletteTab.Buildings, "hangar_medium", S.Friendly);
        Asset("bld_hangar_s", "Hangar Small", PaletteTab.Buildings, "hangar_small", S.Friendly);
        Asset("bld_atc_main", "ATC Main", PaletteTab.Buildings, "atc_tower_main", S.Friendly);
        Asset("bld_atc_cmp", "ATC Compact", PaletteTab.Buildings, "atc_tower_compact", S.Friendly);
        Asset("bld_ammo", "Ammo Igloo", PaletteTab.Buildings, "ammo_igloo", S.Unknown);
        Asset("bld_fuel_lg", "Fuel Tank L", PaletteTab.Buildings, "silo_fuel_large", S.Unknown);
        Asset("bld_fuel_tw", "Fuel Twin", PaletteTab.Buildings, "silo_fuel_twin", S.Unknown);
        Asset("bld_bulk", "Bulk Silos", PaletteTab.Buildings, "silo_bulk_tall", S.Unknown);
        Asset("bld_wh_lg", "Warehouse L", PaletteTab.Buildings, "warehouse_large", S.Unknown);
        Asset("bld_wh_md", "Warehouse M", PaletteTab.Buildings, "warehouse_medium", S.Unknown);
        Asset("bld_rad_tall", "Tall Radome", PaletteTab.Buildings, "radome_tower_tall", S.Friendly);
        Asset("bld_rad_med", "Med Radome", PaletteTab.Buildings, "radome_pedestal_med", S.Friendly);
        Asset("bld_rad_bnk", "Radome Bunker", PaletteTab.Buildings, "radome_bunker_cluster", S.Friendly);
        Asset("bld_drydock", "Graving Dock", PaletteTab.Buildings, "drydock_graving", S.RouteCyan);
        Asset("bld_gantry", "Gantry Shed", PaletteTab.Buildings, "shipyard_gantry_shed", S.RouteCyan);
        Asset("bld_slipway", "Slipway", PaletteTab.Buildings, "slipway_cradle", S.RouteCyan);
        Asset("bld_crane_b", "STS Crane Blue", PaletteTab.Buildings, "crane_sts_blue", S.RouteCyan);
        Asset("bld_crane_o", "STS Crane Org", PaletteTab.Buildings, "crane_sts_orange", S.Unknown);
        Asset("bld_house_s", "Coastal House", PaletteTab.Buildings, "coastal_house_small", S.Neutral, neutralOnly: true);
        Asset("bld_house_m", "House 2-Story", PaletteTab.Buildings, "coastal_house_med", S.Neutral, neutralOnly: true);
        Asset("bld_jetty", "Fishing Jetty", PaletteTab.Buildings, "fishing_jetty_wood", S.Neutral, neutralOnly: true);

        // --- TAB 2: NATURE & COASTAL DRESSING ---
        Asset("nat_lighthouse", "Lighthouse", PaletteTab.Nature, "coastal_lighthouse", S.Neutral, neutralOnly: true);
        Asset("nat_buoy_r", "Buoy Red", PaletteTab.Nature, "buoy_channel_red", S.Hostile, neutralOnly: true);
        Asset("nat_buoy_g", "Buoy Green", PaletteTab.Nature, "buoy_channel_green", S.HealthGood, neutralOnly: true);
        Asset("nat_buoy_y", "MCM Buoy", PaletteTab.Nature, "buoy_mcm_yellow", S.Unknown, neutralOnly: true);
        Asset("nat_barge", "Fuel Barge", PaletteTab.Nature, "fuel_barge_dumb", S.Unknown, neutralOnly: true);
        Asset("nat_rig", "Offshore Rig", PaletteTab.Nature, "offshore_platform", S.RouteCyan, neutralOnly: true);
        Asset("nat_tug", "Harbor Tug", PaletteTab.Nature, "harbor_tug_small", S.Neutral, neutralOnly: true);
        Asset("nat_raft", "Life Raft", PaletteTab.Nature, "life_raft_orange", S.Unknown, neutralOnly: true);

        // --- TAB 3: MILITARY & COMPOUND STAMPS ---
        Asset("mil_revet", "EABO Revetment", PaletteTab.Military, "revetment_u_vehicle", S.HealthGood);
        Asset("mil_helipad", "Helipad", PaletteTab.Military, "helipad_concrete", S.HealthGood);
        Asset("mil_tower", "Guard Tower", PaletteTab.Military, "guard_tower", S.Friendly);
        Asset("mil_gate", "Checkpoint Gate", PaletteTab.Military, "checkpoint_gate", S.Friendly);
        Asset("mil_comms", "Comms Mast", PaletteTab.Military, "comms_mast_lattice", S.Friendly);
        Asset("mil_satcom", "SATCOM ISO", PaletteTab.Military, "satcom_terminal_iso", S.Friendly);
        Asset("mil_gen_mob", "Mobile Gen", PaletteTab.Military, "diesel_generator_mobile", S.Unknown);
        Asset("mil_tug", "Tow Tractor", PaletteTab.Military, "tow_tractor", S.Unknown);
        Asset("mil_gpu", "GPU Cart", PaletteTab.Military, "gpu_cart", S.Unknown);
        Asset("mil_dolly", "Ordnance Dolly", PaletteTab.Military, "ordnance_dolly", S.Unknown);
        Asset("mil_cont_b", "Container Blue", PaletteTab.Military, "container_blue", S.Friendly);
        Asset("mil_cont_o", "Container Org", PaletteTab.Military, "container_orange", S.Unknown);

        // Add all Built-In & User Compound Stamps to MILITARY / BUILDINGS tabs
        foreach (var stamp in CompoundStamps.GetAll())
        {
            PaletteTab tab = string.Equals(stamp.CategoryTab, "BUILDINGS", StringComparison.OrdinalIgnoreCase)
                ? PaletteTab.Buildings
                : PaletteTab.Military;
            _items.Add(new PaletteItem
            {
                Id = $"stamp_{stamp.Id}",
                Label = stamp.DisplayName,
                Tab = tab,
                Kind = ToolKind.Stamp,
                StampId = stamp.Id,
                AssetPath = stamp.PreviewAssetPath,
                IsNeutralOnly = stamp.PrimaryRole == SiteRole.Civilian,
                AccentColor = stamp.PrimaryRole == SiteRole.Civilian ? S.Neutral : S.HealthGood,
            });
        }
    }
}
