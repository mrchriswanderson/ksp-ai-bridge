---
name: lmp-coupling-disconnect
description: "LunaMultiplayer issue #380 as we met it -- the player flying a craft that another player docks to is disconnected (NullReferenceException in VesselCouple.AfterCouplingEvent), and the joined craft never reaches them -- why, read in LMP's code; pull request #660 and why we did not take its lock change; LMP's port fixer flipping a Clamp-O-Tron Shielded and docking an undocked craft again (problems 4 and 5); our fix in Chris's LMP fork, its build, review and tests, the install; and the draft for LMP's issue"
metadata:
  status: current
  owner: Chris
  written: 2026-12-04
---

# LMP: docking to a craft another player flies disconnects that player

**What this is.** The record of LunaMultiplayer's (LMP's) issue #380 as it hit the two-game space station on
2026-12-03: what happened, why (read in LMP's code), what upstream has (pull request #660), the fix in Chris's LMP
fork, how it is tested and installed, and the draft for LMP's issue. Chris, form `Mac-1203-db49`: answer 2 "A, and let
us get ready to deploy to fix the issue"; answer 3 "Yes, write up and we will find the fix for this issue. and Test
the code."

**What this is not.** The bridge's own multiplayer work is [cs27](../change-sets/cs27-multiplayer-lmp.md); running two
games on this Mac is [two-games-one-mac](two-games-one-mac.md). LMP's own documentation is the fork's `wiki/` (a copy
of LMP's GitHub wiki).

| | |
| --- | --- |
| **LMP** | Upstream [`LunaMultiplayer/LunaMultiplayer`](https://github.com/LunaMultiplayer/LunaMultiplayer); Chris's fork `mrchriswanderson/LunaMultiplayer`, cloned at `~/Projects/SourceCode-Personal/LunaMultiplayer` |
| **In both games** | LMP 0.30.0, the fork's `master` at `8550d29` built on this Mac (`LmpClient.dll` SHA-1 `10f67060...`, the same in both games); the server built from the same code (Docker) |
| **The issue** | [#380](https://github.com/LunaMultiplayer/LunaMultiplayer/issues/380) "Docking with other player leads to one player getting kicked", open since 2020-12-08 |
| **Upstream's fix** | [Pull request #660](https://github.com/LunaMultiplayer/LunaMultiplayer/pull/660), open since 2026-04-24, not merged (commit `3dd685fc`, on a base older than `master`) |
| **Our fix** | In the LMP fork's working tree, **uncommitted** (3 files); built, 0 errors (`LmpClient.dll` `7ed28e23...`); **not yet in the games** |
| **Status** | `CODED` 2026-12-04: offline checks PASS, two independent reviews (sec. 5.1); the test in the games waits for the install (sec. 6) |

## 1. What happened (2026-12-03, 10:28 PM)

Step 3 of the station: the main game (LMP player `Player1`) flew "Station Core" (a Station, 26 parts), holding still;
the second game (`Player2`, session 8c) docked "Station Module V" to it. The second game's log:

```text
[LOG 22:28:24.334] Docking to vessel Station Core
[LOG 22:28:24.340] [LMP]: Detected part couple! ... Vessel: 4e588034-... - CoupledVessel: 56064b63-...
[LOG 22:28:24.464] [LMP]: Couple complete! Removed vessel: 4e588034-dd46-46a3-8173-04b8aac38087
[LOG 22:28:24.469] [LMP]: Removing 4e588034-... from the server (Coupled/Docked (DockingNode))
[LOG 22:28:24.479] [FLIGHT GLOBALS]: Switching To Vessel Station Core
```

The main game's log, 40 ms later:

```text
[LOG 22:28:24.500] [LMP]: Killing vessel 4e588034-.... Reason: Received a vessel remove message from server
[LOG 22:28:24.509] [LMP]: Received a coupling against our own vessel! We own the Dominant vessel
[ERR 22:28:24.536] [LMP]: Error handling message type LmpCommon.Message.Data.Vessel.VesselCoupleMsgData. Details: System.NullReferenceException: Object reference not set to an instance of an object
  at LmpClient.Systems.VesselCoupleSys.VesselCouple.AfterCouplingEvent ()
  at LmpClient.Systems.VesselCoupleSys.VesselCouple.ProcessCouple (LmpCommon.Message.Data.Vessel.VesselCoupleMsgData msgData)
  at LmpClient.Systems.VesselCoupleSys.VesselCoupleMessageHandler.HandleMessage (LmpCommon.Message.Interface.IServerMessageBase msg)
[LOG 22:28:24.541] [LMP]: Disconnected, reason: Error handling message type ...VesselCoupleMsgData. ...
```

The server joined the two (43 parts, crew 4) and kept it; the second game was left watching the joined craft until the
main game had dropped, then took its controls. The main game stayed in flight, offline, with the old 26-part station.
Copies of both games' `KSP.log` and `Logs/LMP/VesselSyncLog.txt` are kept beside the server's universe copies
(`lmp-server/backups/client-logs-20261203-2228-dock/`, not in a repository: the logs hold local addresses).

## 2. Why (read in LMP's code at `8550d29`)

Two bugs, the second hidden by the first.

**The crash.** The other game gets the couple message. `VesselCoupleMessageHandler` deliberately skips
`VesselCommon.DoVesselChecks` ("we may receive a proto update on our own vessel (when someone docks against us...)")
and, the message's time being past, calls the static `VesselCouple.ProcessCouple(VesselCoupleMsgData)` at once. That
calls `ProcessCoupleInternal`, whose first line is `if (!VesselCommon.DoVesselChecks(vesselId)) return false;`, false
for a craft whose control, update or unloaded-update lock is ours: it returns **before** the static `_dominantVessel`
is set, which stays null (or keeps the craft of an earlier coupling). `AfterCouplingEvent` runs regardless, sees
`_activeVesselIsDominantVessel`, and `_dominantVessel.MakeActive()` throws. LMP disconnects on any error in a message
handler. (The couple could not have been done in the main game anyway: the weak craft's removal reached it 9 ms
before the couple message.)

**The joined craft is never sent.** LMP's design for this case is that the joined craft arrives as a proto
(`VesselProtoSystem.CheckVesselsToLoad` applies one to any craft, the player's own active one included, when its part
count differs, and keeps it active: `VesselLoader.LoadVesselIntoGame`, `ForceSetActiveVessel`). In the docking game
two handlers hang on LMP's `onPartCoupled`: `VesselCoupleEvents.CoupleComplete` and `VesselProtoEvents.PartCoupled`.
KSP calls an event's handlers **last added first** (`EventData``3.Fire` counts down; read with the probe), and
`VesselCoupleSystem` is enabled at `Running`, after `VesselProtoSystem` (at `SettingsSynced`), so `CoupleComplete`
runs first, and ends with `ReleaseAllVesselLocks` on the weak craft, which takes the locks out of the local store at
once (`LockSystem.ReleaseLock`). `PartCoupled` then finds the player owning neither craft's update lock and sends
nothing. The other game only gets the joined craft when the docking player later owns it (in our case, after the main
game had dropped: the 43 parts reached the server then).

**A proto taken at the couple holds the ports undocked.** `PartCoupled` (and any send from `CoupleComplete`) runs
inside `Part.Couple`, which `ModuleDockingNode.DockToVessel` calls; the ports' state machine moves to "Docked
(docker)" and "Docked (dockee)" only after `DockToVessel` returns (`on_capture_docker`, `on_capture_dockee` in
`SetupFSM`; read with the probe). The server's copy after station step 2 (the crew pod docked in one game,
`universe-20261203-2202-crew-docked-before-module`) has the station's two ports as `Acquire` and `Acquire (dockee)`;
a later copy, after a later send, has them docked. It happened again on 2026-12-04 with one player only (the Power
Module docked to the station on the old client): the server's copy written at 07:02 had the new pair as `Acquire` and
`Acquire (dockee)`. A manoeuvre node added and removed (LMP sends the whole craft for each) put them right in the
copy written at 07:04: `Docked (docker)` and `Docked (dockee)`.

A copy with `Acquire` ports, once loaded, can leave a port **"Docked (same vessel)"**: the crew pod pair from step 2
reads that way now (the station's port; the pod's port, its child in the part tree, `Docked (dockee)`). The craft is
whole, but the bridge's `undock` on that port would only loosen it (our F29, `upstream-tracking.md`); undocking from
the pod's port works (read in the game's code, not tried).

**Problem 4: LMP's port fixer flips a Clamp-O-Tron Shielded between docked and "Ready".** Seen 2026-12-04 at 09:45,
after the second game docked the stock Dynawing (its nose port, a Clamp-O-Tron Shielded, `1819388112`) to the
station's bottom port (`3202330050`). `DockingPortUtil.FixDockingPortFsmStates` (a Harmony postfix on
`Vessel.GoOffRails`, so at every unpack: each of LMP's clock jumps packs and unpacks the craft) takes a port in a
docked state with no partner found by `FindPartnerFromPartTree` for a ghost: "Clearing ghost docked state", the port
set to "Ready", its `otherNode` and `dockedPartUId` emptied. `FindPartnerFromPartTree` starts from the port's
`referenceAttachNode`, and the Clamp-O-Tron Shielded has none (its part file has a bottom node and a surface node; the
standard Clamp-O-Tron has `referenceAttachNode = top`), so it never finds the partner from that side. At the next
unpack the station's port, whose own lookup does find the Shielded port, sets its `otherNode` and `dockedPartUId`, and
the not-docked branch "recovers the pair" to `Docked (docker)`. The unpack after that clears it again. The second
game's log, 09:45 to 09:47: the pair cleared six times and recovered six times, every 10 to 15 s (its clock jumps at
about 15 fps with 138 parts); the server's copy holds whichever half was sent last. Only that port was ever cleared.
In a cleared half KSP's `Undock` on the pair fails (the Shielded port's `Undock` reads its own `otherNode`), and the
bridge doesn't list the port as docked.

