using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using NavalWargame.Ships;
using NavalWargame.Ships.Markings;
using S = NavalWargame.Ui.Tactical.TacticalStyle;

namespace NavalWargame.Ui.Tactical;

/// <summary>
/// In-game ship database editor: every ship's name and hull number, by class. Edits repaint the hulls of
/// ships wearing the record as soon as a field is confirmed (Enter or leaving the field). With a ship
/// given (rename button on the own-ship card), the top row also switches which record that ship wears.
/// SAVE writes res://ships/markings/ship_registry.json (editor runs) or user://ship_registry.json.
/// </summary>
public partial class ShipRegistryPanel : PanelContainer
{
    public Ship Ship;
    private VBoxContainer _rows;
    private OptionButton _wear, _addClass;
    private Label _title, _status;
    private bool _dirty;

    private static readonly string[] Columns = { "CLASS", "NAVY", "PREFIX", "NAME", "HULL NO.", "TYPE", "ON", "" };
    private static readonly float[] Widths = { 92, 56, 56, 200, 70, 56, 120, 28 };

    public override void _Ready()
    {
        Name = "ShipRegistryPanel";
        CustomMinimumSize = new Vector2(780, 0);
        AnchorLeft = AnchorRight = 0.5f; AnchorTop = AnchorBottom = 0.5f;
        OffsetLeft = -390; OffsetRight = 390; OffsetTop = -260; OffsetBottom = 260;
        MouseFilter = MouseFilterEnum.Stop;
        AddThemeStyleboxOverride("panel", S.PanelBox(S.PanelBorder, S.PanelBgDeep, 3, 10));

        var root = new VBoxContainer();
        root.AddThemeConstantOverride("separation", 6);
        AddChild(root);

        var header = new HBoxContainer();
        _title = S.MakeLabel("SHIP REGISTRY", 15, S.Friendly);
        _title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        header.AddChild(_title);
        var close = S.MakeButton("×", S.TextMuted);
        close.CustomMinimumSize = new Vector2(26, 22);
        close.Pressed += Close;
        header.AddChild(close);
        S.MakeDraggable(this, header);
        root.AddChild(header);
        root.AddChild(S.MakeLabel("Names and hull numbers painted on the ships. Press Enter or leave a field to repaint.", 10, S.TextMuted));

        if (Ship != null)
        {
            var wearRow = new HBoxContainer();
            wearRow.AddThemeConstantOverride("separation", 8);
            wearRow.AddChild(S.MakeLabel("THIS SHIP IS", 11, S.TextPrimary));
            _wear = new OptionButton { CustomMinimumSize = new Vector2(320, 26) };
            _wear.ItemSelected += OnWearSelected;
            wearRow.AddChild(_wear);
            root.AddChild(wearRow);
        }
        root.AddChild(S.MakeDivider());

        var head = new HBoxContainer();
        for (int i = 0; i < Columns.Length; i++)
            head.AddChild(new Label { Text = Columns[i], CustomMinimumSize = new Vector2(Widths[i], 0) }.Also(l => { l.AddThemeFontSizeOverride("font_size", 10); l.AddThemeColorOverride("font_color", S.TextMuted); }));
        root.AddChild(head);

        var scroll = new ScrollContainer { CustomMinimumSize = new Vector2(0, 330), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, SizeFlagsVertical = SizeFlags.ExpandFill };
        _rows = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _rows.AddThemeConstantOverride("separation", 2);
        scroll.AddChild(_rows);
        root.AddChild(scroll);

        root.AddChild(S.MakeDivider());
        var foot = new HBoxContainer();
        foot.AddThemeConstantOverride("separation", 8);
        _addClass = new OptionButton { CustomMinimumSize = new Vector2(110, 26) };
        foreach (var c in KnownClasses()) _addClass.AddItem(c);
        foot.AddChild(_addClass);
        var add = S.MakeButton("+ ADD SHIP", S.RouteCyan);
        add.Pressed += () =>
        {
            if (_addClass.ItemCount == 0) return;
            ShipRegistry.Add(_addClass.GetItemText(_addClass.Selected));
            _dirty = true; Rebuild();
        };
        foot.AddChild(add);
        _status = S.MakeLabel("", 10, S.TextMuted);
        _status.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        foot.AddChild(_status);
        var revert = S.MakeButton("REVERT", S.TextMuted);
        revert.Pressed += () => { ShipRegistry.Reload(); RepaintAll(); _dirty = false; Rebuild(); SetStatus("Reloaded from file."); };
        foot.AddChild(revert);
        var save = S.MakeButton("SAVE", S.HealthGood, primary: true);
        save.Pressed += () => { bool ok = ShipRegistry.Save(); _dirty = !ok; SetStatus(ok ? "Saved." : "Could not save."); };
        foot.AddChild(save);
        root.AddChild(foot);

        Rebuild();
    }

    public override void _UnhandledKeyInput(InputEvent e)
    {
        if (e is InputEventKey { Pressed: true, Keycode: Key.Escape }) { Close(); GetViewport().SetInputAsHandled(); }
    }

    private void Close()
    {
        if (_dirty) SetStatus("Unsaved changes kept for this game. Press SAVE to keep them.");
        QueueFree();
    }

    private void SetStatus(string t) { if (_status != null) _status.Text = t; }

