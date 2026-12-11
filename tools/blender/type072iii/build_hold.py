# Type 072-III vehicle deck and stern dock fit-out (spec 6, 8): what is seen through the open bow and stern. The hold's
# deck, walls and deckhead are the hull cavity faces (build_hull.py); here: web frames, deck beams and girder, flood
# lights, vent trunks, corner ducts, fender rail, fire main and cable tray, power packs, catwalks, dock battens and skids.
# Everything hangs under the empty Interior_Hold, which ModelRig draws only while the bow or stern is open and the
# camera is within 250 m. Attach points for vehicles and landing craft; sea masks; the ballast control.
import math
import bpy
from mathutils import Vector
from shipkit.geo import Part, empty, root, under
from type072iiilib import (hold_hb, dock_floor, Z_TANK, Z_HEAD, Y_DOCK, Y_STERN, DOCK_HB, Y_FRAME_WL,
                           BALLAST_TRIM, BALLAST_SETTLE)

ROOT = root()
IH = empty("Interior_Hold", (0, 0, 0), ROOT)
IH["show_groups"] = "Bow,Stern"
IH["show_dist"] = 250.0

Y_FWD = Y_FRAME_WL - 0.3
fr = Part("Interior_Frames")
# deck beams every 2.4 m with a centre girder; web frames on the walls (all along: cheap boxes)
y = Y_DOCK + 1.2
beams = []
while y < Y_FWD - 0.5:
    beams.append(y); y += 2.4
for y in beams:
    hb = hold_hb(y) - 0.02
    fr.box((0, y, Z_HEAD - 0.21), (2 * hb, 0.18, 0.4), "M_HoldFrame")
    for s in (-1, 1):
        fr.box((s * (hb - 0.17), y, (Z_TANK + Z_HEAD - 0.4) / 2 + 0.01), (0.34, 0.15, Z_HEAD - 0.4 - Z_TANK), "M_HoldFrame")
y = Y_STERN + 1.6
while y < Y_DOCK - 0.5:                                          # dock frames and beams
    fr.box((0, y, Z_HEAD - 0.21), (2 * DOCK_HB - 0.04, 0.18, 0.4), "M_HoldFrame")
    for s in (-1, 1):
        fr.box((s * (DOCK_HB - 0.15), y, (dock_floor(y) + Z_HEAD - 0.4) / 2 + 0.01), (0.3, 0.15, Z_HEAD - 0.4 - dock_floor(y)), "M_HoldFrame")
    y += 2.4
fr.box((0, (Y_STERN + 0.6 + Y_FWD) / 2, Z_HEAD - 0.26), (0.3, Y_FWD - Y_STERN - 0.6, 0.48), "M_HoldFrame")   # centre girder
fr.build(parent=IH)

# fender rail (timber, 1.0-1.3), fire main (red, port, 3.6), cable tray (starboard, 4.0), corner ducts (0.6 dia)
pipes = Part("Interior_Pipes")
for s in (-1, 1):
    pts = [(s * (hold_hb(y) - 0.4), y) for y in (Y_DOCK, 36.0, Y_FWD - 0.4)]
    for (x0, y0), (x1, y1) in zip(pts[:-1], pts[1:]):
        L = math.hypot(x1 - x0, y1 - y0); yaw = math.degrees(math.atan2(-(x1 - x0), y1 - y0))
        pipes.box(((x0 + x1) / 2, (y0 + y1) / 2, 1.15), (0.2, L, 0.3), "M_Timber", yaw=yaw)
        pipes.cyl((x0 - s * 0.15, y0, Z_HEAD - 0.75), (x1 - s * 0.15, y1, Z_HEAD - 0.75), 0.3, "M_HoldWall", seg=10)
        if s < 0:
            pipes.cyl((x0 + 0.05, y0, 3.6), (x1 + 0.05, y1, 3.6), 0.06, "M_Red", seg=8)
        else:
            pipes.box(((x0 + x1) / 2 - 0.05, (y0 + y1) / 2, 4.0), (0.35, L, 0.08), "M_Fit", yaw=yaw)
    for k in range(13):                                          # duct outlet stubs every 4.8 m
        yy = Y_DOCK + 2.4 + 4.8 * k
        if yy > Y_FWD - 2:
            break
        x = s * (hold_hb(yy) - 0.55)
        pipes.cyl((x, yy, Z_HEAD - 0.95), (x, yy, Z_HEAD - 1.25), 0.18, "M_Black", seg=8)
for s in (-1, 1):                                                # vent trunks under the deck mushroom vents (Y +33)
    pipes.box((s * 4.3, 33.0, 3.99), (0.8, 1.2, 1.98), "M_HoldWall")
    pipes.box((s * 4.3 - s * 0.41, 33.0, 3.3), (0.02, 1.0, 0.6), "M_Black")
