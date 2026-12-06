#!/usr/bin/env python3
#=====================================================================================\
# Project: KSP AI Bridge (fork)
#    Repo: ksp-ai-bridge
#    File: mcp/ksp_mcp_launcher.py
# Version: 1.0.0
# Changed: 2026-12-06 01:56:13 PM PST
#+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
# Notes:
#   The fixed MCP server a Claude session starts (change set cs47,
#   CustomCodeDoc/change-sets/cs47-mcp-launcher.md). It holds the session (stdin and
#   stdout, the initialize handshake) and runs the real tool code, ksp_mcp.py, taken
#   from the game's own folder:
#     <KSP_DIR>/GameData/AIBridge/mcp/ksp_mcp.py      when that file exists
#     ksp_mcp.py beside this launcher                  otherwise (the fallback)
#   Before a tools/list or tools/call (at most once every 2 s) it looks at that file's
#   time and size, and on a change its SHA-256. A new release is loaded in place: the
#   old copy's shutdown() stops its voice workers and its still-here beat, the new copy
#   takes over, and the client is sent notifications/tools/list_changed. A file that
#   does not load (half copied, a syntax error, an import error) leaves the old copy
#   serving, and the next tool result says why. A reload never ends the server.
#
#   Standing rules:
#   - Local only: stdin, stdout, and what ksp_mcp.py itself does (127.0.0.1 to the
#     bridge). No sockets, URLs or processes of its own.
#   - sys.dont_write_bytecode is set before any import: no __pycache__ is ever written
#     into GameData (KSP scans that folder).
#   - It never touches GameData/AIBridge/PluginData.
#   - Only a change to this file, or a client that ignores list_changed, needs /mcp.
#
#   Usage (.mcp.json, once per session):
#     "ksp": {"command": "python3",
#             "args": ["<path>/mcp/ksp_mcp_launcher.py"],
#             "env": {"KSP_DIR": "<the game folder>"}}
#-------------------------------------------------------------------------------------/
"""The fixed MCP server for KSP AI Bridge: loads ksp_mcp.py from the game's folder and reloads a new release."""
import sys

sys.dont_write_bytecode = True  # before any other import (no __pycache__ in GameData)

import hashlib  # noqa: E402
import json  # noqa: E402
import os  # noqa: E402
import threading  # noqa: E402
import time  # noqa: E402
import types  # noqa: E402

HERE = os.path.dirname(os.path.abspath(__file__))
SIBLINGS = ("ksp_mcp", "ksp_voice", "ksp_local", "voice_worker")   # loaded afresh with each release
CHECK_EVERY_S = 2.0      # look at the file at most this often
SETTLE_S = 1.0           # a file written less than this long ago may still be being copied: wait


def tool_list(module):
    """The tools a loaded copy offers: name -> (description, argument names), or {} when it cannot say."""
    try:
        tools = {}
        for t in getattr(module, "TOOLS", []):
            props = ((t.get("inputSchema") or {}).get("properties") or {})
            tools[t.get("name")] = (t.get("description") or "", props)
        return tools
    except Exception:
        return {}


def tool_changes(old_module, new_module):
    """What changed between two copies' tools, written for the model: this client may keep showing the old
    descriptions, so new tools and new arguments are spelled out here (FORK: cs47)."""
    old, new = tool_list(old_module), tool_list(new_module)
    if not new:
        return " Read the tool list again if a tool is missing or new."
    lines = []
    for name in sorted(set(new) - set(old)):
        lines.append("new tool %s (arguments: %s)" % (name, ", ".join(sorted(new[name][1])) or "none"))
    for name in sorted(set(old) - set(new)):
        lines.append("tool %s removed" % name)
    for name in sorted(set(old) & set(new)):
        (od, op), (nd, np) = old[name], new[name]
        added = sorted(set(np) - set(op))
        enums = []
        for arg in sorted(set(np) & set(op)):
            oe, ne = op[arg].get("enum"), np[arg].get("enum")
            if ne and oe != ne:
                more = [v for v in ne if v not in (oe or [])]
                if more: enums.append("%s now also takes %s" % (arg, ", ".join(map(str, more))))
        if added or enums:
            parts = []
            if added: parts.append("new arguments " + ", ".join(added))
            parts += enums
            lines.append("%s: %s" % (name, "; ".join(parts)))
        elif od != nd:
            lines.append("%s: its description changed" % name)
    if not lines:
        return " No tool or argument changed."
    shown = lines[:12]
    more = "" if len(lines) <= 12 else " (and %d more)" % (len(lines) - 12)
    return (" Your tool list may still show the old descriptions; what changed: " + "; ".join(shown) + more +
            ". Call them with these arguments even if the list does not show them (ksp_status gives mcp_hash).")


