using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using AIBridge.Pilot;   // FORK: R4-154 (r4)
using KSP.Localization;
using UnityEngine;

namespace AIBridge.Api
{
    /// <summary>Science experiments: see what is aboard, run them without the results popup, transmit the data.</summary>
    public static class ScienceApi
    {
        static BridgeHost host;
        static MethodInfo gatherData;

        public static void Register(BridgeHost h)
        {
            host = h;
            Rpc.Sync("science", "Experiments and stored data on the active vessel.", a => Status(FlightApi.Active())).AlwaysAllowed = true;
            // FORK: R4-60 (r4) -- part (an id or a name) on run, transmit and reset; run fires one copy of each experiment unless all=true
            Rpc.Async("science_run", "Run experiments. params: {experiment, part, all} (omit experiment for every experiment that can run here; one copy of each unless all=true)", Run);
            Rpc.Sync("science_transmit", "Transmit stored science data with the best antenna. params: {experiment, part}", Transmit);
            Rpc.Sync("science_reset", "Reset experiments so they can run again, discarding their data. params: {experiment, part}", Reset);
            // FORK: R4-219 (r4) -- an EVA scientist's Restore on an inoperable experiment of a craft beside him
            Rpc.Sync("science_restore", "On EVA, a scientist restores an inoperable experiment (Goo, Science Jr.) of a craft beside him. params: {experiment, part}", Restore);
            // FORK: R4-182 (r4) -- science by the biome (BiomeSurvey.cs): the survey, and a collect that names what the box refused
            BiomeSurvey.Register(h);
            Rpc.Sync("science_survey", "Run experiments on each new biome or situation, into a science box. params: {experiment, part, container, collect}", BiomeSurvey.Start);
            Rpc.Sync("science_survey_stop", "End the science survey and give what it did.", BiomeSurvey.Stop);
            Rpc.Sync("science_collect", "Move results into a science box; names the ones it refused. params: {container, reset_refused}", BiomeSurvey.Collect);
            // FORK: R4-284 (r4) -- deployed science (Breaking Ground): stations, power, what each experiment made and sent
            Rpc.Sync("science_deployed", "Deployed science stations and parts: power, connection, science made and sent. params: {body}", EvaCargo.Deployed).AlwaysAllowed = true;
            ScienceLab.Register();   // FORK: R4-436 (r5) -- science_lab: a held result handed to a lab for research
        }

        // FORK: R4-60 (r4) -- partSelector: only the parts it names (an id from vessel_parts or ksp_science status, or a name)
        // FORK: R4-182 (r4) -- internal, for BiomeSurvey; also SendBonus, FillBonus and UsageMissing
        internal static IEnumerable<ModuleScienceExperiment> Experiments(Vessel v, string filter, string partSelector = null)
        {
            List<Part> parts = string.IsNullOrEmpty(partSelector) ? v.parts : PartApi.Select(v.parts, partSelector);
            foreach (Part p in parts)
                foreach (PartModule m in p.Modules)
                {
                    if (!(m is ModuleScienceExperiment exp) || exp.experiment == null) continue;
                    if (!string.IsNullOrEmpty(filter) &&
                        exp.experimentID.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0 &&
                        Localizer.Format(exp.experiment.experimentTitle).IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0 &&
                        p.partInfo.title.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0 &&
                        p.partInfo.name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0) continue;   // FORK: R4-154 (r4) -- the part's name too (sensorAccelerometer)
                    yield return exp;
                }
        }

        static JObj DataInfo(ScienceData d, float sendBonus)
        {
            var o = new JObj().Add("subject", d.title);
            ScienceSubject subject = ResearchAndDevelopment.GetSubjectByID(d.subjectID);
            if (subject != null && ResearchAndDevelopment.Instance != null)
            {
                o.Add("value_if_recovered", Math.Round(ResearchAndDevelopment.GetScienceValue(d.dataAmount, subject, 1f), 1));
                // FORK: R4-80 (r4) -- the antenna pays transmit value x the data's transmit bonus; a bonus not filled in yet is filled
                // at sending from the signal then (sendBonus)
                float bonus = d.transmitBonus > 0f ? d.transmitBonus : sendBonus;
                o.Add("value_if_transmitted", Math.Round(ResearchAndDevelopment.GetScienceValue(d.dataAmount, subject, d.baseTransmitValue * bonus), 1));
                o.Add("transmit_value", Math.Round(d.baseTransmitValue, 3)).Add("transmit_bonus", Math.Round(d.transmitBonus, 3));
                if (d.transmitBonus <= 0f) o.Add("transmit_bonus_when_sent", Math.Round(sendBonus, 3));
            }
            return o;
        }

