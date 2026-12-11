#!/usr/bin/env python3
"""End-of-job checks on an exported glTF model (ship, aircraft, mount, vehicle...).

Reads the .gltf + .bin directly (numpy only; scipy/trimesh make the gap check possible), so it runs in the
cloud with no Blender and no GPU. Used by tools/premerge_check.py; can also run alone:

    python3 tools/gltf_checks.py assets/ships/renhai/renhai.gltf [more.gltf ...] [--json]

Checks (each gives PASS / WARN / FAIL lines):
  textures   every image the model uses exists, has a .import, is BC7 (compress/mode=2, high_quality=true)
             and generates mipmaps
  ao         every textured material has a baked AO map (occlusionTexture) on a UV set the meshes carry
  far-lod    a *_Far node exists (ModelRig swaps to it past FarDistance), and is much lighter than the model
  triangles  triangle count of the full model and of the far LOD against the budget (tools/asset_budgets.json)
  coplanar   faces of different parts lying in the same plane, facing the same way and overlapping
             (they z-fight in game)
  gaps       pieces that touch nothing else (floating parts, gaps at joints); needs trimesh
  wet        non-hull parts reaching below the waterline (show through the ocean); ships only
"""
import json
import math
import os
import re
import struct
import sys

import numpy as np

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))

COMP = {5120: np.int8, 5121: np.uint8, 5122: np.int16, 5123: np.uint16, 5125: np.uint32, 5126: np.float32}
NCOMP = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4, "MAT4": 16}


# ------------------------------------------------------------------ loading
class Gltf:
    def __init__(self, path):
        self.path = path
        self.dir = os.path.dirname(path)
        self._bufs = {}
        with open(path, "rb") as f:
            raw = f.read()
        if raw[:4] == b"glTF":                         # binary GLB: JSON chunk, then BIN chunk = buffer 0
            jlen = struct.unpack_from("<I", raw, 12)[0]
            self.j = json.loads(raw[20:20 + jlen].decode("utf-8"))
            off = 20 + jlen
            if off + 8 <= len(raw):
                blen = struct.unpack_from("<I", raw, off)[0]
                self._bufs[0] = raw[off + 8:off + 8 + blen]
        else:
            self.j = json.loads(raw.decode("utf-8"))

    def buf(self, i):
        if i not in self._bufs:
            uri = self.j["buffers"][i]["uri"]
            with open(os.path.join(self.dir, uri), "rb") as f:
                self._bufs[i] = f.read()
        return self._bufs[i]

    def accessor(self, i):
        a = self.j["accessors"][i]
        dt = np.dtype(COMP[a["componentType"]])
        n = NCOMP[a["type"]]
        if "bufferView" not in a:
            return np.zeros((a["count"], n), dt)
        bv = self.j["bufferViews"][a["bufferView"]]
        data = self.buf(bv["buffer"])
        off = bv.get("byteOffset", 0) + a.get("byteOffset", 0)
        stride = bv.get("byteStride", 0) or dt.itemsize * n
        arr = np.ndarray((a["count"], n), dt, buffer=data, offset=off, strides=(stride, dt.itemsize))
        return np.array(arr)

    def node_matrices(self):
        """(node index, world 4x4) for every node reachable from the default scene."""
        nodes = self.j["nodes"]
        out = []

        def local(n):
            if "matrix" in n:
                return np.array(n["matrix"], float).reshape(4, 4).T
            t = np.array(n.get("translation", [0, 0, 0]), float)
            x, y, z, w = n.get("rotation", [0, 0, 0, 1])
            s = np.array(n.get("scale", [1, 1, 1]), float)
            r = np.array([[1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w)],
                          [2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w)],
                          [2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y)]])
            m = np.eye(4)
            m[:3, :3] = r * s
            m[:3, 3] = t
            return m

        def walk(i, parent, names):
            m = parent @ local(nodes[i])
            path = names + [nodes[i].get("name", f"node{i}")]
            out.append((i, m, path))
            for c in nodes[i].get("children", []):
                walk(c, m, path)

        scene = self.j["scenes"][self.j.get("scene", 0)]
        for r in scene["nodes"]:
            walk(r, np.eye(4), [])
        return out

    def parts(self):
        """One entry per mesh instance: name, path, world triangles (n,3,3), material per triangle."""
        res = []
        for i, m, path in self.node_matrices():
            n = self.j["nodes"][i]
            if "mesh" not in n:
                continue
            tris_all, mats_all = [], []
            for p in self.j["meshes"][n["mesh"]]["primitives"]:
                if p.get("mode", 4) != 4:
                    continue
                pos = self.accessor(p["attributes"]["POSITION"]).astype(float)
                idx = self.accessor(p["indices"]).ravel() if "indices" in p else np.arange(len(pos))
                tri = idx.reshape(-1, 3)
                w = pos @ m[:3, :3].T + m[:3, 3]
                w = np.stack([w[:, 0], -w[:, 2], w[:, 1]], axis=1)   # glTF Y-up -> Blender/spec Z-up (+Y bow)
                tris_all.append(w[tri])
                mats_all.append(np.full(len(tri), p.get("material", -1)))
            if tris_all:
                res.append({"name": n.get("name", f"node{i}"), "path": path,
                            "tris": np.concatenate(tris_all), "mat": np.concatenate(mats_all)})
        return res


