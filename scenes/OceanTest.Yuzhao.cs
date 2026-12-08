using System.Linq;
using System.Threading.Tasks;
using Godot;
using NavalWargame.Ships;
using NavalWargame.World;

namespace NavalWargame.Scenes;

/// <summary>
/// `--capture-yuzhao <tag>`: Type 071 Yuzhao LPD (tools/blender/yuzhao) look shots in the big-deck slot. Takeru's
/// reference angles (ref14 port broadside, ref13 from above, ref1 port quarter, ref3 port bow, ref12 high), RTS
/// heights, far LOD, mast close, then the working parts: roll-up hangar doors closed/half/open (hangar seen
/// through), the stern well deck gate closed/half/open and the well deck interior from astern, hull numbers.
/// Weapon mounts are sockets only (modules fitted when they exist). SHOTS=abc picks shots; the last argument is the tag.
/// </summary>
public partial class OceanTest
{
    private async Task RunYuzhaoCapture()
    {
        await WaitFrames(30);
        string[] args = OS.GetCmdlineUserArgs();
        string tag = args.Length > 1 ? args[^1] : "yz1";
        string only = System.Environment.GetEnvironmentVariable("SHOTS") ?? "";
        bool Want(string k) => only == "" || only.Contains(k);
        _rig.HoldFocusY = true;
        Ship s = _ships[LhaIndex];
        ModelRig rig = s.Rig;
        foreach (var m in rig.Mounts.Values) GD.Print($"mount {m.Name}: train={(m.Train != null)} elev={(m.Elev != null)}");
        foreach (var g in rig.DeployGroups) GD.Print($"deploy group {g}");
        Vector3 f = s.Forward, r = f.Cross(Vector3.Up).Normalized(), up = Vector3.Up;
        Vector3 C() => s.GlobalPosition;
        float YawFrom(Vector3 view) => YawTo(-view);     // camera on the far side of the view direction, looking along it

        if (Want("a")) await Shot($"{tag}_a_ref14_port", C() + up * 9f, YawFrom(r), 340f, -5f);
        if (Want("b")) await Shot($"{tag}_b_ref13_top", C() + up * 6f, YawFrom(r * 0.15f + f * 0.02f), 330f, -82f);
        if (Want("c")) await Shot($"{tag}_c_ref1_portquarter", C() - f * 15f + up * 8f, YawFrom(f * 0.72f + r * 0.7f), 270f, -14f);
        if (Want("d")) await Shot($"{tag}_d_ref3_portbow", C() + f * 15f + up * 8f, YawFrom(-f * 0.8f + r * 0.6f), 270f, -12f);
        if (Want("e")) await Shot($"{tag}_e_ref12_high", C() + up * 8f, YawFrom(f * 0.55f - r * 0.83f), 330f, -40f);
        if (Want("g")) await Shot($"{tag}_g_rts300", C(), YawFrom(-f - r * 0.8f), 420f);
        if (Want("h")) await Shot($"{tag}_h_rts600", C(), YawFrom(f * 0.4f - r), 800f);
        if (Want("i")) await Shot($"{tag}_i_far", C(), YawFrom(-f - r * 0.8f), 2600f);
        if (Want("j")) await Shot($"{tag}_j_bridge_mast", C() + f * 32f + up * 24f, YawFrom(-f * 0.6f + r * 0.8f), 75f, -10f);
        if (Want("k")) await Shot($"{tag}_k_stern", C() - f * 100f + up * 6f, YawFrom(f * 0.94f + r * 0.34f), 80f, -8f);
        if (Want("m")) await Shot($"{tag}_m_gun_fwd", C() + f * 64f + up * 14f, YawFrom(-f * 0.55f + r * 0.83f), 26f, -14f);
        if (Want("n")) await Shot($"{tag}_n_ciws_fwd_director", C() + f * 2f + up * 18f, YawFrom(-f * 0.3f + r * 0.95f), 30f, -16f);
        if (Want("o")) await Shot($"{tag}_o_ciws_aft_director", C() - f * 31f + up * 19f, YawFrom(f * 0.5f + r * 0.86f), 32f, -18f);
        if (Want("l"))   // roll-up hangar doors: closed, half, open (hangar seen through), from astern over the flight deck
        {
            Vector3 hf = C() - f * 40f + up * 14f;
            float[] v = { 0f, 0.5f, 1f };
            for (int k = 0; k < 3; k++)
            {
                rig.SetDeploy("HangarDoor_P", v[k], true); rig.SetDeploy("HangarDoor_S", v[k], true);
                await Shot($"{tag}_l{k}_hangar_{(int)(v[k] * 100)}", hf, YawFrom(f * 0.95f + r * 0.3f), 42f, -9f);
            }
            await Shot($"{tag}_l3_hangar_inside", hf + f * 5f, YawFrom(f * 0.97f - r * 0.24f), 20f, -4f);
            rig.SetDeploy("HangarDoor_P", 0f, true); rig.SetDeploy("HangarDoor_S", 0f, true);
        }
        if (Want("w"))   // stern well deck gate: closed, half, open, then the well deck seen from astern
        {
            Vector3 st = C() - f * 104f + up * 5f;
            float[] v = { 0f, 0.5f, 1f };
            for (int k = 0; k < 3; k++)
            {
                rig.SetDeploy("WellGate", v[k], true);
                await Shot($"{tag}_w{k}_wellgate_{(int)(v[k] * 100)}", st, YawFrom(f * 0.9f + r * 0.44f), 55f, -10f);
            }
            await Shot($"{tag}_w3_well_inside", C() - f * 95f + up * 4.5f, YawFrom(f), 40f, -4f);
            await Shot($"{tag}_w4_well_high", C() - f * 96f + up * 9f, YawFrom(f), 70f, -22f);
            rig.SetDeploy("WellGate", 0f, true);
        }
        if (Want("p"))   // hull numbers: bow and flight deck
        {
            foreach (var d in s.Markings?.Decals ?? Enumerable.Empty<Decal>()) GD.Print($"yuzhao mark {d.Name} at {d.GlobalPosition}");
            await Shot($"{tag}_p_bow_number", C() + f * 86f + up * 5f, YawFrom(r * 0.95f - f * 0.3f), 55f, -6f);
            await Shot($"{tag}_p2_deck_number", C() - f * 90f + up * 10f, YawFrom(f), 55f, -42f);
        }
        _rig.HoldFocusY = false;
        GameQuit.Request(GetTree());
    }
}
