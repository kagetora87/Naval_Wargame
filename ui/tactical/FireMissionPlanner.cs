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
using S = NavalWargame.Ui.Tactical.TacticalStyle;

namespace NavalWargame.Ui.Tactical;

/// <summary>
/// Tactical Fire Mission Planner opened from the Own-Ship Console or Contact Card.
/// Lets the player:
///   - Select the target track (defaults to the currently selected track, or any detected track on the player's side)
///   - Assign weapons (NSM now, with ready cell count, salvo size, and live feasibility warnings)
///   - Configure weapon-specific flight profile (Midcourse Datalink vs. Fire &amp; Forget, seeker activation distance)
///   - Plan fly-by waypoints interactively on the 3D ocean (or auto-generate a tactical dog-leg)
///   - Launch the salvo directly against the radar track via <see cref="NsmLauncher.Fire(NsmLauncher.Cell, RadarTrack, IEnumerable{Vector3}, float, MissileGuidanceMode?)"/>
/// </summary>
public partial class FireMissionPlanner : PanelContainer
{
    public const float PlannerWidth = 460f;

    public Func<Ship, NsmLauncher> FindNsmLauncher;
    public event Action Closed;
    public event Action<Ship, RadarTrack, int> MissionLaunched;

    public Ship Shooter { get; private set; }
    public RadarTrack TargetTrack { get; private set; }
    public bool WaypointMode { get; private set; }
    public readonly List<Vector3> Waypoints = new();

    private Label _shooterLbl, _weaponLbl, _feasibilityLbl, _routeLbl, _seekerDistLbl;
    private OptionButton _targetOpt, _guidanceOpt;
    private SpinBox _salvoSpin;
    private HSlider _seekerSlider;
    private Button _btnPlaceWp, _btnAutoWp, _btnUndoWp, _btnClearWp, _btnLaunch;
    private readonly List<RadarTrack> _listedTracks = new();

    public override void _Ready()
    {
        CustomMinimumSize = new Vector2(PlannerWidth, 0);
        SetAnchorsPreset(LayoutPreset.CenterBottom);
        GrowHorizontal = GrowDirection.Both;
        GrowVertical = GrowDirection.Begin;
        OffsetTop = -360f;
        OffsetBottom = -16f;
        OffsetLeft = -PlannerWidth * 0.5f;
        OffsetRight = PlannerWidth * 0.5f;
        MouseFilter = MouseFilterEnum.Stop;
        AddThemeStyleboxOverride("panel", S.PanelBox(S.Hostile, S.PanelBg, 5, 10));

        var root = new VBoxContainer();
        root.AddThemeConstantOverride("separation", 6);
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
        root.AddChild(hdr);

        root.AddChild(S.MakeDivider());

        // ---- Target selector
        var tgRow = new HBoxContainer();
        tgRow.AddThemeConstantOverride("separation", 8);
        tgRow.AddChild(S.MakeLabel("TARGET TRACK", 11, S.TextMuted));
        _targetOpt = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill, FocusMode = FocusModeEnum.None };
        _targetOpt.AddThemeFontSizeOverride("font_size", 12);
        _targetOpt.ItemSelected += idx =>
        {
            int i = (int)idx;
            TargetTrack = i >= 0 && i < _listedTracks.Count ? _listedTracks[i] : null;
            Refresh();
        };
        tgRow.AddChild(_targetOpt);
        root.AddChild(tgRow);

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

        // ---- Feasibility warning banner
        var feasBox = new PanelContainer();
        feasBox.AddThemeStyleboxOverride("panel", S.PanelBox(S.Divider, S.PanelBgDeep, 3, 6));
        _feasibilityLbl = S.MakeLabel("SELECT A TARGET TRACK", 11, S.Unknown);
        _feasibilityLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        feasBox.AddChild(_feasibilityLbl);
        root.AddChild(feasBox);

        root.AddChild(S.MakeDivider());

        // ---- Flight profile (NSM)
        root.AddChild(S.MakeLabel("NSM FLIGHT PROFILE & WAYPOINTS", 10, S.Friendly));

