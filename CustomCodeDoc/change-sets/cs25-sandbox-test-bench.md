---
name: cs25-sandbox-test-bench
description: Change set cs25 -- the sandbox test bench -- a sandbox save made for testing (aibridge-test), marked as the test bench, where the bridge's flights are tried with the game's cheats when a test needs them, seen in the panel and the flight recorder, and never in a player's own game. From the playing session's proposal, with the development session's review; Chris's answers (form Mac-1203-bdb1). The tests that need no cheat run now in a plain sandbox save; the code (the mark, dev_cheats, the panel line, the recorder's mark) comes after cs23. Development builds only.
metadata:
  status: current
  owner: Chris
  written: 2026-12-03
---

# cs25 -- The sandbox test bench

**What this is.** The record of the test bench: why, what it adds, Chris's answers, what runs before its code and what
waits for it, how to keep it through an upstream merge, and what retires it. The proposal is the playing session's,
in its repository's `kspmod/kspmodtest/README.md` (private), with its first test cases (T1 to T10); this page says
what was decided and what the fork will build.

| | |
| --- | --- |
| **Change set** | `cs25` |
| **Status** | `IN PROGRESS`: decided (form `Mac-1203-bdb1`, answers 5 to 9); the test save in use since 2026-12-03 for T1 to T3, with no code of cs25; the code after cs23 |
| **Touches (planned)** | `src/AIBridge/Api/TestBench.cs` (new, ours, `#if DEV`: the mark, `dev_cheats`, the cheats switched off on leaving); `src/AIBridge/Api/Registry.cs` (upstream's: 1 marker); `src/AIBridge/Core/PanelStatus.cs` (ours, cs07: the panel's line); `src/AIBridge/Core/FlightRecorder.cs` (ours, cs17: the mission's mark); `CustomCodeBuildScripts/bridge_check.py` (ours); no change to `ksp_mcp.py` (the commands reached with `ksp_raw`, as upstream's `dev_` commands) |
| **Upstream** | Ours; offered only if upstream asks. Upstream's `dev_` commands stay as they are |
| **Related** | [cs18](cs18-alerts-and-guards.md) (its flight tests are T1 to T4), [cs24](cs24-ai-computer-part.md) (T6, the part's try), [cs17](cs17-flight-recorder-and-stats.md) (the recorder), [cs19](cs19-kos-link.md) (sec. 8: MechJeb as a yardstick in the bench), [cs23](cs23-upstream-bugs-fixed-here.md) (comes first) |

## 1. Why (2026-12-03)

The playing session proposed a sandbox save for trying the bridge's changes without risking the career: the
craft put straight into the orbit a test needs, and the game's cheats (infinite propellant, unbreakable joints ...)
when a test needs one. Form `Mac-1203-bdb1`:

| # | Question | Chris |
| --- | --- | --- |
| 5 | cs25 as proposed, with the development session's changes (sec. 2); the code after cs23? | "Yes" |
| 6 | The save named `aibridge-test`; cheats only in the marked test save; all 13 `CheatOptions` flags, each off by default; development builds only? | "Yes" |
| 7 | The test runner only after T1 to T3 have run by hand? | "Yes after" |
| 8 | A standing yes for test batches in the test save: the playing session runs a batch without asking each time, tells the development session before and after, posts a panel line before anything that moves the craft or the view; never in the career, never across a hot-swap? | "Yes" |
| 9 | cs18's flight tests 1 to 3 (T1 to T3) now, before cs25's code (none needs a cheat), in a new sandbox save? | "Yes - we will have a sandbox game session for this. We can still record the results as part of the testing and review" |

## 2. What it adds (as decided)

1. **The test save.** `aibridge-test`, a sandbox save, marked as the test bench by a file in its `AIBridge/` folder
   (as `realtime_ai.txt` marks Realtime AI, cs15). Our new commands are refused in any save without the mark.
2. **The cheats, by command** (`dev_cheats`): reads the game's cheats and sets those named. The game's
   `CheatOptions` has **13** flags (read with the probe; the proposal listed 12): `PauseOnVesselUnpack`,
   `UnbreakableJoints`, `NoCrashDamage`, `IgnoreMaxTemperature`, `InfinitePropellant`, `InfiniteElectricity`,
   `BiomesVisible`, `AllowPartClipping`, `NonStrictAttachmentOrientation`, `IgnoreAgencyMindsetOnContracts`,
   `IgnoreEVAConstructionMassLimit`, `IgnoreKerbalInventoryLimits`, `MiddleMouseClickSetPosition`. Each off by default.
3. **Switched off on leaving.** The cheats belong to the running game, not to a save, and **the game never resets
   them on a load** (read with the probe: only the Alt+F12 window and its toggles write them). So the bench switches
   off **the cheats it switched on itself** when the test save is left (another save loads, the main menu, the
   bridge unloads); the player's own Alt+F12 choices stay as the game leaves them.
4. **Upstream's `dev_set_orbit` and `dev_set_position` unchanged:** they keep upstream's rule (any sandbox save).
   Only our new commands (`dev_cheats`, later `dev_refill` and `dev_spawn`) need the mark.
5. **Seen and recorded:** the panel's line while a cheat is on (`PanelStatus.cs`); a flight event for each cheat
   switched; the flight recorder marks such a mission (`test_bench: true`, the cheats on), so its figures are never
   read as a real flight's.
6. **Checked:** `bridge_check.py` gives a WARN when a cheat is on outside the test save (a warning: the player may
   have set it).
7. **Development builds only**, as upstream's `dev_` commands.
8. **The test runner** (each test a file, run by a script, pass or fail): after T1 to T3 (answer 7).

## 3. Before the code: the tests that need no cheat

T1 to T3 (cs18's flight tests 1 to 3), T4 (the warp guard, after the next swap), T6 (cs24's part, after a game
restart), T9 and T10 need no cheat: they run in `aibridge-test` with upstream's `new_save` and `dev_set_orbit`.
First run 2026-12-03 (answer 9): the career saved first, then `aibridge-test`, "Test Probe T1" put in a 100 km Kerbin
orbit; `bridge_check.py` 1.21.0 live in that flight (its window from the playing session): every flight check PASS.
The results of T1 to T3 are recorded in [cs18](cs18-alerts-and-guards.md) sec. 5, and in the playing session's test
log.

**The rules** (answer 8): only in the test save; the development session told before and after each batch; a panel
line before anything that moves the craft or the view; a batch never in the career and never across a hot-swap; a
test is not a flight (its results go to the test log and, as findings, to the development session).

## 4. How it will be tried (when coded)

1. `./build.sh check`; `bridge_check.py --offline` (`cs25 markers`).
2. Into the game at a hot-swap (Chris's word and the playing session's fresh "clear").
3. In `aibridge-test`: the mark read; `dev_cheats` refused in another sandbox save; a cheat on, the panel's line and
   the flight event; another save loaded: the cheat off again, the player's own Alt+F12 choice kept.

## 5. After an upstream merge

- `bridge_check.py --offline`: `cs25 markers` (1, `Registry.cs`). If upstream adds its own cheats command, compare
  and prefer upstream's.

## 6. What retires it

Nothing planned: the bench is ours. It retires if Chris drops it.

## 7. Licences

The proposal's licence notes stay in the private sessions repository (style-guide sec. 2 item 6). `CheatOptions` is
the game's own API, read from the player's install; nothing of the game's is copied here.

## History

| Date | Change |
| --- | --- |
| 2026-12-03 | Written from the playing session's proposal and the development session's review (13 flags; the game never resets the cheats; only the bench's own switched off; upstream's `dev_` commands unchanged; the files), with Chris's answers (form `Mac-1203-bdb1`, 5 to 9: "Yes" each). The test save `aibridge-test` made and first flown the same day for T1 to T3, with no code of cs25. |
