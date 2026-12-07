using System;
using Godot;
using NavalWargame.Ships;
using NavalWargame.Weapons;
using NavalWargame.Weapons.Ciws;
using NavalWargame.Weapons.Gun;
using NavalWargame.Weapons.Sm6;
using NavalWargame.Weapons.Torpedo;
using NavalWargame.World;

namespace NavalWargame.Dev.Type054b;

/// <summary>
/// Headless self-test (`--type054b-weapons-selftest`) verifying all 7 PLAN Type 054B (Jiangkai III)
/// weapon systems, `.tres` settings/warhead/part resources, AAA HHQ-10 &amp; HHQ-16 glTF assets,
/// and exact rig node bindings from `docs/specs/type054b_design_spec.md`.
/// </summary>
public static class Type054bWeaponsSelfTest
{
    public static void Run(SceneTree tree)
    {
        int failed = 0;
        void Check(bool ok, string msg)
        {
            if (ok) GD.Print($"  [PASS] {msg}");
            else { GD.PrintErr($"  [FAIL] {msg}"); failed++; }
        }

        GD.Print("=== Type 054B (Jiangkai III) Weapons & Assets Self-Test ===");

        // 1. Verify AAA HHQ-10 & HHQ-16 + YJ-83 glTF assets load cleanly with required runtime nodes
        Check(ResourceLoader.Exists("res://assets/weapons/hhq10/hhq10.gltf"), "HHQ-10 glTF exists");
        var hhq10Scene = GD.Load<PackedScene>("res://assets/weapons/hhq10/hhq10.gltf")?.Instantiate<Node3D>();
        Check(hhq10Scene != null, "HHQ-10 glTF instantiates");
        if (hhq10Scene != null)
        {
            Check(hhq10Scene.FindChild("Nozzle", true, false) is Node3D, "HHQ-10 has Nozzle empty");
            Check(hhq10Scene.FindChild("HHQ10_Far", true, false) is MeshInstance3D, "HHQ-10 has HHQ10_Far LOD");
            bool allFins = true;
            for (int i = 1; i <= 4; i++)
                allFins &= hhq10Scene.FindChild($"HHQ10_Fin_{i}", true, false) is Node3D;
            Check(allFins, "HHQ-10 has hinged HHQ10_Fin_1..4");
            hhq10Scene.QueueFree();
        }

        Check(ResourceLoader.Exists("res://assets/weapons/hhq16/hhq16.gltf"), "HHQ-16 glTF exists");
        var hhq16Scene = GD.Load<PackedScene>("res://assets/weapons/hhq16/hhq16.gltf")?.Instantiate<Node3D>();
        Check(hhq16Scene != null, "HHQ-16 glTF instantiates");
        if (hhq16Scene != null)
        {
            Check(hhq16Scene.FindChild("Exhaust_Sustainer", true, false) is Node3D, "HHQ-16 has Exhaust_Sustainer empty");
            Check(hhq16Scene.FindChild("Nozzle", true, false) is Node3D, "HHQ-16 has Nozzle empty");
            Check(hhq16Scene.FindChild("HHQ16_Far", true, false) is MeshInstance3D, "HHQ-16 has HHQ16_Far LOD");
            hhq16Scene.QueueFree();
        }

        Check(ResourceLoader.Exists("res://assets/weapons/yj83/yj83.gltf"), "YJ-83 glTF exists");

        // 2. Verify all 7 Type 054B weapon .tres resources + warheads + gun parts
        var hhq10Set = PointDefenceSettings.Load(Type054bWeaponSuite.Hhq10SettingsPath);
        Check(hhq10Set.CellCount == 24 && hhq10Set.MaxSpeed >= 800f && hhq10Set.Warhead != null,
            $"HHQ-10 settings loaded (24 cells, {hhq10Set.MaxSpeed:0} m/s, warhead={hhq10Set.Warhead?.DisplayName})");

        var hhq16Set = Sm6Settings.Load(Type054bWeaponSuite.Hhq16SettingsPath);
        Check(hhq16Set.SingleStage && hhq16Set.MaxRange >= 60000f && hhq16Set.Warhead != null,
            $"HHQ-16B settings loaded (SingleStage={hhq16Set.SingleStage}, range={hhq16Set.MaxRange:0} m, warhead={hhq16Set.Warhead?.DisplayName})");

        var ciwsSet = CiwsSettings.Load(Type054bWeaponSuite.Ciws1130SettingsPath);
        Check(ciwsSet.RoundsPerMinute >= 9500f && ciwsSet.MaxFireRange >= 2400f && string.IsNullOrEmpty(ciwsSet.ModelPath),
            $"Type 1130 CIWS settings loaded ({ciwsSet.RoundsPerMinute:0} rpm, {ciwsSet.MaxFireRange:0} m, built-in mount)");

        var gunSet = GD.Load<NavalGunSettings>(Type054bWeaponSuite.Gun100SettingsPath);
        Check(gunSet != null && gunSet.Projectile != null && gunSet.Projectile.Calibre >= 99f && gunSet.MountPart != null && gunSet.MagazinePart != null && gunSet.Warhead != null,
            $"H/PJ-87 100 mm gun settings & parts loaded ({gunSet?.Projectile?.Calibre:0} mm, {gunSet?.MountPart?.RateOfFire:0} rpm, {gunSet?.MagazinePart?.Capacity} ready)");

        var yj83Set = GD.Load<NsmSettings>(Type054bWeaponSuite.Yj83jSettingsPath);
        Check(yj83Set != null && yj83Set.MaxRange >= 150000f && yj83Set.Warhead != null && string.IsNullOrEmpty(yj83Set.LauncherModelPath),
            $"YJ-83J settings loaded ({yj83Set?.MaxRange:0} m, warhead={yj83Set?.Warhead?.DisplayName}, built-in quad boxes)");

        var chaffSet = GD.Load<ChaffSettings>(Type054bWeaponSuite.Chaff726SettingsPath);
        Check(chaffSet != null && chaffSet.RoundsPerResponse == 2 && chaffSet.SeductionChance > 0.5f,
            $"Type 726-4 chaff settings loaded ({chaffSet?.DisplayName}, {chaffSet?.RoundsPerResponse} rds/salvo)");

        var yu7Set = TorpedoSettings.Load(Type054bWeaponSuite.Yu7SettingsPath);
        Check(yu7Set != null && yu7Set.MaxRangeMeters >= 9000f && yu7Set.Warhead != null,
            $"Yu-7 324 mm torpedo settings loaded ({yu7Set?.AttackSpeedKnots:0} kt, {yu7Set?.MaxRangeMeters:0} m, warhead={yu7Set?.Warhead?.DisplayName})");

        // 3. Instantiate the REAL Type 054B (Jiangkai III) model & attach all 7 weapon systems
        var root = new Node3D { Name = "TestWorld054B" };
        tree.Root.AddChild(root);

        var ship = new Ship { Name = "FFG_545_Luohe", Side = 1, Length = 147f, Beam = 17.4f };
        Node3D model = ResourceLoader.Exists("res://assets/ships/type054b/type054b.gltf")
            ? GD.Load<PackedScene>("res://assets/ships/type054b/type054b.gltf")?.Instantiate<Node3D>()
            : null;
        Check(model != null, "Real Type 054B glTF (res://assets/ships/type054b/type054b.gltf) instantiates");
        model ??= BuildSynthetic054bModel();
        ship.AddChild(model);
        var rig = new ModelRig { Name = "ModelRig", Model = model, Ship = ship, MountsDir = "res://ships/mounts/type054b/" };
        typeof(Ship).GetProperty(nameof(Ship.Rig))!.SetValue(ship, rig);
        ship.AddChild(rig);
        root.AddChild(ship);

        var suite = Type054bWeaponSuite.Attach(ship, root);

        Check(suite.Gun100 != null && suite.Gun100.Rounds == 60, $"Gun100 rigged ({suite.Gun100?.Rounds} ready rounds)");
        Check(suite.Hhq16Vls != null && suite.Hhq16Vls.Ready == 32, $"HHQ-16B VLS rigged ({suite.Hhq16Vls?.Ready}/32 cells)");
        Check(rig.SetCover("VLS_Cover_01", 1f, instant: true), "Individual VLS cell lid (VLS_Cover_01) opens independently via ModelRig.SetCover");
        Check(suite.Type1130Ciws != null && suite.Type1130Ciws.AmmoRemaining == 1280, $"Type 1130 CIWS rigged ({suite.Type1130Ciws?.AmmoRemaining} rounds)");
        Check(suite.Hhq10 != null && suite.Hhq10.Ready == 24, $"HHQ-10 rigged ({suite.Hhq10?.Ready}/24 cells)");
        Check(suite.Yj83j != null && suite.Yj83j.Cells.Count == 8, $"YJ-83J quad boxes rigged ({suite.Yj83j?.Cells.Count}/8 cells)");
        if (suite.Yj83j != null && suite.Yj83j.Cells.Count == 8)
        {
            Vector3 axS = NsmLauncher.Axis(suite.Yj83j.Cells[0]);
            Vector3 axP = NsmLauncher.Axis(suite.Yj83j.Cells[4]);
            Check(axS.X > 0.9f && axS.Y > 0.2f && axP.X < -0.9f && axP.Y > 0.2f,
                $"YJ-83J crossed quad-box firing axes valid (S={axS:0.00}, P={axP:0.00})");
        }
        Check(suite.Type726Chaff != null && suite.Type726Chaff.Ready == 48, $"Type 726-4 chaff rigged ({suite.Type726Chaff?.Ready}/48 tubes)");
        Check(suite.Yu7Torpedoes != null && suite.Yu7Torpedoes.RemainingRounds == 6, $"Yu-7 324 mm torpedoes rigged ({suite.Yu7Torpedoes?.RemainingRounds}/6 tubes)");

        root.QueueFree();

        GD.Print(failed == 0
            ? "=== Type 054B Weapons Self-Test: ALL PASSED ==="
            : $"=== Type 054B Weapons Self-Test: {failed} FAILED ===");
        GameQuit.Request(tree, failed == 0 ? 0 : 1);
    }

