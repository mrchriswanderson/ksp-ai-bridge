using System;
using System.Collections.Generic;
using AIBridge.Pilot;
using KSP.Localization;
using UnityEngine;

namespace AIBridge.Api
{
    /// <summary>
    /// FORK: R4-182 (r4) -- science by the biome. A survey (ksp_science survey) runs the chosen experiments each time the craft comes
    /// over a biome, or into a situation, whose result is neither aboard nor full in R&amp;D, puts each result into a science box and
    /// makes the experiment ready again, all in the game, so a warp over a world fills the box without a call per sample. A
    /// rehearsal over the Mun without it took a flight plan of 600 steps (warp, run, Collect All, reset) for 150 blind samples.
    /// Collect (ksp_science collect) is the box's Collect All that says what the box refused: a result whose subject the box already
    /// holds stays in its experiment, which then refuses every run until it is reset.
    /// The game fixes an experiment's situation as it starts and reads the biome as it completes (ModuleScienceExperiment.gatherData,
    /// then OnScienceCompleteDelay after the part's animation), so at a high warp a result can come from the next biome: the data's
    /// own subject is what is checked against the box, and the survey looks at the place again after each result.
    /// </summary>
    public static class BiomeSurvey
    {
        static BridgeHost host;

        public static void Register(BridgeHost h) { host = h; }

        // ---------------------------------------------------------------- the biome

        /// <summary>The biome under the craft as the game names it for science (no spaces taken out); "" on a world with no biome map.</summary>
        public static string BiomeOf(Vessel v)
        {
            if (v == null || v.mainBody == null) return "";
            try { return ScienceUtil.GetExperimentBiome(v.mainBody, v.latitude, v.longitude) ?? ""; }
            catch (Exception) { return ""; }
        }

        /// <summary>The biome's name as the game shows it.</summary>
        public static string Display(CelestialBody body, string biome)
        {
            if (string.IsNullOrEmpty(biome)) return "no biome";
            try { string d = ScienceUtil.GetBiomedisplayName(body, biome); return string.IsNullOrEmpty(d) ? biome : d; }
            catch (Exception) { return biome; }
        }

        /// <summary>"Midlands (The Mun)".</summary>
        public static string Where(Vessel v) => v == null ? "nowhere" : Display(v.mainBody, BiomeOf(v)) + " (" + Places.Name(v.mainBody) + ")";

        static string Squash(string s) => (s ?? "").Replace(" ", "").Replace("_", "").ToLowerInvariant();

        /// <summary>Whether a name asked for is this biome, spaces and case aside, by the game's name or the one it shows.</summary>
        public static bool SameBiome(CelestialBody body, string biome, string asked)
        {
            if (string.IsNullOrEmpty(biome) || string.IsNullOrEmpty(asked)) return false;
            string a = Squash(asked);
            return a == Squash(biome) || a == Squash(Display(body, biome));
        }

        /// <summary>Whether any world has a biome of that name (true when the worlds cannot be read): a misspelt name would never hold.</summary>
        public static bool AnyWorldHas(string asked, out string some)
        {
            some = null;
            if (FlightGlobals.Bodies == null || FlightGlobals.Bodies.Count == 0) return true;
            var names = new List<string>();
            foreach (CelestialBody b in FlightGlobals.Bodies)
            {
                if (b == null || b.BiomeMap == null || b.BiomeMap.Attributes == null) continue;
                foreach (CBAttributeMapSO.MapAttribute att in b.BiomeMap.Attributes)
                {
                    if (att == null) continue;
                    if (SameBiome(b, att.name, asked)) return true;
                    if (names.Count < 12 && (FlightGlobals.ActiveVessel == null || FlightGlobals.ActiveVessel.mainBody == b)) names.Add(Display(b, att.name));
                }
            }
            some = string.Join(", ", names.ToArray());
            return false;
        }

