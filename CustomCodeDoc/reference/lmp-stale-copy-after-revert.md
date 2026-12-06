---
name: lmp-stale-copy-after-revert
description: "LunaMultiplayer: after a revert to the VAB, one game held an old 138-part copy of the shared station in place of the server's 40-part one, and LMP never noticed -- the mechanism, read in the logs, KSP's save backups and LMP's code; the fix proposed for the LMP fork (not coded); how to see it and work around it meanwhile"
metadata:
  status: current
  owner: Chris
  written: 2026-12-04
---

# LMP: a stale copy of a craft after a revert to the editor

**What this is.** The record of a stale copy of the shared station seen in the main game on 2026-12-04, what caused it
(read in LunaMultiplayer's (LMP's) code, KSP's own code and the game's save backups), and the fix proposed for our LMP
fork. Chris asked for it from the review of LMP's wiki: "Look into the stale station ... write up a fix for the LMP
fork (no code yet)".

**What this is not.** Code. The fix is a plan for a change set in the LMP fork, on Chris's word.

## 1. What was seen

The main game launched a station module, reverted to the VAB at 18:21:29 UTC and launched again at 18:22:44. At
about 18:29 its craft list showed **Station Core with 138 parts and persistentId 3201682763**; the server, and the
second game, had the station at **40 parts with persistentId 3494153894** (a module had undocked at 18:01). LMP's sync
log (`KSP/Logs/LMP/VesselSyncLog.txt`) has no line for Station Core after the revert. The playing session noticed it
before docking, by comparing part counts.

## 2. Why (proven in code and logs unless marked)

1. **In the editor, LMP wrote the station into the game's saved state.** At 17:45 the station's updates (5 "SWAPPED"
   lines, 138 parts) took LMP's editor path: `VesselProto.CreateProtoVessel` builds a `ProtoVessel` from the server's
   copy (`VesselSerializer.cs` line 72), and `VesselLoader.UpdateProtoInPlace` (lines 89 to 111) puts it in
   `flightState.protoVessels`. KSP's `ProtoVessel` constructor itself checks the persistentId
   (`FlightGlobals.CheckVesselpersistentId`) and gives a new random one when it is already taken, which the editor's
   own copy of the station was (**inferred**: the 17:48 save is overwritten; the same rename is seen in flight at
   17:52, 3494153894 to 2751006022 in the 17:58 backup). `UpdateProtoInPlace`'s comment, "does NOT trigger ...
   persistentId collision rewrite", is misleading: the rename happens in the constructor.
2. **The launch saved that state.** Launching saves the game to "persistent", and in the editor KSP keeps flightState
   as it is (it rebuilds it only in flight, the tracking station and the space centre); `FlightDriver.Start` then
   keeps it as `PreLaunchState`.
3. **The revert to the VAB brought it back.** `RevertToPrelaunch` writes `PreLaunchState` over `persistent.sfs`, and
   the editor reloads the game from it: a station of 138 parts, persistentId 3201682763, the same craft id (GUID).
   KSP's own backup written at 18:22 shows it, without the craft that had docked since 17:48.
4. **LMP's revert only removes the reverted craft** (`VesselRemoveEvents.cs` lines 133 to 147, from
   `FlightDriver_RevertToPrelaunch.cs`). Nothing in LMP's client reads `PreLaunchState` or `PostInitState`.
5. **LMP's editor loads did not reach the saved state.** At 18:21:33 the server sent all seven craft and LMP loaded
   each as a live craft (`VesselLoader.cs` lines 769 to 784). That path does not touch `flightState.protoVessels`, and
   its clean-up of stale saved copies (line 758) runs only when a live craft already exists. The second launch saved
   the stale copy again.
6. **LMP never sees it.** Its resync compares craft ids only: the game lists the ids it has
   (`VesselSyncMessageSender.cs` lines 26 to 30) and the server sends the craft it lacks
   (`Server/Message/VesselMsgReader.cs` lines 164 to 186). The station's id was there, so nothing came; nobody
   changed the station afterwards, so no update replaced it.

Every save backup of the main game holds exactly one Station Core: the stale copy took the real one's place in that
game; it was not a second craft. The server never had 3201682763.

**Why it matters.** A craft that docks to the stale copy docks to parts the server no longer has; the game holding it
can send that copy to everyone if it holds the craft's update lock (LMP's Lock-system page: the first game to load a
craft nobody flies sends it). A revert to launch (`PostInitState`) has the same hole in flight.

## 3. The fix proposed for the LMP fork (not coded)

1. **One saved copy per craft id.** When LMP loads a craft from the server (`VesselLoader.LoadVesselIntoGame`, around
   lines 769 to 849, freshly loaded or reloaded), drop every other entry with that id from `flightState.protoVessels`
   and add the new one. This alone would have fixed this case (the 40-part copy arrived in the editor at 18:21:33).
2. **A full resync after any revert.** On LMP's existing revert hooks (`VesselRemoveSystem.cs` lines 42 and 43) set a
   flag; at the next ready scene send one vessel sync with an empty id list, so the server sends every craft and the
   ones that differ reload (rate-limited, `MaxExpensiveReloadsPerTick`). Client only, the existing protocol. The
   reverted craft stays gone (`RemovedVessels`, `VesselWillBeKilled`, `VesselProtoMessageHandler.cs` line 30).
3. **Optional: keep the server's persistentId** when a copy replaces an existing craft (`VesselProtoSystem.cs` line
   266: unregister the old copy's id first, or set the server's back afterwards), so the bridge's ids match across
   games; and correct the comment in `VesselLoader.cs` lines 66 to 69.

**Risks:** a burst of every craft at each revert (about 0.7 MB here); the restored crew roster against the reloaded
crew; a stale copy with the same part count is taken as unchanged; item 3 touches KSP's id registers.

**Test with two games:** game B docks to the station while game A is in the VAB (A gets SWAPPED lines); A launches;
B undocks; A reverts to the VAB, launches again, later reverts to launch. After each step A's `ksp_vessels list`
shows one Station Core with the server's parts and persistentId, no craft id appears twice in A's `persistent.sfs` or
its backups, and the sync log shows RELOADED or LOADED after the revert. Without the fix the old copy comes back.
Also (raised by the second game's playing session, 2026-12-04): a craft removed on the server while A is in the VAB
(the debris sweep, the LMP fork's `lmp-cs09`) must not come back in A after a revert to the editor.

## 4. Meanwhile

- Before a dock between games, compare the target's part count in both games' `ksp_vessels list`, and on the server
  (`/vessel info <name>` at its console). A stale copy shows fewer or more parts.
- After a revert under LMP, leave the save to the main menu and join the server again: a fresh join loads the server's
  universe (not tried as a cure yet).

## Sources

The main game's `VesselSyncLog.txt` (17:35 to 18:33 UTC); its `KSP.log` from that run is gone (the game was restarted
at 12:15 PST), and KSP's persistentId check logs nothing anyway. KSP's save backups (`saves/LunaMultiplayer/Backup/`)
and `persistent.sfs`; the bridge's flight recorder for the times; the server's backups. LMP's client at build
`8550d29a` (the one running then; no change to these paths since). KSP's code read with the probe (cs09).

## History

| Date | Change |
| --- | --- |
| 2026-12-04 | Written from the playing session's evidence and a read-only investigation (Chris: "Look into the stale station"). The fix is a proposal for the LMP fork. |
