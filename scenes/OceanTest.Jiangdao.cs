using System.Linq;
using System.Threading.Tasks;
using Godot;
using NavalWargame.Ships;
using NavalWargame.World;

namespace NavalWargame.Scenes;

/// <summary>
/// `--capture-jiangdao <tag>`: Type 056A Jiangdao II corvette (tools/blender/jiangdao) look shots in slot 0. Takeru's
/// model-render angles (ref2 port bow, ref9 starboard bow, ref8 port broadside, ref11 from above, ref7 stern, ref3/ref5
/// aft deckhouse), RTS heights, far LOD, bridge front, mast and funnel, then the working parts: the roll-up torpedo
/// shutters closed, half and open (compartment and tubes seen through), the hull-side torpedo flap open, hull numbers.
/// Weapons and big sensors are sockets (modules fitted in game when they exist). SHOTS=abc picks shots; last argument = tag.
/// </summary>
public partial class OceanTest
{
    private async Task RunJiangdaoCapture()
    {
        await WaitFrames(30);
        string[] args = OS.GetCmdlineUserArgs();
        string tag = args.Length > 1 ? args[^1] : "jd1";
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

        if (Want("a")) await Shot($"{tag}_a_ref2_portbow", C() + up * 5f, YawFrom(-f * 0.62f + r * 0.78f), 125f, -18f);
        if (Want("b")) await Shot($"{tag}_b_ref9_stbdbow", C() + up * 4f, YawFrom(-f * 0.45f - r * 0.89f), 135f, -9f);
        if (Want("c")) await Shot($"{tag}_c_ref8_port", C() + up * 7f, YawFrom(r * 0.97f + f * 0.25f), 70f, -16f);
        if (Want("d")) await Shot($"{tag}_d_ref11_above", C() + f * 5f + up * 6f, YawFrom(-f * 0.25f + r * 0.4f), 120f, -50f);
        if (Want("e")) await Shot($"{tag}_e_ref7_stern", C() - f * 30f + up * 6f, YawFrom(f), 70f, -14f);
        if (Want("f")) await Shot($"{tag}_f_ref3_aftdeck", C() - f * 22f + up * 7f, YawFrom(f * 0.75f - r * 0.66f), 34f, -30f);
        if (Want("g")) await Shot($"{tag}_g_rts300", C(), YawFrom(-f - r * 0.8f), 320f);
        if (Want("h")) await Shot($"{tag}_h_rts600", C(), YawFrom(f * 0.4f - r), 600f);
        if (Want("i")) await Shot($"{tag}_i_far", C(), YawFrom(-f - r * 0.8f), 1800f);
        if (Want("j")) await Shot($"{tag}_j_ref10_bridge", C() + f * 26f + up * 5f, YawFrom(-f * 0.6f + r * 0.8f), 26f, -18f);
        if (Want("k")) await Shot($"{tag}_k_mast_funnel", C() + f * 3f + up * 11f, YawFrom(f * 0.45f - r * 0.89f), 38f, -14f);
        if (Want("l"))   // roll-up torpedo shutters: closed, half, open (compartment and tubes seen through), from the flight deck
        {
            Vector3 hf = C() - f * 30f + up * 6.5f;
            float[] v = { 0f, 0.5f, 1f };
            for (int k = 0; k < 3; k++)
            {
                rig.SetDeploy("TorpDoor_P", v[k], true); rig.SetDeploy("TorpDoor_S", v[k], true);
                await Shot($"{tag}_l{k}_torpdoors_{(int)(v[k] * 100)}", hf, YawFrom(f * 0.97f + r * 0.25f), 22f, -10f);
            }
            await Shot($"{tag}_l3_torpbay_inside", C() - f * 24.5f + up * 6.6f + r * 3f, YawFrom(f * 0.9f + r * 0.44f), 6f, -8f);
            rig.SetDeploy("TorpDoor_P", 0f, true); rig.SetDeploy("TorpDoor_S", 0f, true);
        }
        if (Want("n"))   // starboard hull flap open, tubes seen from outboard
        {
            rig.SetDeploy("TorpPort_S", 1f, true);
            await Shot($"{tag}_n_torpport_open", C() - f * 20.5f + up * 6.5f, YawFrom(-r * 0.92f + f * 0.38f), 16f, -6f);
            rig.SetDeploy("TorpPort_S", 0f, true);
        }
        if (Want("p"))   // hull numbers: bow and flight deck
        {
            foreach (var d in s.Markings?.Decals ?? Enumerable.Empty<Decal>()) GD.Print($"jiangdao mark {d.Name} at {d.GlobalPosition}");
            await Shot($"{tag}_p_bow_number", C() + f * 34f + up * 3f, YawFrom(r * 0.95f - f * 0.3f), 32f, -14f);   // higher: jd1 shot was hidden by spray
            await Shot($"{tag}_p2_deck_number", C() - f * 40f + up * 5f, YawFrom(f), 28f, -45f);
        }
        _rig.HoldFocusY = false;
        GameQuit.Request(GetTree());
    }
}
