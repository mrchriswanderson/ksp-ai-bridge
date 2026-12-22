//=====================================================================================\
// Project: KSP AI Bridge (fork)
//    Repo: ksp-ai-bridge
//    File: src/AIBridge/Api/Conditions.cs
// Version: 1.3.0
// Changed: 2026-12-11 06:34:47 PM PST
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// Notes:
//   cs18 part A (sec. 3.1): any value
//   ksp_wait's "watch" knows is a condition too, as <value>_above and <value>_below
//   (dv_left_below, mach_above, g_force_above ...), and "all": {...} holds only when every
//   condition inside it does; the rest of an "until" stays "any of", as upstream's. Upstream's
//   23 conditions keep their names and meanings: a name among them is left to upstream's own
//   NavApi.Met, so the two never disagree. Two new values, watchable and conditions:
//   stage_dv_left (the delta-v of the stage now firing) and warp_rate (how fast the game runs
//   now: 1, 2 to 4 in physics warp, 5 and up on rails). Each condition met says the value
//   read, so the AI sees what happened ("dv_left 248 (below 250)").
//   Read only once a frame by a wait, a flight plan's until, require or abort_if (C, in
//   PlanGuards.cs). A value the game does not have now (no target, an escape orbit's
//   apoapsis, the delta-v while the game works it out again) is NaN, and a condition on it
//   does not hold.
//   R4-54 (r4): "body" beside conditions on the craft's flight qualifies them: {"altitude_below": 60000,
//   "body": "Kerbin"} is "below 60 km at Kerbin", in an until and in an abort_if (BodyQualifies). It was one
//   more "any of", so a plan started at Kerbin with that abort_if failed at once. Alone, or beside only
//   conditions not on the flight (ut, scene, program_done, sequence_done, chat_says, warp_gate_open), body
//   is a condition as before; inside "all" it already had to hold with the rest.
//   R4-79 (r4): "heat", the hottest part's temperature as a percentage of what destroys it (inside or skin,
//   the nearer; StructureApi.Hottest), watchable and a condition: heat_above 85 in an entry's abort_if.
//   R4-182 (r4): the biome, for the science push. "biome_changed": true holds once the craft's biome (or world) differs from
//   the one it was over when the condition was first read (a wait's start, a step's start); "biome": a name or a list holds over
//   one of them (spaces and case do not matter: "northwest crater" = "Northwest Crater"). The first reading of each until is kept
//   per condition object (Baselines), so BodyQualifies hands back the same split each time for the same conditions. latitude and
//   longitude are watched values too (NavApi's watcher), so latitude_above ... longitude_below are conditions, and an "all" of
//   the four is a box on the map to warp to.
//   NavApi.cs (upstream's) carries the calls: CheckConditions and Met hand on what they do not
//   know, and the watcher's reader is reachable (cs18 markers).
//-------------------------------------------------------------------------------------/
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;   // R4-182 (r4)
using System.Text;
using AIBridge.Pilot;
using UnityEngine;

namespace AIBridge.Api
{
    /// <summary>cs18 A: conditions on any watched value, and "all of" groups.</summary>
    public static class Conditions
    {
        /// <summary>The names upstream's conditions use for a value, where they differ from the watcher's.</summary>
        static readonly Dictionary<string, string> aliases = new Dictionary<string, string>
        {
            { "speed", "surface_speed" }, { "height_above_ground", "height" }, { "node_in", "time_to_node" }
        };

