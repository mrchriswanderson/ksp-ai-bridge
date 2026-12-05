---
name: cs33-multiplayer-server-chat-and-parts
description: Change set cs33 -- the LunaMultiplayer server in the bridge -- ksp_status says plainly that the game is multiplayer, on which server, with which LunaMultiplayer version and who is online flying what; ksp_multiplayer reads and writes the server's chat (one channel for every player, or the server's console), and checks parts against the server's mod control, with a pre-flight stop for a craft the server would send back
metadata:
  status: current
  owner: Chris
  written: 2026-12-04
---

# cs33 -- The LunaMultiplayer server: who, where, chat and parts

**What this is.** What an AI flying in a shared LunaMultiplayer (LMP) universe needs to know about the server and the
other players, and a way to talk to them: the server and its version, the players online and their craft, the
server's chat, and the parts the server allows. All of it is read from LMP's client in the game, by reflection, as
[cs27](cs27-multiplayer-lmp.md) reads it.

**What this is not.** No change to LMP, and nothing written to the server's files. Adding a part to the server's list
is the operator's job: the LMP fork's `lmp-cs08` (`lmp-runner allow-part`).

| | |
| --- | --- |
| **Change set** | `cs33` |
| **Status** | `IN PROGRESS` (2026-12-04): coded; compiles; `bridge_check.py --offline` 1.29.0 passes (PASS 31, WARN 1), 10 markers. Committed (`91faec6`, not pushed). **In both games** since 9:34 PM, both closed (dev builds `20261204213412` main game, `20261204213418` second game; Chris: "Please check everything in and we will test"); not tried yet. **1.1.0** (the part-count stop, Player2's note; Chris: "Yes please add 200-part from cs33") compiles, offline checks PASS 31, WARN 1; uncommitted. **In both games** since 2:20 AM on 2026-12-05, both closed (dev builds `20261205022021` main game, `20261205022022` second game; Chris: "Yes to both", both playing sessions' "clear" first); not tried yet |
| **Touches** | Ours: `src/AIBridge/Api/MultiplayerServer.cs` 1.1.0 (new: a partial of cs27's `Multiplayer` class), `src/AIBridge/Api/Multiplayer.cs` 1.5.0 (cs27's: the status's new parts, the command's actions, the chat watched each frame), `src/AIBridge/Api/PreflightApi.cs` 1.2.0 (cs11's: the stops), `CustomCodeBuildScripts/bridge_check.py` 1.29.0. Upstream's: `src/AIBridge/Api/ChatApi.cs` (1 marker), `src/AIBridge/Api/NavApi.cs` (3), `src/AIBridge/Api/EditorApi.cs` (1), `mcp/ksp_mcp.py` (5) |
| **Depends on** | cs27 (LMP seen by reflection), cs11 (the pre-flight check) |
| **Upstream** | Ours: upstream has no LMP support. Could go with cs27 if that is ever offered |
| **Related** | [cs27](cs27-multiplayer-lmp.md), [cs11](cs11-preflight-checks.md), [cs28](cs28-web-dashboard.md) (the server tab, and sec. 3.1 the operator's page where the server's limits and settings are changed, backlog); the LMP fork's `lmp-cs08` |

## 1. Why (Chris, 2026-12-04)

From the review of LMP's wiki: "So we do not have revert on the LMP, correct? And so we need to let the Player Agents
know that and let them know they are running in multiplayer mode. And so they need to know who is online, and do we
have chat on the server of LMP that can be use to talk, to the server as a whole or to other Players. That would be a
change and a feture to have on a multiplay server." Then: "Also the status to tell them what Multiplayer server it is
and maybe version of multiplayer would be helpful." On parts: "We need a way to add parts, like AIB-1 ... and also do
we have a way for the Player agents in Bridge check the parts allowed?"; his choice, "Bridge: check allowed parts".

## 2. What LMP has (read in its code, 2026-12-04)

| LMP | What it holds |
| --- | --- |
| `Systems/Chat/ChatSystem` | The chat: `ChatMessages`, a queue of (from, text) kept to a limit; `MessageSender.SendChatMsg(text, relay)`. With `relay` the server sends the line to every player, the sender too, and logs it; without, the line goes to the server's console only. No private messages, no channels. The server's console writes to all with `/say` |
| `Systems/Status/StatusSystem` | Each player online (`PlayerStatusList`) and this game's own (`MyPlayerStatus`): `VesselText` (the craft flown), `StatusText` (what they are doing) |
| `Systems/SettingsSys/SettingsSystem.ServerSettings` | As the server sent them: `GameMode`, `GameDifficulty`, `SafetyBubbleDistance`, `MaxVesselParts`, `AllowCheats`, `WarpMode` |
| `SettingsSystem.CurrentSettings.Servers` | The servers this game knows, by name, address and port (and a password, which the bridge never reads) |
| `Network/NetworkMain.ClientConnection` | The connection: its `ServerConnection.RemoteEndPoint` is the server's address |
| `LmpCommon.LmpVersioning.CurrentVersion` | LMP's version. LMP lets a game join only a server of its own version, so it is the server's too |
| `Systems/Mod/ModSystem` | The server's mod control as it sent it at the connection: `ModControl`, `ModControlData.AllowedParts`, `AllowedResources`; `GetBannedPartsFromPartNames`, `GetBannedResourcesFromResourceNames` |

## 3. What the bridge does

| Where | What |
| --- | --- |
| `ksp_status` `multiplayer` (and `ksp_multiplayer status`) | `note`, one line first: "MULTIPLAYER: this game is connected to the LunaMultiplayer server <name> at <address> (LunaMultiplayer <version>) and shares one universe with N other players online: <player> (<craft>), ...", with where to look next. `server`: name (from this game's list, or "not in this game's list of servers"), address, `lunamultiplayer`, `game_mode`, `difficulty`, `safety_bubble_m`, `max_parts_per_craft`, `mod_control`, `allowed_parts`. `players_online`: each player (you marked) with `craft` and `doing`. `server_chat_waiting` when lines wait |
| `ksp_multiplayer chat` | The last lines (`last`, default 20, at most 100) of the server's chat since this game joined or the bridge was loaded: `from`, `text`, `local_time`, `you` for this game's own |
| `ksp_multiplayer say` | `text` (300 characters at most, one line) to every player (`to` `all`, the default) or to the server's console (`to` `server`); one line every 2 s at most; the panel shows it |
| Any tool's result | New lines from other players go to the AI once, as `server_chat`, after the result (they ride the reply to `chat_next`, which the MCP server already asks after every tool) |
| `ksp_wait` | Ends with "a player wrote in the server chat", the lines in `server_chat` |
| `ksp_multiplayer parts` | `mod_control`; with it on, the parts named (`parts`: names or titles) or else the craft in the editor or the craft flown, with its resources, checked by LMP's own methods: `refused_parts`, `refused_resources`, `ok`, `unknown_parts`. With mod control on or off: `max_parts_per_craft` (the server's `MaxVesselParts`) and, for the craft in the editor or flown, `craft_parts` and `craft_within_part_limit` |
| Pre-flight check (`ksp_build`, `ksp_craft`, `ksp_launch`) | A stop, `multiplayer_parts`, for parts or resources the server refuses: LMP would send the craft back to the space centre at launch. Passed when connected and all are allowed. And a stop, `multiplayer_part_count` (1.1.0), for a craft with more parts than the server's `MaxVesselParts` (200 by default): LMP's client refuses such a launch, shows its "too many parts" window and loads the space centre (`FlightDriver_SetStartupNewVessel`, `partCount > MaxVesselParts`, so exactly 200 passes). Checked with mod control on or off. Only launches are checked: a craft grown past it by docking is never refused, by the client or the server |

**Decisions:**

- **A partial class, in its own file**: cs33's code stays apart from cs27's, with three lines in `Multiplayer.cs` to
  call it.
- **The chat copied by reference, twice a second.** LMP's queue holds tuples, compared by value, so two equal lines
  would look the same; the bridge keeps a reference to the last line it saw and takes what follows. The lines already
  there when the game joins (or the bridge loads) are history, never given as new.
- **New lines through `chat_next`**, not a second request after every tool: the MCP server already asks it.
- **A wait ends on a line from another player**, as it ends when the player in the panel says something: an AI can
  then answer a request to sync or to clear the station. The tool's description asks it not to chat for nothing.
- **2 s and 300 characters** for the AI's lines, so that two AIs cannot flood the server.
- **The parts check is LMP's own** (its `GetBanned...` methods on the list the server sent), so it says what LMP will
  do at launch. A stop, not a warning: the launch would be undone at once.
- **No password is read.** The server's name comes from the game's list of servers by address and port only.

**Not taken:** private messages (LMP has none); channels; the server's chat history from before the game joined (LMP
sends none); adding parts from the bridge (the operator's, `lmp-cs08`); reading the server's own files.

## 4. How it will be tried (on Chris's word, after the install)

| # | Try | Expected |
| --- | --- | --- |
| 1 | `ksp_status` in each game on the server | `multiplayer.note` names the server, LMP 0.29.x and the other game's player with its craft; `server.mod_control` false (our server's `ModControl` is off: any part allowed; checked 2026-12-04 by Player2 and by a count, the file unread); `players_online` both |
| 2 | Player1: `ksp_multiplayer say` "test from Player1" | Shown in both games' LMP chat; Player2's next tool result has it in `server_chat`; Player2's `ksp_wait` ends with "a player wrote in the server chat" |
| 3 | The operator: `/say` at the server's console | Both games get it as `server_chat` (from the console's name) |
| 4 | `say` twice within 2 s; 400 characters | The second refused with the wait; the long one cut, with a note |
| 5 | `say` `to` `server` | In the server's log only; in this game's `chat` marked `to: server` |
| 6 | `ksp_multiplayer parts` with the editor's craft holding AIB-1 | On our server (`ModControl` off): `mod_control` false and nothing refused. With mod control on: `ok` true (AIB-1 is on the server's list since 2026-12-04); with a made-up part name: `unknown_parts` |
| 7 | A craft with a part removed from the server's list (on a scratch server with `ModControl` on) | `ksp_build`'s pre-flight shows the `multiplayer_parts` stop; `ksp_launch` refuses |
| 8 | Not connected (single-player) | No change: no `note`, `say` refused "Not connected" |
| 9 | A craft of more than 200 parts in the editor (or `MaxVesselParts` lowered on a scratch server) | `ksp_build`'s pre-flight shows the `multiplayer_part_count` stop; `ksp_launch` refuses; `ksp_multiplayer parts` gives `craft_within_part_limit` false. At exactly 200: passed |

