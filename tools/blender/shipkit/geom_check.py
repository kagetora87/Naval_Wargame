# Shared ship kit copy (identical in 9 ships).
# Geometry checks on the built model (stowed pose):
#  1. Coplanar faces: faces of different parts lying in the same plane and overlapping (z-fighting).
#  2. Gaps: every connected piece (island) of every part must touch something else; a piece whose
#     nearest neighbour is further than TOL is floating.
#  2c. Clipping: pieces passing through each other (see below).
#  2b. Chain to the hull: every piece must reach the Hull through a chain of contacts. Check 2 alone passed a mast
#     yard with its dipoles, a whole mast top and an anchor that only touched each other (cg52 r2, Takeru
#     2026-12-11: "floating parts" in game while GAP said OK). Socket module previews are skipped (not exported).
#   blender -b ddg51.blend --python geom_check.py
import bpy, bmesh
from mathutils import Vector
from mathutils.bvhtree import BVHTree

TOL = 0.03          # contact tolerance (m)
COPLANAR_D = 0.004  # faces closer than this and parallel count as coplanar

meshes = [o for o in bpy.data.objects if o.type == 'MESH' and not o.name.endswith("_Far")]

# --- world-space islands
polys, verts, owner = [], [], []      # owner[i] = island id of polygon i
islands = []                          # (object name, set of vertex co, centroid)
isl_faces, isl_closed = [], []        # per island: face vertex lists (world), closed (every edge on 2 faces)
for ob in meshes:
    bm = bmesh.new(); bm.from_mesh(ob.data); bm.transform(ob.matrix_world)
    bm.verts.ensure_lookup_table(); bm.faces.ensure_lookup_table(); bm.normal_update()
    seen = set()
    for f0 in bm.faces:
        if f0.index in seen:
            continue
        stack, isl = [f0], []
        seen.add(f0.index)
        while stack:
            f = stack.pop(); isl.append(f)
            for e in f.edges:
                for g in e.link_faces:
                    if g.index not in seen:
                        seen.add(g.index); stack.append(g)
        iid = len(islands)
        isl_faces.append([[v.co.copy() for v in f.verts] for f in isl])
        isl_closed.append(all(len(e.link_faces) == 2 for f in isl for e in f.edges))
        vs = {v.index: v.co.copy() for f in isl for v in f.verts}
        pts = list(vs.values()) + [f.calc_center_median() for f in isl]
        islands.append((ob.name, pts, sum(vs.values(), Vector()) / len(vs), [(f.calc_center_median(), f.normal.copy(), f.calc_area()) for f in isl],
                        BVHTree.FromPolygons([v.co.copy() for f in isl for v in f.verts],
                                             [list(range(k0, k0 + len(f.verts))) for k0, f in zip(__import__('itertools').accumulate([0] + [len(f.verts) for f in isl][:-1]), isl)])))
        for f in isl:
            base = len(verts)
            verts.extend(v.co.copy() for v in f.verts)
            polys.append(list(range(base, base + len(f.verts))))
            owner.append(iid)
    bm.free()
tree = BVHTree.FromPolygons(verts, polys, all_triangles=False, epsilon=0.0)
print(f"GEOM {len(meshes)} parts, {len(islands)} pieces, {len(polys)} faces")

# --- 1. coplanar overlap between different parts
cop = {}
locs = {}
for iid, (name, vs, cen, faces, _t) in enumerate(islands):
    for c, n, area in faces:
        if area < 1e-4:
            continue
        for (loc, nrm, idx, dist) in tree.find_nearest_range(c, COPLANAR_D):
            j = owner[idx]
            if j == iid:
                continue
            if nrm.dot(n) > 0.999:          # same-facing overlap flickers; back-to-back contact does not
                key = tuple(sorted((name, islands[j][0])))
                cop[key] = cop.get(key, 0.0) + area
                locs.setdefault(key, []).append((round(c.x, 1), round(c.y, 1), round(c.z, 1)))
