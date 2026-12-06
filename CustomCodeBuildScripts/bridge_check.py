#!/usr/bin/env python3
#=====================================================================================\
# Project: KSP AI Bridge (fork)
#    Repo: ksp-ai-bridge
#    File: CustomCodeBuildScripts/bridge_check.py
# Version: 1.32.0
# Changed: 2026-12-05 04:06:22 AM PST
#+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
# Notes:
#   The read-only checks of our change sets (cs02 contracts, cs03 research and world firsts,
#   cs04 input locks and the game's log, cs05 the panel's look, cs06 the version in it,
#   cs07 the AI's status in color and the ship's under it, cs08 an AI still here, cs09 the
#   crew roster and hiring, cs10 the space centre's buildings and strategies, cs11 the
#   game's pre-flight checks, cs12 the tracking station and the map, cs13 the science
#   archive, cs14 the autopilot's fixes, cs15 Realtime AI and AI Freeze, cs16 Take
#   controls asks first, cs17 the flight recorder and its stats, cs22 the radio in the
#   ship's status).
#   Offline: each change set's FORK markers are all in upstream's files, the two Python
#   files compile, the MCP server lists our tools, and each Markdown file's frontmatter
#   reads as YAML (no unquoted ": " or " #" in a value, no tab, no key twice, closed), and the
#   science archive's code never calls the game's GetExperimentSubject (it adds a subject to
#   the save). Against the running game (when the
#   bridge answers): the replies of status, contracts, research, milestones, input_locks,
#   game_log, panel_look (asked with nothing, so it only reads), crew, buildings,
#   strategies, vessels, science_archive, realtime_ai, time_control and auto_pause (asked with nothing, so they only read),
#   vessel (in flight only)
#   and flight_data (list and summary only: export and settings write) have their
#   fields and agree with themselves (each "next" node's parents are researched; nothing is
#   both researched and next; ids are unique; no world is both reached and not; one world's
#   detail agrees with the summary). And, with the game running, the game's own logs since it
#   started: each distinct exception (Player.log, with its stack) and error line (KSP.log)
#   is a WARN. --game-errors prints them in full for a flight's report: the clock time (from
#   KSP.log), how often, the stack, whether our code is in it, and the lines before the
#   first one. Read straight from the files, so it works whether or not the bridge answers.
#   It calls only those commands (and craft_info in the editor), which change nothing; the bridge's token is read
#   from the game's bridge.json and never printed. Run it after every hot reload and every
#   upstream merge (cs03 sec. 3.1). Anything that changes a save is tried by hand.
#
#   Usage:
#     python3 CustomCodeBuildScripts/bridge_check.py              # offline, then the game if it answers
#     python3 CustomCodeBuildScripts/bridge_check.py --offline    # offline only
#     python3 CustomCodeBuildScripts/bridge_check.py --game-errors [N]   # the game's errors, N lines before each (20)
#     python3 CustomCodeBuildScripts/bridge_check.py --help | --version
#   Exit status: 0 = no FAIL (a WARN is something to look at); 1 = a FAIL; 2 = a bad option.
#   --game-errors: 0 = none; 1 = at least one; 2 = no log found.
#   FORK: cs03 -- CustomCodeDoc/change-sets/cs03-research-and-milestones.md
#-------------------------------------------------------------------------------------/
import json
import os
import re
import subprocess
import sys
import urllib.error
import urllib.request

VERSION = "1.30.0"
ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
KSP_DIR = os.environ.get("KSP_DIR") or os.path.expanduser(
    "~/Library/Application Support/Steam/steamapps/common/Kerbal Space Program")

