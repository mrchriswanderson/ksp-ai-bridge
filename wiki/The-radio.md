# The radio

How far a craft's aerials reach, and what the craft can still do when they do not. The tool is `ksp_comms`; `ksp_vessel` also says with every reading whether the craft is connected.

## Why it matters in the game

With CommNet on (the default from Normal difficulty up), a craft's radio decides two things:

- **Whether a probe can be flown.** In the KSP wiki's words: "Vessels without a Pilot require a link to a control source for full control." The control source is the Deep Space Network (the Tracking Station at the space centre, and in some settings more ground stations), or a craft with a probe control point. Out of reach, a probe keeps only part of its control, or none (see below).
- **Whether science gets home.** Sending a result needs a connection, and a strong one is worth more: "transmitting science through a connection with high signal strength will give a bonus [to] the transmission efficiency of up to 40%" ([CommNet: Science Transmission](https://wiki.kerbalspaceprogram.com/wiki/CommNet#Science_Transmission)).

For an AI this matters more than for a person. Every autopilot in this bridge turns the craft and plans its burns with manoeuvre nodes. A probe that has lost its signal cannot turn and, on the default setting, cannot create or remove a node, so a burn planned for the far side of a moon may never be flown. The aerials are chosen in the editor long before that moment, so `ksp_comms` is there for the AI to check them before launch.

## How the game works it out

These are the game's rules, as the KSP wiki's [CommNet](https://wiki.kerbalspaceprogram.com/wiki/CommNet) page explains them.

- **Reach.** Two aerials reach each other out to the square root of the product of their powers ([Range calculation](https://wiki.kerbalspaceprogram.com/wiki/CommNet#Range_calculation)). The Deep Space Network counts as an aerial of 2G, 50G or 250G, by the level of the [Tracking Station](https://wiki.kerbalspaceprogram.com/wiki/Tracking_Station). So a command pod's own 5k aerial reaches 3.16 Mm with the first level and 35.4 Mm with the third (three quarters of the way to Minmus), and a Communotron 16 (500k) reaches anywhere in Kerbin's sphere once the Tracking Station has its second level.
- **Several aerials on one craft.** Aerials made to be combined add up to less than their sum: the strongest, times the sum over the strongest raised to the aerials' average "combinability exponent" (0.75 for most) ([Combining antennae](https://wiki.kerbalspaceprogram.com/wiki/CommNet#Combining_antennae)). A Communotron 16-S never adds up with others.
- **Signal.** "Signal strength for a single-hop link starts at 100% at a distance of zero and decreases as distance increases, down to a signal strength of 0% at the maximum range of the link" ([Signal strength](https://wiki.kerbalspaceprogram.com/wiki/CommNet#Signal_strength)). It falls along a curve, not a straight line: the signal stays nearly full over the first third of the reach. Through relays, the signals of the hops multiply.
- **Relays.** A relay aerial passes other craft's signals on; a direct aerial talks only to the network or to a relay ([Connections through relays](https://wiki.kerbalspaceprogram.com/wiki/CommNet#Connections_through_relays)). The [Antenna](https://wiki.kerbalspaceprogram.com/wiki/Antenna) page lists every aerial with its power.
- **Planets in the way** block the signal.
- **Losing it** ([Effects of signal loss](https://wiki.kerbalspaceprogram.com/wiki/CommNet#Effects_of_signal_loss)): with the setting "Require signal for control" off (the default), a probe out of reach can only lock to an SAS mode it has and set its throttle to nothing or full, and it cannot create or remove manoeuvre nodes. With it on, the probe cannot be controlled at all. A crewed craft without a pilot can no longer make or delete nodes.
- **Difficulty settings** change it ([Difficulty settings](https://wiki.kerbalspaceprogram.com/wiki/CommNet#Difficulty_Settings_meanings)): the Range Modifier (1.00 on Normal, 0.80 on Moderate, 0.65 on Hard) multiplies every aerial's power; the DSN Modifier the network's; plasma blackout weakens the signal during a fast entry.

## What the bridge tells the AI

`ksp_comms` takes the game's own CommNet numbers for this save (its difficulty settings and the Tracking Station's level), so its answer is the one the game will give. It works in the editor and in flight, and changes nothing.

- **aerials**: each one with its kind (the pod's own, direct or relay), its power, whether it adds up with others and how fast it sends science; **power_together**.
- **reach**: to the Tracking Station as it is now (and fully upgraded, if it is not yet), and to a craft like this one.
- **heard_from**: for every world, its nearest and farthest distance from Kerbin, the signal a craft there would have straight to the Tracking Station at each, and the verdict: `always`, `only when near` or `never`.
- **now**, in flight: connected or not, the signal, what control the craft has, how far it is as a part of its reach, and the path home hop by hop.
- **rules**: whether this save needs a signal at all, whether a probe needs one to be steered, and the range multipliers.
- **notes**: in plain words, when the craft has no signal and what it can still do.

`ksp_vessel` (and so `ksp_status` with `all`) gives `control_level` (full, partial or none) and the connection with every reading, so a lost signal shows up during a flight without asking.

**Checked against the game** (2026-10-08): a Mk1 Command Pod alone (power 5k) reaches 35.4 Mm to a fully upgraded Tracking Station, is heard from the Mun with a signal of 0.71 to 0.76, and is never heard from Minmus. The KSP wiki's table gives the same 35.36 Mm.

## Using it

- **Before launch:** in the editor, `ksp_comms` on the craft as built. If its destination reads `never` or `only when near`, add a bigger aerial or a relay before the craft leaves.
- **Before a burn far from home:** read `now`. Make the node while the craft is heard, before it goes behind a moon or a planet.
- **Science:** send it while the signal is strong; a weak link loses part of the result's value.
- **A probe that has lost its signal:** wait until it comes back into reach (a planet in the way moves on), or bring a relay. The notes say what control is left.

## What it leaves out

- **Worlds in the way:** `heard_from` is worked out from the distance alone. In flight the game itself loses the signal behind a planet, and `now` shows it.
- **Relays already in orbit:** `reach` is straight to the Tracking Station or to a craft like this one; in flight, `now` follows the real path through any relay.
- **The moons of other worlds** count as their world.

## See also

- On the KSP wiki: [CommNet](https://wiki.kerbalspaceprogram.com/wiki/CommNet), [Antenna](https://wiki.kerbalspaceprogram.com/wiki/Antenna), [Tracking Station](https://wiki.kerbalspaceprogram.com/wiki/Tracking_Station).
- [The air](The-air.md): what the air does to a craft (this page and that one used to be one page).
- [Tools and autopilots](Tools-and-autopilots.md).
