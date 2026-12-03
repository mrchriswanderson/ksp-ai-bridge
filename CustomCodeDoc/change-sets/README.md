---
name: change-sets
description: The register of every change our fork makes to upstream's files (IshiakiZ/ksp-ai-bridge), by number -- what each one is, its status, its document and where an upstream merge could collide with it. Check every upstream merge against it.
metadata:
  status: current -- one change set, cs01
  owner: Chris
  written: 2026-12-01
---

# Change set register

**What this is.** Every change our fork makes to a file that belongs to upstream, by number. Upstream does not know
about any of them, so an upstream release can undo one silently. **Check every upstream merge against this list**
([`upstream-merge-and-review.md`](../upstream-merge-and-review.md) sec. 3).

**What this is not.** Files of our own (`CustomCodeDoc/`, `CustomCodeBuildScripts/`) are not change sets: upstream
never touches them. Offers to upstream are in [`upstream-tracking.md`](../upstream-tracking.md).

> **Prefer no change set.** Offer the change upstream, or put it in a file of our own, first
> ([style-guide](../style-guide.md) sec. 2 item 3). A change set is what is left when neither will do.

## 1. The register

| # | Change set | Status | Document | Collision files | Upstream |
| --- | --- | --- | --- | --- | --- |
| `cs12` | The tracking station and the map: a Map / Ship button on the panel in flight; each launch's date, mission time and crew in the vessels list; the map centred on any vessel by name, in flight and in the tracking station; `show_vessel` (`ksp_vessels` `show`), the tracking station opened on a vessel | `IN PROGRESS` | [cs12](cs12-tracking-station-and-map.md) | `src/AIBridge/Core/BridgeHost.cs`, `src/AIBridge/Api/NavApi.cs`, `CameraApi.cs`, `Registry.cs` (1 marker each), `mcp/ksp_mcp.py` (2); `TrackingApi.cs` is ours | Could be offered with cs02, cs03, cs09 and cs10 once tried |
| `cs11` | The game's own pre-flight checks before the bridge's launch (part count, size, mass, experimental parts, cost, the site working, a control source), and reported by `ksp_build` and `ksp_craft` `info` (F10) | `IN PROGRESS` | [cs11](cs11-preflight-checks.md) | `src/AIBridge/Api/EditorApi.cs` (5 markers), `mcp/ksp_mcp.py` (3); `PreflightApi.cs` is ours | F10: to offer as a pull request once tried |
| `cs10` | The space centre for the AI: each building's level, what it allows now and next, the upgrade's cost, whether manoeuvre nodes are available; the Administration building's strategies; on the player's word, upgrading a building, activating and ending a strategy (`ksp_space_center`); upgrades and the AI's strategy changes in the event log | `IN PROGRESS` | [cs10](cs10-space-center-buildings-and-strategies.md) | `src/AIBridge/Api/Registry.cs` (1 marker), `mcp/ksp_mcp.py` (2); `SpaceCenterApi.cs` is ours | To offer as a pull request once tried, with cs02, cs03 and cs09 |
| `cs09` | The crew for the AI: the roster (roles, levels, experience, where each kerbal is), the applicants, the Astronaut Complex's limit and the next hire's cost; hiring as the Astronaut Complex hires; the roster's news in the event log (`ksp_crew`) | `IN PROGRESS` | [cs09](cs09-crew-roster-and-hiring.md) | `src/AIBridge/Api/Registry.cs` (1 marker), `mcp/ksp_mcp.py` (2); `CrewApi.cs` is ours | To offer as a pull request once tried, with cs02 and cs03 |
| `cs08` | An AI still here: its MCP server says so about once a minute (`chat_here`), so the panel's grey means "open but quiet" and red "no AI session open"; not counted among the commands | `IN PROGRESS` | [cs08](cs08-ai-still-here.md) | `mcp/ksp_mcp.py` (2 markers), `src/AIBridge/Core/BridgeHost.cs` (1), `src/AIBridge/Api/Registry.cs` (1) | To offer with cs07 once tried |
| `cs07` | The AI's status in color: the panel's heading and the toolbar button's "AI" green when an AI is connected, grey when idle, red when none is; one test of "connected" for the heading, the chat's lines and the button | `IN PROGRESS` | [cs07](cs07-ai-status-colors.md) | `src/AIBridge/Core/BridgeHost.cs` (8 markers), `src/AIBridge/Api/Company.cs` (4); `AiStatus.cs`, `PanelStatus.cs` are ours | To offer as a pull request once tried |
| `cs06` | The fork's version in the AI panel's title ("AI Bridge v0.11.0") and the running build's time in its footer ("build 26-12-02 11:34"); the fork's versioning, to settle | `IN PROGRESS` | [cs06](cs06-version-in-the-panel.md) | `src/AIBridge/Core/BridgeHost.cs` (1 marker); `BuildInfo.cs` is ours | Not offered as it is (our number); the build's time might be |
| `cs05` | The AI panel's look: a font picker ("Aa") and a size for all its text, the panel resizable with the conversation scrolling, a chat box that wraps, grows and takes Shift+Enter; the flight's and the career's news in the middle, flat buttons (`panel_look`) | `IN PROGRESS` | [cs05](cs05-panel-font-and-chat-box.md) | `src/AIBridge/Core/BridgeHost.cs` (16 markers: upstream's panel, often changed), `src/AIBridge/Api/Registry.cs` (1); `PanelLook.cs` is ours | To offer as a pull request once tried |
| `cs04` | The game's input locks (list, clear) and its log, as the Alt+F12 debug window shows them (`ksp_debug`) | `IN PROGRESS` | [cs04](cs04-input-locks-and-game-log.md) | `src/AIBridge/Api/Registry.cs`, `mcp/ksp_mcp.py` (4 markers); `DiagnosticsApi.cs` is ours | To offer as a pull request once tried |
| `cs03` | Research and world firsts for the AI: the tech tree, research a node, buy a part, the milestones done and open, their events, a world-first contract's milestone (`ksp_research`, `ksp_milestones`); the read-only checks `bridge_check.py` | `IN PROGRESS` | [cs03](cs03-research-and-milestones.md) | `src/AIBridge/Api/Registry.cs`, `mcp/ksp_mcp.py`, `mcp/ksp_local.py` (6 markers); `ResearchApi.cs`, `MilestoneApi.cs` are ours, and `ContractApi.cs` 1.1.0 | To offer as a pull request once flown, after cs02 or with it |
| `cs02` | Career contracts for the AI: list, accept, decline, cancel, objective targets and events (`ksp_contracts`) | `IN PROGRESS` | [cs02](cs02-contracts.md) | `src/AIBridge/Api/Registry.cs`, `mcp/ksp_mcp.py`, `mcp/ksp_local.py` (5 markers); `ContractApi.cs` is ours | To offer as a pull request once flown |
| `cs01` | `README.md`: each paragraph and list item on one line (`md_join.py`), "Works on" as a list, and the fork notice (CC BY 4.0: "say if you changed anything") | `LIVE-VERIFIED` (`1e2ef62`, on our fork's GitHub page) | [cs01](cs01-readme-formatting.md) | `README.md`: changed in six of upstream's first eight commits, so expect it at most merges; cs01 sec. 4 puts it back | Not offered (ours); the "Works on" list might be |

- **#**: `cs01`, `cs02`, ...: two digits, the next free number, **never reused**, even when one is retired.
- **Status**: the CHANGELOG's words (`IN PROGRESS`, `AWAITING REVIEW`, `COMMITTED`, `LIVE-VERIFIED`, `RETIRED`).
- **Collision files**: the upstream files it changes, which an upstream merge must be read against.
- **Upstream**: its row in `upstream-tracking.md` (`F01`, or `IshiakiZ/ksp-ai-bridge#N`), or why it is ours alone.

## 2. A change set's document

`csNN-<slug>.md`, with front matter (style-guide-development sec. 4), then:

1. A summary table: Change set, Status, Touches (each file, with its marker count), Upstream (offered? the ledger row),
   Related.
2. `## 1. Why (Chris, <date>)`, with his words.
3. `## 2. What it changes`, file by file, in upstream's style (style-guide sec. 4).
4. `## 3. How it was tried`: compiled in both variants, and the flight that shows it (style-guide sec. 5.2).
5. `## 4. What retires it`: usually "upstream takes it in a release".
6. `## History`, newest first.

Its markers in the code read `FORK: csNN -- CustomCodeDoc/change-sets/csNN-<slug>.md` (style-guide sec. 6).

## History

| When | What |
| --- | --- |
| 2026-12-01 | `cs01`: `README.md` formatting and the fork notice (Chris: "Please finish fixing the README.md"). |
| 2026-12-01 | Started, empty (Chris: "update only as needed, follow the upstream code"). |
