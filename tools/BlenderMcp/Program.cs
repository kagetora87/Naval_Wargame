// BlenderMcp: a stdio MCP server that Claude Code starts from .mcp.json (server "blender"). It starts Takeru's own
// Blender (a normal window he can watch, or -b in the background) with tools/blender/mcp/listener.py, which answers tool
// calls on 127.0.0.1 with a random per-launch token. It also runs a ship's build.sh (geometry, textures, AO bake with the
// bake cache, glTF export) as a background job with a log, so bakes need no shell command and no permission prompt.
// Everything that is not JSON-RPC goes to stderr: stdout is the MCP channel. Docs: docs/workflows/blender-mcp.md.

using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace BlenderMcp;

public static class Program
{
    private static readonly object WriteLock = new();
    private static Stream _out;

    public static async Task Main()
    {
        _out = Console.OpenStandardOutput();
        var host = new BlenderHost();
        AppDomain.CurrentDomain.ProcessExit += (_, _) => host.Shutdown();
        using var stdin = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false));
        string line;
        while ((line = await stdin.ReadLineAsync()) != null)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            JsonObject msg;
            try { msg = JsonNode.Parse(line) as JsonObject; }
            catch { Send(new JsonObject { ["jsonrpc"] = "2.0", ["id"] = null, ["error"] = new JsonObject { ["code"] = -32700, ["message"] = "parse error" } }); continue; }
            if (msg == null) continue;
            _ = Task.Run(() => Handle(msg, host));
        }
        host.Shutdown();   // Claude Code closed the pipe: save a copy of unsaved work, then never leave Blender or a build running
    }

    private static async Task Handle(JsonObject msg, BlenderHost host)
    {
        JsonNode id = msg["id"]?.DeepClone();
        string method = msg["method"]?.GetValue<string>() ?? "";
        if (id == null) return;   // notification
        try
        {
            JsonNode result = method switch
            {
                "initialize" => new JsonObject
                {
                    ["protocolVersion"] = msg["params"]?["protocolVersion"]?.GetValue<string>() ?? "2025-06-18",
                    ["capabilities"] = new JsonObject { ["tools"] = new JsonObject() },
                    ["serverInfo"] = new JsonObject { ["name"] = "blender", ["version"] = "1.0.0" },
                    ["instructions"] = Tools.Instructions,
                },
                "ping" => new JsonObject(),
                "tools/list" => new JsonObject { ["tools"] = Tools.List() },
                "tools/call" => await host.Call(msg["params"]?["name"]?.GetValue<string>() ?? "", msg["params"]?["arguments"] as JsonObject ?? new JsonObject()),
                _ => throw new RpcException(-32601, $"method not found: {method}"),
            };
            Send(new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id, ["result"] = result });
        }
        catch (RpcException e)
        {
            Send(new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id, ["error"] = new JsonObject { ["code"] = e.Code, ["message"] = e.Message } });
        }
        catch (Exception e)
        {
            Send(new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id, ["result"] = ToolResult.Error($"{e.GetType().Name}: {e.Message}") });
        }
    }

    private static void Send(JsonObject o)
    {
        byte[] b = Encoding.UTF8.GetBytes(o.ToJsonString() + "\n");
        lock (WriteLock) { _out.Write(b); _out.Flush(); }
    }
}

public sealed class RpcException(int code, string message) : Exception(message)
{
    public int Code { get; } = code;
}

public static class ToolResult
{
    public static JsonObject Text(string text, bool error = false) => new()
    {
        ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = text }),
        ["isError"] = error,
    };
    public static JsonObject Error(string text) => Text(text, true);
}

/// <summary>Owns the one Blender session and the one build job.</summary>
public sealed class BlenderHost
{
    private const int DefaultIdleMin = 30, MaxIdleMin = 240;
    private static readonly JsonSerializerOptions Pretty = new() { WriteIndented = true };
    private static readonly Regex NameOk = new(@"^[A-Za-z0-9._-]{1,40}$");
    private static readonly Regex Problem = new(@"Traceback|Error:|^\s*[A-Za-z_.]+Error\b|EXCEPTION_|Segmentation|failed", RegexOptions.IgnoreCase);
    private static readonly Regex BuildKey = new(@"TOTAL|TEXGEN|textures unchanged|bakecache|bake device|AO baked|far tris|EXPORTED|installed|failed:|Error|Traceback");

