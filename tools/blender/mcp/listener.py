# Blender side of the Claude Code Blender link (tools/BlenderMcp bridge, docs/workflows/blender-mcp.md).
# Started by the bridge as:  blender [-b] [file.blend] --python tools/blender/mcp/listener.py
# with NW_BLMCP_PORT / NW_BLMCP_TOKEN / NW_BLMCP_ROOT in the environment. Without them it does nothing, so running
# Blender normally never opens a port.
#
# A thread accepts one JSON line per connection on 127.0.0.1 (token checked), and the request runs on Blender's main
# thread (bpy is not thread safe): from a timer in a normal window, or from a loop in background (-b) mode.
# "ping" is answered by the thread itself, so the bridge can see what a long call (render, script) is doing.
import bpy
import base64, contextlib, hmac, io, json, math, os, queue, runpy, socket, sys, tempfile, threading, time, traceback, uuid

PORT = int(os.environ.get("NW_BLMCP_PORT", "0") or 0)
TOKEN = os.environ.get("NW_BLMCP_TOKEN", "")
ROOT = os.path.realpath(os.environ.get("NW_BLMCP_ROOT", os.getcwd()))
OUT = os.path.join(ROOT, "captures", "blender")
BACKGROUND = bpy.app.background

_q = queue.Queue()
_busy = {"tool": None, "since": 0.0}
_quit = threading.Event()
_ns = {}   # blender_exec namespace, kept between calls
_touched = [False]   # exec/run_script since the last load or save (background mode keeps no is_dirty)


def log(*a):
    print("[BlenderMcp]", *a, flush=True)


# ---------------------------------------------------------------------------------------------------- helpers

def _inside(path, base=ROOT):
    p = os.path.realpath(path if os.path.isabs(path) else os.path.join(ROOT, path))
    if os.path.commonpath([p, os.path.realpath(base)]) != os.path.realpath(base):
        raise ValueError(f"path must be inside {base}: {path}")
    return p


def _safe_name(s, what):
    if not s or len(s) > 60 or any(c not in "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789._-" for c in s):
        raise ValueError(f"{what}: letters, digits, '.', '_', '-' only (max 60)")
    return s


def _out_png(name, folder):
    _safe_name(name, "name")
    sub = ""
    if folder:
        parts = folder.replace("\\", "/").strip("/").split("/")
        for p in parts:
            _safe_name(p, "folder")
        sub = os.path.join(*parts)
    d = os.path.join(OUT, sub)
    os.makedirs(d, exist_ok=True)
    return os.path.join(d, name + ".png")


def _jpeg_b64(png, max_w):
    """Downscaled JPEG of a PNG for the reply (the PNG on disk stays full size)."""
    img = bpy.data.images.load(png, check_existing=False)
    try:
        w, h = img.size
        if w > max_w:
            img.scale(int(max_w), max(1, int(h * max_w / w)))
        tmp = os.path.join(tempfile.gettempdir(), f"blmcp_{uuid.uuid4().hex}.jpg")
        img.filepath_raw = tmp
        img.file_format = "JPEG"
        img.save(filepath=tmp, quality=85)
        with open(tmp, "rb") as f:
            data = f.read()
        os.remove(tmp)
        return base64.b64encode(data).decode()
    finally:
        bpy.data.images.remove(img)


def _window():
    if BACKGROUND:
        return None
    wm = bpy.context.window_manager
    return wm.windows[0] if wm and wm.windows else None


def _view3d():
    win = _window()
    if not win:
        return None, None, None
    best = None
    for area in win.screen.areas:
        if area.type == "VIEW_3D":
            if best is None or area.width * area.height > best.width * best.height:
                best = area
    if not best:
        return win, None, None
    region = next((r for r in best.regions if r.type == "WINDOW"), None)
    return win, best, region


def _meshes(visible_only=True):
    return [o for o in bpy.context.scene.objects if o.type == "MESH" and (not visible_only or o.visible_get())]


def _bbox(objs):
    from mathutils import Vector
    lo = Vector((1e18,) * 3); hi = Vector((-1e18,) * 3)
    for o in objs:
        for c in o.bound_box:
            w = o.matrix_world @ Vector(c)
            lo = Vector(map(min, lo, w)); hi = Vector(map(max, hi, w))
    if lo.x > hi.x:
        return Vector((0, 0, 0)), Vector((0, 0, 0))
    return lo, hi


