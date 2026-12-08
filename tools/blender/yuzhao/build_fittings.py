# Type 071 fittings (spec 6-9, 11): mount sockets (weapons are modules fitted in game), working roll-up hangar doors with
# the hangar interior, masts and sensors (rotating Type 360 and navigation radars), bridge and flight-control glazing,
# windows, boats in the side recesses, deck crane, forecastle gear, anchors, rafts, rails, bulwark, whips, emitters and
# handling empties (Spot_n, Hangar_Spot_n).
# Rig conventions (ships/ModelRig.cs): X_Rot spinners; X_Slide_* slides (lift_m along local up, win0..win1).
# Sides: ref13 is a plan view with the bow to the left, so its upper edge is STARBOARD (its visible lower side wall, with
# the boat recess and stadium opening, matches the port broadside ref14). The crane and the aft helicopter spot are
# therefore on the starboard side, as in the 989 renders (ref1/5/6) too.
import math
import numpy as np
from mathutils import Vector
import bpy
from yzlib import (Part, empty, fine, plate, sq, rail, spot, under, frame_from_normal, deck_z, wall_x, hull_hb, HB_DE,
                   transom_y, HANGAR_FACE, HANGAR, HDOOR, BOAT, MAIN_DECK, TOP_DECK, LEAN, TL)
from mountlib import socket

ROOT = bpy.data.objects["Yuzhao"]
YA = HANGAR_FACE

# ================================================================== mount sockets (spec 8): seats only, modules fitted in game
# kinds = Takeru's modules (assets/mounts/<kind>): ak176 76 mm, ak630 30 mm CIWS, type726_18 Type 726-4 decoy
# launcher, mr123 CIWS fire-control radar, kolonka1 optical backup director
SOCKETS = [
    ("Gun_Fwd", (0.0, 65.0, 14.1), "ak176", 0, 2.4),
    ("CIWS_FP", (-9.3, 3.0, TOP_DECK), "ak630", 270, 1.5),
    ("CIWS_FS", (9.3, 3.0, TOP_DECK), "ak630", 90, 1.5),
    ("CIWS_AP", (-9.3, -33.4, TOP_DECK), "ak630", 270, 1.5),
    ("CIWS_AS", (9.3, -33.4, TOP_DECK), "ak630", 90, 1.5),
    ("Decoy_P1", (-10.6, 67.0, None), "type726_18", 270, 0.8),
    ("Decoy_S1", (10.6, 67.0, None), "type726_18", 90, 0.8),
    ("Decoy_P2", (-10.9, 14.5, TOP_DECK), "type726_18", 270, 0.8),
    ("Decoy_S2", (10.9, 14.5, TOP_DECK), "type726_18", 90, 0.8),
    # CIWS directors (Takeru's modules 2026-12-07): MR-123 radar + Kolonka-1 optical backup for each CIWS pair
    ("Director_Fwd", (0.0, 2.6, TOP_DECK), "mr123", 0, 1.1),
    ("Kolonka_Fwd", (2.7, 2.6, TOP_DECK), "kolonka1", 0, 0.45),
    ("Director_Aft", (0.0, -30.2, 22.2), "mr123", 180, 1.1),
    ("Kolonka_Aft", (2.9, -31.6, 20.7), "kolonka1", 180, 0.45),
]
st = Part("Mount_Seats")
for name, (x, y, z), kind, yaw, r in SOCKETS:
    z = (deck_z(y) if z is None else z) + 0.1        # seat ring stands 0.1 proud of the deck it sits on
    st.lathe([(r, z - 0.12), (r, z - 0.02), (r - 0.03, z), (0.0, z)], (x, y, 0), "M_Deck", seg=40)
    if kind in ("ak630", "type726_18"):                                  # orange safety circle painted round the seat (ref13)
        st.lathe([(r + 1.25, z - 0.088), (r + 1.05, z - 0.088)], (x, y, 0), "M_Orange", seg=48, caps=False)   # annulus only, no filled disc
    socket(name, (x, y, z), kind, yaw, ROOT)
st.build(parent=ROOT)

# ================================================================== roll-up hangar doors (spec 4): flat panels + slat normal map
NP = 11
PH = (HDOOR["z1"] - HDOOR["z0"] - 0.1) / NP              # 0.5 m panels; curtain bottom on a 0.1 sill coaming
CY = HANGAR["y0"] + 0.16                                  # curtain plane inside the hangar, behind the lintel, so it lifts clear
for s, tag in ((-1, "P"), (1, "S")):
    xa, xb = sorted((s * (HDOOR["x0"] + 0.05), s * (HDOOR["x1"] - 0.05)))
    for i in range(NP):
        ztop = HDOOR["z1"] - i * PH
        lift = (i + 1) * PH + 0.06
        e = empty(f"HangarDoor_{tag}_Slide_{i + 1:02d}", (0.5 * (xa + xb), CY, ztop), ROOT)
        e["lift_m"] = lift; e["win0"] = 0.0; e["win1"] = lift / (NP * PH + 0.06)
        p = Part(f"HangarDoor_{tag}_Panel_{i + 1:02d}")
        zb = ztop - PH + 0.002
        p.rings([[(xa, CY, ztop), (xa, CY, zb), (xa, CY + 0.04, zb), (xa, CY + 0.04, ztop)],
                 [(xb, CY, ztop), (xb, CY, zb), (xb, CY + 0.04, zb), (xb, CY + 0.04, ztop)]], "M_Slat")
        if i == NP - 1:
            p.box((0.5 * (xa + xb), CY - 0.01, zb + 0.075), (xb - xa - 0.02, 0.08, 0.13), "M_Hazard")                 # hazard-striped bottom bar
            p.box((0.5 * (xa + xb), CY - 0.01, zb + 0.005), (xb - xa - 0.04, 0.06, 0.02), "M_Rubber")
        under(p.build(), e)
    rl = Part(f"Hangar_Rails_{tag}")                        # guide channels either side of the curtain
    for xr in (xa - 0.06, xb + 0.06):
        rl.box((xr, CY + 0.02, (HDOOR["z0"] + HDOOR["z1"]) / 2 + 0.3), (0.12, 0.24, HDOOR["z1"] - HDOOR["z0"] + 0.6), "M_Metal")
    rl.build(parent=ROOT)
    dr = Part(f"Hangar_Drum_{tag}")                         # closed housing under the overhead: the curtain rolls in here
    dr.box((0.5 * (xa + xb), CY + 0.4, 16.22), (xb - xa + 0.4, 0.9, 0.74), "M_Interior")
    dr.build(parent=ROOT)
sc = Part("Hangar_Sills")
for s in (-1, 1):
    sc.box((s * 0.5 * (HDOOR["x0"] + HDOOR["x1"]), CY + 0.02, MAIN_DECK + 0.1), (HDOOR["x1"] - HDOOR["x0"], 0.5, 0.1), "M_Metal", bevel=0.02)
