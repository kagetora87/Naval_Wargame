using System.Linq;
using Godot;
using NavalWargame.World;

namespace NavalWargame.Dev.Tuning;

/// <summary>
/// Headless check of the Tuning screen's data side: `godot --headless --path . -- --tuning-selftest` lists every
/// discovered settings field (label, group, unit, status, range) and round-trips a save on the chaff file (change a
/// value, save, check only that line changed, put it back, check the file is byte-identical). Quits by itself.
/// </summary>
public static class TuningSelfTest
{
    public static void Run(SceneTree tree)
    {
        var files = TuningCatalog.Discover();
        int fails = 0;
        foreach (var f in files)
        {
            GD.Print($"FILE [{f.Category}] {f.Title}  {f.Path}  ({f.Fields.Count} fields)");
            foreach (var x in f.Fields)
                GD.Print($"   {x.Group,-14} {x.Label,-30} unit={x.Unit,-6} {x.Status,-11} {x.Type}{(x.HasRange ? $" [{x.Min}..{x.Max} step {x.Step}]" : "")}{(x.EnumNames.Length > 0 ? " {" + string.Join("|", x.EnumNames) + "}" : "")} = {TuningField.Text(x.Value)}  (default {TuningField.Text(x.Default)})  doc: {(x.Doc.Length > 70 ? x.Doc[..70] + "..." : x.Doc)}");
        }

        var chaff = files.FirstOrDefault(f => f.Path.EndsWith("chaff_settings.tres"));
        if (chaff == null) { GD.Print("SELFTEST FAIL: chaff settings not found"); fails++; }
        else
        {
            string abs = ProjectSettings.GlobalizePath(chaff.Path);
            string before = System.IO.File.ReadAllText(abs);
            var field = chaff.Fields.First(x => x.Name == "HangTime");
            Variant old = field.Value;
            field.Value = 42.5f;
            if (!field.Unsaved) { GD.Print("SELFTEST FAIL: change not marked unsaved"); fails++; }
            if (Weapons.ChaffSettings.Default.HangTime != 42.5f) { GD.Print("SELFTEST FAIL: game copy did not see the change (not live)"); fails++; }
            chaff.Save();
            string after = System.IO.File.ReadAllText(abs);
            var diff = before.Split('\n').Zip(after.Split('\n')).Where(p => p.First != p.Second).ToList();
            GD.Print($"SELFTEST changed lines: {string.Join(" | ", diff.Select(d => d.First + " -> " + d.Second))}");
            if (diff.Count != 1 || diff[0].Second.TrimEnd('\r') != "HangTime = 42.5") { GD.Print("SELFTEST FAIL: save diff"); fails++; }
            var fresh = ResourceLoader.Load(chaff.Path, "", ResourceLoader.CacheMode.Ignore);
            if ((float)fresh.Get("HangTime") != 42.5f) { GD.Print("SELFTEST FAIL: saved file does not load back"); fails++; }
            field.Value = old;
            chaff.Save();
            if (System.IO.File.ReadAllText(abs) != before) { GD.Print("SELFTEST FAIL: file not restored byte-identical"); fails++; }
        }
        // Number box formatting and stepping.
        var nb = new NumberBox();
        if (NumberBox.Format(185000, true) != "185 000") { GD.Print("SELFTEST FAIL: format " + NumberBox.Format(185000, true)); fails++; }
        if (nb.StepFor(185000) != 2000 || System.Math.Abs(nb.StepFor(0.35) - 0.005) > 1e-12) { GD.Print($"SELFTEST FAIL: step {nb.StepFor(185000)} {nb.StepFor(0.35)}"); fails++; }
        if (!NumberBox.TryParse("185 000", out double p) || p != 185000) { GD.Print("SELFTEST FAIL: parse"); fails++; }
        nb.Free();
        GD.Print(fails == 0 ? $"SELFTEST PASS ({files.Count} files, {files.Sum(f => f.Fields.Count)} fields)" : $"SELFTEST FAILED ({fails})");
        GameQuit.Request(tree, fails == 0 ? 0 : 1);
    }
}
