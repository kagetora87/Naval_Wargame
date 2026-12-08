# Zumwalt fittings (spec 2-5, 7): bridge window band and doors on the base tier, flush array panels / slots / windows on
# the upper tier (placed by ray-casting onto the faceted faces), roof domes, turning navigation antenna, uptake well
# louvres, hangar face (door recess trim, fascia box, helicopter control window, hazard strip, roll-up door
# Hangar_Slide_NN), hangar interior, forward and aft PVLS strips with cell hatches (VLS_Cell_NN empties), foredeck gear,
# stern boat-bay doors (BoatBay_Cover_P/S, hinged on their outboard edges), sockets for the AGS and Mk 46 guns, empties.
# Rig conventions (ships/ModelRig.cs): X_Slide_* slides (lift_m along local up, win0..win1, rate); X_Cover_* turns about
# local X by open_deg; X_Rot spins.
import math
import numpy as np
from mathutils import Vector, Matrix
from mathutils.bvhtree import BVHTree
import bpy, bmesh
from zwlib import (Part, empty, side_x, hb_chine, rotm, fine, plate, sq, frame_from_normal, under, transom_y,
                   ROOTNAME, FWD_DECK, FLT_DECK, STEP_Y, HANGAR_FACE, Y_STERN, LEAN)
from mountlib import socket

ROOT = bpy.data.objects[ROOTNAME]
T10, T12 = math.tan(math.radians(10)), math.tan(math.radians(12))
D_TOP, A_TOP, C_TOP = 14.5, 16.0, 30.5


def bvh(name):
    o = bpy.data.objects[name]
    bm = bmesh.new(); bm.from_mesh(o.data); bm.transform(o.matrix_world)
    t = BVHTree.FromBMesh(bm); bm.free()
    return t


TREES = {n: bvh(n) for n in ("Base_Tier", "Upper_Tier", "Hangar_Block", "Hull")}


def hit(tree, origin, direction):
    p, n, _, _ = TREES[tree].ray_cast(Vector(origin), Vector(direction).normalized(), 200.0)
    if p is None:
        raise RuntimeError("no hit %s %s %s" % (tree, origin, direction))
    if n.dot(Vector(direction)) > 0:
        n = -n
    return p, n


def on_face(part, tree, origin, direction, w, h, m, thick=0.03, inset=0.0):
    """Flush plate w x h (w along the face horizontally, h up the face) centred where the ray hits."""
    p, n = hit(tree, origin, direction)
    plate(part, p - n * inset, n, sq(w, h), thick + inset, m)
    return p, n


def framed(part, tree, origin, direction, w, h, m, frame=0.15, fm="M_Composite", inner=False):
    """Array panel / dark panel: flush panel with a raised frame (and optional inner frame 0.3 inside)."""
    p, n = hit(tree, origin, direction)
    x, y, nn = frame_from_normal(n)
    plate(part, p, n, sq(w, h), 0.02, m)
    for (cu, cv, fw, fh) in ((0, h / 2, w + frame, frame), (0, -h / 2, w + frame, frame), (w / 2, 0, frame, h), (-w / 2, 0, frame, h)):
        plate(part, p + x * cu + y * cv, n, sq(fw, fh), 0.08, fm)
    if inner:
        wi, hi = w - 0.6, h - 0.6
        for (cu, cv, fw, fh) in ((0, hi / 2, wi, 0.06), (0, -hi / 2, wi, 0.06), (wi / 2, 0, 0.06, hi), (-wi / 2, 0, 0.06, hi)):
            plate(part, p + x * cu + y * cv, n, sq(fw, fh), 0.05, fm)
    return p, n


def slot(part, tree, origin, direction, w, h):
    """Black recess: a dark back plate a little proud, framed by a lip (reads as a slot at game range)."""
    p, n = hit(tree, origin, direction)
    x, y, nn = frame_from_normal(n)
    plate(part, p, n, sq(w, h), 0.025, "M_Portal")
    plate(part, p + y * (h / 2 + 0.04), n, sq(w + 0.12, 0.08), 0.12, "M_Composite")     # brow over the slot
    return p, n


