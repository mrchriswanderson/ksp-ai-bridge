---
name: lmp-dock-tests-t1-t3
description: "The test plan for the LMP fork's lmp-cs01 (LunaMultiplayer issue #380, docking to a craft another player flies disconnects that player; lesson L54) -- T2, T3 and T1 with two AI-played games on one server, step by step, who does what, the checks at the server, what passes, what to record, and when to stop"
metadata:
  status: current
  owner: Chris
  written: 2026-12-05
---

# Docking tests for lmp-cs01 (#380): T2, T3, T1

**What this is.** A plan for the three in-game tests that lmp-cs01 still needs (the LMP fork's
`CustomCodeDoc/change-sets/lmp-cs01-coupling-disconnect.md`, sec. 6). Chris hands it to the two playing sessions;
the development session watches the server and both games' logs. Chris, 2026-12-05: "New designs: should I write
lmp-cs11 and lmp-cs12, and draft the T1-T3 test plan? Yes".

**Why.** On 2026-12-03 a module from one game docked to the station while the other game flew the station: that game
was disconnected and kept a station without the module (lesson L54). lmp-cs01 is meant to stop it. It is built,
reviewed and installed, but never tried.

**The client in both games**: `LmpClient.dll` SHA-1 `4d328d00...` (690,176 bytes; lmp-cs01, lmp-cs02, lmp-cs03 and
port problems 4 and 5), the same in both, checked 2026-12-05.

## 1. Ground rules

