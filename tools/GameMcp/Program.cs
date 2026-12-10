// GameMcp: a stdio MCP server that Claude Code starts from .mcp.json. It launches the game (mono Godot, hard time-out,
// log file) and passes tool calls to the game's dev-only listener (dev/mcp/DevMcpServer.cs) on 127.0.0.1 with a
// random per-launch token. Everything that is not JSON-RPC goes to stderr: stdout is the MCP channel.
// Docs: docs/workflows/game-mcp.md.

using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace GameMcp;

public static class Program
{
    private static readonly object WriteLock = new();
    private static Stream _out;

    public static async Task Main()
    {
        _out = Console.OpenStandardOutput();
        var game = new GameHost();
        AppDomain.CurrentDomain.ProcessExit += (_, _) => game.KillNow();
        using var stdin = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false));
        string line;
        while ((line = await stdin.ReadLineAsync()) != null)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            JsonObject msg;
            try { msg = JsonNode.Parse(line) as JsonObject; }
            catch { Send(new JsonObject { ["jsonrpc"] = "2.0", ["id"] = null, ["error"] = new JsonObject { ["code"] = -32700, ["message"] = "parse error" } }); continue; }
            if (msg == null) continue;
            _ = Task.Run(() => Handle(msg, game));
        }
        game.KillNow();   // Claude Code closed the pipe: never leave a game running
    }

    private static async Task Handle(JsonObject msg, GameHost game)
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
                    ["serverInfo"] = new JsonObject { ["name"] = "naval-game", ["version"] = "1.0.0" },
                    ["instructions"] = Tools.Instructions,
                },
                "ping" => new JsonObject(),
                "tools/list" => new JsonObject { ["tools"] = Tools.List() },
                "tools/call" => await game.Call(msg["params"]?["name"]?.GetValue<string>() ?? "", msg["params"]?["arguments"] as JsonObject ?? new JsonObject()),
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

/// <summary>Owns the one game process: launch, time-out watchdog, log, forwarding calls to the in-game listener.</summary>
public sealed class GameHost
{
    private const int MaxTimeoutSec = 180, DefaultTimeoutSec = 120;
    private static readonly JsonSerializerOptions Pretty = new() { WriteIndented = true };
    private static readonly Regex ArgOk = new(@"^[A-Za-z0-9._:=,/+-]+$");
    private static readonly Regex ArgBanned = new(@"^(-s|--script|--editor|-e|--export.*|--import|--build-solutions|--path|--main-pack|--log-file|--remote-debug|--debug-server)$");
    private static readonly Regex EnvName = new(@"^[A-Z][A-Z0-9_]{0,40}$");
    private static readonly Regex EnvValue = new(@"^[A-Za-z0-9._:,/+-]{0,120}$");
    private static readonly Regex EnvBanned = new(@"^(PATH|PATHEXT|COMSPEC|PSMODULEPATH|DOTNET_.*|GODOT_.*|NW_DEVMCP_.*)$");
    private static readonly Regex TagOk = new(@"^[A-Za-z0-9._-]{1,40}$");
    // Error headers only (Godot "ERROR:"/"USER ERROR:"/"SCRIPT ERROR:", .NET exception lines), not the stack frames under them.
    private static readonly Regex Problem = new(@"^\s*(USER |SCRIPT )?ERROR:|Unhandled exception|^\s*[A-Za-z_.]+Exception\b|shader compil");

    private readonly string _root = FindRoot();
    private readonly string _godot = Environment.GetEnvironmentVariable("GODOT_EXE") is { Length: > 0 } g ? g
        : @"D:\Godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe";
    private readonly object _lock = new();
    private readonly LinkedList<string> _console = new();   // stdout/stderr of the game (drained so it never blocks)
    private Process _proc;
    private int _port;
    private string _token, _log, _tag, _lastExit = "";
    private DateTime _started, _deadline;
    private Timer _watchdog;
    private bool _busyBuild;

    private bool Running => _proc != null && !_proc.HasExited;

    private static string FindRoot()
    {
        foreach (string start in new[] { AppContext.BaseDirectory, Environment.CurrentDirectory })
            for (var d = new DirectoryInfo(start); d != null; d = d.Parent)
                if (File.Exists(Path.Combine(d.FullName, "project.godot"))) return d.FullName;
        return Environment.CurrentDirectory;
    }

