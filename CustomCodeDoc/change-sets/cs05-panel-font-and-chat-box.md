---
name: cs05-panel-font-and-chat-box
description: Change set cs05 -- the AI panel's look and its chat box. An "Aa" button in the panel opens a picker for the panel's font (the game's own, or one of this computer's) and how much bigger all of its text is, kept between games; the panel can be resized from its bottom right corner, and with a height set the conversation scrolls in it, all of it kept; the box the player types into is as wide as the panel, wraps, grows with the text, and takes Shift+Enter for a new line; a command, panel_look, does the same from outside. Why, the design, how it was tried, and how to keep it through an upstream merge.
metadata:
  status: current
  owner: Chris
  written: 2026-12-02
---

# cs05 -- The panel's look and its chat box

**What this is.** The record of our change to the AI panel in the game: a font picker and a size for all its
text, a panel that can be resized, and a chat box that is easier to write in. Why, what it changes, how it was tried, how to keep it through an upstream merge, and what
retires it.

| | |
| --- | --- |
| **Change set** | `cs05` |
| **Status** | `IN PROGRESS` |
| **Touches** | `src/AIBridge/Core/PanelLook.cs` (new, ours, 1.7.0); `src/AIBridge/Core/BridgeHost.cs` (upstream's panel: 17 markers); `src/AIBridge/Api/Registry.cs` (1 marker, 1 line); `CustomCodeBuildScripts/bridge_check.py` 1.6.0; the player's research as career news: `MilestoneApi.cs` 1.1.0 (cs03's) |
| **Upstream** | To offer as a pull request once tried, on Chris's yes (style-guide sec. 7): the panel is upstream's, and a box that wraps would help every player |
| **Related** | [cs04](cs04-input-locks-and-game-log.md) (made at the same time); style-guide sec. 4 and sec. 8.1 |

## 1. Why (Chris, 2026-12-02)

Chris: "Can we add a pick font option and add that as CS05 for the AI Menu, also make it a bit easier to edit in the
chat window as it does not have a very big area and does not wrap around when typing." The box was one line, 170
of the panel's 268 points wide, with Ask and Tell beside it, and held 400 characters on that one line; every size
in the panel is fixed in its text (`<size=10>`, `<size=11>`).

Then, with 1.0.0 in the game (form `Mac-1202-f76a`): "Note the font is for the whole window. Also can we create a
resizable window?"; answers 2 to 4: the size for every text and the buttons, the fonts of the Mac's main folder,
and (a) a panel resized from its bottom right corner, the conversation scrolling in it.

## 2. What it changes

### 2.1 `src/AIBridge/Core/PanelLook.cs` (new)

- **The font:** the game's own, or one of this computer's (Unity's `Font.CreateDynamicFontFromOSFont`, so the text
  stays sharp at any size). Unity sees only the Mac's main font folder (`/System/Library/Fonts`), not its
  `Supplemental` one (Arial, Verdana, Georgia ...), so the picker offers the Mac's own families first (Helvetica,
  Helvetica Neue, Avenir Next, Avenir, Lucida Grande, Geneva, Optima, Palatino, Times, Menlo, Monaco, Courier), then
  those of Windows and Linux where present; `panel_look` lists every font the game can see (`installed`) and takes
  any of them by name.
- **The size:** "Text size", from -2 to +16 steps of one point (+8 before 1.4.0), on **all** the panel's text: its labels (every
  `<size=...>` in the panel goes through `PanelLook.Tag`), and its title, buttons, toggles and boxes, through a copy of
  the game's skin in the chosen font and size, made for the panel alone (Unity gives every `OnGUI` its own skin).
  With the game's font and no step, the game's own skin is used, as upstream draws it.
- **The panel's size:** drag any of its four corners (each marked with a small grey angle) for the width (220 to
  900) and the height; the left and top corners move those edges, the others staying where they are; "Reset" in the picker goes back to upstream's 268 wide and as tall as its content. With a height set, the
  conversation goes in a scroll area that fills the panel, at its end when a line comes, showing all 60 lines the
  chat keeps, none cut; without one, upstream's last 5 lines, cut at 260 characters. A new size takes effect only as
  a frame begins, so Unity's laying out and drawing agree.
