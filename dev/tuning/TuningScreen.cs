using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using NavalWargame.World;
using S = NavalWargame.Dev.Tuning.TuningStyle;

namespace NavalWargame.Dev.Tuning;

/// <summary>
/// Developer-only Tuning screen (autoload): F1 opens a panel on the right that lists every settings file in the
/// project and edits its numbers live in the running game; Save writes them back into the project's .tres files,
/// so they become the shipped values. Only exists when the game runs from the Godot editor binary (Play.bat, F5 in
/// the editor); exported builds never show it. Design: docs/specs/tuning_screen_design_spec.md.
/// </summary>
public partial class TuningScreen : CanvasLayer
{
    public const float PanelWidth = 720, ListWidth = 150;   // spec says 640; 720 leaves room for labels with their tags

    /// <summary>True while the panel has the keyboard: game and test keys must not act (camera WASD, F-keys).</summary>
    public static bool HasKeys => _instance != null && _instance._open && _instance._hasKeys;

    /// <summary>Available in this run (editor binary only, never in an exported game).</summary>
    public static bool Available => OS.HasFeature("editor");

    private static TuningScreen _instance;
    private List<TuningFile> _files;
    private TuningFile _current;
    private bool _open, _hasKeys;
    private string _query = "";
    private readonly HashSet<string> _collapsed = new();
    private readonly List<Row> _rows = new();
    private readonly List<(TuningField f, Variant old)> _undo = new();

    private Control _root;
    private KeyPanel _panel;
    private StyleBoxFlat _panelBox;
    private LineEdit _search;
    private Label _keysLabel, _status, _chip, _helpTitle, _helpMeta;
    private RichTextLabel _helpText;
    private VBoxContainer _systemList, _page, _fileHeader;
    private Button _fileSave, _fileRevert;
    private ScrollContainer _pageScroll;
    private Button _saveAll, _undoButton;
    private ConfirmationDialog _confirm, _quitDialog;
    private Action _confirmAction;
    private HashSet<string> _assetNames;

