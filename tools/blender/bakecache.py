# Incremental AO baking for the ship builds: only parts whose geometry changed (and their neighbours within the
# AO distance) are re-baked; every other part keeps its pixels from the last bake.
#
# How it works
#   1. Stable atlas: every mesh gets its own square tile in the UV2 atlas, sized by its surface area (same texel
#      density for all parts) and remembered in <cache>/layout.json. Its UV islands are packed inside that tile
#      only, so changing one part never moves another part's UVs.
#   2. Change detection: a hash of each part's world-space geometry. A part is dirty when its hash or tile changed,
#      when it is new, or when it sits within the AO distance of a part that changed or was removed.
#   3. Bake: the previous raw AO (<cache>/ao_raw.png) is loaded, the dirty tiles are cleared to white, and Cycles
#      bakes only the selected dirty parts (all parts still occlude). The raw result is cached again.
# A part that grew past its tile gets a new tile in free space, at a lower texel density if it must (down to 40%);
# only if even that does not fit is the layout rebuilt and the whole ship baked once. Delete <cache> (or pass full=True) to force a full bake.
#
# Use from a ship's finish.py:
#     import bakecache
#     bakecache.layout_uv2(meshes, AO_SIZE, CACHE)               # instead of smart_project + pack_islands on all
#     raw = bakecache.bake_ao(meshes, AO, CACHE, distance=3.0)  # instead of bpy.ops.object.bake(...)
import bpy, bmesh, os, json, hashlib, math
import numpy as np

PAD = 8          # pixels of padding inside each tile (bake margin must stay below this)
CELL = 8         # occupancy grid resolution in pixels
FILL = 0.72      # share of the atlas the tiles fill on a fresh layout (shrinks until all fit)


def _geom_hash(ob):
    me = ob.data
    n = len(me.vertices)
    co = np.empty(n * 3, dtype=np.float64)
    me.vertices.foreach_get("co", co)
    co = co.reshape(-1, 3)
    mw = np.array(ob.matrix_world)
    w = co @ mw[:3, :3].T + mw[:3, 3]
    h = hashlib.sha1(np.round(w, 3).astype(np.float32).tobytes())
    lv = np.empty(len(me.loops), dtype=np.int32)
    me.loops.foreach_get("vertex_index", lv)
    h.update(lv.tobytes())
    ls = np.empty(len(me.polygons), dtype=np.int32)
    me.polygons.foreach_get("loop_total", ls)
    h.update(ls.tobytes())
    return h.hexdigest(), (w.min(0).tolist(), w.max(0).tolist()) if n else ([0, 0, 0], [0, 0, 0])


CELL_M = 3.0     # world grid for change detection (m): a part is re-baked only near the cells whose geometry changed


def _cell_sig(ob):
    """{"i,j,k": short hash of the part's world vertices in that CELL_M cube}. Lets a change to one end of a
    ship-long part (rails, deck fittings) dirty only its neighbours there, not every part inside its bounding box."""
    me = ob.data
    n = len(me.vertices)
    if not n:
        return {}
    co = np.empty(n * 3, dtype=np.float64)
    me.vertices.foreach_get("co", co)
    mw = np.array(ob.matrix_world)
    w = np.round(co.reshape(-1, 3) @ mw[:3, :3].T + mw[:3, 3], 3)
    c = np.floor(w / CELL_M).astype(np.int64)
    keys, inv = np.unique(c, axis=0, return_inverse=True)
    inv = inv.reshape(-1)
    order = np.lexsort((w[:, 2], w[:, 1], w[:, 0], inv))
    w, inv = w[order], inv[order]
    cuts = np.searchsorted(inv, np.arange(len(keys) + 1))
    return {"%d,%d,%d" % tuple(k): hashlib.sha1(w[cuts[i]:cuts[i + 1]].astype(np.float32).tobytes()).hexdigest()[:10]
            for i, k in enumerate(keys)}


def _area(ob):
    mw = ob.matrix_world
    bm = bmesh.new(); bm.from_mesh(ob.data); bm.transform(mw)
    a = sum(f.calc_area() for f in bm.faces)
    bm.free()
    return max(a, 1e-4)


