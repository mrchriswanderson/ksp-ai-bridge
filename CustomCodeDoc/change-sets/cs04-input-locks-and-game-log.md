---
name: cs04-input-locks-and-game-log
description: Change set cs04 -- the game's input locks and its log for the AI. Plugin commands and an MCP tool, ksp_debug, that list KSP's input locks (what each blocks, whether it blocks the space centre's buildings, whether it is the bridge's own), clear one or all of them as the game's debug window does, and show the game's log (errors, warnings, a search; or the end of Player.log), so a stuck lock or an error can be found without the Alt+F12 debug window. Why, the design, how it was tried, and how to keep it through an upstream merge.
metadata:
  status: current
  owner: Chris
  written: 2026-12-02
---

# cs04 -- Input locks and the game's log

**What this is.** The record of our change that lets the AI (and us) see and clear KSP's input locks and read the
game's log, as the game's own debug window (Alt+F12; Option+F12 on a Mac) does: why, what it changes, how it was
tried, how to keep it through an upstream merge, and what retires it.

| | |
| --- | --- |
| **Change set** | `cs04` |
| **Status** | `IN PROGRESS` |
| **Touches** | `src/AIBridge/Api/DiagnosticsApi.cs` (new, ours); `src/AIBridge/Api/Registry.cs` (1 marker, 1 line); `mcp/ksp_mcp.py` (2 markers: the tool, its activity words; its line in the operating notes moved into the tool's description, cs23 F20); `CustomCodeBuildScripts/bridge_check.py` 1.1.0 (its markers and two read-only checks) |
| **Upstream** | To offer as a pull request once tried, on Chris's yes (style-guide sec. 7) |
| **Related** | [cs03](cs03-research-and-milestones.md) (`bridge_check.py`); style-guide sec. 4 and sec. 8.1 |

## 1. Why (Chris, 2026-12-02)

- Chris could not click the R&D building or the other buildings at the space centre. The bridge's own panel lock
  was free and nothing was on screen; the game's debug window, which lists every input lock and can clear them,
  did not open on his Mac (Option+F12: F12 is the Mac's volume key without Fn).
- Chris: "Is there a way our MOD can enable things like that?"; then (form `Mac-1202-c94e`, question 3) "Yes -
  Does the AI Bridge have access to the same message/log window to review if issues?" It had not: nothing in the
  bridge read the game's log or its input locks.

## 2. What it changes

### 2.1 The plugin: `src/AIBridge/Api/DiagnosticsApi.cs` (new)

| Command | Does | Notes |
| --- | --- | --- |
| `input_locks` | The game's input locks (`InputLockManager.lockStack`) | Read-only, always allowed. Per lock: its name, what it blocks in the game's own words (`ControlTypes`: the largest named groups first, so "KSC_ALL" rather than its twenty parts), whether it blocks the space centre's buildings (`KSC_FACILITIES`), whether it is the bridge's own (`AIBridge...`). Also whether the buildings are blocked now, and by which locks |
| `input_locks_clear` | Removes one lock (`id`), or every lock (`all: true`) | As the game's debug window does (`RemoveControlLock`, `ClearControlLocks`). Replies with the locks before and after. A lock held by a running window comes back while that window lasts (the bridge's panel takes its own again while the pointer is over it) |
| `game_log` | The game's log, as the debug window's console shows it | Read-only, always allowed. Every line Unity logs from the time the bridge started (a listener, 1,000 lines kept), each with its time, its kind (error, exception, warning, log) and, for errors, the first lines of where it came from. `level`: `error`, `warning` (errors and warnings, the default) or `all`; `contains`: a word to look for; `lines`: how many (40; up to 300); `since`: only lines after an id. `file: true` reads the end of `Player.log` instead (`Application.consoleLogPath`): everything since the game started, before the bridge loaded or a hot reload included, without kinds |

- The log listener lives on the bridge's own object, like cs02's and cs03's watches, so a hot reload unhooks it.
- Nothing here changes a save; clearing locks changes only what the mouse and keys may do until something sets a
  lock again.

### 2.2 `src/AIBridge/Api/Registry.cs`

One line, `DiagnosticsApi.Register(host);`, under a `// FORK: cs04` marker.

### 2.3 The MCP server: `mcp/ksp_mcp.py`

- **`ksp_debug`**, `action` `locks` / `clear_lock` / `log`, with `id`, `all`, `level`, `contains`, `lines`, `since`
  and `file`.
- Its words for the panel while it runs (`DOING`): "checking the game's locks and log".
- One line in the operating notes ("How to work"): when the player says clicks or keys do nothing, look at the
  locks; when something fails without a reason, look at the game's log.

## 3. How it was tried

The three layers of cs03 sec. 3.1: offline (compile, markers, tools), read-only in the game (`bridge_check.py`), and
by hand with Chris's word for what changes the game (here: clearing a lock).

Plan:

1. `./build.sh check`, `py_compile`, the tool list, the markers.
2. Into the game with cs03's hot-swap (Chris's word, form `Mac-1202-584b` question 6; no flight running).
3. `input_locks` at the space centre: the bridge's panel lock appears while the pointer is over the panel and goes
   when it leaves; if the buildings will not click, which lock blocks them.
