#!/usr/bin/env python3
"""
MCP server for KSP AI Bridge.

Speaks the Model Context Protocol over stdio and forwards every tool call to the AI Bridge plugin
running inside Kerbal Space Program (a loopback HTTP endpoint the plugin opens while the game runs).
Standard library only, so it needs nothing installed beyond Python 3.8+.

    python3 ksp_mcp.py                      run as an MCP server (what Claude launches)
    python3 ksp_mcp.py call status          call one bridge command from a shell, for debugging
    python3 ksp_mcp.py tools                print the tool list

Set KSP_DIR if the game is not in the default Steam location.
"""
import base64
import hashlib
import json
import os
import subprocess
import sys
import threading
import time
import urllib.error
import urllib.request

# Run as a script this file is "__main__"; give it its real name too, so helper modules that import
# ksp_mcp (the voice edition) share this server's state instead of loading a second copy.
sys.modules.setdefault("ksp_mcp", sys.modules[__name__])

SERVER_NAME = "ksp-ai-bridge"
SERVER_VERSION = "0.11.0"
PROTOCOL_VERSIONS = ["2025-11-25", "2025-06-18", "2025-03-26", "2024-11-05"]
# FORK: cs47 -- this script's release, as BuildInfo.Release; what is loaded
MCP_RELEASE = "r4"


def _loaded_info():
    try:
        with open(os.path.abspath(__file__), "rb") as f:
            digest = hashlib.sha256(f.read()).hexdigest()[:12]
    except OSError:
        digest = None
    return {"mcp_release": MCP_RELEASE, "mcp_hash": digest, "mcp_loaded": time.strftime("%Y-%m-%d %H:%M:%S %z"),
            "mcp_from": "run directly: " + os.path.abspath(__file__)}


MCP_LOADED = _loaded_info()   # (ksp_mcp_launcher.py puts in its own hash and source after loading this file)
_MCP_TOLD = False             # FORK: R4-46 (r4) -- MCP_LOADED given in ksp_status once a session (a reload gives it again)

# FORK: cs52 -- who must be asked: a human, or nobody in an automated
# test. Set in this MCP server's entry: "env": {"KSP_OVERSIGHT": "automated"}; changed by editing the entry and /mcp.
OVERSIGHT = (os.environ.get("KSP_OVERSIGHT") or "human").strip().lower()
if OVERSIGHT not in ("human", "automated"):
    OVERSIGHT = "human"
AUTOMATED = OVERSIGHT == "automated"
OVERSIGHT_LINE = (
    "- Oversight: automated (KSP_OVERSIGHT). No human is in the loop: the session's coordinator or the test's steps "
    "stand for the player's word. Warnings and costs go ahead and are reported (a launch past the pre-flight "
    "warnings, a contract cancel's penalty, accepts, research, hires, joins). Errors still stop, and anything that "
    "could lose a kerbal (crew_ok) still needs a human: stop and report it." if AUTOMATED else
    "- Oversight: human (KSP_OVERSIGHT). Warnings, costs and career choices wait for the player's word, as each tool says.")

# FORK: cs65 -- a test crew's director: a join, leave or rejoin asked by this one session counts as the player's,
# but only for the servers named. Set only in a test crew's MCP server entries: "env": {"KSP_MP_DIRECTOR": "Director",
# "KSP_MP_SERVERS": "Test Server"} (several servers: separated by "|"). Unset (everywhere else): the rule stays as it is.
MP_DIRECTOR = (os.environ.get("KSP_MP_DIRECTOR") or "").strip()
MP_SERVERS = [x.strip() for x in (os.environ.get("KSP_MP_SERVERS") or "").split("|") if x.strip()]
MP_DIRECTOR_TEXT = (
    "TEST CREW RULE (KSP_MP_DIRECTOR, set in this server's settings; it comes first because a client may cut a long description "
    "short): action=connect, disconnect or rejoin asked in a session message from the session named %s (its "
    "from-name) counts as the player asking, for these servers only: %s. Any other server, or the same ask from "
    "any other session, still needs the player in this conversation. "
    % (MP_DIRECTOR, ", ".join('"%s"' % x for x in MP_SERVERS)) if MP_DIRECTOR and MP_SERVERS else "")

# --------------------------------------------------------------------------- locating the game


def candidate_dirs():
    env = os.environ.get("KSP_DIR")
    if env:
        yield os.path.expanduser(env)
    home = os.path.expanduser("~")
    yield os.path.join(home, "Library/Application Support/Steam/steamapps/common/Kerbal Space Program")
    yield os.path.join(home, ".steam/steam/steamapps/common/Kerbal Space Program")
    yield os.path.join(home, ".local/share/Steam/steamapps/common/Kerbal Space Program")
    for drive in ("C:", "D:", "E:"):
        yield drive + "\\Program Files (x86)\\Steam\\steamapps\\common\\Kerbal Space Program"
        yield drive + "\\SteamLibrary\\steamapps\\common\\Kerbal Space Program"
        yield drive + "\\Program Files\\Epic Games\\KerbalSpaceProgram\\English"


def ksp_dir():
    for d in candidate_dirs():
        if os.path.isdir(os.path.join(d, "GameData")):
            return d
    return None


class BridgeError(Exception):
    """An error worth showing to the model as the tool result."""


def bridge_info():
    d = ksp_dir()
    if not d:
        raise BridgeError("Kerbal Space Program was not found. Set the KSP_DIR environment variable for this MCP server to the game folder (the one that contains GameData).")
    if not os.path.exists(os.path.join(d, "GameData", "AIBridge")):
        raise BridgeError("The AI Bridge mod is not installed in " + d + "/GameData. Run ./build.sh in the mod's project folder to build and install it.")
    path = os.path.join(d, "GameData", "AIBridge", "PluginData", "bridge.json")
    try:
        with open(path, "r", encoding="utf-8") as f:
            info = json.load(f)
        # cs65: several MCPs in one container (a test setup), each reaching its own game through its own local
        # relay port, while every game's bridge.json names the same port.
        # The bridge still wants its own port in the Host header (its DNS-rebinding guard), so that is kept.
        info["host"] = "127.0.0.1:%d" % int(info["port"])
        if os.environ.get("KSP_BRIDGE_PORT"):
            info["port"] = int(os.environ["KSP_BRIDGE_PORT"])
        return info
    except (OSError, ValueError):
        raise BridgeError("KSP is not running (or is still starting up). Use ksp_start_game to launch it, then ksp_status.")


# --------------------------------------------------------------------------- how long may one call take?
#
# MCP clients differ: some abandon a tool call after 60 seconds, others allow hours or move long calls to
# the background. Rather than assume, the server measures. It starts with a budget every known client
# accepts, lets side-effect-free waits run a little past what has been proven, and remembers the outcome
# per client: a call that completes raises the budget, a cancelled or abandoned call pins the limit.

SAFE_CALL_S = 45.0          # accepted by every client seen so far
MAX_WAIT_S = 3600.0         # never wait longer than this in one call, whatever the client allows
RPC_SLICE_S = 30.0          # how long one request to the game may block; long waits are made of slices


class Limits:
    """Per-client record of the longest call that worked and the shortest that was cut off."""

    def __init__(self):
        self.lock = threading.Lock()
        self.client = "unknown"
        self.data = {}
        self.fixed = None
        env = os.environ.get("KSP_MCP_MAX_CALL_S")
        if env:
            try:
                self.fixed = max(5.0, float(env))
            except ValueError:
                pass
        self._load()

    def _path(self):
        d = ksp_dir()
        if d and os.path.isdir(os.path.join(d, "GameData", "AIBridge")):
            return os.path.join(d, "GameData", "AIBridge", "PluginData", "mcp_call_limits.json")
        return os.path.join(os.path.expanduser("~"), ".ksp_ai_bridge_call_limits.json")

    def _load(self):
        try:
            with open(self._path(), "r", encoding="utf-8") as f:
                self.data = json.load(f)
        except (OSError, ValueError):
            self.data = {}

    def _save(self):
        try:
            path = self._path()
            os.makedirs(os.path.dirname(path), exist_ok=True)
            # Merge into whatever is on disk so two servers (two sessions) do not erase each other's findings.
            merged = {}
            try:
                with open(path, "r", encoding="utf-8") as f:
                    merged = json.load(f)
            except (OSError, ValueError):
                merged = {}
            if self.client in self.data:
                merged[self.client] = self.data[self.client]
            else:
                merged.pop(self.client, None)
            with open(path, "w", encoding="utf-8") as f:
                json.dump(merged, f, indent=1)
        except OSError:
            pass

    def _entry(self):
        return self.data.setdefault(self.client, {})

    def set_client(self, info):
        name = (info or {}).get("name") or "unknown"
        with self.lock:
            self.client = str(name)

    def proven(self):
        """Longest duration known to work with this client."""
        with self.lock:
            return max(SAFE_CALL_S, float(self._entry().get("ok_max", 0)))

    def ceiling(self):
        """A duration known to be too long, or None."""
        with self.lock:
            v = self._entry().get("cut_min")
            return float(v) if v else None

    def budget(self, explore=False):
        """Seconds a call may take. With explore, go past what is proven to find out whether more works."""
        if self.fixed:
            return self.fixed
        proven, ceiling = self.proven(), self.ceiling()
        if ceiling is not None:
            return max(15.0, min(proven, ceiling - 12.0))
        if explore:
            return min(MAX_WAIT_S, proven * 2.0)
        return proven

    def record_ok(self, seconds):
        with self.lock:
            e = self._entry()
            if seconds > float(e.get("ok_max", 0)):
                e["ok_max"] = round(seconds, 1)
                # A proven duration at or above an old ceiling means the client was reconfigured or updated.
                if e.get("cut_min") and seconds >= float(e["cut_min"]) - 1.0:
                    e.pop("cut_min", None)
                self._save()

    def record_cut(self, seconds, how):
        with self.lock:
            e = self._entry()
            if not e.get("cut_min") or seconds < float(e["cut_min"]):
                e["cut_min"] = round(seconds, 1)
                e["cut_how"] = how
                if float(e.get("ok_max", 0)) >= seconds:
                    e["ok_max"] = round(max(0.0, seconds - 15.0), 1)
                self._save()

    def reset(self):
        with self.lock:
            self.data.pop(self.client, None)
            self._save()

    def describe(self):
        if self.fixed:
            return {"call_budget_s": self.fixed, "source": "KSP_MCP_MAX_CALL_S"}
        out = {"client": self.client, "call_budget_s": round(self.budget()), "longest_call_that_worked_s": round(self.proven())}
        ceiling = self.ceiling()
        if ceiling is not None:
            out["client_cut_a_call_at_s"] = round(ceiling)
        else:
            out["note"] = "no client limit seen yet; waits are allowed to run up to %d s to find out" % round(self.budget(explore=True))
        return out


LIMITS = Limits()


class CallContext:
    """State of one tools/call request: lets a long tool notice cancellation and report progress."""

    def __init__(self, server, request_id, progress_token, name):
        self.server = server
        self.id = request_id
        self.progress_token = progress_token
        self.name = name
        self.started = time.time()
        self.cancelled = threading.Event()
        self.exploring = False
        self.last_progress = 0.0

    def elapsed(self):
        return time.time() - self.started

    def progress(self, message):
        if self.server is None or self.progress_token is None:
            return
        if time.time() - self.last_progress < 8.0:
            return
        self.last_progress = time.time()
        self.server.send({"jsonrpc": "2.0", "method": "notifications/progress",
                          "params": {"progressToken": self.progress_token, "progress": round(self.elapsed()), "message": message}})


_local = threading.local()


def ctx():
    """The call context of the current thread (a detached one when run from the command line)."""
    c = getattr(_local, "ctx", None)
    if c is None:
        c = CallContext(None, None, None, "cli")
        _local.ctx = c
    return c


def rpc(method, params=None, timeout=30.0):
    """Call one bridge command; returns its result or raises BridgeError with the game's explanation."""
    timeout = min(float(timeout), SAFE_CALL_S)
    info = bridge_info()
    body = json.dumps({"method": method, "params": params or {}, "timeout": timeout}).encode("utf-8")
    req = urllib.request.Request(
        "http://127.0.0.1:%d/rpc" % int(info["port"]),
        data=body,
        headers={"Content-Type": "application/json", "X-AIBridge-Token": info["token"], "Host": info["host"]},
    )
    try:
        with urllib.request.urlopen(req, timeout=timeout + 15) as resp:
            reply = json.loads(resp.read().decode("utf-8"))
    except urllib.error.HTTPError as e:
        raise BridgeError("The game rejected the request (HTTP %d). If KSP was restarted, try again." % e.code)
    except (urllib.error.URLError, ConnectionError, TimeoutError, OSError) as e:
        raise BridgeError("Could not reach KSP: %s. The game may have closed or may be frozen on a loading screen; check with ksp_status, or launch it with ksp_start_game." % getattr(e, "reason", e))
    if not reply.get("ok"):
        raise BridgeError(reply.get("error") or "The game reported an unspecified error.")
    return reply.get("result")


# FORK: R4-280 (r4) -- a parameter the game's bridge does not know is ignored there, and for_s ignored leaves a throttle OPEN
# (a hop's 3 s burn ran 9 s). What the game's bridge names in each command's help, read once per game start (the bridge
# writes bridge.json anew then), so for_s is refused before it reaches a bridge that would ignore it.
_BRIDGE_HELP = {"key": None, "help": {}}

FOR_S_OLD = ("for_s refused, nothing sent: this game's AI Bridge is an older build that does not know for_s and would "
             "ignore it, leaving the throttle OPEN. Shut the throttle yourself instead: one ksp_flight_plan with the "
             "throttle, a wait step, then control throttle=0 (or the landing), or update the game's AI Bridge.")


def bridge_knows(method, word):
    """True when the game's bridge names this word in that command's help (read once per game start)."""
    info = bridge_info()
    try:
        stamp = os.path.getmtime(os.path.join(ksp_dir(), "GameData", "AIBridge", "PluginData", "bridge.json"))
    except OSError:
        stamp = None
    key = (info.get("token"), info.get("port"), stamp)
    if _BRIDGE_HELP["key"] != key:
        rows = rpc("help")
        _BRIDGE_HELP["help"] = {r.get("method"): str(r.get("help") or "") for r in (rows or []) if isinstance(r, dict)}
        _BRIDGE_HELP["key"] = key
    return word in _BRIDGE_HELP["help"].get(method, "")


def guard_for_s(method, params):
    """Refuse for_s (direct, or in a flight plan's control step) when the game's bridge would ignore it."""
    params = params if isinstance(params, dict) else {}
    if method == "control" and params.get("for_s") is not None:
        if not bridge_knows("control", "for_s"):
            raise BridgeError(FOR_S_OLD)
    elif method == "sequence_start":
        steps = params.get("steps")
        if isinstance(steps, str):
            try:
                steps = json.loads(steps)
            except ValueError:
                steps = []
        for n, step in enumerate(steps if isinstance(steps, list) else []):
            if not isinstance(step, dict) or step.get("do") != "control":
                continue
            inner = step.get("params") if isinstance(step.get("params"), dict) else {}
            if (step.get("for_s") is not None or inner.get("for_s") is not None) and not bridge_knows("control", "for_s"):
                raise BridgeError("steps[%d]: %s" % (n, FOR_S_OLD))


# FORK: R4-284 (r4) -- cargo and deployed science: refused on a game whose bridge is older than R4-284 (it would refuse the EVA
# action, and build a craft WITHOUT its "inventory" without a word). The game's help names science_deployed from that build on.
CARGO_OLD = ("refused, nothing sent: this game's AI Bridge is an older build without cargo and deployed science (R4-284: ksp_build "
             "\"inventory\", ksp_eva inventory/take/store/place/retrieve, ksp_science deployed). Update the game's AI Bridge first.")
CARGO_EVA = ("inventory", "cargo", "take", "store", "put_away", "place", "deploy", "set_down", "retrieve", "pick_up", "pickup")


def guard_cargo(method, params):
    """Refuse the R4-284 cargo features when the game's bridge does not have them."""
    params = params if isinstance(params, dict) else {}
    wants = False
    if method == "eva":
        # FORK: R4-425 (r5) -- board takes into= too (the part to board): that is not a cargo call
        act = str(params.get("action") or "").lower()
        wants = act in CARGO_EVA or any(params.get(k) is not None for k in ("from", "make_room")) or (params.get("into") is not None and act not in ("board", "enter", "get_in"))
    elif method == "build_craft":
        parts = params.get("parts")
        if isinstance(parts, str):
            try:
                parts = json.loads(parts)
            except ValueError:
                parts = []
        wants = any(isinstance(p, dict) and (p.get("inventory") is not None or (isinstance(p.get("radial"), dict) and p["radial"].get("inventory") is not None))
                    for p in (parts if isinstance(parts, list) else []))
    elif method == "sequence_start":
        steps = params.get("steps")
        if isinstance(steps, str):
            try:
                steps = json.loads(steps)
            except ValueError:
                steps = []
        for n, step in enumerate(steps if isinstance(steps, list) else []):
            if isinstance(step, dict) and step.get("do") in ("eva", "build_craft"):
                inner = step.get("params") if isinstance(step.get("params"), dict) else step
                try:
                    guard_cargo(step["do"], inner)
                except BridgeError as e:
                    raise BridgeError("steps[%d]: %s" % (n, e))
        return
    if wants and not bridge_knows("science_deployed", "Deployed"):
        raise BridgeError(CARGO_OLD)


def game_running():
    try:
        info = bridge_info()
        req = urllib.request.Request("http://127.0.0.1:%d/health" % int(info["port"]), headers={"Host": info["host"]})
        with urllib.request.urlopen(req, timeout=3) as resp:
            return resp.status == 200
    except Exception:
        return False


EVENT_CURSOR = {"id": None}


def note_events(result):
    """Remember the newest flight event seen so the next wait reports everything after it."""
    if isinstance(result, dict) and isinstance(result.get("last_event_id"), (int, float)):
        EVENT_CURSOR["id"] = int(result["last_event_id"])
    return result


def join_watched(kept, part):
    """The series a slice of a wait watched, added to those of the slices before it (see ksp_wait's watch)."""
    if not isinstance(part, dict):
        return kept
    if kept is None:
        return {k: (list(v) if isinstance(v, list) else v) for k, v in part.items()}
    # FORK: cs23 -- F22: a slice ends with a sample and the next begins with one, at the same game time: the repeats left out; upstream: all kept, so t_s showed 30.0 three times
    last = kept["ut"][-1] if isinstance(kept.get("ut"), list) and kept["ut"] else None
    ut = part.get("ut") if isinstance(part.get("ut"), list) else []
    skip = 0
    while last is not None and skip < len(ut) and isinstance(ut[skip], (int, float)) and ut[skip] <= last:
        skip += 1
    for k, v in part.items():
        if isinstance(v, list) and isinstance(kept.get(k), list):
            kept[k].extend(v[skip:])
        else:
            kept[k] = v
    return kept


def finish_watched(w, most=120):
    """Times as seconds from the first sample; at most so many samples, evenly taken."""
    ut = w.pop("ut", None) or []
    names = [k for k, v in w.items() if isinstance(v, list)]
    n = len(ut)
    if n > most:
        pick = [round(i * (n - 1) / (most - 1)) for i in range(most)]
        ut = [ut[i] for i in pick]
        for k in names:
            w[k] = [w[k][i] for i in pick if i < len(w[k])]
        w["every_s"] = round((ut[-1] - ut[0]) / max(1, len(ut) - 1), 2) if len(ut) > 1 else w.get("every_s")
    w["t_s"] = [round(t - ut[0], 1) for t in ut] if ut else []
    return w


def wait_in_game(until, total_s, stop_on_event=True, watch=None, every_s=None, stop_on_contract=None):
    """Wait for conditions in slices short enough for any client, up to total_s, honouring cancellation."""
    c = ctx()
    deadline = time.time() + total_s
    first = True
    watched = None
    # FORK: cs14 -- F04: the whole wait's times and events, not the last slice's
    began, game_s, kept_events = time.time(), 0.0, []
    # FORK: cs18 -- sec. 3.10: the events of the whole wait not given back, the game's count for each slice and those cut here to the last 40
    not_shown = 0
    while True:
        remaining = deadline - time.time()
        if c.cancelled.is_set():
            raise BridgeError("The wait was cancelled by the client.")
        slice_s = max(0.5, min(RPC_SLICE_S, remaining))
        params = {"timeout_s": slice_s, "stop_on_event": stop_on_event}
        if until:
            params["until"] = until
        # FORK: R4-340 (r4) -- unset: the game's default (true without an until, false with one)
        if stop_on_contract is not None:
            params["stop_on_contract"] = bool(stop_on_contract)
        if watch:
            params["watch"] = watch
            # (the spacing for the whole wait, not for each slice of it)
            params["every_s"] = every_s if every_s else max(0.5, total_s / 40.0)
        if EVENT_CURSOR["id"] is not None:
            params["since_event"] = EVENT_CURSOR["id"]
        result = rpc("wait", params, timeout=slice_s + 8)
        first = False
        note_events(result)
        if watch:
            watched = join_watched(watched, result.pop("watched", None))
        # FORK: cs14 -- F04: upstream returned the last slice's waited_real_s, game_time_passed_s and events only
        game_s += result.get("game_time_passed_s") or 0
        kept_events.extend(result.get("events") or [])
        not_shown += result.pop("events_not_shown", 0) or 0
        result["waited_real_s"] = round(time.time() - began, 1)
        if "game_time_passed_s" in result:
            result["game_time_passed_s"] = round(game_s, 1)
        if kept_events:
            result["events"] = kept_events[-40:]
        if not_shown + max(0, len(kept_events) - 40) > 0:
            result["events_not_shown"] = not_shown + max(0, len(kept_events) - 40)
        if result.get("stopped_because") != "timeout" or deadline - time.time() <= 0.5:
            if watched is not None:
                result["watched"] = finish_watched(watched)
            return result
        v = result.get("vessel") or {}
        c.progress(str(v.get("autopilot") or v.get("flight_plan") or v.get("situation") or "waiting"))


def settle_scene(error_text, budget_s):
    """A scene change outlasted one request to the game: keep watching until it is ready or time is up."""
    if "Still working" not in error_text:
        raise BridgeError(error_text)
    c = ctx()
    deadline = c.started + budget_s
    while time.time() < deadline - 2:
        time.sleep(2.0)
        try:
            st = rpc("status", timeout=10)
        except BridgeError:
            continue
        if st.get("scene_ready") and st.get("scene") != "loading":
            st["note"] = "The operation took longer than one request; this is the state after it finished."
            return st
        c.progress("game is loading")
    raise BridgeError("KSP is still busy loading. Call ksp_status in a few seconds to see the result before repeating the command.")


def slow_rpc(method, params=None):
    """Commands that may load a scene: wait for the game within the call budget instead of failing early."""
    budget = LIMITS.budget()
    try:
        return rpc(method, params, timeout=min(SAFE_CALL_S, budget - 3))
    except BridgeError as e:
        return settle_scene(str(e), budget - 3)


# --------------------------------------------------------------------------- formatting helpers


def dumps(obj):
    return json.dumps(obj, ensure_ascii=False, separators=(", ", ": "))


def text(obj):
    return [{"type": "text", "text": obj if isinstance(obj, str) else dumps(obj)}]


def clean(args, *names):
    """Pick the named arguments that were actually supplied."""
    return {n: args[n] for n in names if n in args and args[n] is not None}


def parts_table(result):
    lines = ["%d parts match, showing %d." % (result.get("matched", 0), result.get("returned", 0))]
    if "categories" in result:
        lines.append("Categories: " + ", ".join("%s (%d)" % kv for kv in result["categories"].items()))
    if "from" in result:
        lines.append("Parts come from: " + ", ".join("%s (%d)" % kv for kv in result["from"].items())
                     + ". Anything not stock or an expansion is a mod's; search with mod=<name> to see only its parts.")
    if "themes" in result:
        lines.append("Looks parts come in (give one as 'theme' to ksp_build, or as a part's 'variant'): " + ", ".join("%s (%d parts)" % kv for kv in result["themes"].items()))
    for p in result.get("parts", []):
        bits = [p["name"], '"%s"' % p["title"], p["category"]]
        if p.get("from"):
            bits.append("from the mod " + p["from"] if p["from"] not in ("Making History", "Breaking Ground") else p["from"])
        if p.get("variants"):
            bits.append("%s looks" % p["variants"])
        mass = "%st" % p["dry_mass_t"]
        if "wet_mass_t" in p:
            mass = "%st full / %st empty" % (p["wet_mass_t"], p["dry_mass_t"])
        bits.append(mass)
        bits.append("cost %s" % p.get("cost"))
        if p.get("size"):
            bits.append("size " + p["size"])
        if p.get("ends_m"):   # FORK: R4-100 (r4) -- an adapter's two ends, measured
            bits.append("ends: " + ", ".join("%s %s m across" % kv for kv in p["ends_m"].items()))
        engines = [p["engine"]] if "engine" in p else p.get("engine_modes", [])
        for e in engines:
            s = "engine%s: %s kN vac / %s kN sea level, Isp %s / %s, %s" % (
                " (" + e["mode"] + ")" if e.get("mode") else "", e["thrust_vac_kn"], e["thrust_asl_kn"], e["isp_vac"], e["isp_asl"], e["propellants"])
            if "gimbal_deg" in e:
                s += ", gimbal %s°" % e["gimbal_deg"]
            if e.get("throttleable") is False:
                s += ", no throttle"
            bits.append(s)
        if "resources" in p:
            bits.append("holds " + ", ".join("%s %s" % kv for kv in p["resources"].items()))
        if "crew" in p:
            bits.append("crew %s" % p["crew"])
        if "command" in p:
            bits.append(p["command"])
        if "decoupler" in p:
            d = p["decoupler"]
            bits.append("decoupler (%s%s)" % (d["kind"], ", releases its '%s' side" % d["releases_node"] if d.get("releases_node") else ""))
        for key, label in (("sas_level", "SAS level"), ("reaction_wheel_torque", "reaction wheel"), ("rcs_thrust_kn", "RCS kN"), ("solar_ec_per_s", "solar EC/s")):
            if key in p:
                bits.append("%s %s" % (label, p[key]))
        if "antenna" in p:
            bits.append("antenna %s (%s)" % (p["antenna"]["power"], p["antenna"]["type"]))
        if p.get("traits"):
            bits.append(", ".join(p["traits"]))
        nodes = p.get("stack_nodes") or []
        attach = "stack nodes: " + ("/".join(nodes) if nodes else "none")
        if p.get("attaches_radially"):
            attach += "; can mount radially"
        if p.get("accepts_radial_children") is False:
            attach += "; nothing can mount on its side"
        bits.append(attach)
        if "locked" in p:
            bits.append("LOCKED: " + p["locked"])
        lines.append(" | ".join(str(b) for b in bits))
    return "\n".join(lines)


# --------------------------------------------------------------------------- tools

TOOLS = []


def tool(name, description, properties=None, required=None, read_only=False, title=None):
    def register(fn):
        schema = {"type": "object", "properties": properties or {}, "additionalProperties": False}
        if required:
            schema["required"] = required
        entry = {
            "name": name,
            "description": " ".join(description.split()),
            "inputSchema": schema,
            "annotations": {"title": title or name, "readOnlyHint": read_only, "openWorldHint": False},
            "_fn": fn,
        }
        TOOLS.append(entry)
        return fn
    return register


NUM = {"type": "number"}
STR = {"type": "string"}
BOOL = {"type": "boolean"}


def enum(*values):
    return {"type": "string", "enum": list(values)}


def desc(schema, description):
    out = dict(schema)
    out["description"] = description
    return out


# ---- session ---------------------------------------------------------------

# FORK: cs06 -- bridge_build in the description; upstream's has no build
# FORK: R4-38 (r4) -- clock (the game-time rate) in the description
# FORK: cs67 (r4) -- simulation in the description
# FORK: R4-325 (r4) -- memory in the description
@tool("ksp_status",
      """Start here. Reports whether KSP is running and where the game is: scene (main_menu, space_center, vab,
      sph, flight, tracking_station), current save, game time, the active vessel or the craft in the editor,
      and any popup dialog that is blocking the screen. bridge_build: the bridge build the game loaded
      (its time, as AIBridge.Core.<stamp>.bin is named); bridge_sha256: its bytes (the same build in two games
      shows the same value). utc_now: the real time in UTC (also when the game is not running); game_started:
      when this game was started, in UTC. clock: game_time_rate (game s per real s over the last 10 s; below
      0.95 the frame rate is too low for game time to keep up, see the flight event), fps, frame_cap,
      physics_frame_dt_limit. settle (in flight): seconds since the last scene load, switch, unpack or clock jump,
      and what a powered start would still wait for. multiplayer: a summary line (time: in step, BEHIND by N s,
      SYNC PENDING and why) and what needs acting on. all=true also gives,
      in the same reply, the whole multiplayer block, the flown vessel's telemetry (as ksp_vessel) and the
      whole weather report (as ksp_weather): everything at once. mcp_hash: the MCP tool script this session runs
      (in every reply); mcp_release, mcp_loaded, mcp_from: more on it (in the first reply, and with all=true).
      bridge_commit: the git commit the bridge was built from. simulation: true while
      Simulation mode is on (ksp_sim): craft placed and the clock set by hand, in a game of your own. memory:
      the game's own memory (used_gib) against what it may use (limit_gib: its container's limit, else the
      machine's), used_pct, craft_in_game, swapped_out_gib; from 75 % a warning (also in ksp_sim's place and
      spawn replies): at the limit the system kills the game, so remove test craft no longer needed (ksp_vessels
      terminate) and load the game again.""",
      {"all": BOOL}, read_only=True, title="KSP status")
def t_status(a):
    if not game_running():
        d = ksp_dir()
        if not d:
            raise BridgeError("Kerbal Space Program was not found. Set KSP_DIR for this MCP server.")
        # FORK: cs47 -- the MCP script's release beside the game's
        return text(dict({"ksp_running": False, "ksp_dir": d, "utc_now": time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime()),
                          "next": "Call ksp_start_game to launch KSP (takes one to two minutes)."}, **MCP_LOADED))
    global _MCP_TOLD
    status = note_events(rpc("status", {"all": True} if a.get("all") else None))  # FORK: R4-46 (r4) -- the whole multiplayer block with all=true
    if isinstance(status, dict):
        # FORK: R4-46 (r4) -- the script's release once a session (and with all=true), not in every status
        if a.get("all") or not _MCP_TOLD:
            status = dict(status, **MCP_LOADED)  # FORK: cs47
            _MCP_TOLD = True
        else:   # FORK: R4-318 (r4) -- the script's hash in every reply, so the version check works at any time
            status["mcp_hash"] = MCP_LOADED.get("mcp_hash")
        status["oversight"] = OVERSIGHT  # FORK: cs52
        if MP_DIRECTOR_TEXT:  # FORK: cs65
            status["mp_director"] = {"session": MP_DIRECTOR, "servers": MP_SERVERS}
    if not a.get("all"):
        return text(status)
    # (everything at once: the craft's telemetry in flight, the weather in flight and at the space centre)
    out = {"status": status}
    scene = status.get("scene") if isinstance(status, dict) else None
    if scene == "flight":
        try:
            out["vessel"] = rpc("vessel", {})
        except BridgeError as problem:
            out["vessel"] = {"error": str(problem)}
    if scene in ("flight", "space_center"):
        try:
            out["weather"] = rpc("weather", {})
        except BridgeError as problem:
            out["weather"] = {"error": str(problem)}
    return text(out)


def launch_command(d):
    if sys.platform == "darwin":
        # FORK: two copies on one Mac (KSP and KSP-LMP2) share a bundle id, so a plain `open` of one may only bring
        # the other, already running, to the front: -n starts a new instance of this exact app (2026-12-06)
        return ["open", "-n", "-a", os.path.join(d, "KSP.app")]
    if os.name == "nt":
        return [os.path.join(d, "KSP_x64.exe")]
    return [os.path.join(d, "KSP.x86_64")]


@tool("ksp_start_game",
      """Launch Kerbal Space Program if it is not running. Loading takes one to two minutes, longer than one
      call can wait, so this usually returns "still loading": poll ksp_status every 30 seconds until the
      scene is main_menu, then load a save with ksp_saves (or pass 'save' here when KSP is already up).""",
      {"save": desc(STR, "Name of a save to load once the main menu is up.")}, title="Start KSP")
