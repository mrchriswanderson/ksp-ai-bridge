---
name: changelog-wiki
description: The change log of our wiki (wiki/) -- every change we make to it against upstream's wiki (kept unchanged in wiki-orig/ by wiki_sync.py), newest first -- the page, what changed, and why (the change set or finding, or upstream's wiki commit carried in). For reviewing what our wiki says that upstream's does not, and for carrying upstream's changes in.
metadata:
  status: current -- append-only
  owner: Chris
  written: 2026-12-03
---

# Change log -- our wiki

Append-only. **Newest first.** One row per page changed.

**The two wikis** (Chris, 2026-12-03: "create a folder wiki-orig that has the original wikis ... The wiki-orig is just
for comparing and reviewing. Let's start making changes in the wiki folder itself"; "We'll create a change log
CustomCodeDoc CHANGELOG-wiki.md for reference"):

| Folder | What | Kept by |
| --- | --- | --- |
| `wiki-orig/` | Upstream's wiki with our two formatting fixes, for comparing and reviewing; never edited by hand | `CustomCodeBuildScripts/wiki_sync.py` (`check`, `update`) |
| `wiki/` | Our wiki: upstream's pages changed to match the build in the game, pages of our own, and `AI-Guides/`. Served to any connected AI over MCP ([cs20](change-sets/cs20-guides-over-mcp.md)) | By hand, each change a row here ([style-guide](style-guide.md) sec. 6) |

**To see everything of ours:** `diff -r wiki-orig wiki`. **When upstream changes its wiki:** `wiki_sync.py update`
rewrites `wiki-orig/`; its diff (`git diff wiki-orig/`) is what upstream changed; carry it into `wiki/` by hand and
add a row naming upstream's wiki commit ([upstream-merge-and-review](upstream-merge-and-review.md) sec. 3 item 6).

**Base:** upstream's wiki `be03b39` (2026-11-11, written for 0.10.0); upstream's code `v0.11.0`; the build in the
game `20261205134614` / `20261205134620` (main / second game, since 2026-12-05 13:46; before it `20261205024355`, `20261205022021`, `20261204213412`, `20261204190321`, `20261204182222`, `20261203195841`, `20261203133032`, `20261203110240`, `20261203104601`, `20261203103007`, `20261203102115`, `20261203093915` and `20261202224112`).

---

## 2026-12-05 -- the same build: a Mac needs Local Network permission for a server on another computer

| Page | Change | Why |
| --- | --- | --- |
| `Multiplayer.md` | "Joining and leaving the server": on a Mac, a server on another computer needs KSP allowed under Local Network (macOS 15 and later); without it `connect` ends with "no response from remote host" after about 9 s and no error, while a server on the same Mac works | Both games' first joins to the co-op server on our Linux machine (2026-12-05, 10:28 to 10:32 PM): "KSP AI Bridge Developer2"'s capture in the server's container saw a probe from a terminal on this Mac arrive, and never the game's Connect; with KSP allowed and the game restarted, both games connected (10:57 and 10:59 PM) |

## 2026-12-05 -- the same build: leaving and rejoining used in play

| Page | Change | Why |
| --- | --- | --- |
| `AI-Guides/bridge-tools.md` | A trap row: `ksp_control` stick or RCS input with `seconds` runs on after the call or plan step returns; put a `wait` after it before a dock, a decouple or a pulse the other way (F64) | Player1, flight 013 (the lab's brake) |
| `Multiplayer.md` | The first-use paragraph: `disconnect` used (the second game, 1:58 PM) and `rejoin` used (the main game, 4:39 PM, after flight 012's dock: about 25 s, the server's copy and ids back, one clock jump counted, F60); "Leaving and rejoining" out of "Not tried yet" | Player1's and the server's records of flight 012 |

---

## 2026-12-05 -- build `20261205134614` / `20261205134620` in the two games (cs35, joining and leaving the server)

| Page | Change | Why |
| --- | --- | --- |
| `Home.md` | The build line: 2026-12-05 13:46, `20261205134614` in the main game and `20261205134620` in the second (the same commit, built once for each game) | The install (Chris: "Yes, after the station check"), both games closed first |
| `Multiplayer.md` | "In the next build (cs35)" becomes "Since build `20261205134614`"; the server's address in `status`: never (the name only); a paragraph on the first use (both games joined with `connect` in about 9 s, no address or password in any reply) and the join's clock set counted as one jump (F60); "Not tried yet": joining and refueling out, leaving and rejoining kept; the old copy that replaces another player's changes, "not yet seen in a game", is now seen twice (2026-12-05: a de-orbited stage, a station's orbit) | The install and the players' reports after their joins |
| `Tools-and-autopilots.md` | Joining and leaving the server no longer "from the next build" | The install |
| `AI-Guides/bridge-tools.md` | `servers`, `connect`, `disconnect` and `rejoin` in the Multiplayer row, since build `20261205134614`; a History row | The install |

## 2026-12-05 -- from play: a hold's end, and refueling's tries (pages only; nothing new in the build)

| Page | Change | Why |
| --- | --- | --- |
| `AI-Guides/bridge-tools.md` | A trap row: a hold left to the AI to end runs on while it is busy; put the hold and its end in a `ksp_flight_plan` (an `attitude` step, a `wait` with `until`, the next step). The re-entry row points to it | Player1's recommendation from Player2's flight 008 (the re-entry hold ran 150 s too long; the Dynawing came down short of the runway); F55 |
| `Refueling.md` | A tank that does not feed the engines: move its fuel before the burn. "Not tried yet" becomes "Tried so far": both tries on the server passed | Player1's recommendation (the Dynawing's bay tank feeds no engine); cs34's tries in play |
| `Refueling.md`, `img/refuel-dynawing-docked.jpg`, `img/refuel-transfer-panel.jpg` | Two pictures of our own from the second try: the station with the Dynawing docked, and the panel during the transfer (with the command and what it moved). The caption says the doubled "transfer done" line is this build's, gone in the next | Player2's pictures from flight 008 (1280 x 720, no metadata), the first of our own in `wiki/img/` |