        var gRow = new HBoxContainer();
        gRow.AddThemeConstantOverride("separation", 8);
        gRow.AddChild(S.MakeLabel("Guidance", 11, S.TextMuted));
        _guidanceOpt = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill, FocusMode = FocusModeEnum.None };
        _guidanceOpt.AddThemeFontSizeOverride("font_size", 12);
        _guidanceOpt.AddItem("Midcourse Datalink (Track Updates)", (int)MissileGuidanceMode.MidcourseUpdate);
        _guidanceOpt.AddItem("Fire & Forget (Launch Estimate Only)", (int)MissileGuidanceMode.FireAndForget);
        _guidanceOpt.Selected = NsmSettings.Default.GuidanceMode == MissileGuidanceMode.FireAndForget ? 1 : 0;
        gRow.AddChild(_guidanceOpt);
        root.AddChild(gRow);

        var skRow = new HBoxContainer();
        skRow.AddThemeConstantOverride("separation", 8);
        skRow.AddChild(S.MakeLabel("Seeker On", 11, S.TextMuted));
        _seekerSlider = new HSlider
        {
            MinValue = 3f, MaxValue = 25f, Step = 1f,
            Value = Mathf.Clamp(NsmSettings.Default.SeekerOnDistance / 1000f, 3f, 25f),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        _seekerDistLbl = S.MakeLabel($"{_seekerSlider.Value:0} km", 11, S.TextPrimary);
        _seekerDistLbl.CustomMinimumSize = new Vector2(46, 0);
        _seekerDistLbl.HorizontalAlignment = HorizontalAlignment.Right;
        _seekerSlider.ValueChanged += v => _seekerDistLbl.Text = $"{v:0} km";
        skRow.AddChild(_seekerSlider);
        skRow.AddChild(_seekerDistLbl);
        root.AddChild(skRow);

        // ---- Waypoint tools
        var wpTools = new HBoxContainer();
        wpTools.AddThemeConstantOverride("separation", 5);
        _btnPlaceWp = S.MakeButton("PLACE WAYPOINT", S.RouteCyan);
        _btnPlaceWp.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _btnPlaceWp.Pressed += () => { WaypointMode = !WaypointMode; Refresh(); };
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
        TargetTrack = preferredTrack;
        WaypointMode = false;
        Waypoints.Clear();
        Visible = true;
        RebuildTrackList();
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

    public void AddWaypoint(Vector3 seaPoint)
    {
        Waypoints.Add(seaPoint with { Y = 0f });
        Refresh();
    }

    public void AddAutoDogLeg()
    {
        if (Shooter == null || !IsInstanceValid(Shooter) || TargetTrack == null) return;
        Vector3 from = Shooter.GlobalPosition with { Y = 0f };
        Vector3 to = TrackFiles.EstimateNow(TargetTrack) with { Y = 0f };
        Vector3 d = to - from;
        if (d.Length() < 1500f) return;
        Vector3 side = d.Cross(Vector3.Up).Normalized();
        float offset = Mathf.Clamp(d.Length() * 0.22f, 800f, 4500f);
        Waypoints.Clear();
        Waypoints.Add(from + d * 0.35f + side * offset);
        Refresh();
    }

    public MissileGuidanceMode SelectedGuidanceMode =>
        (MissileGuidanceMode)_guidanceOpt.GetItemId(_guidanceOpt.Selected);

    public float SelectedSeekerOnDistance => (float)_seekerSlider.Value * 1000f;

    public int SelectedSalvoCount => (int)_salvoSpin.Value;

    /// <summary>Evaluates whether the current mission plan can be launched and returns a status reason.</summary>
    public LaunchCheck EvaluateFeasibility(out float totalRouteMeters)
    {
        totalRouteMeters = 0f;
        if (Shooter == null || !IsInstanceValid(Shooter) || Shooter.Sunk)
            return LaunchCheck.Deny("No operational own ship selected");
        var launcher = FindNsmLauncher?.Invoke(Shooter);
        if (launcher == null)
            return LaunchCheck.Deny($"{Shooter.Name} has no NSM launcher fitted");
        int ready = launcher.Cells.Count(c => !c.Fired && DamageSystem.IsUp(Shooter, c.Launcher));
        if (ready <= 0)
            return LaunchCheck.Deny("No ready NSM cells (empty or launcher damaged)");
        if (TargetTrack == null)
            return LaunchCheck.Deny("No target track selected");

        var gate = NsmGuidance.CanFireOn(NsmSettings.Default, TargetTrack, Shooter.GlobalPosition);
        totalRouteMeters = ComputeRouteDistance(Shooter.GlobalPosition, TargetTrack, Waypoints);
        if (!gate.Allowed)
            return gate;
        if (totalRouteMeters > NsmSettings.Default.MaxRange)
            return LaunchCheck.Deny($"Route length {totalRouteMeters / 1000f:0.0} km exceeds NSM max range ({NsmSettings.Default.MaxRange / 1000f:0} km)");
        return LaunchCheck.Ok();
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
        Vector3 ip = NsmGuidance.PredictIntercept(prev, TrackFiles.EstimateNow(track), track.Velocity, 290f) with { Y = 0f };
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
        if (same) return;

        _listedTracks.Clear();
        _targetOpt.Clear();
        int selIdx = -1;
        for (int i = 0; i < current.Count; i++)
        {
            var t = current[i];
            _listedTracks.Add(t);
            string cls = t.Category == TrackCategory.Unknown ? "Unclass" : $"{t.Category}/{t.Size}";
            _targetOpt.AddItem($"{t.Name}  [{t.State}]  {cls}  (Q {t.Quality * 100f:0}%)");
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
        _shooterLbl.Text = Shooter != null && IsInstanceValid(Shooter) ? Shooter.Name : "NO OWN SHIP";
        var launcher = Shooter != null && IsInstanceValid(Shooter) ? FindNsmLauncher?.Invoke(Shooter) : null;
        int ready = launcher != null ? launcher.Cells.Count(c => !c.Fired && DamageSystem.IsUp(Shooter, c.Launcher)) : 0;
        _weaponLbl.Text = launcher != null ? $"NSM ({ready} / {launcher.Cells.Count} ready)" : "NSM (not fitted)";
        _salvoSpin.MaxValue = Mathf.Max(ready, 1);
        if (_salvoSpin.Value > _salvoSpin.MaxValue) _salvoSpin.Value = _salvoSpin.MaxValue;

        var check = EvaluateFeasibility(out float routeM);
        if (check.Allowed)
        {
            string warn = TargetTrack.Disposition == TrackDisposition.Friendly ? "  [CAUTION: MARKED FRIENDLY]"
                : TargetTrack.Disposition == TrackDisposition.Neutral ? "  [CAUTION: MARKED NEUTRAL]" : "";
            _feasibilityLbl.Text = $"FEASIBLE · READY TO LAUNCH{warn}";
            _feasibilityLbl.AddThemeColorOverride("font_color", warn == "" ? S.HealthGood : S.HealthWarn);
        }
        else
        {
            _feasibilityLbl.Text = $"WARNING: {check.Reason.ToUpper()}";
            _feasibilityLbl.AddThemeColorOverride("font_color", S.Hostile);
        }

        _btnPlaceWp.Text = WaypointMode ? "PLACING WP (CLICK SEA)" : "PLACE WAYPOINT";
        _btnPlaceWp.AddThemeStyleboxOverride("normal", S.ButtonBox(S.RouteCyan, WaypointMode));

        if (TargetTrack != null && Shooter != null && IsInstanceValid(Shooter))
        {
            float tof = routeM / 290f;
            _routeLbl.Text = $"{Waypoints.Count} waypoint{(Waypoints.Count == 1 ? "" : "s")} · Route {routeM / 1000f:0.0} km · Est. TOF {tof:0} s";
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
        var launcher = FindNsmLauncher?.Invoke(Shooter);
        if (launcher == null || TargetTrack == null) return;

        int count = SelectedSalvoCount;
        var track = TargetTrack;
        var mode = SelectedGuidanceMode;
        float seekerOn = SelectedSeekerOnDistance;
        var wps = new List<Vector3>(Waypoints);
        var shooter = Shooter;

        WaypointMode = false;
        Visible = false;
        MissionLaunched?.Invoke(shooter, track, count);

        for (int i = 0; i < count; i++)
        {
            var cell = launcher.NextCell();
            if (cell == null) break;
            float seed = i * 0.23f;
            _ = LaunchOne(launcher, cell, track, wps, seed, mode, seekerOn);
            if (i + 1 < count)
                await ToSignal(GetTree().CreateTimer(0.6f, false), SceneTreeTimer.SignalName.Timeout);
        }
    }

    private static async Task LaunchOne(NsmLauncher launcher, NsmLauncher.Cell cell, RadarTrack track, List<Vector3> wps, float seed, MissileGuidanceMode mode, float seekerOn)
    {
        Missile m = await launcher.Fire(cell, track, wps, seed, mode);
        if (m != null && GodotObject.IsInstanceValid(m))
            m.SeekerOnDistance = seekerOn;
    }
}