**Problem 5: the same fixer docks an undocked craft again.** 09:52:49: the second game undocked the Dynawing in a
docked half (`ksp_dock undock`, port `1819388112`: 40 + 98 parts, 14.5 m apart by their centres). After an undock KSP
holds both ports in "Disengage" until they are `minDistanceToReEngage` apart (`NodeIsTooFar`, which reads `otherNode`),
then sets them Ready itself. Two seconds later a clock jump packed and unpacked both craft, and the fixer's "stale
cross-vessel" branch (`dockedPartUId` naming a part of another loaded craft) emptied the link and forced both ports
to Ready while they still touched. "Docking to vessel Station Core" came in the same second: 138 parts again.

**What drives both: LMP's clock steps.** `TimeSyncSystem` corrects up to 3.5 s of error by running physics at 0.85 to
1.2 times; above that it steps the clock (`MaxPhysicsClockMsError`), which packs and unpacks every loaded craft. KSP
caps the physics time per frame at "Max Physics Delta-Time per Frame" (`PHYSICS_FRAME_DT_LIMIT`, 0.04 s in both games'
`settings.cfg`); at about 15 fps (0.067 s frames, 138 parts) game time loses about 0.4 s a second, so it stepped every
9 to 15 s. A higher limit (up to 0.12) lets game time keep up. Chris set 0.10 in the second game at about 10:00:
the last step was at 10:00:08, game time then ran 1.0 to 1.2 s a second, and at 10:01:45 the Dynawing undocked (in a
docked half, reached with one on-rails warp, then 6 s of the station's RCS) and stayed off: no "Clearing stale
cross-vessel", no second dock. The server's copy at 10:03: Station Core 40 parts, the Dynawing its own craft.
0.10 only moves the threshold. In the Dynawing's re-entry after that (the same game, 0.10 set), the recorder's
samples show 17 steps in 330 s, game time ahead of real time by about 3.3 s at each, every 15 to 20 s. Only 5 of them
have a flight-log event. Through each step the craft covered no ground while game time ran on. With re-entry's load
on a heavy craft, frames took longer than 0.1 s. The ways out are a lighter graphics load during an entry, the 0.12
maximum, or a change in LMP so that a flying craft is not stepped. That last one is LMP's design, so it's a question
for their tracker, not a fix here.

## 3. Pull request #660, and why we did not take its lock change

It changes three things: in `VesselCouple`, `AfterCouplingEvent` only after a successful couple, the statics cleared
after a failed one, and a null check before `MakeActive`; in `CoupleComplete`, the docking player takes the joined
craft's control, update and unloaded-update locks by force (so the docking player flies it and the other player
watches); in `PartCoupled`, the joined proto is sent with `forceReload`. Read against `master` and reviewed:

