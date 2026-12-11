# Test boat (800) settings for the shared finish step (../shipkit/finish.py): gelcoat / non-skid / rubber band /
# outboard materials, decal uv modes for the "800" numbers and the generic badge, far LOD.
import bpy
from test_boatlib import sheer, S, BAND_TOP, BAND_H

NAME = "test_boat"
ROOT = "TestBoat"
BOUNDS = (-5.0, 4.6, 3.2, -0.8)                     # y stern, y bow, z top, z bottom
FAR_TRIS = 2000
AO_SAMPLES = 48
AO_DISTANCE = 0.8                                   # small craft: short occlusion reach
SLOTS = {}

TINTS = (("black", (22, 22, 23), 0.7, 0.0), ("steel", (168, 170, 172), 0.25, 1.0), ("light", (250, 244, 225), 0.3, 0.0),
         ("navred", (200, 20, 16), 0.3, 0.0), ("navgreen", (20, 190, 60), 0.3, 0.0))
EMISSIVE = {"M_Light": 3.0, "M_NavRed": 1.5, "M_NavGreen": 1.5}

# material -> (texture set, normal set, uv mode, tile metres, alpha)
MATS = {
    "M_Gel": ("gel", "gel", "box", 2.4, False),
    "M_Frame": ("frame", "gel", "box", 2.4, False),
    "M_NonSkid": ("nonskid", "nonskid", "box", 1.2, False),
    "M_Band": ("band", "band", "band", 1.2, False),
    "M_Cowl": ("cowl", "cowl", "box", 1.2, False),
    "M_Leg": ("leg", "cowl", "box", 1.2, False),
    "M_CowlLow": ("cowllow", "cowl", "box", 1.2, False),     # lower cowl under the parting line (tb1 K7: dark trim)
    "M_CowlMark": ("cowlmark", None, "cowlmark", None, True),
    "M_Vinyl": ("vinyl", "vinyl", "box", 0.6, False),
    "M_Dash": ("dash", None, "decal", None, False),
    "M_Num": ("num800", None, "num", None, True),
    "M_Badge": ("badge", None, "badge", None, True),
    "M_Glass": ("glass", "glass", "glass", 1.5, False),
    "M_Screen": ("screen", None, "decal", None, True),          # tb2 K8: pale clear windscreen (M_Glass read as a black slab)
    "M_Black": ("black", "paintfit", "box", 2.4, False),
    "M_Steel": ("steel", "paintfit", "box", 2.4, False),
    "M_Light": ("light", "paintfit", "box", 2.4, False),
    "M_NavRed": ("navred", "paintfit", "box", 2.4, False),
    "M_NavGreen": ("navgreen", "paintfit", "box", 2.4, False),
}

NUM = (6.45, 7.15, 0.20, 0.02)                       # s from, s to, depth below the collar top: bottom, top
BADGE = (0.55, 0.95, 0.21, 0.07)
OB_X = 0.36                                          # outboard centrelines (build_fittings.OB_X)
COWLMARK = (-0.74, -0.34, 0.845, 0.99)                # s aft, s fore, cowl height bottom, top (before the outboard Z remap)


def _zmap(z):
    return -0.62 + (z + 0.77) * (1.32 / 1.27)        # build_fittings.Z


def _strip(p, rng):
    s0, s1, d0, d1 = rng
    s = S(p.y)
    u = (s - s0) / (s1 - s0) if p.x > 0 else (s1 - s) / (s1 - s0)     # reads left to right on both sides
    v = ((p.z - sheer(s)) + d0) / (d0 - d1)
    return u, v


def uv(mode, p, cen, n, tile, f, me, mw):
    if mode == "band":                               # ribs follow the sheer: v across the band, u along it
        return (p.y + abs(p.x)) / tile, (sheer(S(p.y)) - BAND_TOP - p.z) / BAND_H
    if mode == "num":
        return _strip(p, NUM)
    if mode == "badge":
        return _strip(p, BADGE)
    if mode == "cowlmark":                           # one mark over the whole conforming strip, reads left to right
        s0, s1, z0, z1 = COWLMARK
        xc = OB_X if p.x > 0 else -OB_X
        s = S(p.y)
        u = (s - s0) / (s1 - s0) if p.x > xc else (s1 - s) / (s1 - s0)
        return u, (p.z - _zmap(z0)) / (_zmap(z1) - _zmap(z0))
    return None


def far_sources():
    """Silhouette at range: hull, collar, deck blocks, frame and its top, rail top bar, both outboards."""
    return ["Hull", "Collar", "Transom", "Aft_Lockers", "Aft_Frame", "Helm_Seat", "Helm_Cushions", "Console",
            "Windscreen_Frame", "Console_Hoop", "Fwd_Seat", "Bow_Locker", "Bow_Post", "Stern_Rail", "Outboard_P", "Outboard_S"]
