---
name: cs20-guides-over-mcp
description: Change set cs20 -- our wiki, and guides over MCP -- wiki/ made the fork's own wiki, matched to the build in the game (upstream's kept unchanged in wiki-orig/ for comparing, each change in CHANGELOG-wiki.md), with the AI guides in wiki/AI-Guides/; and the design for the bridge's MCP server offering wiki/ to any connected AI, as MCP resources and through a ksp_guide tool, packaged with the mod in GameData/AIBridge/PluginData/wiki/; an Agent Skill for the playing session; the playing session's review and what came of it; the questions. The wiki done in the working tree; the MCP part no code yet.
metadata:
  status: current
  owner: Chris
  written: 2026-12-03
---

# cs20 -- Our wiki, and guides over MCP

**What this is.** The record of two pieces of work that belong together:

- **Our wiki** (sec. 3): `wiki/` is now the fork's wiki, matched to the build in the game, so that an AI reading it
  learns this build; upstream's wiki is kept unchanged in `wiki-orig/` for comparing. **Done in the working tree.**
- **Guides over MCP** (secs. 4 to 6): the bridge's MCP server offering `wiki/` to any connected AI, packaged with the
  mod; an Agent Skill for the playing session. **A design, no code yet.**

It also keeps the playing session's review of both (sec. 7), the questions for Chris (sec. 8) and how it will be tried
(sec. 9).