    private static Node3D BuildSynthetic054bModel()
    {
        var m = new Node3D { Name = "Type054B_Synthetic" };

        void AddMount(string name, bool withRadarEo = false)
        {
            var anchor = new Node3D { Name = name };
            var tr = new Node3D { Name = $"{name}_Train" };
            var el = new Node3D { Name = $"{name}_Elev" };
            var mz = new Node3D { Name = $"{name}_Muzzle", Position = new Vector3(0f, 0f, -2.5f) };
            el.AddChild(mz);
            tr.AddChild(el);
            if (withRadarEo)
            {
                tr.AddChild(new Node3D { Name = $"{name}_Radar_Elev" });
                tr.AddChild(new Node3D { Name = $"{name}_EO_Elev" });
            }
            anchor.AddChild(tr);
            m.AddChild(anchor);
        }

        AddMount("Gun100");
        AddMount("CIWS", withRadarEo: true);
        AddMount("HHQ10");
        AddMount("Decoy_P");
        AddMount("Decoy_S");

        var vls = new Node3D { Name = "VLS" };
        for (int k = 1; k <= 32; k++)
        {
            vls.AddChild(new Node3D { Name = $"VLS_Cell_{k:00}" });
            var cov = new Node3D { Name = $"VLS_Cover_{k:00}" };
            cov.AddChild(new Node3D { Name = $"VLS_Lid_{k:00}" });
            vls.AddChild(cov);
        }
        m.AddChild(vls);

        foreach (string side in new[] { "YJ83_P", "YJ83_S" })
            for (int k = 1; k <= 4; k++)
            {
                m.AddChild(new Node3D { Name = $"{side}_Muzzle_{k}" });
                m.AddChild(new Node3D { Name = $"{side}_Cover_{k}" });
            }

        foreach (string side in new[] { "Torpedo_P", "Torpedo_S" })
            for (int k = 1; k <= 3; k++)
                m.AddChild(new Node3D { Name = $"{side}_Muzzle_{k}" });

        return m;
    }
}
