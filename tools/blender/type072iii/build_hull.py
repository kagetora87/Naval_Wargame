# Type 072-III hull (spec 1, 5.1, 6, 8): station-table loft to the main deck / forecastle, twin shafts with rigged
# propellers and spade rudders, bilge keels; vehicle deck and stern dock cut into the hull as cavities (cut faces take
# the hold materials); the bow forward of the raked bow frame and below the visor is cut away (the doors are built from
# the same shell in build_doors.py); the high aft side (main deck -> 01 deck) as a pierced wall with the colonnade and
# transom openings, the 01 deck / helideck slab, the gallery house and the forecastle swoop plates.
import math
import bpy, bmesh
import numpy as np
from mathutils import Vector
from shipkit.hullform import propeller, rudder, bilge_keels, shaft
from shipkit.geo import Part, empty, root
from shipkit.post import boolean_cut
from shipkit.walls import pierced_wall, stations_for
from type072iiilib import (H, ROOTNAME, Y_STERN, Y_BOW, STEP_YS, hb_de, deck_z, hold_hb, dock_floor, frame_y,
                           Z_TANK, Z_MAIN, Z_01, Z_HEAD, Y_RAISED, Y_FCSL, Y_DOCK, DOCK_HB, Z_VISOR, FRAME_D,
                           SILL_P, SILL_N)

ROOT = empty(ROOTNAME, (0, 0, 0))
hull = H.build(ROOT, extra_stations=STEP_YS + [44.8, 46.5, 47.2, 49.0, 51.0, 53.0, 55.0, -59.0, -58.5])

# keep an uncut copy of the hull for the bow doors (build_doors.py turns its bow into two door shells)
src = hull.copy(); src.data = hull.data.copy(); src.name = "Hull_DoorSource"; src.data.name = src.name
root_coll = hull.users_collection[0]; root_coll.objects.link(src)

# ------------------------------------------------------------------ running gear (spec 1.4)
bilge_keels(H, -25.0, 10.0, depth=0.4)
app = Part("Hull_Appendages")
for nm, s in (("P", -1), ("S", 1)):
    hub = (s * 3.6, -51.0, -1.9)
    shaft(app, H, s * 3.6, -30.0, hub, boss_r=0.35, shaft_r=0.14)
    propeller("Prop_" + nm, hub, 1.2, side=s, blades=4)
    rudder("Rudder_" + nm, (s * 3.6, -53.6, H.bot_z(s * 3.6, -53.6) - 0.1), chord=1.8, span=2.0, side=s)
app.build(parent=ROOT)


# ------------------------------------------------------------------ cavities: vehicle deck, stern dock, stern door opening
def _cut_prism(part, plan_rings, mfloor="M_TankDeck", mwall="M_HoldWall", mtop="M_HoldWall"):
    """Closed solid from (bottom ring, top ring) with outward normals and floor / wall / top materials."""
    lo, hi = plan_rings
    n = len(lo)
    for i in range(n):
        j = (i + 1) % n
        part.face([lo[i], lo[j], hi[j], hi[i]], mwall)
    part.face(list(reversed(lo)), mfloor)
    part.face(hi, mtop)


cuts = []
cut = Part("Cut_Hold")
ys = list(np.linspace(Y_DOCK, 36.0, 3)) + list(np.linspace(37.0, 47.16, 6)) + [53.5]
half = [(hold_hb(y) if y <= 47.16 else 3.0, y) for y in ys]
ring = [(x, y) for x, y in half] + [(-x, y) for x, y in reversed(half)]          # CCW from above (starboard aft->fwd)
_cut_prism(cut, ([(x, y, Z_TANK) for x, y in ring], [(x, y, Z_HEAD) for x, y in ring]))
cuts.append(cut.build(parent=ROOT)); cut = Part("Cut_Dock")
# stern dock: floor slopes 0.6 -> 0.2 aft; 0.4 transom plate left at the stern
yd = list(np.linspace(Y_STERN + 0.4, Y_DOCK, 8))
dk = [(DOCK_HB, y) for y in yd] + [(-DOCK_HB, y) for y in reversed(yd)]
_cut_prism(cut, ([(x, y, dock_floor(y)) for x, y in dk], [(x, y, Z_HEAD) for x, y in dk]), mfloor="M_DockFloor")
cuts.append(cut.build(parent=ROOT)); cut = Part("Cut_SternDoor")
# stern door opening (spec 7): X +/-3.5, Z 0.2 .. 4.4 through the transom plate
op = [(3.5, Y_STERN - 0.8), (3.5, Y_STERN + 0.6), (-3.5, Y_STERN + 0.6), (-3.5, Y_STERN - 0.8)]
_cut_prism(cut, ([(x, y, 0.2) for x, y in op], [(x, y, 4.4) for x, y in op]), mfloor="M_Hull", mwall="M_Hull", mtop="M_Hull")
cuts.append(cut.build(parent=ROOT))