sc.build(parent=ROOT)

# hangar interior (spec 4): wall frames, overhead beams, strip lights, pipe runs, lockers, workshop door, guide lines
hi = Part("Hangar_Interior")
lights = Part("Hangar_Lights")
H = HANGAR
for s in (-1, 1):
    for y in np.arange(H["y0"] + 1.2, H["y1"] - 0.3, 2.4):
        hi.box((s * (H["hx"] - 0.06), y, 13.4), (0.12, 0.18, 6.4), "M_Interior")
    hi.cyl((s * (H["hx"] - 0.15), H["y0"] + 0.4, 14.6), (s * (H["hx"] - 0.15), H["y1"] - 0.3, 14.6), 0.08, "M_Red", seg=8)
    hi.cyl((s * (H["hx"] - 0.15), H["y0"] + 0.4, 15.0), (s * (H["hx"] - 0.15), H["y1"] - 0.3, 15.0), 0.06, "M_Metal", seg=8)
    for k in range(3):
        hi.box((s * (H["hx"] - 0.35), -20.0 + k * 1.1, 11.2), (0.5, 1.0, 2.0), "M_Fit", bevel=0.03)    # lockers
    hi.box((s * 3.3, (H["y0"] + H["y1"]) / 2, MAIN_DECK + 0.115), (0.18, H["y1"] - H["y0"] - 3.0, 0.01), "M_Yellow")
for y in np.arange(H["y0"] + 2.4, H["y1"] - 0.5, 2.4):
    hi.box((0, y, 16.35), (2 * H["hx"] - 0.05, 0.25, 0.5), "M_Interior")
for k in range(5):
    y = H["y0"] + 4.0 + k * 7.0
    for x in (-4.4, 0.0, 4.4):
        lights.box((x, y, H["z1"] - 0.03), (0.18, 1.4, 0.06), "M_HangarLight")      # on the overhead between beams
hi.box((0, H["y1"] - 0.05, 12.0), (2.2, 0.1, 3.4), "M_Fit")                                 # workshop door, forward bulkhead
fine(hi.build(parent=ROOT))
lights.build(parent=ROOT)
for n, (x, y) in enumerate(((-3.3, -24.0), (3.3, -24.0), (-3.3, -5.0), (3.3, -5.0))):
    spot("Hangar_Spot_%d" % (n + 1), x, y, MAIN_DECK, yaw=180)
# flight deck spots (spec 6, sides from ref13 read correctly: forward spot to port, aft spot to starboard)
spot("Spot_1", -4.0, -53.7, MAIN_DECK)                          # ref13: 4.0 m to port
spot("Spot_2", 4.0, -89.0, MAIN_DECK)
spot("Lane_Hangar_P_1", -3.3, -45.0, MAIN_DECK, yaw=0); spot("Lane_Hangar_P_2", -3.3, YA - 0.5, MAIN_DECK, yaw=0)
spot("Lane_Hangar_S_1", 3.3, -45.0, MAIN_DECK, yaw=0); spot("Lane_Hangar_S_2", 3.3, YA - 0.5, MAIN_DECK, yaw=0)


# ================================================================== masts and sensors (spec 7)
def navradar(name, base, bar=2.4, post=0.6):
    e = empty(name, base, ROOT)
    p = Part(name + "_Base")
    p.cyl(base, Vector(base) + Vector((0, 0, post)), 0.2, "M_Fit", seg=12)
    p.box(Vector(base) + Vector((0, 0, post + 0.15)), (0.55, 0.5, 0.3), "M_Fit", bevel=0.05)
    fine(p.build(parent=e, pivot=base))
    rot = empty(name + "_Rot", Vector(base) + Vector((0, 0, post + 0.3)), e)
    q = Part(name + "_Bar")
    c = Vector(base) + Vector((0, 0, post + 0.45))
    q.box(c, (bar, 0.25, 0.3), "M_Fit", bevel=0.06)
    q.box(c + Vector((0, 0.13, 0)), (bar * 0.96, 0.02, 0.22), "M_FitDark")
    fine(q.build(parent=rot, pivot=Vector(base) + Vector((0, 0, post + 0.3))))


mh = Part("Mast_Head")
oct_ = [(3.6 * math.cos(math.radians(22.5 + 45 * k)), 24.0 + 3.6 * math.sin(math.radians(22.5 + 45 * k))) for k in range(8)]   # 7.2 m top (ref14)
mh.prism(oct_, 32.4, 32.6, "M_Grating")
for s in (-1, 1):                                                   # cross-yard with signal blocks
    mh.box((s * 2.55, 23.2, 31.5), (5.1, 0.3, 0.3), "M_Super", bevel=0.05)          # yard runs through the tower
    mh.cyl((s * 1.1, 23.2, 31.5), (s * 1.1, 23.2, 32.4), 0.1, "M_Fit", seg=8)
for z in (27.5, 28.8, 31.0):                                        # horn antennas on short arms, tower front
    yf = 28.0 - 3.8 * (z - 21.3) / 11.2
    mh.box((0, yf + 0.35, z), (0.3, 0.7, 0.15), "M_Fit")
    mh.cyl((0, yf + 0.7, z), (0, yf + 1.25, z), 0.12, "M_Fit", r1=0.28, seg=10)
for z, w in ((25.6, 2.6), (29.4, 2.2)):                             # stub platforms with equipment boxes, tower front (ref14)
    yf = 28.0 - 3.8 * (z - 21.3) / 11.2
    mh.box((0, yf + 0.7, z), (w, 1.5, 0.12), "M_Grating")
    mh.box((0, yf + 0.5, z - 0.35), (0.25, 1.0, 0.6), "M_Super", pitch=-30)          # knee bracket
    for sx in (-1, 1):
        mh.box((sx * (w / 2 - 0.4), yf + 0.85, z + 0.35), (0.5, 0.45, 0.6), "M_Fit", bevel=0.04)
        mh.cyl((sx * (w / 2 - 0.4), yf + 1.1, z + 0.4), (sx * (w / 2 - 0.4), yf + 1.6, z + 0.4), 0.1, "M_Fit", r1=0.22, seg=10)
for z in np.arange(21.6, 32.4, 0.35):                                # ladder up the port face of the tower
    hw_ = 2.5 - 1.4 * (z - 21.25) / 11.25
    mh.box((-(hw_ + 0.2), 23.4, z), (0.06, 0.5, 0.04), "M_Fit")
for dy in (-0.25, 0.25):
    mh.cyl((-(2.5 + 0.2), 23.4 + dy, 21.3), (-(1.1 + 0.2), 23.4 + dy, 32.5), 0.035, "M_Fit", seg=6)
    for z in (22.0, 27.0, 32.0):                                     # stand-offs
        hw_ = 2.5 - 1.4 * (z - 21.25) / 11.25
        mh.box((-(hw_ + 0.1), 23.4 + dy, z), (0.2, 0.05, 0.05), "M_Fit")
