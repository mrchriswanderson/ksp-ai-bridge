# Installing

**From a download** (the plugin is already built; needs KSP 1.12.x and Python 3.8+):

```bash
python3 install.py
```

That copies `GameData/AIBridge` into your KSP folder and writes `.mcp.json` so Claude finds the tools. If KSP is not in Steam's usual folder (a GOG copy, or a second copy for testing): `python3 install.py "/path/to/Kerbal Space Program"`, or set `KSP_DIR` to it; the path is then written into `.mcp.json` too, so the tools find that copy.

**From the source** (also needs the .NET SDK, `brew install dotnet`, to compile the plugin):

```bash
./setup.sh
```

Then:

1. Start (or restart) KSP. A small **AI Bridge** panel appears once the game has loaded.
2. Open a **new** Claude session in this folder and approve the `ksp` MCP server when asked.
3. Ask for something.

To use it from the regular Claude desktop chat instead, add the same `ksp` entry from `.mcp.json` to `~/Library/Application Support/Claude/claude_desktop_config.json` (on Windows, `%APPDATA%\Claude\claude_desktop_config.json`) and restart the app. That chat has been reported to cut a tool call at about a minute: flight plans, and waits that return "call again", carry the longer jobs ([Jobs longer than one tool call](Jobs-longer-than-one-tool-call.md)).

**Updating:** install the new release the same way, then restart KSP (the plugin is loaded once, when the game starts). The `ksp` tools take up their new code by themselves, but an AI conversation that is already running keeps the tool descriptions and instructions it read when it began: new parameters and new advice in the tool text reach only a **new** conversation (reconnecting the tools in a running one was not enough in our tests). What a running conversation must know at once reaches it through tool results instead: `ksp_status` and the events that come back with each call.

**Claude Code from any folder:** `claude mcp add --scope user --env KSP_DIR="/path/to/Kerbal Space Program" ksp -- python3 "/path/to/mcp/ksp_mcp.py"` (leave out `--env` when the game is in a usual place). A server added this way has no `timeout` of its own; `MCP_TOOL_TIMEOUT` (milliseconds) sets one for all servers.

**Any other MCP client:** the server speaks MCP over stdio: run `python3 mcp/ksp_mcp.py`, with `KSP_DIR` set when the game is not in a usual place. The client gets the server's instructions and its tools. For a model on your own computer, see [A model on your own computer](A-model-on-your-own-computer.md).
