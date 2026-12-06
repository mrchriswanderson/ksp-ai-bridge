---
name: netcode-gambetta-03
description: "Review note on Gabriel Gambetta's 'Fast-Paced Multiplayer' part III, entity interpolation: why other players cannot be predicted, dead reckoning and where it fails, showing others slightly in the past between two known states; what it means for LunaMultiplayer"
metadata:
  status: current -- review note
  owner: Chris
  written: 2026-12-05
---

# Part III: entity interpolation

**Source:** <https://www.gabrielgambetta.com/entity-interpolation.html>

## The article, in our words

- **Others cannot be predicted.** The server sends updates only now and then (every 100 ms in his example). In a
  fast game a player starts, stops and turns at will, so their last speed says little about their next position.
  Simply drawing each update as it comes would make others jump every 100 ms.
- **Dead reckoning:** extrapolate from the last position, speed and heading until the next update, then correct.
  Good for things that move predictably (a fast car, a ship); poor for things that change course suddenly, where the
  corrections are large.
- **Interpolation:** use only real server data and draw others **in the past**: with updates at 900 and 1000 ms,
  move them between those two states from 1000 to 1100 ms. Smooth and true, one update interval late.
- **The result:** "the user's player is seen in the present and the other entities are seen in the past." Each
  player's view differs slightly; it matters for precise acts (aiming), which part IV takes up.

## What it means for LMP

- LMP interpolates others' craft: shown 0.25 to 2.5 s in the past (`VesselCommon.PositionAndFlightStateMessageOffsetSec`,
  the two players' pings, clamped), from positions sent every 50 ms when players are near and every 150 ms for
  uncontrolled craft near them (`IntervalSettingsDefinition.cs`).
- **Orbits are the perfect case for dead reckoning.** A craft on rails in a stable orbit follows Kepler exactly, so
  LMP shows it where it will be at your time, even across subspaces (LMP wiki, Timewarp). A craft in the air or on a
  suborbital path cannot be extrapolated and stays where last seen.
- **Docking to a craft another game flies** is the precise act here: the docking game sees the target up to 2.5 s
  late (LMP issue #380, our lmp-cs01). A target nobody flies, or one held still, removes the error.
- See [model-check.md](model-check.md), G6 and G7.
