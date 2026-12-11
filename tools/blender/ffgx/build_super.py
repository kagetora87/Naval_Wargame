# Kit test frigate (scaffold dry run) superstructure. SPEC: a starting block-out only (forward house, bridge with a window band, funnel,
# mast) placed by fractions of the length; rebuild every block from the reference and the spec (named forms, real
# sizes). The kit's yloft() gives leaning walls, zrings()/mirror_ring() plan-shaped blocks, Part.lathe() round ones.
from mathutils import Vector
from shipkit.geo import Part, yloft, rect, zrings, fine, root, exhaust, spinner
from ffgxlib import deck_z, hb_de, LOA, BEAM, FREEBOARD

ROOT = root()
D0 = FREEBOARD
hw = 0.38 * BEAM

house = Part("Fwd_House")                               # 2 decks, walls leaning in 8 deg
yloft(house, [(0.02 * LOA, -1, hw, D0 - 0.05, D0 + 5.2), (0.22 * LOA, -1, hw, D0 - 0.05, D0 + 5.2)], "M_Super", lean=8)
house.build(parent=ROOT)

bridge = Part("Bridge")                                 # bridge deck with a sloped window band
yb0, yb1 = 0.14 * LOA, 0.22 * LOA
yloft(bridge, [(yb0, -1, hw * 0.9, D0 + 5.2, D0 + 8.0), (yb1, -1, hw * 0.9, D0 + 5.2, D0 + 8.0)], "M_Super", lean=8)
bridge.build(parent=ROOT)
glass = Part("Glass")
for k in range(9):                                      # front windows: 9 panes, raked 15 deg
    x = (k - 4) * hw * 0.19
    glass.box((x, yb1 + 0.04, D0 + 6.9), (hw * 0.17, 0.05, 1.1), "M_Glass", pitch=-15)
glass.build(parent=ROOT)

funnel = Part("Funnel")
zrings(funnel, [(D0 - 0.05, rect(-0.06 * LOA, 0.02 * LOA, -0.22 * BEAM, 0.22 * BEAM)),
                (D0 + 10.5, rect(-0.055 * LOA, 0.012 * LOA, -0.19 * BEAM, 0.19 * BEAM))], "M_Super")
funnel.build(parent=ROOT)
exhaust("Fwd", (0, -0.02 * LOA, D0 + 10.6))

mast = Part("Foremast")                                 # tapered pole mast with a yard
mb = Vector((0, 0.18 * LOA, D0 + 8.0))
mast.cyl(mb, mb + Vector((0, 0, 11.0)), 0.45, "M_Fit", r1=0.16, seg=12)
mast.cyl(mb + Vector((-3.0, 0, 7.5)), mb + Vector((3.0, 0, 7.5)), 0.09, "M_Fit", seg=8)
mast.build(parent=ROOT)
