# Type 071 well deck (spec 5): the dock itself is cut out of the hull in post.py (floor Z 0.5, X +/-9, Y -101 .. 38,
# overhead 8.4); this stage builds what is inside it and the stern gate.
#  - WellGate: two hinged leaves in the raked transom plane. WellGate_Cover_Lower (hinge on the sill, falls aft 76 deg to
#    a ramp just under the surface) and WellGate_Cover_Upper (hinge at the opening head, swings aft and up 112 deg to
#    horizontal). win0/win1 sequence them so they never cross (upper 0 .. 0.6, lower 0.3 .. 1.0); rate = group value
#    per second (about 16 s a full open). Rotary hinge actuators sit in the cheeks on the hinge axes.
#  - Interior: wall frames, timber fender battens, catwalks with rails, overhead girders, a travelling gantry beam, flood
#    lights, traffic lights and depth boards at the gate, floor guide stripes, vehicle ramp into a portal forward.
#  - Landing craft handling empties: WellDeck_Spot_1..4 (Type 726 LCAC, single file), WellDeck_LCM_1..4 (conventional
#    craft side by side), lanes Lane_Well_n / Lane_LCM_n from 50 m astern through the gate to each spot (+Y = heading).
import math
import numpy as np
import bpy
from mathutils import Vector
from yzlib import Part, empty, fine, rail, spot, lane, cover, under, transom_y, WELL, MAIN_DECK

ROOT = bpy.data.objects["Yuzhao"]
W = WELL
HX = W["hx"]
TT = math.tan(math.radians(22.0))
SLOPE = Vector((0, -math.sin(math.radians(22.0)), math.cos(math.radians(22.0))))    # up the transom plane
NIN = Vector((0, math.cos(math.radians(22.0)), math.sin(math.radians(22.0))))       # inboard normal of the transom
LEAF_T = 0.35
Z_MEET = 4.77                                   # leaves meet here
Z_HEAD = 8.45                                   # upper hinge (outer face); opening head cut to 8.65


def tpt(z, x=0.0, d=0.0):
    """Point on the transom plane at height z (outer face), moved d inboard along its normal."""
    return Vector((x, transom_y(z), z)) + NIN * d


def leaf(name, z0, z1):
    """Gate leaf between heights z0 < z1 on the transom plane: a 0.35 m plated outer box, 17.9 wide, with a stiffener
    grid behind an inner skin 0.3 further in (the lower leaf's inner skin is the ramp surface, with cleats)."""
    p = Part(name)
    hw = HX - 0.05
    a = tpt(z0); b = tpt(z1)
    ring = lambda x: [Vector((x, 0, 0)) + a, Vector((x, 0, 0)) + b, Vector((x, 0, 0)) + b + NIN * LEAF_T, Vector((x, 0, 0)) + a + NIN * LEAF_T]
    p.rings([ring(-hw), ring(hw)], "M_GateOut")
    L = (b - a).length
    # inner stiffeners: 5 vertical webs, 2 horizontal
    for x in np.linspace(-hw + 0.6, hw - 0.6, 6):
        q0 = a + NIN * (LEAF_T - 0.02) + Vector((x, 0, 0)) + SLOPE * 0.15      # webs bed 2 cm into the plating
        q1 = b + NIN * (LEAF_T - 0.02) + Vector((x, 0, 0)) - SLOPE * 0.15
        p.rings([[q0 + Vector((-0.07, 0, 0)), q0 + Vector((0.07, 0, 0)), q0 + Vector((0.07, 0, 0)) + NIN * 0.28, q0 + Vector((-0.07, 0, 0)) + NIN * 0.28],
                 [q1 + Vector((-0.07, 0, 0)), q1 + Vector((0.07, 0, 0)), q1 + Vector((0.07, 0, 0)) + NIN * 0.28, q1 + Vector((-0.07, 0, 0)) + NIN * 0.28]], "M_GateIn")
    sk = [a + NIN * (LEAF_T + 0.25), b + NIN * (LEAF_T + 0.25)]               # skin overlaps the web edges
    p.rings([[sk[0] + Vector((x, 0, 0)), sk[1] + Vector((x, 0, 0)), sk[1] + Vector((x, 0, 0)) + NIN * 0.03, sk[0] + Vector((x, 0, 0)) + NIN * 0.03]
             for x in (-hw, hw)], "M_GateIn")
    for t in (0.33, 0.66):
        q = a.lerp(b, t) + NIN * (LEAF_T - 0.02)
        p.rings([[q + Vector((x, 0, 0)) - SLOPE * 0.08, q + Vector((x, 0, 0)) + SLOPE * 0.08,
                  q + Vector((x, 0, 0)) + SLOPE * 0.08 + NIN * 0.22, q + Vector((x, 0, 0)) - SLOPE * 0.08 + NIN * 0.22] for x in (-hw + 0.2, hw - 0.2)], "M_GateIn")
    # outer face: horizontal stiffener ribs (critic 1: blank slab), 0.12 proud, every ~1.2 m up the leaf
    n_r = max(2, int((b - a).length / 1.2))
    for k in range(1, n_r):
        q = a.lerp(b, k / n_r) - NIN * 0.06
        p.rings([[q + Vector((x, 0, 0)) - SLOPE * 0.09, q + Vector((x, 0, 0)) + SLOPE * 0.09,
                  q + Vector((x, 0, 0)) + SLOPE * 0.09 + NIN * 0.07, q + Vector((x, 0, 0)) - SLOPE * 0.09 + NIN * 0.07]
                 for x in (-hw + 0.3, hw - 0.3)], "M_GateOut")
    return p