# Each change set's markers in upstream's files, as its document's sec. 4 counts them.
MARKERS = {
    "cs02": (4, ["src/AIBridge/Api/Registry.cs", "mcp/ksp_mcp.py", "mcp/ksp_local.py"]),
    "cs03": (5, ["src/AIBridge/Api/Registry.cs", "mcp/ksp_mcp.py", "mcp/ksp_local.py"]),
    "cs04": (3, ["src/AIBridge/Api/Registry.cs", "mcp/ksp_mcp.py"]),
    "cs05": (18, ["src/AIBridge/Core/BridgeHost.cs", "src/AIBridge/Api/Registry.cs"]),
    "cs06": (3, ["src/AIBridge/Core/BridgeHost.cs", "src/AIBridge/Api/GameApi.cs", "mcp/ksp_mcp.py"]),
    "cs07": (12, ["src/AIBridge/Core/BridgeHost.cs", "src/AIBridge/Api/Company.cs"]),
    "cs08": (4, ["src/AIBridge/Core/BridgeHost.cs", "src/AIBridge/Api/Registry.cs", "mcp/ksp_mcp.py"]),
    "cs09": (3, ["src/AIBridge/Api/Registry.cs", "mcp/ksp_mcp.py"]),
    "cs10": (3, ["src/AIBridge/Api/Registry.cs", "mcp/ksp_mcp.py"]),
    "cs11": (9, ["src/AIBridge/Api/EditorApi.cs", "mcp/ksp_mcp.py"]),
    "cs12": (6, ["src/AIBridge/Core/BridgeHost.cs", "src/AIBridge/Api/NavApi.cs", "src/AIBridge/Api/CameraApi.cs", "src/AIBridge/Api/Registry.cs", "mcp/ksp_mcp.py"]),
    "cs13": (2, ["src/AIBridge/Api/Registry.cs", "mcp/ksp_mcp.py"]),
    "cs14": (19, ["src/AIBridge/Api/NavApi.cs", "src/AIBridge/Api/FlightApi.cs", "mcp/ksp_mcp.py"]),
    "cs15": (8, ["src/AIBridge/Core/BridgeHost.cs", "src/AIBridge/Api/Company.cs", "src/AIBridge/Api/Registry.cs", "src/AIBridge/Api/GameApi.cs", "mcp/ksp_mcp.py"]),
    "cs16": (2, ["src/AIBridge/Core/BridgeHost.cs"]),
    "cs17": (3, ["src/AIBridge/Api/Registry.cs", "mcp/ksp_mcp.py", "src/AIBridge/Pilot/FlightLog.cs"]),
    "cs22": (3, ["src/AIBridge/Api/FlightApi.cs", "mcp/ksp_mcp.py"]),
    "cs18": (56, ["src/AIBridge/Api/NavApi.cs", "src/AIBridge/Api/SequenceApi.cs", "mcp/ksp_mcp.py",
                  "src/AIBridge/Api/FlightApi.cs", "src/AIBridge/Pilot/FlightLog.cs", "src/AIBridge/Pilot/Autopilot.cs",
                  "src/AIBridge/Core/BridgeHost.cs"]),
    "cs24": (4, ["build.sh"]),
    "cs23": (9, ["mcp/ksp_mcp.py", "src/AIBridge/Pilot/FlightLog.cs", "src/AIBridge/Pilot/EvaControl.cs", "src/AIBridge/Api/NavApi.cs"]),
    "cs27": (15, ["src/AIBridge/Core/BridgeHost.cs", "src/AIBridge/Api/SequenceApi.cs", "src/AIBridge/Api/GameApi.cs", "mcp/ksp_mcp.py",
                  "src/AIBridge/Pilot/Autopilot.cs", "src/AIBridge/Pilot/DockProgram.cs", "src/AIBridge/Pilot/EvaControl.cs",
                  "src/AIBridge/Api/Registry.cs", "src/AIBridge/Api/PartApi.cs"]),
    "cs29": (4, ["src/AIBridge/Api/DockApi.cs", "mcp/ksp_mcp.py"]),
    "cs30": (2, ["src/AIBridge/Api/Registry.cs", "mcp/ksp_mcp.py"]),
    "cs32": (30, ["src/AIBridge/Pilot/Autopilot.cs", "src/AIBridge/Pilot/Guidance.cs", "src/AIBridge/Api/FlightApi.cs",
                  "src/AIBridge/Pilot/AircraftHold.cs", "src/AIBridge/Pilot/AircraftPrograms.cs", "src/AIBridge/Api/SurfaceApi.cs",
                  "mcp/ksp_mcp.py"]),
    "cs33": (10, ["mcp/ksp_mcp.py", "src/AIBridge/Api/ChatApi.cs", "src/AIBridge/Api/NavApi.cs", "src/AIBridge/Api/EditorApi.cs"]),
    "cs34": (3, ["src/AIBridge/Api/Registry.cs", "mcp/ksp_mcp.py"]),
    "cs35": (2, ["mcp/ksp_mcp.py"]),
}

# F20 (cs23): Claude Code shows an AI only the first 4,096 characters of the server's instructions. Our one bullet
# stays short and before the cut; the whole may be longer only until cs23's upstream part has brought upstream's own
# text under the cut (form Mac-1203-bdb1, answer 3: a WARN until then, a FAIL after: set this True with that part).
INSTRUCTIONS_CUT = 4096
INSTRUCTIONS_MUST_FIT = False
OUR_BULLET_MAX = 400
OUR_TOOLS = ["ksp_contracts", "ksp_research", "ksp_milestones", "ksp_debug", "ksp_crew", "ksp_space_center", "ksp_flight_data", "ksp_time", "ksp_auto_pause"]
READ_ONLY = {"status", "contracts", "research", "milestones", "input_locks", "game_log", "panel_look", "crew", "buildings", "strategies", "craft_info", "vessels", "science_archive",
             "realtime_ai", "flight_data", "time_control", "auto_pause", "vessel", "wait"}

