---
name: lmp-time-and-subspaces
description: "LunaMultiplayer's time warp subspaces, read in LMP's code -- how they are made, kept and removed; what the server stores and what a game behind or ahead does with each kind of craft update; where two games building one station can lose or overwrite a change; a checklist for station work; checks the bridge could make; a warp linked between players; what to test"
metadata:
  status: current
  owner: Chris
  written: 2026-12-05
---

# LMP: time warp, subspaces and building one station from two games

**What this is.** The answer to the question (2026-12-05) "make sure we understand how we can make sure we do not miss
updates between Players when building the space station", read in LunaMultiplayer's (LMP's) code. Two AI-played games
(Player1, Player2) build one station on one server in warp mode Subspace; one game is about 31 game hours ahead.

**What this is not.** Code, or a record of tests. Each finding is marked **proven in code** (every step read in the
code, with its lines) or **inferred** (put together from steps; not seen in a game). Nothing here was tried in a game.

LMP's code was read in the fork, branch `lmp-cs05-rust-runner` at `57882d55` (master `8550d29a` plus lmp-cs01 to
lmp-cs05; of the files read, only `VesselCouple.cs`, `VesselCoupleEvents.cs` and `VesselProtoEvents.cs` differ from
master). Paths are relative to LMP's repository; the bridge's are marked "bridge".

## 1. What a subspace is

- **A subspace is a number and an offset**: seconds ahead of the server's clock (`Server/Context/WarpContext.cs` 7-28).
  Its time is the server's clock plus the offset (`Server/System/WarpSystem.cs` 104-107;
  `LmpClient/Systems/Warp/WarpSystem.cs` 263-285). **Every subspace runs at real speed**, so a gap between two games
  stays the same until one of them warps or syncs. Waiting never closes it: a game 31 h behind reaches the other's
  present after 31 real hours at 1x.
- **Made by a warp.** While a game warps it is in subspace -1 (`WarpEvents.cs` 14-28). When the warp stops it asks
  the server for a new subspace with its own offset (`WarpSystem.cs` 142-152, 382-387; `WarpMessageSender.cs` 39-47);
  the server gives the next number and tells every game (`Server/System/WarpSystemReceiver.cs` 14-44). A warp by the
  game behind makes a new subspace that can still be behind the other game.
- **The latest subspace** is the one with the largest offset (`WarpContext.cs` 36; client `WarpSystem.cs` 60). It is
  never removed, it is the only one saved (`Subspace.txt`) and loaded at a server restart (`Server/System/WarpSystem.cs`
  22-32, 44-46, 55-69), and **every join puts the game into it** (`WarpEvents.cs` 33-40).
- **Removed** when its last player leaves it by a sync or a disconnect, unless it is the latest or the only one
  (`Server/System/WarpSystem.cs` 34-51; `WarpSystemReceiver.cs` 66-72; `Server/Client/ClientConnectionHandler.cs` 49).
  The games are not told; they keep every subspace they heard of (`WarpMessageHandler.cs` 82-86).
- **A sync** sets the game's subspace (`WarpSystem.SyncToSubspace`, 173-183) after LMP's `SafeToSync` (363-377), which
  does not check the direction: LMP's window offers the button only for a later subspace (`Windows/Status/StatusDrawer.cs`
  88, 108-113) and the bridge refuses a backward sync (bridge `src/AIBridge/Api/Multiplayer.cs` 448-449). The new
  subspace sets the game's clock (`ProcessNewSubspace` 350-354, `TimeSyncSystem.SetGameTime` 208-230) and fires
  "warp stopped", which loads waiting craft at once (`VesselProtoEvents.cs` 19-22).
- **What a game in an older subspace sees.** Every craft message carries the sender's game time (`GameTime`,
  `LmpCommon/Message/Data/Vessel/VesselBaseMsgData.cs` 16-17). Most kinds wait in a queue per craft until the receiver's
  clock passes that time. Removals and positions do not wait (sec. 2).

## 2. What happens to each kind of update across subspaces

"Behind" is a game receiving from a later game; "ahead", from an earlier one. The server relays every craft message to
every other game, whatever its subspace (`Server/Server/MessageQueuer.cs` 45-51; the subspace-only relays at 13-41 are
never called). Lines in `Server/Message/VesselMsgReader.cs` are given as "reader".

