---
name: linux-lmp-servers
description: The LunaMultiplayer servers on the Linux machine -- KSP Co-op (the long sandbox game), KSP Linux test and KSP Career -- their ports, images, folders and networks, how they are started and backed up, what a Mac game needs to join, and the open network question (the servers still have a route out through Docker's default network)
metadata:
  status: current
  owner: Chris
  written: 2026-12-05
---

# The LunaMultiplayer servers on the Linux machine

**What this is.** The record of the LMP servers running on the Linux machine (the Main Server's host, cs36): what each
is for, how it runs, and what is still open. Addresses and passwords are never written here (the fork is public): the
players get them by message, Chris types them into LMP's window.

## 1. The servers

| Server name | Port (UDP) | For | Game | Image | Folder |
| --- | --- | --- | --- | --- | --- |
| KSP Co-op | 8800 | The long co-op game, moved from the Mac on 2026-12-05 (the final Mac universe, 10 vessels, 288 parts) | Sandbox | **`lmp-runner:r1`** since 2026-12-06 09:00 AM (release r1, `ca602ccf`; old container `lmp-coop-pre-r1`). Before: `lmp-runner:cs17` since 2026-12-06 06:49 AM (lmp-cs14 and lmp-cs17; was `lmp-runner:ubuntu`, 1f2b119e) | `/opt/ksp/lmp-coop-server` |
| KSP Linux test | 8801 | Tests (cs36, cs38, cs39) | Sandbox | **`lmp-runner:r1`** since 2026-12-06 08:48 AM (release r1, `ca602ccf`; the cs18 container kept as `lmp-test-cs18-old`). Before: `lmp-runner:cs18` since 2026-12-06 07:28 AM (lmp-cs18: registers with our own master server `lmp-master`, advertised as <LAN address>:8801; backup `test-before-cs18-20261206-0728`; the cs17 container kept as `lmp-test-cs17-old`). Before: `lmp-runner:cs17` since 2026-12-06 06:44 AM (lmp-cs14 and lmp-cs17: the server's name and build sent to games; built with `--build-arg LMP_UID=1001 --build-arg FORK_COMMIT=<commit>`, the folders' owner) | `/opt/ksp/lmp-test-server` |
| KSP Career | 8802 | Co-op career, science and contracts together (cs38; Chris, form `linuxai01-1205-f599`, answer 5) | Career, cheats off | **`lmp-runner:r1`** since 2026-12-06 08:59 AM (old container `lmp-career-pre-r1`); before `lmp-runner:cs14` | `/opt/ksp/lmp-career-server` |

**Our own master server** (lmp-cs18): container `lmp-master`, image `lmp-master:r1` (since 2026-12-06 08:48 AM; was `lmp-master:cs18`), `./MasterServer private`;
UDP 8700 and web page TCP 8701 (`http://<LAN address>:8701/`, JSON at `/json`) on 127.0.0.1 and the LAN address;
on `ksp-lmp-test` at a fixed address of its own (left to itself it once took KSP Linux test's fixed address).
Restart policy `unless-stopped`. Only KSP Linux test registers with it so far.

All three: a password each (Chris, form `linuxai01-1205-729c`: set by Developer2, kept out of every file but the
server's own `GeneralSettings.xml`, sent to the players by message); `RegisterWithMasterServer`, `Upnp` and
`EnableWebsite` false; mod control off; terrain High in every game that joins. On the two `cs14` servers,
`CheckForUpdates` is false, set before the first start.

## 2. How they run

- **Containers** `lmp-coop`, `lmp-test` and `lmp-career`, user `lmp` (the image's, the folder owner's UID), each
  folder's `Config/`, `Universe/`, `Plugins/`, `logs/` and `backups/` mounted. The port is published on the machine's
  LAN address and on 127.0.0.1, never on every interface.
- **Networks**: Docker's default bridge (for the published port) and `ksp-lmp-test` (internal, no route out), where
  the headless master (`ksp-m0`) reaches them by container address.
- **Stopping**: `docker stop -t 60` (lmp-runner saves on SIGTERM, then exits).
- **Backups**: LMP's own every 30 s in `backups/`; a manual one before any flight that changes the station or a
  restart, as `backups/manual/<server>-<YYYYMMDD-HHMM>-<why>.tar.gz` of `Universe/` (and `Config/` before an image
  change). Restoring one needs the server stopped: Chris's word.

## 3. A Mac game joining

1. macOS's **Local Network** permission for KSP (System Settings, Privacy & Security, Local Network). Without it the
   game's packets to the LAN are dropped silently and LMP says "no response from remote host" (found 2026-12-05 with a
   capture in the server's container: a shell's probe arrived, the game's connect did not).
2. LMP's server list opens only at the **main menu**; in a single-player flight the LMP button shows nothing
   (`ConnectionWindow.Display`).
3. The entry's **port** decides the server: a "KSP Co-op" entry on 8801 reaches the test server, and the co-op
   password is refused there ("Invalid password"; the server logs no line for a refused password).
4. Two games on one Mac share one LMP player ID: a `/ban` is per computer (cs38 sec. 6).

## 4. Open: the servers' route out

The servers are still on Docker's default bridge, so they can reach the internet. lmp-cs14 stops the NAT check and
the version check, and the test server on `cs14` showed only its game port and Docker's resolver open (2026-12-05);
NTP to a time server is still called (the lmp-cs14 write-up's Q1). Taking the servers off the default bridge, or a
firewall for the containers, was put to Chris and left for later: "No, we are OK for now. But let us document this and
we will talk about firewalls for the docker container later." (form `linuxai01-1205-f599`, answer 4.) KSP Co-op still
runs the image without lmp-cs14, so it still does the NAT check at start.

## History

| When | What |
| --- | --- |
| 2026-12-06 09:00 AM | KSP Career (08:59) and KSP Co-op (09:00, both players off, 11 vessels) on `lmp-runner:r1`: every server on release r1; both Macs and the master joined on r1. |
| 2026-12-06 08:50 AM | Release r1: KSP Linux test on `lmp-runner:r1`, our master server on `lmp-master:r1` (both `ca602ccf`); every server's `Description` set (clears the start warning; takes effect at each restart). KSP Co-op and KSP Career move to r1 in the shutdown window. |
| 2026-12-06 07:31 AM | Our own master server `lmp-master` started (lmp-cs18, Chris, form `linuxai01-1206-a91c` Q1); KSP Linux test moved to `lmp-runner:cs18` after a backup and registers with it (`CustomMasterServer`, `RegisterWithMasterServer` true, `AdvertisedAddress` the LAN address and 8801), listed at the LAN address. |
| 2026-12-06 06:49 AM | KSP Co-op moved to `lmp-runner:cs17` (Chris, form `linuxai01-1206-b4e1` Q3) with both players off, after a backup (`backups/manual/coop-before-cs17-20261206-0649.tar.gz`, 11 vessels); its address on `ksp-lmp-test` kept (the master's entry); the old container kept as `lmp-coop-old` (stopped). This also brings lmp-cs14 (no call home) to Co-op: the NAT check is now skipped there. |
| 2026-12-06 06:48 AM | KSP Linux test moved to `lmp-runner:cs17` (Chris, form `linuxai01-1206-b4e1` Q2), after a backup (`backups/manual/test-before-cs17-20261206-0644.tar.gz`); the image must be built with `LMP_UID=1001` (the folders' owner; the default 1000 cannot read them). The old container kept as `lmp-test-cs14-old` (stopped). |
| 2026-12-05 11:30 PM | Written: the three servers (KSP Career new on 8802; the test server moved to `lmp-runner:cs14`), joining from a Mac, and the route out left open on Chris's word. |
