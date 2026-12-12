//=====================================================================================\
// Project: KSP AI Bridge (fork)
//    Repo: ksp-ai-bridge
//    File: src/AIBridge/Api/ScienceArchiveApi.cs
// Version: 1.1.1
// Changed: 2026-12-12 06:06:48 AM PST
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// Notes:
//   The science archive for the AI, read-only: what the career has collected, and what is
//   left, world by world, situation by situation (landed, splashed, flying low and high, in
//   space low and high) and biome by biome, with the experiments the player can run now.
//   The collected subjects are the R&D archive's own (ResearchAndDevelopment.GetSubjects);
//   the ones not yet collected are built as the game builds them (new ScienceSubject(...)),
//   never registered: the game's GetExperimentSubject adds an unknown subject to the save,
//   so it is not used. Values are the game's own (GetScienceValue, as recovered, times the
//   career's science multiplier): "next" is what the next result would bring, "left" what
//   the subject can still give over every repeat. An experiment counts as available when a
//   part that carries it is researched and bought (the kerbal's own always; EVA science
//   only with the EVA Science Kit bought, which the kerbal carries), the R&D
//   building's level allows it (ScienceExperiment.IsUnlocked: surface samples), and, for a
//   kerbal's, EVA is possible there (at a level-1 Astronaut Complex only on the home world's
//   surface, GameVariables.EVAIsPossible). Asteroid and comet samples are left out (they
//   depend on the object, not the world), as are Breaking Ground's deployed experiments
//   (they earn over time, from parts of another kind). The game's recovery science (a craft
//   brought home after it flew, orbited or landed somewhere) is counted in what a world has
//   given, and named apart.
//   FORK: cs13
//-------------------------------------------------------------------------------------/
using System;
using System.Collections.Generic;
using KSP.Localization;
using UnityEngine;

namespace AIBridge.Api
{
    /// <summary>The career's science: collected and left, per world, situation and biome. Changes nothing.</summary>
    public static class ScienceArchiveApi
    {
        static readonly ExperimentSituations[] Situations = {
            ExperimentSituations.SrfLanded, ExperimentSituations.SrfSplashed, ExperimentSituations.FlyingLow,
            ExperimentSituations.FlyingHigh, ExperimentSituations.InSpaceLow, ExperimentSituations.InSpaceHigh };

        public static void Register(BridgeHost host)
        {
            Rpc.Sync("science_archive", "The career's science archive: what has been collected and what is left, per world, situation (landed, splashed, flying low or high, in space low or high) and biome, with the experiments the player can run now (a researched part, the R&D building's level, EVA where it is possible). Values as recovered, times the career's science multiplier: next is what the next result brings, left what the subject can still give. Changes nothing. params: {body: one world in detail (default: a summary of every world), experiment: only this experiment (its id or a part of its title), all_experiments: also those not available yet}", Archive).AlwaysAllowed = true;
        }

        sealed class Experiment
        {
            public ScienceExperiment E;
            public bool Available, Kerbal;
            public string Kit, KitMissing;   // the part a kerbal must carry for it (the EVA Science Kit): bought, or not yet
            public readonly List<string> Parts = new List<string>();
            public readonly List<string> WhyNot = new List<string>();
        }

        sealed class Cell
        {
            public Experiment X;
            public ExperimentSituations Situation;
            public string Biome;   // display name; "" when the biome does not matter
            public double Collected, Left, Next;
            public bool Later;     // not possible now (EVA away from home before the Astronaut Complex allows it)
        }

        static object Archive(Args a)
        {
            if (HighLogic.CurrentGame == null || ResearchAndDevelopment.Instance == null || FlightGlobals.Bodies == null)
                throw new ApiException("No science here: the archive is kept in a career or science game.");
            string only = a.Str("body"), expQuery = a.Str("experiment");
            bool all = a.Bool("all_experiments", false);
            // FORK: R4-46 (r4) -- each situation's experiments and biomes, and the experiment list, only when asked
            bool detail = a.Bool("detail") || all || !string.IsNullOrEmpty(expQuery);
            CelestialBody body = null;
            if (!string.IsNullOrEmpty(only))
            {
                body = Places.Body(only);
                if (body == null) throw new ApiException("No world named '" + only + "'.");
            }

