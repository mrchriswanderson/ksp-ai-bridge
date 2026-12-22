# Structure and strain

How well a craft holds together: the pull and the bend on every joint between its parts, its hottest parts, and the loads on it. The tool is `ksp_structure`. It measures in flight and estimates in the editor, and a short form of the estimate comes back with every `ksp_build`, so the AI sees a weak design before it launches it.

## Why it matters in the game

A craft in this game is a chain of parts, and the joints between them are where it gives way. The KSP wiki says it plainly: "The parts of a spacecraft have a maximum tolerance threshold for staying connected". A rocket can also be lost without any joint breaking, when thrust makes a long column of tanks "wave around often hitting and damaging each other" ([Catastrophic failure: Breakage and Detachment](https://wiki.kerbalspaceprogram.com/wiki/Catastrophic_failure#Breakage_and_Detachment)). Before either, a weak craft bends and sways. The wiki calls that wobbling, and among the craft most prone to it lists tall rockets, boosters not on radial decouplers, and "Smaller parts between bigger parts" ([Wobbling](https://wiki.kerbalspaceprogram.com/wiki/Wobbling)). The game's cure is the strut: "Strut links are much more rigid than normal part connections, dramatically reducing wobble" ([EAS-4 Strut Connector](https://wiki.kerbalspaceprogram.com/wiki/EAS-4_Strut_Connector)).

Heat is the other way to lose a part. Every part has a temperature it can stand, and past it, in the KSP wiki's words, "If the bar fills up, the part explodes" ([Overheating](https://wiki.kerbalspaceprogram.com/wiki/Overheating#Practical_overheat_concerns)). On the way back into the air, "the faster you go, the faster you heat up" ([Overheating: Heating due to reentry](https://wiki.kerbalspaceprogram.com/wiki/Overheating#Heating_due_to_reentry)).

For an AI this matters more than for a person. A player sees the rocket bend and eases off at once. An AI sees the craft only between its tool calls, perhaps a minute apart, and a rocket is strained hardest for a few seconds that it would miss: lift-off, maximum dynamic pressure (Max Q; NASA explains [dynamic pressure](https://www1.grc.nasa.gov/beginners-guide-to-aeronautics/dynamic-pressure-2/)) and staging. And the design is settled in the editor long before. So the bridge estimates the strain in the editor, before launch, and in flight measures it and keeps the worst of it for the AI to read afterwards.

## How the game works it out

- **One joint per part.** The game joins each part to its parent with one physics joint (three, round the rim, where the joint is 2.5 m or wider). Whatever is beyond a joint is carried through it, unless a strut gives the load another way.
- **Springs, not glue.** Those joints are not rigid. As the game sets them up they are springs: very stiff ones along the joint, softer ones against bending, inside a hard stop a metre out. So a loaded joint gives a little: the two parts are pulled apart and bent out of line, more the harder they are loaded.
- **Small joints are weak joints.** In the KSP wiki's words, "smaller parts have smaller attachment nodes, which result in weaker connections" ([Radial size](https://wiki.kerbalspaceprogram.com/wiki/Radial_size)). Stock joints are strong all the same: a 0.625 m stack joint holds 5,000 kN (the game's physics settings multiply every part's listed strength by 50). Against bending, the game gives the spring of a 1.25 m stack joint 60,000 kN m a radian, and a part on a surface 24,000; a 2.5 m joint is three joints round the rim and does not bend.
- **Breaking.** Each joint has a force and a torque at which it breaks. But the way the game sets its joints up, a joint cannot break from load until it has been pulled out to its stop (more on this below).
- **Struts, autostruts and closed fairings.** The game makes a strut, an autostrut, and the joint a closed fairing makes between its base and the part it holds, all in the same way: one more joint, between two parts that are already joined through others, which pins them together at one point and puts a spring between them (24,000 kN m a radian against turning, the stiffness of a small part on a surface). Where the game pins a strut is a quirk of its own: it takes the far end's place on the target, as the target sees it, in the frame of the part the strut is on, which can put the pin metres from either end. It is a pin all the same.
- **Autostruts** are struts nobody places: the game runs them from a part to one of three others, "heaviest part, root part or grandparent part" ([EAS-4 Strut Connector: Usage](https://wiki.kerbalspaceprogram.com/wiki/EAS-4_Strut_Connector#Usage)). A player sees the option only with Advanced Tweakables on in the game's settings ([Settings](https://wiki.kerbalspaceprogram.com/wiki/Settings#General)).
- **Heat, g-force and pressure.** Every part has a temperature that destroys it. Parts also have limits of g-force and pressure, and whether a save holds them to those is one of its difficulty settings (Advanced). The game's cheats can switch off breaking joints, heat damage and crash damage.

## What the bridge tells the AI

`ksp_structure` reads what the game is doing and changes nothing. In flight it measures; in the editor it estimates.

### In flight: measured

For every joint, about seventeen times a second:

- **pulled_apart_m**, and as **percent_of_breaking** how far that is towards the joint's stop;
- **bent_deg**: how far the part is turned against its parent from the way the two were put together;
- **out_of_place_m**: how far the part is from where it should be, seen from the root part.

With them: the hottest parts against the temperature that destroys them, g-force and pressure against the weakest part's limit, whether this save enforces those limits at all (**rules_in_this_save**), and how the craft is stiffened (**stiffening**: struts, autostruts, rigid attachments, launch clamps). `limit` says how many of the worst joints are listed (6 if not given), and `part` lists only the joints of parts whose name contains it. On rails (time warp, or just loaded) nothing is under load, and the reply says so instead of measuring.

`measured_at` gives the mission time, altitude and speed the reading was taken at. <!-- r4 -->

**worst_so_far** keeps the worst of each for the whole flight, with the mission time it happened at, so the few seconds of lift-off, Max Q and staging are there to read afterwards. `reset` starts it again. Joints that break under load are listed in **broken_in_this_flight** with how far they had been pulled when they went.

**gaps** lists any part that does not touch the part it is attached to (more than 0.05 m off it, as the craft was put together): the game joins each across the gap as if by an invisible stiff arm (see [Describing a craft](Describing-a-craft.md)). <!-- r4 -->

**Heat on the way:** one reading is a moment, and an entry can go from cool to destroyed inside one wait (a probe went from 18% of its limit at 70 km to 107% at 52 km in 28 s). So a flight event "heat" comes when the hottest part passes 80% and again 95% of the temperature that destroys it, with both its temperatures and how fast it is rising ("about 6 s to go at this rate"); it ends a `ksp_wait`. `heat` is also a value a wait can watch and stop on, and a flight-plan step can abort on: `"abort_if": {"heat_above": 90}`. <!-- r4 -->

**When a joint breaks** in flight, the event names the craft and says what happened: "structural failure at the FL-T400 Fuel Tank on 'Mun 2' (it came off the Mk1 Command Pod)" when a part's own attachment went and the part came off; "an autostrut gave way at ..." or "a strut broke at ...: nothing came off" when only a strut or an autostrut let go (the game makes autostruts again; a broken strut part stays broken). Only the first is spoken as a warning and counted as damage in the flight record ([The flight recorder](The-flight-recorder.md)). An autostrut line is held for 2 seconds of game time before it is told, and dropped when the craft came off rails, changed its warp rate or entered another sphere of influence within 3 seconds of it, when the joint went with no force (the game taking it apart, not a load pulling it apart), or when the part has an autostrut again by then: the game makes its autostruts anew at those moments, and before this was fixed about ten such lines a flight read as breakages with nothing wrong. One that is told ends "(not made again within 2 s)". <!-- r4 -->

**When a part is destroyed** the event says which one and why: "part destroyed: FL-T400 Fuel Tank [id 4123456] on 'Mun 2' (on FL-T400 Fuel Tank [id ...]; 4 joints from the root (Mk1 Command Pod), 7.4 m below it along its axis and 0.0 m off it): the game reported no cause; touching it then: BACC "Thumper" Solid Fuel Booster [id ...] on 'Mun 2 Debris', in contact; relative speed 16.3 m/s, 0 m/s of it toward each other; at 11698 m, 619 m/s, q 39.3 kPa, 0 g, 1.1 s after the last staging". The cause is what the game reported for that part in the last second (a collision, a crash, heat, pressure, g); failing that, its own temperature, g or pressure past its limit; and in any case the nearest part of another craft within 1.5 m, with the gap, the relative speed and how much of it is toward each other (along the line between the two parts' middles: a booster sliding down a tank's side has a high relative speed and next to none of it toward the tank). Parts of a craft just separated from this one that are destroyed within 200 m in the 20 s after a staging are listed as "debris destroyed: ...", so a booster swinging back into the core shows. Only the flown craft's parts are spoken as a warning and counted as damage. <!-- r4 -->

**Why not the force on each joint?** Unity (the engine the game is built on) gives a figure for the force on a joint, and each joint has a force and a torque at which it breaks, so "percent of breaking force" looks like the obvious measure. It was tried first and reads zero in flight: Unity leaves the force of a joint's springs out of that figure, and the game's joints hold by their springs alone until the stop is reached. By the same token a joint in this game cannot break from load until it has been pulled out to its stop. That last is read off how the joints are set up; no joint has yet been seen to break that way here. Two tries on 2026-10-09, with a 36 t tank on one side of a core on the weakest radial decoupler, its joint loaded to 118% of what it holds, fell over into the launch pad within a second of lighting up, one with the joints left soft and one with them rigid; in the crash one joint was pulled 65% of the way to its stop.

### In the editor: estimated

Nothing is under load in the editor, so it is worked out for the craft as it stands, stage by stage:

- **pull_percent**: what each joint must pass on when the engines light (everything on its far side is pushed along in proportion to its mass, less the thrust it makes itself), against what the game will let that joint hold.
- **bends_deg_per_g_sideways**: how far the craft would bend at that joint under a sideways push of one g, from the stiffness the game gives the joint's spring (above) and whatever struts cross it.
- **bends_deg_under_thrust**: the bend from thrust alone where something pushes off to one side of where it is fixed, as a booster does. For the test rocket's boosters this says 0.3°; in flight they measured 0.4 to 0.5°.
- **folding_under_thrust**: whether the craft folds up under its own thrust. A craft tilted a little is tipped further by the push that goes through each joint, while the joint's spring holds it back; each joint's share is the pull times the distance to the mass it pushes, over the spring's stiffness, and a row of joints whose shares add up to 1 or more folds. The thin-necked craft below scores 1.4 and folds (once something starts it); the single-necked one scores 0.33 and flew; the ordinary rocket 0.08, the stock Kerbal X 0.17. `worst_at` says which stage, and when in its burn, comes nearest.

The reply carries notes saying what to do: wider joints, a shorter thin section, the heavy things lower, struts across the weak joint, autostrut on the parts beyond it, or less thrust.

**Struts, autostruts and closed fairings** are put in as the game makes them (above), and the joints each one crosses are worked out together:

- Two parts pinned together at two places cannot turn against each other at all. So a strut pinned beside a joint it crosses stops that joint turning, and struts from a heavy tank to the engine under a thin neck lock the tank to the engine outright.
- One strut over a long run of joints fixes only its two ends: the joints between can still zigzag, held by their own springs.
- An autostrut is pinned at the middle of the part it is set on, which is usually on the line of the joints it crosses, so the estimate gives it less credit than a strut beside them (in flight the one tried did as well as four struts: see the tables below).
- Each strut's pin is put where the game puts it, quirk and all.

`stiffening.in_the_estimate` (and `stiffening_counted` in a build's reply) says what was counted, and each joint a link crosses lists it under `crossed_by`.

**Stage by stage.** Every stage that lights an engine or drops something is taken in turn: the parts still on the craft after it has fired, the engines burning then, at the start of the stage's burn and at its end, with the tanks as the game's own delta-v reckoning has them. `stages` lists each, with its thrust, its mass at the start and at burnout, the folding ratio at both, its hardest-pulled joint and the joint with the largest share of folding. A stage pushes harder on a heavy load it carries as its own tanks empty, but its own tanks are also less mass to push: which way it goes depends on the craft, so both ends are looked at. The stock Kerbal X, for one, scores 0.17 at lift-off (as the estimate always said) and 0.23 at the end of its first stage's burn, its worst; its later stages 0.21, 0.18 and nothing.

### Tried in the game

What the figures mean, from the craft flown so far:

| Craft | Pulled apart | Bent | What happened |
| --- | --- | --- | --- |
| An ordinary two-stage rocket with two side boosters, 22 t | 1% on the pad, 2.9% under the boosters | 0.5° (the boosters, leaning in) | flew normally |
| A 36 t tank on one 0.625 m tank over a Mainsail | 1.2 to 1.7% | 0° | flew straight for the 12 seconds it was watched |
| The same tank on a neck of six 0.625 m tanks | 2.5% on the pad; 7% a second after ignition | 0.9° on the pad; 4.5° a second after ignition | folded and destroyed itself 6 seconds after ignition, at 41% and 9° |
| The thin-necked craft again (2026-10-09), climbing straight with nothing to disturb it | 7 to 8% | 0° | climbed 1.8 km in 14 seconds without bending at all |
| The same, given a short steering input 1.5 s after lift-off | 6 to 9% | 3 to 3.7°, back and forth | stopped climbing at 405 m and went over |
| The same with four struts from the big tank to the engine, and the same input | 0% at every joint of the neck | 0° | climbed straight to 2.2 km in 14 seconds |
| The same with one autostrut instead ("heaviest", on the engine), and the same input | 0% at every joint of the neck | 0° | climbed straight to 2.25 km in 14 seconds |

So a few percent and under a degree is ordinary. Several percent and several degrees is a craft folding up, and it is destroyed by its own parts hitting one another long before any joint reaches its stop. A craft on the edge of folding does not start by itself: a perfectly straight climb has nothing to start it. Steering, a gust or the engine's gimbal is what starts it, and then it grows.

Struts and autostruts take the load off the joints they cross: with four struts from the heavy tank to the engine, or one autostrut from the engine to it, every joint of the thin neck read nothing at all, where without them each read 7%.

The estimate against the same flights, for the thin-necked craft (a 36 t tank on a neck of six 0.625 m tanks over a Mainsail):

| Stiffening | Folding ratio estimated | In flight, after the same steering input |
| --- | --- | --- |
| none | 1.4 | bent 3 to 3.7° back and forth, stopped climbing at 405 m and went over |
| one strut from the tank to the engine | 0.11 | not flown |
| four struts from the tank to the engine | 0.07 | straight to 2.2 km; the neck's joints carried nothing |
| autostrut ("heaviest") on the engine, which runs it to the big tank | 0.21 | straight to 2.25 km; the neck's joints carried nothing |

## Using it

- **Before launch:** read `structure` in the `ksp_build` reply. If `folding_under_thrust` says the craft folds or is close to folding (in any stage: `worst_at` says where), or a joint bends several degrees, fix it before launching, as the notes say. Struts and autostruts are counted in the estimate, so build again and read it. `ksp_structure` in the editor lists every joint.
- **Do not count on a calm climb.** A craft past the line can climb straight until something starts it; a short steering input was enough to make the thin-necked craft go over. Fix it in the editor.
- **After lift-off, after Max Q and after a hard burn:** read `worst_so_far`. If a joint has passed 60 percent, fly more gently and strengthen that joint in the next design.
- **Physics warp** makes wobbling worse. The KSP wiki advises "not to push physics warp to more than 2x during takeoff or with very powerful rocket engines running" ([Wobbling](https://wiki.kerbalspaceprogram.com/wiki/Wobbling)).
- **Coming back into the air:** let the "heat" event end the wait, or make the flight plan abort on `heat_above`, so the AI hears of a hot part while there is still time to act. <!-- r4 -->

## What it leaves out

- The folding check has two unstrutted test craft behind it, one each side of the line, both simple stacks, and the strutted ones above. Where the line really falls between 0.33 and 1.4 is not known, and "close to folding" (0.5 to 1) is a guess.
- The folding ratio is a sum over the ways a craft can bend (Dunkerley's), which is never smaller than the real figure. With struts it is on the high side: the estimate still has the joints a strut crosses carry the whole push, where in the game the strut takes it from them (the four-strut craft scores 0.07, and in flight its neck carried nothing). `pull_percent` likewise does not take a strut's share off the joints it crosses.
- Thrust is the engines' rated vacuum thrust; a stage is taken as starting with its tanks as the game's delta-v reckoning has them (full, if that is not ready yet).
- Sideways loads in the estimate are per g: how many g a given turn puts on a craft is not worked out.
- Parts meant to move against their parent (hinges, pistons, rotors, wheels and legs) are left out of the bending figures. More than two hundred joints crossed by struts are taken as rigid.
- Whether the air steadies the craft or turns it over is not part of this reading: that is [The air](The-air.md).
- Tried on 2026-10-08 and 2026-10-09 with stock parts on Kerbin, in flights of a few seconds to two minutes.

## See also

- On the KSP wiki: [Catastrophic failure](https://wiki.kerbalspaceprogram.com/wiki/Catastrophic_failure), [Wobbling](https://wiki.kerbalspaceprogram.com/wiki/Wobbling), [EAS-4 Strut Connector](https://wiki.kerbalspaceprogram.com/wiki/EAS-4_Strut_Connector), [Radial size](https://wiki.kerbalspaceprogram.com/wiki/Radial_size), [Overheating](https://wiki.kerbalspaceprogram.com/wiki/Overheating). NASA: [dynamic pressure](https://www1.grc.nasa.gov/beginners-guide-to-aeronautics/dynamic-pressure-2/).
- [The air](The-air.md): what the air does to the craft under the same loads, and Max Q.
- [Describing a craft](Describing-a-craft.md): struts, autostruts and fuel lines in `ksp_build`, and parts that must touch what they are attached to.
- [The flight recorder](The-flight-recorder.md): where breakages and damage are kept.
