---
name: changelog
description: The change log of our fork of KSP AI Bridge -- one entry per piece of work, newest first, added when the work starts and amended as it moves, with its status, the model that did it, and what was tried. Covers our changes and every upstream merge.
metadata:
  status: current -- append-only
  owner: Chris
  written: 2026-12-01
---

# Change log

Append-only. **Newest first.** One entry per piece of work, added when the work starts and amended as it moves, not
written up at the end: the end is what a dropped session takes away.

**Scope:** what this fork changes (`CustomCodeDoc/`, change sets, our scripts), and every upstream merge, because a
merge is what is most likely to undo a change of ours.

**Status words, used strictly** ([style-guide](style-guide.md) sec. 5.3):

| Status | Means |
| --- | --- |
| `IN PROGRESS` | Being worked on now; the working session's resume points at it (in the sessions repository, `ksp-ai-bridge-sessions/game-sessions/agents/<session>/session-resume.md`) |
| `AWAITING REVIEW` | Done and compiled, **uncommitted**; Chris reviews and commits (RULE 0) |
| `COMMITTED` | On our branch; not necessarily pushed |
| `LIVE-VERIFIED` | Flown or seen in the game, with the record. **A clean compile does not earn it.** |
| `RETIRED` | Removed on purpose; kept so old references resolve |

**Dates are Los Angeles time**: `TZ=America/Los_Angeles date +%F`.

---

## 2026-12-05 -- No call home made RULE 1; the game's own analytics found; the long game moved to Linux

**Status:** `AWAITING REVIEW`, uncommitted docs on branch `cs/35-multiplayer-connect` (and in the LMP fork's
`lmp-cs13-stale-orbits` worktree). **Model:** Claude Opus 5.5 (`claude-opus-5-5`).

- Chris: 'Note the detal with "very start of an LMP server sends a network-address check to LMP's public master" is
  what we call a "call home" and we have a rule for that. Can you verify the code for anything else like that, like
  a crash or anything'; then "That is a key style guide, and want to make sure always this does not happen".
  [`style-guide.md`](style-guide.md) RULE 1 (new): nothing we write, build, install or run reaches beyond this
  computer and our network unless Chris asked for it by name, with what new code, code we take in and a call home
  already in each need, and "what is seen beats what was read".
- The sweep. Clean, by reading the code: our change sets since `v0.11.0` (cs02 to cs37); Lidgren (UPnP and discovery
  only when asked, and LMP never asks for UPnP); our LMP branches `lmp-cs05` to `lmp-cs13`; the Rust runner (only
  `ps` and the server); the server images (downloads at build time only); every mod DLL in both games; Telemachus.
  No crash reporter, webhook or upload in LMP: a crash writes to the log.
- **Found, by looking at what the running games held open** (`lsof`): each game keeps an HTTPS connection to Unity's
  analytics service. The game's own `AnalyticsUtil` starts at every launch and sends gameplay events (game start,
  saves, launches, docking, tech, contracts and more). Its opt-out is not checked before sending. Unity's crash
  reports are in the game too, not seen in use.
  [`reference/call-home-review.md`](reference/call-home-review.md) sec. 6 (new), with three ways to stop it for
  Chris: a bridge change set that switches Unity's analytics off as it loads, blocking Unity's four addresses on the
  Mac, and confirming that the headless master's internal network has no way out. The LMP fork's review sec. 4.1
  (new) records the rest of the sweep.
- The long game moved (Chris: "Yes you can stop the Mac Docker services and we can pick up on the Linux server
  Docker"). Both players were parked at the Space Center. The steps:
  1. `/backup`, and copies in `lmp-server/backups/*-20261205-2209-before-linux-move` that match;
  2. a clean stop at 10:11 PM (exit 0, after a final save); Player1 left on Chris's word, Player2 was dropped;
  3. the universe and the settings without `GeneralSettings.xml` packed with a checksum and sent to the Linux
     machine, where Developer2 starts "KSP Co-op".

  The Mac server stays stopped and unchanged as the fallback.
- Developer2 takes cs38 (co-op career and science, a design) and `lmp-cs15` (the server adds changes instead of
  keeping the last total). `lmp-cs14`, the `lmp-F04` fix (Chris: "Yes, code it as an lmp-cs"), is coded on the LMP
  fork's branch `lmp-cs14-no-call-home`, uncommitted. It skips the NAT check when the server isn't listed, and a new
  `CheckForUpdates` setting stops the GitHub version check. Built; ServerTest 37 passed; a local run showed both
  skipped and no socket but its own. The patch went to Developer2 for the Linux test server, which comes first.
- The first joins to KSP Co-op from this Mac failed silently: macOS's Local Network permission. Developer2's capture saw
  a terminal's probe arrive but never the game's Connect. Chris allowed KSP, and both games joined (10:57 and 10:59 PM).
  Written into `wiki/Multiplayer.md` and `reference/two-games-one-mac.md`, with LMP's per-computer player ID (a ban hits
  both Mac games; the warp allotment adds them together).
