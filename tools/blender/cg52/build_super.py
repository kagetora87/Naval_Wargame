# USS Bunker Hill (CG-52) superstructure (spec 2-4): forward radar block (vertical lower storey, 10 deg leaning upper
# storey with the forward and starboard SPY-1 faces), bridge with visor roof and open wings, link house with the two
# CIWS platforms, forward funnel group (port offset), boat deck house, aft deckhouse with the two-bay hangar (roller
# doors as sequenced slide panels into the lintel, interior shown only while open), aft radar block on the port half
# (aft and port SPY-1 faces), aft funnel group (starboard offset), flight deck on its house with nets and cupola.
# Aft radar block top and aft SPY face height follow photo stern_on_cg61 (spec revision: block 14.0 -> 18.2,
# face centre 16.1; hangar doors 4.2 x 4.3).
import math
import numpy as np
from mathutils import Vector
from shipkit.geo import Part, root, fine, exhaust, empty, plate, sq, offset_poly
from cg52lib import (hb_de, Z_MAIN, Z01, Z02, Z03, Z04, Z_BR, crect, xrect)

ROOT = root()
TL = math.tan(math.radians(10.0))


def ring(plan, z):
    return [(x, y, z) for x, y in plan]


NO_TRIM = ("Bridge_Roof", "Flight_Deck_House", "Fwd_Funnel_House", "Aft_Funnel_House")


def block(name, plans, m="M_Super", parent=None):
    """Deckhouse block from plan rings; the top edge gets a 12 cm drip strip standing 5 cm proud (Takeru r2: blank
    boxes with no edge detail)."""
    p = Part(name)
    p.rings([ring(pl, z) for z, pl in plans], m)
    if name not in NO_TRIM:
        z1, top = plans[-1]
        out = offset_poly(top, -0.05)
        p.rings([ring(offset_poly(top, 0.01), z1 - 0.14), ring(out, z1 - 0.14), ring(out, z1 - 0.02), ring(offset_poly(top, 0.01), z1 - 0.02)],
                m, cap0=False, cap1=False)
    return p.build(parent=parent or ROOT)


def leaning(name, plan_at, z0, z1, m="M_Super"):
    """Block whose walls lean in 10 deg. plan_at(d) gives the plan inset d with the SAME corner chamfer: a plain
    offset_poly of a chamfered plan shrinks each 45 deg chamfer by 0.83 d, and at these heights (d 0.74-0.99) the
    chamfers inverted, twisting the corner walls (black slits / open corners in game, Takeru 2026-12-11)."""
    return block(name, [(z0, plan_at(0.0)), (z1, plan_at(TL * (z1 - z0)))], m)


glass = Part("Glass")
frames = Part("Window_Frames")


def panes(n, a, b, z0, z1, w, out):
    """n single window panes along the wall a -> b (plan points on the wall face), 1.2 cm proud, dark frames."""
    a, b = Vector((a[0], a[1], 0)), Vector((b[0], b[1], 0))
    t = (b - a).normalized(); L = (b - a).length
    nrm = Vector(out).normalized()
    for k in range(n):
        q = a + t * (L * (k + 0.5) / n) + nrm * 0.012
        ww = w / 2
        glass.face([q - t * ww + Vector((0, 0, z0)), q + t * ww + Vector((0, 0, z0)), q + t * ww + Vector((0, 0, z1)),
                    q - t * ww + Vector((0, 0, z1))], "M_Glass")
        f = q - nrm * 0.006; bb = 0.045
        for (u0, u1, v0, v1) in ((-ww - bb, ww + bb, z0 - bb, z0), (-ww - bb, ww + bb, z1, z1 + bb), (-ww - bb, -ww, z0, z1),
                                 (ww, ww + bb, z0, z1)):
            frames.face([f + t * u0 + Vector((0, 0, v0)), f + t * u1 + Vector((0, 0, v0)), f + t * u1 + Vector((0, 0, v1)),
                         f + t * u0 + Vector((0, 0, v1))], "M_FitDark")


