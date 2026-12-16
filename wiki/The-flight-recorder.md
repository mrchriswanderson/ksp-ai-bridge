# The flight recorder

Every mission of the loaded game, recorded all through its flight and kept in the save, so that a flight can be looked at afterwards, by the AI or by the player. The tool is `ksp_flight_data`.

## Why it matters in the game

A flight in KSP is watched once, as it happens. The game tells what happened in words: its results screen, which the F3 key shows ("Toggle results screen", [Key bindings](https://wiki.kerbalspaceprogram.com/wiki/Key_bindings)) and which opens by itself when the craft being flown is destroyed. A flight ends in one of a few ways. The KSP wiki calls recovery "the most rewarding way to end a mission (the others being destroying it in a crash and terminating it in the Tracking Station)" ([Recovery](https://wiki.kerbalspaceprogram.com/wiki/Recovery)). And a player can go back and fly part of it again, from a quicksave or by reverting to the launch.

The numbers between those moments are what explain a flight: how high and how fast the craft was when it turned over, how much fuel was left when the engine stopped, how hard the parachute pulled. In one of the fork's tests a parachute opened at 173 m/s with 8 g after the craft had flipped fins up, and it showed only in the recorded numbers afterwards; since then each parachute's change of state is an event of its own as well.

For an AI this matters more than for a person. An AI is slow beside a rocket, and it sees the flight only when it looks, between its tool calls. The recorder writes all through the flight, whether or not the AI is waiting on it, so the AI can look back at what happened between its looks: the moment before a failure, how a climb went, how much the game was held while it thought. It is also the record of how well an AI flew: each mission's **AI Freeze %**.

## How the game works it out

The recorder builds on how the game itself keeps a flight.

- **A mission is a launch.** The game gives every part of a launch the same mission number, and an EVA kerbal the number of its craft. The recorder files each flight under the number of the flown craft's root part ("the first part placed in the VAB or SPH", [Root part](https://wiki.kerbalspaceprogram.com/wiki/Root_part)), and names it by the launch's number, which the game counts up with every launch.
- **Going back.** The game saves the flight with F5 (Quicksave) and loads it again when F9 is held ([Key bindings](https://wiki.kerbalspaceprogram.com/wiki/Key_bindings)), and it can revert a flight to its launch. Both depend on the save's difficulty: "Allow Reverting Flights" and "Allow Quickloading" are on from Easy to Moderate and off on Hard ([Game Difficulty](https://wiki.kerbalspaceprogram.com/wiki/Game_Difficulty)). A revert to launch keeps the game's numbers, so the recorder counts the flight after it as the launch's next try. A quickload does not start a new mission: the mission goes on, its real time kept, and the quickload is counted (a mission that had ended and is loaded back flies again).
- **Time warp.** The game has two kinds. High-speed warp ("on rails", up to 100 000×) "stops all physical calculations except for gravity and collision"; physical warp (2× to 4×) keeps the physics running ([Time warp](https://wiki.kerbalspaceprogram.com/wiki/Time_warp)). The recorder tells the two apart, and counts each warp's real minutes and the game minutes they covered (**AI Warp**).
- **Pauses.** The player's own pause (the Esc menu), the game held for the AI (AI Freeze, or the AI's own pause with `ksp_time`) and slow motion are each counted apart ([Realtime AI and AI Freeze](Realtime-AI-and-AI-Freeze.md)).
- **How a mission ends.** `recovered` (the game's recovery of the craft), `lost` (no craft of the mission left), or `reverted`; until then it is `flying`.
- **The game's log.** The game writes its warnings and errors to its log. The recorder keeps those written during the flight (not the game's plain lines), with the bridge's own, up to 5,000 lines a mission; a line repeated is written once, with how many more times it came. Each error or exception is also an event of the mission (up to 200). Your home folder in any of these lines is written as `~`.
- **In multiplayer** every game counts its launches from 1, and craft from other games keep their numbers, so two missions can share a launch number: the second is `1.2` ([Multiplayer](Multiplayer.md)).

## What the bridge tells the AI

Every mission is recorded all through its flight: a row of data points every second (by default), a row at each event, every event, and the game's own log lines. It is kept in the save's own folder, `KSP/saves/<save>/AIBridge/`, for the whole game: `flights.json` holds every mission's summary, and each mission has a folder of its own (its launch number and ship) with `samples.csv`, `events.jsonl`, `summary.json` and `game-log.txt`, written as the flight goes.

`ksp_flight_data` reads it. It changes nothing in the game.

| Action | What it gives |
| --- | --- |
| `list` (default) | Each mission, latest first (its launch number, ship, outcome, AI Freeze %, the real and flight minutes, the minutes frozen for the AI and paused by the player, the real minutes in time warp and the game minutes they covered, its rows and events, its folder) and the game's totals (with the minutes in each state of the clock) |
| `summary` | One mission in full: besides the above, the time before lift-off (`before_liftoff_min`), the minutes in each state, the AI's holds (how many, the longest, the mean), the warps and their mean and highest rate, the times the player pressed Take controls or Pause AI, the quickloads, the game's errors, the highest altitude, speed, g and dynamic pressure, the craft at the start and at the end, and the crew |
| `samples` | Its rows (clock, warp, AI Freeze %, altitude, speeds, orbit, attitude, the air's angles and density, stage, fuel, delta-v, who flies, the AI's state ...): at most `rows` (200 by default) spread evenly with the event rows kept, `columns` to pick some, `from_ut` / `to_ut` for a stretch |
| `events` | Its events (staging, holds, warp, programs, funds, contracts, the game's errors): the last `last` (50 by default), `kinds` to pick some |
| `events`, in multiplayer | A funds, science or reputation change the server set (another game's, or this game's own sent back) is marked "from the server" during the flight and left out once the mission has ended; LunaMultiplayer's clock jumps at a join or rejoin are not the flight's events | <!-- r4 -->
| `export` | Writes the mission's files (`samples.csv`, `events.jsonl`, `summary.json`, `game-log.txt`; `parts` to pick some, `from_ut` / `to_ut` to cut them) into the save's `AIBridge/exports/` and gives their paths; with `to_dir` also copies them there, never overwriting unless `overwrite: true`. Only when the player asks for a copy |
| `settings` | `every_s`: the seconds between rows, 1 to 60 |

`mission` names one: its key from the list (`12`, or `12-2` for a later try), or `current` (the mission flown now, or the latest).

A mission whose craft Simulation mode placed, or whose clock it set, is marked `simulated` for good, with how many such actions (`simulation_actions`) (since r4). <!-- r4 -->

A mission launched offline with `allow_gap`, its craft having parts that do not touch what they are attached to, is marked `launched_with_gaps`, with how many (since r4). <!-- r4 -->

### The states

`summary` gives the minutes of the flight in each state of three things (`clock_min`, `flying_by_min`, `ai_min`); each row of `samples` gives the state at that moment.

| | The states |
| --- | --- |
| `clock` | `normal`; `rails` (high-speed time warp); `physics` (physical time warp); `slowed` (slow motion); `paused_ai` (frozen for the AI); `paused` (the player's own pause) |
| `flying_by` | `ai` (one of the AI's holds or programs); `plan` (a flight plan); `player` (the player's own keys or stick moved in the last 2 s); `ai_paused` (the player pressed Pause AI); `none` (nothing flies it: a coast, a fall under a parachute, the gap between two programs) |
| The AI (`ai_state` in the rows) | `working` (one of its tools is running); `thinking` (between its tools, while a hold, a program or a plan flies the ship); `idle`; `away` (no AI there) |

### The columns

Each row of `samples.csv`, in this order:

| | Columns |
| --- | --- |
| When | `local_time`, `real_s`, `ut_s` (game time), `met_s` (mission time) |
| The clock | `clock`, `warp_rate`, `time_scale`, `ai_freeze_pct` |
| Who flies | `ai_state`, `ai_tool`, `flying_by`, `ai_program`, `ai_phase`, `plan_step`, `realtime_ai` |
| Where | `body`, `situation`, `biome`, `lat_deg`, `lon_deg`, `alt_m`, `height_m` (above the ground, given below 20 km) |
| The orbit | `ap_m`, `pe_m`, `inc_deg`, `ecc`, `period_s`, `t_ap_s`, `t_pe_s` (empty on the ground; the apoapsis, period and time to apoapsis empty on an escape path) |
| Speeds and loads | `speed_surface_ms`, `speed_orbit_ms`, `speed_vertical_ms`, `g`, `mach`, `q_kpa` (the dynamic pressure), `heat_pct` (the hottest part's temperature, skin or inside, as a percentage of what destroys it) |
| Attitude | `pitch_deg`, `heading_deg`, `roll_deg`, `sas_mode` |
| Engines | `stage`, `throttle`, `thrust_kn`, `twr`, `dv_ms`, `dv_vac_ms`, `mass_t` |
| Resources | `lf`, `ox`, `mono`, `solid`, `xenon`, `ec`, `ablator`, each with its `_max` (empty when the craft carries none) |
| The craft | `crew`, `control` (full, partial or none), `signal_pct` (empty when the save has no CommNet) |
| `event` | The event the row was written for, if any |

### Columns added later

Four columns at the end of each row since build `20261204190321`, for flying through the air and for re-entry.

Six more after them, in missions recorded since 2026-12-10, name the hottest part, the one `heat_pct` is read from (since r4). <!-- r4 -->

Ten more at the end since 2026-12-16 give the whole orbit and the next part of the predicted path (since r4). <!-- r4 -->

| Column | What |
| --- | --- |
| `aoa_deg` | The angle of attack, as the attitude hold measures it (against the air, the wind taken off): positive with the nose above the airflow, as `ksp_attitude`'s `aoa`. Empty below 12 m/s through the air |
| `sideslip_deg` | The sideslip, the same way: positive with the airflow coming from the right of the nose, as `ksp_air` gives it. Empty below 12 m/s |
| `hold_deg` | The angle the attitude hold is set to: the angle of attack under `angle_of_attack`, the pitch under `pitch_heading`; empty under any other hold, or none. Beside `aoa_deg` or `pitch_deg` it shows how well the hold holds |
| `rho_kgm3` | The air's density where the craft is, in kg/m³, to 4 significant figures (about 3e-5 near 70 km, written `3.012E-05`); 0 out of the air |
| `hottest_part` | The hottest part's name | <!-- r4 -->
| `hottest_skin_pct`, `hottest_inside_pct` | Its skin's and its inside's temperatures, each as a percentage of what destroys it | <!-- r4 -->
| `hottest_shielded` | 1 when the game has it out of the airstream (inside a closed fairing or cargo bay) | <!-- r4 -->
| `hottest_exposed_pct` | The share of its skin in the air flow: low in a heat shield's wake | <!-- r4 -->
| `hottest_convection_kw` | The heat the air flow puts into it, in kW | <!-- r4 -->
| `air_margin_game_m`, `air_margin_estimate_m` | How far behind the centre of mass the air pushes on the craft, in metres, by the game's own forces and by the reckoning `ksp_build`'s aero estimate uses, for the same airflow and Mach number; negative is ahead of it: the air turns the nose further off and the craft tumbles unless its steering holds it. Empty under 2 kPa or with the nose within 0.3° of the airflow. The first time in a mission the game has the craft unstable where the estimate says stable, an `aero_check` event names the three parts the two reckon most differently | <!-- r4 -->
| `nose_off_airflow_deg` | The whole angle between the nose and the airflow, both parts together (`aoa_deg` and `sideslip_deg` are its parts), never negative: the value the `nose_off_airflow_above` condition reads. Empty below 12 m/s | <!-- r4 -->
| `lan_deg`, `argpe_deg`, `inc_fine_deg`, `ecc_fine`, `sma_m`, `mean_anomaly_deg` | The whole orbit, fine enough to work out where the craft is at any time: the longitude of the ascending node, the argument of periapsis and the inclination in degrees to 6 places, the eccentricity to 9, the semi-major axis in metres (negative on an escape path) and the mean anomaly at the row's time (in degrees; on an escape path it is not wrapped and can be large). `inc_deg` and `ecc` above are rounded, and the node and the periapsis angle were not recorded before. Empty on the ground | <!-- r4 -->
| `next_patch`, `next_body`, `next_pe_m`, `next_in_s` | How the game's predicted path goes on from this orbit: the change at its end (`encounter`, `escape`, `maneuver`), the body of the next part of the path, that part's periapsis in metres, and the seconds until the change. An encounter's periapsis on every row shows when the prediction moved. Empty when the path does not change (and the body and periapsis when the game has not worked the next part out) | <!-- r4 -->

A mission flown on through the build that added them keeps its file: its header gets the new names once, and its rows from before read as empty in them. Read the columns by their names in the header, not by place.

**AI Freeze %**, the share of the flight not held for the AI, is explained in [Realtime AI and AI Freeze](Realtime-AI-and-AI-Freeze.md). It is the flight's time over the real time it took, time warp counting as normal speed and the player's own pauses left out: 100 minutes of flight in 120 minutes is AI Freeze 83%.

### Missions and tries

* **A mission begins when the craft is first flown**, on the pad included, but its clocks and its AI Freeze % count from lift-off: planning on the pad does not lower the figure, and the time before lift-off is given apart (`before_liftoff_min`).
* **A revert to launch keeps the try that was undone as its own mission**, marked reverted, and the flight that follows is the launch's next try, a new mission whose figures start afresh (it names the reverted one in `reverted_from`): launch 12 flown again is mission `12-2`, then `12-3`.

## Using it

- **After a flight:** `list`, then `summary` of the mission. To find a moment, `events` with `kinds` (such as `staging`, `parachute`, `part_lost`, `situation`, `soi`, `autopilot`, `plan_step`, `warp`, `quickload`, `revert`, `recovered`, `funds`, `contract`, `realtime_ai`, `take_controls`, `pause_ai`, `game_error`, `aero_check`); then `samples` with `from_ut` and `to_ut` around it, and `columns` for the numbers that matter.
- **During a flight:** `mission: "current"` shows what happened while the AI was waiting, the rows of the last minutes included.
- **Comparing flights:** AI Freeze % in `list`; the higher, the better. The `flying_by_min` and `ai_min` in `summary` show who flew the ship and what the AI was doing meanwhile.
- **A copy for the player:** `export`, with `to_dir` for a folder of their choosing, and only when they ask for one. `samples.csv` opens in a spreadsheet.
- **A long flight:** `settings` with a larger `every_s` writes fewer rows.

## What it leaves out

- **Only in flight, and only the craft flown.** Rows and log lines are written only in the flight scene (the funds of a recovery still reach the mission just ended), and the rows are those of the craft being flown. While the game is paused no rows are written, but one as the pause begins and one as it ends.
- **Rows by real time.** A row comes every `every_s` real seconds, so in a time warp at 1,000× one row covers about 1,000 seconds of game time. The events of the warp are kept all the same.
- **Not every log line.** The game's plain lines are left out, and a mission keeps at most 5,000 log lines and 200 error events.
- **What it can read back at once:** `samples` gives at most 5,000 rows and `events` at most 2,000; `export` gives everything.
- **Files only in the save's folder.** `export` writes only inside the save's `AIBridge/exports/`, and copies to `to_dir` only the files it wrote there.

## See also

- On the KSP wiki: [Time warp](https://wiki.kerbalspaceprogram.com/wiki/Time_warp), [Key bindings](https://wiki.kerbalspaceprogram.com/wiki/Key_bindings), [Game Difficulty](https://wiki.kerbalspaceprogram.com/wiki/Game_Difficulty), [Recovery](https://wiki.kerbalspaceprogram.com/wiki/Recovery), [Root part](https://wiki.kerbalspaceprogram.com/wiki/Root_part).
- [Realtime AI and AI Freeze](Realtime-AI-and-AI-Freeze.md): what AI Freeze % measures, and the panel's line in flight.
- [Jobs longer than one tool call](Jobs-longer-than-one-tool-call.md): the events a wait brings back while the flight goes on.
- [Multiplayer](Multiplayer.md).