| What | Effect |
| --- | --- |
| Only the queued `ProcessCouple()` changed; the static `ProcessCouple(VesselCoupleMsgData)`, **the one in our log**, still calls `AfterCouplingEvent` unguarded | The null check stops the exception, but a `_dominantVessel` left from an earlier coupling is still made active |
| `AfterCouplingEvent` only after a success | A player flying the **weak** craft, whose removal arrives first, is no longer moved to the dominant craft (`master` moves them) |
| The forced locks are sent without `immediate`, so they are not in the local store when `PartCoupled` checks | `PartCoupled` still sends nothing (sec. 2); the other game gets the joined craft only from the docking game's part-count resend, about 2.5 s later |
| The docking player takes the joined craft whenever they hold either craft's update lock | A kerbal taking an external seat on another player's rover takes the rover from its driver; a couple of two craft the player doesn't fly takes away the control of the craft they do fly (the server allows one control lock per player and drops the other without telling anyone); the docking player spectates for a moment after the dock (`OnVesselChange` sees the other's lock first) |
| The joined proto taken inside `Part.Couple` (unchanged from `master`) | The ports go out undocked (sec. 2) |
| `forceReload` on the joined proto | When another game replays a couple (`PartCoupled` also fires then), its copy, which may lag, makes the docking game rebuild its own craft; without it, equal part counts are an early-out |