# union the cutters into one clean solid first (overlapping cutters in one object, or cut one after another, left
# their end faces standing inside the voids), then one difference
u = cuts[0]
for c in cuts[1:]:
    mod = u.modifiers.new("u", 'BOOLEAN'); mod.operation = 'UNION'; mod.object = c; mod.solver = 'EXACT'
    mod.material_mode = 'TRANSFER'
    bpy.context.view_layer.objects.active = u
    bpy.ops.object.modifier_apply(modifier="u")
    bpy.data.objects.remove(c, do_unlink=True)
boolean_cut(hull, [u])


# bow opening (spec 5.1): delete the shell forward of the raked frame plane and below the visor line, then close the
# frame (around the vehicle opening) and the visor underside with flat caps. Done with bmesh, not a boolean: the thin
# stem sections forward of the waterline stem made EXACT keep or shred the bow.
def open_bow(ob):
    from shipkit.geo import mat
    me = ob.data
    bm = bmesh.new(); bm.from_mesh(me)
    P = Vector((0.0, frame_y(0.0), 0.0)); N = Vector((0.0, FRAME_D.z, -FRAME_D.y))      # N points into the door region
    geom = bm.verts[:] + bm.edges[:] + bm.faces[:]
    bmesh.ops.bisect_plane(bm, geom=geom, plane_co=P, plane_no=N)
    geom = bm.verts[:] + bm.edges[:] + bm.faces[:]
    bmesh.ops.bisect_plane(bm, geom=geom, plane_co=(0, 0, Z_VISOR), plane_no=(0, 0, 1))
    geom = bm.verts[:] + bm.edges[:] + bm.faces[:]
    bmesh.ops.bisect_plane(bm, geom=geom, plane_co=SILL_P, plane_no=SILL_N)
    kill = [f for f in bm.faces if (f.calc_center_median() - P).dot(N) > 1e-4 and f.calc_center_median().z < Z_VISOR - 1e-4
            and (f.calc_center_median() - SILL_P).dot(SILL_N) > 1e-4]
    bmesh.ops.delete(bm, geom=kill, context='FACES')
    bnd = [e for e in bm.edges if len(e.link_faces) == 1]
    on_frame = [e for e in bnd if all(abs((v.co - P).dot(N)) < 2e-3 for v in e.verts)]
    on_top = [e for e in bnd if all(abs(v.co.z - Z_VISOR) < 2e-3 for v in e.verts) and e not in on_frame]
    on_sill = [e for e in bnd if all(abs((v.co - SILL_P).dot(SILL_N)) < 2e-3 for v in e.verts) and e not in on_frame]
    ends = lambda es, other: sorted({v for e in es for v in e.verts if any(v in o.verts for o in other)}, key=lambda v: v.co.x)
    top_c, sill_c = ends(on_frame, on_top), ends(on_frame, on_sill)
    mi = len(me.materials)
    me.materials.append(mat("M_DoorIn"))
    if len(top_c) >= 2 and len(sill_c) >= 2:
        ct = bm.edges.new((top_c[0], top_c[-1]))
        cs = bm.edges.new((sill_c[0], sill_c[-1]))
        for edges in (on_frame + [ct, cs], on_top + [ct], on_sill + [cs]):
            res = bmesh.ops.triangle_fill(bm, use_beauty=True, use_dissolve=False, edges=edges)
            for f in res["geom"]:
                if isinstance(f, bmesh.types.BMFace):
                    f.material_index = mi
    print("BOW OPEN: frame edges", len(on_frame), "visor edges", len(on_top), "sill edges", len(on_sill),
          "corners", len(top_c), len(sill_c))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(me); bm.free()


open_bow(hull)


# ------------------------------------------------------------------ aft side wall: main deck -> 01 deck (spec 1.5)
CR = 0.4
YF = Y_RAISED


def _stern_polyline():
    pts = []
    for y in np.linspace(YF, Y_STERN + CR, 56):
        pts.append((hb_de(y), y))
    hx = hb_de(Y_STERN + CR) - CR
    for k in range(1, 6):
        a = math.pi / 2 * k / 6
        pts.append((hx + CR * math.cos(a), Y_STERN + CR - CR * math.sin(a)))
    for x in np.linspace(hx, -hx, 40):
        pts.append((x, Y_STERN))
    for k in range(1, 6):
        a = math.pi / 2 * k / 6
        pts.append((-hx - CR * math.sin(a), Y_STERN + CR - CR * math.cos(a)))
    for y in np.linspace(Y_STERN + CR, YF, 56):
        pts.append((-hb_de(y), y))
    return pts


