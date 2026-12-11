using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Godot;
using NavalWargame.CameraRig;
using NavalWargame.World;
using NavalWargame.Water;

namespace NavalWargame.Ships.Review;

/// <summary>One camera pose in the ship's own frame (docs/workflows/ship-review.md).</summary>
public sealed class ReviewShot
{
    /// <summary>File name (letters, digits, _ -). Shots are saved as &lt;set&gt;_&lt;name&gt;.</summary>
    public string Name { get; set; } = "";
    /// <summary>"standard", "ref" (has a reference photo), "detail" (close-ups, rig states) or "rig" (auto).</summary>
    public string Set { get; set; } = "detail";
    /// <summary>Reference photo for a same-angle shot, res:// path (e.g. res://docs/reference/zumwalt/ref1.jpg).</summary>
    public string Ref { get; set; }
    /// <summary>Where the camera stands around the ship, degrees from the bow: 0 ahead, 90 starboard, 180 astern, 270 port.</summary>
    public float Bearing { get; set; }
    /// <summary>Metres from the focus point to the camera.</summary>
    public float Distance { get; set; } = 100f;
    /// <summary>Degrees, negative looks down. Null = the game's RTS pitch for that distance.</summary>
    public float? Pitch { get; set; }
    /// <summary>Focus offset [ahead, up, starboard] in metres from the ship's centre (or from the At node).</summary>
    public float[] Offset { get; set; }
    /// <summary>Optional model node to focus on (e.g. "Island", "Socket_RAM_Fwd"); Offset is added to it.</summary>
    public string At { get; set; }
    /// <summary>Optional vertical field of view (game default 45).</summary>
    public float? Fov { get; set; }
    /// <summary>Deploy groups to set for this shot (0-1, prefix match like ModelRig.SetDeploy). Reset to 0 after.</summary>
    public Dictionary<string, float> Deploy { get; set; }
    /// <summary>Mounts to train for this shot: name -> [train01, elev01]. Reset to 0 after.</summary>
    public Dictionary<string, float[]> Mounts { get; set; }
    /// <summary>Every mount to [train01, elev01] for this shot. Reset to 0 after.</summary>
    public float[] AllMounts { get; set; }
    /// <summary>Hellfire-style hatch doors (ModelRig.SetDeploy(float)) for this shot.</summary>
    public float? Doors { get; set; }
    /// <summary>Note for the reader (what the shot is for).</summary>
    public string Note { get; set; }

    [System.Text.Json.Serialization.JsonIgnore]
    public bool ChangesRig => Deploy is { Count: > 0 } || Mounts is { Count: > 0 } || AllMounts != null || Doors != null;
}

/// <summary>A ship class's review file: res://ships/review/classes/&lt;class&gt;.json.</summary>
public sealed class ReviewClass
{
    public const string Dir = "res://ships/review/classes";
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    /// <summary>Class id = the model's folder name under res://assets/ships (ddg51, zumwalt, ...).</summary>
    public string Class { get; set; } = "";
    public string Model { get; set; } = "";
    public string Name { get; set; } = "";
    public float Length { get; set; }
    public float Beam { get; set; }
    public float Draft { get; set; }
    /// <summary>Planing settings (res://ships/planing/*.tres) for small craft: the review spawns a PlaningCraft so the
    /// boat sits and rides the waves as in the game (a plain Ship's damped big-hull heave leaves an 8 m boat hanging
    /// above the troughs and the sea washing over its deck).</summary>
    public string Planing { get; set; }
    /// <summary>"Steel" (default) or "Aluminium".</summary>
    public string Metal { get; set; } = "Steel";
    /// <summary>Launch flag that puts this class into the sandbox with its full fit (e.g. "--zumwalt"), if any.</summary>
    public string SandboxFlag { get; set; }
    public List<ReviewShot> Shots { get; set; } = new();

    public static ReviewClass Load(string cls)
    {
        if (string.IsNullOrEmpty(cls)) return null;
        string path = $"{Dir}/{cls}.json";
        if (!FileAccess.FileExists(path)) return null;
        try
        {
            var c = JsonSerializer.Deserialize<ReviewClass>(FileAccess.GetFileAsString(path), Json);
            if (c != null && c.Class == "") c.Class = cls;
            return c;
        }
        catch (Exception e)
        {
            GD.PushError($"ShipReview: {path}: {e.Message}");
            return null;
        }
    }

