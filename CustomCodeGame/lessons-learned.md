---
name: lessons-learned
description: What we have learned playing KSP through the bridge, for every save -- working with the player and the bridge, building, flying, and science and career -- each lesson numbered, dated and tied to the flight that taught it. Read it before playing.
metadata:
  status: current -- kept current; lessons are corrected in place, never renumbered
  owner: Chris
  written: 2026-12-01
---

# Lessons learned

**What this is.** Lessons from playing, for any save: what worked, what did not, and what to do next time. Each one
is numbered (`L01`, ...), says when it was learned and from which flight, and stays numbered for good.

**What this is not.** The record of each flight is the save's `flight-log.md`; this keeps only what carries over.
Bridge bugs are recorded for upstream in [`upstream-tracking.md`](../CustomCodeDoc/upstream-tracking.md); the lesson
here says how to work around them until they are fixed.

**Adding one:** the next free number, in the section it belongs to; the source as `default Flight 1` (save and flight)
or the session's date. A lesson proved wrong is corrected in place, with a History row.

## 1. Working with the player and the bridge

| # | Lesson | Source |
| --- | --- | --- |
| L01 | **What the player types in the panel waits unseen while no Claude session is connected.** "Are you running?" waited 34 minutes (2051 s) and "Build me a rocket for the first mission" 29 s, and both arrived with the first tool result of the next session. Start the Claude session (and `ksp_status`) before asking in the panel; on joining, read `player_messages` first and answer the oldest too. Not checked: whether the panel shows the player that nobody is listening. | 2026-12-01, `default` before Flight 1 |
| L02 | **`ksp_wait` longer than 30 s reports only its last 30-second slice**: `waited_real_s` and `game_time_passed_s` are too small, and with `stop_on_event: false` the flight events of the earlier slices are dropped (Flight 1: events 1 to 3, the staging and burn-out, were never shown). Until fixed, read elapsed time from `met_s` and the `watched` series, and keep `stop_on_event` on (the default) when the events matter. [upstream-tracking](../CustomCodeDoc/upstream-tracking.md) F04. | 2026-12-01, `default` Flight 1 |
| L03 | **The bridge cannot see or accept contracts, nor research tech.** It has no tool for either (`mcp/ksp_mcp.py` at `v0.11.0`); the offers and the tech are only in the save file (`ContractSystem` and `ResearchAndDevelopment` in `persistent.sfs`, read-only for us). The player accepts contracts in Mission Control and researches in R&D, so ask them to before the flight that needs it. | 2026-12-01, `default` Flight 1 |
| L11 | **The game does not wait for Claude.** Everything that keeps the crew alive goes into the flight plan before launch, triggered by altitude or speed: arming the parachute, dropping the engine, letting go of the attitude hold. Never leave it to a later tool call. In `default` Flight 2, at 7.7 km and falling at 263 m/s, three calls (crew report, quicksave, reading the save) and the thinking between them took about 25 s of game time. The pod hit the ground at 428 m/s with the parachute never armed, and Jebediah was killed (reverted). A rocket falling at 300 m/s covers a kilometre in the time of one tool call and some thinking. | 2026-12-01, `default` Flight 2 |
| L12 | **Decide before launch, not during the flight.** Long reasoning between calls is game time lost: in Flight 2 the rocket passed its high point while the correction burn was still being worked out. During a flight, keep to one quick call at a time, and work out the plan, its numbers and the next steps on the pad. | 2026-12-01, `default` Flight 2 |
| L13 | **Check a contract with `ksp_status`, not a quicksave**: a completed contract pays at once, so funds jump (Flight 3: 125,201 -> 150,696 the moment the survey counted). Quicksaving and reading the `.sfs` also works (`SurveyWaypointParameter` `state = Complete`), but takes three calls; do it only once the craft is safe. | 2026-12-01, `default` Flights 2 and 3 |
| L14 | **Two `control` steps with `stage: true` back to back in a flight plan fail**: the second hits the game's staging cool-down ("Staging is locked right now"), and the plan stops there. In Flight 3 that left the engine attached, the attitude hold on, and the landing wait never started; the engine had to be dropped by hand. Put a `wait` between two staging steps (for example `altitude_below` a few hundred metres lower), and end every plan with `attitude` `off` before the parachute does its work. [upstream-tracking](../CustomCodeDoc/upstream-tracking.md) F05. | 2026-12-01, `default` Flight 3 |
| L15 | **The landing autopilot cannot aim a hop on Kerbin.** `ksp_land` with `lat`/`lon` aims only from orbit (`NavApi.cs` `LandInAtmosphere` at `v0.11.0`); on a suborbital hop it comes down under the track. Aim a hop with the boost itself (heading, pitch and the apoapsis to cut at), and check it with `ksp_terrain` (distance and bearing from the vessel to `lat`/`lon`). | 2026-12-01, `default` Flight 2 |
| L23 | **A step that fails stops the whole flight plan, and every step after it is skipped**, including the ones that save the crew. A `quicksave` step at the top of the arc (Flight 5) stayed "running" for over 13 s and wrote no file: the bridge waits up to 12 s for the game to allow a save, which it refuses "while under acceleration, moving fast in atmosphere or about to hit the ground" (`FlightApi.cs` `QuickSave`). The parachute was armed by hand. Keep `quicksave` out of a flight's descent plan, or give it `"optional": true`, and put the safety steps before anything that can fail. | 2026-12-01, `default` Flight 5 |
| L24 | **A flight plan keeps running after a quickload.** After Flight 4 was reverted, its plan was still at "step 14 of 14 (wait)" for the reloaded rocket on the pad, and the next plan was refused until it was aborted. After any quickload or revert: `ksp_flight_plan` `status`, and `abort` what is left. [upstream-tracking](../CustomCodeDoc/upstream-tracking.md) F06. | 2026-12-01, `default` Flight 4 |
| L04 | **The bridge's quicksaves get an `ai_` prefix**: `ksp_flight_save quicksave first_flight_pad` wrote `saves/default/ai_first_flight_pad.sfs`. Loading an old quicksave puts the whole career back to that moment (funds, science, records), so ask the player before loading one from before a recovery. | 2026-12-01, `default` Flight 1 |

