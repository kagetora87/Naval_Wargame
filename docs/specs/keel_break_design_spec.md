# Keel break from an under-keel blast: design spec

Written by a Fable 5.2 subagent from the ask and public sources (2026-12-09). Every number is a tunable start
value in `ships/keel_break_settings.tres` (Tuning screen). Ask (Takeru): "graphics of a ship that has been hit by a
massive underwater explosion, causing it to rise out of the water slightly from the center of its keel which has
just snapped as from an underwater torpedo."

Confidence: text sources only, no footage. Bubble numbers from standard formulas; lift, angles and whipping are
estimates from the physics, pushed slightly for readability.

## 1. What really happens
A Mk 48 (about 300 kg warhead) detonates a few metres under the keel. The gas bubble grows to about 10 m radius in
about 0.6 s and collapses at about 1.3 s. The expanding bubble lifts midships while the ends lag, so the hull hogs.
On collapse the support vanishes and a water jet punches up; midships drops into the hole and the hull sags into a
V with its back broken (ex-HMAS Torrens, ROKS Cheonan).

## 2. Timeline (140 m frigate)
| t (s) | Stage | Ship |
|---|---|---|
| 0.00-0.05 | Shock | Whole hull jolts up 0.2 m |
| 0.05-0.6 | Hog (lift) | Midships rises to peak; halves rotate ends-down; crease appears |
| 0.6-0.9 | Hang | Brief hold at peak, ends still dropping |
| 0.9-1.6 | Drop | Midships falls through the original waterline; hog flips to sag |
| 1.6-5 | Slam and whip | Overshoot below the waterline, 2-3 damped oscillations |
| 5-40 | Flooding sag | V deepens steadily; deck at the break awash at about 20-30 s |
| 40+ | Hand-off | Existing sinking logic |

## 3. Numbers
| Parameter | 140 m frigate | Scaling |
|---|---|---|
| Peak midships lift | 3.0 m | x (140/L), clamp 1.5-4.5 m |
| Hog angle per half | 2.5 deg | x (140/L) |
| Time to peak | 0.6 s | fixed |
| Drop overshoot | 1.5 m below rest | x (140/L) |
| First sag angle per half | 3 deg at about 1.6 s | x (140/L) |
| Whip frequency | 1.4 Hz | 200/L Hz, clamp 0.8-2 |
| Whip amplitude | +-0.8 deg per half | x (140/L) |
| Whip decay | time constant 0.8 s | x sqrt(L/140) |
| Late sag per half | 3 to 10 deg over 5-40 s, ease-in | duration x sqrt(L/140) |
| Settle at break | 1.5 m to 5-6 m (main deck awash) | to the class's freeboard |

- Pivot at the keel during the hog (gap opens at deck level); slides to main-deck level during the drop.
- Blend zone 4-6 m, no longer. Superstructure blocks are never bent.
- Fast ease-out up, gravity-like fall, no symmetric sine. 3-5 deg roll and 1-2 deg per-half yaw after the drop.
- A 260 m LHA would realistically barely crease: show lift and whip, make the late sag a per-class setting.

## 4. Water around the hull
- Hog: red underbody shows amidships; thin white sheets stream down both sides for 0.3-1.5 s with a foam fringe;
  small slaps at bow and stern as the ends dip (about 0.6 s).
- Drop and slam (1.4-1.8 s): flat spray fans thrown outward from both sides along midships, 15-25 m high, 30-40 m
  out, mist lingering 3-4 s. A foam ring expands from the hull.
- Break boil (2-40 s): 30-40 m churning foam patch on the break, pulsing upwellings every 1-2 s, grey-white steam
  and smoke from the gap.
- Deck awash (20 s on): water over the deck at the break as the V deepens.

## 5. The break
Main cue at RTS range: the kink in the sheer line and masts tilting together then apart; exposed red underbody; foam
boil and smoke at the break. A dark gap matters close up.

## 6. What a player must notice
1. The middle jumps up and red hull shows. 2. The ends droop: bent, not just lifted. 3. It falls back hard with
spray flung sideways. 4. It is now a V with boiling foam. 5. The V keeps deepening and the middle goes under.

## 7. Don't
Don't lift more than about 3% of L or hold the peak past 0.3 s; no long blend zone or more than 3 whip cycles
(rubber); don't mirror both halves exactly; don't fold into a deep V instantly; hull motion leads the column.

Sources: HMAS Torrens (DE 53) and ROKS Cheonan sinking (Wikipedia); DST Group RR-0451 (bubble/whipping).