    /// <summary>Class files present, sorted.</summary>
    public static List<string> All()
    {
        var list = new List<string>();
        using var d = DirAccess.Open(Dir);
        if (d == null) return list;
        foreach (string f in d.GetFiles()) if (f.EndsWith(".json")) list.Add(f[..^5]);
        list.Sort();
        return list;
    }

    /// <summary>The class file, or a bare entry for a model path / class folder (size then comes from the model).</summary>
    public static ReviewClass Resolve(string q)
    {
        if (string.IsNullOrEmpty(q)) return null;
        string cls = q.StartsWith("res://") ? q.GetBaseDir().GetFile() : q.ToLowerInvariant();
        var c = Load(cls);
        if (c != null) return c;
        string model = q.StartsWith("res://") ? q : $"res://assets/ships/{cls}/{cls}.gltf";
        return ResourceLoader.Exists(model) ? new ReviewClass { Class = cls, Model = model, Name = cls } : null;
    }
}

public sealed class ReviewOptions
{
    public string Tag = "r1";
    /// <summary>Sets to take (standard, ref, detail, rig); null or empty = all.</summary>
    public HashSet<string> Sets;
    /// <summary>Only shots whose name contains one of these (null = all).</summary>
    public string[] Only;
    public int WaitFrames = 10;
    public bool Png;
    /// <summary>Speed the ship is held at during the review (knots). 0 = stopped (no bow spray over the hull).</summary>
    public float SpeedKn;
    public bool Sheet = true;
    /// <summary>Clear the scene round the reviewed ship first: other ships within 3 km are stopped and the ship is moved to
    /// open water at least 2.5 km from any of them, its old wake dropped (T-AOE tr2: sandbox traffic sailed through the hull
    /// in the ref and RTS shots). Off with REVIEW_ISOLATE=0.</summary>
    public bool Isolate = true;

    public static HashSet<string> ParseSets(string s) =>
        string.IsNullOrWhiteSpace(s) || s == "all" ? null
        : s.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(x => x == "refs" ? "ref" : x == "details" ? "detail" : x).ToHashSet();
}

/// <summary>What a run produced.</summary>
public sealed class ReviewResult
{
    public JsonObject Summary;
    public byte[] SheetJpeg;
    public byte[] RefSheetJpeg;
}

/// <summary>
/// Standard ship review: puts any ship through one fixed set of camera angles (quarters, beams, bow, stern, top, close
/// quarters, waterline, show-through, RTS 300/600, far LOD), then the class's reference-photo angles (with side-by-side
/// and overlay images), its detail shots (rig states), and an automatic shot per deploy group. Same code for the
/// `--capture-review` run mode and the `game_ship_review` MCP tool. Pictures: captures/mcp/review/&lt;class&gt;/&lt;tag&gt;/.
/// Docs: docs/workflows/ship-review.md.
/// </summary>
public static class ShipReview
{
    public const string Root = "res://captures/mcp/review";
    private static readonly JsonSerializerOptions JsonOut = new() { WriteIndented = true, DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull };

    public static string ClassOf(Ship s) => s?.ModelPath is { Length: > 0 } p ? p.GetBaseDir().GetFile() : "";