    public override void _Ready()
    {
        if (!Available) { QueueFree(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--markings-selftest")) { Callable.From(() => Markings.MarkingsSelfTest.Run(GetTree())).CallDeferred(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--tuning-selftest")) { Callable.From(() => TuningSelfTest.Run(GetTree())).CallDeferred(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--partdamage-selftest")) { Callable.From(() => Damage.PartDamageSelfTest.Run(GetTree())).CallDeferred(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--damage-selftest")) { Callable.From(() => Damage.DamageSelfTest.Run(GetTree())).CallDeferred(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--damage-fill")) { Callable.From(() => Damage.DamageSelfTest.Fill(GetTree())).CallDeferred(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--jetski-selftest")) { Callable.From(() => { bool ok = Scenes.OceanTest.JetSkiSelfTest(); World.GameQuit.Request(GetTree(), ok ? 0 : 1); }).CallDeferred(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--mobility-selftest")) { Callable.From(() => Mobility.MobilitySelfTest.Run(GetTree())).CallDeferred(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--parts-selftest")) { Callable.From(() => Parts.PartsSelfTest.Run(GetTree())).CallDeferred(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--parts-fill")) { Callable.From(() => Parts.PartsSelfTest.Fill(GetTree())).CallDeferred(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--vision-selftest")) { Callable.From(() => Vision.VisionSelfTest.Run(GetTree())).CallDeferred(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--vision-fill")) { Callable.From(() => Vision.VisionSelfTest.Fill(GetTree())).CallDeferred(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--radar-selftest")) { Callable.From(() => Radar.RadarSelfTest.Run(GetTree())).CallDeferred(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--link16-selftest")) { Callable.From(() => Radar.Link16SelfTest.Run(GetTree())).CallDeferred(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--cec-selftest")) { Callable.From(() => Cec.CecSelfTest.Run(GetTree())).CallDeferred(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--cec-fill")) { Callable.From(() => Cec.CecSelfTest.Fill(GetTree())).CallDeferred(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--decoy-selftest")) { Callable.From(() => Decoys.DecoySelfTest.Run(GetTree())).CallDeferred(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--decoy-fill")) { Callable.From(() => Decoys.DecoySelfTest.Fill(GetTree())).CallDeferred(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--radar-fill")) { Callable.From(() => Radar.RadarSelfTest.Fill(GetTree())).CallDeferred(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--emcon-selftest")) { Callable.From(() => Emcon.EmconSelfTest.Run(GetTree())).CallDeferred(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--emcon-fill")) { Callable.From(() => Emcon.EmconSelfTest.Fill(GetTree())).CallDeferred(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--esm-selftest")) { Callable.From(() => Esm.EsmSelfTest.Run(GetTree())).CallDeferred(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--esm-fill")) { Callable.From(() => Esm.EsmSelfTest.Fill(GetTree())).CallDeferred(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--sonar-selftest")) { Callable.From(() => Sonar.SonarSelfTest.Run(GetTree())).CallDeferred(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--sonar-fill")) { Callable.From(() => Sonar.SonarSelfTest.Fill(GetTree())).CallDeferred(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--tma-selftest")) { Callable.From(() => Tma.TmaSelfTest.Run(GetTree())).CallDeferred(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--tma-fill")) { Callable.From(() => Tma.TmaSelfTest.Fill(GetTree())).CallDeferred(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--roe-selftest")) { Callable.From(() => Roe.RoeSelfTest.Run(GetTree())).CallDeferred(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--roe-fill")) { Callable.From(() => Roe.RoeSelfTest.Fill(GetTree())).CallDeferred(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--nulka-selftest")) { Callable.From(() => Nulka.NulkaSelfTest.Run(GetTree())).CallDeferred(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--nulka-fill")) { Callable.From(() => Nulka.NulkaSelfTest.Fill(GetTree())).CallDeferred(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--nsm-selftest")) { Callable.From(() => Nsm.NsmSelfTest.Run(GetTree())).CallDeferred(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--harpoon-selftest")) { Callable.From(() => Nsm.HarpoonSelfTest.Run(GetTree())).CallDeferred(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--p8-selftest")) { Callable.From(() => Nsm.P8SelfTest.Run(GetTree())).CallDeferred(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--nsm-fill")) { Callable.From(() => Nsm.NsmSelfTest.Fill(GetTree())).CallDeferred(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--ui-selftest")) { Callable.From(() => Ui.TacticalUiSelfTest.Run(GetTree())).CallDeferred(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--mobility-fill")) { Callable.From(() => Mobility.MobilitySelfTest.Fill(GetTree())).CallDeferred(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--cm-fill")) { Callable.From(() => Countermeasures.CmSelfTest.Fill(GetTree())).CallDeferred(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--cm-selftest")) { Callable.From(() => Countermeasures.CmSelfTest.Run(GetTree())).CallDeferred(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--fighthurt-fill")) { Callable.From(() => Damage.FightHurtSelfTest.Fill(GetTree())).CallDeferred(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--fighthurt-selftest")) { Callable.From(() => Damage.FightHurtSelfTest.Run(GetTree())).CallDeferred(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--pesto-fill")) { Callable.From(() => Readiness.PestoSelfTest.Fill(GetTree())).CallDeferred(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--pesto-selftest")) { Callable.From(() => Readiness.PestoSelfTest.Run(GetTree())).CallDeferred(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--tot-selftest")) { Callable.From(() => Strike.TotSelfTest.Run(GetTree())).CallDeferred(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--logistics-selftest")) { Callable.From(() => Logistics.LogisticsSelfTest.Run(GetTree())).CallDeferred(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--logistics-fill")) { Callable.From(() => Logistics.LogisticsSelfTest.Fill(GetTree())).CallDeferred(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--eabo-selftest")) { Callable.From(() => Eabo.EaboSelfTest.Run(GetTree())).CallDeferred(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--eabo-fill")) { Callable.From(() => Eabo.EaboSelfTest.Fill(GetTree())).CallDeferred(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--wsm-selftest")) { Callable.From(() => Wsm.WsmSelfTest.Run(GetTree())).CallDeferred(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--wsm-fill")) { Callable.From(() => Wsm.WsmSelfTest.Fill(GetTree())).CallDeferred(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--campaign-selftest")) { Callable.From(() => Campaign.CampaignSelfTest.Run(GetTree())).CallDeferred(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--campaign-fill")) { Callable.From(() => Campaign.CampaignSelfTest.Fill(GetTree())).CallDeferred(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--miw-selftest")) { Callable.From(() => Miw.MiwAarSelfTest.Run(GetTree())).CallDeferred(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--miw-fill")) { Callable.From(() => Miw.MiwAarSelfTest.Fill(GetTree())).CallDeferred(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--opfor-selftest")) { Callable.From(() => Opfor.OpforPictureSelfTest.Run(GetTree())).CallDeferred(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--opfor-fill")) { Callable.From(() => Opfor.OpforPictureSelfTest.Fill(GetTree())).CallDeferred(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--opfor-isr-selftest")) { Callable.From(() => Opfor.OpforIsrSelfTest.Run(GetTree())).CallDeferred(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--opfor-strike-selftest")) { Callable.From(() => Opfor.OpforStrikeSelfTest.Run(GetTree())).CallDeferred(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--opfor-bda-selftest")) { Callable.From(() => Opfor.OpforBdaSelfTest.Run(GetTree())).CallDeferred(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--opfor-presets-fill")) { Callable.From(() => Opfor.OpforDoctrineSelfTest.Fill(GetTree())).CallDeferred(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--opfor-doctrine-selftest")) { Callable.From(() => Opfor.OpforDoctrineSelfTest.Run(GetTree())).CallDeferred(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--airwing-fill")) { Callable.From(() => Airwing.AirbaseSelfTest.Fill(GetTree())).CallDeferred(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--airbase-selftest")) { Callable.From(() => Airwing.AirbaseSelfTest.Run(GetTree())).CallDeferred(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--airfuel-fill")) { Callable.From(() => Airwing.AirFuelSelfTest.Fill(GetTree())).CallDeferred(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--airfuel-selftest")) { Callable.From(() => Airwing.AirFuelSelfTest.Run(GetTree())).CallDeferred(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--bvr-fill")) { Callable.From(() => Airwing.BvrSelfTest.Fill(GetTree())).CallDeferred(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--bvr-selftest")) { Callable.From(() => Airwing.BvrSelfTest.Run(GetTree())).CallDeferred(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--ato-selftest")) { Callable.From(() => Airwing.AtoSelfTest.Run(GetTree())).CallDeferred(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--scenario-selftest")) { Callable.From(() => Scenarios.ScenarioSelfTest.Run(GetTree())).CallDeferred(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--curriculum-selftest")) { Callable.From(() => Scenarios.CurriculumSelfTest.Run(GetTree())).CallDeferred(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--editor-selftest")) { Callable.From(() => Scenarios.EditorSelfTest.Run(GetTree())).CallDeferred(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--mission-director-selftest")) { Callable.From(() => Missions.MissionDirectorSelfTest.Run(GetTree())).CallDeferred(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--campaign-chain-selftest")) { Callable.From(() => Missions.CampaignChainSelfTest.Run(GetTree())).CallDeferred(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--mission-editor-ui-selftest")) { Callable.From(() => Missions.MissionEditorUiSelfTest.Run(GetTree())).CallDeferred(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--mapeditor-p1-selftest")) { Callable.From(() => MapEditor.MapEditorPhase1SelfTest.Run(GetTree())).CallDeferred(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--mount-modules-selftest")) { Callable.From(() => NavalWargame.Dev.Mounts.MountModulesSelfTest.Run(GetTree())).CallDeferred(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--type054b-weapons-selftest")) { Callable.From(() => Type054b.Type054bWeaponsSelfTest.Run(GetTree())).CallDeferred(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--mapeditor-p2-selftest")) { Callable.From(() => MapEditor.MapEditorPhase2SelfTest.Run(GetTree())).CallDeferred(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--mapeditor-p3-selftest")) { Callable.From(() => MapEditor.MapEditorPhase3SelfTest.Run(GetTree())).CallDeferred(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--asset-wiring-selftest")) { Callable.From(() => Assets.AssetWiringSelfTest.Run(GetTree())).CallDeferred(); return; }
        if (OS.GetCmdlineUserArgs().Any(a => a.StartsWith("--coa-batch="))) { Callable.From(() => Analysis.CoaBatchRunner.RunFromCli(GetTree())).CallDeferred(); return; }
        _instance = this;
        Layer = 90;
        ProcessMode = ProcessModeEnum.Always;
        GetTree().AutoAcceptQuit = false;
        BuildUi();
        TuningCatalog.Changed += OnChanged;
        _root.Visible = false;
        UpdateChip();
        if (OS.GetCmdlineUserArgs().Contains("--tuning-capture"))
            Callable.From(() => { _ = RunCapture(); }).CallDeferred();
        else if (OS.GetCmdlineUserArgs().Contains("--tuning-open"))
            Callable.From(() => SetOpen(true)).CallDeferred();
    }

    public override void _ExitTree()
    {
        if (_instance == this) { TuningCatalog.Changed -= OnChanged; _instance = null; }
    }

    // ---- open / keys -------------------------------------------------------------------------------------------

    public void SetOpen(bool open)
    {
        if (open && _files == null) { _files = TuningCatalog.Discover(); _current = _files.FirstOrDefault(); BuildSystemList(); BuildPage(); }
        _open = open;
        _root.Visible = open;
        SetKeys(open);
        UpdateChip();
    }

    private void SetKeys(bool has)
    {
        _hasKeys = has && _open;
        _keysLabel.Text = _hasKeys ? "Keyboard: panel" : "Keyboard: game";
        _keysLabel.AddThemeColorOverride("font_color", _hasKeys ? S.Accent : S.Text2);
        _panelBox.BorderColor = _hasKeys ? S.Accent : S.PanelEdge;
        if (_hasKeys) { if (!_panel.IsAncestorOf(GetViewport().GuiGetFocusOwner())) _panel.GrabFocus(); }
        else GetViewport().GuiReleaseFocus();
    }

    public override void _Input(InputEvent e)
    {
        if (e is InputEventKey { Pressed: true, Echo: false } k)
        {
            if (k.Keycode == Key.F1) { SetOpen(!_open); GetViewport().SetInputAsHandled(); return; }
            if (k.Keycode == Key.F2 && _open) { SetKeys(!_hasKeys); GetViewport().SetInputAsHandled(); return; }
        }
        if (!_open) return;
        if (e is InputEventMouseButton { Pressed: true } mb)
        {
            bool inside = _panel.GetGlobalRect().HasPoint(mb.Position) || PopupOpen();
            if (inside != _hasKeys) SetKeys(inside);
        }
        if (!_hasKeys || e is not InputEventKey { Pressed: true } key) return;
        bool ctrl = key.CtrlPressed || key.MetaPressed;
        if (ctrl && key.Keycode == Key.F) { _search.GrabFocus(); _search.SelectAll(); Handled(); }
        else if (ctrl && key.Keycode == Key.S) { if (key.ShiftPressed) SaveAll(); else Save(_current); Handled(); }
        else if (ctrl && key.Keycode == Key.Z && !TypingInBox()) { Undo(); Handled(); }
        else if (key.Keycode == Key.Escape && !TypingInBox())
        {
            if (_search.HasFocus() && _search.Text.Length > 0) { _search.Text = ""; SetQuery(""); }
            else if (_query.Length > 0) { _search.Text = ""; SetQuery(""); }
            else SetOpen(false);
            Handled();
        }
    }

    private void Handled() => GetViewport().SetInputAsHandled();

    private bool TypingInBox() => GetViewport().GuiGetFocusOwner() switch
    {
        NumberBox nb => nb.Editing,
        LineEdit le => le != _search && le.Text != (le.GetMeta("committed", "").AsString()),
        _ => false,
    };

    private bool PopupOpen() => _confirm.Visible || _quitDialog.Visible ||
        _page.FindChildren("*", "OptionButton", true, false).Cast<OptionButton>().Any(o => o.GetPopup().Visible);

    public override void _Notification(int what)
    {
        if (what != NotificationWMCloseRequest || _instance != this) return;
        int unsaved = _files?.Sum(f => f.UnsavedCount) ?? 0;
        if (unsaved == 0) { GameQuit.Request(GetTree()); return; }
        _quitDialog.DialogText = $"{unsaved} tuning change{(unsaved == 1 ? " is" : "s are")} not saved.";
        _quitDialog.PopupCentered();
    }

    /// <summary>The panel itself: takes the keyboard while it has the keys, so no key reaches the game.</summary>
    private partial class KeyPanel : PanelContainer
    {
        public override void _GuiInput(InputEvent e)
        {
            if (e is InputEventKey && HasKeys) AcceptEvent();
        }
    }

    // ---- layout ------------------------------------------------------------------------------------------------

    private void BuildUi()
    {
        _root = new Control { Theme = S.Build(), MouseFilter = Control.MouseFilterEnum.Ignore };
        _root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_root);

        _panelBox = S.Box(S.Panel, S.PanelEdge, 0, radius: 0, padX: 0, padY: 0);
        _panelBox.BorderWidthLeft = 2;
        _panel = new KeyPanel { FocusMode = Control.FocusModeEnum.All, MouseFilter = Control.MouseFilterEnum.Stop };
        _panel.AddThemeStyleboxOverride("panel", _panelBox);
        _panel.AnchorLeft = 1; _panel.AnchorRight = 1; _panel.AnchorTop = 0; _panel.AnchorBottom = 1;
        _panel.OffsetLeft = -PanelWidth; _panel.OffsetRight = 0;
        _root.AddChild(_panel);

        var col = new VBoxContainer();
        _panel.AddChild(col);

        // Header
        var header = Margin(new HBoxContainer(), 12, 8, 10, 6);
        var hb = (HBoxContainer)header.GetChild(0);
        hb.AddChild(S.Label("Tuning", S.Text, S.Heading, true));
        _keysLabel = S.Label("Keyboard: panel", S.Accent, S.Small);
        _keysLabel.TooltipText = "F2 or a click switches the keyboard between this panel and the game.";
        hb.AddChild(_keysLabel);
        _search = new LineEdit { PlaceholderText = "Search all settings  (Ctrl+F)", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, ClearButtonEnabled = true, CustomMinimumSize = new Vector2(0, 30) };
        _search.TextChanged += SetQuery;
        hb.AddChild(_search);
        var docPick = new OptionButton { CustomMinimumSize = new Vector2(165, 30), TooltipText = "Apply OpFor Operational Doctrine preset live." };
        foreach (var d in NavalWargame.Ai.Opfor.OpforPresets.AllDoctrines)
            docPick.AddItem(NavalWargame.Ai.Opfor.OpforPresets.DisplayLabelFor(d), (int)d);
        docPick.Selected = (int)NavalWargame.Ai.Opfor.OpforRules.Load().Doctrine;
        docPick.ItemSelected += idx =>
        {
            var doc = (NavalWargame.Ai.Opfor.OpforDoctrine)docPick.GetItemId((int)idx);
            NavalWargame.Ai.Opfor.OpforPresets.Apply(doc);
            RefreshRows();
            RefreshReadout();
            if (_status != null) _status.Text = $"Applied OpFor doctrine: {NavalWargame.Ai.Opfor.OpforPresets.DisplayLabelFor(doc)}";
        };
        hb.AddChild(docPick);
        col.AddChild(header);
        var note = Margin(S.Label("Changes apply live, but are kept only when you Save.   F1 close · F2 keyboard to game", S.Text2, S.Small), 12, 0, 10, 4);
        col.AddChild(note);
        col.AddChild(Line());

        // Body: system list | fields
        var body = new HBoxContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        body.AddThemeConstantOverride("separation", 0);
        col.AddChild(body);
        var listScroll = new ScrollContainer { CustomMinimumSize = new Vector2(ListWidth, 0), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        var listBg = new PanelContainer();
        listBg.AddThemeStyleboxOverride("panel", S.Box(new Color(0, 0, 0, 0.18f), radius: 0, padX: 0, padY: 6));
        listBg.AddChild(listScroll);
        body.AddChild(listBg);
        _systemList = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _systemList.AddThemeConstantOverride("separation", 2);
        listScroll.AddChild(_systemList);
        var vline = new ColorRect { Color = S.PanelEdge, CustomMinimumSize = new Vector2(1, 0), MouseFilter = Control.MouseFilterEnum.Ignore };
        body.AddChild(vline);
        var right = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        body.AddChild(right);
        _fileHeader = new VBoxContainer();
        right.AddChild(_fileHeader);
        _pageScroll = new ScrollContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        right.AddChild(_pageScroll);
        _page = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _pageScroll.AddChild(_page);

        // Help strip
        col.AddChild(Line());
        var help = new VBoxContainer { CustomMinimumSize = new Vector2(0, 96) };
        _helpTitle = S.Label("", S.Text, S.Body, true);
        _helpText = new RichTextLabel { FitContent = true, ScrollActive = false, SizeFlagsVertical = Control.SizeFlags.ExpandFill, BbcodeEnabled = false, MouseFilter = Control.MouseFilterEnum.Ignore };
        _helpText.AddThemeColorOverride("default_color", S.Text2);
        _helpText.AddThemeFontSizeOverride("normal_font_size", S.Small + 1);
        _helpMeta = S.Label("", S.Text2, S.Small);
        help.AddChild(_helpTitle); help.AddChild(_helpText); help.AddChild(_helpMeta);
        col.AddChild(Margin(help, 12, 6, 12, 6));
        col.AddChild(Line());

        // Footer
        var foot = new HBoxContainer();
        _undoButton = new Button { Text = "Undo", TooltipText = "Ctrl+Z", CustomMinimumSize = new Vector2(70, 30), FocusMode = Control.FocusModeEnum.None };
        _undoButton.Pressed += Undo;
        _saveAll = new Button { Text = "Save all", TooltipText = "Ctrl+Shift+S", CustomMinimumSize = new Vector2(110, 30), FocusMode = Control.FocusModeEnum.None };
        _saveAll.Pressed += SaveAll;
        _status = S.Label("", S.Text2, S.Small);
        _status.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _status.ClipText = true;
        foot.AddChild(_undoButton); foot.AddChild(_saveAll); foot.AddChild(_status);
        col.AddChild(Margin(foot, 12, 7, 12, 7));

        // Chip shown while the panel is closed with unsaved edits.
        _chip = S.Label("", S.Unsaved, S.Small, true);
        var chipBox = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        chipBox.AddThemeStyleboxOverride("panel", S.Box(new Color("151B23E0"), S.Unsaved, 1, padX: 10, padY: 4));
        chipBox.AddChild(_chip);
        chipBox.AnchorLeft = chipBox.AnchorRight = 1;
        chipBox.OffsetRight = -16; chipBox.OffsetTop = 12; chipBox.OffsetLeft = -16;
        chipBox.GrowHorizontal = Control.GrowDirection.Begin;
        chipBox.Name = "Chip";
        AddChild(new Control { Name = "ChipRoot", MouseFilter = Control.MouseFilterEnum.Ignore, Theme = _root.Theme });
        GetNode<Control>("ChipRoot").SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        GetNode<Control>("ChipRoot").AddChild(chipBox);

        _confirm = new ConfirmationDialog { Title = "Tuning", OkButtonText = "Revert", Exclusive = true };
        _confirm.Confirmed += () => _confirmAction?.Invoke();
        _root.AddChild(_confirm);
        _quitDialog = new ConfirmationDialog { Title = "Unsaved tuning", OkButtonText = "Save all and quit", CancelButtonText = "Cancel" };
        _quitDialog.AddButton("Quit without saving", true, "discard");
        _quitDialog.Confirmed += () => { SaveAll(); GameQuit.Request(GetTree()); };
        _quitDialog.CustomAction += a => { if (a == "discard") GameQuit.Request(GetTree()); };
        _quitDialog.Theme = _root.Theme;
        AddChild(_quitDialog);
        SetHelp(null);
    }

    private static MarginContainer Margin(Control c, int l, int t, int r, int b)
    {
        var m = new MarginContainer();
        m.AddThemeConstantOverride("margin_left", l); m.AddThemeConstantOverride("margin_top", t);
        m.AddThemeConstantOverride("margin_right", r); m.AddThemeConstantOverride("margin_bottom", b);
        m.AddChild(c);
        return m;
    }

    private static ColorRect Line() => new() { Color = S.PanelEdge, CustomMinimumSize = new Vector2(0, 1), MouseFilter = Control.MouseFilterEnum.Ignore };

    // ---- system list -------------------------------------------------------------------------------------------

    private void BuildSystemList()
    {
        foreach (Node n in _systemList.GetChildren()) n.QueueFree();
        string cat = null;
        foreach (var f in _files)
        {
            if (f.Category != cat)
            {
                cat = f.Category;
                _systemList.AddChild(Margin(S.Label(cat.ToUpperInvariant(), S.Text2, S.Small - 1, true), 12, 8, 6, 2));
            }
            var b = new Button
            {
                Alignment = HorizontalAlignment.Left, CustomMinimumSize = new Vector2(0, 30), FocusMode = Control.FocusModeEnum.None,
                ClipText = true, TooltipText = f.Path, ToggleMode = false,
            };
            b.SetMeta("path", f.Path);
            var file = f;
            b.Pressed += () => { _current = file; if (_query.Length > 0) { _search.Text = ""; _query = ""; } BuildPage(); RefreshSystemList(); };
            _systemList.AddChild(b);
        }
        RefreshSystemList();
    }

    private void RefreshSystemList()
    {
        if (_files == null) return;
        foreach (Node n in _systemList.GetChildren())
        {
            if (n is not Button b) continue;
            var f = _files.First(x => x.Path == b.GetMeta("path").AsString());
            int matches = _query.Length > 0 ? f.Fields.Count(x => x.Matches(_query)) : 0;
            int unsaved = f.UnsavedCount;
            string suffix = (unsaved > 0 ? $"  ● {unsaved}" : "") + (_query.Length > 0 ? $"  ({matches} found)" : "");
            b.Text = "  " + f.Title + suffix;
            bool sel = f == _current && _query.Length == 0;
            var bg = sel ? new Color("1B4A66") : new Color(0, 0, 0, 0);
            b.AddThemeStyleboxOverride("normal", S.Box(bg, sel ? S.Accent : new Color(0, 0, 0, 0), sel ? 1 : 0, padX: 4));
            b.AddThemeStyleboxOverride("hover", S.Box(sel ? bg : new Color("26313D"), sel ? S.Accent : new Color(0, 0, 0, 0), sel ? 1 : 0, padX: 4));
            b.AddThemeColorOverride("font_color", unsaved > 0 ? S.Unsaved : _query.Length > 0 && matches == 0 ? new Color(S.Text2, 0.5f) : S.Text);
            b.AddThemeColorOverride("font_hover_color", unsaved > 0 ? S.Unsaved : S.Text);
        }
        int total = _files.Sum(f => f.UnsavedCount);
        _saveAll.Text = total > 0 ? $"Save all ({total})" : "Save all";
        _saveAll.Disabled = !_files.Any(f => f.Unsaved);
        if (_fileSave != null && _current != null)
        {
            int n = _current.UnsavedCount;
            _fileSave.Text = n > 0 ? $"Save ({n})" : "Save";
            _fileSave.Disabled = _fileRevert.Disabled = n == 0;
            if (n > 0) _fileSave.AddThemeColorOverride("font_color", S.Unsaved); else _fileSave.RemoveThemeColorOverride("font_color");
        }
        _undoButton.Disabled = _undo.Count == 0;
    }

    private void SetQuery(string q)
    {
        _query = q.Trim();
        BuildPage();
        RefreshSystemList();
    }

    // ---- page --------------------------------------------------------------------------------------------------

    private void BuildPage()
    {
        foreach (Node n in _page.GetChildren()) { _page.RemoveChild(n); n.QueueFree(); }
        foreach (Node n in _fileHeader.GetChildren()) { _fileHeader.RemoveChild(n); n.QueueFree(); }
        _fileSave = _fileRevert = null;
        _rows.Clear();
        if (_files == null || _files.Count == 0) { _page.AddChild(Margin(S.Label("No settings files found.", S.Text2), 14, 14, 14, 14)); return; }
        if (_query.Length > 0)
        {
            int total = 0;
            foreach (var f in _files)
            {
                var hits = f.Fields.Where(x => x.Matches(_query)).ToList();
                if (hits.Count == 0) continue;
                total += hits.Count;
                AddFileHeader(f, compact: true);
                foreach (var x in hits) AddRow(x);
            }
            if (total == 0) _page.AddChild(Margin(S.Label($"Nothing matches \"{_query}\".", S.Text2), 14, 14, 14, 14));
        }
        else if (_current != null)
        {
            AddFileHeader(_current, compact: false);
            _readout = null;
            if (_current.Res is NavalWargame.Weapons.Damage.Rules.IReadout)
            {
                // worked-out numbers (radii, hits to sink, ...), refreshed after every edit
                var rbox = AddGroup(_current, "Readout (worked out from the numbers)");
                _readout = S.Label("", S.Text2, S.Small);
                _readout.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                rbox.AddChild(Margin(_readout, 14, 6, 14, 8));
                RefreshReadout();
            }
            string group = null;
            VBoxContainer box = _page;
            foreach (var x in _current.Fields)
            {
                if (x.Group != group)
                {
                    group = x.Group;
                    box = AddGroup(_current, group);
                }
                AddRow(x, box);
            }
        }
        _pageScroll.ScrollVertical = 0;
        RefreshRows();
    }

    private void AddFileHeader(TuningFile f, bool compact)
    {
        var v = new VBoxContainer();
        var top = new HBoxContainer();
        var title = S.Label(f.Title, S.Text, compact ? S.Body : S.Heading, true);
        title.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        title.ClipText = true;
        top.AddChild(title);
        if (!compact)
        {
            var save = new Button { Text = "Save", TooltipText = "Write these values into the project file the shipped game reads (Ctrl+S)", CustomMinimumSize = new Vector2(64, 28), FocusMode = Control.FocusModeEnum.None };
            save.Pressed += () => Save(f);
            save.SetMeta("save_for", f.Path);
            var revert = new Button { Text = "Revert file", TooltipText = "Reload the saved values from the file", CustomMinimumSize = new Vector2(0, 28), FocusMode = Control.FocusModeEnum.None };
            revert.Pressed += () => Confirm($"Put back the saved values of {f.Title}? Unsaved changes in this file are lost.", () => RevertFile(f));
            revert.SetMeta("revert_for", f.Path);
            top.AddChild(revert); top.AddChild(save);
            _fileSave = save; _fileRevert = revert;
        }
        v.AddChild(top);
        v.AddChild(S.Label(f.Path.Replace("res://", ""), S.Text2, S.Small - 1));
        if (compact) _page.AddChild(Margin(v, 12, 10, 12, 6));
        else { _fileHeader.AddChild(Margin(v, 12, 10, 12, 8)); _fileHeader.AddChild(Line()); }
        v.MouseEntered += () => SetHelp(null, f);
    }

    private VBoxContainer AddGroup(TuningFile f, string group)
    {
        var holder = new VBoxContainer();
        if (!string.IsNullOrEmpty(group))
        {
            string key = f.Path + "#" + group;
            var head = new Button
            {
                Text = (_collapsed.Contains(key) ? "▸  " : "▾  ") + group, Alignment = HorizontalAlignment.Left,
                CustomMinimumSize = new Vector2(0, 28), FocusMode = Control.FocusModeEnum.None,
            };
            var band = S.Box(S.GroupBand, radius: 0, padX: 12);
            head.AddThemeStyleboxOverride("normal", band);
            head.AddThemeStyleboxOverride("hover", S.Box(new Color("26313D"), radius: 0, padX: 12));
            head.AddThemeStyleboxOverride("pressed", band);
            head.AddThemeFontOverride("font", S.Bold);
            head.AddThemeFontSizeOverride("font_size", S.Small + 1);
            head.AddThemeColorOverride("font_color", S.Text2);
            var rows = new VBoxContainer { Visible = !_collapsed.Contains(key) };
            head.Pressed += () =>
            {
                if (!_collapsed.Add(key)) _collapsed.Remove(key);
                rows.Visible = !_collapsed.Contains(key);
                head.Text = (rows.Visible ? "▾  " : "▸  ") + group;
            };
            holder.AddChild(Margin(head, 0, 6, 0, 0));
            holder.AddChild(rows);
            _page.AddChild(holder);
            return rows;
        }
        _page.AddChild(holder);
        return holder;
    }

    private void AddRow(TuningField f, VBoxContainer box = null)
    {
        var row = new Row(this, f, (_rows.Count & 1) == 1);
        (box ?? _page).AddChild(row.Root);
        _rows.Add(row);
    }

    private void RefreshRows() { foreach (var r in _rows) r.Refresh(); }

    private Label _readout;
    private void RefreshReadout()
    {
        if (_readout == null || !IsInstanceValid(_readout) || _current?.Res is not NavalWargame.Weapons.Damage.Rules.IReadout ro) return;
        try { _readout.Text = ro.Readout(); }
        catch (Exception e) { _readout.Text = "Readout failed: " + e.Message; }
    }

    private void OnChanged(TuningField f)
    {
        if (f != null && _lit?.F == f) SetHelp(f);
        if (f == null) RefreshRows();
        else foreach (var r in _rows) if (r.F == f) r.Refresh();
        RefreshSystemList();
        UpdateChip();
        RefreshReadout();
    }

    // ---- help strip --------------------------------------------------------------------------------------------

    private Row _lit;
    private void Highlight(Row r)
    {
        if (_lit == r) return;
        _lit?.SetLit(false);
        _lit = r;
        r?.SetLit(true);
    }

    private void SetHelp(TuningField f, TuningFile file = null)
    {
        if (f != null && _lit?.F != f) Highlight(_rows.FirstOrDefault(r => r.F == f));
        if (f == null)
        {
            _helpTitle.Text = file?.Title ?? "Point at a setting to see what it does.";
            _helpText.Text = file?.Doc ?? "Edits apply to the running game at once. Save writes them into the project's settings files, so they become the game's real values; commit them like any other change.";
            _helpMeta.Text = file != null ? file.Path : "";
            return;
        }
        _helpTitle.Text = f.Label + (f.Unit.Length > 0 ? $"  ({f.Unit})" : "");
        _helpText.Text = f.Doc.Length > 0 ? f.Doc : "No description in the settings file.";
        var meta = new List<string> { f.Name };
        if (f.HasRange) meta.Add($"range {NumberBox.Format(f.Min, f.Type == Variant.Type.Int)} to {NumberBox.Format(f.Max, f.Type == Variant.Type.Int)}");
        if (f.Unsaved) meta.Add($"now {Show(f, f.Value)}");
        meta.Add($"saved {Show(f, f.Saved)}");
        meta.Add($"default {Show(f, f.Default)}");
        _helpMeta.Text = string.Join("   ·   ", meta);
    }

    private static string Show(TuningField f, Variant v)
    {
        if (f.EnumNames.Length > 0) { int i = Row.EnumIndex(f, v.AsInt32()); return i >= 0 ? f.EnumNames[i] : v.AsString(); }
        if (f.IsNumber) return NumberBox.Format(v.AsDouble(), f.Type == Variant.Type.Int);
        if (f.Type == Variant.Type.Bool) return v.AsBool() ? "On" : "Off";
        if (f.Type == Variant.Type.PackedStringArray) return string.Join(", ", v.AsStringArray());
        return v.AsString();
    }

    // ---- actions -----------------------------------------------------------------------------------------------

    internal void Edit(TuningField f, Variant value, Variant? undoFrom = null)
    {
        Variant old = undoFrom ?? f.Value;
        if (TuningField.Same(old, value)) { if (!TuningField.Same(f.Value, value)) f.Value = value; return; }
        _undo.Add((f, old));
        if (_undo.Count > 500) _undo.RemoveAt(0);
        f.Value = value;
    }

    /// <summary>Shows a settings file's own page (the "Open" button of a part picker).</summary>
    internal void OpenFile(string path)
    {
        var f = _files?.FirstOrDefault(x => x.Path == path);
        if (f == null) { SetStatus("That file is not a settings file in the project.", S.Text2); return; }
        if (_query.Length > 0) { _query = ""; _search.Text = ""; }
        _current = f;
        // rebuilt after the button's own signal has finished
        Callable.From(() => { BuildPage(); RefreshSystemList(); }).CallDeferred();
    }

    private void Undo()
    {
        if (_undo.Count == 0) { SetStatus("Nothing to undo.", S.Text2); return; }
        var (f, old) = _undo[^1];
        _undo.RemoveAt(_undo.Count - 1);
        f.Value = old;
        SetStatus($"Undid {f.File.Title} · {f.Label}.", S.Text2);
        // Jump to the field and flash it.
        if (_query.Length == 0 && _current != f.File) { _current = f.File; BuildPage(); RefreshSystemList(); }
        var row = _rows.FirstOrDefault(r => r.F == f);
        if (row != null)
        {
            _collapsed.Remove(f.File.Path + "#" + f.Group);
            Callable.From(() => _pageScroll.EnsureControlVisible(row.Root)).CallDeferred();
            row.Flash();
        }
        RefreshSystemList();
    }

    private void Save(TuningFile f)
    {
        if (f == null) return;
        var err = f.Save();
        if (err == Error.Ok) SetStatus($"Saved {f.Path.Replace("res://", "")}. Remember to commit.", S.Ok);
        else SetStatus($"Could not save {f.Path}: {err}", S.Error);
    }

    private void SaveAll()
    {
        if (_files == null) return;
        var dirty = _files.Where(f => f.Unsaved).ToList();
        if (dirty.Count == 0) { SetStatus("Nothing to save.", S.Text2); return; }
        var failed = new List<string>();
        foreach (var f in dirty) if (f.Save() != Error.Ok) failed.Add(f.Path);
        if (failed.Count == 0) SetStatus($"Saved {dirty.Count} file{(dirty.Count == 1 ? "" : "s")}. Remember to commit.", S.Ok);
        else SetStatus($"Could not save {string.Join(", ", failed)}", S.Error);
    }

    private void RevertFile(TuningFile f)
    {
        // Read the file fresh from disk (not the cached copy the game is using) and put its values back.
        var disk = ResourceLoader.Load(f.Path, "", ResourceLoader.CacheMode.Ignore) as Resource;
        foreach (var x in f.Fields)
        {
            if (disk != null) x.Saved = disk.Get(x.Name);
            if (x.Unsaved) x.Value = x.Saved;
        }
        _undo.RemoveAll(u => u.f.File == f);
        TuningCatalog.NotifyChanged(null);
        SetStatus($"Reverted {f.Title} to the saved file.", S.Text2);
    }

    private void Confirm(string text, Action action)
    {
        _confirmAction = action;
        _confirm.DialogText = text;
        _confirm.PopupCentered();
    }

    private void SetStatus(string text, Color c)
    {
        _status.Text = text;
        _status.AddThemeColorOverride("font_color", c);
    }

    private void UpdateChip()
    {
        int n = _files?.Sum(f => f.UnsavedCount) ?? 0;
        var chip = GetNodeOrNull<Control>("ChipRoot/Chip");
        if (chip == null) return;
        chip.Visible = !_open && n > 0;
        _chip.Text = $"Tuning: {n} unsaved  (F1)";
    }

    // ---- one field row -----------------------------------------------------------------------------------------

    private sealed class Row
    {
        public readonly TuningField F;
        public readonly PanelContainer Root;
        private readonly TuningScreen _s;
        private readonly Label _dot, _label, _tag, _unit;
        private readonly Button _revert, _reset;
        private NumberBox _num;
        private HSlider _slider;
        private CheckButton _check;
        private OptionButton _option;
        private LineEdit _text;
        private List<string> _pickPaths;
        private Variant _dragFrom;
        private bool _dragging, _setting;
        private readonly StyleBoxFlat _bg;

        public Row(TuningScreen s, TuningField f, bool alt)
        {
            _s = s; F = f;
            _baseBg = alt ? S.RowAlt : new Color(0, 0, 0, 0);
            _bg = S.Box(_baseBg, radius: 0, padX: 0, padY: 0);
            Root = new PanelContainer { CustomMinimumSize = new Vector2(0, S.Row), MouseFilter = Control.MouseFilterEnum.Pass };
            Root.AddThemeStyleboxOverride("panel", _bg);
            Root.MouseEntered += () => s.SetHelp(f);
            Root.MouseEntered += () => s.Highlight(this);
            var hb = new HBoxContainer();
            hb.AddThemeConstantOverride("separation", 4);
            Root.AddChild(Margin(hb, 4, 2, 10, 2));

            _dot = S.Label("●", S.Unsaved, 11);
            _dot.CustomMinimumSize = new Vector2(12, 0);
            _dot.HorizontalAlignment = HorizontalAlignment.Center;
            hb.AddChild(_dot);

            var labelBox = new HBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(120, 0) };
            labelBox.AddThemeConstantOverride("separation", 6);
            _label = S.Label(f.Label, S.Text);
            _label.ClipText = true;
            // The label keeps its full width; the tag gives way (it is repeated in the help strip).
            _label.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
            _label.ClipText = true;
            _label.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            _label.CustomMinimumSize = new Vector2(Mathf.Min(S.Bold.GetStringSize(f.Label, HorizontalAlignment.Left, -1, S.Body).X + 2, 190), 0);
            _label.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            labelBox.AddChild(_label);
            _tag = S.Label("", S.Text2, S.Small);
            if (f.Status == TuningStatus.Placeholder) { _tag.Text = "placeholder"; _tag.AddThemeColorOverride("font_color", S.Placeholder); }
            else if (f.Status == TuningStatus.Estimate) { _tag.Text = "estimate"; _tag.AddThemeColorOverride("font_color", S.Estimate); }
            _tag.Visible = _tag.Text.Length > 0;
            _tag.ClipText = true;
            _tag.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            _tag.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            labelBox.AddChild(_tag);
            hb.AddChild(labelBox);

            var ctl = BuildControl(f);
            hb.AddChild(ctl);

            _unit = S.Label(f.Unit, S.Text2, S.Small);
            _unit.CustomMinimumSize = new Vector2(34, 0);
            hb.AddChild(_unit);

            _revert = SmallButton("Revert", "Undo this edit: back to the value saved in the file");
            _revert.Pressed += () => s.Edit(F, F.Saved);
            _reset = SmallButton("Reset", "Back to the default value built into the code");
            _reset.Pressed += () => s.Edit(F, F.Default);
            hb.AddChild(_revert); hb.AddChild(_reset);
        }

        private Button SmallButton(string text, string tip)
        {
            var b = new Button { Text = text, TooltipText = tip, CustomMinimumSize = new Vector2(0, 24), FocusMode = Control.FocusModeEnum.None };
            b.AddThemeFontSizeOverride("font_size", S.Small - 1);
            foreach (string st in new[] { "normal", "hover", "pressed", "disabled" })
                b.AddThemeStyleboxOverride(st, S.Box(st == "hover" ? new Color("2F3C4A") : new Color("26313D"), st == "hover" ? S.Accent : S.PanelEdge, 1, padX: 5, padY: 1));
            b.MouseEntered += () => { _s.SetHelp(F); _s._helpMeta.Text = b != _revert && b != _reset ? tip : (b == _revert ? "Revert: back to the saved value " : "Reset: back to the code default ") + Show(F, b == _revert ? F.Saved : F.Default); };
            return b;
        }

        private Control BuildControl(TuningField f)
        {
            const float ControlWidth = 172;
            var box = new HBoxContainer { CustomMinimumSize = new Vector2(ControlWidth, 0) };
            box.AddThemeConstantOverride("separation", 8);
            if (f.EnumNames.Length > 0)
            {
                _option = new OptionButton { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, FitToLongestItem = false };
                foreach (string n in f.EnumNames) _option.AddItem(n);
                _option.ItemSelected += i => _s.Edit(F, EnumValue(F, (int)i));
                _option.FocusEntered += () => _s.SetHelp(F);
                box.AddChild(_option);
            }
            else if (f.IsNumber)
            {
                bool isInt = f.Type == Variant.Type.Int;
                _num = new NumberBox { IsInt = isInt, Step = f.HasRange ? f.Step : 0 };
                if (f.HasRange) { _num.Min = f.Min; _num.Max = f.Max; }
                _num.Committed += v => _s.Edit(F, isInt ? Variant.From((long)Math.Round(v)) : Variant.From(v));
                _num.FocusEntered += () => _s.SetHelp(F);
                if (f.HasRange)
                {
                    _slider = new HSlider
                    {
                        MinValue = f.Min, MaxValue = f.Max, Step = f.Step > 0 ? f.Step : (f.Max - f.Min) / 1000.0,
                        SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
                        Scrollable = false, FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new Vector2(0, 18),
                    };
                    _slider.DragStarted += () => { _dragging = true; _dragFrom = F.Value; };
                    _slider.DragEnded += changed => { _dragging = false; _s.Edit(F, F.Value, _dragFrom); };
                    _slider.ValueChanged += v =>
                    {
                        if (_setting) return;
                        Variant nv = isInt ? Variant.From((long)Math.Round(v)) : Variant.From(v);
                        if (_dragging) F.Value = nv; else _s.Edit(F, nv);
                    };
                    box.AddChild(_slider);
                }
                else box.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore });
                box.AddChild(_num);
            }
            else if (f.Type == Variant.Type.Bool)
            {
                _check = new CheckButton { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, Alignment = HorizontalAlignment.Right };
                var clear = S.Box(new Color(0, 0, 0, 0), padX: 4);
                foreach (string st in new[] { "normal", "hover", "pressed", "focus", "hover_pressed" }) _check.AddThemeStyleboxOverride(st, clear);
                _check.Toggled += on => { if (!_setting) _s.Edit(F, on); };
                _check.FocusEntered += () => _s.SetHelp(F);
                box.AddChild(_check);
            }
            else if (f.IsFilePick)
            {
                // part picker: every settings file in the part's folder by its display name, and a button that
                // opens the picked file's own page
                _pickPaths = _s._files.Where(x => x.Path.GetBaseDir() == f.PickFolder).OrderBy(x => x.Title).Select(x => x.Path).ToList();
                _option = new OptionButton { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, FitToLongestItem = false, ClipText = true };
                foreach (string path in _pickPaths) _option.AddItem(NavalWargame.Weapons.Parts.PartFiles.Short(_s._files.First(x => x.Path == path).Title));
                box.CustomMinimumSize = new Vector2(ControlWidth + 90, 0);
                _option.ItemSelected += i => _s.Edit(F, _pickPaths[(int)i]);
                _option.FocusEntered += () => _s.SetHelp(F);
                box.AddChild(_option);
                var open = SmallButton("Open", "Open this part's own settings");
                open.Pressed += () => _s.OpenFile(F.Value.AsString());
                box.AddChild(open);
            }
            else if (f.Type is Variant.Type.String or Variant.Type.StringName or Variant.Type.PackedStringArray)
            {
                bool list = f.Type == Variant.Type.PackedStringArray;
                _text = new LineEdit { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, PlaceholderText = list ? "comma, separated" : "" };
                void Commit()
                {
                    string t = _text.Text.Trim();
                    _text.SetMeta("committed", t);
                    Variant nv = list ? Variant.From(t.Split(',').Select(x => x.Trim()).Where(x => x.Length > 0).ToArray()) : Variant.From(t);
                    _s.Edit(F, nv);
                }
                _text.TextSubmitted += _ => Commit();
                _text.FocusExited += Commit;
                _text.FocusEntered += () => _s.SetHelp(F);
                box.AddChild(_text);
            }
            else
            {
                var ro = new LineEdit { Editable = false, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, TooltipText = "This kind of value is edited in the Godot inspector for now." };
                _text = ro;
                box.AddChild(ro);
            }
            return box;
        }

        public static int EnumIndex(TuningField f, int value)
        {
            var parts = f.HintString.Split(',');
            for (int i = 0; i < parts.Length; i++)
            {
                var kv = parts[i].Split(':');
                int v = kv.Length > 1 && int.TryParse(kv[1], out int x) ? x : i;
                if (v == value) return i;
            }
            return -1;
        }

        private static Variant EnumValue(TuningField f, int index)
        {
            var kv = f.HintString.Split(',')[index].Split(':');
            return kv.Length > 1 && int.TryParse(kv[1], out int x) ? x : index;
        }

        public void Refresh()
        {
            _setting = true;
            Variant v = F.Value;
            if (_num != null) _num.Value = v.AsDouble();
            if (_slider != null && !_dragging) _slider.SetValueNoSignal(v.AsDouble());
            if (_check != null) { _check.SetPressedNoSignal(v.AsBool()); _check.Text = v.AsBool() ? "On" : "Off"; }
            if (_option != null && _pickPaths != null)
            {
                int pi = _pickPaths.IndexOf(v.AsString());
                _option.Selected = pi;
                if (pi < 0) _option.Text = v.AsString().Length == 0 ? "(none)" : "missing: " + v.AsString().GetFile();
                _option.TooltipText = v.AsString();
            }
            else if (_option != null) _option.Selected = EnumIndex(F, v.AsInt32());
            if (_text != null && !_text.HasFocus())
            {
                string t = F.Type == Variant.Type.PackedStringArray ? string.Join(", ", v.AsStringArray()) : v.AsString();
                _text.Text = t;
                _text.SetMeta("committed", t);
                bool missing = _text.Editable && LooksLikeFile(t) && !_s.FileExists(t);
                _text.AddThemeStyleboxOverride("normal", S.Box(S.Field, missing ? S.Error : S.PanelEdge, 1));
                _text.TooltipText = missing ? "File not found in the project." : "";
            }
            _setting = false;

            bool unsaved = F.Unsaved;
            _dot.Modulate = unsaved ? Colors.White : new Color(1, 1, 1, 0);
            if (unsaved) _label.AddThemeFontOverride("font", S.Bold); else _label.RemoveThemeFontOverride("font");
            _label.AddThemeColorOverride("font_color", unsaved ? S.Unsaved : S.Text);
            _revert.Modulate = unsaved ? Colors.White : new Color(1, 1, 1, 0);
            _revert.Disabled = !unsaved;
            bool nd = F.NotDefault;
            _reset.Modulate = nd ? Colors.White : new Color(1, 1, 1, 0);
            _reset.Disabled = !nd;
        }

        private readonly Color _baseBg;
        public void SetLit(bool on)
        {
            _bg.BgColor = on ? new Color(S.Accent, 0.12f) : _baseBg;
            _bg.BorderColor = S.Accent;
            _bg.BorderWidthLeft = on ? 3 : 0;
        }

        public void Flash()
        {
            var tw = Root.CreateTween();
            _bg.BgColor = new Color(S.Accent, 0.35f);
            tw.TweenProperty(_bg, "bg_color", _baseBg, 0.6f).SetDelay(0.15f);
        }

        private static bool LooksLikeFile(string t) => System.Text.RegularExpressions.Regex.IsMatch(t, @"^[\w\-/\.:]+\.(ogg|wav|mp3|png|jpg|tres|tscn|glb|gltf)$");
    }

