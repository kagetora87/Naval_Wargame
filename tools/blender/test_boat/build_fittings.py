# Test boat fittings: twin outboards on their tilt and steering rig (Tilt_Cover_N: 0 = down, 1 = tilted up 70 deg;
# Steer_Outboard_P/S turned by PlaningCraft; Prop_P/S_Rot), wheel, throttle box, compass, grab tubes, cleats,
# lifting eyes, bow eye, lights, antenna, rigging hoses, "800" numbers and the generic maker's chevron.
# Spec sections 3-6.
import math
import bpy
from mathutils import Vector, Matrix
from shipkit.geo import Part, root, fine, empty, cover, under
from shipkit.hullform import propeller
from test_boatlib import (Y, DECK, sheer, hbo, rblock, fillet, sweep_tube, BAND_TOP, collar_inner, deck_z, hull_half)

ROOT = root()


def P(x, s, z):
    return Vector((x, Y(s), z))


# ------------------------------------------------------------------ outboards
TILT_S, TILT_Z = -0.06, 0.58          # tilt pin at the top of the clamp bracket
SW_S = -0.20                          # steering swivel axis
OB_X = 0.36


def Z(z):
    """The outboard below was laid out for a 0.50 m cowl base; ref3 puts the cowl top ~0.68 m above the collar and the
    skeg ~0.25 m below the keel, so every outboard height goes through this one linear map (cowl 0.70-1.30)."""
    return -0.62 + (z + 0.77) * (1.32 / 1.27)


def remap(part):
    for v in part.bm.verts:
        v.co.z = Z(v.co.z)


COWL_S0, COWL_S1 = -0.16, -0.94
APRON = 0.92          # lower cowl tucked in under the parting line (tb1 K7: a visible step, was 0.96)


def cowl_frame(u):
    """Cowl section at u (0 front .. 1 back): half-width, top, base and parting-line (shoulder) heights."""
    e = max(0.0, 1 - abs(2 * u - 1) ** 3.2) ** (1 / 3.2)            # rounded front/back ends
    e = max(e, 0.04)
    hw = 0.275 * (1.0 - 0.15 * u) * (0.35 + 0.65 * e)
    ztop = 1.10 - 0.07 * u ** 1.6 - (1 - e) * 0.16
    zb = 0.50 + (1 - e) * 0.10
    return hw, ztop, zb, zb + (ztop - zb) * 0.60


def cowl_half(u, z):
    """Half-width of the cowl surface at u and (pre-remap) height z."""
    hw, ztop, zb, zsh = cowl_frame(u)
    if z >= zsh:
        sa = min(1.0, ((z - zsh) / (ztop - zsh)) ** (1 / 0.7))
        return hw * ((1 - sa * sa) ** 0.5) ** 0.45
    sa = min(1.0, ((zsh - z) / (zsh - zb)) ** 2)
    return hw * APRON * ((1 - sa * sa) ** 0.5) ** 0.3


def cowl(part, xc, m="M_Cowl"):
    """Upper cowling: domed top falling to the rear, narrower at the back, rounded ends, down to the parting line;
    the lower cowl (apron) is a separate grey moulding tucked in under it, so the split reads as a step."""
    up, lo = [], []
    n = 22
    for k in range(n + 1):
        u = k / n
        s = COWL_S0 + (COWL_S1 - COWL_S0) * u
        hw, ztop, zb, zsh = cowl_frame(u)
        ru, rl = [], []
        for j in range(13):                                  # upper: superellipse dome, lip 12 mm below the line
            a = math.pi * j / 12
            ca, sa = math.cos(a), math.sin(a)
            ru.append(P(xc + hw * math.copysign(abs(ca) ** 0.45, ca), s, zsh + (ztop - zsh) * sa ** 0.7))
        ru = [P(xc + hw * 1.0, s, zsh - 0.012)] + ru + [P(xc - hw * 1.0, s, zsh - 0.012)]
        ru += [P(xc - hw * APRON, s, zsh - 0.012), P(xc + hw * APRON, s, zsh - 0.012)]   # underside lip
        for j in range(13):                                  # lower apron
            a = math.pi + math.pi * j / 12
            ca, sa = math.cos(a), math.sin(a)
            rl.append(P(xc + hw * APRON * math.copysign(abs(ca) ** 0.3, ca), s, zsh + (zb - zsh) * abs(sa) ** 0.5))
        up.append(ru); lo.append(rl)
    part.rings(up, m, smooth=True)
    part.rings(lo, "M_CowlLow", smooth=True)


