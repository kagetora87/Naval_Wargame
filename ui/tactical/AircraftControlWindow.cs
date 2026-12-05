using System;
using System.Collections.Generic;
using Godot;
using NavalWargame.Aircraft;
using NavalWargame.Sensors.Radar;
using NavalWargame.Ships;
using S = NavalWargame.Ui.Tactical.TacticalStyle;

namespace NavalWargame.Ui.Tactical;

/// <summary>
/// Pop-up Aircraft Control window opened from the host platform's AIRCRAFT button (or an embarked helicopter's card).
/// Provides:
///   - Live True &amp; Relative Wind Rose indicator with ±20° bow recovery envelope and out-of-envelope danger warning
///   - Flight deck operations: Roll Out / Prep, Launch, Recover, Shutdown &amp; Stow
///   - Speed &amp; Altitude controls, Sensor toggles (AN/APS-153, AN/AAS-44C FLIR, AN/AQS-22 Dipping Sonar)
///   - Weapons &amp; Fire Mission controls (AGM-114R Hellfire, Mk 54 Torpedo, M240D Door Gun)
/// </summary>
public partial class AircraftControlWindow : PanelContainer
{
    public const float WinWidth = 560f;
    public const float WinHeight = 520f;

    public Func<RadarTrack> GetSelectedTrack;
    public event Action Closed;
    public event Action<Helicopter> SelectHeloRequested;

    public Ship HostShip { get; private set; }
    public Helicopter ActiveHelo { get; private set; }

    private Label _titleLbl, _statusLbl, _fuelLbl, _paxLbl, _windWarnLbl, _alertLbl;
    private Label _spdVal, _altVal;
    private OptionButton _heloOpt;
    private HSlider _spdSlider, _altSlider;
    private Button _btnRollOut, _btnLaunch, _btnRecover, _btnShutdown, _btnSelectHelo;
    private Button _btnRadar, _btnFlir, _btnSonar, _btnHellfire, _btnMk54, _btnDoorGun;
    private WindRoseCanvas _windCanvas;
    private bool _syncing, _dragSpd, _dragAlt;