        /// <summary>
        /// Whether a name upstream's conditions do not know is one of ours: a watched value's _above or _below with a number,
        /// or "all" with an object of known conditions. A malformed one of ours is refused with what is wrong.
        /// </summary>
        public static bool Accepts(string key, Args until)
        {
            if (key == "biome_changed" || key == "biome") return BiomeCondition(key, until);   // R4-182 (r4)
            if (key == "part_lost") return PartLostCondition(until);   // FORK: R4-252 (r4)
            if (key == "all")
            {
                Args group = until.Obj("all");
                if (group == null || group.Map.Count == 0) throw new ApiException("\"all\" needs an object of conditions, every one of which must hold, e.g. {\"all\": {\"altitude_above\": 10000, \"surface_speed_above\": 300}}.");
                foreach (string inner in group.Map.Keys)
                {
                    if (inner == "all") throw new ApiException("\"all\" cannot hold another \"all\": put every condition in the one group.");
                    if (inner == "biome_changed" || inner == "biome") { BiomeCondition(inner, group); continue; }   // R4-182 (r4)
                    if (inner == "part_lost") { PartLostCondition(group); continue; }   // FORK: R4-252 (r4)
                    if (!NavApi.UpstreamCondition(inner) && !ValueCondition(inner, group))
                        throw new ApiException("Unknown condition '" + inner + "' inside \"all\". " + Available());
                }
                return true;
            }
            return ValueCondition(key, until);
        }

        /// <summary>R4-54: the conditions that are not on the craft's flight; "body" does not qualify them.</summary>
        static readonly HashSet<string> notOnFlight = new HashSet<string> { "ut", "scene", "program_done", "sequence_done", "chat_says", "chat_since_s", "warp_gate_open" };

        /// <summary>
        /// R4-54: whether "body" qualifies the conditions on the flight beside it ("altitude_below 60000 at Kerbin") rather than
        /// being one more "any of". False when there is no body, or nothing beside it but conditions not on the flight. Else
        /// free: the conditions not on the flight (still "any of" on their own); flight: the rest, without body.
        /// </summary>
        public static bool BodyQualifies(Args u, out Args free, out Args flight)
        {
            free = flight = null;
            if (u == null || !u.Has("body")) return false;
            // R4-182 (r4) -- the same split for the same conditions each time (read every frame): biome_changed keeps its first reading
            // per condition object
            if (splits.TryGetValue(u.Map, out Args[] split))
            {
                if (split == null) return false;
                free = split[0]; flight = split[1];
                return true;
            }
            var f = new Dictionary<string, object>();
            var g = new Dictionary<string, object>();
            foreach (KeyValuePair<string, object> kv in u.Map)
                if (kv.Key != "body") (notOnFlight.Contains(kv.Key) ? f : g)[kv.Key] = kv.Value;
            if (g.Count == 0) { splits.Add(u.Map, null); return false; }
            free = new Args(f);
            flight = new Args(g);
            splits.Add(u.Map, new[] { free, flight });
            return true;
        }

        /// <summary>R4-182 (r4): BodyQualifies' split of each set of conditions, made once (null: body does not qualify them).</summary>
        static readonly ConditionalWeakTable<Dictionary<string, object>, Args[]> splits = new ConditionalWeakTable<Dictionary<string, object>, Args[]>();

        /// <summary>R4-54: the craft is at the body an until or abort_if names.</summary>
        public static bool AtBody(Args u, Vessel v) => v != null && v.mainBody == Places.Body(u.Str("body"));

        /// <summary>The text listing our conditions, after upstream's own list.</summary>
        public static string Available() =>
            "Also <value>_above or <value>_below for any of: " + string.Join(", ", NavApi.WatchedNames) +
            "; and \"all\": {...}, which holds only when every condition inside it does. \"body\" beside conditions on the flight qualifies them (\"altitude_below\": 60000, \"body\": \"Kerbin\" = below 60 km at Kerbin)." +
            " \"biome_changed\": true (the biome or world differs from the one at the start of the wait or step) and \"biome\": a name or a list (the craft is over one of them)."   // R4-182 (r4)
            + " \"part_lost\": true (the craft flown lost a part since the wait, step or plan began: destroyed, or come off by force; decouplers and staging do not count)."   // FORK: R4-252 (r4)
            + " aoa is the whole angle between the nose and the airflow (degrees), sideslip its sideways part, turn_rate how fast the craft turns (degrees a second); aoa and sideslip are not known below 12 m/s through the air.";

        static bool ValueCondition(string key, Args where)
        {
            string name = ValueName(key, out bool _);
            if (name == null) return false;
            if (!IsNumber(where.Raw(key))) throw new ApiException("'" + key + "' needs a number (" + Units(name) + ").");
            return true;
        }