- **The layout** (1.2.0): the words in a row with buttons sit level with them (the heading, the picker); the picker
  has room for its values; the box scrolls, with its scroll bar, past about six lines, keeping the end in view; an
  empty conversation says where it will be; the "never silent" toggle is wide enough that its mark does not run into its words (upstream's
  overlapped at any size).
- **The flight's and the career's news in the middle** (1.7.0, Chris, form `Mac-1202-8eab` answer 6): what the flight
  log holds for `ksp_events` and `ksp_wait` (staging, lift-off, parts lost, crashes, a new situation, a new sphere of
  influence, docking, the autopilot programs' own lines: parachutes, entry, touchdown, program done) in lavender
  (`#c0b4ff`); its career lines (contracts accepted, completed, failed, objectives met; world firsts and worlds
  reached; research, the AI's and, from 1.1.0 of `MilestoneApi.cs`, the player's own "researched by the player: ...")
  in gold (`#e8c060`); the AI's notes stay grey. Read from the flight log (`Since`) as each frame begins, at the
  layout only, folded up or not, so each line keeps its place in time and upstream's `FlightLog.cs` is not touched;
  150 notes kept in all. The situations read in plain lower case ("situation changed: flying -> sub-orbital").
- **"Middle"** in the picker (answer 6): `everything` (the default), `no game news` (the conversation and what the AI
  did, as before 1.7.0) or `conversation only` (what the player and the AI say).
- **"Buttons"** in the picker (answer 8): the game's, or `flat`: one plain color each (lighter under the mouse,
  darker pressed, no rim), the game's sizes, padding and margins kept; in the panel's own copy of the skin only.
- **The middle's scroll** goes to its end on each new line it shows (`MiddleMark`: the newest line's id and the
  newest note's number); before 1.7.0 it followed counts, which stop growing once the lists are full.
- **Kept** in `PluginData/panel_look.txt` (`<font>|<steps>|<width>|<height>|<middle>|<buttons>`), as the panel keeps its
  other settings (`panel.txt`, `talk.txt`); an older file without the last two reads as `everything` and the game's.
- **`panel_look`**, a command: with nothing, says the font, the steps, the width and height, the middle, the buttons,
  the fonts offered and those installed (read-only); with `font`, `bigger`, `width`, `height`, `middle`
  (`everything`, `no_game_news`, `conversation`) and/or `buttons` (`game`, `flat`), sets them. Always allowed: it
  changes only the panel.

### 2.2 `src/AIBridge/Core/BridgeHost.cs` (upstream's panel; 17 markers)

