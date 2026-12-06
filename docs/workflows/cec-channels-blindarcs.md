# CEC / NIFC-CA, fire-control channels & superstructure blind arcs

Use when gating AAW engagements on radar horizon and Cooperative Engagement Capability (CEC / NIFC-CA) datalink connectivity, enforcing per-ship fire-control uplink/illuminator caps and VLS ripple cadence, evaluating ship-relative superstructure blind arcs on SeaRAM, CIWS, and SPG-62 mounts, or testing jammed fleet deconfliction.

## The pieces

| File | What it holds |
|---|---|
| `sensors/link/cec_rules.tres` (`CecRules`) | opt-in master gate (`EnforceHorizonAndChannels`, `false` by default), `CecMinLinkShare`, `DefaultShipRadarHeightM`, `DatalinkJamResistance`, `AllowAirborneRelay`, per-ship channel caps (`DdgMaxTerminalIlluminators = 3`, `DdgMaxActiveUplinks = 12`, `VlsRippleIntervalSec = 1.5 s`, `TerminalIllumSeconds = 10 s`), and mount blind-arc half-widths (`AftSeaRamMaskHalfDeg`, `AftCiwsMaskHalfDeg`, `FwdCiwsMaskHalfDeg`, `FwdIlluminatorMaskHalfDeg`, `AftIlluminatorMaskHalfDeg`) |
| `sensors/link/CecNetwork.cs` | `CanFireControl` / `CanFireControlAt`, `HasLocalSensorTrack`, `AreConnected` (direct `Link16.CanExchange` or 1-hop airborne `Helicopter` / `Aircraft` relay with `Ew.RangeShare >= CecMinLinkShare`), and `DatalinkShareAt` |
| `weapons/FireControlChannels.cs` | per-ship channel tracker (`FireControlChannels.For(ship)`): tracks active midcourse uplinks, terminal SARH illuminators, VLS ripple cooldown, autonomous active-seeker uplink/illuminator release, and earliest-TTI saturation queueing |
| `weapons/BlindArcs.cs` | ship-relative horizontal exclusion wedges (`BlindWedge`, `0° = bow` clockwise), `RelativeBearingDeg`, `IsMasked`, and `AvailableIlluminatorsForTarget` (SPG-62 masking/damage) |
| `weapons/sm6/Sm6VlsLauncher.cs` | opt-in `CecRules.EnforceHorizonAndChannels` gate: calls `CecNetwork.CanFireControl`, allocates `FireControlChannels`, orders engagements by earliest TTI, and partitions `_committedByShip` / `_resolvedByShip` via `CecNetwork.AreConnected` |
| `weapons/PointDefence.cs` | opt-in `CecRules.EnforceHorizonAndChannels` gate in `CanEngage`: checks `BlindArcs.IsMasked`, local mount horizon, and `Sight.LandBetween` |
| `weapons/ciws/CiwsMount.cs` | opt-in `CecRules.EnforceHorizonAndChannels` gate in `AcquireLocalTarget`: checks `BlindArcs.IsMasked`, local mount horizon, and `Sight.LandBetween` |
| `dev/cec/CecSelfTest.cs` | headless verification (`--cec-selftest`) and `.tres` field filler (`--cec-fill`) |

All settings appear on the Tuning screen (F1) under **Sensors** (`CEC / NIFC-CA · Fire-Control & Channels`) with a live `IReadout` showing enforcement state, channel caps, blind arcs, and per-ship live uplink/illuminator counts.

## Horizon, CEC Engage-on-Remote & fleet deconfliction