# ================================================================== A: bridge window band, wing windows, doors (spec 2.1)
fx = Part("Base_Fittings")
zw = 15.07                                                         # zw2 critic: band top touches the shelf underside (Z 15.55)
yf = 14.2 - (zw - FWD_DECK) * T10
yc = 7.5 - (zw - FWD_DECK) * T10
for k in range(6):                                                 # centre facet: 6 panes 1.3 wide at 1.4 pitch (ref7)
    xx = -3.5 + k * 1.4
    p, n = on_face(fx, "Base_Tier", (xx, yf + 5, zw), (0, -1, 0), 1.3, 0.9, "M_Glass", thick=0.02)
    if k < 5:
        plate(fx, p + Vector((0.7, 0, 0)), n, sq(0.1, 0.95), 0.05, "M_FitDark")
for s in (-1, 1):
    c0 = Vector((s * 4.4, yf, zw)); c1 = Vector((s * side_x(yc, zw), yc, zw))
    d = (c1 - c0)
    nrm = Vector((d.y, -d.x, 0)).normalized()
    if nrm.y < 0:
        nrm = -nrm
    L = d.length
    pw = (L * 0.88) / 5                                            # diagonal facets: 5 panes in a near-continuous band
    for k in range(5):
        q = c0.lerp(c1, 0.06 + (k + 0.5) * 0.176)
        # the diagonal facet is twisted (front lean 10 deg meets the side tumblehome), so a flat plate sank in at one
        # corner and read as a slanted tab (zw2 critic): conform each pane to the facet by ray-casting its corners
        dn = d.normalized()
        cs = []
        for (u, v) in ((-1, -1), (1, -1), (1, 1), (-1, 1)):
            o = q + dn * (u * (pw - 0.12) / 2) + Vector((0, 0, v * 0.45))
            hp, hn = hit("Base_Tier", o + nrm * 4, -nrm)
            cs.append((hp, hn))
        nav_ = sum((c[1] for c in cs), Vector()).normalized()
        back = [c[0] + c[1] * 0.03 for c in cs]
        fx.rings([back, [b_ + nav_ * 0.02 for b_ in back]], "M_Glass")
        if k < 4:
            o = q + dn * (pw / 2)
            hp, hn = hit("Base_Tier", o + nrm * 4, -nrm)
            plate(fx, hp, hn, sq(0.1, 0.95), 0.05, "M_FitDark")
    # bridge-wing window under the shelf end (2 panes 1.0 x 0.9)
    for k in range(2):
        yy = yc - 1.5 - k * 1.05
        on_face(fx, "Base_Tier", (s * 15, yy, 15.15), (-s, 0, 0), 0.95, 0.9, "M_Glass", thick=0.02)
    # door 0.9 x 2.0 on each diagonal facet at the outboard third, sill 0.2 above the deck
    q = c0.lerp(c1, 0.72); q.z = FWD_DECK + 1.2
    p, n = on_face(fx, "Base_Tier", q + nrm * 4, -nrm, 0.9, 2.0, "M_FitDark", thick=0.03)
    x_, y_, nn = frame_from_normal(n)
    plate(fx, p + y_ * 0.55, n, sq(0.3, 0.35), 0.045, "M_Glass")
    fx.box(p + nn * 0.08 + x_ * 0.3, (0.05, 0.05, 0.16), "M_Metal")
    # slot 5 in the base tier
    slot(fx, "Base_Tier", (s * 15, -2.5, 15.0), (-s, 0, 0), 2.0, 0.5)
fx.build(parent=ROOT)

