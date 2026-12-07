using System.Linq;
using System.Threading.Tasks;
using Godot;
using NavalWargame.Ships;
using NavalWargame.Ships.Markings;

namespace NavalWargame.Scenes;

/// <summary>
/// `--capture-markings <tag>` (add `--type054b` to put the Type 054B in slot 0): close-ups of every painted
/// hull number and name (ships/markings/), an RTS view, the Ship Registry panel, and the same marks after a
/// rename done through the registry. SHOTS=abc picks shots. Nothing is saved to the registry file.
/// </summary>
public partial class OceanTest
{
    private async Task RunMarkingsCapture()
    {
        await WaitFrames(30);
        string[] args = OS.GetCmdlineUserArgs();
        string tag = args.Length > 1 ? args[^1] : "mk1";
        string only = System.Environment.GetEnvironmentVariable("SHOTS") ?? "";
        bool Want(string k) => only == "" || only.Contains(k);
        _rig.HoldFocusY = true;
        foreach (var sh in _ships.Where(s => s.Markings != null))
            GD.Print($"markings: {sh.Name} = {sh.DisplayName}: {string.Join(", ", sh.Markings.Decals.Select(d => d.Name.ToString()))}");

        Ship Find(string cls) => _ships.FirstOrDefault(s => s.ModelPath.Contains(cls) && s.Markings != null);
        // Close-up straight at one mark: the camera sits out along the mark's outward axis, a little ahead/above.
        async Task Mark(string name, Ship s, string decal, float dist, float yawOff = 20f, float pitch = -8f)
        {
            var d = s?.Markings?.Decals.FirstOrDefault(x => x.Name.ToString().StartsWith(decal));
            if (d == null) { GD.Print($"markings: no {decal} on {s?.Name}"); return; }
            Vector3 outward = d.GlobalBasis.Y.Normalized();
            float yaw = YawTo(new Vector3(outward.X, 0f, outward.Z)) + yawOff;
            await Shot(name, d.GlobalPosition, yaw, dist, pitch);
        }

        Ship ddg = Find("ddg51"), lcs = Find("lcs2"), ffg = Find("type054b");
        if (Want("a")) await Mark($"{tag}_a_ddg_bow_port", ddg, "Mark_Bow_Port", 22f, 25f);
        if (Want("b")) await Mark($"{tag}_b_ddg_bow_stbd", ddg, "Mark_Bow_Starboard", 22f, -25f);
        // Same view as the reference photo ref1 (DDG-80 from the starboard quarter, aft and above), and straight abeam:
        // on a flared bow the strokes lean with the viewing angle on the real ship too.
        if (Want("k")) await Mark($"{tag}_k_ddg_bow_stbd_ref1view", ddg, "Mark_Bow_Starboard", 45f, 40f, -22f);
        if (Want("l")) await Mark($"{tag}_l_ddg_bow_stbd_abeam", ddg, "Mark_Bow_Starboard", 25f, 0f, -4f);
        if (Want("c")) await Mark($"{tag}_c_ddg_transom", ddg, "Mark_Transom", 14f, 25f, -10f);
        if (Want("d")) await Mark($"{tag}_d_ddg_quarter", ddg, "Mark_Quarter_Starboard", 12f, -30f, -10f);
        if (Want("e")) await Mark($"{tag}_e_lcs_bow", lcs, "Mark_Bow_Starboard", 22f, -25f);
        if (Want("f")) await Mark($"{tag}_f_lcs_transom", lcs, "Mark_Transom", 18f, 20f, -10f);
        if (Want("g")) await Mark($"{tag}_g_054b_bow", ffg, "Mark_Bow_Starboard", 24f, -25f);
        // Bow spray often covers the number at sea level: a higher view of each side as well.
        if (Want("g")) await Mark($"{tag}_g2_054b_bow_high_stbd", ffg, "Mark_Bow_Starboard", 30f, -15f, -24f);
        if (Want("g")) await Mark($"{tag}_g3_054b_bow_high_port", ffg, "Mark_Bow_Port", 30f, 15f, -24f);
        if (Want("h") && ddg != null)
        {
            Vector3 f = ddg.Forward, r = f.Cross(Vector3.Up).Normalized();
            await Shot($"{tag}_h_ddg_rts300", ddg.GlobalPosition + f * 20f, YawTo(f * 0.6f + r), 300f, -35f);
        }
        if (Want("i") && ddg != null)
        {
            // Registry panel open for the DDG, as from the RENAME button on its ship card.
            var layer = new CanvasLayer { Layer = 50 };
            AddChild(layer);
            layer.AddChild(new Ui.Tactical.ShipRegistryPanel { Ship = ddg });
            await Mark($"{tag}_i_registry_panel", ddg, "Mark_Bow_Starboard", 40f, -35f);
            layer.QueueFree();
        }
        if (Want("j") && ddg?.Record != null)
        {
            // Rename through the registry (in memory only) and show the repainted marks.
            var rec = ddg.Record;
            string oldName = rec.Name, oldNum = rec.HullNumber;
            rec.Name = "Halsey"; rec.HullNumber = "97";
            ShipRegistry.NotifyEdited(rec);
            await Mark($"{tag}_j_renamed_bow", ddg, "Mark_Bow_Starboard", 22f, -25f);
            await Mark($"{tag}_j2_renamed_transom", ddg, "Mark_Transom", 14f, 25f, -10f);
            rec.Name = oldName; rec.HullNumber = oldNum;
            ShipRegistry.NotifyEdited(rec);
        }
        NavalWargame.World.GameQuit.Request(GetTree());
    }
}