        /// <summary>The subject id a run would file its result under here, as the game builds it (ScienceSubject's constructor).</summary>
        static string SubjectId(ModuleScienceExperiment exp, CelestialBody body, ExperimentSituations sit, string biome)
        {
            string b = exp.experiment.BiomeIsRelevantWhile(sit) ? biome ?? "" : "";
            return exp.experiment.id + "@" + body.name + sit + b.Replace(" ", string.Empty);
        }

        /// <summary>Whether any part aboard (an experiment or a box) holds a result of this subject.</summary>
        static bool HeldAboard(Vessel v, string subjectId)
        {
            foreach (Part p in v.parts)
                foreach (PartModule m in p.Modules)
                {
                    if (!(m is IScienceDataContainer c) || !(m is ModuleScienceExperiment || m is ModuleScienceContainer)) continue;
                    ScienceData[] data = c.GetData();
                    if (data == null) continue;
                    foreach (ScienceData d in data) if (d != null && d.subjectID == subjectId) return true;
                }
            return false;
        }

        /// <summary>R&amp;D's share of the subject's worth already earned (0 to 1), 0 where R&amp;D does not have it (a sandbox has none).</summary>
        static double ShareInRnD(string subjectId)
        {
            if (ResearchAndDevelopment.Instance == null) return 0;
            ScienceSubject s = ResearchAndDevelopment.GetSubjectByID(subjectId);
            return s != null && s.scienceCap > 0 ? s.science / s.scienceCap : 0;
        }

        static bool BoxRefuses(ModuleScienceContainer box, ScienceData d) => !box.allowRepeatedSubjects && box.HasData(d);

        /// <summary>The very result the box holds (not a copy of its subject): an experiment that gave it up goes on holding it until its
        /// reset (endExperiment's resetExperiment coroutine) has run, a frame or more; it is not a duplicate.</summary>
        static bool InBox(ModuleScienceContainer box, ScienceData d)
        {
            ScienceData[] held = box.GetData();
            if (held != null) foreach (ScienceData x in held) if (ReferenceEquals(x, d)) return true;
            return false;
        }

        static string PartText(Part p) => p.partInfo.title + " [" + p.flightID + "]";

        static string BoxText(ModuleScienceContainer box) =>
            PartText(box.part) + ": " + box.GetScienceCount() + (box.capacity > 0 ? " of " + box.capacity : "") + " result(s) held";

        /// <summary>The box results go into: the one asked for (a part id or name), else one not in a command part (an Experiment Storage
        /// Unit), else any (a crewed pod's). Null when there is none.</summary>
        static ModuleScienceContainer FindBox(Vessel v, string selector)
        {
            List<Part> parts = string.IsNullOrEmpty(selector) ? v.parts : PartApi.Select(v.parts, selector);
            ModuleScienceContainer any = null;
            foreach (Part p in parts)
                foreach (PartModule m in p.Modules)
                {
                    if (!(m is ModuleScienceContainer box)) continue;
                    if (p.FindModuleImplementing<ModuleCommand>() == null) return box;
                    if (any == null) any = box;
                }
            return any;
        }

        // ---------------------------------------------------------------- collect

