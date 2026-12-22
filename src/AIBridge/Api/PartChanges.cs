//=====================================================================================\
// Project: KSP AI Bridge (fork)
//    Repo: ksp-ai-bridge
//    File: src/AIBridge/Api/PartChanges.cs
// Version: 1.1.0
// Changed: 2026-12-10 04:26:53 PM PST
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// Notes:
//   R4-148 (r4): what a staging fired by hand did. ksp_control stage=true answered
//   "activated stage N" and nothing more, so in a test a craft whose fairing had been
//   jettisoned read as one whose fairing never came off: its base part was still listed,
//   by then as stage 0. StageReport takes the craft before the stage is fired (its parts,
//   each part's mass with its resources, and the state of the modules a staging acts on),
//   waits until the staging has taken effect (5 physics frames, which covers a decoupler's
//   new craft made a frame later and each part's mass brought up to date in its own physics
//   frame, and 3 drawn frames; at most 3 s of real time, for a paused game), and says:
//     parts, mass  before and after (the mass with resources);
//     separated    parts now on another craft, by craft (count, mass, titles);
//     destroyed    parts gone;
//     deployed     changes on parts still on the craft: a fairing jettisoned (a stock
//                  procedural fairing throws off its panels, which are not parts, and keeps
//                  its base part), an engine's shroud jettisoned, a parachute armed, a part
//                  extended, a decoupler that fired with nothing coming off;
//     ignited      engines lit by it (one on a part that came off marked so);
//     warning      "stage S fired but nothing separated, deployed or ignited", with what the
//                  stage held and why a part of it may have done nothing (a fairing's panels
//                  already gone, an engine already lit, staging switched off on it); or that
//                  the game did not fire the stage at all.
//   The stage is the one the game fires: StageManager.ActivateNextStage fires its own
//   current stage less one (and every part whose inverseStage is that), which the vessel's
//   currentStage follows. After a staging the game moves the fired stage's icons into the
//   group of its highest stage (StageGroup.MoveAllIconsInto) and sorts the stack again,
//   which writes each icon's part a new inverseStage (StageIcon.SetInverseSequenceIndex): a
//   part's stage number after it has fired says nothing about whether it fired.
//   PartChanges.Look reads a module's state as a short word (the fairing: whether its public
//   Panels list, which JettisonPanels empties, holds any; the engine: EngineIgnited and
//   flameout; the decoupler: isDecoupled; the shroud: ModuleJettison.isJettisoned; the
//   parachute: deploymentState; a deployable part: deployState), and Said puts a change of
//   it in words. Used by FlightApi's control command (stage=true, also a flight plan's
//   control step) and PartApi's part listing (a fairing's state).
//   R4-149 (r4): Look(m, more: true) reads more modules, for PartApi's check of a part's
//   button (ksp_part_action do): a light (isOn), an animation (aniState and animTime), a
//   converter or drill (IsActivated), a generator (generatorIsActive), RCS (rcsEnabled), a
//   reaction wheel (wheelState), a command part (hibernation), an experiment (Deployed and
//   its data), a docking port and a wheel's deployment (their state machines' state). A
//   staging still reads only the modules it acts on.
//-------------------------------------------------------------------------------------/
using System;
using System.Collections;
using System.Collections.Generic;
using KSP.UI.Screens;
using UnityEngine;

namespace AIBridge.Api
{
    /// <summary>FORK: R4-148 (r4) -- the state of the part modules a staging acts on, as short words, and a change of it in words.</summary>
    public static class PartChanges
    {
        /// <summary>The fairing's state with its panels thrown off: the base part stays on the craft.</summary>
        public const string NoPanels = "no panels";

        /// <summary>The module's state as a short word; null for a module whose state is not read here.</summary>
        public static string Look(PartModule m)
        {
            switch (m)
            {
                // (a stock procedural fairing throws off its panels, which are not parts, and keeps its base part: its list of panels empties)
                case ModuleProceduralFairing f: return f.Panels != null && f.Panels.Count > 0 ? "panels on" : NoPanels;
                case ModuleEngines e: return !e.EngineIgnited ? "off" : e.flameout ? "flamed out" : "running";
                case ModuleDecouplerBase d: return d.isDecoupled ? "fired" : "set";
                case ModuleJettison j: return j.isJettisoned ? "jettisoned" : "on";
                case ModuleParachute c: return c.deploymentState.ToString().ToLowerInvariant();
                case ModuleDeployablePart d: return d.deployState.ToString().ToLowerInvariant();
                default: return null;
            }
        }

