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
/// Pre-mission Scenario Selector listing all <c>res://scenarios/*.json</c> and
/// <c>user://scenarios/*.json</c> missions with difficulty/focus tags (<c>TAO</c>, <c>CWC</c>,
/// <c>OPERATIONAL</c>, <c>AWC</c>, <c>JFMCC</c>), a <see cref="CampaignMode"/> toggle
/// (<c>CompressedOperational</c> / <c>RealisticTraining</c>), and a <c>BRIEFING</c> button.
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
    private Label _previewTitleLbl;
    private Label _previewBodyLbl;
    private Label _previewMetaLbl;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;
        ProcessMode = ProcessModeEnum.Always;

        BuildUi();
        RefreshCatalog();
    }

    private void BuildUi()
    {
        // Full-screen translucent CIC backdrop
        var backdrop = new ColorRect
        {
            Color = new Color(0.015f, 0.025f, 0.042f, 0.86f),
            MouseFilter = MouseFilterEnum.Stop,
        };
        backdrop.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(backdrop);

        var center = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
        center.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(center);

        var frame = new PanelContainer
        {
            CustomMinimumSize = new Vector2(1240, 780),
            MouseFilter = MouseFilterEnum.Stop,
        };
        frame.AddThemeStyleboxOverride("panel", S.PanelBox(S.Friendly, S.PanelBgDeep, 6, 16));
        center.AddChild(frame);

        var root = new VBoxContainer();
        root.AddThemeConstantOverride("separation", 12);
        frame.AddChild(root);

        // Header bar
        var header = new HBoxContainer();
        header.AddThemeConstantOverride("separation", 12);

        var titleCol = new VBoxContainer();
        titleCol.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        titleCol.AddThemeConstantOverride("separation", 2);
        var titleLbl = S.MakeLabel("SCENARIO COMMAND BROWSER", 20, S.Friendly);
        var subLbl = S.MakeLabel("PROGRESSIVE CURRICULUM (TAO → CWC → AWC → JFMCC) & CUSTOM OPERATIONS", 11, S.TextMuted);
        titleCol.AddChild(titleLbl);
        titleCol.AddChild(subLbl);
        header.AddChild(titleCol);

        // CampaignMode toggle strip
        var modePanel = new PanelContainer();
        modePanel.AddThemeStyleboxOverride("panel", S.PanelBox(S.PanelBorder, S.PanelHeaderBg, 4, 6));
        var modeRow = new HBoxContainer();
        modeRow.AddThemeConstantOverride("separation", 6);
        modeRow.AddChild(S.MakeLabel("CAMPAIGN PACE:", 11, S.TextMuted));

        _btnCompressed = S.MakeButton("COMPRESSED OPS (x0.15)", S.Friendly, primary: true);
        _btnCompressed.CustomMinimumSize = new Vector2(175, 28);
        _btnCompressed.Pressed += () => SetCampaignMode(CampaignMode.CompressedOperational);

        _btnRealistic = S.MakeButton("REALISTIC TRAINING (1:1)", S.Unknown, primary: false);
        _btnRealistic.CustomMinimumSize = new Vector2(180, 28);
        _btnRealistic.Pressed += () => SetCampaignMode(CampaignMode.RealisticTraining);

        modeRow.AddChild(_btnCompressed);
        modeRow.AddChild(_btnRealistic);
        modePanel.AddChild(modeRow);
        header.AddChild(modePanel);

        var btnRefresh = S.MakeButton("REFRESH", S.RouteCyan);
        btnRefresh.CustomMinimumSize = new Vector2(84, 34);
        btnRefresh.Pressed += RefreshCatalog;
        header.AddChild(btnRefresh);

        var btnClose = S.MakeButton("×", S.TextMuted);
        btnClose.CustomMinimumSize = new Vector2(34, 34);
        btnClose.Pressed += () => { Visible = false; Closed?.Invoke(); };
        header.AddChild(btnClose);

        root.AddChild(header);
        root.AddChild(S.MakeDivider());

        // Count / filter hint bar
        var metaRow = new HBoxContainer();
        metaRow.AddThemeConstantOverride("separation", 10);
        _countLbl = S.MakeLabel("0 SCENARIOS DISCOVERED", 11, S.TextMuted);
        _countLbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        metaRow.AddChild(_countLbl);
        metaRow.AddChild(S.MakeLabel("SOURCES: res://scenarios/  ·  user://scenarios/", 11, S.TextDim));
        root.AddChild(metaRow);

        // Scrollable scenario cards
        var scroll = new ScrollContainer
        {
            SizeFlagsVertical = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        _listBox = new VBoxContainer();
        _listBox.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _listBox.AddThemeConstantOverride("separation", 8);
        scroll.AddChild(_listBox);
        root.AddChild(scroll);

        root.AddChild(S.MakeDivider());

        // Bottom selected summary + Briefing CTA
        var footerPanel = new PanelContainer();
        footerPanel.AddThemeStyleboxOverride("panel", S.PanelBox(S.PanelBorder, S.PanelHeaderBg, 4, 12));
        var footerRow = new HBoxContainer();
        footerRow.AddThemeConstantOverride("separation", 14);

        var previewCol = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        previewCol.AddThemeConstantOverride("separation", 3);
        _previewTitleLbl = S.MakeLabel("Select a scenario to inspect its Commander's OPORD Briefing.", 14, S.TextPrimary);
        _previewBodyLbl = S.MakeLabel("", 12, S.TextMuted);
        _previewBodyLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _previewMetaLbl = S.MakeLabel("", 11, S.RouteCyan);
        previewCol.AddChild(_previewTitleLbl);
        previewCol.AddChild(_previewBodyLbl);
        previewCol.AddChild(_previewMetaLbl);
        footerRow.AddChild(previewCol);

        _btnOpenBriefing = S.MakeButton("OPEN OPORD BRIEFING →", S.Friendly, primary: true);
        _btnOpenBriefing.CustomMinimumSize = new Vector2(220, 44);
        _btnOpenBriefing.Disabled = true;
        _btnOpenBriefing.Pressed += () =>
        {
            var sel = SelectedEntry;
            if (sel != null)
                BriefingRequested?.Invoke(sel.Path, sel.Definition, SelectedCampaignMode);
        };
        footerRow.AddChild(_btnOpenBriefing);

        footerPanel.AddChild(footerRow);
        root.AddChild(footerPanel);

        UpdateModeButtons();
    }

    public void SetCampaignMode(CampaignMode mode)
    {
        SelectedCampaignMode = mode;
        UpdateModeButtons();
        UpdatePreviewFooter();
    }

    private void UpdateModeButtons()
    {
        if (_btnCompressed == null || _btnRealistic == null) return;
        bool comp = SelectedCampaignMode == CampaignMode.CompressedOperational;
        _btnCompressed.AddThemeStyleboxOverride("normal", S.ButtonBox(S.Friendly, comp));
        _btnCompressed.AddThemeColorOverride("font_color", comp ? S.TextPrimary : S.TextMuted);
        _btnRealistic.AddThemeStyleboxOverride("normal", S.ButtonBox(S.Unknown, !comp));
        _btnRealistic.AddThemeColorOverride("font_color", !comp ? S.TextPrimary : S.TextMuted);
    }

    public void RefreshCatalog()
    {
        _entries.Clear();
        ScanDir("res://scenarios", isUser: false);
        ScanDir("user://scenarios", isUser: true);

        _countLbl.Text = $"{_entries.Count} SCENARIO{(_entries.Count == 1 ? "" : "S")} READY";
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
            _listBox.AddChild(S.MakeLabel("No scenario JSON files found in res://scenarios/ or user://scenarios/.", 13, S.Unknown));
            return;
        }

        for (int i = 0; i < _entries.Count; i++)
        {
            int idx = i;
            var entry = _entries[i];
            var def = entry.Definition;
            bool selected = idx == _selectedIndex;
            Color tagColor = TagColor(def.Meta?.DifficultyTag);

            var card = new PanelContainer
            {
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                MouseFilter = MouseFilterEnum.Stop,
            };
            card.AddThemeStyleboxOverride("panel",
                S.PanelBox(selected ? S.Friendly : S.PanelBorder,
                    selected ? new Color(0.065f, 0.115f, 0.165f, 0.96f) : S.PanelBg, 5, 12));

            card.GuiInput += ev =>
            {
                if (ev is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Left)
                    SelectIndex(idx);
            };

            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 12);

            // Difficulty badge
            var badge = new PanelContainer { CustomMinimumSize = new Vector2(114, 0) };
            badge.AddThemeStyleboxOverride("panel", S.PanelBox(tagColor, new Color(tagColor.R * 0.18f, tagColor.G * 0.18f, tagColor.B * 0.18f, 0.92f), 4, 6));
            var badgeCol = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
            var diffLbl = S.MakeLabel((def.Meta?.DifficultyTag ?? "TAO").ToUpperInvariant(), 13, tagColor);
            diffLbl.HorizontalAlignment = HorizontalAlignment.Center;
            var srcLbl = S.MakeLabel(entry.IsUserCustom ? "CUSTOM" : "CURRICULUM", 9, S.TextMuted);
            srcLbl.HorizontalAlignment = HorizontalAlignment.Center;
            badgeCol.AddChild(diffLbl);
            badgeCol.AddChild(srcLbl);
            badge.AddChild(badgeCol);
            row.AddChild(badge);

            // Main info column
            var info = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            info.AddThemeConstantOverride("separation", 3);
            var title = S.MakeLabel(def.Meta?.Title ?? def.Meta?.Id ?? entry.Path.GetFile(), 15, S.TextPrimary);
            var desc = S.MakeLabel(def.Meta?.Description ?? "", 12, S.TextMuted);
            desc.AutowrapMode = TextServer.AutowrapMode.WordSmart;

            int blueCount = def.Units.Count(u => u.Side == 0);
            string weather = def.Environment?.WeatherFile?.GetFile().GetBaseName().ToUpperInvariant() ?? "CLEAR";
            string tags = BuildFeatureTags(def.Ruleset);
            var specs = S.MakeLabel(
                $"SEED {def.Environment?.MapSeed ?? 11}  ·  {weather}  ·  BLUE FORCES: {blueCount}  ·  OBJECTIVES: {def.Objectives.Count}  ·  {tags}",
                10, S.RouteCyan);

            info.AddChild(title);
            info.AddChild(desc);
            info.AddChild(specs);
            row.AddChild(info);

            // Action button
            var btnBrief = S.MakeButton("BRIEFING", S.Friendly, primary: selected);
            btnBrief.CustomMinimumSize = new Vector2(118, 38);
            btnBrief.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            btnBrief.Pressed += () =>
            {
                SelectIndex(idx);
                BriefingRequested?.Invoke(entry.Path, entry.Definition, SelectedCampaignMode);
            };
            row.AddChild(btnBrief);

            card.AddChild(row);
            _listBox.AddChild(card);
        }
    }

    public void SelectIndex(int index)
    {
        _selectedIndex = (index >= 0 && index < _entries.Count) ? index : -1;
        RebuildCards();
        UpdatePreviewFooter();
    }

    private void UpdatePreviewFooter()
    {
        var sel = SelectedEntry;
        if (sel == null)
        {
            _previewTitleLbl.Text = "No scenario selected.";
            _previewBodyLbl.Text = "";
            _previewMetaLbl.Text = "";
            _btnOpenBriefing.Disabled = true;
            return;
        }

        var def = sel.Definition;
        _previewTitleLbl.Text = def.Meta?.Title ?? sel.Path.GetFile();
        _previewBodyLbl.Text = !string.IsNullOrWhiteSpace(def.Meta?.BriefingOpord?.Mission)
            ? $"MISSION: {def.Meta.BriefingOpord.Mission}"
            : def.Meta?.Description ?? "";
        string paceLabel = SelectedCampaignMode == CampaignMode.CompressedOperational
            ? "CompressedOperational (x0.15 Logistics)"
            : "RealisticTraining (1:1 Fleet Pace)";
        _previewMetaLbl.Text = $"FILE: {sel.Path}   ·   PACE: {paceLabel}   ·   ROE: {def.Ruleset?.BlueRoe}";
        _btnOpenBriefing.Disabled = false;
    }

    public static Color TagColor(string tag) => (tag ?? "").Trim().ToUpperInvariant() switch
    {
        "TAO" => S.Friendly,
        "CWC" => S.Unknown,
        "OPERATIONAL" => S.RouteCyan,
        "AWC" => S.HealthWarn,
        "JFMCC" => S.Hostile,
        _ => S.Neutral,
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
}
