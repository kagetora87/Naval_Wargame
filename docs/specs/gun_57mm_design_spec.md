# 57 mm Gun: Firing, Flight and Effects Design Spec

Scope: look and behaviour of the LCS 57 mm gun, for a camera mostly 300-1500 m away with close-ups at 10-40 m. Numbers are tagged **[P]** published (US Navy fact file, NavWeaps, BAE, for the Mk 110 / Bofors 57 Mk3 with 3P ammunition) or **[E]** our estimate. No lethal radius or time of flight is public, so everything about burst effects is [E].

Role: a small-boat killer. It shreds boats with airbursts and does very little to a real ship.

## Reference data

| Item | Value |
|---|---|
| Muzzle velocity | 1,035 m/s [P] |
| Rate of fire | 220 rounds/min, 0.27 s apart [P] |
| Range | 17,000 m max, about 8,500 m effective [P] |
| Projectile | 57 mm x 0.31 m, 2.4 kg, 0.45 kg explosive [P] |
| Fragments | more than 8,000 pre-formed [P] |
| Dispersion | 0.4 mrad, i.e. 3.4 m at 8,500 m [P] |
| Ready rounds | 120, about 33 s of continuous fire [P] |
| Time of flight | about 5 s to 4,000 m, 16 s to 8,500 m [E] |

## 1. Muzzle

- **Flash [E]:** a white-yellow spike 2.0 m long and 0.7 m wide, with a 1.0 m ball at the muzzle. It lasts 0.04 s (2-3 frames), with no lingering fire. At 800 m it reads as a single bright blink.
- **Light [E]:** a warm white point light with 12 m range, 0.05 s long. It lights the mount and foredeck only.
- **Smoke [E]:** a pale grey puff, 1 m at birth, growing to 3 m, peak opacity 0.25, gone in 1.5 s, drifting with the wind.
- **Blast [E]:** a refraction ring expanding to 3 m radius in 0.08 s, for close-ups only. No water ring, because the muzzle is about 10 m above the sea. Optional faint spray kick-off from a wet deck within 4 m.
- **Bursts:** the default is 5 rounds (1.1 s). Each shot gets its own flash. The smoke puffs merge into one thin haze about 5 m long that clears 2 s after the last shot. Rounds in flight are about 280 m apart.

## 2. Round in flight

- **The round itself:** 3P has no tracer, so nothing is drawn. The only cue is the trail.
- **Shimmer trail [E]:** a screen-space refraction ribbon behind the round. It is 0.4 m wide at the head, widening to 1.2 m at the tail, and 90 m long (about 0.09 s of flight). Each point fades in 0.25 s. No colour and no smoke.
- **Refraction strength:** up to 3 px of offset at the head, falling to 0 at the tail.
- **Readability at 800 m:** one pixel covers about 0.9 m there, so a true-scale trail disappears. Clamp the ribbon to at least 1.5 px wide on screen and keep the offset in pixels, not metres. Fade the whole effect out beyond 2,500 m camera distance. It should look like a needle of wobbling air, never a white line.

## 3. Airburst on a 9 m small boat (all [E])

- **Stand-off:** the round bursts 5 m short of the boat (range 3-8 m) and 2-4 m above the water.
- **Flash:** 1.2 m, orange-white, 0.05 s.
- **Smoke:** a dark grey puff, 1.5 m growing to 4 m, fading in 3 s.
- **Fragment cone:** points forward along the flight path, 70 degrees total angle. It is damaging out to 15 m and splashes cosmetically out to 40 m.
- **On the water:** an elliptical peppered patch about 20 x 10 m with 150-300 pin splashes, each 0.2-0.5 m high. They appear over 0.15 s, sweeping away from the burst, and are gone in 0.6 s.
- **On the boat:** 20-60 small sparks and holes of 1-3 cm in one frame, plus chips of debris and a little grey dust. Decals show in close-ups only.
- **Kill count:** one good burst wounds the crew and may stop the engine. 2-4 close bursts disable the boat (dead in the water, smoking, possible fuel fire). In practice that is one 5-round burst inside about 4,000 m and 2-3 bursts at 8,000 m.

## 4. Hit on a frigate-size ship

Uses the impact or short-delay fuze.

- **Flash [E]:** 1.5 m, 0.05 s.
- **Smoke [E]:** a grey puff, 2 m growing to 5 m, fading in 3 s, with a few sparks.
- **Hole:** 0.1-0.3 m, with a scorch mark about 1 m across.
- **Fire:** none normally. Suggest a 5% chance of a small, short fire [E].
- **Damage [E]:** about 10% of a 9 kg Hellfire-class warhead hit (the explosive fill is roughly a tenth). Each hit damages one compartment or one exposed item such as a sensor or weapon. It does not threaten the hull. Sinking a frigate with this gun should take hundreds of hits.

## 5. Misses (all [E])

- **Shell into the sea:** a thin white column 4 m high and 1.5 m wide. It rises in 0.3 s and collapses by 1.2 s, leaving a 3 m foam ring for 3 s. At a shallow angle, add a 6 m forward skip of spray.
- **Airburst over open water:** the same flash, puff and peppered patch as section 3, with no sparks.

## 6. Mount behaviour

- **Slew:** train 57 deg/s, elevation 44 deg/s, limits -10 to +77 degrees [P].
- **Recoil [E]:** the barrel moves back 0.30 m in 0.05 s and returns in 0.15 s, which fits inside the 0.27 s cycle. The mount does not rock.
- **Cases:** brass cases 0.44 m long are ejected forward through the mount front [P]. Draw them only when the camera is within 60 m [E]. Each tumbles about 3 m ahead, bounces on the deck and disappears after 4 s.
- **Reload:** after 120 rounds the gun pauses to reload. Suggest 60 s [E].

## 7. Inspector settings

| Setting | Default | Source |
|---|---|---|
| Muzzle velocity | 1,035 m/s | P |
| Rate of fire | 220 rounds/min | P |
| Effective / max range | 8,500 / 17,000 m | P |
| Dispersion | 0.4 mrad | P |
| Train / elevation rate | 57 / 44 deg/s | P |
| Ready rounds | 120 | P |
| Burst length | 5 rounds | E |
| Flash length / duration | 2.0 m / 0.08 s (0.04 s fell between frames) | E |
| Muzzle smoke opacity / life | 0.25 / 1.5 s | E |
| Trail length / linger | 90 m / 0.25 s | E |
| Trail refraction / minimum width | 3 px / 1.5 px | E |
| Burst stand-off | 5 m | E |
| Fragment cone angle / damaging reach | 70 deg / 15 m | E |
| Bursts to disable a small boat | 3 | E |
| Ship hit damage relative to Hellfire | 0.10 | E |
| Recoil length / return time | 0.30 m / 0.15 s | E |
| Case draw distance | 60 m | E |