| Message kind | Server stores | A game behind receives | A game ahead receives |
| --- | --- | --- | --- |
| Proto (whole craft, parts, orbit) | Always, any subspace; **replaces the whole craft** (reader 114-141; `Server/System/Vessel/VesselDataUpdater.cs` 43-72) | Waits until its clock passes the time; later protos of that craft wait behind it (`VesselProtoSystem.cs` 230-233); **thrown away if this game takes control of the craft** (`VesselLockEvents.cs` 120-123, `VesselCommon.cs` 55-68) | Applied at once, even to the craft it flies: no lock check (`VesselProtoMessageHandler.cs` 27-44; `VesselLoader.cs` 708) |
| Couple (dock) | Relayed; the weak craft removed from the store, every game told to remove it (reader 192-217) | Waits (`VesselCoupleMessageHandler.cs` 48-55; `VesselCoupleSystem.cs` 53-64); if the dock involves the craft it flies, its clock jumps forward first (26-33) | Applied at once |
| Remove (also the weak craft of a dock) | Removed, unless another player holds the craft's control lock (reader 86-112) | **At once**, no time check (`VesselRemoveMessageHandler.cs` 14-22) | At once |
| Undock, Decouple | Relayed only (reader 72-80); the store changes by the protos sent with them | Waits (`VesselUndockSystem.cs` 55, `VesselDecoupleSystem.cs` 55) | At once |
| Position (orbit, lat/lon/alt) | **Only from a game in the latest subspace**, one per 2.5 s per craft (reader 36-40; `VesselPositionDataUpdater.cs` 21, 39) | **At once**; a craft in orbit is drawn on the sent orbit at this game's own time (`VesselPositionUpdate.cs` 209-212, 237-239; `ExtensionMethods/VesselPositioner.cs` 31-42) | At once, the same; a craft in the air or suborbital is kept where it was seen (243-250) |
| Flightstate (controls) | Always, throttled (reader 41-44) | Interpolated as it comes (`VesselFlightStateSystem.cs` 221-225) | The same |
| Update (name, type, situation, lastUT) | Always, one per 2.5 s (reader 45-48; `VesselUpdateDataUpdater.cs` 35) | Waits (`VesselUpdateSystem.cs` 61) | At once |
| Resource | Always, one per 2.5 s per craft (reader 49-52; `VesselResourceDataUpdater.cs` 36) | Waits (`VesselResourceSystem.cs` 46) | At once |
| PartSyncField, PartSyncUiField | Always, each one (reader 53-60) | Waits (`VesselPartSyncSystem.cs` 86, `VesselPartSyncUiFieldSystem.cs` 59) | At once |
| PartSyncCall; ActionGroup, Fairing | Call relayed only; the others always (reader 61-71) | Wait (`VesselPartSyncCallSystem.cs` 56, `VesselActionGroupSystem.cs` 52, `VesselFairingsSystem.cs` 48) | At once |
| The server's copies at a join | -- | Time 0: applied at once (reader 162-190) | The same |

A game ignores updates (all but protos and couples) for a craft whose control, update or unloaded-update lock it holds
itself (`VesselCommon.cs` 108-127), and a Remove for the craft it flies (`VesselRemoveMessageHandler.cs` 18-19).
Resources go out only for the flown craft, updates also for craft whose update lock the game holds
(`VesselResourceSystem.cs` 55-61, `VesselUpdateSystem.cs` 70-90); protos go out at a flight's start (with forced reload), when leaving flight, at
a dock, undock or decouple, a science store, a manoeuvre node, a part-count drift (`VesselProtoEvents.cs` 27-69,
121-196; `VesselProtoSystem.cs` 116-140).

**Locks have no time (proven in code).** Nothing in the server's `Server/System/LockSystem.cs` (12-38) or the
client's `VesselLockEvents.cs` looks at subspaces. The update lock goes to the first game that loads a craft nobody
flies (`VesselLockEvents.cs` 78-84), whatever its time, so **the game behind can hold the station's update lock** and
send its positions (seen by all, stored only from the latest subspace), updates, part fields and protos (stored
always). The server checks no lock when storing, except for a Remove (reader 90-91). `WarpSystem.PlayerIsInPastSubspace`
exists but nothing calls it (226-237).

