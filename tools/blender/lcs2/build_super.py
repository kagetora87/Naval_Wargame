# LCS 2 superstructure: glacis + pilothouse block, hangar block, mast lower, flight-deck lip.
# Built from plan-view rings lofted in height. Exec after build_hull.py (uses its helpers if present).
import bpy, bmesh, math
from mathutils import Vector

def G(x, y, z):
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

def mirror_ring(half):
    """half: list of (x, z) from centreline-front (x=0) round starboard to centreline-back (x=0).
    Returns full closed ring going round starboard then port."""
    return half + [(-x, z) for x, z in reversed(half[1:-1])]

def ring_loft(name, rings, cap_bottom=True, cap_top=True):
    """rings: list of (y, half_ring) with equal point counts."""
    me = bpy.data.meshes.new(name)
    bm = bmesh.new()
    vr = []
    for y, half in rings:
        vr.append([bm.verts.new(G(x, y, z)) for x, z in mirror_ring(half)])
    n = len(vr[0])
    for a, b in zip(vr[:-1], vr[1:]):
        for i in range(n):
            j = (i + 1) % n
            bm.faces.new((a[i], a[j], b[j], b[i]))
    if cap_bottom:
        bm.faces.new(list(reversed(vr[0])))
    if cap_top:
        bm.faces.new(vr[-1])
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=0.005)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(me)
    bm.free()
    return bpy.data.objects.new(name, me)

def inset(half, d):
    """Move every non-centreline point inboard by d (x only) - wall lean."""
    return [(x - d if x > 0 else x, z) for x, z in half]

C = coll("LCS2_build")
for n in ("Super_Bridge", "Super_Hangar", "Mast_Lower"):
    clear(n)

lean = math.tan(math.radians(12))
# Glacis / pilothouse block: base below the deck, glacis to the sill, window band, roof.
base = [(0, -3.2), (7.4, -3.2), (11.9, 0.9), (14.4, 6.0), (14.4, 8.5), (14.4, 11.0), (0, 11.0)]   # meets the flat foredeck
sill = [(0, 2.0), (5.5, 2.0), (9.2, 4.6), (10.5, 6.0), (10.5, 8.5), (10.5, 11.0), (0, 11.0)]
win_top = inset([(0, 2.34), (5.5, 2.34), (9.2, 4.94), (10.5, 6.34), (10.5, 8.5), (10.5, 11.0), (0, 11.0)], 1.9 * lean)
roof = inset([(0, 2.45), (5.5, 2.45), (9.2, 5.05), (10.5, 6.45), (10.5, 8.5), (10.5, 11.0), (0, 11.0)], 3.2 * lean)
brow = [(x + (0.3 if x > 0 else 0), z - 0.3 if z < 10 else z) for x, z in roof]
bridge = ring_loft("Super_Bridge", [
    (6.8, base), (13.3, sill), (13.6, inset(sill, 0.3 * lean)), (15.2, win_top),
    (16.2, roof), (16.2, brow), (16.5, brow)])
C.objects.link(bridge)

# Hangar block: z +6..+32, half-breadth 11.0 at deck leaning to 9.6 at roof; GT exhaust chamfer.
hb0 = [(0, 10.5), (12.0, 10.5), (12.0, 32.0), (0, 32.0)]
hb1 = [(0, 10.5), (11.2, 10.5), (11.2, 32.0), (0, 32.0)]
hb2 = [(0, 10.5), (10.2, 10.5), (10.2, 32.0), (0, 32.0)]
hangar = ring_loft("Super_Hangar", [(8.8, hb0), (14.0, hb1), (15.5, hb2)])
C.objects.link(hangar)

# Mast lower: faceted truncated pyramid with forward wedge block.
mb = [(0, 8.0), (2.4, 8.4), (3.0, 10.0), (3.0, 15.5), (0, 15.5)]
mt = [(0, 10.6), (1.0, 10.7), (1.3, 11.2), (1.3, 13.4), (0, 13.4)]
mt = [(0, 10.4), (1.0, 10.5), (1.3, 11.0), (1.3, 13.6), (0, 13.6)]     # enclosed lower mast: about half the leg height
mast = ring_loft("Mast_Lower", [(15.4, mb), (17.5, [(0, 9.2), (1.9, 9.5), (2.3, 10.6), (2.3, 14.6), (0, 14.6)]),
                                (19.5, mt)])
C.objects.link(mast)
print("ok", len(bridge.data.polygons), len(hangar.data.polygons), len(mast.data.polygons))
