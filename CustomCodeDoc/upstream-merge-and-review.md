---
name: upstream-merge-and-review
description: The procedure for taking an upstream release of KSP AI Bridge (an IshiakiZ/ksp-ai-bridge tag such as v0.12.0) into our fork and reviewing it -- the merge commands, what to read in the release against our change sets and the upstream ledger, the compile check, the short flight in the game, and what to record. Run it by name -- "run upstream-merge-and-review for v0.12.0".
metadata:
  status: current -- not yet run; the fork has carried nothing but CustomCodeDoc/ so far
  owner: Chris
  written: 2026-12-01
---

# Upstream merge and review

**What this is.** How a new upstream release comes into our `main`, and how we check that it did not undo anything we
carry. Ask any agent: **"run upstream-merge-and-review for `<tag>`"**.

**What this is not.** Watching upstream between releases, and our offers to upstream, are in
[`upstream-tracking.md`](upstream-tracking.md). What we carry is in the [change set register](change-sets/README.md).

| | |
| --- | --- |
| **Upstream's releases** | One commit each, tagged `vX.Y.Z`, made in Ishiaki's private workspace. The commit message is the release note: `KSP AI Bridge 0.11.0: the camera takes a field of view (fov).` |
| **Branch** | `upstream-merge/<YYYYMMDD><letter>`, `a` first, never reused that day |
| **Before** | A clean, committed tree ([`session-start-and-checkpoint.md`](session-start-and-checkpoint.md) sec. 2) and the `upstream` remote |
| **Time** | Steps 1-4: minutes. Step 5 (the flight): 10 to 30 minutes of Chris's game; ask first |

> **RULE 0 applies.** Switching branches and merging are Chris's. The agent does every read-only step, then asks one
> question that names the exact command, recommended option first.

## 1. Before the merge

1. `git status` is clean. If not: checkpoint first.
2. The remote is there, fetch only:

   ```sh
   git remote -v 2>&1    # expect: upstream https://github.com/IshiakiZ/ksp-ai-bridge.git (fetch) and DISABLE (push)
   git fetch upstream --tags 2>&1
   ```
3. Run the regular check. Its `code:` line names upstream's newest release, and its `wiki:` lines say whether the wiki
   moved too:

   ```sh
   CustomCodeBuildScripts/upstream-check.sh
   ```
4. Name the release and the one before it, and see what changed:

   ```sh
   git tag --list 'v*' --sort=-v:refname | head -3
   git log -1 --format='%h %ad%n%B' --date=short <new tag>
   git diff --stat <old tag> <new tag>
   ```

   Comparing the two tags shows upstream's change alone, without our `CustomCodeDoc/` and change sets.

## 2. The merge (Chris, or the agent on Chris's yes)

```sh
git switch -c upstream-merge/<YYYYMMDD>a main
git merge --no-ff --no-commit <new tag>
```

`--no-commit` leaves the merged result staged and uncommitted, for review in VS Code. **Never squash.** A conflict is
resolved by keeping upstream's code and putting our change set back on top of it, in upstream's style; the change
set's document says what the change is. **`README.md`** (cs01) is the one to expect: upstream changes it in most
releases. Take upstream's and redo cs01 by its sec. 4, even when git merged it without a conflict.

## 3. Review what came in

For each item, write the answer in the merge's CHANGELOG entry.

1. **Our change sets.** For each row in the register, read upstream's change to its collision files
   (`git diff <old tag> <new tag> -- <files>`), and check that its `FORK:` markers are all still there
   (`grep -rn 'FORK: csNN' src mcp tools *.sh *.py`, against the count in its document). Did upstream do the same
   thing itself? Then the change set can retire.
2. **The ledger.** For each `FILED` and `WATCHING` row in [`upstream-tracking.md`](upstream-tracking.md): did this release
   take it? Move it to `IN UPSTREAM` (with the tag), and to `IN MAIN` once this merge is committed.
3. **Upstream's promises.** No new dependency: the Python still imports the standard library only (bar
   `mcp/voice_worker.py`), the plugin still builds against the game's own libraries (`tools/build/common.sh`). Flag
   anything new to Chris.
4. **The version** moved in both `src/AIBridge/Core/BridgeHost.cs` (`Version`) and `mcp/ksp_mcp.py`
   (`SERVER_VERSION`). They are upstream's; we never change them.
5. **What the AI is told.** A change to the tool descriptions or operating notes in `mcp/ksp_mcp.py` changes how the
   AI flies. Read those hunks in full.
