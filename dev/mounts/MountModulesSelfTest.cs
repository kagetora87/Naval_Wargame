using Godot;
using NavalWargame.Ships;
using NavalWargame.Ships.Mounts;
using NavalWargame.World;

namespace NavalWargame.Dev.Mounts;

/// <summary>
/// Headless self-test (`--mount-modules-selftest`) for swappable mount modules (docs/workflows/mount-modules.md):
/// every kind's glTF loads with its rig nodes and far LODs; sockets on a stand-in ship model get their modules with
/// renamed nodes and kind default limits; train 0.25 points the muzzle to starboard; SwapMount replaces a module live.
/// </summary>
public static class MountModulesSelfTest
{
    private static readonly string[] Kinds = { "ram", "essm", "mk38", "ciws", "svtt", "mk45", "srboc" };

    public static void Run(SceneTree tree)
    {
        int failed = 0;
        void Check(bool ok, string msg)
        {
            if (ok) GD.Print($"  [PASS] {msg}");
            else { GD.PrintErr($"  [FAIL] {msg}"); failed++; }
        }
        GD.Print("=== Mount modules self-test ===");

        foreach (string k in Kinds)
        {
            var scene = ResourceLoader.Exists(MountModules.ScenePath(k)) ? GD.Load<PackedScene>(MountModules.ScenePath(k))?.Instantiate<Node3D>() : null;
            Check(scene != null, $"{k}: module glTF loads");
            if (scene == null) continue;
            if (k == "srboc")
            {
                Check(scene.FindChild("MOUNT_Base", true, false) is Node3D, "srboc: MOUNT_Base");
                Check(scene.FindChild("MOUNT_Muzzle_1", true, false) is Node3D, "srboc: MOUNT_Muzzle_1");
                Check(scene.FindChild("MOUNT_Muzzle_6", true, false) is Node3D, "srboc: MOUNT_Muzzle_6");
                Check(scene.FindChild("MOUNT_Far", true, false) is Node3D, "srboc: MOUNT_Far");
            }
            else if (k == "mk45")
            {
                Check(scene.FindChild("MOUNT_Train", true, false) is Node3D, "mk45: MOUNT_Train");
                Check(scene.FindChild("MOUNT_Elev", true, false) is Node3D, "mk45: MOUNT_Elev");
                Check(scene.FindChild("MOUNT_Muzzle_01", true, false) is Node3D, "mk45: MOUNT_Muzzle_01");
                Check(scene.FindChild("MOUNT_Far", true, false) is Node3D, "mk45: MOUNT_Far");
            }
            else if (k == "svtt")
            {
                Check(scene.FindChild("MOUNT_Train", true, false) is Node3D, "svtt: MOUNT_Train");
                Check(scene.FindChild("MOUNT_Elev", true, false) == null, "svtt: fixed elevation");
                Check(scene.FindChild("MOUNT_Muzzle_1", true, false) is Node3D, "svtt: MOUNT_Muzzle_1");
                Check(scene.FindChild("MOUNT_TrainLod_Far", true, false) is MeshInstance3D || scene.FindChild("MOUNT_Far", true, false) is Node3D, "svtt: far LOD present");
            }
            else
            {
                Check(scene.FindChild("MOUNT_Train", true, false) is Node3D, $"{k}: MOUNT_Train");
                Check(scene.FindChild("MOUNT_Elev", true, false) is Node3D, $"{k}: MOUNT_Elev");
                Check(scene.FindChild("MOUNT_Muzzle_01", true, false) is Node3D, $"{k}: MOUNT_Muzzle_01");
                Check(scene.FindChild("MOUNT_ElevLod_Far", true, false) is MeshInstance3D, $"{k}: far LOD on the elevating group");
                Check(scene.FindChild("MOUNT_BaseLod_Far", true, false) is MeshInstance3D, $"{k}: far LOD on the fixed base");
            }
            Check(MountModules.KindDefaults(k) != null, $"{k}: default limits file");
            if (k == "ciws")
            {
                var bc = scene.FindChild("MOUNT_Barrels", true, false) as Node3D;
                Check(bc != null && scene.FindChild("MOUNT_Elev", true, false) is Node3D el && el.IsAncestorOf(bc), "ciws: MOUNT_Barrels spins under the elevating group");
                Check(ResourceLoader.Load<NavalWargame.Weapons.Ciws.CiwsSettings>(NavalWargame.Weapons.Ciws.CiwsSettings.DefaultPath)?.ModelPath == MountModules.ScenePath("ciws"), "ciws: the Phalanx controller loads the module");
            }
            scene.Free();
        }

        // the DDG carries its Mk 38s as sockets
        var ddg = GD.Load<PackedScene>("res://assets/ships/ddg51/ddg51.gltf")?.Instantiate<Node3D>();
        foreach (string m in new[] { "Mk38_P", "Mk38_S" })
        {
            var sk = ddg?.FindChild(MountModules.SocketPrefix + m, true, false);
            Check(sk != null && MountModules.KindOf(sk) == "mk38", $"DDG has socket {m} for mk38");
        }
        ddg?.Free();

        // stand-in ship model with four sockets, one turned to stow facing starboard
        var ship = new Node3D { Name = "TestShip" };
        tree.Root.AddChild(ship);
        var model = new Node3D { Name = "Model" };
        ship.AddChild(model);
        Node3D Socket(string mount, string kind, Vector3 pos, float yawDeg)
        {
            var s = new Node3D { Name = MountModules.SocketPrefix + mount, Position = pos, Rotation = new Vector3(0, -Mathf.DegToRad(yawDeg), 0) };
            s.SetMeta("extras", new Godot.Collections.Dictionary { ["mount"] = kind });
            model.AddChild(s);
            return s;
        }
        Socket("RAM_Fwd", "ram", new Vector3(0, 10, -20), 0);
        Socket("ESSM_Aft", "essm", new Vector3(0, 10, 20), 180);
        Socket("Mk38_S", "mk38", new Vector3(5, 8, 0), 90);
        Socket("Torpedo_Test", "svtt", new Vector3(-5, 8, 0), 0);
        const string navRadarPath = "res://assets/radars/navradar/navradar.gltf";
        var navRadar = ResourceLoader.Exists(navRadarPath) && GD.Load<PackedScene>(navRadarPath) is PackedScene navScene
            ? navScene.Instantiate<Node3D>() : null;
        if (navRadar != null) model.AddChild(navRadar);
        var rig = new ModelRig { Name = "ModelRig", Model = model, MountsDir = "" };
        ship.AddChild(rig);

        var navRot = model.FindChild("NavRadar_Rot", true, false) as Node3D;
        var navBase = model.FindChild("NavRadar_Base", true, false) as Node3D;
        Check(navRadar != null, "navigation radar glTF loads");
        Check(navRot != null && navBase != null, "navigation radar rotating and fixed nodes found");
        if (navRot != null && navBase != null)
        {
            float navStart = navRot.Rotation.Y;
            rig._Process(0.5);
            float expected = -24f / 60f * Mathf.Tau * 0.5f;
            Check(Mathf.Abs(navRot.Rotation.Y - navStart - expected) < 0.0001f,
                $"navigation radar advances at 24 RPM (delta {navRot.Rotation.Y - navStart})");
            Check(navBase.Basis.IsEqualApprox(Basis.Identity), "navigation radar base remains stationary");
        }

        Check(rig.Mounts.ContainsKey("RAM_Fwd") && rig.Mounts["RAM_Fwd"].Train != null && rig.Mounts["RAM_Fwd"].Elev != null, "RAM_Fwd train and elevation found under its socket");
        Check(rig.Mounts.ContainsKey("ESSM_Aft") && rig.Mounts.ContainsKey("Mk38_S"), "ESSM_Aft and Mk38_S found");
        Check(rig.MountKinds.TryGetValue("RAM_Fwd", out var rk) && rk == "ram", "kind recorded per mount");
        Check(rig.Mounts.TryGetValue("RAM_Fwd", out var ram) && ram.L.ElevMin == -25f && ram.L.ElevMax == 80f, "RAM_Fwd limits from the kind default file");
        Check(model.FindChild("RAM_Fwd_Muzzle_21", true, false) is Node3D, "RAM_Fwd has 21 renamed muzzles");
        Check(model.FindChild("ESSM_Aft_Muzzle_08", true, false) is Node3D, "ESSM_Aft has 8 renamed muzzles");
        Check(rig.Mounts.TryGetValue("Torpedo_Test", out var torpedo) && torpedo.Train != null && torpedo.Elev == null,
            "SVTT train found with fixed elevation under its socket");
        Check(torpedo != null && torpedo.L.TrainMin == -90f && torpedo.L.TrainMax == 90f && torpedo.L.TrainSpeed == 20f,
            "SVTT limits and slew rate from the kind default file");
        Check(model.FindChild("Torpedo_Test_Muzzle_3", true, false) is Node3D, "SVTT has three renamed muzzles");
        Check(model.FindChild("MOUNT_Train", true, false) == null, "no MOUNT token left after renaming");

        // train 0.25 = 90 deg clockwise from above: the RAM muzzle (stowed toward -Z) points to +X (starboard)
        rig.SetMount("RAM_Fwd", 0.25f, 0f, instant: true);
        var mz = model.FindChild("RAM_Fwd_Muzzle_01", true, false) as Node3D;
        Vector3 fwd = mz != null ? -mz.GlobalTransform.Basis.Z : Vector3.Zero;
        Check(fwd.X > 0.95f, $"RAM_Fwd at train 0.25 points to starboard (muzzle forward {fwd})");
        rig.SetMount("Torpedo_Test", 0.25f, 0f, instant: true);
        var tm = model.FindChild("Torpedo_Test_Muzzle_1", true, false) as Node3D;
        Vector3 tf = tm != null ? -tm.GlobalTransform.Basis.Z : Vector3.Zero;
        Check(tf.X > 0.95f, $"SVTT train +90 deg points to starboard (muzzle forward {tf})");
        rig.SetMount("Torpedo_Test", -0.25f, 0f, instant: true);
        tf = tm != null ? -tm.GlobalTransform.Basis.Z : Vector3.Zero;
        Check(tf.X < -0.95f, $"SVTT train -90 deg points to port (muzzle forward {tf})");
        // Mk38_S socket is turned 90: its stowed muzzle already points to starboard
        rig.SetMount("Mk38_S", 0f, 0f, instant: true);
        var gm = model.FindChild("Mk38_S_Muzzle_01", true, false) as Node3D;
        Vector3 gf = gm != null ? -gm.GlobalTransform.Basis.Z : Vector3.Zero;
        Check(gf.X > 0.95f, $"Mk38_S stows along its socket heading (muzzle forward {gf})");
        rig.SetMount("Mk38_S", 0f, 1f, instant: true);
        gf = gm != null ? -gm.GlobalTransform.Basis.Z : Vector3.Zero;
        Check(Mathf.Abs(Mathf.RadToDeg(Mathf.Asin(gf.Y)) - 40f) < 0.5f, $"Mk38_S elevation 1 = +40 deg (muzzle forward {gf})");

        // swap the forward RAM for a Mk 38 at runtime, then back
        rig.SetMount("RAM_Fwd", 0.1f, 0.5f, instant: true);
        Check(rig.SwapMount("RAM_Fwd", "mk38"), "SwapMount RAM_Fwd -> mk38");
        Check(rig.Mounts.TryGetValue("RAM_Fwd", out var swapped) && swapped.L.ElevMax == 40f, "swapped mount uses the Mk 38 limits");
        Check(swapped != null && Mathf.IsEqualApprox(swapped.Train01, 0.1f) && Mathf.IsEqualApprox(swapped.Elev01, 0.5f), "swap keeps the commanded train and elevation");
        int muzzles = 0;
        foreach (Node n in model.FindChildren("RAM_Fwd_Muzzle_*", "", true, false)) if (!n.IsQueuedForDeletion()) muzzles++;
        Check(muzzles == 1, $"old module removed ({muzzles} muzzle(s) left on RAM_Fwd)");
        Check(rig.SwapMount("RAM_Fwd", "ram") && rig.MountKinds["RAM_Fwd"] == "ram", "swap back to ram");
        Check(!rig.SwapMount("NoSuchMount", "ram"), "unknown socket refused");

        GD.Print(failed == 0 ? "=== Mount modules self-test: ALL PASSED ===" : $"=== Mount modules self-test: {failed} FAILED ===");
        GameQuit.Request(tree, failed == 0 ? 0 : 1);
    }
}
