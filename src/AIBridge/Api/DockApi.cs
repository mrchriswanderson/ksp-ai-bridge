using System;
using System.Collections;
using System.Collections.Generic;
using AIBridge.Pilot;
using UnityEngine;

namespace AIBridge.Api
{
    /// <summary>Docking ports: what there is, docking with another vessel, and letting go again.</summary>
    public static class DockApi
    {
        static BridgeHost host;

        public static void Register(BridgeHost h)
        {
            host = h;
            Rpc.Sync("ports", "Docking ports on this vessel and on the target vessel, with their state. params: {target}", Ports).AlwaysAllowed = true;
            Rpc.Sync("dock", "Dock with another vessel using RCS (rendezvous first). params: {target: vessel name or id (default: the current target), my_port, target_port, speed, roll}", Dock);
            Rpc.Async("undock", "Release a docked docking port; the vessel becomes two. params: {port}", Undock);
            // FORK: R4-267 (r4) -- stop a docking with a brake, not by cutting the thrusters
            Rpc.Sync("dock_abort", "Abort a running docking (or Klaw grab): it brakes to rest against the target, then ends.", DockAbort);
        }

        /// <summary>FORK: R4-267 (r4) -- the running docking or Klaw program told to brake to rest and end.</summary>
        static object DockAbort(Args a)
        {
            Program p = Autopilot.I.Program;
            if (p is DockProgram d) d.Abort(Autopilot.I);
            else if (p is GrappleProgram g) g.Abort(Autopilot.I);
            else throw new ApiException("No docking is running" + (p != null ? " (running: " + p.Name + ")" : "") + "; nothing to abort. To stop a drift, hold target_retrograde with RCS (ksp_attitude) or plan match_velocity.");
            return new JObj().Add("aborting", p.Name).Add("doing", "braking to rest against the target on RCS, still facing it; the program ends at rest (or fails after 3 minutes)")
                .Add("next", "ksp_wait until={\"program_done\": true}; then RCS and SAS are as they were before the docking");
        }

        static List<ModuleDockingNode> PortsOf(Vessel v)
        {
            var list = new List<ModuleDockingNode>();
            foreach (Part p in v.parts)
                foreach (PartModule m in p.Modules)
                    if (m is ModuleDockingNode n) list.Add(n);
            return list;
        }

        static bool Free(ModuleDockingNode n) => n.state != null && n.state.StartsWith("Ready", StringComparison.OrdinalIgnoreCase) && n.otherNode == null;

        static bool Compatible(ModuleDockingNode a, ModuleDockingNode b)
        {
            if (a.nodeTypes != null && b.nodeTypes != null && a.nodeTypes.Count > 0 && b.nodeTypes.Count > 0) return a.nodeTypes.Overlaps(b.nodeTypes);
            return a.nodeType == b.nodeType;
        }

        static JObj Describe(ModuleDockingNode n)
        {
            var o = new JObj();
            o.Add("id", n.part.flightID);
            o.Add("part", n.part.partInfo.title);
            o.Add("size", n.nodeType);
            o.Add("state", n.state);
            if (n.otherNode != null && n.otherNode.part != null) o.Add("joined_to", n.otherNode.part.partInfo.title);
            // FORK: R4-254 (r4) -- which side of a docked pair this port is, and a pair an undock left joined
            ModuleDockingNode partner = TreePartner(n);
            if (partner != null)
            {
                o.Add("side", n.part.parent == partner.part ? "child: an undock splits the craft here" : "parent: an undock splits the craft at the other port");
                if (!DockProgram.IsDocked(n)) o.Add("stuck", "'" + n.state + "' but still joined to " + partner.part.partInfo.title + " (" + partner.part.flightID + "): undock again to free it");
            }
            if (n.sameVesselDockJoint != null) o.Add("extra_joint", true);
            if (n.part.ShieldedFromAirstream) o.Add("note", "inside a closed bay or fairing");
            return o;
        }

        // FORK: R4-254 (r4) -- the docking port at the other end of this port's own link in the part tree (they are parent and
        // child, and one names the other), or null. A docked pair joined by the tree splits only where the tree does.
        static ModuleDockingNode TreePartner(ModuleDockingNode n)
        {
            if (n == null || n.part == null) return null;
            Part p = n.part;
            if (p.parent != null)
                foreach (PartModule m in p.parent.Modules)
                    if (m is ModuleDockingNode o && Names(n, o)) return o;
            foreach (Part ch in p.children)
                if (ch != null)
                    foreach (PartModule m in ch.Modules)
                        if (m is ModuleDockingNode o && Names(n, o)) return o;
            return null;
        }