    private readonly string _root = FindRoot();
    private readonly string _blender = FindBlender();
    private readonly object _lock = new();
    private readonly LinkedList<string> _console = new();
    private Process _proc;
    private int _port;
    private string _token, _log, _tag, _lastExit = "";
    private bool _background;
    private DateTime _started, _lastCall = DateTime.Now;
    private int _idleMin = DefaultIdleMin;
    private Timer _idleTimer;

    // build job
    private Process _job;
    private string _jobShip, _jobLog, _jobResult = "";
    private DateTime _jobStart;
    private readonly LinkedList<string> _jobLines = new();
    private TaskCompletionSource<bool> _jobDone;

    private bool Running => _proc != null && !_proc.HasExited;
    private bool JobRunning => _job != null && !_job.HasExited;

    private static string FindRoot()
    {
        foreach (string start in new[] { AppContext.BaseDirectory, Environment.CurrentDirectory })
            for (var d = new DirectoryInfo(start); d != null; d = d.Parent)
                if (File.Exists(Path.Combine(d.FullName, "project.godot"))) return d.FullName;
        return Environment.CurrentDirectory;
    }

    /// <summary>BLENDER_EXE, else the newest "Blender Foundation\Blender 5.x" in Program Files, else D:\Blender, else blender on PATH.</summary>
    private static string FindBlender()
    {
        if (Environment.GetEnvironmentVariable("BLENDER_EXE") is { Length: > 0 } e && File.Exists(e)) return e;
        if (OperatingSystem.IsWindows())
        {
            foreach (string pf in new[] { Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"C:\Program Files", @"D:\Program Files" })
            {
                string bf = Path.Combine(pf, "Blender Foundation");
                if (!Directory.Exists(bf)) continue;
                var best = Directory.GetDirectories(bf, "Blender *")
                    .Select(d => (d, v: Version.TryParse(Path.GetFileName(d)[8..], out var v) ? v : new Version(0, 0)))
                    .Where(x => File.Exists(Path.Combine(x.d, "blender.exe")))
                    .OrderByDescending(x => x.v).FirstOrDefault();
                if (best.d != null) return Path.Combine(best.d, "blender.exe");
            }
            if (File.Exists(@"D:\Blender\blender.exe")) return @"D:\Blender\blender.exe";
            return Environment.GetEnvironmentVariable("BLENDER_EXE") ?? "blender.exe";
        }
        return Environment.GetEnvironmentVariable("BLENDER_EXE") is { Length: > 0 } x ? x : "blender";
    }

