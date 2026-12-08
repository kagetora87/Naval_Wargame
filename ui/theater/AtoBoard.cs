using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using NavalWargame.Aircraft.Airbase;
using NavalWargame.Aircraft.Ato;
using NavalWargame.Aircraft.Loadouts;
using NavalWargame.Sensors.Radar;
using NavalWargame.Ui.Tactical;
using S = NavalWargame.Ui.Tactical.TacticalStyle;

namespace NavalWargame.Ui.Theater;

/// <summary>
/// Collapsible Bottom-Left Air Tasking Order (ATO) Mission Board Drawer:
///   - Lists active <see cref="AtoMission"/> standing orbits (AEW, BARCAP, TANKER, ASW) with live
///     on-station fuel %, JOKER/BINGO badges, and relief-launch ETA or deck-block reason.
///   - Quick-create buttons for standing orbits (click-drag on sea) and coordinated Alpha Strike
///     packages (<see cref="AtoPackage"/>: Sweep, EW, Tanker, Strikers).
/// </summary>
public partial class AtoBoard : PanelContainer
{
    public const float DrawerWidth = 384f;

    public int PlayerSide { get; set; }
    public Func<RadarTrack> GetSelectedTrack { get; set; }

    public event Action<AtoMissionKind> OrbitPlacementRequested;
    public event Action<AtoPackage> AlphaStrikeCommitted;

    private Control _bodyBox;
    private Button _btnCollapse;
    private Label _countBadge;
    private VBoxContainer _missionsList;
    private VBoxContainer _packagesList;
    private Label _targetLbl;
    private Label _statusLbl;

    private Button _btnTogSweep, _btnTogEw, _btnTogTanker, _btnTogStrikers, _btnCommitAlpha;
    private bool _incSweep = true, _incEw = true, _incTanker = false, _incStrikers = true;
    private bool _collapsed;
    private float _refreshTimer;

    public override void _Ready()
    {
        CustomMinimumSize = new Vector2(DrawerWidth, 0);
        SetAnchorsPreset(LayoutPreset.BottomLeft);
        GrowHorizontal = GrowDirection.End;
        GrowVertical = GrowDirection.Begin;
        OffsetLeft = 14f;
        OffsetRight = 14f + DrawerWidth;
        OffsetTop = -260f;
        OffsetBottom = -34f;
        MouseFilter = MouseFilterEnum.Stop;
        AddThemeStyleboxOverride("panel", S.PanelBox(S.PanelBorder, S.PanelBgDeep, 3, 10));

        var root = new VBoxContainer();
        root.AddThemeConstantOverride("separation", 5);
        AddChild(root);

        // ---- Header
        var hdr = new HBoxContainer();
        hdr.AddThemeConstantOverride("separation", 8);
        var title = S.MakeHeading("ATO  ·  AIR TASKING ORDER", 14, S.TextPrimary, bold: true);
        title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _countBadge = S.MakeMonoLabel("0 ORBITS", 10, S.CommandCyan, medium: true);
        _btnCollapse = S.MakeNeutralButton("−");
        _btnCollapse.CustomMinimumSize = new Vector2(24, 22);
        _btnCollapse.Pressed += ToggleCollapse;

        hdr.AddChild(title);
        hdr.AddChild(_countBadge);
        hdr.AddChild(_btnCollapse);
        S.MakeDraggable(this, hdr);
        root.AddChild(hdr);

        _bodyBox = new VBoxContainer();
        ((VBoxContainer)_bodyBox).AddThemeConstantOverride("separation", 5);
        root.AddChild(_bodyBox);

        _bodyBox.AddChild(S.MakeDivider());

        // ---- Standing Orbits Header + Quick-Create Row
        var orbHdr = new HBoxContainer();
        orbHdr.AddThemeConstantOverride("separation", 4);
        var orbTitle = S.MakeLabel("STANDING ORBITS", 10, S.TextMuted);
        orbTitle.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        orbHdr.AddChild(orbTitle);
        orbHdr.AddChild(MakeOrbitCreateBtn("+ AEW", AtoMissionKind.AewCecOrbit, S.Friendly));
        orbHdr.AddChild(MakeOrbitCreateBtn("+ CAP", AtoMissionKind.BarcapStation, S.RouteCyan));
        orbHdr.AddChild(MakeOrbitCreateBtn("+ AAR", AtoMissionKind.TankerTrack, S.HealthGood));
        orbHdr.AddChild(MakeOrbitCreateBtn("+ ASW", AtoMissionKind.AswBarrier, S.Unknown));
        _bodyBox.AddChild(orbHdr);

        _missionsList = new VBoxContainer();
        _missionsList.AddThemeConstantOverride("separation", 3);
        _bodyBox.AddChild(_missionsList);

        _bodyBox.AddChild(S.MakeDivider());

        // ---- Alpha Strike Package Builder
        var pkgHdr = new HBoxContainer();
        pkgHdr.AddThemeConstantOverride("separation", 6);
        var pkgTitle = S.MakeLabel("ALPHA STRIKE PACKAGE", 10, S.Unknown);
        pkgTitle.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _targetLbl = S.MakeLabel("TGT: NONE", 10, S.TextMuted);
        pkgHdr.AddChild(pkgTitle);
        pkgHdr.AddChild(_targetLbl);
        _bodyBox.AddChild(pkgHdr);

        var togRow = new HBoxContainer();
        togRow.AddThemeConstantOverride("separation", 4);
        _btnTogSweep = MakeRoleToggle("SWEEP", _incSweep, S.Friendly, v => _incSweep = v);
        _btnTogEw = MakeRoleToggle("EW T-60", _incEw, S.Unknown, v => _incEw = v);
        _btnTogTanker = MakeRoleToggle("TANKER", _incTanker, S.HealthGood, v => _incTanker = v);
        _btnTogStrikers = MakeRoleToggle("STRIKERS", _incStrikers, S.Hostile, v => _incStrikers = v);
        togRow.AddChild(_btnTogSweep);
        togRow.AddChild(_btnTogEw);
        togRow.AddChild(_btnTogTanker);
        togRow.AddChild(_btnTogStrikers);
        _bodyBox.AddChild(togRow);

        _btnCommitAlpha = S.MakeButton("COMMIT ALPHA STRIKE (TOT)", S.Hostile, primary: true);
        _btnCommitAlpha.AddThemeFontSizeOverride("font_size", 11);
        _btnCommitAlpha.Pressed += OnCommitAlphaStrike;
        _bodyBox.AddChild(_btnCommitAlpha);

        _packagesList = new VBoxContainer();
        _packagesList.AddThemeConstantOverride("separation", 3);
        _bodyBox.AddChild(_packagesList);

        _statusLbl = S.MakeLabel("Click + AEW/CAP/AAR/ASW then drag on sea to place orbit.", 10, S.TextDim);
        _statusLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _bodyBox.AddChild(_statusLbl);

        RefreshNow();
    }

