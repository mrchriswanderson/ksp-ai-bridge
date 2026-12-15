# Multiplayer

Playing on a [LunaMultiplayer](https://github.com/LunaMultiplayer/LunaMultiplayer) (LMP; use this project's version: [its releases](https://github.com/mrchriswanderson/LunaMultiplayer/releases), [installing it](https://github.com/mrchriswanderson/LunaMultiplayer/wiki/Installing-this-fork)) server, in one universe shared with other players, human or AI. The tool is `ksp_multiplayer`; `ksp_status` shows the server and the other players.

## Why it matters in the game

KSP is a game for one player. The KSP wiki says so in its first line on the subject: "Currently an officially supported multiplayer mode is not available" ([Multiplayer](https://wiki.kerbalspaceprogram.com/wiki/Multiplayer)). LunaMultiplayer is a mod that adds it: each game joins a server, and every player's craft fly in one universe that the server keeps. Its own wiki warns that "KSP was designed for single player", so some things work differently ([Limitations](https://github.com/LunaMultiplayer/LunaMultiplayer/wiki/Limitations)).

The biggest difference is time. Alone, a player warps whenever they like. On a server one player's warp cannot carry everyone along, so each player gets a time of their own. Two players can then see the same station at two different moments, and what one of them changed has not yet happened for the other.

For an AI this changes the rules it flies by. There is no quickload and no pause: a mistake stays, and the game runs on while the AI thinks. A craft another player changed may still look old in this game, and flying it would send the old copy back to the server. A docking or a refuelling with another player needs both games at one time. So the AI has to know who is online, where each player is in time, what the server allows, and what the bridge refuses there.

## How LunaMultiplayer works it out

These are LunaMultiplayer's rules, from its wiki, and the ones this project's LunaMultiplayer fork adds (its [About this fork](https://github.com/mrchriswanderson/LunaMultiplayer/wiki/About-this-fork) page lists the fork's server settings).

### Time: each player has their own

"Once you warp, you create your own subspace": from then on a player's time is the server's time plus how far that player's subspace is ahead ([Timewarp](https://github.com/LunaMultiplayer/LunaMultiplayer/wiki/Timewarp)). A time warp takes a player ahead of the others. LMP's Sync button brings a player forward to another player's time ([How to play](https://github.com/LunaMultiplayer/LunaMultiplayer/wiki/How-to-play-with-LMP)); nothing brings a player back.

While you are behind a player, their changes to craft (new parts, docks, undocks, resources) reach you only once your clock passes theirs, and waiting never does that: the gap stays until a sync, a time warp or rejoining the server. Removals and positions reach you at once, so a craft they docked can vanish while the craft it docked to still looks as before.

**Never fly, switch to, dock to or transfer on a craft another player changed while you are behind**: taking control drops the changes held back for it and sends your old copy to the server, which then replaces theirs everywhere (read in LMP's code, and seen twice on 2026-12-05: a de-orbited stage put back in orbit, and a station's orbit from before a dock). So a rendezvous, a boarding or a docking with them, and any work at a shared station, needs the same time first.

While you are ahead, another player's craft in a stable orbit (or escaping) is shown where it will be at your time, but one in the air or on a suborbital path stays where it was last seen. In LMP's words, "we cannot predict where a vessel will be in the future" ([Timewarp](https://github.com/LunaMultiplayer/LunaMultiplayer/wiki/Timewarp)).

### Keeping time together (servers of this project's LunaMultiplayer fork)

Where the server's operator has set the master (the server's own headless KSP, `MasterPlayerName` in `WarpSettings.xml`), time is kept tight with or without the AI Bridge in a game:

- **The games behind catch up (forced sync).** Whenever a game is ahead, every game behind it is moved forward to the newest time by LunaMultiplayer itself, at its next safe moment: at the Space Center, the editors, the Tracking Station, landed and still, or in a stable orbit with nothing firing and no craft closing in. Never on a suborbital path, in the air, with an engine or RCS firing, or with a periapsis in the atmosphere.
- **The time keeper's warp.** The operator can move the whole universe forward: `/warp <seconds> [reason]` or `/warp ut <UT> [reason]` (a launch window) at the server's console. The master warps there from its Space Center; the others catch up.
- **No-warp windows.** A player types `/stay <minutes> [reason]` in LunaMultiplayer's chat (`/stay open [reason]` for until ended, `/stay off` to end it). While any window is open nobody warps, its owner included: the game's warp keys and buttons and every bridge warp are refused, with the window's owner and reason on the screen. Other games are still moved forward to the newest time; the owner is not, until its window ends. Windows have no time limit and stay when their owner leaves; the console lists and ends them (`/stay`, `/stay off <player|all>`).
- **One warp at a time.** While one player warps, no other player can start a warp; it ends, the others catch up, then the next may warp.
- **The server's hold.** After an incident the operator can put every game on hold (`/hold <reason>` at its console); only the console lifts it (`/hold off`).
- **Respawns.** A kerbal lost on a terminated craft is Missing in every game and comes back, in every game, within about 10 s of the game's respawn time (the difficulty preset's: 2 hours of game time on Normal), with no scene change needed.
- A server of this fork's LunaMultiplayer can set its own respawn rule for every game (`GameplaySettings.xml`, `CrewRespawnSeconds`: empty for the difficulty's, -1 for none, a lost kerbal is dead; 0 back at once; N back N seconds of game time after the loss). The server then keeps each lost kerbal's return time, returns the kerbal itself when the universe's time passes it (with no game online too), and refuses a game that brings one back early. <!-- r4 -->

### When a game cannot keep up

LMP has no physics of its own on the server: each game runs its own. When a game "is struggling to keep the physics clock at 30fps" (LMP's clock shows yellow), its clock falls behind the server's, and LMP sets it forward. LMP's wiki adds: "During that synchronization the throttle is reset", and the craft jumps ([Troubleshooting](https://github.com/LunaMultiplayer/LunaMultiplayer/wiki/Troubleshooting)).

- **When.** When this game falls more than a few seconds behind the server, LMP sets its clock forward, with the craft off its physics for a moment. This happens at the Space Center too, not only in flight.
- **What a jump does to the craft.** A craft above the air (on a suborbital path or in orbit) is moved along its orbit to the new time and held on rails for about 10 frames, so a burn loses its thrust for a moment; one in the air or on the ground is not moved. LMP's own wiki says the throttle is reset at such a jump; LMP's code does not touch it (not yet checked in a flight).
- **Fewer jumps.** They come when the game cannot keep its physics up with real time: a craft of many parts, a heavy graphics load, or a hard part of a flight such as re-entry. The game's Settings, General, "Max Physics Delta-Time per Frame" (up to 0.12) lets game time keep up longer; fewer parts and lighter graphics help most.

### Who sends a craft: locks

LMP decides with locks which game speaks for each craft ([Lock system](https://github.com/LunaMultiplayer/LunaMultiplayer/wiki/Lock-system)). The control lock belongs to the player flying the craft. A craft nobody flies is sent by a game near it: the update lock goes to a game "in the LOAD distance of a vessel (20km or less by default)". Each game draws the other players' craft from their updates, replayed a little later so that they move smoothly ([Interpolation](https://github.com/LunaMultiplayer/LunaMultiplayer/wiki/Interpolation)).

### What LunaMultiplayer cannot do

From LMP's [Limitations](https://github.com/LunaMultiplayer/LunaMultiplayer/wiki/Limitations):

- **No pause:** "You can't pause an online game."
- **No quickload:** loading a save goes back in time, and every player's time must stay in step.
- **Revert is different:** "On LMP we cannot go back in time as that would create time paradoxes". A revert removes the craft from the server and launches it again, and only for the craft you launched, not after a switch or while spectating.
- **No tourist or rescue contracts** in a career on a server.
- **Ground experiments** (Breaking Ground's deployed science) are not kept in step: they vanish after a while, and the other players never see them.

### Parts and mods

LMP sends no parts. Every game on the server needs the same part files, including the bridge's own part (the AIB-1 Onboard AI Computer, `GameData/AIBridge/Parts`), or the craft that carry them cannot load in the other games. The server's mod control can check this for you; with it off, keep the games' `GameData` folders the same by hand ([Mod file](https://github.com/LunaMultiplayer/LunaMultiplayer/wiki/Mod-file)).

With mod control on, a craft with a part missing from the server's list of allowed parts (`Config/LMPModControl.xml`, `AllowedParts`) is sent back to the space centre at launch, with a list of the parts. Add the bridge's part there as `aiBridgeComputer` (this fork's test server has it since 2026-12-04), and restart the server.

With mod control on or off, the server lets a craft have at most `MaxVesselParts` parts at launch (200 by default; exactly 200 passes). A bigger craft is refused at launch with a message, and the game goes back to the space centre. Only launches are checked: a station can grow past the limit by docking.

A part's state reaches the other players only for the part modules LMP has a file for (`GameData/LunaMultiPlayer/PartSync/`, [Parts synchronization](https://github.com/LunaMultiplayer/LunaMultiplayer/wiki/Parts-syncronization)). There is none for fairings, so a fairing's Deploy reaches the others only when the whole craft is next sent.

## What the bridge tells the AI

With LMP installed and the game connected to a server, the AI flies in the shared universe beside the other players. Some commands are refused there, because LMP cannot do what they need; each refusal starts "Not supported in multiplayer (LunaMultiplayer, connected to a server)" and says what to do instead. Without LMP, or with LMP installed but not connected, nothing changes. Upstream's build has none of this.

### In `ksp_status`

`ksp_status` has a `multiplayer` part wherever LMP is installed: whether the game is connected, the server's time warp mode and cheats, whether the player is spectating (watching a craft another player flies), and what is not supported. The AI Bridge panel gets a line when the connection begins and when it ends.

Connected, `ksp_status` gives it short: a `summary` line (the server, the other players online and their craft, whether this game is in step in time, the clock jumps) and only what needs acting on: chat waiting, a forced sync, the server's hold, a warp request, spectating. `ksp_status all=true` and `ksp_multiplayer status` give the whole part: the server's time warp mode and cheats, each player's place in time, and what is not supported. <!-- r4 -->

When connected, its first line (`note`) says so plainly: "MULTIPLAYER: this game is connected to the LunaMultiplayer server ... and shares one universe with N other players online", naming each player and the craft they fly. Beside it:

- `server`: its name (from this game's list of servers), never its address, LMP's version (a game joins only a server of its own version), the game mode and difficulty, the safety bubble around the space centre, the most parts a craft may have at launch (`max_parts_per_craft`), and whether mod control is on.
- `server` also gives the fork's release in this game (`lmp_release`, such as `0.30.0r4-pre`) and the server's build (`server_build`), with `version_warning` when this game's release or build is not the server's (also in `ksp_status`'s summary: tell the player, who installs the server's release). <!-- r4 -->
- `players_online`: each player, the craft they fly and what they are doing; yours is marked.
- `server_chat_waiting`: lines in the server's chat not yet given to the AI.

`ksp_multiplayer` `status` gives the same.

### Time, in `ksp_multiplayer`

- `status` (the default): every other player's place in time (`ahead_s`, how far ahead of you; negative behind), `behind_by_s` when someone is ahead, and the clock jumps LMP made in this game. Just after a join, while LMP is still placing the game in time, it gives `subspace` `joining` instead (no gap yet).
- The clock jumps are in `clock_jumps`. The few seconds LMP moves the clock forward just after a scene load (a launch, a recovery, a join: the game's clock stands still while it loads, the server's runs on) are counted apart, in `clock_catch_ups_after_load`, and are not flight events. <!-- r4 -->
- `sync`: your clock jumps ahead to a player's time (`player`; the one furthest ahead when left out), as LMP's Sync button does. Forward only: a player behind you syncs to you. Agree a sync with the other player first. Refused while spectating, while the game is still joining, in the air, on a suborbital path or an orbit that dips into the atmosphere, with the throttle open, or while an autopilot program or flight plan runs.
- `forced_sync` (a server with a master) says whether a move forward waits and why; a move of a minute or more reaches the AI as an event.
- `warp_request` shows the time keeper's warp.
- `stay`: a no-warp window (`minutes`, or `open`, and a `reason`; `off: true` ends this game's window), as `/stay` in the chat does.
- A game that joined as a spectator can neither open nor end a no-warp window: the bridge refuses it, as the server would. <!-- r4 -->
- `warp_gate` gives the windows, the player warping and why no warp may start now.
- The bridge reads `warp_gate` from LMP's own copy of the gate (the one LMP's warp keys obey) every quarter second and at each call, so it says "open" within a moment of LMP's "Warp gate open" (it used to read the server's record every 5 s, and lagged it by about 4 s). To wait for it: `ksp_wait` with `until` `{"warp_gate_open": true}` (also a flight plan's step), which ends once this game may warp: no hold, no window, no other player warping. <!-- r4 -->
- **Clock jumps** reach the AI as flight events (the first jump, every jump of 30 s or more, then a summary at most once a minute), and the panel too.
- **Lost kerbals:** `ksp_crew` lists each lost kerbal with the time it is back (`back_at_utc`, while no one warps), `ksp_status` gives the server's respawn rule, and `ksp_launch` refuses a lost kerbal with its return time. <!-- r4 -->

### Parts, locks, roles and the crew

- `ksp_multiplayer` `parts`: before the launch, with LMP's own methods on the list the server sent: whether mod control is on and, with it on, the parts named (`parts`: names or titles) or else the craft in the editor or the craft flown, with its resources: `refused_parts`, `refused_resources`, `unknown_parts`, `ok`. It also shows the part limit and the craft's count. Adding a part to the server's list is the server operator's job, not the bridge's.
- `ksp_multiplayer` `locks` (a server of this project's LunaMultiplayer fork): who holds which lock, by craft name and player: Control (flying it), Update and UnloadedUpdate (sending its position), and the others.
- `connect` and `rejoin` take `role`: `full` (the default) or `spectator`, who watches and changes nothing (a server of this project's fork that allows spectators). A role change is a rejoin.
- `ksp_crew` `check` (a server of this project's fork): every kerbal's status in this game beside the server's record of it, the ones that differ first. Run it after a join, a recovery or a lost craft.

The bridge's pre-flight check (`ksp_build`, `ksp_craft`, `ksp_launch`) stops for a refused part or resource, and for a craft over the part limit.

A craft with a part that does not touch the part it is attached to (more than 5 cm off it) is never launched while connected: the bridge's pre-flight check refuses it before anything is sent to the server, and a launch with `allow_gap` is refused outright. The game would join such a part across the gap as if by an invisible stiff arm. <!-- r4 -->

### Joining and leaving the server

*Since build `20261205134614` (2026-12-05).* LMP's own window, where the player clicks Connect, is drawn in a way the AI cannot press. `ksp_multiplayer` does what its Connect and Disconnect buttons do, with the server the player saved in that window:

- **`servers`** (anywhere): the servers saved in LMP's window, by name, the selected one marked, and LMP's own status line while not running.
- `servers` also lists `offered`: servers the host has made available that are not saved yet. <!-- r4 -->
- **`connect`** (the main menu only): joins one (`server`: its name; it may be left out only when there is just one server to choose). The reply comes once the Space Center has loaded, up to about 3 minutes the first time after the game starts (a join longer than one call goes on in the game, and the tool follows it with `servers`), or gives LMP's reason (a wrong password, a name already in use, parts the server refuses, or, on a server that needs the master, "the master is not online; try again shortly").
- An offered server is saved in LMP's window first, so a new server needs no game restart. <!-- r4 -->
- **`disconnect`** (the Space Center or the tracking station): leaves, back to the main menu (at the main menu while still joining: a cancel, but not while LMP patches part modules, which a cancel does not stop).
- In a game that joins by itself (`status` `auto_join`, the master's game), `disconnect` also pauses that until a `connect` or a game restart: `auto_join` reads "paused (left by hand): ...". <!-- r4 -->
- **`rejoin`** (the Space Center or the tracking station): leaves and joins the same server again: what to do after a revert, so the game loads the server's copy of every craft.

And around them:

- **The player saves the server first**, in LMP's window: its name, address, port and password, and accepts LMP's disclaimer once. The AI never sees or sets any of them: replies name the server only, and `ksp_debug log` shows the game's log lines with any address taken out.
- **Servers offered by the host.** A host that runs the game for an AI (a test fleet, a container) can offer servers without touching LMP's settings or restarting the game: a file `GameData/AIBridge/PluginData/mp_servers.json`, a list of `{"name", "address", "port", "password"}`, read at each `servers` and `connect`. `connect` with an offered name adds it to LMP's saved list (and LMP's settings file), or brings a saved entry of the same name up to date (a server made again with a new password), then joins. LMP itself reads its saved list only when the game starts, so without this a new server meant a restart. The file holds passwords: keep it private (mode 600, never in a repository); only the names are ever shown. <!-- r4 -->
- **On a Mac, a server on another computer needs the game's Local Network permission.** Since macOS 15, an app may send to addresses on the home network only once allowed in System Settings → Privacy & Security → Local Network. Until then the game's packets are dropped without an error, so `connect` ends with LMP's "Failed to establish connection - no response from remote host" after about 9 s, while a server on the same Mac works. Turn KSP on there (each game copy if listed separately) and start the game again.
- **Not from a flight or the VAB/SPH**: there LMP would leave the game running with no server. `ksp_goto` `space_center` first.
- **Only when the player asks.** Joining puts the game among the other players; the AI joins, leaves or rejoins when the player asks, or rejoins after a revert in a flight the player approved.
- Going to the main menu (`ksp_goto` `main_menu`) also leaves the server, as LMP does for a player.
- While not connected, `status` gives `connection` (disconnected, connecting, syncing, running) and the saved servers' names.
- At the main menu, between leaving and joining again, `ksp_craft` `list` still works: it reads the craft files of the save last loaded (after a server, LMP's save `LunaMultiplayer`) from disk, read only, and names that save in `save`. Loading or launching a craft needs the game joined again. <!-- r4 -->

### Talking to the other players

LMP has one chat for the whole server: every player sees every line. It has no private messages and no channels.

- `ksp_multiplayer` `chat`: the last lines (`last`, 20 by default, at most 100) since this game joined the server or the bridge was loaded, each with who wrote it and when; your own are marked. LMP sends no history from before the game joined.
- `ksp_multiplayer` `say` with `text`: one line to every player (`to` `all`, the default), or to the server's console only (`to` `server`). One line every 2 seconds at most, 300 characters; the panel shows it.
- A new line from another player reaches the AI once, as `server_chat` at the end of any tool's result, and ends a `ksp_wait` ("a player wrote in the server chat"), as a message from the panel does.
- The server's operator writes to every player with `/say` at the server's console; it arrives the same way.

### What is refused, and what is different

| What | In multiplayer |
| --- | --- |
| `ksp_flight_save` quickload and quicksave | Refused: one universe for every player, and LMP has no quickload. Fly with care. |
| `ksp_saves` load and new, `ksp_start_game` with a save | Refused: the server's universe is the game. Leave the server first, from LMP's own window. |
| `ksp_flight_save` revert | As LMP's menu allows: only the craft launched in this flight, before a switch, and not while spectating. LMP removes the craft on the server and launches it again (there is no going back in time). After a revert to the editor, the game can hold an old copy of another craft in place of the server's (seen 2026-12-04 with a station: KSP's revert brings back the game as it was saved at the launch, and LMP does not replace craft it believes it already has; a fix is proposed for LMP). Before meeting a craft after a revert, compare its part count with the other game's, or leave to the main menu and join the server again. |
| `ksp_time` pause or slow motion, `ksp_auto_pause` on, `set_time` | Refused: LMP keeps every player's clock to the server's. |
| AI Freeze (the game held while the AI thinks) | Never holds. **Realtime AI is switched on by itself** when the game joins a server, and switching it off is refused: the game runs on while the AI thinks, so set the stopping points first (`ksp_flight_plan` with `until` and `abort_if`, see [Realtime AI and AI Freeze](Realtime-AI-and-AI-Freeze.md)). |
| `ksp_warp` | Allowed when the server's warp mode is Subspace (it takes you ahead of the others); refused when it is None. A program's own warp (`ksp_ascent`, `ksp_execute_node`, `ksp_land`) runs at 1x on a server with no warp. On a server with the warp gate (above, Keeping time together), refused while a no-warp window is open, under the server's hold, or while another player warps, with the reason. A stop (`rate=0`) is never refused. A warp with an end of its own (`to`, `seconds`, `ut`, or a `rate` with `ut` or `seconds`) that a pause of the warp stops (the server's checkpoint during a long warp, or a player's pause) goes on by itself once the pause is over, as a program's warp does; the reply's `paused` says so. <!-- r4 --> |
| Under the server's hold | The server's operator can put every game on hold (`/hold <reason>` at its console) after an incident. While it is on, the bridge refuses scene changes, launches, recoveries, crew changes, warps (stopping one still works), joining, terminate and recover, and `ksp_multiplayer sync`; flying, docking, reading, planning and chat still work, so a kerbal in trouble can still be helped. With the warp gate, LunaMultiplayer itself also refuses every warp, the game's own keys included, and moves nobody forward. Only the console lifts it (`/hold off`). |
| While spectating | Every command that flies (`ksp_control`, `ksp_attitude`, the autopilots, `ksp_dock`, `ksp_eva`, `ksp_part_action`, the science runs, `ksp_flight_plan`, recover, warp) is refused: only that craft's pilot flies it. Reading, planning and switching to a craft of your own are allowed. A hold or program already running lets go when spectating begins. |
| The same craft rebuilt | LMP rebuilds a craft as a new object when another player boards it or changes it. The autopilot carries on (a program that keeps the old craft's parts stops and says so). |
| The development build's `dev_set_orbit`, `dev_set_position` | Refused unless the server allows cheats. |
| Deployed ground experiments (Breaking Ground) | LMP does not keep them in step: they vanish after a while, and the other players never see them. |
| A career on a server | LMP switches off tourist and rescue contracts. |

### Tried in the game

- **Joining** was first used on 2026-12-05, right after the install: both games joined with `connect` in about 9 s each, by the name "Local", with no address or password in any reply. Just after that join, `status` counted one clock jump: LMP setting the clock to the server's time, not a jump in play. `disconnect` was first used the same afternoon (the second game left at 1:58 PM). `rejoin` was first used at 4:39 PM, by the main game after another player's dock at the station: about 25 s from leaving to being back in step, and the game then held the server's copy of every craft, with the server's craft ids (that rejoin counted as one clock jump too).
- **A Mac and a server on another computer** (2026-12-05, the first joins to a server on another computer on the same home network): the server received a probe sent from a terminal, never the game's Connect. With KSP allowed and the game started again, both games connected at once (10:57 and 10:59 PM).
- **Clock jumps at the Space Center:** on 2026-12-05 a game idle there took two steps of about 3.7 s while the other game flew.

## Using it

### Meeting another player's craft

- **Come to the same time first** (`ksp_multiplayer` `sync`, agreed with the other player).
- **Leave the space centre's safety bubble** before expecting the other players to see your craft: inside it they don't.
- **One game at a time near a craft nobody flies.** The first game to load such a craft (within about 20 km) sends its position and parts for everyone, until the craft is unloaded there (about 22.5 km) or that player leaves the flight; the others see it as that game has it. Near a shared station, keep the other games away while one works there; a game holding a wrong copy of the station would send that copy.
- **Another player's craft is drawn a little late**: by your ping and theirs, at least 0.25 s (games on one computer: 0.25 s). Close in, aim with that in mind.
- **Before a dock between games**, the server's operator can check the craft on the server (`/vessel info <name>` at the server's console: its parts, its situation, who holds its lock), against what `ksp_vessels` shows in each game.
- **At a dock the game keeps one craft.** It keeps the craft of the higher type (in the game's order, highest first: base, station, plane, ship, lander, rover, relay, probe, debris), then the heavier; under LMP the other craft is removed and its player is left watching the joined craft. To build a station that keeps its name, make its core a station before anything docks to it: `ksp_vessels` `rename` with `type` `station` (and `new_name` if wanted), flown by the player whose station it is. Under LMP only the craft you fly can be renamed; the other players see the new name and type within seconds.
- **Nobody flies the target craft while another player docks to it.** In the LMP build used in the first dock between two games (2026-12-03), the player flying the craft that was docked to was disconnected from the server at the moment of the dock (LMP's own bug: its [issue #380](https://github.com/LunaMultiplayer/LunaMultiplayer/issues/380), with an open fix, [pull request #660](https://github.com/LunaMultiplayer/LunaMultiplayer/pull/660)). The server still joined the two craft, and the docking player got the joined craft's controls once the other had dropped. Until LMP has the fix, whoever is not docking leaves the target craft first (to the Space Center or the tracking station) and comes back to it after the dock. This project's LunaMultiplayer fork lists docking to a vessel another player flies among its changes ([About this fork](https://github.com/mrchriswanderson/LunaMultiplayer/wiki/About-this-fork)); leaving the target craft is the safe way with either.
- **If a game was disconnected:** it shows `connected` false in `ksp_status`; nothing done in it reaches the server, so change nothing there, and rejoin from the main menu, which loads the server's universe.
- **The Klaw** (Advanced Grabbing Unit) holds on to a craft with no docking port: `ksp_dock` `dock` with `my_port` "klaw", or by itself when the craft has a Klaw and no free pair of ports fits; `target_part` says which part to grab. `ksp_dock` `undock` with `port` "klaw" lets go.
- **Boarding across games works.** Keep both craft idle (no program, no hold, no warp) and at one time; read `ksp_status` before the next command, since the boarded craft is rebuilt.
- **A part's button pressed by the AI** (`ksp_part_action`, the Klaw's release) reaches the other players as a click does, for the part modules LMP keeps in step.

### Refueling at a station

Fuel moves only within one craft, so the tanker or the visitor docks first; then the player who flies the joined craft moves it with `ksp_resources` (or the tanks' In/Out buttons). On a server:

- **The crossfeed rule is the server's** (`ObeyCrossfeedRules`); this fork's test server has it off, so any two tanks of the joined craft can trade.
- **The other games at your time see the new amounts within a few seconds**: LMP sends the flown craft's resources every 2.5 s, and the server keeps at most one update per craft every 2.5 s, so stay docked about 6 s after the transfer ends. A game behind yours in time sees them only once its clock passes that moment (see [Time: each player has their own](#time-each-player-has-their-own)).
- A transfer is refused while spectating.

See [Refueling](Refueling.md) for the tool, the game's rules and a tanker's design.

### Time and warps

- **Ask for a no-warp window** before a precise moment another player's warp would spoil (a docking, a landing, a burn): `ksp_multiplayer` `stay`, and end it when done.
- **A warp refused by the gate:** wait, or ask the window's owner.
- **The game runs on while the AI thinks:** set the stopping points before a burn ([Realtime AI and AI Freeze](Realtime-AI-and-AI-Freeze.md)).
- **Answer in the chat when asked**, or when it matters to the others (a sync, a dock, the station clear); don't chat back and forth for nothing.

## What it leaves out

Not tried yet:

- The server, players online, the chat and the parts check: in both games since 2026-12-04 (the part limit since 2026-12-05), not yet tried.
- The Klaw: in the build, not yet used.
- `rename`: tried in a single-player flight, not yet on a server.
- The part button relay: used once (a station's solar panels extended), without checking the other game.
- The throttle at a clock jump: LMP's wiki says it is reset, LMP's code does not touch it; not yet checked in a flight.

## See also

- LunaMultiplayer's wiki: [Limitations](https://github.com/LunaMultiplayer/LunaMultiplayer/wiki/Limitations), [Timewarp](https://github.com/LunaMultiplayer/LunaMultiplayer/wiki/Timewarp), [Lock system](https://github.com/LunaMultiplayer/LunaMultiplayer/wiki/Lock-system), [Mod file](https://github.com/LunaMultiplayer/LunaMultiplayer/wiki/Mod-file), [Troubleshooting](https://github.com/LunaMultiplayer/LunaMultiplayer/wiki/Troubleshooting). This project's LunaMultiplayer fork: [About this fork](https://github.com/mrchriswanderson/LunaMultiplayer/wiki/About-this-fork). On the KSP wiki: [Multiplayer](https://wiki.kerbalspaceprogram.com/wiki/Multiplayer).
- [Realtime AI and AI Freeze](Realtime-AI-and-AI-Freeze.md): why the game is never held on a server.
- [Refueling](Refueling.md): moving fuel between docked craft.
- [Playing a career](Playing-a-career.md): a career, alone or shared.