        /// <summary>
        /// ksp_science collect: every result in the craft's experiments and other boxes moved into one box, as its Collect All does,
        /// with what it refused named (the subject it already holds) and how to free the part; reset_refused discards those copies.
        /// </summary>
        public static object Collect(Args a)
        {
            Vessel v = FlightApi.Active();
            string selector = a.Str("container");
            ModuleScienceContainer box = FindBox(v, selector);
            if (box == null) throw new ApiException(!string.IsNullOrEmpty(selector) ? "The part(s) '" + selector + "' hold no science box." :
                "This craft has no science box (an Experiment Storage Unit, or a crewed pod's storage) to collect into.");
            bool resetRefused = a.Bool("reset_refused", false);
            float bonus = ScienceApi.SendBonus(v, out bool antenna);
            var stored = new List<object>();
            var refused = new List<object>();
            var notStored = new List<object>();
            var cannotRerun = new List<object>();
            foreach (Part p in new List<Part>(v.parts))
                foreach (PartModule m in p.Modules)
                {
                    if (ReferenceEquals(m, box) || !(m is IScienceDataContainer c)) continue;
                    if (!(m is ModuleScienceExperiment) && !(m is ModuleScienceContainer other && other.dataIsCollectable)) continue;
                    ScienceData[] data = c.GetData();
                    if (data == null) continue;
                    foreach (ScienceData d in new List<ScienceData>(data))
                    {
                        if (d == null || InBox(box, d)) continue;   // (given up a moment ago, the part still resetting)
                        if (BoxRefuses(box, d))
                        {
                            if (resetRefused) { c.DumpData(d); refused.Add(d.title + " in the " + PartText(p) + ": already in the box; this copy discarded" + (m is ModuleScienceExperiment re && !re.rerunnable ? " (the part cannot run again until a scientist resets it)" : ", the part can run again")); }
                            else refused.Add(d.title + " in the " + PartText(p) + ": already in the box, so the part keeps it and refuses every later run until it is reset (ksp_science reset part=" + p.flightID + ", or collect with reset_refused=true)");
                            continue;
                        }
                        if (antenna) ScienceApi.FillBonus(new[] { d }, bonus);
                        if (!box.AddData(d)) { notStored.Add(d.title + " in the " + PartText(p) + ": the box is full"); continue; }
                        c.DumpData(d);
                        stored.Add(d.title);
                        if (m is ModuleScienceExperiment e && !e.rerunnable) cannotRerun.Add(PartText(p));
                    }
                }
            host?.Note("collected " + stored.Count + " science result(s) into the " + box.part.partInfo.title + (refused.Count > 0 ? "; " + refused.Count + " refused" : ""));
            var o = new JObj().Add("stored", stored).Add("box", BoxText(box));
            if (refused.Count > 0) o.Add("refused", refused);
            if (notStored.Count > 0) o.Add("not_stored", notStored);
            if (cannotRerun.Count > 0) o.Add("cannot_run_again", "these parts run once: they need a scientist to reset them: " + string.Join(", ", cannotRerun.ConvertAll(x => (string)x).ToArray()));
            if (stored.Count == 0 && refused.Count == 0 && notStored.Count == 0) o.Add("note", "no result aboard outside the box");
            return o;
        }

        /// <summary>For part_do's reply after a box's own Collect All: the results it left in their parts because it holds their subject.</summary>
        public static List<object> Refused(Vessel v, ModuleScienceContainer box)
        {
            var refused = new List<object>();
            if (v == null || box == null) return refused;
            foreach (Part p in v.parts)
                foreach (PartModule m in p.Modules)
                {
                    if (!(m is ModuleScienceExperiment exp)) continue;
                    foreach (ScienceData d in exp.GetData())
                        if (d != null && !InBox(box, d) && BoxRefuses(box, d))
                            refused.Add(d.title + " in the " + PartText(p) + ": the box holds this subject already, so the part keeps it and refuses every later run until it is reset (ksp_science reset part=" + p.flightID + ", or ksp_science collect reset_refused=true)");
                }
            return refused;
        }

        // ---------------------------------------------------------------- the survey

        sealed class Pending { public string Expected; public string Where; public float At; }

        sealed class Survey
        {
            public Guid Vessel;
            public List<ModuleScienceExperiment> Modules;
            public ModuleScienceContainer Box;
            public string BoxName;
            public double StartUT;
            public string LastKey;
            public bool Look = true;
            public readonly Dictionary<ModuleScienceExperiment, Pending> Pending = new Dictionary<ModuleScienceExperiment, Pending>();
            public int Runs, Stored, Kept, Duplicates, NoData, Elsewhere;
            public readonly List<string> Results = new List<string>();
            public readonly Dictionary<string, int> Skipped = new Dictionary<string, int>();
            public readonly HashSet<string> SkipSeen = new HashSet<string>();
            public readonly HashSet<string> Places = new HashSet<string>();
            public string Ended;
            public double EndUT;
        }

        static Survey survey;

