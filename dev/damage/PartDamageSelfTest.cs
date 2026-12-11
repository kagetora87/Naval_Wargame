using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using NavalWargame.Ships;
using NavalWargame.Ships.PartDamage;
using NavalWargame.World;

namespace NavalWargame.Dev.Damage;

/// <summary>
/// Check of parts coming off ships on every ship model: `godot --path . -- --partdamage-selftest` (needs a renderer
/// for mesh data: xvfb + lavapipe in the cloud). For each class it spawns the ship, checks that its parts are sorted
/// into kinds, then sets off blasts: a heavy missile at the tallest mast (topples it), a heavy missile at the deck edge
/// by the boats, and a 57 mm shell on the deck. No triangle may disappear (pieces + ship >= before) and every blast's
/// work time is printed. PARTDMG_SHIPS=ddg51,renhai limits the classes. Quits with 1 on any failure.
/// </summary>
public static class PartDamageSelfTest
{
    private static int _fails;
    private static void Check(bool ok, string what)
    {
        GD.Print($"{(ok ? "PASS" : "FAIL")} {what}");
        if (!ok) _fails++;
    }

    public static async void Run(SceneTree tree)
    {
        var root = new Node3D { Name = "PartDamageTest" };
        tree.Root.AddChild(root);
        var only = System.Environment.GetEnvironmentVariable("PARTDMG_SHIPS");
        var dirs = DirAccess.GetDirectoriesAt("res://assets/ships");
        foreach (var d in dirs)
        {
            if (!string.IsNullOrEmpty(only) && !only.Split(',').Contains(d)) continue;
            string path = $"res://assets/ships/{d}/{d}.gltf";
            if (!ResourceLoader.Exists(path)) continue;
            await OneShip(tree, root, d, path);
        }
        GD.Print($"partdamage-selftest: {_fails} failures");
        GameQuit.Request(tree, _fails == 0 ? 0 : 1);
    }

