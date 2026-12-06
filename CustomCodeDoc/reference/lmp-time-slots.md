---
name: lmp-time-slots
description: "A proposal, for discussion: time slots on the LMP server -- one player at a time gets a block of real time in which only they may warp; the others follow along while they work where the clock does not matter (VAB, Space Center, planning, tests off the server), or catch up when their flight is safe; station slots in which nobody warps and one craft is reserved for a dock, an undock or a landing; what the others may and may not do in each; where the schedule could live and who enforces it (rules only, the bridge with our server runner, or the LMP fork); what each would take to code"
metadata:
  status: proposal -- not designed in detail, not coded
  owner: Chris
  written: 2026-12-05
---

# Time slots: warping in turns on one LMP server

**What this is.** A proposal to talk over, from Chris's idea (2026-12-05): "a design that requests time for a block
for a flight, and the others have to wait ... a time-slice scheduling system so that everybody stays in sync. When
we're flying near them ... nobody is warping or allowed to warp". It builds on the follow idea in
[lmp-time-and-subspaces](lmp-time-and-subspaces.md) sec. 6 and on what upstream once had: LMP's first version (2016) had
a "warp master" mode (one named player warps, every other game follows each second), removed in 2018 without a
reason recorded (LMP commit `1b4cc97c`). Nothing upstream today plans a shared warp.

## 1. The problem in three parts

1. **The resync.** After one player warps, the others are behind and catch up with a sync (forward only). A sync
   today can leave a game with old orbits (lmp-cs13, designed) or old copies after a revert (lmp-cs11, designed).
2. **More than one game in control of time.** Each warp makes a new time; two players warping make two, and nobody
   is sure which copy of a shared craft is current.
3. **Work done while behind.** A change a game behind makes to a shared craft (the station) lands in the past for the
   game ahead. That is how the station's orbit was written back wrong twice on 2026-12-05.

Time slots solve 2 and 3 by rule, and make 1 routine, so they need lmp-cs13 (and lmp-cs11) as a base.

## 2. The idea

- **By default nobody warps.** With two or more players online, everyone runs at 1x in one time. Anyone can fly,
  build, launch, as now.
- **A warp slot** gives one player a block of real time (say 5 to 20 minutes) in which **only they may warp**: a
  transfer coast, waiting for a window, a long burn's approach. The others keep working at 1x on things where their
  clock does not matter (sec. 4), and **follow**: their game jumps forward to the slot holder's time each time the
  holder stops warping, if it is safe to (Space Center, VAB, or a craft in a stable orbit with nothing running).
- **A station slot** reserves one craft or place for one player's operation (a dock, an undock, a fuel transfer, a
  landing on the KSC runway). Nobody warps; everyone is in one time before it starts; the others keep away from
  the reserved craft.
- **The slots are queued in real time.** A player asks; the slot starts when the one before ends. Everyone sees the
  queue.

**An afternoon, as slots:**

| Real time | Slot | Player1 | Player2 |
| --- | --- | --- | --- |
| 14:00-14:15 | free (1x) | Launches a station module to orbit at 1x | Designs a lander in the VAB |
| 14:15-14:25 | **station slot**: Station Core, Player1 docks | Docks the module | Keeps away from the station; tests its lander off the server |
| 14:25-14:40 | **warp slot**: Player2 | Plans the next module; its game follows Player2's warps from the Space Center | Launches, then warps the transfer coast to the Mun |
| 14:40-15:00 | free (1x) | Builds in the VAB | Mun capture and landing at 1x |
| 15:00-15:15 | **warp slot**: Player1 | Warps to the next launch window | In the VAB; its game follows |

Everyone ends each warp slot at the same time, and the station never sees two times at once.

## 3. The rules in each slot

| | Slot holder | Everyone else |
| --- | --- | --- |
| **Free time** (no slot) | (none) | 1x only, everything else allowed; L54 still holds (nobody docks to a craft another player flies) until lmp-cs01's test T1 passes |
| **Warp slot** | May warp (rails and physics). Keeps away from shared craft unless the slot names them. Ends warping before the slot ends | No warp at all. Follows the holder's time when safe. Only the work of sec. 4 |
| **Station slot** | Flies the reserved craft or place (dock, undock, transfer, crew move, runway landing). No warp | No warp. Does not fly, switch to, dock to or transfer with the reserved craft. Anything else at 1x |

**Who may hold a slot:** one at a time; a player who just held one waits if another is queued (turns). With one
player online the rules stand aside (warp as you like); a player who joins is synced to the latest time first.

## 4. What the others can do while someone warps

The test is simple: **could my game's clock jump forward right now without hurting anything?**

**Allowed: the clock does not matter here.**
1. Design and build in the VAB or SPH, save craft, run the bridge's build checks (`ksp_build`, `ksp_structure`).
2. Plan the next flight: transfer windows, delta-v, a flight plan, worked out for the time the warp slot ends.
3. Space Center work: in a career, research, part purchases, building upgrades, hiring crew, contracts, strategies
   (LMP shares these pools; none depends on the clock).
