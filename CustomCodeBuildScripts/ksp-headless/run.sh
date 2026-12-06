#!/usr/bin/env bash
#=====================================================================================\
# Project: KSP AI Bridge (fork)
#    Repo: ksp-ai-bridge
#    File: CustomCodeBuildScripts/ksp-headless/run.sh
# Version: 1.5.0
# Changed: 2026-12-06 8:57:00 AM PST
#+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
# Notes:
#   Starts and stops the headless master KSP the same way every time (cs36 sec. 3),
#   and keeps each run in a folder of its own: runs/<YYYYMMDD-HHMM>/ under $KSPH
#   (default /opt/ksp/ksp-headless, the Linux machine's game folder),
#   outside every repository (an LMP client's log can hold the server's address).
#
#   A run folder holds: manifest.txt (manifest.sh at the start), command.txt, stats.txt
#   (docker stats samples), and at the stop Player.log, KSP.log and exit.txt (exit
#   code and OOMKilled). It never copies LunaMultiplayer/Data/ or bridge.json.
#   A run that ended without run.sh stop (the --minutes timeout, a crash, a reboot)
#   is closed the same way at the next start, before anything is removed, so the run
#   that died keeps its logs and its exit and OOM state.
#
#   The container: name ksp-m0, the ksp-headless-test:m0 image, run as the calling
#   user (files stay the user's), HOME=/tmp, --init, 4 CPUs, 12 GB, -batchmode -nographics,
#   stopped by timeout after --minutes (0: no limit, for the master). Network: none by default; --network NAME for
#   the Docker network shared with an LMP server (ksp-lmp-test: internal, no internet).
#   The bridge is reached from a second container on --network container:ksp-m0.
#
#   Usage:
#     KSPH=/opt/ksp/ksp-headless CustomCodeBuildScripts/ksp-headless/run.sh start [--network ksp-lmp-test] [--minutes 60|0]
#     .../run.sh stats     # append one CPU and memory sample to the current run
#     .../run.sh stop      # stop (30 s grace), keep the logs, record the exit
#     .../run.sh status    # the master's state and run folder, every LMP server container
#                          (state, image, port, players) and what our master server lists
#     .../run.sh logs [N] [--server CONTAINER]   # for debugging: the game's state, its
#                          last N (40) LMP and bridge lines, its errors and exceptions,
#                          and the LMP server's last lines (default lmp-coop)
#   Exit status: 0; 1 on a wrong argument, a container already running, or none.
#-------------------------------------------------------------------------------------/
set -euo pipefail

KSPH="${KSPH:-/opt/ksp/ksp-headless}"
GAME="$KSPH/KSP"
RUNS="$KSPH/runs"
NAME=ksp-m0
IMAGE=ksp-headless-test:m0
HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
CURRENT="$RUNS/current"

# Function die - Print an error and stop
die() { echo "run.sh: $*" >&2; exit 1; }

# Function running - True while the container runs
running() { [ "$(docker inspect -f '{{.State.Running}}' "$NAME" 2>/dev/null)" = true ]; }

# Function sample - Append one docker stats line to the current run
sample() {
    [ -L "$CURRENT" ] || die "no current run"
    printf '%s %s\n' "$(date '+%H:%M:%S')" \
        "$(docker stats --no-stream --format 'cpu={{.CPUPerc}} mem={{.MemUsage}}' "$NAME")" >> "$CURRENT/stats.txt"
    tail -1 "$CURRENT/stats.txt"
}