        /// <summary>The watched value a _above or _below name is on, or null.</summary>
        static string ValueName(string key, out bool above)
        {
            above = key.EndsWith("_above", StringComparison.Ordinal);
            if (!above && !key.EndsWith("_below", StringComparison.Ordinal)) return null;
            string name = key.Substring(0, key.Length - 6);
            return Array.IndexOf(NavApi.WatchedNames, name) >= 0 ? name : null;
        }

        /// <summary>A number, or a string holding one (as upstream's Args.Num reads them); NaN otherwise.</summary>
        static double ToNumber(object o)
        {
            if (o is double d) return d;
            if (o is string s && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed)) return parsed;
            if (o == null || o is bool) return double.NaN;
            try { return Convert.ToDouble(o, CultureInfo.InvariantCulture); }
            catch { return double.NaN; }
        }

        static bool IsNumber(object o) => !double.IsNaN(ToNumber(o));

        /// <summary>
        /// Called by NavApi.Met: the first of our conditions in u that holds, with the value read, or null. Upstream's own names
        /// are left to Met.
        /// </summary>
        public static string Met(Args u, Vessel v)
        {
            if (u == null) return null;
            foreach (KeyValuePair<string, object> kv in u.Map)
            {
                if (kv.Key == "all")
                {
                    string all = All(u.Obj("all"), v);
                    if (all != null) return all;
                    continue;
                }
                if (NavApi.UpstreamCondition(kv.Key)) continue;
                string one = One(kv.Key, kv.Value, v, u.Map);   // R4-182 (r4) -- the conditions object, for biome_changed's first reading
                if (one != null) return one;
            }
            return null;
        }

        /// <summary>A single condition, of either kind: what holds, or null. R4-182 (r4): owner, the conditions object it is in (biome_changed
        /// keeps its first reading per object; without one it never holds).</summary>
        public static string Holds(string key, object value, Vessel v, object owner = null)
        {
            if (key == "all") return All(new Args(value), v);
            if (NavApi.UpstreamCondition(key)) return NavApi.Met(new Args(new Dictionary<string, object> { { key, value } }), v);
            return One(key, value, v, owner);
        }

        static string All(Args group, Vessel v)
        {
            if (group == null || group.Map.Count == 0) return null;
            var held = new List<string>();
            foreach (KeyValuePair<string, object> kv in group.Map)
            {
                string r = kv.Key == "all" ? null : Holds(kv.Key, kv.Value, v, group.Map);   // R4-182 (r4) -- owner
                if (r == null) return null;
                held.Add(r);
            }
            return "all of: " + string.Join("; ", held.ToArray());
        }

        static string One(string key, object value, Vessel v, object owner)
        {
            if (v == null) return null;
            if (key == "biome_changed" || key == "biome") return BiomeHolds(key, value, v, owner);   // R4-182 (r4)
            if (key == "part_lost") return PartLostHolds(value, owner);   // FORK: R4-252 (r4)
            string name = ValueName(key, out bool above);
            if (name == null || !IsNumber(value)) return null;
            double limit = ToNumber(value);
            double read = NavApi.WatchedValue(v, name);
            if (double.IsNaN(read) || double.IsInfinity(read)) return null;
            if (above ? read > limit : read < limit) return name + " " + Number(read) + " (" + (above ? "above " : "below ") + Number(limit) + ")";
            return null;
        }