    /// <summary>Model classes that have a markings layout (res://ships/markings/classes/*_markings.tres).</summary>
    public static List<string> KnownClasses()
    {
        var list = new List<string>();
        using var dir = DirAccess.Open("res://ships/markings/classes/");
        if (dir != null)
            foreach (var f in dir.GetFiles())
            {
                string n = f.Replace(".remap", "");
                if (n.EndsWith("_markings.tres")) list.Add(n[..^"_markings.tres".Length]);
            }
        foreach (var c in ShipRegistry.Records.Select(r => r.ClassId))
            if (!list.Contains(c)) list.Add(c);
        list.Sort();
        return list;
    }

    private void Rebuild()
    {
        foreach (var c in _rows.GetChildren()) c.QueueFree();
        var recs = ShipRegistry.Records.ToList();
        if (Ship?.Record != null)   // the selected ship's class first
            recs = recs.OrderBy(r => r.ClassId == Ship.Record.ClassId ? 0 : 1).ThenBy(r => r.ClassId).ToList();
        foreach (var r in recs) _rows.AddChild(Row(r));
        RefreshWear();
        if (Ship != null) _title.Text = $"SHIP REGISTRY · {Ship.DisplayName.ToUpperInvariant()}";
    }

    private Control Row(ShipRecord r)
    {
        var row = new HBoxContainer();
        bool mine = Ship != null && Ship.Record == r;
        var cls = new OptionButton { CustomMinimumSize = new Vector2(Widths[0], 24) };
        var classes = KnownClasses();
        foreach (var c in classes) cls.AddItem(c);
        cls.Selected = Math.Max(0, classes.IndexOf(r.ClassId));
        cls.ItemSelected += i => { r.ClassId = classes[(int)i]; Edited(r); };
        row.AddChild(cls);
        row.AddChild(Field(r.Navy, Widths[1], v => r.Navy = v.ToLowerInvariant(), r));
        row.AddChild(Field(r.Prefix, Widths[2], v => r.Prefix = v, r));
        row.AddChild(Field(r.Name, Widths[3], v => r.Name = v, r));
        row.AddChild(Field(r.HullNumber, Widths[4], v => r.HullNumber = v, r));
        row.AddChild(Field(r.Designation, Widths[5], v => r.Designation = v, r));
        var on = ShipRegistry.ShipFor(r.Id);
        var onLbl = S.MakeLabel(on == null ? "—" : mine ? "THIS SHIP" : on.Name.ToString().StartsWith("@") ? "in game" : on.Name, 10, mine ? S.Friendly : on == null ? S.TextDim : S.TextPrimary);
        onLbl.CustomMinimumSize = new Vector2(Widths[6], 0);
        onLbl.ClipText = true;
        row.AddChild(onLbl);
        var del = S.MakeButton("×", S.Hostile);
        del.CustomMinimumSize = new Vector2(Widths[7], 22);
        del.TooltipText = on == null ? "Delete this ship from the registry" : "In use by a ship in this game";
        del.Disabled = on != null;
        del.Pressed += () => { ShipRegistry.Remove(r); _dirty = true; Rebuild(); };
        row.AddChild(del);
        return row;
    }

    private LineEdit Field(string value, float w, Action<string> set, ShipRecord r)
    {
        var e = new LineEdit { Text = value ?? "", CustomMinimumSize = new Vector2(w, 24), SelectAllOnFocus = true };
        e.AddThemeFontSizeOverride("font_size", 12);
        void Commit()
        {
            string v = e.Text.Trim();
            set(v);
            Edited(r);
        }
        e.TextSubmitted += _ => { Commit(); e.ReleaseFocus(); };
        e.FocusExited += Commit;
        return e;
    }

    private void Edited(ShipRecord r)
    {
        _dirty = true;
        ShipRegistry.NotifyEdited(r);
        RefreshWear();
        if (Ship != null) _title.Text = $"SHIP REGISTRY · {Ship.DisplayName.ToUpperInvariant()}";
        SetStatus("Changed (not saved).");
    }

    private void RefreshWear()
    {
        if (_wear == null || Ship == null) return;
        _wear.Clear();
        string cls = Ship.Record?.ClassId ?? Ship.ModelPath.GetBaseDir().GetFile();
        var recs = ShipRegistry.ForClass(cls).ToList();
        for (int i = 0; i < recs.Count; i++)
        {
            var other = ShipRegistry.ShipFor(recs[i].Id);
            _wear.AddItem(recs[i].DisplayName + (other != null && other != Ship ? "  (on another ship: swaps)" : ""), i);
            _wear.SetItemMetadata(i, recs[i].Id);
            if (Ship.Record == recs[i]) _wear.Select(i);
        }
        _wear.AddItem("+ New ship of this class", recs.Count);
        _wear.SetItemMetadata(recs.Count, "");
    }

    private void OnWearSelected(long idx)
    {
        string id = _wear.GetItemMetadata((int)idx).AsString();
        string cls = Ship.Record?.ClassId ?? Ship.ModelPath.GetBaseDir().GetFile();
        var rec = string.IsNullOrEmpty(id) ? ShipRegistry.Add(cls) : ShipRegistry.Get(id);
        if (string.IsNullOrEmpty(id)) _dirty = true;
        ShipRegistry.Assign(Ship, rec);
        Rebuild();
    }

    private static void RepaintAll()
    {
        foreach (var r in ShipRegistry.Records) ShipRegistry.NotifyEdited(r);
    }
}

internal static class ControlExt
{
    public static T Also<T>(this T t, Action<T> a) { a(t); return t; }
}
