---
name: cs16-take-controls-confirm
description: Change set cs16 -- Take controls asks first -- the panel's Take controls button asks "Take the controls from the AI?" with Yes and No on a row of its own, drawn by the panel so the AI cannot answer it, and only Yes takes the controls. Why, what it changes, how it was tried, how to keep it through an upstream merge.
metadata:
  status: current
  owner: Chris
  written: 2026-12-02
---

# cs16 -- Take controls asks first

**What this is.** The record of the Yes / No question before the player takes the controls from the AI. It covers
why, what it changes, how it was tried, how to keep it through an upstream merge, and what retires it.

| | |
| --- | --- |
| **Change set** | `cs16` |
| **Status** | `IN PROGRESS` |
| **Touches** | `src/AIBridge/Core/TakeControls.cs` 1.1.0 (new, ours); `src/AIBridge/Core/BridgeHost.cs` (upstream's: 2 markers, the button and the question's row) |
| **Upstream** | Nothing reported; could be offered once tried |
| **Related** | [cs05](cs05-panel-font-and-chat-box.md) (the button row), [cs15](cs15-realtime-ai.md) (after Take controls, AI Freeze does not freeze the game), [cs17](cs17-flight-recorder-and-stats.md) (the question asked and answered Yes, counted: `TakeControls.cs` 1.1.0) |

## 1. Why (2026-12-02)

Chris: "When someone pushes the Take Control, have a prompt of Yes / Not to confim they want to take control."
Upstream's button let the AI's holds and programs go at once, so one stray click in the middle of a burn ended it.

## 2. What it changes

| Part | What it does |
| --- | --- |
| The button | Take controls (shown while something of the AI's flies the ship, as upstream's) asks instead of taking: `TakeControls.Ask()` |
| The question | A row of its own under the buttons: "Take the controls from the AI?" (orange), **Yes**, **No**. Yes: the controls taken as upstream's button took them (`Autopilot.Disengage("player took the controls")`, the panel's note). No: nothing changes |
| It goes away | Answered; after 15 seconds unanswered; when nothing of the AI's flies the ship any more (its program done, say) |
| Not one of the game's dialogs | Drawn by the panel itself. The game's own dialogs can be pressed by the AI with its `dialogs` / `dialog_click` commands (`DialogApi`), so a game dialog would let the AI answer its own question |
| Drawing | Whether the row is drawn is decided at each Layout event only, so a frame's Layout and Repaint draw the same controls (Unity's immediate-mode GUI) |

### 2.1 Not here: giving the controls back

Chris asked: "Is there a give back to AI Button after a take control?" No: Take controls lets the AI's holds and
programs go but does not pause the AI, so its next flying command takes the ship again, with no word from the
player. A "Give back to AI" button would need Take controls to hold the AI off flying until it is pressed; offered,
for Chris to decide. **Taken up in [cs21](cs21-ai-co-pilot.md)** (the AI as co-pilot, in the backlog): Take controls'
Yes puts the AI in a co-pilot state, where it advises and flies only the jobs the player hands it, until Give back
to AI.

## 3. How it was tried

1. `./build.sh check`.
2. Into the game (a hot-swap, the playing session's fresh "clear"): no exception at the space centre (the button
   shows only in flight).
3. In a flight, with something of the AI's flying the ship: Take controls, then No (still flying); Take controls,
   then waiting 15 s (the row goes); Take controls, then Yes (the controls taken, the note).

| Step | Result |
| --- | --- |
| 1 | `./build.sh check`: `ok: compiles` |
| 2 | 2026-12-02, about 9:45 PM, the space centre (the playing session's fresh "clear", "done" sent): build `20261202214451`, loaded, no error in the game's log |

## 4. After an upstream merge

- `TakeControls.cs` is ours: check it still compiles.
- `grep -c 'FORK: cs16' src/AIBridge/Core/BridgeHost.cs` (2). If upstream reworks the panel's button row, put the
  question's row back under it.

## 5. What retires it

Upstream asking before Take controls in its own way. Then the markers and `TakeControls.cs` go, and the register says
`RETIRED`. Or, once built, [cs21](cs21-ai-co-pilot.md)'s mode selector (in the backlog): the button goes, and its
question lives on inside the selector, asked when the player leaves AI Pilot while the AI flies.

## History

| When | What |
| --- | --- |
| 2026-12-03 | Sec. 5: cs21's mode selector would retire the button and keep the question (Chris: "We could also then remove the take control as the "Co-Pilot" and other option would do that"). |
| 2026-12-03 | Sec. 2.1: the Give back button taken up in cs21, the AI as co-pilot (Chris: "Can we write up a cs for "Take controls" and document a state of the AI ..."). |
| 2026-12-02 | `TakeControls.cs` 1.1.0: `Asked` and `Taken`, counted for the flight recorder ([cs17](cs17-flight-recorder-and-stats.md)). Compiled; not yet in the game. |
| 2026-12-02 | Written, with the code (Chris: "When someone pushes the Take Control, have a prompt of Yes / Not to confim they want to take control"); into the game. |
