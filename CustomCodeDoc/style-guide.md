---
name: style-guide
description: The style guide for our fork of KSP AI Bridge -- how agents work with Chris here, how this fork follows upstream (IshiakiZ/ksp-ai-bridge) and changes as little as it can, how we write our own documents and match upstream's voice and code (C#, Python, bash) when we touch theirs, how changes are built, tried in the game and recorded, and how we help upstream with findings, issues and pull requests. Read it before any work in this repository.
metadata:
  status: current -- a living document; review and extend it
  owner: Chris
  written: 2026-12-01
---

# Style guide -- KSP AI Bridge (our fork)

**What this is.** The rules for working in this repository: our fork of Ishiaki's KSP AI Bridge, a Kerbal Space
Program 1 mod that lets an AI build, fly and land craft. Give it to an agent at the start of the work: **"read
`CustomCodeDoc/style-guide.md` and follow it"**. It applies the house style in
[`style-guide-development.md`](style-guide-development.md) to this project. Section 0 says what carries over, what
changes and why.

**What this is not.** It does not describe the mod: upstream's [README](../README.md) and the wiki (`wiki/`, a copy of
upstream's) do. Procedures are in their own documents: [`session-start-and-checkpoint.md`](session-start-and-checkpoint.md),
[`upstream-merge-and-review.md`](upstream-merge-and-review.md) and [`upstream-tracking.md`](upstream-tracking.md). The
index is [`README.md`](README.md).

| | |
| --- | --- |
| **The aim** (Chris, 2026-12-01) | "Update only as needed, follow the upstream code, and also participate in identifying and helping out to make it better." |
| **Baseline** | [`style-guide-development.md`](style-guide-development.md), the generic guide shared with Chris's other projects |
| **Where this guide differs** | sec. 0 |
| **Upstream** | `IshiakiZ/ksp-ai-bridge` on GitHub, branch `main`, tags `vX.Y.Z`; its wiki is `IshiakiZ/ksp-ai-bridge.wiki.git`, branch `master` |
| **Ours** | `mrchriswanderson/ksp-ai-bridge` on GitHub (remote `origin`), a GitHub fork of upstream |

