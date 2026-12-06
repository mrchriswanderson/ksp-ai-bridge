---
name: cs32-winged-reentry-and-landing
description: "Change set cs32 -- what a winged craft coming home from orbit needs from the bridge, found in the second game's Dynawing flight -- the re-entry hold (ksp_attitude angle_of_attack), trim for pitch_heading in the air (F37), and three fixes to ksp_fly land: a throttle and no monopropellant in the speed hold (F32), speeds from the right air (F36), the circle sized from its circling speed and a too-fast hand-off refused (F31)"
metadata:
  status: current
  owner: Chris
  written: 2026-12-04
---

# cs32 -- Winged re-entry and landing

**What this is.** The record of the bridge changes for a shuttle coming home: why, what changed in the code, and how
each is to be tried. The findings are in [upstream-tracking](../upstream-tracking.md) (F31, F32, F36, F37); the
measurements behind them are the second game's flight 005 (the Dynawing, 2026-12-04).

| | |
| --- | --- |
| **Change set** | `cs32` |
| **Status** | `AWAITING REVIEW` (2026-12-04): coded; both variants compile; `bridge_check.py --offline` 1.27.0 passes (PASS 30, WARN 1), 30 markers. **In both games since 2026-12-04 6:22 PM** (Chris: "Can we make the changes for cs32 and update the wiki"): dev builds `20261204182222` (main game) and `20261204182223` (second game), both games closed at the install. **Not tried in flight** (sec. 5) |
| **Touches** | `src/AIBridge/Pilot/WingedFlight.cs` 1.0.0 (new, ours); upstream's: `src/AIBridge/Pilot/Autopilot.cs` (10 markers), `src/AIBridge/Pilot/Guidance.cs` (1), `src/AIBridge/Api/FlightApi.cs` (3), `src/AIBridge/Pilot/AircraftHold.cs` (1), `src/AIBridge/Pilot/AircraftPrograms.cs` (11), `src/AIBridge/Api/SurfaceApi.cs` (2), `mcp/ksp_mcp.py` (2); ours: `CustomCodeBuildScripts/bridge_check.py` 1.27.0 |
| **Depends on** | Nothing new. The tool that sets the hold's angle is the playing sessions' (`dynawing-entry`, in the station project's shared folder) |
| **Upstream** | F31, F32, F36 and F37 are upstream's code, the same at `v0.11.0`: could be offered as one pull request with the re-entry hold, once flown |
| **Related** | [cs31](cs31-realtime-stream.md) (targets a program sets, held by the bridge, sec. 4.4); [cs14](cs14-autopilot-fixes.md) (earlier autopilot fixes); [upstream-tracking](../upstream-tracking.md) F31, F32, F36, F37 |

## 1. Why (2026-12-04)

The second game's Dynawing docked at the station and came home short of the runway (flight 005). The playing session
that flew it recommended five changes; the development session reviewed them against the code, and Chris decided:
build all five, test them in a single-player save, install them only on his word.

## 2. What changed

### 2.1 The re-entry hold: `ksp_attitude` `mode=angle_of_attack`

A new attitude mode (`AttitudeMode.AngleOfAttack`, added at the end of the list so the others keep their numbers). The
nose is held `aoa` degrees above the airflow, in the plane of the lift; the lift is tilted by the bank given as `roll`
(positive with the right wing down, as `Aero.Bank`), and the wings are level when no `roll` is given. The nose follows
the flight path as it steepens, which `pitch_heading` does not: held at a fixed pitch, the angle of attack grows as the
descent steepens. Aliases: `aoa`, `reentry`. `aoa` is clamped to -30..80 and defaults to the present angle. The
direction is `WingedFlight.FromAngleOfAttack`; the bank is the existing roll controller.

The program that decides the angle stays outside the bridge: the playing sessions' `dynawing-entry` solves the range to
the end-of-entry gate and sets a new angle every 30 to 60 s (Player2 will change it to give an angle instead of a pitch).

### 2.2 F37: `pitch_heading` (and the re-entry hold) trim in the air

The attitude controller has a trim (`Autopilot.UseTrim`): it remembers the stick that holds a steady load. Only the
aircraft programs switched it on, so `pitch_heading` reacted to the error alone, and a steady aerodynamic moment left a
standing error that grew with the dynamic pressure: asked for 44°, the Dynawing held 40° at 35 km and 28° at 26 km. Now
the attitude command sets `TrimInAir` for `pitch_heading` and `angle_of_attack`, and the trim runs while the dynamic
pressure is above 0.5 kPa. It is cleared on `release`, when a program starts (a program flies with its own settings),
and by an attitude command in any other mode.

### 2.3 F32: `ksp_fly land` takes a `throttle`; no speed hold burns monopropellant

- `land` takes `throttle` (0 to 1), as `goto` and `cruise` do: held instead of the speed hold through the approach and
  the final. `throttle` 0 glides, and a glide does not go around (a glide cannot climb away): it logs once that it would
  have, and carries on to land.
- The speed hold (`AircraftHold`, every mode) leaves the throttle at zero while any lit engine burns monopropellant, the
  RCS's fuel (the Dynawing's O-10 Puffs), and says so once in the flight log; checked once a second
  (`WingedFlight.MonopropEngineLit`). A throttle given instead of a speed is still obeyed. Rocket engines on their own
  tanks stay allowed: the landing plan uses the mains at a low thrust limit as the throttle.

### 2.4 F36: speeds from the right air