| | |
| --- | --- |
| **Change set** | `cs20` |
| **Status** | `IN PROGRESS`: our wiki written, uncommitted (`AWAITING REVIEW` once the playing session's last points are in); the MCP part a design for Chris's review |
| **Touches (done)** | `wiki/` (ours now: 9 of upstream's pages changed, 3 new pages, `AI-Guides/`); `wiki-orig/` (new: upstream's wiki, for comparing); `CustomCodeDoc/CHANGELOG-wiki.md` (new); `CustomCodeBuildScripts/wiki_sync.py` 1.1.0 (keeps `wiki-orig/`); `CustomCodeBuildScripts/upstream-check.sh` 1.0.1 (its notes); the style guide (secs. 0, 5.1, 6, 8.2, 10), `CustomCodeDoc/README.md`, `upstream-merge-and-review.md` (sec. 3 item 6), `session-start-and-checkpoint.md`, `reference/game-sources.md`, `upstream-tracking.md`, `CustomCodeBuildScripts/README.md` |
| **Touches (planned)** | `mcp/ksp_guides.py` (new, ours: reading the folder, the resources, the tool's work); `mcp/ksp_mcp.py` (upstream's: about 4 markers: the capability, `resources/list` and `resources/read`, `ksp_guide`, a line in the instructions; the import guarded); `build.sh` (upstream's: 1 marker, the copy into `PluginData/wiki/`); `package.sh` (upstream's: 1 marker, `ksp_guides.py` into the downloads); `CustomCodeBuildScripts/bridge_check.py` (the names check); in the journal's repository, by the playing session: the skill |
| **Upstream** | Our wiki is ours; a correction that is upstream's too is offered against upstream's page in `wiki-orig/` (style guide sec. 7; F01). `ksp_guide` serving a wiki could be offered once tried |
| **Related** | [cs18](cs18-alerts-and-guards.md), [cs19](cs19-kos-link.md) (each new tool goes into the wiki with its swap); style guide sec. 1 item 8 (the tools note after every swap), sec. 6 (two wikis), sec. 8.2; [`CHANGELOG-wiki.md`](../CHANGELOG-wiki.md); [`wiki/AI-Guides/README.md`](../../wiki/AI-Guides/README.md) |

## 1. Why (2026-12-03)

Chris: "Do you recommend that the guide be provide over the mcp so the connected AI AGent can request the guides at
run time? How do AI Agent often learn about mcp and how to use if there is no guide or skill for them to review or
use?" Then, on form `Mac-1203-a45e`, answer 9: "Yes that makes sense. Please design and we will use the giuides we
have and keep in sync with ~/Projects/SourceCode-Personal/ksp-ai-bridge-sessions/guides and the other
agent. So we can review these guides and mayeb we create a Agent Skill also."

Then, the same morning, in order:

1. "Keep the guide in sync here - CustomCodeAIGuides/" (the AI guides written).
2. Form `Mac-1203-5c21`: "Yes" (packaged with the mod, sec. 4.1) - "Can you review the upstream wiki and make sure we
   update it as needed."
3. "Maybe we move the guides into the wiki folder so we can keep reference and see them so move CustomCodeAIGuides to
   wiki/AI-Guides" - "Then the mcp can use just wiki."
4. "Let us create a folder wiki-orig that has the original wikis, but we'll want to update them in our changes here so
   that they match what we are working on, and add to the wiki as we build out tools and changes. The wiki-orig is just
   for comparing and reviewing. Let's start making changes in the wiki folder itself. Can you review our changes and
   our code and see what needs to be updated in the wiki and make the changes so the AI can use the wiki correctly."
5. "With the wiki.original, you'll be able to sync and use the script to keep them in sync. We'll create a change log
   CustomCodeDoc CHANGELOG-wiki.md for reference." ("wiki.original = wiki-orig".)
6. "Add this all to the CustomCodeDoc/change-sets/cs20-guides-over-mcp.md details so we can track."

## 2. How an AI learns an MCP server

| Way | When the AI gets it | The bridge's server today |
| --- | --- | --- |
| The server's instructions | Once, when it connects; the client puts them in the AI's system prompt | 9,989 characters ("How to work", designing rockets, long waits) |
| Each tool's name, description and parameters | At connection, every session | 53 tools, 73,616 characters. With the instructions, about 21,000 tokens in every session. (53: the game's build has 50, the server also lists the next build's `ksp_time` and `ksp_auto_pause`, and `ksp_voice` with the voice edition installed) |
| Resources: documents offered by the server | On request: the AI reads one (Claude Code has tools for it), or the user attaches one | None: `resources/list` answers an empty list |
| Prompts: templates the user starts | When the user picks one (in Claude Code, a slash command) | None |
| What the tools reply | Every call: refusals that list what is allowed, notes, "SAY A LINE TO THE PLAYER NOW" | Much: upstream teaches through its replies |

Measured 2026-12-03 from `mcp/ksp_mcp.py` (`instructions()`, `public_tools()`, `handle_simple`).

With no guide or skill, an AI learns from the instructions, the descriptions and trial and error. That is enough for
simple tools. It is not enough for the traps the flights found (a burn that stops on the apsis it is moving, a warp
that runs on while the AI thinks): those were only in the playing session's guides, which only that session reads.

## 3. Our wiki (done in the working tree)

### 3.1 Two wikis

| Folder | What | Kept by |
| --- | --- | --- |
| `wiki-orig/` | Upstream's wiki (`IshiakiZ/ksp-ai-bridge.wiki.git`) with our two formatting fixes, for comparing and reviewing; never edited by hand | `wiki_sync.py` 1.1.0: `check` (read-only), `update` (rewrites `wiki-orig/` only) |
| `wiki/` | **Our wiki**: upstream's pages changed to match the build in the game, pages of our own, and `AI-Guides/` | By hand; every change a row in [`CHANGELOG-wiki.md`](../CHANGELOG-wiki.md) |

The rules (style guide sec. 6):

- `wiki/` describes **the build in the game**: a tool or behaviour comes into it with the hot-swap that brings it (the
  same rule as the AI guides; Chris, form `Mac-1203-07e0`, answer 2). `CHANGELOG-wiki.md` keeps a list of what the next
  swap brings.
- Upstream's pages keep upstream's voice and form: no front matter, no History table, no `FORK:` markers. What is
  ours is seen with `diff -r wiki-orig wiki` and read in `CHANGELOG-wiki.md`. `AI-Guides/` keeps the house style.
- When upstream changes its wiki: `wiki_sync.py update`, read `git diff wiki-orig/`, carry it into `wiki/` by hand,
  a row naming upstream's wiki commit (upstream-merge-and-review sec. 3 item 6).
- A mistake that is upstream's too is a finding, drafted against upstream's page in `wiki-orig/` (F01).
- **No link leaves `wiki/`** (the files of `CustomCodeDoc/` named as plain text): packaged and served, only `wiki/`
  goes. Links to public web pages stay.
- `Home.md` names the build the wiki describes, updated at each swap.

### 3.2 The review (2026-12-03)

Every page of upstream's wiki (`be03b39`, written for 0.10.0) read against upstream's 0.11.0 code, our change sets in
the game (cs02 to cs17, build `20261202224112`) and the MCP server's tools, counted from `public_tools()`:

- **Upstream's own:** every upstream tool is named in the wiki. The tool count is one short ("42 tools (43 in the
  voice edition)"; the code has 43, 44 with voice), likely `ksp_weather`, which has no row in the tools table: both
  in F01. 0.11.0's `fov` is the plugin's `camera` command only, in no MCP tool: nothing to write.
