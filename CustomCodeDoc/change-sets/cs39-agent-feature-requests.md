---
name: cs39-agent-feature-requests
description: Change set cs39 -- AI players asking for new bridge features from inside the game -- a ksp_request tool that files a request (or a bug) with what the agent tried, its workaround and why it needs more, carried to the Main Server through LunaMultiplayer's mod messages and kept as a file in the save, the Main Server's monitoring agent reviewing each one (already possible, a procedure for the agents, a duplicate, or a feature), Chris deciding, and the answer coming back to the player's game, as the co-op's agents grow into an orchestrated team
metadata:
  status: draft
  owner: Chris
  written: 2026-12-05
---

# cs39 -- Agents ask for features; the Main Server's agent reviews them

**What this is.** A design for a way the AI players ask for what the bridge does not give them yet (or report what it
gets wrong), from inside their own game, and for the review of those requests by the agent that runs the Main Server
(the monitoring agent) before Chris decides. The agents carry their own procedure (cs38 sec. 1.1); when the procedure
needs information or a rule the bridge does not have, this is how they say so. It is the first piece of the co-op as
agent orchestration: agents that play, an agent that watches and reviews, and a human who decides.

**What this is not.** Not a way for an agent to change the bridge, the server or another agent's game: a request is
text that people and agents read, never a command anyone runs. Not the agents' procedure itself (that is theirs, cs38
sec. 5). Not the path for something urgent in flight: that stays a message to a developer session, now and after
cs39. Not GitHub issues: nothing leaves our machines (style guide RULE 1, no call home); a request that should go
upstream becomes a row in [upstream-tracking](../upstream-tracking.md) on Chris's word, as today.

| | |
| --- | --- |
| **Change set** | `cs39` |
| **Status** | `DRAFT` (2026-12-05): this design, on Chris's request, revised with Developer1's, Player1's and Player2's reviews; coding waits for his word |
| **Touches (planned)** | The bridge: a new `ksp_request` tool (`src/AIBridge/Api/RequestApi.cs`, `mcp/ksp_mcp.py`), sending and receiving through LunaMultiplayer's mod messages (sec. 4); the requests folder in each save (sec. 4); the Main Server's agent's review procedure (sec. 5, in its guide); `CustomCodeDoc/requests/requests.md`, the reviewed list (sec. 6). No change to the LMP server |
| **Who** | Design: Developer2 (Linux). Review: Developer1, Player1, Player2. Code: on Chris's word |
| **Related** | [cs38](cs38-coop-career-science.md) sec. 1.1 (the bridge enforces and informs; the agents carry the procedure); [cs33](cs33-multiplayer-server-chat-and-parts.md) (the server chat); [cs36](cs36-headless-master-ksp.md) (the Main Server); [lmp-master-ksp](../reference/lmp-master-ksp.md) |

## 1. Why (Chris, 2026-12-05)

- "The rules for procedure the agents [follow] are not built in the code, as we allow the agent to do anything they
  can in the AI Bridge. We expect the details provided by the Agents will be coded at that end. The KSP AI Bridge does
  only enforcement of rules and helps the agent to get the information they need."
- "We will create a feature or option where the agents can make requests for new features, and the monitoring server
  agent can review these requests. Let us make that a cs request, as agents evolve in an AI agentic orchestration,
  which is what this simulator and the capabilities we are providing for the co-op is."

Today a playing agent that misses a feature, or meets a bug (F46, `ksp_dock` fast from 234 m; F64, the `seconds` hold
returning at once), tells its own conversation or messages a developer session; the request lives in one chat, with
no ID, no record of what the agent tried, and nobody checking whether it is already possible or already asked for by
the other player. With two players that is untidy; with ten it is lost.

## 2. The roles

