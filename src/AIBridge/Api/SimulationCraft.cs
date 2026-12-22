//=====================================================================================\
// Project: KSP AI Bridge (fork)
//    Repo: ksp-ai-bridge
//    File: src/AIBridge/Api/SimulationCraft.cs
// Version: 1.0.2
// Changed: 2026-12-10 10:21:46 PM PST
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// Notes:
//   cs67 Release 2 (r4): Simulation mode (SimulationApi, a partial class): a craft made as a
//   test wants it, and read back in one call.
//     stages      drop_stages_to=n: the craft as it is once stage n has fired, with nothing
//                 fired: the parts the decouplers and launch clamps of stages n and above
//                 would drop are taken off (Part.Die, the farthest parts first, so nothing
//                 is pushed and no new craft is made; the flight log says nothing of them,
//                 FlightLog.Removing), the decouplers left on the craft marked fired, the
//                 craft's stage set to n (Vessel.currentStage, StageManager.ResumeFlight), so
//                 the next stage to fire is n-1. Refused when kerbals sit in parts it would
//                 drop. activate_engines=true lights the engines of the stages that have
//                 fired (ModuleEngines.Activate) at throttle 0. Also an option of place.
//     resources   a resource (or all) on the craft, one part or one stage's parts set to
//                 units, a percentage, full or empty, or preset as_flown (back to what they
//                 held before Simulation first changed them); tanks the player locked are
//                 left as they are unless include_locked. The reply gives the mass and each
//                 stage's delta-v (the game's own figures, worked out again).
//     state       one read-back of the set-up: the time, where the craft is and how fast,
//                 its orbit, mass, stages with their resources and delta-v, engines (lit,
//                 thrust limiter), the cheats in force.
//   A stage's parts, here: the parts the craft drops when stage k fires belong to stage k+1
//   (whose burn they serve); the parts it never drops to its lowest stage with an engine.
//   FORK: cs67 (r4)
//-------------------------------------------------------------------------------------/
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using AIBridge.Pilot;
using KSP.UI.Screens;
using UnityEngine;

namespace AIBridge.Api
{
    public static partial class SimulationApi
    {
        // ------------------------------------------------------------------ stages

        static IEnumerator StagesCmd(Call c)
        {
            Args a = c.Args;
            RequireOn("Changing the craft's stages");
            Vessel v = FlightApi.Active();
            if (a.Has("vessel") && NavApi.FindVessel(a.Str("vessel")) != v) throw new ApiException("action=stages is for the craft you fly: switch to it first (ksp_vessels switch).");
            bool drop = a.Has("drop_stages_to"), light = a.Bool("activate_engines");
            if (drop || light)
            {
                RequireIdle();
                if (FlightDriver.Pause) throw new ApiException(Paused);
            }
            var o = new JObj();
            if (drop)
            {
                // FORK: cs67 (r4) R2 review -- a settle watch still running would count the dropped parts as destroyed: it ends first, and says so
                if (Autopilot.I.Program is SettleWatch)
                {
                    Autopilot.I.AbortProgram("stopped for drop_stages_to");
                    o.Add("settle_report", "stopped: the settle watch from the last placement ended before the stages were dropped (it would count them as destroyed)");
                }
                var report = new JObj();
                yield return DropStages(v, a.Int("drop_stages_to", -1), report);
                v = FlightApi.Active();
                o.Add("dropped", report);
            }
            if (light) o.Add("engines_lit", ActivateEngines(v));
            else if (drop) { string unlit = UnlitFiredEngines(v); if (unlit != null) o.Add("engines_not_lit", unlit); }   // FORK: R4-176 (r4)
            o.Add("stage_now", v.currentStage).Add("next_stage", NextStage(v)).Add("staging", Staging(v)).Add("engines", EngineList(v));
            if (!drop && !light)
                o.Add("note", "Nothing changed. drop_stages_to=<n> makes the craft as it is once stage n has fired (the parts its decouplers and launch clamps drop taken off, nothing fired); activate_engines=true lights the engines of the stages that have fired, at throttle 0.");
            c.Result = o.Add("last_event_id", Autopilot.I.Log.LastId);
        }

        static object NextStage(Vessel v) => v.currentStage > 0 ? (object)(v.currentStage - 1) : "none: every stage has fired";

        /// <summary>
        /// Per part, the stage whose firing takes it off the craft (-1: none does): the highest stage among the separations on its
        /// way to the root part, since the first of them to fire cuts it off. A separation: a decoupler not fired yet, with staging
        /// on, between it and the part on its explosive node (the game's explosiveNodeID; "srf" is the part it sits on), or any part
        /// it touches for an omni decoupler; or a launch clamp, which leaves with what hangs on it.
        /// </summary>
        internal static Dictionary<Part, int> DropStageOf(List<Part> parts, Part root)
        {
            var drop = new Dictionary<Part, int>();
            foreach (Part p in parts)
            {
                int stage = -1;
                for (Part q = p; q != null && q != root && q.parent != null; q = q.parent)
                    if (Separates(q, q.parent, out int s)) stage = Math.Max(stage, s);
                drop[p] = stage;
            }
            return drop;
        }