- **Ours:** the wiki said nothing of the 7 tools we add, the career, the launch checks, Realtime AI and AI Freeze,
  Take controls' question, the recorder, the panel's look and colours, the renamed switch, or the fixes and traps the
  flights found.

### 3.3 The pages

| Page | State | What changed (details in `CHANGELOG-wiki.md`) | From |
| --- | --- | --- | --- |
| `Home.md`, `_Sidebar.md` | Changed | The fork's wiki; the new pages; the AI guides; the groups "The craft in the air" and "Radio" (form `Mac-1203-7fd5`) | cs20 |
| `The-long-description.md` | Changed | 50 tools (51); the career; Take controls asks; Realtime AI; the colours; AI Update 20s | F01; cs02 to cs17 |
| `Tools-and-autopilots.md` | Changed | Career and Records rows; `ksp_debug`, `ksp_weather`, `ksp_launch`'s checks, `ksp_vessels` `show` | F01; cs02 to cs13, cs17 |
| `Talking-to-the-AI.md` | Changed | The conversation scrolls; the panel's look; AI Update 20s; "Is an AI there?" | cs05, cs07, cs08 |
| `Jobs-longer-than-one-tool-call.md` | Changed | A wait's reply covers every slice; "What stops a flight plan" | F04 (cs14); F05, F06, F07 |
| `Limits.md` | Changed | Warp, heading drift, low orbits, the career, the screenshot, delta-v | F08, F09, F11 to F16 |
| `Installing.md` | Changed | Another copy of the game: the path or `KSP_DIR` | `install.py` |
| `Developing.md` | Changed | `KSP_DIR`; the fork's scripts; the two wikis | ours |
| `Playing-a-career.md` | New | The six career tools, planning with them, the launch checks, limits | cs02, cs03, cs09 to cs11, cs13; F15 |
| `Realtime-AI-and-AI-Freeze.md` | New | The switch, what it never pauses, flying for it, AI Freeze %, the player's controls | cs15, cs16, cs17; F11 |
| `The-flight-recorder.md` | New | What is kept and where, `ksp_flight_data`, two known faults of this build | cs17 |
| `AI-Guides/` | Moved in, changed | `bridge-tools.md` from the playing session's review; `our-build.md` written and folded into the pages | the review |
| `Describing-a-craft.md`, `Structure-and-strain.md`, `The-air-and-the-radio.md`, `What-has-been-flown.md`, `Voice-edition.md`, `A-model-on-your-own-computer.md` | Unchanged | True of this build as written | -- |

**Still to do in the wiki:**

- At the next hot-swap: the list in `CHANGELOG-wiki.md` ("At the next hot-swap": the tool count, `ksp_time` and
  `ksp_auto_pause`, no AI Freeze on the pad, the recorder's two fixes, F14's warp by rate, F17).
- `What-has-been-flown.md`: the fork's own flights, when Chris wants them there (the journal is private; only general
  results would go in).
- Each change set from now on: its wiki pages in the same work, before it is called done.
- With this change set's code: the general `ksp-pilot` skill in `AI-Guides/` (sec. 6; form `Mac-1203-1cfd`, answer 4).
- At the next release's wiki review: `The-air-and-the-radio.md` split into two pages of our own, The air (with the
  weather) and The radio (Chris, form `Mac-1203-7fd5`, question 1: "B but document this as a later change when we
  review the wiki with the next release number"; the list in `CHANGELOG-wiki.md`).

## 4. What the server would offer: `wiki/` (design)

Chris: "Then the mcp can use just wiki."

| Part of `wiki/` | Address |
| --- | --- |
| The wiki's pages (upstream's changed to this build, and ours; not `_Sidebar`) | `ksp://wiki/<Page>`, as `ksp://wiki/Limits` |
| `AI-Guides/` | `ksp://wiki/AI-Guides/<page>`, as `ksp://wiki/AI-Guides/bridge-tools` |

