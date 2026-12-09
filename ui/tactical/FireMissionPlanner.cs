using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using NavalWargame.Sensors.Radar;
using NavalWargame.Ships;
using NavalWargame.Ships.Hulls;
using NavalWargame.Ships.Vision;
using NavalWargame.Weapons;
using NavalWargame.Weapons.Ballistic;
using NavalWargame.Weapons.Strike;
using S = NavalWargame.Ui.Tactical.TacticalStyle;

namespace NavalWargame.Ui.Tactical;

/// <summary>
/// Tactical Fire Mission Planner opened from the Own-Ship Console or Contact Card.
/// Automatically adapts to the selected ship's fitted missile (<see cref="NsmLauncher.WeaponSettings"/>):
///   - NSM: RBL track cueing, Midcourse Datalink vs. Fire &amp; Forget, seeker-on distance, up to 8 waypoints.
///   - Harpoon: RBL vs. BOL (Bearing-Only Launch), Search Box / BOL Enable &amp; Destruct Range, Sea-Skim vs. Pop-Up
///     terminal dive, Home-On-Jam toggle, Fire &amp; Forget, up to 8 waypoints.
/// </summary>
public partial class FireMissionPlanner : PanelContainer
{
    public const float PlannerWidth = 490f;
    public const int MaxWaypoints = 8;

    public Func<Ship, NsmLauncher> FindNsmLauncher;
    public event Action Closed;
    public event Action<Ship, RadarTrack, int> MissionLaunched;
    public event Action<TotStrikePackage> OrderStaged;

    public Ship Shooter { get; private set; }
    public Aircraft.Aircraft ShooterAircraft { get; private set; }
    public Aircraft.Helicopter ShooterHelo { get; private set; }
    public Vehicles.NmesisVehicle ShooterNmesis { get; private set; }
    public Node3D ActiveShooter => Shooter != null && IsInstanceValid(Shooter) ? Shooter
        : (ShooterAircraft != null && IsInstanceValid(ShooterAircraft) ? ShooterAircraft
        : (ShooterHelo != null && IsInstanceValid(ShooterHelo) ? ShooterHelo
        : (ShooterNmesis != null && IsInstanceValid(ShooterNmesis) ? ShooterNmesis : null)));
    public RadarTrack TargetTrack { get; private set; }
    public bool WaypointMode { get; private set; }
    public readonly List<Vector3> Waypoints = new();
    public IReadOnlyList<RouteIssue> RouteIssues => _routeIssues;
    private List<RouteIssue> _routeIssues = new();

    private Label _shooterLbl, _weaponLbl, _feasibilityLbl, _routeLbl, _profileHeader;
    private Label _seekerDistLbl, _bolBearingLbl, _bolEnableLbl, _bolDestructLbl;
    private OptionButton _targetOpt, _weaponOpt, _launchModeOpt, _tlamModeOpt, _guidanceOpt, _terminalOpt;
    private Control _weaponRow;
    private bool UsingBallisticWeapon => _weaponRow != null && _weaponRow.Visible && _weaponOpt != null && _weaponOpt.Selected == 1 && ActiveBallisticLauncher != null;
    private BallisticVlsLauncher ActiveBallisticLauncher =>
        Shooter != null && IsInstanceValid(Shooter) && ShooterNmesis == null && ShooterHelo == null && ShooterAircraft == null
            ? BallisticVlsLauncher.FindOn(Shooter)
            : null;
    private CheckBox _hojCheck;
    private SpinBox _salvoSpin;
    private HSlider _seekerSlider, _bolBearingSlider, _bolEnableSlider, _bolDestructSlider;
    private Control _rblTargetRow, _rblSeekerRow, _bolRowBox, _launchModeRow, _tlamModeRow, _guidanceRow, _terminalRow, _hojRow;
    private Button _btnPlaceWp, _btnAutoWp, _btnUndoWp, _btnClearWp, _btnLaunch;
    private OptionButton _stageMissionOpt, _stageOffsetOpt;
    private Button _btnStageOrder;
    private readonly List<RadarTrack> _listedTracks = new();

    private NsmSettings ActiveSettings =>
        ShooterNmesis != null && IsInstanceValid(ShooterNmesis)
            ? ShooterNmesis.WeaponSettings ?? NsmSettings.Default
            : ShooterHelo != null && IsInstanceValid(ShooterHelo)
                ? ShooterHelo.HellfireWeaponSettings ?? NsmSettings.Default
                : ShooterAircraft != null && IsInstanceValid(ShooterAircraft)
                    ? ShooterAircraft.Launcher?.WeaponSettings ?? NsmSettings.Harpoon
                    : (Shooter != null && IsInstanceValid(Shooter) ? FindNsmLauncher?.Invoke(Shooter)?.WeaponSettings ?? NsmSettings.Default : NsmSettings.Default);

    public override void _Ready()
    {
        CustomMinimumSize = new Vector2(PlannerWidth, 0);
        SetAnchorsPreset(LayoutPreset.CenterBottom);
        GrowHorizontal = GrowDirection.Both;
        GrowVertical = GrowDirection.Begin;
        OffsetTop = -440f;
        OffsetBottom = -16f;
        OffsetLeft = -PlannerWidth * 0.5f;
        OffsetRight = PlannerWidth * 0.5f;
        MouseFilter = MouseFilterEnum.Stop;
        AddThemeStyleboxOverride("panel", S.PanelBox(S.PanelBorder, S.PanelBg, 3, 10));

        var root = new VBoxContainer();
        root.AddThemeConstantOverride("separation", 5);
        AddChild(root);

        // ---- Header
        var hdr = new HBoxContainer();
        var title = S.MakeLabel("FIRE MISSION PLANNER", 14, S.Hostile);
        title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _shooterLbl = S.MakeLabel("—", 11, S.Friendly);
        var close = S.MakeButton("×", S.TextMuted);
        close.CustomMinimumSize = new Vector2(26, 22);
        close.Pressed += Close;
        hdr.AddChild(title);
        hdr.AddChild(_shooterLbl);
        hdr.AddChild(close);
        S.MakeDraggable(this, hdr);
        root.AddChild(hdr);

        root.AddChild(S.MakeDivider());

        // ---- Weapon selector (visible when ship also carries a ballistic/quasi-ballistic weapon like SM-6 ASuW or YJ-20)
        var weapRow = new HBoxContainer();
        weapRow.AddThemeConstantOverride("separation", 6);
        weapRow.AddChild(S.MakeLabel("WEAPON", 11, S.TextMuted));
        _weaponOpt = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill, FocusMode = FocusModeEnum.None };
        _weaponOpt.AddThemeFontSizeOverride("font_size", 12);
        _weaponOpt.ItemSelected += _ => Refresh();
        weapRow.AddChild(_weaponOpt);
        _weaponRow = weapRow;
        _weaponRow.Visible = false;
        root.AddChild(weapRow);

