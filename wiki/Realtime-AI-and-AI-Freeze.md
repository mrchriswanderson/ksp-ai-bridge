# Realtime AI and AI Freeze

An AI takes seconds to think between its commands, and the game does not wait for it: a burn runs on, a craft falls. The panel's **Realtime AI** switch says what the game does meanwhile. Each save keeps its own setting; a new save starts with it off. Under LunaMultiplayer the game cannot be held: the switch goes on when the game joins a server and cannot be switched off while connected ([Multiplayer](Multiplayer.md)).

| | While the AI thinks |
| --- | --- |
| **Realtime AI on** (green) | The game runs on in real time, as it always did. Each gap of over 1.5 s between the AI's commands in flight is logged. |
| **Realtime AI off: AI Freeze** | From 1.5 s after one of the AI's tools ends, while one of its holds or programs flies the ship, the game's own pause holds the flight, at most 60 s. It goes on at the AI's next tool, or when the player presses Esc. Never on the pad: planning before lift-off is not held. |

**AI Freeze never pauses a time warp or a flight plan.** A warp runs on at its rate while the AI thinks, and a flight plan runs unattended by design. So a burn inside a warp is ended by the game, not by a later call: a plan step's `until` on the orbit, or its `abort_if` (the safe stop: the warp to 1x and the throttle to 0, in the frame the mark is crossed; [Jobs longer than one tool call](Jobs-longer-than-one-tool-call.md#a-steps-checks-require-and-abort_if)). A guard the AI set beforehand may end a warp with Realtime AI on too: it ends the burn, it is not a pause for thinking.

**A burn in warp with nothing set to end it.** When the AI's throttle hold burns in a time warp, with no program or flight plan to end the burn, and the AI thinks past its response time (1.5 s by default), the game acts once: with Realtime AI off it drops the warp to 1x and AI Freeze holds the game until the AI acts; with Realtime AI on it only tells the AI. Either way it is a flight event, with the warp, the throttle, how long the AI had been thinking and the orbit, and it ends the AI's `ksp_wait`.

**When the game ran on, the AI is told.** The reply to its next tool says how long the game ran on while it thought, why it was not held, and how far the ship went: for example `ran on 6.9 s while the AI thought (time warp)`, or `(a flight plan flies the ship)`. Read that line: the ship is not where it was when the AI last looked.

## The AI's own say

* **`ksp_time`** pauses the game, or slows it down (0.1 to 1 of normal speed), in flight, until the AI puts it back (or the player presses Esc). To speed time up, `ksp_warp`.
* **`ksp_auto_pause`** sets, for this flight, how AI Freeze holds the game: whether at all, a full pause or slow motion (`rate`), the time after a command before the hold begins (`response_s`, 0.5 to 15 s), and the longest hold (`cap_s`, 10 to 300 s). Everything goes back to the defaults when the flight ends (leaving flight, a revert, a quickload). When the game holds stays the switch's rule: never on the pad, in a warp or during a flight plan.
* **With Realtime AI on, both refuse to pause or slow the game**, and say why; putting it back (`pause` false, `speed` 1, `on` false) is always allowed. The player's switch wins.

## Flying so that pausing is rarely needed

* Plan on the pad, and before each manoeuvre, not during it.
* Hand any sequence of more than two or three steps to `ksp_flight_plan`: it is never paused, and the AI can read data and plan the next step while it flies.
* Keep thinking short while one of the AI's holds or programs flies the ship.

## AI Freeze %

The panel shows each flight's **AI Freeze %**: the flight's time over the real time it took. Time warp counts as normal speed, the game frozen for the AI does not count, and the player's own pauses are left out. In flight it is the ship's fourth line, for example `AI Freeze 80% · 15 min of flight in 18 min · frozen for the AI 4 min`; at the end, `Flight over: <ship> · AI Freeze 88% (...)`. The higher, the better: 100% is a flight never held for the AI. The flight recorder keeps it for every mission ([The flight recorder](The-flight-recorder.md)).

## The player's controls

* **Pause AI** refuses every further command from the AI until the player presses Resume. A command refused because AI control is paused means: stop, and tell the player. A `ksp_wait` running when it is pressed ends at once, saying so.
* **Take controls** shows only while the AI's autopilot is engaged (a hold, a program, auto-staging). It first asks **"Take the controls from the AI?"** with Yes and No on a row under the buttons. The panel draws the question, so the AI cannot answer it. Yes stops the autopilot and hands the ship to the player, and a `ksp_wait` running then ends, saying so. (The question has not yet been tried in a flight with a hold engaged.)
* **AI Update 20s**, beside Realtime AI, switches never silent on and off ([Talking to the AI](Talking-to-the-AI.md)).