            List<Experiment> experiments = Experiments(all);
            if (!string.IsNullOrEmpty(expQuery))
            {
                experiments = experiments.FindAll(x => x.E.id.Equals(expQuery, StringComparison.OrdinalIgnoreCase)
                    || Title(x.E).IndexOf(expQuery, StringComparison.OrdinalIgnoreCase) >= 0);
                if (experiments.Count == 0) throw new ApiException("No experiment called '" + expQuery + "'.");
            }

            var collected = new Dictionary<string, ScienceSubject>();
            foreach (ScienceSubject s in ResearchAndDevelopment.GetSubjects()) if (s != null && s.id != null) collected[s.id] = s;
            float mult = Multiplier();
            bool evaUnlocked = GameVariables.Instance != null && GameVariables.Instance.UnlockedEVA(ScenarioUpgradeableFacilities.GetFacilityLevel(SpaceCenterFacility.AstronautComplex));

            HashSet<string> only_ids = null;
            if (!string.IsNullOrEmpty(expQuery)) { only_ids = new HashSet<string>(); foreach (Experiment x in experiments) only_ids.Add(x.E.id + "@"); }

            var reply = new JObj().Add("science", Math.Round(ResearchAndDevelopment.Instance.Science, 1));
            if (Math.Abs(mult - 1f) > 0.001f) reply.Add("science_multiplier", Math.Round(mult, 2));
            if (!evaUnlocked) reply.Add("eva", "at the Astronaut Complex's level a kerbal can leave the craft only landed or splashed down on " + Places.Name(FlightGlobals.GetHomeBody()) + ": EVA reports elsewhere wait for its upgrade");

            if (body != null)
            {
                reply.Add("body", Places.Name(body));
                Detail(reply, body, Cells(body, experiments, collected, mult, evaUnlocked), collected, only_ids, detail);
            }
            else
            {
                var worlds = new List<object>();
                foreach (CelestialBody b in FlightGlobals.Bodies)
                {
                    if (b == null) continue;
                    List<Cell> cells = Cells(b, experiments, collected, mult, evaUnlocked);
                    worlds.Add(Summary(b, cells, collected, only_ids));
                }
                reply.Add("worlds", worlds);
            }
            if (detail) reply.Add("experiments", ExperimentList(experiments, evaUnlocked));
            reply.Add("note", "Values as recovered; transmitting gives less (each experiment's own share). collected includes the game's recovery science (of_it_recovery: craft brought home after they flew, orbited or landed there), which is not counted in left. left_now counts what the experiments available now can still bring; left_later what waits for EVA away from home. Give body for one world's situations"
                + (detail ? " and biomes." : "; detail=true (or experiment) for each situation's experiments and biomes, and the list of experiments."));
            return reply;
        }

        // ------------------------------------------------------------------ the experiments

