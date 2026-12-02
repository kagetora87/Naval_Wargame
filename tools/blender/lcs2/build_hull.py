# LCS 2 hull + superstructure base forms. Run inside Blender (exec via MCP).
# Coordinates follow docs/specs/lcs2_design_spec.md (Godot: +Y up, bow -Z).
# Blender is Z-up, so we build in Blender space with: bx = x, by = z (bow toward -Y), bz = y.
import bpy, bmesh, math
from mathutils import Vector

def G(x, y, z):
    """Spec (Godot) coords -> Blender coords."""
    return Vector((x, -z, y))

def coll(name):
    c = bpy.data.collections.get(name)
    if c is None:
        c = bpy.data.collections.new(name)
        bpy.context.scene.collection.children.link(c)
    return c

def clear(name):
    o = bpy.data.objects.get(name)
    if o:
        bpy.data.objects.remove(o, do_unlink=True)

def lerp(a, b, t):
    return a + (b - a) * t

def interp(table, z):
    """table: list of (z, value...) sorted; linear interpolation of the value tuple."""
    if z <= table[0][0]:
        return table[0][1:]
    for i in range(len(table) - 1):
        z0, z1 = table[i][0], table[i + 1][0]
        if z0 <= z <= z1:
            t = (z - z0) / (z1 - z0) if z1 > z0 else 0
            return tuple(lerp(a, b, t) for a, b in zip(table[i][1:], table[i + 1][1:]))
    return table[-1][1:]

# ---- centre hull + wide upper body, one constant-topology loft ----
# station table: z, keelY, waterline hb, knuckle hb, deck-edge hb, deckY, wetdeckY, wetdeck outer hb
ST = [
    (-63.7, 6.8, 0.05, 0.30, 0.30, 7.0, None, None),
    (-61.0, 3.0, 0.08, 0.80, 0.65, 7.0, None, None),
    (-57.0, 0.0, 0.25, 1.55, 1.15, 7.0, None, None),
    (-53.0, -2.6, 0.75, 2.40, 1.75, 7.0, None, None),
    (-48.0, -4.5, 1.25, 3.10, 2.35, 7.0, None, None),
    (-45.0, -4.5, 1.70, 3.70, 2.90, 7.0, None, None),
    (-35.0, -4.5, 2.70, 5.00, 4.00, 7.0, None, None),
    (-25.0, -4.5, 3.50, 6.10, 5.00, 7.0, None, None),
    (-17.0, -4.5, 4.10, 7.00, 5.80, 7.0, None, None),
    (-12.0, -4.5, 4.50, 8.20, 6.60, 7.0, 4.5, 8.2),
    (-9.5, -4.5, 4.65, 8.40, 6.70, 7.0, 4.35, 8.4),
    (-5.0, -4.5, 4.95, 11.30, 9.50, 7.0, 3.90, 10.6),
    (0.0, -4.5, 5.20, 13.90, 12.60, 7.0, 3.40, 13.0),
    (5.0, -4.5, 5.45, 15.60, 15.80, 9.0, 3.05, 14.9),
    (10.0, -4.5, 5.60, 15.60, 15.80, 9.0, 3.00, 15.0),
    (20.0, -4.5, 5.80, 15.60, 15.80, 9.0, 3.00, 15.0),
    (40.0, -4.4, 5.80, 15.60, 15.80, 9.0, 3.00, 15.0),
    (63.7, -3.2, 5.50, 15.60, 15.80, 9.0, 3.00, 15.0),
]
# dense station list for smooth curvature
ZS = sorted(set([s[0] for s in ST] + [-62.5, -59.0, -55.0, -50.5, -40, -30, -20, -14.5, -7.5, -2.5, 2.5, 7.5, 14, 30, 50, 57, 61]))

