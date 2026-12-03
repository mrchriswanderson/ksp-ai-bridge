#!/usr/bin/env bash
#=====================================================================================\
# Project: KSP AI Bridge (fork)
#    Repo: ksp-ai-bridge
#    File: CustomCodeBuildScripts/upstream-check.sh
# Version: 1.0.1
# Changed: 2026-12-03 7:14:38 AM PST
#+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
# Notes:
#   The regular check of upstream (IshiakiZ/ksp-ai-bridge) against this checkout. Run it at
#   the start of every session and before an upstream merge. It answers three questions:
#     1. Code: is upstream's main in our history, or has upstream released or committed more?
#        Is the upstream remote there, and unable to push?
#     2. Wiki: is wiki-orig/ upstream's latest wiki, fixed (CustomCodeBuildScripts/wiki_sync.py)?
#        (wiki/ is our wiki, edited to match our build; it is not checked here.)
#     3. Issues and pull requests: is there one upstream that CustomCodeDoc/upstream-tracking.md
#        does not know of, or one it watches that has closed?
#   Read-only: it changes nothing, and reads GitHub without signing in (one API call). A few
#   seconds. What to do about each WARN: CustomCodeDoc/session-start-and-checkpoint.md sec. 1.
#
#   Usage:
#     CustomCodeBuildScripts/upstream-check.sh            # every line
#     CustomCodeBuildScripts/upstream-check.sh --brief    # only the WARN and FAIL lines
#     CustomCodeBuildScripts/upstream-check.sh --help | --version
#
#   Exit status: 0 = no FAIL (a WARN is something to act on); 1 = a FAIL; 2 = a bad option.
#-------------------------------------------------------------------------------------/
set -u

VERSION="1.0.1"
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
UPSTREAM_URL="https://github.com/IshiakiZ/ksp-ai-bridge.git"
API_URL="https://api.github.com/repos/IshiakiZ/ksp-ai-bridge"
LEDGER="$ROOT/CustomCodeDoc/upstream-tracking.md"
BRIEF=0
PASS=0; WARN=0; FAIL=0; INFO=0

# Function emit - Print one result line, unless --brief hides it, and count it
emit() {
  local level="$1"; shift
  case "$level" in
    PASS) PASS=$((PASS + 1)) ;; WARN) WARN=$((WARN + 1)) ;; FAIL) FAIL=$((FAIL + 1)) ;; INFO) INFO=$((INFO + 1)) ;;
  esac
  if [ "$BRIEF" = 1 ] && { [ "$level" = PASS ] || [ "$level" = INFO ]; }; then return 0; fi
  printf '%-5s %s\n' "$level" "$*"
}

# Function print_help - Print this file's Notes: the header is the help
print_help() {
  awk '/^# Notes:/{on=1; next} /^#---/{if(on) exit} on{sub(/^#   ?/, ""); sub(/^#$/, ""); print}' "$0"
}

# Function check_code - Compare upstream's main and newest release with our history and remote
check_code() {
  local refs main_sha newest push
  if ! refs="$(GIT_TERMINAL_PROMPT=0 git ls-remote "$UPSTREAM_URL" refs/heads/main 'refs/tags/v*' 2>&1)"; then
    emit FAIL "code: could not read $UPSTREAM_URL: $(printf '%s' "$refs" | tail -1)"
    return
  fi
  main_sha="$(printf '%s\n' "$refs" | awk '$2 == "refs/heads/main" {print $1}')"
  newest="$(printf '%s\n' "$refs" | awk '$2 ~ /^refs\/tags\/v[0-9.]+$/ {sub("refs/tags/", "", $2); print $2}' | sort -V | tail -1)"
  if [ -z "$main_sha" ]; then
    emit FAIL "code: upstream has no main branch any more"
  elif git -C "$ROOT" cat-file -e "${main_sha}^{commit}" 2>/dev/null && git -C "$ROOT" merge-base --is-ancestor "$main_sha" HEAD; then
    emit PASS "code: upstream's main (${main_sha:0:7}, newest release ${newest:-none}) is in our history"
  else
    emit WARN "code: upstream's main (${main_sha:0:7}, newest release ${newest:-none}) is not in our history: upstream has moved -- CustomCodeDoc/upstream-merge-and-review.md"
  fi
  if [ -n "$newest" ] && ! git -C "$ROOT" rev-parse -q --verify "refs/tags/$newest" >/dev/null; then
    emit INFO "code: tag $newest is not fetched here (git fetch upstream --tags)"
  fi
  if ! push="$(git -C "$ROOT" remote get-url --push upstream 2>/dev/null)"; then
    emit WARN "code: no upstream remote -- session-start-and-checkpoint sec. 1 step 4"
  elif [ "$push" != DISABLE ]; then
    emit WARN "code: the upstream remote can push ($push): git remote set-url --push upstream DISABLE"
  else
    emit PASS "code: the upstream remote is fetch-only"
  fi
}