def changes_note(old_module, new_module):
    """The new copy writes the note when it can (describe_changes in ksp_mcp.py), so the note improves with a release
    and not only with a launcher change; this launcher's own tool_changes otherwise (FORK: cs47)."""
    try:
        fn = getattr(new_module, "describe_changes", None)
        if callable(fn):
            return fn(getattr(old_module, "TOOLS", []))
    except Exception as e:
        log("the new copy's describe_changes failed: %s: %s" % (type(e).__name__, e))
    return tool_changes(old_module, new_module)


def log(message):
    """One line for the client's MCP log (stderr); never fails."""
    try:
        sys.stderr.write("ksp_mcp_launcher: %s\n" % message)
        sys.stderr.flush()
    except (OSError, ValueError):
        pass


class Writer:
    """stdout shared by every loaded copy: one whole JSON line at a time."""

    def __init__(self, stream):
        self.stream = stream
        self.lock = threading.Lock()

    def write(self, data):
        with self.lock:
            try:
                self.stream.write(data)
                self.stream.flush()
            except (OSError, ValueError):
                pass

    def flush(self):
        pass


class Loaded:
    """One loaded copy of ksp_mcp.py and the Server object that answers for it."""

    def __init__(self, module, server, path, origin, sha, stamp):
        self.module = module
        self.server = server
        self.path = path
        self.origin = origin
        self.sha = sha
        self.stamp = stamp

    def short(self):
        return "%s (%s, %s)" % (getattr(self.module, "MCP_RELEASE", "?"), self.sha[:12], self.origin)


