---
name: cs27-multiplayer-lmp
description: Change set cs27 -- multiplayer with LunaMultiplayer -- what LunaMultiplayer changes in the game, and the bridge's check, which refuses while connected to a server the commands LunaMultiplayer does not support (quickload and quicksave, another game, pause, slow motion, AI Freeze, set_time; a revert only as LunaMultiplayer allows; time warp and cheats as the server allows).
metadata:
  status: current
  owner: Chris
  written: 2026-12-03
---

# cs27 -- Multiplayer with LunaMultiplayer

**What this is.** A change set and the design around it:

- why (sec. 1), and what LunaMultiplayer (LMP) changes in the game, read in its code (sec. 2);
- the bridge's check, coded: what it refuses in multiplayer and why the bridge needs a check of its own (sec. 3);
- how it was tried so far (sec. 4), the questions for Chris (sec. 5), and the trial with an LMP server (sec. 6).

| | |
| --- | --- |
| **Change set** | `cs27` |
| **Status** | `IN PROGRESS` (2026-12-03): coded; both variants compile; `bridge_check.py --offline` passes. **In both games** since 4:59 PM (builds `20261203165927` and `20261203165932`, form `Mac-1203-f9f9` "A"); the tries of sec. 6 with 1.3.0 not yet done. Answers on form `Mac-1203-ae0a` (sec. 5): into the game at the next swap; the trial with LMP in this game, with a second KSP watching (sec. 6); the trial server running. |
| **Touches (coded)** | `src/AIBridge/Api/Multiplayer.cs` 1.4.0 (new, ours); `src/AIBridge/Api/RealtimeAi.cs` 1.7.0 (ours: AI Freeze never holds in multiplayer; the Realtime AI switch on by itself while connected); `src/AIBridge/Core/BridgeHost.cs` 2 markers; `src/AIBridge/Api/SequenceApi.cs` 2 markers; `src/AIBridge/Api/GameApi.cs` 1 marker; `mcp/ksp_mcp.py` 3 markers; `src/AIBridge/Pilot/Autopilot.cs` 3; `src/AIBridge/Pilot/DockProgram.cs` 1; `src/AIBridge/Pilot/EvaControl.cs` 1; `src/AIBridge/Api/Registry.cs` 1; `src/AIBridge/Api/PartApi.cs` 1 (15 markers); `CustomCodeBuildScripts/bridge_check.py` 1.25.0 (ours). |
| **Upstream** | Not offered yet. Anyone who plays with LMP needs the check, so it is a candidate for upstream once it has been tried with LMP (sec. 6). It gets a row in `upstream-tracking.md` when it is offered. Each offer needs a separate yes. |
| **Related** | [cs15](cs15-realtime-ai.md) (Realtime AI and AI Freeze: the game held while the AI thinks), [cs18](cs18-alerts-and-guards.md) (flight plans, their guards), [cs25](cs25-sandbox-test-bench.md) (the test bench's save), [cs26](cs26-remote-view.md) (remote view; Chris asked about "multi-play" with it) |

## 1. Why (Chris, 2026-12-03)

Chris: "Let us document the CS for Luna and multiplay, and have a check for this mod and can stop those events that
are not supported. ksp_flight_save".

Before that, the same day:

- Chris forked LunaMultiplayer to his own GitHub account and cloned it to `~/Projects/SourceCode-Personal/LunaMultiplayer`.
- Both parts were compiled on this Mac: the server (.NET) and the client (the game's mod).
- LMP's wiki was copied into the clone's `wiki/` folder.
- A server image was built in Docker and run once. Its defaults list a server publicly and open the router (UPnP), so
  the container was stopped and removed at once.

Earlier, form `Mac-1203-7d31` question 2 had asked whether to start this change set. This request answers it.

## 2. What LunaMultiplayer changes in the game (read in its code, 2026-12-03)

Read in Chris's fork at `8550d29a` (2026-12-02); the paths are under `LmpClient/`. While the client is connected, every
patch below acts; when it is not, each one returns at once. The test the patches use is `MainSystem.NetworkState <
ClientState.Connected`, where `LmpCommon/Enums/ClientState.cs` has `Connected` = 2 and `Running` = 36.

| Where | What it does while connected |
| --- | --- |
| `Harmony/FlightDriver_SetPause.cs` | The game's pause is refused: `SetPause(true)` does nothing. |
| `Harmony/QuickSaveLoad_QuickLoad.cs`, `Harmony/KSCPauseMenu_QuickLoad.cs` | The game's quickload is refused, with LMP's message that games cannot be loaded. |
| `Harmony/PauseMenu_DrawRevertOptions.cs` | The pause menu's revert buttons are greyed out unless the craft flown is the one launched in this flight (`RevertSystem.StartingVesselId`) and the player is not spectating. |
| `Harmony/FlightDriver_RevertToLaunch.cs`, `FlightDriver_RevertToPrelaunch.cs`, `FlightDriver_ReturnToEditor.cs` | LMP's revert events: its `RevertSystem` then removes the craft on the server and puts it back. |
| `MainSystem.CreateBlankGame` | The game's `CanQuickLoad`, `CanRestart` (revert) and `CanLeaveToEditor` are on when the server's warp mode is Subspace and off when it is None. |
| `Harmony/TimeWarp_setRate.cs`, `Harmony/TimeWarp_setMode.cs` | Each warp change is checked (`WarpSystem.WarpValidation`). It is refused when the server's warp mode is None, while waiting for a subspace from the server, or while spectating. |
| `Systems/TimeSync/TimeSyncSystem.cs` | Keeps the game's clock to the server's. The game's speed (`Time.timeScale`) goes back to 1 when the clock is close. It is skewed a little when the clock is a little off, and the clock is stepped when it is far off. |
| `Harmony/DebugToolbar_WindowCheats.cs` | The cheats window works only where the server allows cheats. |
| `Harmony/SpaceTracking_FlyVessel.cs` | A craft on the pad can be flown from the tracking station only by the player who holds its lock. |
| `MainSystem` | The game's save folder is `LunaMultiplayer`, for every server. |
| `Systems/VesselCoupleSys/VesselCoupleEvents.cs` (`CoupleComplete`) | A dock keeps the craft the game makes dominant, with its id and its owner's locks. The other craft is removed on the server (`VesselRemove`), killed 500 ms later, its locks let go, and the docking player's clock jumps to the dominant owner's subspace. So a player who docks to a station another player owns is left watching that station (spectating), and the bridge then refuses dock, undock, control and EVA there (found by the second game's session, 2026-12-03, read only). (2026-12-05, corrected from [lmp-time-and-subspaces](../reference/lmp-time-and-subspaces.md): the jump happens only when the other craft has a pilot who is ahead; with nobody flying the station, there is none) |
| `Systems/KerbalSys/KerbalEvents.cs`, the server's `System/KerbalSystem.cs` | One roster for every player, kept on the server (`Universe/Kerbals/<name>.txt`), starting with Jebediah, Bill, Bob and Valentina. LMP names no kerbal: a new one gets the game's own name when it is hired, and is sent to the server and to the other players. At a launch each crew member is set Assigned and locked to the launching player (`AcquireKerbalLock`); the lock is let go when the craft is recovered or destroyed. A kerbal locked to another player is not changed here. |

**LMP's mod support** (its wiki's Mod-support, Mod-file, Mod-testing and Parts-syncronization pages, and its code;
Chris, 2026-12-03: "Make sure to review the mod support in the multiplayer"):

