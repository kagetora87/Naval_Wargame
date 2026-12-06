using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using NavalWargame.World;
using NavalWargame.World.Editor;
using NavalWargame.World.Scenarios;
using NavalWargame.World.Theater;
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
    public float AngleSnapStepDeg { get; private set; } = 15f; // cycles 15 -> 90 -> 0
    public bool AutoFlattenEnabled { get; private set; } = true;
    public bool BulldozeMode { get; private set; }

    public int CachedThumbnailCount => _thumbCache.Count;

    public event Action<string, IslandLayoutDefinition> LayoutSaved;
    public event Action<string> StatusChanged;
    public event Action<int> LoadMapSeedRequested;
    public event Action MainMenuRequested;

    public bool StandaloneMode { get; private set; }

    // Offscreen SubViewport thumbnail cache shared across editor sessions
    private static readonly Dictionary<string, Texture2D> _thumbCache = new(StringComparer.OrdinalIgnoreCase);

    private readonly List<PaletteItem> _items = new();
    private readonly Button[] _tabBtns = new Button[4];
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

    private Button _btnSnap, _btnCurb, _btnAngle, _btnFlatten, _btnBulldoze, _btnUndo, _btnRedo;
    private bool _freeRotateActive;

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
        for (int i = 0; i < 4; i++)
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
        HighlightSelectedCard();
        RefreshToolbarState();

        if (item == null)
        {
            ClearGhostNodes();
            HideTooltip();
            EmitStatus("Tool cleared (Right-click).");
        }
        else
        {
            EmitStatus($"Selected: {item.Label} (Left-click{(item.Kind == ToolKind.Network ? " + drag" : "")} to place · R/Shift+R or Shift+Wheel rotate · Right-click cancel)");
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
            pad = TerrainGrader.CreatePadForBuilding(entry, new Vector2(finalPos.X, finalPos.Z), finalYaw, targetY, padMarginM: 8f, id: Layout.NextPadId());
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

    /// <summary>Programmatically commits a dragged network segment onto the layout and rebuilds live roads.</summary>
    public NetworkDragResult CommitNetworkDrag(NetworkKind kind, Vector3 start, Vector3 end, bool? snap15Override = null, bool useHv = false, bool isQuay = false)
    {
        Func<Vector2, float> heightAt = Terrain?.Gen != null ? Terrain.HeightAt : TerrainWorld.SampleGroundHeight;
        var compiled = Layout.Networks.Count > 0 ? NetworkBuilder.CompileNetworks(Layout.Networks, heightAt) : null;
        bool snap15 = snap15Override ?? (AngleSnapStepDeg > 0f);

        var drag = NetworkBuilder.SolveDrag(
            kind,
            start,
            end,
            snap15,
            heightAt,
            SnapEnabled ? compiled?.RoadSockets : null,
            useHv,
            isQuay,
            ActivePlacementSide);

        drag.Polyline.Id = Layout.NextNetworkId();
        UndoStack.Execute(new AddNetworkCommand(drag.Polyline, drag.GeneratedPads), Layout);
        if (Terrain != null && GodotObject.IsInstanceValid(Terrain))
        {
            foreach (var p in drag.GeneratedPads)
                TerrainGrader.ApplyPadToTerrainWorldIncremental(Terrain, p);
            ApplyLayoutLive(skipTerrainRegrade: true);
        }
        EmitStatus($"Built {kind}: {drag.LengthM:0} m ({drag.TileCount} tiles).");
        return drag;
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
        if (ActiveTool == null || ActiveTool.Kind is not (ToolKind.Asset or ToolKind.Stamp)) return;
        if (GetViewport()?.GuiGetFocusOwner() is LineEdit or TextEdit) return;

        // Shift + Mouse Wheel Up/Down: smooth CCW / CW rotation without zooming the camera
        if (@event is InputEventMouseButton mb && mb.Pressed && mb.ShiftPressed
            && (mb.ButtonIndex == MouseButton.WheelUp || mb.ButtonIndex == MouseButton.WheelDown))
        {
            _freeRotateActive = true;
            float delta = mb.ButtonIndex == MouseButton.WheelUp ? 4f : -4f;
            GhostYawDeg = SnapEngine.NormalizeYawDeg(GhostYawDeg + delta);
            if (_hasCursorWorld)
                SetGhostPreviewAt(_lastCursorWorld, GhostYawDeg);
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
                SetGhostPreviewAt(_lastCursorWorld, GhostYawDeg);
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
            if (ActiveTool == null || ActiveTool.Kind == ToolKind.None) return;
            if (TryRaycastTerrain(mm.Position, out Vector3 hit))
            {
                if (_draggingNetwork && ActiveTool.Kind == ToolKind.Network)
                    UpdateNetworkDragGhost(hit, mm.Position);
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
                if (_draggingNetwork)
                {
                    _draggingNetwork = false;
                    ClearGhostNodes();
                    HideTooltip();
                }
                else
                {
                    DropTool();
                }
                GetViewport().SetInputAsHandled();
                return;
            }

            if (mb.ButtonIndex == MouseButton.Left && ActiveTool != null && ActiveTool.Kind != ToolKind.None)
            {
                if (!TryRaycastTerrain(mb.Position, out Vector3 hit)) return;

                if (ActiveTool.Kind == ToolKind.Bulldoze && mb.Pressed)
                {
                    BulldozeNearest(hit);
                    GetViewport().SetInputAsHandled();
                }
                else if (ActiveTool.Kind == ToolKind.Asset && mb.Pressed)
                {
                    SetGhostPreviewAt(hit);
                    if (_lastGhostValid)
                        PlaceAssetAt(ActiveTool.AssetPath, hit, GhostYawDeg);
                    else
                        EmitStatus($"Blocked: {_lastGhostReason}");
                    GetViewport().SetInputAsHandled();
                }
                else if (ActiveTool.Kind == ToolKind.Stamp && mb.Pressed)
                {
                    StampCompoundAt(ActiveTool.StampId, hit, GhostYawDeg);
                    GetViewport().SetInputAsHandled();
                }
                else if (ActiveTool.Kind == ToolKind.Network)
                {
                    if (mb.Pressed)
                    {
                        _draggingNetwork = true;
                        _dragStartWorld = hit;
                        UpdateNetworkDragGhost(hit, mb.Position);
                    }
                    else if (_draggingNetwork)
                    {
                        _draggingNetwork = false;
                        ClearGhostNodes();
                        HideTooltip();
                        CommitNetworkDrag(ActiveTool.NetworkKind, _dragStartWorld, hit, null, ActiveTool.NetworkUseHv, ActiveTool.NetworkIsQuay);
                    }
                    GetViewport().SetInputAsHandled();
                }
            }
        }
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
        var drag = NetworkBuilder.SolveDrag(
            ActiveTool.NetworkKind,
            _dragStartWorld,
            endWorld,
            AngleSnapStepDeg > 0f,
            heightAt,
            SnapEnabled ? compiled?.RoadSockets : null,
            ActiveTool.NetworkUseHv,
            ActiveTool.NetworkIsQuay);

        ClearGhostChildren();
        _ghostLoadedAsset = "";
        int maxPreview = Math.Min(drag.Tiles.Count, 24);
        for (int i = 0; i < maxPreview; i++)
        {
            var t = drag.Tiles[i];
            var inst = SiteAssetHooks.InstantiateAsset(t.AssetPath, t.Position, new Basis(Vector3.Up, Mathf.DegToRad(t.YawDeg)));
            if (inst == null) continue;
            ApplyMaterialRecursive(inst, _ghostValidMat);
            _ghostRoot.AddChild(inst);
        }

        ShowTooltip($"{drag.LengthM:0} m · {drag.TileCount} TILES · {drag.HeadingDeg:000}°", S.HealthGood);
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
        };
        topRow.AddChild(_seedSpin);

        var btnLoadSeed = S.MakeButton("LOAD MAP", S.RouteCyan);
        btnLoadSeed.CustomMinimumSize = new Vector2(96, 32);
        btnLoadSeed.Pressed += () =>
        {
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
        drawer.OffsetRight = 352;
        drawer.OffsetTop = 68;
        drawer.OffsetBottom = -66;
        drawer.AddThemeStyleboxOverride("panel", S.PanelBox(S.Friendly, S.PanelBgDeep, 5, 10));
        AddChild(drawer);

        var rootCol = new VBoxContainer();
        rootCol.AddThemeConstantOverride("separation", 6);
        drawer.AddChild(rootCol);

        // Header + 4 Clean Tabs (INFRASTRUCTURE | BUILDINGS | NATURE | MILITARY)
        var tabGrid = new GridContainer { Columns = 4 };
        tabGrid.AddThemeConstantOverride("h_separation", 4);
        string[] tabLabels = { "INFRA", "BUILDINGS", "NATURE", "MILITARY" };
        for (int i = 0; i < 4; i++)
        {
            int idx = i;
            var btn = S.MakeButton(tabLabels[i], S.Friendly, i == 0);
            btn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            btn.CustomMinimumSize = new Vector2(0, 30);
            btn.AddThemeFontSizeOverride("font_size", 11);
            btn.Pressed += () => SelectTab((PaletteTab)idx);
            _tabBtns[i] = btn;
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
        _btnFlatten = MakeStripButton("FLATTEN", S.HealthGood, () => { AutoFlattenEnabled = !AutoFlattenEnabled; RefreshToolbarState(); });
        _btnBulldoze = MakeStripButton("BULLDOZE", S.Hostile, ToggleBulldoze);
        _btnUndo = MakeStripButton("UNDO (Ctrl+Z)", S.TextPrimary, PerformUndo);
        _btnRedo = MakeStripButton("REDO (Ctrl+Y)", S.TextPrimary, PerformRedo);
        var btnSaveStamp = MakeStripButton("SAVE SELECTION AS STAMP", S.Unknown, () => SaveCurrentAsStamp());
        var btnSaveLayout = MakeStripButton("SAVE LAYOUT", S.HealthGood, () => SaveLayout(), primary: true);

        foreach (var b in new[] { _btnSnap, _btnCurb, _btnAngle, _btnFlatten, _btnBulldoze, _btnUndo, _btnRedo, btnSaveStamp, btnSaveLayout })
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
    }

    private static Button MakeStripButton(string text, Color accent, Action onPressed, bool primary = false)
    {
        var b = S.MakeButton(text, accent, primary);
        b.CustomMinimumSize = new Vector2(76, 32);
        b.AddThemeFontSizeOverride("font_size", 11);
        b.Pressed += onPressed;
        return b;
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
                return it.IsNeutralOnly || it.Tab == PaletteTab.Nature || it.Kind == ToolKind.Network;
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

        void Net(string id, string label, NetworkKind kind, string previewAsset, bool hv = false, bool quay = false)
            => _items.Add(new PaletteItem
            {
                Id = id, Label = label, Tab = PaletteTab.Infrastructure, Kind = ToolKind.Network,
                NetworkKind = kind, AssetPath = previewAsset, NetworkUseHv = hv, NetworkIsQuay = quay,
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
        Net("net_asphalt", "Asphalt Road", NetworkKind.AsphaltRoad, NetworkBuilder.RoadAsphaltStraight);
        Net("net_dirt", "Dirt Track", NetworkKind.DirtRoad, NetworkBuilder.RoadDirtStraight);
        Net("net_power", "Power Line", NetworkKind.PowerLine, NetworkBuilder.PowerPoleDist);
        Net("net_power_hv", "HV Pylon Line", NetworkKind.PowerLine, NetworkBuilder.PowerTowerHv, hv: true);
        Net("net_fence", "Security Fence", NetworkKind.PerimeterFence, NetworkBuilder.FenceStraight20m);
        Net("net_pier", "Pier Finger", NetworkKind.PierQuay, NetworkBuilder.PierStraight);
        Net("net_quay", "Quay Wall", NetworkKind.PierQuay, NetworkBuilder.QuayWallStraight, quay: true);
        Net("net_breakwater", "Breakwater", NetworkKind.Breakwater, NetworkBuilder.BreakwaterStraight);
        Net("net_runway", "Runway Strip", NetworkKind.Runway, NetworkBuilder.RunwayThreshold);
        Asset("infra_substation", "Substation", PaletteTab.Infrastructure, "power_substation_small", S.RouteCyan);
        Asset("infra_gen_lg", "Diesel Gen L", PaletteTab.Infrastructure, "diesel_generator_large", S.RouteCyan);
        Asset("infra_apron", "Apron Pad", PaletteTab.Infrastructure, "apron_pad", S.RouteCyan);
        Asset("infra_taxiway", "Taxiway", PaletteTab.Infrastructure, "taxiway_straight", S.RouteCyan);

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
