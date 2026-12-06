---
name: release-r2-plan
description: "The plan for release r2 of the fork (LunaMultiplayer 0.30.0r2 and the KSP AI Bridge): a spectator button at login and the first roles (full, spectator) in LMP and the bridge, the roles catalogue with each role's rules of engagement (astronaut, mission control, contract administrator and more), contracts and science in co-op career, the upstream fixes worth taking, the agents' requests; what is in, what is not, the order of work and the tests"
metadata:
  status: draft -- for Chris and the team to review and lock in
  owner: Chris
  written: 2026-12-06
---

# Release r2 -- the plan

**What this is.** What goes into r2, in what order it is coded and tested today, and who does what. Written for Chris
and the team (Developer1, Player1, Player2) to review and lock in. r1 (2026-12-06) is the base: both repositories on
one main line, the Mac start crash fixed, our own master server, the release shown everywhere.

**What this is not.** The designs themselves: each item points to its change set, written or to be written.

## 1. In r2

### 1.1 Roles, first step: full and spectator (the headline)

Chris: "a spectator mode button on login. I think that would be very helpful for us to see what's going on."

| # | What | Where | Change set |
| --- | --- | --- | --- |
| R1 | **"Join as spectator"** in LMP's connect window, beside Connect. The game tells the server its role when it connects (an optional field at the end of the handshake, as lmp-cs17's fields: old and new still mix) | LMP client | `lmp-cs20` (new) |
| R2 | **The spectator's game never changes the universe** (LMP's local clean-ups, such as the ghost-docking clean-up of lmp-F15, run only locally and are never sent): it never takes a craft's Control, Update or UnloadedUpdate lock, never sends a vessel or its resources, cannot warp on its own and follows the newest time (lmp-cs16); it can switch to any craft and watch it live, as LMP's spectating does today for one craft | LMP client | `lmp-cs20` |
| R3 | **The server knows each player's role**: the status window's player list shows "spectator"; the server refuses a spectator's vessel, lock and warp messages if any arrive (so a modified client cannot get round it); a setting `AllowSpectators` (default on) | LMP server | `lmp-cs20` |
| R4 | **The bridge knows its role**: `full` (today) or `spectator`. Under LMP it takes the role LMP joined with; without LMP, a setting. `ksp_status` and `ksp_multiplayer status` report it; `ksp_multiplayer connect` takes `role` | Bridge | `cs45` (new) |
| R5 | **The bridge's spectator refuses every changing command** (flying, staging, throttle, nodes executed, warp, docking, EVA, crew moves, contracts, purchases, launches, recoveries) with one clear reason; reading, planning, the camera and switching still work. Switching to a craft nobody flies is safe **when LMP joined as spectator** (R2: no lock is taken); when the bridge is set to spectator but LMP joined as a full player (or without LMP), the bridge also refuses switching to a craft nobody controls, since there the switch would take its locks | Bridge | `cs45` |

A spectator still needs a player name of its own (the server refuses a second connection under a name already on).
The master KSP could later join as a spectator too (cs44 question 7).

### 1.2 Roles: the catalogue and the rules of engagement (designed in r2, coded in r3 and after)

Chris: "if we have the role of astronaut, then they can only control that one ... as we create this for a much wider
audience of people to be able to have fun as a participant of a certain type (which could also include administrators
for the contracts)." Written into cs44 (roles and missions), a table per role of what it may and may not do,
the bridge's commands included:

| Role | May | May not |
| --- | --- | --- |
| **Full** | Everything (today's behaviour) | — |
| **Spectator** | Watch any craft, read, plan | Change anything |
| **Astronaut** | Fly the craft **their own kerbal** is aboard; their kerbal's EVA, repairs, science aboard; move between seats (cs37) | Fly a craft their kerbal is not aboard; contracts; buying |
| **Mission control** | Fly probes; plan nodes and missions for any craft; call go and no-go; keep the rescue plan | Fly a crewed craft |
| **Contract administrator** | Accept, decline and cancel contracts; career spending (tech, parts, buildings) | Fly |
| **Science lead** | Plan and process science, run labs remotely through the astronaut aboard | Fly; spend funds |
| **Server administrator** | The server's commands (kick, ban, settings, backups) | — (a server role, not an in-game one) |

**Rules every role keeps** (Player1's review):

- **The first rule of engagement: save the kerbal.** If a kerbal is in danger and its own player is offline, mission
  control, or any online player, may fly that crewed craft to save it (Chris's first rule: no kerbal dies). The
  override is logged and said in the chat.
- **A combined craft.** When a probe docks to a crewed station, the combined craft is crewed: it is flown by the
  station's commander (an astronaut aboard), not by mission control. When a crewed craft undocks, each part goes to
  the astronaut aboard it, and an uncrewed part to mission control.
- **Changing role** (spectator to full) moves the game to the newest time; the bridge warns when others are behind
  and will not see its changes until they catch up. Whether a role change counts as a rejoin (cs35 sec. 4: Chris's
  word in that player's conversation) is a question for Chris (form `linuxai01-1206-b9d4`).
- **Building does not stop when roles arrive.** Uncrewed station work (as flight 016) is mission control's job ("fly
  probes"); until the roles are coded, the players' building flights run as full or as mission control (Player2).
- **Hiring under LMP.** An LMP game has no applicants (the roster is the server's kerbals only), so "each player is one
  kerbal" needs a way to add kerbals: cs44's way c, `ksp_crew new_recruit` (item A4).

Chris's example: a pilot (astronaut) cannot select contracts. Each player is one kerbal (cs44 sec. 3.1). A real login
(user accounts) comes later; r2's spectator button is the first step "to see how this would all work".

### 1.3 Contracts and science in co-op career

Chris: "how we can work on doing contracts and that being part of the career mode and the science mode."

| # | What | Where | Change set |
| --- | --- | --- | --- |
| C1 | **Shared science, funds and reputation that add up**: each game sends the change, not its total; the server adds it under a lock and echoes the total to everyone; a spend the shared total cannot pay is refused (the race where two players' science overwrite each other) | LMP client and server | `lmp-cs15` (designed in cs38 sec. 3) |
| C2 | **Contracts kept right on the server**: a contract's later state (accepted, completed, failed) never overwritten by an earlier one from another game | LMP server | `lmp-cs15` (cs38 sec. 3 item 5) |
| C3 | **The bridge's contract tools tested in co-op**: `ksp_contracts` list, accept, decline, cancel and objectives, on KSP Career with both players; what the server confirmed in each reply (cs38 sec. 4.2) | Bridge | `cs02`, cs38 |
| C4 | **The career's saves made safe**: the server turned scenarios into text while they could still change (upstream #509), and ran out of memory on very large ones (upstream PR #758) | LMP server | adopt and fix (sec. 1.4) |

Tested on KSP Career (8802) with both players and the master (cs38's tests C1 to C8).

### 1.4 Upstream fixes worth taking (from the review of their 748 issues)

| # | What | Why for us |
| --- | --- | --- |
| U1 | **PR #725: manoeuvre nodes sync again** (one line in `VesselLoader`) | Node changes never reach the other games today; the agents plan with nodes; answers lmp-F12 |
| U2 | **PR #758: scenario out of memory** | Career saves; the server in a capped container |
| U3 | **#509: the scenario save race** | Lost career progress |
| U4 | **#654 with lmp-F13**: craft exploding when a player quits nearby; LMP restarting its threads while the game quits (the master's exit 134 at each stop) | Clean quits for the start-and-stop testing |

Each is a fork change with its own number, and offered back upstream when it is ours.

### 1.5 The agents' requests and our own findings

| # | What | Change set |
| --- | --- | --- |
| A1 | **Lock a tank's flow** (`ksp_resources action=flow`): a docked lifeboat's batteries kept full (Chris's rule: no kerbal dies); LMP already syncs it. Takes a part **or a whole craft** (as `from_craft`) and a resource, so one call locks every battery of a docked lifeboat; `action=list` shows the locked state; the lock survives an LMP reload, an undock and a redock (Player1) | cs39 #13 |
| A4 | **A new kerbal** (`ksp_crew new_recruit`, sandbox and career): made through KSP's roster, sent to the server by LMP like a hire; needed for "each player is one kerbal" | cs44 way c (Chris to confirm) |
| A6 | **Docking speed held** (F46): `ksp_dock` runs up to 7 to 8 m/s mid-approach whatever `speed=` says (flights 010, 012, 016); `speed=` caps the whole approach, and at most about 2 m/s inside 300 m. Station Core's broken Gigantors came from a docking accident: a crewed dock must not depend on braking in time (Player2) | F46 |
| A7 | **Undocking for crew rotation** (cs39 #10): backing off after an undock without guessing axis signs (`ksp_dock undock back_off_m`), and the craft flown after an undock named; with A2, since a rotation undocks a crewed lifeboat (flight 015 re-docked itself on a wrong-way push). With A2 also check lmp-F16's swapped seats | cs39 #10, lmp-F16 |
| A8 | **Heat shields told right**: `ksp_part_info` says a heat shield's decoupler is an omni-decoupler (frees the parts on both sides); `ksp_build` warns when a crewed pod with a heat shield has parts under the shield and no decoupler between (the station's first lifeboat is built so) (Player2) | small |
| A5 | **Locks in `ksp_multiplayer status`**: the locks this game holds, and who holds Control and Update on craft nearby, so players can see T2's "takes no lock" themselves (Player1) | cs45 |
| A2 | **Move kerbals between seats** (`ksp_crew seats`, `transfer`): the crew rotation, and the astronaut role's own tool | cs37 (designed) |
| A3 | **No warnings or errors**: find what asks for `LmpCommon` without a version (the two ADDON BINDER lines); the master server's time zone | lmp-F17 |

## 2. Not in r2

- lmp-cs16 phase B (long warps one at a time, the window warps of a week or a month): r3, with upstream's #744 and
  #715 as input and #752 (the right-click warp) closed.
- The roles beyond full and spectator in code (astronaut, mission control, contract administrator): designed in r2,
  coded from r3.
- User accounts and a real login.
- The scale test with 10 to 15 headless players.
- The Mac start-crash pull request to upstream: opened when Chris says (it does not wait for r2).

## 3. Today: the order of work

| Step | What | Who |
| --- | --- | --- |
| 1 | r1 everywhere: KSP Co-op and KSP Career on `lmp-runner:r1`, both Macs on r1, the master on r1; tag `r1` | Developer2, Developer1 |
| 2 | This plan reviewed and locked (Chris's form) | Chris, the team |
| 3 | U1 (#725) and A1 (the flow lock): small, coded first | Developer2 |
| 4 | R1 to R5: the spectator, LMP and the bridge | Developer2 |
| 5 | cs44: the roles catalogue and rules of engagement written out; the players review it | Developer2, Player1, Player2 |
| 6 | C1 to C4: contracts and science (the largest piece; may run into tomorrow) | Developer2 |
| 7 | Build r2 here; test on KSP Linux test (8801) with the master and both Macs: spectator join, the refusals, nodes synced, the flow lock; then KSP Career for contracts and science | Developer2, Developer1, Player1, Player2 |
| 8 | Roll out r2 (the same window procedure as r1); tag `r2` | Developer2, Developer1 |

**Test joins.** Every join of a player's game to KSP Linux test and KSP Career needs Chris's word in that player's
conversation (cs35 sec. 4); the plan asks him for one yes covering the r2 test joins on 8801 and 8802, so the tests
do not stall.

A step that is not ready waits for r3; r2 ships what passed its tests (Chris: a new rN "every day ... or even more").

## 4. Tests for r2 (on 8801 first)

**Kerbal safety.** Every test runs on KSP Linux test (8801) against a copy, never on KSP Co-op, whose station is
crewed (Jeb, Bill, Bob) with the docked lifeboat. Before a spectator ever joins KSP Co-op: a universe backup and Chris's
word.


| # | Test | Pass |
| --- | --- | --- |
| T1 | A Mac joins as spectator: Player2's game under a second name (e.g. `Player2-obs`, typed in the connect window) while Player1 flies; later the Linux master | Its status window says spectator; the server's player list too; it watches Player2's craft live |
| T2 | The spectator switches to a craft nobody flies (the station, the depot) | It watches; it takes no lock (server log, and A5); the craft is not sent from it: no RELOADED for it in the other games' `VesselSyncLog` (lmp-F15) |
| T3 | The bridge in the spectator's game: a flying command, a contract accept, a warp; and the bridge set to spectator in a full player's game, switching to the station | Each refused with the reason (the switch too, in the second case); reads and plans work |
| T4 | A node placed in one game | Shows with its delta-v in the other (U1) |
| T5 | The flow lock on a docked tank (8801's copy) | The tank keeps its charge through an orbital night (the craft in the planet's shadow, a few minutes of game time, warp allowed), not a real one; the other game shows it locked; still locked after a rejoin |
| T6 | Two players earn science at once on KSP Career | The total is the sum, in both games and on the server (C1) |
| T7 | Contracts accepted and completed in one game | The same state in the other and on the server (C2, C3) |
| T8 | Every start and join | No new error or warning against Developer1's baseline of today's r1 lines (2 ADDON BINDER, lmp-F16's seat warnings, StrutConnector at launch, LMP's time adjustments at scene loads, the DiscoveryInfo sanitiser): any new line fails |
| T9 | Both Macs start within 10 s of each other, 3 times (lmp-F14's crashes clustered there) | No crash; the Patched times noted. First pair passed 2026-12-06 09:02 (8 s apart) |
| T11 | Bill's repair rehearsed on 8801's copy: EVA, fly to the part (cs40 and its F67 hold, both in r1), repair, board again | Done on the copy before any EVA on KSP Co-op (Chris's rule) |
| T12 | Docking with A6: from rest at 200 m and at 400 m | Never above the `speed=` cap; at most about 2 m/s inside 300 m |
| T10 | A game quits from flight near the station (8801's copy), not from the Space Center (U4, #654) | Nothing near it breaks or explodes in the other game |

## History

| When | What |
| --- | --- |
| 2026-12-06 09:08 AM | Player2's review folded in: A6 docking speed (F46), A7 undocking for crew rotation (cs39 #10, with lmp-F16), A8 heat shields, lmp-F15 in R2 and T2, T11 (Bill's repair rehearsed on 8801; cs40 is in r1), T12 (docking speed), building under roles. |
| 2026-12-06 09:05 AM | Player1's review folded in: the rescue override as the first rule of engagement, who flies a combined craft, changing role, hiring (A4), locks shown (A5), the flow lock per craft and kept through reloads, T10 (quit near the station), one yes for the test joins. |
| 2026-12-06 09:03 AM | Developer1's review folded in: who spectates in T1 (a second name, then the master); R5 made consistent with R2 (switching is safe under LMP's spectator role, refused otherwise); tests on 8801 only; T5's night is an orbital one; T8 against a baseline; T9, concurrent starts. |
| 2026-12-06 09:01 AM | Written (Chris: "send me the details on what our plan is for r2 release ... a spectator mode button on login ... create the roles and the KSP AI bridge ... contracts ... career mode and the science mode ... lock in what we're going to do for R2 today"). |
