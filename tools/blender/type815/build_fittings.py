# Type 815G deck fittings (spec 4, 6): guard rails on every open deck edge and inside the slots, anchors in hawse
# pockets, capstans, bollards, RHIBs under gooseneck davits, life-raft canisters, lifebuoys, inclined ladders, whips,
# jackstaff, gun plinth, weapon sockets (modules made elsewhere), effect anchors and the helipad spot.
import math
import numpy as np
from mathutils import Vector
from shipkit.geo import Part, fine, root, socket, empty, spot
from shipkit import fittings as F
from type815lib import deck_z, hb_de, Z_01, Z_HELO, Z_GALL, Y_MID0, Y_MID1, Y_STERN

ROOT = root()
rails = Part("Deck_Rails")


def edge(s, y0, y1, z, inset=0.15, n=None):
    ys = np.linspace(y0, y1, n or max(2, int(abs(y1 - y0) / 1.8) + 1))
    return [(s * (hb_de(y) - inset), y, z(y) if callable(z) else z) for y in ys]


for s in (-1, 1):
    F.lifeline(rails, edge(s, Y_MID0 + 0.3, 19.6, Z_01, inset=0.3), spacing=1.8)          # 01 deck edge over the slots
    F.lifeline(rails, edge(s, -64.6, Y_MID0 - 0.1, Z_HELO, inset=0.3), spacing=1.8)       # helideck + hangar walkways
    F.lifeline(rails, edge(s, 22.5, 57.2, lambda y: deck_z(y), inset=0.25), spacing=1.8)   # foredeck to the bulwark
    for y0, y1 in ((-37.0, -23.8), (-22.6, -9.4), (-8.2, 5.0), (6.2, 19.4)):            # inside each slot, at the shell line
        F.lifeline(rails, edge(s, y0 + 0.9, y1 - 0.9, Z_GALL, inset=0.32), h=1.0, spacing=1.6)
    F.lifeline(rails, edge(s, -61.0, -48.5, 2.4, inset=0.32), h=1.0, spacing=1.6)          # stern slot
    # roof rails: aft house + hangar, forward house (02 deck), lower forward house front
    F.lifeline(rails, [(s * 5.4, -46.8, 11.8), (s * 5.4, -37.1, 11.8), (s * 4.85, -37.1, 11.8), (s * 4.85, -29.0, 11.8)], spacing=1.6)
    F.lifeline(rails, [(s * 5.85, 6.2, 13.0), (s * 5.85, 23.8, 13.0)], spacing=1.6)
    F.lifeline(rails, [(s * 7.75, 29.0, Z_01), (s * 6.25, 35.0, Z_01), (s * 3.6, 37.25, Z_01)], spacing=1.6)
F.lifeline(rails, [(-3.6, 37.25, Z_01), (3.6, 37.25, Z_01)], spacing=1.6)
F.lifeline(rails, [(-5.4, -46.8, 11.8), (5.4, -46.8, 11.8)], spacing=1.6)
F.lifeline(rails, [(-5.85, 6.2, 13.0), (5.85, 6.2, 13.0)], spacing=1.6)
hx = hb_de(Y_STERN + 0.6) - 0.9
F.lifeline(rails, [(-hx, Y_STERN + 0.3, Z_HELO), (hx, Y_STERN + 0.3, Z_HELO)], spacing=1.8)   # helideck aft edge
for x0, x1 in ((5.6, 6.9), (2.0, 5.0), (-5.0, -2.0), (-6.9, -5.6)):                           # inside transom openings
    F.lifeline(rails, [(x0 + 0.2, Y_STERN + 0.4, 2.4), (x1 - 0.2, Y_STERN + 0.4, 2.4)], h=1.0, spacing=1.2)
fine(rails.build(parent=ROOT, recalc=False))

gear = Part("Deck_Gear")
for s in (-1, 1):
    ya = 55.0                                               # anchors in hawse pockets (spec 1.3)
    F.anchor(gear, (s * (hb_de(ya) - 0.25), ya, 4.3), Vector((s, 0.25, 0)).normalized(), 22)
    gear.cyl((s * 1.6, 50.0, deck_z(50.0) - 0.02), (s * 1.6, 50.0, deck_z(50.0) + 1.0), 0.6, "M_Black", seg=20)   # capstans
    gear.cyl((s * 1.6, 50.0, deck_z(50.0) + 1.0), (s * 1.6, 50.0, deck_z(50.0) + 1.15), 0.68, "M_Black", seg=20)
    gear.cyl((s * 1.6, 54.5, deck_z(54.5) - 0.02), (s * 1.0, 56.5, deck_z(56.5) + 0.15), 0.25, "M_Black", seg=10)   # chain pipes
    for y, x in ((42.0, 6.0), (58.0, 3.6)):
        F.bollard(gear, (s * x, y, deck_z(y)), yaw=0.0)
    for y in (-60.0, -52.0):                                 # mooring deck bollards (seen through the transom/slots)
        F.bollard(gear, (s * 4.5, y, 2.4))
    for y in (-30.0, 0.0, 14.0):                             # gallery bollards
        F.bollard(gear, (s * 7.2, y, Z_GALL))
    for k in range(4):                                       # life-raft canisters (spec 4)
        F.raft(gear, s * 7.35, -12.8 + k * 1.8, Z_01, along_y=True)
gear.cyl((0, 56.0, deck_z(56.0) - 0.02), (0, 56.0, deck_z(56.0) + 1.0), 0.15, "M_Fit", seg=10)     # swan-neck vent
gear.cyl((0, 56.0, deck_z(56.0) + 1.0), (0, 56.4, deck_z(56.0) + 0.75), 0.15, "M_Fit", seg=10)
fine(gear.build(parent=ROOT))

