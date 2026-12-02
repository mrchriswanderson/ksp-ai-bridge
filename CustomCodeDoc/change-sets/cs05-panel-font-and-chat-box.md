---
name: cs05-panel-font-and-chat-box
description: Change set cs05 -- the AI panel's font and its chat box. An "Aa" button in the panel opens a picker for the panel's font (the game's own, or one of this computer's) and how much bigger the conversation and the box are, kept between games; the box the player types into is as wide as the panel, wraps, grows with the text, and takes Shift+Enter for a new line; a command, panel_look, does the same from outside. Why, the design, how it was tried, and how to keep it through an upstream merge.
metadata:
  status: current
  owner: Chris
  written: 2026-12-02
---

# cs05 -- The panel's font and its chat box

**What this is.** The record of our change to the AI panel in the game: a font picker, and a chat box that is
easier to write in. Why, what it changes, how it was tried, how to keep it through an upstream merge, and what
retires it.

| | |
| --- | --- |
| **Change set** | `cs05` |
| **Status** | `IN PROGRESS` |
| **Touches** | `src/AIBridge/Core/PanelLook.cs` (new, ours); `src/AIBridge/Core/BridgeHost.cs` (upstream's panel: 5 markers); `src/AIBridge/Api/Registry.cs` (1 marker, 1 line); `CustomCodeBuildScripts/bridge_check.py` 1.2.0 |
| **Upstream** | To offer as a pull request once tried, on Chris's yes (style-guide sec. 7): the panel is upstream's, and a box that wraps would help every player |
| **Related** | [cs04](cs04-input-locks-and-game-log.md) (made at the same time); style-guide sec. 4 and sec. 8.1 |

## 1. Why (Chris, 2026-12-02)

Chris: "Can we add a pick font option and add that as CS05 for the AI Menu, also make it a bit easier to edit in the
chat window as it does not have a very big area and does not wrap around when typing." The box was one line, 170
of the panel's 268 points wide, with Ask and Tell beside it, and held 400 characters on that one line; every size
in the panel is fixed in its text (`<size=10>`, `<size=11>`).

## 2. What it changes

### 2.1 `src/AIBridge/Core/PanelLook.cs` (new)

- **The font:** the game's own, or one of this computer's (Unity's `Font.CreateDynamicFontFromOSFont`, so the text
  stays sharp at any size). The picker steps through the game's font and those of a short list this computer has
  (Arial, Helvetica, Verdana, Tahoma, Trebuchet MS, Segoe UI, Calibri, Georgia, Menlo, Consolas, Courier New, DejaVu
  Sans, Liberation Sans, Noto Sans); `panel_look` takes any installed font by name. It is the font of all the
  panel's text.
- **The size:** "Text size", from -2 to +8 steps of one point, on the conversation, the note under it and the box.
  The panel's status lines keep their sizes (fewer of upstream's lines changed).
- **Kept** in `PluginData/panel_look.txt` (`<font>|<steps>`), as the panel keeps its other settings (`panel.txt`,
  `talk.txt`).
- **`panel_look`**, a command: with nothing, says the font, the steps and the fonts offered (read-only); with `font`
  and/or `bigger`, sets them. Always allowed: it changes only the panel.

### 2.2 `src/AIBridge/Core/BridgeHost.cs` (upstream's panel; 5 markers)

| Marker | Change |
| --- | --- |
| the panel's font | `PanelLook.ApplyFont(RichLabel)` as the window is drawn |
| the "Aa" button | Beside the panel's `-` and `x`; opens and closes the picker |
| the font picker | Under the panel's heading when open: Font `<` name `>`, Text size `-` steps `+` |
| the conversation's sizes | The conversation's lines and the waiting note take `PanelLook.Tag(10)` / `Tag(11)` in place of `<size=10>` / `<size=11>` |
| the box | A text area as wide as the panel, wrapping, at least two and a half lines high and growing with the text, in the chosen font and size, up to 600 characters (what the chat keeps, `ChatApi.Said`); Enter sends as before, **Shift+Enter starts a new line**; the hint says so; Ask and Tell on a row of their own below it |

### 2.3 `src/AIBridge/Api/Registry.cs`

One line, `PanelLook.Register();`, under a `// FORK: cs05` marker.

## 3. How it was tried

Plan (layers as cs03 sec. 3.1):

1. `./build.sh check`; `bridge_check.py --offline` (the markers).
2. Into the game with the hot-swap that takes cs03 and cs04 (Chris's word, form `Mac-1202-584b` question 6).
3. In the panel: "Aa" opens the picker; each font in turn; the size up to +8 and down to -2; the panel's height
   follows; the choice still there after a hot reload (the file).
4. The box: a long message wraps and the box grows; Shift+Enter makes a new line; Enter sends; Escape leaves the box;
   the keys typed do not reach the game (the `M` key does not open the map).
5. `panel_look` read-only in `bridge_check.py`; `panel_look font: "Menlo"` from outside, and an unknown font refused.

Results:

| Step | Result |
| --- | --- |
| Before | Read from Unity's libraries (cs03's probe): `Font.GetOSInstalledFontNames`, `Font.CreateDynamicFontFromOSFont(string, int)`, `GUIStyle.font`, `wordWrap`, `fontSize` |
| 2, 3 | Into the game with cs03 (2026-12-02, about 11:34 AM, the new install at `~/Projects/SourceCode-Personal/KSP`, at the main menu, no flight, no playing session). A screenshot at the main menu: the "Aa" button beside `-` and `x`; the box two lines high and as wide as the panel, its hint wrapping ("Enter sends; Shift+Enter, a new line"); Ask and Tell below it. `panel_look`: font `game`, then `bigger: 2` (Chris trying the size). **Found:** only Helvetica and Menlo of the offered fonts were there: Unity lists only the Mac's main font folder (`/System/Library/Fonts`), and Arial, Verdana, Georgia, Tahoma, Trebuchet MS and Courier New are in its `Supplemental` folder. **Chris:** "the font is for the whole window" (the size, too, not only the conversation), and "can we create a resizable window?" |
| 1 | `./build.sh check`: `ok: compiles`, both variants, at the first try. `bridge_check.py` 1.2.0 `--offline`: PASS 7 (cs05 markers 6 of 6), FAIL 0 |

## 4. After an upstream merge

- `PanelLook.cs` is ours: check it still compiles.
- `BridgeHost.cs` is upstream's panel, and upstream changes it often: check each of the five `FORK: cs05` markers is
  still there with its change (`grep -n 'FORK: cs05' src/AIBridge/Core/BridgeHost.cs src/AIBridge/Api/Registry.cs`:
  6 markers), and put back by hand what a merge took out (sec. 2.2 says what each one is).
- If upstream changes the box or the panel's sizes itself, compare, and keep only what it does not cover.

## 5. What retires it

Upstream taking it, from our pull request or in its own way. Then the markers go, `PanelLook.cs` is deleted, and the
register says `RETIRED`.

## History

| When | What |
| --- | --- |
| 2026-12-02 | Written, with the code (Chris: "Can we add a pick font option and add that as CS05 for the AI Menu"). |
