---
name: flight-rules
description: The rules for designing a craft, writing its flight plan and flying it through KSP AI Bridge, parachutes first -- each rule with why, from the flights flown -- plus a flight-plan template for a crewed hop and the numbers measured so far. Read it before designing a craft or writing a flight plan.
metadata:
  status: current -- a living document; a rule changes only with a flight that shows why
  owner: Chris
  written: 2026-12-02
---

# Flight rules -- design, plan, fly

**What this is.** The rules we fly by, drawn from the flights in the saves' flight logs and from
[`lessons-learned.md`](lessons-learned.md). Each rule says what to do, why (the flight or lesson that taught it) and
how to check it. Read sec. 1 and the checklist in sec. 6 before every flight.

**What this is not.** The record of what happened is each save's `flight-log.md`; the lessons, one by one, are in
[`lessons-learned.md`](lessons-learned.md). This file turns them into rules. Where a rule has not been flown yet it
says so.

> **The one rule above the others:** the crew's way down is decided on the pad and written into the flight plan before
> launch. It never waits on a tool call made during the flight (L11). Two crews were lost (Flights 2 and 4, both
> reverted) by breaking it.

## 1. Parachutes

### 1.1 The rules

| # | Rule | Why |
| --- | --- | --- |
| P1 | **Separate the spent stage first, then arm the parachute.** Staging order: engine, decoupler, parachute (set it with `ksp_build` `stages`). The parachute then only ever carries the pod it was sized for. | Flights 3 to 6 armed the parachute with the engine stage still on, and the pod's survival hung on a later staging step: in Flight 3 that step failed (the staging cool-down, L14) and the engine came off late, by hand. One Mk16 is sized for the 0.94 t pod, not the 3.4 t rocket. (Chris, 2026-12-02: "it seems like you're launching it before we eject from the main rocket".) |
| P2 | **Separate and arm high and slow: at the top of the arc, in thin air.** Never arm low and fast. | The Mk16 opens only when the game rates it safe (Deploy Mode 0, "when safe"). Thick air plus speed keeps it shut: Flight 4's pod was still at 237 m/s 670 m above the ground and crashed with the parachute shut. At the top of an arc the speed is lowest and the air thinnest: Flights 5 and 6 half-opened at once (L21, L22). |
| P3 | **Above about 15 km, lower the parachute's minimum pressure to 0.01 before launch.** `ksp_raw` `part_set` `{"part": "parachuteSingle", "field": "minAirPressureToOpen", "value": 0.01}` on the pad. | At its default 0.04 atm the Mk16 waits for air thicker than about 15 km's (Flight 5 opened at 14.9 km; Flight 1, armed at 14.7 km, did not open until 6.4 km). Set to 0.01 it half-opened at 21.3 km (Flight 6). |
| P4 | **One staging step per plan step, with a `wait` between them.** Decoupler; then a wait of a second or two (for example `vertical_speed_below` a little lower); then the parachute. | Two staging steps back to back fail on the staging cool-down, and the whole plan stops (L14, F05). |
| P5 | **Let go of the attitude hold when the parachute arms.** `{"do": "attitude", "mode": "off"}` in the same place. | The parachute has to turn the pod; a hold fights it (L22). |
| P6 | **Check "Safe to deploy?" before separating.** During the coast, `ksp_raw` `part_menu` `parachuteSingle`: it must say `Safe`. If it says `Unsafe` or `Risky`, the arc is too fast: abort the plan and work it out again (or revert); do not separate. | The readout is the game's own answer. Nobody looked in Flight 4. |
| P7 | **Full opening is by height above the ground.** `deployAltitude` (1000 m) is above the ground, and so must be every plan condition near the ground: `height_above_ground_below`, not `altitude_below`. | West of the Space Center the ground rises to 1.3 km (highlands) and 2.6 km (mountains). Flight 6 landed 1,910 m above sea level. |
| P8 | **One Mk16 per pod.** It lands the Mk1 pod at 5 to 6 m/s (Flights 3, 5, 6) and pod plus empty Flea (1.48 t) at 6 to 7 m/s (Flight 1). More mass needs more parachutes (the Mk16 also mounts radially). | Measured. |

