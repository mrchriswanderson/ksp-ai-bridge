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

**Now (2026-12-02, about 6:56 PM PST):**

| | |
| --- | --- |
| **Branch** | `main`: upstream's `v0.11.0` (`1e730cd`) + `174bb2d` (CustomCodeDoc, our scripts, `LICENSE.md`) + `1e2ef62` (cs01, the README) + `60462d8` (the wiki) + `b0143dc` (commit references) + `cf89f14` (after the first push) + `e506059` (call-home review, F03), + `e9c4d36` (the game journal, F04) + `d6a4df1` (the flight rules, Flights 2 to 6, F05, F06) + `18efb15` (cs02) + `ae2996b` (cs02 objectives both ways, cs03, `bridge_check.py`) + `82f7ab9` (the journal moved out) + `fae90d6` (both sessions' notes, F07) + `55b0697` (how the two sessions work) + `fc875f9` (cs04) + `0b7efc5` (cs05) + `d77e596` (the game's new place) + `184a9c6` (the development environment) + `1bdfdbb` (the journal's `CLAUDE.md` named) + `2cd6c6e` (its settings) + `805f0b8` (cs02 to cs05 in the game) + `a52e201` (cs05 to cs07, v0.11.1), + `66ef959` (the panel: cs05 1.6.0 and 1.7.0, cs07's status area, cs08) + `1527d42` (cs09 to cs11) + `95d8f30` (cs12, `bridge_check.py` 1.11.0), all pushed (`origin/main` = `95d8f30`); then a docs commit (the push recorded, the KSPedia's place), not pushed |
| **Uncommitted** | Nothing here: everything of 2026-12-02 is committed, in three commits after `a52e201`, and pushed, then a docs commit not yet pushed (Chris: "You can check in the files as needed with the right messages assgined to them for check in"): the panel (cs05 1.6.0 and 1.7.0, cs07's status area, cs08); cs09 to cs11 (the crew, the buildings and strategies, the game's pre-flight checks, F10; the probe, the KSPedia export, `game-sources.md`); cs12 (the tracking station and the map; `bridge_check.py` 1.11.0). **Pushed** (Chris: "Yes push"; `ListAgents` first: KSP AI Bridge Connection running, in its own repository). The sessions repository is the playing session's (it does its own check-ins); being private on GitHub, it keeps `kspedia/` (Squad's) and `kspwiki/` by Chris's decision. **In the game:** build `20261202182950` (everything above, cs12 since 5:40 PM, its `show_vessel` fix since 6:30 PM; each hot-swap after the playing session's "clear"; `bridge_check.py` PASS 47, WARN 0, FAIL 0); Chris to try the panel's Map button in flight; Chris to look at the middle's news, the picker's "Middle" and "Buttons" rows and Take controls in the middle. `./build.sh dev` is allowed for this session (`.claude/settings.local.json`, local), after the playing session's "clear" |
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
- [x] The panel, as Chris answered (form `Mac-1202-8eab`): the "no AI" lines in red, "Bridge offline", the note
      under the box dropped (cs07); a "still here" signal (cs08); the middle with flight events and career news and
      "Middle" in the picker, flat buttons, dividers (cs05 1.6.0, 1.7.0): written and compiled
- [x] Into the game after Flight 11, with a fresh "clear": cs05 1.7.0, Take controls in the middle, the middle's
      words fix (build `20261202144645`, `bridge_check.py` PASS 28, WARN 1, FAIL 0)
- [ ] Chris tries the "Middle" and "Buttons" rows, the news lines during a flight, and the box's cursor-following
      (form `Mac-1202-8eab` question 10); the heartbeat once the playing session's MCP server restarts
- [ ] F09 (a plan's `plan` step at level-1 buildings): draft for upstream when Chris wants it offered
- [x] cs09 (the crew roster and hiring): written, compiled, into the game (build `20261202145856`), `crew` checked
- [ ] cs09 step 3: one hire with Chris's word; a promotion's news after a crewed recovery
- [x] cs10 (the buildings and strategies), read-only: written, into the game three times, fixed, `bridge_check.py`
      PASS 43 (build `20261202153918`)
- [x] cs10's actions written and in the game (`building_upgrade`, `strategy_activate`, `strategy_end`); a refusal tried
- [x] cs10 step 4, an upgrade: the Launch Pad to level 2 by the playing session on Chris's word (50,000; 140 t)
- [ ] cs10 step 4, the rest with Chris's word: a strategy activated and ended; a damaged building, a collapse
- [x] cs11 (F10 fixed here): the game's pre-flight checks at launch and in `ksp_build` / `ksp_craft`; Orbiter 1's
      mass stop seen with `check_only`
- [ ] cs11 steps 3 and 4: `craft_info`'s `preflight` in the editor against the game's Launch button; a real launch
- [x] cs12 items 1 to 4 (the Map button, launches in `vessels`, the map on a vessel, `show_vessel`): written, compiled
- [x] cs12 into the game (build `20261202174020`): `vessels`' launches seen (the debris)
- [x] cs12: the map's focus on a vessel in the tracking station (the debris selected, the game's log)
- [x] cs12 step 4: `show_vessel` from the space centre (failed, fixed in 1.0.1, works) and in the station
- [ ] cs12, needing a flight: the Map button for Chris; the map's focus in flight; `show_vessel` from a flight and its
      refusal while the autopilot flies; `crew` on a crewed vessel
- [ ] Backlog (Chris: "hold up ... and backlog it for now"): cs12 item 5, the tracking station's Recover and Delete on
      the player's word (cs12 sec. 6 has the game's paths and the proposal)
- [ ] Chris to decide: fork files' footers (his question, 2026-12-02; style guide)
- [ ] F10: draft for upstream when Chris wants it offered (our fix, cs11, as the pull request)
- [x] The KSPedia as Markdown for Obsidian (`../ksp-ai-bridge-sessions/kspedia/`; kept in that private repository by
      Chris's decision)
- [ ] Chris to choose: the science archive (what is left to collect where), the records' names in the news
- [ ] "Thinking...": option B (Claude Code hooks in the playing session's settings) not decided
- [ ] Chris could not click the space centre's buildings: what KSP's input-lock list (Alt+F12) shows
- [ ] Chris reviews style-guide sec. 8.1: headers and footers for every file we create, C# included
- [ ] F01, F02 and F03: draft for upstream when Chris wants them offered
- [x] Call-home review of `v0.11.0` (`reference/call-home-review.md`); repeated at each merge
- [ ] Switch work items to GitHub issues on our fork when the first upstream fix begins (style-guide sec. 10,
      question 2)
