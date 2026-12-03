---
name: cs08-ai-still-here
description: Change set cs08 -- an AI still here. While an AI's session is open its MCP server tells the game about once a minute (chat_here), so the AI panel can tell a quiet AI (grey, idle) from none (red, no AI connected); the bridge does not count it among the commands. Why, the design, how it was tried, and how to keep it through an upstream merge.
metadata:
  status: current
  owner: Chris
  written: 2026-12-02
---

# cs08 -- An AI still here

**What this is.** The record of our change that has an AI's MCP server say, about once a minute while its session is
open, that the AI is still there, so that the panel's status (cs07) means what it says: why, what it changes, how it
was tried, how to keep it through an upstream merge, and what retires it.

| | |
| --- | --- |
| **Change set** | `cs08` |
| **Status** | `IN PROGRESS` |
| **Touches** | `mcp/ksp_mcp.py` (upstream's MCP server: 2 markers); `src/AIBridge/Core/BridgeHost.cs` (1 marker: not counted); `src/AIBridge/Api/Registry.cs` (1 marker); `src/AIBridge/Core/AiStatus.cs` (ours, cs07) |
| **Upstream** | To offer with cs07 once tried: the same question ("is an AI there?") is upstream's too |
| **Related** | [cs07](cs07-ai-status-colors.md) (the status this feeds) |

## 1. Why (2026-12-02)

The bridge knows an AI only by its commands. A Claude session that is open but quiet (thinking, or waiting for Chris in
its own window) sent nothing, so the panel went grey after 30 s and red after 5 minutes: "No AI connected" while one
was. The playing session found it first, when Chris asked in the panel "How do we connect?" and its answer came minutes
later. Chris (form `Mac-1202-8eab`, answer 2): **Yes** to a "still here" signal, so that grey means "AI session open
but quiet" and red means "no AI session open".

## 2. What it changes

- **`mcp/ksp_mcp.py`**, 2 markers: `start_still_here()` starts a background thread when the server starts, which calls
  `chat_here` every 60 s; it never fails a tool and never prints (no game, an older bridge: ignored).
- **`AiStatus.cs`** (cs07's file, our code): the command `chat_here` (always allowed, changes nothing in the game)
  notes the time; `Present` is true while it came in the last 150 s (or the AI was seen in the last 5 minutes, the rule
  for an MCP server without it); grey then, red otherwise.
- **`BridgeHost.cs`**, 1 marker: `chat_here` is not counted in the panel's "N Commands".
- **`Registry.cs`**, 1 marker: `AiStatus.Register()`.
- **A session's MCP server sends it only once restarted** with this code (a new chat, or `/mcp` reconnect).

## 3. How it was tried

1. `./build.sh check`; `bridge_check.py` 1.5.0 `--offline` (cs08 markers 4 of 4); `mcp/ksp_mcp.py` compiles.
2. In the game, after the playing session's MCP server restarts: the panel stays grey ("AI idle") with that session
   open and quiet past 5 minutes; red within about 2.5 minutes of its closing; the command count does not grow by one a
   minute.

| Step | Result |
| --- | --- |
| 1 | `./build.sh check`: `ok: compiles`. `bridge_check.py` 1.5.0 `--offline`: PASS 10, FAIL 0 |

## 4. After an upstream merge

- Check the markers: `grep -c 'FORK: cs08' mcp/ksp_mcp.py src/AIBridge/Core/BridgeHost.cs src/AIBridge/Api/Registry.cs`
  (2, 1, 1); `bridge_check.py --offline` counts them.
- If upstream adds its own sign of a connected AI, use it in `AiStatus.Present` and retire this.

## 5. What retires it

Upstream knowing by itself whether an AI's session is open (its own heartbeat, or a lasting connection).

## History

| When | What |
| --- | --- |
| 2026-12-02 | Written, with the code (Chris, form `Mac-1202-8eab` answer 2). |
