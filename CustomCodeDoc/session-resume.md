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

## 2026-12-02 -- the survey flights, the flight rules and cs02 checked in, not pushed

**Now (2026-12-02, about 6:40 AM PST):**

| | |
| --- | --- |
| **Branch** | `main`: upstream's `v0.11.0` (`1e730cd`) + `174bb2d` (CustomCodeDoc, our scripts, `LICENSE.md`) + `1e2ef62` (cs01, the README) + `60462d8` (the wiki) + `b0143dc` (commit references) + `cf89f14` (after the first push) + `e506059` (call-home review, F03), + `e9c4d36` (the game journal, F04), all pushed (`origin/main` = `e9c4d36`); then, **not pushed**, `d6a4df1` (the flight rules, Flights 2 to 6, F05, F06; Chris's message) and the commit "cs02: career contracts for the AI ..." (cs02, a separate check-in) |
| **Uncommitted** | Nothing |
| **Git settings here** | This repository's config: the noreply author address and `credential.username mrchriswanderson`; the Keychain holds Chris's token for this repository (on a fresh clone, session-start-and-checkpoint sec. 1 step 4) |
| **Remotes** | `origin` (ours); `upstream` fetch-only, tags `v0.7.0` to `v0.11.0` fetched |
| **Upstream** | `main` at `v0.11.0`, in our history; wiki `be03b39`, `wiki/` current; `IshiakiZ/ksp-ai-bridge#1` open. `upstream-check.sh`: PASS 4, WARN 0 |
| **The game** | KSP 1.12.5, stock with both expansions. The development install is in it and seen working (loader + build `20261201234237`, which has cs02; the panel shows; `tools/rpc status` answers). `.mcp.json` written (excluded from git). **Flown:** Flights 1 to 6 in the career save `default` (2 and 4 crashed and were reverted; three surveys completed); where that game stands is [`CustomCodeGame/default/game-resume.md`](../CustomCodeGame/default/game-resume.md); the rules are [`CustomCodeGame/flight-rules.md`](../CustomCodeGame/flight-rules.md). Two more contracts accepted on 2026-12-02 through cs02's `contract_accept` (the Mk16 test and the WinterOwl survey: 2 of 2 active), not yet flown |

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
| 6. cs02, career contracts | Built, checked in, partly tried: listing, the objective events and accept work; decline and cancel to try |

**The one next action:** Chris's yes to push the two commits, and his answers to forms `Mac-1201-524e` (cs02:
decline and cancel; the AI picking a contract from a new chat) and `Mac-1201-d7e7` (cs03, research). The next flight
is in the game journal ([`CustomCodeGame/default/game-resume.md`](../CustomCodeGame/default/game-resume.md)). Claude
desktop still waits for Chris's review (its steps are in the CHANGELOG entry "Pushed to origin; ...").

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
- [ ] F05 (a plan's second staging step fails on the cool-down) and F06 (a plan survives a quickload): read the code,
      draft for upstream when Chris wants them offered
- [x] Check in the survey flights' journal updates, `flight-rules.md` and F05, F06 (`d6a4df1`, Chris's word and
      message)
- [x] Check in cs02 as a separate commit (Chris: "check in your changes as a separate change")
- [ ] Push `d6a4df1` and the cs02 commit (Chris's yes)
- [ ] cs02 (contracts): listing, the objective events and accept seen working (accept twice in `default`, at Chris's
      request); decline and cancel still to try, with Chris's word (cs02 sec. 3); the playing session needs a new
      chat to see `ksp_contracts`
- [ ] Chris reviews style-guide sec. 8.1: headers and footers for every file we create, C# included
- [ ] F01, F02 and F03: draft for upstream when Chris wants them offered
- [x] Call-home review of `v0.11.0` (`reference/call-home-review.md`); repeated at each merge
- [ ] Switch work items to GitHub issues on our fork when the first upstream fix begins (style-guide sec. 10,
      question 2)
