using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using NavalWargame.Weapons.Strike;
using S = NavalWargame.Ui.Tactical.TacticalStyle;

namespace NavalWargame.Ui.Tactical;

/// <summary>
/// Top-right collapsible "Fire Mission ##" dropdown card (docked left of <see cref="OwnShipConsole"/>).
/// Allows the commander to review staged multi-ship fire missions, toggle Simultaneous Launch vs. Coordinated TOT,
/// cancel individual shooter orders (red × with confirmation popup), scrap an entire numbered fire mission
/// (top-left button with confirmation popup), collapse/expand with the ▲/▼ button, and execute all orders
/// in the selected Fire Mission with one click.
/// </summary>
public partial class FireMissionQueueCard : PanelContainer
{
    public const float CardWidth = 286f;

    public event Action<TotStrikePackage> MissionExecuted;

    private OptionButton _missionDropdown;
    private Button _btnScrap, _btnCollapse, _btnMode, _btnExecute;
    private Control _bodyBox;
    private VBoxContainer _ordersList;
    private Label _summaryLbl;
    private ConfirmationDialog _confirmDlg;

    private bool _collapsed;
    private bool _syncing;
    private int _selectedMissionNumber = -1;
    private Action _pendingConfirmAction;

    public override void _Ready()
    {
        CustomMinimumSize = new Vector2(CardWidth, 0);
        SetAnchorsPreset(LayoutPreset.TopRight);
        GrowHorizontal = GrowDirection.Begin;
        // Positioned cleanly to the left of OwnShipConsole (ConsoleWidth=340, margin=14 -> right edge at -364)
        OffsetRight = -(OwnShipConsole.ConsoleWidth + 24f);
        OffsetLeft = OffsetRight - CardWidth;
        OffsetTop = 14f;
        MouseFilter = MouseFilterEnum.Stop;
        AddThemeStyleboxOverride("panel", S.PanelBox(S.PanelBorder, S.PanelBg, 3, 8));

        var root = new VBoxContainer();
        root.AddThemeConstantOverride("separation", 6);
        AddChild(root);

        // ---- Top bar: [SCRAP] [Fire Mission ## ▼] [▲]
        var hdr = new HBoxContainer();
        hdr.AddThemeConstantOverride("separation", 4);

        _btnScrap = S.MakeButton("SCRAP", S.Hostile);
        _btnScrap.CustomMinimumSize = new Vector2(48, 24);
        _btnScrap.AddThemeFontSizeOverride("font_size", 10);
        _btnScrap.TooltipText = "Scrap this entire Fire Mission";
        _btnScrap.Pressed += PromptScrapMission;

        _missionDropdown = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(130, 24) };
        _missionDropdown.AddThemeFontSizeOverride("font_size", 11);
        _missionDropdown.ItemSelected += idx =>
        {
            if (_syncing) return;
            _selectedMissionNumber = (int)_missionDropdown.GetItemId((int)idx);
            RefreshBody();
        };

        _btnCollapse = S.MakeButton("▲", S.TextMuted);
        _btnCollapse.CustomMinimumSize = new Vector2(26, 24);
        _btnCollapse.TooltipText = "Collapse / expand Fire Mission card";
        _btnCollapse.Pressed += () =>
        {
            _collapsed = !_collapsed;
            _btnCollapse.Text = _collapsed ? "▼" : "▲";
            _bodyBox.Visible = !_collapsed;
        };

        hdr.AddChild(_btnScrap);
        hdr.AddChild(_missionDropdown);
        hdr.AddChild(_btnCollapse);
        root.AddChild(hdr);

        // ---- Collapsible Body
        var body = new VBoxContainer();
        body.AddThemeConstantOverride("separation", 5);
        body.AddChild(S.MakeDivider());

        var modeRow = new HBoxContainer();
        modeRow.AddThemeConstantOverride("separation", 6);
        _summaryLbl = S.MakeLabel("0 ORDERS", 10, S.TextMuted);
        _summaryLbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _btnMode = S.MakeButton("SIMULTANEOUS", S.RouteCyan);
        _btnMode.AddThemeFontSizeOverride("font_size", 9);
        _btnMode.TooltipText = "Toggle Simultaneous Launch vs Coordinated TOT arrival";
        _btnMode.Pressed += ToggleCoordinationMode;
        modeRow.AddChild(_summaryLbl);
        modeRow.AddChild(_btnMode);
        body.AddChild(modeRow);

        var scroll = new ScrollContainer { CustomMinimumSize = new Vector2(0, 0), SizeFlagsHorizontal = SizeFlags.ExpandFill };
        scroll.HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled;
        _ordersList = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _ordersList.AddThemeConstantOverride("separation", 4);
        scroll.AddChild(_ordersList);
        body.AddChild(scroll);

        _btnExecute = S.MakeButton("EXECUTE", S.HealthGood, primary: true);
        _btnExecute.CustomMinimumSize = new Vector2(0, 28);
        _btnExecute.Pressed += ExecuteSelectedMission;
        body.AddChild(_btnExecute);

        _bodyBox = body;
        root.AddChild(body);

        // ---- Confirmation Dialog for Cancel Order / Scrap Mission
        _confirmDlg = new ConfirmationDialog
        {
            Title = "Confirm Fire Mission Action",
            OkButtonText = "CONFIRM",
            CancelButtonText = "KEEP",
        };
        _confirmDlg.Confirmed += () =>
        {
            var act = _pendingConfirmAction;
            _pendingConfirmAction = null;
            act?.Invoke();
            Refresh();
        };
        AddChild(_confirmDlg);

