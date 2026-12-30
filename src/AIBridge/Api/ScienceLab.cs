//=====================================================================================\
// Project: KSP AI Bridge (fork)
//    Repo: ksp-ai-bridge
//    File: src/AIBridge/Api/ScienceLab.cs
// Version: 1.0.0
// Changed: 2026-12-29 09:42:14 PM PST
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// Notes:
//   Handing a held science result to a Mobile Processing Lab for research (science_lab),
//   and the craft's labs in words (their data, science and whether they can work). A lab
//   makes science over time from DATA it has researched; the game hands a result to a lab
//   through a button in the result's own window, an icon with no text that no command
//   could press, so a lab could not be used at all. This does what that button does: the
//   game's own search for the lab that may take the result (ScienceLabSearch) and the
//   lab's own processing (ModuleScienceLab.ProcessData), so the game's rules hold: a lab
//   must be operational, takes each subject once, and has a limit to the data it stores.
//   A result that no lab takes is refused with the reason, and stays where it is.
//   FORK: R4-436 (r5)
//-------------------------------------------------------------------------------------/
using System;
using System.Collections;
using System.Collections.Generic;

namespace AIBridge.Api
{
    /// <summary>A science result handed to a lab for research, and the labs of the craft flown.</summary>
    public static class ScienceLab
    {
        public static void Register()
        {
            Rpc.Async("science_lab", "Hand held science results to a Mobile Processing Lab for research, as the lab button of a result's window does: the lab turns them into data, and Start Research turns data into science over time. params: {experiment, part} (the results to hand over: an experiment's name or id, a part; default every result aboard). A result no lab takes is refused with the reason and stays where it is.", Process);
        }

        static string Title(Part p) => p.partInfo.title + " [" + p.flightID + "]";

        /// <summary>One lab in words: what it holds and whether it can work.</summary>
        static JObj Describe(ModuleScienceLab lab)
        {
            var o = new JObj().Add("lab", Title(lab.part)).Add("operational", lab.IsOperational())
                .Add("data", Math.Round(lab.dataStored, 2)).Add("data_limit", Math.Round(lab.dataStorage, 0))
                .Add("science", Math.Round(lab.storedScience, 2)).Add("subjects_researched", lab.ExperimentData != null ? lab.ExperimentData.Count : 0)
                .Add("crew", lab.part.protoModuleCrew.Count);
            return o;
        }

        /// <summary>The labs of a craft for science status; null when it has none.</summary>
        internal static List<object> Labs(Vessel v)
        {
            List<ModuleScienceLab> labs = v.FindPartModulesImplementing<ModuleScienceLab>();
            if (labs.Count == 0) return null;
            var list = new List<object>();
            foreach (ModuleScienceLab lab in labs) list.Add(Describe(lab));
            return list;
        }

        /// <summary>Why no lab of the craft takes this result, in words.</summary>
        static string WhyNot(List<ModuleScienceLab> labs, ScienceData d)
        {
            var why = new List<string>();
            foreach (ModuleScienceLab lab in labs)
            {
                if (!lab.IsOperational()) why.Add(Title(lab.part) + " is not operational (it needs its crew aboard, " + lab.part.protoModuleCrew.Count + " there now, and electric charge)");
                else if (lab.ExperimentData != null && lab.ExperimentData.Contains(d.subjectID)) why.Add(Title(lab.part) + " has researched this subject already (a lab takes each subject once)");
                else if (lab.dataStored >= lab.dataStorage) why.Add(Title(lab.part) + " is full of data (" + Math.Round(lab.dataStored) + " of " + Math.Round(lab.dataStorage) + "): let Start Research work it down first");
                else why.Add(Title(lab.part) + " did not take it (the game gave no reason; its data " + Math.Round(lab.dataStored) + " of " + Math.Round(lab.dataStorage) + ": the result may be worth more data than the room left)");
            }
            return string.Join("; ", why.ToArray());
        }

        // FORK: R4-436 (r5) -- the lab value of a result. The game writes it into a result on its own run path (the one with the
        // results window); the bridge's run has no window and left it 0, and a lab given such a result took the subject for good and
        // stored NO data. Measured against the game's own button for a crew report (reference value times 1.25, rounded: in orbit of
        // the Mun 15 -> 19, landed on the Mun 20 -> 25, in orbit of Kerbin 5 -> 6 and 7.5 -> 9, in orbit of Minmus 12.5 -> 16;
        // landed on Kerbin 1.5 -> 0, a tenth on the home world's ground). So: the reference value of the data, times 1 + the lab's
        // context bonus when the result is of the world the craft is at, times the lab's home-world factor on the home world's
        // ground, rounded. A result of another world than the craft's was not measured: it gets no bonus here. The career's
        // science-gain setting was 1 in every measurement.
        /// <summary>The lab value the game's own run would write into this result, by the measured rule; 0 when it cannot be told.</summary>
        static float LabValue(Vessel v, ModuleScienceLab lab, ScienceData d)
        {
            ScienceSubject subject = ResearchAndDevelopment.GetSubjectByID(d.subjectID);
            if (subject == null) return 0f;
            float value = ResearchAndDevelopment.GetReferenceDataValue(d.dataAmount, subject);
            bool here = d.subjectID != null && d.subjectID.IndexOf("@" + v.mainBody.name, StringComparison.Ordinal) >= 0;
            if (here) value *= 1f + lab.ContextBonus;
            if (v.mainBody.isHomeWorld && v.LandedOrSplashed) value *= lab.homeworldMultiplier;
            return UnityEngine.Mathf.Round(value);
        }