**Not served: the playing session's own guides.** That session reads them with its own file tools, and the skill
(sec. 6) says when; their general parts come into `AI-Guides/` (sec. 5). The earlier `KSP_GUIDES_DIR` shelf is
dropped.

**How it is offered:**

- **Resources.** The server says it has them (the `resources` capability). `resources/list` gives each page's
  address, title and one line (its front matter's `description`, or its first line); `resources/read` gives the
  Markdown.
- **A tool, `ksp_guide`,** because not every client shows resources to the AI, and every client can call a tool:
  `list` (the pages, one line each, `AI-Guides/` first) and `read` (`page`, and `section` to return only one
  heading's part, so a read stays small). Read-only. **`list` says which folder it read** (the game it found, or the
  fallback) and the build that folder came with, since two copies of the game are possible (the playing session's
  review, point 9). **Where that build comes from:** `build.sh` writes `PluginData/wiki/BUILD.txt` (the build id and
  the commit) when it copies the wiki; in a source checkout, `Home.md`'s line naming the build.
- **Which wins:** the wiki describes the build in the game; a tool's description can describe the next one (the
  server can be newer than the game, as now). The instructions' line, and the version warning (sec. 8 question 9),
  say so: for the game flown, the wiki.
- **One line in the instructions:** "For how-to and the traps already hit, use ksp_guide (list, then read); read
  AI-Guides/bridge-tools before using a tool for something new."
- **Without `ksp_guides.py`** (an old download, a copy made by hand) the server still runs: the import is guarded,
  and `ksp_guide` says the guides are not installed (review, point 8).

**Never offered:** anything outside `wiki/` (no `..`, only `.md` files; the pictures in `wiki/img/` are left out), the
save's files, the bridge's token, the journal. A page is read only when asked for, so the folder costs nothing until
used.

### 4.1 Packaged with the mod (decided)

Chris: "How do you package the guides for install as a MOD into the game, do you put them in the fiolder and allow
for access by a request over the /mcp?" **Decided: yes** (Chris, form `Mac-1203-5c21`).

**What a download holds today** (`package.sh`): `GameData/AIBridge/` (the plugin), `mcp/ksp_mcp.py` and
`mcp/ksp_local.py` (copied by name), `docs/`, `install.py` and the README. `install.py` copies everything in the
download's `GameData/` into the game, and writes `.mcp.json` pointing at the download's `mcp/ksp_mcp.py` (with
`"timeout": 3600000`, and `KSP_DIR` only when a path was given). So **the MCP server runs outside the game**, from the
unpacked download (or this repository), and finds the game folder by itself (`KSP_DIR` or the usual places).

**The design: the wiki goes into the mod's folder, the MCP server reads it from there.**

- **Where:** `GameData/AIBridge/PluginData/wiki/`: the `.md` files of `wiki/`, `AI-Guides/` with them. `build.sh`
  copies them with the plugin: `release` and `dist` into the repository's `GameData/AIBridge/` (so `package.sh` and
  `install.py` carry them with no change of theirs), `dev` into the game's folder with each hot-swap. The pictures
  stay out (about 1 MB, of no use to an AI reading Markdown); the five pages that show one keep the line, which then
  leads nowhere but still reads as its caption (third review).
- **`package.sh` copies `mcp/` files by name**, so it must copy `mcp/ksp_guides.py` too, into both zips (1 marker;
  review, point 8).
- **Why `PluginData`:** the game's loader leaves out every folder of that name (`UrlDir.Create` compares each folder's
  name with "PluginData", read 2026-12-03), so it never tries to load the Markdown files.
- **Why in the game's mod folder:** the wiki then installs, updates and hot-swaps together with the plugin it
  describes. Two copies of the game each have the wiki of their own build: "the wiki describes the build in the game"
  is then automatic. An install that copies only `GameData/` (as mod managers do) gets it too.
