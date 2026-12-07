using System.Linq;
using System.Threading.Tasks;
using Godot;
using NavalWargame.Ships;
using NavalWargame.World;

namespace NavalWargame.Scenes;

/// <summary>
/// `--capture-lha <tag>`: LHA (America class, tools/blender/lha) look shots in the big-deck slot. Takeru's reference
/// angles (ref1 bow from high, ref2 stern from high, ref3 stern low, ref4 port side, ref8 starboard side, ref9 port
/// bow quarter), RTS heights, top, far LOD, island close-up, then the working parts: both deck-edge elevators at the
/// hangar deck with the hangar showing through the side openings, an elevator mid-travel, weather doors closed,
/// every mount trained and the hangar cranes out. SHOTS=abc picks shots; the last argument is the tag.
/// </summary>
public partial class OceanTest
{
    private async Task RunLhaCapture()
    {
        await WaitFrames(30);
        string[] args = OS.GetCmdlineUserArgs();
        string tag = args.Length > 1 ? args[^1] : "lha1";
        string only = System.Environment.GetEnvironmentVariable("SHOTS") ?? "";
        bool Want(string k) => only == "" || only.Contains(k);
        _rig.HoldFocusY = true;
        Ship s = _ships[LhaIndex];
        ModelRig rig = s.Rig;
        foreach (var m in rig.Mounts.Values) GD.Print($"mount {m.Name}: train={(m.Train != null)} elev={(m.Elev != null)}");
        foreach (var g in rig.DeployGroups) GD.Print($"deploy group {g}");
        Vector3 f = s.Forward, r = f.Cross(Vector3.Up).Normalized(), up = Vector3.Up;
        Vector3 C() => s.GlobalPosition;
        // YawTo(v) places the camera on the v side of the focus, so a view direction d needs YawTo(-d)
        float YawFrom(Vector3 view) => YawTo(-view);
        Vector3 At(string node, Vector3 fallback) =>
            rig.Model.FindChild(node, true, false) is Node3D n ? n.GlobalPosition : fallback;

        if (Want("a")) await Shot($"{tag}_a_ref1_bow_high", C() + f * 30f + up * 15f, YawFrom(-f + r * 0.12f), 330f, -30f);
        if (Want("b")) await Shot($"{tag}_b_ref2_stern_high", C() - f * 30f + up * 15f, YawFrom(f + r * 0.1f), 330f, -28f);
        if (Want("c")) await Shot($"{tag}_c_ref3_stern_low", C() - f * 110f + up * 12f, YawFrom(f - r * 0.25f), 170f, -6f);
        if (Want("d")) await Shot($"{tag}_d_ref4_port", C() + up * 12f, YawFrom(r), 430f, -5f);
        if (Want("e")) await Shot($"{tag}_e_ref8_stbd", C() + up * 12f, YawFrom(-r), 430f, -6f);
        if (Want("f")) await Shot($"{tag}_f_ref9_port_bow", C() + f * 40f + up * 18f, YawFrom(-f * 0.75f + r * 0.65f), 270f, -14f);
        if (Want("g")) await Shot($"{tag}_g_rts500", C(), YawFrom(-f - r * 0.8f), 520f);
        if (Want("h")) await Shot($"{tag}_h_rts900", C(), YawFrom(f * 0.4f - r), 900f);
        if (Want("i")) await Shot($"{tag}_i_top", C(), YawFrom(-f), 420f, -86f);
        if (Want("j")) await Shot($"{tag}_j_far", C(), YawFrom(-f - r * 0.8f), 2600f);
        if (Want("k")) await Shot($"{tag}_k_island_port", At("Island", C()) + up * 6f, YawFrom(r * 0.9f - f * 0.35f), 95f, -14f);
        if (Want("l"))   // both elevators down at the hangar deck, weather doors open: hangar seen through the openings
        {
            rig.SetDeploy("Elevator", 1f, true);
            Vector3 es = At("Elevator_S", C()), ep = At("Elevator_P", C());
            await Shot($"{tag}_l_elev_s_down", es - up * 4f, YawFrom(-r + f * 0.35f), 75f, -16f);
            await Shot($"{tag}_l2_elev_p_down", ep - up * 4f, YawFrom(r + f * 0.35f), 75f, -16f);
            await Shot($"{tag}_l3_hangar_through_s", es - r * 8f - up * 6f, YawFrom(-r - f * 0.25f), 26f, -4f);
            await Shot($"{tag}_l4_deck_holes", C() - f * 70f + up * 10f, YawFrom(f * 0.3f + r), 150f, -48f);
            rig.SetDeploy("Elevator", 0f, true);
        }
        if (Want("m"))   // starboard elevator mid-travel (guard rails up, platform halfway)
        {
            rig.SetDeploy("Elevator_S", 0.5f, true);
            await Shot($"{tag}_m_elev_s_mid", At("Elevator_S", C()) - up * 3f, YawFrom(-r - f * 0.3f), 70f, -14f);
            rig.SetDeploy("Elevator_S", 0f, true);
        }
        if (Want("n"))   // weather doors closed, cranes out, every mount trained
        {
            rig.SetDeploy("HangarDoor", 1f, true);
            rig.SetDeploy("Hangar_Crane", 1f, true);
            foreach (var m in rig.Mounts.Keys) rig.SetMount(m, 0.08f, 0.45f, true);
            await Shot($"{tag}_n_doors_closed_s", At("Elevator_S", C()) - up * 4f, YawFrom(-r + f * 0.35f), 75f, -12f);
            await Shot($"{tag}_n2_trained_island", At("Island", C()) + up * 8f, YawFrom(r * 0.7f - f * 0.7f), 120f, -18f);
            await Shot($"{tag}_n3_trained_stern", C() - f * 115f + up * 10f, YawFrom(f * 0.8f + r * 0.5f), 75f, -16f);
            foreach (var m in rig.Mounts.Keys) rig.SetMount(m, 0f, 0f, true);
            rig.SetDeploy("HangarDoor", 0f, true);
            rig.SetDeploy("Hangar_Crane", 0f, true);
        }
        if (Want("o")) await Shot($"{tag}_o_stern_close", C() - f * 120f + up * 13f, YawFrom(f + r * 0.2f), 60f, -10f);
        if (Want("q"))   // island forward weapons house close: RAM, blast barrier, ESSM, roll-up doors (port bow)
            await Shot($"{tag}_q_fwd_house_close", At("Socket_RAM_Fwd", C()) - f * 3f, YawFrom(-f * 0.6f + r * 0.8f), 30f, -16f);
        if (Want("r"))   // aft ESSM on its balcony bump under the deck overhang (from astern, port quarter)
            await Shot($"{tag}_r_essm_aft_close", At("Socket_ESSM_Aft", C()), YawFrom(f * 0.8f + r * 0.6f), 24f, -8f);
        if (Want("p"))   // hull numbers: bow, quarter, island, flight deck
        {
            foreach (var d in s.Markings?.Decals ?? Enumerable.Empty<Decal>()) GD.Print($"lha mark {d.Name} at {d.GlobalPosition}");
            await Shot($"{tag}_p_bow_port_number", C() + f * 100f + up * 14f, YawFrom(r - f * 0.25f), 55f, -6f);
            await Shot($"{tag}_p2_deck_number", C() + f * 110f + up * 20f, YawFrom(f), 70f, -40f);
        }
        _rig.HoldFocusY = false;
        GameQuit.Request(GetTree());
    }
}
