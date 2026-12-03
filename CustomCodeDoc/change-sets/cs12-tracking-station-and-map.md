---
name: cs12-tracking-station-and-map
description: Change set cs12 -- the tracking station and the map for the player and the AI -- a Map / Ship button on the panel in flight, each launch's date, mission time and crew in the vessels list, the map centred on any vessel by name, and the tracking station opened on a vessel. Why, what it changes, the game's paths it follows, how it was tried, how to keep it through an upstream merge.
metadata:
  status: current
  owner: Chris
  written: 2026-12-02
---

# cs12 -- The tracking station and the map

**What this is.** The record of four small additions that let the player and the AI follow the launches: a Map /
Ship button on the AI panel in flight; each launch's date, mission time and crew in the vessels list; the map's
camera centred on any vessel by name, in flight and in the tracking station; and `show_vessel`, which opens the
tracking station on a vessel. Why, what it changes, the game's own paths, how it was tried, how to keep it through
an upstream merge, and what retires it.

| | |
| --- | --- |
| **Change set** | `cs12` |
| **Status** | `IN PROGRESS` |
| **Touches** | `src/AIBridge/Api/TrackingApi.cs` (new, ours); `src/AIBridge/Core/BridgeHost.cs` (upstream's: 1 marker, the Map button); `src/AIBridge/Api/NavApi.cs` (1 marker: the vessels list's launches); `src/AIBridge/Api/CameraApi.cs` (1 marker: the map's focus on a vessel); `src/AIBridge/Api/Registry.cs` (1 marker); `mcp/ksp_mcp.py` (2 markers: `ksp_vessels`' `show` and its list; the map's `focus`); `CustomCodeBuildScripts/bridge_check.py` 1.10.0 |
| **Upstream** | Nothing reported; could be offered with cs02, cs03, cs09 and cs10 once tried |
| **Related** | [cs10](cs10-space-center-buildings-and-strategies.md) (the Tracking Station's level, what it allows) |

## 1. Why (2026-12-02)

Chris: "What does the MOD do for the tracking station, can we make sure to allow for tracking of the different
lauches there and maybe even a click to see the tracking station as the rockets lauch?" Before cs12 the bridge had
nothing for the tracking station: the vessels list gave each vessel's place and orbit but not when it was
launched or who is aboard, the map could centre only on a body or the active vessel, and going to the tracking
station was the player's own click. Of the five items proposed, Chris: "Ok go forward with 1 through 4". The
fifth (recovering or deleting a vessel from the station) was not asked for and is not here; after its
background, Chris: "Let us hold up on the recover and delete and backlog it for now" (sec. 6).

## 2. What it changes

### 2.1 `src/AIBridge/Api/TrackingApi.cs` (new)

| Item | What it does |
| --- | --- |
| 1. The Map button | `MapButton()`, drawn on the panel's button row in flight, beside Take controls: "Map" opens the game's map view, "Ship" goes back, as the game's M key does (`MapView.EnterMapView`, `ExitMapView`). The switch is made once the frame's drawing is over, not inside it |
| 2. Launches in the vessels list | `Launch(o, v)`: `launched` (the game's own date, `KSPUtil.PrintDate`), `launched_ut`, `mission_time` (from the launch to now), `crew` (the game's `Vessel.GetVesselCrew`, which reads a vessel far away from its saved record). "not launched" while a vessel stands on its pad or runway; "not recorded by the game" for one the game made itself with no launch time (such as a contract's). Not for asteroids, comets and flags |
| 3. The map on a vessel | `FocusMap(cam, query)`: `focus` takes a vessel's name or id as well as a body or "vessel". In the flight's map view the camera goes to the vessel's mark; in the tracking station the vessel is selected too (`SpaceTracking.SetVessel(v, false)`: selected, the camera moved to it) |
| 4. `show_vessel` | The tracking station opened on a vessel: from a flight the game's own `SpaceTracking.GoToAndFocusVessel`; from the space centre (where that call fails, sec. 2.4) the game saved and the station loaded as the bridge's `goto` does, then the vessel selected (`SetVessel`, tried every half second for up to 15 s while the station starts). In the tracking station it only selects. Refused while the autopilot or a flight plan flies (the station is another scene and would end them; the reply says to look from the flight's map instead), when the game would not let the flight be left (`FlightGlobals.ClearToSave`, with the game's own reason), and from other scenes. The scene's vessels are new ones after the load, so the vessel is found again by its id and selected if the game has not done it |

### 2.2 Upstream's files (one marker each)

- **`BridgeHost.cs`**: `Api.TrackingApi.MapButton();` after Take controls, in cs05's button row.
- **`NavApi.cs`**: `TrackingApi.Launch(o, v);` for each vessel in `vessels`.
- **`CameraApi.cs`**: in `ApplyMap`, `TrackingApi.FocusMap` before the refusal, whose words now name a vessel's
  name or id (upstream: "Map focus must be a body name or 'vessel'.").
- **`Registry.cs`**: `TrackingApi.Register(host);`.

### 2.3 `mcp/ksp_mcp.py` (2 markers)

`ksp_vessels`: `show` among its actions (`show_vessel`, a slow call: the scene changes), and the list's launch,
mission time and crew in its description. The camera's `focus` (used by `ksp_screenshot`): a vessel's name or id,
in the map view and the tracking station.

### 2.4 The game's own paths (read from `Assembly-CSharp.dll`, KSP 1.12.5)

| What | The game's code |
| --- | --- |
| The map view | `MapView.MapIsEnabled`, `MapView.EnterMapView()`, `MapView.ExitMapView()` (static, public) |
| The tracking station on a vessel | `SpaceTracking.GoToAndFocusVessel(Vessel)` (static, public): checks `FlightGlobals.ClearToSave`, sets `tgtVesselId`, in flight saves, and loads the tracking station, which selects that vessel (`CompleteStartUp`, `PostInitTgtFocus`); if not clear to save it posts the reason on screen. **A flight's call only:** `ClearToSave` reads `FlightGlobals.ActiveVessel.state` first, and at the space centre there is no active vessel (a `NullReferenceException`, seen in the try, sec. 3) |
| Selecting a vessel in the station | `SpaceTracking.SetVessel(Vessel, bool keepCamera)` (public); `SpaceTracking.Instance`, `SelectedVessel` |
| A click on the station's list | `SpaceTracking.RequestVessel`: a double click on the vessel already selected **flies it** (`FlyVessel`). Not used: `SetVessel` only selects |
| The launch | `Vessel.launchTime`, `Vessel.GetVesselCrew()` (the saved record when the vessel is not loaded) |

## 3. How it was tried

1. `./build.sh check`; `bridge_check.py --offline` (cs12 markers 6 of 6).
2. Into the game (a hot-swap, the playing session's fresh "clear"): `bridge_check.py` (the vessels list's launches);
   `vessels` for the launches and their crews.
3. The Map button in flight, for Chris to try; `camera` (or `screenshot`) with `view: map` and `focus` a vessel's
   name.
4. `show_vessel` from the space centre, with the playing session told (it changes the scene); then in the tracking
   station for another vessel.

| Step | Result |
| --- | --- |
| 1 | `./build.sh check`: `ok: compiles`. `bridge_check.py` 1.10.0 `--offline`: PASS 14, FAIL 0 (cs12 markers 6 of 6) |
| 2 | 2026-12-02, about 5:40 PM, the tracking station (the playing session's fresh "clear", "done" sent): build `20261202174020`, no exception; `bridge_check.py` PASS 47, WARN 0, FAIL 0 (no vessels but debris in the save). `vessels` with `include_debris`: both "Survey Hopper Debris" pieces `launched` "Year 1, Day 1 - 0h, 20m" (`launched_ut` 1222, 1243), `mission_time` "1d, 2h, 45m" at Y1 D02 03:05 (Kerbin's 6-hour days: right). No crewed vessel yet, so `crew` not seen |
| 3 (focus) | The same visit, with the playing session's "ok": `camera` `{"focus": "Survey Hopper Debris"}` in the tracking station: `ok`; the game's log "[Tracking Station]: SetVessel(Survey Hopper Debris)", "[PlanetariumCamera]: Focus: Survey Hopper Debris". Then the game saved, "SetVessel(null)" and went from the tracking station to the space centre, the order of the station's own exit; the camera's path loads no scene and the bridge logged none (Chris, by hand: "Yes I left the tracking station. I did not know you where in it."). Funds, science, reputation unchanged. The Map button in flight not yet tried |
| 4 | 2026-12-02, about 6:20 to 6:31 PM, Chris: "Kk move forward on your testing"; the playing session's "clear" and its line on the panel first. A name not there, and none: refused, no scene change. `show_vessel` "Survey Hopper Debris" from the space centre: **failed**, "Object reference not set to an instance of an object", inside the game's `GoToAndFocusVessel` (sec. 2.4); nothing changed in the game. Fixed (`TrackingApi.cs` 1.0.1: from the space centre, saved and loaded as `goto` does, then selected); compiled; hot-swapped after a fresh "clear" (build `20261202182950`, no exception). Again: the game saved, "Scene Change : From SPACECENTER to TRACKSTATION", "SetVessel(Survey Hopper Debris)", "Focus: Survey Hopper Debris", in about 1.3 s; the debris at the middle of the view, Fly / Recover / Delete shown (the station's list empty: its debris filter off). Then `show_vessel` "1204472715" (the other piece) in the station: selected, no scene change. Funds 458,615 throughout. Left in the tracking station for Chris; "done" sent |
| 3 (button) | 2026-12-02, Flight 12 (`default`, Orbiter 2): Chris tried the panel's Map / Ship button in flight: "Yea I tried the Map Ship buttons and it worked." |

## 4. After an upstream merge

- `TrackingApi.cs` is ours: check it still compiles.
- Upstream's files: one marker each (`grep -c 'FORK: cs12'` in `BridgeHost.cs`, `NavApi.cs`, `CameraApi.cs`,
  `Registry.cs`: 1 each; `mcp/ksp_mcp.py`: 2). If upstream reworks the panel's button row (cs05's), put the Map
  button back beside Take controls. If upstream adds launch times to `vessels` or vessel names to the map's focus,
  keep only what it does not cover.
- `bridge_check.py --offline` counts the markers.

## 5. What retires it

Upstream taking these, from a pull request or in its own way. Then the markers and `TrackingApi.cs` go, and the
register says `RETIRED`.

## 6. Backlog: Recover and Delete (item 5, held)

Chris, 2026-12-02: "Let us hold up on the recover and delete and backlog it for now." What it would be, read from
the game's code that day, so the work can start from here:

| | Recover | Delete |
| --- | --- | --- |
| The station's button | `SpaceTracking.BtnOnclick_RecoverSelectedVessel`: "Are you sure you want to recover this vessel?" | `BtnOnClick_DeleteSelectedVessel`: for a vessel "Terminate Mission", "This will destroy the vessel, killing all crew in it"; for an asteroid or comet (`DiscoveryInfo.Level`) "Stop Tracking Object" |
| Its confirm (private) | `OnRecoverConfirm`: `GameEvents.onVesselRecovered`, the vessel removed, the list rebuilt: the refund by distance from the space centre, the science, the crew back on the roster, the game's recovery summary | `OnVesselDeleteConfirm`: `GameEvents.onVesselTerminated`; each kerbal aboard "Crewmember X is lost." and `StartRespawnPeriod` (back later only by the save's respawn setting); the vessel removed; the game saved. Stop Tracking: `StopTrackingVessel` |
| Only when | The vessel is recoverable (landed or splashed down on Kerbin: `Vessel.IsRecoverable`, as the bridge's `recover` for the active vessel checks) | Always offered by the game |

As proposed: `ksp_vessels` `recover` and `delete`, on the player's word only (neither can be undone but by an
earlier save); the vessel selected as cs12 does, then the game's own confirm, by reflection as cs10's upgrade; Delete
refused for a vessel with crew aboard. To try: one of the two "Survey Hopper Debris" pieces recovered, on Chris's word.

## History

| When | What |
| --- | --- |
| 2026-12-02 | The Map / Ship button tried by Chris in Flight 12: it works. |
| 2026-12-02 | Step 4: `show_vessel` failed from the space centre (the game's call is a flight's only); `TrackingApi.cs` 1.0.1 fixed it, tried again in the game: works. |
| 2026-12-02 | Item 5 (Recover and Delete) to the backlog, sec. 6 (Chris: "Let us hold up on the recover and delete and backlog it for now"). |
| 2026-12-02 | Chris reviewed it: "CS12 looks good." The description reworded ("the AI: a Map" broke VS Code's frontmatter parse); `bridge_check.py` 1.11.0 checks every file's frontmatter. |
| 2026-12-02 | Written, with the code (Chris: "Ok go forward with 1 through 4"). |
