---
name: cs40-eva-repair
description: Change set cs40 -- a kerbal on EVA repairing a broken part of another craft from the bridge, with no human click -- ksp_eva parts (the EVA-only buttons within reach, with what each needs), ksp_eva repair (the game's own repair event, after the bridge checks the engineer's skill, the repair kits and the range), ksp_eva fly part= reaching a named part by id and holding there (F67), and the status the agent needs to know when to press -- request #6 of cs39, on Chris's word
metadata:
  status: draft
  owner: Chris
  written: 2026-12-05
---

# cs40 -- EVA repair from the bridge

**What this is.** A design for an AI player to repair a broken part (a solar panel, an antenna, a radiator, a wheel)
on another craft with a kerbal on EVA, the whole way through the bridge: get the kerbal to the part and keep him
there, see that the repair is possible and what it needs, press the game's own Repair, and read the part's state after.
Today the last step needs Chris at the game window, and on 2026-12-05 it could not be done at all (the station's two
Gigantor XL panels are still broken).

**What this is not.** Not a cheat: the game's own `EventRepairExternal` runs, with its own rules (an engineer, repair
kits, the range); the cheat `CheatRepair` is never called. Not a new way to act on another player's craft: under
LunaMultiplayer the same locks apply as for a human player (sec. 5). Not cs37 (moving crew between seats).

| | |
| --- | --- |
| **Change set** | `cs40` |
| **Status** | `CODED, NOT TESTED` (2026-12-06): coded on Linux and compiled (`./build.sh check`), committed on `dev2/master-ksp-m0` on Chris's yes (form `linuxai01-1206-3e71`), not pushed; tests E1 to E6 not run yet (sec. 6). Sec. 8's questions answered "yes" by Player1's review; Chris's answers still open (form `linuxai01-1205-d012` Q6) |
| **Touches (planned)** | `src/AIBridge/Api/EvaApi.cs` (`parts`, `repair`, `status` additions), `src/AIBridge/Pilot/EvaControl.cs` (`fly part=` by id, the hold; F67), `src/AIBridge/Api/PartApi.cs` (a selector over a nearby craft's parts, shared with `repair`), `mcp/ksp_mcp.py` (the tool's text), the wiki's EVA page |
| **Who** | Design and code: Developer2 (Linux). Build and install into the Mac games: Developer1, on Chris's yes. Tests: the Linux headless KSP first (single player), then the test server, then Player2 on KSP Co-op |
| **Related** | [cs39](cs39-agent-feature-requests.md) sec. 10 request #6 (Player2); F67 in [upstream-tracking](../upstream-tracking.md) (`ksp_eva fly part=` holds nothing and ignores an id); [cs36](cs36-headless-master-ksp.md) sec. 4.1 (the master never switches to a craft) |

## 1. Why

- Chris, 2026-12-05: "did you see the request for having a capability to click the fix/repair for a Kerbal that is
  fixing anything in space? We need to have that feature so that AI agents can control and know when to press that, so
  we don't need a human in the loop."