    public async Task<JsonObject> Call(string name, JsonObject a)
    {
        switch (name)
        {
            case "game_launch": return await Launch(a);
            case "game_stop": return await Stop();
            case "game_log": return Log(a);
            case "game_build": return await Build();
            case "game_import": return await Import();
        }
        string tool = Tools.Forwarded(name);
        if (tool == null) throw new RpcException(-32602, $"unknown tool {name}");
        if (!Running) return ToolResult.Error("The game is not running. Start it with game_launch." + (_lastExit != "" ? " Last run: " + _lastExit : ""));
        JsonObject res;
        try { res = await Send(tool, a, TimeSpan.FromSeconds(tool == "review" ? 175 : 75)); }
        catch (Exception e) { return ToolResult.Error($"No answer from the game ({e.Message}). Is it still loading? Try game_status, or game_log."); }
        return Convert(res);
    }

    // ---- launch / stop ---------------------------------------------------------------------------------------

    private async Task<JsonObject> Launch(JsonObject a)
    {
        if (Running) return ToolResult.Error($"The game is already running (tag {_tag}, {Left()} s left). Call game_stop first.");
        if (_busyBuild) return ToolResult.Error("A build or import is running.");
        if (!File.Exists(_godot)) return ToolResult.Error($"Godot not found at {_godot} (set GODOT_EXE in .mcp.json).");

        string tag = Str(a, "tag", "mcp");
        if (!TagOk.IsMatch(tag)) return ToolResult.Error("tag: letters, digits, '.', '_', '-' (max 40).");
        int timeout = Math.Clamp(Int(a, "timeout_sec", DefaultTimeoutSec), 20, MaxTimeoutSec);
        var args = new List<string>();
        if (a["args"] is JsonArray ja) args.AddRange(ja.Select(x => x.GetValue<string>()));
        else if (Str(a, "args", "").Trim() is { Length: > 0 } s) args.AddRange(s.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        if (args.Count == 0) args.Add("--sandbox");
        foreach (string t in args)
        {
            if (ArgBanned.IsMatch(t)) return ToolResult.Error($"Argument '{t}' is not allowed.");
            if (!ArgOk.IsMatch(t)) return ToolResult.Error($"Argument '{t}' has characters that are not allowed.");
        }
        var env = new Dictionary<string, string>();
        if (a["env"] is JsonObject je)
            foreach (var (k, v) in je)
            {
                string val = v?.ToString() ?? "";
                if (!EnvName.IsMatch(k) || EnvBanned.IsMatch(k)) return ToolResult.Error($"Env '{k}' may not be set here.");
                if (!EnvValue.IsMatch(val)) return ToolResult.Error($"Env value for '{k}' has characters that are not allowed.");
                env[k] = val;
            }
        string res = Str(a, "resolution", "1920x1080");
        if (!Regex.IsMatch(res, @"^\d{3,4}x\d{3,4}$")) return ToolResult.Error("resolution like 1920x1080");

        _port = FreePort();
        _token = System.Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        string logDir = Path.Combine(_root, "captures", "logs");
        Directory.CreateDirectory(logDir);
        _log = Path.Combine(logDir, $"mcp-{tag}-{DateTime.Now:yyyyMMdd-HHmmss}.log");
        _tag = tag;

        var psi = new ProcessStartInfo(_godot)
        {
            WorkingDirectory = _root,
            UseShellExecute = false,
            RedirectStandardOutput = true,   // never let the game write into the MCP pipe
            RedirectStandardError = true,
            RedirectStandardInput = true,
        };
        foreach (string x in new[] { "--path", _root, "--resolution", res, "--log-file", _log }) psi.ArgumentList.Add(x);
        if (a["fixed_fps"] is JsonValue ff) { psi.ArgumentList.Add("--fixed-fps"); psi.ArgumentList.Add(Math.Clamp((int)ff.GetValue<double>(), 1, 240).ToString()); }
        psi.ArgumentList.Add("--");
        foreach (string t in args) psi.ArgumentList.Add(t);
        foreach (var (k, v) in env) psi.Environment[k] = v;
        psi.Environment["NW_DEVMCP_PORT"] = _port.ToString();
        psi.Environment["NW_DEVMCP_TOKEN"] = _token;

        lock (_console) _console.Clear();
        _proc = new Process { StartInfo = psi, EnableRaisingEvents = true };
        _proc.OutputDataReceived += (_, e) => Keep(e.Data);
        _proc.ErrorDataReceived += (_, e) => Keep(e.Data);
        _proc.Start();
        _proc.BeginOutputReadLine();
        _proc.BeginErrorReadLine();
        _started = DateTime.Now;
        _deadline = _started.AddSeconds(timeout);
        var proc = _proc;
        _proc.Exited += (_, _) => { lock (_lock) _lastExit = $"tag {tag} exited with code {SafeExit(proc)} after {(DateTime.Now - _started).TotalSeconds:0} s"; };
        _watchdog?.Dispose();
        _watchdog = new Timer(_ => _ = TimeoutKill(proc), null, TimeSpan.FromSeconds(timeout), Timeout.InfiniteTimeSpan);

        // Wait until the game answers (terrain and ships take a while to load), or it exits.
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed < TimeSpan.FromSeconds(Math.Min(timeout - 5, 120)))
        {
            if (proc.HasExited) return ToolResult.Error($"The game exited during start-up (code {SafeExit(proc)}).\n{Tail(40, null)}");
            try
            {
                var st = await Send("status", new JsonObject(), TimeSpan.FromSeconds(3));
                if (st["ok"]?.GetValue<bool>() == true)
                {
                    var data = st["data"] as JsonObject;
                    return ToolResult.Text($"Game running (tag {tag}, args: {string.Join(' ', args)}). Ready after {sw.Elapsed.TotalSeconds:0.0} s; it will be stopped {timeout} s after launch ({Left()} s left).\nLog: {_log}\n" + data?.ToJsonString(Pretty));
                }
            }
            catch { /* not listening yet */ }
            await Task.Delay(500);
        }
        return ToolResult.Error($"The game did not answer within {sw.Elapsed.TotalSeconds:0} s (is this branch missing dev/mcp/DevMcpServer.cs?). It is still running until the time-out; game_stop ends it.\n{Tail(30, null)}");
    }