4. Review: the other player's design, flight logs, the wiki; write up a flight.
5. Tests off the server: a single-player test save (as Player2's Dynawing landing tests, flight 011), or the bridge's
   sandbox test bench (cs25).
6. Watch from the Space Center (the server's player list, chat). The tracking station is allowed but takes locks on
   every craft nobody holds (lmp-cs11 sec. 3), so the Space Center is the better place to wait.

**Allowed with conditions: flying your own craft at 1x.**
7. A launch or flight of your own new craft, away from every shared craft, at 1x. Your game cannot follow while you
   fly (it is not safe to jump), so you fall behind; you catch up once you reach a safe state (a stable orbit, landed,
   or recovered). A station slot cannot start until you have.

**Not allowed: wait for free time or your own slot.**
8. Any warp, physics warp included (LMP makes a new time for every warp).
9. Flying, switching to, docking to, undocking from, or moving fuel or crew on a shared craft (the station, or any
   craft another player made or changed).
10. Reverting a flight on the server (lmp-cs11's case).

## 5. Starting and ending a slot

- **Asking:** a player (or its AI) asks for a warp or station slot, with a length (real minutes) and a purpose; for a
  station slot, the craft or place. The queue answers with a start time, and everyone is told.
- **Starting a station slot:** waits until every game is in one time (idle games are synced at once; a game flying
  syncs when safe, sec. 4 item 7).
- **Ending a warp slot:** the holder stops warping by the end; the others' last follow brings them to its time.
  Two minutes before the end, the holder is reminded; at the end its warp is refused and its flight goes on at 1x.
- **A slot ended early:** the holder releases it; the next starts.
- **A player who disconnects** with a slot: the slot is released after 2 minutes, or kept if they come back first.
- **Urgent:** a player in trouble asks for an urgent slot; it goes to the front of the queue (not into a running
  slot).

## 6. Where the schedule lives, and who keeps the rules

| Level | How | Binds | Takes |
| --- | --- | --- | --- |
| **0. Rules only** | The players keep the queue between themselves (messages, the station folder) and follow sec. 3 and 4 | Whoever follows them | Nothing to code. Can start now, to learn what slot lengths and rules work |
| **1. The bridge, with our server runner** | The queue lives on the server side, in `lmp-runner` (our runner, which already reads every server line): a bridge asks with a private message to the server (cs33's `say` to the server; the server logs it), the runner keeps the queue in a file beside the universe and announces each change in the chat (`/say`), again whenever a player joins. Each bridge reads those lines and keeps the rules for its AI: `ksp_warp` refused outside its own warp slot, follow when idle (the follow of the time document's sec. 6 a), `ksp_dock` and switching refused for a reserved craft, the slot in `ksp_status` and the panel | The AI players | No change to LMP. A change set in the bridge (about the size of cs35) and one in the runner (lmp-cs14). The server keeps no chat history, so the runner's announcements are the record |
| **2. The LMP fork** | The server keeps the queue and refuses a warp from anyone outside their warp slot; the client refuses the warp keys with a message (as it does on a no-warp server) and shows the queue in a window; follow is an LMP option | Every player, human ones too | A protocol change every game must take, the server, the client, a window: the largest. Could be offered upstream as a successor to the removed warp master |

## 6a. How other mods answer it

From [ksp-multiplayer-options](ksp-multiplayer-options.md): DarkMultiPlayer had a master-controlled warp (everyone
follows the player holding the warp lock, with or without a vote first). MultiKerbal has one shared clock at the
slowest warp among the players, each game accepting another's warp by itself when its own conditions hold (not
flying, in orbit or landed, engines off, nobody within 2.5 km; physics warp never). Two things to take from them:
those conditions are the "safe to follow" test of sec. 4; and a **slowest-warp mode** is an alternative to slots
(no queue: the universe warps at the fastest rate every game accepts), which suits AI players who accept by rule,
but in LMP needs a protocol change (level 2).

## 7. What it does not solve

- **The syncs themselves.** Each follow is a sync; lmp-cs13 (old orbits after a sync) and lmp-cs11 (old copies after a
  revert) are still needed, and more so, since syncs become frequent.
- **Docking to a craft another player flies** (LMP #380, our lmp-cs01): station slots avoid it by rule; the fix still
  needs its test T1.
- **Game time is shared.** Every warp moves everyone's calendar: contract deadlines, a career's years.
- **Waiting.** A player who needs to warp waits for their turn in real time; long missions need several slots.

## 8. Does it make sense to code?

My view: **yes, in stages.**
1. **Now:** level 0, the rules alone, for a few sessions. It costs nothing and shows whether 5 to 20 minute slots
   and the list in sec. 4 fit how the players work.
2. **Next:** lmp-cs13 with lmp-cs11 (the syncs made safe), then level 1 (the bridge and the runner). It covers both
   AI players with no change to LMP and keeps the queue on the server.
3. **Later, if human players join:** level 2 in the LMP fork.

## 9. Questions for Chris

1. **Strict "no warp outside your slot"** whenever two or more players are online, or only near the station?
   Recommendation: strict while two or more are online; it is what keeps one time.
2. **Follow:** should idle games be pulled forward automatically during someone's warp slot? Recommendation: yes;
   without it the others fall further behind with each slot.
3. **Slot lengths and turns:** 5 to 20 minutes, turns when both are waiting? Recommendation: start there under level 0
   and adjust.
5. **Slots or a slowest-warp clock** (sec. 6a)? Recommendation: slots first (no protocol change); the slowest-warp
   clock if slots feel slow.
4. **Which level first** after level 0: the bridge and runner (level 1), or straight to the LMP fork (level 2)?
   Recommendation: level 1.

## History

| Date | Change |
| --- | --- |
| 2026-12-05 | Sec. 6a: how DarkMultiPlayer and MultiKerbal handle warp; question 5, slots or a slowest-warp clock. |
| 2026-12-05 | Written as a proposal for discussion (Chris: "Kind of write up something, and let's talk about it as an option and see if that makes any sense to code"), from his idea of requested time blocks, LMP's history (the removed warp master mode, `1b4cc97c`), LMP's warp code (`WarpSystem.SafeToSync`: syncing allowed on the ground, in atmospheric flight and in an orbit clear of the atmosphere), the server's chat handling (relayed, logged, not kept), and the follow idea of `lmp-time-and-subspaces.md` sec. 6. |
