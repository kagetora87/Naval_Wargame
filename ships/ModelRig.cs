using System.Collections.Generic;
using Godot;
using Mounts_ = NavalWargame.Ships.Mounts;

namespace NavalWargame.Ships;

/// <summary>
/// Drives an imported ship model generically by node-name convention (see docs/workflows/ship-model-blender.md):
///   X_Train   turns about local +Y (train), X_Elev about local +X (elevation), both under mount X;
///   X_Rot     spins continuously (radars), rpm from <see cref="SpinRpm"/>;
///   X_Door_P/S hinged covers, opened by <see cref="SetDeploy"/>; X_Cover_* hinged and X_Slide_* sliding covers
///   (angle / travel from glTF extras open_deg / slide_m, lift_m, fwd_m, window win0..win1), opened per group by SetDeploy(group, v);
///   Exhaust_* emitter points get smoke; LCS2_Far style "*_Far" meshes are the far LOD.
/// Every control is 0-1: train01 0 = stowed, v turns v*360 deg clockwise seen from above
/// (blind arcs clamp to the nearest limit); elev01 0 = stowed, 1 = max elevation, negative = depression.
/// </summary>
public partial class ModelRig : Node
{
    public sealed class MountLimits
    {
        public float TrainMin = -180f, TrainMax = 180f;   // degrees clockwise from the stowed heading
        public float ElevMin, ElevMax = 60f;               // degrees
        public float StowYaw;                              // model heading offset of the stowed pose
        public float TrainSpeed = 30f, ElevSpeed = 20f;     // deg/s slew rates
    }

    /// <summary>Fallback per-mount limits by mount name, used only when the ship class has no mount file in
    /// `res://ships/mounts/&lt;class&gt;/` (see <see cref="Mounts.MountSettings"/>); mounts in neither get the defaults.</summary>
    public static readonly Dictionary<string, MountLimits> Limits = new()
    {
        ["Mk110"] = new() { TrainMin = -150, TrainMax = 150, ElevMin = -5, ElevMax = 77, TrainSpeed = 40, ElevSpeed = 30 },
        ["SeaRAM"] = new() { TrainMin = -155, TrainMax = 155, ElevMin = -10, ElevMax = 80, StowYaw = 180, TrainSpeed = 60, ElevSpeed = 50 },
        ["EO_Ball"] = new() { TrainMin = -170, TrainMax = 170, ElevMin = -20, ElevMax = 80, TrainSpeed = 60, ElevSpeed = 40 },
        // Arleigh Burke Flight IIA (DDG-51 class, tools/blender/ddg51): every mount is built facing the bow
        ["Mk45"] = new() { TrainMin = -170, TrainMax = 170, ElevMin = 0, ElevMax = 65, TrainSpeed = 30, ElevSpeed = 20 },
        ["CIWS_Fwd"] = new() { TrainMin = -150, TrainMax = 150, ElevMin = -25, ElevMax = 85, TrainSpeed = 115, ElevSpeed = 100 },
        ["CIWS_Aft"] = new() { TrainMin = -150, TrainMax = 150, ElevMin = -25, ElevMax = 85, StowYaw = 180, TrainSpeed = 115, ElevSpeed = 100 },
        ["SPG62_Fwd"] = new() { TrainMin = -165, TrainMax = 165, ElevMin = -5, ElevMax = 85, TrainSpeed = 50, ElevSpeed = 40 },
        // the two aft directors stand in tandem on the centreline (P = forward upper, S = aft lower), stowed facing aft
        ["SPG62_Aft_P"] = new() { TrainMin = -150, TrainMax = 150, ElevMin = -5, ElevMax = 85, StowYaw = 180, TrainSpeed = 50, ElevSpeed = 40 },
        ["SPG62_Aft_S"] = new() { TrainMin = -150, TrainMax = 150, ElevMin = -5, ElevMax = 85, StowYaw = 180, TrainSpeed = 50, ElevSpeed = 40 },
        ["Mk38_P"] = new() { TrainMin = -120, TrainMax = 120, ElevMin = -5, ElevMax = 40, StowYaw = -90, TrainSpeed = 60, ElevSpeed = 45 },
        ["Mk38_S"] = new() { TrainMin = -120, TrainMax = 120, ElevMin = -5, ElevMax = 40, StowYaw = 90, TrainSpeed = 60, ElevSpeed = 45 },
        ["Torpedo_P"] = new() { TrainMin = -45, TrainMax = 0, ElevMin = 0, ElevMax = 0, TrainSpeed = 20, ElevSpeed = 0 },
        ["Torpedo_S"] = new() { TrainMin = 0, TrainMax = 45, ElevMin = 0, ElevMax = 0, TrainSpeed = 20, ElevSpeed = 0 },
        ["Davit_S"] = new() { TrainMin = 0, TrainMax = 180, ElevMin = 0, ElevMax = 0, TrainSpeed = 15, ElevSpeed = 0 },
    };

    /// <summary>Fallback antenna rpm by spinner name, used only when the class has no spinner file.</summary>
    public static readonly Dictionary<string, float> SpinRpm = new()
    {
        ["SeaGiraffe"] = 60f, ["NavRadar_Fwd"] = 24f, ["NavRadar_Mast"] = 24f, ["SPS67"] = 15f, ["NavRadar"] = 24f,
    };

    public sealed class Mount
    {
        public string Name;
        public Node3D Train, Elev;
        public MountLimits L;
        /// <summary>Class mount file (Tuning screen); copied into <see cref="L"/> every frame so edits apply live.</summary>
        public Mounts.MountSettings Settings;
        public float Train01, Elev01;          // commanded
        public float TrainDeg, ElevDeg;        // current (slewing)
        public bool Instant;
        /// <summary>Jammed by blast damage (ships/damage): frozen where it was left, commands are ignored.</summary>
        public bool Jammed;
    }

    public Node3D Model;
    public Ship Ship;
    /// <summary>Folder of this ship class's mount and spinner files (e.g. res://ships/mounts/ddg51/); empty = fallbacks only.</summary>
    public string MountsDir = "";
    public float FarDistance = 1400f;
    public readonly Dictionary<string, Mount> Mounts = new();
    private readonly Dictionary<string, Mounts.MountSettings> _mountFiles = new();
    private readonly Dictionary<string, Mounts.SpinnerSettings> _spinnerFiles = new();
    private readonly List<(Node3D node, float rpm, string key)> _spinners = new();
    private readonly HashSet<string> _stopped = new();