## 3. Where updates can be lost or overwritten when building a station

Game A is ahead, game B behind; S is the station, M a module, nobody flies S unless said.

1. **A docks M to S: B sees M vanish at once, S unchanged** -- proven in code. The server removes M and tells every game
   (reader 209-216; no time check at B). The couple and A's joined S wait in B until B's clock passes A's dock time
   (`VesselCoupleMessageHandler.cs` 48-55; `VesselProtoSystem.cs` 233): 31 real hours at 1x, or at B's sync, its own
   warp past that time, or a rejoin (latest subspace, the server's copies). Meanwhile M exists nowhere in B.
2. **B takes control of S during that window: A's dock is lost everywhere** -- each step proven in code, the whole not
   seen. Taking control throws away B's queued updates for S (`VesselLockEvents.cs` 120-123). The new flight sends B's
   old S with forced reload (`VesselProtoEvents.cs` 27-33). The server replaces S with it (reader 114-141); A applies it
   at once, its time being earlier (`VesselProtoSystem.cs` 233). M's own entry was removed at A's dock (reader 209),
   so M's parts survive nowhere. The same happens with any proto of S from B: B docks its own module to S, undocks from
   it, or leaves a flight on S.
3. **B docks N to S while behind: S becomes B's old S plus N, everywhere** -- each step proven in code. Whichever craft
   the game keeps, B's queue for S goes: B takes control of S, or B's game kills S, which also empties its queues
   (`VesselRemoveSystem.cs` 98). B's joined craft goes to the server and to A as in item 2; M is lost. Two docks
   to S close together, even at one time, cross the same way: each game takes the other's copy and the server keeps
   the last to arrive (inferred), so one game at a time works at S.
4. **A undocks P from S; B, behind, takes control of S: P twice** -- inferred. B still has P on S (undock and protos
   waiting, `VesselUndockSystem.cs` 55); B's old S, with P, goes to the server, which also holds the free P from A.
5. **A resource transfer from the game behind overwrites the later one** -- proven in code. B flying S sends S's amounts
   every 2.5 s (`VesselResourceSystem.cs` 55-61); the server writes them whatever B's time (reader 49-52) and A applies
   them at once. A transfer by A reaches B only when B's clock passes it, and is thrown away if B takes control of S
   first. Even at one time, the server writes one resource message per 2.5 s per craft (`VesselResourceDataUpdater.cs`
   36), so the last amount may be skipped if flying stops within about 5 s.
6. **S's position on the server when the game near it is not in the latest subspace** -- proven in code; effect low.
   Its positions are relayed but not written (reader 38-39); the stored orbit changes only with its protos, which carry
   the orbit and its epoch. If nobody is in the latest subspace (its player left; it stays, `WarpSystem.cs` 44-46), no
   game's positions are stored. A craft on a stable orbit is still right at any time; after a burn or dock, the server
   has the new orbit only from the next proto (one comes 0.5 s after a dock, `VesselCoupleEvents.cs` 45).
7. **LMP jumps a game's clock without its safety check** -- proven in code. A dock that involves the craft B flies, or
   B docking to a craft whose pilot is ahead, moves B to the later subspace through `WarpIfSubspaceIsMoreAdvanced`
   (`WarpSystem.cs` 214-224; `VesselCoupleMessageHandler.cs` 28-33; `VesselCoupleEvents.cs` 47-79), which skips
   `SafeToSync` and the bridge's checks. With nobody flying S there is no pilot, so no jump.

## 4. A checklist for station work

- **Before a dock.** Both games at one time: `ksp_multiplayer status` in both shows the other in step; the game behind
  syncs (`ksp_multiplayer sync`), agreed in the chat. No warp in either game until the dock and its checks are done.
  Compare S's part count in both games' `ksp_vessels list`, and at the server console (`/vessel info <name>`). Nobody
  flies S; the other game is away from S (over 22.5 km) or at the Space Center or tracking station.
- **After a dock.** Wait about 5 s (the joined craft is sent 0.5 s after the dock); the other game checks S's part count,
  and so does the server. A game that was behind syncs before it does anything with S.
- **Never take control of S, nor dock to it, in a game that is behind.** That is how a later change is lost (sec. 3
  items 2 to 4).
- **Before an undock.** One time in both games; the undocking game flies S (only the holder of S's update lock sends
  both new craft, `VesselProtoEvents.cs` 129). After: each craft once, in both games and on the server.
- **A resource transfer.** One time; only the game flying the joined craft moves fuel; keep flying it 6 s or more after
  the last change; the other game does not fly S meanwhile.
- **After a time warp.** The game that warped is now ahead (or still behind, if it started behind): both read `status`.
  Say it in the chat; the other syncs before touching S. Never warp while the other game works at S.
- **When in doubt**, leave to the main menu and join again: the game lands in the latest subspace with the server's
  copies (not tried as a cure yet).

## 5. What the bridge could check by itself (ideas, not coded)

| Idea | What it needs |
| --- | --- |
| `ksp_dock`, `ksp_resources` and `ksp_vessels switch` to a shared craft refuse (or warn, with `force`) while this game is behind another player | Only the bridge's own `Places()` and `behind_by_s` (bridge `Multiplayer.cs` 318-370) |
| "Changes waiting from a later time" for a craft: how many and from when, shown in `ksp_vessels` info and `ksp_status`, and the refusal above | Reflection into LMP's queues: `VesselProtoSystem.VesselProtos`, `VesselCoupleSystem.VesselCouples`, `VesselUndockSystem.VesselUndocks`, `VesselResourceSystem.VesselResources` (count, first `GameTime`) -- direct proof that this game's copy is older |
| A "same time" line in `ksp_status` `multiplayer.time` (all players in step or not), and per craft who holds its control and update locks and how far ahead they are | `LockSystem.LockQuery.GetControlLockOwner`, `GetUpdateLockOwner` (`LmpCommon/Locks/LockQueryControl.cs` 39, `LockQueryUpdate.cs` 39) by reflection, plus `Places()` |
| `ksp_warp` warns when another player is at a shared craft or holds its update lock: "a warp splits time; they sync before touching it" | The lock query above; the warp command's existing multiplayer branch |
| After a dock or undock, the bridge reads the joined craft's part count again 5 s later and reports it, for the chat | The dock program's end; `ksp_vessels` data |
| Follow mode (sec. 6 (a)) | See sec. 6 |

## 6. A warp linked between players

LMP has two warp modes only, None and Subspace (`LmpCommon/Enums/WarpMode.cs` 3-7; the server's setting,
`Server/Settings/Definition/WarpSettingsDefinition.cs` 10-11). Nothing in LMP warps two games together. Two ways:

**(a) "Follow", in the bridge.** `ksp_multiplayer follow` with `player` (and `off`). A game that is not flying (Space
Center, tracking station, or a craft on rails in a stable orbit, throttle shut, no program, plan or hold) syncs forward
to that player whenever it moves ahead, with the bridge's `Sync()` and `UnsafeToJump()` (bridge `Multiplayer.cs`
407-463) and LMP's own `SafeToSync`. Two games following each other stay in one subspace except while both fly.
- Takes: a setting per game; a check every few seconds (beside the clock watch) that waits while the leader warps
  (subspace -1) or the server owes a subspace; one more refusal, a manoeuvre node the jump would skip; at most one sync
  per 10 s; a flight event for the AI and a panel line at each follow; "following" in `ksp_status`. About 100 lines in
  `Multiplayer.cs`, the tool text in `mcp/ksp_mcp.py`, `wiki/Multiplayer.md`. No change to LMP or the server: the same
  path as LMP's Sync button.
