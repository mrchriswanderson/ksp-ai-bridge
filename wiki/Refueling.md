# Refueling

Moving liquid fuel, oxidizer, monopropellant, xenon, electric charge and ore between the tanks of the craft the AI flies, as the game's own In/Out transfer buttons do. The tool is `ksp_resources`. Docked to a station or a tanker, a craft is one craft with it, so this is how a craft refuels in orbit, fills a lander for the trip home, or tops up a depot. Upstream's build has none of this.

![A station in orbit with a winged craft docked by its nose to the station's fuel pod: one craft of 167 parts](img/refuel-dynawing-docked.jpg)

## Why it matters in the game

A rocket leaves the pad with all the fuel it will ever have, unless it meets another craft. Docking is the way round that. In the KSP wiki's words it "allows separate ships to join into a single entity that is controlled as one and allows the transfer of resources and Kerbonauts between connected modules" ([Docking](https://wiki.kerbalspaceprogram.com/wiki/Docking)). The wiki lists what players do with it: tankers that fill a large ship in orbit before it leaves for another world ([Docking: In-orbit refueling](https://wiki.kerbalspaceprogram.com/wiki/Docking#In-orbit_refueling)), a lander that leaves its return fuel in orbit and docks with it again ([Docking: Detachable landing craft](https://wiki.kerbalspaceprogram.com/wiki/Docking#Detachable_landing_craft)), and stations that refuel visiting craft. For a craft that has run dry, its advice is to "put at least one docking port on every ship you want to keep", so that a tanker can reach it ([Catastrophic failure: Not enough Fuel](https://wiki.kerbalspaceprogram.com/wiki/Catastrophic_failure#Not_enough_Fuel)).

For an AI the game's way is a poor fit. A player opens the right-click windows of two tanks, presses In or Out, and keeps the windows open until the bars stop moving. `ksp_resources` does the same in one call, at the game's own rate, runs by itself while the AI does other things, and says when it is done. It moves fuel and oxidizer together, keeps a reserve where it is asked to, and names the craft each tank came from, so a station's depot and a visitor are not mixed up.

## How the game works it out

- **One craft only.** Resources move only between parts of one craft. Two craft become one once they are docked, or one holds the other with a Klaw; apart, nothing moves. To dock, both need "docking ports of equal size" ([Docking: Docking ports](https://wiki.kerbalspaceprogram.com/wiki/Docking#Docking_ports)).
- **What moves.** Liquid fuel, oxidizer, monopropellant, xenon, electric charge, ore and EVA propellant. Solid fuel and ablator never move, and the game shows no transfer buttons for them: solid fuel "can't be replenished, transferred between parts, or routed throughout a vessel" ([Solid fuel](https://wiki.kerbalspaceprogram.com/wiki/Solid_fuel)), and ablator "can not be replenished or transferred between parts" ([Ablator](https://wiki.kerbalspaceprogram.com/wiki/Ablator)).
- **By hand.** The player opens the right-click windows of the giving and the receiving tanks (two or more windows) and presses In on the receiver or Out on the giver. "The transfer is stopped automatically once the source container is empty or the target container is full", and the windows "must stay open, otherwise the transfer will stop as well" ([Resource: Flow, transfer and crossfeed](https://wiki.kerbalspaceprogram.com/wiki/Resource#Flow,_transfer_and_crossfeed)). The AI's transfer does the same, at the same rate.
- **In a career** the Research and Development building must have been upgraded once: its second level "allows transferring resources manually between parts" ([Research and Development: Levels](https://wiki.kerbalspaceprogram.com/wiki/Research_and_Development#Levels)).
- **The crossfeed rule.** With the save's "Resource transfer obeys crossfeed rules" on (the difficulty settings, Advanced), resources move only between parts that can crossfeed: parts that "allow fuel to move automatically through them to other parts that are attached to them" ([Resource: Flow, transfer and crossfeed](https://wiki.kerbalspaceprogram.com/wiki/Resource#Flow,_transfer_and_crossfeed)). Off (the default), between any two tanks.
- **A tank whose flow is switched off** in its right-click window neither gives nor takes.
- **Fuel and oxidizer belong together.** Rocket tanks hold them 9 to 11, the mix the engines burn ([Liquid fuel](https://wiki.kerbalspaceprogram.com/wiki/Liquid_fuel#Associated_container_and_engine_types)), but the game moves each on its own: "ratios can be thrown off if not done carefully" ([Oxidizer](https://wiki.kerbalspaceprogram.com/wiki/Oxidizer)).
- **What feeds the engines.** Liquid fuel reaches an engine only from tanks joined to it, directly or by a fuel duct ([Liquid fuel: Flow and transfer](https://wiki.kerbalspaceprogram.com/wiki/Liquid_fuel#Flow_and_transfer)). Monopropellant is different: "Stored monopropellant is available to every thruster on a vessel" ([Monopropellant](https://wiki.kerbalspaceprogram.com/wiki/Monopropellant)).

## What the bridge tells the AI

### Looking: `ksp_resources` `list`

- `resources`: each resource's total in the craft, the room left, and whether it can be moved.
- `crafts`: the craft each part came from before it was docked, each with what it holds, so a station's core, its depot and a visitor are told apart ("Dynawing: LiquidFuel 120/1440"). Two craft of one name are numbered ("Tanker (2)").
- With `resource`: each tank holding it, with its id, part, craft, amount and capacity, and "flow off" where it is switched off.
- `crossfeed_rule` (obeyed or ignored), `transfer_locked` in a career before the upgrade, and the running `transfer`, if there is one.

### Moving: `ksp_resources` `transfer`

| Parameter | What |
| --- | --- |
| `resource` | The resource, or a list such as `["LiquidFuel", "Oxidizer"]`, each moved on its own |
| `from`, `to` | Parts: ids, names or titles, as `list` or `ksp_vessel_parts` give them; one or a list |
| `from_craft`, `to_craft` | Every part of a craft, by its name in `list`'s `crafts` |
| `amount` | Units of each resource to move; left out, as much as fits (until the receiving tanks are full or the giving ones empty) |
| `leave` | Kept in the giving tanks: units (`"200"`) or a share of their capacity (`"50%"`), a reserve for the trip home |

- **The game's rate.** Each receiving tank takes at most a twentieth of its capacity per game second: a full tank in 20 seconds at 1x, faster in physics warp. The giving tanks give in step, each its share of what they hold.
- **The reply** says what will move (`will_move`), about how long it takes (`about_s`, game seconds), the reserve kept, and any tank left out.
- **It runs by itself.** The AI can do other things meanwhile; a flight event says when it is done ("transfer done: LiquidFuel 1200 from Station Depot to Dynawing") and ends a `ksp_wait`.
- **It ends early** with `ksp_resources` `stop`, when the player presses Pause AI, when another craft is taken, at a time warp on rails (none starts on rails), or when its tanks leave the craft (an undock). One transfer runs at a time.

For example, filling a visitor from a station's depot, keeping half the depot for later, then waiting for it:

```
ksp_resources {"action": "list"}
ksp_resources {"action": "transfer", "resource": ["LiquidFuel", "Oxidizer"], "from_craft": "Station Depot", "to_craft": "Dynawing", "leave": "50%"}
ksp_wait {"timeout_s": 120}
```

### Keeping a tank out: `ksp_resources` `flow`

`flow` throws the same switch as a tank's right-click window: `on: false` locks the tanks so they neither give nor take (the engines leave them alone: a reserve), `on: true` lets them flow again. It works on `resource` (one or a list) in the parts named in `parts`, or in every part of the craft named in `craft`, or in the whole craft if neither is given. The reply lists each tank with its flow. Locking every charged electric charge tank, which would leave the probe cores and SAS without power, is refused unless `force: true`.

### Tried in the game

In the build since 2026-12-05 (`20261205024355`), on a LunaMultiplayer server, twice on 2026-12-05: monopropellant from a docked pod into a station's tanks with `leave` as an amount, and with `leave` as a share then an undock. Both moved what was asked, and the server's copy of the craft showed it tank by tank.

![The panel during the second try: "moving resources from Station Fuel Pod to Dynawing", then "transfer done: MonoPropellant 205"](img/refuel-transfer-panel.jpg)

The second try, the craft above: `{"resource": "MonoPropellant", "from_craft": "Station Fuel Pod", "to_craft": "Dynawing", "leave": "50%"}` moved 205 units into seven tanks in about 2 seconds and kept 375, half the pod's 750. In this build the "transfer done" line shows twice in the panel; from the next build, once.

## Using it

### A tanker or a depot

- **Docking ports on both**, of one size. Dock first (`ksp_dock`, with ports or a Klaw), then `list` to see the joined craft.
- **Liquid fuel and oxidizer together.** The game's tanks hold them 9 to 11; move both in one transfer so the receiving tanks stay in that ratio.
- **Reserves**: `leave` keeps a share in the givers; a tank switched off keeps all of it. Switch a tank off to keep it out of every transfer: a lifeboat's fuel, say.
- **A tank that does not feed the engines** (for example a spare tank in a cargo bay with no fuel line to them): move its fuel into the tanks that do before the burn that needs it. Any two tanks can trade while the crossfeed rule is off (above).
- **Monopropellant**: while docked, the joined craft's RCS draws from every tank, the station's too, but a visitor's own tanks are as empty as before once it undocks. Fill them with a transfer before undocking.

### On a LunaMultiplayer server

- **Only the player who flies the joined craft moves its fuel**: a transfer is refused while spectating.
- **The crossfeed rule is the server's** (`ObeyCrossfeedRules`); this fork's test server has it off, so any two tanks can trade.
- **The other games at your time see the new amounts within a few seconds**: LMP sends the flown craft's resources every 2.5 s, and the server keeps at most one update per craft every 2.5 s, so stay docked about 6 s after the transfer ends. A game behind yours in time sees them only once its clock passes that moment (see [Multiplayer](Multiplayer.md#time-each-player-has-their-own)).
- **One game at a time at the station**: see [Multiplayer](Multiplayer.md#meeting-another-players-craft).

## What it leaves out

- **Two craft apart.** Nothing moves between craft that are not docked or held by a Klaw: dock first.
- **Solid fuel and ablator**, which the game itself never moves.
- **More than one transfer at once.** One runs at a time.
- **Time warp on rails.** It stops a transfer, and none starts on rails.
- **What has been tried:** the tries written up here moved monopropellant.

## See also

- On the KSP wiki: [Docking](https://wiki.kerbalspaceprogram.com/wiki/Docking), [Resource](https://wiki.kerbalspaceprogram.com/wiki/Resource), [Liquid fuel](https://wiki.kerbalspaceprogram.com/wiki/Liquid_fuel), [Oxidizer](https://wiki.kerbalspaceprogram.com/wiki/Oxidizer), [Research and Development](https://wiki.kerbalspaceprogram.com/wiki/Research_and_Development), [Advanced Grabbing Unit](https://wiki.kerbalspaceprogram.com/wiki/Advanced_Grabbing_Unit) (the Klaw).
- [Multiplayer](Multiplayer.md): refueling at a station on a shared server.
- [Playing a career](Playing-a-career.md): the buildings and their upgrades.
- [Tools and autopilots](Tools-and-autopilots.md).