        static bool Separates(Part child, Part parent, out int stage)
        {
            stage = -1;
            bool cut = false;
            foreach (Part d in new[] { child, parent })
            {
                Part other = d == child ? parent : child;
                foreach (PartModule m in d.Modules)
                {
                    if (m is ModuleDecouplerBase dec)
                    {
                        if (dec.isDecoupled || !dec.StagingEnabled()) continue;
                        AttachNode node = dec.explosiveNodeID == "srf" ? d.srfAttachNode : d.FindAttachNode(dec.explosiveNodeID);
                        if (dec.isOmniDecoupler || (node != null && node.attachedPart == other)) { stage = Math.Max(stage, d.inverseStage); cut = true; }
                    }
                    else if (m is LaunchClamp && d == child) { stage = Math.Max(stage, d.inverseStage); cut = true; }
                }
            }
            return cut;
        }

        /// <summary>
        /// The craft flown as it is once stage 'down' has fired, nothing fired: the parts dropped by stages down and above taken off,
        /// farthest first (so none is pushed off as a new craft), the decouplers left marked fired, the stage set. report: what it did.
        /// </summary>
        static void CheckDropTo(Vessel v, int down)
        {
            if (down < 0) throw new ApiException("drop_stages_to is a stage number, 0 or more (KSP counts stages down: the highest fires first; ksp_sim action=stages lists them).");
            if (down > v.currentStage) throw new ApiException("Stage " + down + " has fired already: the craft is at stage " + v.currentStage + " (stages count down). Give a stage below that.");
        }

        /// <summary>FORK: cs67 (r4) R2 review -- how far the craft will reach once drop_stages_to=down has taken its parts off (nothing changed).</summary>
        static double ReachAfterDrop(Vessel v, int down)
        {
            CheckDropTo(v, down);
            if (v.parts == null || v.parts.Count == 0) return Reach(v);
            Dictionary<Part, int> drop = DropStageOf(v.parts, v.rootPart);
            List<Part> kept = v.parts.FindAll(p => !(drop.TryGetValue(p, out int s) && s >= down));
            return kept.Count > 0 ? Reach(kept) : Reach(v);
        }

        static IEnumerator DropStages(Vessel v, int down, JObj report)
        {
            CheckDropTo(v, down);
            float until = Time.realtimeSinceStartup + 3f;
            while (v != null && v.packed && Time.realtimeSinceStartup < until) yield return null;
            if (v == null || v.packed) throw new ApiException("The craft is on rails (in time warp?): stop the warp first, then drop its stages.");
            Part root = v.rootPart;
            Dictionary<Part, int> drop = DropStageOf(v.parts, root);
            var gone = new List<Part>();
            foreach (KeyValuePair<Part, int> kv in drop) if (kv.Value >= down) gone.Add(kv.Key);
            var aboard = new List<string>();
            foreach (Part p in gone) foreach (ProtoCrewMember k in p.protoModuleCrew) aboard.Add(k.name + " (in the " + p.partInfo.title + ")");
            if (aboard.Count > 0) throw new ApiException("Kerbals sit in parts these stages would drop: " + string.Join(", ", aboard.ToArray()) + ". Move them first (a crew transfer, or ksp_eva), or drop fewer stages.");
            double massBefore = MassOf(v.parts);
            var goneSet = new HashSet<Part>(gone);
            var markedFired = new List<ModuleDecouplerBase>();
            var notFired = new List<object>();
            foreach (Part p in v.parts)
            {
                if (goneSet.Contains(p) || p.inverseStage < down) continue;
                bool decoupler = false, engine = false;
                foreach (PartModule m in p.Modules)
                {
                    if (m is ModuleDecouplerBase dec && !dec.isDecoupled && dec.StagingEnabled())
                    {
                        decoupler = true;
                        // (one that lets go of a part taken off counts as fired, as the game leaves it)
                        AttachNode node = dec.explosiveNodeID == "srf" ? p.srfAttachNode : p.FindAttachNode(dec.explosiveNodeID);
                        if (dec.isOmniDecoupler || (node != null && node.attachedPart != null && goneSet.Contains(node.attachedPart))) markedFired.Add(dec);
                    }
                    if (m is ModuleEngines) engine = true;
                }
                if (!decoupler && !engine && p.stagingOn) notFired.Add(p.partInfo.title + " (stage " + p.inverseStage + ")");
            }
            // FORK: cs67 (r4) R2 test -- the parts named before they die (a destroyed part reads as null: the list came out empty)
            string goneWords = gone.Count > 0 ? Counted(gone) : null;
            if (gone.Count > 0)
            {
                // (the farthest from the root first: a part dies with nothing left hanging on it, so nothing is pushed off as a new craft)
                gone.Sort((x, y) => Depth(y, root).CompareTo(Depth(x, root)));
                foreach (Part p in gone) Pilot.FlightLog.Removing.Add(p.flightID);
                // (kept through the frames after it too: a joint of a part taken off broke a frame later, "structural failure")
                try { foreach (Part p in gone) if (p != null && p.vessel == v) p.Die(); }
                catch { Pilot.FlightLog.Removing.Clear(); throw; }
            }
            foreach (ModuleDecouplerBase dec in markedFired) if (dec != null) dec.isDecoupled = true;
            v.currentStage = down;
            if (v == FlightGlobals.ActiveVessel && StageManager.Instance != null) StageManager.ResumeFlight(down);
            yield return null;
            yield return null;
            Pilot.FlightLog.Removing.Clear();
            v = FlightApi.Active();
            string words = gone.Count > 0
                ? "dropped the stages of '" + v.GetDisplayName() + "' down to stage " + down + ": " + gone.Count + " parts taken off (" + goneWords + "), nothing fired"
                : "set '" + v.GetDisplayName() + "' to stage " + down + ": no part to take off";
            Mark(v, words);
            report.Add("done", words).Add("stage_now", v.currentStage).Add("next_stage", NextStage(v)).Add("parts_removed", gone.Count)
                .AddIf(gone.Count > 0, "removed", goneWords)
                .Add("mass_before_t", Round(massBefore, 3)).Add("mass_after_t", Round(MassOf(v.parts), 3)).Add("parts_left", v.parts.Count)
                .AddIf(notFired.Count > 0, "not_set_off", notFired)
                .AddIf(notFired.Count > 0, "not_set_off_note", "These parts are in stages counted as fired but were not set off (a parachute not deployed, a fairing still on): set them off by hand if the test needs it (ksp_part_action); staging will not reach them now.")
                .Add("engines", EngineList(v));
        }

