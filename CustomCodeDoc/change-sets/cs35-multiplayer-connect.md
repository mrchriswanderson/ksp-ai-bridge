---
name: cs35-multiplayer-connect
description: Change set cs35 -- joining a LunaMultiplayer server from the bridge -- ksp_multiplayer servers, connect, disconnect and rejoin, through LunaMultiplayer's own connect and disconnect methods with the server entry the player saved, so an AI can sign in and leave without the player clicking LMP's window; the address and the password never in a reply
metadata:
  status: current
  owner: Chris
  written: 2026-12-05
---

# cs35 -- Joining a LunaMultiplayer server from the bridge

**What this is.** A design for four new `ksp_multiplayer` actions: `servers` lists the servers the player saved in
LunaMultiplayer's window, by name; `connect` joins one and answers once the Space Center has loaded; `disconnect`
leaves the server, back to the main menu; `rejoin` does both, the remedy of lesson L56. Each one calls the method that
LunaMultiplayer's own Connect or Disconnect button calls, with the server entry the player saved there.

**What this is not.** Not a way to add, change or remove a server entry: the player does that in LMP's window. Not a
way to see or set a password: the entry's password is passed to LMP's own connect method and goes nowhere else. Not a
change to LunaMultiplayer or the server: the client's methods are public, so only the bridge changes.