    /// <summary>Damage rules: a knocked-out system whose name matches a spinner (a radar) stops turning until repaired.</summary>
    public void SetSystemUp(string system, bool up)
    {
        if (up) _stopped.Remove(system); else _stopped.Add(system);
    }
    private readonly List<(Node3D node, float sign)> _doors = new();
    /// <summary>Hinged covers (X_Cover_N): turn about their local X; open angle from the node's glTF extras
    /// "open_deg" (Blender custom property), else 110 deg outward.</summary>
    /// Extras "win0"/"win1" window the cover's swing inside its group's 0-1 range, as for slides (Yuzhao well gate:
    /// upper leaf lifts first, lower leaf drops after).
    private readonly List<(Node3D node, Basis rest, string group, float openDeg, float w0, float w1)> _covers = new();
    /// <summary>Per-group travel rate (fraction of the 0-1 range per second) from a part's glTF extra "rate";
    /// groups without one use the name defaults (Elevator 0.07, Hangar/BoatBay 0.12, else 1.5).</summary>
    private readonly Dictionary<string, float> _groupRates = new();
    /// <summary>Sliding parts (X_Slide_N): move by the extras "slide_m" along local X, "lift_m" along local up and
    /// "fwd_m" along local forward (metres), when the group goes 0 -> 1. Extras "win0"/"win1" set the part of the
    /// group's 0-1 range over which this part moves (default 0-1), so one group can sequence several parts
    /// (LHA elevator: guard rail rises first, platform travels, sill drops last). No travel extras: 1 m along X.</summary>
    private readonly List<(Node3D node, Vector3 rest, string group, Vector3 travel, float w0, float w1)> _slides = new();
    /// <summary>Roller doors (X_Roll): origin on the top edge, roll up by shrinking toward it.</summary>
    private readonly List<(Node3D node, string group)> _rolls = new();
    private readonly Dictionary<string, (float cur, float target)> _groups = new();
    private readonly Dictionary<string, (float cur, float target)> _coverOverrides = new();
    private readonly List<GpuParticles3D> _smoke = new();
    private float _deploy, _deployTarget;
    /// <summary>Ballast (an empty named "Ballast" with extras settle_m, trim_deg, rate): deploy group "Ballast" 0-1 sinks
    /// the ship by settle_m and trims it by trim_deg (positive = bow up, as DamageTrimDeg) at 1; Ship adds these to its
    /// visual pose. Type 072-III: stern-down trim that floods the stern dock.</summary>
    private float _ballastSettle, _ballastTrim;
    private bool _hasBallast;
    public float BallastSettle => _hasBallast ? _ballastSettle * _groups["Ballast"].cur : 0f;
    public float BallastTrimDeg => _hasBallast ? _ballastTrim * _groups["Ballast"].cur : 0f;
    /// <summary>Water masks that switch off with a group (extras wet_group = group name, wet_above = 0-1 value above
    /// which the sea is let in): a dock that floods when the ship ballasts down.</summary>
    private readonly List<(Node3D node, string group, float above)> _wetMasks = new();
    /// <summary>Interiors (a node named "Interior_*" with extras show_groups = "Bow,Stern" and show_dist in metres):
    /// drawn only while one of those groups is open, and only within show_dist of the camera.</summary>
    private readonly List<(Node3D node, string[] groups, float dist)> _interiors = new();

    public override void _Ready()
    {
        LoadClassFiles();
        foreach (var socket in Mounts_.MountModules.FindSockets(Model))
            FitSocket(socket, Mounts_.MountModules.KindOf(socket));
        Scan(Model);
        foreach (var m in Mounts.Values) Apply(m);
        SetupMaterials(Model);
        foreach (var socket in Mounts_.MountModules.FindSockets(Model)) MatchMountPaint(socket);
        SetupLods(Model);
        ApplyGroups();
        foreach (Node3D e in FindAll(Model, n => n.Name.ToString().StartsWith("Exhaust_")))
            AddSmoke(e);
        GD.Print($"ModelRig: {Mounts.Count} mounts, {_spinners.Count} spinners, {_doors.Count} doors, {_covers.Count} covers, {_slides.Count} sliding doors, {_rolls.Count} roller doors, {_smoke.Count} smoke emitters");
    }

    // ---------------------------------------------------------------- discovery
    /// <summary>Reads every MountSettings / SpinnerSettings file in <see cref="MountsDir"/>, keyed by node name.</summary>
    private void LoadClassFiles()
    {
        if (string.IsNullOrEmpty(MountsDir)) return;
        using var d = DirAccess.Open(MountsDir);
        if (d == null) return;
        foreach (string f in d.GetFiles())
        {
            string file = f.EndsWith(".remap") ? f[..^6] : f;
            if (!file.EndsWith(".tres")) continue;
            var res = ResourceLoader.Load(MountsDir.PathJoin(file));
            if (res is Mounts.MountSettings ms && ms.MountName != "") _mountFiles[ms.MountName] = ms;
            else if (res is Mounts.SpinnerSettings ss && ss.SpinnerName != "") _spinnerFiles[ss.SpinnerName] = ss;
        }
    }