        // FORK: R4-80 (r4) -- the antenna pays a result's transmit value times its transmitBonus, and the game fills that bonus in
        // (the radio signal's science multiplier, 1 at full signal or with CommNet off) only on its own run path, the one with the
        // results window. The bridge's run (gatherData without the window) left it 0, so every transmission paid 0 (on a server from
        // the first transmit, and offline; the pod's own Crew Report event gave bonus 1 and the transmission paid 1.5).
        /// <summary>The bonus the game's run would give now: the best antenna's science multiplier at the vessel's signal strength,
        /// 1 with CommNet off; <paramref name="antenna"/> false when the vessel has no antenna that can send science.</summary>
        internal static float SendBonus(Vessel v, out bool antenna)
        {
            IScienceDataTransmitter tx = ScienceUtil.GetBestTransmitter(v);
            antenna = tx != null;
            if (!(tx is ModuleDataTransmitter mdt) || !CommNet.CommNetScenario.CommNetEnabled) return 1f;
            try
            {
                // the vessel's own link, as ksp_comms reads it: the antenna's GetVesselSignalStrength() read low and the multiplier came to
                // 0.4 where the game's run gave 1 at signal 1 (a15017d, runway and in flight)
                double own = mdt.GetVesselSignalStrength();
                double signal = v.connection != null && v.connection.IsConnected ? v.connection.SignalStrength : own;
                double m = mdt.EvaluateScienceMultiplier(signal);
                if (!(m > 0)) m = 0;
                // the antenna's curve is NOT what the game's run puts in a result: it gave 0.4 at signal 1 where the game's run gave 1.0
                // (no scientist, no lab); the game's value is used, the curve's is logged to compare (weak signal, a scientist aboard)
                string line = "signal " + Math.Round(signal, 3) + " (antenna's own reading " + Math.Round(own, 3) + "), antenna curve " + Math.Round(m, 3) + ", used 1";
                if (line != lastBonusLine) { BridgeHost.Log("science: transmit bonus: " + line); lastBonusLine = line; }
                return 1f;
            }
            catch (Exception ex) { BridgeHost.LogWarn("science: transmit multiplier: " + ex.Message); return 1f; }
        }
        static string lastBonusLine;

        /// <summary>FORK: R4-80 (r4) -- fills a bonus the game left 0; how many it filled.</summary>
        internal static int FillBonus(IEnumerable<ScienceData> data, float bonus)
        {
            int n = 0;
            if (bonus <= 0f) return 0;
            foreach (ScienceData d in data) if (d != null && d.transmitBonus <= 0f) { d.transmitBonus = bonus; n++; }
            return n;
        }

        static object Status(Vessel v)
        {
            ExperimentSituations situation = ScienceUtil.GetExperimentSituation(v);
            var o = new JObj();
            o.Add("situation", situation.ToString());
            o.Add("body", Places.Name(v.mainBody));
            o.Add("biome", ScienceUtil.GetExperimentBiome(v.mainBody, v.latitude, v.longitude));
            string sub = SubBiome(v);   // FORK: R4-15 (r4) -- the KSC spot an experiment's subject uses in place of the biome
            if (sub != null) o.Add("sub_biome", sub);
            o.Add("biome_shown", BiomeSurvey.Display(v.mainBody, ScienceUtil.GetExperimentBiome(v.mainBody, v.latitude, v.longitude)));   // FORK: R4-182 (r4) -- the name the game shows
            if (HighLogic.CurrentGame != null && HighLogic.CurrentGame.Mode == Game.Modes.SANDBOX) o.Add("note", "sandbox save: science points are not tracked");
            // FORK: R4-436 (r5) -- the craft's labs: data, science, whether they can work
            List<object> labs = ScienceLab.Labs(v);
            if (labs != null) o.Add("labs", labs);
            float sendBonus = SendBonus(v, out bool _);  // FORK: R4-80 (r4)
            var list = new List<object>();
            foreach (ModuleScienceExperiment exp in Experiments(v, null))
            {
                var e = new JObj();
                e.Add("experiment", exp.experimentID);
                e.Add("title", Localizer.Format(exp.experiment.experimentTitle));
                e.Add("part", exp.part.partInfo.title);
                e.Add("part_id", exp.part.flightID);  // FORK: R4-60 (r4) -- for run/transmit/reset part=
                bool available = exp.experiment.IsAvailableWhile(situation, v.mainBody);
                string needs = UsageMissing(v, exp);  // FORK: R4-31 (r4) -- what stock's own button checks first (crew in the part, a scientist, control)
                string state = exp.Inoperable ? "inoperable (needs a scientist to restore)" : exp.GetScienceCount() > 0 ? "holding data" : exp.Deployed ? "used (reset to run again)" : needs != null ? "cannot run: " + needs : available ? "ready" : "cannot run in this situation";
                e.Add("state", state);
                if (OpenDoors(new List<Part> { exp.part }).Count > 0) e.Add("doors", "open: close them before entry (ksp_part_action)");  // FORK: R4-83 (r4)
                foreach (ScienceData d in exp.GetData()) e.Add("data", DataInfo(d, sendBonus));
                list.Add(e);
            }
            o.Add("experiments", list);
            var stored = new List<object>();
            foreach (Part p in v.parts)
                foreach (PartModule m in p.Modules)
                    if (m is ModuleScienceContainer c)
                        foreach (ScienceData d in c.GetData()) stored.Add(DataInfo(d, sendBonus).Add("stored_in", p.partInfo.title));
            if (stored.Count > 0) o.Add("stored_data", stored);
            IScienceDataTransmitter tx = ScienceUtil.GetBestTransmitter(v);
            o.Add("can_transmit", tx != null && tx.CanTransmit());
            JObj surveyInfo = BiomeSurvey.StatusInfo();   // FORK: R4-182 (r4)
            if (surveyInfo != null) o.Add("survey", surveyInfo);
            return o;
        }