| | |
| --- | --- |
| **Change set** | `cs35` |
| **Status** | `IN PROGRESS` (2026-12-05): coded on Chris's word ("I will go with all the recommendations suggested"); both variants compile; `bridge_check.py --offline` 1.32.0 passes (PASS 35, WARN 1), 2 markers, the password check and the `game_log` scrub check. The independent review's findings fixed (sec. 8). **In both games since 2026-12-05 1:46 PM** (`20261205134614` main, `20261205134620` second; commit `a11b1ea`); tries 1, 2, 9, 10 and 12 of sec. 4 passed the same afternoon (both games joined through `connect`), the rest not yet tried |
| **Touches** | Ours: `src/AIBridge/Api/MultiplayerConnect.cs` 1.0.1 (new, a partial of `Multiplayer`: `multiplayer_connect`, an async call, the `servers` list, and `ScrubAll`), `src/AIBridge/Api/Multiplayer.cs` 1.7.2 (the `servers` action; registers `multiplayer_connect`; `status` gives `connection` and `servers` while not connected; `Tick` forgets the joined name once disconnected), `src/AIBridge/Api/MultiplayerServer.cs` 1.2.1 (the address out of `status`; the address read from the `IPEndPoint`), `src/AIBridge/Api/DiagnosticsApi.cs` 1.0.1 (cs04's `game_log`: lines scrubbed of the server's address), `src/AIBridge/Api/RealtimeAi.cs` 1.8.1 (`Multiplayer.Tick` in its own `try`), `CustomCodeBuildScripts/bridge_check.py` 1.32.0 (2 markers; the password read only on the connect call's line; `game_log` scrubs both its sources). Upstream's: `mcp/ksp_mcp.py` (2 markers: the new actions and `server` in cs33's `ksp_multiplayer`; `join_or_leave`, which follows a join longer than one request with the `servers` action). `Registry.cs`: none (`Multiplayer.Register` is called already) |
| **Depends on** | [cs27](cs27-multiplayer-lmp.md) (LunaMultiplayer seen by reflection) and [cs33](cs33-multiplayer-server-chat-and-parts.md) (the server's name found from the connection, `ksp_multiplayer`'s actions) |
| **Upstream** | Not offered: upstream's bridge has no LunaMultiplayer support |
| **Related** | Lesson L56 in the sessions repo (after a revert under LMP: the main menu and rejoin); [the stale-copy analysis](../reference/lmp-stale-copy-after-revert.md) |

## 1. Why (Chris and the playing sessions, 2026-12-05)

- Chris asked Player1 and Player2 to sign in to the LMP server; neither could. LMP's window is drawn with Unity's
  IMGUI, so `ksp_ui` sees no buttons at the main menu, and nothing in the bridge connects. Both asked Chris to click
  LMP's green Connect button: Player2's game joined at about 2:57 AM, Player1's at 2:58.
- Chris: "The Player1 and Player2 do not have access to connect into the LMP server. Can we write that up as a cs
  feature."
- Player1's recommendation, for both playing sessions: connect from LMP's own saved list by name (the only one, or
  the last used, when left out), with LMP's own connect method on the main thread as its button does; the reply says
  connected or why it failed, and a wait for "connected" would help; disconnect with LMP's own Disconnect, back to the
  main menu, which is also the rejoin lesson L56 asks for after a revert; refused when already connected; the server's
  address never printed, only its name, so nothing private reaches their journals. Player2 ruled out `ksp_raw`
  reflection and mouse clicks from outside the game as too risky on a shared server with two KSP windows open, and
  Player1 agreed.

## 2. What LunaMultiplayer does (read in its code, 2026-12-05)

Read in the LMP fork (`LmpClient`, `LmpCommon`), the version both games run (0.30.0).

- **The Connect button** (`Windows/Connection/ConnectionDrawer.cs`, `DrawTopButtons`): shown while
  `MainSystem.NetworkState <= ClientState.Disconnected`; it calls
  `NetworkConnection.ConnectToServer(entry.Address, entry.Port, entry.Password)` with the entry selected in the
  window, `SettingsSystem.CurrentSettings.Servers[SelectedIndex]`. `SelectedIndex` is a private static of
  `ConnectionWindow` and is not saved: LMP keeps no "last used" server. A `ServerEntry` holds `Name`, `Address`,
  `Port` and `Password`.
- **`NetworkConnection.ConnectToServer(hostname, port, password)`** (`Network/NetworkConnection.cs`) resolves the
  name, then returns at once if `NetworkState > Disconnected`; otherwise it sets `Connecting` and goes on in a task of
  its own: it waits for LMP's part-module patching ("Patching part modules (runs on every restart)"), starts the
  network client and sends the password in the connect message. Its status line, `MainSystem.Singleton.Status`, says
  "Connecting to <address>:<port>" meanwhile, and LMP's log line gives the address too.
- **The states** (`LmpCommon/Enums/ClientState.cs`): `DisconnectRequested` -1, `Disconnected` 0, `Connecting` 1,
  `Connected` 2, `Handshaking` 3, `Handshaked` 6, then the syncs (settings, kerbals, subspaces, colours, flags,
  players, scenarios, locks, 7 to 25), `Starting` 35, `Running` 36. At `LocksSynced` LMP starts the game
  (`StartGame`); at `Starting`, once the scene is the Space Center, it sets `Running`
  (`Systems/Network/NetworkSystem.cs`).
- **Why a connect fails**, as LMP says it: "Hostname resolution failed", "Initial connection timeout", "Handshake
  failure: <the server's reason>" (a wrong password, a name already in use, the server full), "Failed mod validation"
  (LMP's mod window then lists what the server refuses). Each one goes through `Disconnect(reason)`, which sets
  `Status` to "Disconnected: <reason>".
- **`NetworkConnection.Disconnect(reason)`**: when `NetworkState > Disconnected`, sets `DisconnectRequested`, closes
  the connection and sets `Status`. Outside the flight and the editors it sets `ForceQuit`, and LMP stops the game:
  back to the main menu. In a flight or an editor it only shows its disconnect message, and the player is left in a
  server's game with no server.
- **The main menu disconnects already** (`MainSystem.cs`): while `Running`, a scene change to the main menu calls
  `Disconnect("Quit to main menu")`. So the bridge's `goto main_menu` leaves a server today; only joining is missing.
- **The disclaimer**: LMP shows its connection window only once the player has accepted its disclaimer
  (`SettingsStructure.DisclaimerAccepted`).
- **Every game on one Mac gives the server the same player id** (`MainSystem.UniqueIdentifier` is Unity's
  `SystemInfo.deviceUniqueIdentifier`). The server takes both games (it tells players apart by name); a ban by id
  would ban both.

## 3. What the bridge will do

### 3.1 The actions

| `ksp_multiplayer` action | What it does | Where |
| --- | --- | --- |
| `servers` | The servers saved in LMP's window, by name, the one selected there marked, the connection's state, and LMP's own status line (address taken out) while not running | Anywhere LMP is loaded |
| `connect` (`server`: a name) | Joins the server: LMP's `ConnectToServer` with that entry; the reply comes once LMP is `Running`, or with the reason it failed | The main menu only |
| `disconnect` | Leaves the server: LMP's `Disconnect`; the reply comes at the main menu | The Space Center, the tracking station, or the main menu while still connecting (a cancel; not while LMP patches part modules) |
| `rejoin` | `disconnect`, then `connect` to the same server: lesson L56's remedy | The Space Center or the tracking station |

- **The server's name.** It may be left out only when one server is saved; with several, refused with the names
  (the review, sec. 8: the row selected in LMP's window is not saved and nothing tells the AI which it is). Matched
  like `ksp_vessels` names: case and spaces ignored.
- **The reply of `connect` and `rejoin`**: `joined` (the server's name), `player` (the name LMP signs in with),
  `subspace`, `took_s`, the scene (`space_center`) and a hint: `ksp_multiplayer status` for the players and their
  times. A failure gives LMP's reason with any address taken out ("Handshake failure: the name is already in use",
  "Failed mod validation: LMP's window lists the parts"). The game watches a join to its end (180 s at most; the
  first connect after a game start patches every part module first), even after the HTTP call has given up, so the
  panel and the log still get the outcome. The MCP tool's call ends after about 42 s; it then follows the connection
  with `servers` until it runs, fails, or the call's budget is spent (sec. 8).
- **A wait.** `connect` waits by itself, so no `ksp_wait` condition is needed: it is an async call, as loading a save
  is (`GameApi.LoadSave` waits for the Space Center the same way).
- **`status` at the main menu.** Today `ksp_multiplayer status` speaks of a server only once connected. With cs35 it
  also gives `connection` (disconnected, connecting, syncing, running) and the saved servers' names, so an AI at the
  main menu learns that it can join.
- **The panel**: "joining <name>", "joined <name> as <player>", "left <name>"; the reason when it fails.

### 3.2 Refusals

- **Pause AI**, as every action (`BridgeHost.Begin`).
- **LMP not installed**, as cs33's actions.
- **Already connected or connecting** (`NetworkState > Disconnected`): "already on <name>"; `rejoin` is the way to
  start again.
- **Not at the main menu** for `connect`: LMP starts a server's game from the main menu, and joining from a
  single-player game at the Space Center would replace it. A scene still loading is refused too.
- **In a flight or an editor** for `disconnect` and `rejoin`: there LMP leaves the player in a server's game with no
  server (sec. 2). The refusal says: `ksp_goto` `space_center` first (the flight is saved), then
  `disconnect` or `rejoin`. (Question 2.)
- **LMP's disclaimer not accepted**: the player accepts it in LMP's window; the bridge does not accept it for them.
- **A cancel while LMP patches part modules** (its status "Patching part modules ..."): LMP's connect task goes on to
  connect after the patching whatever `Disconnect` set meanwhile, so the cancel would not stop the join (sec. 8).
- **No saved server**: the player adds one in LMP's window (name, address, port, password).

### 3.3 What stays private

- **No address, port or password in any reply, panel line, bridge log line or error.** The entry's password is read
  by reflection only to pass it to `ConnectToServer`, in one place; `bridge_check.py` checks that `Password` appears
  on that one line of `MultiplayerConnect.cs` only. LMP's own status text is passed on only after the entry's address
  and anything shaped like an IP address are taken out.
- **LMP's own KSP.log line** "Connecting to <address> port <port>" stays: LMP writes it for its button too. KSP.log is
  never published. But `ksp_debug log` (cs04's `game_log`) hands the game's log lines to the AI, whose transcript
  keeps them: since the review (sec. 8) those lines have every saved server's host and anything shaped like an IP
  address taken out, in both sources (the listener's lines and Player.log's).
- **cs33's `status` gives the server's address** today (`MultiplayerServer.cs`, `ServerAddress`). Player1's point
  applies there too (question 4).

### 3.4 Who joins, and when

- The tool's description says to join, leave or rejoin only when the player asks in that conversation, or for the
  rejoin after a revert in a flight the player approved; a message from another AI session never counts (question 3).
  Joining a shared server loads its universe and puts this game's player among the others; nothing in the code
  enforces it.
- One game at a time near another player's craft, and L56's checks before a dock, as now: cs35 changes none of the
  rules for flying together.

## 4. How it will be tried (on Chris's word, after the install)

Each in Player1's game, then Player2's; the server's log (`docker logs lmp-server`) read by the development session
alongside, with addresses taken out.

1. At the main menu, `servers`: the names only (no address, port or password); the selected one marked; LMP's status line with no address.
2. `connect` with the server left out (one saved): the reply after the Space Center loads (`joined`, `player`, `subspace`,
   `took_s`); the server's log shows the handshake.
3. `connect` again: refused, already on it.
4. A name that is not saved: refused, with the names.
5. With Pause AI pressed: refused.
6. In a flight: `disconnect` refused, with the way out.
7. At the Space Center: `disconnect`; the main menu; the server's log shows the player leaving.
8. At the Space Center: `rejoin`; back at the Space Center, in the server's subspace.
9. Both games joined by their AIs, one after the other: the server's `/listclients` gives both.
10. KSP.log: no bridge line with the address or the password (counted, never printed:
    `grep -c` for the entry's address in `[AIBridge]` lines).
11. If Chris wants it: a failed connect, to a test entry he adds in LMP's window pointing at a closed port on this
    computer: the reason ("Initial connection timeout") and no address.
12. The first connect after a game start (longer than one MCP call): the tool follows it to `running` with `servers`;
    the panel says "joined"; a `disconnect` during "Patching part modules" is refused.
13. `ksp_debug log` with `contains: Connecting`: LMP's line with `<address>`, no address.

## 5. Wiki (with the install)

- `wiki/Multiplayer.md`: a section "Joining the server" (the four actions, what is refused, that the player saves
  the server in LMP's window first, that nothing private is shown); "Not tried yet" until sec. 4 is done.
- `wiki/Tools-and-autopilots.md`: the Multiplayer row names the new actions.
- `wiki/AI-Guides/bridge-tools.md`: the rows, and the build's History row.
- `wiki/Home.md`: the build line. `CustomCodeDoc/CHANGELOG-wiki.md`: a row for each page.
- The playing sessions keep their own notes (the sessions repo is theirs); the install message tells them what
  changed.

## 6. Steps, on Chris's word

1. The modding guides (`../ksp-ai-bridge-sessions/kspmod`) on calling another mod by reflection, as cs27 does;
   any difference in `reference/modding-guides.md`.
2. `MultiplayerConnect.cs`: `servers`, `connect`, `disconnect`, `rejoin` (one async call, `multiplayer_connect`), by
   reflection on `LmpClient.Network.NetworkConnection`, `LmpClient.MainSystem` and
   `LmpClient.Systems.SettingsSys.SettingsSystem`, each looked up once and checked; LMP's methods called on the main
   thread, as its buttons call them.
3. `Multiplayer.cs`: register it; `status` at the main menu. `ksp_mcp.py`: the actions and `server` in
   `ksp_multiplayer`, routed to `multiplayer_connect` through `slow_rpc` (as `ksp_goto` and loading a save are). `bridge_check.py`: the marker and the password check.
4. `./build.sh check`, `bridge_check.py --offline`.
5. The install, as before: a fresh "clear" from each playing session first, never while either flies, "done" after;
   then `/mcp` in each.
6. The wiki of sec. 5 with the install; the tries of sec. 4.

## 7. Questions for Chris (answered)

1. Code it now? **Yes** (Chris, 2026-12-05: "I will go with all the recommendations suggested"). (Recommended: yes. Both games stay on the server meanwhile; the install waits for both playing
   sessions' "clear".)
2. `disconnect` and `rejoin` in a flight or an editor: refuse, as written (recommended), or allow LMP's in-flight
   disconnect, which leaves the player flying a server's craft with no server? Player1 also recommends refusing: in a
   flight a running program stops, a craft left in the air with nobody near is deleted below 0.01 atm, crew and all,
   and LMP issue #654 can blow up a craft near another player. **Refuse** (Chris, the same answer).
3. Join only when the player asks or the plan says so, written in the tool's description (recommended), or let an AI
   join whenever it starts a session at the main menu? Player1 recommends Chris's word in that turn, as for a
   flight, or L56's rejoin after a revert inside a flight he approved; another session's message never counts.
   **Only when the player asks**, with Player1's wording, in the tool's description (Chris, the same answer).
4. Take the server's address out of cs33's `status` too, keeping its name (recommended, Player1's point), or leave
   it? Player1 recommends taking it out everywhere: cs33's note showed it "Local at <address>:<port>" today, harmless
   on this Mac, but the journals and the public wiki should never pick up an address by copy and paste. **Take it
   out** (Chris, the same answer): `MultiplayerServer.cs` 1.2.0.

## 8. The independent review (2026-12-05)

A fresh-eyes review of `MultiplayerConnect.cs`, the `ksp_mcp.py` routing and the address handling, run before the
install. Chris: "put a higher priority on bugs that you created during this code change and on documenting them, as
that is top priority to make sure we have a stable platform for the two players to work in." Each finding fixed in
`MultiplayerConnect.cs` 1.0.1 unless said otherwise; none was ever in a game (cs35 is not installed).

| # | Finding | What would have happened | Fix |
| --- | --- | --- | --- |
| R1 | A join longer than one MCP call (about 42 s; the first after a game start patches every part module) | `Join` stopped on `c.Abandoned`: no panel line, no log line, the joined name never kept; `ksp_mcp.py` then watched only the scene (`settle_scene`), which can be ready at the main menu while LMP still connects, and reported that as done | `Join` watches to its own limit whatever the HTTP side does; `ksp_mcp.py`'s `join_or_leave` follows the connection with `servers` until running, failed or out of budget; `servers` gives LMP's status line while not running |
| R2 | `ksp_debug log` (cs04's `game_log`) returned LMP's own log lines unscrubbed | "Connecting to <the server's address>" in an AI's tool result and transcript | `DiagnosticsApi.cs` 1.0.1: both sources through `ScrubAll` (every saved host, then IP shapes); `bridge_check.py` checks both calls |
| R3 | A cancel during "Patching part modules" | LMP's connect task ignores the state set by `Disconnect` and connects after the patching: the reply said "stopped joining" while the join went on | `disconnect` refused while LMP's status starts with "Patching" |
| R4 | The joined name (`lastJoined`) set only on success and never cleared | A rejoin or `servers` after a slow join, or after a later join from LMP's window, could name the wrong server | Kept from the connect call, cleared on a failure and by `Multiplayer.Tick` once the connection is gone |
| R5 | `ServerAddress` over IPv6 | "[::1]:8800" or "::ffff:" forms not matched to the saved entry, so no name | `MultiplayerServer.cs` 1.2.1: from the `IPEndPoint` (IPv4-mapped as IPv4, no brackets); a saved "localhost" matches ::1 too |
| R6 | Several servers saved, `server` left out | The row selected in LMP's window (a private static, 0 by default, not saved) silently chosen | Refused with the names unless one server is saved |
| R7 | The full 8-group IPv6 form | Not scrubbed | A third pattern, which a clock time never matches |
| R8 | A plain `disconnect` whose HTTP call gave up | A misleading "after 60 s" error at once | Stops watching quietly; a rejoin's leave goes on to its join |
| R9 | `connect` right after a disconnect | LMP's state -1 (DisconnectRequested) for a moment: "Not connected" checks passed oddly | Up to 2 s' wait while the state is below 0 |
| R10 | Smaller | Running counted only at the Space Center; "rejoined" added to a "still connecting" reply; the cancel check read the state and the scene in different frames | Running in any scene but the main menu, the scene reported; "rejoined" only with a `joined` name; a frame's wait before the check |
| R11 | `Multiplayer.Tick` called bare in `RealtimeAi.Tick` | A throw there would stop cs34's transfer step and the rest of the frame | `RealtimeAi.cs` 1.8.1: its own `try`, warned once |
| R12 | Found later, in play (Player2's flight 008, with cs34's doubled "transfer done"): joined, left and could-not-join written both as a panel note and to the flight log | The panel shows each flight-log line as the game's news too: each line twice | `MultiplayerConnect.cs` 1.0.2: a note only |

The scrub patterns were tried on sample lines (an IPv4 address with " port", a bracketed IPv4-mapped one, the full
and the short IPv6 forms, a hostname, clock times, "1.12.5.3190", "v0.30.0.0", a 5-part version): addresses go,
clock times and those versions stay. Its cost: a 4-part version after a space ("Version 1.0.0.0") and a hex word
pair with "::" are taken out too. `join_or_leave` was tried against a fake game for connect, disconnect and rejoin,
success, failure and running out of time. LMP's code read again: `ConnectToServer` sets `Connecting` before its
background task starts, so the state check straight after the call holds.

## History

| Date | Change |
| --- | --- |
| 2026-12-05 | Written, a design (Chris: "The Player1 and Player2 do not have access to connect into the LMP server. Can we write that up as a cs feature."), from Player1's and Player2's recommendation and LMP's client code. |
| 2026-12-05 | Coded (Chris: "I will go with all the recommendations suggested"): `MultiplayerConnect.cs` 1.0.0, `Multiplayer.cs` 1.7.0, `MultiplayerServer.cs` 1.2.0 (no address in `status`), `ksp_mcp.py`, `bridge_check.py` 1.31.0; compiles; offline PASS 34. The wiki of sec. 5 written for the install. Not installed: the install waits for Chris's yes. Until the playing sessions' tools are reloaded (`/mcp`), the actions are reached with `ksp_raw` (`multiplayer_connect`; `multiplayer` with `servers`). |
| 2026-12-05 | The independent review's findings fixed (sec. 8; Chris: "put a higher priority on bugs that you created during this code change and on documenting them"): `MultiplayerConnect.cs` 1.0.1, `Multiplayer.cs` 1.7.2, `MultiplayerServer.cs` 1.2.1, `DiagnosticsApi.cs` 1.0.1, `RealtimeAi.cs` 1.8.1, `ksp_mcp.py` (`join_or_leave`, a 2nd marker), `bridge_check.py` 1.32.0; compiles; offline PASS 35. Still not installed. |
| 2026-12-05 | R12 (sec. 8): each outcome once in the panel (`MultiplayerConnect.cs` 1.0.2), found with cs34's doubled line in Player2's flight 008. Not installed. |
| 2026-12-05 | Installed in both games at 1:46 PM (Chris: "Yes, after the station check"; both games closed first). Tried (sec. 4): 1, `servers` gave "Local" only, marked selected, in both; 2, `connect` with the name: Player2 joined in 9.1 s, Player1 in 8.8 s, each at the Space Center in subspace 67, the server's log with each handshake; 9, the server's `/listclients`: Player1, Player2; 10, no `[AIBridge]` line holds the server's address (the one local address is the bridge's own listener); 12, the panel and the reply after the first join of a game start. Found: the join's clock set counted as a jump (F60, cs27). Not yet tried: 3 to 8, 11, 13. |
