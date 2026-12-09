using System;
using System.Collections.Generic;
using Godot;
using NavalWargame.Sensors.Satvul;
using NavalWargame.Ships;
using NavalWargame.Ships.Logistics;
using NavalWargame.Ui.Tactical;
using NavalWargame.Vehicles;
using NavalWargame.Vehicles.Eabo;
using NavalWargame.Weapons;
using NavalWargame.Weapons.Sm6;
using NavalWargame.World.Campaign;
using NavalWargame.World.Theater;
using S = NavalWargame.Ui.Tactical.TacticalStyle;

namespace NavalWargame.Ui.Theater;

/// <summary>
/// Collapsible Top-Center Maritime Operations Center (MOC) Theater Planner Drawer:
///   - SATVUL Strip: live countdown timers to next Red &amp; Blue satellite passes
///   - Theater Logistics Summary: fleet VLS remaining (SM-6 / NSM / TLAM), CLF oilers, EABO NMESIS readiness
///   - Campaign Mode badge (<c>COMPRESSED</c> vs <c>TRAINING</c>)
/// </summary>
public partial class MocDashboard : PanelContainer
{
    public const float DrawerWidth = 560f;

    public event Action FleetReadinessRequested;
    public event Action CasrepRegisterRequested;

    private Control _bodyBox;
    private Button _btnCollapse;
    private Button _btnFleetReadiness;
    private Button _btnCasreps;
    private Label _modeBadge;
    private Label _redSatLbl, _blueSatLbl;
    private Label _vlsLbl, _clfLbl, _eaboLbl, _sitesLbl;
    private bool _collapsed;
    private float _refreshTimer;

