# Multiplayer

With [LunaMultiplayer](https://github.com/LunaMultiplayer/LunaMultiplayer) (LMP) installed and the game connected to a server, the AI flies in the shared universe beside the other players, human or AI. Some commands are refused there, because LMP cannot do what they need; each refusal starts "Not supported in multiplayer (LunaMultiplayer, connected to a server)" and says what to do instead. Without LMP, or with LMP installed but not connected, nothing changes. Upstream's build has none of this.

## What the AI is told

`ksp_status` has a `multiplayer` part wherever LMP is installed: whether the game is connected, the server's time warp mode and cheats, whether the player is spectating (watching a craft another player flies), and what is not supported. The AI Bridge panel gets a line when the connection begins and when it ends.

## Time: each player has their own

Each player lives in a subspace, a time of their own: a time warp takes a player ahead of the others. While you are behind a player, their craft and their changes reach you only when your clock gets there, so a rendezvous, a boarding or a docking with them needs the same time first. While you are ahead, another player's craft in a stable orbit (or escaping) is shown where it will be at your time, but one in the air or on a suborbital path stays where it was last seen: LMP cannot tell where it will be.

`ksp_multiplayer`:

* `status` (the default): every other player's place in time (`ahead_s`, how far ahead of you; negative behind), `behind_by_s` when someone is ahead, and the clock jumps LMP made in this game.
* `sync`: your clock jumps ahead to a player's time (`player`; the one furthest ahead when left out), as LMP's Sync button does. Forward only: a player behind you syncs to you. Agree a sync with the other player first. Refused while spectating, in the air, on a suborbital path or an orbit that dips into the atmosphere, with the throttle open, or while an autopilot program or flight plan runs.

When this game falls more than a few seconds behind the server (a low frame rate), LMP sets its clock forward, with the craft off its physics for a moment. The AI is told as a flight event (the first jump, every jump of 30 s or more, then a summary at most once a minute), and so is the panel.

* **What a jump does to the craft.** A craft above the air (on a suborbital path or in orbit) is moved along its orbit to the new time and held on rails for about 10 frames, so a burn loses its thrust for a moment; one in the air or on the ground is not moved. LMP's own wiki says the throttle is reset at such a jump; LMP's code does not touch it (not yet checked in a flight).
* **Fewer jumps.** They come when the game cannot keep its physics up with real time (LMP's clock shows yellow): a craft of many parts, a heavy graphics load, or a hard part of a flight such as re-entry. The game's Settings, General, "Max Physics Delta-Time per Frame" (up to 0.12) lets game time keep up longer; fewer parts and lighter graphics help most.

## What is refused, and what is different

| What | In multiplayer |
| --- | --- |
| `ksp_flight_save` quickload and quicksave | Refused: one universe for every player, and LMP has no quickload. Fly with care. |
| `ksp_saves` load and new, `ksp_start_game` with a save | Refused: the server's universe is the game. Leave the server first, from LMP's own window. |
| `ksp_flight_save` revert | As LMP's menu allows: only the craft launched in this flight, before a switch, and not while spectating. LMP removes the craft on the server and launches it again (there is no going back in time). After a revert to the editor, the game can hold an old copy of another craft in place of the server's (seen 2026-12-04 with a station: KSP's revert brings back the game as it was saved at the launch, and LMP does not replace craft it believes it already has; a fix is proposed for LMP). Before meeting a craft after a revert, compare its part count with the other game's, or leave to the main menu and join the server again. |
| `ksp_time` pause or slow motion, `ksp_auto_pause` on, `set_time` | Refused: LMP keeps every player's clock to the server's. |
| AI Freeze (the game held while the AI thinks) | Never holds. **Realtime AI is switched on by itself** when the game joins a server, and switching it off is refused: the game runs on while the AI thinks, so set the stopping points first (`ksp_flight_plan` with `until` and `abort_if`, see [Realtime AI and AI Freeze](Realtime-AI-and-AI-Freeze.md)). |
| `ksp_warp` | Allowed when the server's warp mode is Subspace (it takes you ahead of the others); refused when it is None. A program's own warp (`ksp_ascent`, `ksp_execute_node`, `ksp_land`) runs at 1x on a server with no warp. |
| While spectating | Every command that flies (`ksp_control`, `ksp_attitude`, the autopilots, `ksp_dock`, `ksp_eva`, `ksp_part_action`, the science runs, `ksp_flight_plan`, recover, warp) is refused: only that craft's pilot flies it. Reading, planning and switching to a craft of your own are allowed. A hold or program already running lets go when spectating begins. |
| The same craft rebuilt | LMP rebuilds a craft as a new object when another player boards it or changes it. The autopilot carries on (a program that keeps the old craft's parts stops and says so). |
| The development build's `dev_set_orbit`, `dev_set_position` | Refused unless the server allows cheats. |
| Deployed ground experiments (Breaking Ground) | LMP does not keep them in step: they vanish after a while, and the other players never see them. |
| A career on a server | LMP switches off tourist and rescue contracts. |

## Meeting another player's craft

* **Come to the same time first** (`ksp_multiplayer` `sync`, agreed with the other player).
* **Leave the space centre's safety bubble** before expecting the other players to see your craft: inside it they don't.
* **One game at a time near a craft nobody flies.** The first game to load such a craft (within about 20 km) sends its position and parts for everyone, until the craft is unloaded there (about 22.5 km) or that player leaves the flight; the others see it as that game has it. Near a shared station, keep the other games away while one works there; a game holding a wrong copy of the station would send that copy.
* **Another player's craft is drawn a little late**: by your ping and theirs, at least 0.25 s (games on one computer: 0.25 s). Close in, aim with that in mind.
* **Before a dock between games**, the server's operator can check the craft on the server (`/vessel info <name>` at the server's console: its parts, its situation, who holds its lock), against what `ksp_vessels` shows in each game.
* **At a dock the game keeps one craft.** It keeps the craft of the higher type (in the game's order, highest first: base, station, plane, ship, lander, rover, relay, probe, debris), then the heavier; under LMP the other craft is removed and its player is left watching the joined craft. To build a station that keeps its name, make its core a station before anything docks to it: `ksp_vessels` `rename` with `type` `station` (and `new_name` if wanted), flown by the player whose station it is. Under LMP only the craft you fly can be renamed; the other players see the new name and type within seconds.
* **Nobody flies the target craft while another player docks to it.** In the LMP build in these games, the player flying the craft that is docked to is disconnected from the server at the moment of the dock (LMP's own bug: its issue #380, with an open fix, pull request #660; seen in the first dock between two games, 2026-12-03). The server still joins the two craft, and the docking player gets the joined craft's controls once the other has dropped. Until LMP has the fix, whoever is not docking leaves the target craft first (to the Space Center or the tracking station) and comes back to it after the dock. A disconnected game shows `connected` false in `ksp_status`; nothing done in it reaches the server, so change nothing there, and rejoin from the main menu, which loads the server's universe.
* **The Klaw** (Advanced Grabbing Unit) holds on to a craft with no docking port: `ksp_dock` `dock` with `my_port` "klaw", or by itself when the craft has a Klaw and no free pair of ports fits; `target_part` says which part to grab. `ksp_dock` `undock` with `port` "klaw" lets go.
* **Boarding across games works.** Keep both craft idle (no program, no hold, no warp) and at one time; read `ksp_status` before the next command, since the boarded craft is rebuilt.
* **A part's button pressed by the AI** (`ksp_part_action`, the Klaw's release) reaches the other players as a click does, for the part modules LMP keeps in step.

## Parts and mods

LMP sends no parts. Every game on the server needs the same part files, including the bridge's own part (the AIB-1 Onboard AI Computer, `GameData/AIBridge/Parts`), or the craft that carry them cannot load in the other games. The server's mod control can check this for you; with it off, keep the games' `GameData` folders the same by hand.

With mod control on, a craft with a part missing from the server's list of allowed parts (`Config/LMPModControl.xml`, `AllowedParts`) is sent back to the space centre at launch, with a list of the parts. Add the bridge's part there as `aiBridgeComputer` (this fork's test server has it since 2026-12-04), and restart the server.

A part's state reaches the other players only for the part modules LMP has a file for (`GameData/LunaMultiPlayer/PartSync/`). There is none for fairings, so a fairing's Deploy reaches the others only when the whole craft is next sent.

## Not tried yet

* The Klaw: in the build, not yet used.
* `rename`: tried in a single-player flight, not yet on a server.
* The part button relay: used once (a station's solar panels extended), without checking the other game.
