using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using KSP.Localization;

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
        }

        // FORK: R4-60 (r4) -- partSelector: only the parts it names (an id from vessel_parts or ksp_science status, or a name)
        static IEnumerable<ModuleScienceExperiment> Experiments(Vessel v, string filter, string partSelector = null)
        {
            List<Part> parts = string.IsNullOrEmpty(partSelector) ? v.parts : PartApi.Select(v.parts, partSelector);
            foreach (Part p in parts)
                foreach (PartModule m in p.Modules)
                {
                    if (!(m is ModuleScienceExperiment exp) || exp.experiment == null) continue;
                    if (!string.IsNullOrEmpty(filter) &&
                        exp.experimentID.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0 &&
                        Localizer.Format(exp.experiment.experimentTitle).IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0 &&
                        p.partInfo.title.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0) continue;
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
        static float SendBonus(Vessel v, out bool antenna)
        {
            IScienceDataTransmitter tx = ScienceUtil.GetBestTransmitter(v);
            antenna = tx != null;
            if (!(tx is ModuleDataTransmitter mdt) || !CommNet.CommNetScenario.CommNetEnabled) return 1f;
            try { double m = mdt.EvaluateScienceMultiplier(mdt.GetVesselSignalStrength()); return m > 0 ? (float)m : 0f; }
            catch (Exception ex) { BridgeHost.LogWarn("science: transmit multiplier: " + ex.Message); return 1f; }
        }

        /// <summary>FORK: R4-80 (r4) -- fills a bonus the game left 0; how many it filled.</summary>
        static int FillBonus(IEnumerable<ScienceData> data, float bonus)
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
            if (HighLogic.CurrentGame != null && HighLogic.CurrentGame.Mode == Game.Modes.SANDBOX) o.Add("note", "sandbox save: science points are not tracked");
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
            return o;
        }

        // FORK: R4-15 (r4) -- the sub-biome: "Shores" was given while the data was "...from Runway"
        /// <summary>
        /// The named spot the craft stands on (the launch pad, the runway, a KSC building: Vessel.landedAt), as an experiment's
        /// subject takes it in place of the biome when the biome counts (stock's OnScienceCompleteDelay: the EVA ladder's craft,
        /// Vessel.GetLandedAtString, e.g. mysteryGoo@KerbinSrfLandedLaunchPad); null where there is none.
        /// </summary>
        static string SubBiome(Vessel v)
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
        static string UsageMissing(Vessel v, ModuleScienceExperiment exp)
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
                kindsRun.Add(exp.experimentID);
            }
            if (ran.Count == 0 && skipped.Count == 0) throw new ApiException(!string.IsNullOrEmpty(partSelector) ? "No experiment on the part(s) '" + partSelector + "'" + (string.IsNullOrEmpty(filter) ? "" : " matches '" + filter + "'") + "." :
                string.IsNullOrEmpty(filter) ? "This vessel carries no science experiments." : "No experiment matches '" + filter + "'.");
            yield return new WaitSec(1.5f);
            // FORK: R4-80 (r4) -- the transmit bonus the game's own run gives (with an antenna aboard: its signal now; without one it
            // is filled when the data is sent)
            float bonusNow = SendBonus(v, out bool antennaAboard);
            if (antennaAboard)
                foreach (Part rp in ranParts) foreach (PartModule m in rp.Modules) if (m is ModuleScienceExperiment re) FillBonus(re.GetData(), bonusNow);
            host.Note("ran " + ran.Count + " experiment(s)");
            var o = new JObj().Add("ran", ran);
            if (skipped.Count > 0) o.Add("skipped", skipped);
            // FORK: R4-83 (r4) -- a run opens doors (Science Jr.) and leaves them open while the part holds data: an open bay on
            // entry lost the Science Jr. and the chute (a probe's entry test); its part menu has the event that closes it
            var open = OpenDoors(ranParts);
            if (open.Count > 0) o.Add("doors_left_open", open).Add("doors_note", "Open doors add drag and take heat on entry. Close them before entry with ksp_part_action (the data stays aboard).");
            o.Add("now", Status(v));
            c.Result = o;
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
            if (string.IsNullOrEmpty(filter) && string.IsNullOrEmpty(partSelector) && tx is ModuleDataTransmitter antenna)
            {
                // FORK: R4-80 (r4) -- everything aboard goes by the antenna's own "Transmit Data" event, the path that reached R&D
                // (handing the list to TransmitData ran the antenna to the end without an R&D entry)
                antenna.StartTransmission();
                o.Add("via", antenna.part.partInfo.title + ": Transmit Data");
            }
            else
            {
                foreach (ScienceData d in queue) d.triggered = true;
                tx.TransmitData(queue);
                foreach (var kv in from) kv.Key.DumpData(kv.Value);
            }
            host.Note("transmitting " + queue.Count + " science result(s)");
            return o;
        }

        static object Reset(Args a)
        {
            Vessel v = FlightApi.Active();
            int count = 0;
            foreach (ModuleScienceExperiment exp in Experiments(v, a.Str("experiment"), a.Str("part")))  // FORK: R4-60 (r4) -- part
            {
                if (!exp.Deployed && exp.GetScienceCount() == 0) continue;
                if (!exp.resettable || exp.Inoperable) continue;
                exp.ResetExperiment();
                count++;
            }
            return new JObj().Add("reset", count);
        }
    }
}