        static List<Experiment> Experiments(bool all)
        {
            var byId = new Dictionary<string, Experiment>();
            foreach (string id in ResearchAndDevelopment.GetExperimentIDs())
            {
                // (left out: asteroid and comet samples and Breaking Ground's surface features, which depend on the object; its
                // deployed experiments, which earn over time from parts of another kind; the craft's recovery, reported apart)
                if (id.StartsWith("asteroidSample", StringComparison.Ordinal) || id.StartsWith("cometSample", StringComparison.Ordinal) || id.StartsWith("ROCScience", StringComparison.Ordinal)
                    || id.StartsWith("deployed", StringComparison.Ordinal) || id == "recovery") continue;
                ScienceExperiment e = ResearchAndDevelopment.GetExperiment(id);
                if (e != null) byId[id] = new Experiment { E = e };
            }
            bool career = HighLogic.CurrentGame.Mode == Game.Modes.CAREER || HighLogic.CurrentGame.Mode == Game.Modes.SCIENCE_SANDBOX;
            var hasPart = new HashSet<string>();
            foreach (AvailablePart ap in PartLoader.LoadedPartsList)
            {
                if (ap == null || ap.partPrefab == null) continue;
                bool kerbal = ap.name.StartsWith("kerbalEVA", StringComparison.Ordinal);
                foreach (PartModule m in ap.partPrefab.Modules)
                {
                    var mse = m as ModuleScienceExperiment;
                    if (mse == null || string.IsNullOrEmpty(mse.experimentID) || !byId.TryGetValue(mse.experimentID, out Experiment x)) continue;
                    if (kerbal)
                    {
                        x.Kerbal = true;
                        if (!mse.requiresInventoryPart) { hasPart.Add(x.E.id); continue; }
                        // (EVA science: the kerbal carries a part for it in the inventory, the EVA Science Kit)
                        AvailablePart kit = PartLoader.getPartInfoByName(string.IsNullOrEmpty(mse.requiredInventoryPart) ? "evaScienceKit" : mse.requiredInventoryPart);
                        if (kit == null) continue;
                        if (!career || ResearchAndDevelopment.PartModelPurchased(kit)) { hasPart.Add(x.E.id); x.Kit = kit.title.Trim(); x.KitMissing = null; }
                        else if (x.Kit == null) x.KitMissing = kit.title.Trim();
                        continue;
                    }
                    bool owned = !career || ResearchAndDevelopment.PartModelPurchased(ap);
                    if (owned) { hasPart.Add(x.E.id); string t = (ap.title ?? ap.name).Trim(); if (x.Parts.Count < 3 && !x.Parts.Contains(t)) x.Parts.Add(t); }
                }
            }
            var list = new List<Experiment>();
            foreach (Experiment x in byId.Values)
            {
                if (!hasPart.Contains(x.E.id))
                    x.WhyNot.Add(x.KitMissing != null ? "a kerbal needs the " + x.KitMissing + " for it, researched and bought, carried in the inventory" : "no part carrying it is researched and bought");
                bool unlocked = true;
                try { unlocked = x.E.IsUnlocked(); } catch (Exception) { }
                if (!unlocked) x.WhyNot.Add("the R&D building's level does not allow it yet");
                x.Available = x.WhyNot.Count == 0;
                if (x.Available || all) list.Add(x);
            }
            list.Sort((p, q) => string.Compare(Title(p.E), Title(q.E), StringComparison.OrdinalIgnoreCase));
            return list;
        }

        static List<object> ExperimentList(List<Experiment> experiments, bool evaUnlocked)
        {
            var list = new List<object>();
            foreach (Experiment x in experiments)
            {
                var o = new JObj().Add("id", x.E.id).Add("title", Title(x.E)).Add("available", x.Available);
                if (x.Kerbal) o.Add("by", (evaUnlocked ? "a kerbal on EVA" : "a kerbal on EVA (for now only on the home world's surface)") + (x.Kit != null ? ", carrying the " + x.Kit : ""));
                else if (x.Parts.Count > 0) o.Add("parts", x.Parts);
                if (x.WhyNot.Count > 0) o.Add("why_not", x.WhyNot);
                list.Add(o);
            }
            return list;
        }

        // ------------------------------------------------------------------ the cells: a world, a situation, a biome, an experiment

        static List<Cell> Cells(CelestialBody body, List<Experiment> experiments, Dictionary<string, ScienceSubject> collected, float mult, bool evaUnlocked)
        {
            var cells = new List<Cell>();
            bool home = body == FlightGlobals.GetHomeBody();
            List<KeyValuePair<string, string>> biomes = Biomes(body, false), withMini = null;
            foreach (ExperimentSituations sit in Situations)
            {
                if (!Possible(body, sit)) continue;
                foreach (Experiment x in experiments)
                {
                    if (!x.Available) continue;
                    if (!x.E.IsAvailableWhile(sit, body)) continue;
                    bool later = x.Kerbal && !evaUnlocked && !(home && (sit == ExperimentSituations.SrfLanded || sit == ExperimentSituations.SrfSplashed));
                    if (x.E.BiomeIsRelevantWhile(sit))
                    {
                        List<KeyValuePair<string, string>> list = biomes;
                        if (sit == ExperimentSituations.SrfLanded) list = withMini ?? (withMini = Biomes(body, true));
                        foreach (KeyValuePair<string, string> biome in list) cells.Add(Make(x, sit, body, biome.Key, biome.Value, collected, mult, later));
                        if (list.Count > 0) continue;
                    }
                    cells.Add(Make(x, sit, body, "", "", collected, mult, later));   // (or a world with no biome map: the Sun)
                }
            }
            return cells;
        }