        /// <summary>ksp_science survey: started on the craft flown, replacing one running.</summary>
        public static object Start(Args a)
        {
            Vessel v = FlightApi.Active();
            List<string> names = a.Strings("experiment");
            string partSelector = a.Str("part");
            var modules = new List<ModuleScienceExperiment>();
            var missing = new List<string>();
            if (names.Count == 0)
            {
                foreach (ModuleScienceExperiment exp in ScienceApi.Experiments(v, null, partSelector))
                    if (exp.rerunnable && !modules.Contains(exp)) modules.Add(exp);
                if (modules.Count == 0) throw new ApiException("No experiment aboard" + (string.IsNullOrEmpty(partSelector) ? "" : " on '" + partSelector + "'") +
                    " can run more than once (a one-shot one, Mystery Goo or the Materials Bay, is surveyed only when named in 'experiment').");
            }
            else
                foreach (string n in names)
                {
                    bool any = false;
                    foreach (ModuleScienceExperiment exp in ScienceApi.Experiments(v, n, partSelector)) { any = true; if (!modules.Contains(exp)) modules.Add(exp); }
                    if (!any) missing.Add(n);
                }
            if (modules.Count == 0) throw new ApiException("No experiment aboard matches " + string.Join(", ", missing.ToArray()) + ".");
            bool collect = a.Bool("collect", true);
            ModuleScienceContainer box = collect ? FindBox(v, a.Str("container")) : null;
            if (collect && box == null && a.Has("container")) throw new ApiException("The part(s) '" + a.Str("container") + "' hold no science box.");
            string replaced = survey != null && survey.Ended == null ? Summary(survey) : null;
            if (replaced != null) End(survey, "a new survey was started", true);
            survey = new Survey
            {
                Vessel = v.id, Modules = modules, Box = box, BoxName = box != null ? PartText(box.part) : null,
                StartUT = Planetarium.GetUniversalTime()
            };
            var list = new List<object>();
            foreach (ModuleScienceExperiment exp in modules) list.Add(Localizer.Format(exp.experiment.experimentTitle) + " [" + exp.part.flightID + "]" + (exp.rerunnable ? "" : " (runs once)"));
            var o = new JObj().Add("survey", "started").Add("experiments", list).Add("now_over", Where(v));
            if (box != null) o.Add("box", BoxText(box));
            else o.Add("box", collect ? "none aboard: each experiment keeps its one result (it runs again only once that is collected or reset)" : "none (collect=false): each experiment keeps its one result");
            if (missing.Count > 0) o.Add("not_aboard", missing);
            if (replaced != null) o.Add("replaced", replaced);
            o.Add("how", "Each experiment runs on entering a biome or situation whose result is not aboard and not full in R&D (one R&D has partly, from a transmission, is taken again: recovering it pays the rest); " +
                "its result goes into the box and the experiment is ready again. The survey's lines are quiet flight events (they end no wait); its end (box full, another craft flown, the flight left) is a loud one. " +
                "Read it with ksp_science status (survey) and stop it with action=survey_stop. Over a narrow biome keep the warp low enough that the craft spends a few frames in it.");
            host?.Note("science survey started: " + modules.Count + " experiment(s)" + (box != null ? " into the " + box.part.partInfo.title : ""));
            return o;
        }

        /// <summary>ksp_science survey_stop: the survey ended, with what it did.</summary>
        public static object Stop(Args a)
        {
            if (survey == null) return new JObj().Add("survey", "none was started");
            if (survey.Ended == null) End(survey, "stopped (survey_stop)", true);
            return Info(survey);
        }

        /// <summary>For ksp_science status: the survey running, or the last one, or null.</summary>
        public static JObj StatusInfo() => survey != null ? Info(survey) : null;

