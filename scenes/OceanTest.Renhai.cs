using System.Linq;
using System.Threading.Tasks;
using Godot;
using NavalWargame.Ships;
using NavalWargame.World;

namespace NavalWargame.Scenes;

/// <summary>
/// `--capture-renhai <tag>`: Type 055 Renhai (tools/blender/renhai) look shots in slot 0. Takeru's reference angles
/// (ref2 port bow low, ref3 port bow high, ref4 starboard broadside, ref5 from above, ref6 stern quarter, ref7 hangar
/// roof), RTS heights, far LOD, Dragon Eye faces close, then the working parts: roll-up hangar doors closed, half and
/// open (hangars seen through), boat bay doors, VLS lids open, hull numbers. Weapon mounts are sockets only (modules
/// fitted in game when their models exist). SHOTS=abc picks shots; the last argument is the tag.
/// </summary>
public partial class OceanTest
{
    private async Task RunRenhaiCapture()
    {
        await WaitFrames(30);
        string[] args = OS.GetCmdlineUserArgs();
        string tag = args.Length > 1 ? args[^1] : "rh1";
        string only = System.Environment.GetEnvironmentVariable("SHOTS") ?? "";
        bool Want(string k) => only == "" || only.Contains(k);
        _rig.HoldFocusY = true;
        Ship s = _ships[Ddg51Index];
        ModelRig rig = s.Rig;
        foreach (var m in rig.Mounts.Values) GD.Print($"mount {m.Name}: train={(m.Train != null)} elev={(m.Elev != null)}");
        foreach (var g in rig.DeployGroups) GD.Print($"deploy group {g}");
        Vector3 f = s.Forward, r = f.Cross(Vector3.Up).Normalized(), up = Vector3.Up;
        Vector3 C() => s.GlobalPosition;
        float YawFrom(Vector3 view) => YawTo(-view);     // camera on the far side of the view direction, looking along it

        if (Want("a")) await Shot($"{tag}_a_ref2_portbow_low", C() + f * 10f + up * 8f, YawFrom(-f * 0.82f + r * 0.57f), 210f, -6f);
        if (Want("b")) await Shot($"{tag}_b_ref3_portbow_high", C() + up * 6f, YawFrom(-f * 0.8f + r * 0.6f), 260f, -30f);
        if (Want("c")) await Shot($"{tag}_c_ref4_stbd", C() + up * 8f, YawFrom(-r), 330f, -18f);
        if (Want("d")) await Shot($"{tag}_d_ref5_above", C() + up * 6f, YawFrom(f * 0.35f + r * 0.2f), 330f, -66f);
        if (Want("e")) await Shot($"{tag}_e_ref6_stern", C() - f * 70f + up * 7f, YawFrom(f * 0.85f + r * 0.4f), 90f, -8f);
        if (Want("f")) await Shot($"{tag}_f_ref7_hangar_roof", C() - f * 50f + up * 11f, YawFrom(f * 0.9f + r * 0.35f), 45f, -22f);
        if (Want("g")) await Shot($"{tag}_g_rts300", C(), YawFrom(-f - r * 0.8f), 420f);
        if (Want("h")) await Shot($"{tag}_h_rts600", C(), YawFrom(f * 0.4f - r), 800f);
        if (Want("i")) await Shot($"{tag}_i_far", C(), YawFrom(-f - r * 0.8f), 2300f);
        if (Want("j")) await Shot($"{tag}_j_dragon_eye", C() + f * 18f + up * 15f, YawFrom(-f * 0.75f + r * 0.66f), 60f, -8f);
        if (Want("k")) await Shot($"{tag}_k_mast_aft_arrays", C() + f * 11f + up * 17f, YawFrom(f * 0.6f + r * 0.8f), 55f, -12f);
        if (Want("l"))   // roll-up hangar doors: closed, half, open (hangars seen through), from astern
        {
            Vector3 hf = C() - f * 63f + up * 7f;
            float[] v = { 0f, 0.5f, 1f };
            for (int k = 0; k < 3; k++)
            {
                rig.SetDeploy("HangarDoor_P", v[k], true); rig.SetDeploy("HangarDoor_S", v[k], true);
                await Shot($"{tag}_l{k}_hangars_{(int)(v[k] * 100)}", hf, YawFrom(f * 0.95f + r * 0.3f), 34f, -8f);
            }
            await Shot($"{tag}_l3_hangar_inside", hf + f * 4f, YawFrom(f * 0.97f - r * 0.24f), 18f, -4f);
            rig.SetDeploy("HangarDoor_P", 0f, true); rig.SetDeploy("HangarDoor_S", 0f, true);
        }
        if (Want("m"))   // VLS lids open, both fields
        {
            rig.SetDeploy("VLS_F", 1f, true); rig.SetDeploy("VLS_A", 1f, true);
            await Shot($"{tag}_m_vls_f_open", C() + f * 47f + up * 8f, YawFrom(-f * 0.6f + r * 0.6f), 30f, -38f);
            await Shot($"{tag}_m2_vls_a_open", C() - f * 34f + up * 7f, YawFrom(f * 0.5f + r * 0.7f), 28f, -38f);
            rig.SetDeploy("VLS_F", 0f, true); rig.SetDeploy("VLS_A", 0f, true);
        }
        if (Want("n"))   // starboard boat bay door open
        {
            rig.SetDeploy("BoatBay_S", 1f, true);
            await Shot($"{tag}_n_boatbay_open", C() + f * 3f + up * 9f, YawFrom(-r * 0.95f - f * 0.3f), 26f, -10f);
            rig.SetDeploy("BoatBay_S", 0f, true);
        }
        if (Want("p"))   // hull numbers: bow and flight deck
        {
            foreach (var d in s.Markings?.Decals ?? Enumerable.Empty<Decal>()) GD.Print($"renhai mark {d.Name} at {d.GlobalPosition}");
            await Shot($"{tag}_p_bow_number", C() + f * 74f + up * 3f, YawFrom(r * 0.95f - f * 0.3f), 45f, -6f);
            await Shot($"{tag}_p2_deck_number", C() - f * 84f + up * 5f, YawFrom(f), 50f, -42f);
        }
        _rig.HoldFocusY = false;
        GameQuit.Request(GetTree());
    }
}
