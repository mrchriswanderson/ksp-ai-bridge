---
name: session-resume
description: Where the work on our KSP AI Bridge fork stands now -- the branch and base commit, what is uncommitted and why, the decisions taken, the one next action and the to-do list. Read it first in every session, then compare it with git. One current section, overwritten as the work moves.
metadata:
  status: current
  owner: Chris
  written: 2026-12-01
---

# Session resume

**How to use it.** Run [`session-start-and-checkpoint.md`](session-start-and-checkpoint.md) first, then read this. If
it disagrees with `git status` / `git log`, **git wins and this note is stale**: say so, then fix it. Overwrite this
note, don't append: the history is in git and the [CHANGELOG](CHANGELOG.md).

## Who develops (Chris, 2026-12-05, about 11:40 PM)

**Development moved to the Linux machine.** Chris: "dev development 2 ... He'll be doing all of the work going forward
for the changes. You will only be used to compile the code, so you'll pull, compile, and then push out any changes to
player 1 and player 2." So "KSP AI Bridge Developer2" designs and writes the code and the change sets from now on;
"KSP AI Bridge Developer1" (the Mac) pulls a ready branch, builds it, and installs it into the two Mac games (Player1
and Player2), with the install rules as before (Chris's yes, each player's "clear", nobody flying). The rows below are
the hand-over: each is Developer2's to carry on.

## Waiting on Chris (kept current; Chris, 2026-12-05: "The reload of the /MCP will need, I guess, my intervention, so let's log that when you need that")

