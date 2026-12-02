#!/usr/bin/env python3
#=====================================================================================\
# Project: KSP AI Bridge (fork)
#    Repo: ksp-ai-bridge
#    File: CustomCodeBuildScripts/bridge_check.py
# Version: 1.0.0
# Changed: 2026-12-02 08:40:00 AM PST
#+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
# Notes:
#   The read-only checks of our change sets (cs02 contracts, cs03 research and world firsts).
#   Offline: each change set's FORK markers are all in upstream's files, the two Python
#   files compile, and the MCP server lists our tools. Against the running game (when the
#   bridge answers): the replies of status, contracts, research and milestones have their
#   fields and agree with themselves (each "next" node's parents are researched; nothing is
#   both researched and next; ids are unique; no world is both reached and not).
#   It calls only those four commands, which change nothing; the bridge's token is read
#   from the game's bridge.json and never printed. Run it after every hot reload and every
#   upstream merge (cs03 sec. 3.1). Anything that changes a save is tried by hand.
#
#   Usage:
#     python3 CustomCodeBuildScripts/bridge_check.py              # offline, then the game if it answers
#     python3 CustomCodeBuildScripts/bridge_check.py --offline    # offline only
#     python3 CustomCodeBuildScripts/bridge_check.py --help | --version
#   Exit status: 0 = no FAIL (a WARN is something to look at); 1 = a FAIL; 2 = a bad option.
#   FORK: cs03 -- CustomCodeDoc/change-sets/cs03-research-and-milestones.md
#-------------------------------------------------------------------------------------/
import json
import os
import subprocess
import sys
import urllib.error
import urllib.request

VERSION = "1.0.0"
ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
KSP_DIR = os.environ.get("KSP_DIR") or os.path.expanduser(
    "~/Library/Application Support/Steam/steamapps/common/Kerbal Space Program")

# Each change set's markers in upstream's files, as its document's sec. 4 counts them.
MARKERS = {
    "cs02": (5, ["src/AIBridge/Api/Registry.cs", "mcp/ksp_mcp.py", "mcp/ksp_local.py"]),
    "cs03": (6, ["src/AIBridge/Api/Registry.cs", "mcp/ksp_mcp.py", "mcp/ksp_local.py"]),
}
OUR_TOOLS = ["ksp_contracts", "ksp_research", "ksp_milestones"]
READ_ONLY = {"status", "contracts", "research", "milestones"}

counts = {"PASS": 0, "WARN": 0, "FAIL": 0}


def report(level, name, detail=""):
    counts[level] += 1
    print(f"{level:4}  {name}" + (f": {detail}" if detail else ""))


def offline():
    for cs, (want, files) in MARKERS.items():
        found = sum(open(os.path.join(ROOT, f), encoding="utf-8").read().count(f"FORK: {cs}") for f in files)
        report("PASS" if found == want else "FAIL", f"{cs} markers", f"{found} of {want}")
    for f in ("mcp/ksp_mcp.py", "mcp/ksp_local.py"):
        try:
            path = os.path.join(ROOT, f)
            compile(open(path, encoding="utf-8").read(), path, "exec")   # (writes nothing, unlike py_compile)
            report("PASS", f"{f} compiles")
        except SyntaxError as e:
            report("FAIL", f"{f} compiles", f"line {e.lineno}: {e.msg}")
    out = subprocess.run([sys.executable, os.path.join(ROOT, "mcp/ksp_mcp.py"), "tools"],
                         capture_output=True, text=True, timeout=60).stdout
    listed = {line.split()[0] for line in out.splitlines() if line.startswith("ksp_")}
    missing = [t for t in OUR_TOOLS if t not in listed]
    report("FAIL" if missing else "PASS", "MCP tools", ("missing " + ", ".join(missing)) if missing
           else f"{len(listed)} listed, ours among them")


def call(method, params=None):
    """One read-only bridge command; (ok, result or error text). Never anything that changes the game."""
    assert method in READ_ONLY, method
    with open(os.path.join(KSP_DIR, "GameData/AIBridge/PluginData/bridge.json")) as f:
        info = json.load(f)
    body = json.dumps({"method": method, "params": params or {}, "timeout": 20}).encode()
    req = urllib.request.Request(f"http://127.0.0.1:{info['port']}/rpc", data=body,
                                 headers={"Content-Type": "application/json", "X-AIBridge-Token": info["token"]})
    with urllib.request.urlopen(req, timeout=30) as resp:
        out = json.loads(resp.read())
    return (True, out.get("result")) if out.get("ok") else (False, out.get("error", "no reply"))


def fields(name, obj, keys):
    lost = [k for k in keys if not isinstance(obj, dict) or k not in obj]
    report("FAIL" if lost else "PASS", name, ("missing " + ", ".join(lost)) if lost else "fields present")
    return not lost