- Risks: the following AI's clock jumps without its asking (a `ksp_wait` `until`, plan times, contract deadlines), so
  the event must reach it; game time used up whenever either game warps; a game flying stays behind until idle.

**(b) A linked warp mode, in the LMP fork.** A third mode in which one player's warp is mirrored to every game, as
DarkMultiPlayer's master-controlled warp did (DMP's code not read here).
- Takes, judged from how the client applies a warp and a subspace today: the enum value and a new warp message (a
  rate request) in `LmpCommon` (`WarpMessageType.cs`), so a protocol change every game must take; on the server a case
  in `WarpControlMsgReader.cs`, a warp leader in `WarpContext`, the rate relayed, and at the end one subspace made
  (as `WarpSystemReceiver.HandleNewSubspace` 14-44) with every game put into it (as `HandleChangeSubspace` 46-74); on
  the client, `WarpEvents.OnTimeWarpChanged` (14-28) sends the request instead of going alone to subspace -1, a received
  rate goes to `TimeWarp.SetRate` past LMP's own check (`Harmony/TimeWarp_setRate.cs`, `WarpValidation` 188-209), only
  the leader asks for the subspace (`CheckWarpStopped` 142-152), and the followers take it through the `CurrentSubspace`
  setter (31-55, then `ProcessNewSubspace`). Each game's clock runs on its own frames, so the end snaps every game to
  the leader's time. Some 300 to 600 lines, localisation, wiki, two-game tests.