class Launcher:
    def __init__(self, stdin, stdout):
        self.stdin = stdin
        self.out = Writer(stdout)
        self.current = None
        self.retired = []          # older copies' servers, kept while their calls are still running
        self.init_message = None   # the client's initialize, given to each new copy (it learns the client's name)
        self.failed_sha = None
        self.last_check = 0.0
        self.count = 0
        self.notes = []
        self.notes_lock = threading.Lock()

    # ------------------------------------------------------------------ where the tool code is

    def game_dir(self):
        env = os.environ.get("KSP_DIR")
        if env:
            return os.path.expanduser(env)
        finder = getattr(self.current.module, "ksp_dir", None) if self.current else None
        try:
            return finder() if finder else None
        except Exception:
            return None

    def target(self):
        d = self.game_dir()
        if d:
            path = os.path.join(d, "GameData", "AIBridge", "mcp", "ksp_mcp.py")
            if os.path.isfile(path):
                return path, "game folder: " + path
        path = os.path.join(HERE, "ksp_mcp.py")
        return path, "launcher's folder (fallback): " + path

    # ------------------------------------------------------------------ loading

    def load(self, path, origin, data, stamp):
        """Run one copy of ksp_mcp.py under a private name; raises if it does not load or lacks what is needed."""
        code = compile(data, path, "exec")
        self.count += 1
        name = "_ksp_mcp_live_%d" % self.count
        saved_modules = {n: sys.modules.get(n) for n in SIBLINGS}
        saved_path = list(sys.path)
        old_dir = os.path.dirname(self.current.path) if self.current else None
        for n in SIBLINGS:
            sys.modules.pop(n, None)
        # (its helpers, ksp_voice above all, are imported from its own folder, never from an older one)
        sys.path[:] = [os.path.dirname(path)] + [p for p in sys.path if p not in (HERE, old_dir, os.path.dirname(path))]
        module = types.ModuleType(name)
        module.__file__ = path
        sys.modules[name] = module
        try:
            exec(code, module.__dict__)
            missing = [what for what, ok in (
                ("Server.handle_message", hasattr(getattr(module, "Server", None), "handle_message")),
                ("public_tools", callable(getattr(module, "public_tools", None))),
                ("TOOLS", bool(getattr(module, "TOOLS", None)))) if not ok]
            if missing:
                raise ImportError("it lacks " + ", ".join(missing) + " (not a release this launcher can run)")
            server = module.Server(stdin=None, stdout=self.out)
        except BaseException:
            sys.modules.pop(name, None)
            for n, m in saved_modules.items():
                if m is None:
                    sys.modules.pop(n, None)
                else:
                    sys.modules[n] = m
            sys.path[:] = saved_path
            raise
        server.decorate = self.decorate
        info = getattr(module, "MCP_LOADED", None)
        if isinstance(info, dict):
            info.update({"mcp_hash": hashlib.sha256(data).hexdigest()[:12], "mcp_from": origin,
                         "mcp_loaded": time.strftime("%Y-%m-%d %H:%M:%S %z")})
        if self.init_message is not None:
            try:
                server.handle_simple(self.init_message)   # (its own state only: the client's name; nothing is sent)
            except Exception:
                pass
        return Loaded(module, server, path, origin, hashlib.sha256(data).hexdigest(), stamp)

    def maybe_reload(self, force=False):
        """Load a new release if the file changed. Never raises."""
        try:
            self._maybe_reload(force)
        except Exception as e:  # never let a reload take the server down
            log("reload check failed: %s: %s" % (type(e).__name__, e))

    def _maybe_reload(self, force):
        now = time.time()
        if not force and now - self.last_check < CHECK_EVERY_S:
            return
        self.last_check = now
        path, origin = self.target()
        try:
            st = os.stat(path)
        except OSError:
            return
        stamp = (st.st_mtime_ns, st.st_size)
        cur = self.current
        if cur is not None and cur.path == path and cur.stamp == stamp:
            return
        if time.time() - st.st_mtime < SETTLE_S:
            self.last_check = 0.0   # look again at the next request
            return
        with open(path, "rb") as f:
            data = f.read()
        sha = hashlib.sha256(data).hexdigest()
        if cur is not None and cur.path == path and cur.sha == sha:
            cur.stamp = stamp       # touched, not changed
            return
        if sha == self.failed_sha:
            return
        try:
            new = self.load(path, origin, data, stamp)
        except KeyboardInterrupt:
            raise
        except BaseException as e:   # (SystemExit too: a copy that exits while loading is a copy that failed)
            self.failed_sha = sha
            why = "%s: %s" % (type(e).__name__, e)
            if len(why) > 300:
                why = why[:300] + "..."
            log("the new tool code did not load: " + why)
            if cur is not None:
                self.add_note("NOTE (KSP MCP launcher): a new release of the KSP tools was found at %s but did not load (%s). "
                              "This session goes on with the release loaded before, %s. Reinstall the release; no /mcp is needed."
                              % (path, why, cur.short()))
            return
        self.failed_sha = None
        self.current = new
        carry = None
        if cur is not None:
            try:
                if hasattr(cur.module, "shutdown"):
                    carry = cur.module.shutdown()
            except Exception as e:
                log("the old copy's shutdown failed: %s: %s" % (type(e).__name__, e))
            self.retired.append(cur.server)
            # FORK: cs47 -- a running session's client keeps the tool descriptions it had (a developer, 2026-12-06:
            # VS Code kept the old schema even after /mcp), so the note says what changed, arguments included
            self.add_note("NOTE (KSP MCP launcher): the KSP tools were reloaded with a new release, %s.%s"
                          % (new.short(), changes_note(cur.module, new.module)))
        try:
            if carry is not None and hasattr(new.module, "resume"):
                new.module.resume(carry)
            if hasattr(new.module, "start_still_here"):
                new.module.start_still_here()
        except Exception as e:
            log("starting the new copy's background work failed: %s: %s" % (type(e).__name__, e))
        log("loaded " + new.short())
        if cur is not None or self.init_message is not None:
            self.out.write(json.dumps({"jsonrpc": "2.0", "method": "notifications/tools/list_changed"}) + "\n")

    # ------------------------------------------------------------------ notes on tool results

    def add_note(self, note):
        with self.notes_lock:
            self.notes.append(note)

    def decorate(self, result):
        """Put the launcher's notes, if any, at the end of a tool result (called by the copy's Server)."""
        with self.notes_lock:
            notes, self.notes = self.notes, []
        if not notes or not isinstance(result, dict):
            return result
        result = dict(result)
        result["content"] = list(result.get("content") or []) + [{"type": "text", "text": n} for n in notes]
        return result

    # ------------------------------------------------------------------ the session

    def send(self, message):
        self.out.write(json.dumps(message, ensure_ascii=False) + "\n")

    def initialize(self, message):
        self.init_message = message
        if self.current is not None:
            result = self.current.server.handle_simple(message)
            version = "%s %s" % (getattr(self.current.module, "SERVER_VERSION", "?"), getattr(self.current.module, "MCP_RELEASE", ""))
        else:
            params = message.get("params") or {}
            result = {"protocolVersion": params.get("protocolVersion") or "2025-06-18",
                      "serverInfo": {"name": "ksp-ai-bridge", "title": "KSP AI Bridge"},
                      "instructions": "The KSP tools did not load; tools/call says why."}
            version = "?"
        result = dict(result)
        result["capabilities"] = dict(result.get("capabilities") or {}, tools={"listChanged": True})
        result["serverInfo"] = dict(result.get("serverInfo") or {}, version=version.strip() + " (launcher)")
        return result

    def without_tools(self, message):
        """Answers while no copy of the tool code has loaded at all."""
        method = message.get("method")
        if method == "tools/list":
            return {"tools": []}
        if method == "tools/call":
            with self.notes_lock:
                notes, self.notes = self.notes, []
            path, _ = self.target()
            return {"content": [{"type": "text", "text": "The KSP tools did not load from %s. %s" % (path, " ".join(notes))}], "isError": True}
        if method == "ping":
            return {}
        raise LookupError(method)

    def handle(self, message):
        method = message.get("method")
        if "id" not in message:
            servers = ([self.current.server] if self.current else []) + self.retired
            for s in (servers if method == "notifications/cancelled" else servers[:1]):
                s.notification(message)
            return
        if method == "initialize":
            self.send({"jsonrpc": "2.0", "id": message["id"], "result": self.initialize(message)})
            return
        if method in ("tools/list", "tools/call"):
            self.maybe_reload()
        if self.current is not None:
            self.current.server.handle_message(message)
            return
        if "method" not in message:
            return
        try:
            self.send({"jsonrpc": "2.0", "id": message["id"], "result": self.without_tools(message)})
        except LookupError:
            self.send({"jsonrpc": "2.0", "id": message["id"], "error": {"code": -32601, "message": "Method not found: %s" % method}})

    def prune(self):
        keep = []
        for s in self.retired:
            with s.inflight_lock:
                if s.inflight:
                    keep.append(s)
        self.retired = keep

    def serve(self):
        self.maybe_reload(force=True)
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
            try:
                self.handle(message)
            except Exception as e:
                log("error on %s: %s: %s" % (message.get("method"), type(e).__name__, e))
                if "id" in message and "method" in message:
                    self.send({"jsonrpc": "2.0", "id": message["id"], "error": {"code": -32603, "message": "%s: %s" % (type(e).__name__, e)}})
            self.prune()
        # stdin closed: let calls still running answer (as ksp_mcp.py's own serve() does), then stop the copy's workers
        budget = 60.0
        try:
            budget = float(self.current.module.LIMITS.budget()) + 10 if self.current else 0.0
        except Exception:
            pass
        deadline = time.time() + budget
        while time.time() < deadline:
            self.prune()
            busy = bool(self.retired)
            if self.current is not None:
                with self.current.server.inflight_lock:
                    busy = busy or bool(self.current.server.inflight)
            if not busy:
                break
            time.sleep(0.05)
        if self.current is not None and hasattr(self.current.module, "shutdown"):
            try:
                self.current.module.shutdown()
            except Exception:
                pass


def main():
    # MCP speaks UTF-8, whatever the system's code page (as ksp_mcp.py's main()).
    for stream in (sys.stdin, sys.stdout):
        if hasattr(stream, "reconfigure") and (stream.encoding or "").lower().replace("-", "") != "utf8":
            stream.reconfigure(encoding="utf-8")
    Launcher(sys.stdin, sys.stdout).serve()
    return 0


if __name__ == "__main__":
    sys.exit(main())
#=====================================================================================\
# Change Log (oldest first; add new entries at the end)
#+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
# 2026-12-06 - 1.0.0: First version, r2 plan A9 (the owner: end the .mcp.json edit and /mcp
#              at every bridge release; the tool code comes from the game's folder).
#-------------------------------------------------------------------------------------/