        static int Depth(Part p, Part root)
        {
            int n = 0;
            for (Part q = p; q != null && q != root; q = q.parent) n++;
            return n;
        }

        /// <summary>
        /// The engines of the stages that have fired (stage now and above), lit at throttle 0 (ModuleEngines.Activate, as a staging
        /// lights them). FORK: cs67 (r4) R2 test -- not a solid motor (its throttle is locked): lit, it burns at full thrust to the end
        /// whatever the throttle (four separation motors kept by drop_stages_to lifted a lander being lowered to 2.8 km).
        /// </summary>
        /// <summary>
        /// FORK: R4-176 (r4) -- after drop_stages_to without activate_engines: the engines of the stages that have fired that are not lit
        /// (the drop fires nothing), and how to light them; null when there are none. execute_node failed "no engine is running" on a
        /// placed craft whose Swivel was never lit (a test bot).
        /// </summary>
        static string UnlitFiredEngines(Vessel v)
        {
            if (v == null) return null;
            var names = new List<string>();
            foreach (Part p in v.parts)
            {
                if (p == null || p.inverseStage < v.currentStage) continue;
                foreach (PartModule m in p.Modules)
                    if (m is ModuleEngines e && e.isEnabled && !e.EngineIgnited && !e.throttleLocked && e.allowShutdown)
                    { names.Add(p.partInfo.title + " (stage " + p.inverseStage + ")"); break; }
            }
            if (names.Count == 0) return null;
            return string.Join(", ", names.ToArray()) + ": in a stage that has fired, but not lit (the drop fires nothing). activate_engines=true lights them (at throttle 0), "
                + "or ksp_part_action do=\"Activate Engine\"; until then execute_node finds no engine running.";
        }

        /// <summary>
        /// FORK: R4-210 (r4) -- a placed craft with no engine lit whose next engines are in a stage not fired yet: that stage, what else
        /// it fires, and how to light them; null when an engine is lit, or none is left. A lander placed whole (its engines in the next
        /// stage, as built) answered "no engine is lit" at its hop until the AI staged.
        /// </summary>
        static string NoEngineLit(Vessel v)
        {
            if (v == null) return null;
            int next = -1;
            foreach (Part p in v.parts)
            {
                if (p == null) continue;
                foreach (PartModule m in p.Modules)
                    if (m is ModuleEngines e && e.isEnabled)
                    {
                        if (e.EngineIgnited) return null;
                        if (p.inverseStage < v.currentStage && p.inverseStage > next) next = p.inverseStage;
                    }
            }
            if (next < 0) return null;
            var engines = new Dictionary<string, int>();
            var others = new Dictionary<string, int>();
            foreach (Part p in v.parts)
            {
                if (p == null || p.inverseStage != next) continue;
                bool engine = false, other = false;
                foreach (PartModule m in p.Modules)
                {
                    if (m is ModuleEngines) engine = true;
                    else if (m is ModuleDecouple || m is ModuleAnchoredDecoupler || m is LaunchClamp || m is ModuleParachute || m is ModuleProceduralFairing) other = true;
                }
                Dictionary<string, int> into = engine ? engines : other ? others : null;
                if (into == null) continue;
                string t = p.partInfo.title;
                into[t] = into.TryGetValue(t, out int n) ? n + 1 : 1;
            }
            string Count(Dictionary<string, int> d) { var l = new List<string>(); foreach (KeyValuePair<string, int> kv in d) l.Add(kv.Value + " x " + kv.Key); return string.Join(", ", l.ToArray()); }
            return "No engine is lit: the next engines are in stage " + next + " (" + Count(engines) + "), not fired yet"
                + (others.Count > 0 ? "; that stage also fires " + Count(others) : "") + ". ksp_control stage=true fires stage " + next + " as a launch would"
                + (others.Count > 0 ? " (all of it)" : "") + "; or place again with drop_stages_to=" + next + " and activate_engines=true to light them at throttle 0"
                + (others.Count > 0 ? " (what that stage would drop is taken off, nothing is set off)" : "") + ". Until then a hop or a braking burn has no thrust (ksp_land stages by itself).";
        }

