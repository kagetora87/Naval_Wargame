using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Godot;
using NavalWargame.World;
using NavalWargame.World.Editor;
using NavalWargame.World.Scenarios;
using S = NavalWargame.Ui.Tactical.TacticalStyle;

namespace NavalWargame.Ui.Menu;

/// <summary>
/// Full-screen naval-tactical Main Menu overlay displayed over the live 3D procedural map.
/// Provides New Game (Campaign, Scenario, Custom, Development), Load Game, Settings
/// (Graphics, Sound, Controls), standalone Map Editor, standalone Scenario Editor,
/// and Exit Game with confirmation prompt.
/// </summary>
public partial class MainMenuOverlay : CanvasLayer
{
    public const string SettingsFilePath = "user://settings.json";

    public sealed class UserSettingsData
    {
        public int DisplayMode { get; set; } = 0; // 0=Windowed, 1=Borderless, 2=Fullscreen
        public bool VSync { get; set; } = true;
        public int MsaaIndex { get; set; } = 1; // 0=Off, 1=2x, 2=4x
        public float RenderScale { get; set; } = 1.0f;
        public bool TreesEnabled { get; set; } = true;
        public float MasterVolume { get; set; } = 0.85f;
        public float MusicVolume { get; set; } = 0.70f;
        public float AmbientVolume { get; set; } = 0.75f;
        public float SfxVolume { get; set; } = 0.85f;
    }

    public event Action NewCampaignRequested;
    public event Action NewScenarioBrowserRequested;
    public event Action<int> NewCustomSkirmishRequested;
    public event Action DevelopmentScenarioRequested;
    public event Action<string> LoadScenarioFileRequested;
    public event Action<string> LoadLayoutFileRequested;
    public event Action OpenMapEditorRequested;
    public event Action OpenScenarioEditorRequested;
    public event Action<UserSettingsData> SettingsApplied;

    public UserSettingsData Settings { get; private set; } = new();

    private Control _root;
    private PanelContainer _subPanel;
    private Label _subTitleLbl;
    private VBoxContainer _subBody;
    private PanelContainer _exitConfirmModal;
    private int _activeSettingsTab;
    private SpinBox _customSeedSpin;

    public override void _Ready()
    {
        Layer = 40;
        ProcessMode = ProcessModeEnum.Always;
        LoadSettingsFromDisk();
        BuildUi();
        ApplySettingsLive();
    }

    public void ShowMenu()
    {
        Visible = true;
        CloseSubPanel();
        if (_exitConfirmModal != null) _exitConfirmModal.Visible = false;
    }

    public void HideMenu()
    {
        Visible = false;
        CloseSubPanel();
        if (_exitConfirmModal != null) _exitConfirmModal.Visible = false;
    }

