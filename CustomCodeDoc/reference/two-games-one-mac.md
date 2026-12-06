---
name: two-games-one-mac
description: How to run two copies of KSP on one Mac, both on the same LunaMultiplayer server -- what each game must keep apart (its folder, log, LMP player name, AI Bridge port and MCP client, Telemachus port), how to add the AI Bridge and a second MCP client to the second game, and how to give its Telemachus a port of its own
metadata:
  status: current
  owner: Chris
  written: 2026-12-03
---

# Two games on one Mac, on one LMP server

**What this is.** How we run two copies of KSP side by side on this Mac, both joined to the same LunaMultiplayer
(LMP) server, and what each must keep apart so that neither steps on the other. It covers the AI Bridge (its port and
its MCP client) and Telemachus (its port) in each game. Chris, 2026-12-03, form `Mac-1203-a5ac`, answer 3: "we will
need a different port number and another /mcp client. Can we document this on how to run two on the same server. This
also include the port number for Telemachus."

**What this is not.** The multiplayer check itself and the trial are [cs27](../change-sets/cs27-multiplayer-lmp.md);
Telemachus is [cs26](../change-sets/cs26-remote-view.md) and Chris's fork of it. The LMP server's settings and its
password are in cs27 sec. 6 and the server's own folder (`lmp-server/`, not a repository), never here.

| | |
| --- | --- |
| **The two games** | The main game, `~/Projects/SourceCode-Personal/KSP` (the AI flies here); the second game, `~/Projects/SourceCode-Personal/KSP-LMP2`, a full copy made 2026-12-03 |
| **Now** (2026-12-03, 5:00 PM) | Both games have LMP and the AI Bridge, the same code: build `20261203165927` in the main game, `20261203165932` in the second (Chris, form `Mac-1203-f9f9`, "A": everything coded, cs27 with `Multiplayer.cs` 1.3.0 and `RealtimeAi.cs` 1.7.0, and cs23's F23). **Telemachus is out of both games** (Chris: "I don't see any need for the Telemachus"), moved to `<game>/_aside/Telemachus`, not deleted; sec. 4 is kept as a record. The second game's AI is a second Claude session in `~/Projects/SourceCode-Personal/ksp-lmp2-pilot/` (its own `.mcp.json`, `KSP_DIR` the second game; a `CLAUDE.md` saying which game it flies and the multiplayer rules). No port entry in the panel: the port stays automatic (form `Mac-1203-a5ac`, answer 3). |
| **The server** | `127.0.0.1:8800` (UDP), its folder `lmp-server/` beside the repositories since 2026-12-03 (cs27 sec. 6). **Since 2026-12-04, 6:06 PM** the Docker container `lmp-server`: LMP 0.30.0 behind `lmp-runner`, on Ubuntu 26.04 LTS, from the LMP fork's `LmpRustRunner/` (change set `lmp-cs07`), its port on `127.0.0.1` only. Its console: `docker exec lmp-server lmp-runner status` or `... send /countclients`; `docker stop lmp-server` lets it save. Before: the container `lmp-trial` (upstream's image), stopped and kept. **Since 2026-12-05, 10:11 PM** the long game is on "KSP Co-op" on our Linux machine (port 8800; "KSP Linux test" on 8801), each with a password Chris set, never written down here; the Mac's `lmp-server` is stopped as the fallback. Joining a server on another computer needs the games' Local Network permission (sec. 1) |

## 1. What each game keeps apart

