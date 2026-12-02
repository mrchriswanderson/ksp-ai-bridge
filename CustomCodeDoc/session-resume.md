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

## 2026-12-01 -- set up and checked in; the development build working in the game; not yet pushed

**Now (2026-12-01, about 10:15 PM PST):**

| | |
| --- | --- |
| **Branch** | `main`: upstream's `v0.11.0` (`1e730cd`) + `e057582` (CustomCodeDoc, our scripts) + `1baf3bd` (cs01, the README) + `da194dc` (the wiki) + `0f1600c` (decisions, `LICENSE.md`) + the clean-up commit. **Not pushed.** |
| **Before the first push** | Git history still holds the other project's names (`e057582`, `0f1600c`) and Chris's personal email as the author of every commit: Chris decides how to push (CHANGELOG, top entry) |
| **Remotes** | `origin` (ours); `upstream` fetch-only, tags `v0.7.0` to `v0.11.0` fetched |
| **Upstream** | `main` at `v0.11.0`, in our history; wiki `be03b39`, `wiki/` current; `IshiakiZ/ksp-ai-bridge#1` open. `upstream-check.sh`: PASS 4, WARN 0 |
| **The game** | KSP 1.12.5, stock with both expansions. The development install is in it and seen working (loader + build `20261201220313`; the panel shows; `tools/rpc status` answers). `.mcp.json` written (excluded from git) |

**Decided** (2026-12-01, Chris): follow the methodology of Chris's other projects; update only as needed,
follow upstream, help upstream with pull requests after we fix and test. The agent checks in when Chris asks in
that turn; a push is a separate yes. Our files are CC BY 4.0. Work items: the CHANGELOG for now.

| Phase | Status |
| --- | --- |
| 1. Read the mod and the methodology | Done |
| 2. `CustomCodeDoc/`, our scripts, the wiki fixed, cs01 | Done, committed (not pushed) |
| 3. Chris's decisions on style-guide sec. 10 | Done (question 4, the memory copy, left as recommended: not yet) |
| 4. The bridge installed (development build) and a first flight | Installed and working; first flight next |
| 5. The first push to `origin` | Waiting on Chris: history and author address |

**The one next action:** Chris decides how the first push goes; then a **new** Claude session in this folder, the
`ksp` server approved, for a first try in a sandbox save.

### To do

- [x] Check in the document updates and `LICENSE.md` (`0f1600c`)
- [x] The other project's names out of our documents (the clean-up commit)
- [ ] The first push to `origin`: Chris decides on the history and the author address first
- [x] First start of KSP with the development install (panel shown; log clean)
- [ ] A first flight in a sandbox save, from a new Claude session (ask Chris first)
- [ ] Chris reviews style-guide sec. 8.1: headers and footers for every file we create, C# included
- [ ] F01 and F02: draft for upstream when Chris wants them offered
- [ ] Switch work items to GitHub issues on our fork when the first upstream fix begins (style-guide sec. 10,
      question 2)