        // FORK: R4-15 (r4) -- the sub-biome: "Shores" was given while the data was "...from Runway"
        /// <summary>
        /// The named spot the craft stands on (the launch pad, the runway, a KSC building: Vessel.landedAt), as an experiment's
        /// subject takes it in place of the biome when the biome counts (stock's OnScienceCompleteDelay: the EVA ladder's craft,
        /// Vessel.GetLandedAtString, e.g. mysteryGoo@KerbinSrfLandedLaunchPad); null where there is none.
        /// </summary>
        internal static string SubBiome(Vessel v)   // FORK: R4-182 (r4) -- internal, for BiomeSurvey
        {
            try
            {
                Vessel at = v.EVALadderVessel;
                if (at == null || string.IsNullOrEmpty(at.landedAt)) return null;
                string sub = Vessel.GetLandedAtString(at.landedAt);
                return string.IsNullOrEmpty(sub) ? null : sub;
            }
            catch (Exception) { return null; }
        }

        // FORK: R4-31 (r4)
        /// <summary>
        /// Null when the experiment's own usage needs are met here (stock's check before it runs one:
        /// ScienceUtil.RequiredUsageInternalAvailable with the module's usageReqMaskInternal); otherwise what is missing,
        /// in words ("needs a kerbal aboard the Mk1 Command Pod").
        /// </summary>
        internal static string UsageMissing(Vessel v, ModuleScienceExperiment exp)
        {
            var req = (ExperimentUsageReqs)exp.usageReqMaskInternal;
            string message = "";
            bool ok;
            try { ok = ScienceUtil.RequiredUsageInternalAvailable(v, exp.part, req, exp.experiment, ref message); }
            catch (Exception ex) { BridgeHost.LogWarn("science usage check: " + ex.Message); return null; }
            if (ok) return null;
            int mask = exp.usageReqMaskInternal;
            if (mask < 0) return "cannot be run from inside the craft (only by a kerbal on EVA, or not at all)";
            if ((mask & (int)ExperimentUsageReqs.CrewInPart) != 0 && exp.part.protoModuleCrew.Count == 0) return "needs a kerbal aboard the " + exp.part.partInfo.title;
            if ((mask & (int)ExperimentUsageReqs.ScientistCrew) != 0) return "needs a scientist aboard";
            if ((mask & (int)ExperimentUsageReqs.CrewInVessel) != 0 && v.GetCrewCount() == 0) return "needs a kerbal aboard the craft";
            if ((mask & (int)ExperimentUsageReqs.VesselControl) != 0) return "needs control of the craft (a kerbal or a working probe core)";
            string said = System.Text.RegularExpressions.Regex.Replace(message ?? "", "<[^>]+>", "").Trim();
            return said.Length > 0 ? said : "its usage needs are not met here";
        }

        static IEnumerator Run(Call c)
        {
            Vessel v = FlightApi.Active();
            string filter = c.Args.Str("experiment");
            string partSelector = c.Args.Str("part");  // FORK: R4-60 (r4)
            bool every = c.Args.Bool("all", false);
            var kindsRun = new HashSet<string>();
            ExperimentSituations situation = ScienceUtil.GetExperimentSituation(v);
            if (gatherData == null) gatherData = typeof(ModuleScienceExperiment).GetMethod("gatherData", BindingFlags.NonPublic | BindingFlags.Instance);

            var ran = new List<object>();
            var ranParts = new List<Part>();  // FORK: R4-83 (r4)
            var skipped = new List<object>();
            var ranModules = every ? new List<ModuleScienceExperiment>() : null;   // FORK: R4-197 (r4)
            RunMatching(v, filter, partSelector, every, situation, kindsRun, ran, ranParts, skipped, ranModules);   // FORK: R4-154 (r4) -- the loop shared with science_on_touch
            if (ran.Count == 0 && skipped.Count == 0) throw new ApiException(!string.IsNullOrEmpty(partSelector) ? "No experiment on the part(s) '" + partSelector + "'" + (string.IsNullOrEmpty(filter) ? "" : " matches '" + filter + "'") + "." :
                string.IsNullOrEmpty(filter) ? "This vessel carries no science experiments." : "No experiment matches '" + filter + "'.");
            yield return new WaitSec(1.5f);
            FinishRun(v, ran, ranParts, skipped, c, SpentCopies(ranModules));
        }

