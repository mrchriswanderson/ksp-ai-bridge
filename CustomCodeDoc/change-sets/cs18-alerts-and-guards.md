---
name: cs18-alerts-and-guards
description: Change set cs18 -- alerts and guards, a design for Chris's review -- the game itself watching the values the AI plans by (speed, altitude, apoapsis, delta-v left and the rest) every frame at any warp, and doing what the AI set beforehand when one crosses its mark - ending a wait, stopping a flight plan, cutting the throttle, stopping a warp - instead of the AI finding out at its next call. Any watched value as a wait condition, "all of" groups, a flight plan step's require and abort_if, standing alerts (ksp_alert) kept as a list with ids, states and an end each, the time ones in the game's own Alarm Clock. What the bridge does today, the design, the questions; A and C coded (compiled, not yet in the game), B and the warp guard still to come.
metadata:
  status: current
  owner: Chris
  written: 2026-12-03
---

# cs18 -- Alerts and guards

**What this is.** A design for review, with A and C coded (sec. 3.9). It covers:

- what the bridge does today when a value the AI planned around (a speed, an altitude, the fuel) crosses its mark;
- three additions, A to C, that let the game act on such a value at once, in the frame it happens, at any warp;
- how they meet the warp under thrust ("the 4x time"), Realtime AI and AI Freeze ([cs15](cs15-realtime-ai.md));
- how the alerts are kept, changed, tracked and ended, and the game's own Alarm Clock for the time ones;
- the questions for Chris, the files it would touch, and how it would be tried.

**How detailed.** It says what each part does and what the AI and the player see, with the game's paths read from
its code; enough for a yes or no on each behaviour. The code's own shape is settled when it is written, and any
difference is recorded here.