def unknown(text):
    return "unknown" in text.lower() and "method" in text.lower() or "no such" in text.lower()


def live():
    try:
        ok, status = call("status")
    except (OSError, urllib.error.URLError, ValueError) as e:
        report("WARN", "the game", f"the bridge does not answer ({e.__class__.__name__}); live checks skipped")
        return
    if not ok or not fields("status", status, ["scene", "game_mode", "save"]):
        return
    mode = status["game_mode"]
    print(f"INFO  the game: save {status['save']}, {mode}, scene {status['scene']}")

    if mode == "career":
        ok, c = call("contracts")
        if not ok:
            report("FAIL", "contracts", c)
        elif fields("contracts", c, ["active", "offered", "active_count", "active_limit", "funds"]):
            ids = [x["id"] for x in c["active"] + c["offered"]]
            report("PASS" if len(ids) == len(set(ids)) else "FAIL", "contracts: ids unique", f"{len(ids)} contracts")
            limit = c["active_limit"]
            report("PASS" if limit is None or c["active_count"] <= limit else "WARN", "contracts: active within the limit",
                   f"{c['active_count']} of {limit}")
            lost = [x["id"] for x in c["active"] + c["offered"] if not isinstance(x.get("objectives"), list)]
            report("FAIL" if lost else "PASS", "contracts: each has objectives", ", ".join(lost))

    if mode not in ("career", "science"):
        for method in ("research", "milestones"):
            ok, r = call(method)
            report("PASS" if not ok and not unknown(r) else "FAIL", f"{method} refused in a {mode} game", r if ok else "")
        return

    ok, r = call("research", {"all": True})
    if not ok:
        report("WARN" if unknown(r) else "FAIL", "research", r + (" (the running build is older than cs03: hot-swap first)" if unknown(r) else ""))
    elif fields("research", r, ["science", "researched", "next", "all", "parts_come_with_research"]):
        researched = set(r["researched"])
        nxt = {n["id"] for n in r["next"]}
        both = researched & nxt
        report("FAIL" if both else "PASS", "research: nothing both researched and next", ", ".join(sorted(both)))
        states = {n["id"]: n["state"] for n in r["all"]}
        wrong = [i for i, s in states.items() if (s == "researched") != (i in researched)]
        report("FAIL" if wrong else "PASS", "research: the full list agrees", ", ".join(wrong[:5]))
        bad = []
        for node in sorted(nxt):
            ok, full = call("research", {"id": node})
            if not ok:
                bad.append(f"{node}: {full}")
                continue
            done = [p["state"] == "researched" for p in full.get("parents", [])]
            if done and not (any(done) if full.get("any_parent_will_do") else all(done)):
                bad.append(node)
        report("FAIL" if bad else "PASS", "research: each next node's parents researched", "; ".join(bad) or f"{len(nxt)} next")
        if "to_buy" in r:
            stray = [p["name"] for p in r["to_buy"] if p.get("node") not in researched]
            report("FAIL" if stray else "PASS", "research: parts to buy are researched", ", ".join(stray) or f"{len(r['to_buy'])} to buy")
        if abs(r["science"] - status.get("science", r["science"])) > 0.15:
            report("WARN", "research: science agrees with status", f"{r['science']} and {status.get('science')}")

    ok, m = call("milestones")
    if not ok:
        report("WARN" if unknown(m) else "FAIL", "milestones", m + (" (the running build is older than cs03: hot-swap first)" if unknown(m) else ""))
    elif fields("milestones", m, ["done", "under_way", "open", "worlds", "not_reached"]):
        reached = {w["body"] for w in m["worlds"]}
        both = reached & set(m["not_reached"])
        report("FAIL" if both else "PASS", "milestones: no world both reached and not", ", ".join(sorted(both)) or
               f"{len(reached)} reached, {len(m['not_reached'])} not")


def main(argv):
    if argv and argv[0] in ("--help", "-h"):
        print(__doc__ or open(__file__).read().split("#-----")[0])
        return 0
    if argv and argv[0] == "--version":
        print(VERSION)
        return 0
    if argv and argv[0] != "--offline":
        print(f"unknown option: {argv[0]}", file=sys.stderr)
        return 2
    offline()
    if not argv:
        live()
    print(f"PASS {counts['PASS']}, WARN {counts['WARN']}, FAIL {counts['FAIL']}")
    return 1 if counts["FAIL"] else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
#=====================================================================================\
# Change Log (oldest first; add new entries at the end)
#+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
# 2026-12-02 - 1.0.0: First version, change set cs03 (Chris: "How are we writing tests for
#                     these changes?").
#-------------------------------------------------------------------------------------/
