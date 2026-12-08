using System.Threading.Tasks;
using Godot;
using NavalWargame.Ships;
using NavalWargame.World;

namespace NavalWargame.Scenes;

/// <summary>
/// `--capture-zumwalt <tag>`: USS Zumwalt (DDG-1000) (tools/blender/zumwalt), look shots in slot 0. Takeru's model-render
/// angles (ref1 port bow high, ref2 port stern high, ref3 starboard stern from above, ref4 starboard bow low, ref5 ahead,
/// ref9 along the flight deck), RTS heights, far LOD, bridge, roof, the roll-up hangar door closed / half / open and the
/// hangar inside, the stern boat-bay doors, the forward PVLS, the bow number (registry decal) and the flight deck.
/// SHOTS=abc picks shots; last argument = tag.
/// </summary>
public partial class OceanTest
{
    private async Task RunZumwaltCapture()
    {
        await WaitFrames(30);
        string[] args = OS.GetCmdlineUserArgs();
        string tag = args.Length > 1 ? args[^1] : "zw1";
        string only = System.Environment.GetEnvironmentVariable("SHOTS") ?? "";
        bool Want(string k) => only == "" || only.Contains(k);
        _rig.HoldFocusY = true;
        Ship s = _ships[Ddg51Index];
        ModelRig rig = s.Rig;
        foreach (var g in rig.DeployGroups) GD.Print($"deploy group {g}");
        Vector3 f = s.Forward, r = f.Cross(Vector3.Up).Normalized(), up = Vector3.Up;
        Vector3 C() => s.GlobalPosition;
        float YawFrom(Vector3 view) => YawTo(-view);

        if (Want("a")) await Shot($"{tag}_a_ref1_portbow_high", C() + up * 8f, YawFrom(-f * 0.7f + r * 0.7f), 230f, -28f);
        if (Want("b")) await Shot($"{tag}_b_ref2_portstern_high", C() - f * 20f + up * 8f, YawFrom(f * 0.75f + r * 0.65f), 220f, -26f);
        if (Want("c")) await Shot($"{tag}_c_ref3_stbdstern_top", C() + up * 6f, YawFrom(f * 0.6f - r * 0.6f), 260f, -50f);
        if (Want("d")) await Shot($"{tag}_d_ref4_stbdbow_low", C() + f * 10f + up * 10f, YawFrom(-f * 0.7f - r * 0.71f), 200f, -2f);
        if (Want("e")) await Shot($"{tag}_e_ref5_ahead_high", C() + up * 16f, YawFrom(-f), 170f, -38f);
        if (Want("f")) await Shot($"{tag}_f_ref9_flightdeck", C() - f * 40f + up * 13f, YawFrom(f), 80f, -8f);
        if (Want("g")) await Shot($"{tag}_g_rts300", C(), YawFrom(-f - r * 0.8f), 320f);
        if (Want("h")) await Shot($"{tag}_h_rts600", C(), YawFrom(f * 0.4f - r), 600f);
        if (Want("i")) await Shot($"{tag}_i_far", C(), YawFrom(-f - r * 0.8f), 1800f);
        if (Want("j")) await Shot($"{tag}_j_bridge", C() + f * 8f + up * 18f, YawFrom(-f * 0.7f + r * 0.7f), 45f, -12f);
        if (Want("k")) await Shot($"{tag}_k_roof", C() - f * 8f + up * 30f, YawFrom(-f * 0.4f + r * 0.9f), 42f, -35f);
        if (Want("l"))   // roll-up hangar door: closed, half, open, then the hangar inside
        {
            Vector3 hf = C() - f * 46f + up * 10.5f;
            float[] v = { 0f, 0.5f, 1f };
            for (int k = 0; k < 3; k++)
            {
                rig.SetDeploy("Hangar", v[k], true);
                await Shot($"{tag}_l{k}_hangar_{(int)(v[k] * 100)}", hf, YawFrom(f * 0.95f + r * 0.3f), 30f, -8f);
            }
            await Shot($"{tag}_l3_hangar_inside", C() - f * 46f + up * 10f, YawFrom(f), 6f, -6f);
            rig.SetDeploy("Hangar", 0f, true);
        }
        if (Want("m"))   // stern boat-bay doors closed and open
        {
            Vector3 st = C() - f * 92f + up * 3.5f;
            rig.SetDeploy("BoatBay", 0f, true);
            await Shot($"{tag}_m0_boatbay_closed", st, YawFrom(f * 0.9f + r * 0.4f), 28f, -8f);
            rig.SetDeploy("BoatBay", 1f, true);
            await Shot($"{tag}_m1_boatbay_open", st, YawFrom(f * 0.9f + r * 0.4f), 28f, -8f);
            rig.SetDeploy("BoatBay", 0f, true);
        }
        if (Want("n")) await Shot($"{tag}_n_pvls_fwd", C() + f * 30f - r * 8f + up * 11f, YawFrom(-f * 0.5f + r * 0.85f), 26f, -35f);
        if (Want("p"))   // bow number (port side, registry decal), then the flight deck from above and astern
        {
            await Shot($"{tag}_p_bow_number", C() + f * 69f - r * 3f + up * 5f, YawFrom(r * 0.95f - f * 0.3f), 40f, -6f);
            await Shot($"{tag}_p2_flightdeck", C() - f * 68f + up * 8f, YawFrom(f), 40f, -55f);
        }
        _rig.HoldFocusY = false;
        GameQuit.Request(GetTree());
    }
}
