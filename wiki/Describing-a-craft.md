# Describing a craft

How the AI tells `ksp_build` what to build: a list of parts, each saying what it attaches to. The bridge puts them together as the editor would, saves an ordinary craft file, opens it in the editor, and says how the craft will fly, look and stand.

## Why it matters in the game

Every craft in the game is built in the editor, from parts. The KSP wiki likens it to a children's construction kit: "You need to take one part after another and connect them using special green attachment nodes, or some parts can be glued to the surface of other parts" ([Parts](https://wiki.kerbalspaceprogram.com/wiki/Parts)). Rockets stand upright in the Vehicle Assembly Building, where a part can be placed "singly or with two-, three-, four-, six- or eight-fold symmetry" ([Vehicle Assembly Building: Usage](https://wiki.kerbalspaceprogram.com/wiki/Vehicle_Assembly_Building#Usage)); aircraft and rovers lie flat in the Spaceplane Hangar, built with mirrored left and right halves ([Spaceplane Hangar: Usage](https://wiki.kerbalspaceprogram.com/wiki/Spaceplane_Hangar#Usage)). Much of a flight is settled there: how much delta-v each stage has, whether the craft holds together, whether it flies straight, whether it stands on its legs.

A player builds with the mouse and sees every part snap into place. An AI has neither the mouse nor that view, so it describes the craft in words and the bridge does the placing. The reply then gives it the game's own numbers (delta-v and thrust-to-weight for every stage) and, in words, what a player would see at a glance: a weak joint, a step in width, a shell that does not fit. The AI builds, reads, changes the list and builds again.

## How the game works it out

