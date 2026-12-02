---
name: game-changelog-default
description: The change log of the career save "default" -- one entry per change to the space program (tech researched, buildings upgraded, craft designed or changed, contracts accepted or completed, crew hired or lost, flights flown), newest first, with the real date and the game date.
metadata:
  status: current -- append-only
  owner: Chris
  written: 2026-12-01
---

# Change log -- save `default`

**What this is.** What changed in this save's space program, and when. Append-only, **newest first**. Each entry
gives the real date (Los Angeles) and the game date, what changed, who asked for it, and the funds, science and
reputation after it when they moved.

**What this is not.** The detail of each flight is in [`flight-log.md`](flight-log.md); this says only what the
flight changed. Where the game stands now is [`game-resume.md`](game-resume.md).

---

## 2026-12-02 (`Y1 D02 00:30`) -- Two contracts accepted

- **Asked by:** Chris: "Can you accept the Mk16 parachute test (22,500) and the nearby WinterOwl survey (13,063)?"
  Accepted by the agent with the bridge's `contract_accept` (cs02), the first contracts not accepted by the player.
- **Mk16 test** (Research & Development Department, `218cf36c`): stage a Mk16 while flying over Kerbin at 3,000 to
  8,000 m and 130 to 290 m/s. Advance 9,000, completion 22,500, 6 reputation, 3 science; 426 days to do it.
- **WinterOwl survey** (WinterOwl Aircraft Emporium, `50424d18`): a crew report in flight below 19,300 m near
  Dawton's Secret (0.7769 S, 73.8176 W). Advance 7,042, completion 13,063, 2 reputation; 2,078 days to do it.
- **Funds** 192,116 -> 208,158 (the two advances). Mission Control's 2 slots are full.
- Game time had moved from `Y1 D01 00:51` to `Y1 D02 00:30` with the game left at the Space Center overnight.

## 2026-12-02 (`Y1 D01 00:51`) -- Flight 6: survey 3 completed; the parachute order changed

- **Asked by:** Chris: "Can you run the next lauch for the next contract?"
- **Flight 6** ([flight log](flight-log.md)): the Kerbal Motion LLC survey (flying above 18,200 m) **completed**;
  Jebediah home. No accepted contracts are left.
