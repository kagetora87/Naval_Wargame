using System;
using System.Collections.Generic;
using Godot;
using NavalWargame.World.Missions;
using S = NavalWargame.Ui.Tactical.TacticalStyle;

namespace NavalWargame.Ui.Missions;

/// <summary>
/// Live CIC Flash Traffic banner (<c>ui/missions/FlashTrafficBanner.cs</c>).
/// Displays compact top-center military flash-message toasts
/// (<c>FLASH // SATINT: 2x HOUBEI DETECTED EXITING NORTH HARBOUR</c>) with severity
/// color coding (<see cref="FlashSeverity.Info"/> cyan, <see cref="FlashSeverity.Warning"/> amber,
/// <see cref="FlashSeverity.Flash"/> red), click-to-acknowledge, and a collapsible log history drawer.
/// Automatically subscribes to <see cref="MissionDirector.Current"/>.
/// </summary>
public partial class FlashTrafficBanner : Control
{
    private const int MaxHistory = 40;
    private const float ToastWidth = 680f;

    private MissionDirector _hookedDirector;
    private readonly List<MissionDirector.FlashTrafficMessage> _history = new();

    private PanelContainer _toastPanel;
    private ColorRect _accentStripe;
    private Label _severityPill;
    private Label _messageLabel;
    private Label _timeLabel;
    private Button _logToggleBtn;
    private Button _ackBtn;

    private PanelContainer _historyPanel;
    private VBoxContainer _historyList;
    private Button _miniLogBtn;

    public MissionDirector.FlashTrafficMessage CurrentMessage { get; private set; }
    public IReadOnlyList<MissionDirector.FlashTrafficMessage> History => _history;
    public bool IsToastVisible => _toastPanel != null && _toastPanel.Visible;
    public bool IsHistoryOpen => _historyPanel != null && _historyPanel.Visible;

    public event Action<MissionDirector.FlashTrafficMessage> MessageDisplayed;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        ZIndex = 40;
        MouseFilter = MouseFilterEnum.Ignore;
        ProcessMode = ProcessModeEnum.Always;