# ------------------------------------------------------------------ forward radar block (spec 2.1, 2.2)
FL = crect(21.3, 35.0, 7.5, c=0.5)
block("Fwd_Block_Low", [(Z_MAIN - 0.05, FL), (Z02, FL)])
leaning("Fwd_Block", lambda d: crect(21.3 + d, 35.0 - d, 7.5 - d, c=0.5), Z02 - 0.02, Z04)

# ------------------------------------------------------------------ bridge, visor roof, wings (spec 2.2)
# Critic r1 K6 (photo fwd_gun_superstructure_cg55): the full-width window band sits straight on top of the sloped array
# face, so the bridge front is carried up from the face top (Y 34.0, half-width 6.5) instead of set back on a terrace.
BF, BHW = 33.95, 6.3                         # front flush with the array face top (r3 critic)
BR = crect(22.3, BF, BHW, cf=1.0, ca=0.3)
block("Bridge", [(Z04 - 0.03, BR), (Z_BR, BR)])
VIS = crect(22.0, BF + 0.3, BHW + 0.25, cf=1.2, ca=0.4)  # short visor (r3: overhanging lid)
block("Bridge_Roof", [(Z_BR - 0.02, crect(22.2, BF + 0.1, BHW + 0.1, cf=1.05, ca=0.35)), (Z_BR + 0.05, VIS), (Z_BR + 0.3, VIS)])
panes(13, (-(BHW - 1.0), BF), (BHW - 1.0, BF), 18.3, 19.2, 0.72, (0, 1, 0))
for s in (-1, 1):
    a, b = Vector((s * (BHW - 1.0), BF)), Vector((s * BHW, BF - 1.0))                       # chamfer pane each side
    panes(1, (a.x, a.y), (b.x, b.y), 18.3, 19.2, 0.72, (s * 0.707, 0.707, 0))
    panes(4, (s * BHW, 28.4), (s * BHW, BF - 1.2), 18.3, 19.2, 0.72, (s, 0, 0))
wing = Part("Bridge_Wings")
WY = 26.0
for s in (-1, 1):
    x0, x1 = s * (BHW - 0.05), s * 7.9
    wing.box(((x0 + x1) / 2, WY, Z04 + 0.07), (abs(x1 - x0), 4.0, 0.15), "M_Super")
    wing.box((x1 - s * 0.05, WY, Z04 + 0.7), (0.1, 4.0, 1.1), "M_Super")              # waist-high screens
    for yy in (WY - 1.95, WY + 1.95):
        wing.box(((x0 + x1) / 2 - s * 0.06, yy, Z04 + 0.71), (abs(x1 - x0) - 0.12, 0.1, 1.08), "M_Super")
    for yy in (WY - 1.4, WY + 1.4):                                                      # brackets under the overhang
        wing.face([(s * 6.4, yy, Z04 - 1.0), (s * 7.8, yy, Z04 - 0.02), (s * 6.4, yy, Z04 - 0.02)], "M_Super")
wing.build(parent=ROOT)

# ------------------------------------------------------------------ link house, boat deck house, CIWS platforms (spec 2.1)
block("Link_House_Low", [(Z_MAIN - 0.05, crect(-15.6, 21.6, 7.6, c=0.4)), (Z01, crect(-15.6, 21.6, 7.6, c=0.4))])
block("Link_House", [(Z01 - 0.02, crect(-3.5, 21.6, 6.3, c=0.4)), (Z03, crect(-3.5, 21.6, 6.3, c=0.4))])
block("Mast_House", [(Z01 - 0.02, crect(-9.6, -3.3, 3.0, c=0.3)), (Z02, crect(-9.6, -3.3, 3.0, c=0.3))])
ci = Part("CIWS_Platforms")
for s in (-1, 1):
    pl = xrect(0.0, 6.0, min(s * 2.7, s * 8.3), max(s * 2.7, s * 8.3), c=0.0)
    pl = [(x, y) for x, y in pl]
    ci.rings([ring(pl, Z03 - 0.02), ring(pl, Z03 + 1.0)], "M_Super")
    for yy in (0.6, 5.4):                                                                # knee brackets under the overhang
        ci.face([(s * 6.25, yy, Z03 - 1.6), (s * 8.2, yy, Z03 - 0.02), (s * 6.25, yy, Z03 - 0.02)], "M_Super")