    public void ToggleCollapse()
    {
        _collapsed = !_collapsed;
        if (_bodyBox != null) _bodyBox.Visible = !_collapsed;
        if (_btnCollapse != null) _btnCollapse.Text = _collapsed ? "+" : "−";
    }

    public void SetStatusMessage(string msg, Color? color = null)
    {
        if (_statusLbl == null) return;
        _statusLbl.Text = msg;
        _statusLbl.AddThemeColorOverride("font_color", color ?? S.RouteCyan);
    }

    public override void _Process(double delta)
    {
        if (!Visible) return;
        _refreshTimer += (float)delta;
        if (_refreshTimer < 0.25f) return;
        _refreshTimer = 0f;
        RefreshNow();
    }

    public void RefreshNow()
    {
        var sched = AtoScheduler.Current;
        int missionCount = 0;
        int pkgCount = 0;

        // Clear & rebuild missions list
        if (_missionsList != null)
        {
            foreach (Node ch in _missionsList.GetChildren()) ch.QueueFree();

            if (sched != null)
            {
                foreach (var m in sched.Missions)
                {
                    if (m == null || m.Side != PlayerSide) continue;
                    missionCount++;
                    _missionsList.AddChild(BuildMissionRow(m));
                }
            }

            if (missionCount == 0)
            {
                _missionsList.AddChild(S.MakeLabel("No active standing orbits.", 10, S.TextDim));
            }
        }

        // Update Alpha Strike target readout
        RadarTrack selTrack = GetSelectedTrack?.Invoke();
        if (_targetLbl != null)
        {
            if (selTrack != null)
            {
                _targetLbl.Text = $"TGT: T{selTrack.Number:000} ({selTrack.Category.ToString().ToUpperInvariant()})";
                _targetLbl.AddThemeColorOverride("font_color", S.Hostile);
            }
            else
            {
                _targetLbl.Text = "TGT: SELECT TRACK";
                _targetLbl.AddThemeColorOverride("font_color", S.TextMuted);
            }
        }

        // Rebuild active packages list
        if (_packagesList != null)
        {
            foreach (Node ch in _packagesList.GetChildren()) ch.QueueFree();
            if (sched != null)
            {
                foreach (var p in sched.Packages)
                {
                    if (p == null || p.Side != PlayerSide) continue;
                    pkgCount++;
                    _packagesList.AddChild(BuildPackageRow(p));
                }
            }
        }

        if (_countBadge != null)
        {
            _countBadge.Text = pkgCount > 0 ? $"{missionCount} ORB · {pkgCount} PKG" : $"{missionCount} ORBITS";
        }
    }

