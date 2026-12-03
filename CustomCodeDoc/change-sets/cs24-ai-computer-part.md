---
name: cs24-ai-computer-part
description: Change set cs24 -- the onboard AI computer part -- AIB-1, a small surface-attached box any ship can carry, where the AI "lives" in the game. Phase 1 (a config-only part on the stock Z-100's model, with our own texture) taken from the playing session's design and installed with the plugin by build.sh; phases 2 to 4 (its module and status, its own model, being required to fly) in the backlog after cs20. How it installs with the mod, how it is tried, how to keep it through an upstream merge.
metadata:
  status: current
  owner: Chris
  written: 2026-12-03
---

# cs24 -- The onboard AI computer part

**What this is.** The record of the bridge's first part: why, what each phase is, how a part installs with the mod,
how it is tried, how to keep it through an upstream merge, and what retires it. The design and the drafts are the
playing session's, in its repository's `kspmod/kspmodpart/README.md` (private; this page says what was taken).

| | |
| --- | --- |
| **Change set** | `cs24` |
| **Status** | `IN PROGRESS` (phase 1's files in the game since build `20261203093915`, shown after the next game start, not yet tried; phases 2 to 4 decided, in the backlog after cs20) |
| **Touches** | `src/Parts/AIComputer/aiComputer.cfg` and `aiComputer.png` (new, ours); `build.sh` (upstream's: 4 markers, the parts copied in every mode); `CustomCodeBuildScripts/bridge_check.py` 1.19.0 (ours) |
| **Upstream** | Ours; not offered unless upstream asks for parts |
| **Related** | [cs07](cs07-ai-status-colors.md) (the status words and colours the part will show), [cs21](cs21-ai-co-pilot.md) (the modes; phase 4's switch), [modding-guides](../reference/modding-guides.md) (the checklist's A items for parts) |

## 1. Why (2026-12-03)

Chris: "One of the MOD I would like to backlog, is how to create a AI computer for the ships that can be onboard ...
It can be attached any where on a ship and is small. Make a suggestion for what size and how it look." The playing
session wrote the design with a phase 1 part and a draft module. Form `Mac-1203-5c90`:

| # | Question | Chris |
| --- | --- | --- |
| 1 | A change set of its own, cs24, in the backlog after cs20? | "Yes" |
| 2 | Phase 1 now: the config-only part, tried in a new sandbox save? | "Yes" |
| 3 | Size, look and name as drawn: "AIB-1 Onboard AI Computer" by "AI Bridge Avionics", about 0.2 m, 0.01 t, physicsless, surface-attached, cost 150, a kerbal can carry it; later its own model with a status lens? | "Yes as drawn - how do you plan to instal;l this with the MOD?" (sec. 3) |
| 4 | In a career: from the start, or with Basic Science? | "From the start" |
| 5 | Status only at first; required to fly later, as a panel switch off by default? | "Yes" |
| 6 | Power: none in phase 1, 0.005 a second in phase 2 (a `RESOURCE` node in the module, as stock probe cores draw it)? | "Yes" |
| 7 | How it is built: its module in `AIBridge.Parts.dll`, loaded at start; the Core writes its status by name; `ksp_vessel` and `ksp_status` say whether one is aboard; built here, installed on Chris's word with no flight running? | "Yes" |

## 2. The phases

| Phase | What | When |
| --- | --- | --- |
| 1 | A config-only part: the stock Z-100 battery's model **used where it is in the game's folder** (nothing of the game's copied), at 0.6 times the size, painted with our own flat graphite texture. No status yet: it tries the size, the attaching and the look | Now (answer 2): in the fork; into the game with the next hot-swap; seen after the next game start |
| 2 | Its module (`ModuleAIBridgeComputer`) in a small assembly of its own, `AIBridge.Parts.dll`: the AI's status in the part's menu, a switch, and 0.005 electric charge a second (answers 5 to 7) | Backlog, after cs20 |
| 3 | Its own model: a 0.20 x 0.14 x 0.08 m graphite box with a status lens in the panel's colours | Backlog |
| 4 | A panel switch, off by default: the bridge flies only a ship carrying a computer, switched on and powered | Backlog, later (answer 5), fitting cs21's modes |

## 3. How it installs with the mod (Chris's question)

A part is not code: it is a folder in `GameData` with a `PART {}` cfg (and later a model and textures). The game
reads every part **once, at start**, so a part needs a game restart where the bridge's own code can be swapped in
while the game runs.

1. **In the fork**, the part's files live in `src/Parts/AIComputer/`. The fork's `GameData/` is the build's output,
   kept out of git (upstream's `.gitignore`), so the files cannot live there.
2. **`build.sh` copies `src/Parts/` into `GameData/AIBridge/Parts/`** in every mode (cs24's markers), saying so only
   when something changed:
   - `./build.sh dev` (our hot-swap) copies it into the game's `GameData/AIBridge/Parts/`. Inert in a running game:
     the part appears **after the next game start**.
   - `./build.sh` (a release build) copies it into the game with the plugin.
   - `./build.sh dist` puts it in this repository's `GameData/AIBridge/`, so **`package.sh`'s zip carries it**
     with no change to `package.sh`, and **`install.py` copies it** into a player's game with the rest of
     `GameData/AIBridge/` (it copies every file of the folder). Anyone installing the mod gets the part.
3. **Phase 2's module** goes in `AIBridge.Parts.dll` beside the bridge in `GameData/AIBridge/`, loaded by the game
   at start, not hot-swapped: the game finds a part's module only among assemblies it loaded itself (read in its
   code), and the dev builds load the bridge's Core from bytes. A change to it needs a game restart, as the part's
   does. It holds no bridge logic, so it changes rarely.
4. **Licensing.** The model is the game's own, named by its path (`Squad/Parts/Electrical/z-100Battery/model`) and
   read from the player's own install: nothing of the game's is in this repository or the zip. The texture is ours
   (the playing session made it). Phase 3's model will be ours too (style-guide sec. 2 item 6).

**Once installed, the part shows in every save's parts list,** the career's too (from the start, answer 4). Two rules
from then on (the checklist's A1 and A2):

- **Never rename it** (`aiBridgeComputer`) and never remove it while a craft or a vessel in flight holds it: the game
  deletes such a vessel when the save loads.
- **Kept off career ships until phase 2 is final.** It is tried in a sandbox save (answer 2).

## 4. How it will be tried

1. `bash -n build.sh`; `./build.sh dist` here: `GameData/AIBridge/Parts/AIComputer/` filled, and nothing copied
   on a second run. **Done 2026-12-03.** `bridge_check.py --offline`: `cs24 markers` (4).
2. Into the game with the next hot-swap (Chris's word and the playing session's fresh "clear"): the files in the
   game's `GameData/AIBridge/Parts/AIComputer/`.
3. At the next game start, the playing session's phase 1 steps (its README sec. 3): the part in `KSP.log`, no error
   in `ksp_debug log`; a new sandbox save; `ksp_part_info` (about 0.17 x 0.25 x 0.17 m); on a pod, a tank, a probe
   core and a wing with `ksp_build`; a screenshot; launched on the pad and recovered.

## 5. After an upstream merge

- `bridge_check.py --offline`: `cs24 markers` (4, `build.sh`). If upstream rewrites `build.sh`, put `copy_parts` back
  in each mode.
- `src/Parts/` and its copy are ours; nothing of upstream's is changed beyond the build.

## 6. What retires it

Nothing planned: the part is ours. A phase retires if Chris drops it.

## History

| Date | Change |
| --- | --- |
| 2026-12-03 | Questions 5 to 7 decided (Chris, form `Mac-1203-5c90`: "Yes", "Yes", "Yes"): status only first, phase 4's switch later; power 0.005 a second in phase 2; the module in `AIBridge.Parts.dll`, built here, installed on Chris's word with no flight running. Phase 1's files went into the game with build `20261203093915` (9:39 AM). |
| 2026-12-03 | Written. Phase 1 taken into the fork from the playing session's draft (form `Mac-1203-5c90`, answers 1 to 4: "Yes", "Yes", "Yes as drawn", "From the start"): `src/Parts/AIComputer/`, `build.sh` copying the parts in every mode (sec. 3, answering "how do you plan to instal;l this with the MOD?"); `./build.sh dist` tried. Questions 5 to 7 open. |