# Function check_wiki - Run wiki_sync.py check and fold its lines into this report
check_wiki() {
  local output status level rest
  output="$(python3 "$ROOT/CustomCodeBuildScripts/wiki_sync.py" check 2>&1)"; status=$?
  while IFS= read -r line; do
    level="${line%% *}"; rest="${line#"$level"}"; rest="${rest#"${rest%%[! ]*}"}"
    case "$level" in
      PASS|WARN|FAIL|INFO) emit "$level" "wiki: $rest" ;;
    esac
  done <<< "$output"
  if [ "$status" -ge 2 ] && ! printf '%s\n' "$output" | grep -q '^FAIL'; then
    emit FAIL "wiki: wiki_sync.py stopped: $(printf '%s' "$output" | tail -1)"
  fi
}

# Function check_items - Compare upstream's issues and pull requests with the ledger
check_items() {
  local json
  if ! json="$(curl -fsS -m 20 "$API_URL/issues?state=all&per_page=100" 2>&1)"; then
    emit WARN "items: could not read upstream's issues and pull requests: $(printf '%s' "$json" | tail -1)"
    return
  fi
  while IFS= read -r line; do
    emit "${line%% *}" "items: ${line#* }"
  done < <(printf '%s' "$json" | python3 -I -c '
import json, re, sys
ledger = open(sys.argv[1]).read()
for item in json.load(sys.stdin):
    n, kind = item["number"], "pull request" if "pull_request" in item else "issue"
    ref = "IshiakiZ/ksp-ai-bridge#%d" % n
    row = next((l for l in ledger.split("\n") if l.startswith("|") and re.search(re.escape(ref) + r"\b", l)), None)
    merged = (item.get("pull_request") or {}).get("merged_at")
    state = "merged" if merged else item["state"]
    title = item["title"][:90]
    if row is None and item["state"] == "open":
        print("WARN %s %s is open and not in upstream-tracking.md -- add a row: %s" % (kind, ref, title))
    elif row is not None and item["state"] == "closed" and re.search(r"`(WATCHING|FILED)`", row):
        print("WARN %s %s is now %s; its row still says open -- update it: %s" % (kind, ref, state, title))
    elif row is not None:
        print("INFO %s %s (%s) is in the ledger: %s" % (kind, ref, state, title))
' "$LEDGER")
  emit PASS "items: upstream's issues and pull requests read"
}

case "${1:-}" in
  "") ;;
  --brief) BRIEF=1 ;;
  --help|-h) print_help; exit 0 ;;
  --version) echo "upstream-check.sh $VERSION"; exit 0 ;;
  *) echo "Error: unknown option: $1 (try --help)" >&2; exit 2 ;;
esac
[ $# -le 1 ] || { echo "Error: one option at most (try --help)" >&2; exit 2; }

check_code
check_wiki
check_items
echo "Total: PASS $PASS, WARN $WARN, FAIL $FAIL, INFO $INFO"
[ "$FAIL" -eq 0 ]
#=====================================================================================\
# Change Log (oldest first; add new entries at the end)
#+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
# 2026-12-01 - 1.0.0: First version (Chris: "make sure that we keep the wiki up to date and
#              check regularly for any changes, as we should the upstream code").
# 2026-12-03 - 1.0.1: The wiki check is of wiki-orig/, upstream's copy; wiki/ is our wiki (Chris:
#              "The wiki-orig is just for comparing and reviewing"). Notes only; the code unchanged.
#-------------------------------------------------------------------------------------/