- **How the AI reads it:** over MCP, as sec. 4 says, from `<KSP>/GameData/AIBridge/PluginData/wiki/` in the game the
  server found. The game need not be running: the server reads files, not the bridge. With no game found, it falls
  back to its own download's `GameData/AIBridge/PluginData/wiki/`, or, in a source checkout, to `wiki/` directly.
  `ksp_local.py` gets the same through the server's code.

## 5. Kept in step

- **The playing session's guides** stay its files, edited only by it, and read by it directly. Its
  `guides/README.md` says how they are kept in step with `wiki/AI-Guides/` and this change set (its note, 2026-12-03).
- **`wiki/AI-Guides/`** is the development session's, the general version of the playing session's guides. After
  every swap, the tools note (style guide sec. 1 item 8) goes to the playing session for its guides, and into
  `wiki/` (the pages and `AI-Guides/`) in the same words; the playing session reviews them when they change (a relay
  message), and its traps found in flight come back by message.
- **Upstream's changes** come in from `wiki-orig/` by hand (sec. 3.1).
- **A names check** in `bridge_check.py --offline`: every `ksp_*` tool, and every action named with it, anywhere in
  `wiki/` must exist in the MCP server's tool list; the three file names upstream's pages use like tools
  (`ksp_local`, `ksp_mcp`, `ksp_voice`) are known. A stale name (as `building_upgrade` was in the popups row) fails.
  With `--names DIR`, the same check of any folder as a read-only report: the playing session's `guides/` on its
  request, the report sent to it (review, point 13). *(Changed by our wiki: all of `wiki/` is ours now, so all of it
  fails, where the first design only warned on upstream's pages; confirmed, form `Mac-1203-9393`, answer 1.)*

## 6. An Agent Skill for the playing session

Chris: "mayeb we create a Agent Skill also."

- **What a skill is.** A folder with a `SKILL.md`: a front matter with its `name` and `description`, then
  instructions, with other files beside it if wanted. In a project's `.claude/skills/<name>/`. Claude Code loads each
  skill's name and description at the start of a session, and the rest only when a task calls for it.
- **Proposed: `ksp-pilot`,** in the journal's repository (`.claude/skills/ksp-pilot/SKILL.md`), the playing
  session's own. Its description: when flying KSP with the bridge, planning a mission, or using a bridge tool for
  something new. Its body says what to read when, and points to the guides rather than copying them: the session's
  start (`ksp_status`, then `quick-reference.md`), before planning (`mission-playbook.md`, the frame in its sec. 0),
  before a new tool (`bridge-tools.md` or `ksp_guide`), choosing what next (`career-planning.md`), the rules
  (`flight-rules.md` wins over a guide), and the hot-swap routine.
- **Skill and MCP side by side:** the skill tells a Claude session in the journal's folder when to read what; for a
  fresh install, the served wiki and the instructions' line do that job (review, point 14).
- **Written by the playing session** (its repository), from an outline this session sends. The playing session has
  said yes.
- **Written (2026-12-03)** by the playing session, in its repository: `guides/skills/ksp-pilot/SKILL.md` (the general
  skill, in the open Agent Skills format, for any agent), `.claude/skills/ksp-pilot/SKILL.md` (Claude Code's entry,
  pointing to it) and `guides/skills/README.md`. The skill falls back to the wiki's `AI-Guides/` and `ksp_guide` when
  the journal's repository is absent.
- **For fresh installs** (Chris, form `Mac-1203-1cfd`, answer 4: "Yes", the playing session's recommendation): the
  same general skill in our `wiki/AI-Guides/`, served to any AI by `ksp_guide`, its paths pointing at the wiki's
  guides instead of the journal's repository. It lands with this change set's code (after cs23), with a row in
  `CHANGELOG-wiki.md`.

## 7. The playing session's review (ref `Mac-1203-c618.1`)

Chris asked it to review the guides and this design with one question: would a fresh install, guided only by them,
work? Its 15 points, and what came of each:

| # | Point | What came of it |
| --- | --- | --- |
| 1 | The 7 tools right (checked against the markers) | Kept |
| 2 | The warp: under thrust or held at 1x it is physics warp, at most 4x, the note giving the rate | Done: `Limits.md` |
| 3 | `ksp_vessel`: above the air the delta-v figures are the vacuum ones, not 0 on rails (F12) | Done: `Limits.md` |
| 4 | The panel: the recorder's lines, `AI Update 20s` (ours: cs05 renamed upstream's "never silent"), the colours (not seen in flight) | Done: `Realtime-AI-and-AI-Freeze.md`, `Talking-to-the-AI.md` |
| 5 | The game's errors: `bridge_check.py` is not in a download; `ksp_debug` `log` first | Done: `AI-Guides/bridge-tools.md` |
| 6 | Two traps of the build in the game: a revert carries the mission on; AI Freeze % counts the pad | Done: `The-flight-recorder.md`, `bridge-tools.md` |
| 7 | "When the development session swaps it in" in words for any install | Done: `bridge-tools.md` sec. 4 |
| 8 | `package.sh` copies `mcp/` by name: a download would lack `ksp_guides.py` and both servers fail to import it | In the design: `package.sh` in Touches, the import guarded (secs. 4, 4.1) |
| 9 | Version mismatch: the server listed tools the game lacked; report both versions and flag a mismatch; refuse a missing tool plainly; `ksp_guide` `list` says which folder | The folder: in the design (sec. 4). The versions and the refusal: Chris, form `Mac-1203-9393` |
| 10 | Not every AI calls `ksp_guide`: the traps that cost a craft belong in the tool texts too (warp by rate runs on; a stop on the apsis a burn moves; no wait on `dv_left`; quicksave before a test); fits cs18 | Chris, form `Mac-1203-9393` |
| 11 | MCP prompts: one or two ("start a session", "plan a mission"), slash commands in Claude Code | Chris, form `Mac-1203-9393` |
| 12 | A clean-room run: the zip, `install.py`, a new session with no CLAUDE.md or skill; the same with `ksp_local.py`; long waits with the `.mcp.json` `install.py` writes | Done: sec. 9 |
| 13 | The names check run on its `guides/`, read-only, as a report | In the design: `--names DIR` (sec. 5) |
| 14 | It writes `ksp-pilot` from the outline; it helps only sessions in its folder | Kept (sec. 6) |
| 15 | The order: cs18's A and C first, unless fresh installs matter soon | Chris, form `Mac-1203-c618`, question 4 |

**Its second review** (ref `Mac-1203-c618.2`), of the pages against Flights 12 to 14-2: nothing badly wrong; four
corrections (the warp's note, the one-minute client named, `install.py`'s timeout, the prograde apsis trap) and five
additions (the "ran on" line, Take controls untried, F17 in `Limits.md` and the plan page, five career details), all
checked in the code and written (`CHANGELOG-wiki.md`, its second section). Checked right from flight: the AI Freeze
timings, the panel's lines word for word, both recorder faults, delta-v on rails, the warp after a burn, whole waits,
the plan rules, the heading drift, the pre-flight checks.

**Its third review** (on Chris's word): links leaving `wiki/` (now plain text), the pictures left out of the package
(sec. 4.1), where a folder's build comes from (sec. 4), which wins when a description and the wiki disagree (sec. 4,
question 9), why 53 tools (sec. 2), installing for any client (`Installing.md`), the next swap's list
(`CHANGELOG-wiki.md`). All written; `claude mcp add`'s form read in Claude Code's MCP documentation.

## 8. Questions for Chris

1. **What is served:** **Decided: `wiki/`** (Chris: "Then the mcp can use just wiki"), our wiki since Chris's
   "Let's start making changes in the wiki folder itself".
2. **Both resources and `ksp_guide`?** **Decided: yes** (Chris, form `Mac-1203-c618`, answer 1).
3. **The AI guides** kept by this session, updated with each tools note, reviewed by the playing session? **Decided:**
   in `wiki/AI-Guides/`.
4. **The names check:** fails anywhere in `wiki/`, with `--names DIR` as a report for other folders? *(Recommended:
   yes.)* **Decided: yes** (Chris, form `Mac-1203-9393`, answer 1; it replaces form `Mac-1203-c618`, question 2).
5. **The skill `ksp-pilot`?** **Decided: yes** (form `Mac-1203-c618`, answer 3): the outline sent to the playing
   session (ref `Mac-1203-c618.5`), which writes it in its repository.
6. **Packaging:** **Decided: yes** (form `Mac-1203-5c21`): `PluginData/wiki/`, with `package.sh` copying
   `ksp_guides.py`.
7. **The order:** **Decided** (form `Mac-1203-c618`, answer 4; form `Mac-1203-32a5`, answer 2): cs10's fix, cs18's
   A and C (with F05 to F07), cs23, then cs20's MCP part.
8. **Our wiki, two wikis and `CHANGELOG-wiki.md`:** **Decided** (Chris, sec. 1 items 4 and 5).
9. **Versions** (review, point 9): `ksp_status` (and `ksp_guide` `list`) give the MCP server's version and the
   game's build and say when they do not match; a tool the game does not have is refused with "this game's build does
   not have it: update the mod"; the warning says the wiki is right for the game flown. *(Recommended: yes, in cs20's
   code.)* **Decided: yes** (Chris, form `Mac-1203-9393`, answer 2), as the playing session recommended: `build.sh`
   stamps one build ID into the plugin, the MCP server (a stamp beside `ksp_mcp.py`, read when it starts) and the wiki
   (`PluginData/wiki/BUILD.txt`, Home.md's line); `ksp_status` gives `plugin_build`, `mcp_build`, `wiki_build` and says
   which way they differ ("the MCP server is a build ahead: reconnect after the swap", "behind: reconnect now"); a
   missing tool refused plainly; a swap done only when all three match (`bridge_check.py`); each flight's entry records
   its build. And (answer 5: "Yes") `ksp_status` also gives the fork's version (`BuildInfo.Version`) beside upstream's
   `mod_version`, which stays as it is (one more marker in `GameApi.cs`; style-guide sec. 2 item 4 changed).
10. **The worst traps in the tool texts too** (review, point 10): a line each in `ksp_warp`'s, `ksp_wait`'s and
    `ksp_flight_plan`'s descriptions (upstream's file, markers). *(Recommended: yes, with cs18's code, which changes
    the same tools.)* **Decided: yes** (Chris, form `Mac-1203-9393`, answer 3), with the next swap: cs18 put "any of",
    `all`, `require`, `abort_if` and the `dv_left` conditions in already; the two lines left (`ksp_warp`: a warp by rate
    runs on while you think, and the warp guard; `ksp_wait`: a stop on the time to an apsis the burn itself moves) are
    written in cs18's markers.
