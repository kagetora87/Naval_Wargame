using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Godot;

namespace NavalWargame.Dev.Tuning;

/// <summary>How sure a number is, read from its doc comment ("Placeholder", "Estimate", "Published").</summary>
public enum TuningStatus { None, Placeholder, Estimate, Published }

/// <summary>
/// One exported field of a settings resource. Reads and writes the live resource, so a change shows in the running
/// game at once (systems read their settings object each time they use a number). Keeps the value as saved in the
/// file and the value the code gives it by default, for the "changed" and "not default" marks and the revert buttons.
/// </summary>
public sealed class TuningField
{
    public TuningFile File;
    public string Name, Label, Group, Doc = "", Unit = "";
    public TuningStatus Status;
    public Variant.Type Type;
    public PropertyHint Hint;
    public string HintString = "";
    public Variant Default, Saved;
    /// <summary>Range hint: min, max, step (only when <see cref="HasRange"/>).</summary>
    public double Min, Max, Step;
    public bool HasRange;
    public string[] EnumNames = Array.Empty<string>();

    public Variant Value
    {
        get => File.Res.Get(Name);
        set { File.Res.Set(Name, value); File.Res.EmitChanged(); TuningCatalog.NotifyChanged(this); }
    }

    /// <summary>A settings-file picker: a text field with a `*.tres` file hint (a gun's projectile, mount or
    /// magazine, a round's warhead). The choices are the settings files in the same folder as the code default (or
    /// the current value when the default is empty).</summary>
    public bool IsFilePick => Type == Variant.Type.String && Hint == PropertyHint.File && HintString.Contains("tres") && PickFolder.Length > 0;
    public string PickFolder
    {
        get
        {
            string d = Default.AsString();
            if (string.IsNullOrEmpty(d)) d = Saved.AsString();
            if (string.IsNullOrEmpty(d)) d = Value.AsString();
            return string.IsNullOrEmpty(d) ? "" : d.GetBaseDir();
        }
    }

    public bool IsNumber => Type is Variant.Type.Float or Variant.Type.Int && EnumNames.Length == 0;
    public bool Unsaved => !Same(Value, Saved);
    public bool NotDefault => !Same(Value, Default);
    public bool Matches(string q) =>
        string.IsNullOrEmpty(q) || Label.Contains(q, StringComparison.OrdinalIgnoreCase) ||
        Name.Contains(q, StringComparison.OrdinalIgnoreCase) || Group.Contains(q, StringComparison.OrdinalIgnoreCase) ||
        Doc.Contains(q, StringComparison.OrdinalIgnoreCase) || File.Title.Contains(q, StringComparison.OrdinalIgnoreCase);

    public static bool Same(Variant a, Variant b) => GD.VarToStr(a) == GD.VarToStr(b);
    public static string Text(Variant v) => GD.VarToStr(v);
}

/// <summary>One settings file (.tres whose resource has a C# script), e.g. res://weapons/chaff_settings.tres.</summary>
public sealed class TuningFile
{
    public Resource Res;
    public string Path, Title, Category, Doc = "";
    public readonly List<TuningField> Fields = new();
    public bool Unsaved => Fields.Any(f => f.Unsaved);
    public int UnsavedCount => Fields.Count(f => f.Unsaved);