        /// <summary>FORK: R4-197 (r4) -- all=true: the experiments of which more than one copy ran, or null. all=true was read as "every
        /// experiment" (the default already runs every kind) and used both Science Jr. and both Goo at the first of two sites.</summary>
        static string SpentCopies(List<ModuleScienceExperiment> ranModules)
        {
            if (ranModules == null) return null;
            var count = new Dictionary<string, int>();
            var title = new Dictionary<string, string>();
            foreach (ModuleScienceExperiment m in ranModules)
            {
                count[m.experimentID] = count.TryGetValue(m.experimentID, out int k) ? k + 1 : 1;
                title[m.experimentID] = Localizer.Format(m.experiment.experimentTitle);
            }
            var twice = new List<string>();
            foreach (KeyValuePair<string, int> kv in count) if (kv.Value > 1) twice.Add(kv.Value + " x " + title[kv.Key]);
            if (twice.Count == 0) return null;
            return "all=true ran every copy: " + string.Join(", ", twice.ToArray()) + ". The second copies hold this place's result again (little new science), " +
                "and a single-use part (Science Jr., Mystery Goo) is now used up for another site. Without all=true a run uses one copy of each and keeps the spares.";
        }

        /// <summary>FORK: R4-154 (r4) -- Run's loop: each matching experiment run now (gatherData: the situation is read as it starts).</summary>
        static void RunMatching(Vessel v, string filter, string partSelector, bool every, ExperimentSituations situation, HashSet<string> kindsRun,
            List<object> ran, List<Part> ranParts, List<object> skipped, List<ModuleScienceExperiment> ranModules)
        {
            if (gatherData == null) gatherData = typeof(ModuleScienceExperiment).GetMethod("gatherData", BindingFlags.NonPublic | BindingFlags.Instance);
            foreach (ModuleScienceExperiment exp in new List<ModuleScienceExperiment>(Experiments(v, filter, partSelector)))
            {
                string title = Localizer.Format(exp.experiment.experimentTitle);
                // FORK: R4-60 (r4) -- a second copy of an experiment here gives the same result again: one of each unless all=true (a craft
                // with three barometers for three places fired all three at the first)
                if (!every && kindsRun.Contains(exp.experimentID)) { skipped.Add(title + " [" + exp.part.flightID + "]: another copy ran just now (all=true runs every copy)"); continue; }
                if (exp.Inoperable) { skipped.Add(title + ": inoperable"); continue; }
                if (exp.GetScienceCount() > 0) { skipped.Add(title + ": already holds data"); continue; }
                if (exp.Deployed && !exp.IsRerunnable()) { skipped.Add(title + ": already used"); continue; }
                if (!exp.experiment.IsAvailableWhile(situation, v.mainBody)) { skipped.Add(title + ": not possible while " + situation); continue; }
                // FORK: R4-31 (r4) -- gatherData skips the usage check stock's DeployExperiment makes first: an uncrewed Mk1 pod ran a Crew Report (r3 test-11)
                string needs = UsageMissing(v, exp);
                if (needs != null) { skipped.Add(title + ": " + needs); continue; }
                // gatherData(false) is the stock routine without the results window.
                if (gatherData != null) exp.StartCoroutine((IEnumerator)gatherData.Invoke(exp, new object[] { false }));
                else exp.DeployExperiment();
                ran.Add(title + " [" + exp.part.flightID + "]");  // FORK: R4-60 (r4) -- which part ran it
                if (!ranParts.Contains(exp.part)) ranParts.Add(exp.part);
                ranModules?.Add(exp);
                kindsRun.Add(exp.experimentID);
            }
        }

        /// <summary>FORK: R4-182 (r4) -- one experiment run now, as Run does (the stock routine without the results window).</summary>
        internal static void StartRun(ModuleScienceExperiment exp)
        {
            if (gatherData == null) gatherData = typeof(ModuleScienceExperiment).GetMethod("gatherData", BindingFlags.NonPublic | BindingFlags.Instance);
            if (gatherData != null) exp.StartCoroutine((IEnumerator)gatherData.Invoke(exp, new object[] { false }));
            else exp.DeployExperiment();
        }

