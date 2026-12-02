---
name: game-resume-default
description: Where the career save "default" stands now -- funds, science, reputation, tech, buildings, crew, contracts on offer, craft and vessels, the one next action and the to-do list. Read it before playing this save, then compare it with ksp_status. One current section, overwritten after every flight.
metadata:
  status: current
  owner: Chris
  written: 2026-12-01
---

# Game resume -- save `default`

**How to use it.** Read [`../README.md`](../README.md) sec. 2 and [`../lessons-learned.md`](../lessons-learned.md)
first, then this. If it disagrees with `ksp_status` (or the save file), **the game wins**: say so and fix this note.
Overwrite this note, don't append: the history is in [`CHANGELOG.md`](CHANGELOG.md) and
[`flight-log.md`](flight-log.md).

**What this is not.** The fork's code work: [`CustomCodeDoc/session-resume.md`](../../CustomCodeDoc/session-resume.md).

## 2026-12-01 -- Flight 1 flown and recovered; research comes next

**Now (2026-12-01, 11:04 PM PST; game `Y1 D01 00:04`, `UT 282`):**

| | |
| --- | --- |
| **Save** | `default`: career, Normal preset (25,000 starting funds, all gains x1), KSP 1.12.5 with Making History and Breaking Ground, KSP AI Bridge 0.11.0 (development build) |
| **Scene** | Space Center; nothing in flight |
| **Funds** | 112,872 |
| **Science** | 23.5 |
| **Reputation** | 18 |
| **Tech** | Start node only: Mk1 pod, KV-1 "Onion" pod, Mk16 parachute, RT-5 "Flea", basic fin, Mystery Goo, modular girder, EVA jetpack and chute |
| **Buildings** | All at level 1 (none upgraded) |
| **Crew** | Jebediah (pilot, flew Flight 1), Valentina (pilot), Bill (engineer), Bob (scientist); 8 applicants not hired |
| **Contracts accepted** | None |
| **On offer (Mission Control)** | World firsts: "reach space" (11,200 advance, 20,800 on completion, 4 science, 8 reputation) and "orbit Kerbin" (16,800 + 31,200, 6 science, 10 reputation); 3 surveys over Kerbin; 4 part tests. The bridge cannot accept them: the player does ([lessons-learned](../lessons-learned.md) L03) |
| **Craft saved (VAB)** | `First Flight`: pod, Mk16, Flea, fins, Goo (2.44 t, 2,122 funds, 868 m/s) |
| **Quicksaves** | `ai_first_flight_pad`: Flight 1 on the pad, **before** its rewards. Loading it undoes Flight 1's funds, science and records ([lessons-learned](../lessons-learned.md) L04) |

**Decided** (2026-12-01): the player asked for "a rocket for the first mission" from the panel, then Chris said
"Launch"; Flight 1 was flown in this career save, not a sandbox. Science is taken where it pays most, and recovered
rather than transmitted when it pays more ([lessons-learned](../lessons-learned.md) L08, L09).

**The one next action:** spend the science in the Research and Development building. Suggested: Basic Rocketry
(5 science: FL-T100 tank, LV-T45 "Swivel" engine, RT-10 "Hammer") and Engineering 101 (5: TD-12 and TR-18A
decouplers, Communotron 16, thermometer). That leaves 13.5, short of Survivability (15: heat shields, Mk2-R chute,
barometer). Then a two-stage rocket for "reach space" (above 70 km), once the player has accepted it.

### To do

- [x] Flight 1: a crewed hop with science (`Y1 D01`)
- [ ] Research Basic Rocketry and Engineering 101 (the player: the bridge has no research tool)
- [ ] Accept the "reach space" contract before flying for it (the player)
- [ ] Design a two-stage rocket for space (above 70 km) and back, with the new parts (a TR-18A decoupler under the
      pod; the Swivel, Hammer and FL-T100s below); read `ksp_build`'s delta-v before promising it reaches space
- [ ] Note the funds before and after the next flight, to see what the milestones pay
      ([lessons-learned](../lessons-learned.md) L10)
