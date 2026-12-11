using Godot;
#if TOOLS
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using NavalWargame.Dev.Tuning;
using NavalWargame.Ships;
using NavalWargame.World;
using NavalWargame.CameraRig;
#endif

namespace NavalWargame.Dev.Mcp;

/// <summary>
/// Developer-only "eyes and hands" for Claude Code (autoload). Lets the GameMcp bridge (tools/GameMcp, started by Claude
/// Code from .mcp.json) look at and drive the running game: screenshots, RTS camera, ships, node values, live Tuning
/// settings, frame times, keys, quit. Docs: docs/workflows/game-mcp.md.
///
/// Safety: compiled only into editor builds (TOOLS), so exported games have none of it; at run time it also needs the
/// editor binary and the NW_DEVMCP_PORT + NW_DEVMCP_TOKEN environment variables, which only the bridge sets when it
/// launches the game. It listens on 127.0.0.1 only, one JSON line per connection, and every request must carry the
/// launch's random token. Tuning changes are live only; nothing is ever saved to the .tres files.
/// </summary>
public partial class DevMcpServer : Node
{
#if TOOLS
    private const int MaxRequestBytes = 1 << 20;
    private const int FrameRing = 1800;

    private sealed class Pending
    {
        public JsonObject Request;
        public TaskCompletionSource<JsonObject> Done = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private TcpListener _listener;
    private byte[] _token;
    private readonly ConcurrentQueue<Pending> _queue = new();
    private readonly double[] _frameMs = new double[FrameRing];
    private long _frames;
    private ulong _lastTicks;
    private ulong _startTicks;
    private List<TuningFile> _tuning;
    private bool _quitAfterReply;
    private Ship _follow;            // camera follows this ship (game_camera follow=true) until the next camera call
    private Vector3 _followOffset;   // focus minus ship position, world axes

    public static bool Active { get; private set; }

    public override void _Ready()
    {
        string port = System.Environment.GetEnvironmentVariable("NW_DEVMCP_PORT");
        string token = System.Environment.GetEnvironmentVariable("NW_DEVMCP_TOKEN");
        if (!OS.HasFeature("editor") || string.IsNullOrEmpty(port) || string.IsNullOrEmpty(token) || token.Length < 16
            || !int.TryParse(port, out int p) || p < 1024 || p > 65535)
        {
            QueueFree();
            return;
        }
        ProcessMode = ProcessModeEnum.Always;
        ProcessPriority = int.MinValue;   // first in the frame, so frame times are measured edge to edge
        _token = Encoding.UTF8.GetBytes(token);
        _startTicks = _lastTicks = Time.GetTicksUsec();
        try
        {
            _listener = new TcpListener(IPAddress.Loopback, p);
            _listener.Start();
        }
        catch (Exception e)
        {
            GD.PushError($"DevMcp: cannot listen on 127.0.0.1:{p}: {e.Message}");
            QueueFree();
            return;
        }
        Active = true;
        GD.Print($"DevMcp: listening on 127.0.0.1:{p}");
        _ = Task.Run(AcceptLoop);
    }

    public override void _ExitTree()
    {
        Active = false;
        try { _listener?.Stop(); } catch { }
    }

    public override void _Process(double delta)
    {
        ulong now = Time.GetTicksUsec();
        _frameMs[_frames % FrameRing] = (now - _lastTicks) / 1000.0;
        _frames++;
        _lastTicks = now;
        if (_follow != null)
        {
            if (!IsInstanceValid(_follow)) _follow = null;
            else if (FindRts() is RtsCamera rts) rts.Focus = _follow.GlobalPosition + _followOffset;   // before the rig's own _Process
        }
        if (_frames == 90) _tuning ??= TuningCatalog.Discover();   // scan the 290+ settings files during loading, not mid-test (~0.8 s)
                while (_queue.TryDequeue(out var job)) _ = Run(job);
    }

    // ---- network (background thread) -------------------------------------------------------------------------

    private async Task AcceptLoop()
    {
        while (true)
        {
            TcpClient c;
            try { c = await _listener.AcceptTcpClientAsync(); }
            catch { return; }   // listener stopped
            _ = Task.Run(() => Serve(c));
        }
    }