## 2. Building

| # | Lesson | Source |
| --- | --- | --- |
| L05 | **The first career rocket, from the Start node only:** Mk16 parachute, Mk1 pod, RT-5 "Flea", 4 basic fins, Mystery Goo on the Flea's side. 2.44 t, 2,122 funds, 868 m/s in vacuum, lift-off TWR 6.6 (a solid booster cannot be throttled). The Start node has no decoupler, so the pod lands with the empty Flea on it: 1.48 t under one Mk16 came down at 6 to 7 m/s, which is safe. `ksp_build` staged it right by itself (Flea, then the chute). | 2026-12-01, `default` Flight 1 |
| L16 | **A survey hopper, after Basic Rocketry and Engineering 101:** Mk16, Mk1 pod, TD-12 decoupler (in this install the TD-12 is the 1.25 m one; the TR-18A did not show in `ksp_parts`), four FL-T100 tanks, the LV-T45 "Swivel", 4 basic fins. 4.68 t, 3,122 funds, 1,706 m/s in vacuum, lift-off TWR 3.6. Staging set by hand: engine, parachute, decoupler. With the fins at the tail the air holds it nose-first, so the engine cannot be turned round to brake (not tried); the pod's drag and the parachute do the stopping. | 2026-12-01, `default` Flights 2 and 3 |

## 3. Flying

