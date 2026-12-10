using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using NavalWargame.Ships;
using NavalWargame.Ships.Markings;
using NavalWargame.World;

namespace NavalWargame.Dev.Markings;

/// <summary>
/// Headless check of the hull markings: `godot --headless --path . -- --markings-selftest`.
/// A: paints sample marks for every navy style and scheme (PNGs into MARKINGS_OUT, default user://markings_test/).
/// B: spawns each class with a layout, checks every enabled spot found the hull and sits where the layout says.
/// C: registry: three DDGs get three different records, a rename repaints, a reassign frees the old record,
/// a save round-trips (the file is put back afterwards). Exit code 1 on any failure.
/// </summary>
public static class MarkingsSelfTest
{
    private static int _fails;
    private static void Check(bool ok, string what)
    {
        GD.Print($"{(ok ? "  ok  " : "  FAIL")} {what}");
        if (!ok) _fails++;
    }

    private static readonly (string cls, string model)[] Classes =
    {
        ("ddg51", "res://assets/ships/ddg51/ddg51.gltf"),
        ("lcs2", "res://assets/ships/lcs2/lcs2.gltf"),
        ("type054b", "res://assets/ships/type054b/type054b.gltf"),
        ("shucha", "res://assets/ships/shucha/shucha.gltf"),
        ("militia", "res://assets/ships/militia/militia.gltf"),
        ("zumwalt", "res://assets/ships/zumwalt/zumwalt.gltf"),
    };

    /// <summary>Distance to the first triangle along a model-space ray, over the target hull meshes only or over every mesh.</summary>
    private static float HitDist(Node3D model, Vector3 from, Vector3 dir, bool targetsOnly, ClassMarkingLayout layout)
    {
        float best = float.MaxValue;
        var inv = model.GlobalTransform.AffineInverse();
        foreach (var node in model.FindChildren("*", "MeshInstance3D", true, false))
        {
            var mi = (MeshInstance3D)node;
            if (!mi.IsVisibleInTree() || mi.Mesh == null || mi.Name.ToString().EndsWith("_Far")) continue;
            bool isTarget = layout.TargetMeshes.Contains(mi.Name.ToString());
            if (targetsOnly && !isTarget) continue;
            var xf = inv * mi.GlobalTransform;
            for (int si = 0; si < mi.Mesh.GetSurfaceCount(); si++)
            {
                var arr = mi.Mesh.SurfaceGetArrays(si);
                if (arr.Count == 0) continue;
                var vv = arr[(int)Mesh.ArrayType.Vertex].AsVector3Array();
                var ix = arr[(int)Mesh.ArrayType.Index].AsInt32Array();
                if (vv.Length == 0) continue;
                if (ix.Length == 0) { ix = new int[vv.Length]; for (int i = 0; i < ix.Length; i++) ix[i] = i; }
                for (int i = 0; i + 2 < ix.Length; i += 3)
                    if (Geometry3D.RayIntersectsTriangle(from, dir, xf * vv[ix[i]], xf * vv[ix[i + 1]], xf * vv[ix[i + 2]]).Obj is Vector3 h)
                        best = Mathf.Min(best, (h - from).Length());
            }
        }
        return best;
    }

    public static void Run(SceneTree tree) => _ = RunAsync(tree);