    public override void _Ready()
    {
        CustomMinimumSize = new Vector2(WinWidth, WinHeight);
        SetAnchorsPreset(LayoutPreset.Center);
        GrowHorizontal = GrowDirection.Both;
        GrowVertical = GrowDirection.Both;
        OffsetLeft = -WinWidth * 0.5f;
        OffsetRight = WinWidth * 0.5f;
        OffsetTop = -WinHeight * 0.5f;
        OffsetBottom = WinHeight * 0.5f;
        MouseFilter = MouseFilterEnum.Stop;
        AddThemeStyleboxOverride("panel", S.PanelBox(S.Friendly, S.PanelBgDeep, 6, 10));

        var root = new VBoxContainer();
        root.AddThemeConstantOverride("separation", 6);
        AddChild(root);

        // ---- Header
        var hdr = new HBoxContainer();
        hdr.AddThemeConstantOverride("separation", 6);
        _titleLbl = S.MakeLabel("AIRCRAFT CONTROL", 14, S.Friendly);
        _titleLbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _heloOpt = new OptionButton { CustomMinimumSize = new Vector2(180, 0), FocusMode = FocusModeEnum.None };
        _heloOpt.AddThemeFontSizeOverride("font_size", 11);
        _heloOpt.ItemSelected += idx =>
        {
            UiSfx.PlayClick(this);
            if (HostShip != null && (int)idx >= 0 && (int)idx < HostShip.EmbarkedHelos.Count)
                ActiveHelo = HostShip.EmbarkedHelos[(int)idx];
            Refresh();
        };
        var close = S.MakeButton("×", S.TextMuted);
        close.CustomMinimumSize = new Vector2(26, 22);
        close.Pressed += Close;
        hdr.AddChild(_titleLbl);
        hdr.AddChild(_heloOpt);
        hdr.AddChild(close);
        root.AddChild(hdr);

        root.AddChild(S.MakeDivider());

        // ---- Main split: Left = Wind Rose Indicator, Right = Deck Ops + Flight + Sensors + Weapons
        var body = new HBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        body.AddThemeConstantOverride("separation", 10);
        root.AddChild(body);

        // Left column: Wind Rose + Warning
        var leftCol = new VBoxContainer { CustomMinimumSize = new Vector2(215, 0) };
        leftCol.AddThemeConstantOverride("separation", 5);
        leftCol.AddChild(S.MakeLabel("FLIGHT DECK WINDS", 10, S.Friendly));
        _windCanvas = new WindRoseCanvas(this) { CustomMinimumSize = new Vector2(215, 245), SizeFlagsVertical = SizeFlags.ExpandFill };
        leftCol.AddChild(_windCanvas);

        _windWarnLbl = S.MakeLabel("SAFE BOW ENVELOPE", 10, S.HealthGood);
        _windWarnLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _windWarnLbl.HorizontalAlignment = HorizontalAlignment.Center;
        leftCol.AddChild(_windWarnLbl);
        body.AddChild(leftCol);

        // Right column: Status, Deck Ops, Speed/Alt, Sensors, Weapons
        var rightCol = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        rightCol.AddThemeConstantOverride("separation", 6);
        body.AddChild(rightCol);

        _statusLbl = S.MakeLabel("STOWED IN HANGAR", 12, S.RouteCyan);
        rightCol.AddChild(_statusLbl);
        rightCol.AddChild(S.MakeKvRow("Fuel", out _fuelLbl));
        rightCol.AddChild(S.MakeKvRow("Crew / Pax", out _paxLbl));

        rightCol.AddChild(S.MakeDivider());
        rightCol.AddChild(S.MakeLabel("DECK OPERATIONS", 10, S.Friendly));

        var deckRow1 = new HBoxContainer();
        deckRow1.AddThemeConstantOverride("separation", 5);
        _btnRollOut = S.MakeButton("ROLL OUT / PREP", S.Friendly);
        _btnRollOut.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _btnRollOut.Pressed += () => { ActiveHelo?.OrderRollOutAndPrep(); UiSfx.PlayMoveConfirm(this); Refresh(); };
        _btnLaunch = S.MakeButton("LAUNCH", S.HealthGood, primary: true);
        _btnLaunch.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _btnLaunch.Pressed += () => { ActiveHelo?.OrderLaunch(); UiSfx.PlayMoveConfirm(this); Refresh(); };
        deckRow1.AddChild(_btnRollOut);
        deckRow1.AddChild(_btnLaunch);
        rightCol.AddChild(deckRow1);

        var deckRow2 = new HBoxContainer();
        deckRow2.AddThemeConstantOverride("separation", 5);
        _btnRecover = S.MakeButton("RECOVER", S.Unknown);
        _btnRecover.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _btnRecover.Pressed += () => { ActiveHelo?.OrderRecover(); UiSfx.PlayMoveConfirm(this); Refresh(); };
        _btnShutdown = S.MakeButton("SHUTDOWN & STOW", S.TextMuted);
        _btnShutdown.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _btnShutdown.Pressed += () => { ActiveHelo?.OrderShutdownAndStow(); UiSfx.PlayMoveConfirm(this); Refresh(); };
        deckRow2.AddChild(_btnRecover);
        deckRow2.AddChild(_btnShutdown);
        rightCol.AddChild(deckRow2);

        rightCol.AddChild(S.MakeDivider());
        rightCol.AddChild(S.MakeLabel("FLIGHT PARAMETERS", 10, S.Friendly));

        var spRow = new HBoxContainer();
        spRow.AddThemeConstantOverride("separation", 6);
        spRow.AddChild(S.MakeLabel("Speed", 11, S.TextMuted));
        _spdSlider = new HSlider { MinValue = 0f, MaxValue = 145f, Step = 5f, SizeFlagsHorizontal = SizeFlags.ExpandFill, FocusMode = FocusModeEnum.None };
        _spdSlider.DragStarted += () => _dragSpd = true;
        _spdSlider.DragEnded += _ => _dragSpd = false;
        _spdSlider.ValueChanged += v => { if (!_syncing && ActiveHelo != null) { ActiveHelo.OrderedSpeedKnots = (float)v; _spdVal.Text = $"{v:0} kn"; } };
        _spdVal = S.MakeLabel("115 kn", 11, S.Friendly);
        _spdVal.CustomMinimumSize = new Vector2(48, 0);
        _spdVal.HorizontalAlignment = HorizontalAlignment.Right;
        spRow.AddChild(_spdSlider); spRow.AddChild(_spdVal);
        rightCol.AddChild(spRow);

        var altRow = new HBoxContainer();
        altRow.AddThemeConstantOverride("separation", 6);
        altRow.AddChild(S.MakeLabel("Altitude", 11, S.TextMuted));
        _altSlider = new HSlider { MinValue = 15f, MaxValue = 1500f, Step = 15f, SizeFlagsHorizontal = SizeFlags.ExpandFill, FocusMode = FocusModeEnum.None };
        _altSlider.DragStarted += () => _dragAlt = true;
        _altSlider.DragEnded += _ => _dragAlt = false;
        _altSlider.ValueChanged += v => { if (!_syncing && ActiveHelo != null) { ActiveHelo.OrderedAltitude = (float)v; _altVal.Text = $"{v:0} m"; } };
        _altVal = S.MakeLabel("150 m", 11, S.Friendly);
        _altVal.CustomMinimumSize = new Vector2(48, 0);
        _altVal.HorizontalAlignment = HorizontalAlignment.Right;
        altRow.AddChild(_altSlider); altRow.AddChild(_altVal);
        rightCol.AddChild(altRow);

        rightCol.AddChild(S.MakeDivider());
        rightCol.AddChild(S.MakeLabel("SENSORS & WEAPONS", 10, S.Friendly));

        var senRow = new HBoxContainer();
        senRow.AddThemeConstantOverride("separation", 4);
        _btnRadar = S.MakeButton("APS-153", S.Friendly);
        _btnRadar.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _btnRadar.Pressed += () => { if (ActiveHelo != null) { ActiveHelo.RadarEnabled = !ActiveHelo.RadarEnabled; Refresh(); } };
        _btnFlir = S.MakeButton("AAS-44 FLIR", S.Friendly);
        _btnFlir.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _btnFlir.Pressed += () => { if (ActiveHelo != null) { ActiveHelo.FlirEnabled = !ActiveHelo.FlirEnabled; Refresh(); } };
        _btnSonar = S.MakeButton("AQS-22 DIP", S.RouteCyan);
        _btnSonar.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _btnSonar.Pressed += () => { ActiveHelo?.ToggleDippingSonar(); Refresh(); };
        senRow.AddChild(_btnRadar); senRow.AddChild(_btnFlir); senRow.AddChild(_btnSonar);
        rightCol.AddChild(senRow);

        var wepRow = new HBoxContainer();
        wepRow.AddThemeConstantOverride("separation", 4);
        _btnHellfire = S.MakeButton("FIRE HELLFIRE", S.Hostile, primary: true);
        _btnHellfire.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _btnHellfire.Pressed += () =>
        {
            var tr = GetSelectedTrack?.Invoke();
            if (ActiveHelo != null && tr != null) { ActiveHelo.FireHellfire(tr); Refresh(); }
        };
        _btnMk54 = S.MakeButton("DROP MK 54", S.Unknown);
        _btnMk54.Pressed += () => { ActiveHelo?.DropMk54(); Refresh(); };
        _btnDoorGun = S.MakeButton("M240D AUTO", S.Friendly);
        _btnDoorGun.Pressed += () => { if (ActiveHelo != null) { ActiveHelo.DoorGunAutoEngage = !ActiveHelo.DoorGunAutoEngage; Refresh(); } };
        wepRow.AddChild(_btnHellfire); wepRow.AddChild(_btnMk54); wepRow.AddChild(_btnDoorGun);
        rightCol.AddChild(wepRow);

        _btnSelectHelo = S.MakeButton("SELECT HELICOPTER ON MAP", S.RouteCyan);
        _btnSelectHelo.Pressed += () => { if (ActiveHelo != null) SelectHeloRequested?.Invoke(ActiveHelo); };
        rightCol.AddChild(_btnSelectHelo);

        root.AddChild(S.MakeDivider());
        _alertLbl = S.MakeLabel("Ready.", 10, S.TextMuted);
        _alertLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        root.AddChild(_alertLbl);

        Visible = false;
    }

