---
name: ksp-multiplayer-options
description: "The ways to play KSP 1 together besides our LMP setup, and advice for building a station together, noted for the co-op and station-building review (Chris, 2026-12-05): DarkMultiPlayer's warp modes (master-controlled warp with or without a vote), MultiKerbal's single shared clock (the slowest warp among the players, with conditions under which each game accepts another's warp), its vessel ownership, lending and co-pilot, turn-based shared saves, and telemetry mods; what each says about time, docking and shared careers, and what we could borrow"
metadata:
  status: current -- notes for a review, not a design
  owner: Chris
  written: 2026-12-05
---

# Ways to play KSP 1 together, for the co-op review

**What this is.** Notes Chris asked for (2026-12-05: "Note this wiki and below as we review the multipay option to
make it beter for co-op and station building"), from the KSP wiki's Multiplayer page and an AI overview he pasted,
checked against each project's own pages where marked. They feed [lmp-time-slots](lmp-time-slots.md) and the
co-op plan.

**The KSP wiki page** (<https://wiki.kerbalspaceprogram.com/wiki/Multiplayer>) could not be read here: the site
answers automated reading with a bot check. Its content is not summarised below; read it in a browser.

**The pasted overview** (an AI summary, not checked unless marked): KSP has no official multiplayer; on PC there are
mods (LunaMultiplayer, DarkMultiPlayer, MultiKerbal); consoles do not take mods; KSP 2's planned multiplayer never
came. Other ways: shared saves passed back and forth, and mods that let others follow a flight (Telemachus, Kerbal
LiveFeed, Kermageddon).

## 1. The options

| Option | Time and warp | Docking and shared craft | Shared career | Notes |
| --- | --- | --- | --- | --- |
| **LunaMultiplayer (LMP)**, ours | Subspaces: each player warps alone and others sync forward; or no warp at all. Its "warp master" mode (one player warps, all follow) was removed in 2018 | Locks per craft (Control, Update, UnloadedUpdate); our fork's lmp-cs01 for docking to a flown craft | Career and Science modes share funds, science, reputation, tech, science subjects, contracts (one game generates offers), milestones, upgrades, part purchases; not tourist or rescue contracts | What we run: our fork, the bridge's cs27, cs33, cs35, our runner |
| **DarkMultiPlayer (DMP)**, checked in its README | Six modes: MCW_FORCE (you take a warp lock, everyone follows you into warp, all sync to the subspace you make when you stop), MCW_VOTE (the same after a vote), SUBSPACE (the default, as LMP), NONE; MCW_LOWEST (the lowest common warp) and SUBSPACE_SIMPLE (one future only) were never implemented. Its author advised MCW_VOTE or SUBSPACE; every mode rests on subspaces | (Not checked) | (Not checked) | LMP grew out of it; older, KSP 1.12.0 |
| **MultiKerbal**, checked in its README | **One shared clock**: the universe runs at the slowest warp among the players at the Space Center, the tracking station or in flight. Each player sets when their game accepts another's warp by itself: up to a maximum rate, and only when every condition they tick holds ("not flying, vessel in orbit or landed, engines off, no other vessels within 2.5 km"); after 30 s to 10 min away from the keyboard it accepts up to that rate whatever the conditions; physics warp is never accepted by itself; or it refuses. Nobody is ever in the past, so quicksave, quickload and revert are off | Each craft has an owner (private, shared or public access); an owner can hand over, give away, or lend a craft or an EVA kerbal (the borrower can fly it, not destroy, recover or delete it). Within 2.2 km a free craft's physics is taken over by your game, so ports meet as in single player. A pilot can name a co-pilot whose controls add to theirs | Science mode (science, tech, experiments) and career (also funds, reputation, parts, upgrades, contracts) shared, marked experimental; contract offers per player, an accepted contract belongs to all, the first to complete it is paid; hiring and deaths shared | MIT. "Early but playable" (0.2.0, protocol 6). KSP 1.12.x; the server needs .NET 10. Joining by a short code through a relay when a direct link fails; the default relay is the project's own, at a DuckDNS name; **game traffic is not encrypted** |
| **Shared saves, in turns** | One player at a time; no clock problem at all | Whatever the save holds | One career, passed on | No live play together |
| **Telemetry mods** (Telemachus, Kerbal LiveFeed, Kermageddon) | (Not multiplayer) | (None) | (None) | Others watch a flight. We have a Telemachus fork (cs26, the remote view) |

## 2. What we could borrow for co-op and station building

1. **MultiKerbal's conditions for accepting a warp** answer the question of the time-slots proposal's sec. 4 ("could
   my game's clock jump forward right now?"): not flying, in orbit or landed, engines off, nobody within 2.5 km;
   physics warp never; an away-from-keyboard rule. They suit the bridge's follow (each AI ticks them by default).
2. **A slowest-warp mode as an alternative to slots.** Instead of a queue, every warp is agreed continuously: the
   universe warps at the fastest rate every game accepts. DMP's author called the plain form unworkable ("you'd never
   be able to warp if even 1 person does not want to"); MultiKerbal makes it work with the automatic acceptance above.
   For AI players, who can accept by rule, it may beat a queue. In LMP it would need the warp mode of the time
   document's sec. 6 (b), a protocol change.
3. **No past at all.** MultiKerbal turns off quicksave, quickload and revert so nobody falls behind. LMP already blocks
   quickload; reverts are lmp-cs11's case.
4. **Ownership and lending.** A station owned by the team with shared access, a craft lent for one flight: clearer
   than LMP's locks for "who may fly the station now", and close to the station slots of the proposal.
5. **A co-pilot.** One player flies, another adds controls: for AI players, one could fly while the other watches the
   docking camera and calls corrections.

**Switching mods is not proposed.** Our bridge and fork are built on LMP (the joins, the server tools, the fixes), and
MultiKerbal is young and unencrypted. Its ideas can be borrowed; it is MIT, so code could be too, with its notice.

## 3. Advice for building a station together (pasted by Chris, 2026-12-05)

An AI-written piece of advice ("Building a space station in co-op ... you have to follow a few specific rules to
keep the station from exploding or glitching into deep space"), noted point by point against what the two players
and the bridge do now. Its sources were not given; "KSP Forums" is named for the first point.

| The advice | What we do | Gap, or what to take |
| --- | --- | --- |
| **Modular construction**: nobody builds one craft together in the VAB; divide the modules, launch each on its own timeline, assemble by docking | Done so: Player1 the core's hub B2 and power modules, Player2 the fuel pod and the crew module; the port plan agreed between them (2026-12-05: crew module, lab, visitors, service tank on B2's ports) | None |
| **The sync check**: before a rendezvous both players at the same time (LMP's Sync button) | The same rule (the bridge's `ksp_multiplayer sync`, its "behind" warning), plus the L61 orbit check against the server's copy before each dock, and a backup | Same time is not always enough: a game can keep a station's old orbit through a sync (lmp-cs13). Until that is coded: rejoin after another player's dock before flying the station (2026-12-05) |
| **The docking danger zone**: two players each flying one of the two craft that dock can crash a game or disconnect a player | Lesson L54 and LMP issue #380, our fork's lmp-cs01 (built, installed; its test T1 of this case not yet run) | None; T1 when the players can |
| **The safe docking method**: one player flies; the other parks the module and turns off its RCS and SAS | The target is flown by nobody (L54); the docking game's `ksp_dock` does all the work | New detail: **the target's SAS and RCS off**. Moot for a target nobody flies (KSP does not run SAS on a craft not flown), but lmp-cs01's T1 plan has the target's pilot hold SAS on: compare, or try both |
| **Hosting**: run LMP's server yourself, or rent one (two hosts named) | Our own server in Docker under our runner (lmp-cs05, lmp-cs07), with backups on request | None |
| **Station mods** (Stockalike Station Parts Redux, Near Future Technologies, by CKAN); the server and every player with the same mod list | Stock parts and our own AIB-1; LMP's mod control (`LMPModControl.xml`) refuses parts the server does not list | A mod means both games, the server's mod control and the bridge's part lookups changed together; and the frame rate is already 32 to 42 fps with both games and an 84-part station on one Mac. Chris's choice, later |

## 4. Background: how client-server games stay in step (Gabriel Gambetta), and what it means for LMP

Chris asked (2026-12-05) for a section on Gabriel Gambetta's series "Fast-Paced Multiplayer" and what we can do
with it. The series in brief, then LMP against it, then what we could change.

**The series in five ideas:**

1. **An authoritative server** (part I): "Always assume the worst"; the server alone runs the game, clients send
   inputs and show results ("the game state is managed by the server alone"). The cost is the round trip: a
   plain version "may make games quite unresponsive".
2. **Client-side prediction and server reconciliation** (part II): the client applies its own inputs at once; each
   input has a sequence number, the server says which it has processed, and the client resets to the server's
   state and replays the rest. For things hard to undo, wait: "you shouldn't actually update the health of the
   character until the server says so."
3. **Entity interpolation** (part III): others cannot be predicted, so they are shown slightly in the past,
   between two known states: "the user's player is seen in the present and the other entities are seen in the
   past." Dead reckoning (extrapolating) works only for motion that is predictable, as of a ship at sea.
4. **Lag compensation** (part IV): for a precise act (a shot), the server rebuilds the moment the player saw and
   judges the act there; the target can be hit just after taking cover, accepted as the lesser unfairness.
5. **The live demo**: the three toggles under lag; prediction and reconciliation help only your own entity,
   interpolation is what smooths everyone else's.

**LMP against it:**

| Idea | In LMP | Where it hurts us |
| --- | --- | --- |
| Authoritative server | **Not so.** KSP's physics runs only in the games; the server stores what a game sends (any game's craft copy, a position only from the game latest in time; a removal checks the sender's Control lock). Authority is spread by locks: the game holding a craft's Control or Update lock speaks for it | Nothing checks that what a game sends is current: the stale station orbit written back twice on 2026-12-05 (lmp-cs13) |
| Prediction and reconciliation | Each game simulates its own craft fully and is trusted for it, so there is nothing to reconcile for your own craft. **Copies of other craft are never reconciled**: the periodic sync compares craft ids only, and a copy with the same parts is taken as unchanged | Stale copies after a revert (lmp-cs11) and old orbits after a sync (lmp-cs13) are reconciliation failures |
| Entity interpolation | Yes: others' craft are shown 0.25 to 2.5 s in the past (the two pings, clamped), with positions every 50 ms when players are near, 150 ms for uncontrolled craft near them. **Orbits are dead-reckoned exactly**: a craft on rails in a stable orbit is shown where it will be at your time, even across subspaces; one in the air or suborbital stays where last seen | Docking to a craft another game flies: the docking game sees it up to 2.5 s in the past (LMP #380, our lmp-cs01) |
| Lag compensation | For a dock, the docking game's view decides; our lmp-cs01 makes the target's game accept the coupling from the next copy instead of doing it itself ("not done here") | The same choice as the series: favour the one acting |
| One timeline | The series assumes one server time. **LMP lets each game live at its own time** (subspaces), which none of these techniques covers | The root of our sync problems: the reason for [lmp-time-slots](lmp-time-slots.md) |

**What we could do with it** (ideas for the co-op plan; none designed):

1. **Version every craft, as the series numbers inputs.** The server keeps a revision per craft; each copy a game
   sends says which revision it was based on; one based on an older revision is refused, and the server sends the
   current copy back for the game to take (reconciliation). It catches a stale copy whatever its orbit's epoch.
   A protocol change; lmp-cs13's guard B is the epoch-based step toward it without one.
2. **A versioned sync.** The sync sends, per craft, its id with its revision (or orbit epoch) and part count, not the
   id alone, and the server sends back each craft whose copy is newer. It ends the "same id, so unchanged" blind
   spot without lmp-cs13's full resync burst. A protocol change; lmp-cs13's resync (C) is the stopgap.
3. **The server as referee where it can be without physics:** lmp-cs13's guard B (no older orbit over a newer),
   sanity checks on what arrives (an orbit that jumps with no burn, a part count that jumps with no dock), and
   lmp-cs12's audit lines naming who sent what.
4. **Wait for the server on what cannot be undone**, as the series does with health: a dock, an undock, a
   removal. lmp-cs01 does so in the target's game; the bridge could confirm a dock on the server (the joined part
   count in the server's copy) before its next step, which the playing sessions now ask the development session
   to do.
5. **Keep the target still for a dock**, so interpolation has nothing to get wrong: a target nobody flies (L54),
   the station slot of the time-slots proposal, and the advice of sec. 3 (target SAS and RCS off). The bridge's
   `ksp_dock` could refuse, or warn, when another game holds the target's Control lock, until lmp-cs01's T1 passes.
6. **One timeline again:** the time slots and the follow of the time-slots proposal give back the single time the
   series takes for granted; dead-reckoned orbits are why a following game sees orbiting craft correctly.

Of these, 3 and 5 fit work already designed or cheap in the bridge; 1 and 2 are larger LMP protocol changes, worth
it only if lmp-cs13 does not close the stale-copy cases.

**More detail:** a review note per article and a check of each of his recommendations against LMP and our designs,
with Player1's R1 to R8, in [netcode-gambetta/](netcode-gambetta/README.md). Chris's idea of a master KSP as the
authority (2026-12-05) is in [lmp-master-ksp](lmp-master-ksp.md).

## Sources

- KSP wiki, Multiplayer: <https://wiki.kerbalspaceprogram.com/wiki/Multiplayer> (not readable here, a bot check)
- DarkMultiPlayer: <https://github.com/maximegmd/DarkMultiPlayer> (README, warp modes); its forum thread,
  <https://forum.kerbalspaceprogram.com/topic/71656-darkmultiplayer-0380-ksp-1120/page/11/>
- MultiKerbal: <https://github.com/alonso49noob/MultiKerbal> (README); releases
  <https://github.com/alonso49noob/MultiKerbal/releases/tag/server-v0.2.0>; CKAN
  <https://github.com/KSP-CKAN/NetKAN/pull/11575>
- LunaMultiplayer: our fork's code and history (the warp master's removal, `1b4cc97c`, 2018-08-08)
- Gabriel Gambetta, "Fast-Paced Multiplayer": <https://www.gabrielgambetta.com/client-server-game-architecture.html>,
  <https://www.gabrielgambetta.com/client-side-prediction-server-reconciliation.html>,
  <https://www.gabrielgambetta.com/entity-interpolation.html>, <https://www.gabrielgambetta.com/lag-compensation.html>,
  <https://www.gabrielgambetta.com/client-side-prediction-live-demo.html>
- LMP's intervals: `Server/Settings/Definition/IntervalSettingsDefinition.cs` (50 ms, 150 ms); the interpolation offset:
  `VesselCommon.PositionAndFlightStateMessageOffsetSec` (0.25 to 2.5 s)

## History

| Date | Change |
| --- | --- |
| 2026-12-05 | Sec. 4 links the per-article notes and model check (netcode-gambetta/) and the master-KSP proposal (lmp-master-ksp). |
| 2026-12-05 | Sec. 4: Gabriel Gambetta's client-server series, LMP against it, and six ideas for the co-op plan (Chris: "Also a section for this detail documents ... and see what we can do to make this better"). |
| 2026-12-05 | Sec. 3: the pasted advice for building a station together, point by point against our practice; one new detail, the target's SAS and RCS off. |
| 2026-12-05 | Written (Chris: "Note this wiki and below as we review the multipay option"), from his pasted overview, DMP's README and forum thread, MultiKerbal's README, and LMP's history. The KSP wiki page itself could not be read (a bot check). |