        /// <summary>
        /// What the game reads now for the value a condition is on, for a require that failed or an abort_if that fired:
        /// "dv_left is 640". Upstream's names too, where they are on a value; "" where there is nothing to read.
        /// </summary>
        public static string Reading(string key, object value, Vessel v)
        {
            if (key == "all")
            {
                Args group = new Args(value);
                var parts = new List<string>();
                foreach (KeyValuePair<string, object> kv in group.Map)
                {
                    string r = Reading(kv.Key, kv.Value, v);
                    if (r.Length > 0) parts.Add(r);
                }
                return string.Join(", ", parts.ToArray());
            }
            if (key == "ut") return Planetarium.fetch != null ? "the time is " + Number(Planetarium.GetUniversalTime()) : "";
            if (key == "scene") return "the scene is " + GameApi.SceneName(HighLogic.LoadedScene);
            if (key == "program_done") return Autopilot.I.Program != null ? "the program " + Autopilot.I.Program.Name + " is running" : "no program is running";
            if (key == "sequence_done") return SequenceApi.Running ? "a flight plan is running" : "no flight plan is running";
            if (v == null) return "no vessel is flown";
            if (key == "situation") return "the situation is " + v.situation;
            if (key == "body") return "the craft is at " + Places.Name(v.mainBody);
            if (key == "biome" || key == "biome_changed") return "the craft is over " + BiomeSurvey.Where(v);   // R4-182 (r4)
            if (key == "part_lost") return Pilot.FlightLog.PartsLostTotal == 0 ? "the craft flown has lost no part" : "parts lost so far: " + Pilot.FlightLog.PartsLostTotal + " (the last: " + Pilot.FlightLog.LastPartLost + ")";   // FORK: R4-252 (r4)
            if (key == "fuel_below")
            {
                Guidance.EngineStats(v, out double _, out double _, out double _, out int burning, out int flamedOut);
                return burning + " engines burning, " + flamedOut + " flamed out";
            }
            string name = key.EndsWith("_above", StringComparison.Ordinal) || key.EndsWith("_below", StringComparison.Ordinal) ? key.Substring(0, key.Length - 6) : key;
            if (aliases.TryGetValue(name, out string alias)) name = alias;
            if (name == "time_to_node")
            {
                if (v.patchedConicSolver == null || v.patchedConicSolver.maneuverNodes.Count == 0) return "there is no maneuver node";
                return "the node is " + Number(v.patchedConicSolver.maneuverNodes[0].UT - Planetarium.GetUniversalTime()) + " s away";
            }
            if (Array.IndexOf(NavApi.WatchedNames, name) < 0) return "";
            double read = NavApi.WatchedValue(v, name);
            return name + " is " + (double.IsNaN(read) || double.IsInfinity(read) ? "not known now" : Number(read));
        }

        // ------------------------------------------------------------------ FORK: R4-252 (r4): a part lost

        sealed class LostAt { public int Count; }
        static readonly ConditionalWeakTable<object, LostAt> lostStart = new ConditionalWeakTable<object, LostAt>();

        static bool PartLostCondition(Args where)
        {
            if (!(where.Raw("part_lost") is bool b) || !b) throw new ApiException("\"part_lost\" takes true: it holds once the craft flown has lost a part (destroyed, or come off by force) since the wait, step or plan began.");
            return true;
        }

        /// <summary>Whether the craft flown lost a part since this condition was first read (per conditions object, as biome_changed).</summary>
        static string PartLostHolds(object value, object owner)
        {
            if (!(value is bool b) || !b || owner == null) return null;
            int now = Pilot.FlightLog.PartsLostTotal;
            if (!lostStart.TryGetValue(owner, out LostAt start)) { lostStart.Add(owner, new LostAt { Count = now }); return null; }
            if (now <= start.Count) return null;
            return "part lost: " + (now - start.Count) + " since the start (the last: " + Pilot.FlightLog.LastPartLost + ")";
        }

        // ------------------------------------------------------------------ R4-182 (r4): the biome

        /// <summary>The first reading of each biome_changed, per conditions object: world and biome when it was first read.</summary>
        sealed class BiomeAt { public CelestialBody Body; public string Biome; }
        static readonly ConditionalWeakTable<object, BiomeAt> biomeStart = new ConditionalWeakTable<object, BiomeAt>();

        static bool BiomeCondition(string key, Args where)
        {
            object raw = where.Raw(key);
            if (key == "biome_changed")
            {
                if (!(raw is bool b) || !b) throw new ApiException("\"biome_changed\" takes true: it holds once the craft is over another biome (or world) than at the start of the wait or step.");
                return true;
            }
            List<string> names = where.Strings(key);
            if (names == null || names.Count == 0 || names.Exists(n => string.IsNullOrEmpty(n)))
                throw new ApiException("\"biome\" takes a biome's name or a list of names, e.g. \"Midlands\" or [\"Farside Crater\", \"Canyons\"] (ksp_science status gives the biome under the craft).");
            foreach (string n in names)
                if (!BiomeSurvey.AnyWorldHas(n, out string some))
                    throw new ApiException("No world has a biome called '" + n + "', so the condition would never hold." + (string.IsNullOrEmpty(some) ? "" : " Biomes here: " + some + "."));
            return true;
        }