# ================================================================== C: front, side and aft faces (spec 2.2 - 2.4)
up = Part("Upper_Fittings")
t_ = lambda z: (z - A_TOP) / (C_TOP - A_TOP)
for s in (-1, 1):
    # front diagonal facet: aim at its middle from outboard-forward
    for (zc, kind, w, h) in ((20.5, "array", 3.4, 5.5), (26.1, "dark", 1.3, 2.2), (16.95, "slot", 3.0, 0.55), (29.3, "sq", 0.6, 0.6)):
        t = t_(zc)
        hw_f = 4.2 + (1.9 - 4.2) * t; yfz = 13.0 + (4.6 - 13.0) * t
        xc = 9.1 + (3.9 - 9.1) * t; ycz = 6.0 + (1.6 - 6.0) * t
        mid = Vector((s * (hw_f + xc) / 2, (yfz + ycz) / 2, zc))
        d = Vector((s * (xc - hw_f), ycz - yfz, 0)); nrm = Vector((d.y, -d.x, 0)).normalized()
        if nrm.y < 0:
            nrm = -nrm
        o = mid + nrm * 6 + Vector((0, 0, 0))
        if kind == "array":
            framed(up, "Upper_Tier", o, -nrm, w, h, "M_Array", inner=True)
        elif kind == "dark":
            framed(up, "Upper_Tier", o, -nrm, w, h, "M_FitDark", frame=0.12)
        elif kind == "slot":
            slot(up, "Upper_Tier", o, -nrm, w, h)
        else:
            on_face(up, "Upper_Tier", o, -nrm, w, h, "M_Portal")
    # sides (spec 2.3)
    for (yy, zc, kind, w, h) in ((-1.0, 22.0, "slot", 2.4, 0.7), (-7.0, 21.5, "array", 3.2, 3.8), (-11.5, 27.5, "slot", 3.0, 0.6),
                                 (-13.0, 24.0, "blue", 0.5, 1.3), (-18.5, 21.0, "slot", 2.0, 0.7), (-19.5, 18.2, "slot", 1.8, 0.7),
                                 (-25.5, 21.0, "array", 3.2, 3.8)):
        o = (s * 20, yy, zc); dr = (-s, 0, 0)
        if kind == "slot":
            slot(up, "Upper_Tier", o, dr, w, h)
        elif kind == "array":
            framed(up, "Upper_Tier", o, dr, w, h, "M_Array", inner=True)
        else:
            framed(up, "Upper_Tier", o, dr, w, h, "M_GlassBlue", frame=0.08, fm="M_FitDark")
# front centre facet
framed(up, "Upper_Tier", (0, 20, 25.5), (0, -1, 0), 0.5, 1.3, "M_GlassBlue", frame=0.08, fm="M_FitDark")
slot(up, "Upper_Tier", (0, 20, 29.4), (0, -1, 0), 1.2, 0.6)
for zb in (19.0, 22.0):                                            # faint raised trapezoid bosses
    for xx in (-2.4, -0.8, 0.8, 2.4):
        if abs(xx) < 4.2 + (1.9 - 4.2) * t_(zb) - 0.6:
            on_face(up, "Upper_Tier", (xx, 20, zb), (0, -1, 0), 0.9, 0.5, "M_Composite", thick=0.06)
# aft face (spec 2.4)
for (xx, zc, kind, w, h) in ((0.0, 29.5, "slot", 1.0, 0.5), (-2.6, 27.0, "sq", 0.6, 0.6), (-1.5, 27.0, "blue", 0.4, 1.1),
                             (0.5, 27.0, "blue", 0.4, 1.1), (2.6, 27.0, "dark", 1.5, 1.6), (-1.5, 24.6, "slot", 4.0, 0.35),
                             (3.2, 21.7, "array", 3.2, 3.4)):
    o = (xx, -60, zc); dr = (0, 1, 0)
    if kind == "slot":
        slot(up, "Upper_Tier", o, dr, w, h)
    elif kind == "array":
        framed(up, "Upper_Tier", o, dr, w, h, "M_Array", inner=True)
    elif kind == "blue":
        framed(up, "Upper_Tier", o, dr, w, h, "M_GlassBlue", frame=0.08, fm="M_FitDark")
    elif kind == "dark":
        framed(up, "Upper_Tier", o, dr, w, h, "M_FitDark", frame=0.12)
    else:
        on_face(up, "Upper_Tier", o, dr, w, h, "M_FitDark")
up.build(parent=ROOT)

