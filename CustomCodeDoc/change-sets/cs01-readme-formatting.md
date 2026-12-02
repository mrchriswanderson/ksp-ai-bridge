---
name: cs01-readme-formatting
description: Change set cs01 -- upstream's README.md with each paragraph and list item on one line (as the wiki copy), its "Works on" paragraph as a list, and a fork notice that says what this fork changes (CC BY 4.0 asks for that). What it changes, how it was tried, and how to put it back after an upstream merge.
metadata:
  status: current
  owner: Chris
  written: 2026-12-01
---

# cs01 -- README.md: formatting and the fork notice

**What this is.** The record of our only change to upstream's `README.md`: why, what it changes, how it was tried, and
how to put it back on top of a new upstream README.

**What this is not.** The wiki's formatting is not a change set: `wiki/` is not one of upstream's files in this
repository, and is rewritten by `wiki_sync.py` (upstream-merge-and-review sec. 3 item 6).

| | |
| --- | --- |
| **Change set** | `cs01` |
| **Status** | `LIVE-VERIFIED` (`1e2ef62`, pushed 2026-12-01): on our fork's GitHub page the notice is a quotation, "Works on" a list of three, and the marker is not shown |
| **Touches** | `README.md` (one marker: `<!-- FORK: cs01 -- CustomCodeDoc/change-sets/cs01-readme-formatting.md -->`, line 1) |
| **Upstream** | Not offered: the joined lines and the notice are for this fork. The "Works on" list might be worth offering upstream, where the three systems run together in one paragraph; not drafted |
| **Related** | [`md_join.py`](../../CustomCodeBuildScripts/md_join.py); [style-guide](../style-guide.md) sec. 6 and sec. 10, question 5; [`upstream-merge-and-review.md`](../upstream-merge-and-review.md) sec. 2 |

## 1. Why (Chris, 2026-12-01)

- "We need to fix the wiki, as there are returns inside of the code that's causing it to be read differently in the
  markdown file." Upstream breaks its lines at about 110 characters; GitHub joins them again, Obsidian shows each break.
  Chris began joining the README's lines by hand the same evening, then: "Please finish fixing the README.md."
- Upstream's `LICENSE` (CC BY 4.0) asks anyone who passes the mod on to "say if you changed anything". This fork
  changes the README and the wiki's formatting, and adds files of its own, so its front page says so.

## 2. What it changes

1. **The lines are joined** (mechanical): each paragraph and list item is one line, by
   `python3 CustomCodeBuildScripts/md_join.py fix README.md`. The words are unchanged (the script checks), and GitHub's
   renderer draws the page the same before and after the join.
2. **"Works on" is a list** (by hand): upstream's one paragraph, "Mac: made and flown here. Windows 11: ... Linux:
   never run.", became three items, `* **Mac:** ...`, `* **Windows 11:** ...`, `* **Linux:** ...`, in the style of
   the README's other lists. Upstream's words are kept.
3. **The fork notice and the marker** (by hand): line 1 is the marker, an HTML comment that the page does not show;
   under the title, a quotation:

   > This is a fork of [Ishiaki's KSP AI Bridge](https://github.com/IshiakiZ/ksp-ai-bridge), kept close to it. Changed
   > here: the formatting of this page and of the wiki's copy in `wiki/`. Added: our own notes and scripts, in
   > `CustomCodeDoc/` and `CustomCodeBuildScripts/`.

   Keep it true: when the fork changes more, the notice says so.

## 3. How it was tried (2026-12-01)

- `md_join.py check README.md`: PASS.
- GitHub's renderer (`POST /markdown`, mode `markdown`), before and after the join: the same page.
- The final page through the same renderer: the notice is a quotation, "Works on" a list of three, and the marker's
  text appears nowhere on the page.

## 4. After an upstream merge

Whenever upstream's release changes `README.md` (it did in six of its first eight commits), the merge will conflict
there or leave our version stale. Put cs01 back on top of upstream's:

```sh
git checkout <new tag> -- README.md                           # upstream's README, as released
```

1. Add the marker as line 1, and the notice under the title (sec. 2 item 3), brought up to date.
2. If upstream's "Works on" paragraph is still there, make it the list again (sec. 2 item 2). If upstream changed it,
   keep upstream's words and make the same list of them.
3. Join the lines and check:

   ```sh
   python3 CustomCodeBuildScripts/md_join.py fix README.md     # expect: joined, or PASS if nothing to join
   grep -c 'FORK: cs01' README.md                              # expect: 1
   ```
4. Review the diff against upstream's in VS Code: `git diff <new tag> -- README.md` must show only sec. 2's three
   changes.

## 5. What retires it

- The joined lines: upstream writing its README one line per paragraph, or Chris choosing Obsidian's "Strict line
  breaks" setting for reading instead.
- The "Works on" list: upstream making it a list (or anything that reads the same on GitHub).
- The notice: only when the fork no longer changes anything of upstream's.

## History

| When | What |
| --- | --- |
| 2026-12-01 | Pushed (Chris, ref `Mac-1201-7487.1`) and seen on our fork's GitHub page, through GitHub's API: `LIVE-VERIFIED`. |
| 2026-12-01 | Checked in (Chris: "I would like you to check these in"); now `1e2ef62`, after the history was rebuilt before the first push. |
| 2026-12-01 | Made: Chris's hand edits finished with `md_join.py`, "Works on" as a list, the fork notice (Chris: "Please finish fixing the README.md"; CC BY 4.0's "say if you changed anything"). |
