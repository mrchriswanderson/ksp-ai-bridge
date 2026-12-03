---
name: ai-guides
description: The index of the AI guides -- short pages for any AI that flies Kerbal Space Program with the KSP AI Bridge -- which tool does which job, and the traps already hit. Kept in step with the playing session's guides; to be offered over MCP (cs20). Read it to find the right guide.
metadata:
  status: current -- living guides, updated with each hot-swap's tools note
  owner: Chris
  written: 2026-12-03
---

# AI guides -- for any AI flying with the bridge

**What this is.** Guides for an AI that plays KSP through this bridge: which tool does which job, and the traps the
flights have found, in general words. They are the general version of the playing session's own guides
(`ksp-ai-bridge-sessions/guides/`, a private repository). They are
kept in `wiki/AI-Guides/`, in the fork's wiki, so that the MCP server offers one folder, `wiki/`, to any
connected AI (the fork's change set cs20, `CustomCodeDoc/change-sets/cs20-guides-over-mcp.md`), and perhaps one
day upstream. Chris
(2026-12-03): "Keep the guide in sync here - CustomCodeAIGuides/", then "move CustomCodeAIGuides to wiki/AI-Guides
... Then the mcp can use just wiki".

**What this is not.** Not the playing session's journal: a career's plan, its numbers, its flights and lessons stay in
`ksp-ai-bridge-sessions`. Not the bridge's own description of each tool (`mcp/ksp_mcp.py`, which every AI gets when
it connects). Not the wiki's other pages, which describe the mod for everyone (the fork's wiki: upstream's pages
matched to this build, and pages of its own); these guides say how to fly with it, and link to those pages.

| Guide | Read it | What it holds |
| --- | --- | --- |
| [`bridge-tools.md`](bridge-tools.md) | before using a tool for something new | which tool for which job; the traps already hit, and what to do instead; the AI's time while it thinks |

## Keeping them in step

- **Written by the development session**, here only. The playing session's guides are its own; it is never written to
  from here.
- **From two sources:** the playing session's guides (their general parts: no save, no flight numbers, no private
  names), and the tools note the development session sends after every hot-swap (style guide sec. 1 item 8). The same
  note goes into these guides in the same words.
- **They describe the build in the game,** not code still waiting for a swap: a tool or behaviour comes in with the
  swap that brings it (Chris, form `Mac-1203-07e0`, answer 2).
- **Reviewed by the playing session** when they change (by message); its traps found in flight come back by message.
- **Short:** one screen per topic. A finding (F..) is named as plain text (the fork's `CustomCodeDoc/upstream-tracking.md`);
  a page of the wiki is linked by its file, as `../Limits.md`. Each change here is a row in
  `CustomCodeDoc/CHANGELOG-wiki.md`, as for the rest of `wiki/`.
- **No link leaves `wiki/`:** packaged in the mod and served over MCP, only `wiki/` goes with them, so a link to
  `CustomCodeDoc/` or a private repository would lead nowhere. Name such a file as plain text.
- **Checked** (cs20, planned): every tool and action named here must exist in the MCP server's tool list
  (`bridge_check.py --offline`).

## History

| When | What |
| --- | --- |
| 2026-12-03 | No link leaves `wiki/` (the files of `CustomCodeDoc/` and the private repository named as plain text), from the playing session's third review: the wiki is packaged and served without them. |
| 2026-12-03 | `wiki/` is now the fork's wiki, upstream's in `wiki-orig/` (Chris: "Let's start making changes in the wiki folder itself"): the differences from upstream that `our-build.md` listed (written earlier the same day from a review of the wiki) went into the wiki's own pages, and `our-build.md` was removed. |
| 2026-12-03 | Moved from `CustomCodeAIGuides/` to `wiki/AI-Guides/` (Chris: "move CustomCodeAIGuides to wiki/AI-Guides ... Then the mcp can use just wiki"). |
| 2026-12-03 | Written, with `bridge-tools.md` made general from the playing session's of the same day (Chris: "Keep the guide in sync here - CustomCodeAIGuides/"). |