ci.build(parent=ROOT)

# ------------------------------------------------------------------ forward funnel group (spec 2.5): port offset
def stacks(name, spec, z0, z1, cap=0.4):
    """Spruance-type funnel (critic r1 K7: plain cylinders): a squared casing with chamfered corners, drawn in 4 deg,
    round over the group of uptakes, each uptake ending in a short pipe with a black top above the casing."""
    st = Part(name)
    xs = [x for x, y, d in spec]; ys = [y for x, y, d in spec]; rs = [d / 2 for x, y, d in spec]
    x0 = min(x - r for x, r in zip(xs, rs)) - 0.35; x1 = max(x + r for x, r in zip(xs, rs)) + 0.35
    y0 = min(y - r for y, r in zip(ys, rs)) - 0.35; y1 = max(y + r for y, r in zip(ys, rs)) + 0.35
    zc = max(z0 + 0.6, z1 - 2.6)                                  # pipes stand ~2.5 m clear (Takeru r2: stubs)
    base = xrect(y0, y1, x0, x1, c=0.45)
    top = offset_poly(base, math.tan(math.radians(4.0)) * (zc - z0))
    st.rings([ring(base, z0), ring(top, zc), ring(offset_poly(top, 0.12), zc + 0.12)], "M_Super", cap0=False)
    for x, y, d in spec:
        r = d / 2 * 1.05                                          # r3 critic: pipes too thin
        st.lathe([(r, zc), (r, z1 - cap)], (x, y, 0), "M_Super", seg=24, caps=False)
        st.lathe([(r, z1 - cap), (r, z1), (r * 0.9, z1), (r * 0.9, z1 - 0.6), (0.0, z1 - 0.6)], (x, y, 0), "M_FunnelBlack",
                 seg=24, caps=False)
        st.lathe([(r + 0.06, z1 - 0.16), (r + 0.06, z1 + 0.012), (r * 0.9 - 0.02, z1 + 0.012)], (x, y, 0), "M_FunnelBlack",
                 seg=24, caps=False)                                # rolled rim (r8: plain open pipes)
    ob = st.build(parent=ROOT)
    for i, (x, y, d) in enumerate(spec):
        exhaust("%s_%d" % (name, i + 1), (x, y, z1 + 0.1))
    return ob


FF = crect(8.0, 16.0, 4.5, c=0.6, xc=-2.0)
block("Fwd_Funnel_House", [(Z03 - 0.05, FF), (18.8, offset_poly(FF, 0.15))])
stacks("Fwd_Stacks", [(-2.6, 14.2, 2.1), (-2.6, 11.8, 2.1), (-1.0, 9.5, 0.9)], 18.7, 22.3)

# ------------------------------------------------------------------ aft deckhouse with the two-bay hangar (spec 2.3, 3)
HY0, HY1, HW = -31.0, -15.4, 7.0
HZ0, HZ_DOOR, HZ_ROOF = Z01, 13.0, 13.6
DOOR_X = ((-6.4, -2.2), (2.2, 6.4))
block("Aft_House_Low", [(Z_MAIN - 0.05, crect(HY0, HY1, HW, c=0.3)), (HZ0 + 0.01, crect(HY0, HY1, HW, c=0.3))])
hg = Part("Hangar")
for s in (-1, 1):
    hg.box((s * (HW - 0.2), (HY0 + HY1) / 2, (HZ0 + HZ_ROOF) / 2), (0.4, HY1 - HY0, HZ_ROOF - HZ0 + 0.02), "M_Super")
    # outer jamb between the side wall and the door guide
    hg.box((s * 6.5, HY0 + 0.25, (HZ0 + HZ_ROOF) / 2), (0.2, 0.5, HZ_ROOF - HZ0), "M_Super")