# hydraulic power packs and a control stand by the bow frame, chevrons on the sill (spec 6.2)
for s in (-1, 1):
    pipes.box((s * 3.7, 38.5, Z_TANK + 0.7), (0.8, 1.2, 1.4), "M_Fit", bevel=0.06)
    pipes.cyl((s * 3.7, 39.1, Z_TANK + 1.2), (s * 3.7, 43.0, Z_HEAD - 0.3), 0.05, "M_Black", seg=6)
pipes.box((3.4, 41.0, Z_TANK + 0.6), (0.5, 0.4, 1.2), "M_Fit")
pipes.build(parent=IH)

# flood lights under every second beam at X +/-2.4 (emissive)
lt = Part("Interior_Lights")
for k, y in enumerate(beams):
    if k % 2 == 0:
        for s in (-1, 1):
            lt.box((s * 2.4, y, Z_HEAD - 0.47), (0.5, 0.2, 0.12), "M_Light")
y = Y_STERN + 2.8
while y < Y_DOCK - 1:
    for s in (-1, 1):
        lt.box((s * 3.3, y, 3.05), (0.4, 0.2, 0.1), "M_Light")
    y += 4.8
lt.build(parent=IH)

# dock: catwalks with rail at Z 3.2, timber fender battens, skid battens on the floor, signal lights at the door
dk = Part("Interior_Dock")
for s in (-1, 1):
    dk.box((s * (DOCK_HB - 0.42), (Y_STERN + 0.6 + Y_DOCK) / 2, 3.15), (0.8, Y_DOCK - Y_STERN - 0.8, 0.1), "M_Grating")
    dk.box((s * (DOCK_HB - 0.82), (Y_STERN + 0.6 + Y_DOCK) / 2, 3.7), (0.05, Y_DOCK - Y_STERN - 0.8, 0.05), "M_Fit")
    for k in range(10):
        yy = Y_STERN + 1.2 + 2.7 * k
        dk.box((s * (DOCK_HB - 0.82), yy, 3.45), (0.05, 0.05, 0.5), "M_Fit")
    for z in (0.7, 1.5, 2.3):
        dk.box((s * (DOCK_HB - 0.1), (Y_STERN + 0.6 + Y_DOCK) / 2, z), (0.16, Y_DOCK - Y_STERN - 1.0, 0.22), "M_Timber")
    ys = (Y_STERN + 0.7, Y_DOCK - 0.3)
    z0, z1 = dock_floor(ys[0]) + 0.07, dock_floor(ys[1]) + 0.07
    L = ys[1] - ys[0]
    dk.box((s * 1.6, (ys[0] + ys[1]) / 2, (z0 + z1) / 2), (0.25, L, 0.12), "M_Timber",
           pitch=math.degrees(math.atan2(z1 - z0, L)))
    dk.box((s * (DOCK_HB - 0.1), Y_STERN + 0.8, 3.6), (0.2, 0.15, 0.2), "M_LightRed" if s < 0 else "M_LightGreen")
dk.build(parent=IH)

# ------------------------------------------------------------------ attach points (spec 10.2)
for k, (y, x) in enumerate([(y, x) for y in (28.0, 18.0, 8.0, -2.0, -12.0) for x in (-2.4, 2.4)]):
    empty("Veh_%02d" % (k + 1), (x, y, Z_TANK), ROOT)
for k, (y, x) in enumerate([(y, x) for y in (-20.0, -28.0) for x in (-2.4, 2.4)]):
    empty("Veh_Aft_%d" % (k + 1), (x, y, Z_TANK), ROOT)
for nm, y in (("Dock_Spot_1", -52.5), ("Dock_Spot_2", -38.8)):
    e = empty(nm, (0, y, dock_floor(y)), ROOT); e.rotation_euler = (0, 0, math.pi)

# ------------------------------------------------------------------ sea masks (no ocean surface inside the hold) and ballast
def mask(name, y0, y1, hx, z0, z1, **extra):
    wm = empty("WaterMask_" + name, (0.0, 0.5 * (y0 + y1), 0.5 * (z0 + z1)), ROOT)
    wm["half_x"], wm["half_up"], wm["half_fwd"] = round(hx, 3), round(0.5 * (z1 - z0), 3), round(0.5 * (y1 - y0), 3)
    for k, v in extra.items():
        wm[k] = v


mask("Hold_A", Y_DOCK, 36.0, 4.78, Z_TANK - 0.08, Z_HEAD)
mask("Hold_B", 36.0, Y_FRAME_WL, 2.98, Z_TANK - 0.08, Z_HEAD)
mask("Dock", Y_STERN + 0.4, Y_DOCK, DOCK_HB - 0.02, 0.12, Z_HEAD, wet_group="Ballast", wet_above=0.25)
bal = empty("Ballast", (0, 0, 0), ROOT)
bal["settle_m"] = round(BALLAST_SETTLE, 4)
bal["trim_deg"] = BALLAST_TRIM
bal["rate"] = 1.0 / 60.0                                          # a minute to ballast down
