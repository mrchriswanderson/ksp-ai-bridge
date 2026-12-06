#!/usr/bin/env bash
#=====================================================================================\
# Project: KSP AI Bridge (fork)
#    Repo: ksp-ai-bridge
#    File: CustomCodeBuildScripts/ksp-brew/setup.sh
# Version: 1.0.0
# Changed: 2026-12-05 6:07:17 PM PST
#+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
# Notes:
#   Installs (or repairs) the KSP-only Homebrew at /opt/ksp/brew on the Linux
#   development machine: clones Homebrew into /opt/ksp/brew/Homebrew, links
#   /opt/ksp/brew/bin/brew, copies ksp-brew.env and the Brewfile into
#   /opt/ksp/brew/etc/ (an existing Brewfile is kept), adds the "# >>> ksp-brew >>>"
#   block to ~/.bashrc once, and runs the first brew update.
#   Run as the ksp user; no sudo. Safe to re-run. The prefix is mode 700: only its
#   owner can use it. Never run brew as root.
#   Reference: CustomCodeDoc/reference/linux-dev-machine.md
#
#   Usage:
#     CustomCodeBuildScripts/ksp-brew/setup.sh             # install or repair
#     KSP_BREW=/other/prefix CustomCodeBuildScripts/ksp-brew/setup.sh
#   Exit status: 0 when brew answers; non-zero on the first failing step.
#-------------------------------------------------------------------------------------/
set -euo pipefail

KSP_BREW="${KSP_BREW:-/opt/ksp/brew}"
HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
BASHRC="$HOME/.bashrc"
MARK_BEGIN="# >>> ksp-brew >>>"
MARK_END="# <<< ksp-brew <<<"

[ "$(id -u)" -ne 0 ] || { echo "Run as the ksp user, not root." >&2; exit 1; }

umask 077
mkdir -p "$KSP_BREW"
chmod 700 "$KSP_BREW"   # only the owner can enter, read or write

if [ ! -d "$KSP_BREW/Homebrew/.git" ]; then
    echo "Cloning Homebrew into $KSP_BREW/Homebrew"
    git clone --depth=1 https://github.com/Homebrew/brew "$KSP_BREW/Homebrew"
fi

mkdir -p "$KSP_BREW"/{bin,etc,var/cache,var/log,var/tmp}
ln -sfn ../Homebrew/bin/brew "$KSP_BREW/bin/brew"

install -m 600 "$HERE/ksp-brew.env" "$KSP_BREW/etc/ksp-brew.env"
[ -f "$KSP_BREW/etc/Brewfile" ] || install -m 600 "$HERE/Brewfile" "$KSP_BREW/etc/Brewfile"

if ! grep -qF "$MARK_BEGIN" "$BASHRC" 2>/dev/null; then
    cat >> "$BASHRC" <<RC

$MARK_BEGIN
[ -f "$KSP_BREW/etc/ksp-brew.env" ] && . "$KSP_BREW/etc/ksp-brew.env"
$MARK_END
RC
    echo "Added ksp-brew to $BASHRC"
fi

# shellcheck disable=SC1091
. "$KSP_BREW/etc/ksp-brew.env"
brew update --force --quiet
brew --version
echo "Prefix: $(brew --prefix)   Repository: $(brew --repository)"

#=====================================================================================\
# Change Log (oldest first; add new entries at the end)
#+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
# 2026-12-05 - 1.0.0: First version (Chris: "get our own installation of Brew for KSP
#              ... I prefer only this user to have access to the files in the Brew
#              directory ... does not pollute the rest of the environment").
#-------------------------------------------------------------------------------------/
