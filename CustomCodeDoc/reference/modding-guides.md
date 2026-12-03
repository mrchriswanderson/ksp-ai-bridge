---
name: modding-guides
description: The community's guides for KSP 1 mods (the KSPModdingWiki and the KSP1 Modding Bible), kept as a private copy in the sessions repository's kspmod/ -- what applies to the bridge, where the bridge follows them, and every place it goes outside them, each with the guide's address and the reason. Read before writing or reviewing plugin code.
metadata:
  status: current -- a living document; a row for each new difference
  owner: Chris
  written: 2026-12-03
---

# The modding guides, and where we go outside them

**What this is.** The rule for the community's KSP modding guides, and the register of every place the bridge's code
or our way of working differs from them, each with the guide page's address and why. Read it before writing or
reviewing plugin code ([style-guide](../style-guide.md) sec. 4.1).

**The rule** (Chris, 2026-12-03: "create the rule to review the moding guides in the folder
~/Projects/SourceCode-Personal/ksp-ai-bridge-sessions/kspmod and note the internet link if we go outside
the guide lines"):

1. Before writing or reviewing plugin code, check what the guides say about it.
2. Where the bridge goes outside them, add a row to sec. 3: what the guide says, with **the guide page's internet
   address**, what we do instead, why, and whose code it is (ours or upstream's).
3. A difference that is a bug is also a finding (`upstream-tracking.md`) and is fixed (style-guide sec. 2 item 3.1).

## 1. The guides

| Guide | What it covers | Where |
| --- | --- | --- |
| **KSPModdingWiki** (KSPModdingLibs, community, kept up to date) | Plugins: core concepts, the order the game calls a plugin's code, setting up a plugin on Windows and Linux, decompiling, tools, faster loading; links to the API reference, the debugging guide, Unity's and Microsoft's references | [github.com/KSPModdingLibs/KSPModdingWiki/wiki](https://github.com/KSPModdingLibs/KSPModdingWiki/wiki); a private copy in the sessions repository's `kspmod/kspmoddingwiki/` (13 pages, copied 2026-12-03 at its commit of 2026-08-31) |
| **KSP1 Modding Bible** (the-dev-hole, MIT) | Parts (Unity and PartTools, Blender, IVAs, fairings, balancing, part standards), shaders, a Kopernicus planet | [github.com/the-dev-hole/the_ksp_1_modding_bible/wiki](https://github.com/the-dev-hole/the_ksp_1_modding_bible/wiki); a private copy in `kspmod/ksp1-modding-bible/` (18 pages) |

The copies are the playing session's (its repository), kept in step by its `kspmod/kspmodding/sync.py` (`check`,
`update`); nothing is copied into this public repository (style-guide sec. 2 item 6). This page links to the guides
online. Beside them, in the same private folder:

- **The checklist**, `kspmod/kspmodding/README.md`: what the guides ask, item by item, each with its page: **P1 to
  P12** for plugin code, **A1 to A12** for parts. Go through it before writing or reviewing code; an item the bridge
  does not meet is a row in sec. 3 here (the "P" in each row's number says which).
- **The game's API reference** in Markdown, `kspmod/kspapidocs/` (4,286 type pages, from the
  [KSPDocsSite](https://kspmoddinglibs.github.io/KSPDocsSite/) copy of Squad's last reference, KSP 1.12.4). It is
  Squad's text: private only; here, link the site.

**What applies to the bridge:** the KSPModdingWiki's plugin pages. The Modding Bible is about parts, shaders and
planets, and the bridge adds none (its one plugin page is on compiling shaders), so nothing in it applies today.

## 2. Where the bridge follows them

Read 2026-12-03 against upstream's 0.11.0 and our change sets (the plugin review, form `Mac-1203-5b8f`).

| Guide | What it says | The bridge |
| --- | --- | --- |
| [KSP Core Concepts: KSPAddon](https://github.com/KSPModdingLibs/KSPModdingWiki/wiki/KSP-Core-Concepts#kspaddon) | An add-on that should outlive a scene change needs `DontDestroyOnLoad` | One add-on (`Bootstrap.cs`); `BridgeHost` calls it |
| [KSP Core Concepts: GameEvents](https://github.com/KSPModdingLibs/KSPModdingWiki/wiki/KSP-Core-Concepts#gameevents) | Remove a handler when its object is destroyed; no lambdas as handlers | 47 added, 47 removed, no lambdas; one exception in sec. 3 (F19) |
| [KSP Core Concepts: Vessel](https://github.com/KSPModdingLibs/KSPModdingWiki/wiki/KSP-Core-Concepts#vessel) | The active vessel "may be null in some cases" | 82 of 83 reads checked; one exception in sec. 3 (F18) |
| [KSP Core Concepts: VesselModule](https://github.com/KSPModdingLibs/KSPModdingWiki/wiki/KSP-Core-Concepts#vesselmodule) | Mind `Activation` and `ShouldBeActive` | No vessel modules |
| [Guides and Resources](https://github.com/KSPModdingLibs/KSPModdingWiki/wiki/Guides-and-Resources) (P1) | KSP 1.12 uses Unity 2019.4.18f1 LTS; .NET Framework 4.x, C# 9 | The game here runs 2019.4.18f1; the build compiles with C# 9 against the game's own `mscorlib` and Unity assemblies |
| [KSP Core Concepts: ConfigNode](https://github.com/KSPModdingLibs/KSPModdingWiki/wiki/KSP-Core-Concepts#confignode) (P8) | Change the game's or another mod's configs with ModuleManager patches, never by overwriting their files | The bridge writes no config of the game's or of any mod: only its own settings (`PluginData`) and files in the save's folder |

## 3. Where the bridge goes outside them

| # | The guide says | Address | What we do instead | Why | Whose |
| --- | --- | --- | --- | --- | --- |
| G1 (P1) | Build with Visual Studio (Windows) or the dotnet CLI (Linux) and **KSPBuildTools** (a NuGet package that finds the game's assemblies), a `net4.8` project, the output symlinked into `GameData` | [Windows](https://github.com/KSPModdingLibs/KSPModdingWiki/wiki/Creating-a-new-Plugin-Mod-on-Windows), [Linux](https://github.com/KSPModdingLibs/KSPModdingWiki/wiki/Creating-a-New-Plugin-on-Linux-in-2026), [KSPBuildTools](https://github.com/KSPModdingLibs/KSPBuildTools) | `build.sh` (`tools/build/common.sh`) runs the .NET SDK's own compiler (`csc`, `-nostdlib`, C# 9, as the Linux page's `LangVersion` 9) straight against the game's `Managed` folder, with no project file or package, and copies the result into `GameData` | Upstream's way; works on the Mac, for which the guides have no page; no package to fetch | Upstream's |
| G2 | For faster loading: delete folders of `GameData/Squad` (the KSPedia, flags, agencies ...) and install QuickStart, KSP Community Fixes and HotReload | [Speeding up KSP loading](https://github.com/KSPModdingLibs/KSPModdingWiki/wiki/Speeding-up-KSP-loading-for-faster-iteration) | None of it: upstream's own hot reload (`./build.sh dev`, the `DevLoader`) swaps the bridge in the running game | The one install is the playing session's career game, which needs those folders; a mod added there is a new dependency (only with Chris's word) | Ours (the way we work) |
| G3 (P7) | Per-save data in a `ScenarioModule`, its `[KSPField]`s saved in the save | [KSP Core Concepts: ScenarioModule](https://github.com/KSPModdingLibs/KSPModdingWiki/wiki/KSP-Core-Concepts#scenariomodule) | Files in the save's own folder (cs15 `SaveData.cs`: Realtime AI; cs17: the flight recorder), and settings for every game in `PluginData` (upstream's, as `talk.txt`) | Files the player and the AI can read, kept apart from `persistent.sfs`. **They do not roll back** with a quickload or a revert as the save does, so the code handles that itself (the recorder's revert, in the next build) | Ours (cs15, cs17); upstream's (`PluginData`) |
| G4 (P9) | A custom execution order is "usually not needed nor recommended" | [Execution order of plugins' code](https://github.com/KSPModdingLibs/KSPModdingWiki/wiki/Execution-order-of-plugins-code) | `DevFrameProbe` and `DevGee` set `DefaultExecutionOrder` (-32000 and 32000) | Dev builds only (`#if DEV`): they measure a frame from its first call to its last, the specific need the page allows | Upstream's |
| G5 (P3) | Remove every `GameEvents` handler when its object is destroyed | [KSP Core Concepts: GameEvents](https://github.com/KSPModdingLibs/KSPModdingWiki/wiki/KSP-Core-Concepts#gameevents) | `dev_mods_auto`'s handler (`GameApi.cs` about line 657) stays when the bridge itself unloads | A bug: F19, to be fixed in cs23 (form `Mac-1203-32a5`) | Upstream's |
| G6 (P4) | Check the active vessel for null | [KSP Core Concepts: Vessel](https://github.com/KSPModdingLibs/KSPModdingWiki/wiki/KSP-Core-Concepts#vessel) | An EVA command's reply reads its crew unchecked (`EvaApi.cs` about lines 39 and 356) | A bug: F18, to be tried in a flight and fixed in cs23 | Upstream's |
| G7 (P11) | Read the game's code by decompiling it (de4dot, ILSpy), which the page calls "technically against the Take2 EULA" | [Decompiling KSP](https://github.com/KSPModdingLibs/KSPModdingWiki/wiki/Decompiling-KSP) | The read-only probe (`CustomCodeBuildScripts/ksp-probe/`) reads the game's names and instructions with .NET's metadata reader, without decompiling, and nothing it prints is kept here | More careful than the guide; the licensing notes stay private (style-guide sec. 2 item 6) | Ours |
| G8 (P12) | To be installable by others: a CKAN entry and a `.version` file (Addon Version Checker) | [Guides and Resources](https://github.com/KSPModdingLibs/KSPModdingWiki/wiki/Guides-and-Resources) (the [CKAN spec](https://github.com/KSP-CKAN/CKAN/blob/master/Spec.md) and the [Addon Version Checker spec](https://github.com/linuxgurugamer/KSPAddonVersionChecker/blob/master/Documents/MiniAVC/README.md)) | Neither: upstream releases a zip on GitHub (`package.sh`), with `install.py` or `setup.sh` to put it in place and write the AI client's settings | Upstream's choice of how its mod is installed; not a bug. A suggestion it may want (an offer, not a fix: style-guide sec. 2 item 3.1) | Upstream's |

## History

| When | What |
| --- | --- |
| 2026-12-03 | The playing session's checklist (P1 to P12, A1 to A12) and the API reference in its `kspmod/` named (sec. 1); each G row tied to its P item; P1 and P8 met (sec. 2); G8, no CKAN entry or `.version` file (P12). |
| 2026-12-03 | Written (Chris: "create the rule to review the moding guides ... and note the internet link if we go outside the guide lines"), from the private copy in `kspmod/` and the plugin review (form `Mac-1203-5b8f`): the rule, the guides, sec. 2 (followed), sec. 3 G1 to G7. |
