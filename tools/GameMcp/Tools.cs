using System.Text.Json.Nodes;

namespace GameMcp;

/// <summary>The tool list Claude sees. Fixed, so it is there when Claude Code starts (before any game runs).</summary>
public static class Tools
{
    public const string Instructions =
        "Look at and drive the Naval Wargame on this PC. game_launch starts it (dev sandbox by default, or any --capture-*/--fps-* " +
        "mode) with a hard time-out (default 120 s, max 180 s, project rule 6); then game_screenshot shows you the picture, " +
        "game_camera moves the RTS camera, game_ships / game_get / game_set read and change values, game_settings_* changes " +
        "Tuning numbers live (never saved), game_wait measures frame times, game_stop quits cleanly. One run should test one thing. " +
        "Screenshots are saved under captures/mcp/. FPS numbers are only meaningful without --fixed-fps and with Blender closed.";

    private static readonly (string name, string game, string desc, JsonObject props, string[] req)[] Defs =
    {
        ("game_launch", null,
         "Start the game (mono Godot) with the dev-only listener. Waits until it answers and returns its status. One game at a time; " +
         "it is stopped automatically at the time-out. With no args it opens the development sandbox (--sandbox). Any capture or ship mode " +
         "works too, e.g. args \"--zumwalt --sandbox\" or \"--capture-zumwalt zw9\".",
         P(("args", S("Game arguments after --, space separated, e.g. \"--lha --sandbox\". No --script/--editor/--export/--path.")),
           ("env", O("Environment variables NAME=value for this run, e.g. {\"SHOTS\":\"ab\",\"DAMAGE_RULES\":\"0\"}.")),
           ("tag", S("Short name for the log file (captures/logs/mcp-<tag>-<time>.log).")),
           ("timeout_sec", N("Hard time-out in seconds, 20-180, default 120.")),
           ("fixed_fps", N("Optional --fixed-fps value (deterministic capture timing). Leave out for FPS checks.")),
           ("resolution", S("Window size, default 1920x1080."))), null),
        ("game_stop", null, "Quit the game cleanly (GameQuit), or end it if it does not quit within 10 s. Reports ERROR lines from the log.", P(), null),
        ("game_log", null, "Show the end of the current or last game log.",
         P(("lines", N("How many lines, default 60.")), ("grep", S("Only lines containing this text."))), null),
        ("game_build", null, "Run dotnet build for the game (the game must be stopped). Shows errors only.", P(), null),
        ("game_import", null, "Re-import assets with the Godot console build (--headless --import, up to 15 min). Needed after new models or textures.", P(), null),

        ("game_status", "status", "Frame times (last 120 frames), draw calls, video memory, time scale, camera and RTS view, ship count.", P(), null),
        ("game_screenshot", "screenshot",
         "Grab the game picture. Saves a full-size PNG under captures/mcp/[folder]/<name>.png and (show=true) returns a JPEG so you can see it.",
         P(("name", S("File name without extension (letters, digits, . _ -).")),
           ("folder", S("Optional sub folder under captures/mcp, e.g. \"lha/r3\".")),
           ("hide_ui", B("Hide all UI layers for this shot (clean picture for critics). Default false.")),
           ("show", B("Return the image to you. Default true.")),
           ("max_width", N("Width of the returned JPEG, 320-1920, default 1280 (the PNG is always full size).")),
           ("wait_frames", N("Frames to render before grabbing, default 3. Use more after big changes."))), null),
        ("game_camera", "camera",
         "Set the RTS camera (no arguments: read it). Either aim at a ship: ship + bearing (where the camera stands: 0 ahead of the bow, " +
         "90 starboard, 180 astern, 270 port) + distance + pitch (negative looks down) + optional offset [ahead, up, starboard] metres from " +
         "the ship's centre; or give focus [x,y,z] with yaw/distance/pitch, or focus + from [x,y,z] (camera position).",
         P(("ship", S("Ship name, display name, part of either, or index from game_ships.")),
           ("bearing", N("Degrees around the ship, relative to its bow.")),
           ("offset", A("Focus offset [ahead, up, starboard] in metres, in the ship's frame.")),
           ("focus", A("World focus point [x, y, z].")),
           ("from", A("World camera position [x, y, z]; sets yaw, pitch and distance.")),
           ("yaw", N("RTS yaw in degrees (world).")),
           ("distance", N("Metres from focus to camera.")),
           ("pitch", N("Degrees; negative looks down. Omit to keep, or auto_pitch=true for the game's height-based pitch.")),
           ("auto_pitch", B("Use the RTS pitch for the distance.")),
           ("follow", B("With ship: keep the camera on the ship as it sails (until the next game_camera call). Default false.")),
           ("fov", N("Vertical field of view in degrees.")),
           ("hold_height", B("Keep the focus height (default true; false lets the rig ease it back to sea level)."))), null),
        ("game_ships", "ships", "List ships: name, display name, node path, model, side, position, heading, speed, length, rig deploy groups.", P(), null),
        ("game_tree", "tree", "List the scene tree under a node.",
         P(("path", S("Node: \"/root/...\", \"ship:<name>[/Sub/Path]\" or a node name (default /root).")),
           ("depth", N("Levels, default 2, max 8.")), ("type", S("Only nodes of this class, e.g. MeshInstance3D.")), ("max", N("Max lines, default 200."))), null),
        ("game_get", "get", "Read values of a node (default: its script values plus position).",
         P(("path", S("Node: \"/root/...\", \"ship:<name>[/Sub/Path]\" or a node name.")),
           ("props", A("Property names, e.g. [\"Speed\", \"global_position\", \"material_override:albedo_color\"]."))), new[] { "path" }),
        ("game_set", "set", "Set one value on a node, live (bool, number, string, [x,y,z], [r,g,b,a]).",
         P(("path", S("Node path as in game_get.")), ("prop", S("Property name.")), ("value", Any("New value."))), new[] { "path", "prop", "value" }),
        ("game_rig", "rig", "Move a ship's model rig part (doors, elevators, hangar...) 0-1. Without group/value lists the groups.",
         P(("ship", S("Ship name.")), ("group", S("Deploy group, e.g. Hangar.")), ("value", N("0 closed .. 1 open.")), ("instant", B("Jump instead of moving."))), new[] { "ship" }),
        ("game_settings_find", "settings_find", "Find Tuning settings (the F1 screen's .tres files): file, field, value, unit, range.",
         P(("query", S("Text to match in field, label, group, help or file title.")), ("file", S("Only this file (res:// path, title or file name).")), ("max", N("Max results, default 60."))), null),
        ("game_settings_set", "settings_set",
         "Change a Tuning setting live in the running game. Never saved to the file (Takeru fills in tuning numbers himself). Use to step through values in one run.",
         P(("file", S("Settings file: res:// path, title or file name.")), ("field", S("Field name or label.")), ("value", Any("New value."))), new[] { "file", "field", "value" }),
        ("game_settings_revert", "settings_revert", "Put Tuning settings back to the values in their files.", P(("file", S("Only this file (default all)."))), null),
        ("game_wait", "wait", "Let the game run for some seconds (game time keeps going) and report frame times over that window: avg, p50, p95, p99, max, 1% low.",
         P(("seconds", N("0.05-30, default 1."))), null),
        ("game_time_scale", "time_scale", "Slow down or speed up game time, 0.05-4 (never 0: game time keeps going). No value: read it.",
         P(("value", N("New time scale."))), null),
        ("game_ship_review", "review",
         "Standard ship review in one call: puts one ship through the fixed shot set (port/starboard bow and stern quarters, beams, " +
         "bow, stern, top, three close-quarters views, waterline, bow waterline, underwater show-through, RTS 300 m and 600 m, far LOD), " +
         "then the class's reference-photo angles (each saved with a reference|game side-by-side and a 50% overlay), its detail shots " +
         "(rig states from ships/review/classes/<class>.json) and one shot per deploy group plus every mount trained. The ship is held " +
         "stopped. Returns the list of files and shows you a contact sheet of all shots (and a reference sheet). Pictures go to " +
         "captures/mcp/review/<class>/<tag>/. Without ship: lists the review classes. A class with a sandbox flag needs that flag at " +
         "launch for its full fit (e.g. game_launch args \"--zumwalt --sandbox\"); other classes are spawned in open water.",
         P(("ship", S("Class (zumwalt, ddg51, ...), res:// model path, or ship name/index from game_ships. Empty = list classes.")),
           ("tag", S("Round name, e.g. \"zw10\" (folder name). Default r1.")),
           ("sets", S("Comma list of standard, ref, detail, rig. Default all.")),
           ("only", A("Only shots whose name contains one of these, e.g. [\"hangar\", \"bow\"].")),
           ("speed_kn", N("Hold the ship at this speed during the review (default 0, stopped).")),
           ("png", B("Save PNG instead of JPEG (quality 92). Default false.")),
           ("wait_frames", N("Frames rendered after each camera move, default 10.")),
           ("show", B("Return the contact sheets as pictures. Default true."))), null),
        ("game_key", "key", "Press and release a key in the game (e.g. M for crew, F1 Tuning).",
         P(("key", S("Godot key name: M, F1, Space, Escape, Up, Key1...")), ("shift", B("")), ("ctrl", B("")), ("alt", B("")), ("hold_ms", N("Hold time, default 60."))), new[] { "key" }),
    };