- **Test craft, not the station.** A small "Test Hub" of type Station with three free ports of one size, and a
  small "Test Tug" with one port of that size and RCS. Each in its own orbit **well away from Station Core** (for
  example 150 km circular, not the station's 100 km), so the station never loads in a test.
- **A backup before each test**: ask the development session (Chris's standing yes: it runs `/backup` and copies
  the universe and the config into the server's `backups/`). Each name goes in that test's log.
- **The same time.** Before each test, the game behind syncs forward to the other (`ksp_multiplayer sync`), and
  `status` shows both in one subspace. No time warp from then until the test ends.
- **Only the two test craft move.** No other flight, dock or undock anywhere in the universe during a test.
- **Tell the development session** "T2 starting", "T2 ended" (and so on): it makes no calls into the game flying,
  and runs the server checks of sec. 3 at each step.
- **Stop at once** if a game disconnects: change nothing in it, say so, and wait; the development session takes the
  logs first. Rejoining is the main menu and LMP's Connect (Chris's click, or cs35's `rejoin` once it is installed).

## 2. Before the first test (once)

1. Player1 launches the Test Hub to its orbit, renames it (`ksp_vessels rename`, type `station`), and leaves it
   (Space Center). A backup.
2. Player2 launches the Test Tug to a rendezvous with the Hub (within about 2 km, nearly at rest), then waits there.
3. The development session: `/vessel info Test Hub` and `/vessel info Test Tug` at the server (parts and crew), and
   `/listlocks`. These are the starting numbers.

## 3. The server's checks (the development session, at each step)

| When | Check |
| --- | --- |
| Before the dock | `/listlocks` (who holds Control, Update and UnloadedUpdate of the Hub and the Tug); `/vessel info` of both |
| Within 10 s after the dock | Both games' KSP.log for `[LMP]` lines: "Coupling of ... not done here", "Received a coupling", "Disconnected", any exception; the server log for the couple and a "Disconnected" |
| 30 s after the dock | `/vessel info Test Hub`: parts = Hub + Tug, crew as expected; the Tug no longer listed; the server's copy of the Hub has the two new ports docked (in its file in `Universe/Vessels/`, the ports' state "Docked (docker)" and "Docked (dockee)"); `/listlocks` again |
| After the undock | `/vessel info` of both again: the Hub and the Tug as before the dock; ports "Ready" |

## 4. The tests, in this order

### T2: nobody on the target (the usual case, the safest)

1. Player1 at the Space Center (no locks on the Hub). Player2 docks the Tug to a free port of the Hub (`ksp_dock`).
2. **Passes when:** no "Disconnected" and no exception in either game; Player2 flies the joined Hub; the server's
   copy has the joined part count and the two ports docked (sec. 3); Player1, looking from the tracking station,
   lists the Hub with the joined parts (`ksp_vessels list`; the part count only via the server's `/vessel info` until
   `list` shows one, Player1's note).
3. Player2 undocks the Tug and backs off 200 m. **Passes when:** both craft as before in the server's copy, in both
   games.

### T3: one game alone, the other in the tracking station

1. A backup. Player1 in the **tracking station** (it then holds the UnloadedUpdate locks of craft nobody else holds:
   the case behind the stale-copy worry). Player2 docks the Tug to another free port of the Hub.
2. **Passes when:** as T2; and `/listlocks` shows Player1's locks unchanged by the dock except for the Tug's (it is
   gone), and nothing from Player1's game replaces the joined Hub on the server within 60 s (its part count stays
   joined in `/vessel info`).
3. Player2 undocks; as T2.

### T1: the bug, the target flown by the other game

1. A backup. Player1 **flies the Test Hub** (switch to it; SAS on, the throttle closed, no program running).
   Player2, synced to Player1, docks the Tug to a free port.
2. **Passes when:** Player1's game stays connected, logs "Coupling of ... not done here; the joined vessel comes with
   the next proto update" and no "Disconnected"; within a few seconds Player1's game shows the joined part count
   and crew and still flies it; Player2's game watches it (spectating); the server's copy has the two ports docked;
   then **Player1 undocks the Tug** (it holds the controls), and both craft are as before.
3. If Player1's game disconnects: stop (sec. 1). That is the bug back, and the logs are what is needed.

## 5. What to record (each playing session, in its test log)

- The backup's name before each test.
- Each step's time (game UT and the clock), what was done, each game's `ksp_vessels list` line for the Hub.
- The pass or fail of each line of "Passes when", with the reason for a fail.
- The development session's server checks (sec. 3), which it sends to both sessions after each test.

## 6. After the tests

- All three pass: lmp-cs01 sec. 6 marked done; lesson L54's rule relaxed (the station's pilot need no longer leave
  before another player's final approach); Chris decides whether lmp-cs01 is offered upstream (#380, #660).
- A fail: the logs and the backups to the development session; lmp-cs01 reopened; L54 stays.
- The test craft carry docking ports, so the debris sweep (lmp-cs09) keeps them: de-orbit them, or keep them as
  practice targets (Chris's choice).

## 7. Seen in play so far (not the tests themselves)

Three station docks on 2026-12-05 took lmp-cs01's path in the other game, each when that game synced forward and
received the coupling it had held back. Each time that game was at the Space Center, so no one there flew the target:
like T2, but on the station and with the coupling arriving late, not live.

| When | Dock | The other game | What its KSP.log says | Disconnect |
| --- | --- | --- | --- | --- |
| 4:09:08 AM | Player2's Fuel Pod 007-02 to Station Core (docked 4:01:38, server time 12:01:38) | Player1's, at its sync to Player2 | "Coupling of dc5773a2... to 56064b63... not done here; the joined vessel comes with the next proto update"; Station Core then 60 parts there | None |
| 4:27:52 AM | Player1's Power Module B to Station Core (docked 4:24:23) | Player2's, at its sync to Player1 | "Coupling of cdf4085f... to 56064b63... not done here; ..." just after the station's proto loaded (its parts' persistentIds renumbered); Power Module B no longer listed on its own | None |
| 5:22:36 AM | Player2's Dynawing to the pod's lower port on Station Core (docked 4:57:42, undocked 5:02:31) | Player1's, at its sync to Player2 (subspace 64) | "Coupling of 6fd42650... to 56064b63... not done here; ..."; the Dynawing's own copy had already gone at 4:57:42 ("Killing vessel 6fd42650... Received a vessel remove message from server"): the removal is not held back, the coupling is | None |

The server's copy was right after each (60, then 69 parts; the new port pairs docked). The third shows an order to
know: in the game behind, the docking craft disappears at once (the server's removal), but the station shows it
joined only after that game syncs and the proto comes; in between (here 25 minutes) that game sees neither. T1, the case of #380 itself
(the other game flying the target), is still untried.

## History

| Date | Change |
| --- | --- |
| 2026-12-05 | Sec. 7: a third (the Dynawing's dock, Player1's game at 5:22 AM): no disconnect; the removal arrives at once, the coupling at the sync. |
| 2026-12-05 | Sec. 7: two docks in play took lmp-cs01's path in the other game at a sync, with no disconnect (T2-like; T1 still untried). |
| 2026-12-05 | Written (Chris: "draft the T1-T3 test plan? Yes"), from lmp-cs01 sec. 6, lesson L54, the lock behaviour read in LMP's code today, and the server's `/listlocks` and `/vessel info`. |
