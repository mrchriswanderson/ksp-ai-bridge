---
name: cs03-research-and-milestones
description: Change set cs03 -- research and world firsts for the AI. Plugin commands and two MCP tools, ksp_research and ksp_milestones, that show the tech tree (what is researched, what can be researched next and for how much science, which parts each node gives, which researched parts are still to buy), research a node and buy a part the way the R&D building does, list the world firsts done and still open, report each new one in the event log, and name the milestone behind a world-first contract. Why, the design, how it was tried, and how to keep it through an upstream merge.
metadata:
  status: current
  owner: Chris
  written: 2026-12-02
---

# cs03 -- Research and world firsts

**What this is.** The record of our change that lets the AI see and use the tech tree, and see the world firsts
("milestones"): why, what it changes, how it was tried, how to keep it through an upstream merge, and what retires
it.

**What this is not.** Contracts: they are cs02 ([`cs02-contracts.md`](cs02-contracts.md)). cs03 only adds, in cs02's
`ContractApi.cs`, the milestone behind a world-first contract's objective (sec. 2.2).

| | |
| --- | --- |
| **Change set** | `cs03` |
| **Status** | `IN PROGRESS` |
| **Touches** | `src/AIBridge/Api/ResearchApi.cs` and `src/AIBridge/Api/MilestoneApi.cs` (new, ours); `src/AIBridge/Api/ContractApi.cs` (ours, cs02's: 1.1.0); `src/AIBridge/Api/Registry.cs` (1 marker, 2 lines); `mcp/ksp_mcp.py` (3 markers: the two tools, their activity words; the line in the operating notes gone, cs23 F20: `ksp_research` and `ksp_milestones` already say it); `mcp/ksp_local.py` (1 marker: `ksp_research` in the core set); `CustomCodeBuildScripts/bridge_check.py` (new: the read-only checks, sec. 3.1) |
| **Upstream** | To offer as a pull request once flown, after cs02 or with it, on Chris's yes (style-guide sec. 7) |
| **Related** | The game journal's lesson L03 ([`lessons-learned.md`](https://github.com/mrchriswanderson/ksp-ai-bridge-sessions/blob/main/lessons-learned.md), in the journal's repository); [cs02](cs02-contracts.md); [style-guide](../style-guide.md) sec. 4 and sec. 8.1 |

## 1. Why (Chris, 2026-12-01 and 2026-12-02)

- The game journal's lesson L03: "The bridge cannot see or accept contracts, nor research tech." cs02 answered the
  first half. The bridge sees the science points and that a part is locked ("needs tech: <id>"), but not the tree: not
  what a node costs, what it needs first, or which parts it gives.
- Chris: "Does the mod see the research tree and what is next or can be purchased for science?" Then: "Does the MCP
  have access to the 'World First Milestones'?" It saw the world-first *contracts* (cs02), whose one objective reads
  "Achieve goal", but not the record of firsts done. Then: "please write up CS03 and code it."
- Who decides what to research (form `Mac-1201-d7e7`, question 2; and `Mac-1202-3f1a`, the milestones in cs03): not
  answered when the work began, so the recommended answers were taken; Chris confirmed both (form `Mac-1202-584b`,
  questions 14 and 15): **the AI researches or buys only what the mission in hand needs, and says what and why with
  `ksp_chat reply` first; anything else is the player's choice**; and the world firsts belong in cs03.

## 2. What it changes

### 2.1 The plugin: `src/AIBridge/Api/ResearchApi.cs` (new)

