using System;
using Godot;
using NavalWargame.Dev.Analysis;
using NavalWargame.Ui.Tactical;
using S = NavalWargame.Ui.Tactical.TacticalStyle;

namespace NavalWargame.Ui.Theater;

/// <summary>
/// Bottom-center After-Action Review (AAR) timeline playback bar:
///   - Loads any <see cref="AarRecorder"/> JSON file (or attaches to live <see cref="AarRecorder.Current"/>)
///   - Play / Pause, playback speed (1x / 5x / 15x), and frame timeline scrubber
///   - Discrete event jump markers (<c>FIRST DETECT</c>, <c>LAUNCH</c>, <c>HIT</c>, <c>SUNK</c>)
///   - One-click <c>CIC VIEW</c> / <c>GOD VIEW</c> toggle
/// </summary>
public partial class AarReplayBar : PanelContainer
{
    public const float BarWidth = 720f;

    public AarReplayData Replay { get; private set; }
    public int CurrentFrameIndex { get; private set; }
    public bool IsPlaying { get; private set; }
    public bool GodView { get; private set; }
    public float PlaybackSpeed { get; private set; } = 1f;

    public AarReplayData.AarFrame CurrentFrame =>
        Replay != null && Replay.Frames.Count > 0 && CurrentFrameIndex >= 0 && CurrentFrameIndex < Replay.Frames.Count
            ? Replay.Frames[CurrentFrameIndex]
            : null;

    public event Action<AarReplayData.AarFrame, bool> FrameChanged;

    private Label _statusLbl, _timeLbl;
    private Button _btnPlay, _btnSpeed, _btnViewToggle;
    private HSlider _scrubber;
    private bool _syncingSlider;
    private double _playAccum;

    public override void _Ready()
    {
        CustomMinimumSize = new Vector2(BarWidth, 0);
        SetAnchorsPreset(LayoutPreset.CenterBottom);
        GrowHorizontal = GrowDirection.Both;
        GrowVertical = GrowDirection.Begin;
        OffsetLeft = -BarWidth * 0.5f;
        OffsetRight = BarWidth * 0.5f;
        OffsetBottom = -34f;
        MouseFilter = MouseFilterEnum.Stop;
        AddThemeStyleboxOverride("panel", S.PanelBox(S.PanelBorder, S.PanelBgDeep, 3, 10));

        var root = new VBoxContainer();
        root.AddThemeConstantOverride("separation", 5);
        AddChild(root);

        // Row 1: Header + CIC/GOD View toggle + close
        var hdr = new HBoxContainer();
        hdr.AddThemeConstantOverride("separation", 8);
        var title = S.MakeHeading("AAR REPLAY", 14, S.TextPrimary, bold: true);
        _statusLbl = S.MakeMonoLabel("No replay loaded", 11, S.TextMuted);
        _statusLbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;

        _btnViewToggle = S.MakeSemanticButton("CIC VIEW", S.ButtonKind.Active);
        _btnViewToggle.CustomMinimumSize = new Vector2(96, 24);
        _btnViewToggle.Pressed += ToggleViewMode;

        var btnLoadLive = S.MakeNeutralButton("LIVE SNAP");
        btnLoadLive.CustomMinimumSize = new Vector2(82, 24);
        btnLoadLive.Pressed += LoadFromLiveRecorder;

        var btnClose = S.MakeNeutralButton("×");
        btnClose.CustomMinimumSize = new Vector2(24, 24);
        btnClose.Pressed += () => { IsPlaying = false; Visible = false; };

        hdr.AddChild(title);
        hdr.AddChild(_statusLbl);
        hdr.AddChild(_btnViewToggle);
        hdr.AddChild(btnLoadLive);
        hdr.AddChild(btnClose);
        S.MakeDraggable(this, hdr);
        root.AddChild(hdr);

        // Row 2: Transport + Scrubber
        var trans = new HBoxContainer();
        trans.AddThemeConstantOverride("separation", 6);
        _btnPlay = S.MakeButton("PLAY", S.HealthGood);
        _btnPlay.CustomMinimumSize = new Vector2(58, 24);
        _btnPlay.Pressed += TogglePlay;

        _btnSpeed = S.MakeButton("1x", S.TextPrimary);
        _btnSpeed.CustomMinimumSize = new Vector2(42, 24);
        _btnSpeed.Pressed += CycleSpeed;

        _scrubber = new HSlider
        {
            MinValue = 0,
            MaxValue = 1,
            Step = 1,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            FocusMode = FocusModeEnum.None,
        };
        _scrubber.ValueChanged += OnScrubChanged;

        _timeLbl = S.MakeLabel("00:00 / 00:00", 11, S.TextPrimary);
        _timeLbl.CustomMinimumSize = new Vector2(92, 0);
        _timeLbl.HorizontalAlignment = HorizontalAlignment.Right;

        trans.AddChild(_btnPlay);
        trans.AddChild(_btnSpeed);
        trans.AddChild(_scrubber);
        trans.AddChild(_timeLbl);
        root.AddChild(trans);

        // Row 3: Event jump markers
        var evRow = new HBoxContainer();
        evRow.AddThemeConstantOverride("separation", 6);
        evRow.AddChild(S.MakeLabel("JUMP:", 10, S.TextMuted));
        AddJumpButton(evRow, "FIRST DETECT", AarEventKind.FirstDetected, S.Friendly);
        AddJumpButton(evRow, "LAUNCH", AarEventKind.WeaponLaunched, S.Unknown);
        AddJumpButton(evRow, "HIT", AarEventKind.WeaponHit, S.HealthWarn);
        AddJumpButton(evRow, "SUNK", AarEventKind.ShipSunk, S.Hostile);
        root.AddChild(evRow);

        Visible = false;
    }