# ---- lower leaf: hinge on the outer face at the sill (Z 0.5); top falls aft (rotation +X tilts local up toward -Y)
lo_h = tpt(W["z0"])
e_lo = cover("WellGate_Cover_Lower", lo_h, 0.0, 76.0, win0=0.3, win1=1.0, rate=0.06)
lp = leaf("WellGate_Leaf_Lower", W["z0"], Z_MEET - 0.015)
# anti-slip cleats across the outer (ramp) face
a = tpt(W["z0"]); b = tpt(Z_MEET)
for t in np.linspace(0.08, 0.92, 9):
    q = a.lerp(b, t)
    q = q + NIN * (LEAF_T + 0.27)                                            # cleats stand on the skin (0.28 face)
    lp.rings([[q + Vector((x, 0, 0)) - SLOPE * 0.05, q + Vector((x, 0, 0)) + SLOPE * 0.05,
               q + Vector((x, 0, 0)) + SLOPE * 0.05 + NIN * 0.06, q + Vector((x, 0, 0)) - SLOPE * 0.05 + NIN * 0.06] for x in (-HX + 0.8, HX - 0.8)], "M_Metal")
for sx in (-1, 1):                                                       # ramp side curbs (inner face = ramp surface)
    q0 = a + NIN * (LEAF_T + 0.27) + Vector((sx * (HX - 0.3), 0, 0)); q1 = b + NIN * (LEAF_T + 0.27) + Vector((sx * (HX - 0.3), 0, 0))
    lp.rings([[q0 + Vector((-0.12, 0, 0)), q1 + Vector((-0.12, 0, 0)), q1 + Vector((-0.12, 0, 0)) + NIN * 0.32, q0 + Vector((-0.12, 0, 0)) + NIN * 0.32],
              [q0 + Vector((0.12, 0, 0)), q1 + Vector((0.12, 0, 0)), q1 + Vector((0.12, 0, 0)) + NIN * 0.32, q0 + Vector((0.12, 0, 0)) + NIN * 0.32]], "M_Yellow")
under(lp.build(), e_lo)
# ---- upper leaf: hinge on the outer face at the opening head; yaw 180 so +rotation swings its lower edge aft and up
up_h = tpt(Z_HEAD)
e_up = cover("WellGate_Cover_Upper", up_h, 180.0, 112.0, win0=0.0, win1=0.6, rate=0.06)
under(leaf("WellGate_Leaf_Upper", Z_MEET + 0.015, Z_HEAD).build(), e_up)

