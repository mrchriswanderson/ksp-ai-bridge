---
name: cs34-resource-transfer
description: Change set cs34 -- refueling from the bridge -- ksp_resources lists a craft's resources by the craft each part came from and moves fuel (or any resource the game lets move) between its tanks as the game's own In/Out buttons do, at their rate and under their rules, so an AI can refuel a visitor docked to a station; with what LunaMultiplayer does with the amounts
metadata:
  status: current
  owner: Chris
  written: 2026-12-05
---

# cs34 -- Refueling: moving resources between a craft's tanks

**What this is.** A design for a new tool, `ksp_resources`, that moves fuel, oxidizer, monopropellant, xenon,
electric charge or ore between the tanks of the craft being flown, as the game's own transfer buttons do. A visitor
docked to a station is part of one craft with it, so this is how an AI refuels at a station.

**What this is not.** Not a way to move resources between two craft that are not joined: the game has none, so a
tanker docks first. Not instant: the game's rate, as a player at the buttons. Not crew transfer, and not ISRU (the
drills and converters are part modules, which `ksp_part_action` already reaches).

| | |
| --- | --- |
| **Change set** | `cs34` |
| **Status** | `IN PROGRESS` (2026-12-05): coded on Chris's word ("Yes to both question 1 and 2. Please code now and deploy"); both variants compile; `bridge_check.py --offline` 1.30.0 passes (PASS 32, WARN 1), 3 markers. **In both games** since 2:43 AM, both closed (dev build `20261205024355` in each; both playing sessions' "clear" first); not tried yet |
| **Touches** | Ours: `src/AIBridge/Api/ResourceApi.cs` 1.0.0 (new: `resources`, `resource_transfer`, `resource_stop`, and the transfer moved each frame), `src/AIBridge/Api/RealtimeAi.cs` 1.8.0 (calls its tick each frame), `src/AIBridge/Api/Multiplayer.cs` 1.6.0 (`resource_transfer` refused while spectating), `CustomCodeBuildScripts/bridge_check.py` 1.30.0. Upstream's: `src/AIBridge/Api/Registry.cs` (1 marker), `mcp/ksp_mcp.py` (2: the tool `ksp_resources`, its line for the panel) |
| **Depends on** | None. Uses cs27 (LunaMultiplayer seen, spectating refused) where it is installed |
| **Upstream** | Could be offered: upstream has no resource transfer |
| **Related** | [cs27](cs27-multiplayer-lmp.md) and [cs33](cs33-multiplayer-server-chat-and-parts.md) (multiplayer), [cs29](cs29-klaw.md) (a craft held by a Klaw is one craft too), [cs30](cs30-vessel-name-and-type.md) (the station kept at a dock) |

## 1. Why (Chris and the playing sessions, 2026-12-04 and 2026-12-05)

- Player1, from the station ideas Chris asked both playing sessions for: "a resource transfer tool". Player2 proposed a
  propellant module at the station (monopropellant, and liquid fuel with oxidizer) to refill visitors: flight 005 ran
  its monopropellant low, and the Dynawing's landing plan wants 300 units left after the de-orbit burn. No tool moves
  resources: while docked, a visitor's RCS draws the station's monopropellant, but its own tanks are as empty as
  before once it undocks. Player1's recommendation: "yes, in a later build", once the station's depot exists.
- Chris asked Player1 whether the wiki's Multiplayer page has a guide to refueling at a station (it has none); Player1
  then proposed a "Refueling at a station" section for it (sec. 6).