| Command | Does | Notes |
| --- | --- | --- |
| `research` | The tech tree as this save has it | Read-only and always allowed. The save's science and funds; the R&D building's limit on a node's cost; whether parts come free with their research (the difficulty setting `BypassEntryPurchaseAfterResearch`); `researched` (the node ids); `next`, the nodes whose parents are researched, each with its cost, whether it can be researched now and why not, and its parts with their entry costs; `to_buy`, researched parts not yet bought. `id` gives one node in full (its parents and children with their states, every part); `part` gives the node that has that part; `all: true` lists every node in short |
| `research_unlock` | Researches a node | At the space centre or in an editor. The R&D building's checks, in its order: not researched yet; its parents (all of them, or any one where the tree says so); the building's cost limit; enough science, asked of the game's currency query as the building asks it. Then the same calls: the science spent, the node unlocked by the game's own `UnlockProtoTechNode` (which also buys its parts where the difficulty says so), the "technology researched" event, the tree and part list refreshed. Replies with the science before and after and the parts it gives |
| `research_buy` | Buys a researched part | At the space centre or in an editor. The way the editor's own purchase button does it: the part added to its node's bought parts and the "part purchased" event fired, on which the game takes the entry cost from the funds; its identical parts (the game's `identicalParts`) come with it free, as in the game. Refused when not researched, already bought, unaffordable, or when parts come free in this game |

- **A node** is named by its id (`basicRocketry`) or a unique part of its title ("Basic Rocketry"); a part as
  `ksp_parts` names it (its name or its title).
- **Career and science games.** Research works in both; in a science game there are no funds and parts are not
  bought. In a sandbox, every command says there is no research.

### 2.2 The plugin: `src/AIBridge/Api/MilestoneApi.cs` (new) and `ContractApi.cs` 1.1.0

| What | Does |
| --- | --- |
| `milestones` | Read-only and always allowed. The game's record of world firsts (its progress tree): the firsts done (first launch, reaching space, the records, the space centre's landings and points of interest), and for each world reached, which of its firsts are done, by crew or uncrewed, and which are still open; and the worlds not reached yet |
| The event log | A world first done (`world first: Orbit (Kerbin)`) and a world reached for the first time (`world reached: Mun`) go into the flight's event log (`ksp_events`, so `ksp_wait`'s replies and the narrator), from a small component on the bridge's own object, as cs02's contract news does. Records broken again and again (altitude, speed, distance, depth) are left out: they are many in every ascent |
| The player's research (`MilestoneApi.cs` 1.1.0) | The player's own research in the R&D building goes into the event log too, named as theirs: `researched by the player: Survivability (45 science)`, from the game's `OnTechnologyResearched` when the building names the node (the AI's own research names none, and `ResearchApi` notes it as `researched: ...`). For the AI panel's career news (cs05 1.7.0, Chris, form `Mac-1202-8eab` answer 6) and for an AI reading `ksp_events` |
| A world-first contract's objective | cs02 read "Achieve goal" and no target. `ContractApi.cs` 1.1.0 reads the milestone the objective holds (the game's `ProgressMilestone`): `milestones: [{goal: "ORBIT", body: "Kerbin", crew: ...}]` |

### 2.3 `src/AIBridge/Api/Registry.cs`

Two lines, `ResearchApi.Register(host);` and `MilestoneApi.Register(host);`, under a `// FORK: cs03` marker.

### 2.4 The MCP server: `mcp/ksp_mcp.py` and `mcp/ksp_local.py`

- **`ksp_research`**, `action` `list` / `research` / `buy`, with `id`, `part` and `all`. Its description carries the
  rule in sec. 1.
- **`ksp_milestones`**, read-only.
- Their words for the panel while they run (`DOING`): "looking at the research", "looking at the world firsts".
- One line in the operating notes ("How to work"): a part marked locked needs research; `ksp_research` says which
  node, what it costs and whether it can be had now.
- `ksp_local.py`: `ksp_research` in the `CORE` set.

## 3. How it was tried

### 3.1 The tests: what is automatic, and what is not

Upstream has no automated tests: its checks are the compile and flying in the game. Ours are in three layers:

1. **Offline, every time** (no game needed): `./build.sh check` compiles both variants against the game's own
   libraries, so every name used from the game is checked; `python3 -m py_compile` on the two Python files; the MCP
   server's tool list; the `FORK:` markers counted.
2. **Read-only, against the running game:** `CustomCodeBuildScripts/bridge_check.py` (new). It calls only commands
   that change nothing (`status`, `contracts`, `research`, `milestones`) and checks each reply: its fields are there,
   and its numbers agree (each `next` node's parents are researched; nothing is both researched and next; no part is
   both to buy and bought; each contract's id is unique; the active count is within the limit). PASS, WARN or FAIL
   per check, as `upstream-check.sh` reports. Run after every hot reload and every upstream merge: it catches a
   change in the game or in upstream's code that breaks ours.
   With the game running it also reads the game's own logs since the game started, straight from the files: each
   distinct exception (`Player.log`, with its stack) and error line (`KSP.log`) is a WARN. `bridge_check.py
   --game-errors [N]` prints them in full for a flight's report: the clock time (KSP.log's), how often, the stack,
   whether our code is in it, and the N lines before the first (20 by default). It works whether or not the bridge
   answers (Chris, 2026-12-02: "Yes add a ... bridge_check.py step that lists each distinct error").
3. **By hand, with Chris's word:** anything that changes a save (research, buy, accept, decline, cancel), each in a
   test career save or, where it is the player's own choice anyway, in `default`; each result recorded in the table
   below. The refusals are tried by hand too: a refusal that went wrong would change the save.

### 3.2 Plan

1. `./build.sh check`, `py_compile`, the tool list, the markers (layer 1).
2. Into the running game with `./build.sh dev`, **with Chris's word and only when no flight is running** (the other
   session plays `default`).
3. `research` and `milestones` in `default`, checked against the R&D building and the save; `bridge_check.py`
   (layer 2).
4. A contract's milestone: `contracts id: "Escape"` shows `milestones` on its objective.
5. `research_unlock`, `research_buy` and the refusals (in flight; parents missing; over the R&D limit; not enough
   science; not researched; already bought) (layer 3). Chris's word (form `Mac-1202-584b`, questions 6 to 8): cs03
   into the game, and the first research in `default`: **Survivability** (15 science: heat shields, the Mk2-R
   radial parachute, a barometer). Then save the game, so the research outlives a restart.
