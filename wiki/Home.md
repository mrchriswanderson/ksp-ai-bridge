# KSP AI Bridge

An AI designs, launches, flies and lands rockets in Kerbal Space Program 1 while you watch. The short version is on the repository's front page.

This is the fork's wiki: upstream's pages, changed where this build differs, and pages of its own (*new* below). [About this fork](About-this-fork.md) says what differs from upstream and where each change is in the code. It describes the build of 2026-12-07 07:32 (`20261207073217`: one build, the same in both games), the one whose time the game's AI Bridge panel shows at its foot ("build 26-12-07 07:32") and `ksp_status` gives as `bridge_build`. Where a tool's description says more than these pages, it may describe a newer build than the game has.

**Setting up**

* [The long description](The-long-description.md): everything the front page said before it was cut short, and what was tried on each system
* [Installing](Installing.md)
* [A model on your own computer](A-model-on-your-own-computer.md), instead of Claude
* [Voice edition](Voice-edition.md): the ship talks, and listens

**Using it**

* [Talking to the AI](Talking-to-the-AI.md) from inside the game
* [Tools and autopilots](Tools-and-autopilots.md): what the AI can do
* [Describing a craft](Describing-a-craft.md): the parts list `ksp_build` takes
* [Jobs longer than one tool call](Jobs-longer-than-one-tool-call.md)
* [Playing a career](Playing-a-career.md) (*new*): contracts, research, buildings, crew, the launch checks
* [Realtime AI and AI Freeze](Realtime-AI-and-AI-Freeze.md) (*new*): what the game does while the AI thinks, and the player's controls
* [The flight recorder](The-flight-recorder.md) (*new*): every mission recorded
* [Multiplayer](Multiplayer.md) (*new*): with LunaMultiplayer, each player's time, what is refused, the server's chat and part limits, and docking with another player's craft
* [Refueling](Refueling.md) (*new*): moving fuel between a craft's tanks, a tanker or a visitor docked to a station (`ksp_resources`)

**The craft in the air**

* [Structure and strain](Structure-and-strain.md): how well a craft is holding together, measured and estimated
* [The air](The-air-and-the-radio.md#the-air-ksp_air): what the air is doing to a craft, steadying it or upsetting it (`ksp_air`)
* The weather: wind, storms and the launch go / no go (`ksp_weather`, in [Tools and autopilots](Tools-and-autopilots.md))

**Radio**

* [The radio](The-air-and-the-radio.md#the-radio-ksp_comms): how far a craft's aerials reach, and whether it is heard from each world (`ksp_comms`)

**For the AI flying** (*new*)

* [AI guides](AI-Guides/README.md): which tool for which job, and the traps the flights have found

**How well it works**

* [What has been flown](What-has-been-flown.md)
* [Limits](Limits.md)
* [Developing](Developing.md)
