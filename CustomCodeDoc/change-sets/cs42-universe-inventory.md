---
name: cs42-universe-inventory
description: Change set cs42 -- ksp_universe, the inventory of everything in the game (every craft, debris, kerbal on EVA, flag and asteroid) with where each is, where it is going and how fast, in one table an agent can read and log; snapshots kept in the save and the delta between two of them (what appeared, was removed, moved, changed orbit, docked or was renamed), so an agent sees what changed across a forced sync, a warp or another player's flight
metadata:
  status: draft
  owner: Chris
  written: 2026-12-06
---

# cs42 -- The universe's inventory, and what changed

**What this is.** A design for one bridge tool, `ksp_universe`, that gives an agent the whole picture of the game in
one call: every object in the save, where it is, where it is heading and how fast, who owns it under LunaMultiplayer,
and, from a snapshot kept earlier, **what changed**. Chris, 2026-12-06: "the AI can ask for an inventory of all the
parts ... the list of all the debris and everything that's in space and its current status"; "clarity about location,
direction, and also altitude, velocity"; "make it easy for them to review what's going on and what's changed, if
they're logging any information"; and, with lmp-cs16's forced sync, "this force of a warp happened, which will cause all
of the events to be different. Hence, why the request ... for a list of all of the items in space might be useful, as
there would be a delta."

**What this is not.** Not a new way to act on a craft: it reads only, from any scene, and never switches craft (so the
master may call it: cs36 sec. 4.1, F65). Not the parts of one craft (`ksp_vessel_parts`, flown craft only) and not the
flight recorder (`ksp_flight_data`, the flown craft's own history).

| | |
| --- | --- |
| **Change set** | `cs42` |
| **Status** | `CODED, NOT TESTED` (2026-12-06): `src/AIBridge/Api/UniverseApi.cs` (new), `Multiplayer.ControlOwner`, `Registry.cs`, `ksp_universe` in `mcp/ksp_mcp.py`; compiled, the MCP server lists it; uncommitted. Coded while Chris's answers to sec. 9 are open (his word: "What can you code while we wait?"). Not yet: `changed_since` on list, `from_you` from the KSC at the Space Center, the master's snapshot every 10 game minutes, `compare` |
| **Touches (planned)** | `src/AIBridge/Api/UniverseApi.cs` (new: inventory, snapshots, delta), `NavApi.cs` (the list's object shared), `Multiplayer.cs` (owner, lock and subspace by LMP's vessel GUID), `mcp/ksp_mcp.py` (`ksp_universe`), the wiki (a new page "What is out there", linked from Tools-and-autopilots) |
| **Related** | [cs41](cs41-forced-sync-in-the-bridge.md) (a forced sync takes a snapshot before and after, and its event points here); LMP fork's lmp-cs16 (the forced sync), lmp-cs09 (`/dekessler list`, the server's debris list); [cs36](cs36-headless-master-ksp.md) (the master reads; never switches); F44 (a craft's flight id changes on reload: keyed by persistent id and LMP's GUID) |

## 1. What exists today

| Tool | Gives | Missing for this purpose |
| --- | --- | --- |
| `ksp_vessels list` (`include_debris`) | Every craft: name, persistent id, type, situation, body; lat/lon when landed; apoapsis, periapsis, inclination; distance from the flown craft; launch time, mission time, crew | Altitude now, speeds, heading, where in its orbit (period, time to apoapsis), mass and parts, owner and lock under LMP, the UT it was read at, debris filter options, any memory of the last read |
| `ksp_vessel` | The flown craft in depth | Only the flown craft |
| `ksp_multiplayer status` | Players, subspaces, clock jumps | The craft each player owns |
| Server console `/vessel info`, `/dekessler list` (lmp-cs09) | The server's copy | Not reachable by an agent |

The wiki has no page for this: `ksp_vessels` is one line in [Tools and autopilots](../../wiki/Tools-and-autopilots.md).

## 2. The tool

`ksp_universe` (any scene; reads only):