# ------------------------------------------------------------------ .import reading
def read_import(png):
    imp = png + ".import"
    if not os.path.exists(imp):
        return None
    kv = {}
    with open(imp, encoding="utf-8", errors="ignore") as f:
        for line in f:
            if "=" in line and not line.startswith("["):
                k, v = line.rstrip("\n").split("=", 1)
                kv[k.strip()] = v.strip()
    return kv


# ------------------------------------------------------------------ budgets
def load_budget(rel):
    """Budget for an asset from tools/asset_budgets.json: longest matching prefix wins."""
    with open(os.path.join(ROOT, "tools", "asset_budgets.json"), encoding="utf-8") as f:
        cfg = json.load(f)
    best, blen = cfg["default"], -1
    for prefix, b in cfg["budgets"].items():
        if rel.replace("\\", "/").startswith(prefix) and len(prefix) > blen:
            best, blen = {**cfg["default"], **b}, len(prefix)
    return best


# ------------------------------------------------------------------ geometry helpers
def tri_normals(t):
    n = np.cross(t[:, 1] - t[:, 0], t[:, 2] - t[:, 0])
    a = np.linalg.norm(n, axis=1)
    return n / np.maximum(a, 1e-12)[:, None], a * 0.5


def clip_area(p, q):
    """Area of the intersection of two 2D triangles (Sutherland-Hodgman, both made CCW)."""
    def ccw(t):
        return t if (t[1][0] - t[0][0]) * (t[2][1] - t[0][1]) - (t[1][1] - t[0][1]) * (t[2][0] - t[0][0]) >= 0 else t[::-1]
    poly = [tuple(v) for v in ccw(p)]
    clip = [tuple(v) for v in ccw(q)]
    for k in range(3):
        a, b = clip[k], clip[(k + 1) % 3]
        inp, poly = poly, []
        if not inp:
            break
        def side(v):
            return (b[0] - a[0]) * (v[1] - a[1]) - (b[1] - a[1]) * (v[0] - a[0])
        s = inp[-1]
        for e in inp:
            se, ss = side(e), side(s)
            if se >= 0:
                if ss < 0:
                    t = ss / (ss - se)
                    poly.append((s[0] + t * (e[0] - s[0]), s[1] + t * (e[1] - s[1])))
                poly.append(e)
            elif ss >= 0:
                t = ss / (ss - se)
                poly.append((s[0] + t * (e[0] - s[0]), s[1] + t * (e[1] - s[1])))
            s = e
    if len(poly) < 3:
        return 0.0
    x = np.array([v[0] for v in poly]); y = np.array([v[1] for v in poly])
    return 0.5 * abs(np.dot(x, np.roll(y, -1)) - np.dot(y, np.roll(x, -1)))