| What | Main game | Second game | Why |
| --- | --- | --- | --- |
| **Game folder** | `.../KSP` | `.../KSP-LMP2`, a full copy | A game keeps its settings, saves and `GameData` in its own folder; the same folder cannot run twice. |
| **How it starts** | As now (the launcher, or `open -a .../KSP/KSP.app`) | `open -n -a ~/Projects/SourceCode-Personal/KSP-LMP2/KSP.app --args -logFile ~/Projects/SourceCode-Personal/KSP-LMP2/Player.log` | `-n` starts a second copy (without it macOS brings the running one forward). |
| **Its log** | `~/Library/Logs/Squad/KSP/Player.log` | `KSP-LMP2/Player.log` (`-logFile`) | Without `-logFile` both write the same `Player.log`. |
| **Window and background** | A 1280x720 window, `SIMULATE_IN_BACKGROUND = True` in `settings.cfg` | The same | Both keep running when the other is in front. |
| **LMP player name** | Its own | A different one | The server refuses a name that is already connected (`CheckPlayerIsAlreadyConnected`). Set in LMP's window, kept in `GameData/LunaMultiplayer/Data/settings.xml` (`PlayerName`, "Player" by default). |
| **LMP server** | `127.0.0.1:8800` until 2026-12-05; then KSP Co-op on the Linux machine, by its LAN address, port 8800 (the test server is 8801, the career server "KSP Career" 8802, since 2026-12-05) | The same | The same server; each game is a player. The address and password are saved in LMP's window by Chris, never in a document. |
| **macOS Local Network permission** | KSP allowed in System Settings → Privacy & Security → Local Network | The same (each copy, if listed separately) | Needed for a server on another computer (macOS 15 and later); a server on `127.0.0.1` does not need it. Without it the game's packets are dropped without an error, and LMP says "no response from remote host" after about 9 s. Restart the game after turning it on. Found 2026-12-05 at the first joins to KSP Co-op: the server saw a terminal's probe from this Mac, never the game's Connect (capture by "KSP AI Bridge Developer2"). Confirmed at 10:57 PM: with KSP allowed and the game restarted, the second game connected to KSP Co-op in 0.1 s, and the main game at 10:59 PM in 3.6 s; both at the Space Center with the 10 craft. |
| **LMP's unique ID** | The Mac's own (`SystemInfo.deviceUniqueIdentifier`, `MainSystem.UniqueIdentifier`) | **The same**: one ID per computer, whatever the folder | Not a setting. Seen in both servers' handshake lines (the Mac's, and KSP Co-op on 2026-12-05). What it changes, read in LMP's code: **a ban** (`/ban <name>`, `BanPlayerCommand`) stores the ID, so banning one game bans every game on this Mac at its next join; **the warp allotment** (`WarpAllotmentTracker`, `Universe/WarpAllotments.txt`) adds both games' warps on one line, under the last name seen. Not affected: locks, kicks, the already-connected check and chat, all by player name. The ID is never written in a document. |
| **Terrain quality** | High | High | The server refuses a game whose terrain detail differs from its own (sec. 5). |
| **AI Bridge port** | 5770 | 5771, by itself | The bridge takes the first free port from 5770 (ten tried) on `127.0.0.1`, and writes it with a fresh token to its own game's `GameData/AIBridge/PluginData/bridge.json`. Whichever game starts first gets 5770. Nothing to set by hand. |
| **Bridge token** | In its own `bridge.json` | In its own `bridge.json` | New at every start. Never copied, printed or written anywhere else. |
| **MCP client** | The `ksp` server in this repository's `.mcp.json`, `KSP_DIR` = the main game | A second MCP config, `KSP_DIR` = the second game (sec. 3) | The MCP server finds its game only by `KSP_DIR`, then reads that game's `bridge.json` for the port and token. |
| **Telemachus port** | (8085) | (8086, sec. 4) | Telemachus is out of both games since 2026-12-03; kept here for the record. Each Telemachus opened its own web server; two cannot share a port. |
| **Our tools** | As now (`KSP_DIR` is set in `~/.zshrc` to the main game) | Prefixed: `KSP_DIR=~/Projects/SourceCode-Personal/KSP-LMP2 tools/rpc status`, the same for `bridge_check.py` and `build.sh` | Each finds its game by `KSP_DIR`. |

## 2. The AI Bridge in the second game (when Chris says)

1. **Stop the second game.** The bridge's loader is new to it, so it needs a start after the install.
2. **Build into it:**

   ```sh
   KSP_DIR=~/Projects/SourceCode-Personal/KSP-LMP2 ./build.sh dev
   ```

   This installs the development loader and the newest build in the copy's `GameData/AIBridge/`, as in the main game.
   The settings rule that lets the development session run `./build.sh dev` covers the plain command only. With
   `KSP_DIR` in front, Chris runs it or allows it.