        static void FinishRun(Vessel v, List<object> ran, List<Part> ranParts, List<object> skipped, Call c, string copiesNote = null)
        {
            // FORK: R4-80 (r4) -- the transmit bonus the game's own run gives (with an antenna aboard: its signal now; without one it
            // is filled when the data is sent)
            float bonusNow = SendBonus(v, out bool antennaAboard);
            if (antennaAboard)
                foreach (Part rp in ranParts) foreach (PartModule m in rp.Modules) if (m is ModuleScienceExperiment re) FillBonus(re.GetData(), bonusNow);
            host.Note("ran " + ran.Count + " experiment(s)");
            var o = new JObj().Add("ran", ran);
            if (skipped.Count > 0) o.Add("skipped", skipped);
            if (copiesNote != null) o.Add("copies_note", copiesNote);   // FORK: R4-197 (r4)
            // FORK: R4-83 (r4) -- a run opens doors (Science Jr.) and leaves them open while the part holds data: an open bay on
            // entry lost the Science Jr. and the chute (a probe's entry test); its part menu has the event that closes it
            var open = OpenDoors(ranParts);
            if (open.Count > 0) o.Add("doors_left_open", open).Add("doors_note", "Open doors add drag and take heat on entry. Close them before entry with ksp_part_action (the data stays aboard).");
            o.Add("now", Status(v));
            c.Result = o;
        }

        // ---------------------------------------------------------------- FORK: R4-154 (r4) -- science at the first landed contact
        // ksp_land science_on_touch: the named experiments run in the first physics step the craft is LANDED or SPLASHED (a reading
        // counts landed even with the craft lying down, but a bounce or a slide loses the moment: one run 3 s after touchdown read
        // InSpaceLow after a bounce). The experiment takes its situation as it starts; the data is read 2.5 s later.

        static Guid touchVessel = Guid.Empty;
        static List<string> touchWanted;
        static object touchProgram, touchDoneProgram;
        static string touchText;
        static List<ModuleScienceExperiment> touchRan;
        static float touchCollectAt = -1f;

        /// <summary>Armed for the landing program just started; the names that match nothing aboard, or null.</summary>
        public static string ArmTouch(Vessel v, List<string> names, object program)
        {
            var missing = new List<string>();
            foreach (string n in names)
            {
                bool any = false;
                foreach (ModuleScienceExperiment _ in Experiments(v, n)) { any = true; break; }
                if (!any) missing.Add(n);
            }
            touchVessel = v.id; touchWanted = names; touchProgram = program;
            touchDoneProgram = null; touchText = null; touchRan = null; touchCollectAt = -1f;
            return missing.Count > 0 ? "no experiment aboard matches " + string.Join(", ", missing.ToArray()) : null;
        }

        /// <summary>For the program's result as it ends: what the run at touchdown did, or null.</summary>
        public static string TouchSummary(object program)
        {
            if (program == null) return null;
            if (touchVessel != Guid.Empty && program == touchProgram) TouchEnd("not run: the landing ended before the craft touched down");
            return program == touchDoneProgram ? touchText : null;
        }

        static void TouchEnd(string text)
        {
            touchText = "science on touch: " + text;
            touchDoneProgram = touchProgram;
            touchVessel = Guid.Empty; touchProgram = null; touchWanted = null;
            Autopilot.I.Log.Add(touchText, true);
            host?.Note(touchText);
        }

        /// <summary>Every physics step, from the host.</summary>
        public static void PhysicsTick()
        {
            BiomeSurvey.PhysicsTick();   // FORK: R4-182 (r4)
            if (touchCollectAt > 0f && Time.realtimeSinceStartup >= touchCollectAt) CollectTouch();
            if (touchVessel == Guid.Empty) return;
            if (HighLogic.LoadedScene != GameScenes.FLIGHT) { TouchEnd("not run: the flight was left before touchdown"); return; }
            Vessel v = FlightGlobals.ActiveVessel;
            if (v == null) return;
            if (v.id != touchVessel) { TouchEnd("not run: the game flies another craft"); return; }
            if (Autopilot.I.Program != touchProgram) { TouchEnd("not run: the landing ended before the craft touched down"); return; }
            if (v.situation != Vessel.Situations.LANDED && v.situation != Vessel.Situations.SPLASHED) return;
            ExperimentSituations sit = ScienceUtil.GetExperimentSituation(v);
            var ran = new List<object>(); var parts = new List<Part>(); var skipped = new List<object>(); var modules = new List<ModuleScienceExperiment>();
            var kinds = new HashSet<string>();
            foreach (string n in touchWanted) RunMatching(v, n, null, false, sit, kinds, ran, parts, skipped, modules);
            string biome = null;
            try { biome = ScienceUtil.GetBiomedisplayName(v.mainBody, ScienceUtil.GetExperimentBiome(v.mainBody, v.latitude, v.longitude)); } catch (Exception) { }
            string text = "at the first " + (v.situation == Vessel.Situations.SPLASHED ? "splash" : "ground contact") + " (" + sit + (biome != null ? ", " + biome : "") + ")"
                + (ran.Count > 0 ? " ran " + Join(ran) : " ran nothing") + (skipped.Count > 0 ? "; not run: " + Join(skipped) : "");
            touchRan = modules;
            if (modules.Count > 0) touchCollectAt = Time.realtimeSinceStartup + 2.5f;
            TouchEnd(text);
        }