- **Every game needs the same parts.** Our server has mod control off (sec. 6), so nothing is checked at the door, and a
  player whose game lacks a part does not see any craft with that part. The bridge's AI Computer part (cs24) is in both
  games now; a third game would need the bridge too, or it would not see those craft.
- **Docking, a Klaw's grab, undocking and decoupling** are LMP's patches on the game's `Part.Couple`, `Part.Undock` and
  `Part.decouple`, so the other players see them whoever does them (cs29's Klaw too).
- **A part's state** reaches the other players through the fields LMP tracks for its module (`PartSync/*.xml`, 75 of the
  game's modules), caught after the module's update and button methods run, however they were called.
- **A part's button press** is relayed as a press only when a player clicks it in the part's menu
  (`Harmony/UIPartActionButton_OnClick.cs`). The bridge's `ksp_part_action` calls the button directly, so its press
  reaches the others only through tracked fields: a light, a solar panel or an antenna shows (fields), a Klaw's Free
  Pivot or Lock Pivot (a method with no field) did not. **Fixed** (Chris, form `Mac-1203-7a3b`, answer 2: "Yes code it"):
  `Multiplayer.PartButton` fires LMP's own `PartModuleEvent.onPartModuleMethodCalling` just before the bridge presses a
  button LMP relays (its module's PartSync methods), as LMP's click hook does; `PartApi.cs` 1 marker, and the Klaw's Arm
  and Release (cs29).
- **Not supported by LMP:** life-support mods; Kerbal Konstructs' statics in real time; Procedural Parts, KSP Recall,
  VesselMover, KSP1 Retooled. None is installed here.
- **Its mod test** (two games, one server: a visual, a function and a persistence test) is the shape of our own two-game
  tries; the AI Computer part and the Klaw get it.

LMP's wiki says the same on its Limitations page (the copy in the clone's `wiki/`):

- no quickload;
- no pausing;
- a revert removes the craft and puts it back, and is not allowed after a switch to another craft;
- time warp uses subspaces: each player can be at a different time, and players sync up later.

## 3. What the bridge does differently

**Why the bridge needs its own check.** LMP patches the game's menus and keys. The bridge calls the game's code
directly, so three of LMP's refusals never see it, and a fourth only makes the bridge wrong about the game:

- **Quickload.** `FlightApi.QuickLoad` loads the saved flight itself (`GamePersistence.LoadGameCfg`, then
  `FlightDriver.StartAndFocusVessel`). It never passes `QuickSaveLoad.QuickLoad`, the method LMP patches. In multiplayer
  it would put back an old local copy of the shared universe.
- **Revert.** The bridge calls `FlightDriver.RevertToLaunch` directly, so the greyed-out button does not stop it.
- **Slow motion.** The bridge sets `Time.timeScale`, and LMP's clock sync sets it back to 1.
- **Pause.** `FlightDriver.SetPause(true)` does nothing under LMP, but the bridge believes it worked. AI Freeze would
  show "paused" while the game runs on.

**The check** is in `Multiplayer.cs`, a file of ours:

- **Detection.** It finds LMP's assembly (`LmpClient`) among the game's loaded assemblies. It reads
  `LmpClient.MainSystem.NetworkState` by reflection and counts Connected (2) or later as connected, the same test LMP's
  patches use. The bridge needs no LMP to build or to run. If LMP is loaded but its state cannot be read (a later LMP
  that renamed it), the bridge counts it as connected and says so: refusing a quickload is safer than rewinding a
  shared universe.
- **Where it is asked.**
  - Every command, as it starts (`BridgeHost.Begin`, 1 marker).
  - A flight plan's steps, once when the plan starts, so a plan with a quickload step is refused before it flies. Then
    again before each step runs, in case the connection began during the plan (`SequenceApi.cs`, 2 markers).

What is refused while connected (every message starts "Not supported in multiplayer (LunaMultiplayer, connected to a
server): ..." and says why and what to do instead):

| Command (MCP tool) | In multiplayer | Why |
| --- | --- | --- |
| `quickload` (`ksp_flight_save` quickload; a flight plan's step) | Refused | One universe for every player; LMP has no quickload. The AI is told to fly with care, and that a craft launched in this flight can be reverted. |
| `quicksave` (`ksp_flight_save` quicksave) | Refused (question 1) | A saved flight cannot be loaded again while connected; the server keeps the universe itself. |
| `load_save`, `new_save` (`ksp_saves` load and new, `ksp_start_game` with a save) | Refused | While connected, the server's universe is the game. Leave the server first, from LMP's own window. |
| `revert` (`ksp_flight_save` revert_to_launch, revert_to_editor) | LMP's own rule | Only the craft launched in this flight, before a switch, and not while spectating, as LMP's menu allows. If LMP's rule cannot be read, the revert is refused. With the server's warp mode at None, the game's own switch is off too, and the bridge already refused that. |
| `pause` (on), `time_control` pause or speed below 1 (`ksp_time`), `auto_pause` on (`ksp_auto_pause`), `dev_timescale` other than 1 | Refused | LMP refuses the pause, and its clock sync undoes slow motion. The game runs in real time while the AI thinks, as with Realtime AI on. The AI is pointed to `ksp_flight_plan`. |
| AI Freeze (no command: the game held while the AI thinks) | Never holds | `RealtimeAi.WhyNot` gives "multiplayer (LunaMultiplayer): the game cannot be held". The AI's slow motion ends. `ksp_time` and `ksp_auto_pause` say so. |
| Realtime AI (the panel's switch; the `realtime_ai` command) | On by itself; switching it off refused | Chris, after the first two-player flight: "turn on the real-time AI so that it is automatically turned on and there is no pausing". Joining a server puts the switch on (`RealtimeAi.cs` 1.7.0, kept for that game), so the panel and the AI see what the game does; `realtime_ai` with `on: false` is refused while connected, and the panel's switch stays on with a line saying why. Coded 2026-12-03; not yet in the game. |
| `multiplayer` (`ksp_multiplayer`, new) | status: each player's place in time; sync: LunaMultiplayer's Sync button | Chris: "code the sync button if available then the two AI can chat and request that they sync". `status` and `ksp_status` (`multiplayer.time`): every other player's subspace and `ahead_s`, `behind_by_s` when someone is ahead, the clock's jumps. `sync`: `WarpSystem.SyncToSubspace`, forward only, to a named player or the one furthest ahead. Stricter than LMP's own `SafeToSync` (which allows a sync in the air: the log review found a 1,081 s jump during a re-entry): refused while spectating, in the air, suborbital, on an orbit into the atmosphere, with the throttle open, or while a program or flight plan runs. The two AIs agree a sync between themselves first (the tool says so). Coded; not yet in the game. |
| The game's clock jumps (no command) | Counted and told | LMP sets this game's clock when it falls 3.5 s behind the server (a low frame rate): 67 times in the main game on 2026-12-03, each with the craft off its physics for about 0.3 s. `WatchClock` tells the AI (a flight event: the first, every jump of 30 s or more, then a summary at most once a minute) and the panel. Coded. |
| The same craft rebuilt (no command) | The autopilot carries on | LMP rebuilds a craft as a new object with the same id when another player boards or changes it (`VesselLoader.LoadVesselIntoGame`: the old one destroyed, the new one made active, in one frame). Whether the autopilot let go depended on the frame: "active vessel changed", or carrying on with a dead craft's parts. Now by id: the holds carry on and so does a program, except docking and EVA (their parts are the old craft's: they stop, saying why). The second game's Ferry was idle when Bob boarded on 2026-12-03, so nothing was lost. Coded. |
| Spectating begins with the autopilot engaged (no command) | The autopilot lets go | The refusals stop new commands only, and a running hold or program would go on steering a craft another player flies (as when the player's kerbal boards another player's craft). Coded. |
| `set_time` (by `ksp_raw`) | Refused | LMP keeps each player's clock to the server's, and the bridge's clock jump has not been tried with LMP. `ksp_warp` is the way. |
| `warp` (`ksp_warp`) | Refused only when the server's warp mode is None | In Subspace mode LMP allows a warp. It takes the player ahead of the others until they catch up. |
| `dev_set_orbit`, `dev_set_position` (the development build's) | Refused unless the server allows cheats | They are cheats. |
| While spectating (watching a craft another player flies): `control`, `attitude`, `autostage`, `ascent`, `execute_node`, `land`, `fly`, `drive`, `dock`, `undock`, `eva`, `part_do`, `part_set`, `science_run`, `science_reset`, `science_transmit`, `sequence_start`, `recover`, `warp` | Refused (answer 3) | Only that craft's pilot flies it. Reading, planning (nodes, the target) and `switch_vessel` to a craft of its own stay allowed. |
| Everything else | As before | |

**The AI and the player are told:**

- `status` (`ksp_status`) has a `multiplayer` part wherever LMP is installed:
  - connected or not, and LMP's state;
  - when connected: the server's time warp and cheats, whether the player is spectating, and a `not_supported` line;
  - nothing changes where LMP is not installed.
- `ksp_flight_save`'s description says what multiplayer allows.
- The panel gets a line when the connection begins and when it ends.

**Not covered yet** (sec. 5 and later work):

- **Spectating** is covered (answer 3, `Multiplayer.cs` 1.1.0): see the last row of the table above. The other way
  round is the plan (sec. 6): the AI flies its own craft, and the player watches it from a second game.
- **The bridge's `switch_vessel`** does not pass the tracking station's Fly button, so LMP's lock check for a craft on
  the pad does not see it. To be checked against LMP's locks.
- **A program's own warp** (`ksp_ascent`, `ksp_execute_node`, `ksp_land`) on a server with no warp: LMP refuses each
  rate change, and the program runs at 1x. A node far ahead then waits in real time. The programs take `warp: false`.
- **The game's own save folder is `LunaMultiplayer` for every server.** So Realtime AI's switch, the flight recorder's
  records and the sandbox bench's marker are all shared by every server played.
- **`recover` and `launch`** with another player's craft on the pad: LMP handles both; to be seen in the trial.

## 4. How it was tried

- `./build.sh check` (2026-12-03): both variants compile.
- `bridge_check.py --offline` 1.23.0: `cs27 markers` 5 of 5. Nothing else changed; its one WARN (the instructions'
  length) was there before.
- Not yet in the game, and not yet with LMP. Without LMP installed, `Multiplayer.Loaded` is false and every
  command is as before; the next swap shows that (status has no `multiplayer`). The trial with LMP is sec. 6.
- **In the game with LMP, 2026-12-03 2:40 PM** (build `20261203142750`, the main game connected to the trial
  server, the playing session's first flight there): **FAIL**. `status` had no `multiplayer` while connected, so
  nothing was refused. The cause: the check found LMP by `AssemblyLoader.LoadedAssembly.name == "LmpClient"`. The
  game sets `name` from the file's name, then `LoadAttribute_KSPAssembly` overwrites it with the `KSPAssembly`
  attribute's name (read in `Assembly-CSharp.dll` with the probe), and LMP's is `"LMP"` (`[assembly:
  KSPAssembly("LMP", 0, 30)]`). Fixed in `Multiplayer.cs` 1.1.1: the file's name (`dllName`) or the assembly's own
  name. Every other name the check reads was checked against LMP's source. Compiled, offline PASS; into the game by
  hot-swap at the playing session's next "clear". The flight went on without quicksave, quickload, pause, slow
  motion, `set_time` or a revert, and with Realtime AI on. **The lesson:** to find a mod, match its file's name or
  its assembly's name, never `LoadedAssembly.name`.
- **The first flight on the server** (the same build, 2:40 PM; save `LunaMultiplayer`, sandbox; Chris asked for a
  rocket to orbit): one flight plan, the stock Kerbal X (3 crew) launched and flown by `ascent` to 80 km with
  `warp` false. Lift-off at UT 3,865; orbiting at MET 278.6 (Ap 79.8 km, Pe 78.5 km, inclination 0.1 deg,
  `dv_left` 3,444 m/s); asparagus staging, stages 7 to 4, as planned. Game time kept pace with real time in every
  wait (72.7 s real to 73.1 s game; 25.0 to 27.2). None of the commands cs27 refuses was used. AI Freeze not tested:
  the plan ran the whole time. The first connect was refused by the server for the game's terrain quality (Default
  against the server's High); the second, after changing it, was accepted.

## 5. Questions for Chris

Form `Mac-1203-ae0a` (2026-12-03 01:26 PM PST):

1. Quicksave in multiplayer: refused (as coded; a saved flight cannot be loaded there), or allowed (a local file in
   `saves/LunaMultiplayer/`, of no use while connected)?
2. Trying it with LMP: install LMP's client (built from your fork) into this game for a test, with the server in
   Docker on this Mac (not listed publicly, no UPnP, a password, on the home network), then remove it? Or a second
   copy of KSP for multiplayer? Or later?
3. Spectating: refuse the AI's flight commands while the player watches another player's craft (a next step)?
4. Put cs27 into the game with the next swap (with the batch 3 fixes)? Without LMP it changes nothing.

**Chris's answers** (form `Mac-1203-ae0a`, 2026-12-03):

| # | Chris | So |
| --- | --- | --- |
| 1 | "A" | Quicksave stays refused in multiplayer. |
| 2 | "A" | LMP's client goes into this game for the trial and is removed after; the server runs in Docker on this Mac. |
| 3 | "Yes" | Coded: `Multiplayer.cs` 1.1.0. |
| 4 | "Yes" | cs27 goes in at the next swap. Not the one just made, `20261203133032`, which is batch 3 only, as Chris chose. |

Then Chris: "Note we would like to have AI fly ship in Multiplayer and connect to the server. The Spectator mode could
work nicely for us to review it from a distance, but I'd like to see if we can get two KSPs connected at the same
time." So the trial has two games on the server. The AI flies its own craft from this game. A second game, the
player's, switches to that craft and watches it as a spectator.

## 6. How it will be tried with LMP

**The server** (running since 2026-12-03 13:33 PST) is the Docker image built from Chris's fork's `Dockerfile_Server`.
It is LMP 0.30.0, as container `lmp-trial`, on UDP 8800, published on this Mac's home-network address so that a
second game can reach it. Its settings were written once with the container cut off from the network, then changed
before its first networked start. **Its folder** (settings, universe, password, logs) moved on 2026-12-03 at 5:21 PM
(Chris, form `Mac-1203-b0f7`, "Yes") from the development session's scratch folder, which a reboot can clear, to a
folder of its own beside the repositories (`lmp-server/`, not a git repository); the container was made again on it, the
same image, port and four folders, and loaded the same universe:

- not listed with LMP's master server (`RegisterWithMasterServer` false);
- no router opening (`Upnp` false);
- no website (`EnableWebsite` false);
- a password, kept in the server's own folder (`lmp-server/passwords.txt`), never in a repository;
- mod control off (`ModControl` false), so the bridge and Telemachus are let in;
- named `aibridge-trial`, at most 4 players;
- a sandbox game, warp mode Subspace, cheats as LMP's default (on).

**Since 2026-12-04, 6:06 PM** the same folder, settings and universe are served by the container `lmp-server`:
LMP 0.30.0 behind `lmp-runner`, on Ubuntu 26.04 LTS, from the LMP fork's `LmpRustRunner/` (change set `lmp-cs07`), its
port on `127.0.0.1` only, as both games are set. `lmp-trial` was stopped after its closing save and kept
([two-games-one-mac](../reference/two-games-one-mac.md)).

At its start the server checks the home network's NAT. That contacts a service outside the home, which learns its
public address; nothing is listed or opened. The address it logs is never copied anywhere.

**The client** is LMP's client from the fork's build (`8550d29a`). It is staged as its release script lays it out:
`GameData/LunaMultiplayer/` (Plugins, Button, Localization, PartSync, Icons, Flags, the version file) and
`GameData/000_Harmony/`, 391 files. It goes into this game at a restart, with cs27's build. Chris quits KSP, the
development session copies both in, and Chris starts KSP.

**The second game** (form `Mac-1203-9487`, answer 1: "A - Are we able to test two KSP running on this Mac for KSP AI
Bridge and Multiplayer?"): a copy of KSP at `~/Projects/SourceCode-Personal/KSP-LMP2`, made 2026-12-03. It has
LMP's client only (identical to the staged one): no AI Bridge, no Telemachus, and none of Chris's saves (the stock
scenarios and training kept). 5.6 GB.

- It runs beside this one on this Mac, started with `open -n` (a second copy of the same app otherwise only brings the
  first one forward) and its own `-logFile`, so the two do not write to the same `Player.log`.
- Both games keep running when not in front (`SIMULATE_IN_BACKGROUND = True` in each `settings.cfg`), each in a
  1280x720 window.
- Each game joins with its own player name (the server refuses a name already connected; both start as "Player").
- The AI Bridge can run in both. The bridge takes the first free port from 5770, and each game writes its own
  `bridge.json` in its own `GameData/AIBridge/PluginData/`. So the copy's bridge would take 5771, and a second MCP
  server with `KSP_DIR` set to the copy would drive it. Telemachus can run in both, each on its own port (`PORT` in
  its `config.xml`: 8085 and 8086). The bridge in the copy: form `Mac-1203-a5ac`, answer 3, "Not yet"; how, when it
  comes: [`reference/two-games-one-mac.md`](../reference/two-games-one-mac.md).

The steps:

1. **Without LMP:** `ksp_status` has no `multiplayer`, and every command is as before (`bridge_check.py` online).
2. **LMP installed, not connected:** `multiplayer` shows `connected` false, and nothing is refused.
3. **Two games connected (warp mode Subspace):** the AI's game flies its own craft by the bridge; the player's
   game switches to it and watches it as a spectator. Both see the other player listed.
4. **The AI's game, connected:**
   - `multiplayer` shows connected, with warp "subspace";
   - `ksp_flight_save` quickload and quicksave are refused, with the message;
   - `ksp_time` pause and slow motion are refused, and so is `ksp_auto_pause` on;
   - a flight plan with a quickload step is refused at its start;
   - AI Freeze does not hold (the `realtime_ai` log says why);
   - `revert_to_launch` of the craft launched works (LMP puts it back), and after a switch it is refused;
   - `set_time` is refused;
   - `ksp_warp` works, ahead of the other players; the watching game sees the craft go ahead in time until it syncs;
   - the AI's game switched to a craft the other game flies: the flight commands refused (spectating).
5. **Warp mode None:** `ksp_warp` is refused, and the revert is refused by the game's own switch.
6. **Disconnected:** the panel's line, and every command allowed again.
7. **After the trial:** LMP's client and `000_Harmony` removed from this game at a restart; the server stopped and
   removed; the second copy of KSP kept or removed, as Chris says.

## 7. After an upstream merge

- `bridge_check.py --offline` counts `cs27` markers in:
  - `BridgeHost.cs` (`Begin`);
  - `SequenceApi.cs` (`Start` and the step runner);
  - `GameApi.cs` (`Status`);
  - `ksp_mcp.py` (`ksp_flight_save`).
- If upstream adds a command that loads a game, pauses, sets the game's speed or its clock, add it to
  `Multiplayer.Refusal`.

## 8. What retires it

Upstream takes a multiplayer check of its own. LMP's patches cannot cover the bridge's paths while the bridge calls
the game's code directly.

## 9. Licences

LunaMultiplayer is under the MIT licence. The bridge copies none of its code: it only names LMP's types and members,
to read them by reflection. Any licence notes go in the private sessions repository (style guide sec. 2 item 6).

## History

| Date | Change |
| --- | --- |
| 2026-12-05 | The clock-jump and sync lines once in the panel, not twice (`Multiplayer.cs` 1.7.3): written to the flight log, which the panel shows as the game's news, and as a panel note too; the note now kept out of the panel. Found with cs34's doubled "transfer done" (Player2, flight 008). Not installed. |
| 2026-12-05 | F41 coded (Chris: "put a higher priority on bugs that you created"): a warp's last frames no longer counted as LMP clock jumps; the behind-in-time advice corrected from LMP's code (`Multiplayer.cs` 1.7.1); not installed. |
| 2026-12-05 | Sec. 2's dock row corrected (the docking player's clock jumps only when the other craft has a pilot ahead), from LMP's code read for [lmp-time-and-subspaces](../reference/lmp-time-and-subspaces.md). |
| 2026-12-04 | Sec. 6: the server now runs under `lmp-runner` (container `lmp-server`, the LMP fork's `lmp-cs07`); `lmp-trial` stopped and kept. |
| 2026-12-04 | LMP #380, the station step 3 disconnect: the crash was in the static `VesselCouple.ProcessCouple(VesselCoupleMsgData)`, which PR #660 leaves unguarded; and a second bug behind it: the docking game never sends the joined craft. Our fix in Chris's LMP fork keeps LMP's rule (whoever flies the craft docked to keeps it, the docker watches), guards both entry points and sends the joined craft from `CoupleComplete`; PR #660's forced locks left out; uncommitted, built (0 errors, only `LmpClient.dll` changes), not yet in the games: [`reference/lmp-coupling-disconnect.md`](../reference/lmp-coupling-disconnect.md) (Chris, form `Mac-1203-db49`, answers 2 and 3). The other game undocked its module and is landing it, building the station alone meanwhile (Chris, through 8c); universe copy `lmp-server/backups/universe-20261204-0626-before-module-undock` (43 parts, crew 4). |
| 2026-12-03 | Station step 3, the first dock between the two games (about 10:28 PM): the other game's module docked to the core, and the server joined them (Station Core, 43 parts, crew Jeb, Bill, Bob, Valentina; copy `lmp-server/backups/universe-20261203-2230-joined-station-43-parts`). **The main game was disconnected:** it flew the core (the dominant craft, its Control lock), and LMP's `VesselCouple.ProcessCoupleInternal` calls `DoVesselChecks`, which refuses a craft the player controls, before it sets `_dominantVessel`; `AfterCouplingEvent` then called `_dominantVessel.MakeActive()` on null (`NullReferenceException`), and LMP disconnects on a message's error. The other game got the station's locks (not spectating). LMP's own bug: issue #380 (open since 2020), open pull request #660 fixes it. Not the bridge's. |
| 2026-12-03 | Station step 2 (the playing session, about 10:00 PM): the crew pod docked to the core under LMP (`ksp_dock` from 481 m, 128 s), the core kept as the dominant craft; world firsts Rendezvous, Docking, StationConstruction; no exception seen. Universe copy before the other game's dock: `lmp-server/backups/universe-20261203-2202-crew-docked-before-module` (Station Core 26 parts; the spent stage deorbited; subspace 11 the furthest ahead). |
| 2026-12-03 | Station flight (the playing session, about 9:30 PM, build `20261203195841`): on the pad, `quicksave` and `pause` refused with their reasons, PASS; cs30's `rename` sent through LMP (the server's universe has the core as `type = Station`). Universe copy before the first dock: `lmp-server/backups/universe-20261203-2135-core-in-orbit-before-crew-dock`. |
| 2026-12-03 | `Multiplayer.cs` 1.4.0: the bridge's part button presses relayed as LMP's click hook relays them (Chris, form `Mac-1203-7a3b`, answer 2); `rename_vessel` (cs30) refused while spectating; 15 markers. |
| 2026-12-03 | Sec. 2: LMP's mod support reviewed (Chris): the same parts in every game, what is synced and how, the bridge's part buttons relayed only through fields. |
| 2026-12-03 | Sec. 2: what a dock does under LMP (the dominant craft kept, the other removed, the docking player left watching; the second game's session) and LMP's one roster of kerbals, locked to the launching player (before the space station). |
| 2026-12-03 | The server's folder moved out of the scratch folder to `lmp-server/`, the container made again on it (Chris, form `Mac-1203-b0f7`: "Yes you can move forward with the move"); sec. 6. |
| 2026-12-03 | After the first two-player flights (Chris: document the rebuild, "code a bit more around this"; "code the sync button"): `Multiplayer.cs` 1.3.0 (`ksp_multiplayer` status and sync, the clock's jumps, letting go when spectating begins), the same craft rebuilt carries on (`Autopilot.cs`, `DockProgram.cs`, `EvaControl.cs`), `Registry.cs`; 14 markers, `bridge_check.py` 1.23.3; compiles, offline PASS 27, WARN 1. From the log review and both AIs' reports (sec. 4). Not in the approved swap; asked on form `Mac-1203-f9f9` (with the restart). |
| 2026-12-03 | Realtime AI on by itself while connected (Chris, after the first two-player flight); `Multiplayer.cs` 1.2.0, `RealtimeAi.cs` 1.7.0, `BridgeHost.cs` 1 marker more (6 in all), `bridge_check.py` 1.23.2; compiles, offline PASS 27, WARN 1. Not in the approved swap (forms `Mac-1203-1d39`, `Mac-1203-1584`: 1.1.1 and F23); kept apart as a patch until Chris says. |
| 2026-12-03 | Form `Mac-1203-b897`: the second game gets the AI Bridge (build `20261203144329`, with `Multiplayer.cs` 1.1.1, so the check works there first), Telemachus on 8086, and a Claude session of its own (`ksp-lmp2-pilot`); the main game's swap waits for Chris's answer on the playing session's form `Mac-1203-e2b4`. |
| 2026-12-03 | First flight connected to the trial server (the playing session): LMP not seen (`LoadedAssembly.name` is "LMP", from its `KSPAssembly` attribute); `Multiplayer.cs` 1.1.1 fixes the match; compiled; into the game at the next "clear" (sec. 4). |
| 2026-12-03 | Form `Mac-1203-a5ac` (replaces `Mac-1203-9167`): 1 "Yes", 2 "Yes", 3 "Not yet" with a request for how to run two games on the server (`reference/two-games-one-mac.md`, written). The playing session's "clear" (the game already closed, the save safe). At 2:27 PM, with KSP stopped: bridge build `20261203142750` (cs27), LMP's client (392 files) and Telemachus's read-only build (3 files changed) installed in the main game; Chris starts the games. |
| 2026-12-03 | Form `Mac-1203-9487` answer 1, "A": the second game a copy on this Mac (`KSP-LMP2`, LMP only), made; two games on this Mac checked (ports, logs, running in the background); question 2 (the restart) asked again with the bridge in the copy on form `Mac-1203-9167`. |
| 2026-12-03 | Form `Mac-1203-ae0a` answered (quicksave refused; the trial in this game; spectating refused; at the next swap). Spectating coded (`Multiplayer.cs` 1.1.0). Chris: two games on the server, the AI flying and the player watching; the trial server started (`lmp-trial`, not listed, no UPnP, a password) and LMP's client staged; where the second game runs asked on form `Mac-1203-9487`. |
| 2026-12-03 | Written and coded (Chris: "Let us document the CS for Luna and multiplay, and have a check for this mod and can stop those events that are not supported. ksp_flight_save"); LMP read in Chris's fork at `8550d29a`; questions on form `Mac-1203-ae0a`. |
