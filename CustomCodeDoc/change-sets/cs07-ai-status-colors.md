---
name: cs07-ai-status-colors
description: Change set cs07 -- the AI's status in color. The AI panel's heading and the toolbar button's "AI" letters are green when an AI is connected, grey when it is idle, red when none is connected (orange when the player has paused it, red when the bridge is offline), all from one test of what the AI's server was last seen doing, which the chat's "Got it" lines share. Why, the design, how it was tried, and how to keep it through an upstream merge.
metadata:
  status: current
  owner: Chris
  written: 2026-12-02
---

# cs07 -- The AI's status in color

**What this is.** The record of our change that colors the AI's status in the panel's heading and on the toolbar
button, and makes the heading, the chat's lines and the button agree on whether an AI is connected: why, what it
changes, how it was tried, how to keep it through an upstream merge, and what retires it.

| | |
| --- | --- |
| **Change set** | `cs07` |
| **Status** | `IN PROGRESS` |
| **Touches** | `src/AIBridge/Core/AiStatus.cs` and `PanelStatus.cs` (new, ours); `src/AIBridge/Core/BridgeHost.cs` (upstream's panel: 8 markers); `src/AIBridge/Api/Company.cs` (upstream's: 4 markers) |
| **Upstream** | To offer as a pull request once tried: the heading's "idle" while no AI is there is upstream's too |
| **Related** | [cs05](cs05-panel-font-and-chat-box.md) (the same panel; the review of its words and colors, form `Mac-1202-af08`) |

## 1. Why (Chris, 2026-12-02)

- "We can use color, for the status, and have Green for connected and Red for not connected and Grey for Idle."
- With a screenshot, the playing session not running: **"Why is it saying idle when the AI is not connected?"** The
  heading said a grey "idle" while the chat's own line under it said "Got it, but no AI is connected just now".
- "Let also have the Icon in the upper right match the color of the status, so Red 'AI' letter when not connected."
  "Green when connected."

**The cause.** Upstream has two tests of "connected" that do not agree:

- the heading: any command in the last 15 s, else "idle", whether an AI was there a minute ago or never;
- the chat's "Got it" lines (`Company.Asked`): the AI's server seen in the last 30 s.

Any command at all counted for the heading, a `tools/rpc` check of ours too.

## 2. What it changes

- **`AiStatus.cs`** (new) holds the one test, from what `Api.Company` has seen of the AI's server: its commands'
  work, its asking after the player's words. A `tools/rpc` check is not seen there.

  | Status | Words in the heading | Color | When |
  | --- | --- | --- | --- |
  | Connected | AI Connected | green `#60ff80` | one of the AI's commands is running, it is listening for the player, or it was seen in the last 30 s |
  | Idle | AI idle | grey `#a0a0a0` | seen in the last 5 minutes, not in the last 30 s |
  | Not connected | No AI connected | red `#ff6060` | not seen for 5 minutes, or never since the game started |
  | Paused | AI paused by you | orange `#ffb040` | the player pressed Pause AI (upstream's) |
  | Offline | OFFLINE | red `#ff6060` | the bridge could not start (upstream's) |

- **`BridgeHost.cs`**, 3 markers:
  - the heading takes `AiStatus` (upstream: the 15 s test);
  - `Update` colors the toolbar button's letters, whether the panel is shown or not, only when the status changes;
  - the orange line under the box says "the AI is idle just now: it will see this with its next command" when idle.
- **`Company.cs`**, 2 markers:
  - `SeenAgo` and `Busy`, for `AiStatus`;
  - the "Got it" line for an AI seen in the last 5 minutes: "Got it: the AI is idle just now. It will see this with
    its next command." (upstream: "no AI is connected just now" after 30 s).
- **The toolbar button's picture** is upstream's own (`LauncherIcon`): only its drawn pixels are recolored.

## 3. How it was tried

1. `./build.sh check`; `bridge_check.py --offline` (cs07: 5 markers).
2. Into the game (the playing session's "clear"; no flight running): with no AI connected the heading says "No AI
   connected" in red and the toolbar's "AI" is red; the playing session's first command turns both green; 30 s
   after it the heading and the letters go grey ("AI idle"); 5 minutes after, red.

| Step | Result |
| --- | --- |
| 1 | `./build.sh check`: `ok: compiles`. `bridge_check.py` 1.4.0 `--offline`: PASS 9 (cs07 markers 5 of 5), FAIL 0 |
| 2 | Build `20261202131645` hot-swapped (the playing session's "clear"; main menu, no save), loaded, no exception. Heading "No AI connected" in red, the toolbar's "AI" red, the toggle's words level with its mark, "Port 5770" left and the count right (screenshot) |
| 3 | The playing session's one `ksp_status`: at once the heading "AI connected" and the toolbar's "AI" green; 35 s after, "AI idle" and the letters grey (screenshots). The red after 5 minutes not waited for |

## 4. After an upstream merge

- `AiStatus.cs` is ours: check it compiles.
- `BridgeHost.cs` and `Company.cs` are upstream's: check the `FORK: cs07` markers
  (`grep -c 'FORK: cs07' src/AIBridge/Core/BridgeHost.cs src/AIBridge/Api/Company.cs`: 8 and 4).
- If upstream changes its own test of "connected" (the heading's 15 s, `Company`'s 30 s), use theirs in `AiStatus`
  and keep only the colors.

## 5. What retires it

Upstream coloring its own status and toolbar button, with one test of "connected": then the markers go and
`AiStatus.cs` is deleted.

## History

| When | What |
| --- | --- |
| 2026-12-02 | "AI Connected", the C upper case (`AiStatus.cs` 1.2.2; Chris: "Can you change the working from "AI connected" to "AI Connected" with uppercase "c""). Compiled; not yet in the game. |
| 2026-12-02 | Built (`AiStatus.cs` 1.1.0, `PanelStatus.cs` 1.0.0, BridgeHost 8 markers, Company 4): "Bridge offline"; the middle's words while empty follow the status ("What you say to the AI, and what it does, shows here" while an AI is here); the two "no AI" lines in red; the note under the box left out; in the heading's middle, what the AI is doing ("waiting on the ship · ksp_wait · 12 s", "Thinking…", "Listening for you", "Done: waiting for you"; Chris, form `Mac-1202-ef87` answers 2 and 3c, from Company's own record of the running tools, their names now kept); under the heading, between thin lines, the ship: the autopilot's line, named, and while flying where it is (body, situation, altitude, apoapsis, periapsis) and what it has left (stage, fuel by mass, delta-v) (answer 4: "look at the A, B and C"); minimized, one line of the ship under the status (Chris: "when minimized, is showing the status ... and also one more line there"). The "still here" signal is [cs08](cs08-ai-still-here.md). |
| 2026-12-02 | Chris, form `Mac-1202-8eab`: the colors and times kept (answer 1); next, the "no AI" lines in the middle in red (4), "Bridge offline" for "OFFLINE" (5), the orange note under the box dropped (3); a "still here" signal from the MCP server (2) as its own change set, so that red means no AI session open. |
| 2026-12-02 | Written, with the code (Chris: the colors, "Why is it saying idle when the AI is not connected?", the toolbar icon). |