        static bool Names(ModuleDockingNode a, ModuleDockingNode b) =>
            a.otherNode == b || b.otherNode == a || (b.part != null && a.dockedPartUId == b.part.flightID) || (a.part != null && b.dockedPartUId == a.part.flightID);

        static Vessel ResolveTarget(Args a, Vessel v, bool required)
        {
            string name = a.Str("target");
            Vessel target = null;
            if (!string.IsNullOrEmpty(name))
            {
                target = NavApi.FindVessel(name);
                if (target == null) throw new ApiException("No vessel named '" + name + "'. Use vessels to list them.");
            }
            else if (v.targetObject is Vessel tv) target = tv;
            else if (v.targetObject is ModuleDockingNode tn) target = tn.vessel;
            if (target == v) throw new ApiException("That is the vessel being flown.");
            if (target == null && required) throw new ApiException("Say which vessel to dock with: target (a vessel name or id), or set a target first.");
            return target;
        }

        static object Ports(Args a)
        {
            Vessel v = FlightApi.Active();
            var o = new JObj();
            var mine = new List<object>();
            foreach (ModuleDockingNode n in PortsOf(v)) mine.Add(Describe(n));
            o.Add("this_vessel", mine);
            // FORK: cs29 -- this vessel's Klaws, beside its ports
            List<object> klaws = KlawApi.List(v); if (klaws != null) o.Add("klaws", klaws);
            Vessel target = ResolveTarget(a, v, false);
            if (target != null)
            {
                o.Add("target", target.GetDisplayName());
                o.Add("distance_m", Math.Round((target.GetWorldPos3D() - v.GetWorldPos3D()).magnitude, 1));
                if (!target.loaded) o.Add("target_ports", "unknown: the target is too far away to be loaded (get within about 2 km)");
                else
                {
                    var theirs = new List<object>();
                    foreach (ModuleDockingNode n in PortsOf(target)) theirs.Add(Describe(n));
                    o.Add("target_ports", theirs);
                }
            }
            int thrusters = 0;
            foreach (Part p in v.parts) if (p.FindModuleImplementing<ModuleRCS>() != null) thrusters++;
            o.Add("rcs_thrusters", thrusters);
            return o;
        }

        // FORK: R4-172 (r4) -- the propellant an RCS thruster reaches none of, or null
        static string RcsDry(ModuleRCS rcs)
        {
            if (rcs.propellants == null || rcs.part == null) return null;
            foreach (Propellant pr in rcs.propellants)
            {
                if (pr == null || pr.name == "ElectricCharge") continue;
                rcs.part.GetConnectedResourceTotals(pr.id, pr.GetFlowMode(), out double amount, out double _, true);
                if (amount <= 1e-6) return pr.name;
            }
            return null;
        }

        static ModuleDockingNode Pick(List<ModuleDockingNode> ports, string selector, string whose)
        {
            if (string.IsNullOrEmpty(selector)) return null;
            foreach (ModuleDockingNode n in ports)
                if (n.part.flightID.ToString() == selector.Trim()) return n;
            foreach (ModuleDockingNode n in ports)
                if (n.part.partInfo.title.IndexOf(selector, StringComparison.OrdinalIgnoreCase) >= 0 || n.part.partInfo.name.IndexOf(selector, StringComparison.OrdinalIgnoreCase) >= 0) return n;
            throw new ApiException("No docking port matching '" + selector + "' on " + whose + ". Use ports to list them.");
        }

        /// <summary>
        /// FORK: R4-292 (r4) -- the target port a docking would choose (for ksp_plan approach): the targeted port, else the free one that
        /// matches a free port of this craft and faces it most squarely, as Dock picks; <paramref name="mine"/> the port of this craft.
        /// Null when the target is not loaded or has no such port.
        /// </summary>
        internal static ModuleDockingNode ApproachPort(Vessel v, Vessel target, ITargetable targeted, out ModuleDockingNode mine)
        {
            mine = null;
            if (v == null || target == null || !target.loaded) return null;
            ModuleDockingNode their = targeted as ModuleDockingNode ?? Wanted(target), pick = null;   // FORK: R4-426 (r5) -- Wanted
            double best = double.NegativeInfinity;
            foreach (ModuleDockingNode m in PortsOf(v))
            {
                if (!Free(m) || m.part.ShieldedFromAirstream) continue;
                foreach (ModuleDockingNode t in PortsOf(target))
                {
                    if ((their != null && t != their) || !Free(t) || !Compatible(m, t)) continue;
                    double facing = Vector3d.Dot(((Vector3d)t.nodeTransform.forward).normalized, ((Vector3d)m.nodeTransform.position - (Vector3d)t.nodeTransform.position).normalized);
                    if (v.GetReferenceTransformPart() == m.part) facing += 0.5;
                    if (facing > best) { best = facing; pick = t; mine = m; }
                }
            }
            if (pick == null && their != null && Free(their)) pick = their;
            return pick;
        }