        static Cell Make(Experiment x, ExperimentSituations sit, CelestialBody body, string tag, string shown, Dictionary<string, ScienceSubject> collected, float mult, bool later)
        {
            // (the game's own id, as its ScienceSubject builds it: experiment@BodySituationBiome)
            string id = x.E.id + "@" + body.name + sit + tag.Replace(" ", "");
            ScienceSubject subject;
            if (!collected.TryGetValue(id, out subject)) subject = new ScienceSubject(x.E, sit, body, tag, shown);
            float amount = x.E.baseValue * x.E.dataScale;
            return new Cell
            {
                X = x, Situation = sit, Biome = shown, Later = later,
                Collected = subject.science * mult,
                Left = Math.Max(0f, subject.scienceCap - subject.science) * mult,
                Next = ResearchAndDevelopment.GetScienceValue(amount, subject, 1f) * mult,
            };
        }

        /// <summary>A world's biomes, as the game names them in a subject (no spaces) and shows them; with mini, also its mini-biomes (the space centre's buildings).</summary>
        static List<KeyValuePair<string, string>> Biomes(CelestialBody body, bool mini)
        {
            var list = new List<KeyValuePair<string, string>>();
            if (body.BiomeMap != null && body.BiomeMap.Attributes != null)
                foreach (CBAttributeMapSO.MapAttribute at in body.BiomeMap.Attributes)
                {
                    if (at == null || string.IsNullOrEmpty(at.name)) continue;
                    string tag = at.name.Replace(" ", "");
                    try { if (ScienceUtil.BiomeIsUnlisted(body, tag)) continue; } catch (Exception) { }
                    string shown = string.IsNullOrEmpty(at.displayname) ? at.name : Localizer.Format(at.displayname);
                    list.Add(new KeyValuePair<string, string>(tag, shown));
                }
            List<string> miniTags = mini ? ResearchAndDevelopment.GetMiniBiomeTags(body) : null;
            if (miniTags != null)
                foreach (string tag in miniTags)
                {
                    string shown = tag;
                    try { shown = ResearchAndDevelopment.GetMiniBiomedisplayNameByScienceID(tag, true); } catch (Exception) { }
                    list.Add(new KeyValuePair<string, string>(tag, string.IsNullOrEmpty(shown) ? tag : shown));
                }
            return list;
        }

        /// <summary>Whether a situation exists at a world at all: a surface to land on, an ocean, an atmosphere to fly in.</summary>
        static bool Possible(CelestialBody body, ExperimentSituations sit)
        {
            switch (sit)
            {
                case ExperimentSituations.SrfLanded: return body.hasSolidSurface;
                case ExperimentSituations.SrfSplashed: return body.ocean;
                case ExperimentSituations.FlyingLow:
                case ExperimentSituations.FlyingHigh: return body.atmosphere;
                default: return true;
            }
        }

        // ------------------------------------------------------------------ the replies

