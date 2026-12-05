using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using NavalWargame.Ships;
using NavalWargame.Ships.Orders;
using S = NavalWargame.Ui.Tactical.TacticalStyle;

namespace NavalWargame.Ui.Tactical;

/// <summary>
/// Pop-up Screen Commander tactical plotting window opened from <see cref="MassOrdersPanel"/>.
/// Features:
///   - Live top-down plot of all selected ships relative to formation center &amp; course.
///   - Direct drag-and-drop of any ship icon to a new station location.
///   - Create Formation mode: left-click to place station spots, right-click to remove, name &amp; save to library.
///   - Click any placed formation spot to open a dropdown menu right at the mouse cursor to assign a ship.
///   - Load Empty: loads any built-in or custom formation's empty spots alongside current ship positions
///     for drag-and-drop or dropdown assignment.
///   - Execute Orders: ships make best speed (speeding up or slowing down while turning) to their assigned stations
///     with automatic inter-ship collision avoidance.
/// </summary>
public partial class ScreenCommanderWindow : PanelContainer
{
    public const float WinWidth = 740f;
    public const float WinHeight = 580f;

    public event Action Closed;
    public event Action OrdersExecuted;

    private readonly List<Ship> _ships = new();
    private FormationGroup _group;
    private Vector3 _plotAnchor;
    private float _plotCourseDeg;
    private float _viewRadiusM = 2200f;

    // Staged station slots (local X = starboard m, Y = forward m) and ship assignments
    private readonly List<Vector2> _slots = new();
    private readonly Dictionary<int, Ship> _slotAssign = new();
    private readonly Dictionary<Ship, Vector2> _directOffsets = new();

    private bool _createMode;
    private int _popupSlotIndex = -1;

    private Label _headerInfo, _statusLbl;
    private OptionButton _formOpt;
    private LineEdit _nameEdit;
    private Button _btnCreate, _btnSetForm, _btnLoadEmpty, _btnClearSlots, _btnExecute;
    private HBoxContainer _createBar;
    private PlotCanvas _canvas;
    private PopupMenu _assignMenu;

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
        AddThemeStyleboxOverride("panel", S.PanelBox(S.RouteCyan, S.PanelBgDeep, 6, 10));

        var root = new VBoxContainer();
        root.AddThemeConstantOverride("separation", 6);
        AddChild(root);

        // ---- Header
        var hdr = new HBoxContainer();
        hdr.AddThemeConstantOverride("separation", 8);
        var title = S.MakeLabel("SCREEN COMMANDER · FORMATION PLOT", 14, S.RouteCyan);
        title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _headerInfo = S.MakeLabel("COURSE 000° UP · 2.2 km", 11, S.TextMuted);
        var btnZoomIn = S.MakeButton("+", S.Friendly);
        btnZoomIn.CustomMinimumSize = new Vector2(26, 22);
        btnZoomIn.Pressed += () => { _viewRadiusM = Mathf.Clamp(_viewRadiusM * 0.78f, 700f, 8000f); _canvas.QueueRedraw(); RefreshHeader(); };
        var btnZoomOut = S.MakeButton("−", S.Friendly);
        btnZoomOut.CustomMinimumSize = new Vector2(26, 22);
        btnZoomOut.Pressed += () => { _viewRadiusM = Mathf.Clamp(_viewRadiusM * 1.28f, 700f, 8000f); _canvas.QueueRedraw(); RefreshHeader(); };
        var btnClose = S.MakeButton("×", S.TextMuted);
        btnClose.CustomMinimumSize = new Vector2(26, 22);
        btnClose.Pressed += Close;
        hdr.AddChild(title);
        hdr.AddChild(_headerInfo);
        hdr.AddChild(btnZoomIn);
        hdr.AddChild(btnZoomOut);
        hdr.AddChild(btnClose);
        S.MakeDraggable(this, hdr);
        root.AddChild(hdr);

        root.AddChild(S.MakeDivider());

