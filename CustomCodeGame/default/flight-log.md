---
name: flight-log-default
description: Every flight flown in the career save "default", newest first -- who asked for it, the craft and crew, the timeline with the game's numbers, the science, the rewards, what went wrong and the lessons it taught.
metadata:
  status: current -- append-only
  owner: Chris
  written: 2026-12-01
---

# Flight log -- save `default`

**What this is.** One entry per flight, **newest first**, written when the flight ends (recovered, lost, or left in
flight) and amended if more is learned. Numbers come from the bridge's tool results and the save file; times are
mission elapsed time (`MET`) unless marked `UT`.

**What this is not.** What a flight changed in the space program is summed up in [`CHANGELOG.md`](CHANGELOG.md); what
carries over to other flights is in [`../lessons-learned.md`](../lessons-learned.md).

| Flight | Real date | Game date | Craft | Crew | Goal | Result |
| --- | --- | --- | --- | --- | --- | --- |
| 6 | 2026-12-01 | `Y1 D01` | Survey Hopper | Jebediah | Survey 3 (Kerbal Motion LLC), flying high | Success: contract completed, landed in the highlands, recovered |
| 5 | 2026-12-01 | `Y1 D01` | Survey Hopper | Jebediah | Survey 2 (Moving Parts Experts Group), second try | Success: contract completed, landed, recovered |
| 4 | 2026-12-01 | `Y1 D01` | Survey Hopper | Jebediah | Survey 2 (Moving Parts Experts Group) | **Crashed, Jebediah killed; reverted to the pad** (the contract had counted) |
| 3 | 2026-12-01 | `Y1 D01` | Survey Hopper | Jebediah | Survey 1 (Sean's Cannery), second try | Success: contract completed, landed, recovered |
| 2 | 2026-12-01 | `Y1 D01` | Survey Hopper | Jebediah | Survey 1 (Sean's Cannery) | **Crashed, Jebediah killed; reverted to the pad** (the contract had counted) |
| 1 | 2026-12-01 | `Y1 D01` | First Flight | Jebediah | A first crewed hop, with science | Success: splashdown, recovered |

---

## Flight 6 -- Survey Hopper to survey spot 3, flying high (2026-12-01, `Y1 D01`)

| | |
| --- | --- |
| **Asked by** | Chris: "Can you run the next lauch for the next contract?" (the one accepted contract) |
| **Flown by** | Claude Opus 5.5 (`claude-opus-5-5`), flight plan `survey3` (13 steps, every safety step in it, no `quicksave` step); session `ksp-ai-bridge-46` (cs02) asked to hold off hot-reloading until the flight was over, and did |
| **Craft** | `Survey Hopper`; parachute `minAirPressureToOpen` set to 0.01 on the pad; quicksave `ai_survey3_pad` at `UT 2724` |
| **Crew** | Jebediah Kerman |
| **Contract** | Kerbal Motion LLC survey: a crew report in flight **above** 18,200 m near Jebediah's Wonder, 1.107 N, 76.335 W (Grasslands, 568 m; 22.5 km from the pad, bearing 304.1) |
| **Result** | **Success.** The report counted about 6 km from the spot at 18.5 km up; the contract completed (13,250); the pod landed at 6 m/s, 1,910 m above sea level, and was recovered |

**Timeline:**

| MET | What happened |
| --- | --- |
| 0 to 5.8 s | Straight up at 0.8 throttle to 400 m; then `pitch_heading` 50, heading 302 |
| 27.5 s | Apoapsis past 22.5 km: engine off at 7.1 km up, 663 m/s (393 across the ground); `surface_prograde` |
| about 31 s | 17.1 km from the spot, bearing 303.9: on track |
| 58 s | 18.5 km up, climbing: crew report run (Crew Report from Kerbin's upper atmosphere, 4.5 science) |
| 64 s | "contract completed ... paid 13250 funds, 2 reputation" (from cs02's build); 5.0 km from the spot |
| 82.3 s | The top, 21.3 km: attitude hold off, parachute armed (engine still on); it half-opened at once |
| 82 to 190 s | Down on the half-open parachute: fastest 393 m/s at about 17.8 km, 160 m/s by 4 km above the ground |
| about 217 s | 3 km above the ground (about 5.1 km above sea level, over the highlands): engine dropped |
| about 238 s | Parachute fully open between about 660 and 400 m above the ground: 151 -> 37 -> 10 m/s |
| 302.1 s | Landed at 6 m/s, 1,910 m above sea level |
| -- | Recovered at `UT 3065` |

**Rewards:** funds 181,016 -> 177,894 (the craft) -> 191,109 (the contract) -> 192,116 after recovery; science 20 ->
24.5; reputation 25.8 -> 27.8.

**What went wrong:** nothing in the flight. In review (Chris, 2026-12-02), the order was wrong: the parachute was
armed with the engine stage still on, as in Flights 3 to 5, so the landing depended on the later staging step; now
[flight-rules](../flight-rules.md) P1 (L26). It also came down over high ground, which the plan allowed for by using
height above the ground (P7).

**Lessons:** [lessons-learned](../lessons-learned.md) L19, L25, L26; [flight-rules](../flight-rules.md).

---

## Flight 5 -- Survey Hopper to survey spot 2, second try (2026-12-01, `Y1 D01`)

| | |
| --- | --- |
| **Asked by** | Chris, after Flight 4's crash: "Revert, then test first" (work out a descent that opens the parachute high, say what changed, then fly) |
| **Flown by** | Claude Opus 5.5 (`claude-opus-5-5`), flight plan `survey2_try2`; after its quicksave step stalled, the parachute by hand and a short plan `survey2_descent` |
| **Craft** | `Survey Hopper`, from the pad quicksave `ai_survey2_pad` |
| **Crew** | Jebediah Kerman |
| **Contract** | Moving Parts Experts Group survey: a crew report while flying below 16,700 m near 1.720 S, 76.230 W (Grasslands, 24.4 km from the pad, bearing 226) |
| **What changed from Flight 4** | The parachute armed at the top of the arc with the engine still on, the attitude hold let go at the same moment, the engine dropped at 4 km; the boost cut at an apoapsis of 16 km instead of 15 ([lessons-learned](../lessons-learned.md) L21, L22) |
| **Result** | **Success.** The crew report counted 2.1 km from the spot, 13.4 km up; the pod landed at 5.9 m/s and was recovered |

**Timeline:**

| MET | What happened |
| --- | --- |
| 0 to 5.8 s | Straight up at 0.8 throttle to 400 m; then `pitch_heading` 45, heading 223.5 (2.5 degrees left of the bearing, after Flights 2 and 3 drifted right) |
| 25 s | Apoapsis past 16 km: engine off at 5.6 km up, 564 m/s (351 m/s across the ground) |
| 68.4 s | The top, 14.9 km. Step 9, `quicksave`, stayed "running" and wrote no file ([lessons-learned](../lessons-learned.md) L23) |
| about 82 s | Plan aborted; attitude hold off and the parachute armed by hand: "Safe to deploy? Safe", and it half-opened at once |
| 87.8 s | 2.1 km from the spot, 13.4 km up, 331 m/s (289 across), falling at 160 m/s. Crew report run; funds 148,600 -> 170,398 (the contract) |
| 149 s | 4 km: engine dropped (plan `survey2_descent`); the pod at 193 m/s |
| about 165 to 170 s | Parachute fully open between about 870 and 450 m above the ground: 178 -> 106 -> 15 m/s |
| 229.5 s | Landed at 5.9 m/s, 293 m above sea level, in the grassland |
| -- | Recovered at `UT 1678` |

**Rewards:** funds 151,722 -> 148,600 (the craft) -> 170,398 (the contract) -> 181,016 after recovery; science 18.8 ->
20; reputation 21.9 -> 25.8. The crew report itself was worth nothing more: the Grasslands report was already
recovered in Flight 3.

**What went wrong:** the plan's `quicksave` step stalled at the top, so the parachute had to be armed by hand; it was in
time because the top of the arc leaves a minute or more ([lessons-learned](../lessons-learned.md) L23).

**Lessons:** [lessons-learned](../lessons-learned.md) L19, L21 to L23.

---

## Flight 4 -- Survey Hopper to survey spot 2: crashed, Jebediah killed, reverted (2026-12-01, `Y1 D01`)

| | |
| --- | --- |
| **Asked by** | Chris: "Can you lanch a rocket to fulfill the contracts that we've lined up?" (the second of the two) |
| **Flown by** | Claude Opus 5.5 (`claude-opus-5-5`), flight plan `survey2` (14 steps, with Flight 3's fixes: a `wait` between the two staging steps and the attitude hold let go) |
| **Craft** | `Survey Hopper`; quicksave `ai_survey2_pad` on the pad at `UT 1372` |
| **Crew** | Jebediah Kerman |
| **Contract** | Moving Parts Experts Group survey (as Flight 5) |
| **Result** | **Crashed.** The crew report counted 288 m from the spot and the contract paid, but the parachute never opened: the pod hit the ground at about 150 m/s and Jebediah was killed. Chris chose to revert to the pad quicksave |

**Timeline:**

| MET | What happened |
| --- | --- |
| 0 to 24.2 s | As Flight 5, but engine off at an apoapsis of 15 km: 480 m/s, 321 m/s across the ground |
| about 68 s | The top, 13.9 km, 6.7 km short of the spot |
| about 100 s | 288 m from the spot, 8.6 km up, 395 m/s: crew report run; funds 148,600 -> 170,398 |
| 105.8 s | 7 km: parachute armed (stage 1) |
| 106.7 s | 6.7 km: engine dropped (stage 0), attitude hold off. The pod at 421 m/s; the plan worked as written |
| about 113 to 128 s | The pod slowed only from 399 to 237 m/s by 670 m above the ground, and 156 m/s at 174 m: the parachute was never rated safe and stayed shut |
| 131.4 s | "structural failure at Mk16 Parachute", "crash: Mk1 Command Pod hit Terrain", "crew member killed: Jebediah Kerman". Reputation 21.9 -> 13.8 |
| -- | Chris, asked: "Revert, then test first". Quickload `survey2_pad`; the plan `survey2` was still running and was aborted ([lessons-learned](../lessons-learned.md) L24) |

**What went wrong:**

1. **The descent was planned on Flight 3's luck.** Flight 3's parachute had opened only 600 m up (L18), and this arc was
   higher and faster (apoapsis 15 km against 12.5). The pod reached thick air too fast for "deploy when safe"
   ([lessons-learned](../lessons-learned.md) L21).
2. **Nobody watched the parachute's state.** The part menu says "Safe to deploy?"; a look after arming would have
   shown it waiting.

**Lessons:** [lessons-learned](../lessons-learned.md) L19, L21, L24.

---

## Flight 3 -- Survey Hopper to survey spot 1, second try (2026-12-01, `Y1 D01`)

| | |
| --- | --- |
| **Asked by** | Chris: "Can you lanch a rocket to fulfill the contracts that we've lined up?"; after Flight 2's crash, Chris chose "Revert to pad save" |
| **Flown by** | Claude Opus 5.5 (`claude-opus-5-5`), with flight plan `survey1_try2` (13 steps: the boost, the cut-off, and the parachute and engine drop at 6.5 km) |
| **Craft** | `Survey Hopper` ([lessons-learned](../lessons-learned.md) L16), from the pad quicksave `ai_survey1_pad` |
| **Crew** | Jebediah Kerman |
| **Contract** | Sean's Cannery survey: a crew report while flying below 19,100 m near 0.876 N, 76.241 W (Grasslands, 20.4 km from the pad, bearing 300) |
| **Result** | **Success.** The crew report counted 2.0 km from the spot, 3.8 km up; the contract completed; the pod landed at 5.2 m/s in the grassland and was recovered |

**Timeline:**

| MET | What happened |
| --- | --- |
| 0 s | Lift-off at 0.8 throttle, straight up |
| 5.8 s | 400 m: `pitch_heading` 45, heading 300 |
| 22 s | Apoapsis past 12.5 km: engine off at about 4.5 km up, 472 m/s (267 m/s across the ground); `surface_prograde` |
| 33 s | 15.3 km from the spot, about 8 km up |
| 61 s | The top, 11.4 km |
| 70 s | 6.7 km from the spot (bearing 291 against a track of 300: about 1.2 km to the side), 10.9 km up, 236 m/s |
| 92.9 s | 6.5 km up: parachute armed (step 10). Step 11, the engine drop, **failed** on the staging cool-down and the plan stopped ([lessons-learned](../lessons-learned.md) L14, [upstream-tracking](../../CustomCodeDoc/upstream-tracking.md) F05) |
| about 96 s | Engine dropped by hand; crew report run |
| 101.6 s | 2.0 km from the spot, 3.8 km up, 341 m/s: the contract had paid (funds 150,696). Attitude hold let go by hand |
| about 112 s | Parachute fully open about 600 m above the ground: 180 -> 40 m/s in about 2 s |
| 178.4 s | Landed at 5.2 m/s, 414 m above sea level, in the grassland |
| -- | Recovered at `UT 1316` |

**Science:** Crew Report while flying over Kerbin's Grasslands, 3.5, plus recovery. Science 13.5 -> 18.8 with the
contract's 1.

**Rewards:** funds 125,201 (after the craft) -> 150,696 when the contract completed -> 151,722 after recovery;
reputation 18 -> 21.9.

**What went wrong:** the flight plan stopped at its second staging step, so the engine drop and the release of the
attitude hold were done by hand, late; the parachute opened low ([lessons-learned](../lessons-learned.md) L14, L18).

**Lessons:** [lessons-learned](../lessons-learned.md) L13, L14, L16 to L19.

---

## Flight 2 -- Survey Hopper to survey spot 1: crashed, Jebediah killed, reverted (2026-12-01, `Y1 D01`)

| | |
| --- | --- |
| **Asked by** | Chris: "Can you lanch a rocket to fulfill the contracts that we've lined up?" |
| **Flown by** | Claude Opus 5.5 (`claude-opus-5-5`): flight plan `survey1_boost` for the boost, then direct commands |
| **Craft** | `Survey Hopper`, new ([lessons-learned](../lessons-learned.md) L16); quicksave `ai_survey1_pad` on the pad at `UT 1116` |
| **Crew** | Jebediah Kerman |
| **Contract** | Sean's Cannery survey (as Flight 3) |
| **Result** | **Crashed.** The crew report counted and the contract paid, but the parachute was never armed: the pod hit the ground at 428 m/s and Jebediah was killed. Chris chose to revert to the pad quicksave, which undid the flight, the death and the contract's pay |

**Timeline:**

| MET or UT | What happened |
| --- | --- |
| MET 0 to 20.4 s | Up to 400 m, then `pitch_heading` 65, heading 300; engine off when the apoapsis passed 13 km: 4.2 km up, 440 m/s, only 159 m/s across the ground |
| `UT 1165` | 9.5 km up and climbing, 16.8 km from the spot: far too short |
| `UT 1190` to `1196` | At the top (11.7 km): an extra burn at 0.3 throttle, `pitch_heading` 35; 262 m/s across the ground, 12.0 km to go |
| `UT 1216` | 11.4 km up, 7.4 km to go, 213 m/s across, falling at 87 m/s |
| `UT 1238` | 7.7 km up, 3.3 km to go, 189 m/s across, **falling at 263 m/s**. Nothing yet armed for the descent |
| about `UT 1245` | Crew report run (it counted) |
| `UT 1259` | Quicksave `ai_survey1_check1`, then the save read to see the contract's state: `Complete` |
| MET 131.4 s | "crash: Mk1 Command Pod hit Kerbin" at 428 m/s; "crew member killed: Jebediah Kerman". Funds 125,166 -> 149,096 (the contract), reputation 18 -> 11.9 |
| -- | Chris, asked: "Revert to pad save". Quickload `survey1_pad`: back on the pad at `UT 1118`, Jebediah alive |

**What went wrong:**

1. **The parachute and the engine drop were left to later tool calls** instead of being in the flight plan. From
   `UT 1238` the pod had about 25 s; the crew report, a quicksave and reading the save used them all
   ([lessons-learned](../lessons-learned.md) L11).
2. **The checking was slow**: a quicksave and reading the save took two calls where `ksp_status` (funds) would have
   taken one ([lessons-learned](../lessons-learned.md) L13).
3. **The boost climbed too steeply** (pitch 65 held from 400 m, cut at 13 km), so the rocket fell about 8 km short
   and needed an extra burn worked out in flight while it coasted past its top ([lessons-learned](../lessons-learned.md)
   L12, L17).

**Lessons:** [lessons-learned](../lessons-learned.md) L11 to L13, L15, L17, L19, L20.

---

## Flight 1 -- First Flight, a hop to 15.3 km (2026-12-01, `Y1 D01`)

| | |
| --- | --- |
| **Asked by** | The player in the panel: "Build me a rocket for the first mission"; then Chris: "Lanuch" (launch) |
| **Flown by** | Claude Opus 5.5 (`claude-opus-5-5`) through KSP AI Bridge 0.11.0 (development build), by direct commands (`ksp_control`, `ksp_wait`, `ksp_science`), no flight plan |
| **Craft** | `First Flight`: Mk16 parachute, Mk1 pod, RT-5 "Flea", 4 basic fins, Mystery Goo. 2.44 t (2.53 t on the pad), 2,122 funds, 868 m/s in vacuum, lift-off TWR 6.6 |
| **Crew** | Jebediah Kerman (pilot), chosen by KSP |
| **Contract** | None accepted |
| **Result** | **Success.** Up to 15,285 m, down by parachute into the sea off the shore at 5.8 m/s; Jebediah fine; recovered |

**Timeline:**

| MET | Altitude | What happened |
| --- | --- | --- |
| -- | 70 m (pad) | On the pad at `UT 81`; quicksave `ai_first_flight_pad` at `UT 93`; science held back for the top |
| 0 s | 70 m | SAS on, stage 1: the Flea lit |
| about 9 s | about 3,400 m | Flea burned out; vertical speed at most 571 m/s, top speed 608 m/s (record); pitch had leaned to about 82 degrees |
| 58 s | 15,285 m | The top (altitude record); crew report and Mystery Goo run, "flying low" over Kerbin's Shores |
| 67 s | 14,660 m | Stage 0: Mk16 armed (it opens when safe) |
| about 107 s | about 6,400 m | Chute half-open: the fall slowed from 276 to 230 m/s |
| about 134 s | about 500 m | Chute fully open: 191 -> 57 -> 14 -> 7 m/s within about 7 s |
| 161 s | 0 m | Splashdown at 5.8 m/s, off the shore (at most 3,498 m from the Space Center) |
| -- | -- | Recovered at `UT 264`; back to the Space Center |

**Science** (recovered): Crew Report while flying over Kerbin's Shores 3.5, Mystery Goo Observation while flying at
Kerbin 7, Recovery of a vessel returned from a flight over Kerbin 5. Science 0 -> 23.5 in all.

**Rewards:** funds 25,000 -> 112,872, reputation 0 -> 18, with no contract (world firsts and records; the save does not
itemise them, [lessons-learned](../lessons-learned.md) L10).

**What went wrong:** nothing in the flight. Around it:

- The player's two panel messages waited 34 minutes and 29 s, because no Claude session was connected
  ([lessons-learned](../lessons-learned.md) L01).
- The `ksp_wait` replies said 27, 10 and 4.7 s for waits of about 56, 40 and 34 s, and the burn's events (1 to 3) were
  never shown: a bug in the bridge ([lessons-learned](../lessons-learned.md) L02,
  [upstream-tracking](../../CustomCodeDoc/upstream-tracking.md) F04).

**Not tried:** science on the pad (held back for the top, where it pays more); transmitting (the pod's antenna was not
used); a flight plan.

**Lessons:** [lessons-learned](../lessons-learned.md) L01, L02, L04 to L10.