def coplanar_pairs(parts, dist=0.004, cos=0.999, min_tri=1e-4):
    """Overlap area per pair of parts whose same-facing faces share a plane (z-fighting)."""
    allt, owner = [], []
    for k, p in enumerate(parts):
        allt.append(p["tris"]); owner.append(np.full(len(p["tris"]), k))
    if not allt:
        return {}
    t = np.concatenate(allt); own = np.concatenate(owner)
    n, area = tri_normals(t)
    # faces pointing down sit on a deck (part bottoms) and cannot be seen from the game camera: skip them
    keep = (area > min_tri) & (n[:, 2] > -0.7)
    t, own, n = t[keep], own[keep], n[keep]
    d = np.einsum("ij,ij->i", n, t[:, 0])
    # bucket by normal direction (rounded) and plane offset; neighbours in d are checked too
    nq = np.round(n * 200).astype(np.int64)            # ~0.3 deg cells; the cos test does the exact check
    dq = np.floor(d / dist).astype(np.int64)
    key = (nq[:, 0] * 1000003 + nq[:, 1]) * 1000003 + nq[:, 2]
    buckets = {}
    for i, (kk, dd) in enumerate(zip(key.tolist(), dq.tolist())):
        buckets.setdefault((kk, dd), []).append(i)
    out = {}
    seen_pairs = set()
    for (kk, dd), ids in buckets.items():
        cand = list(ids)
        for nb in (dd - 1, dd + 1):
            cand += buckets.get((kk, nb), [])
        owners = set(own[cand].tolist())
        if len(owners) < 2:
            continue
        cand = np.array(sorted(set(cand)))
        # 2D frame on this plane
        nn = n[cand[0]]
        u = np.cross(nn, [0, 0, 1] if abs(nn[2]) < 0.9 else [1, 0, 0]); u /= np.linalg.norm(u)
        v = np.cross(nn, u)
        p2 = np.stack([t[cand] @ u, t[cand] @ v], axis=-1)       # (m,3,2)
        lo, hi = p2.min(1), p2.max(1)
        order = np.argsort(lo[:, 0])
        for a_i in range(len(order)):
            a = order[a_i]
            for b_i in range(a_i + 1, len(order)):
                b = order[b_i]
                if lo[b, 0] >= hi[a, 0]:
                    break
                ia, ib = cand[a], cand[b]
                if own[ia] == own[ib]:
                    continue
                if lo[b, 1] >= hi[a, 1] or lo[a, 1] >= hi[b, 1]:
                    continue
                if (ia, ib) in seen_pairs:
                    continue
                seen_pairs.add((ia, ib))
                if np.dot(n[ia], n[ib]) < cos or abs(d[ia] - d[ib]) > dist:
                    continue
                ar = clip_area(p2[a], p2[b])
                if ar > 1e-5:
                    pa, pb = sorted((int(own[ia]), int(own[ib])))
                    e = out.setdefault((pa, pb), [0.0, tuple(round(float(x), 1) for x in t[ia].mean(0))])
                    e[0] += ar
    return out


def split_pieces(t):
    """Connected pieces of one part's triangles, welded by position (glTF splits vertices at hard edges)."""
    import scipy.sparse as sp
    import scipy.sparse.csgraph as cg
    q = np.round(t.reshape(-1, 3) / 1e-4).astype(np.int64)
    _, inv = np.unique(q, axis=0, return_inverse=True)
    f = inv.reshape(-1, 3)
    rows = np.repeat(np.arange(len(f)), 3)
    g = sp.coo_matrix((np.ones(len(rows)), (rows, f.ravel())), shape=(len(f), inv.max() + 1)).tocsr()
    ncomp, lab = cg.connected_components(g @ g.T, directed=False)
    return [t[lab == c] for c in range(ncomp)]


def floating_pieces(parts, tol=0.03, max_pts=3000):
    """Pieces that neither touch (a vertex within tol of another piece) nor cut into another piece
    (one of its edges crosses another piece's surface). Returns (part name, centre, gap m, tris)."""
    try:
        import trimesh
        from trimesh.proximity import ProximityQuery
    except ImportError:
        return None
    pieces = []
    for k, p in enumerate(parts):
        for t in split_pieces(p["tris"]):
            pieces.append((k, t))
    if len(pieces) < 2:
        return []
    tris = np.concatenate([pc[1] for pc in pieces])
    pid = np.concatenate([np.full(len(pc[1]), i) for i, pc in enumerate(pieces)])
    tl, th = tris.min(1), tris.max(1)
    out = []
    for i, (k, t) in enumerate(pieces):
        v = t.reshape(-1, 3)
        lo, hi = v.min(0) - tol, v.max(0) + tol
        near = (pid != i) & np.all(th >= lo, axis=1) & np.all(tl <= hi, axis=1)
        cen = tuple(round(float(x), 2) for x in v.mean(0))
        if not near.any():
            out.append((parts[k]["name"], cen, float("inf"), len(t)))
            continue
        sub = trimesh.Trimesh(vertices=tris[near].reshape(-1, 3),
                              faces=np.arange(near.sum() * 3).reshape(-1, 3), process=False)
        pts = np.unique(np.round(v, 4), axis=0)
        if len(pts) > max_pts:
            pts = pts[np.random.default_rng(1).choice(len(pts), max_pts, replace=False)]
        _, dist, _ = ProximityQuery(sub).on_surface(pts)
        if dist.min() <= tol:
            continue
        # edges of this piece crossing the other surfaces (a part sunk into a deck has no vertex near it)
        e0 = np.concatenate([t[:, 0], t[:, 1], t[:, 2]])
        e1 = np.concatenate([t[:, 1], t[:, 2], t[:, 0]])
        d = e1 - e0
        ln = np.linalg.norm(d, axis=1)
        ok = ln > 1e-6
        e0, d, ln = e0[ok], d[ok] / ln[ok, None], ln[ok]
        if len(e0) > max_pts:
            sel = np.random.default_rng(2).choice(len(e0), max_pts, replace=False)
            e0, d, ln = e0[sel], d[sel], ln[sel]
        locs, ray_idx, _ = sub.ray.intersects_location(e0, d, multiple_hits=False)
        if len(ray_idx) and np.any(np.linalg.norm(locs - e0[ray_idx], axis=1) <= ln[ray_idx] + tol):
            continue
        out.append((parts[k]["name"], cen, float(dist.min()), len(t)))
    return out