It also removes the files' byte-order marks, and its base is older than `master` (two of its three files have changed
since), so it does not apply as it is.

## 4. Our fix (the LMP fork, `master` + working tree, uncommitted)

LMP's own rule kept: **whoever controls the dominant craft keeps the joined craft; the other player watches it** (as
`master` intends: its `CoupleComplete` jumps to that player's time; the wiki's "Meeting another player's craft"). The
dominant craft is the one of the higher type, then the heavier: at a station, the station. The bugs fixed:

| File | Change |
| --- | --- |
| `LmpClient/Systems/VesselCoupleSys/VesselCouple.cs` | Both `ProcessCouple` entry points run one `ProcessCoupleAndFollowUp`: the statics cleared **before** each couple; `AfterCouplingEvent` as on `master` (also after a failed couple, so a player flying the weak craft still goes to the dominant one) with a null check on the dominant craft (the PR's); a couple not done here logs "Coupling of X to Y not done here; the joined vessel comes with the next proto update" and removes the weak craft. The replay itself in `try`/`catch`/`finally`: an error is logged and counts as not done (no disconnect), `IgnoreEvents` is always cleared; "done" only when the module was found and called and the two parts are now in one craft (before, a missing module or a couple refused while spectating returned success and left the weak craft beside the joined one; a seat boarding, which runs through the kerbal's state machine, is not checked) |
| `LmpClient/Systems/VesselCoupleSys/VesselCoupleEvents.cs` | `CoupleComplete` asks for the joined craft's proto (`DelayedSendVesselMessage`, 0.5 s: after the ports are docked); the locks as on `master` |
| `LmpClient/Systems/VesselProtoSys/VesselProtoEvents.cs` | `PartCoupled` sends nothing for a couple replayed from another player's message (`IgnoreEvents` set): the docking player sends it, and a lagging copy would overwrite theirs on the server. Its own send delayed 0.5 s too (the ports, sec. 2); the delayed send goes once per craft, so with `CoupleComplete`'s there is one |
| `LmpClient/VesselUtilities/DockingPortUtil.cs` | Problem 4 (sec. 2): before `FixDockingPortFsmStates` calls a docked port a ghost, it takes the port named by its `dockedPartUId` in the same craft, or its `otherNode`, when that port's own `FindPartnerFromPartTree` finds this one: the check its not-docked branch already makes. Problem 5: a port in "Disengage" whose old partner is known (`otherNode`, or `dockedPartUId` naming a loaded part) is left alone; KSP sets it Ready once the two are apart |

