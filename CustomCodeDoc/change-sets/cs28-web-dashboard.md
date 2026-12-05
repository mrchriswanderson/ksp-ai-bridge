---
name: cs28-web-dashboard
description: Change set cs28 -- our own web dashboard, a design in the backlog -- live flight data from the bridge to a read-only page (Flight Dynamics, Ascent, Rendezvous, the AI, Multiplayer), pushed with Server-Sent Events, with MQTT as an optional second feed; it takes the place of Telemachus (cs26)
metadata:
  status: current
  owner: Chris
  written: 2026-12-03
---

# cs28 -- Our own web dashboard

**What this is.** A design, in the backlog, for a web dashboard of our own. The bridge sends live flight data to a
read-only page, so a flight can be watched as it happens: in a browser on this Mac, and later on a phone or tablet on
the home network. It takes the good ideas of Telemachus's pages, and leaves Telemachus itself out of the game.

**What this is not.** Not a way to fly or command anything: the page only reads. Not code yet: the design is settled
here, and the how is read from the code when it leaves the backlog.

| | |
| --- | --- |
| **Change set** | `cs28` |
| **Status** | `IN PROGRESS` as a design; **the change itself is in the backlog** (Chris, 2026-12-03: "Let us create a cs and backlog about this and what we think could be a web dashboard and the tech that works best.") |
| **Touches (planned)** | All ours, new: `src/AIBridge/Api/Telemetry.cs` (the snapshot, once a second, on the game's main thread); `src/AIBridge/Core/WatchServer.cs` (a watch-only listener: GET only, no token, no route to the bridge's commands); the page itself, one file (`watch.html`), shipped in `GameData/AIBridge/PluginData/`; in phase 4 `src/AIBridge/Core/MqttFeed.cs`. Upstream's files: one line where the bridge starts (`Registry.cs`), with a marker |
| **Depends on** | cs17 (the flight recorder's row, with units in its names: `alt_m`, `ap_m`, `t_ap_s`), cs27 (the multiplayer status, for the Multiplayer tab) |
| **Retires** | cs26's Telemachus phases (Telemachus out of the games, Chris 2026-12-03); cs26's item c ("a read-only watch page from the bridge's own server") becomes this change set |
| **Upstream** | Ours. Could be offered once it has been used: any player could watch an AI fly |
| **Related** | [cs26](cs26-remote-view.md) (remote view; screen sharing stays the way to see the game itself), [cs27](cs27-multiplayer-lmp.md), [cs17](cs17-flight-recorder-and-stats.md), [two-games-one-mac](../reference/two-games-one-mac.md) |

## 1. Why (Chris, 2026-12-03)

After the first two-player flights, with Telemachus's pages open beside the game:

- "I don't see any need for the Telemachus ... maybe we can take some of the design that it has and provide a website
  page that talks directly to the MCP server. Maybe we should review what's in that code and see if we can leverage any
  of it."
- "Note the web page for watching the event happen is nice ... But I do not want to carry the overhead and issues of
  the telemachus ... Can we look at the code and add a few dashboard. Maybe even use MQTT for a push of data, and we
  can create our own dashboard, as I expect the code is mostly design about real time data feeds."
- "Let us create a cs and backlog about this and what we think could be a web dashboard and the tech that works best."

The page he liked was Telemachus's console, "Flight Dynamics": the mission clock and game time in the top corners, an
altitude chart (altitude and height above the ground), orbital velocity and relative velocity charts, and a list of
the orbit's values (semi-major axis, eccentricity, inclination, ascending node, argument of periapsis, time of
periapsis, true anomaly, altitude, orbital velocity, body), each field added or removed by the viewer, with a saved
layout.

