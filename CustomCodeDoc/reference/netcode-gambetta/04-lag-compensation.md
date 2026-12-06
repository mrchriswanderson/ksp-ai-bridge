---
name: netcode-gambetta-04
description: "Review note on Gabriel Gambetta's 'Fast-Paced Multiplayer' part IV, lag compensation: the server rebuilding the moment a player saw to judge a precise act, the unfairness it accepts, and the series' summary; what it means for LunaMultiplayer"
metadata:
  status: current -- review note
  owner: Chris
  written: 2026-12-05
---

# Part IV: lag compensation

**Source:** <https://www.gabrielgambetta.com/lag-compensation.html>

## The article, in our words

- **The problem:** with others shown in the past (part III), a perfectly aimed shot can miss, because the target on
  screen was about 100 ms old.
- **The fix:** the client sends the shot with its exact time and aim. The server keeps a timed history, rebuilds the
  world as that player saw it at that moment, and judges the shot there, then tells everyone.
- **The cost falls on the target:** it can be hit a moment after it reached cover. He accepts that as the lesser
  unfairness: missing a shot that could not be missed would be worse.
- **The whole series, summed up:** the server takes timed inputs and sends regular snapshots; each client predicts
  its own movement and reconciles with the server; others are interpolated in the past; lag compensation handles
  precise, time-critical acts. He credits Glenn Fiedler's "Gaffer On Games" articles and Valve's latency
  compensation notes.

## What it means for LMP

- LMP has no server that judges acts. For a dock the **docking game's view decides**, and the others take the
  result. Our lmp-cs01 makes that explicit in the target's game: "Coupling of ... not done here; the joined vessel
  comes with the next proto update". That is the series' choice: favour the one acting.
- The station slot of [lmp-time-slots](../lmp-time-slots.md) removes the need: with the target still and nobody else
  flying near it, every game's view of it is the same.
- See [model-check.md](model-check.md), G8.
