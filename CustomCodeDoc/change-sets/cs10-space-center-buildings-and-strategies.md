---
name: cs10-space-center-buildings-and-strategies
description: Change set cs10 -- the space centre for the AI. Read-only -- each building's level, what it allows now and at the next level, the upgrade's cost after strategies, whether manoeuvre nodes are available; the Administration building's strategies with their costs and whether they can be activated -- and, on the player's word, upgrading a building and activating or ending a strategy through the game's own paths. Why, the game's own paths, how it was tried, how to keep it through an upstream merge.
metadata:
  status: current
  owner: Chris
  written: 2026-12-02
---

# cs10 -- The space centre's buildings and strategies

**What this is.** The record of our change that lets the AI see the space centre's buildings and the Administration
building's strategies: why, what it changes, the game's own paths it follows, how it was tried, what comes next, how
to keep it through an upstream merge, and what retires it.

| | |
| --- | --- |
| **Change set** | `cs10` |
| **Status** | `IN PROGRESS` (read-only part tried in the game; the actions written) |
| **Touches** | `src/AIBridge/Api/SpaceCenterApi.cs` (new, ours; 1.1.1); `src/AIBridge/Api/Registry.cs` (1 marker, 1 line); `mcp/ksp_mcp.py` (2 markers: the tool, its activity words); `src/AIBridge/Core/PanelLook.cs` (cs05's, 1.7.1: the upgrades and the AI's strategy changes among the career news); `src/AIBridge/Api/CrewApi.cs` 1.0.1 (cs09's: the Astronaut Complex's level away from the space centre); `src/AIBridge/Api/ResearchApi.cs` 1.0.1 (cs03's: each node once while the R&D building is open, found by this change set's try); `CustomCodeBuildScripts/bridge_check.py` 1.8.1; `CustomCodeBuildScripts/ksp-probe/` 1.0.1 |
| **Upstream** | To offer as a pull request once tried, with cs02, cs03 and cs09 |
| **Related** | [cs09](cs09-crew-roster-and-hiring.md); [F09](../upstream-tracking.md) (manoeuvre nodes refused at level-1 buildings); [game sources](../reference/game-sources.md) |

## 1. Why (2026-12-02)

- Flight 11: a flight plan's `plan` step was refused, since manoeuvre nodes need upgraded buildings, and the AI found
  out only then (F09). The playing session, asked by Chris whether the upgrades are affordable, could not tell, and
  asked for "a read-only list of the buildings ... each one's level, its next upgrade's cost, and what that level
  unlocks".
- Chris: "Is there any AdminBuilding activity the MOD can do? If not let us talk about that." There was none. Then:
  "Yes move forward with cs10, 'Space Center buildings and strategies'", read-only first, the actions on his word.

## 2. What it changes

### 2.1 `src/AIBridge/Api/SpaceCenterApi.cs` (new)

- **`buildings`** (read-only, always allowed, any scene with a game): the nine buildings, each with its level and top
  level, what it allows now and at the next level, from the game's `GameVariables` as its buildings use them:
  - launch pad and runway: mass and size limits;
  - VAB and SPH: part limit, action groups, fuel transfer;
  - Tracking Station: orbit display (patched conics), patches ahead, tracked objects, asteroid and comet discovery,
    the ground stations' range;
  - Mission Control: active contracts, flight planning;
  - Astronaut Complex: active crew, EVA, EVA flags, clambering;
  - R&D: the research cost limit;
  - Administration: active strategies, the largest commitment.

  At the space centre, where the buildings are loaded, also each upgrade's cost after any strategy and whether it
  can be afforded, the game's own words for this level and the next (the upgrade tooltip's), and a damaged
  building's damage and repair cost. And `manoeuvre_nodes`, with what they need when they are not available.
- **`strategies`** (read-only, a career): the Administration building's level, how many strategies may be active and
  how far committed; each strategy's department, what it does, its setup costs at its commitment, and either since
  when it is active and whether it can end, or whether it can be activated now and why not. Its durations only if
  the game has any: in KSP 1.12.5 it has none (sec. 2.4), and the reply says `"durations": "none: a strategy can be
  ended at any time and runs until it is ended"`.
- **`building_upgrade`** (`building`: a key from `buildings`, or a name): at the space centre, the building's own
  Upgrade path (sec. 2.4): refused at its top level, without the funds, or while vessels stand on it (the game's
  own warning then shows); the game takes the cost after any strategy, rebuilds the building at its next level and
  saves. The reply: the new level, what was paid, the funds, what the building now allows, the game's words for
  the level, whether manoeuvre nodes are now available. **On the player's word only.**
