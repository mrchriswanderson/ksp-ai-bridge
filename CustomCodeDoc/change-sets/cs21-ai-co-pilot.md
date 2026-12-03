---
name: cs21-ai-co-pilot
description: Change set cs21 -- the AI as co-pilot, a design for Chris's review -- one selector on the panel for how much the AI does (AI Pilot, AI Co-Pilot, AI Review, Pause AI, No AI), taking the place of the AI Update 20s switch, Pause AI and Take controls. As co-pilot the player flies and the AI watches, reviews the craft's figures and states, recommends options against a task the player sets or the career's contracts, asks, and carries out a recommendation only when the player says "Yes, please execute" (or clicks it), then hands back; it also flies only the jobs the player hands it (staging, throttle, attitude, science, parts, warp). What is possible on what exists today; the rules; the questions. A design kept up to date; the change itself is in the backlog. No code.
metadata:
  status: current
  owner: Chris
  written: 2026-12-03
---

# cs21 -- The AI as co-pilot

**What this is.** A design, for review, of how much the AI does, chosen by the player in one place. It covers:

- what the bridge already gives for it, and what is new;
- the AI's modes, and **the mode selector** on the panel that replaces the AI Update 20s switch, Pause AI and Take
  controls;
- how a co-pilot watches, recommends and asks, and carries out a recommendation on the player's "Yes, please
  execute";
- the jobs the player can hand the AI while flying; pausing for a review; the task;
- the rules, the questions, the steps before any code.

**How detailed.** As cs19: the what and the rules settled here; the how (which command is reading, which flying) is
read from the code when it leaves the backlog.