In the fork these are change sets `lmp-cs01` (the #380 fix: the first three files), `lmp-cs02` (problem 4) and
`lmp-cs03` (problem 5); `lmp-cs04` is the wiki copy. Each has a write-up in the fork's own
`CustomCodeDoc/change-sets/` (`lmp-cs01-coupling-disconnect.md` and so on, with a register), written for the public
fork. Each changed file has a two-line `// FORK: lmp-csNN (n) -- ...` / `(see the Fork Change Notes at the end of this
file)` comment at each change and the notes in a footer at its end (style-guide sec. 8.4); the full `lmp-cs01` entry
is in `VesselCouple.cs`. No pull request yet, in the fork or upstream.

In the station's case: the main game logs "not done here", removes the module, stays connected, keeps flying the
station, and about half a second later the docking game's proto (43 parts) replaces its 26-part station in place (made
active again). The station is rebuilt from the docking game's copy of it, which follows the station's own updates and
lags them a little: a station holding still does not notice, a craft under thrust would jump. The docking
game watches the joined station (`OnVesselChange`: another player holds its control lock), as on `master`. Under the
bridge, its dock program has ended; its flying commands are refused while it watches, and it switches to a craft of
its own (cs27). When the station's player leaves it, the watching player takes its controls (`LockReleased`).

## 5. Tests

### 5.1 Without the games (2026-12-04)

