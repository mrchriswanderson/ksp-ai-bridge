---
name: custom-code-build-scripts
description: Our own scripts for the KSP AI Bridge fork -- the regular check of upstream (code, wiki, issues and pull requests) and the script that keeps wiki/ as upstream's wiki with our formatting fixes. Never shipped in the mod's downloads. Open it to find which script does what.
metadata:
  status: current
  owner: Chris
  written: 2026-12-01
---

# CustomCodeBuildScripts

**What this is.** The scripts we write for working on this fork. They are ours, not upstream's: each carries our
header and footer ([style-guide](../CustomCodeDoc/style-guide.md) sec. 8.1), and `package.sh` never puts them in the
downloads.

**What this is not.** Upstream's own build scripts (`build.sh`, `setup.sh`, `package.sh`, `tools/`) are described in
[`wiki/Developing.md`](../wiki/Developing.md) and [style-guide](../CustomCodeDoc/style-guide.md) sec. 5.1.

| Script | What it does | Changes anything? |
| --- | --- | --- |
| [`upstream-check.sh`](upstream-check.sh) | The regular check of upstream, every session and before a merge: is upstream's `main` in our history, is the `upstream` remote fetch-only, is `wiki/` current, is there an issue or pull request upstream that [`upstream-tracking.md`](../CustomCodeDoc/upstream-tracking.md) does not know of. About 2 seconds. | No |
| [`wiki_sync.py`](wiki_sync.py) | `check`: is `wiki/` upstream's latest wiki with our two formatting fixes (one line per paragraph and list item; page links naming their files)? `update`: rewrite `wiki/` so it is. | `update` rewrites `wiki/` only, and commits nothing |
| [`bridge_check.py`](bridge_check.py) | The read-only checks of our change sets (cs02 to cs05): offline, their markers, the Python compiling and the MCP tools; then, if the game answers, the replies of `status`, `contracts`, `research`, `milestones`, `input_locks`, `game_log` and `panel_look` (asked with nothing) checked for their fields and for agreeing with themselves. After every hot reload and every upstream merge. | No: it calls only commands that change nothing, and never prints the bridge's token |
| [`md_join.py`](md_join.py) | `check FILE...` / `fix FILE...`: each paragraph and list item of a Markdown file on one line, its words unchanged. Used by `wiki_sync.py`, and by change set cs01 for `README.md`. | `fix` rewrites the files named, and commits nothing |

Each prints its use with `--help` and its version with `--version`. What to do about each WARN:
[session-start-and-checkpoint](../CustomCodeDoc/session-start-and-checkpoint.md) sec. 1 step 5.

## History

| When | What |
| --- | --- |
| 2026-12-02 | `bridge_check.py` 1.2.0: cs05 (the panel's font). |
| 2026-12-02 | `bridge_check.py` 1.1.0: cs04 (the input locks; the game's log). |
| 2026-12-02 | `bridge_check.py` 1.0.0, change set cs03 (Chris: "How are we writing tests for these changes?"). |
| 2026-12-01 | `md_join.py` 1.0.0, the line joining taken out of `wiki_sync.py` (now 1.0.1) for `README.md` too (Chris: "Please finish fixing the README.md"). |
| 2026-12-01 | Started with `upstream-check.sh` 1.0.0 and `wiki_sync.py` 1.0.0 (Chris: "we need to fix the wiki ... make sure that we keep the wiki up to date and check regularly for any changes, as we should the upstream code"). |
