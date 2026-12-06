---
name: cs23-upstream-bugs-fixed-here
description: Change set cs23 -- upstream's bugs, fixed here -- the bugs found in upstream's code (F09, F13, F15, F16, F18, F19, F03, F20, F21, F22) fixed in our build under Chris's rule, each offered upstream with its finding. What each fix is, the order, how it will be tried, how to keep it through an upstream merge, and what retires each.
metadata:
  status: current
  owner: Chris
  written: 2026-12-03
---

# cs23 -- Upstream's bugs, fixed here

**What this is.** The record of our fixes for the bugs found in upstream's code that no other change set fixes. It
covers why, what each fix is, how it will be tried, how to keep it through an upstream merge, and what retires each.

| | |
| --- | --- |
| **Change set** | `cs23` |
| **Status** | `IN PROGRESS`: F20's first part, F21, F22 and F23 coded (F20 for the next swap, form `Mac-1203-bdb1`; F23 asked on form `Mac-1203-1584`, "Yes - Both"); **all four in both games** since 2026-12-03 4:59 PM (builds `20261203165927` and `20261203165932`), not yet tried there; **F34** coded and in both games since 2026-12-04 7:03 PM (builds `20261204190321`, `20261204190322`), not yet tried; **F65** coded 2026-12-05 in `mcp/ksp_mcp.py`, live in each session after its `/mcp`; the rest planned |
| **Touches (planned)** | `src/AIBridge/Api/EvaApi.cs` (F15, F18), `src/AIBridge/Core/BridgeHost.cs` or `src/AIBridge/Api/GameApi.cs` (F19), `src/AIBridge/Api/NavApi.cs` and `mcp/ksp_mcp.py` (F16), `mcp/ksp_mcp.py` (F09, F13), `src/AIBridge/Api/SequenceApi.cs` (F09), `src/AIBridge/Api/CameraApi.cs` (F13), `setup_voice.sh` and `setup_voice.ps1` (F03): all upstream's, with markers. **Coded:** `mcp/ksp_mcp.py` (F20: 1 marker, our one bullet after upstream's instructions text, which is upstream's again word for word; F22: 1); `src/AIBridge/Pilot/FlightLog.cs` (F21: 1); `src/AIBridge/Pilot/EvaControl.cs` (F23: 3); `src/AIBridge/Api/NavApi.cs` (F34: 2) and `mcp/ksp_mcp.py` (F34: 1 more); `CustomCodeBuildScripts/bridge_check.py` 1.28.0 (ours) |
| **Upstream** | Each finding offered with its fix, in `upstream-tracking.md` sec. 4; filing is Chris's yes, item by item |
| **Related** | [cs18](cs18-alerts-and-guards.md) (F05, F06, F07 are fixed there, in the flight-plan code), [modding-guides](../reference/modding-guides.md) (G5 and G6 are F19 and F18) |

## 1. Why (2026-12-03)

