---
name: session-start-and-checkpoint
description: What to do at the start of every working session in this repository (state, git, upstream, the wiki copy) and at every stopping point, so that a lost session loses no work and no lesson. Run it by name -- "run session-start-and-checkpoint".
metadata:
  status: current
  owner: Chris
  written: 2026-12-01
---

# Session start and checkpoint

**What this is.** The steps at the start of every session, and at every checkpoint. Ask any agent: **"run
session-start-and-checkpoint"**. Assume the session can be lost at any moment: what is not in the repository is gone.

**What this is not.** Where the work stands is [`session-resume.md`](session-resume.md). How we work is
[`style-guide.md`](style-guide.md). Upstream is checked by a script (step 5); the other steps are run by hand, and
there is no start-up hook yet.

| | |
| --- | --- |
| **The regular check** | [`CustomCodeBuildScripts/upstream-check.sh`](../CustomCodeBuildScripts/upstream-check.sh): upstream's code, its wiki, its issues and pull requests. Read-only, about 2 seconds; `--brief` shows only WARN and FAIL |
| **Machine** | Chris's Mac; KSP 1.12.5 (GOG edition) at `~/Projects/SourceCode-Personal/KSP` since 2026-12-02. **Set `KSP_DIR=~/Projects/SourceCode-Personal/KSP`** for `build.sh`, `tools/rpc` and `bridge_check.py`, which otherwise look in the Steam folder (a second copy, still installed); the ksp MCP server has it in `.mcp.json` |
| **Toolchain** | .NET SDK (Homebrew `dotnet`; 11.0.100 on 2026-12-01), Python 3.8 or later (`/usr/bin/python3`, 3.9.6) |
| **Related** | [`upstream-tracking.md`](upstream-tracking.md) sec. 1 (the upstream check); [`upstream-merge-and-review.md`](upstream-merge-and-review.md) |

> **RULE 0, as set for this project:** the agent checks in when Chris asks for it in that turn, and says when it is
> time to ask. Pushing, merging and switching branches each need his yes ([style-guide](style-guide.md) sec. 1).

## 1. At the start of every session

1. **Say which model you are**, and at which effort, in the first reply.
2. **Today's date** in Los Angeles: `TZ=America/Los_Angeles date +%F`.
3. **Read [`session-resume.md`](session-resume.md)**, then compare it with git. If they disagree, git wins: say so and fix
   the note.

   ```sh
   git status --short 2>&1; git log --oneline -5 2>&1; git branch --show-current 2>&1
   ```
4. **The upstream remote** is there and cannot push (a fresh clone has none):

   ```sh
   git remote -v 2>&1
   # if "upstream" is missing -- ask Chris first, it changes .git/config:
   git remote add upstream https://github.com/IshiakiZ/ksp-ai-bridge.git
   git remote set-url --push upstream DISABLE
   ```

   And the author address: commits here are authored with Chris's GitHub noreply address, never his personal one
   (Chris, 2026-12-01). It lives in this repository's `.git/config`, so a fresh clone needs it again:

   ```sh
   git config --local user.email 2>&1    # expect: 952494+mrchriswanderson@users.noreply.github.com
   git config user.email 952494+mrchriswanderson@users.noreply.github.com   # if it is missing or different
   ```

   And the GitHub account to push as: this Mac's Keychain also holds a login for another GitHub account, which git
   offers for every github.com remote unless told whose login to use; GitHub then refuses the push (403, 2026-12-01).

   ```sh
   git config --local credential.username 2>&1    # expect: mrchriswanderson
   git config credential.username mrchriswanderson   # if it is missing
   ```