    /// <summary>
    /// Writes the current values into the .tres file in place: each `Name = value` line in the [resource] section is
    /// replaced, missing ones are added, and everything else (header, order, comments) is kept, so the git diff shows
    /// only the numbers that changed. Every field is written out explicitly, so the file always holds the game value
    /// even if a code default changes later.
    /// </summary>
    public Error Save()
    {
        string abs = ProjectSettings.GlobalizePath(Path);
        if (!System.IO.File.Exists(abs)) return Error.FileNotFound;
        // Keep the file's own line endings (Windows checkouts use CRLF), so a save only changes the edited lines.
        string nl = System.IO.File.ReadAllText(abs).Contains("\r\n") ? "\r\n" : "\n";
        string[] lines = System.IO.File.ReadAllLines(abs);
        var outLines = new List<string>();
        var written = new HashSet<string>();
        var byName = Fields.ToDictionary(f => f.Name);
        bool inResource = false, skippingContinuation = false;
        int resourceEnd = -1;
        foreach (string line in lines)
        {
            if (line.StartsWith('['))
            {
                if (inResource) resourceEnd = outLines.Count;
                inResource = line.StartsWith("[resource]");
                skippingContinuation = false;
                outLines.Add(line);
                continue;
            }
            if (inResource)
            {
                Match m = Regex.Match(line, @"^([A-Za-z_][A-Za-z0-9_/]*) = ");
                if (m.Success)
                {
                    skippingContinuation = false;
                    if (byName.TryGetValue(m.Groups[1].Value, out var f))
                    {
                        outLines.Add($"{f.Name} = {GD.VarToStr(f.Value)}");
                        written.Add(f.Name);
                        skippingContinuation = true;   // a multi-line value's tail lines are dropped
                        continue;
                    }
                }
                else if (skippingContinuation && line.Length > 0) continue;
                else skippingContinuation = false;
            }
            outLines.Add(line);
        }
        if (inResource) resourceEnd = outLines.Count;
        if (resourceEnd < 0) return Error.ParseError;
        // Trailing blank lines stay after the new entries.
        while (resourceEnd > 0 && outLines[resourceEnd - 1].Length == 0) resourceEnd--;
        var missing = Fields.Where(f => !written.Contains(f.Name)).Select(f => $"{f.Name} = {GD.VarToStr(f.Value)}");
        outLines.InsertRange(resourceEnd, missing);
        System.IO.File.WriteAllText(abs, string.Join(nl, outLines) + nl);
        foreach (var f in Fields) f.Saved = f.Value;
        TuningCatalog.NotifyChanged(null);
        return Error.Ok;
    }

    public void RevertToSaved() { foreach (var f in Fields) if (f.Unsaved) f.Value = f.Saved; }
}

/// <summary>
/// Finds every settings file in the project (a .tres whose root resource has a script with exported fields) and
/// describes its fields for the Tuning screen: readable labels, groups, units, help text and placeholder/estimate
/// status, all read from the settings class's own source (its `[ExportGroup]`s, range hints and `///` comments).
/// A new weapon's settings file shows up with no extra work.
/// </summary>
public static class TuningCatalog
{
    /// <summary>Raised after any field changes (null = several, e.g. after a save).</summary>
    public static event Action<TuningField> Changed;
    internal static void NotifyChanged(TuningField f) => Changed?.Invoke(f);

    private static readonly string[] SkipDirs = { "captures", "addons" };

    public static List<TuningFile> Discover()
    {
        var paths = new List<string>();
        Walk("res://", paths);
        var files = new List<TuningFile>();
        foreach (string p in paths.OrderBy(p => p))
        {
            try
            {
                var f = Describe(p);
                if (f != null && f.Fields.Count > 0) files.Add(f);
            }
            catch (Exception e) { GD.PushWarning($"Tuning: skipped {p}: {e.Message}"); }
        }
        return files.OrderBy(f => f.Category).ThenBy(f => f.Title).ToList();
    }

    private static void Walk(string dir, List<string> paths)
    {
        using var d = DirAccess.Open(dir);
        if (d == null) return;
        foreach (string sub in d.GetDirectories())
        {
            if (sub.StartsWith('.') || SkipDirs.Contains(sub)) continue;
            Walk(dir.PathJoin(sub), paths);
        }
        foreach (string file in d.GetFiles())
        {
            if (!file.EndsWith(".tres")) continue;
            string path = dir.PathJoin(file);
            // Cheap filter on the header line before loading anything: only resources with a script class.
            using var fa = FileAccess.Open(path, FileAccess.ModeFlags.Read);
            if (fa != null && fa.GetLine().Contains("script_class=")) paths.Add(path);
        }
    }

