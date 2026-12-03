---
name: cs19-kos-link
description: Change set cs19 -- the kOS link, a first design for Chris's review -- letting the AI write a short kOS program (kOS, the Kerbal Operating System mod) for a hard part of a flight and have the game run it every physics tick, with loops, branches and triggers, and with no pausing while the AI thinks. What kOS is, the three ways the bridge could link to it, the tool, the rules (kOS an option, never a dependency), the kOS switch in the panel, the answers; MechJeb2 as a second option beside kOS, and its benefits (sec. 8); other MCP projects that drive kOS. A design kept up to date; the change itself is in the backlog. kOS is not installed; no code.
metadata:
  status: current
  owner: Chris
  written: 2026-12-03
---

# cs19 -- The kOS link

**What this is.** A first design, for review. It covers:

- what kOS is, and what it would give the AI that the bridge does not;
- three ways the bridge could link to it, and which is recommended;
- the AI's tool, the kOS switch in the panel, and the rules: kOS stays an option, the player's controls stop it, the
  scripts are kept;
- Chris's answers, and the steps before any code.

**How detailed.** Less than [cs18](cs18-alerts-and-guards.md): kOS is not installed, so its code cannot yet be read
with the probe. This design settles the what and the rules; the how is settled after kOS is installed in the
development game and read.

