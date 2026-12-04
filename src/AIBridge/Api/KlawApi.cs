//=====================================================================================\
// Project: KSP AI Bridge (fork)
//    Repo: ksp-ai-bridge
//    File: src/AIBridge/Api/KlawApi.cs
// Version: 1.0.0
// Changed: 2026-12-03 07:05:48 PM PST
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// Notes:
//   cs29 (CustomCodeDoc/change-sets/cs29-klaw.md; Chris, form Mac-1203-76a8, "A"). The Klaw
//   in upstream's docking commands (DockApi.cs, three marked lines call in here):
//     List     ports: this vessel's Klaws, with their state (Disabled until armed, Ready,
//              Grappled) and what each holds.
//     Dock     dock: a Klaw is used when my_port names one, or when this vessel has a Klaw
//              and no free docking port can be used (no port here, none on the target, or
//              no free pair of the same size). target_part says which of the target's parts
//              to grab (a part's title, name or id); without it, whichever part the Klaw's
//              ray meets first. Starts GrappleProgram (Pilot/GrappleProgram.cs).
//     Held     undock: a Klaw that holds something, when port names it or when no docking
//              port of this vessel is docked.
//     Release  undock: ModuleGrappleNode.Release (Part.Undock, which LunaMultiplayer
//              patches, so the other players see it too).
//   A Klaw's names in the game: "Advanced Grabbing Unit" (GrapplingDevice) and "Advanced
//   Grabbing Unit Jr." (smallClaw); "klaw" and "claw" are taken for either.
//-------------------------------------------------------------------------------------/
using System;
using System.Collections;
using System.Collections.Generic;
using AIBridge.Pilot;

namespace AIBridge.Api
{
    /// <summary>The Klaw (ModuleGrappleNode) in the docking commands: grab a craft with no docking port, and let go.</summary>
    public static class KlawApi
    {
        public static List<ModuleGrappleNode> KlawsOf(Vessel v)
        {
            var list = new List<ModuleGrappleNode>();
            if (v == null) return list;
            foreach (Part p in v.parts)
                foreach (PartModule m in p.Modules)
                    if (m is ModuleGrappleNode k) list.Add(k);
            return list;
        }

        static string Title(Part p) => p.partInfo != null ? p.partInfo.title : p.name;

        static JObj Describe(ModuleGrappleNode k)
        {
            var o = new JObj().Add("id", k.part.flightID).Add("part", Title(k.part)).Add("kind", "klaw").Add("state", k.state);
            ModuleAnimateGeneric arm = GrappleProgram.Arming(k);
            if (arm != null && !GrappleProgram.Grabbed(k)) o.Add("armed", arm.Progress >= 1f);
            if (GrappleProgram.Grabbed(k)) o.Add("pivot", k.IsLoose() ? "free" : "locked");
            if (k.part.ShieldedFromAirstream) o.Add("note", "inside a closed bay or fairing");
            return o;
        }

        /// <summary>For ports: this vessel's Klaws, or null when it has none.</summary>
        public static List<object> List(Vessel v)
        {
            List<ModuleGrappleNode> klaws = KlawsOf(v);
            if (klaws.Count == 0) return null;
            var list = new List<object>();
            foreach (ModuleGrappleNode k in klaws) list.Add(Describe(k));
            return list;
        }