# ------------------------------------------------------------------ the checks
WET_OK = re.compile(r"(hull|bulb|keel|prop|rudder|shaft|strut|sonar|dome|appendage|strake|stabil|fin|antifoul|"
                    r"bilge|skeg|thruster|intake|jet|waterjet|boot|_far$)", re.I)


def check_model(path, rel=None):
    rel = rel or os.path.relpath(path, ROOT).replace("\\", "/")
    res = []                          # (level, check, message, metric): metric is the number the baseline compares

    def add(level, check, msg, metric=None):
        res.append((level, check, msg, metric))

    g = Gltf(path)
    j = g.j
    budget = load_budget(rel)
    kind = budget.get("kind", "asset")

    # --- textures
    images = j.get("images", [])
    bad_tex, missing, no_imp = [], [], []
    for im in images:
        uri = im.get("uri")
        if not uri:
            add("WARN", "textures", f"embedded image '{im.get('name', '?')}' (export glTF + PNGs, not GLB)")
            continue
        png = os.path.normpath(os.path.join(g.dir, uri))
        if not os.path.exists(png):
            missing.append(uri)
            continue
        kv = read_import(png)
        if kv is None:
            no_imp.append(uri)
            continue
        if kv.get("compress/mode") != "2" or kv.get("compress/high_quality") != "true":
            bad_tex.append(f"{uri} (mode={kv.get('compress/mode')}, high_quality={kv.get('compress/high_quality')})")
        elif kv.get("mipmaps/generate") != "true":
            bad_tex.append(f"{uri} (no mipmaps)")
    if missing:
        add("FAIL", "textures", f"{len(missing)} images missing: {', '.join(missing[:6])}", len(missing))
    if no_imp:
        add("FAIL", "textures", f"{len(no_imp)} images without .import (Godot import, then tools/godot_imports.py fix): "
            f"{', '.join(no_imp[:6])}", len(no_imp))
    if bad_tex:
        add("FAIL", "textures", f"{len(bad_tex)} of {len(images)} textures not BC7 with mipmaps: " + "; ".join(bad_tex[:6])
            + (" ..." if len(bad_tex) > 6 else ""), len(bad_tex))
    elif images and not missing and not no_imp:
        add("PASS", "textures", f"{len(images)} textures, all BC7 + mipmaps")
    elif not images:
        add("WARN" if budget.get("textured", True) else "PASS", "textures", "no textures (flat colours only)")

    # --- AO
    mats = j.get("materials", [])
    used = {}
    for mi, mesh in enumerate(j.get("meshes", [])):
        for p in mesh["primitives"]:
            used.setdefault(p.get("material", -1), set()).update(p["attributes"].keys())
    no_ao, bad_uv = [], []
    for k, m in enumerate(mats):
        if k not in used:
            continue
        pbr = m.get("pbrMetallicRoughness", {})
        textured = "baseColorTexture" in pbr
        emissive_only = "emissiveTexture" in m and not textured
        blend = m.get("alphaMode") == "BLEND"
        if "occlusionTexture" not in m:
            if textured and not blend and not emissive_only:
                no_ao.append(m.get("name", f"mat{k}"))
            continue
        tc = m["occlusionTexture"].get("texCoord", 0)
        if f"TEXCOORD_{tc}" not in used[k]:
            bad_uv.append(f"{m.get('name')} (AO on UV{tc + 1}, mesh has none)")
    flat = [m.get("name", "?") for k, m in enumerate(mats) if k in used
            and "baseColorTexture" not in m.get("pbrMetallicRoughness", {}) and "occlusionTexture" not in m]
    if bad_uv:
        add("FAIL", "ao", "; ".join(bad_uv))
    if no_ao:
        add("FAIL" if budget.get("require_ao", True) else "WARN", "ao",
            f"{len(no_ao)} textured materials without baked AO: {', '.join(no_ao[:8])}", len(no_ao))
    if flat and budget.get("textured", True):
        add("WARN", "ao", f"{len(flat)} untextured materials (flat colour, no AO): {', '.join(flat[:8])}"
            + (" ..." if len(flat) > 8 else ""))
    n_ao = sum(1 for m in mats if "occlusionTexture" in m)
    if not no_ao and not bad_uv and n_ao:
        add("PASS", "ao", f"baked AO on {n_ao} materials")

    # --- geometry
    parts = g.parts()
    far = [p for p in parts if p["name"].endswith("_Far") or any(s.endswith("_Far") for s in p["path"])]
    full = [p for p in parts if p not in far]
    ntri = sum(len(p["tris"]) for p in full)
    nfar = sum(len(p["tris"]) for p in far)
    need_far = budget.get("far_lod", False)
    if far:
        ratio = nfar / max(ntri, 1)
        lvl = "PASS" if nfar <= budget["far_tris"] else "FAIL"
        add(lvl, "far-lod", f"{len(far)} far mesh(es), {nfar:,} tris ({ratio:.1%} of the model; budget {budget['far_tris']:,})", nfar)
    else:
        add("FAIL" if need_far else "WARN", "far-lod",
            "no *_Far node (ModelRig shows it past FarDistance)" + ("" if need_far else "; ok for small parts"), 1)
    lvl = "PASS" if ntri <= budget["tris"] else "FAIL"
    add(lvl, "triangles", f"{ntri:,} tris in {len(full)} parts (budget {budget['tris']:,} for {kind})", ntri)

    # coplanar
    if budget.get("coplanar", True) and full:
        cp = coplanar_pairs(full)
        total = sum(v[0] for v in cp.values())
        worst = sorted(cp.items(), key=lambda kv: -kv[1][0])
        lim = budget.get("coplanar_fail_m2", 0.05)
        if not cp:
            add("PASS", "coplanar", "no overlapping coplanar faces between parts")
        else:
            lines = [f"{full[a]['name']} x {full[b]['name']} {ar:.3f} m2 at {pos}" for (a, b), (ar, pos) in worst[:6]]
            add("FAIL" if total > lim else "WARN", "coplanar",
                f"{len(cp)} part pairs, {total:.3f} m2 z-fighting (fail above {lim} m2): " + "; ".join(lines), round(total, 3))

    # gaps
    if budget.get("gaps", True) and full:
        fl = floating_pieces(full, tol=budget.get("gap_tol", 0.03))
        if fl is None:
            add("WARN", "gaps", "skipped: pip install trimesh scipy rtree")
        elif not fl:
            add("PASS", "gaps", "every piece touches another piece")
        else:
            fl.sort(key=lambda x: -x[2])
            big = [x for x in fl if x[2] > budget.get("gap_fail", 0.05)]
            lines = [f"{n} at {c} ({'alone' if math.isinf(d) else f'{d * 100:.0f} cm'})" for n, c, d, _ in fl[:8]]
            add("FAIL" if big else "WARN", "gaps", f"{len(fl)} floating pieces, {len(big)} more than "
                f"{budget.get('gap_fail', 0.05) * 100:.0f} cm from anything: " + "; ".join(lines)
                + (" ..." if len(fl) > 8 else ""), len(big))

    # wet (ships): non-hull parts below the waterline
    if kind == "ship" and full:
        wet = []
        for p in full:
            zmin = p["tris"][..., 2].min()
            if zmin < budget.get("wet_z", -0.05) and not any(WET_OK.search(s) for s in p["path"]):
                wet.append(f"{p['name']} (z {zmin:.2f})")
        if wet:
            add("WARN", "wet", f"{len(wet)} non-hull parts below the waterline (check show-through): {', '.join(wet[:8])}")
        else:
            add("PASS", "wet", "only hull and appendages below the waterline")
    return res


def main():
    args = [a for a in sys.argv[1:] if not a.startswith("--")]
    as_json = "--json" in sys.argv
    worst = 0
    allres = {}
    for a in args:
        r = check_model(os.path.abspath(a))
        allres[a] = r
        worst = max([worst] + [{"PASS": 0, "WARN": 0, "FAIL": 1}[x[0]] for x in r])
        if not as_json:
            print(f"== {a}")
            for lvl, chk, msg, _m in r:
                print(f"  {lvl:4} {chk:9} {msg}")
    if as_json:
        print(json.dumps(allres, indent=1))
    sys.exit(worst)


if __name__ == "__main__":
    main()
