---
name: netcode-gambetta-01
description: "Review note on Gabriel Gambetta's 'Fast-Paced Multiplayer' part I, client-server game architecture: the authoritative server, dumb clients, and the latency that model costs; what it means for LunaMultiplayer"
metadata:
  status: current -- review note
  owner: Chris
  written: 2026-12-05
---

# Part I: client-server game architecture

**Source:** <https://www.gabrielgambetta.com/client-server-game-architecture.html> (the article's sections:
introduction, the problem of cheating, authoritative servers and dumb clients, dealing with networks, summary).

## The article, in our words

- **Start from cheating.** In a game with others, one player who cheats spoils it for all, so the design assumes
  players will try. His rule: "Always assume the worst".
- **The server is the authority.** It alone keeps and changes the game's state. A client sends what the player does
  (keys pressed, commands) and shows what the server sends back: a "privileged spectator". A changed client then
  cannot give itself health or walk through walls, because the server holds those values.
- **The price is the round trip.** A message to the server and back takes 100 ms or more, 200 to 500 ms on a busy
  network. If the client waits for the server before showing a move, the game feels slow; fine for a turn-based
  game, not for a fast one. The rest of the series is about hiding that delay without giving up the server's
  authority.

**Terms:** authoritative server (the one source of truth); dumb client (sends inputs, shows state, decides
nothing); lag (the delay between an input and its visible result).

## What it means for LMP

- LMP's server is **not** authoritative in this sense: KSP's physics runs only in the games, so the server cannot
  simulate a craft. It stores the craft copies and positions the games send, and authority is spread among the
  games by locks (the game holding a craft's Control or Update lock speaks for it).
- Cheating is not our concern (our own two games); **stale data** is: a game that holds a lock and an old copy
  writes the old copy for everyone (the station's orbit, twice on 2026-12-05). The same rule applies to it:
  assume a client's copy may be old.
- See [model-check.md](model-check.md), G1 and G2.