hg.box((0, (HY0 - 17.9) / 2, (HZ0 + HZ_ROOF) / 2), (4.4, -17.9 - HY0, HZ_ROOF - HZ0 - 0.01), "M_Super")      # centre pier
hg.box((0, (-18.0 + HY1) / 2, (HZ0 + HZ_ROOF) / 2), (2 * HW - 0.8, HY1 + 18.0 - 0.05, HZ_ROOF - HZ0 - 0.01), "M_Super")    # back wall
hg.rings([ring(crect(HY0, HY1, HW, c=0.3), HZ_ROOF), ring(crect(HY0, HY1, HW, c=0.3), Z03)], "M_Super")      # roof
for x0, x1 in DOOR_X:                                                                     # lintel = roller housing
    hg.box(((x0 + x1) / 2, HY0 + 0.25, (HZ_DOOR + HZ_ROOF) / 2 + 0.01), (x1 - x0 + 0.02, 0.5, HZ_ROOF - HZ_DOOR + 0.02), "M_Super")
hg.build(parent=ROOT)
gd = Part("Hangar_Guides")
for x0, x1 in DOOR_X:
    for xx in (x0 + 0.08, x1 - 0.08):
        gd.box((xx, HY0 + 0.2, (HZ0 + HZ_DOOR) / 2), (0.12, 0.3, HZ_DOOR - HZ0 - 0.02), "M_FitDark")
fine(gd.build(parent=ROOT))
NP = 9
PH = (HZ_DOOR - HZ0) / NP
PY = HY0 + 0.3
top_travel = HZ_DOOR + 0.06 - HZ0
for nm, (x0, x1) in zip(("P", "S"), DOOR_X):
    for k in range(NP):
        zb = HZ0 + k * PH
        travel = HZ_DOOR + 0.06 - zb
        e = empty("Hangar_Door_%s_Slide_%02d" % (nm, k + 1), ((x0 + x1) / 2, PY, zb), ROOT)
        e["lift_m"] = float(travel)
        e["win1"] = float(travel / top_travel)
        e["rate"] = 0.12
        p = Part("Hangar_Door_%s_Panel_%02d" % (nm, k + 1))
        p.box(((x0 + x1) / 2, PY, zb + PH / 2), (x1 - x0 + 0.1, 0.06, PH - 0.01), "M_Shutter")
        p.build(parent=e, pivot=((x0 + x1) / 2, PY, zb))
    empty("Hangar_Spot_" + nm, ((x0 + x1) / 2, -24.0, HZ0), ROOT)

# hangar interior (spec 3): drawn only while a door is open (ModelRig Interior_* with show_groups)
IH = empty("Interior_Hangar", (0, 0, 0), ROOT)
IH["show_groups"] = "Hangar"
lin = Part("Interior_Hangar_Liner")
for x0, x1 in ((-HW + 0.42, -2.22), (2.22, HW - 0.42)):
    ya, yb = HY0 + 0.52, -18.03
    za, zb = HZ0 + 0.015, HZ_ROOF - 0.02
    # inward-facing open box: floor, ceiling, two walls, back (front is the door)
    lin.face([(x0, ya, za), (x0, yb, za), (x1, yb, za), (x1, ya, za)][::-1], "M_HangarFloor")
    lin.face([(x0, ya, zb), (x1, ya, zb), (x1, yb, zb), (x0, yb, zb)][::-1], "M_Interior")
    lin.face([(x0, ya, za), (x0, ya, zb), (x0, yb, zb), (x0, yb, za)][::-1], "M_Interior")
    lin.face([(x1, ya, za), (x1, yb, za), (x1, yb, zb), (x1, ya, zb)][::-1], "M_Interior")
    lin.face([(x0, yb, za), (x0, yb, zb), (x1, yb, zb), (x1, yb, za)][::-1], "M_Interior")
