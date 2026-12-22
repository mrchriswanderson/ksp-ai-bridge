# Changelog

What this fork adds to [KSP AI Bridge](https://github.com/IshiakiZ/ksp-ai-bridge), by release. The wiki (`wiki/`)
describes how to use each tool; `wiki-orig/` is upstream's wiki, kept for comparison.

## r4 (2026-12-22)

- `ksp_drive` to a vessel arrives. A drive with a vessel as its target counted that vessel as an obstacle from 14 m out and went round it for ever; now the target is the goal, and `stop_distance_m` (0 to 500) is the gap between the two craft. Under 10 m the last 10 m are driven at 0.25 m/s (brakes over 0.3). With 0 the rover drives on until it touches, the last metre at 0.4 m/s: an armed Klaw or a port that takes hold ends the drive as arrived ("touched ... at 0.43 m/s and the two are now one craft", with the count of joined parts), also when the game then flies the joined craft and that craft has no control of its own. A Klaw that is not armed is said in a flight event at the start, and a rover that stands against the target for 5 s with no hold ends as arrived and says so. On the Mun an armed Klaw took hold at 0.43 and 0.47 m/s and not at 0.25.
- `ksp_drive` without a speed holds 8 m/s x the square root of surface gravity, within 2 to 8 m/s (Kerbin 8, the Mun about 3.3, Minmus 2). At a fixed 8 m/s a rover bounced over the Mun's ground, lost a part and tipped over.
- `ksp_eva board` stops at KSP's "Dump Experiments" question and names it. When the part already holds an experiment of the same subject as one the kerbal carries, KSP asks before boarding and the kerbal stays outside; the program kept trying and failed as if the hatch were blocked. It now names the question and its buttons and says how to answer (`ksp_ui click_dialog`, or store the data first).
- `ksp_build` poses robotic parts at their targets. The builder set a hinge's or piston's target without moving it; once the editor had opened that file, the joint turned alone in flight and the parts on it flew where they were built. Now the editor turns the joint and the parts on it together, the file records where the joints really are, and a servo built locked is posed too. Building, opening a craft and `craft_info` warn about a robotic part whose joint and the part on it are turned or moved apart (a file from an older build).
- `ksp_dock` text: the target holds its attitude only while it is the active vessel. After the switch to the docking craft it turns slowly, so dock soon after the switch; a quick approach to about 100 m costs less monopropellant than a slow one that follows the turning port.
- A node's preview gives the closest pass to a target planet on the leg round the Sun. A burn out of a Kerbin orbit toward Eve leaves Kerbin first, and only the next leg can pass Eve; the preview looked at the first leg alone, so a plan that missed said nothing. It now follows the path to the leg that circles the target's parent and gives the closest distance, when, the relative speed and whether it is inside the sphere of influence.
- Auto-staging never throws away an engine that can still burn. `ksp_execute_node`, `ksp_ascent` and `ksp_land` stage by themselves when no engine runs; an engine with staging switched off (to be lit by hand) counted as "waiting in a later stage", and the decoupler above it was fired. Now such an engine does not count, and no program fires a stage that would drop an engine that burns or still reaches its propellant, unless that stage lights it; the refusal is logged once ("did not stage: ...") and the failure says what would have been dropped and how to light it. A flamed-out engine never blocks staging, and the AI's own staging (`ksp_control stage`, a flight plan's stage step) is never refused: when it drops an engine that still had propellant, the flight log says so.
- `ksp_plan transfer` to an asteroid (or any craft) round the Sun from a planet's orbit: the window and the ejection burn are planned as for a planet, aimed at the target's closest pass (`closest_approach`, `windows_every`). `ksp_plan correct` takes a craft or asteroid round the same body as its target and plans the least burn that brings the closest pass nearest.
- `ksp_vessels action=asteroids` lists asteroids and comets (name, kind, size class, tracked, when an untracked one fades, orbit) with the tracking station's limit; `action=track` and `untrack` do what the tracking station's Track Object button does. An untracked object fades out of the game in 1 to 20 days, and no tool could track one.
- `ksp_sim state` says plainly when the craft has no parts left (destroyed) and where to read why; it used to read only "parts 0, mass 0", which looked like a craft spawned empty.
- `ksp_sim place where=flight`: the text and the speed field say that the speed is over the turning ground, so an orbital speed needs the ground's eastward speed taken away first (Kerbin 175 m/s at sea level), that it works at any height, and to read `now.orbit` back.
- `ksp_land` on a heavy, slow-turning craft. A 42.6 t docked stack wandered 30 to 57 degrees off its pointing, got no braking for 12 s, passed the spot and then crept back and forth over it for 332 s until it ran out of oxidizer. Now the braking keeps the cosine share of thrust while turning at any speed (so the gimbals keep turning the craft); the braking curve and the steering gains scale with the craft's turn-round time (light landers fly as before); and the chase over the spot has a limit, after which the craft descends and steers the rest of the way, walking back at up to 2 m/s. The same stack offline: stopped 18 m from the spot and landed 16 m off with 91 m/s of dv left. samples.csv gains `point_err_deg`, `point_to_pitch_deg` and `point_to_heading_deg` under any attitude hold.
- `ksp_part_action` "Control from Here" is read back from the craft's reference part: it said NOT DONE, with a reason meant for EVA-only buttons, although the control point had moved.
- `ksp_part_action set` with `part=all` (or a name that fits parts of several kinds) keeps each part to its own range: one field name can live on parts with different ranges, and the value was kept to the first part's (a hinge's `targetAngle` of 88 set together with a docking port's `targetAngle`, its alignment angle, came out as 15 on the hinges too). The reply now says which kinds of part took the value (`changed_by_kind`), each kind's value and range when there are several (`value_now_by_kind`), and warns that the same field name can mean different things on different parts.
- The flight record's samples.csv has ten more columns at the end: the whole orbit finely enough to work out where the craft is at any time (`lan_deg`, `argpe_deg`, `inc_fine_deg`, `ecc_fine`, `sma_m`, `mean_anomaly_deg`), and the next part of the game's predicted path (`next_patch`, `next_body`, `next_pe_m`, `next_in_s`). Before, the node and the periapsis angle were missing, so a turn of the orbit about the planet's axis showed in no column, and an encounter's predicted periapsis was not recorded at all.
- `warp` refuses an argument it does not read, before it does anything, naming the ones it takes. It used to ignore one: a request meant only to check a jump (`{"check": true, "seconds": 89300}` sent straight to `warp`) warped the game for real. A flight plan with such a step is refused when it is loaded, not when the step runs. Words for a reader in a plan step (`note`, `comment`, `label`, `why`) are still allowed. The check that only reports what a jump would do stays `warp_check` (`ksp_warp check=true`).
- Each build carries the git commit it was made from, so you can check which build a game runs: the start line in KSP.log reads `[AIBridge] v0.11.0 (fork v0.11.1 r4-pre, commit 6926b56, sha256 90727f78a5de) listening ...`, KSP's own list of mod DLLs shows `v0.11.1 r4-pre 6926b56`, and `ksp_status` gives `bridge_commit` ("+changes" when built from source files that differ from the commit). `ksp_status` now gives `mcp_hash`, the tool script's hash, in every reply (its other details only in the first and with `all=true`), and `ksp_multiplayer status` gives `lmp_build`, this game's LunaMultiplayer build line with its commit, beside the server's `server_build`.
- `ksp_dock action=abort` stops a running docking or Klaw grab with a brake: the craft brakes to rest against the target on
  its RCS, still facing it, and the program ends at rest ("aborted as asked: at rest N m from the port"). Before, the only way
  out was to turn RCS off, which left a closing craft with nothing to stop it.
