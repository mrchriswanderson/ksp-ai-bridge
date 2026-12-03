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
| **Status** | `IN PROGRESS` (2026-12-03): the design; Telemachus Reborn's code read (sec. 3); answers 2 to 4 given (sec. 5): phase 1 under way in the playing session, on the home network with no password for now (Chris), the fork Chris's; which first asked again |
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
| Its build | A .NET Framework 4.7.2 project, built with the .NET SDK | Our fork builds it against the player's own game (the `KSP_DIR` way of `build.sh`) |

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
| 1 | "will this show the KSP map and flights so can select ships and view what are the features?" | Answered (below); the question asked again, with the ship list, on form `Mac-1203-c9af` |
| 2 | "a" | Tailscale, for Telemachus, the watch page and screen sharing |
| 3 | "yes I asked the Other sealskin to download and compile. Check with that session." | Phase 1 under way in the playing session (ref `Mac-1203-a987.2`); limited to this Mac and partless before its first start; installed at a game restart while the playing session is stopped |
| 4 | "yes let us fork this in our own repo. I will do that as it might have happen already." | Chris makes the fork on GitHub; phase 2's changes go there |
| -- | "For now we do not need to worry about network security as we have a LAN" | Telemachus at its own address (`0.0.0.0`, the home network), no password for now; the read-only switch before the password; the watch page on the home network too |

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
| 2026-12-03 | Chris: "For now we do not need to worry about network security as we have a LAN": Telemachus left at its own address for the home network, no password for now; in the fork the read-only switch comes before the password; the watch page on the home network too. |
| 2026-12-03 | Chris's answers (form `Mac-1203-a987`): Tailscale; Telemachus installed (the playing session downloads and builds it); the fork Chris's; answer 1 a question, answered (what Telemachus and the watch page show of the map and the ships) and asked again on form `Mac-1203-c9af`. |
| 2026-12-03 | Written at Chris's request ("Can you create a cs for remote view session using Telemachus ..."), from the playing session's research and Telemachus Reborn's code read the same day (sec. 3). Questions in sec. 5 (form `Mac-1203-a987`). |