        TotScheduler.Shared.PackageChanged += _ => Refresh();
        Visible = false;
    }

    public void SelectMission(int missionNumber)
    {
        _selectedMissionNumber = missionNumber;
        _collapsed = false;
        if (_btnCollapse != null) _btnCollapse.Text = "▲";
        if (_bodyBox != null) _bodyBox.Visible = true;
        Refresh();
    }

    public void Refresh()
    {
        var staged = TotScheduler.Shared.StagedPackages
            .Where(p => p.Orders.Any(o => o.State == ShooterOrderState.Pending))
            .ToList();

        Visible = staged.Count > 0;
        if (!Visible) return;

        _syncing = true;
        _missionDropdown.Clear();
        int selIdx = 0;
        for (int i = 0; i < staged.Count; i++)
        {
            var p = staged[i];
            int count = p.Orders.Count(o => o.State == ShooterOrderState.Pending);
            _missionDropdown.AddItem($"{p.MissionLabel} ({count})", p.MissionNumber);
            if (p.MissionNumber == _selectedMissionNumber) selIdx = i;
        }
        _missionDropdown.Select(selIdx);
        _selectedMissionNumber = (int)_missionDropdown.GetItemId(selIdx);
        _syncing = false;

        RefreshBody();
    }

    private TotStrikePackage CurrentPackage() =>
        TotScheduler.Shared.StagedPackages.FirstOrDefault(p => p.MissionNumber == _selectedMissionNumber);

    private void RefreshBody()
    {
        var pkg = CurrentPackage();
        if (pkg == null) { Visible = false; return; }

        pkg.ComputeSchedule(TotScheduler.Shared.Now);
        var pending = pkg.Orders.Where(o => o.State == ShooterOrderState.Pending).ToList();

        bool isTot = pkg.CoordinationMode == StrikeCoordinationMode.TimeOnTarget;
        _btnMode.Text = isTot ? "MODE: TOT" : "MODE: SIMULTANEOUS";
        _btnMode.AddThemeStyleboxOverride("normal", S.ButtonBox(isTot ? S.RouteCyan : S.Unknown, true));

        float totSec = pkg.TimeToTot(TotScheduler.Shared.Now);
        _summaryLbl.Text = isTot
            ? $"{pending.Count} ORDER{(pending.Count == 1 ? "" : "S")} · TOT T+{totSec:0}s"
            : $"{pending.Count} ORDER{(pending.Count == 1 ? "" : "S")} · SYNC LAUNCH";

        foreach (Node ch in _ordersList.GetChildren()) ch.QueueFree();

        foreach (var ord in pending)
        {
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 5);

            var cancelBtn = S.MakeButton("×", S.Hostile);
            cancelBtn.CustomMinimumSize = new Vector2(22, 22);
            cancelBtn.TooltipText = $"Cancel {ord.DisplayName}";
            var capturedOrd = ord;
            cancelBtn.Pressed += () => PromptCancelOrder(pkg, capturedOrd);

            string tgtName = pkg.EffectiveTrack(ord)?.Name ?? "BOL";
            string wpStr = ord.Waypoints.Count > 0 ? $" [{ord.Waypoints.Count} WP]" : "";
            string offStr = Mathf.Abs(ord.ArrivalOffsetSec) > 0.5f ? $" ({ord.ArrivalOffsetSec:+0;-0}s)" : "";
            string delayStr = isTot ? $" [L+{Mathf.Max((float)(ord.LaunchAtTime - TotScheduler.Shared.Now), 0f):0}s]" : "";
            var lbl = S.MakeLabel($"{ord.DisplayName}{wpStr} → {tgtName}{offStr}{delayStr}", 10, S.TextPrimary);
            lbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            lbl.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;

            row.AddChild(cancelBtn);
            row.AddChild(lbl);
            _ordersList.AddChild(row);
        }

        _btnExecute.Disabled = pending.Count == 0;
        _bodyBox.Visible = !_collapsed;
    }

    private void ToggleCoordinationMode()
    {
        var pkg = CurrentPackage();
        if (pkg == null) return;
        pkg.CoordinationMode = pkg.CoordinationMode == StrikeCoordinationMode.SimultaneousLaunch
            ? StrikeCoordinationMode.TimeOnTarget
            : StrikeCoordinationMode.SimultaneousLaunch;
        RefreshBody();
    }

    private void PromptCancelOrder(TotStrikePackage pkg, ShooterOrder ord)
    {
        _confirmDlg.Title = $"Cancel Order ({pkg.MissionLabel})";
        _confirmDlg.DialogText = $"Remove {ord.DisplayName} from {pkg.MissionLabel}?";
        _pendingConfirmAction = () =>
        {
            TotScheduler.Shared.CancelOrder(pkg, ord);
            if (!pkg.Orders.Any(o => o.State == ShooterOrderState.Pending))
                TotScheduler.Shared.ScrapPackage(pkg);
        };
        _confirmDlg.PopupCentered();
    }

    private void PromptScrapMission()
    {
        var pkg = CurrentPackage();
        if (pkg == null) return;
        _confirmDlg.Title = $"Scrap {pkg.MissionLabel}";
        _confirmDlg.DialogText = $"Cancel and scrap all pending orders in {pkg.MissionLabel}?";
        _pendingConfirmAction = () => TotScheduler.Shared.ScrapPackage(pkg);
        _confirmDlg.PopupCentered();
    }

    private void ExecuteSelectedMission()
    {
        var pkg = CurrentPackage();
        if (pkg == null) return;
        if (TotScheduler.Shared.ExecutePackage(pkg))
        {
            UiSfx.PlayMoveConfirm(this);
            MissionExecuted?.Invoke(pkg);
            Refresh();
        }
    }
}