mh.cyl((0.6, 22.1, 31.9), (0.6, 19.6, 33.2), 0.05, "M_Fit", seg=6)  # signal gaff, aft
yf29 = 28.0 - 3.8 * (29.4 - 21.3) / 11.2
mh.box((0, yf29 + 0.25, 29.4 - 0.25), (5.6, 0.25, 0.25), "M_Super", bevel=0.04)   # critic 2: 5.6 m yard under the middle platform
for sx in (-1, 1):
    mh.box((sx * 2.4, yf29 + 0.25, 29.4 - 0.1), (0.5, 0.3, 0.06), "M_Fit")
    mh.cyl((sx * 2.4, yf29 + 0.25, 29.4 - 0.4), (sx * 2.4, yf29 + 0.25, 29.4 - 0.9), 0.08, "M_Fit", seg=8)
mh.build(parent=ROOT)
mr = Part("Mast_Rails")
rail(mr, [(-1.1, yf29 + 0.0, 29.46), (-1.1, yf29 + 1.45, 29.46), (1.1, yf29 + 1.45, 29.46), (1.1, yf29 + 0.0, 29.46)], h=1.0, spacing=1.1)
rail(mr, [(x, y, 32.6) for x, y in oct_ + [oct_[0]]], h=1.0, spacing=1.3)
lt = Part("Topmast")                                                 # lattice topmast, small top, wind sensors, whip
for dx, dy in ((-0.35, -0.35), (0.35, -0.35), (0.35, 0.35), (-0.35, 0.35)):
    lt.cyl((dx, 22.4 + dy, 32.6), (dx * 0.4, 22.4 + dy * 0.4, 36.6), 0.05, "M_Fit", seg=6)
for z in np.arange(33.0, 36.6, 0.7):
    t = (z - 32.6) / 4.0; r = 0.35 * (1 - 0.6 * t)
    for (ax, ay), (bx, by) in (((-r, -r), (r, r)), ((r, -r), (-r, r))):
        lt.cyl((ax, 22.4 + ay, z), (bx, 22.4 + by, z + 0.6), 0.025, "M_Fit", seg=4)
lt.cyl((-0.5, 22.4, 36.6), (0.5, 22.4, 36.6), 0.05, "M_Fit", seg=6)
lt.cyl((0, 22.4, 36.6), (0, 22.4, 38.7), 0.05, "M_Fit", r1=0.015, seg=6)
for s in (-1, 1):
    lt.cyl((s * 0.5, 22.4, 36.6), (s * 0.5, 22.4, 37.1), 0.03, "M_Fit", seg=4)
    lt.lathe([(0.0, -0.1), (0.12, -0.05), (0.12, 0.05), (0.0, 0.1)], (s * 0.5, 22.4, 37.2), "M_White", seg=8)
fine(mr.build(parent=ROOT))
fine(lt.build(parent=ROOT))

# Type 360 (SR60) planar array with IFF bar, rotating on a pedestal on the mast platform
e360 = empty("Radar360", (0, 24.8, 32.6), ROOT)
pd = Part("Radar360_Pedestal")
pd.lathe([(0.6, 32.6), (0.6, 33.2), (0.45, 33.4), (0.45, 34.0), (0.0, 34.0)], (0, 24.8, 0), "M_Fit", seg=20)
pd.build(parent=e360, pivot=(0, 24.8, 32.6))
r360 = empty("Radar360_Rot", (0, 24.8, 34.0), e360)
ra = Part("Radar360_Array")
ra.box((0, 24.8, 34.1), (0.5, 0.5, 0.3), "M_Fit", bevel=0.05)
ra.box((0, 24.95, 35.05), (3.8, 0.32, 1.45), "M_Fit", bevel=0.05, pitch=-12)              # critic 2: array read small
ra.box((0, 25.12, 35.05), (3.65, 0.02, 1.3), "M_FitDark", pitch=-12)
ra.box((0, 24.82, 35.83), (3.6, 0.2, 0.25), "M_Fit", bevel=0.04)                              # IFF bar on top
for x in (-1.2, 1.2):
    ra.cyl((x, 24.75, 34.2), (x, 24.85, 34.4), 0.06, "M_Fit", seg=6)
ra.build(parent=r360, pivot=(0, 24.8, 34.0))
# forward navigation radar on a bracket off the tower front
yf30 = 28.0 - 3.8 * (30.0 - 21.3) / 11.2
br = Part("NavRadar_Fwd_Bracket")
br.box((0, yf30 + 0.9, 29.9), (0.6, 1.8, 0.2), "M_Fit")
br.box((0, yf30 + 0.5, 29.4), (0.15, 0.9, 0.9), "M_Fit")
fine(br.build(parent=ROOT))
navradar("NavRadar_Fwd", (0, yf30 + 1.6, 30.0), 2.4, 0.2)

# bridge roof: Type 344 gun fire-control director, optical sights, searchlights, small domes
rf = Part("Bridge_Roof_Sensors")
rf.lathe([(1.3, 21.3), (1.3, 22.6), (1.15, 22.7), (0.0, 22.7)], (-0.5, 41.2, 0), "M_Fit", seg=32)
rf.box((-0.5, 41.2, 23.0), (1.6, 1.0, 0.55), "M_Fit", bevel=0.1)
for sx in (-1, 1):
    rf.box((-0.5 + sx * 0.85, 41.2, 23.5), (0.15, 0.6, 1.0), "M_Fit")
rf.lathe([(0.0, -0.05), (0.7, 0.05), (0.72, 0.25), (0.0, 0.32)], (-0.5, 41.35, 23.7), "M_Radome", seg=28, axis='Y')
for s in (-1, 1):
    rf.cyl((s * 4.8, 44.5, 21.3), (s * 4.8, 44.5, 22.2), 0.2, "M_Fit", seg=12)              # optical sights
    rf.box((s * 4.8, 44.5, 22.5), (0.7, 0.6, 0.55), "M_Fit", bevel=0.1)
    rf.cyl((s * 4.8, 44.82, 22.55), (s * 4.8, 44.9, 22.55), 0.16, "M_Glass", seg=12)
    rf.cyl((s * 6.8, 45.6, 21.3), (s * 6.8, 45.6, 22.0), 0.12, "M_Fit", seg=10)             # searchlights
    rf.cyl((s * 6.8, 45.45, 22.25), (s * 6.8, 46.05, 22.25), 0.3, "M_Fit", seg=16)
    rf.cyl((s * 6.8, 46.05, 22.25), (s * 6.8, 46.08, 22.25), 0.26, "M_Glass", seg=16)
    rf.cyl((s * 2.8, 32.0, 23.85), (s * 2.8, 32.0, 24.5), 0.3, "M_Fit", seg=12)              # small domes on the upper house
    rf.dome((s * 2.0, 30.0, 24.0), 0.55, 0.6, "M_Radome", seg=20, skirt=0.15)
