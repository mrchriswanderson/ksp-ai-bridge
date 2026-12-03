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
| **The game's code** | Exactly what the game does: which method a button calls, what an event carries, where the cost is taken (cs09: hiring), what is public | The read-only probe, [`CustomCodeBuildScripts/ksp-probe/`](../../CustomCodeBuildScripts/ksp-probe/Program.cs): `type:`, `il:`, `grep:`, `uses:` on `$KSP_DIR/KSP.app/Contents/Resources/Data/Managed/Assembly-CSharp.dll`. Then `./build.sh check` confirms the names |
| **The game's own files** (plain text, in the install) | The numbers and rules the game loads | `$KSP_DIR/GameData/Squad/`: `Strategies/Strategies.cfg` (the Administration building's strategies: costs, durations, reputation range), `Experience/Traits.cfg` (what each crew role does by level), `Resources/TechTree.cfg`, `Resources/ScienceDefs.cfg`, `Contracts/`, `Localization/dictionary.cfg` (all the game's words, the KSPedia's page titles among them) |
| **The KSPedia** (in the game) | The game's own explanations, with pictures | In the game: the KSPedia button. On this Mac, as Markdown: [`kspedia_export.py`](../../CustomCodeBuildScripts/kspedia_export.py) writes it into `../ksp-ai-bridge-sessions/kspedia/` (182 pages, `Home.md` first; open that folder in Obsidian), from `$KSP_DIR/GameData/Squad/KSPedia/*.ksp` (194 compressed Unity bundles). Squad's text and pictures: read it there, quote little, **never in a public repository** (the sessions repository keeps the folder because it is private: Chris's decision, 2026-12-02) |
| **The KSP wiki** (community) | Mechanics explained, history, figures, parts: a place to start | [wiki.kerbalspaceprogram.com](https://wiki.kerbalspaceprogram.com/wiki/Main_Page). Written by players over many versions: check what matters against the game's files or code before building on it |
| **Upstream's wiki** | What the bridge does and how it was tried | Our copy, [`wiki/`](../../wiki/Home.md) (`wiki_sync.py`) |

## 2. When they disagree

The code, then the game's files, then the KSPedia, then the KSP wiki. Write down in the change set which one a fact
came from (cs09 sec. 2.4 is an example).

## History

| When | What |
| --- | --- |
| 2026-12-02 | The KSPedia's place: never in a public repository; the sessions repository keeps it, being private (Chris's decision; before, "never commit it"). |
| 2026-12-02 | The KSPedia readable: exported to Markdown with `kspedia_export.py` (Chris: "Can you create a Wiki in the ksp-ai-bridge-sessions with these KSPedia documents ... so I can read with Obsidian?"). |
| 2026-12-02 | Written (Chris: "I want to link the Wiki to the review documents and maybe a place to look up things for the development", with the KSP wiki's address; "Do you have access to the in game documents? Maybe they are in the install?"). The probe kept in the repository. |