Telemachus's weight, from the review of its code (2026-12-03): a second web server in the game, listening on every
network the Mac has, with commands on the same routes as readings (cs26, the fork's cs02 made it read-only), its data
read off the game's main thread, and three web stacks of 2 to 17 MB. (The second game's two crashes at startup on
2026-12-03 were inside LunaMultiplayer's startup, before Telemachus's own code ran, and the third start, with
Telemachus in, worked: [two-games-one-mac](../reference/two-games-one-mac.md) sec. 6. They are not shown to be
Telemachus's. Taking it out is right for the reasons above.)

## 2. What we take from Telemachus's pages (ideas, no code)

- **One screen for one phase of flight**, as Houston's ascent page: the numbers that phase needs, nothing else.
- **Charts whose series the viewer picks** (altitude with height above the ground; orbital, surface and vertical
  speed; relative speed to a target), over the last minutes.
- **A list of values the viewer builds** (add a field, remove one, the layout kept in the browser).
- **The two clocks** in the corners: mission time and game time.
- **"Not available" apart from a value**, never a code in its place.
- **A sample data file**, so the page can be worked on with the game closed.

Not taken: Telemachus's key names (`v.altitude`, no units), its command routes, its listening on every network, its
web stacks. Our names are the flight recorder's (`alt_m`, `ap_m`, `speed_orbit_ms`), which carry their units.

## 3. The dashboards (tabs on one page)

| Tab | What it shows | From |
| --- | --- | --- |
| **Flight Dynamics** | Altitude and height above the ground (chart); orbital, surface and vertical speed (chart); the orbit's values (Ap, Pe, times to each, inclination, eccentricity, semi-major axis, ascending node, argument of periapsis, true anomaly); body, situation; mission time, game time | The recorder's row, the vessel's orbit |
| **Ascent** | Ap, Pe, time to Ap, throttle, TWR, stage and total delta-v, fuel of the stage against the craft's, dynamic pressure, g | The recorder's row, the panel's fuel line |
| **Rendezvous and docking** | Distance and relative speed to the target (chart), closest approach and when, the target's name; in multiplayer whose craft it is | The target's values the bridge already reads; cs27 |
| **The AI** | What it is doing (thinking, acting), its tool, the autopilot program and phase, the flight plan's step, the last flight events, the chat lines, AI Freeze %, Realtime AI | The panel's own lines (`AiStatus`, `PanelStatus`, `Autopilot.Describe`, the recorder) |
| **Multiplayer** | The players, each one's time (`ahead_s`), who flies what, the clock's jumps | cs27's `multiplayer.time` |
| **Server** (added 2026-12-04) | The LunaMultiplayer server: its name and address, LMP's version, game mode and difficulty, the players online and the craft each flies, the server's chat (read only), mod control and how many parts it allows; a link to the operator's parts page (sec. 3.1) | cs33's `multiplayer.server`, `players_online` and chat |

### 3.1 The server's parts: an operator's page, not on this one (Chris, 2026-12-04)

Chris: "Later: web admin page -- Yes write this up -- Put a parts editor (and the server status) on cs28's web
dashboard". LMP has no way to change the server's allowed parts but editing `Config/LMPModControl.xml` and restarting
the server: its in-game admin panel kicks, bans, nukes the space centre, cleans up debris and restarts; its own web
page (port 8900, off on our server) only shows; its console's `/changesettings` cannot reach the mod control file.

**The status goes on this page; the editor does not.** This page is read-only by rule (sec. 5): a route that changes
the server would need a password and would put a server's operator behind a game's bridge. The editor belongs with
the server's runner (the LMP fork's `lmp-runner`, which already owns the server's files and its safe restart, and since
`lmp-cs08` has `allow-part`):

- `lmp-runner` serves a small page on `127.0.0.1` only (its own port, off by default), behind a token of its own
  printed at its start, never the bridge's.