> **RULE 0, as set for this project** (Chris, 2026-12-01: "The Rule for this project is you can check in the code
> for me"): **the agent checks in (commits) when Chris asks for that check-in in the current turn**, which his rule
> for all projects requires; never on its own initiative. Pushing, merging, switching branches, pull requests and
> anything filed upstream each need his yes. Until he asks, agents leave their work in the working tree, say what
> they touched, and stop.

> **RULE 1, no call home** (Chris, 2026-12-01: "Can you check the code for any call back to a site?"; 2026-12-05:
> "That is a key style guide, and want to make sure always this does not happen"). **Nothing we write, build, install
> or run connects to anything beyond this computer and our own network, or starts a program that does, unless Chris
> has asked for that connection by name.** That covers update and version checks, time servers, public-address
> lookups, master servers and NAT checks, crash and error reports, analytics and statistics, and the same done for us
> by a library, the game engine or another mod. It holds in this repository, in the LMP fork (which follows this
> guide), in the Telemachus fork, and on our servers. A multiplayer mod's traffic to our own server is its purpose,
> not a call home.
>
> - **New code.** A change set that opens a connection or starts a program names the address, when it runs, what it
>   sends, and the setting that turns it off; the call-home review gets its row in the same work.
> - **Code we take in** (an upstream release, an LMP merge, a new library or mod, a new server image): the review's
>   search runs on it before it goes into a game or onto a server. A new call home is a finding and a question for
>   Chris before it runs.
> - **A call home already in** (ours, upstream's or the game's): a finding in the review the day it is seen; a change
>   set that turns it off (a setting, off in our installs) or a way to block it; upstream told (sec. 7). Until then
>   the review's table says "on", and every install note says so.
> - **What is seen beats what was read.** A log line, an open connection (`lsof -P -i -a -p <pid>`) or a packet the
>   review does not list corrects the review the same day, as the LMP server's NAT check (`lmp-F04`) and the game's
>   own analytics did on 2026-12-05.
> - **The reviews:** [`reference/call-home-review.md`](reference/call-home-review.md) here, the game and our games'
>   other mods in its sec. 6; the LMP fork's `CustomCodeDoc/reference/call-home-review.md`.

---

## 0. How this guide relates to the generic one

The generic guide applies here except where this table says otherwise. Section numbers in the first column are the
generic guide's.

| Generic guide | In this project | Why |
| --- | --- | --- |
| sec. 0 item 1: development inside Docker | **Not here.** Work happens on Chris's Mac, beside the game. | The mod runs inside KSP, a desktop game. `./build.sh dev` swaps new code into the running game within a second; a container cannot do that. |
| sec. 0 item 3, sec. 8.1: Node.js + TypeScript first, Rust second | **Upstream's languages:** C# in the plugin, Python (standard library only) for the MCP server and tools, bash for build scripts. Our own scripts: bash for glue, Python 3.8+ standard library when bash is not enough. | Following upstream is the aim. The project already needs Python and has no Node, so adding Node would add a runtime for our sake (generic sec. 8.1 "Others" allows this when the project requires it). |
| sec. 1: working with the operator | Applies, with two additions (sec. 1 items 3 and 4 here: the game and the build install). RULE 0 is eased: the agent checks in when Chris asks in that turn (above). | Building into the game and flying it take over Chris's machine and his KSP install. Chris, 2026-12-01: "The Rule for this project is you can check in the code for me." |
| sec. 2: writing style | Applies to **our** text. Upstream's text keeps upstream's voice (sec. 3 here). | Changes we may offer upstream must read as theirs. |
| sec. 3: header and footer | Applies to **every file we create**, in its language's comment form: the `#` form as written, and the same header in `//` for C#, which the generic guide does not cover (sec. 8.1 here). Upstream's files we change get no header, only a footer of fork change notes (sec. 8.4); a file written to go upstream gets neither. | Chris, 2026-12-01: "following the same rules for anything that we create". Upstream's files are not ours to restructure; a header would conflict at every merge. Chris, 2026-12-04: change notes in the footer of forked code too, "just the footer as we do not need to create a header at this time". |
| sec. 4: Markdown documents | Applies to everything in `CustomCodeDoc/`. | -- |
| sec. 5: repository layout | Applies. `CustomCodeDoc/` and `CustomCodeBuildScripts/`; `wiki/`, our wiki, and `wiki-orig/`, upstream's for comparing (sec. 6, sec. 8.2); add a `CustomCode*` folder when it is needed. | "Create only the folders that the project needs." |
| sec. 6: change log and status words | Applies. `LIVE-VERIFIED` means flown or seen in the game (sec. 5.3 here). No work items yet (sec. 9 here). | There is no test suite upstream; the game is the test. |
| sec. 7: forks | Applies, adjusted for a GitHub upstream that we want to help (sec. 2, sec. 6 and sec. 7 here). The generic "never propose changes to upstream unless the operator asks" is replaced: helping upstream is part of the aim, and each filing still needs Chris's yes. | Chris, 2026-12-01: "participate in identifying and helping out to make it better". |
| sec. 9: Docker; sec. 9.3 naming | **Not used.** | No containers, images or stacks. |
| sec. 10: dependencies | Applies. No new dependency in the plugin or the MCP server, ever, without Chris and a good reason: upstream's promise is "self-contained: no kOS, kRPC or MechJeb" and "standard library only". | That promise is part of what upstream is. |
| sec. 11: secrets | Applies. The bridge's token (`GameData/AIBridge/PluginData/bridge.json`) changes at every game start; never paste it. | -- |
| sec. 12: sessions and continuity | Applies, without the container parts. Dev groups and session names (`<DEVGROUP>-<uname -n>-<project>`) are not used while one session works here. | One machine, one session. |
| sec. 13: git and accounts | Applies. Public GitHub reads need no sign-in (`git ls-remote`, the public API with `curl`); anything that writes to GitHub needs a question and an answer first. **Commits are authored with Chris's GitHub noreply address**, set in this repository's git config, never his personal address (session-start-and-checkpoint sec. 1 step 4). | The fork is public, and an author address in a pushed commit is public for good (Chris, 2026-12-01). |
| sec. 15: paste units | Applies as written. | -- |

## 1. Working with the operator (rules for agents)

The generic guide's sec. 1 and sec. 15 apply in full. In short, and with what is particular to this project:

1. **RULE 0** (above). A finished tree is the deliverable. End with "N files modified, here is what each does" and a
   commit message in its own cut-and-paste block. When Chris asks for the check-in, commit with that message on the
   current branch, say which commits were made (short SHA and title), and leave the push for his separate yes.
   **Before any push, check the other session** (Chris, 2026-12-02: "Please check if the other session is running
   before pushing any changes"): see whether another session working in this repository or the game is busy (for
   Claude, `ListAgents`); if it is, wait, or tell it first; say in the reply that it was checked. Its uncommitted
   files never go into a commit without Chris's word.
2. **Say which model you are** in the first reply (provider, model ID, effort). Record it on the CHANGELOG entry's
   `**Model:**` line.
3. **Ask before anything that takes more than 5 minutes, or that touches the game.** That includes:
   - `./build.sh dev`, `./build.sh release` and `./setup.sh`: they write into the game folder
     (`.../Kerbal Space Program/GameData/AIBridge`), outside this repository; `./setup.sh` also writes `.mcp.json`
     here;
   - starting KSP (`ksp_start_game`, or by hand), and any flight: they take over Chris's screen and minutes of his
     time;
   - anything that loads, saves, reverts or quickloads a save game.

   Quick checks need no question: `./build.sh check` (compiles both variants into a temporary folder, a few
   seconds), `python3 -m py_compile`, `CustomCodeBuildScripts/upstream-check.sh` (about 2 seconds), reading files,
   `git` reads, public GitHub reads.
4. **Chris's game is his.** Never delete or change his saves, craft files, settings or other mods. Use a sandbox save
   made for the test, and say which. **The game is at `~/Projects/SourceCode-Personal/KSP`** (Chris installed it there on
   2026-12-02: the GOG edition of KSP 1.12.5, build 03190, both expansions, no other mods, the bridge's development
   install, and the save `default`). `build.sh`, `tools/rpc` and `bridge_check.py` find it through `KSP_DIR`, set in
   Chris's `~/.zshrc` (without it they look in the Steam folder); the ksp MCP server through the `KSP_DIR` in
   `.mcp.json` (session-start-and-checkpoint sec. 0, the development environment). Chris uninstalled the Steam copy on
   2026-12-02; Steam left behind what it had not installed, among it the `saves` folder with Chris's other saves
   ("Carters save", "Chris", "Sandbox", "Sandbox-2"): never delete that folder without his word.
5. **Git wins.** If a session's resume disagrees with `git status` or `git log`, the note is stale: say so and fix it.
6. **Write findings down when you find them**: in your session's resume, the
   [CHANGELOG](CHANGELOG.md), or as a row in [`upstream-tracking.md`](upstream-tracking.md) when upstream should
   hear of it.
7. **Anything Chris carries between windows is a paste unit** (generic sec. 15): an answer form at the end of the
   reply (`Paste back:`), a command list (`# Run on:`), a relay message (`Pass to:`). Two rules for this Mac, whose
   terminal (VS Code's too) runs **zsh**:
   - **A command list's first line is `: 'Run on: ...'`**, the no-op command `:`, not `# Run on: ...`: pasted into
     zsh, `#` is not a comment, and the line fails with `zsh: command not found: #` (2026-12-01, list
     `Mac-1201-c380.1`). Dry-run a list in `zsh -i` before handing it over.
   - **git's password question goes to a VS Code prompt** in VS Code's terminal, not to the terminal, so a list that
     needs it looks stuck. Such a step runs git as `env -u GIT_ASKPASS -u SSH_ASKPASS git ...`, so git asks in the
     terminal.
8. **Two sessions work here** (Chris, 2026-12-02): the development session (the code, `CustomCodeDoc/`, our scripts)
   and the session that plays the game. The game journal is the playing session's, in its own repository,
   [`ksp-ai-bridge-sessions`](https://github.com/mrchriswanderson/ksp-ai-bridge-sessions) (on this Mac, `../ksp-ai-bridge-sessions/`; it was `CustomCodeGame/` here until
   2026-12-02). **The development session does not update it** (Chris: "you should not update the files in
   'CustomCodeGame' directory"). How the two work together (Chris, form `Mac-1202-584b`):
   - **Each writes only its own repository.** `CustomCodeDoc/` (the CHANGELOG, `upstream-tracking.md`)
     is the development session's alone; the playing session sends what it finds for upstream by
     message, and the development session records it.
   - **Each session's resume and memory live in the sessions repository, not here** (Chris, 2026-12-05: "we can keep
     the ksb-ai-bridge clean and out of our repo"): `ksp-ai-bridge-sessions/game-sessions/agents/<session>/`, one
     folder per session (`Devloper1`, `Devloper2`, `Palyer1`, `Palyer2`, his spelling). This repository holds no
     session-resume or memory file; the last `CustomCodeDoc/session-resume.md` is kept in `Devloper1/archive/`.
   - **Each commits only in its own repository, when Chris asks** (to be looked at again with Chris after the
     2026-12-02 restart).
   - **No bridge calls from the development session while the playing session flies**, read-only ones included; the
     playing session says by message when a flight starts and when it is over. A hot-swap needs Chris's word and no
     flight running.
   - **The playing session starts in `../ksp-ai-bridge-sessions/`**, where a local `.mcp.json` (kept out of git by
     that repository's `.gitignore`, Chris's standard for a repository we own) gives it the ksp tools.
   - **Their names, and Claude Remote Control** (Chris, 2026-12-02). Each session is named with `/rename`, and
     Chris reaches both through Claude Remote Control (`/remote-control`), so he can follow and answer them from
     another device as well as from this Mac. The name is also each session's address for the other's messages
     (`SendMessage`), spelled exactly as here:

     | Session | Name | Starts in | Does |
     | --- | --- | --- | --- |
     | Playing | `KSP AI Bridge Connection` | `../ksp-ai-bridge-sessions/` | Flies: the ksp tools, the game journal |
     | Development | `KSP AI Bridge Devlopment` (spelled so) | this repository | The code, `CustomCodeDoc/`, our scripts, the hot-swaps |

     A session started again takes its name again (`/rename`) and turns Remote Control on again; `ListAgents`
     shows the other by name (and says when Remote Control is off). **Before every hot-swap** the development
     session asks `KSP AI Bridge Connection` for a fresh "clear" (nothing of its own running, no flight), waits for
     it, and sends "done" after (Chris: "Make sure to check that it is not flying when doing an update"); that
     session says before a flight starts and when it is over.
   - **After every hot-swap, a tools note** (Chris, form `Mac-1203-07e0`, answer 3: "Yes"): the development session
     sends `KSP AI Bridge Connection` a short note of the tools and behaviours new or changed in the game, for its
     `guides/bridge-tools.md`, only what the game now does. The guides are the playing session's to edit.
   - **The playing session's recommendations come to the development session** (Chris, form `Mac-1203-9393`,
     answer 6: "Yes"): it sends them by message; the development session puts each decision into Chris's answer
     form, gives the playing session's answer as the recommended one, and adds its own notes (where it agrees, what
     the code shows, what it would change). Chris answers the form; neither session takes a message from the other
     as his word.

## 2. The fork's aim: follow upstream, change only as needed, help make it better

1. **Upstream is the product.** Ishiaki designs it, flies it and releases it. Our `main` is upstream's `main`, plus
   `CustomCodeDoc/`, plus only the change sets we truly need.
2. **Every change to an upstream file is a change set** (sec. 6), and **every change set is a candidate to send
   upstream** (sec. 7). The best change set is one upstream takes, so that we can retire it at the next merge.
3. **Ask "does this need to be ours?" first.** In this order:
   1. It is upstream's problem and they would want it: offer it upstream (sec. 7). **A bug we see is fixed here
      too, as a change set, and written up for upstream** (Chris, 2026-12-03: "Note we want to fix any issues we see and document for the upstream as a rule."):
      the finding in the ledger, the fix in our build, the draft offered; the change set retires when upstream takes
      the fix. A feature or a wording upstream would want is offered, and carried only if we need it first.
   2. It only matters to us: can it live in a file of our own (a script under `CustomCodeBuildScripts/`, a note in
      `CustomCodeDoc/`) instead of a change to theirs? Then do that.
   3. Only then change their file, as a change set.
4. **Never change upstream's version numbers** (`BridgeHost.Version` in `src/AIBridge/Core/BridgeHost.cs` and
   `SERVER_VERSION` in `mcp/ksp_mcp.py`). A build of ours is "upstream `vX.Y.Z` plus change sets ...", said in the
   CHANGELOG. **The fork's own version** (Chris, 2026-12-02, form `Mac-1202-8912`) is `BuildInfo.Version` in
   `src/AIBridge/Core/BuildInfo.cs` (cs06), shown in the panel's title and, from cs20's code, in `ksp_status` beside
   upstream's `mod_version` with the build ID (Chris, form `Mac-1203-9393`, answer 5: "Yes"), and nowhere else:
   - its form is `0.Y.n`: `Y` is upstream's minor (`0.11.n` now), `n` ours;
   - `n` goes up by one each time a change set, or a group of them, has been tried in the game and checked in;
   - when we merge an upstream release with a new minor (`0.12.0`), we take it and `n` starts again (`0.12.0`);
   - a tested release of ours is marked by a git tag on our fork, `fork-v0.Y.n` (not `v0.Y.n`: upstream's tags
     `v0.7.0` to `v0.11.0` are in this clone);
   - each change of the number has a CHANGELOG entry. Our `0.11.n` can share a number with an upstream `0.11.n` one
     day: Chris accepted that (form `Mac-1202-8912`, answer 3).