- Player2's request #6 (cs39 sec. 10), from EVA 01 on KSP Co-op the same night: Bill (a level 5 engineer) went out to
  the Station Core's two broken Gigantor XL panels; `ksp_part_action` reaches only the flown craft's parts (with Bill
  flown, the station's are out of reach; with the station flown, the panel shows only the readout "Repair from EVA");
  `ksp_eva fly part=2271554345` ended "holding 1 m from Station Core" but nothing held him (he drifted to 74.5 m), and
  Chris, right-clicking the panel, saw no Repair button.

## 2. What the game does (read in KSP 1.12.5's code, `ksp-probe il:ModuleDeployablePart::EventRepairExternal`)

The Repair button on a broken part is the event `EventRepairExternal`, on `ModuleDeployablePart` (solar panels,
antennas, radiators: `deployState = BROKEN`) and on `ModuleWheelDamage` (wheels). It is a button shown to **another**
craft (`guiActiveUnfocused`) that must be a kerbal on EVA (`externalToEVAOnly`) within the event's `unfocusedRange` of
the part. When pressed, in order:

1. **Skill**: with kerbal experience on in the game's settings, the flown craft's `VesselValues.RepairSkill` must be at
   least 1 (an engineer's skill); otherwise a screen message and nothing else.
2. **An EVA kerbal**: `FlightGlobals.ActiveVessel.isEVA`, with an inventory (`KerbalEVA.ModuleInventoryPartReference`).
3. **Repair kits**: the inventory must hold enough `evaRepairKit` parts (`TotalAmountOfPartStored("evaRepairKit")`);
   the repair **uses them up** (`RemoveNPartsFromInventory`), then calls `DoRepair()`. Too few: a screen message
   (`#autoLOC_6006097`) and nothing else.
4. The part's state after `DoRepair()`: retracted (a panel is then extended by its own button or action group).

So EVA 01 had at least two reasons to fail: the range (sec. 1), and possibly no repair kits in Bill's inventory, which
nothing in the bridge shows today.

## 3. The design

### 3.1 `ksp_eva status` tells the agent when it can repair

Added for the kerbal flown: `trait` and `level`, `repair_skill` (the craft's `RepairSkill`), `repair_kits` (the
`evaRepairKit` count in the inventory), and `inventory` (the parts carried, by title). Added for nearby craft:
the broken parts within 50 m, each with its id, title, craft, distance from the kerbal and the range it needs.

### 3.2 `ksp_eva parts` -- the buttons within reach

`ksp_eva parts` (optional `target`: a craft's name; default every craft within 50 m) lists, for parts of other craft,
every EVA-only event the game would show (`guiActiveUnfocused`, `externalToEVAOnly`), with: the part's id, title and
state; the event's name; the distance from the kerbal to the part and the event's `unfocusedRange`; and `ready` or what
is missing (`too far: 3.4 m of 2.0`, `needs an engineer`, `needs 2 repair kits, has 0`). This is the agent's "is it
time to press" -- the point of Chris's "know when to press that".

### 3.3 `ksp_eva repair` -- press it

`ksp_eva repair part=<id or title> [target=<craft>]`:

- Refuses, with the reason and nothing pressed, when: the flown craft is not a kerbal on EVA; the part is not broken;
  the kerbal is out of range (the reply gives the distance and the range, and suggests `fly part=`); the skill or the
  kits fall short (the numbers); under LMP, the target craft is locked by another player (sec. 5).
- Otherwise invokes the part's own `EventRepairExternal` on the game's main thread, as the right-click button does,
  then replies with the part's state before and after, the kits before and after, and the game's screen message if it
  posted one.
- One part per call: no `all`, so a repair is always a decision about one part.

### 3.4 `ksp_eva fly part=` reaches the part and holds (F67)

- `part=` takes the id from `ksp_vessel_parts` (as every other tool does) or a title; a value that matches no part of
  the target is refused, never ignored (tonight an id was silently ignored and the kerbal flew to the nearest hatch).
- The fly ends at a point within the part's repair range (stand-off half the button's range, at most 1.5 m) and
  **holds**: the jetpack nulls the drift relative to the target and keeps station until the next movement, `stop` or
  `repair` (which ends the hold, to spare the propellant: Player1), or 10 minutes, reporting the distance to the named
  part, not to the craft. A hold that runs out of jetpack propellant says so. Of several parts matching a title, the
  nearest. The part's persistent id is taken as well as its flight id (F44: flight ids change when a game reloads a
  craft).
- A part's id (flight or persistent) is good only in the game that gave it: the same port of Fuel Depot 01 has
  different persistent ids in the server's file and in Player1's game (2026-12-06). An agent takes the id from its own
  `ksp_eva parts`, never from another player's message.
- What F67 really was (read again in the code): the id was not ignored (the reply's label "Station Core" without
  "the hatch of" shows the panel was the goal); the flight ended on arrival and nothing held the kerbal.

### 3.5 Generalised later: any EVA-only button

The same selector (a nearby craft's part, with the EVA kerbal flown) serves any EVA-only event (Take Data, Repack
Chute, and mods' buttons). This change set does `parts` (listing them all) and `repair` (the one action asked for); a
general `ksp_eva press part= event=` follows on Chris's word, once `repair` has been flown.

## 4. The station's repair, as the agent will fly it

1. `ksp_eva status` with the engineer still aboard: does he carry repair kits? If not, the kits come first (a part of
   cs40's tests: where kits come from; KSP 1.12 puts them in a crew pod's inventory or a cargo part).
2. `ksp_eva start kerbal=Bill`, `ksp_eva fly part=2271554345 target="Station Core"`: he flies to the panel and holds.
3. `ksp_eva parts target="Station Core"`: the panel, `EventRepairExternal`, `ready`.
4. `ksp_eva repair part=2271554345`: the panel's state BROKEN then RETRACTED, kits n then n-k.
5. The same for 568268122; `ksp_eva board`; the panels extended from the station; the four-copy check on the server.

## 5. Multiplayer

LMP's own part sync carries the result (read in the LMP fork, `LmpClient/ModuleStore/XML/Squad/`, on Player1's
question): `ModuleDeployablePart.xml` lists the field `deployState`, and `ModuleWheelDamage.xml` the field `isDamaged`
and the method `EventRepairExternal`. The bridge tells LMP of the press as a click does (`Multiplayer.PartButton`).

The repair changes a part of a craft the kerbal's player is not flying. A human player's repair is the same case, so
the bridge does what the game does and LMP carries the result; what must be checked (test E5): that LMP sends the
repaired part's state to the server and the other players, and what happens when another player holds the target's
Control or Update lock. The bridge refuses a repair on a craft whose Control lock another player holds, until E5
shows LMP handles it.

## 6. Tests

| # | Where | Test | Pass |
| --- | --- | --- | --- |
| E1 | Linux headless KSP, single player | A craft with a broken panel (the panel's `deployState` set to `BROKEN` in a test save), an engineer with kits on EVA beside it | `parts` lists Repair `ready`; `repair` gives RETRACTED; the kits drop by the game's number |
| E2 | the same | Out of range, a pilot instead of an engineer, no kits, an unbroken part, the station flown instead of a kerbal | Each refused with its reason; nothing pressed; the part unchanged |
| E3 | the same | `fly part=<id>` and `fly part=<title>`, then 5 minutes | Ends within range of that part, still within range after 5 minutes; an unknown id refused |
| E4 | the same | A broken wheel (`ModuleWheelDamage`) | The same as E1 |
| E5 | KSP Linux test server, the master and one player | One player repairs a part of a craft the other has left | The repaired state in the other game, the master and the server's vessel file; then with the other player holding the craft's Control lock: the bridge's refusal |
| E6 | KSP Co-op, Player2 | The station's two Gigantor XL, sec. 4 | Both repaired with no human click; the four copies agree |

## 6.0 Player2's review (2026-12-06), adopted

- Yes to Q1 to Q5. The range is measured from the part's transform (its origin: a Gigantor XL's is at its base, about
  10 m from its tip), as the game does; `parts` reports that distance and `fly part=` aims at that point. Coded so.
- **The approach slows to 0.3 m/s in the last 5 m** of a flight to a part (a jetpack bump breaks a deployed panel).
  Coded. Routing around a station's arms, not through them, is not: the agent picks a clear approach (a waypoint
  first: `fly` to a point beside the arm, then `fly part=`).