rf.dome((0, 34.0, 24.0), 0.65, 0.7, "M_Radome", seg=20, skirt=0.25)
fine(rf.build(parent=ROOT))

dm = Part("Domes")
for s in (-1, 1):                                                   # satcom domes on waisted pedestals at the top deck edge
    x, y = s * 11.1, 21.5
    dm.lathe([(0.7, TOP_DECK), (0.7, 17.9), (0.4, 18.2), (0.4, 18.5), (0.6, 18.6), (0.0, 18.62)], (x, y, 0), "M_Fit", seg=20)
    dm.lathe([(0.0, -1.15)] + [(1.15 * math.sin(math.radians(a)), -1.15 * math.cos(math.radians(a))) for a in range(15, 180, 15)] + [(0.0, 1.15)],
             (x, y, 19.7), "M_Radome", seg=32)
    for x2, y2 in ((s * 2.2, 10.6), (s * 2.2, 12.7)):               # ESM domes on the mid house roof corners
        dm.lathe([(0.5, 20.68), (0.5, 20.78), (0.28, 20.86), (0.24, 21.15), (0.72, 21.2), (0.72, 21.3), (0.0, 21.3)],
                 (x2, y2, 0), "M_Fit", seg=20)                               # critic 2: domes sat bare on the roof
        dm.dome((x2, y2, 21.3), 0.62, 0.66, "M_Radome", seg=24, skirt=0.12)
    dm.lathe([(0.0, -0.65)] + [(0.65 * math.sin(math.radians(a)), -0.65 * math.cos(math.radians(a))) for a in range(20, 180, 20)] + [(0.0, 0.65)],
             (s * 6.05, 34.0, 19.0), "M_Radome", seg=20)            # half-recessed ESM domes on the bridge house walls
# bullet radome on the centreline ahead of the mid house
dm.lathe([(1.1, TOP_DECK - 0.02), (1.1, TOP_DECK + 0.12), (0.78, TOP_DECK + 0.2), (0.72, 18.75), (1.0, 18.8), (1.0, 18.95), (0.0, 18.95)],
         (0, 6.6, 0), "M_Fit", seg=32)                                      # critic 2: one-piece white capsule read as a primitive
dm.lathe([(0.9, 18.95), (0.9, 19.75), (0.82, 20.25), (0.62, 20.65), (0.32, 20.88), (0.0, 20.95)], (0, 6.6, 0), "M_Radome", seg=32)
dm.lathe([(0.915, 19.3), (0.915, 19.36)], (0, 6.6, 0), "M_Fit", seg=32, caps=False)          # seam band
dm.box((0, 7.33, 18.1), (0.6, 0.06, 0.9), "M_Fit")                                         # access door on the pedestal
# Type 364 (SR64) dome on the aft house: drum pedestal, railed ring platform, white sphere
dm.lathe([(1.2, 23.2), (1.2, 24.6), (2.0, 24.6), (2.0, 24.72), (0.0, 24.72)], (0, -23.3, 0), "M_Fit", seg=32)
dm.lathe([(0.0, -1.6)] + [(1.6 * math.sin(math.radians(a)), -1.6 * math.cos(math.radians(a))) for a in range(12, 180, 12)] + [(0.0, 1.6)],
         (0, -23.3, 26.25), "M_Radome", seg=40)
# aft CIWS director plinth on the flight control roof (MR-123 module fitted in game)
dm.box((0, -30.2, 21.45), (1.7, 1.7, 1.5), "M_Super", bevel=0.1)                 # plinth for the MR-123 socket (top Z 22.2)
dm.build(parent=ROOT)
tg = Part("TopDeck_Gear")                                            # critic 2: 01 deck amidships read empty
for sx in (-1, 1):
    for y in (-9.6, -8.6, -7.6):                                    # stores lockers
        tg.box((sx * 4.6, y, TOP_DECK + 0.55), (0.75, 0.9, 1.1), "M_Fit", bevel=0.04)
    for y in (16.0, 17.0):
        tg.box((sx * 4.4, y, TOP_DECK + 0.55), (0.75, 0.9, 1.1), "M_Fit", bevel=0.04)
    tg.box((sx * 1.9, -6.0, TOP_DECK + 0.6), (1.4, 1.8, 1.2), "M_Super", bevel=0.06)          # vent trunks
    tg.box((sx * 1.9, -5.075, TOP_DECK + 0.65), (1.1, 0.04, 0.8), "M_Louvre")
    for x, y in ((sx * 5.4, -2.5), (sx * 3.6, 18.6), (sx * 1.6, -1.0)):                  # mushroom vents
        tg.lathe([(0.22, TOP_DECK - 0.02), (0.22, TOP_DECK + 0.7), (0.45, TOP_DECK + 0.75), (0.42, TOP_DECK + 0.95), (0.0, TOP_DECK + 1.0)],
                 (x, y, 0), "M_Fit", seg=16)
    for y in np.arange(-9.0, 9.0, 1.8):                              # cable tray on short stand-offs, inboard of the CIWS
        tg.box((sx * 6.0, y, TOP_DECK + 0.12), (0.08, 0.08, 0.24), "M_Fit")
    tg.box((sx * 6.0, -0.2, TOP_DECK + 0.29), (0.45, 18.4, 0.1), "M_Fit")
    tg.box((sx * 3.0, 11.65, 19.1), (0.04, 0.9, 1.9) , "M_Fit")                              # doors on the mid house sides
    tg.box((sx * 1.2, 9.98, 18.6), (0.9, 0.04, 1.9), "M_Fit")
tg.build(parent=ROOT)
dr2 = Part("Dome_Rails")
rail(dr2, [(2.0 * math.cos(math.radians(a)), -23.3 + 2.0 * math.sin(math.radians(a)), 24.72) for a in range(0, 361, 30)], h=0.9, spacing=1.1)
fine(dr2.build(parent=ROOT))

# aft mast: slim tapered pole on the aft house, small railed platform, aft navigation radar
am = Part("Aft_Mast")
am.prism([(-2.45, -13.4), (-1.55, -13.4), (-1.55, -12.6), (-2.45, -12.6)], 23.15, 23.3, "M_Super")
am.rings([[(-2.35, -13.35, 23.2), (-1.65, -13.35, 23.2), (-1.65, -12.65, 23.2), (-2.35, -12.65, 23.2)],
          [(-2.15, -13.15, 29.9), (-1.85, -13.15, 29.9), (-1.85, -12.85, 29.9), (-2.15, -12.85, 29.9)]], "M_Super")