    private static TuningFile Describe(string path)
    {
        // Same cached instance the game uses (GD.Load reuses it), so edits are live.
        var res = ResourceLoader.Load(path) as Resource;
        var script = res?.GetScript().As<Script>();
        if (script == null) return null;
        var docs = ParseSource(script.ResourcePath, out string classDoc);
        Resource defaults = null;
        try { defaults = Activator.CreateInstance(res.GetType()) as Resource; } catch { }

        var file = new TuningFile { Res = res, Path = path, Doc = classDoc };
        string group = "";
        foreach (var prop in res.GetPropertyList())
        {
            string name = (string)prop["name"];
            var usage = (PropertyUsageFlags)(long)prop["usage"];
            if ((usage & PropertyUsageFlags.Group) != 0) { group = name; continue; }
            if ((usage & PropertyUsageFlags.Category) != 0) { group = ""; continue; }
            if ((usage & PropertyUsageFlags.ScriptVariable) == 0 || (usage & PropertyUsageFlags.Editor) == 0) continue;
            var f = new TuningField
            {
                File = file, Name = name, Group = group, Label = Humanize(name),
                Type = (Variant.Type)(long)prop["type"], Hint = (PropertyHint)(long)prop["hint"],
                HintString = (string)prop["hint_string"],
            };
            f.Saved = f.Value;
            f.Default = defaults != null ? defaults.Get(name) : f.Saved;
            if (docs.TryGetValue(name, out var d)) { f.Doc = d.Doc; f.Unit = d.Unit; }
            if (f.IsFilePick && f.Label.EndsWith(" file")) f.Label = f.Label[..^5];
            f.Status = StatusOf(f.Doc);
            if (string.IsNullOrEmpty(f.Unit)) f.Unit = UnitFromName(name);
            if (f.Hint == PropertyHint.Range)
            {
                var parts = f.HintString.Split(',');
                if (parts.Length >= 2 && double.TryParse(parts[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out f.Min)
                    && double.TryParse(parts[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out f.Max))
                {
                    f.HasRange = true;
                    f.Step = parts.Length >= 3 && double.TryParse(parts[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double st) ? st
                        : (f.Type == Variant.Type.Int ? 1 : 0);
                }
            }
            else if (f.Hint == PropertyHint.Enum)
                f.EnumNames = f.HintString.Split(',').Select(s => s.Split(':')[0]).ToArray();
            file.Fields.Add(f);
        }

        string title = file.Fields.FirstOrDefault(x => x.Name == "DisplayName") is { } dn ? (string)dn.Value : "";
        // No DisplayName: the file name tidied up ("nsm_settings" -> "NSM", "gun_57mm_settings" -> "Gun 57mm").
        if (string.IsNullOrWhiteSpace(title))
        {
            string stem = path.GetFile().GetBaseName().Replace("_settings", "");
            title = string.Join(" ", stem.Split('_').Where(w => w.Length > 0).Select((w, i) =>
                w.Length <= 3 && !Regex.IsMatch(w, "[aeiouy0-9]") ? w.ToUpperInvariant() : i == 0 ? char.ToUpper(w[0]) + w[1..] : w));
        }
        file.Title = title;
        string top = path["res://".Length..].Split('/')[0];
        file.Category = top.Contains('.') ? "Other" : Humanize(char.ToUpper(top[0]) + top[1..]);
        return file;
    }

    // ---- source comments -------------------------------------------------------------------------------------

    private sealed record FieldDoc(string Doc, string Unit);

    private static readonly Regex FieldRx = new(@"\[Export[^\]]*\]\s*(?:\[[^\]]*\]\s*)*public\s+(?:static\s+)?[\w\.<>\[\], ]+?\s+(\w+)\s*(?:=|;|\{)");
    private static readonly Regex UnitRx = new(@"\((kW|m\^2|1/s|m/s|km/h|deg/s|kn/s|1/m|mrad|mm|kg/min|kg/s|kg|dB|deg|degrees|pixels|km|kn|knots|HP/s|HP|t/min|t/h|t/s|t|nm|x|m|s|g|h|0-1)(?=[,);\s])");

    /// <summary>
    /// Reads the `///` comment above each `[Export]` field. A field with no comment of its own directly after a
    /// commented one shares that comment (the settings files describe pairs like "Train and elevation rates" once);
    /// when a shared comment names one unit per field, each field takes its own in order.
    /// </summary>
    private static Dictionary<string, FieldDoc> ParseSource(string scriptPath, out string classDoc)
    {
        classDoc = "";
        var result = new Dictionary<string, FieldDoc>();
        if (string.IsNullOrEmpty(scriptPath) || !FileAccess.FileExists(scriptPath)) return result;
        string[] lines = FileAccess.GetFileAsString(scriptPath).Split('\n');
        var pending = new List<string>();
        string shared = null;
        var sharedNames = new List<string>();

        void FlushShared()
        {
            if (shared == null) return;
            var units = UnitRx.Matches(shared).Select(m => NormUnit(m.Groups[1].Value)).ToList();
            for (int i = 0; i < sharedNames.Count; i++)
            {
                // One unit per field: in order. One unit for several fields (a min/max pair): shared. Otherwise none,
                // and the comment should be split so each field has its own.
                string unit = units.Count == sharedNames.Count ? units[i] : units.Count == 1 ? units[0] : "";
                if (unit.Length == 0 && sharedNames.Count == 1) unit = UnitFromText(shared);
                result[sharedNames[i]] = new FieldDoc(shared, unit);
            }
            shared = null; sharedNames.Clear();
        }

        foreach (string raw in lines)
        {
            string line = raw.Trim();
            if (line.StartsWith("///")) { pending.Add(line[3..].Trim()); continue; }
            if (line.StartsWith("[ExportGroup") || line.StartsWith("[ExportSubgroup")) { FlushShared(); continue; }
            Match m = FieldRx.Match(line);
            if (m.Success)
            {
                string name = m.Groups[1].Value;
                if (pending.Count > 0) { FlushShared(); shared = CleanDoc(pending); }
                if (shared != null) sharedNames.Add(name);
                pending.Clear();
                continue;
            }
            if (line.Contains(" class ") && pending.Count > 0 && classDoc.Length == 0) classDoc = CleanDoc(pending);
            FlushShared();
            pending.Clear();
        }
        FlushShared();
        return result;
    }

    private static string CleanDoc(List<string> lines)
    {
        string s = string.Join(" ", lines);
        s = Regex.Replace(s, @"<see cref=""(?:[\w]+\.)*(\w+)""\s*/>", "$1");
        s = Regex.Replace(s, @"<[^>]+>", "");
        s = Regex.Replace(s, @"\s+", " ").Trim();
        return s;
    }

    /// <summary>Unit from wording when the comment has no bracketed unit: "Seconds ...", "Rounds per minute".</summary>
    private static string UnitFromText(string doc)
    {
        if (Regex.IsMatch(doc, @"^Seconds\b|\bmany seconds\b", RegexOptions.IgnoreCase)) return "s";
        if (Regex.IsMatch(doc, @"^Rounds per minute\b", RegexOptions.IgnoreCase)) return "rpm";
        return "";
    }

    private static string NormUnit(string u) => u switch { "degrees" => "deg", "knots" => "kn", "pixels" => "px", "m^2" => "m²", _ => u };

    private static TuningStatus StatusOf(string doc)
    {
        if (Regex.IsMatch(doc, @"\bplaceholders?\b", RegexOptions.IgnoreCase)) return TuningStatus.Placeholder;
        if (Regex.IsMatch(doc, @"\bestimates?\b", RegexOptions.IgnoreCase)) return TuningStatus.Estimate;
        if (Regex.IsMatch(doc, @"\bpublished\b", RegexOptions.IgnoreCase)) return TuningStatus.Published;
        return TuningStatus.None;
    }

    private static string UnitFromName(string name)
    {
        if (name.EndsWith("Mrad")) return "mrad";
        if (name.EndsWith("Db")) return "dB";
        if (name.EndsWith("Chance") || name.EndsWith("Factor")) return "0-1";
        return "";
    }

    /// <summary>"FireRangeSubsonic" → "Fire range subsonic", "DispersionMrad" → "Dispersion", "FireSoundDb" → "Fire sound level".</summary>
    public static string Humanize(string name)
    {
        if (name.EndsWith("Mrad") && name.Length > 4) name = name[..^4];
        if (name.EndsWith("Db") && name.Length > 2) name = name[..^2] + "Level";
        string[] words = Regex.Split(name.Replace('_', ' '), @"(?<=[a-z0-9])(?=[A-Z])|(?<=[A-Z])(?=[A-Z][a-z])| ");
        var sb = new StringBuilder();
        for (int i = 0; i < words.Length; i++)
        {
            string w = words[i];
            if (w.Length == 0) continue;
            bool acronym = w.Length > 1 && w.All(c => char.IsUpper(c) || char.IsDigit(c));
            if (sb.Length > 0) sb.Append(' ');
            sb.Append(acronym ? w : sb.Length == 0 ? char.ToUpper(w[0]) + w[1..] : w.ToLowerInvariant());
        }
        return sb.ToString();
    }
}
