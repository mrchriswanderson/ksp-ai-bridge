# Realtime AI and AI Freeze

What the game does while the AI thinks between its commands: run on, or wait for it. The panel's **Realtime AI** switch decides; the AI's own say is `ksp_time` and `ksp_auto_pause`.

## Why it matters in the game

KSP runs in real time. A player who needs a moment presses Esc, and the game stops on its pause menu ([Key bindings](https://wiki.kerbalspaceprogram.com/wiki/Key_bindings)). A player who lets time run faster takes a risk the KSP wiki spells out: in a fast time warp "you may not be able to apply controls quickly enough before the craft is damaged or destroyed" ([Time warp](https://wiki.kerbalspaceprogram.com/wiki/Time_warp)).

An AI takes seconds to think between its commands, and the game does not wait for it: a burn runs on, a craft falls. A person rarely looks away from a burn for five seconds; an AI is away like that between any two of its commands. So the bridge gives the player the choice: let the game run on in real time, as it always did, or hold it while the AI thinks (AI Freeze).

On a LunaMultiplayer server there is no choice. LunaMultiplayer's own wiki: "You can't pause an online game" ([Limitations](https://github.com/LunaMultiplayer/LunaMultiplayer/wiki/Limitations)).

## How the game works it out

- **The pause.** The game's own pause holds the whole flight: nothing moves until it ends. Esc gives it to the player ([Key bindings](https://wiki.kerbalspaceprogram.com/wiki/Key_bindings)); AI Freeze uses the same pause.
- **Two kinds of time warp** ([Time warp](https://wiki.kerbalspaceprogram.com/wiki/Time_warp)). The fast kind (5x to 100,000x) "stops all physical calculations except for gravity and collision", so it cannot be used in the air, while moving on the ground, or with the throttle open. The physical kind (2x to 4x) keeps the physics running, and its "engines will not be stopped" ([Physical time warp](https://wiki.kerbalspaceprogram.com/wiki/Time_warp#Physical_time_warp)). A burn in a warp is a physical warp: at 4x, each second the AI thinks is four seconds of burn.
- **Under LunaMultiplayer** the game's clock follows the server's ([Timewarp](https://github.com/LunaMultiplayer/LunaMultiplayer/wiki/Timewarp)), and an online game cannot be paused ([Limitations](https://github.com/LunaMultiplayer/LunaMultiplayer/wiki/Limitations)). LunaMultiplayer refuses the game's pause, and its clock sync undoes slow motion.

## What the bridge does, and tells the AI

**The switch.** The panel's **Realtime AI** switch says what the game does while the AI thinks. Each save keeps its own setting; a new save starts with it off. Under LunaMultiplayer the game cannot be held: the switch goes on when the game joins a server and cannot be switched off while connected ([Multiplayer](Multiplayer.md)).

| | While the AI thinks |
| --- | --- |
| **Realtime AI on** (green) | The game runs on in real time, as it always did. Each gap of over 1.5 s between the AI's commands in flight is logged. |
| **Realtime AI off: AI Freeze** | From 1.5 s after one of the AI's tools ends, while one of its holds or programs flies the ship, or the craft coasts toward the air or the ground within 60 s (r4), the game's own pause holds the flight, at most 60 s. It goes on at the AI's next tool, or when the player presses Esc. Never on the pad: planning before lift-off is not held. |

- **Not after the player steps in:** AI Freeze does not hold the game after the player has pressed Take controls or Pause AI.
- **At most a minute,** because the AI may have finished and be talking to the player, which the game cannot see.
- **The panel's heading** says while the game is held, for example "AI Freeze: game paused while the AI thinks, 12 s".
- **Each gap is logged,** on or off: held (and how it went on, after how long) or run on (and why it was not held, and how far the ship went). The lines are shown in the panel, kept in a log in the save's folder, and given to the flight recorder.

**AI Freeze never pauses a time warp or a flight plan.** A warp runs on at its rate while the AI thinks, and a flight plan runs unattended by design. So a burn inside a warp is ended by the game, not by a later call: a plan step's `until` on the orbit, or its `abort_if` (the safe stop: the warp to 1x and the throttle to 0, in the frame the mark is crossed; [Jobs longer than one tool call](Jobs-longer-than-one-tool-call.md#a-steps-checks-require-and-abort_if)). A guard the AI set beforehand may end a warp with Realtime AI on too: it ends the burn, it is not a pause for thinking.

**A burn in warp with nothing set to end it.** When the AI's throttle hold burns in a time warp, with no program or flight plan to end the burn, and the AI thinks past its response time (1.5 s by default), the game acts once: with Realtime AI off it drops the warp to 1x and AI Freeze holds the game until the AI acts; with Realtime AI on it only tells the AI. Either way it is a flight event, with the warp, the throttle, how long the AI had been thinking and the orbit, and it ends the AI's `ksp_wait`.

**When the game ran on, the AI is told.** The reply to its next tool says how long the game ran on while it thought, why it was not held, and how far the ship went: for example `ran on 6.9 s while the AI thought (time warp)`, or `(a flight plan flies the ship)`. Read that line: the ship is not where it was when the AI last looked.

### The AI's own say

- **`ksp_time`** pauses the game, or slows it down (0.1 to 1 of normal speed), in flight, until the AI puts it back (or the player presses Esc). Commands that wait for game time do not move on meanwhile. Slow motion lasts until normal speed is asked for, a time warp, or the flight's end, and comes back after a pause. To speed time up, `ksp_warp`. Called with nothing, it says how things stand: paused and by whom, the speed, the switch.
- **`ksp_auto_pause`** sets, for this flight, how AI Freeze holds the game: whether at all (`on`), a full pause or slow motion (`rate`), the time after a command before the hold begins (`response_s`, 0.5 to 15 s), and the longest hold (`cap_s`, 10 to 300 s). Everything goes back to the defaults when the flight ends (leaving flight, a revert, a quickload). When the game holds stays the switch's rule: never on the pad, in a warp or during a flight plan.
- **With Realtime AI on, both refuse to pause or slow the game**, and say why; putting it back (`pause` false, `speed` 1, `on` false) is always allowed. The player's switch wins.

### AI Freeze %

The panel shows each flight's **AI Freeze %**: the flight's time over the real time it took, counted from lift-off. Time warp counts as normal speed, the game frozen for the AI (or slowed) does not count, and the player's own pauses are left out. In flight it is the ship's fourth line, for example `AI Freeze 80% · 16 min of flight in 20 min · frozen for the AI 4 min`, green from 90%, amber from 75%, red below; at the end, `Flight over: <ship> · AI Freeze 88% (...)`. The higher, the better: 100% is a flight never held for the AI. The flight recorder keeps it for every mission, and `ksp_flight_data` gives it ([The flight recorder](The-flight-recorder.md)).

## Using it

**For the AI: fly so that pausing is rarely needed.**

- Plan on the pad, and before each manoeuvre, not during it.
- Hand any sequence of more than two or three steps to `ksp_flight_plan`: it is never paused, and the AI can read data and plan the next step while it flies.
- Keep thinking short while one of the AI's holds or programs flies the ship.
- Before a burn in a warp, set what ends it: a program, or a flight plan step's `until` or `abort_if`.
- `ksp_time` and `ksp_auto_pause` are for the moments that need them, not for routine use.

**For the player: the panel's controls.**

- **Realtime AI** on lets the game run as it always did; off lets the AI think in a held game. Either way each gap is logged.
- **Pause AI** refuses every further command from the AI until the player presses Resume. A command refused because AI control is paused means: stop, and tell the player. A `ksp_wait` running when it is pressed ends at once, saying so.
- **Take controls** shows only while the AI's autopilot is engaged (a hold, a program, auto-staging). It first asks **"Take the controls from the AI?"** with Yes and No on a row under the buttons. The panel draws the question, so the AI cannot answer it. Yes stops the autopilot and hands the ship to the player, and a `ksp_wait` running then ends, saying so.
- **AI Update 20s**, beside Realtime AI, switches never silent on and off ([Talking to the AI](Talking-to-the-AI.md)).

## What it leaves out

- **Warps and flight plans are never held.** What ends a burn there has to be set before the AI starts thinking.
- **The first moments always run on:** the hold begins only after the response time (1.5 s by default), and ends after the cap (60 s by default) even if the AI is still thinking.
- **Nothing is held on the pad,** or while nothing of the AI's flies the ship.
- **Under LunaMultiplayer** the game is never held, and the AI cannot pause or slow it.
- **Take controls' question** has not yet been tried in a flight with a hold engaged.

## See also

- On the KSP wiki: [Time warp](https://wiki.kerbalspaceprogram.com/wiki/Time_warp), [Key bindings](https://wiki.kerbalspaceprogram.com/wiki/Key_bindings). LunaMultiplayer's wiki: [Limitations](https://github.com/LunaMultiplayer/LunaMultiplayer/wiki/Limitations).
- [Jobs longer than one tool call](Jobs-longer-than-one-tool-call.md): flight plans and waits.
- [The flight recorder](The-flight-recorder.md): each mission's AI Freeze %.
- [Multiplayer](Multiplayer.md): why the game is never held on a server.
- [Talking to the AI](Talking-to-the-AI.md).