- Chris: "Is refueling done and what cs is it part of?", "Is refueling in the Bridge code or the LMP?" (neither: the
  game's own buttons, sec. 2; LMP only sends the amounts, sec. 3), then "So can we create a new cs for refueling in KSP
  AI Bridge?"

## 2. What the game does (read in its code, 2026-12-05)

The tank's In/Out buttons in its right-click window are `UIPartActionResourceTransfer`, an item of the part's window,
not a part module's event (so `ksp_part_action` cannot press them, as Player1 thought).

| What | In the game's code |
| --- | --- |
| **The move** | `UIPartActionResourceTransfer.UpdateItem`, each frame while a button is on: the amount for this frame is the receiving tank's `maxAmount / 20`, shared among the giving tanks (`transferFraction`), times the game seconds since the last frame (`Planetarium.GetUniversalTime() - lastUT`); limited by what the giver has and the room in the receiver; then `Part.TransferResource` out of one and into the other. **A full tank in 20 game seconds.** It stops by itself when the receiver is full or the givers are empty (`FlowStop`) |
| **When the buttons show** | `UIPartActionController.ShowTransfers`: two or more part windows open; in a career, the Research and Development building upgraded at least once (`GameVariables.UnlockedFuelTransfer`: its level above 0.2; sandbox always); both parts hold the resource; and, with the game's "Resource transfer obeys crossfeed rules" on (`GameParameters.AdvancedParams.ResourceTransferObeyCrossfeed`, off by default), only between parts that can crossfeed (`Part.CanCrossfeed`) |
| **Which resources** | `UIPartActionWindow.SetupResourceControls`: only a resource whose `resourceTransferMode` is not `NONE`. In the stock resource file `NONE` are `SolidFuel` and `Ablator`; liquid fuel, oxidizer, monopropellant, xenon, electric charge, ore and EVA propellant can be moved |
| **The player's controls** | `OnBtnIn`, `OnBtnOut`: with `transferRequiresFullControl` (off by default), refused while the controls are locked (`InputLockManager`) |
| **Only within one craft** | A window belongs to one part; the parts must hold the resource; nothing moves between craft that are not joined. Docked or held by a Klaw, two craft are one |

## 3. What LunaMultiplayer does (read in its code, 2026-12-05)

- **Nothing to the transfer itself.** It does not patch the buttons or `Part.TransferResource`.
- **The crossfeed rule comes from the server**: at the connection the game's `ResourceTransferObeyCrossfeed` is set to
  the server's `ObeyCrossfeedRules` (`MainSystem`). Our server has it off (checked by a count, the file unread), so
  any two tanks of the joined craft can trade.
- **The amounts go out from the game that flies the craft**, every 2.5 s (`VesselResourceSystem`, `SendVesselResources`:
  the flown craft, loaded, not while spectating), and the other games apply them to their copies. So the player who
  moves fuel flies the joined craft (only they can), and the other games see the new amounts within about 2.5 s.
- **Undock after the next update**: an undock sends the whole craft again, with the amounts it has then; waiting a
  few seconds after the transfer ends makes sure the server has them.

## 4. What the bridge will do

`ksp_resources` (the flown craft only):

| Action | What |
| --- | --- |
| `list` (default) | Each resource: the craft's total, its room left, and whether it can be moved (the game's transfer mode). The same **by the craft each part came from** before a dock, as the game keeps it at each docking port (`ModuleDockingNode.vesselInfo`: name, type, its root part), so a visitor and the station are told apart: "Dynawing: LiquidFuel 120 of 1,440". With `resource`, each tank holding it: the part's id and title, amount and capacity. Whether the save obeys the crossfeed rules for transfers, and in a career whether transfer is unlocked |
| `transfer` | `resource` (a name, or several, each moved on its own: `["LiquidFuel", "Oxidizer"]`); `from` and `to`: parts (ids or titles, as `ksp_vessel_parts` and `list` give them) or a craft of origin (`from_craft`, `to_craft`, as `list` names it); `amount` in units (left out: as much as fits, until the receivers are full or the givers empty); `leave`, a reserve kept in the givers, in units or a share of their capacity (`"50%"`; Player1's note, for the station's rules such as "the service tank keeps at least half for the trip home"). Checked first by the game's rules (sec. 2), refused with the reason. Then it runs in the game by itself, at the game's rate (each receiving tank at most a twentieth of its capacity per game second, from every giver in step). The reply says what will move and about how long it takes. A flight event at the end ("transfer done: LiquidFuel 1,200 from Station Depot to Dynawing"), which ends a `ksp_wait` that stops on events; the panel shows it |
| `stop` | Ends a running transfer; what moved so far stays where it is |

**Refused**, each with its reason: parts not in the flown craft ("dock first"); a resource the game will not move
(`SolidFuel`, `Ablator`); parts that cannot crossfeed, when the save's rule asks it; a career before the R&D upgrade;
the AI paused in the panel (as every command); spectating under LMP; a second transfer while one runs (stop it
first); a rails warp. A tank whose flow the player has switched off in its window is left out, and the reply says so.
**Stopped**, with a flight event: Pause AI pressed, another craft taken, a rails warp, its tanks gone from the craft.
`stop` is allowed even with the AI paused.

