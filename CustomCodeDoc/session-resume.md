---
name: session-resume
description: Where the work on our KSP AI Bridge fork stands now -- the branch and base commit, what is uncommitted and why, the decisions taken, the one next action and the to-do list. Read it first in every session, then compare it with git. One current section, overwritten as the work moves.
metadata:
  status: current
  owner: Chris
  written: 2026-12-01
---

# Session resume

**How to use it.** Run [`session-start-and-checkpoint.md`](session-start-and-checkpoint.md) first, then read this. If
it disagrees with `git status` / `git log`, **git wins and this note is stale**: say so, then fix it. Overwrite this
note, don't append: the history is in git and the [CHANGELOG](CHANGELOG.md).

## 2026-12-02 -- the game moved to `~/Projects/SourceCode-Personal/KSP`; cs05 pushed; Chris reboots, then cs03 to cs05 into the game

**Now (2026-12-02, about 12:41 PM PST):**

| | |
| --- | --- |
| **Branch** | `main`: upstream's `v0.11.0` (`1e730cd`) + `174bb2d` (CustomCodeDoc, our scripts, `LICENSE.md`) + `1e2ef62` (cs01, the README) + `60462d8` (the wiki) + `b0143dc` (commit references) + `cf89f14` (after the first push) + `e506059` (call-home review, F03), + `e9c4d36` (the game journal, F04) + `d6a4df1` (the flight rules, Flights 2 to 6, F05, F06) + `18efb15` (cs02) + `ae2996b` (cs02 objectives both ways, cs03, `bridge_check.py`) + `82f7ab9` (the journal moved out) + `fae90d6` (both sessions' notes, F07) + `55b0697` (how the two sessions work) + `fc875f9` (cs04) + `0b7efc5` (cs05) + `d77e596` (the game's new place) + `184a9c6` (the development environment) + `1bdfdbb` (the journal's `CLAUDE.md` named) + `2cd6c6e` (its settings) + `805f0b8` (cs02 to cs05 in the game), all pushed (`origin/main` = `805f0b8`) |
| **Uncommitted** | cs05 1.1.0 to 1.5.2 (the panel's look and layout, the toggle's words, the footer, the box following the cursor), cs06 (the version and build in it) and cs07 (the AI's status in color, `AiStatus.cs`): code, documents, register rows; `bridge_check.py` 1.4.0; the fork's versioning (style-guide sec. 2 item 4, cs06 sec. 3); the Steam copy's removal; the two sessions' names and Remote Control (style-guide sec. 1 item 8); the CHANGELOG, this note. **In the game:** build `20261202133431`, seen working but for the box's scrolling (Chris to try with his keys). `./build.sh dev` is allowed for this session (`.claude/settings.local.json`, local), after the playing session's "clear" |
| **Git settings here** | This repository's config: the noreply author address and `credential.username mrchriswanderson`; the Keychain holds Chris's token for this repository (on a fresh clone, session-start-and-checkpoint sec. 1 step 4) |
| **Remotes** | `origin` (ours); `upstream` fetch-only, tags `v0.7.0` to `v0.11.0` fetched |
| **The game journal** | Its own repository: [`mrchriswanderson/ksp-ai-bridge-sessions`](https://github.com/mrchriswanderson/ksp-ai-bridge-sessions), on this Mac at `../ksp-ai-bridge-sessions/` (the noreply address, `credential.username mrchriswanderson`), `origin/main` = `42ad044`, pushed, clean; licensed CC BY 4.0. A local `.mcp.json` there (kept out of git by its `.gitignore`) gives a chat started there the ksp tools, with `KSP_DIR` set. Written only by the playing session (style-guide sec. 1 item 8); its 10 links back into this repository are broken until it repoints them |
| **The two sessions** | `KSP AI Bridge Devlopment` (this one, spelled so) and `KSP AI Bridge Connection` (the playing one, in `../ksp-ai-bridge-sessions/`), both under Claude Remote Control; the names are their addresses for messages (style-guide sec. 1 item 8) |
| **Upstream** | `main` at `v0.11.0`, in our history; wiki `be03b39`, `wiki/` current; `IshiakiZ/ksp-ai-bridge#1` open. `upstream-check.sh`: PASS 4, WARN 0 |
| **The game** | **At `~/Projects/SourceCode-Personal/KSP` since 2026-12-02** (Chris reinstalled it there): the GOG edition of KSP 1.12.5, build 03190 (the same build as Steam's), both expansions, no quarantine flag; the bridge's development install copied over unchanged (the loader `AIBridgeDev.dll`; since 1:05 PM build `20261202130548`, with cs02 to cs06); the save `default` identical to the Steam copy's (`persistent.sfs` of 07:17, game time 26,245 s, seven quicksaves, `Survey Hopper` and `First Flight`). Started once there (10:03 to 10:06) before the bridge was copied in: its `KSP.log` has no bridge lines and no exceptions. **`KSP_DIR` and `DOTNET_ROOT` are set in Chris's `~/.zshrc`** (session-start-and-checkpoint sec. 0); both `.mcp.json` carry `KSP_DIR`. A shell or session started before 2026-12-02 about 10:50 AM lacks them. The Steam copy was uninstalled by Chris (2026-12-02); Steam left its `saves` folder, with the four other saves ("Carters save", "Chris", "Sandbox", "Sandbox-2"): not to be deleted without his word. Flown so far: Flights 1 to 8 in `default`; where that game stands is the journal's [`default/game-resume.md`](https://github.com/mrchriswanderson/ksp-ai-bridge-sessions/blob/main/default/game-resume.md) |

**Decided** (2026-12-01, Chris): follow the methodology of Chris's other projects; update only as needed,
follow upstream, help upstream with pull requests after we fix and test. The agent checks in when Chris asks in
that turn; a push is a separate yes. Our files are CC BY 4.0. Work items: the CHANGELOG for now.

| Phase | Status |
| --- | --- |
| 1. Read the mod and the methodology | Done |
| 2. `CustomCodeDoc/`, our scripts, the wiki fixed, cs01 | Done, committed and pushed |
| 3. Chris's decisions on style-guide sec. 10 | Done (question 4, the memory copy, left as recommended: not yet) |
| 4. The bridge installed (development build) and a first flight | Done: Flight 1 flown and recovered (career save `default`), the game journal written |
| 5. The first push to `origin` | Done: history rebuilt (no trace of the other project), the noreply address as author |
| 6. cs02, career contracts | Built, pushed, partly tried: listing, the objective events and accept work; decline and cancel to try |
| 7. cs03, research and world firsts | Built, compiled, committed (not pushed); the read-only checks written (`bridge_check.py`); not yet in the game |
| 8. The game journal in its own repository | Done: `ksp-ai-bridge-sessions`, licensed CC BY 4.0; removed here |
| 9. cs04, the input locks and the game's log | Built, compiled, pushed; not yet in the game |
| 10. cs05, the panel's font and chat box | Built and compiled, uncommitted; not yet in the game |

**The one next action** (after Chris's reboot, with KSP started by him): cs03, cs04 and cs05 into the game
(one `KSP_DIR=~/Projects/SourceCode-Personal/KSP ./build.sh dev`, no flight running), `bridge_check.py`; if the buildings still will not click, `input_locks` says
which lock (cs04); then Survivability researched in `default` and the game saved (form
`Mac-1202-584b`, 6 to 8); then cs02's decline and cancel in a test career save `contracts-test` (9). Chris starts
the playing session's new chat in `../ksp-ai-bridge-sessions/`: it reads that repository's `CLAUDE.md` by itself, and
its `CHANGELOG.md` lists its first jobs (the 10 links, its `README.md`). Later: the AI picking a contract itself (10); each session committing in its own repository, to look at
again (12). Claude desktop still waits for Chris's review.

### To do

- [x] Check in the document updates and `LICENSE.md`
- [x] The other project's names out of our documents and out of the history
- [x] The first push to `origin`, with the GitHub noreply address as author (ref `Mac-1201-7487.1`)
- [x] cs01 `LIVE-VERIFIED`: the README seen on our fork's GitHub page
- [x] Check in and push the updates after the push (form `Mac-1201-59f4`)
- [ ] Claude desktop: Chris reviews first ("Let me review first"); the steps are in the CHANGELOG's top entry
- [x] First start of KSP with the development install (panel shown; log clean)
- [x] A first flight, from a new Claude session: flown in the career save `default` instead of a sandbox, on the
      player's request and Chris's "Launch" (`CustomCodeGame/default/flight-log.md`, Flight 1)
- [x] Check in the game journal and F04 (Chris's word, with his commit message)
- [x] Push them to `origin` (`e9c4d36`, Chris: "Sure push")
- [ ] F04 (`ksp_wait` reports only its last slice): check the fix, draft for upstream when Chris wants it offered
- [ ] F05 (a plan's second staging step fails on the cool-down), F06 (a plan survives a quickload) and F07 (a timed-out
      `wait` fails the plan, undocumented): read the code,
      draft for upstream when Chris wants them offered
- [x] Check in the survey flights' journal updates, `flight-rules.md` and F05, F06 (`d6a4df1`, Chris's word and
      message)
- [x] Check in cs02 as a separate commit (Chris: "check in your changes as a separate change")
- [x] Push `d6a4df1` and the cs02 commit (`18efb15`, Chris: "Please push the other changes"); before any push from
      now on, check the other session (style-guide sec. 1 item 1)
- [ ] cs02 (contracts): listing, the objective events and accept seen working (accept twice in `default`, at Chris's
      request); decline and cancel still to try, with Chris's word (cs02 sec. 3); the playing session needs a new
      chat to see `ksp_contracts`; objectives now reported both ways, "now met" and "no longer met" (`ContractApi.cs`
      1.2.0, compiled, not yet in the game)
- [ ] cs03 (research, world firsts): built and compiled; into the game with Chris's word, then the read-only checks
      (`bridge_check.py`), then research and buy with Chris's word (cs03 sec. 3); check in when Chris asks
- [x] Move the game journal into its own repository, `ksp-ai-bridge-sessions` (Chris, 2026-12-02): its history
      pushed there; `CustomCodeGame/` removed here (uncommitted), the references repointed
- [x] Check in everything, here and in the journal's repository (Chris, 2026-12-02, before a restart)
- [x] Push both repositories (form `Mac-1202-584b`, 3 and 4: `fae90d6` here, `2ff7ead` there)
- [x] cs04 (the input locks, the game's log): written, compiled, pushed (`fc875f9`)
- [x] cs05 (the panel's font, the chat box): written, compiled, pushed (`0b7efc5`); into the game with cs03 and cs04,
      then tried in the panel (cs05 sec. 3)
- [x] The game's new place checked (`~/Projects/SourceCode-Personal/KSP`), `KSP_DIR` in both `.mcp.json`
- [ ] After the reboot: cs03 into the game, the checks, Survivability in `default`, the game saved; then
      `contracts-test` for cs02's decline and cancel
- [ ] The playing session repoints the journal's 10 links into this repository (they were relative:
      `../CustomCodeDoc/...`)
- [ ] The panel: a Setup page with its own button (Chris, 2026-12-02: the port from the footer, who sent the last
      command, and what else is set up there).
- [ ] The panel, as Chris answered (form `Mac-1202-8eab`): the "no AI" lines in red, "Bridge offline", the note
      under the box dropped (cs07); a "still here" signal from the MCP server (a new change set); the middle with
      flight events and career news and a picker setting for the conversation only, a "flat" button style,
      dividers (cs05); then into the game after the playing session's flights and its "clear". His question: a
      "Thinking..." line while the AI works (answered with what the bridge can tell).
- [ ] Chris could not click the space centre's buildings: what KSP's input-lock list (Alt+F12) shows
- [ ] Chris reviews style-guide sec. 8.1: headers and footers for every file we create, C# included
- [ ] F01, F02 and F03: draft for upstream when Chris wants them offered
- [x] Call-home review of `v0.11.0` (`reference/call-home-review.md`); repeated at each merge
- [ ] Switch work items to GitHub issues on our fork when the first upstream fix begins (style-guide sec. 10,
      question 2)
