using System;
using Godot;
using S = NavalWargame.Ui.Tactical.TacticalStyle;

namespace NavalWargame.Ui.Tactical;

/// <summary>
/// Developer-only Debug Tools window consolidating all sandbox weapon/sensor/AI/visual test functions
/// into collapsible sections and dropdowns so they stay out of the main tactical UI.
/// Opened via the yellow <c>DEBUG</c> button to the right of <c>DEBRIEF</c> on the top navigation bar;
/// automatically hidden when <see cref="OS.IsDebugBuild"/> is false (shipping builds).
/// </summary>
public partial class DebugToolsWindow : PanelContainer
{
    public sealed class DebugHooks
    {
        public Func<bool> Toggle054bOffensive;
        public Func<bool> Get054bOffensive;
        public Action<float> AdjustFleetSpeedKnots;
        public Func<float> GetFleetSpeedKnots;
        public Action OpenInstructorDrawer;
        public Action OpenScenarioEditor;

        public Action SpawnInboundSlow;
        public Action SpawnInboundFast;
        public Action ToggleTargetDefence;
        public Action ToggleOwnPointDefence;

        public Action FireNsm;
        public Action FireLightMissileBoat;
        public Action FireLightMissileShip;
        public Action FireGunBoat;
        public Action FireGunShip;
        public Action FireMachineGuns;
        public Action TriggerTestBlast;

        public Action OpenTuningScreen;
        public Action<int> SetOceanDebugView;
        public Action TriggerBowSplash;
        public Action<bool> SetLegacyTelemetryVisible;
        public Func<bool> GetLegacyTelemetryVisible;
    }

    public DebugHooks Hooks { get; set; } = new();

    private Button _btn054b;
    private Label _fleetSpdLbl;
    private OptionButton _weaponTestOpt;
    private OptionButton _oceanViewOpt;
    private CheckBox _chkLegacyHud;
    private Label _statusLbl;