def section(z):
    keel, wl, kn, de, dy, wy, wx = interp([(s[0],) + tuple(v if v is not None else -1 for v in s[1:]) for s in ST], z)
    fwd = z < -12.0
    pts = []
    # keel / bottom: rounded V forward to shallow U aft
    aft = max(0.0, min(1.0, (z + 20) / 60))
    bottom_w = wl * lerp(0.25, 0.86, aft)
    bilge_y = keel * lerp(0.55, 0.12, aft)
    pts.append((0.0, keel))
    pts.append((bottom_w * 0.55, keel + (bilge_y - keel) * 0.25 if keel < 0 else keel))
    pts.append((bottom_w, max(keel, bilge_y)))
    pts.append((wl * 0.96, max(keel, -0.6)))
    pts.append((wl, max(keel, 0.0)))
    if fwd:
        # flare from waterline to knuckle with a small spray-rail chine at y=1.2
        cx = lerp(wl, kn, 1.2 / 4.5)
        pts.append((cx, max(keel, 1.2)))
        pts.append((cx + 0.15, max(keel, 1.25)))
        pts.append((lerp(wl, kn, 0.5), max(keel, 2.25)))
        pts.append((lerp(wl, kn, 0.6), max(keel, 2.7)))
        pts.append((lerp(wl, kn, 0.7), max(keel, 3.15)))
    else:
        # vertical centre-hull side up to the wet deck, wet deck outward, short flare to knuckle
        pts.append((wl, max(keel, wy * 0.4)))
        pts.append((wl, wy - 0.9))
        pts.append((wl + 0.28, wy - 0.28))      # tunnel arch fillet
        pts.append((wl + 0.9, wy))
        pts.append((wx, wy))
    pts.append((kn, max(keel, 4.5)))
    pts.append((de, dy))
    pts.append((0.0, dy))
    return pts

def loft(name, zs, secfn, cap_front=True, cap_back=True, mat=None):
    me = bpy.data.meshes.new(name)
    bm = bmesh.new()
    rings = []
    for z in zs:
        half = secfn(z)
        # full ring: starboard side keel->deck-centre, then port side back (skip shared centre points)
        full = [(x, y) for x, y in half] + [(-x, y) for x, y in reversed(half[1:-1])]
        rings.append([bm.verts.new(G(x, y, z)) for x, y in full])
    n = len(rings[0])
    for a, b in zip(rings[:-1], rings[1:]):
        for i in range(n):
            j = (i + 1) % n
            bm.faces.new((a[i], a[j], b[j], b[i]))
    if cap_front:
        bm.faces.new(list(reversed(rings[0])))
    if cap_back:
        bm.faces.new(rings[-1])
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=0.01)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(me)
    bm.free()
    ob = bpy.data.objects.new(name, me)
    return ob

C = coll("LCS2_build")
for n in ("Hull_Centre", "Hull_Outrigger_P", "Hull_Outrigger_S"):
    clear(n)
hull = loft("Hull_Centre", ZS, section)
C.objects.link(hull)

# ---- outriggers ----
def outrigger_sec(sign):
    def f(z):
        t = max(0.0, min(1.0, (z - 14.0) / 14.0))      # raked, knife-thin entry over 14 m
        e = math.sin(t * math.pi / 2)
        cx = 13.9
        hw = max(0.05, 1.1 * e)
        keel = lerp(3.0, -2.6, min(1.0, t * 1.4))
        pts = [(cx, keel), (cx + hw * 0.7, keel + 0.25), (cx + hw, keel + 1.0),
               (cx + hw, 0.0), (cx + hw, 3.4), (cx - hw - 0.9 * e, 3.4), (cx - hw - 0.3 * e, 2.75),
               (cx - hw, 2.1), (cx - hw, 0.0),
               (cx - hw, keel + 1.0), (cx - hw * 0.7, keel + 0.25)]
        return [(sign * x, y) for x, y in pts]
    return f

def loft_closed(name, zs, secfn):
    me = bpy.data.meshes.new(name)
    bm = bmesh.new()
    rings = [[bm.verts.new(G(x, y, z)) for x, y in secfn(z)] for z in zs]
    n = len(rings[0])
    for a, b in zip(rings[:-1], rings[1:]):
        for i in range(n):
            j = (i + 1) % n
            bm.faces.new((a[i], a[j], b[j], b[i]))
    bm.faces.new(list(reversed(rings[0])))
    bm.faces.new(rings[-1])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(me)
    bm.free()
    return bpy.data.objects.new(name, me)

ozs = [14.0, 15.5, 17.0, 19.0, 21.5, 24.5, 28.0, 35, 45, 55, 63.7]
for nm, s in (("Hull_Outrigger_S", 1), ("Hull_Outrigger_P", -1)):
    o = loft_closed(nm, ozs, outrigger_sec(s))
    C.objects.link(o)

print("hull verts", len(hull.data.vertices), "faces", len(hull.data.polygons))
