using System.Linq;
using System.Threading.Tasks;
using Godot;
using NavalWargame.Ships;
using NavalWargame.World;

namespace NavalWargame.Scenes;

/// <summary>
/// `--capture-luyang3 <tag>`: Type 052D Luyang III (tools/blender/luyang3) look shots in slot 0. Takeru's model-render
/// angles (ref2 port bow, ref1 starboard bow from above, ref9 port broadside, ref11 from above, ref8 stern, ref4 hangar
/// quarter), RTS heights, far LOD, bridge and array faces close, mast and funnel, then the working parts: roll-up hangar
/// door closed, half and open (hangar seen through), VLS lids open, boat bay shutter, torpedo door, hull numbers.
/// Weapons and big sensors are sockets (modules fitted in game when they exist). SHOTS=abc picks shots; last argument = tag.
/// </summary>
public partial class OceanTest
{
    private async Task RunLuyang3Capture()
    {
        await WaitFrames(30);
        string[] args = OS.GetCmdlineUserArgs();
        string tag = args.Length > 1 ? args[^1] : "ly1";
        string only = System.Environment.GetEnvironmentVariable("SHOTS") ?? "";
        bool Want(string k) => only == "" || only.Contains(k);
        _rig.HoldFocusY = true;
        Ship s = _ships[Ddg51Index];
        ModelRig rig = s.Rig;
        foreach (var m in rig.Mounts.Values) GD.Print($"mount {m.Name}: train={(m.Train != null)} elev={(m.Elev != null)}");
        foreach (var g in rig.DeployGroups) GD.Print($"deploy group {g}");
        Vector3 f = s.Forward, r = f.Cross(Vector3.Up).Normalized(), up = Vector3.Up;
        Vector3 C() => s.GlobalPosition;
        float YawFrom(Vector3 view) => YawTo(-view);

        if (Want("a")) await Shot($"{tag}_a_ref2_portbow", C() + f * 12f + up * 8f, YawFrom(-f * 0.78f + r * 0.62f), 190f, -10f);
        if (Want("b")) await Shot($"{tag}_b_ref1_stbdbow_high", C() + up * 6f, YawFrom(-f * 0.7f - r * 0.7f), 230f, -24f);
        if (Want("c")) await Shot($"{tag}_c_ref9_port", C() + up * 8f, YawFrom(r), 280f, -6f);
        if (Want("d")) await Shot($"{tag}_d_ref11_above", C() + up * 6f, YawFrom(-f * 0.3f + r * 0.35f), 260f, -60f);
        if (Want("e")) await Shot($"{tag}_e_ref8_stern", C() - f * 60f + up * 8f, YawFrom(f), 80f, -10f);
        if (Want("f")) await Shot($"{tag}_f_ref4_hangar_quarter", C() - f * 55f + up * 8f, YawFrom(f * 0.85f + r * 0.5f), 50f, -14f);
        if (Want("g")) await Shot($"{tag}_g_rts300", C(), YawFrom(-f - r * 0.8f), 400f);
        if (Want("h")) await Shot($"{tag}_h_rts600", C(), YawFrom(f * 0.4f - r), 750f);
        if (Want("i")) await Shot($"{tag}_i_far", C(), YawFrom(-f - r * 0.8f), 2200f);
        if (Want("j")) await Shot($"{tag}_j_bridge_arrays", C() + f * 18f + up * 13f, YawFrom(-f * 0.72f + r * 0.69f), 55f, -8f);
        if (Want("k")) await Shot($"{tag}_k_mast_funnel", C() - f * 2f + up * 16f, YawFrom(f * 0.55f + r * 0.83f), 55f, -14f);
        if (Want("l"))   // roll-up hangar door: closed, half, open (hangar seen through), from astern
        {
            Vector3 hf = C() - f * 50f + up * 8f;
            float[] v = { 0f, 0.5f, 1f };
            for (int k = 0; k < 3; k++)
            {
                rig.SetDeploy("HangarDoor", v[k], true);
                await Shot($"{tag}_l{k}_hangar_{(int)(v[k] * 100)}", hf, YawFrom(f * 0.96f + r * 0.25f), 30f, -8f);
            }
            await Shot($"{tag}_l3_hangar_inside", hf + f * 3f - up * 1.5f, YawFrom(f * 0.98f - r * 0.18f), 16f, -3f);
            rig.SetDeploy("HangarDoor", 0f, true);
        }
        if (Want("m"))   // VLS lids open, both fields
        {
            rig.SetDeploy("VLS_F", 1f, true); rig.SetDeploy("VLS_A", 1f, true);
            await Shot($"{tag}_m_vls_f_open", C() + f * 40f + up * 7f, YawFrom(-f * 0.6f + r * 0.6f), 26f, -38f);
            await Shot($"{tag}_m2_vls_a_open", C() - f * 32f + up * 9f, YawFrom(f * 0.5f + r * 0.7f), 26f, -38f);
            rig.SetDeploy("VLS_F", 0f, true); rig.SetDeploy("VLS_A", 0f, true);
        }
        if (Want("n"))   // starboard boat bay shutter and torpedo door open
        {
            rig.SetDeploy("BoatBay_S", 1f, true); rig.SetDeploy("TorpDoor_S", 1f, true);
            await Shot($"{tag}_n_boatbay_open", C() - f * 48f + up * 6f, YawFrom(-r * 0.93f - f * 0.35f), 24f, -6f);
            await Shot($"{tag}_o_torpdoor_open", C() - f * 68f + up * 3f, YawFrom(-r * 0.9f - f * 0.4f), 20f, -4f);
            rig.SetDeploy("BoatBay_S", 0f, true); rig.SetDeploy("TorpDoor_S", 0f, true);
        }
        if (Want("p"))   // hull numbers: bow and flight deck
        {
            foreach (var d in s.Markings?.Decals ?? Enumerable.Empty<Decal>()) GD.Print($"luyang3 mark {d.Name} at {d.GlobalPosition}");
            await Shot($"{tag}_p_bow_number", C() + f * 50f + up * 3f, YawFrom(r * 0.95f - f * 0.3f), 40f, -6f);
            await Shot($"{tag}_p2_deck_number", C() - f * 72f + up * 5f, YawFrom(f), 40f, -45f);
        }
        _rig.HoldFocusY = false;
        GameQuit.Request(GetTree());
    }
}
