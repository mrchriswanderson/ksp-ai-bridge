# Playing a career

A career game, as the space centre shows it: contracts to fly, research to choose, buildings that limit what can be launched, a crew. Six tools give the AI what the space centre shows the player: `ksp_contracts`, `ksp_research`, `ksp_milestones`, `ksp_space_center`, `ksp_crew` and `ksp_science`; `ksp_launch` runs the game's own launch checks.

## Why it matters in the game

In a sandbox game every part is there and nothing costs anything. A career is a space programme on a budget, and the KSP wiki says where it starts: "The heart of Career mode is the contract system" ([Career](https://wiki.kerbalspaceprogram.com/wiki/Career)). Contracts pay funds, science and reputation. Funds pay for every rocket and every building upgrade; science buys new parts in the research tree ([Funds](https://wiki.kerbalspaceprogram.com/wiki/Funds), [Science](https://wiki.kerbalspaceprogram.com/wiki/Science), [Reputation](https://wiki.kerbalspaceprogram.com/wiki/Reputation)).

The space centre starts small. At first the launch pad takes 18 tonnes, the VAB 30 parts, Mission Control two contracts at a time, and kerbals may step out of their craft only on Kerbin ([Kerbal Space Center](https://wiki.kerbalspaceprogram.com/wiki/Kerbal_Space_Center), [Astronaut Complex](https://wiki.kerbalspaceprogram.com/wiki/Astronaut_Complex)). Each building is upgraded with funds.

For an AI this changes what it may build and how it may fly. A rocket that would fly in a sandbox may be refused on the pad; a part it looks up may still be locked; and early in a career there are no manoeuvre nodes, which the bridge's burn planning (`ksp_plan`, `ksp_execute_node`) needs. The funds, science and reputation are the player's, too. So the AI reads the career before it plans a mission, and everything that spends the career's funds, science or reputation is done only on the player's word, with the cost said first.

## How the game works it out

These are the game's rules, from the KSP wiki pages linked in each line.

- **Contracts.** Agencies offer them at Mission Control. "Accepting a contract is optional" ([Contract](https://wiki.kerbalspaceprogram.com/wiki/Contract)). An accepted contract pays an advance at once and the rest as it is completed; "if a contract expires or is failed, funds will be deducted" ([Funds: Usage](https://wiki.kerbalspaceprogram.com/wiki/Funds#Usage)). Deadlines run on the game's clock: "the time remaining until the deadline is listed in GAME time", so a time warp uses them up too. A Kerbin day is 6 hours ([Time warp](https://wiki.kerbalspaceprogram.com/wiki/Time_warp)).
- **How many at once.** Mission Control takes 2 active contracts at its first level, 7 at its second, and any number at its third ([Mission Control: Levels](https://wiki.kerbalspaceprogram.com/wiki/Mission_Control#Levels)).
- **Part tests.** A contract may ask for a part to be tried at a given height and speed: "the stage with the part has to be activated when the exact conditions are met". A part not yet researched is lent for the test, marked experimental in the VAB and SPH ([Contract: Part testing](https://wiki.kerbalspaceprogram.com/wiki/Contract#Part_testing)).
- **A fairing's part test is the staging of its shell.** Build the fairing base with its shell (`ksp_build` makes one round the payload) in a stage of its own, and fire that stage (`ksp_control stage=true`) in the test situation. Pressing the shell's Deploy first throws the panels off without counting (the contract stays incomplete), and a bare base (`"fairing": false`) has no Run Test. <!-- r4 -->
- **A part test lights an engine.** A contract's Run Test on an engine ignites it. One that reaches no fuel (a spare engine carried for its test) would flame out at the first throttle: the bridge does not count it as a working engine, and the Run Test reply shuts it down again and says so; one with fuel stays lit and counts (`Shutdown Engine` puts it out). <!-- r4 -->
- **World firsts.** The game keeps a record of firsts: the first orbit, the first landing on each world, and so on. The first contracts, from the Kerbin World-Firsts Record-Keeping Society, lead a new career through them to its first orbit ([Contract: Progression](https://wiki.kerbalspaceprogram.com/wiki/Contract#Progression)).
- **Research.** Science is spent on the nodes of the [Technology tree](https://wiki.kerbalspaceprogram.com/wiki/Technology_tree); each node needs an earlier one first. The R&D building limits the dearest node: 100 science at its first level, 500 at its second, no limit at its third ([Research and Development: Levels](https://wiki.kerbalspaceprogram.com/wiki/Research_and_Development#Levels)). In the Moderate and Hard presets each new part must also be bought with funds; in Easy and Normal it comes with its node (the setting "No Entry Purchase Required on Research", [Game Difficulty](https://wiki.kerbalspaceprogram.com/wiki/Game_Difficulty)).
- **The pad and the VAB.** The launch pad takes 18 t, then 140 t, then any mass ([Launch Pad: Levels](https://wiki.kerbalspaceprogram.com/wiki/Launch_Pad#Levels)); the VAB 30 parts, then 255, then any number ([Vehicle Assembly Building: Levels](https://wiki.kerbalspaceprogram.com/wiki/Vehicle_Assembly_Building#Levels)).
- **Manoeuvre nodes** need two buildings at their second level. The Tracking Station's second level shows patched conics, "and if the Mission Control facility is also upgraded to the second level or higher, maneuver nodes can be used" ([Tracking Station](https://wiki.kerbalspaceprogram.com/wiki/Tracking_Station)).
- **The Astronaut Complex** holds 5 kerbals, then 12, then any number. At its first level "Kerbals can only disembark on Kerbin"; at its second they can go on EVA anywhere and plant flags ([Astronaut Complex: Levels](https://wiki.kerbalspaceprogram.com/wiki/Astronaut_Complex#Levels)).
- **Damage.** A crash can wreck a building unless the difficulty setting Indestructible Facilities is on (in the presets, only Easy has it) ([Kerbal Space Center](https://wiki.kerbalspaceprogram.com/wiki/Kerbal_Space_Center), [Game Difficulty](https://wiki.kerbalspaceprogram.com/wiki/Game_Difficulty)). Nothing can be launched from a destroyed launch pad ([Launch Pad: Destructibility](https://wiki.kerbalspaceprogram.com/wiki/Launch_Pad#Destructibility)).
- **Science.** An experiment pays for each situation (landed, splashed, flying low or high, in space low or high) and, for many experiments, each biome ([Science: Situations](https://wiki.kerbalspaceprogram.com/wiki/Science#Situations)). Data brought home gives its full value; "transmission is generally not for 100% value" ([Science](https://wiki.kerbalspaceprogram.com/wiki/Science)). R&D's Science Archive shows what has been done ([Science: Science Archives](https://wiki.kerbalspaceprogram.com/wiki/Science#Science_Archives)).
- **The crew.** Each kerbal is a pilot, an engineer or a scientist. A pilot's level gives more SAS modes ([Pilot](https://wiki.kerbalspaceprogram.com/wiki/Pilot)); a scientist restores used experiments ([Scientist](https://wiki.kerbalspaceprogram.com/wiki/Scientist)); an engineer repairs ([Engineer](https://wiki.kerbalspaceprogram.com/wiki/Engineer)). A kerbal's experience counts once the kerbal is recovered at home ([Experience](https://wiki.kerbalspaceprogram.com/wiki/Experience)). By default "lost crew are Missing In Action and will reappear after a time" ([Astronaut Complex](https://wiki.kerbalspaceprogram.com/wiki/Astronaut_Complex)); the setting Missing Crews Respawn is on in the Easy and Normal presets, off in Moderate and Hard ([Game Difficulty](https://wiki.kerbalspaceprogram.com/wiki/Game_Difficulty)).
- **Strategies.** The Administration Building trades funds, science and reputation for one another, for a setup cost ([Strategies](https://wiki.kerbalspaceprogram.com/wiki/Strategies)).

## What the bridge tells the AI

Each tool reads what the game holds for this save. Reading changes nothing; what spends (accept, cancel, research, buy, upgrade, a strategy, a hire) is done only on the player's word.

**`ksp_contracts`**

- `list`: the active contracts in full: what each pays (advance, completion, failure), its deadline, and every objective with its state and, where the game holds one, the exact target (the body, the part to test, the orbit, a waypoint). The contracts on offer come with them.
- The offers come one line each (id, title, what all of it pays, when the offer ends): `id` gives one in full, `detail: true` all of them. <!-- r4 -->
- `expires_in_days` and `deadline_in_days` count the game's own days: **6 hours each** when the game shows Kerbin time (its default), 24 when it shows Earth time.
- `accept`, `decline`, `cancel` (`confirm: true`: it costs the failure penalties). Mission Control's limit on active contracts applies to `accept`.
- `ksp_events` reports each objective as "now met" or "no longer met" as it happens, and a completed contract pays at once.
- An objective's change is reported once it has held 2 s, and one objective at most once in 30 s. Its first "now met" and a "failed" end a `ksp_wait` or a warp; its "no longer met" and its later changes (marked "again") are listed but end neither. A satellite contract's "maintain stability" is met by any craft flown after ten steady seconds, and lost at each warp or burn. <!-- r4 -->

**`ksp_research`**

- `list`: the science, the nodes researched and those that can be next, each with its cost, `can_research_now` and `why_not` ("needs 19 more science"), and the parts it gives; `rnd_cost_limit`, the dearest node R&D's level allows (100 at level 1, the KSP wiki's figure); `part=...` says which node gives a locked part; `id` one node in full.
- `research` spends science on a node; `buy` spends funds on a researched part, unless `parts_come_with_research` is true (then there is nothing to buy). Both at the space centre or in the VAB/SPH.

**`ksp_milestones`**

- The world firsts: done, and still open for each world reached (flyby, orbit, landing, flag, return ...). Each pays when done; some contracts ask for one. A new first is reported in `ksp_events` as it happens.
- A new one (and a world reached) is in the flight's events (`ksp_events`, `ksp_wait`), and on a shared LunaMultiplayer server so is one another game achieved, marked "(from another game, received)". <!-- r4 -->

**`ksp_space_center`**

- `buildings`: each building's level and what it allows now and at the next level (the pad's and runway's mass and size, the VAB's part limit, Mission Control's contract limit and flight planning, the Astronaut Complex's crew limit and EVA ...), each upgrade's cost (read at the space centre; elsewhere the reply's `note` says so), and whether manoeuvre nodes are available. At the space centre it also gives each building's damage.
- A damaged building has `damaged` ("2 of 5 structures destroyed") in any scene, and `working: false` once the game counts it out of use (100 `damage_percent`): a launch from that pad or runway is refused until it is repaired at the space centre. <!-- r4 -->
- `strategies`: the Administration building's, each with its effect and its setup cost. `upgrade`, `activate`, `end`.

**`ksp_crew`**

- `list`: the roster (role, level, experience, courage, where each kerbal is), the applicants, the crew limit, the next hire's cost; `all: true` adds the dead and the missing. `hire`.
- `lost` lists the dead and the missing in short, each missing kerbal with the time it is back (`back_at_ut`, `back_in_s`, `back_at_utc`), and `crew_respawn` gives the respawn rule in force (a LunaMultiplayer server's own, else the game's difficulty). A lost kerbal cannot fly until it is back. <!-- r4 -->

**`ksp_science` `archive`**

- What the career has collected and what is left on every world, with the best next results; `body` gives one world, situation by situation. Read only, in any scene. Values are as recovered; transmitting gives less.
- With `body`, each situation of that world is one line (`detail: true` for its experiments and biomes, and the list of experiments). <!-- r4 -->
- `all_experiments` adds the experiments not available yet and why (no researched part, R&D's level).
- Its `eva` line gives the Astronaut Complex's EVA rule when EVA is limited.

**`ksp_science` `run`**

- Runs the experiments that can run where the craft is, without the game's pop-ups. `transmit` sends stored data home by antenna; `reset` clears used experiments.
- One copy of each: a craft carrying three barometers for three places keeps two for later (`all: true` runs every copy). `part` (its `part_id` in `status`, or a name) picks one part's experiments; `transmit` and `reset` take it too. The reply says which part ran each. <!-- r4 -->
- A run opens doors (the Science Jr.'s bay, the Goo canister's cover) and they stay open while the part holds data: the reply's `doors_left_open` names each with the event that closes it, and `status` marks such an experiment `doors: open`. Close them with `ksp_part_action` before entry; the data stays. An open Science Jr. on entry lost the part and the chute above it. <!-- r4 -->
- On EVA the craft being flown is the kerbal, so `reset` there would reach his own EVA report and surface sample: a kerbal's results are never reset, and the reply lists them under `kept`. Board the craft with them (they go into its storage and his experiments are free again), then fly the craft to reset its experiments. <!-- r4 -->
- A used Goo canister or Science Jr. is inoperable: `reset` skips it (the reply counts it under `inoperable`). A scientist on EVA beside it makes it ready again with `restore`, as the game's Restore button does: fly the kerbal, then `ksp_science action=restore` (the nearest such experiment on a craft nearby, or the one `part` or `experiment` names). Out of the game's reach (about 1 to 2 m) it is refused with the distance; move closer with `ksp_eva`. A science lab or recovering the craft also restores it. <!-- r4 -->

**`ksp_science` `survey`: science by the biome** <!-- r4 -->

- Many results pay once per biome as well as per situation, and a world has a dozen or more biomes ([Biome](https://wiki.kerbalspaceprogram.com/wiki/Biome)): an orbit over the poles crosses most of them. A science box, the Experiment Storage Unit, keeps one result of each subject and lets the experiments run again ([Experiment Storage Unit](https://wiki.kerbalspaceprogram.com/wiki/Experiment_Storage_Unit)). <!-- r4 -->
- `survey` runs the experiments by themselves each time the craft comes over a biome, or into a situation, whose result is neither aboard nor full in R&D, puts each result into the box and makes the experiment ready again, all in the game: start it, then warp or wait over the world. `experiments` names them (by default every one aboard that can run more than once; a one-shot one such as Mystery Goo only when named), `container` the box (by default an Experiment Storage Unit, else a crewed pod's storage), `collect: false` leaves each result in its part. A subject R&D has partly, from a transmission, is taken again: recovering it pays the rest. <!-- r4 -->
- Its lines are quiet flight events (they end no wait); its end is a loud one: the box full, another craft flown, the flight left. `status` has `survey`: runs, results stored, places seen, subjects skipped and why, the latest results. `survey_stop` ends it and gives the same. <!-- r4 -->
- Over a narrow biome keep the warp low enough that the craft is over it for a few frames. The game reads the biome as a run finishes, not as it starts, so at a high warp a result can come from the next biome: the survey checks each result's own subject, discards a copy the box already holds, and looks at the place again. <!-- r4 -->
- `collect` moves every result aboard into a box, as the box's own Collect All does, and names each one the box refused: it holds that subject already, so the part keeps the copy and refuses every later run until it is reset (`ksp_science reset part=<id>`, or `collect` with `reset_refused: true`, which discards those copies). The box's own Collect All, pressed with `ksp_part_action`, names them too (`refused_by_box`). <!-- r4 -->
- A wait or a flight-plan step can stop on the biome: `biome_changed: true` (another biome, or world, than at its start) or `biome` (a name or a list, spaces and case aside); `latitude` and `longitude` are conditions too (`latitude_above` ... `longitude_below`), so an `all` of the four is a spot on the map to warp to (see [Jobs longer than one tool call](Jobs-longer-than-one-tool-call.md)). <!-- r4 -->

**The launch checks**

`ksp_launch` runs the game's own pre-flight checks first, as the Launch button does: the part count against the VAB's or SPH's level, size and mass against the pad's or runway's, experimental parts, the cost, the site working, a control source aboard. A failed check the player could not launch past refuses the launch; a warning refuses it too unless `anyway: true`, given only on the player's word. `check_only: true` runs the checks and launches nothing. `ksp_build` and `ksp_craft` `info` report the same checks in the editor.

The bridge also checks that every part touches the part it is attached to, within 5 cm (`attached`; the parts off their parent are listed in `gaps`), on any craft, one put together by hand or loaded from a file too: a part off its parent refuses the launch whatever `anyway` says. Offline, `allow_gap: true` launches such a craft for an experiment, said in the reply (`gaps_allowed`) and marked in the flight record (`launched_with_gaps`); while connected to a LunaMultiplayer server it is always refused. <!-- r4 -->

`check_only`'s control-source test uses the crew the launch would take (`uncrewed`, `crew`, `crew_count`), named in `control_checked_with`. <!-- r4 -->

The bridge never lets the game pick the crew: name them with `crew`, count them with `crew_count`, or ask for empty seats with `uncrewed: true` (or `crew: []`). With none of these, a craft a probe core can fly launches with empty seats, and one that needs a pilot is refused with "Who flies?". The reply's `crew_aboard` lists the kerbals really aboard; read it before lift-off. <!-- r4 -->

In the editor, `ksp_build` and `ksp_craft` `info` check with the crew the editor puts aboard: an uncrewed launch needs a probe core, so check it with `check_only` and `uncrewed: true`. With no kerbal in a command pod and no probe core, the craft's `comms` note says so ("No control source"), not "No signal". <!-- r4 -->

## Using it

How a mission is planned with these tools:

- **Contracts first.** Their objectives say what to fly and where. Accept a contract only when the mission in hand will complete it. Some objectives hold only while a condition lasts (a part test's height and speed window), and the moment all are met at once is the moment to act: for a part test, stage the part.
- **Then the buildings.** The craft has to fit the pad's mass and size and the VAB's part count; the mission may need manoeuvre nodes or EVA. **Manoeuvre nodes need Mission Control's flight planning and the Tracking Station's patched conics:** until both are upgraded, `ksp_plan`, `ksp_execute_node` and a flight plan's `plan` step are refused, and burns are flown by hand (`ksp_attitude`, the throttle, a `wait` on the orbit).
- **Then the parts.** A part `ksp_parts` marks locked needs research: `ksp_research` `list` `part=...` says which node, what it costs, and whether it can be had now.
- **Then the crew.** Who is free, and whether the mission needs a role (a scientist resets experiments, an engineer repairs).
- **Where to go for science:** `ksp_science` `archive`, with `body` for one world in detail.
- **Before the launch:** `ksp_launch` with `check_only: true`. Pass a warning (`anyway: true`) only when the player says so.
- **Spending:** an upgrade, a strategy, a research node or a part bought is the player's choice. The AI suggests it with what it costs and what it unlocks, and acts when the player agrees.

## What it leaves out

- **EVA and flags:** the bridge lets a kerbal out, or plants a flag, where the Astronaut Complex's level would not let the player (at level 1, out only on Kerbin's surface). Check the building's level first (`ksp_space_center` `buildings`, or the archive's `eva` line).
- **Experiments not available yet:** `all_experiments` says why each cannot run yet, but not what it would give.

## See also

- On the KSP wiki: [Career](https://wiki.kerbalspaceprogram.com/wiki/Career), [Contract](https://wiki.kerbalspaceprogram.com/wiki/Contract), [Technology tree](https://wiki.kerbalspaceprogram.com/wiki/Technology_tree), [Science](https://wiki.kerbalspaceprogram.com/wiki/Science), [Strategies](https://wiki.kerbalspaceprogram.com/wiki/Strategies), [Kerbonaut](https://wiki.kerbalspaceprogram.com/wiki/Kerbonaut), [Kerbal Space Center](https://wiki.kerbalspaceprogram.com/wiki/Kerbal_Space_Center), [Game Difficulty](https://wiki.kerbalspaceprogram.com/wiki/Game_Difficulty).
- [The radio](The-radio.md): whether a probe can be steered and its science sent home.
- [Multiplayer](Multiplayer.md): a career on a LunaMultiplayer server (no tourist or rescue contracts there).
- [Tools and autopilots](Tools-and-autopilots.md).