        // FORK: R4-426 (r5) -- the port asked for with ksp_vessels target port=. The game keeps a docking port as its target only
        // close by (set from 201 m it was gone within a frame), so the bridge keeps the choice itself: the approach and the
        // docking use it while the same craft is the target, until another target is set.
        static Guid wantedCraft;
        static uint wantedPort;

        internal static void Want(ModuleDockingNode n)
        {
            wantedCraft = n != null && n.vessel != null ? n.vessel.id : Guid.Empty;
            wantedPort = n != null ? n.part.flightID : 0;
        }

        /// <summary>The port asked for on this craft, while it is still there and free; else null.</summary>
        internal static ModuleDockingNode Wanted(Vessel target)
        {
            if (target == null || wantedPort == 0 || target.id != wantedCraft || !target.loaded) return null;
            foreach (ModuleDockingNode n in PortsOf(target)) if (n.part.flightID == wantedPort) return Free(n) ? n : null;
            return null;
        }

        // FORK: R4-426 (r5) -- a port of the target named by the caller (ksp_plan approach target_port, ksp_vessels target port)
        /// <summary>The named docking port of a loaded craft; refused with the craft's ports listed when none matches or it is not free.</summary>
        internal static ModuleDockingNode NamedPort(Vessel target, string selector, bool mustBeFree)
        {
            if (target == null || !target.loaded)
                throw new ApiException("A docking port can be named only on a craft that is loaded: within the game's loading range of the craft you fly (about 2.2 km in orbit). Get closer first (ksp_plan rendezvous, match_velocity), then name the port.");
            List<ModuleDockingNode> ports = PortsOf(target);
            if (ports.Count == 0) throw new ApiException("'" + target.GetDisplayName() + "' has no docking port.");
            ModuleDockingNode n = Pick(ports, selector, "'" + target.GetDisplayName() + "' (it has: " + PortList(ports) + ")");
            if (mustBeFree && !Free(n))
                throw new ApiException(PortName(n) + " of '" + target.GetDisplayName() + "' is not free (" + (string.IsNullOrEmpty(n.state) ? "no state" : n.state) + "). Its ports: " + PortList(ports) + ".");
            return n;
        }

        static string PortList(List<ModuleDockingNode> ports)
        {
            var names = new List<string>();
            foreach (ModuleDockingNode n in ports) names.Add(PortName(n) + (Free(n) ? " free" : " " + (string.IsNullOrEmpty(n.state) ? "not ready" : n.state.ToLowerInvariant())));
            return string.Join("; ", names.ToArray());
        }

        internal static string PortName(ModuleDockingNode n) => n == null ? null : n.part.partInfo.title + " [" + n.part.flightID + "]";

        static object Dock(Args a)
        {
            Vessel v = FlightApi.Active();
            if (!v.IsControllable) throw new ApiException("The vessel is not controllable.");
            Vessel target = ResolveTarget(a, v, true);
            double distance = (target.GetWorldPos3D() - v.GetWorldPos3D()).magnitude;
            if (!target.loaded || distance > 2300)
                throw new ApiException("'" + target.GetDisplayName() + "' is " + Math.Round(distance) + " m away. Rendezvous first: plan transfer and match_velocity until it is within about 2 km (200 m is better) and nearly at rest relative to this vessel.");
            double relative = (v.obt_velocity - target.obt_velocity).magnitude;
            if (relative > 15) throw new ApiException("The relative speed is " + Math.Round(relative, 1) + " m/s. Match velocities first (plan match_velocity, or hold target_retrograde and burn).");

