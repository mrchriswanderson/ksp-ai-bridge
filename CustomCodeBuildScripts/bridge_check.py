#!/usr/bin/env python3
#=====================================================================================\
# Project: KSP AI Bridge (fork)
#    Repo: ksp-ai-bridge
#    File: CustomCodeBuildScripts/bridge_check.py
# Version: 1.11.0
# Changed: 2026-12-02 06:02:26 PM PST
#+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
# Notes:
#   The read-only checks of our change sets (cs02 contracts, cs03 research and world firsts,
#   cs04 input locks and the game's log, cs05 the panel's look, cs06 the version in it,
#   cs07 the AI's status in color and the ship's under it, cs08 an AI still here, cs09 the
#   crew roster and hiring, cs10 the space centre's buildings and strategies, cs11 the
#   game's pre-flight checks, cs12 the tracking station and the map).
#   Offline: each change set's FORK markers are all in upstream's files, the two Python
#   files compile, the MCP server lists our tools, and each Markdown file's frontmatter
#   reads as YAML (no unquoted ": " or " #" in a value, no tab, no key twice, closed). Against the running game (when the
#   bridge answers): the replies of status, contracts, research, milestones, input_locks,
#   game_log, panel_look (asked with nothing, so it only reads), crew, buildings,
#   strategies and vessels have their
#   fields and agree with themselves (each "next" node's parents are researched; nothing is
#   both researched and next; ids are unique; no world is both reached and not).
#   It calls only those commands (and craft_info in the editor), which change nothing; the bridge's token is read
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
import re
import subprocess
import sys
import urllib.error
import urllib.request

VERSION = "1.11.0"
ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
KSP_DIR = os.environ.get("KSP_DIR") or os.path.expanduser(
    "~/Library/Application Support/Steam/steamapps/common/Kerbal Space Program")

# Each change set's markers in upstream's files, as its document's sec. 4 counts them.
MARKERS = {
    "cs02": (5, ["src/AIBridge/Api/Registry.cs", "mcp/ksp_mcp.py", "mcp/ksp_local.py"]),
    "cs03": (6, ["src/AIBridge/Api/Registry.cs", "mcp/ksp_mcp.py", "mcp/ksp_local.py"]),
    "cs04": (4, ["src/AIBridge/Api/Registry.cs", "mcp/ksp_mcp.py"]),
    "cs05": (17, ["src/AIBridge/Core/BridgeHost.cs", "src/AIBridge/Api/Registry.cs"]),
    "cs06": (1, ["src/AIBridge/Core/BridgeHost.cs"]),
    "cs07": (12, ["src/AIBridge/Core/BridgeHost.cs", "src/AIBridge/Api/Company.cs"]),
    "cs08": (4, ["src/AIBridge/Core/BridgeHost.cs", "src/AIBridge/Api/Registry.cs", "mcp/ksp_mcp.py"]),
    "cs09": (3, ["src/AIBridge/Api/Registry.cs", "mcp/ksp_mcp.py"]),
    "cs10": (3, ["src/AIBridge/Api/Registry.cs", "mcp/ksp_mcp.py"]),
    "cs11": (8, ["src/AIBridge/Api/EditorApi.cs", "mcp/ksp_mcp.py"]),
    "cs12": (6, ["src/AIBridge/Core/BridgeHost.cs", "src/AIBridge/Api/NavApi.cs", "src/AIBridge/Api/CameraApi.cs", "src/AIBridge/Api/Registry.cs", "mcp/ksp_mcp.py"]),
}
OUR_TOOLS = ["ksp_contracts", "ksp_research", "ksp_milestones", "ksp_debug", "ksp_crew", "ksp_space_center"]
READ_ONLY = {"status", "contracts", "research", "milestones", "input_locks", "game_log", "panel_look", "crew", "buildings", "strategies", "craft_info", "vessels"}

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
    frontmatter()


