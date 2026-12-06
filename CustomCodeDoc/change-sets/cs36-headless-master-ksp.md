---
name: cs36-headless-master-ksp
description: Change set cs36 -- the headless master KSP on the Linux machine, kept in step with the players' games -- one manifest of what is installed in each game, a check that compares them, a run script that starts the master the same way every time and keeps each run's logs; the ground for co-op play in science or career mode and for mods that need a game always running
metadata:
  status: current
  owner: Chris
  written: 2026-12-05
---

# cs36 -- A headless master KSP, kept in step with the players' games

**What this is.** The headless KSP on Chris's Linux machine (the master of
[`lmp-master-ksp`](../reference/lmp-master-ksp.md)) made into one repeatable thing:

- **a manifest** of what is installed in a game (the game's build, the expansions, every plugin and part file outside
  `Squad/`, each with its SHA-256);
- **a check** that compares the master's manifest with the two playing games' manifests and says what differs;
- **a run script** that starts the master with the same arguments every time and keeps each run's manifest, command,
  logs and CPU and memory figures in a folder of its own.

Together they keep "all the files and runs in sync" (Chris). The master is then the base for co-op play in science or
career mode (sec. 6) and for mods that need a game that is always running (sec. 7).

**What this is not.** Not the master as referee or as the clock (steps M2 and M3 of lmp-master-ksp sec. 5: change sets
in our LunaMultiplayer fork, each with its own write-up). Not a change to the live LMP server on the Mac, and not a
change to the players' two games. Not a change to the bridge's code so far: M0 needed none (sec. 2).

| | |
| --- | --- |
| **Change set** | `cs36` |
| **Status** | `IN PROGRESS` (2026-12-05): this design; M0 passed on the Linux machine (sec. 2); the Linux test server (S3) and the master's first join (S4) passed (sec. 2.1); the scripts not yet written |
| **Touches** | Ours only, planned: `CustomCodeBuildScripts/ksp-headless/` (`Dockerfile`, `README.md`; new `manifest.sh`, `run.sh`). No upstream file, so no collision with an upstream merge |
| **Who** | "KSP AI Bridge Developer2" (the Linux machine) writes the scripts and runs the master; "KSP AI Bridge Developer1" (the Mac) builds the packages that go into it (the bridge with `package.sh`, our LMP client) |
| **Branches** | Developer2's `dev2/master-ksp-m0` (bridge) and `dev2/linux-dev-machine` (LMP fork); this document on `cs/35-multiplayer-connect` until Chris says where it goes |
| **Upstream** | Not offered: it is about our multiplayer set-up, not the bridge |
| **Related** | [`lmp-master-ksp`](../reference/lmp-master-ksp.md) (the idea, sec. 5 the steps, sec. 7 the handoff); [`CustomCodeBuildScripts/ksp-headless/`](../../CustomCodeBuildScripts/ksp-headless/README.md); [`netcode-gambetta/model-check`](../reference/netcode-gambetta/model-check.md) (R1 to R8); [`cs27`](cs27-multiplayer-lmp.md), [`cs33`](cs33-multiplayer-server-chat-and-parts.md), [`cs35`](cs35-multiplayer-connect.md) |

## 1. Why (Chris, 2026-12-05)

- The master: "there should be one central, always correct server that keeps track of everything ... that really is a
  client and a server running all the physics that are needed."
- "Then we will ask Devloper2 to pull and start working on the KSP on LMP server. I think this makes the most sense for
  a multiplayer setup."
- "Do we have a write up and cs for the ksp client in docker headless to keep all the files and runs in sync? Also want
  to do this so we can have a co-op play with Words and science path unlocks. Also think there are other things we can
  do like other MODs that work better in this way."

"Words" is read here as **world firsts**: KSP's records of the first orbit, the first landing on each body and the
like (`ProgressTracking`), which pay funds, science and reputation in a career. To be confirmed (sec. 9, question 1).

## 2. What M0 showed (Developer2, 2026-12-05, Linux x86_64)

