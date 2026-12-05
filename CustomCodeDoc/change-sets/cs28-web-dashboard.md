---
name: cs28-web-dashboard
description: Change set cs28 -- our own web dashboard, a design in the backlog -- live flight data from the bridge to a read-only page (Flight Dynamics, Ascent, Rendezvous, the AI, Multiplayer), pushed with Server-Sent Events, with MQTT as an optional second feed; it takes the place of Telemachus (cs26); and the LunaMultiplayer server's operator page, in lmp-runner, where its limits and settings are changed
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
| **Server** (added 2026-12-04) | The LunaMultiplayer server: its name and address, LMP's version, game mode and difficulty, the players online and the craft each flies, the server's chat (read only), mod control and how many parts it allows; a link to the operator's page (sec. 3.1) | cs33's `multiplayer.server`, `players_online` and chat |

### 3.1 The server's operator page: in `lmp-runner`, not on this one (Chris, 2026-12-04 and 2026-12-05)

Chris: "Later: web admin page -- Yes write this up -- Put a parts editor (and the server status) on cs28's web
dashboard". Then, after asking whether the server's web page shows all the limits and lets them be changed (it does
neither, below), "Yes to both": this page in full, with every limit shown and changeable, the players, a line to all
of them, and the debris with their parts.

**What LMP has today** (read in its code, 2026-12-05):

- Its in-game admin panel kicks, bans, nukes the space centre, cleans up debris and restarts.
- Its own web page (port 8900; off on our server, `EnableWebsite` false, and our compose file does not publish the
  port) is read-only: GET only, one JSON document with the players (name, craft, what they are doing), every vessel
  with its orbit, the subspaces, the memory used and most settings. It leaves out `MaxVesselParts`, the fork's
  `DekesslerMode`, `MaxDebris` and `DebrisNearKm`, and the allowed parts. It shows `HasPassword`, not the password.
- The console's `/changesettings <file> <setting> <value>` changes any setting of any file in `Config/` (the file
  named without `.xml`; a value with spaces in double quotes; `-` for empty). It writes the value as given, unchecked,
  and most settings are read only at the server's start. It does not reach the allowed parts' list
  (`LMPModControl.xml`, read only at the start too).

**The status goes on this page; the editor does not.** This page is read-only by rule (sec. 5): a route that changes
the server would need a password and would put a server's operator behind a game's bridge. The editor belongs with
the server's runner (the LMP fork's `lmp-runner`, which already owns the server's files and its safe restart, and since
`lmp-cs08` has `allow-part`). This page's **Server** tab links to it; nothing on this page writes.

**Where it runs:**

- `lmp-runner` serves the page on `127.0.0.1` only, on its own port (8901 suggested), off by default.
- A token of its own, never the bridge's. It is written to a file in the server's data folder that only its owner can
  read, not printed: the runner's output is the server's log, which `docker logs` shows.
- In Docker the port is published on the host's `127.0.0.1` only, as the game port is today.
- Every change goes through the server's own commands or the runner's (`allow-part`), so the games are told as LMP
  tells them. The page never edits a vessel's file.

**What it shows and does:**

| Part | Shows | Does | From |
| --- | --- | --- | --- |
| **Limits** (at the top) | Every limit in one table: `MaxPlayers`, `MaxVesselParts`, `SafetyBubbleDistance`, `ModControl`, `DekesslerMode`, `MaxDebris`, `DebrisNearKm`, `AutoDekessler`, `AutoNuke`, `WarpMode`, `VesselUpdatesMsInterval`, `SecondaryVesselUpdatesMsInterval`. Marked as not settings: the limits nobody sets (a craft's saved data, about 10 MB, near 3,500 parts; the game's own part limit by building level, in career only) | Change, as in **Settings** | The settings files |
| **Settings** | Every setting of every file in `Config/`, by file: its value, LMP's default, LMP's own comment from the file as its help, and "changed, waiting for a restart" | Change one (below) | The settings files, read by the runner |
| **Server** | Name, LMP version, the runner's version and the image's commits, up since, players N of `MaxPlayers`, memory used, subspaces | Restart now (only with nobody online; else who is online is listed), or restart when the last player leaves | The runner; LMP's JSON (below) |
| **Players online** | Name, the craft flown, what they are doing (LMP's status text), their subspace and its time | Nothing yet (kick and ban: later, if asked) | LMP's JSON |
| **Say to all** | The last lines the console sent | One line to every player (`/say`, under the console's name; one line, 300 characters at most, as cs33's) | `/say` |
| **Allowed parts** | The allowed parts (searchable); the parts installed in a game that are not allowed (from a game's part list, or LMP's "Generate a server LMPModControl.xml" file dropped in) | Add (`allow-part`), remove (`deny-part`, to come); the restart as for a setting | `LMPModControl.xml` |
| **Debris** | Each piece: id, name, situation, body, Pe and Ap, its gap to the station, its parts by name (`solarPanels5`, `fairingSize1` x3), and what the next sweep does with it (removed; kept, near the station; never removed, on the keep list) | Remove (`/dekessler <id>`), Keep and Unkeep (`/dekessler keep <id>`, `unkeep <id>`), each after a confirmation | `/dekessler list` |

**How a setting is changed:**

1. The runner checks the value against the setting's type and range (a whole number, a number, true or false, one of
   the names allowed). `/changesettings` writes whatever it is given, and a wrong value would stop the next start.
