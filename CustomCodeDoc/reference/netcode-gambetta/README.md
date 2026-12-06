---
name: netcode-gambetta
description: "Review notes on Gabriel Gambetta's series 'Fast-Paced Multiplayer' (five articles: client-server architecture, client-side prediction and server reconciliation, entity interpolation, lag compensation, the live demo), each in our own words with short quotes and the link, and a check of whether LunaMultiplayer and our designs model his recommendations, with Player1's eight station-sync recommendations of 2026-12-05 mapped onto them"
metadata:
  status: current -- review notes
  owner: Chris
  written: 2026-12-05
---

# Gabriel Gambetta's "Fast-Paced Multiplayer": review notes

**What this is.** Chris, 2026-12-05: "create Markdown of the files from Gabriel Gambetta's series and put them in the
reference for review and see if we model his recommendation and design". The articles are Gabriel Gambetta's own
work; these are our notes on them, in our words, with short quotes. Read the originals at the links.

| Note | Article |
| --- | --- |
| [01-client-server-architecture.md](01-client-server-architecture.md) | Part I, <https://www.gabrielgambetta.com/client-server-game-architecture.html> |
| [02-prediction-and-reconciliation.md](02-prediction-and-reconciliation.md) | Part II, <https://www.gabrielgambetta.com/client-side-prediction-server-reconciliation.html> |
| [03-entity-interpolation.md](03-entity-interpolation.md) | Part III, <https://www.gabrielgambetta.com/entity-interpolation.html> |
| [04-lag-compensation.md](04-lag-compensation.md) | Part IV, <https://www.gabrielgambetta.com/lag-compensation.html> |
| [05-live-demo.md](05-live-demo.md) | The live demo, <https://www.gabrielgambetta.com/client-side-prediction-live-demo.html> |
| **[model-check.md](model-check.md)** | **Do we model his recommendations?** Each recommendation against LMP and our designs (lmp-cs01, lmp-cs11, lmp-cs13, the time slots), and Player1's R1 to R8 |

The short form is in [ksp-multiplayer-options](../ksp-multiplayer-options.md) sec. 4.

## History

| Date | Change |
| --- | --- |
| 2026-12-05 | Written: five notes and the model check (Chris's request above); Player1's recommendations of the same day in the model check. |