# rotary hinge actuators in the cheeks (fixed, on the hinge axes); knuckles ride their leaves
act = Part("WellGate_Actuators")
for z in (W["z0"], Z_HEAD):
    c = tpt(z)
    for s in (-1, 1):
        act.cyl(c + Vector((s * (HX + 0.02), 0, 0)), c + Vector((s * (HX + 0.9), 0, 0)), 0.45, "M_Metal", seg=20)
        act.cyl(c + Vector((s * (HX + 0.9), 0, 0)), c + Vector((s * (HX + 1.05), 0, 0)), 0.38, "M_Yellow", seg=16)
act.build(parent=ROOT)
for z, e, nm in ((W["z0"], e_lo, "WellGate_Knuckles_Lower"), (Z_HEAD, e_up, "WellGate_Knuckles_Upper")):
    k = Part(nm)
    c = tpt(z) + NIN * 0.05
    for x in (-6.0, -2.0, 2.0, 6.0):
        k.cyl(c + Vector((x - 0.4, 0, 0)), c + Vector((x + 0.4, 0, 0)), 0.2, "M_Metal", seg=12)
    under(k.build(), e)

# ---- interior (post.py cuts the dock; these sit on its walls, floor and overhead)
fr = Part("Well_Frames")
for y in np.arange(W["y0"] + 2.0, W["y1"] - 0.5, 2.4):
    for s in (-1, 1):
        fr.box((s * (HX - 0.12), y, (W["z0"] + W["z1"]) / 2), (0.24, 0.3, W["z1"] - W["z0"] - 0.02), "M_WellWall")
for y in np.arange(W["y0"] + 3.0, W["y1"] - 1.0, 4.8):                # overhead girders
    fr.box((0, y, W["z1"] - 0.3), (2 * HX - 0.05, 0.35, 0.6), "M_WellWall")
fr.build(parent=ROOT)
fd = Part("Well_Fenders")                                                # timber battens 0.8 .. 3.5
for s in (-1, 1):
    for z in (0.9, 1.75, 2.6, 3.45):
        fd.box((s * (HX - 0.31), (W["y0"] + 1.0 + W["y1"]) / 2, z), (0.14, W["y1"] - W["y0"] - 3.0, 0.3), "M_Timber")
fd.build(parent=ROOT)
cw = Part("Well_Catwalks")                                               # 1.0 m catwalks at Z 5.2 on brackets
for s in (-1, 1):
    x0 = s * (HX - 0.24 - 0.5)
    cw.box((x0, (W["y0"] + 2.0 + W["y1"]) / 2, 5.2), (1.0, W["y1"] - W["y0"] - 3.5, 0.12), "M_Grating")
    for y in np.arange(W["y0"] + 3.0, W["y1"] - 1.0, 4.8):
        cw.box((s * (HX - 0.6), y, 4.95), (0.7, 0.12, 0.38), "M_Metal")
    rail(cw, [(s * (HX - 1.24), W["y0"] + 2.5, 5.26), (s * (HX - 1.24), W["y1"] - 2.0, 5.26)], h=1.05, spacing=2.4, m="M_Yellow")
fine(cw.build(parent=ROOT))
lt = Part("Well_Lights")
for y in np.arange(W["y0"] + 3.0, W["y1"] - 1.0, 9.6):
    for s in (-1, 1):
        lt.box((s * 5.0, y + 0.5, W["z1"] - 0.05), (0.5, 0.5, 0.12), "M_HangarLight")      # on the overhead
lt.build(parent=ROOT)
# travelling gantry: beam on wall rails at Z 7.2, parked at Y -60, with a hoist trolley
gt = Part("Well_Gantry")
for s in (-1, 1):
    gt.box((s * (HX - 0.3), (W["y0"] + W["y1"]) / 2, 7.2), (0.25, W["y1"] - W["y0"] - 2.0, 0.3), "M_Metal")