    /// <summary>A live ship of this class (or whose name matches), or null.</summary>
    public static Ship Find(string q)
    {
        if (string.IsNullOrEmpty(q)) return null;
        var live = Ship.All.Where(GodotObject.IsInstanceValid).Where(s => !s.Sunk).ToList();
        if (int.TryParse(q, out int i) && i >= 0 && i < live.Count) return live[i];
        string cls = q.StartsWith("res://") ? q.GetBaseDir().GetFile() : q;
        return live.FirstOrDefault(s => ClassOf(s).Equals(cls, StringComparison.OrdinalIgnoreCase))
            ?? live.FirstOrDefault(s => s.Name.ToString().Equals(q, StringComparison.OrdinalIgnoreCase)
                                     || s.DisplayName.Equals(q, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Spawns a stopped ship of the class in open water, clear of land, for classes not in the sandbox.</summary>
    public static Ship Spawn(Node parent, ReviewClass c, Ocean ocean, TerrainWorld islands, Vector3 near)
    {
        float clear = Mathf.Max(c.Length, 120f) * 2f;
        Ship s = string.IsNullOrEmpty(c.Planing) ? new Ship() : new global::NavalWargame.Ships.Planing.PlaningCraft { PlaningPath = c.Planing };
        s.Name = $"Review_{c.Class}";
        s.ModelPath = c.Model;
        s.Position = OpenWater(near, clear);
        s.HeadingDeg = 0f; s.Speed = 0f; s.TargetSpeed = 0f;
        s.Ocean = ocean; s.Islands = islands;
        s.HullClassPath = "res://ships/hulls/placeholder_warship/placeholder_warship_hull.tres";
        s.MobilityPath = "res://ships/mobility/placeholder_warship_mobility.tres";
        if (c.Length > 0f) s.Length = c.Length;
        if (c.Beam > 0f) s.Beam = c.Beam;
        if (c.Draft > 0f) s.Draft = c.Draft;
        if (c.Metal == "Aluminium") s.Metal = Weapons.Damage.HullMetal.Aluminium;
        parent.AddChild(s);
        if (s.Length <= 0f || c.Length <= 0f)
        {
            var b = Bounds(s);
            s.Length = b.len; s.Beam = b.beam;
        }
        GD.Print($"ShipReview: spawned {c.Class} at {s.GlobalPosition}");
        return s;
    }

    /// <summary>Stops the other ships near `s` and moves `s` to open water clear of all of them (wake trail dropped).
    /// Returns true when it moved the ship.</summary>
    public static bool Isolate(Ship s, float stopWithin = 3000f, float keepAway = 2500f)
    {
        var others = Ship.All.Where(GodotObject.IsInstanceValid).Where(o => o != s && !o.Sunk).ToList();
        Vector3 at = s.GlobalPosition;
        foreach (var o in others.Where(o => o.GlobalPosition.DistanceTo(at) < stopWithin))
        {
            o.ClearOrders();
            o.Speed = o.TargetSpeed = 0f;
        }
        if (others.All(o => o.GlobalPosition.DistanceTo(at) >= keepAway)) return false;
        float clear = Mathf.Max(s.Length, 120f) * 2f;
        for (float r = keepAway; r <= 15000f; r += 500f)
            for (int k = 0; k < 16; k++)
            {
                float a = k * Mathf.Tau / 16f;
                Vector3 p = OpenWater(at + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * r, clear);
                if (others.Any(o => o.GlobalPosition.DistanceTo(p) < keepAway)) continue;
                s.GlobalPosition = p;
                s.Trail.Clear();
                GD.Print($"ShipReview: moved {s.Name} {at.DistanceTo(p):0} m to clear water at {p}");
                return true;
            }
        return false;
    }

    /// <summary>Nearest point (rings of 600 m around `near`) with no land within `clear` metres.</summary>
    public static Vector3 OpenWater(Vector3 near, float clear)
    {
        bool Wet(Vector2 p)
        {
            for (int k = 0; k < 12; k++)
            {
                float a = k * Mathf.Tau / 12f;
                if (TerrainWorld.SampleGroundHeight(p + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * clear) > -6f) return false;
            }
            return TerrainWorld.SampleGroundHeight(p) < -6f;
        }
        var c = new Vector2(near.X, near.Z);
        for (float r = 0f; r <= 12000f; r += 600f)
            for (int k = 0; k < (r == 0f ? 1 : 16); k++)
            {
                float a = k * Mathf.Tau / 16f;
                Vector2 p = c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
                if (Wet(p)) return new Vector3(p.X, 0f, p.Y);
            }
        return near with { Y = 0f };
    }

    /// <summary>Model size in the ship's frame: length, beam, top (m above the waterline), bottom, and the centre ahead of the origin.</summary>
    public static (float len, float beam, float top, float bottom, float mid) Bounds(Ship s)
    {
        var model = s.Rig?.Model;
        if (model == null) return (s.Length, s.Beam, 12f, -s.Draft, 0f);
        Transform3D inv = s.GlobalTransform.AffineInverse();
        Aabb? box = null;
        foreach (var mi in Descendants(model).OfType<MeshInstance3D>())
        {
            if (mi.Mesh == null || mi.Name.ToString().EndsWith("_Far")) continue;
            Aabb a = inv * mi.GlobalTransform * mi.GetAabb();
            box = box is Aabb b ? b.Merge(a) : a;
        }
        if (box is not Aabb bb || bb.Size.Z < 1f) return (s.Length, s.Beam, 12f, -s.Draft, 0f);
        // ship frame: forward = -Z, starboard = +X
        return (bb.Size.Z, bb.Size.X, bb.End.Y, bb.Position.Y, -(bb.Position.Z + bb.Size.Z * 0.5f));
    }

    /// <summary>The fixed set every ship gets, scaled to its size (RTS and far distances are fixed so ships compare).</summary>
    public static List<ReviewShot> StandardShots(Ship s, float farLod)
    {
        var (len, beam, top, _, mid) = Bounds(s);
        float L = Mathf.Max(len, 20f), H = Mathf.Max(top, 3f);
        float up = H * 0.3f;
        ReviewShot S(string n, float b, float d, float? p, float a = 0f, float u = float.NaN, float st = 0f, string note = null) =>
            new() { Name = n, Set = "standard", Bearing = b, Distance = d, Pitch = p, Offset = new[] { mid + a, float.IsNaN(u) ? up : u, st }, Note = note };
        float closeD = Mathf.Max(L * 0.3f, 14f);
        return new List<ReviewShot>
        {
            S("01_bow_quarter_port", 315f, L * 1.15f, -12f),
            S("02_beam_port", 270f, L * 0.95f, -5f),
            S("03_stern_quarter_port", 225f, L * 1.15f, -15f),
            S("04_bow_quarter_stbd", 45f, L * 1.15f, -12f),
            S("05_beam_stbd", 90f, L * 0.95f, -5f),
            S("06_stern_quarter_stbd", 135f, L * 1.15f, -15f),
            S("07_bow", 0f, L * 0.75f, -10f),
            S("08_stern", 180f, L * 0.75f, -14f),
            S("09_top", 90f, L * 0.85f, -88f, note: "plan view from above the starboard side, bow to the right"),
            S("10_close_fwd", 300f, closeD, -24f, L * 0.3f, H * 0.55f, note: "close quarters, forward third"),
            S("11_close_mid", 60f, closeD, -24f, 0f, H * 0.6f, note: "close quarters, midships"),
            S("12_close_aft", 220f, closeD, -24f, -L * 0.32f, H * 0.5f, note: "close quarters, aft third"),
            S("13_waterline_stbd", 90f, L * 0.55f, -2f, 0f, 0.5f, note: "eye just above the water: waterline, boot top, turquoise shards"),
            S("14_waterline_bow", 330f, Mathf.Max(L * 0.4f, 12f), -3f, L * 0.35f, 0.5f, note: "bow at the waterline"),
            S("15_showthrough", 75f, Mathf.Max(L * 0.35f, 14f), -50f, L * 0.1f, 0f, beam * 0.5f, note: "looking down past the side: hull showing through the water surface"),
            S("16_rts300", 40f, 320f, null, note: "RTS height, game pitch"),
            S("17_rts600", 110f, 600f, null),
            S("18_far", 40f, Mathf.Max(1800f, farLod + 400f), null, note: "past the far LOD switch"),
        };
    }

    /// <summary>One shot per deploy group (fully open, framed on its moving parts) and one with every mount trained.</summary>
    public static List<ReviewShot> RigShots(Ship s)
    {
        var list = new List<ReviewShot>();
        var rig = s.Rig;
        if (rig == null) return list;
        var (len, _, top, _, _) = Bounds(s);
        Transform3D inv = s.GlobalTransform.AffineInverse();
        foreach (string g in rig.DeployGroups.OrderBy(x => x).Take(16))
        {
            var nodes = rig.DeployGroupNodes(g).ToList();
            if (nodes.Count == 0) continue;
            Aabb? box = null;
            foreach (var n in nodes)
            {
                Vector3 p = inv * n.GlobalPosition;
                var a = new Aabb(p, Vector3.Zero);
                box = box is Aabb b ? b.Expand(p) : a;
            }
            Aabb bb = box.Value;
            Vector3 c = bb.GetCenter();                   // ship frame: -Z ahead, +X starboard
            float ahead = -c.Z, stbd = c.X;
            float size = Mathf.Max(bb.Size.Length(), 4f);
            // stand off on the side the parts are on; on the centreline, look from the nearer end
            float bearing = Mathf.Abs(stbd) > 1.5f
                ? (stbd > 0f ? 90f : 270f) + (stbd > 0f ? -1f : 1f) * (ahead > 0f ? 25f : -25f)
                : (ahead > 0f ? 20f : 165f);
            list.Add(new ReviewShot
            {
                Name = $"{Safe(g)}_open", Set = "rig", Bearing = bearing, Distance = Mathf.Clamp(Mathf.Max(size * 3.5f, len * 0.22f), Mathf.Min(16f, len * 0.6f), Mathf.Max(16f, len * 0.6f)),   // sr1: 2.5x size cut doors off
                Pitch = -28f, Offset = new[] { ahead, c.Y, stbd }, Deploy = new() { [g] = 1f }, Note = $"deploy group {g} at 1",
            });
        }
        if (rig.Mounts.Count > 0)
            list.Add(new ReviewShot
            {
                Name = "mounts_trained", Set = "rig", Bearing = 60f, Distance = Mathf.Max(len * 0.5f, 30f), Pitch = -30f,   // sr1: 0.9 L too far to read the mounts
                Offset = new[] { 0f, top * 0.3f, 0f }, AllMounts = new[] { 0.12f, 0.45f }, Note = "every mount trained 43 deg, elevated 45%",
            });
        return list;
    }

    public static (Vector3 focus, float yaw) Pose(Ship s, ReviewShot sh)
    {
        Vector3 f = Flat(s.Forward), r = f.Cross(Vector3.Up).Normalized();
        // follow the hull's heave: in a big swell a small craft rides metres above/below Y 0 and the close shots missed it (tb3)
        Vector3 origin = s.GlobalPosition with { Y = s.Rig?.Model is Node3D hull ? hull.GlobalPosition.Y : 0f };
        if (!string.IsNullOrEmpty(sh.At) && s.Rig?.Model?.FindChild(sh.At, true, false) is Node3D n) origin = n.GlobalPosition;
        float[] o = sh.Offset ?? new float[3];
        Vector3 focus = origin + f * o.ElementAtOrDefault(0) + Vector3.Up * o.ElementAtOrDefault(1) + r * o.ElementAtOrDefault(2);
        float b = Mathf.DegToRad(sh.Bearing);
        Vector3 d = f * Mathf.Cos(b) + r * Mathf.Sin(b);
        return (focus, Mathf.RadToDeg(Mathf.Atan2(d.X, d.Z)));
    }

    /// <summary>Takes the review. `host` is any node in the tree (used to wait for frames).</summary>
    public static async Task<ReviewResult> Run(Node host, RtsCamera rts, Ship s, ReviewClass spec, ReviewOptions o)
    {
        string cls = spec?.Class is { Length: > 0 } sc ? sc : ClassOf(s);
        string dirRes = $"{Root}/{Safe(cls)}/{Safe(o.Tag)}";
        string dir = ProjectSettings.GlobalizePath(dirRes);
        DirAccess.MakeDirRecursiveAbsolute(dir);
        var tree = host.GetTree();
        async Task Frames(int n) { for (int i = 0; i < n; i++) await host.ToSignal(tree, SceneTree.SignalName.ProcessFrame); }

        // hold the ship still (or at the asked speed) so every class is seen the same way
        s.ClearOrders();
        s.Speed = s.TargetSpeed = o.SpeedKn * Mobility.MobilitySettings.Knot;
        if (o.Isolate && Isolate(s))
            await Frames(240);   // ~4 s: water, foam and wake settle
        var rig = s.Rig;
        float farLod = rig?.FarDistance ?? 1400f;

        var shots = new List<ReviewShot>();
        bool Want(string set) => o.Sets == null || o.Sets.Count == 0 || o.Sets.Contains(set);
        if (Want("standard")) shots.AddRange(StandardShots(s, farLod));
        if (spec != null)
            foreach (var sh in spec.Shots)
                if (Want(sh.Set ?? "detail") || (sh.Ref != null && Want("ref"))) shots.Add(sh);
        if (Want("rig")) shots.AddRange(RigShots(s));
        if (o.Only is { Length: > 0 })
            shots = shots.Where(x => o.Only.Any(k => x.Name.Contains(k, StringComparison.OrdinalIgnoreCase) || (x.Set ?? "") == k)).ToList();

        var hidden = new List<CanvasLayer>();
        foreach (var cl in Descendants(tree.Root).OfType<CanvasLayer>())
            if (cl.Visible) { cl.Visible = false; hidden.Add(cl); }
        bool holdY = rts.HoldFocusY;
        float fov0 = rts.Camera.Fov;
        rts.HoldFocusY = true;
        await Frames(10);

        var outShots = new JsonArray();
        var thumbs = new List<Image>();
        var pairs = new List<(Image refImg, Image game)>();
        ulong t0 = Time.GetTicksMsec();
        foreach (var sh in shots)
        {
            if (sh.ChangesRig && rig != null)
            {
                if (sh.Deploy != null) foreach (var kv in sh.Deploy) rig.SetDeploy(kv.Key, kv.Value, true);
                if (sh.AllMounts is { Length: >= 2 } am) foreach (var m in rig.Mounts.Keys.ToList()) rig.SetMount(m, am[0], am[1], true);
                if (sh.Mounts != null) foreach (var kv in sh.Mounts) if (kv.Value is { Length: >= 2 } v) rig.SetMount(kv.Key, v[0], v[1], true);
                if (sh.Doors is float dv) rig.SetDeploy(dv, true);
            }
            var (focus, yaw) = Pose(s, sh);
            rts.Camera.Fov = sh.Fov ?? fov0;
            rts.SetView(focus, yaw, sh.Distance, sh.Pitch ?? float.NaN);
            await Frames(o.WaitFrames + (sh.ChangesRig ? 4 : 0));
            Image img = host.GetViewport().GetTexture().GetImage();
            string file = $"{(sh.Set ?? "detail")}_{Safe(sh.Name)}";
            var entry = new JsonObject
            {
                ["name"] = sh.Name, ["set"] = sh.Set,
                ["pose"] = JsonSerializer.SerializeToNode(sh, JsonOut),
            };
            if (sh.Note != null) entry["note"] = sh.Note;
            if (img == null || img.IsEmpty())
                entry["error"] = "empty viewport image (headless run?)";
            else
            {
                img.Convert(Image.Format.Rgb8);
                string path = $"{dir}/{file}.{(o.Png ? "png" : "jpg")}";
                if (o.Png) img.SavePng(path); else img.SaveJpg(path, 0.92f);
                entry["file"] = path;
                thumbs.Add(img);
                if (!string.IsNullOrEmpty(sh.Ref) && LoadRef(sh.Ref) is Image refImg)
                {
                    string side = $"{dir}/{file}_side.jpg", over = $"{dir}/{file}_overlay.jpg";
                    SideBySide(refImg, img, 720).SaveJpg(side, 0.9f);
                    Overlay(refImg, img).SaveJpg(over, 0.9f);
                    entry["side_by_side"] = side;
                    entry["overlay"] = over;
                    pairs.Add((refImg, img));
                }
                else if (!string.IsNullOrEmpty(sh.Ref)) entry["ref_error"] = $"could not load {sh.Ref}";
            }
            outShots.Add(entry);
            GD.Print($"review: {file}");
            if (sh.ChangesRig && rig != null)
            {
                if (sh.Deploy != null) foreach (var kv in sh.Deploy) rig.SetDeploy(kv.Key, 0f, true);
                if (sh.AllMounts != null || sh.Mounts != null) foreach (var m in rig.Mounts.Keys.ToList()) rig.SetMount(m, 0f, 0f, true);
                if (sh.Doors != null) rig.SetDeploy(0f, true);
            }
        }
        rts.Camera.Fov = fov0;
        rts.HoldFocusY = holdY;
        foreach (var cl in hidden) if (GodotObject.IsInstanceValid(cl)) cl.Visible = true;

        var b = Bounds(s);
        var res = new ReviewResult();
        var summary = new JsonObject
        {
            ["class"] = cls, ["ship"] = s.DisplayName, ["model"] = s.ModelPath, ["tag"] = o.Tag, ["folder"] = dir,
            ["shots_taken"] = thumbs.Count, ["seconds"] = Math.Round((Time.GetTicksMsec() - t0) / 1000.0, 1),
            ["bounds"] = new JsonObject { ["length"] = Math.Round(b.len, 1), ["beam"] = Math.Round(b.beam, 1), ["top"] = Math.Round(b.top, 1), ["bottom"] = Math.Round(b.bottom, 1) },
            ["deploy_groups"] = new JsonArray((rig?.DeployGroups ?? Enumerable.Empty<string>()).Select(g => (JsonNode)g).ToArray()),
            ["mounts"] = new JsonArray((rig?.Mounts.Keys ?? Enumerable.Empty<string>()).Select(g => (JsonNode)g).ToArray()),
            ["shots"] = outShots,
        };
        if (o.Sheet && thumbs.Count > 0)
        {
            Image sheet = Sheet(thumbs);
            sheet.SaveJpg($"{dir}/sheet.jpg", 0.85f);
            res.SheetJpeg = sheet.SaveJpgToBuffer(0.8f);
            summary["sheet"] = $"{dir}/sheet.jpg";
            summary["sheet_order"] = "row by row, in the order of `shots` (entries with a file)";
        }
        if (o.Sheet && pairs.Count > 0)
        {
            Image rs = RefSheet(pairs);
            rs.SaveJpg($"{dir}/sheet_refs.jpg", 0.85f);
            res.RefSheetJpeg = rs.SaveJpgToBuffer(0.8f);
            summary["sheet_refs"] = $"{dir}/sheet_refs.jpg";
            summary["sheet_refs_order"] = "pairs (reference | game), two per row, in the order of the ref shots";
        }
        using (var fa = FileAccess.Open($"{dir}/index.json", FileAccess.ModeFlags.Write))
            fa?.StoreString(summary.ToJsonString(JsonOut));
        res.Summary = summary;
        GD.Print($"review: {thumbs.Count} shots of {cls} in {summary["seconds"]} s -> {dir}");
        return res;
    }

    // ---- images ----------------------------------------------------------------------------------------------

    private static Image LoadRef(string path)
    {
        string abs = path.StartsWith("res://") || path.StartsWith("user://") ? ProjectSettings.GlobalizePath(path) : path;
        if (!System.IO.File.Exists(abs)) return null;
        var img = new Image();
        if (img.Load(abs) != Error.Ok) return null;
        img.Convert(Image.Format.Rgb8);
        return img;
    }

    /// <summary>Copy of `src` scaled to fit inside w x h, centred on black.</summary>
    private static Image Fit(Image src, int w, int h)
    {
        float k = Mathf.Min((float)w / src.GetWidth(), (float)h / src.GetHeight());
        var c = (Image)src.Duplicate();
        c.Resize(Math.Max(1, (int)(src.GetWidth() * k)), Math.Max(1, (int)(src.GetHeight() * k)), Image.Interpolation.Bilinear);
        var o = Image.CreateEmpty(w, h, false, Image.Format.Rgb8);
        o.Fill(new Color(0.06f, 0.06f, 0.06f));
        o.BlitRect(c, new Rect2I(0, 0, c.GetWidth(), c.GetHeight()), new Vector2I((w - c.GetWidth()) / 2, (h - c.GetHeight()) / 2));
        return o;
    }

    /// <summary>Copy of `src` scaled to cover w x h and cropped to the centre.</summary>
    private static Image Cover(Image src, int w, int h)
    {
        float k = Mathf.Max((float)w / src.GetWidth(), (float)h / src.GetHeight());
        var c = (Image)src.Duplicate();
        c.Resize(Math.Max(w, (int)Mathf.Ceil(src.GetWidth() * k)), Math.Max(h, (int)Mathf.Ceil(src.GetHeight() * k)), Image.Interpolation.Bilinear);
        return c.GetRegion(new Rect2I((c.GetWidth() - w) / 2, (c.GetHeight() - h) / 2, w, h));
    }

    /// <summary>Reference left, game right, both at height h.</summary>
    public static Image SideBySide(Image refImg, Image game, int h)
    {
        int rw = (int)(refImg.GetWidth() * (float)h / refImg.GetHeight());
        int gw = (int)(game.GetWidth() * (float)h / game.GetHeight());
        var a = Fit(refImg, rw, h);
        var b = Fit(game, gw, h);
        var o = Image.CreateEmpty(rw + 8 + gw, h, false, Image.Format.Rgb8);
        o.Fill(Colors.Black);
        o.BlitRect(a, new Rect2I(0, 0, rw, h), Vector2I.Zero);
        o.BlitRect(b, new Rect2I(0, 0, gw, h), new Vector2I(rw + 8, 0));
        return o;
    }

    /// <summary>Game picture with the reference (scaled to cover the frame, centre crop) blended over it at 50%.</summary>
    public static Image Overlay(Image refImg, Image game)
    {
        int w = game.GetWidth(), h = game.GetHeight();
        byte[] g = game.GetData(), r = Cover(refImg, w, h).GetData();
        var o = new byte[g.Length];
        for (int i = 0; i < g.Length; i++) o[i] = (byte)((g[i] + r[i] + 1) >> 1);
        return Image.CreateFromData(w, h, false, Image.Format.Rgb8, o);
    }

    /// <summary>All shots as thumbnails, row by row, about 1920 px wide.</summary>
    public static Image Sheet(List<Image> imgs)
    {
        int cols = imgs.Count <= 9 ? 3 : imgs.Count <= 20 ? 4 : 5;
        int tw = 1920 / cols - 4, th = tw * 9 / 16;
        int rows = (imgs.Count + cols - 1) / cols;
        var o = Image.CreateEmpty(cols * (tw + 4), rows * (th + 4), false, Image.Format.Rgb8);
        o.Fill(Colors.Black);
        for (int i = 0; i < imgs.Count; i++)
        {
            var t = Fit(imgs[i], tw, th);
            o.BlitRect(t, new Rect2I(0, 0, tw, th), new Vector2I(i % cols * (tw + 4) + 2, i / cols * (th + 4) + 2));
        }
        return o;
    }

    /// <summary>Reference | game pairs, two pairs per row.</summary>
    public static Image RefSheet(List<(Image refImg, Image game)> pairs)
    {
        const int tw = 476, th = 268, cols = 2;
        int rows = (pairs.Count + cols - 1) / cols;
        var o = Image.CreateEmpty(cols * (2 * tw + 12), rows * (th + 4), false, Image.Format.Rgb8);
        o.Fill(Colors.Black);
        for (int i = 0; i < pairs.Count; i++)
        {
            int x = i % cols * (2 * tw + 12), y = i / cols * (th + 4) + 2;
            o.BlitRect(Fit(pairs[i].refImg, tw, th), new Rect2I(0, 0, tw, th), new Vector2I(x + 2, y));
            o.BlitRect(Fit(pairs[i].game, tw, th), new Rect2I(0, 0, tw, th), new Vector2I(x + tw + 6, y));
        }
        return o;
    }

    // ---- helpers ---------------------------------------------------------------------------------------------

    private static Vector3 Flat(Vector3 v) { v.Y = 0; return v.LengthSquared() < 1e-6f ? Vector3.Forward : v.Normalized(); }

    public static string Safe(string s)
    {
        var chars = (s ?? "").Select(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or '.' ? c : '_').ToArray();
        string r = new string(chars).Trim('.');
        return r.Length == 0 ? "x" : r.Length > 80 ? r[..80] : r;
    }

    private static IEnumerable<Node> Descendants(Node root)
    {
        var st = new Stack<Node>();
        st.Push(root);
        while (st.Count > 0)
        {
            var n = st.Pop();
            yield return n;
            foreach (Node c in n.GetChildren()) st.Push(c);
        }
    }
}