- **Funds** 181,016 -> 192,116; **science** 20 -> 24.5 (Crew Report from Kerbin's upper atmosphere); **reputation**
  25.8 -> 27.8.
- **Rules:** after Chris's review, the spent stage is separated before the parachute is armed
  ([flight-rules](../flight-rules.md) P1).

## 2026-12-01 (`Y1 D01 00:27`) -- Flight 5: survey 2 completed; a third survey accepted

- **Asked by:** Chris ("Revert, then test first", after Flight 4).
- **Flight 5** ([flight log](flight-log.md)): the Moving Parts Experts Group survey **completed**; Jebediah home.
- **Funds** 148,600 -> 181,016; **science** 18.8 -> 20; **reputation** 21.9 -> 25.8.
- **Accepted by the player** (about `UT 1367`, before Flight 4): a Kerbal Motion LLC survey: a crew report while
  flying **above** 18,200 m near 1.107 N, 76.335 W (22.5 km from the pad, bearing 304). Not flown.

## 2026-12-01 (`Y1 D01 00:26`) -- Flight 4 crashed; Jebediah killed; reverted

- **Flight 4** ([flight log](flight-log.md)): the survey counted, then the pod crashed with the parachute shut and
  Jebediah was killed (reputation 21.9 -> 13.8). Chris chose to revert to the pad quicksave `survey2_pad`, so none of
  it stands.

## 2026-12-01 (`Y1 D01 00:21`) -- Flight 3: survey 1 completed

- **Flight 3** ([flight log](flight-log.md)): the Sean's Cannery survey **completed**; Jebediah home.
- **Funds** 128,323 -> 151,722 (the craft 3,122, the contract, recovery); **science** 13.5 -> 18.8 (Crew Report over
  the Grasslands, 3.5); **reputation** 18 -> 21.9.

## 2026-12-01 (`Y1 D01 00:21`) -- Flight 2 crashed; Jebediah killed; reverted

- **Flight 2** ([flight log](flight-log.md)): the survey counted, then the pod crashed with the parachute never armed
  and Jebediah was killed (funds 149,096, reputation 11.9). Chris chose to revert to the pad quicksave `survey1_pad`,
  so none of it stands.

## 2026-12-01 (`Y1 D01 00:18`) -- Craft "Survey Hopper" designed

- **Asked by:** Chris: "Can you lanch a rocket to fulfill the contracts that we've lined up?"
- Mk16, Mk1 pod, TD-12 decoupler, 4 FL-T100, LV-T45 "Swivel", 4 basic fins; staging engine, parachute, decoupler.
  12 parts, 4.68 t, 3,122 funds, 1,706 m/s in vacuum, lift-off TWR 3.6 ([lessons-learned](../lessons-learned.md) L16).

## 2026-12-01 (between `Y1 D01 00:04` and `00:13`) -- Research, and two surveys accepted, by the player

- **Researched:** Basic Rocketry (FL-T100, LV-T45 "Swivel", RT-10 "Hammer") and Engineering 101 (TD-12 decoupler,
  Communotron 16, 2HOT thermometer, and the TR-18A, which `ksp_parts` did not list): science 23.5 -> 13.5.
- **Accepted:** two surveys over Kerbin, each a crew report while flying low: Sean's Cannery (below 19,100 m near
  0.876 N, 76.241 W, 20.4 km from the pad) and Moving Parts Experts Group (below 16,700 m near 1.720 S, 76.230 W,
  24.4 km). Advances 7,725 and 7,726: funds 112,872 -> 128,323.

## 2026-12-01 (`Y1 D01 00:04`) -- Flight 1 recovered: first launch, first science, first records

- **Asked by:** the player in the panel ("Build me a rocket for the first mission"), then Chris ("Launch").
- **Flight 1** ([flight log](flight-log.md)): `First Flight`, Jebediah, a hop to 15.3 km and a splashdown off the
  shore; recovered.
- **Funds** 25,000 -> 112,872; **science** 0 -> 23.5; **reputation** 0 -> 18. No contract was accepted.
- **Science subjects:** Crew Report while flying over Kerbin's Shores (3.5), Mystery Goo Observation while flying at
  Kerbin (7), Recovery of a vessel returned from a flight over Kerbin (5). The other 8 science is not itemised in the
  save.
- **World firsts and records** (the save's `ProgressTracking`): first launch (crewed), first crew to survive
  (Jebediah), first splashdown on Kerbin (crewed), first science from Kerbin; records: altitude 15,285 m, speed
  608 m/s, distance 3,498 m, depth 0.9 m.
- **Contracts newly on offer** afterwards: "reach space" and "orbit Kerbin" (world firsts), 3 surveys, 4 part tests
  ([game-resume](game-resume.md)).

## 2026-12-01 (`Y1 D01 00:00`) -- Craft "First Flight" designed

- **Asked by:** the player in the panel: "Build me a rocket for the first mission".
- Mk16 parachute, Mk1 pod, RT-5 "Flea", 4 basic fins, Mystery Goo. 8 parts, 2.44 t, 2,122 funds, 868 m/s in vacuum
  (736 at sea level), lift-off TWR 6.6. Saved in the VAB as `First Flight`
  ([lessons-learned](../lessons-learned.md) L05).

## 2026-12-01 (`Y1 D01 00:00`) -- The career begins

- Save `default`: career, Normal preset, 25,000 funds, no science or reputation; the Start node; all buildings at
  level 1; crew Jebediah, Valentina, Bill and Bob. Made by the player before the first session played it.