- **A tree of parts.** A craft has one root part, and every other part hangs on one parent: on one of its stack nodes, or glued to its surface ("Radial mounted", as the KSP wiki's [Parts](https://wiki.kerbalspaceprogram.com/wiki/Parts) page calls it).
- **Joined by attachment, not by touching.** The game joins a part to its parent by the attachment alone. A part moved off its parent is still joined to it, across the gap, as if by an invisible stiff arm.
- **Symmetry.** The editor's symmetry makes copies of a part round its parent (radial, in the VAB) or a left and right pair (mirrored, in the SPH); every copy of a ring is the first one turned about the ring's axis.
- **Stages.** "The game can automatically set up or reset the stages of a craft, based on the assumption that decouplers serve to separate stages" ([Stage: Setup](https://wiki.kerbalspaceprogram.com/wiki/Stage#Setup)); the player can reorder them.
- **Sizes.** Parts come in a few diameters, and "Matching Radial sizes also serve to give a rocket a cleaner visual appearance", with adapters between them ([Radial size](https://wiki.kerbalspaceprogram.com/wiki/Radial_size)).
- **Fairings.** "A fairing is a part that encapsulates other parts, such as a payload, to shield them against aerodynamic stresses and heating." It is a base plate and a shell that the player draws ring by ring with the mouse; closed against a round part above the base, "it will create an interstage fairing" ([Fairing](https://wiki.kerbalspaceprogram.com/wiki/Fairing)).
- **Looks.** Many parts come in several looks, which the game calls variants, switched in the editor.
- **Parts from mods.** "In general addons are installed into the GameData directory" ([Addon: Installing addons](https://wiki.kerbalspaceprogram.com/wiki/Addon#Installing_addons)), and the game loads their parts beside its own.
- **Legs.** "As they are relatively short, LT-1 landing struts need to be placed low on a rocket"; under a bigger engine the KSP wiki suggests "using girders, I-beams or panels to extend lower on the craft with a landing strut on each" ([LT-1 Landing Struts: Usage](https://wiki.kerbalspaceprogram.com/wiki/LT-1_Landing_Struts#Usage)). Whether a lander stays up depends on where its centre of mass sits over its feet, and "The center of mass will shift as fuel is consumed or stages detached" ([Center of mass](https://wiki.kerbalspaceprogram.com/wiki/Center_of_mass#Usage)).

## What the bridge does with it

### The parts list

`ksp_build` takes a parts list. The first part is the root, and should be the topmost command pod or probe core (for an aircraft, the cockpit at the nose); every other part says what it attaches to.

```json
{
  "name": "Orbiter",
  "parts": [
    {"id": "pod",   "part": "mk1pod.v2"},
    {"id": "chute", "part": "parachuteSingle", "on": "pod", "node": "top"},
    {"id": "hs",    "part": "HeatShield1", "on": "pod"},
    {"id": "dec",   "part": "Decoupler.1", "on": "hs"},
    {"id": "tank",  "part": "fuelTank.long", "on": "dec"},
    {"id": "eng",   "part": "liquidEngine2.v2", "on": "tank"},
    {"id": "rdec",  "part": "radialDecoupler", "on": "tank", "radial": {"count": 2}},
    {"id": "side",  "part": "fuelTank.long", "on": "rdec", "radial": {}},
    {"id": "seng",  "part": "liquidEngine2.v2", "on": "side"},
    {"id": "line",  "part": "fuelLine", "on": "side", "to": "tank"},
    {"id": "strut", "part": "strutConnector", "on": "side", "to": "tank", "radial": {"height": 1.2}}
  ]
}
```

Positions come from the same attachment maths the editor uses, the result is an ordinary `.craft` file, and the reply contains KSP's own delta-v and TWR per stage so the AI can iterate on the design. Staging is worked out automatically (engines with nothing under them fire at lift-off, each decoupler fires with the engine above it, parachutes last) or given explicitly with `stages`, a list of lists of ids in firing order. Struts and fuel lines name the part they are mounted on and the part they run to (`to`; they reach 10 m, and a fuel line carries fuel from the first to the second); autostruts are a per-part option.

| Field | What |
| --- | --- |
| `part` | The part's exact name, from `ksp_parts` |
| `id` | The AI's own label for it |
| `on` | The id of the part it attaches to |
| `node` | Which stack node of that part to use (see below) |
| `my_node` | Which of this part's own nodes to use |
| `rotate` | Degrees to turn it |
| `resources` | A tank filled only in part, such as `{"LiquidFuel": 90}` |
| `fields` | The part's tweakables, such as `{"thrustPercentage": 60}` |
| `autostrut` | `root`, `heaviest` or `grandparent`; also once at the top level for every part |
| `rigid` | `true` for a rigid attachment |
| `radial` | On the side of the parent, not on a node: `count`, `angle`, `height`, `side`, `right` / `up` / `forward`, `mirror`, `orient`, `incidence` and `dihedral`, `shift` and `outset` (below) |
| `to` | For a strut or a fuel line, the part it runs to (`to_height` for the spot on it) |
| `deployed` | `true` keeps landing legs out; they are stowed for launch otherwise |
| `variant` | The part's look (see How it looks) |
| `fairing` | On a fairing base: how its shell is made (see Fairings) |

### Stacks and nodes

A stack part with no `node` goes on its parent's free `bottom`.

When that is taken, it goes on the free node that carries the stack on away from where the parent itself is attached (a part with its `bottom` taken that is the root goes on its `top`, and the reply's `notes` say so). A node that points back into the part below is never taken unasked: a heat shield sitting face down on a part's top has its `direct` node pointing down into that part, and a decoupler hung there would sit inside it. The build then stops and names the node that carries on (`"node": "top"`), or the shield can be turned with `my_node`. <!-- r4 -->

Any stacked part found inside a part it is not attached to (by 30 % or more) stops the build too, with each part's height and the node it is on, because the two would be pushed apart on load or when a decoupler between them fires (a probe lost its payload that way at staging); `"allow_overlap": true` at the top level builds it anyway. <!-- r4 -->

A part on the side clipped into a neighbour gets a warning only: wing roots are often clipped on purpose. <!-- r4 -->

### Rings and mirrored pairs

`"radial": {"count": 4}` makes a ring of four copies round the parent, and whatever is attached to one copy is attached to each.

The directions given for a part on a ring (`side`, `right`, `up`, `forward`, `orient`) are the craft's directions for the first copy, and turn with each copy: every copy is the first one turned about the ring's axis, as the editor's own symmetry makes it. (Until 2026-12-09 they were the craft's own directions on every copy: a leg moved 0.4 m to the right on each of four girders moved the same way on all four, two out along their girders and two in, and the lander stood off-centre.) <!-- r4 -->

### Moving a part off its spot

`shift` moves a radial part along its parent's length and `outset` moves it straight out of the side it is on, away from the parent: on a `"bottom"` mount that is downward. `right`, `up` and `forward` are the craft's axes, so on a girder at an angle they run across it slantwise, while `height` slides along the girder whichever way it points.

Either `shift` or `outset` can leave a gap between the part and its parent, and the game would still join the part across it. So a part whose mount point ends up more than 5 cm off its parent is refused, with the gap's size and what to do instead: to reach further out, put a real part in between, a girder segment on the side or a structural tube on a stack node. Every other placement is checked the same way, each copy of a ring or a mirrored pair included, and so is every launch (see [Playing a career](Playing-a-career.md)). <!-- r4 -->

A spot that falls in an opening of its parent, between the beams of a girder, is moved to the nearest solid spot within 0.3 m, and the reply's `notes` say how far. <!-- r4 -->

A field given at the wrong level (`outset` beside `part`, `rotate` inside `radial`) is moved to where it works, with a warning. <!-- r4 -->

### Aircraft and rovers

Aircraft and rovers are built in the SPH with left/right mirror symmetry: describe the right-hand side and the left is made for you. Wings take an incidence and dihedral, control surfaces go on a wing's trailing edge, and wheels are always set upright. The build report then includes where the centre of lift sits relative to the centre of mass and an estimated take-off speed.

```json
{
  "name": "AI Trainer", "facility": "SPH",
  "parts": [
    {"id": "cockpit", "part": "Mark1Cockpit"},
    {"id": "fuel",    "part": "MK1Fuselage", "on": "cockpit"},
    {"id": "intake",  "part": "MK1IntakeFuselage", "on": "fuel"},
    {"id": "engine",  "part": "JetEngine", "on": "intake"},
    {"id": "wing",    "part": "deltaWing", "on": "fuel", "radial": {"mirror": true, "side": "right", "up": -0.45, "forward": -0.89, "incidence": 2}},
    {"id": "elevon",  "part": "elevon3", "on": "wing", "radial": {"side": "back", "right": 0.95}},
    {"id": "fin",     "part": "tailfin", "on": "intake", "radial": {"side": "top", "forward": -0.4}},
    {"id": "nose",    "part": "SmallGearBay", "on": "cockpit", "radial": {"side": "bottom", "forward": 1.0}},
    {"id": "main",    "part": "SmallGearBay", "on": "wing", "radial": {"side": "bottom", "right": 1.2, "forward": -0.1}}
  ]
}
```

![An aircraft assembled by the AI from the list above](img/aircraft-sph.jpg)

### Fairings

The game leaves the shell to the player's mouse; the builder makes it.

**Over a payload.** Put a fairing base under the payload and the shell follows the payload's outline: at each height it is as wide as the payload is there or anywhere above it, taken by the corners of each part's shape and of its colliders (the game's own fairing editor keeps a shell 2 cm clear of the colliders; the builder leaves 7 cm), drawn as the tightest round, convex shell that keeps out of all of that. It starts from the base's own ring and closes over the top of the payload in a rounded nose as wide as the payload's top is. So a small probe on a wide base gets a shell that narrows from the base like a nose cone, and a payload wider than its base gets one that flares out under it and comes in again over its top.

```json
{
  "name": "Probe under a fairing",
  "parts": [
    {"id": "probe",  "part": "probeCoreOcto.v2"},
    {"id": "dish",   "part": "longAntenna", "on": "probe", "node": "top"},
    {"id": "bat",    "part": "batteryBankMini", "on": "probe"},
    {"id": "shell",  "part": "fairingSize1", "on": "bat"},
    {"id": "tank",   "part": "fuelTank", "on": "shell"},
    {"id": "engine", "part": "liquidEngine3.v2", "on": "tank"}
  ]
}
```

**An interstage.** A fairing base between two stages, with the upper stage's engine standing on it (on a decoupler on the base's top node), gets a shell round the decoupler and the engine that ends on the upper stage's tank, just above its foot and as wide as the tank is there, the way the game's own editor snaps a shell onto a part above it. It is thrown off when that decoupler fires, which is also when the upper engine lights.

```json
{
  "name": "Two stages and an interstage",
  "parts": [
    {"id": "probe",  "part": "probeCoreOcto.v2"},
    {"id": "tank2",  "part": "Rockomax16.BW", "on": "probe"},
    {"id": "eng2",   "part": "liquidEngine3.v2", "on": "tank2"},
    {"id": "dec",    "part": "Decoupler.1", "on": "eng2"},
    {"id": "shell",  "part": "fairingSize2", "on": "dec"},
    {"id": "tank1",  "part": "Rockomax32.BW", "on": "shell"},
    {"id": "eng1",   "part": "liquidEngineMainsail.v2", "on": "tank1"}
  ]
}
```

The builder sees an interstage by itself: an engine standing bell-down on the base's upper side, under a part at least three quarters as wide as the base. `"fairing": {"interstage": "tank2"}` names the part to end on; `"fairing": {"interstage": false}` closes the shell over everything above instead (a payload that has its own engine and a tank as wide as the base, say).

The base's interstage nodes, a pair every metre up the inside of the base (`interstage01a` pointing down, `interstage01b` up, then `02a`, `02b` and so on, named outright with `node` or `my_node`), can hold the upper stage instead: its tank on `interstage02b` (`"my_node": "interstage02b"` on the base, which then hangs under the tank), its engine hanging from `interstage02a` (`"node": "interstage02a"` on the engine), and a decoupler under the base. The base, its truss and the engine then stay with the upper stage.

The reply's `fairings` says what was made: how tall, how wide, how many parts are inside, the shape, and for an interstage the part it ends on and the decoupler it is thrown off with. `"fairing": {"height": 4.0, "radius": 1.1}` on the base sets a plain shell by hand (metres above the base, and out from its middle: one width from a short flare to a rounded nose); `"fairing": false` leaves the base bare. A payload too wide for the base's widest shell is warned of. The shell is written into the craft file as the game writes its own, so the game makes the panels and weighs and prices them; a shell over a payload is thrown off with the first stage that separates.

A part that folds out (an aerial, a solar panel) is read with its folding animation at its start, as the editor shows it; the parts tried come folded in their models anyway, so that has not been seen to change a shell.

![Three fairings as the builder makes them: above, each built with "fairing": false; below, the same with its shell](img/build-fairing-shapes.jpg)

*Each craft built twice in the assembly building, above with `"fairing": false` and below with its shell. Left: a small probe stage (a 1.25 m tank, a probe core, an aerial) on a 2.5 m base: the shell narrows from the base to a point. Middle: an interstage, a Terrier on a decoupler on the base under a 2.5 m tank: a plain sleeve from the base to the tank. Right: the upper stage held by the base's interstage nodes, its Poodle hanging under the tank: the shell bulges a little, the Poodle's top being as wide as the tank.*

### How it looks

Many parts come in several looks, which the game calls variants: a tank in white, black and white, dark or orange; an engine with its shroud, on a truss mount, or bare. `ksp_part_info` lists a part's, and `ksp_parts` with nothing asked for lists the looks there are across the catalogue and how many parts come in each.

```json
{
  "name": "Orbiter", "theme": "Dark",
  "parts": [
    {"id": "pod",  "part": "mk1pod.v2"},
    {"id": "tank", "part": "fuelTank.long", "on": "pod"},
    {"id": "low",  "part": "fuelTank.long", "on": "tank", "variant": "Gray and Orange"},
    {"id": "eng",  "part": "liquidEngine2.v2", "on": "low", "variant": "Bare"}
  ]
}
```

- **`theme`**, for the whole craft: every part that comes in that look gets its own version of it. Parts that do not have it are left as they come, and the reply says how many had it.
- **`variant`**, on one part: that part's look, by the game's name for it, the name the editor shows, or its theme. It overrides the craft's theme. A name the part does not have comes back as a warning that lists the ones it has.

A variant that changes a part's shape (marked `changes_shape`: an engine losing its shroud) moves what is attached to it, as it does when you switch it in the editor yourself.

The AI is also told what makes a craft look right: one diameter down each stack with an adapter where it changes, a nose cone on everything with a blunt top, boosters and fins in matched rings at one height, engines the width of their tank, one theme for the craft.

![The same rocket built with the theme White and with the theme Dark, its lowest tank given "Gray and Orange" both times](img/build-themes.jpg)

A build's reply warns of what will make a craft look wrong, the way it warns of one that is weak or will not fly. Each warning begins `Looks:`.

- **A step in width**: two parts joined end to end whose joining faces are of different sizes (a 2.5 m tank straight on a 1.25 m one). An engine under a wider tank is not counted: that is how rockets are.
- **A flat end left open on top**: a tank, a booster or a structural part whose upper end has nothing on it. Boosters want a nose cone each. It is drag as well as looks.
- **Tanks painted more than one way**: fuel tanks in different variants. `theme` gives the craft one look.
- **A squat rocket**: less than 1.6 times as tall as it is wide.

### Parts from mods

The catalogue is whatever the game has loaded, so the parts of any mod you install are in it and are built with exactly like the game's own. Each part says where it is from (`from`: the mod's folder in `GameData`; the game's own parts say `stock`, the two expansions' `Making History` and `Breaking Ground`), `ksp_parts` with nothing asked for counts the parts each has put in, and `mod` narrows a search to one of them.

What that rests on: the builder places parts by their attachment points and sizes as the game reports them, and reads thrust, fuel and the rest from the parts' own modules. The two expansions' parts, which the game treats the same way, are found and built with.

### Standing on its legs <!-- r4 -->

A craft built standing up that has landing legs (or wheels that run up and down along its axis) gets `landing_stance` in the build's reply: how it will stand once it has landed. For example: <!-- r4 -->

```json
"landing_stance": {
  "feet": [{"radius_m": 3.06, "angle_deg": -135.0}, {"radius_m": 3.06, "angle_deg": -45.0},
           {"radius_m": 3.06, "angle_deg": 45.0}, {"radius_m": 3.06, "angle_deg": 135.0}],
  "com_height_m": 4.57, "com_height_empty_m": 4.96,
  "footprint_radius_m": 3.06, "footprint_off_com_axis_m": 0.0,
  "nearest_edge_m": 2.16, "edge_to_height": 0.47, "tip_deg": 25.3, "tip_deg_empty": 23.5,
  "warning": "It falls over if it leans more than 24 degrees (with its tanks empty; 25 full); 25 or more is wanted. Spread the feet wider (longer girders or a wider stage), or keep the weight lower."
}
```

- `feet`: each foot seen down the craft's axis, how far from the axis and at what angle (counted as `angle` in `radial` is: from the craft's right towards its front). <!-- r4 -->
- `com_height_m`: how high the centre of mass is over the feet with the tanks as built; `com_height_empty_m` with the propellant of the lander's own engines burnt. <!-- r4 -->
- `footprint_radius_m`: how far the feet are from their middle; `footprint_off_com_axis_m`: how far that middle is from the centre of mass. <!-- r4 -->
- `nearest_edge_m`: from the centre of mass to the nearest edge of the shape the feet make on the ground, and `edge_to_height` that over the height. <!-- r4 -->
- `tip_deg`: how far the craft can lean before its centre of mass passes over that edge and it falls over (`tip_deg_empty`: with its tanks empty). On a slope there is that much less to spare on the downhill side. <!-- r4 -->
- `warning`, only when something is wrong: feet that point inward, fewer than three feet, the centre of mass outside them, a lean of less than 25 degrees, the middle of the feet more than 0.1 m off the centre of mass (less on a small lander), feet not level, a part of the craft (an engine bell, say) reaching below the feet. <!-- r4 -->

The reply's `notes` also say, for each set of legs, which way its feet point from where the leg is mounted: outward, inward or straight down, and how far. Where a leg is mounted turns it: an LT-1 Landing Strut on a tank's side points its foot down and out, but hung under a girder (`"side": "bottom"`) it points down and in, and four of them meet under the craft. `"rotate": 180` on such a leg turns its foot outward. <!-- r4 -->

The craft that lands is the part of it still there when the legs touch down: whatever is thrown off before that is left out. Each foot is the lowest point of its leg with the leg's deploy animation held at its extended end while it is measured, whether the leg is out or folded at the time (the leg is then put back exactly as it was). An LT-1's foot, extended, is about 2 m from where it is mounted; folded, about 1 m. Under the craft's weight the legs give a little, so the real centre of mass is a few centimetres lower than given: the figures are on the safe side. The crew's own weight is not counted. <!-- r4 -->

### Where the mass and the money are

`ksp_craft` with `action: info` and `breakdown: true` lists the craft's parts by kind, heaviest first: how many, what they weigh full and empty, what they cost, and each kind's share of the whole. On the test rocket above the two long tanks were 41% of the mass and the two radial decouplers 15% of the cost.

### Watching it being built

The craft is saved as an ordinary `.craft` file and opened in the editor, where you see it put together: it is hidden the moment it has loaded and its parts are brought out one after another in the order of the AI's list (each with its mirror or ring copies), every one growing into place with the editor's own click, the camera following and drawing back as the craft grows, and a line across the top saying what is being added (`Building Orbiter  5/14  FL-T400 Fuel Tank`). It takes about 0.4 seconds a step, 14 seconds at most (`show_s` sets it); `show: false` opens the craft whole at once.

Nothing about the craft is changed by this: it is only how the finished craft is shown. If you take hold of the craft while it is going on, it stops and everything is drawn.

(Until 2026-10-08 the whole craft simply appeared, after ten seconds in which nothing seemed to happen: the build waited on a sign that a part had started which the game only ever gives in flight. A build with `show: false` now takes about half a second.)

### Tried in the game

- **Fairings**, on 2026-10-08 with three craft: the game made the panels, added their mass and cost (82 kg and 49 funds on the smallest), and threw the shell off when the first stage separated. On 2026-10-09 the three craft in the picture were launched and staged 4.7 seconds after lift-off: each shell was thrown off as the stage under it separated; the interstage craft's Terrier and the hung Poodle lit then, the Poodle running at 99 kN through the fairing base it hangs in, with the lower stage gone and nothing harmed.
- **The probe stage's shell** is 2.86 m tall: its Terrier, tank, battery, probe core and aerial stand 2.45 m on the base, and the nose closes over the aerial's tip.
- **The look warnings**, on two craft: one built to draw the first three (it drew all three) and an ordinary two-stage rocket with nose cones on its boosters (it drew none).

## Using it

- **Look the parts up first.** Names like `liquidEngine3.v2` cannot be guessed: `ksp_parts` finds them, and `ksp_part_info` gives a part's size, nodes, looks and wing data.
- **Build top-down**, from the command pod or probe core at the top.
- **Read the reply, change the list, build again:** the delta-v and TWR of each stage, the `structure` estimate ([Structure and strain](Structure-and-strain.md)), the `Looks:` warnings, `fairings`, and the `notes`.
- **Make it look right:** one diameter down each stack, nose cones on blunt tops, matched rings, one theme. A payload narrower than the stage under it goes inside a fairing.
- **A lander:** read `landing_stance`; a `tip_deg` of 25 or more is wanted. Spread the feet wider (longer girders or a wider stage) or keep the weight lower, and turn LT-1s hung under girders outward with `"rotate": 180`. <!-- r4 -->
- **A lander's turning torque:** with the engine off (between the braking and the final hover) only reaction wheels, and RCS when it is switched on, turn the craft. A probe core's small wheel is enough for a small lander but not a big one: a 9 t, 33 m tall hopper with only a probe core (0.3 kNm) swung up to 75 degrees in its fall and tumbled at touchdown, and with two Advanced Inline Stabilizers (`advSasModule`, 30 kNm together) it landed 1 m from the aim. `ksp_vessel` gives `turn_authority`; `ksp_land` gives `turn_warning` when a 90-degree turn would take over 45 s (the hopper needed 62 s; a 4.8 t lander that turned in 28 s landed well). <!-- r4 -->
- **Too heavy or too dear:** `ksp_craft` `info` with `breakdown: true` says where the mass and the money are.
- **Rebuilding the same design over and over:** `show: false` saves the few seconds of the show.

## What it leaves out

- **Parts from mods have not been tried**: none was installed in the fork's test game. Parts whose shape is made by a mod at run time (procedural tanks and wings, parts switched by B9PartSwitch) will be placed as their unswitched shape. In the test game B9PartSwitch is used only by StockWaterfallEffects, for a "Plume" switch on the Mammoth and the Vector (hydrolox, methalox, or one simpler plume) that changes the look of the exhaust and nothing of the part, so nothing is placed wrongly; procedural parts are not installed.
- **Fairings, not tried:** a long burn of an engine hung from the interstage nodes, which fires down onto the base's plate (for the few seconds watched nothing came to harm); a fairing over a payload that has its own engine and a tank nearly as wide as the base, which the builder takes for an interstage unless told `{"interstage": false}`.
- **Standing on its legs** has not been tried in a game yet. <!-- r4 -->

## See also

- On the KSP wiki: [Parts](https://wiki.kerbalspaceprogram.com/wiki/Parts), [Vehicle Assembly Building](https://wiki.kerbalspaceprogram.com/wiki/Vehicle_Assembly_Building), [Spaceplane Hangar](https://wiki.kerbalspaceprogram.com/wiki/Spaceplane_Hangar), [Stage](https://wiki.kerbalspaceprogram.com/wiki/Stage), [Radial size](https://wiki.kerbalspaceprogram.com/wiki/Radial_size), [Fairing](https://wiki.kerbalspaceprogram.com/wiki/Fairing), [LT-1 Landing Struts](https://wiki.kerbalspaceprogram.com/wiki/LT-1_Landing_Struts), [Addon](https://wiki.kerbalspaceprogram.com/wiki/Addon).
- [Structure and strain](Structure-and-strain.md): whether the craft holds together, and the struts and autostruts that help it.
- [The air](The-air.md): whether the craft flies straight through the air.
- [Playing a career](Playing-a-career.md): the checks before a launch, and the buildings' limits.
- [Tools and autopilots](Tools-and-autopilots.md).