- Dangers: a follower warped mid-burn (an AI's `ksp_execute_node`, an ascent), in a docking approach, in the
  atmosphere (KSP allows only physics warp there, up to 4x), on EVA. KSP caps rails warp by altitude
  (`TimeWarp.GetMaxRateForAltitude`) and refuses it under thrust, so either every game agrees first (a vote, stalled by
  an AI still thinking) or a game that cannot warp drops into a subspace of its own -- subspace mode again.

**Recommendation.** (a) first, both games following each other, with the "behind" refusal of sec. 5: LMP's tested Sync
path, no server or protocol change, and it covers station work (one game idle while the other works). (b) only if (a)
falls short. A middle way for the LMP fork, which human players could use and upstream might take: the same follow as
an LMP option, in `WarpMessageHandler.cs` 48-59 (on a new subspace from the followed player, `SyncToSubspace` when
`SafeToSync` allows).

**Taken further (2026-12-05):** warping in turns, with follow during another player's warp and station slots with no
warp at all: [lmp-time-slots](lmp-time-slots.md), a proposal.

## 7. Open questions to test in the games

Use two throwaway craft (a hub and a module) near the station, with a universe backup first; never the station itself.

1. Item 1: B behind at the tracking station, A docks: does B's `ksp_vessels` show the module gone and the hub unchanged,
   and after B's sync the joined hub (B's `VesselSyncLog.txt`)?
2. Item 2: B, behind, switches to the hub after A's dock: does the module vanish on the server and in A?
3. Item 5: a transfer in A, then B behind flies the hub: are A's amounts overwritten?
4. Does a rejoin put the game in the latest subspace and load every craft from the server?
5. Item 6: with the latest subspace empty, does the server's stored position stop changing (`/vessel info` over minutes)?
6. Item 7: does the bridge's clock watch report LMP's own forward jump at a dock, and how?
7. Item 4: undock in A, then B behind flies the hub: is the module there twice?

## Sources

LMP's code as above. LMP's wiki (`wiki/Timewarp.md`: a subspace is "server time + extra time"; `wiki/Interpolation.md`
"Warping": a later player's positions pile up in your queue; `wiki/Lock-system.md`: nothing on time;
`wiki/How-to-play-with-LMP.md`: the Sync icon); `Documentation/` holds only pictures. The bridge's
`CustomCodeDoc/change-sets/cs27-multiplayer-lmp.md`, `wiki/Multiplayer.md`, and `src/AIBridge/Api/Multiplayer.cs` (working
tree, 2026-12-05). Where those differ from the code:

- `wiki/Multiplayer.md` (Time, and the bridge's sync line): "their craft and their changes reach you only when your clock
  gets there". Removals and positions come at once; queued changes are thrown away if you take control of the craft;
  the clock gets there only by a warp or a sync.
- cs27 sec. 2 (`CoupleComplete`): "the docking player's clock jumps to the dominant owner's subspace". Only when the
  other craft has a pilot (a control lock) who is ahead; with nobody flying the station, no jump.
- `wiki/Multiplayer.md` (Refueling): "the other games see the new amounts within about 2.5 s". Only games at the same
  time or ahead.
- `wiki/Multiplayer.md` ("One game at a time near a craft nobody flies"): right, but that game may be behind; its parts
  are stored always, its positions only from the latest subspace.

## History

| Date | Change |
| --- | --- |
| 2026-12-05 | Sec. 6 points to the time-slots proposal ([lmp-time-slots](lmp-time-slots.md)). |
| 2026-12-05 | Written from a read-only reading of LMP's code and the bridge's notes, for the question on time warp and the station; sec. 6 (a warp linked between players) added the same day on a follow-up request. Nothing tried in a game. |