counts = {"PASS": 0, "WARN": 0, "FAIL": 0}

# The game's Unity log, written afresh at each start (macOS's tried; the others are Unity's usual places, not tried).
PLAYER_LOGS = ["~/Library/Logs/Squad/KSP/Player.log",
               "~/AppData/LocalLow/Squad/Kerbal Space Program/Player.log",
               "~/.config/unity3d/Squad/Kerbal Space Program/Player.log"]
EXCEPTION = re.compile(r"^[A-Za-z_][\w.+`]*Exception(: |$)")
KSP_LINE = re.compile(r"^\[(ERR|EXC) (\d\d:\d\d:\d\d)\.\d+\] (.*)$")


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
    instructions_length()
    frontmatter()
    # (cs13: the game's GetExperimentSubject registers a subject it does not know, so the archive builds its own)
    code = [l for l in open(os.path.join(ROOT, "src/AIBridge/Api/ScienceArchiveApi.cs"), encoding="utf-8").read().split("\n")
            if not l.lstrip().startswith("//")]
    used = [l.strip() for l in code if "GetExperimentSubject" in l]
    report("FAIL" if used else "PASS", "science archive never registers a subject", "; ".join(used)[:160] or "no GetExperimentSubject")
    # (cs35: LMP's saved password is read in one place only, the call to its ConnectToServer, and never shown)
    code = [l for l in open(os.path.join(ROOT, "src/AIBridge/Api/MultiplayerConnect.cs"), encoding="utf-8").read().split("\n")
            if not l.lstrip().startswith("//")]
    used = [l.strip() for l in code if "Password" in l]
    one = len(used) == 1 and "connect.Invoke(" in used[0]
    report("PASS" if one else "FAIL", "the LMP server's password read only for its connect", f"{len(used)} line(s)" if not one else "one line, the connect call")
    # (cs35 review: game_log's two sources, the listener's lines and Player.log, both pass through ScrubAll)
    diag = open(os.path.join(ROOT, "src/AIBridge/Api/DiagnosticsApi.cs"), encoding="utf-8").read()
    scrubs = diag.count("Multiplayer.ScrubAll(")
    report("PASS" if scrubs >= 2 else "FAIL", "game_log's lines have the server's address taken out", f"{scrubs} ScrubAll call(s)")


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
    # (realtime_ai only reads when asked with nothing; flight_data's export and settings write)
    assert method != "realtime_ai" or not params, params
    assert method not in ("time_control", "auto_pause") or not params, params
    assert method != "flight_data" or (params or {}).get("action", "list") in ("list", "summary"), params
    # (a wait changes nothing; kept to a fraction of a second)
    assert method != "wait" or ((params or {}).get("timeout_s", 30) <= 1 and set(params or {}) <= {"until", "timeout_s", "stop_on_event"}), params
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


def private(text):
    """A log line fit to show: the home folder as ~, and anything after a "token" hidden."""
    text = text.replace(os.path.expanduser("~"), "~")
    return re.sub(r'(?i)(token"?\s*[:=]\s*"?)[^"\s,}]+', r"\1<hidden>", text)


def frame(line):
    """A stack line without its IL offset and assembly hash, so the same place reads the same each time."""
    return re.sub(r"\s*\[0x[0-9a-f]+\] in <[0-9a-f]+>:\d+\s*$", "", line.strip())