- `ksp_plan rendezvous` meets a target that is higher or lower where they meet. One phasing burn brings the craft back to the
  height it burned at, so a target 2.6 km higher was missed by 2.6 km however the burn was tuned. Where that gap would be more
  than a few hundred metres the plan now has two nodes (`burns: 2`): the first takes the far side of the orbit to the target's
  height, and the phasing burn is made there, half an orbit on. The reply adds `burns`, `dv_total`, `meet_ut` and, for two
  burns, `height_gap_m`; `min_lead_s` (the earliest burn) now reaches the planner from the tool. The text said one to four
  orbits; it is one to eight.
- `ksp_dock` (and the Klaw) size their speeds on the push the RCS thrusters really give, measured as they fire, not on
  their rated thrust alone. `speed` is now the top speed at every range (it was the lowest speed far out, up to 8 m/s);
  without it the docking goes up to 2 m/s near the target and 5 m/s far out. A 9 t craft whose four RV-105 blocks sat off
  its centre of mass was rated 0.44 m/s2 but moved at 0.07: on speed=1 it reached 5.4 m/s from 300 m, passed the port and
  ran out of monopropellant. Now the braking and the final approach follow the measured push; an event says when it is
  under half the rated push (blocks off the centre of mass hold the attitude against each other: spread them ahead of and
  behind it) and when monopropellant lasts under 2 minutes, and with only enough left to stop the docking stops short of
  the port and fails at rest. The program's detail shows push_m_s2, push_rated_m_s2, mono_left and mono_per_s.
- `ksp_eva action=chute` arms a kerbal's parachute in the air with its own Deploy button, and `let_go chute=true` arms it
  as the kerbal lets go of the ladder (a bail-out). After a bail-out at 3.2 km the parachute stayed stowed unarmed and the
  kerbal hit the ground at 136 m/s. The EVA status shows the chute's state. Both arm the parachute only once the kerbal is
  20 m clear of every craft and not tumbling, waiting for that up to 6 s (not below 1,500 m above the ground): armed 0.8 s
  after letting go, 3.6 m from a pod falling 5.5 m/s faster, the parachute was cut by the game within a second, the kerbal
  tumbling. The reply says how long it waited and why, and a parachute cut while the call lasts. Each parachute event
  on a kerbal names the kerbal's state and the nearest craft, and an event says when a kerbal in the air starts or stops
  tumbling.
