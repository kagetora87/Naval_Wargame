# Kit test frigate (scaffold dry run) hull: station-table loft (raked transom, flared bow), skeg, bilge keels, twin shafts, rigged propellers
# (Prop_P/S_Rot) and spade rudders (Rudder_P/S) from the shared kit (shipkit/hullform.py).
from shipkit.hullform import propeller, rudder, bilge_keels, skeg, shaft
from shipkit.geo import Part, empty
from ffgxlib import H, ROOTNAME, LOA, BEAM, DRAFT, Y_STERN

ROOT = empty(ROOTNAME, (0, 0, 0))
H.build(ROOT)
skeg(H, Y_STERN + 0.42 * LOA, Y_STERN + 0.16 * LOA, depth=0.25 * DRAFT)
bilge_keels(H, Y_STERN + 0.35 * LOA, Y_STERN + 0.62 * LOA, depth=0.45)
SX, PR = 0.22 * BEAM, 0.3 * DRAFT                  # SPEC: shaft spacing and propeller radius from the reference
hub_y, hub_z = Y_STERN + 0.07 * LOA, -0.62 * DRAFT
app = Part("Hull_Appendages")
for nm, s in (("P", -1), ("S", 1)):
    shaft(app, H, s * SX, Y_STERN + 0.28 * LOA, (s * SX, hub_y, hub_z), boss_r=0.25 * PR, shaft_r=0.09 * PR)
    propeller("Prop_" + nm, (s * SX, hub_y, hub_z), PR, side=s)
    rudder("Rudder_" + nm, (s * SX, Y_STERN + 0.035 * LOA, H.bot_z(SX, Y_STERN + 0.035 * LOA) - 0.1), chord=1.2 * PR,
           span=1.1 * PR, side=s)
app.build(parent=ROOT)