1. **Own-Ship Fire Control:** A shooter holds a threat locally when at least one working radar mount (`ShipRadar.Working` / `DamageSystem.IsUp`, respecting `EmconController` silence, blink cycles, and sector blanking) has the threat inside `[MinRange, MaxRange]`, above `VisionRules.Horizon(radarHeight, threatAlt, SightBy.Radar)`, and unobstructed by terrain (`!Sight.LandBetween`).
2. **CEC Engage-on-Remote:** When the shooter cannot hold a threat locally (e.g., a sea-skimmer beyond ~30 km surface radar horizon or behind terrain), `CecNetwork.CanFireControl` checks whether any friendly `Ship`, airborne `Helicopter`, or `Aircraft` holds the threat locally and connects to the shooter via `CecNetwork.AreConnected`:
   - `Link16.IsUp` on both ends (and on any 1-hop airborne relay),
   - `Link16.CanExchange` (direct or 1-hop airborne relay when `AllowAirborneRelay` is true), and
   - `Ew.RangeShare(..., EwBand.Datalink, ...)` `>= CecMinLinkShare` at each endpoint.
3. **Partitioned Fleet Deconfliction:** Under `EnforceHorizonAndChannels = true`, `Sm6VlsLauncher` sums committed and resolved salvo counts only across ships where `CecNetwork.AreConnected(ownShip, otherShip)` is true. Ships whose Link 16 is off, damaged, in EMCON Alpha, beyond UHF horizon without a relay, or jammed below `CecMinLinkShare` no longer share committed counts and independently engage the same threat.

## Fire-control channels & superstructure blind arcs

- **ARH vs. SARH (`FireControlChannels`):**
  - Default active-seeker SM-6 (`SarhMode = false`) consumes 1 midcourse uplink (`MaxActiveUplinks`) while `!ActiveSeekerOn` and 0 terminal illuminators; once `Sm6Missile` enters `ActiveSeekerRange` (`ActiveSeekerOn = true`), its uplink is freed.
  - Semi-active mode (`SarhMode = true`) consumes 1 uplink during midcourse and 1 terminal SPG-62 illuminator (`MaxTerminalIlluminators`) inside `TerminalIllumSeconds`.
  - When channels or VLS ripple cadence (`VlsRippleIntervalSec`) are saturated, excess threats wait in a priority queue sorted by earliest Time-to-Impact (TTI).
- **Superstructure blind arcs (`BlindArcs`):**
  - Aft mounts (`SeaRAM`, `CIWS_Aft`, `SPG62_Aft_P`, `SPG62_Aft_S`) mask across a configurable forward wedge centered on `0°` bow (`±35°` default).
  - Forward mounts (`CIWS_Fwd`, `SPG62_Fwd`) mask across a configurable aft wedge centered on `180°` stern (`±35°` default).
  - Turning the ship (`45°` bow-off) rotates relative bearing out of the wedge and unmasks the mount.

## Adding things & tests

- **New fields on `CecRules`:** add `///` XML doc comments with a unit in brackets (`(0-1)`, `(m)`, `(s)`, `(deg)`), then run `-- --cec-fill` and commit `sensors/link/cec_rules.tres`.
- **Headless verification:**

```bash
godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --cec-selftest   # exit 1 on failure
godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --cec-fill       # write all fields to sensors/link/cec_rules.tres
```

- **Part A (Rules):** 50 km sea-skimmer horizon gating, MH-60R/P-8A CEC Engage-on-Remote, 1-hop airborne relay over UHF horizon, datalink jamming below `CecMinLinkShare`, EMCON Bravo/Alpha & terrain ridge masking, `FireControlChannels` ARH/SARH saturation + earliest-TTI queueing + 1.5 s VLS ripple, and `BlindArcs` bow/stern masking + 45° turn unmasking.
- **Part B (Live Ships, x8 time):** Two Blue DDGs + airborne MH-60R under `EnforceHorizonAndChannels = true`: OTH 50 km sea-skimmer engaged via CEC, drops to horizon-only when helo Link 16 turns off, and datalink jamming between the two DDGs triggers double-engagement of a single threat.
- **Part C (Opt-In Integration):** `EnforceHorizonAndChannels = false` backward compatibility, live `SeaRAM` blind-arc masking and unmasking on a 45° turn, live `CIWS_Aft` blind-arc masking/unmasking, and live VLS channel cap saturation queueing.