        static void CollectTouch()
        {
            touchCollectAt = -1f;
            if (touchRan == null) return;
            var got = new List<object>();
            foreach (ModuleScienceExperiment exp in touchRan)
            {
                if (exp == null) continue;
                ScienceData[] data = exp.GetData();
                if (data != null && data.Length > 0) foreach (ScienceData d in data) got.Add(d.title);
                else got.Add(Localizer.Format(exp.experiment.experimentTitle) + ": no data yet");
            }
            touchRan = null;
            if (got.Count == 0) return;
            string line = "data: " + Join(got);
            if (touchText != null) touchText += "; " + line;
            Autopilot.I.Log.Add("science on touch, " + line, true);
        }

        static string Join(List<object> items)
        {
            var s = new List<string>();
            foreach (object o in items) s.Add(Convert.ToString(o));
            return string.Join(", ", s.ToArray());
        }

        /// <summary>FORK: R4-83 (r4) -- parts among these whose animated doors or covers are open or opening (the animation's position
        /// above 0: stock parts start closed), as "part [id]: 'event that closes them'".</summary>
        static List<object> OpenDoors(List<Part> parts)
        {
            var open = new List<object>();
            foreach (Part p in parts)
                foreach (PartModule m in p.Modules)
                    if (m is ModuleAnimateGeneric g && g.GetScalar > 0.05f)
                        open.Add(p.partInfo.title + " [" + p.flightID + "]: '" + Localizer.Format(g.endEventGUIName ?? "") + "'");
            return open;
        }

        static object Transmit(Args a)
        {
            Vessel v = FlightApi.Active();
            IScienceDataTransmitter tx = ScienceUtil.GetBestTransmitter(v);
            if (tx == null) throw new ApiException("This vessel has no antenna that can transmit science.");
            if (!tx.CanTransmit()) throw new ApiException("The antenna cannot transmit right now (no connection to Kerbin, or not enough electric charge).");
            string filter = a.Str("experiment"), partSelector = a.Str("part");  // FORK: R4-60 (r4)
            var queue = new List<ScienceData>();
            // FORK: R4-81 (r4) -- the charge the antenna needs for all of it, checked before any data is taken out of its part: a
            // transmission that ran the battery flat lost the data with no credit and no word (runway test, 16-S on a Mk1 pod)
            if (tx is ModuleDataTransmitter mdt && mdt.packetSize > 0f)
            {
                double mits = 0;
                foreach (ModuleScienceExperiment exp in Experiments(v, filter, partSelector)) foreach (ScienceData d in exp.GetData()) mits += d.dataAmount;
                if (string.IsNullOrEmpty(filter) && string.IsNullOrEmpty(partSelector))
                    foreach (Part p in v.parts) foreach (PartModule m in p.Modules) if (m is ModuleScienceContainer box) foreach (ScienceData d in box.GetData()) mits += d.dataAmount;
                double need = Math.Ceiling(mits / mdt.packetSize) * mdt.packetResourceCost, have = 0;
                foreach (Part p in v.parts) if (p.Resources.Contains("ElectricCharge")) have += p.Resources["ElectricCharge"].amount;
                if (mits > 0 && need > have * 0.95)
                    throw new ApiException("Not enough electric charge to transmit: " + Math.Round(mits, 1) + " Mits need about " + Math.Round(need, 1) + " EC with the " + mdt.part.partInfo.title
                        + ", and the craft has " + Math.Round(have, 1) + " EC. Nothing was sent and the data stays where it is: charge the batteries (solar panels toward the sun) or carry the data home.");
            }
            // FORK: R4-80 (r4) -- sent the way the game's own results dialog sends it: marked as sent by the player ("triggered"), handed
            // to the antenna, and only then taken out of its part. Dumped first and unmarked, a whole transmission (36 EC, to the end)
            // was credited nothing (test-12, and offline on the runway)
            var from = new List<KeyValuePair<IScienceDataContainer, ScienceData>>();
            foreach (ModuleScienceExperiment exp in Experiments(v, filter, partSelector))
                foreach (ScienceData d in exp.GetData()) { queue.Add(d); from.Add(new KeyValuePair<IScienceDataContainer, ScienceData>(exp, d)); }
            if (string.IsNullOrEmpty(filter) && string.IsNullOrEmpty(partSelector))
                foreach (Part p in v.parts)
                    foreach (PartModule m in p.Modules)
                        if (m is ModuleScienceContainer c)
                            foreach (ScienceData d in c.GetData()) { queue.Add(d); from.Add(new KeyValuePair<IScienceDataContainer, ScienceData>(c, d)); }
            if (queue.Count == 0) throw new ApiException("There is no science data aboard to transmit.");
            var titles = new List<object>();
            foreach (ScienceData d in queue) titles.Add(d.title);
            // FORK: R4-80 (r4) -- a bonus the game left 0 (every result the bridge ran before this fix, saves included) is filled from
            // the signal now, as the game's run would have
            int filled = FillBonus(queue, SendBonus(v, out bool _));
            if (filled > 0) BridgeHost.Log("science: transmit bonus filled in for " + filled + " result(s) the game had left at 0");
            var o = new JObj().Add("transmitting", titles);
            // FORK: R4-80 (r4) -- sent the way the antenna's own "Transmit Data" sends it after its warning ("Transmit All": the protected
            // onStartTransmission with the parts that hold the data), for everything aboard or only the parts asked for. StartTransmission
            // stopped on that warning dialog; a list handed to TransmitData ran the antenna to the end and the data was lost with no R&D
            // entry. Without that routine nothing is sent.
            var parts = new List<IScienceDataContainer>();
            foreach (var kv in from) if (!parts.Contains(kv.Key)) parts.Add(kv.Key);
            string how = SendByAntenna(tx as ModuleDataTransmitter, parts);
            if (how == null) throw new ApiException("This antenna cannot be made to send the data the game's way, so nothing was sent (the data stays aboard): carry it home, or press the antenna's own Transmit Data (ksp_part_action).");
            o.Add("via", how);
            host.Note("transmitting " + queue.Count + " science result(s)");
            return o;
        }

