#!/usr/bin/env python3
"""New-ship scaffold for the shared ship kit (docs/workflows/ship-kit.md).

    python3 tools/blender/shipkit/new_ship.py <ship> --name "USS Example (FFG-62)" --length 151 --beam 19.8 \
        --draft 5.4 --freeboard 6.5 [--navy usn|plan|ccg|civil] [--root Example] [--force]

Writes a ship that builds and runs on the first try, so the work starts at the reference, not at plumbing:
  tools/blender/<ship>/            lib (station-table hull from the main dimensions), build_hull / build_super /
                                   build_fittings / post, shipcfg (materials, slots, far LOD), texgen (navy colours),
                                   weather (standard preset), run_all, build.sh
  ships/review/classes/<ship>.json standard ship review class (no reference shots yet)
Everything above the hull is a STARTING BLOCK-OUT marked "# SPEC:" to be replaced from the reference and the Fable spec:
the kit's no-primitives rule still holds for the finished ship. Run it, then:
    cd tools/blender/<ship> && BLENDER="python3 ../bpy_cli.py" AO_SIZE=1024 ./build.sh       (cloud check)
"""
import argparse, json, os, re, sys
from string import Template

KIT = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(KIT, "..", "..", ".."))

NAVY = {   # sRGB colours for the generated fallback textures + library slots for the navy-coloured sets
    "usn": dict(paint=(128, 133, 136), paintfit=(138, 144, 148), soffit=(112, 116, 118), hull=(150, 155, 158),
                deck=(70, 68, 64), decktop=(78, 77, 74), slots={"hull": "hull_haze_grey", "paint": "superstructure_haze_grey",
                                                                "paintfit": "fittings_haze_grey"}),
    "plan": dict(paint=(150, 158, 164), paintfit=(156, 163, 168), soffit=(128, 134, 138), hull=(146, 154, 160),
                 deck=(84, 92, 86), decktop=(96, 102, 98), slots={"hull": "hull_plan_grey", "paint": "superstructure_plan_grey"}),
    "ccg": dict(paint=(214, 216, 212), paintfit=(206, 208, 204), soffit=(180, 182, 178), hull=(220, 222, 218),
                deck=(96, 98, 92), decktop=(120, 122, 118), slots={"hull": "hull_ccg_white"}),
    "civil": dict(paint=(206, 206, 200), paintfit=(196, 196, 190), soffit=(170, 170, 166), hull=(60, 70, 96),
                  deck=(110, 74, 60), decktop=(120, 112, 100), slots={}),
}

LIB = Template('''# $title: dimensions and helpers for the build scripts (shared ship kit, docs/workflows/ship-kit.md).
# Coordinates are Blender = spec: metres, +Y bow, +X starboard, +Z up, Z = 0 design waterline, origin amidships.
# SPEC: replace the station table with values read off the reference profile and plan (Fable spec section "hull").
import os, sys, math
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
from shipkit.geo import *            # noqa: F401,F403  Part, empty, rail, spot, cover, slide, socket, fine, ...
from shipkit import geo as _geo
from shipkit.hullform import StationHull

ROOTNAME = "$root"
_geo.use(ROOTNAME, ROOTNAME + "_build")

LOA, BEAM, DRAFT, FREEBOARD = $L, $B, $T, $D
Y_STERN, Y_BOW = -LOA / 2, LOA / 2
BOOT = 0.6                                   # boot-top band Z 0 .. BOOT

# (y, half-breadth at the waterline, half-breadth at the deck edge, keel z), stern -> bow. Template warship lines.
_F = [(0.0, .72, .86, -.25), (0.05, .82, .90, -.55), (0.15, .93, .97, -.90), (0.30, 1.0, 1.0, -1.0), (0.60, 1.0, 1.0, -1.0),
      (0.75, .90, .97, -1.0), (0.85, .66, .86, -1.0), (0.92, .38, .68, -.90), (0.96, .14, .45, -.55), (0.975, .01, .32, -.08),
      (1.0, .01, .04, None)]


def deck_z(y):
    """Deck edge height: FREEBOARD amidships, sheer rising forward of 0.6 L."""
    f = (y - Y_STERN) / LOA
    t = min(1.0, max(0.0, (f - 0.6) / 0.4))
    return FREEBOARD * (1.0 + 0.28 * t ** 1.6)


ST = [(Y_STERN + f * LOA, wl * BEAM / 2, de * BEAM / 2, (k * DRAFT) if k is not None else deck_z(Y_BOW) - 0.4)
      for f, wl, de, k in _F]
H = StationHull(ST, deck=deck_z, boot=BOOT, bulwark=0.0, transom_rake=6.0, flare_from=0.55 * Y_BOW, deck_camber=0.15,
                bilge=(3.0, 2.0, 2.4))
hb_lo, hb_de, keel_z, section, hull_hb, transom_y = H.hb_lo, H.hb_de, H.keel_z, H.section, H.hull_hb, H.transom_y
''')

