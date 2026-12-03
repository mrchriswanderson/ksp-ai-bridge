---
name: cs02-contracts
description: Change set cs02 -- career contracts for the AI. Plugin commands and an MCP tool, ksp_contracts, that list the contracts on offer and active (pay, deadlines, every objective with its state and, where the game holds one, its exact target), accept, decline and cancel them, and report each objective as the game marks it done. Why, the design, how it was tried, and how to keep it through an upstream merge; the first change meant for upstream as a pull request.
metadata:
  status: current
  owner: Chris
  written: 2026-12-01
---

# cs02 -- Career contracts

**What this is.** The record of our change that lets the AI see and take career contracts: why, what it changes, how
it was tried, how to keep it through an upstream merge, and what retires it.

**What this is not.** Research (the tech tree), the other half of the gap in the game journal's lesson L03, is not
part of it: a change set of its own when it comes.

| | |
| --- | --- |
| **Change set** | `cs02` |
| **Status** | `IN PROGRESS` |
| **Touches** | `src/AIBridge/Api/ContractApi.cs` (new, ours); `src/AIBridge/Api/Registry.cs` (1 marker, 1 line); `mcp/ksp_mcp.py` (2 markers: the tool, its activity words; its line in the operating notes moved into the tool's description, cs23 F20); `mcp/ksp_local.py` (1 marker: the tool in the core set) |
| **Upstream** | The first change meant for upstream: offered as a pull request once flown, on Chris's yes (style-guide sec. 7), from an `upstream-pr/` branch with no markers and no header |
| **Related** | The game journal's lesson L03 ([`lessons-learned.md`](https://github.com/mrchriswanderson/ksp-ai-bridge-sessions/blob/main/lessons-learned.md), in the journal's repository); [style-guide](../style-guide.md) sec. 4 (upstream's style) and sec. 8.1 (our header) |

## 1. Why (Chris, 2026-12-01)

- The game journal's lesson L03: "The bridge cannot see or accept contracts, nor research tech." In the career save
  `default` the contracts on offer could only be read off the screen, and the player accepted them by hand.
- Chris: "Is there any way to change the code to allow for it to pick contracts?" Then: "How does it know now what
  to do to fulfil a contract?" Then: "Write up the CS and let us write the code and test."

## 2. What it changes

### 2.1 The plugin: `src/AIBridge/Api/ContractApi.cs` (new)

| Command | Does | Notes |
| --- | --- | --- |
| `contracts` | Lists the contracts on offer and the active ones; `finished: true` adds the finished; `id` gives one in full | Read-only and always allowed (also while the AI is paused). Per contract: `id`, `title`, `type` (the game's class, e.g. `PartTest`, `SurveyContract`), `agent`, `prestige`, `state`, `synopsis`; `funds` (advance, completion, failure), `reputation` (completion, failure), `science`; `deadline_in_days` and `expires_in_days`; `can_decline`, `can_cancel`; `objectives`, each with `title`, `state`, `optional`, its own `objectives`, and `targets`. Also `active` and `limit` (Mission Control's), and the save's funds, reputation and science |
| `contract_accept` | Accepts an offered contract | Refused when Mission Control's limit is reached. Replies with the funds before and after (the advance) |
| `contract_decline` | Declines an offered contract | Only where the game allows it |
| `contract_cancel` | Cancels an active contract | Needs `confirm: true`: cancelling costs the failure penalties. Replies with the funds and reputation before and after |

- **An `id`** is the first 8 characters of the contract's GUID. A unique part of the title is accepted in its place;
  an ambiguous one is refused with the matches.
- **Targets** are read from the objective itself, by type, not by name, so they work for any contract type, a mod's
  included: a `CelestialBody` (the body), an `AvailablePart` (the part to test or carry), an `Orbit` or
  `OrbitDriver` (body, apoapsis, periapsis, inclination, eccentricity, longitude of the ascending node, argument of
  periapsis), a `Waypoint` (name, body, latitude, longitude, altitude), and a `Vessel.Situations` (the situation). The
  numbers of altitude and speed windows are in the objectives' titles, as the game words them.
- **Contract events** go into the flight's event log (`ksp_events`, and so `ksp_wait`'s replies and the narrator):
  `contract objective now met: <title> (<contract>)`, `... no longer met` (the game marks some objectives done and
  not done again while the contract runs: a part test's altitude and speed windows, as the craft goes in and out),
  `... failed`, and `contract accepted`, `completed` (with what it paid), `failed`, `cancelled`, `declined`.
  Hooked by a small component on the bridge's own game object, so a hot
  reload unhooks them with it and `BridgeHost.cs` stays untouched.
- **Career only.** In a sandbox or science game every command says there are no contracts.

### 2.2 `src/AIBridge/Api/Registry.cs`

One line, `ContractApi.Register(host);`, under a `// FORK: cs02` marker.

### 2.3 The MCP server: `mcp/ksp_mcp.py`

- **`ksp_contracts`**, `action` `list` / `accept` / `decline` / `cancel`, with `id`, `finished` and `confirm`. Its
  description carries the rule Chris chose (form `Mac-1201-c0a1`, question 2, as recommended): **accept a contract
  only when the mission in hand will complete it, and say which and why with `ksp_chat reply`; decline or cancel only
  when the player asks.**
- Its few words for the panel while it runs (`DOING`): "looking at the contracts".
- One line in the operating notes ("How to work"): in a career, read the contracts before planning a mission; the
  game marks each objective done as it happens.

### 2.4 `mcp/ksp_local.py`

`ksp_contracts` in the `CORE` set, so a local model has it too.

## 3. How it was tried

Plan (Chris, 2026-12-01: "let us write the code and test"), each step's result recorded here:

1. `./build.sh check`: both variants compile against the game's own libraries.
2. `python3 -m py_compile` on the two Python files; `mcp/ksp_mcp.py tools` lists `ksp_contracts`.
3. Into the running game with `./build.sh dev`, **only when no flight is running** (a second session plays the career
   save `default`; the hot reload replaces the bridge within half a second).
4. `contracts` in `default`: read-only. Check the list against Mission Control.
5. Accept, decline, cancel: in a separate test career save, or "reach space" in `default`, which is the player's own
   to-do. Each only with Chris's word at the time, because it changes a save and the game is shared.
6. A flight that completes an objective: the event in `ksp_events`.
7. A part test for a part not yet researched: the game lends the part as an experimental one while the contract
   runs. Check that `ksp_parts` and the builder take it (`PartCatalog.IsUnlocked` asks `PartTechAvailable` and
   `PartModelPurchased`). On 2026-12-01 every part named by a part test in `default` was researched already, so
   this waits for such a contract.

Results (2026-12-01, Mac, KSP 1.12.5, career save `default`):

| Step | Result |
| --- | --- |
| 1 | `./build.sh check`: `ok: compiles`, both variants, at the first try: every name used from the game's code exists |
| 2 | Both files compile; `ksp_mcp.py tools`: 45 tools (44 before); `ksp_local.CORE` has `ksp_contracts`; 5 markers |
| 3 | At the space centre, no flight running: `./build.sh dev` published `20261201234237`; `Player.log`: the old bridge stopped, `v0.11.0 listening on 127.0.0.1:5770`, `[AIBridgeDev] loaded AIBridge.Core.20261201234237.bin`; no exception |
| 4 | `contracts`: 1 active (a survey), 10 offered, `active_limit` 2 (Mission Control at its first level); funds 181,016, reputation 25.8, science 20. Targets read as meant: survey waypoints with name, coordinates and altitude ("Jebediah's Wonder", 1.1074, -76.3352, above 18,200 m in the title); part tests with the part (`parachuteSingle`), the situation (`FLYING`) and the altitude and speed windows in the titles ("Alt: 3,000m to 8,000m", "Spd: 130.0m/s to 290.0m/s"); the world firsts with their body. `id: "Mk16"` gives that contract in full, description included. Through the MCP server, as Claude calls it: `ksp_contracts list` answers the same |
| Refusals | All with nothing changed (active 1, offered 10, funds 181,016 after): an unknown id; `survey`, matching 3 contracts, answered with each one's id; accepting the active contract ("is active, not offered"); cancelling it without `confirm` (the penalties named: 7,500 funds, 2 reputation); no id |
| 6 | **Seen in a real flight** (2026-12-01, about 11:55 PM: the other session's crewed survey flight in `default`, the contract accepted by the player beforehand). `Player.log`: `contract objective done: Take a crew report in flight above 18,200 meters near Jebediah's Wonder (Conduct a focused observational survey of Kerbin.)`, then `contract completed: ... (paid 13250 funds, 2 reputation, 0 science)`, the pay `contracts` had listed. That session reports both lines in its `ksp_wait` results. No exception from the bridge. **Seen again** (2026-12-02, Flights 7 and 8, the other session): the WinterOwl survey completed (paid 13,063) and the Mk16 test completed (paid 22,500 funds, 6 reputation, 3 science), each with its objectives first; `contracts` with `id` finds a finished contract (state `Completed`). **Noted:** a part test's window objectives ("Alt: 3,000m to 8,000m", "Spd: 130.0m/s to 290.0m/s") are reported done each time the craft enters the window (four times each in Flight 8), because the game marks them done and not done again as the craft goes in and out, and the watch reports each return to done; it does not say when one is no longer met. **Changed** (`ContractApi.cs` 1.2.0, Chris: "Yes make the change"): each objective is reported both ways, "now met" and "no longer met", and `ksp_contracts`'s description says the moment all are met at once is the moment to act. Compiled; not yet in the game |
| 5 | **Accept: worked twice in `default`** (2026-12-02, at Chris's request, by the playing session through `ksp_raw`, its chat being older than `ksp_contracts`). `218cf36c` (the Mk16 test): funds 192,116 to 201,116 (the 9,000 advance), 1 of 2 active. `50424d18` (the WinterOwl survey): 201,116 to 208,158 (7,042), 2 of 2. Each reply: state `Active`, `can_cancel` true, the deadline in days (426; 2,078). Checked from here with `contracts` (read-only): both active, funds 208,158. **Decline and cancel: not yet.** Chris's word (form `Mac-1202-584b`, question 9): in a separate test career save, `contracts-test` (about 10 minutes, then `default` loaded again), after his 2026-12-02 reboot. The AI picking a contract itself: later (question 10) |

## 4. After an upstream merge

- `ContractApi.cs` is ours: upstream does not have it. Check it still compiles (`./build.sh check`).
- `Registry.cs`, `ksp_mcp.py` and `ksp_local.py` are upstream's: check each `FORK: cs02` marker is still there, with
  the line under it (`grep -n 'FORK: cs02' src/AIBridge/Api/Registry.cs mcp/ksp_mcp.py mcp/ksp_local.py`: 5
  markers).
- If upstream adds contracts of its own, compare them with this, and retire what it covers (sec. 5).

## 5. What retires it

Upstream taking it, from our pull request or in its own way. Then the markers go, `ContractApi.cs` is deleted, and
the register says `RETIRED`.

## History

| When | What |
| --- | --- |
| 2026-12-03 | The line in the server's instructions moved into the tool's own description, and its marker gone (F20, cs23 part 1, form `Mac-1203-bdb1`, answer 1): Claude Code shows only the first 4,096 characters of the instructions, and our lines pushed upstream's past the cut. The instructions keep one bullet of ours, cs23's. |
| 2026-12-02 | Objectives reported both ways, "now met" and "no longer met" (`ContractApi.cs` 1.2.0), after Flight 8 showed a part test's windows reported done four times each and never left (Chris: "Yes make the change"). |
| 2026-12-02 | Checked in, after the journal's commit `d6a4df1` (Chris: "check in your changes as a separate change"). Step 5, accept: worked twice in `default`, at Chris's request (sec. 3); decline and cancel still to try. |
| 2026-12-02 | Step 6 seen in a real flight: an objective done and the contract completed, both in the event log with what it paid (sec. 3). Step 7 (a lent, experimental part) added to the plan. |
| 2026-12-01 | Built and tried, steps 1 to 4 and the refusals (sec. 3): it compiles, lists the career save's contracts with their targets, and refuses what it should. Accept, decline, cancel and the events wait for Chris's word. |
| 2026-12-01 | Written, before the code (Chris: "Write up the CS and let us write the code and test"). |
