---
name: cs11-preflight-checks
description: Change set cs11 -- the game's own pre-flight checks for the bridge's launch (F10), and the same checks reported when a craft is built or looked at. Why, what it changes, the game's paths it follows, how it was tried, how to keep it through an upstream merge.
metadata:
  status: current
  owner: Chris
  written: 2026-12-02
---

# cs11 -- The game's pre-flight checks

**What this is.** The record of our fix for F10: `ksp_launch` now runs the game's own pre-flight checks before it
launches, and `ksp_build` and `ksp_craft` `info` report them, so the AI learns at the drawing board that a craft is
over the career's limits. Why, what it changes, the game's own paths, how it was tried, how to keep it through an
upstream merge, and what retires it.

| | |
| --- | --- |
| **Change set** | `cs11` |
| **Status** | `IN PROGRESS` |
| **Touches** | `src/AIBridge/Api/PreflightApi.cs` (new, ours); `src/AIBridge/Api/EditorApi.cs` (upstream's: 6 markers, 18 lines: the launch's help, its two checks, `build_craft`'s and `craft_info`'s reports; F27, the craft on the launch site by its shown name); `mcp/ksp_mcp.py` (3 markers: `ksp_build`'s description; `ksp_launch`'s description and its `check_only` and `anyway`; `ksp_craft`'s description, one sentence); `CustomCodeBuildScripts/bridge_check.py` 1.26.0 |
| **Upstream** | F10 ([upstream-tracking](../upstream-tracking.md)): to offer as a pull request once tried |
| **Related** | [cs10](cs10-space-center-buildings-and-strategies.md) (the buildings' limits, where F10 was seen) |

## 1. Why (2026-12-02)

The playing session, reading cs10's `buildings`, saw that the level-1 launch pad allows 18 t, while Flight 11's
Orbiter 1 (26.19 t, 25 parts) had been launched from it "without a word": the bridge's launch skips the game's
pre-flight checks (F10). Chris: "Add fix for F10 as we should have a preflight check and also check wehn building."

## 2. What it changes

### 2.1 `src/AIBridge/Api/PreflightApi.cs` (new)

The game's own tests, made as its Launch button makes them (sec. 2.4), each only run (`Test()`), with no dialog:

| Test (reply's name) | The game's class | Against |
| --- | --- | --- |
| `part_count` | `CraftWithinPartCountLimit` | The VAB's or SPH's part limit at its level |
| `size`, `mass` | `CraftWithinSizeLimits`, `CraftWithinMassLimits` | The launch pad's (and the Making History pads') or the runway's (and airfields') limits at its level |
| `experimental_parts` | `ExperimentalPartsAvailable` | Parts on test for a contract |
| `funds` | `CanAffordLaunchTest` | The craft's cost (a career) |
| `site_working` | `FacilityOperational` | The launch site not destroyed |
| `control` | `NoControlSources` | A pilot or probe core aboard, with the crew going |

A failed test that the game lets the player launch past (it offers a "proceed" button: `GetProceedOption()`) is a
**warning**; one that it does not is a **stop**. The reply, `preflight`: `ok`, `site`, `craft` (parts, mass, size,
and the limits), `stops` and `warnings` (each with the game's own title and words), `passed`. The game's
`LaunchSiteClear` is left to the bridge's launch, which recovers what stands on the site (`clear_site`).

### 2.2 `src/AIBridge/Api/EditorApi.cs` (upstream's; 5 markers)

- **`launch`**: after its own funds check and before anything is done (the save, the site cleared, the crew
  chosen), the checks on the craft's file (`ShipConstruction.LoadTemplate`). A stop refuses the launch; a warning
  refuses it unless `anyway: true` (on the player's word). `check_only: true` returns the checks and launches
  nothing. Once the crew is chosen, the `control` test with that crew, the same way.
- **`build_craft`** and **`craft_info`**: `preflight` in the reply, for the craft in the editor from the editor's
  launch site, with the crew the editor has put aboard.

### 2.3 `mcp/ksp_mcp.py` (3 markers)

`ksp_launch`: the checks in its description; `check_only`, `anyway` (only when the player has said so). `ksp_build`:
what `preflight` says and to fix it before launching. `ksp_craft` `info`: one sentence.

### 2.4 The game's own paths (read from `Assembly-CSharp.dll`, KSP 1.12.5)

| What | The game's code |
| --- | --- |
| The VAB's or SPH's Launch button | `EditorLogic.launchVessel` → `GetStockPreFlightCheck(site)`: a `PreFlightCheck` with, in order, `CraftWithinPartCountLimit(ship, editor facility, GetPartCountLimit(level, isVAB))`; for `LaunchPad`, `Woomerang_Launch_Site`, `Desert_Launch_Site` the pad's `CraftWithinSizeLimits(ship, facility, GetCraftSizeLimit(level, true))` and `CraftWithinMassLimits(..., GetCraftMassLimit(level, true))`, for `Runway`, `Island_Airfield`, `Desert_Airfield` the runway's; `ExperimentalPartsAvailable(ship)`; `CanAffordLaunchTest(ship, Funding.Instance)`; `FacilityOperational(site, site)` where `PSystemSetup.GetSpaceCenterFacility(site)` is one; `NoControlSources(ShipConstruction.ShipManifest)`; `LaunchSiteClear` |
| The space centre's launch dialog | `LaunchSiteFacility.launchChecks`: the same tests on a `ShipTemplate` |
| A test | `IPreFlightTest` (namespace `PreFlightTests`): `Test()`, `GetWarningTitle()`, `GetWarningDescription()`, `GetProceedOption()`, `GetAbortOption()`. `PreFlightCheck.RunTests` shows each failure's dialog |
| The bridge's launch before cs11 | `EditorApi.Launch`: its own funds check, the site recovered, `FlightDriver.StartWithNewLaunch`: none of the above |

## 3. How it was tried

1. `./build.sh check`; `bridge_check.py --offline` (cs11 markers 8 of 8).
2. Into the game (a hot-swap, the playing session's fresh "clear"): `bridge_check.py`; `launch` with `check_only`
   for Orbiter 1 (26.19 t on an 18 t pad): the mass stop, nothing launched.
3. In the editor: `craft_info`'s `preflight` against the game's own Launch button for the same craft.
4. With Chris's word, a real launch of a craft within the limits: the checks pass and it flies.

| Step | Result |
| --- | --- |
| 1 | `./build.sh check`: `ok: compiles` after the tests' namespace (`PreFlightTests`) was added. `bridge_check.py` 1.9.0 `--offline`: PASS 13, FAIL 0 (cs11 markers 8 of 8) |
| 2 | 2026-12-02, about 4:22 PM, the space centre (the playing session's fresh "clear", "done" sent): build `20261202162114`, no exception; `bridge_check.py` PASS 44, WARN 1, FAIL 0 (`craft_info` not checked: not in the editor). `launch` `{"craft": "Orbiter 1", "check_only": true}`: the game's own stop, "Craft is too heavy! The LaunchPad can't support vessels heavier than 18t. ... total mass is 26.19t." (no proceed option: a stop); passed `part_count` (25 of 30), `size` (1.7 x 12.3 x 4.2 m of 15 x 20 x 15), `experimental_parts`, `funds`, `site_working`. Nothing launched: still at the space centre, funds 508,615 unchanged |

## 4. After an upstream merge

- `PreflightApi.cs` is ours: check it still compiles.
- `EditorApi.cs` is upstream's: check the five markers survived (`grep -c 'FORK: cs11' src/AIBridge/Api/EditorApi.cs`,
  5) and that the launch still runs the checks before its save. If upstream adds its own pre-flight checks, compare
  and keep only what it does not cover.
- `bridge_check.py --offline` counts the markers.

## 5. What retires it

Upstream taking F10's fix, from our pull request or in its own way. Then the markers and `PreflightApi.cs` go, and
the register says `RETIRED`.

## History

| When | What |
| --- | --- |
| 2026-12-03 | F27 (upstream-tracking): the launch's "occupied by" refusal and its "recovered ... to clear the" note give the craft's shown name (`ProtoVessel.GetDisplayName()`), not a stock craft's `#autoLOC_` tag; 1 marker (Chris: "Also work on fixing the bugs and next items ion the list"). Both variants compile; offline checks pass (cs11 9 of 9). |
| 2026-12-02 | Written, with the code (Chris: "Add fix for F10 as we should have a preflight check and also check wehn building"). |
