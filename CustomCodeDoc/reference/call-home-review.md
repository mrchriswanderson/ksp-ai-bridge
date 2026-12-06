---
name: call-home-review
description: Which parts of KSP AI Bridge (upstream's code at v0.11.0, our change sets since, and our own scripts) talk to anything off this computer, when, and to whom -- the plugin, the MCP server, the local-model client, the voice edition, the setup and build scripts -- and what the game itself and the other mods in our games do (sec. 6). Reviewed 2026-12-01 by reading the code; again 2026-12-05 with the running games' open connections. Open it before trusting a new upstream release, or when asked "does it call home?".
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
| **Code reviewed** | Upstream `v0.11.0` (`1e730cd`): `src/` (C#), `mcp/`, `tools/`, `install.py`, `build.sh`, `setup.sh`, `package.sh`, `setup_voice.sh`, `setup_voice.ps1`, `tools/build/common.sh`; and ours, `CustomCodeBuildScripts/`. **Again 2026-12-05:** our change sets since (`git diff 1e730cd`, cs02 to cs37, working tree included); for sec. 6, the game's own code (`Assembly-CSharp.dll`, read with `ksp-probe`), its build settings, every mod DLL in our two games, and the connections the two running games held open |
| **How** | A search of all of it for network and process APIs (C#: `System.Net`, `HttpClient`, `WebClient`, `UnityWebRequest`, `WWW`, sockets, `Dns`, `Application.OpenURL`, `Process.Start`; Python: `urllib`, `http.client`, `socket`, `requests`, `webbrowser`, `subprocess`; scripts: `curl`, `wget`, `Invoke-WebRequest`, `pip`, `uv`, `git`), and for every URL in code; then each hit read in place |
| **Verdict** | **Nothing calls home while you play.** The plugin opens no outbound connection at all, and the MCP server talks only to the plugin on `127.0.0.1`. The only downloads are in the voice edition's setup, which you run yourself. **Checked again 2026-12-05:** still true of the bridge with our change sets. **But the game itself calls home**: KSP keeps a connection to Unity's analytics service open while it runs and sends it gameplay events (sec. 6). Not the bridge's doing, but it happens in every game we run. |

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
| `CustomCodeBuildScripts/md_join.py`, `kspedia_export.py` | Nothing | |
| `CustomCodeBuildScripts/bridge_check.py` | The plugin on `127.0.0.1`; runs `git` and the MCP server locally | When run |
| `CustomCodeBuildScripts/ksp-probe/` | Nothing: it reads the game's DLL from disk | When run |

## 5. At each upstream merge

Run the same search on the new release's diff (`git diff <old tag> <new tag>`), and read every new hit. A new URL, a new
use of `System.Net` outside `HttpServer.cs`, `Application.OpenURL`, `Process.Start`, or a Python import of a network
library is a line in the merge's CHANGELOG entry and a question for Chris.

## 6. The game itself, and the other mods in our games (checked 2026-12-05)

Outside the bridge, but in every game we run, and under the style guide's RULE 1 all the same.

**What was seen.** At 10:15 PM on 2026-12-05 each of the two running games (the main game and the second, both with
LMP and the bridge) held one HTTPS connection (TCP 443) open to the address that `cdp.cloud.unity3d.com` and
`api.uca.cloud.unity3d.com` resolve to: Unity's analytics service. Found with `lsof -P -i -a -p <pid>` and matched
with `dig`. Nothing else was open outbound; the bridge only listens (`localhost:5770`, `5771`).

| What | Where | When | Sends |
| --- | --- | --- | --- |
| **The game's analytics** (`AnalyticsUtil`, through Unity's `AnalyticsEvent.Custom`) | `Assembly-CSharp.dll`; `AnalyticsUtil.Initialize` is called from `HighLogic.Awake`, at every game start | As things happen: game start; a save created, resumed or closed; a vessel launched or docked; a tech node unlocked; a contract accepted, completed or cancelled; tutorials and missions; bodies and points of interest reached; asteroids and comets; use of the manoeuvre editor, altimeter and delta-v app; time spent in the editor and in flight; Steam Workshop errors | Each event's data, with Unity's own session and device statistics |
| **The opt-out** | PlayerPrefs `data.optOut` (`AnalyticsUtil.get_OptOutValue`) | -- | **Not checked before sending**: `LogCustomEvent` sends every event, and the value only goes out as a field of the game-start event. On this Mac the key is not set, the game's preferences hold a Unity cloud user ID (`unity.cloud_userid`), and `settings.cfg` has `SHOW_ANALYTICS_DIALOG = False` |
| Unity's crash reports (`UnityEngine.CrashReportingModule.dll`) | The engine; its address, `perf-events.cloud.unity3d.com`, is in the game's build settings (`globalgamemanagers`) with the analytics addresses | On an exception or a crash, if the game's build turned it on | Not seen; whether it is on cannot be read from the files |
| A version file | `https://www.kerbalspaceprogram.com/files/KSP_LATEST_VERSION.vrs`, in `Assembly-CSharp.dll` | Not traced; no connection to it was open | -- |
| Steam | `steam_api.bundle` | The GOG copy has no Steam client to talk to | -- |

**What can be done.** Documented, not acted on: Chris, 2026-12-05, "Document for now and let us move on". Nothing
in the games or on the Mac is changed; the options stay here for when he picks one up.

1. **A bridge change set** that switches Unity's analytics off as the plugin loads: `Analytics.enabled = false`,
   `Analytics.deviceStatsEnabled = false`, `Analytics.limitUserTracking = true`, `PerformanceReporting.enabled =
   false`, `CrashReportHandler.enableCaptureExceptions = false` (all in the game's Unity, 2019.4.18f1). It stops the
   events from then on; what Unity sends at the game's start, before mods load, still goes.
2. **Block Unity's four addresses on this Mac** (the hosts file, or a firewall rule): complete, and for every Unity
   game on the Mac; a change to the machine, so Chris's.
3. **The headless master KSP** (cs36) is on the internal Docker network `ksp-lmp-test`, which has no route out.
   **Confirmed 2026-12-05** by "KSP AI Bridge Developer2": no established connection; it listens only for the bridge
   on `127.0.0.1` and Docker's resolver; from its network, `cdp.cloud.unity3d.com` does not resolve and a public
   address is unreachable. So the game's analytics cannot leave it. The LMP servers there are also on Docker's
   default network (for their published ports), so they can reach out: KSP Co-op's start showed `lmp-F04`'s NAT check
   until `lmp-cs14` is in (the test and career servers run it since 2026-12-05). Taking them off that network stays
   for later (Chris, 2026-12-05: "No, we are OK for now. But let us document this and we will talk about firewalls
   for the docker container later"); Developer2 keeps the servers' own notes in its `reference/linux-lmp-servers.md`.

**The other mods in our games** (both games hold the same: `000_Harmony`, `AIBridge`, `LunaMultiplayer`, and the
game's `Squad` and `SquadExpansion`):

| Mod | Finding |
| --- | --- |
| LunaMultiplayer (client) | The LMP fork's own call-home review: an update check to GitHub at each start and Google's time server every 30 s, both open now |
| Harmony (`0Harmony.dll`, LMP's) | No address in it; it names `System.Net` and `ProcessStartInfo` (its bundled Mono.Cecil and MonoMod), not traced further; no connection of its own was open |
| LMP's .NET libraries (`System.Buffers` and the like) | No calls; their only addresses are Microsoft's signing certificates |
| Telemachus (our fork, cs26) | Not installed in either game. Its code opens no outbound connection: it listens for its web page (`HttpListener`), and its one `Application.OpenURL` opens that page in the player's browser on a click |

## History

| When | What |
| --- | --- |
| 2026-12-05 11:40 PM | Sec. 6 item 3: the Linux LMP servers keep their route out for now (Chris's words); lmp-cs14 on the test and career servers. |
| 2026-12-05 11:30 PM | Sec. 6: the options for the game's analytics documented and left for later (Chris: "Document for now and let us move on"). |
| 2026-12-05 | Checked again, with our change sets cs02 to cs37: the bridge still calls nothing; sec. 4 adds `bridge_check.py`, `ksp-probe` and `kspedia_export.py`. Sec. 6 (new): the game itself keeps a connection to Unity's analytics open and sends gameplay events whatever its opt-out says; Unity's crash reports are in the game, not seen in use; the other mods in our games. Three ways to stop the analytics, for Chris (Chris: "Can you verify the code for anything else like that, like a crash or anything"; the style guide's RULE 1, new the same day). |
| 2026-12-01 | Written (Chris: "Can you check the code for any call back to a site?"), on upstream `v0.11.0`. |
