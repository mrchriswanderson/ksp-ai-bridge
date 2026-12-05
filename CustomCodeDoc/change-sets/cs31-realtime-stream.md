---
name: cs31-realtime-stream
description: "Change set cs31 -- a realtime data and control stream for AI programs, a design in the backlog -- a second local port that sends the craft's state at every physics step and takes control inputs back, so a program (machine learning included) can fly a landing; first a fast flight recorder for training, then the stream, then control; built for the shuttle's unpowered landing"
metadata:
  status: current
  owner: Chris
  written: 2026-12-04
---

# cs31 -- A realtime stream for AI programs

**What this is.** A design, in the backlog, for a second local port on the bridge. It sends the craft's state at every
physics step, and takes control inputs back on the same connection. This lets a program outside the game, a learned
one included, fly a phase of flight that needs fast feedback. The first case in mind is a shuttle's unpowered landing.

**What this is not.** No code yet. Not a replacement for the command port (`POST /rpc`). The AI and the MCP tools keep
using that port. Not a feed for people either: cs28's watch page is that, and the two share one snapshot (sec. 4.1).

| | |
| --- | --- |
| **Change set** | `cs31` |
| **Status** | `IN PROGRESS` as a design; **the change itself is in the backlog** (Chris, 2026-12-04: "For a realtime engine, I beleive that 2 seconds data update is too slow. Can a special port for data flow make more sense for AI Program written. We want to make the Machine Learn a possiblility, maybe a change request. Most landing are dropping out of the sky, but the shuttle landing is different.") |
| **Touches (planned)** | Ours, new: `src/AIBridge/Core/StreamServer.cs` (the port), `src/AIBridge/Api/Approach.cs` (the runway frame and the craft's measurements, sec. 4.3); shared with cs28: `src/AIBridge/Api/Telemetry.cs` (the snapshot). Ours, changed: `src/AIBridge/Api/FlightRecorder.cs` (fast rows, phase 1). Upstream's: `src/AIBridge/Pilot/Autopilot.cs` (the stream's inputs in the fly-by-wire step, one marker), `src/AIBridge/Api/Registry.cs` (one marker) |
| **Depends on** | cs17 (the flight recorder), cs15 (Realtime AI, slow motion), cs27 (what LunaMultiplayer refuses), cs28 (the snapshot) |
| **Upstream** | Ours. Could be offered once it has flown a landing |
| **Related** | [cs28](cs28-web-dashboard.md), [cs17](cs17-flight-recorder-and-stats.md), [cs15](cs15-realtime-ai.md), [cs27](cs27-multiplayer-lmp.md); findings F31, F32 and F36 in [upstream-tracking](../upstream-tracking.md) |

## 1. Why (2026-12-04)

A program is being written in the second game to land the Dynawing. Today it learns from the flight recorder's
samples. Chris wants that kind of program to be able to fly in real time, and machine learning to be possible.

Most landings in the game drop out of the sky. A capsule falls on its parachutes (`ksp_land`, the re-entry program),
and a lander burns down (`ksp_land` on an airless world). Neither needs fast feedback near the ground. An aeroplane
lands with power (`ksp_fly land`): 4° glide slope, approach speed up to 140 m/s, a go-around when it misses.

A shuttle is different. It glides from orbit with no power to spare, and it gets one try. The way it manages its
energy decides where it lands. The real Space Shuttle came down a glide slope of about 20°, flared, and then followed
about 1.5° to touchdown. `ksp_fly land`'s powered 4° approach is the wrong shape for it. Its speed hold burns whatever
engines are lit (F32), and its minimum speed is set wrong when it starts high (F36).

## 2. What exists today, and why it is not enough

| What | Rate | Limit |
| --- | --- | --- |
| `POST /rpc` (`vessel`, `air`, `terrain`) | One answer a frame: every waiting call is run at the next frame (`BridgeHost.Update`) | One request for each connection (`HttpServer.Serve` closes it), so a round trip for each reading. Bound to the frame rate: about 15 a second in a game running at 15 fps |
| `control` (stick, throttle) | Applied at every physics step while held (`Autopilot`, the fly-by-wire step) | Held for so many real seconds; 0 means "leave this axis alone" (no way to centre the stick) |
| `wait` with `watch` | A sample every `every_s` | Values given back only when the wait ends |
| `trace` | 5 a second (`Autopilot.Record`, 0.2 s) | Only while one of the bridge's own programs flies |
| The flight recorder (`flight_data`) | One row a second (1 to 60 s) | Too coarse to learn a flare from |
| `ksp_fly land`'s wheel height | Measured every 2 s | Internal only; the wheels' height hardly changes, so this rate is fine |

The game itself runs physics in fixed steps of game time: `TimeWarp.fixedDeltaTime`, normally 0.02 s, which is 50 a
game second. Measure it with `dev_frame_times` before building. One frame runs as many steps as it needs, back to back,
up to "Max Physics Delta-Time per Frame" (0.1 s in both games now). Two facts follow:

- **Data can be had at every step**, about 50 a game second, whatever the frame rate.
- **A program's answer can only land between frames**, because a frame's steps run in a burst. At 15 fps it can act
  15 times a second. For finer control, the program sets targets and the bridge's own controller holds them at every
  step (sec. 4.4). In a single-player game, slow motion (`time_control`) gives more frames per game second. Under
  LunaMultiplayer it is refused (cs27).

## 3. The design in one paragraph

A program connects to a second port on this Mac only (loopback). It says what it wants, and the bridge sends one line
of JSON for each physics step: game time, real time, a step counter, the craft's state, the runway frame and a flag
for every break in time. The program may send control lines back at any moment, and the bridge applies the latest one
at the next physics step. If the program goes quiet while in control, the bridge takes the craft back into a safe hold
and says so. Pause AI and Take controls stop it at once, as they stop every command today.

## 4. Parts

### 4.1 The snapshot (shared with cs28)

A single place builds the state, on the game's main thread, with units in every name (cs17's style: `alt_m`, `vs_ms`).
cs28's watch page reads it once a second; the stream reads it at every physics step. One set of names, one set of
tests.

### 4.2 What a row holds

- **Time**: `ut_s`, `real_s`, `step` (the physics step counter), `frame`. Breaks are flagged: `clock_step` (game time
  jumped against real time: LunaMultiplayer's correction, 17 of them in one Dynawing entry, sec. 6), `packed` (on
  rails), `warp`, `paused`. A learner drops the rows across a break. Player2 found that windows spanning a jump give
  wrong lift and drag.
- **Where and how fast**: `lat_deg`, `lon_deg`, `alt_m`, `height_m`; velocity over the ground north, east and up;
  `airspeed_ms`, `mach`, `q_kpa`, `density_kg_m3`, `g`.
- **Attitude**: `pitch_deg`, `heading_deg`, `roll_deg`, the turn rates about the craft's three axes,
  `aoa_deg`, `sideslip_deg`.
- **Controls as applied that step**: pitch, yaw, roll, throttle, gear, brakes; thrust; who is flying (the stream, a
  bridge program, the player).
- **Wind**, where a weather mod gives it (`weather`); otherwise zero, as in the stock game.
- **The runway frame** (sec. 4.3), when a runway is chosen.

### 4.3 The runway frame and the craft's measurements

The same numbers as the `approach` reading offered to Chris on 2026-12-04, from the code that `ksp_fly land` uses
today (`RunwayLandProgram.Locate`, `Places.Ksc`):

- `along_m` (negative before the threshold), `cross_m` (off the centreline), `height_above_runway_m` (the wheels),
  `track_error_deg`, `glideslope_error_m` against a chosen slope and aim point, `time_to_threshold_s`, `on_runway`
  (the wheels inside the 2,450 m by 60 m rectangle).
- Sent once, at the start, and again when they change (gear moved, a part lost): the craft's measurements from its
  parts' collision shapes relative to the centre of mass. These are the wheels' drop below it, the spread of the main
  wheels, the span, the most bank before a wingtip touches, the most nose-up before the tail touches, and the mass. A
  model given these as inputs can carry over to another craft.

### 4.4 Control, at two levels

- **Stick**: pitch, yaw, roll, throttle, wheel steer, brakes, gear. An explicit 0 centres the stick, unlike `control`
  today.
- **Targets**: pitch and heading with a bank, or angle of attack about the airflow with the wings level (the re-entry
  hold proposed to Chris). The bridge's controller holds them at every step. This is the level that suits a program
  acting 15 times a second.

A control line takes effect at the next physics step and stays until the next one, or until the watchdog.

### 4.5 Safety

- Loopback only, as the command port.
- **Watchdog**: in control, with no line for 0.5 s of real time (to be settled), the bridge holds wings level and the
  pitch of that moment, raises a flight event, and hands back to the AI's tools.
- Pause AI, Take controls, a scene change or the craft's loss end control at once, with the reason sent down the
  stream.
- Under LunaMultiplayer, only the player's own craft, as today.

### 4.6 The wire

Newline-delimited JSON over a plain TCP connection: Python and Rust read it with their standard libraries. The first
line from the program says which fields, how often (every step, or every n steps), which runway and slope, and
whether it wants control. The bridge sends the craft's measurements, then rows. At 50 rows a game second JSON is
small; a binary form can come later if it is ever needed. Considered and not chosen:

- WebSocket: needs a hand-written handshake and framing on the bridge's plain listener.
- UDP alone: no connection to tie the watchdog and permissions to. **UDP for the rows is an option** (Chris,
  2026-12-04: "Also note the server uses UDP"): LunaMultiplayer sends its fast messages by UDP (sec. 4.7), and flight
  simulators commonly send their data out the same way. The TCP connection would still carry the first line, the
  events and control. Its first line would name a UDP port on this Mac, and the bridge would send one row per packet
  there. A row lost or late is simply gone, which is newest-wins without the bridge doing anything. The price is a
  second socket in the program and rows that can arrive out of order (each carries `step`). On one Mac little is
  lost either way, so TCP alone comes first, and UDP rows only if a program asks for them (sec. 7).
- Shared memory: different on every system.
- MQTT: cs28's optional feed for watchers, one hop too many for control.

TCP resends everything, so a slow reader would fall further and further behind. The bridge therefore drops rows
when the program is not reading them, keeps the newest, and counts what it dropped in the next row (`dropped`). It
uses only the latest control line. This is LunaMultiplayer's "newest wins" (sec. 4.7) on a connection that never loses
anything.

### 4.7 What LunaMultiplayer does, and what we take from it (2026-12-04)

LunaMultiplayer (LMP, MIT, Chris's fork) already moves a craft's state and controls between games, so it was read as a
model. How it works:

- **Two kinds of message** over UDP with the Lidgren library. Fast ones go "unreliable sequenced": a lost one is not
  sent again, and an older one arriving late is thrown away. These are Position, Flightstate, Update and Resource
  (`LmpCommon/Message/Client/VesselCliMsg.cs`, `IsUnreliableMessage`). Everything that changes the craft goes
  "reliable ordered": the whole craft (Proto), coupling and decoupling, part actions, action groups, locks, chat.
- **How often**: every 50 ms (20 a second) when another player's craft is within 20 km, every 150 ms otherwise
  (`VesselUpdatesMsInterval`, `SecondaryVesselUpdatesMsInterval`; our server uses these defaults). The interval is
  rounded down to whole physics steps, and the position is sent after the physics (in `LateUpdate`): sending it during
  the physics step gave rubber banding (`VesselPositionSystem.cs`).
- **Position** (`VesselPositionMsgData`, about 200 bytes): craft id, game time, body, time subspace, ping, height
  above the terrain, landed and splashed, latitude, longitude and altitude, the velocity, the surface normal, the
  rotation relative to the surface (a quaternion) and the orbit (8 numbers). Nothing depends on the game's floating
  origin.
- **Flight state** (`VesselFlightStateMsgData`): the game's whole control state (`FlightCtrlState`): pitch, yaw and
  roll with their trims, the X, Y and Z translation, main throttle, wheel steer and wheel throttle with trims, gear
  up and down, SAS's kill-rotation and the lights. It is sent only when it changes, and again at least every 500 ms
  (`VesselFlightStateMessageSender.cs`).
- **The server** does no physics. It passes each message on to the other players and writes the newest position and
  flight state into the universe (`Server/Message/VesselMsgReader.cs`).
- **The other game** queues what arrives and replays it a little behind, drawing the craft between two received
  positions at every physics step (wiki "Interpolation"). It applies the received controls as well.
- **Locks** (wiki "Lock system"): one player holds the Control lock of a craft; the holder of the Update lock sends
  its position.

What cs31 takes from it:

1. **Fast rows and slow events apart.** Rows (state and controls) are newest-wins. Changes go as events that are
   never dropped: craft changed (staged, docked, a part lost), gear, control granted or taken back, a break in time.
2. **Game time on every message**, as LMP's `GameTime`. A control line names the row it answers (`step`), so the
   bridge knows how late the program is, as LMP knows its ping.
3. **The same control set as the game's `FlightCtrlState`**, for the control lines and for "controls as applied" in
   the rows (sec. 4.2, 4.4). A model then reads the same fields as LMP and the game.
4. **Position in a frame that does not move**: latitude, longitude, altitude, the velocity over the ground and the
   rotation against the surface, as LMP does, with the runway frame added (sec. 4.3).
5. **Sent on change, with a heartbeat**: a program may send control only when it changes, plus a short line at
   least every 0.25 s. The watchdog (sec. 4.5) counts from the last line of either kind.
6. **One controller at a time**, as LMP's Control lock: the program asks for control, the bridge grants it and says
   so, and Pause AI or Take controls take it back.

What cs31 does not take:

- **UDP and Lidgren**: built for the internet between computers, where packets are lost. The stream is on one Mac,
  where TCP loses nothing and needs no library.
- **20 rows a second**: enough to draw another player's craft smoothly, too coarse to learn a flare. The stream
  offers every physics step (sec. 2).
- **Replaying a little behind**: it makes a picture smooth by showing the past. A controller needs the newest state.
- **A server in between**: one hop more, and LMP's time correction is what makes the clock steps (sec. 6).
- **Reading LMP's own port**: a program would have to log into the server as a player, it would see every craft at
  20 a second at most, and it could fly none of them.

## 5. Steps, when it leaves the backlog

1. **The fast recorder** (training data, no port, no control): the recorder writes a row at every physics step
   between two conditions (for example below 25 km until stopped on the runway), with the timing flags, to its own
   file beside `samples.csv`. The program in the second game learns from the recorder already, so this helps at once
   and touches nothing else.
2. **The runway frame and the craft's measurements** as a reading (`approach`) on the command port.
3. **The stream, data only.**
4. **Control on the stream**, stick and targets, with the watchdog; tried in a single-player game first.
5. A landing flown by a program, recorded, written up here.

## 6. Measured so far (2026-12-04)

From the second game's flight 005 (the Dynawing's re-entry and landing), by Player2's tool from the recorder's
samples:

- Kerbin's air density from 2q/v²: 1.51e-4 kg/m³ at 52.5 km, 1.02e-3 at 40, 5.8e-3 at 30, 3.9e-2 at 20 km.
- The Dynawing: lift-to-drag about 0.9 at 29° angle of attack, 0.3 at 44°.
- A model fitted to 182 clean rows replays the recorded pitch from 52.8 km to within 400 m of height, 12 m/s and
  4.7 km over 335 s.
- 17 LunaMultiplayer clock steps in 330 s of that entry, with "Max Physics Delta-Time per Frame" at 0.1
  ([lmp-coupling-disconnect](../reference/lmp-coupling-disconnect.md) sec. 2).
- Checked by the development session on 2026-12-04 (reviewing Player2's tool):
  - Between the steps the game ran at 0.82 of real time (median), so a frame took about 0.12 s, about 8 frames a
    second. A program could have acted about 8 times a second there.
  - Each step was 3.5 s of game time. Taken as game time minus real time, it looks like 3.1 to 3.3 s, because the
    game was running slow as well. The stream's `clock_step` must give the real step, not that difference.
  - Through a step the craft holds still over the ground. LMP moves only craft above FLYING
    (`VesselExtension.AdvanceShipPosition` returns for FLYING and below), and the game's frame turns with Kerbin at
    these heights. Across the 17 steps, the recorded ground covered fits "held still over the ground" to 140 m on
    average, against 485 m for "held still in space".

## 7. Questions for Chris (when it leaves the backlog)

1. **Data without the token?** A read-only stream on this Mac only could take no token, like cs28's watch page.
   Control would need one. A program that may not read the bridge's token could then still learn.
2. **How control is allowed**: the bridge's token, a pairing code shown in the panel and typed into the program once,
   or no control at all (programs only read, and fly through the command port's targets).
3. **Control under LunaMultiplayer**, or single-player games only at first?
4. **Order**: the fast recorder first (sec. 5)?
5. **UDP for the rows** as well as TCP (sec. 4.6), or TCP alone until a program needs UDP?

## 8. Licences

All ours; nothing taken from another project.

## History

| When | What |
| --- | --- |
| 2026-12-04 | Written as a backlog design on Chris's request, after the second game's shuttle landing work and the questions on how the bridge places a runway, the craft's size and the data rate. |
| 2026-12-04 | Sec. 4.7: how LunaMultiplayer sends a craft's state and controls, and what the stream takes from it (Chris: "Can we use that also as a Model"); newest-wins rows on TCP added to sec. 4.6; UDP rows made an option there, and question 5 (Chris: "Also note the server uses UDP"). |