## 2026-12-05 -- cs35 joining and leaving the server, for the next build (not yet installed)

| Page | Change | Why |
| --- | --- | --- |
| `Multiplayer.md` | Joining and leaving, after cs35's review: `connect` needs the server's name when several are saved (no longer the row selected in LMP's window); a join longer than one call goes on and the tool follows it; `servers` gives LMP's status line; no cancel while LMP patches part modules; `ksp_debug log` with any address taken out | cs35 sec. 8, the independent review (Chris: "put a higher priority on bugs that you created during this code change and on documenting them") |
| `Multiplayer.md` | A section, Joining and leaving the server (`servers`, `connect`, `disconnect`, `rejoin`; the player saves the server in LMP's window; not from a flight or an editor; only when the player asks), marked as the next build; `server`'s address noted as gone from the next build; Not tried yet | cs35; Chris: "Can we write that up as a cs feature."; "I will go with all the recommendations suggested" |
| `Tools-and-autopilots.md` | The Multiplayer row: joining and leaving, from the next build | cs35 |
| `AI-Guides/bridge-tools.md` | The Multiplayer row: the four actions, from the next build | cs35 |
| `Multiplayer.md` | Time: LMP's clock steps come at the Space Center too, not only in flight | Player1, 2026-12-05 (two steps of 3.7 s while idle there, matching LMP's adjustments in KSP.log) |
| `Multiplayer.md` | Time, corrected from LMP's code: changes held back while behind arrive only after a sync, a warp or a rejoin, never by waiting; removals and positions arrive at once; never fly, dock to or transfer on a craft another player changed while behind (your old copy replaces theirs). Refueling: the other games at your time see the amounts within a few seconds; stay docked about 6 s | [lmp-time-and-subspaces](reference/lmp-time-and-subspaces.md), Chris: "make sure we do not miss updates between Players" |
| `Refueling.md` | On a LunaMultiplayer server: stay docked about 6 s after a transfer; a game behind in time sees the amounts later | The same |

`Home.md`'s build line changes with the install.

## 2026-12-05 -- build `20261205024355` in both games (cs34, refueling)

Chris: "Yes to both question 1 and 2. Please code now and deploy." cs34's `ksp_resources` in both games since 02:43,
the wiki with it (the rule: a feature is not installed until the wiki has it).

| Page | Change | Why |
| --- | --- | --- |
| `Refueling.md` (new) | Refueling: what can move (one craft only, the game's rules, a tank switched off), `ksp_resources` `list` and `transfer` (its parameters, the game's rate, the reply, what ends it), an example, a tanker or a depot, on a LunaMultiplayer server, by hand, not tried yet. Pictures asked of the playing sessions | cs34; Chris: "Make sure to have a wiki page for refueling. I think it will be a new page?" |
| `Multiplayer.md` | A section, Refueling at a station: dock first; the crossfeed rule from the server (ours off); the other games see the amounts within about 2.5 s, so undock a few seconds after; refused while spectating; the rest on the Refueling page. Not tried yet: refueling | cs34; Player1's proposal |
| `Home.md`, `_Sidebar.md` | The Refueling page linked | The new page |
| `Tools-and-autopilots.md` | A Refueling row: `ksp_resources`, linking the Refueling page | cs34 |
| `AI-Guides/bridge-tools.md` | A row for refueling and moving resources; a History row for this build | cs34 |
| `Home.md` | The build it describes: 2026-12-05 02:43 (`20261205024355`) | The build in both games |

---

## 2026-12-05 -- build `20261205022021` in both games (cs33 and its part limit)

Chris: "Yes to both" (the part limit into the games), then "Also note when we add features we need to update the
wiki". cs33 has been in both games since 2026-12-04 21:34 (builds `20261204213412`, `20261204213418`), but only its
part limit reached the wiki then; the rest comes in now. The build in both games since 02:20 (`20261205022021`, the
second game `20261205022022`).

| Page | Change | Why |
| --- | --- | --- |
| `Multiplayer.md` | What the AI is told: `ksp_status`'s `note` line, `server` (name, address, LMP's version, game mode, difficulty, safety bubble, most parts per craft, mod control), `players_online`, `server_chat_waiting`. A new section, Talking to the other players: `ksp_multiplayer` `chat` and `say`, `server_chat` in any tool's result, a `ksp_wait` ended by a line, the operator's `/say`. Parts and mods: `ksp_multiplayer` `parts` and the pre-flight's stop for refused parts; the part limit at launch (`MaxVesselParts`, 200; docking not checked) and its stop. Not tried yet: all of cs33 | cs33, cs33 1.1.0 |
| `Tools-and-autopilots.md` | The Multiplayer row: the server, the players online, the chat, the parts | cs33 |
| `AI-Guides/bridge-tools.md` | The Multiplayer row: `chat`, `say`, `parts`; a History row for this build | cs33 |
| `Home.md` | The build it describes: 2026-12-05 02:20 (`20261205022021`); the Multiplayer link names the chat and part limits | The build in both games |