2. A copy of the file is kept first, in `backups/`, as `allow-part` does.
3. `/changesettings <file> <setting> "<value>"` goes through the console; the runner reads the file back and shows the
   value as written.
4. The new value waits for a restart (restart now, or when the last player leaves). The players get it when they
   connect again: LMP sends its settings at the connection.

**Passwords.** `Password` and `AdminPassword` (`GeneralSettings`) are dropped as the runner reads the file: never sent
to the browser, never logged. The page shows only "set" or "not set". Changing them stays at the console.

**Where the data comes from:**

- **Players, vessels, memory, subspaces:** LMP's own JSON page, turned on inside the container on `127.0.0.1`
  (`EnableWebsite` true, `ListenAddress` `127.0.0.1`) and read by the runner only. The container does not publish
  that port, so nothing outside it sees the page.
- **A command's answer:** the runner already reads every line the server prints (it watches them for failures; see
  `lmp-cs08`). A command sent from the page waits for the lines that follow it, so `/dekessler list` and
  `/listclients` answer the page, not only the log. Today `lmp-runner send` answers only "sent".
- **The debris' part names:** `/dekessler list` gives how many parts a piece has, not which. Its line gains the part
  names, read from the vessel's file, a small change to `lmp-cs09`. The game's titles for them (as "OX-STAT
  Photovoltaic Panels") are not on the server, so the names are shown as stored.

**Not taken:**

- Editing through this page's listener: it breaks sec. 5.
- LMP's own web page as the operator's page: read-only, and changing it means changing a third-party code base.
- A change applied at once while players are online: most settings and the parts file are read only at the
  server's start.
- Passwords shown or changed from the page.
- A message to one player: LMP has none, so it would take a change to both LMP's server and its client (later).
- Kick and ban: LMP's console and in-game admin panel have them (later, if asked).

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
6. The operator's page in `lmp-runner` (sec. 3.1), a change set of the LMP fork, after `lmp-cs08`; with it the part
   names in `/dekessler list` (`lmp-cs09`) and LMP's own JSON page turned on inside the container. It does not wait
   for steps 1 to 5.

## 7. Questions for Chris (when it leaves the backlog)

1. MQTT now, later or not at all?
2. The page on this Mac only, or the home network too?
3. Which tabs first?
4. The operator's page (sec. 3.1), written in full on Chris's word (2026-12-05: "Yes to both"): when to build it,
   and on this Mac only?

## 8. Licences

Ideas only; no code from Telemachus, Houston or mkon. What each of their files says is noted in the private sessions
repository, not here.

## History

| Date | Change |
| --- | --- |
| 2026-12-03 | Written, a design in the backlog (Chris's words in sec. 1), from the review of Telemachus's code and pages, his screenshot of its Flight Dynamics page, and the bridge's own data (the recorder, the panel, cs27). |
| 2026-12-04 | The **Server** tab, and sec. 3.1: the server's parts editor as an operator's page in `lmp-runner`, linked from here, since this page stays read-only (Chris: "Later: web admin page -- Yes write this up"). |
| 2026-12-05 | Sec. 3.1 in full: every limit and setting shown and changed (checked, a copy kept, through `/changesettings`, the restart held while anyone is online), passwords never shown, the players and their craft, a line to all, the debris with their parts and Remove, Keep and Unkeep; where the data comes from (Chris, after asking whether the server's page shows and changes the limits: "Yes to both"). |
