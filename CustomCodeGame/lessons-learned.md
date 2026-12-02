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
| L04 | **The bridge's quicksaves get an `ai_` prefix**: `ksp_flight_save quicksave first_flight_pad` wrote `saves/default/ai_first_flight_pad.sfs`. Loading an old quicksave puts the whole career back to that moment (funds, science, records), so ask the player before loading one from before a recovery. | 2026-12-01, `default` Flight 1 |

## 2. Building

| # | Lesson | Source |
| --- | --- | --- |
| L05 | **The first career rocket, from the Start node only:** Mk16 parachute, Mk1 pod, RT-5 "Flea", 4 basic fins, Mystery Goo on the Flea's side. 2.44 t, 2,122 funds, 868 m/s in vacuum, lift-off TWR 6.6 (a solid booster cannot be throttled). The Start node has no decoupler, so the pod lands with the empty Flea on it: 1.48 t under one Mk16 came down at 6 to 7 m/s, which is safe. `ksp_build` staged it right by itself (Flea, then the chute). | 2026-12-01, `default` Flight 1 |

## 3. Flying

| # | Lesson | Source |
| --- | --- | --- |
| L06 | **A Flea hop with SAS on** burns 9 s, leans from 90 to about 82 degrees of pitch, peaks at 608 m/s, and coasts to about 15.3 km about 58 s after lift-off. It drifted at most 3.5 km from the Space Center (the distance record) and came down in the sea off the shore. | 2026-12-01, `default` Flight 1 |
| L07 | **Staging the Mk16 at the top (14.7 km) is safe**: it waits until opening is safe. It half-opened at about 6.4 km (the fall slowed from 276 to 230 m/s), opened fully at about 500 m, and the pod came down at 6 to 7 m/s, about 100 s after the top. | 2026-12-01, `default` Flight 1 |

## 4. Science and career

| # | Lesson | Source |
| --- | --- | --- |
| L08 | **Take science at the top of a hop, not on the pad.** Each experiment runs only once per flight with the Start parts (no scientist to reset it, and the pod holds one report), so pick the best situation. Flying low (below 18 km) pays 0.7 of an experiment's base and the launch pad about 0.3 (KSP's stock multipliers): the crew report over the Shores was worth 3.5, the Goo 7. | 2026-12-01, `default` Flight 1 |
| L09 | **Bring Mystery Goo home, don't transmit it**: 7 science if recovered, 2.1 if transmitted. Recovering the craft also earns science of its own (5 for "Recovery of a vessel returned from a flight over Kerbin"). | 2026-12-01, `default` Flight 1 |
| L10 | **The first flight pays far more than its cost**: funds went from 25,000 to 112,872 with no contract accepted, from the world-first milestones (first launch, first crew to survive, splashdown, altitude, speed and distance records) and the craft's recovery. The save does not say how it splits; note the funds before and after the next flight to learn more. | 2026-12-01, `default` Flight 1 |

## History

| When | What |
| --- | --- |
| 2026-12-01 | Written: L01 to L10, from the first session that played the `default` save and its Flight 1 (Chris: "history of flights and lessons learned"). |