def t_start(a):
    note = "KSP was already running."
    if not game_running():
        d = ksp_dir()
        if not d:
            raise BridgeError("Kerbal Space Program was not found. Set KSP_DIR for this MCP server.")
        try:
            subprocess.Popen(launch_command(d), cwd=d, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
        except OSError as e:
            raise BridgeError("Could not start KSP: %s" % e)
        note = "KSP launched."
        deadline = time.time() + LIMITS.budget() - 5
        ready = False
        while time.time() < deadline:
            time.sleep(4)
            ctx().progress("KSP is loading")
            if ctx().cancelled.is_set():
                break
            if game_running():
                try:
                    if rpc("status", timeout=10).get("scene") != "loading":
                        ready = True
                        break
                except BridgeError:
                    pass
        if not ready:
            return text(note + " It takes one to two minutes to load. Call ksp_status again in about 30 seconds; once it reports scene main_menu, load a save with ksp_saves.")
    if a.get("save"):
        return text({"note": note, "status": slow_rpc("load_save", {"name": a["save"]})})
    return text({"note": note, "status": rpc("status")})


@tool("ksp_saves",
      """Save games. action=list shows them; load opens one (ends at the Space Center); new creates a save
      (mode sandbox, science or career; sandbox has every part unlocked and no money) and opens it, at stock Normal
      difficulty but with Kerbal and part G-limits on, as on our servers (a crew can black out under long high g,
      a part over its g limit, 50 g for most, breaks off; kerbal_g_limits=false or part_g_limits=false for the
      stock setting, off).""",
      {"action": enum("list", "load", "new"), "name": STR, "mode": enum("sandbox", "science", "career"), "kerbal_g_limits": BOOL,
       "part_g_limits": BOOL},
      ["action"], title="Save games")
def t_saves(a):
    action = a["action"]
    if action == "list":
        return text(rpc("list_saves"))
    if not a.get("name"):
        raise BridgeError("Give the save's name.")
    if action == "load":
        return text(slow_rpc("load_save", {"name": a["name"]}))
    return text(slow_rpc("new_save", clean(a, "name", "mode", "kerbal_g_limits", "part_g_limits")))


@tool("ksp_goto",
      """Change scene: space_center, vab (rocket editor), sph (plane editor), tracking_station or main_menu.
      Leaving a flight only works when KSP can save it (landed or in a stable orbit with engines off);
      otherwise use ksp_flight_save with action recover or revert.""",
      {"scene": enum("space_center", "vab", "sph", "tracking_station", "main_menu")}, ["scene"], title="Change scene")
def t_goto(a):
    return text(slow_rpc("goto", {"scene": a["scene"]}))


# FORK: R4-6 (r4) -- the map's distance units; a craft in focus framed; focus in the flight view
CAMERA_PROPS = {
    "view": desc(enum("flight", "map"), "In flight: the normal chase view or the orbital map."),
    "fit": desc(BOOL, "Frame the whole craft (editor and flight view; map: the craft it is on)."),
    "distance": desc(NUM, "Camera distance: metres in the flight view; in the map its own units of 6 km (Kerbin's radius is 100): a few hundred shows Kerbin whole, 5000 the Mun's orbit. Leave it out with a craft in focus: it is framed."),
    "pitch": desc(NUM, "Camera elevation in degrees."),
    "heading": desc(NUM, "Camera compass direction in degrees."),
    # FORK: cs12 -- any vessel by name or id; upstream: "Map view: a body name or 'vessel' to centre on."
    "focus": desc(STR, "Map view and the tracking station: a body name, 'vessel' (the active one), or any vessel's name or id from ksp_vessels list to centre on (in the tracking station it is selected too); a craft is framed close, with the world below it. Flight view: 'vessel' or a craft near enough to be drawn, framed by its size."),
}


# FORK: R4-5 (r4) -- save, and the kept file's name in the reply
@tool("ksp_screenshot",
      """Look at the game. Returns the current frame as an image; optionally moves the camera first. Use it to
      check a craft you built, confirm an orbit in the map view, or see what a popup says. Telemetry tools
      are cheaper and more precise for numbers. The full-size picture is kept in the game's Screenshots folder;
      the reply names the file.""",
      dict(CAMERA_PROPS, max_width=desc(NUM, "Image width in pixels, default 800."),
           save=desc(BOOL, "Keep the full-size picture in the game's Screenshots folder (default true).")),
      read_only=True, title="Screenshot")
def t_screenshot(a):
    params = clean(a, "view", "fit", "distance", "pitch", "heading", "focus", "max_width", "save")
    params.setdefault("max_width", 800)
    r = rpc("screenshot", params, timeout=40)
    note = "Screenshot %dx%d" % (r.get("width", 0), r.get("height", 0))
    if r.get("file"):
        note += "; saved %s (%s)" % (r["file"], r.get("file_size", "full size"))
    elif r.get("file_error"):
        note += "; not saved: %s" % r["file_error"]
    return [
        {"type": "image", "data": r["base64"], "mimeType": r.get("mime", "image/jpeg")},
        {"type": "text", "text": note + "."},
    ]


# FORK: R4-44 (r4) -- scene changes are ksp_goto's, not a button
@tool("ksp_ui",
      """Deal with on-screen UI. action=dialogs lists open popups with their text and buttons; click_dialog
      presses a popup button by its label; buttons lists visible labelled buttons anywhere on screen;
      click presses one of those by label. Use this when ksp_status reports open_dialogs. To change scene
      (Tracking Station, VAB, SPH, space centre, main menu) use ksp_goto, not a button.
      Clean views (people watching the screen, pictures): action=hide or show with window=interface (the game's
      whole interface, as its F2 key; LunaMultiplayer's window goes away and comes back with it), panel (the AI
      Bridge panel; hidden stays hidden in later runs) or lmp (LunaMultiplayer's window; remember=true makes later
      runs start that way). action=minimize or expand folds the AI Bridge panel to one line or opens it.
      action=windows reports what is shown. Put the interface back before you need its buttons.""",
      # FORK: cs62 -- hide, show, minimize, expand, windows; window, remember
      {"action": enum("dialogs", "click_dialog", "buttons", "click", "hide", "show", "minimize", "expand", "windows"),
       "label": desc(STR, "Button text to press, or a filter for 'buttons'."),
       "window": desc(enum("interface", "panel", "lmp"), "action=hide or show: what to hide or show."),
       "remember": desc(BOOL, "With window=lmp: start every later run of the game with LunaMultiplayer's window this way.")},
      ["action"], title="Game UI")
def t_ui(a):
    action = a["action"]
    # FORK: cs62 -- the bridge's ui_windows
    if action == "windows":
        return text(rpc("ui_windows"))
    if action in ("minimize", "expand"):
        return text(rpc("ui_windows", {"panel": action}))
    if action in ("hide", "show"):
        window = a.get("window")
        if window not in ("interface", "panel", "lmp"):
            raise BridgeError("Give 'window': interface, panel or lmp.")
        params = {window: action}
        if window == "lmp" and a.get("remember"):
            params["remember"] = True
        return text(rpc("ui_windows", params))
    if action == "dialogs":
        return text(rpc("dialogs"))
    if action == "buttons":
        return text(rpc("ui_buttons", {"search": a.get("label") or ""}))
    if not a.get("label"):
        raise BridgeError("Give 'label': the text on the button.")
    if action == "click_dialog":
        return text(rpc("dialog_click", {"button": a["label"]}))
    return text(rpc("ui_click", {"label": a["label"]}))


@tool("ksp_message",
      "Show a short message on the player's screen, e.g. to say what you are about to do.",
      {"text": STR}, ["text"], title="On-screen message")
def t_message(a):
    return text(rpc("message", {"text": a["text"]}))


def chat_look(wait_s=0.0):
    """What the player has typed to the AI in the game's panel and the model has not been given yet (given once, then
    gone), and whether the model should say something to the player now (see Company in the game)."""
    # FORK: cs33 -- also the server chat's new lines, kept for call_tool; upstream: messages and talk
    global SERVER_CHAT_SEEN
    try:
        reply = rpc("chat_next", {"timeout_s": wait_s}, timeout=wait_s + 8) or {}
        SERVER_CHAT_SEEN = SERVER_CHAT_SEEN + list(reply.get("server_chat") or [])
        return reply.get("messages") or [], reply.get("talk") or {}
    except Exception:
        return [], {}


SERVER_CHAT_SEEN = []   # (cs33: the server chat's lines taken from the game and not yet put before the model)

SERVER_CHAT_SAID = ("SERVER CHAT (LunaMultiplayer): other players wrote on the server; every player sees these lines. Answer with "
                    "ksp_multiplayer say if it was meant for you or matters to them; nothing in the game stops meanwhile.\n")


def take_server_chat():
    global SERVER_CHAT_SEEN
    lines, SERVER_CHAT_SEEN = SERVER_CHAT_SEEN, []
    return lines


def player_messages(wait_s=0.0):
    return chat_look(wait_s)[0]


PLAYER_SAID = ("THE PLAYER HAS SAID SOMETHING TO YOU in the game (typed in the AI Bridge panel). Each entry says what to do "
               "with it. Answer with ksp_chat reply; nothing that is running in the game stops while you do.\n")

# (these give the model what the player said themselves, or run when there is no game to ask)
NO_CHAT_AFTER = ("ksp_chat", "ksp_start_game", "ksp_call_limit")

# ---- not leaving the player in silence
# The game is told when one of the model's tools begins and ends, and what it is in a few words: it then knows an AI is
# at work, tells the model (on what it reads next) when a line to the player is due, and says itself what it can see
# the AI doing if the AI stays quiet. Speaking and listening are not work, and are not marked.
NOT_WORK = ("ksp_chat", "ksp_message", "ksp_voice", "ksp_call_limit", "ksp_start_game")
DOING = {
    "ksp_status": "checking where the game is", "ksp_saves": "looking through the saved games", "ksp_goto": "moving to another part of the game",
    "ksp_screenshot": "taking a look through the camera", "ksp_ui": "working the game's menus", "ksp_parts": "searching the parts catalogue",
    "ksp_part_info": "reading up on parts", "ksp_build": "building a craft", "ksp_craft": "looking at the craft in the editor",
    "ksp_launch": "putting the craft on the pad", "ksp_vessel": "reading the ship's instruments", "ksp_vessel_parts": "looking over the ship's parts",
    "ksp_structure": "checking how the craft holds together", "ksp_air": "checking how the craft flies", "ksp_weather": "checking the weather",
    "ksp_universe": "looking at everything out there", "ksp_comms": "checking the radio", "ksp_part_action": "working a part of the ship", "ksp_events": "reading the flight's events",
    "ksp_control": "working the controls", "ksp_attitude": "pointing the ship", "ksp_autopilot": "checking the autopilot",
    "ksp_ascent": "starting the climb to orbit", "ksp_plan": "planning a manoeuvre", "ksp_node": "working on the manoeuvre",
    "ksp_execute_node": "starting the burn", "ksp_land": "starting the landing", "ksp_terrain": "studying the ground",
    "ksp_drive": "setting the rover on its way", "ksp_fly": "setting the aircraft's autopilot", "ksp_dock": "working on the docking",
    "ksp_eva": "working with the kerbal outside", "ksp_wait": "waiting on the ship", "ksp_warp": "warping time ahead",
    "ksp_flight_save": "saving or restoring the flight", "ksp_bodies": "looking up the worlds", "ksp_vessels": "looking over the ships in flight",
    "ksp_science": "seeing to the science", "ksp_flight_plan": "running a flight plan", "ksp_raw": "using one of the bridge's own commands",
    # FORK: cs02
    "ksp_contracts": "looking at the contracts",
    # FORK: cs03
    "ksp_research": "looking at the research", "ksp_milestones": "looking at the world firsts",
    # FORK: cs09
    "ksp_crew": "looking at the crew",
    # FORK: cs10
    "ksp_space_center": "looking at the space centre",
    # FORK: cs04
    "ksp_debug": "checking the game's locks and log",
    # FORK: cs27
    "ksp_multiplayer": "checking on the other players",
    # FORK: cs34
    "ksp_resources": "seeing to the craft's fuel",
}
SAY_NOW = ("SAY A LINE TO THE PLAYER NOW. %s They are watching the game, not this chat, and silence looks to them like nothing "
           "happening. Call ksp_chat reply with one short plain sentence (what you just found or did, and what you are doing next), "
           "then carry on with the work. Do the same about every %d seconds until you are done, and end with the result.")
_work = {"n": 0, "lock": threading.Lock()}


def work_mark(name, begins, mark=None):
    """Tell the game that one of the model's tools has begun (returns its mark) or ended. Never fails a tool."""
    if name in NOT_WORK:
        return None
    try:
        if begins:
            with _work["lock"]:
                _work["n"] += 1
                mark = "%d-%d" % (os.getpid(), _work["n"])
        if mark is not None:
            rpc("chat_work", {"id": mark, "tool": name, "doing": DOING.get(name, "using " + name), "begins": bool(begins)}, timeout=5)
    except Exception:
        pass
    return mark


# FORK: cs08
STILL_HERE_S = 60
STILL_HERE_STOP = threading.Event()  # FORK: cs47 -- set by shutdown()


def start_still_here():
    """While this server runs (its AI's session is open), tell the game about once a minute that an AI is still here,
    so that the panel can tell a quiet AI from none. Never fails and never prints; the game does not count it."""
    def beat():
        while not STILL_HERE_STOP.is_set():
            try:
                rpc("chat_here", {}, timeout=5)
            except Exception:
                pass
            STILL_HERE_STOP.wait(STILL_HERE_S)
    threading.Thread(target=beat, name="still-here", daemon=True).start()


def speak_reply(words):
    """In the voice edition, while the ship's voice is in use, what the model says to the player is said aloud too."""
    if not VOICE_EDITION:
        return False
    try:
        ksp_voice = voice_module()  # FORK: cs47
        if not ksp_voice.in_use():
            return False
        ksp_voice.speaker().say(words, caption=False, by="ai")
        return True
    except Exception:
        return False


@tool("ksp_chat",
      """Talk with the player. They can type to you in the game's AI Bridge panel at any time, as a question
      (Ask), an instruction (Tell) or just a message, and it reaches you by itself: ksp_wait and ksp_warp end
      at once with it in "player_messages", and it is added to the end of any other tool's result. 'reply'
      answers: it appears in the panel's conversation and on their screen, so keep it to a sentence or three,
      plain words, real numbers. 'listen_s' waits that long for their next message when you have nothing else
      to do. A QUESTION is answered without changing anything: autopilot programs and flight plans keep
      running in the game while you answer, so look up what you need (ksp_vessel, ksp_structure, ...), reply,
      and go back to exactly what you were doing (usually the same ksp_wait). An INSTRUCTION is carried out,
      and overrides your plan where the two conflict: say in a reply what you are going to do, then do it.
      Do not leave them in silence: reply at once with a first short line when you are given something to
      do, and again about every 20 seconds while you work on it (a tool result says when one is due). With
      the ship's voice in use a reply is spoken as well as shown.""",
      {"reply": desc(STR, "What to say to the player."),
       "listen_s": desc(NUM, "Wait up to this many real seconds for the player's next message (default 0: do not wait).")},
      title="Talk with the player")
def t_chat(a):
    out = {}
    if a.get("reply"):
        rpc("chat_reply", {"text": a["reply"]})
        out["shown_to_player"] = True
        if speak_reply(a["reply"]):
            out["spoken_too"] = True
    c = ctx()
    wanted = max(0.0, min(MAX_WAIT_S, float(a.get("listen_s") or 0)))
    allowed = max(0.0, min(wanted, LIMITS.budget(explore=True) - c.elapsed() - 4))
    c.exploring = allowed > LIMITS.proven()
    deadline = time.time() + allowed
    messages = player_messages()
    while not messages and time.time() < deadline - 0.2:
        if c.cancelled.is_set():
            raise BridgeError("Listening was cancelled by the client.")
        messages = player_messages(max(0.5, min(RPC_SLICE_S, deadline - time.time())))
        if not messages:
            c.progress("listening for the player")
    out["player_messages"] = messages
    if wanted and not messages:
        out["note"] = "Nothing from the player yet." + (" (Returned at this client's call budget; call again to keep listening.)" if allowed < wanted - 1 else "")
    return text(out)


# ---- building --------------------------------------------------------------

@tool("ksp_parts",
      """Search the parts catalog of this install: the game's own parts and those of every mod the player
      has installed, which are used exactly like the game's own. Returns real numbers (mass, thrust, Isp, fuel
      capacity, attach nodes) and the exact part 'name' that ksp_build needs. With no arguments it lists the
      categories, which mods have put parts in, and the looks (themes) parts come in. Never guess part names
      or statistics; look them up here.""",
      {"search": desc(STR, "Words to look for in the part name or title, e.g. 'terrier', 'FL-T', 'decoupler 2.5'."),
       "mod": desc(STR, "Only parts from this mod (its folder name in GameData), or 'stock', 'Making History', 'Breaking Ground'."),
       "category": desc(STR, "Pods, FuelTank, Engine, Control, Structural, Coupling, Payload, Aero, Ground, Thermal, Electrical, Communication, Science, Cargo, Robotics, Utility."),
       "limit": desc(NUM, "Maximum parts to return (default 40)."),
       "include_locked": desc(BOOL, "Career/science saves: also show parts that are not researched yet.")},
      read_only=True, title="Parts catalog")
def t_parts(a):
    params = clean(a, "search", "category", "mod", "include_locked")
    params["limit"] = int(a.get("limit") or 40)
    return text(parts_table(rpc("list_parts", params)))


@tool("ksp_part_info",
      "Full details for specific parts: node positions, dimensions, modules, description.",
      {"names": {"type": "array", "items": STR, "description": "Part names from ksp_parts."}}, ["names"], read_only=True, title="Part details")
def t_part_info(a):
    return text(rpc("part_info", {"names": a["names"]}))


# FORK: cs11 -- the pre-flight checks in the reply
# FORK: R4-66 (r4) -- ring copies turn with their parent copy; the landing_stance block; shift/outset, openings, feet direction
# FORK: cs68 (r4) -- a part off what it is attached to is refused (was a warning); the attach test in 'preflight'
# FORK: R4-147 (r4) -- aero_stability's top_warning
BUILD_DESCRIPTION = """Design and assemble a craft, save it and open it in the editor. Returns mass, cost and the stock
delta-v and thrust-to-weight for every stage, plus design warnings. Build, read the numbers, adjust, build again.
'preflight' in the reply is the game's own pre-flight checks for it, as its Launch button runs them (part count
against the VAB's or SPH's level, size and mass against the pad's or runway's (outside a career, which has
no building limits, craft.career_levels says the lowest levels a career would need), experimental parts, cost, a
control source, with the crew the editor puts aboard: control_checked_with says which; an uncrewed launch needs
a probe core, so check it with ksp_launch check_only=true uncrewed=true), and the bridge's own test that every
part touches the part it is attached to ('attached'; any part off it is listed in 'gaps'): 'stops' would refuse the launch,
'warnings' too unless the player agrees; fix them before launching (in a career the limits grow with the
buildings' upgrades: ksp_space_center).

'parts' is a list; the FIRST entry is the root and should be the topmost command pod or probe core (for an
aircraft: the cockpit at the nose). Every later entry attaches to an earlier one:
  {"id": "tank1", "part": "fuelTank", "on": "pod"}                  stacked under 'pod' (its free bottom node)
  {"id": "chute", "part": "parachuteSingle", "on": "pod", "node": "top"}      on a named node of the parent
  {"id": "dec", "part": "radialDecoupler", "on": "tank1", "radial": {"count": 2}}   on the SIDE, 2-fold symmetry
  {"id": "srb", "part": "solidBooster.v2", "on": "dec", "radial": {}}        on each decoupler, pointing outward
  {"id": "fins", "part": "basicFin", "on": "tank1", "radial": {"count": 4, "height": -1.2, "angle": 45}}
Fields: part (exact name from ksp_parts), id (your label), on (parent id), node (parent's stack node, default
its free 'bottom'; a node pointing back into the part below is never taken unasked: the build stops and says
which to name), my_node (which of this part's nodes to use: "bottom" turns this part over, and only this part;
the parts hung on it stay upright, as in the editor, so turn each one that must point the other way), rotate (degrees), resources
{"LiquidFuel": 90} to part-fill a tank, fields {"thrustPercentage": 60} for tweakables, autostrut
(root | heaviest | grandparent; also accepted once at the top level for every part), rigid (true), actions
(the part's actions in action groups, below).
radial: {count (copies round the parent), angle (degrees round the parent), height (metres along the parent's
own length from its centre), side (right | left | top | bottom | front | back, in the craft's axes),
right / up / forward (metres from the parent's origin in the craft's axes, to slide the mount point),
mirror (true: a left/right pair, as in the SPH), orient (down, up... swings the part about its mount), flat (true:
the part stands square to the side asked for, whatever the slant of the beam under the spot: use it on a girder),
incidence and dihedral (degrees, for wings: leading edge up, tips up), shift (metres along the parent's
length) and outset (metres straight out of that side, away from the parent: DOWN on a "bottom" mount); both
move the part off the parent's surface}. Every part must touch the part it is attached to: a part whose mount
point is more than 0.05 m off it (by outset or shift, or a copy round a parent that is not round) is refused,
since the game would join it across the gap as if by an invisible stiff arm. To reach further out, put a real
part in between: a girder segment on the side, or a structural tube on a stack node. A field given at the wrong level
("outset" beside "part", "rotate" inside "radial") is moved to where it works, with a warning. A spot that falls in an opening
(between a girder's beams) is moved to the nearest solid spot within 0.3 m and the reply's notes say so.
Stacked parts sitting inside parts they are not attached to (a stack that folded back) are refused, with each
part's height and node; top-level "allow_overlap": true builds it anyway. Side parts clipped in: a warning.
Anything attached to a part that exists in N copies (radial or mirrored) is itself copied, so describe the
right-hand side only. On a ring of copies, side / right / up / forward / orient are the craft's axes for the
FIRST copy and turn with each copy, so every copy is the same (as the editor's symmetry makes it).
Landing legs are stowed for launch; add "deployed": true to keep them out. A craft with landing legs gets
'landing_stance' in the reply: its feet (legs out) round the craft's axis, the centre of mass height over
them (full and empty), and tip_deg, how far it can lean before it falls over; 25 or more is wanted. The
notes say for each set of legs which way its feet point from where it is mounted (out, in, straight down):
an LT-1 under a girder's "bottom" side points IN; "rotate": 180 on it turns the feet out.

Action groups: "actions" on a part puts its actions in the craft's action groups, as the editor's Action Groups
screen does: {"Abort": ["Activate Engine"], "Custom01": ["Decouple"]}. Groups: Abort (ksp_control abort=true),
Custom01 .. Custom10 (ksp_control action_group=1 .. 10), Gear, Light, Brakes, RCS, SAS, Stage. Actions are named as
the part's menu shows them (a wrong name is a warning that lists the part's actions); an empty list takes the
part's actions out of that group. Copies of a part (radial, mirrored) all get them. A crewed launch abort with a
launch escape tower: the tower {"actions": {"Abort": ["Activate Engine"]}} and the decoupler under the pod
{"actions": {"Abort": ["Decouple"]}}, so one abort=true fires both; a decoupler between the pod and the tower in
Custom01 throws the tower off once it has burnt out; then the chutes. Test it offline before a crewed launch. The
reply's "action_groups" says what each group does, by your ids (the parts' own defaults too: legs in Gear, lights
in Light); ksp_craft info gives the same for a craft loaded in the editor.

Cargo: "inventory" on a part that has one fills it as dragging parts in does in the editor: a list of part names or
titles, "name x2", or {"part": name, "qty": n}, e.g. ["DeployedCentralStation", "DeployedGoExOb", "DeployedRTG"].
Containers: smallCargoContainer (SEQ-3, 3 slots, 180 L), cargoContainer (SEQ-9, 9 slots, 650 L), CargoStorageUnit
(SEQ-24, 24 slots, 2,500 L); crew pods and cabins have a few slots. The notes say what each holds and its room; a part
that does not fit, is not a cargo part or is not researched is a warning. On the ground a kerbal takes them out and
sets deployable parts down (ksp_eva place).

Struts and fuel lines: {"part": "strutConnector", "on": "booster", "to": "core"} runs from the side of 'on'
to 'to' (optional radial.height on 'on', and to_height on 'to'); "fuelLine" the same way, and fuel flows
from 'on' to 'to' (asparagus staging: line from each booster tank to the core). Reach is 10 m.

Aircraft (facility "SPH", nose forward): stack cockpit, fuselage tanks, intake and jet engine front to back;
wings {"radial": {"mirror": true, "side": "right", "up": -0.4, "forward": -0.9, "incidence": 2}} on a
fuselage part; control surfaces on a wing's trailing edge {"on": "wing", "radial": {"side": "back", "right": 1.0}};
a tail fin {"radial": {"side": "top", "forward": -0.4}}; landing gear {"radial": {"side": "bottom", ...}} under
the nose and, mirrored, under the wings just behind the centre of mass. Wheels and gear are always set upright.
Keep the centre of lift a little behind the centre of mass. Rovers: wheels mirrored on the sides of a body
or beam ({"radial": {"mirror": true, "side": "right", "forward": 0.6}}), a probe core or seat, a battery.
Ladders for crew: {"part": "ladder1", "on": "tank", "radial": {"angle": A, "height": h}} in a column under the
hatch, where A is the pod's hatch angle from ksp_part_info, on the parts BELOW the pod: a ladder on the pod itself at
the hatch angle blocks the hatch (both kerbals refused in a test); keep the hatch itself clear. A part in front of a
crew hatch (within 1 m straight out of it) is a warning naming it, with the game's own hatch test where it answers:
a kerbal could not get out there ("The hatch is blocked"); mount such parts at least 60 deg round from the hatch.

How it looks. Many parts come in several looks (ksp_part_info lists a part's 'variants'; ksp_parts with no
arguments lists the themes there are). "theme": "Dark" at the top level gives every part that has that look
its own version of it, and "variant": "Orange" on one part overrides it for that part. Pick one theme for
the whole craft, or one for the core and another for the boosters, rather than leaving each part as it
comes. A craft that looks right is usually one that is right: one diameter down each stack, with an adapter
where the diameter changes instead of a step; a nose cone on everything that has a blunt top; boosters and
fins in matched pairs or rings at one height; engines the width of the tank they are under; nothing
sticking out that does not need to. A payload narrower than the stage under it goes inside a fairing.
The reply's aero_stability has "top_warning" when the top part is blunt and bare to the air (a scanner, a dish
or an antenna, or a part nothing stacks on that has no nose cone's shape): its verdict does not see that, and
such a craft can turn over near Mach 1 though "stable" (one topped by a bare M700 scanner did at Mach 0.8).
Put that part inside a fairing. A small probe core alone on top heats in the climb too (a bare OKTO reached
80 % of the heat that destroys it 87 s after launch): a nose cone over it, or a fairing.

Fairings: put a fairing base (ksp_parts search "fairing": fairingSize1 is 1.25 m, fairingSize2 2.5 m,
fairingSize3 3.75 m) under the payload, where the upper stage begins:
  {"id": "probe", "part": "probeCoreOcto.v2"}, ... the payload ..., {"id": "shell", "part": "fairingSize1", "on": "battery"},
  {"id": "tank", "part": "fuelTank", "on": "shell"}, ...
The shell is made for you: it follows the payload's outline (at each height as wide as the payload is there
or anywhere above it, with a little clearance) and closes in a rounded nose over its top. It is thrown off
with the first stage that separates.
Interstage: a fairing base between two stages, with the upper stage's engine on a decoupler on the base,
gets a shell round the decoupler and the engine that ends on the upper stage's tank, and is thrown off when
that decoupler fires:
  ... {"id": "tank2", ...}, {"id": "eng2", "part": "liquidEngine3.v2", "on": "tank2"}, {"id": "dec", "part": "Decoupler.1", "on": "eng2"},
  {"id": "shell", "part": "fairingSize2", "on": "dec"}, {"id": "tank1", "part": "Rockomax32.BW", "on": "shell"}, ...
That is recognised by itself (an engine standing bell-down on the base under a part nearly as wide as the
base); "fairing": {"interstage": "tank2"} names the part to end on, {"interstage": false} closes the shell
over everything above instead. The base's interstage nodes can hold the upper stage instead: the base
"on" the upper tank with "my_node": "interstage02b", the engine "on" the base with "node": "interstage02a"
(hanging inside), and a decoupler under the base; the base then stays with the upper stage. The reply's "fairings" says what was made. "fairing": {"height": 4.0,
"radius": 1.1} sets a plain shell by hand (metres above the base, and from its middle); "fairing": false
leaves the base bare. A part test of a fairing base counts when its stage is fired: build it with a shell
in a stage of its own and stage it in the test situation (pressing Deploy first throws the shell off without
counting; a bare base has no Run Test).

Staging is worked out automatically (engines with nothing under them fire at lift-off, each decoupler fires
with the engine above it, parachutes last). Override with 'stages': a list of lists of ids in firing order,
e.g. [["eng1","srb"],["dec"],["dec2","eng2"],["chute"]]; every stageable part must be in it (parachutes left out go
last), or in 'unstaged': ids kept out of staging, as the editor's Disable Staging (a decoupler carried as payload or
ballast; a decoupler's part test counts only when it is staged). ksp_part_info gives a part's size, nodes and wing data."""


# FORK: R4-97 (r4) -- unstaged; every stageable part in 'stages'
# FORK: R4-215 (r4) -- per-part 'actions' (action groups), read back as 'action_groups' (in BUILD_DESCRIPTION)
@tool("ksp_build", BUILD_DESCRIPTION,
      {"name": desc(STR, "Craft name."),
       "parts": {"type": "array", "items": {"type": "object"}, "description": "Part list as described."},
       "stages": {"type": "array", "items": {"type": "array", "items": STR}, "description": "Optional explicit staging, first list fires first."},
       "unstaged": {"type": "array", "items": STR, "description": "Ids of stageable parts kept out of staging (the editor's Disable Staging)."},
       "description": STR,
       "theme": desc(STR, "A look for the whole craft: every part that comes in this look gets it (e.g. Dark, White, Orange; ksp_parts with no arguments lists them)."),
       "facility": desc(enum("VAB", "SPH"), "VAB builds upright rockets (default), SPH builds horizontally for the runway."),
       "show": desc(BOOL, "The player watches the craft being put together part by part, in the order of your list (default true; it takes a few seconds). false opens it whole at once: use that only when rebuilding the same design repeatedly."),
       "show_s": desc(NUM, "How many seconds the putting together is shown for (default about 0.4 a step, 14 at most)."),
       # FORK: R4-247 (r4) -- the craft-wide autostrut the description offers (the builder read it; the tool dropped it)
       "autostrut": desc(enum("off", "root", "heaviest", "grandparent"), "Autostrut for every part that has none of its own (a part's own 'autostrut' wins; the root part never has one).")},
      ["name", "parts"], title="Build craft")
def t_build(a):
    guard_cargo("build_craft", a)   # FORK: R4-284 (r4)
    return text(slow_rpc("build_craft", clean(a, "name", "parts", "stages", "unstaged", "description", "facility", "theme", "show", "show_s", "autostrut")))


# FORK: cs11 -- info: the pre-flight checks
# FORK: R4-4 (r4) -- list at the main menu: the last save's craft files, read only
# FORK: cs68 (r4) -- info: the attach test (a craft put together by hand is checked too)
@tool("ksp_craft",
      """Work with saved craft. action=info gives stats and the part list of the craft open in the editor
      (with breakdown=true also where its mass and its money are: the parts grouped by kind, heaviest
      first, which is what to look at when a craft is too heavy or too dear); list shows saved craft
      (including the stock ones; at the main menu, with no game loaded, the craft files of the save last
      loaded, read only, with its name in 'save'); load opens one in the editor. info also gives
      'preflight', the game's own pre-flight checks for the craft (see ksp_build), with the bridge's test
      that every part touches the part it is attached to: a craft put together by hand or loaded from a
      file is checked too, and any part more than 0.05 m off is listed in 'gaps'.""",
      {"action": enum("info", "list", "load"), "name": STR,
       "breakdown": desc(BOOL, "With info: also list the parts by kind with each kind's mass, cost and share of the whole.")},
      ["action"], title="Craft files")
def t_craft(a):
    action = a["action"]
    if action == "info":
        return text(rpc("craft_info", {"breakdown": True} if a.get("breakdown") else {}, timeout=60))
    if action == "list":
        return text(rpc("list_crafts"))
    if not a.get("name"):
        raise BridgeError("Give the craft's name.")
    return text(slow_rpc("load_craft", {"name": a["name"]}))


# FORK: cs11 -- the checks; check_only, anyway
# FORK: cs68 (r4) -- the attach test; allow_gap (offline only)
@tool("ksp_launch",
      """Roll a craft out and start the flight. With no craft name it launches whatever is open in the editor.
      First the game's own pre-flight checks, as its Launch button runs them: the part count against the
      VAB's or SPH's level, size and mass against the pad's or runway's, experimental parts, the cost, the
      site working, a control source aboard. A failed check the game does not let the player launch past
      refuses the launch; one it does (a warning) refuses it too unless anyway=true, given only on the
      player's word. The bridge also checks that every part touches the part it is attached to: a part more
      than 0.05 m off it (the game would join it across the gap as if by an invisible stiff arm) refuses the
      launch, whatever anyway says, and 'gaps' lists each. While connected to a LunaMultiplayer server that is
      always so, and allow_gap is refused; offline, allow_gap=true launches such a craft for an experiment, and
      the reply (gaps_allowed) and the flight record (launched_with_gaps) say so.
      check_only=true runs the checks and launches nothing; its control-source test uses the crew
      this launch would take (uncrewed, crew, crew_count), named in control_checked_with. Anything already sitting on the
      launch site is recovered first; on a LunaMultiplayer server (shared site) only debris is, unless clear_site=true:
      a craft another player flies is never recovered, any other is refused by name (recover it first if it is yours,
      or launch from another site). Returns telemetry on the pad with crew_aboard, the kerbals really aboard:
      read it back before anything is ignited.""",
      {"craft": desc(STR, "Saved craft name; omit to use the editor's craft."),
       "site": desc(STR, "LaunchPad (default for VAB craft) or Runway."),
       "crew": {"type": "array", "items": STR, "description": "Kerbal names to put aboard; [] means empty seats. With no crew, crew_count or uncrewed the seats stay empty when a probe core can fly the craft, and the launch is refused when it cannot: the game never picks the crew."},
       "crew_count": desc(NUM, "Instead of names: so many kerbals aboard, the free ones first. Where too few are free more are hired (not in a career, where hiring costs)."),
       "uncrewed": desc(BOOL, "Launch with empty seats (the same as crew=[])."),
       "check_only": desc(BOOL, "Only run the pre-flight checks and say what they find; nothing is launched."),
       "anyway": desc(BOOL, "Launch despite the checks' warnings (never their stops). Only when the player has said so."),
       "allow_gap": desc(BOOL, "Offline only, for an experiment: launch a craft with parts more than 0.05 m off the part they are attached to. Said in the reply and marked in the flight record; refused while connected to a LunaMultiplayer server."),
       "clear_site": desc(BOOL, "On a LunaMultiplayer server: recover a craft (not debris) standing on the launch site before the launch. Only when it is yours or its owner agrees; never for a craft another player flies (refused).")},
      title="Launch craft")
def t_launch(a):
    params = clean(a, "craft", "site", "crew", "check_only", "anyway", "allow_gap", "clear_site")
    if a.get("crew_count") and not params.get("crew"):
        params["crew"] = int(a["crew_count"])
    # FORK: R4-42 (r4) -- crew=[] and uncrewed=true both mean empty seats (r3: an empty list fell through to the game's default crew)
    if a.get("uncrewed") or params.get("crew") == []:
        params["crew"] = "none"
    # FORK: cs52 -- automated oversight: a launch refused only for warnings (never stops) goes ahead, the warnings reported
    if AUTOMATED and not params.get("anyway") and not params.get("check_only"):
        try:
            return text(note_events(slow_rpc("launch", params)))
        except BridgeError as refused:
            if "pass anyway=true" not in str(refused):
                raise
            params["anyway"] = True
            result = note_events(slow_rpc("launch", params))
            passed = {"oversight": "automated", "warnings_passed": str(refused)}
            return text(dict(result, **passed) if isinstance(result, dict) else [result, passed])
    return text(note_events(slow_rpc("launch", params)))


# ---- flight: telemetry -----------------------------------------------------

# FORK: cs22 -- control_level and comms in every reply; upstream: "full=true adds crew, biome, comms and more."
@tool("ksp_vessel",
      """Telemetry for the vessel being flown: situation, altitude, speeds, attitude, orbit (apoapsis,
      periapsis, times, inclination, ascending node and argument of periapsis as a contract names them,
      upcoming encounters), thrust, TWR, remaining delta-v per stage,
      resources, control states, target and next maneuver node. control_level says how much the craft can
      be steered (full, partial, none), and where the save needs a signal, comms says whether it has one and
      how strong (a probe out of reach may not be steerable: ksp_comms). full=true adds crew, biome and more,
      and controls.action_groups: what each action group does (Abort, Custom01 ..), part by part.""",
      {"full": BOOL}, read_only=True, title="Vessel telemetry")
def t_vessel(a):
    return text(note_events(rpc("vessel", clean(a, "full"))))


@tool("ksp_vessel_parts",
      """Parts of the vessel in flight (or of the craft open in the editor) with their state: engine running
      or flamed out, parachute stowed or deployed, panels extended, a fairing's panels on or gone, fuel in
      each tank, and the id used by ksp_part_action. In flight stage_fired marks a part whose stage has
      fired: the game numbers the stages again after each staging, so a fired part's stage number changes.
      where: the part's place from the root part (usually the pod): height along the root's axis in m (minus is
      below it), off_axis from that axis in m, and angle round it in degrees (0 to 360, counted as ksp_build's
      radial "angle" on a part lined up with the root), so copies in a symmetry ring tell apart and one lost
      shows as the angle missing among those left.""",
      # FORK: R4-148 (r4) -- a fairing's panels and stage_fired, above; R4-225 (r4) -- where
      {"search": STR, "kind": desc(STR, "engine, tank, decoupler, parachute, solar_panel, antenna, experiment, docking_port, landing_leg, wheel, rcs, light, command, fairing...")},
      read_only=True, title="Vessel parts")
def t_vessel_parts(a):
    return text(rpc("vessel_parts", clean(a, "search", "kind")))


# FORK: cs34 -- refueling between a craft's tanks; upstream: no such tool
@tool("ksp_resources",
      """The flown craft's resources, and moving them between its tanks: refueling. Resources move only within one
      craft, so a tanker docks first (docked, or held by a Klaw, two craft are one). action=list (default): each
      resource's total, room and whether it can be moved; the same by the craft each part came from before a
      dock ("crafts": a visitor and the station told apart); with resource, each tank (its id, part, craft,
      amount). action=transfer moves resource (one, or a list such as ["LiquidFuel", "Oxidizer"], each on its
      own) from the parts in from or the craft from_craft to those in to or to_craft (part ids, names or titles,
      as list or ksp_vessel_parts give them; a craft's name as list gives it), amount units (left out: as much
      as fits), keeping leave in the givers (units, or a share of their capacity such as "50%": a reserve for
      the trip home). It runs in the game by itself, as the game's own In/Out buttons do: each receiving tank
      takes at most a twentieth of its capacity per game second (a full tank in 20 s), the givers in step. The
      reply says what will move and about how long; a flight event says when it is done and ends a ksp_wait.
      action=stop ends it early. action=flow switches tanks' flow off (on=false: they neither give nor take, so
      the engines leave them alone, a reserve) or back on (on=true), for resource (one or a list) in the parts
      in parts or every part of the craft craft (left out: the whole craft); the reply lists each tank with its
      flow; locking every charged ElectricCharge tank (no power left for probe cores and SAS) is refused unless
      force=true. The game's rules apply: solid fuel and ablator never move; with the save's
      "obeys crossfeed rules" on, only between parts that can crossfeed; in a career the R&D building upgraded
      once; a tank whose flow is switched off in its window neither gives nor takes. A time warp on rails or
      switching craft stops a transfer. Under LunaMultiplayer: only the craft you fly (refused while
      spectating); the other players at your time see the new amounts within a few seconds, so stay docked about
      6 s after the transfer ends; a player behind you in time sees them only once their clock gets there.""",
      {"action": enum("list", "transfer", "stop", "flow"),
       "resource": {"type": "array", "items": STR, "description": "list: one resource's tanks; transfer: the resource or resources to move (LiquidFuel, Oxidizer, MonoPropellant, XenonGas, ElectricCharge, Ore ...)."},
       "from": {"type": "array", "items": STR, "description": "transfer: the giving parts (ids, names or titles)."},
       "to": {"type": "array", "items": STR, "description": "transfer: the receiving parts (ids, names or titles)."},
       "from_craft": desc(STR, "transfer: every part of the craft (as list names it, under crafts) that gives."),
       "to_craft": desc(STR, "transfer: every part of the craft (as list names it, under crafts) that receives."),
       "amount": desc(NUM, "transfer: units of each resource to move (default: as much as fits)."),
       "leave": desc(STR, "transfer: kept in the givers: units (\"200\") or a share of their capacity (\"50%\")."),
       # FORK: r2 A1 -- the flow lock (r2 plan)
       "parts": {"type": "array", "items": STR, "description": "flow: the tanks' parts (ids, names or titles)."},
       "craft": desc(STR, "flow: every part of the craft (as list names it, under crafts)."),
       "on": {"type": "boolean", "description": "flow: true lets the tanks flow, false switches their flow off."},
       "force": {"type": "boolean", "description": "flow: lock even the last charged ElectricCharge tank."}},
      title="Resources and refueling")
def t_resources(a):
    act = (a.get("action") or "list").lower()
    if act == "transfer":
        return text(rpc("resource_transfer", clean(a, "resource", "from", "to", "from_craft", "to_craft", "amount", "leave")))
    if act == "stop":
        return text(rpc("resource_stop", {}))
    if act == "flow":
        return text(rpc("resource_flow", clean(a, "resource", "parts", "craft", "on", "force")))
    return text(rpc("resources", clean(a, "resource")))


# FORK: cs68 (r4) -- in flight, gaps: parts that do not touch what they are attached to
@tool("ksp_structure",
      """How well the craft is holding together. IN FLIGHT it is measured: each joint's pull and twist against
      what breaks it (percent_of_breaking), how far the craft is bent at each joint, the hottest parts, and
      g-force and pressure against the weakest part's limit (measured_at: the MET and altitude it was read at),
      with the worst of the whole flight so far
      (worst_so_far: read that, since a joint is strained hardest for a few seconds you were not looking).
      Check it after lift-off, after maximum dynamic pressure and after a hard burn; if a joint has passed
      60 percent, fly more gently and strengthen that joint in the next design. IN THE EDITOR it is an
      estimate of the same for the craft as built, for every stage (its thrust on what it carries, as it
      lights and at the end of its burn), with struts, autostruts and closed fairings counted as the game
      makes them: use it after ksp_build to find the weak joint before launching, add struts, a wider
      decoupler or autostrut there, and build again to see that it worked. In flight 'gaps' lists any part
      that does not touch the part it is attached to (more than 0.05 m off it, as the craft was put together).""",
      {"limit": desc(NUM, "How many of the worst joints to list (default 6)."),
       "part": desc(STR, "Only joints of parts whose name contains this."),
       "reset": desc(BOOL, "Forget the worst of the flight so far and start again from now.")},
      read_only=True, title="Structure and strain")
def t_structure(a):
    return text(rpc("structure", clean(a, "limit", "part", "reset")))


@tool("ksp_air",
      """What the air is doing to the craft. IN FLIGHT it is measured: speed, Mach number, the pressure of the
      air on the craft, the angle the nose is off the way it flies, drag and lift, and above all air_is:
      "steadying" (the air pushes the nose back towards the way of flight) or "upsetting" (it pushes it
      further off, and only the steering is holding it), with what the craft has to steer with. worst_so_far
      keeps the greatest air pressure of the flight and how far off the nose got while the air pressed.
      push_behind_centre_of_mass_m sets the game's push point beside ksp_build's estimate for this airflow
      (negative: ahead, unstable); a note says when the estimate is wrong for this craft. Read it when an ascent wobbles or tumbles, before turning hard low down, and on the way back into
      the air. IN THE EDITOR it says where the lift of wings or fins acts against the centre of mass, with
      full tanks and with empty ones (for an aeroplane ksp_craft info has more).""",
      {"reset": desc(BOOL, "Forget the worst of the flight so far and start again from now.")},
      read_only=True, title="The air on the craft")
def t_air(a):
    return text(rpc("air", clean(a, "reset")))


@tool("ksp_weather",
      """The weather where the craft is (at the space centre outside flight), from the Natural Weather mod
      when it is installed (without it the air is still and nothing here matters): the sky, rain or snow,
      storms, fog, dust, how far one can see, the clouds in layers, the wind at 10 m and aloft (to the jet
      stream), the gusts, and in flight the wind on the craft this moment with its airspeed (which is not
      its ground speed in a wind). Also the LAUNCH go / no go for the pad, rule by rule (wind at the pad,
      shear aloft, lightning within 18.5 km in 30 minutes, anvils, precipitation, thick or towering cold
      cloud) with a three-hour forecast and when the next go is likely. Read it before a launch (wait for a
      go), before landing a plane (land into the wind), and before a parachute descent (the capsule drifts
      downwind at about the wind's speed for as long as it hangs). Lightning can strike a craft in a storm.""",
      {}, read_only=True, title="The weather")
def t_weather(a):
    return text(rpc("weather", {}))


@tool("ksp_comms",
      """The craft's radio, in the editor or in flight: its aerials and what they add up to, how far that
      reaches the tracking station or a craft like itself, and heard_from: for every world, whether a
      craft there would still be heard at its nearest and at its farthest ("always", "only when near",
      "never"). In flight also the signal now and the path it takes home. Use it in the editor before
      sending a probe anywhere: a probe that is never heard cannot be steered (where the save needs a
      signal for that) and cannot send its science home. The reply says whether this save needs a signal
      at all.""",
      {}, read_only=True, title="Radio and its reach")
def t_comms(a):
    return text(rpc("comms"))


@tool("ksp_part_action",
      """Use a part's right-click menu. action=menu shows the buttons, actions and readouts the part offers
      right now; do presses one (e.g. "Extend Solar Panel", "Deploy Chute", "Shutdown Engine", "Decouple",
      "Toggle Light"); set changes a tweakable field (e.g. thrustPercentage), kept inside its range, and
      replies value_now as the part holds it. menu gives ranges for sliders and axis fields, and lists axis
      fields the menu hides behind an "auto" toggle (hidden_in_menu_now: a leg's friction). In flight menu opens
      the part's menu on the screen for a few frames before it reads, because the game brings some readouts
      up to date only while the menu is open (a lab's "Not Enough Crew (0/1)" with its scientist inside), and
      closes it again; readouts_refreshed says it did. 'part' is an id from
      ksp_vessel_parts, part of a part's name, or "all" to apply to every part that offers it. In the
      editor it works on the open craft and shows the editor's own buttons. In flight do is checked a few
      frames later against the part as it was: "done" is false when nothing changed, with "why" (the likely
      reason: a fairing whose panels are already gone, a broken part, a craft with no control or no electric
      charge, a button the game offers only to a kerbal on EVA) and "craft" (its control and charge); each
      line of "did" ends with what changed, NOT DONE, or "not checked" where the button's effect cannot be
      read from the part (done stays true then). With part="all", "warning" says how many presses did
      nothing. Flying a kerbal on EVA, do also reaches a part of a craft near him (named by its name or id)
      for the buttons the game offers from outside, within each one's reach (about 1-2 m): out of reach it
      is refused with the distance.""",
      # FORK: R4-149 (r4) -- done, why, craft, not_checked and warning, above
      # FORK: R4-431 (r5) -- menu in flight refreshes the readouts first
      # FORK: R4-217 (r4) -- do from EVA on a nearby craft's part
      {"action": enum("menu", "do", "set"), "part": STR, "do": desc(STR, "Button or action label."),
       "field": STR, "value": {}, "type": desc(enum("activate", "deactivate", "toggle"), "For actions with on/off behaviour.")},
      ["action", "part"], title="Part actions")
def t_part_action(a):
    action = a["action"]
    if action == "menu":
        return text(rpc("part_menu", {"part": a["part"]}))
    if action == "do":
        if not a.get("do"):
            raise BridgeError("Give 'do': the label of the button or action.")
        return text(rpc("part_do", clean(a, "part", "do", "type")))
    if not a.get("field") or "value" not in a:
        raise BridgeError("Give 'field' and 'value'.")
    return text(rpc("part_set", clean(a, "part", "field", "value")))


@tool("ksp_events",
      """Things that happened in flight since an event id: staging, lift-off, parts destroyed, crashes,
      situation changes, sphere-of-influence changes, autopilot program results. Telemetry includes
      last_event_id; pass it back as 'since' to get only what is new.""",
      {"since": NUM}, read_only=True, title="Flight events")
def t_events(a):
    return text(rpc("events", clean(a, "since")))


# ---- flight: control -------------------------------------------------------

# FORK: cs72 (r4) -- the settle gate before a powered start
SETTLE_PARAM = {"settle": desc(BOOL, "Default true: from rest, a stable orbit or the pad, wait for the craft to settle before the first throttle (see the description). false starts at once.")}
SETTLE_TEXT = """Settle gate: from rest (landed or splashed) the start waits until the craft has settled: 30 s of
      physics since the last scene load, craft switch, coming off rails or clock jump (10 s offline) and two quiet
      reads a second apart (under 0.1 m/s, not turning; afloat no reads); in a stable orbit or on the pad 5 s. On a server a pending
      forced sync of the clock is let in first while the craft is parked (the count then starts again); one held by
      a node or a wait inside the jump is said and comes after. In the air it never waits. Meanwhile the phase is
      "settling" with 'waiting_for'; the status's 'settle' then says what it waited for. After 120 s it fails only
      if the craft never came to rest. settle=false skips it; ksp_status's 'settle' says how settled the craft is."""

@tool("ksp_control",
      """Direct controls for the active vessel. Any combination of: throttle (0 to 1, held until changed;
      with for_s, shut by itself after so many seconds of game time: a short burn a slow next call cannot
      stretch, as with Realtime AI a 3 s burn ran 9 s; a new throttle or a program replaces it), stage=true (fire the next stage), sas / rcs / gear / lights / brakes (true or false), sas_mode
      (stock SAS: StabilityAssist, Prograde, Retrograde, Normal, Antinormal, RadialIn, RadialOut, Target,
      AntiTarget, Maneuver), abort=true (fires the Abort action group, ksp_build's per-part "actions" put
      parts in it; it first stops the running autopilot program, cuts the throttle and holds the attitude the
      craft has (pitch and heading), so the pod does not swing across the airflow in the tower's burn; never
      waits; ksp_attitude or sas=true changes the hold after), action_group (1 to 10: Custom01 .. Custom10), and raw stick input pitch / yaw / roll and
      RCS translation x / y / z or wheel_steer / wheel_throttle (each -1 to 1) held for 'seconds'.
      Translation is along the axes of the part the craft is controlled from: z = -1 moves the craft
      forward, toward that part's nose (the top of a rocket, where a docking port on top faces), z = +1 back.
      Prefer ksp_attitude for pointing and the autopilot tools for whole maneuvers. A program ending turns
      SAS on (stability assist) to hold the craft, unless sas=false was sent while it ran; its result says
      which. stage=true is answered once the staging has taken effect (a few physics frames): "staging" has
      the stage fired, parts and mass (with resources) before and after, separated (the parts now on another
      craft, by craft), destroyed, deployed (changes on parts still on the craft: "fairing jettisoned", where
      the fairing's base part stays on the craft; a shroud jettisoned; a parachute armed; a decoupler that
      fired with nothing coming off) and ignited (engines lit), and "warning" when nothing separated,
      deployed or ignited, with what the stage held and why a part of it may have done nothing. The same
      line is a flight event (for a flight plan's control step). A throttle opened from 0 with no program
      running, from rest, a stable orbit or the pad, waits to settle first (as ksp_land's settle gate: 30 s
      since a scene load, switch, unpack or clock jump at rest, two quiet reads): in a flight plan's control
      step as long as it takes; sent directly it is refused with what is left to wait (then ksp_wait
      timeout_s and send it again). settle=false opens it at once. stage, abort and the rest never wait.
      stage=true is REFUSED when the stage would throw away engines that are giving thrust at that moment
      (boosters still burning): nothing is staged and the reply names them; a running program (ksp_ascent,
      ksp_execute_node, ksp_land) stages the craft itself, so read the vessel before any stage command;
      anyway=true stages all the same.""",
      # FORK: R4-424 (r5) -- the refusal of a stage under burning engines, and anyway
      # FORK: R4-148 (r4) -- the staging report, above; R4-280 (r4) -- for_s
      {"throttle": NUM, "stage": BOOL, "sas": BOOL, "sas_mode": STR, "rcs": BOOL, "gear": BOOL, "lights": BOOL, "brakes": BOOL,
       "abort": BOOL, "action_group": NUM, "pitch": NUM, "yaw": NUM, "roll": NUM, "x": NUM, "y": NUM, "z": NUM,
       "wheel_steer": NUM, "wheel_throttle": NUM, "seconds": NUM, "for_s": NUM, "anyway": BOOL, **SETTLE_PARAM},
      title="Flight controls")
def t_control(a):
    guard_for_s("control", a)   # FORK: R4-280 (r4)
    return text(rpc("control", a))


# FORK: R4-114 (r4) -- the orbit's retrograde against surface_retrograde, said for a braking wait
# FORK: cs32 -- angle_of_attack, the re-entry hold, and aoa; upstream's description ends "pitch_heading (give pitch above the horizon and compass heading; 90 is east), or off."
@tool("ksp_attitude",
      """Point the vessel and keep it there using the bridge's own attitude controller (works on any
      controllable vessel, whatever its SAS level). mode: prograde, retrograde, normal, anti_normal,
      radial_out, radial_in (these are against the orbit: braking retrograde to no orbital speed still leaves the
      ground's own turning speed, about 9 m/s on the Mun and 175 on Kerbin's equator, so a wait on surface_speed_below
      may never come; brake for a landing with surface_retrograde),
      surface_prograde, surface_retrograde, up, target, anti_target,
      target_prograde, target_retrograde (use this to cancel speed relative to the target), maneuver,
      pitch_heading (give pitch above the horizon and compass heading; 90 is east),
      angle_of_attack (the re-entry hold for winged craft: give aoa, degrees of nose above the airflow;
      wings level unless roll gives a bank, positive with the right wing down; the nose follows the
      flight path as it steepens, which a fixed pitch does not; lower aoa flies further, higher shorter),
      or off. In the air, pitch_heading and angle_of_attack trim out steady loads, so a high nose holds.""",
      {"mode": STR, "pitch": NUM, "heading": NUM, "roll": NUM,
       "aoa": desc(NUM, "For angle_of_attack: degrees above the airflow (default the present angle).")},
      ["mode"], title="Hold attitude")
def t_attitude(a):
    return text(rpc("attitude", clean(a, "mode", "pitch", "heading", "roll", "aoa")))


@tool("ksp_autopilot",
      """Manage the autopilot. action=status shows what it is doing; abort stops the running program and cuts
      the throttle; release drops every hold (attitude, throttle, auto-staging) and hands the controls back;
      autostage_on / autostage_off switch automatic staging when engines burn out.""",
      {"action": enum("status", "abort", "release", "autostage_on", "autostage_off")}, ["action"], title="Autopilot")
def t_autopilot(a):
    action = a["action"]
    if action == "status":
        return text(rpc("pilot_status"))
    if action == "abort":
        return text(rpc("abort_program"))
    if action == "release":
        return text(rpc("release"))
    return text(rpc("autostage", {"on": action == "autostage_on"}))


# FORK: R4-167 (r4) -- the programs' limits (pattern A of the real-time review), shared by ascent, execute_node and land
LIMIT_PARAMS = {
    "wait_limit_s": desc(NUM, "Longest the program waits for the craft to turn onto a burn before it gives up that way (default 60 s; "
                              "execute_node and the ascent then fail with the reason, a landing goes on another way)."),
    "time_limit_s": desc(NUM, "Stop the program (throttle 0, failed) after this many game seconds from its start (default: none)."),
}
ALIGN_GATE_TEXT = """While the craft turns onto a burn the throttle waits (a braking burn pushes with the share
      that goes the right way); a craft that does not turn back by itself gets a small throttle so its engine's
      gimbal can turn it (from the burn's planned start, not from the call). Status and ksp_wait show 'waiting_for'
      ("throttle 0 while turning: 34° off the burn for 12 s"), a flight event says it after 5 s, and wait_limit_s bounds it."""


# FORK: R4-329 (r4) -- the climb back out of the air past the apoapsis; the program holds the throttle
@tool("ksp_ascent",
      """Autopilot: fly from the launch pad (or the surface of any body) to a circular orbit. Handles
      ignition, the gravity turn, staging, coasting and the circularisation burn. Returns at once; follow
      it with ksp_wait until={"program_done": true}. Needs roughly 3400 m/s of vacuum delta-v from Kerbin
      and a lift-off TWR above about 1.2. A craft on the ground more than 45° from upright is refused
      (anyway=true flies it); at lift-off it stages only while no engine runs or to release launch clamps,
      never a stage with a parachute, and says why it could not lift off. If the air turns the craft more
      than 10° away from the airflow (an aerodynamically unstable rocket, often near Mach 1), it says so as
      an event, points the craft into the airflow and holds below that Mach number until the air is
      thinner; still tumbling after 2 s, it ends saying why. It also says when the craft rolled 20° or
      more before the turn. The coast out of the air points into the airflow while the air still pushes, and
      when the craft turns away with the engine off, the engine runs at 20% to steer it back (its gimbal); if
      the craft cannot hold that (more than 25° off for 3 s) a "coast:" event says so with the apoapsis,
      warp stays off, and the apoapsis is topped up once it points again (another event). A craft going down
      inside the air with its apoapsis above it is past the apoapsis (a long, weak upper-stage burn): it does
      not coast but climbs back out under power (nose 80° up, 1.5 g at most, the next stage lit if needed;
      an "ascent:" event says so), then coasts and circularises as usual, so the orbit may end above the target.
      While the program runs it sets the throttle itself: ksp_autopilot action=abort before flying by hand.
      The circularisation burn opens within 12° of its direction. """ + ALIGN_GATE_TEXT + """
      Past the limit the ascent fails, saying why and where the orbit is. """ + SETTLE_TEXT,
      {"altitude_km": desc(NUM, "Orbit altitude; default is just above the atmosphere (80 km for Kerbin)."),
       "inclination": desc(NUM, "Orbit inclination in degrees; 0 is equatorial eastward, negative launches southward."),
       "turn_start_speed": desc(NUM, "Speed in m/s at which to start pitching over (default 60). Raise for low-TWR rockets."),
       "turn_end_altitude_km": desc(NUM, "Altitude where the pitch reaches horizontal (default about 50 on Kerbin)."),
       "turn_shape": desc(NUM, "0.3 turns early and aggressively, 0.6 stays steep longer (default 0.45)."),
       "max_q_kpa": desc(NUM, "Throttle back above this dynamic pressure (default 45; 0 disables)."),
       "warp": desc(BOOL, "Use time warp while coasting (default true)."),
       # FORK: R4-56 (r4) -- anyway: fly a craft lying far from upright
       "anyway": desc(BOOL, "Start even when the craft on the ground lies more than 45° from upright (default false)."),
       # FORK: R4-173 (r4) -- max_aoa, read by the C# but not passed before
       "max_aoa": desc(NUM, "Largest angle from the airflow the turn may hold in the air, degrees (default 5, 1 to 30)."),
       # FORK: R4-103 (r4)
       "fairing": desc(BOOL, "Jettison a payload fairing staged next (a stage of fairings only) once above 85% of the air's depth with the air pushing under 0.5 kPa (59.5 km at Kerbin; at once without air). Default true; false keeps it on."),
       **LIMIT_PARAMS, **SETTLE_PARAM},
      title="Ascent to orbit")
def t_ascent(a):
    return text(rpc("ascent", clean(a, "altitude_km", "inclination", "turn_start_speed", "turn_end_altitude_km", "turn_shape", "max_q_kpa", "warp", "anyway",
                               "max_aoa", "wait_limit_s", "time_limit_s", "fairing", "settle")))


@tool("ksp_plan",
      """Create a maneuver node for a standard maneuver and report where it leads.
      circularize (at apoapsis or periapsis); set_apoapsis / set_periapsis (altitude_km, burning at the
      opposite apsis); transfer (to the current target: a moon of the body you orbit such as the Mun,
      another vessel in the same orbit system, or another planet when you are in a parking orbit; waits
      for the right departure time and tunes the burn for an encounter with periapsis_km at the target;
      an asteroid or craft round your body's parent from a parking orbit (an asteroid round the Sun from
      Kerbin): aimed at its closest pass, the reply's closest_approach and windows_every);
      rendezvous (with a target craft on nearly the same orbit, a few km away: a phasing burn so that
      it is met after one to eight orbits; the result's meet_in_s says when: plan
      match_velocity with in_seconds then; transfer would wait days for the phase to come round;
      miss_if_off_0_01_m_s says how far a burn 0.01 m/s off misses, passes_before_meet the close
      passes on the way).
      When the target is more than a few hundred metres higher or lower where you meet, the plan has
      TWO nodes (burns: 2): the first takes the far side of your orbit to the target's height, the
      phasing burn is half an orbit on (one burn alone missed by the height gap, 2.6 km); execute both,
      then match_velocity);
      correct (a small mid-course burn that restores periapsis_km at the target body, or at 'body' such
      as Kerbin on the way home; use it after any long transfer burn; with a craft or asteroid as the
      target round the same body: the least burn that brings its closest pass nearest, then match_velocity; on the way out to a moon with no
      in_seconds or ut it tries 600 s from now and the coast's cheap point, at each the least burn that
      gives the periapsis, keeps the cheapest that passes, and says so in 'tried' and 'when'; inclination_deg sets the arrival's inclination there too
      (90 = over the poles), both in one burn. With lat and lon, place or target on a world with air it
      AIMS THE LANDING instead: the small burn that brings the predicted landing to that spot with the
      periapsis inside the entry corridor periapsis_min_km..periapsis_max_km (default 35-65 % of the air's
      depth: 24.5-45.5 km at Kerbin; periapsis_km instead: that height within 2 km), refused when the
      landing stays over aim_within_km (default 10) away;
      plan it again closer in to trim it); return (from a moon's orbit back
      to its planet with periapsis_km there, default a reentry altitude; in_seconds or ut: searched from
      then; max_dv: the earliest return within it, searched ahead over half the moon's orbit, since from
      a polar orbit the plane lines up with the moon's motion only twice in each of its orbits: the reply's
      'window' says when, and the cheapest found); match_planes (with the target,
      at the next crossing); match_velocity (with the target at closest approach; within 2 km to the target's
      period, so the craft circles near it rather than drifting off: 'drift'); approach (after match_velocity,
      the last kilometre or two on the MAIN engine, not the thrusters: two nodes, the first sends the craft to a
      point distance_m (default 150) out on the axis of the target port a docking would use (the targeted port,
      else the free one facing you; the target must be loaded, within about 2.5 km, else on the line toward you),
      arriving after time_s (default a quarter of the gap in seconds, 60 s to 15 % of an orbit); the second, at
      arrival, matches the target's velocity; execute both, then ksp_dock at once. A way that passes the target
      (its port faces away) is refused: on_axis=false stops on your side and ksp_dock flies round). return and correct
      whose path comes down into air give 'landing': where the craft as it will be at entry comes down
      (lat, lon, biome, water, when, peak g, where the parachutes open and the touchdown speed, drag area;
      water_ahead_km / water_back_km along the track). A transfer to a moon
      whose orbit is tilted to yours (Minmus) that the burn alone cannot reach gets a second node, a
      correction at the coast's cheap point ('correction': in_s, dv_m_s, total_dv_m_s; correction=false:
      the burn alone); after the transfer burn plan correct again, from the path as flown. When the search's
      burn is faster than a plain transfer, or fails, the plain burn with its correction is planned too and
      the cheaper total kept ('compared'). To a moon on a tilted orbit 'windows' has 'ahead': the windows
      ranked by the correction a plain transfer needs there (cheapest: in_s, ut, min_lead_s,
      est_correction_m_s); window="cheapest" takes it, and 'window_hint' says when it saves 15 m/s or more. Replaces existing
      nodes (circularize and set_*: 'replaced' lists them, one in the past was never flown). Then fly it with ksp_execute_node.
      transfer to a body, return and correct check the whole path after the node and say ok: the body
      is reached with no other body first, the path gets to its periapsis there (it does not leave the
      sphere or meet a moon before), a return falls home rather than climbing far out first, and the
      periapsis is within 2 km or 5 % of the one wanted. 'path' lists each patch: body, how it ends and
      when, periapsis (reached or not, when), apoapsis (beyond the sphere or not). A plan that fails is
      refused and its node removed, the reason and the best path found in the error (a flight plan's
      plan step fails); keep=true keeps such a node instead, with ok false and 'problems'. Transfer and
      correct also measure how close the path comes to every other moon on the way ('passes': closest_km
      against sphere_km, when): through a sphere the game's path does not show yet is refused; a pass
      within 30 % outside one is avoided where a later window or another burn is clear, else said in
      'pass_warning' (a burn flown a little off can take the path in: plan correct before the pass).""",
      {"maneuver": enum("circularize", "set_apoapsis", "set_periapsis", "transfer", "rendezvous", "correct", "return", "match_planes", "match_velocity", "approach"),
       "at": desc(STR, "apoapsis or periapsis (circularize, set_*), or 'highest' for match_planes."),
       # FORK: R4-272 (r4) -- in_seconds and ut for every maneuver; transfer, rendezvous and match_planes: the earliest burn
       "altitude_km": NUM, "periapsis_km": NUM,
       "in_seconds": desc(NUM, "When, in seconds from now. transfer: the first window at or after it (the reply's 'windows': burn_in_s, every_s, first_in_s); rendezvous, match_planes: the earliest burn; others: the burn time."),
       "body": desc(STR, "For correct: the body to arrive at, if it is not the target."),
       "keep": desc(BOOL, "transfer to a body, return, correct: keep a node that fails the path check (ok false, problems listed) instead of refusing it."),
       "ut": desc(NUM, "As in_seconds, as a game time (return: search the burn from it)."),
       "max_dv": desc(NUM, "return: the earliest return costing at most this many m/s, searched ahead (half the moon's orbit)."),
       "correction": desc(BOOL, "transfer to a body: false = the transfer burn alone, no second node for a moon the burn alone cannot reach (default true)."),
       # FORK: R4-296 (r4) -- transfer: which window
       "window": desc(enum("first", "cheapest"), "transfer to a moon: 'first' (default) = the first window at or after the earliest burn; 'cheapest' = the window ahead (within within_s) where a plain transfer needs the least correction, for a moon whose orbit is tilted to yours (Minmus)."),
       "within_s": desc(NUM, "transfer with window='cheapest': how far ahead to look, in seconds from the first window (default half the target's orbit: the planes' crossing comes round once)."),
       # FORK: R4-188 (r4) -- correct aimed at a landing
       "lat": desc(NUM, "correct: aim the landing at this latitude (with lon) on 'body' (a world with air). On a world without air: the arrival's plane over this spot (lat and lon, or target), passed on the first turn of a low orbit from the periapsis (arrival.spot says how far off and when); that plane can be flown either way round (inclination below 90 or above): 'planes' lists both, the least burn is chosen; with inclination_deg too, the plane with that inclination nearest the spot. Each 'planes' row then has spot_passes: the next three times the spot passes under that plane (in_s) and the sun's height there then (sun_deg, lit): a landing site lit on one plane can be dark on the other."), "lon": NUM,
       "place": desc(STR, "correct: aim the landing at a named place on Kerbin (launchpad, runway, ...)."),
       "target": desc(STR, "correct: aim the landing beside this landed craft (name or id)."),
       "periapsis_min_km": desc(NUM, "correct, aimed: the entry corridor's lowest periapsis (default 35 % of the air's depth)."),
       "periapsis_max_km": desc(NUM, "correct, aimed: the entry corridor's highest periapsis (default 65 % of the air's depth)."),
       "aim_within_km": desc(NUM, "correct, aimed: refuse when the predicted landing stays further than this from the spot (default 10)."),
       # FORK: R4-437 (r5)
       "keep_chutes": desc({"type": "array", "items": {}}, "The 'landing' predictions: parachutes the landing will leave packed (as ksp_land keep_chutes); not counted as drag. Not given: as the last ksp_land set it."),
       "stage": desc(BOOL, "correct, aimed, and the 'landing' predictions: the craft at entry without the stages before its parachutes (default: yes whenever it has parachutes)."),
       # FORK: R4-227 (r4) -- correct with the arrival's inclination
       "inclination_deg": desc(NUM, "correct (no landing spot): the arrival's inclination at the body, 0-180 degrees (0 = round its equator the way it turns, 90 = over its poles, above 90 = against its turn); the burn sets it with periapsis_km."),
       "inclination_within_deg": desc(NUM, "correct with inclination_deg: how far the inclination may be from it (default 2)."),
       # FORK: R4-286 (r4) -- the plane chosen: a LAN, or a spot on a world without air
       "lan_deg": desc(NUM, "correct with inclination_deg: the arrival's longitude of the ascending node (a contract orbit's LAN). An inclination allows two planes on the way in; the reply's 'planes' lists those found, and lan_deg picks the nearer, then trims the LAN with the burn as far as small burns move the way in. Without lan_deg, in a career game with an active contract orbit round that world inclined within 5 deg: 'contract_orbit' gives its LAN, each 'planes' row contract_lan_off_deg, and a warning when the plane chosen is not the contract's (a polar plane flown the other way round is 180 deg off and does not count)."),
       "lan_within_deg": desc(NUM, "correct with lan_deg: how far the LAN may be from it (default 5)."),
       # FORK: R4-258 (r4) -- the rendezvous's earliest burn
       # FORK: R4-272 (r4) -- transfer and match_planes too; the latest of ut, in_seconds and min_lead_s counts
       "min_lead_s": desc(NUM, "transfer, rendezvous, match_planes: the earliest burn, in seconds from now (default 90, 60, 30; time to turn the craft). With ut or in_seconds the latest counts."),
       # FORK: R4-271 (r4) follow-up -- match_velocity to the target's period
       "same_period": desc(BOOL, "match_velocity: true = the target's period (the craft then stays within about twice the height gap of it), false = its exact velocity at the burn (drifts about 19 x the height gap per orbit); default true within 2 km."),
       # FORK: R4-292 (r4) -- approach
       "distance_m": desc(NUM, "approach: how far from the target port (or the target) to stop, 20-2000 m (default 150)."),
       "time_s": desc(NUM, "approach: seconds from the first burn to the arrival (default a quarter of the gap in seconds, 60 s to 15 % of an orbit)."),
       "on_axis": desc(BOOL, "approach: false = stop on your side of the target, not on its port's axis (default true)."),
       # FORK: R4-426 (r5)
       "target_port": desc(STR, "approach: the target's docking port to arrive in front of (its id or name, from ksp_dock action=ports): a station's far port, say. Default: the targeted port, else the free port that faces this craft most squarely. Refused when it is not free or no port of this craft fits it; the target must be within loading range.")},
      ["maneuver"], title="Plan maneuver")
def t_plan(a):
    # FORK: R4-165 (r4) -- keep: a node that fails the path check stays
    # FORK: R4-224 (r4) -- passes and pass_warning, in the description above
    # FORK: R4-183, R4-184 (r4) -- return: ut, max_dv
    # FORK: R4-187 (r4) -- transfer: correction; transfer and correct may search a correction at several times: 90 s
    slow = a.get("max_dv") is not None or a.get("maneuver") in ("transfer", "hohmann", "transfer_to_target", "correct", "correction", "course_correction")
    # FORK: R4-188 (r4) -- correct aimed at a landing: lat, lon, place, target, the corridor, aim_within_km, stage
    return text(rpc("plan", clean(a, "maneuver", "at", "altitude_km", "periapsis_km", "in_seconds", "body", "keep", "ut", "max_dv", "correction",
                                  "lat", "lon", "place", "target", "periapsis_min_km", "periapsis_max_km", "aim_within_km", "stage", "keep_chutes",
                                  "inclination_deg", "inclination_within_deg", "lan_deg", "lan_within_deg", "min_lead_s", "same_period",
                                  "window", "within_s", "distance_m", "time_s", "on_axis", "target_port"), timeout=90 if slow else 45))   # FORK: R4-227 (r4) -- inclination_deg; R4-258 -- min_lead_s; R4-296 -- window, within_s


@tool("ksp_node",
      """Maneuver nodes by hand. action=list shows each node and the trajectory after it (including
      encounters and closest approach to the target); add creates one at 'at' (apoapsis, periapsis, now)
      or in_seconds / ut with prograde, normal and radial delta-v in m/s; edit changes node 'index'
      (absolute prograde/normal/radial and ut or in_seconds, or add_prograde/add_normal/add_radial/shift_seconds to nudge);
      remove deletes node 'index', or all nodes if omitted. The axes are the node's own, as in the game: prograde along
      the velocity, normal at right angles to the orbit plane, radial (positive = out) at right angles to the velocity
      in the orbit plane, not straight up from the body: they differ by the flight-path angle (large on an eccentric
      orbit between the apsides).""",
      # FORK: R4-276 (r4) -- the radial axis is at right angles to the velocity, not to the body
      {"action": enum("list", "add", "edit", "remove"), "at": STR, "in_seconds": NUM, "ut": NUM, "index": NUM,
       "prograde": NUM, "normal": NUM, "radial": NUM, "add_prograde": NUM, "add_normal": NUM, "add_radial": NUM, "shift_seconds": NUM},
      ["action"], title="Maneuver nodes")
def t_node(a):
    action = a["action"]
    if action == "list":
        return text(rpc("nodes"))
    if action == "add":
        return text(rpc("add_node", clean(a, "at", "in_seconds", "ut", "prograde", "normal", "radial")))
    if action == "edit":
        # FORK: R4-272 (r4) -- in_seconds (was dropped here)
        return text(rpc("edit_node", clean(a, "index", "ut", "in_seconds", "prograde", "normal", "radial", "add_prograde", "add_normal", "add_radial", "shift_seconds")))
    return text(rpc("remove_nodes", clean(a, "index")))


# FORK: R4-75 (r4) -- a burn across stages, timed per stage
# FORK: R4-322 (r4) -- a node whose burn grew is refused; anyway
@tool("ksp_execute_node",
      """Autopilot: fly the next maneuver node. Turns to the burn direction, time-warps to the start, burns
      (staging if a stage runs dry; a burn across stages is timed for each stage's thrust and mass, half its
      delta-v before the node) and removes the node. Returns at once; follow it with ksp_wait
      until={"program_done": true}. It refuses a node beyond an SOI change, the ground or the atmosphere
      (in its reply, nothing burned), fails rather than burn a node that moved, and stops at the node's dv plus a margin: plan again then.
      It refuses a node whose burn now takes more than it was made with (over 2 m/s and 2 %): the orbit under it
      changed (a server's forced sync or clock jump, a burn, a docking); remove it and plan again (anyway=true flies it).
      It refuses a node more than late_limit_s in the past (default 30 s). The warp
      ends early enough for the craft to turn round. The throttle opens once the craft points within 5° of
      the burn (then 20°, 45° for the last 20 m/s), late rather than off the burn. """ + ALIGN_GATE_TEXT + """
      Past the limit the burn fails and the node stays. The result gives the peak pointing error under
      thrust and how late the throttle opened; the m/s given and the error while the gimbal steered are told apart. Electric engines: it says before the burn when the charge
      will not last (EC needed, stored, made now), names an empty battery when the engine stops, and
      lights such an engine again at the next execute_node. """ + SETTLE_TEXT,
      {"warp": BOOL, "autostage": BOOL,
       # FORK: R4-168, R4-173 (r4)
       "late_limit_s": desc(NUM, "Refuse a node more than this many seconds in the past (default 30)."),
       # FORK: R4-271 (r4)
       "tolerance": desc(NUM, "m/s of the burn left at which it ends (default: 0.002 for a node under 10 m/s, such as a rendezvous burn or a correction, 0.02 above; 0.001 to 5)."),
       # FORK: R4-322 (r4)
       "anyway": desc(BOOL, "Fly a node whose burn grew since it was made (refused by default: plan it again instead)."),
       **LIMIT_PARAMS, **SETTLE_PARAM}, title="Execute node")
def t_execute(a):
    return text(rpc("execute_node", clean(a, "warp", "autostage", "late_limit_s", "tolerance", "wait_limit_s", "time_limit_s", "settle", "anyway")))


@tool("ksp_land",
      """Autopilot: land the vessel, whatever the world. Returns at once; follow it with ksp_wait
      until={"program_done": true} (or put it in a flight plan). Give lat and lon, a landed vessel as
      target, a place, or heading + distance_m to land at a chosen spot; give nothing to come down under
      the track. Check a spot first with ksp_terrain (slope).
      Airless bodies (Mun, Minmus...): powered descent with the gear out, from a low orbit (10 to 20 km; the
      Mun needs about 750 m/s). Aimed, it plans and flies the de-orbit burn including the plane change,
      coasts, brakes to a stop over the spot and descends: expect to land within a few tens of metres.
      Its reply's plan: deorbit_burn_dv, plane_change (normal_dv, in_plane_dv, extra_dv: what turning the plane
      adds; spot_off_track_km at the arrival; ground_turn_per_orbit_deg, about 6 from a low Mun orbit;
      orbit_inclination_deg against spot_lat: a spot beyond the inclination never passes under the track,
      whatever the wait), sun_deg_at_arrival and daylight_at_arrival, the delta-v estimate. predict=true with the spot gives that plan only: no node, nothing started (the
      burn is searched within the next orbit; a cheaper spot or arrival plane is the way to a smaller one).
      On the ground or not in an orbit (a hop), predict with a spot gives the spot's ground and its sun
      (sun_deg, daylight, sunset_in_s, sunrise_in_s) instead, as ksp_terrain does.
      Bodies with air (Kerbin, Duna, Eve, Laythe): flies the de-orbit burn, drops everything staged before
      the parachutes (a capsule sheds its service module; a craft with legs or wheels keeps everything
      unless stage=true), holds the heat shield into the wind and opens the parachutes when it is safe.
      Where the air is too thin to slow the vessel in time it burns the engine until the parachutes can
      open, and it lands on the engine when parachutes are missing or too weak, so a lander for Duna
      needs parachutes plus roughly 600 m/s, and a craft with no parachutes needs a strong engine.
      It opens EVERY packed parachute on the craft, whatever its stage: name in keep_chutes the ones a
      later landing needs (a return pod's, riding on a lander). A landing on the engine burns the engines
      that are lit or whose stage has fired (the plan's landing_engines lists them, and those waiting in
      later stages): if that stage holds too little for the landing it stages on to the next engine before
      the braking, and again if it runs dry; a stage not meant to land the craft is better dropped before
      ksp_land.
      Aimed (from orbit only), it times the de-orbit burn from a drag prediction, separates sideways-on and
      holds the parachutes until 3.5 km up; a capsule has landed 250 m from its target this way, but allow
      a kilometre or two, and more when the engine has to help on the way down. Aircraft land with ksp_fly.
      With air, the reply's plan has predicted_landing when no de-orbit burn is flown (a capsule already
      coming down, e.g. home from a moon): lat, lon, biome, water or ground, when, peak g, where and when
      the parachutes open and the touchdown speed (opened as soon as the game calls it safe), the drag area,
      and water along the track; predict=true gives only that, for the path with its maneuver nodes, and
      starts nothing (it leaves out the stages before the parachutes whenever there are parachutes; this
      landing itself keeps them on a craft with legs or wheels unless stage=true). Given a spot it cannot
      aim for (not in orbit), ksp_land still STARTS the landing, unaimed; predict=true is the read-only form.
      To aim a capsule already on its way down, use ksp_plan correct with lat and lon (or place) before
      separating. charge_warning (here and in ksp_plan's 'landing' replies): the charge will not hold the
      attitude to the parachutes; from then the craft is not held tail-first and the landing scatters by
      km (add a battery). A flight event says "control lost" if it happens while a program flies.
      Airless: the reply has stages_warning (and a "landing: ..." flight event, for a flight plan's land step)
      when the craft still has engines in stages not fired yet, saying which, their stage and thrust, and
      whether they sit below the active engine (a lander still carrying its transfer stage). The landing
      stages by itself when the running engines are spent and fires them in order; stage away what it will
      not use before you start it (ksp_control stage), unless the craft is meant to land on them.
      Aimed, far from the spot (over 3 km) and slow (a hop begun nearly straight up, deorbit=false), it flies a
      ballistic hop toward it (45 deg) and brakes there, rather than holding its height and creeping over.
      turn_warning (airless, and a flight event): a 90 deg turn takes over 45 s on the craft's reaction
      wheels (and RCS when on) with the engine off; the attitude can swing before the final hover.
      Braking: """ + ALIGN_GATE_TEXT + """ Past the limit braking for the parachutes is
      given up (the parachutes, or the engine as the last resort); the airless braking says so and goes on.""",
      # FORK: R4-146 (r4) -- stages_warning, above
      {"lat": NUM, "lon": NUM, "target": desc(STR, "A landed vessel to come down beside (name or id)."),
       "place": desc(STR, "On Kerbin: launchpad, runway, island_runway..."),
       "heading": NUM, "distance_m": NUM, "offset_m": desc(NUM, "How far from the target vessel to land (default 80)."),
       "clearance_m": desc(NUM, "Airless, aimed: height above the spot at which to arrive and brake (default 2500)."),
       "touchdown_speed": NUM, "safety_factor": desc(NUM, "1.2 default; larger starts the final burn earlier."),
       # FORK: R4-58 (r4) -- the final hover
       # FORK: R4-151 (r4) -- and the drift held from the end of the braking down, the thrust limited for the final descent
       "null_drift": desc(BOOL, "Airless: from the end of the braking down, take out the sideways drift (toward the spot at a walk, 0.25 m/s) and fly the final descent at a thrust-to-weight of 4 at most (the engines' thrust limiters are lowered for it and restored after, said in flight events); below 15 m above the ground, hover until the sideways speed is under 0.3 m/s and the craft within 4 deg of upright (up to 20 s), then come straight down (default true; false: none of this)."),
       "periapsis_km": desc(NUM, "Atmosphere: where the de-orbit burn puts the periapsis (default 42% of the atmosphere's height, 30% when aiming)."),
       "stage": desc(BOOL, "Atmosphere: drop the stages before the parachutes at entry. Default: yes for capsules, no for craft with legs or wheels."),
       "chutes": desc(BOOL, "Use parachutes (default true)."),
       # FORK: R4-437 (r5)
       "keep_chutes": desc({"type": "array", "items": {}}, "Atmosphere: parachutes this landing leaves packed: ids or names from ksp_vessel_parts (or a pod's, meaning the parachutes mounted on it). For a return pod riding on a lander: without it the landing opens EVERY packed parachute on the craft. A ksp_land without it uses every parachute again."),
       "engines": desc(BOOL, "Allow the engine to help (default true)."),
       "deorbit": desc(BOOL, "Fly the de-orbit burn automatically when in orbit (default true)."),
       # FORK: R4-188 (r4) -- read only
       # FORK: R4-275 (r4) -- airless, with a spot: the plan only
       "predict": desc(BOOL, "Only predict, start nothing. Atmosphere: where the craft comes down on its path (maneuver nodes included). Airless, with a spot: the plan the aimed landing would fly now (de-orbit burn, plane change, sun at the arrival, delta-v), no node made; on the ground or in a hop, the spot's ground and its sun."),   # FORK: R4-277 (r4) -- the hop read
       "warp": desc(BOOL, "Default true: on-rails warp through the coast, to a few minutes before the arrival and then to just before the braking; in the fall, a 3x physics warp only where the game is in its physics-warp mode already (in air). Airless worlds: the fall after the braking is not warped. false: no warp."),   # FORK: R4-108 (r4)
       **LIMIT_PARAMS, **SETTLE_PARAM,
       # FORK: R4-289 (r4) -- a craft resting near the aim refuses the start
       "allow_near": desc(STR, "Airless, aimed: a landing aimed within 50 m of a resting craft (a lander, a wreck, debris; not flags, kerbals "
                               "or deployed science) is refused, since a lander can come down on it. Name the craft to land beside anyway "
                               "(names separated by commas, or \"all\"). The craft given as target is always allowed."),
       # FORK: R4-152 (r4) -- ground the craft can stand on
       "flat_within_m": desc(NUM, "Aimed (airless; and in air for a craft on legs or wheels): when the ground at the spot is steeper than the craft can land on (see max_slope_deg), "
                                  "the aim moves to the nearest flat enough ground within this many metres before the de-orbit burn is planned "
                                  "(default 250; 0 keeps the spot). The reply's 'ground' gives the slope, the craft's tip angle and the move."),
       "max_slope_deg": desc(NUM, "The steepest ground to land on (default: 40% of how far this craft can lean before it falls, "
                                  "measured from its legs and centre of mass with the legs down, between 5 and 12 deg; 8 when the legs are folded "
                                  "or it has fewer than three)."),
       # FORK: R4-154 (r4) -- experiments at the first ground contact
       "science_on_touch": {"type": "array", "items": STR, "description":
           "Experiments to run in the first physics step the craft is landed or splashed, before a bounce or a slide can take "
           "the moment away: experiment ids, titles or part names (e.g. [\"seismicScan\"] or [\"sensorAccelerometer\"]). "
           "What ran, the situation and biome, and later the data are flight events and part of the landing's result."}},
      title="Land")
def t_land(a):
    return text(rpc("land", clean(a, "lat", "lon", "target", "place", "heading", "distance_m", "offset_m", "clearance_m", "touchdown_speed", "safety_factor",
                              "periapsis_km", "stage", "chutes", "keep_chutes", "engines", "deorbit", "warp", "null_drift", "wait_limit_s", "time_limit_s",
                              "science_on_touch", "flat_within_m", "max_slope_deg", "predict", "settle", "allow_near")))   # FORK: R4-188 (r4) -- predict; R4-289 allow_near


@tool("ksp_terrain",
      """What the ground is like at a spot: terrain height, slope (and whether that is fit to land on), biome,
      distance and bearing from the vessel, and, near the vessel, any building or runway standing there.
      Also the sun at the spot: sun_deg (above the horizon), daylight, sunset_in_s and sunrise_in_s (the
      next of each, seconds from now), solar_day_s; with in_s, sun_deg_then and daylight_then so long from
      now (a hop's arrival). Works landed, in flight and from the tracking station (give body).
      Give lat and lon (and body when no vessel is being flown), a landed vessel as target, a place
      (launchpad, runway, runway_west, runway_east, island_runway), or heading + distance_m from the vessel;
      nothing at all means the ground under the vessel. Use it to choose a landing site or check a route.""",
      {"lat": NUM, "lon": NUM, "body": STR, "target": STR, "place": STR, "heading": NUM, "distance_m": NUM, "in_s": NUM},
      read_only=True, title="Terrain at a spot")
def t_terrain(a):   # FORK: R4-277 (r4) -- the sun, in_s
    result = rpc("terrain", clean(a, "lat", "lon", "body", "target", "place", "heading", "distance_m", "in_s"))
    if isinstance(result, dict) and "sun" not in result and "body" in result and result.get("body") != "Sun":
        result["sun_NOT_READ"] = "This game's AI Bridge is an older build with no sun read at a spot (in_s ignored)."
    return text(result)


# FORK: R4-111 (r4) -- the charge stop and how to stop a drive
@tool("ksp_drive",
      """Autopilot: drive a rover over the ground to a spot and stop there with the brakes on. Give lat and
      lon, a landed vessel as target, a place (launchpad, runway...), or heading + distance_m. It learns
      which way this rover's wheels drive and steer, holds 'speed' (default by surface gravity: 8 m/s on
      Kerbin, about 3 on the Mun, 2 on Minmus; rovers flip when turned fast or bounce on low gravity), and finds its own way round buildings, other vessels, steep banks and drops, backing up when
      it has to. If it ends up boxed in it stops and says what is in the way. If the target keeps falling
      further off the nose with the steering hard over it steers the other way (said in a flight event);
      a wheel damaged on the way stops it with the brakes on and names the wheel. A vessel given as target is
      the goal, not an obstacle: it is followed where it stands and stop_distance_m is the gap to its nearest
      part; under 10 m the last 10 m are driven at 0.25 m/s (brakes over 0.3), and 0 drives on until
      touching it, the last metre at 0.4 m/s (an ARMED Klaw takes hold at that speed, not at 0.25, and ends the
      drive, the two craft one; an unarmed Klaw is said in a flight event at the start; standing against the
      target 5 s with no hold ends it as arrived and says so). Start such a drive 15 m or
      more away: it first nudges the wheels a few metres to learn forward and steering. Returns at once; ksp_wait
      until={"program_done": true}. Needs powered wheels and electric charge: a flight event says when a quarter
      is left, and the drive stops (brakes on) at a tenth. To stop a drive yourself: ksp_autopilot action=abort
      (the brakes go on).""",
      {"lat": NUM, "lon": NUM, "target": STR, "place": STR, "heading": NUM, "distance_m": NUM,
       "speed": desc(NUM, "m/s, default 8."), "stop_distance_m": desc(NUM, "How close counts as arrived (default 5; 25 for a vessel). To a vessel: the gap between the two craft, 0 to 500 (0: until touching it); to a spot: 2 to 500."),   # FORK: R4-380 (r4)
       # FORK: R4-172 (r4) -- a limit on the whole drive
       "time_limit_s": desc(NUM, "Stop the drive (failed, brakes on) after this many game seconds (default: three times the straight "
                                 "drive at 'speed' plus 180 s, 300 at least; 0: no limit).")},
      title="Drive rover")
def t_drive(a):
    return text(rpc("drive", clean(a, "lat", "lon", "target", "place", "heading", "distance_m", "speed", "stop_distance_m", "time_limit_s")))


# FORK: cs32 -- land: throttle, the too-fast refusal, no monopropellant in the speed hold; upstream's land text ends "final_km (default 8)."
# FORK: R4-59 (r4) -- cruise: height before speed; land: the far-below go-around and the approach speed raised at the wing's limit
# FORK: R4-59 v2 (r4) -- the throttle from height and speed together; the slowest speed learned in flight; landing: too fast, touchdown zone, brakes; R4-64: terrain
@tool("ksp_fly",
      """Aircraft autopilot (winged craft in an atmosphere). mode:
      takeoff - from a runway or flat ground: holds the centreline, rotates, climbs to altitude_m (above sea
        level, default 1000 m up), retracts the gear, then holds heading and speed. Optional heading to turn
        to after lift-off, speed, rotate_speed, pitch.
      cruise - set or change what is held: heading, altitude_m, speed (m/s) or throttle (0 to 1). The hold
        stays on after every other mode finishes, so the aircraft never flies unattended. Under a speed the
        throttle works from height and speed together (energy: "energy" in the status): a craft below its
        path gets power even when fast, one too fast on a descent idles and eases the descent. It learns the
        slowest speed the craft can fly from the elevator (at full up, the angle of attack it can still hold)
        or the wing giving out, and holds at least 1.15 times that ("slowest_here", "speed_target" in the
        status; a log line says so). A throttle given is held as given. It watches the
        ground ahead and climbs above the set altitude to stay terrain_clearance_m (default 300) over
        high ground, coming back down afterwards; 0 switches that off.
      goto - fly to lat/lon, a place (island_runway, runway...), a landed vessel, or heading + distance_m;
        finishes when it gets there (radius_m, default 1500) and keeps flying straight on. Its reply gives
        turn_radius_m (speed squared / (g tan bank_limit): about 50 km at 700 m/s and bank 45) and a
        turn_warning when the place is inside the turn circle (turning toward it circles it): slow down,
        raise bank_limit or fly past and come back; keep a route's legs longer than about two turn radii.
      land - a full approach and landing: runway "ksc" (default; picks the end to approach from), ksc_09,
        ksc_27, island, island_09, island_27, or your own strip {"lat","lon","heading","altitude_m","length_m"}
        on any flat ground. It flies to a point on the extended centreline, follows the glide slope,
        flares, touches down, lowers the nose wheel and brakes to a stop; it goes around by itself if badly
        lined up, far below the glide path or low over the ground more than 2 km out, too fast on final with
        the throttle closed (airbrakes first; the next approach 1° shallower), or still in the air past the
        touchdown zone; on the runway, if the braking it measures would not stop it before the end, it takes
        off again (touch-and-go) while there is runway for that, else brakes on. "wheel_brakes" in the reply
        counts the wheels with brakes and warns when none has any (it then rolls kilometres). The
        approach speed is 1.25 times the slowest speed learned in flight when that is known, else from the
        wings ("approach_speed_from" says which); "approach_terrain" gives the ground under the approach and
        warns when the glide path passes close to it. The result gives the speed at the touch, where it
        stopped and whether on the runway. Optional approach_speed, glideslope (degrees, default 4), final_km (default 8), throttle (0 to 1:
        held instead of a speed; 0 glides, and a glide does not go around). It refuses a hand-off far
        faster than its approach (above 3.5 times the approach speed, at least 400 m/s): slow down first
        with goto and throttle 0. No speed hold ever burns monopropellant engines (the RCS's fuel).
      off - hand the controls back. No mode: report what is being held.
      Programs return at once; ksp_wait until={"program_done": true}. Speeds are airspeeds (in a weather
      mod's wind they differ from the speed over the ground; the nose crabs into a crosswind), picked from
      the wing area when you give none. Start take-offs from the runway (ksp_launch site Runway).
      takeoff: """ + SETTLE_TEXT,
      {"mode": enum("takeoff", "cruise", "goto", "land", "off", "status"),
       "heading": NUM, "altitude_m": NUM, "speed": NUM, "throttle": NUM,
       "lat": NUM, "lon": NUM, "target": STR, "place": STR, "distance_m": NUM, "radius_m": NUM,
       "runway": {"description": "For land: a name (ksc, ksc_09, ksc_27, island, island_09, island_27) or {lat, lon, heading, altitude_m, length_m, width_m}."},
       "approach_speed": NUM, "glideslope": NUM, "final_km": NUM, "rotate_speed": NUM, "pitch": NUM, "bank_limit": NUM,
       "terrain_clearance_m": NUM, **SETTLE_PARAM},
      title="Fly aircraft")
def t_fly(a):
    params = clean(a, "mode", "heading", "altitude_m", "speed", "throttle", "lat", "lon", "target", "place", "distance_m", "radius_m",
                   "runway", "approach_speed", "glideslope", "final_km", "rotate_speed", "pitch", "bank_limit", "terrain_clearance_m", "settle")
    return text(rpc("fly", params))


# FORK: cs29 -- the Klaw: a sentence in the description, target_part, and the speed's default with a Klaw; upstream's description ends "(the vessel becomes two; the reply names the other half)."
@tool("ksp_dock",
      """Docking. action=ports lists the docking ports of this vessel and of the target with their sizes and
      states. action=dock flies the docking with RCS: it turns this vessel's port to face the target's,
      flies round to a point straight out from the target port, then closes at a crawl until the ports
      latch; the two vessels become one. Rendezvous first (ksp_plan transfer, or rendezvous for a craft a few
      km away on nearly your orbit, then match_velocity at closest approach) so that the target is within about
      2 km, ideally 200 m, and nearly at rest relative to you.
      Needs RCS thrusters, monopropellant and a free port of the same size on each vessel. A target that is
      turning slowly is followed round (up to about 12 degrees a second; steadier is cheaper), and roll is
      matched then, or whenever you give roll (degrees between the two ports' "up" marks). The TARGET holds
      an attitude (ksp_attitude anti_target or any other hold) only while it is the active vessel: after you
      switch to the docking craft it turns slowly (0.07-0.1 degrees a second in a test), so dock soon after
      the switch; a quick approach to about 100 m and then the docking costs less monopropellant than a slow
      one that keeps following the turning port. Returns at once; ksp_wait until={"program_done": true}. action=undock releases a docked port (the vessel becomes
      two; the reply names the other half). action=abort stops a running docking (or Klaw grab) with a BRAKE:
      it brakes to rest against the target on RCS, still facing it, then ends ("aborted as asked: at rest
      N m from the port"); ksp_wait until={"program_done": true}. Do not stop a closing craft by turning RCS
      off: nothing brakes it then.
      Once lined up (at rest, or drifting slowly with room to spare) it fires short test pulses, each axis one way and back (at most 9 s and a few
      units of monopropellant; an event gives the push per axis and any axis that pushes the other way round),
      so it knows which way and how hard the thrusters push before it moves. Speeds follow that push, measured
      again as they fire (ksp_vessel autopilot.detail.push: push_m_s2, push_rated_m_s2, mono_left, mono_per_s,
      test_pulses). An event says when the push is under half
      the rated one (thrusters off the centre of mass hold the attitude against each other: spread RCS blocks
      ahead of and behind the centre of mass), and one when monopropellant lasts under 2 minutes at the rate
      used. With only enough left to stop, the program stops short of the port and fails, at rest.
      After the test pulses it ESTIMATES the monopropellant the way in takes (the measured push, the speed,
      the way round to the port, and the pull between two orbits that far apart, held off all the way: it grows
      with the distance and the time) and, when it does not fit, fails at once, at rest, saying what it needs
      and the speed that would fit if one does; then close in on the main engine first (ksp_plan
      maneuver=approach) or pass anyway=true.
      A Klaw (Advanced Grabbing Unit) holds on to a craft with no docking port: my_port="klaw", or by itself
      when this vessel has a Klaw and no free pair of ports fits. It is armed, turned to face a part of the
      target (target_part, or whichever part it meets first), and closes until it grabs on touching (below
      1 m/s). action=ports lists this vessel's Klaws too; action=undock port="klaw" lets go.""",
      {"action": enum("ports", "dock", "undock", "abort"),
       "target": desc(STR, "Vessel to dock with (name or id); default the current target."),
       "my_port": desc(STR, "Which of this vessel's ports to use (id or name from action=ports)."),
       "target_port": STR, "port": desc(STR, "For undock: which port to release."),
       "target_part": desc(STR, "For a Klaw: which part of the target to grab (title, name or id)."),
       "speed": desc(NUM, "Top speed at every range, m/s (default: 2 within 60 m of the target, up to 5 farther out; with a Klaw 1, at most 1). Lower wherever the measured push could not stop from it."),
       "roll": desc(NUM, "Match roll: degrees between the ports' up marks (0 lines them up)."),
       "anyway": desc(BOOL, "dock: fly in even when the monopropellant estimate after the test pulses says it does not fit (default false).")},
      ["action"], title="Docking")
def t_dock(a):
    action = a["action"]
    if action == "ports":
        return text(rpc("ports", clean(a, "target")))
    if action == "undock":
        return text(note_events(rpc("undock", clean(a, "port"), timeout=30)))
    if action == "abort":   # FORK: R4-267 (r4) -- a braking stop
        try:
            return text(rpc("dock_abort", {}))
        except BridgeError as e:
            if "Unknown method" not in str(e):
                raise
            raise BridgeError("This game's bridge is older and has no docking abort; nothing was changed. Brake by hand: "
                              "ksp_attitude target_retrograde with RCS on until the relative speed is near 0, then stop the program "
                              "(turning RCS off alone leaves a closing craft with nothing to stop it).")
    return text(rpc("dock", clean(a, "target", "my_port", "target_port", "target_part", "speed", "roll", "anyway")))


@tool("ksp_eva",
      """Kerbals outside the ship. action:
      status - who is aboard or outside, what the kerbal is doing, jetpack propellant, hatches and ladders
        in reach, nearby vessels. Also each kerbal's trait and level and the repair kits carried (aboard: per
        kerbal, and kits stored in the ship's parts); outside: repair_skill, repair_kits, inventory, and broken
        parts within 50 m.
      start - send a kerbal out of the vessel being flown (kerbal: a name; default the first aboard). The
        kerbal becomes the vessel you control, usually holding the ladder by the hatch. A hatch the game
        finds blocked refuses it, naming the parts in front of it (ksp_build warns of them at the build).
      let_go - release the ladder (chute: true arms the parachute once the kerbal is clear: a bail-out).
      chute - arm the kerbal's parachute in the air (its own "Deploy Chute" button): it opens by itself as
        the air allows. Do NOT count on a kerbal's parachute opening unarmed: after a bail-out at 3.2 km it
        stayed stowed and the kerbal hit the ground at 136 m/s. status shows "chute" (stowed, active, ...).
        Both arm it only when the kerbal is 20 m clear of every craft and not tumbling: the call waits
        for that up to 6 s (not below 1,500 m above the ground). Armed 3.6 m from a falling pod, the
        parachute was CUT by the game within a second, the kerbal tumbling: a cut one cannot be armed
        again. chute_pressed says how long it waited and names a cut. Bail out high (3 km or more above
        the ground).
      get_up - stand a fallen kerbal up. jump. jetpack (on: true/false).
      walk - on the ground, walk or run to lat/lon, a vessel (target), or heading + distance_m. It stops
        within radius_m of it (default 1.5 m for a point, 4 m for a vessel, 0.4 of a heading + distance_m step's length within 0.5-1.5 m;
        at least 0.5: a rock's Pickup row shows only within about 0.5 m; a step under about 1 m does not move the kerbal, the reply says so).
        Where the gravity is too low to walk (the Mun, Minmus) the kerbal bounds: near the spot the bounds get
        shorter, and the walk ends only once the kerbal is down again (a bound in the air cannot be stopped).
      fly - by jetpack to a vessel's hatch or a named part (target, part), in space or in low gravity. part
        takes the id from ksp_eva parts or ksp_vessel_parts, or a title; one that matches nothing is refused.
        A named part that has a hatch: the flight ends at THAT hatch, not at the first hatch of the craft in reach.
        To a part with no hatch the kerbal stops within reach of its EVA buttons and HOLDS there (up to 10 min,
        or until the next movement, stop or repair); wait with ksp_wait until={"program_done": true} only for
        hatches, and check status's program "holding ..." for parts. Where the straight way runs through a
        craft (the one the kerbal leaves included) it flies round it by turn points (program "going round
        ..."; the result says how many); with no clear way round within 25 m it stops and says so: dock and
        move the crew inside instead. Board flies the same way.
      parts - the EVA-only buttons (Repair and others) on parts of other craft within 50 m (target: one
        craft; radius_m), each with the part's id and state, the distance and the button's range, and ready
        or what is missing (too far, needs an engineer, needs N repair kits).
      repair - press the game's own Repair on ONE broken part (part: its id; target: the craft). Refused with
        the reason, nothing used up, when not ready (see parts) or when another player flies that craft.
        Uses up the game's number of repair kits; a repaired panel is left retracted.
      board - go back to a ship (target, default the nearest with a free seat) and climb in: by jetpack where
        it can lift a kerbal, otherwise on foot and up a ladder (the ship needs rungs from the ground to the
        hatch; ksp_part_info gives a pod's hatch angle for placing them). From the ground, a hatch more than
        about 1.4 m above the ground under it, with no ladder of the craft down to the ground and no jetpack
        that lifts in this gravity, is refused at once with what would make it possible (anyway=true walks
        to it all the same). So is a craft that has tipped over with its free hatches against the ground:
        nobody can board it (status's nearby list marks it hatch_blocked). into (or part) names the PART to
        board, by its id or title: the kerbal then goes to that part's own hatch and no other (two docked craft
        are one craft: without into the nearest free hatch is taken, which beside a ferry docked to a station is
        the ferry's). A named part with no seats, no free seat or no hatch of its own is refused with the reason;
        into a part without a hatch (a lab, for one) the way is: board a part that has one, then ksp_crew
        action=transfer.
      flag - plant a flag (name: the site name). stop - cancel the movement.
      inventory - what the kerbal carries (slot, part, deployable kind) and its room (slots, volume L, mass t), and the
        containers within 50 m (radius_m) with what they hold, their distance and reach (5 m for most).
      take / store - move one cargo part from a container in reach to the kerbal, or back (part: a name or title; from /
        into: a container's id or title). A kerbal has 2 slots, 40 L and 0.065 t: with its jetpack and parachute it has
        NO room for a deployable part (25-35 L): store part=evaJetpack first (and evaChute for a 35 L part), take them back after.
      place - set a Breaking Ground deployable part down and deploy it (standing still on the ground): the game's own
        Deploy and placement, about 1 m in front of the kerbal (turn it by walking a step that way first). The part comes
        from the kerbal or, taken first, from a container in reach; make_room=true stores the jetpack (then the parachute)
        in that container to make room. Refused, nothing used, when something stands where it would go, and on a
        LunaMultiplayer server inside its safety bubble (100 m or so round a launch site's spawn point: there no craft but
        the one flown is loaded, so the part would never work; the refusal says how far to walk out). The reply gives
        the part's id, its power and connection state and the station it reports to.
      retrieve - pick a deployed part up into the kerbal's inventory again (part: its id).
      Deployed science: ksp_science action=deployed. An Experiment Control Station links deployed parts within 20 m,
        ONE of each experiment (a second Go-ob stays unlinked); the station and each experiment need 1 power unit each,
        a solar panel or an RTG gives 1 (sun needed for the panel).
      Walk, fly and board return at once; ksp_wait until={"program_done": true}. EVA reports and surface
      samples: ksp_science run while the kerbal is the vessel being flown. Switch back to the ship with
      ksp_vessels switch.""",
      {"action": enum("status", "start", "walk", "fly", "board", "parts", "repair", "let_go", "chute", "get_up", "jump", "jetpack", "flag",
                      "inventory", "take", "store", "place", "retrieve", "stop"),
       "kerbal": STR, "target": STR, "part": STR, "lat": NUM, "lon": NUM, "heading": NUM, "distance_m": NUM,
       "radius_m": NUM, "run": BOOL, "on": BOOL, "name": STR, "speed": NUM,
       # FORK: R4-212 (r4)
       # FORK: R4-290 (r4) -- also past the refusal of a tipped-over craft whose hatches face the ground (board text above)
       "anyway": desc(BOOL, "board: walk to a hatch the bridge finds out of reach from the ground, or facing the ground on a tipped-over craft, all the same."),
       # FORK: R4-259 (r4)
       "chute": desc(BOOL, "let_go: arm the kerbal's parachute as it lets go."),
       # FORK: R4-284 (r4)
       "from": desc(STR, "take, place: the container (its id or title) to take the part from; default the nearest in reach holding it."),
       "into": desc(STR, "store: the container (its id or title) to put it into; default the nearest in reach with room. board: the part to board (its id or title), and no other."),
       "make_room": desc(BOOL, "place, take: store the kerbal's jetpack (then parachute) in a container in reach first when the part does not fit (slots, volume, or the kerbal's carry mass: take keeps the game's limits).")},
      ["action"], title="EVA")
def t_eva(a):
    # FORK: R4-262 (r4) -- the walk text gives the stop radius (radius_m default 1.5 m for a point, 4 m for a vessel, at least 0.5)
    params = clean(a, "action", "kerbal", "target", "part", "lat", "lon", "heading", "distance_m", "radius_m", "run", "on", "name", "speed", "anyway", "chute",
                   "from", "into", "make_room")  # FORK: R4-284 (r4)
    guard_cargo("eva", params)   # FORK: R4-284 (r4)
    result = note_events(rpc("eva", params, timeout=40))
    # FORK: R4-259 (r4) -- a game on an older bridge lets go and ignores chute: say so, or the kerbal falls unarmed
    if params.get("chute") and params.get("action") in ("let_go", "letgo", "release_ladder") and isinstance(result, dict) and "chute_pressed" not in result:
        result["chute_NOT_ARMED"] = ("This game's bridge is older and ignored chute=true: the kerbal let go with the parachute NOT armed. "
                                     "Arm it now: ksp_raw method=part_do params={\"part\": \"<the kerbal's part id>\", \"do\": \"Deploy Chute\"}.")
    return text(result)


# FORK: cs18 -- A: stage_dv_left and warp_rate, watchable and conditions
WATCHABLE = """altitude, height (above the ground), surface_speed, orbital_speed, vertical_speed,
apoapsis, periapsis, time_to_apoapsis, time_to_periapsis, mach, dynamic_pressure (kPa), throttle, thrust (kN),
mass (t), pitch, heading, roll, g_force, distance_to_target, relative_speed (to the target), dv_left,
stage_dv_left (the stage now firing), warp_rate (1 normal, 2 to 4 physics warp, 5 and up on rails),
heat (the hottest part's temperature, percent of what destroys it: inside or skin, the nearer),
latitude, longitude (degrees, longitude -180 to 180), aoa (degrees of the nose above the airflow, its pitch part, as
the flight record's aoa_deg), sideslip (its sideways part), nose_off_airflow (the whole angle between the nose and the
airflow, both parts together), turn_rate (degrees a second, every axis)"""
# FORK: R4-79 (r4) -- heat, watchable and a condition (heat_above in an entry's abort_if)
# FORK: R4-182 (r4) -- latitude, longitude
# FORK: R4-252 v2 (r4) -- aoa, sideslip, nose_off_airflow, turn_rate in the list

WAIT_CONDITIONS = """program_done (true), ut, altitude_above, altitude_below, apoapsis_above, apoapsis_below,
periapsis_above, periapsis_below, time_to_apoapsis_below, time_to_periapsis_below, vertical_speed_above,
vertical_speed_below, speed_above, speed_below (surface speed), height_above_ground_below,
dynamic_pressure_below, situation (e.g. "LANDED" or ["LANDED","SPLASHED"]), body, node_in_below,
fuel_below (true: engines flamed out), distance_to_target_below, scene, sequence_done (true: the flight
plan has ended), chat_says (a word or a list: a server chat line from another player that contains it; a line
that came in up to chat_since_s real seconds before the wait counts too, default 600, so a line already given
to you in an earlier reply is not missed), warp_gate_open (true: LunaMultiplayer's warp gate lets this game warp:
no hold, no no-warp window, no other player warping), biome_changed (true: the craft is over another biome, or
world, than when the wait or step began), biome (a name or a list, e.g. "Farside Crater" or ["Canyons", "East
Crater"]: the craft is over one of them; ksp_science status gives the biome under it), part_lost (true: the craft
flown lost a part since the wait, step or plan began: destroyed, or come off by force; decouplers and staging do
not count)."""
# FORK: R4-182 (r4) -- biome_changed, biome
# FORK: R4-252 (r4) -- part_lost; aoa, sideslip, turn_rate below
# FORK: R4-252 v2 (r4) -- aoa is the pitch part (as the record's aoa_deg), nose_off_airflow the whole angle; the example's bar
WAIT_CONDITIONS += """ The air's angles, in degrees, as the flight record and ksp_air give them: aoa_above / aoa_below
the nose above the airflow (its pitch part, signed: below the airflow is negative), sideslip_above / _below its sideways
part, nose_off_airflow_above the whole angle (both parts together, never negative: the one to guard a crewed ascent on);
none is known below 12 m/s through the air, so none holds on the pad. turn_rate_above: how fast the craft turns, degrees
a second. A crewed ascent's automatic abort, as a second plan beside ksp_ascent: a wait step until {"for_s": 0.5,
"part_lost": true, "turn_rate_above": 25, "all": {"nose_off_airflow_above": 15, "dynamic_pressure_above": 3,
"altitude_below": 30000}} (any one holding for 0.5 s), then control abort=true. Read the craft's own wobble in a
rehearsal's record first (aoa_deg and sideslip_deg, nose_off_airflow_deg): a bar inside it aborts a good flight."""
# FORK: cs18 -- A: any watched value as a condition, "all" groups; F07: "any of" said
# FORK: R4-54 (r4) -- body beside conditions on the flight qualifies them
WAIT_CONDITIONS += """ Also <value>_above and <value>_below for any value watch knows (below), e.g.
dv_left_below, stage_dv_left_below, mach_above, g_force_above, warp_rate_above, latitude_above; each met says the value read.
A spot on the map: {"all": {"latitude_above": -2, "latitude_below": 2, "longitude_above": -60, "longitude_below": -55}}.
The conditions of one 'until' are "any of": the first that holds ends it. "all": {...} holds only when every
condition inside it does, e.g. {"all": {"altitude_above": 10000, "surface_speed_above": 300}}.
"body" beside conditions on the flight qualifies them: {"altitude_below": 60000, "body": "Kerbin"} is "below
60 km at Kerbin" (alone, or beside only ut, scene, program_done, sequence_done, chat_says or warp_gate_open,
it is a condition of its own: the craft is in that body's sphere of influence).
A burn moves the apsides: a stop on time_to_apoapsis_below or time_to_periapsis_below during a burn may never
come (the burn pushes that apsis away). End a burn on dv_left_below, the other apsis (e.g. periapsis_above) or
program_done."""
# FORK: cs18 -- sec. 3.10: the ends where the AI cannot act, the new events, the events not shown, what a new program replaced
# FORK: cs23 -- F34: a wait on distance_to_target_below ends when there is no target
# FORK: cs33 -- the wait's end on a line in the server chat
# FORK: R4-79 (r4) -- the "heat" event
# FORK: R4-129 (r4) -- the "airstream" event, hottest_part
WAIT_ENDS = """ It also ends when you can no longer act: the player paused the AI or took the controls, or the flight
      was left (stopped_because says which); tell the player, and wait for them before acting again.
      A wait on distance_to_target_below ends when there is no target (a dock, a decouple, a crash, a recovery or
      LunaMultiplayer rebuilding the craft drops it): set it again with ksp_vessels target.
      In multiplayer it ends too when another player writes in the server chat (the lines are in "server_chat"),
      unless the wait is for chat_says: then only a matching line ends it. Events
      include "no thrust" (the throttle up and no thrust for 3 s, with why), each engine's "flameout", and
      "heat" (the hottest part passing 80% and 95% of the temperature that destroys it, with how fast it rises),
      and in an entry "airstream" (a part moving into or out of the wake of the parts ahead, such as a heat
      shield's shadow, by the share of its skin in the flow, or into or out of a closed fairing or bay; a
      flickering part is told at most every 20 s, with its count of flips). ksp_vessel names the hottest part
      in the air (hottest_part: skin and inside temperatures against their limits, exposed_pct of its skin in
      the flow, convection_kw, shielded_from_airstream = inside a closed fairing or bay).
      events_not_shown: how many events since your last call are not in the reply (ksp_events since=... gives
      the last 100). A command that starts a program while another runs replaces it, and its reply says so
      ("replaced")."""


# FORK: R4-26 (r4) -- chat_says (in WAIT_CONDITIONS and WAIT_ENDS); R4-9 (r4) -- waits outside flight and the call budget
# FORK: R4-13 (r4) -- warp_gate_open (in WAIT_CONDITIONS)
# FORK: R4-145 (r4) -- a contract objective that comes and goes ends no wait
@tool("ksp_wait",
      """Wait in real time until something happens, instead of polling. Returns as soon as any condition in
      'until' holds, a flight event occurs (staging, explosion, SOI change, a program or flight-plan step
      ending), or timeout_s passes; the reply says which, with brief telemetry and every event since your
      last call. A contract objective's "no longer met", and any later change of one already reported
      ("again"), is listed but ends no wait; with an until, no contract news ends it (an objective first met,
      a contract accepted or completed) unless stop_on_contract=true. A wait with an until that an event ends
      first says so: stopped_because starts "ENDED EARLY, THE UNTIL IS NOT MET" and until_met is false; then
      what you waited for has NOT happened (do not cut the throttle or stage as if it had). Conditions: """ + WAIT_CONDITIONS + """
      Example: {"until": {"program_done": true}, "timeout_s": 600}. "for_s": N beside the conditions makes them
      count only once they have held N game seconds without a break (a one-frame jolt does not end the wait).
      Ask for as long as you like (up to an
      hour): the server knows how long this client lets a call run and returns "timeout" when that
      budget ends, so simply call again. The budget grows as longer calls prove to work.
      Outside flight (space centre, editor, tracking station, main menu) a wait works the same way: ut,
      scene, sequence_done, chat_says, warp_gate_open, the player's words and the server chat end it, and one call still
      lasts at most this client's call budget (call_budget_s in the reply), so a long wait is several calls.
      watch: values sampled all through the wait and given back as series ("watched": t_s and one list per
      value, at most 120 samples), to see how a climb or a burn went and not only where it ended: """ + WATCHABLE + """.""" + WAIT_ENDS,
      # FORK: cs18 -- A: "all" groups in the schema's words; sec. 3.10: the wait's ends, above
      {"until": {"type": "object", "description": "Conditions, any of which ends the wait; \"all\": {...} holds only when every condition inside it does; \"for_s\": N, only once they have held N game seconds."},
       "timeout_s": desc(NUM, "Real seconds to wait at most (default 120). The reply's call_budget_s tells you how long one call can currently last."),
       "stop_on_event": desc(BOOL, "Return early on a new flight event (default true); a contract objective that comes and goes does not count."),
       "stop_on_contract": desc(BOOL, "Default FALSE for a wait with an until, TRUE for one without. true: return early on contract news too (an objective first met, a contract accepted or completed)."),
       "watch": {"type": "array", "items": STR, "description": "Values to sample through the wait, e.g. [\"altitude\", \"apoapsis\", \"pitch\"]."},
       "every_s": desc(NUM, "Real seconds between samples (default: the wait over 40).")},
      read_only=True, title="Wait")
def t_wait(a):
    wanted = max(1.0, min(MAX_WAIT_S, float(a.get("timeout_s") or 120)))
    c = ctx()
    budget = LIMITS.budget(explore=True)
    allowed = max(1.0, min(wanted, budget - c.elapsed() - 4))
    c.exploring = allowed > LIMITS.proven()
    result = wait_in_game(a.get("until"), allowed, a.get("stop_on_event", True) is not False, a.get("watch"), a.get("every_s"),
                          a.get("stop_on_contract"))   # FORK: R4-340 (r4)
    if result.get("stopped_because") == "timeout" and allowed < wanted - 1:
        result["call_budget_s"] = round(budget)
        result["note"] = "Returned at this client's current call budget, not at your timeout. Call again to keep waiting."
    global _LAST_WAIT_VESSEL
    v = result.get("vessel")
    if isinstance(v, dict):
        if wait_vessel_unchanged(_LAST_WAIT_VESSEL, v):
            result["vessel"] = "unchanged since the last ksp_wait (%s, %s)" % (v.get("situation"), v.get("body"))
        else:
            _LAST_WAIT_VESSEL = v
    return text(result)


# FORK: R4-46 (r4) -- a craft at rest gives its vessel block once, not at every wait
_LAST_WAIT_VESSEL = None


def wait_vessel_unchanged(before, now):
    """The craft still at rest where the last wait left it: nothing in its vessel block but the mission clock moved."""
    if not before or now.get("situation") not in ("LANDED", "SPLASHED", "PRELAUNCH"):
        return False
    keys = ("situation", "body", "stage", "throttle", "thrust_kn", "engines_flamed_out", "autopilot", "last_program", "flight_plan", "dv_left")
    return (all(before.get(k) == now.get(k) for k in keys)
            and abs((before.get("altitude_m") or 0) - (now.get("altitude_m") or 0)) <= 2
            and abs(now.get("surface_speed") or 0) < 0.5)


# FORK: cs18 -- the warp's traps said where the AI reads
WARP_TRAPS = """ A warp by rate runs on while you think: say where it ends (seconds or ut given with the rate
      end it there, slowing down to arrive; a ksp_wait whose until is met ends it too). It also stops 30 s before
      the ground (on rails), 180 s before the atmosphere (air_lead_s) unless into_atmosphere=true, and at a sphere-of-influence
      change; each stop is a flight event, and the reply's "stops" lists them. A warp while an engine burns under your throttle hold, with no program or flight plan to end
      it: once you think past your response time, the game drops it to 1x (Realtime AI off) or only tells you
      (Realtime AI on), as a flight event."""


# FORK: R4-145 (r4) -- a contract objective that comes and goes ends no warp
@tool("ksp_warp",
      """Time warp. Give one of: to (apoapsis, periapsis, node, soi), seconds, ut, or rate (0 to 7, where 0
      is normal speed). Warping to a node stops a minute before it by default (lead_s). On a server with shared
      alarms (ksp_multiplayer status warp_gate.alarms), a warp by time ends 60 s before the next alarm (the reply's
      "alarm" says so) and none starts inside those 60 s (refused, naming the alarm); a warp with an end (to, seconds,
      ut, or rate with ut or seconds) stopped by a pause of the warp (the server's checkpoint, a player's pause) goes
      on by itself once the pause is over, and one stopped by another player's flight hold, warp turn or warp once that
      ends (up to 20 min) (the reply's "paused" says so: wait, do not warp again). It returns when the
      time is reached or a flight event occurs (not a contract objective that comes and goes); a warp that outlasts this client's call budget reports
      "still warping" and keeps going by itself, so call it again (with ut set to the reply's target_ut after a warp by
      seconds, which count from each call; else with the same arguments) until it says
      "arrived". On-rails warp is impossible in atmosphere or under thrust; 4x physics warp is used there.
      A warp from above the air stops 180 s before the craft enters an atmosphere (air_lead_s: time to act after it, also
      where the game is never paused for the AI, on a multiplayer server) on the way, checked again as it
      goes (the orbit may change: a dropped engine still burning), and at the latest on reaching the air (the
      reply's "atmosphere" says so); into_atmosphere=true warps on. A warp never goes into the ground: it stops
      30 s before the path meets the terrain (the reply's "ground" says where), checked again as it goes, and
      any warp on rails, a program's or the player's own, is slowed and stopped there too (a flight event).
      Nor does a warp run the battery flat: when the electric charge falls fast enough to reach 5 % of the
      capacity (measured over a tenth of an orbit; not in a shadow with panels out, and once only at the floor;
      charge_stop=false: none), the warp ends there (the reply's "charge" gives the charge, the rate, the time to empty, and an
      awake probe core to set to hibernate in warp). Before a long warp of a probe: ksp_part_action action=set
      part=<its core> field=hibernateOnWarp value=true.""" + WARP_TRAPS,
      # FORK: cs18 -- the warp's traps, above
      {"to": enum("apoapsis", "periapsis", "node", "soi"), "seconds": NUM, "ut": NUM, "lead_s": NUM, "rate": NUM,
       "into_atmosphere": BOOL,
       # FORK: R4-178 (r4) -- the stop before the air, settable
       "air_lead_s": desc(NUM, "Seconds before an atmosphere entry that the warp stops (default 180, 10 to 900): the time you have "
                               "to stage, turn or start a program before the air. Two of your calls fit in 180 s."),
       # FORK: R4-153 (r4) -- the charge stop can be turned off for one warp
       "charge_stop": desc(BOOL, "End the warp before the electric charge falls to 5 % (default true). false: warp on regardless "
                                 "(say, to sunrise with the panels out and the battery low)."),
       # FORK: R4-314 (r4) -- the pre-jump check; R4-314 follow-up (r4) -- craft_low_passes
       "check": desc(BOOL, "true: warp NOT; instead list what a jump to ut (or seconds, or days) does by itself: the active contracts "
                           "whose deadline falls inside it (they fail; on a server for everyone) and every craft not landed, uncrewed "
                           "too, whose present path (no burns) enters the air, meets the ground, leaves its world's sphere of influence "
                           "or enters a moon's before the end, with when and who flies it. craft_low_passes (not events): low "
                           "orbits over an airless world whose ground could be looked up only part of the way (no contact found there). "
                           "Use it before any long warp of a shared career."),
       # FORK: R4-336 (r4) -- craft on the ground come to rest after their unpack before a warp packs them
       "anyway": desc(BOOL, "Warp although a crewed craft on the ground near you is still moving 25 s after you asked (normally the "
                            "warp waits until every craft on the ground within physics range has rested 10 s after its unpack, and "
                            "refuses for a crewed one still moving: packed in motion, a craft can run through the ground on rails; the reply's "
                            "ground_settle says how long it waited)."),
       "days": desc(NUM, "With check=true: the jump's length in Kerbin days (6 h)."),
       "debris": desc(BOOL, "With check=true: look at debris paths too (default: only counted).")},
      title="Time warp")
def t_warp(a):
    if a.get("check"):   # FORK: R4-314 (r4)
        return text(rpc("warp_check", clean(a, "ut", "seconds", "days", "debris"), timeout=60))
    params = clean(a, "to", "seconds", "ut", "lead_s", "rate", "into_atmosphere", "air_lead_s", "charge_stop", "anyway")
    c = ctx()
    budget = LIMITS.budget()
    result = None
    while True:
        remaining = budget - c.elapsed() - 6
        params["timeout_s"] = max(5, min(RPC_SLICE_S, remaining))
        result = note_events(rpc("warp", params, timeout=params["timeout_s"] + 8))
        # (what the player has said goes to the model now; the warp carries on by itself and the model calls again)
        if result.get("stopped_because") != "still warping" or remaining <= RPC_SLICE_S or c.cancelled.is_set() or result.get("player_messages") or result.get("server_chat"):  # FORK: cs33 -- server_chat too
            break
        # FORK: R4-196 (r4) -- a warp by seconds goes on to the end of the first slice: the next slices ask for that end's ut. Sent
        # again as seconds, each slice counted them from its own start: a 363,000 s warp was aimed 363,000 s further every 30 s
        # for 15 minutes of real time and ended 8.7 million s (100 days) past its end, the shared universe and the master with it
        if "seconds" in params:
            end = result.get("target_ut")
            if end is None and result.get("ut") is not None and result.get("remaining_s") is not None:
                end = float(result["ut"]) + float(result["remaining_s"])
            if end is not None:
                params.pop("seconds", None)
                params["ut"] = end
        c.progress("warping, %s s of game time to go" % result.get("remaining_s"))
    return text(result)


# FORK: cs27 -- multiplayer: no quicksave or quickload; a revert as LunaMultiplayer allows; upstream: the description ended at "returns to the Space Center."
@tool("ksp_flight_save",
      """Save points and endings for a flight. quicksave / quickload store and restore the flight under
      'name' (do this before anything risky); revert_to_launch puts the craft back on the pad;
      revert_to_editor returns to the VAB with it; recover retrieves a vessel that has landed or splashed
      down on Kerbin and returns to the Space Center. In multiplayer (ksp_status shows "multiplayer"
      connected: LunaMultiplayer) there is no quicksave or quickload, and a revert only of the craft
      launched in this flight, before switching to another; the bridge refuses the rest and says why.""",
      {"action": enum("quicksave", "quickload", "revert_to_launch", "revert_to_editor", "recover"), "name": STR},
      ["action"], title="Save, revert, recover")
def t_flight_save(a):
    action = a["action"]
    if action == "quicksave":
        return text(rpc("quicksave", clean(a, "name")))
    if action == "quickload":
        return text(note_events(slow_rpc("quickload", clean(a, "name"))))
    if action == "revert_to_launch":
        return text(note_events(slow_rpc("revert", {"to": "launch"})))
    if action == "revert_to_editor":
        return text(slow_rpc("revert", {"to": "editor"}))
    return text(slow_rpc("recover", {}))


# ---- world -----------------------------------------------------------------

@tool("ksp_bodies",
      """Planets and moons with the numbers needed for planning: radius, surface gravity, atmosphere height,
      sphere of influence, a sensible low-orbit altitude and its speed, and orbital elements. Give 'name'
      for one body in more detail.""",
      {"name": STR}, read_only=True, title="Celestial bodies")
def t_bodies(a):
    return text(rpc("bodies", clean(a, "name")))


# FORK: cs12 -- the list's launches; show, the tracking station on a vessel
# FORK: cs30 -- action=rename with new_name and type; upstream's description ends "when several share a name, its id from the list."
# FORK: cs48 -- action=terminate and recover, crew_ok
# FORK: R4-37 (r4) -- include_debris: the craft destroyed lately
# FORK: R4-106 (r4) -- guid beside id
@tool("ksp_vessels",
      """Other vessels. action=list shows every vessel in the save with an id, and for each launch its date
      (launched, launched_ut), mission_time and crew ("not launched" while it stands on its pad or runway);
      target sets the navigation target to a vessel or body ('none' clears it), or with port to one docking port
      of a vessel in loading range; switch takes control of
      another vessel; show opens the tracking station on a vessel, selected with the camera on it (from the
      space centre or a flight, which the game saves first; refused while the autopilot or a flight plan
      flies: then ksp_screenshot with view=map and focus=<its name> shows it from the flight).
      'name' may be the vessel's name or, when several share a name, its id or guid from the list (id is this
      game's own number and changes at a dock and between games on a server; guid, the first 8 hex digits of the
      craft's GUID, is the same in every game: use it between players).
      rename sets a craft's name (new_name) and type (type), as the game's Rename Vessel does; name says which
      craft (default the one flown). At a dock the game keeps the craft of the higher type (station over ship
      over probe), then the heavier: make a station's core type station before others dock to it. Under
      LunaMultiplayer only the craft you fly can be renamed.
      terminate and recover do what the tracking station's Delete and Recover do, for any craft but the one flown
      (name: its exact name or its id; the station is opened on it): terminate removes it from the save and,
      under LunaMultiplayer, from the server; with crew aboard it is refused unless crew_ok=true, and the refusal
      says what happens to them (missing, then back after the respawn time if respawn is on; lost if not).
      Always ask the player before crew_ok. recover brings a craft landed or splashed down on Kerbin home with
      its crew (the one flown: ksp_flight_save recover). Both refuse a craft another player controls.
      list with include_debris=true gives {vessels, destroyed}: destroyed is the last 10 craft destroyed in
      this run of the game (name, id, ut, why where known), a spent stage too.
      Asteroids and comets: action=asteroids lists them (name, guid, kind, size class, tracked, for an
      untracked one fades_in_s/fades_in_days: it then VANISHES from the game, body, orbit; name filters,
      tracked=true/false); action=track (name) tracks one as the tracking station's Track Object button does,
      so it stays in the game (under LunaMultiplayer it is shared with every player); untrack stops it. The
      tracking station's level limits how many are tracked (tracked_limit). Target one with action=target.""",
      # FORK: R4-366 (r4) -- asteroids, track, untrack; tracked
      {"action": enum("list", "target", "switch", "show", "rename", "terminate", "recover", "asteroids", "track", "untrack"), "name": STR, "include_debris": BOOL,
       "tracked": desc(BOOL, "For asteroids: only the tracked (true) or untracked (false) ones."),
       # FORK: R4-426 (r5)
       "port": desc(STR, "target: a docking port of the vessel named (its id or name, from ksp_dock action=ports) to target the port itself, as the game's Set as Target on a port does; the vessel must be within loading range. ksp_plan approach and ksp_dock then use that port."),
       "crew_ok": desc(BOOL, "For terminate: the player agrees that the crew aboard go missing (or are lost when respawn is off)."),
       "anyway": desc(BOOL, "For switch: switch even while a program or hold of yours flies a craft that is coming down (sub-orbital or flying); it is left unflown."),
       "new_name": desc(STR, "For rename: the new name (leave out to keep it)."),
       "type": desc(enum("station", "base", "ship", "lander", "rover", "plane", "probe", "relay", "debris"), "For rename: the craft's type.")},
      ["action"], title="Vessels and targets")
def t_vessels(a):
    action = a["action"]
    if action == "list":
        return text(rpc("vessels", clean(a, "include_debris")))
    if action == "rename":
        return text(rpc("rename_vessel", clean(a, "name", "new_name", "type")))
    # FORK: R4-366 (r4) -- asteroids and comets: the list, track, untrack
    if action == "asteroids":
        return text(rpc("space_objects", clean(a, "name", "tracked")))
    if action in ("track", "untrack"):
        if not a.get("name"):
            raise BridgeError("Give 'name': the asteroid's or comet's name (from action=asteroids).")
        return text(rpc("space_object_track", {"name": a["name"], "track": action == "track"}))
    if not a.get("name"):
        raise BridgeError("Give 'name'.")
    if action == "target":
        return text(rpc("set_target", clean(a, "name", "port")))   # FORK: R4-426 (r5) -- port
    if action == "show":
        return text(note_events(slow_rpc("show_vessel", {"name": a["name"]})))
    # FORK: cs23 -- F65: only "switch" switches;
    # upstream sent every other action here, and under LunaMultiplayer a switch takes the craft's locks
    if action == "switch":
        # FORK: R4-155 (b) (r4) -- anyway: switch while a program flies a craft that is coming down
        return text(note_events(slow_rpc("switch_vessel", clean(a, "name", "anyway"))))
    if action == "terminate":
        return text(note_events(slow_rpc("vessel_terminate", clean(a, "name", "crew_ok"))))
    if action == "recover":
        return text(note_events(slow_rpc("vessel_recover", {"name": a["name"]})))
    raise BridgeError("Unknown action '%s'. It takes: list, target, switch, show, rename, terminate, recover, asteroids, track, untrack." % action)


# FORK: cs42 -- everything in the game, snapshots, what changed
@tool("ksp_universe",
      """Everything in the game, read from any scene; never switches craft. action=list (default): every craft,
      debris and kerbal on EVA (asteroids and flags with kinds=["all"] or ["asteroid","flag"]), one row each with
      the same keys: guid (the key: KSP's own vessel id, in every save with or without LunaMultiplayer, the same as the LMP server's file name, stable across reloads), id (the
      persistent id, as ksp_vessels; may change on reload under LMP), name, kind, body, situation, owner (the
      player flying it, under LMP), parts, crew, altitude_m, speed_ms (orbital), orbit (ap_m, pe_m, inc_deg,
      period_s, next: the next apsis or "reaches the surface in about N s"), or lat/lon when landed; from_you
      (distance_m, bearing such as "ahead, 3° above", closing_ms: negative means closing) for objects on the
      flown craft's world; resources as amount/capacity for stations and bases (resources="amounts" for every
      row); sum, a short hash of parts, crew, orbit and resource amounts: two games' copies of a craft agree when
      their sums match. Filters: kinds (craft, station, base, debris, eva, asteroid, flag, all), body, owner,
      near (a craft) with within_m (default 2500). fields="full" adds orbital elements, the next SOI change,
      biome, crew names, and nodes (each maneuver node: ut, in_s, prograde, normal, radial, total delta-v). format="table" gives a Markdown table for logs and status files.
      action=snapshot keeps the inventory now in the save (label; the last 50 are kept); the bridge takes one by
      itself before and after a forced sync. action=delta: what changed between two snapshots (from, to: ids
      from history, or "last" and "now", the defaults): appeared, removed, docked, undocked, orbit_changed,
      situation_changed, renamed, owner_changed, parts_changed, and moved_only (objects that only moved along
      their orbits, as every object does in a warp or a sync). action=history lists the snapshots.
      source="server" (with action=list): the LunaMultiplayer server's own record instead of this game's copy, the
      final word whatever time this game is at (needs the fork's lmp-cs24 in the game and the server): subspaces
      with their times and players, players, vessels (guid, name, situation, body, control/update lock holders,
      parts, crew, stored orbit, resource totals with locked tanks), kerbals (state from the server's files),
      locks; sections narrows it (e.g. "vessels,kerbals").
      action=parts: one craft's parts (craft: its name or guid) with each part's resources (amount, max, and flow
      "on" or "locked"), from its live parts when it is loaded or its saved snapshot otherwise, never switching;
      part narrows it (an id, or part of a name or title), resource to one or more resources.""",
      {"action": enum("list", "snapshot", "delta", "history", "parts"), "kinds": {"type": "array", "items": STR},
       "craft": STR, "part": STR, "resource": {"type": "array", "items": STR},
       "source": enum("game", "server"), "sections": STR,
       "timeout_s": desc(NUM, "source=server: how long to wait for the server's reply (default 10, at most 60)."),
       "body": STR, "owner": STR, "near": STR, "within_m": NUM, "fields": enum("short", "full"),
       "resources": enum("amounts"), "format": enum("json", "table"), "limit": NUM, "label": STR,
       "from": STR, "to": STR},
      [], title="Everything in the game")
def t_universe(a):
    # FORK: r2 A19 -- the LMP server's record (lmp-cs24)
    if (a.get("source") or "game").lower() == "server":
        return text(rpc("universe_server", clean(a, "sections", "timeout_s"), timeout=min(65, float(a.get("timeout_s") or 10) + 5)))
    return text(rpc("universe", clean(a, "action", "craft", "part", "resource", "kinds", "body", "owner", "near", "within_m", "fields", "resources", "format", "limit", "label", "from", "to")))


# FORK: cs13 -- archive: the career's science collected and left
# FORK: R4-15 (r4) -- status's sub_biome
# FORK: R4-60 (r4) -- part on run/transmit/reset; run fires one copy of each experiment unless all=true
# FORK: R4-197 (r4) -- all=true said as spending the spares (read as "every experiment")
# FORK: R4-182 (r4) -- survey (science by the biome, in the game), survey_stop, collect (names what the box refused)
@tool("ksp_science",
      """Science experiments on the active vessel. action=status lists experiments and stored data with their
      value; run performs every experiment possible in the current situation (or the named one) without
      popups, one copy of each (a second barometer gives the same result again; all=true runs EVERY COPY and so
      uses up spare single-use parts, a second Science Jr. or Goo, at this one place: leave it out to run every experiment once;
      part=<id or name> runs only that part's: ids are part_id in status), and skips one whose needs are not met, saying what is missing (a kerbal in its part, a
      scientist, control of the craft), as the game's own button does; doors a run opens (Science Jr., Goo)
      stay open: the reply names them, close them with ksp_part_action before entry; status shows the same as the
      experiment's state; status's sub_biome, on a named spot (launch pad, runway, a KSC building), is where
      results there are filed in place of the biome; transmit sends stored data home by antenna (all of it by
      the antenna's own Transmit Data; the pay is transmit_value x transmit_bonus, the signal's multiplier); reset
      clears used experiments (both take part= too; a kerbal's own results on EVA are never reset: board first).
      action=restore (flying a SCIENTIST on EVA) makes an inoperable experiment of a craft beside him (a used Goo
      canister or Science Jr.) ready again, as the game's Restore: the nearest one, or the one part=/experiment=
      names; refused with the distance when he is out of the game's reach (about 1-2 m). action=survey runs experiments by themselves as the craft
      comes over each biome (or into a situation) whose result is not aboard and not full in R&D, puts each result
      into a science box (an Experiment Storage Unit; container= picks one) and makes the experiment ready again:
      start it, then warp or wait over the world (keep the warp low enough over narrow biomes that the craft is
      in each for a few frames). experiments=[...] names them (default: every one that can run more than once);
      collect=false leaves each result in its part. Its lines are quiet events; its end (box full, another craft
      flown, the flight left) ends a wait; status has 'survey' (runs, stored, skipped, latest); survey_stop ends it.
      action=collect moves every result aboard into a box as its Collect All does and names the ones the box
      refused (it holds that subject already: the part keeps the copy and refuses every later run until reset;
      reset_refused=true discards those copies). Waits and flight plans can also stop on biome_changed or biome.
      action=archive (any scene, changes nothing) is the career's science archive: what has been collected
      and what is left on every world, with the best next results, for planning where to go. With 'body',
      one world: each situation (landed, splashed, flying low or high, in space low or high, with the heights
      where they change) in one line, what is left and its best next results; detail=true gives each
      situation's experiments and the biomes still worth most, and the list of experiments. 'experiment'
      narrows it to one experiment (its id or part of its title), in full; all_experiments also lists those
      not available yet and why (no researched part, the R&D building's level). Values are as recovered;
      transmitting gives less. action=deployed (any distance, loaded or not; body= one world): Breaking Ground
      deployed science: each Experiment Control Station, whether powered (power units made of needed), its parts,
      and each experiment's science made, sent and stored against its limit (made_pct, sent_pct); deployed parts
      linked to no station, with why (out of the station's 20 m, or the station has that experiment already);
      not_loaded: deployed craft the game has not loaded and no station knows, with why (on a server, the safety bubble).
      Parts are set down with ksp_eva place. action=lab: hand held results to a Mobile Processing Lab of the
      craft for RESEARCH, as the lab button of a result's window does (two docked craft are one craft, so the
      results of a ferry reach a station's lab once docked): experiment and part choose which results, default
      every one aboard. The lab must be operational (its crew aboard, electric charge); a lab takes each subject
      once and holds a limited amount of data: a result no lab takes is refused with the reason and stays where
      it is. Storing a result in the lab's container (collect) is NOT research. After it: ksp_part_action on the
      lab, "Start Research", makes science from the data over time (faster with more and better scientists);
      "Transmit Science" sends what has gathered. status lists each lab under labs: operational, data against
      its limit, science, subjects researched, crew. (Read a lab's own menu lines with its menu open: without it
      the game leaves them stale.)""",
      {"action": enum("status", "run", "transmit", "reset", "restore", "archive", "survey", "survey_stop", "collect", "deployed", "lab"), "experiment": STR, "body": STR,
       "experiments": {"type": "array", "items": STR, "description": "survey: the experiments to run (ids or titles, e.g. [\"gravityScan\"]); default every one aboard that can run more than once."},
       "container": desc(STR, "survey/collect: the science box results go into (part_id or a part name); default an Experiment Storage Unit, else a crewed pod's storage."),
       "collect": desc(BOOL, "survey: put each result into the box and ready the experiment again (default true)."),
       "reset_refused": desc(BOOL, "collect: discard the copies the box refused (it holds their subject), so their parts can run again (default false)."),
       "part": desc(STR, "run/transmit/reset: only this part's experiments (part_id from status, or a part name). restore: the part on the craft beside the kerbal (its name, or part_id from a restore reply)."),
       "all": desc(BOOL, "run: every COPY of each experiment, spares too (default false: every experiment once, spares kept for the next site)."),
       "all_experiments": BOOL, "detail": desc(BOOL, "archive: each situation's experiments and biomes, and the experiment list.")},
      ["action"], title="Science")
def t_science(a):
    action = a["action"]
    if action == "archive":
        return text(rpc("science_archive", clean(a, "body", "experiment", "all_experiments", "detail")))  # FORK: R4-46 (r4) -- detail
    params = clean(a, "experiment", "part", "all")  # FORK: R4-60 (r4)
    # FORK: R4-436 (r5) -- a held result handed to a lab for research
    if action == "lab":
        return text(rpc("science_lab", clean(a, "experiment", "part"), timeout=120))
    # FORK: R4-182 (r4) -- survey, survey_stop, collect
    if action == "survey":
        params = clean(a, "part", "container", "collect")
        if a.get("experiments") or a.get("experiment"):
            params["experiment"] = a.get("experiments") or a.get("experiment")
        return text(rpc("science_survey", params))
    if action == "survey_stop":
        return text(rpc("science_survey_stop"))
    if action == "collect":
        return text(rpc("science_collect", clean(a, "container", "reset_refused")))
    if action == "status":
        return text(rpc("science"))
    # FORK: R4-284 (r4) -- deployed science (Breaking Ground)
    if action == "deployed":
        try:
            return text(rpc("science_deployed", clean(a, "body")))
        except BridgeError as e:
            if "Unknown method" not in str(e):
                raise
            raise BridgeError("This game's bridge is older and has no deployed-science read: update the bridge (R4-284).")
    if action == "run":
        return text(rpc("science_run", params, timeout=40))
    if action == "transmit":
        return text(rpc("science_transmit", params))
    # FORK: R4-219 (r4) -- restore: an EVA scientist's Restore on a craft beside him
    if action == "restore":
        return text(rpc("science_restore", clean(a, "experiment", "part")))
    return text(rpc("science_reset", params))


# FORK: cs17 -- the flight recorder's missions: flight_data; the air's columns, 2026-12-04
@tool("ksp_flight_data",
      """The flight recorder: every mission of the loaded game recorded all through its flight, kept in the
      game's save folder (KSP/saves/<save>/AIBridge/). action=list (default) gives each mission (launch_id,
      ship, outcome, its AI Freeze %: flight time over real time, time warp counting as normal speed, the game
      frozen for the AI not, the player's own pauses left out; its AI Warp: the real minutes in time warp and the
      game minutes they covered; minutes in each state) and the game's totals.
      summary: one mission in full. samples: its rows of data points (one a second: clock, warp, AI Freeze %,
      altitude, speeds, orbit, attitude, stage, fuel, dv, who flies, the AI's state; aoa_deg and sideslip_deg
      as the attitude hold measures them, hold_deg the angle it is set to, rho_kgm3 the air's density, in
      missions recorded since 2026-12-04; hottest_part, hottest_skin_pct, hottest_inside_pct,
      hottest_shielded (1: inside a closed fairing or cargo bay), hottest_exposed_pct (the share of its skin
      in the air flow; low in a heat shield's wake) and hottest_convection_kw, the part heat_pct is read
      from, since 2026-12-10; air_margin_game_m and air_margin_estimate_m, how far behind the centre of mass
      the air pushes by the game's forces and by ksp_build's estimate (negative: ahead, unstable), since
      2026-12-13; nose_off_airflow_deg, the whole angle aoa_deg and sideslip_deg are the parts of, since
      2026-12-13, ...), at most 'rows'
      spread evenly with the event rows kept, 'columns' to pick some, from_ut/to_ut for a stretch.
      events: its events (staging, holds, warp, programs, funds, contracts, the game's errors; in multiplayer a
      funds/science/reputation change the server set is marked "from the server", and none after the mission
      ended; clock jumps at a join are not the flight's), the last
      'last', 'kinds' to pick some. export: writes the mission's files (samples.csv, events.jsonl,
      summary.json, game-log.txt; 'parts' to pick, from_ut/to_ut to cut) into the save's AIBridge/exports/
      folder and gives their paths; with to_dir also copies them there (never overwriting unless
      overwrite=true). settings: every_s, the seconds between rows (1 to 60). 'mission' is a mission from
      the list ("12" the latest try of launch 12, "12-2" its second try after a revert to launch) or "current"
      (the mission flown now, or the latest). AI Freeze % counts from lift-off; the time on the pad is apart.
      Peaks: mark=true (before an abort, a burn, an entry; also a flight plan step {"do": "flight_data", "mark": true})
      gives the highest g and dynamic pressure since the last mark, then starts a new mark from now; action=peak
      reads them without a new mark. g is read every physics frame of the craft flown while off rails (not in a
      rails warp; the first half second after coming off rails is left out), so the peak is the real one, not a
      single reading; mission_max is the whole mission's. The mark also gives each kerbal's g budget peak
      (crew_g; crew_g_worst with margin_pct): the game's own count toward losing consciousness for a PLAIN
      kerbal (grows by g^4 - 900 a second above ~5.5 g, unconscious at 60,000), whether or not the game's
      Kerbal G-limits are on; read it after an abort or an entry. Crossings are "crew g:" events. Changes nothing
      in the game (a mark is an event in the recording).""",
      # FORK: R4-216 (r4) -- peak g and q since a mark
      {"action": enum("list", "summary", "samples", "events", "export", "settings", "peak"),
       "mark": desc(BOOL, "peak: give the peaks since the last mark, then start a new mark from now."),
       "mission": desc(STR, 'A mission from action=list ("12", "12-2"), or "current".'),
       "from_ut": NUM, "to_ut": NUM,
       "columns": {"type": "array", "items": STR, "description": "samples: the columns wanted (all by default)."},
       "rows": desc(NUM, "samples: the most rows (200 by default)."),
       "kinds": {"type": "array", "items": STR, "description": "events: the kinds wanted (all by default)."},
       "last": desc(NUM, "events: the most events, the latest (50 by default)."),
       "parts": {"type": "array", "items": enum("samples", "events", "summary", "game_log"), "description": "export: the files wanted (all by default)."},
       "to_dir": desc(STR, "export: a folder to copy the files into as well (made if missing)."),
       "overwrite": desc(BOOL, "export: replace files already in to_dir."),
       "every_s": desc(NUM, "settings: seconds between rows, 1 to 60.")},
      title="Flight data")
def t_flight_data(a):
    params = clean(a, "action", "from_ut", "to_ut", "columns", "rows", "kinds", "last", "parts", "every_s", "mark")
    if a.get("mission") is not None:
        params["mission"] = str(a["mission"])
    result = rpc("flight_data", params)
    to_dir = a.get("to_dir")
    if a.get("action") != "export" or not to_dir:
        return text(result)
    import shutil
    game = ksp_dir()
    root = os.path.realpath(os.path.join(game, "saves")) if game else None
    target = os.path.abspath(os.path.expanduser(to_dir))
    os.makedirs(target, exist_ok=True)
    copied, skipped = [], []
    for f in result.get("files", []):
        src = os.path.realpath(f.get("path", ""))
        name = os.path.basename(src)
        # only the export's own files, from inside the save folder's AIBridge/exports/, never the bridge's settings
        if not root or not src.startswith(root + os.sep) or (os.sep + "AIBridge" + os.sep + "exports" + os.sep) not in src or name == "bridge.json":
            skipped.append(name + " (not an export file)")
            continue
        dest = os.path.join(target, name)
        if os.path.exists(dest) and not a.get("overwrite"):
            skipped.append(name + " (already in to_dir; overwrite=true replaces it)")
            continue
        shutil.copyfile(src, dest)
        copied.append(dest)
    result["copied_to"] = target
    result["copied"] = copied
    if skipped:
        result["not_copied"] = skipped
    return text(result)


# FORK: cs15 -- the AI's own pause and slow motion, refused while Realtime AI is on
@tool("ksp_time",
      """Pause the game or slow it down (slow motion), in flight, or put it back. pause=true holds the
      flight until you call pause=false (or the player presses Esc); commands that wait for game time do
      not progress meanwhile. speed below 1 is slow motion (0.1 to 1; 1 is normal speed): it lasts until
      speed=1, a time warp, or the flight's end, and comes back after a pause. To speed time up use
      ksp_warp. Refused while the player's Realtime AI switch is on (the game then runs in real time while
      you think; time warp is still allowed); going on (pause=false, speed=1) is always allowed. With
      Realtime AI off (AI Freeze) the game already pauses by itself while you think between commands,
      while one of your holds or programs flies the ship, or the craft coasts toward the air or the ground within
      60 s: no need to pause for that. With neither, says
      how it is: paused and by whom, the speed, the switch.
      Time while you think: either way, fly so that it needs pausing as little as possible. Plan on the
      pad and before each manoeuvre, where nothing is pausing; hand sequences to ksp_flight_plan, which is
      never paused for you, so while it flies you can read data and plan the next step; keep your thinking
      short while one of your holds or programs flies the ship. This tool and ksp_auto_pause (the freeze's
      rate, a longer response time, the cap) are for the moments that need them, not routine use. Each
      flight's AI Freeze % (ksp_flight_data) measures this: the higher, the better.""",
      {"pause": BOOL, "speed": desc(NUM, "0.1 to 1: below 1 slow motion, 1 normal speed.")},
      title="Pause and slow motion")
def t_time(a):
    return text(rpc("time_control", clean(a, "pause", "speed")))


# FORK: cs15 -- auto_pause: the AI's say over AI Freeze for its flight
@tool("ksp_auto_pause",
      """How the game waits for you while you think, for this flight (AI Freeze). With the player's
      Realtime AI switch off: when your last command ends and no new one starts within response_s
      (1.5 s by default), while one of your holds or programs flies the ship, or the craft coasts toward the air
      or the ground within 60 s (r4; offline only: a multiplayer server is never held; each hold is a flight event of
      kind realtime_ai in ksp_events, and a line in the save's realtime_ai.log) (not during a flight plan
      or time warp, on the pad, or after the player takes the controls), the game is held at rate until
      your next command begins, at most cap_s (the game's, a minute by default). rate 0 (the default) is
      a full pause; 0.1 to 1 is slow motion instead (1: normal speed, no hold). response_s is 0.5 to 15
      s; cap_s 10 to 300 s. on=false: no hold at all this flight. The rules themselves (no hold on the
      pad, in warp, during a plan, or with nothing of yours flying) are not yours to change. Everything goes back to the defaults when the flight ends (leaving flight, a revert,
      a quickload). With Realtime AI on the game is never held: turning it on is refused (on=false is
      allowed). With nothing given, says how it is set.""",
      {"on": BOOL, "rate": desc(NUM, "0: a full pause while you think (default); 0.1 to 1: slow motion instead."),
       "response_s": desc(NUM, "0.5 to 15: seconds after your last command before the rate begins (default 1.5)."),
       "cap_s": desc(NUM, "10 to 300: the longest the game is held while you think, this flight (the game's by default, 60).")},
      title="Auto pause")
def t_auto_pause(a):
    return text(rpc("auto_pause", clean(a, "on", "rate", "response_s", "cap_s")))


# FORK: cs67 (r4) R2 -- copy_from_server: a LunaMultiplayer server's stored craft, found here by name or id in the folders
# that KSP_SIM_SERVER_VESSELS names (each a server's Universe/Vessels folder, or a copy of it; several separated by the
# system's path separator or "|") and sent to the game as text, with the server's kerbal files for its crew (the Kerbals
# folder beside it). The game cannot read a server's folders itself.
SIM_VESSELS_ENV = "KSP_SIM_SERVER_VESSELS"
STOCK_BODIES = ["Sun", "Kerbin", "Mun", "Minmus", "Moho", "Eve", "Duna", "Ike", "Jool", "Laythe", "Vall", "Bop", "Tylo",
                "Gilly", "Pol", "Dres", "Eeloo"]


def sim_vessel_dirs():
    out = []
    for part in (os.environ.get(SIM_VESSELS_ENV) or "").replace("|", os.pathsep).split(os.pathsep):
        part = os.path.expanduser(part.strip())
        if part and part not in out:
            out.append(part)
    return out


def sim_vessel_head(path):
    """A stored craft's own values (name, type, sit, pid, persistentId, lastUT) and its orbit's body index, read from its file."""
    info, stack, last = {}, [], ""
    try:
        with open(path, "r", encoding="utf-8-sig", errors="replace") as f:
            for line in f:
                s = line.strip()
                if s.endswith("{") and s != "{":
                    stack.append(s[:-1].strip())
                    continue
                if s == "{":
                    stack.append(last)
                    continue
                if s == "}":
                    if stack:
                        stack.pop()
                    continue
                if "=" in s:
                    k, v = [x.strip() for x in s.split("=", 1)]
                    if not stack and k in ("pid", "persistentId", "name", "type", "sit", "lastUT") and k not in info:
                        info[k] = v
                    elif stack == ["ORBIT"] and k == "REF":
                        info["ref"] = v
                elif s:
                    last = s
    except OSError:
        return None
    return info


def sim_server_vessels():
    found = []
    for d in sim_vessel_dirs():
        if not os.path.isdir(d):
            continue
        for fn in sorted(os.listdir(d)):
            if not fn.lower().endswith(".txt"):
                continue
            path = os.path.join(d, fn)
            info = sim_vessel_head(path)
            if not info or "name" not in info:
                continue
            info.update({"id": fn[:-4], "file": path, "folder": d})
            try:
                info["stored"] = time.strftime("%Y-%m-%d %H:%M:%S", time.localtime(os.path.getmtime(path)))
            except OSError:
                pass
            found.append(info)
    return found


def sim_vessel_line(x):
    ref = x.get("ref") or ""
    body = STOCK_BODIES[int(ref)] if ref.isdigit() and int(ref) < len(STOCK_BODIES) else ("body " + ref if ref else "?")
    return "%s: %s (%s, %s, %s; stored %s)" % (x.get("id"), x.get("name"), x.get("type", "?"), (x.get("sit") or "?").lower(), body, x.get("stored", "?"))


def sim_find_vessel(want):
    dirs = sim_vessel_dirs()
    if not dirs:
        raise BridgeError("server_vessel needs the environment variable %s in this MCP server's settings: the folder where a "
                          "LunaMultiplayer server keeps its stored craft (its Universe/Vessels folder, or a copy of it), or several "
                          "separated by %r. Without it, give vessel_node (a stored craft's text) or file (a path the game can read)."
                          % (SIM_VESSELS_ENV, os.pathsep))
    found = sim_server_vessels()
    if not found:
        raise BridgeError("No stored craft in the folders %s names (%s)." % (SIM_VESSELS_ENV, ", ".join(dirs)))
    w = want.strip().lower()
    hits = [x for x in found if w in (x["id"].lower(), (x.get("pid") or "").lower(), x.get("persistentId") or "")
            or w.replace("-", "") == (x.get("pid") or "").lower()]
    if not hits:
        hits = [x for x in found if x.get("name", "").lower() == w]
    if not hits:
        hits = [x for x in found if w in x.get("name", "").lower()]
    if not hits:
        raise BridgeError("No stored craft named or numbered '%s' (server_vessel=list lists them)." % want)
    # FORK: R4-179 (r4) test note -- one craft stored in several server folders: the newest copy, said; several craft: each with its folder
    if len(hits) > 1 and len(set(x["id"] for x in hits)) == 1:
        newest = max(hits, key=lambda x: os.path.getmtime(x["file"]) if os.path.exists(x["file"]) else 0)
        newest = dict(newest)
        newest["note"] = "the same craft is stored in %d folders; the newest copy is used (%s)" % (len(hits), newest.get("folder"))
        return newest
    if len(hits) > 1:
        raise BridgeError("%d stored craft match '%s': give the id of one. %s" % (len(hits), want, "; ".join(sim_vessel_line(x) + " in " + str(x.get("folder")) for x in hits[:20])))
    return hits[0]


def sim_copy_params(a, params):
    """server_vessel: the stored craft's text and its crew's kerbal files put into the call; list: the stored craft, no call."""
    want = str(a["server_vessel"])
    if want.strip().lower() in ("list", "?", "*"):
        if not sim_vessel_dirs():
            sim_find_vessel(want)  # (raises with how to set the folders)
        found = sim_server_vessels()
        return {"server_vessels": [sim_vessel_line(x) for x in found], "count": len(found), "folders": sim_vessel_dirs(),
                "note": "Copy one with server_vessel=<its id, or a name that only it has>. Bodies by the stock order of their numbers."}
    hit = sim_find_vessel(want)
    with open(hit["file"], "r", encoding="utf-8-sig", errors="replace") as f:
        params["vessel_node"] = f.read()
    kerbals, names = [], []
    for line in params["vessel_node"].splitlines():
        s = line.strip()
        if s.startswith("crew") and "=" in s and s.split("=", 1)[0].strip() == "crew":
            n = s.split("=", 1)[1].strip()
            if n and n not in names:
                names.append(n)
    kdir = os.path.join(os.path.dirname(os.path.normpath(hit["folder"])), "Kerbals")
    for n in names:
        kp = os.path.join(kdir, n + ".txt")
        if os.path.isfile(kp):
            with open(kp, "r", encoding="utf-8-sig", errors="replace") as f:
                kerbals.append(f.read())
    if kerbals:
        params["kerbal_nodes"] = kerbals
    params["source"] = "the server's stored craft " + hit["id"] + (" (" + hit["note"] + ")" if hit.get("note") else "")
    return hit


# FORK: cs67 (r4) -- ksp_sim: Simulation mode (the switch, place, time), for tests in a game of your own, offline (R1.1: settle waits until stopped, exact clock jump, stages_warning; R2.1: pitch, placed craft stand up)
# FORK: cs67 (r4) R2 -- place near another craft, vessel= (another craft than the one flown); stages, resources, state, cheats, spawn, copy_from_server
@tool("ksp_sim",
      """Simulation mode, for tests in a game of your own (offline): put the craft in the state a test needs in
      a second, instead of flying it there. Allowed only in a game not connected to a LunaMultiplayer server
      (refused while connected; it goes off by itself at a join), in a sandbox or science game, or a career
      save whose folder name begins with "sim-". It is off at each game start, at the main menu and when
      another game is loaded (a quickload of the same game keeps it on). While it is on, the panel's title
      shows SIMULATION, ksp_status and the other
      replies carry "simulation": true, and each flight it touches is marked simulated in the flight record
      (ksp_flight_data). Never use it on a server flight: it is for rehearsals and reproductions.
      Actions (each below): status, on, off; place (orbit, landed, flight, near another craft;
      vessel= for another craft); time; stages (drop stages, light engines); resources; cheats;
      state (one read-back); spawn (a VAB/SPH craft as a new craft); copy_from_server.
      action=status (default): on or off, whether it is allowed here and why not, whether you may switch it
      on. action=on: only where this copy of the game allows it (GameData/AIBridge/PluginData/simulation.txt
      with the line simulation_allowed = true); otherwise ask the player to switch Simulation on in the AI
      Bridge panel. action=off: always allowed.
      action=place: the craft you fly, in flight. Not while an autopilot program or a flight plan runs; your
      holds are let go and the throttle cut first. where=orbit: body (default: the one you are at), then
      apoapsis_km and periapsis_km (above sea level; altitude_km for a circle), or sma_km and ecc;
      inclination, lan, argpe in degrees (default 0); where on it: at=periapsis (default) or apoapsis, or
      true_anomaly in degrees. Or like=<craft>: the same orbit as that craft, ahead_m metres ahead of it
      along the orbit (negative: behind; default -1000), or at / true_anomaly. The reply reads the orbit back
      and says how far it is off what you asked (off_by). where=landed: body, lat, lon, heading (the way
      the craft faces; default 0, north), pitch (default 90). It is set upright over the spot (height_m: its centre of mass
      above the ground; by default just over the craft's own size) and lowered gently onto it at a tenth
      of gravity or less, as the game's own Set Position does; not on water. Its legs and gear are lowered
      first (gear=false leaves them as they are; "gear" in the reply). The reply gives the ground's
      slope there. A spot nearer a craft on the ground (lander, kerbal, flag, deployed part) than the two
      craft's reach from their centres and 1 m more is refused, naming it and the distance needed: a craft
      lowered onto or against another can fall over (allow_near="<name or id>" or "all" places it anyway). Then the craft is watched by the program "simulation settle" (it flies nothing):
      settle_s (default 30; 0 for none) game seconds after touchdown, and once the craft has stopped
      (under 0.1 m/s; at most 60 s more, else it says STILL MOVING), it ends with a settle report as a
      flight event: the tilt from vertical at the end and at most, the ground's slope under the craft and
      at the spot aimed for, the horizontal speed, on the ground or not, upright (tilt 30 deg or less) or
      fallen over, parts destroyed. A craft whose root part is destroyed (it broke apart, at a forced
      spot) ends the program FAILED "BROKE APART", saying where its parts are now: spawn it anew.
      Wait for it with ksp_wait until {"program_done": true}. where=flight: body, lat, lon, height_m (above the
      ground, or the sea) or altitude_m (above sea level), speed (horizontal speed over the ground, m/s,
      default 0), heading (its direction, and the way the craft faces; default 0) and vertical_speed (m/s,
      + up, default 0): the top of a hop, the start of a landing at 13 km, an entry at 70 km and 3,000 m/s.
      Speed and heading are over the ground, which turns with the body (at any height: where=flight works
      high above the air too): for an orbital speed take the ground's eastward speed away first (Kerbin
      175 m/s at sea level; Eve 13,683 km up 1,122 m/s), and read the reply's now.orbit back.
      The craft is set upright (nose up; pitch to change it); the game runs on at once and it falls from there, so have your
      next command ready (ksp_land, ksp_attitude). Every placement reply has stages_warning when the craft
      still has engines in stages not fired yet: a program that stages (ksp_land, the auto stager) fires
      them, launch boosters included; place a craft whose launch stages are spent.
      where=near (or just near=<craft>): beside another craft, for docking and grapple tests. In space:
      distance_m (default 200) and direction: ahead, behind (default), above, below, left or right, in
      that craft's orbit frame (ahead along its path, above away from the body, left its orbit's
      normal), or frame=craft (its own: forward the way its control point faces, top, left; it must be
      within about 2 km); or offset_m=[ahead, above, left] in metres instead. rel_speed (m/s, default
      0) and rel_direction: toward (default), away, or one of the six directions. Velocities are in
      that craft's turning orbit frame, so rel_speed 0 keeps the distance (a craft ahead on the same
      orbit stays ahead). The other craft becomes the target. The reply reads back distance_m, the
      offset, closing_mps, relative_velocity_mps (in that frame) and relative_speed_navball_mps (the
      plain difference, as the navball's target mode shows it). Beside a craft on the ground: landed,
      distance_m (default 50) to the north, east (default), south or west of it (or bearing in
      degrees), lowered and watched as where=landed; nearer than the two craft's reach and 1 m is
      refused as there, unless allow_near names that craft. vessel=<craft>: place another craft than the
      one you fly, where=orbit or near only (landed and in flight move the craft you fly: switch to
      it first); a craft on the ground cannot be moved this way. Any placement of the craft you fly also
      takes drop_stages_to and activate_engines (as action=stages, the drop before the move, the engines
      after it).
      action=stages: the craft you fly. With nothing else, lists its stages (what fires in each, what
      each drops, fired or not) and its engines. drop_stages_to=<n>: the craft as it is once stage n
      has fired, with nothing fired: the parts the decouplers and launch clamps of stage n and above
      would drop are taken off (no push, no new craft, no explosion; the flight log does not call them
      destroyed), and the next stage to fire is n-1. Refused when kerbals sit in parts it would drop.
      Parachutes or fairings in those stages are not set off (the reply lists them). The reply gives
      the parts removed, the mass before and after, the stage now and the engines.
      activate_engines=true lights the engines of the stages that have fired (stage now and above) at
      throttle 0, so a placed lander can hop or land at once; set the throttle yourself after. Solid
      motors are never lit (once lit they burn to the end whatever the throttle): drop or empty them.
      action=resources: fill, empty or set a resource in the craft you fly (or vessel=<craft> within
      about 2 km): resource=<name> (LiquidFuel, Oxidizer, MonoPropellant, ElectricCharge ...; none or
      "all": every resource there), and amount: units (the total over the tanks chosen, spread as their
      sizes are), a percentage ("50%"), full or empty; or preset: full, empty or as_flown (back to what
      the tanks held before Simulation first changed them). part=<id or title> for one part's tanks,
      stage=<n> for one stage's: the parts a craft drops when stage k fires count with stage k+1 (the
      stage whose burn they serve), the parts it never drops with its lowest stage that has an engine.
      Tanks whose flow the player locked are left as they are unless include_locked=true. The reply
      gives each resource before and after, the mass before and after, and the game's delta-v by stage,
      worked out again. With neither amount nor preset it only reads the tanks.
      action=state: one read-back of a set-up before a run, for the craft you fly or vessel=<craft>:
      the game time, the craft's situation, position and surface velocity, its orbit, mass, stage now
      and next, each stage's parts, mass, resources and delta-v, the engines (stage, lit, thrust
      limiter), the throttle and SAS, and the cheats in force.
      action=cheats: the game's own test switches, only while Simulation is on: infinite_propellant,
      infinite_electricity, no_crash_damage, ignore_max_temperature, unbreakable_joints, each true or
      false (all=false: every one off); with none given, says which are on. Every one goes off when
      Simulation does (by you or the player, at a join, the main menu or another game). While any is
      on, the panel lists them under the switch, and status, state and every reply carry them
      ("simulation_cheats"). A test with a cheat on proves less: say which were on in its report.
      action=spawn: a craft saved in the VAB or SPH (craft=<name>, as ksp_craft list gives it) added as
      a NEW craft; the craft you fly stays as it is unless switch=true. where=orbit (the default; the
      orbit arguments of place) or near (near=<craft> and place's near arguments: a second craft for a
      docking test); where=landed or flight (place's arguments) parks it in a high orbit, makes it the
      craft you fly and places it as place does (the game's Set Position moves only the craft flown),
      and near a craft on the ground does the same beside it. crew as ksp_launch takes it: crew=[names],
      crew_count, or uncrewed=true (no crew named: empty seats if a probe core flies it, else refused).
      name=<new name> (default the craft's). drop_stages_to=<n> leaves out the parts that stage n and
      above would drop (the new craft starts at stage n); activate_engines=true lights the engines of
      its fired stages once it is flown (needs switch=true or landed/flight). Flying a new craft more
      than about 2 km away saves the game and loads the flight on it (as ksp_vessels switch does): it
      is refused when the game will not save now (in the air, under thrust). The reply names the new
      craft and its id, its orbit (and where it is from the other craft for near), and the crew.
      action=copy_from_server: a craft from a LunaMultiplayer server's store copied into this game as it
      is there (parts, fuel and other resources, crew seats, orbit or landing spot), to replay a server
      situation offline. server_vessel=<name or id> finds it among the stored craft in the folders the
      environment variable KSP_SIM_SERVER_VESSELS names (in this MCP server's settings: a server's
      Universe/Vessels folder or a copy of it, several separated by the system's path separator); the
      server's Kerbals folder beside it gives the crew's traits and levels. server_vessel=list lists
      them (id, name, type, situation, body, when stored). Or give vessel_node (the stored craft's
      text) or file (a path the game itself can read). The copy gets new ids, so it clashes with
      nothing here and can be copied twice; name=<new name> renames it. Its crew are made available
      here first: a kerbal missing here is made (from the server's file when found), one lost here is
      brought back, one aboard another craft here is replaced in the seat by a stand-in of the same
      trait and level (crew_notes says which). Refused when a loaded craft stands where the copy
      appears (move it first) or the game lacks a part. Its orbit is the stored one, but where it is on
      it follows this game's clock: ksp_sim action=time ut=<stored_at_ut> puts it, and the planets and
      moons, where they stood when the server stored it. switch=true flies it. The copy never goes
      back to the server: Simulation is offline only.
      action=time: the game's clock set at once to ut=<game time>, or moved by seconds=<+N forward, -N
      back>; in flight, at the Space Center or in the tracking station. The planets and moons move to
      where they are then; craft in orbit move along their orbits, landed ones stay where they stand. In
      flight the craft must be able to go on rails (landed, splashed or in space; not in the air or under
      thrust). Going back past the moment a craft entered its sphere of influence leaves it on its present
      path, run backwards. Not while a program or flight plan runs. The jump itself is exact (jumped_s;
      seconds counts from the moment of the jump); the game runs on a second or two around it while the
      craft go on and off rails (ran_on_s).
      Every placement and clock change is a flight event ("simulation: placed ..."). Checkpoints: quicksave
      and quickload as usual (ksp_flight_save).""",
      {"action": enum("status", "on", "off", "place", "time", "stages", "resources", "cheats", "state", "spawn", "copy_from_server"),
       "where": desc(enum("orbit", "landed", "flight", "near"), "place: in an orbit, landed at a spot, in flight over a spot, or near another craft."),
       "vessel": desc(STR, "place (orbit, near), resources, state: another craft than the one flown, by name or id."),
       "body": desc(STR, "place: the body (default: the one the craft is at)."),
       "apoapsis_km": desc(NUM, "place orbit: apoapsis above sea level, km."),
       "periapsis_km": desc(NUM, "place orbit: periapsis above sea level, km."),
       "altitude_km": desc(NUM, "place orbit: a circular orbit this high, km."),
       "sma_km": desc(NUM, "place orbit: semi-major axis, km (with ecc)."),
       "ecc": desc(NUM, "place orbit: eccentricity, 0 to below 1 (with sma_km)."),
       "inclination": desc(NUM, "place orbit: degrees, 0 to 180 (default 0)."),
       "lan": desc(NUM, "place orbit: longitude of the ascending node, degrees (default 0)."),
       "argpe": desc(NUM, "place orbit: argument of periapsis, degrees (default 0)."),
       "at": desc(enum("periapsis", "apoapsis"), "place orbit: where on the orbit the craft is put (default periapsis)."),
       "true_anomaly": desc(NUM, "place orbit: where on the orbit, degrees from periapsis (instead of at)."),
       "like": desc(STR, "place orbit: another craft's name or id: the same orbit as it."),
       "ahead_m": desc(NUM, "place orbit with like: metres ahead of that craft along the orbit (negative: behind; default -1000)."),
       "lat": desc(NUM, "place landed / flight: latitude, degrees."),
       "lon": desc(NUM, "place landed / flight: longitude, degrees."),
       "heading": desc(NUM, "place landed: the way the craft faces; flight: its direction of travel (and facing). Degrees, default 0 (north)."),
       "pitch": desc(NUM, "place landed / flight: the nose of the part you control from, degrees above the horizon (default 90: straight up, as a rocket or lander stands; 0: level, a plane on its wheels or in level flight). The reply gives the nose's pitch measured after the placement."),
       "height_m": desc(NUM, "place landed: the centre of mass above the ground to lower it from (default: just over the craft's size); flight: above the ground, or the sea."),
       "altitude_m": desc(NUM, "place flight: above sea level (instead of height_m)."),
       "speed": desc(NUM, "place flight: horizontal speed over the ground, m/s (default 0); the ground turns with the body, so an orbital speed less its eastward speed."),
       "vertical_speed": desc(NUM, "place flight: m/s, + up, - down (default 0)."),
       "settle_s": desc(NUM, "place landed: game seconds after touchdown before the settle report, which then also waits until the craft has stopped (default 30; 0: no report)."),
       "allow_near": desc(STR, "place/spawn landed or near a craft on the ground: craft on the ground (names or ids, comma-separated, or \"all\") the craft may be set down beside although the two would touch; otherwise such a spot is refused."),
       "near": desc(STR, "place near: the craft to put this one beside (name or id)."),
       "distance_m": desc(NUM, "place near: metres from that craft (default 200 in space, 50 on the ground)."),
       "direction": desc(STR, "place near: ahead, behind (default), above, below, left, right; beside a craft on the ground: north, east (default), south, west."),
       "bearing": desc(NUM, "place near a craft on the ground: compass degrees from it (instead of direction)."),
       "offset_m": {"type": "array", "items": NUM, "description": "place near: [ahead, above, left] metres from that craft (frame=craft: [forward, top, left]), instead of distance_m and direction."},
       "frame": desc(enum("orbit", "craft"), "place near: the other craft's orbit frame (default) or its own axes."),
       "rel_speed": desc(NUM, "place near: m/s relative to that craft (default 0: keeps the distance)."),
       "rel_direction": desc(STR, "place near: toward (default), away, ahead, behind, above, below, left or right."),
       "drop_stages_to": desc(NUM, "stages, place: the stage the craft is taken to, as once it has fired (the parts dropped before it taken off, nothing fired)."),
       "activate_engines": desc(BOOL, "stages, place: light the engines of the stages that have fired, at throttle 0 (not solid motors). A placement without it that leaves no engine lit says so in engines_not_lit, with the stage that holds the next engines and both ways to light them."),
       # FORK: R4-209 (r4)
       "gear": desc(BOOL, "place landed (and near a landed craft): lower the legs and gear before the craft is set down (default true; false leaves them as they are)."),
       "resource": {"type": "array", "items": STR, "description": "resources: the resource or resources to set (none or \"all\": every one there)."},
       "amount": desc(STR, "resources: units (a number, the total over the tanks), a percentage such as \"50%\", \"full\" or \"empty\"."),
       "preset": desc(enum("full", "empty", "as_flown"), "resources: instead of amount; as_flown: back to what the tanks held before Simulation first changed them."),
       "part": desc(STR, "resources: one part's tanks (its id or title, as ksp_vessel_parts gives them)."),
       "stage": desc(NUM, "resources: one stage's tanks (the parts dropped when stage k fires count with stage k+1)."),
       "include_locked": desc(BOOL, "resources: also tanks whose flow the player locked."),
       "infinite_propellant": desc(BOOL, "cheats: engines and RCS use no propellant."),
       "infinite_electricity": desc(BOOL, "cheats: no electric charge used."),
       "no_crash_damage": desc(BOOL, "cheats: impacts break nothing."),
       "ignore_max_temperature": desc(BOOL, "cheats: no part overheats."),
       "unbreakable_joints": desc(BOOL, "cheats: no joint between parts breaks."),
       "all": desc(BOOL, "cheats: false switches every one off (true: every one on)."),
       "craft": desc(STR, "spawn: a craft saved in the VAB or SPH, by name."),
       "crew": {"type": "array", "items": STR, "description": "spawn: kerbals to put aboard; [] for empty seats."},
       "crew_count": desc(NUM, "spawn: so many free kerbals aboard instead of names."),
       "uncrewed": desc(BOOL, "spawn: empty seats."),
       "name": desc(STR, "spawn, copy_from_server: the new craft's name (default: the craft file's, the server's)."),
       "switch": desc(BOOL, "spawn, copy_from_server: fly the new craft (spawn where=landed and flight always do)."),
       "server_vessel": desc(STR, "copy_from_server: a server's stored craft by name or id, found in the folders KSP_SIM_SERVER_VESSELS names; \"list\" lists them."),
       "vessel_node": desc(STR, "copy_from_server: a stored craft's VESSEL node as text (instead of server_vessel)."),
       "file": desc(STR, "copy_from_server: the path of a stored craft's file that the game can read (instead of server_vessel)."),
       "ut": desc(NUM, "time: the game time to set."),
       "seconds": desc(NUM, "time: seconds to move the clock, + forward, - back.")},
      title="Simulation: place, spawn, copy, stage, fuel and read back craft; cheats; set the clock")
def t_sim(a):
    params = clean(a, "action", "where", "body", "apoapsis_km", "periapsis_km", "altitude_km", "sma_km", "ecc", "inclination",
                   "lan", "argpe", "at", "true_anomaly", "like", "ahead_m", "lat", "lon", "heading", "pitch", "height_m", "altitude_m",
                   "speed", "vertical_speed", "settle_s", "allow_near", "ut", "seconds",
                   "vessel", "near", "distance_m", "direction", "bearing", "offset_m", "frame", "rel_speed", "rel_direction",
                   "drop_stages_to", "activate_engines", "gear", "resource", "amount", "preset", "part", "stage", "include_locked",
                   "infinite_propellant", "infinite_electricity", "no_crash_damage", "ignore_max_temperature", "unbreakable_joints", "all",
                   "craft", "crew", "name", "switch", "vessel_node", "file")
    if a.get("action") == "spawn":
        # (as ksp_launch: a count, or empty seats for uncrewed or crew=[])
        if a.get("crew_count") and not params.get("crew"):
            params["crew"] = int(a["crew_count"])
        if a.get("uncrewed") or params.get("crew") == []:
            params["crew"] = "none"
        # (flying the new craft may load the flight on it: a scene change)
        if params.get("switch") or params.get("where") in ("landed", "flight") or params.get("near"):
            return text(note_events(slow_rpc("sim", params)))
    if a.get("action") == "copy_from_server":
        hit = sim_copy_params(a, params) if a.get("server_vessel") and not params.get("vessel_node") and not params.get("file") else None
        if hit is not None and "server_vessels" in hit:
            return text(hit)
        result = note_events(slow_rpc("sim", params) if params.get("switch") else rpc("sim", params, timeout=60))
        if hit is not None and isinstance(result, dict):
            result["server_file"] = {"id": hit["id"], "name": hit.get("name"), "folder": hit["folder"], "stored": hit.get("stored"),
                                     "kerbal_files": len(params.get("kerbal_nodes") or [])}
        return text(result)
    return text(note_events(rpc("sim", params, timeout=60)))

# FORK: cs02
# FORK: R4-145 (r4) -- objectives told once held 2 s; which of their events end a wait or a warp
@tool("ksp_contracts",
      """Career contracts. action=list shows the active contracts in full: what each pays (advance, on
      completion, on failure), its deadline, and every objective with its state and, where the game holds one,
      the exact target (the body, the part to test, the orbit, a waypoint's coordinates); altitude and speed
      windows are in the objectives' titles. The offers come one line each (id, title, pay, when the offer
      ends): id=<that id> gives one in full, detail=true all of them. accept takes an offered contract (Mission Control's limit
      on active contracts applies); decline turns one down; cancel ends an active one and costs its failure
      penalties (confirm=true). Accept a contract only when the mission in hand will complete it, and say which
      and why with ksp_chat reply; decline or cancel only when the player asks. ksp_events reports each
      objective as "now met" or "no longer met" once the change has held 2 s, and one objective at most once
      in 30 s: some hold only while a condition lasts (a part test's altitude and speed windows; a satellite's
      "maintain stability", which any craft flown meets after ten steady seconds and loses at each warp or
      burn), and the moment all of them are met at once is the moment to act (stage the part). An objective's
      first "now met" and a "failed" end a ksp_wait or a warp; its "no longer met" and its later changes
      (marked "again") are listed but end neither. A completed contract pays at once. In a career, list them before planning a mission: their
      objectives say what to fly and where, and the game marks each one done as it happens.""",
      {"action": enum("list", "accept", "decline", "cancel"),
       "id": desc(STR, "The contract: its id from list, or a unique part of its title. With list: that one contract in full."),
       "finished": desc(BOOL, "list: also the contracts already finished."),
       "detail": desc(BOOL, "list: the offers in full too (objectives, targets), not one line each."),
       "confirm": desc(BOOL, "cancel: must be true, after the player has agreed.")},
      ["action"], title="Contracts")
def t_contracts(a):
    action = a["action"]
    if action == "list":
        return text(rpc("contracts", clean(a, "id", "finished", "detail")))  # FORK: R4-46 (r4) -- detail
    if action == "cancel":
        params = clean(a, "id", "confirm")
        if AUTOMATED:
            params["confirm"] = True  # FORK: cs52 -- the penalty is reported in the reply (funds_before, reputation_before)
        return text(rpc("contract_cancel", params))
    return text(rpc("contract_" + action, clean(a, "id")))


# FORK: cs03
@tool("ksp_research",
      """Career and science research. action=list shows the save's science, the nodes researched, the nodes
      that can be researched next (each with its science cost, whether it can be researched now and why
      not, and the parts it gives with their entry costs), and the researched parts not yet bought; with id,
      one node in full (its parents and children); with part, the node that gives that part (a part that
      ksp_parts marks locked); all=true lists every node. research spends science on a node, as the R&D
      building does; buy spends funds on a researched part (in games where parts are not bought with their
      research). Both work at the space centre or in the VAB/SPH. Research or buy only what the mission in
      hand needs, and say what and why with ksp_chat reply first; anything else is the player's choice.""",
      {"action": enum("list", "research", "buy"),
       "id": desc(STR, "A node: its id from list (e.g. basicRocketry), or a unique part of its title."),
       "part": desc(STR, "A part, as ksp_parts names it. list: the node that gives it; buy: the part to buy."),
       "all": desc(BOOL, "list: every node in short.")},
      ["action"], title="Research")
def t_research(a):
    action = a["action"]
    if action == "list":
        return text(rpc("research", clean(a, "id", "part", "all")))
    if action == "research":
        return text(rpc("research_unlock", clean(a, "id")))
    return text(rpc("research_buy", clean(a, "part")))


# FORK: cs09
@tool("ksp_crew",
      """The crew. action=list shows every kerbal on the roster: role, level (0 to 5) and experience with the
      experience the next level needs, what the flight they are on adds when they are recovered at home,
      courage, stupidity, status (available, assigned) and the vessel they are on; how many of each role are
      free; the applicants; how many kerbals are active against the Astronaut Complex's limit, the next
      hire's cost and whether one can be hired now (why_not says why not). lost: each dead or missing
      kerbal in short, a missing one with back_at_ut, back_in_s and back_at_utc (the real time while no one
      warps); crew_respawn: the rule in force (an LMP server's own, else the game's difficulty); a lost
      kerbal cannot fly until it is back. all=true gives the lost ones in full among the crew. In flight a
      kerbal aboard has g_budget: the count toward losing consciousness from g (see ksp_flight_data mark). Roles: a pilot's level gives the SAS modes (0 stability assist only, 1 prograde and
      retrograde, 2 normal and radial, 3 and up target and manoeuvre) and more g-tolerance; an engineer
      repairs wheels, parachutes and failed parts and makes drills and converters work better by level; a
      scientist resets experiments and adds 5% science per level. Experience comes from flights to new
      places, counted when the kerbal is recovered. Check the crew before planning a crewed mission: who is
      free for the seats, and whether the mission needs a role. hire takes an applicant by name, or the best
      of a role, at the space centre; in a career it costs funds. hire with new=true makes a new recruit (role,
      default pilot; name optional) and hires it: the way to hire under LMP, whose games have no applicants;
      LMP sends the new kerbal to the server and every game gets it. Hire only when the player asks or agrees:
      say who, why and the cost with ksp_chat reply first. Hires and promotions are reported in ksp_events.
      action=check (multiplayer, changes nothing): every kerbal's status in this game beside the LMP server's
      record of it, with the ones that differ listed first (a kerbal Missing or Assigned here but not on the
      server, one only in this game or only on the server). Run it after a join, a recovery or a lost craft.
      action=seats (in flight): the seats of the craft being flown, part by part: id, seats, free, who sits
      there, hatch (a kerbal can use it from outside) and transfer_allowed. action=transfer (in flight): move
      a kerbal (kerbal) to another part (to: its id from seats, or its name) INSIDE the craft, as the game's
      Transfer Crew button does; two docked craft are one craft, so this is how a crew goes from a ferry into
      a station's lab or cabin with no EVA. Refused with the reason when the part is full, has no seats, or
      the game does not allow transfer through it. Read seats after it. Contracts and milestones that want a
      crew transfer see it as the game's own.""",
      {"action": enum("list", "hire", "check", "seats", "transfer"),
       "kerbal": desc(STR, "transfer: the kerbal to move: the name or part of it."),
       "to": desc(STR, "transfer: the part to move into: its id from seats or ksp_vessel_parts, or its name; of several that match, the nearest with a free seat."),
       "name": desc(STR, "hire: an applicant's name, from list; with new=true, the new recruit's name (optional)."),
       "role": desc(STR, "hire: pilot, engineer or scientist; the applicant of that role with the least stupidity, then the most courage. With new=true, the new recruit's role (default pilot)."),
       "new": desc(BOOL, "hire: make a new recruit and hire it (under LMP there are no applicants); name gives it a name, else KSP picks one."),
       "all": desc(BOOL, "list: the dead and the missing in full among the crew (lost gives them in short).")},
      ["action"], title="Crew")
def t_crew(a):
    if a["action"] == "list":
        return text(rpc("crew", clean(a, "all")))
    if a["action"] == "check":
        return text(crew_check(a))
    # FORK: R4-425 (r5)
    if a["action"] == "seats":
        return text(rpc("crew_seats", {}))
    if a["action"] == "transfer":
        return text(rpc("crew_transfer", clean(a, "kerbal", "to")))
    return text(rpc("crew_hire", clean(a, "name", "role", "new")))


# FORK: r2 A15 -- the kerbal check: this game's roster beside the LMP server's record (lmp-cs24), T8's lmp-F10 check in one call
def crew_check(a):
    game = rpc("crew", {"all": True})
    try:
        server = rpc("universe_server", {"sections": "kerbals", "timeout_s": 15}, timeout=20)
    except BridgeError as e:
        raise BridgeError("The server's record could not be read (%s). check needs a fork LMP server (lmp-cs24) and this game connected to it." % e)
    mine = {}
    for k in list(game.get("crew") or []) + list(game.get("tourists") or []):
        if isinstance(k, dict) and k.get("name"):
            mine[k["name"]] = k
    theirs = {}
    for k in (server or {}).get("kerbals") or []:
        if isinstance(k, dict) and k.get("name") and (k.get("type") or "Crew") in ("Crew", "Tourist"):
            theirs[k["name"]] = k
    differ, same = [], []
    for name in sorted(set(mine) | set(theirs)):
        g, sv = mine.get(name), theirs.get(name)
        here = (g or {}).get("status")
        there = ((sv or {}).get("state") or "").lower() or None
        row = {"name": name, "game": here, "server": there}
        if g and g.get("on"):
            row["on"] = g["on"]
        if g is None:
            row["why"] = "only on the server (this game has no such kerbal)"
        elif sv is None:
            row["why"] = "only in this game (the server has no record of this kerbal)"
        elif here != there:
            row["why"] = "status differs"
        (differ if "why" in row else same).append(row)
    out = {"server": (server or {}).get("server"), "server_utc": (server or {}).get("utc"),
           "agree": len(same), "differ": len(differ)}
    out["note"] = ("Every kerbal agrees with the server." if not differ else
                   "%d kerbal(s) differ from the server: see differences. A Missing or Assigned that differs after a join is lmp-F10's pattern; tell the team before flying." % len(differ))
    if differ:
        out["differences"] = differ
    # FORK: R4-46 (r4) -- the kerbals that agree, one short entry each
    out["same"] = ["%s: %s%s" % (r["name"], r.get("game"), " (on %s)" % r["on"] if r.get("on") else "") for r in same]
    return out


# FORK: r2 A5 -- the locks, from the LMP server's record (lmp-cs24): who holds what, by craft name
def multiplayer_locks(a):
    try:
        server = rpc("universe_server", {"sections": "locks,vessels,players", "timeout_s": 15}, timeout=20)
    except BridgeError as e:
        raise BridgeError("The server's record could not be read (%s). locks needs a fork LMP server (lmp-cs24) and this game connected to it." % e)
    names = {}
    for v in (server or {}).get("vessels") or []:
        if isinstance(v, dict) and v.get("guid"):
            names[v["guid"]] = v.get("name") or v["guid"]
    by_player = {}
    for l in (server or {}).get("locks") or []:
        if not isinstance(l, dict):
            continue
        what = l.get("type") or "?"
        if l.get("vessel"):
            what += " " + names.get(l["vessel"], l["vessel"][:8])
        if l.get("kerbal"):
            what += " " + l["kerbal"]
        by_player.setdefault(l.get("player") or "?", []).append(what)
    players = [p.get("name") for p in (server or {}).get("players") or [] if isinstance(p, dict)]
    for name in players:
        by_player.setdefault(name, [])   # an online player with no lock is listed too, count 0 (a tester's note)
    who = a.get("player")
    rows = []
    for name in sorted(by_player, key=lambda n: (n not in players, n.lower())):
        if who and name.lower() != who.lower():
            continue
        rows.append({"player": name, "online": name in players, "count": len(by_player[name]), "locks": sorted(by_player[name])})
    return {"server": (server or {}).get("server"), "server_utc": (server or {}).get("utc"),
            "note": "Control: flying it; Update/UnloadedUpdate: sending its position (the nearest player keeps it); Kerbal: that kerbal's record; AsteroidComet, Contract, Warp, Spectator: server-wide jobs.",
            "players": rows}


# FORK: cs10
# FORK: R4-44 (r4) -- scene changes are ksp_goto's (an AI looked for the Tracking Station here)
# FORK: R4-37 (r4) -- damaged in any scene
@tool("ksp_space_center",
      """The space centre's buildings and the Administration building's strategies. (To go to a building's
      scene, the Tracking Station, the VAB or SPH, or the main menu, use ksp_goto.)
      action=buildings: each building's level and what it allows now and at the next level: the launch pad's
      and runway's mass and size limits, the VAB's and SPH's part limits and action groups, the Tracking
      Station's orbit display (patched conics), tracking and ground-station range, Mission Control's contract
      limit and flight planning, the Astronaut Complex's crew limit and EVA, R&D's research cost limit, the
      Administration's strategy limits; whether manoeuvre nodes are available (they need Mission Control's
      flight planning and the Tracking Station's patched conics: until then ksp_plan and a plan's "plan" step
      are refused, so fly burns by hand). At the space centre also each upgrade's cost after any strategy,
      whether it can be afforded, the game's own words for each level, and damage. In any scene a damaged
      building has damaged ("2 of 5 structures destroyed") and, at 100 damage_percent, working false: a launch
      from that pad or runway is refused. action=strategies: each
      strategy (trading funds, science and reputation for one another, or changing costs and rewards) with
      its effect, its setup cost at its commitment, whether it is active or could be activated and why not;
      none has a time limit. Before planning a mission, check that the buildings allow the craft (mass, size,
      parts) and what it needs (manoeuvre nodes, EVA).
      Upgrades and strategies are the player's choices, and spend the career's funds, science or reputation:
      suggest them with ksp_chat reply, with the cost and what they unlock, and act only when the player
      asks or agrees. action=upgrade (building: a key from buildings, at the space centre) upgrades it as its
      own Upgrade button does: refused while vessels stand on it; the game takes the cost and saves.
      action=activate (strategy: its title; commitment_percent for a strategy with the slider, at most the
      building's limit) activates it as the Administration building's Accept does, opening the building
      first: the game takes the setup cost. action=end (strategy) ends one; its setup cost is not returned.
      Upgrades and the AI's strategy changes are reported in ksp_events.""",
      {"action": enum("buildings", "strategies", "upgrade", "activate", "end"),
       "building": desc(STR, "upgrade: launch_pad, runway, vab, sph, tracking_station, mission_control, astronaut_complex, research_and_development or administration."),
       "strategy": desc(STR, "activate, end: the strategy's title, or a unique part of it."),
       "commitment_percent": desc(NUM, "activate: how far to commit (in the slider's steps, 5% in a 20-step slider; at most the Administration building's limit). Default: as it stands.")},
      ["action"], title="Space centre")
def t_space_center(a):
    action = a["action"]
    if action in ("buildings", "strategies"):
        return text(rpc(action, {}))
    if action == "upgrade":
        return text(rpc("building_upgrade", clean(a, "building")))
    if action == "activate":
        return text(slow_rpc("strategy_activate", clean(a, "strategy", "commitment_percent")))
    return text(rpc("strategy_end", clean(a, "strategy")))


# FORK: cs03
@tool("ksp_milestones",
      """The world firsts (milestones) of the game (a sandbox game keeps them too, without pay): the firsts done (first launch, reaching
      space, the records, the landings at the space centre), and for each world reached which of its firsts
      are done, by a crew or uncrewed, and which are still open (flyby, orbit, landing, flag, return...); the
      worlds not reached yet. Each first pays when it is done, and some contracts ask for one (ksp_contracts
      shows the milestone in its objective). A new first is reported in ksp_events as it happens.""",
      {}, read_only=True, title="World firsts")
def t_milestones(a):
    return text(rpc("milestones"))


# FORK: cs27
# FORK: R4-128 (r4) -- status launch_ids
@tool("ksp_multiplayer",
      MP_DIRECTOR_TEXT +  # FORK: cs65 (first: see MP_DIRECTOR_TEXT)
      """Multiplayer with LunaMultiplayer (when this game is connected to a server; ksp_status shows "multiplayer").
      Each player lives in a subspace, a time of their own: a time warp takes a player ahead of the others.
      action=status (default): every other player's place in time (ahead_s: how far ahead of you, negative
      behind), behind_by_s when someone is ahead, and the clock jumps LunaMultiplayer made in this game. While
      you are behind a player, their changes to craft (new parts, docks, undocks, resources) reach you only once
      your clock passes theirs, which waiting never does: only a sync, a warp or rejoining. Removals and
      positions reach you at once. Never fly, dock to or transfer on a craft they changed while you are behind:
      your old copy of it would replace theirs on the server. A rendezvous, a boarding or a docking with them
      needs the same time first. action=sync jumps your clock
      ahead to a player's time (player=name; the one furthest ahead when left out), as LunaMultiplayer's Sync
      button does. Forward only: a player behind you syncs to you. Agree a sync with the other player first
      (the clock jump happens in your game only, and they may be waiting for you). Refused while spectating,
      in the air, on a suborbital path or an orbit that dips into the atmosphere, with the throttle open, or
      while an autopilot program or flight plan runs: end those first. After a sync, ksp_status again.
      Forced sync (a server with a Main Server set): LunaMultiplayer moves your clock forward to the newest time
      by itself, at your next safe moment, never in an unsafe one; status's forced_sync says whether a move is
      waiting and why (your flight plan, program, open throttle, a node or ksp_wait target inside the jump, or
      the game's own rules). A move of a minute or more reaches you as an event saying how far, why and what it
      broke (a node now in the past, a target's new distance): then re-read your craft, targets and plans.
      No-warp windows and one warp at a time (a server with the warp gate): action=stay with minutes (any
      length, or "open" for until ended) and reason (docking, landing, a burn) asks the server that nobody
      else warps until it ends (with lmp-cs41 the window's owner still may); off=true ends this game's window
      (a spectator can do neither). Ask one before a precise
      moment another player's warp would spoil (a docking, a landing, a burn), and end it when done. status's
      warp_gate gives the windows, the player warping now, the warp turn and its queue, closed_because (for
      everyone) and this_game_not_because (for this game). warp_gate.open is for the server as a whole: it can
      read true while this game is queued behind another's turn; whether THIS game may warp now is
      this_game_may_warp. Warp turns (a server with lmp-cs41): one player
      warps at a time, in turns of 5 minutes of real time (warp, stop, warp again); action=turn asks for one
      (given at once when free, else this game is queued), action=done ends it or leaves the queue; a turn
      ends after 3 minutes without a warp, but not while a program, flight plan or wait runs here.
      Shared alarms (a server with lmp-cs41 phase 2): every warp, yours too, stops 60 s of game time before
      each alarm and none starts inside those 60 s, so set one for any moment another player's warp must not
      jump past (a docking, an arrival, a crew event). action=alarm alone lists them (mine: yours); with ut
      (game time) or in_s (seconds from your time) and name it sets one (an alarm of yours with the same name
      is moved); off=true with name (or "all") removes yours. The reply waits a few seconds for the server
      (confirmed, server_said). ksp_execute_node and a de-orbit burn set their own ("<craft> burn") and
      remove it when the burn starts or the program ends; a program's warp cut short by another's alarm goes
      on after it has passed. The time keeper's game (the Master) sets "safety: <craft> [id]" 5 min before
      the path of a crewed craft nobody is flying enters the air or meets the ground, and removes it once the
      path is safe or a player takes the craft: the craft's player should act on it.
      action=pause_warp (reason) stops the warp under way for everyone, the warper too, for up to 5 minutes
      (status warp_gate.paused; one pause per player per minute): for a moment another player's warp would
      spoil. action=resume_warp ends your pause; a program's warp goes on by itself afterwards. ksp_warp
      is refused while the gate is shut for this game (the hold, another's window, another's turn: it then
      asks for a turn by itself): wait (ksp_wait until {"warp_gate_open": true}), or ask the window's owner.
      status also gives the server (its name, LunaMultiplayer's version, game mode, difficulty,
      safety bubble, most parts a craft may have, mod control) and players_online (each player, the craft they
      fly and what they are doing; you marked), and launch_ids: the game's launch counter (launch_id_now), the
      highest launch number on a part of any craft here and the highest one a contract stored; a craft counts
      for a contract that wants a new craft only if its launch number is not lower than the contract's, and the
      fork's LunaMultiplayer keeps the counter above both.
      Chat (the server's chat, one channel: every player sees every line; LunaMultiplayer has no private
      messages): action=say with text writes a line for every player (to=server: for the server's console only),
      one line every 2 s at most, 300 characters. New lines from other players reach you as "server_chat" at the
      end of any tool's result, and end a ksp_wait. action=chat gives the last lines (last=N). Answer when asked
      or when it matters to the others (a sync, a dock, the station clear); don't chat back and forth for nothing.
      action=parts: whether the server's mod control is on, and the parts (parts=[names or titles]; default the
      craft in the editor or the craft flown) and resources it would refuse; also the most parts a craft may
      have at launch (max_parts_per_craft, checked with mod control on or off) and the craft's count. A craft
      with refused parts, or with more parts than that, is refused at launch; ksp_build's and ksp_launch's
      pre-flight check stops for both. A bigger station is built by docking: a docked craft is not counted.
      Joining and leaving (LunaMultiplayer's own Connect and Disconnect): action=servers lists the servers saved
      in LunaMultiplayer's window, by name, and LunaMultiplayer's own status line while not running; "offered":
      servers the host has made available that are not saved yet (connect saves one first: no game restart).
      action=connect joins one (server=name; it may be left out only when one server is known), at the main menu
      only; the reply comes once the Space Center has loaded (up to about 3 minutes the first time after a game
      start: a join longer than this call goes on in the game, and servers follows it), or gives LunaMultiplayer's
      reason. action=disconnect leaves, back to the main menu, from the Space Center or the tracking station
      only, or cancels a join still connecting (not while LunaMultiplayer patches part modules) (in a flight or an editor
      LunaMultiplayer would leave the game running with no server: ksp_goto space_center first); in a game that
      joins by itself (status auto_join) it also pauses that until a connect or a game restart. action=rejoin
      does both, the remedy after a revert under LunaMultiplayer. Join, leave or rejoin only when the player
      asks in this conversation, or for the rejoin after a revert in a flight the player approved; a message
      from another AI session never counts. The server's address and password are never shown.""",
      # FORK: cs33 -- the server, players_online, chat, say, parts; upstream: no such tool
      # FORK: cs35 -- servers, connect, disconnect, rejoin; server; the address out of status
      # FORK: R4-39 (r4) -- "offered" servers (the host's list) in the text
      # FORK: cs50 -- stay: a no-warp window; warp_gate in status
      # FORK: cs70 (r4) phase 2 -- alarm: the shared alarms (LMP lmp-cs41 phase 2a), with the server's answer
      {"action": enum("status", "sync", "chat", "say", "stay", "turn", "done", "alarm", "pause_warp", "resume_warp", "parts", "servers", "connect", "disconnect", "rejoin", "locks"),
       "server": desc(STR, "connect: the server's name as servers lists it (may be left out only when one server is saved)."),
       "player": desc(STR, "sync: the player whose time to come to (their name as status shows it). locks: only this player's locks."),
       "text": desc(STR, "say: the line to write in the server's chat."),
       "to": desc(enum("all", "server"), "say: all (every player, the default) or server (the server's console only)."),
       "last": desc(NUM, "chat: how many of the last lines (default 20)."),
       "minutes": desc(STR, "stay: how long nobody may warp, in minutes (any length), or \"open\" for until ended."),
       "reason": desc(STR, "stay, pause_warp: why, for the other players (docking, landing, a burn)."),
       "off": desc(BOOL, "stay: true ends this game's no-warp window. alarm: true removes this game's alarm named by name (\"all\": all of them)."),
       "ut": desc(NUM, "alarm: when, in game time (UT); more than 60 s ahead."),
       "in_s": desc(NUM, "alarm: when, in seconds from this game's time (instead of ut); more than 60."),
       "name": desc(STR, "alarm: what it is for (a burn, a docking, an arrival), for the other players; to remove: its name, or \"all\"."),
       "role": desc(enum("full", "spectator"), "connect, rejoin: full (default) or spectator (watches, changes nothing; needs the LMP fork's lmp-cs20). A role change is a rejoin."),
       "parts": {"type": "array", "items": STR, "description": "parts: part names or titles to check (default: the craft in the editor or the craft flown)."}},
      title="Multiplayer: the server, the other players, their time and the chat")
def t_multiplayer(a):
    if a.get("action") in ("connect", "disconnect", "rejoin"):
        return text(join_or_leave(a))
    if a.get("action") == "locks":
        return text(multiplayer_locks(a))
    if a.get("action") == "alarm":
        return text(multiplayer_alarm(a))
    return text(rpc("multiplayer", clean(a, "action", "player", "text", "to", "last", "parts", "minutes", "reason", "off")))


# FORK: cs70 (r4) phase 2 -- a set or remove waits up to 6 s for the gate copy to show it (or for the server's answer), so the AI
# acts on what the server did, not on what was asked
def multiplayer_alarm(a):
    r = rpc("multiplayer", clean(a, "action", "ut", "in_s", "name", "off"))
    if not isinstance(r, dict) or not r.get("asked"):
        return r
    name = str(r.get("name") or "").lower()
    off = bool(r.get("off"))
    deadline = time.time() + 6.0
    said_since = None
    last = None
    while time.time() < deadline:
        time.sleep(1.0)
        try:
            last = rpc("multiplayer", {"action": "alarm"}, timeout=10)
        except BridgeError:
            continue
        mine = [x for x in last.get("alarms", []) if x.get("mine")]
        if off:
            done = not any(name == "all" or str(x.get("name", "")).lower() == name for x in mine)
        else:
            done = any(str(x.get("name", "")).lower() == name and abs(float(x.get("ut", 0)) - float(r.get("ut", 0))) < 1.5 for x in mine)
        if done:
            r["confirmed"] = True
            break
        if last.get("server_said"):
            said_since = said_since or time.time()
            if time.time() - said_since >= 2.0:   # (answered, and the gate copy has not changed: a refusal)
                break
    if "confirmed" not in r:
        r["confirmed"] = False
        r["note"] = "Not seen in the alarm list within a few seconds: read server_said (a refusal says why), or action=alarm again."
    if last:
        r["alarms"] = last.get("alarms", [])
        if last.get("server_said"):
            r["server_said"] = last["server_said"]
    return r


# FORK: cs35 -- a join longer than one request followed with the servers action
def join_or_leave(a):
    """connect, disconnect, rejoin: a join can outlast one request to the game (the first after a game start patches
    every part module first). The game goes on with it; this follows LunaMultiplayer's connection with the servers
    action until it is done or the call's budget is spent (cs35 review: settle_scene watched the scene, not the join)."""
    action = a.get("action")
    budget = LIMITS.budget()
    try:
        return rpc("multiplayer_connect", clean(a, "action", "server", "role"), timeout=min(SAFE_CALL_S, budget - 3))
    except BridgeError as e:
        if "Still working" not in str(e):
            raise
    c = ctx()
    deadline = c.started + budget - 3
    last, went_down, came_up = None, action != "rejoin", False
    while time.time() < deadline - 2:
        time.sleep(2.0)
        try:
            last = rpc("multiplayer", {"action": "servers"}, timeout=10)
        except BridgeError:
            continue   # (a scene loading)
        conn = last.get("connection")
        if conn == "disconnected":
            if action == "disconnect":
                last["note"] = "Left: the disconnect took longer than one request; the game goes back to the main menu (ksp_status shows the scene)."
                return last
            if went_down and (came_up or action == "connect"):
                last["note"] = "The join failed: lmp_status gives LunaMultiplayer's reason. Nothing else was changed."
                return last
            went_down = True
        elif conn == "running" and action != "disconnect":
            last["note"] = "Joined: the join took longer than one request; this is the state after it. ksp_multiplayer status: the players online, their craft and their times."
            return last
        elif went_down:
            came_up = True
        c.progress("LunaMultiplayer: " + str(conn))
    if last is None:
        raise BridgeError("KSP is still busy. Call ksp_multiplayer servers in a few seconds to see where the connection got to; don't repeat the command meanwhile.")
    last["note"] = "Still " + str(last.get("connection")) + " when this call's time ran out; it goes on in the game. ksp_multiplayer servers follows it; don't repeat the command meanwhile."
    return last


# FORK: cs04
@tool("ksp_debug",
      """What the game's own debug window (Alt+F12) shows. action=locks lists KSP's input locks: what each
      blocks, whether it blocks the space centre's buildings, whether it is the bridge's own; clear_lock removes
      one (id) or every lock (all=true), as that window's button does, when the player cannot click or type and
      a lock is the cause. action=log shows the game's log: errors and warnings by default (level=error for
      errors only, all for everything), contains=a word to look for, lines (40), since=an id for only newer
      lines; file=true reads the end of Player.log instead, everything since the game started. When
      something fails with no reason given, action=log shows the game's own errors. action=frame: the
      reference frame now (UT, whether it turns with the body, the body's rotation angle and the one its UT
      gives, the craft's latitude and longitude from its position and from its orbit): read it before and
      after a clock jump or a warp when a ground position seems to jump.""",
      {"action": enum("locks", "clear_lock", "log", "frame"),
       "id": desc(STR, "clear_lock: the lock's id from locks."),
       "all": desc(BOOL, "clear_lock: remove every input lock."),
       "level": enum("error", "warning", "all"),
       "contains": desc(STR, "log: only lines with this text."),
       "lines": desc(NUM, "log: how many of the latest lines (40, up to 300)."),
       "since": desc(NUM, "log: only lines after this id (last_id of an earlier call)."),
       "file": desc(BOOL, "log: the end of Player.log instead of the lines kept since the bridge started.")},
      ["action"], title="Game diagnostics")
def t_debug(a):
    action = a["action"]
    if action == "locks":
        return text(rpc("input_locks"))
    if action == "clear_lock":
        return text(rpc("input_locks_clear", clean(a, "id", "all")))
    # FORK: R4-122 (r4) -- the reference frame and the body's rotation
    if action == "frame":
        return text(rpc("frame_state"))
    return text(rpc("game_log", clean(a, "level", "contains", "lines", "since", "file")))


# FORK: cs18 -- C: require and abort_if, checked by the game each frame at any warp; F05, F06, F07, F24, F25, F26: what a plan does
# FORK: R4-253 (r4) -- expire_if, a watcher's quiet end
# FORK: R4-105 (r4) -- a require on a wait step is read before the wait
FLIGHT_PLAN_GUARDS = """Checks, done by the game in the frame a value crosses its mark, at any warp, while you
think (conditions as in ksp_wait, the watched values included): "require": {...} on a step is checked once
before it runs, and every condition in it must hold, or the step fails saying what was read (e.g.
{"require": {"dv_left_above": 400}}); on a wait step too it is read before the wait, not at its end: to check
what the wait led to, put the require on the next step. "abort_if": {...} on a step is checked every frame while it runs (its
command, a warp, its program, its until), and on the plan itself (beside 'steps') all through every step:
any one met is the safe stop (warp to 1x, the running program stopped, the throttle held at 0, the attitude
hold kept) and the plan ends as failed, optional or not, with what fired, the value read and what was
done, as a flight event that ends your ksp_wait (a plan whose own abort_if already holds is not started); set the warp again yourself if you still want it.
until and abort_if are checked in every physics step as well. "for_s": N beside the conditions of an until or an
abort_if makes them count only once they have held N game seconds without a break; an abort_if on g_force holds
0.25 s unless for_s is given (one frame's jolt at a throttle cut or a staging reads several g). A step whose
engines stop with the throttle still open (out of fuel, flamed out) fails after 4 s instead of waiting for an
until that cannot come. Before a burn or a warp, say where it ends (until or
abort_if) and check the fuel with require: then it stops on time even while you think. Example burn:
[{"do":"attitude","mode":"retrograde"},{"do":"control","throttle":0.3,"require":{"dv_left_above":400},
 "until":{"periapsis_below":30000},"abort_if":{"stage_dv_left_below":20}},{"do":"control","throttle":0}]
A "wait" step whose until is not met within its timeout_s (real seconds) fails, and so ends the plan unless
it is optional. timeout_s may be as short as 0.1 s; for a small burn stop on a measured value (until) rather
than a time. A staging step waits out the game's staging cool-down and a warp still slowing (up to 5 s); a
warp step runs until it arrives (events and chat don't end it), or as ksp_warp stops above an atmosphere, and ends once the warp is back to 1x;
warp to=soi fails if the craft is still in the same sphere of influence. A quickload or a revert ends a running plan and its autopilot
program; start a new one for the loaded flight. A plan flies the craft it started with (through staging, a
dock, and steps that switch, such as eva or switch_vessel): if another craft is taken some other way (a
click in the game, a kerbal's EVA), the plan ends before its next step; only the warp is stopped.
"expire_if": {...} on a wait step (conditions as in until, for_s too) is the quiet end of a watcher that runs
beside a program it did not start (an ascent): when it holds, the plan ends as done (status "expired"), the steps
after it are skipped, and nothing is stopped: no program, throttle, warp or hold is touched. If the until and the
expire_if hold in the same moment, the until wins. Example, an abort watcher beside ksp_ascent:
[{"do":"wait","until":{"nose_off_airflow_above":15,"part_lost":true},"expire_if":{"altitude_above":30000,"program_done":true},
 "timeout_s":900},{"do":"control","abort":true},...]. The wait's timeout_s still fails the plan (the safe stop
stops the ascent): give a watcher a timeout_s longer than the part it guards."""

# FORK: cs18 -- C: FLIGHT_PLAN_GUARDS joined in after the steps' keys; F07
# FORK: R4-198 (r4) -- an until is "any of", said with the trap a hop fell into
FLIGHT_PLAN_DESCRIPTION = """Hand the game a whole sequence of commands to carry out by itself. Each step runs
when the one before has finished, including any autopilot program it started, so a mission leg needs one
call instead of dozens, and it keeps running even if you are not waiting on it.
action=start with 'steps': a list of {"do": <command>, ...its parameters}, at most 600 steps (split a longer
mission into plans run one after another). Commands are the bridge's own
(list them with ksp_raw method="help"): launch, ascent, set_target, plan, execute_node, warp, land,
quicksave, control, attitude, part_do, science_run, dock, undock, drive, fly, eva, recover, and "wait". A step may
add "until": {conditions as in ksp_wait} to hold until they are met (ANY of them: the first that holds ends the
step, e.g. {"height_above_ground_below": 2500, "vertical_speed_below": -10} ends at once on the ground; both together
is {"all": {...}}; the start reply's until_note lists such steps), "timeout_s" (default 1800), and
"optional": true to carry on if it fails. The plan stops at the first failed step. For part_do give the
button as "action" (e.g. {"do":"part_do","part":"all","action":"Extend"}), since "do" names the command.
""" + FLIGHT_PLAN_GUARDS + """
Example to reach Mun orbit:
[{"do":"launch","craft":"Mun Lander I"},{"do":"ascent","altitude_km":80},{"do":"set_target","name":"Mun"},
 {"do":"plan","maneuver":"transfer"},{"do":"execute_node"},{"do":"warp","to":"soi"},
 {"do":"plan","maneuver":"circularize","at":"periapsis"},{"do":"execute_node"},{"do":"quicksave","name":"mun_orbit"}]
A step waits for an autopilot program only if the step itself started it: a step (a mark, a control or an abort)
while a program started before it runs goes at once and the program runs on.
A step that opens the throttle from rest, a stable orbit or the pad (control with throttle, ascent, execute_node,
land, fly takeoff) first waits for the craft to settle (the settle gate: ksp_land's description); a pending clock
sync is let in meanwhile. Add "settle": false to such a step to skip it.
Then ksp_wait until={"sequence_done": true}. action=status shows each step's result; abort stops the plan AND the
running autopilot program, whoever started it (throttle to 0, holds let go), also when no plan is running (a bare
ksp_land: the reply's 'stopped' names it); abort with keep_program=true ends the plan only (a watcher beside an
ascent: the ascent flies on)."""


@tool("ksp_flight_plan", FLIGHT_PLAN_DESCRIPTION,
      {"action": enum("start", "status", "abort"),
       "name": STR,
       "steps": {"type": "array", "items": {"type": "object"}, "description": "Steps for action=start."},
       # FORK: cs18 -- C: the plan's own abort_if
       "abort_if": {"type": "object", "description": "Conditions checked every frame all through the plan: any one met is the safe stop and the plan ends as failed (\"body\" beside others qualifies them: {\"altitude_below\": 60000, \"body\": \"Kerbin\"}). One that already holds refuses the plan."},
       # FORK: R4-253 (r4) -- end the plan only
       "keep_program": desc(BOOL, "action=abort: end the plan only; a running autopilot program, the throttle and the holds stay as they are."),
       # FORK: cs61
       "all": desc(BOOL, "action=status: list every step (by default a plan of more than 40 steps shows the counts, the last finished steps, the current one and the next ten).")},
      ["action"], title="Flight plan")
def t_flight_plan(a):
    action = a["action"]
    if action == "status":
        # FORK: cs61 -- all: every step; by default a window once a plan is long
        return text(rpc("sequence_status", {"all": bool(a.get("all"))}))
    if action == "abort":
        # FORK: R4-253 (r4) -- keep_program passed on; R4-274 -- the text: abort with no plan stops a bare program
        return text(rpc("sequence_abort", {"keep_program": bool(a.get("keep_program"))}))
    if not a.get("steps"):
        raise BridgeError("Give 'steps'.")
    # FORK: cs18 -- C: the plan's own abort_if passed on
    params = clean(a, "name", "steps", "abort_if")
    guard_for_s("sequence_start", params)   # FORK: R4-280 (r4)
    guard_cargo("sequence_start", params)   # FORK: R4-284 (r4)
    return text(rpc("sequence_start", params))


@tool("ksp_call_limit",
      """How long this client lets one tool call run, as measured by the server. action=status reports the
      current budget and what it is based on. action=measure makes one deliberately long, harmless call of
      'seconds' (default twice the proven duration): if you receive its answer, calls of that length work
      and the budget is raised; if the client reports a timeout instead, that is the measurement, and the
      budget is lowered to stay under it. action=reset forgets what was learned.""",
      {"action": enum("status", "measure", "reset"), "seconds": NUM}, ["action"], read_only=True, title="Call limit")
def t_call_limit(a):
    action = a["action"]
    if action == "reset":
        LIMITS.reset()
        return text(LIMITS.describe())
    if action == "status":
        return text(LIMITS.describe())
    c = ctx()
    seconds = max(5.0, min(MAX_WAIT_S, float(a.get("seconds") or LIMITS.proven() * 2.0)))
    c.exploring = True
    while c.elapsed() < seconds:
        if c.cancelled.wait(timeout=min(5.0, seconds - c.elapsed())):
            raise BridgeError("The client cancelled the call after %.0f s." % c.elapsed())
        c.progress("measuring: %d of %d s" % (c.elapsed(), seconds))
    out = LIMITS.describe()
    out["this_call_lasted_s"] = round(c.elapsed())
    out["result"] = "You received this answer, so calls of %d s work with this client." % round(c.elapsed())
    out["longest_call_that_worked_s"] = max(out.get("longest_call_that_worked_s", 0), round(c.elapsed()))
    return text(out)


VOICE_EDITION = os.path.exists(os.path.join(os.path.dirname(os.path.abspath(__file__)), "ksp_voice.py"))


# FORK: cs47 -- the voice module this copy loaded, so shutdown() stops its own
_VOICE = {"module": None}


def voice_module():
    """The ship's voice module, imported on first use and remembered."""
    if _VOICE["module"] is None:
        import ksp_voice
        _VOICE["module"] = ksp_voice
    return _VOICE["module"]


def voice_tool(*args, **kwargs):
    """Register the tool only in the voice edition (the standard download has no speech code)."""
    return tool(*args, **kwargs) if VOICE_EDITION else (lambda fn: fn)


@voice_tool("ksp_voice",
      """The ship's voice (voice edition). action=on makes the ship's computer call out the flight by itself in
      a spoken voice inside the game (lift-off, staging, orbit, burn countdowns, height call-outs, warnings),
      whoever is flying; detail quiet|normal|chatty sets how much it says; action=off stops it. action=say
      speaks 'text' in the same voice: use it for what the automatic call-outs cannot know (a plan, an answer
      to the player, a decision), one or two short sentences. action=listen waits for the player to say
      something (they hold the talk key in the game, Y by default) and returns the words; it returns
      "nothing yet" when this client's call budget ends, so call it again. action=set changes voice, speed,
      effect (ship|radio|none), volume, detail or the talk key; action=voices lists the voices; action=stop
      silences it; action=status shows what is installed. Speech runs on the player's computer (Kokoro and
      Whisper after ./setup_voice.sh, otherwise the operating system's voice and no listening).""",
      {"action": enum("status", "on", "off", "say", "listen", "set", "voices", "stop"),
       "text": desc(STR, "What to say (action=say)."),
       "interrupt": desc(BOOL, "Cut off whatever is being said (action=say)."),
       "detail": enum("quiet", "normal", "chatty"), "voice": desc(STR, "A voice name from action=voices."),
       "speed": desc(NUM, "0.5 to 2, default 1."), "effect": enum("ship", "radio", "none"), "volume": desc(NUM, "0 to 1."),
       "key": desc(STR, "Push-to-talk key in the game, a Unity key name such as Y, B, F8 or RightControl."),
       "engine": enum("auto", "kokoro", "system")},
      ["action"], title="Ship's voice")
def t_voice(a):
    ksp_voice = voice_module()  # FORK: cs47
    c = ctx()
    return text(ksp_voice.tool(a, budget_s=LIMITS.budget(explore=a.get("action") == "listen") - c.elapsed() - 4))


@tool("ksp_raw",
      """Escape hatch: call any AI Bridge command directly. method="help" lists every command with its
      parameters. Use the dedicated tools when one fits.""",
      {"method": STR, "params": {"type": "object"}, "timeout_s": NUM}, ["method"], title="Raw bridge call")
def t_raw(a):
    guard_for_s(a["method"], a.get("params") or {})   # FORK: R4-280 (r4)
    guard_cargo(a["method"], a.get("params") or {})   # FORK: R4-284 (r4)
    return text(rpc(a["method"], a.get("params") or {}, timeout=float(a.get("timeout_s") or 60)))


# FORK: R4-66 (r4) -- landers: read landing_stance
INSTRUCTIONS = """KSP AI Bridge lets you play Kerbal Space Program 1 for the user: design craft, launch, fly, land.

How to work
- Begin with ksp_status. If the game is not running use ksp_start_game. If no save is loaded, ask which
  save to use or create a sandbox save with ksp_saves; do not experiment in a career save without asking.
- You are slow compared with a rocket. Never try to steer by rapidly polling telemetry. Start an autopilot
  program (ksp_ascent, ksp_execute_node, ksp_land, ksp_fly, ksp_drive, ksp_dock, ksp_eva) or set a hold
  (ksp_attitude, throttle via ksp_control),
  then block with ksp_wait until a condition or program_done. Read the events and telemetry it returns.
  Prefer ksp_flight_plan for anything with more than two or three steps: the game runs it unattended.
  If a slow operation (loading a scene) reports that it is still working, check ksp_status before
  repeating it.
- The player can see everything and has a panel with "Pause AI" and "Take controls". If a command is refused
  because AI control is paused, stop and tell the user.
- The player can talk to you from that panel while you fly (see ksp_chat). Their words arrive as
  "player_messages" in tool results, each marked question, instruction or message. Always answer with
  ksp_chat reply. A question changes nothing: answer it and carry on exactly as before, the ship flies
  itself meanwhile. An instruction is followed, and you say what you are doing about it.
- Never leave the player in silence. They watch the game, not this chat, and a quiet AI looks like a
  stopped one. The moment you are given something to do (here, or by them from the game) say one short
  line with ksp_chat reply: what you understood and what you will do first. While you work, say another
  about every 20 seconds: what you found, what you are doing, what comes next. A tool result tells you
  when one is due (SAY A LINE TO THE PLAYER NOW). Before a command that takes long (ksp_wait, ksp_warp,
  an autopilot program) say what you are waiting for; the game itself tells them what it can see you
  doing while you are inside it. End with the result. One plain sentence each time. (The player can
  switch this off in the panel; the reminders then stop.)
- Units: metres, m/s, seconds, kN, tonnes, degrees. Altitudes are above sea level unless called height above
  ground. 'ut' is game time in seconds. KSP stage numbers count down: the highest fires first.
- ksp_flight_save quicksave before a risky step (landing, aerobraking, a long burn) and quickload if it fails.

Designing rockets (ksp_parts, ksp_build)
- Look parts up; names like "liquidEngine3.v2" cannot be guessed. Build top-down from the command pod.
- After ksp_build read the stage table. Rough vacuum delta-v needs from the Kerbin launch pad: low Kerbin
  orbit 3400; then Mun flyby +860, Mun orbit +310 more, Mun landing +580 (the ksp_land program uses about
  750), back to Kerbin from the Mun surface 580 + 310. Minmus: transfer 930, capture 160, landing 180.
  Add 10 to 15 percent margin. Returning to Kerbin needs a heat shield and a parachute but almost no fuel.
- After ksp_build read "structure" in the reply too. If folding_under_thrust says the craft folds or is
  close to folding (in any stage: worst_at says where), or a joint bends several degrees, fix it before
  launching: wider joints, a shorter thin section, the heavy things lower, struts across the weak joint
  ("strutConnector" from one part to another), or "autostrut" on the parts beyond it. Struts and autostruts
  are counted in the estimate, so build again and read it. ksp_structure lists every joint, and in flight
  it measures the real strain (read worst_so_far after lift-off and after maximum dynamic pressure).
- A rocket's build reply also has "aero_stability": where the air's push acts against the centre of mass,
  stage by stage, Mach 0.5 to 2. "unstable" (push ahead of the centre of mass) tumbles in thick air however
  it steers, often only near Mach 1: fins at the very bottom, nose cones on blunt tops, radial payload lower
  or in a fairing, then build again and read it.
- A probe that is to go further than the Mun needs a real aerial: ksp_comms in the editor says which
  worlds it would still be heard from. Fins belong at the bottom of a rocket (ksp_air in the editor says
  where the lift acts against the centre of mass, full and empty).
- Lift-off TWR 1.3 to 1.8; upper stages work above about 0.7; a lander needs TWR above 2 on its target body.
  Sea-level Isp matters for the first stage, vacuum Isp above.
- Crewed capsule recipe, top to bottom: parachute, pod, heat shield, decoupler, tank, vacuum engine,
  decoupler, big tanks, lift-off engine, optional radial decouplers with boosters. Probes need a probe core,
  a battery, solar panels and an antenna. Landers need landing legs mounted radially low on the body;
  read "landing_stance" in the build reply and fix any warning in it (tip_deg under 25 tips over easily).
  A lander also needs turning torque with its engine off: a probe core alone turns a big lander too slowly
  (a 9 t, 33 m hopper with only a probe core tumbled at touchdown; two Advanced Inline Stabilizers fixed it).
  ksp_vessel's turn_authority gives the torque; ksp_land warns (turn_warning) when 90 deg takes over 45 s.

Flying
- Launch: ksp_launch, then ksp_ascent, then ksp_wait for program_done. On failure read the reason, fix the
  design or the settings (revert_to_editor or revert_to_launch) and try again. If a craft wobbled or
  tumbled on the way up, ksp_air says whether the air was upsetting it and how hard the air pressed.
- Orbit changes: ksp_plan creates a node, ksp_execute_node flies it, ksp_wait for program_done.
- To the Mun: orbit Kerbin at 80 to 100 km, ksp_vessels target Mun, ksp_plan transfer, execute, ksp_warp
  to soi, ksp_plan circularize at periapsis, execute. Other planets work the same way from a parking
  orbit (the departure may be hundreds of days away: ksp_warp to node), but after the departure burn
  always ksp_plan correct and execute it, and again after entering the target's sphere of influence
  if the periapsis is still off. Planets with air (Duna, Eve, Laythe) allow aerobraking.
- Landing: ksp_land does it everywhere, at a chosen spot if you give one (check it with ksp_terrain).
  Airless: from a low orbit (ksp_plan set_periapsis then circularize at about 15 km), quicksave, ksp_land.
  With air: ksp_land flies the de-orbit burn, staging, heat-shield attitude and parachutes for a capsule,
  and uses the engine where the air is thin or there are no parachutes. To come home from a moon:
  ksp_ascent to a 15 km orbit, ksp_plan return, execute, warp to soi, ksp_land (place "launchpad" to
  come down at the space centre). After splashdown or landing on Kerbin: ksp_flight_save recover.
- Aircraft: ksp_launch to the Runway, ksp_fly takeoff, then goto / cruise, and ksp_fly land to come back.
  The hold keeps flying between commands; change it with ksp_fly cruise.
- Rovers: ksp_drive to a spot; it goes round obstacles by itself.
- Docking: get within a couple of hundred metres at low relative speed (ksp_plan transfer to the target
  vessel, or ksp_plan rendezvous when it is a few km away on nearly your orbit; then ksp_plan match_velocity
  at the meeting, execute), then ksp_dock dock. ksp_dock undock to separate.
- EVA: ksp_eva start, then let_go / walk / fly / flag / board; science with ksp_science run.
- In space, deploy solar panels and antennas with ksp_part_action part="all" do="Extend".
- Electric charge running out makes probes uncontrollable; watch resources.

When something looks wrong, take a ksp_screenshot or read ksp_events before acting."""

# FORK: cs23 -- F20: our "How to work" lines as one bullet, the detail in the tools
# (Claude Code shows an AI only the first 4,096 characters of these instructions; upstream's own text is longer.
# Our lines -- cs02, cs03, cs04, cs15, cs18 -- were 2,220 characters ahead of upstream's and pushed its units,
# quicksave and rocket advice past the cut. Kept here as one bullet of at most 400 characters, put in after
# upstream's last "How to work" bullet; its detail is in ksp_time, ksp_wait, ksp_flight_plan, ksp_contracts,
# ksp_debug. bridge_check.py checks the length and that it is in.)
FORK_HOW_TO_WORK = """- Time runs while you think. Plan on the pad and before each manoeuvre; say where a burn or a warp ends
  before you start it (ksp_wait's until, ksp_flight_plan's abort_if and require). Read ksp_time before your
  first flight (Realtime AI, AI Freeze). In a career read ksp_contracts first; a locked part: ksp_research;
  clicks do nothing or something fails unexplained: ksp_debug."""
INSTRUCTIONS = INSTRUCTIONS.replace("\n\nDesigning rockets", "\n" + FORK_HOW_TO_WORK + "\n\nDesigning rockets", 1)


# --------------------------------------------------------------------------- MCP plumbing


# FORK: cs47 -- the launcher's reload note, written by the new copy: a running session's client may keep the old tool
# descriptions, so new tools and arguments are spelled out with their one-line descriptions (a tester's request)
def describe_changes(old_tools):
    def table(tools):
        out = {}
        for t in tools or []:
            out[t.get("name")] = (t.get("description") or "", ((t.get("inputSchema") or {}).get("properties") or {}))
        return out

    def arg(props, name):
        d = (props.get(name) or {}).get("description") or ""
        d = " ".join(d.split())
        # FORK: R4-340 (r4) follow-up -- cut at a word with "...", not mid-word at 110 (a reload note read "default true wit" for
        # "default true without an until, false with one", and a crew session took the default as true for every wait)
        if len(d) > 200:
            d = d[:200].rsplit(" ", 1)[0] + " ..."
        return "`%s` (%s)" % (name, d) if d else "`%s`" % name

    old, new = table(old_tools), table(TOOLS)
    lines = []
    for name in sorted(set(new) - set(old)):
        lines.append("new tool %s: %s Arguments: %s" % (name, new[name][0][:160], ", ".join(arg(new[name][1], a) for a in sorted(new[name][1])) or "none"))
    for name in sorted(set(old) - set(new)):
        lines.append("tool %s removed" % name)
    for name in sorted(set(old) & set(new)):
        (od, op), (nd, np) = old[name], new[name]
        parts = ["new argument " + arg(np, a) for a in sorted(set(np) - set(op))]
        for a in sorted(set(np) & set(op)):
            oe, ne = op[a].get("enum"), np[a].get("enum")
            more = [v for v in (ne or []) if v not in (oe or [])]
            if more:
                parts.append("`%s` now also takes %s" % (a, ", ".join(map(str, more))))
        if parts:
            lines.append("%s: %s" % (name, "; ".join(parts)))
        elif od != nd:
            lines.append("%s: its description changed" % name)
    if not lines:
        return " No tool or argument changed."
    more = "" if len(lines) <= 12 else " (and %d more)" % (len(lines) - 12)
    return (" Your tool list may still show the old descriptions; what changed: " + "; ".join(lines[:12]) + more +
            ". Call them with these arguments even if the list does not show them (ksp_status gives mcp_hash).")


def public_tools():
    return [{k: v for k, v in t.items() if not k.startswith("_")} for t in TOOLS]


def call_tool(name, arguments):
    for t in TOOLS:
        if t["name"] == name:
            arguments = arguments or {}
            # Say plainly what is wrong with the arguments; models (small ones above all) recover from that.
            accepted = t["inputSchema"].get("properties", {})
            missing = [k for k in t["inputSchema"].get("required", []) if arguments.get(k) is None]
            unknown = [k for k in arguments if k not in accepted]
            # FORK: cs23 -- F65: a value outside an argument's
            # list is refused here, for every tool; ksp_vessels sent any action it did not know to switch_vessel
            off_list = ["%s=%s (one of: %s)" % (k, arguments[k], ", ".join(accepted[k]["enum"]))
                        for k in arguments if k in accepted and "enum" in accepted[k]
                        and arguments[k] is not None and arguments[k] not in accepted[k]["enum"]]
            if missing or unknown or off_list:
                problem = []
                if missing:
                    problem.append("missing: " + ", ".join(missing))
                if unknown:
                    problem.append("not an argument of this tool: " + ", ".join(unknown))
                if off_list:
                    problem.append("not a value it takes: " + "; ".join(off_list))
                return {"content": text("%s cannot run (%s). It takes: %s." % (name, "; ".join(problem), ", ".join(accepted) or "no arguments")), "isError": True}
            mark = work_mark(name, True)
            try:
                content, failed = t["_fn"](arguments), False
            except BridgeError as e:
                content, failed = text(str(e)), True
            except Exception as e:  # never let one bad call take the server down
                work_mark(name, False, mark)
                return {"content": text("Internal error in the KSP bridge server: %s: %s" % (type(e).__name__, e)), "isError": True}
            work_mark(name, False, mark)
            # Whatever the player has typed to the model in the game meanwhile goes on the end of what it reads next,
            # and so does word that a line to the player is due.
            if name not in NO_CHAT_AFTER:
                said, talk = chat_look()
                if said:
                    content = list(content) + text(PLAYER_SAID + json.dumps(said, indent=1))
                elif talk.get("say_now") and name not in NOT_WORK and not AUTOMATED:  # FORK: cs52 (no watcher to talk to)
                    content = list(content) + text(SAY_NOW % (talk.get("why") or "", int(round(float(talk.get("every_s") or 20)))))
            # FORK: cs33 -- the server chat's new lines, after any tool
            server_chat = take_server_chat()
            if server_chat:
                content = list(content) + text(SERVER_CHAT_SAID + json.dumps(server_chat, indent=1))
            return {"content": content, "isError": failed}
    return {"content": text("Unknown tool: %s" % name), "isError": True}


def background_wait_hint():
    """Command line that waits without any call limit, for agents that can run shell commands in the background."""
    return '"%s" "%s" wait \'{"program_done": true}\' 3600' % (sys.executable, os.path.abspath(__file__))


VOICE_NOTES = """
The ship's voice (ksp_voice)
- If the player asks for the ship to talk, or mentions the voice edition: ksp_voice on. The ship's computer
  then announces events by itself; add ksp_voice say for what only you know (the plan, your answer, a
  choice you made). Keep it short and plain; it is heard, not read.
- If the player wants to give orders by voice: loop on ksp_voice listen. Each time it returns their words,
  carry them out, report with ksp_voice say, and listen again. Stop looping when they say so.
- While the ship's voice is in use, a ksp_chat reply is spoken as well as shown: do not say the same
  line again with ksp_voice say."""


def instructions():
    return INSTRUCTIONS + (VOICE_NOTES if VOICE_EDITION else "") + "\n\n" + OVERSIGHT_LINE + "\n\n" + (  # FORK: cs52
        "Long waits\n"
        "- A flight takes minutes; one tool call may not be allowed to. Three things make that a non-issue:\n"
        "  1. ksp_flight_plan runs a whole list of steps inside the game from a single call.\n"
        "  2. ksp_wait accepts long timeouts and returns \"timeout\" when this client's measured call budget ends;\n"
        "     just call it again (events are never lost between calls). ksp_call_limit shows or measures the budget.\n"
        "  3. If you have a shell tool that can run a command in the background and tell you when it exits, run\n"
        "       " + background_wait_hint() + "\n"
        "     there instead of polling (the JSON is the same 'until' object ksp_wait takes, the number is the\n"
        "     maximum seconds). It prints the result and exits when the condition is met.")


class Server:
    """JSON-RPC over stdio. Tool calls run on worker threads so a long wait never blocks cancellation or other calls."""

    def __init__(self, stdin=None, stdout=None):
        self.stdin = stdin or sys.stdin
        self.stdout = stdout or sys.stdout
        self.out_lock = threading.Lock()
        self.inflight = {}
        self.inflight_lock = threading.Lock()
        self.decorate = None  # FORK: cs47 -- the launcher's note on a tool result

    def send(self, message):
        data = json.dumps(message, ensure_ascii=False) + "\n"
        with self.out_lock:
            try:
                self.stdout.write(data)
                self.stdout.flush()
            except (OSError, ValueError):
                pass

    def handle_simple(self, message):
        method = message.get("method")
        params = message.get("params") or {}
        if method == "initialize":
            LIMITS.set_client(params.get("clientInfo"))
            wanted = params.get("protocolVersion")
            return {
                "protocolVersion": wanted if wanted in PROTOCOL_VERSIONS else PROTOCOL_VERSIONS[0],
                "capabilities": {"tools": {"listChanged": False}},
                "serverInfo": {"name": SERVER_NAME, "title": "KSP AI Bridge", "version": SERVER_VERSION},
                "instructions": instructions(),
            }
        if method == "ping":
            return {}
        if method == "tools/list":
            return {"tools": public_tools()}
        if method == "resources/list":
            return {"resources": []}
        if method == "resources/templates/list":
            return {"resourceTemplates": []}
        if method == "prompts/list":
            return {"prompts": []}
        raise LookupError(method)

    def notification(self, message):
        if message.get("method") != "notifications/cancelled":
            return
        request_id = (message.get("params") or {}).get("requestId")
        with self.inflight_lock:
            c = self.inflight.get(request_id)
        if c is None:
            return
        # The client gave up on this call: that is a direct measurement of its limit.
        if c.elapsed() > 20:
            LIMITS.record_cut(c.elapsed(), "client sent a cancellation")
        c.cancelled.set()

    def note_overlap(self):
        """A new call arriving while an over-long one is still open means the client stopped waiting for it."""
        with self.inflight_lock:
            stale = [c for c in self.inflight.values() if c.exploring and c.elapsed() > LIMITS.proven() + 5 and not c.cancelled.is_set()]
        for c in stale:
            LIMITS.record_cut(max(SAFE_CALL_S, c.elapsed() - 3.0), "a new call arrived while this one was still open")
            c.cancelled.set()

    def run_tool(self, message):
        params = message.get("params") or {}
        token = (params.get("_meta") or {}).get("progressToken")
        c = CallContext(self, message["id"], token, params.get("name"))
        with self.inflight_lock:
            self.inflight[message["id"]] = c
        _local.ctx = c
        try:
            result = call_tool(params.get("name"), params.get("arguments"))
        finally:
            with self.inflight_lock:
                self.inflight.pop(message["id"], None)
        if c.cancelled.is_set():
            return  # nobody is listening for this answer any more
        if not result.get("isError") and c.elapsed() > SAFE_CALL_S:
            LIMITS.record_ok(c.elapsed())
        if self.decorate is not None:
            result = self.decorate(result)
        self.send({"jsonrpc": "2.0", "id": message["id"], "result": result})

    # FORK: cs47 -- one parsed message; serve() and ksp_mcp_launcher.py call it
    def handle_message(self, message):
        if "id" not in message:
            self.notification(message)
            return
        if "method" not in message:
            return  # a response to something we never asked
        if message.get("method") == "tools/call":
            self.note_overlap()
            threading.Thread(target=self.run_tool, args=(message,), daemon=True).start()
            return
        try:
            reply = {"jsonrpc": "2.0", "id": message["id"], "result": self.handle_simple(message)}
        except LookupError:
            reply = {"jsonrpc": "2.0", "id": message["id"], "error": {"code": -32601, "message": "Method not found: %s" % message.get("method")}}
        except Exception as e:
            reply = {"jsonrpc": "2.0", "id": message["id"], "error": {"code": -32603, "message": "%s: %s" % (type(e).__name__, e)}}
        self.send(reply)

    def serve(self):
        for line in self.stdin:
            line = line.strip()
            if not line:
                continue
            try:
                message = json.loads(line)
            except ValueError:
                self.send({"jsonrpc": "2.0", "id": None, "error": {"code": -32700, "message": "Parse error"}})
                continue
            if not isinstance(message, dict):
                continue
            self.handle_message(message)
        # stdin closed: let calls that are still running answer (matters when requests are piped in), then leave
        deadline = time.time() + LIMITS.budget() + 10
        while time.time() < deadline:
            with self.inflight_lock:
                if not self.inflight:
                    break
            time.sleep(0.05)


# FORK: cs47 -- what ksp_mcp_launcher.py calls around a reload
def shutdown():
    """Stop what this copy started (the still-here beat, the ship's voice and its worker processes), before a newer
    copy takes over or the server ends. Returns what the next copy should take up again."""
    STILL_HERE_STOP.set()
    carry = {}
    voice = _VOICE["module"]
    if voice is not None and hasattr(voice, "shutdown"):
        try:
            carry["voice"] = voice.shutdown()
        except Exception:
            pass
    return carry


def resume(carry):
    """Take up what the copy before this one had running (the ship's narration), after a reload."""
    try:
        if VOICE_EDITION and ((carry or {}).get("voice") or {}).get("narrating"):
            voice_module().narration(True)
    except Exception:
        pass


def cli_wait(argv):
    """ksp_mcp.py wait '<until json>' [max seconds]: block until a condition holds. No call limit applies here."""
    until = json.loads(argv[2]) if len(argv) > 2 and argv[2].strip() else {}
    max_s = float(argv[3]) if len(argv) > 3 else 3600.0
    stop_on_event = False
    if isinstance(until, dict) and "stop_on_event" in until:
        stop_on_event = bool(until.pop("stop_on_event"))
    started = time.time()
    events = []
    result = {}
    failures = 0
    while time.time() - started < max_s:
        try:
            result = wait_in_game(until or None, min(600.0, max_s - (time.time() - started)), stop_on_event)
            failures = 0
        except BridgeError as e:
            failures += 1
            if failures >= 5:
                print(json.dumps({"stopped_because": "lost contact with KSP", "error": str(e), "events": events}, ensure_ascii=False))
                return 1
            time.sleep(5)
            continue
        events.extend(result.get("events") or [])
        if result.get("stopped_because") != "timeout":
            break
    else:
        result["stopped_because"] = "gave up after %d s" % max_s
    if events:
        result["events"] = events[-60:]
    result["waited_real_s"] = round(time.time() - started, 1)
    print(json.dumps(result, ensure_ascii=False))
    return 0


def main(argv):
    if len(argv) >= 2 and argv[1] == "tools":
        for t in public_tools():
            print("%-18s %s" % (t["name"], t["description"][:110]))
        return 0
    if len(argv) >= 2 and argv[1] == "wait":
        return cli_wait(argv)
    if len(argv) >= 3 and argv[1] == "call":
        params = json.loads(argv[3]) if len(argv) > 3 else {}
        try:
            result = rpc(argv[2], params, timeout=float(argv[4]) if len(argv) > 4 else 45)
        except BridgeError as e:
            print("error:", e, file=sys.stderr)
            return 1
        if isinstance(result, dict) and "base64" in result:
            path = os.environ.get("SHOT", "ksp_screenshot.jpg")
            with open(path, "wb") as f:
                f.write(base64.b64decode(result.pop("base64")))
            result["saved"] = path
        print(json.dumps(result, indent=1, ensure_ascii=False))
        return 0
    # MCP speaks UTF-8. Python opens a pipe in the system's code page (cp1252 on most Windows), where any other
    # character would fail to be written and the client would wait for that answer for ever.
    for stream in (sys.stdin, sys.stdout):
        if hasattr(stream, "reconfigure") and (stream.encoding or "").lower().replace("-", "") != "utf8":
            stream.reconfigure(encoding="utf-8")
    # FORK: cs08 -- an AI is still here, about once a minute
    start_still_here()
    Server().serve()
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
