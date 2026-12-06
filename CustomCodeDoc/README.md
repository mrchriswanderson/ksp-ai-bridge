---
name: readme
description: The index of CustomCodeDoc/, our documentation for our fork of KSP AI Bridge (IshiakiZ/ksp-ai-bridge) -- where the code lives, how the mod works in a page, which document to open for what, the layout, and the conventions. Start here.
metadata:
  status: current
  owner: Chris
  written: 2026-12-01
---

# CustomCodeDoc -- index

**What this is.** Our documentation for our fork of [KSP AI Bridge](https://github.com/IshiakiZ/ksp-ai-bridge), Ishiaki's
Kerbal Space Program 1 mod that lets an AI design, launch, fly and land craft while you watch. It holds how we work
here, how we follow upstream, and what we find and offer upstream. **Start with [`style-guide.md`](style-guide.md).**

**What this is not.** The mod's own documentation is upstream's: the [README](../README.md) and the wiki, copied in
`wiki/` with two formatting fixes (start at [`wiki/Home.md`](../wiki/Home.md)). We do not edit either by hand; what we
need to say goes here.

> **RULE 0, as set for this project** (Chris, 2026-12-01): **the agent checks in when Chris asks for it in that
> turn**, never on its own initiative. Pushing, merging, switching branches, pull requests and anything filed upstream
> each need his yes. Until then, agents leave their work in the working tree, say what they touched, and stop.

## 1. Where the code lives

| | |
| --- | --- |
| **Ours** | GitHub, `mrchriswanderson/ksp-ai-bridge`, branch `main`. Remote `origin`. A GitHub fork of upstream. |
| **Upstream** | GitHub, `IshiakiZ/ksp-ai-bridge`, branch `main`, release tags `vX.Y.Z`. Remote `upstream`, **fetch only** (added 2026-12-01; on a fresh clone, [session-start-and-checkpoint](session-start-and-checkpoint.md) sec. 1 step 4). |
| **Upstream's wiki** | GitHub, `IshiakiZ/ksp-ai-bridge.wiki.git`, branch `master`. Our copy is `wiki-orig/`, for comparing and reviewing: upstream's wiki with each paragraph on one line and page links naming their files, made by [`wiki_sync.py`](../CustomCodeBuildScripts/wiki_sync.py), never edited by hand ([style-guide](style-guide.md) sec. 6). |
| **Our wiki** | [`wiki/`](../wiki/Home.md): upstream's pages changed to match our build, our own pages, and [`wiki/AI-Guides/`](../wiki/AI-Guides/README.md), the guides for an AI that flies with the bridge. Edited by hand; each change in [`CHANGELOG-wiki.md`](CHANGELOG-wiki.md) (style-guide sec. 6). |
| **Licence** | The mod: CC BY 4.0 ([`LICENSE`](../LICENSE); `LICENSE.md` is the same notice), Ishiaki's: credit Ishiaki, link back, and say what was changed. **Our additions** (`CustomCodeDoc/`, `CustomCodeBuildScripts/`, our change sets, the wiki's formatting) are by Chris, **under the same licence, CC BY 4.0** ([legal code](https://creativecommons.org/licenses/by/4.0/legalcode); Chris, 2026-12-01). |
| **Where we are** | 2026-12-01: our `main` is upstream's `v0.11.0` (`1e730cd`), plus this folder, our scripts, the wiki's copy and one change set, [`cs01`](change-sets/cs01-readme-formatting.md) (the README's formatting and fork notice). |

## 2. How the mod works, in a page

```
Claude (or a local model) --MCP over stdio--> mcp/ksp_mcp.py --HTTP on 127.0.0.1, token--> AIBridge.dll inside KSP
```

- **The plugin** (`src/AIBridge/`, C#, compiled against the game's own libraries) opens a loopback HTTP endpoint while
  the game runs and writes its port and a fresh token to `GameData/AIBridge/PluginData/bridge.json`. Requests are run
  on Unity's main thread (`Core/`). `Api/` holds the commands (game, editor and craft builder, flight, navigation,
  planner, parts, science, docking, EVA, flight plans, voice); `Pilot/` holds what must react faster than an AI can
  think, run every physics frame: the attitude controller, the auto-stager and the flight programs (ascent, node,
  landing, docking, aircraft, rover, EVA).
- **The MCP server** (`mcp/ksp_mcp.py`, Python standard library only) gives Claude 43 tools (44 with the voice
  edition's `ksp_voice`), each a call to one or more plugin commands, plus the operating notes that tell Claude how to
  fly. It measures how long one tool call may run per client, and `ksp_wait` and `ksp_warp` return in time.
- **The AI decides; the plugin flies.** A flight plan (`ksp_flight_plan`) is a list of steps the plugin runs by
  itself, so a long mission does not wait on any one call.
- **The player stays in charge** through the in-game panel: Ask and Tell boxes (what is typed reaches the AI in its
  next tool result), "never silent" lines every 20 seconds, Pause AI and Take controls.
- **Other ways in:** `mcp/ksp_local.py` (a model run locally through Ollama, with a planner for small models), and
  the voice edition (`mcp/ksp_voice.py`, `mcp/voice_worker.py`: Kokoro speaks, Whisper listens, both locally).
- **Building:** `./build.sh check` (compile only), `dev` (hot-reload into a running game), `release`; `./setup.sh`
  builds, installs and writes `.mcp.json`; `./package.sh` makes the two downloads. Details:
  [`wiki/Developing.md`](../wiki/Developing.md) and [style-guide](style-guide.md) sec. 5.

## 3. Documents

| To... | Open |
| --- | --- |
| Know how we work here: the rules for agents, following upstream, writing, code, building and trying, change sets, helping upstream | [`style-guide.md`](style-guide.md) |
| See the generic house style this project's guide builds on (shared with Chris's other projects) | [`style-guide-development.md`](style-guide-development.md) |
| Start a session, or checkpoint one | [`session-start-and-checkpoint.md`](session-start-and-checkpoint.md) -- "run session-start-and-checkpoint" |
| Pick up where the last session stopped | Each session's own resume, kept outside this repository since 2026-12-05: `ksp-ai-bridge-sessions/game-sessions/agents/<session>/session-resume.md` |
| See what changed and its status | [`CHANGELOG.md`](CHANGELOG.md) |
| See what our wiki says that upstream's does not | [`CHANGELOG-wiki.md`](CHANGELOG-wiki.md); `diff -r wiki-orig wiki` |
| Take an upstream release | [`upstream-merge-and-review.md`](upstream-merge-and-review.md) -- "run upstream-merge-and-review for `<tag>`" |
| Check whether upstream's code, wiki, issues or pull requests have moved (every session) | [`CustomCodeBuildScripts/upstream-check.sh`](../CustomCodeBuildScripts/upstream-check.sh) |
| Bring `wiki-orig/` up to date with upstream's wiki, then carry its changes into `wiki/` | `python3 CustomCodeBuildScripts/wiki_sync.py update` -- [upstream-merge-and-review](upstream-merge-and-review.md) sec. 3 item 6 |
| Record a finding; see what we offered upstream and whether it arrived | [`upstream-tracking.md`](upstream-tracking.md) |
| See every change we make to upstream's files | [`change-sets/README.md`](change-sets/README.md) |
| Know what the mod talks to off this computer, and when ("does it call home?") | [`reference/call-home-review.md`](reference/call-home-review.md) |
| Look up how the game itself works (its code, its own files, the KSPedia, the [KSP wiki](https://wiki.kerbalspaceprogram.com/wiki/Main_Page)) | [`reference/game-sources.md`](reference/game-sources.md) |
| Write or review plugin code against the community's modding guides, and see where the bridge goes outside them | [`reference/modding-guides.md`](reference/modding-guides.md) |
| Run two games on this Mac on one LMP server: each game's AI Bridge port and MCP client, its Telemachus port, its LMP name | [`reference/two-games-one-mac.md`](reference/two-games-one-mac.md) |
| See why docking to a craft another LMP player flies disconnects that player (LMP #380), our fix in the LMP fork, its tests and install | [`reference/lmp-coupling-disconnect.md`](reference/lmp-coupling-disconnect.md) |
| Play a game: where each save stands, its change log and flight log, and the lessons learned | The game journal, its own repository: [`ksp-ai-bridge-sessions`](https://github.com/mrchriswanderson/ksp-ai-bridge-sessions) (on this Mac beside this one, `../ksp-ai-bridge-sessions/`) |

## 4. Layout

```
CustomCodeDoc/
  README.md                         this file
  style-guide.md                    how we work in this fork (read first)
  style-guide-development.md        the generic house style, shared with Chris's other projects
  session-start-and-checkpoint.md   the start of every session, and every checkpoint
  CHANGELOG.md                      one entry per piece of work, newest first
  CHANGELOG-wiki.md                 every change to our wiki, wiki/, against upstream's in wiki-orig/
  upstream-merge-and-review.md      taking an upstream release
  upstream-tracking.md              upstream's items we watch, and our findings and offers
  reference/
    call-home-review.md             what the mod connects to off this computer, and when
    game-sources.md                 where to look things up about the game, and which to trust
    modding-guides.md               the community's modding guides: the rule, and where we go outside them
    two-games-one-mac.md            two games on one Mac and one LMP server: what each keeps apart
    lmp-coupling-disconnect.md      LMP #380 (a dock disconnects the target's player): cause, our fix, tests
  change-sets/
    README.md                       the register of our changes to upstream's files
    csNN-<slug>.md                  one document per change set (cs01-readme-formatting.md)
CustomCodeBuildScripts/             our own scripts, never shipped
  README.md                         one line for each script
  upstream-check.sh                 the regular check of upstream: code, wiki, issues and pull requests
  wiki_sync.py                      keeps wiki/ as upstream's wiki, with our formatting fixes
  md_join.py                        one line per paragraph and list item (the wiki, and README.md for cs01)
wiki/                               our wiki: upstream's pages matched to our build, and our own (CHANGELOG-wiki.md)
  AI-Guides/                        the guides for any AI flying with the bridge
wiki-orig/                          upstream's wiki, formatted by wiki_sync.py, for comparing (never edited by hand)
```

More `CustomCode*` folders are made when their first file arrives.

## 5. Conventions

The rules are in [`style-guide.md`](style-guide.md); its sec. 0 lists where this project differs from the generic guide.
The ones to know before writing anything here:

- **Our text is ASCII and plain**: `--`, `->`, `sec. 4.2`, `cs01`, `IshiakiZ/ksp-ai-bridge#1` (style-guide sec. 3.1
  and sec. 9).
- **Every Markdown document** has front matter, a "What this is" and "What this is not", numbered sections and a
  `## History` table, newest first (style-guide-development sec. 4).
- **Dates are Los Angeles time**: `TZ=America/Los_Angeles date +%F`.
- **Links are relative Markdown links**, not `[[wikilinks]]`.
- **Upstream's files are upstream's**: when we change one, it is a change set in upstream's own style; we never edit
  upstream's README or wiki in our fork.
- **Logs are append-only** (the CHANGELOG); procedures, registers and the ledger are kept current.

## History

| When | What |
| --- | --- |
| 2026-12-04 | `reference/lmp-coupling-disconnect.md` in the documents table and the layout (Chris, form `Mac-1203-db49`, answer 3: "Yes, write up and we will find the fix for this issue. and Test the code."). |
| 2026-12-03 | `reference/two-games-one-mac.md` in the documents table and the layout (Chris, form `Mac-1203-a5ac`: "Can we document this on how to run two on the same server. This also include the port number for Telemachus."). |
| 2026-12-03 | `reference/modding-guides.md` in the documents table and the layout (Chris, 2026-12-03: "create the rule to review the moding guides in the folder ... kspmod and note the internet link if we go outside the guide lines"). |
| 2026-12-03 | Two wikis in the documents table, the layout and the commands: `wiki-orig/` (upstream's, for comparing) and `wiki/` (ours, with `CHANGELOG-wiki.md`) (Chris: "create a folder wiki-orig that has the original wikis ... The wiki-orig is just for comparing and reviewing. Let's start making changes in the wiki folder itself"). |
| 2026-12-03 | `wiki/AI-Guides/`, our guides for an AI, in the documents table and the layout (Chris: "move CustomCodeAIGuides to wiki/AI-Guides ... Then the mcp can use just wiki"). |
| 2026-12-02 | The game journal moved out of this repository into its own, `ksp-ai-bridge-sessions`: the documents table points there, the layout leaves it out (Chris: "Let us move out the directory CustomCodeGame to the GitHub repository"). |
| 2026-12-02 | `CustomCodeGame/flight-rules.md` in the layout (Chris: rules for designing, planning and flying, parachutes first). |
| 2026-12-01 | `CustomCodeGame/`, the game journal, in the documents table and the layout (Chris: "save resume files and details in a Markdown file for this game? Changecol and history of flights and lessons learned?"; in git). |
| 2026-12-02 | `reference/game-sources.md` (the game's code, its files, the KSPedia, the KSP wiki) in the documents table and the layout (Chris: "I want to link the Wiki to the review documents and maybe a place to look up things for the development"). |
| 2026-12-01 | `reference/call-home-review.md` in the documents table and the layout (Chris: "Can you check the code for any call back to a site?"). |
| 2026-12-01 | RULE 0 as eased for this project; our additions under CC BY 4.0; the upstream remote added (Chris, form `Mac-1201-c881`). |
| 2026-12-01 | `cs01` and `md_join.py` in "Where we are" and the layout (Chris: "Please finish fixing the README.md"). |
| 2026-12-01 | `wiki/` with formatting fixes, `CustomCodeBuildScripts/` (`upstream-check.sh`, `wiki_sync.py`) in the documents table and the layout (Chris: fix the wiki, keep it up to date and check it regularly, as the code). |
| 2026-12-01 | Written, with the rest of `CustomCodeDoc/` (Chris: create this project's style guides and document standards, following the methodology of Chris's other projects; "update only as needed, follow the upstream code, and also participate in identifying and helping out to make it better"). |
