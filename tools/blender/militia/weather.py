# Militia trawler weathering rules (critic 3: "textures flat, add weathering and rust"), painted into a UV2 atlas
# with ../grime.py. A working steel trawler, maintained but used: rust runs under deck edges and openings,
# waterline slime, oily deck dirt round the gear, soot round and aft of the exhausts, chipped edges, tyre scuffs.
# Called from finish.py after the AO bake:  weather.paint(meshes, ao_pixels, AO_SIZE, out_png)
import os, sys
import numpy as np
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE); sys.path.insert(0, os.path.join(HERE, ".."))
import grime as G
from mmlib import hb_de



def c(r, g, b):
    """sRGB 0-255 -> linear 0-1 (Grime stores linear colour and encodes on save)."""
    v = np.array([r, g, b], np.float32) / 255.0
    return tuple(np.where(v <= 0.04045, v / 12.92, ((v + 0.055) / 1.055) ** 2.4))


RUST0, RUST1 = c(138, 74, 34), c(90, 52, 30)          # orange-brown at the source fading to dark brown          # dark rust at the source, orange-brown at the tail
STAIN = c(150, 92, 50)                                # thinner rust wash on white walls
SOOT = c(28, 26, 24)


def paint(meshes, ao, ao_size, path, size=None):
    import bpy
    GS = size or min(2048, ao_size)
    g = G.Grime(meshes, size=GS, ao=ao, ao_size=ao_size, skip=("Glass", "Flag", "Lamp", "Light"))
    p_, n_ = g.p, g.n
    z = p_[:, 2]
    hull = g.part("Hull")
    outer = hull & ((p_[:, 0] * n_[:, 0]) > 0)                     # outward shell faces (not the bulwark inside)
    dry = outer & (z > 0.02)                                       # above the antifouling: no chips/streaks below
    blocks = g.part("House_A", "Wheelhouse", "House_D", "Boat_Deck", "Compass_Deck", "Funnel_Deck", "Break_Fittings")
    funnels = g.part("Funnel_P", "Funnel_S")
    decks = g.up & ~g.part("Liferafts", "Funnel_Gear")

    # faint sun chalking on the upper shell, a few fresher touch-up patches
    g.patches(outer & (z > 1.0), 0.12, c(110, 150, 190), scale=2.5, cover=0.45, seed=21)
    g.patches(outer & (z > 0.6), 0.25, c(25, 80, 160), scale=1.2, cover=0.1, seed=22)
    # waterline: olive-brown slime just above the boot top, thin salt bloom above it
    g.band(outer, 0.0, 0.5, 0.6, c(70, 72, 40), seed=23)
    g.band(outer & (z > 0.45), 0.45, 1.0, 0.08, c(200, 205, 205), seed=24, noise=0.8)
    # rust runs from the bulwark top / deck edges down the shell, house walls and funnels
    g.edge_streaks(dry, density=0.18, length=(0.7, 2.6), strength=1.4,     # >1: opaque cores (thin rust over blue read purple)
                   width=0.12, seed=31, c0=RUST0, c1=RUST1)
    g.edge_streaks(dry, density=0.12, length=(1.0, 2.8), strength=0.3, width=0.35, seed=35, c0=RUST1, c1=c(120, 90, 70))   # wide faint washes
    g.edge_streaks(blocks | funnels, density=0.3, length=(0.3, 1.3), strength=0.8, width=0.08, seed=32,
                   c0=RUST0, c1=STAIN)
    g.edge_streaks(~hull & ~blocks & ~funnels, density=0.3, length=(0.1, 0.5), strength=0.5, width=0.06, seed=33,
                   c0=RUST0, c1=RUST1)
    # grey rain streaking down the white walls
    g.edge_streaks(blocks, density=0.45, length=(0.6, 2.4), strength=0.42, width=0.16, seed=34,
                   c0=c(95, 93, 85), c1=c(140, 138, 130))
    # point runs: hawse pipes, freeing ports, scuttles, windows, door sills
    pts = [(s * hb_de(22.7), 22.7, 1.8) for s in (-1, 1)]
    pts += [(s * hb_de(y), y, 1.3) for s in (-1, 1) for y in np.linspace(-3.0, 13.0, 9)]
    pts += [(s * hb_de(y), y, 2.95) for s in (-1, 1) for y in (-7.5, -9.5, -12.5, -15.0, -17.5, -21.0, -23.5)]
    g.point_streaks(pts, dry | g.part("House_A"), length=2.2, width=0.2, strength=1.3, seed=41, c0=RUST0, c1=RUST1)
    ph = [(s * 3.6, y, 6.48) for s in (-1, 1) for y in (-5.4, -6.8)] + [(s * 3.6, y, 5.43) for s in (-1, 1) for y in (-15.5, -22.0)]
    ph += [(x, -24.5, 5.43) for x in (-1.5, 1.5)] + [(x, -3.4, 6.45) for x in (-2.6, -1.3, 0.0, 1.3, 2.6)]
    ph += [(s * 3.6, y, 4.45) for s in (-1, 1) for y in (-8.9, -18.5)]
    g.point_streaks(ph, blocks, length=1.0, width=0.09, strength=0.85, seed=42, c0=RUST0, c1=STAIN)
    # chipped paint on top edges: primer red-brown with rust
    g.chips(dry | g.part("Bulwark_Cap", "Hatch_Coamings", "Bitts", "Windlass", "Hull_Belting"), top_band=0.1,
            strength=0.85, rgb=c(110, 45, 28), cover=0.16, seed=51)
    g.chips(blocks, top_band=0.06, strength=0.75, rgb=c(130, 70, 38), cover=0.12, seed=52)
    g.crevice_dirt(blocks, strength=0.3, rgb=c(95, 90, 80), ao_lo=0.4, ao_hi=0.7, seed=53)   # grime in wall corners
    # decks: oily dirt in corners and round the gear, worn patches
    g.crevice_dirt(decks, strength=0.8, rgb=c(45, 36, 28), ao_lo=0.5, ao_hi=0.97, seed=61)
    g.patches(decks & (z < 4.0), 0.35, c(65, 48, 38), scale=1.4, cover=0.35, seed=62)
    g.patches(decks & (z > 4.0), 0.45, c(52, 50, 40), scale=1.2, cover=0.45, seed=63)          # grime
    g.patches(decks & (z > 4.0), 0.35, c(120, 128, 110), scale=0.8, cover=0.25, seed=65)      # worn, sun-bleached paths
    g.crevice_dirt(~decks & ~hull, strength=0.35, rgb=c(75, 58, 45), ao_lo=0.5, ao_hi=0.85, seed=64)
    # tyre scuffs round each fender
    tyres = [(s * hb_de(y), y, zz) for s in (-1, 1) for (y, zz) in ((15.0, 0.9), (7.5, 0.9), (-4.6, 0.6), (-12.4, 0.7), (-19.8, 1.1))]
    g.radial(tyres, 0.55, 1.15, dry, 0.5, c(35, 35, 38), seed=71)
    # soot: exhaust mouths, casing tops, a plume trailing aft over the funnel deck
    ex = [tuple(bpy.data.objects[n].matrix_world.translation) for n in ("Exhaust_P", "Exhaust_S") if n in bpy.data.objects]
    print("weather: exhausts", ex)
    g.radial(ex, 0.6, 1.8, None, 0.97, SOOT, seed=81)
    top = np.clip(1 - (g.ztop - z) / 0.9, 0, 1) ** 1.5
    g.over(top * 0.9 * (0.55 + 0.45 * G.fbm(p_, 0.3, 3, 82)), SOOT, funnels)
    for e in ex:
        g.plume(e, (0, -1, -0.55), 9.0, 2.2, g.up | g.part("Funnel_Gear", "Liferafts", "Funnel_Deck"), 0.5, SOOT, seed=83)
    g.edge_streaks(funnels | g.part("Funnel_Gear"), density=0.5, length=(0.4, 1.6), strength=0.5, width=0.1, seed=84, c0=SOOT, c1=c(80, 76, 70))
    for nm in ("Hull", "House_A", "Funnel_P", "Funnel_Gear", "Funnel_Deck", "Wheelhouse"):
        m = g.part(nm)
        if m.any():
            print("weather: %-12s cover %.0f%%  mean a %.2f" % (nm, 100 * (g.a[m] > 0.1).mean(), g.a[m].mean()))
    os.makedirs(os.path.dirname(path), exist_ok=True)
    g.save(path)