for (a, b), area in sorted(cop.items(), key=lambda kv: -kv[1]):
    print(f"COPLANAR {a} x {b}: {area:.3f} m2 at (x, y, z) e.g. {locs[(a, b)][:4]}")
if not cop:
    print("COPLANAR OK")

# --- 2. floating pieces
floating = []
for iid, (name, vs, cen, faces, itree) in enumerate(islands):
    touching = any(owner[j] != iid for _, j in itree.overlap(tree))
    best = 1e9
    for v in ([] if touching else vs):
        for (loc, nrm, idx, dist) in tree.find_nearest_range(v, TOL):
            if owner[idx] != iid:
                touching = True
                break
        if touching:
            break
    if not touching:
        for v in vs[:: max(1, len(vs) // 40)]:
            # nearest point on any other piece (search outward)
            r = 0.1
            while r < 20:
                hits = [h for h in tree.find_nearest_range(v, r) if owner[h[2]] != iid]
                if hits:
                    best = min(best, min(h[3] for h in hits))
                    break
                r *= 2
        floating.append((name, cen, best))
for name, cen, gap in floating:
    sx, sy, sz = cen.x, cen.y, cen.z
    print(f"GAP {name} piece at ({sx:.2f}, {sy:.2f}, {sz:.2f}) floats {gap:.3f} m from the nearest part")
if not floating:
    print("GAP OK")

# --- 2b. every piece must chain back to the hull
def _preview(ob):
    p = ob
    while p is not None:
        if p.name.startswith("Socket_"):
            return True
        p = p.parent
    return False


skip = {o.name for o in meshes if _preview(o)}
adj = [set() for _ in islands]
for iid, (name, vs, cen, faces, itree) in enumerate(islands):
    if name in skip:
        continue
    for _, j in itree.overlap(tree):
        oj = owner[j]
        if oj != iid:
            adj[iid].add(oj); adj[oj].add(iid)
    for v in vs[:: max(1, len(vs) // 60)]:
        for (loc, nrm, idx, dist) in tree.find_nearest_range(v, TOL):
            oj = owner[idx]
            if oj != iid:
                adj[iid].add(oj); adj[oj].add(iid)
start = [i for i, isl in enumerate(islands) if isl[0] == "Hull"]
reach = set(start); stack = list(start)
while stack:
    a = stack.pop()
    for b in adj[a]:
        if b not in reach and islands[b][0] not in skip:
            reach.add(b); stack.append(b)
loose = {}
for iid, isl in enumerate(islands):
    if iid not in reach and isl[0] not in skip:
        loose.setdefault(isl[0], []).append(isl[2])
for name, cs in sorted(loose.items()):
    print(f"CHAIN {name}: {len(cs)} piece(s) not connected to the hull, e.g. " +
          "; ".join(f"({c.x:.2f}, {c.y:.2f}, {c.z:.2f})" for c in cs[:3]))
if not loose:
    print("CHAIN OK")


# --- 2c. parts passing through each other. Contact checks (1-2b) only look for gaps; a rail threaded through a
#     life raft, a dome speared by its mast or a wing box through a wall passed them all (cg52 r4, Takeru
#     2026-12-12). For every pair of touching pieces, each edge of one piece that crosses the other (closed) piece
#     is sampled every 5 cm; the deepest sample inside the other piece (distance to its skin, inside by two ray
#     parities) is the penetration. Joints (a leg set into a deck, a stanchion foot) sink a few cm; deeper than
#     CLIP_D is reported.
CLIP_D = 0.08       # deeper embeds are listed as EMBED (info)
THRU_D = 0.06       # a piece that enters and leaves another this deep is a CLIP (error)
STRUCT = ("Hull", "Bulwark", "Hangar", "Bridge_Roof", "Break_Deck", "Flight_Deck", "Weapon_Pads")


def _struct(n):
    return n == "Bridge" or n.startswith(STRUCT) or "_House" in n or "_Block" in n or n.endswith("_Deck")


_DIRS = [Vector((0.31, 0.27, 0.91)).normalized(), Vector((-0.43, 0.61, -0.66)).normalized()]


def _hits(t, p, d):
    n, o, guard = 0, p, 0
    while guard < 64:
        guard += 1
        h = t.ray_cast(o, d)
        if h[0] is None:
            return n
        n += 1
        o = h[0] + d * 1e-4
    return n


def _depth(p, t):
    """Depth of p inside closed piece t (0 if outside): distance to its surface, if two ray parities agree."""
    loc, nrm, idx, dist = t.find_nearest(p)
    if loc is None or dist < 0.01:
        return 0.0
    if all(_hits(t, p, d) % 2 == 1 for d in _DIRS):
        return dist
    return 0.0


clips, embeds = {}, {}
for iid, (name, vs, cen, faces, itree) in enumerate(islands):
    if name in skip:
        continue
    by = {}
    for fa, j in itree.overlap(tree):
        oj = owner[j]
        if oj != iid and isl_closed[oj] and islands[oj][0] not in skip:
            by.setdefault(oj, set()).add(fa)
    for oj, fas in by.items():
        t = islands[oj][4]
        worst, at, thru, tat = 0.0, None, 0.0, None
        for fa in fas:
            fv = isl_faces[iid][fa] if fa < len(isl_faces[iid]) else []
            for k in range(len(fv)):
                a, b = fv[k], fv[(k + 1) % len(fv)]
                n = min(200, max(2, int((b - a).length / 0.05)))
                ds = [_depth(a.lerp(b, m / n), t) for m in range(n + 1)]
                for m, dl in enumerate(ds):
                    if dl > worst:
                        worst, at = dl, a.lerp(b, m / n)
                # a run inside with the edge outside on both sides = the piece passes right through the other
                m = 0
                while m <= n:
                    if ds[m] > 0:
                        m0 = m
                        while m <= n and ds[m] > 0:
                            m += 1
                        if m0 > 0 and m <= n:
                            dmax = max(ds[m0:m])
                            if dmax > thru:
                                thru, tat = dmax, a.lerp(b, (m0 + m - 1) / 2 / n)
                    else:
                        m += 1
        key = (name, islands[oj][0])
        if _struct(name) and _struct(islands[oj][0]):
            continue                         # deckhouses and decks set into each other read as one structure
        if thru > THRU_D and thru > clips.get(key, (0, None, ""))[0]:
            clips[key] = (thru, tat, "passes through")
        elif worst > CLIP_D and key not in clips:
            embeds[key] = max(embeds.get(key, (0, None)), (worst, at), key=lambda x: x[0])
for (a, b), (d, at) in sorted(embeds.items(), key=lambda kv: -kv[1][0]):
    if (a, b) not in clips:
        print(f"EMBED {a} into {b}: {d:.2f} m deep at ({at.x:.2f}, {at.y:.2f}, {at.z:.2f}) (info: hidden unless the far side shows)")
for (a, b), (d, at, why) in sorted(clips.items(), key=lambda kv: -kv[1][0]):
    print(f"CLIP {a} {why} {b}: {d:.2f} m inside at ({at.x:.2f}, {at.y:.2f}, {at.z:.2f})")
if not clips:
    print("CLIP OK")

# --- 3. underwater show-through: nothing but the hull and its appendages may dip below the waterline
WET = ("Hull", "Hull_Bulb", "Hull_Appendages", "Prop_", "Rudder_", "Hull_Strakes")
wet = []
for ob in meshes:
    if ob.name.startswith(WET):
        continue
    zmin = min((ob.matrix_world @ v.co).z for v in ob.data.vertices) if ob.data.vertices else 0
    if zmin < 0.3:
        wet.append((ob.name, zmin))
for n, z in wet:
    print(f"WET {n} reaches Z {z:.2f}")
if not wet:
    print("WET OK")
