# The bar: ship models (critic input)

Judge in-game images of one ship against its reference photos. The game is a modern naval RTS; the player
mostly sees ships at 300-600 m (RTS) and sometimes at 100-200 m. Target look: Anno 117 (clean, rich,
believable, never toy-like).

1. **Matches the references.** Silhouette, proportions, named forms and layout match the photos at the same
   angle (side-by-side and overlay images). Exact variant and fit shown in the photos. Mast, stacks, sensors,
   boats, cranes, guns or sockets in the right places and at the right sizes.
2. **No primitives.** No raw box, cylinder, sphere or plane standing in for a real part. Every visible part is
   the named form it really is (faceted deckhouse, flared funnel cap, lattice mast, real boat hull).
3. **Real textures.** Every surface has a real material: plating seams, non-skid on decks, louvres, weathering,
   rust and soot where the real ship has them. No flat untextured colour, no placeholder, no stretched or
   smeared texture, no visible tiling repeat at RTS range.
4. **Values read at RTS range.** The big masses and identifying features read at 300-600 m; decks are clearly
   darker than the sides (about 0.4x); arrays, windows and boot top read as separate bands. The ship does not
   melt into one grey mass.
5. **Clean geometry.** No clipping, z-fighting (flicker, striped faces), gaps or seams between parts, floating
   parts, parts sunk through decks, faceted curves on round forms, or creases and dark slivers along the hull.
6. **Water line.** No hull showing through the water (turquoise or cyan glow, shards or bright sheets at or
   below the waterline); boot top straight and continuous.
7. **Markings.** Hull numbers, names and deck markings in the right places, the right way round on both sides,
   crisp, not mirrored or doubled.
8. **Moving parts.** In the rig shots (doors, hangars, elevators, booms, mounts trained), every part moves as
   the real one would, opens fully with nothing passing through structure, and leaves no hole or
   see-through gap behind it.
9. **Far view.** The far shot still shows a believable ship silhouette (far LOD), with no part popping out or
   missing that the RTS shots show.

Out of scope: bridge interiors and consoles (never modelled), lighting, sky, ocean look and weather, image
compression, and empty weapon sockets that are named as empty in the task.
