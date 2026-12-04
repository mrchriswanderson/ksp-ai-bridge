---
name: cs30-vessel-name-and-type
description: Change set cs30 -- a craft's name and type from the bridge (ksp_vessels rename, the rename_vessel command), as the game's Rename Vessel dialog sets them, so the AI can make a space station's core a Station, which the game keeps at a dock
metadata:
  status: current
  owner: Chris
  written: 2026-12-03
---

# cs30 -- A craft's name and type

**What this is.** The record of `ksp_vessels` `rename`: why, what the game does when its Rename Vessel dialog is
accepted (read in its code), what the bridge does, and how it was tried.

| | |
| --- | --- |
| **Change set** | `cs30` |
| **Status** | `IN PROGRESS` (2026-12-03): coded; both variants compile; `bridge_check.py --offline` 1.25.0 passes (PASS 29, WARN 1). **In both games** since 7:58 PM, both stopped (build `20261203195841` in each; Chris, form `Mac-1203-7a3b`, answer 1 "A"); not yet tried there |
| **Touches** | `src/AIBridge/Api/VesselNameApi.cs` 1.0.0 (new, ours); `src/AIBridge/Api/Registry.cs` (upstream's: 1 marker); `mcp/ksp_mcp.py` (upstream's: 1 marker; `ksp_vessels` `rename`, `new_name`, `type`); `src/AIBridge/Api/Multiplayer.cs` 1.4.0 (ours: refused while spectating); `CustomCodeBuildScripts/bridge_check.py` 1.25.0 (ours) |
| **Upstream** | Could be offered: upstream has no way to name a craft or set its type |
| **Related** | [cs27](cs27-multiplayer-lmp.md) (a dock under LunaMultiplayer keeps the dominant craft; LMP sends the flown craft's name and type), [cs29](cs29-klaw.md) |

## 1. Why (2026-12-03)

The two-game space station (the playing session's plan, form `Mac-1203-5a1d`). At a dock the game keeps the craft of the
higher vessel type, then the heavier (`Vessel.GetDominantVessel`, read with the probe: Debris 0, SpaceObject 1, Unknown
2, Probe 3, Relay 4, Rover 5, Lander 6, Ship 7, Plane 8, Station 9, Base 10, ...), and under LunaMultiplayer the other
craft is removed and its player left watching (cs27 sec. 2). An uncrewed core is a Probe, so a heavier Ship from the
other game would win, and the station would be removed. Made a Station, the core wins. The playing session asked for a
command so the AI can do it without Chris's click; Chris, form `Mac-1203-7a3b`, answer 1: "A".

## 2. What the game does (read in its code)

`Vessel.onVesselRenameAccept(string, VesselType)`, the dialog's Accept: `IsValidVesselName`; `vesselName` and
`vesselType` set; when the private `vesselNamedBy` (the part that names the craft) is set, its public `vesselNaming`'s
name and type too; `GameEvents.onVesselRename` fired.

## 3. What the bridge does

`rename_vessel` (`ksp_vessels action=rename`, `name` which craft, default the one flown; `new_name`; `type` one of
station, base, ship, lander, rover, plane, probe, relay, debris, the dialog's types) does the same, with
`vesselNamedBy` read by reflection. The craft must be loaded. Under LunaMultiplayer: only the craft being flown (LMP
sends its name and type to the other players every 1.5 s, `VesselUpdateSystem`), and refused while spectating.

## 4. How it was tried

Without the game: both variants compile; offline checks PASS 29, WARN 1, FAIL 0, cs30's 2 markers. Not yet in the game.
To try: on a craft in orbit, `ksp_vessels rename type=station`; `ksp_vessels list` shows the type; under LMP the other
game's `ksp_vessels list` shows it within seconds.

## History

| Date | Change |
| --- | --- |
| 2026-12-03 | Written and coded (Chris, form `Mac-1203-7a3b`, answer 1 "A"). |