        static JObj Summary(CelestialBody body, List<Cell> cells, Dictionary<string, ScienceSubject> collected, HashSet<string> onlyIds)
        {
            double got = 0, recovery = 0, now = 0, later = 0;
            int subjects = 0;
            var recovered = new List<string>();
            string recoveryId = "recovery@" + body.name;
            foreach (ScienceSubject s in collected.Values)
            {
                if (!s.IsFromBody(body) || s.science <= 0) continue;
                if (onlyIds != null && !onlyIds.Contains(s.id.Substring(0, s.id.IndexOf('@') + 1))) continue;
                got += s.science; subjects++;
                // (the game's recovery science: a craft brought home after it flew, flew by, went suborbital, orbited or landed there)
                if (s.id.StartsWith(recoveryId, StringComparison.Ordinal)) { recovery += s.science; recovered.Add(s.id.Substring(recoveryId.Length)); }
            }
            got *= Multiplier();
            recovery *= Multiplier();
            var best = new List<Cell>();
            foreach (Cell c in cells)
            {
                if (c.Later) later += c.Left;
                else { now += c.Left; if (c.Next >= 0.5) best.Add(c); }
            }
            best.Sort((p, q) => q.Next.CompareTo(p.Next));
            var o = new JObj().Add("body", Places.Name(body)).Add("collected", Math.Round(got, 1));
            if (subjects > 0) o.Add("subjects_collected", subjects);
            if (recovered.Count > 0) o.Add("of_it_recovery", Math.Round(recovery, 1)).Add("recovered_after", recovered);
            o.Add("left_now", Math.Round(now, 1));
            if (later > 0.05) o.Add("left_later", Math.Round(later, 1));
            var top = new List<object>();
            for (int i = 0; i < best.Count && i < 3; i++) top.Add(Line(best[i]));
            if (top.Count > 0) o.Add("best_next", top);
            return o;
        }

        static void Detail(JObj reply, CelestialBody body, List<Cell> cells, Dictionary<string, ScienceSubject> collected, HashSet<string> onlyIds, bool detail)
        {
            JObj sum = Summary(body, cells, collected, onlyIds);
            reply.Add("collected", sum["collected"]);
            if (sum["of_it_recovery"] != null) reply.Add("of_it_recovery", sum["of_it_recovery"]).Add("recovered_after", sum["recovered_after"]);
            reply.Add("left_now", sum["left_now"]);
            if (sum["left_later"] != null) reply.Add("left_later", sum["left_later"]);
            CelestialBodyScienceParams sv = body.scienceValues;
            var heights = new JObj();
            if (body.atmosphere && sv != null) heights.Add("flying_low_below_m", Math.Round(sv.flyingAltitudeThreshold, 0)).Add("atmosphere_top_m", Math.Round(body.atmosphereDepth, 0));
            if (sv != null) heights.Add("in_space_low_below_m", Math.Round(sv.spaceAltitudeThreshold, 0));
            reply.Add("heights", heights);
            if (!detail)
            {
                // FORK: R4-46 (r4) -- one line a situation (what is left, the three best next results) unless detail
                var lines = new List<object>();
                foreach (ExperimentSituations sit in Situations)
                {
                    List<Cell> here = cells.FindAll(c => c.Situation == sit);
                    if (here.Count > 0) lines.Add(SituationLine(sit, here));
                }
                reply.Add("situations", lines);
                return;
            }

            var situations = new List<object>();
            foreach (ExperimentSituations sit in Situations)
            {
                List<Cell> here = cells.FindAll(c => c.Situation == sit);
                if (here.Count == 0) continue;
                var exps = new List<object>();
                var seen = new List<Experiment>();
                foreach (Cell c in here) if (!seen.Contains(c.X)) seen.Add(c.X);
                foreach (Experiment x in seen)
                {
                    List<Cell> mine = here.FindAll(c => c.X == x);
                    var o = new JObj().Add("experiment", Title(x.E));
                    if (mine[0].Later) o.Add("later", "needs EVA away from home: the Astronaut Complex's upgrade");
                    if (mine.Count == 1 && mine[0].Biome == "")
                        o.Add("collected", Math.Round(mine[0].Collected, 1)).Add("left", Math.Round(mine[0].Left, 1)).Add("next", Math.Round(mine[0].Next, 1));
                    else
                    {
                        double left = 0, got = 0;
                        int done = 0;
                        foreach (Cell c in mine) { left += c.Left; got += c.Collected; if (c.Left < 0.05) done++; }
                        o.Add("collected", Math.Round(got, 1)).Add("left", Math.Round(left, 1)).Add("biomes", mine.Count);
                        if (done > 0) o.Add("biomes_done", done);
                        // FORK: R4-109 (r4) -- the biomes done by name, not only their count
                        if (done > 0) o.Add("done_in", string.Join(", ", mine.FindAll(c => c.Left < 0.05).ConvertAll(c => c.Biome).ToArray()));
                        List<Cell> open = mine.FindAll(c => c.Next >= 0.05);
                        open.Sort((p, q) => q.Next.CompareTo(p.Next));
                        var top = new List<object>();
                        for (int i = 0; i < open.Count && i < 8; i++)
                            top.Add(new JObj().Add("biome", open[i].Biome).Add("next", Math.Round(open[i].Next, 1)).Add("left", Math.Round(open[i].Left, 1)));
                        if (top.Count > 0) o.Add("best_biomes", top);
                        if (open.Count > 8) o.Add("more_biomes", open.Count - 8);
                        // FORK: R4-109 (r4) -- the rest by name with their next value (only a count before: 8 shown of up to 17)
                        if (open.Count > 8) o.Add("more_biomes_next", string.Join(", ", open.GetRange(8, open.Count - 8).ConvertAll(c => c.Biome + " " +
                            Math.Round(c.Next, 1).ToString(System.Globalization.CultureInfo.InvariantCulture)).ToArray()));
                    }
                    exps.Add(o);
                }
                situations.Add(new JObj().Add("situation", Name(sit)).Add("experiments", exps));
            }
            reply.Add("situations", situations);
        }

