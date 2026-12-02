# Landmass Design Spec: Modern Naval RTS

Look bar: the Anno 117 coastline reference. Warm grey-tan fractured rock dropping straight into slate-blue water, muted olive grass on the tops, dark tree clumps in hollows, hazed blue-grey islands on the horizon. Temperate-Mediterranean, slightly dry, never saturated.

Map 32 x 32 km, 8 m height texels (4096²), land about 20% of area. Colours are sRGB albedo; names are Poly Haven CC0 candidates, to be confirmed on download.

## 1. Landmass layout

| Landmass | Footprint | Peak | Character | Role |
|---|---|---|---|---|
| A "Massif" | 10 x 6 km | 900 m | One main ridge, cliffed windward coast, large lee harbour | Start base 1 |
| B "Twin" | 8 x 5 km | 650 m | Two summits joined by a 120 m saddle, deep ria between | Start base 2 |
| C "Table" | 5 x 4 km | 380 m | Tilted plateau, cliffs all round, one landing | Central objective |
| 4–6 islets | 0.2–1 km | 40–150 m | Bare rock, skirts of stacks | Minor objectives, sightline blockers |

- A and B sit in opposite corners, 14–18 km apart; C is near the centre. Channels between landmasses are at least 2 km wide and 40 m deep.
- **Coastline by length:** 55% cliffs (20–150 m, 60–85°), 25% low rocky shore (5–20 m steps and ledges), 12% beaches (pocket beaches 150–600 m long at valley mouths), 8% coves and harbours.
- **Harbours:** one per start base. Mouth 400–800 m, basin 1–1.5 km, depth 15 m or more within 100 m of the quay line, sheltered by a headland.
- **Mountain forms:** a main ridge with asymmetric flanks (30–40° one side, 15–25° the other); secondary spurs every 600–1,200 m running down to headlands; erosion gullies 20–80 m wide feeding V-valleys; scree fans (30–35°) under every cliff band; 2–3 cliff bands per mountain, 30–120 m high; one cirque-like bowl on A; summit rock knolls. No cones, no domes, no even-width ridges.
- **Buildable land** (slope under 4°, less than 3 m relief per 100 m): coastal benches 10–40 m above sea behind each harbour (A and B: 1.2 x 0.8 km each), C's plateau top (1.5 x 1 km), and 4–6 smaller terraces of 300 x 300 m at valley floors and saddles for objectives. Flats are erosion-masked and blended over a 100 m or wider margin so they do not read as stamped pads.

## 2. Texture layers

All 2K–4K sets with albedo, normal, roughness, AO and height, height-blended at transitions. Each layer is tiled at two scales (about 4 m and 40 m) with macro-variation to stop repetition.

| Layer | Material (candidates) | Albedo | Placement rule |
|---|---|---|---|
| Cliff rock | Fractured, bedded grey-tan limestone/schist: `rock_face_03`, `cliff_side`, `rock_06` | 150,140,125 with ochre staining to 170,150,115 | Slope over 42°; triplanar |
| Slab / ledge rock | Weathered rock with lichen: `aerial_rocks_02`, `rock_boulder_dry` | 135,130,118 | Slope 30–42°, convex curvature, summits above 500 m |
| Scree | Angular loose stone: `aerial_rocks_04`, `rocks_ground_05` | 160,152,138 | Slope 28–36° below cliff bands, high deposition |
| Grass | Short tufted turf: `aerial_grass_rock`, `leafy_grass` | 95,108,60 | Slope under 25°, 10–450 m, moderate flow |
| Dry grass / maquis | Straw-olive ground with low shrub: `sparse_grass`, `dry_ground_01` | 140,130,80 | Slope 15–32°, sun-facing aspect, low flow, ridge crests |
| Dirt | Compact brown earth with stones: `rocky_trail`, `brown_mud_leaves_01` | 110,90,68 | Gully floors, road verges and cut/fill, under trees |
| Beach sand | Pale coarse sand with shell grit: `coast_sand_01`, `aerial_beach_01` | 200,185,155 | Slope under 8°, 0.5–4 m above sea, within 80 m of shore, concave coast |
| Wet sand / wet rock | The same sets darkened 35–45%, roughness 0.15–0.3: `coast_sand_rocks_02` on rocky shore | 105,98,85 | −0.5 to +1.5 m, the tidal and swash band |
| Seabed | Sand ripples in bays, dark rock and weed off cliffs: `sand_01`, `mossy_rock` | sand 170,165,135; rock 60,70,60 | Below −0.5 m; sand where slope is under 10°, rock elsewhere |

**Palette by zoom.** Close up, the full texture shows, with normal and roughness carrying the cracks, grit and blades. At strategic zoom each layer fades (from about 3 km camera distance) to its mean colour, modulated by a baked 2 m/px macro colour map that includes AO, flow streaks and aspect tint, so the island reads as tan-grey rock, olive tops and dark green patches, as in the reference's background islands. Land saturation stays under 35%. Aerial haze pulls distant land towards 130,150,170 at 20 km or more. No layer may read as a flat colour or show tiling at any zoom.

## 3. Shoreline