    private async Task Serve(TcpClient c)
    {
        using (c)
        {
            try
            {
                c.NoDelay = true;
                var s = c.GetStream();
                var buf = new MemoryStream();
                var tmp = new byte[8192];
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                while (true)
                {
                    int n = await s.ReadAsync(tmp, cts.Token);
                    if (n <= 0) break;
                    int nl = Array.IndexOf(tmp, (byte)'\n', 0, n);
                    buf.Write(tmp, 0, nl >= 0 ? nl : n);
                    if (nl >= 0) break;
                    if (buf.Length > MaxRequestBytes) return;
                }
                JsonObject req;
                try { req = JsonNode.Parse(buf.ToArray()) as JsonObject; }
                catch { return; }   // not ours (e.g. a browser poking the port): drop silently
                if (req == null || !TokenOk(req["token"]?.GetValue<string>())) return;
                var job = new Pending { Request = req };
                _queue.Enqueue(job);
                int limit = req["tool"]?.GetValue<string>() == "review" ? 170 : 60;   // a full ship review takes ~20-60 s
                var done = await Task.WhenAny(job.Done.Task, Task.Delay(TimeSpan.FromSeconds(limit)));
                JsonObject res = done == job.Done.Task ? job.Done.Task.Result : Err($"timed out in the game ({limit} s)");
                byte[] outBytes = Encoding.UTF8.GetBytes(res.ToJsonString() + "\n");
                await s.WriteAsync(outBytes);
                await s.FlushAsync();
            }
            catch (Exception e) { GD.PushWarning($"DevMcp: connection error: {e.Message}"); }
        }
    }

    private bool TokenOk(string t) =>
        t != null && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(t), _token);

    // ---- dispatch (main thread) ------------------------------------------------------------------------------

    private async Task Run(Pending job)
    {
        JsonObject res;
        string tool = job.Request["tool"]?.GetValue<string>() ?? "";
        var a = job.Request["args"] as JsonObject ?? new JsonObject();
        try
        {
            res = tool switch
            {
                "status" => Status(),
                "screenshot" => await Screenshot(a),
                "camera" => Camera(a),
                "ships" => Ships(),
                "tree" => TreeList(a),
                "get" => GetProps(a),
                "set" => SetProp(a),
                "rig" => Rig(a),
                "settings_find" => SettingsFind(a),
                "settings_set" => SettingsSet(a),
                "settings_revert" => SettingsRevert(a),
                "wait" => await Wait(a),
                "time_scale" => TimeScale(a),
                "key" => await Key(a),
                "review" => await Review(a),
                "quit" => Quit(),
                _ => Err($"unknown tool '{tool}'"),
            };
        }
        catch (Exception e) { res = Err($"{tool}: {e.GetType().Name}: {e.Message}"); }
        job.Done.TrySetResult(res);
        if (_quitAfterReply)
        {
            _quitAfterReply = false;
            await ToSignal(GetTree().CreateTimer(0.3, true, false, true), SceneTreeTimer.SignalName.Timeout);
            GameQuit.Request(GetTree());
        }
    }

    private static JsonObject Ok(JsonNode data) => new() { ["ok"] = true, ["data"] = data };
    private static JsonObject Err(string msg) => new() { ["ok"] = false, ["error"] = msg };

    // ---- tools -----------------------------------------------------------------------------------------------

