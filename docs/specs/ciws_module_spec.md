# Mk 15 Phalanx CIWS Block 1B Design Spec

Follows `mount_modules_spec.md` section 0 (frame, rig, materials, map-vs-geometry rule, curves, LODs, checks). Root `CIWS`. Refs: `mounts/ciws/ref1_ciws.jpg` (front-port close-up: form authority), `ref2_ciws.jpg` (starboard-rear at sea: paint, radome barrel, yoke doors). **[P]** published, **[E]** scaled from the photos off the 4.7 m height.

**Real data [P].** M61A1 20 mm six-barrel gun, Block 1B barrels 1.98 m. Height 4.7 m. Elevation -25 to +85 degrees, train +/-150 degrees. About 6.2 t. Drum 1,550 rounds.

**What moves.** Ref2 shows the radome leaning aft with the gun raised, and the FLIR and drum tilted with it: radome, cradle, gun, drum and FLIR elevate. Only the turntable and the two yoke columns train.

**Overall [E].** Base ring dia 2.10; 2.04 wide over the yoke; yoke top Z 2.10; trunnion Z **1.95**; radome top Z 4.70 at level. **Swing radius 2.75 m** (radome crown at +85 degrees, pointing aft, sweeping Z 1.6 to 2.7). Barrel tip 2.20 at level. Radome reaches 1.47 forward at -25 degrees.

| Part | Node | Form | Size and position |
|---|---|---|---|
| Foundation ring | `CIWS` | Fixed stepped ring, flat outer lip, bolt border (bottom of ref1) | dia 2.10, Z 0 to 0.15; 24 bolts on a 1.96 circle |
| Turntable | Train | Low platter with chamfered rim | dia 1.95, Z 0.15 to 0.35 |
| Yoke columns (2) | Train | Faceted welded-plate columns: splayed foot with chamfered lower corners, top flat at the trunnion then sloping down aft. Outer face: two stacked rounded-corner doors with raised frames, hinges and dog latches, connector box low down (ref2). Front and rear edges: 5-6 U-handle steps on triangular brackets | X +/-0.62 to +/-1.02; foot Y -0.55 to +0.55 tapering to +/-0.35 at top; Z 0.35 to 2.10, falling to 1.60 at the aft edge |
| Cross saddle | Train | Dark sloped plate joining the column feet | top below Z 0.70 |
| Trunnion caps (2) | Elev axis | Round bolted bearing caps on the column outer faces | dia 0.34; axis through (0, 0, 1.95) |
| Gun cradle | Elev | Plate box frame with X-truss openings on the front-side panels (ref1), open rear frame showing gun drive and feed chute (ref2), bolted bearing ring around the barrel port | 1.05 wide, Y -0.55 to +0.55, Z 1.60 to 2.30 |
| Radome barrel | Elev | Riveted cylinder on a bolted base flange; two tall hinged doors and a square bolted panel to starboard; rings of U-handles and step brackets | dia 1.05, Z 2.30 to 3.65 |
| Radome dome | Elev | Smooth cylinder closed by a hemisphere; joint band with a wire handrail on stand-offs | dia 1.05, Z 3.65 to 4.70 |
| Barrel cluster | `CIWS_Barrels` | Six slim barrels, mid clamp, thick perforated muzzle restraint sleeve with six bores in its face | barrels dia 0.03 on a 0.11 circle (cluster 0.14); sleeve dia 0.20, last 0.75; Y +0.55 to +2.20 |
| Ammo drum | Elev | Fat banded drum under the cradle, axis fore-aft; faceted exit unit on its front with the belt chute curving up to the gun | dia 0.70, 0.90 long; centre (0, -0.05, 1.25) |
| FLIR | Elev | Bracket arm off the port side of the radome barrel; two-barrel sensor head, large upper lens, smaller lower lens | head 0.45 wide, 0.55 high; centre (-0.80, +0.05, 2.85) |

`CIWS_Barrels` origin (0, +0.55, 1.95) on the bore axis; spins about local Y. `CIWS_Muzzle_01` at (0, +2.20, 1.95), child of Elev (does not spin).

**Sweep checks.**
1. Radome vs yoke: the barrel (radius 0.525) passes between the column inner faces (X +/-0.62) at every elevation. Handles on its lower 0.5 m stand at most 0.07 proud (0.025 spare); check at +85 degrees.
2. At -25 degrees the radome base flange front edge drops to Z 2.02, between the columns; nothing on the turntable reaches it.
3. Drum vs base: lowest point is its front lower corner near -21 degrees, Z 0.83, against saddle 0.70 and turntable 0.35. At +85 degrees it swings forward and up (lowest Z 1.42).
4. FLIR vs port column: at +70 to +85 degrees the head passes aft of the column at Z 1.85 to 2.05; the sloped column top is there for this.
5. Ships keep 2.75 m clear above Z 1.5 and 2.25 m at gun height.

**Materials.** One 2048 set. Haze grey overall, including the radome barrel. Dome: ref2 shows grey, so the default is a slightly lighter, cooler grey (about sRGB 170/178/180), satin fibreglass, no brush texture, roughness 0.45; the white of ref1 is a material switch. Barrels and sleeve dark parkerised, soot at the muzzle. Black belt links with brass cases. FLIR pale grey with dark sensor glass. Yellow CAUTION placard on the port column foot (ref1), unique UVs.

**Geometry vs maps.** Geometry: U-handles, step brackets, door frames, hinges and latches over 25 mm, X-truss openings (real holes), handrail, sleeve perforations, belt as a ribbed strip. Maps: radome rivet rows, bolt borders, door gaskets, yoke weld beads, drum bands, belt links, stencils.

**Budget.** Near 14,000 triangles (yoke, doors and handles 3,600; radome 2,200; cradle 2,000; barrels 1,800; drum and feed 1,600; FLIR 1,400; base 1,400). 48 segments on radome and base ring. Far 600. `Fine_`: U-handles, step brackets, hinges, latches, handrail, cables, connector box, placards, cap bolts, belt.

**Open points.** Radome diameter (1.05) and bore-on-trunnion are the least certain [E]; confirm with one same-angle in-game comparison.
