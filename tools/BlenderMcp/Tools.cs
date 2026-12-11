using System.Text.Json.Nodes;

namespace BlenderMcp;

/// <summary>The tool list Claude sees. Fixed, so it is there when Claude Code starts (before Blender runs).</summary>
public static class Tools
{
    public const string Instructions =
        "Drive Takeru's own Blender on this PC. blender_launch opens it (a window he can watch, or background) with an optional " +
        ".blend from the repo; blender_exec runs Python in that live session (modelling, checks), blender_run_script runs a repo " +
        "script (render_refs.py, sweep_check.py, geom_check.py...) inside it, blender_view / blender_screenshot show you the window, " +
        "blender_render renders a same-angle view to captures/blender/. blender_build runs a ship's build.sh (geometry, textures, " +
        "AO bake with the per-part bake cache on the GPU, glTF install) as a background job; blender_job waits for it. " +
        "Ship space: +Y bow, +X starboard, +Z up; bearing 0 = ahead, 90 = starboard. Close Blender (blender_stop) before FPS checks.";

    private static readonly (string name, string tool, int timeout, string desc, JsonObject props, string[] req)[] Defs =
    {
        ("blender_launch", null, 0,
         "Open Blender with the Claude listener. One session at a time. It closes itself after idle_timeout_min without tool calls " +
         "(unsaved work is saved as a copy in captures/blender/autosave first) and when this Claude session ends.",
         P(("file", S("Optional .blend in the repo (e.g. tools/blender/zumwalt/zumwalt.blend: geometry only, untextured), or the exported .gltf (assets/ships/zumwalt/zumwalt.gltf: textured, as in game).")),
           ("background", B("Run without a window (-b). Default false: a normal window Takeru can watch and use.")),
           ("idle_timeout_min", N("Close after this many minutes without tool calls, 5-240, default 30.")),
           ("tag", S("Short name for the log file (captures/logs/blender-<tag>-<time>.log)."))), null),
        ("blender_stop", null, 0, "Close Blender. Unsaved changes are saved as a copy in captures/blender/autosave unless save=true saves the file itself.",
         P(("save", B("Save the open file first.")), ("force", B("End the process at once (unsaved changes lost)."))), null),
        ("blender_log", null, 0, "Show the end of Blender's console output.",
         P(("lines", N("How many lines, default 60.")), ("grep", S("Only lines containing this text."))), null),
        ("blender_build", null, 0,
         "Run tools/blender/<ship>/build.sh with this Blender as a background job: geometry, textures (skipped when unchanged), " +
         "AO bake (only changed parts, bake cache in out/ao_cache, GPU), far LOD, glTF export and install into assets/ships/<ship>. " +
         "Waits wait_sec, then reports progress; blender_job waits more. If the " +
         "window has that ship's .blend open, it is reloaded afterwards (changes made in the window are saved as a copy in captures/blender/autosave first).",
         P(("ship", S("Folder under tools/blender, e.g. zumwalt.")),
           ("notex", B("Skip textures (build.sh notex).")),
           ("ao_size", N("AO atlas size (AO_SIZE), default from build.sh (4096).")),
           ("ao_samples", N("AO samples (AO_SAMPLES), default from build.sh.")),
           ("ao_full", B("Force a full AO bake (AO_FULL=1).")),
           ("reload", B("Reload the ship's .blend in the window afterwards, default true.")),
           ("wait_sec", N("Seconds to wait before reporting, 0-600, default 60."))), new[] { "ship" }),
        ("blender_job", null, 0, "Wait for or check the build job: key lines (bake cache, timings, errors) and the last lines.",
         P(("wait_sec", N("Seconds to wait for it to finish, 0-600, default 60.")), ("lines", N("Last lines to show, default 15.")),
           ("cancel", B("Stop the build."))), null),

        ("blender_status", "status", 30, "File, unsaved changes, object and triangle counts, render engine, Blender version.", P(), null),
        ("blender_scene", "scene", 60, "List objects: name, type, parent, world location, triangles, materials, size, custom properties.",
         P(("filter", S("Name pattern, e.g. \"Socket_*\" or \"*_Train\".")), ("type", S("MESH, EMPTY, CAMERA, LIGHT...")),
           ("max", N("Max objects, default 200."))), null),
        ("blender_exec", "exec", 300,
         "Run Python in the live Blender session (bpy, C = context, D = data; variables persist between calls). Set `result` to return " +
         "a value; print() output comes back too. Runs on Blender's main thread: the window is busy until it finishes.",
         P(("code", S("Python source.")), ("timeout_sec", N("Seconds to wait for the answer, default 300 (the code keeps running in Blender if this runs out)."))),
         new[] { "code" }),
        ("blender_run_script", "run_script", 1800,
         "Run a repo script under tools/ inside the live session, like `blender --python script.py -- args` (cwd = the script's folder). " +
         "For checks and renders on the open file (render_refs.py, sweep_check.py, geom_check.py). Use blender_build for full ship builds.",
         P(("path", S("Script path from the repo root, e.g. tools/blender/zumwalt/sweep_check.py.")), ("args", A("Arguments after --.")),
           ("timeout_sec", N("Seconds to wait, default 1800."))), new[] { "path" }),
        ("blender_open", "open", 300, "Open a .blend from the repo, or a .gltf/.glb into a fresh empty scene (textured, as exported). Replaces the open file; save first if needed.",
         P(("path", S("e.g. tools/blender/renhai/renhai.blend or assets/ships/renhai/renhai.gltf."))), new[] { "path" }),
        ("blender_save", "save", 300, "Save the open file, or save to a path in the repo (copy=true by default keeps the open file's name).",
         P(("path", S("Optional .blend path in the repo.")), ("copy", B("With path: save a copy (default true)."))), null),
        ("blender_view", "view", 30,
         "Point the 3D viewport (window only) at the model or one object, like the game camera: bearing 0 ahead of the bow, 90 starboard, " +
         "180 astern, 270 port; pitch negative looks down. Default: whole model from the starboard quarter.",
         P(("object", S("Frame this object (and its children); default all visible meshes.")),
           ("bearing", N("Degrees around the model, default 135.")), ("pitch", N("Degrees, default -20.")),
           ("distance", N("Metres from focus (default fits the model).")), ("focus", A("World focus [x,y,z].")),
           ("offset", A("Added to the focus [x,y,z].")), ("from", A("Camera position [x,y,z] instead of bearing/pitch/distance.")),
           ("shading", S("SOLID, MATERIAL or RENDERED."))), null),
        ("blender_screenshot", "screenshot", 60,
         "Grab Blender's window (or just the 3D viewport) as Takeru sees it, after the next redraw (waits while shaders compile). Saves a PNG under captures/blender/[folder]/<name>.png and returns a JPEG.",
         P(("name", S("File name without extension.")), ("folder", S("Sub folder under captures/blender, e.g. \"zumwalt/r2\".")),
           ("viewport_only", B("Only the 3D viewport.")), ("show", B("Return the image, default true.")), ("max_width", N("JPEG width, default 1280."))), null),
        ("blender_render", "render", 900,
         "Render a view to captures/blender/[folder]/<name>.png (works in background mode too) and return a JPEG. Framing like blender_view, " +
         "or use_scene_camera. Use for same-angle reference renders and look checks; in-game pictures still come from the game.",
         P(("name", S("File name without extension.")), ("folder", S("Sub folder under captures/blender.")),
           ("engine", S("WORKBENCH, EEVEE or CYCLES (default: the scene's).")), ("samples", N("Eevee/Cycles samples.")),
           ("resolution", S("WxH, default 1600x900.")), ("lens", N("Focal length mm, default 50.")),
           ("object", S("Frame this object.")), ("bearing", N("Default 135.")), ("pitch", N("Default -20.")), ("distance", N("Metres.")),
           ("focus", A("[x,y,z]")), ("offset", A("[x,y,z]")), ("from", A("Camera position [x,y,z].")),
           ("use_scene_camera", B("Use the scene's camera instead.")), ("lighting", S("auto (default: a sun and grey sky when the scene has no lights, as in the build .blend files) or scene.")),
           ("margin", N("Framing margin, default 1.08.")), ("show", B("Return the image, default true.")),
           ("max_width", N("JPEG width, default 1280.")), ("timeout_sec", N("Seconds to wait, default 900."))), null),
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

    /// <summary>The listener tool behind a forwarded MCP tool and its default wait, or (null, 0).</summary>
    public static (string tool, int timeout) Forwarded(string name)
    {
        var d = Defs.FirstOrDefault(x => x.name == name);
        return (d.tool, d.timeout);
    }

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
}
