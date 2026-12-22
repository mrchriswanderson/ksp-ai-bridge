# The air

What the air does to a craft while it climbs, glides or comes back down: whether it holds the craft steady or turns it over. The tool is `ksp_air`.

## Why it matters in the game

Kerbin's air reaches 70 km up; Eve, Duna, Jool and Jool's moon Laythe have air too, and so does the Sun ([Atmosphere](https://wiki.kerbalspaceprogram.com/wiki/Atmosphere)). On the way up it costs fuel twice: drag slows the rocket, and engines give less in thick air (their Isp is lower). On the way down it is what slows a craft before its parachutes open.

The air also decides whether a rocket flies straight at all. A craft flies nose first only if the air, when the nose strays, pushes it back; if the air pushes it further off, the craft flips. Which of the two happens depends on where the air's push acts compared with the craft's centre of mass. The KSP wiki gives the rule for the centre of lift in one line: "COL ahead of COM → Flips or turns uncontrollably" ([Center of lift](https://wiki.kerbalspaceprogram.com/wiki/Center_of_lift)). Both centres move during a flight: fuel burns off from the tanks and stages fall away.

The moment that matters most comes early. The air presses hardest a few kilometres up, when the rocket is already fast and the air still thick: the peak of the dynamic pressure, "Max Q" (NASA explains [dynamic pressure](https://www1.grc.nasa.gov/beginners-guide-to-aeronautics/dynamic-pressure-2/)). A rocket that is going to turn over does it there, within seconds. An AI that looks once a minute would miss it, which is why the bridge keeps the worst of it for the AI to read afterwards.

## How the game works it out

- **Thinner with height.** At Kerbin the pressure falls by a factor of 2.7 every 5.6 km or so (its scale height), and the air ends at a fixed height: "Unlike in real life, atmospheres in KSP are cut abruptly at fixed height" ([Atmosphere](https://wiki.kerbalspaceprogram.com/wiki/Atmosphere)). An orbit whose lowest point is above that height never loses speed.
- **Drag, part by part.** Each part's drag depends on its shape and on which of its attachment nodes are in use; a nose cone lowers the drag of the part it sits on ([Atmosphere: Drag](https://wiki.kerbalspaceprogram.com/wiki/Atmosphere#Drag)).
- **Lift** comes from wings and fins, and from a body flying at an angle. Like drag, it grows with the air's density and the square of the speed, which is what the dynamic pressure (½ ρ v²) measures.
- **Steady or upset.** Each force acts at its own place on the craft; its turning effect about the centre of mass either steadies the craft or upsets it.

## What the bridge tells the AI

`ksp_air` reads what the game applied in its last physics step, part by part, and adds it up. It changes nothing.

**In flight:**

- **air_is**: `steadying` if the air turns the nose back towards the way of flight, `upsetting` if it turns it further off; **air_turns_the_nose_kNm**, how hard.
- **steering**: what the craft has to turn itself with, in the same units: its reaction wheels, and its engines swung all the way. When the air upsets the craft more than it can steer, a note says so in plain words, with what to do.
- **nose_off_the_way_it_flies_deg**, split into **angle_of_attack_deg** and **sideslip_deg** as the craft's own controls see them.
- **drag_kN** and **lift_kN**, and the drag as a part of the craft's weight.
- **speed_ms**, **mach**, **air_pressure_on_craft_kPa** (the dynamic pressure) and the air's density.
- **worst_so_far**, kept all through the flight: the greatest air pressure (with its time, speed and height), how far off the nose got while the air pressed, and the strongest upsetting turn. `reset` starts it again.

**In the editor**, where nothing moves, it asks the game's own centre-of-lift marker, for a craft flying nose first: **lift_behind_mass_centre_m** with the tanks full, **with_tanks_empty_m**, and **stable** if the lift is behind the mass both times. A craft whose lift is ahead of its mass, or moves ahead as the tanks empty, is told so, and `ksp_build` gives the same warning.

**Tried in the game** (2026-10-08, one ascent of a test rocket): at 14.8 km and Mach 1.93 the air pressed with 18 kPa, the nose was 4° off, the drag was 11.8 kN (a ninth of the weight), and the air was steadying the craft with 10 kN m against the 64 it could steer with; the greatest pressure so far had been 64 kPa, 24 s after launch at 5.2 km.

## Using it

- **Before launch:** read `stable` in the editor. Fins at the bottom move the lift back; mass towards the nose moves the centre of mass forward.
- **After Max Q:** read `worst_so_far`. A nose far off while the air pressed hardest means the rocket only just made it: lower the throttle through Max Q next time, or start the turn later and more gently (`ksp_ascent`'s `turn_start_speed` and `turn_shape`).
- **Upsetting, with little steering left:** do not turn harder. Straighten up, throttle down and let the air thin out.

## What it leaves out

- **Heat:** how hot the parts get is not part of this reading.
- **The editor check is the centre-of-lift marker only.** It can call a rocket stable that still turns over in flight; this happened in the fork's tests with a satellite carrying parts on its side. The reading in flight is the one that counts.

## See also

- On the KSP wiki: [Atmosphere](https://wiki.kerbalspaceprogram.com/wiki/Atmosphere), [Center of lift](https://wiki.kerbalspaceprogram.com/wiki/Center_of_lift). NASA: [dynamic pressure](https://www1.grc.nasa.gov/beginners-guide-to-aeronautics/dynamic-pressure-2/).
- [Structure and strain](Structure-and-strain.md): whether the craft holds together under the same forces.
- [The radio](The-radio.md): how far a craft's aerials reach (this page and that one used to be one page).