# ================================================================== roof (spec 2.5): domes, nav antenna post, disc, well louvres
rf = Part("Roof_Gear")
for s in (-1, 1):
    c = Vector((s * 1.7, 2.0, C_TOP))
    rf.cyl(c, c + Vector((0, 0, 0.6)), 0.55, "M_Composite", seg=20)
    rf.dome(c + Vector((0, 0, 0.6)), 0.7, 1.2, "M_Radome", seg=24, skirt=0.2)
rf.cyl((0, 2.6, C_TOP), (0, 2.6, C_TOP + 1.8), 0.14, "M_Composite", seg=10)
rf.cyl((0, -13.0, C_TOP - 0.02), (0, -13.0, C_TOP + 0.1), 2.3, "M_RoofDisc", seg=32)
WELLS = {"fwd": (-1.5, -7.0), "aft": (-19.0, -25.5)}
for nm, (y0, y1) in WELLS.items():
    zf = C_TOP - 1.5
    rf.box((0, (y0 + y1) / 2, zf + 0.05), (5.0, abs(y1 - y0), 0.1), "M_LouvreDark")
    for k in range(int(abs(y1 - y0) / 0.5)):                       # fore-and-aft louvre bars
        pass
    for xx in np.arange(-2.3, 2.31, 0.46):
        rf.box((xx, (y0 + y1) / 2, zf + 0.35), (0.06, abs(y1 - y0) - 0.1, 0.5), "M_Exhaust")
    if nm == "aft":                                                # white dividing bars: two large cells port, two small stbd
        rf.box((0.6, (y0 + y1) / 2, C_TOP - 0.13), (0.25, abs(y1 - y0), 0.25), "M_White")
        rf.box((-1.0, (y0 + y1) / 2, C_TOP - 0.13), (3.0, 0.25, 0.25), "M_White")
        rf.box((1.85, (y0 + y1) / 2, C_TOP - 0.13), (1.3, 0.25, 0.25), "M_White")
fine(rf.build(parent=ROOT))
for nm, (y0, y1) in WELLS.items():
    empty("Exhaust_" + nm.capitalize(), (0, (y0 + y1) / 2, C_TOP), ROOT)
nav = empty("NavRadar_Rot", (0, 2.6, C_TOP + 1.8), ROOT)
nr = Part("NavRadar")
nr.box((0, 2.6, C_TOP + 2.0), (2.4, 0.3, 0.3), "M_Composite", bevel=0.1)
nr.cyl((0, 2.6, C_TOP + 1.8), (0, 2.6, C_TOP + 1.88), 0.22, "M_FitDark", seg=12)
fine(under(nr.build(), nav))

# ================================================================== hangar face (spec 2.6) and roll-up door (spec 5, Hangar_Roll)
def face_y(z):
    return HANGAR_FACE + (z - FLT_DECK) * T12


DOOR = dict(x=3.9, z0=FLT_DECK, z1=13.5)
REC = 0.5
hf = Part("Hangar_Face")
# buttresses either side of the recess (plain sloped), fascia box with a dark light panel above the door
for s in (-1, 1):                                                  # zw1 critic: broad sloped buttresses (ref9)
    zb0, zb1 = FLT_DECK, 13.4
    hf.rings([[(s * xb, face_y(zb0) + 0.05, zb0), (s * xb, face_y(zb0) - 1.4, zb0), (s * xb, face_y(zb1) + 0.05, zb1)]
              for xb in (4.3, 5.5)], "M_Composite")