- **E6 step 1 is the kits check**: `ksp_eva status` with Bill still aboard (kits per kerbal and per part). None: E6
  waits for `take`/`store` (Q5) or kits in a pod's inventory.
- **E6's procedure**: a server backup first; everyone else at the Space Center (rule 10); `ksp_multiplayer status`
  before switching (EVA 01: the master had taken the station's locks, F65).
- Nice to have, later: the hold's propellant use per minute in `status`, so an agent knows how long it can wait
  (the jetpack's propellant left is already in `status`).

## 6.1 Not in this change set (Player1's review, 2026-12-06)

- **Moving kits between inventories** (`ksp_eva take part=evaRepairKit from=<part>`, `store`): today a kerbal without
  kits stops for a human. `ksp_eva status` with the kerbal aboard now shows the kits each kerbal carries and the kits
  stored in the ship's parts, so an agent can see the gap before going out. The move itself: Chris's word (sec. 8 Q5).
- Rule 10 applies during a repair: everyone else at the Space Center (the players' procedure, not the bridge).

## 7. What it costs

About 300 lines of C# (`EvaApi`, `EvaControl`, a shared selector in `PartApi`), the tool's text, and the wiki's EVA
page. No change to LMP. A release to Developer1 is a C# build and an install into both Mac games.

## 8. Questions for Chris

1. `repair` one part per call, never `all`? Recommended: yes.
2. Refuse a repair on a craft whose Control lock another player holds, until test E5 shows LMP handles it?
   Recommended: yes.
3. The general `press` for any EVA-only button after `repair` has flown (sec. 3.5)? Recommended: yes, later.
4. F67's fix (`fly part=` by id, and the hold) in this change set rather than on its own? Recommended: yes; the repair
   needs it.
5. `ksp_eva take` and `store` (repair kits between a part's inventory and the kerbal's, sec. 6.1) as a follow-up
   change set? Recommended: yes, next after cs40's tests.

## History

| When | What |
| --- | --- |
| 2026-12-06 01:18 AM | Player2's review adopted (sec. 6.0): the approach slows to 0.3 m/s in the last 5 m (coded, uncommitted); the kits check is E6's step 1; E6's procedure; distance from the part's transform confirmed. |
| 2026-12-06 12:25 AM | Coded and compiled, not tested: `ksp_eva status` (trait, level, repair skill, kits carried, inventory, broken parts near; aboard: kits per kerbal and per part), `parts`, `repair` (one part; refusals with the reason; LMP Control lock), `fly part=` with the hold (F67); `PartApi.Select` takes persistent ids; `Multiplayer.ControlHeldByOther`; the tool's text. Player1's review folded in (hold ends on repair, LMP part sync read, sec. 6.1, Q5). |
| 2026-12-06 12:00 AM | Written, a draft (Chris: "We need to have that feature so that AI agents can control and know when to press that, so we don't need a human in the loop"), from Player2's request #6 and KSP 1.12.5's `EventRepairExternal` read with ksp-probe (skill, EVA, repair kits used up, `DoRepair`). |
