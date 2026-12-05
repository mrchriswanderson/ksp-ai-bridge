# Refueling

The AI can move liquid fuel, oxidizer, monopropellant, xenon, electric charge and ore between the tanks of the craft it flies, as the game's own In/Out transfer buttons do: `ksp_resources`. Docked to a station or a tanker, a craft is one craft with it, so this is how a craft refuels in orbit, fills a lander for the trip home, or tops up a depot. Upstream's build has none of this.

## What can move

* **Only within one craft.** Two craft trade only once they are docked, or one holds the other with a Klaw. Apart, nothing moves: dock first.
* **Solid fuel and ablator never move**: the game shows no transfer buttons for them. Liquid fuel, oxidizer, monopropellant, xenon, electric charge, ore and EVA propellant do.
* **The game's rules apply.** With the save's "Resource transfer obeys crossfeed rules" on (the difficulty settings, Advanced), only between parts that can crossfeed; off (the default), between any two tanks. In a career, the Research and Development building must have been upgraded once.
* **A tank whose flow is switched off** in its right-click window neither gives nor takes. Switch a tank off to keep it out of every transfer: a lifeboat's fuel, say.

## Looking: `ksp_resources` `list`

* `resources`: each resource's total in the craft, the room left, and whether it can be moved.
* `crafts`: the craft each part came from before it was docked, each with what it holds, so a station's core, its depot and a visitor are told apart ("Dynawing: LiquidFuel 120/1440"). Two craft of one name are numbered ("Tanker (2)").
* With `resource`: each tank holding it, with its id, part, craft, amount and capacity, and "flow off" where it is switched off.
* `crossfeed_rule` (obeyed or ignored), `transfer_locked` in a career before the upgrade, and the running `transfer`, if there is one.

## Moving: `ksp_resources` `transfer`

| Parameter | What |
| --- | --- |
| `resource` | The resource, or a list such as `["LiquidFuel", "Oxidizer"]`, each moved on its own |
| `from`, `to` | Parts: ids, names or titles, as `list` or `ksp_vessel_parts` give them; one or a list |
| `from_craft`, `to_craft` | Every part of a craft, by its name in `list`'s `crafts` |
| `amount` | Units of each resource to move; left out, as much as fits (until the receiving tanks are full or the giving ones empty) |
| `leave` | Kept in the giving tanks: units (`"200"`) or a share of their capacity (`"50%"`), a reserve for the trip home |

* **The game's rate.** Each receiving tank takes at most a twentieth of its capacity per game second: a full tank in 20 seconds at 1x, faster in physics warp. The giving tanks give in step, each its share of what they hold.
* **The reply** says what will move (`will_move`), about how long it takes (`about_s`, game seconds), the reserve kept, and any tank left out.
* **It runs by itself.** The AI can do other things meanwhile; a flight event says when it is done ("transfer done: LiquidFuel 1200 from Station Depot to Dynawing") and ends a `ksp_wait`.
* **It ends early** with `ksp_resources` `stop`, when the player presses Pause AI, when another craft is taken, at a time warp on rails (none starts on rails), or when its tanks leave the craft (an undock). One transfer runs at a time.

For example, filling a visitor from a station's depot, keeping half the depot for later, then waiting for it:

```
ksp_resources {"action": "list"}
ksp_resources {"action": "transfer", "resource": ["LiquidFuel", "Oxidizer"], "from_craft": "Station Depot", "to_craft": "Dynawing", "leave": "50%"}
ksp_wait {"timeout_s": 120}
```

## A tanker or a depot

* **Docking ports on both**, of one size.
* **Liquid fuel and oxidizer together.** The game's tanks hold them 9 to 11; move both in one transfer so the receiving tanks stay in that ratio.
* **Reserves**: `leave` keeps a share in the givers; a tank switched off keeps all of it.
* **Monopropellant**: while docked, the joined craft's RCS draws from every tank, the station's too, but a visitor's own tanks are as empty as before once it undocks. Fill them with a transfer before undocking.

## On a LunaMultiplayer server

* **Only the player who flies the joined craft moves its fuel**: a transfer is refused while spectating.
* **The crossfeed rule is the server's** (`ObeyCrossfeedRules`); this fork's test server has it off, so any two tanks can trade.
* **The other games see the new amounts within about 2.5 s**: LMP sends the flown craft's resources that often. Undock a few seconds after the transfer ends, so the server has them.
* **One game at a time at the station**: see [Multiplayer](Multiplayer.md#meeting-another-players-craft).

## By hand

Open the right-click windows of the giving and the receiving tanks (two or more windows), and press In on the receiver or Out on the giver. The AI's transfer does the same, at the same rate.

## Not tried yet

In the build since 2026-12-05 (`20261205024355`), not yet used in a flight.
