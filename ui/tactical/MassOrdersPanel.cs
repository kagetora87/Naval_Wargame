using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using NavalWargame.Sensors.Emcon;
using NavalWargame.Ships;
using NavalWargame.Ships.Hulls;
using NavalWargame.Ships.Orders;
using S = NavalWargame.Ui.Tactical.TacticalStyle;

namespace NavalWargame.Ui.Tactical;

/// <summary>
/// Compact floating Mass Orders control window shown when 2 or more friendly ships are drag-selected.
/// Lets the player assign a formation preset (or custom formation), steer formation course, set formation speed,
/// issue synchronized formation move orders, or open the <see cref="ScreenCommanderWindow"/>.
/// </summary>
public partial class MassOrdersPanel : PanelContainer
{
    public const float PanelWidth = 340f;

    public event Action Closed;
    public event Action ScreenCommanderRequested;

    public readonly List<Ship> SelectedShips = new();
    public FormationGroup ActiveFormation { get; private set; }

    private Label _titleLbl, _shipsLbl, _formStatusLbl, _courseVal, _speedVal;
    private OptionButton _formOpt;
    private HSlider _courseSlider, _speedSlider;
    private readonly Button[] _emconBtns = new Button[4];
    private OptionButton _fleetDcOpt, _fleetShedOpt;
    private bool _syncingFleetDc;
    private bool _syncing, _draggingCourse, _draggingSpeed;
    private int _knownTemplateCount = -1;

    public override void _Ready()
    {
        CustomMinimumSize = new Vector2(PanelWidth, 0);
        SetAnchorsPreset(LayoutPreset.TopRight);
        GrowHorizontal = GrowDirection.Begin;
        OffsetLeft = -PanelWidth - 14f;
        OffsetRight = -14f;
        OffsetTop = 14f;
        MouseFilter = MouseFilterEnum.Stop;
        AddThemeStyleboxOverride("panel", S.PanelBox(S.PanelBorder, S.PanelBg, 3, 10));

        var root = new VBoxContainer();
        root.AddThemeConstantOverride("separation", 6);
        AddChild(root);

        // ---- Header
        var hdr = new HBoxContainer();
        var titleBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        titleBox.AddThemeConstantOverride("separation", 0);
        _titleLbl = S.MakeLabel("MASS ORDERS", 14, S.Friendly);
        _shipsLbl = S.MakeLabel("0 ships selected", 10, S.TextMuted);
        _shipsLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        titleBox.AddChild(_titleLbl);
        titleBox.AddChild(_shipsLbl);
        var close = S.MakeButton("×", S.TextMuted);
        close.CustomMinimumSize = new Vector2(26, 22);
        close.Pressed += () => { Visible = false; Closed?.Invoke(); };
        hdr.AddChild(titleBox);
        hdr.AddChild(close);
        root.AddChild(hdr);

        root.AddChild(S.MakeDivider());

        // ---- Formation preset selector
        var fHdr = new HBoxContainer();
        var fl = S.MakeLabel("FORMATION", 10, S.Friendly);
        fl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _formStatusLbl = S.MakeLabel("INDEPENDENT", 10, S.TextMuted);
        fHdr.AddChild(fl);
        fHdr.AddChild(_formStatusLbl);
        root.AddChild(fHdr);

        var fRow = new HBoxContainer();
        fRow.AddThemeConstantOverride("separation", 6);
        _formOpt = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill, FocusMode = FocusModeEnum.None };
        _formOpt.AddThemeFontSizeOverride("font_size", 11);
        _formOpt.ItemSelected += _ => UiSfx.PlayClick(this);
        var btnSetForm = S.MakeButton("SET", S.Friendly, primary: true);
        btnSetForm.Pressed += ApplySelectedFormation;
        fRow.AddChild(_formOpt);
        fRow.AddChild(btnSetForm);
        root.AddChild(fRow);

        root.AddChild(S.MakeDivider());

