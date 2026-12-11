# The bar: effects, terrain and other visuals (critic input)

Judge in-game images of one visual (an effect, terrain, a prop, a UI piece) against its references. The game
is a modern naval RTS; the player mostly sees it at 300-600 m (RTS camera), sometimes at 100-200 m. Target
look: Anno 117 (clean, rich, believable, never toy-like). The task names the one question being asked.

1. **Believable against the references.** Size, shape, colour, timing and motion stages match the reference
   photos or video stills of the real thing at the same scale.
2. **No primitives or placeholders.** No raw boxes, spheres, flat cards with hard edges, solid-colour sprites,
   repeated identical puffs, or "cotton ball" smoke. Every visible part has a real texture made from reference.
3. **Reads at RTS range.** The key shape is clear at 300-600 m and does not vanish or turn into noise.
4. **Clean.** No hard sprite edges against geometry, no clipping through ships or land, no flicker or popping
   between frames, no floating parts, no things in impossible places (trees in water, buildings on cliffs).
5. **Fits the scene.** Lit like everything around it (no glowing where it should be shaded), sits on or in the
   water or ground correctly, scale consistent with the ships next to it.

Out of scope: anything the task does not ask about, lighting and sky unless asked, image compression.
