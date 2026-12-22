# Jobs longer than one tool call

How a flight that takes many minutes gets flown by an AI whose every action is one tool call, which its app may cut off after a minute. The tools are `ksp_flight_plan`, `ksp_wait` and `ksp_call_limit`.

## Why it matters in the game

A KSP mission is long. Even time warp only shortens the waits: the KSP wiki's example is "turning the normally ~180 day transfer from Kerbin to Duna into a 2½ minute wait" ([Time warp](https://wiki.kerbalspaceprogram.com/wiki/Time_warp)). Between the waits come the moments that must be right to the second: a burn that ends at the right apoapsis, a stage dropped when it is empty, a warp stopped before the air. A player sits through all of it and acts when it is time.

An AI cannot sit through it. It works through tools (here over the [Model Context Protocol](https://modelcontextprotocol.io/docs/getting-started/intro)), and each tool call is a request its app waits on for a limited time. The protocol asks for that limit: implementations "SHOULD establish timeouts for all sent requests" ([Timeouts](https://modelcontextprotocol.io/specification/2025-11-25/basic/lifecycle#timeouts)). Claude's apps limit how long a single tool call may run (the Claude desktop app's own chat has been reported to cut calls at about a minute; Claude Code, in the same app, ran calls of twenty minutes to the end: see [Limits](Limits.md)), and a Mun transfer takes longer than that. Between two calls the AI hears nothing from the game. So the flying has to go on in the game by itself, and the end of a burn must never wait for the AI's next call.

## How the game works it out

- **The game runs in frames, in real time.** Physics is worked out every frame, whether anyone is watching or not. The bridge's autopilot programs, holds and flight plans run inside the game in those frames, and their checks are made there too, in the frame a value crosses its mark.
- **Time warp comes in two kinds** ([Time warp](https://wiki.kerbalspaceprogram.com/wiki/Time_warp)). [High-speed warp](https://wiki.kerbalspaceprogram.com/wiki/Time_warp#High-speed_time_warp), up to 100 000×, "stops all physical calculations except for gravity and collision", and cannot be used in an atmosphere, along a surface or under thrust. [Physical warp](https://wiki.kerbalspaceprogram.com/wiki/Time_warp#Physical_time_warp), 2× to 4×, keeps the physics running, and is the only warp in an atmosphere. A burn inside a warp goes on at the warp's speed, so its end must be set before the warp starts.
- **A tool call is a request with a clock on it.** When an app stops waiting, the protocol has it send a [cancellation](https://modelcontextprotocol.io/specification/2025-11-25/basic/utilities/cancellation) for the call. A server may send [progress](https://modelcontextprotocol.io/specification/2025-11-25/basic/utilities/progress) messages while it works, and an app may then restart its clock, but it "SHOULD always enforce a maximum timeout, regardless of progress notifications" ([Timeouts](https://modelcontextprotocol.io/specification/2025-11-25/basic/lifecycle#timeouts)). How long that is differs from app to app, and nothing in the protocol tells the server what it is.
- **So the work is split.** The game does the flying and keeps every event; the MCP server keeps each call inside what the app allows and joins the pieces of a long wait into one answer; the AI plans, starts the work, and waits on it.

## What the bridge does

Three things keep the call limit from mattering:

* **Flight plans.** `ksp_flight_plan` hands the game a list of steps ("launch, reach orbit, transfer, capture, save") and the plugin runs them one after another by itself. Nothing is waiting on a call.
* **A measured call budget.** The server does not guess the limit. It starts at a safe 45 seconds, tries longer waits when nothing is at stake, notices when the client cancels or abandons a call, and remembers the result per client in `PluginData/mcp_call_limits.json`. `ksp_wait` accepts timeouts up to an hour and simply returns "call again" at the measured budget. `ksp_call_limit` shows or re-measures it. Within a call the server waits in slices of 30 seconds; the reply covers the whole wait (its real and game time, and every event of every slice), not only the last slice.
* **A raised ceiling where the client allows it.** `setup.sh` (a source checkout) or `install.py` (a download) writes `"timeout": 3600000` for the server in `.mcp.json`, and for clients with a shell there is `python3 mcp/ksp_mcp.py wait '{"sequence_done": true}' 1800`, which blocks in the background until the game reports the condition.

How the budget is learned, in more detail:

- **Trying longer.** A wait that changes nothing in the game (`ksp_wait`, `ksp_chat` with `listen_s`) may run up to twice the longest call that has worked so far. A call that runs that long and is not cancelled proves the length, and the budget grows.
- **Being cut off.** A call the client cancels (after more than 20 s), or a long trial call still open when the client sends its next one, is the measurement: the budget is then kept 12 s under the shortest call that was cut (never under 15 s). A longer call that works later (the client was set up anew; `ksp_call_limit` `measure` tries one) lifts that again.
- **`ksp_call_limit`**: `status` gives the budget and what it rests on; `measure` makes one long, harmless call of `seconds` (twice the proven length by default); `reset` forgets what was learned for this client.
- **Fixed by hand.** The environment variable `KSP_MCP_MAX_CALL_S`, set in the server's entry in the client's configuration (its `env`), sets the budget outright, for a client whose limit is known.
- **Progress.** When the client asks for it, a long call sends a progress message at most every 8 seconds: what is flying the ship, the game seconds of a warp still to go, or that the AI is listening for the player.
- **Nothing is lost between calls.** A wait that ends at the budget returns "timeout", and its reply says it was the call budget, not the AI's timeout (`call_budget_s`); the events since the AI's last call come back with the next one.

**Measured** (see [Limits](Limits.md)): with the tools attached to Claude Code in the Claude desktop app, single calls of 100, 300, 600 and 1200 seconds all ran to the end.

## What stops a flight plan

A plan is up to 600 steps (a longer mission is split into plans run one after another). Its steps are the bridge's own commands (`ksp_raw` with `method: "help"` lists them): launch, ascent, set_target, plan, execute_node, warp, land, quicksave, control, attitude, part_do, science_run, dock, undock, drive, fly, eva, recover, and "wait". Each step runs when the one before has finished, any autopilot program it started included. A step may add `until` (conditions as in `ksp_wait`) to hold until they are met, `timeout_s` (1800 by default, as short as 0.1) and `optional`. `ksp_flight_plan` `status` shows each step's result (a plan of more than 40 steps shows the counts, the last finished steps, the current one and the next ten; `all: true` lists every step), and `abort` stops it together with the running autopilot program, whoever started it (the throttle to 0, the holds let go); `abort` with `keep_program: true` ends the plan only, and the program flies on (since r4). <!-- r4 -->

A plan runs its steps one after another and stops at the first that fails: every step after it is skipped, safety steps too. So a plan that fails does the safe stop itself: the warp to 1x, a running autopilot program stopped, the throttle held at 0, the attitude hold kept, and its failure says what it did ("...; the safe stop: the warp from 2x to 1x, the throttle held at 0, the attitude hold kept (prograde)"). A step marked `optional` that fails does not end the plan, and stops nothing.

* **A `wait` whose `timeout_s` passes fails** (its conditions not met in that many real seconds), and so ends the plan. Mark a wait `"optional": true` when the plan must go on regardless, and put nothing that can fail before a safety step.
* **A wait's conditions are "any of":** it ends when any one holds. For "this and that", put them in one group: `{"all": {"altitude_above": 10000, "surface_speed_above": 300}}` holds only when every condition in it does.
* **One exception (since r4): `body` beside conditions on the flight qualifies them**, so `{"altitude_below": 60000, "body": "Kerbin"}` is "below 60 km at Kerbin". Alone, or beside only `ut`, `scene`, `program_done`, `sequence_done`, `chat_says` or `warp_gate_open`, `body` is a condition of its own (the craft is in that body's sphere of influence). <!-- r4 -->
* **Where over the world** (since r4): `biome_changed: true` holds once the craft is over another biome, or world, than when the wait or step began; `biome` (a name or a list, e.g. `["Canyons", "East Crater"]`; spaces and case do not matter) while it is over one of them, and a name no world has is refused. `latitude` and `longitude` (degrees, longitude -180 to 180) are watched values, so `{"all": {"latitude_above": -2, "latitude_below": 2, "longitude_above": -60, "longitude_below": -55}}` is a spot on the map. For science by the biome, `ksp_science` `survey` runs the experiments in the game without a step per sample (see [Playing a career](Playing-a-career.md)). <!-- r4 -->
* **A burn's stop condition on the apsis it moves is never met.** Retrograde with `apoapsis_below`: the craft's own point becomes the apoapsis. Prograde while falling with `periapsis_above`: the periapsis follows the craft's own falling height (139.36 km against a 140 km stop, once), and the burn ran until the tank was dry. Stop on the other apsis (`periapsis_below`, `apoapsis_above`), and give a `timeout_s` from the burn's time. For the same reason a stop on `time_to_apoapsis_below` or `time_to_periapsis_below` during a burn may never come (the burn pushes that apsis away): end a burn on `dv_left_below`, the other apsis or `program_done`.
* **A `warp` step runs until it arrives** (since r4): a flight event or a chat line does not end it, a warp longer than its real-time limit is started again, and it fails when the step's `timeout_s` passes first. Like `ksp_warp`, it stops above an atmosphere on the way. `warp` with `to: soi` fails when the craft is still in the same sphere of influence at the predicted change (the trajectory changed on the way): plan again from where the craft really is. <!-- r4 -->
* **`execute_node` stops rather than chase a moved node** (since r4): it refuses a node beyond a sphere-of-influence change, the ground or the atmosphere on the craft's path in its reply, with nothing burned (plan the node before that point); it fails without burning when the craft enters another sphere of influence or the atmosphere before the burn, or when the node's delta-v changed by more than 15 % (at least 20 m/s) while waiting; and it stops burning after the node's delta-v plus 25 % and 15 m/s. Each failure says the planned and measured values. It stages only to light an engine, never a stage with a parachute (nor does the autostager). <!-- r4 -->
* **A staging step straight after another** waits out the game's staging cool-down, and a warp still slowing down (up to 5 s), before it stages.
* **A quickload or a revert while a plan runs ends the plan** and its autopilot program, and says so: start a new one for the loaded flight. (A load the plan's own step makes, such as its `quickload` step, is its own.)
* **A plan flies the craft it started with**, through staging, a docking and the steps that switch craft (such as `eva` or `switch_vessel`). If another craft is taken some other way (a click in the game, a kerbal's EVA), the plan ends before its next step, and only the warp is stopped.

### A step's checks: `require` and `abort_if`

The game checks these in the frame a value crosses its mark, at any warp, while the AI thinks. Their conditions are those of `ksp_wait`, the watched values below included.

* **`require: {...}`** on a step is checked once, before the step runs. Every condition in it must hold, or the step fails saying what was asked and what was read (`require dv_left_above 900: dv_left is 640`); `optional` skips it, as any failed step.
* **`abort_if: {...}`** on a step is checked every frame while the step runs: its command (a warp too), its autopilot program, its `until` and a pause. A plan can have its own `abort_if` beside its `steps`, checked all through every step. Any one condition met is **the safe stop**: the warp to 1x, the running program stopped, the throttle held at 0, the attitude hold kept so the ship keeps pointing where it was. The plan then ends as failed, optional or not. In the frame it fires, a flight event says which step, which condition, the value read and what was done; it ends a running `ksp_wait`, and it is the plan's `error` in `ksp_flight_plan` `status`. The warp is not set again: the AI does that itself if it still wants it.
* **A plan whose own `abort_if` already holds when it is started is refused** (since r4). <!-- r4 -->
* **`for_s`: a condition that must hold for a while** (since r4). `"for_s": N` beside the conditions of an `until` or an `abort_if` (a step's, a plan's, or `ksp_wait`'s) makes them count only once they have held N game seconds without a break. An `abort_if` on `g_force` holds 0.25 s unless `for_s` is given: a single physics frame at a throttle cut or a staging can read several g, and one such reading (8.28 g) once stopped a flight. `until` and `abort_if` are also checked in every physics step, not only in each rendered frame: at a physics warp one frame spans several. <!-- r4 -->
* **`expire_if: {...}` on a wait step: a watcher's quiet end** (since r4). A plan can watch beside a program it did not start, such as an abort watcher beside `ksp_ascent`: a wait `until` the trigger, then the abort steps. Its `expire_if` (conditions as in `until`, `for_s` too) ends the plan when it holds: the plan is done (`status` says `expired`, and where), the steps after the wait are skipped, and nothing is stopped: no program, throttle, warp or hold is touched. If the `until` and the `expire_if` hold in the same moment, the `until` wins. Before, the only way out was a failed `require` or an `abort_if`, and their safe stop stopped the ascent too. The wait's `timeout_s` still fails the plan with the safe stop: give a watcher a `timeout_s` longer than the part of the flight it guards. A first step whose `expire_if` already holds ends the plan at once, and the start reply says so (`expire_note`). <!-- r4 -->

  ```
  [{"do": "wait", "until": {"for_s": 0.5, "part_lost": true, "turn_rate_above": 25,
     "all": {"nose_off_airflow_above": 15, "dynamic_pressure_above": 3, "altitude_below": 30000}},
    "expire_if": {"altitude_above": 30000, "program_done": true}, "timeout_s": 900},
   {"do": "control", "abort": true}, ...]
  ```
* **A step whose engines stop with the throttle open fails** (since r4): out of fuel or flamed out, with no thrust for 4 s (the auto-stager has had its chance), the step's `until` cannot come, so the step fails at once instead of waiting for its time-out. <!-- r4 -->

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
* **the player said something** in the panel ([Talking to the AI](Talking-to-the-AI.md));
* **in multiplayer, another player wrote in the server chat** (the lines are in `server_chat`);
* **`timeout_s` passed.**

A wait on `distance_to_target_below` ends when there is no target any more (a docking, a decoupling, a crash, a recovery or LunaMultiplayer rebuilding the craft drops it): set it again with `ksp_vessels` `target`.

Also among the events (since r4): **"heat"**, when the hottest part passes 80 % and again 95 % of the temperature that destroys it, with how fast it rises; and in an entry **"airstream"**, when a part moves into or out of the wake of the parts ahead (a heat shield's shadow) or of a closed fairing or bay. <!-- r4 -->

A contract objective's "no longer met", and any later change of one already reported, is listed among the events but ends no wait (since r4). <!-- r4 -->

A wait for `chat_says` (a word or a list of words) ends only on a server chat line that contains one, a line from up to 10 minutes before the wait included (`chat_since_s`) (since r4). <!-- r4 -->

Outside flight (space centre, editor, tracking station, main menu) a wait works the same way: `ut`, `scene`, `sequence_done`, `chat_says`, `warp_gate_open`, the player's words and the server chat end it, and one call still lasts at most the call budget (since r4). <!-- r4 -->

The reply carries the flight events since the AI's last call, at most 40; **`events_not_shown`** says how many more there were (cut to those 40, or already gone from the game's log of the last 500). `ksp_events` with `since` gives up to 100, with the same count. A command that starts an autopilot program while another runs replaces it, as it always has, and its reply now says so (**`replaced`**). A hold (`ksp_attitude`, a throttle set with `ksp_control`) is not a program: a program started over it takes the craft without a `replaced`.

A craft at rest (landed, splashed or on the pad) gives its block of readings in one wait; the waits after it say "unchanged" until something changes (since r4). <!-- r4 -->

## Watching values through a wait (since 0.10.0)

An AI is slow beside a rocket and hears nothing between its calls. kRPC's answer for its clients is streams: a value the client asked to watch, sent each tick ("A common use of kRPC is to read data from the game continuously", [kRPC: Streaming Data](https://krpc.github.io/krpc/latest/python.html#streaming-data)). The bridge's is `watch` on `ksp_wait`: name the values, and the reply brings back how each went through the wait, not only where it ended:

```
ksp_wait {"until": {"apoapsis_above": 80000}, "timeout_s": 300, "watch": ["altitude", "apoapsis", "pitch", "dynamic_pressure"]}
```

gives, besides the usual reply, `"watched": {"t_s": [0, 7.4, ...], "altitude": [...], "apoapsis": [...], ...}`: game seconds from the first sample, at most 120 samples (the wait over 40 apart unless `every_s` says otherwise; past 120, evenly thinned), across however many slices the server split the wait into. A value that does not apply (the apoapsis on an escape path, the distance to a target with none) is null. The values: altitude, height (above the ground), surface_speed, orbital_speed, vertical_speed, apoapsis, periapsis, time_to_apoapsis, time_to_periapsis, mach, dynamic_pressure (kPa), throttle (as set: the player's or the AI's hold, on rails too, where the game itself reads 0), thrust (kN), mass (t), pitch, heading, roll, g_force, distance_to_target, relative_speed, dv_left, stage_dv_left (the delta-v of the stage now firing), warp_rate (1 at normal speed, 2 to 4 in physics warp, 5 and up on rails). An unknown name is refused with the list. Each of them is also a condition, above or below a mark (`dv_left_below`, `g_force_above` ...), in a wait's `until` and in a plan's `require` and `abort_if`; a value the game does not have now never meets one.

The air's angles and the craft's turning (since r4), for an ascent's automatic abort: `aoa`, the nose above the airflow in degrees (its pitch part, signed, as the flight record's `aoa_deg`), `sideslip` (its sideways part, as `sideslip_deg`), `nose_off_airflow` (the whole angle, both parts together, as `nose_off_airflow_deg`; never negative) and `turn_rate` (degrees a second, every axis). None of the angles is known below 12 m/s through the air, so none holds on the pad. And a condition with no value: `part_lost: true` holds once the craft flown has lost a part since the wait, step or plan began, destroyed or come off by force (decouplers and staging do not count). Read a craft's own wobble in a rehearsal's record before setting a bar: a craft that swings 10° off the airflow all through a good climb aborts it on a 10° bar. <!-- r4 -->

One more value (since r4): heat, the hottest part's temperature as a percentage of what destroys it, inside or skin, the nearer. It is a condition like the others (`heat_above`), for example in the `abort_if` of a plan that flies an entry into an atmosphere. <!-- r4 -->

## Using it

- **More than two or three steps:** a flight plan. The game runs it unattended, and the AI can read data and plan the next leg while it flies.
- **Before a burn or a warp:** say where it ends (`until`, or `abort_if` for what must never happen) and check the fuel with `require`. Then it stops on time even while the AI thinks.
- **Then wait on it:** `ksp_wait` with `{"until": {"sequence_done": true}}` for a plan, `{"program_done": true}` for a program. Ask for as long as the job needs; when the reply says "timeout" at the call budget, call again.
- **To see how it went,** add `watch`; to see it afterwards, the [flight recorder](The-flight-recorder.md).
- **A new app or client:** `ksp_call_limit` `status` shows what the server knows of it; `measure` finds out at once instead of during a flight.
- **For the player setting up:** keep the `"timeout"` that `setup.sh` or `install.py` writes; a client that can run a command in the background can use the `wait` command line instead of `ksp_wait`.

## What it leaves out

- **The budget is per client, by the name the client gives.** A client not seen before starts at 45 seconds until a longer call has worked. Only Claude Code in the desktop app has been timed (see [Limits](Limits.md)).
- **A plan does not think.** It runs its steps as written and stops at the first that fails; what to do next is the AI's to decide.
- **A wait counts real seconds**, not game seconds: `timeout_s` on `ksp_wait` and on a plan's `wait` step is real time.
- **A value the game does not have now** (the apoapsis on an escape path, a target that is gone) never meets a condition, above or below.

## See also

- On the KSP wiki: [Time warp](https://wiki.kerbalspaceprogram.com/wiki/Time_warp). The Model Context Protocol: [Timeouts](https://modelcontextprotocol.io/specification/2025-11-25/basic/lifecycle#timeouts), [Cancellation](https://modelcontextprotocol.io/specification/2025-11-25/basic/utilities/cancellation), [Progress](https://modelcontextprotocol.io/specification/2025-11-25/basic/utilities/progress). kRPC: [Streaming Data](https://krpc.github.io/krpc/latest/python.html#streaming-data).
- [Realtime AI and AI Freeze](Realtime-AI-and-AI-Freeze.md): what the game does while the AI thinks.
- [Tools and autopilots](Tools-and-autopilots.md), [The flight recorder](The-flight-recorder.md), [Talking to the AI](Talking-to-the-AI.md), [Limits](Limits.md).