        static string BiomeHolds(string key, object value, Vessel v, object owner)
        {
            string biome = BiomeSurvey.BiomeOf(v);
            if (key == "biome")
            {
                List<string> names = new Args(new Dictionary<string, object> { { "b", value } }).Strings("b");
                if (names == null) return null;
                foreach (string n in names)
                    if (BiomeSurvey.SameBiome(v.mainBody, biome, n)) return "over " + BiomeSurvey.Where(v);
                return null;
            }
            if (owner == null || !(value is bool on) || !on) return null;
            if (!biomeStart.TryGetValue(owner, out BiomeAt at))
            {
                biomeStart.Add(owner, new BiomeAt { Body = v.mainBody, Biome = biome });
                return null;
            }
            if (at.Body == v.mainBody && at.Biome == biome) return null;
            return "biome changed: " + BiomeSurvey.Display(at.Body, at.Biome) + (at.Body != v.mainBody ? " at " + Places.Name(at.Body) : "") + " -> " + BiomeSurvey.Where(v);
        }

        // ------------------------------------------------------------------ the two new values

        /// <summary>The values NavApi's watcher reads through this class: stage_dv_left, warp_rate and (R4-79) heat.</summary>
        public static double Extra(Vessel v, string name)
        {
            if (name == "warp_rate") return TimeWarp.fetch != null ? Math.Round(TimeWarp.CurrentRate, 2) : double.NaN;
            if (name == "stage_dv_left") return Math.Round(StageDvLeft(v), 0);
            // FORK: R4-79 (r4) -- the hottest part's temperature as a percentage of what destroys it (inside or skin, the nearer)
            if (name == "heat") return v != null ? Math.Round(StructureApi.Hottest(v, out Part _) * 100.0, 1) : double.NaN;
            // FORK: R4-252 (r4) -- the air's angles, as the flight record and ksp_air give them: aoa the pitch-plane part (the nose above the
            // airflow positive; aoa_deg, angle_of_attack_deg), sideslip the sideways part (the airflow from the right of the nose
            // positive), nose_off_airflow the whole angle, both parts together (nose_off_the_way_it_flies_deg); none known below 12 m/s
            // through the air (on the pad they mean nothing). turn_rate: how fast the craft turns, degrees a second, every axis together.
            // v2: aoa was the whole angle; an abort watcher's aoa_above 10 fired (10.1) where the record's aoa_deg read -5.0 (sideslip_deg
            // 8.7) and was taken for a false trigger: one name had two meanings
            if (name == "aoa" || name == "sideslip" || name == "nose_off_airflow")
            {
                if (v == null || v.ReferenceTransform == null) return double.NaN;
                Vector3d air = Aero.AirVelocity(v);
                if (air.magnitude < 12) return double.NaN;
                Transform t = v.ReferenceTransform;
                if (name == "nose_off_airflow") return Math.Round(Vector3d.Angle(air, (Vector3d)t.up), 1);
                if (name == "aoa") return Math.Round(Math.Atan2(Vector3d.Dot(air, (Vector3d)t.forward), Vector3d.Dot(air, (Vector3d)t.up)) * 180.0 / Math.PI, 1);
                return Math.Round(Math.Atan2(Vector3d.Dot(air, (Vector3d)t.right), Vector3d.Dot(air, (Vector3d)t.up)) * 180.0 / Math.PI, 1);
            }
            if (name == "turn_rate") return v != null ? Math.Round(v.angularVelocity.magnitude * 180.0 / Math.PI, 1) : double.NaN;
            return double.NaN;
        }

        static Guid stageVessel;
        static int stageNumber = int.MinValue;
        static double stageDv = double.NaN;
        static float stageAt = -1000f;
        static float stageZeroSince = -1f;   // FORK: R4-132 (r4)

