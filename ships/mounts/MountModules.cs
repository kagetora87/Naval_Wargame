using System.Collections.Generic;
using Godot;

namespace NavalWargame.Ships.Mounts;

/// <summary>
/// Swappable mount modules (docs/workflows/mount-modules.md). A mount kind (RAM launcher, ESSM launcher, Mk 38 gun...)
/// is its own model, `res://assets/mounts/&lt;kind&gt;/&lt;kind&gt;.gltf`, built by `tools/blender/mounts/`. A ship model
/// carries only a socket: an empty named `Socket_&lt;MountName&gt;` whose Blender custom property `mount` names the kind.
/// Its origin is the centre of the mount's base on the deck and its +Y (Godot -Z) the stowed heading.
///
/// At load the module is instanced under the socket and every node name's `MOUNT` token is replaced by the mount
/// name (`MOUNT_Train` -> `RAM_Fwd_Train`, `Fine_MOUNT_Cables` -> `Fine_RAM_Fwd_Cables`), so the usual
/// <see cref="ModelRig"/> conventions (train, elevation, muzzles, covers, far LOD, fine parts) apply unchanged.
/// Limits come from the ship class's mount file when it has one for that name, else from the kind's default file
/// `res://ships/mounts/kinds/&lt;kind&gt;.tres`.
/// </summary>
public static class MountModules
{
    public const string SocketPrefix = "Socket_";
    public const string Token = "MOUNT";
    public const string KindsDir = "res://ships/mounts/kinds/";

    private static readonly Dictionary<string, string> Aliases = new()
    {
        ["type517"] = "type517b",
        ["yu7_triple"] = "svtt",
        ["mk32"] = "svtt",
        ["wtd"] = "watertight_door",
    };

    private static string ResolveKind(string kind) =>
        !string.IsNullOrEmpty(kind) && Aliases.TryGetValue(kind, out string mapped) ? mapped : kind;

    public static string ScenePath(string kind)
    {
        string k = ResolveKind(kind);
        string mountPath = $"res://assets/mounts/{k}/{k}.gltf";
        if (ResourceLoader.Exists(mountPath)) return mountPath;
        string radarPath = $"res://assets/radars/{k}/{k}.gltf";
        if (ResourceLoader.Exists(radarPath)) return radarPath;
        string propPath = $"res://assets/props/{k}/{k}.gltf";
        if (ResourceLoader.Exists(propPath)) return propPath;
        return mountPath;
    }

    /// <summary>Kind named by a socket: its glTF extras "mount", else empty.</summary>
    public static string KindOf(Node socket)
    {
        if (socket.HasMeta("extras") && socket.GetMeta("extras").AsGodotDictionary() is { } d && d.ContainsKey("mount"))
            return d["mount"].AsString();
        return "";
    }

    /// <summary>Every socket under a model (depth first).</summary>
    public static List<Node3D> FindSockets(Node root)
    {
        var list = new List<Node3D>();
        var stack = new Stack<Node>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            Node n = stack.Pop();
            if (n is Node3D n3 && n3.Name.ToString().StartsWith(SocketPrefix)) list.Add(n3);
            foreach (Node c in n.GetChildren()) stack.Push(c);
        }
        return list;
    }

    /// <summary>Instances module <paramref name="kind"/> under <paramref name="socket"/>, replacing any module already
    /// there. Returns the module's root, or null when the kind has no model.</summary>
    public static Node3D Fit(Node3D socket, string kind)
    {
        string mountName = socket.Name.ToString()[SocketPrefix.Length..];
        foreach (Node c in socket.GetChildren())
            if (c.HasMeta("mount_module")) { socket.RemoveChild(c); c.QueueFree(); }
        if (string.IsNullOrEmpty(kind)) return null;
        if (!ResourceLoader.Exists(ScenePath(kind)) || GD.Load<PackedScene>(ScenePath(kind)) is not PackedScene ps)
        {
            GD.PushWarning($"MountModules: no model for kind '{kind}' at {ScenePath(kind)} (socket {socket.Name})");
            return null;
        }
        var module = ps.Instantiate<Node3D>();
        module.SetMeta("mount_module", kind);
        Rename(module, mountName);
        module.Name = mountName + "_Module";
        socket.AddChild(module);
        return module;
    }

    private static void Rename(Node n, string mountName)
    {
        foreach (Node c in n.GetChildren())
        {
            string nm = c.Name;
            if (nm.Contains(Token)) c.Name = nm.Replace(Token, mountName);
            Rename(c, mountName);
        }
    }

    /// <summary>Default limits file of a kind (null when it has none).</summary>
    public static MountSettings KindDefaults(string kind)
    {
        string k = ResolveKind(kind);
        string p = KindsDir + k + ".tres";
        return ResourceLoader.Exists(p) ? ResourceLoader.Load<MountSettings>(p) : null;
    }
}
