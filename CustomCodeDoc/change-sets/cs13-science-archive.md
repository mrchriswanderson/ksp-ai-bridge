---
name: cs13-science-archive
description: Change set cs13 -- the career's science archive for the AI, read-only -- what has been collected and what is left on every world, by situation and biome, with the experiments the player can run now, for planning where to fly next. Why, what it changes, the game's paths it follows (and the one it avoids, which would add to the save), how it was tried, how to keep it through an upstream merge.
metadata:
  status: current
  owner: Chris
  written: 2026-12-02
---

# cs13 -- The science archive

**What this is.** The record of `science_archive` (`ksp_science` `archive`). It is a read-only view of the career's
science: what has been collected and what is left on every world, by situation (landed, splashed, flying low or
high, in space low or high) and by biome. It counts only the experiments the player can run now, so the AI can plan
the next flight (the Mun, Minmus) from the game's own numbers. This doc covers why, what it changes, the game's own
paths (and the one avoided), how it was tried, how to keep it through an upstream merge, and what retires it.

| | |
| --- | --- |
| **Change set** | `cs13` |
| **Status** | `IN PROGRESS` |
| **Touches** | `src/AIBridge/Api/ScienceArchiveApi.cs` (new, ours); `src/AIBridge/Api/Registry.cs` (upstream's: 1 marker); `mcp/ksp_mcp.py` (1 marker: `ksp_science`'s `archive`); `CustomCodeBuildScripts/bridge_check.py` 1.12.0 |
| **Upstream** | Nothing reported; could be offered with cs02, cs03, cs09, cs10 and cs12 once tried |
| **Related** | [cs03](cs03-research-and-milestones.md) (research: where the science goes); [cs10](cs10-space-center-buildings-and-strategies.md) (the R&D building's and the Astronaut Complex's levels, which decide what can be run) |

## 1. Why (2026-12-02)

Before cs13 the bridge's science was about the active vessel only. `ksp_science status` lists its experiments and
the data it holds; `run`, `transmit` and `reset` act on it. Nothing said what the career had already collected or
where the science still was. The AI could not tell which world, situation or biome would pay for the next flight;
the game shows that only in the R&D building's archive, to the player. Offered from the backlog as "**Science
archive** (my recommendation, for planning the Mun and Minmus)" with the autopilot fixes (cs14). Chris: "Let us go
with 1 and 2."

## 2. What it changes

### 2.1 `src/AIBridge/Api/ScienceArchiveApi.cs` (new)

`science_archive`: a quick call that changes nothing and is allowed even while the AI is paused (`AlwaysAllowed`,
as the other read-only commands). Params: `body` (one world in detail), `experiment` (its id or part of its title),
`all_experiments` (also those not available yet, and why).

