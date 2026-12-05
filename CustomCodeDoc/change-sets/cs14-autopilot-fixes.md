---
name: cs14-autopilot-fixes
description: Change set cs14 -- fixes to the autopilot's commands found in flight -- a warp right after a burn kept at 4x physics warp (F11), dv_left reading 0 during warp and on rails (F12), the physics warp fallback held at 1x under thrust (F14), two of the game's "warp to" routines at once (F17), and ksp_wait giving only its last slice's times and events (F04). Why, what it changes, the game's code behind each, how it was tried, how to keep it through an upstream merge.
metadata:
  status: current
  owner: Chris
  written: 2026-12-02
---

# cs14 -- Autopilot fixes (F11, F12, F14, F17, F04, F24)

**What this is.** The record of five fixes to upstream's flight commands, each found in our flights and written
down in [`upstream-tracking.md`](../upstream-tracking.md):
- **F11**: a warp asked for right after a burn went at 4x physics warp for all of it;
- **F12**: `dv_left` read 0 for long stretches during warp, and on rails;
- **F14** (found by Flight 13, the test of the others): under thrust above the air, the 4x physics warp fallback
  stayed at 1x, and a warp by rate had no fallback;
- **F17** (found by Flight 14-2): two of the game's "warp to" routines ran at once, and the game threw an error;
- **F04**: `ksp_wait` longer than 30 seconds gave only its last slice's times and events.

This doc covers why, what each fix changes, the game's code behind it, how it was tried, how to keep it through an
upstream merge, and what retires it. F08 (an attitude hold drifting off its heading) is not here (sec. 6).

| | |
| --- | --- |
| **Change set** | `cs14` |
| **Status** | `IN PROGRESS` |
| **Touches** | `src/AIBridge/Api/FlightFixes.cs` 1.5.0 (new, ours); `src/AIBridge/Api/NavApi.cs` (upstream's: 14 markers: the warp 11, `dv_left` 3); `src/AIBridge/Api/FlightApi.cs` (3: the control reply's throttle, the vessel's delta-v, each stage's); `mcp/ksp_mcp.py` (2: `wait_in_game`); `CustomCodeBuildScripts/bridge_check.py` 1.26.0 |
| **Upstream** | F11, F12, F14, F17 and F04 are upstream's bugs: to offer as issues or one pull request once tried in a flight |
| **Related** | [cs13](cs13-science-archive.md) (offered with it: Chris, "Let us go with 1 and 2") |

## 1. Why (2026-12-02)

The playing session reported F11 and F12 from Flight 12 (`default`, Orbiter 2, a 144 km orbit and home), and F04
from our first flight on (seen again in Flights 9, 10 and 11). Offered from the backlog as "**Autopilot fixes**
(F11 first)" with the science archive (cs13), F11 then F12 and F04, F08 last if at all. Chris: "Let us go with 1
and 2."

## 2. What it changes

### 2.1 F11: the warp after a burn

| | |
| --- | --- |
| **Seen** | A plan's `warp` 420 s at 144 km, right after a `control` throttle 0 step, went at 4x physics warp for all of it: "on-rails warp was not allowed here (atmosphere or thrust)", with no atmosphere there. The game's log: "Warping to UT:43914.3. Max Rate Allowed: 1.0x." and "Real-time resumed ... (Undershot)" |
| **Why** | The game allows on-rails warp only while the craft is not accelerating (`TimeWarp.getMaxOnRailsRateIdx`: `Vessel.geeForce` above `TimeWarp.GThreshold` caps it at 1x) and is out of the air. Right after a throttle cut the g-force takes a moment to die away. The bridge's warp (`NavApi.WarpCmd`) decides once, 3 seconds in: if game time is not moving and the rate is 0, it sets 4x physics warp and never asks again |
| **And** | The `control` step's reply read throttle 0.3: it reads `v.ctrlState.mainThrottle`, which the game updates on the next physics frame. The throttle had been set to 0 (`FlightInputHandler.state`) |
| **Fix** | `FlightFixes.SettleAfterBurn`, before the warp: with the throttle off and the craft in flight out of the air, wait up to 3 s for the g-force to fall under the game's limit (at once otherwise, and on rails). In 4x physics warp, every 3 s: once the craft coasts (`Coasting`: out of the air, throttle off, g-force under the limit), ask for rails again, up to three times. The note says what the game refused rails for, as measured (in the atmosphere, below N km; the throttle at N%; accelerating, N g; or the game's own limit), not "atmosphere or thrust"; after a start in physics warp, it says the warp went on rails after all. `control`'s reply gives the throttle as set (`FlightFixes.Throttle`) |

