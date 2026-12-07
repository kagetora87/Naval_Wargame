using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Godot;

namespace NavalWargame.Ships.Markings;

/// <summary>One real (or invented) ship in the database: what is painted on its hull.</summary>
public sealed class ShipRecord
{
    /// <summary>Stable key, e.g. "ddg-89". Scenarios and saves refer to ships by this.</summary>
    public string Id { get; set; } = "";
    /// <summary>Model class folder name: ddg51, lcs2, type054b ...</summary>
    public string ClassId { get; set; } = "";
    /// <summary>Navy style key: res://ships/markings/styles/&lt;Navy&gt;_markings.tres (usn, plan ...).</summary>
    public string Navy { get; set; } = "usn";
    /// <summary>Prefix shown in the UI only (USS, PLANS ...). Not painted.</summary>
    public string Prefix { get; set; } = "";
    /// <summary>Ship name as painted (transom name on US ships).</summary>
    public string Name { get; set; } = "";
    /// <summary>Name in the navy's own script for the UI (e.g. 漯河), optional.</summary>
    public string LocalName { get; set; } = "";
    /// <summary>Hull type letters shown in the UI (DDG, LCS, FFG). Not painted.</summary>
    public string Designation { get; set; } = "";
    /// <summary>The painted hull number (pennant), digits only as painted: "89", "2", "545".</summary>
    public string HullNumber { get; set; } = "";

    public string DisplayName =>
        $"{(string.IsNullOrEmpty(Prefix) ? "" : Prefix + " ")}{Name}".Trim()
        + (string.IsNullOrEmpty(HullNumber) ? "" : $" ({(string.IsNullOrEmpty(Designation) ? "" : Designation + "-")}{HullNumber})");

    public ShipRecord Clone() => (ShipRecord)MemberwiseClone();
}

/// <summary>
/// The ship database: names and hull numbers per class, kept in a JSON file so it can be edited in game
/// (Ship Registry panel, ship rename on the own-ship card) or by hand. Ships pick their record by
/// <see cref="Ship.RegistryId"/>, or take the next unused record of their class when spawned.
/// Edits made in a game run from the editor save back into res://; exported games save to user://.
/// </summary>
public static class ShipRegistry
{
    public const string DefaultPath = "res://ships/markings/ship_registry.json";
    public const string UserPath = "user://ship_registry.json";

    private sealed class FileData { public List<ShipRecord> Ships { get; set; } = new(); }

    private static List<ShipRecord> _records;
    private static readonly Dictionary<string, WeakRef> _assigned = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Raised after any record changes (rename, add, remove, reload). Argument: record id, or "" for all.</summary>
    public static event Action<string> Changed;

    public static IReadOnlyList<ShipRecord> Records { get { EnsureLoaded(); return _records; } }

    private static string SavePath => OS.HasFeature("editor") ? DefaultPath : UserPath;

    public static void EnsureLoaded()
    {
        if (_records != null) return;
        _records = LoadFile(FileAccess.FileExists(UserPath) && !OS.HasFeature("editor") ? UserPath : DefaultPath) ?? new List<ShipRecord>();
    }

    private static List<ShipRecord> LoadFile(string path)
    {
        if (!FileAccess.FileExists(path)) return null;
        try
        {
            var d = JsonSerializer.Deserialize<FileData>(FileAccess.GetFileAsString(path));
            return d?.Ships ?? new List<ShipRecord>();
        }
        catch (Exception e)
        {
            GD.PushWarning($"ShipRegistry: could not read {path}: {e.Message}");
            return null;
        }
    }

    public static void Reload()
    {
        _records = null;
        EnsureLoaded();
        Changed?.Invoke("");
    }

    public static bool Save()
    {
        EnsureLoaded();
        string json = JsonSerializer.Serialize(new FileData { Ships = _records },
            new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        using var f = FileAccess.Open(SavePath, FileAccess.ModeFlags.Write);
        if (f == null) { GD.PushWarning($"ShipRegistry: cannot write {SavePath}"); return false; }
        f.StoreString(json + "\n");
        return true;
    }

    public static ShipRecord Get(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;
        EnsureLoaded();
        return _records.FirstOrDefault(r => string.Equals(r.Id, id, StringComparison.OrdinalIgnoreCase));
    }

    public static IEnumerable<ShipRecord> ForClass(string classId)
    {
        EnsureLoaded();
        return _records.Where(r => string.Equals(r.ClassId, classId, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The ship currently wearing this record in the running game, if any.</summary>
    public static Ship ShipFor(string id) =>
        id != null && _assigned.TryGetValue(id, out var w) && w.GetRef().Obj is Ship s && GodotObject.IsInstanceValid(s) ? s : null;

    /// <summary>
    /// Record for a newly spawned ship: its RegistryId if set and known, else the first record of its
    /// class that no live ship wears, else a new invented record (added to the database, not saved).
    /// </summary>
    public static ShipRecord Claim(Ship ship, string classId)
    {
        EnsureLoaded();
        var rec = Get(ship.RegistryId);
        if (rec == null)
        {
            rec = ForClass(classId).FirstOrDefault(r => ShipFor(r.Id) == null);
            if (rec == null && !string.IsNullOrEmpty(classId))
                rec = Add(classId);
        }
        if (rec != null) _assigned[rec.Id] = GodotObject.WeakRef(ship);
        return rec;
    }

    /// <summary>Puts a record on a ship (the ship's previous record becomes free).</summary>
    public static void Assign(Ship ship, ShipRecord rec)
    {
        foreach (var k in _assigned.Where(kv => kv.Value.GetRef().Obj == ship).Select(kv => kv.Key).ToList())
            _assigned.Remove(k);
        if (rec != null)
        {
            if (ShipFor(rec.Id) is Ship other && other != ship) other.ApplyRegistryRecord(null);
            _assigned[rec.Id] = GodotObject.WeakRef(ship);
        }
        ship.ApplyRegistryRecord(rec);
    }

    /// <summary>Adds a record for a class with the next free hull number of that class.</summary>
    public static ShipRecord Add(string classId)
    {
        EnsureLoaded();
        var same = ForClass(classId).ToList();
        var tmpl = same.FirstOrDefault();
        int next = 1 + same.Select(r => int.TryParse(r.HullNumber, out int n) ? n : 0).DefaultIfEmpty(0).Max();
        string id = $"{classId}-{next}";
        while (Get(id) != null) id += "b";
        var rec = new ShipRecord
        {
            Id = id, ClassId = classId, Navy = tmpl?.Navy ?? "usn", Prefix = tmpl?.Prefix ?? "",
            Designation = tmpl?.Designation ?? "", Name = "UNNAMED", HullNumber = next.ToString(),
        };
        _records.Add(rec);
        Changed?.Invoke(rec.Id);
        return rec;
    }

    public static void Remove(ShipRecord rec)
    {
        EnsureLoaded();
        if (rec == null || !_records.Remove(rec)) return;
        _assigned.Remove(rec.Id);
        Changed?.Invoke(rec.Id);
    }

    /// <summary>Call after editing a record's fields: live ships wearing it repaint.</summary>
    public static void NotifyEdited(ShipRecord rec)
    {
        if (rec == null) return;
        ShipFor(rec.Id)?.ApplyRegistryRecord(rec);
        Changed?.Invoke(rec.Id);
    }
}