am.prism([(-2.9, -13.9), (-1.1, -13.9), (-1.1, -12.1), (-2.9, -12.1)], 29.8, 29.95, "M_Grating")
am.cyl((-2.0, -13.0, 29.9), (-2.0, -13.0, 34.5), 0.05, "M_Fit", r1=0.015, seg=6)
am.build(parent=ROOT)
navradar("NavRadar_Aft", (-2.0, -12.2, 29.95), 2.0, 0.25)

# ================================================================== bridge and flight control glazing, windows (spec 3)
gl = Part("Glass")
ZG = 19.8
for k in range(11):                                                # front panes in the window band recess
    x = -6.0 + (k + 0.5) * 12.0 / 11
    plate(gl, Vector((x, 47.25 + 0.004, ZG)), Vector((0, 1, 0.18)), sq(12.0 / 11 - 0.12, 0.95), 0.02, "M_Glass")
for s in (-1, 1):
    a = Vector((s * 7.35, 46.05, ZG)); b = Vector((s * 6.15, 47.25, ZG))
    n = Vector((s * 1.0, 1.0, 0.25)).normalized()
    plate(gl, a.lerp(b, 0.5) + n * 0.004, n, sq(1.5, 0.95), 0.02, "M_Glass")
    for y in (43.9, 45.2):
        plate(gl, Vector((s * (7.35 + 0.004), y, ZG)), Vector((s, 0, 0.18)), sq(1.1, 0.95), 0.02, "M_Glass")
    a = Vector((s * 5.65, 41.6, ZG)); b = Vector((s * 7.35, 43.3, ZG))
    n = Vector((s * 1.0, -1.0, 0.25)).normalized()
    plate(gl, a.lerp(b, 0.5) + n * 0.004, n, sq(1.9, 0.95), 0.02, "M_Glass")
# flight control bay: slanted panes facing aft and to the quarters (spec 3)
FCP = [(-1.25, YA - 0.65), (1.25, YA - 0.65), (3.5, YA - 0.4), (4.5, YA + 0.1)]
for (x0, y0), (x1, y1) in ((FCP[0], FCP[1]), (FCP[1], FCP[2]), (FCP[2], FCP[3])):
    for s in ((1,) if x0 < 0 else (-1, 1)):
        a = Vector((s * x0, y0, 19.6)); b = Vector((s * x1, y1, 19.6))
        d = b - a; n = Vector((d.y, -d.x, 0)).normalized()
        if n.y > 0:
            n = -n
        n.z = 0.35; n.normalize()
        L = d.length
        for k in range(max(1, int(L / 1.2))):
            m = int(L / 1.2) or 1
            plate(gl, a.lerp(b, (k + 0.5) / m) + n * 0.03, n, sq(L / m - 0.12, 1.1), 0.02, "M_Glass")
# side windows on the flush slab (ref14 pattern: pairs at Z 11.6 and 13.8), aft house windows
for s in (-1, 1):
    for y, z, n in ((-30.0, 13.8, 2), (-22.0, 11.6, 2), (-14.0, 13.8, 2), (-6.5, 11.6, 1), (2.0, 13.8, 2), (8.0, 11.6, 2), (14.5, 13.8, 3),
                    (36.0, 13.8, 2), (40.5, 11.6, 2), (45.0, 13.8, 2)):
        for k in range(n):
            yy = y + (k - (n - 1) / 2) * 1.3
            xw = wall_x(yy, z)
            nn = Vector((s * math.cos(math.radians(LEAN)), 0, math.sin(math.radians(LEAN))))
            plate(gl, Vector((s * (xw + 0.003), yy, z)), nn, sq(0.9, 0.66), 0.02, "M_Fit")          # light frame (critic 1)
            plate(gl, Vector((s * (xw + 0.018), yy, z)), nn, sq(0.7, 0.5), 0.02, "M_Glass")
    for k in range(5):
        y = -24.5 + k * 2.2
        plate(gl, Vector((s * (3.1 + 0.004), y, 22.65)), Vector((s, 0, 0.02)), sq(1.2, 0.6), 0.02, "M_Glass")
gl.build(parent=ROOT)
# hull windows: rows at Z 7.3 and stern gallery openings (spec 3)
hw = Part("Hull_Windows")
for s in (-1, 1):
    for y, n in ((-12.0, 2), (12.0, 2), (30.0, 1), (52.0, 2), (66.0, 2), (-68.0, 2)):
        for k in range(n):
            yy = y + (k - (n - 1) / 2) * 1.3
            xw = hull_hb(yy, 7.3)
            nn = Vector((s * math.cos(math.radians(LEAN)), 0, math.sin(math.radians(LEAN))))
            plate(hw, Vector((s * (xw + 0.003), yy, 7.3)), nn, sq(0.9, 0.66), 0.02, "M_Fit")
            plate(hw, Vector((s * (xw + 0.018), yy, 7.3)), nn, sq(0.7, 0.5), 0.02, "M_Glass")
    for k in range(6):                                              # stern gallery: six square dark openings
        yy = -103.0 + k * 1.95
        xw = hull_hb(yy, 7.8)
        plate(hw, Vector((s * (xw + 0.003), yy, 7.8)), Vector((s * math.cos(math.radians(LEAN)), 0, math.sin(math.radians(LEAN)))), sq(1.4, 1.4), 0.02, "M_Portal")
    # shell door outline (closed side ramp) Y 40 .. 46, Z 0.3 .. 5.0
    xw = hull_hb(43.0, 2.6)
    plate(hw, Vector((s * (xw + 0.002), 43.0, 2.65)), Vector((s, 0, 0.0)), sq(6.0, 4.7), 0.015, "M_Super")
hw.build(parent=ROOT)

# ================================================================== boats in the side recesses, davit beams (spec 3)
bt = Part("Boats")
for s in (-1, 1):
    xin = wall_x(26.5, 12.0) - BOAT["depth"]
    cx = s * (xin + 1.9); cy = 26.5; cz = MAIN_DECK + 0.9
    rings = []
    for k in range(15):                                             # 9.5 m launch: hull, cabin
        t = k / 14
        y = cy - 4.75 + 9.5 * t
        hw_ = 1.4 * (1.0 if t < 0.6 else math.cos((t - 0.6) / 0.4 * math.pi / 2) ** 0.6 + 0.02)
        zk = cz - 0.7 + 0.5 * max(0, t - 0.55) ** 2 * 3
        rings.append([(cx, y, zk), (cx + hw_ * 0.75, y, cz - 0.35), (cx + hw_, y, cz + 0.45), (cx - hw_, y, cz + 0.45), (cx - hw_ * 0.75, y, cz - 0.35)])
    bt.rings(rings, "M_BoatHull", smooth=True)
    bt.box((cx, cy + 0.5, cz + 1.05), (2.1, 3.6, 1.2), "M_BoatHull", bevel=0.15)
    for k in range(3):
        bt.box((cx + s * 1.06, cy + 1.6 - k * 1.1, cz + 1.25), (0.02, 0.8, 0.45), "M_Glass")
    for yy in (cy - 2.5, cy + 2.5):
        bt.box((cx, yy, MAIN_DECK + 0.3), (2.0, 0.35, 0.45), "M_FitDark")
    bt.box((cx, cy, BOAT["z1"] - 0.25), (0.35, BOAT["y1"] - BOAT["y0"] - 2.6, 0.4), "M_Metal")
    bt.box((cx, cy, BOAT["z1"] - 0.7), (0.6, 0.8, 0.5), "M_Yellow")
    rail(bt, [(s * (wall_x(y, 10.3) - 0.2), y, MAIN_DECK + 0.1) for y in (BOAT["y0"] + 1.4, BOAT["y1"] - 1.4)], h=1.0, spacing=1.6)