### 2.2 F12: `dv_left` 0 during warp

| | |
| --- | --- |
| **Seen** | `ksp_wait`'s `dv_left` read 0 during a 4x physics warp and the descent to 75 km, then 1,443 at 75 km just before the stage dropped, then 0 again (the capsule alone: right) |
| **Why** | The game's delta-v simulation, `VesselDeltaV.RunCalculations`, is a coroutine over several frames: it sets every total (`_totalDeltaVVac`, `_totalDeltaVASL`, `_totalDeltaVActual`) to 0, yields, then adds the stages back frame by frame; `IsReady` stays true from the run before. A read during a run gets 0 or a partial sum. In 4x physics warp the game's clock runs four times as fast, so its timed recalculations come four times as often. Upstream's own `FlightApi.Settle` already waits for `!SimulationRunning`; `dv_left` did not |
| **Fix** | `FlightFixes.DeltaV`: the totals read only while no simulation runs, kept, and in between the last whole ones for the same craft, up to a minute old; none rather than a 0. Used by `dv_left` (the warp's and the wait's vessel summary, `NavApi.Brief`; the wait's `dv_left` condition; `DvAvailable`) and by the vessel's `dv_total` and `dv_total_vac` (`FlightApi`), which add `dv_note` while the game is working it out again (the stage table may then be partial) |

### 2.2a F12 again: 0 on rails (Flight 13)

| | |
| --- | --- |
| **Seen** | Throttle 0.1, then a warp by rate on rails: `ksp_vessel` gave `dv_total` 0 with `dv_total_vac` 1,462, and stage 0's `dv` 0 (`dv_vac` 1,462); off rails, `dv_left` 0 for 1.4 s, then 1,461 |
| **Why** | For an engine lit and drawing fuel, the game's "actual" figure takes the thrust it gives now (`DeltaVEngineInfo.CalcThrustActual` reads `ModuleEngines.finalThrust`, when `EngineIgnited` and `requestedMassFlow` above 0). On rails an engine gives none, so the stage's actual delta-v is 0 |
| **Fix** | Above the air (or on a world with none) the vacuum figure, which is the same thing there: in `FlightFixes.DeltaV` (`dv_total`, `dv_left`) and `FlightFixes.StageDv` (each stage's `dv`) |

### 2.2b F14: the physics warp that stayed at 1x (Flight 13)

| | |
| --- | --- |
| **Seen** | A plan's `warp` 20 s under 10% thrust in orbit said "used 4x physics warp", but game time ran with the real clock (19.5 s in 19.5 s; delta-v falling 2 m/s a real second at 1.9 m/s²). `ksp_warp` rate 2 under thrust (6 kN, 0.19 g): `{"rate":1,"mode":"on_rails"}`, game time 1:1. And throttle 0.1 then rate 2 at once: on rails (the thrust had not built), so the engine did not burn |
| **Why** | The game has two warp modes, on rails (`TimeWarp.Modes.HIGH`) and physics (`LOW`). Above the air the bridge's warp puts it on rails (`PreferRails`), and in that mode `TimeWarp.setRate` checks every step above 1x against the rails limits (`getMaxOnRailsRateIdx`), so the fallback's `SetRate(3)` was held at 1x too. In physics mode those checks are skipped. A warp by rate had no fallback at all |
| **Fix** | `FlightFixes.PhysicsWarp`: the game put in its physics mode first, then the step (the fallback's 4x). A warp by rate the game held at 1x in flight, or asked for while burning (`Burning`: the throttle on, an engine lit with fuel), goes to physics warp, at most 4x, with a note why (`RateInPhysics`, `WhyRate`); its `mode` reads "none" at 1x (`ModeName`). A warp to a time asked for while burning goes to physics warp from the start (rails again once the craft coasts, as F11). The fallback's note says how fast game time ran on average, measured, so a warp held at 1x can no longer be called 4x |

### 2.2c F14 again: the warp by rate's mode and note, and a throttle just cut (Flights 14-1 and 14-2)

| | |
| --- | --- |
| **Seen** | Flight 14-1, test 1: throttle 0.1, then `ksp_warp` rate 2: `{"rate": 2.63, "mode": "physics"}`, physics warp under thrust as meant, but **no note**. And after any physics fallback, a later warp by rate stayed in physics warp instead of going on rails. Flight 14-2: a plan's `warp` 420 s right after its `control` throttle 0 step began in 4x physics warp, "then on rails" |
| **Why** | `RateInPhysics` adds the note only when it switches to physics warp itself, and returns at once when the game is already in its physics mode (`TimeWarp.WarpMode` LOW), which a physics fallback leaves set; the warp by rate never put rails back. And `Burning` reads the craft's control state as well as the throttle as set, and the game updates the control state a frame later (as F11's "And" row): right after a throttle cut the craft still looked under thrust, so the warp went to physics warp from the start, and `SettleAfterBurn` skipped its wait for the g-force |
| **Fix** | The warp by rate puts the game back in its rails mode where rails are allowed (on the ground, or above the air: `PreferRails`), unless burning; its reply has the note whenever it is physics warp (`FlightFixes.InPhysicsWarp`). `SettleAfterBurn` first waits up to 10 frames while the throttle is set to 0 but the control state still has it on (`CutJustNow`). Chris: "Yes fix the cs14 warp mode" |

### 2.2d F17: two "warp to" routines at once (Flight 14-2)

| | |
| --- | --- |
| **Seen** | As the plan's 420 s warp ended: the game's error "NullReferenceException ... at ScreenMessages.PostScreenMessage (System.String message, ScreenMessage msg) ... at TimeWarp+<autoWarpTo>d__70.MoveNext ()" (the recorder's `game_error`, UT 54757.1). The game's log before it: "Warping to UT:54778.2. Max Rate Allowed: 4.0x." and then "Warping to UT:54778.2. Max Rate Allowed: 5.0x." (two routines, the same target), one "Real-time resumed ... TgtUT Error is -25.0s. (Undershot)", then the other's "Warping down..." and the error |
| **Why** | Read in the game's code. `TimeWarp.WarpTo` only sets `setAutoWarp`; the routine (`autoWarpTo`) starts later, waits for each physics step and ends when `autoWarpEngaged` is cleared; at its end it sets `warpMessage` to null. `TimeWarp.CancelAutoWarp` only clears `autoWarpEngaged` (and does nothing to a `WarpTo` not yet begun). So a cancel and a `WarpTo` in the same frame can start a new routine, which sets the flag again before the old one looks: both run, the first to end nulls the message, and the other's next message fails. Here: the warp asked for `WarpTo`, then (2.2c) saw a burn and set physics warp, but the `WarpTo` still began, in physics mode (4.0x); 3 s later F11's "rails again" cancelled and asked again in the same frame (5.0x). Upstream's own warp start and its landed retry cancel and ask in the same frame too |
| **Fix** | `FlightFixes.StopAutoWarp` before every new `WarpTo` in the warp command (its start, the landed retry, F11's rails again) and before a warp by rate: withdraws a `WarpTo` not yet begun (`setAutoWarp`, public), cancels a running one and, when there was one (`CancelAutoWarp` returns true), waits for a physics step (`Time.fixedTime`), at most 2 s. While burning the warp asks for no `WarpTo` at all; `PhysicsWarp` withdraws one not yet begun |

### 2.3 F04: `ksp_wait`'s last slice

| | |
| --- | --- |
| **Seen** | A wait longer than one 30-second slice (`RPC_SLICE_S`) said 27, 10 and 4.7 s for waits that ran 56, 40 and 34 s (Flight 1); 15.6 and 7.7 for about 48 and 68 s (Flights 9, 10); 29.9 while the mission time went on 244 s (Flight 11). With `stop_on_event: false` the earlier slices' events were dropped, though the event cursor had moved past them |
| **Why** | `mcp/ksp_mcp.py` `wait_in_game` returned the last slice's reply; `waited_real_s` and `game_time_passed_s` are set by the plugin per request |
| **Fix** | `wait_in_game` keeps the start time, adds up each slice's game time and keeps each slice's events: the reply's `waited_real_s` is the whole wait's (measured by the MCP server), `game_time_passed_s` the sum, `events` all of them (the last 40) |

### 2.4 Upstream's files

- **F24** (8c's flight LMP-001, 2026-12-03): a flight plan's `warp` step said "arrived" while the warp still slowed,
  and the staging step after it was refused ("Cannot stage during on-rails time warp", `FlightApi.cs`: refused while
  `TimeWarp.CurrentRate` is above 1x on rails), which ended the plan before the re-entry steps. The game eases its
  rate down after the target time (`TimeWarp.FixedUpdate` lerps `curr_rate`, which `CurrentRate` reads; read with
  the probe), and where the game had already set the rate's index to 0 the warp left it easing. Now an ended warp
  answers once the rate is 1x and the craft is off rails (`FlightFixes.WaitWarpDown`, at most 5 s, so a `ksp_wait`
  slice stays inside its timeout); a warp left running on rails answers at once as before. A plan's staging step
  also waits out a warp still slowing (cs18's `PlanGuards.StagingLocked`).
- **`NavApi.cs`** (14 markers): in `WarpCmd`, the ended warp's wait for 1x (F24), the warp by rate's stop and rails mode (F17, F14), its physics warp and
  note (F14), the settle before the warp, the start's stop and no `WarpTo` while burning (F17), `railsAgain` and the
  start's game time, physics warp from the start while burning (F14), the landed retry's stop (F17), the fallback's
  physics mode (F14), the rails asked for again (and its stop, F17), the note; `DvAvailable`, the `dv_left`
  condition, `Brief`'s `dv_left`.
- **`FlightApi.cs`** (3): `Control`'s reply's throttle; the vessel's `dv_total`, `dv_total_vac`, `dv_note`; each
  stage's `dv` (the vacuum figure above the air).
- **`mcp/ksp_mcp.py`** (2): `wait_in_game`'s start, and the whole wait's times and events.

## 3. How it was tried

1. `./build.sh check`; `bridge_check.py --offline` (cs14 markers 11 of 11; 15 of 15 after Flight 13's fixes).
2. F04 without the game: `wait_in_game` with a stand-in for the bridge answering three slices (0.2 s, 10 s of game
   time each, an event in the first two, the condition met in the third).
3. Into the game (a hot-swap, the playing session's fresh "clear"): no exception; `bridge_check.py`.
4. In a flight (the playing session's next, or one Chris asks for): a `warp` right after a burn in orbit (the note;
   on rails after the settle or the retry); `dv_left` through a physics warp; a `ksp_wait` over 30 s (its times
   against the mission time, every event).

| Step | Result |
| --- | --- |
| 1 | `./build.sh check`: `ok: compiles` |
| 2 | 2026-12-02, about 8:57 PM: `waited_real_s` 0.6, `game_time_passed_s` 30.0, both events, `since_event` 1 then 2 for the later slices: PASS (upstream would have given 0.2, 10.0 and no events) |
| 3 | 2026-12-02, 9:00 PM, the tracking station (the playing session's fresh "clear", "done" sent): build `20261202210002`, loaded, no error in the game's log; `bridge_check.py` 1.13.0 PASS 56, WARN 0, FAIL 0 (cs14 markers 11 of 11) |
| 2 (live) | 2026-12-02, about 9:04 PM, the tracking station (a wait only; nothing in the game changed): the new `wait_in_game` against the running game, 70 s with `stop_on_event: false` (three slices, 30, 30 and 10 s): `waited_real_s` 70.0, `game_time_passed_s` 70.0, 70.0 s by the wall clock. Upstream would have given the last slice's 10 |
| 4 | Chris: "Yes you can run a test. Then if all looks good commit." Flown by the playing session as Flight 13 (`default`, Orbiter 2, a 144 km orbit, recovered at UT 49473). **F11: PASS** from the plan (throttle 0, then `warp` 420 s: "4x physics warp at first ..., then on rails", 141.4 to 101.1 km in 5.9 s real) and by hand (throttle 0, then `warp` 300 s at once: on rails, no note); `control`'s reply throttle 0. **F12: PASS in physics warp** (`dv_left` never 0: 2,678 through the coast in the air, 1,264 to 1,225 in 1 m/s steps under 10% thrust; `dv_note` after staging), **but 0 on rails** (2.2a). **F14 found** (2.2b). **F04 not tried**: the playing session's MCP server predated the change (Chris to reconnect it). Not all good: no commit; the fixes in 2.2a and 2.2b |
| 5 | 2026-12-02, about 9:45 PM, the space centre (the playing session's fresh "clear", "done" sent): build `20261202214451` with 2.2a and 2.2b (and cs15, cs16), loaded, no error in the game's log; `bridge_check.py` 1.14.0 PASS 56, WARN 1 (the game's own `ksc_ApplicationFocus` lock: its window not in focus), FAIL 0 |
| 6 | Next flight Chris approves, the MCP server reconnected: in orbit, throttle 0.1 then `ksp_warp` rate 2 (physics, a note); a plan's `warp` 20 s under 10% thrust (the note's measured rate about 3 to 4x; `dv_left` falling about four times as fast as the real clock); `ksp_vessel` on rails (`dv_total` equal to `dv_total_vac`); a 40 s `ksp_wait` (F04: both times about 40) |
| 6, Flight 14-1 (build `20261202224112`, Jebediah, Orbiter 2; the playing session's report, the flight still under way) | **Test 1**: throttle 0.1, then `ksp_warp` rate 2: `{"rate": 2.63, "mode": "physics"}`, measured 3x (18 s of game time in 6 s), thrust held at 6 kN. Physics warp under thrust works, but **no note**: `RateInPhysics` adds it only when it switches to physics warp itself, and returns at once when the game is already in its physics mode (`TimeWarp.WarpMode` LOW), as an earlier fallback leaves it. Seen with it: after any physics fallback, a later `ksp_warp` rate stays in physics warp instead of going on rails. Proposed: the rate path puts rails back (mode HIGH) when not burning, and says why whenever the reply is physics warp. Not yet changed. **Test 2**: a plan's 20 s warp under 10% thrust: the note "used 4x physics warp; game time ran 2x real time on average", measured 19.6 s of game time in about 9.2 s, 2.1x: the note told the truth; the 3-4x expected here was too much (the game could not keep 4x up under thrust). **F04**: a 208 s ascent wait gave the whole wait (208.2 s real, 324.4 s game): PASS. Test 3 (`ksp_vessel` on rails): not yet reported |
| 6, Flight 14-2 (the same build; Jebediah, Orbiter 2, recovered at 23:19:07; the playing session's report) | **Test 3 PASS**: `ksp_warp` rate 3 on rails at about 25x, then `ksp_vessel`: `on_rails` true, `dv_total` 1500 = `dv_total_vac` 1500. **Test 4 (F04) PASS**: `ksp_wait` 40 s, `stop_on_event` false: `waited_real_s` 40.0, `game_time_passed_s` 40.0. **F11 again**: the return plan's `warp` 420 s "4x physics warp at first ..., then on rails"; the game's log and the code show the start in physics warp came from `Burning` reading the control state a frame late (2.2c). **Found F17** (2.2d): the game's error at the warp's end, two "warp to" routines at once |
| 7 | 2026-12-02, about 11:28 PM, with 2.2c and 2.2d (Chris: "Yes fix the cs14 warp mode", "Please move forward with the changes and fixes"): `./build.sh check`: `ok: compiles`; `bridge_check.py --offline` 1.15.3: cs14 18 of 18, PASS 21, FAIL 0. Not yet in the game. Next flight: a plan's `control` throttle 0 then `warp` (on rails from the start, after the g-force: no "4x physics warp at first"); after a physics fallback, `ksp_warp` rate 3 out of the air (on rails); throttle 0.1 then rate 2 (physics, with the note); no `NullReferenceException` from `autoWarpTo` in the game's log, and one "Warping to UT" line per warp |

## 4. After an upstream merge

- `FlightFixes.cs` is ours: check it still compiles.
- Upstream's files: `grep -c 'FORK: cs14'` in `NavApi.cs` (13), `FlightApi.cs` (3), `mcp/ksp_mcp.py` (2). If
  upstream reworks the warp, the delta-v reads or `wait_in_game`, check whether it fixed the bug itself, and keep
  only what it does not cover.
- `bridge_check.py --offline` counts the markers.

## 5. What retires it

Upstream fixing F11, F12, F14, F17 and F04, from our reports or in its own way. Then the markers and `FlightFixes.cs` go, the
ledger's rows move on, and the register says `RETIRED`.

## 6. Not here: F08

F08 (an attitude hold by pitch and heading drifting 7.6 degrees off in a climb) needs the hold's code read and a
flight to tell the hold from the craft. As offered: last, if at all.

## History

| When | What |
| --- | --- |
| 2026-12-03 | F24 coded (Chris: "Also work on fixing the bugs and next items ion the list"): `FlightFixes.cs` 1.5.0 (`WarpEasing`, `WaitWarpDown`), `NavApi.cs` 14 markers; both variants compile; `bridge_check.py --offline` 1.26.0 (cs14 19 of 19). Not yet in the game. |
| 2026-12-03 | From the test bench's T1 and T1b ([cs18](cs18-alerts-and-guards.md) sec. 5.1; Chris: "Yes let us fix and review the warp bug and code"): **F14's fix had a hole.** A warp by rate under thrust above the air was set in the game's rails mode first; the game put the craft on rails before the thrust counted against it, and `Burning` (which reads a craft on rails as not burning) was read after, so no physics warp, and the burn stopped. Now `Burning` is read before the warp and a burn goes to physics warp at once (`NavApi.cs`, inside cs14's markers; `FlightFixes.cs` 1.3.0); the reply gives the rate set, not the game's rate still easing to it (`RateSet`). The "warp to" path already read it before. For the next swap. |
| 2026-12-02 | From Flight 14-2: tests 3 and 4 PASS; F17 (two "warp to" routines at once, the game's `NullReferenceException`) found in the game's log and code, and fixed (`StopAutoWarp`); the warp by rate's rails mode and its note whenever physics warp, and a throttle just cut no longer taken for a burn (2.2c; Chris: "Yes fix the cs14 warp mode"). `FlightFixes.cs` 1.2.0, `NavApi.cs` 13 markers, `bridge_check.py` 1.15.3. Compiled; not yet in the game. |
| 2026-12-02 | Flight 14-1's re-test (the playing session's report): physics warp under thrust and F04 PASS; the rate's note missing when the game was already in physics mode, and a later rate then kept in physics warp (proposed fix, not yet changed); the plan's warp note right at 2x. |
| 2026-12-02 | From Flight 13 (step 4): F12 on rails (the vacuum figure above the air) and F14 (physics warp that runs) fixed; into the game (step 5). The commit waits for step 6. |
| 2026-12-02 | Into the game (step 3): no exception, `bridge_check.py` PASS 56. A flight still to come. |
| 2026-12-02 | Written, with the code (Chris: "Let us go with 1 and 2"); compiled; F04 tried without the game. |