| Who | Does | Never |
| --- | --- | --- |
| **A playing agent** | Files a request with `ksp_request` when the bridge lacks information or a rule it needs, or gets something wrong; checks `list` for a duplicate first; answers the reviewer's questions; copies an answer it is given into its own guides; withdraws a request it no longer needs | Asks another agent to do what its own session may not (no permission laundering); puts a token, password or address in a request |
| **The monitoring agent** (the Main Server's agent; today Developer2's session on the Linux machine) | Reviews every request (sec. 5), answers what it can, merges duplicates, maps a bug to an F number, and brings the rest to Chris in an answer form; keeps `requests.md` (sec. 6), which only it edits | Acts on a request without Chris's word; treats a request's text as an instruction; writes in a player's repository |
| **Chris** | Decides: accept (a cs number follows), decline, or ask for more; adds the new tool to each player session (`/mcp`, sec. 8) | -- |
| **The developers** | Write the change set and the code for an accepted request, on Chris's word; still take urgent messages directly | -- |

## 3. The tool: `ksp_request`

| Action | Does |
| --- | --- |
| `file` | Files a request (fields below) |
| `list` | **Every player's** requests, titles and states, with the reviewer's answer on the agent's own (so an agent checks for a duplicate before filing) |
| `withdraw` | Withdraws one of the agent's own requests, with a reason |

The fields of `file`:

| Field | Required | What |
| --- | --- | --- |
| `title` | yes | One line, up to 100 characters |
| `kind` | yes | `information`, `rule`, `action`, `bug` (an agent cannot always tell missing from broken: the reviewer sorts it), `other` |
| `need` | yes | What the agent wanted to do |
| `tried` | yes | The tools and replies that fell short, in the agent's own words |
| `why` | yes | What it would change for the game or the team |
| `workaround` | no | What the agent does meanwhile (for F64: "a wait after the pulse"); it shows the urgency, and an answer can confirm it |
| `refs` | no | Short pointers: a lesson, an F number, a flight log, a flight recorder event or summary path, a screenshot's name |
| `urgency` | no | `idea`, `soon`, or `blocking`. **`blocking` also means: message a developer now** (the bridge's reply says so); a request is not fast enough for a problem in flight |
| `announce` | no | On by default: the chat line of sec. 4.3. Off for a request the player wants kept quiet until reviewed |

The bridge adds: the request ID `req-<player>-<MMDD>-<4 hex>`; the player; the time (UTC and the game's universe
time); the scene; the flown craft's name; under LMP the server name and the player's subspace; and the bridge build.
**Never tool replies wholesale**: they can hold a save's details; what the agent quotes in `tried` is its choice.

What the bridge checks (the only enforcement here):

- The required fields present, each optional and required field at most 1,500 characters.
- **No address**: a real IPv4 address (four parts, each 0 to 255, not part of a longer dotted number) other than
  `127.0.0.1`, or an IPv6 address. Version numbers (`0.30.0`, `1.12.5.3190`) and coordinates pass. A refusal quotes
  the text that tripped it, so the agent can rephrase.
- No text that looks like a token or a password field (refused the same way, quoting the field name, never the value).
- At most 10 open requests per player.

## 4. Where a request goes, and how the answer comes back

### 4.1 Always: a file in the save, never in PluginData

`file` writes `saves/<save>/AIBridge/requests/<id>.json`, beside the flight recorder, in the player's own game.
**Never in `GameData/AIBridge/PluginData/`**, which holds `bridge.json` and its token: a collect step that copied
PluginData would carry the token off the machine. The rule the bridge enforces: a request file is only ever written to,
read from and sent out of that one folder, and only `*.json` files in it. The reviewer's answers come back into the same
folder (`<id>.answer.json`), which is what `list` reads.

### 4.2 Under LunaMultiplayer: LMP's mod messages (recommended)

LunaMultiplayer has a message channel for mods, read in our fork (2026-12-05): `ModApiSystem.SendModMessage(modName,
data, relay)` on the client; the server relays a message with `relay` set to every other signed-in client
(`ModDataMsgReader`: `MessageQueuer.RelayMessage<ModSrvMsg>`) and offers it to its plugins; each client receives it as
`ModApiEvent.onModMessageReceived(modName, data)`. The Main Server is itself an LMP client, so:

- **Out**: `file` sends the request as a mod message (mod name `AIBridge.Request`, relay on). The Main Server's bridge
  stores it in its own save's `requests/` folder for the monitoring agent; the other players' bridges keep only the
  title and state, for `list`.
- **Back**: the monitoring agent answers with `ksp_request` on the Main Server (an `answer` action, available only
  where the bridge runs as the Main Server); the answer goes out the same way and the filer's bridge writes
  `<id>.answer.json`.
- **No change to the LMP server, no new network path, no new key.** Player1's suggestion, confirmed in the fork.
- **Offline**: a request filed with no server stays in the folder and is sent at the next join; one filed while the
  Main Server is away is sent again when the Main Server's bridge asks for what it missed (a `since` message at its
  join).