    private async Task TimeoutKill(Process p)
    {
        if (p.HasExited) return;
        Keep($"[GameMcp] time-out reached: asking the game to quit");
        try { await Send("quit", new JsonObject(), TimeSpan.FromSeconds(3)); } catch { }
        if (!p.WaitForExit(8000)) { try { p.Kill(true); } catch { } }
        lock (_lock) _lastExit = $"tag {_tag} stopped by the {(_deadline - _started).TotalSeconds:0} s time-out";
    }

    private async Task<JsonObject> Stop()
    {
        if (!Running) return ToolResult.Text("The game is not running." + (_lastExit != "" ? " Last run: " + _lastExit : "") + ProblemSummary());
        var p = _proc;
        try { await Send("quit", new JsonObject(), TimeSpan.FromSeconds(3)); } catch { }
        bool clean = await Task.Run(() => p.WaitForExit(10000));
        if (!clean) { try { p.Kill(true); } catch { } p.WaitForExit(5000); }
        _watchdog?.Dispose();
        string how = clean ? $"quit cleanly, exit code {SafeExit(p)}" : "did not quit within 10 s: process tree ended";
        return ToolResult.Text($"Game {how} after {(DateTime.Now - _started).TotalSeconds:0} s. Log: {_log}{ProblemSummary()}");
    }

    public void KillNow()
    {
        try { if (Running) _proc.Kill(true); } catch { }
    }

    // ---- build / import / log --------------------------------------------------------------------------------

    private async Task<JsonObject> Build()
    {
        if (Running) return ToolResult.Error("Stop the game first (game_stop): its assembly is in use.");
        var (code, output) = await RunTool("dotnet", new[] { "build", "--nologo", "-v", "q", "-clp:ErrorsOnly" }, 600);
        return ToolResult.Text($"dotnet build exit code {code}\n{LastLines(output, 40)}", code != 0);
    }

    private async Task<JsonObject> Import()
    {
        if (Running) return ToolResult.Error("Stop the game first (game_stop).");
        string console = OperatingSystem.IsWindows() ? Regex.Replace(_godot, @"\.exe$", "_console.exe") : _godot;
        if (!File.Exists(console)) return ToolResult.Error($"Godot console build not found at {console}");
        var (code, output) = await RunTool(console, new[] { "--headless", "--path", _root, "--import" }, 900);
        return ToolResult.Text($"Import finished, exit code {code} (a crash on exit after importing is known and harmless).\n{LastLines(output, 25)}");
    }

    private async Task<(int, string)> RunTool(string exe, string[] args, int timeoutSec)
    {
        _busyBuild = true;
        try
        {
            var psi = new ProcessStartInfo(exe) { WorkingDirectory = _root, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true };
            foreach (string x in args) psi.ArgumentList.Add(x);
            using var p = Process.Start(psi);
            var sb = new StringBuilder();
            p.OutputDataReceived += (_, e) => { if (e.Data != null) lock (sb) sb.AppendLine(e.Data); };
            p.ErrorDataReceived += (_, e) => { if (e.Data != null) lock (sb) sb.AppendLine(e.Data); };
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();
            bool done = await Task.Run(() => p.WaitForExit(timeoutSec * 1000));
            if (!done) { try { p.Kill(true); } catch { } return (-1, $"timed out after {timeoutSec} s\n{sb}"); }
            p.WaitForExit();
            return (p.ExitCode, sb.ToString());
        }
        finally { _busyBuild = false; }
    }

