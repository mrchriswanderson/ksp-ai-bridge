---
name: cs15-realtime-ai
description: Change set cs15 -- Realtime AI and AI Freeze -- the panel's switch "Realtime AI" beside "AI Update 20s", each game its own. On (green) the game runs on in real time while the AI thinks. Off (AI Freeze, a new game's default) the game's own pause holds the flight between the AI's commands while one of its holds or programs flies the ship, at most a minute. Every such wait in flight logged, frozen or run on. Why, what it changes, the game's paths, how it was tried, how to keep it through an upstream merge. The stats (AI Freeze %, the flight recorder) are cs17.
metadata:
  status: current
  owner: Chris
  written: 2026-12-02
---

# cs15 -- Realtime AI and AI Freeze

**What this is.** The record of the switch "Realtime AI" and of AI Freeze, what the game does with it off. The AI is
slow beside a rocket: between one of its commands ending and the next beginning, the flight runs on.

- **Realtime AI on** (the toggle's mark green): the game runs on in real time and never pauses for the AI.
- **Realtime AI off: AI Freeze**, a new game's default. While one of the AI's holds or programs flies the ship, the
  game's own pause holds the flight in that gap and lets it go when the AI acts.
- **The AI's own say** (sec. 2.7): `ksp_time` pauses the game or slows it down, and `ksp_auto_pause` sets, for its
  flight, whether AI Freeze holds the game, at what rate (a full pause or slow motion) and after what response time.
  With Realtime AI on, both are refused (going on and normal speed always allowed), and so are upstream's `pause` and
  `dev_timescale`.

Each game keeps its own setting. On or off, each such wait in flight is logged. The stats measured from it (AI Freeze
%, a mission's flight time over its real time, and the flight recorder) are [cs17](cs17-flight-recorder-and-stats.md):
this change set changes how the game runs, cs17 records what happened.

| | |
| --- | --- |
| **Change set** | `cs15` |
| **Status** | `IN PROGRESS` |
| **Touches** | `src/AIBridge/Api/RealtimeAi.cs` 1.4.0 (new, ours); `src/AIBridge/Core/SaveData.cs` 1.0.0 (new, ours, shared with cs17: the save's `AIBridge/` folder); `src/AIBridge/Core/BridgeHost.cs` (upstream's: 2 markers, the tick and the switch); `src/AIBridge/Api/Company.cs` (1: the wake); `src/AIBridge/Api/Registry.cs` (1); `src/AIBridge/Api/GameApi.cs` (2: `pause` and `dev_timescale` refused with Realtime AI on); `mcp/ksp_mcp.py` (2: `ksp_time`, `ksp_auto_pause`); `src/AIBridge/Core/AiStatus.cs` 1.2.3 (ours: the heading's note); `src/AIBridge/Core/PanelLook.cs` 1.8.2 (ours: `TogglePair`, two toggles on one row); `CustomCodeBuildScripts/bridge_check.py` 1.17.0 |
| **Upstream** | Nothing reported; could be offered once tried |
| **Related** | [cs17](cs17-flight-recorder-and-stats.md) (AI Freeze % measures this switch's freezes; `RealtimeAi.Recorded` gives it each line), [cs16](cs16-take-controls-confirm.md) (after Take controls nothing freezes), [cs07](cs07-ai-status-colors.md) (the heading's status), [cs05](cs05-panel-font-and-chat-box.md) (the panel's toggle), [cs08](cs08-ai-still-here.md) (an AI there) |

## 1. Why (2026-12-02)

Chris: "Is the MOD mcp able to pause while waiting for it o finish thjbkong also or slow down the flight?" The
bridge had the pieces: a `pause` command (the game's own flight pause, not among the AI's tools), a slow-motion
command in the development build only, and the MCP server telling the game when each of the AI's tools begins and
ends (`chat_work`). Of the two offered (the game paused while the AI thinks, with a switch and a minute's cap; slow
motion), Chris: "For thinking." Then: "Can we put the option turned off next to the Update every 20 seconds and turn
off sobitbis not pausing to wait for AI Thinking" (beside that toggle), and "Let us also log realtime states on the
waiting / pause of the game or now. We will call this aitch Realtime AI" (its name; each wait logged, paused or not).

The meaning, settled later the same evening:

- "The button to allow for AI Freeze. This is off by default, but turned on for the game." The switch is off in a
  new game, and switched on for the game being played (the `default` save).
- "Note that the Realtime AI is turn on so that mean no AI Freeze happens when green." So on means real time; off
  means AI Freeze. Until then the code had it the other way round (on = pause).
- "Wait let us move all the AI Freeze and AI Realtime ion to CS15 and the stats into CS17", "I propose this becuase
  they are different." The switch and the freeze are here; AI Freeze % and the flight recorder are cs17.

## 2. What it changes

### 2.1 `src/AIBridge/Api/RealtimeAi.cs` (new)

| Part | What it does |
| --- | --- |
| On | Real time: the game never pauses for the AI. Gaps are still logged, as "ran on ... (Realtime AI on)" |
| Off: when it freezes | Once the AI's last tool has ended and none has begun for 1.5 s (`Company.Busy` false: no tool running, the AI not listening for the player): the game's own pause (`FlightDriver.SetPause(true, true)`), with a line on the screen, "AI Freeze: paused while the AI thinks (it goes on when the AI acts, at most 60 s; Esc to go on now; Realtime AI on: never)" |
| Only while | The AI not paused by the player; in flight, the scene ready; an AI there (`AiStatus.Present`); **one of the AI's holds or programs flying the ship** (`Autopilot.Engaged`: after the player's Take controls it is not); **no flight plan running** (a plan flies unattended, and its steps time out on the real clock, which goes on while the game is frozen); **no time warp** (the AI has asked for time to pass); **not on the pad** before lift-off (the AI plans there and nothing flies yet: neither frozen nor watched nor logged; `RealtimeAi.cs` 1.2.0, Chris: "during the planning on the lauch pad the AI does not need to pause the system. It is better that it does not so the AI Freeze is not recorded") |
| When it goes on | The AI's next tool begins (`Wake`, from `Company`'s `chat_work`, before the tool's own command arrives; and each frame while it is busy); a minute after the AI's last tool ended (it may have finished and be talking to the player, which the game cannot see; `cap_s` 10 to 300); the player goes on with the game's own Esc menu (then not frozen again until the AI's next tool has come and gone); the conditions above no longer hold; Realtime AI switched on |
| The log | On or off, each gap of the AI's thinking longer than 1.5 s, in flight while something of the AI's flies the ship (a hold, a program or a flight plan): **"AI Freeze: paused while the AI thinks"** (the ship then) and **"AI Freeze: going on after N s: ..."** (the AI acted, with its tool's name; the cap; Esc; switched on; the flight changed), or **"ran on N s while the AI thought (why)"** (Realtime AI on, a flight plan, time warp, ...; the ship before and after, the game time that went by). Also "switched on in the panel: the game runs on in real time while the AI thinks" and "switched off by the realtime_ai command: the game pauses while the AI thinks (AI Freeze)" (who switched it, since 1.1.1), each with the game's name. Each line in the panel's middle (the freeze lines as they are, the rest after "Realtime AI: "), in the game's own `KSP/saves/<save>/AIBridge/realtime_ai.log` (local time, the game's UT, the ship; past 1 MB it becomes `realtime_ai.log.old`; with no game loaded, the bridge's `PluginData/`), in `realtime_ai`'s reply (the last 30), and to `Recorded` (cs17's events) |
| Each game its own | Kept in the save's folder, `KSP/saves/<save>/AIBridge/realtime_ai.txt` (`SaveData`; "on" or "off" and the cap), read again when another game is loaded; **off (AI Freeze) in a game with none** (Chris: "This is off by default, but turned on for the game") |
| The command | `realtime_ai` {on, cap_s}; asked with nothing it only reads (allowed while the AI is paused). Its reply: `on`, `means` ("real time: the game never pauses for the AI" or "AI Freeze: the game pauses while the AI thinks"), `cap_s`, `game` (the save), `state` ("paused for the AI" or "running"), `held_s`, `log_file`, `recent` |
| Default | Off (AI Freeze); cap 60 s |

### 2.2 The panel

The bottom row, under the chat box (`PanelLook.TogglePair`; upstream: one toggle, the whole row):

```
 [x] AI Update 20s                  [ ] Realtime AI
```

- **"AI Update 20s"** is upstream's "Update every 20 seconds" (the AI told to say what it is doing), renamed (Chris:
  "Can you change "20 seconds" to "20 s"", "Also change to "AI Update Every 20s"", "Note change to "AI Update 20s"").
  Clicked, a note in the panel's middle, as Realtime AI has (Chris: "Also display a message when the "AI Update 20s"
  button is clicked just like the "Realtime AI" button"): "AI Update 20s: switched on (the AI says what it is doing
  about every 20 s)" or "AI Update 20s: switched off (no reminders to the AI to say what it is doing)".
- **"Realtime AI"**: the game's own toggle, its mark green when on. Clicked: "Realtime AI: switched on: the game runs
  on in real time while the AI thinks, for the game 'default'" (or "switched off: ... (AI Freeze)").
- **The heading**, while frozen, after the status (`AiStatus.cs` 1.2.1): "- AI Freeze: game paused while the AI
  thinks, N s".
- **The tooltip** (`RealtimeAi.Tip`) over the toggle: shown since cs05's `PanelLook.DrawTooltip` (1.8.2). Until then
  the panel drew no tooltips at all.

### 2.3 Upstream's files

- **`BridgeHost.cs`** (2): `Api.RealtimeAi.Tick()` each frame, after `Company.Update()`; and the bottom row, "AI Update
  20s" and "Realtime AI" (`PanelLook.TogglePair`), with each one's note when clicked.
- **`Company.cs`** (1): `RealtimeAi.Wake(tool)` when one of the AI's tools begins (`Work`).
- **`Registry.cs`** (1): `RealtimeAi.Register(host);`.
- **`GameApi.cs`** (2): `pause` {on: true} and `dev_timescale` below 1 call `RealtimeAi.RefuseWhileOn` first, so
  `ksp_raw` and `tools/rpc` are refused too with Realtime AI on.
- **`mcp/ksp_mcp.py`** (2): the tools `ksp_time` (`time_control`) and `ksp_auto_pause` (`auto_pause`).

### 2.4 The game's own paths (read from `Assembly-CSharp.dll`, KSP 1.12.5)

| What | The game's code |
| --- | --- |
| The pause | `FlightDriver.SetPause(bool, bool)`: `onGamePause`, `Time.timeScale` 0, the control lock "gamePause" (the game's controls, not the bridge's panel); on going on, `onGameUnpause`, `TimeWarp.SetRate(CurrentRateIndex, ...)` (the warp's rate as it was), the lock removed. `FlightDriver.Pause`. So going on sets the speed back to 1 at 1x: slow motion must be put back after every pause |
| The game's speed | `Time.timeScale` is set by `FlightDriver` (start, pause, end), `TimeWarp.updateRate` (1 on rails at 1x, the rate in physics warp; also `fixedDeltaTime`), and the game's debug slow motion (`TimeScale.Update`, a hotkey). `TimeWarp.FixedUpdate` calls `updateRate` only while the rate is changing (`Planetarium.TimeScale` not yet the target), so at 1x a speed set by the bridge stays until a warp or a pause |
| The AI's tools | The MCP server's `work_mark` sends `chat_work` {begins} before and after each tool but its talking ones (`ksp_chat`, `ksp_message`, `ksp_voice`, ...); `Company.Busy` |
| The save's folder | `HighLogic.SaveFolder`, `KSPUtil.ApplicationRootPath + "saves/"`. Quicksaves, quickloads and reverts never touch other files there; deleting the game in the Load Game dialog deletes the folder (`LoadGameDialog.ConfirmDeleteGame`); the Load Game list ignores it |

### 2.5 Telling the AI, and no pause or slow motion with Realtime AI on (the refusal built; the rest planned)

Chris: "What does the agent's instructions say now? If we want to change that then we need to send instruction to the
AI when the button is turned off and turned on. If the button is turned on and the AI Tries to slow down time or pause
you do not allow and let the AI mcp conenction know this is not supported in AI Realtime." Then: "Add this to the CS15
feature documnent."

**What the AI is told today.** The MCP server's instructions (`INSTRUCTIONS`, `mcp/ksp_mcp.py`) are sent once, when the
AI's session connects. They say nothing of Realtime AI, AI Freeze, or the game pausing while the AI thinks; only that
"The player ... has a panel with "Pause AI" and "Take controls"". Nothing tells the AI when the switch changes. And
nothing stops the AI from pausing or slowing the game itself: `pause` {on} (the game's flight pause) and
`dev_timescale` {scale} (the development build only) are bridge commands any AI can call through `ksp_raw`.

**The plan.**

| Part | What it does |
| --- | --- |
| A standing line in the instructions | Under "How to work", beside the "Pause AI" line: "The player's panel has a switch, Realtime AI. On, the game runs on in real time while you think: you may speed time up (ksp_warp), but pausing or slowing it is refused. Off (AI Freeze), the game pauses by itself while you think between commands, with one of your holds or programs flying the ship, and goes on when your next command begins: do not pause it yourself. A tool result tells you when the player changes it." The instructions cannot follow the switch, so they only say what it is |
| Told when it changes | Each time the switch changes (the panel's toggle, or `realtime_ai` {on}), `RealtimeAi` keeps a notice, given once on the AI's next tool result, as the player's messages are (`chat_next`'s reply, read by the MCP server after every tool): "REALTIME AI SWITCHED ON by the player: the game now runs on in real time while you think. Time warp (speeding time up) is allowed; pausing or slowing it is refused." or "REALTIME AI SWITCHED OFF by the player (AI Freeze): the game now pauses by itself while you think between commands, while one of your holds or programs flies the ship, and goes on when your next command begins. Do not pause it yourself." |
| Told when it connects | On the first tool result of each AI session, the switch's state in the same words ("REALTIME AI IS ON ..." or "... OFF (AI Freeze) ..."), so an AI joining mid-game knows without a change |
| Refused while on | With Realtime AI on, in flight: `pause` {on: true} and `dev_timescale` with a scale below 1 are refused, by the bridge itself (so every way in is covered: `ksp_raw`, `tools/rpc`): "Not supported with Realtime AI on: the game runs in real time while the AI thinks, and the AI may not pause or slow it. The player can switch Realtime AI off in the panel (AI Freeze): the game then pauses by itself while you think." **Speeding time up stays allowed** (Chris: "Note that AI can speed up time in "AI Realtime""): time warp (`ksp_warp`, a flight plan's `warp` step, `set_time`) and a `dev_timescale` of 1 or more; so does going on (`pause` {on: false}). The player's own Esc pause is the game's, untouched. Each refusal logged ("refused: pause, Realtime AI on") and given to cs17's events |
| Where | `RealtimeAi.cs` (the notice kept and taken; `RefuseWhileOn(what)`); `GameApi.cs` (upstream's: 2 markers, `pause` and `dev_timescale`); `ChatApi.cs` (1: `realtime_ai` added to `chat_next`'s reply); `mcp/ksp_mcp.py` (2: the instructions' line, since moved into `ksp_time`'s description by cs23's F20; the notice put on the tool result, beside `PLAYER_SAID` and `SAY_NOW`) |

**Questions for Chris.**

| # | Question | Recommended |
| --- | --- | --- |
| 1 | With Realtime AI off (AI Freeze), may the AI still pause the game itself? | **Yes**, answered by Chris's ask for `ksp_time` (sec. 2.7): pausing and slowing allowed with AI Freeze, refused with Realtime AI on |
| 2 | Also the state on the first tool result of each AI session? | Yes (open) |
| 3 | Refused in flight only, or anywhere? | **Built**: `ksp_time` and `auto_pause` act in flight only; the refusal comes first, wherever asked (`pause` works only in flight anyway; `dev_timescale` is the development build's) |

**Built** (2026-12-02 and 03; Chris: "Can we add a pause and slow down outside of the ksp_raw for the AI mcp and error if
AI Realtime is on letting the AI know it can not pause or slow down"): the "Refused while on" row, in `RealtimeAi.RefuseWhileOn`,
with the new tools of sec. 2.7. Still planned: the instructions' line, the notice when the switch changes, and the
state when the AI connects.

### 2.7 The AI's own pause, slow motion and auto pause (built)

| Tool (bridge command) | What it does |
| --- | --- |
| `ksp_time` (`time_control`) | `pause` true: the game's own pause, until the AI asks `pause` false or the player presses Esc (commands that wait for game time do not progress meanwhile); a line on the screen. `speed` 0.1 to 1: slow motion (`Time.timeScale`); above 1 refused ("use ksp_warp"). Slow motion is put back each frame after a pause ends, and ends with a time warp, Realtime AI switched on, or the flight's end. With nothing: paused and by whom (AI Freeze, the AI, the player or the game), the speed, the switch. In flight only |
| `ksp_auto_pause` (`auto_pause`) | The AI's say over AI Freeze, **until the flight ends** (Chris: "Until the flight ends"; a scene load: leaving flight, a revert, a quickload): `on` (whether the game is held while the AI thinks), `rate` (Chris: "Speed while it thinks": 0, a full pause, the default; 0.1 to 1, slow motion instead, never faster than the AI's own; 1, no hold), `response_s` (Chris: "the auto pause can also set a response time, so from 0.5s to 15s before the rate kicks in": 0.5 to 15 s after the AI's last command, 1.5 by default). The cap (a minute) and the other rules stay: only while one of its holds or programs flies the ship, not during a flight plan or warp, on the pad, or after Take controls. With nothing: how it is set, and what it means in words |
| With Realtime AI on | `pause` true, `speed` below 1, and `auto_pause` with anything but `on` false (or `rate` 1) are refused, logged ("refused: pause (Realtime AI on)") and the AI told: "Not supported while Realtime AI is on: the game runs in real time while you think, so you cannot pause it or slow it down. Speeding time up (ksp_warp) is allowed. The player can switch Realtime AI off in the AI Bridge panel (AI Freeze): ...". Switching Realtime AI on ends the AI's own pause and slow motion |
| The record | Each change in the panel's middle, `realtime_ai.log` and the flight recorder's events ("AI paused the game", "AI slow motion 0.5x: the AI asked", "AI's auto pause on: slowed to 0.25x 5 s after its last command"). A slow hold's heading: "AI Freeze: game slowed to 0.25x while the AI thinks". In cs17's stats the AI's own pause counts as frozen for the AI (`paused_ai`), slow motion as `slowed` |

Today's AI Freeze, unchanged as the default: 1.5 s after the AI's last command, a full pause at once (no slow stage
first); `auto_pause` lets the AI change the rate and the response time for its flight.

### 2.8 The rules of AI Freeze, in full

Chris, 2026-12-03: "I think you said the setting is the AI's last command ends and no new one starts within 1.5 s, the
bridge pauses the game. Is that true? If so that can be the default, as long as the Realtime AI is not turned on." Then:
"That works for now. We might want to document this well." As built (`RealtimeAi.cs` 1.4.0: `Tick`, `WhyNot`,
`Flying`, `Hold`, `Release`):

**The default.** With Realtime AI off, when the AI's last command has ended and no new one has begun for **1.5 s**, the
game is **fully paused** (the game's own pause, as Esc), until the AI's next command begins. One step: no slow stage
first.

**A command** is any of the AI's tools except its talking ones (`ksp_chat`, `ksp_message`, `ksp_voice`, ...): the MCP
server marks each one's start and end (`chat_work`, `Company.Busy`). So the AI talking to the player does not end a
hold.

**The game is held only when all of these hold** (each one a reason logged when it is not):

| # | Rule | Set by | Logged as, when it does not hold |
| --- | --- | --- | --- |
| 1 | Realtime AI is off | The player: the panel's switch, each game its own (kept in the save's folder) | "Realtime AI on" |
| 2 | The AI's auto pause is on for this flight (`rate` below 1) | The AI: `ksp_auto_pause` (on by default) | "the AI turned its auto pause off for this flight" |
| 3 | An AI is connected, and not paused by the player (Pause AI) | The player: Pause AI; the MCP server's connection | (not followed) |
| 4 | In flight, the flight ready, a ship active, no scene loading | The game | (not followed) |
| 5 | Off the pad: the ship has lifted off | The game (`PRELAUNCH`); Chris: "during the planning on the lauch pad the AI does not need to pause the system" | (not followed) |
| 6 | One of the AI's holds or autopilot programs flies the ship (`Autopilot.Engaged`): not a coast with nothing of the AI's engaged, nor after Take controls | The AI's commands; the player's Take controls | (not followed; "nothing of the AI's flies the ship" when its hold or program ends during a gap) |
| 7 | No flight plan runs (a plan flies unattended, and its steps time out on the real clock) | The AI's `ksp_flight_plan` | "a flight plan flies the ship" |
| 8 | No time warp (the AI asked for time to pass) | The AI's `ksp_warp`, the player's warp keys | "time warp" |
| 9 | The game is not already paused (the player's Esc, or the AI's own `ksp_time` pause) | The player, the AI | (not held) |
| 10 | Once a gap: after a hold has ended, or the player went on with Esc, not again until the AI's next command has come and gone | | "held once already" |

**Then, the hold:**

| Part | Default | Changed by |
| --- | --- | --- |
| The response time: after the AI's last command, before the hold | 1.5 s | The AI, for its flight: `ksp_auto_pause` `response_s`, 0.5 to 15 s |
| The rate: what the hold does | 0, a full pause | The AI, for its flight: `ksp_auto_pause` `rate`, 0.1 to 1 for slow motion instead (never faster than its own `ksp_time` slow motion) |
| The cap: the longest, from the AI's last command (the AI may have finished its turn and be talking to the player, which the game cannot see) | 60 s | The player, each game: `realtime_ai` {`cap_s`: 10 to 300}, through `tools/rpc` (not in the panel) |

**It ends** when the AI's next command begins, at the cap, when a rule above stops holding (a warp, a plan, the switch
turned on, ...), when the AI changes its auto pause, or (a pause) when the player presses Esc. The AI's own settings
(`ksp_auto_pause`) go back to the defaults when the flight ends: leaving flight, a revert, a quickload.

**Logged**, on or off: each gap of the AI's thinking in flight, longer than the response time, while something of its
flies the ship: held (and how it went on, after how long) or run on (and why not held, and how far the ship went), in
the panel's middle, `realtime_ai.log` in the save's folder, `realtime_ai`'s reply (the last 30) and the flight
recorder's events (cs17).

What the AI may change today is the response time, the rate and on/off. Changing the rules themselves (rows 5 to 8) is in
the backlog (sec. 6), as is setting all of it in the panel.

### 2.9 Not here

- **The stats**: AI Freeze %, the time in each state, the flight recorder and `flight_data` are
  [cs17](cs17-flight-recorder-and-stats.md).
- **Slow motion**: first offered and not chosen; now the AI's, in `ksp_time` and `ksp_auto_pause` (sec. 2.7).
  `dev_timescale` stays a development aid (refused below 1 with Realtime AI on).
- **The end of the AI's turn**: the game cannot see it, hence the minute's cap. A Claude Code hook in the playing
  session (the "Thinking..." to-do's option B) could tell the bridge, and the freeze could then end at once.
- **A coast with nothing of the AI's engaged** (no hold, no program): not frozen (nor logged), so a player flying by
  hand after Take controls is never frozen.
- **An MCP tool for the switch**: the AI does not switch Realtime AI; `realtime_ai` is reached with `tools/rpc`.
  `ksp_auto_pause` sets only the AI's own say for its flight, and the player's switch wins.

## 3. How it was tried

1. `./build.sh check`; `bridge_check.py --offline` (cs15 markers 4 of 4).
2. Into the game after Flight 13 (a hot-swap, the playing session's fresh "clear"): `realtime_ai` asked with nothing;
   the two toggles on their row, for Chris to look at.
3. After the next hot-swap (the meaning turned round): `realtime_ai` {on: true} for the `default` game (Chris: "turned
   on for the game"); `bridge_check.py` live: `realtime_ai: on means real time`. A new game would start off.
4. In a flight, with the playing session told: on, a gap logged as run on (Realtime AI on), nothing frozen; switched
   off a while, one of the AI's holds engaged, a tool begun and ended, the freeze after 1.5 s (the heading, the
   screen's line, `FlightDriver.Pause`, the log), and gone on at the next tool, after the cap, and with Esc; not frozen
   during a flight plan, in warp, after Take controls.
5. With sec. 2.7, in a flight (the playing session told): with Realtime AI off, `ksp_time` `pause` true then false;
   `speed` 0.5 (the game's clock at half the real one; kept through an AI Freeze hold and an Esc pause; ended by a
   warp); `ksp_auto_pause` `rate` 0.25, `response_s` 5 (the hold after about 5 s, slowed, the heading's words), then
   `on` false (no hold), and the defaults back after a revert. With Realtime AI on: each refused, with the message,
   and `on` false allowed; through `ksp_raw` (`pause`) refused too.

| Step | Result |
| --- | --- |
| 1 | `./build.sh check`: `ok: compiles`. `bridge_check.py --offline` 1.15.0: cs15 4 of 4; PASS 21, FAIL 0 |
| 2 | 2026-12-02, about 9:45 PM, the space centre (the playing session's fresh "clear", "done" sent): build `20261202214451`, loaded, no error in the game's log; `realtime_ai` with nothing: `on` false, `cap_s` 60, `state` "running", `recent` empty. **That build has the first meaning (on = pause)**: off there means real time, as Chris wants for `default`, until the next swap |
| 3 | 2026-12-02, 10:41 PM, the VAB (the playing session's fresh "clear", "done" sent; Chris: "Please build and swap out so the other agent can fligh and test"): build `20261202224112`, loaded, no error in the game's log; `realtime_ai` {on: true} for `default`: `on` true, `means` "real time: the game never pauses for the AI", the switch logged; `bridge_check.py` live: `realtime_ai: on means real time` PASS (PASS 65, FAIL 1: cs10's upgrade costs in the VAB, not this change set). Flight 14-1 (Jebediah, Orbiter 2) runs step 4 |
| 5 | 2026-12-03, about 12:05 AM (sec. 2.7; Chris's answers "Speed while it thinks", "Until the flight ends", the response time 0.5 to 15 s): `./build.sh check`: `ok: compiles`. `bridge_check.py --offline` 1.17.0: cs15 8 of 8, MCP tools 53, ours among them; PASS 21, FAIL 0. Not yet in the game |
| 4 (under way) | Flight 14-1 (Jebediah, Orbiter 2, from about 10:47 PM): **Realtime AI found off**. The log: switched on at 10:41:47 PM (the `realtime_ai` command, this session), **switched off at 10:42:20 PM**, still in the VAB, by the panel's toggle or the `realtime_ai` command: the log did not say which (now it does, 1.1.1). So the flight froze for the AI (AI Freeze): the freezes logged, each going on at the AI's next tool (0.9 to 22 s), and a gap in time warp run on, as designed. The AI noticed ("Realtime AI looks off"). Otherwise as designed (the playing session): it paused while the AI thought, went on at its next tool, never in warp or during a plan (logged as run-ons), and the 60 s cap held ("going on after 58.5 s: the AI has been quiet for 60 s"). One freeze of 0.9 s at MET 0.9 s, 85 m, just after lift-off. Chris: no freezing on the pad: done in 1.2.0 |

## 4. After an upstream merge

- `RealtimeAi.cs`, `SaveData.cs`, `AiStatus.cs` and `PanelLook.cs` are ours: check they still compile.
- Upstream's files: `grep -c 'FORK: cs15'` in `BridgeHost.cs` (2), `Company.cs`, `Registry.cs` (1 each), `GameApi.cs`
  (2), `mcp/ksp_mcp.py` (2). If upstream reworks `pause` or `dev_timescale`, put the refusal back in front of them. If upstream
  reworks `Company`'s tool tracking (`Busy`, `Work`), its frame update or the panel's toggle, put the wake, the tick
  and the switch back beside them.
- `bridge_check.py --offline` counts the markers.

## 5. What retires it

Upstream taking it, from a pull request or in its own way. Then the markers and `RealtimeAi.cs` go, `AiStatus.cs`
loses its note (and `PanelLook.TogglePair` its use), cs17 loses its freeze counts' source, and the register says
`RETIRED`.

## 6. Backlog

Chris, 2026-12-03: "That works for now. We might want to document this well, and maybe AI can change one of these values
flags. So document that as a backlog. Then the AI can run it's own time if Realtime AI is not set. Also we might make this
setup in the panel, so add that to the backlog also."

| # | Item | What it would be | To settle first |
| --- | --- | --- | --- |
| B1 | **The AI sets the rules' flags, and runs its own time with Realtime AI off** | `ksp_auto_pause` would take a flag for each rule the player does not own (sec. 2.8, rows 5 to 8): hold on the pad too; hold during a flight plan; hold in time warp (stopping the warp first) or only under thrust; hold while coasting with nothing of its engaged. Perhaps the cap too (10 to 300 s), for its flight. Each flag for the flight, like the rest of `ksp_auto_pause`, and never with Realtime AI on (the player's switch wins). With its own `ksp_time` pause and slow motion, the AI then runs its own time whenever Realtime AI is off | Which flags; whether the cap is the AI's or stays the player's; whether a flag that holds more (pad, plan, coast) needs the player's leave. Related: the warp under thrust (dropping it to 1x, then a pause, in AI Freeze; only 1x with Realtime AI on), recommended to Chris, not yet confirmed |
| B2 | **The same setup in the panel** | The player sets AI Freeze in the panel: the response time, the rate (a pause or slow motion), the cap, and the flags of B1, beside or under the Realtime AI switch; likely on the panel's Setup page (session-resume's to-do, Chris 2026-12-02: "a Setup page with its own button"). The panel shows what the AI has set for its flight | Each game's own (kept in the save's folder, like the switch), or one for all games; whether the AI's `ksp_auto_pause` may change the player's settings for its flight or only within them; where in the panel |

## History

| When | What |
| --- | --- |
| 2026-12-03 | The line in the server's instructions moved into the tool's own description, and its marker gone (F20, cs23 part 1, form `Mac-1203-bdb1`, answer 1): Claude Code shows only the first 4,096 characters of the instructions, and our lines pushed upstream's past the cut. The instructions keep one bullet of ours, cs23's. |
| 2026-12-03 | The rules of AI Freeze written out in full (sec. 2.8; Chris: "that can be the default, as long as the Realtime AI is not turned on", "We might want to document this well"); the backlog (sec. 6): B1, the AI setting the rules' flags and running its own time; B2, the same setup in the panel (Chris: "So document that as a backlog", "we might make this setup in the panel, so add that to the backlog also"). "Not here" renumbered 2.9. |
| 2026-12-03 | The AI's own pause, slow motion and auto pause (sec. 2.7; Chris: "Can we add a pause and slow down outside of the ksp_raw for the AI mcp and error if AI Realtime is on letting the AI know it can not pause or slow down", "Can we add the command auto_pause, so the AI can conrol the rate and if it should auto pause", "Speed while it thinks", "Until the flight ends", "It would be able to set the pause rate from 0.5s to 15s", "the auto pause can also set a response time"): `ksp_time`, `ksp_auto_pause`, the refusal with Realtime AI on (also upstream's `pause` and `dev_timescale`); sec. 2.5's questions 1 and 3 answered. `RealtimeAi.cs` 1.4.0, `AiStatus.cs` 1.2.3, `FlightRecorder.cs` 1.2.2 (cs17), `bridge_check.py` 1.17.0. Compiled; not yet in the game. |
| 2026-12-02 | Never on the pad (Chris, in Flight 14-1: "during the planning on the lauch pad the AI does not need to pause the system. It is better that it does not so the AI Freeze is not recorded"): `RealtimeAi.cs` 1.2.0. Compiled; not yet in the game. |
| 2026-12-02 | Flight 14-1: found off (switched off at 10:42:20 PM, by the panel or the command); the log now says who switched it (`RealtimeAi.cs` 1.1.1); its tooltip shown (cs05 1.8.2). Compiled; not yet in the game. |
| 2026-12-02 | Planned, for review (2.5): the AI told when the switch changes and when it connects, a line in its instructions, and the AI's pause and slow motion refused while Realtime AI is on (Chris: "If the button is turned on and the AI Tries to slow down time or pause you do not allow and let the AI mcp conenction know this is not supported in AI Realtime", "Add this to the CS15 feature documnent"); speeding time up (time warp) stays allowed while it is on (Chris: "Note that AI can speed up time in "AI Realtime""). Into the game the same evening: build `20261202224112`, Realtime AI switched on for `default`; `bridge_check.py` `realtime_ai: on means real time` PASS. |
| 2026-12-02 | Split from the stats: the switch and AI Freeze here, AI Freeze % and the flight recorder in cs17 (Chris: "Wait let us move all the AI Freeze and AI Realtime ion to CS15 and the stats into CS17", "I propose this becuase they are different"). For an hour merged into cs17 (an earlier answer, "One cs17 for all"); its markers back to cs15. |
| 2026-12-02 | The meaning turned round: on (green) is real time, off is AI Freeze, a new game's default (Chris: "Note that the Realtime AI is turn on so that mean no AI Freeze happens when green"; "The button to allow for AI Freeze. This is off by default, but turned on for the game"). The freeze's words "AI Freeze: ...". A note when "AI Update 20s" is clicked (Chris: "Also display a message when the "AI Update 20s" button is clicked just like the "Realtime AI" button"). Compiled; not yet in the game. |
| 2026-12-02 | The switch and the log each game's own, in its save's folder (Chris: "This is off by default, but turned on for the game"); "AI Update 20s" (Chris: "Can you change "20 seconds" to "20 s"", "Also change to "AI Update Every 20s"", "Note change to "AI Update 20s""). |
| 2026-12-02 | Into the game (step 2): off, nothing logged. |
| 2026-12-02 | Named Realtime AI, and each wait in flight logged, paused or run on (Chris: "Let us also log realtime states on the waiting / pause of the game or now. We will call this aitch Realtime AI"). |
| 2026-12-02 | Its switch moved from the "Aa" picker to beside "Update every 20 seconds", and off unless switched on (Chris: "Can we put the option turned off next to the Update every 20 seconds"). |
| 2026-12-02 | Written, with the code (Chris: "For thinking"); compiled. |
