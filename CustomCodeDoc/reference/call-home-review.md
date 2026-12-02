---
name: call-home-review
description: Which parts of KSP AI Bridge (upstream's code at v0.11.0, and our own scripts) talk to anything off this computer, when, and to whom -- the plugin, the MCP server, the local-model client, the voice edition, the setup and build scripts. Reviewed 2026-12-01 by reading the code. Open it before trusting a new upstream release, or when asked "does it call home?".
metadata:
  status: current
  owner: Chris
  written: 2026-12-01
---

# Call-home review

**What this is.** A review, by reading the code, of every place where KSP AI Bridge opens a network connection or
starts a program that might: what it talks to, and whether that is on this computer. Chris asked on 2026-12-01: "Can
you check the code for any call back to a site?"

**What this is not.** Not a review of the game, Steam, Ollama, Claude Code or Claude desktop, or of the Python
libraries the voice edition installs: their own traffic is theirs. Not a watch of the live network either (no
traffic was captured).

| | |
| --- | --- |
| **Code reviewed** | Upstream `v0.11.0` (`1e730cd`): `src/` (C#), `mcp/`, `tools/`, `install.py`, `build.sh`, `setup.sh`, `package.sh`, `setup_voice.sh`, `setup_voice.ps1`, `tools/build/common.sh`; and ours, `CustomCodeBuildScripts/` |
| **How** | A search of all of it for network and process APIs (C#: `System.Net`, `HttpClient`, `WebClient`, `UnityWebRequest`, `WWW`, sockets, `Dns`, `Application.OpenURL`, `Process.Start`; Python: `urllib`, `http.client`, `socket`, `requests`, `webbrowser`, `subprocess`; scripts: `curl`, `wget`, `Invoke-WebRequest`, `pip`, `uv`, `git`), and for every URL in code; then each hit read in place |
| **Verdict** | **Nothing calls home while you play.** The plugin opens no outbound connection at all, and the MCP server talks only to the plugin on `127.0.0.1`. The only downloads are in the voice edition's setup, which you run yourself. |

## 1. While you play

| Part | What it connects to | Notes |
| --- | --- | --- |
| The plugin (`AIBridge.dll`) | **Nothing outbound.** It listens on `127.0.0.1` only (`IPAddress.Loopback`, `Core/HttpServer.cs`), the only C# file that uses `System.Net` | It refuses any request with an `Origin` header (a web page in a browser) and any `Host` header that is not local (DNS rebinding), and every command needs the token that changes at each game start. `GET /` and `/health` answer without the token, with the mod's name and version only. No `Process.Start`, no `Application.OpenURL`, no update check, no telemetry. |
| The development loader (`AIBridgeDev.dll`) | Nothing | Loads builds from `GameData/AIBridge/PluginData/dev/` on this disk. |
| The MCP server (`mcp/ksp_mcp.py`) | `http://127.0.0.1:<port>/rpc` and `/health`, the port and token read from `GameData/AIBridge/PluginData/bridge.json` | The only URLs in it. `ksp_start_game` runs `open .../KSP.app` (Mac), the game's own program on Windows and Linux. Python standard library only. |
| `tools/rpc`, `tools/mcp_call.py`, `tools/trace` | `127.0.0.1` (the plugin), or the MCP server started locally | |
| The AI itself | Claude Code or Claude desktop talk to Anthropic | That is the AI you chose, not the mod. |

## 2. Only if you use them

| Part | What it connects to | Notes |
| --- | --- | --- |
| A model on your own computer (`mcp/ksp_local.py`) | The model server you name: `http://localhost:11434` (Ollama) by default, or `--url` / `KSP_LOCAL_URL` | It sends the model the whole conversation, game state included. Pointed at a server elsewhere, that is where it goes. |
| The voice edition, speaking | Nothing: Kokoro runs from the model files on disk; or the system's voice (`say` on a Mac, PowerShell's speech on Windows, `espeak-ng` on Linux), played with `afplay` and the like | |
| The voice edition, listening | Nothing, normally: Whisper is loaded with `local_files_only=True` ("installed: no need to go online") | **If that load fails** (the model missing, or `KSP_WHISPER_MODEL` naming one not installed), `mcp/voice_worker.py` tries again without it, and faster-whisper then downloads the model from Hugging Face. |
| The voice edition's terminal listener with `--brain claude` | Runs `claude -p`, Claude Code, which talks to Anthropic | Only the `ksp` tools are allowed to it (`--allowedTools mcp__ksp`). |

## 3. When you set things up (you run these yourself)

| Script | Downloads | From |
| --- | --- | --- |
| `setup_voice.sh`, `setup_voice.ps1` | pip (upgraded), `kokoro-onnx>=0.6`, `faster-whisper>=1.1`, `sounddevice` and what they need, about 0.6 GB in all | PyPI |
| | The Kokoro model files (`kokoro-v1.0.int8.onnx`, `voices-v1.0.bin`) | GitHub, `thewh1teagle/kokoro-onnx` release `model-files-v1.1` |
| | The Whisper model `base.en` | Hugging Face, `Systran/faster-whisper-base.en` |
| | Python 3.12, only when no Python 3.10 to 3.13 is found and `uv` is there | `uv`'s own sources |
| `setup.sh`, `install.py`, `build.sh`, `package.sh` | Nothing | The build runs the compiler from the .NET SDK directly, with no package restore, and turns the SDK's telemetry off (`DOTNET_CLI_TELEMETRY_OPTOUT=1`, `tools/build/common.sh`). |

Of note: the voice packages are asked for as "this version or newer" (`>=`), pip upgrades itself, and the Kokoro model
files are used with no checksum, so two setups on different days can install different code. Recorded as
[`upstream-tracking`](../upstream-tracking.md) F03, for upstream (Chris, 2026-12-01).

## 4. Our own scripts

| Script | Connects to | When |
| --- | --- | --- |
| `CustomCodeBuildScripts/upstream-check.sh` | GitHub: `git ls-remote` of upstream, one public API call for its issues and pull requests | When run; read-only, no sign-in |
| `CustomCodeBuildScripts/wiki_sync.py` | GitHub: a shallow clone of upstream's wiki | When run; read-only, no sign-in |
| `CustomCodeBuildScripts/md_join.py` | Nothing | |

## 5. At each upstream merge

Run the same search on the new release's diff (`git diff <old tag> <new tag>`), and read every new hit. A new URL, a new
use of `System.Net` outside `HttpServer.cs`, `Application.OpenURL`, `Process.Start`, or a Python import of a network
library is a line in the merge's CHANGELOG entry and a question for Chris.

## History

| When | What |
| --- | --- |
| 2026-12-01 | Written (Chris: "Can you check the code for any call back to a site?"), on upstream `v0.11.0`. |