            List<ModuleDockingNode> mine = PortsOf(v), theirs = PortsOf(target);
            // FORK: cs29 -- a Klaw instead of a port: when named, or the only way to hold on
            object grab = KlawApi.Dock(a, v, target, mine, theirs, distance, relative); if (grab != null) return grab;
            if (mine.Count == 0) throw new ApiException("This vessel has no docking port.");
            if (theirs.Count == 0) throw new ApiException("'" + target.GetDisplayName() + "' has no docking port.");
            int thrusters = 0, canFire = 0;
            string empty = null;
            foreach (Part p in v.parts)
            {
                ModuleRCS rcs = p.FindModuleImplementing<ModuleRCS>();
                if (rcs != null && rcs.rcsEnabled)
                {
                    thrusters++;
                    // FORK: R4-172 (r4) -- a thruster that can reach some of each propellant it burns (was: docking with RCS and
                    // no monopropellant ran 25 minutes doing nothing; the out-of-propellant check needs some at the start)
                    string dry = RcsDry(rcs);
                    if (dry == null) canFire++; else if (empty == null) empty = dry;
                }
            }
            if (thrusters == 0) throw new ApiException("This vessel has no RCS thrusters; docking needs them to move sideways.");
            if (canFire == 0)
                throw new ApiException("None of the " + thrusters + " RCS thrusters can fire: they reach no " + empty + " (" + (empty == "MonoPropellant" || empty == "Monopropellant" ? "a monopropellant tank, full and not locked" : "a tank of it") + " is needed). Docking needs them to move sideways.");

            ModuleDockingNode my = Pick(mine, a.Str("my_port"), "this vessel"), their = Pick(theirs, a.Str("target_port"), "the target");
            if (my != null && !Free(my)) throw new ApiException("That port of this vessel is not free (" + my.state + ").");
            if (their != null && !Free(their)) throw new ApiException("That port of the target is not free (" + their.state + ").");
            if (their == null) their = Wanted(target);   // FORK: R4-426 (r5) -- the port asked for with ksp_vessels target port=

            // Whatever was not chosen: the free, matching pair whose target port faces this vessel most squarely.
            double best = double.NegativeInfinity;
            ModuleDockingNode bestMine = null, bestTheirs = null;
            foreach (ModuleDockingNode m in mine)
            {
                if ((my != null && m != my) || !Free(m) || m.part.ShieldedFromAirstream) continue;
                foreach (ModuleDockingNode t in theirs)
                {
                    if ((their != null && t != their) || !Free(t) || !Compatible(m, t)) continue;
                    double facing = Vector3d.Dot(((Vector3d)t.nodeTransform.forward).normalized, ((Vector3d)m.nodeTransform.position - (Vector3d)t.nodeTransform.position).normalized);
                    if (v.GetReferenceTransformPart() == m.part) facing += 0.5;   // prefer the port the player is controlling from
                    if (facing > best) { best = facing; bestMine = m; bestTheirs = t; }
                }
            }
            if (bestMine == null)
                throw new ApiException("No free pair of docking ports of the same size. This vessel: " + Sizes(mine) + ". Target: " + Sizes(theirs) + ".");

            var p2 = new DockProgram { Mine = bestMine, Theirs = bestTheirs, MaxSpeed = OrbitMath.Clamp(a.Num("speed", 2), 0.3, 5), SpeedGiven = a.Has("speed") };
            if (a.Has("roll")) p2.Roll = a.Num("roll");
            p2.Anyway = a.Bool("anyway", false);   // FORK: R4-292 (r4) -- past the monopropellant estimate
            Autopilot.I.Start(p2);
            JObj status = Autopilot.I.Status();
            status.Add("my_port", Describe(bestMine)).Add("target_port", Describe(bestTheirs)).Add("distance_m", Math.Round(distance, 1)).Add("relative_speed", Math.Round(relative, 2));
            return status;
        }

        static string FsmState(ModuleDockingNode n) => (n.fsm != null && n.fsm.Started ? n.fsm.currentStateName : n.state) ?? "";

        // FORK: R4-254 (r4) -- each port's id and state, for the undock's messages
        static string States(List<ModuleDockingNode> ports)
        {
            var parts = new List<string>();
            foreach (ModuleDockingNode n in ports) parts.Add(n.part.partInfo.title + " " + n.part.flightID + " '" + n.state + "'");
            return string.Join(", ", parts.ToArray());
        }

        static string Sizes(List<ModuleDockingNode> ports)
        {
            var parts = new List<string>();
            foreach (ModuleDockingNode n in ports) parts.Add(n.nodeType + " (" + n.state + ")");
            return string.Join(", ", parts.ToArray());
        }