| | |
| --- | --- |
| **Change set** | `cs18` |
| **Status** | `IN PROGRESS` (A, C, the warp guard, the warp-by-rate fix and the failed plan's safe stop in the game since build `20261203104601`; T1 to T3 passed in the test save (sec. 5.1), T4 (the warp guard) to come; sec. 3.10's first part (answers 1 and 4) in the game since build `20261203110240`, batch 3 run (sec. 5.1: 4a's fix and f2, f4 for the next swap); B to come) |
| **Touches (coded)** | `src/AIBridge/Api/Conditions.cs` 1.0.0 (new, ours: A); `src/AIBridge/Api/PlanGuards.cs` 1.2.0 (new, ours: C, the safe stop, F05, F06, F24's staging wait, F25); `src/AIBridge/Api/FlightWatch.cs` 1.1.0 (new, ours: sec. 3.10, "no thrust" and flameouts); `src/AIBridge/Api/FlightFixes.cs` 1.4.0 (ours, cs14's: the rate set, the physics steps, the throttle as set); the warp guard: `src/AIBridge/Api/RealtimeAi.cs` 1.5.0 (ours, cs15's); upstream's, 56 markers: `NavApi.cs` 13, `SequenceApi.cs` 22 (F25 3, F26 2 more), `mcp/ksp_mcp.py` 11 (the wait's, the warp's and the plan's texts; the line in the instructions moved into them by cs23's F20), `FlightApi.cs` 2, `Pilot/FlightLog.cs` 1, `Pilot/Autopilot.cs` 2, `Core/BridgeHost.cs` 5; `CustomCodeBuildScripts/bridge_check.py` 1.26.0 (ours) |
| **Touches (planned)** | `src/AIBridge/Api/AlertsApi.cs` (new, ours: B, `alert`, the list, the game's Alarm Clock through its public calls); `src/AIBridge/Api/Registry.cs` (1); `mcp/ksp_mcp.py` (`ksp_alert`) |
| **Upstream** | A and C could be offered once tried: they help any AI that flies with the bridge. B with them, or ours to start with |
| **Related** | [cs14](cs14-autopilot-fixes.md) (the warp's modes, `dv_left`), [cs15](cs15-realtime-ai.md) (Realtime AI, AI Freeze, `ksp_time`), [cs17](cs17-flight-recorder-and-stats.md) (every alert would be in the flight's events) |

## 1. Why (2026-12-03)

Chris:

- "We can talk about how an alert can happen and be set to ping back the mcp for items like speed and azlt and other
  items that can ping back to the AI to check a vaule before doing the next thing. A logic ability to review when a
  event happens. What does it do today in the code?"
- After section 2's answer: "This would help with the 4x time and other events the AI planned but maybe does not
  happen as expected."

What went wrong so far, all from the journal's flights:

- **Flight 14-1, the overshoot.** A burn ran on in a 3x physics warp while the AI thought, past the periapsis it
  wanted. AI Freeze never holds a warp (cs15 sec. 2.8, rule 8), so nothing stopped it until the AI's next call.
- **Flight 14-1, the fuel.** Chris: "I think it is you did not check the fuel." No condition could stop a burn on the
  delta-v left; `fuel_below` fires only when the engines flame out. The playing session suggested `dv_left_below`.
- **Flight 12 (F11), a warp not as asked.** A 420 s warp planned on rails ran at 4x physics warp the whole time, and
  nothing told the AI while it ran.

The common thread: the AI is slow beside a rocket and hears nothing between its calls. The game sees every frame. So
the AI should say beforehand what matters and what to do, and the game should do it.

## 2. What the bridge does today

**`ksp_wait` with `until`** is the only way to be told. The AI blocks inside the call, and the game checks every
frame (`NavApi.Wait`). The wait ends as soon as any of these happens:

| Ends the wait | Where |
| --- | --- |
| One of 23 fixed conditions: `program_done`, `ut`, altitude, apoapsis and periapsis above or below, time to apoapsis or periapsis below, vertical speed above or below, surface speed above or below, height above ground below, dynamic pressure below, situation, body, a node closer than N s, `fuel_below` (flamed out), distance to the target below, scene, `sequence_done` | `NavApi.conditionKeys`, `NavApi.Met` |
| A flight event: the game's staging, a part destroyed, a crash, a crew loss, a situation or sphere-of-influence change, docking, a joint breaking, a vessel change, the launch; and the programs' and plans' own lines ("braking burn started", "flight plan step 3 of 7 done") | `FlightLog.Hook`, `Autopilot.Log` |
| The player saying something in the panel | `ChatApi.Waiting` |
| The time asked for | `timeout_s` |

The reply says why, with brief telemetry, every event since the AI's last wait, and the `watch` series if asked for.
A wait started after an event returns at once with it, unless `stop_on_event` is false (the MCP server keeps the
last event's id).

**A flight plan step's `until`** holds the plan at that step until a condition is met (`SequenceApi`), with no AI.

**The limits:**

1. **Nothing reaches the AI between its calls.** MCP answers requests; the game cannot call the AI. A value that
   crosses its mark while the AI thinks is seen at its next call.
2. **"Any of" only.** No "above 10 km and over 300 m/s".
3. **A fixed list.** Of the 21 values `watch` can sample, only some are conditions: no Mach, g-force, delta-v left,
   throttle, thrust, pitch or heading; dynamic pressure only "below".
4. **A plan's `until` comes after.** It is checked only once the step's command, and any program it started, has
   finished. It cannot stop a running burn, ascent or warp.
5. **No check before a step, no branch.** A plan runs in a line and stops at the first failed step; `optional` only
   lets a failed step be skipped.
6. **A condition met does nothing in the game.** It ends a wait. The throttle, the warp and the programs carry on.

## 3. The design

The game checks every frame, at any warp: in a 4x physics warp a frame is about a tenth of a second of game time, so
a burn stops within a frame of its mark. That is the whole point: the AI decides before, the game acts on time.

### 3.1 A. Any watched value as a condition

- **`<value>_above` and `<value>_below` for each of the 21 values `watch` knows** (`NavApi.Watcher.Known`): altitude,
  height, surface_speed, orbital_speed, vertical_speed, apoapsis, periapsis, time_to_apoapsis, time_to_periapsis,
  mach, dynamic_pressure, throttle, thrust, mass, pitch, heading, roll, g_force, distance_to_target, relative_speed,
  dv_left. One table for both: a value the AI can watch is one it can wait on.
- **New values**, also watchable: `stage_dv_left` (the current stage's delta-v, as `ksp_vessel`'s stages give it; question 3)
  and `warp_rate` (the speed the game actually runs at: 1, 2 to 4 in physics warp, 5 and up on rails).
- **`all: {...}`**: every condition inside must hold, for example
  `{"all": {"altitude_above": 10000, "surface_speed_above": 300}}`. The rest of `until` stays "any of".
- The 23 conditions of today keep their names and meanings. A name that is neither is refused at once, as now.

### 3.2 C. A flight plan's checks

Each step can have, besides `until`:

| Key | Checked | When it holds |
| --- | --- | --- |
| `require: {...}` | Once, before the step runs | The step runs. If not, the step fails with what was asked and what was read ("require dv_left_above 900: dv_left is 640"), and the plan stops (or skips the step if `optional`) |
| `abort_if: {...}` | Every frame while the step runs: its command, its program, its `until`, its warp | The safe stop (below), and the plan ends as failed, saying which and the value read |

A plan can also have its own `abort_if`, checked all through every step.

As coded: every condition in a `require` must hold ("all of"); any one in an `abort_if` fires it ("any of", as
`until`). An `abort_if` already met when its step starts fires at once. An `abort_if` ends the plan as failed even
on an `optional` step; a failed `require` follows `optional` as any failed step does.

**The safe stop:** the warp to 1x, a running program aborted (its throttle would push back), the throttle held at 0.
An attitude hold stays, so the ship keeps pointing where it was. **The AI is told with details** (Chris, form
`Mac-1203-ca71`, answer 5: "Yes, but we need to Alert the AI this happen with details"): in the frame it fires, one
flight event says which step, which condition, the value read and what the safe stop did, for example "flight plan
'deorbit' step 2 of 3 (control): abort_if dv_left 248 (below 250); the safe stop: the warp from 3x to 1x, the throttle
held at 0, the attitude hold kept (retrograde)". It ends the AI's `ksp_wait`, is in the flight recorder, and is the
plan's `error` in `ksp_flight_plan status`. The plan's end follows as a second event.

Flight 14-1's burn, with the fuel checked before and the burn ended in the game:

```json
[{"do": "attitude", "mode": "retrograde"},
 {"do": "control", "throttle": 0.3, "require": {"dv_left_above": 400},
  "until": {"periapsis_below": 30000}, "abort_if": {"dv_left_below": 250}},
 {"do": "control", "throttle": 0}]
```

**Three flight-plan bugs fixed with C** (Chris, form `Mac-1203-32a5`, answer 1: "Yes"; the same code, `SequenceApi.cs`; each then
offered upstream with its finding, style-guide sec. 2 item 3.1):

| Finding | The bug | The fix |
| --- | --- | --- |
| F05 | A staging step straight after another fails in the game's staging cool-down, and the whole plan stops | The step waits out the cool-down (`StageManager.CanSeparate`, a second or so) before staging, and fails only past it |
| F06 | A plan runs on after a quickload or revert, and a new one is refused | A quickload or revert ends the running plan and any autopilot program, and says so |
| F07 | A `wait` that times out stops the whole plan; `until`'s conditions are "any of", said nowhere | Both said in `ksp_flight_plan`'s and `ksp_wait`'s descriptions; C's `require` and `abort_if`, and A's "all of", give the plan its checks |
| F24 | A staging step after a warp step fails while the warp still slows ("Cannot stage during on-rails time warp"), and ends the plan before the re-entry steps (8c, flight LMP-001) | The staging step waits out a warp still easing to 1x as it waits out the cool-down, up to 5 s; the warp itself answers only at 1x (cs14) |
| F25 | A plan goes on after the craft flown changes (Bill's EVA at 62 km, Chris's click in the window), and its next steps act on the new craft | The plan follows the changes that are its own (staging or decoupling, a dock that merges its craft, the same craft rebuilt, a step that switches: `switch_vessel`, `eva`, `launch` ..., a program that carries on); any other change ends it in that frame, before a step acts, with the warp to 1x and nothing more (the throttle and holds now belong to a craft the player took) |
| F26 | A step's `timeout_s` under 5 s runs 5 s (a 1.46 s timed burn ran 4.9 s, 8c) | As short as 0.1 s; the settling before a step still waits up to 5 s, and the step's own time counts from after it; a pause's result to 0.01 s |

### 3.3 B. Standing alerts (`ksp_alert`)

An alert is a condition the game watches for the rest of the flight, whatever the AI is doing, with an action set
beforehand:

```text
ksp_alert set    name="periapsis low"  when={"periapsis_below": 30000}  do="cut_throttle"
ksp_alert set    name="apoapsis"  kind="time"  when={"next": "apoapsis", "margin_s": 60}  do="stop_warp"
ksp_alert list
ksp_alert update name="periapsis low"  when={"periapsis_below": 25000}
ksp_alert clear  name="periapsis low"   (or id="A1", or all=true)
```

| `do` | What the game does when it fires |
| --- | --- |
| `tell` (the default) | Only the flight event: it ends a running `ksp_wait`, with `stopped_because` "alert: periapsis low" |
| `stop_warp` | The warp to 1x, and the event |
| `cut_throttle` | The safe stop of sec. 3.2 (the warp too), and the event |
| `pause` | The game paused (as `ksp_time` pause), and the event. Refused with Realtime AI on, as `ksp_time` is |

- **Once:** it fires once, then shows in the list as fired, with the time and the value read. `repeat: true` arms it
  again once its condition stops holding.
- **Two kinds:** value alerts (this section), watched by the bridge each frame; time alerts (a time, the next
  apoapsis, periapsis, node or sphere of influence), kept in the game's own Alarm Clock (sec. 3.8). How both are
  listed, changed, tracked and ended: sec. 3.7.
- **The event** reads, for example, "alert 'periapsis low': periapsis 29,870 m (below 30,000); throttle cut, warp
  stopped". Like every flight event it is in the flight recorder (cs17) and in the next wait's reply.
- **Checked each frame from cs15's tick** in `RealtimeAi` (ours; `BridgeHost.Update` already calls it), so no new
  marker in upstream's `BridgeHost`.

**The limit on rails.** The game checks once a frame. At 100,000x a frame is half an hour or more of game time, so an
altitude alert fires late on rails. Value alerts are for burns, the air and physics warp. For a coast on rails a
time alert (sec. 3.8) is the right tool: the game's Alarm Clock steps the warp down before its time, so it stops on
time at any rate. The instructions would say so.

### 3.4 The warp under thrust ("the 4x time")

Open since Flight 14-1 (session-resume's to-do): AI Freeze leaves a warp alone, so a physics warp with the engine
burning runs on while the AI thinks. With guards there is a clean rule (question 2):

- When the AI's response time passes (cs15's gap: 1.5 s by default) and a warp runs **with an engine burning**, and
  **nothing is set to end that burn** (no `cut_throttle` or `stop_warp` alert, no flight plan), the bridge drops the
  warp to 1x.
- With Realtime AI off, AI Freeze then pauses as for any other hold. With Realtime AI on, only the drop to 1x: real
  time, not slower.
- A coast on rails (no engine burning) is left alone, as now.

So the AI may burn in warp and think, as long as it has told the game where the burn ends.

**Chris's answers** (form `Mac-1203-ca71`): the drop, answer 2: "Yes, but is this reported back to the AI when this
happens? We want control to allowed from the AI so if it know this it can turn back on the 4x." So the drop is a
flight event saying what ran and why it was dropped, and the AI may set the warp again. With Realtime AI, answer 3:
"The idea of Realtime AI is to never pause for AI Thinking and allow what happens in real time or Warp Time. So
never all the code to pause or allow AI to pause or slow down time when the Realtime AI is active." Read this way:
**with Realtime AI on, the guard never drops the warp; it only tells the AI** (the drop is time slowed for the AI's
thinking). With Realtime AI off, the drop and then AI Freeze's pause. **Decided** (Chris, form `Mac-1203-1cfd`,
answer 1: "Yes"): that reading.

**As coded** (`RealtimeAi.WarpGuard`, 1.5.0, after the swap of A and C; not yet in the game): once per gap in the AI's
thinking, after its response time (`auto_pause`'s, 1.5 s by default), checked before AI Freeze (which never holds a
warp). It acts when the game warps (any rate above 1x) with an engine burning, one of the AI's holds flies the ship,
and nothing is set to end the burn: no flight plan (its `until` and `abort_if` do), **and no autopilot program** (a
program ends its own burn; this reading of "nothing set to end that burn" is ours, recorded here). Realtime AI off:
the warp to 1x, then AI Freeze holds the game as for any other hold, unless the AI has turned AI Freeze off for its
flight (the drop still happens). Realtime AI on: the warp left alone. Either way one flight event tells the AI the
warp, the throttle, how long it had been thinking, what was done, and the periapsis, apoapsis and `dv_left`; it ends
a `ksp_wait`, and the AI may warp again. B's `cut_throttle` and `stop_warp` alerts will count as "set to end the
burn" when B is coded.

### 3.5 Realtime AI and AI Freeze

| | Realtime AI on | Realtime AI off (AI Freeze) |
| --- | --- | --- |
| A, C, and alerts that `tell`, `stop_warp` or `cut_throttle` | Allowed: none of them slows the game below real time. The safe stop ends a warp the AI set a guard on beforehand (Chris, form `Mac-1203-1cfd`, answer 2: "Yes") | Allowed |
| The warp guard (sec. 3.4) | Tells the AI only; never drops the warp (Chris, form `Mac-1203-1cfd`, answer 1: "Yes") | The drop to 1x, told to the AI, then AI Freeze's pause |
| An alert that `pause`s | Refused, with the message `ksp_time` gives | Allowed |
| A flight plan with checks | Runs on, as every plan does | Runs on: AI Freeze never holds a plan (rule 7) |

### 3.6 What the AI is told

- `ksp_wait`'s and `ksp_flight_plan`'s descriptions list the new conditions and keys.
- A line in the instructions, after "Time while you think": before a burn or a warp, say where it ends
  (`until`, `abort_if` or an alert) and check the fuel with `require`; the game then acts on time, at any warp,
  while you think.

### 3.7 The alert list: kept, reviewed, changed, ended

Chris: "How do you plan to keep these alert in a Queue so we can review them, remove them, update them, and so forth.
Will it be a list, and how do we track them? Do we give them an expire? How detailed do we go with this design?"

**A list, with a queue behind it.** The alerts set are a list: all watched at once, each until it fires, ends or is
cleared, in no order. What they produce is a queue: each firing, change and end is a flight event, in order, and the
AI reads them in order (each `ksp_wait` gives everything since its last). Nothing that fires while the AI thinks is
lost.

**Each alert's record:**

| Field | What it holds |
| --- | --- |
| `id` | `A1`, `A2`, ... for value alerts, never reused in a game; `T` and the game's own number for an alarm in its Alarm Clock (`T3`) |
| `name` | The AI's words ("periapsis low"); one armed alert to a name |
| `kind` | `value` (sec. 3.3) or `time` (sec. 3.8) |
| `when` | The conditions (value), or the time: `ut`, or the `next` `apoapsis`, `periapsis`, `soi` or `node`, with `margin_s` before it |
| `do` | `tell`, `stop_warp`, `cut_throttle` or `pause` |
| `vessel` | The vessel it watches: the one flown when it was set, by its persistent id |
| `set_by` | `ai`, or `player` for an alarm the player made in the game's Alarm Clock app |
| `state` | `armed`, `fired`, `ended` (its time ran out, or its flight ended) or `cleared` |
| `set_at`, `changed_at` | The game's time and the clock's |
| `ends` | When it ends unfired (below) |
| `repeat` | Whether it arms again once its condition stops holding (value alerts) |
| `fired` | How many times, the last time, and the value read then |

**The actions** (`ksp_alert`):

| Action | What it does |
| --- | --- |
| `set` | Makes one. Refused: past 10 armed alerts of the AI's of one kind, a name already armed, an unknown condition, `pause` with Realtime AI on |
| `list` | The armed ones, and those that fired, ended or were cleared this flight (`state` to choose); the player's alarms too, marked `player` |
| `update` | Changes an armed alert, by `id` or `name`: `when`, `do`, `ends`, `repeat`, `name`. A fired one is set again instead |
| `clear` | Ends an armed alert by `id` or `name`, or all of the AI's (`all: true`) |
| `suggest` | For one of the player's alarms (`id`): `delete`, or `change` (its time, margin or action), with `why`. The player answers Yes or No in the panel (below) |

The AI changes and clears only its own. The player's alarms are listed and heard, and the AI may suggest a change
(question 7, Chris: "Yes, but the AI can recommend they be delete or changed, and request a yes or no response"):

- `suggest` puts a row under the panel's buttons, as Take controls' question does (cs16): "The AI suggests deleting
  your alarm 'Mun transfer': <why>." with Yes and No. The panel draws it and only the player's click answers it, so the
  AI cannot answer for the player.
- Yes: the bridge makes the change in the game's Alarm Clock, logged as done "on the player's yes". No: nothing
  changes. Either answer is a flight event, so the AI's `ksp_wait` returns with it.
- One suggestion open at a time; it lapses unanswered when the flight ends. A new one waits until the open one is
  answered.

**Every alert has an end**, so nothing is left watching unseen (question 8):

- **A value alert** ends with its flight by default: the vessel recovered, destroyed or left, the flight scene left.
  A quickload or a revert ends it too: it belonged to a flight that was undone, and the AI sets it again if it still
  wants it. Sooner with `ends_in_s` (game seconds) or `ends_ut`.
- **A time alert** ends when it fires: the game deletes the AI's alarms once done (`deleteWhenDone`). Unfired, it
  stays in the game's Alarm Clock and is saved with the game, as the player's are: that is its use for a transfer
  window days away. The AI clears its own when its plan changes.

**Tracked three ways:**

- `ksp_alert` `list`, for the AI at any time;
- each set, change, firing, end and clearing as a flight event, kept by the flight recorder (cs17), so a flight's
  alerts can be read afterwards (`ksp_flight_data` `events`);
- the player sees the time alerts in the game's own Alarm Clock app, the AI's titled "AI: ..."; the value alerts on
  the panel later, with AI Freeze's setup on the Setup page (cs15 sec. 6 B2; question 5).

**Left out of the first version:** priorities, groups, an alert that sets another, conditions on another vessel, and
anything like a program. A program is kOS's work ([cs19](cs19-kos-link.md)).

### 3.8 Time alerts: the game's own Alarm Clock (read from `Assembly-CSharp.dll`, KSP 1.12.5)

Chris: "let us review the "Stock Alarm Clock" and make sure we are able to use this and set it as needed." KSP 1.12
has the Kerbal Alarm Clock built in. Read with the probe (2026-12-03):

| | |
| --- | --- |
| Where | `AlarmClockScenario`, a scenario module: one per game, its alarms saved in the save under `ALARMS` |
| Its calls (all public, static) | `CreateAlarmByType(Type)`, `GetUniqueAlarmID()`, `AddAlarm(alarm)`, `TryGetAlarm(id, ref alarm)`, `AlarmExists(id)`, `DeleteAlarm(id)`, `GetNextAlarm()`; the list itself is `alarms` |
| Kinds | `AlarmTypeRaw` (a time, for a vessel or none); `AlarmTypeManeuver` (the vessel's node, a margin, the burn's time); `AlarmTypeApoapsis`, `AlarmTypePeriapsis`, `AlarmTypeSOI` (a margin before; the time follows the orbit until it fires, `UpdateAlarmUT`); `AlarmTypeTransferWindow` (from one world to another). Mods can add kinds |
| An alarm | `title`, `description`, `ut`, `id`, `vesselId`, `vesselName`, and `actions`: `warp` (`DoNothing`, `KillWarp`, `PauseGame`), `message` (`No`, `Yes`, `YesIfOtherVessel`), `deleteWhenDone`, `playSound` |
| When it fires | Before it, the game steps the warp down so that it stops on time, even from 100,000x (`HandleWarpActions`); then the pause (`FlightDriver.SetPause`), the message, the sound, and the delete if done |
| Its events | `GameEvents.onAlarmAdded`, `onAlarmRemoving`, `onAlarmRemoved`, `onAlarmTriggered`, `onAlarmActioned` |
| Today | The bridge uses none of it |

**So yes: the bridge can set, read, change and delete the game's alarms.** The design (question 9):

- `ksp_alert` `set` with `kind: "time"` makes a game alarm for the vessel flown: `when: {"ut": ...}` (Raw), or
  `{"next": "apoapsis" | "periapsis" | "soi" | "node", "margin_s": 60}` (the matching kind), titled "AI: <name>".
- `do` maps to the game's own actions: `tell` (no warp change and no message box, only the bridge's event),
  `stop_warp` (`KillWarp`), `pause` (`PauseGame`; refused with Realtime AI on). `cut_throttle` is the bridge's: it
  does the safe stop when the game fires the alarm.
- The bridge listens to `onAlarmTriggered` for **every** alarm, the player's too: each is a flight event that ends a
  `ksp_wait` ("alarm 'Mun transfer' (the player's)"). The AI hears the player's alarms without asking.
- This removes the limit on rails (sec. 3.3): a coast to a time, an apsis, a node or a sphere of influence is a time
  alert, and the game itself brings the warp down in time.

The exact calls (how a Raw alarm takes its time, a node alarm its node) are read with the probe when it is coded.

### 3.9 As coded (A and C, 2026-12-03)

| Part | Where | What |
| --- | --- | --- |
| A | `Conditions.cs`; `NavApi.cs` 6 markers | `<value>_above` and `_below` for the 23 values `watch` knows (the 21, plus `stage_dv_left` and `warp_rate`); `all`; a name among upstream's 23 is left to upstream's `Met`, so the two never disagree; each condition met says the value read ("dv_left 248 (below 250)"); a value the game does not have now (no target, the delta-v while the game works it out again) holds nothing |
| A | `stage_dv_left` | The game's stage with the craft's current stage number (`VesselDeltaV.GetStage`, read with the probe), its actual figure in the air and the vacuum one above it; before the first staging the first stage that will fire; 0 once under way with nothing left in the current stage. Never read mid-simulation (cs14 F12): the last whole figure, up to a minute old, else none |
| C | `PlanGuards.cs`; `SequenceApi.cs` 16 markers | `require` before the step; `abort_if` (the step's and the plan's) each frame of the command (a warp is told it is abandoned and ends itself at 1x within 3 s), the program, the `until` and a pause; the safe stop and the event |
| F05 | `SequenceApi.cs`, `PlanGuards.StagingLocked` | A `control` step with `stage: true` waits out `StageManager.CanSeparate`, up to 5 s |
| F06 | `PlanGuards.PlanLoadWatch` (a component on the host, its handlers named and removed on destroy: checklist P3) | `onGameStatePostLoad` and both reverts end a running plan and release the autopilot (the loaded craft's controls left as saved), and the plan's end says why. A load the plan's own step makes (`quickload`, `revert`, `load_save`, `switch_vessel`, `launch`, `goto`, `recover`) is its own. Nothing more is sent once a load or an abort has ended a plan (upstream sent the next step's command after an abort during a scene's loading) |
| F24 | `PlanGuards.StagingLocked` (ours) | A `control` step with `stage: true` also waits while `TimeWarp.CurrentRate` is above 1x on rails (`FlightFixes.WarpEasing`), in the same 5 s |
| F25 | `PlanGuards.PlanCraft` (ours); `SequenceApi.cs` 3 markers (the plan's craft, taken at its start, checked in `Guard` every frame) | Staging and decoupling timed by `onStageActivate` and `onPartDeCoupleNewVesselComplete` on `PlanLoadWatch` (handlers removed on destroy); a dock seen as the plan's root part now in the craft flown; the end is a flight event, so it ends the AI's `ksp_wait` |
| F26 | `SequenceApi.cs` 2 markers, and the settling's block (its marker) | `timeout_s` from 0.1 s; `settleBy` the longer of 5 s and the timeout; the deadline set after the settling; "paused 1.46 s" |
| F07 | `ksp_mcp.py` | `ksp_wait`: "any of", `all`, the new names; `ksp_flight_plan`: `require`, `abort_if`, the plan's `abort_if`, a timed-out `wait` ends the plan unless optional, the staging cool-down, the load; the instructions: say where a burn or a warp ends before starting it |
| Traps | `ksp_mcp.py` (2 more markers; form `Mac-1203-9393`, answer 3, cs20 sec. 8 item 10) | `ksp_wait`: a burn moves the apsides, so a stop on the time to an apsis may never come; end a burn on `dv_left_below`, the other apsis or `program_done`. `ksp_warp`: a warp by rate runs on while the AI thinks; the warp guard. For the next swap |

Tried: `./build.sh check` (both variants), `bridge_check.py --offline` 1.20.0 (`cs18 markers` 30, 32 with the traps, 31 once cs23's F20 moved the instructions' line into the tools). Into the game
with build `20261203093915` (2026-12-03 9:39 AM, Chris's go, form `Mac-1203-1cfd`, answer 3, and the playing session's
fresh "clear"): a wait with an unknown condition is refused with our list, a non-number refused with its unit. In flight,
`bridge_check.py`'s `guards_conditions` (read only, half a second each) and sec. 5's tests 1 to 3.

### 3.10 From the other AI projects (form `Mac-1203-1051`, 2026-12-03)

The playing session compared the other AI projects for KSP 1 (its private `kspmod/ai-mcp-projects-compared.md`).
Chris's answers, for cs18:

| # | What | Chris | When |
| --- | --- | --- | --- |
| 1 | A **"no thrust" event**: the throttle up and the engines giving 0 for 3 s is one flight event, with why (on rails, no engine lit, out of propellant); each engine's flameout. A **wait says why it ended** when the AI can no longer act (Pause AI, the player's controls, the flight left), apart from "timeout". The **event log says how many events** a reader did not get | "yes" | Now, after T1's rerun |
| 4 | Two acting commands at once: upstream's way kept (a new program replaces the running one), and **the new command's reply says what it replaced** | "yes that makes sense" | With 1 |
| 5 | (a) a whole plan checked when sent, with the valid choices in each error; (b) an implausible burn refused before `execute_node`; (c) with Realtime AI on, a dead-man switch in game time that cuts the throttle of a burn with nothing set to end it, **opt-in per flight** (`ksp_auto_pause`) | "ok that sounds good" | Backlog, after cs23 |

**As coded (answers 1 and 4), 2026-12-03; in the game since build `20261203110240` (11:02, Chris's yes to testing it, form `Mac-1203-9f2e`, and the playing session's fresh "clear"):**

| What | Where | What the AI sees |
| --- | --- | --- |
| "no thrust" | `FlightWatch.cs` (new, ours), a component on the bridge's host beside `PlanLoadWatch` | One flight event when the throttle is up and the lit engines give 0 kN for 3 s of real time while the game runs, with why: on rails in time warp, no engine lit, every lit engine flamed out, or the lit engines give none. Not again until the throttle goes to 0 or thrust comes back; not on the pad, not while paused |
| Flameouts | `FlightWatch.cs` | `flameout: <parts>`, the engines of one frame in one event (each engine module counted, so a multi-mode engine is not missed) |
| A wait's end where the AI cannot act | `NavApi.cs` `Wait` (3 markers) | `stopped_because`: the player paused the AI (Pause AI pressed during the wait), took the controls (Take controls answered Yes), or the flight scene was left (another scene, a quickload or a revert; the scene named). Checked before "flight event", which the same press also logs |
| The events not shown | `FlightLog.cs` `NotShown`; `NavApi.cs` (wait, warp); `FlightApi.cs` (`events`); `ksp_mcp.py` `wait_in_game` | `events_not_shown`: those after the reader's cursor that were cut to the reply's limit (40 a wait, 20 a warp, 100 `ksp_events`) or already gone from the log's 500; the MCP server adds those it cuts to the whole wait's last 40 |
| What a new program replaced | `Autopilot.cs` (`Replaced`, `ReplacedCount`); `BridgeHost.cs` | `replaced` in the reply of the command whose own code replaced the running program, sync or async; another call running beside it (a long wait, a flight plan) is not tagged. Upstream's way kept: one program at a time |
| The AI told | `ksp_mcp.py`: `WAIT_ENDS` appended to `ksp_wait`'s description | The three ends, the two new events, `events_not_shown`, `replaced` |

Tried by: `./build.sh check`; `bridge_check.py --offline` 1.22.0 (cs18 48 markers); the MCP server's sum of the events
not shown checked with a stubbed game (61 events in three slices: 40 kept, 26 not shown). In the game after the
swap, in the test save (ref `Mac-1203-9f2e.1`): 4a, a burn on rails at 10% throttle (T1's case) gives "no thrust" within
about 3 s; 4b, a program started while a hold runs says `replaced`, and a wait beside it does not; 4c,
`events_not_shown`; 4e, a flameout; 4d, Pause AI and Take controls during a wait, waits for Chris at the panel. The
playing session's MCP server is the old one until a /mcp reconnect (Chris away): it sees the plugin's changes but
not `WAIT_ENDS` nor the server's sum of the events not shown.

## 4. Questions for Chris

1. **The order.** A and C first (conditions and the plan's checks, small, on upstream's own paths), then B (alerts)
   in the same change set? *(Recommended: yes.)*
2. **The warp under thrust (sec. 3.4).** Drop it to 1x when the AI's response time passes, only when nothing is set
   to end the burn; with AI Freeze then pause, with Realtime AI only the drop? *(Recommended: yes. It replaces the
   recommendation still open from Flight 14-1.)*
3. **Delta-v.** The whole craft's `dv_left` only, or the current stage's (`stage_dv_left`) too? *(Recommended: both:
   a stage running dry is what stops a burn early.)*
4. **The safe stop.** The warp to 1x, the program aborted, the throttle at 0, the attitude hold kept? *(Recommended:
   yes.)*
5. **The panel.** Alerts in the log and the flight recorder only to start with, and on the Setup page later with
   AI Freeze's setup (cs15 sec. 6 B2)? *(Recommended: yes.)*
6. **The list (sec. 3.7).** The record, the four actions (set, list, update, clear), at most 10 armed of the AI's of
   each kind? **Decided: yes** (Chris, form `Mac-1203-a45e`, answer 1).
7. **The player's alarms.** The AI sees them and hears them fire, but never changes or deletes them? **Decided: yes,
   with the AI's suggestions** (answer 2: "Yes, but the AI can recommend they be delete or changed, and request a yes
   or no response"): `suggest`, answered Yes or No in the panel (sec. 3.7).
8. **The ends.** A value alert ends with its flight, a quickload or a revert, or sooner if set; a time alert stays in
   the game's Alarm Clock until it fires or the AI clears it? **Decided: yes** (answer 3).
9. **The game's Alarm Clock for time alerts (sec. 3.8),** instead of the bridge watching the time itself? **Decided:
   yes** (answer 4).

Questions 1 to 5 decided on form `Mac-1203-ca71` (2026-12-03), with its question 3 (AI Freeze after the drop) and 7
(start coding):

| ca71 | Chris |
| --- | --- |
| 1. A and C first, B after | "Yes - A and C" |
| 2. The warp guard's drop | "Yes, but is this reported back to the AI when this happens? We want control to allowed from the AI so if it know this it can turn back on the 4x." |
| 3. With Realtime AI off, AI Freeze after the drop | "The idea of Realtime AI is to never pause for AI Thinking and allow what happens in real time or Warp Time. So never all the code to pause or allow AI to pause or slow down time when the Realtime AI is active." (sec. 3.4; the reading on form `Mac-1203-1cfd`) |
| 4. Delta-v | "Both" |
| 5. The safe stop | "Yes, but we need to Alert the AI this happen with details." (sec. 3.2) |
| 6. The panel | "Yes" |
| 7. Start coding A and C | "Yes - it should be clear and we are ready to fly soon." |

## 5. How it would be tried

Offline: `bridge_check.py --offline` (markers, the tools' lists). Live, read-only: an unknown condition refused, an
alert set, listed and cleared on the pad. In a flight Chris approves, through the playing session:

1. A burn in orbit at 0.1 throttle in a 2x physics warp, with `abort_if` `dv_left_below` set a little under the
   delta-v at the start: the burn stops in the game, the plan fails saying why.
2. The same with a `cut_throttle` alert on `periapsis_below`, while the AI waits on nothing: the throttle cut at the
   mark, the event in the next `ksp_wait`.
3. `require` refusing a step on purpose (`dv_left_above` far too high).
4. A burn in warp with nothing set to end it (if question 2 is yes): the drop to 1x after the response time.
5. A time alert at the next apoapsis with `stop_warp`, then `ksp_warp` rate 7: the game steps the warp down and stops
   at the margin; the alarm in the game's app titled "AI: ..."; the event in the next `ksp_wait`.
6. An alarm Chris makes in the game's app fires during a `ksp_wait`: the wait ends with it, marked the player's.
7. `update` and `clear` on the pad, and the list after a revert (the value alerts ended).
8. `suggest` on an alarm Chris made: the Yes/No row in the panel; No leaves it, Yes changes it; both answers in the
   next `ksp_wait`.

### 5.1 Results (2026-12-03, the test save `aibridge-test`, build `20261203093915`)

Flown by the playing session (form `Mac-1203-bdb1`, answer 9), "Test Probe T1" (2.91 t, Terrier) in a 100 km Kerbin
orbit put there with `dev_set_orbit`; its test log has the full record.

| Test | What | Result |
| --- | --- | --- |
| T1 (test 1) | Throttle 0.1, a warp step `rate` 1, a wait with `abort_if` `dv_left_below` 3,900 | **FAIL, from the warp** (cs14's, not the guard): the warp went on rails at 5x, nothing burned, `dv_left` stayed 3,933, the wait timed out and the plan failed; the throttle hold and the rails warp ran on after it. Again with a wait for `thrust_above` 1 first (T1b): the same. Cause: a warp by rate read `Burning` after the game had put the craft on rails, where it reads as not burning. Fixed for the next swap ([cs14](cs14-autopilot-fixes.md), `FlightFixes.cs` 1.3.0); T1 again after it |
| T1 again | As designed, on build `20261203103007` (the warp fix) | **PASS**: the warp step {"rate": 2, "mode": "physics", "note": "... (the throttle is at 10%: thrust), used physics warp: 2x"}; the burn went on in the warp (`dv_left` 3,933 to 3,899, apoapsis 100 to 143.9 km; the recorder: 16 s of game time in 8 s real); at MET 125.5 "abort_if dv_left 3,899 (below 3,900); the safe stop: the warp from 2x to 1x, the throttle held at 0, the attitude hold kept (prograde)"; the wait's snapshot after the event throttle 0, thrust 0; all held 4 s later. Seen with it: F21, F22 (cs23); a quickload from the space centre not counted by the recorder (cs17); after the safe stop the throttle hold at 0 stays, so AI Freeze still holds the game while the AI thinks (as designed) |
| T1c | The same guard at 1x, no warp step | **PASS**: at MET 1560.4 "abort_if dv_left 3,899 (below 3,900); the safe stop: the throttle held at 0, the attitude hold kept (prograde)", the plan failed, the wait ended; 3 s later throttle 0, thrust 0, `dv_left` and apoapsis held |
| T2 (test 3) | `require` `dv_left_above` 99999 on a `control` step | **PASS**: "require dv_left_above 99999: dv_left is 3,899", the throttle left at 0 |
| T3 | The plan's own `abort_if` (`dv_left_below` 3,870) firing in a later step | **PASS**: "the plan's abort_if dv_left 3,869 (below 3,870); the safe stop ...", the plan failed |

Seen with them, fixed for the next swap: the wait's vessel snapshot was taken in the frame of the guard's event, so it
still showed throttle 0.1 and thrust 6 (now two physics steps first, at most 0.5 s: `NavApi.cs`, 1 more marker); the
warp's reply gave the game's rate while it was still easing ("rate": 3 for a 5x step, and 3 again for 1x; now the
rate set). And a plan that fails for any reason other than `abort_if` left the throttle hold it set and the warp
(upstream's way): **decided** (Chris, form `Mac-1203-e9a7`, answer 3: "Yes"), any failed plan does the safe stop too
and says so, an optional step's failure carrying on as now; offered upstream on a separate yes. **In the game** since build
`20261203104601` (10:46 AM; form `Mac-1203-0ecb`), coded after build `20261203103007` (`SequenceApi.cs` 1 more marker, 33 in all; `PlanGuards.cs` 1.1.0): the failure
reads "...; the safe stop: the warp from 2x to 1x, the throttle held at 0, the attitude hold kept (prograde)", and
says nothing more when there was nothing to stop.

**Batch 3** (build `20261203110240`, sec. 3.10's first part; ref `Mac-1203-9f2e.1`, the playing session on the old MCP
server; from the test orbit `bench-orbit-100`):

| Test | What | Result |
| --- | --- | --- |
| 4a | T1's case: attitude prograde, warp `rate` 3, throttle 0.1, a wait with `abort_if` | **FAIL**: on rails at 50x for 18 s real (902 s game), no "no thrust" event. The watch read throttle 0 all through, although the AI's hold was 10% (the step's reply said 0.1): on rails the craft's control state reads 0, and `FlightWatch.cs` 1.0.0 read only that. **Fixed** for the next swap: `FlightWatch.cs` 1.1.0 takes the highest of the control state, the game's input and the AI's hold |
| 4a, also | The plan's wait timed out | **PASS**, the failed plan's safe stop: "...: timed out; the safe stop: the warp from 50x to 1x, the throttle held at 0, the attitude hold kept (prograde)" |
| 4b | A program started over another | **PASS**: a second `ksp_execute_node` while the first ran: "replaced": "the program execute maneuver node, which was running: this one took over ..."; a `ksp_wait` in the same batch of calls had no `replaced` (the client ran them one after the other, so not a true overlap). `ksp_attitude` and `ksp_execute_node` over a hold: no `replaced`, as designed (a hold is not a program; now said in the guides) |
| 4c | 45 events in one frame, then a wait | **PASS**: ids 19 to 58 shown (40), "events_not_shown": 9 (ids 10 to 18) |
| 4e | A burn to a flameout in physics warp | **PASS**: "flameout: LV-909 \"Terrier\" Liquid Fuel Engine", then 3 s real later "no thrust: the throttle is at 100% and the engines have given 0 kN for 3 s: every lit engine has flamed out (no propellant reaches it)" |
| F21 | Staging in orbit after a quickload | **PASS** (cs23): "mission clock started: the craft's first staging, in orbit (it never lifted off)", no lift-off |

Other findings of batch 3:

- **f2, fixed** for the next swap: the wait's snapshot after a plan's last step "control throttle 0" read throttle 1
  (the control state of the frame before; T1c's too), and the watched `throttle` read 0 on rails. The snapshot, the
  watched value and the vessel's summary now give the throttle as set (`FlightFixes.ThrottleSet`, 1.4.0; as F11's
  control reply), `NavApi.cs` 2 more markers and `FlightApi.cs` 1 (51 in all).
- **f4, fixed** for the next swap (cs17's, ours): at the save switch that made the test save from the career, the
  recorder's last flush of the career wrote its open mission ("Orbiter 2", Flight 14) and its list into the test
  save's folder; the test save's totals count it. `FlightRecorder.cs` 1.2.3 keeps the folder of the game it holds.
  The career's own folder is intact.
- **f1, for Chris:** a plan that ends `done` leaves a warp its steps set running (4e: physics 4x on after the plan).
- **f3, for Chris:** the snapshot's `flight_plan` keeps the last plan's end long after it ended (4a's "failed ..."
  during 4b).
- f5: the repeated `t_s` is F22, fixed in the MCP server the playing session has not reconnected to.
- 4d (Pause AI and Take controls during a wait) waits for Chris at the panel.

**Batch 3 rerun** (build `20261203133032`, from the last commit `f65ded5`, put in at Chris's restart at 13:30; form
`Mac-1203-1827` answer 2, which also answers form `Mac-1203-4106` question 1; the playing session, still on the old MCP
server; from `bench-orbit-100`):

| Test | What | Result |
| --- | --- | --- |
| 4a | As in batch 3: prograde, warp `rate` 3 (on rails, 50x), throttle 0.1, a wait for `apoapsis_above` 2,000,000 with `abort_if` `dv_left_below` 3880 | **PASS**: on rails the snapshot read throttle 0.1 (batch 3: 0) and thrust 0; about 3 s real later (MET 21.8 to 164.5 at 50x): "no thrust: the throttle is at 10% and the engines have given 0 kN for 3 s: on rails in time warp at 50x, where nothing burns (end the warp, or warp by seconds or ut, which use physics warp under thrust)". The wait then timed out as meant, and the safe stop took the warp to 1x, held the throttle at 0, kept prograde |
| f2 | A plan: throttle 0.1 (`require` `dv_left_above` 3920), a wait for `dv_left_below` 3929, throttle 0; then `ksp_wait` `sequence_done` | **PASS**: the snapshot read throttle 0 and thrust 0 in the same reply; the samples every 0.5 s: 0.1 and 6 kN four times, then 0 and 0 |

Not run: `WAIT_ENDS` and the summed `events_not_shown` (F22, f5), which need the playing session's MCP reconnect.

## 6. What retires it

Upstream adding its own conditions on any value, checks in flight plans, or alerts; each of A, B and C retires on
its own.

## History

| Date | Change |
| --- | --- |
| 2026-12-03 | F24 (the staging step's wait), F25 and F26 coded (Chris: "Also work on fixing the bugs and next items ion the list"): `PlanGuards.cs` 1.2.0, `SequenceApi.cs` 22 markers, the plan's text in `ksp_mcp.py`; both variants compile; `bridge_check.py --offline` 1.26.0 PASS 29, WARN 1 (cs18 56 of 56). Not yet in the game. |
| 2026-12-03 | Sec. 5.1 batch 3 rerun (build `20261203133032`): 4a PASS ("no thrust" on rails at 50x), f2 PASS (the snapshot's throttle as set). |
| 2026-12-03 | Sec. 5.1 batch 3 (build `20261203110240`): 4a FAIL (no "no thrust" on rails: the control state reads 0 there), fixed in `FlightWatch.cs` 1.1.0; 4b, 4c, 4e, F21 and the failed plan's safe stop PASS; f2 (the snapshot's throttle) and f4 (cs17's recorder at a save switch) fixed; f1 and f3 for Chris. For the next swap. |
| 2026-12-03 | Sec. 3.10 into the game: build `20261203110240` at 11:02 (Chris, form `Mac-1203-9f2e`: "If you yes to test then let the Session know you want to run tests"; the playing session's fresh "clear"); its tests 4a to 4e asked of the playing session (ref `Mac-1203-9f2e.1`), 4d waiting for Chris at the panel. |
| 2026-12-03 | Sec. 3.10 answers 1 and 4 coded ("As coded"): `FlightWatch.cs` ("no thrust", flameouts), the wait's three ends where the AI cannot act, `events_not_shown` (wait, warp, `ksp_events`, the MCP server's wait), `replaced` in the reply of the command that replaced a program; status and touches brought up to date (build `20261203104601`; 48 markers). For the next swap. |
| 2026-12-03 | Sec. 3.10: form `Mac-1203-1051` (the playing session's review of the other AI projects): the "no thrust" event, a wait's end when the AI cannot act, the events not shown, and what a new program replaced, now; a plan checked when sent, an implausible burn refused and an opt-in dead-man switch with Realtime AI on, after cs23. |
| 2026-12-03 | T1 again on build `20261203103007`: **PASS** (physics warp at 2x under thrust, the burn and the safe stop in the warp; sec. 5.1). cs18's flight tests 1 and 3 done; test 4 (the warp guard) next, as T4. |
| 2026-12-03 | Form `Mac-1203-e9a7`: the warp fix into the game (answer 1); a failed plan does the safe stop too (answer 3: "Yes"; sec. 5.1). |
| 2026-12-03 | Sec. 5.1: T1 to T3 flown in the test save. The guards PASS (T1c, T2, T3); T1 FAIL from cs14's warp by rate (fixed for the next swap); the wait's snapshot two physics steps after a guard's event (`NavApi.cs` 7 markers, 32 in all). |
| 2026-12-03 | The instructions' line moved into the tools' descriptions (F20, cs23 part 1, form `Mac-1203-bdb1`): `FLIGHT_PLAN_GUARDS` gained "set the warp again yourself"; 31 markers. `bridge_check.py` 1.21.0 runs `guards_conditions` in a sandbox game too: first run in flight, in the test save `aibridge-test`, all PASS. Flight tests 1 to 3 (T1 to T3) under way there (form `Mac-1203-bdb1`, answer 9). |
| 2026-12-03 | The two trap lines (form `Mac-1203-9393`, answer 3: "Yes", with the next swap): `ksp_wait` (a stop on the time to an apsis the burn moves) and `ksp_warp` (a warp by rate runs on; the warp guard); `ksp_mcp.py` 10 markers, 32 in all; offline PASS 24. |
| 2026-12-03 | A and C in the game, build `20261203093915` (9:39 AM). The warp guard coded (`RealtimeAi.cs` 1.5.0, sec. 3.4), for the next swap; a running program counts as set to end its burn. The instructions line marked (`ksp_mcp.py` 8 markers, 30 in all) and told of the warp guard. |
| 2026-12-03 | Form `Mac-1203-1cfd` (Chris): the warp guard with Realtime AI on only tells the AI, with it off drops the warp, tells the AI and AI Freeze pauses (answer 1: "Yes"); the safe stop drops the warp even with Realtime AI on (answer 2: "Yes"); the hot-swap of A and C (answer 3: "Yes"). |
| 2026-12-03 | A and C coded with F05, F06 and F07 (Chris, form `Mac-1203-ca71`, all seven answered, sec. 4): `Conditions.cs`, `PlanGuards.cs`, 29 markers, `bridge_check.py` 1.20.0; compiled, offline PASS 24 (sec. 3.9). The safe stop tells the AI with details (answer 5). The warp guard waits on Chris's reading of answer 3 (form `Mac-1203-1cfd`). |
| 2026-12-03 | F05, F06 and F07 fixed with C (Chris, form `Mac-1203-32a5`, answer 1); the order: cs10's fix, then A and C, then cs23, then cs20's code (answer 2); coding still waits on form `Mac-1203-ca71`. |
| 2026-12-03 | Questions 6 to 9 decided (Chris, form `Mac-1203-a45e`, answers 1 to 4): the list, the ends, the game's Alarm Clock, yes; the player's alarms listed and never changed by the AI, which may `suggest` a change or a delete that the player answers Yes or No in the panel (sec. 3.7, test 8). |
| 2026-12-03 | Secs. 3.7 (the list: the record, the actions, the ends, the tracking) and 3.8 (the game's own Alarm Clock, read from its code), questions 6 to 9, tests 5 to 7, "How detailed" (Chris: "let us review the "Stock Alarm Clock" and make sure we are able to use this and set it as needed. How do you plan to keep these alert in a Queue ... Do we give them an expire? How detailed do we go with this design?"). Programs moved to cs19 (kOS). |
| 2026-12-03 | Written as a design for review (Chris: "We can talk about how an alert can happen and be set to ping back the mcp ... What does it do today in the code?", then "This would help with the 4x time and other events the AI planned but maybe does not happen as expected."). Section 2 read from the code: `NavApi.Wait`, `Met`, `Watcher`; `SequenceApi`'s step runner; `FlightLog.Hook`. No code. |