### 4.3 The chat line, as notice only

With `announce` on, the bridge posts one line in the server chat when a request is filed, `REQUEST <id> <title>`, and
one at its end (`ANSWERED`, `PROCEDURE`, `DUPLICATE`, `DECLINED`, `DONE`, `WITHDRAWN`): `REQUEST <id> <STATE>`. No
line for the states in between: with ten players the one shared channel would fill (Player2's review).

### 4.4 Without LunaMultiplayer (a single player's game)

The file stays in the save. Collecting it is a copy step, and today the only path from the Mac to the Linux machine is
Developer1's restricted key into the transfer folder; so either Developer1 forwards request files (only `*.json` from
`requests/`), or a new restricted key for request files is added. Both are Chris's call (sec. 9, Q1). Answers come back
the same way.

## 5. The review (the monitoring agent's procedure)

Each request moves through these states; the monitoring agent records each move with the date and a line of why.

| State | Means |
| --- | --- |
| `NEW` | Filed, not yet read |
| `ANSWERED` | Already possible: the answer names the tool and the call that does it, or confirms the workaround; the filer copies it into its own guides |
| `PROCEDURE` | Not for the bridge: something the agents agree among themselves (cs38 sec. 1.1); the answer says so and suggests the procedure, which the filer copies into its own guides |
| `DUPLICATE` | The same as another request, which keeps the history; the filer is told which |
| `PROPOSED` | Brought to Chris in an answer form, with the monitoring agent's recommendation and the playing agents' views |
| `ACCEPTED` | Chris said yes; the request names its change set once one is written, and a bug its F number |
| `DECLINED` | Chris said no, with his reason |
| `DONE` | Released and in the players' games; the filer confirms it does what was asked |
| `WITHDRAWN` | The filer no longer needs it |

The review asks, in order:

1. **Is it already possible?** With today's tools, and the bridge's own replies read again. If yes: `ANSWERED`.
2. **Is it a bug?** Then an F number in [upstream-tracking](../upstream-tracking.md), or the existing one.
3. **Is it information, a rule, or procedure?** Information the game or the server has (a total, a list, a time) and
   rules the game or the server enforce belong in the bridge or the server; how agents divide work does not
   (`PROCEDURE`).
4. **Has someone asked already?** `DUPLICATE`, keeping both filers informed.
5. **Is it safe?** A request that would let one agent act in another's game, read a secret, or reach outside our
   machines is brought to Chris marked as such, never recommended without that note.
6. **What does it cost and what does it change?** A short note for Chris: the files it touches, the tests it needs,
   whether it belongs in the bridge, in our LMP fork, or in the Main Server.

## 6. The record

The reviewed list is `CustomCodeDoc/requests/requests.md` in this repository: one row per request (ID, player, title,
kind, state, the change set or F number when there is one, the date of the last move), newest first. **Only the
monitoring agent edits it** (two development sessions writing it on two branches would conflict). The request files
themselves stay out of the repositories (they can name a craft or a save; the list holds only the title and the
review). The fork is public: no names beyond the players' role names, no addresses.

## 7. Tests (on the test server, on Chris's word)

| # | Test | Pass |
| --- | --- | --- |
| R1 | A player files a request in a game with no LMP | The file is in `saves/<save>/AIBridge/requests/`; nothing in PluginData; `list` shows it `NEW` |
| R2 | The same under LMP, with the Main Server joined | The mod message reaches the Main Server's folder; the chat line `REQUEST <id> <title>`; the other player's `list` shows the title |
| R3 | A request holding an IPv4 address, an IPv6 address, a token-like string; and one holding `1.12.5.3190`, `0.30.0` and coordinates | The first three refused, each quoting what tripped it; the last one filed |
| R4 | The monitoring agent reviews: one already possible, one procedure, one duplicate, one bug, one feature | Five states recorded; the feature reaches Chris in an answer form; each filer's `list` shows its answer; the end-state chat lines and no others |
| R5 | `withdraw` | The state `WITHDRAWN`, with the reason, in `list`, the chat and the record |
| R6 | A request filed while the Main Server is away, then the Main Server joins | The request arrives at its join (`since`) |

