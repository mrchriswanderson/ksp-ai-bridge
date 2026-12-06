---
name: cs37-crew-transfer
description: Change set cs37 -- moving a kerbal between the seats of the flown craft from the bridge -- ksp_crew seats (every crewed part, who sits where, and the craft each part came from before a dock) and transfer (KSP's own Transfer Crew path, CrewTransfer, with the game's checks, events and the IVA respawn), refused while spectating or without LunaMultiplayer's lock, with the multiplayer caveat in its reply
metadata:
  status: current
  owner: Chris
  written: 2026-12-05
---

# cs37 -- Moving a kerbal between seats of the flown craft

**What this is.** A design for two new `ksp_crew` actions, in flight, on the craft being flown: `seats` lists every
crewed part with who sits where and the craft each part came from before a dock; `transfer` moves one kerbal to
another part of the same craft as the game's Transfer Crew button does, through the game's own `CrewTransfer` class,
so the game's checks, its events (which LunaMultiplayer listens to) and the IVA respawn all happen as for a click.

**What this is not.** Not a move between two craft that are not docked (that is an EVA: `ksp_eva`). Not boarding from
EVA (`ksp_eva board`, already there). Not a change to LunaMultiplayer: the cure for the other games' stale seats is
lmp-cs13's (sec. 2.3).

| | |
| --- | --- |
| **Change set** | `cs37` |
| **Status** | `IN PROGRESS` (2026-12-05): this design, written on Chris's request; coding and installing wait for his word |
| **Touches (planned)** | Ours: `src/AIBridge/Api/CrewSeats.cs` (new: `crew_seats`, `crew_transfer`), `src/AIBridge/Api/CrewApi.cs` (registers them; cs09), `src/AIBridge/Api/ResourceApi.cs` (its "craft each part came from" grouping made shareable; cs34), `src/AIBridge/Api/Multiplayer.cs` (cs27: `crew_transfer` among the commands refused while spectating, the lock check, the warning). Upstream's: `mcp/ksp_mcp.py` (`ksp_crew` gets `seats` and `transfer`, under cs09's marker) |
| **Upstream** | Not offered yet; a transfer without LunaMultiplayer is useful to everyone, so a version without the multiplayer parts could be |
| **Related** | [`cs09`](cs09-crew-roster-and-hiring.md) (`ksp_crew`), [`cs34`](cs34-resource-transfer.md) (the same grouping and part names), [`cs27`](cs27-multiplayer-lmp.md) and [`cs35`](cs35-multiplayer-connect.md) (the spectating refusal, `rejoin`); lmp-cs13 sec. 1 "The same blind spot for crew" in our LunaMultiplayer fork |

## 1. Why (Chris and Player1, 2026-12-05)

Bob had to move from the station's Mk1-3 pod to its new lab (MPL-LG-2) after flight 013 docked it. The bridge has no
way to do it, so Chris clicks Transfer Crew by hand while Player1's game holds the station. Chris, in Player1's
conversation, about 6:00 PM: "Can we write up the ability for this to happen in the code in the KSP AI Bridge? And tell
the DEvlopers (Developer1 and Devloper2)". Player1's request, which this design follows: `seats` and `transfer`, the
game's own rules and events, the multiplayer caveat in the reply, and tests in single player first. The main use to
come is a crew swap between a docked ferry and the station: docked craft are one craft to the game.

## 2. What the game and LunaMultiplayer do (read in their code, 2026-12-05)

### 2.1 Transfer Crew in KSP 1.12.5 (`Assembly-CSharp.dll`, with `ksp-probe`)

1. The crew dialog's Transfer button (`CrewHatchController.OnTransferBtn`) fires `GameEvents.onAttemptTransfer`; unless a
   listener sets `overrideTransfer`, it calls `CrewTransfer.Create(srcPart, crew, onDismiss)`.
2. `Create` runs `PartItemTransfer.Setup`: it walks **the source part's own vessel** and lists each part as valid or
   semi-valid (`CrewTransfer.IsValidPart` and `IsSemiValidPart`: `CrewCapacity` above 0, a free seat
   (`protoModuleCrew.Count < CrewCapacity`), and `crewTransferAvailable`). It then fires
   `onCrewTransferPartListCreated` (source, valid, semi-valid), takes the control lock `itemTransfer`, highlights the
   parts and posts the instruction on screen.