        static bool Names(string selector, Part p)
        {
            if (string.IsNullOrEmpty(selector)) return false;
            string s = selector.Trim();
            if (p.flightID.ToString() == s) return true;
            if (Title(p).IndexOf(s, StringComparison.OrdinalIgnoreCase) >= 0 || p.partInfo != null && p.partInfo.name.IndexOf(s, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return s.IndexOf("klaw", StringComparison.OrdinalIgnoreCase) >= 0 || s.IndexOf("claw", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        static ModuleGrappleNode Pick(List<ModuleGrappleNode> klaws, string selector)
        {
            foreach (ModuleGrappleNode k in klaws) if (Names(selector, k.part)) return k;
            return null;
        }

        static bool Free(ModuleDockingNode n) => n.state != null && n.state.StartsWith("Ready", StringComparison.OrdinalIgnoreCase) && n.otherNode == null;

        static bool PortPairPossible(List<ModuleDockingNode> mine, List<ModuleDockingNode> theirs)
        {
            foreach (ModuleDockingNode m in mine)
            {
                if (!Free(m) || m.part.ShieldedFromAirstream) continue;
                foreach (ModuleDockingNode t in theirs)
                {
                    if (!Free(t)) continue;
                    if (m.nodeTypes != null && t.nodeTypes != null && m.nodeTypes.Count > 0 && t.nodeTypes.Count > 0 ? m.nodeTypes.Overlaps(t.nodeTypes) : m.nodeType == t.nodeType) return true;
                }
            }
            return false;
        }

        /// <summary>
        /// For dock, after its distance and speed checks: the grab with a Klaw when one is asked for or is the only way
        /// to hold on; null to go on with the docking ports.
        /// </summary>
        public static object Dock(Args a, Vessel v, Vessel target, List<ModuleDockingNode> mine, List<ModuleDockingNode> theirs, double distance, double relative)
        {
            List<ModuleGrappleNode> klaws = KlawsOf(v);
            string myPort = a.Str("my_port");
            ModuleGrappleNode klaw = Pick(klaws, myPort);
            bool asked = klaw != null;
            if (!asked)
            {
                if (klaws.Count == 0) return null;
                if (!string.IsNullOrEmpty(myPort)) return null;                 // a docking port was named
                if (PortPairPossible(mine, theirs) && !a.Has("target_part")) return null;
                foreach (ModuleGrappleNode k in klaws) if (!GrappleProgram.Grabbed(k) && !k.part.ShieldedFromAirstream) { klaw = k; break; }
                if (klaw == null) throw new ApiException("This vessel's Klaw is already holding something, or is inside a closed bay. Let go first: undock with port \"klaw\".");
            }
            if (GrappleProgram.Grabbed(klaw)) throw new ApiException("That Klaw is already holding something. Let go first: undock with port \"klaw\".");
            if (klaw.part.ShieldedFromAirstream) throw new ApiException("That Klaw is inside a closed bay or fairing.");
            if (!target.loaded) throw new ApiException("'" + target.GetDisplayName() + "' is not loaded yet: get within about 2 km.");
            int thrusters = 0;
            foreach (Part p in v.parts)
            {
                ModuleRCS rcs = p.FindModuleImplementing<ModuleRCS>();
                if (rcs != null && rcs.rcsEnabled) thrusters++;
            }
            if (thrusters == 0) throw new ApiException("This vessel has no RCS thrusters; grabbing with the Klaw needs them to move sideways.");
            Part targetPart = null;
            string wanted = a.Str("target_part");
            if (!string.IsNullOrEmpty(wanted))
            {
                foreach (Part p in target.parts)
                    if (p.flightID.ToString() == wanted.Trim() || Title(p).IndexOf(wanted, StringComparison.OrdinalIgnoreCase) >= 0 || p.partInfo != null && p.partInfo.name.IndexOf(wanted, StringComparison.OrdinalIgnoreCase) >= 0) { targetPart = p; break; }
                if (targetPart == null) throw new ApiException("No part matching '" + wanted + "' on '" + target.GetDisplayName() + "'. ksp_vessel_parts on the target, or leave target_part out to grab the part the Klaw meets first.");
            }
            var prog = new GrappleProgram { Klaw = klaw, Target = target, TargetPart = targetPart, MaxSpeed = OrbitMath.Clamp(a.Num("speed", 1), 0.2, 1.0) };
            Autopilot.I.Start(prog);
            JObj status = Autopilot.I.Status();
            status.Add("klaw", Describe(klaw)).Add("target", target.GetDisplayName()).Add("distance_m", Math.Round(distance, 1)).Add("relative_speed", Math.Round(relative, 2));
            if (targetPart != null) status.Add("target_part", Title(targetPart));
            status.Add("note", "a Klaw grabs any part it touches; it is armed first. The two craft become one when it takes hold.");
            return status;
        }

        /// <summary>For undock: the Klaw to let go, or null to go on with the docking ports.</summary>
        public static ModuleGrappleNode Held(Vessel v, string port, int dockedPorts)
        {
            var held = new List<ModuleGrappleNode>();
            foreach (ModuleGrappleNode k in KlawsOf(v)) if (GrappleProgram.Grabbed(k)) held.Add(k);
            if (held.Count == 0) return null;
            ModuleGrappleNode named = Pick(held, port);
            if (named != null) return named;
            return string.IsNullOrEmpty(port) && dockedPorts == 0 ? held[0] : null;
        }

        /// <summary>For undock: let go with the Klaw (Release; the same-vessel kind where it holds its own craft).</summary>
        public static IEnumerator Release(Call c, ModuleGrappleNode klaw, BridgeHost host)
        {
            Vessel v = FlightApi.Active();
            int before = v.parts.Count;
            string held = klaw.state;
            Autopilot.I.Release("letting go with the Klaw", true);
            if (host != null) host.Note("letting go with " + Title(klaw.part));
            bool own = held.IndexOf("same vessel", StringComparison.OrdinalIgnoreCase) >= 0;
            Multiplayer.PartButton(klaw, own ? "ReleaseSameVessel" : "Release");   // as a click is relayed under LunaMultiplayer
            if (own) klaw.ReleaseSameVessel();
            else klaw.Release();
            yield return new WaitSec(1.5f);
            Vessel active = FlightGlobals.ActiveVessel;
            var o = new JObj().Add("undocked", Title(klaw.part)).Add("kind", "klaw").Add("now_flying", active.GetDisplayName()).Add("parts", active.parts.Count).Add("parts_before", before)
                .Add("klaw_state", klaw.state);
            var near = new List<object>();
            foreach (Vessel other in FlightGlobals.Vessels)
            {
                if (other == null || other == active || !other.loaded) continue;
                double d = (other.GetWorldPos3D() - active.GetWorldPos3D()).magnitude;
                if (d < 500) near.Add(new JObj().Add("name", other.GetDisplayName()).Add("id", other.persistentId).Add("distance_m", Math.Round(d, 1)).Add("parts", other.parts.Count));
            }
            o.Add("nearby", near);
            o.Add("note", "the Klaw is still armed; it grabs again whatever it touches (ksp_part_action \"Disarm\" to stop that)");
            c.Result = o;
        }
    }
}

// 2026-12-03 - 1.0.0: First version, change set cs29 (Chris, form Mac-1203-76a8, "A").