- The minimum speed (below it the hold lowers the nose) is worked out again every second on the way down, for the air
  the craft is in (`WingedFlight.MinSpeedNow`: 0.85 of the speed its wings lift it at 8°, none in air thinner than
  0.01 kg/m³). Before, it was set once where the landing started: from 19 km it kept the nose at -15° all the way down.
- The approach speed is worked out for the runway's air (`WingedFlight.ApproachSpeed`: 1.2 times the lift speed at 8°,
  30 to 140 m/s), not the air where the landing started; from high up it came out at the 140 m/s cap.

### 2.5 F31: the circle sized from its circling speed; a far-too-fast hand-off refused

- "Losing height in a circle round the approach fix" sizes the circle from the speed it is flown at (1.4 times the
  approach speed), not the speed on arrival: at Mach 2.6 the old radius made a circle about 140 km across, and the
  craft flew away from the field.
- `land` refuses a hand-off faster than 3.5 times its approach speed, and at least 400 m/s
  (`WingedFlight.MaxHandOffSpeed`), with what to do instead: slow down with `goto` and `throttle` 0, then land. The
  reply gives the `approach_speed` it will fly.

## 3. Collision note

Upstream merges that touch `RunwayLandProgram` (its first tick, the circle, the speeds, the go-arounds),
`AircraftHold.Tick`'s throttle block, `Autopilot` (the mode list, `Start`, `Release`, the trim block, the status, the
mode names) or `FlightApi.Attitude` will conflict. The 30 markers are counted by `bridge_check.py --offline`.

## 4. Markers

Autopilot.cs 10, Guidance.cs 1, FlightApi.cs 3, AircraftHold.cs 1, AircraftPrograms.cs 11, SurfaceApi.cs 2,
ksp_mcp.py 2: 30.

## 5. How it is to be tried

Without the game (done 2026-12-04): both variants compile; offline checks PASS 30, WARN 1, FAIL 0.

In a single-player save first (Chris's word; the main game has `aibridge-test`), with a quicksave before each:

1. **F37**: a winged craft in the air, `ksp_attitude pitch_heading` with a high pitch (30 to 40°) while descending:
   the pitch held within a degree or two as the air thickens (before: the Dynawing sagged from 44 to 28°).
   `ksp_autopilot status` and the trace (`c_pitch`) show the stick not saturated.
2. **The re-entry hold**: `ksp_attitude mode=angle_of_attack aoa=40` from about 70 km: the angle of attack stays near
   40 while the pitch falls with the path; `roll=20` banks right with no sideslip. **Record, for the playing sessions'
   entry tool** (Player2, 2026-12-04): how well the hold keeps its angle across the range of dynamic pressure, from
   the thin air to the thick (about 0.5 to 15 kPa). Since build `20261204190321` the flight recorder writes it every
   second: afterwards, `ksp_flight_data samples` with `columns` `ut_s`, `alt_m`, `q_kpa`, `rho_kgm3`, `aoa_deg`,
   `hold_deg`, `pitch_deg`, `sideslip_deg` and `roll_deg` (cs17). Nothing need be read by hand in flight. Also check
   the sign once: in wings-level flight with no sideslip, `aoa_deg` is about `pitch_deg` less the flight path's angle
   (Player2).
3. **F32**: `ksp_fly land throttle=0` from about 5 km: no throttle, no go-around. With a monopropellant engine lit and
   no throttle given: the throttle stays at 0 and the flight log says why once.
4. **F36**: `ksp_fly land` from 15 km or more: the nose not pinned at -15° as the air thickens; the reply's
   `approach_speed` the runway's (for the Dynawing about 90 to 110 m/s, not 140).
5. **F31**: handed over high and close: the circle stays within a few km of the fix. Above the limit (for example
   Mach 1.5 near the field): refused with the message.

Then into the second game for the Dynawing's next return, only on Chris's word. (Chris then had it installed in both games
before these tries, 2026-12-04: the tries above still come first, in a single-player save.)

## 6. Licences

All ours, in this fork's own code; nothing taken from another project.

## History

| When | What |
| --- | --- |
| 2026-12-04 | Written and coded on Chris's decision (build all of F37, F32 and F36, F31 and the re-entry hold; test in a single-player save; install on his word), from the playing session's recommendations reviewed against the code. |
| 2026-12-04 | Committed (`cdb7804`). Installed in both games, 6:22 PM, games closed (builds `20261204182222`, `20261204182223`); the wiki for that build (`Home.md`, `Tools-and-autopilots.md`, `AI-Guides/bridge-tools.md`); the playing sessions told. Not yet flown. |
| 2026-12-04 | Sec. 5 test 2: the readings the entry tool needs (Player2: the angle of attack held against the one set, through the range of dynamic pressure, and the pitch). |
| 2026-12-04 | Sec. 5 test 2 reads the flight recorder's new columns (`aoa_deg`, `hold_deg`, `rho_kgm3`, cs17), in both games since 7:03 PM (builds `20261204190321`, `20261204190322`; Chris chose "Now, before the tries" for Player1's recommendation, then the players' other items). |
| 2026-12-05 | Sec. 5 test 2 flown in play (Player2, flight 008, the Dynawing on the LMP server): the hold sags as the craft slows, 40.5 deg asked, 35.3 held at 27 km, 23.4 at 12 km, and below about Mach 1.5 it no longer holds. Logged as F52 in `upstream-tracking.md`. Player2's samples show the hold exact to 36 km and then a sag that rises with the dynamic pressure. The trim stops at full stick, so the likeliest cause is the craft's pitch authority at 40 deg, not the target. The fix in our code: record the stick, and say in the flight log when the hold is at its limit. On Chris's word. |