| | |
| --- | --- |
| **Change set** | `cs19` |
| **Status** | `IN PROGRESS` as a design, kept up to date as we go; **the change itself is in the backlog**: kOS not installed, no code (Chris, form `Mac-1203-a45e`, answer 5: "Let us document cs19 and update as we go and put that change in the backlog.") |
| **Touches (planned)** | `src/AIBridge/Api/KosApi.cs` (new, ours: `kos`, kOS found and driven at run time, no link at build time); `src/AIBridge/Api/Registry.cs` (1 marker); `src/AIBridge/Core/BridgeHost.cs` (1: the kOS switch beside Realtime AI); `src/AIBridge/Core/SaveData.cs` (ours: the switch, each game its own); `mcp/ksp_mcp.py` (about 2: `ksp_kos`, a line in the instructions); `CustomCodeBuildScripts/bridge_check.py`; perhaps later a separate `AIBridge.kOS.dll` (option 2) |
| **Depends on** | Nothing. kOS is an option, never a dependency (Chris, answer 8: "We can still use kOS as long as we do not depend on it. It is an option to use kOS."); without it the bridge works as now |
| **Upstream** | Ours. Upstream's promise is "self-contained: no kOS, kRPC or MechJeb" |
| **Related** | [cs18](cs18-alerts-and-guards.md) (alerts and guards: watching and acting without programs; the same event log), [cs15](cs15-realtime-ai.md) (AI Freeze: a kOS program flies unattended, like a flight plan) |
| **Prior art** (Chris, 2026-12-03) | Other MCP servers that drive kOS, reviewed for cs19 by the playing session (sec. 9; their licences noted in the private sessions repository, `kspmod/ai-mcp-projects-compared.md`): [codecraft3r/ksp-mcp](https://github.com/codecraft3r/ksp-mcp), outside the game, writes craft files and drives kOS through its telnet server; [caseys/ksp-mcp](https://github.com/caseys/ksp-mcp), through kOS's telnet and MechJeb2 |

## 1. Why (2026-12-03)

Chris asked whether another mod has better flight programming. The answer compared kOS, kRPC, MechJeb, Smart Parts
and the game's own Alarm Clock: kOS is the most complete. Then: "Let us write upcs19 as the KOS link."

The bridge's flight plans run in a line: no loops, no branches, and their checks (even with cs18) are fixed
conditions. kOS runs a real program inside the game: `WAIT UNTIL`, `IF`, loops, `WHEN ... THEN` triggers checked
every physics tick, `LOCK THROTTLE TO` an expression. The AI already knows its language fairly well. With it the AI
could write a program for a hard part of a flight (a burn that ends on the fuel or the orbit, whichever comes first;
a landing with checks; a docking approach), and the game would fly it exactly, with no pausing while the AI thinks.

## 2. What kOS is (read 2026-12-03)

| | |
| --- | --- |
| What | A mod that adds programmable processors to craft, with their own language (KerboScript), files and terminal |
| Releases | 1.6.0.1 (2026-05-14) is the latest; 1.4.0.0 (2023-02-13) says "kOS on KSP 1.11.x or KSP 1.12.x"; the later notes name no version, to check at install ([its releases](https://github.com/KSP-KOS/KOS/releases)) |
| Licence | GitHub reads its licence file as "Other": to read in full before any code of ours links to kOS (option 2) |
| Files | Scripts are files; the game folder's `Ships/Script/` is kOS's archive (volume 0) |
| Terminal from outside | A telnet server, off until switched on (`SET CONFIG:TELNET TO TRUE.`), on 127.0.0.1 port 5410 by default; a client picks a processor from a menu ([kOS's telnet page](https://ksp-kos.github.io/KOS/general/telnet.html)) |
| Addons | Another mod can add functions for scripts under `ADDONS:<NAME>`: a class marked `[kOSAddon("NAME")]`, deriving from kOS's `Suffixed.Addon`, found by kOS at run time (examples: kOS-simpleJson's `ADDONS:JSON`, kOS.MechJeb2.Addon's `ADDONS:MJ`) |
| In this game | Not installed (`GameData` has `AIBridge`, `Squad` and `SquadExpansion` only) |

## 3. Three ways to link

| | How | For | Against |
| --- | --- | --- | --- |
| **1. Its terminal, from the MCP server** | The MCP server writes the script into `Ships/Script/ai/`, connects to kOS's telnet, picks the processor, types `RUNPATH("0:/ai/<name>.ks").`, reads the screen | No change to the plugin; standard library only | The terminal is a screen to read, not data; telnet must be on; the bridge's Pause AI, Take controls and event log know nothing of it |
| **2. An addon of ours inside kOS** (`ADDONS:AIBRIDGE`) | A small separate DLL, built against kOS and installed only with it, giving scripts `ADDONS:AIBRIDGE:SAY(...)` (a line to the panel), `:EVENT(...)` (a flight event, which ends a `ksp_wait`), `:PAUSED` (the player's Pause AI) | Scripts report into the bridge's event log and obey the player | Builds against kOS (its licence, its versions); does not start scripts by itself |
| **3. The plugin drives kOS at run time** | The bridge finds kOS's processor modules on the vessel by reflection, writes the script to the archive, gives the processor the `RUNPATH` command, reads its terminal's lines, and breaks the program when told | One place, under the bridge's rules (Pause AI, Take controls, the event log); no link at build time, so the bridge loads with or without kOS | Reads kOS's inner classes, which can change between kOS versions; needs kOS's code read first |

**Decided: 3, then 2** (Chris, answer 6: "Yes"). Option 3 once kOS's code has been read and the paths found: kOS found
at run time, nothing built against it, so the bridge never depends on it. Option 2 later, so scripts can tell the
bridge what they are doing; it is a separate DLL installed only with kOS, so it is an option too. Option 1 only as a
quick trial, if Chris wants to see kOS with an AI before any code.

## 4. The tool, `ksp_kos`

| Action | What it does |
| --- | --- |
| `status` | kOS installed or not, its version; the vessel's processors (part, name, disk space, running or idle) |
| `scripts` | The AI's scripts in `Ships/Script/ai/`, with their headers |
| `write` | Saves a script (`name`, `code`), a comment header first: who wrote it, when, for which flight |
| `run` | Runs a script on a processor, with `args` and `max_s` (the bridge breaks it after); a flight event when it starts and when it ends (done, error with its line, broken) |
| `stop` | Breaks the running program and releases its controls |
| `output` | The terminal's latest lines |

`ksp_wait` would take `until: {"kos_done": true}`, as it takes `program_done` now.

**The kOS switch** (Chris, answer 7: "Yes, we will have a kOS switch like the AI Realtime."):

- "kOS" on the panel's bottom row beside "Realtime AI", the same kind of switch: each game its own, kept in
  `saves/<save>/AIBridge/`, off in a new game. Shown only when kOS is installed.
- **Off:** `ksp_kos` `run` is refused, saying the player has kOS switched off; `status`, `scripts`, `write` and
  `output` still work, so the AI can prepare.
- **On:** the AI may run its scripts. For the first flights, each run first shows a row under the panel's buttons, as
  Take controls' question does (cs16): the script's name and what it does, with Yes and No; only the player's click
  starts it. Dropping that question later is Chris's word.
- Switching it off while a script runs breaks the script and releases its controls, as Pause AI does.

## 5. The rules

- **An option, never a dependency.** Without kOS, `ksp_kos` says it is not installed, the switch is not shown, and
  nothing else changes. kOS is installed only on Chris's word, in the development game first; never part of what is
  offered upstream.
- **The kOS switch** (sec. 4) is the player's say: off, no script runs.
- **The player's controls win.** Pause AI and Take controls break the AI's running kOS program and release its locks
  (that a break releases them is to be checked in the game).
- **AI Freeze:** a kOS program flies unattended, like a flight plan: never frozen (cs15 rule 7 grows to cover it).
  Realtime AI changes nothing.
- **Career:** the craft needs a kOS processor part. Its research and its cost are Chris's word, like any part.
- **Kept:** every script the AI writes stays in `Ships/Script/ai/` with its header, and its runs are flight events
  in the flight recorder (cs17). A copy in the journal is the playing session's choice.
- **Signal:** whether a processor reads the archive without a connection home is kOS's own setting; scripts are
  copied to the processor's disk before a flight leaves contact. To check in the game.
- **A limit on every run** (`max_s`), so a loop cannot run on unseen.

## 6. Questions for Chris

All answered (Chris, form `Mac-1203-a45e`, answers 5 to 8):

1. **Install kOS** in the development game? **The backlog** (answer 5): this document is kept up to date as we go;
   the install and the code wait.
2. **The link:** option 3 after kOS's code is read, option 2 later? **Yes** (answer 6).
3. **Running scripts:** each on Chris's word for the first flights, shown in the panel first? **Yes, with a kOS
   switch like Realtime AI** (answer 7; sec. 4).
4. **The licence:** read it before option 2? **kOS is an option, never a dependency** (answer 8: "We can still use
   kOS as long as we do not depend on it. It is an option to use kOS."). Option 3 builds nothing against kOS; option
   2's separate DLL is installed only with kOS. Its licence is noted when option 2 comes.

## 7. Before any code (the backlog)

1. Chris's word to take it out of the backlog.
2. kOS installed in the development game (by Chris, or a command list for him), the game started, its log clean.
3. kOS's code read with the probe: its processor module, its interpreter's way in, its terminal, its break; written
   into this document.
4. The design finished here, then the code.

## 8. MechJeb2 as an option too (Chris, 2026-12-03)

Chris (relayed by the playing session): "As MechJeb is common and use, we could always include that also as a
option. We can review when we look at moving forward with cs19. Can you add the benifit section to having this mod".
It stays in the backlog with the rest of cs19; nothing is installed. The facts below are the playing session's
reading of [MuMech/MechJeb2](https://github.com/MuMech/MechJeb2) (its `dev` branch) and of
[belpyro/kOS.MechJeb2.Addon](https://github.com/belpyro/kOS.MechJeb2.Addon), 2026-12-03.

**What it is.** MechJeb2 adds autopilots and flight figures. It is among the most installed KSP mods and is still
worked on (a push on 2026-12-03); its source has 60 modules (`MechJeb2/MechJebModule*.cs`).

**The benefits of having it:**

1. **Players already have it.** An AI that can use what the player has installed fits their game, and the player can
   follow along in MechJeb's own windows.
2. **A second autopilot, long tested:** ascent (classic, and its optimising guidance, PSG), the maneuver planner and
   node executor, landing guidance with landing predictions, rendezvous and docking autopilots, a hover-slam (suicide
   burn) autopilot, a rover controller, Translatron, SmartASS attitude holds, a warp helper, a staging controller, an
   RCS balancer. Where ours is weakest by the wiki's [Limits](../../wiki/Limits.md), MechJeb's could be tried, or
   used as a fallback:
   - thin-air landings, which ours makes safe rather than frugal;
   - a big upper stage landing on its engine;
   - the `pitch_heading` drift (F08, [upstream-tracking](../upstream-tracking.md));
   - aircraft beyond fixed wings and wheels.
3. **A yardstick.** The same test flown with ours and with MechJeb's, in the cs25 test bench (the playing session's
   proposal, form `Mac-1203-bdb1`), compared on delta-v used, accuracy and time: it measures our autopilots and gives
   evidence for findings to offer upstream.
4. **Better numbers.** Its stage figures give delta-v and TWR in the air as well as in vacuum, where `ksp_vessel`
   gives the vacuum ones only (Limits, "Delta-v above the air"); its landing predictions include drag.
5. **Through kOS too.** kOS.MechJeb2.Addon (MIT; KSP 1.12.5, kOS 1.6.0.1, MechJeb 2.16 dev) gives kOS scripts
   `ADDONS:MJ`: PSG ascent, SmartASS, maneuver planning, the stage delta-v. A cs19 kOS program could call MechJeb for
   what it does best.

**Its costs and limits:**

- **In a career** its features unlock with research nodes, some only with the Tracking Station at level 2 (its
  README). Its module comes on every command part through its ModuleManager patch
  (`Parts/MechJebNoCommandPod.cfg`), or in its own part, the AR202 case.
- **Its code changes between versions** (the addon above targets a dev build), so the names read at run time can
  break, as with kOS under option 3.
- **Two autopilots never fly at once.** The bridge releases its own holds before MechJeb flies, and the other way
  round; Pause AI and Take controls stop MechJeb's autopilots too.
- **AI Freeze:** a MechJeb autopilot flies unattended, like a flight plan; whether AI Freeze holds it is to be
  decided, as for kOS (sec. 5).

**The rule is kOS's** (sec. 5, answer 8): an option, never a dependency. Found at run time (by reflection) or reached
through kOS's `ADDONS:MJ`; nothing built against it; installed only on Chris's word; never in what is offered
upstream (upstream's promise: "no kOS, kRPC or MechJeb"). Its licence and the addon's are noted in the private
sessions repository (`kspmod/notable-mods.md`, "Licences"; style-guide sec. 2 item 6).

**For when cs19 moves forward** (on a form then, not now):

1. MechJeb in the development game?
2. The link: straight to MechJeb at run time, or only through kOS?
3. Its own switch on the panel, or the kOS switch covering both?

## 9. Prior art, reviewed (2026-12-03)

The playing session read both projects of the **Prior art** row at their source (its full page, with the code
references: `kspmod/ai-mcp-projects-compared.md`, private). For option 1 (kOS's terminal) and for any kOS work:

- **[caseys/ksp-mcp](https://github.com/caseys/ksp-mcp), the one to learn from.** Worth taking (as ideas, or as code
  under its licence's terms): a completion marker built by concatenation, so kOS's echo of the command cannot match
  it; stripping kOS's screen codes (kOS sends a screen diff, not a stream); answering telnet's terminal type as
  "xterm"; choosing the CPU by id or part tag; a versioned status script on the craft's disk; triggers guarded by a
  flag and cleared when done; MechJeb's planner through `ADDONS:MJ` with a wait before reading its result. To avoid:
  Ctrl+C and Ctrl+K on every connect, and `REBOOT` as a fallback (both kill a running program); errors coming back as
  timeouts with kOS's text lost; polling a busy CPU; triggers that print, wait or loop; checking a mod by its folder.
  Its MechJeb route needs a development build of MechJeb and the author's own fork of the kOS addon.
- **[codecraft3r/ksp-mcp](https://github.com/codecraft3r/ksp-mcp), mostly a warning.** It never picks a CPU, reads the
  terminal for a fixed time instead of finding a command's end, and its telemetry read parses its own echo. Worth
  taking: cutting a node's burn on `VDOT(v0, nd:DELTAV)`; guarding staging triggers with `STAGE:NUMBER`;
  `@LAZYGLOBAL OFF`.
- **From the other projects, for cs19:** a kOS program as a flight-plan step (begin, judge whether it is finished,
  control, end with a reason); a warning when kOS, MechJeb or anything else steers while one of our holds does;
  kOS and the MechJeb addon found by their loaded assemblies, not by folders; each part's kOS name tag; the CPU's
  electric charge, instructions per update and disk checked; kOS's own compile and run errors given to the AI. kOS
  pauses with the game, so it fits AI Freeze.
- **Still to try when kOS is in:** whether triggers outlast the program that set them (the evidence conflicts); the
  instructions-per-update and disk limits.

## History

| Date | Change |
| --- | --- |
| 2026-12-03 | Sec. 9 (new): the playing session's review of the two projects in the **Prior art** row and what the other AI projects for KSP 1 suggest for cs19; their licences moved out of this page into the private sessions repository (one has no licence file). |
| 2026-12-03 | Sec. 8 (new): MechJeb2 as a second option beside kOS, its benefits, costs and the questions for later (Chris, relayed by the playing session: "Can you add the benifit section to having this mod"; the draft and facts the playing session's); the **Prior art** row: two MCP servers that drive kOS (Chris's request). Still in the backlog; nothing installed. |
| 2026-12-03 | Chris's answers (form `Mac-1203-a45e`, 5 to 8): the change in the backlog, this document kept up to date; option 3 then 2; the kOS switch beside Realtime AI, with each run asked Yes or No in the panel for the first flights (sec. 4); kOS an option, never a dependency. |
| 2026-12-03 | Written as a first design (Chris: "Let us write upcs19 as the KOS link."), after the comparison of kOS, kRPC, MechJeb, Smart Parts and the game's Alarm Clock (Chris: "Is there a MOD out there already that has better flight programming?"). kOS's releases, telnet page and addon pattern read on the web; kOS not installed. No code. |
