using System;
using System.Threading.Tasks;
using Godot;
using NavalWargame.CameraRig;
using NavalWargame.Sensors.Radar;
using NavalWargame.Ships;
using NavalWargame.Ui.Tactical;
using NavalWargame.Weapons;
using NavalWargame.World;

namespace NavalWargame.Dev.Ui;

/// <summary>
/// Headless check of the tactical CIC UI (NTDS overlay, dual selection, Contact Card, Own-Ship Console, and Fire
/// Mission Planner): `godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --ui-selftest`.
/// </summary>
public static class TacticalUiSelfTest
{
    private static int _fails;
    private static void Check(bool ok, string what)
    {
        GD.Print($"{(ok ? "  ok  " : "  FAIL")} {what}");
        if (!ok) _fails++;
    }

    private const string Lcs2Radar = "res://sensors/radar/classes/lcs2_radar.tres";
    private const string Lcs2Vision = "res://ships/vision/classes/lcs2_vision.tres";
    private const string Lcs2Hull = "res://ships/hulls/lcs2/lcs2_hull.tres";

    private static async Task WaitGame(SceneTree tree, float gameSeconds)
    {
        double t = 0;
        ulong guard = Time.GetTicksMsec() + 30000;
        while (t < gameSeconds && Time.GetTicksMsec() < guard)
        {
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
            t += tree.Root.GetProcessDeltaTime();
        }
    }

