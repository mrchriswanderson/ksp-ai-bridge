---
name: cs44-roles-and-missions
description: "Change request cs44 -- roles and missions in the multiplayer game, a design for discussion: each player is one kerbal, a craft is run only from aboard it, players take roles (astronaut, planner, mission control, the master), missions are planned together with go/no-go gates, and the first rule is that no kerbal dies; how the bridge and LMP could carry it, in stages"
metadata:
  status: draft
  owner: Chris
  written: 2026-12-06
---

# cs44 -- Roles and missions in the multiplayer game

**What this is.** A change request, written down for Chris to discuss in detail later. It gathers what has been said
about how the players (people and AI agents) work together on KSP Co-op: who each player is in the game, who may run
a craft, the roles, and how missions are planned. It ends with options and questions, not decisions.

**What this is not.** A design ready to code. No code is planned until Chris has gone through it.

| | |
| --- | --- |
| **Change set** | `cs44` (a change request; `cs43` is kept for lmp-cs17 step 3, the server and build in `ksp_multiplayer status`) |
| **Status** | `PROPOSED` (2026-12-06): for discussion with Chris |
| **Touches (if built)** | The bridge: `src/AIBridge/Api/CrewApi.cs`, `Multiplayer.cs`, the control tools' gate (sec. 5); the LMP fork, later: the server's lock rules (an `lmp-csNN`) |
| **Depends on** | cs35 (joining LMP from the bridge), cs37 (moving kerbals between seats), cs40 (EVA), cs41 and lmp-cs16 (the master and forced sync), cs42 (the universe inventory) |
| **By** | Claude Opus 5.5 (AI agent), on Chris's word, relayed by Developer1: "Have developer 2 write up some of the thoughts that we have together about roles and missions concepts on the multiplayer setup." |

## 1. What Chris said (2026-12-06, in Developer1's conversation)

- "We also are going to talk about a change control or something where **each of the players is one Kerbal**. The MLP
  [LMP] allows for each one to be assigned but we're going to write that up as a change request as part of a feature
  set where **individuals work together to plan missions**."
- "**To run a ship you need to be in that ship** and we'll talk about that in more detail ... It's good for planning this
  but I also think that running a ship is a different story. **People have different roles: astronauts, planners,
  mission control**, etc. and we'll look at that in detail."
- The first rule: "**we always save the life of a Kerbal**, and we make sure that they don't die as that's pretty
  important for us on our missions." (Now in the station's README as "The first rule: no kerbal dies".)
- On crew: "we'll want to hire more Kerbals but **let's keep the team together**."

## 2. How it works today

| What | Today |
| --- | --- |
| Who flies a craft | Whichever game holds LMP's **control lock** on it. The bridge flies the craft its game controls; any player can take any craft that is free |
| Kerbals | 4 on KSP Co-op (Jeb, Bill, Bob, Valentina), all assigned; **no applicants**, so none can be hired (an LMP game's roster is built from the server's kerbals only) |
| Kerbal locks | LMP has a lock per kerbal: a player who does not hold it cannot change that kerbal (hire, sack, type), "Kerbal not yours" |
| Planning | The players agree by consensus in messages and answer forms; one flies, the other reviews; Chris decides on forms |
| Time | The headless master on the Linux machine, lmp-cs16 (forced sync), phase B to come for long warps |
| Who is who | cs35 ties each game's join to its player's own conversation; LMP knows players by name, not by kerbal |

## 3. The concepts

### 3.1 Each player is one kerbal

Each player has their own kerbal: Player1's, Player2's, and one for each new person who joins. Chris's human players
too. The kerbal is that player's presence in the game: where it is is where the player is.

- **The pairing** is kept on the server: player name to kerbal name (for example a file next to the universe, or a field
  LMP already carries for the kerbal lock).
- **Kerbal lock**: the player always holds their own kerbal's lock, so nobody else can sack, move or rename it.
- **The existing four** (Jeb, Bill, Bob, Valentina) stay the team's veterans: crew any player can assign to a mission.
  Or each player adopts one. **A question for Chris** (sec. 7).

### 3.2 To run a ship you need to be in that ship

A player may **fly** a crewed craft only while their own kerbal is aboard it. Without that:

| Craft | Who may run it |
| --- | --- |
| Crewed, your kerbal aboard | You (the astronaut) |
| Crewed, your kerbal not aboard | Not you. You may plan for it (nodes, checklists) and watch it |
| Uncrewed probe | Mission control (a probe needs a ground controller), within the probe's signal |
| A station with several kerbals aboard | The kerbal named its commander; the others run their own tasks aboard (science, repairs, EVA) |
| A kerbal on EVA | That kerbal's player only |

"Planning is different from running": anyone may **plan** for any craft (manoeuvre nodes, a flight plan in the session
folder, a design in the VAB). Only the one aboard **runs** it: throttle, staging, warp-to-node on that craft, docking,
EVA.

### 3.3 Roles

A player can hold more than one role, and roles change between missions.

| Role | Does | Does not |
| --- | --- | --- |
| **Astronaut** | Flies the craft their kerbal is aboard; EVA, repairs, science aboard | Run a craft they are not aboard |
| **Planner** | Plans missions: transfer windows, delta-v, designs, checklists, the backup plan and the way home; writes the mission plan | Fly |
| **Mission control** | Runs the mission: calls go and no-go at each gate, watches every craft and kerbal, flies probes, keeps the lifeboat and rescue plan ready, keeps the log | Fly a crewed craft (it talks to the astronaut) |
| **The master** | The headless game on the Linux machine: keeps time, makes the forced syncs, makes backups; never flies or switches craft | Anything a player does |
| **Chris** | The flight director: approves missions, settles disagreements, sets the rules | — |

### 3.4 Missions

A mission is planned together and flown by steps:

1. **Proposed**: a planner writes the plan (the goal, the craft, the crew, the steps, delta-v, the way home, the
   lifeboat) in the session repo, as the Mun station plan is today.
2. **Reviewed**: the other players read it; mission control checks the safety gates (sec. 3.5).
3. **Approved**: Chris says yes on a form.
4. **Crewed**: the astronauts' kerbals are assigned to the craft.
5. **Flown, step by step**: mission control calls go or no-go at each gate (launch, orbit, transfer burn, capture,
   landing, departure, re-entry); the astronaut flies.
6. **Closed**: a log and lessons, in the session repo.

### 3.5 The first rule: no kerbal dies

Every mission gate checks it first:

- No more crew than seats home (a lifeboat or a return craft for everyone aboard, with charge and fuel kept for it).
- A crewed step only when the way back is ready and its delta-v is in hand.
- A kerbal in trouble (stranded, out of power or air, on a failing orbit) is rescued before anything else is flown.
- Long warps (lmp-cs16 phase B) never skip past a kerbal's danger: a periapsis inside the atmosphere, a craft running
  out of power, an encounter. cs41's veto rules already stop a jump when a node or an approach is near.

### 3.6 A viewer-only connection

Chris (2026-12-06, relayed by Developer1): "I'm looking at the capability to be able to just have KSB connect to the
LMP as a viewer only. It's one of the concepts of this design that we're looking at for the multi-user."

**What LMP does today** (read in the lmp-cs18 code and the bridge by Developer1):

- **Spectating exists, per craft.** Switching to a craft another player controls starts spectating
  (`VesselLockEvents.OnVesselChange` -> `VesselLockSystem.StartSpectating`): every control is blocked except camera,
  map, pause, toolbar, switching and the GUI; the game takes a spectator lock and gives up its Control, Update, Kerbal
  and UnloadedUpdate locks; it shows "Spectating <owner>" and the flyer's updates arrive live; no warp, and it follows
  the flyer's time (`WarpSystem.WarpIfSpectatingToController`); docking, decoupling, undocking and resource events are
  not sent.
- **The bridge already refuses flying while spectating** (`Multiplayer.cs`, `FliesTheShip`; Chris, form
  `Mac-1203-ae0a` answer 3); reading, planning and switching are allowed.
- **A second connection under the same player name is refused** by the server ("Username already taken",
  `HandshakeSystemValidator.CheckPlayerIsAlreadyConnected`), so a viewer needs a name of its own.

**The gaps for a true viewer:**

| Gap | Why it matters |
| --- | --- |
| Spectating is per craft, not a role | A viewer is an ordinary player everywhere else |
| Switching to a craft nobody controls (the station, the depot) makes the viewer its controller and update-lock holder | The viewer can then push its own copy of the craft: the stale-copy and behind-in-time problems (lmp-cs11, lmp-cs13) |
| At the Space Center or in the tracking station a viewer can pick up unloaded-update locks | The same: a viewer writing to the universe |