SP = _stern_polyline()
SL = [0.0]
for a, b in zip(SP[:-1], SP[1:]):
    SL.append(SL[-1] + math.hypot(b[0] - a[0], b[1] - a[1]))
SPa, SLa = np.array(SP), np.array(SL)


def s_path(u):
    u = min(max(u, 0.0), SL[-1])
    i = max(0, min(len(SL) - 2, int(np.searchsorted(SLa, u) - 1)))
    t = (u - SL[i]) / max(1e-9, SL[i + 1] - SL[i])
    return (SP[i][0] + (SP[i + 1][0] - SP[i][0]) * t, SP[i][1] + (SP[i + 1][1] - SP[i][1]) * t)


def s_in(u):
    x0, y0 = s_path(u - 0.02); x1, y1 = s_path(u + 0.02)
    tx, ty = x1 - x0, y1 - y0; L = math.hypot(tx, ty) or 1.0
    nx, ny = -ty / L, tx / L
    px, py = s_path(u)
    if nx * (0 - px) + ny * (-30.0 - py) < 0:
        nx, ny = -nx, -ny
    return nx, ny


def u_at_y(y, starboard=True):
    ks = [k for k, (x, yy) in enumerate(SP) if (x > 0) == starboard and abs(x) > 6.0]
    k = min(ks, key=lambda k: abs(SP[k][1] - y))
    return SL[k] + (0 if abs(SP[k][1] - y) < 1e-6 else 0)


def u_side(y, starboard=True):
    """Exact path position of a side point at y (interpolated)."""
    best = None
    for k in range(len(SP) - 1):
        (x0, y0), (x1, y1) = SP[k], SP[k + 1]
        if (x0 > 0) == starboard and (x1 > 0) == starboard and abs(x0) > 6.0 and min(y0, y1) <= y <= max(y0, y1) and y0 != y1:
            t = (y - y0) / (y1 - y0)
            return SL[k] + (SL[k + 1] - SL[k]) * t
    raise ValueError(y)


def u_at_x(x):
    for k in range(len(SP) - 1):
        (x0, y0), (x1, y1) = SP[k], SP[k + 1]
        if abs(y0 - Y_STERN) < 1e-6 and abs(y1 - Y_STERN) < 1e-6 and min(x0, x1) <= x <= max(x0, x1):
            return SL[k] + abs(x0 - x)
    raise ValueError(x)


OZ = (5.5, 7.6)
BAYS = [(-58.0 + 3.5 * k, -58.0 + 3.5 * k + 3.0) for k in range(6)] + [(-31.0 + 5.75 * k + 0.25, -31.0 + 5.75 * (k + 1) - 0.25)
                                                                        for k in range(4)]
holes = []
for st in (True, False):
    for y0, y1 in BAYS:
        a, b = u_side(y0, st), u_side(y1, st)
        holes.append((min(a, b), max(a, b), OZ[0], OZ[1], 0.35))
for x0, x1 in ((4.4, 7.0), (-3.4, 3.4), (-7.0, -4.4)):
    a, b = u_at_x(x1), u_at_x(x0)
    holes.append((min(a, b), max(a, b), OZ[0], OZ[1], 0.4))
wall = Part("Hull_AftWall")
us = sorted(set(stations_for(0.0, SL[-1], holes, step=0.8)) | set(SL))
pierced_wall(wall, s_path, s_in, us, Z_MAIN, Z_01, holes, t=0.2, m="M_Hull", caps=True)
wall.build(parent=ROOT, weld=0.002, recalc=False)
# r1 critic K8: the side openings read as black ferry windows -> guard rails on each sill (refs: open gallery with
# stanchions), and the spaces behind are lit mid grey (gallery texture)
from shipkit import fittings as F
from shipkit.geo import fine as _fine
gr = Part("Gallery_Rails")
for sd in (-1, 1):
    for y0, y1 in BAYS:
        F.lifeline(gr, [(sd * (hb_de(y) - 0.32), y, OZ[0]) for y in np.linspace(y0 + 0.15, y1 - 0.15, 3)], h=0.7, spacing=1.0)