boats = Part("Boats")                                        # RHIBs on cradles under gooseneck davits (spec 4)
for s in (-1, 1):
    F.rhib(boats, s * 6.0, -19.5, Z_01 + 0.7, L=6.5, B=2.4)
    for y in (-21.3, -17.7):
        boats.cyl((s * 6.0, y, Z_01), (s * 6.0, y, Z_01 + 0.55), 0.08, "M_Fit", seg=6)
        a = Vector((s * 4.45, y, Z_01)); b = Vector((s * 4.45, y, Z_01 + 3.2)); c = Vector((s * 6.0, y, Z_01 + 4.0))
        boats.cyl(a, b, 0.14, "M_Fit", seg=10)
        boats.cyl(b, c, 0.12, "M_Fit", seg=10)
        boats.cyl(c, c + Vector((0, 0, -1.6)), 0.012, "M_Wire", seg=4)
boats.build(parent=ROOT)

buoys = Part("Lifebuoys")
for s in (-1, 1):
    for y in (-30.4, -16.0, -1.6, 12.8):                     # one per slot, on its rail
        F.lifebuoy(buoys, (s * (hb_de(y) - 0.38), y, Z_GALL + 0.65), Vector((s, 0, 0)))
    for y in (-5.0, 16.0):
        F.lifebuoy(buoys, (s * (hb_de(y) - 0.38), y, Z_01 + 0.65), Vector((s, 0, 0)))
    F.lifebuoy(buoys, (s * (hb_de(46.0) - 0.33), 46.0, deck_z(46.0) + 0.65), Vector((s, 0, 0)))
    F.lifebuoy(buoys, (s * 5.77, 15.0, 13.65), Vector((s, 0, 0)))
fine(buoys.build(parent=ROOT))

lad = Part("Ladders")                                        # inclined ladders (spec 4)
F.stair(lad, (0.0, 39.6, deck_z(39.6)), (0.0, 37.3, Z_01))                     # front of the lower forward house
F.stair(lad, (4.2, 2.5, Z_01), (4.2, 5.8, 10.2))                               # aft of the forward house to a landing
lad.box((4.2, 6.4, 10.1), (1.2, 1.2, 0.15), "M_Grating")
for s in (-1, 1):
    F.stair(lad, (s * 6.6, -45.5, Z_HELO), (s * 6.6, -38.3, Z_01))              # hangar sides up to the 01 deck
F.stair(lad, (-5.8, -22.0, Z_01), (-5.8, -26.6, 11.8))                          # 01 deck to the aft house roof (port)
fine(lad.build(parent=ROOT, recalc=False))

whips = Part("Whips")                                        # spec 3.4
for x, y, z, h in ((6.6, 24.5, 15.8, 9.0), (-6.6, 24.5, 15.8, 9.0), (5.4, 8.0, 13.0, 8.0), (-5.4, 8.0, 13.0, 8.0),
                   (2.4, 33.5, 16.0, 7.0), (-2.4, 33.5, 16.0, 7.0)):
    lean = math.copysign(math.tan(math.radians(3)) * h, x)
    whips.cyl((x, y, z), (x + lean, y, z + h), 0.06, "M_Fit", r1=0.025, seg=6)
    whips.cyl((x, y, z), (x, y, z + 0.5), 0.12, "M_Fit", seg=8)
whips.cyl((2.0, 29.5, 16.0), (2.0, 29.5, 17.2), 0.08, "M_Fit", seg=8)            # GPS / light post
whips.cyl((0, 62.0, deck_z(62.0)), (0, 62.0, deck_z(62.0) + 5.0), 0.07, "M_Fit", r1=0.04, seg=6)   # jackstaff
whips.cyl((-0.5, 62.0, deck_z(62.0) + 3.8), (0.5, 62.0, deck_z(62.0) + 3.8), 0.03, "M_Fit", seg=4)
fine(whips.build(parent=ROOT))
empty("Flag_Jack", (0, 62.0, deck_z(62.0) + 4.8), ROOT)

plinth = Part("Gun_Plinth")
plinth.cyl((0, 43.0, deck_z(43.0) - 0.1), (0, 43.0, deck_z(43.0) + 0.4), 1.6, "M_Super", seg=32, cap1=False)
plinth.lathe([(1.6, 0.0), (1.2, 0.0), (0.0, 0.0)], (0, 43.0, deck_z(43.0) + 0.4), "M_Deck", seg=32, caps=False)   # t2 K3: deck-grey top
gz = deck_z(43.0) + 0.4
for k in range(18):                                          # bolt circle for the empty socket
    a = 2 * math.pi * k / 18
    plinth.cyl((1.35 * math.cos(a), 43.0 + 1.35 * math.sin(a), gz - 0.01), (1.35 * math.cos(a), 43.0 + 1.35 * math.sin(a), gz + 0.05), 0.05, "M_Metal", seg=6)
plinth.build(parent=ROOT)

# weapon sockets (spec 6): twin 37 mm forward, twin 25 mm at the 01 deck's forward corners; modules made elsewhere
socket("Gun37", (0, 43.0, deck_z(43.0) + 0.4), "type76_37", 0, ROOT, preview=False)
socket("Gun25_P", (-6.4, 33.6, Z_01), "type61_25", -45, ROOT, preview=False)
socket("Gun25_S", (6.4, 33.6, Z_01), "type61_25", 45, ROOT, preview=False)
spot("Helipad", 0, -56.5, Z_HELO, 0.0)
empty("Wake_Bow", (0, 60.5, 0.0), ROOT)
empty("Wake_Stern", (0, Y_STERN, 0.0), ROOT)