        /// <summary>A situation in one line: what is left now, its three best next results, and whether more waits for EVA.</summary>
        static string SituationLine(ExperimentSituations sit, List<Cell> here)
        {
            double left = 0;
            bool later = false;
            foreach (Cell c in here) { if (c.Later) later = true; else left += c.Left; }
            List<Cell> open = here.FindAll(c => !c.Later && c.Next >= 0.5);
            open.Sort((p, q) => q.Next.CompareTo(p.Next));
            var best = new List<string>();
            for (int i = 0; i < open.Count && i < 3; i++)
                best.Add(Title(open[i].X.E) + (open[i].Biome != "" ? " at " + open[i].Biome : "") + " " + Math.Round(open[i].Next, 1));
            return Name(sit) + ": left " + Math.Round(left, 1) + (best.Count > 0 ? "; best next: " + string.Join(", ", best.ToArray()) : "")
                + (later ? "; more after the Astronaut Complex's EVA upgrade" : "");
        }

        static JObj Line(Cell c)
        {
            var o = new JObj().Add("experiment", Title(c.X.E)).Add("situation", Name(c.Situation));
            if (c.Biome != "") o.Add("biome", c.Biome);
            return o.Add("next", Math.Round(c.Next, 1));
        }

        static string Name(ExperimentSituations sit)
        {
            switch (sit)
            {
                case ExperimentSituations.SrfLanded: return "landed";
                case ExperimentSituations.SrfSplashed: return "splashed";
                case ExperimentSituations.FlyingLow: return "flying low";
                case ExperimentSituations.FlyingHigh: return "flying high";
                case ExperimentSituations.InSpaceLow: return "in space low";
                default: return "in space high";
            }
        }

        static string Title(ScienceExperiment e) => string.IsNullOrEmpty(e.experimentTitle) ? e.id : Localizer.Format(e.experimentTitle);

        /// <summary>The career's science multiplier (the difficulty settings), which the game applies when science comes home.</summary>
        static float Multiplier()
        {
            try
            {
                Game g = HighLogic.CurrentGame;
                if (g != null && g.Parameters != null && g.Parameters.Career != null && (g.Mode == Game.Modes.CAREER || g.Mode == Game.Modes.SCIENCE_SANDBOX))
                    return g.Parameters.Career.ScienceGainMultiplier;
            }
            catch (Exception) { }
            return 1f;
        }
    }
}
//=====================================================================================\
// Change Log (oldest first; add new entries at the end)
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-02 - 1.0.0: First version, change set cs13 (the science archive first, then the
//                     autopilot's fixes).
// 2026-12-08 - 1.1.0: R4-46 (token diet): with body, each situation in one line (what is left
//                     now, its three best next results) and no experiment list, unless
//                     detail=true, experiment or all_experiments is given.
// 2026-12-12 - 1.1.1: R4-109: in the detail, the biomes done by name (done_in) and the
//                     ones past the best eight by name with their next value
//                     (more_biomes_next).
//-------------------------------------------------------------------------------------/