fine(bt.build(parent=ROOT))

# ================================================================== flight deck crane (starboard, static), flagstaff, deck gear
cr = Part("Deck_Crane")
# ref13: slim pedestal at the starboard forward corner of the flight deck, slewing housing with a cab, box-section jib
# (~16.5 m) stowed diagonally toward port and slightly forward, above the door openings, resting on a cradle on the
# hangar face at the port end
cx, cy = 10.3, -39.8
cr.lathe([(1.1, MAIN_DECK), (1.1, MAIN_DECK + 0.25), (0.75, MAIN_DECK + 0.45), (0.7, 14.9), (0.95, 15.1), (0.95, 15.35), (0.0, 15.35)], (cx, cy, 0), "M_Super", seg=32)
cr.box((cx + 0.3, cy - 0.2, 16.0), (2.4, 3.0, 1.3), "M_Super", bevel=0.12, yaw=-11)        # slewing housing
cr.box((cx + 1.0, cy - 1.4, 16.05), (1.1, 1.0, 1.3), "M_Super", bevel=0.1, yaw=-11)        # cab
cr.box((cx + 1.0, cy - 1.92, 16.25), (0.9, 0.02, 0.55), "M_Glass", yaw=-11)
JE = Vector((-6.1, -37.05, 16.95))                                                       # jib tip on the cradle
JB = Vector((cx - 0.6, cy + 0.1, 16.55))                                                 # foot pin in the housing
d = JE - JB; L = d.length
mid = (JE + JB) / 2
yaw = -math.degrees(math.atan2(d.y, d.x))                 # rotm yaw is clockwise; box length runs along X
pitch = math.degrees(math.asin(d.z / L))
# Takeru 2026-12-07: the solid box jib read as a ledge across the hangar face -> tapered lattice jib (4 chords + bracing)
u0 = d / L; s0 = Vector((-u0.y, u0.x, 0)).normalized(); n0 = s0.cross(u0).normalized()
def jc(t, i, j):                                           # chord point at fraction t, corner (i, j) in {-1, 1}
    hw = 0.45 - 0.2 * t
    return JB + d * t + s0 * (i * hw) + n0 * (j * hw)
NB = 9
for i, j in ((-1, -1), (-1, 1), (1, -1), (1, 1)):
    cr.cyl(tuple(jc(0.0, i, j)), tuple(jc(0.97, i, j)), 0.075, "M_Super", seg=8)
for k in range(NB):
    t0, t1 = 0.03 + 0.92 * k / NB, 0.03 + 0.92 * (k + 1) / NB
    for i in (-1, 1):                                       # side diagonals (N pattern), top and bottom diagonals
        cr.cyl(tuple(jc(t0, i, -1)), tuple(jc(t1, i, 1)), 0.04, "M_Super", seg=6)
    for j in (-1, 1):
        cr.cyl(tuple(jc(t0, -1, j)), tuple(jc(t1, 1, j)), 0.04, "M_Super", seg=6)
cr.box(tuple(JB + d * 0.02), (0.6, 0.95, 0.95), "M_Super", yaw=yaw, roll=-pitch, bevel=0.06)     # foot casting
cr.cyl((cx - 0.2, cy + 0.1, 15.6), tuple(JB.lerp(JE, 0.22) + Vector((0, 0, -0.4))), 0.17, "M_Metal", seg=12)   # luffing ram
cr.box(tuple(JE + Vector((-0.2, 0, -0.75))), (0.55, 0.5, 0.6), "M_Yellow", bevel=0.05)  # hook block, stowed
cr.box((-6.1, -36.75, 16.3), (0.7, 0.5, 0.25), "M_Super", bevel=0.03)                    # cradle bracket on the face
cr.box((-6.1, -36.6, 15.95), (0.35, 0.2, 0.6), "M_Super")
u = d / L; side = Vector((-u.y, u.x, 0)).normalized()
for k in (-1, 1):                                                                        # critic 2: sheave head at the tip
    c0 = JE - u * 0.25 + side * k * 0.37
    cr.cyl(tuple(c0), tuple(c0 + side * k * 0.08), 0.42, "M_Super", seg=24)
cr.cyl(tuple(JE - u * 0.25 - side * 0.36), tuple(JE - u * 0.25 + side * 0.36), 0.33, "M_Metal", seg=20)
cr.cyl(tuple(JE - u * 0.25 + Vector((0, 0, -0.33))), tuple(JE + Vector((-0.2, 0, -0.45))), 0.025, "M_Metal", seg=6)   # hoist wire
hz = JE - u * 0.9                                                                        # hazard band near the tip
cr.box(tuple(hz), (1.6, 0.62, 0.62), "M_Hazard", yaw=yaw, roll=-pitch, bevel=0.05)     # boxed tip section, hazard paint
for z in np.arange(MAIN_DECK + 0.6, 14.8, 0.35):                                        # ladder up the pedestal, outboard
    cr.box((cx + 0.86, cy, z), (0.05, 0.5, 0.04), "M_Fit")
for dy in (-0.25, 0.25):
    cr.cyl((cx + 0.88, cy + dy, MAIN_DECK + 0.4), (cx + 0.88, cy + dy, 15.0), 0.03, "M_Fit", seg=6)
cr.build(parent=ROOT)
# deck tractor parked at the port forward corner of the flight deck (ref13), replaces the cable reel
tr = Part("Deck_Tractor")
tx, ty = -11.2, -40.6
tr.box((tx, ty, MAIN_DECK + 0.65), (1.7, 2.9, 0.7), "M_Yellow", bevel=0.1)
tr.box((tx, ty + 0.6, MAIN_DECK + 1.25), (1.4, 0.9, 0.55), "M_Yellow", bevel=0.08)
tr.box((tx, ty + 1.07, MAIN_DECK + 1.3), (1.2, 0.02, 0.4), "M_Glass")
for wx in (-0.8, 0.8):
    for wy in (-0.95, 0.95):
        tr.cyl((tx + wx - 0.16, ty + wy, MAIN_DECK + 0.38), (tx + wx + 0.16, ty + wy, MAIN_DECK + 0.38), 0.38, "M_Rubber", seg=16)