        /// <summary>FORK: R4-80 (r4) -- the antenna's own send routine for these parts (onStartTransmission, else queueVesselData, by
        /// reflection: both protected), its list built in the type the routine takes; what was used, or null when neither could be called.</summary>
        static string SendByAntenna(ModuleDataTransmitter antenna, List<IScienceDataContainer> parts)
        {
            if (antenna == null) return null;
            foreach (string name in new[] { "onStartTransmission", "queueVesselData" })
            {
                MethodInfo mi = typeof(ModuleDataTransmitter).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance);
                if (mi == null) continue;
                ParameterInfo[] ps = mi.GetParameters();
                if (ps.Length != 1) continue;
                Type listType = ps[0].ParameterType;
                if (!listType.IsGenericType || listType.GetGenericArguments().Length != 1) continue;
                Type item = listType.GetGenericArguments()[0];
                var list = Activator.CreateInstance(listType) as IList;
                if (list == null) continue;
                foreach (IScienceDataContainer c in parts) if (item.IsInstanceOfType(c)) list.Add(c);
                if (list.Count != parts.Count) { BridgeHost.LogWarn("science: " + name + " takes " + item.Name + ": " + (parts.Count - list.Count) + " part(s) do not fit"); continue; }
                try { mi.Invoke(antenna, new object[] { list }); }
                catch (Exception ex) { BridgeHost.LogWarn("science: " + name + ": " + (ex.InnerException ?? ex).Message); return null; }
                BridgeHost.Log("science: sent by " + antenna.part.partInfo.title + "." + name + " (" + list.Count + " part(s))");
                return antenna.part.partInfo.title + ": Transmit Data";
            }
            return null;
        }

        static object Reset(Args a)
        {
            Vessel v = FlightApi.Active();
            int count = 0;
            var kept = new List<object>();
            foreach (ModuleScienceExperiment exp in Experiments(v, a.Str("experiment"), a.Str("part")))  // FORK: R4-60 (r4) -- part
            {
                if (!exp.Deployed && exp.GetScienceCount() == 0) continue;
                if (!exp.resettable || exp.Inoperable) continue;
                // FORK: R4-218 (r4) -- a kerbal's own results are never reset. On EVA the flown craft is the kerbal, so a reset meant
                // for the craft's experiments reset his EVA report and surface sample and threw their data away (lost at two biomes
                // of a crewed Minmus rehearsal). Boarding moves his results into the craft and frees his experiments.
                if (exp.GetScienceCount() > 0 && exp.part != null && exp.part.FindModuleImplementing<KerbalEVA>() != null)
                {
                    var k = new JObj().Add("kerbal", exp.part.vessel != null ? exp.part.vessel.vesselName : exp.part.partInfo.title)
                        .Add("experiment", Localizer.Format(exp.experiment.experimentTitle));
                    ScienceData[] held = exp.GetData();
                    if (held != null && held.Length > 0) k.Add("subject", held[0].title);
                    kept.Add(k);
                    continue;
                }
                exp.ResetExperiment();
                count++;
            }
            var o = new JObj().Add("reset", count);
            // FORK: R4-219 (r4) -- an inoperable one (used Goo, Science Jr.) is not reset here: said, with the way that works
            int broken = 0;
            foreach (ModuleScienceExperiment exp in Experiments(v, a.Str("experiment"), a.Str("part"))) if (exp.Inoperable) broken++;
            if (broken > 0)
                o.Add("inoperable", broken).Add("inoperable_note", "an inoperable experiment (a used Goo canister or Science Jr.) is restored by a scientist " +
                    "on EVA beside it (ksp_science action=restore, flying the kerbal), or in the lab, or by recovering the craft");
            if (kept.Count > 0)
                o.Add("kept", kept).Add("kept_note", "a kerbal's results are never reset here (that would throw them away): board the craft with them " +
                    "(they go into its storage and his experiments are free again), or transmit them first (ksp_science transmit); " +
                    "to reset the craft's own experiments, fly the craft (not the kerbal)");
            return o;
        }