The game: GOG 1.12.5 build 03190 with both expansions, unpacked to its own folder (5.6 GB), in the Ubuntu 22.04 image
of [`CustomCodeBuildScripts/ksp-headless/`](../../CustomCodeBuildScripts/ksp-headless/README.md), run with
`-batchmode -nographics`, `--network none`, 4 cores and 12 GB allowed. The bridge: the 0.11.0 package from
`package.sh` (commit `4203ca0`, release build; checksums matched on both machines).

| Step | Result |
| --- | --- |
| Main menu | 39 to 40 s after start; `Forcing GfxDevice: Null`, `Renderer: Null Device`; 572 parts compiled (stock and both expansions); no fatal signal, so the Mono abort seen under Rosetta on the Mac does not happen natively |
| The bridge | `[AIBridge] v0.11.0 listening on 127.0.0.1:5770`; `ksp_status` from the main menu answered (scene `main_menu`, `scene_ready` true). Called from a second container sharing the game's network (`--network container:ksp-m0`), so the game kept `--network none`; the token read where it lies, never printed or copied |
| A new save | `ksp_saves` new `m0-sandbox`, sandbox: the Space Center at UT 2.58 |
| A craft in flight | `ksp_launch` "Kerbal 2": `check_only` passed all five checks (17 parts, 15.29 t); then on the pad, PRELAUNCH, control full, comms connected, 3 crew |
| Cost (`docker stats`) | starting about 1.5 cores and 1.0 GB; main menu 0.2 to 0.4 cores and 3.0 GB; the craft on the pad 0.7 cores and 3.37 GB. No OOM, no exception in `KSP.log` |
| Not yet measured | A craft in powered flight or in orbit; screenshots (expected to fail with no renderer) |

### 2.1 The Linux test server and the master's first join (Developer2, 2026-12-05, about 7 PM)

| Step | Result |
| --- | --- |
| The server | `lmp-runner:ubuntu` built for amd64 from the live server's recipe (the lmp-cs09 commit with lmp-cs08's `LmpRustRunner/` on top; `LMP_UID=1001`, so its files belong to the machine's `ksp` user); `--init`, a 90 s stop timeout; published on 127.0.0.1:8801 only; the live server's settings files (sent from the Mac, no passwords) with a fresh `GeneralSettings.xml` ("KSP Linux test", the live server's non-secret values, no password yet) and the 5:51 PM universe. Up in under a second; a clean stop in 9 s with its closing backup; about 87 MB and a few % of a core. All 11 craft; Station Core 108 parts, orbiting |
| The master's join | The players' LMP client (`LmpClient.dll` SHA-1 `4d328d00`, sent from the Mac) and Harmony in its `GameData/`; the game on an internal Docker network with only the server (no internet). `ksp_multiplayer connect` "KSP Linux test" joined in 6.4 s as player "Master", at the Space Center, subspace 78, UT 408,357; `ksp_vessels list` shows all 11. 0.3 cores and 3.1 GB while connected |
| The roster | Joining made the server save the four kerbals again ("Saving kerbal ... from Master"): their contents unchanged apart from `ToD` and `idx`. A join does not clobber the roster |

What the master needs that a fresh game lacks (each edited while the game is stopped, since KSP and LMP rewrite their
files on exit):

- **The server's terrain quality.** A fresh `settings.cfg` has `TERRAIN { preset = Default }`; our servers say
  `TerrainQuality` High and refuse it ("Your terrain quality: Default does not match the server quality: High").
- **LMP's own settings**: a player name of its own ("Master"), `DisclaimerAccepted` true (LMP's first-start
  disclaimer, which otherwise switches LMP off), and the server entry.
