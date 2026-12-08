using System.Threading.Tasks;
using Godot;
using NavalWargame.Ships;
using NavalWargame.World;

namespace NavalWargame.Scenes;

/// <summary>
/// `--capture-shucha <tag>`: China Coast Guard Shucha II cutter, hull 1301 (tools/blender/shucha), look shots in slot 0.
/// Takeru's model-render angles (ref4 port quarter, ref3 starboard quarter, ref5 port side, ref7 port bow, ref10 astern,
/// ref11 ahead), RTS heights, far LOD, bridge, mast and funnel, the roll-up shutter in the aft tower closed, half and open
/// (store seen through), the bow lettering and number, the helideck. Hull number 1301 is baked into the textures.
/// SHOTS=abc picks shots; last argument = tag.
/// </summary>
public partial class OceanTest
{
    private async Task RunShuchaCapture()
    {
        await WaitFrames(30);
        string[] args = OS.GetCmdlineUserArgs();
        string tag = args.Length > 1 ? args[^1] : "sh1";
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

        if (Want("a")) await Shot($"{tag}_a_ref4_portquarter", C() + up * 6f, YawFrom(f * 0.6f + r * 0.8f), 130f, -14f);
        if (Want("b")) await Shot($"{tag}_b_ref3_stbdquarter", C() + up * 6f, YawFrom(f * 0.6f - r * 0.8f), 130f, -14f);
        if (Want("c")) await Shot($"{tag}_c_ref5_port", C() + up * 7f, YawFrom(r), 95f, -8f);
        if (Want("d")) await Shot($"{tag}_d_ref7_portbow", C() + up * 5f, YawFrom(-f * 0.62f + r * 0.78f), 120f, -16f);
        if (Want("e")) await Shot($"{tag}_e_ref10_astern", C() - f * 10f + up * 8f, YawFrom(f), 90f, -16f);
        if (Want("f")) await Shot($"{tag}_f_ref11_ahead", C() + f * 10f + up * 8f, YawFrom(-f), 90f, -12f);
        if (Want("g")) await Shot($"{tag}_g_rts300", C(), YawFrom(-f - r * 0.8f), 320f);
        if (Want("h")) await Shot($"{tag}_h_rts600", C(), YawFrom(f * 0.4f - r), 600f);
        if (Want("i")) await Shot($"{tag}_i_far", C(), YawFrom(-f - r * 0.8f), 1800f);
        if (Want("j")) await Shot($"{tag}_j_bridge", C() + f * 3f + up * 12f, YawFrom(-f * 0.75f + r * 0.66f), 30f, -12f);
        if (Want("k")) await Shot($"{tag}_k_mast_funnel", C() - f * 6f + up * 15f, YawFrom(f * 0.3f - r * 0.95f), 36f, -10f);
        if (Want("l"))   // roll-up shutter in the aft tower: closed, half, open (store seen through), from the helideck
        {
            Vector3 hf = C() - f * 22f + up * 8f;
            float[] v = { 0f, 0.5f, 1f };
            for (int k = 0; k < 3; k++)
            {
                rig.SetDeploy("Hangar", v[k], true);
                await Shot($"{tag}_l{k}_shutter_{(int)(v[k] * 100)}", hf, YawFrom(f * 0.95f + r * 0.3f), 22f, -10f);
            }
            await Shot($"{tag}_l3_store_inside", C() - f * 26f + up * 8f, YawFrom(f), 6f, -6f);
            rig.SetDeploy("Hangar", 0f, true);
        }
        if (Want("q"))   // port forward side bay with its rescue boat (Takeru 2026-12-08)
        {
            await Shot($"{tag}_q_sidebay_port", C() + f * 8.85f - r * 7f + up * 7.6f, YawFrom(r * 0.92f + f * 0.4f), 18f, -6f);
            await Shot($"{tag}_q2_sidebay_port_close", C() + f * 8.85f - r * 6f + up * 7.6f, YawFrom(r * 0.8f - f * 0.6f), 9f, -4f);
        }
        if (Want("p"))   // bow lettering and number (port side), then the helideck from above and astern
        {
            await Shot($"{tag}_p_bow_letters", C() + f * 18f + up * 4f, YawFrom(r * 0.95f - f * 0.3f), 50f, -10f);
            await Shot($"{tag}_p2_helideck", C() - f * 40f + up * 6f, YawFrom(f), 30f, -50f);
        }
        _rig.HoldFocusY = false;
        GameQuit.Request(GetTree());
    }
}