        static IEnumerator Undock(Call c)
        {
            Vessel v = FlightApi.Active();
            var joined = new List<ModuleDockingNode>();
            List<ModuleDockingNode> all = PortsOf(v);
            // FORK: R4-254 (r4) -- a pair an earlier undock left "Disengage" but still joined counts as docked
            foreach (ModuleDockingNode n in all) if (DockProgram.IsDocked(n) || TreePartner(n) != null) joined.Add(n);
            // FORK: cs29 -- a Klaw that holds something lets go
            ModuleGrappleNode klaw = KlawApi.Held(v, c.Args.Str("port"), joined.Count);
            if (klaw != null) { IEnumerator letGo = KlawApi.Release(c, klaw, host); while (letGo.MoveNext()) yield return letGo.Current; yield break; }
            if (joined.Count == 0) throw new ApiException("No docking port of this vessel is docked" + (all.Count > 0 ? " (ports: " + States(all) + ")." : "."));
            // FORK: R4-254 (r4) -- no port named: a docked pair before a port joined in the editor (that one is decoupled)
            ModuleDockingNode port = Pick(joined, c.Args.Str("port"), "this vessel") ?? joined.Find(n => (n.state == null || !n.state.Contains("PreAttached")) && TreePartner(n) != null) ?? joined[0];
            string was = port.state ?? "";
            int before = v.parts.Count;
            Autopilot.I.Release("undocking", true);
            host.Note("undocking " + port.part.partInfo.title);
            // FORK: R4-254 (r4) -- a pair joined by the part tree is undocked from its child port, the one place the tree splits,
            // after a port of the pair that is in no docked state (left "Disengage" by an earlier try) is set back (was: the port
            // listed first, here the parent, or KSP's same-vessel undock: both ports went "Disengage", the craft stayed whole, and
            // the reply said "undocked"). The same-vessel undock is kept for an extra joint that closes a loop: it releases that
            // joint only.
            ModuleDockingNode partner = was.Contains("PreAttached") ? null : TreePartner(port), cut = port, other = partner;
            string how, restored = null;
            bool loopJoint = false;
            if (was.Contains("PreAttached")) { how = "decoupled (the port was joined in the editor)"; port.Decouple(); }
            else if (partner != null)
            {
                cut = port.part.parent == partner.part ? port : partner;
                other = cut == port ? partner : port;
                // Only a port in no docked state is set back (the child as the docker, as KSP leaves a fresh dock); a docked
                // state of either kind is left as it is: KSP splits from the child's side in each.
                string cutState = FsmState(cut), otherState = FsmState(other);
                bool cutDocked = cutState.StartsWith("Docked"), otherDocked = otherState.StartsWith("Docked");
                if (!cutDocked || !otherDocked || cut.otherNode != other || other.otherNode != cut)
                {
                    cut.otherNode = other; other.otherNode = cut;
                    cut.dockedPartUId = other.part.flightID; other.dockedPartUId = cut.part.flightID;
                    if (!cutDocked && cut.fsm != null) cut.fsm.StartFSM(otherState == "Docked (docker)" ? "Docked (dockee)" : "Docked (docker)");
                    if (!otherDocked && other.fsm != null) other.fsm.StartFSM(FsmState(cut) == "Docked (docker)" ? "Docked (dockee)" : "Docked (docker)");
                    restored = "'" + cutState + "' / '" + otherState + "' -> '" + FsmState(cut) + "' / '" + FsmState(other) + "'";
                }
                how = "undocked at " + cut.part.partInfo.title + " (" + cut.part.flightID + "), the child side of the pair";
                cut.Undock();
            }
            else if (port.sameVesselDockJoint != null) { loopJoint = true; how = "released an extra joint (KSP's same-vessel undock); the craft stays one where it is joined elsewhere"; port.UndockSameVessel(); }
            else { how = "undocked"; port.Undock(); }
            yield return new WaitSec(1.5f);
            Vessel active = FlightGlobals.ActiveVessel;
            // FORK: R4-254 (r4) -- say so when nothing came apart
            bool apart = active.parts.Count < before || (partner != null && cut.part != null && other.part != null && cut.part.vessel != other.part.vessel);
            if (!apart && !loopJoint)
                throw new ApiException("The undock did not split the craft: still " + active.parts.Count + " parts. Tried: " + how + (restored != null ? " (ports " + restored + ")" : "") +
                    ". Ports now: " + States(PortsOf(active)) + ". Run undock once more (a pair left joined is set back and released from its child port); if it still holds, quickload a save from before the dock.");
            var o = new JObj().Add("undocked", cut.part.partInfo.title).Add("how", how).Add("now_flying", active.GetDisplayName()).Add("parts", active.parts.Count).Add("parts_before", before);
            if (restored != null) o.Add("ports_set_back", restored);
            var near = new List<object>();
            foreach (Vessel ov in FlightGlobals.Vessels)
            {
                if (ov == null || ov == active || !ov.loaded) continue;
                double d = (ov.GetWorldPos3D() - active.GetWorldPos3D()).magnitude;
                if (d < 500) near.Add(new JObj().Add("name", ov.GetDisplayName()).Add("id", ov.persistentId).Add("distance_m", Math.Round(d, 1)).Add("parts", ov.parts.Count));
            }
            o.Add("nearby", near);
            c.Result = o;
        }
    }
}