## 5. Wiki

At the install: `wiki/Multiplayer.md` (the note, the server, players online, the chat, the parts check),
`wiki/AI-Guides/bridge-tools.md` (a row for talking to the other players), `wiki/Home.md`'s build line. **Done
2026-12-05** with the 1.1.0 install, and `wiki/Tools-and-autopilots.md`'s Multiplayer row (only the part limit had
reached the wiki at the first install, 2026-12-04; `CHANGELOG-wiki.md` has the rows).

## History

| Date | Change |
| --- | --- |
| 2026-12-04 | Written and coded on Chris's word (his questions on revert, who is online and chat; "Also the status to tell them what Multiplayer server it is and maybe version"; "Bridge: check allowed parts"). Compiles; offline PASS 31. Not installed. |
| 2026-12-04 | Committed (`91faec6`) and installed in both games, 9:34 PM, games closed, both playing sessions' "clear" first (Chris: "Please check everything in and we will test"). |
| 2026-12-04 | Sec. 4's tries 1, 6 and 7 corrected: our server's `ModControl` is off, so the parts stop cannot fire there (Player2's note). |
| 2026-12-04 | `MultiplayerServer.cs` 1.1.0, `PreflightApi.cs` 1.2.0: the stop `multiplayer_part_count` for a craft over the server's `MaxVesselParts`, with or without mod control, and the count in `ksp_multiplayer parts` (Player2's note; Chris: "Yes please add 200-part from cs33"). Sec. 3, try 9. |
| 2026-12-05 | 1.1.0 installed in both games, 2:20 AM, games closed, both playing sessions' "clear" first (Chris: "Yes to both"). |
| 2026-12-05 | Sec. 5's wiki written (missed at the first install): `Multiplayer.md`, `Tools-and-autopilots.md`, `AI-Guides/bridge-tools.md`, `Home.md` (Chris: "Also note when we add features we need to update the wiki"). |