        // FORK: R4-219 (r4) -- the game's Restore (an EVA scientist within the part's reach) as a tool: reset skips an inoperable
        // experiment, and ksp_part_action reaches only the flown craft's parts, so a used Goo canister or Science Jr. could not be made
        // ready again in a crewed flight. The nearest inoperable experiment of another loaded craft (or the one part/experiment name);
        // out of reach: refused with the distance; then the game's own event, and its state read back.
        static object Restore(Args a)
        {
            Vessel k = FlightApi.Active();
            if (k == null || !k.isEVA)
                throw new ApiException("Restore is done by a scientist on EVA beside the craft: fly the kerbal (ksp_eva), within reach of the experiment.");
            ProtoCrewMember who = k.GetVesselCrew().Count > 0 ? k.GetVesselCrew()[0] : null;
            string trait = who != null && who.experienceTrait != null ? who.experienceTrait.TypeName : (who != null ? who.trait : "");
            if (!string.Equals(trait, "Scientist", StringComparison.OrdinalIgnoreCase))
                throw new ApiException((who != null ? who.name : k.vesselName) + " is " + (string.IsNullOrEmpty(trait) ? "not a scientist" : "a " + trait) +
                    ": only a scientist restores an experiment on EVA (or recover the craft, or use a science lab).");
            Vector3d at = k.GetWorldPos3D();
            ModuleScienceExperiment best = null;
            double bestD = double.MaxValue;
            var seen = new List<object>();
            foreach (Vessel o in FlightGlobals.VesselsLoaded)
            {
                if (o == null || o == k || o.isEVA) continue;
                foreach (ModuleScienceExperiment exp in Experiments(o, a.Str("experiment"), a.Str("part")))
                {
                    if (!exp.Inoperable) continue;
                    double d = Vector3d.Distance(at, exp.part.transform.position);
                    seen.Add(new JObj().Add("craft", o.vesselName).Add("part", exp.part.partInfo.title).Add("part_id", exp.part.flightID)
                        .Add("experiment", Localizer.Format(exp.experiment.experimentTitle)).Add("distance_m", Math.Round(d, 1)).Add("reach_m", Math.Round(exp.interactionRange, 1)));
                    if (d < bestD) { bestD = d; best = exp; }
                }
            }
            if (best == null)
                throw new ApiException("No inoperable experiment" + (a.Has("part") || a.Has("experiment") ? " matching that" : "") +
                    " on a craft near " + k.vesselName + " (only craft within the game's loading range count).");
            string title = best.part.partInfo.title, exTitle = Localizer.Format(best.experiment.experimentTitle);
            if (!best.resettableOnEVA)
                throw new ApiException(title + " (" + exTitle + ") cannot be restored on EVA (the game's rule for this part): use a science lab or recover the craft.");
            if (bestD > best.interactionRange)
                throw new ApiException(title + " (" + exTitle + ") on " + best.vessel.vesselName + " is " + Math.Round(bestD, 1) + " m from " + k.vesselName +
                    "; the game lets a kerbal restore it within " + Math.Round(best.interactionRange, 1) + " m: move closer (ksp_eva), then try again.");
            best.CleanUpExperimentExternal();
            bool ok = !best.Inoperable;
            BridgeHost.Log("science: restore " + title + " (" + exTitle + ") by " + k.vesselName + " at " + Math.Round(bestD, 1) + " m: " + (ok ? "done" : "still inoperable"));
            var r = new JObj().Add("restored", ok).Add("craft", best.vessel.vesselName).Add("part", title).Add("part_id", best.part.flightID)
                .Add("experiment", exTitle).Add("distance_m", Math.Round(bestD, 1)).Add("reach_m", Math.Round(best.interactionRange, 1));
            if (!ok) r.Add("note", "the game did not restore it (its own rule, e.g. the scientist's level): see its screen message (ksp_screenshot)");
            if (seen.Count > 1) r.Add("others", seen);
            return r;
        }
    }
}
