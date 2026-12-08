using System;
using System.Collections.Generic;
using Godot;
using NavalWargame.Aircraft.Airbase;
using NavalWargame.Aircraft.Loadouts;
using NavalWargame.World;
using NavalWargame.World.Editor;
using NavalWargame.World.Theater;
using S = NavalWargame.Ui.Tactical.TacticalStyle;

namespace NavalWargame.Ui.Tactical;

/// <summary>
/// Inspector card for island buildings, theater sites, and power infrastructure nodes — styled
/// alongside <see cref="ContactCard"/> and <see cref="OwnShipConsole"/>.
/// In Tactical Gameplay (<see cref="EditorMode"/> = false), displays live health/readiness,
/// thumbnail, description, and logistics/radar specs.
/// In the Island Map Editor (<see cref="EditorMode"/> = true), adds quick actions including
/// <c>CONNECT NEARBY</c> for power poles/pylons/substations, Rotate, Flip 180°, Faction cycle, and Delete.
/// </summary>
public partial class BuildingCard : PanelContainer
{
    public bool EditorMode { get; set; }

    public PlacedBuildingSpec SelectedBuilding { get; private set; }
    public TheaterSite SelectedSite { get; private set; }
    public AirfieldGeometry SelectedRunway { get; private set; }
    public Vector3 SelectedPowerNodePos { get; private set; }
    public bool SelectedIsPowerNode { get; private set; }
    public bool SelectedPowerPreferHv { get; private set; }

    public event Action<Aircraft.Aircraft> InspectAircraftRequested;
    public event Action<Vector3, bool> ConnectPowerRequested;
    public event Action<Vector3> DisconnectPowerRequested;
    public event Action<PlacedBuildingSpec, float> RotateBuildingRequested;
    public event Action<PlacedBuildingSpec> MoveBuildingRequested;
    public event Action<PlacedBuildingSpec> CycleFactionRequested;
    public event Action<PlacedBuildingSpec> DeleteBuildingRequested;
    public event Action Closed;

    private Label _titleLbl;
    private Label _metaLbl;
    private TextureRect _thumbRect;
    private ProgressBar _hpBar;
    private Label _hpLbl;
    private Label _posLbl;
    private Label _descLbl;
    private Label _specsLbl;
    private HBoxContainer _powerActionsRow;
    private HBoxContainer _editActionsRow;
    private VBoxContainer _airfieldOpsBox;
    private OptionButton _afRosterOpt;
    private Label _afStatusLbl;
    private Label _afAlertLbl;
    private Button _btnAfReady, _btnAfLaunch, _btnAfRecover, _btnAfStow, _btnAfInspect;
    private VBoxContainer _hangarRebindBox;
    private Label _hangarBoundLbl;
    private OptionButton _hangarRunwayOpt;
    private Button _btnRebindRunway;
    private Label _hangarRebindAlertLbl;
    private readonly List<AirfieldGeometry> _eligibleRunways = new();
    private double _refreshTimer;

    public override void _Ready()
    {
        Visible = false;
        MouseFilter = MouseFilterEnum.Stop;
        ZIndex = 30;
        ApplyLayoutAnchor();
        AddThemeStyleboxOverride("panel", S.PanelBox(S.PanelBorder, S.PanelBgDeep, 3, 12));
        BuildUi();
    }

    public void ApplyLayoutAnchor()
    {
        if (EditorMode)
        {
            SetAnchorsAndOffsetsPreset(LayoutPreset.TopRight);
            OffsetLeft = -340;
            OffsetRight = -12;
            OffsetTop = 68;
            OffsetBottom = 382;
        }
        else
        {
            SetAnchorsAndOffsetsPreset(LayoutPreset.BottomLeft);
            OffsetLeft = 14;
            OffsetRight = 342;
            OffsetTop = -318;
            OffsetBottom = -14;
        }
    }

    public override void _Process(double delta)
    {
        if (!Visible || (SelectedSite == null && SelectedRunway == null)) return;
        _refreshTimer += delta;
        if (_refreshTimer >= 0.35)
        {
            _refreshTimer = 0;
            if (SelectedRunway != null) RefreshRunwayCard();
            else RefreshSiteHealthAndSpecs();
        }
    }