    private void AddJumpButton(HBoxContainer parent, string label, AarEventKind kind, Color accent)
    {
        var b = S.MakeButton(label, accent);
        b.CustomMinimumSize = new Vector2(0, 22);
        b.Pressed += () => JumpToEvent(kind);
        parent.AddChild(b);
    }

    public bool LoadFile(string path)
    {
        if (string.IsNullOrEmpty(path) || !FileAccess.FileExists(path)) return false;
        using var f = FileAccess.Open(path, FileAccess.ModeFlags.Read);
        if (f == null) return false;
        LoadData(AarReplayData.FromJson(f.GetAsText()));
        return true;
    }

    public void LoadFromLiveRecorder()
    {
        if (AarRecorder.Current != null)
        {
            AarRecorder.Current.CaptureFrameNow();
            LoadData(AarRecorder.Current.Data);
        }
        else
        {
            _statusLbl.Text = "No active AarRecorder in scene";
        }
    }

    public void LoadData(AarReplayData data)
    {
        Replay = data;
        IsPlaying = false;
        CurrentFrameIndex = 0;
        _playAccum = 0.0;

        int maxIdx = Replay != null && Replay.Frames.Count > 0 ? Replay.Frames.Count - 1 : 0;
        _syncingSlider = true;
        _scrubber.MaxValue = Math.Max(maxIdx, 1);
        _scrubber.Value = 0;
        _syncingSlider = false;

        _statusLbl.Text = Replay != null
            ? $"{Replay.ScenarioName} · {Replay.Frames.Count} frames · {Replay.Events.Count} events"
            : "No replay loaded";
        UpdateTimeLabel();
        FrameChanged?.Invoke(CurrentFrame, GodView);
    }

    public void ToggleViewMode()
    {
        GodView = !GodView;
        _btnViewToggle.Text = GodView ? "GOD VIEW" : "CIC VIEW";
        _btnViewToggle.AddThemeStyleboxOverride("normal", S.ButtonBox(GodView ? S.Unknown : S.Friendly, true));
        FrameChanged?.Invoke(CurrentFrame, GodView);
    }

    private void TogglePlay()
    {
        if (Replay == null || Replay.Frames.Count <= 1) return;
        IsPlaying = !IsPlaying;
        _btnPlay.Text = IsPlaying ? "PAUSE" : "PLAY";
    }

    private void CycleSpeed()
    {
        PlaybackSpeed = PlaybackSpeed < 4f ? 5f : PlaybackSpeed < 12f ? 15f : 1f;
        _btnSpeed.Text = $"{PlaybackSpeed:0}x";
    }

    private void OnScrubChanged(double val)
    {
        if (_syncingSlider || Replay == null || Replay.Frames.Count == 0) return;
        CurrentFrameIndex = Mathf.Clamp((int)Math.Round(val), 0, Replay.Frames.Count - 1);
        UpdateTimeLabel();
        FrameChanged?.Invoke(CurrentFrame, GodView);
    }

    public bool JumpToEvent(AarEventKind kind)
    {
        if (Replay == null || Replay.Frames.Count == 0 || Replay.Events.Count == 0) return false;
        double curT = CurrentFrame?.TimeSec ?? -1.0;

        // Find next event of this kind after current time, wrapping to first
        AarReplayData.AarEvent chosen = null;
        foreach (var ev in Replay.Events)
        {
            if (ev.Kind != kind) continue;
            if (chosen == null) chosen = ev;
            if (ev.TimeSec > curT + 0.05) { chosen = ev; break; }
        }
        if (chosen == null) return false;

        int bestIdx = 0;
        double bestDiff = double.MaxValue;
        for (int i = 0; i < Replay.Frames.Count; i++)
        {
            double d = Math.Abs(Replay.Frames[i].TimeSec - chosen.TimeSec);
            if (d < bestDiff) { bestDiff = d; bestIdx = i; }
        }
        CurrentFrameIndex = bestIdx;
        _syncingSlider = true;
        _scrubber.Value = bestIdx;
        _syncingSlider = false;
        _statusLbl.Text = $"[{kind}] {chosen.Summary}";
        UpdateTimeLabel();
        FrameChanged?.Invoke(CurrentFrame, GodView);
        return true;
    }

    public override void _Process(double delta)
    {
        if (!Visible || !IsPlaying || Replay == null || Replay.Frames.Count <= 1) return;
        float stepSec = Mathf.Max(Replay.SampleIntervalSec, 0.25f);
        _playAccum += delta * PlaybackSpeed;
        while (_playAccum >= stepSec)
        {
            _playAccum -= stepSec;
            if (CurrentFrameIndex < Replay.Frames.Count - 1)
            {
                CurrentFrameIndex++;
                _syncingSlider = true;
                _scrubber.Value = CurrentFrameIndex;
                _syncingSlider = false;
                UpdateTimeLabel();
                FrameChanged?.Invoke(CurrentFrame, GodView);
            }
            else
            {
                IsPlaying = false;
                _btnPlay.Text = "PLAY";
                break;
            }
        }
    }

    private void UpdateTimeLabel()
    {
        if (Replay == null || Replay.Frames.Count == 0)
        {
            _timeLbl.Text = "00:00 / 00:00";
            return;
        }
        int cur = Mathf.RoundToInt((float)(CurrentFrame?.TimeSec ?? 0.0));
        int tot = Mathf.RoundToInt((float)Replay.Frames[^1].TimeSec);
        _timeLbl.Text = $"{cur / 60:D2}:{cur % 60:D2} / {tot / 60:D2}:{tot % 60:D2}";
    }
}