    public static JsonArray List()
    {
        var arr = new JsonArray();
        foreach (var d in Defs)
        {
            var schema = new JsonObject { ["type"] = "object", ["properties"] = d.props.DeepClone() };
            if (d.req != null) schema["required"] = new JsonArray(d.req.Select(r => (JsonNode)r).ToArray());
            arr.Add(new JsonObject { ["name"] = d.name, ["description"] = d.desc, ["inputSchema"] = schema });
        }
        return arr;
    }

    /// <summary>The in-game tool behind a forwarded MCP tool, or null.</summary>
    public static string Forwarded(string name) => Defs.FirstOrDefault(d => d.name == name).game;

    private static JsonObject P(params (string k, JsonObject v)[] ps)
    {
        var o = new JsonObject();
        foreach (var (k, v) in ps) o[k] = v;
        return o;
    }
    private static JsonObject S(string d) => new() { ["type"] = "string", ["description"] = d };
    private static JsonObject N(string d) => new() { ["type"] = "number", ["description"] = d };
    private static JsonObject B(string d) => new() { ["type"] = "boolean", ["description"] = d };
    private static JsonObject A(string d) => new() { ["type"] = "array", ["description"] = d };
    private static JsonObject O(string d) => new() { ["type"] = "object", ["description"] = d };
    private static JsonObject Any(string d) => new() { ["description"] = d };
}