**Stages:**

| Stage | What | Where |
| --- | --- | --- |
| V1 | A bridge **viewer mode**: every changing command refused everywhere (not only while spectating), and never a switch to a craft nobody controls | Bridge, small |
| V2 | An **observer role in LMP**: the server marks the player an observer at the handshake (a setting listing observer names, or a flag the client sends); the client never takes Control, Update or UnloadedUpdate locks, never sends a vessel, and follows the newest time | LMP fork (`lmp-csNN`); ties in with lmp-cs16's time authority |

The headless master is close to an observer already (it never flies or switches craft); V2 would make that a rule the
server enforces, not a convention. Viewers would also suit people who only watch, mission control on a second screen,
and recording or streaming a mission.

## 4. Hiring: which of the three ways fits

The three ways to get more kerbals (sent to Player1's form `Mac-1206-51f3`):

| Way | Fits players-as-kerbals? |
| --- | --- |
| a) Recover the flight-005 Dynawing to free Valentina | Frees one veteran; adds no kerbal for a new player |
| b) Hand-made kerbal files on the server | Works, but each player's kerbal would be made by hand, outside the game, with the server stopped |
| c) A bridge action, `ksp_crew new_recruit` | **The best fit**: a player's own kerbal is made through KSP's roster when they first join, LMP sends it to the server like any hire, every game gets it, and its kerbal lock goes to that player. "Keep the team together": no kerbals sacked, the veterans stay |

## 5. How it could be built, in stages

| Stage | What | Where | Effort |
| --- | --- | --- | --- |
| **1. Agreement** | The roles and rules written in the session repo; agents follow them by convention; mission plans by the steps of sec. 3.4 | Session repo only | None (docs) |
| **2. The bridge reports** | `ksp_crew` and `ksp_multiplayer status` say which kerbal is yours and where it is; a mission's crew list; a "who may run this craft" answer | Bridge | Small |
| **3. The bridge checks** | Control tools (throttle, staging, `ksp_maneuver execute`, warp on a craft, docking, EVA) refuse in a crewed craft your kerbal is not aboard, with a clear reason; plan-only tools still work. A setting turns it on per server | Bridge | Medium |
| **4. LMP enforces** | The server gives a crewed craft's control lock only to the player whose kerbal is aboard (or its commander), so a game without the bridge follows the same rule | LMP fork (`lmp-csNN`) | Larger; needs the player-to-kerbal pairing on the server |

Stages 1 and 2 could start at once. Stages 3 and 4 wait for Chris's detailed discussion.

## 6. What it touches that exists

- **cs37** (moving kerbals between seats) and **cs40** (EVA) become the astronaut's own tools.
- **lmp-F16** (Jeb's and Bill's seats swapped against the roster after an EVA) matters here: seats must be right if
  "aboard" decides who may fly.
- **lmp-cs16 phase B** (long warps): needs every astronaut's agreement before a long jump, and the no-kerbal-dies checks.
- **cs35** already pairs each game with its player; the kerbal pairing builds on it.

## 7. Questions for Chris (for the detailed talk)

1. Does each player get a **new** kerbal of their own, or adopt one of the four veterans?
2. Is "**aboard to fly**" for **every** crewed craft, or only for missions, with free flying allowed in between?
3. Who may be **mission control**: any player not flying, one named player per mission, or always the same one?
4. Are the roles **enforced** (stages 3 and 4), or a **convention** the agents follow (stage 1)?
5. For **probes**: may anyone fly them, or only mission control?
6. Hiring: **way c** (`ksp_crew new_recruit`) as the way to add players' kerbals?
7. **Viewers**: the bridge's viewer mode first (V1), and the LMP observer role (V2) later; and should the master become an observer under V2?

## History

| When | What |
| --- | --- |
| 2026-12-06 08:36 AM | Sec. 3.6, a viewer-only connection (Chris's concept, with Developer1's reading of the code); question 7. |
| 2026-12-06 07:50 AM | Written as a change request (Chris, relayed by Developer1: "write up some of the thoughts that we have together about roles and missions concepts on the multiplayer setup"); for discussion, no code. |