    public override void _Ready()
    {
        CustomMinimumSize = new Vector2(DrawerWidth, 0);
        SetAnchorsPreset(LayoutPreset.CenterTop);
        GrowHorizontal = GrowDirection.Both;
        OffsetLeft = -DrawerWidth * 0.5f;
        OffsetRight = DrawerWidth * 0.5f;
        OffsetTop = 46f;
        MouseFilter = MouseFilterEnum.Stop;
        AddThemeStyleboxOverride("panel", S.PanelBox(S.PanelBorder, S.PanelBgDeep, 3, 10));

        var root = new VBoxContainer();
        root.AddThemeConstantOverride("separation", 5);
        AddChild(root);

        // ---- Header strip (JFMCC / MOC theater command motif)
        var hdr = new HBoxContainer();
        hdr.AddThemeConstantOverride("separation", 8);
        var jfmccIcon = new CwcBrandAssets.LevelIconControl(CwcBrandAssets.CommandLevel.Jfmcc, 20f);
        var title = S.MakeHeading("MOC  ·  THEATER PLANNER", 14, S.TextPrimary, bold: true);
        title.SizeFlagsHorizontal = SizeFlags.ExpandFill;

        _modeBadge = S.MakeMonoLabel("COMPRESSED", 10, S.CommandCyan, medium: true);
        _btnFleetReadiness = S.MakeNeutralButton("PESTO");
        _btnFleetReadiness.CustomMinimumSize = new Vector2(54, 22);
        _btnFleetReadiness.AddThemeFontSizeOverride("font_size", 10);
        _btnFleetReadiness.TooltipText = "Open MOC Fleet Readiness Matrix (PESTO)";
        _btnFleetReadiness.Pressed += () => FleetReadinessRequested?.Invoke();
        _btnCasreps = S.MakeNeutralButton("CASREPS");
        _btnCasreps.CustomMinimumSize = new Vector2(64, 22);
        _btnCasreps.AddThemeFontSizeOverride("font_size", 10);
        _btnCasreps.TooltipText = "Open MOC Theater Material Casualty Register (CASREPs)";
        _btnCasreps.Pressed += () => CasrepRegisterRequested?.Invoke();
        _btnCollapse = S.MakeNeutralButton("−");
        _btnCollapse.CustomMinimumSize = new Vector2(24, 22);
        _btnCollapse.Pressed += ToggleCollapse;

        hdr.AddChild(jfmccIcon);
        hdr.AddChild(title);
        hdr.AddChild(_modeBadge);
        hdr.AddChild(_btnFleetReadiness);
        hdr.AddChild(_btnCasreps);
        hdr.AddChild(_btnCollapse);
        S.MakeDraggable(this, hdr);
        root.AddChild(hdr);

        _bodyBox = new VBoxContainer();
        ((VBoxContainer)_bodyBox).AddThemeConstantOverride("separation", 4);
        root.AddChild(_bodyBox);

        _bodyBox.AddChild(S.MakeDivider());

        // ---- SATVUL Countdown Strip
        var satRow = new HBoxContainer();
        satRow.AddThemeConstantOverride("separation", 12);
        var satTag = S.MakeLabel("SATVUL", 10, S.TextMuted);
        _redSatLbl = S.MakeLabel("RED PASS: STANDBY", 11, S.Hostile);
        _redSatLbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _blueSatLbl = S.MakeLabel("BLUE PASS: STANDBY", 11, S.Friendly);
        _blueSatLbl.HorizontalAlignment = HorizontalAlignment.Right;
        _blueSatLbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        satRow.AddChild(satTag);
        satRow.AddChild(_redSatLbl);
        satRow.AddChild(_blueSatLbl);
        _bodyBox.AddChild(satRow);

        _bodyBox.AddChild(S.MakeDivider());

        // ---- Theater Logistics Summary (2 compact rows)
        var logRow1 = new HBoxContainer();
        logRow1.AddThemeConstantOverride("separation", 10);
        _vlsLbl = S.MakeLabel("VLS: SM-6 0 · NSM 0 · TLAM 0", 11, S.TextPrimary);
        _vlsLbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _clfLbl = S.MakeLabel("CLF: 0 OILERS", 11, S.RouteCyan);
        _clfLbl.HorizontalAlignment = HorizontalAlignment.Right;
        logRow1.AddChild(_vlsLbl);
        logRow1.AddChild(_clfLbl);
        _bodyBox.AddChild(logRow1);

        var logRow2 = new HBoxContainer();
        logRow2.AddThemeConstantOverride("separation", 10);
        _eaboLbl = S.MakeLabel("EABO NMESIS: 0 READY", 11, S.HealthGood);
        _eaboLbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _sitesLbl = S.MakeLabel("COGs: 0/0 ONLINE", 11, S.TextMuted);
        _sitesLbl.HorizontalAlignment = HorizontalAlignment.Right;
        logRow2.AddChild(_eaboLbl);
        logRow2.AddChild(_sitesLbl);
        _bodyBox.AddChild(logRow2);

        RefreshNow();
    }

    public void ToggleCollapse()
    {
        _collapsed = !_collapsed;
        if (_bodyBox != null) _bodyBox.Visible = !_collapsed;
        if (_btnCollapse != null) _btnCollapse.Text = _collapsed ? "+" : "−";
    }

    public override void _Process(double delta)
    {
        if (!Visible) return;
        _refreshTimer -= (float)delta;
        if (_refreshTimer > 0f) return;
        _refreshTimer = 0.25f;
        RefreshNow();
    }