tr.box((tx, ty - 1.6, MAIN_DECK + 0.5), (0.3, 0.5, 0.15), "M_Metal")                    # tow bar lug
fine(tr.build(parent=ROOT))
dg = Part("Deck_Gear")
dg.cyl((0, -104.6, MAIN_DECK), (0, -104.6, MAIN_DECK + 5.0), 0.06, "M_Fit", r1=0.03, seg=6)        # ensign staff
dg.cyl((-11.5, -38.6, MAIN_DECK), (-11.5, -38.6, MAIN_DECK + 3.0), 0.08, "M_Fit", seg=8)         # light stand
dg.box((-11.5, -38.6, MAIN_DECK + 3.1), (0.9, 0.3, 0.3), "M_Fit")
for y in np.arange(-100.0, YA - 2.0, 6.0):                                                  # deck-edge lights
    for s in (-1, 1):
        dg.box((s * (float(HB_DE(y)) - 0.35), y, MAIN_DECK + 0.03), (0.25, 0.4, 0.08), "M_HangarLight")
for x in np.linspace(-5.5, 5.5, 6):                                                         # drop-light bar on the lintel
    dg.box((x, YA - 0.08, 16.9), (0.5, 0.12, 0.12), "M_HangarLight")
fine(dg.build(parent=ROOT))

# ================================================================== forecastle: bulwark, windlasses, chain, bollards, drums
bw = Part("Bulwark")
for s in (-1, 1):
    pts = []
    for y in np.arange(74.0, 104.4, 1.0):
        pts.append(y)
    rings = []
    for y in pts + [104.45]:
        z0 = deck_z(y) - 0.05
        zt = 11.6 + 0.3 * max(0.0, (y - 77.0) / 27.4)
        zt = z0 + (zt - z0) * min(1.0, max(0.08, (y - 74.0) / 3.5))   # sweeps down into the deck aft (no step)
        xo = float(HB_DE(y)) - 0.004
        xo = max(xo, 0.3)
        rings.append([(s * xo, y, z0), (s * (xo - 0.0), y, zt), (s * max(0.05, xo - 0.2), y, zt), (s * max(0.05, xo - 0.2), y, z0)])
    if s < 0:
        rings = [list(reversed(r)) for r in rings]
    bw.rings(rings, "M_Super")
bw.build(parent=ROOT)
fg = Part("Forecastle_Gear")
fg.prism([(-4.5, 79.7), (4.5, 79.7), (4.5, 90.3), (-4.5, 90.3)], deck_z(85) + 0.05, deck_z(85) + 0.3, "M_DeckLight")
for s in (-1, 1):
    x = s * 1.9
    fg.cyl((x - 0.8, 85.0, 11.4), (x + 0.8, 85.0, 11.4), 0.65, "M_Fit", seg=20)            # windlass gypsy drums
    fg.box((x, 85.0, 10.85), (1.9, 1.6, 0.6), "M_Fit", bevel=0.08)
    fg.box((x + s * 1.3, 85.0, 11.1), (0.8, 1.2, 1.0), "M_FitDark", bevel=0.08)            # motor
    for k in range(14):                                                                    # chain to the deck pipe
        y = 85.8 + k * 0.42
        xx = x + (s * 3.2 - x) * k / 13
        fg.box((xx, y, deck_z(y) + 0.42), (0.12 if k % 2 else 0.32, 0.42, 0.32 if k % 2 else 0.12), "M_Black")
    fg.lathe([(0.55, -0.05), (0.55, 0.12), (0.35, 0.16), (0.0, 0.16)], (s * 3.2, 91.8, deck_z(91.8) + 0.3), "M_Fit", seg=16)
    for k in range(2):                                                                     # canvas-covered line reels
        fg.cyl((s * (2.2 + k * 2.0) - 0.6, 78.4, deck_z(78.4) + 0.52), (s * (2.2 + k * 2.0) + 0.6, 78.4, deck_z(78.4) + 0.52), 0.55, "M_Canvas", seg=16)
    fg.lathe([(0.75, 0.0), (0.75, 0.1), (0.55, 0.15), (0.5, 1.4), (0.7, 1.5), (0.7, 1.6), (0.0, 1.62)], (s * 8.6, 78.0, deck_z(78)), "M_Fit", seg=20)
    for y in (64.0, 74.0, 92.0, 98.0, -60.0, -80.0, -98.0):                               # twin bollards at the deck edge
        z = deck_z(y)
        x2 = s * (float(HB_DE(y)) - (1.0 if y > 0 else 1.3))
        if y < 0:
            continue   # flight deck stays clear (bollards there are flush, in the texture)
        for dy in (-0.4, 0.4):
            fg.lathe([(0.22, -0.05), (0.22, 0.5), (0.28, 0.55), (0.28, 0.62), (0.0, 0.62)], (x2, y + dy, z + 0.05), "M_Fit", seg=12)
fg.cyl((0, 104.0, deck_z(104.0)), (0, 104.0, deck_z(104.0) + 5.0), 0.06, "M_Fit", r1=0.03, seg=6)      # jackstaff
for s in (-1, 1):
    for y in (70.0, 81.0, 95.5):                                                        # closed fairleads at the edge
        xe = s * (float(HB_DE(y)) - 0.55)
        fg.box((xe, y, deck_z(y) + 0.3), (0.5, 1.1, 0.5), "M_Fit", bevel=0.06)
        fg.box((xe, y, deck_z(y) + 0.3), (0.54, 0.6, 0.22), "M_Black")
    for y in (72.0, 88.0, 100.0):                                                       # cleats
        xe = s * (float(HB_DE(y)) - 1.6)
        fg.box((xe, y, deck_z(y) + 0.12), (0.25, 0.9, 0.12), "M_Fit")
        for dy in (-0.3, 0.3):
            fg.cyl((xe, y + dy, deck_z(y)), (xe, y + dy, deck_z(y) + 0.3), 0.09, "M_Fit", seg=8)
    fg.lathe([(0.6, 0.0), (0.6, 0.15), (0.45, 0.2), (0.42, 0.95), (0.55, 1.0), (0.0, 1.02)], (s * 5.2, 73.5, deck_z(73.5)), "M_Fit", seg=20)  # capstans
    for k in range(2):                                                                  # white raft drums on cradles
        y = 75.0 + k * 1.4
        xr = s * 6.9
        fg.box((xr, y, deck_z(y) + 0.1), (0.8, 1.2, 0.2), "M_Fit")
        fg.cyl((xr, y - 0.6, deck_z(y) + 0.55), (xr, y + 0.6, deck_z(y) + 0.55), 0.34, "M_White", seg=14)
    for y in (82.5, 89.5):                                                              # vent heads
        fg.lathe([(0.2, 0.0), (0.2, 0.6), (0.38, 0.65), (0.38, 0.8), (0.0, 0.85)], (s * 6.2, y, deck_z(y)), "M_Fit", seg=14)