    /// <summary>Current rpm of a spinner: its class file (live) if there is one, else the fallback.</summary>
    private float RpmOf(string key, float fallback) => _spinnerFiles.TryGetValue(key, out var s) ? s.Rpm : fallback;
    private void Scan(Node n)
    {
        foreach (Node c in n.GetChildren())
        {
            string nm = c.Name;
            if (c is Node3D c3)
            {
                if (nm.EndsWith("_Train")) GetMount(nm[..^6]).Train = c3;
                else if (nm.EndsWith("_Elev")) GetMount(nm[..^5]).Elev = c3;
                else if (nm.EndsWith("_Rot"))
                {
                    string key = nm[..^4];
                    _spinners.Add((c3, SpinRpm.TryGetValue(key, out float r) ? r : 20f, key));
                }
                else if (nm.Contains("_Cover_"))
                {
                    string g = nm[..nm.IndexOf("_Cover_")];
                    float w0 = Extra(c3, "win0", 0f), w1 = Extra(c3, "win1", 1f);
                    _covers.Add((c3, c3.Basis, g, Extra(c3, "open_deg", 110f), w0, Mathf.Max(w1, w0 + 1e-3f)));
                    _groups.TryAdd(g, (0f, 0f));
                }
                else if (nm.Contains("_Slide_")) { string g = nm[..nm.IndexOf("_Slide_")]; _slides.Add(SlideOf(c3, g)); _groups.TryAdd(g, (0f, 0f)); }
                else if (nm.EndsWith("_Roll")) { string g = nm[..^5]; _rolls.Add((c3, g)); _groups.TryAdd(g, (0f, 0f)); }
                else if (nm.Contains("_Door_")) _doors.Add((c3, nm.EndsWith("_P") ? 1f : -1f));
                else if (nm.StartsWith("WaterMask"))
                {
                    // well deck open to the sea: the ocean surface is not drawn inside this box (Water.Ocean.DryVolumes)
                    c3.SetMeta("half_x", Extra(c3, "half_x", 1f));
                    c3.SetMeta("half_up", Extra(c3, "half_up", 1f));
                    c3.SetMeta("half_fwd", Extra(c3, "half_fwd", 1f));
                    Water.Ocean.DryVolumes.Add(c3);
                    string wg = ExtraStr(c3, "wet_group");
                    if (wg != "") _wetMasks.Add((c3, wg, Extra(c3, "wet_above", 0.5f)));
                }   // hinge on the outboard edge, open up and out
                else if (nm == "Ballast")
                {
                    _hasBallast = true;
                    _ballastSettle = Extra(c3, "settle_m", 0f);
                    _ballastTrim = Extra(c3, "trim_deg", 0f);
                    _groups.TryAdd("Ballast", (0f, 0f));
                    if (HasExtra(c3, "rate")) _groupRates["Ballast"] = Extra(c3, "rate", 0.02f);
                }
                else if (nm.StartsWith("Interior_") && !(c3 is MeshInstance3D) && HasExtra(c3, "show_groups"))
                    _interiors.Add((c3, ExtraStr(c3, "show_groups").Split(','), Extra(c3, "show_dist", 250f)));
            }
            if (c is Node3D r3 && HasExtra(r3, "rate") && (nm.Contains("_Cover_") || nm.Contains("_Slide_") || nm.EndsWith("_Roll")))
            {
                string g = nm.Contains("_Cover_") ? nm[..nm.IndexOf("_Cover_")] : nm.Contains("_Slide_") ? nm[..nm.IndexOf("_Slide_")] : nm[..^5];
                _groupRates[g] = Extra(r3, "rate", 1.5f);
            }
            Scan(c);
        }
    }

    /// <summary>A number from the node's glTF extras (Blender custom properties), imported as the "extras" metadata.</summary>
    private static float Extra(Node n, string key, float fallback)
    {
        if (n.HasMeta("extras") && n.GetMeta("extras").AsGodotDictionary() is { } d && d.ContainsKey(key))
            return (float)d[key].AsDouble();
        return fallback;
    }

    /// <summary>A string from the node's glTF extras, or "".</summary>
    private static string ExtraStr(Node n, string key)
    {
        if (n.HasMeta("extras") && n.GetMeta("extras").AsGodotDictionary() is { } d && d.ContainsKey(key))
            return d[key].AsString();
        return "";
    }

    private static (Node3D, Vector3, string, Vector3, float, float) SlideOf(Node3D n, string group)
    {
        bool any = HasExtra(n, "slide_m") || HasExtra(n, "lift_m") || HasExtra(n, "fwd_m");
        Basis b = n.Basis;
        Vector3 travel = b.X * Extra(n, "slide_m", any ? 0f : 1f) + b.Y * Extra(n, "lift_m", 0f) - b.Z * Extra(n, "fwd_m", 0f);
        float w0 = Extra(n, "win0", 0f), w1 = Extra(n, "win1", 1f);
        return (n, n.Position, group, travel, w0, Mathf.Max(w1, w0 + 1e-3f));
    }

    private static bool HasExtra(Node n, string key) =>
        n.HasMeta("extras") && n.GetMeta("extras").AsGodotDictionary() is { } d && d.ContainsKey(key);

    private Mount GetMount(string name)
    {
        if (!Mounts.TryGetValue(name, out var m))
        {
            m = new Mount { Name = name };
            if (_mountFiles.TryGetValue(name, out var file))
            {
                m.Settings = file;
                m.L = new MountLimits();
                file.CopyTo(m.L);
            }
            else if (_kinds.TryGetValue(name, out var kind) && Mounts_.MountModules.KindDefaults(kind) is { } kd)
            {
                m.Settings = kd;                 // the module kind's default file (live on the Tuning screen)
                m.L = new MountLimits();
                kd.CopyTo(m.L);
            }
            else
                m.L = Limits.TryGetValue(name, out var l) ? l : new MountLimits();
            Mounts[name] = m;
        }
        return m;
    }

