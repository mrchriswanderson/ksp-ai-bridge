---
name: netcode-gambetta-model-check
description: "Checks whether LunaMultiplayer and our designs (lmp-cs01, lmp-cs11, lmp-cs13, the time slots, the master KSP) follow each recommendation of Gabriel Gambetta's 'Fast-Paced Multiplayer' series, G1 to G9, with Yes, Partly or No and the gap; maps Player1's eight station-sync recommendations R1 to R8 of 2026-12-05 onto them; ends with the order that closes the gaps"
metadata:
  status: current -- review, nothing coded from it yet
  owner: Chris
  written: 2026-12-05
---

# Do we model Gambetta's design? (G1 to G9)

**Short answer:** we follow him on everything a single game does: its own craft flies at once, others are drawn
slightly in the past, and orbits are extrapolated. We don't follow him on the two things that make his model safe:
**one authority that holds the true state** and **versions that tell a client how old its copy is**. Every station
problem of 2026-12-05 came through those two gaps. LMP also adds something he doesn't cover: players at different
times (subspaces).

Rating: **Yes** = modelled; **Partly** = some of it, or only in our designs; **No** = not modelled.

| # | His recommendation (note) | LMP today | Our designs | Rating |
| --- | --- | --- | --- | --- |
| G1 | **One authority holds the true state** (01) | No. The server stores whatever the games send; it cannot simulate (no KSP in it, deliberately: LMP 0.29.2 notes "The server runs headless and cannot reference the KSP assembly"). Authority moves between games with the locks. | lmp-cs13 B4 makes the server keep the newer orbit. The [master KSP](../lmp-master-ksp.md) would be a real authority for time, orbits and craft copies. | **No** (Partly with lmp-cs13 B) |
| G2 | **Assume a client's data may be wrong** (01) | Partly: the server checks the Control lock before a removal and a part-count change; it takes any proto otherwise. | lmp-cs13 B3 and B4 (older positions and orbits refused); Player1's R2 and R4. | **Partly** |
| G3 | **Act on your own input at once** (prediction, 02) | Yes: each game flies its own craft with KSP's physics. | | **Yes** |
| G4 | **Number the updates; the client knows which ones the server has seen** (reconciliation, 02) | No. No craft copy carries a version; the sync compares ids; a same-count copy is "unchanged" (the UnchangedEarlyOut). | lmp-cs13 compares epochs (orbit time) as a stand-in. Player1's R1 is the real fix: a stamp per craft. | **No** (Partly with lmp-cs13) |
| G5 | **Wait for the server on what can't be undone** (02) | Partly: a dock is applied in the docking game first and sent. | lmp-cs01: the target's game waits for the server's copy of the dock. Player1's R6 extends it: every game takes the merged craft once its clock passes the dock's time. | **Partly** |
| G6 | **Interpolate others in the past** (03) | Yes: 0.25 to 2.5 s behind, 50 ms updates near players. | | **Yes** |
| G7 | **Extrapolate only what moves predictably** (dead reckoning, 03) | Yes, and orbits suit it perfectly: on-rails craft are placed by Kepler at your time. Fails only when the orbit itself is old (the stale copies). | lmp-cs13 A and C update the old orbit. | **Yes** (input not always fresh) |
| G8 | **Judge precise acts from the actor's view** (lag compensation, 04) | Yes in effect: the docking game decides; the others take the result. | The time slots' station slot (target still, nobody else near) removes the need. | **Yes** |
| G9 | **One timeline** (the whole series assumes it, 05) | No: subspaces by design. The MASTER warp mode (one clock) was removed in 2018 (1b4cc97c). | [Time slots](../lmp-time-slots.md) level 2; the [master KSP](../lmp-master-ksp.md) M3. | **No** |

## Player1's recommendations (R1 to R8) against him

Player1, 2026-12-05, after the two stale-station cases (relayed with Chris's words "it really is about who the
server allows to update the files and where in time and space they are"). Player1's principle, "write authority =
lock AND time", is G1 and G4 in one line.

| R | Player1's recommendation (shortened) | His idea | Where it lands |
| --- | --- | --- | --- |
| R1 | A version stamp per shared craft at the server | G4, the sequence number | New, in lmp-cs13 (server; shown by `/vessel info` and the bridge) |
| R2 | Refuse a write from a game behind the craft's stamp | G2 | Partly lmp-cs13 B1 and B3; the full guard needs R1 |
| R3 | Fresh on lock: the server sends its copy before the new holder's writes count | G4, reconcile before acting | New, client side: a one-craft sync before a switch (the server's `HandleVesselsSync` already sends what a client lacks) |
| R4 | No Control or Update lock for a game behind the stamp | G1 and G2 | New: a refusal at the server's `LockSystem.AcquireLock`, a message in the game, a refusal in the bridge |
| R5 | UnloadedUpdate locks only for the game at the newest time or the last writer | G1 | New, server side; the master KSP would be that game |
| R6 | A dock as an event at a UT; each game takes the merged craft once its clock passes it | G5 | lmp-cs13 A and C, with LMP's time gating |
| R7 | Our procedure until the code is in | | Kept by Player1 and Player2 now (one keeper, the keeper away before a dock, backup and L61, hold 30 s, rejoin, one subspace) |
| R8 | The last few versions of each craft, so one bad write can be undone | G1's history, as in his part IV | New; an lmp-runner candidate; a rollback needs a restart or a command, and Chris's word |

## What closes the gaps, in order

1. **lmp-cs13** (written, awaiting Chris's three answers): fixes the stale orbits that G7 depends on, and the server
   starts to refuse older data (G2). Needed by every later step, the master KSP included (it would be an LMP client
   and get the same stale copies).
2. **Versions** (R1, then R2, R3, R4): G4. A stamp per craft makes "how old is my copy" a number, and the server can
   refuse writes and locks from behind.
3. **An authority** (G1): either the server keeps more (R5, R8, lmp-cs13 B) or a [master KSP](../lmp-master-ksp.md)
   holds the true state and answers the bridge's questions.
4. **One timeline** (G9), only if wanted: the master KSP's clock, or the time slots' level 2. Until then the time
   slots' rules (level 0, a procedure) keep both games on one timeline near the station.

## History

| Date | Change |
| --- | --- |
| 2026-12-05 | Written with the five notes; Player1's R1 to R8; the master KSP (Chris's idea of the same day) added under G1 and G9. |