| # | Lesson | Source |
| --- | --- | --- |
| L06 | **A Flea hop with SAS on** burns 9 s, leans from 90 to about 82 degrees of pitch, peaks at 608 m/s, and coasts to about 15.3 km about 58 s after lift-off. It drifted at most 3.5 km from the Space Center (the distance record) and came down in the sea off the shore. | 2026-12-01, `default` Flight 1 |
| L07 | **Staging the Mk16 at the top (14.7 km) is safe**: it waits until opening is safe. It half-opened at about 6.4 km (the fall slowed from 276 to 230 m/s), opened fully at about 500 m, and the pod came down at 6 to 7 m/s, about 100 s after the top. | 2026-12-01, `default` Flight 1 |
| L17 | **The hop that reached a spot 20.4 km away** (Survey Hopper, bearing 300): straight up at 0.8 throttle to 400 m, then `pitch_heading` 45 toward the spot, engine off when the apoapsis passes 12.5 km (22 s, 267 m/s across the ground), `surface_prograde`. Top 11.4 km at 61 s; closest about 2 km from the spot at about 100 s, 3.8 km up. With pitch 65 and 13 km the rocket climbed too steeply and fell about 8 km short (Flight 2 needed an extra burn at the top). | 2026-12-01, `default` Flights 2 and 3 |
| L18 | **A pod dropped fast and low cuts it fine.** In Flight 3 the parachute was armed at 6.5 km, the engine dropped a few seconds later, and the pod went through 3.8 km at 341 m/s. The parachute opened fully only about 600 m above the ground: 180 to 40 m/s in about 2 s, then 5.2 m/s down. Arm the parachute and drop the engine higher (8 km or more) for more margin. *Corrected by L21 and L22: arming higher is not enough when the pod is still fast; it is the speed in thick air that keeps the parachute shut.* | 2026-12-01, `default` Flight 3 |
| L21 | **The Mk16 opens only when the game rates it safe, and a fast pod low down never is.** Its "Deploy Mode" is 0, "when safe", and the part menu shows "Safe to deploy?" (`ksp_raw` `part_menu` `parachuteSingle`). In Flight 4 it was armed at 7 km at about 420 m/s, the engine dropped at 6.7 km, and the pod was still doing 237 m/s at 670 m above the ground and 156 m/s at 174 m: the parachute never opened and Jebediah was killed (reverted). It did open at 276 m/s at 6.4 km (Flight 1) and at about 180 m/s 600 m up (Flight 3): thin air allows more speed. A pod arriving from a long, fast arc is too fast for the thick air near the ground. | 2026-12-01, `default` Flight 4 |
| L26 | **Separate the spent stage first, then arm the parachute** (Chris's review, 2026-12-02: "it seems like you're launching it before we eject from the main rocket"). Flights 3 to 6 armed it with the engine stage on, so the pod's survival depended on a later staging step that could fail (it did in Flight 3), and the Mk16 carried 3.4 t instead of the pod's 0.94 t. Now [flight-rules](flight-rules.md) P1, with P2 (do both high, at the top of the arc). Not yet flown in that order. | 2026-12-02, review of Flights 3 to 6 |
| L25 | **The minimum pressure lets the Mk16 open high.** Set to 0.01 atm on the pad (`part_set` `minAirPressureToOpen`), it half-opened at once at the top of Flight 6's arc, 21.3 km up at 363 m/s, and the craft slowed to 160 m/s by 4 km above the ground. At the default 0.04 it waits below about 15 km. | 2026-12-02, `default` Flight 6 |
| L22 | **Arm the parachute at the top of the arc, with the engine still on.** *(The engine part is replaced by L26: separate first, then arm.)* At the top the air is thin and the speed low, so it is safe and the Mk16 half-opens at once (Flight 5: 14.9 km, 307 m/s). The heavy rocket under it keeps going toward the spot while the parachute slows it: in Flight 5 it still passed 2.1 km from a spot 24.4 km out, at 13.4 km up. Drop the engine at 4 km; the pod then fell at about 190 m/s, the parachute opened fully between about 870 and 450 m above the ground (178 -> 106 -> 15 m/s), and it landed at 5.9 m/s. Let go of the attitude hold when arming, so the parachute can turn the craft. | 2026-12-01, `default` Flight 5 |

## 4. Science and career

| # | Lesson | Source |
| --- | --- | --- |
| L08 | **Take science at the top of a hop, not on the pad.** Each experiment runs only once per flight with the Start parts (no scientist to reset it, and the pod holds one report), so pick the best situation. Flying low (below 18 km) pays 0.7 of an experiment's base and the launch pad about 0.3 (KSP's stock multipliers): the crew report over the Shores was worth 3.5, the Goo 7. | 2026-12-01, `default` Flight 1 |
| L09 | **Bring Mystery Goo home, don't transmit it**: 7 science if recovered, 2.1 if transmitted. Recovering the craft also earns science of its own (5 for "Recovery of a vessel returned from a flight over Kerbin"). | 2026-12-01, `default` Flight 1 |
| L19 | **Survey "flying low" spots count from about 2 km away**: the crew report counted at roughly 2 to 3 km across the ground and 5 to 7 km up (Flight 2), at 2.0 km and 3.8 km up (Flight 3), at 288 m and 8.6 km up (Flight 4) and at 2.1 km and 13.4 km up (Flight 5). A "flying high" spot (above 18,200 m) counted from about 6 km, at 18.5 km up (Flight 6). There is no need to stop over the spot: an arc passing within about 2 km, below the contract's height (19,100 m and 16,700 m here), is enough. The exact range is not known; the game's `Contracts.cfg` says 500 m for ground surveys and 15 km for high ones. | 2026-12-01, `default` Flights 2 and 3 |
| L20 | **A crash is reverted only on the player's word.** After Flight 2's crash, Chris chose to load the pad quicksave: Jebediah was back, and the contract and its pay were undone until Flight 3 earned them again. Ask the player; offer the pad save, keeping the result, or stopping. | 2026-12-01, `default` Flight 2 |
| L10 | **The first flight pays far more than its cost**: funds went from 25,000 to 112,872 with no contract accepted, from the world-first milestones (first launch, first crew to survive, splashdown, altitude, speed and distance records) and the craft's recovery. The save does not say how it splits; note the funds before and after the next flight to learn more. | 2026-12-01, `default` Flight 1 |

## History

| When | What |
| --- | --- |
| 2026-12-02 | L25 (Flight 6) and L26 (Chris's review: separate first, then the parachute); L22 marked as replaced in part; L19 with Flight 6. The rules drawn from all of them: [flight-rules](flight-rules.md). |
| 2026-12-01 | L21 to L24, from Flight 4's crash (the parachute never rated safe; Jebediah killed, then reverted) and Flight 5's success; L18 corrected by L21 and L22; L19 with Flights 4 and 5. |
| 2026-12-01 | L11 to L20, from the survey flights: Flight 2's crash (Jebediah killed, then reverted) and Flight 3's success (Chris: "Can you write up lessons learned from that crash?"). |
| 2026-12-01 | Written: L01 to L10, from the first session that played the `default` save and its Flight 1 (Chris: "history of flights and lessons learned"). |