fb = Vector((0, face_y(13.95) - 0.35, 13.95))
hf.box(fb, (4.0, 0.7, 0.9), "M_Composite", pitch=-12)
hf.box(fb + Vector((0, -0.36, 0)), (2.6, 0.04, 0.4), "M_FitDark", pitch=-12)
hf.box(fb + Vector((0, -0.37, 0)), (2.4, 0.04, 0.25), "M_Portal", pitch=-12)   # zw1 critic: dark recessed panel, not lit
# helicopter control window under a sloped visor (stbd), black slit, port dark panel, small dark boxes
p, n = on_face(hf, "Hangar_Block", (6.4, -60, 12.2), (0, 1, 0), 1.9, 1.0, "M_Glass", thick=0.03)
hf.box(p + Vector((0, -0.45, 0.6)), (2.3, 0.9, 0.1), "M_Composite", pitch=-30)
on_face(hf, "Hangar_Block", (5.0, -60, 12.2), (0, 1, 0), 1.0, 0.3, "M_Portal")
framed(hf, "Hangar_Block", (-6.3, -60, 11.8), (0, 1, 0), 1.0, 1.0, "M_FitDark", frame=0.1)
for s in (-1, 1):
    on_face(hf, "Hangar_Block", (s * 6.0, -60, 8.3), (0, 1, 0), 0.3, 0.3, "M_FitDark", thick=0.25)
# hazard strip on the deck in front of the door (yellow/black, flush plate)
hf.box((0, face_y(FLT_DECK) - 0.45, FLT_DECK + 0.025), (8.6, 0.7, 0.05), "M_Hazard")
# header box inside, over the opening (the rolled door stacks into it)
hf.box((0, face_y(13.8) + REC + 0.45, 13.8), (2 * DOOR["x"] + 0.4, 0.6, 0.55), "M_HangarWall", pitch=-12)
hf.build(parent=ROOT)

NP = 13
PH = (DOOR["z1"] - DOOR["z0"]) / NP
for i in range(NP):
    ztop = DOOR["z1"] - i * PH
    lift = (i + 1) * PH / math.cos(math.radians(12)) + 0.05 - 0.15 * (i == NP - 1)
    yt = face_y(ztop) + REC
    e = empty(f"Hangar_Slide_{i + 1:02d}", (0, yt, ztop), ROOT, rot=rotm(pitch=-12))
    e["lift_m"] = lift; e["win0"] = 0.0; e["win1"] = min(1.0, lift / ((DOOR["z1"] - DOOR["z0"]) / math.cos(math.radians(12)) + 0.05)); e["rate"] = 0.15
    pp = Part(f"Hangar_Panel_{i + 1:02d}")
    zb = ztop - PH + 0.002
    yb = face_y(zb) + REC
    pp.rings([[(x, yt, ztop), (x, yb, zb), (x, yb + 0.04, zb), (x, yt + 0.04, ztop)] for x in (-DOOR["x"] - 0.05, DOOR["x"] + 0.05)],
             "M_Hazard" if i >= NP - 2 else "M_Shutter")                # zw2 critic: ~0.9 m hazard band at the door foot (ref9)
    if i == NP - 1:
        pp.box((0, yb + 0.02, zb + 0.06), (2 * DOOR["x"], 0.07, 0.1), "M_Metal")
    if i < NP - 2:                                                   # flight deck centreline painted up the door (whole height, ref9)
        pp.box((0, (yt + yb) / 2 - 0.005, (ztop + zb) / 2), (0.3, 0.02, PH), "M_White", pitch=-12)
    under(pp.build(), e)

# hangar interior: light strips, stowage, tie-downs are in the floor texture
hi = Part("Hangar_Interior")
for xx in (-4.0, 0.0, 4.0):
    hi.box((xx, -37.5, 12.95), (0.25, 13.0, 0.1), "M_HangarLight")
for s in (-1, 1):
    for k in range(3):
        hi.box((s * 6.55, -38.5, FLT_DECK + 0.8 + k * 1.2), (0.8, 6.0, 0.05), "M_Metal")
    hi.box((s * 6.9, -38.5, FLT_DECK + 2.0), (0.06, 6.0, 3.0), "M_Metal")
    hi.box((s * 6.5, -36.5, FLT_DECK + 0.5), (0.7, 1.4, 1.0), "M_Yellow")
hi.build(parent=ROOT)
spot = empty("Hangar_Park", (0, -37.5, FLT_DECK), ROOT)

# ================================================================== PVLS strips and cell hatches (spec 3)
pv = Part("PVLS")
cells = []