    public void ShowForBuilding(
        PlacedBuildingSpec building,
        TheaterSite site,
        Texture2D thumbnail,
        int connectedPowerLines = 0)
    {
        if (building == null) { HideCard(); return; }
        SelectedBuilding = building;
        SelectedSite = site;
        SelectedRunway = null;
        if (_airfieldOpsBox != null) _airfieldOpsBox.Visible = false;

        var entry = IslandAssetCatalog.Resolve(building.AssetPath);
        bool isPower = IsPowerAssetId(entry.Id);
        SelectedIsPowerNode = isPower;
        SelectedPowerNodePos = building.Position;
        SelectedPowerPreferHv = entry.Id.Contains("hv", StringComparison.OrdinalIgnoreCase);

        ApplyLayoutAnchor();
        Color accent = SideColor(building.Side);
        AddThemeStyleboxOverride("panel", S.PanelBox(accent, S.PanelBgDeep, 6, 12));

        _titleLbl.Text = entry.DisplayName.ToUpperInvariant();
        _titleLbl.AddThemeColorOverride("font_color", accent);
        string siteTag = !string.IsNullOrWhiteSpace(building.SiteName) ? $" · {building.SiteName}" : "";
        _metaLbl.Text = $"{building.EffectiveSiteRole(entry).ToString().ToUpperInvariant()} · {SideLabel(building.Side)}{siteTag}";
        _thumbRect.Texture = thumbnail;

        _posLbl.Text = $"POS ({building.Position.X:0}, {building.Position.Z:0}) · ALT {building.Position.Y:0.#} m\nYAW {building.YawDeg:000}° · SIZE {entry.FootprintSize.X:0}×{entry.FootprintSize.Y:0} m";
        _descLbl.Text = DescribeAsset(entry);

        if (site != null)
        {
            RefreshSiteHealthAndSpecs(connectedPowerLines);
        }
        else
        {
            SetHealthUi(1f, "100% · INTACT");
            _specsLbl.Text = isPower
                ? $"POWER GRID NODE · LINKS: {connectedPowerLines}\nMAX SPAN: {(SelectedPowerPreferHv ? NetworkBuilder.MaxPowerHvSpanM : NetworkBuilder.MaxPowerDistSpanM):0} m"
                : $"ROLE: {building.EffectiveSiteRole(entry)} · DOMAIN: {entry.Domain}";
        }

        _powerActionsRow.Visible = EditorMode && isPower;
        _editActionsRow.Visible = EditorMode;
        bool isHangar = entry.Id.Contains("hangar", StringComparison.OrdinalIgnoreCase);
        if (_hangarRebindBox != null)
        {
            _hangarRebindBox.Visible = isHangar;
            if (isHangar)
            {
                if (!EditorMode) OffsetTop = -430;
                else OffsetBottom = 485;
                if (_hangarRebindAlertLbl != null) _hangarRebindAlertLbl.Text = "";
                RefreshHangarRunwayBinding();
            }
        }
        Visible = true;
    }

    public void ShowForPowerNetworkNode(
        Vector3 nodePos,
        bool isHv,
        Texture2D thumbnail,
        int connectedLines)
    {
        SelectedBuilding = null;
        SelectedSite = null;
        SelectedRunway = null;
        if (_airfieldOpsBox != null) _airfieldOpsBox.Visible = false;
        if (_hangarRebindBox != null) _hangarRebindBox.Visible = false;
        SelectedIsPowerNode = true;
        SelectedPowerNodePos = nodePos;
        SelectedPowerPreferHv = isHv;

        ApplyLayoutAnchor();
        AddThemeStyleboxOverride("panel", S.PanelBox(S.PanelBorder, S.PanelBgDeep, 3, 12));

        string assetId = isHv ? "power_tower_hv" : "power_pole_dist";
        var entry = IslandAssetCatalog.Resolve(assetId);

        _titleLbl.Text = isHv ? "HV TRANSMISSION PYLON" : "POWER DISTRIBUTION POLE";
        _titleLbl.AddThemeColorOverride("font_color", S.RouteCyan);
        _metaLbl.Text = $"POWER NETWORK · LINKS: {connectedLines}";
        _thumbRect.Texture = thumbnail;
        _posLbl.Text = $"POS ({nodePos.X:0}, {nodePos.Z:0}) · ALT {nodePos.Y:0.#} m\nMAX SPAN: {(isHv ? NetworkBuilder.MaxPowerHvSpanM : NetworkBuilder.MaxPowerDistSpanM):0} m";
        _descLbl.Text = DescribeAsset(entry);
        SetHealthUi(1f, "100% · ENERGIZED");
        _specsLbl.Text = $"CONNECTED LINES: {connectedLines}\nUse CONNECT NEARBY to link adjacent poles/substations.";

        _powerActionsRow.Visible = EditorMode;
        _editActionsRow.Visible = false;
        Visible = true;
    }

    public void ShowForTheaterSite(TheaterSite site, Texture2D thumbnail)
    {
        if (site == null) { HideCard(); return; }
        SelectedBuilding = null;
        SelectedSite = site;
        SelectedRunway = null;
        if (_airfieldOpsBox != null) _airfieldOpsBox.Visible = false;
        if (_hangarRebindBox != null) _hangarRebindBox.Visible = false;
        SelectedIsPowerNode = false;

        ApplyLayoutAnchor();
        Color accent = SideColor(site.Side);
        AddThemeStyleboxOverride("panel", S.PanelBox(accent, S.PanelBgDeep, 6, 12));

        _titleLbl.Text = site.Name.ToUpperInvariant();
        _titleLbl.AddThemeColorOverride("font_color", accent);
        _metaLbl.Text = $"{site.Kind.ToString().ToUpperInvariant()} · {SideLabel(site.Side)}";
        _thumbRect.Texture = thumbnail;
        _posLbl.Text = $"POS ({site.Pos.X:0}, {site.Pos.Y:0}) · ALT {site.HeightY:0.#} m\nISLAND #{site.Landmass + 1}";
        _descLbl.Text = DescribeSiteKind(site.Kind);
        RefreshSiteHealthAndSpecs();

        _powerActionsRow.Visible = false;
        _editActionsRow.Visible = false;
        Visible = true;
    }

