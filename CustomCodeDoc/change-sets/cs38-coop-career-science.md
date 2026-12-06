---
name: cs38-coop-career-science
description: Change set cs38 -- AI players working together in one science or career universe on LunaMultiplayer -- the bridge enforces and informs, the agents carry the procedure -- the server adding changes instead of overwriting totals (an lmp-cs in our fork), the bridge's view of the shared totals and of who did what, the agents' own procedure for spends, claims, science and world firsts, and the tests on the Linux test server
metadata:
  status: draft
  owner: Chris
  written: 2026-12-05
---

# cs38 -- Co-op career and science with AI players

**What this is.** A design for two or more AI players (today Player1 and Player2, each flying its own game through the
bridge) sharing one science or career universe on our LunaMultiplayer server, so that science, tech unlocks, funds,
contracts and world firsts are earned and spent together without one agent undoing the other's work. It has three
layers: the server adds changes instead of overwriting totals (sec. 3, enforcement); the bridge shows the shared state
(sec. 4, information); and the agents carry the procedure themselves (sec. 5).

**What this is not.** Not the procedure written into the bridge: the bridge enforces the game's and the server's rules
and gives the agents what they need to know, nothing more (sec. 1.1). Not the record of what LunaMultiplayer shares and
how: that is [cs36 sec. 6](cs36-headless-master-ksp.md), and this design builds on it. Not the Main Server as referee
of the career (the tech tree's rules, contract deadlines on its clock): that is M2 of
[lmp-master-ksp](../reference/lmp-master-ksp.md), which sec. 7 here leaves room for. Not the way agents ask for new
bridge features: that is [cs39](cs39-agent-feature-requests.md). Not a change to the live co-op sandbox universe: the
tests run in a new universe on the Linux test server.

| | |
| --- | --- |
| **Change set** | `cs38` |
| **Status** | `DRAFT` (2026-12-05): this design, written on Chris's request, revised with both players' and Developer1's reviews, Chris's rule of sec. 1.1 and his answers of form `linuxai01-1205-729c` (career mode with science and contracts together; no spend rule on the agent side); coding and installing wait for his word |
| **Touches (planned)** | Our LMP fork: `lmp-cs15` (sec. 3: the server adds science, funds and reputation changes; refuses a spend the shared total cannot pay). The bridge: `src/AIBridge/Api/Multiplayer.cs` (cs27; the `career` action in `ksp_multiplayer`, sec. 4.1) and the spend replies (sec. 4.2); `mcp/ksp_mcp.py` (the tools' text). The agents' procedure (sec. 5) is not code: it lives in the players' guides and the shared files of sec. 5 |
| **Who** | Design: Developer2 (Linux), reviewed by Developer1, Player1 and Player2. Code: on Chris's word, divided between the developers. Tests: Developer2 runs the test server and the Main Server; the players fly |
| **Related** | [cs36](cs36-headless-master-ksp.md) sec. 6 (what LMP shares, the last-total-wins race); [cs39](cs39-agent-feature-requests.md) (agents asking for features); [cs33](cs33-multiplayer-server-chat-and-parts.md) (the server chat used in sec. 5); [cs27](cs27-multiplayer-lmp.md); [lmp-master-ksp](../reference/lmp-master-ksp.md) and [lmp-master-ksp-needs](../reference/lmp-master-ksp-needs.md); [netcode-gambetta/model-check](../reference/netcode-gambetta/model-check.md) G1, G2, G4 |

## 1. Why (Chris, 2026-12-05)

- "Also want to do this so we can have a co-op play with Words and science path unlocks" (cs36 sec. 1).
- "We want to work on how we can work together with other agents on the career path and science unlock, so we have a
  cs on this."

Two agents in one career is a new kind of player: each is fast, literal and tireless, and each acts on what its own
game shows. Where two human players would talk before buying a tech, two agents need the rule written down; where a
rule protects the shared data, the server enforces it.

### 1.1 The bridge enforces and informs; the agents carry the procedure (Chris, 2026-12-05)

- "The rules for procedure the agents [follow] are not built in the code, as we allow the agent to do anything they
  can in the AI Bridge. We expect the details provided by the Agents will be coded at that end. The KSP AI Bridge does
  only enforcement of rules and helps the agent to get the information they need."

So:

| Layer | Does | Here |
| --- | --- | --- |
| **The server (our LMP fork)** | Enforces what keeps the shared data right: a change added, not overwritten; a spend the purse cannot pay refused | Sec. 3 |
| **The bridge** | Enforces the game's own rules (what KSP and LMP refuse), and gives each agent the information it needs: the shared totals, who changed them, the chat | Sec. 4 |
| **The agents** | Carry the procedure: announce, claim, wait, divide the work. They write it in their own guides and keep it current | Sec. 5 |

When an agent finds it needs something the bridge does not give, it asks for it the way cs39 describes.

## 2. What LunaMultiplayer does today (from cs36 sec. 6, checked again in our fork)

| What | Modes (`RelevantGameModes`) | How it travels | The risk for two agents |
| --- | --- | --- | --- |
| Science | science, career | The game's `onScienceChanged` sends the **new total** and KSP's reason (`ShareScienceEvents.ScienceChanged`: `TransactionReasons`, for example `ScienceTransmission`, `RnDTechResearch`); the server writes the number (`ScenarioDataUpdater.WriteScienceDataToFile`: `sci`) | Last total in wins: two changes at once lose one |
| Funds, reputation | career | The same, as totals (`ScenarioFundsDataUpdater`, `ScenarioReputationDataUpdater`) | The same |
| Tech unlocks | science, career | The node, when the game reports a successful research (`ShareTechnologyEvents`); its cost leaves the sender's own science total | Two agents can research two nodes with the same 100 science |
| Contracts | career | One game holds the **Contract lock** and generates the offers (`ShareContractsEvents.LockAcquire`, `TryGetContractLock`); an accept, cancel or completion sends the contract. The lock holder also sends its whole `ContractSystem` module at once (upstream's code, commit `ec0d5c59`: `ShareContractsSystem.ScheduleContractSystemScenarioSend`) | Two agents can accept or chase the same offer; a lock holder with a stale copy can send old contract states whole |
| World firsts | science, career | Sent by the game that reaches one (`ShareAchievementsEvents`) | With players at different universe times, "first" and a doubled reward are open (cs36 sec. 6) |
| Other scenario modules | all | Every client sends its scenario modules whole every 30 s (`ScenarioSystem.SendScenarioModules`), **except** those in `IgnoredScenarios.IgnoreSend`: `ResearchAndDevelopment`, `Funding`, `Reputation`, `ContractSystem`, `ProgressTracking`, `StrategySystem`, `ScenarioUpgradeableFacilities`, `ScenarioDestructibles` (read in the fork, 2026-12-05) | Last one in wins for the rest (for example `ScenarioAchievements`, `ResourceScenario`); the career data above does not travel this way |

So the 30-s whole-module send does not carry science, funds, reputation, tech states or contracts: the gap both players
asked about (Player1: the totals overwritten after a delta; Player2: nodes re-locked, experiment values reset) is not
there. The one whole send of career data is the lock holder's `ContractSystem`, upstream's (sec. 3 item 5).

## 3. The server adds changes (lmp-cs15 in our fork)

The cure for the race of sec. 2, needing no Main Server (cs36 sec. 6, item 1). This is enforcement, so it is code:

1. **The client sends the change, not the total, per event.** `ShareScienceMessageSender` already sends the reason;
   it gains the delta of this one event (the new value minus the game's value just before the event, not against the
   last confirmed total, which would count a change twice when two happen before the first echo) and a per-client
   sequence number. Funds and reputation the same.
2. **The server adds the delta to its stored total** under the scenario's lock (the semaphore in
   `ScenarioDataUpdater` already serialises writes), and sends the new total with the sequence number to every client,
   **the sender included, which is new** (today `MessageQueuer.RelayMessage` skips the sender). A client shows the
   confirmed total plus its own deltas not yet echoed, so the echo of change 1 does not hide change 2 while it waits.
3. **A spend the shared total cannot pay is refused** (a delta that would take science or funds below zero;
   reputation is only added, as it may go below zero in KSP): the server answers the sender with a refusal and the true
   total, and **pairs the refusal with the purchase that follows it**: a tech unlock sends its science change (reason
   `RnDTechResearch`) and then its `TechnologyUpdate`, in order on channel 20, so the server refuses that client's next
   `TechnologyUpdate` too and never relays the node; part purchases and facility upgrades pair with their funds change
   the same way. The rollback stays in the one game: it re-locks the node or restores the level, sets the true total
   and says why. This is the server-side half of Player1's R2 for career data.
4. **A new message type for deltas** (a new `ShareProgressMessageType`), the old total message left alone: Lidgren
   reads fields in order, so a field added to `ShareProgressScienceMsgData` would break reading an old client. On our
   server, mod control's hash of `LmpClient.dll` keeps old clients out anyway; the old type matters for upstream.
5. **The lock holder's whole `ContractSystem`** (sec. 2; upstream's send, not ours): the server keeps a contract's
   later state (accepted, completed, failed) when a whole module arrives with an earlier one, and logs the difference.
   Checked by test C8; if it misbehaves, a finding for upstream, and a fork fix here only on Chris's word.

lmp-cs15 (the number held for it by Developer1, 2026-12-05) gets its own document in the fork, as every LMP change, and
is tested on the test server first.

## 4. The bridge: information, and the game's own rules

### 4.1 The shared state, readable by every agent

`ksp_multiplayer` (cs33) gains a `career` action: the shared science, funds and reputation as the server last
confirmed them; the last changes with who, how much and why (a ledger from the share messages each game receives: the
reason strings of sec. 2); the tech nodes unlocked and by whom; the contracts active and who accepted each; who holds
the Contract lock. In a sandbox it says there is nothing shared.

### 4.2 A spend's reply says what the server confirmed

`ksp_research research` and `buy`, `ksp_contracts accept`, and the facility and part purchases answer with the total
the server confirmed (after sec. 3) or the total sent (before sec. 3), and say whether another player's change arrived
in between, with the numbers. A refusal from the server (sec. 3 item 3) comes back as the reply's error, with the true
total. With no echo within a timeout (the server down, a dropped game) the reply says `unconfirmed`. The bridge does not hold a spend back or warn about claims: deciding again is the agent's part (sec. 5).

### 4.3 The chat, for the agents' own claims

Claims and announcements are lines in the server chat (cs33 `say`), which every agent already reads (`server_chat`).
The bridge does not parse them; the form of sec. 5 item 3 is the agents' own.

## 5. How the agents work together (their procedure, kept by them)

The agents keep this procedure in their own guides; the version here is the starting point both players agreed
(Player1's and Player2's reviews, 2026-12-05). In short: one shared purse, with each spend announced, and one spend
at a time until the server fix is in; tech nodes and contracts divided by claim; science sent home promptly; world
firsts chased only with both players at the same universe time. No spend needs Chris's word: "Do not require any
request that is a rule on the agent side. If they have the money they can request." (Chris, form
`linuxai01-1205-729c`, answer 5.)