def edge_frame(y, z):
    """Deck-edge point (x>0) and the unit vector along the edge (toward the bow) at station y."""
    a = Vector((side_x(y + 0.5, z), y + 0.5)); b = Vector((side_x(y - 0.5, z), y - 0.5))
    t = (a - b).normalized()
    return Vector((side_x(y, z), y)), t


def module(s, yc, z, L, h, ncell, red=True):
    e, t = edge_frame(yc, z)
    nin = Vector((-t.y, t.x)) if True else None
    nin = Vector((-1.0, t.x / max(1e-6, t.y) * 0)).normalized()
    inward = Vector((-t.y, t.x)); inward = inward if inward.x < 0 else -inward
    c2 = e + inward * (0.3 + 1.15)
    yaw = math.degrees(math.atan2(t.x, t.y))
    c = Vector((s * c2.x, c2.y, z + h / 2))
    pv.box(c, (2.3, L, h), "M_Pvls", yaw=s * yaw, bevel=0.05)
    R = rotm(s * yaw)
    for k in range(ncell):                                         # four 0.95 hatches at 1.05 pitch, uptake hatch inboard
        off = (k - (ncell - 1) / 2) * 1.05
        hc = c + R @ Vector((s * 0.25, off, h / 2))
        pv.box(hc, (0.95, 0.95, 0.04), "M_PvlsHatch", yaw=s * yaw)
        cells.append((s, hc + Vector((0, 0, 0.02))))
    pv.box(c + R @ Vector((-s * 0.85, 0, h / 2)), (0.4, L - 0.3, 0.04), "M_PvlsHatch", yaw=s * yaw)
    if red:
        pv.box(c + R @ Vector((-s * 0.85, L / 2 - 0.5, h / 2 + 0.02)), (0.4, 0.9, 0.02), "M_Red", yaw=s * yaw)


fwd_mods = [42.0 - 4.33 * k - 2.1 for k in range(6)]
for s in (-1, 1):
    for yc in fwd_mods:
        module(s, yc, FWD_DECK, 4.2, 0.25, 4)
aft_mods = [-50.0 - 2.1, -54.4 - 2.1, -68.0 - 2.1, -72.4 - 2.1]
for s in (-1, 1):
    for yc in aft_mods:
        module(s, yc, FLT_DECK, 4.2, 0.45, 4)
    # strip filler between the pairs and the raised blocks
    for (y0, y1, h) in ((-58.5, -68.0, 0.45), (-76.5, -88.0, 0.45), (-88.0, -91.5, 0.65)):
        yc = (y0 + y1) / 2
        e, t = edge_frame(yc, FLT_DECK)
        inward = Vector((-t.y, t.x)); inward = inward if inward.x < 0 else -inward
        c2 = e + inward * 1.45
        pv.box((s * c2.x, yc, FLT_DECK + h / 2), (2.3, abs(y1 - y0), h), "M_PvlsPanel", bevel=0.05)
    yb = -62.0 if s < 0 else -70.0
    e, t = edge_frame(yb, FLT_DECK)
    pv.box((s * (e.x - 1.45), yb, FLT_DECK + 0.45 + 0.15), (2.3, 2.5, 0.3), "M_Pvls", bevel=0.05)   # zw2 critic: low block, not a 1.35 m cuboid
    pv.box((s * (e.x - 1.45), yb, FLT_DECK + 0.77), (1.9, 2.1, 0.04), "M_PvlsHatch")
pv.build(parent=ROOT)
# cell empties: 01-24 fwd port, 25-48 fwd stbd, 49-64 aft port, 65-80 aft stbd (bow to stern)
fwdP = [c for s, c in cells if s < 0 and c.y > 0]; fwdS = [c for s, c in cells if s > 0 and c.y > 0]
aftP = [c for s, c in cells if s < 0 and c.y < 0]; aftS = [c for s, c in cells if s > 0 and c.y < 0]
n = 1
for grp in (fwdP, fwdS, aftP, aftS):
    for c in sorted(grp, key=lambda v: -v.y):
        empty("VLS_Cell_%02d" % n, c, ROOT); n += 1

