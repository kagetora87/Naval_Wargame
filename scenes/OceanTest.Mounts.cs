using System.Threading.Tasks;
using Godot;
using NavalWargame.Ships;
using NavalWargame.World;

namespace NavalWargame.Scenes;

/// <summary>
/// `--capture-mounts <tag>` (puts the DDG in slot 0): look shots of the swappable mount modules (tools/blender/mounts,
/// docs/workflows/mount-modules.md) on a real ship. The DDG's two Mk 38s are its own sockets; a RAM and an ESSM are
/// fitted for the shots on two extra sockets on its flight deck (runtime ModelRig.SwapMount, the same call a game
/// refit would use). The ship is stopped so close-ups frame the mounts. SHOTS=abc picks shots; the last argument is
/// the tag. Shots mirror Takeru's reference photos in docs/reference/mounts/ (o-q: the CIWS module on the DDG).
/// </summary>
public partial class OceanTest
{
    private async Task RunMountsCapture()
    {
        await WaitFrames(30);
        string[] args = OS.GetCmdlineUserArgs();
        string tag = args.Length > 1 ? args[^1] : "m1";
        string only = System.Environment.GetEnvironmentVariable("SHOTS") ?? "";
        bool Want(string k) => only == "" || only.Contains(k);
        _rig.HoldFocusY = true;
        Ship s = _ships[Ddg51Index];
        ModelRig rig = s.Rig;
        s.Speed = 0f; s.TargetSpeed = 0f;
        if (s.Handling != null) { s.Handling.Speed = 0f; s.Handling.OrderedSpeed = 0f; }

        // test sockets on the flight deck (model space: Blender x, z, -y): RAM to port, ESSM to starboard aft
        Node3D AddSocket(string name, Vector3 blender, float yawDeg)
        {
            var sock = new Node3D { Name = Ships.Mounts.MountModules.SocketPrefix + name, Position = new Vector3(blender.X, blender.Z, -blender.Y),
                                    Rotation = new Vector3(0f, -Mathf.DegToRad(yawDeg), 0f) };
            rig.Model.AddChild(sock);
            return sock;
        }
        AddSocket("RAM_Test", new Vector3(-4.0f, -61.5f, 3.72f), 0f);
        AddSocket("ESSM_Test", new Vector3(4.2f, -69.0f, 3.72f), 0f);
        GD.Print($"mounts: swap RAM_Test -> ram {rig.SwapMount("RAM_Test", "ram")}, ESSM_Test -> essm {rig.SwapMount("ESSM_Test", "essm")}");
        foreach (var kv in rig.MountKinds) GD.Print($"mount module {kv.Key} = {kv.Value}");
        await WaitSeconds(1.5f);

        Vector3 f = s.Forward, r = f.Cross(Vector3.Up).Normalized(), up = Vector3.Up;
        Vector3 At(string mount, float h) => (rig.Model.FindChild(Ships.Mounts.MountModules.SocketPrefix + mount, true, false) as Node3D).GlobalPosition + up * h;
        // camera offset direction from the focus (horizontal), as a yaw
        float From(Vector3 dir) => YawTo(new Vector3(dir.X, 0f, dir.Z));

        // RAM: ref1 (low front-port quarter, box at about +15 deg), ref2 (rear-starboard quarter, slightly above)
        if (Want("a")) { rig.SetMount("RAM_Test", 0f, 0.19f, true); await Shot($"{tag}_a_ram_ref1", At("RAM_Test", 1.6f), From(f * 0.75f - r * 0.65f), 7.5f, -6f); }
        if (Want("b")) { rig.SetMount("RAM_Test", 0.97f, 0.12f, true); await Shot($"{tag}_b_ram_ref2", At("RAM_Test", 1.6f), From(-f * 0.6f + r * 0.8f), 8f, -16f); }
        if (Want("c")) { rig.SetMount("RAM_Test", 0f, 0f, true); await Shot($"{tag}_c_ram_side", At("RAM_Test", 1.4f), From(-r), 8f, -10f); }
        // ESSM: ref1 (front-starboard quarter from above)
        if (Want("d")) { rig.SetMount("ESSM_Test", 0f, 0f, true); await Shot($"{tag}_d_essm_ref1", At("ESSM_Test", 1.8f), From(f * 0.8f + r * 0.6f), 10f, -30f); }
        if (Want("e")) await Shot($"{tag}_e_essm_side", At("ESSM_Test", 1.6f), From(r), 10f, -8f);
        if (Want("f")) { rig.SetMount("ESSM_Test", 0.1f, 0.6f, true); await Shot($"{tag}_f_essm_raised", At("ESSM_Test", 1.8f), From(f * 0.5f + r), 11f, -14f); rig.SetMount("ESSM_Test", 0f, 0f, true); }
        // Mk 38: ref1 (port side, from aft and above, gun along the rail), ref2 (side), raised
        if (Want("g")) { rig.SetMount("Mk38_S", 0f, 0.05f, true); await Shot($"{tag}_g_mk38_ref1", At("Mk38_S", 1.1f), From(-f * 0.9f + r * 0.1f), 4.5f, -12f); }
        if (Want("h")) await Shot($"{tag}_h_mk38_ref2", At("Mk38_S", 1.0f), From(-f * 0.15f + r), 4.5f, -6f);
        if (Want("i")) { rig.SetMount("Mk38_S", 0.95f, 1f, true); await Shot($"{tag}_i_mk38_raised", At("Mk38_S", 1.0f), From(f * 0.2f + r), 5f, -10f); rig.SetMount("Mk38_S", 0f, 0f, true); }
        // RTS heights: whole ship with the fitted modules
        if (Want("j")) await Shot($"{tag}_j_rts300_aft", s.GlobalPosition - f * 40f, From(-f * 0.4f + r), 300f, -35f);
        if (Want("k")) await Shot($"{tag}_k_rts120_aft", At("RAM_Test", 0f) + r * 4f, From(-f * 0.6f - r), 120f, -30f);
        if (Want("l")) await Shot($"{tag}_l_rts600", s.GlobalPosition, From(-f - r * 0.8f), 600f);
        // live swap: the RAM socket refitted with a Mk 38, then back
        if (Want("m"))
        {
            rig.SwapMount("RAM_Test", "mk38");
            await Shot($"{tag}_m_swapped_mk38", At("RAM_Test", 1.0f), From(f * 0.6f - r), 6f, -14f);
            rig.SwapMount("RAM_Test", "ram");
        }
        // Nulka Mk 53 launchers (weapons/nulka/NulkaLauncher.cs), moved off the starboard RHIB to the 01 level by the SRBOC
        if (Want("n"))
        {
            Vector3 nk = rig.Model.ToGlobal(new Vector3(7.95f, 9.1f, -4.6f));
            await Shot($"{tag}_n_nulka_stbd", nk + up * 1f, From(r * 0.8f - f * 0.6f), 9f, -22f);
            await Shot($"{tag}_n2_boats_stbd", rig.Model.ToGlobal(new Vector3(7.6f, 6.6f, 19f)), From(r + f * 0.2f), 22f, -25f);
        }
        // CIWS module (weapons/ciws/CiwsMount.cs loads assets/mounts/ciws): ref1 (low front-port quarter, looking up),
        // ref2 (starboard side from aft, slightly above), and the aft mount from the flight deck at RTS-ish height
        Vector3 Ciws(string n, float h) => (rig.Model.FindChild(n, true, false) as Node3D).GlobalPosition + up * h;
        if (Want("o")) await Shot($"{tag}_o_ciws_ref1", Ciws("CIWS_Fwd", 2.6f), From(f * 0.8f - r * 0.6f), 6.5f, 14f);
        if (Want("p")) await Shot($"{tag}_p_ciws_ref2", Ciws("CIWS_Aft", 2.4f), From(-f * 0.5f + r * 0.9f), 8f, -8f);
        if (Want("q")) await Shot($"{tag}_q_ciws_fwd_above", Ciws("CIWS_Fwd", 2.0f), From(f * 0.6f + r * 0.8f), 12f, -28f);
        GameQuit.Request(GetTree());
    }
}