# Function close_run - Record the current run's exit and keep its logs (once)
close_run() {
    [ -L "$CURRENT" ] || return 0
    [ -f "$CURRENT/exit.txt" ] && return 0
    docker inspect -f 'exit={{.State.ExitCode}} oom={{.State.OOMKilled}} finished={{.State.FinishedAt}}' "$NAME" > "$CURRENT/exit.txt" 2>&1 || echo "exit=unknown (no container)" > "$CURRENT/exit.txt"
    cp "$GAME/Player-m0.log" "$CURRENT/Player.log" 2>/dev/null || true
    cp "$GAME/KSP.log" "$CURRENT/KSP.log" 2>/dev/null || true
    chmod 600 "$CURRENT"/* 2>/dev/null || true
}

cmd="${1:-}"; shift || true
case "$cmd" in
  start)
    net=none; minutes=60
    while [ $# -gt 0 ]; do
        case "$1" in
            --network) net="${2:?}"; shift 2 ;;
            --minutes) minutes="${2:?}"; shift 2 ;;
            *) die "unknown option $1" ;;
        esac
    done
    [ -x "$GAME/KSP.x86_64" ] || die "no game at $GAME"
    running && die "$NAME is already running (run.sh stop first)"
    if [ -L "$CURRENT" ] && [ ! -f "$CURRENT/exit.txt" ]; then
        close_run; echo "closed the previous run: $(cat "$CURRENT/exit.txt"); logs in $(readlink "$CURRENT")"
    fi
    docker rm "$NAME" >/dev/null 2>&1 || true
    run="$RUNS/$(date '+%Y%m%d-%H%M')"
    mkdir -p "$run"; chmod 700 "$RUNS" "$run"
    # The previous run's logs were copied at its stop; start the new ones empty.
    rm -f "$GAME/Player-m0.log" "$GAME/KSP.log"
    "$HERE/manifest.sh" "$GAME" > "$run/manifest.txt"
    case "$minutes" in ''|*[!0-9]*) die "--minutes takes a whole number (0: no limit)" ;; esac
    limit=(timeout "$((minutes * 60))")
    [ "$minutes" -eq 0 ] && limit=()
    args=(docker run -d --init --name "$NAME" --user "$(id -u):$(id -g)" -e HOME=/tmp
          --cpus 4 --memory 12g --network "$net" -v "$GAME":/ksp "$IMAGE"
          "${limit[@]}" /ksp/KSP.x86_64 -batchmode -nographics -logFile /ksp/Player-m0.log)
    printf '%q ' "${args[@]}" > "$run/command.txt"; echo >> "$run/command.txt"
    "${args[@]}" >/dev/null
    ln -sfn "$run" "$CURRENT"
    if [ "$minutes" -eq 0 ]; then until="no time limit"; else until="stops itself after $minutes min"; fi
    echo "started $NAME (network $net, $until); run folder $run"
    ;;
  stats)
    running || die "$NAME is not running"
    sample
    ;;
  stop)
    [ -L "$CURRENT" ] || die "no current run"
    running && { sample >/dev/null || true; docker stop -t 30 "$NAME" >/dev/null; }
    rm -f "$CURRENT/exit.txt"; close_run
    echo "stopped: $(cat "$CURRENT/exit.txt"); logs in $(readlink "$CURRENT")"
    ;;
  status)
    echo "$NAME: $(docker inspect -f '{{.State.Status}}' "$NAME" 2>/dev/null || echo none)"
    if [ -L "$CURRENT" ]; then echo "run folder: $(readlink "$CURRENT")"; else echo "run folder: none yet"; fi
    if [ -f "$GAME/KSP.log" ]; then
        echo "LMP:    $(grep -m1 -oE 'LMP [0-9][^ ]*( \([^)]*\), built [^,]*, commit [0-9a-f+changes]*)?' "$GAME/KSP.log" || echo '?')"
        echo "bridge: $(grep -m1 -oE 'v[0-9.]+ \(fork [^)]*\)' "$GAME/KSP.log" || grep -m1 -oE '\[AIBridge\] v[0-9.]+' "$GAME/KSP.log" || echo '?')"
    fi
    echo
    echo "LMP containers (lmp-*):"
    printf '  %-20s %-9s %-18s %-7s %s\n' NAME STATE IMAGE PORT PLAYERS
    for c in $(docker ps -a --format '{{.Names}}' | grep '^lmp-' | grep -v -- '-old$' | sort); do
        st=$(docker inspect -f '{{.State.Status}}' "$c"); img=$(docker inspect -f '{{.Config.Image}}' "$c")
        port=$(docker port "$c" 2>/dev/null | grep -m1 '127.0.0.1' | sed 's/.*://' || true)
        pl=""
        [ "$st" = running ] && pl=$(docker logs --tail 20000 "$c" 2>&1 | grep 'Online Players' | tail -1 | sed 's/.*Online Players: //' || true)
        printf '  %-20s %-9s %-18s %-7s %s\n' "$c" "$st" "$img" "${port:--}" "${pl:-no player line logged}"
    done
    old=$(docker ps -a --format '{{.Names}}' | grep -- '-old$' | sort | tr '\n' ' ' || true)
    [ -n "$old" ] && echo "  kept, stopped: $old"
    echo
    echo "Our master server lists (http://127.0.0.1:8701/json):"
    if json=$(curl -s --max-time 3 http://127.0.0.1:8701/json); then
        printf '%s' "$json" | python3 -c 'import json,sys
servers=json.load(sys.stdin)
for x in servers: print("  %-18s %-22s players %s/%s  LMP %s" % (x["ServerName"], x["ExternalEndpoint"], x["PlayerCount"], x["MaxPlayers"], x["Version"]))
servers or print("  (none)")' 
    else
        echo "  not reachable (container lmp-master down?)"
    fi
    ;;
  logs)
    # The live logs while running, else the current run's copies.
    n=40; server=lmp-coop
    while [ $# -gt 0 ]; do
        case "$1" in
            --server) server="${2:?}"; shift 2 ;;
            *[!0-9]*) die "logs: unknown argument $1" ;;
            *) n="$1"; shift ;;
        esac
    done
    klog="$GAME/KSP.log"; plog="$GAME/Player-m0.log"
    if ! running && [ -L "$CURRENT" ]; then klog="$CURRENT/KSP.log"; plog="$CURRENT/Player.log"; fi
    echo "== $NAME: $(docker inspect -f '{{.State.Status}} since {{.State.StartedAt}}' "$NAME" 2>/dev/null || echo none)"
    [ -L "$CURRENT" ] && echo "   run folder: $(readlink "$CURRENT")"
    [ -f "$klog" ] || die "no KSP.log at $klog"
    echo "   KSP.log last written $(date -r "$klog" '+%H:%M:%S'), $(wc -l < "$klog") lines; scene: $(grep -oE 'Scene Change : From [A-Z]+ to [A-Z]+' "$klog" | tail -1)"
    echo "   last heartbeat: $(grep -F '[HEARTBEAT]' "$klog" | tail -1 | cut -c1-160)"
    echo "== last $n LMP and bridge lines (heartbeats left out)"
    grep -E '\[(LMP|AIBridge)\]' "$klog" | grep -vF '[HEARTBEAT]' | tail -n "$n" | cut -c1-220
    echo "== errors and exceptions: $(grep -cE '\[(ERR|EXC)' "$klog") in KSP.log; the last 10"
    grep -E '\[(ERR|EXC)' "$klog" | tail -n 10 | cut -c1-220
    if [ -f "$plog" ]; then
        echo "== Player.log: native crashes and out-of-memory"
        grep -nE 'Native Crash|Got a SIG|Stacktrace:|OutOfMemory' "$plog" | tail -n 5 || echo "   none"
    fi
    echo "== $server: last 15 lines"
    docker logs --tail 15 "$server" 2>&1 | cut -c1-200 || echo "   no container $server"
    ;;
  *)
    die "usage: run.sh start [--network NAME] [--minutes N] | stats | stop | status | logs [N] [--server C]"
    ;;
esac

#=====================================================================================\
# Change Log (oldest first; add new entries at the end)
#+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
# 2026-12-05 - 1.0.0: First version, cs36 S1 (Chris: "Do we have a write up and cs for
#              the ksp client in docker headless to keep all the files and runs in
#              sync?"), with what M0 and the first join taught: run as the calling
#              user, HOME=/tmp, and a network shared only with the test server.
# 2026-12-05 - 1.1.0: a run that died without stop keeps its logs and exit (closed at
#              the next start); KSPH defaults to /opt/ksp/ksp-headless; --init
#              (Developer1's review).
# 2026-12-06 - 1.2.0: --minutes 0 runs without a time limit (Chris, form
#              linuxai01-1206-b4e1 Q4: the master stopped at its 4-hour limit).
# 2026-12-06 - 1.3.0: logs, for agents debugging the master (Chris, form
#              linuxai01-1206-a91c Q2): its state, LMP and bridge lines, errors,
#              native crashes, and the LMP server's last lines.
# 2026-12-06 - 1.4.0: status also lists every LMP server container and what our
#              master server (lmp-cs18) lists (Chris: "does it list all of the servers").
# 2026-12-06 - 1.5.0: status shows the master's LMP and bridge builds, release included
#              (Chris: the R1 releases "seen clearly ... in all of the logging and
#              startup scripts").
#-------------------------------------------------------------------------------------/
