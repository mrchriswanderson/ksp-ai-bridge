---
name: game-journal
description: The index of CustomCodeGame/, the journal of the KSP games played through the bridge on Chris's Mac -- for each save, where the game stands, what changed in the space program and every flight flown, plus the lessons learned across all saves. Open it before playing, so a new session picks a game up where the last one stopped.
metadata:
  status: current
  owner: Chris
  written: 2026-12-01
---

# CustomCodeGame -- the game journal

**What this is.** The record of the games Claude plays for Chris through KSP AI Bridge: one folder per save with
where the game stands now, a change log of the space program and a log of every flight, and one file of lessons
learned that applies to every save. It lets a new session (or a lost one) carry on a game without guessing.

**What this is not.** The work on the fork's code has its own resume and change log in
[`CustomCodeDoc/`](../CustomCodeDoc/README.md). Bugs found in the bridge while playing are findings for upstream and go
in [`upstream-tracking.md`](../CustomCodeDoc/upstream-tracking.md); the lesson here links to them. This folder holds no
save files: the saves are in the game folder (`.../Kerbal Space Program/saves/<save>/`) and this does not back them
up.

> **This folder is in git and goes to the public fork when pushed** (Chris, 2026-12-01). Write nothing private here:
> no tokens from `bridge.json`, no personal details.

## 1. The saves

| Save | Mode | Folder | Started | Status |
| --- | --- | --- | --- | --- |
| `default` | Career, Normal preset, KSP 1.12.5 with both expansions | [`default/`](default/game-resume.md) | 2026-12-01 | Active: 6 flights (2 crashed and were reverted), 3 contracts completed |

## 2. How to use it (for agents)

**Before playing:**

1. `ksp_status`: which save is loaded, the scene, funds, science and reputation.
2. Read [`flight-rules.md`](flight-rules.md) (the rules for designing, planning and flying, parachutes first) and
   [`lessons-learned.md`](lessons-learned.md), then that save's `game-resume.md`. If it disagrees with the game,
   **the game wins**: say so and fix the note.
3. The bridge's own rules apply: ask before experimenting in a career save, quicksave before a risky step, and talk
   to the player in the panel while working (its MCP server's instructions).

**After every flight** (recovered, lost or left in flight), before the next request:

1. **`flight-log.md`**: a new entry at the top. What was asked and by whom, the craft, crew, timeline with numbers,
   science, rewards, what went wrong.
2. **`CHANGELOG.md`**: an entry for whatever changed in the space program: tech researched, buildings upgraded, a
   craft designed or changed, contracts accepted or completed, crew hired or lost.
3. **`game-resume.md`**: overwrite it with where the game stands now, and the one next action.
4. **`lessons-learned.md`**: anything worth knowing next time. A bug in the bridge also goes in
   `upstream-tracking.md` as a new finding (`F04`, `F05`, ...).

Also after research, building upgrades or contract changes made between flights: steps 2 and 3.

**A new save** gets a folder named after the save, with the three files copied from `default/` and emptied, and a
row in sec. 1.

## 3. Layout

```
CustomCodeGame/
  README.md              this file
  flight-rules.md        the rules: design, flight plan, flying; parachutes first (P1 ...), a plan template
  lessons-learned.md     lessons from all saves, numbered L01, L02, ...
  default/               the career save "default"
    game-resume.md       where the game stands now (one current section, overwritten)
    CHANGELOG.md         changes to the space program, newest first (append-only)
    flight-log.md        one entry per flight, newest first (append-only)
```

## 4. Conventions

As in `CustomCodeDoc/` ([style-guide](../CustomCodeDoc/style-guide.md) sec. 3.1 and sec. 9), and:

- **Two clocks.** Real dates are Los Angeles time (`TZ=America/Los_Angeles date +%F`). Game time is KSP's date and
  universal time as the bridge reports them: `Y1 D01 00:04`, `UT 264`.
- **Flights** are numbered per save, `Flight 1`, `Flight 2`, ..., never reused; a scrubbed or reverted launch keeps
  its number and says so.
- **Lessons** are numbered `L01`, `L02`, ... across all saves, never reused; cite one as `lessons-learned L01`.
- **Units** are the bridge's: metres, m/s, seconds, kN, tonnes, degrees. Altitudes are above sea level unless called
  height.
- **Numbers come from the game** (tool results, the save file), not from memory. Say when a number is an estimate.

## History

| When | What |
| --- | --- |
| 2026-12-02 | `flight-rules.md` in the layout and sec. 2 (Chris: rules "on how to design, implement, and execute on the procedures for best rocket launches"). |
| 2026-12-01 | Written, with the `default` save's resume, change log and Flight 1, and the first lessons (Chris: "Are you able to save resume files and details in a Markdown file for this game? Changelog and history of flights and lessons learned?"; in git, form answer "Repo folder, in git"). |