        static JObj Info(Survey s)
        {
            var o = new JObj().Add("running", s.Ended == null);
            if (s.Ended != null) o.Add("ended", s.Ended);
            double ut = s.Ended != null ? s.EndUT : Planetarium.GetUniversalTime();
            o.Add("since_ut", Math.Round(s.StartUT, 0)).Add("game_s", Math.Round(ut - s.StartUT, 0))
             .Add("runs", s.Runs).Add("stored", s.Stored).Add("places", s.Places.Count);
            if (s.Kept > 0) o.Add("kept_in_parts", s.Kept);
            if (s.Duplicates > 0) o.Add("duplicates_discarded", s.Duplicates);
            if (s.Elsewhere > 0) o.Add("read_in_next_biome", s.Elsewhere);
            if (s.NoData > 0) o.Add("runs_without_data", s.NoData);
            if (s.Skipped.Count > 0)
            {
                var sk = new JObj();
                foreach (KeyValuePair<string, int> kv in s.Skipped) sk.Add(kv.Key, kv.Value);
                o.Add("skipped_subjects", sk);
            }
            if (s.Box != null) o.Add("box", BoxText(s.Box));
            int from = Math.Max(0, s.Results.Count - 12);
            o.Add("latest", s.Results.GetRange(from, s.Results.Count - from));
            return o;
        }

        static string Summary(Survey s) =>
            s.Runs + " run(s), " + s.Stored + " stored" + (s.Kept > 0 ? ", " + s.Kept + " kept in their parts" : "") +
            (s.Duplicates > 0 ? ", " + s.Duplicates + " duplicate(s) discarded" : "") + " over " + s.Places.Count + " place(s)" +
            (s.Box != null ? "; " + BoxText(s.Box) : "");

        static void End(Survey s, string why, bool quiet)
        {
            if (s.Ended != null) return;
            s.Ended = why;
            s.EndUT = Planetarium.fetch != null ? Planetarium.GetUniversalTime() : s.StartUT;
            string line = "science survey ended: " + why + "; " + Summary(s);
            Autopilot.I.Log.Add(line, quiet);
            host?.Note(line);
        }

        static void Skip(Survey s, string reason, string subjectId)
        {
            if (!s.SkipSeen.Add(reason + "|" + subjectId)) return;
            s.Skipped.TryGetValue(reason, out int n);
            s.Skipped[reason] = n + 1;
        }

