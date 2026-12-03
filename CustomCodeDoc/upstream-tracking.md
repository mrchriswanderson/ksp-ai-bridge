---
name: upstream-tracking
description: The ledger of what we track upstream (IshiakiZ/ksp-ai-bridge) -- outside pull requests and issues that touch what we use or carry, and our own findings on the way from "found" to "filed" to "in upstream" -- with the read-only commands that check upstream's state and the drafts of anything we offer. Open it when you find something upstream should hear of, when you want to know whether a fix has arrived, or at every upstream merge.
metadata:
  status: current
  owner: Chris
  written: 2026-12-01
---

# Upstream tracking

**What this is.** Where we keep track of upstream: the pull requests and issues there that matter to us, and every
finding of ours that upstream should hear of, from the day it is found until it is in a release and in our `main`.
Helping upstream is part of this fork's aim ([style-guide](style-guide.md) sec. 2 and sec. 7).

**What this is not.** Taking an upstream release is [`upstream-merge-and-review.md`](upstream-merge-and-review.md).
What our fork itself carries is the [change set register](change-sets/README.md).

| | |
| --- | --- |
| **Upstream** | [`IshiakiZ/ksp-ai-bridge`](https://github.com/IshiakiZ/ksp-ai-bridge) (`main`, tags `vX.Y.Z`); wiki `IshiakiZ/ksp-ai-bridge.wiki.git` (`master`) |
| **Last checked** | 2026-12-01 10:03 PM, `upstream-check.sh` 1.0.0, PASS 4, WARN 0: `main` at `v0.11.0` (`1e730cd`), in our history; the `upstream` remote fetch-only, tags `v0.7.0` to `v0.11.0` fetched; the wiki at `be03b39` (2026-11-11, written for 0.10.0), and `wiki/` is that commit with our formatting fixes (`wiki_sync.py`); 1 pull request open, no issues |
| **The rules** | [style-guide](style-guide.md) sec. 7: write a finding down at once; check it; draft in upstream's voice; **Chris decides and files** |

> **RULE 0 applies, and so does this:** nothing is filed, commented or opened on GitHub without Chris's yes for that
> one item in the current turn. Reading GitHub's public pages and API needs no sign-in and no question.

## 1. Checking upstream (read-only)

At the start of every session, and before an upstream merge:

```sh
CustomCodeBuildScripts/upstream-check.sh
```

It reports, one line each: whether upstream's `main` is in our history (and its newest release), whether the
`upstream` remote is there and fetch-only, whether `wiki/` is upstream's latest wiki with our formatting fixes
(`wiki_sync.py check`), and every upstream issue or pull request that this ledger does not know of, or that it
watches and has since closed. What to do about each WARN: session-start-and-checkpoint sec. 1 step 5.

Then update "Last checked" above, and any row whose state has moved. To look by hand at what upstream committed:
`git fetch upstream --tags`, then `git log --oneline main..upstream/main`.

## 2. Status words

| Status | Means |
| --- | --- |
| `FOUND` | Seen and written down here; not yet checked against upstream's latest, or not yet drafted |
| `DRAFTED` | Checked; the text is ready in sec. 4; waiting for Chris |
| `FILED` | Open upstream, as `IshiakiZ/ksp-ai-bridge#N` |
| `WATCHING` | Someone else's open issue or pull request that touches what we use or carry |
| `IN UPSTREAM` | In an upstream release; name the tag |
| `IN MAIN` | That release is merged into our `main`; any change set that carried it is retired |
| `NOT TAKEN` | Closed upstream without the change; say why |
| `DROPPED` | We decided not to offer it; say why |

## 3. The ledger

Newest first. Our findings are numbered `F01`, `F02`, ... (cited as `upstream-tracking F01`); a number is never
reused. Upstream's items are written in full, `IshiakiZ/ksp-ai-bridge#N`. Update a row in place when it moves, and keep
its dates.

| Item | What | Why we care | Status | Since | Evidence and checks |
| --- | --- | --- | --- | --- | --- |
| F10 | `ksp_launch` does not run the game's pre-flight checks. The game's Launch button (`EditorLogic.launchVessel`, `GetStockPreFlightCheck`) and the space centre's launch dialog (`LaunchSiteFacility.launchChecks`) run eight tests: the part count limit (`CraftWithinPartCountLimit`), the size and mass limits of the pad or runway (`CraftWithinSizeLimits`, `CraftWithinMassLimits`), `ExperimentalPartsAvailable`, `CanAffordLaunchTest`, `FacilityOperational`, `NoControlSources`, `LaunchSiteClear`. The bridge's launch (`EditorApi.cs`, `FlightDriver.StartWithNewLaunch`, line 861) checks the funds and a clear site only. | In a career, an AI can put on the pad and fly a craft the game itself would refuse: Flight 11's Orbiter 1, 26.19 t and 25 parts, flew from a level-1 pad whose limit is 18 t. Running the game's own `PreFlightCheck` (or the same tests) before the launch, refusing with its reasons, would keep the AI inside the career's rules. | `FOUND` | 2026-12-02 | 2026-12-02, reported by the playing session (KSP AI Bridge Connection) from cs10's `buildings` (pad level 1: 18 t, 20 x 15 x 15 m; VAB 30 parts) and Flight 11 (`ksp_build`'s 26.19 t). Code read: `EditorApi.cs` lines 790-862 at `v0.11.0`; the game's tests read with the probe. **Fixed in our fork by [cs11](change-sets/cs11-preflight-checks.md)** (Chris: "Add fix for F10"): the game's own tests run before the launch and reported by `ksp_build`; in the game, Orbiter 1's mass stop (build `20261202162114`). Not drafted. |
| F09 | In a career whose Tracking Station and Mission Control are not upgraded, manoeuvre nodes are not available, so `ksp_plan` and a flight plan's `{"do": "plan"}` step are refused ("Maneuver nodes are not available for this vessel (in career mode they need an upgraded Tracking Station and Mission Control)", `NavApi.cs` line 251, `PlannerApi.cs` line 45), and the plan stops at that step. Neither `ksp_plan`'s description nor the flight plan's help says so up front. | An AI that plans a circularization or a de-orbit by node in an early career finds out only when its plan stops partway through a flight. Saying it in the tool descriptions (or the plan refusing such a step before it starts) would let it fly the burn by hand from the beginning: an attitude hold, a throttle, and a `wait` on the orbit. | `FOUND` | 2026-12-02 | 2026-12-02, reported by the playing session (KSP AI Bridge Connection): `default` Flight 11 (Orbiter 1 to an 80 km orbit), the `plan` step refused with level-1 buildings; de-orbited by hand instead (a retrograde hold, throttle 0.3, `wait` `periapsis_below`). Message read in the code; descriptions in `mcp/ksp_mcp.py` (`ksp_plan`, line 1107) checked: no word of it. Not drafted. |
| F08 | An attitude hold by pitch and heading (`ksp_attitude` `pitch_heading`) can fly well off its heading during a climb: heading 115 held at 122.6 (7.6 degrees right), with the pitch lagging the commanded 45 degrees until about MET 30 s. In an earlier flight the same kind of hold was about 2 degrees off. Whether it is the hold (gains, the roll it leaves free) or the craft (drag, asymmetry) is not yet known. | A climb that drifts east or west of its heading lands far from a survey target or wastes delta-v; the AI reads the hold as met. | `FOUND` | 2026-12-02 | 2026-12-02, reported by the playing session (KSP AI Bridge Connection): `default` Flight 10 (Survey Hopper to Melrod's Dream) 7.6 degrees right of 115; Flight 7 about 2 degrees. Code not yet read (`Pilot/Autopilot.cs`, the attitude hold). Not drafted. |
| F07 | In a flight plan, a `wait` step whose `until` conditions are not met before its `timeout_s` (real seconds) counts as failed, and the plan stops there, skipping every later step (`SequenceApi.cs`: "timed out" sets the call's error; only `"optional": true` carries on). Neither `ksp_flight_plan`'s description nor `ksp_wait`'s says so, and the conditions in one `until` are "any of" (`NavApi.cs` `Met`), which `ksp_wait`'s description says but the flight plan's does not. | A plan whose wait before the parachute step times out (a slow arc, a lagging game) never arms the parachute: the crew is lost with the plan reporting a timeout. The fix may be only words in the tool descriptions, or a timed-out wait that goes on to the next step. | `FOUND` | 2026-12-02 | 2026-12-02, read in `src/AIBridge/Api/SequenceApi.cs` (the wait loop and `Interrupted`) and `NavApi.cs` (`Met`) while planning `default` Flights 7 and 8; both flights flew with every such wait optional (`ksp-ai-bridge-sessions/lessons-learned.md` L27). Not seen to fail in a flight. Not drafted. |
| F06 | A flight plan keeps running after the flight it was flying is replaced by a quickload (`ksp_flight_save` `quickload`): it went on waiting at its last step for the reloaded vessel, and a new plan was refused ("A flight plan is already running") until it was aborted. A plan that reached a staging or throttle step would act on the reloaded craft. Ending the running plan (and any autopilot program) on quickload and revert would be safer. | Found in our fourth flight, after a crash and a revert; it could have fired a stage on the pad. | `FOUND` | 2026-12-01 | 2026-12-01, `ksp-ai-bridge-sessions/default/flight-log.md` Flight 4: plan `survey2` still "running, step 14 of 14 (wait)" 446 s after it started, across the quickload of `survey2_pad`. Code not yet read. Not drafted. |
| F05 | In a flight plan, a `control` step with `stage: true` straight after another staging step fails while the game's staging cool-down lasts (`StageManager.CanSeparate` false: "Staging is locked right now ... Try again in a second."), and the whole plan stops there. The steps after it never run, and the attitude hold stays engaged. A staging step inside a flight plan could wait out the cool-down (a second or so) before it fails. | It nearly cost a crew: the steps after it were the ones that dropped the engine and let the parachute work. Found in our third flight. | `FOUND` | 2026-12-01 | `src/AIBridge/Api/FlightApi.cs` line 302 at `v0.11.0`. 2026-12-01, `ksp-ai-bridge-sessions/default/flight-log.md` Flight 3: steps 10 and 11 both `{"do": "control", "stage": true}`; step 10 fired at MET 92.9 and step 11 failed in the same frame. Not drafted; not tried on a fix. Work-around: a `wait` between them (`ksp-ai-bridge-sessions/lessons-learned.md` L14). |
| F04 | `ksp_wait` longer than one 30-second slice (`RPC_SLICE_S`) returns the **last slice's** reply: `waited_real_s` and `game_time_passed_s` (set by the plugin per request, `NavApi.cs` lines 531-532) count only that slice, and with `stop_on_event: false` the events of the earlier slices are dropped, although the event cursor has moved past them, so no later call shows them either. The tool's own text promises "every event since your last call". `watched` is right: `join_watched` adds up every slice. Keeping the first slice's start and the earlier slices' events in `wait_in_game` would fix both. | The AI misjudges how long it waited, and misses staging, burn-outs or a part lost while it waited. Found in our first flight. | `FOUND` | 2026-12-01 | `mcp/ksp_mcp.py` lines 314-343 (`wait_in_game`) at `v0.11.0`. 2026-12-01, `ksp-ai-bridge-sessions/default/flight-log.md` Flight 1: replies said 27, 10 and 4.7 s for waits whose `watched` series ran 56, 40 and 34 s; the first ended at `last_event_id` 3 with no `events`, and events 1 to 3 were never shown. Not yet drafted; not tried on a fix. Seen again 2026-12-02, `default` Flights 9 and 10 (the playing session): `waited_real_s` 15.6 and 7.7 for waits with `stop_on_event: false` that ran about 48 and 68 s (its lesson L02); and Flight 11: `waited_real_s` 29.9 while the mission time went on 244 s and the `watched` series covered 240 s. |
| F03 | The voice edition's setup (`setup_voice.sh`, `setup_voice.ps1`) upgrades pip, then installs its packages as "this version or newer" (`kokoro-onnx>=0.6`, `faster-whisper>=1.1`, `sounddevice` with no version), and uses the Kokoro model files as downloaded, with no checksum. Two setups on different days can install different code, and a new release of any package or of what it needs can break the voice edition, or bring in code nobody reviewed. Exact versions (a requirements file, with hashes at best) and a checksum for each model file would make every setup the same. | Reproducibility and supply chain: found in the [call-home review](reference/call-home-review.md) (Chris: record it, low priority). | `FOUND` | 2026-12-01 | `setup_voice.sh` lines 49-50 and the model loop after them, `setup_voice.ps1` lines 91-93, at `v0.11.0`: no `sha`, hash or `Get-FileHash` anywhere in either. Not drafted. |
| F02 | GitHub does not recognise upstream's licence: the repository page says "Other". `LICENSE` holds Ishiaki's summary of CC BY 4.0 and a link to the licence, not the licence's text, which GitHub's detector needs. The full legal code in `LICENSE` (the summary kept in the README, or in a file beside it) would let GitHub show "CC-BY-4.0", so people and tools can see the terms at a glance. | Easy help to offer; Chris noticed it on GitHub. The licence itself is fine and is Ishiaki's to word. | `FOUND` | 2026-12-01 | 2026-12-01, GitHub API `repos/IshiakiZ/ksp-ai-bridge/license`: path `LICENSE`, `spdx_id` `NOASSERTION`; our fork the same. Not drafted. |
| F01 | The wiki's [Tools and autopilots](../wiki/Tools-and-autopilots.md) table has no row that names `ksp_weather`; it appears only in the paragraph about `ksp_status` with `all: true`. The server offers it (`python3 mcp/ksp_mcp.py tools`: 44 tools, `ksp_weather` among them). | A small gap in upstream's documentation, the kind of help that is easy to offer. Low priority. | `FOUND` | 2026-12-01 | 2026-12-01: every other tool name the server lists is in that page. Not yet drafted: which row it belongs in (Telemetry, beside `ksp_air`?) is upstream's call. |
| [`IshiakiZ/ksp-ai-bridge#1`](https://github.com/IshiakiZ/ksp-ai-bridge/pull/1) | Pull request from an outside contributor: "Panel: typing box wraps/scrolls; panel text follows UI scale + A-/A+" | The first outside pull request upstream has had. How it is taken (merged, or applied by hand into a release commit) shows how our own pull requests would go. It changes the in-game panel, so any change set of ours there would collide with it. | `WATCHING` | 2026-11-30 | 2026-12-01: open, not merged (GitHub API). |

## 4. Drafts

Text ready to file, one sub-section per item (`### F01 -- <title>`), in upstream's voice
([style-guide](style-guide.md) sec. 3.2): what was seen, on what (system, KSP version, mod version), the smallest way to
see it again, what was expected, and for a pull request how it was tried. None yet.

## History

| When | What |
| --- | --- |
| 2026-12-02 | F10: `ksp_launch` skips the game's pre-flight checks (Flight 11's 26.19 t craft from an 18 t pad), from the playing session's reading of cs10's `buildings`. |
| 2026-12-02 | F09: a plan's `plan` step refused in a career with level-1 buildings, not said up front (`default` Flight 11); F04 seen again (Flight 11). Both from the playing session's notes. |
| 2026-12-02 | F08: a pitch-and-heading hold 7.6 degrees off its heading in a climb (`default` Flight 10); F04 seen again (Flights 9 and 10). Both from the playing session's notes. |
| 2026-12-02 | F07: a flight plan's `wait` that times out fails the plan, undocumented (found planning `default` Flights 7 and 8). |
| 2026-12-01 | F06: a flight plan survives a quickload (found in `default` Flight 4). |
| 2026-12-01 | F05: a flight plan's second staging step in a row fails on the staging cool-down and stops the plan (found in `default` Flight 3). |
| 2026-12-01 | F04: `ksp_wait` reports only its last slice (found in the first flight, `default` Flight 1; Chris: "lessons learned"). |
| 2026-12-01 | F03: the voice setup's unpinned packages and unchecked model files (Chris, form `Mac-1201-b6ec`: record it). |
| 2026-12-01 | F02: GitHub shows upstream's licence as "Other" (Chris: "check the GitHub for a LICENSE"). |
| 2026-12-01 | sec. 1: the check is `CustomCodeBuildScripts/upstream-check.sh` (code, wiki, issues and pull requests against this ledger), run every session (Chris: "check regularly for any changes, as we should the upstream code"). |
| 2026-12-01 | Written, with the first check of upstream (`v0.11.0`, the same as ours), `IshiakiZ/ksp-ai-bridge#1` to watch, and F01 (Chris: "participate in identifying and helping out to make it better"). |
