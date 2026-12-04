using System.Collections.Generic;
using Godot;
using NavalWargame.Aircraft;
using NavalWargame.Sensors.Link;
using NavalWargame.Sensors.Radar;
using NavalWargame.Ships;
using NavalWargame.World;

namespace NavalWargame.Dev.Radar;

/// <summary>
/// Headless self-test for Link 16 track sharing, per-unit COP visibility/fading eligibility, battle-damaged Link 16,
/// multi-sensor Track Quality (TQ 0-15), visual sight TQ floor, and low-TQ OTH positional offset.
/// Run with: --headless --path . res://dev/tuning/tuning_preview.tscn -- --link16-selftest
/// </summary>
public static class Link16SelfTest
{
    public static void Run(SceneTree tree)
    {
        var fails = new List<string>();
        void Check(bool ok, string msg)
        {
            if (ok) GD.Print($"  [PASS] {msg}");
            else { GD.PrintErr($"  [FAIL] {msg}"); fails.Add(msg); }
        }

        GD.Print("=== Link16SelfTest ===");
        TrackFiles.Clear();
        RadarModel.Rng.Seed = 5516;
        var world = new Node3D { Name = "Link16TestWorld" };
        tree.Root.AddChild(world);

        try
        {
            var l16 = Link16Rules.Load();
            Check(l16.ResourcePath == Link16Rules.Path, $"link16_rules.tres loaded ({l16.ResourcePath})");
            Check(l16.UncertaintyForTq(15) <= 20f && l16.UncertaintyForTq(1) >= 2000f,
                $"TQ uncertainty scales exponentially (TQ15=±{l16.UncertaintyForTq(15):0} m, TQ1=±{l16.UncertaintyForTq(1):0} m)");

            // Friendly LCS + Friendly P-8A + OTH Enemy 45 km North
            var lcs = new Ship
            {
                Name = "LCS_L16",
                Side = 0,
                Position = new Vector3(0f, 0f, 0f),
                HullClassPath = "res://ships/hulls/lcs2/lcs2_hull.tres",
                RadarPath = "res://sensors/radar/classes/lcs2_radar.tres",
                VisionPath = "res://ships/vision/classes/lcs2_vision.tres",
            };
            var p8 = new Aircraft.Aircraft
            {
                Name = "P8_L16",
                Side = 0,
                World = world,
                Position = new Vector3(1000f, 850f, 0f),
            };
            var enemy = new Ship
            {
                Name = "EnemyOTH",
                Side = 1,
                Position = new Vector3(0f, 0f, -45000f),
                RadarPath = "res://sensors/radar/classes/lcs2_radar.tres",
                VisionPath = "res://ships/vision/classes/lcs2_vision.tres",
            };
            world.AddChild(lcs);
            world.AddChild(p8);
            world.AddChild(enemy);

            // Step 10 s: P-8A sees enemy OTH at 45 km; LCS does NOT (below surface radar horizon)
            for (int i = 0; i < 200; i++)
            {
                p8._Process(0.05);
                enemy._Process(0.05);
            }
            var track = TrackFiles.Find(0, enemy);
            Check(track != null && track.ActiveSensorCount == 1, $"P-8A established single-sensor OTH track (sensors={track?.ActiveSensorCount ?? 0}, TQ={track?.TrackQuality ?? -1})");

            if (track != null)
            {
                // 1. No unit selected -> full COP
                Check(TrackFiles.CanUnitSeeTrack(null, track, out string copSrc) && copSrc == "COP", $"No unit selected sees full COP ({copSrc})");

                // 2. LCS with Link 16 UP sees P-8's OTH track over Link 16
                Check(Link16.IsUp(lcs), "LCS starts with Link 16 UP");
                Check(TrackFiles.CanUnitSeeTrack(lcs, track, out string l16Src) && l16Src.StartsWith("LINK 16"),
                    $"LCS with Link 16 UP sees P-8 OTH track ({l16Src})");

                // 3. Battle damage knocks out LCS Link16 system -> LCS can no longer see P-8's OTH track!
                bool hasLinkSys = lcs.Damage != null && lcs.Damage.State.Systems.TryGetValue("Link16", out var linkSys);
                Check(hasLinkSys, "LCS bridge hull section includes Link16 damageable system");
                if (hasLinkSys)
                {
                    lcs.Damage.State.Systems["Link16"].Down = true;
                    Check(!Link16.IsUp(lcs), "Damaging Link16 system takes LCS Link 16 offline");
                    Check(!TrackFiles.CanUnitSeeTrack(lcs, track, out string downSrc),
                        $"Damaged Link 16 makes P-8 OTH track ineligible/faded for LCS ({downSrc})");
                    lcs.Damage.State.Systems["Link16"].Down = false;
                }

                // 4. Multi-sensor TQ boost: add a second independent sensor on the same OTH track
                var retLow = new RadarReturn { Db = 6f, Range = 45000f, CrossSection = 1000f, Blocked = "" };
                TrackFiles.Report(0, track.Echo, retLow, enemy.GlobalPosition, 1200f, "AN/APY-10", null, p8);
                int tqSingle = track.TrackQuality;
                float offLow = track.TqOffset.Length();
                Check(offLow > 50f, $"Low-TQ OTH track has meaningful positional offset ({offLow:0} m at TQ{tqSingle})");

                TrackFiles.Report(0, track.Echo, retLow, enemy.GlobalPosition, 1200f, "Sea Giraffe", lcs, lcs);
                int tqMulti = track.TrackQuality;
                Check(track.ActiveSensorCount == 2 && tqMulti > tqSingle,
                    $"Adding 2nd independent sensor boosts TQ (TQ{tqSingle} -> TQ{tqMulti}, sensors={track.ActiveSensorCount})");

                // 5. Visual sight guarantees high TQ and removes OTH offset!
                enemy.GlobalPosition = new Vector3(0f, 0f, -2500f); // well inside visual lookout range of LCS
                TrackFiles.UpdateTrackQuality(track);
                Check(track.VisuallySighted && track.TrackQuality >= l16.VisualSightMinTq && track.TqOffset.Length() < 1f,
                    $"Visually sighted target gets high TQ (TQ{track.TrackQuality} >= TQ{l16.VisualSightMinTq}, offset={track.TqOffset.Length():0} m)");
            }
        }
        finally
        {
            world.QueueFree();
            TrackFiles.Clear();
        }

        if (fails.Count == 0) GD.Print("=== Link16SelfTest: ALL PASSED ===");
        else GD.PrintErr($"=== Link16SelfTest: {fails.Count} FAILED ===");
        GameQuit.Request(tree, fails.Count == 0 ? 0 : 1);
    }
}