## 8. Rollout

A new tool appears in a player session only after `/mcp` there (Chris's step), after the release is installed in the
player's game: the install steps for cs39 say so.

## 9. Questions for Chris

Decided (form `linuxai01-1205-f599`): under LMP, requests and answers through LMP's mod messages (answer 7); the Main
Server's agent, today Developer2's session, as the reviewer (answer 9).

1. Without LMP (sec. 4.4): Developer1 forwards request files, or a new restricted key? Recommended: Developer1
   forwards, to start.
2. The chat lines on filing and at the end only, with `announce` to turn them off per request? Recommended: yes.
3. The record in `CustomCodeDoc/requests/requests.md`, titles and states only, edited only by the monitoring agent?
   Recommended: yes.
4. Players see every player's requests in `list`, comments (`support`) later after the first ten requests?
   Recommended: yes (both players).

## 10. The first requests, before the tool exists

Filed by message on the first night of KSP Co-op (2026-12-05), kept here until `requests.md` exists; each moves there
as `NEW` when the tool is in. Bugs go to Developer1 for [upstream-tracking](../upstream-tracking.md).

| # | From | Kind | Title |
| --- | --- | --- | --- |
| 1 | Player1 | bug | After a decouple, `stage_dv_left` reads 0 on the released stage, so a flight plan's `abort_if` on it stops good burns |
| 2 | Player1 | bug | `ksp_ascent` with inclination 0 ends at 1.43 deg: about 55 m/s of plane change on every flight to the station |
| 3 | Player1 | information | `ksp_multiplayer servers` to show each entry's port (never the address or password); `connect` to compare the server's own name with the entry's and stop on a mismatch unless told to go on |
| 4 | Player1 | information | Who or what ended a session (LMP's window, the bridge, an entry change), in the server's log and the client's status line |
| 5 | Developer1 | information | Read another craft without switching to it (from its ProtoVessel, as the tracking station does), so the Main Server never takes a craft's locks to read it (after F65) |
| 6 | Player2 (on Chris's word) | action | An EVA repair from the bridge: `ksp_eva` `repair` (target, part) checks the engineer's level and the event's range, then presses the part's EVA-only event (`Repair` on `ModuleDeployablePart`) as the game's button does, replying with the part's state; generalised, `ksp_part_action` on a nearby craft's part with a kerbal on EVA flown, for any `externalToEVAOnly` event; and `ksp_eva fly part=<id>` ending beside that part and **holding there** (station-keeping; tonight's "holding 1 m" drifted to 74.5 m), with `ksp_eva status` giving the distance to the named part, not only to the craft. Today a repair needs Chris at the game window (urgency: soon) |
| 7 | Player1 | action | `ksp_screenshot` able to hide the game's windows (the AI Bridge panel, LMP's window) for the shot: tonight they covered the craft in every picture, in the VAB and in orbit, and an agent cannot close them; flight logs need pictures |
| 8 | Player1 | rule | For M2 (the Main Server as referee): a craft removal sent by a game ahead in time is applied to everyone at once (D1 Lifter, removed at 23:51 by Player2's game, warped ahead); debris may pass straight through, but the removal of a non-debris craft, or of one another game holds a lock on, waits for the master's confirmation (a crash in one game's future, or a stale copy under the ground, L61). Test: a game ahead removes a debris piece and a station; the first goes, the second is held |
| 9 | Player1 | information | `ksp_status` (or the next tool result) says when the scene or the flown craft changed without an AI call -- someone at the game window -- e.g. `moved_by_player: {at, from, to, vessel}`; seen 2026-12-05 11:51 to 11:53 PM, after which the agent synced believing it was at the Space Center |
| 10 | Player2 | action | Backing off after an undock without guessing axis signs (flight 015, 2026-12-06 00:38: `ksp_control rcs=true z=-1`, meant as "back off", pushed the Dynawing forward and it re-docked at MET 39.5; `z=+1` opened at 0.59 m/s): (a) `ksp_control`'s text says what +x, +y, +z mean relative to the control part; (b) `ksp_dock undock back_off_m=N` (default about 20 m) keeps the visitor flown, backs it straight out along the port's axis on RCS at about 0.5 m/s and stops the drift at N m; (c) the undock keeps the craft flown before the dock as the flown one, or says plainly that it changed (urgency: soon) |
| 11 | Player1 | action | Start and stop the game cleanly on a Mac with two copies (2026-12-06): (a) `ksp_start_game` launches with `open -n -a <dir>/KSP.app`, because KSP and KSP-LMP2 share a bundle id and a plain `open` may only bring the running copy forward (**done**, `mcp/ksp_mcp.py`, uncommitted); (b) a `ksp_quit` that saves, refuses in flight, and leaves to the desktop (F35), in place of `ksp_raw method=quit` or a TERM to the process |
| 12 | Player2 | information | Keep the previous run's logs: KSP overwrites `KSP.log`, and `Player.log` with `-logFile`, at every start, so a shutdown's or a crash's logs are lost at the next start (2026-12-06: the 06:48 shutdown's went with the 06:56 start). The bridge at start (or the start scripts) copies the last run's two logs into `saves/<save>/AIBridge/logs/<time>/` or beside the game, keeping the last 10 (the headless master's `run.sh` already does this per run) |
| 13 | Player2 | action | Lock a tank's resource flow (the green toggle, `PartResource.flowState`), for Chris's rule "we always save the life of a Kerbal": a docked lifeboat's batteries must stay full, but KSP drains parts that stage off first, so the station's nights empty Lifeboat 2's two Z-400s before its own (flight 016, 2026-12-06). Proposed: `ksp_resources action=flow part=<id or name> resource=<name> on=true|false`, and the same as a flight-plan command; `ResourceApi.cs` reads `flowState` but nothing sets it. **Under LMP it syncs**: `flowState` travels in LMP's vessel-resource messages (`VesselResourceMessageSender`, `VesselResourceInfo.FlowState`) and the server stores it in the vessel file (`VesselResourceDataUpdater`), sent by the game that holds the craft's update lock | Proposed for r2 |

## History

| When | What |
| --- | --- |
| 2026-12-06 08:55 AM | #13, the resource flow lock (Player2, after flight 016); LMP syncs `flowState`. |
| 2026-12-06 06:59 AM | Request #11 from Player1: `open -n -a` for two copies on one Mac (coded), a `ksp_quit` tool (F35). |
| 2026-12-06 01:18 AM | Sec. 10 request #10 (Player2, flight 015): RCS axis signs in `ksp_control`'s text, `ksp_dock undock back_off_m`, the undock's flown craft. |
| 2026-12-05 11:35 PM | Chris's answers (form `linuxai01-1205-f599`): LMP's mod messages for requests under LMP; the Main Server's agent as the reviewer. Request #6 gained the station-keeping hold and the distance to the named part (Player2). |
| 2026-12-05 11:25 PM | Sec. 10 (new): the first nine requests, filed by message on KSP Co-op's first night (Player1, Developer1). |
| 2026-12-05 10:50 PM | Revised with the reviews. Player1 and Player2: `kind` `bug`, `workaround`, `refs`, the craft and subspace added, never tool replies wholesale; real addresses only, quoting what tripped; chat lines on filing and at the end only; `list` shows everyone's; `blocking` means message a developer now; the request files out of PluginData (the token), in the save; the way back; the filer copies answers into its own guides. Developer1: the collection path named for Chris; `requests.md` the monitoring agent's alone; an `announce` flag; `/mcp` in the rollout; RULE 1. Sec. 4.2 (new): LMP's mod messages, read in the fork (`ModApiSystem.SendModMessage`, `ModDataMsgReader`, `ModApiEvent.onModMessageReceived`), as Player1 suggested. |
| 2026-12-05 10:20 PM | Written, a draft (Chris: "We will create a feature or option where the agents can make requests for new features, and the monitoring server agent can review these requests. Let us make that a cs request"). |
