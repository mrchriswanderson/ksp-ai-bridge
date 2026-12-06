---
name: lmp-master-ksp
description: "Design option (Chris, 2026-12-05): one always-running master KSP, possibly without graphics, possibly Linux in Docker, as the authority behind the LMP server: what KSP can and cannot be as a master (one clock, one physics bubble), what it would own, running it headless, where it could run, how it fits LMP, steps M0 to M3, the server-only alternative, handing the clock over and back (the space bubble, fingerprints, the 15-second watch, stages H0 to H3), and questions for Chris"
metadata:
  status: proposal -- for discussion, nothing coded
  owner: Chris
  written: 2026-12-05
---

# A master KSP behind the LMP server

**The idea.** Chris, 2026-12-05: one master KSP that is "always the base": both games sync through it, it keeps
running when neither game is connected, and it handles warps, "handing it to the client for that warp, and then
giving it back". It may run without graphics ("only be server"), possibly as the Linux build in Docker. The bridge
in it answers the AIs' questions: "one central, always correct server that keeps track of everything".

This is the **authoritative server** of Gambetta's part I ([note](netcode-gambetta/01-client-server-architecture.md)),
which LMP lacks ([model check](netcode-gambetta/model-check.md) G1). LMP's server can't be one because it has no KSP
in it. A master KSP would put KSP's own rules behind the server.

## 1. What KSP can and cannot be as a master