def game_errors(before=20):
    """
    The game's errors since it started: each distinct exception in Player.log (the same message and first three stack
    frames) and each distinct [ERR] line in KSP.log, oldest first. Each: kind, text, count, the clock time of the first
    (KSP.log's [EXC] lines, in order), the stack, whether our code (AIBridge.) is in it, and the lines before the first
    (blank lines and Unity's "(Filename: ..." lines left out). And the two files' paths (None when not found).
    """
    player = next((p for p in (os.path.expanduser(c) for c in PLAYER_LOGS) if os.path.isfile(p)), None)
    ksp_log = os.path.join(KSP_DIR, "KSP.log")
    ksp_log = ksp_log if os.path.isfile(ksp_log) else None
    exc_times, err_lines = [], []
    if ksp_log:
        for line in open(ksp_log, encoding="utf-8", errors="replace"):
            m = KSP_LINE.match(line.rstrip("\n"))
            if m:
                (exc_times if m.group(1) == "EXC" else err_lines).append((m.group(3).strip(), m.group(2)))
    found = {}
    if player:
        lines = open(player, encoding="utf-8", errors="replace").read().split("\n")
        for i, line in enumerate(lines):
            if not EXCEPTION.match(line):
                continue
            text = line.strip()
            stack = []
            for nxt in lines[i + 1:i + 60]:
                if not nxt.startswith("  at "):
                    break
                stack.append(frame(nxt))
            # (its clock time: the next [EXC] line in KSP.log with the same message)
            when = next((t for k, (msg, t) in enumerate(exc_times) if msg == text), "")
            if when:
                exc_times.pop(next(k for k, (msg, t) in enumerate(exc_times) if msg == text))
            key = ("exception", text, tuple(stack[:3]))
            if key in found:
                found[key]["count"] += 1
                continue
            prior = []
            for back in range(i - 1, -1, -1):
                if len(prior) >= before:
                    break
                b = lines[back].rstrip()
                if b.strip() and not b.startswith("(Filename:"):
                    prior.insert(0, (back + 1, b))
            found[key] = {"kind": "exception", "text": text, "count": 1, "first_line": i + 1, "time": when, "stack": stack,
                          "ours": any("AIBridge." in f for f in stack), "before": prior}
    else:
        for text, when in exc_times:        # (no Player.log: KSP.log's exceptions, without their stacks)
            key = ("exception", text, ())
            found.setdefault(key, {"kind": "exception", "text": text, "count": 0, "first_line": None, "time": when,
                                   "stack": [], "ours": False, "before": []})["count"] += 1
    for text, when in err_lines:
        key = ("error", text, ())
        found.setdefault(key, {"kind": "error", "text": text, "count": 0, "first_line": None, "time": when, "stack": [],
                               "ours": "AIBridge" in text or "[AIBridge]" in text, "before": []})["count"] += 1
    return list(found.values()), player, ksp_log


def show_game_errors(before=20):
    """--game-errors: the report of game_errors(), for a flight's report."""
    errors, player, ksp_log = game_errors(before)
    if not player and not ksp_log:
        print("No game log found: Player.log (" + ", ".join(PLAYER_LOGS) + ") or KSP.log in KSP_DIR.")
        return 2
    print("The game's errors since it started")
    for name, path in (("Player.log", player), ("KSP.log", ksp_log)):
        if path:
            when = subprocess.run(["date", "-r", str(int(os.path.getmtime(path))), "+%Y-%m-%d %I:%M:%S %p %Z"],
                                  capture_output=True, text=True).stdout.strip()
            print(f"  {name}: {private(path)} (last written {when})")
        else:
            print(f"  {name}: not found")
    if not errors:
        print("\nNone.")
        return 0
    for n, e in enumerate(errors, 1):
        print(f"\n{n}. {private(e['text'])}")
        line = f"Player.log line {e['first_line']}" if e["first_line"] else ""
        at = f", first at {e['time']}" + (f" ({line})" if line else "") if e["time"] else (f", first at {line}" if line else "")
        where = ""
        whose = "our code in the stack" if e["ours"] else ("the game's code in the stack (ours may still have set it up)"
                                                             if e["stack"] else "")
        print(f"   {e['kind']}, {e['count']} time{'s' if e['count'] != 1 else ''}{at}{where}" + (f"; {whose}" if whose else ""))
        for f in e["stack"][:12]:
            print(f"   {private(f)}")
        if e["before"]:
            print(f"   The {len(e['before'])} lines before it:")
            for num, b in e["before"]:
                print(f"     {num:>7} | {private(b)[:200]}")
    return 1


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
    errors, player, ksp_log = game_errors(0)
    if not player and not ksp_log:
        report("WARN", "the game's logs", "neither Player.log nor KSP.log found")
    else:
        ours = sum(1 for e in errors if e["ours"])
        report("PASS" if not errors else "WARN", "the game's logs: no errors since the game started",
               "" if not errors else f"{len(errors)} distinct ({ours} with our code): "
               + "; ".join(f"{private(e['text'])[:70]} x{e['count']}" + (f" at {e['time']}" if e["time"] else "") for e in errors[:3])
               + "; in full: bridge_check.py --game-errors")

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
        for method in ("research", "science_archive"):
            ok, r = call(method)
            report("PASS" if not ok and not unknown(r) else "FAIL", f"{method} refused in a {mode} game", r if ok else "")
        milestones()   # (1.21.0: the game keeps the world firsts in a sandbox game too)
        in_flight(status)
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

    ok, sa = call("science_archive")
    if not ok:
        report("WARN" if unknown(sa) else "FAIL", "science_archive", sa + (" (the running build is older than cs13: hot-swap first)" if unknown(sa) else ""))
    elif fields("science_archive", sa, ["science", "worlds", "experiments"]):
        names = [w["body"] for w in sa["worlds"]]
        below = [w["body"] for w in sa["worlds"] if w["collected"] < 0 or w["left_now"] < 0]
        report("PASS" if len(names) == len(set(names)) and not below else "FAIL", "science_archive: each world once, nothing below zero",
               ", ".join(below) or f"{len(names)} worlds, {sum(w['collected'] for w in sa['worlds']):,.1f} collected, {sum(w['left_now'] for w in sa['worlds']):,.0f} left now")
        exps = [x["id"] for x in sa["experiments"]]
        report("PASS" if len(exps) == len(set(exps)) and all(x["available"] for x in sa["experiments"]) else "FAIL",
               "science_archive: experiments once each, all available", ", ".join(exps))
        if abs(sa["science"] - status.get("science", sa["science"])) > 0.15:
            report("WARN", "science_archive: science agrees with status", f"{sa['science']} and {status.get('science')}")
        most = max(sa["worlds"], key=lambda w: w["collected"])
        ok, one = call("science_archive", {"body": most["body"]})
        if not ok:
            report("FAIL", f"science_archive for {most['body']}", one)
        elif fields("science_archive for one world", one, ["collected", "left_now", "heights", "situations"]):
            same = abs(one["collected"] - most["collected"]) < 0.15 and abs(one["left_now"] - most["left_now"]) < 0.15
            report("PASS" if same else "FAIL", f"science_archive: {most['body']}'s detail agrees with the summary",
                   f"collected {one['collected']} and {most['collected']}, left now {one['left_now']} and {most['left_now']}; "
                   + ", ".join(x["situation"] for x in one["situations"]))

    in_flight(status)

    milestones()