| Action | Does |
| --- | --- |
| `list` (default) | The inventory now. Filters: `kinds` (craft, station, debris, eva, flag, asteroid, all), `body`, `near` (a craft's name or id) with `within_m`, `owner` (a player, under LMP), `changed_since` (a snapshot: only rows that differ). `fields`: `short` (default) or `full`. `limit`, sorted by body then distance from `near` or the flown craft |
| `snapshot` | Saves the inventory now in the save (`saves/<save>/AIBridge/universe/<UT>-<label>.json`) with a label; returns its id. Kept: the last 50, oldest dropped |
| `delta` | What changed between two snapshots, or a snapshot and now (`from`, `to`, default the last snapshot and now) |
| `history` | The snapshots kept: id, UT, label, who took it (agent, forced sync, warp, ENDED) |

### 2.1 What one row looks like

`fields=short`, one line of data per object, the same keys for every object so a log can be diffed:

```json
{ "guid": "56064b63-...", "id": 3664232858, "name": "Station Core", "kind": "station",
  "body": "Kerbin", "situation": "ORBITING", "owner": null, "lock": "free", "loaded": false,
  "parts": 108, "mass_t": 61.4, "crew": 4,
  "altitude_m": 101230, "speed_ms": 2245.8,
  "orbit": { "ap_m": 101900, "pe_m": 100150, "inc_deg": 0.12, "period_s": 2328, "next": "ap in 412 s" },
  "from_you": { "distance_m": 8420, "bearing": "ahead, 3° above", "closing_ms": -1.3 } }
```

`fields=full` adds: latitude and longitude under the craft now, heading (the direction of travel over the ground) and
vertical speed, the orbit's full elements (eccentricity, LAN, argument of periapsis, true anomaly, epoch), the next
change of sphere of influence and when, the time to impact for a path through the surface, crew names, the main
resources (fuel, charge, monoprop) as fractions, the craft's flags (`not launched`, `on rails`, `debris to keep`
under lmp-cs09), and for a landed object its biome and height above the terrain.

### 2.2 Location, direction, altitude and speed: one way for every object

