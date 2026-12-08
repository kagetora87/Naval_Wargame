using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using NavalWargame.Ui.Tactical;
using NavalWargame.World.Campaign;
using NavalWargame.World.Scenarios;
using S = NavalWargame.Ui.Tactical.TacticalStyle;

namespace NavalWargame.Ui.Scenarios;

/// <summary>
/// Pre-mission Scenario Command Browser styled as an electronic operations briefing folder.
/// Lists all <c>res://scenarios/*.json</c> and <c>user://scenarios/*.json</c> missions on the left
/// with a procedural 2D operational-area schematic preview, command-level motif, KPI summary, and
/// OPORD briefing launch on the right.
/// </summary>
public partial class ScenarioBrowser : Control
{
    public sealed class CatalogEntry
    {
        public string Path;
        public bool IsUserCustom;
        public ScenarioDefinition Definition;
    }

    public CampaignMode SelectedCampaignMode { get; private set; } = CampaignMode.CompressedOperational;
    public IReadOnlyList<CatalogEntry> Entries => _entries;
    public CatalogEntry SelectedEntry =>
        _selectedIndex >= 0 && _selectedIndex < _entries.Count ? _entries[_selectedIndex] : null;

    public event Action<string, ScenarioDefinition, CampaignMode> BriefingRequested;
    public event Action Closed;

    private readonly List<CatalogEntry> _entries = new();
    private int _selectedIndex = -1;

    private VBoxContainer _listBox;
    private Button _btnCompressed;
    private Button _btnRealistic;
    private Button _btnOpenBriefing;
    private Label _countLbl;

    // Right-side briefing preview elements
    private OperationalSchematicControl _schematic;
    private CwcBrandAssets.LevelIconControl _levelIcon;
    private Label _previewEyebrowLbl;
    private Label _previewTitleLbl;
    private Label _previewSubLbl;
    private Label _previewBodyLbl;
    private Label _kpiBlueVal;
    private Label _kpiObjVal;
    private Label _kpiCondVal;
    private Label _previewMetaLbl;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;
        ProcessMode = ProcessModeEnum.Always;
        Theme = S.GetBaseTheme();