    public void RefreshNow()
    {
        // 1. Campaign Mode badge
        var camp = CampaignRules.Load();
        bool compressed = camp.Mode == CampaignMode.CompressedOperational;
        _modeBadge.Text = compressed ? "COMPRESSED" : "TRAINING (1:1)";
        _modeBadge.AddThemeColorOverride("font_color", compressed ? S.Unknown : S.HealthGood);

        // 2. SATVUL countdown strip
        var sched = OrbitalScheduler.Current;
        if (sched != null && sched.Satellites.Count > 0)
        {
            var redPasses = sched.UpcomingPasses(1, 14400.0);
            var bluePasses = sched.UpcomingPasses(0, 14400.0);
            _redSatLbl.Text = redPasses.Count > 0 ? FormatPass("RED", redPasses[0]) : "RED PASS: NONE";
            _blueSatLbl.Text = bluePasses.Count > 0 ? FormatPass("BLUE", bluePasses[0]) : "BLUE PASS: NONE";
        }
        else
        {
            _redSatLbl.Text = "RED SATVUL: OFF";
            _blueSatLbl.Text = "BLUE SATVUL: OFF";
        }

        // 3. Fleet VLS remaining (Side 0 friendly ships)
        int sm6Ready = 0, nsmReady = 0, tlamReady = 0;
        foreach (var sh in Ship.All)
        {
            if (sh == null || !IsInstanceValid(sh) || sh.Sunk || sh.Side != 0) continue;
            for (int i = 0; i < sh.GetChildCount(); i++)
            {
                var ch = sh.GetChild(i);
                if (ch is Sm6VlsLauncher sm6) sm6Ready += sm6.Ready;
                else if (ch is NsmLauncher nsm)
                {
                    int ready = nsm.Cells.Count - nsm.ExpendedCount;
                    if (sh is Submarine) tlamReady += ready;
                    else nsmReady += ready;
                }
            }
        }
        _vlsLbl.Text = $"FLEET VLS · SM-6 {sm6Ready} · NSM {nsmReady} · TLAM {tlamReady}";

        // 4. CLF oilers status
        int clfCount = 0, clfActive = 0;
        float clfFuel = 0f;
        foreach (var c in ClfShip.All)
        {
            if (c == null || !IsInstanceValid(c) || c.Ship == null || c.Ship.Sunk || c.Ship.Side != 0) continue;
            clfCount++;
            clfFuel += Mathf.Max(c.CargoFuelTons, 0f);
            if (c.HasActiveUnrep) clfActive++;
        }
        _clfLbl.Text = clfCount > 0
            ? $"CLF: {clfCount} ({clfFuel:0} t{(clfActive > 0 ? $" · {clfActive} UNREP" : "")})"
            : "CLF: NONE";

        // 5. EABO NMESIS readiness & shoot-and-scoot status
        int nmReady = 0, nmScoot = 0, nmTotal = 0;
        foreach (var nm in NmesisVehicle.All)
        {
            if (nm == null || !IsInstanceValid(nm) || nm.Destroyed || nm.Side != 0) continue;
            nmTotal++;
            var scoot = nm.ShootAndScoot;
            if (scoot != null && scoot.State != EaboScootState.Idle) nmScoot++;
            if (nm.ReadyCount > 0) nmReady++;
        }
        _eaboLbl.Text = nmTotal > 0
            ? $"EABO NMESIS: {nmReady}/{nmTotal} ARMED{(nmScoot > 0 ? $" · {nmScoot} SCOOT" : "")}"
            : "EABO NMESIS: 0 DEPLOYED";

        // 6. Operational COG sites (Side 0)
        var reg = TheaterSiteRegistry.Current;
        if (reg != null && reg.Sites.Count > 0)
        {
            int online = 0, total = 0;
            foreach (var site in reg.Sites)
            {
                if (site.Side != 0) continue;
                total++;
                if (site.IsOperational) online++;
            }
            _sitesLbl.Text = $"BLUE COGs: {online}/{total} ONLINE";
            _sitesLbl.AddThemeColorOverride("font_color", online == total ? S.HealthGood : S.HealthWarn);
        }
        else
        {
            _sitesLbl.Text = "COGs: OPEN OCEAN";
            _sitesLbl.AddThemeColorOverride("font_color", S.TextDim);
        }
    }

    private static string FormatPass(string sideTag, SatvulPass p)
    {
        string kind = p.Kind.ToString().ToUpperInvariant();
        if (p.IsActive) return $"{sideTag} {kind} OVERHEAD!";
        int sec = Math.Max(0, Mathf.RoundToInt((float)p.SecondsUntilStart));
        return $"{sideTag} {kind} IN {sec / 60:D2}:{sec % 60:D2}";
    }
}