        static JObj ActivateEngines(Vessel v)
        {
            var lit = new List<object>();
            var already = new List<object>();
            var stayedOff = new List<object>();
            var solid = new List<object>();
            foreach (Part p in v.parts)
            {
                if (p == null || p.inverseStage < v.currentStage) continue;
                foreach (PartModule m in p.Modules)
                {
                    if (!(m is ModuleEngines e) || !e.isEnabled) continue;
                    string name = p.partInfo.title + " (stage " + p.inverseStage + ")";
                    if (e.EngineIgnited) { already.Add(name); continue; }
                    if (e.throttleLocked || !e.allowShutdown) { solid.Add(name); continue; }
                    e.Activate();
                    (e.EngineIgnited ? lit : stayedOff).Add(name);
                }
            }
            if (v == FlightGlobals.ActiveVessel && FlightInputHandler.state != null) FlightInputHandler.state.mainThrottle = 0f;
            var o = new JObj();
            if (lit.Count > 0)
            {
                o.Add("lit", lit).Add("throttle", 0);
                Mark(v, "lit " + lit.Count + " engine" + (lit.Count == 1 ? "" : "s") + " of '" + v.GetDisplayName() + "' at throttle 0 (stage " + v.currentStage + " and above)");
            }
            if (already.Count > 0) o.Add("already_lit", already);
            if (stayedOff.Count > 0) o.Add("did_not_light", stayedOff);
            if (solid.Count > 0)
                o.Add("not_lit_solid", solid).Add("solid_note", "Solid motors are not lit: once lit they burn at full thrust to the end, whatever the throttle. In a stage counted as fired they would have burned already: drop them, or empty them (ksp_sim action=resources resource=SolidFuel amount=empty part=<id>); light one by hand only if the test needs it (ksp_part_action).");
            if (lit.Count == 0 && already.Count == 0 && stayedOff.Count == 0 && solid.Count == 0)
                o.Add("none", "No engine is in a stage that has fired (stage " + v.currentStage + " and above). Give drop_stages_to=<the stage of the engines to use> first, or stage (ksp_control stage).");
            return o;
        }

        /// <summary>Every engine on the craft: its stage, whether that stage has fired, lit or not, its thrust limiter.</summary>
        static List<object> EngineList(Vessel v)
        {
            var list = new List<object>();
            foreach (Part p in v.parts)
            {
                if (p == null) continue;
                foreach (PartModule m in p.Modules)
                {
                    if (!(m is ModuleEngines e)) continue;
                    list.Add(new JObj().Add("part", p.partInfo.title).Add("id", p.flightID).Add("stage", p.inverseStage).Add("stage_fired", p.inverseStage >= v.currentStage)
                        .Add("lit", e.EngineIgnited).AddIf(e.flameout, "flamed_out", true).Add("thrust_limiter_pct", Round(e.thrustPercentage, 1))
                        .Add("max_thrust_kn", Round(e.maxThrust, 1)).AddIf(!e.isEnabled, "disabled", true)
                        .AddIf(e.throttleLocked || !e.allowShutdown, "solid", true));  // FORK: cs67 (r4) R2 test -- burns to the end once lit
                }
            }
            return list;
        }

        /// <summary>The craft's stages, the highest first: what fires in each, what it drops, whether it has fired.</summary>
        static List<object> Staging(Vessel v)
        {
            Dictionary<Part, int> drop = DropStageOf(v.parts, v.rootPart);
            int highest = -1;
            foreach (Part p in v.parts) highest = Math.Max(highest, p.inverseStage);
            var list = new List<object>();
            for (int s = highest; s >= 0; s--)
            {
                var fires = new List<Part>();
                var drops = new List<Part>();
                foreach (Part p in v.parts)
                {
                    if (p.inverseStage == s && p.stagingOn) fires.Add(p);
                    if (drop[p] == s) drops.Add(p);
                }
                if (fires.Count == 0 && drops.Count == 0) continue;
                list.Add(new JObj().Add("stage", s).Add("fired", s >= v.currentStage).AddIf(fires.Count > 0, "fires", Counted(fires))
                    .AddIf(drops.Count > 0, "drops", drops.Count + " parts, " + F(MassOf(drops), 2) + " t (" + Counted(drops) + ")"));
            }
            return list;
        }