        BuildUi();
        RefreshCatalog();
    }

    private void BuildUi()
    {
        // Full-screen translucent CIC backdrop
        var backdrop = new ColorRect
        {
            Color = new Color(0.014f, 0.024f, 0.038f, 0.88f),
            MouseFilter = MouseFilterEnum.Stop,
        };
        backdrop.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(backdrop);

        var center = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
        center.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(center);

        var frame = new PanelContainer
        {
            CustomMinimumSize = new Vector2(1180, 720),
            Size = new Vector2(1180, 720),
            MouseFilter = MouseFilterEnum.Stop,
            ClipContents = true,
        };
        frame.AddThemeStyleboxOverride("panel", S.PanelBox(S.PanelBorder, S.PanelBgDeep, 4, 0));
        center.AddChild(frame);

        var root = new VBoxContainer();
        root.AddThemeConstantOverride("separation", 0);
        frame.AddChild(root);

        // ---- Header Bar
        var headerRight = new HBoxContainer();
        headerRight.AddThemeConstantOverride("separation", 8);

        _btnCompressed = S.MakeNeutralButton("COMPRESSED OPS", active: true);
        _btnCompressed.CustomMinimumSize = new Vector2(142, 30);
        _btnCompressed.Pressed += () => SetCampaignMode(CampaignMode.CompressedOperational);
        headerRight.AddChild(_btnCompressed);

        _btnRealistic = S.MakeNeutralButton("REALISTIC 1:1", active: false);
        _btnRealistic.CustomMinimumSize = new Vector2(124, 30);
        _btnRealistic.Pressed += () => SetCampaignMode(CampaignMode.RealisticTraining);
        headerRight.AddChild(_btnRealistic);

        var btnRefresh = S.MakeNeutralButton("REFRESH");
        btnRefresh.CustomMinimumSize = new Vector2(80, 30);
        btnRefresh.Pressed += RefreshCatalog;
        headerRight.AddChild(btnRefresh);

        var btnClose = S.MakeNeutralButton("×");
        btnClose.CustomMinimumSize = new Vector2(32, 30);
        btnClose.Pressed += () => { Visible = false; Closed?.Invoke(); };
        headerRight.AddChild(btnClose);

        root.AddChild(S.MakePanelHeaderBar($"{S.GameShortTitle}  /  OPERATIONS DIRECTORATE", "Scenario Command Browser", headerRight));

        // ---- Main Two-Column Briefing Folder Body
        var bodyMargin = new MarginContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        bodyMargin.AddThemeConstantOverride("margin_left", 16);
        bodyMargin.AddThemeConstantOverride("margin_right", 16);
        bodyMargin.AddThemeConstantOverride("margin_top", 14);
        bodyMargin.AddThemeConstantOverride("margin_bottom", 14);
        root.AddChild(bodyMargin);

        var split = new HBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        split.AddThemeConstantOverride("separation", 18);
        bodyMargin.AddChild(split);

        // Left Column: Command Curriculum List
        var leftCol = new VBoxContainer { CustomMinimumSize = new Vector2(450, 0), SizeFlagsVertical = SizeFlags.ExpandFill };
        leftCol.AddThemeConstantOverride("separation", 8);
        split.AddChild(leftCol);

        var leftMeta = new HBoxContainer();
        leftMeta.AddChild(S.MakeSectionHeader("COMMAND CURRICULUM", S.TextMuted));
        leftMeta.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
        _countLbl = S.MakeMonoLabel("0 SCENARIOS", 10, S.TextDim);
        leftMeta.AddChild(_countLbl);
        leftCol.AddChild(leftMeta);

        var scroll = new ScrollContainer
        {
            SizeFlagsVertical = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        _listBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _listBox.AddThemeConstantOverride("separation", 6);
        scroll.AddChild(_listBox);
        leftCol.AddChild(scroll);

        // Vertical divider
        var vDiv = new ColorRect { Color = S.Divider, CustomMinimumSize = new Vector2(1, 0), MouseFilter = MouseFilterEnum.Ignore };
        split.AddChild(vDiv);

        // Right Column: Operational Area Preview & Briefing Folder Details
        var rightCol = new VBoxContainer { CustomMinimumSize = new Vector2(650, 0), SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        rightCol.AddThemeConstantOverride("separation", 12);
        split.AddChild(rightCol);

        // Procedural 2D Operational Area Schematic
        var mapFrame = new PanelContainer();
        mapFrame.AddThemeStyleboxOverride("panel", S.PanelBox(S.PanelBorder, S.DeepOcean, 3, 0));
        var mapCol = new VBoxContainer();
        mapCol.AddThemeConstantOverride("separation", 0);
        _schematic = new OperationalSchematicControl { CustomMinimumSize = new Vector2(0, 195), SizeFlagsHorizontal = SizeFlags.ExpandFill };
        mapCol.AddChild(_schematic);

        var mapCapBar = new PanelContainer();
        mapCapBar.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = S.PanelHeaderBg,
            BorderColor = S.Divider,
            BorderWidthTop = 1,
            ContentMarginLeft = 10, ContentMarginRight = 10, ContentMarginTop = 4, ContentMarginBottom = 4,
        });
        var mapCapRow = new HBoxContainer();
        mapCapRow.AddChild(S.MakeSectionHeader("OPERATIONAL AREA  /  SCHEMATIC", S.TextMuted));
        mapCapRow.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
        mapCapRow.AddChild(S.MakeMonoLabel("2D SEED PROJECTION", 10, S.TextDim));
        mapCapBar.AddChild(mapCapRow);
        mapCol.AddChild(mapCapBar);
        mapFrame.AddChild(mapCol);
        rightCol.AddChild(mapFrame);

        // Selected Scenario Identity Row (Command Level Icon + Eyebrow + Title)
        var idRow = new HBoxContainer();
        idRow.AddThemeConstantOverride("separation", 12);
        _levelIcon = new CwcBrandAssets.LevelIconControl(CwcBrandAssets.CommandLevel.Tao, 34f);
        var iconWrap = new CenterContainer { CustomMinimumSize = new Vector2(40, 40) };
        iconWrap.AddChild(_levelIcon);
        idRow.AddChild(iconWrap);

        var idText = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        idText.AddThemeConstantOverride("separation", 2);
        _previewEyebrowLbl = S.MakeSectionHeader("01  /  TACTICAL ACTION OFFICER", S.CommandCyan);
        _previewTitleLbl = S.MakeHeading("Select an Operation", 22, S.TextPrimary, bold: true);
        _previewTitleLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _previewSubLbl = S.MakeLabel("", 12, S.TextMuted);
        _previewSubLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        idText.AddChild(_previewEyebrowLbl);
        idText.AddChild(_previewTitleLbl);
        idText.AddChild(_previewSubLbl);
        idRow.AddChild(idText);
        rightCol.AddChild(idRow);

        // Mission Summary
        var summaryBox = new VBoxContainer();
        summaryBox.AddThemeConstantOverride("separation", 4);
        summaryBox.AddChild(S.MakeSectionHeader("MISSION SUMMARY", S.TextMuted));
        _previewBodyLbl = S.MakeLabel("Select a scenario on the left to inspect its operational briefing.", 13, S.TextPrimary);
        _previewBodyLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        summaryBox.AddChild(_previewBodyLbl);
        rightCol.AddChild(summaryBox);

        // 3 KPI Metric Tiles (Blue Force | Objectives | Conditions)
        var kpiRow = new HBoxContainer();
        kpiRow.AddThemeConstantOverride("separation", 10);
        kpiRow.AddChild(MakeKpiTile("BLUE FORCE", out _kpiBlueVal));
        kpiRow.AddChild(MakeKpiTile("OBJECTIVES", out _kpiObjVal));
        kpiRow.AddChild(MakeKpiTile("CONDITIONS", out _kpiCondVal));
        rightCol.AddChild(kpiRow);

        // Meta / Ruleset Tags
        _previewMetaLbl = S.MakeMonoLabel("", 11, S.TextMuted);
        _previewMetaLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        rightCol.AddChild(_previewMetaLbl);

        rightCol.AddChild(new Control { SizeFlagsVertical = SizeFlags.ExpandFill });

        // Primary Action CTA
        _btnOpenBriefing = S.MakeSemanticButton("OPEN OPORD BRIEFING", S.ButtonKind.Active);
        _btnOpenBriefing.CustomMinimumSize = new Vector2(0, 44);
        _btnOpenBriefing.AddThemeFontSizeOverride("font_size", 14);
        if (S.FontHeading != null) _btnOpenBriefing.AddThemeFontOverride("font", S.FontHeading);
        _btnOpenBriefing.Disabled = true;
        _btnOpenBriefing.Pressed += () =>
        {
            var sel = SelectedEntry;
            if (sel != null)
                BriefingRequested?.Invoke(sel.Path, sel.Definition, SelectedCampaignMode);
        };
        rightCol.AddChild(_btnOpenBriefing);

        // ---- Bottom Folder Footer
        var footerBar = new PanelContainer();
        footerBar.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = S.PanelHeaderBg,
            BorderColor = S.Divider,
            BorderWidthTop = 1,
            ContentMarginLeft = 16, ContentMarginRight = 16, ContentMarginTop = 6, ContentMarginBottom = 6,
        });
        var footRow = new HBoxContainer();
        footRow.AddChild(S.MakeMonoLabel("OPERATIONS  /  SCENARIO LIBRARY", 10, S.TextDim));
        footRow.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
        footRow.AddChild(S.MakeMonoLabel($"{S.GameShortTitle}  ·  {S.GameSubtitle}", 10, S.TextMuted));
        footerBar.AddChild(footRow);
        root.AddChild(footerBar);

        UpdateModeButtons();
    }

    private static PanelContainer MakeKpiTile(string label, out Label valLabel)
    {
        var tile = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        tile.AddThemeStyleboxOverride("panel", S.InsetBox(pad: 10));
        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 3);
        col.AddChild(S.MakeSectionHeader(label, S.TextMuted));
        valLabel = S.MakeMonoLabel("—", 18, S.TextPrimary, medium: true);
        col.AddChild(valLabel);
        tile.AddChild(col);
        return tile;
    }

    public void SetCampaignMode(CampaignMode mode)
    {
        SelectedCampaignMode = mode;
        UpdateModeButtons();
        UpdatePreviewPanel();
    }

    private void UpdateModeButtons()
    {
        if (_btnCompressed == null || _btnRealistic == null) return;
        bool comp = SelectedCampaignMode == CampaignMode.CompressedOperational;
        _btnCompressed.AddThemeStyleboxOverride("normal", S.ButtonBox(comp ? S.CommandCyan : S.StructuralSteel, comp));
        _btnCompressed.AddThemeColorOverride("font_color", comp ? S.TextPrimary : S.TextMuted);
        _btnRealistic.AddThemeStyleboxOverride("normal", S.ButtonBox(!comp ? S.CommandCyan : S.StructuralSteel, !comp));
        _btnRealistic.AddThemeColorOverride("font_color", !comp ? S.TextPrimary : S.TextMuted);
    }

    public void RefreshCatalog()
    {
        _entries.Clear();
        ScanDir("res://scenarios", isUser: false);
        ScanDir("user://scenarios", isUser: true);

        _countLbl.Text = $"{_entries.Count} SCENARIO{(_entries.Count == 1 ? "" : "S")}";
        RebuildCards();

        if (_entries.Count > 0)
            SelectIndex(Mathf.Clamp(_selectedIndex < 0 ? 0 : _selectedIndex, 0, _entries.Count - 1));
        else
            SelectIndex(-1);
    }

    private void ScanDir(string dirPath, bool isUser)
    {
        using var dir = DirAccess.Open(dirPath);
        if (dir == null) return;

        var files = new List<string>();
        dir.ListDirBegin();
        while (true)
        {
            string f = dir.GetNext();
            if (string.IsNullOrEmpty(f)) break;
            if (dir.CurrentIsDir()) continue;
            if (!f.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) continue;
            files.Add(f);
        }
        dir.ListDirEnd();
        files.Sort(StringComparer.OrdinalIgnoreCase);

        foreach (string f in files)
        {
            string full = $"{dirPath}/{f}";
            var def = ScenarioDefinition.LoadFromFile(full);
            if (def == null) continue;
            _entries.Add(new CatalogEntry
            {
                Path = full,
                IsUserCustom = isUser,
                Definition = def,
            });
        }
    }

    private void RebuildCards()
    {
        if (_listBox == null) return;
        foreach (Node ch in _listBox.GetChildren())
            ch.QueueFree();

        if (_entries.Count == 0)
        {
            _listBox.AddChild(S.MakeLabel("No scenario JSON files found in res://scenarios/ or user://scenarios/.", 13, S.CautionAmber));
            return;
        }

        for (int i = 0; i < _entries.Count; i++)
        {
            int idx = i;
            var entry = _entries[i];
            var def = entry.Definition;
            bool selected = idx == _selectedIndex;
            string tag = ShortTag(def.Meta?.DifficultyTag);

            var card = new PanelContainer
            {
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                MouseFilter = MouseFilterEnum.Stop,
            };
            card.AddThemeStyleboxOverride("panel", new StyleBoxFlat
            {
                BgColor = selected ? S.PanelSurface : new Color(0.055f, 0.094f, 0.133f, 0.90f),
                BorderColor = selected ? S.SelectedBorder : S.PanelBorder,
                BorderWidthLeft = selected ? 3 : 1,
                BorderWidthTop = 1, BorderWidthRight = 1, BorderWidthBottom = 1,
                CornerRadiusTopLeft = 3, CornerRadiusTopRight = 3, CornerRadiusBottomLeft = 3, CornerRadiusBottomRight = 3,
                ContentMarginLeft = 12, ContentMarginRight = 12, ContentMarginTop = 10, ContentMarginBottom = 10,
            });

            card.GuiInput += ev =>
            {
                if (ev is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Left)
                {
                    UiSfx.PlayClick(card);
                    SelectIndex(idx);
                    if (mb.DoubleClick)
                        BriefingRequested?.Invoke(entry.Path, entry.Definition, SelectedCampaignMode);
                }
            };

            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 12);

            // Numbered curriculum index + command tag column
            var numCol = new VBoxContainer { CustomMinimumSize = new Vector2(44, 0), Alignment = BoxContainer.AlignmentMode.Center };
            numCol.AddThemeConstantOverride("separation", 1);
            var numLbl = S.MakeMonoLabel($"{idx + 1:00}", 17, selected ? S.CommandCyan : S.TextMuted, medium: true);
            numLbl.HorizontalAlignment = HorizontalAlignment.Center;
            var tagLbl = S.MakeSectionHeader(entry.IsUserCustom ? "USR" : tag, selected ? S.TextPrimary : S.TextDim);
            tagLbl.HorizontalAlignment = HorizontalAlignment.Center;
            numCol.AddChild(numLbl);
            numCol.AddChild(tagLbl);
            row.AddChild(numCol);

            // Title + concise subtitle
            var info = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, Alignment = BoxContainer.AlignmentMode.Center };
            info.AddThemeConstantOverride("separation", 2);
            var title = S.MakeHeading(def.Meta?.Title ?? def.Meta?.Id ?? entry.Path.GetFile(), 16, S.TextPrimary, bold: selected);
            string subText = def.Meta?.Description ?? "";
            if (subText.Length > 74) subText = subText.Substring(0, 71).TrimEnd() + "…";
            var sub = S.MakeLabel(subText, 11, S.TextMuted);
            info.AddChild(title);
            info.AddChild(sub);
            row.AddChild(info);

            // Right chevron
            var chev = S.MakeMonoLabel("›", 16, selected ? S.CommandCyan : S.TextDim);
            chev.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            row.AddChild(chev);

            card.AddChild(row);
            _listBox.AddChild(card);
        }
    }

    public void SelectIndex(int index)
    {
        _selectedIndex = (index >= 0 && index < _entries.Count) ? index : -1;
        RebuildCards();
        UpdatePreviewPanel();
    }

    private void UpdatePreviewPanel()
    {
        var sel = SelectedEntry;
        if (sel == null)
        {
            _previewEyebrowLbl.Text = "NO OPERATION SELECTED";
            _previewTitleLbl.Text = "Select an Operation";
            _previewSubLbl.Text = "";
            _previewBodyLbl.Text = "No scenario files discovered.";
            _kpiBlueVal.Text = "—";
            _kpiObjVal.Text = "—";
            _kpiCondVal.Text = "—";
            _previewMetaLbl.Text = "";
            _btnOpenBriefing.Disabled = true;
            _schematic.SetScenario(null);
            return;
        }

        var def = sel.Definition;
        string rawTag = (def.Meta?.DifficultyTag ?? "TAO").Trim().ToUpperInvariant();
        _levelIcon.Level = CommandLevelForTag(rawTag);
        _levelIcon.QueueRedraw();

        _previewEyebrowLbl.Text = $"{_selectedIndex + 1:00}  /  {CommandLevelTitle(rawTag)}";
        _previewTitleLbl.Text = def.Meta?.Title ?? sel.Path.GetFile();
        _previewSubLbl.Text = def.Meta?.Description ?? "";

        _previewBodyLbl.Text = !string.IsNullOrWhiteSpace(def.Meta?.BriefingOpord?.Mission)
            ? def.Meta.BriefingOpord.Mission
            : (def.Meta?.Description ?? "No mission summary available.");

        int blueCount = def.Units.Count(u => u.Side == 0);
        _kpiBlueVal.Text = blueCount.ToString();
        _kpiObjVal.Text = def.Objectives.Count.ToString();
        _kpiCondVal.Text = FormatConditions(def.Environment);

        string paceLabel = SelectedCampaignMode == CampaignMode.CompressedOperational
            ? "COMPRESSED OPS (x0.15)"
            : "REALISTIC TRAINING (1:1)";
        string tags = BuildFeatureTags(def.Ruleset);
        _previewMetaLbl.Text = $"SEED {def.Environment?.MapSeed ?? 11}  ·  ROE: {def.Ruleset?.BlueRoe}  ·  {paceLabel}  ·  {tags}";

        _schematic.SetScenario(def);
        _btnOpenBriefing.Disabled = false;
    }

    private static string ShortTag(string tag) => (tag ?? "TAO").Trim().ToUpperInvariant() switch
    {
        "OPERATIONAL" => "OPS",
        var s when s.Length > 5 => s.Substring(0, 5),
        var s when string.IsNullOrEmpty(s) => "TAO",
        var s => s,
    };

    private static CwcBrandAssets.CommandLevel CommandLevelForTag(string tag) => tag switch
    {
        "TAO" => CwcBrandAssets.CommandLevel.Tao,
        "JFMCC" or "MOC" or "OPERATIONAL" => CwcBrandAssets.CommandLevel.Jfmcc,
        _ => CwcBrandAssets.CommandLevel.Cwc,
    };

    private static string CommandLevelTitle(string tag) => tag switch
    {
        "TAO" => "TACTICAL ACTION OFFICER",
        "CWC" => "COMPOSITE WARFARE COMMANDER",
        "OPERATIONAL" => "OPERATIONAL / EABO COMMAND",
        "AWC" => "AIR WARFARE COMMANDER",
        "JFMCC" => "JOINT FORCE MARITIME COMPONENT COMMANDER",
        _ => tag,
    };

    private static string FormatConditions(ScenarioEnvironment env)
    {
        if (env == null) return "Day";
        string tod = (env.StartHour < 6f || env.StartHour >= 19.5f) ? "Night"
            : (env.StartHour < 7.5f || env.StartHour >= 17.5f) ? "Twilight"
            : "Day";
        string wx = env.WeatherFile?.GetFile().GetBaseName();
        if (string.IsNullOrWhiteSpace(wx) || wx.Equals("clear", StringComparison.OrdinalIgnoreCase))
            return tod;
        return $"{tod} · {char.ToUpperInvariant(wx[0]) + wx.Substring(1)}";
    }

    public static Color TagColor(string tag) => (tag ?? "").Trim().ToUpperInvariant() switch
    {
        "TAO" => S.CommandCyan,
        "CWC" => S.UiFriendlyBlue,
        "OPERATIONAL" => S.RouteCyan,
        "AWC" => S.CautionAmber,
        "JFMCC" => S.UiHostileRed,
        _ => S.TextMuted,
    };

    private static string BuildFeatureTags(RulesetConfig r)
    {
        if (r == null) return "STANDARD";
        var list = new List<string>();
        if (r.PassiveSonarBearingOnly || r.RoeEnforced) list.Add("DARK OCEAN");
        if (r.CecEnforceHorizonAndChannels || r.FightHurtEnabled) list.Add("KILL-WEB");
        if (r.EaboAutoScoot || r.EnforceSubComms) list.Add("EABO/WSM");
        if (r.SatvulEnabled) list.Add("SATVUL");
        if (r.AirWingEnforceFuelAndDeckOps) list.Add("AIR WING/ATO");
        if (r.OpforEnabled) list.Add($"OPFOR:{r.OpforDoctrine.ToString().ToUpperInvariant()}");
        return list.Count > 0 ? string.Join(" · ", list) : "STANDARD";
    }

    /// <summary>
    /// Lightweight procedural 2D operational-area schematic drawn deterministically from the
    /// scenario's map seed and friendly unit layout (zero 3D terrain spin-up required).
    /// </summary>
    private sealed partial class OperationalSchematicControl : Control
    {
        private ScenarioDefinition _def;

        public void SetScenario(ScenarioDefinition def)
        {
            _def = def;
            QueueRedraw();
        }

        public override void _Draw()
        {
            Rect2 r = new(Vector2.Zero, GetRect().Size);
            DrawRect(r, new Color(0.039f, 0.075f, 0.110f, 1f), true);

            // Subtle maritime coordinate grid
            Color gridCol = new(S.StructuralSteel.R, S.StructuralSteel.G, S.StructuralSteel.B, 0.34f);
            float step = 36f;
            for (float x = step; x < r.Size.X; x += step)
                DrawLine(new Vector2(x, 0f), new Vector2(x, r.Size.Y), gridCol, 1f);
            for (float y = step; y < r.Size.Y; y += step)
                DrawLine(new Vector2(0f, y), new Vector2(r.Size.X, y), gridCol, 1f);

            int seed = _def?.Environment?.MapSeed ?? 11;
            var rng = new Random(seed * 7919 + 131);

            // Deterministic schematic island chain silhouettes + bathymetric ring
            int islandCount = 3 + rng.Next(3);
            Color landFill = new(0.145f, 0.235f, 0.265f, 0.85f);
            Color landEdge = new(0.285f, 0.420f, 0.465f, 0.85f);
            Color contourCol = new(S.StructuralSteel.R, S.StructuralSteel.G, S.StructuralSteel.B, 0.38f);

            for (int k = 0; k < islandCount; k++)
            {
                Vector2 ic = new(
                    Mathf.Lerp(r.Size.X * 0.16f, r.Size.X * 0.84f, (float)rng.NextDouble()),
                    Mathf.Lerp(r.Size.Y * 0.22f, r.Size.Y * 0.78f, (float)rng.NextDouble()));
                float baseRad = Mathf.Lerp(18f, k == 0 ? 52f : 34f, (float)rng.NextDouble());
                int verts = 7 + rng.Next(4);
                var poly = new Vector2[verts];
                var outerPoly = new Vector2[verts + 1];
                for (int v = 0; v < verts; v++)
                {
                    float a = (v / (float)verts) * Mathf.Tau;
                    float rad = baseRad * (0.68f + 0.48f * (float)rng.NextDouble());
                    poly[v] = ic + new Vector2(Mathf.Cos(a) * rad * 1.25f, Mathf.Sin(a) * rad * 0.82f);
                    outerPoly[v] = ic + new Vector2(Mathf.Cos(a) * rad * 1.50f, Mathf.Sin(a) * rad * 1.04f);
                }
                outerPoly[verts] = outerPoly[0];
                DrawPolyline(outerPoly, contourCol, 1f, true);
                DrawColoredPolygon(poly, landFill);
                var closed = new Vector2[verts + 1];
                Array.Copy(poly, closed, verts);
                closed[verts] = poly[0];
                DrawPolyline(closed, landEdge, 1.2f, true);
            }

            // Project friendly (Side 0) starting units onto schematic (never leaks Red ground truth)
            if (_def != null && _def.Units.Count > 0)
            {
                var blueUnits = _def.Units.Where(u => u.Side == 0).ToList();
                if (blueUnits.Count > 0)
                {
                    float minX = blueUnits.Min(u => u.Position.X);
                    float maxX = blueUnits.Max(u => u.Position.X);
                    float minZ = blueUnits.Min(u => u.Position.Z);
                    float maxZ = blueUnits.Max(u => u.Position.Z);
                    float span = Mathf.Max(20000f, Mathf.Max(maxX - minX, maxZ - minZ) * 1.6f);
                    float cx = (minX + maxX) * 0.5f;
                    float cz = (minZ + maxZ) * 0.5f;

                    Vector2? prev = null;
                    foreach (var u in blueUnits.Take(12))
                    {
                        float nx = 0.5f + ((u.Position.X - cx) / span) * 0.62f;
                        float ny = 0.5f + ((u.Position.Z - cz) / span) * 0.62f;
                        Vector2 p = new(
                            Mathf.Clamp(nx * r.Size.X, 24f, r.Size.X - 24f),
                            Mathf.Clamp(ny * r.Size.Y, 22f, r.Size.Y - 22f));

                        if (prev.HasValue)
                            DrawLine(prev.Value, p, new Color(S.CommandCyan.R, S.CommandCyan.G, S.CommandCyan.B, 0.30f), 1f, true);
                        prev = p;

                        // Friendly NTDS-style hollow square + subtle sensor arc
                        DrawArc(p, 11f, 0f, Mathf.Tau, 20, new Color(S.CommandCyan.R, S.CommandCyan.G, S.CommandCyan.B, 0.25f), 1f, true);
                        DrawRect(new Rect2(p - new Vector2(3.5f, 3.5f), new Vector2(7f, 7f)), S.DeepOcean, true);
                        DrawRect(new Rect2(p - new Vector2(3.5f, 3.5f), new Vector2(7f, 7f)), S.CommandCyan, false, 1.3f);
                    }
                }
            }
        }
    }
}
