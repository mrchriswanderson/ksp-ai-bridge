# The flight recorder

Every mission of the loaded game is recorded all through its flight: a row of data points every second (by default), every event, and the game's own log lines. It is kept in the save's own folder, `KSP/saves/<save>/AIBridge/`, for the whole game, so a flight can be looked at afterwards, by the AI or the player.

`ksp_flight_data` reads it. It changes nothing in the game.

| Action | What it gives |
| --- | --- |
| `list` (default) | Each mission (its launch number, ship, outcome, AI Freeze %, the real minutes in time warp and the game minutes they covered, the minutes in each state) and the game's totals |
| `summary` | One mission in full |
| `samples` | Its rows (clock, warp, AI Freeze %, altitude, speeds, orbit, attitude, stage, fuel, delta-v, who flies, the AI's state ...): at most `rows` spread evenly with the event rows kept, `columns` to pick some, `from_ut` / `to_ut` for a stretch |
| `events` | Its events (staging, holds, warp, programs, funds, contracts, the game's errors): the last `last`, `kinds` to pick some |
| `export` | Writes the mission's files (`samples.csv`, `events.jsonl`, `summary.json`, `game-log.txt`) into the save's `AIBridge/exports/`; with `to_dir` also copies them there, never overwriting unless `overwrite: true`. Only when the player asks for a copy |
| `settings` | `every_s`: the seconds between rows, 1 to 60 |

`mission` names one: its key from the list (`12`, or `12-2` for a later try), or `current` (the mission flown now, or the latest).

**AI Freeze %**, the share of the flight not held for the AI, is explained in [Realtime AI and AI Freeze](Realtime-AI-and-AI-Freeze.md).

## Missions and tries

* **A mission begins when the craft is first flown**, on the pad included, but its clocks and its AI Freeze % count from lift-off: planning on the pad does not lower the figure, and the time before lift-off is given apart (`before_liftoff_min`).
* **A revert to launch keeps the try that was undone as its own mission**, marked reverted, and the flight that follows is the launch's next try, a new mission whose figures start afresh (it names the reverted one in `reverted_from`): launch 12 flown again is mission `12-2`, then `12-3`.
