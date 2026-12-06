---
name: cs41-forced-sync-in-the-bridge
description: Change set cs41 -- the bridge's side of the LMP fork's lmp-cs16 (the master keeps time) -- the agent told when LunaMultiplayer moves its clock forward (how far, why, what to re-read), told while a move waits and why, the bridge's own reasons not to move now given to LMP as a veto (a flight plan, an autopilot program, an open throttle), a snapshot of the universe before and after (cs42), and later every bridge warp path routed through the master's grant
metadata:
  status: draft
  owner: Chris
  written: 2026-12-06
---

# cs41 -- The bridge and the forced sync

**What this is.** The bridge's half of lmp-cs16. LunaMultiplayer (with lmp-cs16) now moves a game's clock forward
when the server orders it, at the game's next safe moment. Every agent must know when that happened, because
everything it was tracking (a craft's position, a station's pass, a burn's time) is now at a different moment. Chris,
2026-12-06: "We have to inform the AI bridge that this force of a warp happened, which will cause all of the events to
be different. Hence, why the request right before for a list of all of the items in space might be useful, as there
would be a delta."

**What this is not.** The bridge does not decide or apply a sync: LMP does (lmp-cs16 sec. 5; Chris, form
`linuxai01-1205-e41b` answer 6: "the LMP server to force all of the syncs ... the bridge only notified"). The bridge
reports it, and tells LMP when the agent is in the middle of something LMP cannot see.

| | |
| --- | --- |
| **Change set** | `cs41` |
| **Status** | `PHASE A CODED, NOT TESTED` (2026-12-06): `src/AIBridge/Api/MultiplayerForcedSync.cs` (new) with `Multiplayer.cs` 1.7.5, `NavApi.Wait` and the `ksp_multiplayer` text; compiled, uncommitted. The veto (sec. 2 item 1 and sec. 2.1 items 1 and 5), the report with what the jump broke (item 3, 2.1 item 4), `forced_sync` in status (item 2), cs42's snapshots before and after (item 4). **Under review** (Chris, form `linuxai01-1206-8c42` Q3): sec. 2.2, what happens in every case. Not yet: holds visible to all (2.1 item 3, phase B) |
| **Touches (planned)** | `src/AIBridge/Api/Multiplayer.cs` (the veto, the report, the status), `src/AIBridge/Api/UniverseApi.cs` (cs42's snapshots), `mcp/ksp_mcp.py` (`ksp_multiplayer` text, the event's wording), the wiki's Multiplayer page |
| **Related** | LMP fork: lmp-cs16 (its `ForcedSync` class: `Vetoes`, `HasPending`, `DeferredBecause`, `AppliedCount`, `LastAppliedSeconds`, `LastAppliedReason`); [cs42](cs42-universe-inventory.md) (snapshots and the delta); cs27 (the bridge's LMP checks by reflection); F41 (clock jumps counted) |

## 1. What the bridge does today

`Multiplayer.WatchClock` already notices a jump of the game's clock of 2 s or more and writes "the game's clock jumped
+3087 s (a LunaMultiplayer sync to another player's time)" in the flight log and the panel. It cannot tell a forced
sync from a player's own Sync, does not say why, does not say what to re-read, and LMP cannot ask it whether now is a
bad moment. `UnsafeToJump` (the bridge's check before its own `ksp_multiplayer sync`) already knows the bridge's
reasons: a flight plan running, an autopilot program, an open throttle, a suborbital path, a periapsis in the air.

## 2. Phase A (with lmp-cs16 phase A, for the first tests)

1. **The veto.** At start, under LMP with lmp-cs16, the bridge adds a function to LMP's `ForcedSync.Vetoes` (by
   reflection, as cs27 reads LMP): it returns the bridge's own reason not to move now, or nothing. The reasons:
   a flight plan running (its coast or wait step would see the clock jump), an autopilot program, the throttle open.
   LMP already refuses the physical ones (suborbital, engines, RCS, approach); the bridge adds what only it knows.
2. **Waiting.** While LMP holds an order (`HasPending`), `ksp_status` and `ksp_multiplayer status` say so:
   `"forced_sync": {"waiting": true, "ahead_s": 312, "because": "a flight plan is running (coast to apoapsis)",
   "since": "2 min"}`. The agent can finish its step, or end it, knowing the move will follow.
3. **The report.** When LMP applies one (`AppliedCount` goes up), an event reaches the agent with its next reply
   and in `ksp_events`: "Your clock was moved forward 312 s by the master (Player2 moved time forward). Re-read
   your craft and targets; what changed: `ksp_universe delta from=<snapshot>`." The flight log and the
   flight recorder get a `forced_sync` event with the seconds and the reason. `WatchClock`'s line for that jump
   names it as a forced sync.
4. **The snapshots** (with cs42): the bridge takes a universe snapshot when an order first arrives (before) and
   right after it is applied (after), labelled `before-forced-sync` and `after-forced-sync`.
5. **The master.** The master's bridge (cs36) logs every forced sync it applies, with its snapshots, so the Main
   Server's agent can answer "what happened at UT x".

## 2.1 Player1's review (2026-12-06), adopted

1. **A node or a wait target inside the jump is vetoed.** LMP passes the jump's size; the bridge vetoes when the
   flown craft has a manoeuvre node, or the agent is in `ksp_wait until` a UT, between now and now + the jump (a
   stable orbit with the engines off passes every physical rule, so only the bridge sees it). Needs LMP's veto to
   take the jump's seconds: `Func<double, string>` (lmp-cs16 change, before the first test).
2. **Two kinds of reason.** *Unsafe* (an open throttle, `ksp_dock` or `ksp_land` running): never jumped. *Would spoil a
   plan* (a flight plan's coast step in a stable orbit, a node 40 minutes away): falls under phase B's 10-minute hold,
   so one long plan cannot block the master forever. Phase A treats both as a veto.
3. **Holds visible to everyone**: `ksp_multiplayer status` shows each player's hold ("flight plan (coast to apoapsis),
   2 min"); needs the hold sent to the server (phase B).
4. **The report says what the jump broke**: "your node at UT 431,900 is now 212 s in the past", "your `ksp_wait`
   target passed", "your target Fuel Depot 01 is now 3.1 km away (was 226 m)".
5. **LMP's small clock steps stay quiet**: no event and no snapshot for jumps under 60 s (tonight's 36 steps of 3 to 4 s
   were frame-rate catch-ups); `WatchClock` keeps its line for them.
6. Tests F5 (a node 120 s ahead, a 600 s order: vetoed) and F6 (`ksp_dock` running at 50 m: vetoed by the bridge and by
   LMP's 200 m rule).

## 2.2 What happens in every case (for Chris's review)

Chris, form `linuxai01-1206-8c42` Q3: "What if the LMP on the Player1 KSP client does a sync and the client is working
on a ship design, will they lose their design? We need to know each event and what happens."

**How it works, in one line.** The server tells a game that is behind to move its clock forward (lmp-cs16). The game
keeps the order and checks once a second whether it is safe now. When it is, the clock moves forward in one step,
exactly as LMP's own **Sync** button does today. Nothing is reloaded, saved or reverted: only the game's time
changes, and everything in space is moved along its orbit to that time.

**What a move never touches.** A ship being designed in the VAB or SPH, saved craft files, the save itself, the
crew roster, funds, science and reputation already earned, the player's camera and controls.

**What a move does change**, as if the player had time-warped that long: day and night, where every craft is on its
orbit, contract deadlines (one may expire, new offers may appear), kerbals' rest and respawn timers, labs and
converters on other craft (they catch up when next loaded), manoeuvre nodes and alarms that fall inside the jump.

Who checks: **LMP** = the LMP fork's own rule, in every game with lmp-cs16; **Bridge** = the AI Bridge's veto
(only in games with the bridge). "Moves" = the order is applied at once; "Waits" = held until the reason clears, and
the player sees a screen message ("Waiting to move forward 312 s: an engine is firing"), repeated each minute.

| # | Where the player is, doing what | What happens | What happens to their work | Who | Expected / test |
| --- | --- | --- | --- | --- | --- |
| 1 | **VAB or SPH, designing a ship** (saved or not) | Moves | **The design stays as it is**, parts, staging and all: it lives in the editor, not in game time. Only the clock in the corner changes. An unsaved design is still unsaved, as before | LMP | Expected (LMP's Sync button is allowed in the editor today, the same path); **test F7** |
| 2 | VAB or SPH, the moment **Launch** is pressed (the scene is loading) | Waits until the craft is on the pad, then rule 5 | The launch happens normally; the move follows on the pad | LMP (new, 2026-12-06) | Test F8 |
| 3 | Space Center, any building (Mission Control, R&D, Astronaut Complex, Administration) | Moves | Nothing lost. An open contract list may refresh; a contract may expire if its deadline fell inside the jump | LMP | Expected |
| 4 | Tracking Station | Moves | Every craft shown at its new place | LMP | Expected |
| 5 | On the pad or runway, still (before launch) | Moves | The craft stays where it is; the sun may have moved | LMP | Expected |
| 6 | Landed or splashed, still (a base, a parked rover, a lander) | Moves | Stays where it is | LMP | Expected |
| 7 | Landed and **moving** (a rover driving, a plane taxiing, > 0.5 m/s) | Waits | Nothing changes until it stops | LMP | Expected |
| 8 | **Flying in the atmosphere** (a launch, a plane, re-entry, a parachute descent) | Waits until landed or in a stable orbit | Nothing changes mid-flight | LMP | Expected; test F4 |
| 9 | Suborbital (a hop, a coast to apoapsis before circularising), or escaping | Waits | As 8 | LMP | Test F4 |
| 10 | In orbit, periapsis inside the atmosphere or below the ground | Waits | As 8 | LMP | Expected |
| 11 | **In a stable orbit, coasting**, nothing firing | Moves | The craft jumps along its orbit (same orbit, a later point). Nodes and alarms inside the jump: see 12 and 20 | LMP | Test F1 |
| 12 | Stable orbit with a **manoeuvre node** inside the jump | Bridge games: waits until the node is done or deleted. Games without the bridge: moves, and the node is left in the past | The bridge's agent keeps its burn; a human player without the bridge would have to re-plan | Bridge | Test F5 |
| 12b | Stable orbit, **rendezvous coast with no node yet** (after the transfer burn, before the match): the set target's closest approach, under 10 km, inside the jump plus 2 minutes | Bridge games: waits until the match node is placed (then row 12) or the craft are close (then row 15) | The rendezvous is never jumped past (Player2's review A1, flight 015) | Bridge | Test F11 |
| 13 | An **engine or RCS firing** (a burn, translating) | Waits | The burn is never cut short | LMP | Test F3 |
| 14 | **Throttle open** (even with no thrust) | Waits | | Bridge | Test F3 |
| 15 | **Rendezvous or docking**: another craft within 200 m and moving, or within 2.3 km and closing faster than 0.2 m/s | Waits | The approach is never broken | LMP | Test F6 |
| 16 | Docked to a station, or parked beside one and still | Moves | Both move together along the orbit and stay side by side | LMP | Expected |
| 17 | **EVA** off the ground (a spacewalk, a jetpack, a fall) | Waits until back aboard or on the ground | The kerbal is never jumped mid-walk | LMP | Expected |
| 18 | EVA standing on the ground | Moves | Stays where it is | LMP | Expected |
| 19 | **Time warp on** | Waits until the warp stops | The warp itself moves the player ahead; the order may then be already done | LMP | Expected |
| 20 | An alarm (the stock alarm clock) inside the jump | Moves (alarms are not a reason) | The alarm's time is passed at once: it goes off on arrival, or is passed over | none | **Test F9**: which one; if it is passed over silently, the bridge's report will list it |
| 21 | Watching another player's craft (spectating) | Waits | | LMP | Expected |
| 22 | Bridge: a **flight plan** running (`ksp_flight_plan`) | Waits until it ends | Its coast and wait steps are never broken | Bridge | Test F2 |
| 23 | Bridge: an **autopilot program** running (`ksp_ascent`, `ksp_dock`, `ksp_land`, `ksp_execute_node`, `ksp_eva` fly) | Waits | | Bridge | Test F6 |
| 24 | Bridge: `ksp_wait until` a time inside the jump | Waits until the wait ends | | Bridge | Test F5 |
| 25 | The flight scene still loading, or a flight ending (back to the Space Center) | Waits until the scene has loaded | | LMP (new, 2026-12-06) | Test F8 |
| 26 | The game's Esc menu open (paused) | Moves today | To check: whether moving while paused is clean; if not, waiting while paused is one line | LMP | **Test F10** |
| 27 | Connection lost during a wait | The order is dropped | On reconnecting LMP puts the game in a subspace as it does today, and the server orders again if it is behind | LMP | Expected |
| 28 | The master (headless, at the Space Center) | Moves at once, always | The master is never behind (lmp-cs16 sec. 3) | LMP | Test F1 |

**What the player is told.** Waiting: the screen message with the reason, each minute; with the bridge, also
`forced_sync.waiting` and `because` in `ksp_multiplayer status`. Moved: a screen message ("Moved forward 312 s to the
newest time: Player2 moved time forward"); with the bridge, the event of sec. 2 item 3 for any move of 60 s or more,
with what it broke and the `ksp_universe delta` to read.

**What phase A does not have.** No limit on a wait: rows 7 to 15, 17 and 21 to 25 wait as long as the reason lasts
(phase B adds the 10-minute hold for plan-type reasons, sec. 2.1 item 2, and the control tower's quiet windows). A
human player cannot yet say "not now" by hand (a button is a phase B question).

## 3. Phase B (with lmp-cs16 phase B: one warp at a time)

Every way the bridge warps goes through the master's grant, or is refused with the reason and the queue position
(Player1's review): `ksp_warp`, `ksp_wait` with warp, `ksp_ascent warp=true`, `ksp_execute_node`'s warp to the node,
`ksp_flight_plan` warp steps, `ksp_time`. The bridge reports "warp granted" and "warp done" as events, and a queued
request can be cancelled. Manoeuvre nodes and `ksp_wait until ut` targets are registered with the master as scheduled
events (with a lead time) and removed when done. Written in detail when lmp-cs16 phase B is designed in code.

## 4. Tests

| # | Where | Test | Pass |
| --- | --- | --- | --- |
| F1 | KSP Linux test, the master and one player (both with lmp-cs16), MasterPlayerName set | The player warps 10 minutes and stops | The master moves forward at once; its bridge's event and both snapshots; the delta shows only the player's changes |
| F2 | the same | The master's order arrives while the player runs a flight plan's coast step | The player's `ksp_status` shows `waiting` with the plan as the reason; the move follows when the plan ends |
| F3 | the same | The player's throttle open | Waits; moves after the throttle is closed |
| F4 | the same | The player on a suborbital path (LMP's own rule) | Waits; moves once in orbit |
| F5 | the same | A manoeuvre node 120 s ahead, an order of 600 s | Waits (the bridge's veto); moves after the node is deleted |
| F6 | the same | `ksp_dock` running at 50 m from a target | Waits (the bridge's program veto and LMP's 200 m rule) |
| F7 | the same, the player in the VAB with an **unsaved** design of 20+ parts | Another player warps 10 minutes | The clock moves; the design is unchanged (part count, staging, the craft name), still unsaved; launching it works |
| F8 | the same | The order arrives as Launch is pressed; and again as a flight is ended | Waits through the load; moves on the pad (or at the Space Center) |
| F9 | the same | A stock alarm 5 minutes ahead, an order of 10 minutes, in a stable orbit | Note whether the alarm goes off or is passed over |
| F11 | the same | A target set, closest approach 3 km in 4 minutes, no node, an order of 600 s | Waits with "the closest approach to ... is 240 s away"; moves after the match node is placed and burned |
| F10 | the same | The Esc menu open in a stable orbit when the order arrives | Note whether the move is clean (the craft on its orbit, the game unpauses normally) |

## 5. Questions for Chris

1. The bridge's veto (flight plan, autopilot program, open throttle) in addition to LMP's own rules? Recommended: yes.
2. Snapshots before and after every forced sync (cs42)? Recommended: yes.
3. Phase B's list of warp paths routed through the grant (sec. 3) as part of cs41? Recommended: yes, when lmp-cs16
   phase B is coded.

## History

| When | What |
| --- | --- |
| 2026-12-06 06:37 AM | Player2's review (A1, B1 to B5) received; A1's open piece coded: a rendezvous coast with no node is vetoed (the set target's closest approach under 10 km inside the jump plus 2 min; `MultiplayerForcedSync.cs` 1.1.0, compiled); row 12b, test F11. The rest of the review to fold in. |
| 2026-12-06 06:28 AM | Chris's review (form `linuxai01-1206-8c42` Q3: "will they lose their design? We need to know each event and what happens"): sec. 2.2, 28 cases (the editor's design is kept), tests F5 to F10; LMP made to wait while a scene loads (rows 2 and 25, the LMP fork, uncommitted). Status: under review. |
| 2026-12-06 12:53 AM | Phase A coded and compiled, not tested: the veto (flight plan, program, open throttle, a node or a `ksp_wait until ut` inside the jump), the event of 60 s or more with what it broke (nodes in the past, the wait passed, the target's distance before and after), `forced_sync` in `ksp_multiplayer status`, WatchClock's line left to it. |
| 2026-12-06 12:41 AM | Player1's review adopted (sec. 2.1): the node and wait-target veto with the jump's size, unsafe versus would-spoil-a-plan, holds visible to all, a report of what the jump broke, small steps quiet, F5 and F6. |
| 2026-12-06 12:36 AM | Written, a draft (Chris: "We have to inform the AI bridge that this force of a warp happened"), from lmp-cs16's phase A code (`ForcedSync`) and the bridge's `WatchClock` and `UnsafeToJump`, with Player1's list of warp paths. |