**Not yet flown:** P1 with P2 together (separate at the top, then arm). It is the next flight's procedure (sec. 3.2).
What it changes: the pod slows sooner than the whole rocket did, so it comes down nearer under the top of the arc, and
anything that must happen near a target (a survey's crew report) is done before the top (sec. 2.3).

### 1.2 What the flights showed

| Flight | Armed at | Speed then | Engine | Opened | Outcome |
| --- | --- | --- | --- | --- | --- |
| 1 | 14.7 km (the top) | 106 m/s | none (Flea kept) | half at 6.4 km (276 m/s), full about 500 m | 6 to 7 m/s, fine |
| 2 | never | -- | kept | never | crashed at 428 m/s; reverted |
| 3 | 6.5 km | about 340 m/s | dropped late, by hand | full about 600 m (180 m/s) | 5.2 m/s, too close |
| 4 | 7 km | about 420 m/s | dropped at 6.7 km | never (never "safe") | crashed; reverted |
| 5 | 14.9 km (the top) | 307 m/s | kept, dropped at 4 km | half at once, full about 870 to 450 m | 5.9 m/s, fine |
| 6 | 21.3 km (the top), min pressure 0.01 | 363 m/s | kept, dropped at 3 km above the ground | half at once, full about 660 to 400 m | 6 m/s, fine |

## 2. Designing the craft

| # | Rule | Why |
| --- | --- | --- |
| D1 | **Look parts up; read the stage table and "structure" after every build.** Part names cannot be guessed; the TD-12 here is the 1.25 m decoupler. | L16; the bridge's own guidance. |
| D2 | **Set the staging by hand** (`stages`): engine, decoupler, parachute (P1). Automatic staging puts parachutes last but may not separate first. | P1. |
| D3 | **Delta-v with a margin of 15 percent or more** over what the arc needs (sec. 5). Survey Hopper: 1,706 m/s in vacuum; its highest arc (Flight 6) left about 470 m/s. | Flight 2 needed an extra burn mid-flight. |
| D4 | **Fins at the tail hold the rocket nose-first: it cannot turn round to brake with its engine.** Plan descents that need no engine braking. | L16. |
| D5 | **A decoupler directly under the pod; the parachute on top of the pod.** | P1, P8. |

## 3. Writing the flight plan

### 3.1 The rules

| # | Rule | Why |
| --- | --- | --- |
| F1 | **Everything that keeps the crew alive is in the plan before launch**, triggered by altitude, height, speed or vertical speed: cut-off, separation, parachute, letting go of the hold, the wait for landing. | L11; Flight 2. |
| F2 | **Nothing that can fail goes before a safety step.** A failed step stops the plan and skips the rest; leave out `quicksave` once airborne, or mark it `"optional": true`. | L23; Flight 5. |
| F3 | **Work the arc out on the pad** from sec. 5's numbers: heading, pitch, the apoapsis to cut at. Check the target's distance and bearing with `ksp_terrain` on the pad. | L12, L17. |
| F4 | **Aim 2 degrees left of the bearing.** The flights tracked about 2 degrees right of the heading commanded. | Flights 3 and 5 (sec. 5). |
| F5 | **After any quickload or revert: `ksp_flight_plan` `status`, and abort what is still running.** | L24, F06. |
| F6 | **Quicksave on the pad, by tool call, before starting the plan.** | L04; both crashes were undone from pad saves. |

### 3.2 Template: a crewed hop to a target (P1 order; not yet flown in this order)

Pad: `ksp_launch`; `part_set` the parachute's `minAirPressureToOpen` to 0.01 if the top will be above 15 km (P3);
`ksp_terrain` to the target; `ksp_flight_save` `quicksave`. Then:

```json
[
  {"do": "attitude", "mode": "pitch_heading", "pitch": 90, "heading": H},
  {"do": "control", "throttle": 0.8, "stage": true},
  {"do": "wait", "until": {"altitude_above": 400}, "timeout_s": 60},
  {"do": "attitude", "mode": "pitch_heading", "pitch": P, "heading": H},
  {"do": "wait", "until": {"apoapsis_above": A}, "timeout_s": 90},
  {"do": "control", "throttle": 0},
  {"do": "attitude", "mode": "surface_prograde"},
  {"do": "wait", "until": {"vertical_speed_below": 5}, "timeout_s": 150},
  {"do": "attitude", "mode": "off"},
  {"do": "control", "stage": true},
  {"do": "wait", "until": {"vertical_speed_below": -10}, "timeout_s": 30},
  {"do": "control", "stage": true},
  {"do": "wait", "until": {"situation": ["LANDED", "SPLASHED"]}, "timeout_s": 900}
]
```

`H` = the bearing minus 2 (F4); `P` and `A` from sec. 5. The first `stage` after the top fires the decoupler, the
second (a second or two later) arms the parachute. With staging engine, decoupler, parachute (D2).

## 4. Flying it

| # | Rule | Why |
| --- | --- | --- |
| X1 | **One quick call at a time; no long thinking while the craft moves.** The game does not wait. | L12. |
| X2 | **Check a contract by its event or by funds**, one call: `ksp_wait` now reports "contract completed" (cs02's build), and `ksp_status` funds jump at once. | L13; Flight 6. |
| X3 | **During the coast, check the parachute's "Safe to deploy?"** (P6), and after arming check that it says "semideployed". | P6. |
| X4 | **Talk to the player** before each long wait and about every 20 seconds. | The bridge's own rule. |
| X5 | **Tell any other session working in this repository before a flight**, so it does not hot-reload the bridge or touch the game until the flight is over. | 2026-12-02: a cs02 session was building and hot-swapping the bridge while Flight 6 flew; it held off when asked. |

## 5. Numbers measured so far (Survey Hopper, from the pad)

| Flight | Pitch | Cut at apoapsis | Across the ground at cut-off | The top | About this far downrange at the top |
| --- | --- | --- | --- | --- | --- |
| 3 | 45 | 12.5 km | 267 m/s | 11.4 km | 11.5 km |
| 4 | 45 | 15 km | 321 m/s | 13.9 km | 15 km |
| 5 | 45 | 16 km | 351 m/s | 14.9 km | 17 km |
| 6 | 50 | 22.5 km | 393 m/s | 21.3 km | 25 km |

- The real top is about 1.1 km below the apoapsis read at cut-off (drag).
- Survey spots counted from about 2 km away for "flying low" ones (Flights 2, 3, 5) and from about 6 km for a "flying
  high" one (Flight 6, at 18.5 km up) (L19).
- Heading: commanded 302 for a bearing of 304.1 and stayed on it (Flight 6); commanded 300 for a bearing of 300 and
  drifted about 2 degrees right (Flights 2 and 3).

## 6. Checklist

Before launch: target distance and bearing (`ksp_terrain`); arc from sec. 5; staging engine, decoupler, parachute;
`minAirPressureToOpen` if the top is above 15 km; the plan with every safety step (F1, P4, P5, P7); no `quicksave`
step in it; pad quicksave; other sessions told (X5); a line to the player.

In flight: one call at a time; "Safe to deploy?" during the coast; the contract by event or funds; "semideployed"
after arming.

After: recover; the journal (README sec. 2); any new rule here, with the flight that taught it.

## History

| When | What |
| --- | --- |
| 2026-12-02 | Written, from Flights 1 to 6 of the save `default` and L01 to L26 (Chris: "Review your parachute launching procedures and make some good rules regarding when to launch the parachute, as it seems like you're launching it before we eject from the main rocket. in a file as rules and lessons learned on how to design, implement, and execute on the procedures for best rocket launches"). P1 changes the order flown in Flights 3 to 6. |