def leg(part, xc):
    """Midsection and leg (aerofoil), anti-ventilation and spray plates, torpedo gearcase and skeg."""
    def foil(z, chord, th, s_lead):
        pts = []
        for j in range(14):
            a = 2 * math.pi * j / 14
            u = 0.5 - 0.5 * math.cos(a)                  # 0 lead .. 1 trail
            t = th * 2.6 * (math.sqrt(u) - u) * 0.9 * (1 if j < 7 else -1)
            pts.append(P(xc + t, s_lead - u * chord, z))
        return pts
    rings = []
    # tb1 K7: thick midsection tapering to a slim leg above the gearcase
    for z, ch, th, sl in ((0.52, 0.50, 0.24, -0.25), (0.36, 0.46, 0.19, -0.26), (0.10, 0.40, 0.14, -0.30),
                          (-0.20, 0.36, 0.115, -0.33), (-0.44, 0.38, 0.11, -0.33)):
        rings.append(foil(z, ch, th, sl))
    part.rings(rings, "M_Leg", smooth=True)
    for z, w, l, s0 in ((-0.42, 0.13, 0.44, -0.24), (-0.30, 0.09, 0.30, -0.27)):       # plates
        part.prism([(xc - w * 0.6, Y(s0 - l)), (xc + w * 0.6, Y(s0 - l)), (xc + w, Y(s0 - 0.05)), (xc, Y(s0)),
                    (xc - w, Y(s0 - 0.05))][::-1], z - 0.008, z + 0.008, "M_Leg")
    part.lathe([(0.0, 0.0), (0.035, 0.03), (0.055, 0.10), (0.058, 0.25), (0.052, 0.40), (0.045, 0.46)],
               P(xc, -0.21, -0.56), "M_Leg", seg=16, axis='Y', yaw=180)
    sk = [P(xc, -0.30, -0.60), P(xc, -0.58, -0.60), P(xc, -0.66, -0.76), P(xc, -0.55, -0.77)]
    part.rings([[p + Vector((-0.012, 0, 0)) for p in sk], [p + Vector((0.012, 0, 0)) for p in sk]], "M_Leg")


for nm, sg, cn in (("P", -1, 1), ("S", 1, 2)):
    xc = sg * OB_X
    tilt = cover("Tilt_Cover_%d" % cn, P(xc, TILT_S, TILT_Z), 0.0, -70.0)          # local X: lower unit swings aft and up
    steer = empty("Steer_Outboard_" + nm, P(xc, SW_S, TILT_Z), tilt)
    br = Part("Outboard_%s_Bracket" % nm)                     # clamp bracket on the transom (stays put)
    for dx in (-0.10, 0.10):
        br.box(P(xc + dx, -0.03, 0.44), (0.03, 0.10, 0.26), "M_Leg", bevel=0.01)
    br.cyl(P(xc - 0.13, TILT_S, TILT_Z), P(xc + 0.13, TILT_S, TILT_Z), 0.028, "M_Steel", seg=12)
    br.build(parent=ROOT)
    sw = Part("Outboard_%s_Swivel" % nm)                     # swivel bracket, tilts with the engine
    sw.cyl(P(xc, SW_S + 0.06, 0.28), P(xc, SW_S + 0.06, 0.72), 0.045, "M_Leg", seg=12)
    sw.box(P(xc, -0.10, 0.55), (0.16, 0.12, 0.10), "M_Leg", bevel=0.02)
    under(sw.build(parent=ROOT), tilt)
    eng = Part("Outboard_" + nm)
    cowl(eng, xc)
    leg(eng, xc)
    remap(eng)
    under(eng.build(parent=ROOT), steer)
    gr = Part("Outboard_%s_Graphic" % nm)                    # generic "250" + stripes, conforming to both cowl sides
    for side in (-1, 1):
        us = [(su - COWL_S0) / (COWL_S1 - COWL_S0) for su in (-0.34, -0.44, -0.54, -0.64, -0.74)]
        zs = (0.845, 0.895, 0.945, 0.99)                       # white upper cowl only (above the parting line)
        grid = [[P(xc + side * (cowl_half(u, z) + 0.008), COWL_S0 + (COWL_S1 - COWL_S0) * u, z) for z in zs] for u in us]
        for i in range(len(us) - 1):
            for j in range(len(zs) - 1):
                a, b, c, d = grid[i][j], grid[i + 1][j], grid[i + 1][j + 1], grid[i][j + 1]
                gr.face([b, a, d, c] if side > 0 else [a, b, c, d], "M_CowlMark")
    remap(gr)
    under(gr.build(parent=ROOT, recalc=False), steer)
    prop = propeller("Prop_" + nm, P(xc, -0.68, Z(-0.56)), 0.20, side=sg, blades=3, m="M_Steel")
    under(prop, steer)
    for c in prop.children:
        fine(c)

