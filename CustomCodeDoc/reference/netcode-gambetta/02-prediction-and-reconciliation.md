---
name: netcode-gambetta-02
description: "Review note on Gabriel Gambetta's 'Fast-Paced Multiplayer' part II, client-side prediction and server reconciliation: acting on your own input at once, numbering inputs, the server's acknowledgement, replaying what it has not yet seen, and waiting for the server on what cannot be undone; what it means for LunaMultiplayer"
metadata:
  status: current -- review note
  owner: Chris
  written: 2026-12-05
---

# Part II: client-side prediction and server reconciliation

**Source:** <https://www.gabrielgambetta.com/client-side-prediction-server-reconciliation.html>

## The article, in our words

- **Prediction.** The client sends each input to the server and also applies it at once, so the player sees the
  result without waiting. It works because the game is deterministic: the same state and input give the same
  result, so the client can assume the server will agree. The server stays the authority; a changed client fools
  only its own screen.
- **The problem it makes.** Under lag the server's answers describe the past. If the player pressed several keys,
  the server's position lags the predicted one, and the character jumps back and forth.
- **Reconciliation.** Every input gets a sequence number. The server's updates say the number of the last input it
  processed. The client drops the inputs the server has done, takes the server's state, and replays the inputs the
  server has not seen yet. The client's "present" is the server's last state plus the inputs still in flight.
- **Wait for the server on what cannot be undone.** Movement can be corrected; a death cannot. His example: show the
  damage at once, but "you shouldn't actually update the health of the character until the server says so."
- **Not solved here:** several players at once; the next parts cover them.

## What it means for LMP

- **Prediction:** each game flies its own craft with KSP's full physics, at once. LMP trusts it for that craft, so
  there is nothing to reconcile for your own craft.
- **Reconciliation is what LMP lacks for everyone else's craft.** No craft copy carries a number saying which
  version it is or was based on; the periodic sync compares craft ids only; a copy with the same part count is
  taken as unchanged. A game can keep an old copy indefinitely (lmp-cs11, lmp-cs13).
- **Irreversible acts:** a dock, an undock and a removal are decided in one game and sent. Our lmp-cs01 makes the
  target's game wait for the server's copy of a dock instead of acting on its own; LMP's server checks the Control
  lock before a removal.
- See [model-check.md](model-check.md), G3 to G5; Player1's R1 and R3 are reconciliation.