_fine(gr.build(parent=ROOT, recalc=False))
# r2 critic K4: the centre transom opening read as a flat dark pane -> recessed plated bulkhead 0.8 m in, with
# vertical stiffeners and a door, lit by the opening (photo 03: the stern above the door is closed plating)
rb = Part("Transom_Recess")
yb_ = Y_STERN + 0.8
zb0, zb1 = Z_MAIN - 0.02, Z_01 - 0.27                                                       # main deck to helideck underside
rb.box((0, yb_ + 0.05, (zb0 + zb1) / 2), (7.4, 0.1, zb1 - zb0), "M_Hull")
for xk in (-2.8, -1.4, 1.4, 2.8):
    rb.box((xk, yb_ - 0.06, (zb0 + zb1) / 2), (0.12, 0.12, zb1 - zb0), "M_Hull")
rb.box((0, yb_ - 0.02, Z_MAIN + 0.95), (0.9, 0.04, 1.9), "M_Door", bevel=0.08)
rb.build(parent=ROOT)

# 01 deck slab inside the wall (7.75 .. 8.0): helideck aft of Y -37, boat/gun deck forward of it
inner = [(x + s_in(u)[0] * 0.2, y + s_in(u)[1] * 0.2) for u, (x, y) in zip(SL, SP)]


def slab(name, y0, y1, m):
    """Deck slab inside the wall between y0 and y1 (inner wall line, sampled in path order), CCW from above."""
    def edge(y):
        return hb_de(y) - 0.2
    run = [(x, y) for x, y in inner if y0 + 1e-3 < y < y1 - 1e-3]
    stb = [p for p in run if p[0] > 0 and abs(p[1] - (Y_STERN + 0.2)) > 0.05 or (p[0] > 0 and p[1] > Y_STERN + 0.5)]
    poly = []
    if y1 > -59:
        poly.append((edge(y1), y1))
    poly += run
    if y1 > -59:
        poly.append((-edge(y1), y1))
    if y0 > Y_STERN + 1:
        # cut the run at y0: starboard part then port part, joined across y0
        stb = [(edge(y1), y1)] + [p for p in run if p[0] > 0] + [(edge(y0), y0)]
        prt = [(-edge(y0), y0)] + [p for p in run if p[0] < 0] + [(-edge(y1), y1)]
        poly = stb + prt
    poly = list(reversed(poly))
    pr = Part(name)
    pr.rings([[(x, y, Z_01 - 0.25) for x, y in poly], [(x, y, Z_01) for x, y in poly]], m)
    return pr.build(parent=ROOT)


slab("Helideck", Y_STERN, -37.0, "M_HeloDeck")
slab("Deck01", -37.0, Y_RAISED, "M_Deck")
# fascia across the 01 deck front (Y -5): from the deck slab down 0.4 (gun deck overhang, spec 2B)
fa = Part("Deck01_Front")
fa.box((0, Y_RAISED + 0.1, Z_01 - 0.45), (2 * (hb_de(Y_RAISED) - 0.21), 0.2, 0.4), "M_Hull")
fa.build(parent=ROOT)

# ------------------------------------------------------------------ gallery house (spec 2A) under the 01 deck
gh = Part("Gallery_House")
gh.box((0, (-36.95 + Y_RAISED - 0.6) / 2, (Z_MAIN + Z_01 - 0.25) / 2), (11.2, Y_RAISED - 0.6 + 36.95, Z_01 - 0.25 - Z_MAIN + 0.02),
       "M_GalleryWall")
gh.build(parent=ROOT)
# mooring deck under the helideck: pillars down the centre line of the beam ends are the wall itself; add two rows of
# deck pillars (spec 1.5) and the dark bulkhead face at Y -37 is the gallery house's aft face

# ------------------------------------------------------------------ forecastle swoop plates (spec 1.1): side plating
# rising from the main deck at Y +31 to the forecastle at Y +37
sw = Part("Hull_Swoop")
for s in (1, -1):
    def path(u, s=s):
        return (s * hb_de(u), u)

    def inward(u, s=s):
        return (-s, 0.0)

    def top(u):
        t = min(1.0, max(0.0, (u - 31.0) / (Y_FCSL - 31.0)))
        return Z_MAIN + 1.1 + (deck_z(Y_FCSL + 0.06) - Z_MAIN - 1.1) * (0.5 - 0.5 * math.cos(math.pi * t))
    pierced_wall(sw, path, inward, list(np.linspace(28.0, Y_FCSL + 0.05, 24)), Z_MAIN - 0.02, top, [], t=0.15, m="M_Hull")
sw.build(parent=ROOT, weld=0.002, recalc=False)
# bulwark along the cargo deck (spec 4.2 has a rail; the side plating stands 1.1 at the swoop foot only)