3. Picking a part (`OnPartSelect`) fires `onCrewTransferSelected` with a `CrewTransferData` whose `canTransfer` a
   listener may set false; if still true, `MoveCrewTo(part)`.
4. `MoveCrewTo`: `srcPart.RemoveCrewmember(crew)`, `part.AddCrewmember(crew)` (the first free seat), the screen message
   "<name> moved to <part>", `onCrewTransferred` (crew, from, to), `Vessel.CrewWasModified(from vessel, to vessel)`
   (each `RebuildCrewList`, then `onVesselCrewWasModified`), `ActiveVessel.DespawnCrew()`, and a frame later
   `waitAndCompleteTransfer`: `ActiveVessel.SpawnCrew()` and `Dismiss`, which frees the lock.

So the stock game has **no path or hatch rule** for Transfer Crew: any crewed part of the same craft with a free seat,
docked parts included. No stock code listens to `onAttemptTransfer`, `onCrewTransferPartListCreated` or
`onCrewTransferSelected` (`uses:` in the probe): they are the hooks mods use to add rules (Connected Living Space, for
one). `crewTransferAvailable` is false on an external command seat (`KerbalSeat.OnStart`). `Part.AddCrewmemberAt(crew,
seat)` exists for a chosen seat; the button never uses it. The expansions ship no DLL of their own (Making History's and
Breaking Ground's code is in `Assembly-CSharp.dll`), so the `uses:` search covers them: no other listener (Developer2,
2026-12-05, on the Linux game's copy).

**Why through `MoveCrewTo`, not a bare `RemoveCrewmember` and `AddCrewmember`:** the two events it fires have stock
listeners (Developer2's `uses:` search). `onCrewTransferred`: `Vessel.Awake` (each vessel subscribes itself),
`KerbalPortraitGallery`, `UIPartActionWindow`, `InternalSpaceOverlay`, `CelestialBodyTransfer`, the contracts'
`AcquireCrew`, and Making History's mission tests `TestKerbalBoarded` and `TestKerbalRescue`.
`onVesselCrewWasModified`: `ModuleKerbNetAccess`, the contracts' `CrewTraitParameter`, Making History's
`TestTakeKerbal`, and LunaMultiplayer (sec. 2.2). A shortcut would leave the portraits, contracts and missions behind.

### 2.2 LunaMultiplayer (our fork, `LmpClient/Systems/VesselCrewSys`)

`VesselCrewSystem` listens to `onVesselCrewWasModified`; `VesselCrewEvents.OnCrewModified` sends the whole craft to the
server ("Crew modified") **only if this game holds the craft's UnloadedUpdate lock**. A game flying the craft holds it;
a game watching it (spectating) does not, and its change would stay in its own game.

### 2.3 What the other games do with it (the blind spot)

Found on 2026-12-05 (lmp-cs13 sec. 1): the receiving game's `VesselLoader` skips a craft whose part count and crew
count are unchanged (`UnchangedEarlyOut`, line 739), so a seat change is **dropped by a game in flight or in the
tracking station**, while a game at the Space Center or in an editor takes the new copy whole. Until lmp-cs13 compares
the crew by name and seat, the other players wait at the Space Center during a move, or `rejoin` (cs35) before
touching the craft.

## 3. What the bridge will do

### 3.1 The actions (`ksp_crew`)

| Action | Params | Answers |
| --- | --- | --- |
| `seats` | none | Every part of the flown craft with seats: id, title, seats taken of seats, who sits there (name, role, level), whether the game lets crew move into it (`crewTransferAvailable`), and the craft it came from before a dock (cs34's grouping by the docking ports' `DockedVesselInfo`). Also free seats in all. Read only, allowed while AI control is paused |
| `transfer` | `kerbal` (a name), `to` (a part id, name or title, as `ksp_part_action` takes; or a craft name from `seats`, accepted only when that craft has exactly one part with a free seat), `from` (optional: only to check where the kerbal is) | The game's path, as the button: `onAttemptTransfer` fired with `CrewHatchController.fetch` and refused if a listener sets `overrideTransfer` ("a mod handles crew transfers"); `CrewTransfer.Create` for the kerbal's part; the target looked up in its `validParts` (so a mod's pruning counts); `onCrewTransferSelected` fired with a `CrewTransferData` and its `canTransfer` obeyed; then `MoveCrewTo`. An async call that answers once `PartItemTransfer.Instance` is null again (the IVA respawned, `Dismiss` done, the lock freed), with a timeout of a few seconds: the kerbal, the part left, the part entered, every crewed part's seats now, and the multiplayer note (sec. 3.3) |

The game's screen message ("Bob Kerman moved to ...") shows as for a click, and the bridge's panel gets one line.
`transfer` is a command that changes the craft: refused while AI control is paused, logged in the activity, and in
flight plans only as a step of its own.

### 3.2 Refusals (each with the reason, before anything moves)

- Not in flight, no craft flown, or the flown craft is a kerbal on EVA.
- No kerbal by that name aboard the flown craft (the reply lists who is aboard); `from` given and the kerbal elsewhere.
- No part matches `to`, or it is the kerbal's own part; or `to` is a craft name that two of the docked craft share
  (two docked craft can share a name), or a craft with more than one part with free seats (Station Core has the
  Hitchhiker's four and the lab's two, so "the first" might not be the one meant; Player1): the reply lists the
  candidate parts with free seats, by id and title.
- A mod takes crew transfers over (`overrideTransfer` set after `onAttemptTransfer`).
- The target is not among the game's valid parts: no seats, full (the reply names its crew), or
  `crewTransferAvailable` false; or a mod removed it from the list or set `canTransfer` false ("refused by the
  game or a mod").
- Another transfer is running (`PartItemTransfer.Instance` set: the player's own dialog, for one).
- Time warp on rails (the game moves no crew then).
- In multiplayer, another player in flight within about 2.25 km of the craft (Player2): their game has it loaded with
  the old seats, and a switch or a dock of theirs would write the old seats back. Refused unless `confirm: true`,
  with the player named.
- In multiplayer: spectating (`crew_transfer` joins the commands `Multiplayer.Refusal` refuses while watching another
  player's craft), or this game does not hold the craft's UnloadedUpdate lock (read by reflection, as cs27 reads
  LMP; the move would not reach the server).

A refused or failed transfer always `Dismiss`es the `CrewTransfer` it made, so the `itemTransfer` control lock never
stays behind.

### 3.3 Multiplayer note in the reply

When connected, the reply adds: the change was sent with the craft (LMP's own log line, "Crew modified"), and the
caveat of sec. 2.3. If another player is online and not at the Space Center (cs33's `players_online`, what each is
doing), it says so by name: "<player> is in flight: their copy keeps the old seats until they rejoin
(`ksp_multiplayer rejoin`)". A player behind in time (a lower subspace) is named too: they take the change only once
their clock passes it, on top of the same-count drop (Player1). A player in flight near the craft is a refusal, not a
warning (sec. 3.2). If LMP stepped this game's clock during the move (its `clock_jumps` before and after: the IVA
respawn on a big craft can give a long frame, and LMP steps the clock when frames pass `PHYSICS_FRAME_DT_LIMIT`), the
reply says so (Player2). A warning only, never a refusal: a player in flight far away is no danger to the move.

## 4. How it will be tried (on Chris's word, after the code)

1. **Single player, headless** (Developer2 offered the master KSP on the Linux machine, so the tests stay off the
   players' games; the master is joined to the Linux test server, so these use a local save after `ksp_multiplayer
   disconnect`, or a second game folder, never the test server's universe unless Chris says so; `KSP.log` read for
   exceptions after each step, since `CrewTransfer.Create`'s highlights, screen messages and input lock are the parts
   most likely to differ with no renderer; M0's crewed launch already spawned IVAs headless without one): a sandbox save, a craft with a pod and a lab built with `ksp_build`; `seats`; pod to lab; a
   full target refused; a kerbal not aboard refused; then two craft docked and a move across the docking port. Each
   checked in the save file afterwards: the kerbal's `crew =` line under the new part, as a hand transfer leaves it.
2. **The same on the Mac** in the `aibridge-test` save with the graphics on: the portraits change, the IVA respawns,
   the screen message shows; Chris's look.
3. **On the server**, with a backup first: the first use is Bob, pod to lab, on the station; the move by the bridge
   from the game that flies the craft, the other game at the Space Center (not the tracking station, sec. 2.3); the
   moving game's `clock_jumps` read before and after; the crew lines in the server's copy checked by Developer1; the other game's seats after its
   `rejoin`; and, once the master is joined, all four copies compared (the master, both games, the server's file:
   T4 of [`lmp-master-ksp-needs`](../reference/lmp-master-ksp-needs.md)).

Compiled in both variants and `bridge_check.py --offline` before any install; the install as every install (Chris's
yes, both games closed or "clear", no flight).

## 5. Wiki (with the install)

- `wiki/AI-Guides/bridge-tools.md`: the Crew row gets `seats` and `transfer`; a trap row: a crew move is a same-count
  change, so the other games wait at the Space Center and then rejoin.
- `wiki/Multiplayer.md`: the same caveat, beside the dock and undock advice.
- `wiki/Tools-and-autopilots.md` and `wiki/Playing-a-career.md`: `ksp_crew`'s new actions where the tool is listed.
- `Home.md`'s build line and `CHANGELOG-wiki.md`, as for every install.
- The station procedure is the players' (the station folder): Player1 and Player2 add the note there themselves.

## 6. Steps, on Chris's word

1. Code (Developer1), compile both variants, the offline checks; Developer2 reviews.
2. The package to the Linux machine (rsync, `ksp-dev2`); the headless tests (Developer2).
3. The Mac test in `aibridge-test`; then the install in both games with the wiki.
4. The first use on the station, with a backup, as sec. 4 item 3.

## 7. Questions for Chris

1. `to` naming a docked craft as well as a part: yes or parts only? Recommended: yes, but only when that craft has
   exactly one part with a free seat (Player1's note); otherwise refused with the candidates listed.
2. A `seat` number (the game's `AddCrewmemberAt`), which the button never offers? Recommended: no, as the button.
3. Single-player tests on the Linux master first (Developer2), then the Mac? Recommended: yes.
4. ~~Bob now: Chris's click as planned, or wait for cs37?~~ Answered 2026-12-05, about 7 PM (Chris, in Player2's
   conversation: "Can we move forward without the move of Bob?"): the move is off for now; Bob stays in the Mk1-3 pod,
   the station unchanged (108 parts). A first use for cs37 when it comes.

**The players' answers (2026-12-05):** Player2 and Player1: question 1 yes, with the one-part rule; question 2 no;
question 3 yes.

## History

| When | What |
| --- | --- |
| 2026-12-05 7:35 PM | Player2's review (approved, four notes): a neutral example for a shared craft name (no Dynawing is docked now); a player in flight within about 2.25 km refuses the move unless `confirm: true`; the clock step during the IVA respawn read and reported; Bob as the first use with the other game at the Space Center. The players' answers to sec. 7. |
| 2026-12-05 7:25 PM | Player1's notes (Player2 agreeing): a craft name as `to` only when it has one part with free seats; a player behind in time named in the reply; the four-copy check in the server test. |
| 2026-12-05 7:10 PM | Developer2's review: the expansions checked (no DLLs; no other listener); why `MoveCrewTo` (the stock listeners of `onCrewTransferred` and `onVesselCrewWasModified`); `onAttemptTransfer` and `overrideTransfer` honoured; the answer when `PartItemTransfer.Instance` is null, not after a frame count; an ambiguous craft name refused; the headless tests on a local save. |
| 2026-12-05 6:40 PM | Written, a design (Chris, in Player1's conversation: "Can we write up the ability for this to happen in the code in the KSP AI Bridge?"), from Player1's request; the game's Transfer Crew read with `ksp-probe` (`CrewHatchController.OnTransferBtn`, `CrewTransfer.Create`, `IsValidPart`, `OnPartSelect`, `MoveCrewTo`, `waitAndCompleteTransfer`), LMP's `VesselCrewEvents.OnCrewModified`, and cs34's grouping. |
