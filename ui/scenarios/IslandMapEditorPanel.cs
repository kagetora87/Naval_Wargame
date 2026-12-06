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
    private readonly Button[] _tabBtns = new Button[5];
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

    private Button _btnSnap, _btnCurb, _btnAngle, _btnCurveMode, _btnFlip, _btnFlatten, _btnBulldoze, _btnUndo, _btnRedo;
    private bool _freeRotateActive;

    private enum NetworkChainState { Idle, HasStart, HasControl }
    private NetworkChainState _chainState = NetworkChainState.Idle;
    private Vector3 _chainStartWorld;
    private Vector3 _chainControlWorld;
    private Vector2 _lastMouseScreenPos;
    private bool _placingSurfacePad;
    private Vector3 _surfaceAnchorWorld;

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

    public override void _ExitTree()
    {
        UndoStack.Changed -= RefreshToolbarState;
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
    public string SaveCurrentAsStamp(string stampName = "")
    {
        if (Layout.Buildings.Count == 0 && Layout.Networks.Count == 0)
        {
            EmitStatus("Nothing placed yet to save as a stamp.");
            return "";
        }
        string name = string.IsNullOrWhiteSpace(stampName) ? $"Custom_Base_{DateTime.Now:HHmmss}" : stampName;
        var stamp = CompoundStamps.CreateFromSelection(name, Layout.Buildings, Layout.Networks, "MILITARY");
        string path = CompoundStamps.SaveUserStamp(stamp);
        if (!string.IsNullOrEmpty(path))
        {
            BuildPaletteCatalog();
            RebuildCardGrid();
            EmitStatus($"Saved custom stamp '{stamp.DisplayName}' to {path}.");
        }
        return path;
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
        string assetPath = ResolvePreviewAssetPath(ActiveTool);
        var entry = IslandAssetCatalog.Resolve(assetPath);
        var check = SnapEngine.ValidatePlacement(entry, worldPos, GhostYawDeg, heightAt, Layout.Buildings, BuildSnapOptions());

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

        if (ActiveTool.Kind is not (ToolKind.Asset or ToolKind.Stamp or ToolKind.SurfacePad)) return;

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

                if (ActiveTool == null || ActiveTool.Kind == ToolKind.None)
                {
                    if (InspectNearestAt(hit))
                        GetViewport().SetInputAsHandled();
                    return;
                }

                if (ActiveTool.Kind == ToolKind.Bulldoze)
                {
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
            UndoStack.Execute(new RemoveBuildingCommand(bestBld), Layout);
            ApplyLayoutLive();
            EmitStatus($"Bulldozed building '{bestBld}'.");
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

        // Header + 5 Clean Tabs (INFRA | SURFACES | BUILDINGS | NATURE | MILITARY)
        var tabGrid = new GridContainer { Columns = 5 };
        tabGrid.AddThemeConstantOverride("h_separation", 3);
        (string Label, PaletteTab Tab)[] tabDefs =
        {
            ("INFRA", PaletteTab.Infrastructure),
            ("SURFACES", PaletteTab.Surfaces),
            ("BUILDINGS", PaletteTab.Buildings),
            ("NATURE", PaletteTab.Nature),
            ("MILITARY", PaletteTab.Military),
        };
        for (int i = 0; i < tabDefs.Length; i++)
        {
            var def = tabDefs[i];
            var btn = S.MakeButton(def.Label, S.Friendly, def.Tab == PaletteTab.Infrastructure);
            btn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            btn.CustomMinimumSize = new Vector2(0, 30);
            btn.AddThemeFontSizeOverride("font_size", 10);
            btn.Pressed += () => SelectTab(def.Tab);
            _tabBtns[(int)def.Tab] = btn;
            tabGrid.AddChild(btn);
        }
        rootCol.AddChild(tabGrid);

        // Single Faction Filter Row per Tab (ALL / BLUE / RED / NEUTRAL)
        var factionRow = new HBoxContainer();
        factionRow.AddThemeConstantOverride("separation", 4);
        string[] facLabels = { "ALL", "BLUE (US)", "RED (PLAN)", "NEUTRAL" };
        Color[] facCols = { S.RouteCyan, S.Friendly, S.Hostile, S.Neutral };
        for (int i = 0; i < 4; i++)
        {
            int idx = i;
            var fb = S.MakeButton(facLabels[i], facCols[i], i == 0);
            fb.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            fb.CustomMinimumSize = new Vector2(0, 24);
            fb.AddThemeFontSizeOverride("font_size", 10);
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
        _btnCurb = MakeStripButton("CURB", S.Friendly, () => { CurbSnapEnabled = !CurbSnapEnabled; RefreshToolbarState(); });
        _btnAngle = MakeStripButton("15°", S.RouteCyan, CycleAngleSnap);
        _btnCurveMode = MakeStripButton("STRAIGHT (C)", S.RouteCyan, ToggleCurveMode);
        _btnFlip = MakeStripButton("FLIP (F)", S.Unknown, ToggleFlipSide);
        _btnFlatten = MakeStripButton("FLATTEN", S.HealthGood, () => { AutoFlattenEnabled = !AutoFlattenEnabled; RefreshToolbarState(); });
        _btnBulldoze = MakeStripButton("BULLDOZE", S.Hostile, ToggleBulldoze);
        _btnUndo = MakeStripButton("UNDO (Ctrl+Z)", S.TextPrimary, PerformUndo);
        _btnRedo = MakeStripButton("REDO (Ctrl+Y)", S.TextPrimary, PerformRedo);
        var btnSaveStamp = MakeStripButton("SAVE STAMP", S.Unknown, () => SaveCurrentAsStamp());
        var btnSaveLayout = MakeStripButton("SAVE LAYOUT", S.HealthGood, () => SaveLayout(), primary: true);

        foreach (var b in new[] { _btnSnap, _btnCurb, _btnAngle, _btnCurveMode, _btnFlip, _btnFlatten, _btnBulldoze, _btnUndo, _btnRedo, btnSaveStamp, btnSaveLayout })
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
            UndoStack.Execute(new RemoveBuildingCommand(b.Id), Layout);
            ApplyLayoutLive();
            BuildingCard.HideCard();
            EmitStatus($"Deleted {IslandAssetCatalog.Resolve(b.AssetPath).DisplayName}.");
        };
        AddChild(BuildingCard);
    }

    /// <summary>Inspects the nearest placed building or power pole near <paramref name="worldPos"/> and opens <see cref="BuildingCard"/>.</summary>
    public bool InspectNearestAt(Vector3 worldPos)
    {
        if (BuildingCard == null) return false;
        Vector2 p2 = new(worldPos.X, worldPos.Z);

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
                return it.IsNeutralOnly || it.Tab == PaletteTab.Nature || it.Kind is ToolKind.Network or ToolKind.SurfacePad;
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
                TooltipText = item.Label,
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
        _tooltipPanel.Position = mousePos + new Vector2(18f, 16f);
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