lin.build(parent=IH, recalc=False)
lt = Part("Interior_Hangar_Lights")
for xc in (-4.3, 4.3):
    for dx in (-1.0, 1.0):
        lt.box((xc + dx, -24.5, HZ_ROOF - 0.06), (0.25, 10.0, 0.08), "M_Light")
    lt.box((xc, -24.0, HZ0 + 0.03), (0.35, 12.0, 0.03), "M_Metal")                        # RAST track run-in
lt.build(parent=IH)

# gallery over the hangar doors and round the sides (spec 2.3)
ga = Part("Hangar_Gallery")
GP = [(-HW - 0.7, HY0 - 1.0), (HW + 0.7, HY0 - 1.0), (HW + 0.7, -22.0), (-HW - 0.7, -22.0)]
ga.box((0, HY0 - 0.5, Z03 - 0.1), (2 * HW + 1.4, 1.0, 0.2), "M_Super")
for s in (-1, 1):
    ga.box((s * (HW + 0.35), (HY0 - 22.0) / 2, Z03 - 0.1), (0.7, 22.0 - (-HY0), 0.2), "M_Super")
    for yy in np.arange(HY0 - 0.8, -22.0, 2.0):
        ga.face([(s * HW, yy, Z03 - 1.0), (s * (HW + 0.6), yy, Z03 - 0.2), (s * HW, yy, Z03 - 0.2)], "M_Super")
for xx in np.arange(-HW, HW + 0.1, 2.0):
    ga.face([(xx, HY0, Z03 - 1.0), (xx, HY0 - 0.9, Z03 - 0.2), (xx, HY0, Z03 - 0.2)], "M_Super")
ga.build(parent=ROOT)

# ------------------------------------------------------------------ aft radar block (port half) and aft funnel group
AR = xrect(-31.0, -20.0, -7.0, 1.0, c=0.3)
leaning("Aft_Block", lambda d: xrect(-31.0 + d, -20.0 - d, -7.0 + d, 1.0 - d, c=0.3), Z03 - 0.02, 18.2)
AF = crect(-23.5, -16.5, 3.5, c=0.5, xc=3.0)
block("Aft_Funnel_House", [(Z03 - 0.05, AF), (17.5, offset_poly(AF, 0.15))])
stacks("Aft_Stacks", [(3.0, -17.3, 0.9), (2.0, -17.6, 0.6), (3.0, -19.6, 2.1), (3.0, -21.9, 2.1)], 17.4, 20.2)

# ------------------------------------------------------------------ SPY-1 faces (spec 2.4)
spy = Part("SPY_Arrays")
rim = Part("SPY_Rims")


def octagon(a):
    R = a / 2 / math.cos(math.radians(22.5))
    return [(R * math.cos(math.radians(22.5 + 45 * k)), R * math.sin(math.radians(22.5 + 45 * k))) for k in range(8)]


def spy_face(c, n):
    n = Vector(n).normalized()
    up = Vector((0, 0, 1)) - n * n.z
    up.normalize()
    side = up.cross(n).normalized()
    c = Vector(c)
    o_out, o_in = octagon(4.2), octagon(3.7)
    P = lambda uv, d: c + side * uv[0] + up * uv[1] + n * d
    # flush rim (critic r1 K5: proud slabs read as propped-on panels): annulus 4 cm proud, back sunk 5 cm into the wall,
    # array face 2 cm proud inside it
    rim.rings([[P(p, -0.05) for p in o_out], [P(p, 0.04) for p in o_out]], "M_Super", cap0=False, cap1=False)
    for k in range(8):
        j = (k + 1) % 8
        rim.face([P(o_out[k], 0.04), P(o_out[j], 0.04), P(o_in[j], 0.04), P(o_in[k], 0.04)], "M_Super")
    rim.rings([[P(p, 0.04) for p in o_in], [P(p, 0.02) for p in o_in]], "M_Super", cap0=False, cap1=False)
    spy.face([P(p, 0.02) for p in o_in], "M_SPY")


def wall_y(y_base, z_base, z, sgn):
    return y_base - sgn * TL * (z - z_base)