# rigging hoses from the transom to each engine (black, sagging)
ho = Part("Rigging_Hoses")
for sg in (-1, 1):
    sweep_tube(ho, fillet([P(sg * 0.12, 0.30, 0.36), P(sg * 0.18, 0.14, 0.50), P(sg * 0.28, -0.02, 0.62), P(sg * 0.33, -0.20, 0.76)], 0.08),
               0.022, "M_Black", seg=8)
fine(ho.build(parent=ROOT))

# ------------------------------------------------------------------ helm: wheel, throttle box, compass, grab tubes
import test_boatlib  # noqa
from mathutils import Matrix
whl = Part("Helm_Wheel")
hub = P(-0.18, 3.17, 1.21)            # console raised 0.10 (tb1 K6); hub follows the dash slope
ax = Vector((0, -math.cos(math.radians(35)), math.sin(math.radians(35))))        # wheel shaft: aft and up
u = ax.orthogonal().normalized(); v = ax.cross(u)
rim = [hub + ax * 0.03 + (u * math.cos(2 * math.pi * k / 28) + v * math.sin(2 * math.pi * k / 28)) * 0.17 for k in range(28)]
sweep_tube(whl, rim, 0.014, "M_Black", seg=8, closed=True)
for k in range(3):
    a = 2 * math.pi * k / 3 + 0.5
    sweep_tube(whl, [hub + ax * 0.04, hub + ax * 0.03 + (u * math.cos(a) + v * math.sin(a)) * 0.165], 0.010, "M_Steel", seg=6)
whl.cyl(hub - ax * 0.06, hub + ax * 0.05, 0.03, "M_Black", seg=12)
fine(whl.build(parent=ROOT))
th = Part("Throttle_Box")
rblock(th, 0.20, 0.36, 3.38, 3.56, 1.355, 1.44, "M_Black", r=0.02, top_r=0.02, k=2)
for dx in (0.25, 0.31):
    sweep_tube(th, fillet([P(dx, 3.47, 1.43), P(dx, 3.44, 1.56), P(dx, 3.38, 1.59)], 0.03), 0.009, "M_Steel", seg=6)
th.dome(P(0.0, 3.50, 1.36), 0.06, 0.07, "M_Glass", seg=16, rings=5, skirt=0.02)               # compass bubble
fine(th.build(parent=ROOT))
gt = Part("Console_Grabs")
for sg in (-1, 1):
    x = sg * 0.49
    sweep_tube(gt, fillet([P(sg * 0.43, 3.25, 0.62), P(x, 3.30, 0.62), P(x, 3.30, 1.05), P(sg * 0.43, 3.30, 1.05)], 0.04), 0.013,
               "M_Steel", seg=8)
fine(gt.build(parent=ROOT))

# ------------------------------------------------------------------ deck hardware
hw = Part("Deck_Hardware")
for sg in (-1, 1):
    for s in (0.70, 4.0, 6.9):                    # horn cleats on the collar top
        xc = sg * (hbo(s) - 0.20)
        z = sheer(s) - 0.002
        hw.box(P(xc, s, z + 0.012), (0.05, 0.10, 0.024), "M_Steel", bevel=0.01)
        hw.cyl(P(xc, s - 0.10, z + 0.05), P(xc, s + 0.10, z + 0.05), 0.014, "M_Steel", seg=8)
        hw.box(P(xc, s, z + 0.035), (0.022, 0.05, 0.03), "M_Steel")
    for s, z in ((0.9, 0.593), (6.6, 0.871)):        # lifting eyes (D-rings on pads)
        c = P(sg * 0.80 if s < 3 else sg * 0.28, s, z)
        hw.cyl(c, c + Vector((0, 0, 0.012)), 0.035, "M_Steel", seg=12)
        ring = [c + Vector((0, 0.035 * math.cos(math.pi * k / 10), 0.012 + 0.05 * math.sin(math.pi * k / 10))) for k in range(11)]
        sweep_tube(hw, ring, 0.008, "M_Steel", seg=6)
eye = [P(0, 7.985 + 0.05 * math.sin(math.pi * k / 10), 0.64 + 0.06 * math.cos(math.pi * k / 10)) for k in range(11)]
sweep_tube(hw, eye, 0.012, "M_Steel", seg=8)                  # bow towing eye
fine(hw.build(parent=ROOT))

