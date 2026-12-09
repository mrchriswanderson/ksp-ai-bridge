# Jobs longer than one tool call

Claude's apps limit how long a single tool call may run (the Claude desktop app's own chat has been reported to cut calls at about a minute; Claude Code, in the same app, ran calls of twenty minutes to the end: see [Limits](Limits.md)), and a Mun transfer takes longer than that. Three things keep that from mattering:

* **Flight plans.** `ksp_flight_plan` hands the game a list of steps ("launch, reach orbit, transfer, capture, save") and the plugin runs them one after another by itself. Nothing is waiting on a call.
* **A measured call budget.** The server does not guess the limit. It starts at a safe 45 seconds, tries longer waits when nothing is at stake, notices when the client cancels or abandons a call, and remembers the result per client in `PluginData/mcp_call_limits.json`. `ksp_wait` accepts timeouts up to an hour and simply returns "call again" at the measured budget. `ksp_call_limit` shows or re-measures it. Within a call the server waits in slices of 30 seconds; the reply covers the whole wait (its real and game time, and every event of every slice), not only the last slice.
* **A raised ceiling where the client allows it.** `setup.sh` (a source checkout) or `install.py` (a download) writes `"timeout": 3600000` for the server in `.mcp.json`, and for clients with a shell there is `python3 mcp/ksp_mcp.py wait '{"sequence_done": true}' 1800`, which blocks in the background until the game reports the condition.

## What stops a flight plan

A plan runs its steps one after another and stops at the first that fails: every step after it is skipped, safety steps too. So a plan that fails does the safe stop itself: the warp to 1x, a running autopilot program stopped, the throttle held at 0, the attitude hold kept, and its failure says what it did ("...; the safe stop: the warp from 2x to 1x, the throttle held at 0, the attitude hold kept (prograde)"). A step marked `optional` that fails does not end the plan, and stops nothing.