    /// <summary>Shows a unified single card for an entire placed runway strip with its length parameter, aircraft clearance, and airfield ops.</summary>
    public void ShowForRunway(AirfieldGeometry geom, Texture2D thumbnail)
    {
        if (geom == null) { HideCard(); return; }
        SelectedRunway = geom;
        SelectedBuilding = null;
        SelectedSite = geom.HostSite;
        SelectedIsPowerNode = false;

        ApplyLayoutAnchor();
        if (!EditorMode)
            OffsetTop = -445;

        Color accent = SideColor(geom.Side);
        AddThemeStyleboxOverride("panel", S.PanelBox(accent, S.PanelBgDeep, 6, 12));

        _titleLbl.Text = $"RUNWAY {geom.RunwayDesignator} · {geom.Name.ToUpperInvariant()}";
        _titleLbl.AddThemeColorOverride("font_color", accent);
        _metaLbl.Text = $"RUNWAY LENGTH: {geom.RunwayLengthM:0} m · WIDTH {geom.RunwayWidthM:0} m · {SideLabel(geom.Side)}";
        _thumbRect.Texture = thumbnail;

        _posLbl.Text = $"CENTER ({geom.RunwayCenter.X:0}, {geom.RunwayCenter.Z:0}) · ELEV {geom.DeckElevationY:0.#} m\nHDG {geom.RunwayHeadingDeg:000}° · LENGTH {geom.RunwayLengthM:0} m";
        _descLbl.Text = BuildRunwayClearanceSummary(geom.RunwayLengthM);

        _powerActionsRow.Visible = false;
        _editActionsRow.Visible = false;
        if (_airfieldOpsBox != null)
            _airfieldOpsBox.Visible = !EditorMode && geom.Airbase != null && IsInstanceValid(geom.Airbase);
        if (_hangarRebindBox != null) _hangarRebindBox.Visible = false;
        if (_afAlertLbl != null) _afAlertLbl.Text = "";

        RefreshRunwayCard();
        Visible = true;
    }

    private static string BuildRunwayClearanceSummary(float lenM)
    {
        static string Mark(float len, float req, string label) =>
            $"{(len >= req ? "✓" : "✗")} {label} ({req:0}m)";
        return $"RUNWAY LENGTH: {lenM:0} m\n" +
               $"{Mark(lenM, 700f, "J-11B")}  ·  {Mark(lenM, 750f, "JH-7A")}  ·  {Mark(lenM, 900f, "H-6K / P-8A")}";
    }

    private void RefreshRunwayCard()
    {
        var geom = SelectedRunway;
        if (geom == null) return;
        var site = geom.HostSite;
        if (site != null)
        {
            float op = site.Operational01;
            string st = site.IsDestroyed ? "DESTROYED" : (site.IsOperational ? "OPERATIONAL" : "DEGRADED");
            SetHealthUi(op, $"{Mathf.RoundToInt(op * 100f)}% · {st}");
        }
        else
        {
            SetHealthUi(1f, "100% · OPERATIONAL");
        }

        var ab = geom.Airbase;
        if (ab == null || !IsInstanceValid(ab))
        {
            _specsLbl.Text = $"LENGTH: {geom.RunwayLengthM:0} m · HANGARS: {geom.HangarSlots.Count} · BOMBER TARMAC: {geom.TarmacSlots.Count}";
            if (_airfieldOpsBox != null) _airfieldOpsBox.Visible = false;
            return;
        }

        int stowed = ab.CountInState(AirframeState.InHangar);
        int ready = ab.CountInState(AirframeState.SpottedReady);
        int air = ab.CountInState(AirframeState.Airborne);
        _specsLbl.Text = $"DECK: {ab.DeckState.ToString().ToUpperInvariant()} · STOWED/PARKED {stowed} · READY {ready} · AIR {air}";

        if (_afRosterOpt == null) return;
        // Avoid rebuilding the OptionButton while its popup menu is open (prevents dropdown & cursor flicker!)
        bool popupOpen = _afRosterOpt.GetPopup()?.Visible ?? false;
        if (!popupOpen)
        {
            if (_afRosterOpt.ItemCount != ab.Roster.Count)
            {
                int prevIdx = Mathf.Max(_afRosterOpt.Selected, 0);
                _afRosterOpt.Clear();
                for (int i = 0; i < ab.Roster.Count; i++)
                    _afRosterOpt.AddItem(FormatRosterItem(ab.Roster[i]));
                if (ab.Roster.Count > 0)
                    _afRosterOpt.Selected = Mathf.Clamp(prevIdx, 0, ab.Roster.Count - 1);
            }
            else
            {
                for (int i = 0; i < ab.Roster.Count; i++)
                {
                    string lbl = FormatRosterItem(ab.Roster[i]);
                    if (_afRosterOpt.GetItemText(i) != lbl)
                        _afRosterOpt.SetItemText(i, lbl);
                }
            }
        }

        var sel = GetSelectedAirbaseEntry();
        if (sel != null)
        {
            bool rwyOk = ab.CanSupportRunwayLength(sel);
            string parkKind = sel.ParksOnOutdoorTarmac ? "OUTDOOR TARMAC" : "HANGAR";
            _afStatusLbl.Text = $"REQ RWY: {sel.MinRunwayLengthM:0} m ({(rwyOk ? "OK" : "TOO SHORT")}) · {parkKind}";
            _afStatusLbl.AddThemeColorOverride("font_color", rwyOk ? S.HealthGood : S.Hostile);

            _btnAfReady.Disabled = sel.State != AirframeState.InHangar;
            _btnAfLaunch.Disabled = !rwyOk || (sel.State != AirframeState.SpottedReady && sel.State != AirframeState.InHangar);
            _btnAfRecover.Disabled = sel.State != AirframeState.Airborne;
            _btnAfStow.Disabled = sel.State != AirframeState.SpottedReady;
            _btnAfInspect.Disabled = sel.LiveAircraft == null || !IsInstanceValid(sel.LiveAircraft);
        }
        else
        {
            _afStatusLbl.Text = "No aircraft assigned to this airfield.";
            _btnAfReady.Disabled = _btnAfLaunch.Disabled = _btnAfRecover.Disabled = _btnAfStow.Disabled = _btnAfInspect.Disabled = true;
        }
    }