5. **Take upstream's releases as they come** ([`upstream-merge-and-review.md`](upstream-merge-and-review.md)). Upstream
   publishes each release as **one commit** made in a private workspace (with sister mods such as Real Worlds and
   Warm Start), so a merge brings a whole release at once, with no history inside it to read.
6. **Licensing: anything in doubt stays private; here we say what exists and where to get it** (Chris, 2026-12-03, form `Mac-1203-61b9`: "Any licensing or any questions of licensing that you might be concerned about, we will keep in the ksp-ai-bridge-sessions repo as that is private. Make sure we follow this at all time, if the license is a concern. This is a personal repo and want to make sure we do not break any license rules but we want to share. So we can always docuemtn what we found a where someone can get access to tools or documents that we can not provide."):
   - this repository is public. Material whose licence is in doubt, or not ours to give (the game's own files and
     documents, the KSPedia, anything copied from the game's code, exports of them), and our notes on any licensing
     question (an EULA, decompiling, what may be shared), go in the private sessions repository,
     `ksp-ai-bridge-sessions`, and never here. Its files are the playing session's to write: the development session
     sends it the text;
   - here we write what we found and where anyone can get it themselves: a source's name and address, the tool, what
     it is good for, and that it is not provided here (`reference/game-sources.md` is the example);
   - when in doubt, treat it as a concern and ask Chris before anything goes into this repository. Upstream's own
     files (its pictures included) are upstream's, under its licence (sec. 7 item 6).
   - **and anything else that needs to be private** (Chris, 2026-12-03: "Anything we need to be private let us place in
     the other repo - ksp-ai-bridge-sessions"): a weakness found in someone else's project until it has been offered
     to that project (here only that it exists and where the details are), names and accounts, anything from Chris's
     own machine. The same way: the playing session writes it there, the development session sends it the text.

## 3. Writing: our voice, and upstream's

### 3.1 Our text

Everything in `CustomCodeDoc/`, our commit messages and our own files follow the generic guide sec. 2 and sec. 4, and
are **ASCII**: `--` for a dash, `->` for an arrow, `sec. 4.2` for a section, `x` for "times". Upstream's text keeps its
own characters (it uses the degree sign, an en dash and box drawing); we never convert theirs.

### 3.2 Upstream's voice, when we write for upstream

Anything we write that may go upstream (a code comment in their file, a tool description, a wiki or README change, an
issue, a pull request) matches how Ishiaki writes:

- **Plain words for what happens**, not jargon: "how far the joint is pulled apart", "the air is upsetting the craft",
  "the parachutes open for the last stretch". A term the game uses is written as the game does ("maneuver node",
  "apoapsis").
- **British spelling in prose**: metres, licence, colour, manoeuvre, circularise. Code identifiers keep their own
  spelling (`circularize`, `Color`).
- **Say what was tried, where, when and with what result, in numbers**: "Tried on 2026-10-18 (Mac): 17 m off for 802
  m/s". Say what was **not** tried as plainly ("Not tried: ...", "Nothing has been run on Linux").
- **Say why**, and what went wrong before it was right (upstream's wiki keeps the failed attempts: "19 km short ...
  one crash, 170 m, then 43 m").
- **No marketing, no emoji, no exclamation marks.**
- **Commit messages** (for a pull request upstream): upstream's release commits read `KSP AI Bridge 0.11.0: the camera
  takes a field of view (fov).` A pull request's commit says the result the same way, in one plain sentence.

## 4. Code: match upstream, file by file

**In upstream's files, write as upstream writes.** A reviewer should not be able to tell our lines from theirs. Our own
files follow sec. 8.

### 4.1 The plugin (C#, `src/AIBridge/`, `src/DevLoader/`)

| | |
| --- | --- |
| **Compiler** | Roslyn from the .NET SDK, `-langversion:9.0`, against KSP's own libraries (`-nostdlib`, `mscorlib` and `UnityEngine*` from the game's `Managed` folder), set in `tools/build/common.sh`. **Only APIs the game's Mono runtime has**; no NuGet packages, no project file. |
| **Layout** | Four-space indents, no tabs; braces on their own line; one-line members as expression bodies (`=> ...`). |
| **Names** | Namespaces `AIBridge`, `AIBridge.Pilot`. Types, methods and public fields `PascalCase`; private and static fields `camelCase` with no underscore (`entries`, `clock`). Units in the name: `pitchDeg`, `headingDeg`. |
| **Comments** | A one-line `/// <summary>...</summary>` on public types and members (some 960 lines of them); plain `//` comments say why. |
| **Areas** | `Core/` the server, JSON, main-thread dispatch and panel; `Api/` the commands; `Pilot/` the attitude controller and the flight programs. |
| **Commands** | Registered with `Rpc.Sync(name, help, handler)` or `Rpc.Async(...)`. The help string is the documentation the AI reads: every parameter, its unit and range, the game's default. |
| **Development-only code** | Inside `#if DEV` (33 places), command names starting `dev_`. Check both variants: `./build.sh check`. |
| **The modding guides** | Before writing or reviewing plugin code, check the community's guides (the KSPModdingWiki's plugin pages; a private copy in the sessions repository's `kspmod/`). Where the code goes outside them, add a row to [`reference/modding-guides.md`](reference/modding-guides.md) sec. 3 with the guide page's internet address, what we do instead and why (Chris, 2026-12-03: "create the rule to review the moding guides in the folder ... kspmod and note the internet link if we go outside the guide lines"). |

### 4.2 The MCP server and tools (Python, `mcp/`, `install.py`, `tools/`)

- **Python 3.8 or later, standard library only**, in everything the player runs (`ksp_mcp.py`, `ksp_local.py`,
  `ksp_voice.py`, `install.py`). The one exception is `mcp/voice_worker.py`, which runs inside the voice edition's own
  environment (kokoro-onnx, faster-whisper, sounddevice) made by `setup_voice.sh` / `setup_voice.ps1`.
- A module docstring first, with the usage lines; sections divided by
  `# --------------------------------------------------------------------------- <title>`.
- Errors the AI will see are whole sentences that say what to do next ("KSP is not running ... Use ksp_start_game to
  launch it").
- **Tool and field names are `snake_case` with the unit last**: `timeout_s`, `every_s`, `pulled_apart_m`,
  `bent_deg`, `drag_kN`, `air_pressure_on_craft_kPa`. Tool names start `ksp_`. A new field reads as a plain phrase
  (`nose_off_the_way_it_flies_deg`).
- The tool descriptions and operating notes in `mcp/ksp_mcp.py` are what Claude is told. Changing them changes how
  the AI flies: treat them as code.

### 4.3 Build scripts (bash: `build.sh`, `setup.sh`, `package.sh`, `setup_voice.sh`, `tools/build/common.sh`)

- `#!/bin/bash`, a comment block with the usage lines, `set -euo pipefail`, `cd "$(dirname "$0")"`.
- Failures: `echo "error: <what> (<what to do>)" >&2; exit 1`. Success: a line starting `ok:`.
- A function's comment is on its own line, after the brace: `compile() {  # compile <out> <defines> <source dir>`.
  (Our own scripts use the generic guide's form, sec. 8.3 here.)
- `setup_voice.ps1` is the Windows twin of `setup_voice.sh`: a change to one is made to the other.

### 4.4 Platforms

Upstream is made and flown on a Mac, tried on Windows 11, never run on Linux, and says so. Keep code free of anything
that belongs to one system; where a path or a tool differs, handle all three as `common.sh` and `ksp_mcp.py` do.

## 5. Building, trying and recording

### 5.1 The commands

| Command | What it does | Ask first? |
| --- | --- | --- |
| `./build.sh check` | Compiles the release and the development variant into a temporary folder | No (seconds) |
| `python3 -m py_compile mcp/*.py install.py` | Checks the Python for syntax errors | No |
| `./build.sh dev` | Hot-reload build into the running game (first time: one KSP restart for the loader) | **Yes** (writes into the game) |
| `./build.sh release` | Normal build, installed into the game's `GameData` (KSP restart to load) | **Yes** |
| `./setup.sh` | Release build, install, and `.mcp.json` in this folder | **Yes** |
| `./package.sh` | The two downloads in `dist/` | Yes |
| `tools/rpc <command> '<json>'` | Calls one plugin command in the running game | Read-only commands: no. Anything that flies, warps, saves or builds: yes |
| `tools/mcp_call.py <tool> '<json>'` | Calls an MCP tool as Claude would | As above |
| `tools/trace 200` | The autopilot's flight recorder | No |
| `CustomCodeBuildScripts/upstream-check.sh` | The regular check of upstream: code, wiki, issues and pull requests | No (read-only) |
| `python3 CustomCodeBuildScripts/wiki_sync.py update` | Rewrites `wiki-orig/` from upstream's latest wiki, with our formatting fixes; never touches `wiki/`; commits nothing | No (seconds; say what changed) |

The game's log is `~/Library/Logs/Squad/KSP/Player.log`. `.mcp.json` holds this machine's paths: it is written by
`./setup.sh` (`./setup.sh --mcp` writes only it) and must never be committed; `.git/info/exclude` keeps it out
(sec. 10, question 3).

### 5.2 There is no test suite: the game is the test

Upstream has no automated tests. A change is shown to work by flying it, and the record of the flight is the
evidence. So:

1. **Compile** (`./build.sh check`) after every C# change, before anything else.
2. **Try it in the game**, the smallest flight that shows the change, in a sandbox save made for it. Ask first
   (sec. 1 item 3).
3. **Record it** in the CHANGELOG and, if it goes upstream, in the pull request, the way upstream records its own:
   the date, the system (Mac, KSP 1.12.5), the craft, what was asked, and what happened, with numbers. Say what was
   not tried.

### 5.3 Status words

The generic guide's (sec. 6), with these meanings here:

| Status | Means here |
| --- | --- |
| `IN PROGRESS` | Being worked on now |
| `AWAITING REVIEW` | Done, compiled, uncommitted; Chris reviews and commits |
| `COMMITTED` | On our branch |
| `LIVE-VERIFIED` | **Flown or seen in the game**, with the record (sec. 5.2 item 3). A clean compile does not earn it. |
| `RETIRED` | Removed on purpose (a change set upstream took, for one) |

### 5.4 The development install (reviewed 2026-12-01)

For making changes and trying them, use the development install, not the release one (Chris, 2026-12-01: "there is
a development install so we can make changes also and test").

| | |
| --- | --- |
| **What `./build.sh dev` installs** | `GameData/AIBridge/AIBridgeDev.dll`, a 5 KB loader (`src/DevLoader/DevLoader.cs`), and the bridge itself as `GameData/AIBridge/PluginData/dev/AIBridge.Core.<time>.bin`, compiled with `DEV`, so with the `dev_*` testing commands. It removes the release `AIBridge.dll` if there is one. |
| **How a change goes in** | Edit, then `./build.sh dev` again. It compiles a new `.bin` and keeps the newest two. The loader looks every half second and loads the newest into the running game: the old bridge's object is destroyed and a new one made from the new build. No restart. |
| **When KSP must restart** | Only for the loader itself: the first install while the game runs, or after `src/DevLoader/DevLoader.cs` changes (`build.sh dev` reinstalls it then). |
| **The MCP server** | Not part of it. A change to `mcp/*.py` takes effect when the Claude client starts the `ksp` server again: a new session, or reconnecting the server. |
| **Back to the release build** | `./build.sh release`: removes the loader and `PluginData/dev`, installs `AIBridge.dll`; restart KSP. |
| **Installed here** | 2026-12-01: the loader and build `20261201220313`, with KSP not running; `.mcp.json` by `./setup.sh --mcp`. Seen working the same evening: Chris started KSP and the panel showed; `Player.log` has `[AIBridgeDev] watching ...`, `[AIBridge] v0.11.0 listening on 127.0.0.1:5770` and `[AIBridgeDev] loaded AIBridge.Core.20261201220313.bin`, and no exceptions; `tools/rpc status` answered (main menu, AI control on). |

What to know, from reading the loader:

- **Every reload adds a copy of the bridge to the game's memory**: the game's runtime (Mono) cannot unload an
  assembly. That is fine for a session of edits; restart KSP now and then during a long one.
- **A build that will not load** is logged in `Player.log` as `[AIBridgeDev] failed to load ...`, and the loader waits
  for the next build. Look there first when a change seems not to have taken.
- **The development variant is what runs.** Before anything is offered upstream, check that the release variant
  compiles too (`./build.sh check` does both), and for behaviour that matters, fly it on `./build.sh release` as well.

## 6. Change sets, markers and branches

The generic guide's sec. 7 applies. Here:

- **Remotes.** `origin` is ours. `upstream` is `https://github.com/IshiakiZ/ksp-ai-bridge.git`, **fetch only**
  (`git remote set-url --push upstream DISABLE`; added 2026-12-01, Chris: "only fetch from upstream do not merge back
  in"). Nothing of ours goes to upstream except as a pull request (sec. 7). A remote lives in `.git/config`: add it
  again on every fresh clone ([`session-start-and-checkpoint.md`](session-start-and-checkpoint.md) sec. 1).
- **Each change set** has a document `change-sets/csNN-<slug>.md`, a row in the [register](change-sets/README.md), a
  CHANGELOG entry, and markers in the code:

  | File | Marker |
  | --- | --- |
  | C# | `// FORK: cs01 -- CustomCodeDoc/change-sets/cs01-<slug>.md` |
  | Python, bash | `# FORK: cs01 -- CustomCodeDoc/change-sets/cs01-<slug>.md` |
  | PowerShell | `# FORK: cs01 -- ...` |
  | Markdown | `<!-- FORK: cs01 -- CustomCodeDoc/change-sets/cs01-<slug>.md -->` (an HTML comment: the page does not show it) |

  A marker sits on the line above the changed lines and always starts `FORK: csNN`. Numbers are `csNN`, two digits,
  never reused, counted per repository. **The LMP fork's are `lmp-csNN`** (Chris, 2026-12-04: "let call the change
  request lmp-cs01 as we know it is a LMP change request"), with their write-ups in its own
  `CustomCodeDoc/change-sets/lmp-csNN-<slug>.md`. There the marker says what changed in a few words, and a second line
  points to the file's footer (sec. 8.4); `(4)` is the point in the footer's entry:

  ```csharp
  // FORK: lmp-cs01 (4) -- null when the couple wasn't done here: the crash of issue #380
  //   (see the Fork Change Notes at the end of this file)
  ```
- **Markers never go upstream.** A branch offered upstream is made from `upstream/main` with the change alone (sec. 7).
- **Upstream's Markdown.** `README.md` is upstream's file, carried with change set
  [`cs01`](change-sets/cs01-readme-formatting.md): its lines joined by `md_join.py`, "Works on" as a list, and the
  fork notice, which must say what the fork changes for as long as it changes anything (CC BY 4.0).
  **Two wikis** (Chris, 2026-12-03: "create a folder wiki-orig that has the original wikis ... The wiki-orig is just for comparing and reviewing. Let's start making changes in the wiki folder itself"):
  - **`wiki-orig/`** is upstream's wiki with two formatting fixes (one line per paragraph and list item; page links
    that name their files), made by `CustomCodeBuildScripts/wiki_sync.py` and **never edited by hand**: it is for
    comparing and reviewing. When upstream changes its wiki, `wiki_sync.py update` rewrites it, and its diff shows
    what upstream changed (upstream-merge-and-review sec. 3 item 6).
  - **`wiki/`** is **our wiki**: upstream's pages changed to match our build, and pages of our own, so that an AI
    reading it (cs20) learns this build, not upstream's. It is edited by hand, in upstream's voice and form (no front
    matter, no History table, no `FORK:` markers: `diff -r wiki-orig wiki` shows everything of ours), except
    `wiki/AI-Guides/`, whose pages keep the house style. It describes **the build in the game**: a tool or behaviour
    comes into it with the hot-swap that brings it. Upstream's changes are carried in by hand from `wiki-orig/`.
  - **Every change to `wiki/` is a row in [`CHANGELOG-wiki.md`](CHANGELOG-wiki.md)**: the page, what changed, why
    (the change set or finding), newest first.
  - **A feature is not installed until the wiki has it** (Chris, 2026-12-05: "Also note when we add features we need
    to update the wiki"). Every install that brings a tool, an action, a field or a behaviour the AI sees updates, in
    the same piece of work: the pages it touches (the change set's own Wiki section lists them), `Home.md`'s build
    line, and the rows in `CHANGELOG-wiki.md`. The install's report names the pages changed, or says that none
    needed it and why. (Found missing on 2026-12-05: cs33 went into the games on 2026-12-04 with most of its wiki
    unwritten.)
  - A correction that is upstream's too is offered upstream (sec. 7), written against upstream's own page in
    `wiki-orig/`.
- **Branches.**

  | Branch | For |
  | --- | --- |
  | `main` | Upstream's `main`, `CustomCodeDoc/`, and our change sets |
  | `upstream-merge/<YYYYMMDD><letter>` | Taking an upstream release |
  | `cs/<NN>-<slug>` | Work on a change set |
  | `upstream-pr/<slug>` | A change offered upstream, branched from `upstream/main`, in upstream's style, with no markers and nothing from `CustomCode*` |

- **Never squash an upstream merge**; merge with `--no-ff` so upstream's commits keep their identity.

## 7. Helping upstream: findings, issues and pull requests

Part of the aim. Chris, 2026-12-01: "We will suggest PRs when we see something that needs to be fixed and we fix
and test." The ledger and the procedure are in [`upstream-tracking.md`](upstream-tracking.md); the rules are:

1. **Write a finding down when you find it**, as a row in the ledger: what, where (file and line, or wiki page), how it
   was seen, and the evidence. A finding needs no permission. **Then fix it in our build** (a change set, sec. 2
   item 3.1) and say in its row which change set fixed it and whether the fix has been tried in the game; the draft
   for upstream describes the bug and offers our fix.
2. **Check it before offering it**: against upstream's latest `main` (it may be fixed), against the wiki's
   [Limits](../wiki/Limits.md) page (it may be known), and in the game where it is about behaviour.
3. **Draft the text in the ledger**, in upstream's voice (sec. 3.2). An issue says what was seen, on what (system,
   KSP version, mod version), the smallest way to see it again, and what was expected. A pull request is small, does
   one thing, compiles in both variants, and says how it was tried.
4. **Chris decides what is filed, and files it** (or says "file it" for that one item). Writing to GitHub is never
   done without his yes in the current turn.
5. **Write upstream's numbers in full**: `IshiakiZ/ksp-ai-bridge#1`, never a bare `#1`.
6. **Contributions go under upstream's licence**, CC BY 4.0, as upstream's own work is.
7. **Watch how upstream takes outside work.** Releases come from a private workspace as one commit each, so a pull
   request may be applied by hand rather than merged. The first outside pull request,
   `IshiakiZ/ksp-ai-bridge#1` (2026-11-30), is the example to watch (ledger).

## 8. Files we create

**Every file we create carries our header and footer, whatever its language** (Chris, 2026-12-01: "following the same
rules for anything that we create"). The only files without them are files that cannot hold a comment, upstream's
files (which get a footer of change notes, and no header, when we change them: sec. 8.4), and files written to go
upstream.

### 8.1 Headers and footers, by kind of file

| File | Header and footer |
| --- | --- |
| Our bash scripts (`.sh`) and PowerShell scripts (`.ps1`) | The `#` form, after the `#!` line |
| Our Python (`.py`) | The `#` form, after the `#!` line and before the module docstring |
| A C# file we add (`.cs`) | The `//` form. The build compiles every `.cs` under `src/AIBridge/`, so a C# file of ours is always inside upstream's tree and always part of a change set: its `Notes:` name the change set |
| A Python or bash file we add inside upstream's folders (`mcp/`, `tools/`) | The `#` form; its `Notes:` name its change set |
| Config that takes `#` (`.toml`, `.yml`, `.conf`, a list) | The `#` form |
| Markdown | Front matter and a `## History` table instead (generic sec. 4) |
| JSON (`.mcp.json` and the like) | None: JSON has no comments |
| Upstream's files we change (C#, Python, bash) | No header. A footer of fork change notes (sec. 8.4), and at each change a `FORK:` marker of one or two lines (sec. 6) |
| Upstream's Markdown we change (`README.md`) | The `FORK:` marker only (sec. 6) |
| Upstream's files we don't change | None |
| A file on an `upstream-pr/` branch | None: it is written in upstream's style (sec. 7), with our header and footer taken off |

**The `#` form** is the generic guide's (generic sec. 3), with this project's names. Each rule line is `#` and 85
characters, 87 in all.

```bash
#!/usr/bin/env bash
#=====================================================================================\
# Project: KSP AI Bridge (fork)
#    Repo: ksp-ai-bridge
#    File: CustomCodeBuildScripts/upstream-status.sh
# Version: 1.0.0
# Changed: 2026-12-01 08:45:00 PM PST
#+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
# Notes:
#   What the file does, how to use it (commands, arguments, variables, exit status)
#   and its standing rules. Everything a reader needs before the code.
#
#   Usage:
#     CustomCodeBuildScripts/upstream-status.sh            # what this does
#-------------------------------------------------------------------------------------/
set -euo pipefail

# Function emit - Print output message
emit() { printf '%s\n' "$*"; }

#=====================================================================================\
# Change Log (oldest first; add new entries at the end)
#+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
# 2026-12-01 - 1.0.0: First version (Chris: why it was asked for).
#-------------------------------------------------------------------------------------/
```

**Python** uses the same `#` form. The module docstring follows the header, one line saying what the module is (Python
still takes it as the module's `__doc__`, since comments come before it). The usage lives in the header's `Notes:`
only, so it is written in one place. The footer is the last thing in the file, after the `__main__` block.

```python
#!/usr/bin/env python3
#=====================================================================================\
# Project: KSP AI Bridge (fork)
#    Repo: ksp-ai-bridge
#    File: CustomCodeBuildScripts/wiki_check.py
# Version: 1.0.0
# Changed: 2026-12-01 08:45:00 PM PST
#+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
# Notes:
#   What the file does, how to use it and its standing rules.
#
#   Usage:
#     python3 CustomCodeBuildScripts/wiki_check.py          # what this does
#-------------------------------------------------------------------------------------/
"""Compares wiki/ with upstream's wiki."""
import sys


def main():
    """Print what differs, and return 1 if anything does."""
    return 0


if __name__ == "__main__":
    sys.exit(main())
#=====================================================================================\
# Change Log (oldest first; add new entries at the end)
#+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
# 2026-12-01 - 1.0.0: First version (Chris: why it was asked for).
#-------------------------------------------------------------------------------------/
```

**C#** uses the same header with `//` in place of `#`. Each rule line is `//` and 85 characters, 88 in all, so the run of
`=`, `+` or `-` is the same length in every language. The header comes before the `using` lines and the footer after
the namespace's closing brace. Between them the file follows upstream's style (sec. 4.1), `/// <summary>` comments
included.

```csharp
//=====================================================================================\
// Project: KSP AI Bridge (fork)
//    Repo: ksp-ai-bridge
//    File: src/AIBridge/Api/ExampleApi.cs
// Version: 1.0.0
// Changed: 2026-12-01 08:45:00 PM PST
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// Notes:
//   What the file does, and the commands it registers.
//   FORK: cs01 -- CustomCodeDoc/change-sets/cs01-<slug>.md
//-------------------------------------------------------------------------------------/
using System;

namespace AIBridge
{
    /// <summary>What the class is for.</summary>
    public static class ExampleApi
    {
    }
}
//=====================================================================================\
// Change Log (oldest first; add new entries at the end)
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-01 - 1.0.0: First version (Chris: why it was asked for).
//-------------------------------------------------------------------------------------/
```

**The rules for every form** are the generic guide's (generic sec. 3):

- `File:` is the path from the repository root, with `/`.
- `Version:` and `Changed:` change with every edit, a scripted one too. `Changed:` is Los Angeles time, from
  `TZ=America/Los_Angeles date '+%F %I:%M:%S %p %Z'`.
- The footer holds only the dated history, oldest first. Each new entry is appended above the closing line, and nothing
  ever goes below the footer.
- A standing rule found in an old history entry is copied up to `Notes:`.

Checked 2026-12-01: a bash script, a Python module and a C# file with these headers and footers ran, imported (with
the docstring intact) and compiled (with `tools/build/common.sh`'s own compiler settings).

### 8.2 Where they go

Documents in `CustomCodeDoc/`; build and check scripts we write in `CustomCodeBuildScripts/` (never shipped:
`package.sh` copies only upstream's files into the downloads), each listed in its
[`README.md`](../CustomCodeBuildScripts/README.md). The journal of the games played through the bridge is not in this
repository: it is its own, [`ksp-ai-bridge-sessions`](https://github.com/mrchriswanderson/ksp-ai-bridge-sessions), one folder per save (moved out of `CustomCodeGame/` here
on 2026-12-02, Chris). **Our wiki is `wiki/`** and upstream's, for comparing, is `wiki-orig/` (sec. 6). The guides
for any AI that flies with the bridge are in `wiki/AI-Guides/` (Chris, 2026-12-03: "Keep the guide in sync here -
CustomCodeAIGuides/", then "move CustomCodeAIGuides to wiki/AI-Guides ... Then the mcp can use just wiki"): the
general version of the playing session's guides, written by the development session only, kept in step as its
`README.md` says, and offered over MCP with the rest of `wiki/` (cs20). Their pages follow the house style (front
matter, a History table), as in `CustomCodeDoc/`. Create a folder only when its first file arrives, with a
`README.md`.

### 8.3 Scripts, functions and names

- **Languages:** bash for glue, Python 3.8+ standard library when bash is not enough (sec. 0).
- **Generic sec. 8.2 applies:** `--help` prints the header's `Notes:` (the header is the help), `--version` prints its
  `Version:`, an unknown option is an error that runs nothing, and a check prints `PASS` / `WARN` / `FAIL` / `INFO`
  lines and a total.
- **Every function says what it does, in its language's form:** in bash a comment on the line above,
  `# Function emit - Print output message`; in Python a one-line docstring; in C# a `/// <summary>` line, as upstream
  writes them.
- **File names follow the language:** shell scripts in kebab-case (`upstream-status.sh`); Python in snake_case
  (`wiki_check.py`), so a module can be imported, as upstream's are; C# in PascalCase after the class
  (`ExampleApi.cs`), as upstream's are.
- **Comments are ASCII** (sec. 3.1).

### 8.4 Upstream's files we change: the fork change notes footer

Chris, 2026-12-04: "going forward I think it make sense to add change notes in the foot for forked code also, just
the footer as we do not need to create a header at this time." The aim: give back to the projects we fork in a way
that helps them, and keep a full record of each change (an agent made it, for a reason, and tested it a certain
way) where it does not push the code down: "Trying to keep the comments around the code to one or two lines and then
reference the footer".

- **No header.** Upstream's file starts as upstream wrote it.
- **At each change, one or two lines:** the `FORK:` marker (sec. 6) and, in the LMP fork, the line "(see the Fork
  Change Notes at the end of this file)". The explanation goes in the footer and the change set's write-up. Upstream's own `/// <summary>` comments stay upstream's form for a new
  method (sec. 8.3), kept to a line or two.
- **The footer** is the last thing in the file, after upstream's last line, in the file's comment form, with our rule
  lines (sec. 8.1). Its top names the fork, the upstream commit it was made from, and where the write-ups are.
  Entries are oldest first, appended above the closing line, each starting `YYYY-MM-DD - csNN:` (`lmp-csNN:` in the
  LMP fork) and a title that names upstream's issue in full where there is one (`LunaMultiplayer/LunaMultiplayer#380`).
  Then, as they apply:
  - `Write-up:` the change set's document;
  - `Seen:` what happened, in the log's words;
  - `Why:` the cause, read in the code;
  - `Changes:` what changed, as numbered points matching the markers' `(n)` (`Change:` when there is one);
  - `Not taken:` what was looked at and left out, and why (another pull request's approach, for example);
  - `Tested:` the build, the reviews, the game tests done, and the tests still to do (brought up to date as they are
    done);
  - `Upstream:` "not offered yet", or the issue or pull request in full (`owner/repo#N`);
  - `By:` who made the change; an agent names its model.

  When one change spans several files, one file holds the full entry and the others give their own points and say
  where the full entry is.
- **The fork is public:** nothing private in a footer (sec. 2 item 6). No local paths, addresses, or players' or
  people's names beyond what a public issue already says ("player A", "a station's port").
- **ASCII, lines up to 88 characters** (the rule line's length).
- **Never upstream.** A pull request's branch carries neither markers nor footers (sec. 7); its description is written
  from the footer.
- **Merges.** A footer conflicts only when upstream changes the file's last lines; keep both.
- **Where it applies.** The LMP fork from 2026-12-04: `lmp-cs01` to `lmp-cs03` in the code, each with a write-up in
  its `CustomCodeDoc/change-sets/`, and `lmp-cs04`, the wiki copy, a write-up only (it changes no upstream file). In
  this repository and the Telemachus fork the change sets have documents already, so an entry there is short and names
  its document; footers on the files changed before 2026-12-04 wait for Chris's word.

```csharp
                // FORK: lmp-cs01 (4) -- null when the couple wasn't done here: the crash of issue #380
                //   (see the Fork Change Notes at the end of this file)
                if (_dominantVessel)
...
}
//=====================================================================================\
// Fork Change Notes (oldest first; add new entries at the end)
//   Fork: mrchriswanderson/LunaMultiplayer, from LunaMultiplayer/LunaMultiplayer
//   master 8550d29a. Each change is marked in the code with a "FORK: lmp-csNN (n)"
//   comment; what it does, why, and how it was tested are here. Each change set's
//   full write-up is in CustomCodeDoc/change-sets/lmp-csNN-<slug>.md.
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-04 - lmp-cs01: LunaMultiplayer/LunaMultiplayer#380, "Docking with other
//              player leads to one player getting kicked".
//   Write-up: CustomCodeDoc/change-sets/lmp-cs01-coupling-disconnect.md
//   Seen:    ...
//   Why:     ...
//   Changes: (1) ... (4) A null check on _dominantVessel before MakeActive.
//   Tested:  client built: 0 errors. In-game tests still to do: ...
//   Upstream: not offered yet (no pull request).
//   By:      Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
```

## 9. References and numbers

- **Sections**: `sec. 4.2`; another document's: `upstream-tracking sec. 2` (the file name without `.md`). A sentence
  starts "Section 4.2 says ...", never with `sec.`.
- **Change sets**: `cs01`, two digits, lower case.
- **GitHub**: always `owner/repo#N`: `IshiakiZ/ksp-ai-bridge#1` for upstream, `mrchriswanderson/ksp-ai-bridge#N` for
  ours. There is no work-item tracker here yet, so a bare `#N` means nothing (sec. 10, question 2).
- **Versions and tags**: upstream's `vX.Y.Z` (`v0.11.0`). Commits by short SHA (`1e730cd`).
- **Dates**: Los Angeles time, `TZ=America/Los_Angeles date +%F`.

## 10. Open questions

Each needs Chris's decision; the answer then moves into the section it belongs to.

1. **The wiki copy. Decided 2026-12-01 (Chris):** `wiki/` is kept in our repository as upstream's wiki with
   formatting fixes ("It's not going to be a perfect copy. It will be formatting issues mostly"), kept up to date and
   checked every session like upstream's code. **Changed 2026-12-03 (Chris):** that copy is now `wiki-orig/`, for
   comparing and reviewing, and `wiki/` is our wiki, edited to match our build (sec. 6; "With the wiki.original,
   you'll be able to sync and use the script to keep them in sync. We'll create a change log CustomCodeDoc
   CHANGELOG-wiki.md for reference"). Now in sec. 6, upstream-merge-and-review sec. 3 item 6 and
   session-start-and-checkpoint sec. 1 step 5. (Considered first: a separate clone kept out of our repository. It
   saved no step, since upstream's wiki is a repository of its own either way, and it was missing from a fresh
   checkout.)
2. **Work items. Decided 2026-12-01 (Chris): the CHANGELOG for now**, GitHub issues on our fork later ("How would
   you recommend those to work? And when should we switch?"). *When to switch:* when the first fix we mean to offer
   upstream as a pull request begins, or when more than three pieces of work are open at once, whichever comes
   first. *How they would work:*
   - Turn on Issues for our fork: GitHub leaves them off on a fork (Settings, General, Features).
   - One issue per piece of work, titled as its CHANGELOG entry (`cs02: ...`, `F02: ...`), with labels
     `change-set`, `upstream-finding`, `upstream-pr` or `docs`.
   - Its number written in full everywhere, `mrchriswanderson/ksp-ai-bridge#N` (sec. 9). The CHANGELOG entry gets a
     `**Work item:**` line, and the branch is `fix/<N>-<slug>` or `cs/<NN>-<slug>`.
   - A fix for upstream then runs: the finding in `upstream-tracking.md` -> our issue -> a branch, the fix, a flight
     in the game -> an `upstream-pr/<slug>` branch -> the pull request upstream, on Chris's yes, its number in the
     ledger row and in our issue.
   - Opening or changing an issue writes to GitHub: Chris's yes, as for anything filed upstream.
3. **`.mcp.json` and `.obsidian/`. Decided 2026-12-01 (Chris):** kept out of git by `.git/info/exclude`, a local
   file, so upstream's `.gitignore` is untouched (session-start-and-checkpoint sec. 1 step 6).
4. **The memory copy** (generic sec. 12: Claude's memory copied into the repository). *Recommendation:* not until there
   is more than one machine; the memory for this project points at these documents.
5. **Upstream's `README.md`. Decided 2026-12-01 (Chris: "Please finish fixing the README.md"):** carried as change set
   `cs01`, its lines joined by the same script as the wiki's, so that cs01 sec. 4 can put it back after each merge.
   Now in sec. 6. (Recommended first: keep upstream's README and use Obsidian's "Strict line breaks" setting for
   reading.)
6. **The licence of our own files. Decided 2026-12-01 (Chris: "Anything I will follow the same license",
   https://creativecommons.org/licenses/by/4.0/legalcode):** our additions (`CustomCodeDoc/`,
   `CustomCodeBuildScripts/`, our change sets, the wiki's formatting) are under CC BY 4.0, as the mod is, said in
   `CustomCodeDoc/README.md` sec. 1; anything of ours can go upstream as it is. An Apache licence cannot go on the mod:
   it is Ishiaki's, and only he can change its licence. `LICENSE.md` at the root is Chris's copy of Ishiaki's
   licence notice, the same text as `LICENSE`.

## History

| When | What |
| --- | --- |
| 2026-12-05 11:55 PM | Sec. 1 item 8: each session's resume and memory live in the sessions repository, `game-sessions/agents/<session>/`; `session-resume.md` leaves this repository (Chris: "As we don't need to store all this into the repo, we need to keep it over here"). |
| 2026-12-05 | RULE 1 (new), no call home: nothing we write, build, install or run reaches beyond this computer and our network unless Chris asked for it by name; what new code, code we take in and a call home already in each need; what is seen beats what was read (Chris: 'Note the detal with "very start of an LMP server sends a network-address check to LMP's public master" is what we call a "call home" and we have a rule for that. Can you verify the code for anything else like that, like a crash or anything'; "That is a key style guide, and want to make sure always this does not happen"). |
| 2026-12-04 | Sec. 8.4 (new), and sec. 0, sec. 6, sec. 8 and sec. 8.1 to match: upstream's files we change get a footer of fork change notes and no header, and the comment at each change stays one or two lines and points to the footer (Chris: "going forward I think it make sense to add change notes in the foot for forked code also, just the footer"). First applied to the LMP fork's four changed files. Then the LMP fork's change sets named `lmp-csNN`, with write-ups in its own `CustomCodeDoc/change-sets/` and a second marker line, "(see the Fork Change Notes at the end of this file)" (Chris: "let call the change request lmp-cs01 as we know it is a LMP change request"; "keep the "(see the Fork Change Notes at the end of this file)" as that helps"). |
| 2026-12-03 | Sec. 2 item 6: anything that needs to be private goes to the sessions repository, not only licensing (Chris: "Anything we need to be private let us place in the other repo"). |
| 2026-12-03 | Sec. 1 item 8: the playing session's recommendations come to the development session, which puts them in Chris's forms as the recommended answers with its notes (Chris, form `Mac-1203-9393`, answer 6). |
| 2026-12-03 | Sec. 2 item 4: the fork's version also in `ksp_status`, with the build ID, from cs20's code (Chris, form `Mac-1203-9393`, answer 5). |
| 2026-12-03 | Sec. 4.1, the modding guides: check them before plugin code; every place we go outside them in `reference/modding-guides.md` with the guide's address (Chris, 2026-12-03: "create the rule to review the moding guides in the folder ... kspmod and note the internet link if we go outside the guide lines"). |
| 2026-12-03 | Sec. 2 item 3.1 and sec. 7 item 1: every bug we see is fixed in our build as a change set and written up for upstream (Chris, 2026-12-03: "Note we want to fix any issues we see and document for the upstream as a rule."); before, a fix was carried only if needed before upstream's next release. |
| 2026-12-03 | Sec. 2 item 6: licensing; anything in doubt stays in the private sessions repository, and this one says what exists and where to get it (Chris, form `Mac-1203-61b9`). |
| 2026-12-03 | Secs. 0, 5.1, 6, 8.2 and 10 item 1: two wikis, `wiki-orig/` (upstream's, made by `wiki_sync.py` 1.1.0, for comparing) and `wiki/` (ours, edited to match our build, each change in `CHANGELOG-wiki.md`) (Chris: "create a folder wiki-orig that has the original wikis ... The wiki-orig is just for comparing and reviewing. Let's start making changes in the wiki folder itself"). |
| 2026-12-03 | Sec. 8.2: the AI guides moved to `wiki/AI-Guides/` (Chris: "move CustomCodeAIGuides to wiki/AI-Guides ... Then the mcp can use just wiki"). |
| 2026-12-03 | Sec. 8.2: `CustomCodeAIGuides/`, the AI guides kept in step with the playing session's (Chris: "Keep the guide in sync here - CustomCodeAIGuides/"). |
| 2026-12-03 | Sec. 1 item 8: a tools note to the playing session after every hot-swap, for its guides (Chris, form `Mac-1203-07e0`, answer 3). |
| 2026-12-02 | Sec. 1 item 8: the two sessions' names, `KSP AI Bridge Connection` (playing) and `KSP AI Bridge Devlopment` (development), and Claude Remote Control for both (Chris: "Document that the remote connection can be used and we have two of them"). |
| 2026-12-02 | Sec. 2 item 4: the fork's own version, `0.Y.n`, in `BuildInfo.Version` (Chris, form `Mac-1202-8912`). |
| 2026-12-02 | Sec. 1 item 4: the Steam copy uninstalled; its saves folder left behind (Chris). |
| 2026-12-02 | Sec. 1 item 4: `KSP_DIR` set in `~/.zshrc` (Chris), with `DOTNET_ROOT`; the setup in session-start-and-checkpoint sec. 0. |
| 2026-12-02 | Sec. 1 item 4: the game is at `~/Projects/SourceCode-Personal/KSP` (the GOG edition, installed by Chris), found with `KSP_DIR`. |
| 2026-12-02 | Sec. 1 item 8: the journal's repository keeps `.mcp.json` out in its `.gitignore` (Chris). |
| 2026-12-02 | Sec. 1 item 8: how the two sessions work together (Chris, form `Mac-1202-584b`, questions 5 and 11 to 13). |
| 2026-12-02 | Sec. 1 item 8 and sec. 8.2: the game journal moved to its own repository, `ksp-ai-bridge-sessions` (Chris). |
| 2026-12-02 | Sec. 1 item 8: two sessions work here; the development session does not update `CustomCodeGame/` (Chris). |
| 2026-12-02 | Sec. 1 item 1: check the other session before any push (Chris). |
| 2026-12-01 | sec. 8.2: `CustomCodeGame/`, the game journal, in git (Chris: "save resume files and details in a Markdown file for this game"; form answer "Repo folder, in git"). |
| 2026-12-01 | sec. 1 item 7: command lists for this Mac's zsh start `: 'Run on: ...'`, and a git step that needs a password unsets VS Code's `GIT_ASKPASS` (Chris pasted list `Mac-1201-c380.1`: "command not found: #", then the push waited on an unseen prompt). |
| 2026-12-01 | sec. 0, the row for generic sec. 13: commits authored with Chris's GitHub noreply address (Chris, form `Mac-1201-2675`). |
| 2026-12-01 | Chris's answers (form `Mac-1201-c881`): RULE 0 eased, the agent checks in when Chris asks in that turn ("The Rule for this project is you can check in the code for me"); the upstream remote added, fetch only (sec. 6), and pull requests after we fix and test (sec. 7); sec. 10 questions 2 (the CHANGELOG for now; how GitHub issues would work and when to switch), 3 (`.mcp.json`, `.obsidian/` excluded) and 6 (CC BY 4.0 for our files) decided; sec. 5.4 (new): the development install, reviewed ("Can you review that option?"). |
| 2026-12-01 | sec. 10 question 5 decided: `README.md` carried as `cs01` (Chris: "Please finish fixing the README.md"); sec. 6 says so, and gives the Markdown form of a `FORK:` marker. sec. 10 question 6 (new): the licence of our own files (Chris: "check the GitHub for a LICENSE or add one like Apache"). |
| 2026-12-01 | sec. 10 question 1 decided: `wiki/` is upstream's wiki with formatting fixes, made by `wiki_sync.py`, checked every session (Chris: "we need to fix the wiki ... make sure that we keep the wiki up to date and check regularly for any changes, as we should the upstream code"); sec. 6, sec. 1 item 3, sec. 5.1 and sec. 8.2 follow. sec. 10 question 5 (new): upstream's `README.md`, edited by hand. |
| 2026-12-01 | sec. 8 "Files we create" (was "Our own files"): a header and footer on every file we create, in its language's comment form -- the `#` form for bash, Python, PowerShell and config, the same header in `//` for C# -- with a template for each, where none goes, function comments and file names by language (Chris: "Did you update the style guide for the Python code header and C header so that we are following the same rules for anything that we create?"). sec. 0 row for generic sec. 3 to match. sec. 10 question 1: the recommendation is now to commit `wiki/` (Chris: "Why do we create a wiki clone compared to putting the wiki inside of the source code area here to match?"). |
| 2026-12-01 | Written (Chris: "follow the methodology for interactions and for programming and style ... create our own set of style guides and document standards ... update only as needed, follow the upstream code, and also participate in identifying and helping out to make it better"). Made from the style guides of Chris's other projects, and from reading upstream's README, wiki, code and history at `v0.11.0` (`1e730cd`). |