| Part | What it does |
| --- | --- |
| The experiments | Every experiment the game knows (`ResearchAndDevelopment.GetExperimentIDs`) except: asteroid and comet samples and Breaking Ground's surface features (they depend on the object, not the world); Breaking Ground's deployed experiments (`deployed*`: they earn over time, from parts of another kind, `ModuleGroundExperiment`); and `recovery` (below). **Available** when: a part that carries it (`ModuleScienceExperiment.experimentID`) is researched and bought (`ResearchAndDevelopment.PartModelPurchased`); the kerbal's own reports and samples always count, but EVA science only with the EVA Science Kit bought (`requiresInventoryPart`); and the R&D building's level allows it (`ScienceExperiment.IsUnlocked`: surface samples need an upgrade). Each listed with up to three parts, or "a kerbal on EVA", or why not |
| The cells | For each world, situation and available experiment: the situation must exist there (a surface to land on, an ocean, an atmosphere: `hasSolidSurface`, `ocean`, `atmosphere`) and the experiment must work there (`IsAvailableWhile`). Where the biome matters (`BiomeIsRelevantWhile`) one cell per biome (the world's `BiomeMap`, without the game's unlisted ones; landed, also the space centre's mini-biomes); otherwise one cell |
| Collected, left, next | A subject already in the archive (`ResearchAndDevelopment.GetSubjects`, by the game's own id `experiment@WorldSituationBiome`) is read; one not yet there is built as the game builds it (`new ScienceSubject(...)`), **never registered** (sec. 2.4). `left` = cap minus collected; `next` = the game's own value of one more result (`GetScienceValue`, as recovered). All times the career's science multiplier (`ScienceGainMultiplier`), as the game pays it |
| EVA away from home | At a level-1 Astronaut Complex a kerbal can leave the craft only landed or splashed on Kerbin (`GameVariables.UnlockedEVA`, `EVAIsPossible`). Kerbal experiments elsewhere count as `left_later`, not `left_now`, and the reply says why |
| Recovery science | The game's own subjects for a craft brought home (`recovery@KerbinFlew`, `SubOrbited`, `Orbited`, and `FlewBy`, `Surfaced` elsewhere) are part of a world's `collected`; `of_it_recovery` and `recovered_after` name them. What recovery could still give is not counted in `left` |
| The summary (no `body`) | The R&D science; each world's `collected` (and how many subjects), `left_now`, `left_later`, and the three best next results (experiment, situation, biome, value); the experiments' list; a note |
| One world (`body`) | Its totals; `heights` (flying low below, the top of the atmosphere, in space low below: `flyingAltitudeThreshold`, `atmosphereDepth`, `spaceAltitudeThreshold`); per situation, each experiment's collected and left, and where biomes matter the eight biomes still worth most (next, left), how many there are and how many are done |
| Refused | In a sandbox game (no archive: `ResearchAndDevelopment.Instance` is null); an unknown world or experiment |

Values are as recovered; transmitting gives less (each experiment's own share), and the reply says so.

### 2.2 Upstream's files

- **`Registry.cs`** (1 marker): `ScienceArchiveApi.Register(host);`.

### 2.3 `mcp/ksp_mcp.py` (1 marker)

`ksp_science`: `archive` among its actions, with `body` and `all_experiments` beside its `experiment`; the
description says it works in any scene and changes nothing.

### 2.4 The game's own paths (read from `Assembly-CSharp.dll`, KSP 1.12.5)

| What | The game's code |
| --- | --- |
| The archive | `ResearchAndDevelopment.GetSubjects()`: the subjects in the save; each `ScienceSubject` has `id`, `science` (collected, before the multiplier), `scienceCap`, `subjectValue`, `IsFromBody(body)` (its id holds `"@" + body.name`) |
| **Avoided** | `ResearchAndDevelopment.GetExperimentSubject(...)` **adds** a subject it does not know to the save (`getScienceSubject` → `Dictionary.Add`). The archive must change nothing, so it is never called; `bridge_check.py` checks the file for it |
| A subject not yet collected | `new ScienceSubject(ScienceExperiment, ExperimentSituations, CelestialBody, string biome, string biomeDisplayName)`: sets the id, title, value (`body.scienceValues.<Situation>DataValue`), cap (`exp.scienceCap * subjectValue`), science 0; adds nothing |
| One result's value | `ResearchAndDevelopment.GetScienceValue(exp.baseValue * exp.dataScale, subject, 1f)` (pure; 1 = recovered) |
| The multiplier | `HighLogic.CurrentGame.Parameters.Career.ScienceGainMultiplier`, applied by the game in `SubmitScienceData` after the subject's own science is added |
| What can be run | `ScienceExperiment.IsUnlocked()` (`GameVariables.GetExperimentLevel` of the R&D building ≥ `requiredExperimentLevel`), `IsAvailableWhile(situation, body)`, `BiomeIsRelevantWhile(situation)`; `ResearchAndDevelopment.PartModelPurchased(AvailablePart)` (the node researched and the part in its `partsPurchased`); `ModuleScienceExperiment.requiresInventoryPart`, `requiredInventoryPart` (the kerbal's `evaScience`: the EVA Science Kit) |
| EVA | `GameVariables.UnlockedEVA(Astronaut Complex level)`; `EVAIsPossible`: without it, only landed or splashed at `Planetarium.fetch.Home` |
| Biomes | `CelestialBody.BiomeMap.Attributes` (name, display name); `ScienceUtil.BiomeIsUnlisted(body, tag)`; `ResearchAndDevelopment.GetMiniBiomeTags(body)`, `GetMiniBiomedisplayNameByScienceID(tag, true)` (the space centre's buildings) |

## 3. How it was tried

1. `./build.sh check`; `bridge_check.py --offline` (cs13 markers 2 of 2; the file never calls `GetExperimentSubject`).
2. Into the game (a hot-swap, the playing session's fresh "clear"): `bridge_check.py` (science_archive's checks);
   `science_archive` with nothing, with `body` Kerbin and the Mun, with `experiment` and `all_experiments`; the
   numbers against the R&D building's own archive for one subject Chris or the playing session can read.
3. That nothing changed: the R&D science and the subject count before and after (`research`, the save's
   `ResearchAndDevelopment` scenario after the game next saves).

| Step | Result |
| --- | --- |
| 1 | `./build.sh check`: `ok: compiles`. `bridge_check.py` 1.12.0 `--offline`: PASS 17, FAIL 0 (cs13 markers 2 of 2; no `GetExperimentSubject`) |
| 2 | 2026-12-02, 8:47 PM, the tracking station, career `default` (the playing session's fresh "clear", "done" sent): build `20261202204700`, loaded. `bridge_check.py` PASS 55, WARN 0, FAIL 0 (17 worlds, 82.7 collected, 71,889 left now; Kerbin's detail agreeing). Five experiments available (barometer, crew report, EVA report, goo, thermometer); surface samples not (the R&D building's level); EVA science not (the EVA Experiments Kit not bought). Values checked by hand against `ScienceDefs.cfg` (the Sun's barometer in space low 132 = 12 x 11; the Mun landed 48, Minmus 60). **Found:** Kerbin's cells held 57 of its 82.7: the rest was the game's recovery science (`recovery@KerbinFlew` 6, `SubOrbited` 8, `Orbited` 11.7, read from the save's `ResearchAndDevelopment` scenario); and `all_experiments` listed `recovery` and Breaking Ground's four deployed experiments as missing a part; a part title ended in a space. Fixed (recovery named apart, those left out, titles trimmed); a second swap after a fresh "clear", build `20261202204927`: `of_it_recovery` 25.7 after Flew, SubOrbited, Orbited; `experiment` "crew" for Kerbin: collected 20, as the save's five crew reports (3.5 x 3 + 4.5 + 5); an unknown world or experiment refused; `bridge_check.py` PASS 55, FAIL 0. R&D science 25.7 throughout |
| 3 | Not yet: the save's subject count after the game next saves (12 at 8:42 PM, before any call), to see that the archive added none |

## 4. After an upstream merge

- `ScienceArchiveApi.cs` is ours: check it still compiles.
- Upstream's files: `grep -c 'FORK: cs13'` in `Registry.cs` and `mcp/ksp_mcp.py`: 1 each. If upstream reworks
  `ksp_science`, put `archive` back with its three params.
- If upstream adds its own archive view, keep only what it does not cover.
- `bridge_check.py --offline` counts the markers and checks the file for `GetExperimentSubject`.

## 5. What retires it

Upstream taking it, from a pull request or in its own way. Then the markers and `ScienceArchiveApi.cs` go, and
the register says `RETIRED`.

## History

| When | What |
| --- | --- |
| 2026-12-02 | Tried in the game (step 2): works; recovery science named apart, Breaking Ground's deployed experiments and `recovery` left out of the list, after the first try. |
| 2026-12-02 | Written, with the code (Chris: "Let us go with 1 and 2"); compiled, offline checks pass. |