gt.box((0, -60.0, 7.5), (2 * HX - 0.7, 0.8, 0.7), "M_Yellow")
gt.box((0, -60.0, 7.0), (1.2, 1.0, 0.45), "M_Metal")
gt.cyl((0, -60.0, 6.78), (0, -60.0, 5.6), 0.03, "M_Metal", seg=6)
gt.build(parent=ROOT)
# gate: traffic lights and depth boards on the cheeks, sill stripe plate
gs = Part("Well_GateSignals")
for s in (-1, 1):
    c = Vector((s * (HX - 0.12), W["y0"] + 1.6, 6.8))
    gs.box(c, (0.25, 0.5, 1.2), "M_FitDark")
    for k, mt in enumerate(("M_LampRed", "M_LampGreen")):
        gs.cyl(c + Vector((-s * 0.13, 0, 0.25 - k * 0.5)), c + Vector((-s * 0.2, 0, 0.25 - k * 0.5)), 0.15, mt, seg=12)
    gs.box((s * (HX - 0.05), W["y0"] + 3.0, 2.6), (0.08, 0.45, 4.0), "M_DepthBoard")
gs.build(parent=ROOT)
st = Part("Well_Stripes")                                                # floor guide stripes (yellow), 1 cm proud
for x in (-4.5, 0.0, 4.5):
    st.box((x, (W["y0"] + W["y1"]) / 2, W["z0"] + 0.006), (0.2 if x else 0.3, W["y1"] - W["y0"] - 2.0, 0.012), "M_Yellow")
st.box((0, W["y0"] + 0.25, W["z0"] + 0.006), (2 * HX - 0.2, 0.5, 0.012), "M_Hazard")
st.build(parent=ROOT)
# vehicle ramp forward: Y 38 (Z 0.5) up to Y 50 (Z 3.3) into a dark portal (portal cut in post.py)
rp = Part("Well_Ramp")
rp.rings([[(-3.8, W["y1"] - 0.6, W["z0"] - 0.05), (3.8, W["y1"] - 0.6, W["z0"] - 0.05), (3.8, W["y1"] - 0.6, W["z0"] + 0.02), (-3.8, W["y1"] - 0.6, W["z0"] + 0.02)],
          [(-3.8, 50.0, 3.2), (3.8, 50.0, 3.2), (3.8, 50.0, 3.3), (-3.8, 50.0, 3.3)]], "M_WellFloor")
for s in (-1, 1):
    rp.box((s * 3.85, 44.0, 2.3), (0.1, 12.0, 0.08), "M_Yellow")
rp.build(parent=ROOT)

# ---- handling empties (spec 5): LCAC single file, LCM pairs, lanes from astern through the gate
for n, y in enumerate((-83.0, -48.5, -14.0, 20.5)):
    spot("WellDeck_Spot_%d" % (n + 1), 0.0, y, W["z0"])
    lane("Lane_Well_%d" % (n + 1), [(0.0, -150.0, 0.0), (0.0, -112.0, 0.0), (0.0, W["y0"], W["z0"]), (0.0, y, W["z0"])])
for n, (x, y) in enumerate(((-4.5, -85.0), (4.5, -85.0), (-4.5, -57.0), (4.5, -57.0))):
    spot("WellDeck_LCM_%d" % (n + 1), x, y, W["z0"])
    lane("Lane_LCM_%d" % (n + 1), [(x, -150.0, 0.0), (x, -112.0, 0.0), (x, W["y0"], W["z0"]), (x, y, W["z0"])])
print("well done")

# ---- sea mask: the ocean surface is not drawn inside the dock (ModelRig registers WaterMask_* with Water.Ocean).
# Box from the transom at the waterline to the dock's forward end, below the keel to the overhead; half sizes in
# Godot local axes (x = starboard, up, fwd = bow).
Y_AFT = transom_y(0.0) + 0.05
wm = empty("WaterMask_Well", (0.0, 0.5 * (Y_AFT + W["y1"]), 2.2), ROOT)
wm["half_x"] = HX - 0.05
wm["half_up"] = 6.2
wm["half_fwd"] = 0.5 * (W["y1"] - Y_AFT)