        BuildUi();
        RefreshDirectorHook();
    }

    public override void _ExitTree()
    {
        UnhookDirector();
    }

    public override void _Process(double delta)
    {
        RefreshDirectorHook();
    }

    private void BuildUi()
    {
        var anchorBox = new VBoxContainer
        {
            Name = "FlashTrafficRoot",
            MouseFilter = MouseFilterEnum.Ignore,
        };
        anchorBox.AnchorLeft = 0.5f;
        anchorBox.AnchorRight = 0.5f;
        anchorBox.AnchorTop = 0f;
        anchorBox.AnchorBottom = 0f;
        anchorBox.OffsetLeft = -ToastWidth * 0.5f;
        anchorBox.OffsetRight = ToastWidth * 0.5f;
        anchorBox.OffsetTop = 66f;
        anchorBox.OffsetBottom = 340f;
        anchorBox.AddThemeConstantOverride("separation", 6);
        AddChild(anchorBox);

        // Main active toast
        _toastPanel = new PanelContainer
        {
            Name = "FlashToastPanel",
            Visible = false,
            CustomMinimumSize = new Vector2(ToastWidth, 44f),
            MouseFilter = MouseFilterEnum.Stop,
        };
        _toastPanel.AddThemeStyleboxOverride("panel", MakeToastStyle(S.Friendly));
        _toastPanel.GuiInput += OnToastGuiInput;
        anchorBox.AddChild(_toastPanel);

        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 10);
        _toastPanel.AddChild(row);

        _accentStripe = new ColorRect
        {
            CustomMinimumSize = new Vector2(4f, 28f),
            Color = S.Friendly,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        row.AddChild(_accentStripe);

        _severityPill = S.MakeLabel("INFO", 11, S.Friendly);
        _severityPill.CustomMinimumSize = new Vector2(62f, 0f);
        _severityPill.VerticalAlignment = VerticalAlignment.Center;
        row.AddChild(_severityPill);

        _messageLabel = S.MakeLabel("", 12, S.TextPrimary);
        _messageLabel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _messageLabel.VerticalAlignment = VerticalAlignment.Center;
        _messageLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        row.AddChild(_messageLabel);

        _timeLabel = S.MakeLabel("T+00:00", 10, S.TextMuted);
        _timeLabel.VerticalAlignment = VerticalAlignment.Center;
        row.AddChild(_timeLabel);

        _logToggleBtn = S.MakeButton("LOG (0)", S.TextMuted);
        _logToggleBtn.CustomMinimumSize = new Vector2(68f, 24f);
        _logToggleBtn.Pressed += () => SetHistoryOpen(!IsHistoryOpen);
        row.AddChild(_logToggleBtn);

        _ackBtn = S.MakeButton("ACK", S.Friendly);
        _ackBtn.CustomMinimumSize = new Vector2(46f, 24f);
        _ackBtn.Pressed += AcknowledgeCurrent;
        row.AddChild(_ackBtn);

        // Compact floating pill when toast is dismissed but history exists
        var miniRow = new HBoxContainer
        {
            Alignment = BoxContainer.AlignmentMode.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        anchorBox.AddChild(miniRow);

        _miniLogBtn = S.MakeButton("CIC LOG (0)", S.TextMuted);
        _miniLogBtn.Name = "CicMiniLogBtn";
        _miniLogBtn.Visible = false;
        _miniLogBtn.CustomMinimumSize = new Vector2(108f, 22f);
        _miniLogBtn.Pressed += () => SetHistoryOpen(!IsHistoryOpen);
        miniRow.AddChild(_miniLogBtn);

        // Collapsible log history drawer
        _historyPanel = new PanelContainer
        {
            Name = "FlashHistoryPanel",
            Visible = false,
            CustomMinimumSize = new Vector2(ToastWidth, 0f),
            MouseFilter = MouseFilterEnum.Stop,
        };
        _historyPanel.AddThemeStyleboxOverride("panel", S.PanelBox(S.PanelBorder, null, 4, 8));
        anchorBox.AddChild(_historyPanel);

        var hVbox = new VBoxContainer();
        hVbox.AddThemeConstantOverride("separation", 4);
        _historyPanel.AddChild(hVbox);

        var hHeader = new HBoxContainer();
        hVbox.AddChild(hHeader);
        var hTitle = S.MakeLabel("CIC FLASH TRAFFIC LOG", 11, S.Friendly);
        hTitle.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        hHeader.AddChild(hTitle);

        var closeLogBtn = S.MakeButton("HIDE", S.TextMuted);
        closeLogBtn.CustomMinimumSize = new Vector2(48f, 20f);
        closeLogBtn.Pressed += () => SetHistoryOpen(false);
        hHeader.AddChild(closeLogBtn);

        hVbox.AddChild(S.MakeDivider());

        var scroll = new ScrollContainer
        {
            CustomMinimumSize = new Vector2(0f, 150f),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        hVbox.AddChild(scroll);

        _historyList = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        _historyList.AddThemeConstantOverride("separation", 4);
        scroll.AddChild(_historyList);
    }

    private void OnToastGuiInput(InputEvent @event)
    {
        if (@event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
            AcknowledgeCurrent();
    }

    /// <summary>Explicitly binds this banner to a <see cref="MissionDirector"/> instance.</summary>
    public void BindDirector(MissionDirector director)
    {
        if (ReferenceEquals(_hookedDirector, director)) return;
        UnhookDirector();
        _hookedDirector = director;
        if (_hookedDirector != null && IsInstanceValid(_hookedDirector))
            _hookedDirector.FlashTrafficReceived += OnDirectorFlashReceived;
    }

    private void RefreshDirectorHook()
    {
        var cur = MissionDirector.Current;
        if (!ReferenceEquals(cur, _hookedDirector))
            BindDirector(cur);
    }

    private void UnhookDirector()
    {
        if (_hookedDirector != null && IsInstanceValid(_hookedDirector))
            _hookedDirector.FlashTrafficReceived -= OnDirectorFlashReceived;
        _hookedDirector = null;
    }

    private void OnDirectorFlashReceived(MissionDirector.FlashTrafficMessage msg)
    {
        if (msg == null) return;
        PushMessage(msg);
    }

    /// <summary>Displays a live CIC Flash Traffic message and appends it to the history log.</summary>
    public void PushMessage(
        string headline,
        string body,
        FlashSeverity severity = FlashSeverity.Info,
        double simTimeSec = -1.0,
        string eventId = "")
    {
        double t = simTimeSec >= 0.0
            ? simTimeSec
            : (_hookedDirector != null && IsInstanceValid(_hookedDirector) ? _hookedDirector.SimClockSec : 0.0);

        PushMessage(new MissionDirector.FlashTrafficMessage
        {
            TimeSec = t,
            Headline = headline ?? "",
            Body = body ?? "",
            Severity = severity,
            EventId = eventId ?? "",
        });
    }

    /// <summary>Displays a <see cref="MissionDirector.FlashTrafficMessage"/> toast and records it in history.</summary>
    public void PushMessage(MissionDirector.FlashTrafficMessage msg)
    {
        if (msg == null) return;
        CurrentMessage = msg;
        _history.Insert(0, msg);
        if (_history.Count > MaxHistory)
            _history.RemoveAt(_history.Count - 1);

        if (_toastPanel != null)
        {
            Color col = SeverityColor(msg.Severity);
            string tag = SeverityTag(msg.Severity);
            _toastPanel.AddThemeStyleboxOverride("panel", MakeToastStyle(col));
            _accentStripe.Color = col;
            _severityPill.Text = tag;
            _severityPill.AddThemeColorOverride("font_color", col);
            _messageLabel.Text = FormatTrafficLine(msg);
            _timeLabel.Text = FormatSimTime(msg.TimeSec);
            _toastPanel.Visible = true;
            _miniLogBtn.Visible = false;
            UpdateCounters();
            RebuildHistoryList();
        }

        MessageDisplayed?.Invoke(msg);
    }

    /// <summary>Acknowledges and dismisses the current active toast (keeping the message in history).</summary>
    public void AcknowledgeCurrent()
    {
        if (_toastPanel != null) _toastPanel.Visible = false;
        if (_miniLogBtn != null) _miniLogBtn.Visible = _history.Count > 0;
    }

    /// <summary>Opens or closes the collapsible CIC Flash Traffic history log.</summary>
    public void SetHistoryOpen(bool open)
    {
        if (_historyPanel != null)
            _historyPanel.Visible = open && _history.Count > 0;
    }

    /// <summary>Clears active toast and history log.</summary>
    public void ClearHistory()
    {
        CurrentMessage = null;
        _history.Clear();
        if (_toastPanel != null) _toastPanel.Visible = false;
        if (_historyPanel != null) _historyPanel.Visible = false;
        if (_miniLogBtn != null) _miniLogBtn.Visible = false;
        UpdateCounters();
        RebuildHistoryList();
    }

    private void UpdateCounters()
    {
        if (_logToggleBtn != null) _logToggleBtn.Text = $"LOG ({_history.Count})";
        if (_miniLogBtn != null) _miniLogBtn.Text = $"CIC LOG ({_history.Count})";
    }

    private void RebuildHistoryList()
    {
        if (_historyList == null) return;
        foreach (Node child in _historyList.GetChildren())
            child.QueueFree();

        for (int i = 0; i < _history.Count; i++)
        {
            var m = _history[i];
            Color col = SeverityColor(m.Severity);
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 8);
            _historyList.AddChild(row);

            var tLbl = S.MakeLabel(FormatSimTime(m.TimeSec), 10, S.TextMuted);
            tLbl.CustomMinimumSize = new Vector2(54f, 0f);
            row.AddChild(tLbl);

            var sevLbl = S.MakeLabel(SeverityTag(m.Severity), 10, col);
            sevLbl.CustomMinimumSize = new Vector2(56f, 0f);
            row.AddChild(sevLbl);

            var txt = S.MakeLabel(FormatTrafficLine(m), 11, S.TextPrimary);
            txt.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            txt.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            row.AddChild(txt);
        }
    }

    public static string FormatTrafficLine(MissionDirector.FlashTrafficMessage msg)
    {
        if (msg == null) return "";
        string sev = SeverityTag(msg.Severity);
        string head = (msg.Headline ?? "").Trim();
        string body = (msg.Body ?? "").Trim();
        if (!string.IsNullOrEmpty(head) && !string.IsNullOrEmpty(body))
            return $"{sev} // {head}: {body}";
        if (!string.IsNullOrEmpty(head))
            return $"{sev} // {head}";
        return $"{sev} // {body}";
    }

    private static string SeverityTag(FlashSeverity sev) => sev switch
    {
        FlashSeverity.Flash => "FLASH",
        FlashSeverity.Warning => "WARNING",
        _ => "INFO",
    };

    private static Color SeverityColor(FlashSeverity sev) => sev switch
    {
        FlashSeverity.Flash => S.Hostile,
        FlashSeverity.Warning => S.Unknown,
        _ => S.Friendly,
    };

    private static string FormatSimTime(double sec)
    {
        int total = Math.Max(0, (int)Math.Floor(sec));
        int mins = total / 60;
        int rem = total % 60;
        return $"T+{mins:00}:{rem:00}";
    }

    private static StyleBoxFlat MakeToastStyle(Color accent)
    {
        return new StyleBoxFlat
        {
            BgColor = new Color(0.055f, 0.082f, 0.115f, 0.94f),
            BorderColor = accent with { A = 0.85f },
            BorderWidthLeft = 2,
            BorderWidthTop = 2,
            BorderWidthRight = 2,
            BorderWidthBottom = 2,
            CornerRadiusTopLeft = 4,
            CornerRadiusTopRight = 4,
            CornerRadiusBottomLeft = 4,
            CornerRadiusBottomRight = 4,
            ContentMarginLeft = 10,
            ContentMarginRight = 10,
            ContentMarginTop = 7,
            ContentMarginBottom = 7,
        };
    }
}