Chris: "Note we want to fix any issues we see and document for the upstream as a rule." Before, a fix was carried
only if we needed it before upstream's next release (style-guide sec. 2 item 3.1, now changed). Form `Mac-1203-32a5`,
answer 1: "Yes" (where the fixes go); answer 2: "Yes" (the order: cs10's fix, cs18's A and C, **then cs23**, then
cs20's code).

## 2. The fixes (planned)

| Finding | The bug | The fix | Tried by |
| --- | --- | --- | --- |
| F65 | An action a tool does not have runs its last action: `ksp_vessels` `info` switched the game onto the craft (and, under LunaMultiplayer, took its locks); `call_tool` checked no value against its list | **Coded 2026-12-05, not live:** `call_tool` refuses, for every tool, a value outside an argument's `enum`, naming the values it takes; `t_vessels` switches only on `switch` and refuses anything else. Live in a session after its `/mcp` (no game build needed) | Offline: `ksp_vessels` `info` and `ksp_craft` `loadd` refused before any game call; `switch` without a name still asks for one; a scan of every tool's handled values against its lists found none outside |
| F34 | `ksp_wait`'s `distance_to_target_below` never ends when the target goes (`NavApi.Met` reads it only with a target), so the wait runs to its timeout; under LunaMultiplayer a dock or undock in the other game rebuilds the craft and drops the target | **In both games** since build `20261204190321`: `ksp_wait`'s loop ends with "the target is gone (...): set it again with `ksp_vessels target`" when the wait asks for the distance (alone or in an `"all"` group) and there is no target. In the wait only, not in `Met`: a flight plan's step would take it as met and go on (a plan's own end for it, an event, or taking the target back after an LMP rebuild: later, if wanted). `NavApi.cs` 2 markers, `ksp_mcp.py` 1 | A wait on the distance, then `ksp_vessels target none`: it ends at once, saying why; under LMP, a dock in the other game |
| F23 | `board` climbs whatever ladder the kerbal holds, on whichever ship: out on his own ship's ladder, told to board another ship in orbit, he climbs his own rungs and fails ("the ladder ends 65.4 m short of the hatch") | **Coded:** `EvaControl.LadderOn(ship)` reads whose ladder it is (the trigger's part, `FlightGlobals.GetPartUpwardsCached`; where it cannot be told, as before); `Board` climbs only the boarded ship's ladder, lets go of another's and then flies (the jetpack) or walks, and on foot takes only the boarded ship's ladder | The next transfer between two ships in orbit: `board` straight from the ladder, with no `let_go` and `fly` first |
| F18 | An EVA command's reply reads the crew of the active vessel with no check, and `board` switches vessels | Check for no vessel, and wait for the switch to settle before the reply | First the playing session's next EVA (form `Mac-1203-c281`), then `board` again with the fix |
| F19 | `dev_mods_auto`'s handler stays when the bridge itself unloads | Remove it in `BridgeHost.OnDestroy` (or `GameApi`'s own end) | A hot-swap with it on: the old handler gone (the game's log) |
| F15 | The AI's EVA and flag skip the Astronaut Complex's level | Ask the game's own checks first (`GameVariables.EVAIsPossible`, the flag's `CanPlantFlag`), refusing with the reason as the game gives it | In a career at level 1: EVA in orbit refused, on Kerbin's surface allowed |
| F16 | The low orbit the AI is told to use can be below an airless world's mountains (Bop, Ike) | `low_orbit_m` above the world's highest point (`pqsController.radiusMax`, which the game's own rails check reads) with a margin; the instructions' "about 15 km" replaced by "the low orbit `ksp_bodies` gives" | `ksp_bodies` for Bop, Ike and the Mun against their highest points |
| F09 | In an early career a flight plan's `plan` step is refused partway through a flight | `ksp_flight_plan` refuses a plan with a `plan` step before it starts when nodes are not available; the descriptions say so | In a career with Mission Control at level 1 |
| F13 | `ksp_screenshot`'s map distances in its description are many times off | The examples from the measured views (2026-12-02); wait for the zoom to settle before the shot | Views at the new examples' distances |
| F03 | The voice setup installs unpinned versions and checks no model file | Pinned versions and the model files' checksums | Low priority: the voice edition is not used here; `bash -n` and a dry read only |
| F21 | A craft put in orbit from the pad by `dev_set_orbit` gets a "lift-off" event at its first staging there | **In the game** since build `20261203104601`: in orbit or on an escape path, "mission clock started: the craft's first staging, in orbit (it never lifted off)" | The test save: stage a craft set into orbit; no "lift-off" |
| F22 | A long `ksp_wait`'s watch repeats a sample at each slice boundary | **Coded:** `join_watched` leaves out a slice's samples at or before the last kept game time (tried offline with two slices) | A long wait with `watch` in the test save: `t_s` without repeats |
| F20 | Claude Code shows an AI only the first 4,096 characters of a server's instructions; upstream's text as the server sends it is about 8,400 (`INSTRUCTIONS` 6,891, then the voice notes in the voice edition and "Long waits"), and **ours made it worse**: our lines (cs02, cs03, cs04, cs15, cs18, 2,220 characters) stood ahead of upstream's units, quicksave and rocket advice | **Part 1, ours (coded; form `Mac-1203-bdb1`, answer 1):** upstream's `INSTRUCTIONS` text upstream's own again; ours one bullet of 382 characters (`FORK_HOW_TO_WORK`, at most 400) put in after upstream's last "How to work" bullet, ending at character 2,923; its detail moved into the tools' descriptions (`ksp_time`: time while you think; `ksp_contracts`: read them before planning; `ksp_debug`: the log when something fails unexplained; `ksp_wait`, `ksp_flight_plan`, `ksp_warp`: the guards and traps, cs18). The bullet costs upstream's rocket advice its last 382 characters before the cut until part 2. **Part 2, upstream's (answer 2):** the whole under 4,096, the rocket advice and "Long waits" into `ksp_build`'s and `ksp_wait`'s descriptions; written up for upstream (filing a separate yes). **Checked** (answer 3): `bridge_check.py` 1.21.0 `instructions` checks: our bullet short and before the cut (FAIL otherwise); the whole a WARN above the cut until part 2, then a FAIL (`INSTRUCTIONS_MUST_FIT`) | `bridge_check.py --offline`; after the swap, a **new** playing session (a `/mcp` reconnect does not bring new instructions) reads "Time runs while you think" and the units |

**Not in cs23:** F05, F06, F07 (cs18, with C); F08 (the heading hold's drift: its cause read first from a flight's
autopilot trace, then a fix); F02 (upstream's licence file: offered only, not ours to change); F01 (our wiki has it
right; the draft is ready); F04, F10, F11, F12, F14, F17 (fixed by cs11 and cs14).

## 3. How it will be tried

1. `./build.sh check`; `bridge_check.py --offline` (cs23's markers).
2. Into the game at a hot-swap (Chris's word and the playing session's fresh "clear").
3. Each fix as its row says, in the playing session's flights, with its leave.

## 4. After an upstream merge

- `bridge_check.py --offline`: `cs23 markers` (the count when coded).
- Each fix upstream takes retires its row: remove our lines and markers, and say so in History.

## 5. What retires it

Upstream fixing each bug, row by row; the change set retires with its last row.

## History

| Date | Change |
| --- | --- |
| 2026-12-05 | F65: `call_tool` refuses a value outside an argument's list, and `ksp_vessels` switches only on `switch` (found by "KSP AI Bridge Developer2": the master's `info` on the station switched to it and took its locks under LunaMultiplayer; the standing rule, Chris 2026-12-03: every bug seen is fixed here and written up for upstream). |
| 2026-12-04 | F34 added and coded (Player1's station flight 006; Player1 recommended it for the build after cs32, Chris chose it); `cs23 markers` 9, `bridge_check.py` 1.28.0, offline PASS 30; in both games since 7:03 PM (builds `20261204190321`, `20261204190322`), games closed. |
| 2026-12-03 | F23 added and coded (the playing session's crew transfer on LunaMultiplayer, Bob from Kerbal X to the second game's Rendezvous Ferry; Chris's rule); `EvaControl.cs` 3 markers, `cs23 markers` 6, `bridge_check.py` 1.23.1; compiles, offline PASS 27, WARN 1. Into the game only with Chris's word (form `Mac-1203-1584`). |
| 2026-12-03 | F21 and F22 added and coded (from the test bench's T1 rerun; Chris's rule); `cs23 markers` 3; compiles, offline PASS 26. |
| 2026-12-03 | F20 added (form `Mac-1203-bdb1`, answers 1 to 3: "Yes"); part 1 coded: upstream's instructions text its own again, ours one bullet, the detail in the tools, `bridge_check.py` 1.21.0 (`cs23 markers` 1; the instructions' checks); offline PASS 26, WARN 1 (upstream's own length, part 2's). For the next swap (answer 4). |
| 2026-12-03 | Written, planned (Chris: "Note we want to fix any issues we see and document for the upstream as a rule"; form `Mac-1203-32a5`, answers 1 and 2: "Yes"). |