        // ---- Toolbar row (Formation dropdown, Load Empty, Create Formation, Clear)
        var tb = new HBoxContainer();
        tb.AddThemeConstantOverride("separation", 6);
        tb.AddChild(S.MakeLabel("Formation:", 11, S.TextMuted));
        _formOpt = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill, FocusMode = FocusModeEnum.None };
        _formOpt.AddThemeFontSizeOverride("font_size", 11);
        _formOpt.ItemSelected += _ => UiSfx.PlayClick(this);
        _btnLoadEmpty = S.MakeButton("LOAD EMPTY", S.Friendly);
        _btnLoadEmpty.Pressed += LoadSelectedFormationEmpty;
        _btnCreate = S.MakeButton("CREATE FORMATION", S.RouteCyan);
        _btnCreate.Pressed += ToggleCreateMode;
        _btnClearSlots = S.MakeButton("CLEAR SPOTS", S.TextMuted);
        _btnClearSlots.Pressed += () =>
        {
            _slots.Clear();
            _slotAssign.Clear();
            _canvas.QueueRedraw();
            SetStatus("Cleared formation spots. Drag ships directly or click CREATE FORMATION / LOAD EMPTY.");
        };
        tb.AddChild(_formOpt);
        tb.AddChild(_btnLoadEmpty);
        tb.AddChild(_btnCreate);
        tb.AddChild(_btnClearSlots);
        root.AddChild(tb);

        // ---- Create Formation sub-bar (visible only while creating a formation)
        _createBar = new HBoxContainer { Visible = false };
        _createBar.AddThemeConstantOverride("separation", 6);
        _createBar.AddChild(S.MakeLabel("Name:", 11, S.RouteCyan));
        _nameEdit = new LineEdit
        {
            PlaceholderText = "Custom Screen Name",
            Text = "Custom Screen",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        _nameEdit.AddThemeFontSizeOverride("font_size", 11);
        _btnSetForm = S.MakeButton("SET FORMATION", S.HealthGood, primary: true);
        _btnSetForm.Pressed += FinishCreateFormation;
        _createBar.AddChild(_nameEdit);
        _createBar.AddChild(_btnSetForm);
        root.AddChild(_createBar);

        // ---- Interactive Tactical Plot Canvas
        _canvas = new PlotCanvas(this)
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(680, 390),
            ClipContents = true,
        };
        root.AddChild(_canvas);

        // ---- Bottom bar: status + Reset + Execute Orders
        var bot = new HBoxContainer();
        bot.AddThemeConstantOverride("separation", 8);
        _statusLbl = S.MakeLabel("Drag ships to new stations, or load/create a formation.", 11, S.TextMuted);
        _statusLbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _statusLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        var btnReset = S.MakeButton("RESET", S.TextMuted);
        btnReset.Pressed += ResetStagedPositions;
        _btnExecute = S.MakeButton("EXECUTE ORDERS", S.HealthGood, primary: true);
        _btnExecute.Pressed += ExecuteOrders;
        bot.AddChild(_statusLbl);
        bot.AddChild(btnReset);
        bot.AddChild(_btnExecute);
        root.AddChild(bot);

        // ---- Mouse-cursor ship assignment PopupMenu
        _assignMenu = new PopupMenu();
        _assignMenu.IdPressed += OnAssignMenuSelected;
        AddChild(_assignMenu);

        Visible = false;
    }

    public void Open(IReadOnlyList<Ship> ships, FormationGroup existingGroup)
    {
        _ships.Clear();
        if (ships != null)
            foreach (var s in ships)
                if (s != null && IsInstanceValid(s) && !s.Sunk && !_ships.Contains(s))
                    _ships.Add(s);

        if (_ships.Count == 0) { Close(); return; }

        _group = existingGroup;
        if (_group != null)
        {
            _plotAnchor = _group.Anchor;
            _plotCourseDeg = _group.CourseDeg;
        }
        else
        {
            Vector3 c = Vector3.Zero;
            float sinSum = 0f, cosSum = 0f;
            foreach (var s in _ships)
            {
                c += s.GlobalPosition with { Y = 0f };
                float r = Mathf.DegToRad(s.CurrentHeadingDeg);
                sinSum += Mathf.Sin(r);
                cosSum += Mathf.Cos(r);
            }
            _plotAnchor = c / _ships.Count;
            _plotCourseDeg = Mathf.PosMod(Mathf.RadToDeg(Mathf.Atan2(sinSum, cosSum)), 360f);
        }

        // Fit view radius nicely around selected ships
        float maxR = 1200f;
        foreach (var s in _ships)
        {
            float d = ((s.GlobalPosition with { Y = 0f }) - _plotAnchor).Length();
            if (d * 1.45f > maxR) maxR = d * 1.45f;
        }
        _viewRadiusM = Mathf.Clamp(maxR, 1400f, 6000f);

        _createMode = false;
        _createBar.Visible = false;
        _slots.Clear();
        _slotAssign.Clear();
        _directOffsets.Clear();

        if (_group != null)
        {
            foreach (var s in _ships)
                if (_group.Stations.TryGetValue(s, out Vector2 off))
                    _directOffsets[s] = off;
        }

        RebuildFormationDropdown();
        RefreshHeader();
        SetStatus("Drag any ship to a new location, LOAD EMPTY formation to drag-drop/click assign, or CREATE FORMATION.");
        Visible = true;
        _canvas.QueueRedraw();
    }

    public void Close()
    {
        _createMode = false;
        Visible = false;
        Closed?.Invoke();
    }

    public override void _Process(double delta)
    {
        if (!Visible) return;
        _ships.RemoveAll(s => s == null || !IsInstanceValid(s) || s.Sunk);
        if (_ships.Count == 0) { Close(); return; }
        if (_group != null)
        {
            _plotAnchor = _group.Anchor;
            _plotCourseDeg = _group.CourseDeg;
        }
        _canvas.QueueRedraw();
    }

    private void RebuildFormationDropdown(string selectName = null)
    {
        string prev = selectName ?? (_formOpt.ItemCount > 0 && _formOpt.Selected >= 0 ? _formOpt.GetItemText(_formOpt.Selected) : "");
        _formOpt.Clear();
        var names = FormationLibrary.AllNames();
        int sel = 0;
        for (int i = 0; i < names.Count; i++)
        {
            _formOpt.AddItem(names[i]);
            if (names[i].Equals(prev, StringComparison.OrdinalIgnoreCase)) sel = i;
        }
        if (_formOpt.ItemCount > 0) _formOpt.Selected = sel;
    }

    private void RefreshHeader()
    {
        _headerInfo.Text = $"COURSE {_plotCourseDeg:000}° UP · RADIUS {_viewRadiusM / 1000f:0.1} km";
    }

    private void SetStatus(string msg, Color? c = null)
    {
        _statusLbl.Text = msg;
        _statusLbl.AddThemeColorOverride("font_color", c ?? S.TextMuted);
    }

    private void ToggleCreateMode()
    {
        _createMode = !_createMode;
        _createBar.Visible = _createMode;
        _btnCreate.Text = _createMode ? "CANCEL CREATE" : "CREATE FORMATION";
        _btnCreate.AddThemeStyleboxOverride("normal", S.ButtonBox(S.RouteCyan, _createMode));
        if (_createMode)
        {
            _slots.Clear();
            _slotAssign.Clear();
            _nameEdit.Text = $"Custom {FormationLibrary.CustomTemplates.Count + 1}";
            SetStatus("CREATE MODE: Left-click plot to add spots · Right-click a spot to remove · Click SET FORMATION when done.", S.RouteCyan);
        }
        else
        {
            SetStatus("Exited Create Formation mode.");
        }
        _canvas.QueueRedraw();
    }

    private void FinishCreateFormation()
    {
        if (_slots.Count == 0)
        {
            SetStatus("Place at least one spot on the plot before setting the formation.", S.HealthWarn);
            return;
        }
        var tpl = FormationLibrary.SaveCustom(_nameEdit.Text, _slots);
        _createMode = false;
        _createBar.Visible = false;
        _btnCreate.Text = "CREATE FORMATION";
        _btnCreate.AddThemeStyleboxOverride("normal", S.ButtonBox(S.RouteCyan, false));
        RebuildFormationDropdown(tpl.Name);
        UiSfx.PlayMoveConfirm(this);
        SetStatus($"Formation '{tpl.Name}' set ({_slots.Count} spots). Click any spot to pick a ship, or drag ships onto spots, then EXECUTE ORDERS.", S.HealthGood);
        _canvas.QueueRedraw();
    }

    private void LoadSelectedFormationEmpty()
    {
        if (_formOpt.ItemCount == 0) return;
        string name = _formOpt.GetItemText(_formOpt.Selected);
        var tpl = FormationLibrary.GetTemplate(name, _ships.Count);
        _createMode = false;
        _createBar.Visible = false;
        _btnCreate.Text = "CREATE FORMATION";
        _btnCreate.AddThemeStyleboxOverride("normal", S.ButtonBox(S.RouteCyan, false));

        _slots.Clear();
        _slotAssign.Clear();
        _slots.AddRange(tpl.Slots);
        UiSfx.PlayWaypoint(this);
        SetStatus($"Loaded '{tpl.Name}' empty ({_slots.Count} spots). Drag ships onto spots or click any spot to assign, then EXECUTE ORDERS.", S.RouteCyan);
        _canvas.QueueRedraw();
    }

    private void ResetStagedPositions()
    {
        _directOffsets.Clear();
        _slotAssign.Clear();
        _canvas.QueueRedraw();
        SetStatus("Reset staged assignments to current ship locations.");
    }

    private void ExecuteOrders()
    {
        if (_ships.Count == 0) return;
        string formName = _formOpt.ItemCount > 0 && _slots.Count > 0 ? _formOpt.GetItemText(_formOpt.Selected) : "Custom Screen";
        if (_group == null || !FormationGroup.All.Contains(_group))
        {
            _group = FormationGroup.CreateFromShips(_ships, formName);
            _group.Anchor = _plotAnchor;
            _group.CourseDeg = _plotCourseDeg;
        }
        else
        {
            _group.Name = formName;
        }

        // Apply slot assignments first, then direct dragged offsets
        var assignedShips = new HashSet<Ship>();
        foreach (var (slotIdx, sh) in _slotAssign)
        {
            if (slotIdx < 0 || slotIdx >= _slots.Count || sh == null || !IsInstanceValid(sh) || sh.Sunk) continue;
            _group.SetShipStation(sh, _slots[slotIdx]);
            assignedShips.Add(sh);
        }
        foreach (var (sh, off) in _directOffsets)
        {
            if (assignedShips.Contains(sh) || sh == null || !IsInstanceValid(sh) || sh.Sunk) continue;
            _group.SetShipStation(sh, off);
            assignedShips.Add(sh);
        }
        // Any remaining selected ship keeps its current relative offset in the group
        foreach (var sh in _ships)
        {
            if (assignedShips.Contains(sh)) continue;
            _group.SetShipStation(sh, WorldToPlotLocal(sh.GlobalPosition));
        }

        if (_group.SpeedMs < 3f)
            _group.SpeedMs = Mathf.Max(_ships.Average(s => s.Speed), RtsOrderRules.Load().TransitSpeed);

        UiSfx.PlayMoveConfirm(this);
        SetStatus($"Orders executed for {_ships.Count} ships — making best speed to assigned stations with collision avoidance.", S.HealthGood);
        OrdersExecuted?.Invoke();
    }

    private void ShowAssignPopupForSlot(int slotIdx, Vector2 globalMousePos)
    {
        _popupSlotIndex = slotIdx;
        _assignMenu.Clear();
        _assignMenu.AddItem("— Unassign Spot —", 0);
        _assignMenu.AddSeparator();
        for (int i = 0; i < _ships.Count; i++)
        {
            var sh = _ships[i];
            string suffix = "";
            foreach (var kv in _slotAssign)
                if (kv.Value == sh) { suffix = $"  [S{kv.Key + 1}]"; break; }
            _assignMenu.AddItem($"{sh.Name}{suffix}", i + 1);
        }
        _assignMenu.Position = (Vector2I)globalMousePos;
        _assignMenu.ResetSize();
        _assignMenu.Popup();
    }

    private void OnAssignMenuSelected(long id)
    {
        if (_popupSlotIndex < 0 || _popupSlotIndex >= _slots.Count) return;
        if (id == 0)
        {
            _slotAssign.Remove(_popupSlotIndex);
            UiSfx.PlayClick(this);
        }
        else
        {
            int shipIdx = (int)id - 1;
            if (shipIdx >= 0 && shipIdx < _ships.Count)
            {
                AssignShipToSlot(_ships[shipIdx], _popupSlotIndex);
                UiSfx.PlayWaypoint(this);
            }
        }
        _canvas.QueueRedraw();
    }

    private void AssignShipToSlot(Ship sh, int slotIdx)
    {
        // Remove ship from any other slot first
        int prev = -1;
        foreach (var kv in _slotAssign)
            if (kv.Value == sh) { prev = kv.Key; break; }
        if (prev >= 0) _slotAssign.Remove(prev);
        _slotAssign[slotIdx] = sh;
        _directOffsets.Remove(sh);
        SetStatus($"Assigned {sh.Name} → Spot S{slotIdx + 1}. Click EXECUTE ORDERS when ready.", S.RouteCyan);
    }

    private Vector2 WorldToPlotLocal(Vector3 worldPos)
    {
        Vector3 rel = (worldPos with { Y = 0f }) - _plotAnchor;
        float rad = Mathf.DegToRad(_plotCourseDeg);
        Vector3 fwd = new(Mathf.Sin(rad), 0f, -Mathf.Cos(rad));
        Vector3 right = new(Mathf.Cos(rad), 0f, Mathf.Sin(rad));
        return new Vector2(rel.Dot(right), rel.Dot(fwd));
    }

    private Vector2 GetStagedOffsetFor(Ship sh)
    {
        foreach (var kv in _slotAssign)
            if (kv.Value == sh && kv.Key >= 0 && kv.Key < _slots.Count)
                return _slots[kv.Key];
        if (_directOffsets.TryGetValue(sh, out Vector2 direct))
            return direct;
        return WorldToPlotLocal(sh.GlobalPosition);
    }

    // ---- Interactive 2D Plot Canvas ----------------------------------------------------------------------
    private sealed partial class PlotCanvas : Control
    {
        private readonly ScreenCommanderWindow _win;
        private Ship _dragShip;
        private Vector2 _dragLocal;
        private int _snapSlot = -1;
        private int _hoverSlot = -1;
        private Ship _hoverShip;
        private const float HitPx = 22f;
        private const float SnapPx = 28f;

        public PlotCanvas(ScreenCommanderWindow win)
        {
            _win = win;
            MouseFilter = MouseFilterEnum.Stop;
        }

        private Vector2 Center => GetRect().Size * 0.5f;
        private float PxPerMeter => Mathf.Min(GetRect().Size.X, GetRect().Size.Y) * 0.45f / Mathf.Max(_win._viewRadiusM, 200f);

        private Vector2 LocalToScreen(Vector2 localM) => Center + new Vector2(localM.X * PxPerMeter, -localM.Y * PxPerMeter);
        private Vector2 ScreenToLocal(Vector2 screenPx)
        {
            Vector2 d = screenPx - Center;
            float inv = 1f / Mathf.Max(PxPerMeter, 1e-4f);
            return new Vector2(d.X * inv, -d.Y * inv);
        }

        private int FindSlotAt(Vector2 pos, float radius)
        {
            int best = -1;
            float bestD = radius;
            for (int i = 0; i < _win._slots.Count; i++)
            {
                float d = pos.DistanceTo(LocalToScreen(_win._slots[i]));
                if (d < bestD) { bestD = d; best = i; }
            }
            return best;
        }

        private Ship FindShipAt(Vector2 pos)
        {
            Ship best = null;
            float bestD = HitPx;
            foreach (var sh in _win._ships)
            {
                Vector2 p = LocalToScreen(_win.GetStagedOffsetFor(sh));
                float d = pos.DistanceTo(p);
                if (d < bestD) { bestD = d; best = sh; }
                // Also allow grabbing from live current position if ship hasn't moved there yet
                Vector2 curP = LocalToScreen(_win.WorldToPlotLocal(sh.GlobalPosition));
                float d2 = pos.DistanceTo(curP);
                if (d2 < bestD) { bestD = d2; best = sh; }
            }
            return best;
        }

        public override void _GuiInput(InputEvent @event)
        {
            if (@event is InputEventMouseMotion mm)
            {
                if (_dragShip != null)
                {
                    _dragLocal = ScreenToLocal(mm.Position);
                    _snapSlot = FindSlotAt(mm.Position, SnapPx);
                    QueueRedraw();
                    AcceptEvent();
                    return;
                }
                _hoverSlot = FindSlotAt(mm.Position, HitPx);
                _hoverShip = FindShipAt(mm.Position);
                QueueRedraw();
                return;
            }

            if (@event is not InputEventMouseButton mb) return;

            if (!mb.Pressed)
            {
                if (mb.ButtonIndex == MouseButton.Left && _dragShip != null)
                {
                    if (_snapSlot >= 0 && _snapSlot < _win._slots.Count)
                    {
                        _win.AssignShipToSlot(_dragShip, _snapSlot);
                    }
                    else
                    {
                        // Detach from any previous slot and set direct station offset
                        int prev = -1;
                        foreach (var kv in _win._slotAssign)
                            if (kv.Value == _dragShip) { prev = kv.Key; break; }
                        if (prev >= 0) _win._slotAssign.Remove(prev);
                        _win._directOffsets[_dragShip] = _dragLocal;
                        _win.SetStatus($"Moved {_dragShip.Name} station to ({_dragLocal.X:+0;-0;0}m, {_dragLocal.Y:+0;-0;0}m). Click EXECUTE ORDERS to commit.", S.RouteCyan);
                    }
                    UiSfx.PlayWaypoint(_win);
                    _dragShip = null;
                    _snapSlot = -1;
                    QueueRedraw();
                    AcceptEvent();
                }
                return;
            }

            // Right-click removes a formation spot (in both create mode and normal mode)
            if (mb.ButtonIndex == MouseButton.Right)
            {
                int slot = FindSlotAt(mb.Position, HitPx);
                if (slot >= 0)
                {
                    RemoveSlotAt(slot);
                    UiSfx.PlayClick(_win);
                    QueueRedraw();
                    AcceptEvent();
                }
                return;
            }

            if (mb.ButtonIndex != MouseButton.Left) return;

            // Create Formation mode: left-click places a new spot
            if (_win._createMode)
            {
                Vector2 local = ScreenToLocal(mb.Position);
                _win._slots.Add(local);
                UiSfx.PlayWaypoint(_win);
                _win.SetStatus($"Placed Spot S{_win._slots.Count} ({local.X:+0;-0;0}m, {local.Y:+0;-0;0}m). Right-click to remove, or click SET FORMATION.", S.RouteCyan);
                QueueRedraw();
                AcceptEvent();
                return;
            }

            // Normal mode: check if clicking a ship to drag, or clicking a slot for mouse-dropdown assignment
            int clickedSlot = FindSlotAt(mb.Position, HitPx);
            Ship clickedShip = FindShipAt(mb.Position);

            // If clicking an empty slot (or clicking a slot directly while not grabbing an unassigned ship at a different spot):
            if (clickedSlot >= 0 && (clickedShip == null || (_win._slotAssign.TryGetValue(clickedSlot, out var assigned) && assigned == clickedShip)))
            {
                _win.ShowAssignPopupForSlot(clickedSlot, GetGlobalMousePosition());
                UiSfx.PlayClick(_win);
                AcceptEvent();
                return;
            }

            if (clickedShip != null)
            {
                _dragShip = clickedShip;
                _dragLocal = ScreenToLocal(mb.Position);
                _snapSlot = FindSlotAt(mb.Position, SnapPx);
                UiSfx.PlayClick(_win);
                QueueRedraw();
                AcceptEvent();
                return;
            }

            if (clickedSlot >= 0)
            {
                _win.ShowAssignPopupForSlot(clickedSlot, GetGlobalMousePosition());
                UiSfx.PlayClick(_win);
                AcceptEvent();
            }
        }

        private void RemoveSlotAt(int idx)
        {
            _win._slots.RemoveAt(idx);
            var rebuilt = new Dictionary<int, Ship>();
            foreach (var kv in _win._slotAssign)
            {
                if (kv.Key < idx) rebuilt[kv.Key] = kv.Value;
                else if (kv.Key > idx) rebuilt[kv.Key - 1] = kv.Value;
            }
            _win._slotAssign.Clear();
            foreach (var kv in rebuilt) _win._slotAssign[kv.Key] = kv.Value;
        }

        public override void _Draw()
        {
            Rect2 rect = new(Vector2.Zero, GetRect().Size);
            DrawRect(rect, new Color(0.020f, 0.036f, 0.055f, 0.98f), true);
            DrawRect(rect, new Color(S.RouteCyan.R, S.RouteCyan.G, S.RouteCyan.B, 0.40f), false, 1.5f);

            Vector2 c = Center;
            float ppm = PxPerMeter;
            Font font = ThemeDB.FallbackFont;

            // Range rings & tactical crosshairs
            float ringStep = _win._viewRadiusM > 3200f ? 1000f : 500f;
            Color gridC = new(S.Friendly.R, S.Friendly.G, S.Friendly.B, 0.14f);
            for (float r = ringStep; r <= _win._viewRadiusM * 1.15f; r += ringStep)
            {
                float rp = r * ppm;
                DrawArc(c, rp, 0f, Mathf.Tau, 64, gridC, 1f, true);
                DrawString(font, c + new Vector2(4f, -rp + 12f), $"{r / 1000f:0.0} km", HorizontalAlignment.Left, -1, 9, S.TextDim);
            }
            DrawLine(new Vector2(c.X, 14f), new Vector2(c.X, rect.Size.Y - 14f), gridC, 1f);
            DrawLine(new Vector2(14f, c.Y), new Vector2(rect.Size.X - 14f, c.Y), gridC, 1f);

            // Course-UP directional chevron at top
            Vector2 top = new(c.X, 20f);
            DrawLine(top + new Vector2(0f, 14f), top, S.RouteCyan, 2f);
            DrawLine(top, top + new Vector2(-6f, 8f), S.RouteCyan, 2f);
            DrawLine(top, top + new Vector2(6f, 8f), S.RouteCyan, 2f);
            DrawString(font, top + new Vector2(10f, 10f), $"COURSE {_win._plotCourseDeg:000}°", HorizontalAlignment.Left, -1, 10, S.RouteCyan);

            // Formation station spots (_slots)
            for (int i = 0; i < _win._slots.Count; i++)
            {
                Vector2 p = LocalToScreen(_win._slots[i]);
                bool assigned = _win._slotAssign.TryGetValue(i, out var sh);
                bool hot = i == _snapSlot || i == _hoverSlot;
                Color sc = hot ? Colors.White : assigned ? S.HealthGood : S.RouteCyan;
                float r = hot ? 14f : 11.5f;
                DrawCircle(p, r, new Color(sc.R, sc.G, sc.B, assigned ? 0.22f : 0.08f));
                DrawArc(p, r, 0f, Mathf.Tau, 24, sc, hot ? 2.2f : 1.5f, true);
                string lbl = assigned ? $"S{i + 1}: {sh.Name}" : $"S{i + 1} (click/drop)";
                DrawString(font, p + new Vector2(r + 5f, 4f), lbl, HorizontalAlignment.Left, -1, 10, sc);
            }

            // Selected ships (current location + vector to staged station + draggable icon)
            foreach (var sh in _win._ships)
            {
                Vector2 curLocal = _win.WorldToPlotLocal(sh.GlobalPosition);
                Vector2 curPx = LocalToScreen(curLocal);
                Vector2 targetLocal = sh == _dragShip
                    ? (_snapSlot >= 0 ? _win._slots[_snapSlot] : _dragLocal)
                    : _win.GetStagedOffsetFor(sh);
                Vector2 targetPx = LocalToScreen(targetLocal);
                bool moved = curPx.DistanceTo(targetPx) > 4f;

                if (moved)
                {
                    // Ghost ring at current real-world position + dashed transit vector
                    DrawArc(curPx, 7f, 0f, Mathf.Tau, 16, new Color(S.Friendly.R, S.Friendly.G, S.Friendly.B, 0.38f), 1.2f, true);
                    DrawDashedLine(curPx, targetPx, new Color(S.RouteCyan.R, S.RouteCyan.G, S.RouteCyan.B, 0.75f), 1.5f, 6f);
                }

                bool hot = sh == _dragShip || sh == _hoverShip;
                Color scShip = hot ? Colors.White : S.Friendly;
                float r = hot ? 10f : 8.5f;
                DrawCircle(targetPx, r, new Color(scShip.R, scShip.G, scShip.B, 0.28f));
                DrawArc(targetPx, r, 0f, Mathf.Tau, 20, scShip, hot ? 2.2f : 1.7f, true);
                DrawCircle(targetPx, 2.2f, scShip);

                // Ship bow tick
                float relHdg = Mathf.DegToRad(sh.CurrentHeadingDeg - _win._plotCourseDeg);
                Vector2 bow = new(Mathf.Sin(relHdg), -Mathf.Cos(relHdg));
                DrawLine(targetPx + bow * r, targetPx + bow * (r + 10f), scShip, 1.5f);

                DrawString(font, targetPx + new Vector2(r + 5f, -4f), sh.Name, HorizontalAlignment.Left, -1, 10, scShip);
                DrawString(font, targetPx + new Vector2(r + 5f, 8f), $"{sh.Speed * 1.94384f:0} kn", HorizontalAlignment.Left, -1, 9, S.TextMuted);
            }
        }
    }
}