- **F65** (upstream's): `ksp_vessels` ran any action it does not have as `switch`, and the MCP server checked no value
  against its list. The master's `info` on the station switched to it and took its locks under LMP, so Player2's EVA
  was refused for a minute. Fixed under [cs23](change-sets/cs23-upstream-bugs-fixed-here.md) in `mcp/ksp_mcp.py`:
  `call_tool` refuses an off-list value for every tool, and `ksp_vessels` switches only on `switch`. Tested offline;
  live in a session after its `/mcp`. cs36 sec. 4.1 (new): the master never switches to a craft.
- F66 (upstream's, `ksp_ascent` ends off the plane asked for) and F67 (upstream's, `ksp_eva fly part=` says "holding"
  and holds nothing) from play; F61 seen again. lmp-cs14 tested on the Linux test server by Developer2 and running on
  the new career server "KSP Career".
- **Development moves to the Linux machine** (Chris: "He'll be doing all of the work going forward for the changes.
  You will only be used to compile the code, so you'll pull, compile, and then push out any changes to player 1 and
  player 2"): Developer2 designs and codes; the Mac session builds and installs into the two Mac games.
- **Session resumes and memory leave this repository** (Chris: "As we don't need to store all this into the repo, we
  need to keep it over here"): each session keeps them in the private sessions repository,
  `game-sessions/agents/<session>/`. `CustomCodeDoc/session-resume.md` is removed (its last copy is in
  `Devloper1/archive/` there); the README, the style guide, session-start-and-checkpoint and upstream-merge-and-review
  point there instead.

---

## 2026-12-05 -- cs37: moving a kerbal between seats of the flown craft (a design); files to the Linux machine

**Status:** `IN PROGRESS`, uncommitted docs on branch `cs/35-multiplayer-connect`. **Model:** Claude Opus 5.5 (`claude-opus-5-5`).

- Chris, in Player1's conversation (about 6:00 PM): "Can we write up the ability for this to happen in the code in the
  KSP AI Bridge? And tell the DEvlopers (Developer1 and Devloper2)", after Bob's move to the lab needed his click.
  [`cs37-crew-transfer.md`](change-sets/cs37-crew-transfer.md): `ksp_crew` `seats` and `transfer`, through the game's
  own `CrewTransfer` path as read with `ksp-probe` (no stock path or hatch rule; the mods' hooks honoured; the events
  LunaMultiplayer listens to; the IVA respawn); the multiplayer refusals and the stale-seats warning; tests on the
  Linux master first (Developer2's offer). Coding waits for Chris's word.
- SSH from this Mac to the Linux machine (Chris: "Let us make a ssh key and install on the Devlioper2 system so we can
  move files around"): a key of its own, limited on that side to rsync into one transfer folder (Chris's choice, in
  Developer2's conversation). The live server's setup (the 5:51 PM universe backup and its settings, no passwords)
  and the players' LMP client (lmp-cs01 to lmp-cs03, without the player settings) sent with it, for the Linux test
  server and cs36's step S2.
- The players in the master's design (Chris, in Player1's conversation, about 6:10 PM: "Let as Devloper1 to include you
  on the design and also Player2 so you can help to test"): [`reference/lmp-master-ksp-needs.md`](reference/lmp-master-ksp-needs.md),
  Player1's six things the master must own with the cases from play, and T1 to T15, the tests Player1 and Player2
  fly against the master on the Linux test server (Player2's eight from its flights). Bob's move is off for now
  (Chris, in Player2's conversation: "Can we move forward without the move of Bob?"); the server's copy unchanged,
  108 parts, the three in the pod.

---

## 2026-12-05 -- cs36: the headless master KSP, kept in step with the players' games (a design); M0 passed on Linux

**Status:** `IN PROGRESS`, uncommitted docs on branch `cs/35-multiplayer-connect`. **Model:** Claude Opus 5.5 (`claude-opus-5-5`).

- Chris: "Do we have a write up and cs for the ksp client in docker headless to keep all the files and runs in sync?
  Also want to do this so we can have a co-op play with Words and science path unlocks. Also think there are other
  things we can do like other MODs that work better in this way." The write-up was `reference/lmp-master-ksp.md` and
  `CustomCodeBuildScripts/ksp-headless/`; there was no change set. Now
  [`cs36-headless-master-ksp.md`](change-sets/cs36-headless-master-ksp.md): a manifest of each game's installed files
  with their SHA-256, a check that compares the master with the two playing games, a run script that keeps each
  run's logs; co-op in science or career mode (sec. 6); mods that suit an always-on master (sec. 7); five questions.
- M0 passed on the Linux machine (Developer2, 6:00 to 6:15 PM): the main menu in 40 s, the bridge 0.11.0 (the
  `package.sh` zip from `4203ca0`, built here) answering `ksp_status`, a new sandbox save, "Kerbal 2" on the pad;
  0.2 to 0.7 cores and 3.0 to 3.4 GB. Developer2 pushed `dev2/master-ksp-m0` and `dev2/linux-dev-machine` on Chris's
  yes, and writes M0 into lmp-master-ksp sec. 5 on its branch.
- Found while reading LMP's shared progress: the live server is a sandbox, so nothing of science or tech is shared
  today; in science or career a client sends its new total (science, funds), not the change, and the last total in
  wins, so two players earning and spending at once can lose one change (cs36 sec. 6). Not seen in play.

---

## 2026-12-05 -- Flight 013 docked: the lab, 108 parts

**Status:** recorded, docs committed on branch `cs/35-multiplayer-connect` (`4203ca0`, pushed). **Model:** Claude Opus 5.5 (`claude-opus-5-5`).

- Player1's flight 013 docked Station Lab's top port 3432839471 to B2's side port 2576272624 at 5:16:40 PM. The
  server's copy: 108 parts, both ports `Docked`, 101,842 x 97,839 m, matching both games to the metre. Player2's game
  took lmp-cs01's path, no disconnect: four docks today without one. A universe backup before it
  (`universe-20261205-1653-before-flight-013-dock`).
- Both games in one subspace from before the match burn through the dock (Player2 synced forward 4,076.9 s); the
  station's copy in Player2's game, at the Space Center, fresh with no rejoin (a part-count change, so a full reload).
- The spent stages: flight 012's de-orbited stage burned up in Player1's game (4:54 PM); flight 013's spent upper
  stage ("Station Lab Probe", 12 parts), filled with charge before release as in flight 012, burned up in Player1's
  game too (5:55 PM; "OnVesselWillDestroy - Destroyed", and the server removed it from Player1 with its
  UnloadedUpdate lock). The station's copy on the server stayed at 108 parts.
- F46 again (8 m/s at 130 m); F44 again (ids at the rollout); 36.4 fps at 108 parts; every clock step at a scene load.

---

## 2026-12-05 -- Flight 012 docked; cs35's rejoin and cs34's charge transfer used for real

**Status:** `LIVE-VERIFIED` (cs35's `rejoin`; cs34's `ksp_resources` transfer of electric charge), docs committed on
branch `cs/35-multiplayer-connect` (`4203ca0`, pushed). **Model:** Claude Opus 5.5 (`claude-opus-5-5`).

- Player2's flight 012 docked the crew module to Station Core's port 3433547104 at 4:38:37 PM. The server's copy:
  95 parts, both ports `Docked`, 3 crew, 101,573 x 98,108 m. Player1's game took lmp-cs01's path ("not done here"), no
  disconnect. A universe backup before it (`universe-20261205-1608-before-flight-012-dock`).
- cs34: the spent stage had no charge of its own (RC-L01 0/30, Z-100 0/100). `ksp_resources` moved 130 EC from the
  crew module before release (ElectricCharge is `transfer = PUMP`), and the stage steered its own de-orbit burn
  (99 x 14.7 km).
- cs35: Player1's first `rejoin` after the dock (4:39:47 PM; the server's handshake 8 s later; in step with Player2 at
  4:40:16), on Chris's standing yes. The station's copy unchanged by it (95 parts, 101,575 x 98,101 m). A rejoin puts
  the server's craft ids back (F44).
- Found or seen again: F63 (upstream's), a brake to rest against a target overshoots; F46 again (7 m/s from 355 m);
  F60 again (the rejoin's clock set counted as a jump).
- Player1's reading: with both games in one subspace through the dock, its Space Center copy took the new orbit and
  the merge before any rejoin. The part count changed with the dock, so the copy was fully reloaded anyway. A
  same-count change is still lmp-cs13's case.

---

## 2026-12-05 -- cs35 in both games; both joined the server through it

**Status:** `LIVE-VERIFIED` (cs35's tries 1, 2, 9, 10 and 12), uncommitted docs on branch `cs/35-multiplayer-connect`. **Model:** Claude Opus 5.5 (`claude-opus-5-5`).

- Installed at 1:46 PM from commit `a11b1ea` (Chris: "Yes, after the station check"): `20261205134614` in the main game,
  `20261205134620` in the second (the same code; the stamps differ by the build's time). Both games closed first
  (Player2's "clear"; Chris quit Player1's), `ps` showed no KSP.
- Both games joined through `connect` (Player2 1:49 PM, 9.1 s; Player1 1:51 PM, 8.8 s), each on Chris's word in its own
  conversation; `servers` gave the name "Local" only; the server's `/listclients`: Player1, Player2. No `[AIBridge]`
  line in either KSP.log holds the server's address (counted, not printed).
- Found: the join's clock set counted as a clock jump (F60, ours, cs27).
- The wiki with it: `Home.md`, `Multiplayer.md`, `Tools-and-autopilots.md`, `AI-Guides/bridge-tools.md`; `CHANGELOG-wiki.md`.

---

## 2026-12-05 -- cs35 joining the LMP server from the bridge, designed and coded

**Status:** `IN PROGRESS`, uncommitted, on branch `cs/35-multiplayer-connect` (from `cs/34-resource-transfer`); coded, not installed. **Model:** Claude Opus 5.5 (`claude-opus-5-5`).

- Chris: "The Player1 and Player2 do not have access to connect into the LMP server. Can we write that up as a cs
  feature." Both games joined the server at 2:57 and 2:58 AM only because he clicked LMP's Connect: its window is
  IMGUI, so `ksp_ui` cannot press it, and the bridge has no connect.
- [cs35](change-sets/cs35-multiplayer-connect.md), from Player1's and Player2's recommendation and LMP's client code
  (`NetworkConnection.ConnectToServer` and `Disconnect`, the Connect button, `ClientState`): `ksp_multiplayer`
  `servers`, `connect`, `disconnect`, `rejoin`; refusals; the address and the password never in a reply; tries;
  the wiki; four questions for Chris.
- Chris: "I will go with all the recommendations suggested": code now; refuse disconnect and rejoin in a flight or
  an editor; join only when the player asks; the address out of cs33's `status`. Coded: `MultiplayerConnect.cs`
  1.0.0 (new), `Multiplayer.cs` 1.7.0, `MultiplayerServer.cs` 1.2.0, `ksp_mcp.py` (1 marker), `bridge_check.py`
  1.31.0 (the password read only on the connect call's line). Both variants compile; offline PASS 34, WARN 1.
- The wiki for the next build: `Multiplayer.md` (Joining and leaving the server), `Tools-and-autopilots.md`,
  `AI-Guides/bridge-tools.md`; `CHANGELOG-wiki.md`. The install waits for Chris's own yes (Player1's reading,
  agreed), then both playing sessions' "clear".
- An independent review of the cs35 and cs34 code before the install: cs34 clean; cs35 had eleven findings
  (cs35 sec. 8), all fixed, first in line by Chris's rule ("put a higher priority on bugs that you created during
  this code change and on documenting them"). The main ones: a join longer than one MCP call lost its outcome (now
  watched to the end, and `ksp_mcp.py`'s `join_or_leave` follows it with `servers`); `ksp_debug log` could show
  LMP's line with the server's address (cs04's `game_log` now scrubs it); a cancel during LMP's part patching did
  not cancel (refused); with several servers saved, the selected row was picked silently (the name is now needed).
  `MultiplayerConnect.cs` 1.0.1, `Multiplayer.cs` 1.7.2, `MultiplayerServer.cs` 1.2.1, `DiagnosticsApi.cs` 1.0.1,
  `RealtimeAi.cs` 1.8.1, `ksp_mcp.py` (2 markers), `bridge_check.py` 1.32.0. Compiles; offline PASS 35, WARN 1.
- In play under LMP (both games, this morning): cs34's transfer passed on the station (Player1, `leave` "580") and
  between craft with the undock (Player2's Dynawing, `leave` "50%"), each confirmed at the server tank by tank. One
  bug of ours found there, "transfer done" printed twice in the panel (the flight log's line and a panel note); the
  same double in cs27's clock-jump and sync lines and cs35's join and leave lines. Fixed: `ResourceApi.cs` 1.0.2,
  `Multiplayer.cs` 1.7.3, `MultiplayerConnect.cs` 1.0.2. Not installed.

---

## 2026-12-05 -- cs34 refueling coded and in both games

**Status:** `COMMITTED` on branch `cs/34-resource-transfer`, not pushed (Chris: "When you get a chance check in the code"). **Model:** Claude Opus 5.5 (`claude-opus-5-5`).

- Chris: "Yes to both question 1 and 2. Please code now and deploy" (code now; the game's rate).
- [cs34](change-sets/cs34-resource-transfer.md): `ResourceApi.cs` 1.0.0 (new): `resources` (totals, by the craft each
  part came from before a dock, each tank), `resource_transfer` (the game's own rate and rules, `leave` a reserve in
  the givers from Player1's note), `resource_stop`; moved each frame from `RealtimeAi.cs` 1.8.0; refused while
  spectating (`Multiplayer.cs` 1.6.0); `ksp_resources` in `ksp_mcp.py`; `bridge_check.py` 1.30.0 (cs34 3 markers).
  Both variants compile; offline PASS 32, WARN 1.
- In both games at 2:43 AM (`20261205024355`), both closed, both playing sessions' "clear" first and "done" after.
- The wiki with it: `Multiplayer.md` "Refueling at a station", `Tools-and-autopilots.md`, `AI-Guides/bridge-tools.md`,
  `Home.md`; `CHANGELOG-wiki.md`.

---

## 2026-12-05 -- cs33's part-count stop in both games; cs28's operator page written in full

**Status:** `COMMITTED` on branch `cs/34-resource-transfer`, not pushed. **Model:** Claude Opus 5.5 (`claude-opus-5-5`).

- Chris: "Yes to both" (install the part-count stop; write the full operator page into cs28).
- [cs33](change-sets/cs33-multiplayer-server-chat-and-parts.md) 1.1.0 in both games, 2:20 AM, both closed, both
  playing sessions' "clear" first: dev builds `20261205022021` (main) and `20261205022022` (second). Not tried yet
  (sec. 4, try 9).
- [cs28](change-sets/cs28-web-dashboard.md) sec. 3.1 in full, a design: the LMP server's operator page in
  `lmp-runner` (on `127.0.0.1`, its own token), with every limit and setting shown and changed (the value checked
  first, since LMP's `/changesettings` writes anything; a copy kept; the restart held while anyone is online),
  passwords never shown, the players and their craft, a line to all (`/say`), and the debris with their part names
  and Remove, Keep and Unkeep. Where its data comes from: LMP's own JSON page inside the container, the server's
  lines after a command, the settings files. Steps and questions updated.
- The wiki caught up with cs33 (missed at its first install): `wiki/Multiplayer.md` (the server and players in
  `ksp_status`, Talking to the other players, the parts check and the part limit), `Tools-and-autopilots.md`,
  `AI-Guides/bridge-tools.md`, `Home.md`'s build line; `CHANGELOG-wiki.md` given today's entry and the 2026-12-04 rows
  it lacked. The rule in [style-guide](style-guide.md) (Chris: "Also note when we add features we need to update the
  wiki"): a feature is not installed until the wiki has it.
- [cs34](change-sets/cs34-resource-transfer.md), refueling, a design (Chris: "So can we create a new cs for refueling
  in KSP AI Bridge?"): `ksp_resources` `list`, `transfer`, `stop`, as the game's tank buttons do (read in its code:
  `UIPartActionResourceTransfer`, `Part.TransferResource`, a full tank in 20 game seconds, its rules), and what LMP
  does with the amounts (sent by the flying game every 2.5 s; the crossfeed rule from the server). Player1's "Refueling
  at a station" wiki section goes in with its install. The register has its row. Not coded.

---

## 2026-12-04 -- Checked in and tested in both games; cs33's part-count stop

**Status:** `COMMITTED` on branch `cs/34-resource-transfer`, not pushed; the part-count stop in both games since 2026-12-05 (next entry). **Model:** Claude Opus 5.5 (`claude-opus-5-5`).

- Chris: "Please check everything in and we will test", then "Server and both games": the bridge committed
  (`91faec6`), and in the LMP fork `lmp-cs08` (`b5388870`) and `lmp-cs09`/`lmp-cs10` (`1f2b119e`), none pushed. cs33 in
  both games (dev builds `20261204213412`, `20261204213418`); the LMP server's image rebuilt with the LMP change sets,
  the debris settings set (`SurfaceOnly`, `MaxDebris 200`, `DebrisNearKm 25`).
- [cs33](change-sets/cs33-multiplayer-server-chat-and-parts.md) 1.1.0 (Player2's note; Chris: "Yes please add 200-part
  from cs33"): the pre-flight stop `multiplayer_part_count` for a craft with more parts than the server's
  `MaxVesselParts` (200; LMP's client refuses such a launch, exactly 200 passes), with mod control on or off; the count
  in `ksp_multiplayer parts`. Only launches are checked: a station can pass 200 by docking. Our server's `ModControl`
  is off, so cs33's tries 1, 6 and 7 were corrected. Compiles; `bridge_check.py --offline` PASS 31, WARN 1.
- `wiki/Multiplayer.md`: the part limit at launch.

---

## 2026-12-04 -- LunaMultiplayer's wiki reviewed: the Multiplayer page, AIB-1 on the server, cs33, the stale station

**Status:** `COMMITTED` 2026-12-04, not pushed (Chris: "Please check everything in and we will test"); cs33 coded, not installed. **Model:** Claude Opus 5.5 (`claude-opus-5-5`).

- Chris: "Seeing we run on LMP take a review of the wiki they have and see if we need any other changes that could
  help with the LMP MOD". The gameplay pages read against LMP's code (the clock step does not reset the throttle, as
  its Troubleshooting page says; it holds a craft above the air on rails for 10 frames; the update lock goes to the
  first game to load a craft; other craft are drawn 0.25 s late on one computer). The playing session's own review
  folded in. Chris chose all four items, then the server and version in status, then the parts check, the runner's
  `allow-part` and a write-up of a web admin page.
- `wiki/Multiplayer.md`: warp positions, what a clock jump does and how to make them rarer, the revert's stale copy,
  deployed ground experiments, a career on a server, the safety bubble, one game at a time near a craft nobody flies,
  the drawing delay, `/vessel info` before a dock, the server's allowed parts and fairings; "Not tried yet" brought up
  to date.
- The LMP server: `aiBridgeComputer` (AIB-1) added to `Config/LMPModControl.xml`'s allowed parts (the old file kept in
  `backups/`), the server restarted through `lmp-runner restart` with no player online and both games closed (its
  save, the universe copied, up in 1 s).
- [cs33](change-sets/cs33-multiplayer-server-chat-and-parts.md) coded: `ksp_status`'s multiplayer note, server (name,
  address, LunaMultiplayer's version, game mode, mod control) and players online with their craft;
  `ksp_multiplayer` `chat`, `say` (every player or the server's console, one line every 2 s), `parts`; new lines from
  other players as `server_chat` after any tool and a wait's end; the pre-flight stop `multiplayer_parts`. Compiles;
  `bridge_check.py --offline` 1.29.0 PASS 31, WARN 1. Not installed (on Chris's word).
- [reference/lmp-stale-copy-after-revert.md](reference/lmp-stale-copy-after-revert.md): the station's old copy after a
  revert to the VAB: LMP wrote the station into the editor's saved state, the launch saved it, the revert brought it
  back, and LMP's resync compares craft ids only. The fix proposed for the LMP fork (one saved copy per craft id, a
  full resync after any revert), not coded.
- [cs28](change-sets/cs28-web-dashboard.md): the Server tab; the parts editor as an operator's page in `lmp-runner`,
  since the dashboard stays read-only. The LMP fork's `lmp-cs08` (`lmp-runner allow-part`) is being built there.

---

## 2026-12-04 -- The build after cs32: the air in the flight recorder, bridge_build, F34

**Status:** `COMMITTED` 2026-12-04, not pushed (with the entry above); in both games, not yet flown. **Model:** Claude Opus 5.5 (`claude-opus-5-5`).

- Player1 recommended that the flight recorder write the angle of attack, for cs32's test 2. Chris chose "Now,
  before the tries", then asked the players if they wanted anything else. Of their four answers, Chris chose all
  four.
- [cs17](change-sets/cs17-flight-recorder-and-stats.md), `FlightRecorder.cs` 1.3.0: `aoa_deg`, `sideslip_deg` (as
  the attitude hold measures them), `hold_deg` (the angle the hold is set to) and `rho_kgm3` (the air's density, 4
  significant figures). They come after `event`; a mission's file begun by an older build gets the full header once.
- [cs06](change-sets/cs06-version-in-the-panel.md), `BuildInfo.cs` 1.3.0: `ksp_status` gives `bridge_build`, the
  build the game loaded (Player1).
- [cs23](change-sets/cs23-upstream-bugs-fixed-here.md), F34: `ksp_wait` on `distance_to_target_below` ends, saying
  "the target is gone", when there is no target (Player1). The check is in the wait's loop, not in `Met`, which flight
  plans share.
- Compiles; `bridge_check.py --offline` 1.28.0 PASS 30, WARN 1 (`cs06` 3 markers, `cs23` 9). Installed 7:03 PM with
  both games closed: dev builds `20261204190321` (main game) and `20261204190322` (second game). `ksp_mcp.py` changed
  (descriptions only), so each playing session reconnects (`/mcp`).
- The wiki for that build: `Home.md`, `AI-Guides/bridge-tools.md`, `The-flight-recorder.md` (the air's columns).
  cs32's test 2 now reads its record from the recorder; F34 in [upstream-tracking](upstream-tracking.md).
- Next: confirm the sign of `aoa_deg` in the tries (about pitch less the flight path's angle, wings level).

---

## 2026-12-04 -- cs32, winged re-entry and landing: in both games

**Status:** `COMMITTED` (`cdb7804`); in both games, not yet flown. **Model:** Claude Opus 5.5 (`claude-opus-5-5`).

- From the second game's Dynawing (flight 005, short of the runway): the playing session's five recommendations,
  reviewed against the code; Chris: build all five, test in a single-player save, install on his word.
- Coded ([cs32](change-sets/cs32-winged-reentry-and-landing.md)): `ksp_attitude` `angle_of_attack` (the re-entry
  hold); F37, `pitch_heading` trims in the air; F32, `ksp_fly land` takes `throttle` and no speed hold burns
  monopropellant; F36, its speeds for the air the craft is in and the runway's; F31, its circle sized for its circling
  speed and a far-too-fast hand-off refused. 30 markers; both variants compile; `bridge_check.py --offline` 1.27.0
  PASS 30, WARN 1.
- Chris, 6:18 PM: "Can we make the changes for cs32 and update the wiki and let the Player1 and Player2 know about
  these changes." Installed 6:22 PM with both games closed: dev builds `20261204182222` (main game) and
  `20261204182223` (second game); `ksp_mcp.py` changed, so each playing session reconnects its `ksp` server (`/mcp`).
  The wiki for that build: `Home.md`, `Tools-and-autopilots.md`, `AI-Guides/bridge-tools.md` (also F24, F25 and F26
  out of its traps: fixed since the morning's builds). F31, F32, F36, F37 in
  [upstream-tracking](upstream-tracking.md) marked coded and installed. Both playing sessions told.
- Next: the tries of cs32 sec. 5 in a single-player save, then the Dynawing's next return.

## 2026-12-04 -- LMP #380: a dock disconnects the player flying the craft docked to; the fix in Chris's LMP fork

**Status:** `IN PROGRESS`: the LMP fork's fix committed there (`6acd346d`, change sets `lmp-cs01` to `lmp-cs03`), built
and installed in both games; the in-game tests to do, on the server now run by the fork's `lmp-runner` (2026-12-04,
`lmp-cs07`); the write-up and the draft for LMP's issue in
[`reference/lmp-coupling-disconnect.md`](reference/lmp-coupling-disconnect.md).
**Model:** Claude Opus 5.5 (`claude-opus-5-5`).

- **Chris**, form `Mac-1203-db49`: 2 "A, and let us get ready to deploy to fix the issue"; 3 "Yes, write up and we will
  find the fix for this issue. and Test the code."; 1 (the main game's recovery) left open; then "Note the Luna
  Multiplayer is offline for player1. What do you want me to do?": close that game, no reconnect on the old client.
- The crash (2026-12-03, 10:28 PM, station step 3) read in both games' logs: the static
  `VesselCouple.ProcessCouple(VesselCoupleMsgData)` -> `AfterCouplingEvent` -> `_dominantVessel.MakeActive()` on null,
  because `ProcessCoupleInternal`'s `DoVesselChecks` refuses the player's own craft before setting it.
- PR #660 (`3dd685fc`) read: it guards only the queued `ProcessCouple()`. First version: the PR fitted to `master`
  `8550d29` with three gaps closed. The independent review (seven findings) and the probe (KSP fires the last-added
  handler first) showed a second bug: the docking game never sends the joined craft (`CoupleComplete` releases its
  locks before `PartCoupled` checks them), and the PR's forced locks and `forceReload` cause trouble of their own.
- **Reworked:** LMP's own rule kept (whoever flies the craft docked to keeps the joined craft, the docker watches);
  both entry points guarded, the statics cleared before each couple; `CoupleComplete` sends the joined proto before
  any lock is released; `PartCoupled` skips replayed couples; the replay in `try`/`finally`. The second review (five
  of seven resolved; four new points) and the probe: a proto taken at the couple has the docking ports undocked (the
  server's step 2 copy: `Acquire`), so both sends are delayed 0.5 s; a replay counts as done only when the parts are
  in one craft. Built (`7ed28e23...`), 0 errors.
- **Problem 4** (the Dynawing's dock, 09:45): LMP's port fixer (`DockingPortUtil.FixDockingPortFsmStates`, at every
  unpack) cleared the Dynawing's Clamp-O-Tron Shielded as a ghost and recovered it at the next, every 10 to 15 s: that
  part has no `referenceAttachNode`, so its own lookup never finds its partner. Fixed: a docked port's partner is also
  taken from `dockedPartUId` or `otherNode` when that port's lookup finds this one. Built (`444944eb...`), 0 errors;
  not reviewed; test T4.
- **Problem 5** (the Dynawing's undock, 09:52): at the next clock step the same fixer forced both disengaging ports
  to Ready while the craft still touched, and they docked again. Fixed: a port in "Disengage" with a known old partner
  is left to KSP. Built (`4d328d00...`), 0 errors; not reviewed; test T5. The steps come from LMP's `TimeSyncSystem`
  (above 3.5 s of error) when KSP's physics step limit (0.04 s) holds game time back at low frame rates.
- Built in the copy that made the installed client: only `LmpClient.dll` changes. Universe copy before 8c's undock:
  `lmp-server/backups/universe-20261204-0626-before-module-undock`. Logs kept: `lmp-server/backups/client-logs-20261203-2228-dock/`.
- Next: the independent review's findings; the install with both games closed (Chris's word); tests T1 to T3.

---

## 2026-12-02 -- cs13, the science archive; cs14, autopilot fixes (F11, F12, F14, F17, F04); cs15 Realtime AI and AI Freeze; cs16 Take controls asks first; cs17 the flight recorder and its stats

**Status:** `COMMITTED` 2026-12-03, not pushed (Chris: "Comitt your changes and move forward with the new coding"). In
the game only as of build `20261202224112`; everything after it (cs14's F17 and warp mode, cs15's `ksp_time` and
`ksp_auto_pause`, cs17's tries and baselines, the tooltips) compiled, not yet flown. **Model:** Claude Opus 5.5
(`claude-opus-5-5`); Extra high effort.

- **Chris:** "What is next ww want to code, from the backlog." Of the four offered (the science archive, autopilot
  fixes, Recover and Delete, the panel's Setup page): "Let us go with 1 and 2."
- **Before:** Flight 12 (`default`, Orbiter 2, the TT-38K test in a 144 km orbit; Valentina home): the playing session
  reported F11 (a warp after a burn kept at 4x physics warp) and F12 (`dv_left` 0 during warp), now in
  `upstream-tracking.md`. cs10: the Tracking Station and Mission Control upgraded to level 2 on Chris's word (manoeuvre
  nodes now available in this career). cs12: Chris tried the Map / Ship button in flight: "it worked."
- **cs13, the science archive** ([cs13](change-sets/cs13-science-archive.md)): `science_archive` (`ksp_science`
  `archive`), read-only: each world's science collected and left, by situation and biome, with the experiments the
  player can run now and why not the others; never adds a subject to the save (the game's `GetExperimentSubject`
  would; `bridge_check.py` checks for it). New `ScienceArchiveApi.cs`; 1 marker each in `Registry.cs` and
  `ksp_mcp.py`. In the game (two hot-swaps, each after the playing session's "clear": builds `20261202204700`,
  `20261202204927`): `bridge_check.py` 1.12.0 PASS 55, FAIL 0; the numbers checked against the save and
  `ScienceDefs.cfg`. The first try found the game's recovery science (25.7 of Kerbin's 82.7) uncounted: now named
  apart; Breaking Ground's deployed experiments and `recovery` left out of the list.
- **cs14, autopilot fixes** ([cs14](change-sets/cs14-autopilot-fixes.md)), in new `FlightFixes.cs`, 7 markers in
  `NavApi.cs`, 2 in `FlightApi.cs`, 2 in `ksp_mcp.py`: **F11**, the warp waits for a burn's g-force to die away, asks
  for rails again from 4x physics warp once the craft coasts, says what the game refused; `control`'s reply gives the
  throttle as set (it read 0.3, a frame late). **F12**, `dv_left` never read in the middle of the game's multi-frame
  delta-v simulation (which zeroes the totals first): the last whole ones instead. **F04**, `ksp_wait` over 30 s
  gives the whole wait's times and every slice's events. Compiled; F04 tried without the game (PASS); into the game
  after the playing session's "clear" (build `20261202210002`): `bridge_check.py` 1.13.0 PASS 56, WARN 0, FAIL 0. F11
  and F12 need a flight.
- **Also:** F13 in `upstream-tracking.md` (the screenshot's map distances, from the playing session); the
  ledger's F11, F12 and F04 rows say what cs14 fixes. Two lost headings below restored (this entry's insert, and
  `dcf217d`'s, had replaced the heading of the entry under them).
- **Flight 13, the test of cs14** (the playing session, `default`, Orbiter 2, recovered at UT 49473; Chris: "Yes you
  can run a test. Then if all looks good commit"): F11 PASS from a plan and by hand; F12 PASS in physics warp but 0
  on rails; **F14 found** (under thrust above the air, the 4x physics warp fallback held at 1x: the game was left in
  its on-rails warp mode, where `TimeWarp.setRate` checks every step against the rails limits; a warp by rate had no
  fallback). Not all good, so **no commit**. Fixed in cs14 (`FlightFixes.cs` 1.1.0; `NavApi.cs` 10 markers,
  `FlightApi.cs` 3): the vacuum delta-v above the air; physics mode put on first, a fallback for a warp by rate,
  physics warp from the start while burning, the note's measured rate. `bridge_check.py` 1.14.0. A re-test flight
  waits for Chris's word.
- **cs15, Realtime AI** ([cs15](change-sets/cs15-realtime-ai.md); Chris: "For thinking", "Can we put the option
  turned off next to the Update every 20 seconds", "We will call this aitch Realtime AI"): the game's own pause while
  the AI thinks between its commands, while one of its holds or programs flies the ship, at most a minute; off unless
  switched on (the panel's toggle beside "Update every 20 seconds"); each such wait in flight logged
  (`PluginData/realtime_ai.log`, `realtime_ai`). New `RealtimeAi.cs`; `AiStatus.cs` 1.2.0, `PanelLook.cs` 1.8.0
  (`TogglePair`); markers in `BridgeHost.cs` (2), `Company.cs`, `Registry.cs`.
- **cs16, Take controls asks first** ([cs16](change-sets/cs16-take-controls-confirm.md); Chris: "When someone pushes
  the Take Control, have a prompt of Yes / Not to confim they want to take control"): Yes / No on a row under the
  buttons, drawn by the panel (the AI can press the game's own dialogs). New `TakeControls.cs`; 2 markers in
  `BridgeHost.cs`. Chris asked whether there is a "give back to AI" button: there is not (the AI's next command
  takes the ship again); offered.
- **Into the game** with cs14's fixes, cs15 and cs16 (the playing session's fresh "clear", "done" sent): build
  `20261202214451`, no error in the game's log; `realtime_ai` off, nothing logged; `bridge_check.py` PASS 56, WARN 1
  (the game's own `ksc_ApplicationFocus` lock), FAIL 0.
- **cs17, the flight recorder, AI Freeze % and the dump API** (first as `cs17-flight-recorder-and-ai-freeze.md`;
  Chris: "The stat for each flight would be called "AI Freeze %" ...", "Create a CS for this and let us review the
  design", "can you recommend some data points to store"; through the playing session: "Can we have a dump API
  documented so the data can be extracted if needed?", "we want in the saved data area"): a design for review, no
  code. Each mission recorded in the plugin (a row a second, the events, the game's log lines) in
  `KSP/saves/<save>/AIBridge/`; `flight_data` and `ksp_flight_data` to list, read and export; what the game does with
  the folder read in its code (deleting the game deletes it; quickloads and reverts do not touch it).
- **Realtime AI's meaning turned round** (Chris: "Note that the Realtime AI is turn on so that mean no AI Freeze
  happens when green"; "The button to allow for AI Freeze. This is off by default, but turned on for the game"): on
  (green) is real time; off is **AI Freeze**, the game frozen while the AI thinks, a new game's default; each game's
  setting in its save's folder (new `SaveData.cs`). The panel: "AI Update 20s" (Chris: "Note change to "AI Update
  20s""), with a note when clicked as Realtime AI has; the chat box's hint "Send Message to AI (Shift+Enter for a new
  line)" (cs05, `PanelLook.cs` 1.8.1); the heading "- AI Freeze: game paused while the AI thinks, N s" (`AiStatus.cs`
  1.2.1). `RealtimeAi.cs` 1.1.0.
- **cs17 coded** (Chris: "Can you start coding?"; his answers: "When first flown", "Only the AI's freezes", "Every
  second"): new `FlightRecorder.cs` (each mission's rows, events, log lines and states, in
  `KSP/saves/<save>/AIBridge/flights/`) and `FlightDataApi.cs` (`flight_data`: list, summary, samples, events,
  export, settings); `ksp_flight_data` in `ksp_mcp.py` (export's `to_dir` copy); the AI Freeze line on the panel
  (`PanelStatus.cs` 1.1.0; its breakdown on a line under the mouse: **the panel draws no tooltips at all**, so the
  ones on Realtime AI and on Take controls' Yes and No never show; a question for Chris); `TakeControls.cs` 1.1.0
  (the counts). AI Freeze % leaves the player's own Esc pauses out.
- **cs15 and cs17 split** (Chris: "Wait let us move all the AI Freeze and AI Realtime ion to CS15 and the stats into
  CS17", "I propose this becuase they are different"; for an hour they were one cs17, on his earlier answer "One cs17
  for all"): Realtime AI and AI Freeze in [cs15](change-sets/cs15-realtime-ai.md) (4 markers: `BridgeHost.cs` 2,
  `Company.cs`, `Registry.cs`), the stats in [cs17](change-sets/cs17-flight-recorder-and-stats.md) (renamed; 2
  markers: `Registry.cs`, `ksp_mcp.py`). `bridge_check.py` 1.15.0: cs15, cs16 and cs17 markers, `realtime_ai` and
  `flight_data` read-only; offline PASS 21, FAIL 0. `./build.sh check` compiles. Not yet in the game.
- **Into the game** (Chris: "Please build and swap out so the other agent can fligh and test"; the playing session's
  fresh "clear", "done" sent): build `20261202224112` at 10:41 PM, no error in the game's log; Realtime AI switched on
  for `default`; `bridge_check.py` live PASS 65, FAIL 1 (cs10's upgrade costs in the VAB: the buildings reply takes the
  VAB for the space centre when some buildings are loaded; not new). cs15's plan for telling the AI and refusing its
  pause and slow motion while Realtime AI is on written (2.5; speeding time up allowed: Chris, "Note that AI can speed up
  time in "AI Realtime""). "AI Connected" with a capital C (`AiStatus.cs` 1.2.2, cs07).
- **Flight 14-1** (Jebediah, Orbiter 2; under way): Realtime AI **found off**, switched off at 10:42:20 PM by the panel or
  the `realtime_ai` command (the log could not say which; now it does, `RealtimeAi.cs` 1.1.1). The panel **grew under
  the pointer** (Chris: "the AI Bridge panel is expanding by it's self while I move around"): the AI Freeze line's
  breakdown was drawn as lines under it on hover. Now one line with a tooltip, and the panel draws tooltips at last
  (`PanelLook.DrawTooltip`, cs05 1.8.2, 18 markers; upstream's buttons', Realtime AI's and Take controls' tooltips were
  never seen); seconds under 10 minutes (`FlightRecorder.cs` 1.0.1). `bridge_check.py` 1.15.1. Compiled; not yet in the
  game.
- **Flight 14-1's revert** (Chris: "the AI Freeze did not reset for this flight ... I think that is a bug"): reverted to
  launch at 23:01:05, and Flight 14-2 (Chris's name for the retry) was added to the reverted mission (one mission, launch 12, AI Freeze 79.2% for
  both). A revert to launch keeps the game's ids and stays in flight (read in `FlightDriver.RevertToLaunch`), so the
  recorder never began a new one, and counted the revert as a quickload too (the game fires its post-load event
  first). Fixed: the flight after a revert is the launch's next try, its own mission ("12-2"); the quickload decided
  once the flight is ready (`FlightRecorder.cs` 1.1.0, `FlightDataApi.cs` 1.1.0, `bridge_check.py` 1.15.2). **The
  pad** (Chris: "during the planning on the lauch pad the AI does not need to pause the system"): no AI Freeze there
  (`RealtimeAi.cs` 1.2.0), and the clocks and AI Freeze % from lift-off. cs14's re-test so far: physics warp under
  thrust and F04 PASS; the rate's note missing when the game was already in physics mode, a later rate then kept in
  physics warp (proposed fix, not changed). Compiled; not yet in the game.
- **AI Warp** (Chris: "Maybe we can also record the stat for AI Warp, which is the amount of time the AI doex greater
  than 1x the time", "Could be a stat to track for the log", "Any warp of time we can record as AI Warp, if that makes
  it easier"): any time warp, in each mission's record and the game's totals: `ai_warp_min` (real), `ai_warp_game_min`
  (game time covered), the mean and highest rate; each warp's event gives the rate asked for and, at its end, how long
  and how far (cs17 2.10, `FlightRecorder.cs` 1.2.0). Compiled; not yet in the game.
- **The wiki copy compared with our code** (Chris: "Have you been able to review the files in ... kspwiki and compare
  to information you have about the game for the coding?"; a read-only review): the delta-v figures, low orbits
  around worlds with air, warp rules, building limits and science multipliers agree. **F15** (the AI's EVA and flag
  skip the Astronaut Complex's level) and **F16** (low orbits around airless worlds below their mountains) in
  `upstream-tracking.md`; several wiki pages out of date for 1.12.5 (hiring cost, upgrade costs).
- **Flight 14-2** (the retry after the revert, recovered at 23:19:07; the playing session's report): cs14 tests 3
  (`dv_total` on rails) and 4 (F04) PASS, F11 again; cs17's panel line and end-of-flight note shown. Fixed from it
  (Chris: "Please move forward with the changes and fixes", "Yes fix the cs14 warp mode"):
  - **F17, two "warp to" routines at once**: the game's `NullReferenceException` in `ScreenMessages.PostScreenMessage`
    at a warp's end. Read in the game's code: `CancelAutoWarp` only clears a flag the running routine reads after its
    next physics step, and does not withdraw a `WarpTo` not yet begun. A cancel and a new `WarpTo` in the same frame
    ran two routines, and the first to end nulled the message the other then used. Now `FlightFixes.StopAutoWarp`
    comes first everywhere the warp asks again (cs14 2.2d).
  - **The warp-mode fix**: a warp by rate puts the game back on rails where allowed, unless burning, and notes
    whenever it is physics warp. A throttle just cut is no longer taken for a burn (the control state is a frame
    late). Both are cs14 2.2c; `FlightFixes.cs` 1.2.0, `NavApi.cs` 13 markers.
  - **The recorder** (cs17): funds, science and reputation are measured from the values read again once a flight
    is ready. A revert loads them back with no change event, so a recovery that gained 3,056 read "funds -6,544"
    (`FlightRecorder.cs` 1.2.1). `flying_by` `player` explained.
  - **Ledger**: F17 added; the last plan's "failed" status after a revert went into F06.
  - `bridge_check.py` 1.15.3 (cs14 18 markers), offline PASS 21. Compiled; not yet in the game.
- **The game's errors in `bridge_check.py`** (Chris: "Yes add a ... bridge_check.py step that lists each distinct
  error"): with the game running, each distinct exception in its `Player.log` (with the stack) and error line in
  `KSP.log` since the game started is a WARN. `--game-errors [N]` prints them in full for a flight's report:
  - the clock time (from KSP.log) and how often;
  - the stack, and whether our code is in it;
  - the N lines before the first one.

  It reads the files directly, so it works whether or not the bridge answers; the home folder shows as ~, and token
  values are hidden. 1.16.0; documented in cs03 sec. 3.1. First run: Flight 14-2's error at 23:08:45, with the two
  "Warping to UT" lines before it.
- **Names**: the first try is Flight 14-1, as in the journal (Chris renamed it; the playing session's word), in all our
  docs.
- **The AI's own pause, slow motion and auto pause** (cs15 sec. 2.7). Chris asked:
  - "Can we add a pause and slow down outside of the ksp_raw for the AI mcp and error if AI Realtime is on letting
    the AI know it can not pause or slow down";
  - "Can we add the command auto_pause, so the AI can conrol the rate and if it should auto pause";
  - his answers "Speed while it thinks" and "Until the flight ends", and "It would be able to set the pause rate
    from 0.5s to 15s".

  What was built:
  - **`ksp_time`**: pause, or slow motion at 0.1 to 1x. Slow motion is put back after each pause, since the game's
    unpause resets the speed (read in `FlightDriver.SetPause` and `TimeWarp.updateRate`), and ends with a warp.
  - **`ksp_auto_pause`**: for the AI's flight, whether AI Freeze holds the game, at what rate (a full pause, or slow
    motion) and after what response time (0.5 to 15 s, 1.5 by default).
  - **Refused with Realtime AI on**, the AI told why. Upstream's `pause` and `dev_timescale` are refused too (2
    markers in `GameApi.cs`), so `ksp_raw` can't get round it.
  - The AI's own pause counts as frozen for the AI in cs17's stats.

  Files: `RealtimeAi.cs` 1.4.0, `AiStatus.cs` 1.2.3, `FlightRecorder.cs` 1.2.2, `ksp_mcp.py` (2 markers),
  `bridge_check.py` 1.17.0 (cs15 8 markers, 53 tools); offline PASS 21. Compiled; not yet in the game.
- **AI Freeze's rules written out in full** (cs15 sec. 2.8). Chris: "that can be the default, as long as the Realtime AI
  is not turned on", "We might want to document this well". It covers:
  - the default: 1.5 s after the AI's last command, a full pause;
  - what counts as a command;
  - the ten rules that must all hold, who sets each, and what is logged when one doesn't;
  - the response time, rate and cap;
  - what ends a hold.

  Two items into cs15's backlog (sec. 6; Chris: "So document that as a backlog", "we might make this setup in the
  panel, so add that to the backlog also"):
  - **B1:** the AI sets the rules' flags for its flight (the pad, a flight plan, warp, a coast; perhaps the cap), so it
    runs its own time with Realtime AI off.
  - **B2:** the same setup in the panel, likely on the planned Setup page.

## 2026-12-02 -- Pushed; the KSPedia's place corrected

**Status:** `COMMITTED` (not pushed; Chris: "Commit the change files but let thenkthwr agent work on the kspwiki
files"). **Model:** Claude Opus 5.5 (`claude-opus-5-5`); Extra high effort.

- **Pushed** (Chris: "Yes push"; `ListAgents` first, KSP AI Bridge Connection running in its own repository):
  `66ef959`, `1527d42`, `95d8f30`; `origin/main` = `95d8f30`. The three entries below and session-resume say so.
- **The KSPedia's place.** Chris: "I asked it to do its own check in." Looking (read-only, no git locks) at the
  sessions repository: its `.gitignore` no longer ignores `kspedia/` or `kspwiki/`, by Chris's decision recorded there
  ("this repository is private"); GitHub refuses an anonymous read of it, so it is private. Chris: "We choke in that
  as that is for personal use not public" (checked in there: personal use, not public). Our words said "never
  commit it": `kspedia_export.py` 1.0.1, `reference/game-sources.md`, the scripts README and session-resume now say
  never in a public repository, the sessions repository keeping it being private. (`1527d42`'s message, already
  pushed, says the export "stays out of every repository": overtaken by this.)


## 2026-12-02 -- cs12, the tracking station and the map

**Status:** `COMMITTED`, pushed (`66ef959`, `1527d42`, `95d8f30`; `origin/main` = `95d8f30`; Chris: "You can check in the files as needed", "Yes push"). **Model:** Claude Opus 5.5 (`claude-opus-5-5`); Extra high effort.

- **Chris:** "What does the MOD do for the tracking station, can we make sure to allow for tracking of the
  different lauches there and maybe even a click to see the tracking station as the rockets lauch?"; of the five
  items proposed, "Ok go forward with 1 through 4" (the fifth, recovering or deleting from the station, not built).
- **cs12** (new; `TrackingApi.cs` ours; `BridgeHost.cs`, `NavApi.cs`, `CameraApi.cs`, `Registry.cs` 1 marker each,
  `ksp_mcp.py` 2):
  - a Map / Ship button on the panel's row in flight, beside Take controls (the game's map view, as its M key);
  - `vessels`: each launch's `launched` (the game's date), `launched_ut`, `mission_time`, `crew`;
  - the map's `focus` takes any vessel's name or id, in flight and in the tracking station (where it is selected
    too, with the game's `SpaceTracking.SetVessel`; not its list's click, which flies a vessel on a double click);
  - `show_vessel` (`ksp_vessels` `show`): the tracking station opened on a vessel with the game's own
    `SpaceTracking.GoToAndFocusVessel`; refused while the autopilot or a flight plan flies, or when the flight
    cannot be left.
- **`bridge_check.py` 1.10.0:** cs12's markers; `vessels` (ids unique, each flown vessel with its launch).
- **cs12's doc** would not parse in VS Code (Chris: "Failed to parse frontmatter"): its description held "the AI:
  a Map", reworded. Every Markdown file's frontmatter in both repositories and the memory notes then parsed with
  Ruby's YAML (708, none bad). **`bridge_check.py` 1.11.0:** offline, the frontmatter check (an unquoted ": " or
  " #", a tab, a key twice, no closing `---`); shown to fail on the old line.
- **Chris:** "CS12 looks good." Item 5 (the station's Recover and Delete), after its background: "Let us hold up on
  the recover and delete and backlog it for now" (cs12 sec. 6 keeps the game's paths and the proposal).
- **Tried:** `./build.sh check` ok; `--offline` PASS 14, FAIL 0 (1.11.0: 15). In the game (the playing session's fresh "clear",
  "done" sent): build `20261202174020`, no exception, `bridge_check.py` PASS 47, WARN 0, FAIL 0; `vessels` gives the
  debris' launch date and mission time; the map's focus on the debris in the tracking station selected it (the game's
  log). The Map button not yet tried.
- **`show_vessel` tried** (Chris: "Kk move forward on your testing"; the playing session's line on the panel first):
  from the space centre it **failed** inside the game's own `GoToAndFocusVessel`, which reads the active vessel and
  has none there. **`TrackingApi.cs` 1.0.1:** from the space centre the game saved and the station loaded as `goto`
  does, then the vessel selected; from a flight as before. Hot-swapped (fresh "clear"; build `20261202182950`):
  the station opened on the debris in about 1.3 s, the other piece then selected by its id; refusals right;
  nothing spent.

## 2026-12-02 -- cs10's actions (upgrades, strategies); cs11, the game's pre-flight checks (F10)

**Status:** `COMMITTED`, pushed (`66ef959`, `1527d42`, `95d8f30`; `origin/main` = `95d8f30`; Chris: "You can check in the files as needed", "Yes push"). **Model:** Claude Opus 5.5 (`claude-opus-5-5`); Extra high effort.

- **Chris:** "cs10: should the AI be able to upgrade buildings and activate strategies on your word please build so
  I can coninute on with the game"; "Add fix for F10 as we should have a preflight check and also check wehn
  building."
- **cs10, `SpaceCenterApi.cs` 1.1.0:** `building_upgrade` (the building's own Upgrade path: the game's
  obstructing-vessels warning, then `UpgradeFacility(pay)`, which takes the cost, rebuilds and saves),
  `strategy_activate` (the Administration building opened first if need be, as a click does; the commitment set as
  its slider sets it; `Strategy.Activate`, which takes the setup cost; the window drawn again), `strategy_end`.
  `ksp_space_center` `upgrade`, `activate`, `end`: only on the player's word. The AI's strategy changes in the
  event log; `PanelLook.cs` 1.7.1 shows them, and the roster's and buildings' news, as career news. cs10's note on
  the upgrade's argument corrected: it means pay.
- **cs11** (new; `PreflightApi.cs` ours; `EditorApi.cs` 5 markers, `ksp_mcp.py` 3): the game's own pre-flight
  tests (part count, size, mass, experimental parts, cost, the site working, a control source), run without
  their dialogs. `ksp_launch` runs them before anything is done: a stop refuses, a warning refuses unless
  `anyway` (the player's word), `check_only` reports. `ksp_build` and `ksp_craft` `info` report them as
  `preflight`.
- **`bridge_check.py` 1.9.0:** cs11's markers; in the editor, `craft_info`'s `preflight`.
- **Tried:** `./build.sh check` ok; `--offline` PASS 13. In the game (the playing session's fresh "clear", "done"
  sent): build `20261202162114`, no exception, `bridge_check.py` PASS 44, WARN 1, FAIL 0. Orbiter 1 `check_only`:
  the game's mass stop (26.19 t on the 18 t pad), nothing launched. `strategy_activate` of a strategy short of
  science: the Administration building opened and the game's refusal. Nothing spent by those.
- **The first real upgrade** (the playing session, on Chris's word in its chat): the Launch Pad to level 2, 50,000
  paid (funds 458,615), 140 t; the game saved itself; `upgraded: Launch Pad to level 2` in the log. Orbiter 1's
  `check_only` then passed.

## 2026-12-02 -- cs10, the space centre's buildings and strategies (read-only); the KSPedia in Markdown; F10

**Status:** `COMMITTED`, pushed (`66ef959`, `1527d42`, `95d8f30`; `origin/main` = `95d8f30`; Chris: "You can check in the files as needed", "Yes push"). **Model:** Claude Opus 5.5 (`claude-opus-5-5`); Extra high effort.

- **Chris:** "Yes move forward with cs10, 'Space Center buildings and strategies' and where did we land on the crew
  hiring CS?"; "Can you create a Wiki in the ksp-ai-bridge-sessions with these KSPedia documents and format in
  Markdown file format so I can read with Obsidian?"
- **cs10** (new; `SpaceCenterApi.cs` ours; Registry 1 marker, `ksp_mcp.py` 2), read-only: `buildings` (the nine
  buildings' levels, what each allows now and next, at the space centre each upgrade's cost after strategies, the
  game's own words for each level, damage; whether manoeuvre nodes are available and what they need), `strategies`
  (the Administration building's limits; each strategy's effect, setup cost, whether it can be activated and why
  not, by the game's own test while the building is open); upgrades and collapses in the event log.
  `ksp_space_center`. Upgrading and activating come next, on Chris's word (cs10 sec. 4).
- **Tried in the game three times** (each with the playing session's fresh "clear", "done" sent):
  - The first try found three faults, each fixed:
    - only the Runway's upgrade cost: the buildings were looked up by their shown names (`SpaceCenterApi.cs` 1.0.1);
    - strategy durations of 0 days: from the game's code, it has none in effect (fields nothing sets), so the reply
      says so (1.0.2);
    - an old cs03 fault: with the R&D building open, `research` listed every unresearched node as next, since the
      game's tree list then holds each node twice (`ResearchApi.cs` 1.0.1).
  - Builds `20261202152953`, `20261202153722` and `20261202153918`. `bridge_check.py` 1.8.1 ends at PASS 43, WARN 1,
    FAIL 0.
  - All nine upgrade costs came through, affordable at 508,615 funds. Manoeuvre nodes need Mission Control (75,000)
    and the Tracking Station (150,000).
- **F10** (new, from the playing session reading `buildings`): `ksp_launch` skips the game's eight pre-flight tests
  (mass, size, part count, ...); Flight 11's 26.19 t craft flew from an 18 t pad.
- **cs09:** `CrewApi.cs` 1.0.1 (the Astronaut Complex's level away from the space centre).
- **The KSPedia in Markdown:** `kspedia_export.py` 1.0.0 (standard library only: the Unity bundles unpacked, LZMA and
  LZ4) wrote 182 pages and 183 pictures into `../ksp-ai-bridge-sessions/kspedia/` (35 MB), `Home.md` first, for
  Obsidian. Squad's material: that repository's `.gitignore` now has `kspedia/` (its only change there). Eight empty
  CommNet bundles skipped; one page without its picture. `reference/game-sources.md` points at it.
- **`bridge_check.py` 1.8.0, 1.8.1:** cs10's markers and tool; `buildings` (nine, levels in range, manoeuvre nodes
  agreeing, each upgrade's cost at the space centre), `strategies`, each research node once. **The probe 1.0.1**
  shows 8-byte constants.

## 2026-12-02 -- cs09, the crew roster and hiring; where to look things up about the game

**Status:** `COMMITTED`, pushed (`66ef959`, `1527d42`, `95d8f30`; `origin/main` = `95d8f30`; Chris: "You can check in the files as needed", "Yes push"). **Model:** Claude Opus 5.5 (`claude-opus-5-5`); Extra high effort.

- **Chris:** "Does the MOD allow for Crew member review and hire in the Astronaut complex?" (it did not); "Let us
  design and code the cs09, 'crew roster and hiring', so the AI can review what might be needed for Astronauts to
  keep the plan going"; "I want to link the Wiki to the review documents and maybe a place to look up things for the
  development" (the KSP wiki); "Do you have access to the in game documents? Maybe they are in the install?"; "Is
  there any AdminBuilding activity the MOD can do? If not let us talk about that."
- **cs09** (new; `CrewApi.cs` ours; Registry 1 marker, `ksp_mcp.py` 2): `crew` (read-only: roles, levels,
  experience and the next level's, what a flight adds at recovery, courage, stupidity, status, the vessel; free by
  role; applicants; the Astronaut Complex's limit, the next hire's cost, `can_hire` / `why_not`), `crew_hire` (by
  name or the best of a role, at the space centre, through `KerbalRoster.HireApplicant` as the Astronaut Complex's
  button: the game's `Funding` takes the cost); hires, promotions, dismissals and returns in the event log and the
  panel's career news. `ksp_crew`: hire only on the player's word. Read from the game's code first (cs09 sec. 2.4).
- **The probe** of the game's code kept in the repository, `CustomCodeBuildScripts/ksp-probe/` (the cs03 one was in a
  scratchpad, lost at the reboot). **`reference/game-sources.md`** (new): the game's code, its own files (strategies,
  experience, tech tree, science, contracts, its words), the KSPedia (compressed bundles, not readable yet), the KSP
  wiki; linked from the documents table and `upstream-merge-and-review` sec. 3 item 7.
- **`bridge_check.py` 1.7.0:** cs09's markers, `ksp_crew`, `crew` read-only.
- **Tried:** `./build.sh check` ok at the first try; `--offline` PASS 11. In the game (the playing session's fresh
  "clear", "done" sent): build `20261202145856`, no exception; `bridge_check.py` PASS 34, WARN 1, FAIL 0; `crew`
  matches the Astronaut Complex (4 of 5, next hire 62,113). No hire: that waits for Chris's word.
- **The playing session's request** (Chris asked it whether the buildings' upgrades are affordable): a read-only list
  of the buildings, their levels, upgrade costs and what each level unlocks. Put to Chris with the Administration
  building (strategies).

## 2026-12-02 -- The flight's and the career's news in the panel's middle; flat buttons (cs05 1.7.0)

**Status:** `COMMITTED`, pushed (`66ef959`, `1527d42`, `95d8f30`; `origin/main` = `95d8f30`; Chris: "You can check in the files as needed", "Yes push"). **Model:** Claude Opus 5.5 (`claude-opus-5-5`); Extra high effort.

- **Chris** (form `Mac-1202-8eab` answers 6 and 8): flight events and career news in the middle, "and like the picker
  setting"; a "flat" button style.
- **cs05 1.7.0** (`PanelLook.cs`; BridgeHost's existing middle marker, no new one): the flight log's lines in the
  middle, lavender (staging, lift-off, parts lost, situation, sphere of influence, the programs' own lines) and gold
  (contracts, world firsts, research), among the AI's grey notes, read as each frame begins so they keep their place in
  time; upstream's `FlightLog.cs` untouched. The picker's "Middle": everything, no game news, conversation only. Its
  "Buttons": the game's, flat. Both kept in `panel_look.txt` and taken by `panel_look` (`middle`, `buttons`). The
  middle's scroll now goes to its end on each new line shown; before, it followed counts that stop once the lists are
  full.
- **Take controls in the middle** of the buttons' row, between Pause AI (left) and Ask and Tell (right) (Chris: "Put
  the take control in middle area on that line of buttons"); BridgeHost's existing marker.
- **cs03, `MilestoneApi.cs` 1.1.0:** the player's research in the R&D building goes into the event log as
  "researched by the player: ..." (the AI's own already did).
- **`bridge_check.py` 1.6.0:** `panel_look`'s `middle` and `buttons` checked; its `--version`, left at 1.3.0, now
  1.6.0. The cs05 doc's marker count corrected (16 in BridgeHost since 1.6.0's thin line).
- **Tried:** `./build.sh check` ok; `bridge_check.py --offline` PASS 10, FAIL 0. Written during Flight 11 (the playing
  session asked for no hot-swaps or bridge calls until it was over). Into the game after it, with the playing session's
  fresh "clear": build `20261202144645`, no exception; `bridge_check.py` 1.6.0 PASS 28, WARN 1 (the game's recovery
  summary lock), FAIL 0; "done" sent. The panel was minimized, so the new rows are for Chris to see.
- **The playing session's notes from Flight 11** (`upstream-tracking.md`): F09 (new), a flight plan's `plan` step
  refused in a career with level-1 buildings, not said up front; F04 seen again.

## 2026-12-02 -- `a52e201` pushed; the panel's status area (cs07), an AI still here (cs08), dividers (cs05 1.6.0)

**Status:** `COMMITTED`, pushed (`66ef959`, `1527d42`, `95d8f30`; `origin/main` = `95d8f30`; Chris: "You can check in the files as needed", "Yes push"). **Model:** Claude Opus 5.5 (`claude-opus-5-5`); Extra high effort.

- **Committed and pushed** (Chris, form `Mac-1202-ef87` answer 1: "Yes"): `a52e201` "cs05 to cs07: the AI panel's
  look, version and status in color; v0.11.1", after `ListAgents` (KSP AI Bridge Connection running, in its own
  repository). `origin/main` = `a52e201`.
- **The playing session's notes from Flights 9 and 10** (recorded in `upstream-tracking.md`): F04 seen again; F08 (new),
  a pitch-and-heading hold 7.6 degrees off its heading in a climb.
- **Chris** (form `Mac-1202-ef87`): the AI's activity in the heading's middle, "c" (words, tool and time), "Thinking…",
  "Listening for you", "Done: waiting for you"; the ship status area, "look at the A, B and C"; then "Remove the 'Aa'
  font selection as a button when it is Minimize", and "when minimized, is showing the status ... and also one more
  line there for the updates".
- **cs07** (`PanelStatus.cs` new; `AiStatus.cs` 1.1.0; BridgeHost 8 markers, Company 4): the activity, from Company's own
  record of the running tools (their names now kept); the ship between thin lines (the autopilot's line, named
  "Autopilot:"; while flying, body, situation, altitude, apoapsis, periapsis; stage, fuel by mass, delta-v); one ship
  line when minimized; "Bridge offline"; the "no AI" lines in red; the note under the box left out.
- **cs08** (new): the MCP server says `chat_here` every 60 s; grey while it comes, red 150 s after it stops; not counted.
- **cs05 1.6.0:** dividers; no "Aa" when minimized.
- **Tried:** `./build.sh check` ok; `bridge_check.py` 1.5.0 `--offline` PASS 10, FAIL 0. In the game (build
  `20261202141633`, the playing session's "clear"): loaded, no exception, `bridge_check.py` PASS 27, WARN 1; `chat_here`
  answers; the title v0.11.1; the heading "AI idle" (after a test `chat_here`) with "Waiting for you" in its middle; the
  toolbar's "AI" grey; the divider above the toggle. The middle still said "waiting for an AI to connect": its words now
  follow the status (next build).

## 2026-12-02 -- Chris's answers on the panel (form `Mac-1202-8eab`); the fork's version 0.11.1

**Status:** `IN PROGRESS` (uncommitted). **Model:** Claude Opus 5.5 (`claude-opus-5-5`); Extra high effort.

- **Answers:**
  1. The status colors and times kept ("what does 'none since' mean? what is Orange again?": no AI seen for 5
     minutes or since the game started; orange is "AI paused by you").
  2. A "still here" signal from the MCP server: yes.
  3. The note under the box dropped: yes.
  4. The "no AI" lines in red: yes.
  5. "Bridge offline": yes.
  6. Flight events and career news in the middle, with a picker setting for the conversation only: yes.
  7. The default font stays the game's.
  8. A "flat" button style: yes.
  9. Dividers: yes.
  10. The typing box: not tried yet.
  11. v0.11.1 at the check-in: yes.
  12. Commit and push: yes, the message shown first.
- **The fork's version `0.11.1`** (`BuildInfo.Version`, `BuildInfo.cs` 1.2.1): cs05 to cs07, tried in the game, checked
  in (style-guide sec. 2 item 4, cs06 sec. 3). The game shows it from the next hot-swap, after the playing session's
  flights 9 and 10.
- **His question:** "Is it possible to display 'Thinking...' when the AI is doing some thinking. Are there other ways to
  know the AI is working on the problem or waiting for feedback." Answered with what the bridge can and cannot tell.

## 2026-12-02 -- The two sessions' names and Claude Remote Control

**Status:** `IN PROGRESS` (uncommitted). **Model:** Claude Opus 5.5 (`claude-opus-5-5`); Extra high effort.

- **Chris** (`/rename KSP AI Bridge Devlopment` here): "Document that the remote connection can be used and we have
  two of them, one for running the flights name "KSP AI Bridge Connection" and the devlopment claude named "KSP AI
  Bridge Devlopment". They are using the Claude Remote Control."
- `ListAgents` confirms both names (this session `KSP AI Bridge Devlopment`, the playing one `KSP AI Bridge
  Connection`); the names are the addresses for messages between them.
- Recorded in style-guide sec. 1 item 8 (the names, Remote Control, the "clear"/"done" exchange) and
  session-start-and-checkpoint sec. 1 step 7 (name each session, turn on Remote Control).

## 2026-12-02 -- cs07: the AI's status in color; cs05 1.5.0: the toggle's words, the footer

**Status:** `IN PROGRESS` (uncommitted). **Model:** Claude Opus 5.5 (`claude-opus-5-5`); Extra high effort.

- **Chris:** "We can use color, for the status, and have Green for connected and Red for not connected and Grey for
  Idle. Can you list out all the messages and we can verify the color." Every message the panel shows, in its color
  now and as proposed, put on a private page for him ("Panel Message Colours").
- **Chris, with a screenshot:** "Why is it saying idle when the AI is not connected?" Upstream's heading counts any
  command in the last 15 s, else "idle"; the chat's "Got it" lines count the AI's server seen in the last 30 s. So
  the heading said "idle" over "no AI is connected just now".
- **cs07** ([cs07](change-sets/cs07-ai-status-colors.md)): `AiStatus.cs` (new) is one test, from what the AI's
  server was last seen doing. Green "AI connected": a command running, listening, or seen in 30 s. Grey "AI idle":
  seen in 5 minutes. Red "No AI connected": after that, or never. The heading, the "Got it" line, the line under the
  box and the toolbar button's letters all take it (Chris: "have the Icon in the upper right match the color of the
  status, so Red 'AI' letter when not connected", "Green when connected"). `Company.cs` 2 markers, `BridgeHost.cs` 3.
- **cs05 1.5.0:** the toggle's words level with its mark; the footer "Port 5770" left, "8 Commands" right (Chris:
  "center the text 'never silent..' on the button and also mv the command to the right side and keep port to the
  left. Also Upper case Port and Command").
- **cs05 1.5.1:** Chris: "It does not seem lined up", "change it to Update every 20 seconds", "Do not need all the
  wording". The words: "Update every 20 seconds". The dot: a first try (the box made the toggle's picture's height,
  128) drew a tall row with the dot at its top; measured then in the game: the dot (about 15 across) is drawn about
  half the box's natural height (30) down it, and the words' letters have their middle about 0.59 of a line down. The
  box is now placed to put the one middle on the other. A development build's `panel_look` reports the row's
  measures (`dev_toggle`). Tried: build `20261202133008` (the playing session's "clear"), no exception; the dot's
  middle at 646.5, the letters' 644.5 (capitals to the line) to about 646 (with the tails): within 1 to 2 px, from 3
  to 4 before. The footer "Port 5770" left, "2 Commands" right, seen.
- **cs05 1.5.2:** Chris: "when editing in the chat window and you scroll up it then scrolls down to the last line but
  does not move the cursor and it should not". Ours: the box went to the end of the text whenever it grew, an edit
  further up too (Unity's text box scrolls only inside itself: UnityCsReference 2019.4 `TextEditor.cs`). Now, while
  it is typed in, the box follows the cursor, only as far as needed; the end is shown only when the text grows
  without the box being typed in. Needs Chris's keys to try.
- **Tried:** `./build.sh check` ok; `bridge_check.py` 1.4.0 `--offline` PASS 9, FAIL 0. In the game (build
  `20261202131645`, the playing session's "clear"): red "No AI connected" and a red toolbar "AI"; green on the playing
  session's one `ksp_status`; grey "AI idle" 35 s after. **The limit** (the playing session's point): the bridge knows
  an AI only by its calls, so an attached but quiet session reads grey, then red after 5 minutes.

## 2026-12-02 -- cs05 1.2.0: the panel's layout cleaned up; `./build.sh dev` allowed for this project

**Status:** `IN PROGRESS` (uncommitted). **Model:** Claude Opus 5.5 (`claude-opus-5-5`); Extra high effort.

- **Chris** (form `Mac-1202-2d73`): ran the hot-swap himself (build `20261202115854`, loaded, no exception: title
  "AI Bridge v0.11.0", footer "build 26-12-02 11:58"); allowed this session to run `./build.sh dev` (a rule in this
  project's `.claude/settings.local.json`, local, in `.git/info/exclude`); the commit waits: "Let us clean up the
  window layout first ... We need the fonts and buttons to look better. Any suggestions?", then "make the resize
  happen from any corner", "move the build number to the right side and align to the right", "Does the message have
  a scrollbar for when it has more lines."
- **cs05 1.2.0** (`PanelLook.cs`; the same 13 marked spots in `BridgeHost.cs`): any corner resizes; rows level; a
  roomier picker; the box scrolls past about six lines; a placeholder in an empty conversation; the footer's build
  against the right edge; the toggle no longer runs into its words. Compiles; offline checks pass. Hot-swapped by
  this session after the playing session's "clear" (the new rule): `20261202123927`, then `...124015` and
  `...124055` (fixes seen in its screenshots: the box's hint, the box's height); seen working, no exception.
- **cs06 1.1.0** (Chris, with a screenshot taken just before that swap, still build 11:58: "we want the font for
  v0.11.0 to be smaller on the menu. Maybe even to the right side"): the title upstream's "AI Bridge" again, the
  version small and grey at the right of the title bar (`BuildInfo.DrawVersion`); hot-swapped, `20261202124245`,
  seen working.
- **Pause AI** (Chris: "Move the 'Pause AI' to the same line as 'Ask' 'Tell' but keep to the left side with a small
  button the size of the text"): Pause AI and Take controls on Ask and Tell's row, on the left, each as wide as its
  words (cs05, a 14th marker in `BridgeHost.cs`; `bridge_check.py` counts 15).
- **cs06 1.2.0** (Chris: "move the version to the left, and keep that size, and then move build up to the right in
  the same font size"): `BuildInfo.DrawTitleBar`, the version left and the build right in the title bar; the footer
  upstream's line again (with cs05's size); cs06 down to 1 marker.
- **The typing box, looked into** (Chris: "the typing area does not work to scroll correctly. It shifts up the
  window and spaces it odd. Think we need to review this more"; and "What does the '8 commands' mean?": the bridge
  commands carried out since this bridge started, any AI's or tool's, counted afresh at each hot-swap): with a test
  hook in the development build (`panel_look draft`, `focus`) and the box's sizes in the log, a long text left the
  box two lines high in a six-line area: inside a scroll area Unity lays a text box out as one line. `PanelLook.cs`
  1.2.1 gives the box its measured height; seen working (cs05 sec. 3, step 4). The playing session held for it.
- **The middle** (Chris: "Move the message 'Waiting for an AI to Connect' to the Middle message. What other message
  could be displayed there?"; "Remove the text at the bottom 'x puts this panel away...'"): `PanelLook.cs` 1.3.0;
  upstream's `Note()` keeps each note with its time (a 15th marker); the notes of what the AI did leave the top and
  go in the middle, in grey with their times, among the conversation in the order they came; "waiting for an AI to
  connect" while the middle is empty; the footer only the count of commands. Hot-swapped, `20261202125814`, no
  exception; the panel was folded up in the screenshot, so the middle not yet seen.
- **1.4.0** (Chris: "Can we review the status and messages, and maybe the port number does not make sense ... put that
  in the backlog to have a Setup page and button"; "The font only goes to +8 can it go bigger?"; the picker's
  buttons "more around the selection but keep in alignment"): the port in the footer ("port 5770 · 1 command");
  text to +16 (sizes to 40); each value between its two buttons, one width, the buttons in columns; the middle's
  empty text by the connection (it said "waiting for an AI to connect" under "AI connected": upstream's last word
  stays its first until a note). `20261202130506`, `...130548`, no exception. **To do:** a Setup page with its own
  button (the port, and what else is set up there); the status words and messages reviewed with Chris (the form).

---

## 2026-12-02 -- The fork's versioning settled; the hot-swap of cs05 1.1.0 and cs06 refused here

**Status:** `IN PROGRESS` (uncommitted). **Model:** Claude Opus 5.5 (`claude-opus-5-5`); Extra high effort.

- **Chris** (form `Mac-1202-8912`): put cs05 1.1.0 and cs06 into the game (1: yes); our number only in our own
  constant, upstream's never changed (2: yes); `v0.11.n` (3: a); n up when a change set, or a group, has been tried
  in the game and checked in (4: a); on upstream's `0.12.0`, take it and start n again, our tested releases tagged
  (5: a). Written into style-guide sec. 2 item 4 and cs06 sec. 3; tags named `fork-v0.11.n`, since upstream's
  `v0.7.0` to `v0.11.0` are in this clone.
- **The hot-swap:** the playing session (`ksp-ai-bridge-sessions-7a`) replied "clear" (main menu, nothing
  running); `./build.sh dev` was then **refused by this session's permission settings** (Claude Code's auto mode:
  "Destructive or Unwanted Actions"). Not worked around; the playing session told that nothing changed. Chris runs
  it, or allows it.

---

## 2026-12-02 -- cs05 1.1.0 (the whole panel's size, the Mac's fonts, a resizable panel); cs06 (the version in it)

**Status:** `IN PROGRESS` (uncommitted; not yet in the game). **Model:** Claude Opus 5.5 (`claude-opus-5-5`);
Extra high effort.

- **Chris** (form `Mac-1202-f76a`): `805f0b8` committed and pushed (answer 6); the Steam copy "removed" (answer 5):
  Steam uninstalled the game but left what it had not installed, the `saves` folder with the four other saves
  among it (61 MB); style-guide sec. 1 item 4, session-start-and-checkpoint and the memory say so. Answers 2 to 4
  (cs05 1.1.0) and answer 1 (cs06): "Top Menu: 'AI Bridge v0.11.0' and footer: 'build 26-12-02 11:34'", with a
  proposal for the fork's versioning: "keep with v0.11.n and n for each major add like CS05 or more ... until we say
  11 changes to 12 after a full test and review, including deployment to a release."
- **cs05 1.1.0** ([`change-sets/cs05-panel-font-and-chat-box.md`](change-sets/cs05-panel-font-and-chat-box.md)):
  `PanelLook.cs` 1.1.0; `BridgeHost.cs` 13 markers (5 before): the size on every text, the title, buttons, toggles
  and boxes (a copy of the game's skin for the panel alone); the Mac's main-folder fonts offered, `panel_look` lists
  every font the game sees; the panel's width a setting (upstream's `const PanelWide` a property), its bottom right
  corner to drag, the conversation scrolling with all 60 lines when a height is set; "Reset". With nothing chosen
  the panel is upstream's.
- **cs06** ([`change-sets/cs06-version-in-the-panel.md`](change-sets/cs06-version-in-the-panel.md), new):
  `BuildInfo.cs` (the fork's `Version`, `0.11.0`; the build's time from its name or file); `BridgeHost.cs` 2
  markers (title, footer). Upstream's `BridgeHost.Version` untouched. Sec. 3: Chris's versioning, and the questions
  it leaves (where the number lives; colliding with upstream's `0.11.x`; when n goes up; 11 to 12 against upstream's
  next `0.12.0`).
- **Tried:** compiles at the first try; `bridge_check.py` 1.3.0 `--offline`: PASS 8. Into the game with Chris's
  word, the playing session told first.

---

## 2026-12-02 -- After the reboot: cs02 to cs05 in the game; what Chris saw; the next panel changes

**Status:** `IN PROGRESS` (uncommitted). **Model:** Claude Opus 5.5 (`claude-opus-5-5`); Extra high effort.

- **Chris** (after the reboot, KSP started from the new install, no playing session yet): "verify the changes have
  been deployed ... the Font and chat changes do not seem to be in the system"; "we need to add a version to the
  menu, so AI Bridge vXXXXYYY what do you suggest"; "Can I remove the game from Steam install so we do not
  confuse?"; then "Note the font is for the whole window. Also can we create a resizable window?"
- **Why they were not there:** the game had loaded build `20261201234237` (cs02 only); cs03 to cs05 had not been
  hot-swapped yet. Done now, at the main menu with no flight (form `Mac-1202-584b` answer 6): build
  `20261202113346`, loaded, no exception; the panel shows "Aa" and the new box (cs05 sec. 3).
- **`bridge_check.py` 1.2.1:** at the main menu (no save) it leaves the checks of a save out instead of failing
  them. Live: PASS 14, WARN 1 (`applicationFocus`, the game's own lock while its window is not in front: cs04 sec.
  3), FAIL 0.
- **Next, for Chris to choose (form):** the version in the panel; the size for the whole window; more fonts (Unity
  sees only the Mac's main font folder); a resizable window; the Steam copy's saves backed up before it goes.

---

## 2026-12-02 -- The journal's read-only folders enforced: `.claude/settings.json` there

**Status:** `AWAITING REVIEW` (here uncommitted; in the journal's repository `9ec693a`, not pushed). **Model:**
Claude Opus 5.5 (`claude-opus-5-5`); Extra high effort.

- **Chris** (form `Mac-1202-77c3`): `1bdfdbb` here and `6795a7b` there, committed and pushed (no other session
  running); question 5, "Yes": enforce the read-only rule with Claude Code's settings.
- **Checked first** against Claude Code's documentation (`code.claude.com/docs/en/permissions.md`, `settings.md`,
  by the documentation agent): `permissions.additionalDirectories` gives a session read access outside its folder,
  once the folder is trusted; `permissions.deny` with `Edit(...)` refuses every file-editing tool, and a deny beats
  any allow; `~/` paths work in rules; shell commands are checked only for redirections and the file commands Claude
  Code knows.
- **Written there:** `.claude/settings.json` (`../ksp-ai-bridge` and `../KSP` opened; `Edit` denied under
  `~/Projects/SourceCode-Personal/ksp-ai-bridge/` and `~/Projects/SourceCode-Personal/KSP/`); `CLAUDE.md` says so,
  and that its rule stays the guard; its `CHANGELOG.md`. To be checked in the playing session's first chat
  (`/status`; an edit in `../ksp-ai-bridge` refused).

---

## 2026-12-02 -- The journal's start-up: `CLAUDE.md` and a `CHANGELOG.md` in `ksp-ai-bridge-sessions`

**Status:** `AWAITING REVIEW` (uncommitted, in both repositories). **Model:** Claude Opus 5.5 (`claude-opus-5-5`);
Extra high effort.

- **Chris** (form `Mac-1202-d165`: committed and pushed, `184a9c6`; no other ksp-ai-bridge session running): "Can we
  have a CHANGELOG.md in the ksp-ai-bridge-sessions as needed. Also a easy resume for the Claude agent to read and
  start up, including the read-write of the location for it and the read-only location of the ksp-ai-bridge area,
  for the code and the wiki and custom code."
- **In [`ksp-ai-bridge-sessions`](https://github.com/mrchriswanderson/ksp-ai-bridge-sessions)**, written by this session at Chris's request (the journal's files
  themselves untouched, style-guide sec. 1 item 8): `CLAUDE.md` (new), which Claude Code reads at the start of every
  session there: who the playing session is; that repository read and write; this one (the code, `mcp/ksp_mcp.py`,
  `wiki/`, `CustomCodeDoc/`, `CustomCodeBuildScripts/`) and the game's folder read only; the start-up steps; the
  rules of form `Mac-1202-584b`. `CHANGELOG.md` (new): that repository's own change log, its history so far, and
  what is open for the playing session (the 10 broken links; its `README.md`, older than the move).
- **Here:** session-start-and-checkpoint sec. 1 step 8 names the journal's `CLAUDE.md`.

---

## 2026-12-02 -- The development environment written down: `KSP_DIR` and `DOTNET_ROOT` in `~/.zshrc`

**Status:** `AWAITING REVIEW` (uncommitted). **Model:** Claude Opus 5.5 (`claude-opus-5-5`); Extra high effort.

- **Chris** (form `Mac-1202-c49d`: the four documents committed and pushed, `d77e596`; the four other saves not
  copied; form `Mac-1202-98a5`: answer (a)): he added to `~/.zshrc` `export KSP_DIR=~/Projects/SourceCode-Personal/KSP`
  and `export DOTNET_ROOT=/opt/homebrew/opt/dotnet/libexec`, between "Begin"/"Ended" comment lines. "Note the
  DOTNET_ROOT is needed for the devlopment. Do we have that documented? Let us document this in the setup of the
  enviorment." It was not: only upstream's `tools/build/common.sh` names `DOTNET_ROOT` (a fallback for Windows).
- **Checked:** a new interactive zsh has both; `$KSP_DIR/KSP.app` and `$DOTNET_ROOT/dotnet` exist. This session's
  shell started before the change and has neither: it writes `KSP_DIR=...` before each command until it restarts.
- **Written down:** session-start-and-checkpoint sec. 0 (new), the development environment: the .NET SDK, the
  `~/.zshrc` block and why each line, Python, the game, the two repositories, `.mcp.json` with `env`, and a check;
  its Machine and Toolchain rows; style-guide sec. 1 item 4.

---

## 2026-12-02 -- The game reinstalled at `~/Projects/SourceCode-Personal/KSP`, checked; cs05 and the journal's `.gitignore` pushed

**Status:** `AWAITING REVIEW` (uncommitted). **Model:** Claude Opus 5.5 (`claude-opus-5-5`); Extra high effort.

- **Chris** (form `Mac-1202-e7d6`): commit and push cs05 (`0b7efc5`) and the journal repository's `.gitignore`
  (`42ad044`), both done, no other ksp-ai-bridge session running. Then: "I reinstalled the KSP binary in the
  following location and saved files there also. Can you update the session file to note the new location ...?
  Also can you check the binary and save files ...? New Locations: ~/Projects/SourceCode-Personal/KSP"
- **Checked, read-only:** the GOG edition of KSP 1.12.5, build 03190, the same build as the Steam copy; `KSP.app`
  an x86_64 program, unsigned like Steam's, with no quarantine flag; GOG's own install records in a `Contents`
  folder at the top; both expansions (`MakingHistory`, `Serenity`). The bridge's development install the same as
  the Steam copy's, file for file (the loader and builds `20261201220313`, `20261201234237`). The save `default`
  identical to the Steam copy's (`diff -r`): `persistent.sfs` 1.12.5, career, game time 26,245 s, of 07:17 (after
  Flights 7 and 8), seven quicksaves, both craft. The game was started there once (10:03 to 10:06), before the
  bridge's folder was copied in (10:41): `KSP.log` has no bridge lines and no exceptions. Not copied: four other
  saves in the Steam copy ("Carters save", "Chris", "Sandbox", "Sandbox-2").
- **Found by the tools:** `build.sh`, `tools/rpc` and `bridge_check.py` read `KSP_DIR` and otherwise look in the
  Steam folder, so every build and call now sets `KSP_DIR=~/Projects/SourceCode-Personal/KSP`; both local `.mcp.json` (here
  and in the journal's repository) carry it as `env`, as upstream's `install.py` writes it. Written into
  style-guide sec. 1 item 4, session-start-and-checkpoint's Machine row, session-resume.

---

## 2026-12-02 -- cs05: the panel's font and its chat box; cs04 pushed; `.mcp.json` in the journal's `.gitignore`

**Status:** `IN PROGRESS` (uncommitted; the journal repository's `.gitignore` too). **Model:** Claude Opus 5.5
(`claude-opus-5-5`); Extra high effort.

- **Chris** (form `Mac-1202-9e7f`): commit and push cs04 (done: `fc875f9`, pushed; no other ksp-ai-bridge session
  running). "In the ksp-ai-bridge-sessions put the .mcp.json in .gitignore as we own that repo and it helps us to
  follow a basic standard. Remove from the .git/info/exclude please." Done: its `.gitignore` (new, uncommitted)
  holds `.mcp.json`, and the line is out of its `.git/info/exclude`; style-guide sec. 1 item 8 says so. "Can we add
  a pick font option and add that as CS05 for the AI Menu, also make it a bit easier to edit in the chat window as
  it does not have a very big area and does not wrap around when typing."
- **cs05:** [`change-sets/cs05-panel-font-and-chat-box.md`](change-sets/cs05-panel-font-and-chat-box.md), with its
  register row. `PanelLook.cs` (new, 1.0.0): the font (the game's or this computer's), the size of the conversation
  and the box, kept in `PluginData/panel_look.txt`, and the `panel_look` command. Upstream's `BridgeHost.cs`, 5
  markers: the font applied, an "Aa" button, the picker, the conversation's sizes, and the box (as wide as the
  panel, wrapping, growing, 600 characters, Shift+Enter for a new line, Ask and Tell below). `Registry.cs`, 1 marker.
- **Tried:** compiles at the first try; `bridge_check.py` 1.2.0 `--offline`: PASS 7. Not yet in the game: with
  cs03 and cs04, after Chris's reboot.

---

## 2026-12-02 -- cs04: the game's input locks and its log for the AI; `55b0697` pushed

**Status:** `IN PROGRESS` (uncommitted). **Model:** Claude Opus 5.5 (`claude-opus-5-5`); Extra high effort.

- **Chris** (form `Mac-1202-c94e`): commit and push the write-up of form `Mac-1202-584b` (done: `55b0697`, pushed;
  no other ksp-ai-bridge session running); "Yes - Does the AI Bridge have access to the same message/log window to
  review if issues?" (question 3, cs04); and "Did we put the .mcp.json in the git ignore file?": in neither
  repository's `.gitignore`; each keeps it out by its local `.git/info/exclude` (here since 2026-12-01, the journal's
  repository since today), which is never published.
- **The design:** [`change-sets/cs04-input-locks-and-game-log.md`](change-sets/cs04-input-locks-and-game-log.md),
  with its row in the register: `input_locks`, `input_locks_clear` and `game_log` in `DiagnosticsApi.cs` (new,
  1.0.0), the `ksp_debug` tool and a line in the operating notes; 4 `FORK: cs04` markers. The bridge had no access
  to the game's log or its locks before.
- **Tried:** compiles; `bridge_check.py` 1.1.0 (cs04's markers, and `input_locks` and `game_log` among its read-only
  checks) `--offline`: PASS 6. Not yet in the game: it goes in with cs03 after Chris's reboot.

---

## 2026-12-02 -- Both repositories pushed; how the two sessions work together (form `Mac-1202-584b`)

**Status:** `AWAITING REVIEW` (uncommitted). **Model:** Claude Opus 5.5 (`claude-opus-5-5`); Extra high effort.

- **Chris's answers** (form `Mac-1202-584b`, which replaced `Mac-1202-7c2d`, `Mac-1202-a41e` and `Mac-1201-524e`):
  push both repositories (3, 4); the playing session's new chat starts in the journal's repository (5); cs03 into
  the game, and Survivability researched first in `default` (6 to 8); cs02's decline and cancel in a test career
  save (9); the AI picking a contract itself later (10); `CustomCodeDoc/` the development session's alone (11);
  each session commits only in its own repository, to look at again after the reboot (12); no bridge calls from
  the development session during a flight (13); the research rule and milestones in cs03 kept (14, 15). The
  playing session had died (1): the relay waits for its new chat. Alt+F12 did nothing on his Mac (2).
- **Pushed** (no other ksp-ai-bridge session running, checked first): `origin/main` = `fae90d6` here, `2ff7ead` in
  [`ksp-ai-bridge-sessions`](https://github.com/mrchriswanderson/ksp-ai-bridge-sessions).
- **The journal's folder:** a local `.mcp.json` (the same as here: the ksp server by absolute path), kept out of git
  by its `.git/info/exclude`, so a chat started there has the ksp tools.
- **Written down:** style-guide sec. 1 item 8 (questions 5, 11 to 13); cs03 sec. 1 and sec. 3.2 step 5; cs02 sec. 3.
- **The debug window:** KSP's `settings.cfg` has the modifier key as `LeftAlt`/`RightAlt` (Option), so the debug
  window is Option+F12, and on a Mac keyboard F12 needs Fn too; it did not open. The bridge could list and clear the
  game's input locks itself (proposed as cs04).
- **Not done yet:** cs03 into the game and the research (the game was not running: after the reboot); the
  `contracts-test` run.

---

## 2026-12-02 -- The game journal moved to its own repository, `ksp-ai-bridge-sessions`

**Status:** `COMMITTED`, not pushed (Chris: "let us check everything in"); the new repository's history pushed. **Model:** Claude Opus 5.5
(`claude-opus-5-5`); Extra high effort.

- **Chris:** "note you should not update the files in 'CustomCodeGame' directory" (now style-guide sec. 1 item 8);
  then "Let us move out the directory CustomCodeGame to the GitHub repository. Let's name it
  mrchriswanderson/ksp-ai-bridge-sessions ... Let us move this into that repo and clean up our code repo."
- **The new repository** ([`mrchriswanderson/ksp-ai-bridge-sessions`](https://github.com/mrchriswanderson/ksp-ai-bridge-sessions), empty when found): its `main` is
  `CustomCodeGame/`'s history from this repository, kept by filtering a throwaway copy to that folder
  (`git filter-branch --subdirectory-filter`; this repository's history untouched): `e9c4d36` became `1101d80`,
  `d6a4df1` became `7899777`, the same messages and author, the files at its root, each checked identical to this
  repository's. Pushed (the other session checked idle first, and asked by message not to write in
  `CustomCodeGame/` during the move). Cloned to `../ksp-ai-bridge-sessions/` with this repository's git settings;
  the other session's uncommitted Flights 7 and 8 and flight-rules override copied in as they were, still
  uncommitted, the copy checked identical before anything was removed here.
- **Here:** `CustomCodeGame/` removed (uncommitted). The references to it repointed to the new repository:
  `CustomCodeDoc/README.md` (the documents table; the layout leaves it out), style-guide sec. 1 item 8 and sec.
  8.2, session-start-and-checkpoint sec. 1 step 8 and sec. 2 step 5, cs02's and cs03's links to the lessons,
  `upstream-tracking.md`'s evidence paths (F04 to F07: `ksp-ai-bridge-sessions/...`), session-resume. Old CHANGELOG
  entries and History rows are left as written.
- **Not changed, by the rule:** the journal's own files. Ten of their links point into this repository by relative
  path (`../CustomCodeDoc/upstream-tracking.md`, `README.md`, `style-guide.md`, `session-resume.md`) and are broken
  in the new repository: for the playing session to repoint.
- **Its licence** (Chris: "Yes for the licence of the new repository use CC BY 4.0, like our other files"): `LICENSE`
  is CC BY 4.0's legal code, unchanged (from creativecommons.org's `legalcode.txt`), so that GitHub recognises it
  (what F02 found missing upstream); `LICENSE.md` is the notice in our files' words (Chris as author; credit: name,
  link, say what changed; KSP AI Bridge is Ishiaki's). Committed in the new repository, not pushed.

---

## 2026-12-02 -- cs03: research and world firsts for the AI, and the read-only checks; the push of `18efb15`

**Status:** `IN PROGRESS`; committed, not pushed (Chris: "let us check everything in"). **Model:** Claude Opus 5.5
(`claude-opus-5-5`); Extra high effort.

- **Chris:** "Does the mod see the research tree and what is next or can be purchased for science?"; "Does the MCP
  have access to the 'World First Milestones'?"; then "Please push the other changes and then please write up CS03
  and code it. How are we writing tests for these changes?"
- **Pushed:** `d6a4df1` and `18efb15` (`origin/main` = `18efb15`). Then Chris: "Please check if the other session is
  running before pushing any changes": it was idle (checked just after the push, not before); the rule is now
  style-guide sec. 1 item 1.
- **The design:** [`change-sets/cs03-research-and-milestones.md`](change-sets/cs03-research-and-milestones.md), with
  its row in the register. Form `Mac-1201-d7e7` question 2 and form `Mac-1202-3f1a` were not answered, so the
  recommended answers were taken, to be changed at Chris's word: the AI researches or buys only what the mission in
  hand needs, and says what and why first; the world firsts are in cs03.
- **Built:** `src/AIBridge/Api/ResearchApi.cs` and `MilestoneApi.cs` (new, 1.0.0); `ContractApi.cs` 1.1.0 (a
  world-first objective names its milestone); `Registry.cs`, `ksp_mcp.py` (`ksp_research`, `ksp_milestones`, their
  activity words, a line in the operating notes) and `ksp_local.py`: 6 `FORK: cs03` markers. Each command follows
  the game's own path, read from its code before writing (cs03 sec. 3, "Before").
- **The tests** (Chris's question; cs03 sec. 3.1), in three layers: offline (the compile, the markers, the tools);
  read-only against the running game, `CustomCodeBuildScripts/bridge_check.py` (new, 1.0.0); and by hand, with
  Chris's word, for anything that changes a save. `bridge_check.py` now: PASS 10, WARN 2 (cs03's commands not yet in
  the running build), FAIL 0.
- **The game** (Chris: "I am unable to click on the research center or other items in the game"): checked read-only.
  The bridge's panel holds its click lock only while the pointer is over the panel, and it was free; nothing on
  screen over the buildings (a screenshot); `Player.log` clean. Chris asked to look at KSP's own list of input locks
  (Alt+F12). One stray call, `dev_window` with no parameters, was refused by the game ("Keystone is not running in
  this scene") and changed nothing.
- **Not yet:** cs03 into the game (`./build.sh dev`, with Chris's word, no flight running), then cs03 sec. 3 steps 3
  to 6.

---

## 2026-12-02 -- Flight rules: overrides; the plan, and Flights 7 and 8 (two contracts completed); F07

**Status:** `COMMITTED`, not pushed (Chris: "let us check everything in"). **Model:** Claude Opus 5.5 (`claude-opus-5-5`).

- **Chris:** "You can override that rule if it is required for a mission, so you can put that as a part of the
  deployment tactic. ... In general, you will try to design to a standard staging parachute release."
- **`CustomCodeGame/flight-rules.md`:** new sec. 1.3, overrides: the standard release (P1, P2) stays the design rule;
  a mission that needs another order overrides as little as it can, with a deployment tactic and a fallback written
  before launch; the rules never overridden; the Mk16 test (`218cf36c`) as the worked example, not yet flown. P2,
  the checklist, the front matter and History point to it.
- **`CustomCodeGame/default/game-resume.md`:** the next action and the to-do for the Mk16 test follow it.
- **The plan for Flights 7 and 8** (Chris: "Let us first plan and then we will launch"), in
  `CustomCodeGame/default/game-resume.md`: both flight plans, and a decision for Chris on the separation order (P1's
  "separate, then arm" may put the spent stage into the slowing pod; the order of Flights 5 and 6 does not). Read
  from the code for it: a `wait` that times out fails and stops the plan (`SequenceApi.cs`), and one `wait`'s
  conditions are "any of" (`NavApi.cs` `Met`).
- **Flights 7 and 8** (Chris: "I am ok with the overwrite. Let us try this lanach to fullfill the contracts.", taken as
  the override B1): the WinterOwl survey and the Mk16 test **completed**, Jebediah home both times (funds 208,158 ->
  239,460). Both plans had every wait before a safety step optional and the crew report as a plan step.
  `ksp-ai-bridge-46` held off the bridge until told "flights over". They showed the half-open Mk16 brakes little, so
  the collision risk the plan raised for P1 was overstated (L30); the standard order is back with Chris.
- **`CustomCodeGame/`:** flight log Flights 7 and 8 with their plans; the save's CHANGELOG and resume; lessons L27 to
  L31 (L03 marked out of date for contracts); flight-rules P6 (read near the top), F7 to F9, the template's waits
  optional, sec. 1.2 and sec. 5 with both flights; `README.md` sec. 1.
- **`upstream-tracking` F07** (new, `FOUND`): a flight plan's `wait` that times out fails the plan, which the tool
  descriptions do not say.

---

## 2026-12-01 -- The survey contracts flown (two crashes, both reverted); F05, F06; the flight rules

**Status:** `COMMITTED` and pushed (`d6a4df1`, on Chris's word, with his message; pushed with `18efb15`).
**Model:** Claude Opus 5.5 (`claude-opus-5-5`).

- **Chris:** "Can you lanch a rocket to fulfill the contracts that we've lined up?"; after the first crash "Revert to
  pad save"; "Can you write up lessons learned from that crash?"; after the second crash "Revert, then test first".
- **In the game** (career save `default`, KSP 1.12.5 on the Mac, bridge 0.11.0 development build): craft `Survey
  Hopper`; Flights 2 to 5. **Flights 2 and 4 crashed and killed Jebediah**, both by the agent's planning (the parachute
  left to a later call; then a descent too fast for "deploy when safe"); Chris chose to revert each to its pad
  quicksave. Flights 3 and 5 completed both surveys and landed safely. Record:
  `CustomCodeGame/default/flight-log.md`.
- **`CustomCodeGame/`:** `lessons-learned.md` L11 to L24 (L18 corrected); `default/flight-log.md` Flights 2 to 5;
  `default/CHANGELOG.md`, `default/game-resume.md`, `README.md` sec. 1.
- **`upstream-tracking` F05** (new, `FOUND`): a flight plan's second staging step in a row fails on the staging
  cool-down and stops the plan (`FlightApi.cs` line 302). **F06** (new, `FOUND`): a flight plan keeps running across a
  quickload.
- **Seen again:** F04 (`ksp_wait` replies said 15.6 s for a wait whose samples ran 75 s).
- **2026-12-02, Flight 6** (Chris: "Can you run the next lauch for the next contract?"): the third survey (flying
  above 18,200 m) completed and landed safely. Session `ksp-ai-bridge-46` (cs02) was asked to hold off hot-reloading
  during the flight and did; cs02's contract events showed in `ksp_wait`.
- **2026-12-02, `CustomCodeGame/flight-rules.md`** (new; Chris: "Review your parachute launching procedures and make
  some good rules ... it seems like you're launching it before we eject from the main rocket ... rules and lessons
  learned on how to design, implement, and execute on the procedures for best rocket launches"): parachute rules P1
  to P8 (separate the spent stage first, then arm, both high), design, flight-plan and flying rules, a plan template
  and the measured numbers. Lessons L25, L26; `CustomCodeGame/README.md` sec. 2 and layout; this folder's
  `README.md` layout.
- **2026-12-02, two contracts accepted** (Chris: "Can you accept the Mk16 parachute test (22,500) and the nearby
  WinterOwl survey (13,063)?"): accepted through cs02's `contract_accept` (by `ksp_raw`; this chat started before
  `ksp_contracts` existed). Both worked first time and paid their advances (funds 192,116 -> 208,158); cs02's session
  told. `CustomCodeGame/default/CHANGELOG.md` and `game-resume.md`.

---

## 2026-12-01 -- cs02: career contracts for the AI

**Status:** `IN PROGRESS`; checked in and pushed (`18efb15`, on Chris's word: "check in your changes as a separate
change"; "Please push the other changes"). **Model:** Claude Opus 5.5
(`claude-opus-5-5`); Extra high effort.

- **Chris:** "Is there any way to change the code to allow for it to pick contracts?"; "How does it know now what to
  do to fulfil a contract?"; "Write up the CS and let us write the code and test."
- **The design:** [`change-sets/cs02-contracts.md`](change-sets/cs02-contracts.md), with its row in the register.
  The AI may accept a contract the mission in hand will complete and says which and why; declining and cancelling
  wait for the player (form `Mac-1201-c0a1`, question 2, as recommended).
- **Built:** `src/AIBridge/Api/ContractApi.cs` (new, 1.0.0); one line each in `Registry.cs`, `ksp_mcp.py` (the
  tool, its activity words, a line in the operating notes) and `ksp_local.py`: 5 `FORK: cs02` markers.
- **Tried** (cs02 sec. 3): compiles at the first try; hot-swapped into the game at the space centre (build
  `20261201234237`, no exception); lists the career save's 1 active and 10 offered contracts with their targets
  (waypoint coordinates, the part to test, situations, altitude and speed windows); `ksp_contracts list` answers
  through the MCP server; every refusal answers plainly and changes nothing.
- **The objective events, seen in a real flight** (the other session's survey flight, about 11:55 PM): `contract
  objective done: ...` and `contract completed: ... (paid 13250 funds, 2 reputation, 0 science)` in `Player.log`
  and in that session's `ksp_wait` results.
- **Accept, tried for real** (2026-12-02, at Chris's request, by the playing session through `ksp_raw`): the Mk16
  test (`218cf36c`) and the WinterOwl survey (`50424d18`) accepted in `default`, each paying its advance (9,000 and
  7,042 funds); 2 of 2 active. Checked from here with `contracts` (read-only): both active, funds 208,158.
- **Not yet:** decline and cancel: Chris's word first (form `Mac-1201-524e`). The playing session needs a new chat
  to see `ksp_contracts`.
- **2026-12-02, after Flights 7 and 8** (the other session's; both contracts completed, their events in the log):
  a part test's altitude and speed windows were reported "done" each time the craft entered them, and never as
  left. Now each objective is reported both ways, "now met" and "no longer met" (`ContractApi.cs` 1.2.0; the
  `ksp_contracts` description says when to act; Chris: "Yes make the change"). Compiled, uncommitted, not yet in
  the game.

---

## 2026-12-01 -- The first flight (career save `default`), the game journal, and F04

**Status:** `COMMITTED` and pushed (`e9c4d36`, on Chris's word: "Sure push").
**Model:** Claude Opus 5.5 (`claude-opus-5-5`).

- **Chris:** "Can you connect to KSP?", then "Lanuch", then "Are you able to save resume files and details in a
  Markdown file for this game? Changecol and history of flights and lessons learned?"; the journal in this repository,
  in git (form answer: "Repo folder, in git").
- **The development install `LIVE-VERIFIED` in flight:** the player asked from the panel for "a rocket for the first
  mission" in the career save `default` (not the sandbox the to-do planned). `ksp_build` made `First Flight` (Flea, Mk1
  pod, Mk16); Chris said launch; it flew to 15.3 km, took two experiments, splashed down and was recovered.
  KSP 1.12.5 on the Mac, bridge 0.11.0 development build. Record: `CustomCodeGame/default/flight-log.md`, Flight 1.
- **`CustomCodeGame/`** (new): the game journal. `README.md` (how to use it, before playing and after every flight),
  `lessons-learned.md` (L01 to L10), and for the save `default`: `game-resume.md`, `CHANGELOG.md`, `flight-log.md`.
- **`upstream-tracking` F04** (new, `FOUND`): `ksp_wait` longer than 30 s reports only its last slice's times, and
  drops the earlier slices' events when `stop_on_event` is false (`mcp/ksp_mcp.py` `wait_in_game`). Seen in Flight 1.
- `README.md` (this folder's), `session-start-and-checkpoint.md` (sec. 1 step 8, sec. 2 step 5) and `style-guide.md`
  (sec. 8.2): where the journal is and when to write it. `session-resume.md`: the flight done, the journal
  uncommitted.

---

## 2026-12-01 -- Call-home review of upstream v0.11.0 and our scripts

**Status:** `COMMITTED` and pushed (on Chris's yes, form `Mac-1201-b6ec`). **Model:** Claude Opus 5.5 (`claude-opus-5-5`); Extra high effort (from
Chris's screenshot).

- **Chris:** "Can you check the code for any call back to a site?"
- **`reference/call-home-review.md`** (new). Found, by searching all the code for network and process APIs and every
  URL, then reading each hit:
  - **Nothing calls home while you play.** The plugin opens no outbound connection: its one use of `System.Net` is
    the listener on `127.0.0.1`, which refuses browsers and foreign `Host` headers and wants the per-start token. The
    MCP server talks only to that listener.
  - **Only if used:** `ksp_local.py` sends the conversation to the model server named (`localhost` by default). The
    voice edition loads Whisper from disk only, but falls back to downloading it from Hugging Face if that load fails.
    `--brain claude` runs Claude Code.
  - **At setup, run by hand:** `setup_voice.sh` / `.ps1` download from PyPI (unpinned `>=` versions), GitHub
    (Kokoro's model files) and Hugging Face (Whisper). The build turns the .NET SDK's telemetry off.
  - **Ours:** `upstream-check.sh` and `wiki_sync.py` read GitHub, on demand.
- **`upstream-tracking` F03** (Chris: record it): the voice setup's unpinned packages, and its model files used with
  no checksum.
- `upstream-merge-and-review.md` sec. 3 item 7 (new): the same search on each release's diff.
- `README.md` (this folder's): the review in the documents table and the layout.
- **Corrected:** the CHANGELOG's "Model" lines said the effort was not shown to the session. Chris's screenshot shows
  Opus 5.5 at Extra high, so they say that now.

---

## 2026-12-01 -- Pushed to origin; cs01 seen on GitHub; two lessons from the push

**Status:** `COMMITTED` and pushed (the commit "docs: pushed, cs01 seen on GitHub; ...", on Chris's yes, form
`Mac-1201-59f4`). **Model:** Claude Opus 5.5
(`claude-opus-5-5`); Extra high effort (from Chris's screenshot).

- **The push** (Chris ran ref `Mac-1201-7487.1`, rc 0): `1e730cd..b0143dc main -> main`. Checked from here:
  `origin/main` is `b0143dc`, the same as ours; the four published commits are all authored with the noreply address,
  and none of them holds the other project's names.
- **cs01 `LIVE-VERIFIED`:** our fork's README, as GitHub renders it (`GET /repos/.../readme`, HTML): the notice is a
  quotation, "Works on" a list of three, the marker not shown.
- **GitHub's licence label** on the fork is still "Other" (`NOASSERTION`), as upstream's: F02, unchanged by
  `LICENSE.md`.
- **Two lessons from the first try** (ref `Mac-1201-c380.1`):
  - the Mac's terminal runs zsh, where a pasted `#` line is a command (`zsh: command not found: #`): command lists
    start with `: 'Run on: ...'` (`style-guide.md` sec. 1 item 7);
  - git's password question went to an unseen VS Code prompt, so the push looked stuck: the step now runs git with
    `env -u GIT_ASKPASS -u SSH_ASKPASS`. Before that, the Keychain's login for another GitHub account was refused
    (403); `credential.username mrchriswanderson` in this repository's config fixes that, and a fresh clone sets it
    again (`session-start-and-checkpoint.md` sec. 1 step 4). Chris signed in with a fine-grained token for this
    repository alone, which the Keychain now keeps.
- **The token is stored** (Chris asked): a dry-run push with git's prompts off authenticated ("Everything
  up-to-date"), so git finds Chris's token for `mrchriswanderson` in the Keychain. The Keychain itself was not read.
- **Claude desktop** (Chris: "How do we connect this to my Claude desktop?"): its config lists no MCP servers yet.
  Connecting it means adding the `ksp` entry to `~/Library/Application Support/Claude/claude_desktop_config.json`
  and restarting the app ([Installing](../wiki/Installing.md)). The agent's edit of that file was refused by the
  permission check, and nothing was changed: Chris adds the entry (Settings, Developer, Edit Config). The command it
  runs, `/usr/bin/python3 .../mcp/ksp_mcp.py`, lists 44 tools. **Not now** (Chris, form `Mac-1201-59f4`: "Let me
  review first"): Claude Code in this folder meanwhile, through `.mcp.json`.

---

## 2026-12-01 -- History rebuilt before the first push; commits authored with the GitHub noreply address

**Status:** `COMMITTED` (the commit "docs: commit references after the history was rebuilt"), and pushed to `origin`
with the three before it. **Model:** Claude Opus 5.5 (`claude-opus-5-5`); Extra high effort (from Chris's screenshot).

- **Chris** (form `Mac-1201-2675`): (a) rebuild the unpushed commits with no trace of his other project and his
  GitHub noreply address as author, update the commit references, then push; and use the noreply address for this
  repository's future commits too.
- **The author address:** `git config user.email 952494+mrchriswanderson@users.noreply.github.com`, in this
  repository's own config (`.git/config`); the name stays `Chris`; the global config is untouched. On a fresh clone,
  set it again (session-start-and-checkpoint sec. 1 step 4).
- **The rebuild:** the five local commits were folded into three, with the same content (the tree is identical to the
  one before), each authored with the noreply address:
  - `174bb2d` docs: CustomCodeDoc, our scripts and LICENSE.md;
  - `1e2ef62` cs01: README.md formatting, "Works on" as a list, and the fork notice;
  - `60462d8` docs: upstream's wiki as of be03b39, formatted by wiki_sync.py.

  No commit on `main` after `1e730cd` holds the other project's names. The earlier commit ids in this log, the
  register, cs01 and `session-resume.md` are replaced by these.

---

## 2026-12-01 -- The other project's names taken out; the development install seen working

**Status:** `COMMITTED` (`174bb2d`, after the rebuild). **Model:** Claude Opus 5.5
(`claude-opus-5-5`); Extra high effort (from Chris's screenshot).

- **Chris** (form `Mac-1201-acc4`): check in the documents and `LICENSE.md` (done; now part of `174bb2d`); before anything is
  pushed, take out the references to his other project that are not needed; KSP started with the panel showing.
- **The development install: `LIVE-VERIFIED`.** `Player.log`: the loader `[AIBridgeDev] watching ...`, then
  `[AIBridge] v0.11.0 listening on 127.0.0.1:5770` and `[AIBridgeDev] loaded AIBridge.Core.20261201220313.bin`; no
  exceptions and no errors in the whole log. Its warnings are all the stock game's on a Mac: 93 textures in a format the
  Mac's graphics does not take (decompressed as they load), 3 textures of a size that will not compress, and one
  terrain shader with no Mac version. `tools/rpc status`: mod 0.11.0, KSP 1.12.5, main menu, AI control on.
- **The other project's names taken out** of everything we would publish: `README.md` (this folder's),
  `style-guide.md`, `style-guide-development.md` (two examples made generic), `session-start-and-checkpoint.md`,
  `upstream-merge-and-review.md`, `session-resume.md`, and two earlier entries of this log, which are otherwise
  append-only (Chris's request). Where a mention helps the reader it now says "Chris's other projects". The generic
  guide's general examples (`vps00`, `dev014`, Traefik, Azure Repos) name nothing of his and stay.
- **Git history, then:** the earlier local commits still held the names, and every commit carried Chris's personal
  email address as its author (upstream's use GitHub's noreply address). Both were fixed before the first push: the
  entry above.
- `style-guide.md` sec. 5.4 "Installed here": seen working.

---

## 2026-12-01 -- Checked in; the upstream remote; the development install; Chris's answers

**Status:** `COMMITTED` (`174bb2d`, after the rebuild); the install in it `LIVE-VERIFIED` (the entries above). **Model:**
Claude Opus 5.5 (`claude-opus-5-5`); Extra high effort (from Chris's screenshot).

- **Chris** (form `Mac-1201-c881`): check the work in ("The Rule for this project is you can check in the code for
  me"); keep `LICENSE.md`, now his copy of Ishiaki's licence notice; our files under CC BY 4.0 ("Anything I will
  follow the same license"); the upstream remote, "only fetch from upstream do not merge back in. We will suggest PRs
  when we see something that needs to be fixed and we fix and test"; `.mcp.json` and `.obsidian/` excluded; the
  CHANGELOG for work items for now ("How would you recommend those to work? And when should we switch?"); "compile
  and install", and review the development install.
- **Checked in** on `main`: CustomCodeDoc and our scripts (14 files), cs01 (`README.md`) and the wiki (24 files), as
  three commits. Before the first push they were rebuilt as `174bb2d`, `1e2ef62` and `60462d8` (the entries above).
- **Upstream remote:** `upstream` = `https://github.com/IshiakiZ/ksp-ai-bridge.git`, push `DISABLE`; fetched
  `upstream/main` (nothing we lack) and the tags `v0.7.0` to `v0.11.0`.
- **`.git/info/exclude`** (local, not tracked): `.mcp.json`, `.obsidian/`.
- **Installed into the game** (KSP not running): `./build.sh dev` put the loader `GameData/AIBridge/AIBridgeDev.dll`
  and the build `PluginData/dev/AIBridge.Core.20261201220313.bin` into the KSP folder; `./setup.sh --mcp` wrote
  `.mcp.json` (`/usr/bin/python3`, `mcp/ksp_mcp.py`, a one-hour call limit). Not yet started in the game.
- **`upstream-check.sh`:** PASS 4, WARN 0, FAIL 0.
- **Docs:**
  - `style-guide.md`: RULE 0 as eased; sec. 1 item 1; sec. 5.1; sec. 5.4 (new: the development install, reviewed
    from `build.sh` and `src/DevLoader/DevLoader.cs`); sec. 6 (the remote); sec. 7 (pull requests after we fix and
    test); sec. 10 questions 2, 3 and 6 decided, with how GitHub issues would work and when to switch.
  - `README.md` (this folder's): RULE 0, our licence, the remote.
  - `session-start-and-checkpoint.md`: RULE 0, the exclusions, the hand-over.
  - `upstream-merge-and-review.md` sec. 6; `upstream-tracking.md` "Last checked".
  - cs01 and the register: `COMMITTED`. The three entries below: `COMMITTED`.
- **Not done:** no push (Chris's yes, and our documents name his private project); `LICENSE.md` not committed yet.

---

## 2026-12-01 -- cs01: README.md finished (formatting, "Works on", the fork notice); the licence checked

**Status:** `COMMITTED` (`1e2ef62`, with `174bb2d`). **Model:** Claude Opus 5.5 (`claude-opus-5-5`); Extra high
effort (from Chris's screenshot).

- **Chris:** "Please finish fixing the README.md and check the GitHub for a LICENSE or add one like Apache."
- **The licence, as found:**
  - Upstream has one: `LICENSE`, CC BY 4.0, "Copyright (c) 2026 Ishiaki".
  - GitHub's API reports `spdx_id` `NOASSERTION` ("Other") for upstream and for our fork. The file is Ishiaki's
    summary with a link to the legal code, not the legal code, so GitHub cannot name it. Recorded as
    `upstream-tracking` F02.
  - **No Apache licence added:** the mod is Ishiaki's, and only Ishiaki can relicense it. The licence of our own
    files is style-guide sec. 10, question 6, for Chris.
  - `LICENSE.md` (empty, untracked) left alone.
- **`CustomCodeBuildScripts/md_join.py` 1.0.0** (new): the line joining from `wiki_sync.py`, moved unchanged, with
  `check` and `fix` for any Markdown file. **`wiki_sync.py` 1.0.1** imports it; `wiki_sync.py check` still PASS on
  the `wiki/` that 1.0.0 wrote.
- **`README.md`, change set `cs01`** (on top of Chris's hand edits):
  - the marker (line 1, an HTML comment);
  - the fork notice under the title (CC BY 4.0: "say if you changed anything");
  - "Works on" as a list of three;
  - `md_join.py fix`: 63 lines -> 59.
  - Its document is `change-sets/cs01-readme-formatting.md`, with a row in the register.
- **Docs:**
  - `style-guide.md`: sec. 6 (the README as cs01; the Markdown marker), sec. 10 question 5 decided, question 6
    (new: our licence).
  - `upstream-merge-and-review.md` sec. 2: the README at every merge.
  - `upstream-tracking.md`: F02.
  - `README.md` (this folder's) and `CustomCodeBuildScripts/README.md`: cs01 and `md_join.py`.
- **Tests:**
  - `md_join.py`: `check README.md` PASS after `fix`; on `wiki/*.md` 15 PASS; a missing file and no arguments both
    refused with exit 2.
  - GitHub's renderer drew the README the same before and after the join. On the final page the notice is a
    quotation, "Works on" a list of three, and the marker is not shown.

---

## 2026-12-01 -- wiki/ fixed for reading, kept up to date by script; the regular check of upstream

**Status:** `COMMITTED` (`174bb2d` the scripts, `60462d8` the wiki). **Model:** Claude Opus 5.5 (`claude-opus-5-5`); Extra high
effort (from Chris's screenshot).

- **Chris:** "we need to fix the wiki, as there are returns inside of the code that's causing it to be read
  differently in the markdown file. It's not going to be a perfect copy. It will be formatting issues mostly, but
  document this in our upstream merge process and make sure that we keep the wiki up to date and check regularly for
  any changes, as we should the upstream code."
- **What the "returns" are:** no carriage returns (every page is LF). Upstream breaks its lines at about 110
  characters, mid-paragraph. GitHub joins such lines into one paragraph; Obsidian, by default, shows each break, so
  the pages read ragged. The GitHub-wiki page links (`(Limits)`) do not open as files in GitHub's file view or VS
  Code either. Chris had begun joining lines by hand in two pages; one join had lost a space ("itmakes").
- **`CustomCodeBuildScripts/wiki_sync.py` 1.0.0** (new): `check` (read-only) and `update` (rewrites `wiki/`, commits
  nothing). It takes upstream's latest wiki and puts each paragraph and list item on one line, and makes each page
  link name its file. Code blocks, tables, headings and images are copied as they are, and it refuses to write if a
  page's words would change.
- **`CustomCodeBuildScripts/upstream-check.sh` 1.0.0** (new): the regular check, read-only, about 2 seconds:
  - **code:** upstream's `main` in our history, its newest release, the remote fetch-only;
  - **wiki:** `wiki_sync.py check`;
  - **items:** upstream's issues and pull requests against `upstream-tracking.md`, new ones and closed ones.
- **`CustomCodeBuildScripts/README.md`** (new).
- **`wiki/`** rewritten by `wiki_sync.py update` from upstream's `be03b39`: all 15 pages (Chris's two hand edits
  included, now done the same way as the rest); 44 page links now name their files; the 9 pictures unchanged.
- **Docs:**
  - `upstream-merge-and-review.md` sec. 3 item 6: the wiki, its two fixes, the commands, and never by hand. Its
    sec. 1 step 3 runs `upstream-check.sh`.
  - `session-start-and-checkpoint.md` sec. 1 step 5: the check every session, and what to do about each WARN.
  - `upstream-tracking.md` sec. 1: the check, and "Last checked".
  - `style-guide.md`: sec. 6; sec. 10 question 1 decided; question 5 (new: upstream's README, edited by hand);
    sec. 1 item 3, sec. 5.1 and sec. 8.2.
  - `README.md`: the index and the layout.
- **Tests:**
  - Both scripts: `bash -n` and `py_compile`, 87-character rule lines, ASCII only; `--help`, `--version`, and a bad
    option refused with exit 2.
  - `wiki_sync.py check --from` an upstream clone: 15 pages differ (WARN, exit 1).
  - **GitHub's own renderer** (`POST /markdown`, mode `markdown`) drew every one of the 15 pages the same as upstream's
    and as fixed, once line breaks are read as spaces and the links' `.md` is set aside.
  - After `update`: `check` PASS, exit 0.
  - `upstream-check.sh`: PASS 3, WARN 1 (no `upstream` remote yet: waiting on Chris), FAIL 0; `IshiakiZ/ksp-ai-bridge#1`
    found in the ledger.
- **Not changed:** any upstream file. `README.md` shows as modified: those are Chris's own edits (style-guide sec. 10,
  question 5). `LICENSE.md` (untracked, empty) is not ours either.

---

## 2026-12-01 -- CustomCodeDoc: the fork's style guides and document standards

**Status:** `COMMITTED` (`174bb2d`). **Model:** Claude Opus 5.5 (`claude-opus-5-5`); Extra high
effort (from Chris's screenshot).

- **Chris:** review the README and the wiki to learn how the mod works inside KSP; follow the methodology of
  Chris's other projects for interactions, programming and style; create this project's own style guides
  and document standards in `CustomCodeDoc/`. "The goal is to update only as needed, follow the upstream code, and
  also participate in identifying and helping out to make it better."
- **Read:** upstream's README, all 15 wiki pages, the source layout and samples of each language, the build scripts,
  the git history (eight release commits, `b2d2010` to `1e730cd`); the methodology documents of
  Chris's other projects (their index, style guides, session start and resume, upstream merge and tracking, change
  set register and CHANGELOG).
- **Found:**
  - Our `main` is upstream's `main`, `v0.11.0` (`1e730cd`); upstream's tags `v0.7.0` to `v0.11.0` are not fetched
    here, and there is no `upstream` remote yet.
  - `wiki/` (untracked) is identical to upstream's wiki at `be03b39` (2026-11-11), checked against a clone in the
    session's scratch folder.
  - Upstream has one pull request, from an outside contributor (`IshiakiZ/ksp-ai-bridge#1`, open), and no issues.
  - KSP 1.12.5 (build 03190) with both expansions and no other mods, the setup upstream builds and tests on; the
    bridge is not installed in the game yet.
  - `./build.sh check`: `ok: compiles`, with the .NET SDK 11.0.100.
- **`CustomCodeDoc/`** (all new):
  - `README.md`: the index, where the code lives, the conventions.
  - `style-guide.md`: this project's guide; sec. 0 lists where it differs from the generic guide and why.
  - `style-guide-development.md`: the generic guide, copied unchanged but for this project's column in the placeholder
    table.
  - `session-start-and-checkpoint.md`, `session-resume.md`: starting and resuming work.
  - `upstream-merge-and-review.md`: taking an upstream release.
  - `upstream-tracking.md`: the ledger of upstream items and our findings; F01 (a wiki table gap) and
    `IshiakiZ/ksp-ai-bridge#1` to watch.
  - `change-sets/README.md`: the register, empty.
  - `CHANGELOG.md`: this file.
- **Not changed:** any upstream file; `.git/config`; the game folder.
- **Tests:** none needed for documents. `./build.sh check` was run to confirm the build commands the documents name.
- **Amended (2026-12-01, about 8:50 PM PST), on two questions from Chris:**
  - "Did you update the style guide for the Python code header and C header so that we are following the same rules
    for anything that we create?" It had not: Python was covered only by the generic `#` rule, and C# not at all.
    `style-guide.md` sec. 8 ("Files we create") now gives every file we create a header and footer: the `#` form for
    bash, Python, PowerShell and config, the same header in `//` for C#, a template for each, and the files that get
    none (JSON, upstream's files, a file going upstream). Tried in the session's scratch folder: the bash template
    ran, the Python one imported with its docstring intact, and the C# one compiled with `tools/build/common.sh`'s
    settings. The rule lines are 87 characters with `#` and 88 with `//`.
  - "Why do we create a wiki clone compared to putting the wiki inside of the source code area here to match?" The
    clone saves no step: upstream's wiki is its own repository either way. The recommendation is now to commit `wiki/`
    as an unedited copy, refreshed by one command that leaves upstream's changes uncommitted
    (`upstream-merge-and-review.md` sec. 3 item 6; a dry run showed the content already matches `be03b39`).
    `session-start-and-checkpoint.md` and `session-resume.md` follow.
