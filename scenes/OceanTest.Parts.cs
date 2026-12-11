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

    /// <summary>
    /// Heat marks review (phase 3): `NSM_RUN=blast BLAST_PART=heat [PARTS_SHIP=lcs2|zumwalt|...] [PARTS_HEATX=8]`.
    /// A heavy missile into the superstructure side (fire and smoke on); fire time runs PARTS_HEATX times faster for the
    /// marks so a 10-minute fire fits the run. Shots at 2, 20, 45 and 75 s, close and from RTS height.
    /// </summary>
    private async Task HeatRun(string tag)
    {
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
            GD.Print($"HEAT: ship {want0} -> {tg.Name}");
        }
        tg.TargetSpeed = 0f; tg.Speed = 0f;
        float x = float.TryParse(System.Environment.GetEnvironmentVariable("PARTS_HEATX"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var hx) ? hx : 8f;
        PartDamageSettings.Shared.HeatTimeScale = x;
        await WaitFrames(5);
        ShipPartDamage.Prewarm(tg);
        var vis = tg.Visual;
        // frame spikes (hx4f: one ~510 ms frame near the hit, which came 1 s after launch): let the scene and the part
        // prewarm settle, measure a quiet window, then the hit with every frame over 40 ms itemised
        var pd0 = tg.GetNodeOrNull<ShipPartDamage>("PartDamage");
        for (int i = 0; i < 600 && pd0 != null && !pd0.Prewarmed; i++) await WaitFrames(1);
        await WaitSeconds(2f);
        NavalWargame.Weapons.Fx.FrameProbe.On = true;
        GD.Print($"HEAT spikes before: {await SpikeWatch("before", 4f)}");
        Vector3 f = tg.Forward, side = f.Cross(Vector3.Up).Normalized();
        // the superstructure's starboard face near amidships: step up from the waterline until the ray from starboard
        // meets non-hull parts for 1.5 m running (hx2: one low fitting stopped the scan and the Zumwalt was hit on its
        // tumblehome hull), then aim 1.5 m into that run; try amidships, a little forward, a little aft
        Vector3 inward = -vis.GlobalBasis.X.Normalized();
        Weapons.Damage.HullProbe.Hit hp = default;
        float aimY = 9f, z0 = 0f;
        foreach (float zf in new[] { 0f, -0.08f, 0.08f, -0.16f, 0.16f })
        {
            int run = 0;
            for (float y = 3f; y < 30f && !hp.Ok; y += 0.5f)
            {
                var pr = Weapons.Damage.HullProbe.Ray(tg, vis.ToGlobal(new Vector3(tg.Beam + 30f, y, zf * tg.Length)), inward, 80f);
                bool sup = pr.Ok && pr.Mesh != null && !pr.Mesh.Name.ToString().StartsWith("Hull", StringComparison.OrdinalIgnoreCase);
                run = sup ? run + 1 : 0;
                if (run == 4) { hp = Weapons.Damage.HullProbe.Ray(tg, vis.ToGlobal(new Vector3(tg.Beam + 30f, y - 0.25f, zf * tg.Length)), inward, 80f); aimY = y; z0 = zf * tg.Length; }
            }
            if (hp.Ok) break;
        }
        Vector3 at = hp.Ok ? hp.Point : vis.ToGlobal(new Vector3(tg.Beam * 0.42f, aimY, z0));
        // review only: the hit must leave a fire. A section the hit destroys never burns under the hull rules
        // (HullState.Explosion), so every section's hit points are raised for this run, and the section of the
        // hole's own fire is lit if the roll missed (hx2: lighting the section at the aim point missed the hole's)
        var hs = tg.Damage?.State;
        if (hs != null) foreach (var sc in hs.Sections) sc.Hp = sc.MaxHp * 20f;
        Explosion.At(this, at, -side, tg, null, 1f, null, false, ShipBlastTier.Heavy);
        int sec = -1;
        for (int i = 0; i < 30 && sec < 0; i++)
        {
            await WaitFrames(1);
            foreach (var f0 in ShipFire.Active)
                if (IsInstanceValid(f0) && f0.Ship == tg && f0.Hole != null && f0.HullSectionIndex >= 0) { sec = f0.HullSectionIndex; break; }
        }
        if (sec < 0 && hs != null) sec = hs.SectionAt(tg.Damage.Along(at));
        if (sec >= 0 && hs != null && hs.Sections[sec].Fire <= 0f) hs.IgniteSection(sec, 0.8f);
        GD.Print($"HEAT: hit at {vis.ToLocal(at)} on {(hp.Ok ? hp.Mesh?.Name.ToString() : "no probe")}, hole fire section {sec} fire {(sec >= 0 && hs != null ? hs.Sections[sec].Fire : 0f):0.00}, time x{x}");
        float t0 = _gameT;
        // the T2 shot waits until the watch ends (shots start at T4 at the earliest)
        GD.Print($"HEAT spikes hit: {await SpikeWatch("hit", 3.5f)}");
        NavalWargame.Weapons.Fx.FrameProbe.On = false;
        Vector3 focus = vis.ToLocal(at) + Vector3.Up * 3f;
        foreach (float st in new[] { 4f, 20f, 45f, 75f })
        {
            await UntilGame(t0 + st);
            var pd = tg.GetNodeOrNull<ShipPartDamage>("PartDamage");
            GD.Print($"HEAT T{st}: {(pd == null ? "no part damage" : $"{pd.Material}, {pd.HeatSources} sources, {pd.HeatedMeshes} meshes, fire {pd.MaxFireTime:0} s, buckles {pd.Buckles}, sag {pd.SagApplied:0.00}, collapse {pd.CollapseApplied:0.00}")}");
            await NsmShot($"{tag}_heat_T{st:0}", vis.ToGlobal(focus), YawTo(side + f * 0.25f), 45f, -12f);
        }
        foreach (var n in GetTree().Root.FindChildren("Debris*", "", true, false))
            if (n is PartDebris pdb) GD.Print($"HEAT debris: {pdb.Describe()}");
        await NsmShot($"{tag}_heat_rts", vis.ToGlobal(focus), YawTo(side + f * 0.4f), 420f, -35f);
        await NsmShot($"{tag}_heat_close", vis.ToGlobal(focus + Vector3.Up * 2f), YawTo(side - f * 0.2f), 20f, -5f);
        await Wait(_gameT + 1f, 2f);
    }

    /// <summary>Watches frames for 'secs': prints every frame over 40 ms with what ran in it, returns avg/worst.</summary>
    private async Task<string> SpikeWatch(string label, float secs)
    {
        Rid vp = GetViewport().GetViewportRid();
        RenderingServer.ViewportSetMeasureRenderTime(vp, true);
        NavalWargame.Weapons.Fx.FrameProbe.Take();
        ulong t0 = Time.GetTicksUsec(), last = t0; int n = 0; double worst = 0;
        string prev = "";
        while (Time.GetTicksUsec() - t0 < (ulong)(secs * 1_000_000))
        {
            await WaitFrames(1);
            ulong now = Time.GetTicksUsec();
            double ms = (now - last) / 1000.0; last = now; n++;
            worst = Math.Max(worst, ms);
            string probe = NavalWargame.Weapons.Fx.FrameProbe.Take();
            if (ms > 40.0) GD.Print($"HEAT spike {label} frame {n} at {(now - t0) / 1000.0:0} ms: {ms:0.0} ms, process {Performance.GetMonitor(Performance.Monitor.TimeProcess) * 1000:0.0} ms, " +
                $"vp cpu {RenderingServer.ViewportGetMeasuredRenderTimeCpu(vp):0.0} gpu {RenderingServer.ViewportGetMeasuredRenderTimeGpu(vp):0.0}, " +
                $"pipelines compiling {RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.PipelineCompilationsDraw)}, this [{probe}], prev [{prev}]");
            prev = probe;
        }
        return $"{label} avg {(Time.GetTicksUsec() - t0) / 1000.0 / Math.Max(n, 1):0.0} ms, worst {worst:0.0} ms over {n} frames";
    }
}