def _framing(a):
    """Camera position, rotation and distance from ship-style arguments. Ship space: +Y bow, +X starboard, +Z up.
    bearing: where the camera stands (0 ahead, 90 starboard, 180 astern, 270 port); pitch < 0 looks down."""
    from mathutils import Vector
    target = a.get("object")
    if target:
        ob = bpy.data.objects.get(target)
        if ob is None:
            raise ValueError(f"no object named {target}")
        objs = [ob] + [c for c in ob.children_recursive if c.type == "MESH"]
    else:
        objs = _meshes()
    lo, hi = _bbox(objs)
    focus = Vector(a["focus"]) if a.get("focus") else (lo + hi) / 2
    if a.get("offset"):
        focus += Vector(a["offset"])
    size = max((hi - lo).length, 1.0)
    dist = float(a.get("distance") or size * 1.1)
    b = math.radians(float(a.get("bearing", 135)))
    p = math.radians(float(a.get("pitch", -20)))
    d = Vector((math.sin(b) * math.cos(p), math.cos(b) * math.cos(p), -math.sin(p)))
    if a.get("from"):
        pos = Vector(a["from"])
        dist = (pos - focus).length
    else:
        pos = focus + d * dist
    rot = (focus - pos).to_track_quat("-Z", "Y")
    return pos, rot, dist, focus


# ---------------------------------------------------------------------------------------------------- tools

def t_status(a):
    sc = bpy.context.scene
    return {
        "blender": bpy.app.version_string,
        "background": BACKGROUND,
        "file": bpy.data.filepath or "(unsaved)",
        "unsaved_changes": bpy.data.is_dirty or _touched[0],
        "scene": sc.name,
        "engine": sc.render.engine,
        "objects": len(sc.objects),
        "meshes": len([o for o in sc.objects if o.type == "MESH"]),
        "triangles": sum(sum(len(p.vertices) - 2 for p in o.data.polygons) for o in sc.objects if o.type == "MESH"),
        "selected": [o.name for o in bpy.context.selected_objects][:30] if hasattr(bpy.context, "selected_objects") else [],
        "frame": sc.frame_current,
        "root": ROOT,
    }


def t_scene(a):
    import fnmatch
    pat = a.get("filter") or "*"
    typ = (a.get("type") or "").upper()
    mx = int(a.get("max") or 200)
    rows = []
    for o in bpy.context.scene.objects:
        if not fnmatch.fnmatchcase(o.name, pat) or (typ and o.type != typ):
            continue
        r = {"name": o.name, "type": o.type, "parent": o.parent.name if o.parent else None,
             "loc": [round(v, 3) for v in o.matrix_world.translation], "visible": o.visible_get()}
        if o.type == "MESH":
            r["tris"] = sum(len(p.vertices) - 2 for p in o.data.polygons)
            r["materials"] = [m.name for m in o.data.materials if m][:8]
            r["dims"] = [round(v, 3) for v in o.dimensions]
        if len(o.keys()):
            r["props"] = {k: (o[k] if isinstance(o[k], (int, float, str)) else str(o[k])) for k in o.keys() if not k.startswith("_")}
        rows.append(r)
        if len(rows) >= mx:
            break
    return {"count": len(rows), "objects": rows}


def _capture_run(fn):
    out = io.StringIO()
    err = None
    with contextlib.redirect_stdout(out), contextlib.redirect_stderr(out):
        try:
            fn()
        except SystemExit as e:
            if e.code not in (None, 0):
                err = f"SystemExit({e.code})"
        except Exception:
            err = traceback.format_exc()
    text = out.getvalue()
    if len(text) > 20000:
        text = "...(cut)...\n" + text[-20000:]
    return text, err


def t_exec(a):
    code = a.get("code") or ""
    _ns.setdefault("bpy", bpy)
    _ns["C"] = bpy.context
    _ns["D"] = bpy.data
    _ns.pop("result", None)
    _touched[0] = True
    text, err = _capture_run(lambda: exec(compile(code, "<blender_exec>", "exec"), _ns))
    res = _ns.get("result")
    try:
        json.dumps(res)
    except TypeError:
        res = repr(res)
    return {"output": text, "result": res, "error": err}


def t_run_script(a):
    path = _inside(a.get("path") or "", os.path.join(ROOT, "tools"))
    if not path.endswith(".py") or not os.path.isfile(path):
        raise ValueError("path must be an existing .py file under tools/")
    args = [str(x) for x in (a.get("args") or [])]
    old_argv, old_path, old_cwd = sys.argv, list(sys.path), os.getcwd()
    sys.argv = [path] + args
    _touched[0] = True
    sys.path.insert(0, os.path.dirname(path))
    os.chdir(os.path.dirname(path))
    try:
        text, err = _capture_run(lambda: runpy.run_path(path, run_name="__main__"))
    finally:
        sys.argv, sys.path[:] = old_argv, old_path
        os.chdir(old_cwd)
    return {"output": text, "error": err, "file": bpy.data.filepath}