    public static async void Run(SceneTree tree)
    {
        var cond = (ConditionsSettings)ConditionsSettings.Load().Duplicate();
        cond.SeaStateFromWind = false; cond.SeaState = 2; cond.TimeOfDay = 12f; cond.HoursPerMinute = 0f;
        cond.WeatherFile = "res://world/conditions/weather/clear.tres";
        Conditions.Use(cond);
        RadarModel.Rng.Seed = 20261204;

        if (tree.CurrentScene != null) tree.CurrentScene.ProcessMode = Node.ProcessModeEnum.Disabled;
        foreach (var r in ShipRadar.All.ToArray()) r.ProcessMode = Node.ProcessModeEnum.Disabled;
        var root = new Node3D { Name = "UiTestRoot", Position = new Vector3(1_000_000f, 0f, 0f) };
        tree.Root.AddChild(root);
        Engine.TimeScale = 8.0;

        try
        {
            TrackFiles.Clear();
            var cam = new RtsCamera();
            root.AddChild(cam);
            cam.SetView(root.Position + new Vector3(0, 0, -4000f), 0f, 9000f);

            var blue1 = new Ship
            {
                Name = "BlueLCS1", Side = 0, Position = Vector3.Zero, HeadingDeg = 0f, Speed = 10f, Length = 127f, Beam = 22f,
                RadarPath = Lcs2Radar, VisionPath = Lcs2Vision, HullClassPath = Lcs2Hull,
            };
            var blue2 = new Ship
            {
                Name = "BlueLCS2", Side = 0, Position = new Vector3(600f, 0, 200f), HeadingDeg = 0f, Speed = 10f, Length = 127f, Beam = 22f,
                RadarPath = Lcs2Radar, VisionPath = Lcs2Vision, HullClassPath = Lcs2Hull,
            };
            var red = new Ship
            {
                Name = "RedTarget", Side = 1, Position = new Vector3(0, 0, -10000f), HeadingDeg = 90f, Speed = 6f, Length = 127f, Beam = 22f,
                RadarPath = Lcs2Radar, VisionPath = Lcs2Vision, HullClassPath = Lcs2Hull,
            };
            root.AddChild(blue1); root.AddChild(blue2); root.AddChild(red);

            // Mock NSM launcher on blue1 with 2 ready cells
            var launcher = new NsmLauncher { Ship = blue1, World = root };
            launcher.Cells.Add(new NsmLauncher.Cell { Launcher = "NSM_S", Index = 1, Mouth = new Node3D() });
            launcher.Cells.Add(new NsmLauncher.Cell { Launcher = "NSM_S", Index = 2, Mouth = new Node3D() });
            blue1.AddChild(launcher.Cells[0].Mouth);
            blue1.AddChild(launcher.Cells[1].Mouth);

            var hud = new TacticalHud
            {
                CameraRig = cam,
                FindNsmLauncher = sh => sh == blue1 ? launcher : null,
            };
            root.AddChild(hud);

            await WaitGame(tree, 20f);
            var track = TrackFiles.Find(0, red);
            Check(track != null && track.State == TrackState.Firm, $"blue radar established firm track ({track?.Name})");

            // Dual selection: select own ship, then select track -> BOTH stay selected
            hud.SelectOwnShip(blue1);
            Check(hud.SelectedOwnShip == blue1 && hud.OwnShipConsole.Visible, "selecting own ship opens Own-Ship Console");

            hud.SelectTrack(track);
            Check(hud.SelectedTrack == track && hud.ContactCard.Visible, "selecting radar track opens Contact Card");
            Check(hud.SelectedOwnShip == blue1 && hud.OwnShipConsole.Visible, "selecting radar track keeps Own Ship selected");

            // Fixed size Contact Card check
            Check(hud.ContactCard.CustomMinimumSize == new Vector2(ContactCard.CardWidth, ContactCard.CardHeight),
                $"Contact Card uses fixed size ({ContactCard.CardWidth}x{ContactCard.CardHeight})");

            // Switching own ship keeps Contact Card open
            hud.SelectOwnShip(blue2);
            Check(hud.SelectedOwnShip == blue2 && hud.SelectedTrack == track && hud.ContactCard.Visible,
                "switching own ship preserves selected radar track");

            // Disposition change
            track.Disposition = TrackDisposition.Hostile;
            Check(track.Disposition == TrackDisposition.Hostile, "track disposition updated to Hostile");

            // Fire Mission Planner: blue2 has no NSM -> warning; blue1 has NSM -> feasible
            hud.Planner.Open(blue2, track);
            var checkNoWeapon = hud.Planner.EvaluateFeasibility(out _);
            Check(!checkNoWeapon.Allowed, $"planner warns when own ship has no NSM ({checkNoWeapon.Reason})");

            hud.SelectOwnShip(blue1);
            hud.Planner.Open(blue1, track);
            var checkOk = hud.Planner.EvaluateFeasibility(out float directDist);
            Check(checkOk.Allowed && directDist > 5000f, $"planner feasible on NSM-equipped ship (route {directDist / 1000f:0.0} km)");

            // Waypoint planning increases route distance cleanly
            hud.Planner.AddAutoDogLeg();
            Check(hud.Planner.Waypoints.Count == 1, "Auto Dog-Leg added 1 waypoint");
            var checkWp = hud.Planner.EvaluateFeasibility(out float dogLegDist);
            Check(checkWp.Allowed && dogLegDist > directDist, $"dog-leg route is longer than direct ({dogLegDist / 1000f:0.0} km > {directDist / 1000f:0.0} km)");

            // Dragging a waypoint too close to the target triggers a miss/overshoot route warning; dragging it back clears it
            Vector3 targetEst = TrackFiles.EstimateNow(track);
            hud.Planner.MoveWaypoint(0, targetEst + new Vector3(400f, 0, 200f));
            bool hasDanger = false;
            foreach (var iss in hud.Planner.RouteIssues) if (iss.Severity == RouteIssueSeverity.Danger) hasDanger = true;
            Check(hasDanger, $"tight/short-final waypoint triggers visible Danger route warning ({hud.Planner.RouteIssues.Count} issue(s))");
            hud.Planner.MoveWaypoint(0, root.Position + new Vector3(1800f, 0, -4500f));
            bool cleared = true;
            foreach (var iss in hud.Planner.RouteIssues) if (iss.Severity == RouteIssueSeverity.Danger) cleared = false;
            Check(cleared, "dragging waypoint to clean geometry clears Danger warning");

            // Extreme waypoint exceeds MaxRange -> feasibility warning
            hud.Planner.AddWaypoint(root.Position + new Vector3(250000f, 0, 0));
            var checkFar = hud.Planner.EvaluateFeasibility(out _);
            Check(!checkFar.Allowed, $"planner warns when waypoint route exceeds NSM MaxRange ({checkFar.Reason})");

            await WaitGame(tree, 0.5f);
            launcher.Free();
        }
        catch (Exception e) { GD.Print("  FAIL exception: " + e); _fails++; }
        finally
        {
            root.QueueFree();
            TrackFiles.Clear();
            Conditions.Use(null);
            Engine.TimeScale = 1.0;
        }
        GD.Print(_fails == 0 ? "TACTICAL UI SELFTEST PASS" : $"TACTICAL UI SELFTEST FAILED ({_fails})");
        GameQuit.Request(tree, _fails == 0 ? 0 : 1);
    }
}
