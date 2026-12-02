---
name: flight-log-default
description: Every flight flown in the career save "default", newest first -- who asked for it, the craft and crew, the timeline with the game's numbers, the science, the rewards, what went wrong and the lessons it taught.
metadata:
  status: current -- append-only
  owner: Chris
  written: 2026-12-01
---

# Flight log -- save `default`

**What this is.** One entry per flight, **newest first**, written when the flight ends (recovered, lost, or left in
flight) and amended if more is learned. Numbers come from the bridge's tool results and the save file; times are
mission elapsed time (`MET`) unless marked `UT`.

**What this is not.** What a flight changed in the space program is summed up in [`CHANGELOG.md`](CHANGELOG.md); what
carries over to other flights is in [`../lessons-learned.md`](../lessons-learned.md).

| Flight | Real date | Game date | Craft | Crew | Goal | Result |
| --- | --- | --- | --- | --- | --- | --- |
| 1 | 2026-12-01 | `Y1 D01` | First Flight | Jebediah | A first crewed hop, with science | Success: splashdown, recovered |

---

## Flight 1 -- First Flight, a hop to 15.3 km (2026-12-01, `Y1 D01`)

| | |
| --- | --- |
| **Asked by** | The player in the panel: "Build me a rocket for the first mission"; then Chris: "Lanuch" (launch) |
| **Flown by** | Claude Opus 5.5 (`claude-opus-5-5`) through KSP AI Bridge 0.11.0 (development build), by direct commands (`ksp_control`, `ksp_wait`, `ksp_science`), no flight plan |
| **Craft** | `First Flight`: Mk16 parachute, Mk1 pod, RT-5 "Flea", 4 basic fins, Mystery Goo. 2.44 t (2.53 t on the pad), 2,122 funds, 868 m/s in vacuum, lift-off TWR 6.6 |
| **Crew** | Jebediah Kerman (pilot), chosen by KSP |
| **Contract** | None accepted |
| **Result** | **Success.** Up to 15,285 m, down by parachute into the sea off the shore at 5.8 m/s; Jebediah fine; recovered |

**Timeline:**

| MET | Altitude | What happened |
| --- | --- | --- |
| -- | 70 m (pad) | On the pad at `UT 81`; quicksave `ai_first_flight_pad` at `UT 93`; science held back for the top |
| 0 s | 70 m | SAS on, stage 1: the Flea lit |
| about 9 s | about 3,400 m | Flea burned out; vertical speed at most 571 m/s, top speed 608 m/s (record); pitch had leaned to about 82 degrees |
| 58 s | 15,285 m | The top (altitude record); crew report and Mystery Goo run, "flying low" over Kerbin's Shores |
| 67 s | 14,660 m | Stage 0: Mk16 armed (it opens when safe) |
| about 107 s | about 6,400 m | Chute half-open: the fall slowed from 276 to 230 m/s |
| about 134 s | about 500 m | Chute fully open: 191 -> 57 -> 14 -> 7 m/s within about 7 s |
| 161 s | 0 m | Splashdown at 5.8 m/s, off the shore (at most 3,498 m from the Space Center) |
| -- | -- | Recovered at `UT 264`; back to the Space Center |

**Science** (recovered): Crew Report while flying over Kerbin's Shores 3.5, Mystery Goo Observation while flying at
Kerbin 7, Recovery of a vessel returned from a flight over Kerbin 5. Science 0 -> 23.5 in all.

**Rewards:** funds 25,000 -> 112,872, reputation 0 -> 18, with no contract (world firsts and records; the save does not
itemise them, [lessons-learned](../lessons-learned.md) L10).

**What went wrong:** nothing in the flight. Around it:

- The player's two panel messages waited 34 minutes and 29 s, because no Claude session was connected
  ([lessons-learned](../lessons-learned.md) L01).
- The `ksp_wait` replies said 27, 10 and 4.7 s for waits of about 56, 40 and 34 s, and the burn's events (1 to 3) were
  never shown: a bug in the bridge ([lessons-learned](../lessons-learned.md) L02,
  [upstream-tracking](../../CustomCodeDoc/upstream-tracking.md) F04).

**Not tried:** science on the pad (held back for the top, where it pays more); transmitting (the pod's antenna was not
used); a flight plan.

**Lessons:** [lessons-learned](../lessons-learned.md) L01, L02, L04 to L10.
