---
name: game-sources
description: Where to look things up about Kerbal Space Program itself while reviewing upstream or writing a change set -- the game's code (the probe), the game's own files in the install (strategies, experience, tech tree, science, contracts, its text), the KSPedia, and the community KSP wiki -- and which to trust when they disagree. Open it before writing bridge code against a game feature, or when a review asks "how does the game do this?".
metadata:
  status: current
  owner: Chris
  written: 2026-12-02
---

# Where to look things up about the game

**What this is.** The places to learn how Kerbal Space Program 1 (1.12.5) works, for reviews and for change sets,
in the order to trust them. The game is the authority: the bridge's commands follow its own paths (cs03, cs09).

## 1. The sources

| Source | What it is good for | How |
| --- | --- | --- |
| **The game's code** | Exactly what the game does: which method a button calls, what an event carries, where the cost is taken (cs09: hiring), what is public | The read-only probe, [`CustomCodeBuildScripts/ksp-probe/`](../../CustomCodeBuildScripts/ksp-probe/Program.cs): `type:`, `il:`, `grep:`, `uses:` on `$KSP_DIR/KSP.app/Contents/Resources/Data/Managed/Assembly-CSharp.dll`. Then `./build.sh check` confirms the names. It reads the game's names and instructions (IL) with .NET's own metadata reader, without decompiling, and nothing it prints is kept in this repository; the licensing question (decompiling and the game's EULA) is in the private sessions repository's `KSP_SDK/README.md` (sec. 3 below) |
| **The game's own files** (plain text, in the install) | The numbers and rules the game loads | `$KSP_DIR/GameData/Squad/`: `Strategies/Strategies.cfg` (the Administration building's strategies: costs, durations, reputation range), `Experience/Traits.cfg` (what each crew role does by level), `Resources/TechTree.cfg`, `Resources/ScienceDefs.cfg`, `Contracts/`, `Localization/dictionary.cfg` (all the game's words, the KSPedia's page titles among them) |
| **The KSPedia** (in the game) | The game's own explanations, with pictures | In the game: the KSPedia button. On this Mac, as Markdown: [`kspedia_export.py`](../../CustomCodeBuildScripts/kspedia_export.py) writes it into `../ksp-ai-bridge-sessions/kspedia/` (182 pages, `Home.md` first; open that folder in Obsidian), from `$KSP_DIR/GameData/Squad/KSPedia/*.ksp` (194 compressed Unity bundles). Squad's text and pictures: read it there, quote little, **never in a public repository** (the sessions repository keeps the folder because it is private: Chris's decision, 2026-12-02) |
| **The KSP wiki** (community) | Mechanics explained, history, figures, parts: a place to start | [wiki.kerbalspaceprogram.com](https://wiki.kerbalspaceprogram.com/wiki/Main_Page). Written by players over many versions: check what matters against the game's files or code before building on it |
| **The KSPModdingWiki** (community, kept up to date; the rule for it and where we go outside it: [modding-guides](modding-guides.md)) | How a plugin is written and loaded: the game's core concepts (add-ons, `GameEvents`, vessel modules, what is saved), the order the game runs a plugin's code, setting a plugin up, the modders' tools | [github.com/KSPModdingLibs/KSPModdingWiki/wiki](https://github.com/KSPModdingLibs/KSPModdingWiki/wiki): [Guides and Resources](https://github.com/KSPModdingLibs/KSPModdingWiki/wiki/Guides-and-Resources), [KSP Core Concepts](https://github.com/KSPModdingLibs/KSPModdingWiki/wiki/KSP-Core-Concepts), [Execution order of plugins' code](https://github.com/KSPModdingLibs/KSPModdingWiki/wiki/Execution-order-of-plugins-code), [Creating a new plugin mod on Windows](https://github.com/KSPModdingLibs/KSPModdingWiki/wiki/Creating-a-new-Plugin-Mod-on-Windows) (and a Linux page; none for the Mac: our `build.sh` is the Mac way), [Tools](https://github.com/KSPModdingLibs/KSPModdingWiki/wiki/Tools). Chris, 2026-12-03: "Oh I love this site". Check what matters against the code, as for the KSP wiki |
| **Unity's Scripting Reference, 2019.4** | The UnityEngine side: `MonoBehaviour`'s calls and their order (`Awake`, `Start`, `FixedUpdate` ...), `GUI`, `Time`, physics | [docs.unity3d.com/2019.4/Documentation/ScriptReference/](https://docs.unity3d.com/2019.4/Documentation/ScriptReference/). The game runs on Unity 2019.4.18f1 (its `Info.plist`) |
| **The game's API reference** (Squad's last, in a copy) | The game's classes and members as Squad documented them (old, and not everything) | Squad's own addresses (`kerbalspaceprogram.com/api/index.html`, `www.kerbalspaceprogram.com/ksp/api/index.html`) return 404 (checked 2026-12-03); the KSPModdingWiki links [a copy of the last one](https://kspmoddinglibs.github.io/KSPDocsSite/) ("currently just a copy of the last available one"). Older and written by the community: [Anatid's XML documentation](https://github.com/Anatid/XML-Documentation-for-the-KSP-API) and the wiki's Community API Documentation. Check what any of them says against the probe |
| **The KSP SDK of 2011** (KSP_SDK v0.6, PartLab) | Nothing, now | Still offered on the KSP wiki's front page; obsolete. Its Mac program is i386 and PowerPC and does not run on this Mac, and the bridge needs none of it |
| **Upstream's wiki** | What the bridge does and how it was tried | Our wiki, [`wiki/`](../../wiki/Home.md), matched to our build; upstream's as it is, [`wiki-orig/`](../../wiki-orig/Home.md) (`wiki_sync.py`) |

## 2. When they disagree

The code (the probe); for Unity's own side, Unity's Scripting Reference. Then the game's files, then the KSPedia, then
the community's: the KSP wiki, the KSPModdingWiki, the old API notes. Write down in the change set which one a fact
came from (cs09 sec. 2.4 is an example).

## 3. Not provided here, and where to get it

This repository is public, so what is not ours to give, or whose licence is in doubt, is not in it (style-guide sec. 2
item 6; Chris, 2026-12-03: "we want to share. So we can always docuemtn what we found a where someone can get access
to tools or documents that we can not provide").

| What | Where it is | How anyone gets it |
| --- | --- | --- |
| The game, its code and its files | Your own copy of KSP 1.12.5 | Bought from the game's sellers (this Mac's is a GOG copy); `$KSP_DIR` points the scripts at it |
| The KSPedia as Markdown | The private sessions repository (`kspedia/`) | Run `kspedia_export.py` against your own copy of the game |
| Our notes on licensing (decompiling, the EULA, what may be shared) | The private sessions repository (`KSP_SDK/README.md`) | Not shared; the KSPModdingWiki's Decompiling KSP page says what the community holds |

## History

| When | What |
| --- | --- |
| 2026-12-03 | The API reference: a copy of Squad's last one, linked from the KSPModdingWiki (found reading its private copy; it answers); "gone" corrected; the KSPModdingWiki row points to `modding-guides.md`. |
| 2026-12-03 | The KSPModdingWiki, Unity's Scripting Reference 2019.4, Squad's API documentation gone (404) with the older community notes, the 2011 SDK obsolete, how the probe reads the code; sec. 2's order; sec. 3, what is not here and where to get it (Chris, form `Mac-1203-61b9`: "Yes", on the playing session's recommendation; his licensing rule, style-guide sec. 2 item 6). |
| 2026-12-03 | Upstream's wiki: ours in `wiki/`, upstream's in `wiki-orig/` (Chris: "create a folder wiki-orig that has the original wikis ... The wiki-orig is just for comparing and reviewing. Let's start making changes in the wiki folder itself"). |
| 2026-12-02 | The KSPedia's place: never in a public repository; the sessions repository keeps it, being private (Chris's decision; before, "never commit it"). |
| 2026-12-02 | The KSPedia readable: exported to Markdown with `kspedia_export.py` (Chris: "Can you create a Wiki in the ksp-ai-bridge-sessions with these KSPedia documents ... so I can read with Obsidian?"). |
| 2026-12-02 | Written (Chris: "I want to link the Wiki to the review documents and maybe a place to look up things for the development", with the KSP wiki's address; "Do you have access to the in game documents? Maybe they are in the install?"). The probe kept in the repository. |