def instructions_length():
    """F20 (cs23), offline: the server's instructions as an AI gets them, against Claude Code's cut."""
    code = ("import json, sys; sys.path.insert(0, sys.argv[1]); import ksp_mcp as m; s = m.instructions(); "
            "o = getattr(m, 'FORK_HOW_TO_WORK', ''); print(json.dumps({'all': len(s), 'ours': len(o), "
            "'at': s.find(o) if o else -1}))")
    out = subprocess.run([sys.executable, "-c", code, os.path.join(ROOT, "mcp")], capture_output=True, text=True, timeout=60)
    try:
        r = json.loads(out.stdout.strip().splitlines()[-1])
    except (ValueError, IndexError):
        report("FAIL", "instructions read", (out.stderr.strip().splitlines() or ["no output"])[-1][:160])
        return
    if r["at"] < 0:
        report("FAIL", "instructions: our bullet is in", "FORK_HOW_TO_WORK missing, or its place (before \"Designing rockets\") gone in a merge")
    else:
        end = r["at"] + r["ours"]
        ok = r["ours"] <= OUR_BULLET_MAX and end <= INSTRUCTIONS_CUT
        report("PASS" if ok else "FAIL", "instructions: our bullet short and before the cut",
               f"{r['ours']} characters (at most {OUR_BULLET_MAX}), ending at {end} of {INSTRUCTIONS_CUT}")
    over = r["all"] - INSTRUCTIONS_CUT
    report("PASS" if over <= 0 else ("FAIL" if INSTRUCTIONS_MUST_FIT else "WARN"), "instructions within the cut",
           f"{r['all']} characters" + (f": the last {over} never reach a Claude Code AI (upstream's own text; cs23 brings it under)" if over > 0 else ""))


def milestones():
    """cs03, read only: the world firsts, in every kind of game (a sandbox game keeps them too, without pay)."""
    ok, m = call("milestones")
    if not ok:
        report("WARN" if unknown(m) else "FAIL", "milestones", m + (" (the running build is older than cs03: hot-swap first)" if unknown(m) else ""))
    elif fields("milestones", m, ["done", "under_way", "open", "worlds", "not_reached"]):
        reached = {w["body"] for w in m["worlds"]}
        both = reached & set(m["not_reached"])
        report("FAIL" if both else "PASS", "milestones: no world both reached and not", ", ".join(sorted(both)) or
               f"{len(reached)} reached, {len(m['not_reached'])} not")


def in_flight(status):
    """The checks of a save's flights and of the flight in progress: in every kind of game (1.21.0: a sandbox game had
    returned before them)."""
    if status.get("save"):
        realtime_and_flights()
    if status.get("scene") == "flight":
        radio_in_the_status()
        guards_conditions()


def radio_in_the_status():
    """cs22, read only, in flight: every vessel reply says how much control the craft has, and the signal where the
    save needs one."""
    ok, v = call("vessel")
    if not ok:
        report("WARN", "vessel", v)
        return
    if "control_level" not in v:
        report("WARN", "vessel: control_level", "not reported (the running build is older than cs22: hot-swap first)")
        return
    report("PASS" if v["control_level"] in ("full", "partial", "none") else "FAIL", "vessel: control_level is a known value", v["control_level"])
    c = v.get("comms")
    if c is None:
        print("INFO  vessel: no comms (this save needs no signal)")
        return
    good = isinstance(c.get("connected"), bool) and (("signal" in c and 0 <= c["signal"] <= 1) if c["connected"] else bool(c.get("note")))
    report("PASS" if good else "FAIL", "vessel: comms has the signal (or a note when there is none)", json.dumps(c)[:160])