        // ---- Formation Course
        var cRow = new HBoxContainer();
        cRow.AddThemeConstantOverride("separation", 6);
        cRow.AddChild(S.MakeLabel("Course", 11, S.TextMuted));
        _courseSlider = new HSlider { MinValue = 0f, MaxValue = 359f, Step = 1f, SizeFlagsHorizontal = SizeFlags.ExpandFill, FocusMode = FocusModeEnum.None };
        _courseSlider.DragStarted += () => _draggingCourse = true;
        _courseSlider.DragEnded += _ => _draggingCourse = false;
        _courseSlider.ValueChanged += v =>
        {
            if (_syncing) return;
            var grp = EnsureFormation();
            grp?.SetCourse((float)v);
            _courseVal.Text = $"{v:000}°";
        };
        _courseVal = S.MakeLabel("000°", 11, S.Friendly);
        _courseVal.CustomMinimumSize = new Vector2(44, 0);
        _courseVal.HorizontalAlignment = HorizontalAlignment.Right;
        cRow.AddChild(_courseSlider);
        cRow.AddChild(_courseVal);
        root.AddChild(cRow);

        // ---- Formation Speed
        var sRow = new HBoxContainer();
        sRow.AddThemeConstantOverride("separation", 6);
        sRow.AddChild(S.MakeLabel("Speed", 11, S.TextMuted));
        _speedSlider = new HSlider { MinValue = 0f, MaxValue = 32f, Step = 0.5f, SizeFlagsHorizontal = SizeFlags.ExpandFill, FocusMode = FocusModeEnum.None };
        _speedSlider.DragStarted += () => _draggingSpeed = true;
        _speedSlider.DragEnded += _ => _draggingSpeed = false;
        _speedSlider.ValueChanged += v =>
        {
            if (_syncing) return;
            ApplyGroupSpeed((float)v);
            _speedVal.Text = $"{v:0.0} kn";
        };
        _speedVal = S.MakeLabel("0.0 kn", 11, S.Friendly);
        _speedVal.CustomMinimumSize = new Vector2(48, 0);
        _speedVal.HorizontalAlignment = HorizontalAlignment.Right;
        sRow.AddChild(_speedSlider);
        sRow.AddChild(_speedVal);
        root.AddChild(sRow);

        var telRow = new HBoxContainer();
        telRow.AddThemeConstantOverride("separation", 3);
        (string lbl, float frac)[] telegraphs = { ("STOP", 0f), ("1/3", 0.33f), ("2/3", 0.66f), ("STD", 0.80f), ("FLANK", 1f) };
        foreach (var (lbl, frac) in telegraphs)
        {
            var b = S.MakeButton(lbl, S.Friendly);
            b.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            b.AddThemeFontSizeOverride("font_size", 10);
            float f = frac;
            b.Pressed += () =>
            {
                ApplyGroupSpeed(GroupMaxSpeedKnots() * f);
                Refresh();
            };
            telRow.AddChild(b);
        }
        root.AddChild(telRow);

        // ---- Fleet-wide EMCON bar
        var emHdr = S.MakeLabel("FLEET EMCON", 10, S.Unknown);
        root.AddChild(emHdr);
        var emRow = new HBoxContainer();
        emRow.AddThemeConstantOverride("separation", 3);
        EmconState[] emStates = { EmconState.Alpha, EmconState.Bravo, EmconState.Charlie, EmconState.Delta };
        string[] emLabels = { "ALPHA", "BRAVO", "CHARLIE", "DELTA" };
        for (int i = 0; i < 4; i++)
        {
            var st = emStates[i];
            var b = S.MakeButton(emLabels[i], st == EmconState.Delta ? S.HealthGood : st == EmconState.Charlie ? S.Unknown : S.RouteCyan);
            b.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            b.AddThemeFontSizeOverride("font_size", 10);
            b.Pressed += () =>
            {
                foreach (var s in SelectedShips)
                    if (s != null && IsInstanceValid(s) && !s.Sunk)
                        EmconController.For(s).SetState(st);
                Refresh();
            };
            _emconBtns[i] = b;
            emRow.AddChild(b);
        }
        root.AddChild(emRow);