- **The container's user**: `--user 1001:1001 -e HOME=/tmp`. Run as root, the game left 39 files the `ksp` user
  could not change (LMP's settings, the saves, `bridge.json`).

Found on the way, for our LunaMultiplayer fork: the server sends a NAT check to every LMP master server at each
start whatever its settings, so they learn its public address; the live server does the same
(`lmp-F04` in that fork's `CustomCodeDoc/review/call-home-findings.md`).

## 3. What must match, and how it is kept so

LMP shows a player only the craft whose parts that player's game has ([LMP wiki, Mod
support](https://github.com/LunaMultiplayer/LunaMultiplayer/wiki/Mod-support)), and the master is a player to LMP. So
the master must have every part the players have, and the same LMP client, or it will not see their craft and its
view is wrong.

| What | The players' games (Mac, read 2026-12-05) | The master (Linux) | How it is checked |
| --- | --- | --- | --- |
| The game | build 03190 in both (`buildID.txt`) | GOG 1.12.5 build 03190 | `buildID.txt`; `Squad/` is not hashed, the build stands for it |
| The expansions | `Squad/`, `SquadExpansion/` in both | both installed | the folder list; LMP's own `RequiredExpansions` ([Mod file](https://github.com/LunaMultiplayer/LunaMultiplayer/wiki/Mod-file)) |
| Harmony | `000_Harmony/` | installed 2026-12-05 (sent from the main game) | SHA-256 of each DLL |
| Our LMP client | `LunaMultiplayer/` (lmp-cs01 to lmp-cs03, `LmpClient.dll` SHA-1 `4d328d00`), the same in both | the same files, installed 2026-12-05, without the players' `Data/settings*.xml` | SHA-256 of each DLL; LMP's `MandatoryPlugins` can make the server refuse a different one (Mod file) |
| Settings a fresh game lacks | `settings.cfg` `TERRAIN` preset High (the server's `TerrainQuality`); LMP's `Data/settings.xml` | the same preset; LMP settings with the master's own name, `DisclaimerAccepted` true and the server entry (sec. 2.1) | the manifest prints the `TERRAIN` preset; LMP's settings are each game's own and never copied |
| The bridge | `AIBridge/AIBridge.dll`, the release build of cs35's install (2026-12-05 1:46 PM, one compile per game) | `AIBridge/AIBridge.dll`, the release build from `package.sh` (`4203ca0`) | `bridge_build` in `ksp_status` and the source commit, not the hash: every compile stamps its own build time, so the three DLLs differ though no source changed between `a11b1ea` and `4203ca0` (first manifests, 2026-12-05). A development build would run from `AIBridge/PluginData/dev/*.bin`, which the manifest must then hash too |
| The bridge's part | `AIBridge/Parts/AIComputer/` (cs24) | in the package | SHA-256 of `aiComputer.cfg`: a craft carrying the AI computer must be visible to the master |
| A save | the LMP server's universe | none of its own once it joins (M0's `m0-sandbox` is local and only for tests) | nothing to sync: the server is the store |

**The manifest** (`manifest.sh <KSP folder>`, planned): prints the build id, the folders in `GameData/`, the
`settings.cfg` `TERRAIN` preset and `PHYSICS_FRAME_DT_LIMIT` as values (the file itself differs per machine; the frame
limit decides when LMP steps a game's clock, and the players' games differ: the main game 0.1, the second 0.12 since
2026-12-04, Player2; the master's is recorded for T14 and T18), and one line per file outside `Squad/`
and `SquadExpansion/` that is a `.dll`, a `.bin` or a `.cfg`, and every `LunaMultiplayer/PartSync/*.xml` (they decide
how part modules sync, so two games with the same DLLs could still sync differently): its path under `GameData/` and
its SHA-256. Run on each game; `diff` of two manifests is the check. It reads only, so it can run while a game plays.
The Mac's two games are read by Developer1, the master by Developer2; the outputs travel as text.

**Never in a manifest or a run folder, not even as a hash** (Developer2's review): `LunaMultiplayer/Data/settings*.xml`
(the player's id and token, the saved servers, and a server password once set) and `AIBridge/PluginData/bridge.json`
(the bridge's token). Both scripts skip them by name, whatever the file list grows to.

**The packages.** Developer1 builds on the Mac: the bridge with `./package.sh` (installs nothing), our LMP client from
the fork. Each package's SHA-256 goes with it. Chris copies the files to the Linux machine; Developer2 installs them
into the master and records the hashes in the run folder. A package is never committed to a repository, and the game's
own files never leave the two machines.

**The runs** (`run.sh`, planned): starts the container with fixed arguments (name, cores, memory, network, a stop after
so many minutes, `-batchmode -nographics`, the log file), and keeps in `runs/<YYYYMMDD-HHMM>/` on the Linux machine:
the manifest at the start, the command, `Player.log`, `KSP.log` and `docker stats` samples. The folder lives outside
every repository (an LMP client's log can hold the server's address); what a run shows is written into the documents
by hand.

## 4. Network and the token

- The bridge listens on 127.0.0.1 only and checks the `Host` header (`HttpServer.cs`). M0's way stays: callers run in a
  container that shares the master's network namespace (`--network container:<name>`), and no port is published.
- To join an LMP server the master needs a network. Built 2026-12-05: `docker network create --internal ksp-lmp-test`
  with only the master and the Linux test server on it. The master has no internet at all, so LMP's own GitHub update
  check and its clock (`time.google.com`) fail quietly, and the join works anyway: this also keeps the client's
  call-home (LMP fork's call-home review) off the master. Only the server's port is published, and only where the
  players' games reach it.
- The bridge writes its token to `bridge.json` in the game folder at its first start. It is read where it lies and
  never printed, copied or committed.

### 4.1 The master never switches to a craft (2026-12-05)

Under LunaMultiplayer, a game that switches to a craft takes its Update and Control locks and its crew's. At 23:04 on
2026-12-05 the master's `ksp_vessels` `info` on the station (an action that tool doesn't have, which the MCP server
then ran as `switch`: upstream-tracking F65, fixed in cs23) put the master in flight on the station with all its
locks. A minute later Player2's switch got only a Spectator lock, and its EVA was refused until the master went back
to the Space Center. So:

- **The master stays at the Space Center or the tracking station.** No call that switches or loads a craft:
  `ksp_vessels` `switch`, `ksp_launch`, `ksp_flight_save` `quickload` or a revert, `ksp_saves` loading a save, and any
  call that acts on "the craft flown". (`ksp_goto` itself goes only to buildings and the menus.) It never flies a player's
  craft either (lmp-master-ksp-needs sec. 3 item 1).
- **It reads craft from where they lie:** `ksp_status`, `ksp_vessels` `list` and `ksp_multiplayer` (the server's lock
  list), and the server's own files (`Universe/Vessels/`) for part states, with no bridge call into a craft.
- **A read of another craft without switching** (from its stored copy, as the tracking station does) would be a bridge
  feature of its own, to ask through cs39 if the master needs it.
- **Check after each session:** in M1 the master holds no locks (S4's first check). One held after a call means a
  switch happened; send it back to the Space Center at once (which releases them, as at 23:05:56).

## 5. Steps

| Step | What | Who | Needs |
| --- | --- | --- | --- |
| S0 | M0 on Linux | Developer2 | done 2026-12-05 (sec. 2) |
| S1 | `manifest.sh` and `run.sh`, with our header and footer, listed in `CustomCodeBuildScripts/README.md` | Developer2 | Chris's word to start (given: "start working on the KSP on LMP server") |
| S2 | Harmony and our LMP client into the master; the manifests of the three games compared | Developer1 packs, rsync carries (`ksp-dev2`, rsync only into the transfer folder), Developer2 installs | done 2026-12-05 7:25 PM: the three manifests match but for `AIBridge.dll`. The bridges by `bridge_build` and commit: the main game `20261205134614` and the second `20261205134620` (cs35's install, from the work that became `a11b1ea`), the master `20261206020924` (`package.sh` at `4203ca0`); no source change between the two commits. A release build's stamp is its DLL's write time, so a copy that does not keep file times gives it a new one: the commit is what identifies it |
| S3 | The Linux test LMP server: amd64, from lmp-cs07's `Dockerfile.ubuntu` with lmp-cs09 and lmp-cs08, its own universe, port and password (the password in a local file only) | Developer2 | the smoke test passed 2026-12-05 (sec. 2.1); next Chris's password, the LAN address, the players' test |
| S4 | The master joins the test server (M1's first look): how long the universe takes to arrive, CPU and memory with every craft, whether it stays in step, its subspace | Developer2 | the first join passed 2026-12-05 (sec. 2.1); staying in step while the players fly is next. Two checks first (Player2): **which locks the master holds** once joined (the server's lock list): in M1 it should hold none, since an UnloadedUpdate lock on the station held by a master left behind after a player's warp is the stale-copy case itself; and **its clock**: a witness in an old subspace sees old copies, so it syncs to the players' newest time before any four-copy comparison, or every comparison after a warp shows a false difference |
| S5 | A science or career universe on the test server, for co-op (sec. 6) | Developer2; the players' games join only on Chris's word | Chris's answers to sec. 9 |
| S6 | Mods, one at a time, on the test server first (sec. 7) | Developer1 builds and checks the modding guides; Developer2 runs | Chris's word for each mod |

The live server on the Mac (`lmp-server`) is untouched throughout: no restart, setting or console command. Moving the
players to the Linux server, and any join of the master to the live server, wait for Chris's word.

## 6. Co-op in science or career mode

**Today the live server is a sandbox** (its game mode, checked with a count-only search of its settings, 2026-12-05).
LMP's shared-progress systems switch themselves off in a sandbox (`ShareProgressBaseSystem`: each system names the game
modes it is for), and the server's `Scenarios/` holds `ProgressTracking` and `ScenarioAchievements` but no
`ResearchAndDevelopment`. So science, tech unlocks and world firsts shared between the players need a universe in
science or career mode: a new universe, best started on the Linux test server (S5). Changing the live server's mode
is Chris's alone, and starts its universe again.

**What LMP shares in those modes** (read in our fork, `LmpClient/Systems/Share*`, 2026-12-05): science, tech unlocks,
science subjects, achievements (the world firsts), contracts, funds, reputation, strategies, part purchases,
experimental parts and facility upgrades.

**How it shares them, and the gap.**

- A client sends its **new total**, not the change: `ShareScienceMessageSender` logs "Science changed to: {science}",
  and the server writes the number it receives (`ScenarioScienceDataUpdater`, `sci`; funds the same way in
  `ScenarioFundsDataUpdater`). The last message wins. Two players who earn and spend at the same moment can lose one of
  the two changes: Player1 recovers an experiment (100 -> 150) while Player2 buys a tech (100 -> 10); the server keeps
  whichever total arrives last, so either the 50 science or the tech's cost is lost. Not seen in play yet: the games
  have only been in a sandbox.
- A tech unlock is sent when the game reports a successful research (`ShareTechnologyEvents`), its cost taken from the
  sender's own total: the race above.
- A world first is sent by whichever game reaches it (`ShareAchievementsEvents`). With the players in different
  subspaces, which one was first, and whether a career pays its reward twice, is to be checked
  (`ScenarioAchievementsCrewDedupe` on the server, from upstream's 0.29.3, removes doubled crew records only).
- Every client also sends its scenario modules every 30 s (`ScenarioSystem`, `SendScenarioModules`), whole: the
  last one in wins there too.

**What closes it, cheapest first.**

1. **On the server, no master needed** (an lmp-cs of its own; Player2 agrees it comes before anything else in co-op:
   "the race is easy to hit with two of us"): the client sends the change and its reason (the message
   already carries a `reason`), and the server adds it to the shared total; a tech whose cost the shared total cannot
   pay is refused. This alone closes the lost update.
2. **The master adds KSP's own rules on the shared state**: the tech tree's prerequisites and costs, contract offers,
   deadlines and expiry with the clock running while nobody plays (Chris, 2026-12-05: "worth the time and effort"),
   the world firsts by the master's own clock, and one place to read the whole career from (`ksp_research`,
   `ksp_contracts`, `ksp_milestones` on the master). That is M2, the master as referee (model-check R1 to R5, R8).

## 7. Mods that suit an always-on master

Every mod: on the test server first, one at a time, on Chris's word, with the modding guides read first
([`reference/modding-guides.md`](../reference/modding-guides.md)). "LMP" is what LMP's own wiki says ([Mod
support](https://github.com/LunaMultiplayer/LunaMultiplayer/wiki/Mod-support), [Supported
mods](https://github.com/LunaMultiplayer/LunaMultiplayer/wiki/Supported-mods)); "unknown" means not listed there.

| Mod or feature | What an always-on master adds | LMP | Verdict |
| --- | --- | --- | --- |
| Stock deployed science (Breaking Ground; `DeployedScience` is in the server's scenarios) | Ground experiments keep sending science while nobody plays | shared as a whole scenario module (last one in wins) | First to try in a science universe |
| Stock alarm clock (`AlarmClockScenario` on the server) | Alarms that the master can act on (the warp rules of lmp-master-ksp sec. 7.4) | shared as a scenario module | Goes with Player2's alarm request |
| Contracts, and Contract Configurator's timed contracts | Offers and deadlines run on the master's clock | stock contracts shared; Contract Configurator unknown | Stock first (career only) |
| Telemachus (Chris's fork, cs26) and our web dashboard (cs28) | The master as the always-on telemetry and query point for every craft (M1) | reads only, sends nothing | Good fit; no sync risk |
| kOS | Scripts on craft the master holds (station keeping, a relay) while the players are away, inside its physics bubble only | unknown | Later, after M2 |
| Build-time mods (Kerbal Construction Time and the like) | Build queues advance while nobody plays | unknown | Later |
| Life support (USI-LS, TAC-LS, Kerbalism, Snacks) | One game that counts what the crews use, for every craft | "won't work without an additional plugin" | The master could be that plugin's base; large, later |
| SCANsat | Little: it catches up on the time passed when a craft loads | unknown | Not needed |
| Visual mods (Scatterer, EVE, TUFX, Parallax, our Keystone mods) | Nothing: the master draws nothing | work | Leave out of the master (allowed unless mod control makes them mandatory) |
| Physics mods (FAR, Principia) | Nothing; the master must match the players or its view is wrong | not listed | Avoid |
| Known not to work with LMP | BDArmory (its BDAMP fork does), Procedural Parts, KSP Recall, VesselMover, KSP1 Retooled | do not work | Never |

## 8. Wiki

None until something reaches the players' games: the master changes nothing the AI sees in them. When the master
answers questions for the players (M1), `wiki/Multiplayer.md` gets a section, with the install that brings it.

## 9. Questions for Chris

1. "Words": world firsts, as sec. 1 reads it?
2. Co-op in **science** mode (science and the tech tree) or **career** (adds funds, contracts, reputation, strategies
   and the world firsts' rewards)? Recommended: science first; career when contracts have the master's clock.
3. Start that universe on the Linux test server and keep the live sandbox as it is for now? Recommended: yes.
4. The lost-update fix of sec. 6 (the server adds changes, not totals) as an lmp-cs before the master as referee?
   Recommended: yes, it is small and needs no master.
5. Which mods first? Recommended: none until S4; then stock deployed science, and Telemachus as the query point.

## History

| When | What |
| --- | --- |
| 2026-12-05 11:20 PM | Sec. 4.1 (new): the master never switches to a craft, and reads craft from the list, the server's lock list and its files ("KSP AI Bridge Developer2": the master's `info` on the station switched to it and took its locks, so Player2's EVA was refused; F65 fixed in cs23). |
| 2026-12-05 7:35 PM | Player2's review (approved from the players' side): the manifest prints `PHYSICS_FRAME_DT_LIMIT` too; S4 checks the master's locks and syncs its clock before comparing; Player2's agreement on sec. 6's first fix. |
| 2026-12-05 7:25 PM | The first manifests (Developer2's `manifest.sh` on all three games): the same build, terrain, folders and files, the bridge's DLL aside (each compile stamps its build time; no source change between the games' build and the master's). Sec. 3 corrected: the players' games run the release build, not the development build. |
| 2026-12-05 7:10 PM | Developer2's review: the manifest prints the `TERRAIN` preset and hashes `LunaMultiplayer/PartSync/*.xml`; the files never listed or copied (LMP's `Data/settings*.xml`, `bridge.json`); sec. 4, the internal Docker network as built. |
| 2026-12-05 7:00 PM | Sec. 2.1: the Linux test server's smoke test and the master's first join (Developer2), what a fresh game lacks, the container's user; sec. 3 and 5 brought up to date; the NAT check pointed to `lmp-F04`. |
| 2026-12-05 6:20 PM | Written, a design (Chris: "Do we have a write up and cs for the ksp client in docker headless to keep all the files and runs in sync?"), with M0's results from Developer2, LMP's shared-progress code read in our fork, and LMP's wiki on mods. |
