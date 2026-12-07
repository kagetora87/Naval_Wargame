using System;
using System.Collections.Generic;
using Godot;
using NavalWargame.Dev.Analysis;
using NavalWargame.World;
using NavalWargame.World.Campaign;
using NavalWargame.World.Missions;
using NavalWargame.World.Scenarios;
using S = NavalWargame.Ui.Tactical.TacticalStyle;

namespace NavalWargame.Ui.Missions;

/// <summary>
/// Optional collapsible White-Cell Instructor Inject Drawer (<c>ui/missions/InstructorInjectDrawer.cs</c>).
/// Available in <see cref="CampaignMode.RealisticTraining"/> or when <see cref="InstructorMode"/> is enabled.
/// Lists all authored <see cref="MissionTriggerKind.ManualInstructorInject"/> events from the active
/// <see cref="MissionDirector"/> and provides quick controls to transmit custom CIC Flash Traffic,
/// shift live weather/sea state, or spawn a surprise threat wave during a training exercise.
/// </summary>
public partial class InstructorInjectDrawer : PanelContainer
{
    private const float DrawerWidth = 320f;

    public bool InstructorMode { get; set; }
    public FlashTrafficBanner FlashBanner { get; set; }
    public Camera3D Camera { get; set; }

    /// <summary>True when White-Cell Instructor tools should be available to the user.</summary>
    public bool IsAvailable => InstructorMode || CampaignRules.Load().Mode == CampaignMode.RealisticTraining;

    private VBoxContainer _injectList;
    private Label _emptyInjectLabel;
    private LineEdit _headlineEdit;
    private LineEdit _bodyEdit;
    private FlashSeverity _selectedSeverity = FlashSeverity.Warning;
    private Button _btnSevInfo;
    private Button _btnSevWarn;
    private Button _btnSevFlash;
    private HSlider _windSlider;
    private Label _windValueLabel;
    private Label _statusLabel;

    private double _refreshTimer;
    private int _threatCounter;

    public event Action Closed;

    public override void _Ready()
    {
        Name = string.IsNullOrEmpty(Name) ? "InstructorInjectDrawer" : Name;
        ProcessMode = ProcessModeEnum.Always;
        MouseFilter = MouseFilterEnum.Stop;

        AnchorLeft = 1f;
        AnchorRight = 1f;
        AnchorTop = 0f;
        AnchorBottom = 0f;
        OffsetLeft = -(DrawerWidth + 14f);
        OffsetRight = -14f;
        OffsetTop = 50f;
        OffsetBottom = 560f;
        CustomMinimumSize = new Vector2(DrawerWidth, 420f);

        AddThemeStyleboxOverride("panel", S.PanelBox(S.Unknown, null, 4, 10));
        BuildUi();
        RefreshInjects();
    }

    public override void _Process(double delta)
    {
        if (!Visible) return;
        _refreshTimer += delta;
        if (_refreshTimer >= 0.75)
        {
            _refreshTimer = 0.0;
            RefreshInjects();
        }
    }

