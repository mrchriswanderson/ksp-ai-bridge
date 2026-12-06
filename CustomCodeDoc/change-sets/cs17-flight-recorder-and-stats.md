---
name: cs17-flight-recorder-and-stats
description: Change set cs17 -- the flight recorder and its stats -- every mission recorded all through its flight (a row of data points a second, every event, the game's log lines), with AI Freeze % (its flight time over its real time; time warp counting as normal speed, the AI's freezes and slowing down not, the player's own pauses left out) and its time in each state; kept in the save's own folder for the whole game by flight; read and exported with the flight_data command and the ksp_flight_data MCP tool; the figure on the panel in flight. What it does, the decisions, the game's paths, how it was tried, how to keep it through an upstream merge. Realtime AI and AI Freeze themselves are cs15.
metadata:
  status: current
  owner: Chris
  written: 2026-12-02
---

# cs17 -- The flight recorder and its stats

**What this is.** The record of the flight recorder. It covers:

- what is recorded for each mission, and how AI Freeze % is worked out;
- where the files are kept, and what the game does with them;
- `flight_data` and `ksp_flight_data`, which read and export them, with every file format, and what is never exported;
- the AI Freeze line on the panel;
- the decisions taken, how it was tried, and how to keep it through an upstream merge.

The switch whose freezes AI Freeze % measures, Realtime AI, is [cs15](cs15-realtime-ai.md): cs15 changes how the game
runs, this change set records what happened.

| | |
| --- | --- |
| **Change set** | `cs17` |
| **Status** | `IN PROGRESS` (compiled; not yet in the game) |
| **Touches** | `src/AIBridge/Api/FlightRecorder.cs` 1.3.0 (new, ours: the missions, the samples, the events, the clock's states, the files); `src/AIBridge/Api/FlightDataApi.cs` 1.0.0 (new, ours: `flight_data`); `src/AIBridge/Core/SaveData.cs` 1.0.0 (new, ours, shared with cs15: the save's `AIBridge/` folder); `src/AIBridge/Core/PanelStatus.cs` 1.1.1 (ours, cs07's: the AI Freeze line); `src/AIBridge/Core/TakeControls.cs` 1.1.0 (ours, cs16's: `Asked`, `Taken`); `src/AIBridge/Api/RealtimeAi.cs` 1.1.0 (ours, cs15's: `Recorded`); `src/AIBridge/Api/Registry.cs` (upstream's: 1 marker); `mcp/ksp_mcp.py` (1: `ksp_flight_data`, whose description names the air's columns since 2026-12-04); `CustomCodeBuildScripts/bridge_check.py` 1.15.0 |
| **Upstream** | Ours to start with; could be offered with cs15 |
| **Related** | [cs15](cs15-realtime-ai.md) (Realtime AI and AI Freeze: its freezes are what AI Freeze % measures), [cs16](cs16-take-controls-confirm.md) (Take controls, counted), [cs07](cs07-ai-status-colors.md) (the ship's block on the panel), [cs14](cs14-autopilot-fixes.md) (the warp's modes, the delta-v read), [cs04](cs04-input-locks-and-game-log.md) (the game's log) |

## 1. Why (2026-12-02)

With AI Freeze (cs15) the game pauses while the AI thinks, so a flight takes longer in real time than in the game.
Chris: "The stat for each flight would be called "AI Freeze %" so if the flight was 100 minutes and the real time was
120 minutes, because of AI Waiting, note that any increase in time rate like 4x that counts as normal time, it is
counted when it is slowed down or paused. So 100 minutes / 120 minutes is AI Freeze 83%." Then:

- "We would track this by each mission, and we track these states so the AI Bridge MOD / mcp can call those stats for
  the whole game by flight. Create a CS for this and let us review the design."
- "For a log stat, can you recommend some data points to store, like the time, current AI Freeze %, the speed,
  Velocity, stage, fuel, location, etc.. So we can review later if we want."
- Through the playing session: "Where are the log data files going to be stored? Can we have a dump API documented so
  the data can be extracted if needed?" and "Note for the data storage we want in the saved data area, I would think."
- "What will the UI look like for the AI Freeze %?", then "Can you start coding?"
- "Please ask me any questions in regards to this and the AI real-time/AI freeze percentage, and document that all in
  a new CS17, also including the flight recorder for all this information." The answers are in section 3.
- "Wait let us move all the AI Freeze and AI Realtime ion to CS15 and the stats into CS17", "I propose this becuase
  they are different."

Before cs17, nothing in the bridge recorded a flight by itself:

- telemetry, events and tool replies lived only in each Claude session's transcript;
- `ksp_wait` samples only while a wait runs;
- the game overwrites `KSP.log` and `Player.log` at every start.

## 2. What it does

### 2.1 A mission

| | |
| --- | --- |
| **Which mission** | The active craft's `rootPart.missionID`. At launch the game gives every part the same `missionID` and `launchID` (`ShipConstruction.AssembleForLaunch`, which also counts `Game.launchID` up). A kerbal going on EVA gets its craft's copied (`FlightEVA.onGoForEVA`), and dropped stages keep theirs |
| **Its number** | The game's `launchID`: one count per game. The ship's name goes beside it. A launch flown again after a revert to launch is its next **try**, its own mission: `flight_data` names them "12" (the first try, or the latest when asked) and "12-2", "12-3" |
| **Begins** | When the craft is first flown, on the pad included (the AI getting ready): its rows and events from then. **Its clocks and AI Freeze % count from lift-off**; the time before is given apart (`before_liftoff_min`) (Chris, in Flight 14-1: "during the planning on the lauch pad the AI does not need to pause the system. It is better that it does not so the AI Freeze is not recorded") |
| **Recorded while** | In flight, the scene ready, a craft of the mission the active one. A quickload carries on the same mission, since the save keeps the ids. A visit to the tracking station and back carries on too, without counting the time away ("left the flight" in the events). Flying another mission's craft records for that mission |
| **Ends** | Recovered (`GameEvents.onVesselRecovered`); lost (after `onVesselWillDestroy`, no craft of it left that is not debris); reverted (`OnRevertToLaunchFlightState`, `OnRevertToPrelaunchFlightState`: the try is kept as its own mission, marked "reverted", and the next one names it in `reverted_from`). **A revert to launch keeps the game's ids and stays in flight** (the game puts back the state it kept at launch): the craft after it is the launch's next try ("12-2"), a new mission, its figure starting afresh. Until 1.1.0 it was added to the reverted mission (Flight 14-1) |
| **Docking** | Two missions' craft docked become one craft with one root part; it records for the root part's mission |
| **Funds, science, reputation, contracts** | Filed under the mission in flight, or the one that ended in the last 2 minutes (a recovery pays after the flight) |

### 2.2 The states, and AI Freeze %

Each frame in flight after lift-off adds its real time to the mission (`Time.unscaledDeltaTime`, at most 1 second, so a
stall or the computer asleep does not count as hours); on the pad, only to `before_liftoff_min`. The time is filed under one state of each of three kinds:

| Kind | States |
| --- | --- |
| **The game's clock** (`clock`) | `normal` (1x); `rails` (time warp on rails); `physics` (physics warp); `slowed` (speed under 1); `paused_ai` (frozen for the AI: cs15's AI Freeze, or the AI's own pause, `ksp_time`); `slowed` includes the AI's slow motion and a slow hold of its auto pause; `paused` (the player's: the Esc menu, the game's own pause) |
| **Who flies** (`flying_by`) | `ai` (one of its holds or programs: `Autopilot.Engaged`); `plan` (a flight plan: `SequenceApi.Running`); `player` (nothing of the AI's engaged: no hold, program or plan, so the controls are the player's, whether or not anyone touches them; the AI's coasts between commands count here too, as Flight 14-2's 3.7 min); `ai_paused` (the player's Pause AI) |
| **The AI** (`ai_state`) | `working` (one of its tools running: `Company.Busy`); `thinking` (between its tools, with something of its own flying the ship); `idle`; `away` (no AI session: `AiStatus.Present` false) |

A frame's **flight time** is its real time times the game's speed, capped at 1 (`Time.timeScale`, clamped to 0..1): a
frame in any time warp counts in full, a frozen frame not at all, a frame at half speed half.

**AI Freeze % = flight time ÷ (real time − the player's own pauses)**, at most 100%:

- time warp counts as normal speed;
- the AI's freezes and slowing down count against it;
- **the player's own pauses (Esc) are left out** (Chris: "Only the AI's freezes"); they are recorded, as
  `player_pauses_min`.

So 100 minutes of flight time in 120 real minutes, none of them the player's pauses, is **AI Freeze 83%**. The game's
figure (`totals`) is worked the same way over all its missions.

Also counted for each mission:

- the AI's freezes: how many, the longest, the mean; the gaps the AI's thinking ran on (cs15's log);
- Take controls: asked, and answered Yes (cs16);
- Pause AI; quickloads; the warps; the game time;
- the game's log lines kept, and its errors;
- the highest altitude, speed, g and dynamic pressure.

### 2.3 What is recorded

**Samples.** One row a second of real time while the game runs (the interval a setting, 1 to 60 s: `flight_data`
`settings`); while paused, one row as the pause starts and one as it ends; and a row at each event, marked with it. The
65 columns, and since 2026-12-04 four more at the end (**The air**, below), 69 in all:

| Group | Columns (units in the names) |
| --- | --- |
| **When** | `local_time` (the Mac's, `yyyy-MM-dd HH:mm:ss`); `real_s` (since the mission began); `ut_s` (game time); `met_s` (mission time) |
| **The clock** | `clock` (2.2); `warp_rate`; `time_scale`; `ai_freeze_pct` (so far) |
| **The AI** | `ai_state`; `ai_tool` (the tool running); `flying_by`; `ai_program`, `ai_phase` (the autopilot's program and phase, or its hold); `plan_step` (the flight plan's step); `realtime_ai` (1 on, 0 off: cs15) |
| **Where** | `body`; `situation` (prelaunch, flying, sub_orbital, orbiting, escaping, landed, splashed); `biome`; `lat_deg`, `lon_deg`; `alt_m` (above sea level); `height_m` (above the ground, under 20 km) |
| **The orbit** (empty when landed) | `ap_m`, `pe_m`; `inc_deg`; `ecc`; `period_s`; `t_ap_s`, `t_pe_s` |
| **Motion** | `speed_surface_ms`, `speed_orbit_ms`, `speed_vertical_ms`; `g`; `mach`; `q_kpa` (dynamic pressure); `heat_pct` (the hottest part's share of its limit) |
| **Attitude** | `pitch_deg`, `heading_deg`, `roll_deg`; `sas_mode` |
| **Propulsion** | `stage`; `throttle` (0 to 1); `thrust_kn`; `twr`; `dv_ms`, `dv_vac_ms` (delta-v left, as cs14 reads it); `mass_t` |
| **Resources** (the craft's amount, and its most) | `lf`, `lf_max`; `ox`, `ox_max`; `mono`, `mono_max`; `solid`, `solid_max`; `xenon`, `xenon_max`; `ec`, `ec_max`; `ablator`, `ablator_max` |
| **Crew and comms** | `crew` (on board); `control` (full, partial, none); `signal_pct` (CommNet) |
| **Event** | `event` (the kind, when the row was made for one) |
| **The air** (since 2026-12-04, `FlightRecorder.cs` 1.3.0; after `event`) | `aoa_deg`, `sideslip_deg` (as the attitude hold measures them, against the air with the wind taken off: the angle of attack positive with the nose above the airflow, as `ksp_attitude`'s `aoa`; the sideslip positive with the airflow from the right of the nose, as `ksp_air`; both empty below 12 m/s through the air); `hold_deg` (the angle the attitude hold is set to: the angle of attack under `angle_of_attack`, the pitch under `pitch_heading`, else empty); `rho_kgm3` (the air's density, 4 significant figures, `3.012E-05` near 70 km; 0 out of the air) |

New columns only ever go at the end. A mission flown on through the build that adds them keeps its `samples.csv`: its
header gets the full list once (when the recorder next writes to it, once a game session), and its older rows read as
empty in the new columns. A reader goes by the header's names.

One row a second for a 45-minute flight is about 2,700 rows, a few hundred KB.

**Events**, one line each as they happen, by `kind`:

| Kind | What |
| --- | --- |
| `mission` | began, back to it, flying it, left the flight, lost |
| `recovered`, `revert`, `quickload`, `switch`, `docking` | the mission's end or a change of craft or save |
| `staging`, `part_lost`, `situation`, `soi`, `autopilot`, `plan_step`, `flight_log` | the autopilot's flight log, line by line, sorted by its words |
| `warp` | a warp's start and end |
| `realtime_ai` | cs15's lines: a freeze and its end, a gap run on, switched on or off |
| `take_controls`, `pause_ai` | the player's buttons |
| `contract`, `funds`, `science`, `reputation` | a contract accepted, an objective done, completed, failed, cancelled; the money, with the game's reason |
| `game_error` | the game's errors and exceptions (at most 200 a mission) |

**The game's log lines.** Its errors, exceptions, asserts and warnings, and the bridge's own lines
(`Application.logMessageReceivedThreaded`, as cs04's hook), so they survive the game's restart. A line repeated at once
is written once; at most 5,000 a mission. The home folder is written as `~`.

### 2.4 Where it is kept

In the save's own folder (Chris: "in the saved data area"), beside `persistent.sfs` (`SaveData`, shared with cs15).
Each game keeps its own flights, they go with the save, and the plugin needs no outside path:

```
KSP/saves/<save>/AIBridge/
  flights.json                   every mission's summary (2.5), the game's list
  flights/<launchID> <ship>/     (launchID in four digits: "0012 Orbiter 3"; a later try "0012-2 Orbiter 3")
    samples.csv                  the samples (2.3): a header line, then a row a line; appended as the flight goes
    events.jsonl                 the events, one JSON object a line; appended
    game-log.txt                 the game's log lines; appended
    summary.json                 the mission's summary, rewritten as it goes
  exports/                       what flight_data export writes (2.5)
  realtime_ai.txt, realtime_ai.log   cs15's switch and log
```

Rows and lines are written every 5 seconds, the summaries and `flights.json` every 30 seconds and on leaving the flight;
a crash loses a few seconds at most. On a hot-swap the recorder writes everything out before it goes.

**No backup but the game folder's.** The save's folder is in no git repository. The data is lost with the game folder
unless that is backed up. The playing session's journal (`ksp-ai-bridge-sessions`) cites these files by path; it has
read-only access to the game folder, and copies a file in only when Chris asks (with `ksp_flight_data` `export`
`to_dir`).

**What the game does with the folder** (read in its code, KSP 1.12.5):

| The game | What happens to `AIBridge/` |
| --- | --- |
| Quicksave, a named save | The game writes its `.sfs` (and `.loadmeta`) only; `AIBridge/` is not touched |
| Quickload, loading a save | The game reads its `.sfs` only. The recordings stay as they were: **the real time spent since the quicksave stays counted**, which is why they are not kept inside `persistent.sfs` |
| Revert to launch or to the editor | Held in the game's memory, no files; `AIBridge/` is not touched (the try is marked reverted) |
| Its own backups | The game keeps `Backup/` in the same folder for `persistent.sfs`; `AIBridge/` is not copied there |
| Deleting a save in the Load Game dialog | The whole game: `LoadGameDialog.ConfirmDeleteGame` deletes the folder `saves/<save>`, **`AIBridge/` with it**. One named save of it: only that `.sfs` |
| The Load Game list | Lists `.sfs` files; a folder without one does not appear |

### 2.5 The dump API

**`flight_data`** is the bridge's command. Nothing in the game changes, and it is allowed while the AI is paused. It
needs a game loaded. `mission` is a `launch_id` from `list`, or `current` (the mission flown now, or the latest):

| Action | Parameters | Gives |
| --- | --- | --- |
| `list` (default) | none | `game`, `folder`, `every_s`; `totals` (missions, AI Freeze % over all, real and flight minutes, the minutes in each clock state); `missions`, latest first: `mission` (its key: "12", "12-2"), `launch_id`, `try`, `mission_id`, `ship`, `began`, `began_ut`, `ended`, `ended_ut`, `outcome` (flying, recovered, lost, reverted), `ai_freeze_pct`, `real_min`, `flight_min`, `frozen_for_ai_min`, `player_pauses_min`, `ai_warp_min`, `ai_warp_game_min` (2.10), `rows`, `events`, `flying_now`, `reverted_from`, `folder` |
| `summary` | `mission` | All of the list's, and: `liftoff_ut`, `before_liftoff_min`, `game_time_s`, `ai_warp_rate_mean`, `ai_warp_rate_max`, `clock_min`, `flying_by_min`, `ai_min` (the minutes in each state), `holds`, `hold_longest_s`, `hold_mean_s`, `run_ons`, `take_controls_asked`, `take_controls_taken`, `pause_ai`, `quickloads`, `warps`, `log_lines`, `game_errors`, `max` (alt_m, speed_ms, g, q_kpa), `start` and `end` (world, situation, orbit, funds, science, reputation), `crew` |
| `samples` | `mission`, `from_ut`, `to_ut`, `columns` (a list; all by default), `rows` (at most so many, 200 by default, up to 5,000) | The rows inline, numbers as numbers: `columns`, `rows`, `total_rows`, `shown_rows`. Thinned evenly, the event rows kept first (up to half) |
| `events` | `mission`, `from_ut`, `to_ut`, `kinds` (a list), `last` (50 by default, up to 2,000) | The latest events inline: `events`, `total_events`, `shown_events` |
| `export` | `mission`, `from_ut`, `to_ut` (the whole mission by default), `parts` (samples, events, summary, game_log; all by default) | Writes the files, cut to the range, into `AIBridge/exports/<launchID> <ship>[ UT <from>-<to>]/` in the save's folder; gives `folder` (from the game's folder), `path` and each file's `name`, `path`, `bytes` |
| `settings` | `every_s` (1 to 60) | Sets the seconds between rows; with nothing, says it |

**`ksp_flight_data`** is the MCP tool. It takes the same actions and parameters, plus, for `export`, `to_dir`: a folder
on the Mac to copy the exported files into. The MCP server makes the folder if it is missing, copies only files from
inside the save folder's `AIBridge/exports/` (never a `bridge.json`), and does not overwrite a file there unless asked
(`overwrite: true`). Its reply adds `copied_to`, `copied` and `not_copied`. Without `to_dir`, the files stay in the
save's folder and their paths are given.

**Why the plugin writes only inside the save's folder.** The bridge listens on a local port. A command that wrote
wherever it was told would be a way to write any file, for anything holding the bridge's token. The MCP server runs as
the caller's own process, and copies with the access it already has.

**File formats:**

- **`samples.csv`**: UTF-8, comma-separated, a header line of the column names in 2.3, `.` for decimals, an empty
  field for a value that does not apply (the orbit when landed), text with a comma or quote in double quotes.
- **`events.jsonl`**: one JSON object a line: `{"local": "2026-12-02 22:30:05", "real_s": n, "ut_s": n, "met_s": n,
  "kind": "staging", "text": "the line as said"}` (`met_s` empty out of flight).
- **`summary.json`**: the mission, as `flight_data` `summary` gives it.
- **`flights.json`**: the game's list of missions, what the recorder reads back when the game is loaded (its own
  fields, in seconds).
- **`game-log.txt`**: one line each, `local time | UT n | the game's log type | the line`.

**Never exported, never written there:**

- `GameData/AIBridge/PluginData/bridge.json` and the bridge's token;
- the panel's settings;
- any file outside the save's `AIBridge/` folder.

### 2.6 The panel

In flight only, a fourth line in the ship's block between the thin lines, in its small size
(`PanelStatus.DrawShip`, from `FlightRecorder.PanelLine`):

```
 Connected      waiting on the ship · ksp_wait · 12 s            [Aa] [–] [×]
 ────────────────────────────────────────────────────────────────────────────
 Autopilot: ascent · gravity turn
 Kerbin, flying, 24.3 km · Ap 81.2 km · Pe -540 km
 Stage 3 · liquid fuel 62% · dv 2,678 m/s
 AI Freeze 83% · 1 h 40 min of flight in 2 h 00 min · frozen for the AI 18 min
 ────────────────────────────────────────────────────────────────────────────
```

- **The figure's color**: green at 90% and above, amber from 75% to 89%, red below 75%.
- **One line**, never wrapping: cut short at its end when the panel is narrow, the figure kept whole. Under 10 minutes
  the times have their seconds ("4 min 36 s of flight in 5 min 13 s"); whole minutes made "5 min of flight in 5 min"
  beside 88% in Flight 14-1.
- **The breakdown is its tooltip** (`PanelLook.DrawTooltip`, cs05 1.8.2): real and flight time, the time frozen for
  the AI (how many freezes, the longest), the player's pauses, the time slowed, that time warp counts as normal speed.
  First drawn as lines under it while the pointer was over it, which made the panel grow and shrink (Chris, in Flight
  14: "the AI Bridge panel is expanding by it's self while I move around").
- **While the game is frozen for the AI**: the heading says so (cs15), and the figure falls as the seconds go by.
- **Minimized**: the one ship line ends with "· AI Freeze 83%" (the ship's words cut short first).
- **When the flight ends**: a line in the panel's middle, "Flight over: Orbiter 3 · AI Freeze 83% (1 h 40 min of
  flight in 2 h 00 min ...)", or "Left the flight: ..." on going to the space centre with the mission still flying.
- **Out of flight**: no line; `flight_data` `list` has every mission's figure.

### 2.7 Ours

| File | What |
| --- | --- |
| `FlightRecorder.cs` (new) | A component on the bridge's own object (so a hot-swap's `DestroyImmediate` calls its `OnDestroy`: written out, unhooked). Hooks the game's events (2.1, 2.3), `RealtimeAi.Recorded` and the game's log; each frame in flight: the mission, the clock, the rows, the events; the files; `Missions`, `Current`, `Describe`, `Totals`, `PanelLine` |
| `FlightDataApi.cs` (new) | `flight_data` (2.5): reads the files, thins, cuts, exports |
| `SaveData.cs` (new, with cs15) | The save's folder, `KSP/saves/<save>/AIBridge/`, made when first asked for; a path as the bridge tells it ("saves/...") |
| `PanelStatus.cs` 1.1.1 | The AI Freeze line, its breakdown as its tooltip, the minimized figure (2.6) |
| `TakeControls.cs` 1.1.0 | `Asked` and `Taken`, counted |
| `RealtimeAi.cs` 1.1.0 | `Recorded`, each of cs15's lines given to the recorder |

### 2.8 Upstream's files

- **`Registry.cs`** (1): `FlightRecorder.Register(host);` (which adds the component and registers `flight_data`).
- **`mcp/ksp_mcp.py`** (1): the `ksp_flight_data` tool.

### 2.9 The game's own paths (read from `Assembly-CSharp.dll`, KSP 1.12.5)

| What | The game's code |
| --- | --- |
| A mission's ids | `Part.missionID`, `Part.launchID`, set in `ShipConstruction.AssembleForLaunch` (`Game.launchID++`); `FlightEVA.onGoForEVA` copies them; `ProtoPartSnapshot.missionID`. A launch from the editor makes new ids; **a revert to launch keeps them** (`FlightDriver.RevertToLaunch` loads `PostInitState`, kept at launch) and stays in the flight scene |
| A revert and a load | `FlightDriver.RevertToLaunch` fires `onGameStatePostLoad` and then `OnRevertToLaunchFlightState`, in the same call, and ends with `HighLogic.LoadScene`, so the flight scene loads again and `onFlightReady` fires: a quickload is told from a revert only then |
| Its end | `GameEvents.onVesselRecovered(ProtoVessel, bool)`; `onVesselWillDestroy` (before `Vessel.Die` sets the state `DEAD`); `OnRevertToLaunchFlightState`, `OnRevertToPrelaunchFlightState` |
| A quickload | `onGameStatePostLoad(ConfigNode)` (not during a revert) |
| Money and contracts | `OnFundsChanged(double, TransactionReasons)`, `OnScienceChanged`, `OnReputationChanged`; `Contract.onAccepted`, `onCompleted`, `onFailed`, `onCancelled`, `onParameterChange`. A revert or a quickload loads the funds, science and reputation back without these events, so each change is measured from the values read again once the flight is ready |
| The ship | `Vessel.ControlLevel` (none, partial, full); `CommNetVessel.SignalStrength`; `Vessel.GetConnectedResourceTotals` |
| The clock | `TimeWarp.CurrentRate`, `TimeWarp.WarpMode` (HIGH rails, LOW physics), `Time.timeScale`, `FlightDriver.Pause` |

### 2.10 AI Warp

Chris, in Flight 14-1: "Maybe we can also record the stat for AI Warp, which is the amount of time the AI doex greater
than 1x the time", "Could be a stat to track for the log", then "Any warp of time we can record as AI Warp, if that
makes it easier." So **any time warp**, whoever began it, as a stat in the flight's record (`summary.json`,
`flight_data`, the game's totals), not on the panel. `FlightRecorder.cs` 1.2.0.

| Field | What it is |
| --- | --- |
| `ai_warp_min` | The real time with time going faster than 1x, on rails or in physics warp (the clock's `rails` and `physics` minutes together). In `list`, the summary and the game's totals |
| `ai_warp_game_min` | The game time those warps covered: how far time was skipped ahead. In `list`, the summary and the totals |
| `ai_warp_rate_mean`, `ai_warp_rate_max` | Game time over real time in them, and the highest rate. In the summary |
| `warps` | How many (as before) |
| The `warp` events | At its start, the rate asked for ("time warp began: 50x on rails"; until 1.2.0 the game's rate of the moment, which climbs to it, so "1x on rails"); at its end, how long and how far ("time warp ended: 42 s real, 35 min of game time (50x on average)") |

Like the other clocks, it counts from lift-off. AI Freeze % is unchanged: time warp still counts as normal speed in it.

**Decisions** (Chris: "if that makes it easier"; the rest as recommended): any warp, not only the AI's; both the real
time and the game time; both warp modes; the log only.

## 3. Decisions

| # | Question | Decided |
| --- | --- | --- |
| 1 | When does a mission begin: when the craft is first flown, or at lift-off? | **When first flown**, the time before lift-off shown apart (Chris, 2026-12-02). Then, in Flight 14-1: the clocks and AI Freeze % from lift-off, no AI Freeze on the pad (cs15) (Chris: "during the planning on the lauch pad the AI does not need to pause the system") |
| 2 | Pauses: as first defined, every pause counting, or only the AI's? | **Only the AI's freezes** (Chris): the player's own Esc pauses are recorded but left out of AI Freeze %; slowing down still counts (the first definition: "it is counted when it is slowed down or paused") |
| 3 | A sample row each second, and one at each event? | **Every second** (Chris); the interval a setting, 1 to 60 s |
| 4 | One change set for Realtime AI, AI Freeze and the stats? | First **one cs17 for all** (Chris), then **split**: the switch and the freeze in cs15, the stats here (Chris: "they are different") |
| 5 | The panel's line as in 2.6? | Built as shown (Chris: "What will the UI look like for the AI Freeze %?", then "Can you start coding?"); the breakdown on a hover line, the panel having no tooltips |
| 6 | Where the data is kept | The save's folder (Chris: "we want in the saved data area") |
| 7 | A revert: its own mission, or added to the next try? | Its own, marked reverted, named in the next try (as recommended; not asked again). Flight 14-1 found it added to the next try (Chris: "the AI Freeze did not reset for this flight ... I think that is a bug"): fixed in 1.1.0, the next try its own mission ("12-2") |
| 8 | The columns in 2.3 | As listed (as recommended) |
| 9 | Flights flown before cs17 | Left out: nothing kept their real time |
| 10 | The export | The plugin writes only in the save's folder; the MCP tool copies to a folder named by the caller |
| 11 | The game's log lines | Errors, warnings and the bridge's own (every line is mostly the game's loading noise) |
| 12 | The game's list: `flights.cfg` (the game's ConfigNode) or JSON? | `flights.json`, like the other files: one format to read |

## 4. How it was tried

1. `./build.sh check`; `bridge_check.py --offline`: cs17's markers 2 of 2; `ksp_flight_data` among our tools.
2. Into the game (a hot-swap after the playing session's fresh "clear"): `flight_data` `list` (empty or the missions
   since, no error); `bridge_check.py` live: `flight_data` list and summary (ids unique, AI Freeze % within 0 to 100,
   kept in the save's `AIBridge/` folder, the summary agreeing with the list).
3. A flight, with the playing session told:
   - the summary's real time checked against a stopwatch;
   - an AI freeze and an Esc pause, each in its own state, the Esc pause left out of the figure;
   - a time warp counted as normal;
   - a quickload carrying on the same mission;
   - a row a second, and the event rows at staging;
   - the panel's line, its colors, the breakdown under the mouse, the minimized figure;
   - the files in the save's folder;
   - `ksp_flight_data` `export` with `to_dir`, its files opened in a spreadsheet and read as JSON.

| Step | Result |
| --- | --- |
| 1 | 2026-12-02, about 10:25 PM: `./build.sh check`: `ok: compiles`. `bridge_check.py --offline` 1.15.0: cs17 2 of 2, MCP tools 51 listed, ours among them; PASS 21, FAIL 0 |
| 2 | 2026-12-02, 10:41 PM: build `20261202224112` into the game (the playing session's fresh "clear"); `bridge_check.py` live: `flight_data` list (0 missions, the game's AI Freeze 100%), kept in `saves/default/AIBridge/`: PASS |
| 3 (under way) | Flight 14-1 (Jebediah, Orbiter 2, from about 10:47 PM): the mission recorded (`flights.json`, `flights/`); the panel's line "AI Freeze 88% · 5 min of flight in 5 min · frozen for the AI 38 s" (Chris's screenshot). Found: the panel grew under the pointer (the breakdown's lines), whole minutes beside 88%: both fixed, compiled (not yet in the game). The AI read `ksp_flight_data` during the flight to see when its burn stopped. **Found: the flight after a revert added to the reverted mission.** Flight 14-1 was reverted to launch at 23:01:05 (`ksp_flight_save` `revert_to_launch`, Chris's choice); Flight 14-2 (Chris's name for the retry) flew from the pad, and `flight_data` still listed one mission, launch 12, "reverted" yet `flying_now`, its real time running on (AI Freeze 79.2% for both flights). The game keeps the ids in a revert to launch and stays in flight, so the recorder never entered a new mission; the revert was also counted as a quickload (the game's post-load event comes first). Fixed in `FlightRecorder.cs` 1.1.0 (tries, the quickload decided when the flight is ready), compiled, not yet in the game. Flights 14-1 and 14-2 stay together in mission 12's files |
| 3, Flight 14-2 (the same build; recovered at 23:19:07; the playing session's report) | The panel's line "AI Freeze 80% · 15 min of flight in 18 min · frozen for the AI 4 min" (amber); at recovery "Flight over: Orbiter 2 · AI Freeze 88% (27 min of flight in 31 min; frozen for the AI 4 min)", both with Flight 14-1 (the fixed bug). Mission 12 at the end: 88.3%, 31.1 min real, 27.5 min of flight, 3.6 min frozen for the AI, 1,701 rows, 130 events, 6.24 g at most, recovered. Found: **(a)** the recovery's changes measured against the reverted try's values, "funds -6,544 (VesselRecovery) = 292574" and "science -1.0" for +3,056 and +0.1 (the mission's start values right): a revert loads them back with no change event. Fixed in `FlightRecorder.cs` 1.2.1 (`Baselines`, read again at `onFlightReady`), compiled, not yet in the game. **(b)** one `game_error`, the game's `NullReferenceException` in `ScreenMessages.PostScreenMessage` from its "warp to" routine: two of them at once, not the recorder or AI Freeze; fixed in cs14 (F17). **(c)** `quickloads` 1 was the revert (fixed in 1.1.0); `flying_by` `player` 3.7 min is time with no hold, program or plan engaged (the pad's now left out): meant, explained in 2.2. **(d)** the last flight plan's "failed" status reported after the revert: upstream's, added to upstream-tracking F06 |

## 5. After an upstream merge

- `FlightRecorder.cs`, `FlightDataApi.cs`, `SaveData.cs`, `PanelStatus.cs` are ours: check they still compile.
- Upstream's files: `grep -c 'FORK: cs17'` in `Registry.cs` and `mcp/ksp_mcp.py` (1 each). If upstream reworks the
  registry or the MCP server's tool list, put them back beside it.
- If upstream changes `Company` (`Busy`, `Doing`), `Autopilot` (`Engaged`, `Program`, `Log`) or `SequenceApi`, check the
  states in 2.2 still read right.
- `bridge_check.py --offline` counts the markers.

## 6. What retires it

Upstream taking it, from a pull request or in its own way. Then the markers and the two files go, `PanelStatus.cs`
loses its line, and the register says `RETIRED`. If cs15 retires first, the `paused_ai` state and the freeze counts
stay at nothing.

## History

| When | What |
| --- | --- |
| 2026-12-05 | F40 coded (Chris: "put a higher priority on bugs that you created"): each flight-log line in `events.jsonl` with the time it happened (`FlightLog.ForEachSince`, a marker; `FlightRecorder.cs` 1.3.1); not installed. |
| 2026-12-04 | `FlightRecorder.cs` 1.3.0: the air's columns, `aoa_deg` and `sideslip_deg` (Chris chose "Now, before the tries" for Player1's recommendation, for cs32's test 2), then `hold_deg` and `rho_kgm3` (Player2's request, on Chris's word); a file begun by an older build gets the full header once. Compiles; offline PASS 30. In both games since 7:03 PM (builds `20261204190321`, `20261204190322`), games closed; not yet in a flight. |
| 2026-12-03 | `FlightRecorder.cs` 1.2.4: a recovered mission's last event by the craft's shown name, not a stock craft's `#autoLOC_` tag (Chris: "Also work on fixing the bugs and next items ion the list"). |
| 2026-12-03 | Found by the test bench (cs18 sec. 5.1, batch 3, f4): at a save switch (`new_save` from the career) the recorder's last flush of the career ran after the game named the new save, and wrote the career's open mission ("Orbiter 2", Flight 14) and its list into the test save's folder (`saves/aibridge-test/AIBridge/flights/0012 Orbiter 2/`), so the test save's totals count it; the career's own folder intact. `FlightRecorder.cs` 1.2.3 keeps the folder of the game whose missions it holds. Compiled; for the next swap. |
| 2026-12-03 | The AI's own pause (cs15's `ksp_time`) counted as frozen for the AI (`paused_ai`), not as the player's pause (`FlightRecorder.cs` 1.2.2). Compiled; not yet in the game. |
| 2026-12-02 | From Flight 14-2 (step 3's last row): funds, science and reputation measured from the values read again once a flight is ready (`FlightRecorder.cs` 1.2.1); `flying_by` `player` explained; the game's error traced to cs14's warp (F17); "Flight 15" renamed Flight 14-2, Chris's name. Compiled; not yet in the game. |
| 2026-12-02 | AI Warp coded (2.10; Chris: "Any warp of time we can record as AI Warp, if that makes it easier"): `FlightRecorder.cs` 1.2.0, the warp events' rate and length; `ksp_flight_data`'s text. Compiled; not yet in the game. |
| 2026-12-02 | AI Warp planned, for review (2.10; Chris: "Maybe we can also record the stat for AI Warp, which is the amount of time the AI doex greater than 1x the time", "Could be a stat to track for the log"). |
| 2026-12-02 | From Flight 14-1 (Chris: "the AI Freeze did not reset for this flight ... I think that is a bug"; and "during the planning on the lauch pad the AI does not need to pause the system. It is better that it does not so the AI Freeze is not recorded"): a revert to launch's next flight is the launch's next try, its own mission ("12-2"); the quickload told from a revert when the flight is ready; the clocks and AI Freeze % from lift-off. `FlightRecorder.cs` 1.1.0, `FlightDataApi.cs` 1.1.0 (missions by key), `ksp_flight_data`'s text, `bridge_check.py` 1.15.2. Compiled; not yet in the game. |
| 2026-12-02 | From Flight 14-1: the AI Freeze line on one line, its breakdown a tooltip (it made the panel grow: Chris, "the AI Bridge panel is expanding by it's self while I move around"); seconds under 10 minutes. `PanelStatus.cs` 1.1.1, `FlightRecorder.cs` 1.0.1, `PanelLook.cs` 1.8.2 (cs05). Compiled; not yet in the game. |
| 2026-12-02 | Split: the stats here, Realtime AI and AI Freeze back in cs15 (Chris: "Wait let us move all the AI Freeze and AI Realtime ion to CS15 and the stats into CS17", "I propose this becuase they are different"); renamed from `cs17-flight-recorder-and-ai-freeze.md`. The record of the code as built, the decisions in section 3. |
| 2026-12-02 | Coded (Chris: "Can you start coding?"): `FlightRecorder.cs`, `FlightDataApi.cs`, `SaveData.cs`, the panel's line, `ksp_flight_data`, `bridge_check.py` 1.15.0; compiled. Chris's answers: "When first flown", "Only the AI's freezes", "Every second". |
| 2026-12-02 | The panel's line drawn (Chris: "What will the UI look like for the AI Freeze %?"). |
| 2026-12-02 | The flight recorder and the dump API added to the design, the data in the save's folder (Chris, through the playing session: "Can we have a dump API documented so the data can be extracted if needed?", "we want in the saved data area"); what the game does with the folder read in its code. Renamed from `cs17-flight-stats-and-ai-freeze.md`. |
| 2026-12-02 | Written as a design for review (Chris: "Create a CS for this and let us review the design"; the data points: "can you recommend some data points to store"). |