**Time warp**: the transfer runs at 1x and in physics warp (the game's seconds, as the buttons). A rails warp stops it
with an event, and none starts on rails: one step of a rails warp could move a tank's worth at once. A long frame
counts as 1 s at most.

**Under LMP**: the reply adds "the other players see the new amounts within about 2.5 s; undock a few seconds after
the transfer ends".

**Decisions:**

- **The game's rate, not instant.** It is what a player at the buttons does, nothing more; LMP sees the amounts
  change as it would for a player.
- **By the craft a part came from**, because after a dock a visitor's tanks are parts of the station: "fill the
  Dynawing from the depot" is the common case, and part ids are hard to pick by hand.
- **A new tool, not `ksp_part_action`**: the buttons are not part-module events (sec. 2).
- **Not a program**: a transfer runs beside an autopilot program or a hold, as a player's transfer does; one transfer
  at a time.
- **The game's own call** (`Part.TransferResource`), each frame on the main thread, as `UpdateItem` does (into the
  receiver, then out of the giver); no part window opened. The givers give in step, each its share of what they hold.
- **`leave`** (Player1's note, 2026-12-05): a reserve in the givers, so a station's rule is one setting, not sums
  from `list` each time.
- **The tick from `RealtimeAi.Tick`** (ours, run each frame), not a line in upstream's `BridgeHost.Update`.

**Not taken:** a transfer between craft that are not joined (the game has none); instant transfer; crew transfer (the
game's own, a separate matter); a step of `ksp_flight_plan` (later, if asked).

**A bug found in play** (Player2, flight 008, 2026-12-05): the panel printed "transfer done" twice in the same
second. The panel shows every flight-log line as the game's news (`PanelLook.TakeNews`), and `End` also wrote the same
line as a panel note. Fixed in `ResourceApi.cs` 1.0.2: the note is kept in the bridge's activity record only
(`Note(text, false)`). The same double was in cs27's clock-jump and sync lines and in cs35's join and leave lines,
fixed with it. Not installed yet.

**Known limits** (the independent review, 2026-12-05; minor, documented rather than changed for now):

- **`amount` and units in `leave` count per resource.** With `resource: ["LiquidFuel", "Oxidizer"]`, `amount: 100`
  moves up to 100 units of each, and `leave: 50` keeps 50 units of each in the givers, not 100 or 50 in all. A share
  (`leave: "50%"`) is of each resource's own capacity, so it reads the same either way.
- **The panel's "Take controls" does not stop a running transfer.** It ends the AI's programs and holds; a transfer
  is not a program (above), so it goes on until done, `ksp_resources stop`, or one of its own stops (sec. 4: Pause AI
  pressed, another craft taken, a rails warp, its tanks gone).
  The player stops one with the game's own part window, as for a transfer they started there. Whether "Take
  controls" should stop it too is a question for Chris with the next cs34 change.

## 5. How it will be tried (on Chris's word, after the install)

| # | Try | Expected |
| --- | --- | --- |
| 1 | Single-player sandbox, a craft with two liquid-fuel tanks: `list`; `transfer` LiquidFuel 100 from one to the other | The amounts change at about a twentieth of the receiver's capacity per second; "transfer done"; the totals unchanged |
| 2 | `transfer` with no `amount` | Stops when the receiver is full or the giver empty, whichever first |
| 3 | `transfer` SolidFuel | Refused: the game does not move it |
| 4 | Two craft docked (a tanker and a core): `list` names both; `transfer` by `from_craft`, `to_craft`; then undock | The visitor keeps the fuel after the undock |
| 5 | The save's "obeys crossfeed rules" on, two tanks that cannot crossfeed | Refused with the rule named |
| 6 | A career with the R&D building at its first level | Refused, as the game hides its buttons |
| 7 | `stop` halfway; a rails warp during a transfer | Ends at once, the moved part kept; the warp ends it with an event |
| 8 | Under LMP, the joined station flown: a transfer, then the other game's `ksp_vessel_parts` | The other game's copy shows the new amounts within about 2.5 s; spectating: refused |

**Tried so far** (in the game, under LunaMultiplayer):

| When | Try | What happened |
| --- | --- | --- |
| 2026-12-05 4:26 AM | Like 4 and 8, on the station itself: Player1, flight 006 try 03, Station Core (69 parts) just after Power Module B docked; `transfer` MonoPropellant `from_craft` "Station Fuel Pod" `to_craft` "Station Power Module B" `leave` "580" | "will_move 6, reserve_kept 580", done in about 1 s ("the givers are down to the reserve kept"); the pod 586 to 580, Power Module B 91.9 to 97.9, the station's total 999.7 before and after. The server's copy (read by the development session against the 4:25 backup, tank by tank): the pod's RCSTank1-2 585.979 to 580.000, Power Module B's RCSFuelTank 91.915 to 97.894, the four other tanks unchanged, total 999.692: `from_craft`, `to_craft`, `leave` and the sync to the server all right. **Passes.** The other game's own copy not read (Player2 was at the Space Center); the undock part of try 4 not done |
| 2026-12-05 5:00 AM | Try 4 in full, between craft: Player2, flight 008, its Dynawing (98 parts) docked to the pod's lower port (Station Core 167 parts); `transfer` MonoPropellant `from_craft` "Station Fuel Pod" `to_craft` "Dynawing" `leave` "50%"; then the undock | 205 units in 2 game s: the pod's FL-R750 580 to 375 (half its 750 kept), the Dynawing's six tanks filled in proportion to their room (+205.000 in all), the total 2,695.689 before and after, the same in Player2's game and the server's copy (tank by tank against the 4:59 backup). After the undock: the station 794.692 (999.692 less 205), the Dynawing 1,898.657 (less its RCS back-off): the visitor keeps the fuel. LMP's resource copy after the dock was current too (Player2's game and the server agreed before the transfer). **Passes.** One bug: the panel printed "transfer done" twice (below) |

## 6. Wiki (with the install)

- `wiki/Refueling.md`, a page of its own (Chris: "Make sure to have a wiki page for refueling. I think it will be a
  new page?"): what can move, `ksp_resources` `list` and `transfer`, an example, a tanker or a depot, on a server, by
  hand. Pictures of the station and of the shuttle being refueled asked of both playing sessions (Chris: "Ask the
  Player1 and Player2 to get a picture of the station and refueling the shuttle for the wiki page"), for `wiki/img/`.
- `wiki/Multiplayer.md`: a section **Refueling at a station** (Player1's proposal, 2026-12-05): fuel moves only within
  one craft, so the tanker docks first; our server ignores the crossfeed rules (`ObeyCrossfeedRules` off), so any two
  tanks of the joined craft can trade; the player who flies the joined craft moves the fuel, and the other games see
  the amounts within about 2.5 s; undock a few seconds after the transfer ends; `ksp_resources`, or the tanks' In/Out
  buttons by hand.
- `wiki/Tools-and-autopilots.md` and `wiki/AI-Guides/bridge-tools.md`: a row for `ksp_resources`.
- `wiki/Home.md`'s build line; the rows in `CHANGELOG-wiki.md`.

## 7. Steps, on Chris's word

1. The modding guides first (the sessions repository's `kspmod/`, on resources and part windows), and their
   deviations in [`reference/modding-guides.md`](../reference/modding-guides.md).
2. `list`, then `transfer` and `stop`; compiled in both variants; offline checks.
3. The install (games closed, both playing sessions' "clear" first) with the wiki of sec. 6.
4. Sec. 5's tries, single-player first, then under LMP.

## 8. Questions for Chris (answered)

1. Code it now, or after the station's depot is built? **Now** (Chris, 2026-12-05).
2. The game's rate (a full tank in 20 s), as recommended, or faster? **The game's rate** (Chris, 2026-12-05).

## History

| Date | Change |
| --- | --- |
| 2026-12-05 | Written, a design (Chris: "So can we create a new cs for refueling in KSP AI Bridge?"), from Player1's and Player2's station ideas and the game's and LunaMultiplayer's code. |
| 2026-12-05 | Coded (Chris: "Yes to both question 1 and 2. Please code now and deploy"), with `leave` (Player1's note); compiles; offline PASS 32. The wiki of sec. 6 written for the install. |
| 2026-12-05 | Installed in both games, 2:43 AM (`20261205024355`), games closed, both playing sessions' "clear" first; the wiki of sec. 6 with it. |
| 2026-12-05 | `wiki/Refueling.md`, a page of its own (Chris's word); the Multiplayer page's section shortened to link it; pictures asked of both playing sessions. |
| 2026-12-05 | The independent review of the cs34 and cs35 code: cs34 clean; two minor limits written down (sec. 4, Known limits): `amount` and units in `leave` count per resource; "Take controls" does not stop a transfer. |
| 2026-12-05 | First in-game try, under LMP on the station (sec. 5, Tried so far): Player1's monopropellant transfer with `from_craft`, `to_craft` and `leave`, confirmed at the server tank by tank. Passes. |
| 2026-12-05 | Try 4 in full on the server (Player2, flight 008: the pod to the docked Dynawing, `leave` "50%", then the undock): passes. A bug of ours found there, "transfer done" twice in the panel: fixed in `ResourceApi.cs` 1.0.2 (with the same double in cs27 and cs35); not installed. |
