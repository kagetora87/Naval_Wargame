using System;
using System.Collections.Generic;
using Godot;
using NavalWargame.Ships;
using NavalWargame.Ships.Readiness;
using NavalWargame.Ships.Vision;
using P = NavalWargame.Ui.Readiness.PestoUiStyle;
using S = NavalWargame.Ui.Tactical.TacticalStyle;

namespace NavalWargame.Ui.Readiness;

/// <summary>
/// Non-intrusive tactical notification stack for friendly PESTO / CASREP events:
///   - NEW CASREP (Cat 2/3/4) with readiness delta
///   - PARTS DELIVERED (UNREP / Pier logistics handoff)
///   - CASREP CLOSED (ship's force restoration complete)
/// Clicking a card opens the CASREP Management Window focused on that casualty.
/// </summary>
public partial class CasrepNotificationFeed : VBoxContainer
{
    public event Action<Ship, CasrepRecord> NoticeClicked;

    private const float ToastDurationSec = 7.5f;
    private const int MaxVisibleToasts = 4;

    private sealed class ToastEntry
    {
        public PanelContainer Panel;
        public float TimeRemaining;
    }

    private readonly List<ToastEntry> _toasts = new();

    public override void _Ready()
    {
        SetAnchorsPreset(LayoutPreset.TopLeft);
        OffsetLeft = 14f;
        OffsetTop = 104f;
        CustomMinimumSize = new Vector2(330f, 0f);
        MouseFilter = MouseFilterEnum.Ignore;
        AddThemeConstantOverride("separation", 6);
        PestoEvents.NoticeRaised += OnNoticeRaised;
    }

    public override void _ExitTree()
    {
        PestoEvents.NoticeRaised -= OnNoticeRaised;
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        for (int i = _toasts.Count - 1; i >= 0; i--)
        {
            _toasts[i].TimeRemaining -= dt;
            if (_toasts[i].TimeRemaining <= 0f)
            {
                if (IsInstanceValid(_toasts[i].Panel))
                    _toasts[i].Panel.QueueFree();
                _toasts.RemoveAt(i);
            }
        }
    }

    private void OnNoticeRaised(PestoNotice notice)
    {
        if (!PestoRules.Load().Enabled) return;
        int playerSide = VisionRules.Load().PlayerSide;
        if (notice.Ship != null && notice.Ship.Side != playerSide) return;

        while (_toasts.Count >= MaxVisibleToasts)
        {
            var oldest = _toasts[0];
            if (IsInstanceValid(oldest.Panel)) oldest.Panel.QueueFree();
            _toasts.RemoveAt(0);
        }

        Color accent = notice.Kind switch
        {
            PestoNoticeKind.NewCasrep => notice.Casrep != null ? P.ColorFor(notice.Casrep.Category) : P.RatingC3,
            PestoNoticeKind.PartsDelivered => S.CommandCyan,
            _ => P.RatingC1,
        };

        string eyebrow = notice.Kind switch
        {
            PestoNoticeKind.NewCasrep => $"▲  NEW CASREP — {(notice.Casrep?.Category.Code() ?? "CAT 2")}",
            PestoNoticeKind.PartsDelivered => "◆  PARTS DELIVERED",
            _ => "✓  CASREP CLOSED",
        };

        var card = new PanelContainer
        {
            CustomMinimumSize = new Vector2(330f, 0f),
            MouseFilter = MouseFilterEnum.Stop,
        };
        card.AddThemeStyleboxOverride("panel", P.CardBox(accent with { A = 0.8f }, S.PanelBgDeep, 10, 7));

        var col = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        col.AddThemeConstantOverride("separation", 2);

        var top = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        var tag = S.MakeMonoLabel(eyebrow, 10, accent, medium: true);
        tag.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        var ts = S.MakeMonoLabel(notice.Timestamp ?? "", 9, S.TextMuted);
        top.AddChild(tag);
        top.AddChild(ts);
        col.AddChild(top);

        var head = S.MakeLabel(notice.Headline, 12, S.TextPrimary);
        head.MouseFilter = MouseFilterEnum.Ignore;
        col.AddChild(head);

        var det = S.MakeMonoLabel(notice.Detail, 10, S.TextMuted);
        det.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        det.MouseFilter = MouseFilterEnum.Ignore;
        col.AddChild(det);

        card.AddChild(col);
        card.GuiInput += ev =>
        {
            if (ev is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Left)
                NoticeClicked?.Invoke(notice.Ship, notice.Casrep);
        };

        AddChild(card);
        _toasts.Add(new ToastEntry { Panel = card, TimeRemaining = ToastDurationSec });
    }
}