6. **The wiki.** Upstream keeps its wiki in a repository of its own, and has updated it with its releases (0.9.0,
   0.10.0). Our `wiki-orig/` is **upstream's wiki with two formatting fixes**, for comparing and reviewing, made by
   [`CustomCodeBuildScripts/wiki_sync.py`](../CustomCodeBuildScripts/wiki_sync.py) and never by hand (Chris,
   2026-12-01: "It's not going to be a perfect copy. It will be formatting issues mostly"):
   - **each paragraph and list item is one line.** Upstream breaks its lines at about 110 characters. GitHub joins
     them again, but Obsidian shows every break, so the pages read ragged;
   - **a link to another page names its file**: `(Limits)` becomes `(Limits.md)`. The GitHub wiki links pages by
     name, but GitHub's file view, VS Code and Obsidian need the file.

   Nothing else changes. The script checks that each page's words are the same before and after, and writes nothing if
   not. On 2026-12-01 GitHub's own renderer drew all 15 pages the same before and after the fixes.

   ```sh
   python3 CustomCodeBuildScripts/wiki_sync.py check     # read-only; a WARN line names each page upstream changed
   python3 CustomCodeBuildScripts/wiki_sync.py update    # rewrites wiki-orig/ from upstream's latest; commits nothing
   ```

   **Then carry upstream's changes into our wiki, `wiki/`, by hand** (Chris: "create a folder wiki-orig that has the original wikis ... The wiki-orig is just for comparing and reviewing. Let's start making changes in the wiki folder itself"). `wiki/` is upstream's pages changed to
   match our build, and pages of our own (style-guide sec. 6):
   - read the diff of `wiki-orig/` (`git diff wiki-orig/`): what upstream changed;
   - make the same change in `wiki/`, keeping ours where a page differs (`diff -r wiki-orig wiki` shows where);
   - read it against `wiki/AI-Guides/` too: a tool or behaviour they describe may have changed;
   - a row in `CHANGELOG-wiki.md` for each page changed, naming upstream's wiki commit.

   Then review `wiki/` in VS Code: the diff is upstream's change alone, already fixed. Read what changed (the Limits
   and What-has-been-flown pages say what upstream tried), and put the wiki commit the script printed in "Last
   checked" in [`upstream-tracking.md`](upstream-tracking.md). Between releases the same two commands serve whenever
   `upstream-check.sh` says the wiki has moved. **Never edit `wiki/` by hand**: `update` rewrites it. A correction we
   offer upstream is written against upstream's own page, wrapped as upstream wraps it.
7. **Does the release call home?** Repeat the search of
   [`reference/call-home-review.md`](reference/call-home-review.md) sec. 5 on `git diff <old tag> <new tag>`. A new
   URL, network library or launched program goes in the merge's CHANGELOG entry and to Chris, and the review is
   brought up to date.

   For how the game itself does something a release touches (a career feature, an event, a building), see
   [`reference/game-sources.md`](reference/game-sources.md): the game's code first, then its own files, then the
   [KSP wiki](https://wiki.kerbalspaceprogram.com/wiki/Main_Page).

## 4. Compile and check (no question needed)

```sh
./build.sh check                                   # expect: ok: compiles
python3 -m py_compile mcp/*.py install.py && echo ok   # expect: ok
```

## 5. Try it in the game (ask Chris first)

Install with `./build.sh release` (or `./setup.sh` on a new machine), start KSP, and in a sandbox save made for the
test:

1. The AI Bridge panel appears once the game has loaded.
2. `tools/rpc status` answers; `tools/mcp_call.py ksp_status '{"all": true}'` returns the game's state.
3. What the release changed, in the smallest flight that shows it (the release note says what).
4. What our change sets do, each by the check in its document.

Record what was tried, on what, and what happened, with numbers (style-guide sec. 5.2).

## 6. Record and hand over

1. A CHANGELOG entry: `## <date> -- upstream-merge: KSP AI Bridge <new tag>`, with the answers from sec. 3, the
   checks from sec. 4 and sec. 5, and the status (`AWAITING REVIEW` until Chris commits).
2. Update your session's resume (in the sessions repository) and "Last checked" in [`upstream-tracking.md`](upstream-tracking.md).
3. Hand Chris the commit message (`upstream-merge: KSP AI Bridge <new tag>`). When he asks, the agent checks it in;
   merging the branch into `main` and pushing each wait for his yes.

## History

| When | What |
| --- | --- |
| 2026-12-03 | sec. 3 item 6: `wiki-orig/` is upstream's wiki for comparing; after an update, upstream's changes are carried into `wiki/`, our wiki, by hand, each in `CHANGELOG-wiki.md` (Chris: "create a folder wiki-orig that has the original wikis ... The wiki-orig is just for comparing and reviewing. Let's start making changes in the wiki folder itself"). |
| 2026-12-02 | sec. 3 item 7: where to look up how the game does something, `reference/game-sources.md` and the KSP wiki (Chris: "link the Wiki to the review documents"). |
| 2026-12-01 | sec. 3 item 7 (new): the call-home search on each release (Chris: "Can you check the code for any call back to a site?"). |
| 2026-12-01 | sec. 2: `README.md` (cs01) is taken from upstream and cs01 redone at every merge that changes it (Chris: "Please finish fixing the README.md"). |
| 2026-12-01 | sec. 3 item 6: `wiki/` is upstream's wiki with two formatting fixes (one line per paragraph and list item; page links name their files), made and refreshed by `wiki_sync.py`, never by hand (Chris: "we need to fix the wiki, as there are returns inside of the code ... document this in our upstream merge process and make sure that we keep the wiki up to date and check regularly for any changes, as we should the upstream code"). sec. 1 step 3: `upstream-check.sh` first. |
| 2026-12-01 | Written for this fork, from the merge procedure of Chris's other projects, shortened for an upstream that ships one commit per release and has no test suite (Chris: "follow the upstream code"). Not yet run: our `main` is upstream's `v0.11.0`. |