| | |
| --- | --- |
| **Change set** | `cs21` |
| **Status** | `IN PROGRESS` as a design, kept up to date; **the change itself is in the backlog** (Chris: "Let us create the cs and backlog it."; "We'll put it in the backlog, but part of this will be a design of a copilot set of options") |
| **Touches (planned)** | `src/AIBridge/Core/CoPilot.cs` (new, ours: the modes, the check on each command, the jobs, the grants, the task, the Yes/No rows); `src/AIBridge/Core/BridgeHost.cs` (upstream's: about 3 markers: the dispatch check beside Pause AI's, the selector where the AI Update 20s switch is, Pause AI and Take controls taken off the top row); `src/AIBridge/Core/TakeControls.cs` (ours, cs16: its question kept for leaving AI Pilot while the AI flies; its button gone); `src/AIBridge/Api/FlightRecorder.cs` (ours, cs17: the mode, the advice, the grants, the task); `src/AIBridge/Core/SaveData.cs` (ours: each game's mode); `mcp/ksp_mcp.py` (about 3 markers: `ksp_copilot`, `ksp_task`, a paragraph of the instructions); `CustomCodeBuildScripts/bridge_check.py`; the wiki: a page `Co-pilot.md`, `Realtime-AI-and-AI-Freeze.md` and `Talking-to-the-AI.md` (the panel) |
| **Depends on** | cs16 (Take controls' question), cs17 (the recorder), cs15 sec. 2.7 (the pause, `ksp_time`: in the next swap). Better with cs18 (alerts that tell the AI when a value crosses its mark), but a first version can watch with `ksp_wait` alone |
| **Retires** | cs16's button, once built: its question lives on inside the selector (sec. 3.2) |
| **Upstream** | Ours. Could be offered once flown: any player who flies with an AI could use it |
| **Related** | [cs16](cs16-take-controls-confirm.md) (sec. 2.1, "a Give back to AI button", taken up here); [cs05](cs05-panel-font-and-chat-box.md) and [cs07](cs07-ai-status-colors.md) (the panel's rows and colours); [cs15](cs15-realtime-ai.md); [cs17](cs17-flight-recorder-and-stats.md); [cs18](cs18-alerts-and-guards.md); [cs02](cs02-contracts.md); [cs20](cs20-guides-over-mcp.md) (the wiki) |

## 1. Why (2026-12-03)

Chris: "Can we write up a cs for "Take controls" and document a state of the AI to make recommendations and review
while the player / pilot does the work. Is that possible to have the AI watch as they work out problems and review the
current stats abnd states including a puase of the game for review and help. Even have the AI recommend option based
on the documented task at hand that the player defines for the AI or based on the missions and contracts." Then:
"Maybe even have the AI do some tasks as the player / human pilot does something. Let us create the cs and backlog
it."

Then, on the first design: "I like your recommendations for the different states. Let's just make sure that the AI,
as a copilot, is able to ask and recommend, and you can say, "Yes, please execute," or something of the sort. ...
part of this will be a design of a copilot set of options ... Maybe we reuse the button for the "AI Update 20s" to be
"AI Pilot", AI Co-Pilot", "AI Review" and move "Pause AI" down and "No AI" as a drop down. Does that make sense? We
could also then remove the take control as the "Co-Pilot" and other option would do that."

## 2. Is it possible? What exists, and what is new

**Yes.** Most of the parts are built; what is missing is the modes between "the AI flies" and "the AI is paused".

| Part | Today | Source |
| --- | --- | --- |
| Take controls | Asks Yes/No, then lets the AI's holds and programs go. **The AI is not held off**: its next flying command takes the ship again, with no word from the player | cs16 sec. 2.1 |
| Pause AI | Refuses every command but the few marked `AlwaysAllowed` (the AI's presence, the panel's look), so reading is refused too | `Rpc.cs` (`AlwaysAllowed`), `BridgeHost.cs` (the check before each command) |
| Reading or flying | **No command is marked as one or the other**: the modes need that split | `Registry.cs` |
| Watching without polling | `ksp_wait` ends at a flight event (staging, situation, sphere of influence, a contract's objective met or no longer met) or the player's words; `watch` gives values as series through the wait; `ksp_chat` `listen_s` waits for the player | upstream; cs02 |
| Who flies, the AI's state | The recorder keeps `flying_by` (`ai`, `plan`, `player`) and `ai_state` (`working`, `thinking`, `idle`, `away`) for every second of a mission | cs17 sec. 2.2 |
| The last minutes | The recorder's rows and events: what the player did, for a review | cs17 (`ksp_flight_data`) |
| Pausing the game | The AI's own pause (`ksp_time`), refused with Realtime AI on | cs15 sec. 2.7 (in the next swap) |
| Alerts | Values watched every frame, the AI told when one crosses its mark | cs18 (a design) |
| The career's goals | Contracts and their objectives, world firsts, the science left | cs02, cs03, cs13 |

**New:** the modes and their check on each command; the selector; the recommendation the player approves; the jobs;
the task; `ksp_copilot` and `ksp_task`.

## 3. The modes

### 3.1 How much the AI does

| Mode | Who flies | The AI | Notes |
| --- | --- | --- | --- |
| **AI Pilot** (as today) | The AI: its holds, programs and plans | Does everything it does today | The player stops it with the selector, or Esc (the game's pause) |
| **AI Co-Pilot** | The player | Watches, reviews the figures and states, **recommends options and asks**; on the player's "Yes, please execute" (or a click) **carries out that one recommendation, then hands back** (sec. 4.1); flies the jobs the player has handed it (sec. 5); makes manoeuvre nodes for the player to fly; asks for the controls, or to pause for a review | Its other flying commands are refused, saying why |
| **AI Review** | The player | Watches and reviews: answers when asked, says what it sees at events, reviews at a pause and after the flight. Never acts, never asks to act | A second pair of eyes; for learning, or flying alone with a commentary |
| **Pause AI** (upstream's) | The player | Nothing but the always-allowed commands; a refused command means stop and tell the player | Picking another mode resumes |
| **No AI** | The player | Nothing. An AI that connects is told the player has switched the AI off; no never-silent lines, no reminders, no AI Freeze | Playing alone with the mod installed |

**Away** is not a choice: it is the panel's red heading when no AI session is open (cs07, cs08), whatever the mode.

Kept beside the mode: cs17's `ai_state` (`working`, `thinking`, `idle`, `away`) and `flying_by`, which gains `shared`
(the player flies with jobs, or a grant, carried out by the AI). The recorder keeps the mode (`ai_mode`) on every
row. **AI Freeze applies only in AI Pilot**: it never freezes a player who is flying (sec. 6 for the player's own
pause).

### 3.2 The selector on the panel

Chris's layout, as read here: one selector in the place of the **AI Update 20s** switch, on the panel's bottom row
beside Realtime AI. Closed, it shows the mode ("AI Co-Pilot ▾") in the mode's colour; open, it lists:

```
AI Pilot
AI Co-Pilot
AI Review
─────────
Pause AI
No AI
```

- **Pause AI and Take controls leave the top row.** Pause AI becomes an entry of the selector; Take controls goes,
  since AI Co-Pilot (or any mode but AI Pilot) takes the controls.
- **Take controls' question stays where it guards a burn:** leaving AI Pilot while something of the AI's flies the
  ship asks first, as cs16 does ("The AI is flying: take the controls?" Yes / No), because one stray pick in the middle
  of a burn would end it. Any other change of mode is at once.
- **Back to AI Pilot** is the player's pick, with no question (cs16's "Give back to AI").
- **The fastest stop** stays the game's own Esc: it pauses everything at once; the selector needs two clicks.
- **The AI Update 20s switch** (read 2026-12-03, `Api/Company.cs`, upstream's "never silent", renamed by cs05). On
  by default, and it acts only while an AI is working (the MCP server marks each tool's start and end). It does three
  things: the bridge answers the player's words at once ("Got it: the AI has your message now"); the AI's next tool
  result carries "SAY A LINE TO THE PLAYER NOW" when it has been quiet for 20 s while working; and when the AI cannot
  speak (thinking, or inside a long wait) the bridge says what it can see it doing. Off: none of the three. The
  interval (8 to 120 s) is set only by the bridge command `chat_talk` (`on`, `every_s`), which is always allowed,
  even with Pause AI; the AI can already reach it through `ksp_raw`. It is kept in `PluginData/talk.txt`, one setting
  for every game, unlike Realtime AI.
  **Recommended: it follows the mode**, so the switch goes. AI Pilot: on, as today. AI Co-Pilot: the Advice option
  (sec. 3.3) in its place, since a co-pilot speaks when it has something, not on a clock. AI Review: at events and when
  asked. Pause AI and No AI: off. The interval stays a setting (the setup page), and **no new tool is needed**:
  `ksp_copilot` `status` would report it, and the AI changes the interval only on the player's word ("talk less"),
  never switching its own reminders off (question 2).
- **Realtime AI** stays beside the selector, shown dimmed outside AI Pilot, where it changes nothing.
- **Each game keeps its mode**, as it keeps Realtime AI (`saves/<save>/AIBridge/`); a new game starts in AI Pilot.

### 3.3 The co-pilot's options

The set of options for a co-pilot, in the selector's AI Co-Pilot entry (a small panel opened beside it) or the setup
page (question 2):

| Option | Choices | Starts at |
| --- | --- | --- |
| Jobs handed over (sec. 5) | Staging, Throttle, Attitude, Science, Parts, Warp: each on or off | none |
| Advice | quiet (warnings only), normal, chatty | normal |
| The AI may pause the game for a review | never, ask, for warnings | ask |
| "Yes, please execute" by words | on (typed or spoken words count), off (only the panel's buttons) | on |
| The task (sec. 7) | the words, or a contract picked | none |
| Debrief after the flight | on, off | on |

**A refused command** in AI Co-Pilot says why, in words the AI can act on: "The player is flying (AI Co-Pilot).
Recommend it (ksp_copilot advise), or ask for the controls, or for this job."

## 4. Watching and recommending

- **How it watches:** never by polling. `ksp_wait` with `until` (the task's checks), `watch` (the values it needs as
  series) and `stop_on_event`; cs18's alerts with `do: tell` once built; between them `ksp_chat` `listen_s` for the
  player's words.
- **What it reads:** `ksp_vessel` (orbit, speeds, delta-v by stage), `ksp_air`, `ksp_structure`, `ksp_comms`,
  `ksp_weather`, the contracts' objectives, and the recorder's last minutes (what the player has done).
- **What it checks by itself,** set from the task when it starts: the delta-v left against what the task still needs;
  a periapsis inside the air, wanted or not; heat and g-force against the weakest part; an apoapsis running past its
  mark; a contract's window (a height and speed band) entered and left; a burn ahead with too little fuel; a heading
  drifting off the task's; a contract's deadline in Kerbin days.
- **The recommendation:** one line, with its level (**info**, **advice**, **warning**), what it sees with the
  figures, and its options, each something the AI could carry out: "Periapsis 31 km, inside the air. A: burn 120 m/s
  prograde at apoapsis (in 40 s) · B: coast and correct at the next periapsis." In the panel and on the screen,
  spoken in the voice edition.
- **How often:** at an event, when a check fires, when asked; not on a clock (the Advice option sets how much).
- **After the flight:** a short debrief from the recorder (what went well, what to try next time), kept with the
  mission.

### 4.1 "Yes, please execute"

Chris: "make sure that the AI, as a copilot, is able to ask and recommend, and you can say, "Yes, please execute," or
something of the sort."

1. The AI recommends (`ksp_copilot advise`), each option naming what it would do.
2. The panel shows the recommendation with a button for each option and **No**: "Execute A", "Execute B", "No".
3. The player says yes:
   - **by a click** on an option's button; or
   - **in words**, typed or spoken: "Yes, please execute", "do A", "go ahead". The AI then asks the bridge to carry out
     that option (`ksp_copilot execute`). The bridge allows it only when a message from the player has arrived since
     the recommendation was shown, so the AI cannot approve its own.
4. **The grant covers that option only:** the commands it needs (say, the node and its burn), until it is done, fails
   or is cancelled. Meanwhile the panel shows "Executing A: ... [Cancel]"; the player's hands on the controls cancel it
   too.
5. Then **back to AI Co-Pilot**, and the AI says how it went.

Each recommendation, the player's answer, the run and its outcome are events in the recorder.

## 5. Jobs the player hands the AI

Chris: "Maybe even have the AI do some tasks as the player / human pilot does something."

A job is standing: the AI does it for as long as the player leaves it handed over (a grant, sec. 4.1, is one
recommendation, once). The player keeps the stick.

| Job | The AI does | Allows (to be read in the code) |
| --- | --- | --- |
| **Staging** | Stages when a stage runs dry, as the auto-stager does | the auto-stager; `control` `stage` |
| **Throttle** | Holds a throttle the player asks for: a thrust-to-weight, or a burn ended on the orbit or the fuel | `control` `throttle`; a burn's end condition |
| **Attitude** | Holds where the player points it (prograde, a heading and pitch) while the player handles the throttle and staging | `ksp_attitude` |
| **Science** | Runs and transmits experiments when the situation or biome is new and worth it | `ksp_science` `run`, `transmit` |
| **Parts** | Opens and closes what the flight needs: solar panels, aerials, gear, parachutes when safe | `ksp_part_action` (deploy, retract, arm) |
| **Warp** | Warps to a point when the player asks, never under thrust | `ksp_warp` `to` |
| **Plans** | Makes a manoeuvre node for the player to fly (planning, not flying: allowed in AI Co-Pilot without a job) | `ksp_plan`, `ksp_node` |

- **Handed over by the player:** in the co-pilot's options (sec. 3.3), or in words ("you take staging"), which the AI
  turns into a Yes/No row; only the player's click hands a job over. One click takes any back.
- **The player's hands win:** the player touching the throttle, or the stick, while the AI holds that job takes it
  back at once (the autopilot already notices the player's recent input), and the AI is told.
- **Everything else stays refused** in AI Co-Pilot, whatever the AI's reason, unless granted (sec. 4.1).

## 6. Pausing for a review

- **The player's Review:** a button beside the selector in AI Co-Pilot and AI Review. It pauses the game (its own
  pause) and hands the AI a message of a new kind, `review`, with the recorder's last minutes and the task's
  progress. The AI answers with what it sees and its options; the player goes on with Esc or the button. It works with
  Realtime AI on: it is the player's pause, not the AI's.
- **The AI asking** (AI Co-Pilot only): a Yes/No row, "The AI asks to pause: periapsis 31 km, inside the air. Pause
  for a review?", only with a warning. A pause of its own only when the options allow it (sec. 3.3).
- **Help in a review:** a manoeuvre node for the player to fly, the map (`ksp_screenshot`), and what it would do if
  given the controls, as options to execute (sec. 4.1).

## 7. The task

- **Set by the player:** in the panel's box ("Task: put the Mun lander down near the north pole and bring it home"),
  or in words the AI turns into a task shown for the player's Yes.
- **Or from the career:** the AI proposes tasks from the active contracts' objectives and the world firsts still open
  (`ksp_contracts`, `ksp_milestones`, `ksp_science` `archive`); the player picks one.
- **Kept with the mission** (the recorder's mission folder): the words, its checks in figures (an orbit, a landing
  spot, a contract's objectives), the contracts it serves, the jobs handed over; shown in the panel ("Task: 80 km orbit
  · apoapsis 61 km, climbing · on track"); given to the AI with each reply in AI Co-Pilot and AI Review, with its
  progress.
- **`ksp_task`:** `get`, `set` (on the player's word), `check` (progress against its checks), `clear`.

## 8. The tools

| Tool | Actions |
| --- | --- |
| `ksp_copilot` | `status` (the mode, the options, the jobs, the task, the player's last actions); `advise` (level, text, options, each with what it would do); `execute` (an option of a recommendation, after the player's words: sec. 4.1); `ask_controls` (why; a Yes/No row; Yes is AI Pilot); `ask_job` (a job; a Yes/No row); `ask_pause` (a warning; a Yes/No row) |
| `ksp_task` | `get`, `set`, `check`, `clear` |

The Yes/No rows and the Execute buttons are drawn by the panel, as Take controls' question is (cs16), so the AI cannot
press them.

## 9. The rules

- **The player's say is the selector:** the mode, the options, the jobs and the grants are the player's alone; the
  player's hands on the controls take a job or a grant back at once.
- **The AI never takes the controls in AI Co-Pilot** but through a job, a grant on the player's yes, or a request the
  player answers Yes. **In AI Review it never acts.**
- **Spending** (contracts, research, parts, upgrades, hires, strategies) is on the player's word, as now.
- **No quickload or revert** outside AI Pilot but when the player asks.
- **Kept:** the mode, the jobs, each recommendation and its answer, each grant, the task and each review pause are
  events in the recorder.
- **In the wiki** with the swap that brings it (cs20): a page `Co-pilot.md`; the panel in `Talking-to-the-AI.md` and
  `Realtime-AI-and-AI-Freeze.md`.

## 10. Questions for Chris (when it leaves the backlog)

1. **The selector,** as read in sec. 3.2: AI Pilot, AI Co-Pilot, AI Review, then Pause AI and No AI below a line, in
   the place of AI Update 20s; Pause AI and Take controls off the top row?
2. **AI Update 20s follows the mode** (sec. 3.2: on in AI Pilot, the Advice option in AI Co-Pilot, off when paused
   or with No AI), its interval a setting on the setup page, and no `ksp_ai_update` tool: the AI changes the
   interval only on the player's word, and never turns its own reminders off (today `chat_talk` would let it)? And
   the co-pilot's options (sec. 3.3): beside the selector, or on the setup page?
3. **Take controls' question** kept only for leaving AI Pilot while the AI flies?
4. **"Yes, please execute" in words** (typed or spoken) as well as the buttons, the bridge checking that the player
   spoke after the recommendation?
5. **A new flight's mode:** the game's mode as last picked, a new game starting in AI Pilot?
6. **The jobs** of sec. 5: all in the first version, or Staging, Throttle and Science first?
7. **The AI pausing for a review:** never, ask (recommended), or for warnings, as the default?
8. **The task:** in the panel's box with "Task:", a field of its own, or both?
9. **The order:** after cs18's alerts (recommended: they are the watching), or before?

## 11. Before any code (the backlog)

1. Chris's word to take it out of the backlog; the questions of sec. 10.
2. cs15 sec. 2.7 (`ksp_time`) in the game (the next swap).
3. Every command in `Registry.cs` read and sorted: reading, planning, flying; each job's and each mode's commands
   fixed (secs. 3.1, 5).
4. How the autopilot notices the player's input (`Autopilot.IsEngaged`'s recent input) read, for "the player's hands
   win".
5. The panel's bottom row read (cs05's `TogglePair`, cs15's switch) for the selector's place and a drop-down in
   Unity's immediate-mode GUI.
6. The design finished here, then the code.

## 12. How it would be tried

Offline: the sorting of every command, checked by `bridge_check.py`. In the game, on Chris's word, with the playing
session: each mode picked from the selector; leaving AI Pilot mid-burn asks, other changes do not; in AI Co-Pilot a
flying command refused with its words, a recommendation shown, "Yes, please execute" typed and the option carried
out, then back to co-pilot; Execute clicked, then Cancel; a job handed over (staging), the stage dropped by the AI,
the job taken back by the player's throttle; Review paused and answered; AI Review never acting; No AI refusing an
AI that connects; a task set from a contract and checked through a flight; the recorder's events and the debrief.

## History

| Date | Change |
| --- | --- |
| 2026-12-03 | Sec. 3.2 and question 2: what AI Update 20s does today, read in `Company.cs`; recommended: it follows the mode, no `ksp_ai_update` tool (Chris: "WHat is it being used for today, and do we need a ksp_ai_update call to change or set by the mcp agent?"). |
| 2026-12-03 | The modes and the selector (Chris: "I like your recommendations for the different states ... reuse the button for the "AI Update 20s" to be "AI Pilot", AI Co-Pilot", "AI Review" and move "Pause AI" down and "No AI" as a drop down ... remove the take control"): five modes (sec. 3.1), the selector (sec. 3.2), the co-pilot's options (sec. 3.3), "Yes, please execute" (sec. 4.1); Take controls' button retired by it, its question kept for a burn; questions redone. Still in the backlog. |
| 2026-12-03 | Written as a first design and put in the backlog (Chris: "Can we write up a cs for "Take controls" and document a state of the AI to make recommendations and review while the player / pilot does the work ..."; "Maybe even have the AI do some tasks as the player / human pilot does something. Let us create the cs and backlog it."). Read for it: cs16 (the AI not held off after Take controls), cs17's states, cs15's pause, cs18's alerts, `Rpc.cs`'s `AlwaysAllowed` and the Pause AI check in `BridgeHost.cs` (no command marked as reading or flying). No code. |