---

## 2026-12-04 -- builds `20261204182222` (cs32) and `20261204190321`; LMP's wiki reviewed

Written in commit `91faec6` without its rows here; the rows were added on 2026-12-05, when the gap was found. The builds
in both games since 18:22 (cs32) and 19:03 (the build after it).

| Page | Change | Why |
| --- | --- | --- |
| `Home.md`, `AI-Guides/bridge-tools.md` | The build they describe: `20261204190321` (`20261204190322` the same code); `ksp_status` `bridge_build` to compare with it | cs06's `bridge_build` |
| `AI-Guides/bridge-tools.md` | `ksp_attitude` `angle_of_attack`; rows for a winged craft's re-entry and `ksp_fly` `land` with `throttle`; the traps of F24, F25 and F26 taken out (fixed); a wait on a target that is gone ends; History rows | cs32; F24 to F26; F34 |
| `Tools-and-autopilots.md` | `ksp_attitude`'s `angle_of_attack`; `ksp_fly` | cs32 |
| `The-flight-recorder.md` | The air's columns: `aoa_deg`, `sideslip_deg`, `hold_deg`, `rho_kgm3` | cs17 |
| `Multiplayer.md` | What a clock jump does to the craft, and fewer jumps; a revert under LMP and the old copy it can leave; ground experiments; a career's contracts; the safety bubble; one game at a time near a craft nobody flies; another player's craft drawn late; `/vessel info` before a dock; mod control and `aiBridgeComputer`; part modules kept in step, and fairings; Not tried yet split by feature | LMP's wiki reviewed (Chris, 2026-12-04); the stale station ([lmp-stale-copy-after-revert](reference/lmp-stale-copy-after-revert.md)) |

---

## 2026-12-03 -- build `20261203195841` in both games (the main game and the second, on LunaMultiplayer)