| Marker | Change |
| --- | --- |
| the panel's width | `const float PanelWide = 268f` becomes `static float PanelWide => PanelLook.Width`: every use of it follows |
| the game's skin | `GUI.skin = PanelLook.Skin(skin)`: the copy in the chosen font and size (the game's own when nothing is chosen) |
| the panel's size | `GUILayout.Window(..., PanelLook.WindowSize(collapsed))`: a height too, when the player has set one (the same line carries cs06's title) |
| the panel's font and size for its labels | `PanelLook.ApplyLook(RichLabel)` as the window is drawn |
| the heading's words | Level with the buttons beside them (`PanelLook.RowLabel`); the port moved to the footer (Chris: "the port number does not make sense" in the heading; a Setup page for it is in the to-do list) |
| each note kept with its time | In upstream's `Note()`: `PanelLook.Note(stamp, text)`, so the notes of what the AI did can go in the middle in time order |
| what the AI did, no longer above the conversation | Upstream's lines of notes ("waiting for an AI to connect", then the last 3 things the AI did) removed from above the conversation: they are in the middle now |
| the "Aa" button | Beside the panel's `-` and `x`; opens and closes the picker |
| the font picker | Under the panel's heading when open: Font `<` name `>`, Text size `-` steps `+` |
| the middle | The conversation, the notes of what the AI did and (1.7.0) the flight's and the career's news, as the picker's "Middle" chooses, in the order they came (`PanelLook.Middle`; a note with its time, in its kind's color, `PanelLook.NoteColor`; the scroll's end by `PanelLook.MiddleMark`); the bridge's last word ("waiting for an AI to connect") while it is empty; upstream's last 5 lines and 3 notes, or with a height set all of them (60 each) in the scroll area (`BeginConversation` / `EndConversation`); `LineLength` (260 or the whole line); the sizes, `PanelLook.Tag` |
| the box | A text area as wide as the panel, wrapping, at least two and a half lines high and growing with the text, in the chosen font and size, up to 600 characters (what the chat keeps, `ChatApi.Said`); Enter sends as before, **Shift+Enter starts a new line**; the hint says so ("Send Message to AI (Shift+Enter for a new line)", `PanelLook.cs` 1.8.1); Ask and Tell on a row of their own below it |
| the controls' row | Pause AI (Resume AI) and Take controls moved onto Ask and Tell's row, each as wide as its words: Pause AI on the left, Take controls (while the autopilot holds the ship) in the middle of the space between, Ask and Tell on the right (upstream: a row of their own, full width) |
| the size (twice) | "never silent" and the footer, `PanelLook.Tag`; the footer's reminder of how to bring the panel back left out (Chris: "Do not think this is needed"; the x button's tooltip says it), the bridge's port (from the heading) and the count of commands, "1 command" in the singular |
| the corner | `PanelLook.ResizeCorner(...)` before the panel's carrying, which would otherwise take the click |
| the tooltips (1.8.2) | `PanelLook.DrawTooltip(panelHigh)` after it: the tooltip of what the pointer is over, drawn over the panel last, in a dark box below the pointer (above it when there is no room). The game's skin draws none, so until then no tooltip in the panel was ever seen (upstream's buttons', Realtime AI's, Take controls' Yes and No) |
| a thin line (1.6.0) | `PanelLook.Divider()` between the talking and the settings (the toggle), Chris, form `Mac-1202-8eab` answer 9 |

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
6. (1.1.0) The size reaches every text and the buttons; the corner resizes the panel, the conversation scrolls in it
   and keeps its end in view; "Reset" goes back; the size is still there after a hot reload; with nothing chosen the
   panel looks as upstream's.

Results:

| Step | Result |
| --- | --- |
| Before | Read from Unity's libraries (cs03's probe): `Font.GetOSInstalledFontNames`, `Font.CreateDynamicFontFromOSFont(string, int)`, `GUIStyle.font`, `wordWrap`, `fontSize` |
| 2, 3 | Into the game with cs03 (2026-12-02, about 11:34 AM, the new install at `~/Projects/SourceCode-Personal/KSP`, at the main menu, no flight, no playing session). A screenshot at the main menu: the "Aa" button beside `-` and `x`; the box two lines high and as wide as the panel, its hint wrapping ("Enter sends; Shift+Enter, a new line"); Ask and Tell below it. `panel_look`: font `game`, then `bigger: 2` (Chris trying the size). **Found:** only Helvetica and Menlo of the offered fonts were there: Unity lists only the Mac's main font folder (`/System/Library/Fonts`), and Arial, Verdana, Georgia, Tahoma, Trebuchet MS and Courier New are in its `Supplemental` folder. **Chris:** "the font is for the whole window" (the size, too, not only the conversation), and "can we create a resizable window?" |
| 1 | `./build.sh check`: `ok: compiles`, both variants, at the first try. `bridge_check.py` 1.2.0 `--offline`: PASS 7 (cs05 markers 6 of 6), FAIL 0 |
| 2, 3, 6 (1.1.0, 1.2.0) | Into the game (2026-12-02, main menu, the playing session's "clear" each time): 1.1.0 by Chris (`20261202115854`; his screenshot: the title, the build, text size +5, the panel 497 x 459; the rows not level, the picker cramped, the toggle's mark on its words, an empty dark box). 1.2.0 by this session (`./build.sh dev`, now allowed): `20261202123927`, then two fixes after its screenshot, `20261202124015` (the box's hint inside it) and `20261202124055` (the box sized to its text, two to six lines, since a Unity scroll area takes the most height it may): the heading level with its buttons, the conversation filling the panel with its placeholder, the box two lines with its hint, Ask and Tell below, the toggle clear of its words, the footer's count left and build right, the four corner marks. No exception in `Player.log` |
| 4 (1.2.1) | Chris (a screenshot, typing): "the typing area does not work to scroll correctly. It shifts up the window and spaces it odd". Looked into from here, with the development build's `panel_look draft`/`focus` and the box's sizes written to the log: with a long text the box's area grew to six lines (148) but the box stayed two (64), the text clipped, a gap under it: **inside a scroll area Unity lays a text box out as one line, however long its text.** Fixed by giving the box the height its text needs, measured at the panel's width: then a long text gives a box 166 high and 502 wide (the scroll bar showing) in an area of six lines (152), scrolled to its end, Ask and Tell right below (screenshots); a short one, two lines. Builds `20261202125013` to `...125226`, no exception; the logging taken out again; the box's focus given back (`input_locks`: only the game's own) |
| 1 (1.1.0) | `./build.sh check`: `ok: compiles`, both variants, at the first try; no `<size=...>` left in the panel. `bridge_check.py` 1.3.0 `--offline`: PASS 8 (cs05 markers 14 of 14, cs06 2 of 2), FAIL 0. Not yet in the game |
| 1 (1.7.0) | `./build.sh check`: `ok: compiles`. `bridge_check.py` 1.6.0 `--offline`: PASS 10, FAIL 0 (cs05 markers 17 of 17); against the game it also checks `panel_look`'s `middle` and `buttons`. Written during Flight 11, no hot-swap until it was over. Into the game after it (2026-12-02, about 2:46 PM, the playing session's fresh "clear"): build `20261202144645` loaded, no exception; `bridge_check.py` PASS 28, WARN 1 (the game's own `MissionSummaryDialog` lock after the recovery), FAIL 0; `panel_look`: middle `everything`, buttons `game`. The panel was minimized (Chris at the Astronaut Complex), so the middle, the picker's new rows and Take controls' place are for Chris to see |

## 4. After an upstream merge

- `PanelLook.cs` is ours: check it still compiles.
- `BridgeHost.cs` is upstream's panel, and upstream changes it often: check each of the seventeen `FORK: cs05`
  markers is still there with its change (`grep -n 'FORK: cs05' src/AIBridge/Core/BridgeHost.cs
  src/AIBridge/Api/Registry.cs`: 18 markers), and put back by hand what a merge took out (sec. 2.2 says what each one
  is). A new `<size=...>` of upstream's in the panel is a place to use `PanelLook.Tag`.
- If upstream changes the box or the panel's sizes itself, compare, and keep only what it does not cover.

## 5. What retires it

Upstream taking it, from our pull request or in its own way. Then the markers go, `PanelLook.cs` is deleted, and the
register says `RETIRED`.

## History

| When | What |
| --- | --- |
| 2026-12-02 | 1.8.2: the panel's tooltips drawn (`PanelLook.DrawTooltip`, 1 marker more in `BridgeHost.cs`: 18 in all): the game's skin draws none, and the AI Freeze line's breakdown, drawn as lines under it while the pointer was over it, made the panel grow and shrink (Chris, in Flight 14-1: "the AI Bridge panel is expanding by it's self while I move around"). Compiled; not yet in the game. |
| 2026-12-02 | The box's hint "Send Message to AI (Shift+Enter for a new line)" (`PanelLook.cs` 1.8.1; Chris: "change the text in the chat window from "say something to the AI (Enter send.." to "Send Message to AI (Shift+Enter for a new line)""). Compiled; not yet in the game. |
| 2026-12-02 | Take controls in the middle of the buttons' row, between Pause AI and Ask and Tell (Chris: "Put the take control in middle area on that line of buttons"). Compiled; not yet in the game. |
| 2026-12-02 | 1.7.0: the flight's and the career's news in the middle, lavender and gold among the AI's grey notes, from the flight log; the picker's "Middle" (everything, no game news, conversation only) and "Buttons" (the game's, flat); the player's own research among the career news (`MilestoneApi.cs` 1.1.0); the middle's scroll follows each new line shown, also once the lists are full (Chris, form `Mac-1202-8eab` answers 6 and 8). The marker count corrected: 16 in `BridgeHost.cs` since 1.6.0's thin line. |
| 2026-12-02 | 1.6.0: thin lines between the sections (`Divider`, answer 9: under the heading and around the ship's lines, cs07, and above the toggle); the "Aa" button left out while the panel is minimized (Chris: "Remove the 'Aa' font selection as a button when it is Minimize"); `CenterLabel` for the heading's middle (cs07). Still to do: the middle's flight events and career news with the conversation-only setting (answer 6), the flat buttons (answer 8). |
| 2026-12-02 | Chris, form `Mac-1202-8eab`: next, the middle also shows flight events and career news (contracts, research, world firsts), with a picker setting for the conversation only (answer 6); the default font stays the game's (7); a "flat" button style in the picker (8); thin dividers and a little space between the sections (9). |
| 2026-12-02 | 1.5.2: the typing box follows the cursor while it is typed in (only as far as needed to keep the cursor's line in view), no longer the end of the text whenever it grows: an edit further up made it jump to the last line, leaving the cursor out of view (Chris: "when editing in the chat window and you scroll up it then scrolls down to the last line but does not move the cursor and it should not"). Unity's text box scrolls only inside itself (UnityCsReference 2019.4, `TextEditor.cs`), so the jump was ours. |
| 2026-12-02 | 1.5.1: the toggle's words "Update every 20 seconds" (Chris: "change it to Update every 20 seconds", "Do not need all the wording"; upstream: "never silent: says what it is doing, about every 20 s"); its mark placed level with the words' letters, as measured in the game: the dot drawn about half the box's natural height down it, the letters' middle about 0.59 of a line down (Chris: "It does not seem lined up"; a first try, the box the picture's height, drew a tall row); a development build's `panel_look` reports the row's measures (`dev_toggle`). |
| 2026-12-02 | 1.5.0: the toggle's words level with its mark (`ToggleRow`); the footer "Port 5770" on the left, "8 Commands" on the right (Chris: "center the text 'never silent..' on the button and also mv the command to the right side and keep port to the left. Also Upper case Port and Command"). The status's colors are [cs07](cs07-ai-status-colors.md). |
| 2026-12-02 | 1.4.0: text up to +16; the picker's buttons beside their values, in columns; the port to the footer; the middle's empty text follows the connection ("AI connected: ..." or "waiting for an AI to connect"); "1 command" (Chris: "The font only goes to +8 can it go bigger?", the buttons "more around the selection but keep in alignment", "the port number does not make sense"). |
| 2026-12-02 | 1.3.0: the notes of what the AI did in the middle, among the conversation, in time order, and "waiting for an AI to connect" while it is empty (Chris: "Move the message 'Waiting for an AI to Connect' to the Middle message"); the footer's reminder left out (Chris: "Remove the text at the bottom"). |
| 2026-12-02 | 1.2.1: the box's height measured and given, so it scrolls past six lines instead of clipping (Chris: "the typing area does not work to scroll correctly"); `panel_look draft`/`focus` in the development build. |
| 2026-12-02 | Pause AI onto Ask and Tell's row, small, on the left (Chris: "Move the 'Pause AI' to the same line as 'Ask' 'Tell' but keep to the left side with a small button the size of the text"). |
| 2026-12-02 | 1.2.0: any corner resizes; rows level; a roomier picker; the box scrolls; the footer's build on the right (Chris: "We need the fonts and buttons to look better", "make the resize happen from any corner", "move the build number to the right side", "Does the message have a scrollbar"). |
| 2026-12-02 | 1.1.0: the size for all the panel's text and its buttons; the Mac's own fonts; the panel resizable, the conversation scrolling (Chris, form `Mac-1202-f76a` answers 2 to 4). |
| 2026-12-02 | Written, with the code (Chris: "Can we add a pick font option and add that as CS05 for the AI Menu"). |
