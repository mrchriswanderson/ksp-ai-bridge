# Talking to the AI

While the AI is flying you can talk to it from inside the game, without going back to the chat window it runs in, and it answers there. The tool is `ksp_chat`.

![The panel with a question and an instruction in it](img/chat-panel.jpg)

*(A staged exchange, to show the panel: the numbers in it are not a real rocket's.)*

## Why it matters in the game

KSP does not wait. A burn runs on, a craft falls, a warp carries the ship on, and the player watches it all in the game, not in the AI's chat window. When something looks wrong, or a question comes up ("how much fuel is left?"), the moment to say it is now, and the place is the game. Going to another window means leaving the flight. The panel puts a box to type in where the player already is.

An AI is slow beside the game: it takes seconds to answer and minutes to do what it was asked, and through most of that it says nothing. A quiet AI looks, to someone watching the game, like a stopped one. So the bridge sees to it that the player hears something, from the AI or, failing that, from the bridge itself.

The AI can only hear through its tools. In the Model Context Protocol, which connects it to the game, "Tools are model-controlled, meaning AI models can discover and invoke them automatically" ([MCP: server concepts](https://modelcontextprotocol.io/docs/learn/server-concepts)). The AI calls the game; the game cannot call the AI. Whatever the player says has to wait for the AI's next call, or ride on the answer to the one it is in.

## How the game works it out

- **The game's own keys.** In flight nearly every key does something: M is "Toggle orbital map", Esc the pause menu ([Key bindings](https://wiki.kerbalspaceprogram.com/wiki/Key_bindings)). While you type in the box, the game's own keys are held off, so an M does not open the map; Escape or a click anywhere else gives them back.
- **The game's own messages.** The AI's answer, and the bridge's own lines, are shown across the top of the screen with the game's on-screen messages (the AI's for 4 to 16 seconds by their length, the bridge's for up to 10), as well as in the panel.
- **The flying is the game's.** An autopilot program or a flight plan runs inside the game, frame by frame, whether the AI is busy or not ([Jobs longer than one tool call](Jobs-longer-than-one-tool-call.md)). That is why a question can be answered without changing anything.
- **The AI's server tells the game what the AI is doing.** The MCP server tells the game when one of the AI's tools begins and ends, and what it is in a few words ("reading the ship's instruments", "waiting on the ship"). About once a minute it also says that the AI's session is still open. Only an AI counts as one: commands sent to the bridge any other way (a script) start none of this.

## What the bridge tells the AI, and the player

### How it reaches the AI

An AI only "hears" while one of its tool calls is running, or when it makes its next one. So what you say is handed to it three ways:

* `ksp_wait` and `ksp_warp`, where an AI spends most of a flight, end at once with your words in their result (`player_messages`). A warp on rails carries on by itself meanwhile.
* Every other tool has your words added to the end of its result.
* `ksp_chat` with `listen_s` waits for you to say something, for when the AI has nothing else to do.

Each message says what kind it is (question, instruction, or message) and what to do with it. The AI answers with `ksp_chat reply`. A question changes nothing because the flying is done by the game: an autopilot program or a flight plan goes on running while the AI looks something up and answers.

Each entry in `player_messages` gives who it is from, its kind, the words, how many seconds ago they were said (`said_s_ago`) and `what_to_do`: for a question, answer and change nothing; for an instruction, do it and say what you are doing about it; for a plain message, judge which it is. With AI Update on, it begins by asking for one short line first, before anything else. A message is up to 600 characters, and up to 12 wait for the AI at a time (beyond that the oldest is dropped).

`ksp_chat` `reply` puts the AI's answer (up to 900 characters) in the panel's conversation and at the top of the screen, and speaks it in the voice edition while the ship's voice is in use.

In multiplayer, lines other players write in the server chat reach the AI the same way, marked as the server chat; the AI answers with `ksp_multiplayer` `say` when a line was meant for it or matters to the others ([Multiplayer](Multiplayer.md)).

### Never silent

Since 0.7.0 you are not left looking at a game in which nobody seems to have heard:

* **At once.** The moment you say something (typed, or spoken), the bridge itself answers with what is true: `Got it: the AI has your message now` (a call of the AI's is listening), `Got it: the AI will see this as soon as its present command returns`, `Got it: the AI will see this with its next command`, `Got it: the AI is idle just now. It will see this with its next command`, or `Got it, but no AI is connected just now. It will see this when one is`. That line is the bridge's, not the AI's, and is shown as such: dimmer, with a dot in front, where the AI's lines begin `AI:` (and yours `You:`, `You asked:` or `You told it:`). A line that says no AI is there is shown in red.
* **The AI is told to talk.** With your words it is told to say one short line first, before doing anything. After that, whenever it has said nothing to you for 20 seconds while it works, the result of its next command tells it that a line is due ("SAY A LINE TO THE PLAYER NOW"): what it found, what it is doing, what comes next. The same when you gave it the job in its own chat window: the result of its first command asks for a line.
* **And when it says nothing all the same** (it is thinking, or inside one long command such as a wait), the bridge says every 20 seconds what it can see: `The AI has been reading the ship's instruments and planning a manoeuvre, and is now waiting on the ship`, `The AI is still waiting on the ship: 40 seconds`, with the program that is flying; or, when nothing at all comes back, `Still nothing from the AI: 40 seconds`, and after a minute that it may have stopped. While your words have not reached it yet, it says so (`Your message is still waiting: no AI has come for it`). It never says what it cannot see, and it stops when the AI has answered and gone quiet, or has plainly gone.

In the voice edition these lines are spoken as well: the AI's `ksp_chat reply` in the ship's voice, the bridge's own by the ship's computer.

### Is an AI there?

The panel's heading and the toolbar's **AI** button say it in colour: **green** while an AI is connected (one of its commands is running, it is listening, or it was seen in the last 30 seconds), **grey** while one is connected but quiet, **red** when no AI session is open. An AI's MCP server tells the game about once a minute that it is still there, so a session that is open but idle stays grey, not red. **Orange** means you paused the AI yourself (Pause AI); red with "Bridge offline", that the bridge itself is not running.

### Tried in the game

* Never silent was tried on 2026-10-11 through the real tool protocol, with a script in the AI's place: the answer at once, the line asked of the AI on its first result and after 20 quiet seconds, the bridge's own lines through a 50-second wait and through an AI that took the message and never answered, and silence once the AI had answered and stopped.
* On 2026-10-08, through the real tool protocol, with a test command standing in for the typing: a question ended a 40-second wait in the same frame and came back marked as a question; an instruction said between two calls came back on the end of the next one; `listen_s` returned what was said 2.5 seconds later.

## Using it

### For the player

The AI Bridge panel has a box to type in and two buttons:

| | |
| --- | --- |
| **Ask** | A question. The AI answers and goes on with exactly what it was doing: nothing that is running in the game stops or changes. |
| **Tell** | An instruction. The AI does it, changing its plan and what the ship is doing if need be, and says what it is doing about it. |
| Enter | Either: the AI judges from your words which you meant. |

The AI's answer appears in the panel's conversation, which scrolls, and across the top of the screen. The panel can be resized, its text size and font picked (**Aa**), and the box grows as you type (Shift+Enter for a new line). In the voice edition you can still speak instead: hold the talk key ([Voice edition](Voice-edition.md)).

* **Keep it listening.** Ask the AI at the start to "keep listening in the game", and it will wait with `ksp_chat` `listen_s` between jobs.
* **The switch** is in the panel: **AI Update 20s** (the figure is the interval). Off, the bridge says nothing of its own and the AI is not reminded; switching it says so in the panel. The 20 seconds can be changed (8 to 120) with the bridge command `chat_talk {"every_s": 30}`; both are kept in `GameData/AIBridge/PluginData/talk.txt`.
* **Pause AI and Take controls**, on the same row as Ask and Tell, stop the AI rather than talk to it ([Realtime AI and AI Freeze](Realtime-AI-and-AI-Freeze.md)).

### For the AI

* Answer every message with `ksp_chat` `reply`: a sentence or three, plain words, real numbers.
* A question: look up what is needed, reply, and go back to exactly what you were doing (usually the same `ksp_wait`). An instruction: say what you will do, then do it; it overrides the plan where the two conflict.
* Say one short line as soon as you are given something to do, and another about every 20 seconds while you work; a tool result says when one is due.

## What it leaves out

* **If the AI has finished its turn** (it has stopped and is waiting for you in its own chat window) nothing is listening, and your words wait until you prompt it there. A flight plan or an autopilot it left running goes on regardless.
* A message waits at most as long as the AI's current tool call lasts if that call is neither a wait nor a warp (a scene loading, a craft being built).
* The conversation in the panel keeps its last 60 lines.
* Never silent has not yet been tried with a real model at the other end, nor heard in the voice edition. Typing in the box itself, and a whole flight with a conversation going on, have not been tried yet.

## See also

- On the KSP wiki: [Key bindings](https://wiki.kerbalspaceprogram.com/wiki/Key_bindings), [Map view](https://wiki.kerbalspaceprogram.com/wiki/Map_view). The Model Context Protocol: [server concepts](https://modelcontextprotocol.io/docs/learn/server-concepts).
- [Voice edition](Voice-edition.md): speaking to the AI, and the ship's voice.
- [Jobs longer than one tool call](Jobs-longer-than-one-tool-call.md): what ends a wait, the player's words among them.
- [Realtime AI and AI Freeze](Realtime-AI-and-AI-Freeze.md): the panel's other switch, Pause AI and Take controls.
- [Multiplayer](Multiplayer.md): the server chat.