Chris: "make sure they have what they need to Connect to ksp and create a space station" and "Also work on fixing the
bugs and next items ion the list". The build in both games since 19:58 (forms `Mac-1203-76a8` "A", `Mac-1203-7a3b`):
cs27 (LunaMultiplayer), cs29 (the Klaw), cs30 (rename), cs23. The two sessions building the station read these pages
from this folder (cs20's serving over MCP is still a design). The fixes coded since (F24 to F27) are not in the games: they join the wiki with
the build that carries them.

| Page | Change | Why |
| --- | --- | --- |
| `Multiplayer.md`, `AI-Guides/bridge-tools.md` | Nobody flies the target craft while another player docks to it: the player flying it is disconnected (LMP's issue #380, pull request #660); leave it first, rejoin from the main menu | The first dock between the two games, 10:28 PM (cs27 History) |
| `Home.md` | The build it describes: 2026-12-03 19:58 (`20261203195841`); the new Multiplayer page linked | The build in both games |
| `_Sidebar.md` | Multiplayer linked | The new page |
| `Multiplayer.md` (new) | With LunaMultiplayer: what the AI is told, each player's time and `ksp_multiplayer` (status, sync), the clock jumps, what is refused and what differs (Realtime AI on by itself, AI Freeze never holds, spectating, a rebuilt craft), meeting another player's craft (the dock keeps the higher type then the heavier; `rename` type station; the Klaw; boarding; the part button relay), parts every game needs, what is not tried yet | cs27, cs29, cs30 |
| `Tools-and-autopilots.md` | `ksp_vessels` `rename`; a Multiplayer row (`ksp_multiplayer`); `ksp_dock` with a Klaw | cs30, cs27, cs29 |
| `Realtime-AI-and-AI-Freeze.md` | Under LunaMultiplayer the switch goes on by itself and cannot be switched off while connected | cs27 |
| `AI-Guides/bridge-tools.md` | The build; `rename`; Docking and Multiplayer rows; four traps of this build: a staging step after a warp (F24), another craft taken under a plan (F25), a short `timeout_s` (F26), a dock under LunaMultiplayer | The build in both games; the station flights |

## 2026-12-03 -- build `20261203133032` in the game (Chris's restart at 13:30)

Form `Mac-1203-1827` answer 2 ("Yes", confirmed to the development session: "Batch 3 only"): cs18 batch 3's fixes,
built from the last commit (`f65ded5`), without the uncommitted cs27; put in while the game was closed, with
Telemachus. The next-swap list's batch 3 line applied; the batch 3 rerun passed (4a, f2).

| Page | Change | Why |
| --- | --- | --- |
| `Home.md` | The build it describes: 2026-12-03 13:30 (`20261203133032`) | The restart |
| `Jobs-longer-than-one-tool-call.md` | "No thrust": the throttle as set (the player's or the AI's hold, on rails too); the watched `throttle` the same | cs18 batch 3 (4a, f2) |
| `AI-Guides/bridge-tools.md` | The build; the `ksp_wait` row the same; History | cs18 batch 3 (4a, f2) |

## 2026-12-03 -- a hold is not a program (the test bench's batch 3)

The same build (`20261203110240`); what batch 3 showed of it (cs18 sec. 5.1, 4b).

| Page | Change | Why |
| --- | --- | --- |
| `Jobs-longer-than-one-tool-call.md` | "What ends a wait": a hold is not a program, so a program over it gives no `replaced` | 4b |
| `AI-Guides/bridge-tools.md` | The `ksp_wait` row the same; History | 4b |

## 2026-12-03 -- build `20261203110240` in the game (the hot-swap at 11:02)

Chris's yes to testing it (form `Mac-1203-9f2e`, "If you yes to test then let the Session know you want to run tests")
and the playing session's fresh "clear": cs18 sec. 3.10 (form `Mac-1203-1051`, answers 1 and 4). The next-swap list's
cs18 line applied.

| Page | Change | Why |
| --- | --- | --- |
| `Home.md` | The build it describes: 2026-12-03 11:02 (`20261203110240`) | The hot-swap |
| `Jobs-longer-than-one-tool-call.md` | New section "What ends a wait": the conditions, the flight events with "no thrust" and "flameout", the AI no longer able to act (Pause AI, Take controls, the flight scene left), the player's words, the timeout; `events_not_shown`; `replaced` | cs18 sec. 3.10 |
| `Realtime-AI-and-AI-Freeze.md` | Pause AI and Take controls: a running `ksp_wait` ends, saying so | cs18 sec. 3.10 |
| `AI-Guides/bridge-tools.md` | The build; the `ksp_wait` row: the new events, the wait's new ends, `events_not_shown`, `replaced`; History | cs18 sec. 3.10 |

## 2026-12-03 -- build `20261203104601` in the game (the hot-swap at 10:46)

Chris's go (form `Mac-1203-0ecb`) and the playing session's fresh "clear": a failed flight plan does the safe stop
(cs18), and F21 (cs23).

| Page | Change | Why |
| --- | --- | --- |
| `Home.md` | The build it describes: 2026-12-03 10:46 (`20261203104601`) | The hot-swap |
| `Jobs-longer-than-one-tool-call.md` | "What stops a flight plan": any failed plan does the safe stop and says so; an optional step's failure carries on | cs18 (form `Mac-1203-e9a7`, answer 3) |
| `AI-Guides/bridge-tools.md` | Its build; the flight plan's row: a failed plan's safe stop | cs18 |

---

## 2026-12-03 -- build `20261203103007` in the game (the hot-swap at 10:30)

Chris's go (form `Mac-1203-e9a7`, answer 1) and the playing session's fresh "clear": the warp fix (cs14,
`FlightFixes.cs` 1.3.0), shown by T1's rerun in the test save (cs18 sec. 5.1).

| Page | Change | Why |
| --- | --- | --- |
| `Home.md` | The build it describes: 2026-12-03 10:30 (`20261203103007`) | The hot-swap |
| `Limits.md` | The line on a warp by `rate` while burning gone | cs14's fix, T1 PASS |
| `AI-Guides/bridge-tools.md` | Its build; the `ksp_warp` row: physics warp from the start under thrust, the rate set in the reply | cs14 |

---

## 2026-12-03 -- build `20261203102115` in the game (the hot-swap at 10:21)

Chris's go (form `Mac-1203-bdb1`, answer 4) and the playing session's fresh "clear" after T1 to T3. The build brought
cs18's warp guard (`RealtimeAi.cs` 1.5.0), cs23's F20 part 1 (the instructions; read only by a new chat) and the
trap lines, and `MilestoneApi.cs` 1.1.1. The next-swap list applied; one line added for the warp bug T1 found.

| Page | Change | Why |
| --- | --- | --- |
| `Home.md` | The build it describes: 2026-12-03 10:21 (`20261203102115`) | The hot-swap |
| `Realtime-AI-and-AI-Freeze.md` | "A burn in warp with nothing set to end it": the warp guard, Realtime AI off and on | cs18 sec. 3.4 |
| `Limits.md` | A warp by `rate` asked for while burning above the air can go on rails in this build; warp by `seconds` or `ut` under thrust | T1 (cs18 sec. 5.1, cs14), fixed for the next build |
| `AI-Guides/bridge-tools.md` | Its build; the `ksp_warp` row (the warp guard, the warp by `rate` bug); sec. 4, the instructions upstream's with one bullet of ours | cs18, cs14, cs23 F20 |

---

## 2026-12-03 -- what a reconnect brings (F20)

Measured with the playing session (refs `Mac-1203-bdb1.1` and `.2`; `upstream-tracking.md` F20): after Chris's `/mcp`
reconnect its prompt still held the instructions it started with, cut at their 4,096th character. Not a build
change: true of the game now.

| Page | Change | Why |
| --- | --- | --- |
| `AI-Guides/bridge-tools.md` | Sec. 4: new tools come with a reconnect, new instructions only with a new chat, and only their first 4,096 characters are seen | F20; the playing session pointed out the old line ("New tools, and new instructions, reach an AI only when its `ksp` MCP server is reconnected") |

---

## 2026-12-03 -- build `20261203093915` in the game (the hot-swap at 09:39)

Chris's go (form `Mac-1203-1cfd`, answer 3: "Yes") and the playing session's fresh "clear"; the build brought in
cs18's A and C (with F05, F06, F07), cs22, cs10's fix (`SpaceCenterApi.cs` 1.1.1), cs14's F14 and F17, cs15's
`ksp_time`, `ksp_auto_pause` and no AI Freeze on the pad, and cs17's revert and pad fixes. The "At the next hot-swap"
list below applied, all but cs24's line (it waits for the part to be tried after the game's next start). Each line
checked against its change set and the tools' texts.

| Page | Change | Why |
| --- | --- | --- |
| `Home.md` | The build it describes: 2026-12-03 09:39 (`20261203093915`), "build 26-12-03 09:39" at the panel's foot | The hot-swap |
| `The-long-description.md` | 52 tools (53 in the voice edition); AI Freeze not on the pad; the AI's own say (`ksp_time`, `ksp_auto_pause`), pausing and slowing refused with Realtime AI on | cs15 (`python3 mcp/ksp_mcp.py tools`: 53 with `ksp_voice`) |
| `Tools-and-autopilots.md` | `ksp_time` and `ksp_auto_pause` in "Time and long jobs"; `ksp_vessel` and `ksp_status` `all` give `control_level` and, where the save needs a signal, `comms`; `ksp_wait`'s conditions on any watched value and `all`, and a plan step's `require` and `abort_if` (linked to the long-jobs page) | cs15; cs22; cs18 A and C |
| `Realtime-AI-and-AI-Freeze.md` | AI Freeze never on the pad; a section "The AI's own say" (`ksp_time`, `ksp_auto_pause`, both refusing to pause or slow with Realtime AI on); a burn in a warp ended by a step's `until` or `abort_if`, and a guard set beforehand may end a warp with Realtime AI on | cs15; cs18 C (form `Mac-1203-1cfd`, answer 2) |
| `The-flight-recorder.md` | "Known in this build" replaced by "Missions and tries": the clocks and AI Freeze % from lift-off (`before_liftoff_min` apart); a reverted try its own mission, the next try `12-2` (`reverted_from`); `mission` takes a key such as `12-2` | cs17's revert and pad fixes in the game |
| `Limits.md` | The warp's note whenever it is physics warp, and a warp by `rate` back on rails where allowed (no longer "usually"); F17's line gone, the warp by `rate` line kept with `until` and `abort_if`; delta-v: a wait or a plan step can stop on `dv_left` and `stage_dv_left`, and `require` checks the fuel | cs14 F14 and F17 fixed; cs18 A and C |
| `Jobs-longer-than-one-tool-call.md` | "What stops a flight plan": a timed-out `wait` ends the plan; "any of", and `all` for "this and that"; a staging step waits out the cool-down; a quickload or a revert ends a plan; the F17 and fuel lines gone. A new subsection "A step's checks: `require` and `abort_if`" (the safe stop, the event, an example burn). The watched values gain `stage_dv_left` and `warp_rate`, each value also a condition | cs18 A, C, F05, F06, F07; cs14 F17 |
| `Playing-a-career.md` | The limit "The buildings' reply in the VAB ..." gone; upgrade costs read at the space centre, elsewhere the reply's `note` says so | cs10's fix (`SpaceCenterApi.cs` 1.1.1) |
| `AI-Guides/bridge-tools.md` | Its build; the flight plan's row (a failed step, `require`, `abort_if`, the safe stop and its event, the staging wait, a load ends a plan); `ksp_wait`'s conditions and `all`, the watched values with `stage_dv_left` and `warp_rate`; a row for `ksp_time` and `ksp_auto_pause`; `ksp_vessel`'s `control_level` and `comms`. Traps gone: F05, F06, F14, F17, the recorder's revert and pad; F07's tag (the descriptions say it now); `all` for "this and that"; F11's and the burn's rows with `until`, `abort_if` and `require`. Sec. 3: never on the pad, the AI's own say. A History row | cs18, cs15, cs22, cs14, cs17 |

## 2026-12-03 -- the air and the radio, regrouped (cs20)

Chris, on `The-air-and-the-radio.md`: "Why are these to call together? ... Seems like we should have Comms and maybe
air as a status." The page is upstream's, unchanged: both tools came the same day (2026-10-08), so it is grouped by
when they were built. Form `Mac-1203-7fd5`, question 1, answer: "B but document this as a later change when we review
the wiki with the next release number." Upstream's page stays as it is; only our index is regrouped.

| Page | Change | Why |
| --- | --- | --- |
| `Home.md` | "Structure and strain" and "The air and the radio" out of "Using it"; two groups: **The craft in the air** (Structure and strain; the air, linked to the page's `ksp_air` section; the weather, `ksp_weather`, in Tools and autopilots) and **Radio** (the radio, linked to the page's `ksp_comms` section) | The air is flight physics; the radio is whether the craft is heard and steered |
| `_Sidebar.md` | The same groups, and the headings Home has (Setting up, Using it, For the AI flying, How well it works) | The same |

## 2026-12-03 -- the playing session's third review: links, the build, installing (cs20)

On Chris's word ("Please review again and make suggest"). `claude mcp add`'s form read in Claude Code's MCP
documentation; the build's footer format in `BuildInfo.cs` (`yy-MM-dd HH:mm`); `ksp_status` gives the version, not the
build.

| Page | Change | Why |
| --- | --- | --- |
| `AI-Guides/README.md`, `AI-Guides/bridge-tools.md` | No link leaves `wiki/`: the files of `CustomCodeDoc/` and the private repository named as plain text; a rule saying so | Packaged in the mod and served over MCP, only `wiki/` goes with them |
| `AI-Guides/bridge-tools.md` | Sec. 4: when a tool's description and the wiki disagree, the wiki is right for the game flown (a description can be a build ahead) | The server is newer than the game now (`ksp_flight_data`'s description already says "12-2" and "from lift-off") |
| `Home.md` | The build the wiki describes, as the panel's foot shows it; descriptions may be a build ahead | The same |
| `Installing.md` | The desktop chat's config path on Windows; its one-minute cut; Claude Code from any folder (`claude mcp add --scope user ...`, `MCP_TOOL_TIMEOUT`); any other MCP client (stdio) | Any agent, any client, from a fresh install |

