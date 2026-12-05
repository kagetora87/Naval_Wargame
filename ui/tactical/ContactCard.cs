using System;
using Godot;
using NavalWargame.Sensors.Radar;
using NavalWargame.Ships;
using NavalWargame.Weapons;
using S = NavalWargame.Ui.Tactical.TacticalStyle;

namespace NavalWargame.Ui.Tactical;

/// <summary>
/// Top-left fixed-size Contact Card for the currently selected <see cref="RadarTrack"/>.
/// Always stays the exact same dimensions (<see cref="CardWidth"/> × <see cref="CardHeight"/>) with a
/// <see cref="ScrollContainer"/> for overflow targeting data, a stylized contact-type silhouette picture at the top,
/// and action buttons pinned at the bottom (Hostile / Neutral / Unknown disposition, Focus, Fire Mission).
/// </summary>
public partial class ContactCard : PanelContainer
{
    public const float CardWidth = 340f;
    public const float CardHeight = 490f;

    public Func<Ship> GetOwnShip;
    public Func<Node3D> GetOwnUnit;
    public event Action Closed;
    public event Action<RadarTrack> FocusRequested;
    public event Action<RadarTrack> FireMissionRequested;

    public RadarTrack Track { get; private set; }

    private Label _title, _badge, _typeCaption;
    private SilhouetteCanvas _picture;
    private ProgressBar _qualityBar;
    private Label _stateVal, _qualityVal, _errorVal, _classVal, _courseVal, _speedVal;
    private Label _rangeVal, _bearingVal, _closingVal;
    private Label _returnVal, _sensorVal, _ageVal, _hitsVal, _gateVal;
    private Button _btnHostile, _btnNeutral, _btnUnknown, _btnFire;

    private sealed partial class SilhouetteCanvas : Control
    {
        public TrackCategory Category = TrackCategory.Unknown;
        public TrackSize TargetSize = TrackSize.Unknown;
        public Color Accent = S.Unknown;

        public override void _Draw()
        {
            S.DrawContactSilhouette(this, new Rect2(Vector2.Zero, GetRect().Size), Category, TargetSize, Accent);
        }
    }