- It lists the allowed parts (searchable), the parts installed in a game that are not allowed (from a game's part
  list, or LMP's "Generate a server LMPModControl.xml" file dropped in), and the players online.
- Adding or removing a part is `allow-part` (and a `deny-part` to come): a copy of the file kept first, the restart
  only when nobody is online, else a list of who is and the change waiting for the next restart.
- This page's **Server** tab links to it; nothing on this page writes.

**Not taken:** editing through this page's listener (breaks sec. 5); LMP's own web page (read-only, and a third-party
code base to change); a page that edits while players are online (the file is read only at the server's start).

## 4. The tech, and what works best

| | Push | Extra software | Two-way | Work in the bridge | Fits |
| --- | --- | --- | --- | --- | --- |
| **Polling** (`GET /watch/data` each second) | No | None | No | Least | Yes, as the fallback |
| **Server-Sent Events** (`GET /watch/stream`, `text/event-stream`) | Yes | None (every browser has `EventSource`, which reconnects by itself) | No: one way, server to page | Small: a kept-open response, one line of JSON a second | **Best for our page** |
| **WebSocket** | Yes | None | Yes | More: the handshake and the framing by hand on the bridge's plain TCP listener | Two-way is not wanted on a read-only page |
| **MQTT** (a broker, the bridge publishes) | Yes | A broker (Mosquitto, for example in Docker on this Mac) | Possible, not used | Moderate: a small publisher (MQTT 3.1.1: connect, publish, ping), or a library | **Best as a second feed**: several games into one dashboard, and tools that speak MQTT (Node-RED, Grafana, Home Assistant, phone apps) |
| **Grafana with a database** | Yes | A database and Grafana | No | None in the bridge, given MQTT | Heavy; good later for history, fed from MQTT |

**Recommended:**

1. **One snapshot a second**, built on the game's main thread from what the bridge already reads, and kept. The
   network threads only send the latest one. It costs the game the same with no viewer or ten.
2. **Our page from the bridge**, on a watch-only listener of its own, apart from the command server (which stays on
   `127.0.0.1` with its token): `GET /watch` (the page: one file, its scripts, styles and SVG charts inline, nothing
   fetched from outside), `GET /watch/data` (the snapshot), `GET /watch/stream` (Server-Sent Events, one snapshot a
   second). Nothing else answers there.
3. **Where it listens**: this Mac by default; a setting for the home network, for a phone or tablet (Chris: a LAN, no
   password for now). Each game its own port, the first free from 5780, as the bridge's own ports are found.
4. **MQTT later, off by default**: the same snapshot published under `ksp/<game>/...`, kept by the broker for a new
   viewer (retained), with no delivery guarantee (QoS 0). With two games on one server it gives one dashboard for both.

## 5. Rules

- Read-only: no route on the watch listener reaches a command, and it takes no token.
- Nothing fetched from the internet by the page; no third-party map tiles.
- Data read only on the game's main thread; a viewer never slows the game (a few viewers at most, each sent the latest
  snapshot).
- Units in every field's name; "not available" apart from values.
- The bridge's command server unchanged.

## 6. Steps, when it leaves the backlog

1. The snapshot and `GET /watch/data`, with the sample data file; tried offline and in the game.
2. The page: the Flight Dynamics tab first (as Chris's screenshot), then Ascent, Rendezvous, the AI, Multiplayer,
   Server.
3. `GET /watch/stream` (Server-Sent Events), the page on it, polling as the fallback.
4. The home-network setting.
5. MQTT (Chris's word first; the broker's place and its own password).
6. The operator's parts page in `lmp-runner` (sec. 3.1), a change set of the LMP fork, after `lmp-cs08`.

## 7. Questions for Chris (when it leaves the backlog)

1. MQTT now, later or not at all?
2. The page on this Mac only, or the home network too?
3. Which tabs first?
4. The operator's parts page (sec. 3.1): as described, and on this Mac only?

## 8. Licences

Ideas only; no code from Telemachus, Houston or mkon. What each of their files says is noted in the private sessions
repository, not here.

## History

| Date | Change |
| --- | --- |
| 2026-12-03 | Written, a design in the backlog (Chris's words in sec. 1), from the review of Telemachus's code and pages, his screenshot of its Flight Dynamics page, and the bridge's own data (the recorder, the panel, cs27). |
| 2026-12-04 | The **Server** tab, and sec. 3.1: the server's parts editor as an operator's page in `lmp-runner`, linked from here, since this page stays read-only (Chris: "Later: web admin page -- Yes write this up"). |