    private static string FormatRosterItem(SquadronEntry e)
    {
        string ph = e.LiveAircraft != null && IsInstanceValid(e.LiveAircraft) && e.LiveAircraft.AirfieldOps != null
            ? e.LiveAircraft.AirfieldOps.PhaseStatusLabel
            : "";
        if (string.IsNullOrEmpty(ph)) ph = e.State.ToString().ToUpperInvariant();
        return $"{e.Callsign} ({e.AircraftType}) · {ph}";
    }

    private SquadronEntry GetSelectedAirbaseEntry()
    {
        var ab = SelectedRunway?.Airbase;
        if (ab == null || !IsInstanceValid(ab) || _afRosterOpt == null) return null;
        int idx = _afRosterOpt.Selected;
        return idx >= 0 && idx < ab.Roster.Count ? ab.Roster[idx] : null;
    }

    private void RefreshHangarRunwayBinding()
    {
        if (SelectedBuilding == null || _hangarRebindBox == null) return;
        float maxDist = AirbaseSettings.Load(AirbaseSettings.LandAirfieldPath).MaxHangarToRunwayDistanceM;
        Vector3 hPos = SelectedBuilding.Position;
        var current = AirfieldGeometry.FindBoundRunwayForHangar(SelectedBuilding.Id, hPos);

        if (current != null)
        {
            float d = current.DistanceToRunwayM(hPos);
            _hangarBoundLbl.Text = $"BOUND: RWY {current.RunwayDesignator} · {current.Name} ({d:0} m / {maxDist:0} m max)";
            _hangarBoundLbl.AddThemeColorOverride("font_color", d <= maxDist ? S.HealthGood : S.Hostile);
        }
        else
        {
            _hangarBoundLbl.Text = $"UNBOUND (max taxi distance: {maxDist:0} m)";
            _hangarBoundLbl.AddThemeColorOverride("font_color", S.Unknown);
        }

        _eligibleRunways.Clear();
        _hangarRunwayOpt.Clear();
        var eligible = AirfieldGeometry.FindEligibleRunways(hPos, maxDist);
        int selIdx = 0;
        for (int i = 0; i < eligible.Count; i++)
        {
            var (rwy, distM) = eligible[i];
            _eligibleRunways.Add(rwy);
            _hangarRunwayOpt.AddItem($"RWY {rwy.RunwayDesignator} · {rwy.Name} ({distM:0} m · {rwy.RunwayLengthM:0}m len)");
            if (rwy == current) selIdx = i;
        }
        if (_eligibleRunways.Count > 0)
        {
            _hangarRunwayOpt.Selected = selIdx;
            _btnRebindRunway.Disabled = false;
        }
        else
        {
            _hangarRunwayOpt.AddItem($"No runway within {maxDist:0} m");
            _btnRebindRunway.Disabled = true;
        }
    }

    public void HideCard()
    {
        Visible = false;
        SelectedBuilding = null;
        SelectedSite = null;
        SelectedRunway = null;
        SelectedIsPowerNode = false;
        if (_airfieldOpsBox != null) _airfieldOpsBox.Visible = false;
        if (_hangarRebindBox != null) _hangarRebindBox.Visible = false;
    }