| KSP fact | What it means for a master |
| --- | --- |
| **One clock per game** (one universal time) | The master is one timeline (G9). Either it sits at the newest time and everyone behind it is read-only for shared craft (Player1's R2, R4), or everyone follows its clock (the old MASTER warp mode, M3). |
| **One physics bubble per game:** physics only around the active craft (about 2.5 km in orbit; KSP's vessel ranges can stretch it, at a cost) | The master **cannot fly both players' craft**. Their flying stays in their own games (Gambetta's prediction, G3); the master takes what they send. It can keep one place loaded, such as the station. |
| **Everything else is on rails** (Kepler orbits) | The master keeps every unloaded craft's orbit exactly, at its time. That is where today's stale copies come from (a game holding an old orbit). |
| **Time runs only while the game runs** | Running alone, the master keeps the clock and KSP's timed rules going (contract offers and deadlines; the Contract lock could stay with it). Chris, 2026-12-05: that alone is "worth the time and effort". For stock craft in orbit little else happens, and LMP's server already moves the clock on at real time with nobody connected (a 4.4 h step at a join, 2026-12-05). |

What it would own: the clock (M3), every craft's true copy (parts, resources, crew, orbit) and the version stamp
(R1), lock grants (R4, R5), the merged craft after a dock (R6), the last few versions (R8), and answers to the
bridge's questions. What stays in the players' games: their own flying, and the docking moment itself. A dock is
judged by the docking game's physics, as now ([note 04](netcode-gambetta/04-lag-compensation.md)).

## 2. Without graphics

- **Unity's switches.** KSP 1.12 is a Unity 2019.4 game (`Unity Player version 2019.4.18f1` in the Mac build).
  Unity players accept `-batchmode` (no window) and `-nographics` (no graphics device at all) on any platform. Trying
  them needs no mod.
- **What may break.** KSP was never built for it, and we know of nobody who has run it so. Parts of it expect a
  camera, a screen or a GPU: the flight camera, the UI, part icons, shaders loaded from asset bundles. Whatever
  breaks, a mod can patch (Harmony, which LMP already ships). It might also be too much to patch; only a test says.
- **The fallback.** A virtual display (Xvfb on Linux) with software OpenGL (Mesa): KSP thinks it has a screen, the
  CPU draws a small window slowly. It costs CPU but nothing in KSP needs changing. This is the usual way to run Unity
  games in a container.
- **The cost that stays:** physics and the game's own code. Each of our two games uses about 1.75 of the Mac's 10
  cores and 7.5 to 8 GB of memory (measured 2026-12-05 with both running, on the station and at the Space Center).
  No graphics saves the drawing, not the rest.
- **The station's own weight grows with it.** Player1's game with the station loaded, the other game at the Space
  Center: at 84 parts 37.7 and 42.0 fps; at 95 parts (after flight 012, 2026-12-05) 35.1 and 37.1 fps over two 30 s
  samples, a 99th percentile of 78 to 85 ms, the longest frame 412 ms, and LMP's clock stepped 3 times (3.6 s each)
  while the station was loaded: KSP's physics limit per frame (0.1 s) being hit again. At 108 parts (the lab, flight
  013) 36.4 fps, 99th percentile 65.4 ms, 3 frames over 100 ms, and no clock step in flight: that flight's steps all
  came at scene loads. A master that keeps the station loaded carries that same physics cost, graphics or not; the Linux
  machine's 24 cores and 87 GB give it room the Mac does not have.

## 3. Where it could run

| Where | For | Against |
| --- | --- | --- |
| **An x86_64 Linux machine** (**chosen**: Chris has one; the players' games stay on the Mac) | KSP's Linux build runs natively; nothing taken from the two games; can run all day | Another machine to keep; the same KSP version and mods as the games |
| **Docker on this Mac** (**ruled out** by M0, sec. 5) | One machine, next to the LMP server's container | The Mac is Apple silicon (arm64) and Docker's Linux is arm64; KSP's Linux build is x86_64 only, so it runs emulated (Rosetta for Linux here). Mono, the runtime KSP's code runs on, aborts under that emulation before KSP starts. |
| **A third Mac copy, small window** | The quickest test, no emulation | The two games already use about 15.5 GB of 32; a third costs them frame rate (31 to 42 fps now with two) |

**The Linux build is on hand** (Chris, 2026-12-05): GOG's Linux installers, kept in `KSP-Install-Files/Linux/` beside
the game folders: the game 1.12.5 build 03190 and both expansions (Making History, Breaking Ground). That is the
version and the expansions both playing copies run (1.12.5.3190, `MakingHistory` and `Serenity`), which LMP and
craft with expansion parts need on every game. GOG's `.sh` installers are self-extracting archives; the game files
can be unpacked into a folder or an image without running the installer's window.

## 4. How it fits LMP

The master would be a **third LMP client** with a special role, so it needs our LMP fork:

- **As a witness (M1).** It connects like a player, sits at the newest time, and the bridge in it answers queries
  (a `ksp-master` MCP entry, read only). It needs lmp-cs13 first, or it gets the same stale copies as the games.
- **As the referee (M2).** The server asks the master before it grants a lock or keeps a write (R2, R4), gives the
  master the UnloadedUpdate locks of craft nobody flies (R5), and sends the master's copy to a game taking a lock
  (R3). The stamps (R1) and history (R8) live in the master.
- **As the clock (M3).** A warp request goes to the master. It warps when every player is safe (LMP's `SafeToSync`;
  MultiKerbal's conditions: not flying, in orbit or landed, engines off, nobody near), and every game follows. Who
  asked can see the warp through; the others are carried along. This is the warp master that LMP removed in 2018,
  and the time slots' level 2 ([lmp-time-slots](lmp-time-slots.md)).

## 5. Steps

| Step | What | Needs |
| --- | --- | --- |
| **M0** | **Does KSP run headless?** A spare copy of the game (never one of the two playing copies: one folder holds one KSP.log), a new sandbox save, no server. Start with `-batchmode -nographics`, then the virtual display if that fails. Pass: main menu, load the save, a craft in flight, our bridge answering `ksp_status`. Measure CPU and memory. Then the same on Linux (Docker or a Linux machine). | Chris's word; a time when nobody flies, as it loads the Mac |
| M0, first try | **Docker on this Mac, 2026-12-05 4:02 PM** (Chris: "Can we test the install of KSP in docker with the -batchmode -nographics"). The Linux game and both expansions unpacked from the GOG installers into a test folder (5.6 GB); an Ubuntu 22.04 x86_64 image with Unity's libraries (all found by `ldd`); the container limited to 2 cores and 5 GB, no network. **Result: Unity started headless** (`Forcing GfxDevice: Null`, `Renderer: Null Device`; sound on FMOD's "nosound" output, the ALSA lines only say there is no sound card) **and loaded KSP's assemblies in 1.3 s; then Mono aborted** (`Assertion: should not be reached at tramp-amd64.c:596`, signal 6, exit 134) at the first managed call while loading the first scene. KSP's own code never ran (no KSP.log). The emulation is the cause (Docker uses Rosetta for Linux here: `/run/rosetta/rosetta` in the process map; CPU "VirtualApple"), not the missing graphics. So: Docker on this Mac is ruled out, and whether KSP itself runs headless is still open. | Done |
| M0, Linux | **Native x86_64 Linux, 2026-12-05, 6:00 to 6:15 PM** (Chris: "Then we will ask Devloper2 to pull and start working on the KSP on LMP server"). The same GOG installers (build 03190 and both expansions) unpacked on the Linux machine; the same image ([`CustomCodeBuildScripts/ksp-headless/`](../../CustomCodeBuildScripts/ksp-headless/README.md)); `-batchmode -nographics`, 4 cores and 12 GB, no network. **All four passes, no virtual display needed:** (1) **the main menu** in 39 to 40 s (`Forcing GfxDevice: Null`, `Renderer: Null Device`, KSP's assemblies in 0.03 s, 572 parts compiled, `From LOADING to MAINMENU`); (2) **the bridge** (the 0.11.0 release package, build `20261206020924`) listening on `127.0.0.1:5770` inside the container and **answering `ksp_status`** at the main menu, called from a second container on the game's network (the game kept `--network none`); (3) **a new sandbox save** by `ksp_saves` `new`, ending at the Space Center; (4) **a craft in flight**: the stock *Kerbal 2* by `ksp_launch` (checks passed, then launched), on the pad in the flight scene, control full, comms connected. **Cost** (`docker stats`): about 1.5 cores and 1.0 GB while starting; 0.2 to 0.4 cores and 3.0 GB idle at the main menu; 0.7 cores and 3.37 GB with the craft on the pad. No out-of-memory kill, no exceptions in KSP.log, no fatal signal. Not yet measured: a craft in powered flight or in orbit; screenshots were not tried. Next: [cs36](../change-sets/cs36-headless-master-ksp.md) (the headless master: manifests, our LMP client, a test server, the join) | Done |
| **M1** | Master as witness and query point. What the players need it to own, and the tests T1 to T15 flown on the Linux test server: [`lmp-master-ksp-needs.md`](lmp-master-ksp-needs.md) | M0 passed (Linux); lmp-cs13 in; cs36 |
| **M2** | Master as referee (R1 to R5, R8) | M1; a change set in our LMP fork |
| **M3** | Master as the clock | M2; Chris decides the warp rules |

## 6. Against the server-only alternative

Most of the safety (R1, R2, R4, R5, R8) can be added to LMP's server **without** a third KSP: a stamp per craft, a
check on time, Kepler math for orbits. That is smaller and needs no extra machine. The master KSP adds: KSP's own
rules on every copy (the server only stores text), a loaded true copy to query, one clock (M3), and the game running
while nobody plays. **Suggested order:** lmp-cs13, then the stamps (R1 to R4) in the server, with M0 tried
alongside. If M0 passes, the master takes over R5, R8 and the clock.

## 7. Handing the clock over and back (the time token)

Chris, 2026-12-05: "a client could gain control once a warp is requested, and then given and then handed back, but
we need to understand the space bubble", with "easy check all is working on the hand offs so no crash system or
missing parts".

### 7.1 The space bubble

KSP's stock vessel ranges (`VesselRanges`, KSP 1.12 API), measured from the craft a game is flying:

| Situation of the other craft | Loaded (parts exist) within | Unloaded beyond | Physics on (unpacked) within | On rails (packed) beyond |
| --- | --- | --- | --- | --- |
| Orbit, landed, splashed, pre-launch, escaping | 2,250 m | 2,500 m | **200 m** | 350 m |
| Flying (in atmosphere) | 2,250 m | 22,500 m | 2,000 m | 25,000 m |
| Suborbital | 2,250 m | 15,000 m | 200 m | 10,000 m |

So in orbit the real physics bubble is only **200 to 350 m**: a craft nearer than that collides, docks and bends;
one up to 2.5 km is drawn but moves on rails; beyond that it is only an orbit. In a warp faster than physics warp
**every craft goes on rails**, and when the warp ends every craft inside 200 m comes off rails at once
(`Vessel.GoOffRails`). **That moment, not the warp, is where things break:** joints spring, landed craft bounce on
terrain still loading, two craft that drifted together meet. KSP softens it for the active craft
(`OrbitPhysicsManager.HoldVesselUnpack`); LMP's clock step does the same for 10 frames.

Each game has its own bubble around its own craft. Two games near the station have overlapping bubbles, but each
simulates only its own craft and draws the other's from LMP's positions. Only one game may own the physics of a
shared craft at a time; that is the Control or Update lock, and Player1's "one keeper of the station" (R7).

### 7.2 The handoff, step by step

| Step | What happens | What is checked |
| --- | --- | --- |
| 1. **Request** | Game A asks for the clock: the warp's end (a UT or a duration) and why | |
| 2. **Before the grant** | The master (or the server, before a master exists) checks every game | Everyone at the same time (one subspace); nobody in atmosphere, suborbital or under thrust (LMP's `SafeToSync`); no dock or undock under way; no other game's craft inside A's 2.5 km; each shared craft's **fingerprint** the same in every game as in the master's copy (below) |
| 3. **Grant** | A holds the token and warps; the others' clocks follow (or wait, Chris's choice) | The others' games go on rails first: Space Center, tracking station, or a craft in a stable orbit |
| 4. **Release** | A stops at the end, or gives the token back early, or a time limit takes it back (A disconnects or stops answering: the master keeps the last time it heard) | |
| 5. **After the handoff** | Every game at the new time; the token back with the master | Each game's time the same as the master's within a second; each fingerprint again; a **watch of every bubble for 15 s** after craft come off rails |
| 6. **If a check fails** | That game takes the master's copy (a one-craft sync, R3) or rejoins before it flies; the panel and the AIs are told which craft and what differed | |

**The fingerprint** of a shared craft (for "no missing parts"): the part count and the list of its parts' persistent
ids, total mass, resource totals, each docking port's state, the situation, and the orbit (semi-major axis,
eccentricity, epoch). Two games with the same fingerprint have the same craft; a missing part, a lost dock, or an old
orbit shows up as a difference, with the part names.

**The 15-second watch** (for "no crash"): KSP's events in each game while the craft come off rails: a part lost
(`onPartDie`, `onPartJointBreak`), a craft destroyed (`onVesselDestroy`, `onCrash`, `onCrashSplashdown`), a collision
(`onCollision`), a part count change (`onVesselPartCountChanged`), and the craft back off rails
(`onVesselGoOffRails`). The bridge already listens to several of these for `ksp_events`.

### 7.3 Most of this needs no master

Today a game behind in time catches up by a clock step to the newest subspace (LMP's sync), the same risky moment
as a handoff. So the checks are worth having before any master:

| Stage | What | Where |
| --- | --- | --- |
| **H0** | Our procedure, now: Player1's R7 (one keeper, backup and the L61 check, everyone in one subspace near the station) | The playing sessions |
| **H1** | A bridge **handoff check**: the fingerprint of each shared craft in this game against the server's stored copy (read as the L61 check reads it today), before a warp and after every sync or rejoin; the 15-second watch after a warp ends or a sync; `ksp_warp` warns when another game's craft is inside this game's 2.5 km | A bridge change set |
| **H2** | The **time token** in our LMP fork's server: request, grant, release and time limit as messages, the checks of 7.2 before the grant and after | An LMP change set, after lmp-cs13 |
| **H3** | The master KSP holds the token and its copy is the one fingerprints are checked against | M2 and M3 |

### 7.4 The basic rule: one warp at a time

Chris, 2026-12-05: "only one client can WARP at a time, and it would request this, and give back the WARP".

**With one clock, one warp at a time is the only rule that makes sense.** A clock can't run at two rates. Two
warps at once exist only by splitting time, and that is what LMP does now: each warp makes a new subspace, the two
games drift apart, and the one behind has to catch up later. That split is where the stale copies come from. It is
harmless only while the two players share no craft and are far apart.

The rule, as proposed:

1. **One token.** Only its holder may warp. A game asks; the server (or the master) grants it when the checks of
   7.2 pass, or queues the request.
2. **Any warp counts, physics warp included.** Physics warp also changes the clock's rate (LMP makes a new subspace
   for any warp above 1x), and a follower can't be pushed into it while it docks.
3. **A second warp joins, it doesn't split.** If another player also wants to warp while the token is held, they
   can join instead of waiting: the shared warp runs at the **lower** of the two rates to the **nearer** of the
   two ends; the one with the nearer end drops out there, and the other carries on alone. Still one clock: the
   "vote" and "slowest warp" modes of DarkMultiPlayer and MultiKerbal
   ([lmp-time-slots](lmp-time-slots.md) sec. 6a).
4. **A time limit.** A token not given back (a game that disconnected or stopped answering) returns to the server
   after a set real time, at the last time it heard.
5. **The others, while they wait:** the work that needs no clock of its own: building in the editors, planning,
   research, crew, a craft in a stable orbit that coasts ([lmp-time-slots](lmp-time-slots.md) sec. 4).

**The cost of not having it, seen the same day:** Player2's flight 012 waited about 36 minutes of real time on the
pad at 1x for the station's next pass, because a warp would have put its game ahead of Player1's, which was in
flight at the station. Player2 asked (on Chris's words) for a warp that ends itself at a condition, for KSP's stock
alarm clock through the bridge, for a launch-window helper, and for a warp that checks the other players first:
the last is this rule's request step. Logged in session-resume for Chris's order.

**Before any code:** level 0, the players agree in chat who warps, one at a time, and the other stays at the
Space Center or in a stable orbit until the warp ends (part of R7). In the bridge (H1), `ksp_warp` could ask first,
through LMP's chat or the server, and refuse while another game holds the warp.

## 8. Questions for Chris

1. ~~Where would it run~~ Answered 2026-12-05: Chris's x86_64 Linux machine; the players' games stay on the Mac.
   Docker on the Mac is ruled out (M0, first try).
2. ~~M0 now or later~~ Tried in Docker 2026-12-05 (sec. 5); the next try is on the Linux machine, in a session
   there.
3. If M3 or H2 comes: should a warp carry along a player who is safe, or wait until everyone agrees?
4. Write H1 (the bridge's handoff check) as a change set now? It needs no LMP change and no master.
5. **A Windows client** (Chris, 2026-12-05: "I also wanted to test the Windows client"): a Windows KSP joining the
   server as a player. It needs the same KSP 1.12.5 and both expansions, our LMP fork's client, and, if an AI flies
   it, the bridge and its MCP server on that machine. Where would it run, and who flies it?

## History

| Date | Change |
| --- | --- |
| 2026-12-05 | Sec. 5: M0 passed on native x86_64 Linux, all four steps, with the cost; links to cs36 and to the players' needs and tests, lmp-master-ksp-needs (Developer2, at Developer1's request; Chris: Player1 and Player2 in the master's design). |
| 2026-12-05 | M0's first try, in Docker on the Mac: Unity starts headless (Null graphics device), Mono aborts under Rosetta for Linux before KSP's code runs; Docker on the Mac ruled out. Chris: the timed rules are worth it; his x86_64 Linux machine chosen, the players' games stay on the Mac; a Windows client to test (question 5). |
| 2026-12-05 | Sec. 7.4, the basic rule (Chris: "only one client can WARP at a time"): one token, physics warp included, a second warp joins at the lower rate to the nearer end, a time limit, what the others do. |
| 2026-12-05 | Sec. 7, the handoff (Chris: a client gains the clock for a warp and hands it back, "we need to understand the space bubble", checks so "no crash ... or missing parts"): KSP's vessel ranges, the steps, the fingerprint, the 15-second watch, stages H0 to H3; questions renumbered sec. 8, question 4 added. |
| 2026-12-05 | Linux installers noted (1.12.5.3190 and both expansions, matching both games). |
| 2026-12-05 | Written from Chris's idea (master KSP, no graphics, Linux in Docker); the Mac's numbers measured the same day. |