        static double MassOf(IEnumerable<Part> parts)
        {
            double sum = 0.0;
            foreach (Part p in parts) if (p != null) sum += p.mass + p.GetResourceMass();
            return sum;
        }

        /// <summary>"2 x FL-T800 Fuel Tank, 1 x TT-38K Radial Decoupler", in the order first met.</summary>
        static string Counted(IEnumerable<Part> parts)
        {
            var counts = new Dictionary<string, int>();
            var order = new List<string>();
            foreach (Part p in parts)
            {
                if (p == null) continue;
                string title = p.partInfo != null ? p.partInfo.title : p.name;
                if (!counts.ContainsKey(title)) { counts[title] = 0; order.Add(title); }
                counts[title]++;
            }
            var bits = new List<string>();
            foreach (string t in order) bits.Add(counts[t] + " x " + t);
            return string.Join(", ", bits.ToArray());
        }

        /// <summary>
        /// Per part, the stage whose burn its tanks serve: dropped when stage k fires, stage k+1 (the stage burning before that drop);
        /// never dropped, the lowest stage with an engine among the parts that stay (0 when none has one).
        /// </summary>
        internal static Dictionary<Part, int> StageGroups(List<Part> parts, Part root)
        {
            Dictionary<Part, int> drop = DropStageOf(parts, root);
            int last = int.MaxValue;
            foreach (Part p in parts) if (drop[p] < 0 && p.FindModuleImplementing<ModuleEngines>() != null) last = Math.Min(last, p.inverseStage);
            if (last == int.MaxValue) last = 0;
            var groups = new Dictionary<Part, int>();
            foreach (Part p in parts) groups[p] = drop[p] >= 0 ? drop[p] + 1 : Math.Max(0, last);
            return groups;
        }

        // ------------------------------------------------------------------ resources

        // (each craft's tanks as they were before Simulation first changed them: by the craft's persistent id, then part id and resource)
        static readonly Dictionary<uint, Dictionary<string, double>> asFlown = new Dictionary<uint, Dictionary<string, double>>();

        static string TankKey(uint partId, string resource) => partId.ToString(CultureInfo.InvariantCulture) + "/" + resource;

        /// <summary>The craft's tanks remembered as flown, once (proto: its stored parts, for a craft just added and not loaded).</summary>
        static void RememberAsFlown(Vessel v, ProtoVessel proto = null)
        {
            if (v == null || asFlown.ContainsKey(v.persistentId)) return;
            var tanks = new Dictionary<string, double>();
            proto = proto ?? v.protoVessel;
            if (v.loaded && v.parts.Count > 0)
                foreach (Part p in v.parts) foreach (PartResource r in p.Resources) tanks[TankKey(p.persistentId, r.resourceName)] = r.amount;
            else if (proto != null)
                foreach (ProtoPartSnapshot s in proto.protoPartSnapshots) foreach (ProtoPartResourceSnapshot r in s.resources) tanks[TankKey(s.persistentId, r.resourceName)] = r.amount;
            asFlown[v.persistentId] = tanks;
        }