11. **MCP prompts** (review, point 11): "start a session" and "plan a mission". *(Recommended: yes, in cs20's code;
    small.)* **Decided: yes** (Chris, form `Mac-1203-9393`, answer 4).
12. **A one-line status on every tool result** (form `Mac-1203-1051`, answer 2: "yes"): the scene, the game time,
    paused or frozen, the warp's rate and mode, Pause AI, Realtime AI; in `ksp_mcp.py` (upstream's, a marker), about
    100 characters a call.
13. **New tools without a reconnect** (answer 3: "yes"): the server says its tool list can change (`listChanged`), and
    tells the AI's client after a swap (`notifications/tools/list_changed`), with the build stamp of item 9; it notices a
    game restart and says what was lost. Not the instructions (F20): a new chat still. An offer upstream too.

## 9. How it will be tried

- **Our wiki, now:** `wiki_sync.py check` PASS on `wiki-orig/`; every link in `wiki/` resolves and none leaves it
  (public web pages apart); `bridge_check.py
  --offline` PASS; the playing session reads the changed and new pages against what it has seen in flight.
- **The MCP part, offline:** the server started by hand, `resources/list` and `resources/read` on a page and an
  `AI-Guides/` page, `ksp_guide` `list` (the folder named) and `read` with a `section`, a refused `../` page, the server
  started with `ksp_guides.py` missing, the names check.