- **`strategy_activate`** (`strategy`: its title or a unique part; `commitment_percent`): the Administration
  window's Accept (sec. 2.4). The game's own test needs the window open, so the building is opened first if it is
  not, as a click on it does, and the command waits for it. The commitment is set as the window's slider sets it
  (whole steps, at least one) and put back if the game refuses; the window's lists are drawn again after it. The
  reply: what was paid (funds, science, reputation), the totals, the active count. **On the player's word only.**
- **`strategy_end`** (`strategy`): the window's Cancel; no window needed; the setup cost is not returned.
- **News** in the event log (`ksp_events`, the panel's career news): `upgraded: Tracking Station to level 2` (the
  player's upgrades too), `building collapsed at the space centre: ...`, and the AI's `strategy activated: ...
  at 5%` and `strategy ended: ...` (the game has no strategy events, so the player's own are not seen).

### 2.2 `mcp/ksp_mcp.py` (2 markers)

`ksp_space_center`, `action` `buildings` / `strategies` (read-only) and `upgrade` (`building`), `activate`
(`strategy`, `commitment_percent`), `end` (`strategy`). Its description says what each building allows, that
manoeuvre nodes need Mission Control's flight planning and the Tracking Station's patched conics (until then fly
burns by hand: F09), to check the buildings before planning a mission, and that upgrades and strategies are the
player's choices, spending the career's funds, science or reputation: suggested with their cost, done only when
the player asks or agrees. Its words while it runs: "looking at the space centre".

### 2.3 `src/AIBridge/Api/Registry.cs`

One line, `SpaceCenterApi.Register(host);`, under a `// FORK: cs10` marker.

### 2.4 The game's own paths (read from `Assembly-CSharp.dll`, KSP 1.12.5)

| What | The game's code |
| --- | --- |
| A building's id | The enum's own name, `SlashSanitize`d: `GetFacilityLevelCount(f)` takes `facilityStrings[f]`, which is `f.ToString()` ("LaunchPad"), and looks it up in `protoUpgradeables`. `GetFacilityName(f)` is the name **shown** ("Launch Pad"): 1.0.0 looked the buildings up by it and found only the Runway, whose two names are the same |
| A building's level | `ScenarioUpgradeableFacilities.GetFacilityLevel(f)`, 0 to 1. Its count of upgrades, `GetFacilityLevelCount(f)`, is the loaded building's `MaxLevel` and **-1 where the buildings are not loaded** (away from the space centre): then the stock 2 (three levels). cs09 1.0.0 had the Astronaut Complex's level wrong there; fixed in `CrewApi.cs` 1.0.1 |
| What a level allows | `GameVariables` (`GetCraftMassLimit`, `GetPartCountLimit`, `GetOrbitDisplayMode`, `UnlockedFlightPlanning`, `GetActiveCrewLimit`, ...), each taking the 0-to-1 level, as `KSCFacilityLevelText.GetValue` does for the tooltip |
| Manoeuvre nodes | `OrbitTargeter.Start` and `ManeuverTool`: `UnlockedFlightPlanning(Mission Control)`; `Vessel.patchedConicsUnlocked`: `GetOrbitDisplayMode(Tracking Station)` |
| The upgrade | The building's context menu, Upgrade (`SpaceCenterBuilding.OnContextMenuDismissed`, after its confirmation): `if (!WarnOfObstructingVessels(true, false)) UpgradeFacility(Funding.Instance != null)`, neither public. `UpgradeFacility(pay)`: top level refused (a screen message); when `pay`, `CurrencyModifierQuery.RunQuery(StructureConstruction, -GetUpgradeCost())`, `CanAfford` (else a screen message), `Funding.AddFunds(-cost, StructureConstruction)`; then the structures reset, `SetLevel(level + 1)`, the game saved (`persistent`). Its argument is **pay**: false upgrades for nothing (an earlier note here had it the other way round) |
| Opening a building | `SpaceCenterBuilding.EnterBuilding()` (public): `OnClicked`, as a click. The Administration window sets `Administration.Instance` in `Awake` and takes its limits in `Start`, a frame later |
| The commitment | The window's slider: `Administration.OnSliderCommitmentValueChanged(v)`: `v` at least 1, then `Strategy.Factor = InverseLerp(slider.minValue, slider.maxValue, v)` (whole steps). `Strategy.Factor`'s setter only stores it |
| The window after a change | Accept: `Strategy.Activate()`, then `AddActiveStratItem`, `SetSelectedStrategy`, `CreateStrategiesList`; Cancel: `Strategy.Deactivate()`, `UnselectStrategy`, `RedrawPanels` (public: the active list and the strategies drawn again) |
| A level's words | `UpgradeableFacility.GetLevelText(level)`: the level's `KSCFacilityLevelText` |
| A strategy | `Strategy.Activate()`: `CanBeActivated`, then active, registered, dated, its setup costs taken (funds, reputation, science, reason `StrategySetup`). `Deactivate()`: `CanBeDeactivated` (its least duration). The Administration window: `OnAcceptConfirm` / `OnCancelConfirm` call them |
| A strategy's limits | `CanBeActivated` reads `Administration.Instance` (active count, most active, most commitment), **which exists only while the Administration building is open**; `Administration.Start` takes them from `GetActiveStrategyLimit` and `GetStrategyCommitRange` at its level. So `strategies` uses the game's own test while it is open, and the same tests with those limits otherwise |
| A strategy's durations | None in effect. `LeastDuration` and `LongestDuration` (seconds of game time: `CanBeDeactivated` compares activation + least with `Planetarium.time`; `Update` ends a strategy at activation + longest, unless 0) lerp the fields `minLeastDuration` and `maxLeastDuration` by the commitment, and nothing sets those fields: not `StrategyConfig` (its `Min...Duration` getters are read only by `Strategy.Min...Duration` and `NoDuration`), not the save (`Strategy.Load` reads `date`, `factor`, `EFFECT`). `LongestDuration` reads the least fields too. So both are 0: any strategy can be ended at any time and runs until ended, and the Administration window shows no duration (`GetText` skips it at 0). `Strategies.cfg`'s `minLeastDuration = 60` ... `maxLongestDuration = 1600` are not used |

## 3. How it was tried

1. `./build.sh check`; `bridge_check.py --offline` (cs10 markers 3 of 3; `ksp_space_center` listed).
2. Into the game (a hot-swap, the playing session's fresh "clear"): `buildings` and `strategies` read-only;
   `bridge_check.py` (nine buildings with levels in range; manoeuvre nodes agreeing with Mission Control and the
   Tracking Station; strategies' titles unique and the active count).
3. Compare with the game: a building's upgrade tooltip (its cost and words), the Administration building.
4. The actions: a refusal that spends nothing (`strategy_activate` of a strategy the game must refuse: the building
   opened, the game's reason); then, with Chris's word, an upgrade (the funds fall by the cost shown, the level and
   the news), a strategy activated and ended.

| Step | Result |
| --- | --- |
| 1 | `./build.sh check`: `ok: compiles` after three fixes (the namespaces `Upgradeables` and `KSP.UI.Screens`; `out`, not `ref`, which the probe cannot tell apart). `bridge_check.py` 1.8.0 `--offline`: PASS 12, FAIL 0 (50 tools) |
| 2, first try | 2026-12-02, about 3:30 PM, the space centre with the R&D building open (the playing session's fresh "clear"): build `20261202152953`, no exception. `bridge_check.py` 1.8.0: PASS 40, WARN 1 (the game's own locks), FAIL 1 (research, below). `buildings`: the nine at level 1 of 3, the limits right (pad 18 t, 30 parts, 2 contracts, 5 crew), manoeuvre nodes not available, needing both upgrades; but an upgrade cost and the game's words **for the Runway only** (75,000). `strategies`: 11, none active, 1 allowed, 25 %; costs at 5 % commitment and the science ones refused for want of science, as the game would; but every duration **0 days**. And `research` listed **63 next** of 63 nodes: the game's tree list held each node twice while the R&D building was open, the second copies without parents (an old cs03 fault, not seen before because the building had never been open at a check) |
| 2, fixes | `SpaceCenterApi.cs` 1.0.1: the buildings found by the enum's names (sec. 2.4); durations in seconds (1.0.1), then, from the code, none at all (1.0.2: sec. 2.4). `ResearchApi.cs` 1.0.1: each node once, the copy with its parents. `bridge_check.py` 1.8.1: at the space centre each upgrade has its cost; each research node once. The probe 1.0.1 shows 8-byte constants (`ldc.r8`), to read what a duration is compared with |
| 2, second try | About 3:37 PM, the same place (a fresh "clear"): build `20261202153722`, no exception. `bridge_check.py` 1.8.1: PASS 43, WARN 1, FAIL 0. Upgrade costs, all affordable at 508,615 funds: Launch Pad 50,000, Runway 75,000, VAB and SPH 225,000 each, Tracking Station 150,000, Mission Control 75,000, Astronaut Complex 75,000, R&D 451,000, Administration 150,000; the game's words for each next level (Mission Control: "Tracking Station Upgrade required for Flight Planning"). Manoeuvre nodes: 225,000 for the two. `research`: 63 nodes once, 7 next |
| 4, a refusal | About 4:23 PM, build `20261202162114` (`SpaceCenterApi.cs` 1.1.0): `strategy_activate` "Open-Source" with the Administration building closed: the bridge opened it (the game's `administrationFacility` lock appeared) and the game refused, in its own words: "'Open-Source Tech Program' cannot be activated: Cannot afford Setup Cost: Not enough Science" (195 to set up, 16 held). Nothing spent; `strategies` then gave the game's own reasons, the window being open. The playing session told; Chris has approved the Launch Pad's upgrade (50,000), for it to do through `ksp_space_center` |
| 4, an upgrade | About 4:30 PM, by the playing session on Chris's word (in its chat: "I approve the Launch Pad upgrades, can you do them?"), `building_upgrade` `launch_pad` through `ksp_raw`: level 2, 50,000 paid, funds 508,615 to 458,615, the mass limit 140 t, the game saved itself. The news line in the game's log: `upgraded: Launch Pad to level 2`; no exception. Then cs11's `check_only` for Orbiter 1 passed (26.19 of 140 t). Still to see: a strategy activated and ended |
| 4, two more upgrades | The evening of 2026-12-02, by the playing session on Chris's word ("Upgrade the Mission Control and Tracking Station."), `building_upgrade` (by `ksp_raw`) at the space centre: the Tracking Station to level 2 (150,000), then Mission Control (75,000); funds 233,615; the game saved itself after each. After the Tracking Station alone, `buildings` said `manoeuvre_nodes` false, needing "Mission Control upgraded (flight planning)"; after both, true: the game's own two conditions, as sec. 2 reads them (F09's limit gone in this career) |
| 2, third try | About 3:39 PM (a fresh "clear"): build `20261202153918` (`SpaceCenterApi.cs` 1.0.2), no exception. `bridge_check.py` PASS 43, WARN 1, FAIL 0; `strategies` says `"durations": "none: ..."`, each strategy with its effect, setup cost and `can_activate`. "done" sent. **Still to see:** a damaged building's damage and repair cost; the news of an upgrade and of a collapse; `strategies` with one active (`can_end`) |

## 4. The actions (Chris: "cs10: should the AI be able to upgrade buildings and activate strategies on your word please build so I can coninute on with the game")

Written in `SpaceCenterApi.cs` 1.1.0 (sec. 2.1): the AI opens the Administration building itself when it must, as
the player would. Each spends the career's funds, science or reputation, so each is done only on the player's word
(the tool's description; the commands are refused while the player has paused the AI). To try (sec. 3, step 4).

## 5. After an upstream merge

- `SpaceCenterApi.cs` is ours: check it still compiles.
- Check the markers: `grep -c 'FORK: cs10' src/AIBridge/Api/Registry.cs mcp/ksp_mcp.py` (1, 2); `bridge_check.py
  --offline` counts them.

## 6. What retires it

Upstream taking it, from our pull request or in its own way. Then the markers go, `SpaceCenterApi.cs` is deleted,
and the register says `RETIRED`.

## History

| When | What |
| --- | --- |
| 2026-12-03 | The VAB bug fixed (`SpaceCenterApi.cs` 1.1.1; Chris: "Note we want to fix any issues we see", form `Mac-1203-32a5`: cs10's fix first): `buildings` decides by the scene, reading costs, the game's words and damage only at the space centre and elsewhere giving the note. In the VAB some buildings are loaded too, and one was enough for the reply to call itself the space centre's (bridge_check's live FAIL since 2026-12-02). `./build.sh check`: `ok: compiles`; not yet in the game (the next hot-swap, then `bridge_check.py` in the VAB and at the space centre). |
| 2026-12-02 | Two more upgrades in the game (the Tracking Station, Mission Control; manoeuvre nodes then available), recorded from the playing session's report. |
| 2026-12-02 | `SpaceCenterApi.cs` 1.1.0: the actions, `building_upgrade`, `strategy_activate`, `strategy_end` (Chris: "build so I can coninute on with the game"); sec. 2.4's upgrade row corrected (the argument is pay). |
| 2026-12-02 | Tried in the game three times: the buildings' lookup and the durations fixed (`SpaceCenterApi.cs` 1.0.2), and an old cs03 fault found and fixed (`ResearchApi.cs` 1.0.1); the playing session's launch finding recorded as F10. |
| 2026-12-02 | Written, with the read-only code (Chris: "Yes move forward with cs10"; the playing session's request for the buildings). |
