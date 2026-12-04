---
name: cs26-remote-view
description: Change set cs26 -- remote view -- watching the game, the AI Bridge panel and the flight from another device (a phone, a tablet, another computer) while away from the Mac, and pressing the panel's buttons from there. Screen sharing at once with no code; Telemachus Reborn (open source) for the flight's camera views, the map and telemetry, set to this Mac only and with our changes (a password, a read-only switch) in a fork of its own; a watch page from the bridge's own server for the AI's side. Chris's request 2026-12-03; a design for review, nothing coded or installed.
metadata:
  status: current
  owner: Chris
  written: 2026-12-03
---

# cs26 -- Remote view

**What this is.** A design for review. It covers:

- why, and what a remote view has to give (sec. 1);
- the ways there are, with what each gives and risks (sec. 2), and Telemachus Reborn as read in its code (sec. 3);
- the plan in phases, and what each would touch (sec. 4);
- the questions for Chris (sec. 5), how it would be tried, and what retires it.

Nothing is coded or installed. Installing a mod in the game is Chris's word; its licence notes are kept in the
private sessions repository (style guide sec. 2 item 6).

| | |
| --- | --- |
| **Change set** | `cs26` |
| **Status** | **Telemachus leaves the games** (Chris, 2026-12-03, after the first two-player flights: "I don't see any need for the Telemachus"; "I do not want to carry the overhead and issues of the telemachus"): its folder set aside in both games at their next stop; Chris's fork of it parked, uncommitted. Item c, the bridge's own watch page, is now [cs28](cs28-web-dashboard.md). Screen sharing stays. Before that, `IN PROGRESS` (2026-12-03): the design; Telemachus Reborn's code read (sec. 3); answers 2 to 4 given (sec. 5): phase 1 under way in the playing session, on the home network with no password for now (Chris), the fork Chris's; Telemachus first, the watch page after it (form `Mac-1203-c9af`). Phase 1 installed (form `Mac-1203-1827`); phase 2 started in the fork (form `Mac-1203-9fa5`: the read-only switch, partless values, the feed on real time; compiled, uncommitted, not yet in the game; sec. 4) |
| **Touches (planned)** | Phase 1: no file of ours (the mod's own settings file in the game's folder). Phase 2: a fork of Telemachus Reborn in its own repository, never in this one; its changes offered to its project. Phase 3: `src/AIBridge/Api/WatchApi.cs` (new, ours: the page and its data); `src/AIBridge/Core/HttpServer.cs` (upstream's: the page's path, with a marker); `CustomCodeBuildScripts/bridge_check.py` (ours); a wiki page of our own, "Watching from another device" |
| **Upstream** | The watch page (phase 3) could be offered to upstream once tried. Our Telemachus changes go to Telemachus Reborn's project (each pull request a separate yes) |
| **Related** | [cs15](cs15-realtime-ai.md) (Realtime AI: what a remote tool must not get round), [cs16](cs16-take-controls-confirm.md) (Take controls asks first), [cs17](cs17-flight-recorder-and-stats.md) (the figures a page can show), [cs25](cs25-sandbox-test-bench.md) (the test save, where a mod is tried first; test 4d needs Chris at the panel), [cs19](cs19-kos-link.md) (another link from outside the game) |

## 1. Why (2026-12-03)

Chris: "Can you create a cs for remote view session using Telemachus or maeve somethjbg else but we can start work on
this. It is Opensoirce so we can change if needed." Earlier the same day he asked whether a program or mod allows
"remote viewing or multi-play to help with the planning or running other missions". The playing session researched
it (its private `kspmod/notable-mods.md`, "Watching from another device"), and the ideas went to the backlog (form
`Mac-1203-e9a7`, answer 4).

The day showed the need. Chris, away from the Mac, followed both sessions by Remote Control. He could not see the game
and could not press the panel's buttons. Test 4d (Pause AI and Take controls during a wait, [cs18](cs18-alerts-and-guards.md)
sec. 5.1) waits for him.

A remote view has to give, most needed first:

