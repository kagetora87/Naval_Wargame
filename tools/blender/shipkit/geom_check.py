# Shared ship kit copy (identical in 9 ships).
# Geometry checks on the built model (stowed pose):
#  1. Coplanar faces: faces of different parts lying in the same plane and overlapping (z-fighting).
#  2. Gaps: every connected piece (island) of every part must touch something else; a piece whose
#     nearest neighbour is further than TOL is floating.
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