# ================================================================== foredeck gear (spec 3), bullnose (spec 1)
fd = Part("Foredeck_Gear")
fd.cyl((0, 72.0, FWD_DECK), (0, 72.0, FWD_DECK + 2.5), 0.05, "M_Composite", r1=0.03, seg=8)
fd.cyl((0, 72.0, FWD_DECK + 2.5), (0, 72.0, FWD_DECK + 2.62), 0.06, "M_Light", seg=8)
fd.cyl((-1.0, 62.0, FWD_DECK), (-1.0, 62.0, FWD_DECK + 2.5), 0.045, "M_Composite", r1=0.025, seg=8)
fd.box((-1.2, 68.0, FWD_DECK + 0.3), (1.5, 2.5, 0.6), "M_Composite", bevel=0.08)
fd.box((0, 77.6, FWD_DECK + 0.4), (0.6, 1.2, 0.8), "M_White", taper=(0.4, 0.6))
fine(fd.build(parent=ROOT))
empty("Flag_Jack", (0, 72.0, FWD_DECK + 2.5), ROOT)

# ================================================================== stern boat bay doors (spec 3, 5): two leaves hinged outboard
BB = dict(xb=2.85, xt=2.15, z0=0.9, z1=5.9)
for s, tag in ((-1, "P"), (1, "S")):
    hz0, hz1 = BB["z0"], BB["z1"]
    h0 = Vector((s * BB["xb"], transom_y(hz0) - 0.02, hz0)); h1 = Vector((s * BB["xt"], transom_y(hz1) - 0.02, hz1))
    ax = (h1 - h0).normalized()
    Y_ = Vector((0, ax.z, -ax.y)) if True else None
    Z_ = ax.cross(Y_)
    e = empty(f"BoatBay_Cover_{tag}", h0, ROOT)
    e.rotation_mode = 'QUATERNION'
    e.rotation_quaternion = Matrix((ax, Y_, Z_)).transposed().to_quaternion()
    e["open_deg"] = 100.0 * (1 if s > 0 else -1); e["rate"] = 0.2
    bpy.context.view_layer.update()
    lf = Part(f"BoatBay_Leaf_{tag}")
    ring = []
    for zz, xo in ((hz0, BB["xb"]), (hz1, BB["xt"])):
        yy = transom_y(zz)
        ring.append([(s * xo, yy - 0.02, zz), (0.0 + s * 0.01, yy - 0.02, zz), (s * 0.01, yy + 0.25, zz), (s * xo, yy + 0.25, zz)])   # zw2 critic: leaves had no thickness
    lf.rings(ring, "M_Transom")
    under(lf.build(), e)
bb = Part("Boat_Bay")
for (xa, za), (xb_, zb_) in (((-BB["xb"], BB["z0"]), (BB["xb"], BB["z0"])), ((-BB["xt"], BB["z1"]), (BB["xt"], BB["z1"])),
                              ((-BB["xb"], BB["z0"]), (-BB["xt"], BB["z1"])), ((BB["xb"], BB["z0"]), (BB["xt"], BB["z1"]))):
    a_ = Vector((xa, transom_y(za) - 0.03, za)); b_ = Vector((xb_, transom_y(zb_) - 0.03, zb_))
    bb.cyl(a_, b_, 0.06, "M_Black", seg=6)                            # zw1 critic: door outline invisible when closed
bb.cyl(Vector((0, transom_y(BB["z0"]) - 0.03, BB["z0"])), Vector((0, transom_y(BB["z1"]) - 0.03, BB["z1"])), 0.04, "M_Black", seg=6)
for xx in (-1.2, 1.2):
    bb.box((xx, -88.5, 1.0), (0.3, 7.0, 0.15), "M_Metal")
bb.box((0, -86.0, 4.9), (0.3, 6.0, 0.08), "M_HangarLight")
bb.build(parent=ROOT)
empty("Boat_Bay", (0, -88.0, 1.2), ROOT)