        static IEnumerator Process(Call c)
        {
            Args a = c.Args;
            Vessel v = FlightApi.Active();
            List<ModuleScienceLab> labs = v.FindPartModulesImplementing<ModuleScienceLab>();
            if (labs.Count == 0) throw new ApiException("This craft has no Mobile Processing Lab. (Two docked craft are one craft: dock to the station that has the lab first.)");
            string filter = a.Str("experiment"), partSelector = a.Str("part");
            var held = new List<ScienceData>();
            foreach (ModuleScienceExperiment exp in ScienceApi.Experiments(v, filter, partSelector)) held.AddRange(exp.GetData());
            if (string.IsNullOrEmpty(filter) && string.IsNullOrEmpty(partSelector))
                foreach (Part p in v.parts)
                    foreach (PartModule m in p.Modules)
                        if (m is ModuleScienceContainer box) held.AddRange(box.GetData());
            if (held.Count == 0) throw new ApiException("No science result is held aboard to hand to the lab" + (string.IsNullOrEmpty(filter) && string.IsNullOrEmpty(partSelector) ? "" : " (for that experiment or part)") + ". Run an experiment first (ksp_science run).");

            var done = new List<object>();
            var refused = new List<object>();
            foreach (ScienceData d in held)
            {
                var search = new ScienceLabSearch(v, d);
                if (!search.NextLabForDataFound)
                {
                    refused.Add(new JObj().Add("result", d.title).Add("why", WhyNot(labs, d)));
                    continue;
                }
                ModuleScienceLab lab = search.NextLabForData;
                // (a result of the bridge's own run carries no lab value: filled in BEFORE the lab takes it; a result worth no data is
                // refused, since a lab takes each subject only once and would be left with nothing for it)
                bool filled = false;
                if (d.labValue <= 0f)
                {
                    float value = LabValue(v, lab, d);
                    if (value > 0f) { d.labValue = value; filled = true; }
                }
                if (d.labValue <= 0f)
                {
                    refused.Add(new JObj().Add("result", d.title).Add("why", "it is worth no research data here" + (v.mainBody.isHomeWorld && v.LandedOrSplashed
                        ? " (on the home world's ground a lab gives a tenth of a result's value, which rounds to nothing for this one)" : "")
                        + ". Not handed over: a lab takes each subject only once, and would hold nothing for it."));
                    continue;
                }
                if (lab.dataStored + d.labValue > lab.dataStorage)
                {
                    refused.Add(new JObj().Add("result", d.title).Add("why", Title(lab.part) + " has room for " + Math.Round(lab.dataStorage - lab.dataStored, 1) + " more data and this result is worth " + Math.Round(d.labValue, 1)
                        + ": let Start Research work the data down first. Not handed over."));
                    continue;
                }
                float before = lab.dataStored;
                yield return lab.StartCoroutine(lab.ProcessData(d));
                JObj one = new JObj().Add("result", d.title).Add("lab", Title(lab.part)).Add("data_added", Math.Round(lab.dataStored - before, 2)).Add("lab_data_now", Math.Round(lab.dataStored, 2));
                if (filled) one.Add("lab_value", "worked out by the bridge (" + Math.Round(d.labValue, 1) + "): the game writes it only on its own results window");
                done.Add(one);
            }
            if (done.Count > 0) BridgeHost.Instance?.Note("handed " + done.Count + " science result" + (done.Count == 1 ? "" : "s") + " to the lab for research");
            var o = new JObj().Add("researched", done);
            if (refused.Count > 0) o.Add("refused", refused);
            o.Add("labs", Labs(v));
            if (done.Count > 0) o.Add("next", "The lab makes science from its data only while it researches: ksp_part_action on the lab, 'Start Research' (it needs its scientists aboard and electric charge), then 'Transmit Science' when science has gathered. ksp_science status shows each lab's data and science.");
            c.Result = o;
        }
    }
}
// Change log:
// 2026-12-29 - 1.0.0: R4-436 (r5): new. science_lab, and the labs in science status.
//-------------------------------------------------------------------------------------/