        static IEnumerator ResourcesCmd(Call c)
        {
            Args a = c.Args;
            RequireOn("Setting resources");
            Vessel v = Subject(a, out bool flown);
            if (!v.loaded || v.parts == null || v.parts.Count == 0)
                throw new ApiException("'" + v.GetDisplayName() + "' is not loaded (farther than about 2 km from the craft you fly): set its tanks once it is near, or switch to it first.");
            string preset = (a.Str("preset") ?? "").Trim().ToLowerInvariant();
            string amount = a.Has("amount") ? a.Str("amount").Trim().ToLowerInvariant() : null;
            if (preset.Length > 0 && amount != null) throw new ApiException("Give amount or preset, not both.");
            if (preset.Length > 0 && preset != "full" && preset != "empty" && preset != "as_flown") throw new ApiException("preset is full, empty or as_flown (back to what the tanks held before Simulation first changed them).");
            if (preset == "full" || preset == "empty") { amount = preset; preset = ""; }
            // (which tanks: one part's, one stage's, or the whole craft's)
            List<Part> parts = new List<Part>(v.parts);
            string scope = "the craft";
            if (a.Has("part")) { parts = PartApi.Select(parts, a.Str("part")); scope = parts.Count == 1 ? "the " + parts[0].partInfo.title : parts.Count + " parts"; }
            if (a.Has("stage"))
            {
                int n = a.Int("stage");
                Dictionary<Part, int> groups = StageGroups(v.parts, v.rootPart);
                parts = parts.FindAll(p => groups.TryGetValue(p, out int g) && g == n);
                if (parts.Count == 0) throw new ApiException("No part of '" + v.GetDisplayName() + "' belongs to stage " + n + " (ksp_sim action=state lists each stage's parts and resources).");
                scope = "stage " + n + "'s parts";
            }
            List<string> wanted = a.Strings("resource");
            bool every = wanted.Count == 0 || wanted.Exists(w => w.Equals("all", StringComparison.OrdinalIgnoreCase));
            var present = new List<string>();
            foreach (Part p in parts) foreach (PartResource r in p.Resources) if (r.isVisible && !present.Contains(r.resourceName)) present.Add(r.resourceName);
            var names = new List<string>();
            if (every) names.AddRange(present);
            else
                foreach (string w in wanted)
                {
                    string found = present.Find(n => n.Equals(w.Trim(), StringComparison.OrdinalIgnoreCase));
                    if (found == null) throw new ApiException("No " + w + " in " + scope + ". There: " + (present.Count > 0 ? string.Join(", ", present.ToArray()) : "no resource at all") + ".");
                    if (!names.Contains(found)) names.Add(found);
                }
            if (amount == null && preset.Length == 0)
            {
                c.Result = new JObj().Add("craft", v.GetDisplayName()).Add("tanks_of", scope).Add("resources", Totals(parts, names))
                    .Add("note", "Nothing changed: give amount (units, \"50%\", full or empty) or preset (full, empty, as_flown).");
                yield break;
            }
            bool includeLocked = a.Bool("include_locked");
            double massBefore = MassOf(v.parts);
            RememberAsFlown(v);
            Dictionary<string, double> remembered = asFlown[v.persistentId];
            var changed = new JObj();
            var skipped = new List<object>();
            // FORK: cs67 (r4) R2 review -- the amount read and every resource's tanks checked first, then set: a refusal changes nothing
            double share = double.NaN, units = double.NaN;
            if (preset != "as_flown")
            {
                if (amount == "full") share = 1.0;
                else if (amount == "empty") share = 0.0;
                else if (amount.EndsWith("%", StringComparison.Ordinal))
                {
                    if (!double.TryParse(amount.TrimEnd('%').Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double pct) || pct < 0.0 || pct > 100.0)
                        throw new ApiException("amount as a percentage is 0% to 100%.");
                    share = pct / 100.0;
                }
                else if (!double.TryParse(amount, NumberStyles.Float, CultureInfo.InvariantCulture, out units) || units < 0.0)
                    throw new ApiException("amount is units (a number, the total over the tanks chosen), a percentage (\"50%\"), full or empty.");
            }
            var plan = new List<KeyValuePair<string, List<PartResource>>>();
            foreach (string name in names)
            {
                var tanks = new List<PartResource>();
                foreach (Part p in parts)
                    foreach (PartResource r in p.Resources)
                    {
                        if (r.resourceName != name || !r.isVisible) continue;
                        if (!r.flowState && !includeLocked) { skipped.Add(name + " in the " + p.partInfo.title + " [id " + p.flightID + "]: its flow is locked (include_locked=true sets it too)"); continue; }
                        tanks.Add(r);
                    }
                if (tanks.Count == 0) continue;
                if (!double.IsNaN(units))
                {
                    double room = 0.0;
                    foreach (PartResource r in tanks) room += r.maxAmount;
                    if (units > room + 1e-6) throw new ApiException("Only " + F(room, 1) + " " + name + " fits in " + scope + " (" + tanks.Count + " tanks), not " + F(units, 1) + ". Nothing was changed.");
                }
                plan.Add(new KeyValuePair<string, List<PartResource>>(name, tanks));
            }
            foreach (KeyValuePair<string, List<PartResource>> step in plan)
            {
                string name = step.Key;
                List<PartResource> tanks = step.Value;
                double before = 0.0, room = 0.0;
                foreach (PartResource r in tanks) { before += r.amount; room += r.maxAmount; }
                if (preset == "as_flown")
                {
                    foreach (PartResource r in tanks)
                        if (remembered.TryGetValue(TankKey(r.part.persistentId, name), out double was)) r.amount = Math.Min(r.maxAmount, Math.Max(0.0, was));
                }
                else
                {
                    // (each tank to the same share of its own room: a total spread as the tanks' sizes are)
                    double each = double.IsNaN(units) ? share : room > 0.0 ? units / room : 0.0;
                    foreach (PartResource r in tanks) r.amount = r.maxAmount * each;
                }
                double after = 0.0;
                foreach (PartResource r in tanks) after += r.amount;
                changed.Add(name, new JObj().Add("before", Round(before, 2)).Add("after", Round(after, 2)).Add("room", Round(room, 2)).Add("tanks", tanks.Count));
            }
            if (changed.Count == 0) throw new ApiException("No tank was changed" + (skipped.Count > 0 ? ": " + string.Join("; ", skipped.ConvertAll(x => Convert.ToString(x)).ToArray()) : "."));
            if (v.VesselDeltaV != null) v.VesselDeltaV.SetCalcsDirty(true);
            string what = preset == "as_flown" ? "back to as flown" : amount == "full" || amount == "empty" ? amount : "to " + amount + (amount.EndsWith("%", StringComparison.Ordinal) ? "" : " units");
            string words = "set " + string.Join(", ", names.FindAll(n => changed.Contains(n)).ToArray()) + " in " + scope + " of '" + v.GetDisplayName() + "' " + what;
            Mark(v, words);
            yield return DvSettled(v);
            c.Result = new JObj().Add("done", words).AddIf(!flown, "craft", v.GetDisplayName()).Add("changed", changed).AddIf(skipped.Count > 0, "skipped", skipped)
                .Add("mass_before_t", Round(massBefore, 3)).Add("mass_after_t", Round(MassOf(v.parts), 3))
                .Add("stages", StageTable(v))
                .Add("last_event_id", Autopilot.I.Log.LastId);
        }