| Check | Result |
| --- | --- |
| Built in the same copy that made the installed client (`master` `8550d29`, only `global.json`'s roll-forward different), `dotnet build LmpClient/LmpClient.csproj -c Release` | PASS: 0 errors, the same 3 warnings as the installed build |
| What changes | Only `LmpClient.dll` (`06afa636...`, 689,664 bytes); `LmpCommon`, `LmpGlobal`, `Lidgren.Network`, `CachedQuickLz` byte for byte the installed ones; the server unchanged (client-only) |
| The new code is in it | PASS: the three new log texts are in the new DLL, not in the installed one; the files keep their byte-order marks |
| KSP's handler order (`EventData``3.Fire`) | Read with `CustomCodeBuildScripts/ksp-probe`: counts down from the last handler |
| Independent review, first version (PR #660 fitted to `master`) | Seven findings; five against the PR's lock change and `forceReload`, which led to this version; two left (sec. 8) |
| Independent review, the reworked version | Of the seven: five resolved, two left (LMP's, unchanged: sec. 8); four new points: the station rebuilt from the docker's lagging copy (sec. 4, by design), the rule is "the dominant craft's pilot" (sec. 4), a replay counted done when the couple was refused (fixed), the ports undocked in the proto (confirmed with the probe and the server's copy, sec. 2; fixed by the delayed send) |
| Problems 4 and 5 added (`DockingPortUtil.cs`), built the same way | PASS: 0 errors, the same 3 warnings; `LmpClient.dll` `4d328d00...`, 690,176 bytes (`.../scratchpad/lmp/fix380c/`; `fix380b/`, `444944eb...`, has problem 4 only). Not reviewed yet. In the games: T4 below |

LMP's client code runs only inside the game (KSP's `FlightGlobals`, Unity), and LMP has no client tests, so the
behaviour is tested in the games.

### 5.2 In the games (after the install; each flight on Chris's word)

A universe copy first (`lmp-server/backups/`). Both games on the fixed client. The target is a test craft, not
the station: a small craft with a free port, made type Station so it stays the joined craft as the station would
(the bug doesn't depend on the station, and a failed test then costs nothing built).

| Test | How | PASS when |
| --- | --- | --- |
| T1, the bug | One game flies the station (holding still, no program); the other docks a craft to a free port of it | The station's game stays connected, its log has "not done here" and no "Disconnected", it keeps flying the station, and within seconds shows the joined part count and crew; the docking game watches the joined station; the server's universe has the same, its new ports `Docked (docker)` and `Docked (dockee)`; the station's game can undock the new craft (its Undock shown) |
| T2, nobody on the target | The station's game at the Space Center; the other docks | As before the fix: joined, the docking game flies it; no errors in either log; the server's copy has the new ports docked (it had them as `Acquire` before the fix) |
| T3, one game alone | A dock between two craft of one game, with the other game connected and elsewhere | Joined in both games; the other game's locks unchanged |
| T4, a Clamp-O-Tron Shielded | A craft docks by a Clamp-O-Tron Shielded (the Dynawing's nose port), then a few minutes with the clock jumps | No "Clearing ghost docked state" for that port in either log; the pair stays `Docked (docker)` / `Docked (dockee)` in the games and on the server; it undocks |
| T5, an undock across a clock step | Undock a craft and let it drift apart slowly (no RCS) through at least one "Adjusted time" step | No "Clearing stale cross-vessel" for the two ports while they are in "Disengage"; they go Ready only once apart; no second "Docking to vessel" |

## 6. The install (when Chris says)

Both games closed (KSP loads its DLLs at start). The fixed DLL is in the session scratchpad
(`.../scratchpad/lmp/fix380c/LmpClient.dll`, with problems 4 and 5; `fix380/` and `fix380b/` are earlier builds); the old one goes
to each game's `_aside/`, outside `GameData`:

```sh
FIX=<scratchpad>/lmp/fix380c/LmpClient.dll
for G in KSP KSP-LMP2; do
  P=~/Projects/SourceCode-Personal/$G/GameData/LunaMultiplayer/Plugins
  mkdir -p ~/Projects/SourceCode-Personal/$G/_aside/lmp-8550d29
  cp -p $P/LmpClient.dll ~/Projects/SourceCode-Personal/$G/_aside/lmp-8550d29/
  cp -p "$FIX" $P/LmpClient.dll
done
shasum ~/Projects/SourceCode-Personal/KSP*/GameData/LunaMultiplayer/Plugins/LmpClient.dll   # 4d328d00... in both
```

To go back: copy `_aside/lmp-8550d29/LmpClient.dll` back, with the game closed. Both games must have the same client
(a mixed pair is the bug again, in the old game).

## 7. Draft for LMP's issue #380 (a comment; Chris decides and posts)

Offered after T1 passes. In LMP's voice:

```text
Still happens on master (0.30.0, 8550d29), KSP 1.12.5, macOS, two clients on one server. Player A flies a station
(holding its control and update locks); player B docks a module to it. A is disconnected; the server joins the two
craft, and B watches the joined craft until A has dropped.

A's log:
  [LMP]: Killing vessel <module>. Reason: Received a vessel remove message from server
  [LMP]: Received a coupling against our own vessel! We own the Dominant vessel
  [LMP]: Error handling message type ...VesselCoupleMsgData. Details: System.NullReferenceException
    at VesselCouple.AfterCouplingEvent ()
    at VesselCouple.ProcessCouple (VesselCoupleMsgData msgData)
    at VesselCoupleMessageHandler.HandleMessage (...)
  [LMP]: Disconnected, reason: Error handling message type ...VesselCoupleMsgData ...

Three problems:
1. VesselCoupleMessageHandler skips DoVesselChecks on purpose (a couple against our own vessel), but
   ProcessCoupleInternal starts with "if (!VesselCommon.DoVesselChecks(vesselId)) return false;", false for a vessel
   whose locks are ours, so it returns before _dominantVessel is set; AfterCouplingEvent still runs and calls
   _dominantVessel.MakeActive() on null (or on the vessel of an earlier coupling).
2. Even without the crash A would never get the joined vessel: in B's game CoupleComplete runs before
   VesselProtoEvents.PartCoupled (KSP fires the last-added handler first, and VesselCoupleSystem is enabled after
   VesselProtoSystem), and it releases the weak vessel's locks, so PartCoupled finds B owning neither vessel and sends
   nothing.
3. Where PartCoupled does send, it runs inside Part.Couple, before ModuleDockingNode's FSM sets the docked states
   (on_capture_docker/dockee run after DockToVessel returns), so the server gets the ports as "Acquire" /
   "Acquire (dockee)" until a later send.

#660 fixes the queued ProcessCouple(), but the crash above is in the static ProcessCouple(VesselCoupleMsgData); and
its forced locks reach the local lock store too late for PartCoupled, so (2) remains. A fix that keeps the current
rule (whoever controls the vessel docked to keeps it, the docker spectates): both entry points guarded and the statics
cleared before each couple; CoupleComplete asks for a delayed send of the joined vessel (DelayedSendVesselMessage,
0.5 s, as PartUndocked does), and PartCoupled's send is delayed the same way; PartCoupled skips couples replayed from
a message; the replay in try/finally so an error neither disconnects nor leaves IgnoreEvents set, and counted done
only when the parts are in one vessel. <link to the branch, when Chris says>. Tested: <T1 to T3 results>.
```

## 8. Left, and not known yet

- **The Klaw replayed in another game** (LMP's, on `master` too): `ProcessCoupleInternal` looks for the grapple module
  on the weak part and passes `ProtoPartSnapshot`s to `ModuleGrappleNode.Grapple`. With this fix an error there no
  longer disconnects (the joined craft comes by proto instead), but the replay is not done. A Klaw grab of another
  player's craft (cs29) is untried under LMP.
- **A Klaw ship grabbing another player's craft**: the reviewer reads KSP's `Grapple` as making the grabbed craft
  active before it couples, which would leave the grabbing player watching and LMP's couple patch refusing the couple.
  Not checked in the game.
- **A player flying the weak craft when the dominant one is not in their game** (another time, not loaded): the weak
  craft is removed under them (LMP's, unchanged).
- **A seat boarding** is sent as `Other`, not `Kerbal` (`CoupleComplete` looks for `KerbalEVA` on the seat's part):
  LMP's, unchanged; the replay's `Part.Couple` handles it.
- Both games detecting the same dock at once (each flies one of the craft): not seen; not changed.

## History

| Date | Change |
| --- | --- |
| 2026-12-04 | The fork's changes named `lmp-cs01` to `lmp-cs03` (and `lmp-cs04`, the wiki copy), each with a write-up in the fork's `CustomCodeDoc/change-sets/`; their long comments in the code cut to two-line `FORK:` markers, and the notes moved to a footer in each of the four files (Chris's new rule, style-guide sec. 8.4). Comments only: the code lines are as built in `4d328d00...`. |
| 2026-12-04 | Problem 5 from the Dynawing's undock (09:52): the fixer forced both disengaging ports to Ready at the next clock step and they docked again; fixed (a disengaging port left to KSP), built (`4d328d00...`, 0 errors), not reviewed; test T5. The clock steps explained (`TimeSyncSystem`, KSP's physics step limit 0.04 in both games). |
| 2026-12-04 | Problem 4 from the Dynawing's dock (the second game's log): LMP's port fixer clears and recovers a Clamp-O-Tron Shielded at every unpack (no `referenceAttachNode`); fixed in `DockingPortUtil.cs`, built (`444944eb...`, 0 errors), not reviewed; test T4. |
| 2026-12-04 | Problem 3 seen again with one player (the Power Module's dock, server copy 07:02), put right by a manoeuvre node added and removed (07:04); the crew pod pair's "Docked (same vessel)" port and F29. |
| 2026-12-04 | The second review: five of seven resolved, four new points; the ports' undocked state in the proto confirmed (the probe: `SetupFSM` docks after `DockToVessel`; the server's step 2 copy: `Acquire`), so both sends delayed 0.5 s; a replay counted done only when the parts are in one craft; the rule worded as "the dominant craft's pilot". Built (`7ed28e23...`), 0 errors. |
| 2026-12-04 | Reworked after the independent review: PR #660's lock change and `forceReload` dropped (sec. 3); the second bug found (the joined craft never sent, sec. 2) and fixed by sending it from `CoupleComplete`; replays guarded; built (`06afa636...`), 0 errors. Second review asked for. |
| 2026-12-04 | Written: the case from both games' logs (copies kept), the cause read in LMP's code at `8550d29`, PR #660 read (`3dd685fc`), the first fix in the LMP fork (PR #660 fitted to `master`, uncommitted), built and checked offline; the tests and install planned; the draft for #380 (Chris, form `Mac-1203-db49`, answers 2 and 3). |