BUILD_HULL = Template('''# $title hull: station-table loft (raked transom, flared bow), skeg, bilge keels, twin shafts, rigged propellers
# (Prop_P/S_Rot) and spade rudders (Rudder_P/S) from the shared kit (shipkit/hullform.py).
from shipkit.hullform import propeller, rudder, bilge_keels, skeg, shaft
from shipkit.geo import Part, empty
from ${lib} import H, ROOTNAME, LOA, BEAM, DRAFT, Y_STERN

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
''')

BUILD_SUPER = Template('''# $title superstructure. SPEC: a starting block-out only (forward house, bridge with a window band, funnel,
# mast) placed by fractions of the length; rebuild every block from the reference and the spec (named forms, real
# sizes). The kit's yloft() gives leaning walls, zrings()/mirror_ring() plan-shaped blocks, Part.lathe() round ones.
from mathutils import Vector
from shipkit.geo import Part, yloft, rect, zrings, fine, root, exhaust, spinner
from ${lib} import deck_z, hb_de, LOA, BEAM, FREEBOARD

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
''')

BUILD_FITTINGS = Template('''# $title deck fittings from the shared kit (shipkit/fittings.py): guard rails, anchors, bitts, life rafts, a
# nav radar on the mast, ladders, sockets for weapons made elsewhere. SPEC: positions and counts from the reference.
import numpy as np
from mathutils import Vector
from shipkit.geo import Part, fine, root, socket
from shipkit import fittings as F
from ${lib} import deck_z, hb_de, hb_lo, LOA, BEAM, FREEBOARD, Y_STERN, Y_BOW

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
''')

POST = Template('''# $title after the builders: hull materials by height and face direction, then the kit's standard tail
# (block bevels + top/soffit rule, smooth shading with hard edges by angle, Fine_ names).
import bpy
from shipkit.post import assign, standard
from ${lib} import BOOT, hb_de


def hull_rule(f, cur, mw):
    c = mw @ f.calc_center_median(); n = (mw.to_3x3() @ f.normal).normalized()
    if c.z < -0.02:
        return "M_Antifoul"
    if c.z < BOOT - 0.02 and abs(n.z) < 0.9:
        return "M_BootTop"
    if n.z > 0.6 and abs(c.x) < hb_de(c.y) - 0.05:
        return "M_Deck"
    return "M_Hull"


assign(bpy.data.objects["Hull"], hull_rule)
standard(("Fwd_House", "Bridge", "Funnel"))
''')

CFG = Template('''# $title settings for the shared finish step (../shipkit/finish.py): materials, library slots, far LOD.
import bpy
from shipkit.materials import standard_mats

NAME = "$ship"
ROOT = "$root"
BOUNDS = ($ys, $yb, $zt, $zb)                       # y stern, y bow, z top, z bottom
FAR_TRIS = $fartris
# Navy-coloured texture sets -> shared library slots (assets/textures/ship/library.json); empty slots fall back to tex/
SLOTS = $slots
MATS = standard_mats()          # add ship-only materials here: "M_Name": (texture set, normal set, uv mode, tile m, alpha)


def far_sources():
    """Parts joined into the far LOD (silhouette only: hull, blocks, masts; no rails or small fittings)."""
    return ["Hull", "Hull_Skeg", "Fwd_House", "Bridge", "Funnel", "Foremast", "Glass"]
''')

TEXGEN = Template('''# $title generated textures (fallbacks until hand-made ones are in the library): the kit's standard sets in
# $navy colours. Add ship-only sets below with T.save / T.paint_set / T.nonskid.
#   blender -b --factory-startup --python texgen.py -- <outdir>
import os, sys
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
from shipkit import texlib as T

T.setup()
T.standard_sets(paint=$paint, paintfit=$paintfit, soffit=$soffit, hull=$hull, deck=$deck, decktop=$decktop)
print("TEXGEN DONE")
''')