        // ---- Fleet-wide Fight-Hurt DC & Load-Shed Policies
        var dcRow = new HBoxContainer();
        dcRow.AddThemeConstantOverride("separation", 4);
        _fleetDcOpt = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _fleetDcOpt.AddThemeFontSizeOverride("font_size", 10);
        _fleetDcOpt.AddItem("FLEET DC: STANDARD", (int)DcPolicy.Standard);
        _fleetDcOpt.AddItem("FLEET DC: FIGHT THROUGH", (int)DcPolicy.FightThrough);
        _fleetDcOpt.AddItem("FLEET DC: SAVE SHIP", (int)DcPolicy.SaveTheShip);
        _fleetDcOpt.ItemSelected += idx =>
        {
            if (_syncingFleetDc) return;
            var pol = (DcPolicy)(int)_fleetDcOpt.GetItemId((int)idx);
            foreach (var s in SelectedShips)
                if (s?.Damage?.State != null && !s.Sunk) s.Damage.State.DcPolicy = pol;
        };
        _fleetShedOpt = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _fleetShedOpt.AddThemeFontSizeOverride("font_size", 10);
        _fleetShedOpt.AddItem("SHED: COMBAT", (int)LoadShedPolicy.CombatFirst);
        _fleetShedOpt.AddItem("SHED: MOBILITY", (int)LoadShedPolicy.MobilityFirst);
        _fleetShedOpt.AddItem("SHED: BALANCED", (int)LoadShedPolicy.Balanced);
        _fleetShedOpt.ItemSelected += idx =>
        {
            if (_syncingFleetDc) return;
            var pol = (LoadShedPolicy)(int)_fleetShedOpt.GetItemId((int)idx);
            foreach (var s in SelectedShips)
                if (s?.Damage?.State != null && !s.Sunk) s.Damage.State.LoadShedPolicy = pol;
        };
        dcRow.AddChild(_fleetDcOpt);
        dcRow.AddChild(_fleetShedOpt);
        root.AddChild(dcRow);

        root.AddChild(S.MakeDivider());

        // ---- Screen Commander & Break Formation
        var actRow = new HBoxContainer();
        actRow.AddThemeConstantOverride("separation", 6);
        var btnScreenCmd = S.MakeButton("SCREEN COMMANDER", S.RouteCyan, primary: true);
        btnScreenCmd.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        btnScreenCmd.Pressed += () => ScreenCommanderRequested?.Invoke();
        var btnBreak = S.MakeButton("BREAK", S.TextMuted);
        btnBreak.Pressed += BreakFormation;
        actRow.AddChild(btnScreenCmd);
        actRow.AddChild(btnBreak);
        root.AddChild(actRow);

        var hint = S.MakeLabel("RMB sea: Move Formation · Shift+RMB: Queue WP", 10, S.TextDim);
        hint.HorizontalAlignment = HorizontalAlignment.Center;
        root.AddChild(hint);