    public void OpenForShip(Ship host, Helicopter preferred = null)
    {
        if (host == null || !IsInstanceValid(host) || host.EmbarkedHelos.Count == 0) { Close(); return; }
        HostShip = host;
        ActiveHelo = preferred ?? host.EmbarkedHelos[0];
        _heloOpt.Clear();
        int sel = 0;
        for (int i = 0; i < host.EmbarkedHelos.Count; i++)
        {
            _heloOpt.AddItem(host.EmbarkedHelos[i].Name);
            if (host.EmbarkedHelos[i] == ActiveHelo) sel = i;
        }
        _heloOpt.Selected = sel;
        Visible = true;
        Refresh();
    }

    public void Close()
    {
        Visible = false;
        Closed?.Invoke();
    }

    public override void _Process(double delta)
    {
        if (!Visible) return;
        if (HostShip == null || !IsInstanceValid(HostShip) || ActiveHelo == null || !IsInstanceValid(ActiveHelo))
        {
            Close();
            return;
        }
        Refresh();
        _windCanvas.QueueRedraw();
    }

    private void Refresh()
    {
        if (HostShip == null || ActiveHelo == null) return;
        var h = ActiveHelo;
        _titleLbl.Text = $"AIRCRAFT CONTROL · {HostShip.Name.ToString().ToUpper()}";
        _statusLbl.Text = h.MissionStatus;
        _statusLbl.AddThemeColorOverride("font_color", h.Crashed || h.RecoveryWindDanger ? S.Hostile : h.State == HeloState.OnDeckReady ? S.HealthGood : S.RouteCyan);
        _fuelLbl.Text = h.FuelReadout;
        _paxLbl.Text = $"{h.Settings.CrewCount} CREW · {h.Passengers} PAX";

        var wind = FlightDeckWind.Evaluate(HostShip, h.Settings);
        if (wind.InEnvelope)
        {
            _windWarnLbl.Text = $"SAFE RECOVERY ENVELOPE (±{wind.EnvelopeDeg:0}° BOW)";
            _windWarnLbl.AddThemeColorOverride("font_color", S.HealthGood);
        }
        else
        {
            _windWarnLbl.Text = $"⚠ DANGER: REL WIND {wind.BowSideText} ({wind.RelSpeedKn:0} kn)\nOUTSIDE ±{wind.EnvelopeDeg:0}° BOW — CRASH RISK!";
            _windWarnLbl.AddThemeColorOverride("font_color", S.Hostile);
        }

        _btnRollOut.Disabled = h.State != HeloState.InHangar;
        _btnLaunch.Disabled = h.State is not (HeloState.OnDeckReady or HeloState.OnDeckHot);
        _btnRecover.Disabled = h.State != HeloState.Airborne;
        _btnRecover.AddThemeStyleboxOverride("normal", S.ButtonBox(wind.InEnvelope ? S.Friendly : S.Hostile, !wind.InEnvelope && h.State == HeloState.Airborne));
        _btnShutdown.Disabled = h.State is not (HeloState.OnDeckHot or HeloState.OnDeckReady);

        _syncing = true;
        if (!_dragSpd)
        {
            _spdSlider.MaxValue = h.Settings.MaxSpeedKnots;
            _spdSlider.Value = h.OrderedSpeedKnots;
            _spdVal.Text = $"{h.OrderedSpeedKnots:0} kn";
        }
        if (!_dragAlt)
        {
            _altSlider.MaxValue = h.Settings.MaxAltitude;
            _altSlider.Value = h.OrderedAltitude;
            _altVal.Text = $"{h.OrderedAltitude:0} m";
        }
        _syncing = false;

        _btnRadar.AddThemeStyleboxOverride("normal", S.ButtonBox(S.Friendly, h.RadarEnabled));
        _btnFlir.AddThemeStyleboxOverride("normal", S.ButtonBox(S.Friendly, h.FlirEnabled));
        _btnSonar.AddThemeStyleboxOverride("normal", S.ButtonBox(S.RouteCyan, h.DippingSonarDeployed));
        _btnSonar.Disabled = h.State != HeloState.Airborne;

        var tr = GetSelectedTrack?.Invoke();
        _btnHellfire.Text = $"HELLFIRE ({h.HellfireReady}/{h.HellfireMax})";
        _btnHellfire.Disabled = h.State != HeloState.Airborne || h.HellfireReady <= 0 || tr == null;
        _btnMk54.Text = $"MK 54 ({h.Mk54Ready})";
        _btnMk54.Disabled = h.State != HeloState.Airborne || h.Mk54Ready <= 0;
        _btnDoorGun.Text = h.DoorGunAutoEngage ? $"M240D ON ({h.DoorGunRounds})" : "M240D HOLD";
        _btnDoorGun.AddThemeStyleboxOverride("normal", S.ButtonBox(S.Friendly, h.DoorGunAutoEngage));

        _alertLbl.Text = string.IsNullOrEmpty(h.LastAlert) ? $"Selected target: {(tr != null ? tr.Name : "None")}" : h.LastAlert;
    }