- `ksp_execute_node` no longer chases a small node with wrong-way thrust. Its steering throttle (a small throttle that lets
  the engine's gimbal turn a craft that does not turn by itself) now uses at most a quarter of the node's dv (1 m/s at
  least), and none at all more than 90 degrees off a node under 20 m/s; past that the craft must turn by itself, and the
  burn fails after the wait limit, saying why. The stop for a node that keeps moving comes after the plan plus a quarter
  plus at most half the node (1 to 15 m/s), not a flat 15 m/s. A 1.9 m/s node, its craft 103 to 121 degrees off and not
  turning, was steered for 45 s and burned 17 m/s.
- `rocks` leaves out a rock a kerbal has taken (`taken_not_listed` counts them); it was still listed, 0.7 m away, after
  the pick-up. Its `next` says how a kerbal takes a small one: the kerbal's own menu shows "Pickup <name>" within about
  1 m, and `part_menu_press` on the kerbal with label "Pickup" takes it as science data on the kerbal.
- `part_menu_press` no longer fails after a press that removes its own row from the menu (a kerbal's "Pickup <rock>"):
  the rock was taken but the reply was a NullReferenceException. The reply says `row_gone` when the pressed row has left
  the menu.
- `ksp_control` says which way RCS translation `z` moves the craft: -1 forward, toward the nose of the part the craft is
  controlled from, +1 back.
- `ksp_dock` `undock` releases a docked pair from its child port, where the craft's part tree joins the two, whichever
  port of the pair is named, and fails with the ports' states when nothing came apart. An undock with no port named, of a
  pair the other craft had docked with, left both ports "Disengage" and the craft whole, and the reply still said
  "undocked"; a pair left like that is set back and released by the next `undock`. With no port named, a docked pair goes
  before a port joined in the editor (that one is decoupled). `ksp_dock` `ports` says which side of its pair each port is
  (`side`), a pair left joined (`stuck`), and an extra joint (`extra_joint`).
- A flight plan can watch beside a running program and end quietly: a wait step's `expire_if` ends the plan as done when
  it holds, the steps after it are skipped, and nothing is stopped (no program, throttle, warp or hold is touched). An abort
  watcher beside `ksp_ascent` had no quiet way out: it ended on a failed `require` once the guarded part of the climb was
  over, and the safe stop that follows stopped the ascent too, at 53 km. `ksp_flight_plan` `abort` now says that it stops
  the running autopilot program, whoever started it; with `keep_program: true` it ends the plan only.
- Conditions for an automatic abort: `nose_off_airflow` (the whole angle between the nose and the airflow), `aoa` and
  `sideslip` (its two parts, as the flight record's `aoa_deg` and `sideslip_deg`) and `turn_rate` (degrees a second), each
  with `_above` and `_below`, none of the angles known below 12 m/s through the air; and `part_lost: true`, once the craft
  flown has lost a part since the wait began (destroyed or come off by force; staging does not count). The flight record
  has the whole angle too (`nose_off_airflow_deg`): an abort watcher's 10° bar fired on a craft whose whole angle swung
  to 10° in a good climb while `aoa_deg`, the pitch part alone, read -5.
- Outside a career, `preflight` says which building levels a career would need for the craft (`career_levels`: the launch
  pad or runway level for its size and mass, the VAB or SPH level for its parts). A sandbox has no building limits, and a
  craft rehearsed there, 41.3 m tall, was refused by a career's level 2 pad (36 m).
- `ksp_land` hops to a far spot instead of creeping there. Aimed from a short ballistic hop on Minmus (15 km, begun nearly
  straight up), the landing held its height and crept toward the spot at 25 m/s for 700 s, hovering at a twentieth of the
  throttle: 340 of the hop's 460 m/s (twice; an ideal hop costs about 176). More than 3 km from the spot and slow, it now flies
  a ballistic hop toward it (leaving at 45°, gravity less the curve's share) and brakes there as after a de-orbit; said in a
  flight event with the hovering it saves.
- `ksp_part_action` reads what it sets. `menu` gives the range of each slider and axis field and lists axis fields the menu
  hides behind an "auto" toggle (a landing leg's friction could be set but not read); `set` keeps a number inside the
  field's range (saying so) and replies `value_now`, the value as the part holds it.
- `ksp_drive` no longer drives away from its target when its steering test says nothing: a heavy rover that turned under 2°
  in the test took the sign of the noise, steered the nose away until the target sat behind it, and ran straight away (its
  distance to go grew from 53 to 108 m, twice). A test that small keeps the usual steering, and on the way the steering turns
  round (at most twice, each said) when the target keeps falling further off the nose with the wheels hard over. A wheel
  damaged on the way stops the drive with the brakes on and names it; a wheel damaged before is said at the start and in a
  "not moving" failure.
- `ksp_vessel` says when the game's delta-v cannot be trusted because spent engines are still on (`dv_note`): an ascent that
  kept two dry boosters on read 6,628 m/s just after their flameout, more than the 4,640 at lift-off, and 1,271 once they
  were staged away.
- `ksp_ascent` jettisons a payload fairing once the air is thin. The auto-stager fires a stage only for its engines, so a
  fairing shell staged last rode a whole ascent and was fired by hand at 60 km. A next stage holding fairings and nothing else
  that staging fires (no engine, decoupler, docking port, clamp or parachute) now comes off above 85 % of the air's depth with
  the air pushing under 0.5 kPa (59.5 km at Kerbin), in a flight event; `fairing: false` keeps it on.
- `ksp_land` warns of a lander that turns too slowly with its engine off (`turn_warning`, and a flight event): a 9 t, 33 m tall
  hopper with only a probe core swung up to 75° between its braking and its final hover and tumbled at touchdown; two reaction
  wheels landed it 1 m from the aim. The warning gives the time a 90° turn takes on the wheels (and RCS when it is on) against
  the craft's moment of inertia, over 45 s (the tumbling hopper needed 62 s; a 4.8 t lander that turned in 28 s landed well).
- Landing predictions that hold from one reading to the next. Two readings of the same coasting capsule, one 8 s after it
  separated in flight and one after a quickload of the save made there, came down 21 km apart: the drag figures are now worked
  out again for every part that goes on, by the game's own rules, not taken as they stand. The parachutes open on paper as
  `ksp_land` opens them, so `landing` and `predicted_landing` say where and when they open and the touchdown speed, and
  `charge_warning` counts to their opening. Predictions leave out the stages before the parachutes whenever there are
  parachutes (a Mun return still carrying its lander legs was predicted whole and "would skip back out"), `ksp_plan return`
  takes `stage`, and `ksp_land predict: true` gives the drag area part by part. `ksp_land` given a spot it cannot aim for
  says plainly that the landing has started anyway.
- A capsule that will run flat before its parachutes is warned of. `ksp_land` and `ksp_plan`'s `landing` replies give
  `charge_warning` when the charge will not hold the attitude to the parachutes (counting the batteries dropped with the stages
  before them): a 10 EC capsule ran flat at 35 to 44 km in two aimed landings, was not held tail-first from there and came down
  6 to 9 km off. A program that loses control of its craft says so in a flight event ("control lost at 44.2 km, in the air: no
  electric charge"). The charge stop no longer stops a program's own physics warp, which saved nothing and was set again at once.
- Where a capsule comes down, and aiming it on the way home. A capsule coasting home from the Mun or Minmus had no landing
  prediction: its splashdown point was unknown until it landed. `ksp_plan return` and `correct` now give `landing` (latitude,
  longitude, biome, water or ground, when, peak g, and the nearest water along the track either way) for the craft as it will
  be after the stages before its parachutes; `ksp_land` gives it as `predicted_landing` when no de-orbit burn is flown, and
  `predict: true` gives only that. `ksp_plan correct` with `lat` and `lon` (or `place`, or a landed craft as `target`) aims the
  landing: the small burn that brings it to the spot with the periapsis inside an entry corridor (35 to 65 % of the air's depth:
  24.5 to 45.5 km at Kerbin). Entry predictions now take the air's warmth along the way, as the game does from the craft's own
  position, not the spot's as it stood when planned (the ground turns 1° a minute on Kerbin), and find the top of the air on any
  path, a day out on a hyperbola included.
- A transfer to Minmus reaches it. Minmus's orbit is tilted 6° to Kerbin's equator, and a transfer burn alone passed it
  by thousands of km unless Minmus was near the crossing of the planes on arrival, so the plan was refused. `ksp_plan transfer`
  now adds a second node, a correction where it costs least (where the coast's distance equals its semi-major axis: about
  37,000 s after the burn, 12 to 14 m/s against 58 to 64 m/s soon after it), with `correction` in the reply (`correction: false`:
  the burn alone). `ksp_plan correct` with no time given on the way out to a moon tries that point too and keeps the cheapest
  burn that passes; a fast (hyperbolic) transfer gets its correction a third or two thirds of the way, and a transfer that costs
  over 5 % more than a plain one says so (`note`). `ksp_warp`'s `warped_s` counts only the time gone forward, with `clock_set_back_s` when the clock was set
  back during the warp (it read -4,594.8 s after a spawn in a sandbox).
- `ksp_execute_node` tells the gimbal's steering apart: a craft that cannot turn by itself is steered onto the burn by its
  engine's gimbal at a small throttle from the burn's planned start, and the result now gives the m/s spent so and the worst
  pointing error while steering apart from the burn's own (a 40 m/s node read 46 m/s given and a 90.3° peak error, all from the
  steering). The build guide says a bare probe core on top heats in the climb.
- Entry predictions use the game's own air temperature. The day/night share of the temperature offset was a copy that
  left out how the game stretches it at every latitude and its season terms, so away from the equator the predicted swing
  in air temperature and density was too narrow (by about cos latitude: 0.7 at 45°). The bridge now asks the game
  (`CelestialBody.GetAtmoThermalStats`, `GetFullTemperature`).
- A return from a moon finds its window. `ksp_plan return` takes `in_seconds` or `ut` (the burn is searched from then;
  both were ignored), and `max_dv` searches ahead over half the moon's orbit for the earliest return within it, said in
  `window` with the cheapest found; a return that comes home on a hyperbola is refused when its periapsis is above the air, and warned of (its speed at the edge of the air) when it dips into it. From a polar Minmus orbit a return cost 653 m/s after a survey and none under
  1,952 m/s a day later: the orbit's plane lines up with Minmus's motion only twice in each of its orbits.
- Science by the biome. `ksp_science` `survey` runs the chosen experiments by themselves each time the craft comes over
  a biome, or into a situation, whose result is neither aboard nor full in R&D, puts each result into a science box and
  makes the experiment ready again, so one warp over a world fills the box; its end (box full, another craft) ends a
  wait. `collect` moves results into a box and names the ones it refused (the subject is in the box already: the part
  keeps the copy and refuses every later run until reset), and the box's own Collect All says so too. Waits and flight
  plans can stop on `biome_changed`, `biome`, and `latitude`/`longitude` above or below. A Mun gravity survey without
  it was a 600-step plan of warp, run, collect and reset for 150 blind samples.
- More time to act before the air. A warp stops 180 s before an atmosphere entry instead of 30 s (`air_lead_s` sets it,
  10 to 900 s): on a multiplayer server, where the game never waits for the AI, two of its calls fit. And AI Freeze
  (Realtime AI off, offline) also holds the game while the craft coasts, with nothing of the AI's flying it, toward the
  air or the ground within 60 s. An AI that thought 70 s after a warp's 30 s stop found its capsule burnt before its
  staging command came.
- Every staging says who fired it and why: "stage 2 activated by the bridge: auto-stage, the next stage drops engines
  that have flamed out (RT-10 x2) while 1 still burns", or "(not by the bridge: the player, the game or another mod)".
  `ksp_control stage` refused with "No stages left" says when the stage list emptied because the craft lost parts (a
  capsule's decoupler burnt off in an entry while the AI was still thinking, which read like a staging bug).
- `ksp_land` looks for ground the craft can stand on. Aimed at a spot on an airless world, it reads the slope there and how
  far this craft can lean before it falls (its legs, measured when they are down, and its centre of mass); ground steeper
  than 40 % of that lean (5 to 12°; 8° with the legs folded; or `max_slope_deg`) moves the aim to the nearest flat enough
  ground within `flat_within_m` (250 m), never onto the vessel it lands beside, before the de-orbit burn is planned. The reply's `ground` gives the slope, the lean and the move, and the landing's result gives
  the slope it came down on. Landers had come down cleanly on 18-20° Mun ground and tipped, hopped and slid 45-65 m.
- `ksp_land science_on_touch`: experiments named there run in the first physics step the craft is landed or splashed,
  so a bounce or a slide off steep ground no longer takes the landed reading away (one run 3 s after touchdown read "in
  space low" after a bounce). What ran, the situation and biome, and the data a moment later are flight events and part of
  the landing's result. Experiments are found by id, title, part title or part name.
- No warp runs the battery flat. The warp watch reads the electric charge in every frame of a warp, `ksp_warp`'s own or
  any other: when it falls fast enough to reach 5 % of the capacity (the rate measured over a tenth of an orbit; not in a
  shadow with the panels out; lifted again when the charge stops falling; `charge_stop=false` turns it off for a warp),
  the warp ends there, saying the charge, the rate and the time to empty, and naming a probe core that is not set to
  hibernate in warp (a satellite's 210 EC were gone in a
  20,000 s coast with no word, the craft dead 2.2 Mm from the Mun).
- Smaller fixes from the test flights. A program whose craft is destroyed stops instead of flying whatever the game flies
  next. `ksp_vessels switch` refuses a switch the game will not make (the craft about to crash, in the air) before it lets
  go of the autopilot. `ksp_sim time` waits until the craft that stood on the ground before the jump are set down again
  (the game lifts them a little after a long jump) and says so. `ksp_launch` with no craft open in the editor says so and
  lists the save's craft. An engine left lit with no propellant to reach (a contract's Run Test on a carried engine) is no
  longer counted as a working engine, and the Run Test reply says the engine is lit, or shuts it down again when it has no
  fuel. `ksp_dock` refuses when no RCS thruster can reach its propellant (it used to try for 25 minutes); `ksp_drive` has
  a time limit (`time_limit_s`) and reads a tip-over only once it lasts 1.5 s. `ksp_plan transfer` warns when the burn
  takes a good part of an orbit (the plan is an instant burn, so a long burn misses: short burns at the periapsis first).
  `ksp_sim copy_from_server` outside flight says to switch to a craft first.
- "Finished" now means the goal was met. `ksp_ascent` no longer reports "in orbit" with the periapsis in the air (or, on
  an airless world, under the highest ground): a circularisation that ends that way burns on to round the orbit off at
  the height reached, and says so; it fails if the craft sinks below that height first. An airless `ksp_land` whose craft
  lies more than 30° from upright after touching down fails as "tipped over" instead of finishing "landed", and so does a
  landing with air for a craft with legs or wheels (a capsule on its side is still a landing). The landing with air keeps
  its first touchdown's speed, and a leg's bounce no longer sends it back to its descent and restarts the settling.
- Conditions can be asked to hold for a while: `"for_s": N` beside the conditions of an `until` or an `abort_if`
  (`ksp_wait`, a flight-plan step, a plan) makes them count only once they have held N game seconds without a break. An
  `abort_if` on `g_force` holds 0.25 s unless `for_s` is given: one physics frame at a throttle cut read 8.28 g and stopped
  a flight. A flight plan's `until` and `abort_if` are checked in every physics step too (the safe stop in that step), not
  only once per rendered frame. A step whose engines stop with the throttle still open (out of fuel, flamed out, no thrust
  for 4 s) fails instead of waiting up to 30 minutes for an `until` that cannot come.
- No warp goes into the ground. `ksp_warp` by time (`seconds`, `ut`, `to`) stops 30 s before the craft's path meets the
  terrain, looked up along the path as the world turns under it, and checks again as it goes; the reply's `ground` says
  where and when. Before, a warp by seconds on a Minmus descent carried the craft into 3,123 m high ground at 176 m/s.
  A watchdog does the same for every other warp on rails: a program's (a landing's coast to the braking point now stops
  before a ridge on the way), one `ksp_warp` left running, and the player's own; it slows the warp a step at a time and
  stops it, a flight event.
- A warp by `rate` has stops: `seconds` or `ut` given with it end it there (it slows down to arrive), and it ends 30 s
  before the atmosphere unless `into_atmosphere`, at a change of sphere of influence, 30 s before the ground on rails, and
  when a `ksp_wait`'s until is met (the wait's reply says so). The reply's `stops` lists them. Before, a rate warp set the
  rate and nothing ended it.
- Burns wait for the craft to point, with a limit, and say so. One alignment gate is shared by `ksp_execute_node`, the
  ascent's circularisation, the braking for parachutes and the airless landing's braking: while the craft turns, the
  throttle waits (a braking burn pushes with the share that goes the right way, the cosine of the error); a craft that
  does not turn back by itself gets a small throttle (10 %) so its engine's gimbal can turn it, as a craft with no reaction
  wheel needs. Before, each held the throttle at 0 beyond its own angle with no time limit, and the phase still said
  "burning" or "circularising": an ascent sat 88 s at throttle 0, 36° off, while the craft fell. Status and the
  `ksp_wait` brief show `waiting_for` ("throttle 0 while turning: 34° off the burn for 12 s") and the pointing error; a
  flight event says it after 5 s. `wait_limit_s` (default 60 s) bounds it: past it the burn and the ascent fail with the
  reason, the braking for parachutes is given up, and the airless braking says so and goes on. `time_limit_s` stops any
  of these programs after that many game seconds.
- `ksp_execute_node` opens the throttle once the craft points within 5° of the burn (20° after that, 45° for the last
  20 m/s), late rather than off the burn; before, it burned at the planned start whatever the angle, and a burn under
  20 m/s counted as aligned within 45° from its start (a 19.1 m/s de-orbit swept 125° in its 4 s burn and landed 12 km
  short). The warp ends early enough for the craft to turn round (12 s plus its turning time, at most 45 s). A node more
  than `late_limit_s` in the past (default 30 s) is refused; before, it was burned at once and reported "burn complete".
  The result gives the peak pointing error under thrust and how late the throttle opened. The throttle cut for a craft
  that the thrust turns away now needs half a second off the burn (one frame's jolt at staging used to cut it to 40 %
  for the rest of the burn). `tolerance` is passed by the tool.
- Electric engines: `ksp_execute_node` says before the burn when the charge will not last (the charge the burn needs,
  what is stored, what the panels and generators make now, panels not extended), names an empty battery when the engine
  stops (it said "ran out of propellant" with the xenon there) and where the orbit is left, and lights such an engine
  again at the next `ksp_execute_node`; before, it stayed flamed out until it was shut down and activated by hand.
- After `ksp_sim` drops stages without `activate_engines`, the reply lists the fired stages' engines that are not lit
  (`engines_not_lit`), and `ksp_execute_node`'s "no engine is running" names them and how to light them.
- `ksp_ascent` passes `max_aoa` (read by the plugin, not passed before).

- `ksp_plan` checks the whole path of a transfer to a body, a return and a correction before it keeps the node, and
  refuses one that fails, removing the node: the body is reached with no other body's sphere entered first, the path gets
  to its periapsis there rather than leaving the sphere or meeting a moon before it, a return falls home rather than
  climbing far beyond the moon's orbit first, and the periapsis is within 2 km or 5 % of the one wanted. The error gives
  the reason and the best path found, so a flight plan's `plan` step fails instead of flying it; `keep: true` keeps such
  a node, with `ok: false` and `problems`. Every such reply has `ok` and `path` (each patch after the node: body, how it
  ends and when, periapsis reached or not and when, apoapsis beyond the sphere or not), and the arrival gives the
  periapsis wanted; a return also gives its apoapsis and when the periapsis comes. The return's search no longer settles
  on a burn that leaves a moon outwards: one from Minmus met the wanted Kerbin periapsis on the far side of an apoapsis
  beyond Kerbin's sphere, and the craft left for the Sun. Before, these plans scored the first patch around the body by
  its periapsis alone, warned when there was no encounter and left the node in place.
- `ksp_plan return` burns partly sideways (normal) where that helps, so it reaches the wanted periapsis from an inclined
  moon orbit too: from a 20° Minmus orbit a prograde-only burn left so much sideways speed round Kerbin that the best
  periapsis was 1,321 km (the path check refused it). Its search no longer moves the burn to less than a minute ahead.
- Every part must touch the part it is attached to. `ksp_build` refuses a part whose mount point is more than 5 cm off its
  parent (by its `outset` or `shift`, or a copy round a parent that is not round), where it used to warn: the game joins
  such a part across the gap as if by an invisible stiff arm, and landers had been flown with their legs 0.5 m off their
  tank. The launch check tests any craft the same way, one put together by hand or loaded from a file too (`attached`,
  each part off its parent in `gaps`: in the `preflight` of `ksp_build` and `ksp_craft info`, and `ksp_launch
  check_only`), and refuses the launch whatever `anyway` says; while connected to a LunaMultiplayer server always, so no
  such craft is sent to the server. Offline, `allow_gap: true` launches it for an experiment, said in the reply
  (`gaps_allowed`) and marked in the flight record (`launched_with_gaps`). In flight `ksp_structure` lists any such part.
- A rocket's build reply says whether the air keeps it pointed into the airflow (`aero_stability`): where the air's push
  acts against the centre of mass, stage by stage at the start and the end of each burn, Mach 0.5 to 2, from the game's
  own drag cubes, body lift and fin curves, with what to change when it is unstable. A satellite with radial payload on
  its top tank had turned over at Mach 0.92 to 0.97 on every try, with or without extra fins and nose cones.
- `ksp_ascent` notices when the air turns the craft more than 10° away from the airflow: it says so, points the craft
  into the airflow and holds below that Mach number until the air is thinner; still tumbling after 2 s, it ends saying
  why ("aerodynamically unstable" and where), not "out of propellant" as before. It also says when the craft rolled 20°
  or more before the turn.
- Auto-staging drops burned-out boosters beside a burning core even when no engine waits to be lit above them (a probe
  with no engine of its own on a core with two side boosters carried the empty boosters to burnout and fell short of orbit).
- A maneuver burn that takes more than one stage is timed across them: each stage's own thrust, Isp and mass from the
  game's stage figures, and the burn starts so that half its delta-v is given by the node. Before, the engines lit at
  the start carried the whole burn: a 430 m/s burn was timed at 42 s on a stage with 16 m/s left, the next stage then
  burned 120 s, and the Mun periapsis came out at 425 km instead of 40. The node's reply gives `starts_before_node_s`,
  and for a burn across stages `burn_stages` and what the stage firing now has; `dv_short` when the stages lack some.
- Heat is told as it rises: a flight event "heat" when the hottest part passes 80% and again 95% of the temperature that
  destroys it (both its temperatures, how fast it rises), which ends a wait; `heat` is a value `ksp_wait` can watch and stop
  on and a flight-plan step can abort on (`heat_above`); `ksp_structure` says when it measured (`measured_at`) and names the
  hottest part. A probe's entry had gone from 18% to destroyed inside one wait with no word.
- `ksp_warp` from above the air stops 30 s before the craft enters an atmosphere on the way, as the game stops at a
  sphere-of-influence change (`into_atmosphere=true` warps on); a warp by seconds had carried a probe into the air at
  3,000 m/s. The entry is checked again as the warp goes, against the orbit of the moment, and a warp (or a flight
  plan's warp step) that started above the air ends on reaching it at the latest: when the orbit changed during the
  warp, the game's own stop at the air was taken for "rails refused" and the warp went on in 4x physics warp to the
  ground.
- Every stage the bridge fires (`ksp_control` stage, a flight-plan step, auto-staging, the entry and aircraft programs)
  hands the throttle as set now to the parts that come off: "throttle 0" and "stage" as two flight-plan steps in the same
  frame dropped an engine still at 20%, which kept burning behind the probe and pushed it into the atmosphere.
- `ksp_plan` circularize, set_apoapsis and set_periapsis replace the nodes already there, as the other plans do, and list
  them (`replaced`); an old node left in the past had made the new plan's result nonsense.
- `ksp_execute_node` refusing a node that comes after the craft dips into the atmosphere names the ways round it: a node
  before the periapsis, or a low-throttle flight-plan step that ends on the new periapsis.
- `ksp_science` run names the parts whose doors it left open (Science Jr., Goo) and the event that closes them; status
  marks them too. Open doors add drag and take heat on entry.
- `ksp_vessel` (and every orbit in a reply) gives the ascending node and the argument of periapsis, named as a satellite
  contract names them.
- Transmitted science is paid again: `ksp_science run` left each result's transmit bonus (the radio signal's science
  multiplier, which the game fills in only on its own run with the results window) at 0, and the antenna pays transmit value
  x bonus, so every transmission paid nothing. The run now fills it in with the game's value (1, as its own run gives at full signal with no scientist or lab), and `transmit` fills it in for
  results that still have 0 (older saves). `transmit` sends by the antenna's own routine (the one its "Transmit Data" uses
  after its warning), everything aboard or only the parts asked for; the bonus comes from the vessel's signal as
  `ksp_comms` reads it. `status` gives `transmit_value`, `transmit_bonus` (and `transmit_bonus_when_sent` where it is still 0),
  and `value_if_transmitted` counts it.
- `ksp_science transmit` is refused, with the charge needed and the charge aboard, when the batteries cannot carry the
  whole transmission; nothing is taken out of its part (a flat battery lost the data with no credit).
- A launch never lets the game pick the crew: named kerbals, a count, or empty seats; a craft that needs a pilot and
  names none is refused. The reply lists who is really aboard.
- `ksp_status` gives the real time in UTC, when the game was started, and a hash of the bridge build.
- A wait can end on a server chat line with given words, including a line that arrived just before the wait.
- A server the host offers (a private file in the bridge's PluginData) can be joined without restarting the game:
  `connect` saves it in LunaMultiplayer's list first; `servers` lists such servers as "offered".
- `ksp_status` shows how fast game time runs against real time (and the frame rate); a flight event says when the
  frame rate is too low for game time to keep up.
- LunaMultiplayer's window set to start hidden is hidden at the main menu too, not only after joining a server.
- KSP's "What's New" panel is listed with the open dialogs, and `dialog_click button=Close` closes it.
- Installing: how an update reaches an AI conversation that is already running.
- A world first another game in a shared LunaMultiplayer server achieved is in the flight's events too when it
  arrives without a game event of its own ("from another game, received"), such as a first under a world already reached.
- Multiplayer: the clock catching up just after a scene load is counted apart from LunaMultiplayer's other clock jumps
  and is not a flight event.
- Shorter replies: `ksp_status` gives the multiplayer state as a summary line plus what needs acting on (`all=true` for
  everything), and the MCP script's release only in its first reply.
- `ksp_contracts list` gives each offer in one line (`id` or `detail=true` for the full offer).
- `ksp_science archive` gives a world's situations one line each and the experiment list only with `detail=true` (or
  `experiment`, `all_experiments`).
- `ksp_wait` gives a craft at rest's vessel block once, then "unchanged"; the crew check lists the kerbals that agree
  in one short entry each; the AI's own chat lines come back cut short.
- A lost kerbal's return: `ksp_crew list` gives each dead or missing kerbal with its return time (game time, seconds
  from now and the real time) and the crew respawn rule in force; under this fork's LunaMultiplayer that is the
  server's `CrewRespawnSeconds` when it sets one. `ksp_status` gives the server's rule, and `ksp_launch` refuses a
  lost kerbal with the time it is back.
- Multiplayer: the server block gives this game's LunaMultiplayer fork release (`lmp_release`), the server's build
  (`server_build`) and LunaMultiplayer's warning when the two differ (`version_warning`, also in the summary).
- `ksp_craft list` works at the main menu too: it reads the craft files of the save last loaded (after a server,
  LunaMultiplayer's save) from disk, read only, and says which save.
- `ksp_science status` gives `sub_biome` on the launch pad, the runway or another KSC spot: the place the game files
  results under in place of the biome ("LaunchPad", not "Shores").
- Pad and KSC damage in any scene: `ksp_space_center buildings` gives `damaged` ("2 of 5 structures destroyed") and
  whether the building still works; `ksp_vessels list include_debris=true` adds `destroyed`, the last 10 craft
  destroyed in this run of the game with when and why.
- Multiplayer: the warp gate is read from LunaMultiplayer's own copy, so `warp_gate` says open as soon as
  LunaMultiplayer does (it lagged about 4 s); `ksp_wait` can end on `warp_gate_open`.
- `ksp_screenshot` keeps the full-size picture in the game's `Screenshots/` folder, named by the time (UTC) and what
  it shows, and gives the file's name in its reply (`save=false` keeps nothing).
- A craft in `ksp_screenshot`'s `focus` is framed when no distance is given: in the map and the tracking station
  close, with its orbit line and the world below it, not the whole planet; in the flight view by its size. The
  picture waits for the map's camera to arrive; the description gives the map's distance units (6 km; Kerbin's
  radius is 100).
- The craft-list picture `ksp_build` saves (`thumbs/`) is no longer blank: it is taken with the whole craft drawn,
  checked, and taken again once if it came out empty.
- `ksp_control` with `stage` and `throttle` together sets the throttle before the stage separates, so an engine
  dropped with `throttle: 0` no longer keeps burning at the old throttle and pushes the craft.
- A flight plan's `warp` step runs until it arrives: a flight event or a chat line no longer ends it early and counts
  it done, and a long warp is continued. `warp to=soi` fails if the craft is still in the same sphere of influence
  at the predicted change, so the plan stops instead of flying its next steps around the wrong body.
- `ksp_execute_node` no longer chases a node that moved: it refuses a node that lies beyond a sphere-of-influence
  change, the ground or the atmosphere on the craft's path (the warp would carry the craft there), stops without
  burning when the craft enters another sphere of influence or the atmosphere while waiting or the node's delta-v
  changed, and stops burning at the node's delta-v plus a margin (25 % and 15 m/s), each time saying why. Its
  result gives the planned delta-v (measured on the node's own orbit; it was wrong past an encounter) and the
  delta-v given.
- Parachutes are never staged automatically: neither the autostager nor `ksp_execute_node` fires a stage that holds
  one, and `ksp_execute_node` fires a stage only when it lights an engine.
- `ksp_execute_node` refuses a node beyond a sphere-of-influence change, the ground or the atmosphere in its own
  reply (it said "engaged" and failed a moment later).
- `body` beside other conditions on the flight qualifies them: `{"altitude_below": 60000, "body": "Kerbin"}` in a
  wait's `until` or an `abort_if` means "below 60 km at Kerbin". It was one more "any of" condition, so a plan
  started at Kerbin with that `abort_if` stopped at once. A flight plan whose own `abort_if` already holds is not
  started.
- `ksp_ascent` from the ground stages for lift-off only while no engine runs (the pad's first ignition) or to release
  launch clamps, and never a stage with a parachute: on a lander lying on its side it had thrown away the stage with
  the lit engine and its fuel, then the chutes. A craft on the ground more than 45° from upright is refused
  (`anyway=true` flies it), and "could not lift off" says why nothing was staged.
- A joint that breaks on the flown craft names the craft and says whether a part came off ("structural failure at
  ... (it came off ...)") or only a strut or an autostrut gave way ("nothing came off"); only the first is spoken as
  a warning and counted as damage. An autostrut snapping in the first seconds after a warp ends (the craft coming off
  rails) is not reported: the game makes it again.
- An autostrut line waits 2 s of game time and is dropped when the craft came off rails, changed warp or changed sphere
  of influence within 3 s of it, when the joint went with no force, or when the part has an autostrut again: the game
  remaking its autostruts gave about ten false "gave way" lines a flight. A line still told ends "(not made again within 2 s)".
- `ksp_land` on an airless world comes straight down the last metres: below 15 m above the ground it hovers until the
  sideways speed is under 0.3 m/s and the craft within 4° of upright (up to 20 s), then descends slowly
  (`null_drift=false` for the old way). Its result gives the touchdown's vertical and sideways speed and the tilt,
  then and 2.5 s later: a tall lander had touched down drifting 1.5 m/s and 10° off upright, and fell over.
- `ksp_fly`: the throttle under a speed hold works from height and speed together, as one store of energy: a craft
  below its path gets power even when it is faster than asked, one too fast on a descent idles and eases the descent
  (the status gives `energy`). A jet had glided at idle from 285 m, 7.9 km short of the runway, and dived into the sea;
  a first fix with a separate throttle for height made a cruise swing 200 m and 35 m/s every 45 s.
- `ksp_fly` learns the slowest speed a craft can fly: from its elevator (the stick it needs against the angle of
  attack, measured in steady flight, gives the angle full up can hold) or from the wing or the elevator giving out, and
  then holds at least 1.15 times that (`slowest_here`, `speed_target` in the status). A nose-heavy jet could hold only
  3.8° at full up elevator and sank at 60 m/s, where its wings promised 36.
- `ksp_fly land`: the approach speed is 1.25 times that slowest speed in the runway's air when known
  (`approach_speed_from` says how it was found); the craft slows before the glide path, not on it; too fast on final
  with the throttle closed it puts out airbrakes, then goes around for a glide path 1° shallower; it goes around when
  far below the glide path or low over the ground more than 2 km out, or still in the air past the touchdown zone;
  the brakes come on half a second after the touch (a line says when, or why they are held off); the result gives the
  speed at the touch, the roll and whether it stopped on the runway. The reply gives the ground under the approach
  (`approach_terrain`) and warns, with a glide slope that clears it, when the path passes close to hills.
- `ksp_build` stops instead of building a stack that folds back: a part with no `node` is never hung on a node that points
  back into the part below (a heat shield's `direct` node), and stacked parts found inside parts they are not attached
  to are refused with each part's height and node (`allow_overlap` builds it anyway; side parts clipped in: a warning).
  A heat shield on a part's top now sits by its `bottom` rather than its size-0 `direct` node.
- `ksp_build`: a field given at the wrong level (`outset` beside `part`, `rotate` inside `radial`) is moved to where it
  works, with a warning; it had been ignored without a word (a leg's `outset` did nothing and the stance was unchanged).
- A program's end no longer turns SAS back on after `ksp_control sas=false` was sent while it ran (a lander's program
  did, 2 s after touchdown, and SAS held up a craft that would have tipped); `last_program` says where SAS was left.
- `ksp_fly land`, the roll-out: the nose wheel is lowered after the touch and held down (a jet held nose-up rode on its
  main wheels with the wing lifting); the brakes wait for the nose wheel; a log line gives the braking measured and
  where it will stop; when that is past the end it takes off again (touch-and-go) if there is runway for it, else
  brakes on; the flare goes around only before the first touch and while it can still fly (one bounced off the end
  of the runway at 36 m/s and "went around" into the hill beyond). The reply's `wheel_brakes` counts the wheels with
  brakes and warns when none has any; `ksp_build` warns about an aircraft without wheel brakes and `ksp_parts` shows
  `"brakes"` for each wheel (the LY-05 has none: a jet on three of them rolled off the end of the runway).
- `ksp_build`: parts on a ring of copies (`count`) are placed the same on every copy: `side`, `right`/`up`/`forward` and
  `orient` turn with each copy, as in the editor (legs given `right` on four girders had been 0.4 m off the craft's axis,
  and the lander fell over after a good touchdown). A craft with landing legs gets `landing_stance` in the reply: its
  feet round the axis, the centre of mass height over them (full and with the lander's propellant burnt), how far it
  can lean before it tips over, measured with the legs extended, and a warning when it would stand badly. It warns when
  feet point inward (an LT-1 hung under a girder deploys in under the craft: `"rotate": 180` turns it out), the notes
  say which way each set of legs points, a part mounted with a gap (`outset`) is named with the gap, and a mount spot
  that falls between a girder's beams moves to the nearest beam.
- `ksp_science run` runs one copy of each experiment (a craft with three barometers for three places had fired all
  three at the first; `all=true` runs every copy) and says which part ran it; `part` (an id, `part_id` in `status`, or a
  name) picks the part for `run`, `transmit` and `reset`.
- A lost part's flight event says which part and why: its id, the part it was on, its place on the craft (joints from the
  root, metres along and off the root's axis), the cause the game reported (a collision and with what, a crash, heat,
  pressure, g) and the nearest part of another craft within 1.5 m with the gap and the relative speed, and the altitude,
  speed, dynamic pressure and g then. Parts of a craft just separated going within 200 m in the 20 s after a staging
  are listed too ("debris destroyed: ..."). One of six identical tanks had gone 1.1 s after the boosters separated,
  reported as "part destroyed: FL-T400 Fuel Tank" only. A refused quicksave says how to replay such a moment.

## r3 (pre-release, 2026-12-08)

- Launching a craft with nothing staged.
- Oversight setting: a human confirms warnings, costs and career choices, or the AI goes ahead on its own.
- A multiplayer master game joins its server by itself after a start (auto join).
- A contract's objectives show their own rewards.
- Research done by the AI is shared with the other players under LunaMultiplayer.
- Flight plans of up to 600 steps, and how a plan is created and followed.
- Hide and show what is on the screen: the game's interface, the AI Bridge panel and LunaMultiplayer's window.

## r2 (2026-12-06)

- Admin checks and denials: the kerbal check, the locks and the incident hold.
- The MCP launcher: one `.mcp.json` entry that takes up new releases of the tools by itself.
- Terminate and recover a craft from the bridge.
- The time keeper.
- The warp gate: no-warp windows and one warp at a time on a multiplayer server.

## r1 (2026-12-06)

- Career: contracts, research and world firsts, crew roster and hiring, the space centre's buildings and
  strategies, the science archive.
- Flight: the game's pre-flight checks, the tracking station and map, input locks and the game's log, the radio in
  the ship's status, winged re-entry and landing, refueling between a craft's tanks, EVA repair, the Klaw in
  `ksp_dock`, a craft's name and type.
- Autopilot fixes for upstream issues, and other upstream bugs fixed in this fork.
- Realtime AI and AI Freeze; Take controls asks first; alerts and guards.
- The AI Bridge panel: its look and chat box, the version shown, the AI's status in colour, a sign that the AI is
  still there.
- The flight recorder and its statistics.
- The onboard AI computer part.
- The wiki and its guides served to a connected AI over MCP.
- Multiplayer with LunaMultiplayer: joining a server from the bridge, the server's players, chat and allowed parts,
  the forced sync, and an inventory of the universe with what changed.