6. A world first in a real flight: the event in `ksp_events`.

Results (2026-12-02, Mac, KSP 1.12.5):

| Step | Result |
| --- | --- |
| Before | The game's code read first (its own library, with a small read-only metadata probe, no decompiler): `RDTech.ResearchTech` (the R&D building: state, currency query, `GetScienceCostLimit`, `AddScience`, `UnlockTech`), `ResearchAndDevelopment.UnlockProtoTechNode` (marks the node researched and, where parts come free, buys them; spends no science), `ProgressNode.AwardProgressRandomTech` (the game's own research outside the building: `UnlockProtoTechNode`, `RefreshTechTreeUI`, the contract definitions told), the editor's `PartListTooltipController.onPurchaseProceed` and `Funding.onPartPurchased` (the purchase and who takes the funds). The only listener of "technology researched", in the game and its two expansions, reads nothing from the event, so firing it with no building's node is safe |
| 2 | Hot-swapped (2026-12-02, about 11:34 AM, the new install at `~/Projects/SourceCode-Personal/KSP`, at the main menu, no flight, no playing session): `./build.sh dev` published `20261202113346`; `Player.log`: the old bridge stopped, `v0.11.0 listening`, `[AIBridgeDev] loaded AIBridge.Core.20261202113346.bin`; no exception. `research` and `milestones` wait for a save (steps 3 to 6) |
| 1 | `./build.sh check`: `ok: compiles`, both variants, after one fix (`ContractDefs.TechResearched` is not public: the event is fired instead). `py_compile`: both files. `ksp_mcp.py tools`: 47 (45 before). Markers: cs02 5, cs03 6. `bridge_check.py`: PASS 10, WARN 2, FAIL 0; the two WARN are `research` and `milestones` unknown to the build running in the game (cs02's), as expected before step 2 |

## 4. After an upstream merge

- `ResearchApi.cs`, `MilestoneApi.cs` and `ContractApi.cs` are ours: check they still compile (`./build.sh check`).
- `Registry.cs`, `ksp_mcp.py` and `ksp_local.py` are upstream's: check each `FORK: cs03` marker is still there, with
  the lines under it (`grep -n 'FORK: cs03' src/AIBridge/Api/Registry.cs mcp/ksp_mcp.py mcp/ksp_local.py`: 6
  markers).
- Run `bridge_check.py` in the game.
- If upstream adds research or milestones of its own, compare them with this, and retire what it covers (sec. 5).

## 5. What retires it

Upstream taking it, from our pull request or in its own way. Then the markers go, the two files are deleted, and
the register says `RETIRED`.

## History

| When | What |
| --- | --- |
| 2026-12-03 | `MilestoneApi.cs` 1.2.0: the game's `CelestialBodyTransfer` shown as `CrewTransfer`, and its news says what it is (a kerbal moved into a craft from another launch, `CelestialBodyTransfer.OnCrewTransfer` read with the probe): read as it stood it looked like a change of sphere of influence (the two-game flights' log review; Chris: "Also work on fixing the bugs and next items ion the list"). |
| 2026-12-03 | The line in the server's instructions moved into the tool's own description, and its marker gone (F20, cs23 part 1, form `Mac-1203-bdb1`, answer 1): Claude Code shows only the first 4,096 characters of the instructions, and our lines pushed upstream's past the cut. The instructions keep one bullet of ours, cs23's. |
| 2026-12-02 | `bridge_check.py` 1.16.0: the game's errors since it started, from its own logs, and `--game-errors` for a flight's report (Chris: "Yes add a ... bridge_check.py step that lists each distinct error"); first run on Flight 14-2's `NullReferenceException`: its time 23:08:45, the game's stack, the two "Warping to UT" lines before it. |
| 2026-12-02 | `ResearchApi.cs` 1.0.1: each node of the tree once. Found by cs10's try in the game: with the R&D building open, the game's tree list (`RDTechTree.TechTreeNodes`) holds every node twice, its `SpawnTechTreeNodes` loading the tree again into the list without emptying it, and the second copies have no parents linked; `research` listed all 63 unresearched nodes as next (`bridge_check.py`: 49 with parents not researched). Now 63 nodes, 7 next (build `20261202153722`); `bridge_check.py` 1.8.1 checks each node once. |
| 2026-12-02 | `MilestoneApi.cs` 1.1.0: the player's research in the R&D building in the event log, "researched by the player: ..." (for cs05's career news in the panel). Compiled; not yet in the game. |
| 2026-12-02 | Chris's answers (form `Mac-1202-584b`): the two rules taken confirmed; into the game and Survivability researched in `default`, after his reboot (the game was not running). |
| 2026-12-02 | Written, with the code (Chris: "please write up CS03 and code it"). The game's own research and purchase paths read from its code first, so the commands follow them. |
