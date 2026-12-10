# IRGCN Jet Ski (PWC) – Placeholder Design Spec

Written by a Fable 5.2 subagent from web references (2026-12-09). No IRGCN jet-ski photos were found; the colouring
is inferred. Items marked (est.) are estimates; hull figures, deadrise, top speeds and the wake-angle law are sourced.

Reference class: 3-seat performance runabout (Kawasaki Ultra 310 / Sea-Doo RXP-X 325).
Top speed 58 kn (30 m/s): stock flagships are governor-limited to 67-69 mph; ~70 kn needs a race tune.

## 1. Forms (origin = keel at transom, X forward, Y up; metres)
L 3.35, B 1.20, H 1.13 (keel to bar top), ~430 kg dry, static draft ~0.30 (est.).
- Deep-V hull: deadrise 22.5 deg at transom to ~40 deg at bow; two lifting strakes per side; hard chine with a 0.05 reverse-chine flat; keel rocker only in the forward 0.8.
- Bow raked, pointed, flared; stainless tow eye at X 3.25, Y 0.55.
- Sponsons: black fins on the aft chine, 0.60 x 0.08 x 0.10, X 0.15-0.75.
- Hood slopes up to the handlebar pod at X 1.95, Y 1.05; bars 0.72 wide; gauge binnacle; mirrors 0.12 x 0.07 at X 2.15, +-0.42.
- Seat 1.15 long (X 0.55-1.70), 0.42 wide narrowing to 0.28 at the front, top Y 0.78, stepped pillion.
- Footwells 0.24 wide x 1.3 long, floor Y 0.36, gunwale lip 0.15 above.
- Reboard platform X 0-0.50, Y 0.40, grab handle behind the seat.
- Intake grate 0.45 x 0.18 on the keel X 0.55-1.00; rideplate 0.45 x 0.32 X 0-0.45.
- Pump outlet 0.09 dia at X -0.05, Y 0.14; steering nozzle 0.16 long with reverse bucket above.
Attach points: Rider_Seat (hip X 1.05 Y 0.80), Rider_Stand (feet X 1.0 +-0.35 Y 0.36, hip Y 1.25; above 35 kn in chop),
Nozzle_Rot (X 0.02 Y 0.14, vertical axis, +-22 deg), Jet_Outlet (X -0.12 Y 0.14), Spray_Chine_P/S (on the chine, X 2.6 at hump
sliding to X 1.0 at full plane), Spray_Bow (X 2.9 Y 0.25), Slick_Origin (X 0 Y 0).
Budget ~10k tris, far LOD ~1.2k, one 1k texture set. Mirrors and tow eye are fine parts.

## 2. Materials (sRGB)
- Topsides gelcoat: matte haze grey #7B8287, roughness 0.45 (alt: sand #B3A07A with olive #585E42 blotches). Normal: hood seam, fuel cap, panel breaks. Roughness: salt streaks, scuffed gunwales, footwell wear.
- Bottom: charcoal gelcoat #23262A, roughness 0.30, fine keel scratches, faint waterline scum band.
- Seat vinyl #1B1C1E, roughness 0.60, stitch lines and pebble grain.
- Traction mats (EVA) #2C2E30, roughness 0.90, diamond groove normal.
- Plastic (sponsons, pod, bumper strake) #17181A, roughness 0.50, sun-chalked to 0.7 on top.
- Stainless #C9CBCD metallic 1 roughness 0.30; cast aluminium rideplate/nozzle #8E9194 roughness 0.55, pitted.
- Small flag decal on both fairing sides (unverified).

## 3. Running attitude (all est.; Fr = v/sqrt(gL), 5.7 m/s = Fr 1)
| Regime | Speed | Trim | Notes |
|---|---|---|---|
| Displacement | 0-6 kn | 1-2 deg bow-up | whole bottom wetted, squats ~0.05 |
| Hump | 7-14 kn (peak ~10) | 8-12 deg bow-up | stern dug in, bow 0.4 clear, most wave-making |
| Planing | > 16 kn | 4-5 deg at 20 kn, 2.5-3 deg at 58 kn | wetted keel 60% L -> 25-30% L; rises ~0.15 |
Turns: leans in, 10-15 deg gentle, 30-40 deg hard carve, loses 30-40% speed, min radius 4-6 L.
Waves: above 30 kn in 0.3 m chop, pitch +-2-4 deg at 2-3 Hz, 0.1-0.3 s airborne skips; each re-entry fires a bow burst.
Off 0.5 m+ waves it jumps up to 0.5 m and lands stern-first.

## 4. Wake and spray (B = 1.2 m)
- V wake: Kelvin 19.5 deg only below Fr 0.5 (< 6 kn). Above, half-angle ~0.20/Fr rad: 11 deg at 11 kn, 4 deg at 30 kn,
  ~2.2 deg at 58 kn. At speed a needle: two thin foam-edged ridges almost parallel to the track, ~8 m apart at 100 m astern,
  height <= 0.15 m. Foam edges fade in 3-5 s; swell lines last ~15 s.
- Slick: flat aerated white ribbon from the transom, 1 B wide at the stern, 2-2.5 B by 10 L. Opaque white ~2 s, streaky pale
  turquoise to ~8 s, gone by 15 s. From 5 kn, full above 16 kn.
- Jet tail: hump (7-14 kn) nozzle buried -> boiling mound 0.3 high, 1-1.5 L long. Planing: low flat V-trough plus hump
  0.3-0.6 m high at 1-2 L astern, longer (to 4 L) and lower with speed. Tall only when the nozzle is unsubmerged (skips,
  launch, hard turns): 1-1.5 m burst for 0.3 s. Optional VisibilitySpout (default off): thin 2-3 m arc landing 3-5 m astern.
- Chine spray sheets: thin glassy sheets breaking to droplets. Hump: 0.5 high, 1 B out near the bow. Planing: 0.2-0.4 high,
  0.5-1 B out, origin sliding aft to mid-seat; nearly invisible beyond 150 m.
- Bow burst: only on wave re-entry, 1-1.5 m high, 2-3 B wide, 0.4 s.
- Turn fan: above 20 kn with bank > 25 deg. Curved sheet from the inside chine thrown to the outside of the turn, 2-3.5 m
  high, 4-8 m out, densest effect on the craft; lasts while carving, leaves a crescent foam patch for 6-10 s.

## 5. Reviewer checks
- Scale: rider (1.75 m) over half the hull length; seated head ~1.55 m above water. If it reads as a boat it is too big.
- Any Kelvin-style 19 deg V above 15 kn is wrong.
- A permanent tall plume at full speed is wrong unless the spout is on.
- Spray streaky, directional, sheet-like, falling within 1 s; no cotton-wool puffs or hanging smoke.
- Chine spray must not hide the hull; the turn fan clearly taller than the rider.
- Hull rides on its aft third at speed, forefoot clear; no level floating at 58 kn.
- Foam ribbon follows the curved track.
- Matte topsides against a glossier bottom; no uniform plastic sheen.

## Sources
- https://www.jetdrift.com/rxp-x-325-review/ ; https://www.jetdrift.com/kawasaki-ultra-310r-review/
- Rabaud & Moisy, "Ship wakes: Kelvin or Mach angle?" https://arxiv.org/pdf/1304.2653
- https://www.jetdrift.com/why-do-jet-skis-shoot-water-up/ ; https://www.steveninsales.com/jet-ski-spray-water/
- https://www.globalsecurity.org/military/world/iran/swarming.htm ; https://www.navalnews.com/naval-news/2021/12/iran-boosts-ircg-navy-swarm-attack-capabilities/