        /// <summary>FORK: R4-149 (r4) -- with more: also the modules a part's button works (ksp_part_action), beyond those a staging
        /// acts on; null for a module whose state is not read here.</summary>
        public static string Look(PartModule m, bool more)
        {
            string look = Look(m);
            if (look != null || !more) return look;
            switch (m)
            {
                case ModuleLight l: return l.isOn ? "on" : "off";
                case ModuleAnimateGeneric g: return g.aniState.ToString().ToLowerInvariant() + " at " + Math.Round(g.animTime, 2);
                case BaseConverter b: return b.IsActivated ? "on" : "off";
                case ModuleGenerator g: return g.generatorIsActive ? "on" : "off";
                case ModuleRCS r: return r.rcsEnabled ? "on" : "off";
                case ModuleReactionWheel w: return w.wheelState.ToString().ToLowerInvariant();
                case ModuleCommand c: return c.hibernation ? "hibernating" : "awake";
                case ModuleScienceExperiment x: return (x.Deployed ? "used" : "ready") + ", " + x.GetScienceCount() + " data";
                case ModuleDockingNode d: return d.fsm != null && d.fsm.Started ? d.fsm.currentStateName : null;
                case ModuleWheels.ModuleWheelDeployment w: return w.fsm != null && w.fsm.Started ? w.fsm.currentStateName : null;
                default: return null;
            }
        }

        /// <summary>A change of Look in words: "fairing jettisoned", "engine ignited", "parachute stowed -> active".</summary>
        public static string Said(PartModule m, string was, string now)
        {
            switch (m)
            {
                case ModuleProceduralFairing _: return now == NoPanels ? "fairing jettisoned (its base part stays)" : "fairing " + was + " -> " + now;
                case ModuleEngines _:
                    if (was == "off") return now == "flamed out" ? "engine ignited and flamed out at once (no propellant reaches it?)" : "engine ignited";
                    return now == "off" ? "engine shut down" : "engine " + was + " -> " + now;
                case ModuleDecouplerBase _: return now == "fired" ? "decoupler fired" : "decoupler " + was + " -> " + now;
                case ModuleJettison _: return now == "jettisoned" ? "shroud jettisoned" : "shroud " + was + " -> " + now;
                case ModuleParachute _: return "parachute " + was + " -> " + now;
                default: return was + " -> " + now;
            }
        }

        /// <summary>Titles with repeats counted, in the order first seen: "FL-T400 Fuel Tank x4", "TD-12 Decoupler".</summary>
        public static List<object> Titles(List<string> titles, int max = 10)
        {
            var order = new List<string>();
            var count = new Dictionary<string, int>();
            foreach (string t in titles)
            {
                if (count.ContainsKey(t)) count[t]++;
                else { count[t] = 1; order.Add(t); }
            }
            var list = new List<object>();
            for (int n = 0; n < order.Count && n < max; n++) list.Add(count[order[n]] > 1 ? order[n] + " x" + count[order[n]] : order[n]);
            if (order.Count > max) list.Add("and " + (order.Count - max) + " more kinds");
            return list;
        }
    }

    /// <summary>FORK: R4-148 (r4) -- what a staging fired by hand did, from the craft before it and after it.</summary>
    public sealed class StageReport
    {
        /// <summary>Physics frames waited after the staging: a decoupler's new craft is made a frame later, and each part's mass is
        /// brought up to date in its own physics frame.</summary>
        public const int PhysicsFrames = 5;
        /// <summary>Drawn frames waited as well.</summary>
        public const int DrawnFrames = 3;
        /// <summary>The longest wait, in real seconds: a paused game runs no physics.</summary>
        public const float LongestWaitS = 3f;

        sealed class Was
        {
            public Part Part;
            public string Title;
            public double Mass;
            public bool InStage;
            public readonly List<PartModule> Modules = new List<PartModule>();
            public readonly List<string> Looks = new List<string>();
        }

        /// <summary>The stage fired: the game's current stage less one.</summary>
        public readonly int Stage;
        readonly Vessel craft;
        readonly List<Was> parts = new List<Was>();
        readonly double massBefore, dryBefore;
        readonly float startReal, startFixed;
        readonly int startFrame;
        bool waitedOut;

