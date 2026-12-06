#!/usr/bin/env bash
#=====================================================================================\
# Project: KSP AI Bridge (fork)
#    Repo: ksp-ai-bridge
#    File: CustomCodeBuildScripts/ksp-headless/manifest.sh
# Version: 1.2.0
# Changed: 2026-12-05 10:00:00 PM PST
#+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
# Notes:
#   Prints a manifest of what is installed in one KSP game, so two games can be
#   compared with diff (cs36 sec. 3): the master on the Linux machine against the
#   players' games on the Mac. It only reads, so it can run while the game plays.
#
#   It prints, in a fixed order:
#     build     the game's build id (buildID.txt); Squad/ is not hashed, the build
#               stands for it
#     terrain   settings.cfg's TERRAIN preset, as a value (LMP's server checks it;
#               settings.cfg itself differs per machine, so it is not hashed)
#     dt_limit  settings.cfg's PHYSICS_FRAME_DT_LIMIT, as a value (when LMP steps a
#               game's clock; the players' games differ on purpose)
#     folder    each folder in GameData/
#     file      SHA-256 and path (under GameData/) of every .dll, .bin and .cfg
#               outside Squad/ and SquadExpansion/, LunaMultiplayer/PartSync/*.xml, and
#               a development bridge's core (AIBridge/PluginData/dev/*.bin)
#     note      AIBridge/AIBridge.dll differs between any two builds (an embedded
#               build stamp): compare the bridge by bridge_build and commit instead
#
#   Never read, not even as a hash (they hold a token, a player id, saved servers,
#   a password or the player's own files): LunaMultiplayer/Data/, and everything in
#   AIBridge/PluginData/ but its dev/*.bin (bridge.json, talk.txt, the panel files).
#
#   Usage:
#     CustomCodeBuildScripts/ksp-headless/manifest.sh <KSP folder> > master.txt
#     diff mac-player1.txt master.txt          # the check: no output, same install
#   Works on Linux (sha256sum) and macOS (shasum). Exit status: 0, or 1 when the
#   folder holds no GameData/.
#-------------------------------------------------------------------------------------/
set -euo pipefail
export LC_ALL=C

KSP="${1:?usage: manifest.sh <KSP folder>}"
GD="$KSP/GameData"
[ -d "$GD" ] || { echo "manifest.sh: no GameData/ in $KSP" >&2; exit 1; }

# Function sha - SHA-256 of one file, the hash only
if command -v sha256sum >/dev/null 2>&1; then
    sha() { sha256sum "$1" | cut -d' ' -f1; }
else
    sha() { shasum -a 256 "$1" | cut -d' ' -f1; }
fi

build="$(sed -n 's/^build id = //p' "$KSP/buildID.txt" 2>/dev/null | head -1)"
echo "build   ${build:-unknown}"

terrain="$(awk '/^TERRAIN$/{t=1;next} t&&/preset =/{sub(/.*preset = /,"");print;exit}' "$KSP/settings.cfg" 2>/dev/null || true)"
echo "terrain ${terrain:-unknown}"

dtlimit="$(sed -n 's/^PHYSICS_FRAME_DT_LIMIT = //p' "$KSP/settings.cfg" 2>/dev/null | head -1)"
echo "dt_limit ${dtlimit:-unknown}"

for d in "$GD"/*/; do
    echo "folder  $(basename "$d")"
done

cd "$GD"
find . -type f \( -name '*.dll' -o -name '*.bin' -o -name '*.cfg' -o -path './LunaMultiplayer/PartSync/*.xml' \) \
     -not -path './Squad/*' -not -path './SquadExpansion/*' \
     -not -path './LunaMultiplayer/Data/*' -not -path './AIBridge/PluginData/*' \
     | sed 's#^\./##' | sort | while IFS= read -r f; do
    echo "file    $(sha "$f")  $f"
done
if [ -d ./AIBridge/PluginData/dev ]; then
    find ./AIBridge/PluginData/dev -maxdepth 1 -type f -name '*.bin' \
         | sed 's#^\./##' | sort | while IFS= read -r f; do
        echo "file    $(sha "$f")  $f"
    done
fi
echo "note    AIBridge/AIBridge.dll differs between any two builds: compare the bridge by bridge_build and commit"

#=====================================================================================\
# Change Log (oldest first; add new entries at the end)
#+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
# 2026-12-05 - 1.0.0: First version, cs36 S1 (Chris: "Do we have a write up and cs for
#              the ksp client in docker headless to keep all the files and runs in
#              sync?").
# 2026-12-05 - 1.1.0: a development bridge's core (PluginData/dev/*.bin) hashed, the
#              rest of PluginData still never read; a note that the bridge DLL
#              always differs (Developer1's review).
# 2026-12-05 - 1.2.0: PHYSICS_FRAME_DT_LIMIT printed as a value (Player2's review of
#              cs36, for tests T14 and T18).
#-------------------------------------------------------------------------------------/
