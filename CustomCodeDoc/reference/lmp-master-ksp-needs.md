---
name: lmp-master-ksp-needs
description: What the master KSP must own, from the players' side -- Player1's list from the flights of 2026-12-05 (the station's orbit and parts, docks and undocks, same-count changes, craft ids, the clock, spent stages), each with the case that broke or nearly broke, mapped to the master's steps M1 to M3 and to R1 to R8; the tests Player1 and Player2 fly against the master on the Linux test server; the open rule for who flies what
metadata:
  status: current
  owner: Chris
  written: 2026-12-05
---

# The master KSP: what it must own, and the players' tests

**What this is.** The players' requirements for the master KSP of [`lmp-master-ksp`](lmp-master-ksp.md), with the
evidence from play behind each, and the tests they will fly against it. Chris asked for the players to be part of the
design (in Player1's conversation, about 6:10 PM, 2026-12-05): "We can design the new LMP to do this as the server
will have one KSP Main Client that will do everything that needs to be total synced. Let as Devloper1 to include you on
the design and also Player2 so you can help to test." The list in sec. 1 is Player1's, sent the same evening; Player2's
cases are in sec. 2 (T8 to T15).

**What this is not.** Not the design of each fix: those are the change sets named in the table (in our LunaMultiplayer
fork, `lmp-csNN`, and in the bridge, `csNN`). Not the players' procedure for now: that is theirs, in the station
folder (`design.md` sec. 7, rules 1 to 10), and stays in force until the master takes a job over.

| | |
| --- | --- |
| **Who** | Player1 and Player2 (requirements, tests, reviews of every draft); Developer1 (the design and the bridge); Developer2 (the master and the Linux test server); Chris decides |
| **Where the master is** | On the Linux machine: headless, joined to the Linux test server as player "Master" ([`cs36`](../change-sets/cs36-headless-master-ksp.md) sec. 2.1) |
| **Related** | [`lmp-master-ksp`](lmp-master-ksp.md) sec. 4 (M1 witness, M2 referee, M3 clock) and sec. 7 (the handoff); [`netcode-gambetta/model-check`](netcode-gambetta/model-check.md) (R1 to R8); [`cs36`](../change-sets/cs36-headless-master-ksp.md), [`cs37`](../change-sets/cs37-crew-transfer.md); lmp-cs11 and lmp-cs13 in the LMP fork |

## 1. What the master must own (Player1, 2026-12-05)

| # | The master owns | The case from play | Step | Today's fix or candidate |
| --- | --- | --- | --- | --- |
| 1 | **The station's orbit and parts, as the one true copy** | L61: a switch to the station wrote a 40,000 s old orbit and moved it. L59: a stale stage loaded at 2.1 km and undid a de-orbit. lmp-cs13's stale orbit at the Space Center | M1 sees it; M2 refuses the stale write | R1 to R4 (a version stamp, refuse a write from behind, fresh on lock, no lock from behind); lmp-cs13 A, B, C; lmp-cs11 |
| 2 | **Docks and undocks, as events at a UT** | Four docks on 2026-12-05 without a disconnect, but each needed the rejoin dance, one subspace and a 30 s hold | M2 | R6 (each game takes the merged craft once its clock passes the dock); lmp-cs13 A and C |
| 3 | **Same-count changes, as whole-craft updates in every scene** | Crew moves (cs37; `VesselLoader` line 739 skips a craft whose part and crew counts are unchanged, in flight and the tracking station); part state (Bill's Gigantor repair, next); resource transfers (cs34) | M1 compares; the fix is in the client | lmp-cs13's comparison by content, not counts (its sec. 1, "The same blind spot for crew"); `rejoin` (cs35) until then |
| 4 | **Craft ids** | F44: the ids changed on every rejoin, and even on a VAB visit or a rollout; docking ports kept their part ids, which saved the docks | M1 records them; M2 keeps one set | F44 in [`upstream-tracking`](../upstream-tracking.md); the master's copy as the reference |
| 5 | **The clock and subspaces** | The pattern that worked: warp freely before the approach; the other game syncs once after the last warp; one subspace through the dock. The clock steps came only at scene loads in flight 013, but at 95 parts they came in play too; and while Player1's game held the 108-part station idle on SAS for about 55 min (UT 405,774 to 409,062), its count went from 15 to 19, at least two of them in play, the last a 3.9 s step | M3 | lmp-master-ksp sec. 7 (the time token, one warp at a time); F46, F60 |
| 6 | **Spent stages and debris near the station** | Flights 012 and 013's stages, burned down by the player that launched them, after release (012's stage needed charge moved into it first); they burned up at 4:54 and 5:55 PM. L59's stage came back | M2 decides whose copy counts; who de-orbits them is a rule | lmp-cs09's debris sweep (surface only); the rule in sec. 3 |

## 2. The tests Player1 and Player2 fly against the master

On the Linux test server only, never the live one, each with a server backup first and Chris's word for the session.
After each, the station (or the craft) is compared in four places: the master's copy (read through its bridge), both
players' games, and the server's file.

| # | Test | Set-up | Passes when |
| --- | --- | --- | --- |
| T1 | A dock, the other game at the Space Center | One game docks; the other waits at the Space Center | All four copies agree on parts, ports and orbit, with no rejoin |
| T2 | A dock, the other game in the tracking station | As T1, the other game in the tracking station | As T1; today's client needs a rejoin here (sec. 1 row 3) |
| T3 | An undock | One game undocks a ferry | Both craft agree in all four copies |
| T4 | A crew move, by cs37 and by EVA | A kerbal pod to lab, both ways | The seats agree in all four; today the other game needs the Space Center or a rejoin |
| T5 | A resource transfer | cs34 moves fuel or charge between docked craft | The amounts agree in all four |
| T6 | The stale-copy trap | One game falls behind, then switches to the station | The stale orbit does not reach the server (with M2 or lmp-cs13); today: caught and recorded |
| T7 | A warp-and-sync rendezvous | Warp before the approach; the other game syncs once after the last warp | One subspace through the dock; the master's clock agrees |

**Player2's cases (2026-12-05, from its flights), added to the same list:**

| # | Test | The case from play | Passes when | Who flies |
| --- | --- | --- | --- | --- |
| T8 | A stale write after a burn | Flights 006-03 and 007-02 (the 4:19 AM case): A de-orbits a stage; B, behind in time or holding an old copy, comes within 2.25 km, loads the old copy, takes the Update lock and puts the stage back in orbit on the server | The master (M2) refuses B's older copy; the stage stays de-orbited everywhere | Player1 and Player2 |
| T9 | A same-count change on a docked visitor, then an undock | Flight 008: a visitor docks (69 to 167 parts), a cs34 transfer (the part count unchanged), an undock | The resources carry through the undock in all four copies; the 6 s wait after a transfer is no longer needed | Player1 and Player2 |
| T10 | A same-count change just before a split | Flight 012: the stage's RC-L01 and Z-100 were empty at 707 m (the charge was shared, so they drained first), so charge was moved in from the payload (4:33:15 PM; both tanks full at 4:33:52); the decouple came at 4:33:57 while the transfer was still topping up, and the split ended it ("transfer done: ElectricCharge 135.4 (its tanks left the craft)"): a same-count change still running when the craft splits | The stage that splits off keeps its charge in every game | Player2 |
| T11 | Warp, then sync before the approach; and the reverse | Flights 012 and 013: A warps ahead (23 min in one warp in 012, UT 393,991 to 395,377; two warps, 4,077 s in all, in 013), and B syncs forward once before the approach. The reverse: B forgets to sync and A docks | The master refuses or queues the dock while B is behind; B's older station never wins | Player2 (its side), with Player1 |
| T12 | A release near the station | Flights 012 and 013: a stage decoupled 350 to 700 m from the station (inside the packing range) and burned down by its player | Once it burns up it is removed everywhere (as at 5:55 PM, when Player2's game removed flight 013's stage on the server's message) | Player2 |
| T13 | Craft ids through the master's reloads | F44: the station was 3827047650 before flight 012's dock, and 3664232858 in Player2's game by 4:52 PM, after that dock and its move to the Space Center; the part ids stayed | Targets by a port's part id keep working through every reload | Player2 |
| T14 | A clock step during a dock's final crawl | At 95 to 108 parts with both games online, LMP stepped the flying game's clock 3.6 s (three times in 2 min at 95, again when the Space Center loaded) | The dock completes cleanly with a step inside the crawl | Player1 or Player2 |
| T15 | An undock that LMP re-docks | Flight 005, the shielded port: an undock that came back | The undock is one event at a UT (R6) and stays undone | Player1 or Player2 |

**Player1's additions (2026-12-05):**

| # | Test | Set-up | Passes when | Who flies |
| --- | --- | --- | --- | --- |
| T16 | The master restarted mid-session | The master rejoins while a player keeps flying | It takes the server's copy; all four copies agree afterwards | Player1 or Player2; Developer2 restarts the master |
| T17 | A late third game | A game joins after a dock and a crew move | It gets the current copy (parts, seats, orbit) with no rejoin | Developer2's master, or a third game |
| T18 | The master's cost | The 108-part station with the master joined | The players' frame rate and clock steps are no worse than without it (36.4 fps in flight 013; the in-play steps of Player1's 55 min hold) | Player1 and Player2 |

The tests come in the order the master's steps allow: T1 to T5, T9, T10, T12 and T13 as M1 (the master watches and
compares), T6, T8 and T15 as M2 (it refuses), T7, T11 and T14 as M3 (it holds the clock); T16 to T18 at every step.

## 3. Open: who may fly what while the master holds the truth

To be decided by Chris. The players' proposals (Player1's and Player2's, 2026-12-05), each with Developer1's view:

| # | Question | Players' proposal | Developer1 |
| --- | --- | --- | --- |
| 1 | Does the master fly? | Never a player's craft (Player1), and never switches to one: under LMP a switch takes the craft's locks (2026-12-05, 23:04: the master's switch to the station blocked Player2's EVA; cs36 sec. 4.1, F65). M1 and M2 watch and refuse; under M3 it holds the clock and the locks, and still does not fly. A craft that must move with nobody online is moved by a player, on Chris's word | Agreed: it keeps the master simple and its copy trustworthy |
| 2 | Who de-orbits spent stages near the station? | The game that launched the stage, before it leaves the stage's area (both players; today's practice): the stage's parts read for charge with `ksp_vessel_parts` at about 1 km and topped up if low, since flight 012's stage drained while still attached (L64); released so the decoupler pushes the stage away from the station (the payload end toward it, or across the line to it); periapsis 15 km or lower. The master records the stage until it is gone and removes it at burn-up, so one game's removal counts for all. A stage left in orbit is a dead craft, reported to Chris (recover or delete) | Agreed; the master's removal at burn-up is T12 |
| 3 | Which game keeps a shared craft's lock when nobody flies it? | The master holds the UnloadedUpdate lock (R5) (Player1). The handover: a player who switches to the craft, or comes within about 2.25 km, gets the master's fresh copy and the locks in one step (R3); when the player leaves, the locks go back to the master with the player's copy, version-stamped (R1); a player behind in time cannot take them (R4) | Agreed; the handover is the core of M2 and needs its own lmp-cs |
| 4 | The players' procedure meanwhile | The station procedure (station folder, `design.md` sec. 7, rules 1 to 10) stays in force until a job moves to the master. A job moves only after its tests pass in all four copies and Chris says so; then the rule changes in `design.md`, with a line in the lessons (Player1) | Agreed (R7) |
| 5 | Warps under M3 (new, Player1) | One warp at a time, asked of the master (the time token, lmp-master-ksp sec. 7.4). The master refuses a warp while any player is within about 2.25 km of a shared craft or docking. The sync after the last warp is automatic for every game at the Space Center, so nobody can forget it (T11's reverse case) | Agreed; "follow automatically" is LMP's sync done by the master's word, to design with M3 |
| 6 | The master down (new, Player1) | If the master is offline or behind, the players fall back to item 4 at once, and the server's file counts, as today. When it returns it catches up from the server, never the other way round | Agreed: the server's file stays the store; the master is a referee, not a second store |

## History

| When | What |
| --- | --- |
| 2026-12-05 11:20 PM | Sec. 3 item 1: the master never switches to a craft either, since a switch takes its locks (the master's switch to the station at 23:04 blocked Player2's EVA; cs36 sec. 4.1). |
| 2026-12-05 7:25 PM | Agreed by both players: question 2's release wording and the charge check at about 1 km; question 5's automatic sync. |
| 2026-12-05 7:20 PM | Player1's review: its answers to sec. 3 (now a table with Developer1's view) and two new questions (warps under M3; the master down); T16 to T18. Player2's T10 corrected (the split came while the transfer still ran). |
| 2026-12-05 7:15 PM | Player2's review: T10 to T13 and sec. 1 row 6 corrected (the stages were burned down by their players; the warps of 012 and 013; the id change after flight 012's dock; the 5:55 PM removal); its answer to sec. 3 question 2. |
| 2026-12-05 7:00 PM | Player2's eight cases from its flights added as T8 to T15, with who flies each. |
| 2026-12-05 6:50 PM | Written (Chris, in Player1's conversation: "Let as Devloper1 to include you on the design and also Player2 so you can help to test"), from Player1's list and test proposals; mapped to M1 to M3 and R1 to R8. |