3. **Start it** as in sec. 1. Its log shows `[AIBridge] v0.11.0 listening on 127.0.0.1:5771` (or 5770, if it started
   first), and its panel shows the AI controls of that game alone.
4. **Check it:** `KSP_DIR=~/Projects/SourceCode-Personal/KSP-LMP2 tools/rpc status`.

Every later hot-swap is per game: `./build.sh dev` swaps the main game; the same with `KSP_DIR` swaps the copy. A
"clear" is needed from whichever session flies that game.

## 3. A second MCP client

The MCP server (`mcp/ksp_mcp.py`) talks to one game: the one `KSP_DIR` names. Two games need two MCP servers.

**Recommended: a second Claude session with its own MCP config.** Its tools keep their names (`ksp_status`, ...), so
the operating notes, the `ksp-pilot` skill and the guides apply unchanged, and each session flies one game. For
example, a folder for it with its own `.mcp.json` (not in any repository: it holds this Mac's paths), started with
`claude` in that folder:

```json
{
  "mcpServers": {
    "ksp": {
      "command": "/usr/bin/python3",
      "args": ["<home>/Projects/SourceCode-Personal/ksp-ai-bridge/mcp/ksp_mcp.py"],
      "env": { "KSP_DIR": "<home>/Projects/SourceCode-Personal/KSP-LMP2" }
    }
  }
}
```

Write the paths out in full: an MCP client does not expand `~` in `args`. Claude Code also takes such a file with
`claude --mcp-config <file>`.

**Not recommended: a second server, `ksp2`, in the same session.** It works, but it doubles the tool list (some 45
more tools), and the operating notes say `ksp_*` without saying which game, so a command can go to the wrong one.

Either way:

- name the sessions so that each says which game it flies (for example "KSP MCP connection Player1" for the main
  game and "KSP MCP connection Player2" for the copy);
- each session reads only its own game's `bridge.json`; neither needs the other's port or token;
- the game's panel answers only the AI connected to that game.

## 4. Telemachus in the second game

**Retired 2026-12-03:** Telemachus is out of both games (Chris), set aside in `<game>/_aside/Telemachus`. Kept as a record of how it was installed. KSP AI Bridge's own watch page is [cs28](../change-sets/cs28-web-dashboard.md), in the backlog.

1. **Install it** as in the main game: copy `GameData/Telemachus/` (Chris's fork's build, read-only, cs26) into the
   copy's `GameData/`, with the copy stopped.
2. **Give it its own port** before its first start: in
   `KSP-LMP2/GameData/Telemachus/Plugins/PluginData/Telemachus/config.xml`, set

   ```xml
   <int name="PORT">8086</int>
   ```

   The main game keeps 8085. A Telemachus that finds its port taken cannot start its web server (not tried here).
3. **Open its pages on that port:** `http://localhost:8086/telemachus/houston/ascension/index.html`. Houston's pages
   use the port they were loaded from.
4. **Check its log** (`KSP-LMP2/Player.log`): "Telemachus data link listening for requests on the following
   addresses: (...:8086, ...)", and `Read only:True`.

`IPADDRESS` works the same in both: `-1` (the template's) listens on every network the Mac has; `127.0.0.1` keeps it
to this Mac (the fork's F10).

## 5. Watching the main game's ship from the second game (not tried yet)

Chris, 2026-12-03, form `Mac-1203-0d9f`: "If we could get a second view with Luna that is great." The second game can
watch the AI's craft live, its camera on that craft, from LMP's wiki (`How-to-play-with-LMP.md`, `Lock-system.md`,
`Limitations.md`):

1. **Join the server.** Before the first connect, set the terrain quality the server asks for (Settings, Graphics,
   terrain detail: High). A different one is refused at the handshake ("Your terrain quality: Default does not match
   the server quality: High").
2. **Come to the same time.** LMP's Sync button (in its in-game window) moves this game into the other player's
   subspace. A player who warps later moves ahead again, so Sync again after a warp.
3. **Go to the craft.** Tracking Station, the craft, Fly. The other player holds its control lock, so this game only
   spectates: it watches and cannot control or revert the craft. The bridge in this game refuses commands to it too
   (cs27).

## 6. Not known yet

- How much memory and processor two games take together on this Mac. So far (2026-12-03): the main game alone in
  flight, about 0.8 GB resident, the Mac (32 GB) 53% free (2:51 PM); both running at 3:04 PM, the main game in
  flight and the second at the Space Center, about 0.4 GB and 0.8 GB resident, 76% and 61% of a processor core.
  macOS compresses idle memory, so the resident numbers move.
- Whether the second game starts every time. **Not always:** its first two starts with the AI Bridge and Telemachus
  (2:48 and 2:52 PM) crashed in LMP's own startup, and the third (about 3:00 PM), with the same files, started and
  joined the server. Both crashes were inside the Mono JIT under Rosetta, in a `memmove` while it wrote newly
  compiled code: first `MainSystem.Start` -> `SystemsHandler.FillUpSystemsList` -> `LockStore..ctor`, then
  `LocalizationContainer.LoadLanguage` -> `XmlSerializer`. From us, only the bridge's loader had run ("watching");
  the bridge build and Telemachus's addon had not started. Both `KSP.app` copies are unsigned, with the same binary.
  No mod was set aside (form `Mac-1203-c174`'s plan not needed). If a start crashes there, start it again.
- Whether LMP's time sync, with both games on one machine, behaves as with two machines (cs27 sec. 6 step 3).

## History

| Date | Change |
| --- | --- |
| 2026-12-05 | Sec. 1, the LMP server row: the three Linux servers' ports (Player1's KSP Co-op entry had pointed at the test server's 8801; fixed by Chris, joined at 23:21). |
| 2026-12-05 | Sec. 1: LMP's unique ID is the same for both games (one per computer); a ban by name bans both, and the warp allotment adds both under one line; locks and kicks go by name (raised by "KSP AI Bridge Developer2" from KSP Co-op's log; read in LMP's `HandshakeSystem`, `BanPlayerCommand`, `WarpAllotmentTracker`). |
| 2026-12-05 | The server row: the long game moved to "KSP Co-op" on our Linux machine (Chris: "Yes you can stop the Mac Docker services and we can pick up on the Linux server Docker"); sec. 1: the server row, and a row for macOS's Local Network permission, which the games need to reach a server on another computer (found at the first joins; "KSP AI Bridge Developer2": "Could you add this to the Mac notes for the multiplayer setup?"). |
| 2026-12-04 | The server row: the LMP server now runs under `lmp-runner` in the container `lmp-server` (the LMP fork's `lmp-cs07`, Ubuntu 26.04 LTS); `lmp-trial` stopped and kept (Chris: "bring up the rust runner version in ubuntu as the server we use for the testing"). |
| 2026-12-03 | The server's folder is `lmp-server/` (form `Mac-1203-b0f7`), no longer the scratch folder. |
| 2026-12-03 | Form `Mac-1203-f9f9` ("A"): both games got the bridge builds `20261203165927` and `20261203165932` (the same code), with the games stopped; Telemachus moved out of both to `_aside/Telemachus`; sec. 1's Telemachus row and sec. 4 marked retired. |
| 2026-12-03 | Sec. 5 new, watching the main game's ship from the second game (form `Mac-1203-0d9f`); the terrain quality row in sec. 1; "Not known yet" is now sec. 6, with the second game's crashes at startup (2:48 and 2:52 PM, in LMP, before our code ran; the third start worked) and the first memory numbers. |
| 2026-12-03 | Form `Mac-1203-b897`: the AI Bridge (`KSP_DIR=... ./build.sh dev`, build `20261203144329`) and Telemachus (port 8086) installed in the second game, the game stopped; the second session's folder `ksp-lmp2-pilot` with `.mcp.json` and `CLAUDE.md`; no port entry in the panel. |
| 2026-12-03 | Written (Chris, form `Mac-1203-a5ac`, answer 3), from the bridge's code (`HttpServer.Start`, `bridge.json`), `ksp_mcp.py`'s `KSP_DIR`, LMP's settings and handshake code, and Telemachus's `config.xml`. |