    private static async Task RunAsync(SceneTree tree)
    {
        string outDir = OS.GetEnvironment("MARKINGS_OUT");
        if (string.IsNullOrEmpty(outDir)) outDir = ProjectSettings.GlobalizePath("user://markings_test");
        DirAccess.MakeDirRecursiveAbsolute(outDir);

        GD.Print("A. painted marks");
        foreach (var navy in new[] { "usn", "plan" })
        {
            var st = NavyMarkingStyle.Load(navy);
            Check(st != null, $"{navy} style loads");
            if (st == null) continue;
            foreach (var (kind, scheme, text) in new[]
                     {
                         (MarkKind.HullNumber, MarkScheme.Main, navy == "plan" ? "545" : "89"),
                         (MarkKind.HullNumber, MarkScheme.LowVisDark, "2"),
                         (MarkKind.HullNumber, MarkScheme.LowVisLight, "89"),
                         (MarkKind.Name, MarkScheme.NameDark, "MUSTIN"),
                         (MarkKind.Name, MarkScheme.NameDark, "WINSTON S. CHURCHILL"),
                     })
            {
                ulong t0 = Time.GetTicksUsec();
                var r = MarkingText.Paint(st, kind, scheme, text, 216, kind == MarkKind.Name ? 5f / 0.55f : 0f, 1);
                double ms = (Time.GetTicksUsec() - t0) / 1000.0;
                Check(r?.Texture != null, $"{navy} {scheme} \"{text}\": {(r == null ? "null" : $"{r.Texture.GetWidth()}x{r.Texture.GetHeight()} aspect {r.Aspect:0.00}")} in {ms:0} ms");
                if (r == null) continue;
                var img = r.Texture.GetImage();
                int ink = 0;
                for (int y = 0; y < img.GetHeight(); y += 2) for (int x = 0; x < img.GetWidth(); x += 2) if (img.GetPixel(x, y).A > 0.5f) ink++;
                float cover = ink * 4f / (img.GetWidth() * img.GetHeight());
                Check(cover > 0.08f && cover < 0.8f, $"   ink cover {cover:0.00}");
                if (kind == MarkKind.Name) Check(r.Aspect <= 5f / 0.55f * 1.25f, $"   long name squeezed to fit (aspect {r.Aspect:0.0})");
                img.SavePng($"{outDir}/{navy}_{scheme}_{text.Replace(' ', '_').Replace(".", "")}.png");
            }
        }

        GD.Print("B. decals on each class");
        var world = new Node3D { Name = "MarkingsTest" };
        tree.Root.AddChild(world);
        foreach (var (cls, model) in Classes)
        {
            var layout = ClassMarkingLayout.Load(cls);
            Check(layout != null, $"{cls} layout loads");
            var ship = new Ship { Name = cls, ModelPath = model, Speed = 0f };
            world.AddChild(ship);
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
            var mk = ship.Markings;
            Check(mk != null && ship.Record != null, $"{cls} wears {ship.Record?.DisplayName ?? "nothing"}");
            if (mk == null || layout == null) continue;
            int expect = (layout.BowEnabled ? 2 : 0) + (layout.QuarterEnabled ? 2 : 0) + (layout.TransomEnabled ? 1 : 0) + (layout.DeckEnabled ? 1 : 0);
            Check(mk.Decals.Count == expect, $"{cls}: {mk.Decals.Count} of {expect} marks placed");
            foreach (var d in mk.Decals)
            {
                var p = d.Position;
                string where = $"{d.Name} at x {p.X:0.00} y {p.Y:0.00} station {-p.Z:0.0}, {d.Size.X:0.00} x {d.Size.Z:0.00} m";
                bool ok = true;
                if (d.Name.ToString().Contains("Port")) ok = p.X < -0.3f;
                if (d.Name.ToString().Contains("Starboard")) ok = p.X > 0.3f;
                if (d.Name.ToString().Contains("Bow")) ok &= Mathf.Abs(-p.Z - layout.BowStation) < 1.5f;
                if (d.Name.ToString().Contains("Quarter")) ok &= Mathf.Abs(-p.Z - layout.QuarterStation) < 1.5f;
                Check(ok, where);
                // Text must read left to right from outside: decal +X along the reader's right.
                var x = d.Basis.X; var yv = d.Basis.Y;
                Check(yv.Dot(p with { Y = 0f, Z = d.Name.ToString().Contains("Transom") ? 1f : 0f }) > -0.01f || d.Name.ToString().Contains("Deck"),
                      $"   {d.Name} projects into the hull");
                Check(Mathf.Abs(x.Y) < 0.05f, $"   {d.Name} text is level (right axis y {x.Y:0.000})");
                if (!d.Name.ToString().Contains("Deck"))
                {
                    // Upright on the plating: the text's down axis must run straight down the plating (the plating's
                    // own fall line), not along a frame plane, which leans it on a flared, tapering bow.
                    // Plating normal measured here from hits round the mark (independent of the placer's own sums).
                    Vector3 o = d.Basis.Y.Normalized(), r = d.Basis.X.Normalized(), dn = d.Basis.Z.Normalized();
                    Vector3 Hit(float u, float v) { Vector3 f = d.Position + r * u + dn * v + o * 30f; return f - o * HitDist(ship.Rig.Model, f, -o, true, layout); }
                    float hu = d.Size.X * ShipMarkings.SpanFraction, hv = d.Size.Z * ShipMarkings.SpanFraction;
                    Vector3 nrm = (Hit(hu, 0f) - Hit(-hu, 0f)).Cross(Hit(0f, hv) - Hit(0f, -hv)).Normalized();
                    if (nrm.Dot(o) < 0f) nrm = -nrm;
                    Vector3 fall = (Vector3.Down - nrm * Vector3.Down.Dot(nrm)).Normalized();
                    float lean = Mathf.RadToDeg(d.Basis.Z.Normalized().AngleTo(fall));
                    Check(lean < 1.5f, $"   {d.Name} text is upright on the plating (lean {lean:0.00} deg)");
                }
            }
            // Port and starboard marks are mirror images of each other (same lean, same height, same station).
            foreach (var pd in mk.Decals.Where(d => d.Name.ToString().Contains("_Port_")))
            {
                var sd = mk.Decals.FirstOrDefault(d => d.Name.ToString() == pd.Name.ToString().Replace("_Port_", "_Starboard_"));
                if (sd == null) continue;
                Vector3 m(Vector3 v) => new Vector3(-v.X, v.Y, v.Z);
                float dy = m(pd.Basis.Y.Normalized()).AngleTo(sd.Basis.Y.Normalized());
                float dz = m(pd.Basis.Z.Normalized()).AngleTo(sd.Basis.Z.Normalized());
                float dp = m(pd.Position).DistanceTo(sd.Position);
                Check(Mathf.RadToDeg(Mathf.Max(dy, dz)) < 1f && dp < 0.3f,
                      $"   {pd.Name} and starboard mirror each other ({Mathf.RadToDeg(Mathf.Max(dy, dz)):0.00} deg, {dp:0.000} m)");
            }
            // Nothing else on the model may cover a mark (a fitting in front hides the paint, as the LCS transom louvre did).
            var mdl = ship.Rig.Model;
            foreach (var d in mk.Decals)
            {
                Vector3 outward = d.Basis.Y, right = d.Basis.X, down = d.Basis.Z;
                int hidden = 0, n = 0, clipped = 0;
                foreach (var (u, v) in new[] { (0f, 0f), (-0.35f, -0.3f), (0.35f, -0.3f), (-0.35f, 0.3f), (0.35f, 0.3f) })
                {
                    Vector3 p = d.Position + right * (u * d.Size.X) + down * (v * d.Size.Z);
                    Vector3 from = p + outward * 30f;
                    float tgt = HitDist(mdl, from, -outward, true, layout), any = HitDist(mdl, from, -outward, false, layout);
                    n++;
                    if (any < tgt - 0.15f) hidden++;
                    float off = 30f - tgt;   // how far the plating at this sample sits from the decal's centre plane
                    if (Mathf.Abs(off) > d.Size.Y * 0.5f * 0.9f) clipped++;
                }
                Check(hidden == 0, $"   {d.Name} not covered by fittings ({hidden} of {n} samples covered)");
                Check(clipped == 0, $"   {d.Name} plating stays inside the projection box ({clipped} of {n} samples outside)");
            }
            ship.QueueFree();
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        }

        GD.Print("C. registry");
        string path = ShipRegistry.DefaultPath;
        string original = FileAccess.GetFileAsString(path);
        var ships = Enumerable.Range(0, 3).Select(i => new Ship { Name = $"D{i}", ModelPath = Classes[0].model, Speed = 0f }).ToList();
        foreach (var s in ships) world.AddChild(s);
        await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        var ids = ships.Select(s => s.Record?.Id).ToList();
        Check(ids.Distinct().Count() == 3 && ids.All(i => i != null), $"three DDGs get three records: {string.Join(", ", ids)}");
        var rec = ships[0].Record;
        var tex0 = ships[0].Markings.Decals.FirstOrDefault()?.TextureAlbedo;
        string oldName = rec.Name, oldNum = rec.HullNumber;
        rec.Name = "Test Ship"; rec.HullNumber = "123";
        ShipRegistry.NotifyEdited(rec);
        var tex1 = ships[0].Markings.Decals.FirstOrDefault()?.TextureAlbedo;
        Check(tex1 != null && tex1 != tex0 && ships[0].DisplayName.Contains("TEST SHIP".Substring(0, 4), StringComparison.OrdinalIgnoreCase),
              $"rename repaints: {ships[0].DisplayName}");
        var spare = ShipRegistry.ForClass("ddg51").FirstOrDefault(r => ShipRegistry.ShipFor(r.Id) == null) ?? ShipRegistry.Add("ddg51");
        ShipRegistry.Assign(ships[0], spare);
        Check(ships[0].Record == spare && ShipRegistry.ShipFor(rec.Id) == null, $"reassign: D0 now {ships[0].DisplayName}, {rec.Id} is free");
        ShipRegistry.Assign(ships[1], spare);
        Check(ships[1].Record == spare && ships[0].Record == null && ships[0].Markings.Decals.Count == 0,
              "taking a record from another ship clears that ship's marks");
        Check(ShipRegistry.Save(), "save");
        ShipRegistry.Reload();
        Check(ShipRegistry.Get(rec.Id)?.HullNumber == "123", "saved rename reads back");
        rec.Name = oldName; rec.HullNumber = oldNum;
        using (var f = FileAccess.Open(path, FileAccess.ModeFlags.Write)) f.StoreString(original);
        ShipRegistry.Reload();
        Check(ShipRegistry.Get(rec.Id)?.HullNumber == oldNum, "registry file restored");

        world.QueueFree();
        GD.Print(_fails == 0 ? "MARKINGS SELFTEST PASSED" : $"MARKINGS SELFTEST FAILED ({_fails})");
        GameQuit.Request(tree, _fails == 0 ? 0 : 1);
    }
}