        /// <summary>The craft as it is before its next stage is fired: build this, fire the stage, Settle, then Result.</summary>
        public StageReport(Vessel v)
        {
            craft = v;
            Stage = Math.Max(0, StageManager.CurrentStage - 1);
            foreach (Part p in v.parts)
            {
                var w = new Was { Part = p, Title = p.partInfo.title, Mass = p.mass + p.GetResourceMass(), InStage = p.inverseStage == Stage };
                foreach (PartModule m in p.Modules)
                {
                    string look = PartChanges.Look(m);
                    if (look == null) continue;
                    w.Modules.Add(m);
                    w.Looks.Add(look);
                }
                parts.Add(w);
                massBefore += w.Mass;
                dryBefore += p.mass;
            }
            startReal = Time.realtimeSinceStartup;
            startFixed = Time.fixedTime;
            startFrame = Time.frameCount;
        }

        /// <summary>Waits until the staging has taken effect: PhysicsFrames physics frames and DrawnFrames drawn frames, or LongestWaitS of real time.</summary>
        public IEnumerator Settle()
        {
            while (true)
            {
                bool physics = Time.fixedTime - startFixed >= PhysicsFrames * Time.fixedDeltaTime * 0.999f;
                if (physics && Time.frameCount - startFrame >= DrawnFrames) yield break;
                if (Time.realtimeSinceStartup - startReal >= LongestWaitS) { waitedOut = true; yield break; }
                yield return null;
            }
        }

        /// <summary>What the staging did, for the reply; summary in one line, and warning when nothing changed (null otherwise).</summary>
        public JObj Result(out string summary, out string warning)
        {
            warning = null;
            Vessel now = craft != null ? craft : FlightGlobals.ActiveVessel;
            var away = new List<Vessel>();
            var awayParts = new Dictionary<Vessel, List<Was>>();
            var destroyed = new List<string>();
            var deployed = new List<string>();
            var ignited = new List<string>();
            var decouplers = new List<string>();
            int separated = 0;
            foreach (Was w in parts)
            {
                Part p = w.Part;
                if (p == null || p.State == PartStates.DEAD || p.vessel == null) { destroyed.Add(w.Title); continue; }
                bool off = p.vessel != now;
                if (off)
                {
                    if (!awayParts.TryGetValue(p.vessel, out List<Was> list)) { awayParts[p.vessel] = list = new List<Was>(); away.Add(p.vessel); }
                    list.Add(w);
                    separated++;
                }
                for (int i = 0; i < w.Modules.Count; i++)
                {
                    PartModule m = w.Modules[i];
                    if (m == null) continue;
                    string look = PartChanges.Look(m), was = w.Looks[i];
                    if (look == null || look == was) continue;
                    // (an engine: only its lighting is the staging's; a running engine flaming out meanwhile is not)
                    if (m is ModuleEngines) { if (was == "off") ignited.Add(w.Title + (off ? " (on a part that came off)" : "")); continue; }
                    // (the rest of what changed on a part that came off is its going: its decoupler firing, mostly)
                    if (off) continue;
                    if (m is ModuleDecouplerBase && look == "fired") { decouplers.Add(w.Title); continue; }
                    deployed.Add(w.Title + ": " + PartChanges.Said(m, was, look));
                }
            }
            // (a decoupler that fired and stayed: what came off says it, unless nothing did)
            if (separated == 0) foreach (string d in decouplers) deployed.Add(d + ": decoupler fired, but nothing came off (nothing on its far side?)");

            int partsAfter = 0;
            double massAfter = 0, dryAfter = 0;
            if (now != null)
                foreach (Part p in now.parts) { partsAfter++; massAfter += p.mass + p.GetResourceMass(); dryAfter += p.mass; }
            bool fired = StageManager.Instance == null || StageManager.CurrentStage <= Stage;
            bool nothing = separated == 0 && destroyed.Count == 0 && deployed.Count == 0 && ignited.Count == 0 && decouplers.Count == 0 && partsAfter == parts.Count;
            // (dry mass changed with nothing else seen: say so rather than "nothing")
            if (nothing && Math.Abs(dryAfter - dryBefore) >= 0.001) { deployed.Add("the craft's dry mass changed by " + Math.Round(dryAfter - dryBefore, 3) + " t"); nothing = false; }

            var o = new JObj().Add("stage", Stage);
            o.Add("parts_before", parts.Count).Add("parts_after", partsAfter);
            o.Add("mass_before_t", Math.Round(massBefore, 3)).Add("mass_after_t", Math.Round(massAfter, 3));
            var said = new List<string>();
            if (separated > 0)
            {
                var list = new List<object>();
                var all = new List<string>();
                foreach (Vessel v in away)
                {
                    double mass = 0;
                    var titles = new List<string>();
                    foreach (Was w in awayParts[v]) { mass += w.Mass; titles.Add(w.Title); all.Add(w.Title); }
                    list.Add(new JObj().Add("craft", v.GetDisplayName()).Add("parts", awayParts[v].Count).Add("mass_t", Math.Round(mass, 3)).Add("titles", PartChanges.Titles(titles)));
                }
                o.Add("separated", list);
                said.Add(separated + " part" + (separated == 1 ? "" : "s") + " came off (" + string.Join(", ", PartChanges.Titles(all, 4)) + ")");
            }
            if (destroyed.Count > 0)
            {
                o.Add("destroyed", PartChanges.Titles(destroyed));
                said.Add(destroyed.Count + " part" + (destroyed.Count == 1 ? "" : "s") + " destroyed");
            }
            if (deployed.Count > 0)
            {
                var list = new List<object>(deployed);
                o.Add("deployed", list);
                said.AddRange(deployed);
            }
            if (ignited.Count > 0)
            {
                o.Add("ignited", PartChanges.Titles(ignited));
                said.Add("ignited: " + string.Join(", ", PartChanges.Titles(ignited, 4)));
            }
            if (!fired) warning = "the game did not fire stage " + Stage + " (its staging was locked or refused): nothing changed";
            else if (nothing) warning = "stage " + Stage + " fired but nothing separated, deployed or ignited: " + WhyNothing();
            if (warning != null) o.Add("warning", warning);
            if (waitedOut)
                o.Add("note", "the game ran fewer than " + PhysicsFrames + " physics frames in the " + LongestWaitS + " s waited (paused?): what the staging does may show only once it runs on");
            Vessel flown = FlightGlobals.ActiveVessel;
            if (flown != null && now != null && flown != now) o.Add("now_flying", flown.GetDisplayName());

            string sizes = "parts " + parts.Count + " -> " + partsAfter + ", " + Math.Round(massBefore, 2) + " -> " + Math.Round(massAfter, 2) + " t";
            summary = warning != null ? "WARNING: " + warning + " (" + sizes + ")" : string.Join("; ", said.ToArray()) + " (" + sizes + ")";
            return o;
        }