        // ---- Launch mode (RBL vs BOL) — visible when weapon supports BOL (Harpoon)
        var lmRow = new HBoxContainer();
        lmRow.AddThemeConstantOverride("separation", 8);
        lmRow.AddChild(S.MakeLabel("LAUNCH MODE", 11, S.TextMuted));
        _launchModeOpt = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill, FocusMode = FocusModeEnum.None };
        _launchModeOpt.AddThemeFontSizeOverride("font_size", 12);
        _launchModeOpt.AddItem("RBL · Range & Bearing (Track)", (int)MissileLaunchMode.Rbl);
        _launchModeOpt.AddItem("BOL · Bearing-Only Launch (Corridor)", (int)MissileLaunchMode.Bol);
        _launchModeOpt.ItemSelected += _ =>
        {
            UiSfx.PlayClick(this);
            if (SelectedLaunchMode == MissileLaunchMode.Bol && TargetTrack != null && ActiveShooter != null)
            {
                Vector3 d = (TrackFiles.EstimateNow(TargetTrack) - ActiveShooter.GlobalPosition) with { Y = 0f };
                if (d.LengthSquared() > 1f)
                    _bolBearingSlider.Value = Mathf.Wrap(Mathf.RadToDeg(Mathf.Atan2(d.X, -d.Z)), 0f, 360f);
            }
            Refresh();
        };
        lmRow.AddChild(_launchModeOpt);
        _launchModeRow = lmRow;
        root.AddChild(lmRow);

        // ---- RBL Target selector
        var tgRow = new HBoxContainer();
        tgRow.AddThemeConstantOverride("separation", 8);
        tgRow.AddChild(S.MakeLabel("TARGET TRACK", 11, S.TextMuted));
        _targetOpt = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill, FocusMode = FocusModeEnum.None };
        _targetOpt.AddThemeFontSizeOverride("font_size", 12);
        _targetOpt.ItemSelected += idx =>
        {
            UiSfx.PlayClick(this);
            int i = (int)idx;
            TargetTrack = i >= 0 && i < _listedTracks.Count ? _listedTracks[i] : null;
            Refresh();
        };
        tgRow.AddChild(_targetOpt);
        _rblTargetRow = tgRow;
        root.AddChild(tgRow);

        // ---- BOL Controls (Bearing, Enable Distance, Destruct Range)
        var bolBox = new VBoxContainer();
        bolBox.AddThemeConstantOverride("separation", 4);
        var bRow = new HBoxContainer();
        bRow.AddThemeConstantOverride("separation", 8);
        bRow.AddChild(S.MakeLabel("BOL Bearing", 11, S.TextMuted));
        _bolBearingSlider = new HSlider { MinValue = 0f, MaxValue = 359f, Step = 1f, Value = 180f, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _bolBearingLbl = S.MakeLabel("180°", 11, S.TextPrimary);
        _bolBearingLbl.CustomMinimumSize = new Vector2(46, 0);
        _bolBearingLbl.HorizontalAlignment = HorizontalAlignment.Right;
        _bolBearingSlider.ValueChanged += v => { _bolBearingLbl.Text = $"{v:000}°"; Refresh(); };
        bRow.AddChild(_bolBearingSlider); bRow.AddChild(_bolBearingLbl);
        bolBox.AddChild(bRow);

        var eRow = new HBoxContainer();
        eRow.AddThemeConstantOverride("separation", 8);
        eRow.AddChild(S.MakeLabel("Seeker Enable", 11, S.TextMuted));
        _bolEnableSlider = new HSlider { MinValue = 1f, MaxValue = 60f, Step = 1f, Value = 12f, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _bolEnableLbl = S.MakeLabel("12 km", 11, S.TextPrimary);
        _bolEnableLbl.CustomMinimumSize = new Vector2(46, 0);
        _bolEnableLbl.HorizontalAlignment = HorizontalAlignment.Right;
        _bolEnableSlider.ValueChanged += v => { _bolEnableLbl.Text = $"{v:0} km"; Refresh(); };
        eRow.AddChild(_bolEnableSlider); eRow.AddChild(_bolEnableLbl);
        bolBox.AddChild(eRow);

        var dRow = new HBoxContainer();
        dRow.AddThemeConstantOverride("separation", 8);
        dRow.AddChild(S.MakeLabel("Destruct Range", 11, S.TextMuted));
        _bolDestructSlider = new HSlider { MinValue = 10f, MaxValue = 124f, Step = 2f, Value = 60f, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _bolDestructLbl = S.MakeLabel("60 km", 11, S.TextPrimary);
        _bolDestructLbl.CustomMinimumSize = new Vector2(46, 0);
        _bolDestructLbl.HorizontalAlignment = HorizontalAlignment.Right;
        _bolDestructSlider.ValueChanged += v => { _bolDestructLbl.Text = $"{v:0} km"; Refresh(); };
        dRow.AddChild(_bolDestructSlider); dRow.AddChild(_bolDestructLbl);
        bolBox.AddChild(dRow);
        _bolRowBox = bolBox;
        root.AddChild(bolBox);

        // ---- Weapon & Salvo assignment
        var wpRow = new HBoxContainer();
        wpRow.AddThemeConstantOverride("separation", 8);
        wpRow.AddChild(S.MakeLabel("WEAPON", 11, S.TextMuted));
        _weaponLbl = S.MakeLabel("NSM (0 ready)", 12, S.TextPrimary);
        _weaponLbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        wpRow.AddChild(_weaponLbl);
        wpRow.AddChild(S.MakeLabel("SALVO", 11, S.TextMuted));
        _salvoSpin = new SpinBox { MinValue = 1, MaxValue = 8, Step = 1, Value = 1, CustomMinimumSize = new Vector2(68, 0) };
        _salvoSpin.ValueChanged += _ => Refresh();
        wpRow.AddChild(_salvoSpin);
        root.AddChild(wpRow);

        // ---- Tomahawk Variant / Mode (TLAM Land Attack vs MST Maritime Strike Tomahawk)
        var tlamRow = new HBoxContainer();
        tlamRow.AddThemeConstantOverride("separation", 8);
        tlamRow.AddChild(S.MakeLabel("MODE", 11, S.TextMuted));
        _tlamModeOpt = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _tlamModeOpt.AddItem("TLAM (Land Attack — Not Anti-Ship)");
        _tlamModeOpt.AddItem("MST (Maritime Strike Tomahawk)");
        _tlamModeOpt.ItemSelected += _ => Refresh();
        tlamRow.AddChild(_tlamModeOpt);
        _tlamModeRow = tlamRow;
        _tlamModeRow.Visible = false;
        root.AddChild(tlamRow);

        // ---- Feasibility warning banner
        var feasBox = new PanelContainer();
        feasBox.AddThemeStyleboxOverride("panel", S.PanelBox(S.Divider, S.PanelBgDeep, 3, 6));
        _feasibilityLbl = S.MakeLabel("SELECT A TARGET TRACK", 11, S.Unknown);
        _feasibilityLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        feasBox.AddChild(_feasibilityLbl);
        root.AddChild(feasBox);

        root.AddChild(S.MakeDivider());

        // ---- Flight profile
        _profileHeader = S.MakeLabel("FLIGHT PROFILE & WAYPOINTS", 10, S.Friendly);
        root.AddChild(_profileHeader);

        var gRow = new HBoxContainer();
        gRow.AddThemeConstantOverride("separation", 8);
        gRow.AddChild(S.MakeLabel("Guidance", 11, S.TextMuted));
        _guidanceOpt = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill, FocusMode = FocusModeEnum.None };
        _guidanceOpt.AddThemeFontSizeOverride("font_size", 12);
        _guidanceOpt.AddItem("Midcourse Datalink (Track Updates)", (int)MissileGuidanceMode.MidcourseUpdate);
        _guidanceOpt.AddItem("Fire & Forget (Launch Estimate Only)", (int)MissileGuidanceMode.FireAndForget);
        _guidanceOpt.ItemSelected += _ => UiSfx.PlayClick(this);
        gRow.AddChild(_guidanceOpt);
        _guidanceRow = gRow;
        root.AddChild(gRow);

        var tRow = new HBoxContainer();
        tRow.AddThemeConstantOverride("separation", 8);
        tRow.AddChild(S.MakeLabel("Terminal", 11, S.TextMuted));
        _terminalOpt = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill, FocusMode = FocusModeEnum.None };
        _terminalOpt.AddThemeFontSizeOverride("font_size", 12);
        _terminalOpt.AddItem("Sea-Skim (Low Hull Impact)", (int)MissileTerminalProfile.SeaSkim);
        _terminalOpt.AddItem("Pop-Up (Climb & Steep Deck Dive)", (int)MissileTerminalProfile.PopUp);
        _terminalOpt.ItemSelected += _ => UiSfx.PlayClick(this);
        tRow.AddChild(_terminalOpt);
        _terminalRow = tRow;
        root.AddChild(tRow);

        var hRow = new HBoxContainer();
        hRow.AddThemeConstantOverride("separation", 8);
        _hojCheck = new CheckBox { Text = "Home-On-Jam (HOJ) against Radar Seeker Jammers", ButtonPressed = true, FocusMode = FocusModeEnum.None };
        _hojCheck.AddThemeFontSizeOverride("font_size", 11);
        _hojCheck.AddThemeColorOverride("font_color", S.TextPrimary);
        _hojCheck.Toggled += _ => UiSfx.PlayClick(this);
        hRow.AddChild(_hojCheck);
        _hojRow = hRow;
        root.AddChild(hRow);

        var skRow = new HBoxContainer();
        skRow.AddThemeConstantOverride("separation", 8);
        skRow.AddChild(S.MakeLabel("Search Box", 11, S.TextMuted));
        _seekerSlider = new HSlider { MinValue = 3f, MaxValue = 28f, Step = 1f, Value = 15f, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _seekerDistLbl = S.MakeLabel("15 km", 11, S.TextPrimary);
        _seekerDistLbl.CustomMinimumSize = new Vector2(46, 0);
        _seekerDistLbl.HorizontalAlignment = HorizontalAlignment.Right;
        _seekerSlider.ValueChanged += v => _seekerDistLbl.Text = $"{v:0} km";
        skRow.AddChild(_seekerSlider);
        skRow.AddChild(_seekerDistLbl);
        _rblSeekerRow = skRow;
        root.AddChild(skRow);

        // ---- Waypoint tools (max 8)
        var wpTools = new HBoxContainer();
        wpTools.AddThemeConstantOverride("separation", 5);
        _btnPlaceWp = S.MakeButton($"PLACE WP (0/{MaxWaypoints})", S.RouteCyan);
        _btnPlaceWp.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _btnPlaceWp.Pressed += () => { if (Waypoints.Count < MaxWaypoints || WaypointMode) { WaypointMode = !WaypointMode; Refresh(); } };
        _btnAutoWp = S.MakeButton("AUTO DOG-LEG", S.Friendly);
        _btnAutoWp.Pressed += AddAutoDogLeg;
        _btnUndoWp = S.MakeButton("UNDO", S.TextMuted);
        _btnUndoWp.Pressed += () => { if (Waypoints.Count > 0) { Waypoints.RemoveAt(Waypoints.Count - 1); Refresh(); } };
        _btnClearWp = S.MakeButton("CLEAR", S.TextMuted);
        _btnClearWp.Pressed += () => { Waypoints.Clear(); Refresh(); };
        wpTools.AddChild(_btnPlaceWp);
        wpTools.AddChild(_btnAutoWp);
        wpTools.AddChild(_btnUndoWp);
        wpTools.AddChild(_btnClearWp);
        root.AddChild(wpTools);

        _routeLbl = S.MakeLabel("Direct flight · —", 11, S.RouteCyan);
        root.AddChild(_routeLbl);

        root.AddChild(S.MakeDivider());

        // ---- Deferred / Multi-Platform Fire Mission Staging (Fire Mission ##)
        var stageRow = new HBoxContainer();
        stageRow.AddThemeConstantOverride("separation", 6);
        _stageMissionOpt = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _stageMissionOpt.AddThemeFontSizeOverride("font_size", 11);
        _stageOffsetOpt = new OptionButton { CustomMinimumSize = new Vector2(82, 26) };
        _stageOffsetOpt.AddThemeFontSizeOverride("font_size", 10);
        _stageOffsetOpt.AddItem("TOT +0s", 0);
        _stageOffsetOpt.AddItem("PRE -15s", -15);
        _stageOffsetOpt.AddItem("PRE -30s", -30);
        _btnStageOrder = S.MakeButton("STAGE ORDER", S.Unknown);
        _btnStageOrder.Pressed += StageCurrentOrder;
        stageRow.AddChild(_stageMissionOpt);
        stageRow.AddChild(_stageOffsetOpt);
        stageRow.AddChild(_btnStageOrder);
        root.AddChild(stageRow);

        // ---- Execute / Cancel
        var bot = new HBoxContainer();
        bot.AddThemeConstantOverride("separation", 8);
        var cancel = S.MakeButton("CANCEL", S.TextMuted);
        cancel.Pressed += Close;
        _btnLaunch = S.MakeButton("LAUNCH FIRE MISSION", S.Hostile, primary: true);
        _btnLaunch.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _btnLaunch.Pressed += Execute;
        bot.AddChild(cancel);
        bot.AddChild(_btnLaunch);
        root.AddChild(bot);

        Visible = false;
    }

    public void Open(Ship shooter, RadarTrack preferredTrack)
    {
        Shooter = shooter;
        ShooterAircraft = null;
        ShooterHelo = null;
        OpenCommon(shooter, preferredTrack);
    }

    public void OpenAircraft(Aircraft.Aircraft aircraft, RadarTrack preferredTrack)
    {
        Shooter = null;
        ShooterAircraft = aircraft;
        ShooterHelo = null;
        OpenCommon(aircraft, preferredTrack);
    }

    public void OpenHelicopter(Aircraft.Helicopter helo, RadarTrack preferredTrack)
    {
        Shooter = null;
        ShooterAircraft = null;
        ShooterHelo = helo;
        ShooterNmesis = null;
        OpenCommon(helo, preferredTrack);
    }

    public void OpenNmesis(Vehicles.NmesisVehicle unit, RadarTrack preferredTrack)
    {
        Shooter = null;
        ShooterAircraft = null;
        ShooterHelo = null;
        ShooterNmesis = unit;
        OpenCommon(unit, preferredTrack);
    }

    private void OpenCommon(Node3D shooterNode, RadarTrack preferredTrack)
    {
        TargetTrack = preferredTrack;
        WaypointMode = false;
        Waypoints.Clear();
        RebuildTrackList();
        var ws = ActiveSettings;
        _launchModeOpt.Selected = 0; // default RBL
        _tlamModeOpt.Selected = 0;   // default TLAM (player must select MST for maritime strike!)
        _guidanceOpt.Selected = ws.GuidanceMode == MissileGuidanceMode.FireAndForget ? 1 : 0;
        _terminalOpt.Selected = ws.DefaultTerminalProfile == MissileTerminalProfile.PopUp ? 1 : 0;
        _hojCheck.ButtonPressed = ws.DefaultHomeOnJam;
        float defaultSeekerM = ws.SeekerOnDistance;
        if (TargetTrack != null && shooterNode != null && IsInstanceValid(shooterNode))
        {
            Vector3 d = (TrackFiles.EstimateNow(TargetTrack) - shooterNode.GlobalPosition) with { Y = 0f };
            float dist = d.Length();
            if (dist > 1f)
            {
                _bolBearingSlider.Value = Mathf.Wrap(Mathf.RadToDeg(Mathf.Atan2(d.X, -d.Z)), 0f, 360f);
                // On short-range shots (< default search box), size the initial RBL seeker-on distance to ~45% of
                // target range so the seeker doesn't turn on immediately at launch and lock intervening shipping.
                if (dist < defaultSeekerM) defaultSeekerM = Mathf.Min(defaultSeekerM, dist * 0.45f);
            }
        }
        _seekerSlider.Value = Mathf.Clamp(defaultSeekerM / 1000f, 3f, 28f);
        _bolEnableSlider.Value = Mathf.Clamp(ws.BolEnableDistance / 1000f, 1f, 60f);
        _bolDestructSlider.MaxValue = Mathf.Max(ws.MaxRange / 1000f, 20f);
        _bolDestructSlider.Value = Mathf.Clamp(ws.MaxRange * 0.5f / 1000f, 10f, ws.MaxRange / 1000f);
        // Populate weapon selector when ship carries both cruise missiles and a ballistic/quasi-ballistic weapon (e.g., DDG-51 SM-6 ASuW, Renhai YJ-20)
        var bal = ActiveBallisticLauncher;
        if (_weaponRow != null && _weaponOpt != null)
        {
            _weaponOpt.Clear();
            if (bal != null)
            {
                _weaponOpt.AddItem($"{ws.DisplayName} (Cruise)", 0);
                _weaponOpt.AddItem($"{bal.Settings.DisplayName} (Min {bal.Settings.MinRangeM / 1000f:0} km)", 1);
                _weaponOpt.Selected = 0;
                _weaponRow.Visible = true;
            }
            else
            {
                _weaponRow.Visible = false;
            }
        }

        Visible = true;
        RefreshStageMissionDropdown();
        Refresh();
    }

    public void Close()
    {
        WaypointMode = false;
        Visible = false;
        Closed?.Invoke();
    }

    public void ExitWaypointMode()
    {
        if (!WaypointMode) return;
        WaypointMode = false;
        Refresh();
    }

    public bool AddWaypoint(Vector3 seaPoint)
    {
        if (Waypoints.Count >= MaxWaypoints)
        {
            WaypointMode = false;
            Refresh();
            return false;
        }
        Waypoints.Add(seaPoint with { Y = 0f });
        if (Waypoints.Count >= MaxWaypoints) WaypointMode = false;
        Refresh();
        return true;
    }

    public void MoveWaypoint(int index, Vector3 seaPoint)
    {
        if (index < 0 || index >= Waypoints.Count) return;
        Waypoints[index] = seaPoint with { Y = 0f };
        Refresh();
    }

    public void RemoveWaypoint(int index)
    {
        if (index < 0 || index >= Waypoints.Count) return;
        Waypoints.RemoveAt(index);
        Refresh();
    }

    public void AddAutoDogLeg()
    {
        if (ActiveShooter == null || TargetTrack == null) return;
        Vector3 from = ActiveShooter.GlobalPosition with { Y = 0f };
        Vector3 to = TrackFiles.EstimateNow(TargetTrack) with { Y = 0f };
        Vector3 d = to - from;
        if (d.Length() < 1500f) return;
        Vector3 side = d.Cross(Vector3.Up).Normalized();
        float offset = Mathf.Clamp(d.Length() * 0.22f, 800f, 4500f);
        Waypoints.Clear();
        Waypoints.Add(from + d * 0.35f + side * offset);
        Refresh();
    }

    public MissileLaunchMode SelectedLaunchMode =>
        ActiveSettings.AllowBol ? (MissileLaunchMode)_launchModeOpt.GetItemId(_launchModeOpt.Selected) : MissileLaunchMode.Rbl;

    public MissileGuidanceMode SelectedGuidanceMode =>
        ActiveSettings.GuidanceMode == MissileGuidanceMode.FireAndForget && ActiveSettings.DatalinkRange <= 0f
            ? MissileGuidanceMode.FireAndForget
            : (MissileGuidanceMode)_guidanceOpt.GetItemId(_guidanceOpt.Selected);

    public MissileTerminalProfile SelectedTerminalProfile =>
        ActiveSettings.AllowPopUp ? (MissileTerminalProfile)_terminalOpt.GetItemId(_terminalOpt.Selected) : MissileTerminalProfile.SeaSkim;

    public bool SelectedHomeOnJam => ActiveSettings.AllowHomeOnJam && _hojCheck.ButtonPressed;
    public float SelectedSeekerOnDistance => (float)_seekerSlider.Value * 1000f;
    public Vector3 SelectedBolDirection
    {
        get
        {
            float rad = Mathf.DegToRad((float)_bolBearingSlider.Value);
            return new Vector3(Mathf.Sin(rad), 0f, -Mathf.Cos(rad));
        }
    }
    public float SelectedBolEnableDistance => (float)_bolEnableSlider.Value * 1000f;
    public float SelectedBolDestructRange => (float)_bolDestructSlider.Value * 1000f;
    public int SelectedSalvoCount => (int)_salvoSpin.Value;

    /// <summary>Evaluates whether the current mission plan can be launched and returns a status reason.</summary>
    public LaunchCheck EvaluateFeasibility(out float totalRouteMeters)
    {
        totalRouteMeters = 0f;
        Node3D shooterNode = ActiveShooter;
        NsmSettings ws;
        int ready;
        if (ShooterNmesis != null && IsInstanceValid(ShooterNmesis))
        {
            if (!ShooterNmesis.HasCommandLink(out _, out float cmdDist))
                return LaunchCheck.Deny($"No JLTV Command Vehicle within 1 km ({(float.IsInfinity(cmdDist) ? "none" : $"{cmdDist:0} m")})");
            ws = ShooterNmesis.WeaponSettings ?? NsmSettings.Default;
            ready = ShooterNmesis.ReadyCount;
            if (ready <= 0) return LaunchCheck.Deny($"No ready {ws.ShortName} canisters on {ShooterNmesis.Name}");
        }
        else if (ShooterHelo != null && IsInstanceValid(ShooterHelo))
        {
            if (ShooterHelo.Crashed) return LaunchCheck.Deny($"{ShooterHelo.Name} is destroyed");
            if (ShooterHelo.State != Aircraft.HeloState.Airborne)
                return LaunchCheck.Deny($"{ShooterHelo.Name} must be airborne to fire Hellfire");
            ws = ShooterHelo.HellfireWeaponSettings ?? NsmSettings.Default;
            ready = ShooterHelo.HellfireReady;
            if (ready <= 0) return LaunchCheck.Deny($"No ready {ws.ShortName} rounds on pylons");
        }
        else if (ShooterAircraft != null && IsInstanceValid(ShooterAircraft))
        {
            var acLauncher = ShooterAircraft.Launcher;
            if (acLauncher == null) return LaunchCheck.Deny($"{ShooterAircraft.Name} has no missile pylons");
            ws = acLauncher.WeaponSettings ?? NsmSettings.Harpoon;
            ready = acLauncher.ReadyCount;
            if (ready <= 0) return LaunchCheck.Deny($"No ready {ws.ShortName} rounds on pylons");
        }
        else
        {
            if (Shooter == null || !IsInstanceValid(Shooter) || Shooter.Sunk)
                return LaunchCheck.Deny("No operational own unit selected");
            if (Shooter is Submarine sub && sub.CurrentDepthMeters > sub.SubSettings.MaxVlsLaunchDepthMeters)
                return LaunchCheck.Deny($"{sub.Name} too deep for VLS ({sub.CurrentDepthMeters:0} m > {sub.SubSettings.MaxVlsLaunchDepthMeters:0} m)");
            if (!UsingBallisticWeapon)
            {
                var launcher = FindNsmLauncher?.Invoke(Shooter);
                if (launcher == null)
                    return LaunchCheck.Deny($"{Shooter.Name} has no anti-ship missile launcher fitted");
                ws = launcher.WeaponSettings ?? NsmSettings.Default;
                ready = launcher.Cells.Count(c => !c.Fired && DamageSystem.IsUp(Shooter, c.Launcher));
                if (ready <= 0)
                    return LaunchCheck.Deny($"No ready {ws.ShortName} cells (empty or launcher damaged)");
            }
            else
            {
                ws = NsmSettings.Default;
            }
        }

        if (ws.DisplayName.Contains("Tomahawk", StringComparison.OrdinalIgnoreCase) && _tlamModeOpt.Selected == 0)
            return LaunchCheck.Deny("Select MST (Maritime Strike) mode for ships — TLAM is land-attack only");

        if (UsingBallisticWeapon)
        {
            var bal = ActiveBallisticLauncher;
            if (bal == null || bal.ReadyCount <= 0)
                return LaunchCheck.Deny($"{bal?.Settings?.ShortName ?? "Ballistic"} Winchester (0 cells remaining)");
            if (TargetTrack == null)
                return LaunchCheck.Deny("No target track selected");
            if (!TrackFiles.CanUnitSeeTrack(shooterNode, TargetTrack, out string bLinkSrc))
                return LaunchCheck.Deny($"Track not held by {shooterNode.Name} ({bLinkSrc})");
            if (Shooter != null && !Weapons.Doctrine.RoeEvaluator.CanEngage(Shooter, TargetTrack, out string bRoe))
                return LaunchCheck.Deny(bRoe);
            Vector3 est = TrackFiles.EstimateNow(TargetTrack);
            if (!bal.IsInRange(est, out float rangeM, out string rangeReason))
                return LaunchCheck.Deny(rangeReason);
            totalRouteMeters = rangeM;
            return LaunchCheck.Ok();
        }

        if (SelectedLaunchMode == MissileLaunchMode.Bol)
        {
            if (!ws.AllowBol) return LaunchCheck.Deny($"{ws.ShortName} does not support BOL");
            float wpLen = ComputeWaypointChainLength(shooterNode.GlobalPosition, Waypoints);
            totalRouteMeters = SelectedBolDestructRange;
            if (SelectedBolDestructRange <= SelectedBolEnableDistance + 1000f)
                return LaunchCheck.Deny("BOL Destruct Range must exceed Seeker Enable distance");
            if (wpLen >= SelectedBolDestructRange)
                return LaunchCheck.Deny($"Waypoints ({wpLen / 1000f:0.0} km) exceed BOL Destruct Range");
            if (SelectedBolDestructRange > ws.MaxRange)
                return LaunchCheck.Deny($"BOL Destruct Range exceeds {ws.ShortName} max range ({ws.MaxRange / 1000f:0} km)");
            return LaunchCheck.Ok();
        }

        if (TargetTrack == null)
            return LaunchCheck.Deny("No target track selected");

        if (!TrackFiles.CanUnitSeeTrack(shooterNode, TargetTrack, out string linkSrc))
            return LaunchCheck.Deny($"Track not held by {shooterNode.Name} ({linkSrc})");

        if (Shooter != null && !Weapons.Doctrine.RoeEvaluator.CanEngage(Shooter, TargetTrack, out string roeReason))
            return LaunchCheck.Deny(roeReason);

        var gate = NsmGuidance.CanFireOn(ws, TargetTrack, shooterNode.GlobalPosition);
        totalRouteMeters = ComputeRouteDistance(shooterNode.GlobalPosition, TargetTrack, Waypoints);
        if (!gate.Allowed)
            return gate;
        if (totalRouteMeters > ws.MaxRange)
            return LaunchCheck.Deny($"Route length {totalRouteMeters / 1000f:0.0} km exceeds {ws.ShortName} max range ({ws.MaxRange / 1000f:0} km)");
        return LaunchCheck.Ok();
    }

    public static float ComputeWaypointChainLength(Vector3 start, IReadOnlyList<Vector3> waypoints)
    {
        Vector3 prev = start with { Y = 0f };
        float sum = 0f;
        if (waypoints != null)
            foreach (var wp in waypoints)
            {
                Vector3 w = wp with { Y = 0f };
                sum += prev.DistanceTo(w);
                prev = w;
            }
        return sum;
    }

    public static float ComputeRouteDistance(Vector3 start, RadarTrack track, IReadOnlyList<Vector3> waypoints)
    {
        if (track == null) return 0f;
        Vector3 prev = start with { Y = 0f };
        float sum = 0f;
        if (waypoints != null)
        {
            foreach (var wp in waypoints)
            {
                Vector3 w = wp with { Y = 0f };
                sum += prev.DistanceTo(w);
                prev = w;
            }
        }
        Vector3 ip = NsmGuidance.PredictIntercept(prev, TrackFiles.EstimateNow(track), track.Velocity, RouteAnalyzer.CruiseSpeed) with { Y = 0f };
        sum += prev.DistanceTo(ip);
        return sum;
    }

    public override void _Process(double delta)
    {
        if (!Visible) return;
        RebuildTrackList();
        Refresh();
    }

    private void RebuildTrackList()
    {
        int side = VisionRules.Load().PlayerSide;
        var current = TrackFiles.Of(side);
        bool same = current.Count == _listedTracks.Count;
        if (same)
            for (int i = 0; i < current.Count; i++)
                if (current[i] != _listedTracks[i]) { same = false; break; }
        if (same)
        {
            if (TargetTrack == null && _listedTracks.Count > 0)
            {
                int idx = _targetOpt.Selected >= 0 && _targetOpt.Selected < _listedTracks.Count ? _targetOpt.Selected : 0;
                TargetTrack = _listedTracks[idx];
                _targetOpt.Selected = idx;
            }
            else if (TargetTrack != null)
            {
                int idx = _listedTracks.IndexOf(TargetTrack);
                if (idx >= 0 && _targetOpt.Selected != idx)
                    _targetOpt.Selected = idx;
                else if (idx < 0)
                {
                    TargetTrack = _listedTracks.Count > 0 ? _listedTracks[0] : null;
                    if (_listedTracks.Count > 0) _targetOpt.Selected = 0;
                }
            }
            return;
        }

        _listedTracks.Clear();
        _targetOpt.Clear();
        int selIdx = -1;
        for (int i = 0; i < current.Count; i++)
        {
            var t = current[i];
            _listedTracks.Add(t);
            string cls = t.Category == TrackCategory.Unknown ? "Unclass" : $"{t.Category}/{t.Size}";
            _targetOpt.AddItem($"{t.Name}  [{t.State}]  {cls}  (TQ{t.TrackQuality:00} · {t.Quality * 100f:0}%)");
            if (t == TargetTrack) selIdx = i;
        }
        if (selIdx < 0 && _listedTracks.Count > 0)
        {
            selIdx = 0;
            TargetTrack = _listedTracks[0];
        }
        else if (_listedTracks.Count == 0)
        {
            TargetTrack = null;
        }
        if (selIdx >= 0) _targetOpt.Selected = selIdx;
    }

    private void Refresh()
    {
        Node3D shooterNode = ActiveShooter;
        bool isNmesis = ShooterNmesis != null && IsInstanceValid(ShooterNmesis);
        bool isHelo = ShooterHelo != null && IsInstanceValid(ShooterHelo);
        bool isAircraft = ShooterAircraft != null && IsInstanceValid(ShooterAircraft);
        var launcher = !isNmesis && !isHelo && !isAircraft && Shooter != null && IsInstanceValid(Shooter) ? FindNsmLauncher?.Invoke(Shooter) : null;
        var ws = ActiveSettings;
        bool bol = SelectedLaunchMode == MissileLaunchMode.Bol;

        _shooterLbl.Text = shooterNode != null ? shooterNode.Name : "NO OWN UNIT";
        _profileHeader.Text = $"{ws.ShortName.ToUpper()} FLIGHT PROFILE & WAYPOINTS (MAX {MaxWaypoints})";
        _launchModeRow.Visible = ws.AllowBol;
        _tlamModeRow.Visible = ws.DisplayName.Contains("Tomahawk", StringComparison.OrdinalIgnoreCase);
        _rblTargetRow.Visible = !bol;
        _rblSeekerRow.Visible = !bol;
        _bolRowBox.Visible = bol;
        _guidanceRow.Visible = !bol && ws.DatalinkRange > 0f;
        _terminalRow.Visible = ws.AllowPopUp;
        _hojRow.Visible = ws.AllowHomeOnJam;

        int ready = isNmesis
            ? ShooterNmesis.ReadyCount
            : isHelo
                ? ShooterHelo.HellfireReady
                : isAircraft
                    ? ShooterAircraft.Launcher?.ReadyCount ?? 0
                    : (launcher != null ? launcher.Cells.Count(c => !c.Fired && DamageSystem.IsUp(Shooter, c.Launcher)) : 0);
        int maxCells = isNmesis ? ShooterNmesis.MaxCells : isHelo ? ShooterHelo.HellfireMax : isAircraft ? ShooterAircraft.Launcher?.MaxCells ?? 4 : (launcher?.Cells.Count ?? 0);
        _weaponLbl.Text = isNmesis || isHelo || isAircraft || launcher != null ? $"{ws.ShortName} ({ready} / {maxCells} ready)" : "None fitted";
        _salvoSpin.MaxValue = Mathf.Max(ready, 1);
        if (_salvoSpin.Value > _salvoSpin.MaxValue) _salvoSpin.Value = _salvoSpin.MaxValue;

        var check = EvaluateFeasibility(out float routeM);
        _routeIssues = RouteAnalyzer.Analyze(shooterNode, ws, SelectedLaunchMode, TargetTrack, Waypoints, SelectedBolDirection, SelectedBolDestructRange, SelectedBolEnableDistance);
        RouteIssue? worstIssue = null;
        foreach (var iss in _routeIssues)
            if (worstIssue == null || iss.Severity > worstIssue.Value.Severity) worstIssue = iss;

        if (check.Allowed)
        {
            if (worstIssue is RouteIssue wi && wi.Severity == RouteIssueSeverity.Danger)
            {
                string fixHint = wi.ShortTag == "TOO CLOSE / ALT" ? "  (ADD DOG-LEG WP OR EXTEND RANGE)"
                    : Waypoints.Count > 0 ? "  (DRAG WP TO FIX)" : "";
                _feasibilityLbl.Text = $"ROUTE WARNING: {wi.Message.ToUpper()}{fixHint}";
                _feasibilityLbl.AddThemeColorOverride("font_color", S.Hostile);
            }
            else if (worstIssue is RouteIssue wc && wc.Severity == RouteIssueSeverity.Caution)
            {
                _feasibilityLbl.Text = $"CAUTION: {wc.Message.ToUpper()}";
                _feasibilityLbl.AddThemeColorOverride("font_color", S.HealthWarn);
            }
            else
            {
                string airNote = isAircraft ? " · P-8 WILL MANOEUVRE TO FIRING ANGLE" : "";
                string warn = !bol && TargetTrack != null && TargetTrack.Disposition == TrackDisposition.Friendly ? "  [CAUTION: MARKED FRIENDLY]"
                    : !bol && TargetTrack != null && TargetTrack.Disposition == TrackDisposition.Neutral ? "  [CAUTION: MARKED NEUTRAL]"
                    : bol ? "  [BOL: WILL LOCK STRONGEST RADAR RETURN IN CORRIDOR]" : "";
                _feasibilityLbl.Text = $"FEASIBLE · READY TO LAUNCH{airNote}{warn}";
                _feasibilityLbl.AddThemeColorOverride("font_color", warn == "" ? S.HealthGood : S.HealthWarn);
            }
        }
        else
        {
            _feasibilityLbl.Text = $"WARNING: {check.Reason.ToUpper()}";
            _feasibilityLbl.AddThemeColorOverride("font_color", S.Hostile);
        }

        _btnPlaceWp.Disabled = Waypoints.Count >= MaxWaypoints && !WaypointMode;
        _btnPlaceWp.Text = WaypointMode ? $"PLACING WP ({Waypoints.Count}/{MaxWaypoints})" : $"PLACE WP ({Waypoints.Count}/{MaxWaypoints})";
        _btnPlaceWp.AddThemeStyleboxOverride("normal", S.ButtonBox(S.RouteCyan, WaypointMode));
        _btnAutoWp.Disabled = bol || TargetTrack == null;

        if (bol && shooterNode != null)
        {
            _routeLbl.Text = $"BOL {_bolBearingSlider.Value:000}° · {Waypoints.Count}/{MaxWaypoints} WPs · Enable {SelectedBolEnableDistance / 1000f:0} km · Destruct {SelectedBolDestructRange / 1000f:0} km";
        }
        else if (TargetTrack != null && shooterNode != null)
        {
            float tof = routeM / Mathf.Max(RouteAnalyzer.CruiseSpeed, 1f);
            _routeLbl.Text = $"{Waypoints.Count}/{MaxWaypoints} WPs · Route {routeM / 1000f:0.0} km · Est. TOF {tof:0} s";
        }
        else
        {
            _routeLbl.Text = "No route calculated";
        }

        _btnLaunch.Disabled = !check.Allowed;
    }

    private async void Execute()
    {
        var check = EvaluateFeasibility(out _);
        if (!check.Allowed) return;

        int count = SelectedSalvoCount;
        var launchMode = SelectedLaunchMode;
        var track = TargetTrack;
        var mode = SelectedGuidanceMode;
        var profile = SelectedTerminalProfile;
        bool hoj = SelectedHomeOnJam;
        float seekerOn = SelectedSeekerOnDistance;
        Vector3 bolDir = SelectedBolDirection;
        float bolEnable = SelectedBolEnableDistance;
        float bolDestruct = SelectedBolDestructRange;
        var wps = new List<Vector3>(Waypoints);

        // Land-based NMESIS NSM salvo (auto-elevates NLU +35 deg, opens flaps downward, fires with full LCS FX!)
        if (ShooterNmesis != null && IsInstanceValid(ShooterNmesis))
        {
            WaypointMode = false;
            Visible = false;
            ShooterNmesis.QueueFireMission(track, count, wps, seekerOn, launchMode, bolDir, bolEnable, bolDestruct, profile);
            MissionLaunched?.Invoke(null, launchMode == MissileLaunchMode.Rbl ? track : null, count);
            return;
        }

        // Helicopter AGM-114R Hellfire salvo
        if (ShooterHelo != null && IsInstanceValid(ShooterHelo))
        {
            var helo = ShooterHelo;
            WaypointMode = false;
            Visible = false;
            MissionLaunched?.Invoke(null, track, count);
            for (int i = 0; i < count; i++)
            {
                if (!IsInstanceValid(helo) || helo.State != Aircraft.HeloState.Airborne || helo.HellfireReady <= 0) break;
                helo.FireHellfire(track, wps, seekerOn);
                if (i + 1 < count)
                    await ToSignal(GetTree().CreateTimer(0.6f, false), SceneTreeTimer.SignalName.Timeout);
            }
            return;
        }

        // Air-launched P-8A Harpoon mission: queue onto Aircraft so it manoeuvres onto firing heading first!
        if (ShooterAircraft != null && IsInstanceValid(ShooterAircraft) && ShooterAircraft.Launcher != null)
        {
            WaypointMode = false;
            Visible = false;
            if (launchMode == MissileLaunchMode.Bol)
                ShooterAircraft.Launcher.QueueBol(bolDir, bolEnable, bolDestruct, count, wps, profile, hoj);
            else
                ShooterAircraft.Launcher.QueueRbl(track, count, wps, profile, hoj, seekerOn);
            MissionLaunched?.Invoke(null, launchMode == MissileLaunchMode.Rbl ? track : null, count);
            return;
        }

        if (UsingBallisticWeapon && ActiveBallisticLauncher is { } balLauncher)
        {
            var shooterBal = Shooter;
            WaypointMode = false;
            Visible = false;
            MissionLaunched?.Invoke(shooterBal, track, count);
            for (int i = 0; i < count; i++)
            {
                if (!IsInstanceValid(balLauncher) || balLauncher.ReadyCount <= 0) break;
                balLauncher.FireAtTrack(track);
                if (i + 1 < count)
                    await ToSignal(GetTree().CreateTimer(0.85f, false), SceneTreeTimer.SignalName.Timeout);
            }
            return;
        }

        var launcher = FindNsmLauncher?.Invoke(Shooter);
        if (launcher == null) return;
        var shooter = Shooter;

        WaypointMode = false;
        Visible = false;
        MissionLaunched?.Invoke(shooter, launchMode == MissileLaunchMode.Rbl ? track : null, count);

        for (int i = 0; i < count; i++)
        {
            var cell = launcher.NextCell();
            if (cell == null) break;
            float seed = (i + 1) * 0.23f;
            if (launchMode == MissileLaunchMode.Bol)
                _ = launcher.FireBol(cell, bolDir, bolEnable, bolDestruct, wps, seed, profile, hoj);
            else
                _ = launcher.Fire(cell, track, wps, seed, mode, profile, hoj, seekerOn);
            if (i + 1 < count)
                await ToSignal(GetTree().CreateTimer(0.6f, false), SceneTreeTimer.SignalName.Timeout);
        }
    }

    private void RefreshStageMissionDropdown()
    {
        if (_stageMissionOpt == null) return;
        _stageMissionOpt.Clear();
        _stageMissionOpt.AddItem("+ NEW FIRE MISSION", -1);
        foreach (var pkg in TotScheduler.Shared.StagedPackages)
            _stageMissionOpt.AddItem($"ADD TO {pkg.MissionLabel}", pkg.MissionNumber);
        _stageMissionOpt.Select(_stageMissionOpt.ItemCount > 1 ? 1 : 0);
    }

    private void StageCurrentOrder()
    {
        if (ActiveShooter == null || TargetTrack == null) return;

        int chosenNum = _stageMissionOpt.Selected >= 0 ? (int)_stageMissionOpt.GetItemId(_stageMissionOpt.Selected) : -1;
        TotStrikePackage pkg = chosenNum > 0
            ? TotScheduler.Shared.StagedPackages.FirstOrDefault(p => p.MissionNumber == chosenNum)
            : null;
        pkg ??= TotScheduler.Shared.CreateStagedPackage(TargetTrack, StrikeCoordinationMode.TimeOnTarget);

        float offsetSec = _stageOffsetOpt.Selected >= 0 ? (float)_stageOffsetOpt.GetItemId(_stageOffsetOpt.Selected) : 0f;
        int count = Mathf.Max(SelectedSalvoCount, 1);
        var mode = SelectedGuidanceMode;
        var profile = SelectedTerminalProfile;
        bool hoj = SelectedHomeOnJam;
        float seekerOn = SelectedSeekerOnDistance;
        var wpsCopy = new List<Vector3>(Waypoints);

        var order = new ShooterOrder
        {
            Ship = Shooter,
            Aircraft = ShooterAircraft,
            Nmesis = ShooterNmesis,
            ExplicitNsmLauncher = Shooter != null ? FindNsmLauncher?.Invoke(Shooter) : null,
            ExplicitP8Launcher = ShooterAircraft?.Launcher,
            TargetTrack = TargetTrack,
            WeaponSettings = ActiveSettings,
            SalvoCount = count,
            ArrivalOffsetSec = offsetSec,
            GuidanceMode = mode,
            TerminalProfile = profile,
            HomeOnJam = hoj,
            SeekerOnDistance = seekerOn,
        };
        order.Waypoints.AddRange(wpsCopy);
        pkg.AddOrder(order);
        pkg.ComputeSchedule(TotScheduler.Shared.Now);
        GD.Print($"FireMissionPlanner: staged {order.DisplayName} into {pkg.MissionLabel} ({wpsCopy.Count} WPs, mode={mode}, profile={profile})");

        UiSfx.PlayMoveConfirm(this);
        WaypointMode = false;
        Visible = false;
        OrderStaged?.Invoke(pkg);
    }
}
