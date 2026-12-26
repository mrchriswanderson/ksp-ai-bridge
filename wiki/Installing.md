# Installing

KSP AI Bridge has two parts:

- **The plugin**, which runs inside Kerbal Space Program: one folder, `GameData/AIBridge`, with one DLL (`AIBridge.dll`) and the parts and files it needs. The same folder works on a Mac, on Windows and on Linux: KSP loads it the same way everywhere.
- **The AI's tools**, a small Python program that your AI app (Claude, for example) starts when it connects. It talks to the plugin on your own computer only. It comes inside the same folder (`GameData/AIBridge/mcp`).

Installing means putting the folder into the game and telling your AI app where the tools are. Below is the standard way, by hand, step by step. An installer in the download can do the same for you (see [Or let the installer do it](#or-let-the-installer-do-it)).

## What you need first

| What | Why | How to get it, or check it |
| --- | --- | --- |
| Kerbal Space Program 1.12 (1.12.x) | The game the plugin runs in | Steam, GOG or the KSP Store; the version is shown at the bottom of the main menu |
| Python 3.8 or newer | Runs the AI's tools (the plugin itself needs no Python) | **Mac:** in Terminal, `python3 --version`; if it is missing, macOS offers to install it, or get it from [python.org](https://www.python.org/downloads/). **Windows:** install it from [python.org](https://www.python.org/downloads/), ticking "Add python.exe to PATH"; check with `py --version`. **Linux:** usually there already: `python3 --version` |
| An AI app that can use tools (MCP) | The AI that plays | [Claude](https://claude.ai/download) (the desktop app on Mac or Windows, or Claude Code); or a model on your own computer: [A model on your own computer](A-model-on-your-own-computer.md) |
| For multiplayer: this project's LunaMultiplayer | Playing on a server with others | [Installing it](https://github.com/mrchriswanderson/LunaMultiplayer/wiki/Installing-this-fork) |

## Which file to download

<!-- latest-downloads: filled in when the wiki is published, from the Releases page -->

There are two zips in each release. Most people want **KSP-AI-Bridge**: the mod and the AI's tools. **KSP-AI-Bridge-Voice** is the same plus the ship's voice and spoken commands, which need more setting up ([Voice edition](Voice-edition.md)). Every release, with its notes: [Releases](https://github.com/mrchriswanderson/ksp-ai-bridge/wiki/Releases).

## Install it by hand, step by step

1. **Quit KSP** if it is running.
2. **Download** the zip (above) and **unzip** it: on a Mac, double-click it; on Windows, right-click it and choose **Extract All**. You get a folder `KSP-AI-Bridge` with a `GameData` folder inside.
3. **Find your KSP folder.** In Steam: right-click Kerbal Space Program, then **Manage**, then **Browse local files**. It is the folder that holds `GameData` (on a Mac, `GameData` sits beside `KSP.app`). The usual places are:
   - Mac: `~/Library/Application Support/Steam/steamapps/common/Kerbal Space Program`
   - Windows: `C:\Program Files (x86)\Steam\steamapps\common\Kerbal Space Program`
   - Linux: `~/.local/share/Steam/steamapps/common/Kerbal Space Program`
4. **Copy the plugin into the game:** copy the folder `AIBridge` from the download's `GameData` into the game's `GameData`. You should then have `Kerbal Space Program/GameData/AIBridge/AIBridge.dll`, and not `GameData/GameData/...` or `AIBridge/AIBridge/...`.
5. **Start KSP.** When the main menu has loaded, a small **AI Bridge** panel appears, with the version in its title (for example "v0.11.1 r4-pre"). The plugin is in; the AI cannot reach it yet.
6. **Find two paths** for the next step:
   - **Your Python:** Mac and Linux, in a terminal: `which python3` (for example `/usr/bin/python3`). Windows: `py -c "import sys; print(sys.executable)"` (for example `C:\Users\you\AppData\Local\Programs\Python\Python312\python.exe`).
   - **The tools:** the file `GameData/AIBridge/mcp/ksp_mcp_launcher.py` inside your KSP folder.
7. **Tell Claude where the tools are.** In the Claude desktop app: **Settings**, the **Developer** tab, **Edit Config**. That opens the file `claude_desktop_config.json` (Mac: `~/Library/Application Support/Claude/`; Windows: `%APPDATA%\Claude\`). Add a `ksp` entry under `mcpServers`, with your two paths and your KSP folder, and save. On a Mac:

   ```json
   {
     "mcpServers": {
       "ksp": {
         "command": "/usr/bin/python3",
         "args": ["/Users/you/Library/Application Support/Steam/steamapps/common/Kerbal Space Program/GameData/AIBridge/mcp/ksp_mcp_launcher.py"],
         "env": {"KSP_DIR": "/Users/you/Library/Application Support/Steam/steamapps/common/Kerbal Space Program"}
       }
     }
   }
   ```

   On Windows every `\` in a path is written twice:

   ```json
   {
     "mcpServers": {
       "ksp": {
         "command": "C:\\Users\\you\\AppData\\Local\\Programs\\Python\\Python312\\python.exe",
         "args": ["C:\\Program Files (x86)\\Steam\\steamapps\\common\\Kerbal Space Program\\GameData\\AIBridge\\mcp\\ksp_mcp_launcher.py"],
         "env": {"KSP_DIR": "C:\\Program Files (x86)\\Steam\\steamapps\\common\\Kerbal Space Program"}
       }
     }
   }
   ```

   If the file already has other servers, add `"ksp": {...}` beside them inside `mcpServers`, with a comma between entries. The MCP project's guide shows the same steps with pictures: [Connect to local MCP servers](https://modelcontextprotocol.io/docs/develop/connect-local-servers).
8. **Quit Claude completely and open it again** (closing the window is not enough). Its tools list now includes `ksp`.
9. **Check that it works:** with KSP running, ask Claude in a new chat: "Call ksp_status and tell me the bridge release." The answer names the release (for example `r4`) and where the game is. Then ask it to fly something.

**With Claude Code** instead of the desktop app, step 7 is one command (Mac or Linux; on Windows use your paths): `claude mcp add --scope user --env KSP_DIR="/path/to/Kerbal Space Program" ksp -- python3 "/path/to/Kerbal Space Program/GameData/AIBridge/mcp/ksp_mcp_launcher.py"`. A server added this way has no time limit of its own; `MCP_TOOL_TIMEOUT` (milliseconds) sets one for all servers. Then open a **new** Claude Code session.

You can delete the downloaded folder afterwards: everything the game and Claude use is now in the game's `GameData/AIBridge`.

## Or let the installer do it

The download has an installer, `install.py`, that does step 4 for you and writes the settings for Claude Code. In a terminal opened in the unzipped folder: `python3 install.py` (on Windows, `py install.py`). It finds KSP in Steam's usual folders; for another place, give it: `python3 install.py "/path/to/Kerbal Space Program"` (or set `KSP_DIR`). It copies `GameData/AIBridge` into the game (keeping a `settings.cfg` you have changed), writes `.mcp.json` in the unzipped folder so a Claude Code session opened there finds the tools, and prints the `ksp` entry to add for the Claude desktop app (step 7, pointing to the unzipped folder: keep that folder if you use it). Then do steps 5, 8 and 9.

## Updating

Install the new release the same way, then restart KSP (the plugin is loaded once, when the game starts).

- **By hand:** copy the new `AIBridge` folder's contents over the old ones, so that the old folder's `PluginData` (the plugin's own settings and records) stays. On Windows, copying the folder onto the old one does this (choose **Replace the files**). On a Mac, the Finder's **Replace** would delete the old folder: copy the files and folders inside `AIBridge` instead, or hold the Option key while dragging and choose **Merge**.
- **The AI's tools** take up their new code by themselves, but an AI conversation that is already running keeps the tool descriptions and instructions it read when it began: new parameters and new advice in the tool text reach only a **new** conversation (reconnecting the tools in a running one was not enough in our tests). What a running conversation must know at once reaches it through tool results instead: `ksp_status` and the events that come back with each call.

## Removing it

Delete `GameData/AIBridge` from the game, and the `ksp` entry from Claude's settings (or `claude mcp remove ksp`).

## If something goes wrong

- **No AI Bridge panel in KSP:** the folder is not at `GameData/AIBridge` (look for a doubled `GameData/GameData` or `AIBridge/AIBridge`), or KSP was not restarted.
- **Claude has no `ksp` tools:** quit Claude completely and open it again; check the settings file is valid JSON (a missing comma, or a single `\` in a Windows path, breaks it).
- **"Kerbal Space Program was not found":** set `KSP_DIR` in the `ksp` entry to the folder that holds `GameData`.
- **"python3" or "py" not found:** install Python (above), then use the full path from step 6.
- **The Claude desktop app cuts a long tool call** at about a minute. Flight plans, and waits that return "call again", carry the longer jobs: [Jobs longer than one tool call](Jobs-longer-than-one-tool-call.md).

## From the source

For developers: `./setup.sh` in a clone of the repository builds the plugin and installs it (it also needs the .NET SDK, `brew install dotnet`). See [Developing](Developing.md).

**Any other MCP client:** the tools speak MCP over stdio: run `python3 GameData/AIBridge/mcp/ksp_mcp_launcher.py` (or `mcp/ksp_mcp.py` in a clone), with `KSP_DIR` set when the game is not in a usual place. The client gets the server's instructions and its tools. For a model on your own computer, see [A model on your own computer](A-model-on-your-own-computer.md).