        /// <summary>
        /// The delta-v of the stage now firing: the game's stage with the craft's current stage number (the engines it lit and
        /// the fuel they burn until the next staging), in the air its actual figure and above it the vacuum one (as ksp_vessel's
        /// stages). Before the first staging, the first stage that will fire. 0 once the craft is under way and its current
        /// stage has none (dry, or nothing to burn until the next staging). Read only while the game is not working the
        /// delta-v out again (cs14 F12: its totals are 0 or partial meanwhile); in between the last whole figure for this craft
        /// and stage, up to a minute old, else NaN, so a guard never fires on a figure half worked out.
        /// </summary>
        public static double StageDvLeft(Vessel v)
        {
            VesselDeltaV dv = v != null ? v.VesselDeltaV : null;
            if (dv == null || !dv.IsReady) return double.NaN;
            if (dv.SimulationRunning)
                return stageVessel == v.id && stageNumber == v.currentStage && Time.realtimeSinceStartup - stageAt <= 60f ? stageDv : double.NaN;
            double value;
            DeltaVStageInfo s = dv.GetStage(v.currentStage);
            if (s != null) value = FlightFixes.StageDv(v, s);
            else if (v.situation == Vessel.Situations.PRELAUNCH)
            {
                DeltaVStageInfo first = null;
                foreach (DeltaVStageInfo i in dv.OperatingStageInfo)
                    if (i.stage < v.currentStage && (first == null || i.stage > first.stage)) first = i;
                value = first != null ? FlightFixes.StageDv(v, first) : 0;
            }
            else value = 0;
            // FORK: R4-132 (r4) -- a sudden 0 in the same stage held back as dv_left's is (FlightFixes.ZeroHoldS): the game clears its
            // figures for a frame when the craft changes (legs deployed), before its simulation starts
            float now = Time.realtimeSinceStartup;
            if (value < 0.5 && stageVessel == v.id && stageNumber == v.currentStage && stageDv >= 0.5 && now - stageAt <= 60f)
            {
                if (stageZeroSince < 0f) stageZeroSince = now;
                if (now - stageZeroSince < FlightFixes.ZeroHoldS) return stageDv;
            }
            else if (value >= 0.5) stageZeroSince = -1f;
            stageVessel = v.id; stageNumber = v.currentStage; stageDv = value; stageAt = now;
            return value;
        }

        // ------------------------------------------------------------------ text

        static string Number(double d) => Math.Abs(d) >= 100 ? Math.Round(d).ToString("#,0", CultureInfo.InvariantCulture) : Math.Round(d, 2).ToString(CultureInfo.InvariantCulture);

        static string Units(string name)
        {
            switch (name)
            {
                case "altitude": case "height": case "apoapsis": case "periapsis": case "distance_to_target": return "metres";
                case "surface_speed": case "orbital_speed": case "vertical_speed": case "relative_speed": case "dv_left": case "stage_dv_left": return "m/s";
                case "time_to_apoapsis": case "time_to_periapsis": return "seconds";
                case "dynamic_pressure": return "kPa";
                case "thrust": return "kN";
                case "mass": return "tonnes";
                case "pitch": case "heading": case "roll": case "latitude": case "longitude": return "degrees";   // R4-182 (r4) -- latitude, longitude
                case "throttle": return "0 to 1";
                case "g_force": return "g";
                case "warp_rate": return "times real time";
                case "heat": return "percent of the temperature that destroys the hottest part";
                default: return "a number";
            }
        }
    }
}
//=====================================================================================\
// Change Log (oldest first; add new entries at the end)
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-03 - 1.0.0: First version, change set cs18 part A (parts A and C chosen; delta-v:
//                     both, the craft's and the current stage's).
// 2026-12-09 - 1.2.0: R4-79 (r4): "heat", the hottest part as a percentage of the temperature that
//                     destroys it, watchable and a condition (heat_above in an until or an abort_if).
// 2026-12-11 - 1.3.0: R4-182 (r4): "biome_changed" and "biome" conditions; latitude and longitude
//                     units; BodyQualifies keeps one split per conditions object.
//-------------------------------------------------------------------------------------/