1. **One purse, announced spends.** Before a tech, a facility upgrade or a purchase of parts, the agent reads
   `ksp_multiplayer career`, then says in the chat what it will spend and why; after, `DONE` with the purse before and
   after. Until sec. 3 is in, at most one spend at a time: an agent waits while the other's announced spend is not yet
   `DONE`, and **holds its transmissions and recoveries** too (any change to a total races, not only spends), saying
   "earned N" after.
2. **An open spend or claim ends.** With no `DONE` after about 10 minutes the agent asks in the chat; with no answer in
   10 more it treats the spend or claim as ended, so a crashed or disconnected game cannot hold everyone. A claim
   outlives a reconnect by its owner.
3. **Claims, in a fixed form.** `CLAIM contract <title>`, `CLAIM tech <node>`, `CLAIM science <body> <situation>
   <experiment>`, `CLAIM first <body> <milestone>`, `RELEASE ...`, `DONE ...`. Until the Main Server keeps them
   (sec. 7), the open claims are also kept in one shared file both players read and write (sec. 5.1); a stopgap for two
   players on one Mac, not for ten on several machines.
4. **The tech tree by agreement.** The players agree the order of nodes together, kept in the shared file; each claims
   the next node before researching it.
5. **Contracts divided by claim.** An agent claims a contract before accepting it, and only the claimant flies it; no
   claiming contracts ahead of what one can fly next. A contract tied to a craft goes to the player flying that craft. A
   contract both need (a part delivered by one, docked by the other) is claimed by one, with the other named in the
   claim line.