    private bool FileExists(string name)
    {
        if (name.StartsWith("res://")) return ResourceLoader.Exists(name) || FileAccess.FileExists(name);
        if (_assetNames == null)
        {
            _assetNames = new HashSet<string>();
            void Walk(string dir)
            {
                using var d = DirAccess.Open(dir);
                if (d == null) return;
                foreach (string sub in d.GetDirectories()) if (!sub.StartsWith('.')) Walk(dir.PathJoin(sub));
                foreach (string file in d.GetFiles()) _assetNames.Add(file);
            }
            Walk("res://assets");
        }
        return _assetNames.Contains(System.IO.Path.GetFileName(name));
    }

    // ---- look capture (cloud or PC): `-- --tuning-capture <tag>` -----------------------------------------------

    private async System.Threading.Tasks.Task RunCapture()
    {
        var args = OS.GetCmdlineUserArgs();
        int i = Array.IndexOf(args, "--tuning-capture");
        string tag = i + 1 < args.Length ? args[i + 1] : "tun";
        string only = System.Environment.GetEnvironmentVariable("SHOTS") ?? "";
        DirAccess.MakeDirRecursiveAbsolute(ProjectSettings.GlobalizePath("res://captures"));
        async System.Threading.Tasks.Task Frames(int n) { for (int k = 0; k < n; k++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
        async System.Threading.Tasks.Task Shot(string name)
        {
            if (only.Length > 0 && !only.Contains(name[0])) return;
            await Frames(3);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            GetViewport().GetTexture().GetImage().SavePng(ProjectSettings.GlobalizePath($"res://captures/{tag}_{name}.png"));
            GD.Print($"tuning capture {tag}_{name}");
        }
        await Frames(20);
        SetOpen(true);
        // a: the chaff page as opened
        _current = _files.FirstOrDefault(f => f.Path.EndsWith("chaff_settings.tres")) ?? _current;
        BuildPage(); RefreshSystemList();
        var hang = _current.Fields.FirstOrDefault(f => f.Name == "HangTime");
        if (hang != null) SetHelp(hang);
        await Shot("a_chaff");
        // b: some unsaved edits (marks, revert/reset buttons, counts), help on a placeholder field
        foreach (var (n, v) in new (string, Variant)[] { ("HangTime", 45f), ("RoundsPerResponse", 3L), ("FireAtAllThreats", false), ("CloudWidth", 55f) })
            if (_current.Fields.FirstOrDefault(f => f.Name == n) is { } f) Edit(f, v);
        if (_current.Fields.FirstOrDefault(f => f.Name == "EffectiveTime") is { } eff) SetHelp(eff);
        await Shot("b_unsaved");
        // c: the gun page (long, enums, published/estimate tags), scrolled half way
        _current = _files.FirstOrDefault(f => f.Path.Contains("gun_57mm")) ?? _current;
        BuildPage(); RefreshSystemList();
        await Frames(2);
        _pageScroll.ScrollVertical = 420;
        await Shot("c_gun");
        // d: search across all systems
        _search.Text = "range"; SetQuery("range");
        await Shot("d_search");
        _search.Text = ""; SetQuery("");
        // f, g, h: damage rules, a hull class and a warhead with their worked-out readouts; h after an edit
        foreach (var (shot, end) in new[] { ("f_rules", "damage_rules.tres"), ("g_hull", "lcs2_hull.tres"), ("h_warhead", "nsm_warhead.tres"),
                                         ("i_mobility", "lcs2_mobility.tres"), ("j_environment", "conditions.tres"), ("k_ew", "ew_rules.tres"),
                                         ("l_gun_parts", "gun_57mm_settings.tres"), ("m_projectile", "round_57mm_3p.tres"), ("n_mount", "mk110_mount.tres"),
                                         ("o_mg", "machine_gun_settings.tres"), ("p_hit_rules", "hit_rules.tres"),
                                         ("q_fog", "vision_rules.tres"), ("r_vision", "lcs2_vision.tres"),
                                         ("s_radar", "radar_rules.tres"), ("t_radar_set", "sea_giraffe.tres"), ("u_radar_fit", "lcs2_radar.tres") })
        {
            if (only.Length > 0 && !only.Contains(shot[0])) continue;
            _current = _files.FirstOrDefault(f => f.Path.EndsWith(end)) ?? _current;
            BuildPage(); RefreshSystemList();
            if (shot == "h_warhead" && _current.Fields.FirstOrDefault(f => f.Name == "ExplosionUnits") is { } eu) { Edit(eu, 2f); SetHelp(eu); }
            GD.Print($"tuning readout {shot}: {_readout?.Text.Replace('\n', '|')}");
            await Shot(shot);
        }
        // e: closed with unsaved edits (chip)
        SetOpen(false);
        var chipNode = GetNode<Control>("ChipRoot/Chip");
        GD.Print($"tuning chip visible={chipNode.IsVisibleInTree()} rect={chipNode.GetGlobalRect()} text={_chip.Text}");
        await Shot("e_chip");
        foreach (var f in _files) f.RevertToSaved();
        GameQuit.Request(GetTree());
    }
}
