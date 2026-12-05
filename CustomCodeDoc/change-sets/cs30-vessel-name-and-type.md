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
| **Status** | `IN PROGRESS` (2026-12-03): coded; both variants compile; `bridge_check.py --offline` 1.25.0 passes (PASS 29, WARN 1). **In both games** since 7:58 PM, both stopped (build `20261203195841` in each; Chris, form `Mac-1203-7a3b`, answer 1 "A"). **First use PASS** (9:35 PM, the main game under LunaMultiplayer, sec. 4) |
| **Touches** | `src/AIBridge/Api/VesselNameApi.cs` 1.0.1 (new, ours); `src/AIBridge/Api/Registry.cs` (upstream's: 1 marker); `mcp/ksp_mcp.py` (upstream's: 1 marker; `ksp_vessels` `rename`, `new_name`, `type`); `src/AIBridge/Api/Multiplayer.cs` 1.4.0 (ours: refused while spectating); `CustomCodeBuildScripts/bridge_check.py` 1.25.0 (ours) |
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

Without the game: both variants compile; offline checks PASS 29, WARN 1, FAIL 0, cs30's 2 markers.

In the game, 2026-12-03 about 9:30 PM (the playing session, the main game connected to the LMP server): the station's core
in a 100.1 x 98.5 km orbit, flown; `ksp_vessels rename type=station` answered "type station, type_was probe", and
`ksp_vessels list` showed type "station". **PASS.** The server had it too: the universe copy taken at 9:35 PM
(`lmp-server/backups/universe-20261203-2135-core-in-orbit-before-crew-dock`) holds "Station Core", `type = Station`.
The dock it is for, first try (about 10:00 PM, one game): the crew pod ("Station Crew Pod", Jeb, Bill and Bob)
docked to the core by `ksp_dock` from 481 m in 128 s, and the joined craft kept "Station Core", type Station (26
parts, crew 3). **PASS.** The other game's dock (its module, a lower type) is still to come.
To try: on a craft in orbit, `ksp_vessels rename type=station`; `ksp_vessels list` shows the type; under LMP the other
game's `ksp_vessels list` shows it within seconds. Also under LMP (raised by the second game's playing session,
2026-12-04, for the LMP fork's `lmp-cs09` debris limit): switch to a debris piece (KSP lets a game focus debris it
cannot control) and `rename` it with a type other than debris. If LMP allows it, a payload waiting for a tug leaves
Debris and no sweep touches it; if not, such a payload needs a docking port or a charged part (`lmp-cs09`'s
exemptions), or the operator's `/dekessler keep <id>`.

## History

| Date | Change |
| --- | --- |
| 2026-12-04 | A try added to sec. 4: renaming a debris piece under LMP, for `lmp-cs09`'s debris limit. |
| 2026-12-03 | The first dock to the Station core kept the core (the crew pod docked, about 10:00 PM): PASS (sec. 4). |
| 2026-12-03 | First use PASS in the main game under LMP (the playing session, 9:30 PM); the server's universe has the type (sec. 4). |
| 2026-12-03 | `VesselNameApi.cs` 1.0.1: the reply's `renamed` and `was`, and the note, give the names as shown, not a stock craft's `#autoLOC_` tag (the name kept is still the game's own) (Chris: "Also work on fixing the bugs and next items ion the list"). |
| 2026-12-03 | Written and coded (Chris, form `Mac-1203-7a3b`, answer 1 "A"). |