li = Part("Lights")
pl = P(0.0, 0.92, 2.085)
li.cyl(pl, pl + Vector((0, 0, 0.15)), 0.012, "M_Black", seg=8)
li.cyl(pl + Vector((0, 0, 0.15)), pl + Vector((0, 0, 0.21)), 0.028, "M_Light", seg=12)
li.cyl(P(-0.60, 0.70, 2.085), P(-0.60, 0.70, 3.10), 0.012, "M_Black", r1=0.005, seg=8)     # whip antenna
li.cyl(P(-0.60, 0.70, 2.09), P(-0.60, 0.70, 2.16), 0.02, "M_Black", seg=8)
for sg, m in ((-1, "M_NavRed"), (1, "M_NavGreen")):                                          # side lights on the screen feet
    c = P(sg * 0.47, 3.60, 1.28)
    li.box(c, (0.03, 0.08, 0.05), m, bevel=0.008)
fine(li.build(parent=ROOT))

# ------------------------------------------------------------------ markings: "800" both sides, generic chevron aft
mk = Part("Markings")


def collar_patch(s0, s1, z0, z1, side, m, n=10, rows=6, off=0.006):
    """Strip conforming to the collar's outer face from z0 to z1 below the collar top (offset 6 mm; several rows so
    the chords stay outside the curved face)."""
    from test_boatlib import collar_section
    prof = sorted([(nn, d) for nn, d, _m in collar_section() if d > -BAND_TOP - 0.02 and nn > -0.2], key=lambda q: q[1])

    def n_at(zz):
        for (n0, d0), (n1, d1) in zip(prof[:-1], prof[1:]):
            if d0 <= zz <= d1:
                return n0 + (n1 - n0) * (zz - d0) / max(1e-6, d1 - d0)
        return prof[0][0]
    grid = []
    for k in range(n + 1):
        s = s0 + (s1 - s0) * k / n
        zt = sheer(s)
        grid.append([P(side * (hbo(s) + n_at(-(z0 + (z1 - z0) * j / rows)) + off), s, zt - (z0 + (z1 - z0) * j / rows))
                     for j in range(rows + 1)])
    for a, b in zip(grid[:-1], grid[1:]):
        for j in range(rows):
            q = [a[j], b[j], b[j + 1], a[j + 1]] if side > 0 else [b[j], a[j], a[j + 1], b[j + 1]]
            mk.face(q, m)


for side in (-1, 1):
    collar_patch(6.45, 7.15, 0.20, 0.03, side, "M_Num", n=8, off=0.012)
    collar_patch(0.55, 0.95, 0.21, 0.07, side, "M_Badge", n=4)
mk.build(parent=ROOT, recalc=False)

# ------------------------------------------------------------------ crew spot: the driver stands at the wheel
# PlaningCraft stands a crew figure 0.35 m forward of Rider_Stand (its jet-ski footwell offset).
empty("Rider_Stand", P(-0.18, 2.60, DECK), ROOT)

# ------------------------------------------------------------------ sea masks over the open cockpit
# tb1 critic K2: the deck sits only 0.11-0.20 m above the waterline, so in a seaway the ocean surface drew foam across
# the cockpit floor. ModelRig registers WaterMask_* empties with Water.Ocean (surface discarded inside each box; half
# sizes in Godot local axes x = starboard, up, fwd = bow). Each box starts just under the deck and stays inside the
# hull liner (hull_half's inner point), so open sea beside the hull is never cut away.
def sea_mask(name, s0, s1):
    ss = [s0 + (s1 - s0) * i / 12 for i in range(13)]
    top = min(sheer(s) for s in ss) - 0.01          # up to the tube top (tb3: 0.12 lower let the swell show in the aft cockpit; 1.9 m drew a pale sheet in tb2)
    z0 = min(deck_z(s) for s in ss) - 0.03
    hx = min(hull_half(s)[-4][0] for s in ss) - 0.04
    wm = empty("WaterMask_" + name, P(0.0, 0.5 * (s0 + s1), 0.5 * (z0 + top)), ROOT)
    wm["half_x"] = round(hx, 3)
    wm["half_up"] = round(0.5 * (top - z0), 3)
    wm["half_fwd"] = round(0.5 * (s1 - s0), 3)
    print("sea mask", name, "s %.2f..%.2f z %.2f..%.2f half_x %.2f" % (s0, s1, z0, top, hx))


sea_mask("Aft", 0.0, 3.0)
sea_mask("Mid", 3.0, 5.5)
sea_mask("Fwd", 5.5, 6.6)
print("fittings done")