def guards_conditions():
    """cs18 A, read only, in flight: a watched value is a wait condition, "all" groups hold only together, and a name
    neither upstream's nor ours is refused. Each wait lasts at most half a second and changes nothing."""
    ok, r = call("wait", {"until": {"no_such_value_above": 1}, "timeout_s": 0.5})
    if ok:
        report("FAIL", "wait: an unknown condition refused", "it was taken: " + json.dumps(r)[:120])
        return
    if "Also <value>_above" not in r:
        report("WARN", "wait: our conditions", "not offered (the running build is older than cs18: hot-swap first)")
        return
    report("PASS", "wait: an unknown condition refused, our conditions offered", r[:100])
    ok, r = call("wait", {"until": {"warp_rate_above": 0}, "timeout_s": 0.5, "stop_on_event": False})
    report("PASS" if ok and str(r.get("stopped_because", "")).startswith("warp_rate ") else "FAIL",
           "wait: a watched value as a condition, with the value read", (str(r.get("stopped_because", "")) if ok else r)[:120])
    ok, r = call("wait", {"until": {"all": {"warp_rate_above": 0, "warp_rate_below": 0}}, "timeout_s": 0.5, "stop_on_event": False})
    report("PASS" if ok and r.get("stopped_because") == "timeout" else "FAIL", "wait: \"all\" holds only when every condition does",
           (r.get("stopped_because") if ok else r)[:120])


def realtime_and_flights():
    """cs15 and cs17, read only: Realtime AI's setting for the loaded game, and the flight recorder's missions."""
    ok, rt = call("realtime_ai")
    if not ok:
        report("WARN" if unknown(rt) else "FAIL", "realtime_ai", rt + (" (the running build is older than cs15: hot-swap first)" if unknown(rt) else ""))
    elif "means" not in rt:
        report("WARN", "realtime_ai", "no 'means' (the running build has cs15's first meaning, on = pause: hot-swap first)")
    elif fields("realtime_ai", rt, ["on", "means", "cap_s", "game", "state", "recent"]):
        report("PASS" if rt["means"].startswith("real time") == bool(rt["on"]) else "FAIL", "realtime_ai: on means real time",
               f"on {rt['on']}: {rt['means']} (game {rt['game']})")
    ok, tc = call("time_control")
    if not ok:
        report("WARN" if unknown(tc) else "FAIL", "time_control", tc + (" (the running build is older than ksp_time: hot-swap first)" if unknown(tc) else ""))
    elif fields("time_control", tc, ["paused", "paused_by", "speed", "realtime_ai"]):
        report("PASS" if 0.1 <= tc["speed"] <= 1 and not (tc["realtime_ai"] and tc["speed"] < 1) else "FAIL",
               "time_control: speed 0.1 to 1, none slowed with Realtime AI on", f"speed {tc['speed']}, Realtime AI {'on' if tc['realtime_ai'] else 'off'}")
    ok, ap = call("auto_pause")
    if not ok:
        report("WARN" if unknown(ap) else "FAIL", "auto_pause", ap + (" (the running build is older than auto_pause: hot-swap first)" if unknown(ap) else ""))
    elif fields("auto_pause", ap, ["on", "rate", "response_s", "cap_s", "realtime_ai", "means"]):
        good = ((ap["rate"] == 0 or 0.1 <= ap["rate"] <= 1) and 0.5 <= ap["response_s"] <= 15 and 10 <= ap["cap_s"] <= 300
                and not (ap["realtime_ai"] and ap["on"]))
        report("PASS" if good else "FAIL", "auto_pause: rate, response time and cap in range, never on with Realtime AI on",
               f"on {ap['on']}, rate {ap['rate']}, response {ap['response_s']} s, cap {ap['cap_s']} s")
    ok, fd = call("flight_data")
    if not ok:
        report("WARN" if unknown(fd) else "FAIL", "flight_data", fd + (" (the running build is older than cs17: hot-swap first)" if unknown(fd) else ""))
        return
    if not fields("flight_data", fd, ["game", "folder", "every_s", "totals", "missions"]):
        return
    ms = fd["missions"]
    ids = [str(x.get("mission", x["launch_id"])) for x in ms]     # ("12", "12-2": a launch's tries after a revert, cs17 1.1.0)
    out = [x["launch_id"] for x in ms if not 0 <= x["ai_freeze_pct"] <= 100]
    report("PASS" if len(ids) == len(set(ids)) and not out else "FAIL", "flight_data: missions unique, AI Freeze % within 0 to 100",
           (", ".join(map(str, out)) or f"{len(ms)} missions, the game's AI Freeze {fd['totals']['ai_freeze_pct']}%"))
    stray = [x["launch_id"] for x in ms if x.get("folder") and "/AIBridge/flights/" not in x["folder"]]
    report("FAIL" if stray or "/AIBridge/" not in (fd["folder"] or "/AIBridge/") else "PASS", "flight_data: kept in the save's AIBridge folder",
           ", ".join(map(str, stray)) or fd["folder"] or "")
    if ms:
        ok, one = call("flight_data", {"action": "summary", "mission": str(ms[0].get("mission", ms[0]["launch_id"]))})
        if not ok:
            report("FAIL", "flight_data summary", one)
        elif fields("flight_data summary", one, ["clock_min", "flying_by_min", "ai_min", "holds", "max", "start"]):
            report("PASS" if abs(one["ai_freeze_pct"] - ms[0]["ai_freeze_pct"]) < 0.5 else "WARN", "flight_data: the summary agrees with the list",
                   f"{one['ai_freeze_pct']}% and {ms[0]['ai_freeze_pct']}%")


