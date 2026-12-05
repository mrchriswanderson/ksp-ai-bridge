---
name: cs09-crew-roster-and-hiring
description: Change set cs09 -- the crew for the AI. The roster (every kerbal's role, level, experience and where they are; the applicants; the Astronaut Complex's limit and the next hire's cost) and hiring as the Astronaut Complex hires (ksp_crew); the roster's news in the event log. Why, the game's own paths it follows, how it was tried, and how to keep it through an upstream merge.
metadata:
  status: current
  owner: Chris
  written: 2026-12-02
---

# cs09 -- Crew roster and hiring

**What this is.** The record of our change that lets the AI see the crew and hire: why, what it changes, the game's
own paths it follows, how it was tried, how to keep it through an upstream merge, and what retires it.

| | |
| --- | --- |
| **Change set** | `cs09` |
| **Status** | `IN PROGRESS` |
| **Touches** | `src/AIBridge/Api/CrewApi.cs` (new, ours; 1.0.2); `src/AIBridge/Api/Registry.cs` (1 marker, 1 line); `mcp/ksp_mcp.py` (2 markers: the tool, its activity words); `src/AIBridge/Core/PanelLook.cs` (cs05's: the roster's news among the career news); `CustomCodeBuildScripts/bridge_check.py` 1.7.0 |
| **Upstream** | To offer as a pull request once tried, with cs02 and cs03 (career play for the AI) |
| **Related** | [cs02](cs02-contracts.md), [cs03](cs03-research-and-milestones.md) (the same pattern: a read, an action on the player's word, news in the event log); [game sources](../reference/game-sources.md) |

## 1. Why (Chris, 2026-12-02)

At the Astronaut Complex Chris asked: "Does the MOD allow for Crew member review and hire in the Astronaut complex?"
It did not. `ksp_launch` takes crew by name or by count, and outside a career hires by itself when too few are
free; in a career it refuses ("Hire more in the Astronaut Complex"). Nothing listed the roster, the applicants, the
limit or the cost, so the AI learned that someone was short only at the launch. Chris: "Let us design and code the
cs09, 'crew roster and hiring', so the AI can review what might be needed for Astronauts to keep the plan going."

The rule for spending, as cs03's: **hire only when the player asks or agrees**, saying who, why and the cost first
(the tool's description carries it).

## 2. What it changes

### 2.1 `src/AIBridge/Api/CrewApi.cs` (new)

- **`crew`** (read-only, always allowed; any scene with a game loaded): for each kerbal of the roster, role, level (0
  to 5), experience and the experience the next level needs, courage, stupidity, badass and veteran, status
  (available, assigned; with `all`, dead and missing too, and when a missing one comes back), the vessel they are on;
  for a kerbal in flight, the experience and level they will have when recovered at home. Then: how many of each
  role are free; the applicants (role, courage, stupidity); tourists; the Astronaut Complex's level, its limit of
  active kerbals, how many are active, the next hire's cost, the funds, `can_hire` and `why_not`.
- **`crew_hire`** (`name`, or `role`: the applicant of that role with the least stupidity, then the most courage):
  only at the space centre; refused with the Astronaut Complex's own reasons (no applicants, the limit reached, not
  enough funds). Hires through the game's path (sec. 2.4), then reports the kerbal, what was paid and the funds.
- **The roster's news** in the flight's event log (`ksp_events`, `ksp_wait`, the panel's career news in gold): from a
  small component on the bridge's object, as cs02's and cs03's news: `hired: Haizer Kerman, pilot for 62,113 funds`
  (the player's hires in the Astronaut Complex too), `promoted: ..., now level 2`, `dismissed: ...`, `back on the
  roster: ...` (a missing kerbal returned).

### 2.2 `mcp/ksp_mcp.py` (2 markers)

`ksp_crew`, `action` `list` / `hire`, with `name`, `role` and `all`: its description says what each role brings (a
pilot's SAS modes by level, an engineer's repairs, a scientist's resets and science), that experience is counted at
recovery, to check the crew before a crewed mission, and the rule in sec. 1. Its words while it runs: "looking at the
crew".

### 2.3 `src/AIBridge/Api/Registry.cs`

One line, `CrewApi.Register(host);`, under a `// FORK: cs09` marker.

### 2.4 The game's own paths (read from `Assembly-CSharp.dll`, KSP 1.12.5, with the probe in sec. 3)

| What | The game's code |
| --- | --- |
| The Astronaut Complex's hire button | `AstronautComplex.HireRecruit`: checks `activeCrews < crewLimit`, moves the list item, calls `KerbalRoster.HireApplicant`; it takes no funds itself |
| The hire | `KerbalRoster.HireApplicant(pcm)`: fires `GameEvents.OnCrewmemberHired(pcm, GetActiveCrewCount())`, then makes the applicant crew |
| The cost | `Funding.onCrewHired` answers that event: `GameVariables.GetRecruitHireCost(active)` taken from the funds. The Astronaut Complex shows it through `CurrencyModifierQuery.RunQuery(CrewRecruited, -cost, 0, 0)`, where an active strategy can change it |
| The limit | `GameVariables.GetActiveCrewLimit(ScenarioUpgradeableFacilities.GetFacilityLevel(AstronautComplex))` |
| Levels | `KerbalRoster.CalculateExperienceLevel(xp)` counts the thresholds passed (`xpPerLevel`); the next is `GetExperienceLevelRequirement(level)`; `CalculateExperience(logs)` gives the experience of the career's and the flight's logs together |

So `crew_hire` calls `HireApplicant`, as the button does, and the game takes the cost.

## 3. How it was tried

Before: the game's code read with a small read-only probe of `Assembly-CSharp.dll` (`System.Reflection.Metadata`;
sec. 2.4). Plan:

1. `./build.sh check`; `bridge_check.py --offline` (cs09 markers 3 of 3; `ksp_crew` listed).
2. Into the game (a hot-swap, the playing session's fresh "clear"); `crew` read-only, `bridge_check.py` (names unique,
   the active and free counts agree, active within the limit).
3. With Chris's word: `crew_hire` of one applicant at the space centre; the funds fall by the cost shown; the news
   line in `ksp_events` and the panel; the Astronaut Complex's list after it is opened again.
4. A promotion's news after a crewed flight's recovery.

| Step | Result |
| --- | --- |
| 1 | `./build.sh check`: `ok: compiles` at the first try. `bridge_check.py` 1.7.0 `--offline`: PASS 11, FAIL 0 (cs09 markers 3 of 3; 49 tools) |
| 2 | Into the game (2026-12-02, about 2:59 PM, the space centre, the playing session's fresh "clear"): build `20261202145856`, no exception. `bridge_check.py`: PASS 34, WARN 1 (the game's own `ksc_ApplicationFocus` lock), FAIL 0; `crew`: names unique, 4 active and 4 listed, free pilot 2, engineer 1, scientist 1, 4 of 5, next hire 62,113 funds, 7 applicants: the Astronaut Complex's own figures in Chris's screenshot ("Active Kerbals: 4 [Max: 5]", "Next Hire: 62,113.00"); Jebediah level 1 (the one star shown), the others level 0. No one hired (step 3 waits for Chris's word) |

## 4. After an upstream merge

- `CrewApi.cs` is ours: check it still compiles.
- Check the markers: `grep -c 'FORK: cs09' src/AIBridge/Api/Registry.cs mcp/ksp_mcp.py` (1, 2); `bridge_check.py
  --offline` counts them.
- If upstream adds its own crew commands, compare, and keep only what it does not cover.

## 5. What retires it

Upstream taking it, from our pull request or in its own way. Then the markers go, `CrewApi.cs` is deleted, and the
register says `RETIRED`.

## History

| When | What |
| --- | --- |
| 2026-12-03 | `CrewApi.cs` 1.0.2: where each kerbal is, by the craft's shown name (`ProtoVessel.GetDisplayName()`), not a stock craft's `#autoLOC_` tag (Chris: "Also work on fixing the bugs and next items ion the list"). |
| 2026-12-02 | `CrewApi.cs` 1.0.1, found writing cs10: away from the space centre the game's count of a building's levels is -1 (its buildings are not loaded), so the Astronaut Complex's level is now taken with the stock count, 2 upgrades, there. |
| 2026-12-02 | Written, with the code (Chris: "Does the MOD allow for Crew member review and hire in the Astronaut complex?", then "Let us design and code the cs09"). |
