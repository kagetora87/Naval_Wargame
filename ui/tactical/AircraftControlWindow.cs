using System;
using System.Collections.Generic;
using Godot;
using NavalWargame.Aircraft;
using NavalWargame.Sensors.Radar;
using NavalWargame.Sensors.Sonar;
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
    public const float WinWidth = 540f;
    public const float WinHeight = 425f;

    public Func<RadarTrack> GetSelectedTrack;
    public event Action Closed;
    public event Action<Helicopter> SelectHeloRequested;
    public event Action<SonobuoyPattern, SonobuoyType, bool> SonobuoyPlacementRequested;

    public Ship HostShip { get; private set; }
    public Helicopter ActiveHelo { get; private set; }
    public IFlightDeckController ActiveDeck { get; private set; }
    public string ActiveTypeTag { get; private set; } = "MH-60R";
    private object _activeDeckKey;

    private Label _titleLbl, _statusLbl, _fuelLbl, _paxLbl, _windWarnLbl, _alertLbl, _buoyLbl;
    private OptionButton _heloOpt;
    private Button _btnRollOut, _btnLaunch, _btnRecover, _btnShutdown, _btnSelectHelo;
    private Button _btnBuoyType, _btnBuoyDepth, _btnBuoySingle, _btnBuoyBarrier, _btnBuoyBox;
    private SonobuoyType _buoyType = SonobuoyType.Difar;
    private bool _buoyDeep = true;
    private WindRoseCanvas _windCanvas;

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
        AddThemeStyleboxOverride("panel", S.PanelBox(S.PanelBorder, S.PanelBgDeep, 3, 10));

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
            if (ActiveDeck != null)
            {
                var items = ActiveDeck.GetEmbarkedAircraft();
                if ((int)idx >= 0 && (int)idx < items.Count)
                {
                    _activeDeckKey = items[(int)idx].Key;
                    ActiveHelo = items[(int)idx].Helo;
                }
            }
            else if (HostShip != null && (int)idx >= 0 && (int)idx < HostShip.EmbarkedHelos.Count)
            {
                ActiveHelo = HostShip.EmbarkedHelos[(int)idx];
            }
            Refresh();
        };
        var close = S.MakeButton("×", S.TextMuted);
        close.CustomMinimumSize = new Vector2(26, 22);
        close.Pressed += Close;
        hdr.AddChild(_titleLbl);
        hdr.AddChild(_heloOpt);
        hdr.AddChild(close);
        S.MakeDraggable(this, hdr);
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
        _btnRollOut.Pressed += () =>
        {
            if (ActiveDeck != null) ActiveDeck.OrderRollOutOrPrep(_activeDeckKey);
            else ActiveHelo?.OrderRollOutAndPrep();
            UiSfx.PlayMoveConfirm(this);
            Refresh();
        };
        _btnLaunch = S.MakeButton("LAUNCH", S.HealthGood, primary: true);
        _btnLaunch.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _btnLaunch.Pressed += () =>
        {
            if (ActiveDeck != null) ActiveDeck.OrderLaunch(_activeDeckKey);
            else ActiveHelo?.OrderLaunch();
            UiSfx.PlayMoveConfirm(this);
            Refresh();
        };
        deckRow1.AddChild(_btnRollOut);
        deckRow1.AddChild(_btnLaunch);
        rightCol.AddChild(deckRow1);

        var deckRow2 = new HBoxContainer();
        deckRow2.AddThemeConstantOverride("separation", 5);
        _btnRecover = S.MakeButton("RECOVER", S.Unknown);
        _btnRecover.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _btnRecover.Pressed += () =>
        {
            if (ActiveDeck != null) ActiveDeck.OrderRecover(_activeDeckKey);
            else ActiveHelo?.OrderRecover();
            UiSfx.PlayMoveConfirm(this);
            Refresh();
        };
        _btnShutdown = S.MakeButton("SHUTDOWN & STOW", S.TextMuted);
        _btnShutdown.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _btnShutdown.Pressed += () =>
        {
            if (ActiveDeck != null) ActiveDeck.OrderShutdownOrRepair(_activeDeckKey);
            else ActiveHelo?.OrderShutdownAndStow();
            UiSfx.PlayMoveConfirm(this);
            Refresh();
        };
        deckRow2.AddChild(_btnRecover);
        deckRow2.AddChild(_btnShutdown);
        rightCol.AddChild(deckRow2);

        rightCol.AddChild(S.MakeDivider());
        var bHdr = new HBoxContainer();
        var bTit = S.MakeLabel("SONOBUOYS", 10, S.RouteCyan);
        bTit.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _buoyLbl = S.MakeLabel("25 LEFT", 10, S.Friendly);
        bHdr.AddChild(bTit);
        bHdr.AddChild(_buoyLbl);
        rightCol.AddChild(bHdr);

        var bCfg = new HBoxContainer();
        bCfg.AddThemeConstantOverride("separation", 4);
        _btnBuoyType = S.MakeButton("DIFAR", S.RouteCyan);
        _btnBuoyType.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _btnBuoyType.AddThemeFontSizeOverride("font_size", 10);
        _btnBuoyType.Pressed += () => { _buoyType = _buoyType == SonobuoyType.Difar ? SonobuoyType.Dicass : SonobuoyType.Difar; Refresh(); };
        _btnBuoyDepth = S.MakeButton("DEEP", S.Friendly);
        _btnBuoyDepth.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _btnBuoyDepth.AddThemeFontSizeOverride("font_size", 10);
        _btnBuoyDepth.Pressed += () => { _buoyDeep = !_buoyDeep; Refresh(); };
        bCfg.AddChild(_btnBuoyType);
        bCfg.AddChild(_btnBuoyDepth);
        rightCol.AddChild(bCfg);

        var bDrop = new HBoxContainer();
        bDrop.AddThemeConstantOverride("separation", 3);
        _btnBuoySingle = S.MakeButton("SINGLE", S.RouteCyan);
        _btnBuoyBarrier = S.MakeButton("BARRIER (3)", S.RouteCyan);
        _btnBuoyBox = S.MakeButton("BOX (4)", S.RouteCyan);
        _btnBuoySingle.SizeFlagsHorizontal = _btnBuoyBarrier.SizeFlagsHorizontal = _btnBuoyBox.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _btnBuoySingle.AddThemeFontSizeOverride("font_size", 10);
        _btnBuoyBarrier.AddThemeFontSizeOverride("font_size", 10);
        _btnBuoyBox.AddThemeFontSizeOverride("font_size", 10);
        _btnBuoySingle.Pressed += () => SonobuoyPlacementRequested?.Invoke(SonobuoyPattern.Single, _buoyType, _buoyDeep);
        _btnBuoyBarrier.Pressed += () => SonobuoyPlacementRequested?.Invoke(SonobuoyPattern.BarrierLine, _buoyType, _buoyDeep);
        _btnBuoyBox.Pressed += () => SonobuoyPlacementRequested?.Invoke(SonobuoyPattern.Box4, _buoyType, _buoyDeep);
        bDrop.AddChild(_btnBuoySingle);
        bDrop.AddChild(_btnBuoyBarrier);
        bDrop.AddChild(_btnBuoyBox);
        rightCol.AddChild(bDrop);

        rightCol.AddChild(S.MakeDivider());
        _btnSelectHelo = S.MakeButton("SELECT HELICOPTER (FLIGHT / WEAPONS)", S.RouteCyan, primary: true);
        _btnSelectHelo.Pressed += () => { if (ActiveHelo != null) SelectHeloRequested?.Invoke(ActiveHelo); };
        rightCol.AddChild(_btnSelectHelo);

        var note = S.MakeLabel("Flight speed, altitude, sensors & weapons are on the aircraft unit card.", 10, S.TextDim);
        note.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        rightCol.AddChild(note);

        root.AddChild(S.MakeDivider());
        _alertLbl = S.MakeLabel("Ready.", 10, S.TextMuted);
        _alertLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        root.AddChild(_alertLbl);

        Visible = false;
    }

    public void OpenForShip(Ship host, Helicopter preferred = null)
    {
        if (host == null || !IsInstanceValid(host)) { Close(); return; }
        ActiveDeck = FlightDeckLocator.FindOn(host);
        if (ActiveDeck == null && host.EmbarkedHelos.Count == 0) { Close(); return; }
        HostShip = host;
        _heloOpt.Clear();
        int sel = 0;

        if (ActiveDeck != null)
        {
            var items = ActiveDeck.GetEmbarkedAircraft();
            if (items.Count == 0) { Close(); return; }
            _activeDeckKey = items[0].Key;
            ActiveHelo = items[0].Helo;
            for (int i = 0; i < items.Count; i++)
            {
                _heloOpt.AddItem(items[i].Label);
                if (preferred != null && items[i].Helo == preferred)
                {
                    sel = i;
                    _activeDeckKey = items[i].Key;
                    ActiveHelo = items[i].Helo;
                }
            }
        }
        else
        {
            _activeDeckKey = null;
            ActiveHelo = preferred ?? host.EmbarkedHelos[0];
            for (int i = 0; i < host.EmbarkedHelos.Count; i++)
            {
                _heloOpt.AddItem(host.EmbarkedHelos[i].Name);
                if (host.EmbarkedHelos[i] == ActiveHelo) sel = i;
            }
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
        if (HostShip == null || !IsInstanceValid(HostShip) || (ActiveDeck == null && (ActiveHelo == null || !IsInstanceValid(ActiveHelo))))
        {
            Close();
            return;
        }
        Refresh();
        _windCanvas.QueueRedraw();
    }

    private void Refresh()
    {
        if (HostShip == null) return;
        _titleLbl.Text = $"AIRCRAFT CONTROL · {HostShip.Name.ToString().ToUpper()}";

        if (ActiveDeck != null)
        {
            var items = ActiveDeck.GetEmbarkedAircraft();
            if (items.Count == 0) return;
            FlightDeckAircraftInfo cur = items[0];
            foreach (var it in items)
                if (Equals(it.Key, _activeDeckKey)) { cur = it; break; }
            ActiveHelo = cur.Helo;
            ActiveTypeTag = cur.TypeTag;

            _statusLbl.Text = cur.StatusText;
            _statusLbl.AddThemeColorOverride("font_color", cur.IsDamaged ? S.Hostile : cur.IsAirborne ? S.HealthGood : S.RouteCyan);
            _fuelLbl.Text = cur.FuelText;
            _paxLbl.Text = cur.CrewOrLoadoutText;

            var deckWind = FlightDeckWind.EvaluateForPlatform(HostShip, cur.TypeTag, cur.Helo?.Settings);
            if (deckWind.InEnvelope)
            {
                _windWarnLbl.Text = $"SAFE {cur.TypeTag} ENVELOPE (±{deckWind.EnvelopeDeg:0}° · {deckWind.MinWodKn:0}–{deckWind.MaxRelKn:0} kn WOD)";
                _windWarnLbl.AddThemeColorOverride("font_color", S.HealthGood);
            }
            else if (deckWind.HeadwindKn < deckWind.MinWodKn && Mathf.Abs(deckWind.RelAngleOffBowDeg) <= deckWind.EnvelopeDeg)
            {
                _windWarnLbl.Text = $"⚠ LOW WOD: {deckWind.HeadwindKn:0} kn < {deckWind.MinWodKn:0} kn MIN ({cur.TypeTag})\nINCREASE SHIP SPEED INTO WIND!";
                _windWarnLbl.AddThemeColorOverride("font_color", S.Hostile);
            }
            else
            {
                _windWarnLbl.Text = $"⚠ DANGER: REL WIND {deckWind.BowSideText} ({deckWind.RelSpeedKn:0} kn)\nOUTSIDE {cur.TypeTag} ±{deckWind.EnvelopeDeg:0}° ({deckWind.MinWodKn:0}–{deckWind.MaxRelKn:0} kn)!";
                _windWarnLbl.AddThemeColorOverride("font_color", S.Hostile);
            }

            _btnRollOut.Disabled = !cur.CanRollOut;
            _btnLaunch.Disabled = !cur.CanLaunch;
            _btnRecover.Disabled = !cur.CanRecover;
            _btnRecover.AddThemeStyleboxOverride("normal", S.ButtonBox(deckWind.InEnvelope ? S.Friendly : S.Hostile, !deckWind.InEnvelope && cur.CanRecover));
            _btnShutdown.Disabled = !cur.CanShutdownOrRepair;
            _btnShutdown.Text = cur.IsDamaged
                ? (cur.StatusText.Contains("HANGAR", System.StringComparison.OrdinalIgnoreCase) ? "COMPLETE REPAIR" : "SHUTDOWN & REPAIR")
                : "SHUTDOWN & STOW";

            bool hasBuoys = cur.Helo != null && cur.Helo.IsAirborne && !cur.Helo.Crashed && cur.Helo.SonobuoysRemaining > 0;
            _buoyLbl.Text = cur.Helo != null ? $"{cur.Helo.SonobuoysRemaining} LEFT" : "N/A";
            _buoyLbl.AddThemeColorOverride("font_color", cur.Helo != null ? S.Friendly : S.TextMuted);
            _btnBuoySingle.Disabled = _btnBuoyBarrier.Disabled = _btnBuoyBox.Disabled = !hasBuoys;
            if (_btnSelectHelo != null) _btnSelectHelo.Disabled = cur.Helo == null;
            string deckAlert = ActiveDeck.LastAlert;
            _alertLbl.Text = string.IsNullOrEmpty(deckAlert) ? "Flight deck ready." : deckAlert;
            bool isWarn = !string.IsNullOrEmpty(deckAlert) && (deckAlert.Contains("WAVE", System.StringComparison.OrdinalIgnoreCase) || deckAlert.Contains("DANGER", System.StringComparison.OrdinalIgnoreCase) || deckAlert.Contains("HELD", System.StringComparison.OrdinalIgnoreCase) || deckAlert.Contains("HARD", System.StringComparison.OrdinalIgnoreCase) || deckAlert.Contains("DAMAGE", System.StringComparison.OrdinalIgnoreCase));
            _alertLbl.AddThemeColorOverride("font_color", isWarn ? S.CautionAmber : S.TextMuted);
            return;
        }

        if (ActiveHelo == null) return;
        ActiveTypeTag = "MH-60R";
        _btnShutdown.Text = "SHUTDOWN & STOW";
        var h = ActiveHelo;
        _statusLbl.Text = h.MissionStatus;
        _statusLbl.AddThemeColorOverride("font_color", h.Crashed || h.RecoveryWindDanger ? S.Hostile : h.State == HeloState.OnDeckReady ? S.HealthGood : S.RouteCyan);
        _fuelLbl.Text = h.FuelReadout;
        _paxLbl.Text = $"{h.Settings.CrewCount} CREW · {h.Passengers} PAX";

        var wind = FlightDeckWind.Evaluate(HostShip, h.Settings);
        if (wind.InEnvelope)
        {
            _windWarnLbl.Text = $"SAFE RECOVERY ENVELOPE (±{wind.EnvelopeDeg:0}° · {wind.MinWodKn:0}–{wind.MaxRelKn:0} kn WOD)";
            _windWarnLbl.AddThemeColorOverride("font_color", S.HealthGood);
        }
        else if (wind.HeadwindKn < wind.MinWodKn && Mathf.Abs(wind.RelAngleOffBowDeg) <= wind.EnvelopeDeg)
        {
            _windWarnLbl.Text = $"⚠ LOW WOD: {wind.HeadwindKn:0} kn < {wind.MinWodKn:0} kn MIN\nINCREASE SHIP SPEED INTO WIND!";
            _windWarnLbl.AddThemeColorOverride("font_color", S.Hostile);
        }
        else
        {
            _windWarnLbl.Text = $"⚠ DANGER: REL WIND {wind.BowSideText} ({wind.RelSpeedKn:0} kn)\nOUTSIDE ±{wind.EnvelopeDeg:0}° ({wind.MinWodKn:0}–{wind.MaxRelKn:0} kn) — CRASH RISK!";
            _windWarnLbl.AddThemeColorOverride("font_color", S.Hostile);
        }

        _btnRollOut.Disabled = h.State != HeloState.InHangar;
        _btnLaunch.Disabled = h.State is not (HeloState.OnDeckReady or HeloState.OnDeckHot);
        _btnRecover.Disabled = h.State != HeloState.Airborne;
        _btnRecover.AddThemeStyleboxOverride("normal", S.ButtonBox(wind.InEnvelope ? S.Friendly : S.Hostile, !wind.InEnvelope && h.State == HeloState.Airborne));
        _btnShutdown.Disabled = h.State is not (HeloState.OnDeckHot or HeloState.OnDeckReady);

        _buoyLbl.Text = $"{h.SonobuoysRemaining} LEFT";
        _buoyLbl.AddThemeColorOverride("font_color", h.SonobuoysRemaining > 0 ? S.HealthGood : S.Hostile);
        _btnBuoyType.Text = _buoyType == SonobuoyType.Difar ? "DIFAR" : "DICASS";
        _btnBuoyType.AddThemeStyleboxOverride("normal", S.ButtonBox(_buoyType == SonobuoyType.Difar ? S.RouteCyan : S.Unknown, true));
        _btnBuoyDepth.Text = _buoyDeep ? "DEEP" : "SHALLOW";
        bool canDrop = h.IsAirborne && !h.Crashed && h.SonobuoysRemaining > 0;
        _btnBuoySingle.Disabled = _btnBuoyBarrier.Disabled = _btnBuoyBox.Disabled = !canDrop;

        _alertLbl.Text = string.IsNullOrEmpty(h.LastAlert) ? "Flight deck ready." : h.LastAlert;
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

            if (_win.HostShip == null) return;
            var wind = FlightDeckWind.EvaluateForPlatform(_win.HostShip, _win.ActiveTypeTag, _win.ActiveHelo?.Settings);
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