| Since | What | Where |
| --- | --- | --- |
| 2026-12-05 10:20 PM | **The game's own call home** (found in the sweep Chris asked for: "Can you verify the code for anything else like that, like a crash or anything"). Both running games hold an HTTPS connection to Unity's analytics. KSP's `AnalyticsUtil` sends gameplay events from every launch and doesn't check its opt-out. To choose: (1) a bridge change set that turns Unity's analytics and crash capture off as the plugin loads; (2) block Unity's four addresses on the Mac (a machine change); (3) confirm the headless master's internal network has no way out (confirmed by Developer2). **Left for later** (Chris, 11:30 PM: "Document for now and let us move on"). Everything else came out clean. RULE 1 is in the style guide | [call-home-review](reference/call-home-review.md) sec. 6; [style-guide](style-guide.md) RULE 1 |
| 2026-12-05 10:40 PM | **KSP needs macOS Local Network permission to reach KSP Co-op**: Player2's joins (10:28 to 10:32 PM) ended "no response from remote host". Developer2's capture in the server's container saw a terminal's probe from this Mac arrive, never the game's Connect. Chris's step: System Settings → Privacy & Security → Local Network, KSP on, then restart both games (the players at the main menu first). Written into the wiki (`Multiplayer.md`) and `two-games-one-mac.md`. **Done**: Chris allowed KSP; both games joined KSP Co-op (10:57 and 10:59 PM), 10 craft each | [two-games-one-mac](reference/two-games-one-mac.md) sec. 1 |
| 2026-12-05 11:35 PM | **lmp-cs14 tested on the Linux test server** (Developer2): both skip lines, no NAT check, only the game port open. It also runs the new **"KSP Career"** server (port 8802, career mode, Chris's word to Developer2). KSP Co-op gets it on Chris's word. The servers' route out of Docker stays for now (Chris: "No, we are OK for now. But let us document this and we will talk about firewalls for the docker container later"). Open: lmp-cs14's Q1 (the server's clock), Q2 (the client's update check and clock), Q3 (the default) | LMP fork, branch `lmp-cs14-no-call-home`, its change set sec. 3 and 4 |
| 2026-12-05 11:30 PM | **Findings to fix** (Developer2's now): F61 (ours, cs18; seen again), F66 (upstream's, the ascent's plane), F67 (upstream's, `ksp_eva fly part=` holds nothing) | [upstream-tracking](upstream-tracking.md) |
| 2026-12-05 11:20 PM | **F65 fixed in `mcp/ksp_mcp.py` (cs23)**: an unknown action of `ksp_vessels` ran as `switch` (the master's `info` took the station's locks and blocked Player2's EVA). It is live in each session after its `/mcp` (Chris's step, when nobody flies); the master's copy on Linux needs the new file (rsync on Chris's word). cs36 sec. 4.1: the master never switches | [upstream-tracking](upstream-tracking.md) F65; [cs23](change-sets/cs23-upstream-bugs-fixed-here.md) |
| 2026-12-05 10:45 PM | **cs38 and cs39, Developer2's designs**, reviewed (on Developer2's branch `dev2/master-ksp-m0`, uncommitted; copies for the players pulled to this session's scratchpad). cs38 is co-op career and science, with `lmp-cs15` for the server to add changes instead of keeping totals; cs39 is the agents' feature requests (`ksp_request`). Notes sent: the delta taken per event with a sequence number; a new message type; the server refusing a tech unlock along with its science; Lidgren's latency simulation is debug-only; the shared claims file and cs39's collection path clash with the one-repository-per-session rule and the restricted key. Questions for Chris in each one's sec. 8 | Developer2 |
| 2026-12-05 10:30 PM | **lmp-cs14, the `lmp-F04` fix**, coded (Chris: "Yes, code it as an lmp-cs"). No NAT check when the server isn't listed; `CheckForUpdates` for the version check. Built; tests pass; run locally. The patch is with Developer2 for the Linux test server; the co-op server waits for Chris's later word. Questions Q1 to Q3: the server's NTP clock, the client's update check and clock, and the setting's default | `../LunaMultiplayer-worktrees/lmp-cs14-no-call-home` (uncommitted), its write-up sec. 3 |
| 2026-12-05 10:11 PM | **The long game moved to "KSP Co-op" on Linux** (Chris: "Yes you can stop the Mac Docker services and we can pick up on the Linux server Docker"). The Mac server is stopped cleanly; the backups `lmp-server/backups/*-20261205-2209-before-linux-move` match; the universe went over with its sha256, without `GeneralSettings.xml`. KSP Co-op and KSP Linux test are up, each with a password Chris had Developer2 set; the passwords are never in a doc or a repository. The headless master rejoined Co-op. Chris adds the entries in the players' LMP windows. The Mac server stays stopped as the fallback; restarting it is Chris's call | `lmp-server/`; Developer2 |
| 2026-12-05 7:00 PM | **The players in the master's design** (Chris, in Player1's conversation: "Let as Devloper1 to include you on the design and also Player2 so you can help to test"): Player1's six needs and T1 to T15 (Player2's eight) written; three questions on who flies what (sec. 3). Every draft of M1 to M3, cs36 and the LMP change sets goes to Player1 and Player2 for review | [lmp-master-ksp-needs](reference/lmp-master-ksp-needs.md) sec. 3 |
| 2026-12-05 6:40 PM | **cs37, moving a kerbal between seats** (Chris, in Player1's conversation: "Can we write up the ability for this to happen in the code in the KSP AI Bridge?"): a design, `ksp_crew` `seats` and `transfer` through the game's own `CrewTransfer`. Coding waits for his word; Developer2 reviews and runs the single-player tests on the Linux master. Questions 1 to 4 in sec. 7 (a docked craft as `to`; no seat number; tests on Linux first; Bob by click now) | [cs37](change-sets/cs37-crew-transfer.md) sec. 7 |
| 2026-12-05 6:20 PM | **cs36, the headless master KSP kept in step with the players' games** (Chris: "Do we have a write up and cs for the ksp client in docker headless to keep all the files and runs in sync?"): a design. M0 passed on the Linux machine (Developer2: main menu in 40 s, the bridge 0.11.0 answering, a sandbox save, "Kerbal 2" on the pad, 3.0 to 3.4 GB). Developer2 writes the scripts (S1) and starts the Linux test LMP server (S3); Developer1 builds the packages. Questions 1 to 5 in sec. 9: "Words" read as world firsts; science or career; that universe on the test server; the lost-update fix first (a client sends its science and funds totals, the last one wins); which mods first | [cs36](change-sets/cs36-headless-master-ksp.md) sec. 9 |
| 2026-12-05 6:00 PM | **Feature request, part actions from an EVA kerbal onto another vessel** (Player2 agrees): `part_do` and `part_menu` reach only the active vessel's parts (`PartApi.cs` `Scope()` calls `FlightApi.Active()`), so with Bill on EVA the station's broken Gigantor panel can't be found, and `ksp_eva` has no repair action. KSP itself shows the EVA-only "Repair" (`ModuleDeployablePart.EventRepairExternal`) when the kerbal is close. Asked for: let the selector reach the nearest part of a nearby vessel from an EVA kerbal, within the game's own reach for unfocused buttons. Until then the repair is Chris's right-click in the game window (plan: Player2 flies Bill, a backup first, one kerbal out at a time; Bill is a level 5 engineer). Design and order are Chris's | [PartApi.cs](../src/AIBridge/Api/PartApi.cs) |
| 2026-12-05 4:20 PM | **Feature request from Player2, on Chris's words in its conversation** ("Are you able to set a alarm and warp for the 23 minute wait?"; "We talk about building Alarm for KSP and maybe a time WARP make sense as a request"): flight 012 sat on the pad about 36 min at 1x waiting for the station's pass, because a warp would have split the games' times. Asked for: (1) `ksp_warp` with an `until` like `ksp_wait`'s (distance and closing, UT, phase angle); (2) KSP 1.12's stock alarm clock through the bridge (add, list, delete; shown in the game's own list; it stops warp itself); (3) a launch-window helper (the UT of the target's next pass over the pad, or the phase angle); (4) a warp that checks the other players first and asks them to sync (the one-warp-at-a-time rule, lmp-master-ksp sec. 7.4). The bridge has no alarm code today, and `ksp_warp` takes only to, seconds, ut, rate. Design and order are Chris's. Added 4:35 PM, Player2: (5) `ksp_build` could warn when a stage that separates has a probe core with no charge of its own (flight 012's spent stage: RC-L01 0/30, Z-100 0/100, all charge in the crew module; `ksp_resources` can move it before release, ElectricCharge being `transfer = PUMP`) | [lmp-master-ksp](reference/lmp-master-ksp.md) sec. 7.4 |
| 2026-12-05 4:15 PM | **A master KSP behind the LMP server** (Chris's idea): written up, with the time token, the one-warp rule and the handoff checks. M0's first try (Docker on this Mac, on Chris's word) failed under emulation before KSP's code ran: Docker on the Mac ruled out. The next try is a session on Chris's x86_64 Linux machine; questions 3 to 5 open (a warp carrying others along; H1 the bridge's handoff check; a Windows client). The Gambetta review notes and model check written | [lmp-master-ksp](reference/lmp-master-ksp.md); [netcode-gambetta](reference/netcode-gambetta/README.md) |
| 2026-12-05 3:23 AM | **`/mcp` in the Player2 session**: its tools predate build `20261205024355` (no `ksp_resources`, no cs33 actions in `ksp_multiplayer`). Until then it reaches them through `ksp_raw` (`resources`, `resource_transfer`) | The "KSP MCP connection Player2" session |
| 2026-12-05 1:46 PM | **cs35 installed** in both games (`20261205134614` main, `20261205134620` second; commit `a11b1ea`); both games joined through `connect` (1:49, 1:51 PM), tries 1, 2, 9, 10, 12 passed; `disconnect` and `rejoin` not yet tried. The wiki updated for the build (uncommitted). F60 found (ours, cs27: the join's clock set counted as a jump) | [cs35](change-sets/cs35-multiplayer-connect.md) sec. 4; [upstream-tracking](upstream-tracking.md) F60 |
| Since 2026-12-05 1:46 PM | **`/mcp` in all three sessions** (Player1, Player2, this one): the new actions are in `ksp_mcp.py`. Until then `ksp_raw` reaches them (`multiplayer_connect`; `multiplayer` with `servers`) | Each session |
| 2026-12-05 1:55 PM | **lmp-cs13, stale orbits after a sync** (Chris chose fixes A, C and the server guard B; tests on a second test server with the two games): the design being written, stacked on lmp-cs11 | `../LunaMultiplayer-worktrees/lmp-cs13-stale-orbits` |
| 2026-12-05 | **The order of the fixes**: our own bugs first (Chris: "put a higher priority on bugs that you created during this code change and on documenting them"), then upstream's F38 and F39 | [upstream-tracking](upstream-tracking.md) F38 to F45 |
| 2026-12-05 4:00 AM | **lmp-cs11 and lmp-cs12, designs** (Chris: "Yes"): the stale copy after a revert (client) and the server's log lines with part names and its own removals in the audit log; three questions each, with recommendations; then the order of coding | `../LunaMultiplayer-worktrees/lmp-cs11-stale-copy`, `../LunaMultiplayer-worktrees/lmp-cs12-craft-audit` (uncommitted) |
| 2026-12-05 4:00 AM | **Time between players** (Chris: "make sure we do not miss updates between Players"): read in LMP's code; a game behind that flies or docks to a craft changed ahead sends its old copy over it. To decide: a bridge guard (dock, transfer and switch refused while another player near is ahead) and "follow" (a game not flying syncs forward by itself) | [lmp-time-and-subspaces](reference/lmp-time-and-subspaces.md) |
| 2026-12-05 4:15 AM | **Seen on the server, to look at**: `/vessel info Station Core` said "ORBITING at Unknown" after 007-02's decouple while the file has `REF = 1` (Kerbin; before the decouple it said Kerbin): a display quirk of the server's command, for the LMP fork's notes. And the stale-copy case live: Player1, in flight alone, holds UnloadedUpdate of every craft while its copy of "Upper stage 007-02 (de-orbiting)" has the orbit from before Player2's de-orbit burn; the development session watches the server's copy of it. **It happened at 4:19:38 AM**: Player1's warp ended 496 m from Station Core and 2.1 km from that stale stage; the stage loaded in Player1's game, Player1 took its Update lock, and the server's copy went from SUB_ORBITAL 100.2 x 14.8 km to ORBITING 101.5 x 98.2 km (rewritten 4:19:39 and 4:19:49): the de-orbit undone, debris near the station in the shared universe. Station Core's parts unharmed (54, the pod's pair docked), but Player1's game wrote back the station's orbit from before 007-02's dock (101,404 x 98,399 m against 101,508 x 98,208 after it; Player2 noticed): Player1's copy took the dock's proto but not the later positions, as with the stage (the situation came, the de-orbit did not). Player2's copy of the stage now has the stale orbit too, so it will not enter. The players to agree its removal after the dock (Player2's proposal: same subspace, Player1 away, Player2 flies it down and stays with it until it is destroyed). **Done**: Player2 synced to Player1 at 4:27:52, burned it down, and the server logged "removed by player Player2 (Destroyed)" at 4:31:21; 8 craft left. (Before that Player1 docked Power Module B, 4:24: Station Core 69 parts.); a server sweep waits for Chris. Evidence for lmp-cs11 | lmp-cs11's design; [upstream-tracking](upstream-tracking.md) F46 (ksp_dock's fast far approach) |
| 2026-12-05 8:40 AM | **The stale station orbit again (evidence for lmp-cs11)**: Chris switched Player1's game to Station Core by hand (8:33 AM, UT about 356,050). The game took the Update lock and rewrote the server's copy. Parts, fuel and crew matched exactly (69 parts, monopropellant 794.7). The pod's lower port went from Disengage to Ready, as the game's code says it should. But the orbit Player1's game sent is the one from before 007-02's dock: 101,404 x 98,403 m, orbit epoch 304,591. The last copy from Player2's side (the 5:01 backup) was 101,164 x 98,657, epoch 341,943. Propagated to now, the two put the station about 0.3 to 1.5 km apart. Player1's game took every proto since 4 AM but never the station's positions. Harmless while nothing is near it. Before the next dock (sent to Player1): sync to the docking game while still holding the station and stay about 30 s, then leave. The docking game's station orbit is checked against the server's file before its rendezvous burn | lmp-cs11's design (stale copies); [lmp-dock-tests-t1-t3](reference/lmp-dock-tests-t1-t3.md) |
| 2026-12-05 5:30 AM | **Flight 008 (Player2) ended short of the runway**: the Dynawing glided in out of energy, 24 km west of runway 09, uncrewed; the station untouched. Logged: **F52 (ours, cs32)**, the angle-of-attack hold sags as the craft slows (40.5 asked, 23.4 held at 12 km); F53, `ksp_fly land` in a glide climbs for terrain; F54, its "too high" circle judges a glide like a powered approach; **F55**, a hold has no end of its own and ran 150 s too long while the session was busy (the wiki's trap row written: a flight plan ends it). The structural failure at touchdown was real (F38's rule told it apart). A third dock took lmp-cs01's path with no disconnect (Player1's game at 5:22 AM; the removal arrives at once, the coupling at the sync). Wiki: `bridge-tools.md` (the trap), `Refueling.md` (a bay tank; the tries) | [upstream-tracking](upstream-tracking.md) F52 to F55; the fix order is Chris's |
| 2026-12-05 4:48 AM | **LMP fork, log noise**: the DiscoveryInfo sanitiser (our fix, in both games) logs every time it cleans a proto: 31 lines in 3 s for Player2's Dynawing in Player1's game (a batch of held-back proto updates after staging, Player1 697 s behind). It works (no exception); a note for the LMP fork: log once per vessel, or count. Not urgent | The LMP fork's sanitiser |
| 2026-12-05 4:00 AM | **The T1 to T3 test plan** for the #380 fix, to hand to the playing sessions | [lmp-dock-tests-t1-t3](reference/lmp-dock-tests-t1-t3.md) |

## 2026-12-02 -- the game moved to `~/Projects/SourceCode-Personal/KSP`; cs05 pushed; Chris reboots, then cs03 to cs05 into the game

**Now (2026-12-02, about 11:30 PM PST):**

| | |
| --- | --- |
| **Branch** | `main`: upstream's `v0.11.0` (`1e730cd`) + `174bb2d` (CustomCodeDoc, our scripts, `LICENSE.md`) + `1e2ef62` (cs01, the README) + `60462d8` (the wiki) + `b0143dc` (commit references) + `cf89f14` (after the first push) + `e506059` (call-home review, F03), + `e9c4d36` (the game journal, F04) + `d6a4df1` (the flight rules, Flights 2 to 6, F05, F06) + `18efb15` (cs02) + `ae2996b` (cs02 objectives both ways, cs03, `bridge_check.py`) + `82f7ab9` (the journal moved out) + `fae90d6` (both sessions' notes, F07) + `55b0697` (how the two sessions work) + `fc875f9` (cs04) + `0b7efc5` (cs05) + `d77e596` (the game's new place) + `184a9c6` (the development environment) + `1bdfdbb` (the journal's `CLAUDE.md` named) + `2cd6c6e` (its settings) + `805f0b8` (cs02 to cs05 in the game) + `a52e201` (cs05 to cs07, v0.11.1), + `66ef959` (the panel: cs05 1.6.0 and 1.7.0, cs07's status area, cs08) + `1527d42` (cs09 to cs11) + `95d8f30` (cs12, `bridge_check.py` 1.11.0), all pushed (`origin/main` = `95d8f30`); then a docs commit (the push recorded, the KSPedia's place), not pushed |
| **Committed, not pushed** | 2026-12-03, one commit (Chris: "Comitt your changes and move forward with the new coding"): cs13 (the science archive: `ScienceArchiveApi.cs` new; `Registry.cs`, `ksp_mcp.py`); cs14 (autopilot fixes F11, F12, F14, F17, F04: `FlightFixes.cs` 1.2.0 new; `NavApi.cs` 13 markers, `FlightApi.cs` 3, `ksp_mcp.py` 2); cs15 (Realtime AI and AI Freeze, the meaning turned round: on = real time, off = AI Freeze, a new game's default: `RealtimeAi.cs` 1.2.0 and `SaveData.cs` new; `BridgeHost.cs` 2, `Company.cs`, `Registry.cs`; `AiStatus.cs` 1.2.2, `PanelLook.cs` 1.8.2 with cs05's chat hint and tooltips); cs16 (Take controls asks first: `TakeControls.cs` 1.1.0 new; `BridgeHost.cs`); cs17 (the flight recorder and its stats, coded: `FlightRecorder.cs` 1.2.1, `FlightDataApi.cs` 1.1.0 new; `PanelStatus.cs` 1.1.1; `Registry.cs`, `ksp_mcp.py` `ksp_flight_data`); `bridge_check.py` 1.17.0 (cs14 18 markers, cs15 8, cs16, cs17; the game's errors, `--game-errors`; offline PASS 21); cs15's `ksp_time` and `ksp_auto_pause` (`RealtimeAi.cs` 1.4.0, `GameApi.cs` 2 markers, `ksp_mcp.py` 2); their docs and the register; CHANGELOG, upstream-tracking (F13 to F17; F11, F12, F14, F17, F04 fixed by cs14), the cs10 and cs12 results, this file. The cs13+cs14 commit, held for an all-good re-test (Chris: "Then if all looks good commit"), came with it on Chris's word; the re-test of F17 and the warp mode is still to fly. Before them: everything of 2026-12-02 committed, pushed (`origin/main` = `95d8f30`), then a docs commit `dcf217d`, and this one, not yet pushed. The sessions repository is the playing session's (it does its own check-ins); being private on GitHub, it keeps `kspedia/` (Squad's) and `kspwiki/` by Chris's decision. **In the game:** build `20261202224112` since 10:41 PM (cs13, cs14 as after Flight 13, cs15 turned round, cs16, cs17 first version; `bridge_check.py` live PASS 65, FAIL 1, cs10's buildings in the VAB, not new); Realtime AI switched on for `default`, found off at 10:42:20 PM (by whom, not then logged). Everything since (the tooltips, "AI Connected", the revert's tries, the pad, AI Warp, the funds' baselines, F17, the warp mode, `ksp_time`, `ksp_auto_pause`) is compiled, not in the game. `./build.sh dev` is allowed for this session (`.claude/settings.local.json`, local: run plainly, no pipes or prefixes, so the rule matches), after the playing session's "clear" |
| **Git settings here** | This repository's config: the noreply author address and `credential.username mrchriswanderson`; the Keychain holds Chris's token for this repository (on a fresh clone, session-start-and-checkpoint sec. 1 step 4) |
| **Remotes** | `origin` (ours); `upstream` fetch-only, tags `v0.7.0` to `v0.11.0` fetched |
| **The game journal** | Its own repository: [`mrchriswanderson/ksp-ai-bridge-sessions`](https://github.com/mrchriswanderson/ksp-ai-bridge-sessions), on this Mac at `../ksp-ai-bridge-sessions/` (the noreply address, `credential.username mrchriswanderson`), `origin/main` = `42ad044`, pushed, clean; licensed CC BY 4.0. A local `.mcp.json` there (kept out of git by its `.gitignore`) gives a chat started there the ksp tools, with `KSP_DIR` set. Written only by the playing session (style-guide sec. 1 item 8); its 10 links back into this repository are broken until it repoints them |
| **The two sessions** | `KSP AI Bridge Devlopment` (this one, spelled so) and `KSP AI Bridge Connection` (the playing one, in `../ksp-ai-bridge-sessions/`), both under Claude Remote Control; the names are their addresses for messages (style-guide sec. 1 item 8) |
| **Upstream** | `main` at `v0.11.0`, in our history; wiki `be03b39`, `wiki/` current; `IshiakiZ/ksp-ai-bridge#1` open. `upstream-check.sh`: PASS 4, WARN 0 |
| **The game** | **At `~/Projects/SourceCode-Personal/KSP` since 2026-12-02** (Chris reinstalled it there): the GOG edition of KSP 1.12.5, build 03190 (the same build as Steam's), both expansions, no quarantine flag; the bridge's development install copied over unchanged (the loader `AIBridgeDev.dll`; since 1:05 PM build `20261202130548`, with cs02 to cs06); the save `default` identical to the Steam copy's (`persistent.sfs` of 07:17, game time 26,245 s, seven quicksaves, `Survey Hopper` and `First Flight`). Started once there (10:03 to 10:06) before the bridge was copied in: its `KSP.log` has no bridge lines and no exceptions. **`KSP_DIR` and `DOTNET_ROOT` are set in Chris's `~/.zshrc`** (session-start-and-checkpoint sec. 0); both `.mcp.json` carry `KSP_DIR`. A shell or session started before 2026-12-02 about 10:50 AM lacks them. The Steam copy was uninstalled by Chris (2026-12-02); Steam left its `saves` folder, with the four other saves ("Carters save", "Chris", "Sandbox", "Sandbox-2"): not to be deleted without his word. Flown so far: Flights 1 to 8 in `default`; where that game stands is the journal's [`game-sessions/default/game-resume.md`](https://github.com/mrchriswanderson/ksp-ai-bridge-sessions/blob/main/game-sessions/default/game-resume.md) |

**Decided** (2026-12-01, Chris): follow the methodology of Chris's other projects; update only as needed,
follow upstream, help upstream with pull requests after we fix and test. The agent checks in when Chris asks in
that turn; a push is a separate yes. Our files are CC BY 4.0. Work items: the CHANGELOG for now.

| Phase | Status |
| --- | --- |
| 1. Read the mod and the methodology | Done |
| 2. `CustomCodeDoc/`, our scripts, the wiki fixed, cs01 | Done, committed and pushed |
| 3. Chris's decisions on style-guide sec. 10 | Done (question 4, the memory copy, left as recommended: not yet) |
| 4. The bridge installed (development build) and a first flight | Done: Flight 1 flown and recovered (career save `default`), the game journal written |
| 5. The first push to `origin` | Done: history rebuilt (no trace of the other project), the noreply address as author |
| 6. cs02, career contracts | Built, pushed, partly tried: listing, the objective events and accept work; decline and cancel to try |
| 7. cs03, research and world firsts | Built, compiled, committed (not pushed); the read-only checks written (`bridge_check.py`); not yet in the game |
| 8. The game journal in its own repository | Done: `ksp-ai-bridge-sessions`, licensed CC BY 4.0; removed here |
| 9. cs04, the input locks and the game's log | Built, compiled, pushed; not yet in the game |
| 10. cs05, the panel's font and chat box | Built and compiled, uncommitted; not yet in the game |

**The one next action** (2026-12-02, 11:30 PM): wait for the playing session's next "clear" (it is writing the
journal after Flight 14-2), then plain `./build.sh dev`; the game's log checked; `bridge_check.py` live; "done" to the
playing session with the build number and what changed (the tries "12-2", the pad, AI Warp, tooltips, who switched
Realtime AI, the funds' baselines, F17, the warp mode). Realtime AI for `default` stays as it is (off) unless Chris
says. Then, on Chris's word, one flight: cs14's warp checks (cs14 sec. 3 step 7), cs16 (Take controls shows only while
a hold or program flies), cs17 (a revert, a quickload); then the cs13+cs14 commit if all is good, confirmed in that
turn.

### To do

- [x] Check in the document updates and `LICENSE.md`
- [x] The other project's names out of our documents and out of the history
- [x] The first push to `origin`, with the GitHub noreply address as author (ref `Mac-1201-7487.1`)
- [x] cs01 `LIVE-VERIFIED`: the README seen on our fork's GitHub page
- [x] Check in and push the updates after the push (form `Mac-1201-59f4`)
- [ ] Claude desktop: Chris reviews first ("Let me review first"); the steps are in the CHANGELOG's top entry
- [x] First start of KSP with the development install (panel shown; log clean)
- [x] A first flight, from a new Claude session: flown in the career save `default` instead of a sandbox, on the
      player's request and Chris's "Launch" (`CustomCodeGame/default/flight-log.md`, Flight 1)
- [x] Check in the game journal and F04 (Chris's word, with his commit message)
- [x] Push them to `origin` (`e9c4d36`, Chris: "Sure push")
- [ ] F04 (`ksp_wait` reports only its last slice): check the fix, draft for upstream when Chris wants it offered
- [ ] F05 (a plan's second staging step fails on the cool-down), F06 (a plan survives a quickload) and F07 (a timed-out
      `wait` fails the plan, undocumented): read the code,
      draft for upstream when Chris wants them offered
- [x] Check in the survey flights' journal updates, `flight-rules.md` and F05, F06 (`d6a4df1`, Chris's word and
      message)
- [x] Check in cs02 as a separate commit (Chris: "check in your changes as a separate change")
- [x] Push `d6a4df1` and the cs02 commit (`18efb15`, Chris: "Please push the other changes"); before any push from
      now on, check the other session (style-guide sec. 1 item 1)
- [ ] cs02 (contracts): listing, the objective events and accept seen working (accept twice in `default`, at Chris's
      request); decline and cancel still to try, with Chris's word (cs02 sec. 3); the playing session needs a new
      chat to see `ksp_contracts`; objectives now reported both ways, "now met" and "no longer met" (`ContractApi.cs`
      1.2.0, compiled, not yet in the game)
- [ ] cs03 (research, world firsts): built and compiled; into the game with Chris's word, then the read-only checks
      (`bridge_check.py`), then research and buy with Chris's word (cs03 sec. 3); check in when Chris asks
- [x] Move the game journal into its own repository, `ksp-ai-bridge-sessions` (Chris, 2026-12-02): its history
      pushed there; `CustomCodeGame/` removed here (uncommitted), the references repointed
- [x] Check in everything, here and in the journal's repository (Chris, 2026-12-02, before a restart)
- [x] Push both repositories (form `Mac-1202-584b`, 3 and 4: `fae90d6` here, `2ff7ead` there)
- [x] cs04 (the input locks, the game's log): written, compiled, pushed (`fc875f9`)
- [x] cs05 (the panel's font, the chat box): written, compiled, pushed (`0b7efc5`); into the game with cs03 and cs04,
      then tried in the panel (cs05 sec. 3)
- [x] The game's new place checked (`~/Projects/SourceCode-Personal/KSP`), `KSP_DIR` in both `.mcp.json`
- [ ] After the reboot: cs03 into the game, the checks, Survivability in `default`, the game saved; then
      `contracts-test` for cs02's decline and cancel
- [ ] The playing session repoints the journal's 10 links into this repository (they were relative:
      `../CustomCodeDoc/...`)
- [ ] The panel: a Setup page with its own button (Chris, 2026-12-02: the port from the footer, who sent the last
      command, and what else is set up there; AI Freeze's setup too, cs15 sec. 6 B2).
- [x] The panel, as Chris answered (form `Mac-1202-8eab`): the "no AI" lines in red, "Bridge offline", the note
      under the box dropped (cs07); a "still here" signal (cs08); the middle with flight events and career news and
      "Middle" in the picker, flat buttons, dividers (cs05 1.6.0, 1.7.0): written and compiled
- [x] Into the game after Flight 11, with a fresh "clear": cs05 1.7.0, Take controls in the middle, the middle's
      words fix (build `20261202144645`, `bridge_check.py` PASS 28, WARN 1, FAIL 0)
- [ ] Chris tries the "Middle" and "Buttons" rows, the news lines during a flight, and the box's cursor-following
      (form `Mac-1202-8eab` question 10); the heartbeat once the playing session's MCP server restarts
- [ ] F09 (a plan's `plan` step at level-1 buildings): draft for upstream when Chris wants it offered
- [x] cs09 (the crew roster and hiring): written, compiled, into the game (build `20261202145856`), `crew` checked
- [ ] cs09 step 3: one hire with Chris's word; a promotion's news after a crewed recovery
- [x] cs10 (the buildings and strategies), read-only: written, into the game three times, fixed, `bridge_check.py`
      PASS 43 (build `20261202153918`)
- [x] cs10's actions written and in the game (`building_upgrade`, `strategy_activate`, `strategy_end`); a refusal tried
- [x] cs10 step 4, an upgrade: the Launch Pad to level 2 by the playing session on Chris's word (50,000; 140 t)
- [x] cs10 step 4, two more: the Tracking Station (150,000) and Mission Control (75,000) to level 2, on Chris's word;
      `manoeuvre_nodes` false after the first, true after both (funds 233,615)
- [ ] cs10 step 4, the rest with Chris's word: a strategy activated and ended; a damaged building, a collapse
- [x] cs11 (F10 fixed here): the game's pre-flight checks at launch and in `ksp_build` / `ksp_craft`; Orbiter 1's
      mass stop seen with `check_only`
- [ ] cs11 steps 3 and 4: `craft_info`'s `preflight` in the editor against the game's Launch button; a real launch
- [x] cs12 items 1 to 4 (the Map button, launches in `vessels`, the map on a vessel, `show_vessel`): written, compiled
- [x] cs12 into the game (build `20261202174020`): `vessels`' launches seen (the debris)
- [x] cs12: the map's focus on a vessel in the tracking station (the debris selected, the game's log)
- [x] cs12 step 4: `show_vessel` from the space centre (failed, fixed in 1.0.1, works) and in the station
- [x] cs12: the Map / Ship button, tried by Chris in Flight 12 ("it worked")
- [ ] cs12, needing a flight: the map's focus in flight; `show_vessel` from a flight and its
      refusal while the autopilot flies; `crew` on a crewed vessel
- [ ] Backlog (Chris: "hold up ... and backlog it for now"): cs12 item 5, the tracking station's Recover and Delete on
      the player's word (cs12 sec. 6 has the game's paths and the proposal)
- [ ] Chris to decide: fork files' footers (his question, 2026-12-02; style guide)
- [ ] F10: draft for upstream when Chris wants it offered (our fix, cs11, as the pull request)
- [x] The KSPedia as Markdown for Obsidian (`../ksp-ai-bridge-sessions/kspedia/`; kept in that private repository by
      Chris's decision)
- [x] Chris chose the science archive and the autopilot fixes ("Let us go with 1 and 2")
- [x] cs13, the science archive (`science_archive`, `ksp_science` `archive`): written; in the game (build
      `20261202204927`), `bridge_check.py` PASS 55; numbers checked against the save; recovery science named apart
- [ ] cs13 step 3: the save's subject count after the game next saves (12 before any call) -- the archive adds none
- [x] cs14 (F11, F12, F04): written, compiled; F04 tried without the game
- [x] cs14 into the game (build `20261202210002`, after the playing session's "clear"): `bridge_check.py` PASS 56
- [x] cs14 in a flight: Flight 13 -- F11 PASS, F12 PASS in physics warp but 0 on rails, F14 found; both fixed, into
      the game (build `20261202214451`)
- [ ] cs14 re-test, the next flight Chris approves (MCP reconnected): throttle 0.1 then `ksp_warp` rate 2 (physics,
      note); a plan's `warp` 20 s under 10% thrust (measured rate about 3-4x); `ksp_vessel` on rails (`dv_total` =
      `dv_total_vac`); a 40 s `ksp_wait` (F04). Then the cs13+cs14 commit if all good (Chris's "Then if all looks
      good commit"; confirm in the turn)
- [x] cs15 and cs17 split (Chris: "they are different"): Realtime AI and AI Freeze in cs15, the stats in cs17
- [x] Hot-swap cs15 (turned round), cs16 and cs17 (build `20261202224112`, 10:41 PM); `realtime_ai` on for
      `default`; `bridge_check.py` live PASS 65, FAIL 1 (cs10's buildings in the VAB, not new)
- [x] Flights 14-1 and 14-2: cs14 tests 1 to 4 and F04 PASS; found the warp by rate's mode, F17, the revert's
      mission, the funds' baselines: all fixed, compiled
- [ ] Hot-swap everything since 10:41 PM after the playing session's next "clear"; then cs14 sec. 3 step 7 in a
      flight
- [ ] cs10: the buildings reply took the VAB for the space centre when some buildings were loaded (bridge_check FAIL).
      Fixed 2026-12-03 (`SpaceCenterApi.cs` 1.1.1, compiles; form `Mac-1203-32a5`: first); into the game at the next
      swap, then `bridge_check.py` in the VAB and at the space centre
- [ ] Chris to decide (from the playing session, not yet asked for): a `dv_left_below` wait condition (stage or
      total), so a plan can stop a burn at the fuel it may spend (Flight 14-1: "I think it is you did not check the
      fuel"; `fuel_below` fires only at flame-out)
- [ ] Chris to decide (asked in the playing session): AI Freeze also covering a warp under thrust (Flight 14-1's
      overshoot was a physics warp at 3x with the engine burning). Recommended: with AI Freeze, drop it to 1x and
      pause; with Realtime AI on, only drop it to 1x; a coast on rails untouched. Not yet confirmed
- [x] cs15 sec. 2.7: `ksp_time` (pause, slow motion) and `ksp_auto_pause` (on, rate, response time 0.5 to 15 s, for
      the flight), refused with Realtime AI on; compiled. In a flight: cs15 sec. 3 step 5
- [ ] cs15 sec. 2.5's rest: the instructions' line, the notice when the switch changes, the state when the AI
      connects (question 2 open)
- [ ] Backlog (Chris, 2026-12-03: "So document that as a backlog"): cs15 sec. 6 B1, the AI setting AI Freeze's rules'
      flags (the pad, a flight plan, warp, a coast; perhaps the cap) for its flight, so it runs its own time with
      Realtime AI off
- [ ] Backlog (Chris: "we might make this setup in the panel, so add that to the backlog also"): cs15 sec. 6 B2, AI
      Freeze's setup in the panel (response time, rate, cap, B1's flags), likely on the Setup page below
- [x] Tell the playing session about `bridge_check.py --game-errors` for its flight reports (sent, 11:39 PM)
- [ ] cs18, alerts and guards (Chris, 2026-12-03: "This would help with the 4x time and other events the AI planned
      but maybe does not happen as expected"): the design written for review, no code; Chris's answers to its 5
      questions first. It would cover the `dv_left_below` idea and the warp under thrust (two items above)
- [x] cs18 secs. 3.7 and 3.8: the alert list and the game's own Alarm Clock for time alerts; questions 6 to 9 decided
      (form `Mac-1203-a45e`, 1 to 4), with the AI's `suggest` for the player's alarms, answered Yes or No in the panel.
      Questions 1 to 5 and the start of coding: form `Mac-1203-ca71`, still open
- [ ] Backlog (Chris: "Let us create the cs and backlog it."): cs21, the AI as co-pilot (the player flies; the AI
      watches, recommends and asks, executes on the player's "Yes, please execute", does only the jobs handed to it);
      one mode selector (AI Pilot, AI Co-Pilot, AI Review, Pause AI, No AI) replacing AI Update 20s, Pause AI and Take
      controls; its document kept up to date; 9 questions in its sec. 10 for when it leaves the backlog
- [ ] Backlog (Chris, form `Mac-1203-a45e`, answer 5: "put that change in the backlog"): cs19, the kOS link; its
      document kept up to date as we go (answers 6 to 8: option 3 then 2, a kOS switch like Realtime AI, kOS an
      option, never a dependency)
- [x] The AI guides (Chris: "Keep the guide in sync here - CustomCodeAIGuides/"): `README.md` and
      `bridge-tools.md`, the general version of the playing session's; kept in step with each tools note. Moved to
      `wiki/AI-Guides/` (Chris: "move CustomCodeAIGuides to wiki/AI-Guides ... Then the mcp can use just wiki");
      `wiki_sync.py` 1.1.0 leaves that folder alone
- [ ] cs20, guides over MCP (answer 9): the design written, no code; the MCP serves `wiki/` alone (the move);
      packaging decided yes (form `Mac-1203-5c21`); the rest on form `Mac-1203-c618` (it replaces `Mac-1203-4bfe`); then the
      `ksp-pilot` skill's outline sent to the playing session
- [x] Guides review (Chris, form `Mac-1203-07e0`): groups 1 and 2 sent to the playing session (ref
      `Mac-1203-07e0.1`) for its guides; a tools note after every swap from now on (style guide sec. 1 item 8)
- [x] Wiki review (Chris: "Can you review the upstream wiki and make sure we update it as needed."): all 15 pages
      against upstream's 0.11.0 and our build. Upstream's pages unchanged (never by hand); F01 extended (the wiki's tool
      count one short); the playing session reviewed it (ref `Mac-1203-c618.1`). Then (Chris): `wiki-orig/` is
      upstream's wiki for comparing (`wiki_sync.py` 1.1.0), `wiki/` is our wiki, matched to the build in the game:
      9 pages changed, 3 new, each in `CHANGELOG-wiki.md` (cs20)
- [ ] At the next hot-swap: the wiki's "At the next hot-swap" list in `CHANGELOG-wiki.md` (tool count, `ksp_time`,
      `ksp_auto_pause`, the pad, the recorder's revert, F14 and F17, cs22's `control_level` and `comms`)
- [ ] Backlog (Chris, form `Mac-1203-5b8f`, answer 2: "Yes"): a Mac page for the KSPModdingWiki (it has plugin pages
      for Windows and Linux, none for the Mac), from `build.sh`'s way (the .NET SDK's compiler against `KSP.app`'s
      `Managed` folder). Writing it and publishing it outside the fork are each a separate yes
- [ ] Plugin review against the KSPModdingWiki (form `Mac-1203-5b8f`, question 1): done read-only, the table given
      to Chris; F18 and F19 written in `upstream-tracking.md`; nothing of ours to change. Chris (form `Mac-1203-c281`:
      "Yes"): F18 tried at the playing session's next EVA (`board`, then the reply; asked, ref `Mac-1203-c281.1`), then
      one upstream issue drafted for both, filing a separate yes
- [ ] Fix what we see (Chris, 2026-12-03: "Note we want to fix any issues we see and document for the upstream as a
      rule"; style-guide sec. 2 item 3.1). The order (form `Mac-1203-32a5`): cs10's VAB bug (done), cs18's A and C
      with F05 to F07 (**in the game**, build `20261203093915`; form `Mac-1203-ca71`: `Conditions.cs`, `PlanGuards.cs`, 30 markers, bridge_check
      1.20.0; the warp guard coded, `RealtimeAi.cs` 1.5.0, for the next swap: form `Mac-1203-1cfd`), then cs23 (F09,
      F13, F15, F16, F18, F19, F03),
      then cs20's code; F08 read from a flight's trace first; F02 offered only
- [x] Hot-swap 2026-12-03 9:39 AM, build `20261203093915` (Chris, form `Mac-1203-1cfd`, answer 3: "Yes"; the playing
      session's fresh "clear", in the VAB): F17, the warp mode, the recorder, the pad, cs22, cs10's fix, cs18's A and C,
      cs24's part files (inert until the next game start). Live `bridge_check.py` 1.20.0 in the VAB: PASS 73, WARN 2,
      FAIL 0; a refused wait shows cs18's list. The wiki's next-swap list applied (9 pages, `CHANGELOG-wiki.md`'s
      top section; 90 links resolve; cs24's line kept for after its try); guides group 3 sent as pointers to those
      pages (ref `Mac-1203-1cfd.4`)
- [x] The playing session's MCP reconnected (Chris, `/mcp` there, 2026-12-03 about 9:46 AM); the playing session asked
      to confirm the new `ksp_mcp.py` loaded (ref `Mac-1203-1cfd.5`). Its instructions' last sentence on the warp guard
      describes the next swap: the guard (`RealtimeAi.cs` 1.5.0) is not in the game yet; the playing session told.
      It never reached the AI: the playing session's prompt still has the instructions from before the reconnect
      (cut at character 4,096 of the text without cs18's line), so `/mcp` refreshes the tools but not the
      instructions. After a swap that changes `INSTRUCTIONS`, the playing session needs a new session to read them
      Found with it (F20): Claude Code keeps only the first 4,096 characters of a server's instructions; a fix is
      asked in form `Mac-1203-bdb1`
- [x] Form `Mac-1203-9393`, all six "Yes": cs20 sec. 8 items 4, 9, 10 and 11 decided (the names check fails anywhere
      in `wiki/`; one build ID in the plugin, the server and the wiki; the traps in the tools' descriptions; two MCP
      prompts); the fork's version in `ksp_status` (style-guide sec. 2 item 4); the playing session's
      recommendations come here and go into Chris's forms as the recommended answers (style-guide sec. 1 item 8).
      The two trap lines (answer 3) written in `ksp_mcp.py` for the next swap (cs18, 32 markers, offline PASS 24)
- [x] Form `Mac-1203-bdb1`, all nine "Yes": F20 part 1 coded (cs23: upstream's instructions text its own again,
      ours one bullet of 382 characters, the detail in the tools; `bridge_check.py` 1.21.0, offline PASS 26, WARN 1
      for upstream's own length, part 2's); cs25 written (`cs25-sandbox-test-bench.md`, the code after cs23); the
      standing yes for test batches in the test save; T1 to T3 approved now
- [ ] T1 to T3 under way (from about 10:05 AM) in the new sandbox save `aibridge-test`, "Test Probe T1" in a 100 km
      Kerbin orbit; `bridge_check.py` 1.21.0 live in that flight in the playing session's window: every flight check
      PASS (cs15, cs17, cs22, cs18's `guards_conditions`). Found by it, fixed in `bridge_check.py`: a sandbox game
      returned before the flight checks; the world firsts expected refused in a sandbox game, which keeps them
      (`MilestoneApi.cs` 1.1.1's refusal text, `ksp_milestones`' description). Two NullReferenceExceptions in the
      game's log at 10:10:39, not from our code: asked the playing session what it was doing then
- [x] Swap 2026-12-03 10:21 AM, build `20261203102115` (form `Mac-1203-bdb1`, answer 4; the playing session's fresh
      "clear" after T1 to T3): the warp guard (`RealtimeAi.cs` 1.5.0), F20 part 1 and the trap lines (read by the
      playing session's server only when it starts: **a new playing session**, Chris's call), `MilestoneApi.cs` 1.1.1.
      T1 to T3's results in cs18 sec. 5.1: the guards PASS, T1 FAIL from cs14's warp by rate
- [x] The warp fix (Chris: "Yes let us fix and review the warp bug and code"): coded and compiled (`NavApi.cs` in cs14's
      markers, `FlightFixes.cs` 1.3.0; the wait's snapshot after a guard's event, cs18, 32 markers); `bridge_check.py`
      offline PASS 26. Form `Mac-1203-e9a7`, answer 1: "Yes"; **in the game, build `20261203103007`** (10:30 AM, the
      playing session's fresh "clear", ref `Mac-1203-e9a7.1`); T1 as designed under way. Answer 2: after T1's rerun, Chris starts a new playing
      session (the instructions)
- [x] T1 again on build `20261203103007`: PASS (cs18 sec. 5.1). Seen with it: F21 and F22, both fixed in our build
      (cs23, for the next swap); the game's own NullReferenceException in `ApplicationLauncherButton.GetAnchorUR`
      (the stock Contracts app destroyed in a sandbox game while its frame repositions: not ours, 4 times today)
- [ ] Form `Mac-1203-1051`, all "yes" (the playing session's review of the other AI projects): cs18 sec. 3.10 (1 and 4
      in the game since build `20261203110240` (11:02; form `Mac-1203-9f2e`): `FlightWatch.cs` 1.0.0, the wait's three
      ends, the events not shown, `replaced`; `bridge_check.py` 1.22.0, cs18 48 markers; the wiki applied. Tests 4a,
      4b, 4c, 4e, F21 and the failed plan's safe stop PASS, 4a FAIL (batch 3, cs18 sec. 5.1); 4a's fix
      (`FlightWatch.cs` 1.1.0), f2 (`FlightFixes.cs` 1.4.0, the throttle as set) and f4 (`FlightRecorder.cs` 1.2.3) coded
      and compiled, for the next swap (form `Mac-1203-4106`); f1 and f3 for Chris (the same form); 4d (Pause AI, Take controls)
      waits for Chris at the panel; a /mcp reconnect when Chris is back brings `WAIT_ENDS` and the server's sum; 5 after cs23, its dead-man switch opt-in per flight); cs20 items 12 and 13 (a status line on every
      result; new tools without a reconnect). Backlog after cs23 (answer 6), the first two first: autostaging never
      drops a tank still holding fuel (a safety read of our code); `ksp_debug locks` names the "game window not in front"
      lock (`flightDriver_ApplicationFocus`, it blocks staging); errors with a kind and a hint; forgiving input; the
      characters each tool's answer returns, in the recorder. Later (answer 7): scene changes with a grace period; a
      screen line naming the acting tool; other mods adding tools (cs24); frame cost with a profiler; values read
      every frame for cs25
- [ ] cs17: a quickload made from the space centre is not counted (`quickloads` 0) and the mission's game time runs on
      across the load (`FlightRecorder.OnStateLoaded` counts only a load in flight). To fix with a test in the test save
- [x] A failed flight plan does the safe stop too (form `Mac-1203-e9a7`, answer 3: "Yes"; cs18): any failure, not only
      `abort_if`, leaves the warp at 1x and the throttle at 0, the attitude kept, and says so; an optional step's failure
      carries on as now. **Coded** after the warp-fix swap (`SequenceApi.cs`, `PlanGuards.cs` 1.1.0; cs18 33 markers;
      compiles, offline PASS); into the game with F21 at the next swap (Chris's go: form `Mac-1203-0ecb`, "yes"; the
      playing session's fresh "clear", ref `Mac-1203-0ecb.1`): **in the game, build `20261203104601`** (10:46 AM), with
      F21; offering it upstream a separate yes. Next: Chris starts the new playing session (instructions, F22); T4
      there, from `bench-orbit-100`
- [ ] The wiki's next-swap list (`CHANGELOG-wiki.md`): Home's build, the warp guard, the instructions' bullet
- [ ] cs26, remote view (written 2026-12-03 at Chris's request, "using Telemachus or ... something else"): screen
      sharing now; Telemachus Reborn's code read (`IPADDRESS`, no password, commands always on, cameras); phases 1 to 3
      and four questions on form `Mac-1203-a987` (answers: Tailscale; install yes, the playing session downloads and
      builds it; the fork Chris's; `Mac-1203-c9af`: "a", Telemachus first, the watch page after it). Waiting for the playing session's
      status on the download, the build and any fork (ref `Mac-1203-a987.2`). It takes up (b) and (c) of the backlog item below
- [ ] Form `Mac-1203-1827` answered (2026-12-03, 1:25 PM; confirmed here: "Yes, go", "Batch 3 only"): Telemachus's fork
      build in the game's `GameData/Telemachus/` (375 files, `Telemachus.dll` `e0580807...`); bridge dev build
      `20261203133032` from `f65ded5` (batch 3, no cs27). **Done:** loaded; batch 3 rerun 4a PASS, f2 PASS (cs18 sec.
      5.1); the wiki on `20261203133032` (`CHANGELOG-wiki.md`); form `Mac-1203-4106` question 1 answered by it.
      Telemachus: pages and the live feed work; the feed stops while the game is paused (AI Freeze); the
      flight-control values read a status code, always in partless mode (upstream's bug since `96a4912`, in 1.12.0):
      cs26 fork items j to l. WAIT_ENDS and the summed `events_not_shown` still wait for the MCP reconnect
- [ ] cs26 phase 2, Chris's Telemachus fork (form `Mac-1203-9fa5`, 2:00 PM: k "Yes"; a "A - This is just a viewing tool
      right now, so we do not want to allow command ... create the same directories"): in
      `~/Projects/SourceCode-Personal/Telemachus-1`, uncommitted for Chris's review: `CustomCodeDoc/` (README,
      style-guide, change-sets register, CHANGELOG, upstream-tracking F01 to F10) and `CustomCodeBuildScripts/README.md`;
      `cs01` schema paths (the playing session's change, markers added), `cs02` read-only (`READONLY`, on by default,
      refused in `KSPAPI.ProcessAPIString`, 403 on `/api/`), `cs03` partless power check (with cs02 only), `cs04` feed
      on `Time.unscaledTime`; 14 markers. Built in the scratch folder's `tm-build/` (0 errors, upstream's 4 warnings,
      no leaks; 954 schema paths relative). Built and staged by the playing session (ref `Mac-1203-db73.7` reply:
      `Telemachus.dll` `25034ea5...`, `publish/GameData.zip` `88c71dd6...`; only the DLL, `config.xml` and `README.md`
      differ from the build in the game). **Installed** 2026-12-03 2:27 PM at the restart (form `Mac-1203-a5ac`, answer
      2 "Yes"): the three files copied; the install matches `publish/`. Next: the tries in each change set's doc
- [ ] cs27, multiplayer with LunaMultiplayer (Chris, 2026-12-03: "Let us document the CS for Luna and multiplay, and
      have a check for this mod and can stop those events that are not supported. ksp_flight_save"): LMP read in
      Chris's fork (`8550d29a`); `Multiplayer.cs` 1.0.0 (ours) refuses while connected quickload, quicksave, another
      game, pause, slow motion, AI Freeze (`RealtimeAi.cs` 1.6.0) and `set_time`; a revert as LMP allows; warp and
      cheats as the server allows; `status`'s `multiplayer`. 5 markers; compiles; `bridge_check.py` 1.23.0 offline
      PASS. Form `Mac-1203-ae0a` answered: quicksave refused; the LMP trial in this game; spectating refused (coded,
      `Multiplayer.cs` 1.1.0); into the game at the next swap. Chris then: the AI flies on the server, a second KSP
      watches as a spectator ("two KSPs connected at the same time"). Trial server `lmp-trial` running in Docker
      (UDP 8800, not listed, no UPnP, no website, mod control off, password in the server's folder,
      `lmp-server/passwords.txt` since 5:21 PM); LMP's client staged in `lmp-trial/client/GameData` (391 files). Form
      `Mac-1203-9487` answer 1 "A": the second KSP a copy on this Mac, made (`~/Projects/SourceCode-Personal/KSP-LMP2`,
      LMP only, no saves). Form `Mac-1203-a5ac` (replaces 9167): 1 "Yes", 2 "Yes", 3 "Not yet" (the bridge in the copy;
      how: `reference/two-games-one-mac.md`). **Installed** 2:27 PM with KSP stopped (the playing session's "clear"):
      bridge build `20261203142750` (cs27), LMP's client (392 files). Next: Chris starts the games (the second game
      needs another LMP player name), the playing session runs sec. 6 First flight on the server (Kerbal X to orbit, 2:40 PM):
      LMP not seen (`LoadedAssembly.name` is "LMP"); `Multiplayer.cs` 1.1.1 fixes it, compiled; the main game's swap
      waits for Chris on the playing session's form `Mac-1203-e2b4`. Form `Mac-1203-b897` (1 "Yes", 2 "A", 3 "A",
      4 "Yes"): the second game got the bridge (build `20261203144329`, with the fix) and Telemachus on 8086; its
      session's folder `~/Projects/SourceCode-Personal/ksp-lmp2-pilot` (`.mcp.json`, `CLAUDE.md`); Chris starts it
      (`reference/two-games-one-mac.md`). The second game crashed twice at startup (2:48, 2:52 PM, in LMP's startup,
      inside Mono's JIT under Rosetta), then started (about 3:00 PM) with the same files and joined the server after
      terrain quality High; no bisect (form `Mac-1203-0d9f`: 1 blank; 2, Telemachus's value doubted, "a second view
      with Luna"). Its session, `ksp-lmp2-pilot-8c`, flies a rendezvous with Kerbal X and a crew transfer by
      spacewalk (Chris's request); no swap of the second game until it says the flight is over. Found: `ksp_dock`
      has no Klaw (`ModuleGrappleNode`) support; asked Chris (form `Mac-1203-ed4f`). The crew transfer: the main
      game's kerbal boards 8c's pod; by LMP's source the boarding game sends the pod with a forced reload, no lock
      checked (client sender, server `HandleVesselProto`). Done about 3:30 PM: Bob aboard the Ferry, nothing lost
      or duplicated, no spectating (the main game switched back to Kerbal X). Found there: F23, `board` climbed
      Kerbal X's ladder toward the Ferry; coded in cs23 (`EvaControl.cs`, patch also in the scratch folder's
      `f23-evacontrol.patch`). Form `Mac-1203-1d39` answered "Yes" (the swap of 1.1.1 after both flights and a fresh
      "clear"); whether F23 goes in the same swap is form `Mac-1203-1584`: without a yes, take F23 out for the
      swap (`git apply -R` the patch) and put it back after. The main game then flew Kerbal X home (Chris, in the
      panel). Both flights over by 4:30 PM (both sessions' "clear"). Chris then (after the flights): Telemachus out of
      the games (set aside in both at their next stop); Realtime AI on by itself while connected (coded, `RealtimeAi.cs`
      1.7.0); "code the sync button" (coded: `ksp_multiplayer` status and sync, `Multiplayer.cs` 1.3.0); the same craft
      rebuilt carries on, letting go when spectating begins, the clock's jumps told (coded; cs27 14 markers); our own
      dashboard as cs28 (backlog). All compile, offline PASS 27, WARN 1. The install at the restart: form
      `Mac-1203-f9f9` (1d39 and 1584 approved 1.1.1 and F23 only). **Installed** 4:59 PM, both games stopped (no KSP
      process): build `20261203165927` in the main game and `20261203165932` in the second (`KSP_DIR=... ./build.sh dev`,
      the same code); Telemachus moved out of both to `<game>/_aside/Telemachus`. `ksp_mcp.py` changed (the
      `ksp_multiplayer` tool): each session's `/mcp` again. The LMP server's folder moved 5:21 PM to
      `lmp-server/` beside the repositories (form `Mac-1203-b0f7`, "Yes"), `lmp-trial` made again on it: same universe. Committed `98d1943` (code) and
      `61b8bd3` (docs), pushed (Chris: "Check in and push all the code"); Telemachus-1 `3d11a91` committed, its push refused
      (this Mac's GitHub login is another account: Chris pushes it). cs29, the Klaw in `ksp_dock` (form `Mac-1203-76a8`,
      "A"), coded and in both games at 7:09 PM (builds `20261203190934`, `20261203190942`), not yet tried; `ksp_mcp.py`
      changed again (`target_part`). Form `Mac-1203-7a3b` (1 "A", 2 "Yes code it"): cs30 `ksp_vessels rename` (name and type)
      and cs27's part button relay under LMP (`Multiplayer.cs` 1.4.0), coded, offline PASS 29 WARN 1, in both games at
      7:58 PM (build `20261203195841` in each, games stopped); committed `68a9a28`, `45434db`, pushed. Chris's questions
      (8:00 PM): the AI Computer part needs no sync (LMP sends no parts; both games' `Parts/` match the repo; the server's
      mod control off); a spaceplane: `ksp_fly` takes off, cruises and lands, no program for the climb to orbit or
      re-entry (form `Mac-1203-0ea5`); the station tutorial he named is cut short in the sessions repo's copy (the live
      page refused the fetch: bot protection), the fuller ones passed to the playing session. The station plan (the playing session's form `Mac-1203-5a1d`): the core made a Station
      before the first dock (the game keeps the higher vessel type, then the heavier). Asked: form `Mac-1203-7a3b`. **Coded, 9:20 PM, uncommitted, not in
      the games** (Chris: "Also work on fixing the bugs and next items ion the list"; upstream-tracking F24 to F27):
      F24 a plan's `warp` "arrived" while still slowing (cs14: the warp answers at 1x, at most 5 s; cs18: a staging
      step waits out a slowing warp); F25 a plan going on after another craft is taken (cs18 `PlanCraft`: the plan
      follows its own changes, any other ends it at once, the warp to 1x only); F26 `timeout_s` at least 5 s (cs18:
      from 0.1 s); F27 raw `#autoLOC_` craft names in the launch (cs11), and the same in our `CrewApi.cs`,
      `FlightRecorder.cs`, `VesselNameApi.cs`; `CelestialBodyTransfer` shown as `CrewTransfer` (cs03). Both variants
      compile; `bridge_check.py --offline` 1.26.0 PASS 29, WARN 1. Into the games only after both peers' "clear"
      (`ksp_mcp.py` changed too: `/mcp` after). The wiki brought to the build in both games (`20261203195841`):
      `wiki/Multiplayer.md` new, four traps in `AI-Guides/bridge-tools.md` (`CHANGELOG-wiki.md`); refs `.44` and `.45`
      told both peers, with the workarounds until the swap. LMP's own, for its tracker: the unloaded-update locks not taken back after a boarding, and a lock race at an
      EVA's start (the log review). It takes up (a) of the
      backlog item below, and answers form `Mac-1203-7d31` question 2
- [ ] **LMP #380, the station step 3 disconnect** (Chris, form `Mac-1203-db49`: 2 "A, and let us get ready to deploy
      to fix the issue", 3 "Yes, write up and we will find the fix for this issue. and Test the code"; 1 left open):
      [`reference/lmp-coupling-disconnect.md`](reference/lmp-coupling-disconnect.md). Two bugs (the crash, and the joined craft never
      sent); fixed keeping LMP's rule (PR #660's forced locks left out after an independent review); **uncommitted** in
      `~/Projects/SourceCode-Personal/LunaMultiplayer`; built 2026-12-04 in the scratchpad copy (0 errors; only
      `LmpClient.dll` changes, `7ed28e23...`); two independent reviews, their points taken in. Problem 4 added
      2026-12-04 (the Shielded port's flip, `DockingPortUtil.cs`), then problem 5 (an undocked craft docked again at
      the next clock step): build `4d328d00...` in `scratchpad/lmp/fix380c/`, not reviewed; tests T4, T5. **Installed in both games 2026-12-04 10:35-10:37** on Chris's "shutdown everything and
      deploy the current code" (old DLL in each game's `_aside/lmp-8550d29/`), with the bridge dev builds 20261204103512
      (KSP-LMP2) and 20261204103701 (KSP); KSP-LMP2 `settings.cfg` PHYSICS_FRAME_DT_LIMIT 0.04 -> 0.1 (old file in
      `_aside/settings-20261204/`), the main game's too on Chris's word (same backup place); server restarted 10:37 after the copy
      `backups/universe-20261204-1037-before-fix380c-restart`. Next: both connect, check one Station Core (40 parts,
      crew 3) and the ghost gone. Earlier: the main game (player1) was closed by Chris, offline since the dock,
      not to reconnect on the old client; 8c (player2), on Chris's word, undocked its module (station back to 26 parts,
      3 crew), is landing it and builds the station alone meanwhile; universe copy
      `lmp-server/backups/universe-20261204-0626-before-module-undock`. Next: the install (sec. 6) with both games
      closed and Chris's word, then the tests T1 to T3 (sec. 5.2), each flight on his word; then the LMP fork commit
      and the #380 comment (sec. 7), each on its own yes. Since then (07:04): 8c docked the Power Module alone (40
      parts, crew 3); the server saved its ports "Acquire" (problem 3) until a manoeuvre node added and removed made
      LMP resend the station. The crew pod pair's station port is "Docked (same vessel)": undock the pod only with
      `port=224309340` (F29; 8c's rule 9). Form `Mac-1204-2608` (Q2 F28, Q3 the rule, Q4 the install) unanswered
- [ ] **For the next form to Chris** (the playing session's shuttle talk, its form `Mac-1204-6f38`; my answer .63): a
      re-entry hold for winged craft, proposed, nothing coded: hold an angle of attack about surface prograde, wings
      level, heading along the ground track (`ksp_attitude` `pitch_heading` holds pitch above the horizon, so the
      angle of attack climbs as the descent steepens); `ksp_land`'s spot aim (`EntryPredictor`) assumes a craft falling
      tail-first with no lift. Ask too whether F29 goes with F28's change. The playing session's shuttle plan (to
      Chris; .64 agreed): no shuttle mod; in aibridge-test a stock Dynawing to orbit and back, then the re-entry hold,
      then our own Mk3-bay cargo shuttle docking by the payload's port, then a delivery on the server; no arm (a single
      hinge can be set with `ksp_part_action set`, nothing moves an arm to a point). The stock Dynawing has a Mk3 bay
      after all (8c); its notes ask for a heads-down ascent, the ET to 75 x 0 km, action group 6, then the OMS (.66):
      `ksp_ascent` has no roll and can't stop before circularising; proposal C: `roll` and a stop at cut-off in
      `AscentProgram` (upstream's file), with the re-entry hold. Player2 then flew the Dynawing from the KSC pad to
      the station on Chris's word (universe copy `before-dynawing-dock`, 09:33): F30 (burns aim the control point, not
      the thrust: 8° off). Two observations, not findings yet: rendezvous predictions made before a long on-rails warp
      missed by 8 to 9 km under LMP (at 1x within 100 m; cause not known); `ksp_build`'s fold estimate (1.28) was
      cautious against the flight (worst joint 9.2 %, bend 0.7°). Its return (10:20 or so): splashed 40 km NE of KSC,
      Valentina safe, not recovered (waits for Chris); F31 (`ksp_fly land`'s circle sized from Mach 2.6) and F32 (its
      speed hold burns rocket and RCS fuel). Player2's measured entry, for the re-entry hold: L/D about 0.23 at AoA 43
      (Mach 7, 53 km), 0.73 at 28, 0.77 at 33, 0.53 at 38; from 52 km, L/D 0.25 fell 200 km short and 0.8 went 50 km
      long; `pitch_heading` 44 sagged to 28 below 35 km (Mach 4.5); its advice: hand over at about 15 km, 40 km short.
      Player1's three from station flight 006 (Power Module B): F33 `ksp_ascent` doesn't notice a flip, F34 a wait on
      `distance_to_target_below` never ends when the target goes (LMP rebuilt the station), F35 no tool closes the game
      (upstream's `quit` is only in `ksp_raw`, and not refused in flight): which to fix, and whether he wants a quit at all.
      Player2's entry model (from flight 005's recorder samples, its Rust tool `dynawing-entry`): Kerbin density from
      2q/v^2, 1.51e-4 kg/m^3 at 52.5 km, 1.02e-3 at 40, 5.8e-3 at 30, 3.9e-2 at 20; the Dynawing's L/D about 0.9 at AoA 29, 0.3
      at 44; its replay within 400 m over 335 s. F36: `ksp_fly land`'s minimum speed, set once from the air at the start,
      kept the nose at -15 from 19 km down. LMP clock steps came back in that entry despite 0.10 (lmp doc sec. 2).
      Player2 holds its direct-`/rpc` program: its folder's CLAUDE.md forbids reading `bridge.json`'s token; Chris's call.
      My review of `dynawing-entry` on Chris's ask (.94; Player2 confirmed): it advises a pitch, it doesn't fly. One
      bug: `replay`'s frozen step (an LMP jump) leaves out Kerbin's turn, so the craft slides west 0.6 km a jump;
      fixed (`th += WROT * dt`), flight 005's replay goes from 4.6 km behind to 5.2 km ahead (the "within 4.7 km" was
      the bug cancelling the model's error). Smaller: comment on jumps, jump lengths short at game speed 0.82, g from
      one row, a start below the gate, live density scale. Player2's fixes wait for Chris's word (its own form)
- [ ] Backlog (Chris: "Let us create a cs and backlog about this and what we think could be a web dashboard and the tech
      that works best."): cs28, our own web dashboard: the bridge's data, once a second, to a read-only page (Flight
      Dynamics, Ascent, Rendezvous, the AI, Multiplayer) pushed by Server-Sent Events from a watch-only listener; MQTT
      later as a second feed. Takes the place of Telemachus and of (c) below
- [ ] Backlog (Chris, 2026-12-04: "Can a special port for data flow make more sense for AI Program written. We want to
      make the Machine Learn a possiblility, maybe a change request."): cs31, a realtime stream for AI programs: a
      second local port, the state at every physics step, control back with a watchdog, the runway frame and the
      craft's measurements (the `approach` reading); first a fast recorder for training. Its sec. 7 questions go on the
      next form with F33 to F36
- [ ] Backlog, nothing coded (form `Mac-1203-e9a7`, answer 4: "Yes"; Chris's remote-viewing question, the playing
      session's research in its `kspmod/notable-mods.md` Part 2): (a) under Luna Multiplayer, AI Freeze, `ksp_time` and
      the bridge's quickload said unavailable (LMP blocks every pause and shares one game); (b) a wiki caution on
      Telemachus Reborn (no password; its pause and warp get round Realtime AI's refusals); (c) a read-only watch page
      from the bridge's own server (status, the panel's chat, AI Freeze %), this Mac only by default. Screen sharing
      already covers watching from another device
- [ ] After that swap: guides group 3 with cs18 (sent, ref `Mac-1203-1cfd.4`); in
      its first flight Chris allows, `bridge_check.py` live (cs22, cs18's `guards_conditions`) run from here; cs18's
      flight tests 1 to 3 on Chris's approval; the next swap brings the warp guard
- [ ] cs24, the onboard AI computer part (form `Mac-1203-5c90`, answers 1 to 4): phase 1 in the fork
      (`src/Parts/AIComputer/`; `build.sh` copies it in every mode; `./build.sh dist` tried); into the game with the next
      swap, tried in a sandbox save after the next game start (the playing session's steps); kept off career ships.
      Questions 5 to 7 decided ("Yes" each); phases 2 to 4 after cs20
- [ ] The modding guides (Chris: "create the rule to review the moding guides ... and note the internet link if we go
      outside the guide lines"): `reference/modding-guides.md`, G1 to G7; style-guide sec. 4.1
- [ ] cs22, the radio in the ship's status (Chris, form `Mac-1203-7fd5`: "Yes"): coded, compiles, `bridge_check.py`
      1.18.0 offline PASS 22; into the game at the next swap, then `bridge_check.py` in a flight (with the game's
      leave). The wiki's air and radio regrouped (B); their split into two pages at the next release's wiki review
- [ ] After the next swap and the playing session's MCP reconnect: send guides group 3 (`ksp_time`,
      `ksp_auto_pause`, the refusals with Realtime AI on, no AI Freeze on the pad, AI Warp, a warp by rate back on
      rails, the instructions line)
- [ ] Chris: cs15 sec. 2.5's question 2 (the switch's state when the AI connects; 1 and 3 answered by `ksp_time`);
      "No AI connected" capitalized too?; the AI's instructions for AI Freeze and `ksp_flight_data` (INSTRUCTIONS or a
      Markdown page)
- [ ] cs15: a flight with it on (nothing frozen, gaps logged as run on), then off a while (the freeze, its end at the
      next tool, the cap, Esc), the playing session told
- [x] The panel draws no tooltips: drawn now (`PanelLook.DrawTooltip`, cs05 1.8.2), after the panel grew under the
      pointer
- [ ] cs16 Take controls: try No, the 15 s timeout and Yes in a flight; Chris to decide on a "Give back to AI" button
- [x] cs17 coded to Chris's answers ("When first flown", "Only the AI's freezes", "Every second"); compiled
- [ ] cs17 in a flight (its sec. 4 step 3): the stopwatch, a freeze and an Esc pause, warp, a quickload, the panel's
      line, the files, `ksp_flight_data` `export` `to_dir`
- [x] cs15, cs16 and cs17 markers into `bridge_check.py` (1.15.0)
- [ ] F15 (EVA and flag skip the Astronaut Complex level) and F16 (low orbits around airless worlds): confirm in the
      game, then fix or offer
- [ ] F13 (the screenshot's map distances; a shot while the camera zooms): read the code, propose a fix
- [ ] Chris to choose: the records' names in the news
- [ ] "Thinking...": option B (Claude Code hooks in the playing session's settings) not decided
- [ ] Chris could not click the space centre's buildings: what KSP's input-lock list (Alt+F12) shows
- [ ] Chris reviews style-guide sec. 8.1: headers and footers for every file we create, C# included
- [ ] F01, F02 and F03: draft for upstream when Chris wants them offered
- [x] Call-home review of `v0.11.0` (`reference/call-home-review.md`); repeated at each merge
- [ ] Switch work items to GitHub issues on our fork when the first upstream fix begins (style-guide sec. 10,
      question 2)
- [ ] **The LMP server now runs under lmp-runner** (2026-12-04, 6:06 PM; Chris: "bring up the rust runner version in
      ubuntu as the server we use for the testing"): container `lmp-server`, image `lmp-runner:ubuntu` (Ubuntu 26.04
      LTS, the LMP fork's `lmp-cs07`), the same `lmp-server/` folder and universe, UDP 8800 on `127.0.0.1` only (both
      games use it). `lmp-trial` stopped after its closing save and kept; copies first in
      `lmp-server/backups/*-1806-before-runner-switch`. Run from the LMP fork's worktree
      `../LunaMultiplayer-worktrees/lmp-cs07-runner-ubuntu/LmpRustRunner/docker` (`.env` there, not committed):
      `docker compose ps|logs|stop`; console `docker exec lmp-server lmp-runner status|send <command>`. Back:
      `docker compose stop`, `docker start lmp-trial`. Next: Chris tests both games' clients on it
- [ ] **cs32 in both games** (2026-12-04, 6:22 PM, games closed; Chris: "Can we make the changes for cs32 and update
      the wiki"): builds `20261204182222` (KSP) and `20261204182223` (KSP-LMP2); the wiki for that build; both
      playing sessions told (`/mcp` for the new `ksp_mcp.py`). Next: cs32 sec. 5's tries in a single-player save
- [ ] **The build after cs32 in both games** (2026-12-04, 7:03 PM, games closed; committed, not pushed): builds
      `20261204190321` (KSP) and `20261204190322` (KSP-LMP2). The flight recorder's `aoa_deg`, `sideslip_deg`,
      `hold_deg`, `rho_kgm3` (cs17, Chris: "Now, before the tries"); `ksp_status` `bridge_build` (cs06); F34, a wait
      on a target that is gone ends (cs23); the last three are the players' items, all chosen by Chris. The wiki and
      cs32 test 2 updated; players told. Next: the sign of `aoa_deg` checked in the tries
- [ ] **LMP's wiki reviewed** (2026-12-04, evening; committed, not pushed): `wiki/Multiplayer.md` updated; AIB-1
      (`aiBridgeComputer`) allowed on the LMP server (restarted, nobody online); **cs33** coded (the server, players
      online, `ksp_multiplayer chat`/`say`/`parts`, server chat in results, the pre-flight stop), compiles, offline
      PASS 31, **not installed** (Chris's word, games closed); `reference/lmp-stale-copy-after-revert.md` (the
      cause and a fix for the LMP fork, not coded); cs28 design: the Server tab and an operator's parts page in
      lmp-runner. The LMP fork's `lmp-cs08` (`lmp-runner allow-part`) built in the worktree
      `../LunaMultiplayer-worktrees/lmp-cs08-allow-part`, committed on its branch, not pushed, not deployed
- [ ] **Checked in and deployed for the test** (2026-12-04, 9:34 PM; Chris: "Please check everything in and we will
      test", then "Server and both games"). Commits, none pushed: bridge `91faec6`; LMP fork `b5388870`
      (`lmp-cs08`, branch `lmp-cs08-allow-part`), `1f2b119e` (`lmp-cs09` and `lmp-cs10`, branch
      `lmp-cs09-dekessler-surface`). cs33 in both games (dev builds `20261204213412` main, `20261204213418` second),
      both playing sessions' "clear" first and "done" after; they reconnect with `/mcp`. The LMP server's image
      `lmp-runner:ubuntu` rebuilt from both branches without a merge commit (runner 0.2.0); the old one kept as
      `lmp-runner:ubuntu-cs07`; settings `DekesslerMode SurfaceOnly`, `MaxDebris 200`, `DebrisNearKm 25`, restarted;
      `/dekessler list` answered (0 debris, 1 station); the universe's 8 vessels kept. Next: the tries (cs33 sec. 4,
      `lmp-cs09` sec. 6 "Not tested yet", `lmp-cs08`'s `allow-part` on the live runner), then the two LMP
      branches merged (their doc tables conflict) before any push.
- [ ] **cs33 1.1.0 in both games; cs28's operator page written in full** (2026-12-05, 2:20 AM; Chris: "Yes to both";
      uncommitted). The part-count stop (`multiplayer_part_count`, over the server's `MaxVesselParts`, 200) in dev
      builds `20261205022021` (main) and `20261205022022` (second), games closed, both playing sessions' "clear" first
      and "done" after (`/mcp` to reconnect). cs28 sec. 3.1: the operator's page in `lmp-runner` shows and changes
      every limit and setting (checked, a copy kept, `/changesettings`, the restart held while anyone is online),
      never the passwords; players and their craft, `/say`, the debris with their parts and Remove, Keep, Unkeep.
      Not built: it needs an LMP change set (the page, `send` answering with the server's lines, part names in
      `/dekessler list`). Next: cs33 try 9 with the rest of sec. 4
- [ ] **cs34 refueling in both games** (2026-12-05, 2:43 AM; Chris: "Yes to both question 1 and 2. Please code now
      and deploy"): `ksp_resources` `list`, `transfer` (with `leave`), `stop`, build `20261205024355` in both games, both
      playing sessions' "clear" first and "done" after; the wiki with it. Chris's plan: Player1 and Player2 test it
      by building the station with tanks on the LMP server; both said they take that plan from Chris directly, and
      Player1's form `Mac-1205-4b7e` Q3 recommends single-player first. Committed with the rest of the night's work
      on branch `cs/34-resource-transfer` (Chris: "check in the code ... going forward maybe we should add PRs"),
      pushed, pull request #1 into `main` (Chris's yes to each). Next: cs34 sec. 5's tries
- [ ] **cs35, joining the LMP server from the bridge, a design** (2026-12-05, 3:05 AM; Chris: "The Player1 and
      Player2 do not have access to connect into the LMP server. Can we write that up as a cs feature."; uncommitted,
      on branch `cs/35-multiplayer-connect`, started from `cs/34-resource-transfer`). Both games joined at 2:57 and
      2:58 AM only because Chris clicked LMP's Connect. [cs35](change-sets/cs35-multiplayer-connect.md): `ksp_multiplayer`
      `servers`, `connect`, `disconnect`, `rejoin` through LMP's own methods. Chris: "I will go with all the
      recommendations suggested"; coded (`MultiplayerConnect.cs` 1.0.0, `Multiplayer.cs` 1.7.0, `MultiplayerServer.cs`
      1.2.0 without the address, `ksp_mcp.py`, `bridge_check.py` 1.31.0); compiles; offline PASS 34; the wiki for the
      next build. Next: the install on Chris's own yes and both playing sessions' "clear", then sec. 4's tries
      (through `ksp_raw` until `/mcp` is run in each playing session)
- [ ] **LMP fork: lmp-cs08 done, lmp-cs09 and lmp-cs10 coded** (2026-12-04, late evening; committed, not pushed;
      nothing deployed). `lmp-cs08` (`lmp-runner allow-part <name>`: adds a part to the server's allowed list with a
      copy first, restarts only with nobody online; lmp-runner 0.2.0, 24 tests) in
      `../LunaMultiplayer-worktrees/lmp-cs08-allow-part`; it also fixes the live runner 0.1.0 reading a failure mark
      anywhere in a line (a chat line with those words could stop the server): deploy before that branch is pushed.
      `lmp-cs09` (Chris: "Build lmp-cs09"; his idea, passed on by the playing session): the server setting
      `DekesslerMode` `All` (default, as now) or `SurfaceOnly` (the sweep keeps debris not landed or splashed),
      `/dekessler list` (id, name, situation, body, Pe/Ap, what comes next), `/dekessler <id>`; then `MaxDebris` (200 for
      us: coming down first, fewest parts, oldest; never kept, loaded, or with a port, charge or Vessel Naming) and
      `/dekessler keep|unkeep <id>` (Chris: "Cap + keep list + auto", after both players' views); then the near
      rule, `DebrisNearKm` (25 for us; Chris: "We could also add a near rule ...", orbit-based, both players asked):
      over `MaxDebris`, debris far from every Station-type craft goes first (the costliest for a tug first), near
      debris (gap at most 25 km and at most 10 deg) last, so a broken panel by the station stays; the list shows each
      piece's gap and m/s. `lmp-cs10`: the web page's AutoNuke (`lmp-F08`); `lmp-F09` (`/nukeksc`'s `&&`/`||`)
      proposed. In `../LunaMultiplayer-worktrees/lmp-cs09-dekessler-surface`; ServerTest 39 passed. Deploying
      either: rebuild `lmp-runner:ubuntu` from a branch with them, restart with nobody playing; then
      `/changesettings GeneralSettings DekesslerMode SurfaceOnly`, `... MaxDebris 200`, `... DebrisNearKm 25` and a
      restart. Bridge side, later: debris's
      situation and apsides in `ksp_vessels list` (Player1's item 3); Player1's `ksp_resources` sketch (transfer
      within the flown craft; now the design [cs34](change-sets/cs34-resource-transfer.md), Chris: "So can we create
      a new cs for refueling in KSP AI Bridge?"; with it, Player1's 2026-12-05 note: a "Refueling at a station"
      section in `wiki/Multiplayer.md`: dock first, crossfeed rules off on our server, one game near the craft,
      undock after the sync, the stock In/Out buttons until then) and Player2's debris ideas (B1 a minimum age, B2
      keep debris with a port, charge or a name, B3 a log line per craft) and upstream items (PR #725, #715) are for
      Chris