fine(fg.build(parent=ROOT))

# anchors stowed in the pockets (spec 9): stockless, crown down, shank along the flare
an = Part("Anchors")


def anchor(part, c, out, lean):
    up = Vector((0, 0, 1)); ax = (math.cos(math.radians(lean)) * up + math.sin(math.radians(lean)) * out).normalized()
    side = up.cross(out).normalized()
    top = c + ax * 1.6
    part.cyl(c, top, 0.15, "M_Black", r1=0.12, seg=10)
    part.lathe([(0.0, -0.06), (0.24, -0.06), (0.26, 0.06), (0.0, 0.08)], top + ax * 0.04, "M_Black", seg=12)
    part.cyl(c - side * 0.7, c + side * 0.7, 0.2, "M_Black", seg=12)
    for sg in (-1, 1):
        a = c + side * sg * 0.4
        b = c + side * sg * 0.9 + ax * 0.85
        part.cyl(a, b, 0.2, "M_Black", r1=0.06, seg=8)


for s in (-1, 1):
    hb = hull_hb(94.5, 4.4)
    anchor(an, Vector((s * (hb - 0.05), 94.5, 4.35)), Vector((s, 0, 0)), 30)
an.build(parent=ROOT)

# ================================================================== liferafts, rails, whips (spec 9)
lr = Part("Liferafts")
for s in (-1, 1):
    for y0, n in ((32.0, 3), (-10.6, 2)):
        for k in range(n):
            y = y0 + k * 1.3
            x = s * (wall_x(y, TOP_DECK) - 0.9)
            lr.box((x, y, TOP_DECK + 0.08), (0.8, 1.2, 0.16), "M_Fit")
            for zz in (0.45, 1.1):                                       # stacked canisters touch
                lr.cyl((x, y - 0.6, TOP_DECK + zz), (x, y + 0.6, TOP_DECK + zz), 0.33, "M_White", seg=14)
fine(lr.build(parent=ROOT))

rl = Part("Rails")
for s in (-1, 1):
    # top deck edge from the hangar face to the front bulwark
    rail(rl, [(s * (wall_x(y, TOP_DECK) - 0.12), y, TOP_DECK) for y in np.linspace(YA + 0.2, 43.4, 14)])
    # forecastle deck edge Y 60 .. 77 (bulwark beyond)
    rail(rl, [(s * (float(HB_DE(y)) - 0.12), y, deck_z(y) + 0.02) for y in np.arange(60.2, 77.1, 2.0)])
    # flight deck edges (folding rails)
    rail(rl, [(s * (float(HB_DE(y)) - 0.1), y, MAIN_DECK + 0.08) for y in np.arange(YA - 7.2, -104.5, -3.0)], h=1.0)
    # gun house roof sides, terrace front
    rail(rl, [(s * 6.05, 54.3, 14.1), (s * 6.05, 58.4, 14.1), (s * 2.95, 71.2, 14.1)], h=1.0)
rail(rl, [(x, -104.75, MAIN_DECK + 0.08) for x in np.linspace(-12.3, 12.3, 9)], h=1.0)
rail(rl, [(-2.95, 71.2, 14.1), (2.95, 71.2, 14.1)], h=1.0)
rail(rl, [(-6.0, 54.3, 15.2), (6.0, 54.3, 15.2)], h=1.0)
rail(rl, [(x, YA + 0.15, TOP_DECK) for x in (-12.3, -4.7)] , h=1.0)
rail(rl, [(x, YA + 0.15, TOP_DECK) for x in (4.7, 12.3)], h=1.0)
fine(rl.build(parent=ROOT))
fb = Part("Top_Bulwark")                                            # solid 1.1 m bulwark round the front of the top deck
for s in (-1, 1):
    ring_pts = [(s * (wall_x(y, TOP_DECK) - 0.02), y) for y in (43.5, 46.0, 48.45)] + [(s * 0.0, 48.45)]
    rings = []
    for z in (TOP_DECK - 0.02, TOP_DECK + 1.1):
        out = [(x, y, z) for x, y in ring_pts]
        rings.append(out)
    inner = [(x - s * 0.15 if abs(x) > 0.1 else x, y - (0.15 if y > 48 else 0), z) for x, y, z in rings[1]]
    fb.rings(rings, "M_Super", cap0=False, cap1=False)
    fb.rings([rings[1], inner, [(x, y, TOP_DECK) for x, y, z in inner]], "M_Super", cap0=False, cap1=False)
fb.build(parent=ROOT)

wp = Part("Whips")
for x, y, z, L in ((7.4, 22.0, 21.3, 7), (5.6, 46.8, 22.3, 6), (3.0, -26.0, 23.2, 8), (12.0, -5.0, TOP_DECK, 9), (12.0, 38.0, TOP_DECK, 7),
                    (11.6, 7.5, TOP_DECK, 10), (11.6, -18.0, TOP_DECK, 9), (11.6, 30.0, TOP_DECK, 8)):
    for s in (-1, 1):
        wp.cyl((s * x, y, z), (s * x, y, z + 0.4), 0.12, "M_Fit", seg=8)
        wp.cyl((s * x, y, z + 0.4), (s * x, y, z + L), 0.05, "M_Fit", r1=0.02, seg=6)
fine(wp.build(parent=ROOT))

# exhaust emitters (funnel tops) and the mount for an ensign at the topmast yard
for s, tag in ((-1, "P"), (1, "S")):
    for k, y in enumerate((-21.0, -14.5)):
        empty(f"Exhaust_{tag}_{k + 1}", (s * 9.8, y, 22.7), ROOT)
print("fittings done")

# gun house detail (critic 1: plain box): side doors, louvre panels on the raked sides
gd = Part("GunHouse_Detail")
for s in (-1, 1):
    zd = deck_z(56.2)
    plate(gd, Vector((s * 6.2, 56.2, zd + 1.05)), Vector((s, 0, 0)), sq(0.9, 1.9), 0.04, "M_Fit")
    gd.box((s * 6.26, 55.85, zd + 1.0), (0.06, 0.08, 0.25), "M_Metal")
    nrm = Vector((s * 13.0, 3.2, 0)).normalized()
    for t in (0.35, 0.65):
        c = Vector((s * 6.2, 58.5, 0)).lerp(Vector((s * 3.0, 71.5, 0)), t)
        c.z = 12.4
        plate(gd, c + nrm * 0.005, nrm, sq(1.6, 0.9), 0.03, "M_Louvre")
fine(gd.build(parent=ROOT))
