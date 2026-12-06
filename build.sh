#!/bin/bash
# Build the AI Bridge plugin against the local KSP install.
#
#   ./build.sh            release build into GameData/AIBridge here, then install it into KSP
#   ./build.sh dev        hot-reload build: KSP picks it up while running (needs one KSP restart the first time)
#   ./build.sh check      compile only (both variants), install nothing
#   ./build.sh dist       build into GameData/ here without installing anything
#
# Needs the .NET SDK (`brew install dotnet`). Override the game location with KSP_DIR=/path/to/KSP.
set -euo pipefail

cd "$(dirname "$0")"
MODE="${1:-release}"
. tools/build/common.sh
GAMEDATA="$KSP_DIR/GameData/AIBridge"
# FORK: cs24 -- CustomCodeDoc/change-sets/cs24-ai-computer-part.md (the bridge's parts, src/Parts/, copied with the plugin; the game reads parts only at start)
copy_parts() {  # copy_parts <GameData/AIBridge folder>: says so only when something changed
  [ -d src/Parts ] || return 0
  if ! diff -rq src/Parts "$1/Parts" >/dev/null 2>&1; then
    mkdir -p "$1/Parts" && cp -R src/Parts/. "$1/Parts/"
    echo "parts copied into $1/Parts (the game reads parts only at start: restart KSP to load a change)"
  fi
}

# FORK: cs47 -- CustomCodeDoc/change-sets/cs47-mcp-launcher.md (the MCP tool code into GameData/AIBridge/mcp; each file renamed into place)
MCP_FILES="ksp_voice.py ksp_local.py voice_worker.py ksp_mcp_launcher.py ksp_mcp.py"   # ksp_mcp.py last: its helpers are new first
copy_mcp() {  # copy_mcp <GameData/AIBridge folder>: a session on ksp_mcp_launcher.py loads the new ksp_mcp.py by itself
  local f changed=""
  mkdir -p "$1/mcp"
  for f in $MCP_FILES; do
    cmp -s "mcp/$f" "$1/mcp/$f" && continue
    cp "mcp/$f" "$1/mcp/.$f.incoming" && mv -f "$1/mcp/.$f.incoming" "$1/mcp/$f"
    changed=1
  done
  [ -z "$changed" ] || echo "MCP tools copied into $1/mcp (sessions on ksp_mcp_launcher.py reload them within seconds)"
}

case "$MODE" in
  check)
    # Both variants: the development build has extra commands the release build leaves out.
    compile "$TMP/AIBridge.dll" "" src/AIBridge
    compile "$TMP/AIBridge.Dev.dll" "DEV" src/AIBridge
    echo "ok: compiles"
    ;;
  dev)
    STAMP="$(date +%Y%m%d%H%M%S)"
    compile "$TMP/AIBridge.Core.$STAMP.dll" "DEV" src/AIBridge
    mkdir -p "$GAMEDATA/PluginData/dev"
    rm -f "$GAMEDATA/AIBridge.dll"
    if [ ! -f "$GAMEDATA/AIBridgeDev.dll" ] || [ src/DevLoader/DevLoader.cs -nt "$GAMEDATA/AIBridgeDev.dll" ]; then
      compile "$TMP/AIBridgeDev.dll" "" src/DevLoader
      # FORK: cs47 -- a new file, renamed into place: a running game keeps the file it mapped (an overwrite in place crashed the master, 2026-12-06)
      cp "$TMP/AIBridgeDev.dll" "$GAMEDATA/.AIBridgeDev.dll.incoming" && mv -f "$GAMEDATA/.AIBridgeDev.dll.incoming" "$GAMEDATA/AIBridgeDev.dll"
      echo "installed dev loader (restart KSP once to pick it up)"
    fi
    # Keep only the two most recent hot-reload builds, then publish the new one atomically.
    { ls -1 "$GAMEDATA/PluginData/dev"/AIBridge.Core.*.bin 2>/dev/null || true; } | sort | sed '$d' | while IFS= read -r old; do rm -f "$old"; done
    cp "$TMP/AIBridge.Core.$STAMP.dll" "$GAMEDATA/PluginData/dev/.incoming"
    mv "$GAMEDATA/PluginData/dev/.incoming" "$GAMEDATA/PluginData/dev/AIBridge.Core.$STAMP.bin"
    copy_parts "$GAMEDATA"  # FORK: cs24 -- CustomCodeDoc/change-sets/cs24-ai-computer-part.md (inert in a running game)
    copy_mcp "$GAMEDATA"  # FORK: cs47 -- CustomCodeDoc/change-sets/cs47-mcp-launcher.md
    echo "ok: dev build $STAMP published"
    ;;
  release|dist)
    mkdir -p GameData/AIBridge
    compile "GameData/AIBridge/AIBridge.dll" "" src/AIBridge
    copy_parts GameData/AIBridge  # FORK: cs24 -- CustomCodeDoc/change-sets/cs24-ai-computer-part.md (so package.sh's zip carries them)
    copy_mcp GameData/AIBridge  # FORK: cs47 -- CustomCodeDoc/change-sets/cs47-mcp-launcher.md (package.sh's zip carries them)
    if [ "$MODE" = dist ]; then echo "ok: built into GameData/AIBridge"; exit 0; fi
    mkdir -p "$GAMEDATA"
    rm -f "$GAMEDATA/AIBridgeDev.dll"; rm -rf "$GAMEDATA/PluginData/dev"
    # FORK: cs47 -- a new file, renamed into place: Mono maps a loaded DLL, and an overwrite in place under a running game
    # aborted it at its next reflection call (the master, 2026-12-06 3:16 PM: metadata.c "idx < t->rows")
    cp GameData/AIBridge/AIBridge.dll "$GAMEDATA/.AIBridge.dll.incoming" && mv -f "$GAMEDATA/.AIBridge.dll.incoming" "$GAMEDATA/AIBridge.dll"
    copy_parts "$GAMEDATA"  # FORK: cs24 -- CustomCodeDoc/change-sets/cs24-ai-computer-part.md
    copy_mcp "$GAMEDATA"  # FORK: cs47 -- CustomCodeDoc/change-sets/cs47-mcp-launcher.md
    echo "ok: release build installed to $GAMEDATA (restart KSP to load it)"
    ;;
  *)
    echo "usage: ./build.sh [release|dev|check|dist]" >&2; exit 2
    ;;
esac
