using System.Collections.Generic;
using Godot;

namespace NavalWargame.Weapons.Parts;

/// <summary>
/// Loads part files (projectile, mount, magazine) by path. The same instance is handed to every gun that points at
/// the file and to the Tuning screen, so an edit shows in every gun at once. A missing or wrong file gives a part
/// with the code defaults (and one warning), so a gun never stops working over a bad path.
/// </summary>
public static class PartFiles
{
    private static readonly Dictionary<(System.Type, string), Resource> _cache = new();

    public static T Load<T>(string path) where T : Resource, new()
    {
        var key = (typeof(T), path ?? "");
        if (_cache.TryGetValue(key, out var r) && r is T hit && GodotObject.IsInstanceValid(hit)) return hit;
        T res = !string.IsNullOrEmpty(path) && ResourceLoader.Exists(path) ? ResourceLoader.Load(path) as T : null;
        if (res == null)
        {
            GD.PushWarning($"Parts: no {typeof(T).Name} at '{path}', using the code defaults");
            res = new T();
        }
        _cache[key] = res;
        return res;
    }

    /// <summary>A part's name without its kind ("Round · 57 mm 3P" gives "57 mm 3P"). Part files carry the kind
    /// in front so they sit together in the Tuning screen's list.</summary>
    public static string Short(string displayName)
    {
        int i = (displayName ?? "").IndexOf(" · ", System.StringComparison.Ordinal);
        return i >= 0 ? displayName[(i + 3)..] : displayName ?? "";
    }

    /// <summary>Every file of one part type in a folder, by path.</summary>
    public static List<string> In(string folder)
    {
        var list = new List<string>();
        using var dir = DirAccess.Open(folder);
        if (dir == null) return list;
        foreach (string f in dir.GetFiles())
            if (f.EndsWith(".tres")) list.Add(folder.PathJoin(f));
        list.Sort();
        return list;
    }
}