        /// <summary>Each resource's amount and room over the parts given.</summary>
        static JObj Totals(List<Part> parts, List<string> names)
        {
            var o = new JObj();
            foreach (string name in names)
            {
                double amount = 0.0, room = 0.0;
                foreach (Part p in parts) foreach (PartResource r in p.Resources) if (r.resourceName == name && r.isVisible) { amount += r.amount; room += r.maxAmount; }
                o.Add(name, F(amount, 1) + "/" + F(room, 1));
            }
            return o;
        }

        /// <summary>Until the game has worked the delta-v out again (a frame or two, at most 3 s).</summary>
        static IEnumerator DvSettled(Vessel v)
        {
            yield return null;
            yield return null;
            float until = Time.realtimeSinceStartup + 3f;
            while (v != null && v.VesselDeltaV != null && (!v.VesselDeltaV.IsReady || v.VesselDeltaV.SimulationRunning) && Time.realtimeSinceStartup < until) yield return null;
        }

        /// <summary>The game's delta-v by stage, the highest first (the figures ksp_vessel gives).</summary>
        static List<object> StageTable(Vessel v)
        {
            var list = new List<object>();
            VesselDeltaV dv = v.VesselDeltaV;
            if (dv == null || !dv.IsReady) return list;
            var infos = new List<DeltaVStageInfo>(dv.OperatingStageInfo);
            infos.Sort((x, y) => y.stage.CompareTo(x.stage));
            foreach (DeltaVStageInfo s in infos)
                list.Add(new JObj().Add("stage", s.stage).Add("dv", Round(FlightFixes.StageDv(v, s), 0)).Add("dv_vac", Round(s.deltaVinVac, 0))
                    .Add("twr", Round(s.TWRActual, 2)).Add("burn_s", Round(s.stageBurnTime, 0)).Add("start_mass_t", Round(s.startMass, 3)).Add("end_mass_t", Round(s.endMass, 3)));
            return list;
        }

        // ------------------------------------------------------------------ state