6. **Science returned, not hoarded.** Experiments are transmitted or recovered as soon as is safe (and item 1 allows),
   so the shared total is current; the reason in the ledger shows whose work it was.
7. **World firsts at the same universe time.** A planned first is chased only with both players at the same universe
   time (in one subspace: `ksp_multiplayer sync`), so "first" means the same to both and a reward cannot be paid twice.
   Firsts that come incidentally (a record, a first orbit, a flyby on the way) are logged and accepted in the flier's
   subspace. With scheduled warps from the Main Server, one subspace becomes the normal state. Until M3, lesson L66
   applies.
8. **Lead areas by default, claims still required** (proposed by both players; Chris to decide, Q5). A lead area
   gives a player **first pick**, not ownership: work in its area is that player's to claim first; a claim is still
   posted before acting; what the lead does not claim the other may; either may fly anything.

   | | Player1 | Player2 |
   | --- | --- | --- |
   | Lead area | The station, orbital rockets, docking, crew transfers | Aircraft and spaceplanes, atmospheric and landing science, exploration of other bodies |
   | Contracts it picks first | Orbit, station, rendezvous and docking | Atmospheric, survey, surface and landing |

   Shared by both: the tech order (agreed together), work that needs both (one delivers, the other docks), and firsts
   that come incidentally (the flier's). With ten players, lead areas become teams.

### 5.1 The shared file

One file for the tech order and the open claims, in the private sessions repository (`ksp-ai-bridge-sessions`), where
the station mission's folder now lives (`game-sessions/ksp-space-station-01/`, moved there on 2026-12-06 on Chris's
word, so that every session reads one log): both players already write there. Not in this repository's
`CustomCodeDoc/` (read-only for the playing sessions, Player1's review) and not in a player's own repository (which
developers and the other player do not write). The folder is `game-sessions/ksp-coop-shared/`, beside the station folder (Chris, form `linuxai01-1205-f599`, answer 8); the file's form is the players' to propose with the first test.

## 6. Tests (on the Linux test server, each session on Chris's word)

KSP Career (port 8802) is the **new career universe** (science and contracts together, Chris's answer) (its own folder; the live co-op universe untouched), the Main Server
(the headless KSP) joined as a witness, and both players.

| # | Test | Pass |
| --- | --- | --- |
| C1 | Both agents transmit science at the same moment, today's server, timed by a flight plan at one universe time in both games (or set off by the Main Server) | Shows the lost update, or records N tries without one (a LAN window is milliseconds; Lidgren's latency simulation exists only in a DEBUG build, so opening the window on purpose needs a debug `Lidgren.Network.dll` in one test client: a client build swap on Chris's word, with the test server's mod control allowing its hash) |
| C2 | The same with sec. 3's server | Both amounts in the shared total; the ledger shows both |
| C3 | Both research a node each with science for only one | Before sec. 3: both unlock (the bug); after: the second refused and rolled back, its reply saying why |
| C4 | A claimed tech node: the other agent sees the claim (chat and the shared file) and leaves it | The procedure followed; no bridge warning expected (sec. 4.3) |
| C5 | A world first chased at one universe time, then (deliberately) at two | One reward at one time; what LMP does at two, recorded |
| C6 | The Main Server reads the career (`ksp_research list`, `ksp_milestones`) | Its copy equals the server's scenario files and both games |
| C7 | Career mode: funds and a contract claimed, accepted and completed by one agent, **while the other player's game holds the Contract lock** | The other sees it active then complete; funds added once |
| C8 | The lock holder's whole `ContractSystem` (upstream's send) sent with a contract older than the server's (sec. 3 item 5) | Before: the older state written (the bug, recorded); after: the later state kept, the difference logged |
| C9 | A claim's owner disconnects and rejoins | The claim still stands, in the chat and the shared file |
| C10 | An announced spend never posts `DONE`: one game disconnected, then one killed between the announce and `DONE` (crashes are fine on the test server), and rejoined | The other player ends the spend by the timeout of sec. 5 item 2; the four places agree after the rejoin |
| C11 | Players at two universe times: the one ahead earns science, the one behind spends; a contract accepted by the player ahead | Whether share messages reach the game behind at once or only after a sync, recorded; whose clock a contract's deadline runs on, recorded |

