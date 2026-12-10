using System;
using System.Threading.Tasks;
using Godot;
using NavalWargame.Ships;
using NavalWargame.Ships.PartDamage;
using NavalWargame.Weapons;

namespace NavalWargame.Scenes;

/// <summary>
/// Parts coming off ships (ships/damage, docs/specs/part_damage_design_spec.md), review run:
/// `NSM_RUN=blast BLAST_PART=parts -- --capture-nsm <tag>` (add `--fixed-fps 30` so shot times are game seconds).
/// On the stopped Type 054B (PARTS_SHIP=<model folder>, e.g. renhai or ddg51, for another ship): A a heavy missile at the mast (topple), B a heavy
/// missile at the boats and rails, C a light missile beside a radar (tilt / tear-off), D a 57 mm shell on the
/// forecastle rails, E a light missile beside a gun (bent barrels). PARTS_FX=0 sets the blasts off without fireball and smoke, to judge the parts alone.
/// SHOTS=A,B limits the sequences.
/// </summary>
public partial class OceanTest
{
    private async Task PartsRun(string tag, Func<string, bool> want)
    {
        // PARTS_SHIP=<model folder> (renhai, ddg51, ...) picks the nearest ship of that model; default the Type 054B
        string want0 = System.Environment.GetEnvironmentVariable("PARTS_SHIP");
        Ship tg = _nsmTarget;
        if (!string.IsNullOrEmpty(want0))
        {
            float best = float.MaxValue;
            foreach (var sh in Ship.All)
            {
                if (!IsInstanceValid(sh) || sh.ModelPath == null || !sh.ModelPath.Contains("/" + want0 + "/")) continue;
                float d = sh.GlobalPosition.DistanceSquaredTo(_nsmTarget.GlobalPosition);
                if (d < best) { best = d; tg = sh; }
            }
            GD.Print($"PARTS: ship {want0} -> {tg.Name}");
        }
        tg.TargetSpeed = 0f; tg.Speed = 0f;
        await WaitFrames(5);
        // a missile locking on prewarms the target; PARTS_PREWARM=0 measures the cold hit
        if (System.Environment.GetEnvironmentVariable("PARTS_PREWARM") != "0")
        {
            ShipPartDamage.Prewarm(tg);
            var pdw = tg.GetNodeOrNull<ShipPartDamage>("PartDamage");
            for (int i = 0; i < 600 && pdw != null && !pdw.Prewarmed; i++) await WaitFrames(1);
        }
        bool fx = System.Environment.GetEnvironmentVariable("PARTS_FX") != "0";
        var vis = tg.Visual;
        var s = PartDamageSettings.Shared;
        Vector3 f = tg.Forward, side = f.Cross(Vector3.Up).Normalized();

        Aabb BoxOf(Kind k, bool tallest)
        {
            Aabb best = new(); float score = float.MinValue; bool any = false;
            foreach (Node n in vis.FindChildren("*", "MeshInstance3D", true, false))
            {
                var mi = (MeshInstance3D)n;
                if (ShipPartDamage.KindOf(mi.Name, s) != k || mi.Name.ToString().EndsWith("_Far")) continue;
                var b = (vis.GlobalTransform.AffineInverse() * mi.GlobalTransform) * mi.GetAabb();
                float sc = tallest ? b.End.Y : b.Size.X * b.Size.Z;
                if (sc > score) { score = sc; best = b; any = true; }
            }
            return any ? best : new Aabb(new Vector3(-2, 8, 0), new Vector3(4, 4, 4));
        }
        Vector3 W(Vector3 shipLocal) => vis.ToGlobal(shipLocal);

        async Task Hit(string name, Vector3 atShip, Vector3 dirWorld, float size, ShipBlastTier tier, Vector3 focusShip, float dist, float[] times, Vector3 viewDir)
        {
            if (!want(name)) return;
            Vector3 at = W(atShip);
            if (fx) Explosion.At(this, at, dirWorld, tg, null, size, null, false, tier);
            else ShipPartDamage.Apply(tg, this, at, size);
            float t0 = _gameT;
            foreach (float st in times)
            {
                await UntilGame(t0 + st);
                await NsmShot($"{tag}_parts_{name}_T{st:0.0}", W(focusShip), YawTo(viewDir), dist, -10f);
            }
            await NsmShot($"{tag}_parts_{name}_rts", W(focusShip), YawTo(viewDir + f * 0.4f), 420f, -35f);
        }

        // A: heavy missile into the mast base, from starboard
        var mast = BoxOf(Kind.Mast, true);
        Vector3 aAt = new(mast.End.X + 1.5f, mast.Position.Y + mast.Size.Y * 0.3f, mast.GetCenter().Z);
        await Hit("A_mast", aAt, -side, 1f, ShipBlastTier.Heavy, mast.GetCenter(), 75f, new[] { 0.3f, 1.2f, 2.5f, 4f, 8f }, side + f * 0.3f);
        // B: heavy missile at the boats / deck edge, from starboard
        var boats = BoxOf(Kind.Boat, false);
        Vector3 bAt = new(boats.End.X + 1f, boats.GetCenter().Y, boats.GetCenter().Z);
        await Hit("B_boats", bAt, -side, 1f, ShipBlastTier.Heavy, boats.GetCenter(), 70f, new[] { 0.3f, 1.0f, 2.5f, 6f }, side - f * 0.2f);
        // close look at the bent rails and dented plating left by B
        if (want("B_boats")) await NsmShot($"{tag}_parts_B_close", W(bAt - new Vector3(1f, 0, 0)), YawTo(side - f * 0.35f), 26f, -8f);
        var pdr = tg.GetNodeOrNull<ShipPartDamage>("PartDamage");
        // and the most bent rail, from outboard and a little above
        if (want("B_boats") && pdr != null && pdr.RailLeanMax > 0.2f)
            await NsmShot($"{tag}_parts_B_rails", W(pdr.RailLeanAt + Vector3.Up * 0.4f), YawTo(side + f * 0.3f), 8f, -35f);
        // C: light missile beside the forward radar antenna
        Node3D rot = null; float hi = float.MinValue;
        foreach (Node n in vis.FindChildren("*_Rot", "", true, false))
            if (n is Node3D r && r.GlobalPosition.Y > hi && !r.Name.ToString().Contains("Nav")) { hi = r.GlobalPosition.Y; rot = r; }
        rot ??= vis.FindChild("*_Rot", true, false) as Node3D;
        if (rot != null)
        {
            Vector3 rc = vis.ToLocal(rot.GlobalPosition);
            await Hit("C_radar", rc + new Vector3(-6f, -2f, 3f), side, 0.3f, ShipBlastTier.Medium, rc, 45f, new[] { 0.3f, 1.0f, 3f }, -side + f * 0.3f);
        }
        // E: light missile beside the first gun with a muzzle (barrels bend, mount jams)
        Node3D gElev = null;
        foreach (Node n in vis.FindChildren("*_Elev", "", true, false))
            if (n is Node3D e && e.FindChild("*Muzzle*", false, false) != null) { gElev = e; break; }
        if (gElev != null)
        {
            Vector3 gc = vis.ToLocal(gElev.GlobalPosition);
            await Hit("E_gun", gc + new Vector3(4f, 1f, 2f), -side, 0.3f, ShipBlastTier.Medium, gc, 13f, new[] { 0.5f, 3f }, side + f * 0.15f);
            // across the bent barrel, so the kink shows in profile
            var pdb = tg.GetNodeOrNull<ShipPartDamage>("PartDamage");
            if (want("E_gun") && pdb != null && pdb.BarrelMesh != null && IsInstanceValid(pdb.BarrelMesh))
            {
                var bx = pdb.BarrelMesh.GlobalTransform;
                Vector3 bdW = (bx.Basis * pdb.BarrelDir).Normalized();
                Vector3 bAtW = bx * pdb.BarrelAt;
                Vector3 across = bdW.Cross(Vector3.Up); if (across.LengthSquared() < 1e-3f) across = side; across = across.Normalized();
                if (across.Dot(bAtW - tg.GlobalPosition) < 0) across = -across;   // from outboard
                await NsmShot($"{tag}_parts_E_barrel", bAtW + bdW * 0.6f, YawTo(across), 6f, -4f);   // centred on the bend and the bent part
            }
        }
        // D: 57 mm shell on the forecastle rail, port side
        var hull = new Aabb(new Vector3(-tg.Beam / 2, 0, -tg.Length / 2), new Vector3(tg.Beam, 10, tg.Length));
        Vector3 dAt = new(-tg.Beam * 0.38f, 7.5f, -tg.Length * 0.33f);
        await Hit("D_shell", dAt, side, 0.05f, ShipBlastTier.Light, dAt, 30f, new[] { 0.3f, 1.5f }, -side - f * 0.2f);
        await Wait(_gameT + 2f, 3f);
    }
}