    public static bool IsPowerAssetId(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) return false;
        // Only structures with dedicated overhead porcelain insulator terminals connect to power lines
        return id.Contains("power_pole", StringComparison.OrdinalIgnoreCase)
            || id.Contains("power_tower", StringComparison.OrdinalIgnoreCase)
            || id.Contains("power_substation", StringComparison.OrdinalIgnoreCase);
    }

    private void RefreshSiteHealthAndSpecs(int connectedPowerLines = 0)
    {
        if (SelectedSite == null) return;
        float op = SelectedSite.Operational01;
        string state = SelectedSite.IsDestroyed ? "DESTROYED" : (SelectedSite.IsOperational ? "OPERATIONAL" : "DEGRADED");
        SetHealthUi(op, $"{Mathf.RoundToInt(op * 100f)}% · {state} ({SelectedSite.Hp:0}/{SelectedSite.MaxHp:0} HP)");

        string bid = SelectedBuilding != null ? IslandAssetCatalog.Resolve(SelectedBuilding.AssetPath).Id : "";
        bool showFuel = string.IsNullOrEmpty(bid)
            ? SelectedSite.Kind is TerrainGenerator.SiteKind.Depot or TerrainGenerator.SiteKind.Pier or TerrainGenerator.SiteKind.Base
            : (bid.Contains("silo_fuel", StringComparison.OrdinalIgnoreCase)
                || bid.Contains("warehouse", StringComparison.OrdinalIgnoreCase)
                || bid.Contains("pier", StringComparison.OrdinalIgnoreCase)
                || bid.Contains("hangar", StringComparison.OrdinalIgnoreCase));
        bool showVls = string.IsNullOrEmpty(bid)
            ? SelectedSite.Kind is TerrainGenerator.SiteKind.Depot or TerrainGenerator.SiteKind.Pier or TerrainGenerator.SiteKind.Missile
            : (bid.Contains("ammo_igloo", StringComparison.OrdinalIgnoreCase)
                || bid.Contains("revetment", StringComparison.OrdinalIgnoreCase)
                || bid.Contains("pier", StringComparison.OrdinalIgnoreCase));
        bool showRepair = SelectedSite.RepairCapacity > 0 && (string.IsNullOrEmpty(bid)
            ? SelectedSite.Kind == TerrainGenerator.SiteKind.Shipyard
            : (bid.Contains("drydock", StringComparison.OrdinalIgnoreCase)
                || bid.Contains("shipyard", StringComparison.OrdinalIgnoreCase)
                || bid.Contains("slipway", StringComparison.OrdinalIgnoreCase)));

        var lines = new System.Collections.Generic.List<string>();
        if (showFuel && SelectedSite.MaxFuelTons > 0f)
            lines.Add($"FUEL: {SelectedSite.FuelTons:0}/{SelectedSite.MaxFuelTons:0} t");
        if (showVls && SelectedSite.VlsStocks.Total > 0)
            lines.Add($"MUNITIONS: {SelectedSite.VlsStocks.Total} rds");
        if (showRepair)
            lines.Add($"REPAIR SLOTS: {SelectedSite.RepairCapacity}");
        if (connectedPowerLines > 0)
            lines.Add($"POWER LINKS: {connectedPowerLines}");

        _specsLbl.Text = lines.Count > 0
            ? string.Join("  ·  ", lines)
            : $"SITE: {SelectedSite.Name} · {SelectedSite.Kind.ToString().ToUpperInvariant()}";
    }

    private void SetHealthUi(float ratio01, string labelText)
    {
        float r = Mathf.Clamp(ratio01, 0f, 1f);
        _hpBar.Value = r * 100f;
        _hpLbl.Text = labelText;
        Color barCol = r > 0.65f ? S.HealthGood : (r > 0.30f ? S.Unknown : S.Hostile);
        var fill = new StyleBoxFlat { BgColor = barCol };
        fill.SetCornerRadiusAll(2);
        _hpBar.AddThemeStyleboxOverride("fill", fill);
        _hpLbl.AddThemeColorOverride("font_color", barCol);
    }

    private void BuildUi()
    {
        var root = new VBoxContainer();
        root.AddThemeConstantOverride("separation", 6);
        AddChild(root);

        // Header
        var hdr = new HBoxContainer();
        _titleLbl = S.MakeLabel("BUILDING", 14, S.Friendly);
        _titleLbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _titleLbl.ClipText = true;
        hdr.AddChild(_titleLbl);
        var btnClose = S.MakeButton("×", S.TextMuted);
        btnClose.CustomMinimumSize = new Vector2(26, 24);
        btnClose.Pressed += () => { HideCard(); Closed?.Invoke(); };
        hdr.AddChild(btnClose);
        root.AddChild(hdr);

        _metaLbl = S.MakeLabel("ROLE · FACTION", 10, S.RouteCyan);
        root.AddChild(_metaLbl);
        root.AddChild(S.MakeDivider());

        // Thumbnail + Health + Coords Row
        var topRow = new HBoxContainer();
        topRow.AddThemeConstantOverride("separation", 10);
        _thumbRect = new TextureRect
        {
            CustomMinimumSize = new Vector2(76, 76),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
        };
        topRow.AddChild(_thumbRect);

        var statsCol = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        statsCol.AddThemeConstantOverride("separation", 4);
        statsCol.AddChild(S.MakeLabel("STRUCTURAL INTEGRITY", 9, S.TextMuted));
        _hpBar = new ProgressBar
        {
            MinValue = 0,
            MaxValue = 100,
            Value = 100,
            ShowPercentage = false,
            CustomMinimumSize = new Vector2(0, 10),
        };
        var bg = new StyleBoxFlat { BgColor = new Color(0.08f, 0.12f, 0.16f, 0.9f) };
        bg.SetCornerRadiusAll(2);
        _hpBar.AddThemeStyleboxOverride("background", bg);
        statsCol.AddChild(_hpBar);
        _hpLbl = S.MakeLabel("100% · OPERATIONAL", 10, S.HealthGood);
        statsCol.AddChild(_hpLbl);
        _posLbl = S.MakeLabel("", 10, S.TextMuted);
        statsCol.AddChild(_posLbl);
        topRow.AddChild(statsCol);
        root.AddChild(topRow);

        root.AddChild(S.MakeDivider());

        // Description & Specs
        _descLbl = S.MakeLabel("", 11, S.TextPrimary);
        _descLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        root.AddChild(_descLbl);

        _specsLbl = S.MakeLabel("", 10, S.RouteCyan);
        _specsLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        root.AddChild(_specsLbl);

        // Airfield Ops section (shown when a placed Runway is selected in tactical play)
        _airfieldOpsBox = new VBoxContainer { Visible = false };
        _airfieldOpsBox.AddThemeConstantOverride("separation", 5);
        _airfieldOpsBox.AddChild(S.MakeDivider());
        _airfieldOpsBox.AddChild(S.MakeLabel("AIRFIELD SQUADRON OPS", 10, S.Friendly));

        _afRosterOpt = new OptionButton { FocusMode = FocusModeEnum.None };
        _afRosterOpt.AddThemeFontSizeOverride("font_size", 10);
        _afRosterOpt.ItemSelected += _ => RefreshRunwayCard();
        _airfieldOpsBox.AddChild(_afRosterOpt);

        _afStatusLbl = S.MakeLabel("", 10, S.TextMuted);
        _airfieldOpsBox.AddChild(_afStatusLbl);

        var afRow1 = new HBoxContainer();
        afRow1.AddThemeConstantOverride("separation", 4);
        _btnAfReady = S.MakeButton("READY DECK", S.RouteCyan);
        _btnAfReady.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _btnAfReady.AddThemeFontSizeOverride("font_size", 10);
        _btnAfReady.Pressed += () =>
        {
            var ab = SelectedRunway?.Airbase;
            var e = GetSelectedAirbaseEntry();
            if (ab != null && e != null)
            {
                bool ok = ab.SpotAircraft(e, immediate: false);
                _afAlertLbl.Text = ok ? $"{e.Callsign}: rolling out to ready deck." : ab.LastDenialReason;
                RefreshRunwayCard();
            }
        };
        _btnAfLaunch = S.MakeButton("LAUNCH", S.HealthGood, primary: true);
        _btnAfLaunch.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _btnAfLaunch.AddThemeFontSizeOverride("font_size", 10);
        _btnAfLaunch.Pressed += () =>
        {
            var ab = SelectedRunway?.Airbase;
            var e = GetSelectedAirbaseEntry();
            if (ab != null && e != null)
            {
                bool ok = ab.OrderRolloutAndLaunch(e, out string deny);
                _afAlertLbl.Text = ok
                    ? (e.State == AirframeState.Elevating ? $"{e.Callsign}: opening hangar doors & rolling out for launch!" : $"{e.Callsign}: cleared for takeoff!")
                    : deny;
                RefreshRunwayCard();
            }
        };
        afRow1.AddChild(_btnAfReady);
        afRow1.AddChild(_btnAfLaunch);
        _airfieldOpsBox.AddChild(afRow1);

        var afRow2 = new HBoxContainer();
        afRow2.AddThemeConstantOverride("separation", 4);
        _btnAfRecover = S.MakeButton("RTB / LAND", S.Unknown);
        _btnAfRecover.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _btnAfRecover.AddThemeFontSizeOverride("font_size", 10);
        _btnAfRecover.Pressed += () =>
        {
            var ab = SelectedRunway?.Airbase;
            var e = GetSelectedAirbaseEntry();
            if (ab != null && e != null)
            {
                bool ok = ab.OrderRecover(e);
                _afAlertLbl.Text = ok ? $"{e.Callsign}: entering landing pattern." : ab.LastDenialReason;
                RefreshRunwayCard();
            }
        };
        _btnAfStow = S.MakeButton("STOW", S.TextMuted);
        _btnAfStow.CustomMinimumSize = new Vector2(60, 0);
        _btnAfStow.AddThemeFontSizeOverride("font_size", 10);
        _btnAfStow.Pressed += () =>
        {
            var ab = SelectedRunway?.Airbase;
            var e = GetSelectedAirbaseEntry();
            if (ab != null && e != null)
            {
                bool ok = ab.StowAircraft(e, immediate: false);
                _afAlertLbl.Text = ok ? $"{e.Callsign}: taxiing to parking." : ab.LastDenialReason;
                RefreshRunwayCard();
            }
        };
        _btnAfInspect = S.MakeButton("JET CARD", S.Friendly);
        _btnAfInspect.CustomMinimumSize = new Vector2(74, 0);
        _btnAfInspect.AddThemeFontSizeOverride("font_size", 10);
        _btnAfInspect.Pressed += () =>
        {
            var e = GetSelectedAirbaseEntry();
            if (e?.LiveAircraft != null && IsInstanceValid(e.LiveAircraft))
                InspectAircraftRequested?.Invoke(e.LiveAircraft);
        };
        afRow2.AddChild(_btnAfRecover);
        afRow2.AddChild(_btnAfStow);
        afRow2.AddChild(_btnAfInspect);
        _airfieldOpsBox.AddChild(afRow2);

        _afAlertLbl = S.MakeLabel("", 9, S.Unknown);
        _afAlertLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _airfieldOpsBox.AddChild(_afAlertLbl);
        root.AddChild(_airfieldOpsBox);

        // Hangar Runway Binding & Rebind section (shown when a Hangar building is selected)
        _hangarRebindBox = new VBoxContainer { Visible = false };
        _hangarRebindBox.AddThemeConstantOverride("separation", 5);
        _hangarRebindBox.AddChild(S.MakeDivider());
        _hangarRebindBox.AddChild(S.MakeLabel("RUNWAY BINDING", 10, S.Friendly));

        _hangarBoundLbl = S.MakeLabel("", 10, S.HealthGood);
        _hangarBoundLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _hangarRebindBox.AddChild(_hangarBoundLbl);

        var rebindRow = new HBoxContainer();
        rebindRow.AddThemeConstantOverride("separation", 5);
        _hangarRunwayOpt = new OptionButton { FocusMode = FocusModeEnum.None, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _hangarRunwayOpt.AddThemeFontSizeOverride("font_size", 10);
        _btnRebindRunway = S.MakeButton("REBIND", S.RouteCyan, primary: true);
        _btnRebindRunway.CustomMinimumSize = new Vector2(76, 26);
        _btnRebindRunway.AddThemeFontSizeOverride("font_size", 10);
        _btnRebindRunway.Pressed += () =>
        {
            if (SelectedBuilding == null) return;
            int idx = _hangarRunwayOpt.Selected;
            if (idx < 0 || idx >= _eligibleRunways.Count) return;
            var targetRwy = _eligibleRunways[idx];
            float maxDist = AirbaseSettings.Load(AirbaseSettings.LandAirfieldPath).MaxHangarToRunwayDistanceM;
            bool ok = AirfieldGeometry.RebindHangarToRunway(SelectedBuilding.Id, SelectedBuilding.Position, targetRwy, maxDist, out string msg);
            if (ok) SelectedBuilding.BoundRunwayId = targetRwy.Id;
            _hangarRebindAlertLbl.Text = msg;
            _hangarRebindAlertLbl.AddThemeColorOverride("font_color", ok ? S.HealthGood : S.Hostile);
            RefreshHangarRunwayBinding();
        };
        rebindRow.AddChild(_hangarRunwayOpt);
        rebindRow.AddChild(_btnRebindRunway);
        _hangarRebindBox.AddChild(rebindRow);

        _hangarRebindAlertLbl = S.MakeLabel("", 9, S.RouteCyan);
        _hangarRebindAlertLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _hangarRebindBox.AddChild(_hangarRebindAlertLbl);
        root.AddChild(_hangarRebindBox);

        // Power-node action row (Editor only)
        _powerActionsRow = new HBoxContainer { Visible = false };
        _powerActionsRow.AddThemeConstantOverride("separation", 6);
        var btnConnect = S.MakeButton("CONNECT NEARBY", S.RouteCyan, primary: true);
        btnConnect.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        btnConnect.CustomMinimumSize = new Vector2(0, 28);
        btnConnect.Pressed += () => ConnectPowerRequested?.Invoke(SelectedPowerNodePos, SelectedPowerPreferHv);
        var btnDisc = S.MakeButton("DISCONNECT", S.Unknown);
        btnDisc.CustomMinimumSize = new Vector2(96, 28);
        btnDisc.Pressed += () => DisconnectPowerRequested?.Invoke(SelectedPowerNodePos);
        _powerActionsRow.AddChild(btnConnect);
        _powerActionsRow.AddChild(btnDisc);
        root.AddChild(_powerActionsRow);

        // General editor action row (Editor only)
        _editActionsRow = new HBoxContainer { Visible = false };
        _editActionsRow.AddThemeConstantOverride("separation", 4);

        var btnMove = S.MakeButton("MOVE", S.HealthGood);
        btnMove.CustomMinimumSize = new Vector2(54, 26);
        btnMove.AddThemeFontSizeOverride("font_size", 10);
        btnMove.TooltipText = "Pick up and reposition this building on the map (shortcut: M).";
        btnMove.Pressed += () => { if (SelectedBuilding != null) MoveBuildingRequested?.Invoke(SelectedBuilding); };

        var btnRot = S.MakeButton("ROT", S.TextPrimary);
        btnRot.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        btnRot.CustomMinimumSize = new Vector2(0, 26);
        btnRot.AddThemeFontSizeOverride("font_size", 10);
        btnRot.TooltipText = "Rotate building +15°.";
        btnRot.Pressed += () => { if (SelectedBuilding != null) RotateBuildingRequested?.Invoke(SelectedBuilding, 15f); };

        var btnFlip = S.MakeButton("FLIP", S.Unknown);
        btnFlip.CustomMinimumSize = new Vector2(46, 26);
        btnFlip.AddThemeFontSizeOverride("font_size", 10);
        btnFlip.TooltipText = "Flip building 180°.";
        btnFlip.Pressed += () => { if (SelectedBuilding != null) RotateBuildingRequested?.Invoke(SelectedBuilding, 180f); };

        var btnFac = S.MakeButton("SIDE", S.Friendly);
        btnFac.CustomMinimumSize = new Vector2(50, 26);
        btnFac.AddThemeFontSizeOverride("font_size", 10);
        btnFac.TooltipText = "Cycle faction ownership (Blue / Red / Neutral).";
        btnFac.Pressed += () => { if (SelectedBuilding != null) CycleFactionRequested?.Invoke(SelectedBuilding); };

        var btnDel = S.MakeButton("DEL", S.Hostile);
        btnDel.CustomMinimumSize = new Vector2(46, 26);
        btnDel.AddThemeFontSizeOverride("font_size", 10);
        btnDel.TooltipText = "Delete this building.";
        btnDel.Pressed += () => { if (SelectedBuilding != null) DeleteBuildingRequested?.Invoke(SelectedBuilding); };

        _editActionsRow.AddChild(btnMove);
        _editActionsRow.AddChild(btnRot);
        _editActionsRow.AddChild(btnFlip);
        _editActionsRow.AddChild(btnFac);
        _editActionsRow.AddChild(btnDel);
        root.AddChild(_editActionsRow);
    }

    private static Color SideColor(int side) => side switch
    {
        0 => S.Friendly,
        1 => S.Hostile,
        _ => S.Neutral,
    };

    private static string SideLabel(int side) => side switch
    {
        0 => "BLUE (US)",
        1 => "RED (PLAN)",
        _ => "NEUTRAL",
    };

    private static string DescribeAsset(IslandAssetCatalog.Entry entry)
    {
        string id = entry.Id;
        if (id.Contains("radome")) return "Fixed long-range air/surface search radar facility feeding the theater track network.";
        if (id.Contains("hangar")) return "Hardened expeditionary aircraft shelter supporting sortie turnaround and maintenance.";
        if (id.Contains("atc_tower")) return "Airfield control tower coordinating flight operations, launches, and recoveries.";
        if (id.Contains("ammo_igloo")) return "Earth-bermed munitions magazine storing VLS missiles and strike ordnance.";
        if (id.Contains("silo_fuel")) return "Bulk aviation and marine diesel storage tanks supplying island and ship logistics.";
        if (id.Contains("warehouse")) return "Forward logistics supply warehouse supporting base readiness and resupply convoys.";
        if (id.Contains("military_hq")) return "Expeditionary command post coordinating local sensors, air defense, and EABO units.";
        if (id.Contains("barracks")) return "Garrison quarters housing island defense and logistics personnel.";
        if (id.Contains("revetment")) return "Blast-shielded U-shaped vehicle revetment protecting mobile missile and radar launchers.";
        if (id.Contains("helipad")) return "Reinforced concrete rotorcraft landing pad for MH-60R and MV-22 forward operations.";
        if (id.Contains("power_substation")) return "Electrical transformer substation distributing island grid power to radars and airfields.";
        if (id.Contains("power_tower_hv")) return "High-voltage steel lattice transmission pylon supporting long-distance 80 m power spans.";
        if (id.Contains("power_pole")) return "Utility distribution pole carrying local 40 m power spans between base facilities.";
        if (id.Contains("diesel_generator")) return "Backup tactical diesel power generator supplying critical base infrastructure.";
        if (id.Contains("drydock") || id.Contains("shipyard") || id.Contains("slipway") || id.Contains("crane"))
            return "Maritime repair and cargo handling facility supporting fleet sustainment.";
        if (id.Contains("breakwater")) return "Armored coastal breakwater protecting harbor approaches from sea swell.";
        if (id.Contains("coastal_house") || id.Contains("fishing_jetty"))
            return "Civilian coastal structure protected under Rules of Engagement (non-combatant).";
        return $"{entry.DisplayName} — modular island infrastructure structure.";
    }

    private static string DescribeSiteKind(TerrainGenerator.SiteKind kind) => kind switch
    {
        TerrainGenerator.SiteKind.Radar => "Fixed coastal surveillance radar site contributing to the theater air/surface picture.",
        TerrainGenerator.SiteKind.Depot => "Logistics fuel and munitions depot resupplying task groups and EABO vehicles.",
        TerrainGenerator.SiteKind.Pier => "Deepwater naval pier berth for rearming, refueling, and logistics transfer.",
        TerrainGenerator.SiteKind.Shipyard => "Naval repair yard capable of restoring battle-damaged surface hulls.",
        TerrainGenerator.SiteKind.Missile => "Coastal anti-ship missile & EABO firing position.",
        TerrainGenerator.SiteKind.Base => "Expeditionary island base & airfield command complex.",
        _ => "Island coastal facility.",
    };
}