    public override void _Ready()
    {
        CustomMinimumSize = new Vector2(360, 0);
        Size = new Vector2(360, 520);
        SetAnchorsPreset(LayoutPreset.TopRight);
        Position = new Vector2(-376, 48);
        Visible = false;
        MouseFilter = MouseFilterEnum.Stop;
        Theme = S.GetBaseTheme();
        AddThemeStyleboxOverride("panel", S.PanelBox(S.CautionAmber, S.PanelBgDeep, 3, 0));

        var root = new VBoxContainer();
        root.AddThemeConstantOverride("separation", 0);
        AddChild(root);

        // ---- Draggable Header Bar (Caution Amber accent)
        var btnClose = S.MakeNeutralButton("×");
        btnClose.CustomMinimumSize = new Vector2(28, 26);
        btnClose.Pressed += () => Visible = false;

        var headerBar = new PanelContainer();
        headerBar.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = S.PanelHeaderBg,
            BorderColor = new Color(S.CautionAmber.R, S.CautionAmber.G, S.CautionAmber.B, 0.55f),
            BorderWidthBottom = 1,
            ContentMarginLeft = 12, ContentMarginRight = 10, ContentMarginTop = 8, ContentMarginBottom = 8,
        });
        var hdrRow = new HBoxContainer();
        hdrRow.AddThemeConstantOverride("separation", 8);
        var hdrText = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        hdrText.AddThemeConstantOverride("separation", 1);
        hdrText.AddChild(S.MakeSectionHeader("DEVELOPER ONLY  /  STRIPPED IN RELEASE", S.CautionAmber));
        hdrText.AddChild(S.MakeHeading("Debug & Sandbox Tools", 17, S.TextPrimary, bold: true));
        hdrRow.AddChild(hdrText);
        hdrRow.AddChild(btnClose);
        headerBar.AddChild(hdrRow);
        S.MakeDraggable(this, headerBar);
        root.AddChild(headerBar);

        // ---- Scrollable Collapsible Sections
        var scroll = new ScrollContainer
        {
            CustomMinimumSize = new Vector2(0, 410),
            SizeFlagsVertical = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        var bodyMargin = new MarginContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        bodyMargin.AddThemeConstantOverride("margin_left", 12);
        bodyMargin.AddThemeConstantOverride("margin_right", 12);
        bodyMargin.AddThemeConstantOverride("margin_top", 10);
        bodyMargin.AddThemeConstantOverride("margin_bottom", 10);

        var body = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        body.AddThemeConstantOverride("separation", 8);
        bodyMargin.AddChild(body);
        scroll.AddChild(bodyMargin);
        root.AddChild(scroll);

        // 1. Hostile AI & Scenario Overrides
        var aiSec = AddCollapsibleSection(body, "HOSTILE AI & SCENARIO OVERRIDES", expandedByDefault: true);

        _btn054b = S.MakeNeutralButton("Type 054B (FFG-545): PASSIVE");
        _btn054b.CustomMinimumSize = new Vector2(0, 30);
        _btn054b.Pressed += () =>
        {
            bool active = Hooks.Toggle054bOffensive?.Invoke() ?? false;
            Refresh054bButton(active);
            SetStatus(active ? "Type 054B offensive anti-ship auth ACTIVE." : "Type 054B set to PASSIVE.");
        };
        aiSec.AddChild(_btn054b);

        var spdRow = new HBoxContainer();
        spdRow.AddThemeConstantOverride("separation", 6);
        var spdKey = S.MakeLabel("Sandbox Fleet Speed", 11, S.TextMuted);
        spdKey.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _fleetSpdLbl = S.MakeMonoLabel("21 kn", 12, S.TextPrimary, medium: true);
        var btnSlow = S.MakeNeutralButton("-2");
        btnSlow.CustomMinimumSize = new Vector2(36, 26);
        btnSlow.Pressed += () => { Hooks.AdjustFleetSpeedKnots?.Invoke(-2f); RefreshState(); SetStatus("Fleet speed -2 kn."); };
        var btnFast = S.MakeNeutralButton("+2");
        btnFast.CustomMinimumSize = new Vector2(36, 26);
        btnFast.Pressed += () => { Hooks.AdjustFleetSpeedKnots?.Invoke(2f); RefreshState(); SetStatus("Fleet speed +2 kn."); };
        spdRow.AddChild(spdKey);
        spdRow.AddChild(_fleetSpdLbl);
        spdRow.AddChild(btnSlow);
        spdRow.AddChild(btnFast);
        aiSec.AddChild(spdRow);

        var toolsRow = new HBoxContainer();
        toolsRow.AddThemeConstantOverride("separation", 6);
        var btnInst = S.MakeNeutralButton("Instructor Injects");
        btnInst.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        btnInst.Pressed += () => { Hooks.OpenInstructorDrawer?.Invoke(); SetStatus("Toggled Instructor Inject Drawer."); };
        var btnEd = S.MakeNeutralButton("Scenario Editor");
        btnEd.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        btnEd.Pressed += () => { Hooks.OpenScenarioEditor?.Invoke(); SetStatus("Toggled Scenario Editor."); };
        toolsRow.AddChild(btnInst);
        toolsRow.AddChild(btnEd);
        aiSec.AddChild(toolsRow);

        // 2. Air Defense & Inbound Threats
        var adSec = AddCollapsibleSection(body, "AIR DEFENSE & INBOUND THREATS", expandedByDefault: true);

        var inbRow = new HBoxContainer();
        inbRow.AddThemeConstantOverride("separation", 6);
        var btnSlowInb = S.MakeNeutralButton("Inbound Slow (F9)");
        btnSlowInb.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        btnSlowInb.Pressed += () => { Hooks.SpawnInboundSlow?.Invoke(); SetStatus("Spawned inbound slow missile."); };
        var btnFastInb = S.MakeNeutralButton("Inbound Fast (F10)");
        btnFastInb.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        btnFastInb.Pressed += () => { Hooks.SpawnInboundFast?.Invoke(); SetStatus("Spawned inbound fast missile."); };
        inbRow.AddChild(btnSlowInb);
        inbRow.AddChild(btnFastInb);
        adSec.AddChild(inbRow);

        var defRow = new HBoxContainer();
        defRow.AddThemeConstantOverride("separation", 6);
        var btnTgtDef = S.MakeNeutralButton("Target Defenses (F11)");
        btnTgtDef.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        btnTgtDef.Pressed += () => { Hooks.ToggleTargetDefence?.Invoke(); SetStatus("Toggled target ship defenses."); };
        var btnOwnPd = S.MakeNeutralButton("Own SeaRAM (F12)");
        btnOwnPd.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        btnOwnPd.Pressed += () => { Hooks.ToggleOwnPointDefence?.Invoke(); SetStatus("Toggled own ship SeaRAM."); };
        defRow.AddChild(btnTgtDef);
        defRow.AddChild(btnOwnPd);
        adSec.AddChild(defRow);

        // 3. Weapons & Ballistics Tests (Dropdown + Execute)
        var wpnSec = AddCollapsibleSection(body, "WEAPONS & BALLISTICS TESTS", expandedByDefault: false);

        var wpnRow = new HBoxContainer();
        wpnRow.AddThemeConstantOverride("separation", 6);
        _weaponTestOpt = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 30) };
        _weaponTestOpt.AddItem("Fire NSM Salvo (F5)", 0);
        _weaponTestOpt.AddItem("Light Missile → TEST Boat (F6)", 1);
        _weaponTestOpt.AddItem("Light Missile → Target Ship (F7)", 2);
        _weaponTestOpt.AddItem("57mm Gun Burst → Boat (F8)", 3);
        _weaponTestOpt.AddItem("57mm Gun Burst → Ship (Shift+F8)", 4);
        _weaponTestOpt.AddItem("Machine Guns → Boat (M)", 5);
        _weaponTestOpt.AddItem("Deck Test Blast (Shift+M)", 6);
        var btnExecWpn = S.MakeSemanticButton("EXEC", S.ButtonKind.Caution);
        btnExecWpn.CustomMinimumSize = new Vector2(68, 30);
        btnExecWpn.Pressed += ExecuteSelectedWeaponTest;
        wpnRow.AddChild(_weaponTestOpt);
        wpnRow.AddChild(btnExecWpn);
        wpnSec.AddChild(wpnRow);

        // 4. Visuals, Ocean & Tuning
        var visSec = AddCollapsibleSection(body, "VISUALS, OCEAN & TUNING", expandedByDefault: false);

        var visRow1 = new HBoxContainer();
        visRow1.AddThemeConstantOverride("separation", 6);
        var btnTuning = S.MakeNeutralButton("Tuning Screen (F1)");
        btnTuning.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        btnTuning.Pressed += () => { Hooks.OpenTuningScreen?.Invoke(); SetStatus("Opened Tuning Screen."); };
        var btnSplash = S.MakeNeutralButton("Bow Splash (F4)");
        btnSplash.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        btnSplash.Pressed += () => { Hooks.TriggerBowSplash?.Invoke(); SetStatus("Triggered bow splash."); };
        visRow1.AddChild(btnTuning);
        visRow1.AddChild(btnSplash);
        visSec.AddChild(visRow1);

        var oceanRow = new HBoxContainer();
        oceanRow.AddThemeConstantOverride("separation", 6);
        oceanRow.AddChild(S.MakeLabel("Ocean View (F3)", 11, S.TextMuted));
        _oceanViewOpt = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 28) };
        _oceanViewOpt.AddItem("Normal", 0);
        _oceanViewOpt.AddItem("Raw Wake Texture", 1);
        _oceanViewOpt.AddItem("Final Foam", 2);
        _oceanViewOpt.ItemSelected += idx =>
        {
            Hooks.SetOceanDebugView?.Invoke((int)idx);
            SetStatus($"Ocean debug view: {_oceanViewOpt.GetItemText((int)idx)}.");
        };
        oceanRow.AddChild(_oceanViewOpt);
        visSec.AddChild(oceanRow);

        _chkLegacyHud = new CheckBox { Text = "Show Legacy FPS / Hotkey Strip", ButtonPressed = false };
        _chkLegacyHud.AddThemeFontSizeOverride("font_size", 11);
        _chkLegacyHud.Toggled += on =>
        {
            Hooks.SetLegacyTelemetryVisible?.Invoke(on);
            SetStatus(on ? "Legacy telemetry overlay ON." : "Legacy telemetry overlay OFF.");
        };
        visSec.AddChild(_chkLegacyHud);

        // ---- Status Footer
        var foot = new PanelContainer();
        foot.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = S.PanelHeaderBg,
            BorderColor = S.Divider,
            BorderWidthTop = 1,
            ContentMarginLeft = 12, ContentMarginRight = 12, ContentMarginTop = 6, ContentMarginBottom = 6,
        });
        _statusLbl = S.MakeMonoLabel("READY · DEV BUILD", 10, S.TextMuted);
        foot.AddChild(_statusLbl);
        root.AddChild(foot);
    }

    public void RefreshState()
    {
        if (_btn054b != null && Hooks.Get054bOffensive != null)
            Refresh054bButton(Hooks.Get054bOffensive());
        if (_fleetSpdLbl != null && Hooks.GetFleetSpeedKnots != null)
            _fleetSpdLbl.Text = $"{Hooks.GetFleetSpeedKnots():0} kn";
        if (_chkLegacyHud != null && Hooks.GetLegacyTelemetryVisible != null)
            _chkLegacyHud.SetPressedNoSignal(Hooks.GetLegacyTelemetryVisible());
    }

    private void Refresh054bButton(bool active)
    {
        if (_btn054b == null) return;
        _btn054b.Text = active ? "Type 054B (FFG-545): ACTIVE" : "Type 054B (FFG-545): PASSIVE";
        _btn054b.AddThemeStyleboxOverride("normal", S.ButtonBox(active ? S.AlertRed : S.StructuralSteel, active));
        _btn054b.AddThemeColorOverride("font_color", active ? S.TextPrimary : S.TextMuted);
    }

    private void ExecuteSelectedWeaponTest()
    {
        if (_weaponTestOpt == null) return;
        switch (_weaponTestOpt.Selected)
        {
            case 0: Hooks.FireNsm?.Invoke(); SetStatus("Executed: Fire NSM Salvo."); break;
            case 1: Hooks.FireLightMissileBoat?.Invoke(); SetStatus("Executed: Light Missile → TEST Boat."); break;
            case 2: Hooks.FireLightMissileShip?.Invoke(); SetStatus("Executed: Light Missile → Target Ship."); break;
            case 3: Hooks.FireGunBoat?.Invoke(); SetStatus("Executed: 57mm Gun → Boat."); break;
            case 4: Hooks.FireGunShip?.Invoke(); SetStatus("Executed: 57mm Gun → Ship."); break;
            case 5: Hooks.FireMachineGuns?.Invoke(); SetStatus("Executed: Machine Guns → Boat."); break;
            case 6: Hooks.TriggerTestBlast?.Invoke(); SetStatus("Executed: Deck Test Blast."); break;
        }
    }

    private void SetStatus(string msg)
    {
        if (_statusLbl != null) _statusLbl.Text = msg;
    }

    private static VBoxContainer AddCollapsibleSection(VBoxContainer parent, string title, bool expandedByDefault)
    {
        var card = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        card.AddThemeStyleboxOverride("panel", S.InsetBox(pad: 8));
        var wrap = new VBoxContainer();
        wrap.AddThemeConstantOverride("separation", 6);
        card.AddChild(wrap);

        bool expanded = expandedByDefault;
        var toggle = new Button
        {
            Text = $"{(expanded ? "▾" : "▸")}  {title}",
            Alignment = HorizontalAlignment.Left,
            FocusMode = FocusModeEnum.None,
            CustomMinimumSize = new Vector2(0, 24),
        };
        if (S.FontHeading != null) toggle.AddThemeFontOverride("font", S.FontHeading);
        toggle.AddThemeFontSizeOverride("font_size", 11);
        toggle.AddThemeColorOverride("font_color", S.TextPrimary);
        toggle.AddThemeColorOverride("font_hover_color", S.CautionAmber);
        toggle.AddThemeStyleboxOverride("normal", new StyleBoxEmpty());
        toggle.AddThemeStyleboxOverride("hover", new StyleBoxEmpty());
        toggle.AddThemeStyleboxOverride("pressed", new StyleBoxEmpty());

        var content = new VBoxContainer { Visible = expanded };
        content.AddThemeConstantOverride("separation", 6);

        toggle.Pressed += () =>
        {
            UiSfx.PlayClick(toggle);
            expanded = !expanded;
            content.Visible = expanded;
            toggle.Text = $"{(expanded ? "▾" : "▸")}  {title}";
        };

        wrap.AddChild(toggle);
        wrap.AddChild(content);
        parent.AddChild(card);
        return content;
    }
}