        /// <summary>Every physics step, from ScienceApi.PhysicsTick.</summary>
        public static void PhysicsTick()
        {
            Survey s = survey;
            if (s == null || s.Ended != null) return;
            if (HighLogic.LoadedScene != GameScenes.FLIGHT) { End(s, "the flight was left", false); return; }
            if (!FlightGlobals.ready) return;
            Vessel v = FlightGlobals.ActiveVessel;
            if (v == null) return;
            if (v.id != s.Vessel) { End(s, "the game flies another craft", false); return; }
            if (s.BoxName != null && s.Box == null) { End(s, "the box (" + s.BoxName + ") is gone", false); return; }
            s.Modules.RemoveAll(m => m == null);
            if (s.Modules.Count == 0) { End(s, "no surveyed experiment is left aboard", false); return; }

            // results that came in: into the box
            if (s.Pending.Count > 0)
                foreach (ModuleScienceExperiment exp in new List<ModuleScienceExperiment>(s.Pending.Keys))
                {
                    Pending p = s.Pending[exp];
                    if (exp == null) { s.Pending.Remove(exp); continue; }
                    if (exp.GetScienceCount() > 0)
                    {
                        s.Pending.Remove(exp);
                        PutAway(s, v, exp, p);
                        if (s.Ended != null) return;
                        s.Look = true;
                    }
                    else if (Time.realtimeSinceStartup - p.At > 20f)
                    {
                        s.Pending.Remove(exp);
                        s.NoData++;
                        Autopilot.I.Log.Add("science survey: no result from the " + PartText(exp.part) + " in 20 s (" + p.Where + ")", true);
                        s.Look = true;
                    }
                }

            // Pause AI: nothing new is started (results already coming in are still put away)
            if (host != null && !host.AiEnabled) return;
            ExperimentSituations sit = ScienceUtil.GetExperimentSituation(v);
            // on a named spot (the launch pad, the runway, a KSC building) the game files results under it in place of the biome
            string biome = ScienceApi.SubBiome(v) ?? BiomeOf(v);
            string key = v.mainBody.name + "|" + sit + "|" + biome;
            if (key == s.LastKey && !s.Look) return;
            s.LastKey = key;
            s.Look = false;
            s.Places.Add(key);
            var waiting = new HashSet<string>();
            foreach (Pending p in s.Pending.Values) waiting.Add(p.Expected);
            string where = Display(v.mainBody, biome) + ", " + sit + " (" + Places.Name(v.mainBody) + ")";
            foreach (ModuleScienceExperiment exp in s.Modules)
            {
                if (s.Pending.ContainsKey(exp)) continue;
                if (!exp.experiment.IsAvailableWhile(sit, v.mainBody)) continue;
                string id = SubjectId(exp, v.mainBody, sit, biome);
                if (waiting.Contains(id)) continue;
                if (exp.GetScienceCount() > 0)
                {
                    // a result from before (or one the box refused): put away first, then this place is looked at again
                    PutAway(s, v, exp, null);
                    if (s.Ended != null) return;
                    if (exp.GetScienceCount() > 0)
                    {
                        // (still resetting after giving its result to the box: this place is looked at again next step)
                        if (s.Box != null && Array.TrueForAll(exp.GetData(), d => d == null || InBox(s.Box, d))) { s.Look = true; continue; }
                        Skip(s, "the experiment holds a result it cannot put away", PartText(exp.part));
                        continue;
                    }
                }
                if (HeldAboard(v, id)) { Skip(s, "already aboard", id); continue; }
                if (ShareInRnD(id) >= 0.999) { Skip(s, "full in R&D", id); continue; }
                if (exp.Inoperable) { Skip(s, "inoperable (needs a scientist)", PartText(exp.part)); continue; }
                if (exp.Deployed && !exp.IsRerunnable()) { Skip(s, "used, runs once", PartText(exp.part)); continue; }
                string needs = ScienceApi.UsageMissing(v, exp);
                if (needs != null) { Skip(s, needs, PartText(exp.part)); continue; }
                ScienceApi.StartRun(exp);
                s.Runs++;
                s.Pending[exp] = new Pending { Expected = id, Where = where, At = Time.realtimeSinceStartup };
                waiting.Add(id);
            }
        }

        /// <summary>An experiment's result: into the box (a subject the box holds is discarded), or kept in the part without a box.</summary>
        static void PutAway(Survey s, Vessel v, ModuleScienceExperiment exp, Pending p)
        {
            ScienceData[] data = exp.GetData();
            if (data == null) return;
            float bonus = ScienceApi.SendBonus(v, out bool antenna);
            foreach (ScienceData d in new List<ScienceData>(data))
            {
                if (d == null || (s.Box != null && InBox(s.Box, d))) continue;   // (stored already; the part is resetting)
                if (antenna) ScienceApi.FillBonus(new[] { d }, bonus);
                bool elsewhere = p != null && d.subjectID != p.Expected;
                if (elsewhere) s.Elsewhere++;
                string note = elsewhere ? " (started in " + p.Where + "; the game read the biome as it finished)" : "";
                if (s.Box == null)
                {
                    if (p == null) continue;   // kept from before: nothing to say again
                    s.Kept++;
                    s.Results.Add(d.title);
                    Autopilot.I.Log.Add("science survey: " + d.title + note + ", kept in the " + PartText(exp.part), true);
                    continue;
                }
                if (BoxRefuses(s.Box, d))
                {
                    exp.DumpData(d);
                    s.Duplicates++;
                    Autopilot.I.Log.Add("science survey: " + d.title + note + " is in the box already; this copy discarded", true);
                    continue;
                }
                if (!s.Box.AddData(d))
                {
                    End(s, "the box is full (" + BoxText(s.Box) + "): " + d.title + " stays in the " + PartText(exp.part), false);
                    return;
                }
                exp.DumpData(d);
                s.Stored++;
                s.Results.Add(d.title);
                Autopilot.I.Log.Add("science survey: " + d.title + note + " stored (" + BoxText(s.Box) + ")", true);
            }
        }
    }
}