def t_open(a):
    path = _inside(a.get("path") or "")
    if not path.endswith(".blend") or not os.path.isfile(path):
        raise ValueError("path must be an existing .blend file in the repo")
    win = _window()
    if win:
        with bpy.context.temp_override(window=win):
            bpy.ops.wm.open_mainfile(filepath=path, load_ui=False)
    else:
        bpy.ops.wm.open_mainfile(filepath=path)
    return t_status({})


def t_save(a):
    p = a.get("path")
    if p:
        path = _inside(p)
        if not path.endswith(".blend"):
            raise ValueError("path must end in .blend")
        os.makedirs(os.path.dirname(path), exist_ok=True)
        bpy.ops.wm.save_as_mainfile(filepath=path, copy=bool(a.get("copy", True)))
        return {"saved": path, "copy": bool(a.get("copy", True))}
    if not bpy.data.filepath:
        raise ValueError("the file has never been saved: give a path")
    bpy.ops.wm.save_mainfile()
    return {"saved": bpy.data.filepath}


def t_view(a):
    win, area, region = _view3d()
    if not area:
        raise ValueError("no 3D viewport (background mode has no window: use blender_render)")
    pos, rot, dist, focus = _framing(a)
    r3d = area.spaces.active.region_3d
    r3d.view_perspective = "PERSP"
    r3d.view_location = focus
    r3d.view_rotation = rot
    r3d.view_distance = dist
    sh = a.get("shading")
    if sh:
        area.spaces.active.shading.type = sh.upper()
    area.tag_redraw()
    return {"focus": list(focus), "distance": dist}


def t_render(a):
    sc = bpy.context.scene
    png = _out_png(a.get("name") or "render", a.get("folder"))
    r = sc.render
    keep = dict(engine=r.engine, x=r.resolution_x, y=r.resolution_y, pct=r.resolution_percentage, cam=sc.camera,
                fmt=r.image_settings.file_format, film=r.film_transparent)
    keep_samples = sc.cycles.samples if hasattr(sc, "cycles") else None
    eng = (a.get("engine") or "").upper()
    eng = {"WORKBENCH": "BLENDER_WORKBENCH", "EEVEE": "BLENDER_EEVEE", "CYCLES": "CYCLES"}.get(eng, eng)
    cam_ob = None
    try:
        if eng:
            r.engine = eng
        res = a.get("resolution") or "1600x900"
        r.resolution_x, r.resolution_y = (int(v) for v in res.lower().split("x"))
        r.resolution_percentage = 100
        r.image_settings.file_format = "PNG"
        if a.get("samples") and r.engine == "CYCLES":
            sc.cycles.samples = int(a["samples"])
        if a.get("samples") and r.engine == "BLENDER_EEVEE":
            sc.eevee.taa_render_samples = int(a["samples"])
        if not (a.get("use_scene_camera") and sc.camera):
            pos, rot, dist, focus = _framing(a)
            cd = bpy.data.cameras.new("MCP_Cam")
            cd.lens = float(a.get("lens") or 50)
            cd.clip_end = max(1000.0, dist * 4)
            cam_ob = bpy.data.objects.new("MCP_Cam", cd)
            sc.collection.objects.link(cam_ob)
            cam_ob.location = pos
            cam_ob.rotation_mode = "QUATERNION"
            cam_ob.rotation_quaternion = rot
            sc.camera = cam_ob
        t = time.time()
        r.filepath = png
        bpy.ops.render.render(write_still=True)
        secs = time.time() - t
    finally:
        r.engine, r.resolution_x, r.resolution_y, r.resolution_percentage = keep["engine"], keep["x"], keep["y"], keep["pct"]
        r.image_settings.file_format = keep["fmt"]
        sc.camera = keep["cam"]
        if keep_samples is not None:
            sc.cycles.samples = keep_samples
        if cam_ob:
            cd = cam_ob.data
            bpy.data.objects.remove(cam_ob)
            bpy.data.cameras.remove(cd)
    out = {"png": os.path.relpath(png, ROOT), "seconds": round(secs, 1), "engine": eng or keep["engine"]}
    if a.get("show", True):
        out["_image"] = _jpeg_b64(png, int(a.get("max_width") or 1280))
    return out