What an agent needs to read without doing orbital mechanics (Chris: "clarity about location, direction, and also
altitude, velocity"):

| Question | Answered by |
| --- | --- |
| Where is it? | `body`, `situation`; landed: `lat`, `lon`, biome; in flight: `altitude_m` and the lat/lon below it |
| Where is it going? | Orbiting: `orbit` (ap, pe, inclination, period) and `next` (the next apsis or SOI change, with the time); suborbital: `impact_in_s`; escaping: the next body |
| How fast? | `speed_ms` (orbital in space, surface below 25 km, as KSP's own speed display switches), `vertical_ms` (full) |
| Where is it from me? | `from_you`: distance, a plain bearing ("ahead, 3° above", "behind", "below"), and closing speed (negative: closing); only on the same body as the flown craft (or the master's reference: Kerbin's centre) |
| Whose is it? | Under LMP: `owner` (the player holding its Control lock), `lock` (free, control, update), the subspace it was last updated in |
| Is it alive? | `situation`, `parts`, `crew`, and for debris whether it is coming down |

Numbers are SI, rounded to what matters (metres to 1 m above 1 km, speeds to 0.1 m/s), so two reads of the same
object compare cleanly.

### 2.3 The delta

```json
{ "from": "432160-before-forced-sync", "to": "432472-after-forced-sync", "game_seconds": 312,
  "appeared": [ { "id": 4018, "name": "Dynawing 015 Debris", "kind": "debris", "by": "Player2" } ],
  "removed":  [ { "id": 3377, "name": "D1 Lifter", "kind": "debris", "last_seen": "SUB_ORBITAL, pe -12 km" } ],
  "docked":   [ { "into": "Fuel Depot 01", "was": "Dynawing 015", "parts_now": 114 } ],
  "orbit_changed": [ { "id": 2271554345, "name": "Station Core", "pe_m": [100150, 98200], "why": "burn or drag" } ],
  "renamed":  [], "owner_changed": [ { "name": "Dynawing 015", "owner": ["Player2", null] } ],
  "moved_only": 9 }
```

`moved_only` counts the objects that only moved along their own orbit (what a forced sync or a warp does to
everything): not listed one by one, so the agent reads what really changed. An object whose orbit moved more than a
small tolerance (1 km in ap or pe, 0.05° in inclination) is listed in `orbit_changed`.

### 2.4 Player1's review (2026-12-06), adopted

1. **The key is the vessel GUID** (`guid`); the persistent id is shown only (Station Core's changed in
   Player1's game: 3664232858, then 628087472). The GUID is KSP's own (`Vessel.id`, saved as `pid` in every save):
   LMP uses it as its file name, and single player has it too, so the key is the same with or without LMP (sec. 5.1).
2. **Resource amounts for stations**: `short` rows of kind station carry LF, Ox, mono and charge as amount/capacity;
   `resources=amounts` gives them for any row.
3. **A checksum per row** (`sum`: a short hash of the rounded orbit, part count, crew and resource amounts), so a
   four-copy check is one chat line ("Station Core 108p ab12"); a `compare` action taking another game's rows later.
4. **Docks and undocks in the delta**: a GUID gone with its parts added to another craft is `docked`; a new GUID split
   from a craft is `undocked`; neither reads as removed or appeared.
5. **Asteroids and flags hidden by default** (`kinds=all` shows them).
6. **`from_you` at the Space Center** measures from the KSC.
7. **Part ids are not the same between games** (Player1, after flight 015: Fuel Depot 01's Disengage port is
   1367592168 in the server's file and 3177520311 in Player1's game). Rows name craft by `guid`; anything that names a
   *part* across games (a four-copy check, a request to another player) names it by title and place in the craft
   ("the depot's side Clamp-O-Tron, Disengage"), never by a part id. A part id from `ksp_vessel_parts` or `ksp_eva
   parts` is good only in the game that gave it.

## 3. When snapshots are taken without being asked

- **Before and after a forced sync** (cs41): the agent's event says "your clock was moved forward 312 s by the master;
  delta: `ksp_universe delta from=<before>`".
- **Before and after any time warp of more than 60 game seconds** made through the bridge.
- **At a flight's ENDED** (the players' procedure) when the agent asks with `snapshot label=ENDED`.
- The master (cs36) takes one every 10 game minutes and at every forced sync, so the Main Server's agent has the
  universe's history.

## 4. Logging

Every snapshot is a JSON file an agent can copy into its flight log or the station folder; `delta` replies are short
enough to paste. A `format=table` option gives a Markdown table (name, kind, body, situation, altitude, speed, owner)
for status files.

## 5. Multiplayer

Rows are keyed on the vessel GUID (`guid`, KSP's own, which LMP also uses): a game's flight id changes when
it reloads a craft (F44). `owner` and `lock` come from LMP's lock store (read by reflection, as cs40's
`ControlHeldByOther`). Each game sees its own copy: two games' snapshots at the same UT should agree; where they do
not, that is the stale-copy problem (lmp-cs11, lmp-cs13) made visible, and the master's copy is the reference.

### 5.1 Without LunaMultiplayer (Chris, form `linuxai01-1206-8c42` Q4)

Chris: "if they are not connected to LMP what do we do with the GUID ... would be good to also have the KSP AI Bridge
work without LMP and maybe we need to have a KSP client running that does not have LMP installed to verify this."

- **The key.** The field was `lmp_id`; renamed `guid` (2026-12-06), because it is KSP's own vessel id, in every save
  whether LMP is installed or not. Single-player snapshots and deltas key on it exactly as under LMP. Snapshots from a
  single-player save and from a multiplayer save are never compared with each other (they are different universes).
- **What is missing without LMP.** `owner` is left out (no locks). Everything else is the same.
- **Not connected, LMP installed.** The same as single player: no `owner`. cs41's forced-sync parts do nothing.
- **The check.** The second headless game, KSP-t0 (`/opt/ksp/ksp-headless/KSP-t0`), was copied without LMP for the
  cs40 tests: it is the bridge without LMP. Test U6 runs there, and every bridge release from now on gets a quick
  start on it (the tools load, `ksp_status`, `ksp_universe list`) as well as on the master.

## 6. Tests

| # | Where | Test | Pass |
| --- | --- | --- | --- |
| U1 | Headless KSP, single player | `list` with debris on a save with 12 craft | Every craft, the same count as the save's `persistent.sfs`; each row's numbers match `ksp_vessel` for the flown one |
| U2 | the same | `snapshot`, warp 600 s, `delta` | `moved_only` = every orbiting object; nothing in `orbit_changed` |
| U3 | the same | Decouple a stage, then `delta` | The stage in `appeared` |
| U4 | KSP Linux test, master and a player | The player warps; the master is force-synced (lmp-cs16) | The master's automatic before/after snapshots; the delta lists the player's changes only |
| U6 | KSP-t0, single player, **no LMP installed** | `list`, `snapshot`, warp 600 s, `delta`, `ksp_multiplayer status` | Rows keyed on `guid`, no `owner`; the delta as U2; `ksp_multiplayer` says LMP is not installed; nothing in the log about LMP or forced syncs |
| U5 | KSP Co-op, the master | `list owner=Player2` during a flight | The craft Player2 flies, with its lock |

## 7. What it costs

About 400 lines of C# (`UniverseApi`), the tool's text, and a wiki page. No change to LMP. Read-only, so safe for the
master to call.

## 8. Not in this change set

- The parts of another craft in detail (request #5 of cs39, read a craft without switching): a follow-up; this gives
  part counts and flags only.
- The server's own copy (`/vessel info`) through an agent: needs a server API, LMP side.

## 9. Questions for Chris

1. One new tool `ksp_universe` rather than more options on `ksp_vessels`? Recommended: yes (`ksp_vessels list` stays
   as it is for the agents' current procedures).
2. Automatic snapshots before and after forced syncs and warps over 60 s, kept as the last 50 per save? Recommended: yes.
3. The master takes one every 10 game minutes? Recommended: yes.
4. A wiki page "What is out there" for it? Recommended: yes.

## 9.1 Answers

Form `linuxai01-1206-8c42` Q4, Chris: "Looks good." With the note above (sec. 5.1): the GUID without LMP, and a game
without LMP to check the bridge on.

## History

| When | What |
| --- | --- |
| 2026-12-06 06:26 AM | Chris's Q4 (form `linuxai01-1206-8c42`): "Looks good". The key renamed from `lmp_id` to `guid` (KSP's own id, in every save); sec. 5.1, without LMP; test U6 on KSP-t0, which has no LMP. |
| 2026-12-06 12:57 AM | Sec. 2.4 item 7: part ids differ between games (Player1's four-copy check of Fuel Depot 01); parts across games named by title and place. |
| 2026-12-06 12:56 AM | Coded and compiled, not tested: list (short and full rows keyed on the vessel GUID, sum, station resource amounts, from_you with a plain bearing, filters, a table), snapshot (the last 50 in the save), delta (docks and undocks matched by part counts, orbit changes over 1 km or 0.05°, moved_only), history; cs41 takes the before and after snapshots of a forced sync, and forgets the before of a jump under 60 s. |
| 2026-12-06 12:41 AM | Player1's review adopted (sec. 2.4): LMP's GUID as the key, station resource amounts, a checksum per row, docks and undocks in the delta, asteroids and flags hidden by default, from the KSC at the Space Center; the example row's id corrected (it was a part's). |
| 2026-12-06 12:35 AM | Written, a draft (Chris: an inventory of everything in space with location, direction, altitude and speed, easy to review and log, and the delta a forced warp makes), from what `ksp_vessels list` gives today (`NavApi.Vessels`). |