ca, sa = math.cos(math.radians(10)), math.sin(math.radians(10))
spy_face((2.3, wall_y(35.0, Z02, 14.4, 1), 14.4), (0, ca, sa))                            # forward
spy_face((7.5 - TL * (14.4 - Z02), 26.8, 14.4), (ca, 0, sa))                               # starboard
spy_face((-3.0, -31.0 + TL * (16.1 - Z03), 16.1), (0, -ca, sa))                            # aft
spy_face((-7.0 + TL * (16.1 - Z03), -25.5, 16.1), (-ca, 0, sa))                            # port
spy.build(parent=ROOT, recalc=False)
rim.build(parent=ROOT, recalc=False)

# ------------------------------------------------------------------ flight deck (spec 4)
FD = [(-4.7, -52.5), (4.7, -52.5), (7.2, -50.0), (7.2, -31.05), (-7.2, -31.05), (-7.2, -50.0)]
fd = Part("Flight_Deck")
fd.rings([ring(FD, Z01 - 0.3), ring(FD, Z01)], "M_Super")
fd.build(parent=ROOT)
# critic r1 K9 (see-through underside): house carried out to half-width 6.1 under the deck, leaving the 1.1 m side
# passages under the overhang, with a 6 m bay each side for the SVTT tubes (sockets at x 5.25, Y -42)
FH = [(-4.0, -52.0), (4.0, -52.0), (6.1, -49.9), (6.1, -45.0), (3.0, -45.0), (3.0, -39.0), (6.1, -39.0), (6.1, -31.0),
      (-6.1, -31.0), (-6.1, -39.0), (-3.0, -39.0), (-3.0, -45.0), (-6.1, -45.0), (-6.1, -49.9)]
block("Flight_Deck_House", [(Z_MAIN - 0.05, FH), (Z01 - 0.28, FH)])
stn = Part("Flight_Deck_Stanchions")
for s in (-1, 1):
    for yy in np.arange(-49.5, -31.5, 3.0):
        stn.box((s * 6.85, yy, (Z_MAIN + Z01 - 0.3) / 2 + 0.07), (0.25, 0.25, Z01 - 0.3 - Z_MAIN), "M_Super")
stn.build(parent=ROOT)
net = Part("Flight_Deck_Nets")
edges = [((7.2, -50.0), (7.2, -31.3)), ((-7.2, -31.3), (-7.2, -50.0)), ((4.7, -52.5), (7.2, -50.0)), ((-7.2, -50.0), (-4.7, -52.5)),
         ((-4.7, -52.5), (-3.95, -52.5)), ((-2.85, -52.5), (2.85, -52.5)), ((3.95, -52.5), (4.7, -52.5))]
# aft net is open at x +-3.4 where the main-deck stairs come up (Takeru 2026-12-12: ladders ran through the nets)
for a, b in edges:
    a, b = Vector((a[0], a[1], Z01 - 0.12)), Vector((b[0], b[1], Z01 - 0.12))
    t = (b - a).normalized(); o = Vector((t.y, -t.x, 0))                                     # outward (CW plan order)
    if o.dot(Vector((a.x + b.x, a.y + b.y + 83.0, 0))) < 0:
        o = -o
    q0, q1 = a + o * 1.4 - Vector((0, 0, 0.15)), b + o * 1.4 - Vector((0, 0, 0.15))
    net.face([a, b, q1, q0], "M_Net")
    net.cyl(q0, q1, 0.04, "M_Fit", seg=6)                                                      # outer frame tube
    n = max(1, int((b - a).length / 2.5))
    for k in range(n + 1):
        p = a.lerp(b, k / n)
        net.cyl(p, p + o * 1.4 - Vector((0, 0, 0.15)), 0.035, "M_Fit", seg=6, cap0=False)
fine(net.build(parent=ROOT, recalc=False))
# Flight_Control_Cupola removed (Takeru 2026-12-12 "what is this?"; not on any reference photo)
empty("Helo_Spot", (0, -43.0, Z01), ROOT)

glass.build(parent=ROOT, recalc=False)
fine(frames.build(parent=ROOT, recalc=False))
