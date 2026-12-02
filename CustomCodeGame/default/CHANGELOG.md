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