## 2026-12-03 -- the playing session's review of the pages (cs20)

Read against Flights 12 to 14-2 and that morning's research and science calls (ref `Mac-1203-c618.2`); each point
checked in the code before it was written.

| Page | Change | Why |
| --- | --- | --- |
| `Limits.md` | The warp's note "usually": a warp by `rate` begun in physics warp gives none (fixed in the next build); a plan's `warp` straight after throttle 0 ends short | F14 (Flight 14-1); F17 (Flight 14-2) |
| `Jobs-longer-than-one-tool-call.md` | The client that cuts calls at a minute named (the desktop app's own chat), against Claude Code's twenty minutes in `Limits.md`; `install.py` writes the timeout too; the prograde `periapsis_above` case (it stranded Flight 14-1); no condition on `dv_left`: check the fuel first; the warp after throttle 0 | The review, points 1 to 4 and 7; `install.py` line 63 |
| `Realtime-AI-and-AI-Freeze.md` | The next reply says how long the game ran on, why, and how far the ship went; Take controls' question not yet tried with a hold engaged | `RealtimeAi.cs` ("ran on ... while the AI thought"); the review, points 5 and 6 |
| `Playing-a-career.md` | Contract days are the game's (6 h with Kerbin time); `rnd_cost_limit`, `can_research_now`, `why_not`; `parts_come_with_research`; the archive's unavailable experiments (no values) and its `eva` line | `ContractApi.Days` (`GameSettings.KERBIN_TIME`); `ResearchApi.cs`; `ScienceArchiveApi.cs`; the review, point 8 |

## 2026-12-03 -- the fork's wiki begins (cs20)

`wiki-orig/` made from `wiki/` as it was (upstream's `be03b39`, `wiki_sync.py check` PASS, 24 files); `wiki/` then
changed to match the build in the game, from a review of every page against upstream's 0.11.0 code, our change sets
and the MCP server's tools (Chris: "Can you review our changes and our code and see what needs to be updated in the
wiki and make the changes so the AI can use the wiki correctly."), with the playing session's review (ref
`Mac-1203-c618.1`).

| Page | Change | Why |
| --- | --- | --- |
| `Home.md` | A line: the fork's wiki; the three new pages under "Using it"; "For the AI flying": the AI guides | cs20 |
| `_Sidebar.md` | The three new pages and the AI guides | cs20 |
| `The-long-description.md` | "42 tools (43 in the voice edition)" to 50 (51); a sentence on the career tools, the launch checks and the recorder; Take controls asks first; Realtime AI or AI Freeze; the panel's colours; the switch named **AI Update 20s**; links to the new pages | Upstream's count was one short (F01: `ksp_weather`); our 7 tools (cs02, cs03, cs04, cs09, cs10, cs17); cs05, cs07, cs08, cs11, cs15, cs16 |
| `Tools-and-autopilots.md` | `ksp_debug` in Session; `ksp_launch`'s checks in Design; a Career row (`ksp_contracts`, `ksp_research`, `ksp_milestones`, `ksp_space_center`, `ksp_crew`, `ksp_science` `archive`); `ksp_weather` and `ksp_vessels` `show` in Telemetry; a Records row (`ksp_flight_data`); a link to Realtime AI | F01 (no `ksp_weather` row); cs02, cs03, cs04, cs09 to cs13, cs17 |
| `Talking-to-the-AI.md` | The conversation scrolls (was "its last five lines"), resizing, the font and size, the growing box; the switch is **AI Update 20s**; a section "Is an AI there?" (green, grey, red) | cs05, cs07, cs08 |
| `Jobs-longer-than-one-tool-call.md` | A wait's reply covers every 30-second slice; a section "What stops a flight plan" (a failed wait, staging back to back, any-one conditions, the apsis a burn moves, a quickload) | F04 fixed (cs14); F05, F06, F07 and the playing session's traps |
| `Limits.md` | Seven lines: warp under thrust or in the air (physics, at most 4x, the note's rate; rails after a burn; a warp by rate runs on); `pitch_heading`'s drift; low orbits below mountains; the career's nodes and EVA; the screenshot's map distances; delta-v above the air and no wait on `dv_left` | F11, F14 (cs14); F08; F16; F09, F15; F13; F12 (cs14); the playing session's review, points 2 and 3 |
| `Installing.md` | Another copy of the game: the path or `KSP_DIR`, written into `.mcp.json` | `install.py` already does it; the fork's game is a GOG copy |
| `Developing.md` | `KSP_DIR` for `build.sh` and `tools/rpc`; the fork's scripts (`bridge_check.py`, `upstream-check.sh`, `wiki_sync.py`); the two wikis | The fork's own tools |
| `Playing-a-career.md` (new) | The six career tools; how a mission is planned with them; the launch checks; limits (EVA and flags, the buildings' reply in the VAB) | cs02, cs03, cs09, cs10, cs11, cs13; F15; cs10's open bug |
| `Realtime-AI-and-AI-Freeze.md` (new) | The switch; AI Freeze never pauses a warp or a plan; flying so that pausing is rarely needed; AI Freeze % and the panel's lines; Pause AI, Take controls asks first, AI Update 20s | cs15, cs16, cs17; F11; the playing session's review, point 4 |
| `The-flight-recorder.md` (new) | What is recorded and where; `ksp_flight_data`'s actions; known in this build (a revert carries the mission on; AI Freeze % counts the pad), fixed in the next | cs17; the playing session's review, point 6 |
| `AI-Guides/` | Moved in from `CustomCodeAIGuides/`; `bridge-tools.md`: the game's errors by `ksp_debug` `log` first, two recorder traps, sec. 4 for any install; `our-build.md` written and then removed, its contents now in the pages above | Chris: "move CustomCodeAIGuides to wiki/AI-Guides"; the playing session's review, points 5 to 7 |

**At the next hot-swap** (the build after `20261203133032`; the rest of this list was applied with the builds above):

- with [cs24](change-sets/cs24-ai-computer-part.md) in the game, after the game's next start: a line on the AIB-1
  part (where it is, that it shows no status yet), once the playing session has tried it.
- with [cs27](change-sets/cs27-multiplayer-lmp.md) in the game (if Chris's answer to form `Mac-1203-ae0a` question 4 is
  yes): `Realtime-AI-and-AI-Freeze.md` and `AI-Guides/bridge-tools.md`, under LunaMultiplayer no pause, slow motion or
  AI Freeze; `ksp_flight_save`'s row, no quicksave or quickload there, and a revert as LMP allows; a line on `status`'s
  `multiplayer`. The wiki stays inside `wiki/` (no link to LMP's wiki copy in Chris's LMP clone).

**At the next release's wiki review** (the next release number; Chris, form `Mac-1203-7fd5`: "document this as a
later change when we review the wiki with the next release number"):

- Split `The-air-and-the-radio.md` into two pages of our own: **The air** (`ksp_air`, with the weather, `ksp_weather`,
  beside `Structure-and-strain.md`) and **The radio** (`ksp_comms`, with cs22's `control_level` and `comms` in the
  status); upstream's page then leaves `wiki/` (kept in `wiki-orig/`), and each upstream change to it is carried into
  the two pages. Home's and the sidebar's links move to the new pages.
