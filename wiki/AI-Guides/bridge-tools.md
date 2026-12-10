---
name: bridge-tools
description: Which KSP AI Bridge tool does which job, the traps the flights have found with them and what to do instead, and how the game treats the AI's time while it thinks (Realtime AI, AI Freeze). For any AI flying with the bridge. Read it before using a tool for something new.
metadata:
  status: current -- a living guide; updated with each release's tools
  owner: the owner
  written: 2026-12-03
---

# Bridge tools -- which tool, and where it bites

**What this is.** A map of the `ksp_*` tools by job, and the traps the flights have found, with what to do instead.
It describes the bridge build in the game now (`20261204190321`; `20261204190322` is the same code). Each tool's own description, which every AI gets
when it connects, has the details; a finding (F..) is the fork's own number for an upstream issue.

**What this is not.** Rules for a particular career or save: those are the player's. Anything that spends (a contract,
research, a part, an upgrade, a hire, a strategy) is done only on the player's word, with the cost said first.

## 1. Which tool for which job

| Job | Tool | Notes |
| --- | --- | --- |
| Where the game stands | `ksp_status` | the first call of a session, and after the bridge is updated; `bridge_build` is the build the game loaded (compare it with the wiki's home page), `bridge_sha256` its bytes (the same in every game with that build); `utc_now` is the real time in UTC, `game_started` when the game was started; `clock` how fast game time runs (`game_time_rate`, game seconds per real second, with `fps`, `frame_cap` and `physics_frame_dt_limit`): below 0.95 the frame rate is too low for game time to keep up |
| Talk to the player | `ksp_chat` `reply` | the player's panel messages arrive only inside a tool result; a reply also shows on the screen as a caption for 4 to 16 s |
| Contracts | `ksp_contracts` `list`, `accept` | accept only what the mission in hand will complete |
| Research | `ksp_research` `list`, `research` | `list` `part=...` says which node a locked part needs and what it costs |
| World firsts | `ksp_milestones` | the open ones pay when done |
| Buildings, strategies | `ksp_space_center` `buildings`, `strategies`, `upgrade`, `activate`, `end` | each building's level, what it allows now and next, the upgrade's cost (read at the space centre); `damaged` (structures destroyed) and `working` in any scene: check the pad after a stage fell on it; an upgrade is refused while a vessel stands on that building |
| Crew | `ksp_crew` `list`, `hire` | the roster, the applicants, the next hire's cost; `lost`: the dead and the missing, a missing kerbal with `back_at_utc` (and game time); `crew_respawn`: the rule in force. A lost kerbal cannot fly: `ksp_launch` refuses it with its return time |
| Other vessels | `ksp_vessels` `list`, `target`, `switch`, `show`, `rename`, `terminate`, `recover` | `show` opens the Tracking Station on a vessel: it changes the scene, so tell the player first. `rename` sets a craft's name and `type` (station, base, ship ...), as the game's Rename Vessel does. `include_debris=true` also gives `destroyed`, the last 10 craft destroyed in this run of the game (a spent stage too) with `why` where known. `terminate` and `recover` (cs48) are the Tracking Station's Delete and Recover for any craft but the one flown, by its exact name or id: recover only landed or splashed down on the home planet; terminate refuses a craft with crew unless `crew_ok=true`, and its refusal says what happens to them (missing, then back after the game's respawn time, or lost): ask the player first. Under LunaMultiplayer, never a craft another player controls |
| Docking | `ksp_dock` `ports`, `dock`, `undock` | rendezvous first (within about 2 km, nearly at rest). A Klaw holds on to a craft with no port: `my_port` "klaw" (or by itself when no free pair of ports fits), `target_part` which part; `undock` `port` "klaw" lets go |
| Refueling, moving resources | `ksp_resources` `list`, `transfer`, `stop` | only within one craft: dock the tanker first. `list` gives each resource by the craft each part came from (`from_craft`, `to_craft`); `transfer` moves at the game's own rate (a full tank in 20 game seconds) and ends with a flight event; `leave` keeps a reserve in the givers ("50%"). Solid fuel and ablator never move. Under LunaMultiplayer the other players see the amounts within about 2.5 s: undock a few seconds after. The wiki's Refueling page has the rest |
| Multiplayer | `ksp_multiplayer` `status`, `sync`, `chat`, `say`, `parts`, `servers`, `connect`, `disconnect`, `rejoin` | with LunaMultiplayer: each player's time, and the Sync button (forward only; agree it with the other player first); the server's chat, read (`chat`) and written to every player or the server's console (`say`: one line, one every 2 s at most; other players' lines also arrive in any tool's result as `server_chat`); the parts and the part count the server allows at launch (`parts`; the pre-flight stops a craft the server would refuse). Since build `20261205134614` (cs35): `servers` lists the servers saved in LMP's window by name; `connect` joins one from the main menu, `disconnect` leaves from the Space Center or the tracking station, `rejoin` does both (after a revert); only when the player asks. `stay` (cs50): a no-warp window, `minutes` (any length, or `open`) and `reason`, or `off=true`: nobody warps until it ends, this game included; ask one before a docking, a landing or a burn another player's warp would spoil. `status` gives `hold`, `forced_sync`, `warp_request` and `warp_gate` (the gate as LMP itself has it, at once). The wiki's Multiplayer page has what is refused |
| Bodies | `ksp_bodies` | radius, gravity, the atmosphere's top, the low orbit |
| Parts | `ksp_parts`, `ksp_part_info` | part names cannot be guessed: look them up |
| Design | `ksp_build`; `ksp_craft` | read the stage table, "structure" and "preflight" in the reply |
| Launch | `ksp_launch` | runs the game's own pre-flight checks (parts, size, mass, experimental parts, cost, the site, a control source): a stop refuses; `check_only` only reports, its control test with the crew asked for (`uncrewed` included); `anyway` past a warning only on the player's word. Every part must touch the part it is attached to (within 5 cm; `gaps` lists any that does not): a gap refuses the launch, and `ksp_build` refuses to build one; offline only, `allow_gap` launches it anyway for an experiment, marked in the flight record. The game never picks the crew: `crew` names them (`[]` or `uncrewed` for empty seats), `crew_count` counts them; with none of these the seats stay empty when a probe core flies the craft and the launch is refused when nothing else can; the reply's `crew_aboard` says who is really aboard. `ksp_build`'s preflight assumes the editor's crew (`control_checked_with`) |
| A part's settings and menu | `ksp_raw` `part_set`, `part_menu` | for example a parachute's minimum pressure, or its "Safe to deploy?" rating |
| Quicksave, recover | `ksp_flight_save` | quicksaves get an `ai_` prefix; loading one undoes everything after it |
| A whole flight leg | `ksp_flight_plan` `start`, `status`, `abort` | steps such as `attitude`, `control` (throttle, stage), `wait` with `until`, `science_run`, `ascent`, `plan`, `execute_node`, `warp`; the game runs it unattended. A failed step ends the plan unless it is `optional`, and a `wait` whose `timeout_s` passes fails; a plan that fails does the safe stop below and says so. A step's `require` is checked once before it runs (every condition must hold); its `abort_if`, and the plan's own beside `steps`, every frame while it runs, at any warp: any one met is the safe stop (warp to 1x, program stopped, throttle held at 0, attitude hold kept) and the plan ends as failed, with a flight event saying what fired, the value read and what was done. A staging step waits out the game's staging cool-down; a quickload or a revert ends a running plan |
| Wait for something | `ksp_wait`: `until`, `watch`, `every_s`, `stop_on_event` | `until`: conditions, any one of which ends the wait (the full list is in the tool's description), among them any watched value above or below a mark (`dv_left_below`, `mach_above` ...), each met with the value read; `"all": {...}` holds only when every condition in it does. `chat_says` (a word or a list) waits for a server chat line from another player that contains it; a line that came in up to `chat_since_s` seconds before the wait (default 600) counts too, and other chat lines do not end such a wait. `warp_gate_open: true` ends it once LunaMultiplayer's warp gate lets this game warp (no hold, no no-warp window, no other player warping). Outside flight a wait works the same, one call lasting at most the client's call budget (`call_budget_s`). `watch`: values sampled all through the wait and given back as series (at most 120 samples): `altitude`, `height`, `surface_speed`, `orbital_speed`, `vertical_speed`, `apoapsis`, `periapsis`, `time_to_apoapsis`, `time_to_periapsis`, `mach`, `dynamic_pressure`, `throttle` (as set, on rails too), `thrust`, `mass`, `pitch`, `heading`, `roll`, `g_force`, `distance_to_target`, `relative_speed`, `dv_left`, `stage_dv_left` (the stage now firing), `warp_rate`, `heat` (the hottest part, percent of the temperature that destroys it): a record of a climb or a burn. `stop_on_event` (true by default): any flight event ends the wait, and a wait started after an event returns at once with it; among them "no thrust" (the throttle up, as set, and 0 kN for 3 s, with why: on rails in warp, no engine lit, all flamed out) "flameout" and "heat" (the hottest part passing 80% and again 95% of the temperature that destroys it, both its temperatures, and how fast it is rising). It also ends, saying why, when the player presses Pause AI or takes the controls, or the flight scene is left: tell the player and wait for them. A wait on `distance_to_target_below` ends when there is no target ("the target is gone": a dock, a decouple, a crash, a recovery or LunaMultiplayer rebuilding the craft drops it): set it again with `ksp_vessels` `target` (F34; a flight plan's step still waits on). `events_not_shown`: events not in the reply (it gives at most 40; `ksp_events` `since` gives up to 100). A command that starts a program while another runs replaces it, and its reply says so (`replaced`); a hold (`ksp_attitude`, the throttle) is not a program, so a program over a hold says nothing |
| Time warp | `ksp_warp`: one of `to` (`apoapsis`, `periapsis`, `node`, `soi`), `seconds`, `ut`, or `rate` (0 to 7, 0 = normal speed) | `to`, `seconds` and `ut` return on arrival (a long one says "still warping": call it again the same way); `rate` returns at once, and that warp runs on while the AI thinks; to a node it stops `lead_s` before it (60 s by default); on rails above the air with no thrust, physics warp (2x to 4x) in the air or under thrust, the reply's note saying why. A warp by `rate` under thrust is physics warp from the start (2x for rate 1), and its reply gives the rate set. A burn in warp under your throttle hold with no program or plan to end it: once you think past your response time, the game drops the warp to 1x (Realtime AI off) or only tells you (on), as a flight event |
| Pause or slow the game | `ksp_time` (`pause`, `speed` 0.1 to 1); `ksp_auto_pause` (`on`, `rate`, `response_s`, `cap_s`, for this flight) | in flight; with Realtime AI on, pausing and slowing are refused (sec. 3) |
| Maneuver nodes | `ksp_plan` `maneuver`: `circularize` (`at` apoapsis or periapsis), `set_apoapsis`, `set_periapsis` (`altitude_km`), `transfer`, `rendezvous`, `correct`, `return`, `match_planes`, `match_velocity`; `ksp_node` `list`, `add`, `edit`, `remove`; `ksp_execute_node` | `ksp_plan` makes the node and says where it leads, replacing any nodes; `ksp_execute_node` turns, warps to the node, burns, stages if a stage runs dry, removes it, and returns at once: then `ksp_wait` `until` `{"program_done": true}`. A burn that takes more than one stage is timed for each stage's own thrust and mass (the game's stage figures), and starts so that half its delta-v is given by the node: the node's reply says `burn_s`, `starts_before_node_s`, and for a burn across stages `burn_stages` with what the stage firing now has (`burn_note`); `dv_short` when the craft's stages lack some of it. In a career, nodes need Mission Control and the Tracking Station at level 2 |
| To orbit | `ksp_ascent` | auto-staging; its default climb is steep |
| Point the craft | `ksp_attitude` | `pitch_heading`, `prograde`, `retrograde`, `surface_retrograde`, `angle_of_attack`, `off` and more; see the drift in sec. 2. In the air `pitch_heading` and `angle_of_attack` trim out a steady load, so a high nose-up pitch holds as the air thickens |
| A winged craft's re-entry | `ksp_attitude` `mode=angle_of_attack`, `aoa`, `roll` | the nose held `aoa` degrees above the airflow (default the present angle), following the path as it steepens, which a fixed pitch does not; wings level unless `roll` banks (positive with the right wing down). Lower `aoa` flies further, higher shorter: set a new one every 30 to 60 s as the range needs. The hold has no end of its own: put it and its end in a `ksp_flight_plan` (the trap below) |
| Land a winged craft | `ksp_fly` `land` | `throttle` (0 to 1) held instead of a speed; 0 glides in and does not go around. A hand-off faster than 3.5 times the approach speed (and at least 400 m/s) is refused: slow down first with `goto` and `throttle` 0. The reply gives the `approach_speed` it will fly, worked out for the runway's air, and `approach_speed_from` (from the wings, or 1.25 times the slowest speed the hold has seen the craft fly: fly it a few minutes at different speeds first and the estimate is the craft's own); `approach_terrain` warns, with a steeper `glideslope` that clears, when hills are under the approach; `wheel_brakes` counts the wheels and those with brakes, and warns when none brakes (on friction alone a jet rolls kilometres: the KSC runway is 2,450 m). On the runway it lowers the nose wheel, brakes, measures the braking, and takes off again (touch-and-go) when it would not stop before the end and there is runway to fly; the log says each step. No speed hold burns monopropellant engines (the RCS's fuel) |
| Science | `ksp_science` `run`; `archive` | `run` can be a plan step (`science_run`). It skips an experiment whose needs are not met and says what is missing (a Crew Report needs a kerbal in that pod: an uncrewed pod runs none), as the game's button does. `status`'s `sub_biome` (on the launch pad, the runway, a KSC building) is where results there are filed in place of the biome ("LaunchPad", not "Shores"). `archive` (read only, any scene; `body`, `experiment`, `all_experiments`): what each world has given and has left, and its best next three; values as recovered, transmitting gives less |
| Distance and bearing to a spot | `ksp_terrain` | |
| Telemetry | `ksp_vessel` | `control_level` (full, partial, none) and, where the save needs a signal, `comms` (connected and the signal, or a note): a probe out of reach may not be steerable, and science cannot be sent home |
| The flight recorder | `ksp_flight_data` `list`, `summary`, `samples`, `events`, `export`, `settings` | every mission recorded all through its flight; read only, but for `settings` with `every_s` (1 to 60 s between rows) and `export` (`to_dir`, only when the player asks for a copy). Among the samples, `aoa_deg`, `sideslip_deg`, `hold_deg` (the angle the attitude hold is set to) and `rho_kgm3` (the air's density): the angle held against the angle set, every second |
| Look at the game | `ksp_screenshot` | the frame as an image, after moving the camera if asked (and, in the map, once it has arrived); a craft in `focus` with no `distance` is framed: in the map and the tracking station close, with the world below it, in the flight view by its size (a craft near enough to be drawn; the camera stays on it, `focus=vessel` goes back). The full-size picture is kept in the game's `Screenshots/` folder, named by the time (UTC) and what it shows, and the reply gives the file's name (`save=false`: nothing kept) |
| Popups | `ksp_ui` | presses labelled buttons already on the screen; it cannot click a building (use `ksp_space_center` `upgrade`) |
| The game's locks and log | `ksp_debug` | when clicks do nothing, or something fails with no reason given |
| The game's errors | `ksp_debug` `log` (`file: true` for everything since the game started) | |
| Anything else | `ksp_raw` `help` | lists every bridge command |

## 2. Traps already hit

| Trap | What happens | Do instead | Finding |
| --- | --- | --- | --- |
| A failed plan step | stops the whole plan: every step after it is skipped, safety steps too | nothing that can fail before a safety step; a wait before a safety step `optional` | |
| A `wait` with several conditions | ends when any one holds | `"all": {...}` for "this and that" | |
| Maneuver nodes with level-1 buildings | `ksp_plan`, `ksp_execute_node` and the plan's `plan` step are refused | burn by hand: `ksp_attitude`, `ksp_control` throttle, a `wait` on the orbit | F09 |
| A burn in a warp, stopped by a later call | the game runs on at the warp's rate while the AI thinks: AI Freeze never pauses a warp (one flight: 6.9 s of thinking, 20.6 s more of burn, the apoapsis 194 to 254 km) | end it in the game: a plan step's `until` on the orbit, or its `abort_if` | F11 |
| A burn's stop condition on the apsis it moves | never met: retrograde with `apoapsis_below` (the craft's own point becomes the apoapsis); prograde while falling with `periapsis_above`; the burn runs to its timeout or the tank's end | stop on the other apsis (`periapsis_below`, `apoapsis_above`); check the fuel first (`require` `dv_left_above`) and guard it (`abort_if` `dv_left_below` or `stage_dv_left_below`); `timeout_s` from the burn's time | |
| A hold left to the AI to end (`ksp_attitude`, any mode) | it holds until the next call; if the AI is busy (a long call, a long think), it runs on: one re-entry hold ran 150 s too long and the winged craft fell short of the runway | a `ksp_flight_plan`: an `attitude` step, then a `wait` with `until` where the hold must end (`altitude_below`, `speed_below`, `mach_below`, `dynamic_pressure_below`) and a `timeout_s`, then the next step (another `attitude`, or `fly` with `mode` `land`); the game ends it on time | F55 |
| `ksp_control` stick or RCS input with `seconds` | the input is held for that time after the reply: the call, or a plan's `control` step, returns at once, and the next step starts while the input is still held (flight 013: a 3.6 s RCS brake counted done at once, the plan ended at 2.83 m/s, the thrusters still firing) | in a plan, put a `wait` after the timed step (`seconds` a little longer than the hold, or an `until` on what the input changes), before a dock, a decouple or a pulse the other way | F64 |
| `ksp_attitude` `pitch_heading` | drifts right during a climb: about 2 degrees, once 7.6 | aim about 2 degrees left, and watch the heading | F08 |
| `ksp_land` for a hop on Kerbin | cannot aim a hop | a planned arc and a parachute | |
| A low orbit around an airless world | the low orbits suggested can be below the mountains: the highest points are Bop 21.8 km, Ike 12.8 km, Tylo 11.3 km, the Mun 7.1 km | an orbit clear of the highest point, with a margin | F16 |
| EVA and flags in a career | the bridge lets a kerbal out, or plant a flag, where the Astronaut Complex's level would not let the player | check the building's level first (`ksp_space_center` `buildings`) | F15 |
| `ksp_screenshot`'s map distances | in the map's own units of 6 km, not metres (Kerbin's radius is 100): 5000 shows the whole of the Mun's orbit, 10 to 150 on a craft near the ground can put the camera inside the planet (black) | leave `distance` out with a craft in `focus`: it is framed; or try a distance, look, adjust | F13 |
| A screenshot with the AI's words on it | a `ksp_chat` reply shows as a caption for 4 to 16 s, and after 20 s of silence the bridge posts a line of its own | say the lines with `ksp_raw` `chat_reply` `{"text": ..., "on_screen": false}` and take the shot within 20 s | |
| Checking a contract | a quicksave does not show it | the event in `ksp_wait`, or the funds in `ksp_status` | |
| A dock with another player's craft (LunaMultiplayer) | the game keeps the craft of the higher type, then the heavier; the other is removed and its player left watching | make a station's core `type` station with `ksp_vessels` `rename`, flying it, before anything docks to it | |
| Flying the craft another player docks to (LunaMultiplayer) | that game is disconnected from the server at the dock (LMP's own bug, its issue #380); the server still joins the craft | whoever is not docking leaves the target craft first (Space Center or tracking station); a disconnected game changes nothing and rejoins from the main menu | |

## 3. The AI's time while it thinks

The player's panel has a switch, **Realtime AI**, each save its own (off in a new save):

- **On:** the game runs in real time while the AI thinks; a gap of over 1.5 s between commands is logged.
- **Off (AI Freeze):** the game pauses from 1.5 s after a tool ends while one of the AI's holds or programs flies the
  ship (at most 60 s), and goes on at the next tool, or when the player presses Esc. **It never pauses on the pad,
  during a warp or during a flight plan.**
- **The AI's own say:** `ksp_time` pauses or slows the game; `ksp_auto_pause` sets AI Freeze's hold for this flight
  (a pause or slow motion, the response time, the cap). With Realtime AI on, pausing and slowing are refused.

So fly so that pausing is rarely needed: plan on the pad and before each maneuver; hand a sequence to
`ksp_flight_plan` (never paused: read data and plan while it flies); keep thinking short while a hold flies; end a
burn in a warp with a plan step's `until` or `abort_if` (sec. 1). The panel shows each flight's **AI Freeze %** (the share of the flight not
frozen for the AI; the flight recorder keeps it): the higher, the better.

**Take controls** asks the player "Take the controls from the AI?" Yes / No first. The panel shows the button only
while the AI's autopilot is engaged (a hold, a program, auto-staging). **Pause AI** stops the AI's commands: a
command refused because AI control is paused means stop and tell the player.

## 4. When the bridge is updated

A new build reaches the game when a new version of the mod is installed (in development, the hot-swap). New tools
reach an AI when its `ksp` MCP server is reconnected (or in a new chat); `ksp_raw` reaches new commands before that.
**New instructions come only with a new chat:** a reconnect brings the server's tools, but the AI keeps the
instructions it started with. And it sees only their first 4,096 characters: the instructions are upstream's text
with one bullet of ours ("Time runs while you think ..."); the detail is in the tools' own descriptions (`ksp_time`,
`ksp_wait`, `ksp_flight_plan`, `ksp_warp`, `ksp_contracts`, `ksp_debug`). A server newer than the game lists tools the game does not know yet: use none until the
build is in.

**When a tool's description and the wiki disagree, the wiki is right for the game you are flying.** The wiki
describes the build in the game; a description can already describe the next build (the server can be newer than the
game). The wiki's home page names the build it describes; `ksp_status` gives the build in the game as `bridge_build`
(since `20261204190321`), and the game's AI Bridge panel shows its time at its foot.

## History

| When | What |
| --- | --- |
| 2026-12-09 | r4 (R4-48): `ksp_control` `stage` with `throttle` sets the throttle first: an engine staged off with `throttle: 0` no longer burns on at the old throttle (before r4: two calls, the throttle first). |
| 2026-12-08 | r4 (R4-13): `warp_gate` read from LunaMultiplayer's own gate, at once; `ksp_wait` `warp_gate_open`. |
| 2026-12-08 | r4 (R4-37): `ksp_space_center buildings` gives `damaged` in any scene; `ksp_vessels list include_debris=true` gives `destroyed`. |
| 2026-12-08 | r4 (R4-15): `ksp_science status` gives `sub_biome` on a named spot. |
| 2026-12-08 | r4 (R4-14, R4-23): `check_only` runs the control test with the crew asked for; "No control source" is not blamed on the signal. |
| 2026-12-08 | r4 (R4-31): `ksp_science run` skips an experiment whose needs are not met, as the game's button does. |
| 2026-12-06 | For the next build (cs45, cs48, cs49, cs50): `ksp_vessels` `terminate` and `recover`; `ksp_multiplayer` `stay` and `status`'s `hold`, `forced_sync`, `warp_request`, `warp_gate`. |
| 2026-12-05 | From the flights (flight 013, the lab's brake): a timed `ksp_control` input runs on after its step; wait it out in a plan (F64). |
| 2026-12-05 | For build `20261205134614` (cs35): `ksp_multiplayer` `servers`, `connect`, `disconnect` and `rejoin`, joining and leaving the server by the name saved in LMP's window. |
| 2026-12-05 | From the flights (flight 008, the Dynawing's entry): a hold has no end of its own; put it and its end in a flight plan (F55). |
| 2026-12-05 | For build `20261205024355` (cs34): `ksp_resources`, refueling between a craft's tanks. |
| 2026-12-05 | For build `20261205022021` (cs33): `ksp_multiplayer` `chat`, `say` and `parts`, the server's chat in tool results, and the pre-flight's stops for parts the server refuses and for more parts than its `MaxVesselParts` (200). |
| 2026-12-04 | For build `20261204190321`: `ksp_status` `bridge_build`; a wait on a target that is gone ends (F34); the recorder's `aoa_deg`, `sideslip_deg`, `hold_deg` and `rho_kgm3`. |
| 2026-12-04 | For build `20261204182222` (cs32): `ksp_attitude` `angle_of_attack`, the re-entry hold, and the trim in the air; `ksp_fly` `land`'s `throttle`, its speeds for the right air, its circle and the too-fast hand-off refused, no monopropellant in a speed hold. The traps of F24, F25 and F26 taken out: fixed since builds `20261204103512` and `20261204103701` (a warp step ends at 1x; a plan ends when another craft is taken; `timeout_s` as given, down to 0.1 s). |
| 2026-12-03 | From the first dock between two games: the player flying the craft docked to is disconnected (LMP's issue #380): leave the target craft first. |
| 2026-12-03 | For build `20261203195841`: `ksp_vessels` `rename`, `ksp_dock` with a Klaw, `ksp_multiplayer`; the traps of F24, F25 and F26 (fixed in the next build), and a dock under LunaMultiplayer. |
| 2026-12-03 | For build `20261203133032`: "no thrust" also on rails under the AI's throttle hold; the watched and the snapshot's `throttle` the throttle as set. |
| 2026-12-03 | From the test bench's batch 3: a hold is not a program (no `replaced` over it). |
| 2026-12-03 | For build `20261203110240`: "no thrust" and "flameout" events; a wait's end when the player pauses the AI, takes the controls or the flight scene is left; `events_not_shown`; `replaced`. |
| 2026-12-03 | For build `20261203104601`: any failed plan does the safe stop. |
| 2026-12-03 | For build `20261203103007`: a warp by `rate` under thrust is physics warp from the start; the reply's rate is the rate set. |
| 2026-12-03 | For build `20261203102115`: the warp guard; a warp by `rate` while burning above the air can go on rails in this build; sec. 4, the instructions now upstream's with one bullet of ours. |
| 2026-12-03 | For build `20261203093915`: `ksp_wait`'s conditions on any watched value and `all`, `stage_dv_left` and `warp_rate`; the flight plan's `require`, `abort_if` and safe stop (cs18); `ksp_time` and `ksp_auto_pause`, no AI Freeze on the pad (cs15); `control_level` and `comms` (cs22). Traps gone, fixed in this build: F05, F06, F14, F17, the recorder's revert and pad; F07's tag (the descriptions say it now). |
| 2026-12-03 | From a review: no link leaves `wiki/` (findings named as plain text); sec. 4, which wins when a description and the wiki disagree. |
| 2026-12-03 | From a review: the game's errors by `ksp_debug` `log` first; two traps of the build in the game (a revert carries the mission on; AI Freeze % counts the pad); sec. 4 in words for any install. |
| 2026-12-03 | Moved with the guides to `wiki/AI-Guides/`; its links one folder deeper. |
| 2026-12-03 | Written: its tool map and live traps, without its save, flights, private notes and fixed traps; F13, F15 and F16 added. |