    private static IEnumerable<Node3D> FindAll(Node root, System.Func<Node3D, bool> pred)
    {
        var stack = new Stack<Node>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            Node n = stack.Pop();
            if (n is Node3D n3 && pred(n3)) yield return n3;
            foreach (Node c in n.GetChildren()) stack.Push(c);
        }
    }

    // ---------------------------------------------------------------- swappable mount modules
    /// <summary>Kind of the module fitted at each socket, by mount name (see <see cref="Mounts_.MountModules"/>).</summary>
    private readonly Dictionary<string, string> _kinds = new();
    public IReadOnlyDictionary<string, string> MountKinds => _kinds;

    private void FitSocket(Node3D socket, string kind)
    {
        string name = socket.Name.ToString()[Mounts_.MountModules.SocketPrefix.Length..];
        if (Mounts_.MountModules.Fit(socket, kind) != null) _kinds[name] = kind;
        else _kinds.Remove(name);
    }

    /// <summary>Swaps the module at socket `Socket_&lt;mountName&gt;` for another kind at runtime ("" removes it).
    /// Keeps the mount's commanded train/elevation. Returns false when the model has no such socket.</summary>
    public bool SwapMount(string mountName, string kind)
    {
        if (Model.FindChild(Mounts_.MountModules.SocketPrefix + mountName, true, false) is not Node3D socket) return false;
        Mounts.TryGetValue(mountName, out var old);
        // forget everything the old module brought in
        foreach (var key in new List<string>(Mounts.Keys))
            if (Mounts[key].Train is { } t && socket.IsAncestorOf(t) || Mounts[key].Elev is { } e && socket.IsAncestorOf(e))
                Mounts.Remove(key);
        _spinners.RemoveAll(x => socket.IsAncestorOf(x.node));
        _covers.RemoveAll(x => socket.IsAncestorOf(x.node));
        _slides.RemoveAll(x => socket.IsAncestorOf(x.node));
        _rolls.RemoveAll(x => socket.IsAncestorOf(x.node));
        _doors.RemoveAll(x => socket.IsAncestorOf(x.node));
        _smoke.RemoveAll(x => socket.IsAncestorOf(x));
        FitSocket(socket, kind);
        Scan(socket);
        SetupMaterials(socket);
        MatchMountPaint(socket);
        SetupLods(socket);
        if (Mounts.TryGetValue(mountName, out var m))
        {
            if (old != null) { m.Train01 = old.Train01; m.Elev01 = old.Elev01; }
            m.TrainDeg = TrainDegFor(m);
            m.ElevDeg = ElevDegFor(m);
            Apply(m);
        }
        return true;
    }

    // ---------------------------------------------------------------- controls
    /// <summary>Commands a mount (train01, elev01 in the 0-1 convention). instant skips slewing.</summary>
    public void SetMount(string name, float train01, float elev01, bool instant = false)
    {
        if (!Mounts.TryGetValue(name, out var m) || m.Jammed) return;
        m.Train01 = train01;
        m.Elev01 = elev01;
        m.Instant = instant;
        if (instant)
        {
            m.TrainDeg = TrainDegFor(m);
            m.ElevDeg = ElevDegFor(m);
            Apply(m);
        }
    }

    /// <summary>Blast damage (ships/damage/ShipPartDamage.cs): the mount stops where it is, knocked off by trainDeg
    /// and elevDeg (an odd angle), and ignores every later command. detached: it has been torn off, leave it alone.</summary>
    public void Jam(string name, float trainDeg, float elevDeg, bool detached = false)
    {
        if (!Mounts.TryGetValue(name, out var m) || m.Jammed) return;
        m.Jammed = true;
        if (detached) return;
        m.TrainDeg += trainDeg;
        m.ElevDeg = Mathf.Clamp(m.ElevDeg + elevDeg, -15f, 85f);
        Apply(m);
    }

    /// <summary>Opens (1) or closes (0) one deployable group: launcher covers by mount ("NSM_S", "SeaRAM"),
    /// roller doors ("Hangar_Door_P"). A group name matches every group that starts with it ("Hangar", "NSM").</summary>
    public void SetDeploy(string group, float deploy01, bool instant = false)
    {
        foreach (var g in new List<string>(_groups.Keys))
            if (g.StartsWith(group))
            {
                float t = Mathf.Clamp(deploy01, 0f, 1f);
                _groups[g] = (instant ? t : _groups[g].cur, t);
            }
        if (instant) ApplyGroups();
    }

    public IEnumerable<string> DeployGroups => _groups.Keys;

    /// <summary>Nodes moved by a deploy group (covers, sliding and roller doors; same prefix match as SetDeploy).
    /// Used to frame the ship review's rig shots.</summary>
    public IEnumerable<Node3D> DeployGroupNodes(string group)
    {
        foreach (var c in _covers) if (c.group.StartsWith(group)) yield return c.node;
        foreach (var s in _slides) if (s.group.StartsWith(group)) yield return s.node;
        foreach (var r in _rolls) if (r.group.StartsWith(group)) yield return r.node;
    }

    /// <summary>Chaff: hides the cartridge in tube n (1-based) of a launcher ("Chaff_S", "Chaff_P") once fired;
    /// reload shows it again. The tube stays open and empty.</summary>
    public void SetChaffRound(string launcher, int n, bool loaded)
    {
        if (Model.FindChild($"{launcher}_Round_{n}", true, false) is Node3D r) r.Visible = loaded;
    }

    /// <summary>Opens (1) or closes (0) a single named hinged cover (e.g. "VLS_Cover_01") independently of its group.</summary>
    public bool SetCover(string coverName, float open01, bool instant = false)
    {
        if (string.IsNullOrEmpty(coverName)) return false;
        bool found = false;
        foreach (var (n, _, _, _, _, _) in _covers)
            if (n.Name == coverName) { found = true; break; }
        if (!found) return false;
        float t = Mathf.Clamp(open01, 0f, 1f);
        float cur = _coverOverrides.TryGetValue(coverName, out var st) ? st.cur : 0f;
        _coverOverrides[coverName] = (instant ? t : cur, t);
        if (instant) ApplyGroups();
        return true;
    }

    private void ApplyGroups()
    {
        foreach (var (n, rest, g, deg, w0, w1) in _covers)
        {
            float v = _coverOverrides.TryGetValue(n.Name, out var ov) ? ov.cur
                : Mathf.Clamp((_groups[g].cur - w0) / (w1 - w0), 0f, 1f);
            n.Basis = rest * new Basis(Vector3.Right, Mathf.DegToRad(deg * v));
        }
        foreach (var (n, rest, g, travel, w0, w1) in _slides)
            n.Position = rest + travel * Mathf.Clamp((_groups[g].cur - w0) / (w1 - w0), 0f, 1f);
        foreach (var (n, g) in _rolls)
            n.Scale = new Vector3(1f, Mathf.Max(0.04f, 1f - _groups[g].cur), 1f);
        foreach (var (n, g, above) in _wetMasks)
            n.Visible = !(_groups.TryGetValue(g, out var gv) && gv.cur > above);   // hidden masks are skipped by the ocean
        foreach (var (n, gs, _) in _interiors)
        {
            bool open = false;
            foreach (var g in gs)
                foreach (var kv in _groups)
                    if (kv.Key.StartsWith(g) && kv.Value.cur > 0.001f) open = true;
            n.Visible = open;
        }
    }

    /// <summary>Opens (1) or closes (0) the Hellfire VLS hatch doors.</summary>
    public void SetDeploy(float deploy01, bool instant = false)
    {
        _deployTarget = Mathf.Clamp(deploy01, 0f, 1f);
        if (instant) { _deploy = _deployTarget; ApplyDoors(); }
    }

    public static float TrainDegFor(Mount m)
    {
        float d = Mathf.PosMod(m.Train01, 1f) * 360f;
        if (d > 180f) d -= 360f;           // -180..180, clockwise positive
        if (d > m.L.TrainMax || d < m.L.TrainMin)
            d = Mathf.Abs(d - m.L.TrainMax) < Mathf.Abs(d - m.L.TrainMin) ? m.L.TrainMax : m.L.TrainMin;
        return d;
    }

    public static float ElevDegFor(Mount m) =>
        m.Elev01 >= 0f ? Mathf.Lerp(0f, m.L.ElevMax, Mathf.Min(m.Elev01, 1f)) : Mathf.Max(m.Elev01 * m.L.ElevMax, m.L.ElevMin);

    private static void Apply(Mount m)
    {
        if (m.Train != null)
            m.Train.Rotation = new Vector3(0f, -Mathf.DegToRad(m.TrainDeg + m.L.StowYaw), 0f);
        if (m.Elev != null)
            m.Elev.Rotation = new Vector3(Mathf.DegToRad(m.ElevDeg), 0f, 0f);
    }

    private void ApplyDoors()
    {
        foreach (var (n, s) in _doors)
            n.Rotation = new Vector3(0f, 0f, s * Mathf.DegToRad(100f * _deploy));
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        foreach (var m in Mounts.Values)
        {
            if (m.Jammed) continue;
            m.Settings?.CopyTo(m.L);           // Tuning-screen edits apply live
            m.TrainDeg = Mathf.MoveToward(m.TrainDeg, TrainDegFor(m), m.L.TrainSpeed * dt);
            m.ElevDeg = Mathf.MoveToward(m.ElevDeg, ElevDegFor(m), m.L.ElevSpeed * dt);
            Apply(m);
        }
        foreach (var (n, rpm, key) in _spinners)
            if (!_stopped.Contains(key)) n.RotateY(-RpmOf(key, rpm) / 60f * Mathf.Tau * dt);
        bool moved = false;
        foreach (var g in new List<string>(_groups.Keys))
        {
            var (cur, target) = _groups[g];
            if (cur == target) continue;
            // deck-edge elevators ~14 s per trip, roller doors and hangar cranes ~8 s, cell covers pop open fast
            float rate = _groupRates.TryGetValue(g, out float gr) ? gr : g.StartsWith("Elevator") ? 0.07f : g.StartsWith("Hangar") || g.StartsWith("BoatBay") ? 0.12f : 1.5f;
            _groups[g] = (Mathf.MoveToward(cur, target, rate * dt), target);
            moved = true;
        }
        foreach (var k in new List<string>(_coverOverrides.Keys))
        {
            var (cur, target) = _coverOverrides[k];
            if (cur == target) continue;
            _coverOverrides[k] = (Mathf.MoveToward(cur, target, 1.5f * dt), target);
            moved = true;
        }
        if (moved) ApplyGroups();
        if (_deploy != _deployTarget)
        {
            _deploy = Mathf.MoveToward(_deploy, _deployTarget, 0.5f * dt);
            ApplyDoors();
        }
        if (Ship != null)
        {
            float k = Mathf.Clamp(Ship.Speed / 12f, 0.15f, 1.5f);
            foreach (var p in _smoke) p.AmountRatio = Mathf.Clamp(k, 0.1f, 1f);
        }
    }

    // ---------------------------------------------------------------- materials and LODs
    public static void DumpMaterials(Node root)
    {
        var seen = new HashSet<Material>();
        foreach (Node3D n in FindAll(root, x => x is MeshInstance3D))
        {
            var mi = (MeshInstance3D)n;
            for (int s = 0; s < mi.Mesh.GetSurfaceCount(); s++)
                if (mi.Mesh.SurfaceGetMaterial(s) is BaseMaterial3D m && seen.Add(m))
                    GD.Print($"mat {m.ResourceName} ({m.GetClass()}): alb={m.AlbedoTexture?.ResourcePath} rough={m.RoughnessTexture?.ResourcePath}/{m.RoughnessTextureChannel} ao={m.AOEnabled}:{m.AOTexture?.ResourcePath} uv2={m.AOOnUV2} transp={m.Transparency}");
        }
    }

    // ---------------------------------------------------------------- mount paint matched to the ship
    /// <summary>Modules are shared between ships and made apart from them, so their paint rarely matches the hull
    /// (Gemini modules came out 30-60% brighter than the PLAN ships). Every module material whose name contains
    /// "Paint" gets a per-instance copy whose albedo colour is scaled so its mean albedo equals the ship's own
    /// superstructure paint (material M_Super). Module texture detail, normals, roughness and AO are kept.</summary>
    private static readonly Dictionary<Texture2D, Color> MeanCache = new();
    private Color? _shipPaint;
    public static bool MatchPaint = System.Environment.GetEnvironmentVariable("MOUNT_PAINT") != "0";   // MOUNT_PAINT=0: off, for before/after captures

    private static Color MeanAlbedo(StandardMaterial3D m)
    {
        Color c = m.AlbedoColor;
        if (m.AlbedoTexture is not Texture2D t) return c;
        if (!MeanCache.TryGetValue(t, out Color mean))
        {
            mean = new Color(0.5f, 0.5f, 0.5f);
            Image img = t.GetImage();
            if (img != null)
            {
                img = (Image)img.Duplicate();
                if (img.IsCompressed()) img.Decompress();
                img.Resize(16, 16, Image.Interpolation.Bilinear);
                float r = 0, g = 0, b = 0;
                for (int y = 0; y < 16; y++)
                    for (int x = 0; x < 16; x++) { Color p = img.GetPixel(x, y); r += p.R; g += p.G; b += p.B; }
                mean = new Color(r / 256f, g / 256f, b / 256f);
            }
            MeanCache[t] = mean;
        }
        return new Color(mean.R * c.R, mean.G * c.G, mean.B * c.B);
    }

    private Color? ShipPaint()
    {
        if (_shipPaint != null) return _shipPaint;
        Color? fallback = null;
        foreach (Node3D n in FindAll(Model, x => x is MeshInstance3D))
        {
            var mi = (MeshInstance3D)n;
            if (mi.Mesh == null || IsInSocket(mi)) continue;
            for (int s = 0; s < mi.Mesh.GetSurfaceCount(); s++)
            {
                if (mi.Mesh.SurfaceGetMaterial(s) is not StandardMaterial3D m) continue;
                if (m.ResourceName == "M_Super")
                    return _shipPaint = MeanAlbedo(m);
                if (fallback == null)
                {
                    string rn = (m.ResourceName ?? "").ToLowerInvariant();
                    string ap = (m.AlbedoTexture?.ResourcePath ?? "").ToLowerInvariant();
                    if (rn.EndsWith("paint") || ap.EndsWith("/paint_albedo.png"))
                        fallback = MeanAlbedo(m);
                }
            }
        }
        return _shipPaint = fallback;
    }

    private bool IsInSocket(Node n)
    {
        for (Node p = n; p != null && p != Model; p = p.GetParent())
            if (p.Name.ToString().StartsWith(Mounts_.MountModules.SocketPrefix)) return true;
        return false;
    }

    private void MatchMountPaint(Node3D socket)
    {
        if (!MatchPaint || ShipPaint() is not Color ship) return;
        var meshes = new List<MeshInstance3D>();
        foreach (Node3D n in FindAll(socket, x => x is MeshInstance3D)) meshes.Add((MeshInstance3D)n);
        // one ratio per module, from its main paint (name ending in "Paint" or "HazeGrey"/"Housing");
        // applied to every painted material so darker trims (M_PaintDark, M_PaintEO) keep their relative tone
        Color? main = null;
        foreach (var mi in meshes)
        {
            if (mi.Mesh == null) continue;
            for (int s = 0; s < mi.Mesh.GetSurfaceCount() && main == null; s++)
            {
                if (mi.Mesh.SurfaceGetMaterial(s) is not StandardMaterial3D m) continue;
                string rn = m.ResourceName ?? "";
                if (rn.EndsWith("Paint") || rn.EndsWith("HazeGrey") || rn.EndsWith("Housing"))
                    main = MeanAlbedo(m);
            }
        }
        if (main is not Color mod) return;
        static float K(float a, float b) => Mathf.Clamp(a / Mathf.Max(b, 0.02f), 0.35f, 1.45f);
        var ratio = new Color(K(ship.R, mod.R), K(ship.G, mod.G), K(ship.B, mod.B));
        foreach (var mi in meshes)
        {
            if (mi.Mesh == null) continue;
            for (int s = 0; s < mi.Mesh.GetSurfaceCount(); s++)
            {
                if (mi.Mesh.SurfaceGetMaterial(s) is not StandardMaterial3D m) continue;
                string rn = m.ResourceName ?? "";
                if (!rn.Contains("Paint") && !rn.Contains("HazeGrey") && !rn.Contains("Housing")) continue;
                var tinted = new Color(m.AlbedoColor.R * ratio.R, m.AlbedoColor.G * ratio.G, m.AlbedoColor.B * ratio.B, m.AlbedoColor.A);
                // Preserve ship_hull.gdshader if SetupMaterials already upgraded this surface
                if (mi.GetSurfaceOverrideMaterial(s) is ShaderMaterial sm)
                {
                    var smCopy = (ShaderMaterial)sm.Duplicate();
                    smCopy.SetShaderParameter("albedo_color", tinted);
                    mi.SetSurfaceOverrideMaterial(s, smCopy);
                }
                else
                {
                    var copy = (StandardMaterial3D)m.Duplicate();
                    copy.AlbedoColor = tinted;
                    mi.SetSurfaceOverrideMaterial(s, copy);
                }
            }
        }
    }

    private static readonly HashSet<Material> Fixed = new();

    private static readonly string[] MatteSurfaceTags =
    {
        "deck", "nonskid", "non_skid", "rubber", "exhaust", "interior", "net",
        "glass", "window", "water", "wake", "scorch", "soot", "black", "rope",
        "canvas", "tarp", "wood", "asphalt", "concrete", "grate", "metal", "bronze", "brass", "chrome"
    };

    private static bool IsPaintedMarineSurface(StandardMaterial3D m, out bool isHull)
    {
        isHull = false;
        if (m.Transparency != BaseMaterial3D.TransparencyEnum.Disabled) return false;
        // Note: glTF ORM materials set Metallic=1.0 and Roughness=1.0 as texture multipliers,
        // so only check scalar thresholds when no ORM texture is bound.
        if (m.MetallicTexture == null && m.Metallic > 0.5f) return false;
        if (m.RoughnessTexture == null && m.Roughness < 0.25f) return false;
        string name = (m.ResourceName ?? "").ToLowerInvariant();
        string alb = (m.AlbedoTexture?.ResourcePath ?? m.AlbedoTexture?.ResourceName ?? "").ToLowerInvariant();
        bool isSubHull = name.Contains("anechoic") || name.Contains("sail")
            || alb.Contains("ssn") || alb.Contains("sub_hull");
        if (isSubHull)
        {
            isHull = true;
            return true;
        }
        foreach (string tag in MatteSurfaceTags)
            if (name.Contains(tag) || alb.Contains(tag))
                return false;
        isHull = name.Contains("hull") || name.Contains("boot") || name.Contains("antifoul")
            || alb.Contains("hull") || alb.Contains("antifoul");
        return true;
    }

    /// <summary>
    /// Applies crisp satin-gloss tactical clearcoat and canopy reflections to aircraft &amp; helicopter glTFs
    /// (without ship hull oil-canning or waterline wetness), plus anisotropic filtering and UV2 baked AO.
    /// </summary>
    public static void SetupAircraftMaterials(Node root)
    {
        if (root == null) return;
        foreach (Node3D n in FindAll(root, x => x is MeshInstance3D))
        {
            var mi = (MeshInstance3D)n;
            if (mi.Mesh == null) continue;
            for (int s = 0; s < mi.Mesh.GetSurfaceCount(); s++)
            {
                if (mi.Mesh.SurfaceGetMaterial(s) is not StandardMaterial3D m || !Fixed.Add(m)) continue;
                if (m.AOEnabled)
                {
                    m.AOOnUV2 = true;
                    m.AOLightAffect = 0.55f;
                }
                m.TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic;
                string name = (m.ResourceName ?? "").ToLowerInvariant();
                if (name.Contains("glass") || name.Contains("canopy") || name.Contains("window") || name.Contains("windshield"))
                {
                    m.ClearcoatEnabled = true;
                    m.Clearcoat = 1.0f;
                    m.ClearcoatRoughness = 0.04f;
                    m.MetallicSpecular = 0.85f;
                    continue;
                }
                if (m.Transparency != BaseMaterial3D.TransparencyEnum.Disabled) continue;
                if (m.MetallicTexture == null && m.Metallic > 0.5f) continue;
                if (name.Contains("tire") || name.Contains("tyre") || name.Contains("rubber")
                    || name.Contains("exhaust") || name.Contains("nozzle") || name.Contains("interior")
                    || name.Contains("cockpit") || name.Contains("blade"))
                    continue;
                m.ClearcoatEnabled = true;
                m.Clearcoat = 0.42f;
                m.ClearcoatRoughness = 0.20f;
                m.MetallicSpecular = 0.62f;
            }
        }
    }

    private static Shader _hullShader;
    private static readonly Dictionary<StandardMaterial3D, ShaderMaterial> HullUpgraded = new();

    private static ShaderMaterial BuildHullMaterial(StandardMaterial3D m, bool isHull)
    {
        if (HullUpgraded.TryGetValue(m, out var cached)) return cached;
        _hullShader ??= GD.Load<Shader>("res://ships/ship_hull.gdshader");
        var sm = new ShaderMaterial { Shader = _hullShader, ResourceName = m.ResourceName };
        sm.SetShaderParameter("albedo_color", m.AlbedoColor);
        if (m.AlbedoTexture != null)
        {
            sm.SetShaderParameter("albedo_tex", m.AlbedoTexture);
            sm.SetShaderParameter("has_albedo_tex", true);
        }
        if (m.NormalEnabled && m.NormalTexture != null)
        {
            sm.SetShaderParameter("normal_tex", m.NormalTexture);
            sm.SetShaderParameter("has_normal_tex", true);
            sm.SetShaderParameter("normal_scale", m.NormalScale);
        }
        if (m.RoughnessTexture != null)
        {
            sm.SetShaderParameter("orm_tex", m.RoughnessTexture);
            sm.SetShaderParameter("has_orm_tex", true);
        }
        sm.SetShaderParameter("base_roughness", m.Roughness);
        sm.SetShaderParameter("base_metallic", m.Metallic);
        if (m.AOEnabled && m.AOTexture != null)
        {
            sm.SetShaderParameter("ao_tex", m.AOTexture);
            sm.SetShaderParameter("has_ao_tex", true);
            sm.SetShaderParameter("ao_light_affect", 0.55f);
        }
        if (m.DetailEnabled && m.DetailAlbedo != null)
        {
            sm.SetShaderParameter("grime_tex", m.DetailAlbedo);
            sm.SetShaderParameter("has_grime_tex", true);
        }
        sm.SetShaderParameter("uv1_scale", new Vector2(m.Uv1Scale.X, m.Uv1Scale.Y));
        sm.SetShaderParameter("uv1_offset", new Vector2(m.Uv1Offset.X, m.Uv1Offset.Y));
        sm.SetShaderParameter("is_hull", isHull ? 1f : 0f);
        HullUpgraded[m] = sm;
        return sm;
    }

    private static void SetupMaterials(Node root)
    {
        foreach (Node3D n in FindAll(root, x => x is MeshInstance3D))
        {
            var mi = (MeshInstance3D)n;
            for (int s = 0; s < mi.Mesh.GetSurfaceCount(); s++)
            {
                if (mi.Mesh.SurfaceGetMaterial(s) is not StandardMaterial3D m) continue;
                bool firstTime = Fixed.Add(m);
                if (firstTime)
                {
                    if (m.AOEnabled)
                    {
                        m.AOOnUV2 = true;               // the AO atlas is baked on UV2
                        m.AOLightAffect = 0.55f;
                        ApplyGrime(m);
                    }
                    if (m.ResourceName.Contains("Net") || m.AlbedoTexture?.ResourceName?.Contains("net") == true)
                    {
                        m.Transparency = BaseMaterial3D.TransparencyEnum.AlphaScissor;
                        m.AlphaScissorThreshold = 0.4f;
                        m.CullMode = BaseMaterial3D.CullModeEnum.Disabled;
                    }
                    m.TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic;
                }
                if (IsPaintedMarineSurface(m, out bool isHull))
                {
                    // Upgrade painted hull & superstructure surfaces to ship_hull.gdshader
                    // (vertical rib oil-canning, wet waterline gloss band, marine clearcoat, UV2 grime).
                    mi.SetSurfaceOverrideMaterial(s, BuildHullMaterial(m, isHull));
                }
            }
        }
    }

    // Weathering atlas (tools/blender/grime.py): "<ship>_grime.png" next to the AO atlas, same UV2 layout, colour +
    // coverage in alpha. Laid over the tiled paint as a UV2 detail layer (mix by alpha), so rust runs, soot and dirt sit
    // where they belong on this ship. Opt-in per ship (only when the file exists); GRIME=0 turns it off for A/B checks.
    private static readonly Dictionary<string, Texture2D> GrimeCache = new();

    private static void ApplyGrime(StandardMaterial3D m)
    {
        if (System.Environment.GetEnvironmentVariable("GRIME") == "0") return;
        string ao = m.AOTexture?.ResourcePath ?? "";
        if (!ao.EndsWith("_ao.png") || m.ResourceName.Contains("Glass")) return;
        string path = ao[..^7] + "_grime.png";
        if (!GrimeCache.TryGetValue(path, out var tex))
        {
            tex = ResourceLoader.Exists(path) ? GD.Load<Texture2D>(path) : null;
            GrimeCache[path] = tex;
            if (tex != null) GD.Print($"grime: {path}");
        }
        if (tex == null) return;
        m.DetailEnabled = true;
        m.DetailUVLayer = BaseMaterial3D.DetailUV.UV2;
        m.DetailBlendMode = BaseMaterial3D.BlendModeEnum.Mix;
        m.DetailAlbedo = tex;
    }

    // Parts that are fine detail: hidden early and never cast shadows.
    private static readonly string[] Fine = { "Fine_", "Rails", "Deck_Fittings", "RHIB", "Mast_Lattice", "EO_Ball", "NavRadar", "SSMM_Door", "SSMM_Box", "Mk110_Base" };
    private static readonly string[] NoShadow = { "Fine_", "Rails", "Deck_Fittings", "RHIB", "EO_Ball", "NavRadar", "SSMM" };

    private void SetupLods(Node root)
    {
        // Guard against over-decimated *_Far LOD meshes (e.g. Renhai_Far whose hull primitive collapsed to 3 vertices)
        bool skipFarLod = false;
        foreach (Node3D n in FindAll(root, x => x is MeshInstance3D))
        {
            if (n is MeshInstance3D fm && fm.Name.ToString().Equals("Renhai_Far", System.StringComparison.OrdinalIgnoreCase))
            {
                fm.Visible = false;
                skipFarLod = true;
            }
        }

        foreach (Node3D n in FindAll(root, x => x is MeshInstance3D))
        {
            var mi = (MeshInstance3D)n;
            string nm = mi.Name;
            if (nm.EndsWith("_Far"))
            {
                if (skipFarLod) { mi.Visible = false; continue; }
                mi.VisibilityRangeBegin = FarDistance;
                mi.VisibilityRangeBeginMargin = 60f;
                mi.VisibilityRangeFadeMode = GeometryInstance3D.VisibilityRangeFadeModeEnum.Self;
                continue;
            }
            if (nm.StartsWith("Interior_"))
            {
                float dist = 250f;
                for (Node p = mi.GetParent(); p != null && p != root; p = p.GetParent())
                    foreach (var it in _interiors) if (it.node == p) dist = it.dist;
                mi.VisibilityRangeEnd = dist;
                mi.VisibilityRangeEndMargin = 20f;
                mi.VisibilityRangeFadeMode = GeometryInstance3D.VisibilityRangeFadeModeEnum.Self;
                mi.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
                continue;
            }
            bool fine = System.Array.Exists(Fine, f => nm.StartsWith(f));
            mi.VisibilityRangeEnd = fine ? 450f : (skipFarLod ? 0f : FarDistance);
            mi.VisibilityRangeEndMargin = fine ? 40f : (skipFarLod ? 0f : 60f);
            mi.VisibilityRangeFadeMode = GeometryInstance3D.VisibilityRangeFadeModeEnum.Self;
            if (System.Array.Exists(NoShadow, f => nm.StartsWith(f)))
                mi.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        }
    }

    // ---------------------------------------------------------------- exhaust smoke
    private static Texture2D _puff;

    private static Texture2D Puff()
    {
        if (_puff != null) return _puff;
        const int N = 64;
        var img = Image.CreateEmpty(N, N, true, Image.Format.Rgba8);
        var noise = new FastNoiseLite { Frequency = 0.09f, FractalOctaves = 4, Seed = 3 };
        for (int y = 0; y < N; y++)
        for (int x = 0; x < N; x++)
        {
            float dx = (x + 0.5f) / N * 2f - 1f, dy = (y + 0.5f) / N * 2f - 1f;
            float r = Mathf.Sqrt(dx * dx + dy * dy);
            float a = Mathf.Clamp(1f - r, 0f, 1f);
            a = Mathf.Clamp(Mathf.Pow(a, 1.6f) * (0.2f + 1.3f * (noise.GetNoise2D(x * 1.7f, y * 1.7f) * 0.5f + 0.5f)) - 0.08f, 0f, 1f);   // wispy, not a disc
            img.SetPixel(x, y, new Color(1f, 1f, 1f, a));
        }
        img.GenerateMipmaps();
        return _puff = ImageTexture.CreateFromImage(img);
    }

    private void AddSmoke(Node3D at)
    {
        string nm = at.Name;
        bool gt = nm.Contains("_GT_");
        bool gen = nm.Contains("_Gen_");
        float side = nm.EndsWith("_P") ? -1f : 1f;
        var dir = gt ? new Vector3(side * 0.15f, 1f, 0.1f) : new Vector3(side * 0.98f, -0.1f, 0.1f);
        var pm = new ParticleProcessMaterial
        {
            Direction = dir.Normalized(),
            Spread = gt ? 12f : 18f,
            InitialVelocityMin = gt ? 5f : 1.5f,
            InitialVelocityMax = gt ? 7f : 2.5f,
            TurbulenceEnabled = true, TurbulenceNoiseStrength = 2.5f, TurbulenceNoiseScale = 6f, TurbulenceInfluenceMin = 0.05f, TurbulenceInfluenceMax = 0.15f,
            Gravity = new Vector3(0f, 1.2f, 0f),          // hot exhaust rises
            DampingMin = 1.5f, DampingMax = 2.5f,
            ScaleMin = 0.6f, ScaleMax = 1.0f,
            ScaleCurve = new CurveTexture { Curve = Grow() },
            Color = gt ? new Color(0.45f, 0.45f, 0.45f, 0.38f) : new Color(0.36f, 0.36f, 0.36f, gen ? 0.12f : 0.25f),
            ColorRamp = new GradientTexture1D { Gradient = Fade() },
            AngleMin = 0f, AngleMax = 360f,
            AngularVelocityMin = -20f, AngularVelocityMax = 20f,
        };
        var mat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.PerVertex,
            Roughness = 1f,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles,
            VertexColorUseAsAlbedo = true,
            AlbedoTexture = Puff(),
            DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled,
        };
        var p = new GpuParticles3D
        {
            Name = "Smoke_" + nm,
            Amount = gt ? 90 : 24,
            Lifetime = gt ? 4.5 : 3.0,
            ProcessMaterial = pm,
            DrawPass1 = new QuadMesh { Size = Vector2.One * (gt ? 2.6f : 1.6f), Material = mat },
            LocalCoords = false,                 // smoke stays behind as the ship moves
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            VisibilityAabb = new Aabb(new Vector3(-60, -10, -60), new Vector3(120, 60, 120)),
            Preprocess = 4.0,
        };
        at.AddChild(p);
        _smoke.Add(p);
    }

    private static Curve Grow()
    {
        var c = new Curve { MaxValue = 4f };
        c.AddPoint(new Vector2(0f, 0.35f));
        c.AddPoint(new Vector2(0.4f, 1.6f));
        c.AddPoint(new Vector2(1f, 4.0f));
        return c;
    }

    private static Gradient Fade()
    {
        var g = new Gradient();
        g.SetColor(0, new Color(1, 1, 1, 0f));
        g.SetColor(1, new Color(1, 1, 1, 0f));
        g.AddPoint(0.08f, new Color(1, 1, 1, 1f));
        g.AddPoint(0.5f, new Color(1, 1, 1, 0.55f));
        return g;
    }
}