4. `game_log` with `level: error`, and with `file: true`: the same lines as `Player.log`.
5. `input_locks_clear` on a stuck lock, with Chris's word, and the buildings clicked again.

Results:

| Step | Result |
| --- | --- |
| Before | Read from the game's code (cs03's probe): `InputLockManager.lockStack` is a `Dictionary<string, ulong>`, with `RemoveControlLock`, `ClearControlLocks` and `PrintLockStack` (what the debug window shows); `ControlTypes` has 87 names, groups among them (`KSC_ALL`, `EDITOR_LOCK`, `ALL_SHIP_CONTROLS`); Unity's `Application.logMessageReceivedThreaded` and `consoleLogPath` are there. KSP's `settings.cfg` on this Mac: the modifier key is `LeftAlt`/`RightAlt` (Option) |
| 2, 3, 4 | Into the game with cs03 (2026-12-02, about 11:34 AM, the new install at `~/Projects/SourceCode-Personal/KSP`, at the main menu, no flight, no playing session). `input_locks`: `AIBridgePanel`, `AIBridgeTyping` (the panel's, while the pointer was over it and the box had the keys), and later `applicationFocus`: **the game's own lock while its window is not in front, which blocks the buildings**; a lock that outlives a click back into the game would explain Chris's buildings that would not click (2026-12-02 morning). `game_log` `level: error`: none since the bridge started. `bridge_check.py` 1.2.1: PASS 14, WARN 1 (that lock), FAIL 0 |
| 1 | `./build.sh check`: `ok: compiles`, both variants, at the first try. `ksp_mcp.py tools`: 48 (47 before). `bridge_check.py` 1.1.0 `--offline`: PASS 6 (markers cs02 5, cs03 6, cs04 4), FAIL 0 |

## 4. After an upstream merge

- `DiagnosticsApi.cs` is ours: check it still compiles (`./build.sh check`).
- `Registry.cs` and `ksp_mcp.py` are upstream's: check each `FORK: cs04` marker is still there, with the line under
  it (`grep -n 'FORK: cs04' src/AIBridge/Api/Registry.cs mcp/ksp_mcp.py`: 4 markers).
- If upstream adds a log or lock command of its own, compare and retire what it covers (sec. 5).

## 5. What retires it

Upstream taking it, from our pull request or in its own way. Then the markers go, `DiagnosticsApi.cs` is deleted,
and the register says `RETIRED`.

## History

| When | What |
| --- | --- |
| 2026-12-05 | `game_log`'s lines, from the listener and from Player.log, have every saved LunaMultiplayer server's host and anything shaped like an IP address taken out (`DiagnosticsApi.cs` 1.0.1, `Multiplayer.ScrubAll`): LMP logs the address it connects to, and these lines reach the AI's transcript ([cs35](cs35-multiplayer-connect.md) sec. 8, R2). Not installed yet. |
| 2026-12-03 | The line in the server's instructions moved into the tool's own description, and its marker gone (F20, cs23 part 1, form `Mac-1203-bdb1`, answer 1): Claude Code shows only the first 4,096 characters of the instructions, and our lines pushed upstream's past the cut. The instructions keep one bullet of ours, cs23's. |
| 2026-12-02 | Written, with the code (Chris, form `Mac-1202-c94e`, question 3). The game's lock manager and Unity's log hooks read from their code first. |