    private void BuildUi()
    {
        _root = new Control
        {
            Name = "MainMenuRoot",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Theme = S.GetBaseTheme(),
        };
        _root.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        AddChild(_root);

        // Subtle left-side tactical gradient/vignette backing so text is crisp over live ocean/islands
        var leftPanel = new PanelContainer
        {
            Name = "MainMenuLeftColumn",
            MouseFilter = Control.MouseFilterEnum.Stop,
        };
        leftPanel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.LeftWide);
        leftPanel.OffsetLeft = 48;
        leftPanel.OffsetRight = 398;
        leftPanel.OffsetTop = 56;
        leftPanel.OffsetBottom = -56;
        leftPanel.AddThemeStyleboxOverride("panel", S.PanelBox(S.Friendly, new Color(0.03f, 0.055f, 0.085f, 0.88f), 6, 20));
        _root.AddChild(leftPanel);

        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 10);
        leftPanel.AddChild(col);

        // Title Block
        var titleLbl = S.MakeLabel("NAVAL WARGAME", 28, S.Friendly);
        var subLbl = S.MakeLabel("LITTORAL COMMAND · EABO THEATRE", 12, S.RouteCyan);
        col.AddChild(titleLbl);
        col.AddChild(subLbl);
        col.AddChild(S.MakeDivider());

        col.AddChild(new Control { CustomMinimumSize = new Vector2(0, 4) });

        // Task Force Callsign Prefix selector (e.g. P -> PB, PW, PZ, PQ)
        col.AddChild(S.MakeLabel("FORCE CALLSIGN PREFIX", 10, S.TextMuted));
        var pfxRow = new HBoxContainer();
        pfxRow.AddThemeConstantOverride("separation", 6);
        var pfxEdit = new LineEdit
        {
            Text = Weapons.Doctrine.WarfareCommanderState.PlayerCallsignPrefix,
            MaxLength = 1,
            Alignment = HorizontalAlignment.Center,
            CustomMinimumSize = new Vector2(40f, 28f),
        };
        pfxEdit.AddThemeFontSizeOverride("font_size", 14);
        var pfxPreview = S.MakeLabel("", 11, S.RouteCyan);
        pfxPreview.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        void RefreshPfxPreview()
        {
            string p = Weapons.Doctrine.WarfareCommanderState.PlayerCallsignPrefix;
            pfxPreview.Text = $"{p}B · {p}W · {p}Z · {p}Q";
        }
        RefreshPfxPreview();
        pfxEdit.TextChanged += txt =>
        {
            if (string.IsNullOrWhiteSpace(txt)) return;
            string clean = Weapons.Doctrine.WarfareCommanderState.SanitizePrefix(txt);
            Weapons.Doctrine.WarfareCommanderState.PlayerCallsignPrefix = clean;
            if (pfxEdit.Text != clean) { pfxEdit.Text = clean; pfxEdit.CaretColumn = clean.Length; }
            RefreshPfxPreview();
        };
        var btnRandPfx = S.MakeButton("RANDOM", S.Unknown);
        btnRandPfx.CustomMinimumSize = new Vector2(74f, 28f);
        btnRandPfx.Pressed += () =>
        {
            string r = Weapons.Doctrine.WarfareCommanderState.RandomPrefix();
            pfxEdit.Text = r;
            RefreshPfxPreview();
        };
        pfxRow.AddChild(pfxEdit);
        pfxRow.AddChild(pfxPreview);
        pfxRow.AddChild(btnRandPfx);
        col.AddChild(pfxRow);

        col.AddChild(new Control { CustomMinimumSize = new Vector2(0, 6) });

        // Primary Menu Buttons
        AddMenuButton(col, "NEW GAME", S.HealthGood, primary: true, OpenNewGamePanel);
        AddMenuButton(col, "LOAD GAME", S.Friendly, primary: false, OpenLoadGamePanel);
        AddMenuButton(col, "SETTINGS", S.RouteCyan, primary: false, () => OpenSettingsPanel(0));

        col.AddChild(S.MakeDivider());
        col.AddChild(S.MakeLabel("AUTHORING & WORLD TOOLS", 10, S.TextMuted));

        AddMenuButton(col, "MAP EDITOR", S.HealthGood, primary: false, () =>
        {
            HideMenu();
            OpenMapEditorRequested?.Invoke();
        });
        AddMenuButton(col, "SCENARIO EDITOR", S.RouteCyan, primary: false, () =>
        {
            HideMenu();
            OpenScenarioEditorRequested?.Invoke();
        });
        AddMenuButton(col, "SHIP REGISTRY", S.Friendly, primary: false, () =>
        {
            GetNodeOrNull<Tactical.ShipRegistryPanel>("ShipRegistryPanel")?.QueueFree();
            AddChild(new Tactical.ShipRegistryPanel());
        });

        col.AddChild(new Control { SizeFlagsVertical = Control.SizeFlags.ExpandFill });
        col.AddChild(S.MakeDivider());

        AddMenuButton(col, "EXIT GAME", S.Hostile, primary: false, () =>
        {
            CloseSubPanel();
            if (_exitConfirmModal != null) _exitConfirmModal.Visible = true;
        });

        var verLbl = S.MakeLabel("ALPHA BUILD · LIVE PROCEDURAL ARCHIPELAGO", 10, S.TextMuted);
        verLbl.HorizontalAlignment = HorizontalAlignment.Center;
        col.AddChild(verLbl);

        // Right-side Dynamic Sub-Panel (New Game / Load Game / Settings)
        _subPanel = new PanelContainer
        {
            Name = "MainMenuSubPanel",
            Visible = false,
            MouseFilter = Control.MouseFilterEnum.Stop,
        };
        _subPanel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _subPanel.OffsetLeft = 424;
        _subPanel.OffsetRight = -56;
        _subPanel.OffsetTop = 56;
        _subPanel.OffsetBottom = -56;
        _subPanel.AddThemeStyleboxOverride("panel", S.PanelBox(S.PanelBorder, new Color(0.03f, 0.055f, 0.085f, 0.90f), 6, 18));
        _root.AddChild(_subPanel);

        var subRoot = new VBoxContainer();
        subRoot.AddThemeConstantOverride("separation", 10);
        _subPanel.AddChild(subRoot);

        var subHdr = new HBoxContainer();
        _subTitleLbl = S.MakeLabel("SUB-MENU", 18, S.Friendly);
        subHdr.AddChild(_subTitleLbl);
        subHdr.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
        var btnCloseSub = S.MakeButton("CLOSE", S.TextMuted);
        btnCloseSub.CustomMinimumSize = new Vector2(80, 28);
        btnCloseSub.Pressed += CloseSubPanel;
        subHdr.AddChild(btnCloseSub);
        subRoot.AddChild(subHdr);
        subRoot.AddChild(S.MakeDivider());

        var subScroll = new ScrollContainer
        {
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        _subBody = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _subBody.AddThemeConstantOverride("separation", 10);
        subScroll.AddChild(_subBody);
        subRoot.AddChild(subScroll);

        // Exit Confirmation Modal
        BuildExitConfirmModal();
    }

    private void BuildExitConfirmModal()
    {
        _exitConfirmModal = new PanelContainer
        {
            Name = "ExitConfirmModal",
            Visible = false,
            MouseFilter = Control.MouseFilterEnum.Stop,
            ZIndex = 60,
        };
        _exitConfirmModal.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.Center);
        _exitConfirmModal.OffsetLeft = -210;
        _exitConfirmModal.OffsetRight = 210;
        _exitConfirmModal.OffsetTop = -92;
        _exitConfirmModal.OffsetBottom = 92;
        _exitConfirmModal.AddThemeStyleboxOverride("panel", S.PanelBox(S.Hostile, S.PanelBgDeep, 6, 16));
        _root.AddChild(_exitConfirmModal);

        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 12);
        _exitConfirmModal.AddChild(col);

        col.AddChild(S.MakeLabel("EXIT NAVAL WARGAME?", 16, S.Hostile));
        col.AddChild(S.MakeLabel("Unsaved scenario or island map edits will be lost. Are you sure you want to quit to desktop?", 12, S.TextPrimary));
        col.AddChild(new Control { SizeFlagsVertical = Control.SizeFlags.ExpandFill });

        var row = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.End };
        row.AddThemeConstantOverride("separation", 10);
        var btnCancel = S.MakeButton("CANCEL", S.TextPrimary);
        btnCancel.CustomMinimumSize = new Vector2(110, 34);
        btnCancel.Pressed += () => _exitConfirmModal.Visible = false;
        var btnConfirm = S.MakeButton("EXIT TO DESKTOP", S.Hostile, primary: true);
        btnConfirm.CustomMinimumSize = new Vector2(150, 34);
        btnConfirm.Pressed += () => GameQuit.Request(GetTree(), 0);
        row.AddChild(btnCancel);
        row.AddChild(btnConfirm);
        col.AddChild(row);
    }

    private static Button AddMenuButton(VBoxContainer parent, string text, Color accent, bool primary, Action onPressed)
    {
        var btn = S.MakeButton(text, accent, primary);
        btn.CustomMinimumSize = new Vector2(0, 42);
        btn.AddThemeFontSizeOverride("font_size", 14);
        btn.Pressed += onPressed;
        parent.AddChild(btn);
        return btn;
    }

    private void CloseSubPanel()
    {
        if (_subPanel != null) _subPanel.Visible = false;
    }

    private void ClearSubBody()
    {
        if (_subBody == null) return;
        for (int i = _subBody.GetChildCount() - 1; i >= 0; i--)
            _subBody.GetChild(i).QueueFree();
    }

    // =========================================================================
    // NEW GAME (Campaign | Scenario | Custom | Development)
    // =========================================================================

    private void OpenNewGamePanel()
    {
        if (_exitConfirmModal != null) _exitConfirmModal.Visible = false;
        ClearSubBody();
        _subTitleLbl.Text = "NEW GAME · SELECT MODE";
        _subPanel.Visible = true;

        AddModeCard(
            "CAMPAIGN",
            "Progressive War-College CWC & EABO Curriculum. Advance through graded operations with persistent task-group readiness and logistics.",
            "START CAMPAIGN",
            S.HealthGood,
            () =>
            {
                HideMenu();
                NewCampaignRequested?.Invoke();
            });

        AddModeCard(
            "SCENARIO",
            "Browse all curated tactical operations and user-authored scenarios with full OPORD briefings, OOB inspection, and Pre-H-Hour planning.",
            "BROWSE SCENARIOS",
            S.Friendly,
            () =>
            {
                HideMenu();
                NewScenarioBrowserRequested?.Invoke();
            });

        // Custom Skirmish Card with Seed Picker
        var customCard = new PanelContainer();
        customCard.AddThemeStyleboxOverride("panel", S.PanelBox(S.RouteCyan, S.PanelBg, 5, 14));
        var cCol = new VBoxContainer();
        cCol.AddThemeConstantOverride("separation", 6);
        cCol.AddChild(S.MakeLabel("CUSTOM OPERATION", 15, S.RouteCyan));
        cCol.AddChild(S.MakeLabel("Launch a fresh procedural island chain with your chosen map seed, or jump directly into the Scenario Editor to build a bespoke OOB.", 12, S.TextMuted));
        var cRow = new HBoxContainer();
        cRow.AddThemeConstantOverride("separation", 10);
        cRow.AddChild(S.MakeLabel("MAP SEED:", 11, S.TextPrimary));
        _customSeedSpin = new SpinBox { MinValue = 1, MaxValue = 9999, Step = 1, Value = 11, CustomMinimumSize = new Vector2(96, 30) };
        cRow.AddChild(_customSeedSpin);
        cRow.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
        var btnLaunchCustom = S.MakeButton("LAUNCH CUSTOM SEED", S.RouteCyan, primary: true);
        btnLaunchCustom.CustomMinimumSize = new Vector2(180, 34);
        btnLaunchCustom.Pressed += () =>
        {
            int seed = (int)_customSeedSpin.Value;
            HideMenu();
            NewCustomSkirmishRequested?.Invoke(seed);
        };
        cRow.AddChild(btnLaunchCustom);
        cCol.AddChild(cRow);
        customCard.AddChild(cCol);
        _subBody.AddChild(customCard);

        AddModeCard(
            "DEVELOPMENT SANDBOX",
            "Original OceanTest proving ground: DDG-51 / LCS-2 task group, Virginia SSN, NMESIS EABO battery, live weapon & sensor hotkeys (F3–F12, F1 tuning).",
            "LAUNCH DEVELOPMENT",
            S.Unknown,
            () =>
            {
                HideMenu();
                DevelopmentScenarioRequested?.Invoke();
            });
    }

    private void AddModeCard(string title, string desc, string btnText, Color accent, Action onLaunch)
    {
        var card = new PanelContainer();
        card.AddThemeStyleboxOverride("panel", S.PanelBox(accent, S.PanelBg, 5, 14));
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 14);
        var textCol = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        textCol.AddThemeConstantOverride("separation", 4);
        textCol.AddChild(S.MakeLabel(title, 15, accent));
        var descLbl = S.MakeLabel(desc, 12, S.TextMuted);
        descLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        textCol.AddChild(descLbl);
        row.AddChild(textCol);

        var btn = S.MakeButton(btnText, accent, primary: true);
        btn.CustomMinimumSize = new Vector2(180, 38);
        btn.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        btn.Pressed += onLaunch;
        row.AddChild(btn);

        card.AddChild(row);
        _subBody.AddChild(card);
    }

    // =========================================================================
    // LOAD GAME (Saved Scenarios & Saved Island Layouts)
    // =========================================================================

    private void OpenLoadGamePanel()
    {
        if (_exitConfirmModal != null) _exitConfirmModal.Visible = false;
        ClearSubBody();
        _subTitleLbl.Text = "LOAD GAME · SAVED OPERATIONS & MAPS";
        _subPanel.Visible = true;

        _subBody.AddChild(S.MakeLabel("SAVED SCENARIOS (user://scenarios/)", 12, S.Friendly));
        var scenarios = ListJsonFiles("user://scenarios");
        if (scenarios.Count == 0)
        {
            _subBody.AddChild(S.MakeLabel("No saved custom scenarios yet. Create one in the Scenario Editor.", 11, S.TextMuted));
        }
        else
        {
            foreach (string path in scenarios)
            {
                string p = path;
                string name = Path.GetFileNameWithoutExtension(p);
                if (name.StartsWith("_")) continue;
                var row = new HBoxContainer();
                row.AddChild(S.MakeLabel(name, 12, S.TextPrimary));
                row.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
                var btn = S.MakeButton("LOAD & PLAY", S.Friendly);
                btn.CustomMinimumSize = new Vector2(130, 30);
                btn.Pressed += () =>
                {
                    HideMenu();
                    LoadScenarioFileRequested?.Invoke(p);
                };
                row.AddChild(btn);
                _subBody.AddChild(row);
            }
        }

        _subBody.AddChild(S.MakeDivider());
        _subBody.AddChild(S.MakeLabel("SAVED ISLAND LAYOUTS (user://layouts/)", 12, S.HealthGood));
        var layouts = ListJsonFiles("user://layouts");
        if (layouts.Count == 0)
        {
            _subBody.AddChild(S.MakeLabel("No saved island layouts yet. Build one in the Map Editor.", 11, S.TextMuted));
        }
        else
        {
            foreach (string path in layouts)
            {
                string p = path;
                string name = Path.GetFileNameWithoutExtension(p);
                var row = new HBoxContainer();
                row.AddChild(S.MakeLabel(name, 12, S.TextPrimary));
                row.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
                var btn = S.MakeButton("OPEN IN MAP EDITOR", S.HealthGood);
                btn.CustomMinimumSize = new Vector2(168, 30);
                btn.Pressed += () =>
                {
                    HideMenu();
                    LoadLayoutFileRequested?.Invoke(p);
                };
                row.AddChild(btn);
                _subBody.AddChild(row);
            }
        }
    }

    private static List<string> ListJsonFiles(string dirPath)
    {
        var list = new List<string>();
        DirAccess.MakeDirRecursiveAbsolute(dirPath);
        using var dir = DirAccess.Open(dirPath);
        if (dir == null) return list;
        dir.ListDirBegin();
        string fn = dir.GetNext();
        while (!string.IsNullOrEmpty(fn))
        {
            if (!dir.CurrentIsDir() && fn.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                list.Add($"{dirPath}/{fn}");
            fn = dir.GetNext();
        }
        dir.ListDirEnd();
        list.Sort(StringComparer.OrdinalIgnoreCase);
        return list;
    }

    // =========================================================================
    // SETTINGS (Graphics | Sound | Controls)
    // =========================================================================

    private void OpenSettingsPanel(int tabIndex)
    {
        if (_exitConfirmModal != null) _exitConfirmModal.Visible = false;
        _activeSettingsTab = Mathf.Clamp(tabIndex, 0, 2);
        ClearSubBody();
        _subTitleLbl.Text = "SETTINGS";
        _subPanel.Visible = true;

        var tabs = new HBoxContainer();
        tabs.AddThemeConstantOverride("separation", 8);
        string[] names = { "GRAPHICS", "SOUND", "CONTROLS" };
        for (int i = 0; i < 3; i++)
        {
            int idx = i;
            bool active = idx == _activeSettingsTab;
            var tb = S.MakeButton(names[i], active ? S.RouteCyan : S.PanelBorder, active);
            tb.CustomMinimumSize = new Vector2(130, 32);
            tb.Pressed += () => OpenSettingsPanel(idx);
            tabs.AddChild(tb);
        }
        _subBody.AddChild(tabs);
        _subBody.AddChild(S.MakeDivider());

        if (_activeSettingsTab == 0) BuildGraphicsSettings();
        else if (_activeSettingsTab == 1) BuildSoundSettings();
        else BuildControlsSettings();
    }

    private void BuildGraphicsSettings()
    {
        // Display Mode
        var modeOpt = new OptionButton { CustomMinimumSize = new Vector2(200, 30) };
        modeOpt.AddItem("Windowed", 0);
        modeOpt.AddItem("Borderless Fullscreen", 1);
        modeOpt.AddItem("Exclusive Fullscreen", 2);
        modeOpt.Selected = Mathf.Clamp(Settings.DisplayMode, 0, 2);
        modeOpt.ItemSelected += idx => { Settings.DisplayMode = (int)idx; ApplyAndSaveSettings(); };
        AddSettingRow("Display Mode", modeOpt);

        // VSync
        var vsyncChk = new CheckButton { ButtonPressed = Settings.VSync, Text = Settings.VSync ? "ON" : "OFF" };
        vsyncChk.Toggled += on => { Settings.VSync = on; vsyncChk.Text = on ? "ON" : "OFF"; ApplyAndSaveSettings(); };
        AddSettingRow("Vertical Sync (VSync)", vsyncChk);

        // MSAA
        var msaaOpt = new OptionButton { CustomMinimumSize = new Vector2(200, 30) };
        msaaOpt.AddItem("Disabled", 0);
        msaaOpt.AddItem("2x MSAA", 1);
        msaaOpt.AddItem("4x MSAA", 2);
        msaaOpt.Selected = Mathf.Clamp(Settings.MsaaIndex, 0, 2);
        msaaOpt.ItemSelected += idx => { Settings.MsaaIndex = (int)idx; ApplyAndSaveSettings(); };
        AddSettingRow("3D Anti-Aliasing (MSAA)", msaaOpt);

        // 3D Render Scale
        var scaleOpt = new OptionButton { CustomMinimumSize = new Vector2(200, 30) };
        scaleOpt.AddItem("75% (Performance)", 0);
        scaleOpt.AddItem("100% (Native)", 1);
        scaleOpt.Selected = Settings.RenderScale < 0.9f ? 0 : 1;
        scaleOpt.ItemSelected += idx => { Settings.RenderScale = idx == 0 ? 0.75f : 1.0f; ApplyAndSaveSettings(); };
        AddSettingRow("3D Render Scale", scaleOpt);

        // Island Vegetation
        var treeChk = new CheckButton { ButtonPressed = Settings.TreesEnabled, Text = Settings.TreesEnabled ? "ENABLED" : "DISABLED" };
        treeChk.Toggled += on => { Settings.TreesEnabled = on; treeChk.Text = on ? "ENABLED" : "DISABLED"; ApplyAndSaveSettings(); };
        AddSettingRow("Island Foliage / Trees", treeChk);
    }

    private void BuildSoundSettings()
    {
        AddVolumeSlider("Master Volume", Settings.MasterVolume, v => { Settings.MasterVolume = v; ApplyAndSaveSettings(); });
        AddVolumeSlider("Soundtrack Music", Settings.MusicVolume, v => { Settings.MusicVolume = v; ApplyAndSaveSettings(); });
        AddVolumeSlider("Ambient Ocean & Wind", Settings.AmbientVolume, v => { Settings.AmbientVolume = v; ApplyAndSaveSettings(); });
        AddVolumeSlider("Tactical UI & Weapons SFX", Settings.SfxVolume, v => { Settings.SfxVolume = v; ApplyAndSaveSettings(); });
    }

    private void BuildControlsSettings()
    {
        AddControlGroup("CAMERA & VIEWPORT", new[]
        {
            ("W / A / S / D", "Pan tactical camera"),
            ("Mouse Wheel", "Zoom in / out"),
            ("Q / E or Middle Mouse Drag", "Orbit camera heading & pitch"),
            ("F1", "Open developer tuning overlay"),
        });

        AddControlGroup("ISLAND MAP EDITOR", new[]
        {
            ("Left-Click / Drag", "Place building/stamp or drag road/fence/power/pier/runway"),
            ("R / Shift + R", "Rotate building 15° CW / 15° CCW"),
            ("Shift + Mouse Wheel Up / Down", "Smoothly rotate building CCW / CW"),
            ("Ctrl + Z / Ctrl + Y", "Undo / Redo placement & terrain grading"),
            ("Right-Click / Esc", "Cancel active tool or drag"),
        });

        AddControlGroup("TACTICAL CIC & SCENARIO EDITOR", new[]
        {
            ("Left-Click / Box Drag", "Select own units or radar tracks"),
            ("Right-Click (Tactical)", "Order move / waypoint / deselect"),
            ("P", "Define ASW / Patrol Box for selected unit"),
            ("Delete / Backspace (Scenario Ed)", "Delete selected OOB unit or minefield"),
        });
    }

    private void AddSettingRow(string label, Control control)
    {
        var row = new HBoxContainer();
        row.AddChild(S.MakeLabel(label, 13, S.TextPrimary));
        row.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
        row.AddChild(control);
        _subBody.AddChild(row);
    }

    private void AddVolumeSlider(string label, float initial, Action<float> onChanged)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 10);
        row.AddChild(S.MakeLabel(label, 13, S.TextPrimary));
        row.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });

        var valLbl = S.MakeLabel($"{Mathf.RoundToInt(initial * 100f)}%", 12, S.RouteCyan);
        valLbl.CustomMinimumSize = new Vector2(44, 0);
        valLbl.HorizontalAlignment = HorizontalAlignment.Right;

        var slider = new HSlider
        {
            MinValue = 0.0,
            MaxValue = 1.0,
            Step = 0.05,
            Value = initial,
            CustomMinimumSize = new Vector2(220, 26),
        };
        slider.ValueChanged += v =>
        {
            float fv = (float)v;
            valLbl.Text = $"{Mathf.RoundToInt(fv * 100f)}%";
            onChanged(fv);
        };
        row.AddChild(slider);
        row.AddChild(valLbl);
        _subBody.AddChild(row);
    }

    private void AddControlGroup(string header, (string Key, string Action)[] bindings)
    {
        _subBody.AddChild(S.MakeLabel(header, 12, S.RouteCyan));
        foreach (var (k, a) in bindings)
        {
            var row = new HBoxContainer();
            var keyLbl = S.MakeLabel(k, 12, S.HealthGood);
            keyLbl.CustomMinimumSize = new Vector2(230, 0);
            row.AddChild(keyLbl);
            row.AddChild(S.MakeLabel(a, 12, S.TextPrimary));
            _subBody.AddChild(row);
        }
        _subBody.AddChild(S.MakeDivider());
    }

    private void ApplyAndSaveSettings()
    {
        ApplySettingsLive();
        SaveSettingsToDisk();
    }

    private void ApplySettingsLive()
    {
        bool headless = string.Equals(DisplayServer.GetName(), "headless", StringComparison.OrdinalIgnoreCase);
        if (!headless)
        {
            var winMode = Settings.DisplayMode switch
            {
                1 => DisplayServer.WindowMode.Fullscreen,
                2 => DisplayServer.WindowMode.ExclusiveFullscreen,
                _ => DisplayServer.WindowMode.Windowed,
            };
            DisplayServer.WindowSetMode(winMode);
            DisplayServer.WindowSetVsyncMode(Settings.VSync ? DisplayServer.VSyncMode.Enabled : DisplayServer.VSyncMode.Disabled);

            var vp = GetViewport();
            if (vp != null)
            {
                vp.Msaa3D = Settings.MsaaIndex switch
                {
                    0 => Viewport.Msaa.Disabled,
                    2 => Viewport.Msaa.Msaa4X,
                    _ => Viewport.Msaa.Msaa2X,
                };
                vp.Scaling3DScale = Mathf.Clamp(Settings.RenderScale, 0.5f, 1.0f);
            }
        }

        int masterIdx = AudioServer.GetBusIndex("Master");
        if (masterIdx >= 0)
        {
            float db = Settings.MasterVolume <= 0.01f ? -80f : Mathf.LinearToDb(Settings.MasterVolume);
            AudioServer.SetBusVolumeDb(masterIdx, db);
            AudioServer.SetBusMute(masterIdx, Settings.MasterVolume <= 0.01f);
        }

        World.Audio.DynamicMusicController.Current?.SetUserVolume(Settings.MusicVolume);
        SettingsApplied?.Invoke(Settings);
    }

    private void LoadSettingsFromDisk()
    {
        if (!Godot.FileAccess.FileExists(SettingsFilePath)) return;
        try
        {
            using var f = Godot.FileAccess.Open(SettingsFilePath, Godot.FileAccess.ModeFlags.Read);
            string json = f?.GetAsText();
            if (!string.IsNullOrWhiteSpace(json))
            {
                var parsed = JsonSerializer.Deserialize<UserSettingsData>(json);
                if (parsed != null) Settings = parsed;
            }
        }
        catch { /* use defaults */ }
    }

    private void SaveSettingsToDisk()
    {
        try
        {
            string json = JsonSerializer.Serialize(Settings, new JsonSerializerOptions { WriteIndented = true });
            using var f = Godot.FileAccess.Open(SettingsFilePath, Godot.FileAccess.ModeFlags.Write);
            f?.StoreString(json);
        }
        catch { /* ignore */ }
    }
}
