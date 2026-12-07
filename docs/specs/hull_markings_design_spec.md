# Hull markings spec: runtime decals (DDG-51, LCS 2, Type 054B)

Written 2026-12-06 by a Fable 5.2 spec pass from the reference photos (docs/reference/ddg51, lcs2, type054b).
Measured by pixel ratio against known features. Confidence: H = clear in photo, M = measured but oblique
or small, L = barely resolved or inferred. Station = metres from midships, positive forward; height =
centre above the waterline; lateral = offset for transom and deck marks. The game layouts in
`ships/markings/classes/*.tres` follow this, with heights adjusted to the model's real deck edge.

## Common rules
- Numerals sit level with the waterline; they do not follow the deck sheer.
- Project each decal along the local hull normal at its centre, so flare and tumblehome shape the text.
- "Max width" is the box the text must fit: shrink it horizontally for long numbers or names.
- Shadow direction is relative to the reader on both sides: lower right (forward-down on starboard,
  aft-down on port).

## US Navy style (`ships/markings/styles/usn_markings.tres`)
- Numerals: **Russo One** Regular (wide rounded-rectangle 0 and 8). Fallback Saira Bold.
- Names: **Archivo** Bold, expanded (photo: six letters of MUSTIN span about 2.7 m at 0.55 m high).
- Main: text off-white (232, 234, 232); shadow near-black (28, 30, 33), hard edge, solid extrusion,
  0.09 h right and 0.09 h down.
- Low-vis dark (LCS bow): text (88, 92, 96), thin edge (30, 32, 35) at 0.03 h lower right.
- Low-vis light (small stern / transom numbers): text (178, 182, 184), no shadow.
- Name: near-black (26, 28, 31), no shadow.
- Spacing: digit gap about 0.18 h.
- Wear: white dulled about 8 %, chipping 2-3 % at most mainly on lower edges, hull grit shows through
  at 10-15 %, low-vis marks more patchy (about 25 %).

## PLA Navy style (`ships/markings/styles/plan_markings.tres`)
- Numerals: **Saira** Bold 700 (square block digits). Names (if ever used): Noto Sans SC Bold.
- Text clean white (240, 242, 240); shadow black (20, 22, 26), 0.06 h right and down.
- Digit gap about 0.12 h. Very little wear: dull 3-5 %, no chipping, cleaner than US ships.

## DDG-51 Flight IIA
| Mark | Side | Station | Height | Lateral | Char h | Max w | Scheme | Conf. |
|---|---|---|---|---|---|---|---|---|
| Hull number | both bows | +60 | tops 0.9 below deck edge | – | 2.4 | 5.8 | Main | H |
| Hull number, small | both quarters | −74 | tops 0.3 below deck edge | – | 0.9 | 2.2 | Low-vis light | M |
| Name | transom | – | about 58 % up the transom | 0.5 to port | 0.55 | 5.0 | Name | M |

## LCS 2 Independence
| Mark | Side | Station | Height | Lateral | Char h | Max w | Scheme | Conf. |
|---|---|---|---|---|---|---|---|---|
| Hull number | both bows | +56 | top 0.5 below the knuckle | – | 2.4 | 4.0 | Low-vis dark | L-M |
| Hull number | transom | – | about 2.3 below flight-deck edge | about 1 to port | 1.2 | 2.2 | Low-vis light | M |
| Flight deck | – | – | – | – | – | – | none: the photos show no deck number | M |

## Type 054B (545 Luohe)
| Mark | Side | Station | Height | Lateral | Char h | Max w | Scheme | Conf. |
|---|---|---|---|---|---|---|---|---|
| Hull number | both bows | +58 | tops about 1.2 below deck edge | – | 2.6 | 5.8 | Main | H |
- No ship name anywhere on hull or transom in the photos; no stern number. A possible deck number aft
  is illegible (L), so none is painted.

## At RTS distance
- 150-600 m: only bow numbers read; the black shadow matters more than the font.
- The LCS number is nearly invisible beyond about 150 m, as on the real ship; do not boost it.
- About 30 m: transom name, small stern numbers and wear become visible.