    private static string FindBash()
    {
        if (Environment.GetEnvironmentVariable("BASH_EXE") is { Length: > 0 } e && File.Exists(e)) return e;
        if (!OperatingSystem.IsWindows()) return "/bin/bash";
        foreach (string p in new[] { @"C:\Program Files\Git\bin\bash.exe", @"C:\Program Files (x86)\Git\bin\bash.exe", @"D:\Program Files\Git\bin\bash.exe" })
            if (File.Exists(p)) return p;
        foreach (string dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'))
        {
            try
            {
                if (File.Exists(Path.Combine(dir, "git.exe")))
                {
                    string b = Path.GetFullPath(Path.Combine(dir, "..", "bin", "bash.exe"));
                    if (File.Exists(b)) return b;
                }
            }
            catch { }
        }
        return null;
    }

    public async Task<JsonObject> Call(string name, JsonObject a)
    {
        _lastCall = DateTime.Now;
        switch (name)
        {
            case "blender_launch": return await Launch(a);
            case "blender_stop": return await Stop(a);
            case "blender_log": return Log(a);
            case "blender_build": return await Build(a);
            case "blender_job": return await Job(a);
        }
        var def = Tools.Forwarded(name);
        if (def.tool == null) throw new RpcException(-32602, $"unknown tool {name}");
        if (!Running) return ToolResult.Error("Blender is not running. Start it with blender_launch." + (_lastExit != "" ? " Last session: " + _lastExit : ""));
        int secs = Math.Clamp(Int(a, "timeout_sec", def.timeout), 10, 3600);
        JsonObject res;
        try
        {
            var until = DateTime.Now.AddSeconds(secs);
            res = await Send(def.tool, a, TimeSpan.FromSeconds(secs));
            // the window is still compiling shaders (first Material/Rendered view): try again until it has drawn
            while (res["retry"]?.GetValue<bool>() == true && DateTime.Now < until)
            {
                await Task.Delay(1000);
                res = await Send(def.tool, a, until - DateTime.Now);
            }
        }
        catch (OperationCanceledException)
        {
            return ToolResult.Error($"No answer within {secs} s. Blender is still working on it (it finishes in Blender; later calls wait behind it). " +
                                    "Check with blender_status, or blender_stop with force to end the session.");
        }
        catch (Exception e) { return ToolResult.Error($"No answer from Blender ({e.Message}). blender_log shows what happened."); }
        return Convert(res);
    }

    // ---- launch / stop ---------------------------------------------------------------------------------------

    private async Task<JsonObject> Launch(JsonObject a)
    {
        if (Running) return ToolResult.Error($"Blender is already running (tag {_tag}). Use blender_open to switch files, or blender_stop first.");
        if (!File.Exists(_blender) && OperatingSystem.IsWindows())
            return ToolResult.Error($"Blender not found ({_blender}). Set BLENDER_EXE for server \"blender\" in .mcp.json.");
        string tag = Str(a, "tag", "blender");
        if (!NameOk.IsMatch(tag)) return ToolResult.Error("tag: letters, digits, '.', '_', '-' (max 40).");
        string blend = null, gltf = null;
        if (Str(a, "file", "") is { Length: > 0 } f)
        {
            try { blend = Inside(f); } catch (Exception e) { return ToolResult.Error(e.Message); }
            if (!File.Exists(blend) || !Regex.IsMatch(blend, @"\.(blend|gltf|glb)$", RegexOptions.IgnoreCase)) return ToolResult.Error($"No .blend/.gltf/.glb file at {f}");
            if (!blend.EndsWith(".blend")) { gltf = blend; blend = null; }   // imported after start-up (blender_open)
        }
        _background = Bool(a, "background", false);
        _idleMin = Math.Clamp(Int(a, "idle_timeout_min", DefaultIdleMin), 5, MaxIdleMin);

        _port = FreePort();
        _token = System.Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        string logDir = Path.Combine(_root, "captures", "logs");
        Directory.CreateDirectory(logDir);
        _log = Path.Combine(logDir, $"blender-{tag}-{DateTime.Now:yyyyMMdd-HHmmss}.log");
        _tag = tag;

        var psi = new ProcessStartInfo(_blender)
        {
            WorkingDirectory = blend != null ? Path.GetDirectoryName(blend) : _root,
            UseShellExecute = false,
            RedirectStandardOutput = true,   // never let Blender write into the MCP pipe
            RedirectStandardError = true,
            RedirectStandardInput = true,
        };
        if (_background) psi.ArgumentList.Add("-b");
        if (blend != null) psi.ArgumentList.Add(blend);
        psi.ArgumentList.Add("--python");
        psi.ArgumentList.Add(Path.Combine(_root, "tools", "blender", "mcp", "listener.py"));
        psi.Environment["NW_BLMCP_PORT"] = _port.ToString();
        psi.Environment["NW_BLMCP_TOKEN"] = _token;
        psi.Environment["NW_BLMCP_ROOT"] = _root;

        lock (_console) _console.Clear();
        _proc = new Process { StartInfo = psi, EnableRaisingEvents = true };
        var logw = new StreamWriter(new FileStream(_log, FileMode.Create, FileAccess.Write, FileShare.ReadWrite)) { AutoFlush = true };
        _proc.OutputDataReceived += (_, e) => Keep(e.Data, logw);
        _proc.ErrorDataReceived += (_, e) => Keep(e.Data, logw);
        _proc.Start();
        _proc.BeginOutputReadLine();
        _proc.BeginErrorReadLine();
        _started = DateTime.Now;
        var proc = _proc;
        _proc.Exited += (_, _) => { lock (_lock) _lastExit = $"tag {tag} exited with code {SafeExit(proc)} after {(DateTime.Now - _started).TotalMinutes:0.0} min"; try { logw.Flush(); } catch { } };
        _idleTimer?.Dispose();
        _idleTimer = new Timer(_ => _ = IdleCheck(proc), null, TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(30));

        var sw = Stopwatch.StartNew();
        while (sw.Elapsed < TimeSpan.FromSeconds(180))
        {
            if (proc.HasExited) return ToolResult.Error($"Blender exited during start-up (code {SafeExit(proc)}).\n{Tail(40, null)}");
            try
            {
                var st = await Send("status", new JsonObject(), TimeSpan.FromSeconds(3));
                if (st["ok"]?.GetValue<bool>() == true && gltf != null)
                {
                    st = await Send("open", new JsonObject { ["path"] = gltf }, TimeSpan.FromSeconds(300));
                    if (st["ok"]?.GetValue<bool>() != true) return ToolResult.Error($"Blender started but the glTF import failed: {st["error"]}");
                }
                if (st["ok"]?.GetValue<bool>() == true)
                    return ToolResult.Text($"Blender running ({(_background ? "background, no window" : "window")}, tag {tag}). Ready after {sw.Elapsed.TotalSeconds:0.0} s. " +
                                           $"It closes after {_idleMin} min without tool calls (unsaved work is saved to captures/blender/autosave first).\n" +
                                           $"Exe: {_blender}\nLog: {_log}\n" + st["data"]?.ToJsonString(Pretty));
            }
            catch { /* not listening yet (or busy loading the file) */ }
            await Task.Delay(500);
        }
        return ToolResult.Error($"Blender did not answer within {sw.Elapsed.TotalSeconds:0} s. It is still running; blender_stop ends it.\n{Tail(30, null)}");
    }

    private async Task IdleCheck(Process p)
    {
        if (p.HasExited) { _idleTimer?.Dispose(); return; }
        if (JobRunning || DateTime.Now - _lastCall < TimeSpan.FromMinutes(_idleMin)) return;
        Keep($"[BlenderMcp] {_idleMin} min without tool calls: saving a copy of unsaved work and closing Blender", null);
        await Autosave(TimeSpan.FromSeconds(120));
        await Quit(p);
        lock (_lock) _lastExit = $"tag {_tag} closed after {_idleMin} min idle";
    }

    private async Task<string> Autosave(TimeSpan timeout)
    {
        try
        {
            var st = await Send("status", new JsonObject(), TimeSpan.FromSeconds(10));
            if (st["data"]?["unsaved_changes"]?.GetValue<bool>() != true) return "";
            string file = st["data"]?["file"]?.GetValue<string>() ?? "untitled";
            string stem = Path.GetFileNameWithoutExtension(file.StartsWith("(") ? "untitled" : file);
            string rel = $"captures/blender/autosave/{stem}-{DateTime.Now:yyyyMMdd-HHmmss}.blend";
            var r = await Send("save", new JsonObject { ["path"] = rel, ["copy"] = true }, timeout);
            return r["ok"]?.GetValue<bool>() == true ? $" Unsaved changes were saved as a copy: {rel}." : "";
        }
        catch { return ""; }
    }

    private async Task<bool> Quit(Process p)
    {
        try { await Send("quit", new JsonObject(), TimeSpan.FromSeconds(5)); } catch { }
        bool clean = await Task.Run(() => p.WaitForExit(15000));
        if (!clean) { try { p.Kill(true); } catch { } p.WaitForExit(5000); }
        _idleTimer?.Dispose();
        return clean;
    }

    private async Task<JsonObject> Stop(JsonObject a)
    {
        if (!Running) return ToolResult.Text("Blender is not running." + (_lastExit != "" ? " Last session: " + _lastExit : "") + ProblemSummary());
        var p = _proc;
        string saved = "";
        if (Bool(a, "force", false)) { try { p.Kill(true); } catch { } p.WaitForExit(5000); return ToolResult.Text("Blender ended (force). Unsaved changes are lost." + ProblemSummary()); }
        if (Bool(a, "save", false))
        {
            var r = await Send("save", new JsonObject(), TimeSpan.FromSeconds(120));
            saved = r["ok"]?.GetValue<bool>() == true ? " Saved." : " Save failed: " + r["error"];
        }
        else saved = await Autosave(TimeSpan.FromSeconds(120));
        bool clean = await Quit(p);
        return ToolResult.Text($"Blender {(clean ? "closed" : "did not close within 15 s: process ended")} after {(DateTime.Now - _started).TotalMinutes:0.0} min.{saved} Log: {_log}{ProblemSummary()}");
    }

    public void Shutdown()
    {
        try { if (JobRunning) _job.Kill(true); } catch { }
        try
        {
            if (Running)
            {
                Autosave(TimeSpan.FromSeconds(60)).Wait(TimeSpan.FromSeconds(65));
                _proc.Kill(true);
            }
        }
        catch { }
    }

    // ---- ship build job ----------------------------------------------------------------------------------------

    private async Task<JsonObject> Build(JsonObject a)
    {
        if (JobRunning) return ToolResult.Error($"A build of {_jobShip} is running ({(DateTime.Now - _jobStart).TotalMinutes:0.0} min). Use blender_job to wait or cancel.");
        string ship = Str(a, "ship", "");
        if (!NameOk.IsMatch(ship)) return ToolResult.Error("ship: the folder name under tools/blender, e.g. zumwalt.");
        string dir = Path.Combine(_root, "tools", "blender", ship);
        if (!File.Exists(Path.Combine(dir, "build.sh"))) return ToolResult.Error($"No build.sh in tools/blender/{ship}.");
        string bash = FindBash();
        if (bash == null) return ToolResult.Error("Git Bash not found (set BASH_EXE for server \"blender\" in .mcp.json).");
        if (!File.Exists(_blender) && OperatingSystem.IsWindows()) return ToolResult.Error($"Blender not found ({_blender}).");

        var psi = new ProcessStartInfo(bash) { WorkingDirectory = dir, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true };
        psi.ArgumentList.Add("build.sh");
        if (Bool(a, "notex", false)) psi.ArgumentList.Add("notex");
        psi.Environment["BLENDER"] = _blender.Replace('\\', '/');
        foreach (string k in new[] { "AO_SIZE", "AO_SAMPLES" })
            if (a[k.ToLowerInvariant()] is JsonValue)
            {
                int n = Int(a, k.ToLowerInvariant(), 0);
                if (n < 1 || n > 16384) return ToolResult.Error($"{k.ToLowerInvariant()} out of range");
                psi.Environment[k] = n.ToString();
            }
        if (Bool(a, "ao_full", false)) psi.Environment["AO_FULL"] = "1";

        string logDir = Path.Combine(_root, "captures", "logs");
        Directory.CreateDirectory(logDir);
        _jobLog = Path.Combine(logDir, $"build-{ship}-{DateTime.Now:yyyyMMdd-HHmmss}.log");
        var logw = new StreamWriter(new FileStream(_jobLog, FileMode.Create, FileAccess.Write, FileShare.ReadWrite)) { AutoFlush = true };
        lock (_jobLines) _jobLines.Clear();
        _jobShip = ship;
        _jobResult = "";
        _jobDone = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _job = new Process { StartInfo = psi, EnableRaisingEvents = true };
        _job.OutputDataReceived += (_, e) => JobKeep(e.Data, logw);
        _job.ErrorDataReceived += (_, e) => JobKeep(e.Data, logw);
        var job = _job;
        bool reload = Bool(a, "reload", true);
        _job.Exited += async (_, _) =>
        {
            job.WaitForExit();
            string r = $"build of {ship} finished, exit code {SafeExit(job)}, {(DateTime.Now - _jobStart).TotalMinutes:0.0} min";
            if (SafeExit(job) == "0" && reload) r += await ReloadIfOpen(dir);
            lock (_jobLines) _jobResult = r;
            try { logw.Flush(); } catch { }
            _jobDone.TrySetResult(true);
        };
        _jobStart = DateTime.Now;
        _job.Start();
        _job.BeginOutputReadLine();
        _job.BeginErrorReadLine();
        return await Job(new JsonObject { ["wait_sec"] = Int(a, "wait_sec", 60) });
    }

    /// <summary>After a build, reopen the ship's .blend in the live window so Takeru sees the new version (only when nothing is unsaved).</summary>
    private async Task<string> ReloadIfOpen(string dir)
    {
        if (!Running) return "";
        try
        {
            var st = await Send("status", new JsonObject(), TimeSpan.FromSeconds(20));
            string file = st["data"]?["file"]?.GetValue<string>() ?? "";
            if (file.StartsWith("(") || !Path.GetFullPath(file).StartsWith(Path.GetFullPath(dir), StringComparison.OrdinalIgnoreCase)) return "";
            // The build rewrote this .blend from the scripts, so changes made in the window are out of date either way
            // (and views, renders and checks mark the file changed too): keep a copy of them, then reload.
            string kept = await Autosave(TimeSpan.FromSeconds(120));
            var r = await Send("open", new JsonObject { ["path"] = file }, TimeSpan.FromSeconds(300));
            return (r["ok"]?.GetValue<bool>() == true ? $"; reloaded {Path.GetFileName(file)} in Blender" : $"; reload failed: {r["error"]}") + kept;
        }
        catch (Exception e) { return $"; reload failed: {e.Message}"; }
    }

    private async Task<JsonObject> Job(JsonObject a)
    {
        if (_job == null) return ToolResult.Text("No build has run in this session.");
        if (Bool(a, "cancel", false) && JobRunning)
        {
            try { _job.Kill(true); } catch { }
            await Task.WhenAny(_jobDone.Task, Task.Delay(10000));
            lock (_jobLines) _jobResult = $"build of {_jobShip} cancelled after {(DateTime.Now - _jobStart).TotalMinutes:0.0} min";
        }
        int wait = Math.Clamp(Int(a, "wait_sec", 60), 0, 600);
        if (JobRunning && wait > 0) await Task.WhenAny(_jobDone.Task, Task.Delay(wait * 1000));
        if (!JobRunning) await Task.WhenAny(_jobDone.Task, Task.Delay(15000));   // let the exit handler (reload) finish
        List<string> lines, keys;
        lock (_jobLines)
        {
            lines = _jobLines.TakeLast(Math.Clamp(Int(a, "lines", 15), 1, 200)).ToList();
            keys = _jobLines.Where(l => BuildKey.IsMatch(l)).TakeLast(25).ToList();
        }
        string head = JobRunning ? $"Build of {_jobShip} running, {(DateTime.Now - _jobStart).TotalMinutes:0.0} min so far. blender_job waits for more."
                                 : (_jobResult != "" ? _jobResult : $"build of {_jobShip} finished");
        bool failed = !JobRunning && SafeExit(_job) != "0";
        return ToolResult.Text($"{head}\nLog: {_jobLog}\nKey lines:\n{string.Join("\n", keys)}\nLast lines:\n{string.Join("\n", lines)}", failed);
    }

    private void JobKeep(string line, StreamWriter w)
    {
        if (line == null) return;
        try { w.WriteLine(line); } catch { }
        lock (_jobLines) { _jobLines.AddLast(line); while (_jobLines.Count > 4000) _jobLines.RemoveFirst(); }
    }

    // ---- log ---------------------------------------------------------------------------------------------------

    private JsonObject Log(JsonObject a)
    {
        int n = Math.Clamp(Int(a, "lines", 60), 1, 400);
        string grep = Str(a, "grep", "");
        return ToolResult.Text((Running ? "Blender running. " : _lastExit + ". ") + $"Log: {_log}\n" + Tail(n, grep == "" ? null : grep));
    }

    private string Tail(int n, string grep)
    {
        IEnumerable<string> lines;
        lock (_console) lines = _console.ToList();
        if (grep != null) lines = lines.Where(l => l.Contains(grep, StringComparison.OrdinalIgnoreCase));
        return string.Join("\n", lines.Where(l => l.Length > 0).TakeLast(n));
    }

    private string ProblemSummary()
    {
        List<string> p;
        lock (_console) p = _console.Where(l => Problem.IsMatch(l)).TakeLast(15).ToList();
        return p.Count == 0 ? "\nNo error lines in the log." : "\nProblem lines:\n" + string.Join("\n", p);
    }

    private void Keep(string line, StreamWriter w)
    {
        if (line == null) return;
        try { w?.WriteLine(line); } catch { }
        lock (_console) { _console.AddLast(line.TrimEnd('\r')); while (_console.Count > 3000) _console.RemoveFirst(); }
    }

    // ---- forwarding ------------------------------------------------------------------------------------------

    private async Task<JsonObject> Send(string tool, JsonObject args, TimeSpan timeout)
    {
        using var cts = new CancellationTokenSource(timeout);
        using var c = new TcpClient();
        await c.ConnectAsync(IPAddress.Loopback, _port, cts.Token);
        var s = c.GetStream();
        var a = args.DeepClone().AsObject();
        a.Remove("timeout_sec");
        var req = new JsonObject { ["token"] = _token, ["tool"] = tool, ["args"] = a };
        await s.WriteAsync(Encoding.UTF8.GetBytes(req.ToJsonString() + "\n"), cts.Token);
        using var sr = new StreamReader(s, Encoding.UTF8);
        string line = await sr.ReadLineAsync(cts.Token) ?? throw new IOException("connection closed without an answer");
        return JsonNode.Parse(line) as JsonObject ?? throw new IOException("bad answer");
    }

    private JsonObject Convert(JsonObject res)
    {
        if (res["ok"]?.GetValue<bool>() != true) return ToolResult.Error(res["error"]?.GetValue<string>() ?? "failed");
        var content = new JsonArray();
        var data = res["data"];
        bool err = data?["error"] is JsonValue ev && ev.TryGetValue(out string es) && es.Length > 0;
        content.Add(new JsonObject { ["type"] = "text", ["text"] = data?.ToJsonString(Pretty) ?? "{}" });
        if (res["image_jpeg_b64"] is JsonValue img)
            content.Add(new JsonObject { ["type"] = "image", ["data"] = img.GetValue<string>(), ["mimeType"] = "image/jpeg" });
        return new JsonObject { ["content"] = content, ["isError"] = err };
    }

    // ---- small helpers ---------------------------------------------------------------------------------------

    private string Inside(string path)
    {
        string full = Path.GetFullPath(Path.IsPathRooted(path) ? path : Path.Combine(_root, path));
        string root = Path.GetFullPath(_root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (!full.StartsWith(root, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
            throw new ArgumentException($"path must be inside {_root}: {path}");
        return full;
    }

    private static string SafeExit(Process p) { try { return p.ExitCode.ToString(); } catch { return "?"; } }
    private static string Str(JsonObject a, string k, string d) => a[k] is JsonValue v && v.TryGetValue(out string s) ? s : d;
    // Clients sometimes send numbers and booleans as strings ("300", "true"): accept both.
    private static int Int(JsonObject a, string k, int d) => a[k] is JsonValue v
        ? (v.TryGetValue(out double x) ? (int)x : v.TryGetValue(out string s) && double.TryParse(s, System.Globalization.CultureInfo.InvariantCulture, out double y) ? (int)y : d) : d;
    private static bool Bool(JsonObject a, string k, bool d) => a[k] is JsonValue v
        ? (v.TryGetValue(out bool b) ? b : v.TryGetValue(out string s) && bool.TryParse(s, out bool c) ? c : d) : d;

    private static int FreePort()
    {
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        int p = ((IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return p;
    }
}
