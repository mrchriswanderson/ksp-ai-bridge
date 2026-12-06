---
name: netcode-gambetta-05
description: "Review note on Gabriel Gambetta's live demo of client-side prediction, reconciliation and entity interpolation: its settings, what each toggle changes, and its conclusions"
metadata:
  status: current -- review note
  owner: Chris
  written: 2026-12-05
---

# The live demo

**Source:** <https://www.gabrielgambetta.com/client-side-prediction-live-demo.html> (runs in the browser; worth
trying with the settings below).

## What it shows, in our words

- Three views side by side: Player 1, the server, Player 2. Each player moves a ball left and right.
- **Settings:** each player's lag (Player 1 starts at 250 ms), the server's update rate (starts at 3 a second),
  and per player the toggles prediction, reconciliation, interpolation, and showing the server's positions.
- **No prediction:** your ball moves only after the round trip; at 250 ms it feels slow.
- **No lag:** in step, but jerky at 3 updates a second; smooth at 60.
- **Prediction and reconciliation on:** your own ball is smooth and immediate even at 500 ms and one update a
  second; an outline shows the server's last position.
- **They do nothing for the other player's ball,** which still jumps once per server update.
- **Interpolation on:** the other ball moves smoothly, slightly in the past (outlines show the two server positions
  used). At a low update rate it seems to change speed; at 10 a second that mostly goes.
- **Its conclusions:** prediction and reconciliation make a game feel responsive even on a bad network and belong in
  almost any client-server game; interpolation is what smooths everyone else.
- The demo's code is plain JavaScript in the page, under 500 lines; he describes it as not production quality.

## What it means for LMP

- The demo's two balls are our two games' craft: each game's own craft is "predicted" (KSP flies it locally); the
  other's is interpolated. What the demo does not show, and LMP adds, is **two players at different times**
  (subspaces): there is no single server timeline for its outlines to come from. See [model-check.md](model-check.md),
  G9.
