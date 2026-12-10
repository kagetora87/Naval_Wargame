using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using NavalWargame.CameraRig;
using NavalWargame.Ships;
using NavalWargame.Ships.Review;

namespace NavalWargame.Dev.Review;

/// <summary>
/// Cloud check of the ship review without the ocean scene (which needs the full asset import): a box test ship
/// (dev/review/test_ship.tscn: red bow marker, green starboard marker, a slide door group, a gun mount) goes through
/// ShipReview, then the camera side of every bearing is checked in numbers. Run:
/// godot --path . res://dev/review/review_test.tscn  (prints "review-test: PASS" or the failures, then quits).
/// </summary>
public partial class ReviewTestScene : Node3D
{
    public override void _Ready()
    {
        AddChild(new WorldEnvironment { Environment = new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.Sky, Sky = new Sky { SkyMaterial = new ProceduralSkyMaterial() } } });
        AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-50, 30, 0) });
        AddChild(new MeshInstance3D { Name = "Sea", Mesh = new PlaneMesh { Size = new Vector2(8000, 8000) }, MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.1f, 0.2f, 0.35f) } });
        Callable.From(() => { _ = Run(); }).CallDeferred();
    }

    private async Task Run()
    {
        var rts = new RtsCamera { Name = "RtsCamera" };
        AddChild(rts);
        var ship = new Ship { Name = "TestShip", ModelPath = "res://dev/review/test_ship.tscn", HeadingDeg = 30f, Speed = 0f, Length = 100f, Beam = 14f };
        AddChild(ship);
        for (int i = 0; i < 10; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

        var fails = new List<string>();
        void Check(bool ok, string what) { if (!ok) fails.Add(what); }
        var b = ShipReview.Bounds(ship);
        GD.Print($"review-test: bounds len {b.len:0.0} beam {b.beam:0.0} top {b.top:0.0} bottom {b.bottom:0.0} mid {b.mid:0.0}");
        Check(Mathf.Abs(b.len - 101f) < 0.5f, $"length {b.len}");   // hull 100 + bow marker
        Check(Mathf.Abs(b.beam - 15.5f) < 0.5f, $"beam {b.beam}");   // hull 14 + starboard marker
        Check(Mathf.Abs(b.top - 14f) < 0.5f, $"top {b.top}");

        // camera side for each bearing, in the ship's frame (-Z bow, +X starboard)
        Transform3D inv = ship.GlobalTransform.AffineInverse();
        foreach (var (bearing, wantAhead, wantStbd) in new[] { (0f, 1, 0), (90f, 0, 1), (180f, -1, 0), (270f, 0, -1), (45f, 1, 1), (225f, -1, -1) })
        {
            var sh = new ReviewShot { Name = "t", Bearing = bearing, Distance = 200f, Pitch = -10f };
            var (focus, yaw) = ShipReview.Pose(ship, sh);
            rts.SetView(focus, yaw, sh.Distance, -10f);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Vector3 c = inv * rts.Camera.GlobalPosition;
            int ahead = c.Z < -20f ? 1 : c.Z > 20f ? -1 : 0, stbd = c.X > 20f ? 1 : c.X < -20f ? -1 : 0;
            Check(ahead == wantAhead && stbd == wantStbd, $"bearing {bearing}: camera at local {c} (ahead {ahead}, stbd {stbd})");
        }

        var spec = new ReviewClass
        {
            Class = "reviewtest", Name = "Review test ship",
            Shots = new List<ReviewShot>
            {
                new() { Name = "a_ref1_stbd_bow", Set = "ref", Ref = "res://docs/reference/ddg51/ref1_ddg80_side.png", Bearing = 60f, Distance = 150f, Pitch = -6f, Offset = new[] { 0f, 6f, 0f } },
                new() { Name = "b_door_open_gun_up", Bearing = 160f, Distance = 60f, Pitch = -20f, Offset = new[] { -25f, 6f, 0f }, Deploy = new() { ["Hangar"] = 1f }, Mounts = new() { ["Gun"] = new[] { 0.25f, 0.8f } } },
            },
        };
        var r = await ShipReview.Run(this, rts, ship, spec, new ReviewOptions { Tag = "selftest", WaitFrames = 3 });
        int taken = r.Summary["shots_taken"].GetValue<int>(), listed = r.Summary["shots"].AsArray().Count;
        GD.Print($"review-test: {taken} of {listed} shots saved in {r.Summary["seconds"]} s, sheet {(r.SheetJpeg?.Length ?? 0) / 1024} KB, ref sheet {(r.RefSheetJpeg?.Length ?? 0) / 1024} KB");
        Check(listed == 18 + 2 + 2, $"expected 22 shots (18 standard, 2 class, door group + mounts trained), got {listed}");
        Check(taken == listed, "some shots have no picture (headless?)");
        Check(r.RefSheetJpeg != null, "no reference sheet");
        Check(ship.Rig.Mounts["Gun"].Train01 == 0f, "mount not reset after its shot");
        GD.Print(fails.Count == 0 ? "review-test: PASS" : "review-test: FAIL\n  " + string.Join("\n  ", fails));
        NavalWargame.World.GameQuit.Request(GetTree(), fails.Count == 0 ? 0 : 1);
    }
}
