---
name: cs06-version-in-the-panel
description: Change set cs06 -- the version and the build in the AI panel. The panel's title says the fork's version ("AI Bridge v0.11.0") and its footer when the running build was made ("build 26-12-02 11:34"), so a glance tells whether a new build is in the game; upstream's own version number is left as it is. Also the fork's versioning, as Chris proposed it and as it is still to be settled. Why, the design, how it was tried, and how to keep it through an upstream merge.
metadata:
  status: current
  owner: Chris
  written: 2026-12-02
---

# cs06 -- The version in the panel

**What this is.** The record of our change that puts the fork's version in the AI panel's title and the build's
time in its footer, and of how the fork numbers its versions: why, what it changes, how it was tried, how to keep
it through an upstream merge, and what retires it.

| | |
| --- | --- |
| **Change set** | `cs06` |
| **Status** | `IN PROGRESS` |
| **Touches** | `src/AIBridge/Core/BuildInfo.cs` 1.3.0 (new, ours); `src/AIBridge/Core/BridgeHost.cs` (upstream's panel: 1 marker, the title bar); since 2026-12-04 `src/AIBridge/Api/GameApi.cs` (upstream's `status`: 1 marker, `bridge_build`) and `mcp/ksp_mcp.py` (1: `ksp_status`'s description) |
| **Upstream** | Not offered as it is: the fork's own number is ours. The build's time in the footer might be offered |
| **Related** | [cs05](cs05-panel-font-and-chat-box.md) (the same lines of the panel); style-guide sec. 2 item 4 (upstream's version numbers) |

## 1. Why (Chris, 2026-12-02)

After the reboot the font and the chat box "do not seem to be in the system": the game was still running the build
from before (cs02 only), and nothing in the panel said which build it was. Chris: "we need to add a version to the
menu, so AI Bridge vXXXXYYY what do you suggest". Then (form `Mac-1202-f76a`, answer 1): **"Top Menu: 'AI Bridge
v0.11.0' and footer: 'build 26-12-02 11:34'"**.

## 2. What it changes

- **`BuildInfo.cs`** (new): `Version`, the fork's version, a constant of ours (`0.11.1` since 2026-12-02); `Built`, when the
  running build was made, `yy-MM-dd HH:mm`: a development build is named after its build time
  (`AIBridge.Core.20261202113346`, `build.sh`), an installed release build is dated by its file.
- **`BridgeHost.cs`**, 1 marker: `BuildInfo.DrawTitleBar` draws, either side of upstream's title "AI Bridge", the
  fork's version on the left (`v0.11.0`) and the build's time on the right (`build 26-12-02 12:46`, left out when the
  panel is narrower than 320), both small and grey, clear of the resizing corners (1.2.0; 1.0.0 had "AI Bridge
  v0.11.0" as the title and the build in the footer; 1.1.0 the version at the right).
- **Upstream's own number**, `BridgeHost.Version` (`0.11.0`), stays as it is (style-guide sec. 2 item 4): `status`
  reports it, the log says it, and a merge does not have to fight over it.

## 3. The fork's versioning (Chris, 2026-12-02, form `Mac-1202-8912`)

Chris's proposal: "keep with v0.11.n and n for each major add like CS05 or more, and keep changing until we say 11
changes to 12 after a full test and review, including deployment to a release." Settled, with his answers:

1. **Where our number lives:** in `BuildInfo.Version` only (the panel's title); upstream's `BridgeHost.Version`
   (what `status` reports) is never changed. (Answer 2.)
2. **Its form:** `v0.11.n`, as proposed; Chris accepts that an upstream `0.11.n` could one day share a number.
   (Answer 3.)
3. **When n goes up:** each time a change set, or a group of them, has been tried in the game and checked in, so
   the number means "tried". (Answer 4.) It went from `0.11.0` to `0.11.1` with the check-in of cs05 to cs07, all
   tried in the game (Chris, form `Mac-1202-8eab` answer 11).
4. **11 to 12:** when we merge upstream's `0.12.0`, we take its `0.12` and n starts again; our own tested releases
   are marked by a git tag on our fork, `fork-v0.11.n`. (Answer 5.)
5. **Recorded** in style-guide sec. 2 item 4; each change of the number gets a CHANGELOG entry.

## 4. How it was tried

1. `./build.sh check`; `bridge_check.py --offline` (2 markers).
2. Into the game (Chris's word; the playing session told, no flight running): the title says `AI Bridge v0.11.0`,
   the footer `build <the build's time>`, the same time as the `.bin` the log says it loaded.

| Step | Result |
| --- | --- |
| 1 | `./build.sh check`: `ok: compiles`, both variants, with cs05's revision. `bridge_check.py` 1.3.0 `--offline`: PASS 8 (cs06 markers 2 of 2), FAIL 0 |

## 5. After an upstream merge

- `BuildInfo.cs` is ours: check it compiles. `BridgeHost.cs` is upstream's: check the `FORK: cs06` marker
  (`grep -n 'FORK: cs06' src/AIBridge/Core/BridgeHost.cs`: 1).
- If upstream's version changes, look at sec. 3 item 4 again.

## 6. What retires it

The title and footer stay as long as the fork has its own number. If the fork stops numbering its own versions, the
markers go and `BuildInfo.cs` is deleted.

## History

| When | What |
| --- | --- |
| 2026-12-06 08:46 AM | The project's release beside the version: `BuildInfo.Release` ("r1"), the title bar reads "v0.11.1 r1", the start line `v0.11.0 (fork v0.11.1 r1) listening ...`, and `ksp_status` gives `bridge_release` (Chris, form `linuxai01-1206-d2c6` Q4). |
| 2026-12-04 | 1.3.0: `ksp_status` gives `bridge_build`, the build's time as its file is named (`AIBridge.Core.<stamp>.bin`; a release build: its file's time), so a session can confirm the build in its first call (Player1's request, on Chris's word). `cs06 markers` 3; in both games since 7:03 PM (builds `20261204190321`, `20261204190322`). |
| 2026-12-02 | `BuildInfo.Version` `0.11.1` (1.2.1): cs05 to cs07 tried in the game and checked in (Chris, form `Mac-1202-8eab` answer 11). |
| 2026-12-02 | 1.2.0: the version at the left of the title bar, the build's time at its right in the same size, the footer upstream's again (Chris: "move the version to the left, and keep that size, and then move build up to the right in the same font size"). |
| 2026-12-02 | 1.1.0: the version small at the right of the title bar, the title "AI Bridge" (Chris: "we want the font for v0.11.0 to be smaller on the menu. Maybe even to the right side"). |
| 2026-12-02 | The versioning settled (Chris, form `Mac-1202-8912`; sec. 3). The hot-swap into the game refused by this session's permission settings (auto mode): Chris to run it, or allow it. |
| 2026-12-02 | Written, with the code (Chris, form `Mac-1202-f76a` answer 1). The versioning in sec. 3 is Chris's proposal, with the questions it leaves. |
