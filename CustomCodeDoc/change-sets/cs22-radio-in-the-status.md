---
name: cs22-radio-in-the-status
description: Change set cs22 -- the radio in the ship's status -- every ksp_vessel reply (and so ksp_status all) says how much control the craft has (control_level -- full, partial, none) and, where the save needs a signal, whether it has one and how strong (comms -- connected, signal, or a note). Why, what it changes, how it was tried, how to keep it through an upstream merge.
metadata:
  status: current
  owner: Chris
  written: 2026-12-03
---

# cs22 -- The radio in the ship's status

**What this is.** The record of the control level and the signal in every telemetry reply. It covers why, what it
changes, how it was tried, how to keep it through an upstream merge, and what retires it.

| | |
| --- | --- |
| **Change set** | `cs22` |
| **Status** | `IN PROGRESS` |
| **Touches** | `src/AIBridge/Api/FlightApi.cs` (upstream's: 2 markers); `mcp/ksp_mcp.py` (upstream's: 1 marker, `ksp_vessel`'s description); `CustomCodeBuildScripts/bridge_check.py` 1.18.0 (ours) |
| **Upstream** | Nothing reported; small enough to offer once tried |
| **Related** | [cs17](cs17-flight-recorder-and-stats.md) (the recorder already writes `control` and `signal_pct` each sample); [cs20](cs20-guides-over-mcp.md) (our wiki: the air and the radio regrouped, `CHANGELOG-wiki.md`) |

## 1. Why (2026-12-03)

Chris, on upstream's wiki page "The air and the radio": "Seems like we should have Comms and maybe air as a status.
Not sure why they're together". The page is upstream's: both tools came the same day (2026-10-08), so the page is
grouped by when they were built. The air is flight physics; the radio says whether the craft is heard and can be
steered.

What a status reply gave before this change:

| | `ksp_vessel` | `ksp_status all: true` |
| --- | --- | --- |
| The air (dynamic pressure, Mach) | Always, inside the atmosphere (`atmosphere`) | Yes (it asks `vessel` with nothing) |
| The signal (connected, strength) | Only with `full: true` | **No** (`ksp_mcp.py` asks without `full`) |
| How much control (full, partial, none) | **No** (only `controllable`, true or false) | **No** |

A probe that loses its signal loses control, so the AI must see it in the reply it reads most, not only when it
thinks to ask `ksp_comms`. Answer form `Mac-1203-7fd5`, question 2: "Yes".

## 2. What it changes

| Part | What it does |
| --- | --- |
| `control_level` | In every `vessel` reply, beside upstream's `controllable`: `full`, `partial` or `none`, from the game's `Vessel.CurrentControlLevel` (as the flight recorder writes it) |
| `comms` | In every `vessel` reply **when the save needs a signal** (CommNet on): `connected`; `signal` (0 to 1) when connected; a `note` when not: the crew can fly it but science cannot be sent home; or a probe has only partial (or no) control until back in reach; or, with full control kept, science cannot be sent home. Each points to `ksp_comms` |
| `full: true` | Gives upstream's `comms` as before, only when it was not given above (a save that needs no signal) |
| `ksp_vessel`'s description | Names `control_level` and `comms` (the AI reads the description) |
| Not changed | `ksp_comms` itself; the air (already in every reply); the panel |

## 3. How it was tried

1. `./build.sh check`; `bridge_check.py --offline`.
2. Into the game (a hot-swap: Chris's word and the playing session's fresh "clear"): no error in the game's log.
3. In a flight, with the game's leave (never while the playing session flies): `bridge_check.py` (the vessel reply's
   `control_level` and `comms`); a probe and a crewed pod, CommNet on; and a save without CommNet (no `comms`).

| Step | Result |
| --- | --- |
| 1 | 2026-12-03, 8:05 AM PST: `./build.sh check` `ok: compiles`; `bridge_check.py` 1.18.0 `--offline` PASS 22 (cs22 markers 3 of 3) |

## 4. After an upstream merge

- `bridge_check.py --offline`: `cs22 markers` 3 of 3 (`FlightApi.cs` 2, `ksp_mcp.py` 1).
- If upstream changes `VesselSummary`: keep `control_level` and `comms` beside `controllable`, and the `full` block's
  `comms` only when `radio` is false (no key twice: `JObj.Add` appends).
- If upstream changes `ksp_vessel`'s description: keep the sentence on `control_level` and `comms`.

## 5. What retires it

Upstream giving the control level and the signal in its own telemetry reply.

## History

| Date | Change |
| --- | --- |
| 2026-12-03 | Written and coded (Chris: "Showing the radio as a status ... Answer: Yes", form `Mac-1203-7fd5`): `control_level` and `comms` in every `vessel` reply; `ksp_vessel`'s description; `bridge_check.py` 1.18.0; compiles, offline PASS 22. |
