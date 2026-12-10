using System.Threading.Tasks;
using Godot;
using NavalWargame.Ships;
using NavalWargame.World;

namespace NavalWargame.Scenes;

/// <summary>
/// `--capture-militia <tag>`: Sansha maritime militia water-cannon vessel (FT-18 type, Qiong San Sha Yu 00310;
/// tools/blender/militia), look shots in slot 0. ref1 angle (port side from 31 deg ahead of the beam), the other quarters,
/// RTS heights, far LOD, close-ups of the bridge and mast, crane and well deck (hatch lids closed/open, crane trained
/// and boom out), the bow lettering. The water cannons, bridge searchlight and workboat are empty sockets.
/// SHOTS=abc picks shots; last argument = tag.
/// </summary>
public partial class OceanTest
{
    private async Task RunMilitiaCapture()
    {
        await WaitFrames(30);
        string[] args = OS.GetCmdlineUserArgs();
        string tag = args.Length > 1 ? args[^1] : "mm1";
        string only = System.Environment.GetEnvironmentVariable("SHOTS") ?? "";
        bool Want(string k) => only == "" || only.Contains(k);
        _rig.HoldFocusY = true;
        Ship s = _ships[Ddg51Index];
        ModelRig rig = s.Rig;
        foreach (var m in rig.Mounts.Values) GD.Print($"mount {m.Name}: train={(m.Train != null)} elev={(m.Elev != null)}");
        foreach (var g in rig.DeployGroups) GD.Print($"deploy group {g}");
        Vector3 f = s.Forward, r = Vector3.Up.Cross(f).Normalized(), up = Vector3.Up;   // r = starboard (mm1: f x up pointed to port, every side shot was mirrored)
        Vector3 C() => s.GlobalPosition;
        float YawFrom(Vector3 view) => YawTo(-view);
        // ref1: port side, camera 31 deg ahead of the beam, nearly level
        Vector3 ref1 = -r * 0.855f + f * 0.518f;

        if (Want("a")) await Shot($"{tag}_a_ref1_portbow", C() + up * 7f, YawFrom(ref1), 75f, -6f);
        if (Want("b")) await Shot($"{tag}_b_stbd_quarter", C() + up * 5f, YawFrom(r * 0.8f - f * 0.6f), 75f, -12f);
        if (Want("c")) await Shot($"{tag}_c_port_quarter_high", C() + up * 5f, YawFrom(-r * 0.75f - f * 0.66f), 80f, -28f);
        if (Want("d")) await Shot($"{tag}_d_ahead", C() + up * 6f, YawFrom(-f), 70f, -10f);
        if (Want("e")) await Shot($"{tag}_e_astern", C() + up * 6f, YawFrom(f), 70f, -14f);
        if (Want("g")) await Shot($"{tag}_g_rts300", C(), YawFrom(-f - r * 0.8f), 320f);
        if (Want("h")) await Shot($"{tag}_h_rts600", C(), YawFrom(f * 0.4f - r), 600f);
        if (Want("i")) await Shot($"{tag}_i_far", C(), YawFrom(-f - r * 0.8f), 1500f);
        if (Want("j")) await Shot($"{tag}_j_bridge_mast", C() - f * 4f + up * 11f, YawFrom(-r * 0.7f + f * 0.7f), 24f, -14f);
        if (Want("k")) await Shot($"{tag}_k_funnels", C() - f * 16f + up * 9f, YawFrom(r * 0.7f - f * 0.7f), 18f, -22f);
        if (Want("l"))   // well deck: hatch lids closed / open, crane trained to port and boom extended
        {
            Vector3 wd = C() + f * 5f + up * 2f;
            await Shot($"{tag}_l0_welldeck", wd, YawFrom(-r * 0.6f + f * 0.3f), 20f, -32f);
            rig.SetDeploy("Hatch_1", 1f, true); rig.SetDeploy("Hatch_2", 1f, true);
            rig.SetDeploy("Crane", 1f, true);
            rig.SetMount("Crane", 0.75f, 0.6f, true);
            await Shot($"{tag}_l1_welldeck_open", wd, YawFrom(-r * 0.6f + f * 0.3f), 22f, -32f);
            rig.SetDeploy("Hatch_1", 0f, true); rig.SetDeploy("Hatch_2", 0f, true);
            rig.SetDeploy("Crane", 0f, true);
            rig.SetMount("Crane", 0f, 0f, true);
        }
        if (Want("p")) await Shot($"{tag}_p_bow_letters", C() + f * 19f + up * 3f, YawFrom(-r * 0.95f + f * 0.25f), 16f, -6f);
        if (Want("q")) await Shot($"{tag}_q_bow_letters_stbd", C() + f * 19f + up * 3f, YawFrom(r * 0.95f + f * 0.25f), 16f, -6f);
        _rig.HoldFocusY = false;
        GameQuit.Request(GetTree());
    }
}