def main(argv):
    if argv and argv[0] in ("--help", "-h"):
        print(__doc__ or open(__file__).read().split("#-----")[0])
        return 0
    if argv and argv[0] == "--version":
        print(VERSION)
        return 0
    if argv and argv[0] == "--game-errors":
        try:
            return show_game_errors(int(argv[1]) if len(argv) > 1 else 20)
        except ValueError:
            print(f"--game-errors takes a number of lines: {argv[1]}", file=sys.stderr)
            return 2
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
# 2026-12-02 - 1.12.0: cs13 (2 markers); offline, the science archive never calls the game's
#                      GetExperimentSubject; science_archive read-only in a career or science
#                      game (each world once, nothing below zero, experiments once and
#                      available, the most-collected world's detail agreeing with the summary),
#                      refused in sandbox.
# 2026-12-02 - 1.13.0: cs14 (11 markers: NavApi.cs 7, FlightApi.cs 2, ksp_mcp.py 2).
# 2026-12-02 - 1.14.0: cs14 15 markers (NavApi.cs 10, FlightApi.cs 3, ksp_mcp.py 2): from
#                      Flight 13, the vacuum delta-v above the air and F14, physics warp that
#                      runs.
# 2026-12-02 - 1.15.0: cs15 (4 markers: BridgeHost.cs 2, Company.cs, Registry.cs), cs16 (2:
#                      BridgeHost.cs), cs17 (2: Registry.cs, ksp_mcp.py; ksp_flight_data among
#                      our tools); realtime_ai read-only (on means real time) and flight_data
#                      list and summary (ids unique, AI Freeze % within 0 to 100, kept in the
#                      save's AIBridge folder, the summary agreeing). VERSION, left at 1.13.0,
#                      follows the header again.
# 2026-12-02 - 1.15.1: cs05 18 markers (the panel's tooltips, drawn over it last).
# 2026-12-02 - 1.15.2: flight_data's missions by their key ("12", "12-2": a launch's tries).
# 2026-12-02 - 1.15.3: cs14 18 markers (NavApi.cs 13): F17, one "warp to" at a time, and the
#                      warp by rate's rails mode, from Flights 14-1 and 14-2.
# 2026-12-02 - 1.16.0: The game's own logs since it started (Chris: "Yes add a ... bridge_check.py
#                      step that lists each distinct error"): a WARN with the running game for each
#                      distinct exception (Player.log) and error line (KSP.log); --game-errors
#                      prints them in full, each with its time, count, stack, whether our code is
#                      in it, and the lines before it.
# 2026-12-02 - 1.17.0: cs15 7 markers (GameApi.cs 2: pause and dev_timescale refused with Realtime AI
#                      on; ksp_mcp.py: ksp_time); ksp_time among our tools; time_control read with
#                      nothing. auto_pause (cs15 8 markers; ksp_auto_pause among our tools; read with
#                      nothing: rate and response time in range).
# 2026-12-03 - 1.17.1: auto_pause's cap_s in range (10 to 300).
# 2026-12-03 - 1.17.2: cs15 9 markers (ksp_mcp.py 3: the instructions' "Time while you think" line).
# 2026-12-03 - 1.18.0: cs22 (3 markers: FlightApi.cs 2, ksp_mcp.py 1); in flight, the vessel reply
#                      read: control_level a known value, and comms with its signal (or a note
#                      when there is none) where the save needs one.
# 2026-12-03 - 1.19.0: cs24 (4 markers in build.sh: the bridge's parts, src/Parts/, copied with the
#                      plugin in every mode).
# 2026-12-03 - 1.20.0: cs18 (30 markers: NavApi.cs 6, SequenceApi.cs 16, ksp_mcp.py 8); in flight,
#                      guards_conditions: an unknown condition refused, a watched value as a
#                      condition with the value read, "all" holding only together ("wait" added
#                      to the read-only commands, half a second at most).
# 2026-12-03 - 1.21.0: F20 (cs23, form Mac-1203-bdb1): offline, the server's instructions against
#                      Claude Code's 4,096-character cut (our one bullet at most 400 characters
#                      and before the cut; the whole a WARN above it until cs23's upstream part,
#                      then a FAIL); the markers after our instruction lines moved into the tools
#                      (cs02 4, cs03 5, cs04 3, cs15 8, cs18 31 with the two trap lines, cs23 1).
#                      Found in the first sandbox flight (aibridge-test): a sandbox game returned
#                      before the flight checks (now in_flight, in every kind of game), and the
#                      world firsts were expected refused in a sandbox game, which keeps them.
# 2026-12-03 - 1.22.0: cs18 sec. 3.10 (form Mac-1203-1051, answers 1 and 4): 48 markers in seven
#                      files (NavApi.cs 11, SequenceApi.cs 17, ksp_mcp.py 11, FlightApi.cs 1,
#                      FlightLog.cs 1, Autopilot.cs 2, BridgeHost.cs 5).
# 2026-12-03 - 1.22.1: cs18 51 markers (NavApi.cs 13, FlightApi.cs 2: the throttle as set in the
#                      wait's snapshot, the watched value and the vessel's summary; batch 3).
# 2026-12-03 - 1.23.0: cs27 (5 markers: BridgeHost.cs 1, SequenceApi.cs 2, GameApi.cs 1,
#                      ksp_mcp.py 1): the commands LunaMultiplayer does not support, refused
#                      while connected.
# 2026-12-03 - 1.23.1: cs23 6 markers (EvaControl.cs 3: F23, `board` let go of another ship's
#                      ladder instead of climbing it).
# 2026-12-03 - 1.23.2: cs27 6 markers (BridgeHost.cs 2: the panel keeps Realtime AI on while
#                      connected to a LunaMultiplayer server).
# 2026-12-03 - 1.23.3: cs27 14 markers (ksp_mcp.py 3: ksp_multiplayer; Autopilot.cs 3: the same
#                      craft rebuilt; DockProgram.cs 1, EvaControl.cs 1; Registry.cs 1).
# 2026-12-03 - 1.24.0: cs29 4 markers (DockApi.cs 3: the Klaw in ports, dock and undock;
#                      ksp_mcp.py 1: ksp_dock's description and target_part).
# 2026-12-03 - 1.25.0: cs27 15 markers (PartApi.cs 1: a part button press relayed under
#                      LunaMultiplayer as a click is); cs30 2 markers (Registry.cs 1, ksp_mcp.py 1:
#                      rename_vessel, ksp_vessels rename).
# 2026-12-03 - 1.26.0: cs14 19 markers (NavApi.cs 14: F24, an ended warp answers once its rate is
#                      1x); cs18 56 markers (SequenceApi.cs 22: F25, the craft a plan flies; F26,
#                      timeout_s from 0.1 s and a short pause as given); cs11 9 markers
#                      (EditorApi.cs: F27, the craft on the launch site by its shown name).
# 2026-12-04 - 1.27.0: cs32 30 markers (Autopilot.cs 10, Guidance.cs 1, FlightApi.cs 3,
#                      AircraftHold.cs 1, AircraftPrograms.cs 11, SurfaceApi.cs 2, ksp_mcp.py 2):
#                      the re-entry hold (ksp_attitude angle_of_attack), F37 trim in the air,
#                      F32, F36 and F31 in ksp_fly land.
# 2026-12-04 - 1.28.0: cs06 3 markers (GameApi.cs 1, ksp_mcp.py 1: ksp_status's bridge_build);
#                      cs23 9 (NavApi.cs 2, ksp_mcp.py 1 more: F34, a wait on the distance to a
#                      target that is gone).
# 2026-12-04 - 1.29.0: cs33 10 markers (ksp_mcp.py 5, ChatApi.cs 1, NavApi.cs 3, EditorApi.cs 1):
#                      the LunaMultiplayer server, the players online, the server's chat, the
#                      parts check.
# 2026-12-05 - 1.30.0: cs34 3 markers (Registry.cs 1, ksp_mcp.py 2): ksp_resources, refueling
#                      between a craft's tanks.
# 2026-12-05 - 1.31.0: cs35 1 marker (ksp_mcp.py: servers, connect, disconnect, rejoin); the
#                      check that LMP's saved password is read only for its connect call; cs17 3
#                      markers (FlightLog.cs 1: F40's ForEachSince).
# 2026-12-05 - 1.32.0: cs35 2 markers (ksp_mcp.py: join_or_leave, a slow join followed with the
#                      servers action); the check that game_log scrubs both its sources.
#-------------------------------------------------------------------------------------/
