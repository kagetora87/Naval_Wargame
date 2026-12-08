using System;
using Godot;
using NavalWargame.World;
using S = NavalWargame.Ui.Tactical.TacticalStyle;

namespace NavalWargame.Ui.Menu;

/// <summary>
/// In-game Pause Menu overlay opened via the top-bar <c>MENU</c> button or <c>Esc</c> during gameplay.
/// Pauses the simulation (<c>ProcessMode = Always</c>) and lets the player Resume, Save Game,
/// Save &amp; Quit, adjust Settings, or cleanly Return to Main Menu without unexpectedly wiping progress.
/// </summary>
public partial class PauseMenuOverlay : CanvasLayer
{
    public event Action ResumeRequested;
    public event Func<string> SaveRequested;
    public event Action ReturnToMainMenuRequested;
    public event Action<MainMenuOverlay.UserSettingsData> SettingsApplied;

    private Control _root;
    private VBoxContainer _mainButtons;
    private VBoxContainer _settingsPanel;
    private Label _statusLbl;
    private HSlider _musicSlider;
    private Label _musicValLbl;
    private HSlider _uiScaleSlider;
    private Label _uiScaleValLbl;
    private CheckBox _treesCheck;
    private MainMenuOverlay.UserSettingsData _settings = new();

    public bool IsOpen => Visible;

    public override void _Ready()
    {
        Layer = 55;
        ProcessMode = ProcessModeEnum.Always;
        Visible = false;

        _root = new Control { Name = "PauseRoot", MouseFilter = Control.MouseFilterEnum.Stop, Theme = S.GetBaseTheme() };
        _root.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        AddChild(_root);

        var backdrop = new ColorRect { Color = new Color(0.02f, 0.04f, 0.07f, 0.72f), MouseFilter = Control.MouseFilterEnum.Stop };
        backdrop.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _root.AddChild(backdrop);

        var center = new CenterContainer();
        center.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _root.AddChild(center);

        var card = new PanelContainer { CustomMinimumSize = new Vector2(380, 0) };
        card.AddThemeStyleboxOverride("panel", S.PanelBox(S.PanelBorder, S.PanelBgDeep, 4, 24));
        center.AddChild(card);

        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 10);
        card.AddChild(col);

        var emblemWrap = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        emblemWrap.AddChild(new Tactical.CwcBrandAssets.EmblemControl(44f));
        col.AddChild(emblemWrap);

        var title = S.MakeHeading("SIMULATION PAUSED", 22, S.TextPrimary, bold: true);
        title.HorizontalAlignment = HorizontalAlignment.Center;
        col.AddChild(title);

        var sub = S.MakeSectionHeader($"{S.GameShortTitle}  /  TACTICAL VIEW", S.TextMuted);
        sub.HorizontalAlignment = HorizontalAlignment.Center;
        col.AddChild(sub);
        col.AddChild(new Control { CustomMinimumSize = new Vector2(0, 4) });
        col.AddChild(S.MakeDivider());
        col.AddChild(new Control { CustomMinimumSize = new Vector2(0, 4) });

        // ---- Main Pause Buttons (neutral administrative actions; cyan reserved for primary Resume)
        _mainButtons = new VBoxContainer();
        _mainButtons.AddThemeConstantOverride("separation", 8);
        col.AddChild(_mainButtons);

        var btnResume = MakeMenuBtn("RESUME SIMULATION", active: true);
        btnResume.Pressed += CloseAndResume;
        _mainButtons.AddChild(btnResume);

        var btnSave = MakeMenuBtn("SAVE GAME");
        btnSave.Pressed += () =>
        {
            string msg = SaveRequested?.Invoke() ?? "Saved.";
            ShowStatus(msg, S.StatusReady);
        };
        _mainButtons.AddChild(btnSave);

        var btnSaveQuit = MakeMenuBtn("SAVE & EXIT TO DESKTOP");
        btnSaveQuit.Pressed += () =>
        {
            SaveRequested?.Invoke();
            GetTree().Paused = false;
            GameQuit.Request(GetTree(), 0);
        };
        _mainButtons.AddChild(btnSaveQuit);

        var btnSettings = MakeMenuBtn("SETTINGS");
        btnSettings.Pressed += () =>
        {
            _mainButtons.Visible = false;
            _settingsPanel.Visible = true;
            _statusLbl.Text = "";
        };
        _mainButtons.AddChild(btnSettings);

        _mainButtons.AddChild(S.MakeDivider());

        var btnMainMenu = MakeMenuBtn("RETURN TO MAIN MENU");
        btnMainMenu.Pressed += () =>
        {
            Visible = false;
            GetTree().Paused = false;
            ReturnToMainMenuRequested?.Invoke();
        };
        _mainButtons.AddChild(btnMainMenu);

        // ---- Inline Settings Sub-Panel
        _settingsPanel = new VBoxContainer { Visible = false };
        _settingsPanel.AddThemeConstantOverride("separation", 8);
        col.AddChild(_settingsPanel);

        _settingsPanel.AddChild(S.MakeSectionHeader("SETTINGS", S.CommandCyan));