    private void BuildUi()
    {
        var root = new VBoxContainer();
        root.AddThemeConstantOverride("separation", 6);
        AddChild(root);

        // Header
        var header = new HBoxContainer();
        root.AddChild(header);

        var title = S.MakeLabel("WHITE-CELL INSTRUCTOR", 12, S.Unknown);
        title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        header.AddChild(title);

        var closeBtn = S.MakeButton("×", S.TextMuted);
        closeBtn.CustomMinimumSize = new Vector2(24f, 22f);
        closeBtn.Pressed += () =>
        {
            Visible = false;
            Closed?.Invoke();
        };
        header.AddChild(closeBtn);

        root.AddChild(S.MakeDivider());

        // 1. Scripted ManualInstructorInject events
        root.AddChild(S.MakeLabel("SCRIPTED INJECTS", 10, S.TextMuted));

        var injectScroll = new ScrollContainer
        {
            CustomMinimumSize = new Vector2(0f, 104f),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        root.AddChild(injectScroll);

        _injectList = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _injectList.AddThemeConstantOverride("separation", 4);
        injectScroll.AddChild(_injectList);

        _emptyInjectLabel = S.MakeLabel("No ManualInstructorInject events in active mission.", 10, S.TextMuted);
        _emptyInjectLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _injectList.AddChild(_emptyInjectLabel);

        root.AddChild(S.MakeDivider());

        // 2. Quick Flash Traffic
        root.AddChild(S.MakeLabel("LIVE CIC FLASH TRAFFIC", 10, S.TextMuted));

        var sevRow = new HBoxContainer();
        sevRow.AddThemeConstantOverride("separation", 4);
        root.AddChild(sevRow);

        _btnSevInfo = S.MakeButton("INFO", S.Friendly);
        _btnSevInfo.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _btnSevInfo.Pressed += () => SetSeverity(FlashSeverity.Info);
        sevRow.AddChild(_btnSevInfo);

        _btnSevWarn = S.MakeButton("WARNING", S.Unknown);
        _btnSevWarn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _btnSevWarn.Pressed += () => SetSeverity(FlashSeverity.Warning);
        sevRow.AddChild(_btnSevWarn);

        _btnSevFlash = S.MakeButton("FLASH", S.Hostile);
        _btnSevFlash.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _btnSevFlash.Pressed += () => SetSeverity(FlashSeverity.Flash);
        sevRow.AddChild(_btnSevFlash);

        _headlineEdit = new LineEdit
        {
            PlaceholderText = "Headline (e.g. SATINT)",
            Text = "WHITE-CELL",
            CustomMinimumSize = new Vector2(0f, 24f),
        };
        _headlineEdit.AddThemeFontSizeOverride("font_size", 11);
        root.AddChild(_headlineEdit);

        _bodyEdit = new LineEdit
        {
            PlaceholderText = "Message body...",
            Text = "UNIDENTIFIED SURFACE GROUP CLOSING FROM NORTH",
            CustomMinimumSize = new Vector2(0f, 24f),
        };
        _bodyEdit.AddThemeFontSizeOverride("font_size", 11);
        root.AddChild(_bodyEdit);

        var sendBtn = S.MakeButton("TRANSMIT FLASH TRAFFIC", S.Friendly);
        sendBtn.CustomMinimumSize = new Vector2(0f, 26f);
        sendBtn.Pressed += () => SendQuickFlash(_headlineEdit.Text, _bodyEdit.Text, _selectedSeverity);
        root.AddChild(sendBtn);

        root.AddChild(S.MakeDivider());

        // 3. Weather / Sea State shift
        root.AddChild(S.MakeLabel("LIVE WEATHER / SEA STATE", 10, S.TextMuted));

        var wxRow = new HBoxContainer();
        wxRow.AddThemeConstantOverride("separation", 4);
        root.AddChild(wxRow);

        string[] presets = { "CLEAR", "HAZE", "FOG", "RAIN", "STORM" };
        foreach (string p in presets)
        {
            string key = p.ToLowerInvariant();
            var b = S.MakeButton(p, S.RouteCyan);
            b.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            b.CustomMinimumSize = new Vector2(0f, 22f);
            b.Pressed += () => ApplyWeatherPreset(key, (float)_windSlider.Value);
            wxRow.AddChild(b);
        }

        var windRow = new HBoxContainer();
        windRow.AddThemeConstantOverride("separation", 6);
        root.AddChild(windRow);

        windRow.AddChild(S.MakeLabel("WIND", 10, S.TextMuted));
        _windSlider = new HSlider
        {
            MinValue = 4.0,
            MaxValue = 32.0,
            Step = 1.0,
            Value = Wind.Speed,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        _windSlider.ValueChanged += v =>
        {
            _windValueLabel.Text = $"{v:0} m/s";
        };
        windRow.AddChild(_windSlider);

        _windValueLabel = S.MakeLabel($"{_windSlider.Value:0} m/s", 10, S.TextPrimary);
        _windValueLabel.CustomMinimumSize = new Vector2(44f, 0f);
        windRow.AddChild(_windValueLabel);

        root.AddChild(S.MakeDivider());

        // 4. Surprise Threat Spawn
        root.AddChild(S.MakeLabel("SPAWN SURPRISE THREAT (RED)", 10, S.Hostile));

        var threatRow = new HBoxContainer();
        threatRow.AddThemeConstantOverride("separation", 4);
        root.AddChild(threatRow);

        var bHoubei = S.MakeButton("2x HOUBEI", S.Hostile);
        bHoubei.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        bHoubei.Pressed += () => SpawnSurpriseThreat("houbei");
        threatRow.AddChild(bHoubei);

        var bH6 = S.MakeButton("H-6 RAID", S.Hostile);
        bH6.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        bH6.Pressed += () => SpawnSurpriseThreat("h6");
        threatRow.AddChild(bH6);

        var bSub = S.MakeButton("SSN-774", S.Hostile);
        bSub.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        bSub.Pressed += () => SpawnSurpriseThreat("ssn774");
        threatRow.AddChild(bSub);

        _statusLabel = S.MakeLabel("Ready — White-Cell live injects active.", 10, S.TextMuted);
        _statusLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        root.AddChild(_statusLabel);

        SetSeverity(FlashSeverity.Warning);
    }

    private void SetSeverity(FlashSeverity sev)
    {
        _selectedSeverity = sev;
        StyleToggle(_btnSevInfo, sev == FlashSeverity.Info, S.Friendly);
        StyleToggle(_btnSevWarn, sev == FlashSeverity.Warning, S.Unknown);
        StyleToggle(_btnSevFlash, sev == FlashSeverity.Flash, S.Hostile);
    }

    private static void StyleToggle(Button btn, bool active, Color accent)
    {
        if (btn == null) return;
        btn.AddThemeStyleboxOverride("normal", S.ButtonBox(active ? accent : S.PanelBorder, active));
    }

    /// <summary>Rebuilds the scripted <see cref="MissionTriggerKind.ManualInstructorInject"/> list.</summary>
    public void RefreshInjects()
    {
        if (_injectList == null) return;
        foreach (Node child in _injectList.GetChildren())
        {
            if (child == _emptyInjectLabel) continue;
            child.QueueFree();
        }

        var director = MissionDirector.Current;
        int count = 0;
        if (director != null && IsInstanceValid(director))
        {
            for (int i = 0; i < director.Events.Count; i++)
            {
                var ev = director.Events[i];
                if (ev?.Trigger == null || ev.Trigger.Kind != MissionTriggerKind.ManualInstructorInject)
                    continue;
                count++;
                string id = ev.Id;
                int fired = director.GetEventFireCount(id);

                var row = new HBoxContainer();
                row.AddThemeConstantOverride("separation", 6);
                _injectList.AddChild(row);

                var lbl = S.MakeLabel($"{(string.IsNullOrWhiteSpace(ev.Name) ? ev.Id : ev.Name)} ({fired})", 11, S.TextPrimary);
                lbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                lbl.ClipText = true;
                row.AddChild(lbl);

                var fireBtn = S.MakeButton("FIRE", S.Unknown);
                fireBtn.CustomMinimumSize = new Vector2(52f, 22f);
                fireBtn.Pressed += () => FireInject(id);
                row.AddChild(fireBtn);
            }
        }

        _emptyInjectLabel.Visible = count == 0;
    }

    /// <summary>Fires a scripted <see cref="MissionTriggerKind.ManualInstructorInject"/> event by ID.</summary>
    public bool FireInject(string eventId)
    {
        var director = MissionDirector.Current;
        if (director == null || !IsInstanceValid(director))
        {
            SetStatus("No active MissionDirector to fire inject.");
            return false;
        }
        bool ok = director.FireManualInject(eventId, ignoreConditions: true, force: true);
        SetStatus(ok ? $"Fired inject '{eventId}'." : $"Inject '{eventId}' could not fire.");
        RefreshInjects();
        return ok;
    }

    /// <summary>Transmits an ad-hoc White-Cell Flash Traffic message immediately.</summary>
    public void SendQuickFlash(string headline, string body, FlashSeverity severity)
    {
        string h = string.IsNullOrWhiteSpace(headline) ? "WHITE-CELL" : headline.Trim();
        string b = string.IsNullOrWhiteSpace(body) ? "LIVE INJECT RECEIVED" : body.Trim();
        double t = MissionDirector.Current != null && IsInstanceValid(MissionDirector.Current)
            ? MissionDirector.Current.SimClockSec
            : 0.0;

        FlashBanner?.PushMessage(h, b, severity, t, "instructor_inject");
        AarRecorder.Current?.RecordEvent(AarEventKind.FlashTraffic, $"{severity}: {h} — {b}", Vector3.Zero, -1, true);
        SetStatus($"Transmitted [{severity.ToString().ToUpperInvariant()}] {h}");
    }

    /// <summary>Shifts live weather preset and optional wind speed.</summary>
    public void ApplyWeatherPreset(string presetKey, float windSpeedMs = -1f)
    {
        var cur = Conditions.Settings;
        var next = ReferenceEquals(cur, ConditionsSettings.Load())
            ? (ConditionsSettings)cur.Duplicate()
            : cur;

        string path = presetKey?.ToLowerInvariant() switch
        {
            "clear" => "res://world/weather/clear.tres",
            "haze" => "res://world/weather/haze.tres",
            "fog" => "res://world/weather/fog.tres",
            "rain" => "res://world/weather/rain.tres",
            "storm" => "res://world/weather/storm.tres",
            _ => "",
        };

        if (!string.IsNullOrEmpty(path) && ResourceLoader.Exists(path))
            next.WeatherFile = path;
        if (windSpeedMs >= 0f)
        {
            Wind.Speed = Mathf.Clamp(windSpeedMs, 2f, 35f);
            next.SeaStateFromWind = true;
        }

        Conditions.Use(next);
        SetStatus($"Weather shifted to {(presetKey ?? "custom").ToUpperInvariant()} (wind {Wind.Speed:0} m/s).");
    }

    /// <summary>Spawns a live Red surprise threat wave into the active world.</summary>
    public int SpawnSurpriseThreat(string presetKey, Vector3? worldPos = null)
    {
        var director = MissionDirector.Current;
        Node world = director?.SpawnWorld ?? director?.Runtime ?? GetTree()?.CurrentScene;
        if (world == null || !IsInstanceValid(world))
        {
            SetStatus("Cannot spawn threat: no active world.");
            return 0;
        }

        Vector3 basePos = worldPos ?? ResolveThreatSpawnPosition();
        _threatCounter++;
        var specs = new List<UnitSpawnSpec>();
        switch ((presetKey ?? "houbei").ToLowerInvariant())
        {
            case "h6":
                specs.Add(new UnitSpawnSpec
                {
                    Callsign = $"WC-H6-{_threatCounter}",
                    ClassId = "h6",
                    Side = 1,
                    Position = new Vec3Spec(basePos.X, 4500f, basePos.Z),
                    HeadingDeg = 180f,
                    SpeedKn = 420f,
                });
                break;
            case "ssn774":
                specs.Add(new UnitSpawnSpec
                {
                    Callsign = $"WC-SUB-{_threatCounter}",
                    ClassId = "ssn774",
                    Side = 1,
                    Position = new Vec3Spec(basePos.X, 0f, basePos.Z),
                    HeadingDeg = 180f,
                    SpeedKn = 12f,
                });
                break;
            default:
                specs.Add(new UnitSpawnSpec
                {
                    Callsign = $"WC-HOUBEI-{_threatCounter}A",
                    ClassId = "houbei",
                    Side = 1,
                    Position = new Vec3Spec(basePos.X - 180f, 0f, basePos.Z),
                    HeadingDeg = 180f,
                    SpeedKn = 28f,
                });
                specs.Add(new UnitSpawnSpec
                {
                    Callsign = $"WC-HOUBEI-{_threatCounter}B",
                    ClassId = "houbei",
                    Side = 1,
                    Position = new Vec3Spec(basePos.X + 180f, 0f, basePos.Z),
                    HeadingDeg = 180f,
                    SpeedKn = 28f,
                });
                break;
        }

        var spawned = ScenarioLoader.SpawnUnitWave(specs, world, director?.Runtime);
        if (director != null && IsInstanceValid(director))
        {
            for (int i = 0; i < spawned.Count; i++)
                director.RegisterTrackedUnit(spawned[i]);
        }

        SetStatus($"Spawned {spawned.Count}x {(presetKey ?? "houbei").ToUpperInvariant()} at ({basePos.X:0}, {basePos.Z:0}).");
        return spawned.Count;
    }

    private Vector3 ResolveThreatSpawnPosition()
    {
        if (Camera != null && IsInstanceValid(Camera))
        {
            Vector3 fwd = -Camera.GlobalBasis.Z;
            fwd.Y = 0f;
            if (fwd.LengthSquared() < 0.001f) fwd = Vector3.Forward;
            else fwd = fwd.Normalized();
            Vector3 p = Camera.GlobalPosition + fwd * 3000f;
            return new Vector3(p.X, 0f, p.Z);
        }
        return new Vector3(3200f, 0f, -2400f);
    }

    private void SetStatus(string msg)
    {
        if (_statusLabel != null) _statusLabel.Text = msg;
    }
}
