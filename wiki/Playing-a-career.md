# Playing a career

In a career game the AI has more to read than the ship: contracts to fly, research to choose, buildings that limit what can be launched, a crew. Six tools give it what the space centre shows the player. Everything that spends the career's funds, science or reputation is done only on the player's word, with the cost said first.

| Tool | What it gives |
| --- | --- |
| `ksp_contracts` | `list`: the contracts on offer and the active ones: what each pays (advance, completion, failure), its deadline, and every objective with its state and, where the game holds one, the exact target (the body, the part to test, the orbit, a waypoint). `expires_in_days` and `deadline_in_days` count the game's own days: **6 hours each** when the game shows Kerbin time (its default), 24 when it shows Earth time. `accept`, `decline`, `cancel` (`confirm: true`: it costs the failure penalties). |
| `ksp_research` | `list`: the science, the nodes researched and those that can be next, each with its cost, `can_research_now` and `why_not` ("needs 19 more science"), and the parts it gives; `rnd_cost_limit`, the dearest node R&D's level allows (100 at level 1); `part=...` says which node gives a locked part; `id` one node in full. `research` spends science on a node; `buy` spends funds on a researched part, unless `parts_come_with_research` is true (then there is nothing to buy). At the space centre or in the VAB/SPH. |
| `ksp_milestones` | The world firsts: done, and still open for each world reached (flyby, orbit, landing, flag, return ...). Each pays when done; some contracts ask for one. |
| `ksp_space_center` | `buildings`: each building's level, what it allows now and at the next level (the pad's and runway's mass and size, the VAB's part limit, Mission Control's contract limit and flight planning, the Astronaut Complex's crew limit and EVA ...), each upgrade's cost (read at the space centre; elsewhere the reply's `note` says so), and whether manoeuvre nodes are available. `strategies`: the Administration building's. `upgrade`, `activate`, `end`. |
| `ksp_crew` | `list`: the roster (role, level, experience, courage, where each kerbal is), the applicants, the crew limit, the next hire's cost. `hire`. |
| `ksp_science` `archive` | What the career has collected and what is left on every world, by situation and biome, with the best next results. Read only, in any scene. Values are as recovered; transmitting gives less. `all_experiments` adds the experiments not available yet and why (no researched part, R&D's level), but not what they would give. Its `eva` line gives the Astronaut Complex's EVA rule when EVA is limited. |

## How a mission is planned with them

* **Contracts first.** Their objectives say what to fly and where. Accept a contract only when the mission in hand will complete it. `ksp_events` reports each objective as "now met" or "no longer met" as it happens: some hold only while a condition lasts (a part test's height and speed window), and the moment all are met at once is the moment to act. A completed contract pays at once.
* **Then the buildings.** The craft has to fit the pad's mass and size and the VAB's part count; the mission may need manoeuvre nodes or EVA. **Manoeuvre nodes need Mission Control's flight planning and the Tracking Station's patched conics:** until both are upgraded, `ksp_plan`, `ksp_execute_node` and a flight plan's `plan` step are refused, and burns are flown by hand (`ksp_attitude`, the throttle, a `wait` on the orbit).
* **Then the parts.** A part `ksp_parts` marks locked needs research: `ksp_research` `list` `part=...` says which node, what it costs, and whether it can be had now.
* **Then the crew.** Who is free, and whether the mission needs a role (a scientist resets experiments, an engineer repairs).
* **Where to go for science:** `ksp_science` `archive`, with `body` for one world in detail.

## The launch checks

`ksp_launch` runs the game's own pre-flight checks first, as the Launch button does: the part count against the VAB's or SPH's level, size and mass against the pad's or runway's, experimental parts, the cost, the site working, a control source aboard. A failed check the player could not launch past refuses the launch; a warning refuses it too unless `anyway: true`, given only on the player's word. `check_only: true` runs the checks and launches nothing; its control-source test uses the crew the launch would take (`uncrewed`, `crew`, `crew_count`), named in `control_checked_with`. The bridge never lets the game pick the crew: name them with `crew`, count them with `crew_count`, or ask for empty seats with `uncrewed: true` (or `crew: []`). With none of these, a craft a probe core can fly launches with empty seats, and one that needs a pilot is refused with "Who flies?". The reply's `crew_aboard` lists the kerbals really aboard; read it before lift-off. `ksp_build` and `ksp_craft` `info` report the same checks in the editor, with the crew the editor puts aboard: an uncrewed launch needs a probe core, so check it with `check_only` and `uncrewed: true`. With no kerbal in a command pod and no probe core, the craft's `comms` note says so ("No control source"), not "No signal".

## Limits

* **EVA and flags:** the bridge lets a kerbal out, or plants a flag, where the Astronaut Complex's level would not let the player (at level 1, out only on Kerbin's surface). Check the building's level first (`ksp_space_center` `buildings`, or the archive's `eva` line).
