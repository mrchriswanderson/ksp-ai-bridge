---
name: game-resume-default
description: Where the career save "default" stands now -- funds, science, reputation, tech, buildings, crew, contracts on offer, craft and vessels, the one next action and the to-do list. Read it before playing this save, then compare it with ksp_status. One current section, overwritten after every flight.
metadata:
  status: current
  owner: Chris
  written: 2026-12-01
---

# Game resume -- save `default`

**How to use it.** Read [`../README.md`](../README.md) sec. 2, [`../flight-rules.md`](../flight-rules.md) and
[`../lessons-learned.md`](../lessons-learned.md) first, then this. If it disagrees with `ksp_status` (or the save
file), **the game wins**: say so and fix this note. Overwrite this note, don't append: the history is in
[`CHANGELOG.md`](CHANGELOG.md) and [`flight-log.md`](flight-log.md).

**What this is not.** The fork's code work: [`CustomCodeDoc/session-resume.md`](../../CustomCodeDoc/session-resume.md).

## 2026-12-02 -- the Mk16 test and the WinterOwl survey accepted; nothing flown for them yet

**Now (2026-12-02, 6:29 AM PST; game `Y1 D02 00:30`, `UT 23447`):**

| | |
| --- | --- |
| **Save** | `default`: career, Normal preset (25,000 starting funds, all gains x1, "missing crews respawn" on), KSP 1.12.5 with Making History and Breaking Ground, KSP AI Bridge 0.11.0 development build, with cs02 (career contracts) hot-swapped in by another session at 11:42 PM |
| **Scene** | Space Center; nothing in flight |
| **Funds** | 208,158 |
| **Science** | 24.5 |
| **Reputation** | 27.8 |
| **Tech** | Start, Basic Rocketry, Engineering 101. Next: Survivability (15: heat shields, Mk2-R radial parachute, barometer), Stability (18: nose cone, TT-38K radial decoupler), General Rocketry (20: "Reliant", "Thumper", FL-T200) |
| **Buildings** | All at level 1; Mission Control allows 2 accepted contracts at once |
| **Crew** | Jebediah (pilot, flew Flights 1 to 6; alive: both crashes were reverted), Valentina (pilot), Bill (engineer), Bob (scientist); 8 applicants not hired |
| **Contracts completed** | Sean's Cannery survey (Flight 3), Moving Parts Experts Group survey (Flight 5), Kerbal Motion LLC survey, flying high (Flight 6) |
| **Contracts accepted** (2 of 2 slots) | **Mk16 test** (`218cf36c`): stage a Mk16 while flying at 3,000 to 8,000 m and 130 to 290 m/s; pays 22,500, 6 reputation, 3 science. **WinterOwl survey** (`50424d18`): a crew report in flight below 19,300 m near Dawton's Secret (0.7769 S, 73.8176 W, about 10.5 km from the pad, bearing 133); pays 13,063. Advances already paid (16,042) |
| **On offer** (at `UT 23447`, from the bridge's `contracts` command) | TD-12 test landed (1,800 + 4,725); "Escape the atmosphere!" (11,200 + 20,800); "Orbit Kerbin!" (16,800 + 31,200); a high survey near Hailie's Legend (7,726 + 14,333); two temperature surveys (need the 2HOT thermometer); TT-38K test at the launch site; Swivel and Thumper tests in orbit. Several expire within a game day |
| **Craft saved (VAB)** | `First Flight` (Flea hop); `Survey Hopper`: Mk16, Mk1 pod, TD-12, 4 FL-T100, Swivel, fins (4.68 t, 3,122 funds, 1,706 m/s); its staging is engine, parachute, decoupler, **which [flight-rules](../flight-rules.md) P1 changes to engine, decoupler, parachute before it flies again** |
| **Quicksaves** | `ai_first_flight_pad`, `ai_survey1_pad`, `ai_survey1_check1`, `ai_survey2_pad`, `ai_survey3_pad`: all from **before** later rewards. Loading one undoes everything after it ([lessons-learned](../lessons-learned.md) L04) |

**Decided:** after each crash, revert to the pad save (Chris, 2026-12-01). Separate the spent stage first, then arm
the parachute, both at the top of the arc (Chris's review, 2026-12-02; [flight-rules](../flight-rules.md) P1, P2).

**The one next action:** when Chris asks, fly the two contracts. **The Mk16 test needs a design choice first:** it
wants a Mk16 staged at 3 to 8 km and 130 to 290 m/s, which is the low and fast arming that
[flight-rules](../flight-rules.md) P2 forbids for the pod's own parachute (Flight 4). So the test parachute must not
be the one the crew lands on: a second Mk16 as the test article, or an uncrewed craft. Rebuild Survey Hopper with
the P1 staging first, and fly the template in flight-rules sec. 3.2.

### To do

- [x] Flight 1: a crewed hop with science
- [x] Research Basic Rocketry and Engineering 101 (the player)
- [x] Survey 1, Sean's Cannery (Flight 3; Flight 2 crashed and was reverted)
- [x] Survey 2, Moving Parts Experts Group (Flight 5; Flight 4 crashed and was reverted)
- [x] Survey 3, Kerbal Motion LLC, flying high (Flight 6)
- [ ] Rebuild Survey Hopper with staging engine, decoupler, parachute (flight-rules P1, D2)
- [x] Accept the Mk16 test and the WinterOwl survey (Chris's pick, 2026-12-02)
- [ ] Fly the WinterOwl survey (below 19,300 m near Dawton's Secret)
- [ ] Fly the Mk16 test (a test parachute that is not the crew's own; flight-rules P2)
- [ ] Spend the 24.5 science (Survivability 15 or Stability 18 next; the player researches)
- [ ] "Escape the atmosphere!" (70 km): a bigger rocket; read `ksp_build`'s delta-v first
- [ ] Note the funds before and after the next flight, to see what the milestones pay
      ([lessons-learned](../lessons-learned.md) L10)