def t_screenshot(a):
    win = _window()
    if not win:
        raise ValueError("no window in background mode: use blender_render")
    png = _out_png(a.get("name") or "screen", a.get("folder"))
    if a.get("viewport_only"):
        w, area, region = _view3d()
        with bpy.context.temp_override(window=win, screen=win.screen, area=area, region=region):
            bpy.ops.screen.screenshot_area(filepath=png)
    else:
        with bpy.context.temp_override(window=win, screen=win.screen):
            bpy.ops.screen.screenshot(filepath=png)
    out = {"png": os.path.relpath(png, ROOT)}
    if a.get("show", True):
        out["_image"] = _jpeg_b64(png, int(a.get("max_width") or 1280))
    return out


def t_quit(a):
    _quit.set()
    if not BACKGROUND:
        def _q():
            win = _window()
            if win:
                with bpy.context.temp_override(window=win):
                    bpy.ops.wm.quit_blender()
            else:
                bpy.ops.wm.quit_blender()
        bpy.app.timers.register(_q, first_interval=0.2)
    return {"quitting": True}


TOOLS = {"status": t_status, "scene": t_scene, "exec": t_exec, "run_script": t_run_script, "open": t_open,
         "save": t_save, "view": t_view, "render": t_render, "screenshot": t_screenshot, "quit": t_quit}


# ---------------------------------------------------------------------------------------------------- plumbing

def _run(req):
    tool = req.get("tool")
    fn = TOOLS.get(tool)
    if fn is None:
        return {"ok": False, "error": f"unknown tool {tool}"}
    _busy["tool"], _busy["since"] = tool, time.time()
    try:
        data = fn(req.get("args") or {})
        img = data.pop("_image", None) if isinstance(data, dict) else None
        res = {"ok": True, "data": data}
        if img:
            res["image_jpeg_b64"] = img
        return res
    except Exception as e:
        log("error in", tool, traceback.format_exc())
        return {"ok": False, "error": f"{type(e).__name__}: {e}"}
    finally:
        _busy["tool"] = None


def _pump():
    while True:
        try:
            req, box, ev = _q.get_nowait()
        except queue.Empty:
            break
        box["res"] = _run(req)
        ev.set()
    return None if _quit.is_set() else 0.1


def _client(conn):
    with conn:
        try:
            conn.settimeout(10)
            buf = b""
            while not buf.endswith(b"\n") and len(buf) < 4_000_000:
                chunk = conn.recv(65536)
                if not chunk:
                    return
                buf += chunk
            req = json.loads(buf.decode("utf-8"))
            if not isinstance(req, dict) or not hmac.compare_digest(str(req.get("token", "")), TOKEN):
                return   # wrong or missing token: drop without an answer
            conn.settimeout(None)
            if req.get("tool") == "ping":
                b = _busy["tool"]
                res = {"ok": True, "data": {"busy": b, "busy_s": round(time.time() - _busy["since"], 1) if b else 0}}
            else:
                box, ev = {}, threading.Event()
                _q.put((req, box, ev))
                ev.wait()
                res = box["res"]
            conn.sendall((json.dumps(res) + "\n").encode("utf-8"))
        except Exception:
            pass


def _accept(srv):
    while not _quit.is_set():
        try:
            conn, _ = srv.accept()
        except OSError:
            break
        threading.Thread(target=_client, args=(conn,), daemon=True).start()


@bpy.app.handlers.persistent
def _clean(*args):
    path = args[0] if args and isinstance(args[0], str) else None
    if path and bpy.data.filepath and os.path.normcase(os.path.abspath(path)) != os.path.normcase(bpy.data.filepath):
        return   # a copy was saved: the open file still has the changes
    _touched[0] = False


def main():
    if not PORT or len(TOKEN) < 32:
        return   # not started by the bridge: stay a normal Blender
    bpy.app.handlers.load_post.append(_clean)
    bpy.app.handlers.save_post.append(_clean)
    srv = socket.socket(socket.AF_INET, socket.SOCK_STREAM)
    srv.bind(("127.0.0.1", PORT))
    srv.listen(8)
    threading.Thread(target=_accept, args=(srv,), daemon=True).start()
    log(f"listening on 127.0.0.1:{PORT} (background={BACKGROUND}, root={ROOT})")
    if BACKGROUND:
        while not _quit.is_set():
            _pump()
            time.sleep(0.05)
        time.sleep(0.5)   # let the last answer go out
        srv.close()
        log("quit")
    else:
        bpy.app.timers.register(_pump, first_interval=0.1, persistent=True)


main()
