using System;
using System.Collections.Generic;
using Godot;
using NavalWargame.Weapons;
using NavalWargame.Weapons.Damage;

namespace NavalWargame.Ships.PartDamage;

/// <summary>What a ship part is, for damage (sorted from its name by <see cref="PartDamageSettings"/>).</summary>
public enum Kind { Skip, Structure, Rail, Whip, Boat, Radome, Mast, Fitting }

/// <summary>
/// Parts coming off a ship near a blast (graphics only, docs/specs/part_damage_design_spec.md): whips snap, rail
/// sections tear out, boats and rafts are blown off and float, radomes shatter, small fittings fly, radar antennas stop
/// and tilt or are torn off their pedestal, mounts jam or (big blasts) leave their ring, and masts topple at a jagged
/// tear onto the ship or over the side. Works on any ship model: parts are sorted by name, merged meshes are opened up
/// into islands and cut where needed, and each instance gets its own copy of a mesh it changes.
/// Every blast reported through <see cref="Blasts.Report"/> drives it; <see cref="Apply"/> is the direct entry for test runs.
/// </summary>
public partial class ShipPartDamage : Node
{
    // ------------------------------------------------------------------ entry points

    private static bool _hooked;

    /// <summary>Listens to every blast (called once from Ship._Ready).</summary>
    public static void Hook()
    {
        if (_hooked) return;
        _hooked = true;
        Blasts.Occurred += OnBlast;
    }

    private static void OnBlast(Blasts.Blast b)
    {
        var s = PartDamageSettings.Shared;
        if (!s.Enabled || b.Size <= 0f) return;
        foreach (var ship in Ship.All.ToArray())
        {
            if (!IsInstanceValid(ship) || ship.Sunk || ship.Visual == null || !ship.IsInsideTree()) continue;
            Apply(ship, b.World ?? ship.GetParent(), b.At, b.Size);
        }
    }

    /// <summary>Damages the parts of one ship near a blast at 'world' (explosion units). Returns null when nothing is in reach.</summary>
    public static ShipPartDamage Apply(Ship ship, Node world, Vector3 at, float size)
    {
        var s = PartDamageSettings.Shared;
        if (!s.Enabled || ship?.Visual == null) return null;
        float reach = MaxReach(s) * Mathf.Pow(size, 1f / 3f) * s.ShieldFactor;
        Vector3 local = ship.Visual.ToLocal(at);
        if (Mathf.Abs(local.Z) > ship.Length * 0.5f + reach || Mathf.Abs(local.X) > ship.Beam * 0.5f + reach + 10f || local.Y > 80f + reach) return null;
        var pd = ship.GetNodeOrNull<ShipPartDamage>("PartDamage");
        if (pd == null)
        {
            pd = new ShipPartDamage { Name = "PartDamage", _ship = ship };
            ship.AddChild(pd);
        }
        pd._world = world ?? ship.GetParent();
        var sw = System.Diagnostics.Stopwatch.StartNew();
        pd.Blast(local, at, size);
        pd.LastMs = sw.Elapsed.TotalMilliseconds;
        Weapons.Fx.FrameProbe.Note("part blast", pd.LastMs);
        GD.Print($"PartDamage: {ship.Name} blast {size:0.00} EU at {local} -> {pd.LastLog} ({pd.LastMs:0.0} ms)");
        return pd;
    }

    /// <summary>Gets a ship ready for damage ahead of a likely hit (a missile locking on, a torpedo): catalogues it and
    /// opens its breakable meshes a few ms per frame (array copy on the main thread, the rest on a worker), and warms the
    /// structure ray tests, so the hit frame only decides what breaks. Safe to call often; does the work once.</summary>
    public static void Prewarm(Ship ship)
    {
        var s = PartDamageSettings.Shared;
        if (!s.Enabled || ship == null || !IsInstanceValid(ship) || ship.Visual == null || !ship.IsInsideTree()) return;
        var pd = ship.GetNodeOrNull<ShipPartDamage>("PartDamage");
        if (pd == null)
        {
            pd = new ShipPartDamage { Name = "PartDamage", _ship = ship };
            ship.AddChild(pd);
        }
        if (pd._prewarmed) return;
        pd._prewarmed = true;
        pd._jobs.Add(pd.PrewarmJob());
    }

    private bool _prewarmed;
    public bool Prewarmed => _prewarmed && _jobs.Count == 0;

    private IEnumerator<bool> PrewarmJob()
    {
        var total = System.Diagnostics.Stopwatch.StartNew();
        double mainMs = 0;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        Catalogue();
        mainMs += sw.Elapsed.TotalMilliseconds;
        yield return false;
        // masts first (a heavy hit topples them), then the rest of the breakable parts
        var order = new List<MeshPart>();
        foreach (var m in _meshes) if (m.Kind == Kind.Mast) order.Add(m);
        foreach (var m in _meshes) if (m.Kind != Kind.Mast && m.Kind != Kind.Structure) order.Add(m);
        int opened = 0;
        foreach (var m in order)
        {
            if (m.Split != null || !IsInstanceValid(m.Mi) || m.Mi.Mesh == null) continue;
            sw.Restart();
            var raw = MeshSplit.Raw.Read(m.Mi);
            var mi = m.Mi; var kind = m.Kind; var toShip = m.ToShip;
            mainMs += sw.Elapsed.TotalMilliseconds;
            var task = System.Threading.Tasks.Task.Run(() => new MeshSplit(mi, kind, toShip, raw));
            while (!task.IsCompleted) yield return true;
            if (task.IsFaulted) { GD.PrintErr($"PartDamage: prewarm open failed: {task.Exception}"); continue; }
            if (m.Split == null) { m.Split = task.Result; opened++; }   // a blast may have opened it meanwhile
            yield return false;
        }
        sw.Restart();
        if (_mastUnits == null) BuildMasts();
        mainMs += sw.Elapsed.TotalMilliseconds;
        yield return false;
        sw.Restart();
        EnsureHeatMats();
        mainMs += sw.Elapsed.TotalMilliseconds;
        yield return false;
        // the structure's triangle trees, used by shielding, landing and the fall sweep
        foreach (var mi in Weapons.Damage.HullProbe.Meshes(_ship))
        {
            if (!IsInstanceValid(mi) || mi.Mesh == null) continue;
            sw.Restart();
            _ = new Weapons.Damage.HullProbe.Prepared(mi);
            mainMs += sw.Elapsed.TotalMilliseconds;
            yield return false;
        }
        GD.Print($"PartDamage: {_ship.Name} prewarmed: {opened} meshes opened in {total.Elapsed.TotalMilliseconds:0} ms ({mainMs:0.0} ms on the main thread, spread over frames)");
    }

    private static float MaxReach(PartDamageSettings s) =>
        Mathf.Max(Mathf.Max(Mathf.Max(s.WhipReach, s.RailReach), Mathf.Max(s.BoatReach, s.RadomeReach)),
            Mathf.Max(Mathf.Max(s.FittingReach, s.AntennaTiltReach), Mathf.Max(s.MountJamReach, s.MastToppleReach)));

    // ------------------------------------------------------------------ catalogue

    private readonly List<MeshPart> _plates = new();

    private sealed class MeshPart
    {
        public MeshInstance3D Mi;
        public Kind Kind;
        public Aabb Box;              // ship space
        public Transform3D ToShip;
        public MeshSplit Split;       // opened on first need
        public bool Busy;             // a mast break is cutting it on a worker thread
    }

    private sealed class NodePart
    {
        public bool Bent;
        public Node3D Node;
        public string Key;            // spinner key (radar) or mount name
        public bool Antenna;          // else a mount (or a fitted socket module)
        public bool Socket;
        public Aabb Box;
        public bool Done, Tilted;
    }

    private Ship _ship;
    private Node _world;
    private Node3D _vis;
    private readonly List<MeshPart> _meshes = new();
    private readonly List<NodePart> _nodes = new();
    private bool _catalogued;
    private readonly RandomNumberGenerator _rng = new();
    private readonly List<(Node3D node, Transform3D from, Transform3D to, float t, float dur)> _anims = new();
    public double LastMs, OpenMs, ShieldMs;
    public string LastLog = "";
    /// <summary>Counts for test runs.</summary>
    public int LooseKinds;
    public int Pieces, Toppled, Tilted, TornOff, Jammed;
    public int BentParts, BarrelsBent, Dented;
    /// <summary>Largest rail lean of the last blast (m), for the logs.</summary>
    public float RailLeanMax;
    /// <summary>Where the rail leaned most, and the last bent barrel's kink and direction (ship visual space), for review shots.</summary>
    public Vector3 RailLeanAt, BarrelAt, BarrelDir;
    public MeshInstance3D BarrelMesh;

    public override void _Ready() => _rng.Randomize();