        RebuildFormationList();
        Visible = false;
    }

    public void SetShips(IReadOnlyList<Ship> ships)
    {
        SelectedShips.Clear();
        if (ships != null)
        {
            foreach (var s in ships)
                if (s != null && IsInstanceValid(s) && !s.Sunk && !SelectedShips.Contains(s))
                    SelectedShips.Add(s);
        }
        ActiveFormation = FindSharedFormation();
        Visible = SelectedShips.Count >= 2;
        if (Visible)
        {
            RebuildFormationList();
            Refresh();
        }
    }

    /// <summary>Returns the shared formation if all selected ships are in one, or creates one from their current layout.</summary>
    public FormationGroup EnsureFormation()
    {
        PruneInvalid();
        if (SelectedShips.Count == 0) return null;
        var shared = FindSharedFormation();
        if (shared != null) { ActiveFormation = shared; return shared; }
        ActiveFormation = FormationGroup.CreateFromShips(SelectedShips, "Task Group");
        return ActiveFormation;
    }

    private FormationGroup FindSharedFormation()
    {
        if (SelectedShips.Count == 0) return null;
        var first = SelectedShips[0].Formation;
        if (first == null) return null;
        foreach (var s in SelectedShips)
            if (s.Formation != first) return null;
        return first;
    }

    private void ApplySelectedFormation()
    {
        if (_formOpt.ItemCount == 0) return;
        string name = _formOpt.GetItemText(_formOpt.Selected);
        var grp = EnsureFormation();
        if (grp == null) return;
        var tpl = FormationLibrary.GetTemplate(name, SelectedShips.Count);
        grp.ApplyTemplate(tpl);
        UiSfx.PlayMoveConfirm(this);
        Refresh();
    }

    private void ApplyGroupSpeed(float knots)
    {
        if (ActiveFormation != null)
        {
            ActiveFormation.SetSpeedKnots(knots);
        }
        else
        {
            var grp = EnsureFormation();
            grp?.SetSpeedKnots(knots);
        }
    }

    private void BreakFormation()
    {
        if (ActiveFormation != null)
        {
            ActiveFormation.Disband();
            ActiveFormation = null;
        }
        else
        {
            foreach (var s in SelectedShips) s.LeaveFormation();
        }
        Refresh();
    }

    public float GroupMaxSpeedKnots()
    {
        float minMax = 32f;
        bool any = false;
        foreach (var s in SelectedShips)
        {
            if (s == null || !IsInstanceValid(s) || s.Sunk) continue;
            minMax = any ? Mathf.Min(minMax, s.MaxSpeedKnots) : s.MaxSpeedKnots;
            any = true;
        }
        return Mathf.Max(minMax, 5f);
    }

    public void RebuildFormationList()
    {
        var names = FormationLibrary.AllNames();
        if (names.Count == _knownTemplateCount && _formOpt.ItemCount == names.Count) return;
        string prev = _formOpt.ItemCount > 0 && _formOpt.Selected >= 0 ? _formOpt.GetItemText(_formOpt.Selected) : "";
        _formOpt.Clear();
        int sel = 0;
        for (int i = 0; i < names.Count; i++)
        {
            _formOpt.AddItem(names[i]);
            if (names[i] == prev) sel = i;
        }
        if (_formOpt.ItemCount > 0) _formOpt.Selected = sel;
        _knownTemplateCount = names.Count;
    }

    public override void _Process(double delta)
    {
        if (!Visible) return;
        PruneInvalid();
        if (SelectedShips.Count < 2)
        {
            Visible = false;
            Closed?.Invoke();
            return;
        }
        RebuildFormationList();
        Refresh();
    }

    private void PruneInvalid()
    {
        SelectedShips.RemoveAll(s => s == null || !IsInstanceValid(s) || !s.IsInsideTree() || s.Sunk);
        ActiveFormation = FindSharedFormation();
    }

    private void Refresh()
    {
        _titleLbl.Text = $"MASS ORDERS ({SelectedShips.Count} SHIPS)";
        _shipsLbl.Text = string.Join(" · ", SelectedShips.Select(s => s.Name));
        _formStatusLbl.Text = ActiveFormation != null ? ActiveFormation.Name.ToUpper() : "INDEPENDENT";
        _formStatusLbl.AddThemeColorOverride("font_color", ActiveFormation != null ? S.HealthGood : S.TextMuted);

        if (SelectedShips.Count > 0)
        {
            var firstState = EmconController.For(SelectedShips[0]).State;
            EmconState[] emStates = { EmconState.Alpha, EmconState.Bravo, EmconState.Charlie, EmconState.Delta };
            for (int i = 0; i < 4; i++)
            {
                bool active = emStates[i] == firstState;
                Color c = emStates[i] == EmconState.Delta ? S.HealthGood : emStates[i] == EmconState.Charlie ? S.Unknown : S.RouteCyan;
                _emconBtns[i].AddThemeStyleboxOverride("normal", S.ButtonBox(c, active));
            }
        }

        float maxKn = GroupMaxSpeedKnots();
        _syncing = true;
        if (!_draggingCourse)
        {
            float ordC = ActiveFormation != null ? ActiveFormation.OrderedCourseDeg : SelectedShips[0].CurrentHeadingDeg;
            float curC = ActiveFormation != null ? ActiveFormation.CourseDeg : ordC;
            _courseSlider.Value = Mathf.PosMod(ordC, 360f);
            float diff = Mathf.Abs(Mathf.PosMod(ordC - curC + 180f, 360f) - 180f);
            _courseVal.Text = diff > 1.5f ? $"{curC:000}°→{ordC:000}°" : $"{ordC:000}°";
        }
        if (!_draggingSpeed)
        {
            _speedSlider.MaxValue = maxKn;
            float sp = ActiveFormation != null ? ActiveFormation.SpeedKnots : SelectedShips.Average(s => s.OrderedSpeedKnots);
            _speedSlider.Value = Mathf.Clamp(sp, 0f, maxKn);
            _speedVal.Text = $"{_speedSlider.Value:0.0} kn";
        }
        _syncing = false;
    }
}