    // ---- True & Relative Wind Rose Canvas ----------------------------------------------------------------
    private sealed partial class WindRoseCanvas : Control
    {
        private readonly AircraftControlWindow _win;
        public WindRoseCanvas(AircraftControlWindow win) => _win = win;

        public override void _Draw()
        {
            Rect2 rect = new(Vector2.Zero, GetRect().Size);
            DrawRect(rect, new Color(0.020f, 0.036f, 0.055f, 0.96f), true);
            DrawRect(rect, S.Divider, false, 1f);

            if (_win.HostShip == null || _win.ActiveHelo == null) return;
            var wind = FlightDeckWind.Evaluate(_win.HostShip, _win.ActiveHelo.Settings);
            Font font = ThemeDB.FallbackFont;

            Vector2 c = new(rect.Size.X * 0.5f, rect.Size.Y * 0.41f);
            float r = Mathf.Min(rect.Size.X, rect.Size.Y * 0.72f) * 0.42f;

            // Outer compass ring & ticks
            DrawArc(c, r, 0f, Mathf.Tau, 48, new Color(S.Friendly.R, S.Friendly.G, S.Friendly.B, 0.35f), 1.4f, true);
            DrawArc(c, r * 0.55f, 0f, Mathf.Tau, 32, new Color(S.Friendly.R, S.Friendly.G, S.Friendly.B, 0.16f), 1f, true);

            // Safe recovery bow envelope wedge (±EnvelopeDeg around 12 o'clock / -PI/2)
            float envRad = Mathf.DegToRad(wind.EnvelopeDeg);
            var wedge = new List<Vector2> { c };
            for (int i = 0; i <= 16; i++)
            {
                float a = -Mathf.Pi * 0.5f - envRad + (2f * envRad * i / 16f);
                wedge.Add(c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r);
            }
            DrawColoredPolygon(wedge.ToArray(), new Color(S.HealthGood.R, S.HealthGood.G, S.HealthGood.B, 0.16f));
            DrawLine(c, wedge[1], new Color(S.HealthGood.R, S.HealthGood.G, S.HealthGood.B, 0.65f), 1.2f);
            DrawLine(c, wedge[^1], new Color(S.HealthGood.R, S.HealthGood.G, S.HealthGood.B, 0.65f), 1.2f);

            // Host ship bow-up silhouette in center
            Vector2[] hull =
            {
                c + new Vector2(0, -r * 0.42f),
                c + new Vector2(r * 0.12f, -r * 0.12f),
                c + new Vector2(r * 0.12f, r * 0.36f),
                c + new Vector2(-r * 0.12f, r * 0.36f),
                c + new Vector2(-r * 0.12f, -r * 0.12f),
            };
            DrawColoredPolygon(hull, new Color(S.Friendly.R, S.Friendly.G, S.Friendly.B, 0.35f));
            DrawPolyline(new[] { hull[0], hull[1], hull[2], hull[3], hull[4], hull[0] }, S.Friendly, 1.3f, true);
            DrawString(font, c + new Vector2(-12f, -r - 4f), "BOW", HorizontalAlignment.Left, -1, 9, S.TextMuted);

            // True Wind vector (cyan — angle relative to ship bow so user sees both in ship frame!)
            float trueOffBow = Mathf.PosMod(wind.TrueFromDeg - _win.HostShip.CurrentHeadingDeg + 180f, 360f) - 180f;
            DrawWindArrow(c, r * 0.94f, trueOffBow, S.Friendly, 2.0f, "T");

            // Relative Wind vector (emerald if safe, crimson if outside envelope!)
            Color relC = wind.InEnvelope ? S.HealthGood : S.Hostile;
            DrawWindArrow(c, r * 0.86f, wind.RelAngleOffBowDeg, relC, 2.8f, "R");

            // Bottom numeric legend (different colors for True vs Relative wind)
            float y1 = rect.Size.Y - 34f;
            float y2 = rect.Size.Y - 16f;
            DrawString(font, new Vector2(10f, y1), $"TRUE: {wind.TrueFromDeg:000}° · {wind.TrueSpeedKn:0} kn", HorizontalAlignment.Left, -1, 11, S.Friendly);
            DrawString(font, new Vector2(10f, y2), $"REL:  {wind.BowSideText} · {wind.RelSpeedKn:0} kn", HorizontalAlignment.Left, -1, 11, relC);
        }

        private void DrawWindArrow(Vector2 c, float radius, float offBowDeg, Color col, float width, string tag)
        {
            float a = -Mathf.Pi * 0.5f + Mathf.DegToRad(offBowDeg);
            Vector2 dirFrom = new(Mathf.Cos(a), Mathf.Sin(a));
            Vector2 outer = c + dirFrom * radius;
            Vector2 inner = c + dirFrom * (radius * 0.32f);
            DrawLine(outer, inner, col, width, true);
            // Arrowhead pointing INWARD (wind blowing FROM outer toward ship)
            Vector2 inward = -dirFrom;
            Vector2 perp = new(-inward.Y, inward.X);
            DrawLine(inner, inner - inward * 8f + perp * 4.5f, col, width, true);
            DrawLine(inner, inner - inward * 8f - perp * 4.5f, col, width, true);
            DrawString(ThemeDB.FallbackFont, outer + dirFrom * 6f - new Vector2(4f, -4f), tag, HorizontalAlignment.Left, -1, 10, col);
        }
    }
}