WEATHER = Template('''# $title weathering atlas: the kit's standard preset (../shipkit/weathering.py). SPEC: scupper / hawse positions
# and stations from the reference.
import os, sys
import numpy as np
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE); sys.path.insert(0, os.path.join(HERE, ".."))
from shipkit import weathering as W
from ${lib} import hb_de, BOOT, LOA, FREEBOARD


def paint(meshes, ao, ao_size, path, size=None):
    runs = [(s * hb_de(y), y, FREEBOARD * 0.7) for s in (-1, 1) for y in np.linspace(-0.35 * LOA, 0.3 * LOA, 8)]
    hawse = [(s * hb_de(0.42 * LOA) * 0.8, 0.42 * LOA, FREEBOARD * 0.9) for s in (-1, 1)]
    W.standard(meshes, ao, ao_size, path, boot=BOOT, size=size, blocks=("Fwd_House", "Bridge"), funnels=("Funnel",),
               posts=("Foremast",), runs=runs + hawse, hawse=hawse, report=("Hull", "Fwd_House", "Funnel"))
''')

RUN_ALL = Template('''# Build the whole $title into a fresh Blender file (shared ship kit: ../shipkit/run_all.py).
#   blender -b --factory-startup --python run_all.py -- [out.blend]      (cloud: python3 ../bpy_cli.py ...)
import os, sys
D = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, os.path.join(D, ".."))
from shipkit import run_all
run_all.run(D, "$ship", lib="$lib")
''')

BUILD_SH = Template('''#!/bin/sh
# $title asset build with the shared ship kit: tools/blender/shipkit/build.sh (docs/workflows/ship-kit.md).
# Usage: ./build.sh [notex]; BLENDER, AO_SIZE, AO_SAMPLES, AO_FULL, INSTALL_TO as there.
exec sh "$$(dirname "$$0")/../shipkit/build.sh" $ship "$$@"
''')


def review_json(ship, name, L, B, T):
    return {"model": "res://assets/ships/%s/%s.gltf" % (ship, ship), "name": name, "length": L, "beam": B, "draft": T,
            "class": ship, "shots": []}


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("ship"); ap.add_argument("--name", required=True)
    ap.add_argument("--length", type=float, required=True); ap.add_argument("--beam", type=float, required=True)
    ap.add_argument("--draft", type=float, required=True); ap.add_argument("--freeboard", type=float, required=True)
    ap.add_argument("--navy", default="usn", choices=sorted(NAVY)); ap.add_argument("--root")
    ap.add_argument("--force", action="store_true"); ap.add_argument("--repo", default=REPO)
    a = ap.parse_args()
    if not re.fullmatch(r"[a-z][a-z0-9_]*", a.ship):
        sys.exit("ship: lowercase folder name, e.g. ffg62")
    root = a.root or a.ship.capitalize()
    d = os.path.join(a.repo, "tools", "blender", a.ship)
    if os.path.exists(d) and not a.force:
        sys.exit("%s exists (use --force to overwrite the scaffold files)" % d)
    os.makedirs(d, exist_ok=True)
    nv = NAVY[a.navy]
    lib = a.ship + "lib"
    L, B, T, D = a.length, a.beam, a.draft, a.freeboard
    v = dict(title=a.name, ship=a.ship, root=root, lib=lib, L=L, B=B, T=T, D=D, navy=a.navy.upper(),
             ys=round(-L / 2 - 0.5, 2), yb=round(L / 2 + 0.5, 2), zt=round(D * 1.3 + 22, 1), zb=round(-T - 0.5, 2),
             fartris=int(min(10000, max(1500, L * 25))), slots=json.dumps(nv["slots"]),
             **{k: tuple(nv[k]) for k in ("paint", "paintfit", "soffit", "hull", "deck", "decktop")})
    files = {lib + ".py": LIB, "build_hull.py": BUILD_HULL, "build_super.py": BUILD_SUPER, "build_fittings.py": BUILD_FITTINGS,
             "post.py": POST, "shipcfg.py": CFG, "texgen.py": TEXGEN, "weather.py": WEATHER, "run_all.py": RUN_ALL,
             "build.sh": BUILD_SH}
    for fn, t in files.items():
        with open(os.path.join(d, fn), "w", newline="\n") as f:
            f.write(t.substitute(v))
    os.chmod(os.path.join(d, "build.sh"), 0o755)
    rv = os.path.join(a.repo, "ships", "review", "classes", a.ship + ".json")
    if not os.path.exists(rv) or a.force:
        with open(rv, "w", newline="\n") as f:
            json.dump(review_json(a.ship, a.name, L, B, T), f, indent=1)
            f.write("\n")
    print("scaffold written: tools/blender/%s (%d files), ships/review/classes/%s.json" % (a.ship, len(files), a.ship))
    print("next: cd tools/blender/%s && BLENDER=\"python3 ../bpy_cli.py\" AO_SIZE=1024 ./build.sh" % a.ship)


if __name__ == "__main__":
    main()