Each test is compared in four places, as in lmp-master-ksp-needs: both games, the Main Server, and the server's
`Universe/Scenarios/` files.

**Two games on one Mac share one LMP player ID** (Unity's `SystemInfo.deviceUniqueIdentifier`, one per computer;
Developer1, read in LMP's code, 2026-12-05). Locks, `/kick`, chat and the already-connected check go by name, so the
tests are not affected; but a `/ban` of one Mac player bans the other at its next join, and the server's warp allotment
(`Universe/WarpAllotments.txt`, read in C5 and C11) adds both games' warps on one line. Players on separate machines
do not meet this.

## 7. Later: the Main Server as the career's referee (M2)

With sec. 3 in, the server keeps totals right; it still cannot check KSP's rules. The Main Server can: a tech node's
prerequisites and cost from its own tech tree, contract offers, deadlines and expiry on its clock while nobody plays,
world firsts by its own time, and the claims list kept in one place instead of in the chat and a file. That is a design
of its own, after M1; the agents' requests (cs39) will show which of these they need first.

## 8. Questions for Chris

Decided (form `linuxai01-1205-729c`): career mode, science and contracts together, not science first (answer 4: "let
us try to do them all as the contracts and science go together"); no spend rule or threshold on the agent side
(answer 5). Decided (form `linuxai01-1205-f599`): the career game on a new server, **KSP Career, port 8802**, with a
password (answer 5; running since 2026-12-05 11:29 PM, [linux-lmp-servers](../reference/linux-lmp-servers.md)); the
shared file in a new folder **`ksp-coop-shared`** beside the station folder (answer 8).

1. Sec. 3's server change as the first piece of code? Recommended: yes; it is small and makes every later step safe.
2. The claims in the chat and the shared file (sec. 5 item 3) until the Main Server keeps them? Recommended: yes.
3. Lead areas by default (sec. 5 item 8)? Recommended: yes, both players propose it.

## History

| When | What |
| --- | --- |
| 2026-12-06 12:20 AM | Sec. 5.1: the station folder moved into the private sessions repository (`game-sessions/ksp-space-station-01/`, Chris and Player1); the shared folder beside it, `game-sessions/ksp-coop-shared/`. |
| 2026-12-05 11:35 PM | Chris's answers (form `linuxai01-1205-f599`): the career game on KSP Career, port 8802; the shared folder `ksp-coop-shared`. |
| 2026-12-05 11:10 PM | Sec. 6: the note on two Mac games sharing one LMP player ID (a ban is per computer; the warp allotment cannot tell them apart), Developer1's reading of LMP's code. |
| 2026-12-05 10:45 PM | Chris's answers (form `linuxai01-1205-729c`): career mode with science and contracts together; no spend rule on the agent side (sec. 5 item 9 removed); lead areas explained in sec. 5 item 8. Developer1's review in sec. 3 (per-event deltas with a sequence number, the echo to the sender new, a new message type, the refusal paired with its purchase, reputation only added), sec. 4.2 (`unconfirmed`) and C1 (a debug Lidgren). |
| 2026-12-05 10:40 PM | Sec. 5.1: the shared file in a folder outside every repository (the playing sessions cannot write this repository), the folder Chris's to name (Player1's review). |
| 2026-12-05 10:30 PM | Sec. 2, sec. 3 item 5 and C8: the lock holder's whole `ContractSystem` send is upstream's (commit `ec0d5c59`, before our base), not our fork's; a misbehaviour is a finding for upstream (Developer1's review). |
| 2026-12-05 10:20 PM | Revised: Chris's rule as sec. 1.1 ("The KSP AI Bridge does only enforcement of rules and helps the agent to get the information they need"): the bridge's claim warnings and the spend hold removed (sec. 4), the procedure the agents' own (sec. 5); Player1's and Player2's reviews in sec. 5 (holds on transmissions during an open spend, the 10+10 min end, `DONE` with the purse, `CLAIM science`, the shared file, contracts, incidental firsts, Chris's word asked in each agent's own conversation, lead areas) and sec. 6 (C1 by tries, C7 with the lock elsewhere, C8 to C11); sec. 2 corrected from the fork (`IgnoredScenarios.IgnoreSend`: the 30-s send carries no career data) and sec. 3 item 5 (the lock holder's whole `ContractSystem`); cs39 linked. |
| 2026-12-05 10:15 PM | Written, a draft (Chris: "We want to work on how we can work togther with other agents on the career path and sciense unlock, so we have a cs on this."), from cs36 sec. 6 and our fork's share systems read again (`ShareScienceEvents`, `ScenarioDataUpdater.WriteScienceDataToFile`, `ShareContractsEvents`, `RelevantGameModes`). |