    private JsonObject Log(JsonObject a)
    {
        int n = Math.Clamp(Int(a, "lines", 60), 1, 400);
        string grep = Str(a, "grep", "");
        return ToolResult.Text((Running ? $"Running, {Left()} s left. " : _lastExit + ". ") + $"Log: {_log}\n" + Tail(n, grep == "" ? null : grep));
    }

    private string Tail(int n, string grep)
    {
        IEnumerable<string> lines;
        try
        {
            using var fs = new FileStream(_log ?? "", FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var sr = new StreamReader(fs);
            lines = sr.ReadToEnd().Split('\n');
        }
        catch { lock (_console) lines = _console.ToList(); }
        if (grep != null) lines = lines.Where(l => l.Contains(grep, StringComparison.OrdinalIgnoreCase));
        return string.Join("\n", lines.Select(l => l.TrimEnd('\r')).Where(l => l.Length > 0).TakeLast(n));
    }

    private string ProblemSummary()
    {
        string p = string.Join("\n", TailLines().Where(l => Problem.IsMatch(l)).Take(15));
        return p.Length == 0 ? "\nNo ERROR lines in the log." : "\nProblem lines:\n" + p;
    }

    private IEnumerable<string> TailLines()
    {
        try
        {
            using var fs = new FileStream(_log ?? "", FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var sr = new StreamReader(fs);
            return sr.ReadToEnd().Split('\n').Select(l => l.TrimEnd('\r')).ToList();
        }
        catch { lock (_console) return _console.ToList(); }
    }

    // ---- forwarding ------------------------------------------------------------------------------------------

    private async Task<JsonObject> Send(string tool, JsonObject args, TimeSpan timeout)
    {
        using var cts = new CancellationTokenSource(timeout);
        using var c = new TcpClient();
        await c.ConnectAsync(IPAddress.Loopback, _port, cts.Token);
        var s = c.GetStream();
        var req = new JsonObject { ["token"] = _token, ["tool"] = tool, ["args"] = args.DeepClone() };
        await s.WriteAsync(Encoding.UTF8.GetBytes(req.ToJsonString() + "\n"), cts.Token);
        using var sr = new StreamReader(s, Encoding.UTF8);
        string line = await sr.ReadLineAsync(cts.Token) ?? throw new IOException("connection closed without an answer");
        return JsonNode.Parse(line) as JsonObject ?? throw new IOException("bad answer");
    }

    private JsonObject Convert(JsonObject res)
    {
        if (res["ok"]?.GetValue<bool>() != true) return ToolResult.Error(res["error"]?.GetValue<string>() ?? "failed");
        var content = new JsonArray();
        string text = res["data"]?.ToJsonString(Pretty) ?? "{}";
        content.Add(new JsonObject { ["type"] = "text", ["text"] = $"{text}\n(time-out in {Left()} s)" });
        if (res["image_jpeg_b64"] is JsonValue img)
            content.Add(new JsonObject { ["type"] = "image", ["data"] = img.GetValue<string>(), ["mimeType"] = "image/jpeg" });
        if (res["images_jpeg_b64"] is JsonArray more)
            foreach (var m in more.OfType<JsonValue>())
                content.Add(new JsonObject { ["type"] = "image", ["data"] = m.GetValue<string>(), ["mimeType"] = "image/jpeg" });
        return new JsonObject { ["content"] = content, ["isError"] = false };
    }

    // ---- small helpers ---------------------------------------------------------------------------------------

    private void Keep(string line)
    {
        if (line == null) return;
        lock (_console) { _console.AddLast(line); while (_console.Count > 2000) _console.RemoveFirst(); }
    }

    private int Left() => Math.Max(0, (int)(_deadline - DateTime.Now).TotalSeconds);
    private static string SafeExit(Process p) { try { return p.ExitCode.ToString(); } catch { return "?"; } }
    private static string LastLines(string s, int n) => string.Join("\n", s.Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Length > 0).TakeLast(n));
    private static string Str(JsonObject a, string k, string d) => a[k] is JsonValue v && v.TryGetValue(out string s) ? s : d;
    private static int Int(JsonObject a, string k, int d) => a[k] is JsonValue v && v.TryGetValue(out double x) ? (int)x : d;

    private static int FreePort()
    {
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        int p = ((IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return p;
    }
}