* **A `wait` whose `timeout_s` passes fails** (its conditions not met in that many real seconds), and so ends the plan. Mark a wait `"optional": true` when the plan must go on regardless, and put nothing that can fail before a safety step.
* **A wait's conditions are "any of":** it ends when any one holds. For "this and that", put them in one group: `{"all": {"altitude_above": 10000, "surface_speed_above": 300}}` holds only when every condition in it does. One exception (since r4): `body` beside conditions on the flight qualifies them, so `{"altitude_below": 60000, "body": "Kerbin"}` is "below 60 km at Kerbin". Alone, or beside only `ut`, `scene`, `program_done`, `sequence_done`, `chat_says` or `warp_gate_open`, `body` is a condition of its own (the craft is in that body's sphere of influence).
* **A burn's stop condition on the apsis it moves is never met.** Retrograde with `apoapsis_below`: the craft's own point becomes the apoapsis. Prograde while falling with `periapsis_above`: the periapsis follows the craft's own falling height (139.36 km against a 140 km stop, once), and the burn ran until the tank was dry. Stop on the other apsis (`periapsis_below`, `apoapsis_above`), and give a `timeout_s` from the burn's time.
* **A `warp` step runs until it arrives** (since r4): a flight event or a chat line does not end it, a warp longer than its real-time limit is started again, and it fails when the step's `timeout_s` passes first. `warp` with `to: soi` fails when the craft is still in the same sphere of influence at the predicted change (the trajectory changed on the way): plan again from where the craft really is.
* **`execute_node` stops rather than chase a moved node** (since r4): it refuses a node beyond a sphere-of-influence change, the ground or the atmosphere on the craft's path in its reply, with nothing burned (plan the node before that point); it fails without burning when the craft enters another sphere of influence or the atmosphere before the burn, or when the node's delta-v changed by more than 15 % (at least 20 m/s) while waiting; and it stops burning after the node's delta-v plus 25 % and 15 m/s. Each failure says the planned and measured values. It stages only to light an engine, never a stage with a parachute (nor does the autostager).
* **A staging step straight after another** waits out the game's staging cool-down (up to 5 s) before it stages.
* **A quickload or a revert while a plan runs ends the plan** and its autopilot program, and says so: start a new one for the loaded flight. (A load the plan's own step makes, such as its `quickload` step, is its own.)

### A step's checks: `require` and `abort_if`

The game checks these in the frame a value crosses its mark, at any warp, while the AI thinks. Their conditions are those of `ksp_wait`, the watched values below included.

* **`require: {...}`** on a step is checked once, before the step runs. Every condition in it must hold, or the step fails saying what was asked and what was read (`require dv_left_above 900: dv_left is 640`); `optional` skips it, as any failed step.
* **`abort_if: {...}`** on a step is checked every frame while the step runs: its command (a warp too), its autopilot program, its `until` and a pause. A plan can have its own `abort_if` beside its `steps`, checked all through every step. Any one condition met is **the safe stop**: the warp to 1x, the running program stopped, the throttle held at 0, the attitude hold kept so the ship keeps pointing where it was. The plan then ends as failed, optional or not. A plan whose own `abort_if` already holds when it is started is refused (since r4). In the frame it fires, a flight event says which step, which condition, the value read and what was done; it ends a running `ksp_wait`, and it is the plan's `error` in `ksp_flight_plan` `status`.

So say where a burn ends before it starts, and check the fuel first:

```
[{"do": "attitude", "mode": "retrograde"},
 {"do": "control", "throttle": 0.3, "require": {"dv_left_above": 400},
  "until": {"periapsis_below": 30000}, "abort_if": {"stage_dv_left_below": 20}},
 {"do": "control", "throttle": 0}]
```

A plan is never paused for the AI ([Realtime AI and AI Freeze](Realtime-AI-and-AI-Freeze.md)), so it is the way to end a burn exactly.

## What ends a wait

A `ksp_wait` returns at the first of these, and its `stopped_because` says which:

* **a condition in `until` is met**, with the value read;
* **a flight event**, with `stop_on_event` (the default). Among the events: **"no thrust"**, when the throttle is up (as set: the player's or the AI's hold, on rails too) and the lit engines give 0 kN for 3 s, with why (on rails in time warp, where nothing burns; no engine lit; every lit engine flamed out; or none of those), once until the throttle goes to 0 or thrust comes back; and **"flameout"** for each engine that flames out;
* **the AI can no longer act:** the player pressed Pause AI, or took the controls (Take controls, then Yes), or the flight scene was left (another scene, a quickload or a revert). The AI tells the player, and waits for them before acting again;
* **the player said something** in the panel;
* **`timeout_s` passed.**

The reply carries the flight events since the AI's last call, at most 40; **`events_not_shown`** says how many more there were (cut to those 40, or already gone from the game's log of the last 500). `ksp_events` with `since` gives up to 100, with the same count. A command that starts an autopilot program while another runs replaces it, as it always has, and its reply now says so (**`replaced`**). A hold (`ksp_attitude`, a throttle set with `ksp_control`) is not a program: a program started over it takes the craft without a `replaced`.

## Watching values through a wait (since 0.10.0)

An AI is slow beside a rocket and hears nothing between its calls. kRPC's answer for its clients is streams: a value the client asked to watch, sent each tick. The bridge's is `watch` on `ksp_wait`: name the values, and the reply brings back how each went through the wait, not only where it ended:

```
ksp_wait {"until": {"apoapsis_above": 80000}, "timeout_s": 300, "watch": ["altitude", "apoapsis", "pitch", "dynamic_pressure"]}
```

gives, besides the usual reply, `"watched": {"t_s": [0, 7.4, ...], "altitude": [...], "apoapsis": [...], ...}`: game seconds from the first sample, at most 120 samples (the wait over 40 apart unless `every_s` says otherwise; past 120, evenly thinned), across however many slices the server split the wait into. A value that does not apply (the apoapsis on an escape path, the distance to a target with none) is null. The values: altitude, height (above the ground), surface_speed, orbital_speed, vertical_speed, apoapsis, periapsis, time_to_apoapsis, time_to_periapsis, mach, dynamic_pressure (kPa), throttle (as set: the player's or the AI's hold, on rails too, where the game itself reads 0), thrust (kN), mass (t), pitch, heading, roll, g_force, distance_to_target, relative_speed, dv_left, stage_dv_left (the delta-v of the stage now firing), warp_rate (1 at normal speed, 2 to 4 in physics warp, 5 and up on rails), heat (the hottest part's temperature as a percentage of what destroys it, inside or skin, the nearer). An unknown name is refused with the list. Each of them is also a condition, above or below a mark (`dv_left_below`, `g_force_above` ...), in a wait's `until` and in a plan's `require` and `abort_if`; a value the game does not have now never meets one.
