---
name: cs29-klaw
description: Change set cs29 -- the Klaw (Advanced Grabbing Unit) in ksp_dock -- the AI arms a Klaw, flies it into a craft that has no docking port, grabs it, and lets go again with undock; read in the game's code (ModuleGrappleNode) and its parts' configs
metadata:
  status: current
  owner: Chris
  written: 2026-12-03
---

# cs29 -- The Klaw in ksp_dock

**What this is.** The record of the Klaw in the bridge's docking commands: why, what the game's Klaw does (read in its
code), what the bridge does with it, what was tried, and how to keep it through an upstream merge.

**What this is not.** Not a change to docking with ports: upstream's `DockProgram` is unchanged, and a craft with a
free pair of ports still docks by them.

| | |
| --- | --- |
| **Change set** | `cs29` |
| **Status** | `IN PROGRESS` (2026-12-03): coded; both variants compile; `bridge_check.py --offline` 1.24.0 passes (PASS 28, WARN 1). **In both games** since 7:09 PM, both stopped (builds `20261203190934` and `20261203190942`; Chris, form `Mac-1203-76a8`, "A"); not yet tried there |
| **Touches** | `src/AIBridge/Pilot/GrappleProgram.cs` 1.0.0 (new, ours); `src/AIBridge/Api/KlawApi.cs` 1.0.0 (new, ours); `src/AIBridge/Api/DockApi.cs` (upstream's: 3 markers, one line of code each); `mcp/ksp_mcp.py` (upstream's: 1 marker; `ksp_dock`'s description, `target_part`, the speed's default with a Klaw); `CustomCodeBuildScripts/bridge_check.py` 1.24.0 (ours) |
| **Upstream** | Could be offered: a feature upstream's docking does not have. Ours until it has flown |
| **Related** | [cs27](cs27-multiplayer-lmp.md) (LunaMultiplayer: a grab is `Part.Couple`, which it patches), the space station (the playing session's plan, form `Mac-1203-5a1d`) |

## 1. Why (Chris, 2026-12-03)

Before the two-game space station, form `Mac-1203-ed4f` asked about Klaw support in `ksp_dock`. Chris: "Yes we can use
Klaw parts." The letters asked again (form `Mac-1203-76a8`), his answer "A": "Code it now, installed in both games when
neither is flying."

## 2. What the game's Klaw does (read in its code, 2026-12-03)

With the probe (`CustomCodeBuildScripts/ksp-probe`) on KSP 1.12.5's `Assembly-CSharp.dll`, and the parts' configs
(`GameData/Squad/Parts/Utility/GrapplingDevice/part.cfg`, `smallClaw/smallClaw.cfg`):

| What | Where | What it does |
| --- | --- | --- |
| Armed | `SetupFSM` (`on_enable`, `on_disable`) | The module is `Disabled` until its Arm animation (`ModuleAnimateGeneric`, the module `deployAnimationController` names) reaches `Progress` 1, then `Ready`; below 1 again, `Disabled`. Arm and Disarm are that module's `Toggle`. |
| Looking | `FindContactParts` | Each physics step while `Ready`: a ray along the tip's (`ArticulatedCap`) facing finds the part in front. |
| Contact | `CheckGrappleContact`, `SetupFSM` | It grabs when the hit is within `captureRange`, the tip faces into the surface (`Dot(forward, -normal)` over `captureMinFwdDot`), and the two parts' speeds differ by less than `captureMaxRvel`. Both Klaws' configs: 0.1 m, 0.733 (within about 43 degrees), 1 m/s (the module's defaults, 0.06 m, 0.998, 0.3 m/s, are overridden). |
| Grabbed | `Grapple` | `Part.Couple`: one craft. The state is `Grappled` (`Grappled (same vessel)` when it holds its own craft). |
| Let go | `Release`, `ReleaseSameVessel` | `Part.Undock`; it stays armed and grabs again whatever it touches. |

## 3. What the bridge does

- **`ports`** lists this vessel's Klaws under `klaws`: state, armed or not, and, when holding, its pivot (free or
  locked).
- **`dock`** uses a Klaw when `my_port` names one ("klaw" or "claw" will do), or when this vessel has a Klaw and no free
  pair of ports of the same size fits (no port here, none on the target, none free). `target_part` (a part's title,
  name or id) says which part to grab; without it, the part the Klaw's ray meets first. `speed` is 1 m/s by default and
  at most 1, the Klaw's own limit. It starts `GrappleProgram`:
  1. arms the Klaw (`Toggle`, once; again only if it stopped short) and waits for `Ready`;
  2. finds the place: a ray from the tip toward the target part (or the target's centre of mass); the first part of the
     target it meets, the point and the surface's facing there, kept in that part's own frame so they turn with it;
  3. flies as upstream's `DockProgram` flies to a port (the same speeds, thruster law, check of the thrusters'
     direction, backing off to line up again, up to five tries), with the place on the hull for the port: faces into
     the surface, flies round to a point 12 m or more in front of it, and closes along its facing at 0.12 to 0.6 m/s
     until the Klaw takes hold.
  It ends when the state is `Grappled` (or the target is the vessel flown), and says by which part and whether the
  pivot is free. It stops on what stops `DockProgram`, and when the Klaw does not arm within 40 s or no part of the
  target is found in front of it within 10 s.
- **`undock`** lets go with a Klaw that holds something, when `port` names it or when no docking port of this vessel is
  docked; the reply says it is still armed.
- **Under LunaMultiplayer** (cs27): the grab is `Part.Couple` and the letting go `Part.Undock`, both patched by LMP, so
  the other players see them. Arming is `ModuleAnimateGeneric.Toggle`; LMP tracks that module's fields
  (`aniState`, `animSwitch`, `animTime`), so the other players see the Klaw armed too; and the Arm and Release presses
  are relayed as clicks are (cs27's `Multiplayer.PartButton`, form `Mac-1203-7a3b` answer 2). A dock under LMP keeps the
  dominant craft (cs27 sec. 2), so who keeps the craft after a grab follows the game's rule (`Vessel.GetDominantVessel`:
  the higher vessel type, then the heavier).

## 4. How it was tried

- **Without the game:** both variants compile (`./build.sh check`); `bridge_check.py --offline` 1.24.0: PASS 28,
  WARN 1 (upstream's long instructions, as before), FAIL 0; cs29's 4 markers counted.
- **Not yet in the game.** To try, in the test save first: a craft with a Klaw and RCS beside a craft with no port,
  within 200 m at rest; `ksp_dock dock my_port="klaw"`; `ksp_wait program_done`; `ksp_dock ports` shows `Grappled`;
  `ksp_dock undock port="klaw"`. Then with `target_part`. Then under LMP with the second game watching.

## 5. After an upstream merge

Check `DockApi.cs`'s three marked lines still sit after `o.Add("this_vessel", mine)`, after the line that lists both
vessels' ports in `Dock`, and after the docked-ports loop in `Undock`. `GrappleProgram`'s flying law is a copy of
`DockProgram`'s: if upstream changes that law, consider the same change here.

## 6. Licences

All ours; the game's behaviour read for the facts only.

## History

| Date | Change |
| --- | --- |
| 2026-12-03 | Installed in both games, with both stopped (7:09 PM). |
| 2026-12-03 | Written and coded (Chris, form `Mac-1203-76a8`, "A"): the game's Klaw read in its code, `GrappleProgram` and `KlawApi`, three lines in `DockApi.cs`, `ksp_dock`'s description; compiled, offline checks pass. |