    private static string[] List(string csv) => csv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    public static Kind KindOf(string name, PartDamageSettings s)
    {
        static bool Any(string n, string csv)
        {
            foreach (var k in List(csv)) if (n.Contains(k, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }
        if (Any(name, s.SkipNames)) return Kind.Skip;
        if (Any(name, s.RailNames)) return Kind.Rail;
        if (Any(name, s.WhipNames)) return Kind.Whip;
        if (Any(name, s.BoatNames)) return Kind.Boat;
        if (Any(name, s.RadomeNames)) return Kind.Radome;
        if (Any(name, s.MastNames)) return Kind.Mast;
        if (Any(name, s.FittingNames)) return Kind.Fitting;
        return Kind.Structure;
    }

    private static bool NameIn(string n, string csv)
    {
        foreach (var k in List(csv)) if (n.Contains(k, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    private static bool Moving(string nm) =>
        nm.EndsWith("_Train") || nm.EndsWith("_Elev") || nm.EndsWith("_Rot") || nm.Contains("_Cover_") || nm.Contains("_Slide_")
        || nm.EndsWith("_Roll") || nm.StartsWith("Socket_") || nm.Contains("_Door_") || nm.Contains("_Round_");

    private Transform3D ShipXf(Node3D n) => _vis.GlobalTransform.AffineInverse() * n.GlobalTransform;

    private void Catalogue()
    {
        if (_catalogued) return;
        _catalogued = true;
        _vis = _ship.Visual;
        var s = PartDamageSettings.Shared;
        Walk(_vis, false, s);
        int k = 0; foreach (var m in _meshes) if (m.Kind != Kind.Structure) k++;
        LooseKinds = k;
        GD.Print($"PartDamage: {_ship.Name} catalogue {_meshes.Count} meshes ({k} loose kinds), {_nodes.Count} antennas/mounts");
    }

    private void Walk(Node n, bool underMoving, PartDamageSettings s)
    {
        foreach (Node c in n.GetChildren())
        {
            if (c is PartDebris || c.Name.ToString().StartsWith("KeelSkel") || c is ShipPartDamage) continue;
            string nm = c.Name;
            if (c is Node3D n3 && !underMoving)
            {
                if (nm.EndsWith("_Rot"))
                {
                    _nodes.Add(new NodePart { Node = n3, Key = nm[..^4], Antenna = true, Box = SubtreeBox(n3) });
                    continue;
                }
                if (nm.EndsWith("_Train"))
                {
                    _nodes.Add(new NodePart { Node = n3, Key = nm[..^6], Box = SubtreeBox(n3) });
                    continue;
                }
                if (nm.StartsWith("Socket_") && c.GetChildCount() > 0)
                {
                    _nodes.Add(new NodePart { Node = n3, Key = nm, Socket = true, Box = SubtreeBox(n3) });
                    continue;
                }
            }
            bool mov = underMoving || Moving(nm);
            if (!mov && c.GetType() == typeof(MeshInstance3D) && c is MeshInstance3D mi && mi.Mesh != null && mi.Skin == null && mi.Visible)
            {
                var kind = KindOf(nm, s);
                if (kind != Kind.Skip)
                {
                    var xf = ShipXf(mi);
                    _meshes.Add(new MeshPart { Mi = mi, Kind = kind, ToShip = xf, Box = xf * mi.GetAabb() });
                }
                else if (NameIn(nm, s.DentPlateNames) && !NameIn(nm, s.DentPlateSkip))
                {
                    // hull shell: never cut or thrown (holes do that), only dished in by heavy blasts
                    var xf = ShipXf(mi);
                    _plates.Add(new MeshPart { Mi = mi, Kind = Kind.Structure, ToShip = xf, Box = xf * mi.GetAabb() });
                }
            }
            Walk(c, mov, s);
        }
    }

    private Aabb SubtreeBox(Node3D root)
    {
        var box = new Aabb(); bool first = true;
        void Go(Node n)
        {
            if (n is VisualInstance3D vi && n is not GpuParticles3D)
            {
                var b = ShipXf((Node3D)n) * vi.GetAabb();
                box = first ? b : box.Merge(b); first = false;
            }
            foreach (Node c in n.GetChildren()) Go(c);
        }
        Go(root);
        if (first) box = new Aabb(ShipXf(root).Origin - Vector3.One * 0.5f, Vector3.One);
        return box;
    }

    private MeshSplit Open(MeshPart m)
    {
        if (m.Split == null && IsInstanceValid(m.Mi))
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            m.Split = new MeshSplit(m.Mi, m.Kind, m.ToShip);
            OpenMs += sw.Elapsed.TotalMilliseconds;
            if (sw.Elapsed.TotalMilliseconds > 8) GD.Print($"PartDamage: opened {m.Mi.Name} ({m.Split.TriCount} tris, {m.Split.IslandCount} islands) {sw.Elapsed.TotalMilliseconds:0.0} ms");
        }
        return m.Split;
    }

    private static float Dist(Aabb b, Vector3 p)
    {
        Vector3 q = new(Mathf.Clamp(p.X, b.Position.X, b.End.X), Mathf.Clamp(p.Y, b.Position.Y, b.End.Y), Mathf.Clamp(p.Z, b.Position.Z, b.End.Z));
        return q.DistanceTo(p);
    }

    // ------------------------------------------------------------------ one blast

    private Vector3 _blast, _blastWorld;
    private float _size, _cube;
    private int _budget;
    private readonly List<Pending> _pending = new();

    private sealed class Pending
    {
        public Soup Soup;
        public MeshInstance3D From;
        public Kind Kind;
        public float Dist, Reach;
        public List<Node3D> Nodes;    // whole nodes thrown with it (antenna, mount)
        public Vector3 Centre;
    }

    private void Blast(Vector3 at, Vector3 atWorld, float size)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        string prof = "";
        void Mark(string step) { prof += $" {step} {sw.Elapsed.TotalMilliseconds:0.0}"; sw.Restart(); }
        Catalogue();
        Mark("cat");
        var s = PartDamageSettings.Shared;
        _blast = at; _blastWorld = atWorld; _size = size; _cube = Mathf.Pow(size, 1f / 3f);
        _pending.Clear();
        int p0 = Pieces, t0 = Toppled, a0 = Tilted, o0 = TornOff, j0 = Jammed, b0 = BentParts, g0 = BarrelsBent;
        RailLeanMax = 0f;

        // 1. masts first, so what stands on a toppling mast goes with it
        if (size >= s.MastToppleMinSize) Masts(s);
        Mark("masts");
        // 2. antennas and mounts
        foreach (var np in _nodes) NodeHit(np, s);
        Mark("nodes");
        // 3. loose parts of merged meshes
        foreach (var m in _meshes)
        {
            float reach = ReachOf(m.Kind, s) * _cube;
            if (reach <= 0f || !IsInstanceValid(m.Mi)) continue;
            if (Dist(m.Box, _blast) > reach * s.ShieldFactor) continue;
            if (m.Busy) continue;
            Loose(m, reach, s);
        }
        Mark("loose");
        // 3b. what stayed on but was close: rails lean away, whips kink (straight segments, not rubber)
        foreach (var m in _meshes)
        {
            if (m.Busy || !IsInstanceValid(m.Mi) || m.Kind is not (Kind.Rail or Kind.Whip)) continue;
            float br = (m.Kind == Kind.Rail ? s.RailBendReach : s.WhipBendReach) * _cube;
            if (br <= 0f || Dist(m.Box, _blast) > br) continue;
            Bend(m, br, s);
        }
        Mark("bend");
        // 3c. plating facing the blast dishes in (split and pushed on a worker, shown a few frames later)
        if (size >= s.DentMinSize && s.DentReach > 0f)
        {
            float dr = s.DentReach * _cube;
            var dents = new List<MeshPart>();
            foreach (var m in _meshes)
                if (m.Kind == Kind.Structure && !m.Busy && IsInstanceValid(m.Mi) && Dist(m.Box, _blast) < dr) { m.Busy = true; dents.Add(m); }
            foreach (var m in _plates)
                if (!m.Busy && IsInstanceValid(m.Mi) && Dist(m.Box, _blast) < dr) { m.Busy = true; dents.Add(m); }
            if (dents.Count > 0) _jobs.Add(DentJob(dents, _blast, dr, s.DentDepth * _cube, s.DentFrame));
        }
        Mark("dent");
        // 3d. scorch (heat marks; fires on the ship are picked up as they start)
        HeatBlast(_blast, size);
        Mark("heat");
        // 4. throw: cap the count by merging the farthest pieces of each kind
        Throw(s);
        Mark("throw");
        foreach (var m in _meshes) if (!m.Busy) m.Split?.Commit();
        Mark("commit");
        LastLog = $"{Pieces - p0} pieces, {Toppled - t0} masts toppled, {Tilted - a0} antennas tilted, {TornOff - o0} torn off, {Jammed - j0} mounts jammed, {BentParts - b0} rails/whips bent (lean max {RailLeanMax:0.00} m), {BarrelsBent - g0} barrels bent [ms:{prof} open(total) {OpenMs:0.0} shield(total) {ShieldMs:0.0} ]";
    }

    private static float ReachOf(Kind k, PartDamageSettings s) => k switch
    {
        Kind.Rail => s.RailReach,
        Kind.Whip => s.WhipReach,
        Kind.Boat => s.BoatReach,
        Kind.Radome => s.RadomeReach,
        Kind.Fitting or Kind.Mast => s.FittingReach,
        _ => 0f,
    };

    /// <summary>Shielding: structure between the blast and the part stretches the part's distance.</summary>
    private float Shielded(Vector3 partShip, float d, PartDamageSettings s, MeshInstance3D own)
    {
        if (d < 1.5f) return d;
        var shw = System.Diagnostics.Stopwatch.StartNew();
        Vector3 to = _vis.ToGlobal(partShip);
        var h = ShipRay.Cast(_ship, _blastWorld, _blastWorld + (to - _blastWorld) * Mathf.Max(0f, 1f - 0.6f / d), own);
        ShieldMs += shw.Elapsed.TotalMilliseconds;
        return h.Ok ? d * s.ShieldFactor : d;
    }

    private void Loose(MeshPart m, float reach, PartDamageSettings s)
    {
        var sp = Open(m);
        if (sp == null) return;
        float big = 6f;
        // islands in reach (whole), or the triangles of big islands in reach (rail runs, long whips, rigging)
        var byIsland = new Dictionary<int, List<int>>();
        var cut = new List<int>();
        var islDist = new Dictionary<int, float>();
        for (int i = 0; i < sp.IslandCount; i++)
        {
            var bx = sp.IslandBox[i];
            float d = Dist(bx, _blast);
            if (d > reach * s.ShieldFactor) continue;
            islDist[i] = d;
        }
        if (islDist.Count == 0) return;
        // boats and radomes leave whole: islands touching a chosen one go too
        if (m.Kind is Kind.Boat or Kind.Radome)
        {
            var chosen = new HashSet<int>(islDist.Keys);
            bool grew = true;
            while (grew)
            {
                grew = false;
                for (int i = 0; i < sp.IslandCount; i++)
                {
                    if (chosen.Contains(i)) continue;
                    var bi = sp.IslandBox[i].Grow(0.25f);
                    foreach (int j in chosen)
                        if (bi.Intersects(sp.IslandBox[j]) && sp.IslandBox[i].GetLongestAxisSize() < 14f)
                        { chosen.Add(i); islDist[i] = Dist(sp.IslandBox[i], _blast); grew = true; break; }
                }
            }
        }
        for (int t = 0; t < sp.TriCount; t++)
        {
            if (!sp.Alive[t] || !islDist.ContainsKey(sp.Island[t])) continue;
            int isl = sp.Island[t];
            bool whole = m.Kind is Kind.Boat or Kind.Radome || sp.IslandBox[isl].GetLongestAxisSize() < big;
            if (whole) { if (!byIsland.TryGetValue(isl, out var l)) byIsland[isl] = l = new List<int>(); l.Add(t); }
            else if (sp.Cen[t].DistanceTo(_blast) < reach) cut.Add(t);
        }
        // decide each island by its own (shielded) distance
        float cell = m.Kind switch { Kind.Rail => s.RailSection, Kind.Radome => s.RadomeShard, Kind.Boat => 30f, Kind.Whip => 1.5f, _ => s.FittingChunk };
        var groups = new Dictionary<(int, int, int), List<int>>();
        var gDist = new Dictionary<(int, int, int), float>();
        foreach (var (isl, tris) in byIsland)
        {
            var c = sp.IslandBox[isl].GetCenter();
            float d = Shielded(c, islDist[isl], s, m.Mi);
            if (d > reach) continue;
            (int, int, int) key = m.Kind == Kind.Boat ? (isl, 0, 0) : Cell(c, cell);
            if (m.Kind == Kind.Radome)
            {
                // a radome shatters: its own triangles split into shards
                foreach (int t in tris) Add(groups, gDist, (isl, Cell(sp.Cen[t], cell).GetHashCode(), -1), t, d);
                continue;
            }
            foreach (int t in tris) Add(groups, gDist, key, t, d);
        }
        if (cut.Count > 0)
        {
            // long runs: only what is in reach, in sections
            float d0 = Shielded(_blast + (sp.Cen[cut[0]] - _blast), sp.Cen[cut[0]].DistanceTo(_blast), s, m.Mi);
            bool shielded = d0 > sp.Cen[cut[0]].DistanceTo(_blast) + 0.01f;
            foreach (int t in cut)
            {
                float d = sp.Cen[t].DistanceTo(_blast) * (shielded ? s.ShieldFactor : 1f);
                if (d > reach) continue;
                Add(groups, gDist, Cell(sp.Cen[t], cell), t, d);
            }
        }
        foreach (var (key, tris) in groups)
        {
            var soup = new Soup();
            sp.Take(tris, soup);
            if (soup.TriCount == 0) continue;
            _pending.Add(new Pending { Soup = soup, From = m.Mi, Kind = m.Kind, Dist = gDist[key], Reach = reach, Centre = soup.Bounds().GetCenter() });
        }
    }

    private static (int, int, int) Cell(Vector3 p, float c) => ((int)Mathf.Floor(p.X / c), (int)Mathf.Floor(p.Y / c), (int)Mathf.Floor(p.Z / c));

    private static void Add<TK>(Dictionary<TK, List<int>> g, Dictionary<TK, float> gd, TK key, int t, float d)
    {
        if (!g.TryGetValue(key, out var l)) { g[key] = l = new List<int>(); gd[key] = d; }
        l.Add(t);
        gd[key] = Mathf.Min(gd[key], d);
    }

    // ------------------------------------------------------------------ antennas and mounts

    private void NodeHit(NodePart np, PartDamageSettings s)
    {
        if (np.Done || !IsInstanceValid(np.Node)) return;
        float d0 = Dist(np.Box, _blast);
        float tilt = (np.Antenna ? s.AntennaTiltReach : s.MountJamReach) * _cube;
        if (d0 > tilt * s.ShieldFactor) return;
        float d = Shielded(np.Box.GetCenter(), d0, s, null);
        if (d > tilt) return;
        var rig = _ship.Rig;
        float tear = (np.Antenna ? s.AntennaReach : s.MountTearReach) * _cube;
        bool tearOff = d <= tear && (np.Antenna || _size >= s.MountTearMinSize);
        if (np.Antenna)
        {
            rig?.SetSystemUp(np.Key, false);
            // a dead rotator stops within a second: freeze it where it is
            if (tearOff)
            {
                np.Done = true;
                _pending.Add(new Pending { Nodes = new List<Node3D> { np.Node }, Kind = Kind.Fitting, Dist = d, Reach = tear, Centre = np.Box.GetCenter() });
                TornOff++;
            }
            else if (!np.Tilted)
            {
                np.Tilted = true; Tilted++;
                TiltAntenna(np);
            }
            return;
        }
        // mounts: jam at an odd angle, or leave the ring
        foreach (var name in MountNames(np))
            rig?.Jam(name, _rng.RandfRange(-35f, 35f), _rng.RandfRange(-12f, 18f), tearOff);
        if (!tearOff && !np.Bent) { np.Bent = true; BendBarrels(np.Node, s); }
        if (!np.Done && !tearOff) Jammed++;
        if (tearOff)
        {
            np.Done = true; TornOff++;
            _pending.Add(new Pending { Nodes = new List<Node3D> { np.Node }, Kind = Kind.Boat, Dist = d, Reach = tear, Centre = np.Box.GetCenter() });
        }
    }

    private IEnumerator<bool> DentJob(List<MeshPart> parts, Vector3 blast, float radius, float depth, float frame, float pillowShare = -1f)
    {
        float pillow = pillowShare >= 0f ? pillowShare : PartDamageSettings.Shared.DentPillow;
        int d0 = Dented; ulong t0 = Time.GetTicksMsec(); double mainMs = 0; float coarse = 0f, deep = 0f; double worst = 0;
        foreach (var m in parts)
        {
            if (!IsInstanceValid(m.Mi) || m.Mi.Skin != null) { m.Busy = false; continue; }   // skinned (keel break): leave it
            ulong r0 = Time.GetTicksUsec();
            MeshSplit.Raw raw = m.Split == null ? MeshSplit.Raw.Read(m.Mi) : null;
            mainMs += (Time.GetTicksUsec() - r0) / 1000.0; worst = Math.Max(worst, (Time.GetTicksUsec() - r0) / 1000.0); if ((Time.GetTicksUsec() - r0) > 12000) GD.Print($"PartDamage: dent read {m.Mi.Name} {(Time.GetTicksUsec() - r0) / 1000.0:0.0} ms");
            var mi = m.Mi; var toShip = m.ToShip; var have = m.Split;
            if (raw != null) yield return false;
            var task = System.Threading.Tasks.Task.Run(() =>
            {
                var sp = have ?? new MeshSplit(mi, Kind.Structure, toShip, raw);
                int n = sp.Dent(blast, radius, depth, frame, 0.35f, pillow);
                return (sp, n, n > 0 ? sp.PrepareCommit() : null);
            });
            while (!task.IsCompleted) yield return true;
            m.Busy = false;
            if (task.IsFaulted) { GD.PrintErr($"PartDamage: dent failed: {task.Exception}"); continue; }
            var (split, changed, built) = task.Result;
            m.Split ??= split;
            coarse = Mathf.Max(coarse, split.DentCoarsest); deep = Mathf.Max(deep, split.DentDeepest);
            if (built == null || !IsInstanceValid(m.Mi)) continue;
            ulong k0 = Time.GetTicksUsec();
            var mesh = built.Make();
            mainMs += (Time.GetTicksUsec() - k0) / 1000.0; worst = Math.Max(worst, (Time.GetTicksUsec() - k0) / 1000.0);
            if ((Time.GetTicksUsec() - k0) > 12000) GD.Print($"PartDamage: dent make {m.Mi.Name} {(Time.GetTicksUsec() - k0) / 1000.0:0.0} ms");
            yield return false;
            if (!IsInstanceValid(m.Mi)) continue;
            k0 = Time.GetTicksUsec();
            m.Split.ApplyMesh(mesh);
            mainMs += (Time.GetTicksUsec() - k0) / 1000.0; worst = Math.Max(worst, (Time.GetTicksUsec() - k0) / 1000.0);
            if ((Time.GetTicksUsec() - k0) > 12000) GD.Print($"PartDamage: dent apply {m.Mi.Name} {(Time.GetTicksUsec() - k0) / 1000.0:0.0} ms");
            Dented += changed;
            yield return false;
        }
        GD.Print($"PartDamage: dented {Dented - d0} faces on {parts.Count} meshes in {Time.GetTicksMsec() - t0} ms (main thread {mainMs:0.0} ms, worst step {worst:0.0} ms), deepest {deep:0.00} m, coarsest edge {coarse:0.00} m");
    }

    // ------------------------------------------------------------------ bending

    private void Bend(MeshPart m, float reach, PartDamageSettings s)
    {
        var sp = Open(m);
        if (sp == null) return;
        var isl = new HashSet<int>();
        for (int i = 0; i < sp.IslandCount; i++) if (Dist(sp.IslandBox[i], _blast) <= reach) isl.Add(i);
        if (isl.Count == 0) return;
        BentParts += isl.Count;
        Vector3 blast = _blast;
        if (m.Kind == Kind.Rail)
        {
            // stanchions lean about their foot, away from the blast, by an angle set at each stanchion (spec: 60-90 deg
            // within 5 m, 20-40 at 5-10 m, none by 15): between stanchions the run stays straight, so it kinks at each one
            float near = s.RailReach * _cube, mid = s.RailBendMidDist * _cube, step = s.RailStanchion;
            float Lean(float d)
            {
                if (d <= near) return s.RailBendMax;
                if (d <= mid) return Mathf.Lerp(s.RailBendMax, s.RailBendMid, (d - near) / Mathf.Max(mid - near, 0.01f));
                return d >= reach ? 0f : Mathf.Lerp(s.RailBendMid, 0f, (d - mid) / Mathf.Max(reach - mid, 0.01f));
            }
            var runAx = new Dictionary<int, int>();
            foreach (int i in isl) { var bx = sp.IslandBox[i]; runAx[i] = bx.Size.X >= bx.Size.Z ? 0 : 2; }
            sp.Deform(isl, (i, p) =>
            {
                var box = sp.IslandBox[i];
                float h = p.Y - box.Position.Y;
                if (h <= 0.001f) return null;
                int ax = runAx[i];
                // stanchions either side along the run, and this point's place between them
                float u = (p[ax] - box.Position[ax]) / step, u0 = Mathf.Floor(u), t = u - u0;
                Vector3 s0 = p, s1 = p; s0[ax] = box.Position[ax] + u0 * step; s1[ax] = s0[ax] + step; s0.Y = s1.Y = box.Position.Y;
                float ang = Mathf.DegToRad(Mathf.Lerp(Lean(s0.DistanceTo(blast)), Lean(s1.DistanceTo(blast)), t));
                if (ang <= 0.001f) return null;
                Vector3 foot = new(p.X, box.Position.Y, p.Z);
                Vector3 away = foot - blast; away.Y = 0;
                if (away.LengthSquared() < 1e-4f) return null;
                away = away.Normalized();
                var r = new Basis(Vector3.Up.Cross(away).Normalized(), ang);   // top goes away from the blast
                var q = foot + r * (p - foot);
                float lean = q.DistanceTo(p);
                if (lean > RailLeanMax) { RailLeanMax = lean; RailLeanAt = foot; }
                return (q, r);
            });
        }
        else
        {
            // whips kink once, part way up, the top part straight: the closer, the sharper
            var kinks = new Dictionary<int, (Vector3 at, Basis r)>();
            foreach (int i in isl)
            {
                var box = sp.IslandBox[i];
                if (box.Size.Y < 1f) continue;
                float d = Dist(box, blast);
                float k = 1f - d / reach;
                float ang = Mathf.DegToRad(Mathf.Lerp(s.WhipBendMin, s.WhipBendMax, k) * _rng.RandfRange(0.8f, 1.1f));
                Vector3 c = box.GetCenter();
                Vector3 away = c - blast; away.Y = 0;
                away = away.LengthSquared() < 1e-4f ? Vector3.Right : away.Normalized();
                var at = new Vector3(c.X, box.Position.Y + box.Size.Y * _rng.RandfRange(0.3f, 0.6f), c.Z);
                kinks[i] = (at, new Basis(Vector3.Up.Cross(away).Normalized(), ang));
            }
            sp.Deform(isl, (i, p) =>
            {
                if (!kinks.TryGetValue(i, out var kk) || p.Y <= kk.at.Y) return null;
                return (kk.at + kk.r * (p - kk.at), kk.r);
            });
        }
    }

    /// <summary>Kinks the barrels of a jammed mount 5-15 deg part way out (nodes: at their root): nodes under X_Elev named *Barrel*, or, when the
    /// barrel is part of the elevating mesh, its long thin island that reaches the muzzle.</summary>
    private void BendBarrels(Node3D mount, PartDamageSettings s)
    {
        int before = BarrelsBent;
        BendBarrelNodes(mount, s);
        if (BarrelsBent > before) return;
        foreach (Node x in mount.FindChildren("*_Elev", "Node3D", true, false))
        {
            var elev = (Node3D)x;
            Node3D muzzle = null;
            foreach (Node c in elev.GetChildren()) if (c is Node3D cn && cn.Name.ToString().Contains("Muzzle")) { muzzle = cn; break; }
            if (muzzle == null) continue;
            var meshes = new List<MeshInstance3D>();
            if (elev is MeshInstance3D em && em.Mesh != null) meshes.Add(em);
            foreach (Node c in elev.GetChildren()) if (c is MeshInstance3D cm && cm.Mesh != null && !cm.Name.ToString().EndsWith("_Far")) meshes.Add(cm);
            foreach (var mi in meshes)
            {
                var sp = new MeshSplit(mi, Kind.Fitting, Transform3D.Identity);   // the mesh's own space
                Vector3 mz = mi.GlobalTransform.AffineInverse() * muzzle.GlobalPosition;
                // all barrels of one mount bend together (a Gatling cluster is clamped as one), about their common root
                var isl = new HashSet<int>();
                Vector3 rootSum = Vector3.Zero, dirAll = Vector3.Zero; float lenSum = 0f;
                for (int i = 0; i < sp.IslandCount; i++)
                {
                    var b = sp.IslandBox[i];
                    int ax = (int)b.GetLongestAxisIndex();
                    var sz = b.Size; float len = sz[ax]; sz[ax] = 0f;
                    if (len < 1f || len < 3f * Mathf.Max(sz.X, Mathf.Max(sz.Y, sz.Z)) || b.Grow(0.6f).HasPoint(mz) == false) continue;
                    Vector3 lo = b.GetCenter(), hi = b.GetCenter(); lo[ax] = b.Position[ax]; hi[ax] = b.End[ax];
                    Vector3 root = lo.DistanceTo(mz) > hi.DistanceTo(mz) ? lo : hi;
                    isl.Add(i); rootSum += root; lenSum += len;
                    Vector3 d = Vector3.Zero; d[ax] = 1f; if (d.Dot(mz - root) < 0) d = -d; dirAll += d;
                }
                if (isl.Count == 0) continue;
                // kinked part way out, not swung at the root (that reads as aim, not damage): the outer part goes off line
                Vector3 bd = dirAll.Normalized();
                Vector3 at = rootSum / isl.Count + bd * (lenSum / isl.Count) * _rng.RandfRange(0.3f, 0.5f);
                var axis = bd.Cross(new Vector3(_rng.RandfRange(-1f, 1f), _rng.RandfRange(-1f, 0.3f), _rng.RandfRange(-1f, 1f)));
                if (axis.LengthSquared() < 1e-4f) continue;
                var r = new Basis(axis.Normalized(), Mathf.DegToRad(_rng.RandfRange(s.BarrelBendMin, s.BarrelBendMax)));
                int mv = sp.Kink(isl, at, bd, axis.Normalized(), r.GetRotationQuaternion().GetAngle(), Mathf.Max(0.15f, lenSum / isl.Count * 0.15f));
                BarrelMesh = mi; BarrelAt = at; BarrelDir = bd;   // the mesh's own space: it may still be slewing as it jams
                if (OS.GetEnvironment("PARTDMG_DEBUG") == "1")
                {
                    var sizes = new List<string>(); foreach (int i in isl) sizes.Add(sp.IslandBox[i].Size.ToString("0.00"));
                    GD.Print($"PartDamage: barrels {mi.Name}: {isl.Count} islands [{string.Join(" ", sizes)}] about {at} by {Mathf.RadToDeg(r.GetRotationQuaternion().GetAngle()):0.0} deg, {mv} verts moved");
                }
                sp.Commit();
                BarrelsBent += isl.Count;
            }
        }
    }

    private void BendBarrelNodes(Node3D mount, PartDamageSettings s)
    {
        var st = new Stack<Node>(); st.Push(mount);
        while (st.Count > 0)
        {
            var n = st.Pop();
            foreach (Node c in n.GetChildren()) st.Push(c);
            if (n is not Node3D b || !b.Name.ToString().Contains("Barrel")) continue;
            if (b.GetParent() is Node3D pp && pp.Name.ToString().Contains("Barrel")) continue;   // the top-most barrel node only
            Node3D elev = null;
            for (Node a = b.GetParent(); a != null && a != mount.GetParent(); a = a.GetParent())
                if (a is Node3D an && an.Name.ToString().EndsWith("_Elev")) { elev = an; break; }
            if (elev == null || b.GetParent() is not Node3D parent) continue;
            // the barrel's extent in its parent's space; it bends at the end nearest the elevating mass
            var inv = parent.GlobalTransform.AffineInverse();
            Aabb box = default; bool first = true;
            if (b is VisualInstance3D bv) { box = (inv * bv.GlobalTransform) * bv.GetAabb(); first = false; }
            foreach (Node x in b.FindChildren("*", "VisualInstance3D", true, false))
            {
                var v = (VisualInstance3D)x;
                var a = (inv * v.GlobalTransform) * v.GetAabb();
                box = first ? a : box.Merge(a); first = false;
            }
            if (first) continue;
            int ax = (int)box.GetLongestAxisIndex();
            Vector3 dir = Vector3.Zero; dir[ax] = 1f;
            Vector3 elevAt = inv * elev.GlobalPosition;
            Vector3 lo = box.GetCenter(), hi = box.GetCenter();
            lo[ax] = box.Position[ax]; hi[ax] = box.End[ax];
            Vector3 pivot = lo.DistanceTo(elevAt) < hi.DistanceTo(elevAt) ? lo : hi;
            Vector3 side = new Vector3(_rng.RandfRange(-1f, 1f), _rng.RandfRange(-1f, 0.3f), _rng.RandfRange(-1f, 1f));
            Vector3 axis = dir.Cross(side);
            if (axis.LengthSquared() < 1e-4f) continue;
            float ang = Mathf.DegToRad(_rng.RandfRange(s.BarrelBendMin, s.BarrelBendMax));
            var rot = new Transform3D(new Basis(axis.Normalized(), ang), Vector3.Zero);
            b.Transform = new Transform3D(Basis.Identity, pivot) * rot * new Transform3D(Basis.Identity, -pivot) * b.Transform;
            BarrelsBent++;
        }
    }

    private IEnumerable<string> MountNames(NodePart np)
    {
        if (!np.Socket) { yield return np.Key; yield break; }
        var st = new Stack<Node>(); st.Push(np.Node);
        while (st.Count > 0)
        {
            var n = st.Pop();
            string nm = n.Name;
            if (nm.EndsWith("_Train")) yield return nm[..^6];
            foreach (Node c in n.GetChildren()) st.Push(c);
        }
    }

    private void TiltAntenna(NodePart np)
    {
        // tilt 20-45 deg on its yoke, away from the blast, about the bottom edge of the antenna
        var n = np.Node;
        var box = np.Box;
        Vector3 away = box.GetCenter() - _blast; away.Y = 0;
        if (away.LengthSquared() < 1e-4f) away = Vector3.Right;
        away = away.Normalized();
        Vector3 pivot = new(box.GetCenter().X, box.Position.Y, box.GetCenter().Z);
        Vector3 axis = Vector3.Up.Cross(away).Normalized();
        float ang = Mathf.DegToRad(_rng.RandfRange(20f, 45f));
        // in ship space: rotate about pivot; convert to the node's parent space
        var rot = new Transform3D(new Basis(axis, ang), Vector3.Zero);
        var shipNow = ShipXf(n);
        var shipNew = new Transform3D(Basis.Identity, pivot) * rot * new Transform3D(Basis.Identity, -pivot) * shipNow;
        var parent = (Node3D)n.GetParent();
        var toParent = ShipXf(parent).AffineInverse();
        _anims.Add((n, n.Transform, toParent * shipNew, 0f, 0.45f));
    }

    /// <summary>Mast breaks in progress: plain-C# cutting runs on a worker, the rest a few ms per frame.</summary>
    private readonly List<IEnumerator<bool>> _jobs = new();
    public int JobsRunning => _jobs.Count;
    private const double JobBudgetMs = 3.0;

    public override void _Process(double delta)
    {
        var hsw = System.Diagnostics.Stopwatch.StartNew();
        HeatProcess((float)delta);
        Weapons.Fx.FrameProbe.Note("heat", hsw.Elapsed.TotalMilliseconds);
        if (_jobs.Count > 0)
        {
            var jsw = System.Diagnostics.Stopwatch.StartNew();
            try {
            // newest first (a mast break outranks a prewarm); a job waiting on its worker lets the next one run
            for (int i = _jobs.Count - 1; i >= 0 && jsw.Elapsed.TotalMilliseconds < JobBudgetMs; i--)
            {
                var j = _jobs[i];
                while (jsw.Elapsed.TotalMilliseconds < JobBudgetMs)
                {
                    bool more;
                    try { more = j.MoveNext(); }
                    catch (Exception e) { GD.PrintErr($"PartDamage: job failed: {e}"); more = false; }
                    if (!more) { _jobs.RemoveAt(i); break; }
                    if (j.Current) break;   // waiting on its worker
                }
            }
            } finally { Weapons.Fx.FrameProbe.Note("part jobs", jsw.Elapsed.TotalMilliseconds); }
        }
        for (int i = _anims.Count - 1; i >= 0; i--)
        {
            var (n, a, b, t, dur) = _anims[i];
            t += (float)delta;
            if (!IsInstanceValid(n)) { _anims.RemoveAt(i); continue; }
            float k = Mathf.Clamp(t / dur, 0f, 1f);
            k = k * k * (3f - 2f * k);
            n.Transform = a.InterpolateWith(b, k);
            if (t >= dur) _anims.RemoveAt(i); else _anims[i] = (n, a, b, t, dur);
        }
    }

    // ------------------------------------------------------------------ throwing

    private void Throw(PartDamageSettings s)
    {
        if (_pending.Count == 0) return;
        // over the cap: merge pieces into a coarser grid until they fit (nothing vanishes)
        _pending.Sort((a, b) => a.Dist.CompareTo(b.Dist));
        int cap = Mathf.Max(4, (int)(s.MaxPieces * Mathf.Clamp(Mathf.Sqrt(_size), 0.15f, 1.5f)));
        float grid = 2f;
        while (_pending.Count > cap && grid < 64f)
        {
            var merged = new List<Pending>();
            var byCell = new Dictionary<(MeshInstance3D, (int, int, int)), Pending>();
            foreach (var p in _pending)
            {
                if (p.Soup == null || p.Kind == Kind.Boat) { merged.Add(p); continue; }
                var key = (p.From, Cell(p.Centre, grid));
                if (byCell.TryGetValue(key, out var q)) { Merge(q, p); }
                else { byCell[key] = p; merged.Add(p); }
            }
            _pending.Clear(); _pending.AddRange(merged);
            grid *= 1.6f;
        }
        // pieces come out over the next frames (a few ms each frame), nearest first: under the flash nobody sees the
        // one- or two-frame gap, and the hit frame doesn't pay for building every piece's mesh
        var batch = new List<Pending>(_pending);
        _pending.Clear();
        Pieces += batch.Count;
        _jobs.Add(SpawnJob(batch, s, _blast, _cube));
    }

    private static void Merge(Pending into, Pending p)
    {
        int b = into.Soup.V.Count;
        into.Soup.V.AddRange(p.Soup.V);
        into.Soup.HasT |= p.Soup.HasT; into.Soup.HasUV |= p.Soup.HasUV; into.Soup.HasUV2 |= p.Soup.HasUV2; into.Soup.HasC |= p.Soup.HasC;
        foreach (var (mat, idx) in p.Soup.Surfaces)
        {
            var dst = into.Soup.Surface(mat);
            foreach (int i in idx) dst.Add(i + b);
        }
        into.Dist = Mathf.Min(into.Dist, p.Dist);
        into.Centre = into.Soup.Bounds().GetCenter();
    }

    private IEnumerator<bool> SpawnJob(List<Pending> batch, PartDamageSettings s, Vector3 blast, float cube)
    {
        foreach (var p in batch)
        {
            if (!IsInstanceValid(_ship) || !IsInstanceValid(_world)) yield break;
            Spawn(p, s, blast, cube);
            yield return false;
        }
    }

    private void Spawn(Pending p, PartDamageSettings s, Vector3 blast, float cube)
    {
        var deb = new PartDebris { Ship = _ship, TopLevel = true };
        _world.AddChild(deb);
        Vector3 c = p.Centre;
        var visXf = _vis.GlobalTransform;
        deb.GlobalTransform = new Transform3D(visXf.Basis.Orthonormalized(), visXf * c);
        float size;
        if (p.Soup != null)
        {
            var box = p.Soup.Bounds();
            var mesh = p.Soup.ToMesh(new Transform3D(Basis.Identity, -c));
            deb.AddChild(PartDebris.MakeVisual(mesh, p.From));
            size = box.GetLongestAxisSize();
            deb.Rest = Mathf.Max(0.03f, box.Size[(int)box.GetShortestAxisIndex()] * 0.5f);
        }
        else
        {
            foreach (var n in p.Nodes)
            {
                var g = n.GlobalTransform;
                n.GetParent()?.RemoveChild(n);
                deb.AddChild(n);
                n.GlobalTransform = g;
            }
            var box = SubtreeBoxOf(deb);
            size = box.GetLongestAxisSize();
            deb.Rest = Mathf.Max(0.1f, box.Size[(int)box.GetShortestAxisIndex()] * 0.5f);
        }
        deb.Size = size;
        var w = p.Kind switch
        {
            Kind.Boat => PartDebris.Weight.Heavy,
            Kind.Rail or Kind.Radome => PartDebris.Weight.Medium,
            _ => size > 2.5f ? PartDebris.Weight.Heavy : size > 1f ? PartDebris.Weight.Medium : PartDebris.Weight.Light,
        };
        if (p.Nodes != null) w = PartDebris.Weight.Heavy;
        deb.W = w;
        deb.Floats = p.Kind is Kind.Boat && p.Nodes == null || p.Kind == Kind.Radome;
        float k = Mathf.Clamp(p.Dist / Mathf.Max(p.Reach, 0.1f), 0f, 1f);
        float speed = w switch
        {
            PartDebris.Weight.Light => Mathf.Lerp(s.LightSpeedNear, s.LightSpeedFar, k),
            PartDebris.Weight.Medium => Mathf.Lerp(s.MediumSpeedNear, s.MediumSpeedFar, k),
            _ => Mathf.Lerp(s.HeavySpeedNear, s.HeavySpeedFar, k),
        } * Mathf.Clamp(Mathf.Sqrt(cube), 0.5f, 1.3f) * _rng.RandfRange(0.75f, 1.2f);
        Vector3 away = c - blast;
        if (away.LengthSquared() < 1e-4f) away = Vector3.Up;
        away = away.Normalized();
        Vector3 dirShip = (away + Vector3.Up * _rng.RandfRange(0.35f, 0.9f) + new Vector3(_rng.RandfRange(-0.2f, 0.2f), 0, _rng.RandfRange(-0.2f, 0.2f))).Normalized();
        Vector3 shipVel = _ship.Forward * _ship.Speed;
        deb.Velocity = visXf.Basis.Orthonormalized() * dirShip * speed + shipVel;
        float tumble = (w switch { PartDebris.Weight.Light => s.LightTumble, PartDebris.Weight.Medium => s.MediumTumble, _ => s.HeavyTumble })
            * _rng.RandfRange(0.6f, 1.3f) * Mathf.Tau;
        deb.Spin = new Vector3(_rng.RandfRange(-1, 1), _rng.RandfRange(-1, 1), _rng.RandfRange(-1, 1)).Normalized() * tumble;
        deb.Delay = s.Stagger * k + (w == PartDebris.Weight.Heavy ? 0.1f : 0f);
    }

    private static Aabb SubtreeBoxOf(Node3D root)
    {
        var box = new Aabb(); bool first = true;
        var inv = root.GlobalTransform.AffineInverse();
        void Go(Node n)
        {
            if (n is VisualInstance3D vi && n is not GpuParticles3D)
            {
                var b = (inv * ((Node3D)n).GlobalTransform) * vi.GetAabb();
                box = first ? b : box.Merge(b); first = false;
            }
            foreach (Node c in n.GetChildren()) Go(c);
        }
        Go(root);
        return first ? new Aabb(-Vector3.One * 0.5f, Vector3.One) : box;
    }

    // ------------------------------------------------------------------ masts

    private sealed class MastUnit { public Aabb Box; public bool Down; }
    private List<MastUnit> _mastUnits;

    private void BuildMasts()
    {
        _mastUnits = new List<MastUnit>();
        var boxes = new List<Aabb>();
        foreach (var m in _meshes)
        {
            if (m.Kind != Kind.Mast) continue;
            var sp = Open(m);
            if (sp == null) continue;
            for (int i = 0; i < sp.IslandCount; i++) boxes.Add(sp.IslandBox[i]);
        }
        // islands that overlap in plan view (grown a little) form one mast
        var units = new List<Aabb>();
        foreach (var b in boxes)
        {
            var cur = b;
            bool merged = true;
            while (merged)
            {
                merged = false;
                for (int i = units.Count - 1; i >= 0; i--)
                    if (PlanOverlap(units[i], cur, 0.8f)) { cur = cur.Merge(units[i]); units.RemoveAt(i); merged = true; }
            }
            units.Add(cur);
        }
        foreach (var u in units)
            if (u.Size.Y >= 4f && u.Size.Y > 0.8f * Mathf.Max(u.Size.X, u.Size.Z)) _mastUnits.Add(new MastUnit { Box = u });
        GD.Print($"PartDamage: {_ship.Name} {_mastUnits.Count} masts");
    }

    private static bool PlanOverlap(Aabb a, Aabb b, float grow) =>
        a.Position.X - grow <= b.End.X && b.Position.X - grow <= a.End.X && a.Position.Z - grow <= b.End.Z && b.Position.Z - grow <= a.End.Z;

    private void Masts(PartDamageSettings s)
    {
        if (_mastUnits == null) BuildMasts();
        foreach (var u in _mastUnits)
        {
            if (u.Down) continue;
            float d0 = Dist(u.Box, _blast);
            float reach = s.MastToppleReach * _cube;
            if (d0 > reach * s.ShieldFactor) continue;
            if (Shielded(u.Box.GetCenter(), d0, s, null) > reach) continue;
            u.Down = true;
            Topple(u, s);
        }
    }

    private void Topple(MastUnit u, PartDamageSettings s)
    {
        // on the blast frame: where it breaks, which way it falls, what rides along; the cutting runs as a job
        var box = u.Box;
        float yb = box.Position.Y + box.Size.Y * _rng.RandfRange(s.BreakLow, Mathf.Max(s.BreakLow, s.BreakHigh));
        Vector3 c = box.GetCenter();
        Vector3 fall = c - _blast; fall.Y = 0;
        if (fall.LengthSquared() < 1e-3f) fall = new Vector3(_rng.RandfRange(-1, 1), 0, _rng.RandfRange(-1, 1));
        fall = fall.Normalized();
        float seed = _rng.RandfRange(0f, 100f);
        float jag = s.TearJag, curl = s.TearCurl;
        // the tear runs lower on the blast side (that side was cut), ragged along its length
        float F(Vector3 p) => p.Y - yb - jag * Noise2(p.X * 2.4f + p.Z * 0.8f + seed, p.Z * 2.1f - p.X * 0.5f)
            - 0.25f * jag * (p - c).Dot(fall);
        Aabb foot = box.Grow(0.6f);
        bool InFoot(Vector3 p) => p.X >= foot.Position.X && p.X <= foot.End.X && p.Z >= foot.Position.Z && p.Z <= foot.End.Z;   // plan only: the tear surface F decides height (large faces have low centroids)

        // pivot on the break line at the edge the mast falls toward
        float half = Mathf.Abs(fall.X) * box.Size.X * 0.5f + Mathf.Abs(fall.Z) * box.Size.Z * 0.5f;
        Vector3 hinge = new Vector3(c.X, yb, c.Z) + fall * half * 0.6f;
        var pivot = new Node3D { Name = "Debris_MastFall" };
        _vis.AddChild(pivot);
        pivot.Position = hinge;
        var targets = new List<(MeshPart m, MeshSplit sp)>();
        foreach (var m in _meshes)
        {
            if (!IsInstanceValid(m.Mi) || m.Kind == Kind.Structure || m.Busy) continue;
            if (!PlanOverlap(m.Box, foot, 0f) || m.Box.End.Y < yb - 1f) continue;
            var sp = Open(m);
            if (sp == null) continue;
            if (sp.Dirty) sp.Commit();   // earlier damage first, so the worker owns a clean split
            m.Busy = true;
            targets.Add((m, sp));
        }
        // antennas and mounts standing on the falling part ride along
        int riders = 0;
        foreach (var np in _nodes)
        {
            if (np.Done || !IsInstanceValid(np.Node)) continue;
            var nc = np.Box.GetCenter();
            if (!InFoot(nc) || F(nc) <= 0f) continue;
            np.Done = true; riders++;
            if (np.Antenna) _ship.Rig?.SetSystemUp(np.Key, false);
            else foreach (var name in MountNames(np)) _ship.Rig?.Jam(name, 0, 0, true);
            var g = np.Node.GlobalTransform;
            np.Node.GetParent().RemoveChild(np.Node);
            pivot.AddChild(np.Node);
            np.Node.GlobalTransform = g;
        }
        if (targets.Count == 0 && riders == 0) { pivot.QueueFree(); return; }
        Toppled++;
        var hes = s.Hesitate * _rng.RandfRange(0.7f, 1.3f);
        var lean = s.HesitateLean * _rng.RandfRange(0.6f, 1.2f);
        _jobs.Add(ToppleJob(targets, F, InFoot, c, curl, hinge, fall, pivot, hes, lean, yb, box));
    }

    private sealed class Cut { public MeshPart M; public Soup.Built Gone, Stump; public double Ms; public int Tris; }

    private IEnumerator<bool> ToppleJob(List<(MeshPart m, MeshSplit sp)> targets, Func<Vector3, float> F, Func<Vector3, bool> InFoot,
        Vector3 c, float curl, Vector3 hinge, Vector3 fall, Node3D pivot, float hesitate, float lean, float yb, Aabb box)
    {
        var total = System.Diagnostics.Stopwatch.StartNew();
        var inside = TornMetal.Inside;   // made on the main thread
        var toPivot = new Transform3D(Basis.Identity, -hinge);
        var pts = new List<Vector3>();
        var cuts = new List<Cut>();
        const float band = 1.2f;
        var task = System.Threading.Tasks.Task.Run(() =>
        {
            foreach (var (m, sp) in targets)
            {
                var msw = System.Diagnostics.Stopwatch.StartNew();
                var gone = new Soup();
                if (m.Kind == Kind.Mast)
                {
                    var edges = new List<(bool, int)>();
                    var keptBand = new List<Vtx[]>();
                    sp.CutBy(F, InFoot, gone, 0.6f, edges, keptBand, band);
                    // curl the torn plating outward on both sides of the tear
                    foreach (var (_, i) in edges) gone.V[i] = Curl(gone.V[i], c, curl, +1f);
                    var rem = sp.CutRemainder;
                    for (int i = 0; i < rem.Count; i++)
                    {
                        var (sf, a, b, cc) = rem[i];
                        rem[i] = (sf, CurlIfEdge(a, F, c, curl), CurlIfEdge(b, F, c, curl), CurlIfEdge(cc, F, c, curl));
                    }
                    // dark insides behind the tear on the stump and on the falling part
                    sp.AddExtra(inside, Shell(keptBand, F, band, true));
                    AddShell(gone, F, band, inside);
                }
                else
                {
                    var tris = new List<int>();
                    for (int t = 0; t < sp.TriCount; t++)
                        if (sp.Alive[t] && InFoot(sp.Cen[t]) && F(sp.Cen[t]) > 0f) tris.Add(t);
                    sp.Take(tris, gone);
                }
                var cut = new Cut { M = m, Stump = sp.PrepareCommit(), Tris = sp.TriCount };
                if (gone.TriCount > 0)
                {
                    cut.Gone = gone.Build(toPivot);
                    lock (pts) for (int i = 0; i < gone.V.Count; i += Mathf.Max(1, gone.V.Count / 60)) pts.Add(gone.V[i].P - hinge);
                }
                cut.Ms = msw.Elapsed.TotalMilliseconds;
                cuts.Add(cut);
            }
        });
        while (!task.IsCompleted) yield return true;
        foreach (var (m, _) in targets) m.Busy = false;
        if (task.IsFaulted) { GD.PrintErr($"PartDamage: mast cut failed: {task.Exception}"); if (IsInstanceValid(pivot)) pivot.QueueFree(); yield break; }
        if (!IsInstanceValid(pivot)) yield break;
        // build the Godot meshes one per frame (unseen), then show the falling part and cut the stump in one frame
        var made = new List<(Cut cut, ArrayMesh gone, ArrayMesh stump)>();
        foreach (var cut in cuts)
        {
            if (!IsInstanceValid(cut.M.Mi)) continue;
            made.Add((cut, cut.Gone?.Make(), cut.Stump?.Make()));
            yield return false;
        }
        if (!IsInstanceValid(pivot)) yield break;
        var asw = System.Diagnostics.Stopwatch.StartNew();
        int nParts = 0;
        foreach (var (cut, gone, stump) in made)
        {
            if (!IsInstanceValid(cut.M.Mi)) continue;
            if (gone != null) { pivot.AddChild(PartDebris.MakeVisual(gone, cut.M.Mi)); nParts++; }
            if (stump != null) cut.M.Split.ApplyMesh(stump);
            GD.Print($"PartDamage:   topple part {cut.M.Mi.Name} ({cut.Tris} tris, {cut.M.Kind}) cut {cut.Ms:0.0} ms (worker)");
        }
        double applyMs = asw.Elapsed.TotalMilliseconds;
        yield return false;

        float len = 1f; foreach (var p in pts) len = Mathf.Max(len, p.Length());
        // fall away from the blast, turned as little as needed to come down ON the ship (deck, superstructure, or the
        // tip in the sea beside it): a mast that would swing through open air past the side tears free instead
        var axis = Vector3.Up.Cross(fall).Normalized();
        float stop = -1f; bool hit = false, good = false;
        Vector3 fall0 = fall;
        Vector3? free = null;          // first direction where nothing stops it before LandDeg
        float early = -1f; Vector3 earlyFall = fall0;   // first direction that stops it almost at once (a lean)
        var sweep = new Sweep();
        foreach (float turn in new[] { 0f, 35f, -35f, 70f, -70f })
        {
            var f2 = new Basis(Vector3.Up, Mathf.DegToRad(turn)) * fall0;
            var a2 = Vector3.Up.Cross(f2).Normalized();
            var it = ContactAngle(pts, hinge, a2, LandDeg, pivot, sweep);
            while (it.MoveNext()) yield return false;
            if (!IsInstanceValid(pivot)) yield break;
            if (sweep.Hit && sweep.Deg >= 30f) { stop = sweep.Deg; axis = a2; fall = f2; hit = true; good = true; break; }
            if (!sweep.Hit) free ??= f2;
            else if (early < 0f) { early = sweep.Deg; earlyFall = f2; }
        }
        if (!good)
        {
            // no landing on the ship: past the side in the first open direction (tip in the sea, or torn free);
            // only a mast boxed in on every side just leans where it first touches
            if (free is Vector3 fv)
            {
                fall = fv; axis = Vector3.Up.Cross(fall).Normalized();
                var it = ContactAngle(pts, hinge, axis, HangDeg, pivot, sweep);
                while (it.MoveNext()) yield return false;
                if (!IsInstanceValid(pivot)) yield break;
                stop = sweep.Deg; hit = sweep.Hit;
            }
            else { fall = earlyFall; axis = Vector3.Up.Cross(fall).Normalized(); stop = Mathf.Max(early, 6f); hit = true; }
        }
        var fallNode = new MastFall
        {
            Name = "Fall", Ship = _ship, Pivot = pivot, Axis = axis, Length = len, StopDeg = stop, World = _world,
            // the creak started at the blast: the time spent cutting counts toward it
            Hesitate = Mathf.Max(0.12f, hesitate - (float)total.Elapsed.TotalSeconds), Lean = lean, OverSide = !hit,
        };
        pivot.AddChild(fallNode);
        GD.Print($"PartDamage: mast topple at y {yb:0.0} (unit {box.Position.Y:0.0}-{box.End.Y:0.0}), {nParts} parts, falls {fall}, stops {stop:0} deg{(fallNode.OverSide ? " (over the side)" : "")}; job {total.Elapsed.TotalMilliseconds:0} ms, swap frame {applyMs:0.0} ms");
    }

    /// <summary>Cheap value noise in -1..1 (two octaves), pure C# so the tear can be sampled thousands of times.</summary>
    private static float Noise2(float x, float y)
    {
        static float H(int i, int j) { float h = Mathf.Sin(i * 127.1f + j * 311.7f) * 43758.547f; return (h - Mathf.Floor(h)) * 2f - 1f; }
        static float V(float x, float y)
        {
            int i = (int)Mathf.Floor(x), j = (int)Mathf.Floor(y);
            float fx = x - i, fy = y - j;
            fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy);
            return Mathf.Lerp(Mathf.Lerp(H(i, j), H(i + 1, j), fx), Mathf.Lerp(H(i, j + 1), H(i + 1, j + 1), fx), fy);
        }
        return V(x, y) * 0.65f + V(x * 2.7f + 5.3f, y * 2.7f - 1.7f) * 0.35f;
    }

    private static Vtx Curl(Vtx v, Vector3 c, float curl, float sign)
    {
        Vector3 r = v.P - c; r.Y = 0;
        if (r.LengthSquared() > 1e-4f) v.P += r.Normalized() * curl * (0.4f + 0.6f * Mathf.Abs(Mathf.Sin(v.P.X * 7.1f + v.P.Z * 5.3f)));
        v.P.Y += sign * curl * 0.5f * Mathf.Sin(v.P.X * 9.7f + v.P.Z * 8.1f);
        return v;
    }

    private static Vtx CurlIfEdge(Vtx v, Func<Vector3, float> f, Vector3 c, float curl) =>
        Mathf.Abs(f(v.P)) < 0.02f ? Curl(v, c, curl, -1f) : v;

    /// <summary>A back-facing copy of the triangles near the tear, just inside the plating, in the torn-inside material.</summary>
    private static List<Vtx> Shell(List<Vtx[]> tris, Func<Vector3, float> f, float band, bool below)
    {
        var o = new List<Vtx>();
        foreach (var t in tris)
        {
            Vtx a = t[0], b = t[2], cc = t[1];   // reversed winding
            foreach (var v in new[] { a, b, cc })
            {
                var w = v;
                w.P -= v.N * 0.03f;
                w.N = v.N;   // lit like the outside plating: a dim sooty inside, not a black hole
                o.Add(w);
            }
        }
        return o;
    }

    private static void AddShell(Soup gone, Func<Vector3, float> f, float band, Material inside)
    {
        var dst = new List<int>();
        var tris = new List<(int, int, int)>();
        foreach (var (mat, idx) in gone.Surfaces)
        {
            if (mat == inside) continue;
            for (int i = 0; i + 2 < idx.Count; i += 3)
            {
                var cen = (gone.V[idx[i]].P + gone.V[idx[i + 1]].P + gone.V[idx[i + 2]].P) / 3f;
                if (f(cen) < band) tris.Add((idx[i], idx[i + 1], idx[i + 2]));
            }
        }
        if (tris.Count == 0) return;
        var s = gone.Surface(inside);
        foreach (var (a, b, c) in tris)
            foreach (int i in new[] { a, c, b })
            {
                var v = gone.V[i];
                v.P -= v.N * 0.03f;
                s.Add(gone.Add(v));
            }
    }

    /// <summary>Only real structure stops a falling mast (not rigging, rails or fittings left standing).</summary>
    private bool Solid(MeshInstance3D mi)
    {
        foreach (var m in _meshes) if (m.Mi == mi) return m.Kind == Kind.Structure;
        return KindOf(mi.Name, PartDamageSettings.Shared) is Kind.Structure or Kind.Skip;
    }

    /// <summary>The angle (deg from upright) at which the falling part first meets the ship, sampled along its sweep.</summary>
    private const float LandDeg = 135f;   // a fall that stops by here comes to rest on the ship
    private const float HangDeg = 150f;   // no contact by here: the mast swings through open air and tears free

    private sealed class Sweep { public float Deg; public bool Hit; }

    /// <summary>Steps the falling part's sweep a few degrees per step (yields between), result in <paramref name="res"/>.</summary>
    private IEnumerator<bool> ContactAngle(List<Vector3> pts, Vector3 hinge, Vector3 axis, float maxDeg, Node3D skip, Sweep res)
    {
        res.Hit = false; res.Deg = maxDeg;
        if (pts.Count == 0) yield break;
        // a handful of points: the farthest ones and some along the length
        pts.Sort((a, b) => b.Length().CompareTo(a.Length()));
        var key = new List<Vector3>();
        for (int i = 0; i < pts.Count && key.Count < 5; i += Mathf.Max(1, pts.Count / 5)) key.Add(pts[i]);
        int n = 0;
        for (float deg = 6f; deg <= maxDeg; deg += 5f)
        {
            if (!IsInstanceValid(_vis)) yield break;
            var vis = _vis.GlobalTransform;
            var r0 = new Basis(axis, Mathf.DegToRad(deg - 5f));
            var r1 = new Basis(axis, Mathf.DegToRad(deg));
            foreach (var p in key)
            {
                Vector3 a = vis * (hinge + r0 * p), b = vis * (hinge + r1 * p);
                if (ShipRay.Cast(_ship, a, b, skip, Solid).Ok) { res.Hit = true; res.Deg = deg - 2f; yield break; }
                if ((hinge + r1 * p).Y < 0.3f) { res.Hit = true; res.Deg = deg - 2f; yield break; }   // tip reached the sea
            }
            if (++n % 2 == 0) yield return false;
        }
    }
}

/// <summary>A broken mast leaning, then falling about its hinge until it lands on the ship (one small rebound) or
/// goes over the side, where it hangs by its torn plating with the tip in the sea.</summary>
public partial class MastFall : Node
{
    public Ship Ship;
    public Node3D Pivot;
    public Node World;
    public Vector3 Axis;
    public float Length = 10f, StopDeg = 90f, Hesitate = 0.8f, Lean = 6f;
    public bool OverSide;
    public float KickRad = 0.25f;
    private float _t, _th, _w;
    private int _bounce;
    private Basis _rest;
    private bool _done;

    public override void _Ready() => _rest = Pivot.Basis;

    public override void _Process(double delta)
    {
        if (_done) return;
        float dt = Mathf.Min((float)delta, 0.05f);
        _t += dt;
        if (_t < Hesitate)
        {
            // creak over a few degrees while the last legs give way
            float k = _t / Mathf.Max(Hesitate, 0.01f);
            _th = Mathf.DegToRad(Lean) * k * k;
            _w = KickRad;   // the blast's push: the fall starts moving, not from rest (falls in about 2.5-4 s)
        }
        else
        {
            // rod falling about one end: theta'' = 1.5 g / L sin(theta)
            _w += 1.5f * 9.81f / Mathf.Max(Length, 1f) * Mathf.Sin(Mathf.Max(_th, 0.02f)) * dt;
            _th += _w * dt;
            float stop = Mathf.DegToRad(StopDeg);
            if (_th >= stop)
            {
                _th = stop;
                if (OverSide) { Release(); return; }
                if (_bounce == 0 && _w > 0.6f) { _w = -0.12f * _w; _bounce++; }
                else { _w = 0f; _done = true; }
            }
        }
        Pivot.Basis = new Basis(Axis, _th) * _rest;
    }

    /// <summary>Nothing on the ship caught it: the plating tears through and the top drops into the sea as wreckage.</summary>
    private void Release()
    {
        _done = true;
        var deb = new PartDebris { Ship = Ship, TopLevel = true, W = PartDebris.Weight.Heavy, Delay = 0f, Rest = 0.5f, Size = Length };
        World.AddChild(deb);
        var g = Pivot.GlobalTransform;
        deb.GlobalTransform = g;
        foreach (Node c in Pivot.GetChildren())
        {
            if (c == this || c is not Node3D n) continue;
            var cg = n.GlobalTransform;
            Pivot.RemoveChild(n);
            deb.AddChild(n);
            n.GlobalTransform = cg;
        }
        Vector3 worldAxis = (Pivot.GlobalBasis * Axis).Normalized();
        Vector3 mid = g.Basis * (Vector3.Up * Length * 0.5f);
        deb.Velocity = worldAxis.Cross(mid).Normalized() * _w * Length * 0.5f + Ship.Forward * Ship.Speed;
        deb.Spin = worldAxis * _w * 0.6f;
        Pivot.QueueFree();
    }
}