def rhib(part, c, L=7.0, B=2.4, tube="M_Rubber"):
    """7 m RHIB (same build as the Shucha boats): hull rings, tube U loop, console, screen, outboard."""
    c = Vector(c)
    rings = []
    for k in range(11):
        t = k / 10
        y = c.y + L / 2 - L * t
        w = B / 2 - 0.25
        w *= (math.sin(math.pi * min(1.0, 0.1 + 0.9 * t * 1.6)) ** 0.5) if t < 0.5 else 1.0
        rings.append([(c.x, y, c.z), (c.x + w, y, c.z + 0.35), (c.x + w, y, c.z + 0.6), (c.x - w, y, c.z + 0.6), (c.x - w, y, c.z + 0.35)])
    part.rings(rings, "M_BoatHull")
    tp = []
    for k in range(25):
        a = math.pi * k / 24
        tp.append(Vector((c.x + (B / 2 - 0.25) * math.cos(a), c.y + L / 2 - 1.2 + 1.2 * math.sin(a), c.z + 0.72)))
    tp = [Vector((c.x + B / 2 - 0.25, c.y - L / 2 + 0.2, c.z + 0.72))] + tp + [Vector((c.x - B / 2 + 0.25, c.y - L / 2 + 0.2, c.z + 0.72))]
    for a, b in zip(tp[:-1], tp[1:]):
        part.cyl(a, b, 0.25, tube, seg=10)
    part.box(c + Vector((0, 0.2, 1.0)), (0.6, 0.6, 0.8), "M_White", bevel=0.08)
    part.box(c + Vector((0, 0.45, 1.5)), (0.6, 0.05, 0.3), "M_Glass")
    part.box(c + Vector((0, -L / 2 + 0.05, 0.9)), (0.4, 0.5, 0.8), "M_FitDark", bevel=0.08)
    part.box(c + Vector((0, -L / 2 - 0.05, 0.2)), (0.12, 0.2, 0.8), "M_FitDark")


rb = Part("BoatBay_RHIB")                                           # zw2 critic: open bay was an empty box
rhib(rb, (0, -88.4, 1.1))
for yy in (-86.0, -90.5):                                          # cradle chocks on the launch rails
    for s in (-1, 1):
        rb.box((s * 1.0, yy, 1.235), (0.5, 0.4, 0.32), "M_Rubber")
fine(rb.build(parent=ROOT))

# ================================================================== red training-limit arcs round the Mk 46 positions (ref3, ref8)
rt = bvh("Hangar_Roof")
ra = Part("Roof_Arcs")
for s in (-1, 1):
    for k in range(18):
        ang = math.radians(185 + k * 10)                               # aft half circle, r 4.0, dashed
        q = Vector((s * 5.0 + 4.0 * math.cos(ang), -41.5 + 4.0 * math.sin(ang), D_TOP + 3))
        p_, n_, _, _ = rt.ray_cast(q, Vector((0, 0, -1)), 10.0)
        if p_ is None or k % 2:
            continue
        ra.box(p_ + Vector((0, 0, 0.012)), (0.25, 0.6, 0.024), "M_Red", yaw=-math.degrees(ang))
ra.build(parent=ROOT)

# ================================================================== sockets (spec 4): no modules exist yet (Takeru)
socket("AGS_1", (0, 50.0, FWD_DECK), "ags155", 0, ROOT, preview=False)
socket("AGS_2", (0, 27.0, FWD_DECK), "ags155", 0, ROOT, preview=False)
socket("Mk46_P", (-5.0, -41.5, D_TOP + 2.2), "mk46", 180, ROOT, preview=False)
socket("Mk46_S", (5.0, -41.5, D_TOP + 2.2), "mk46", 180, ROOT, preview=False)

# ================================================================== handling / effect empties (spec 7)
empty("Helo_Spot_1", (0, -62.0, FLT_DECK), ROOT)
empty("Helo_Spot_2", (0, -78.0, FLT_DECK), ROOT)
empty("Wake_Bow", (0, 89.0, 0), ROOT)
empty("Wake_Stern", (0, Y_STERN, 0), ROOT)
print("fittings done, cells", n - 1)