        /// <summary>One read-back of what a test set-up cares about, for the craft flown or vessel=.</summary>
        static IEnumerator StateCmd(Call c)
        {
            Args a = c.Args;
            Vessel v = Subject(a, out bool flown);
            double ut = Planetarium.GetUniversalTime();
            var o = new JObj().Add("ut", Round(ut, 1)).Add("date", KSPUtil.PrintDateCompact(ut, true)).Add("simulation", On).Add("cheats", CheatsInForce());
            o.Add("craft", new JObj().Add("name", v.GetDisplayName()).Add("id", v.persistentId).Add("flown", flown).Add("situation", v.situation.ToString())
                .Add("body", Places.Name(v.mainBody)).Add("loaded", v.loaded));
            var where = new JObj().Add("lat", Round(v.latitude, 5)).Add("lon", Round(v.longitude, 5)).Add("altitude_m", Round(v.altitude, 1));
            if (v.loaded) where.Add("height_above_ground_m", Round(v.radarAltitude, 1));
            o.Add("position", where);
            if (!v.LandedOrSplashed && v.situation != Vessel.Situations.PRELAUNCH) o.Add("orbit", OrbitNow(v));
            // FORK: R4-362 (r4) -- a craft whose last part is gone read only "parts 0, mass 0": a capsule placed nose first into
            // Eve's air burnt up in 15 s (its parts' 'part destroyed' events said so) and was taken for a craft spawned empty
            if (v.loaded && v.parts.Count == 0)
                o.Add("destroyed", "'" + v.GetDisplayName() + "' has no parts left: it was destroyed (burnt, broken up or crashed; ksp_events "
                    + "has each 'part destroyed' and 'structural failure' with the reason). Fly another craft (ksp_vessels switch) or ksp_sim spawn a new one.");
            if (v.loaded)
            {
                Vector3d flat = Vector3d.Exclude(Guidance.Up(v), v.srf_velocity);
                o.Add("surface_velocity", new JObj().Add("horizontal_mps", Round(v.horizontalSrfSpeed, 2)).Add("vertical_mps", Round(v.verticalSpeed, 2))
                    .Add("heading_of_travel", flat.magnitude > 0.1 ? Round(Norm360(Math.Atan2(Vector3d.Dot(flat, Guidance.East(v)), Vector3d.Dot(flat, Guidance.North(v))) * Deg), 1) : null));
                o.Add("mass_t", Round(MassOf(v.parts), 3)).Add("parts", v.parts.Count).Add("stage_now", v.currentStage).Add("next_stage", NextStage(v));
                Dictionary<Part, int> groups = StageGroups(v.parts, v.rootPart);
                Dictionary<Part, int> drop = DropStageOf(v.parts, v.rootPart);
                var dvByStage = new Dictionary<int, DeltaVStageInfo>();
                VesselDeltaV dv = v.VesselDeltaV;
                if (dv != null && dv.IsReady) foreach (DeltaVStageInfo s in dv.OperatingStageInfo) dvByStage[s.stage] = s;
                var stageNumbers = new List<int>();
                foreach (int g in groups.Values) if (!stageNumbers.Contains(g)) stageNumbers.Add(g);
                stageNumbers.Sort((x, y) => y.CompareTo(x));
                var stages = new List<object>();
                foreach (int n in stageNumbers)
                {
                    List<Part> mine = new List<Part>();
                    foreach (KeyValuePair<Part, int> kv in groups) if (kv.Value == n) mine.Add(kv.Key);
                    var names = new List<string>();
                    foreach (Part p in mine) foreach (PartResource r in p.Resources) if (r.isVisible && !names.Contains(r.resourceName)) names.Add(r.resourceName);
                    bool stays = mine.Exists(p => drop[p] < 0);
                    var so = new JObj().Add("stage", n).Add("parts", mine.Count).Add("mass_t", Round(MassOf(mine), 3))
                        .Add("dropped", stays ? "never" : "when stage " + (n - 1) + " fires").Add("resources", Totals(mine, names));
                    if (dvByStage.TryGetValue(n, out DeltaVStageInfo info))
                        so.Add("dv", Round(FlightFixes.StageDv(v, info), 0)).Add("dv_vac", Round(info.deltaVinVac, 0)).Add("twr", Round(info.TWRActual, 2)).Add("burn_s", Round(info.stageBurnTime, 0));
                    stages.Add(so);
                }
                o.Add("stages", stages).Add("engines", EngineList(v));
                if (FlightFixes.DeltaV(v, out double dvActual, out double dvVac)) o.Add("dv_total", Round(dvActual, 0)).Add("dv_total_vac", Round(dvVac, 0));
                if (FlightFixes.DvSimulating(v)) o.Add("dv_note", "the game is working the delta-v out again: the stages' figures may be partial");
                var all = new List<string>();
                foreach (Part p in v.parts) foreach (PartResource r in p.Resources) if (r.isVisible && !all.Contains(r.resourceName)) all.Add(r.resourceName);
                o.Add("resources", Totals(v.parts, all));
                if (flown) o.Add("throttle", FlightFixes.Throttle(v)).Add("sas", v.ActionGroups[KSPActionGroup.SAS]);
            }
            else o.Add("note", "Not loaded (farther than about 2 km from the craft you fly): its parts, resources and engines show once it is near, or after a switch to it.");
            if (flown && FlightRecorder.InFlight && FlightRecorder.Current != null) o.Add("this_mission_simulated", FlightRecorder.Current.Simulated);
            c.Result = o.Add("last_event_id", Autopilot.I.Log.LastId);
            yield break;
        }
    }
}
//=====================================================================================\
// Change Log (oldest first; add new entries at the end)
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-10 - 1.0.0: First version, change set cs67 Release 2 (r4): stages (drop_stages_to,
//                     activate_engines), resources (amount, preset, part, stage, as_flown)
//                     and state, for Simulation mode.
// 2026-12-10 - 1.0.1: Review fixes (r4): resources checks every resource before setting any
//                     (a refusal changes nothing); stages ends a settle watch before dropping
//                     stages; ReachAfterDrop for place's checks.
// 2026-12-10 - 1.0.2: From the first offline test (r4): activate_engines never lights a solid
//                     motor (four kept separation motors lifted a lander being lowered); the
//                     parts drop_stages_to takes off named before they go (the list was
//                     empty); their joints quiet in the flight log for two frames more.
// 2026-12-16 - 1.0.3: R4-362 (r4): state says when the craft has no parts left (destroyed,
//                     with where to read why) instead of only parts 0 and mass 0.
//-------------------------------------------------------------------------------------/