1. **The picture:** the flight and the AI Bridge panel (its chat, its status line, AI Freeze %).
2. **The player's part:** talking to the AI (Ask, Tell) and its buttons (Pause AI, Take controls with its Yes and No).
3. **The flight's numbers and the map,** readable on a phone.
4. **No way round the player's controls:** nothing remote does what the panel refuses the AI (Realtime AI's refusals,
   Pause AI). Network security is not a concern for now (Chris, 2026-12-03: "For now we do not need to worry about
   network security as we have a LAN"): a page open to the home network, with no password, is accepted.

## 2. The ways there are

| Way | Gives | Lacks | Risk |
| --- | --- | --- | --- |
| **Screen sharing**: macOS Screen Sharing, Chrome Remote Desktop, Parsec, Sunshine with Moonlight | Everything on the screen, the panel's buttons too (needs 1, 2) | Small on a phone; from outside the home it needs a way in (Tailscale, or the tool's own relay) | The whole Mac, behind the tool's own sign-in |
| **Telemachus Reborn** (open source; https://github.com/TeaGuild/Telemachus-1): a web mission control inside the game | The game's camera views as pictures, the map, 400+ flight values over HTTP and WebSocket, a page made for a browser (needs 1 in part, 3) | The AI's side: the bridge's panel, chat and buttons | As shipped: every network address, no password, and commands that pause, warp, throttle and stage (sec. 3) |
| **kRPC 0.8** with a dashboard | Flight values; local by default; asks before a new client | Its 0.8 protocol broke older dashboards; a second large mod | Low |
| **A watch page from the bridge** (ours, phase 3) | The AI's side: the panel's status and chat, Ask and Tell, Pause AI, Take controls, the flight events, AI Freeze %, a picture of the game every few seconds with the bridge's own screenshot (needs 1, 2) | Live video; the map's detail | The bridge's server listens on this Mac only (127.0.0.1) and checks the address asked for. The page needs a password and a tunnel to be seen from elsewhere |

## 3. Telemachus Reborn, read in its code (2026-12-03)

Read from its source (latest commit `5ee78cb`, 2026-06-03; release 1.12.0, for KSP 1.8 to 1.12.5), nothing built or
installed:

| What | Found | For us |
| --- | --- | --- |
| Where it listens | Its settings file (`PluginData/Telemachus/config.xml`) has `IPADDRESS` (default `0.0.0.0`: every network address), `PORT` (8085), `PARTLESS` (no antenna part needed) and `ALLOWED_ORIGINS` (other web pages allowed to call it) | `IPADDRESS` `127.0.0.1` keeps it to this Mac **with no code**; seen from elsewhere only through a tunnel |
| A password | None: no sign-in of any kind in its code | Anyone who can reach the port can use it. A password is our first change (phase 2) |
| Commands | `t.pause`, `t.timeWarp`, `f.setThrottle`, `f.stage`, the attitude, the action groups, the manoeuvre nodes ..., always on | They get round Realtime AI's refusals and Pause AI. A read-only switch is our second change; until then the commands are left alone |
| Pictures | Camera captures (`CameraSnapshots`): the flight camera, the crew's views, the vessel; JPEG pictures at `/telemachus/cameras` | The "view" of a remote view, in a phone's browser |
| Its link | An antenna part with uplink and downlink rates; or partless | Partless in the test save to start with |
| Its pages | Console: charts over time and a table of values, with ready-made layouts (the orbit, the surface with a map, fuel and the air, the sensors, electric charge, attitude, the target) and the player's own from 400+ values. Map: the body's surface with the ship's marker and ground track. Flight control (stage, throttle, RCS, SAS, lights, gear, brakes, abort), SmartASS, a d-pad, a touchball. Information (its version and address) | The flight's numbers live in a phone's browser; the control pages left alone while the AI flies |
| The map's pictures | Tiles from two outside sites (`kerbal-maps.finitemonkeys.org` and a CloudFront address); its own notes call the old pages' CDN dead | Needs the internet and those sites; checked in phase 1. Whether a camera picture shows the game's map view when it is open: checked in phase 1 |
| Its build | A .NET Framework 4.7.2 project, built with the .NET SDK | Our fork builds it against the player's own game (the `KSP_DIR` way of `build.sh`) |

**The playing session's review of the code** (release 1.12.0, `a9da056`; ref `Mac-1203-a987.2`):

- **A web page can make it act.** How a page open in any browser on the Mac or the home network can send it
  commands, unseen, is in the playing session's review in the private sessions repository, until it is offered to
  Telemachus Reborn's project. This goes past "the home network only". The fork's read-only switch closes it, and its
  commands by POST only and a check of the address asked for close the rest.
- **Commands to name:** `t.quickLoad` (loads the stock quicksave: in a career, a rewind), `t.quickSave` (overwrites
  it), `t.revertToLaunch`, `t.revertToEditor`, `t.pause`, `t.unpause`, `t.timeWarp`, `f.stage`, `f.abort`, the throttle
  and the action groups.
- Errors go back with their stack traces (minor). The file server stays inside its folder. Reflection only on
  optional mods by fixed names (FAR, RealChute, Principia, MechJeb, Astrogator); nothing runs processes or calls home.
- **The build:** its post-build script downloads **Houston** (the latest release, unpinned) and **mkon**, its companion
  web apps, into `PluginData/Telemachus/`. A build that skips it (`SkipPostBuild`) has only `Telemachus.dll` and
  `websocket-sharp.dll`, with the pages from its sources. The fork should pin both. Its WebSocket library is an old
  prerelease (websocket-sharp 1.0.3-rc11, 2016).

- Two more (its review, items 4 and 10): its settings file sits in its web folder, so it is served at
  `/telemachus/config.xml` (harmless now; the fork's password must not live there); Houston's surface map loads its
  tiles from the KerbalMaps servers, so a phone needs the internet.

**What reaches the internet** (Chris: "Can you look for any call homes or internet access in the code?"; the playing
session's search of the staged folder, its review sec. 4):

- **The game side never calls out.** `Telemachus.dll` has no web client, no outgoing connection and no address in its
  code: it only runs its server, lists the Mac's own network cards to show the player its address, and (with its part)
  opens the player's own browser at this Mac's port 8085. `websocket-sharp.dll` names no address. The parts name
  nothing. The version file names GitHub, read only by a version-checker mod, which is not installed. No analytics.
  Only its build script downloads anything, at build time (skipped here).
- **The browser fetches, when a page is opened:** Houston, map tiles from Kerbal Maps (a CloudFront address); mkon,
  nothing (its WebSocket goes back to the address it was opened from); the old pages, their libraries from public
  CDNs (Leaflet and proj4, jQuery and jQuery Mobile, jQuery UI, two over plain http) and the tiles. The speech page
  uses Chrome's speech recognition, which sends the microphone's sound to Google.
- For the fork: the old pages' libraries copied into its web folder, so only the map's tiles need the internet (an
  outside script runs with the page's power over the game).

**Built and staged** (2026-12-03, by the playing session; its private `kspmod/telemachus-review.md` has the full
record): release 1.12.0 (`a9da056`) built against this Mac's own game; one change of
ours, its schema's source paths cut to the project's own (they carried the builder's folders); Houston and mkon taken
from the official 1.12.0 release package (its digest checked), so pinned. The same 355 files as that release, all
alike but `Telemachus.dll`. Its settings as shipped: partless, port 8085, every address. Staged in the playing
session's scratchpad (gone at a reboot; rebuilt from the review's steps). Checked here: the package's and the DLLs'
SHA-256, the 355 files, the settings, no user's folder in the DLL. **Not installed:** the copy into `GameData` waits for
a game restart (form `Mac-1203-1827`).

**The fork built** (2026-12-03, by the playing session in Chris's clone, at his request; its private
`kspmod/telemachus-build.md`): `main` `5ee78cb` with the schema-path change (the clone's only change, uncommitted),
built against this Mac's game without touching the tracked `references/`; the new web pages (`frontend/`, its
libraries bundled, so only the map's tiles come from the internet); Houston built from Chris's fork of it
(`~/Projects/SourceCode-Personal/houston`, `45de76f`), the same as its 2026-06-03 release; mkon pinned at `53b96aa`.
Staged in the clone's `publish/GameData/Telemachus/` (375 files), its settings as shipped. Checked here: the DLL's and
the package's SHA-256, the files, the settings, no user's folder in the DLL. Two more for the fork's list: Houston's
build pulls in a debugger gem (`byebug`), and the post-build downloads are unpinned.

**Installed** (2026-12-03 13:30, form `Mac-1203-1827`; sec. 5): the fork build, in the game's `GameData/Telemachus/`.
The playing session's first look, after the game's start (build `20261203133032`):

- Telemachus loaded, listening on port 8085 on every address of the Mac: this Mac, the home network and the tailnet
  (Tailscale). So the tailnet reaches it too, which policy (a) (answer 3 of form `Mac-1203-1827`) should know.
- The bridge on `127.0.0.1:5770` beside it: no clash.
- Its pages answer: `index.html`, Houston, mkon; `/` sends to `information.html`; a bare folder (`/telemachus/`)
  answers 404, as it has no folder index.
- `a.version` says `1.7.0.0`: a stale `AssemblyInfo`, the same in the 1.12.0 release. Cosmetic; item h below.
- `Player.log`: "ADDON BINDER: Cannot resolve assembly: websocket-sharp" twice, though the server runs. The DLL is
  there (`Plugins/websocket-sharp.dll`, from the WebSocketSharp 1.0.3-rc11 package) and strong-name signed, so not a
  missing file. Most likely the load order: the game loads `Telemachus.dll` before `websocket-sharp.dll` and warns
  when a reference is not loaded yet. Whether Houston's live values (sent over the websocket) update is the check
  that matters; item i below. **It works** (the playing session, the same day): `ws://localhost:8085/datalink`
  with a rate of 500 ms sent altitude, the time, the apoapsis and the craft's name twice a second.

**What the first flight showed** (the playing session's batch 3 rerun, 2026-12-03, read in the fork's code here):

- **The live feed stops while the game is paused.** The websocket times its sends by the game's clock
  (`KSPWebSocketService`: `Time.time`, which stops in a pause; physics warp also speeds it up). AI Freeze pauses
  the game while the AI thinks, so Houston looks frozen then. Over 40 s: 30 messages in a 15 s `ksp_wait`, 3 in the
  25 s after. Item k below.
- **The flight-control values read a status code, not the value.** `f.throttle` read 1, then 2, and `f.pitchInput`
  and `v.sasValue` read 1, while the craft had the throttle at 0 and SAS off. Altitude, apoapsis, the time and the
  name were right. The cause, in the code:
  - Some groups of values check a pause test first (`DataLinkHandlerBase.process`): flight control, landing,
    thermal, and the other mods' groups. When the test is not 0, the value is replaced by `nullAPI`, which gives the
    test's code. So a client cannot tell "throttle 1" from "paused".
  - The test (`PausedDataLinkHandler.partPaused`) gives 1 when the game is paused, 2 when no Telemachus antenna has
    power, 3 when none is switched on, 4 when the craft has no Telemachus part, 5 outside flight.
  - **Partless mode is broken there.** It only says the craft has a part (`VesselChangeDetector`). The power check
    asks for a live `TelemachusPowerDrain`, which only Telemachus's antenna parts carry, so with none on the craft
    the answer is always 2. So in partless mode those values never read: 1 while the game is paused, 2 otherwise.
    It broke with upstream's commit `96a4912` (2026-03-08, the fix for its issue #9). Before it, the antenna's state
    was one static switch, on by default. That commit is in the 1.12.0 release, so upstream has it too.
  - Items j and l below; written up for Telemachus Reborn's project (the fix-and-report rule), each filing a
    separate yes.

**Once installed, it is in every save** (mods load with the game, not with a save): the career too, not only
`aibridge-test`.

### 3.1 Map views from other projects (2026-12-03, Chris: "Is there any project out there for map view of KSP?")

| Project | What it shows | Needs | Its state |
| --- | --- | --- | --- |
| **Houston** (https://github.com/TeleIO/houston) | Mission control for Telemachus Reborn: a **3D orbit map** (Three.js), a ground track, a navball, gauges, resources | Telemachus Reborn; **its release includes Houston** (the post-build step) | Kept with Telemachus Reborn. Whether its orbit map shows the planets and other ships: to see in phase 1 |
| **KSP-STC, "Kerbol Scope"** (https://github.com/FaradayMicrosystems/KSP-STC) | A map of **every ship in the save** on its last known orbit, the active ship live; **double-click a ship to switch to it**; transfer windows, a fleet log | Telemachus Reborn **and kRPC** (kRPC's WebSocket server on `127.0.0.1:50000`); KSP 1.12.3 to 1.12.5; a page at `/telemachus/kerbol-scope.html` | Pre-alpha 0.0.2, three commits; its own words: "Tested against stand-in servers, not yet inside KSP" |
| **ksp-mission-control** (https://github.com/jthomperoo/ksp-mission-control) | Its own mod (not Telemachus): mission-control pages with a **2D orbital map** (the orbit, the body, its moons, nearby ships, the target's orbit) | Itself; port 8080, no sign-in; sends commands (throttle, attitude, targets, toggles, action groups) | One commit, new |
| Older, for ideas | KeRD (KSP 1.0, a 3D orbital map); voneiden/ksp-missioncontrol (orbit plots, ground tracks); SnoopJ/KSP_mapview (a Three.js map from saved data); fazi3294/KSP_Trajectories (the planets at a chosen time, no ships) | | Not kept up for 1.12 |
| **The watch page (phase 3)** | **The game's own map view** in a picture, and the ship list from the bridge with "watch" | The bridge | Ours, after Telemachus |

## 4. The plan

**Phase 0 -- screen sharing, now, no code.** It gives needs 1 and 2 today, and lets Chris run test 4d from a phone.
It is set up on the Mac, outside this repository (sec. 5, question 2). A short how-to goes in the wiki once one is
chosen.

**Phase 1 -- Telemachus Reborn as it is, on this Mac only.**

1. Installed by Chris's word, from its releases or CKAN. The game must be restarted, because mods load at its start;
   done when the playing session is stopped.
2. `PARTLESS` set to 1 before its first start. `IPADDRESS` left at its `0.0.0.0`, so a phone on the home network
   reaches it (Chris: "For now we do not need to worry about network security as we have a LAN").
3. Tried in `aibridge-test`: its page on this Mac and on a phone, the cameras, the flight values, the map, with the
   bridge flying. Its commands are not used while the AI flies (they get round Realtime AI and Pause AI).
4. From outside the home, through Tailscale (answer 2).
5. `bridge_check.py` says whether the mod is installed and which address and port it listens on.

**Phase 2 -- our changes to Telemachus, in a fork of its own** (it is open source):

- a. **A read-only switch:** commands refused, values and pictures only; read-only by default when AI Bridge is
  installed. First, since it is about the AI's controls, not the network.
- b. **A password:** a token in its settings file, asked of every page and call. Later: on the home network it is not
  needed for now.
- c. **The bind address said in its log and its page** (which addresses it listens on).
- d. **Its build against the player's own game**, from the game's folder.
- e. **Its schema's source paths cut** to the project's own (the playing session's change, in its build).
- f. **The old pages' outside libraries copied in,** so only the map's tiles come from the internet.
- g. **Its settings file out of its web folder** (it is served now), before any password goes in it.
- h. **Its version said right:** `a.version` answers `1.7.0.0` (a stale `AssemblyInfo`), also in the 1.12.0 release.
- i. **The websocket-sharp warning at load** (sec. 3, "Installed"): Houston's live values update, so the warning
  only needs explaining (most likely the load order).
- j. **Partless mode's power check** (sec. 3, "What the first flight showed"): in partless mode, `partPaused`
  passes the antenna checks (power, switched on), so the flight-control values read. A bug in upstream since
  `96a4912`. The same check guards the flight group's commands too (staging, abort, the throttle, SAS, the action
  groups: `FlightDataLinkHandler`), so in partless mode they have done nothing since `96a4912`; j brings them back.
  The time group's commands (`TimeWarpDataLinkHandler`: pause, warp, quicksave, quickload, revert)
  have no such check and work now. So j goes in with the read-only switch (a) or after it, never before (the
  playing session's point, confirmed here; form `Mac-1203-9fa5`).
- k. **The live feed on the real clock:** the websocket timed by `Time.unscaledTime` (or the real time), so it goes
  on while the game is paused, and is not sped up by physics warp.
- l. **No status code in a value's place:** a gated value gives `null` (with the reason under `p.paused`, which
  exists), not the code, which reads as a value (a throttle of 1). It changes what clients get, so it is offered
  to upstream as a question first.

**Done in the fork** (2026-12-03, form `Mac-1203-9fa5`: "This is just a viewing tool right now, so we do not want to
allow command"; uncommitted there for Chris's review; compiled, 0 errors and upstream's 4 warnings; not yet in the
game). The fork now has its own `CustomCodeDoc/` (style guide, change set register, upstream ledger, CHANGELOG) and
`CustomCodeBuildScripts/`, as this repository does:

| Item | In the fork |
| --- | --- |
| a | `cs02`, the read-only switch: `READONLY` in its `config.xml`, **on by default always** (simpler than "when AI Bridge is installed"); every command refused in `KSPAPI.ProcessAPIString`, the one method every page, socket and route uses; 403 on `/api/<key>` |
| e | `cs01` (the playing session's change, now with markers) |
| j | `cs03`, with `cs02` (never before it) |
| k | `cs04`, `Time.unscaledTime` |
| h, i, l | Findings F05, F06, F03 in the fork's ledger |
| c | Finding F10: the template's `IPADDRESS` `-1` is not an address, so Telemachus logs "Invalid IP address" and listens on every network the Mac has (seen in `Player.log`: this Mac, the home network, the tailnet). With `cs02` in, that reaches values only. |

The fork's ledger also notes, with no details, that a security finding is kept in the private review until
Telemachus's project has been told (F09).

The fork is a repository of its own on Chris's GitHub, never inside this one. Each change is offered to Telemachus
Reborn's project as a pull request (each filing a separate yes). This repository says only what exists and where to
get it.

**Phase 3 -- the watch page, from the bridge's own server (ours).** One page, made for a phone, on the server the
bridge already runs, at this Mac's address only:

- the panel's status line and AI Freeze %, the chat with the AI, and Ask and Tell;
- Pause AI, and Take controls with its Yes and No, as the panel has them;
- the flight events, and a picture of the game every few seconds (upstream's `screenshot`);
- on the home network for now, with no password (Chris's word); a password of its own later, never the bridge's
  token, which is never shown or written elsewhere.

Its buttons do only what the panel's do, through the same code, so nothing remote gets round anything.

## 5. Questions for Chris

1. **Which first:** (a) Telemachus Reborn (phases 1 and 2); (b) the bridge's watch page (phase 3); (c) both, with
   Telemachus first for the picture, the map and the numbers, and the watch page for the AI's side.
   *(Recommended: c.)*
2. **The way in from outside the home:** Tailscale (a private network of your own devices; recommended), an SSH
   tunnel, or the home network only. Screen sharing goes the same way.
3. **Install Telemachus Reborn in the game** (phase 1): only on this Mac (`127.0.0.1`), partless, tried in
   `aibridge-test` first with its commands unused, at a game restart when the playing session is stopped?
   *(Recommended: yes.)*
4. **Our fork of Telemachus** (phase 2): a repository of its own on your GitHub, with the password, the read-only
   switch, the address said and the build against the player's game; each change offered to its project on a
   separate yes? *(Recommended: yes, after phase 1.)*

**Chris's answers** (form `Mac-1203-a987`, 2026-12-03):

| # | Chris | So |
| --- | --- | --- |
| 1 | "will this show the KSP map and flights so can select ships and view what are the features?" | Answered (below); the question asked again, with the ship list, on form `Mac-1203-c9af`: **"a"**, Telemachus first (phases 1 and 2), the watch page (phase 3) after it |
| 2 | "a" | Tailscale, for Telemachus, the watch page and screen sharing |
| 3 | "yes I asked the Other sealskin to download and compile. Check with that session." | Phase 1 under way in the playing session (ref `Mac-1203-a987.2`); limited to this Mac and partless before its first start; installed at a game restart while the playing session is stopped |
| 4 | "yes let us fork this in our own repo. I will do that as it might have happen already." | Chris makes the fork on GitHub; phase 2's changes go there. **Made** (2026-12-03): his fork of TeaGuild/Telemachus-1, cloned at `~/Projects/SourceCode-Personal/Telemachus-1` (`main` at `5ee78cb`; no tags, no upstream remote yet); the playing session builds it there at his request, the game's DLLs never written over the tracked `references/`, every change left for Chris's review |
| -- | "For now we do not need to worry about network security as we have a LAN" | Telemachus at its own address (`0.0.0.0`, the home network), no password for now; the read-only switch before the password; the watch page on the home network too |

**Installing it** (form `Mac-1203-1827`, 2026-12-03; Chris's answers given to the playing session, then confirmed to
the development session directly, "Yes, go", "Batch 3 only"):

| # | Chris | So |
| --- | --- | --- |
| 1 | "b and we will use the forked version we compiled. If we have issues we can review what the 1.12.0 version is." | Chris quit KSP; the fork build copied from his clone's `publish/GameData/Telemachus/` into the game's `GameData/` (375 files, identical to the staged ones; `Telemachus.dll` SHA-256 `e0580807...`), 13:30 PST; the plain 1.12.0 kept as the fallback |
| 2 | "Yes" | The batch 3 fixes at the same restart: bridge dev build `20261203133032`, built from the last commit (`f65ded5`), without the uncommitted cs27; also answers form `Mac-1203-4106` question 1 |
| 3 | "A" | Telemachus stays installed for every save, the career included; the fork's read-only switch is the next job (phase 2 item a) |

**What each shows of the map and the ships** (answer 1; read in Telemachus Reborn's code):

- **Telemachus Reborn** follows the active ship only. Its pages: a map of the body's surface with the ship's position
  and ground track (the planets' map layers, not the game's map view); flight control, attitude (SmartASS), a d-pad
  and a touchball; a console with charts; information; speech. Its pictures are the flight camera's and the crew's.
  It can set a target (a ship or a body) and open or close the game's map view, but it has **no list of the ships and
  cannot switch to another**.
- **The watch page (phase 3)** can: the bridge already lists every ship (`vessels`), switches to one
  (`switch_vessel`), opens the tracking station on one (`show_vessel`) and the game's map view (cs12's Map / Ship),
  and its screenshot shows what is on the screen. So the page gets **a ship list with a button to watch one, and a
  picture of the game's map**. Switching ships ends what the AI is flying, so the page asks first, and refuses while
  an autopilot program or a flight plan runs.
- **Screen sharing** shows the game itself, the tracking station and the map view included.

## 6. How it will be tried

1. Phase 1: in `aibridge-test`, with Telemachus at `127.0.0.1`: its page in a browser on this Mac; from another device,
   nothing answers on port 8085; through the tunnel, the page and the cameras. A flight by the bridge meanwhile:
   nothing changes for the AI.
2. Phase 2: the fork's page asks for the password; a command refused in read-only; the build against the game's
   folder.
3. Phase 3: `./build.sh check`; `bridge_check.py --offline`; in the game, after a hot-swap (Chris's word and the
   playing session's fresh "clear"): the page on this Mac, then through the tunnel; Pause AI and Take controls from
   the page do what the panel's do (test 4d); a wrong password refused.

## 7. After an upstream merge

- Phase 3 only: `bridge_check.py --offline` counts `cs26` markers in `HttpServer.cs`. If upstream adds a page of its
  own to its server, compare, and prefer upstream's.

## 8. What retires it

Phase 3 retires if upstream ships its own watch page. Phase 2 retires change by change as Telemachus Reborn's project
takes each one.

## 9. Licences

Telemachus Reborn's licence and what it means for a fork of ours are noted in the private sessions repository (style
guide sec. 2 item 6). Nothing of Telemachus's is copied into this repository; the fork lives in its own.

## History

| Date | Change |
| --- | --- |
| 2026-12-03 | Telemachus out of the games (Chris's words in the status row); item c moved to cs28, our own web dashboard (a design in the backlog). The review of Telemachus's code found two things for cs28: the bridge's server answers only requests made to this Mac and with no `Origin` (`HttpServer.cs`), so a phone needs a listener of its own; and phase 3's buttons (Ask, Tell, Pause AI, Take controls) do not fit a read-only page. |
| 2026-12-03 | Chris, form `Mac-1203-0d9f`, answer 2: "Not sure I see the vaule of Telemachus. If we could get a second view with Luna that is great. We might want to look at anohter product as I want this view attached." Telemachus stays installed (read-only) in both games until he decides; the second game's view through LMP is in [two-games-one-mac](../reference/two-games-one-mac.md) sec. 5. |
| 2026-12-03 | Form `Mac-1203-9fa5` (k "Yes"; a "A": a viewing tool, no commands): phase 2 started in the fork. Items a, e, j, k coded there as `cs02`, `cs01`, `cs03`, `cs04`, with its own `CustomCodeDoc/` and `CustomCodeBuildScripts/`; compiled; uncommitted. Item j's wording trimmed, and one history row, to keep the private review's detail out. |
| 2026-12-03 | Item j: it also brings back the flight group's commands, so it goes with or after the read-only switch (a); asked on form `Mac-1203-9fa5`, which replaces `Mac-1203-c3b1`. |
| 2026-12-03 | The first flight with Telemachus (the playing session's batch 3 rerun): the live feed works but stops while the game is paused (AI Freeze); the flight-control values read a status code, and in partless mode always do (upstream's bug since `96a4912`, in 1.12.0). Fork items j to l. |
| 2026-12-03 | The playing session's first look at the installed fork build (sec. 3, "Installed"): pages answer, port 8085 on every address (the tailnet too), the bridge beside it; two items for the fork (h: the version; i: the websocket-sharp warning). |
| 2026-12-03 | Form `Mac-1203-1827` answered (1 b, the fork build; 2 yes; 3 a): the fork build of Telemachus installed in the game at Chris's restart, with bridge build `20261203133032` (batch 3); the playing session tries it. |
| 2026-12-03 | The fork built in Chris's clone with the new web pages and Houston from his fork (375 files, staged in `publish/`); checked here. |
| 2026-12-03 | Private details moved out (Chris: "Anything we need to be private let us place in the other repo"): how a web page can make Telemachus act is in the playing session's private review until offered to its project. |
| 2026-12-03 | Chris's fork made and cloned (`~/Projects/SourceCode-Personal/Telemachus-1`); the playing session builds it there. |
| 2026-12-03 | Sec. 3, what reaches the internet (Chris's question to the playing session; its search): the game side never calls out; pages fetch map tiles and, the old ones, CDN libraries; the speech page sends sound to Google. Phase 2 gains e to g. |
| 2026-12-03 | Telemachus Reborn 1.12.0 built against this Mac's game and staged by the playing session, with Houston and mkon pinned from the release; checked here; installing asked on form `Mac-1203-1827`. Two more review findings (its settings served; the map's tiles need the internet). Once installed it is in every save. |
| 2026-12-03 | Sec. 3: the playing session's review of Telemachus's code (how its commands can be run, now in the private review; the commands named; the build's Houston and mkon). Sec. 3.1: map views from other projects (Chris: "Is there any project out there for map view of KSP?"): Houston with Telemachus, KSP-STC (every ship, switching; needs kRPC; pre-alpha), ksp-mission-control, older ones, and the watch page. |
| 2026-12-03 | Form `Mac-1203-c9af`, "a": Telemachus first (phases 1 and 2), the watch page after it. |
| 2026-12-03 | Chris: "For now we do not need to worry about network security as we have a LAN": Telemachus left at its own address for the home network, no password for now; in the fork the read-only switch comes before the password; the watch page on the home network too. |
| 2026-12-03 | Chris's answers (form `Mac-1203-a987`): Tailscale; Telemachus installed (the playing session downloads and builds it); the fork Chris's; answer 1 a question, answered (what Telemachus and the watch page show of the map and the ships) and asked again on form `Mac-1203-c9af`. |
| 2026-12-03 | Written at Chris's request ("Can you create a cs for remote view session using Telemachus ..."), from the playing session's research and Telemachus Reborn's code read the same day (sec. 3). Questions in sec. 5 (form `Mac-1203-a987`). |