class _Grid:
    def __init__(self, size):
        self.n = size // CELL
        self.occ = np.zeros((self.n, self.n), dtype=bool)

    def mark(self, r):
        x, y, s = (v // CELL for v in r[:3])
        self.occ[y:y + s, x:x + s] = True

    def find(self, side):
        s = -(-side // CELL)
        if s > self.n:
            return None
        # integral image: first free s x s block scanning rows (top-left first keeps the atlas compact)
        ii = np.pad(self.occ.astype(np.int32).cumsum(0).cumsum(1), ((1, 0), (1, 0)))
        blk = ii[s:, s:] - ii[:-s, s:] - ii[s:, :-s] + ii[:-s, :-s]
        free = np.argwhere(blk == 0)
        if not len(free):
            return None
        y, x = free[0]
        return [int(x) * CELL, int(y) * CELL, s * CELL]


def _side(area, scale):
    return int(max(4 * CELL, math.ceil((math.sqrt(area) * scale + 2 * PAD) / CELL) * CELL))


def _pack_into_tile(ob, rect, size):
    """Smart-project this object alone, pack its islands into 0..1, then move them into its tile."""
    bpy.ops.object.select_all(action='DESELECT')
    ob.select_set(True)
    bpy.context.view_layer.objects.active = ob
    ob.data.uv_layers.active = ob.data.uv_layers["UV2"]
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=math.radians(50), island_margin=0.003, area_weight=0.0, scale_to_bounds=False)
    bpy.ops.uv.pack_islands(margin=0.004, rotate=True)
    bpy.ops.object.mode_set(mode='OBJECT')
    x, y, s = rect
    u0 = (x + PAD) / size; v0 = (y + PAD) / size; k = (s - 2 * PAD) / size
    uv = ob.data.uv_layers["UV2"].data
    a = np.empty(len(uv) * 2, dtype=np.float32)
    uv.foreach_get("uv", a)
    a = a.reshape(-1, 2)
    a[:, 0] = u0 + np.clip(a[:, 0], 0, 1) * k
    a[:, 1] = v0 + np.clip(a[:, 1], 0, 1) * k
    uv.foreach_set("uv", a.ravel())


def _load(cache):
    p = os.path.join(cache, "layout.json")
    if os.path.exists(p):
        with open(p) as f:
            return json.load(f)
    return None


def layout_uv2(meshes, size, cache, full=False):
    """Give every mesh a fixed tile and its own UV2 islands inside it. Returns the dirty set for bake_ao."""
    os.makedirs(cache, exist_ok=True)
    old = None if full else _load(cache)
    if old and old.get("size") != size:
        old = None
    areas = {ob.name: _area(ob) for ob in meshes}
    if old:
        scale = old["scale"]
    else:
        scale = math.sqrt(FILL * size * size / sum(areas.values()))
    tiles = {}
    grid = _Grid(size)
    relayout = old is None
    if old:
        for ob in meshes:                              # keep every tile that still fits its part
            t = old["parts"].get(ob.name)
            if t and _side(areas[ob.name], scale) <= t["rect"][2]:
                tiles[ob.name] = t["rect"]; grid.mark(t["rect"])
        for ob in sorted(meshes, key=lambda o: -areas[o.name]):
            if ob.name in tiles:
                continue
            # a new or grown part takes free space; if none is big enough, give it a smaller tile (down to 40% of the
            # texel density) before rebuilding the whole layout (Shucha sh6: a new boat part forced a full re-bake)
            k = 1.0
            r = grid.find(_side(areas[ob.name], scale))
            while r is None and k > 0.4:
                k *= 0.85
                r = grid.find(_side(areas[ob.name], scale * k))
            if r is None:
                relayout = True
                break
            if k < 1.0:
                print("bakecache: %s packed at %d%% texel density to keep the layout" % (ob.name, round(k * 100)))
            tiles[ob.name] = r; grid.mark(r)
    if relayout:
        print("bakecache: fresh atlas layout (full bake)")
        for _ in range(8):                             # shrink the density until everything fits
            tiles = {}; grid = _Grid(size); ok = True
            for ob in sorted(meshes, key=lambda o: -areas[o.name]):
                r = grid.find(_side(areas[ob.name], scale))
                if r is None:
                    ok = False; break
                tiles[ob.name] = r; grid.mark(r)
            if ok:
                break
            scale *= 0.9
        old = None
    # UV2 islands: reuse the cached ones for a part whose geometry and tile are unchanged (smart_project per part
    # is the slow step of a fresh layout), project and pack only the rest
    info = {ob.name: _geom_hash(ob) for ob in meshes}
    uvdir = os.path.join(cache, "uv2"); os.makedirs(uvdir, exist_ok=True)
    reused = 0
    for ob in meshes:
        f = os.path.join(uvdir, hashlib.sha1(ob.name.encode()).hexdigest()[:16] + ".npz")
        uv = ob.data.uv_layers["UV2"].data
        if os.path.exists(f):
            z = np.load(f)
            if str(z["hash"]) == info[ob.name][0] and z["rect"].tolist() == tiles[ob.name] and len(z["uv"]) == len(uv) * 2:
                uv.foreach_set("uv", z["uv"]); reused += 1
                continue
        _pack_into_tile(ob, tiles[ob.name], size)
        uv = ob.data.uv_layers["UV2"].data                 # edit-mode round trip reallocates the layer
        a = np.empty(len(uv) * 2, dtype=np.float32); uv.foreach_get("uv", a)
        np.savez(f, hash=info[ob.name][0], rect=np.array(tiles[ob.name]), uv=a)
    print("bakecache: UV2 reused for %d of %d parts" % (reused, len(meshes)))
    # dirty set: changed / new / moved tiles, plus neighbours of anything changed or removed
    # changed region: per CELL_M cell where a changed part's vertices differ (old states without cells fall back to
    # the part's bounding box, which for ship-long parts dirtied nearly everything)
    cells = {ob.name: _cell_sig(ob) for ob in meshes}
    changed_boxes, changed_cells, dirty = [], set(), set()
    for ob in meshes:
        h, box = info[ob.name]
        t = old["parts"].get(ob.name) if old else None
        if not t or t["hash"] != h or t["rect"] != tiles[ob.name]:
            dirty.add(ob.name)
            if t and "cells" in t:
                a, b = t["cells"], cells[ob.name]
                changed_cells |= {k for k in set(a) | set(b) if a.get(k) != b.get(k)}
            elif t:
                changed_boxes += [box, t["box"]]
            else:
                changed_cells |= set(cells[ob.name])           # new part: its own cells
    if old:
        for name, t in old["parts"].items():
            if name not in info:
                if "cells" in t:
                    changed_cells |= set(t["cells"])
                else:
                    changed_boxes.append(t["box"])
    state = {"size": size, "scale": scale,
             "parts": {ob.name: {"rect": tiles[ob.name], "hash": info[ob.name][0], "box": info[ob.name][1],
                                 "cells": cells[ob.name]} for ob in meshes},
             "dirty": sorted(dirty), "changed_boxes": changed_boxes, "changed_cells": sorted(changed_cells),
             "full": old is None}
    with open(os.path.join(cache, "layout.pending.json"), "w") as f:
        json.dump(state, f)
    return state


def _near(box, boxes, d):
    lo, hi = box
    for blo, bhi in boxes:
        if all(lo[i] - d <= bhi[i] and blo[i] <= hi[i] + d for i in range(3)):
            return True
    return False


def bake_ao(meshes, image, cache, distance=3.0, margin=4):
    """Bake AO into image for the dirty parts only (all parts when the layout is new). Returns raw pixels (N, 4)."""
    with open(os.path.join(cache, "layout.pending.json")) as f:
        st = json.load(f)
    size = st["size"]
    raw_p = os.path.join(cache, "ao_raw.png")
    names = {ob.name for ob in meshes}
    if st["full"] or not os.path.exists(raw_p):
        dirty = names
        base = np.ones((size * size, 4), dtype=np.float32)
    else:
        r = int(math.ceil(distance / CELL_M))
        hot = set()
        for k in st.get("changed_cells", []):                  # changed cells dilated by the AO distance
            i, j, l = map(int, k.split(","))
            hot |= {(i + a, j + b, l + c) for a in range(-r, r + 1) for b in range(-r, r + 1) for c in range(-r, r + 1)}
        def near_cells(n):
            return any(tuple(map(int, k.split(","))) in hot for k in st["parts"][n].get("cells", {}))
        dirty = set(st["dirty"]) | {n for n in names
                                    if _near(st["parts"][n]["box"], st["changed_boxes"], distance) or near_cells(n)}
        print("bakecache: %d changed cells" % len(st.get("changed_cells", [])))
        prev = bpy.data.images.load(raw_p)
        prev.colorspace_settings.name = 'Non-Color'
        base = np.array(prev.pixels[:], dtype=np.float32).reshape(-1, 4)
        bpy.data.images.remove(prev)
        img2 = base.reshape(size, size, 4)
        for n in dirty:                                # clear the dirty tiles so no stale pixels survive
            x, y, s = st["parts"][n]["rect"]
            img2[y:y + s, x:x + s, :3] = 1.0
    print("bakecache: baking %d of %d parts" % (len(dirty), len(names)))
    image.pixels.foreach_set(base.ravel()); image.update()
    if dirty:
        sc = bpy.context.scene
        sc.world.light_settings.distance = distance
        bpy.ops.object.select_all(action='DESELECT')
        sel = [ob for ob in meshes if ob.name in dirty]
        for ob in sel:
            ob.select_set(True)
        bpy.context.view_layer.objects.active = sel[0]
        bpy.ops.object.bake(type='AO', uv_layer="UV2", use_clear=False, margin=margin)
    raw = np.array(image.pixels[:], dtype=np.float32).reshape(-1, 4)
    # cache the raw bake, then commit the layout
    keep = image.filepath_raw, image.file_format
    image.filepath_raw = raw_p; image.file_format = 'PNG'; image.save()
    image.filepath_raw, image.file_format = keep
    st.pop("dirty"); st.pop("changed_boxes"); st["full"] = False
    with open(os.path.join(cache, "layout.json"), "w") as f:
        json.dump(st, f)
    os.remove(os.path.join(cache, "layout.pending.json"))
    return raw