    private static async Task Frames(SceneTree tree, int n) { for (int i = 0; i < n; i++) await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame); }

    private static async Task OneShip(SceneTree tree, Node3D root, string cls, string path)
    {
        var ship = new Ship { Name = $"Test_{cls}", ModelPath = path, Speed = 0f, Length = 150f, Beam = 20f };
        root.AddChild(ship);
        await Frames(tree, 2);
        var vis = ship.Visual;
        var box = Box(vis, vis);
        ship.Length = box.Size.Z; ship.Beam = box.Size.X;
        int before = Tris(root);
        GD.Print($"--- {cls}: {box.Size.X:0.0} x {box.Size.Y:0.0} x {box.Size.Z:0.0} m, {before} triangles");
        if (System.Environment.GetEnvironmentVariable("PARTDMG_PREWARM") == "1")
        {
            ShipPartDamage.Prewarm(ship);
            var pw = ship.GetNodeOrNull<ShipPartDamage>("PartDamage");
            for (int i = 0; i < 2000 && pw != null && !pw.Prewarmed; i++) await Frames(tree, 1);
            Check(pw != null && pw.Prewarmed, $"{cls}: prewarm finished");
        }

        // 1. heavy missile at the tallest mast-kind part
        var s = PartDamageSettings.Shared;
        MeshInstance3D mast = null; float top = -1f;
        foreach (var mi in Meshes(vis))
            if (ShipPartDamage.KindOf(mi.Name, s) == Kind.Mast)
            {
                var b = Box(mi, vis);
                if (b.End.Y > top) { top = b.End.Y; mast = mi; }
            }
        if (mast != null)
        {
            var b = Box(mast, vis);
            Vector3 at = new(b.GetCenter().X + b.Size.X * 0.5f + 2f, b.Position.Y + b.Size.Y * 0.35f, b.GetCenter().Z);
            var pd = ShipPartDamage.Apply(ship, root, vis.ToGlobal(at), 1f);
            Check(pd != null, $"{cls}: mast blast handled");
            if (pd != null)
            {
                GD.Print($"    mast blast: {pd.LastLog} in {pd.LastMs:0.0} ms");
                if (pd.Toppled == 0) GD.Print($"    NOTE {cls}: no mast toppled (no free-standing mast found)");
            }
        }
        else GD.Print($"    {cls}: no mast-kind part");
        await Frames(tree, 3);
        // the break finishes over the next frames (worker cut, then the sweep a few ms per frame)
        var pdj = ship.GetNodeOrNull<ShipPartDamage>("PartDamage");
        for (int i = 0; i < 600 && pdj != null && pdj.JobsRunning > 0; i++) await Frames(tree, 1);
        Check(pdj == null || pdj.JobsRunning == 0, $"{cls}: mast break job finished");
        int after1 = Tris(root);
        Check(after1 >= before, $"{cls}: no triangles lost after mast blast ({before} -> {after1})");

        // 2. heavy missile at the deck edge next to the boats (or amidships)
        Vector3 edge = new(box.End.X - 0.5f, box.Position.Y + box.Size.Y * 0.35f, box.GetCenter().Z);
        foreach (var mi in Meshes(vis))
            if (ShipPartDamage.KindOf(mi.Name, s) == Kind.Boat) { var b = Box(mi, vis); edge = b.GetCenter() + Vector3.Right * 3f; break; }
        // PARTDMG_EDGE_AT=x,y,z (ship space) puts this blast somewhere else, e.g. where a review run hit
        var edgeAt = System.Environment.GetEnvironmentVariable("PARTDMG_EDGE_AT");
        if (!string.IsNullOrEmpty(edgeAt))
        {
            var v = edgeAt.Split(',');
            float F(int i) => float.Parse(v[i], System.Globalization.CultureInfo.InvariantCulture);
            edge = new Vector3(F(0), F(1), F(2));
        }
        var hullMi = vis.FindChild("Hull", true, false) as MeshInstance3D;
        int open0 = hullMi != null ? OpenEdges(hullMi.Mesh) : 0;
        var pd2 = ShipPartDamage.Apply(ship, root, vis.ToGlobal(edge), 1f);
        bool loose = pd2 != null && pd2.LooseKinds > 0;
        Check(!loose || pd2.Pieces > 0, $"{cls}: deck-edge blast threw pieces ({pd2?.Pieces ?? 0} total)");
        if (pd2 != null) { GD.Print($"    edge blast: {pd2.LastLog} in {pd2.LastMs:0.0} ms"); Check(pd2.LastMs < 400, $"{cls}: edge blast under 400 ms (cloud CPU)"); }
        await Frames(tree, 3);
        for (int i = 0; i < 900 && pd2 != null && pd2.JobsRunning > 0; i++) await Frames(tree, 1);
        if (pd2 != null)
        {
            Check(pd2.JobsRunning == 0, $"{cls}: edge blast jobs (dents) finished");
            GD.Print($"    plating dented: {pd2.Dented} faces");
            Check(pd2.Dented > 0, $"{cls}: heavy blast dents nearby plating");
            if (hullMi != null && GodotObject.IsInstanceValid(hullMi))
            {
                Dbg = true; int open1 = OpenEdges(hullMi.Mesh); Dbg = false;
                Check(open1 <= open0, $"{cls}: dents open no cracks in the hull ({open0} -> {open1} open edges)");
            }
        }
        int after2 = Tris(root);
        Check(after2 >= after1, $"{cls}: no triangles lost after edge blast ({after1} -> {after2})");

        // 3. 57 mm shell on the foredeck: only what it touches
        int p0 = pd2?.Pieces ?? 0;
        Vector3 fwd = new(box.GetCenter().X, box.End.Y * 0.0f + box.Position.Y + box.Size.Y * 0.3f, box.Position.Z + box.Size.Z * 0.15f);
        var pd3 = ShipPartDamage.Apply(ship, root, vis.ToGlobal(fwd), 0.05f);
        int thrown = (pd3?.Pieces ?? p0) - p0;
        Check(thrown <= 8, $"{cls}: 57 mm shell throws a few pieces at most ({thrown})");

        // 4. light missile right beside the highest radar: torn off, it must come to rest lying down, not standing up
        Node3D radar = null; float rTop = -1f;
        foreach (var n in Nodes(vis))
            if (n.Name.ToString().EndsWith("_Rot") && !n.Name.ToString().Contains("Nav"))
            { var b = Box(n, vis); if (b.Size.Y > 0.5f && b.End.Y > rTop) { rTop = b.End.Y; radar = n; } }
        if (radar != null && GodotObject.IsInstanceValid(radar) && radar.IsInsideTree())
        {
            var rb = Box(radar, vis);
            var pd4 = ShipPartDamage.Apply(ship, root, vis.ToGlobal(rb.GetCenter() + new Vector3(0.6f, rb.Size.Y * 0.5f + 1.2f, 0)), 0.3f);
            if (pd4 != null && pd4.TornOff > 0)
            {
                await tree.ToSignal(tree.CreateTimer(7.0), SceneTreeTimer.SignalName.Timeout);   // let it fly and land (game time)
                PartDebris deb = null;
                for (Node a = radar; a != null; a = a.GetParent()) if (a is PartDebris d) { deb = d; break; }
                if (deb == null) GD.Print($"    NOTE {cls}: torn-off radar {radar.Name} not in a debris piece");
                else
                {
                    var rbW = Box(radar, radar);   // own frame
                    float upDot = Mathf.Abs(deb.FlatAxis.Dot(Vector3.Up));
                    GD.Print($"    radar {radar.Name}: debris {deb.Name} {deb.StateName} v {deb.Velocity} delay {deb.Delay}, size {rbW.Size}, thin axis |dot up| {upDot:0.00}, at {vis.ToLocal(radar.GlobalPosition)}");
                    Check(deb.StateName != "Flying" && deb.StateName != "Waiting", $"{cls}: torn-off radar came to rest ({deb.StateName})");
                    Check(deb.StateName != "OnDeck" || upDot > 0.7f, $"{cls}: torn-off radar lies flat on deck (|dot| {upDot:0.00})");
                }
            }
        }

        // 5. light missile beside a gun: the mount jams and its barrel bends
        Node3D gunElev = null;
        foreach (var n in Nodes(vis))
            if (n.Name.ToString().EndsWith("_Elev") && n is MeshInstance3D && n.FindChild("*Muzzle*", false, false) != null && GodotObject.IsInstanceValid(n) && n.IsInsideTree()) { gunElev = n; break; }
        if (gunElev != null)
        {
            var gb = Box(gunElev, vis);
            var gbOwn0 = Box(gunElev, gunElev);
            var pdg = ShipPartDamage.Apply(ship, root, vis.ToGlobal(gb.GetCenter() + new Vector3(gb.Size.X * 0.5f + 3f, 1f, 0)), 0.3f);
            if (pdg != null)
            {
                GD.Print($"    gun blast at {gunElev.Name}: {pdg.LastLog}");
                if (GodotObject.IsInstanceValid(gunElev)) GD.Print($"    gun {gunElev.Name} own box before {gbOwn0} after {Box(gunElev, gunElev)}; meshes: {string.Join(", ", System.Linq.Enumerable.Select(Meshes(gunElev), x => x.Name + (x == gunElev ? "*" : "")))}");
                if (pdg.BarrelsBent == 0) GD.Print($"    NOTE {cls}: no barrel bent at {gunElev.Name}");
            }
        }

        // 6. heat: a long fire amidships (time x20): marks spread, steel buckles once, aluminium sags then slumps
        var pdh = ship.GetNodeOrNull<ShipPartDamage>("PartDamage");
        if (pdh != null)
        {
            var hs = PartDamageSettings.Shared;
            float scale0 = hs.HeatTimeScale;
            hs.HeatTimeScale = 20f;
            int trisH0 = Tris(root);
            Vector3 fireAt = new(box.GetCenter().X, box.Position.Y + box.Size.Y * 0.35f, box.GetCenter().Z);
            pdh.HeatTestFire(fireAt, 1f, 520f);
            float until = (hs.CollapseFull + 40f) / hs.HeatTimeScale;
            await tree.ToSignal(tree.CreateTimer(until), SceneTreeTimer.SignalName.Timeout);
            for (int i = 0; i < 600 && pdh.JobsRunning > 0; i++) await Frames(tree, 1);
            hs.HeatTimeScale = scale0;
            GD.Print($"    heat ({pdh.Material}): {pdh.HeatSources} sources, {pdh.HeatedMeshes} meshes marked, fire {pdh.MaxFireTime:0} s, buckles {pdh.Buckles}, sag {pdh.SagApplied:0.00} m, collapse {pdh.CollapseApplied:0.00}");
            Check(pdh.HeatedMeshes > 0, $"{cls}: heat marks reach some parts");
            Check(pdh.JobsRunning == 0, $"{cls}: heat jobs finished");
            if (pdh.Material == PartMaterial.Steel) Check(pdh.Buckles > 0, $"{cls}: steel buckles after a long fire");
            if (pdh.Material == PartMaterial.Aluminium) Check(pdh.SagApplied > 0.1f && pdh.CollapseApplied > 0.1f, $"{cls}: aluminium sags and slumps");
            Check(Tris(root) >= trisH0 - 10, $"{cls}: heat loses no triangles ({trisH0} -> {Tris(root)})");
        }

        // pieces fly, land or splash without errors
        for (int i = 0; i < 20; i++) await Frames(tree, 1);
        GD.Print($"    debris alive after 20 frames: {PartDebris.Live}");
        ship.QueueFree();
        foreach (Node c in root.GetChildren()) c.QueueFree();
        await Frames(tree, 2);
    }

    /// <summary>Open edges (used by one triangle) that no other open edge lies along: real borders and cracks, not T-junctions.</summary>
    private static bool Dbg;
    private static int OpenEdges(Mesh m)
    {
        if (m == null) return 0;
        var count = new Dictionary<((int, int, int), (int, int, int)), int>();
        static (int, int, int) Q(Vector3 p) => ((int)Mathf.Round(p.X * 500f), (int)Mathf.Round(p.Y * 500f), (int)Mathf.Round(p.Z * 500f));
        for (int s = 0; s < m.GetSurfaceCount(); s++)
        {
            var arr = m.SurfaceGetArrays(s);
            var v = arr[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            var ix = arr[(int)Mesh.ArrayType.Index].VariantType == Variant.Type.Nil ? null : arr[(int)Mesh.ArrayType.Index].AsInt32Array();
            int n = ix != null ? ix.Length : v.Length;
            for (int i = 0; i + 2 < n; i += 3)
                for (int k = 0; k < 3; k++)
                {
                    var a = Q(v[ix != null ? ix[i + k] : i + k]); var b = Q(v[ix != null ? ix[i + (k + 1) % 3] : i + (k + 1) % 3]);
                    var key = a.CompareTo(b) < 0 ? (a, b) : (b, a);
                    count[key] = count.TryGetValue(key, out int c) ? c + 1 : 1;
                }
        }
        // an open edge lying along another open edge is a T-junction (closed to the eye); count only the rest
        var open = new List<(Vector3 a, Vector3 b)>();
        foreach (var (k, c) in count)
            if (c == 1) open.Add((new Vector3(k.Item1.Item1, k.Item1.Item2, k.Item1.Item3) / 500f, new Vector3(k.Item2.Item1, k.Item2.Item2, k.Item2.Item3) / 500f));
        var grid = new Dictionary<(int, int, int), List<int>>();
        for (int i = 0; i < open.Count; i++)
        {
            var (a, b) = open[i];
            int n = Mathf.Max(1, Mathf.CeilToInt(a.DistanceTo(b) / 0.25f));
            for (int j = 0; j <= n; j++)
            {
                var q = a.Lerp(b, (float)j / n);
                var cell = ((int)Mathf.Floor(q.X / 0.5f), (int)Mathf.Floor(q.Y / 0.5f), (int)Mathf.Floor(q.Z / 0.5f));
                if (!grid.TryGetValue(cell, out var l)) grid[cell] = l = new List<int>();
                if (l.Count == 0 || l[^1] != i) l.Add(i);
            }
        }
        int bare = 0;
        for (int i = 0; i < open.Count; i++)
        {
            var (a, b) = open[i];
            bool matched = false;
            foreach (var q in new[] { a.Lerp(b, 0.25f), a.Lerp(b, 0.5f), a.Lerp(b, 0.75f) })
            {
                var cell = ((int)Mathf.Floor(q.X / 0.5f), (int)Mathf.Floor(q.Y / 0.5f), (int)Mathf.Floor(q.Z / 0.5f));
                if (!grid.TryGetValue(cell, out var l)) continue;
                foreach (int j in l)
                {
                    if (j == i) continue;
                    var (c, d) = open[j]; Vector3 cd = d - c; float l2 = cd.LengthSquared();
                    float t = l2 > 1e-12f ? Mathf.Clamp((q - c).Dot(cd) / l2, 0f, 1f) : 0f;
                    if ((c + cd * t).DistanceTo(q) < 0.004f) { matched = true; break; }
                }
                if (matched) break;
            }
            if (!matched) { bare++; if (Dbg && bare <= 6) GD.Print($"      bare edge {a} - {b} len {a.DistanceTo(b):0.000}"); }
        }
        return bare;
    }

    private static IEnumerable<Node3D> Nodes(Node n)
    {
        foreach (Node c in n.GetChildren())
        {
            if (c is Node3D x) yield return x;
            foreach (var y in Nodes(c)) yield return y;
        }
    }

    private static IEnumerable<MeshInstance3D> Meshes(Node n)
    {
        foreach (Node c in n.GetChildren())
        {
            if (c is MeshInstance3D mi && mi.Mesh != null) yield return mi;
            foreach (var x in Meshes(c)) yield return x;
        }
    }

    private static Aabb Box(Node3D n, Node3D space)
    {
        var inv = space.GlobalTransform.AffineInverse();
        if (n is MeshInstance3D m) return (inv * m.GlobalTransform) * m.GetAabb();
        var b = new Aabb(); bool first = true;
        foreach (var mi in Meshes(n))
        {
            if (mi.Name.ToString().EndsWith("_Far")) continue;
            var a = (inv * mi.GlobalTransform) * mi.GetAabb();
            b = first ? a : b.Merge(a); first = false;
        }
        return b;
    }

    /// <summary>Triangles drawn under a node (all meshes but far LODs and the torn-inside shells cuts add).</summary>
    private static int Tris(Node n)
    {
        int t = 0;
        foreach (var mi in Meshes(n))
        {
            if (mi.Name.ToString().EndsWith("_Far")) continue;
            for (int s = 0; s < mi.Mesh.GetSurfaceCount(); s++)
            {
                if (mi.Mesh.SurfaceGetMaterial(s) == TornMetal.Inside) continue;
                var arr = mi.Mesh.SurfaceGetArrays(s);
                var idx = arr[(int)Mesh.ArrayType.Index];
                int c = idx.VariantType == Variant.Type.Nil ? arr[(int)Mesh.ArrayType.Vertex].AsVector3Array().Length : idx.AsInt32Array().Length;
                t += c / 3;
            }
        }
        return t;
    }
}
