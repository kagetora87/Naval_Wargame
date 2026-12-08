using System;
using System.Linq;
using Godot;
using NavalWargame.Sensors.Esm;
using NavalWargame.Sensors.Radar;
using NavalWargame.Ships;
using NavalWargame.Weapons;
using NavalWargame.Weapons.Doctrine;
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
    /// <summary>Minimum clearance above screen bottom (~2 inches at 96 DPI) before scroll bar engages.</summary>
    public const float BottomMarginPx = 192f;

    private ScrollContainer _scroll;
    private VBoxContainer _body;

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
    private Label _esmHitsVal, _bdaVal;
    private Label _pidChipsVal, _roeVal;
    private Button _btnHostile, _btnNeutral, _btnUnknown, _btnFire, _btnForcePid;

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
        Position = new Vector2(14f, 46f);
        MouseFilter = MouseFilterEnum.Stop;
        AddThemeStyleboxOverride("panel", S.PanelBox(S.PanelBorder, S.PanelBg, 3, 0));

        var outer = new VBoxContainer();
        outer.AddThemeConstantOverride("separation", 0);
        AddChild(outer);

        // ---- Paired Inspector Header Bar (TACTICAL TRACK / disposition)
        var headerBar = new PanelContainer();
        headerBar.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = S.PanelHeaderBg,
            BorderColor = S.Divider,
            BorderWidthBottom = 1,
            ContentMarginLeft = 12, ContentMarginRight = 10, ContentMarginTop = 8, ContentMarginBottom = 8,
        });
        var hdrCol = new VBoxContainer();
        hdrCol.AddThemeConstantOverride("separation", 2);

        var eyebrowRow = new HBoxContainer();
        eyebrowRow.AddThemeConstantOverride("separation", 6);
        var trackEyebrow = S.MakeSectionHeader("TACTICAL TRACK", S.TextMuted);
        trackEyebrow.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _badge = S.MakeMonoLabel("UNKNOWN", 10, S.CautionAmber, medium: true);
        var close = S.MakeNeutralButton("×");
        close.CustomMinimumSize = new Vector2(24, 22);
        close.Pressed += () => { SetTrack(null); Closed?.Invoke(); };
        eyebrowRow.AddChild(trackEyebrow);
        eyebrowRow.AddChild(_badge);
        eyebrowRow.AddChild(close);
        hdrCol.AddChild(eyebrowRow);

        _title = S.MakeHeading("T0000", 19, S.TextPrimary, bold: true);
        _typeCaption = S.MakeLabel("Unclassified contact", 11, S.TextMuted);
        hdrCol.AddChild(_title);
        hdrCol.AddChild(_typeCaption);
        headerBar.AddChild(hdrCol);
        S.MakeDraggable(this, headerBar);
        outer.AddChild(headerBar);

        var bodyMargin = new MarginContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        bodyMargin.AddThemeConstantOverride("margin_left", 12);
        bodyMargin.AddThemeConstantOverride("margin_right", 12);
        bodyMargin.AddThemeConstantOverride("margin_top", 8);
        bodyMargin.AddThemeConstantOverride("margin_bottom", 10);
        outer.AddChild(bodyMargin);

        var root = new VBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        root.AddThemeConstantOverride("separation", 6);
        bodyMargin.AddChild(root);

        // ---- Wireframe Estimated Class Profile
        var picBox = new VBoxContainer();
        picBox.AddThemeConstantOverride("separation", 3);
        picBox.AddChild(S.MakeSectionHeader("ESTIMATED CLASS PROFILE", S.TextDim));
        _picture = new SilhouetteCanvas { CustomMinimumSize = new Vector2(0, 72), MouseFilter = MouseFilterEnum.Ignore };
        picBox.AddChild(_picture);
        root.AddChild(picBox);

        root.AddChild(S.MakeDivider());

        // ---- Scrollable vital targeting data
        _scroll = new ScrollContainer
        {
            SizeFlagsVertical = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        root.AddChild(_scroll);

        _body = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _body.AddThemeConstantOverride("separation", 4);
        _scroll.AddChild(_body);
        var body = _body;

        body.AddChild(S.MakeSectionHeader("TRACK SOLUTION", S.TextMuted));
        body.AddChild(S.MakeKvRow("State", out _stateVal));
        body.AddChild(S.MakeKvRow("Quality", out _qualityVal));
        _qualityBar = new ProgressBar { MinValue = 0, MaxValue = 100, ShowPercentage = false, CustomMinimumSize = new Vector2(0, 6) };
        body.AddChild(_qualityBar);
        body.AddChild(S.MakeKvRow("Position Error", out _errorVal));
        body.AddChild(S.MakeKvRow("Classification", out _classVal));
        body.AddChild(S.MakeKvRow("Est. Course", out _courseVal));
        body.AddChild(S.MakeKvRow("Est. Speed", out _speedVal));

        body.AddChild(S.MakeDivider());
        body.AddChild(S.MakeSectionHeader("GEOMETRY (VS OWN SHIP)", S.TextMuted));
        body.AddChild(S.MakeKvRow("Range", out _rangeVal));
        body.AddChild(S.MakeKvRow("Bearing", out _bearingVal));
        body.AddChild(S.MakeKvRow("Closing Speed", out _closingVal));

        body.AddChild(S.MakeDivider());
        body.AddChild(S.MakeSectionHeader("SENSOR & ENGAGEMENT", S.TextMuted));
        body.AddChild(S.MakeKvRow("Last Return", out _returnVal));
        body.AddChild(S.MakeKvRow("Reporting Sensor", out _sensorVal));
        body.AddChild(S.MakeKvRow("Last Update / Age", out _ageVal));
        body.AddChild(S.MakeKvRow("Detections", out _hitsVal));
        body.AddChild(S.MakeKvRow("NSM Launch Gate", out _gateVal));

        body.AddChild(S.MakeDivider());
        body.AddChild(S.MakeSectionHeader("ESM INTERCEPTS", S.TextMuted));
        _esmHitsVal = S.MakeLabel("No ESM intercepts received.", 10, S.TextMuted);
        _esmHitsVal.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        body.AddChild(_esmHitsVal);
        body.AddChild(S.MakeKvRow("Battle Damage (BDA)", out _bdaVal));

        body.AddChild(S.MakeDivider());
        body.AddChild(S.MakeSectionHeader("IDENTIFICATION & ROE", S.CautionAmber));
        _pidChipsVal = S.MakeMonoLabel("[RADAR]", 10, S.CommandCyan);
        _pidChipsVal.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        body.AddChild(_pidChipsVal);
        body.AddChild(S.MakeKvRow("ROE Clearance", out _roeVal));
        _btnForcePid = S.MakeSemanticButton("FORCE PID OVERRIDE: OFF", S.ButtonKind.Caution);
        _btnForcePid.AddThemeFontSizeOverride("font_size", 10);
        _btnForcePid.Pressed += () =>
        {
            if (Track?.Echo?.Body == null) return;
            var rec = PidLedger.GetOrCreate(Track.Side, Track.Echo.Body);
            if (rec != null) PidLedger.SetForceAuthorize(Track.Side, Track.Echo.Body, !rec.ForceAuthorized);
            Refresh();
        };
        body.AddChild(_btnForcePid);

        root.AddChild(S.MakeDivider());

        // ---- Bottom treatment buttons
        var dispRow = new HBoxContainer();
        dispRow.AddThemeConstantOverride("separation", 4);
        _btnHostile = S.MakeButton("HOSTILE", S.AlertRed);
        _btnNeutral = S.MakeButton("NEUTRAL", S.StatusReady);
        _btnUnknown = S.MakeButton("UNKNOWN", S.CautionAmber);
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
        var focusBtn = S.MakeNeutralButton("FOCUS CAMERA");
        focusBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        focusBtn.Pressed += () => { if (Track != null) FocusRequested?.Invoke(Track); };
        _btnFire = S.MakeSemanticButton("FIRE MISSION", S.ButtonKind.Alert);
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
        if (Track.Echo?.Body != null)
            PidLedger.SetManualDisposition(Track.Side, Track.Echo.Body, d, Track);
        else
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

        // ESM intercepts associated with this contact (emitter list + time last received)
        var bt = t.Echo?.Body != null ? BearingTrackFiles.Find(t.Side, t.Echo.Body) : null;
        if (bt != null && bt.EmitterHits.Count > 0)
        {
            var sbEsm = new System.Text.StringBuilder();
            bool hasFc = false;
            foreach (var eh in bt.EmitterHits.Values.OrderByDescending(h => h.LastReceivedTime))
            {
                if (eh.EmitterClass == EmitterClass.FireControl) hasFc = true;
                double ageSec = Math.Max(0.0, BearingTrackFiles.Now - eh.LastReceivedTime);
                string ageStr = ageSec < 60.0 ? $"{ageSec:0}s ago" : $"{(int)(ageSec / 60):00}:{(int)(ageSec % 60):00} ago";
                string clsTag = eh.EmitterClass != EmitterClass.Unknown ? $" [{eh.EmitterClass}]" : $" [{eh.Band}]";
                if (sbEsm.Length > 0) sbEsm.Append('\n');
                sbEsm.Append($"• {eh.EmitterId}{clsTag} · {eh.Hits}x · last {ageStr}");
            }
            _esmHitsVal.Text = sbEsm.ToString();
            _esmHitsVal.AddThemeColorOverride("font_color", hasFc ? S.Hostile : S.RouteCyan);
        }
        else if (bt != null && bt.Hits > 0 && bt.LatestSource != LobSource.Sonobuoy)
        {
            double ageSec = Math.Max(0.0, BearingTrackFiles.Now - bt.LastCut);
            string ageStr = ageSec < 60.0 ? $"{ageSec:0}s ago" : $"{(int)(ageSec / 60):00}:{(int)(ageSec % 60):00} ago";
            string id = !string.IsNullOrEmpty(bt.EmitterId) ? bt.EmitterId : "Unclassified Emitter";
            _esmHitsVal.Text = $"• {id} · {bt.Hits}x · last {ageStr}";
            _esmHitsVal.AddThemeColorOverride("font_color", S.RouteCyan);
        }
        else
        {
            _esmHitsVal.Text = "No ESM intercepts received.";
            _esmHitsVal.AddThemeColorOverride("font_color", S.TextMuted);
        }

        // Battle Damage Assessment (BDA) from visual / EO-IR / Satellite ISR
        var bda = BdaTracker.Evaluate(t.Side, t);
        _bdaVal.Text = bda.Detail;
        Color bdaCol = bda.Status switch
        {
            BdaStatus.MissionKillDisabled or BdaStatus.SinkingFoundering or BdaStatus.SunkConfirmed => S.Hostile,
            BdaStatus.MobilityKill or BdaStatus.ModerateDamageBurning => S.Unknown,
            BdaStatus.LightDamage => S.RouteCyan,
            BdaStatus.Undamaged => S.HealthGood,
            _ => S.TextMuted,
        };
        _bdaVal.AddThemeColorOverride("font_color", bdaCol);

        // Dark Ocean PID chips & ROE clearance
        var pidRec = PidLedger.SyncFromSensors(t.Side, t);
        var chips = new System.Text.StringBuilder("[RADAR]");
        if (pidRec != null)
        {
            if ((pidRec.Sources & PidSource.EsmMilitaryEmitter) != 0) chips.Append(" [ESM]");
            if ((pidRec.Sources & (PidSource.VisualOrFlirHostile | PidSource.VisualOrFlirNeutral)) != 0) chips.Append(" [VIS]");
            if ((pidRec.Sources & PidSource.AcousticWarshipSignature) != 0) chips.Append(" [ACOUSTIC]");
            if (pidRec.HasAisCivilian) chips.Append(" [AIS]");
            if (pidRec.HasAisMismatch) chips.Append(" [AIS!]");
            if (pidRec.HasHostileAct) chips.Append(" [HOSTILE ACT]");
            if (pidRec.ForceAuthorized) chips.Append(" [TAO OVERRIDE]");
        }
        _pidChipsVal.Text = chips.ToString();
        _pidChipsVal.AddThemeColorOverride("font_color", pidRec != null && pidRec.HasAisMismatch ? S.Hostile : S.Friendly);

        if (ownShip != null && IsInstanceValid(ownShip))
        {
            bool cleared = RoeEvaluator.CanEngage(ownShip, t, out string roeReason);
            _roeVal.Text = roeReason;
            _roeVal.AddThemeColorOverride("font_color", cleared ? S.HealthGood : S.Hostile);
        }
        else
        {
            _roeVal.Text = RoeRules.Load().Enforced ? "SELECT OWN SHIP" : "ROE NOT ENFORCED";
            _roeVal.AddThemeColorOverride("font_color", S.TextMuted);
        }

        bool forced = pidRec != null && pidRec.ForceAuthorized;
        _btnForcePid.Text = forced ? "FORCE PID OVERRIDE: ON" : "FORCE PID OVERRIDE: OFF";
        _btnForcePid.AddThemeStyleboxOverride("normal", S.ButtonBox(forced ? S.Hostile : S.Unknown, forced));

        UpdateDynamicHeight();
    }

    private void UpdateDynamicHeight()
    {
        if (_scroll == null || _body == null) return;
        float viewportH = GetViewportRect().Size.Y;
        if (viewportH <= 0f) return;

        float chromeH = _scroll.Size.Y > 10f ? Mathf.Max(Size.Y - _scroll.Size.Y, 220f) : 252f;
        float contentH = _body.GetCombinedMinimumSize().Y + 12f;
        float neededH = chromeH + contentH;
        float maxH = Mathf.Max(360f, viewportH - Position.Y - BottomMarginPx);
        float targetH = Mathf.Clamp(neededH, 360f, maxH);

        if (Mathf.Abs(Size.Y - targetH) > 2f)
        {
            CustomMinimumSize = new Vector2(CardWidth, targetH);
            Size = new Vector2(CardWidth, targetH);
        }
        _scroll.VerticalScrollMode = neededH > maxH + 2f
            ? ScrollContainer.ScrollMode.Auto
            : ScrollContainer.ScrollMode.ShowNever;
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