- **The playing session**, after its MCP reconnect: `ksp_guide` `list` and a read; Claude Code's own resource tools
  listing the pages; the skill picked up when it is asked to plan a flight.
- **A clean room** (review, point 12): `package.sh`'s zip unpacked into an empty folder, `install.py` run; a new Claude
  Code session opened there, with no CLAUDE.md and no skill, asked to fly to orbit: does it find `ksp_guide` and
  `AI-Guides/` by itself? The same with `ksp_local.py`. Long waits with the `.mcp.json` that `install.py` writes
  (`"timeout": 3600000`, no `KSP_DIR`, so the game must be in a usual place, or its path given). The clean room uses a
  copy of the game, never the one being played, and is run only on Chris's word.

## 10. What retires it

Upstream taking our wiki's pages, or serving its own wiki over MCP: then `ksp_guide` and the resources retire, and
`wiki/` goes back toward `wiki-orig/`, page by page, as `CHANGELOG-wiki.md` shows.

## History

| Date | Change |
| --- | --- |
| 2026-12-03 | Items 12 and 13 (form `Mac-1203-1051`, answers 2 and 3: "yes"): a status line on every tool result; new tools without a reconnect. |
| 2026-12-03 | Questions 4, 9, 10 and 11 decided (Chris, form `Mac-1203-9393`, answers 1 to 5: "Yes" each): the names check fails anywhere in `wiki/`; one build ID stamped into the plugin, the MCP server and the wiki, all three in `ksp_status` with the fork's version; the two trap lines left after cs18, with the next swap; two MCP prompts. |
| 2026-12-03 | The `ksp-pilot` skill written by the playing session; the general skill to go in `wiki/AI-Guides/` for fresh installs, with this change set's code (Chris, form `Mac-1203-1cfd`, answer 4: "Yes"; sec. 6). |
| 2026-12-03 | Questions 2, 5 and 7 decided (Chris, form `Mac-1203-c618`, answers 1, 3, 4: "Yes"); the `ksp-pilot` outline sent (ref `Mac-1203-c618.5`); F01 drafted for upstream (answer 5). |
| 2026-12-03 | Home and the sidebar regrouped: "The craft in the air" and "Radio" (form `Mac-1203-7fd5`, question 1: B); the split of upstream's air-and-radio page into two pages of ours recorded for the next release's wiki review. |
| 2026-12-03 | Our wiki (Chris: "create a folder wiki-orig ... Let's start making changes in the wiki folder itself", "We'll create a change log CustomCodeDoc CHANGELOG-wiki.md", "Add this all to ... cs20 ... so we can track"): `wiki-orig/` (upstream's, `wiki_sync.py` 1.1.0), `wiki/` matched to the build in the game (9 pages changed, 3 new; sec. 3), `CHANGELOG-wiki.md`; `our-build.md` folded into the pages; the playing session's review (sec. 7); the names check over all of `wiki/`; questions 8 to 11; the clean-room run. |
| 2026-12-03 | One folder, `wiki/`: the AI guides moved into `wiki/AI-Guides/` and the MCP server serves `wiki/` alone (Chris: "move CustomCodeAIGuides to wiki/AI-Guides ... Then the mcp can use just wiki"); the local shelf (`KSP_GUIDES_DIR`) dropped; packaged in `PluginData/wiki/`. Question 6 (packaging) decided yes (Chris, form `Mac-1203-5c21`); questions 1 and 3 decided by the move; the rest on form `Mac-1203-c618`, which replaces `Mac-1203-4bfe`. |
| 2026-12-03 | Sec. 3.1 (now 4.1), packaged with the mod: in `GameData/AIBridge/PluginData/Guides/` (the game's loader skips `PluginData`, read from `UrlDir.Create`), copied by `build.sh`, read by the MCP server from the game it finds; question 6 (Chris: "How do you package the guides for install as a MOD into the game ...?"). |
| 2026-12-03 | The AI guides' home is `CustomCodeAIGuides/`, not `mcp/guides/` (Chris: "Keep the guide in sync here - CustomCodeAIGuides/"); started with its `README.md` and `bridge-tools.md`. |
| 2026-12-03 | Written as a design (Chris, form `Mac-1203-a45e`, answer 9). Section 2 measured from `mcp/ksp_mcp.py`; the journal's `.mcp.json` read for the server's start (its keys only). No code. |