5. **Has upstream moved?** Every session, as for the code, so for the wiki (Chris, 2026-12-01: "check regularly for
   any changes, as we should the upstream code"):

   ```sh
   CustomCodeBuildScripts/upstream-check.sh
   ```

   Tell Chris of every WARN, and act on it:

   | WARN | What to do |
   | --- | --- |
   | `code: upstream's main ... is not in our history` | Upstream has released or committed more: [`upstream-merge-and-review.md`](upstream-merge-and-review.md) |
   | `code: no upstream remote` / `can push` | Step 4 |
   | `wiki: ... differs` / `new upstream` / `in wiki/, not upstream` | Upstream changed its wiki (or someone edited `wiki/`): `python3 CustomCodeBuildScripts/wiki_sync.py update`, then review `wiki/` in VS Code (upstream-merge-and-review sec. 3 item 6) |
   | `items: ... is open and not in upstream-tracking.md` | Add a row to [`upstream-tracking.md`](upstream-tracking.md); read it for anything that touches what we use or carry |
   | `items: ... is now closed` / `merged` | Update that row |
6. **The local exclusions** (`.git/info/exclude`, never tracked) hold `.mcp.json` and `.obsidian/` (style-guide
   sec. 10 question 3). On a fresh clone they are missing: add them again.

   ```sh
   grep -qx '.mcp.json' .git/info/exclude || printf '.mcp.json\n.obsidian/\n' >> .git/info/exclude
   ```
7. **Ask before anything that takes over 5 minutes or touches the game** (style-guide sec. 1 item 3).
8. **Playing a game?** The game journal is its own repository, [`ksp-ai-bridge-sessions`](https://github.com/mrchriswanderson/ksp-ai-bridge-sessions) (on this Mac,
   `../ksp-ai-bridge-sessions/`). Read its `README.md` sec. 2, the lessons learned and that save's `game-resume.md`
   before the first flight command.

## 2. At every checkpoint (a stopping point, before a risky step, the end of a session)

| Kept by | Survives |
| --- | --- |
| Commit and push to `origin` | Everything, including a lost disk |
| Commit only | Anything but a lost disk |
| The working tree | A closed session, but not a lost disk or a stray `git checkout` |
| The session transcript, Claude's memory | Only this machine's Claude; the repository does not have it |

1. **[`session-resume.md`](session-resume.md)**: the state, the decisions with their dates, the one next action, the
   to-do list. Kept current as the work moves, not only at the end.
2. **[`CHANGELOG.md`](CHANGELOG.md)**: an entry for every change, amended as it moves.
3. **Lessons go into the repository**, not only into memory: a rule in the style guide, a row in
   [`upstream-tracking.md`](upstream-tracking.md), a note in a change set's document.
4. **Hand over** what changed, file by file, and a commit message in its own cut-and-paste block. When Chris asks,
   the agent checks it in; a push to `origin` waits for his yes.
5. **After every flight**, the game journal, in its own repository ([`ksp-ai-bridge-sessions`](https://github.com/mrchriswanderson/ksp-ai-bridge-sessions), its
   `README.md` sec. 2): the save's `flight-log.md`, `CHANGELOG.md` and `game-resume.md`, and `lessons-learned.md`.
   The session that plays writes it; the development session does not (style-guide sec. 1 item 8).

**When to recommend a check-in:** when code or a script changed, when a piece of work is done, before a risky step,
and at the end of a session. A result written into the documents alone can wait for the next one.

## History

| When | What |
| --- | --- |
| 2026-12-02 | The game's new place, `~/Projects/SourceCode-Personal/KSP`, and `KSP_DIR` for the scripts (Chris installed it there). |
| 2026-12-01 | sec. 1 step 8 and sec. 2 step 5: the game journal, read before playing and written after every flight (Chris: "save resume files ... history of flights and lessons learned"). |
| 2026-12-01 | sec. 1 step 4: `credential.username mrchriswanderson`, after the first push was refused with another account's stored login. |
| 2026-12-01 | sec. 1 step 4: the author address, Chris's GitHub noreply address, set again on a fresh clone (Chris, form `Mac-1201-2675`). |
| 2026-12-01 | RULE 0 as eased for this project (the agent checks in when Chris asks); sec. 1 step 6: `.mcp.json` and `.obsidian/` excluded, with the line for a fresh clone; sec. 2 step 4 (Chris, form `Mac-1201-c881`). |
| 2026-12-01 | sec. 1 step 5: `upstream-check.sh` every session, the wiki with the code, and what to do about each WARN (Chris: "make sure that we keep the wiki up to date and check regularly for any changes, as we should the upstream code"). |
| 2026-12-01 | Written for this fork, from the procedure of Chris's other projects without its containers, workspace-check script and dev groups (Chris: "follow the methodology for interactions"). The upstream check and the local exclusions are this project's own. |
