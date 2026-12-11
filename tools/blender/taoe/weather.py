# T-AOE weathering rules, painted into a UV2 atlas with ../grime.py: an MSC auxiliary kept at sea for long spells -
# rust weeps from scuppers, hawse pipes and anchor pockets, light rain streaking on the haze grey, a waterline band of
# slime and salt above the boot top, oily dirt round the UNREP stations and winches, soot on the funnel tops and aft.
#   weather.paint(meshes, ao_pixels, AO_SIZE, out_png)       (called from finish.py after the AO bake)
import os, sys
import numpy as np
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE); sys.path.insert(0, os.path.join(HERE, ".."))
import grime as G
from tolib import hb_de, BOOT


def c(r, g, b):
    v = np.array([r, g, b], np.float32) / 255.0
    return tuple(np.where(v <= 0.04045, v / 12.92, ((v + 0.055) / 1.055) ** 2.4))


RUST0, RUST1 = c(104, 74, 54), c(80, 62, 50)        # brown, not orange (critic 1)
SOOT = c(28, 26, 24)


def paint(meshes, ao, ao_size, path, size=None):
    import bpy
    GS = size or min(4096, ao_size)
    g = G.Grime(meshes, size=GS, ao=ao, ao_size=ao_size, skip=("Glass", "Flag", "Light", "Net"))
    p_, n_ = g.p, g.n
    z = p_[:, 2]
    hull = g.part("Hull")
    outer = hull & ((p_[:, 0] * n_[:, 0]) > 0) & (np.abs(n_[:, 2]) < 0.7)
    dry = outer & (z > BOOT + 0.05)
    blocks = g.part("Fwd_House", "Bridge_Lower", "Bridge_Top", "Pilot_Top", "Spine", "Shoulders", "Aft_House", "Elevator_Trunk",
                    "Aft_Upper", "Intakes", "Hangar", "Helo_Control", "Wing_Decks", "Bridge_Galleries")
    funnels = g.part("Funnel_Fwd", "Funnel_Aft")
    posts = np.zeros_like(hull)
    for o in meshes:
        if o.name.startswith(("Rig_", "KP_")):
            posts |= g.part(o.name)
    decks = g.up & ~funnels

    g.band(outer, BOOT, BOOT + 0.7, 0.5, c(74, 76, 52), seed=23)                        # slime just above the boot top
    g.band(outer & (z > BOOT + 0.5), BOOT + 0.5, BOOT + 1.6, 0.08, c(205, 208, 206), seed=24, noise=0.8)   # salt
    g.patches(dry & (z > 4.0), 0.1, c(160, 166, 170), scale=6.0, cover=0.35, seed=21)    # touch-up paint patches
    g.edge_streaks(dry, density=0.06, length=(1.5, 5.0), strength=0.25, width=0.25, seed=35, c0=c(100, 104, 104), c1=c(120, 124, 124))
    g.edge_streaks(dry, density=0.008, length=(2.0, 5.0), strength=0.45, width=0.3, seed=31, c0=RUST0, c1=RUST1)
    g.edge_streaks(blocks | funnels | posts, density=0.25, length=(0.5, 2.5), strength=0.35, width=0.14, seed=34,
                   c0=c(98, 100, 98), c1=c(126, 128, 128))
    g.edge_streaks(blocks | posts, density=0.04, length=(0.5, 2.0), strength=0.4, width=0.12, seed=32, c0=RUST0, c1=RUST1)
    # point runs: scuppers / discharges along the side (about 12 a side, Z +2..+7), hawse pipes, anchor pockets, stern openings
    rng = np.random.default_rng(5)
    pts = []
    for s in (-1, 1):
        for y in np.linspace(-80.0, 70.0, 12):
            zz = float(rng.uniform(2.5, 7.0))
            pts.append((s * hb_de(y), y, zz))
        pts += [(s * hb_de(100.0) * 0.82, 100.0, 7.4), (s * hb_de(102.0) * 0.6, 102.0, 13.8)]
        pts += [(s * hb_de(y), y, 8.9) for y in (-109.8, -105.6, -101.4, -97.2, -93.0)]
    g.point_streaks(pts, dry, length=3.2, width=0.45, strength=0.8, seed=41, c0=RUST0, c1=RUST1)
    g.radial([p for p in pts if abs(p[1] - 100.0) < 0.1], 0.3, 2.0, dry, 0.6, RUST1, seed=43)
    g.chips(dry | blocks | posts, top_band=0.08, strength=0.4, rgb=c(100, 74, 56), cover=0.04, seed=51)
    g.crevice_dirt(blocks | posts, strength=0.3, rgb=c(80, 78, 72), ao_lo=0.4, ao_hi=0.75, seed=53)
    g.crevice_dirt(decks, strength=0.7, rgb=c(45, 40, 34), ao_lo=0.5, ao_hi=0.97, seed=61)
    g.patches(decks, 0.3, c(60, 56, 50), scale=2.0, cover=0.3, seed=62)
    unrep = [(s * 12.0, y, 9.0) for s in (-1, 1) for y in (48.0, 30.0, 12.0, -8.0, -16.0, -39.0)]
    g.radial(unrep, 1.5, 4.5, decks, 0.5, c(40, 36, 30), seed=71)                         # oily round the stations
    ex = [tuple(o.matrix_world.translation) for o in bpy.data.objects if o.name.startswith("Exhaust_")]
    print("weather: exhausts", len(ex))
    g.radial(ex, 1.2, 3.0, None, 0.95, SOOT, seed=81)
    top = np.clip(1 - (g.ztop - z) / 1.5, 0, 1) ** 1.5
    g.over(top * 0.6 * (0.55 + 0.45 * G.fbm(p_, 0.5, 3, 82)), SOOT, funnels)
    for e in ex:
        g.plume(e, (0, -1, -0.45), 22.0, 6.0, g.up, 0.35, SOOT, seed=83)
    for nm in ("Hull", "Bridge_Top", "Funnel_Fwd", "Spine"):
        m = g.part(nm)
        if m.any():
            print("weather: %-12s cover %.0f%%  mean a %.2f" % (nm, 100 * (g.a[m] > 0.1).mean(), g.a[m].mean()))
    os.makedirs(os.path.dirname(path), exist_ok=True)
    g.save(path)
