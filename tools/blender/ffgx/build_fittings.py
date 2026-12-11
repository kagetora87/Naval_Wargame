# Kit test frigate (scaffold dry run) deck fittings from the shared kit (shipkit/fittings.py): guard rails, anchors, bitts, life rafts, a
# nav radar on the mast, ladders, sockets for weapons made elsewhere. SPEC: positions and counts from the reference.
import numpy as np
from mathutils import Vector
from shipkit.geo import Part, fine, root, socket
from shipkit import fittings as F
from ffgxlib import deck_z, hb_de, hb_lo, LOA, BEAM, FREEBOARD, Y_STERN, Y_BOW

ROOT = root()
rails = Part("Deck_Rails")
for s in (-1, 1):                                       # deck-edge guard rails stern -> bow
    ys = np.linspace(Y_STERN + 0.6, Y_BOW - 4.0, 40)
    F.lifeline(rails, [(s * (hb_de(y) - 0.15), y, deck_z(y)) for y in ys])
fine(rails.build(parent=ROOT, recalc=False))

gear = Part("Deck_Gear")
for s in (-1, 1):
    ya = 0.40 * LOA                                     # stowed anchors in the bow flare
    F.anchor(gear, (s * (hb_de(ya) - 0.4), ya, deck_z(ya) - 2.4), Vector((s, 0, 0)), 18)
    for y in (0.30 * LOA, -0.05 * LOA, -0.40 * LOA):     # mooring bitts
        F.bollard(gear, (s * (hb_de(y) - 1.2), y, deck_z(y)))
    for y in (-0.02 * LOA, 0.04 * LOA):                  # life rafts on the house sides
        F.raft(gear, s * 0.36 * BEAM, y, FREEBOARD + 5.2)
fine(gear.build(parent=ROOT))

F.navradar("NavRadar", (0, 0.18 * LOA, FREEBOARD + 19.0), bar_len=2.4)        # on the mast head

lad = Part("Ladders")
F.ladder(lad, 0.38 * BEAM - 0.8, 0.22 * LOA - 0.6, FREEBOARD + 0.02, FREEBOARD + 5.2, (1, 0, 0))   # foot clear of the deck (coplanar)
fine(lad.build(parent=ROOT))

# Weapon sockets: modules are made elsewhere and fitted in game (docs/workflows/mount-modules.md). Example:
# socket("Gun_Fwd", (0, 0.30 * LOA, deck_z(0.30 * LOA)), "mk45", yaw=0)