def frontmatter():
    """Each Markdown file's frontmatter reads as YAML, as VS Code reads it. What breaks it in our files: an unquoted
    value holding ": " or " #" (VS Code: "Nested mappings are not allowed in compact mappings"), a tab, a key twice,
    no closing ---. (A heuristic: the Python here has no YAML parser, and no pip installs.)"""
    bad, count = [], 0
    for root, dirs, files in os.walk(ROOT):
        dirs[:] = [d for d in dirs if d not in (".git", "node_modules", "bin", "obj")]
        for name in sorted(files):
            if not name.endswith(".md"):
                continue
            path = os.path.join(root, name)
            rel = os.path.relpath(path, ROOT)
            lines = open(path, encoding="utf-8").read().split("\n")
            if lines[0].strip() != "---":
                continue
            count += 1
            end = next((i for i in range(1, len(lines)) if lines[i].strip() in ("---", "...")), None)
            if end is None:
                bad.append(f"{rel}: no closing ---")
                continue
            seen = {}
            for n in range(1, end):
                line = lines[n]
                if "\t" in line:
                    bad.append(f"{rel}:{n + 1}: a tab")
                    continue
                m = re.match(r"^( *)([A-Za-z_][\w-]*):(?: +(.*))?$", line)
                if not m:
                    continue
                indent, key, value = len(m.group(1)), m.group(2), (m.group(3) or "").rstrip()
                for deeper in [k for k in seen if k > indent]:
                    del seen[deeper]
                if key in seen.setdefault(indent, set()):
                    bad.append(f"{rel}:{n + 1}: {key} twice")
                seen[indent].add(key)
                if value and value[0] not in "\"'|>[{&*!" and (": " in value or value.endswith(":") or " #" in value):
                    bad.append(f"{rel}:{n + 1}: {key}'s value holds an unquoted \": \" or \" #\"")
    report("FAIL" if bad else "PASS", "Markdown frontmatter reads as YAML", "; ".join(bad[:5]) or f"{count} files")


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
    if not ok or not fields("status", status, ["scene"]):
        return
    mode = status.get("game_mode")
    if status.get("save"):
        print(f"INFO  the game: save {status['save']}, {mode}, scene {status['scene']}")
    else:
        print(f"INFO  the game: no save loaded (scene {status['scene']}): the checks of a save are left out")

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

    ok, locks = call("input_locks")
    if not ok:
        report("WARN" if unknown(locks) else "FAIL", "input_locks", locks + (" (the running build is older than cs04: hot-swap first)" if unknown(locks) else ""))
    elif fields("input_locks", locks, ["count", "buildings_blocked", "blocked_by", "locks"]):
        report("PASS" if locks["count"] == len(locks["locks"]) else "FAIL", "input_locks: the count agrees", f"{locks['count']} locks")
        report("WARN" if locks["buildings_blocked"] else "PASS", "input_locks: the buildings are not blocked",
               ", ".join(locks["blocked_by"]) or "")
    ok, log = call("game_log", {"level": "error", "lines": 5})
    if not ok:
        report("WARN" if unknown(log) else "FAIL", "game_log", log + (" (the running build is older than cs04: hot-swap first)" if unknown(log) else ""))
    elif fields("game_log", log, ["source", "last_id", "lines"]):
        report("PASS" if log["lines"] == [] else "WARN", "game_log: no errors since the bridge started",
               "; ".join(l["text"][:80] for l in log["lines"]))

    ok, look = call("panel_look")      # (nothing asked: it only says what they are)
    if not ok:
        report("WARN" if unknown(look) else "FAIL", "panel_look", look + (" (the running build is older than cs05: hot-swap first)" if unknown(look) else ""))
    elif fields("panel_look", look, ["font", "bigger", "width", "height", "fonts"]):
        report("PASS" if "game" in look["fonts"] and look["font"] in look["fonts"] else "FAIL", "panel_look: the font is one offered",
               f"{look['font']}, bigger {look['bigger']}, {len(look['fonts'])} offered")
        if "middle" not in look or "buttons" not in look:
            report("WARN", "panel_look: middle and buttons", "not reported (the running build is older than PanelLook 1.7.0: hot-swap first)")
        else:
            report("PASS" if look["middle"] in ("everything", "no_game_news", "conversation") and look["buttons"] in ("game", "flat") else "FAIL",
                   "panel_look: middle and buttons are known choices", f"middle {look['middle']}, buttons {look['buttons']}")

    if not status.get("save"):
        return
    ok, ci = call("craft_info", {"parts": False})
    if ok:
        pf = ci.get("preflight")
        if isinstance(pf, dict) and "ok" in pf and "passed" in pf:
            found = [f"{x['test']}: {x['title']}" for x in pf.get("stops", []) + pf.get("warnings", [])]
            report("PASS", "craft_info: the pre-flight checks reported", f"from {pf.get('site')}: " + ("; ".join(found) or "all " + str(len(pf["passed"])) + " passed"))
        else:
            report("WARN" if pf is None else "FAIL", "craft_info: the pre-flight checks reported", str(pf) + (" (the running build is older than cs11: hot-swap first)" if pf is None else ""))
    ok, b = call("buildings")
    if not ok:
        report("WARN" if unknown(b) else "FAIL", "buildings", b + (" (the running build is older than cs10: hot-swap first)" if unknown(b) else ""))
    elif fields("buildings", b, ["manoeuvre_nodes", "buildings"]):
        bad = [x["key"] for x in b["buildings"] if not 1 <= x["level"] <= x["top_level"]]
        report("PASS" if len(b["buildings"]) == 9 and not bad else "FAIL", "buildings: nine, each level within its range",
               ", ".join(f"{x['key']} {x['level']}" for x in b["buildings"]))
        by = {x["key"]: x for x in b["buildings"]}
        want = by["mission_control"]["allows"].get("flight_planning") and by["tracking_station"]["allows"].get("patched_conics")
        report("PASS" if bool(want) == b["manoeuvre_nodes"] else "FAIL", "buildings: manoeuvre nodes agree with Mission Control and the Tracking Station",
               str(b["manoeuvre_nodes"]) + ("" if b["manoeuvre_nodes"] else f" (needs {b.get('manoeuvre_nodes_need')})"))
        if mode == "career" and "note" not in b:
            costless = [x["key"] for x in b["buildings"] if x["level"] < x["top_level"] and "upgrade_cost" not in x]
            report("FAIL" if costless else "PASS", "buildings: at the space centre, each upgrade has its cost",
                   ", ".join(costless) or ", ".join(f"{x['key']} {x['upgrade_cost']:,.0f}" for x in b["buildings"] if "upgrade_cost" in x))
    if mode == "career":
        ok, st = call("strategies")
        if not ok:
            report("WARN" if unknown(st) else "FAIL", "strategies", st + (" (the running build is older than cs10: hot-swap first)" if unknown(st) else ""))
        elif fields("strategies", st, ["active", "active_limit", "strategies"]):
            titles = [x["title"] for x in st["strategies"]]
            report("PASS" if len(titles) == len(set(titles)) and st["active"] == sum(1 for x in st["strategies"] if x["active"]) else "FAIL",
                   "strategies: titles unique, the active count agrees", f"{len(titles)} strategies, {st['active']} active of {st['active_limit']}")
            report("PASS" if st["active"] <= st["active_limit"] else "WARN", "strategies: active within the limit")
    ok, crew = call("crew")
    if not ok:
        report("WARN" if unknown(crew) else "FAIL", "crew", crew + (" (the running build is older than cs09: hot-swap first)" if unknown(crew) else ""))
    elif fields("crew", crew, ["active", "limit", "available", "next_hire_cost", "can_hire", "crew", "applicants"]):
        names = [k["name"] for k in crew["crew"] + crew["applicants"]]
        report("PASS" if len(names) == len(set(names)) else "FAIL", "crew: names unique", f"{len(crew['crew'])} crew, {len(crew['applicants'])} applicants")
        report("PASS" if crew["active"] == len(crew["crew"]) else "FAIL", "crew: the active count agrees", f"{crew['active']} active")
        free = sum(1 for k in crew["crew"] if k["status"] == "available" and "inactive_until_ut" not in k and k["role"] in crew["available"])
        report("PASS" if free == sum(crew["available"].values()) else "FAIL", "crew: the free count agrees", json.dumps(crew["available"]))
        report("PASS" if crew["limit"] is None or crew["active"] <= crew["limit"] else "WARN", "crew: active within the limit",
               f"{crew['active']} of {crew['limit']}, next hire {crew['next_hire_cost']}" + ("" if crew["can_hire"] else f" ({crew.get('why_not')})"))
    ok, vs = call("vessels")
    if not ok:
        report("WARN" if "no game" in vs.lower() else "FAIL", "vessels", vs)
    else:
        ids = [v["id"] for v in vs]
        report("PASS" if len(ids) == len(set(ids)) else "FAIL", "vessels: ids unique", f"{len(ids)} vessels")
        flown = [v for v in vs if v.get("situation") != "PRELAUNCH" and v.get("type") not in ("spaceobject", "flag")]
        lost = [v["name"] for v in flown if "launched" not in v]
        if flown and len(lost) == len(flown):
            report("WARN", "vessels: each launch's date and mission time", "none reported (the running build is older than cs12: hot-swap first)")
        else:
            report("FAIL" if lost else "PASS", "vessels: each launch's date and mission time", ", ".join(lost) or
                   "; ".join(f"{v['name']} {v['launched']}" + (f", {v['mission_time']}" if "mission_time" in v else "") for v in flown[:4]) +
                   (f" and {len(flown) - 4} more" if len(flown) > 4 else ""))
    if mode not in ("career", "science"):
        for method in ("research", "milestones"):
            ok, r = call(method)
            report("PASS" if not ok and not unknown(r) else "FAIL", f"{method} refused in a {mode} game", r if ok else "")
        return

    ok, r = call("research", {"all": True})
    if not ok:
        report("WARN" if unknown(r) else "FAIL", "research", r + (" (the running build is older than cs03: hot-swap first)" if unknown(r) else ""))
    elif fields("research", r, ["science", "researched", "next", "all", "parts_come_with_research"]):
        ids = [n["id"] for n in r["all"]]
        twice = sorted({i for i in ids if ids.count(i) > 1} | {i for i in r["researched"] if r["researched"].count(i) > 1})
        report("FAIL" if twice else "PASS", "research: each node once", ", ".join(twice[:5]) or f"{len(ids)} nodes")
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
# 2026-12-02 - 1.1.0: cs04's markers and tool; input_locks (a lock blocking the buildings is a
#                     WARN) and game_log (an error since the bridge started is a WARN).
# 2026-12-02 - 1.2.0: cs05's markers; panel_look, asked with nothing (it only reads).
# 2026-12-02 - 1.2.1: At the main menu (no save loaded) the checks of a save are left out, not
#                     failed.
# 2026-12-02 - 1.3.0: cs05 revised (14 markers; panel_look reports width and height); cs06 (2
#                     markers).
# 2026-12-02 - 1.4.0: cs07 (5 markers: BridgeHost.cs 3, Company.cs 2).
# 2026-12-02 - 1.5.0: cs05 17 markers (the Aa button, a divider); cs07 11 (the activity, the
#                     ship, the red lines, the note under the box left out); cs08 (4 markers).
#                     cs07 12 (the middle's words while empty follow the status).
# 2026-12-02 - 1.6.0: panel_look's middle and buttons are known choices (a WARN while the
#                     running build is older); VERSION, left at 1.3.0, follows the header.
# 2026-12-02 - 1.7.0: cs09 (3 markers; ksp_crew among our tools); crew read-only: names unique,
#                     the active and free counts agree, active within the limit.
# 2026-12-02 - 1.8.0: cs10 (3 markers; ksp_space_center); buildings (nine, levels in range,
#                     manoeuvre nodes agreeing with Mission Control and the Tracking Station)
#                     and, in a career, strategies (titles unique, the active count).
# 2026-12-02 - 1.8.1: After cs10's try in the game: at the space centre each upgrade has its
#                     cost (1.0.0 of SpaceCenterApi gave only the Runway's); each research node
#                     once (with the R&D building open the game's list holds them twice).
# 2026-12-02 - 1.9.0: cs11 (8 markers); in the editor, craft_info's pre-flight checks
#                     reported (outside it craft_info is refused and nothing is said).
# 2026-12-02 - 1.10.0: cs12 (6 markers); vessels read-only: ids unique, each vessel that has
#                      flown has its launch date and mission time.
# 2026-12-02 - 1.11.0: Offline, each Markdown file's frontmatter reads as YAML (Chris: "Note I
#                      get a 'Failed to parse frontmatter' ... when viewing with VS Code": cs12's
#                      description held "the AI: a Map").
#-------------------------------------------------------------------------------------/