    private Control BuildMissionRow(AtoMission m)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 6);

        string tag = m.Kind switch
        {
            AtoMissionKind.AewCecOrbit => "AEW",
            AtoMissionKind.BarcapStation => "CAP",
            AtoMissionKind.TankerTrack => "AAR",
            AtoMissionKind.AswBarrier => "ASW",
            _ => "ATO",
        };
        Color tagCol = m.Kind switch
        {
            AtoMissionKind.AewCecOrbit => S.Friendly,
            AtoMissionKind.BarcapStation => S.RouteCyan,
            AtoMissionKind.TankerTrack => S.HealthGood,
            _ => S.Unknown,
        };

        var tagLbl = S.MakeLabel($"[{tag}]", 10, tagCol);
        tagLbl.CustomMinimumSize = new Vector2(38, 0);

        var nameLbl = S.MakeLabel(m.Name, 11, S.TextPrimary);
        nameLbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        nameLbl.ClipText = true;

        // Live fuel % & Joker/Bingo badge from primary active or outgoing aircraft
        SquadronEntry lead = m.ActiveEntries.FirstOrDefault(e => e?.LiveAircraft != null && IsInstanceValid(e.LiveAircraft))
            ?? m.OutgoingEntries.FirstOrDefault(e => e?.LiveAircraft != null && IsInstanceValid(e.LiveAircraft));

        string fuelText = "VACANT";
        Color fuelCol = S.TextDim;
        string badgeText = "WAIT";
        Color badgeCol = S.TextMuted;

        if (lead?.LiveAircraft is { } ac)
        {
            if (ac.Fuel != null)
            {
                float maxKg = Mathf.Max(ac.Fuel.MaxInternalFuelKg + ac.Fuel.MaxExternalFuelKg, 1f);
                float pct = Mathf.Clamp(ac.Fuel.TotalFuelKg / maxKg * 100f, 0f, 100f);
                fuelText = $"{pct:0}%";
                if (ac.Fuel.BingoReachedFlag)
                {
                    fuelCol = S.Hostile;
                    badgeText = "BINGO";
                    badgeCol = S.Hostile;
                }
                else if (ac.Fuel.JokerReachedFlag)
                {
                    fuelCol = S.Unknown;
                    badgeText = "JOKER";
                    badgeCol = S.Unknown;
                }
                else
                {
                    fuelCol = S.HealthGood;
                    badgeText = "ON STN";
                    badgeCol = S.HealthGood;
                }
            }
            else
            {
                fuelText = "100%";
                fuelCol = S.HealthGood;
                badgeText = "ON STN";
                badgeCol = S.HealthGood;
            }
        }

        // Relief ETA or deck lockout status
        string reliefText = "";
        Color reliefCol = S.TextMuted;
        if (m.ReliefEntries.Count > 0)
        {
            var rel = m.ReliefEntries[0];
            reliefText = rel.State == AirframeState.Airborne ? "REL ENRT" : $"REL {rel.StateTimerSec:0}s";
            reliefCol = S.RouteCyan;
        }
        else if (!string.IsNullOrEmpty(m.LastBlockReason))
        {
            reliefText = m.LastBlockReason.Contains("Foul", StringComparison.OrdinalIgnoreCase) ? "DECK FOUL"
                : m.LastBlockReason.Contains("damaged", StringComparison.OrdinalIgnoreCase) ? "DECK DMG"
                : "NO RELIEF";
            reliefCol = S.Hostile;
        }

        var fuelLbl = S.MakeLabel(fuelText, 10, fuelCol);
        fuelLbl.CustomMinimumSize = new Vector2(44, 0);
        fuelLbl.HorizontalAlignment = HorizontalAlignment.Right;

        var badgeLbl = S.MakeLabel(badgeText, 10, badgeCol);
        badgeLbl.CustomMinimumSize = new Vector2(46, 0);
        badgeLbl.HorizontalAlignment = HorizontalAlignment.Right;

        row.AddChild(tagLbl);
        row.AddChild(nameLbl);
        row.AddChild(fuelLbl);
        row.AddChild(badgeLbl);

        if (!string.IsNullOrEmpty(reliefText))
        {
            var relLbl = S.MakeLabel(reliefText, 10, reliefCol);
            relLbl.CustomMinimumSize = new Vector2(64, 0);
            relLbl.HorizontalAlignment = HorizontalAlignment.Right;
            row.AddChild(relLbl);
        }

        return row;
    }

    private Control BuildPackageRow(AtoPackage p)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 6);

        var idLbl = S.MakeLabel(p.Id, 10, S.Unknown);
        idLbl.CustomMinimumSize = new Vector2(56, 0);

        var nameLbl = S.MakeLabel(p.Name, 10, S.TextPrimary);
        nameLbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        nameLbl.ClipText = true;

        string st = p.State switch
        {
            AtoPackageState.Launching => "LAUNCH",
            AtoPackageState.Ingress => "INGRESS",
            AtoPackageState.WeaponRelease => "TOT SALVO",
            AtoPackageState.Completed => "DONE",
            AtoPackageState.Aborted => "ABORT",
            _ => "STAGED",
        };
        Color stCol = p.State switch
        {
            AtoPackageState.WeaponRelease => S.Hostile,
            AtoPackageState.Completed => S.HealthGood,
            AtoPackageState.Ingress or AtoPackageState.Launching => S.RouteCyan,
            _ => S.TextMuted,
        };
        var stLbl = S.MakeLabel($"{st} ({p.Elements.Count})", 10, stCol);
        stLbl.HorizontalAlignment = HorizontalAlignment.Right;

        row.AddChild(idLbl);
        row.AddChild(nameLbl);
        row.AddChild(stLbl);
        return row;
    }

    private Button MakeOrbitCreateBtn(string label, AtoMissionKind kind, Color accent)
    {
        var b = S.MakeButton(label, accent);
        b.AddThemeFontSizeOverride("font_size", 10);
        b.Pressed += () =>
        {
            SetStatusMessage($"Drag on sea to place {kind} racetrack...", accent);
            OrbitPlacementRequested?.Invoke(kind);
        };
        return b;
    }

    private Button MakeRoleToggle(string label, bool initial, Color accent, Action<bool> setter)
    {
        var b = S.MakeButton(label, accent, primary: initial);
        b.ToggleMode = true;
        b.ButtonPressed = initial;
        b.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        b.AddThemeFontSizeOverride("font_size", 10);
        b.Toggled += on =>
        {
            setter(on);
            b.AddThemeStyleboxOverride("normal", S.ButtonBox(accent, on));
        };
        return b;
    }

    private void OnCommitAlphaStrike()
    {
        var sched = AtoScheduler.Current;
        if (sched == null)
        {
            SetStatusMessage("No AtoScheduler active in scene.", S.Hostile);
            return;
        }
        RadarTrack tgt = GetSelectedTrack?.Invoke();
        if (tgt == null)
        {
            SetStatusMessage("Select a hostile radar track before committing Alpha Strike.", S.Unknown);
            return;
        }

        var friendlyBases = AirbaseController.All
            .Where(ab => ab != null && IsInstanceValid(ab) && ab.Side == PlayerSide)
            .ToList();
        if (friendlyBases.Count == 0)
        {
            SetStatusMessage("No friendly airbases or carriers available.", S.Hostile);
            return;
        }

        var pkg = new AtoPackage
        {
            Name = $"Alpha vs T{tgt.Number:000}",
            Side = PlayerSide,
            TargetTrack = tgt,
        };

        var used = new HashSet<SquadronEntry>();
        if (_incSweep) TryAddRole(pkg, AtoPackageRole.SweepEscort, AirMissionRole.Barcap, friendlyBases, used, 2);
        if (_incEw) TryAddRole(pkg, AtoPackageRole.EwEscort, AirMissionRole.SeadEw, friendlyBases, used, 1);
        if (_incTanker) TryAddRole(pkg, AtoPackageRole.SupportTanker, AirMissionRole.Tanker, friendlyBases, used, 1);
        if (_incStrikers) TryAddRole(pkg, AtoPackageRole.Strikers, AirMissionRole.MaritimeStrike, friendlyBases, used, 2);

        if (pkg.Elements.Count == 0)
        {
            SetStatusMessage("No ready/hangar aircraft matching selected Alpha Strike roles.", S.Unknown);
            return;
        }

        if (sched.CommitPackage(pkg))
        {
            SetStatusMessage($"Committed {pkg.Id} ({pkg.Elements.Count} elements) vs T{tgt.Number:000}.", S.HealthGood);
            AlphaStrikeCommitted?.Invoke(pkg);
            RefreshNow();
        }
    }

    private static void TryAddRole(
        AtoPackage pkg,
        AtoPackageRole pkgRole,
        AirMissionRole airRole,
        List<AirbaseController> bases,
        HashSet<SquadronEntry> used,
        int maxCount)
    {
        foreach (var ab in bases)
        {
            var picked = ab.Roster
                .Where(e => e != null && e.IsAlive && !used.Contains(e)
                    && e.State is AirframeState.SpottedReady or AirframeState.InHangar
                    && e.Loadout?.Role == airRole)
                .Take(maxCount)
                .ToList();
            if (picked.Count > 0)
            {
                foreach (var e in picked) used.Add(e);
                pkg.AddElement(pkgRole, ab, picked);
                return;
            }
        }
    }
}