    private JsonObject Status()
    {
        var vp = GetViewport();
        var cam = vp.GetCamera3D();
        var o = new JsonObject
        {
            ["scene"] = GetTree().CurrentScene?.SceneFilePath ?? "",
            ["uptime_s"] = Math.Round((Time.GetTicksUsec() - _startTicks) / 1e6, 1),
            ["frames"] = _frames,
            ["engine_fps"] = Engine.GetFramesPerSecond(),
            ["frame_ms_last_120"] = FrameStats(Math.Min(120, (int)Math.Min(_frames, FrameRing))),
            ["process_ms"] = Math.Round(Performance.GetMonitor(Performance.Monitor.TimeProcess) * 1000, 2),
            ["physics_ms"] = Math.Round(Performance.GetMonitor(Performance.Monitor.TimePhysicsProcess) * 1000, 2),
            ["draw_calls"] = Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame),
            ["objects_drawn"] = Performance.GetMonitor(Performance.Monitor.RenderTotalObjectsInFrame),
            ["primitives"] = Performance.GetMonitor(Performance.Monitor.RenderTotalPrimitivesInFrame),
            ["video_mem_mb"] = Math.Round(Performance.GetMonitor(Performance.Monitor.RenderVideoMemUsed) / 1048576.0, 1),
            ["nodes"] = Performance.GetMonitor(Performance.Monitor.ObjectNodeCount),
            ["time_scale"] = Engine.TimeScale,
            ["paused"] = GetTree().Paused,
            ["window"] = Arr((Vector2)DisplayServer.WindowGetSize()),
            ["viewport"] = Arr(vp.GetVisibleRect().Size),   // what screenshots capture (can differ from the window: stretch)
            ["ships"] = Ship.All.Count,
        };
        if (cam != null)
        {
            o["camera_position"] = Arr(cam.GlobalPosition);
            o["camera_forward"] = Arr(-cam.GlobalTransform.Basis.Z);
            o["camera_fov"] = cam.Fov;
        }
        var rts = FindRts();
        if (rts != null) o["rts_view"] = RtsView(rts);
        return Ok(o);
    }

    private JsonObject FrameStats(int n)
    {
        if (n <= 0) return new JsonObject { ["frames"] = 0 };
        var v = new double[n];
        for (int i = 0; i < n; i++) v[i] = _frameMs[(_frames - 1 - i + FrameRing * 4) % FrameRing];
        Array.Sort(v);
        double avg = v.Average();
        int worst1 = Math.Max(1, n / 100);
        return new JsonObject
        {
            ["frames"] = n,
            ["avg_ms"] = Math.Round(avg, 2),
            ["fps_avg"] = Math.Round(1000.0 / avg, 1),
            ["p50_ms"] = Math.Round(v[n / 2], 2),
            ["p95_ms"] = Math.Round(v[Math.Min(n - 1, (int)(n * 0.95))], 2),
            ["p99_ms"] = Math.Round(v[Math.Min(n - 1, (int)(n * 0.99))], 2),
            ["max_ms"] = Math.Round(v[n - 1], 2),
            ["fps_1pct_low"] = Math.Round(1000.0 / v.Skip(n - worst1).Average(), 1),
        };
    }

    private async Task<JsonObject> Screenshot(JsonObject a)
    {
        string name = Str(a, "name", "") is { Length: > 0 } nm ? nm : $"shot_{DateTime.Now:HHmmss}";
        string folder = Str(a, "folder", "");
        if (!SafeName(name)) return Err("name may use letters, digits, '.', '_' and '-' only (max 80)");
        if (folder.Length > 0 && !folder.Split('/', '\\').All(SafeName)) return Err("folder: letters, digits, '.', '_', '-' and '/' only");
        int waitFrames = Math.Clamp(Int(a, "wait_frames", 3), 1, 120);
        bool hideUi = Bool(a, "hide_ui", false);
        bool show = Bool(a, "show", true);
        int maxW = Math.Clamp(Int(a, "max_width", 1280), 320, 1920);

        var hidden = new List<CanvasLayer>();
        if (hideUi)
            foreach (var cl in AllNodes(GetTree().Root).OfType<CanvasLayer>())
                if (cl.Visible) { cl.Visible = false; hidden.Add(cl); }
        for (int i = 0; i < waitFrames; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        Image img = GetViewport().GetTexture().GetImage();
        foreach (var cl in hidden) if (IsInstanceValid(cl)) cl.Visible = true;
        if (img == null || img.IsEmpty()) return Err("viewport image is empty (headless run?)");

        string dir = "res://captures/mcp" + (folder.Length > 0 ? "/" + folder.Replace('\\', '/') : "");
        string abs = ProjectSettings.GlobalizePath(dir);
        DirAccess.MakeDirRecursiveAbsolute(abs);
        string file = Path.Combine(abs, name + ".png");
        var e = img.SavePng(file);
        if (e != Error.Ok) return Err($"save failed: {e}");
        var o = new JsonObject { ["file"] = file, ["size"] = Arr(new Vector2(img.GetWidth(), img.GetHeight())) };
        var res = Ok(o);
        if (show)
        {
            if (img.GetWidth() > maxW) img.Resize(maxW, Mathf.RoundToInt(img.GetHeight() * (float)maxW / img.GetWidth()), Image.Interpolation.Lanczos);
            img.Convert(Image.Format.Rgb8);
            res["image_jpeg_b64"] = Convert.ToBase64String(img.SaveJpgToBuffer(0.85f));
        }
        return res;
    }

    /// <summary>Sets the RTS camera (the game's own rig keeps control, so the view stays where it is put).</summary>
    private JsonObject Camera(JsonObject a)
    {
        var rts = FindRts();
        if (rts == null) return Err("no RtsCamera in the scene");
        if (a.Count == 0) return Ok(RtsView(rts));

        Vector3 focus = rts.Focus;
        float yawDeg = Mathf.RadToDeg(rts.Yaw), dist = rts.Distance, pitch = rts.PitchOverride;
        Ship ship = null;
        if (a["ship"] is JsonNode sn)
        {
            ship = FindShip(sn.GetValue<string>());
            if (ship == null) return Err($"no ship '{sn}' (see ships)");
            Vector3 f = Flat(ship.Forward), r = f.Cross(Vector3.Up).Normalized();
            Vector3 off = Vec3(a["offset"]) ?? Vector3.Zero;            // [ahead, up, starboard] metres in the ship's frame
            focus = ship.GlobalPosition + f * off.X + Vector3.Up * off.Y + r * off.Z;
            if (a["bearing"] != null)                                    // where the camera stands: 0 ahead, 90 starboard, 180 astern
            {
                float b = Mathf.DegToRad(a["bearing"].GetValue<float>());
                Vector3 d = f * Mathf.Cos(b) + r * Mathf.Sin(b);
                yawDeg = Mathf.RadToDeg(Mathf.Atan2(d.X, d.Z));
            }
        }
        if (Vec3(a["focus"]) is Vector3 fo) focus = fo;
        if (a["yaw"] != null) yawDeg = a["yaw"].GetValue<float>();
        if (a["distance"] != null) dist = a["distance"].GetValue<float>();
        if (a["pitch"] != null) pitch = a["pitch"].GetValue<float>();
        if (a["auto_pitch"]?.GetValue<bool>() == true) pitch = float.NaN;
        if (Vec3(a["from"]) is Vector3 from)                             // camera position: work out yaw, pitch, distance
        {
            Vector3 d = from - focus;
            dist = d.Length();
            if (dist < 0.1f) return Err("'from' is on the focus point");
            d /= dist;
            pitch = Mathf.RadToDeg(Mathf.Asin(-d.Y));
            yawDeg = Mathf.RadToDeg(Mathf.Atan2(d.X, d.Z));
        }
        dist = Mathf.Clamp(dist, 0.5f, rts.MaxDistance);
        if (a["fov"] != null) rts.Camera.Fov = Mathf.Clamp(a["fov"].GetValue<float>(), 5f, 120f);
        rts.HoldFocusY = Bool(a, "hold_height", true);
        rts.SetView(focus, yawDeg, dist, pitch);
        _follow = ship != null && Bool(a, "follow", false) ? ship : null;
        _followOffset = _follow != null ? focus - ship.GlobalPosition : Vector3.Zero;
        var view = RtsView(rts);
        if (_follow != null) view["following"] = ship.Name.ToString();
        return Ok(view);
    }

    private JsonObject Ships()
    {
        var arr = new JsonArray();
        foreach (var s in Ship.All.Where(IsInstanceValid))
        {
            var o = new JsonObject
            {
                ["name"] = s.Name.ToString(),
                ["display_name"] = s.DisplayName,
                ["path"] = s.GetPath().ToString(),
                ["model"] = s.ModelPath,
                ["side"] = s.Side,
                ["position"] = Arr(s.GlobalPosition),
                ["heading_deg"] = Math.Round(s.HeadingDeg, 1),
                ["speed_kn"] = Math.Round(s.Speed / NavalWargame.Ships.Mobility.MobilitySettings.Knot, 1),
                ["length_m"] = s.Length,
                ["sunk"] = s.Sunk,
            };
            if (s.Rig != null) o["deploy_groups"] = new JsonArray(s.Rig.DeployGroups.Select(g => (JsonNode)g).ToArray());
            arr.Add(o);
        }
        return Ok(arr);
    }

    private JsonObject TreeList(JsonObject a)
    {
        Node root = Resolve(Str(a, "path", "/root"));
        if (root == null) return Err("node not found");
        int depth = Math.Clamp(Int(a, "depth", 2), 0, 8), max = Math.Clamp(Int(a, "max", 200), 1, 2000);
        string type = Str(a, "type", "");
        var lines = new List<string>();
        void Walk(Node n, int d)
        {
            if (lines.Count >= max) return;
            if (type == "" || n.GetClass() == type || n.GetType().Name == type)
                lines.Add($"{new string(' ', d * 2)}{n.Name} ({n.GetType().Name}){(n is Node3D n3 ? " " + Fmt(n3.GlobalPosition) : "")}");
            if (d < depth) foreach (Node c in n.GetChildren()) Walk(c, d + 1);
        }
        Walk(root, 0);
        if (lines.Count >= max) lines.Add($"... (stopped at {max})");
        return Ok(new JsonObject { ["path"] = root.GetPath().ToString(), ["tree"] = string.Join("\n", lines) });
    }

    private JsonObject GetProps(JsonObject a)
    {
        Node n = Resolve(Str(a, "path", ""));
        if (n == null) return Err("node not found");
        var o = new JsonObject { ["path"] = n.GetPath().ToString(), ["type"] = n.GetType().Name };
        var props = (a["props"] as JsonArray)?.Select(x => x.GetValue<string>()).ToList();
        if (props == null || props.Count == 0)
        {
            // No list: the script's own exported/public values plus position.
            var names = n.GetPropertyList()
                .Where(p => ((PropertyUsageFlags)p["usage"].AsInt32()).HasFlag(PropertyUsageFlags.ScriptVariable))
                .Select(p => p["name"].AsString()).Take(80).ToList();
            if (n is Node3D) names.InsertRange(0, new[] { "global_position", "global_rotation_degrees", "visible" });
            props = names;
        }
        var vals = new JsonObject();
        foreach (string p in props) vals[p] = ToJson(ReadProp(n, p));
        o["values"] = vals;
        return Ok(o);
    }

    private JsonObject SetProp(JsonObject a)
    {
        Node n = Resolve(Str(a, "path", ""));
        if (n == null) return Err("node not found");
        string prop = Str(a, "prop", "");
        Variant cur = ReadProp(n, prop);
        if (cur.VariantType == Variant.Type.Nil) return Err($"'{prop}' not found on {n.GetType().Name}");
        Variant v = FromJson(a["value"], cur);
        n.Set(prop, v);
        return Ok(new JsonObject { ["old"] = ToJson(cur), ["new"] = ToJson(ReadProp(n, prop)) });
    }

    private JsonObject Rig(JsonObject a)
    {
        Ship s = FindShip(Str(a, "ship", ""));
        if (s?.Rig == null) return Err("ship not found or it has no rig");
        string group = Str(a, "group", "");
        if (group == "" || a["value"] == null)
            return Ok(new JsonObject { ["groups"] = new JsonArray(s.Rig.DeployGroups.Select(g => (JsonNode)g).ToArray()) });
        if (!s.Rig.DeployGroups.Contains(group)) return Err($"no deploy group '{group}'");
        s.Rig.SetDeploy(group, Mathf.Clamp(a["value"].GetValue<float>(), 0f, 1f), Bool(a, "instant", false));
        return Ok(new JsonObject { ["ship"] = s.Name.ToString(), ["group"] = group, ["value"] = a["value"].GetValue<float>() });
    }

    private List<TuningFile> Tuning() => _tuning ??= TuningCatalog.Discover();

    private JsonObject SettingsFind(JsonObject a)
    {
        string q = Str(a, "query", "");
        string file = Str(a, "file", "");
        int max = Math.Clamp(Int(a, "max", 60), 1, 400);
        var arr = new JsonArray();
        foreach (var f in Tuning())
        {
            if (file != "" && !FileMatch(f, file)) continue;
            foreach (var fl in f.Fields.Where(x => file != "" && q == "" || x.Matches(q)))
            {
                if (arr.Count >= max) break;
                var o = new JsonObject
                {
                    ["file"] = f.Path, ["field"] = fl.Name, ["label"] = fl.Label, ["value"] = ToJson(fl.Value),
                    ["unit"] = fl.Unit, ["saved"] = ToJson(fl.Saved),
                };
                if (fl.HasRange) o["range"] = new JsonArray(fl.Min, fl.Max, fl.Step);
                if (fl.EnumNames.Length > 0) o["choices"] = new JsonArray(fl.EnumNames.Select(x => (JsonNode)x).ToArray());
                arr.Add(o);
            }
        }
        return Ok(new JsonObject { ["files"] = Tuning().Count, ["matches"] = arr });
    }

    private JsonObject SettingsSet(JsonObject a)
    {
        string file = Str(a, "file", ""), field = Str(a, "field", "");
        var f = Tuning().Where(x => FileMatch(x, file)).ToList();
        if (f.Count != 1) return Err(f.Count == 0 ? $"no settings file '{file}'" : $"'{file}' matches {f.Count} files; use the res:// path");
        var fl = f[0].Fields.FirstOrDefault(x => x.Name == field || x.Label.Equals(field, StringComparison.OrdinalIgnoreCase));
        if (fl == null) return Err($"no field '{field}' in {f[0].Path}");
        Variant old = fl.Value;
        fl.Value = FromJson(a["value"], old);
        return Ok(new JsonObject { ["file"] = f[0].Path, ["field"] = fl.Name, ["old"] = ToJson(old), ["new"] = ToJson(fl.Value), ["saved_to_file"] = false });
    }

    private JsonObject SettingsRevert(JsonObject a)
    {
        string file = Str(a, "file", "");
        int n = 0;
        foreach (var f in Tuning().Where(x => file == "" || FileMatch(x, file)))
        {
            n += f.UnsavedCount;
            f.RevertToSaved();
        }
        return Ok(new JsonObject { ["reverted_fields"] = n });
    }

    private static bool FileMatch(TuningFile f, string q) =>
        f.Path.Equals(q, StringComparison.OrdinalIgnoreCase) || f.Title.Equals(q, StringComparison.OrdinalIgnoreCase)
        || f.Path.GetFile().GetBaseName().Equals(q, StringComparison.OrdinalIgnoreCase);

    /// <summary>Lets the game run (time keeps going) and reports the frame times over that window.</summary>
    private async Task<JsonObject> Wait(JsonObject a)
    {
        double s = Math.Clamp(a["seconds"]?.GetValue<double>() ?? 1.0, 0.05, 30.0);
        long f0 = _frames;
        await ToSignal(GetTree().CreateTimer(s, true, false, true), SceneTreeTimer.SignalName.Timeout);
        int n = (int)Math.Min(_frames - f0, FrameRing);
        return Ok(new JsonObject { ["waited_s"] = s, ["frame_ms"] = FrameStats(n) });
    }

    private JsonObject TimeScale(JsonObject a)
    {
        double old = Engine.TimeScale;
        if (a["value"] != null) Engine.TimeScale = Math.Clamp(a["value"].GetValue<double>(), 0.05, 4.0);   // never 0: game time keeps going
        return Ok(new JsonObject { ["old"] = old, ["new"] = Engine.TimeScale });
    }

    private async Task<JsonObject> Key(JsonObject a)
    {
        string k = Str(a, "key", "");
        Godot.Key code = OS.FindKeycodeFromString(k);
        if (code == Godot.Key.None) return Err($"unknown key '{k}' (Godot names: M, F1, Space, Escape, Up ...)");
        var ev = new InputEventKey
        {
            Keycode = code, PhysicalKeycode = code, Pressed = true,
            ShiftPressed = Bool(a, "shift", false), CtrlPressed = Bool(a, "ctrl", false), AltPressed = Bool(a, "alt", false),
        };
        Input.ParseInputEvent(ev);
        int hold = Math.Clamp(Int(a, "hold_ms", 60), 0, 5000);
        await ToSignal(GetTree().CreateTimer(hold / 1000.0, true, false, true), SceneTreeTimer.SignalName.Timeout);
        var up = (InputEventKey)ev.Duplicate();
        up.Pressed = false;
        Input.ParseInputEvent(up);
        return Ok(new JsonObject { ["key"] = OS.GetKeycodeString(code), ["held_ms"] = hold });
    }

    /// <summary>Standard ship review (ships/review/ShipReview.cs): the fixed shot set, the class's reference and detail
    /// shots, rig shots; returns the contact sheet (and the reference sheet) as pictures.</summary>
    private async Task<JsonObject> Review(JsonObject a)
    {
        string q = Str(a, "ship", "");
        if (q == "")
        {
            var classes = new JsonArray();
            foreach (string c in NavalWargame.Ships.Review.ReviewClass.All())
            {
                var rc = NavalWargame.Ships.Review.ReviewClass.Load(c);
                classes.Add(new JsonObject
                {
                    ["class"] = c, ["name"] = rc?.Name, ["shots"] = rc?.Shots.Count ?? 0,
                    ["sandbox_flag"] = rc?.SandboxFlag, ["in_scene"] = NavalWargame.Ships.Review.ShipReview.Find(c) != null,
                });
            }
            return Ok(new JsonObject { ["classes"] = classes, ["hint"] = "pass ship = a class, a res:// model path, or a ship name from game_ships" });
        }
        string tag = Str(a, "tag", "r1");
        if (!SafeName(tag)) return Err("tag: letters, digits, '.', '_' and '-' only");
        var spec = NavalWargame.Ships.Review.ReviewClass.Resolve(q);
        Ship s = NavalWargame.Ships.Review.ShipReview.Find(q);
        if (s == null && spec == null) return Err($"no ship or class '{q}' (call with no ship for the list)");
        if (s == null)
        {
            Ship any = Ship.All.FirstOrDefault(IsInstanceValid);
            Node parent = any?.GetParent() ?? GetTree().CurrentScene;
            s = NavalWargame.Ships.Review.ShipReview.Spawn(parent, spec, any?.Ocean, any?.Islands, any?.GlobalPosition ?? Vector3.Zero);
            for (int i = 0; i < 30; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        else if (spec == null) spec = NavalWargame.Ships.Review.ReviewClass.Load(NavalWargame.Ships.Review.ShipReview.ClassOf(s));
        var rts = FindRts();
        if (rts == null) return Err("no RtsCamera in the scene");
        _follow = null;
        var o = new NavalWargame.Ships.Review.ReviewOptions
        {
            Tag = tag,
            Sets = NavalWargame.Ships.Review.ReviewOptions.ParseSets(Str(a, "sets", "")),
            Only = (a["only"] as JsonArray)?.Select(x => x.GetValue<string>()).ToArray(),
            WaitFrames = Math.Clamp(Int(a, "wait_frames", 10), 2, 60),
            Png = Bool(a, "png", false),
            SpeedKn = (float)(a["speed_kn"]?.GetValue<double>() ?? 0.0),
            Sheet = true,
        };
        var r = await NavalWargame.Ships.Review.ShipReview.Run(this, rts, s, spec, o);
        // Claude gets a short list (name: file name); the full poses are in the folder's index.json
        var brief = (JsonObject)r.Summary.DeepClone();
        var list = new JsonArray();
        foreach (var e in r.Summary["shots"].AsArray().OfType<JsonObject>())
            list.Add($"{e["set"]}/{e["name"]}: " + (e["file"] is JsonNode f ? System.IO.Path.GetFileName(f.GetValue<string>()) : e["error"]?.GetValue<string>())
                     + (e["side_by_side"] != null ? " (+ _side, _overlay)" : "") + (e["ref_error"] is JsonNode re ? $" [{re.GetValue<string>()}]" : ""));
        brief["shots"] = list;
        brief["index"] = r.Summary["folder"].GetValue<string>() + "/index.json";
        var res = Ok(brief);
        bool show = Bool(a, "show", true);
        if (show && r.SheetJpeg != null) res["image_jpeg_b64"] = Convert.ToBase64String(r.SheetJpeg);
        if (show && r.RefSheetJpeg != null) res["images_jpeg_b64"] = new JsonArray(Convert.ToBase64String(r.RefSheetJpeg));
        return res;
    }

    private JsonObject Quit()
    {
        _quitAfterReply = true;
        return Ok(new JsonObject { ["quitting"] = true });
    }

    // ---- helpers ---------------------------------------------------------------------------------------------

    private RtsCamera _rts;
    private RtsCamera FindRts()
    {
        if (_rts == null || !IsInstanceValid(_rts) || !_rts.IsInsideTree()) _rts = AllNodes(GetTree().Root).OfType<RtsCamera>().FirstOrDefault();
        return _rts;
    }

    private static JsonObject RtsView(RtsCamera r) => new()
    {
        ["focus"] = Arr(r.Focus),
        ["yaw"] = Math.Round(Mathf.RadToDeg(r.Yaw), 2),
        ["distance"] = Math.Round(r.Distance, 2),
        ["pitch"] = float.IsNaN(r.PitchOverride) ? $"auto ({r.PitchFor(r.Distance):0.0})" : Math.Round(r.PitchOverride, 2),
        ["camera_position"] = Arr(r.Camera.GlobalPosition),
        ["fov"] = r.Camera.Fov,
    };

    private static Ship FindShip(string q)
    {
        if (string.IsNullOrEmpty(q)) return null;
        var live = Ship.All.Where(IsInstanceValid).ToList();
        if (int.TryParse(q, out int i) && i >= 0 && i < live.Count) return live[i];
        return live.FirstOrDefault(s => s.Name.ToString().Equals(q, StringComparison.OrdinalIgnoreCase))
            ?? live.FirstOrDefault(s => s.DisplayName.Equals(q, StringComparison.OrdinalIgnoreCase))
            ?? live.FirstOrDefault(s => s.Name.ToString().Contains(q, StringComparison.OrdinalIgnoreCase)
                                     || s.DisplayName.Contains(q, StringComparison.OrdinalIgnoreCase)
                                     || s.ModelPath.Contains(q, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>"/root/..." absolute, "ship:Name[/Sub/Path]", or a node name found anywhere under the scene.</summary>
    private Node Resolve(string path)
    {
        if (string.IsNullOrEmpty(path)) return null;
        if (path.StartsWith("/")) return GetTree().Root.GetNodeOrNull(path);
        if (path.StartsWith("ship:"))
        {
            string rest = path[5..];
            int slash = rest.IndexOf('/');
            Ship s = FindShip(slash < 0 ? rest : rest[..slash]);
            return s == null ? null : slash < 0 ? s : s.GetNodeOrNull(rest[(slash + 1)..]);
        }
        return GetTree().Root.FindChild(path, true, false);
    }

    private static IEnumerable<Node> AllNodes(Node root)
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

    private static Variant ReadProp(Node n, string p)
    {
        if (string.IsNullOrEmpty(p)) return default;
        Variant v = p.Contains(':') ? n.GetIndexed(p) : n.Get(p);
        if (v.VariantType != Variant.Type.Nil) return v;
        // Plain C# members the engine does not know about: read them by reflection.
        var m = n.GetType().GetMember(p, System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance).FirstOrDefault();
        object o = m switch
        {
            System.Reflection.PropertyInfo pi when pi.GetIndexParameters().Length == 0 => pi.GetValue(n),
            System.Reflection.FieldInfo fi => fi.GetValue(n),
            _ => null,
        };
        return o switch
        {
            null => default,
            bool b => b, int i => i, long l => l, float f => f, double d => d, string s => s,
            Vector3 v3 => v3, Vector2 v2 => v2, Color c => c, Enum e => e.ToString(),
            _ => o.ToString(),
        };
    }

    private static JsonNode ToJson(Variant v) => v.VariantType switch
    {
        Variant.Type.Nil => null,
        Variant.Type.Bool => v.AsBool(),
        Variant.Type.Int => v.AsInt64(),
        Variant.Type.Float => Math.Round(v.AsDouble(), 5),
        Variant.Type.String or Variant.Type.StringName or Variant.Type.NodePath => v.AsString(),
        Variant.Type.Vector2 => Arr(v.AsVector2()),
        Variant.Type.Vector3 => Arr(v.AsVector3()),
        Variant.Type.Color => new JsonArray(Math.Round(v.AsColor().R, 4), Math.Round(v.AsColor().G, 4), Math.Round(v.AsColor().B, 4), Math.Round(v.AsColor().A, 4)),
        Variant.Type.Object => v.AsGodotObject() is Resource r && r.ResourcePath != "" ? $"<{r.GetClass()} {r.ResourcePath}>" : $"<{v.AsGodotObject()?.GetClass() ?? "null"}>",
        _ => GD.VarToStr(v),
    };

    /// <summary>JSON to a Variant of the same type as the current value.</summary>
    private static Variant FromJson(JsonNode j, Variant like)
    {
        if (j == null) throw new ArgumentException("value missing");
        switch (like.VariantType)
        {
            case Variant.Type.Bool: return j.GetValue<bool>();
            case Variant.Type.Int:
                if (j is JsonValue jv && jv.TryGetValue(out string es)) return long.Parse(es);
                return (long)Math.Round(j.GetValue<double>());
            case Variant.Type.Float: return j.GetValue<double>();
            case Variant.Type.String: return j.GetValue<string>();
            case Variant.Type.StringName: return new StringName(j.GetValue<string>());
            case Variant.Type.Vector2: { var a = (JsonArray)j; return new Vector2(a[0].GetValue<float>(), a[1].GetValue<float>()); }
            case Variant.Type.Vector3: return Vec3(j) ?? throw new ArgumentException("expected [x, y, z]");
            case Variant.Type.Color:
            {
                var a = (JsonArray)j;
                return new Color(a[0].GetValue<float>(), a[1].GetValue<float>(), a[2].GetValue<float>(), a.Count > 3 ? a[3].GetValue<float>() : 1f);
            }
            default: throw new ArgumentException($"setting a {like.VariantType} is not supported");
        }
    }

    private static Vector3? Vec3(JsonNode j) =>
        j is JsonArray a && a.Count == 3 ? new Vector3(a[0].GetValue<float>(), a[1].GetValue<float>(), a[2].GetValue<float>()) : null;
    private static Vector3 Flat(Vector3 v) { v.Y = 0; return v.LengthSquared() < 1e-6f ? Vector3.Forward : v.Normalized(); }
    private static JsonArray Arr(Vector3 v) => new(Math.Round(v.X, 2), Math.Round(v.Y, 2), Math.Round(v.Z, 2));
    private static JsonArray Arr(Vector2 v) => new(Math.Round(v.X, 2), Math.Round(v.Y, 2));
    private static string Fmt(Vector3 v) => $"({v.X:0.#}, {v.Y:0.#}, {v.Z:0.#})";
    private static string Str(JsonObject a, string k, string d) => a[k] is JsonValue v && v.TryGetValue(out string s) ? s : d;
    private static int Int(JsonObject a, string k, int d) => a[k] is JsonValue v ? (int)Math.Round(v.GetValue<double>()) : d;
    private static bool Bool(JsonObject a, string k, bool d) => a[k] is JsonValue v && v.TryGetValue(out bool b) ? b : d;
    private static bool SafeName(string s) => s.Length is > 0 and <= 80 && s != "." && s != ".." && s.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-');
#else
    public override void _Ready() => QueueFree();
#endif
}
