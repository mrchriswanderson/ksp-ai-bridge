# Tools and autopilots

## How the AI flies

Kerbal Space Program moves fast: an ascent is won or lost in seconds, and a burn has to start on time. An AI is slow by comparison: each of its tool calls takes seconds, and it thinks between them. So it never steers by hand. It has two kinds of tools:

* **Tools to look and to decide:** the craft, its orbit, the air, the radio, the career, the map. They read the game and change nothing, or make one change at a time: build a craft, accept a contract, set a hold.
* **Autopilots and flight plans that fly inside the game.** An autopilot (`ksp_ascent`, `ksp_execute_node`, `ksp_land` and the others below) or a flight plan (`ksp_flight_plan`) runs in the game itself, many times a second, while the AI waits with `ksp_wait` and reads what happened. The AI chooses what to fly and with which settings; the autopilot does the flying.

That is why what an autopilot decides by itself, and what it reports when it ends, matters more here than for a person at the controls: the AI cannot watch it fly, it can only read what it says. Every tool and every one of its settings is in the [Tool reference](Tool-reference.md), made from the code of each release; [Jobs longer than one tool call](Jobs-longer-than-one-tool-call.md) explains the waiting and the flight plans.

## The tools by job

| Area | Tools |
| --- | --- |
| Session | `ksp_status`, `ksp_start_game`, `ksp_saves`, `ksp_goto`, `ksp_screenshot`, `ksp_ui`, `ksp_message`, `ksp_debug` (the game's input locks and its log, as its Alt+F12 window shows them: when clicks do nothing, or something fails with no reason given) |
| Talking with you | `ksp_chat` (answer what you typed in the game's panel, or wait for you to say something: see [Talking to the AI](Talking-to-the-AI.md)) |
| Design | `ksp_parts`, `ksp_part_info`, `ksp_build`, `ksp_craft`, `ksp_launch` (the game's own pre-flight checks first: see [Playing a career](Playing-a-career.md)) |
| Career | `ksp_contracts`, `ksp_research`, `ksp_milestones`, `ksp_space_center`, `ksp_crew`, `ksp_science` `archive` (see [Playing a career](Playing-a-career.md)) |
| Telemetry | `ksp_vessel`, `ksp_vessel_parts`, `ksp_structure` (see [Structure and strain](Structure-and-strain.md)), `ksp_air` (see [The air](The-air.md)) and `ksp_comms` (see [The radio](The-radio.md)), `ksp_weather`, `ksp_events`, `ksp_bodies`, `ksp_vessels` (`show` opens the Tracking Station on a vessel: it changes the scene; `rename` sets a craft's name and type, as the game's Rename Vessel does), `ksp_terrain`, `ksp_science` |
| Flying | `ksp_control`, `ksp_attitude` (its `angle_of_attack` mode is a winged craft's re-entry hold: the nose a set angle above the airflow), `ksp_part_action`, `ksp_autopilot` |
| Refueling | `ksp_resources` (a craft's resources by the craft each part came from, and moving them between its tanks as the game's In/Out buttons do: a tanker docked to a station; see [Refueling](Refueling.md)) |
| Autopilots | `ksp_ascent`, `ksp_plan`, `ksp_node`, `ksp_execute_node`, `ksp_land`, `ksp_dock`, `ksp_fly`, `ksp_drive`, `ksp_eva` |
| Time and long jobs | `ksp_wait`, `ksp_warp`, `ksp_flight_plan`, `ksp_call_limit`, `ksp_flight_save` (quicksave, quickload, revert, recover), `ksp_time` (pause, slow motion), `ksp_auto_pause` (how AI Freeze holds the game while the AI thinks, for this flight); see also [Realtime AI and AI Freeze](Realtime-AI-and-AI-Freeze.md) |
| Multiplayer | `ksp_multiplayer` (with LunaMultiplayer: the server and the players online, each player's time, the Sync button, the server's chat, and the parts the server allows, joining and leaving the server, and no-warp windows; see [Multiplayer](Multiplayer.md)) |
| Records | `ksp_flight_data` (every mission recorded all through its flight: see [The flight recorder](The-flight-recorder.md)) |
| Voice edition | `ksp_voice` (narration on and off, say, listen, settings) |
| Anything else | `ksp_raw` calls any plugin command; `{"method": "help"}` lists them |

`ksp_status` with `all: true` (since 0.8.1) gives, in one reply, where the game is, the flown vessel's telemetry (as `ksp_vessel`) and the whole weather report (as `ksp_weather`), so that one call shows everything at once.

`ksp_vessel`, and so `ksp_status` `all`, says how much the craft can be steered (`control_level`: full, partial or none) and, where the save needs a signal, whether it has one and how strong (`comms`: connected and the signal, or a note when there is none): a probe out of reach may not be steerable, and science cannot be sent home until it is back in reach ([The radio](The-radio.md)).

`ksp_wait` ends on any one of its `until` conditions, which can be any value `watch` knows, above or below a mark (`dv_left_below`, `stage_dv_left_below`, `mach_above`, `warp_rate_above` ...), or an `"all": {...}` group that holds only when every condition in it does. A `ksp_flight_plan` step can also have `require` (checked once before it runs: every condition must hold) and `abort_if` (checked every frame while it runs, at any warp; the plan can have its own): see [Jobs longer than one tool call](Jobs-longer-than-one-tool-call.md#what-stops-a-flight-plan).

The game's clock can also be set straight to a later time without a warp (`ksp_raw` with `set_time`: a time, a number of seconds or hours on, or the sun at so many degrees above the horizon, rising or setting, where the craft is). Since 2026-10-20 the sun's height is found on worlds that turn backward or slowly too (Real Worlds' Venus, turning backward once in 243 days, whose sun goes round its sky once in 117): there it said the sun never stood so high. On so long a day the sun reached is a few degrees off the one asked for (on Venus 27.4 for 30, 55.5 for 60); on Earth and Kerbin it is within a tenth of a degree. The landing planner turns such a world's ground under the craft the right way now (it did not turn it at all), and the bodies' report gives their synchronous orbits.

## The autopilots

| Tool | What it does |
| --- | --- |
| `ksp_ascent` | Gravity turn from the ground to a circular orbit, staging on the way. |
| `ksp_plan` + `ksp_execute_node` | Circularise, change an apsis, transfer to a moon, vessel or planet, meet a craft a few km away on nearly the same orbit (a phasing burn: met after one to eight orbits, where a transfer would wait days for the phase), correct mid-course, match planes or velocity, return home; then fly the burn. |
| `ksp_land` | Lands anywhere, at a spot you name or under the ship. **No air:** plans the de-orbit burn and plane change, brakes to a stop over the spot and descends. **Air:** de-orbit burn (timed from a drag prediction when aiming), drops the service module, holds the heat shield forward, opens parachutes when safe. **Thin air** (Duna): the engine does the braking, aimed at the spot, tail-first against the airflow, and the parachutes open for the last stretch straight down. It lands on the engine alone when parachutes are missing or too weak; its braking is planned on the thrust the engines will have at the landing site's air pressure (an engine made for a vacuum gives a quarter of its thrust at Kerbin's sea level), and where they could not hold the craft up there it says so before the burn. |
| `ksp_dock` | Turns to face the target port, flies round to its front with RCS and closes until the ports latch, following a target that is slowly turning and matching roll. Also undocks. A Klaw (Advanced Grabbing Unit) holds on to a craft with no docking port: armed, turned to face a part of the target, and closed until it grabs on touching. |
| `ksp_fly` | Fixed-wing aircraft: take-off, a heading/altitude/speed hold that stays on and climbs over high ground by itself, fly-to, and a full approach and landing at the KSC runway, the island airfield or any strip you describe; asked to land from high up (a spaceplane coming home), it first loses the height in a descending circle round the approach fix, sized for the speed it circles at. `land` can hold a `throttle` instead of a speed (0 glides in, with no go-around), works its speeds out for the air the craft is in and the runway's, and refuses a hand-off far too fast for it (slow down first with `goto` and `throttle` 0). No speed hold burns monopropellant engines, the RCS's fuel. |
| `ksp_drive` | Drives a rover to a spot, finding its own way round buildings, vessels, steep banks and drops. |
| `ksp_eva` | Sends a kerbal out; walking, jetpack flight, ladders, flags, and getting back aboard. |