    public override void _Ready()
    {
        CustomMinimumSize = new Vector2(CardWidth, CardHeight);
        Size = new Vector2(CardWidth, CardHeight);
        SetAnchorsPreset(LayoutPreset.TopLeft);
        Position = new Vector2(14f, 44f);
        MouseFilter = MouseFilterEnum.Stop;
        AddThemeStyleboxOverride("panel", S.PanelBox(S.PanelBorder, S.PanelBg, 5, 10));

        var root = new VBoxContainer();
        root.AddThemeConstantOverride("separation", 6);
        AddChild(root);

        // ---- Header
        var header = new HBoxContainer();
        _title = S.MakeLabel("T0000", 15, S.TextPrimary);
        _title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _badge = S.MakeLabel("UNKNOWN", 11, S.Unknown);
        var close = S.MakeButton("×", S.TextMuted);
        close.CustomMinimumSize = new Vector2(26, 22);
        close.Pressed += () => { SetTrack(null); Closed?.Invoke(); };
        header.AddChild(_title);
        header.AddChild(_badge);
        header.AddChild(close);
        S.MakeDraggable(this, header);
        root.AddChild(header);

        // ---- Picture + Contact Type Name
        var picBox = new VBoxContainer();
        picBox.AddThemeConstantOverride("separation", 2);
        _picture = new SilhouetteCanvas { CustomMinimumSize = new Vector2(0, 74), MouseFilter = MouseFilterEnum.Ignore };
        _typeCaption = S.MakeLabel("UNCLASSIFIED CONTACT", 11, S.TextMuted);
        _typeCaption.HorizontalAlignment = HorizontalAlignment.Center;
        picBox.AddChild(_picture);
        picBox.AddChild(_typeCaption);
        root.AddChild(picBox);

        root.AddChild(S.MakeDivider());

        // ---- Scrollable vital targeting data
        var scroll = new ScrollContainer
        {
            SizeFlagsVertical = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        root.AddChild(scroll);

        var body = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        body.AddThemeConstantOverride("separation", 4);
        scroll.AddChild(body);

        body.AddChild(S.MakeLabel("TRACK SOLUTION", 10, S.Friendly));
        body.AddChild(S.MakeKvRow("State", out _stateVal));
        body.AddChild(S.MakeKvRow("Quality", out _qualityVal));
        _qualityBar = new ProgressBar { MinValue = 0, MaxValue = 100, ShowPercentage = false, CustomMinimumSize = new Vector2(0, 6) };
        body.AddChild(_qualityBar);
        body.AddChild(S.MakeKvRow("Position Error", out _errorVal));
        body.AddChild(S.MakeKvRow("Classification", out _classVal));
        body.AddChild(S.MakeKvRow("Est. Course", out _courseVal));
        body.AddChild(S.MakeKvRow("Est. Speed", out _speedVal));

        body.AddChild(S.MakeDivider());
        body.AddChild(S.MakeLabel("GEOMETRY (VS OWN SHIP)", 10, S.Friendly));
        body.AddChild(S.MakeKvRow("Range", out _rangeVal));
        body.AddChild(S.MakeKvRow("Bearing", out _bearingVal));
        body.AddChild(S.MakeKvRow("Closing Speed", out _closingVal));

        body.AddChild(S.MakeDivider());
        body.AddChild(S.MakeLabel("SENSOR & ENGAGEMENT", 10, S.Friendly));
        body.AddChild(S.MakeKvRow("Last Return", out _returnVal));
        body.AddChild(S.MakeKvRow("Reporting Sensor", out _sensorVal));
        body.AddChild(S.MakeKvRow("Last Update / Age", out _ageVal));
        body.AddChild(S.MakeKvRow("Detections", out _hitsVal));
        body.AddChild(S.MakeKvRow("NSM Launch Gate", out _gateVal));

        root.AddChild(S.MakeDivider());

        // ---- Bottom treatment buttons
        var dispRow = new HBoxContainer();
        dispRow.AddThemeConstantOverride("separation", 4);
        _btnHostile = S.MakeButton("HOSTILE", S.Hostile);
        _btnNeutral = S.MakeButton("NEUTRAL", S.Neutral);
        _btnUnknown = S.MakeButton("UNKNOWN", S.Unknown);
        _btnHostile.SizeFlagsHorizontal = _btnNeutral.SizeFlagsHorizontal = _btnUnknown.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _btnHostile.Pressed += () => SetDisposition(TrackDisposition.Hostile);
        _btnNeutral.Pressed += () => SetDisposition(TrackDisposition.Neutral);
        _btnUnknown.Pressed += () => SetDisposition(TrackDisposition.Unknown);
        dispRow.AddChild(_btnHostile);
        dispRow.AddChild(_btnNeutral);
        dispRow.AddChild(_btnUnknown);
        root.AddChild(dispRow);

        var actRow = new HBoxContainer();
        actRow.AddThemeConstantOverride("separation", 6);
        var focusBtn = S.MakeButton("FOCUS CAM", S.Friendly);
        focusBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        focusBtn.Pressed += () => { if (Track != null) FocusRequested?.Invoke(Track); };
        _btnFire = S.MakeButton("FIRE MISSION", S.Hostile, primary: true);
        _btnFire.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _btnFire.Pressed += () => { if (Track != null) FireMissionRequested?.Invoke(Track); };
        actRow.AddChild(focusBtn);
        actRow.AddChild(_btnFire);
        root.AddChild(actRow);

        Visible = false;
    }

    private void SetDisposition(TrackDisposition d)
    {
        if (Track == null) return;
        Track.Disposition = d;
        Refresh();
    }

    public void SetTrack(RadarTrack track)
    {
        Track = track;
        Visible = track != null;
        if (Visible) Refresh();
    }

    public override void _Process(double delta)
    {
        if (!Visible || Track == null) return;
        // If track was dropped from TrackFiles, close automatically
        var list = TrackFiles.Of(Track.Side);
        bool stillHeld = false;
        for (int i = 0; i < list.Count; i++)
            if (list[i] == Track) { stillHeld = true; break; }
        if (!stillHeld)
        {
            SetTrack(null);
            Closed?.Invoke();
            return;
        }
        Refresh();
    }

    private void Refresh()
    {
        var t = Track;
        if (t == null) return;
        Color accent = S.ColorFor(t.Disposition);
        _title.Text = t.Name;
        _badge.Text = t.Disposition.ToString().ToUpper();
        _badge.AddThemeColorOverride("font_color", accent);
        AddThemeStyleboxOverride("panel", S.PanelBox(new Color(accent.R, accent.G, accent.B, 0.70f), S.PanelBg, 5, 10));

        _picture.Category = t.Category;
        _picture.TargetSize = t.Size;
        _picture.Accent = accent;
        _picture.QueueRedraw();
        _typeCaption.Text = ContactTypeName(t.Category, t.Size);
        _typeCaption.AddThemeColorOverride("font_color", accent);

        _stateVal.Text = t.State.ToString().ToUpper();
        _stateVal.AddThemeColorOverride("font_color", t.State == TrackState.Firm ? S.HealthGood : t.State == TrackState.Coasting ? S.HealthWarn : S.TextMuted);
        string visTag = t.VisuallySighted ? " · VISUAL" : "";
        string sensTag = t.ActiveSensorCount > 0 ? $" · {t.ActiveSensorCount}S" : "";
        _qualityVal.Text = $"TQ {t.TrackQuality}/15 ({t.Quality * 100f:0}%{sensTag}{visTag})";
        _qualityBar.Value = t.TrackQuality / 15f * 100f;
        float dispErr = Mathf.Max(t.Error, t.TqOffset.Length());
        _errorVal.Text = $"±{dispErr:0} m";
        _classVal.Text = t.Category == TrackCategory.Unknown ? "Unclassified" : $"{t.Category} · {t.Size}";

        float speedMs = new Vector2(t.Velocity.X, t.Velocity.Z).Length();
        float speedKn = speedMs * 1.94384f;
        float course = speedMs > 0.5f ? Mathf.Wrap(Mathf.RadToDeg(Mathf.Atan2(t.Velocity.X, -t.Velocity.Z)), 0f, 360f) : 0f;
        _courseVal.Text = speedMs > 0.5f ? $"{course:000}°" : "Stationary";
        _speedVal.Text = $"{speedKn:0.0} kn ({speedMs:0.0} m/s)";

        Node3D ownUnit = GetOwnUnit?.Invoke() ?? GetOwnShip?.Invoke();
        Ship ownShip = ownUnit as Ship;
        Aircraft.Aircraft ownAc = ownUnit as Aircraft.Aircraft;
        bool ownAlive = ownShip != null ? (IsInstanceValid(ownShip) && !ownShip.Sunk)
            : (ownAc != null && IsInstanceValid(ownAc));
        Vector3 est = TrackFiles.EstimateNow(t);
        if (ownAlive)
        {
            Vector3 rel = (est - ownUnit.GlobalPosition) with { Y = 0f };
            float d = rel.Length();
            float brg = Mathf.Wrap(Mathf.RadToDeg(Mathf.Atan2(rel.X, -rel.Z)), 0f, 360f);
            Vector3 ownVel = ownShip != null ? ownShip.Forward * ownShip.Speed : ownAc.Forward * ownAc.Speed;
            Vector3 los = d > 1f ? rel / d : Vector3.Forward;
            float closingMs = (ownVel - t.Velocity).Dot(los);
            _rangeVal.Text = $"{d / 1000f:0.0} km ({d / 1852f:0.0} nm)";
            _bearingVal.Text = $"{brg:000}°";
            _closingVal.Text = $"{closingMs * 1.94384f:+0.0;-0.0;0.0} kn";

            bool canSee = TrackFiles.CanUnitSeeTrack(ownUnit, t, out string linkSrc);
            if (!canSee)
            {
                _gateVal.Text = $"NOT TRACKED ({linkSrc})";
                _gateVal.AddThemeColorOverride("font_color", S.Hostile);
            }
            else
            {
                var check = NsmGuidance.CanFireOn(NsmSettings.Default, t, ownUnit.GlobalPosition);
                _gateVal.Text = check.Allowed ? $"READY ({linkSrc})" : check.Reason.ToUpper();
                _gateVal.AddThemeColorOverride("font_color", check.Allowed ? S.HealthGood : S.HealthWarn);
            }
        }
        else
        {
            _rangeVal.Text = "Select Own Unit";
            _bearingVal.Text = "—";
            _closingVal.Text = "—";
            var check = NsmGuidance.CanFireOn(NsmSettings.Default, t, Vector3.Zero);
            _gateVal.Text = check.Allowed ? "TRACK VALID" : check.Reason.ToUpper();
            _gateVal.AddThemeColorOverride("font_color", check.Allowed ? S.Friendly : S.HealthWarn);
        }

        _returnVal.Text = $"{t.LastDb:+0.0;-0.0;0.0} dB";
        Node3D r2 = t.R2Holder ?? t.LastShip;
        string r2Name = r2 != null && IsInstanceValid(r2) ? r2.Name : "?";
        _sensorVal.Text = $"R2: {r2Name} · {t.LastRadar}";
        _ageVal.Text = $"{TrackFiles.Now - t.LastHit:0.0} s / {TrackFiles.Now - t.Opened:0} s";
        _hitsVal.Text = t.Hits.ToString();
    }

    private static string ContactTypeName(TrackCategory cat, TrackSize size) => (cat, size) switch
    {
        (TrackCategory.Surface, TrackSize.Small) => "SMALL SURFACE CRAFT",
        (TrackCategory.Surface, TrackSize.Medium) => "MEDIUM SURFACE COMBATANT",
        (TrackCategory.Surface, TrackSize.Large) => "LARGE SURFACE CAPITAL SHIP",
        (TrackCategory.Surface, _) => "SURFACE CONTACT",
        (TrackCategory.Air, TrackSize.Small) => "SMALL AIR / MISSILE CONTACT",
        (TrackCategory.Air, TrackSize.Medium) => "MEDIUM AIR CONTACT",
        (TrackCategory.Air, TrackSize.Large) => "LARGE AIR CONTACT",
        (TrackCategory.Air, _) => "AIR CONTACT",
        _ => "UNCLASSIFIED RADAR CONTACT",
    };
}
