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
| [`wiki_sync.py`](wiki_sync.py) | `check`: is `wiki-orig/` upstream's latest wiki with our two formatting fixes (one line per paragraph and list item; page links naming their files)? `update`: rewrite `wiki-orig/` so it is. `wiki/`, our wiki, is never touched: upstream's changes are carried into it by hand. | `update` rewrites `wiki-orig/` only, and commits nothing |
| [`bridge_check.py`](bridge_check.py) | The read-only checks of our change sets (cs02 to cs12): offline, their markers, the Python compiling, the MCP tools and each Markdown file's frontmatter reading as YAML; then, if the game answers, the replies of `status`, `contracts`, `research`, `milestones`, `input_locks`, `game_log`, `panel_look` (asked with nothing), `buildings`, `strategies`, `crew` and `vessels` (and in the editor `craft_info`) checked for their fields and for agreeing with themselves. After every hot reload and every upstream merge. | No: it calls only commands that change nothing, and never prints the bridge's token |
| [`ksp-probe/`](ksp-probe/Program.cs) | A read-only probe of the game's code (`Assembly-CSharp.dll`): a type's members, a method's calls and strings, who uses a member. Run with `dotnet run --project CustomCodeBuildScripts/ksp-probe -c Release -- "$DLL" type:Name ...` ([reference/game-sources](../CustomCodeDoc/reference/game-sources.md)). Not part of the mod: `build.sh` compiles only `src/` | No: it only reads the file |
| [`kspedia_export.py`](kspedia_export.py) | The game's KSPedia (`GameData/Squad/KSPedia/*.ksp`, compressed Unity bundles) exported as Markdown pages with their pictures, for reading in Obsidian: `python3 -I CustomCodeBuildScripts/kspedia_export.py ../ksp-ai-bridge-sessions/kspedia` (about 1.5 minutes; `--dump BUNDLE` shows one bundle's insides). Standard library only. **The output is Squad's text and pictures: never in a public repository** (the sessions repository keeps `kspedia/` because it is private: Chris's decision, 2026-12-02) | Writes only the folder named, replacing its pages; reads the game's folder |
| [`ksp-headless/`](ksp-headless/README.md) | Step M0 of the master-KSP proposal ([lmp-master-ksp](../CustomCodeDoc/reference/lmp-master-ksp.md)): a Dockerfile (Ubuntu 22.04, x86_64) and the steps to run KSP 1.12.5's Linux build without graphics on an x86_64 Linux machine. **The game is never in the repository**: its folder is unpacked from GOG's installers outside it and mounted. For [cs36](../CustomCodeDoc/change-sets/cs36-headless-master-ksp.md): `manifest.sh <KSP folder>` prints what a game has installed (build, terrain preset, folders, the SHA-256 of each plugin and part file; never LMP's `Data/` or `bridge.json`), compared between games with `diff`; `run.sh start / stats / stop / status` runs the master the same way every time and keeps each run's manifest, command, stats and logs in `$KSPH/runs/`, outside every repository | `manifest.sh`: no, it only reads. `run.sh`: starts and stops the container; writes only `$KSPH/runs/` |
| [`md_join.py`](md_join.py) | `check FILE...` / `fix FILE...`: each paragraph and list item of a Markdown file on one line, its words unchanged. Used by `wiki_sync.py`, and by change set cs01 for `README.md`. | `fix` rewrites the files named, and commits nothing |

Each prints its use with `--help` and its version with `--version`. What to do about each WARN:
[session-start-and-checkpoint](../CustomCodeDoc/session-start-and-checkpoint.md) sec. 1 step 5.

## History

| When | What |
| --- | --- |
| 2026-12-05 | `ksp-headless/manifest.sh` and `run.sh` 1.0.0, cs36 S1 (Chris: "Do we have a write up and cs for the ksp client in docker headless to keep all the files and runs in sync?"). |
| 2026-12-05 | `ksp-headless/` 1.0.0: the M0 test's image and steps, for a session on the x86_64 Linux machine (Chris: "We should be able to have you start working over there"). |
| 2026-12-03 | `wiki_sync.py` 1.1.0: keeps `wiki-orig/`, upstream's for comparing, instead of `wiki/`, now our wiki; `upstream-check.sh` 1.0.1, its notes (Chris: "create a folder wiki-orig that has the original wikis ... The wiki-orig is just for comparing and reviewing. Let's start making changes in the wiki folder itself"). |
| 2026-12-02 | `kspedia_export.py` 1.0.1: never in a public repository; the sessions repository keeps the export, being private (Chris's decision). |
| 2026-12-02 | `bridge_check.py` 1.11.0: offline, each Markdown file's frontmatter reads as YAML (VS Code's "Failed to parse frontmatter" on cs12's doc). |
| 2026-12-02 | `bridge_check.py` 1.9.0: cs11, `craft_info`'s pre-flight checks in the editor; 1.10.0: cs12, `vessels`' launches. |
| 2026-12-02 | `kspedia_export.py` 1.0.0 (Chris: "Can you create a Wiki in the ksp-ai-bridge-sessions with these KSPedia documents and format in Markdown file format so I can read with Obsidian?"); `bridge_check.py` 1.8.0 and 1.8.1: cs10, `buildings` (each upgrade's cost at the space centre) and `strategies`, each research node once; `ksp-probe/` 1.0.1: 8-byte constants shown. |
| 2026-12-02 | `ksp-probe/` (the read-only probe of the game's code, kept here after the one for cs03 was lost with a scratchpad); `bridge_check.py` 1.7.0: cs06 to cs09, `panel_look`'s middle and buttons, `crew`. |
| 2026-12-02 | `bridge_check.py` 1.2.0: cs05 (the panel's font). |
| 2026-12-02 | `bridge_check.py` 1.1.0: cs04 (the input locks; the game's log). |
| 2026-12-02 | `bridge_check.py` 1.0.0, change set cs03 (Chris: "How are we writing tests for these changes?"). |
| 2026-12-01 | `md_join.py` 1.0.0, the line joining taken out of `wiki_sync.py` (now 1.0.1) for `README.md` too (Chris: "Please finish fixing the README.md"). |
| 2026-12-01 | Started with `upstream-check.sh` 1.0.0 and `wiki_sync.py` 1.0.0 (Chris: "we need to fix the wiki ... make sure that we keep the wiki up to date and check regularly for any changes, as we should the upstream code"). |