- **Wet band:** a continuous dark, glossy band from −0.5 to +1.5 m on every coast, feathered by noise, plus a thin salt and algae line (dark olive, 50,55,40) on rock at 0–0.5 m.
- **Cliff foot:** never a clean intersection. Scanned boulder and stack meshes (1–12 m) are scattered in a band 10–40 m wide and half submerged, with foam from the water system at the contact line. Wave-cut notches and ledges at 1–3 m.
- **Beaches:** dry width 15–40 m, foreshore slope 3–6°, backed by a 1–3 m berm with dry grass and then maquis. Pebble patches at the ends where they meet rock.
- **Underwater shelf:** off beaches, a gentle shelf to −10 m over 150–300 m, with the water tinted turquoise-green (about 70,130,125 over sand at −2 m), darkening to the open-sea slate blue (30,55,80) by −12 m. Off cliffs, depth reaches 20 m or more within 50 m and the water stays dark right to the rock, as in the reference. Seabed is visible down to about −8 m.
- The height texel edge is hidden by a shoreline detail mesh and displacement; the waterline must not show stair-steps at deck-level view.

## 4. Roads

| Type | Carriageway | Shoulders | Max grade | Min curve radius |
|---|---|---|---|---|
| 2-lane asphalt | 7.0 m (2 x 3.5 m) | 1.0 m gravel each side, 9 m total | 8% (10% for under 200 m) | 30 m, 12 m at hairpins |
| Gravel track | 3.5–4 m | none, soft edge | 14% | 10 m |

- **Network:** on each landmass a coastal trunk road links harbour, base bench and main beaches. One mountain road climbs to a summit or ridge objective (radar or SAM site) with 6–12 switchbacks stacked on a spur. Gravel tracks branch to minor terraces and lighthouses. Roughly 25 km of asphalt and 15 km of track in total.
- **Terrain fit:** roads follow contours. The heightmap is flattened under the ribbon to a crossfall of 2.5%, with cut slopes (45–60°, exposed rock or dirt) uphill and fill slopes (about 34°, dirt and scree) downhill, blended over 6–15 m. Gullies wider than 15 m get a short concrete bridge or culvert, and one short rock cutting is allowed per mountain road.
- **Surface:** worn mid-grey asphalt (`asphalt_02` / `asphalt_04`, about 75,75,78) with patches, cracks and edge break-up through decals. Markings are a faded white dashed centre line (3 m dash, 9 m gap, 12 cm wide) and solid edge lines, solid centre on hairpins. Guardrails on the outside of exposed bends. Tracks use `gravel_road` or `dirt_road` with two wheel ruts and a grass centre strip.
- **Far view:** from 5 km upwards roads thin to a pale line 1–2 px wide, baked into the macro colour map, without aliasing or shimmer.

## 5. Trees and vegetation

| Species | Height | Where | Colour |
|---|---|---|---|
| Aleppo / stone pine | 8–18 m | Lee slopes and valleys, 20–400 m, slope under 30° | 50,70,42 |
| Holm oak | 6–12 m | Gullies and high-flow hollows, mixed 30% with pine | 45,62,38 |
| Italian cypress | 10–20 m | Accents along roads and near bases, groups of 3–10 | 35,52,35 |
| Maquis shrubs (juniper, lentisk, broom) | 0.5–3 m | Slope 15–35°, forest edges, cliff tops | 80,92,55 |

- **Density:** "here and there", so tree cover is 10–15% of land. Clumps of 0.5–5 ha, driven by a flow map, lee aspect and noise, with 150–300 stems/ha at the core thinning to 20/ha at the edges. No trees above 450 m, on slopes over 32°, within 30 m of the wet band on exposed coasts, or inside buildable flats (edges only). Shrubs at 200–600/ha in maquis zones.
- **LOD:** full mesh to 300 m, simplified to 1.2 km, impostors to 6 km. Beyond that, canopy colour and a slightly raised normal are baked into the macro map so forests remain dark, soft-edged patches with no popping across the hand-over.

## 6. Checks for the critic

1. **Silhouette:** at 60 km and at deck level the skyline is irregular (ridges, spurs, knolls), with no cones, lumps or uniform noise.
2. **Erosion:** gullies, fans and valleys are visible and run downhill coherently, and the flats do not look stamped.
3. **Rock:** cliffs show bedding and fracture detail in normal and roughness maps, with no stretching and no visible tiling at any zoom.
4. **Palette:** sampled rock, grass and tree colours fall within ±10% of the table and of the reference. Nothing is neon green or orange.
5. **Blends:** layer transitions are height-blended and ragged, never soft airbrushed gradients or hard contour lines.
6. **Waterline:** the dark wet band is present everywhere, with rocks and foam at cliff feet, turquoise only over shallow sand, and no stair-stepping or z-fighting.
7. **Roads:** smooth splines with no kinks, plausible grades, visible cut and fill, markings legible up close, and a clean thin line from far away. They never float or bury.
8. **Trees:** clumped and terrain-driven, not evenly sprinkled. They sit on the ground, and the LOD and impostor hand-over is invisible.
9. **Zoom continuity:** a sweep from 40 m to 60 km shows no popping, colour shift or loss of form, and far islands haze towards blue-grey as in the reference.
10. **Scale:** a ship beside a cliff, a road and a tree reads correctly (a 150 m destroyer against a 100 m cliff and 9 m road).
11. **Gameplay read:** harbours, base flats and objective terraces are identifiable at strategic zoom without UI.