        var volRow = new HBoxContainer();
        volRow.AddThemeConstantOverride("separation", 8);
        var volLbl = S.MakeLabel("Music Volume", 12, S.TextPrimary);
        volLbl.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _musicValLbl = S.MakeMonoLabel("70%", 12, S.CommandCyan, medium: true);
        volRow.AddChild(volLbl);
        volRow.AddChild(_musicValLbl);
        _settingsPanel.AddChild(volRow);

        _musicSlider = new HSlider { MinValue = 0, MaxValue = 1, Step = 0.05, Value = 0.7, CustomMinimumSize = new Vector2(0, 20) };
        _musicSlider.ValueChanged += v =>
        {
            _settings.MusicVolume = (float)v;
            _musicValLbl.Text = $"{Mathf.RoundToInt((float)v * 100f)}%";
        };
        _settingsPanel.AddChild(_musicSlider);

        var scaleRow = new HBoxContainer();
        scaleRow.AddThemeConstantOverride("separation", 8);
        var scaleLbl = S.MakeLabel("UI Scale", 12, S.TextPrimary);
        scaleLbl.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _uiScaleValLbl = S.MakeMonoLabel("115%", 12, S.CommandCyan, medium: true);
        scaleRow.AddChild(scaleLbl);
        scaleRow.AddChild(_uiScaleValLbl);
        _settingsPanel.AddChild(scaleRow);

        _uiScaleSlider = new HSlider { MinValue = 0.85, MaxValue = 1.30, Step = 0.05, Value = 1.15, CustomMinimumSize = new Vector2(0, 20) };
        _uiScaleSlider.ValueChanged += v =>
        {
            _settings.UiScale = Mathf.Clamp((float)v, 0.85f, 1.30f);
            _uiScaleValLbl.Text = $"{Mathf.RoundToInt(_settings.UiScale * 100f)}%";
        };
        _settingsPanel.AddChild(_uiScaleSlider);

        _treesCheck = new CheckBox { Text = "Render Island Forests (Trees)", ButtonPressed = true };
        _treesCheck.AddThemeFontSizeOverride("font_size", 12);
        _treesCheck.Toggled += on => _settings.TreesEnabled = on;
        _settingsPanel.AddChild(_treesCheck);

        var setBtns = new HBoxContainer();
        setBtns.AddThemeConstantOverride("separation", 8);
        var btnApply = S.MakeSemanticButton("APPLY", S.ButtonKind.Active);
        btnApply.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        btnApply.Pressed += () =>
        {
            SettingsApplied?.Invoke(_settings);
            ShowStatus("Settings applied.", S.StatusReady);
            _settingsPanel.Visible = false;
            _mainButtons.Visible = true;
        };
        var btnBack = S.MakeNeutralButton("BACK");
        btnBack.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        btnBack.Pressed += () =>
        {
            _settingsPanel.Visible = false;
            _mainButtons.Visible = true;
        };
        setBtns.AddChild(btnApply);
        setBtns.AddChild(btnBack);
        _settingsPanel.AddChild(setBtns);

        _statusLbl = S.MakeLabel("", 11, S.StatusReady);
        _statusLbl.HorizontalAlignment = HorizontalAlignment.Center;
        _statusLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        col.AddChild(_statusLbl);

        var escCue = S.MakeMonoLabel("ESC  /  RESUME", 10, S.TextDim);
        escCue.HorizontalAlignment = HorizontalAlignment.Center;
        col.AddChild(escCue);
    }

    public void Open(MainMenuOverlay.UserSettingsData currentSettings)
    {
        if (currentSettings != null)
        {
            _settings = currentSettings;
            if (_musicSlider != null) _musicSlider.Value = currentSettings.MusicVolume;
            if (_musicValLbl != null) _musicValLbl.Text = $"{Mathf.RoundToInt(currentSettings.MusicVolume * 100f)}%";
            if (_uiScaleSlider != null) _uiScaleSlider.Value = Mathf.Clamp(currentSettings.UiScale, 0.85f, 1.30f);
            if (_uiScaleValLbl != null) _uiScaleValLbl.Text = $"{Mathf.RoundToInt(Mathf.Clamp(currentSettings.UiScale, 0.85f, 1.30f) * 100f)}%";
            if (_treesCheck != null) _treesCheck.ButtonPressed = currentSettings.TreesEnabled;
        }
        _mainButtons.Visible = true;
        _settingsPanel.Visible = false;
        _statusLbl.Text = "";
        Visible = true;
        GetTree().Paused = true;
    }

    public void CloseAndResume()
    {
        Visible = false;
        GetTree().Paused = false;
        ResumeRequested?.Invoke();
    }

    public override void _Input(InputEvent @event)
    {
        if (!Visible) return;
        if (@event is InputEventKey ke && ke.Pressed && !ke.Echo && ke.Keycode == Key.Escape)
        {
            if (_settingsPanel.Visible)
            {
                _settingsPanel.Visible = false;
                _mainButtons.Visible = true;
            }
            else
            {
                CloseAndResume();
            }
            GetViewport().SetInputAsHandled();
        }
    }

    private void ShowStatus(string text, Color col)
    {
        _statusLbl.Text = text ?? "";
        _statusLbl.AddThemeColorOverride("font_color", col);
    }

    private static Button MakeMenuBtn(string text, bool active = false)
    {
        var b = S.MakeNeutralButton(text, active);
        b.CustomMinimumSize = new Vector2(0, 38);
        b.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        return b;
    }
}