        /// <summary>For the warning: what the fired stage held, and why a part of it may have done nothing.</summary>
        string WhyNothing()
        {
            var held = new List<string>();
            var why = new List<string>();
            foreach (Was w in parts)
            {
                if (!w.InStage) continue;
                held.Add(w.Title);
                for (int i = 0; i < w.Modules.Count; i++)
                {
                    PartModule m = w.Modules[i];
                    string was = w.Looks[i];
                    if (m == null) continue;
                    bool staged = m is ModuleProceduralFairing || m is ModuleEngines || m is ModuleDecouplerBase || m is ModuleParachute;
                    if (staged && !m.stagingEnabled) why.Add(w.Title + ": staging is switched off on its " + m.moduleName);
                    else if (m is ModuleProceduralFairing && was == PartChanges.NoPanels) why.Add(w.Title + ": its panels were already gone (thrown off before, or never made)");
                    else if (m is ModuleEngines && was != "off") why.Add(w.Title + ": the engine was already lit");
                    else if (m is ModuleDecouplerBase && was == "fired") why.Add(w.Title + ": the decoupler had already fired");
                    else if (m is ModuleJettison && was == "jettisoned") why.Add(w.Title + ": its shroud was already off");
                    else if (m is ModuleParachute && was != "stowed") why.Add(w.Title + ": the parachute was already " + was);
                }
            }
            if (held.Count == 0) return "no part of the craft was in stage " + Stage + " (an empty stage)";
            return "the stage held " + string.Join(", ", PartChanges.Titles(held, 6)) + (why.Count > 0 ? "; " + string.Join("; ", why.ToArray()) : "");
        }
    }
}
//=====================================================================================\
// Change Log (oldest first; add new entries at the end)
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-10 - 1.0.0: First version, R4-148 (r4): StageReport, what a staging fired by hand
//                     did (parts and mass before and after, what separated, was destroyed,
//                     deployed or ignited, and a warning when nothing changed), and
//                     PartChanges, the state of the modules a staging acts on.
// 2026-12-10 - 1.1.0: R4-149 (r4): Look(m, more), the state of more modules, for the check
//                     of ksp_part_action's press.
//-------------------------------------------------------------------------------------/
