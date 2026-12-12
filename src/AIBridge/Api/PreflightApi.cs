//=====================================================================================\
// Project: KSP AI Bridge (fork)
//    Repo: ksp-ai-bridge
//    File: src/AIBridge/Api/PreflightApi.cs
// Version: 1.4.0
// Changed: 2026-12-10 12:02:05 PM PST
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// Notes:
//   The game's own pre-flight checks for the bridge's launch (F10), and the same checks
//   reported when a craft is built or looked at, so the AI knows before it launches. The
//   tests are the game's own classes, made as its Launch button makes them
//   (EditorLogic.GetStockPreFlightCheck; the space centre's launch dialog,
//   LaunchSiteFacility.launchChecks): the part count against the VAB's or SPH's level, the
//   size and mass against the launch pad's or runway's, experimental parts, the cost, the
//   launch site working, a control source aboard. Each is only run (Test()), with no
//   dialog. A failed test the game lets the player launch past (it offers a "proceed"
//   button) is a warning; one it does not is a stop. The launch site's own test
//   (LaunchSiteClear) is left to the bridge's launch, which recovers what stands there.
//   cs68 (r4): the bridge's own test "attached" (AttachCheck): a part more than 0.05 m off
//   the part it is attached to is a stop, always while connected to a LunaMultiplayer
//   server; offline, allow_gap lets the launch go, the gaps listed (gaps, gaps_allowed).
//   FORK: cs11
//-------------------------------------------------------------------------------------/
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text.RegularExpressions;
using PreFlightTests;
using UnityEngine;

namespace AIBridge.Api
{
    /// <summary>The game's own pre-flight checks, run without their dialogs.</summary>
    public static class PreflightApi
    {
        static readonly string[] PadSites = { "LaunchPad", "Woomerang_Launch_Site", "Desert_Launch_Site" };
        static readonly string[] RunwaySites = { "Runway", "Island_Airfield", "Desert_Airfield" };
        static readonly Regex Tags = new Regex("<[^>]*>");

        /// <summary>What the checks found: stops, warnings, and the tests passed.</summary>
        public sealed class Outcome
        {
            public readonly List<object> Stops = new List<object>();
            public readonly List<object> Warnings = new List<object>();
            public readonly List<string> Passed = new List<string>();
            public readonly JObj Craft = new JObj();
            public string Site;
            public string ControlCrew;   // FORK: R4-14 (r4) -- the crew the control-source test was run with, in words
            // FORK: cs68 (r4) -- parts that do not touch what they are attached to; launched anyway (offline, allow_gap)
            public readonly List<AttachCheck.Gap> Gaps = new List<AttachCheck.Gap>();
            public bool GapsAllowed;

            public JObj ToJson()
            {
                var o = new JObj().Add("ok", Stops.Count == 0 && Warnings.Count == 0).Add("site", Site).Add("craft", Craft);
                if (Stops.Count > 0) o.Add("stops", Stops);
                if (Warnings.Count > 0) o.Add("warnings", Warnings);
                if (ControlCrew != null) o.Add("control_checked_with", ControlCrew);
                // FORK: cs68 (r4) -- the gaps, and whether allow_gap lets the launch go
                if (Gaps.Count > 0) o.Add("gaps", AttachCheck.Report(Gaps));
                if (GapsAllowed) o.Add("gaps_allowed", "allow_gap=true, offline: it launches with these gaps, and the flight record marks it (launched_with_gaps).");
                return o.Add("passed", Passed);
            }

            /// <summary>Why the launch may not go: every stop; the warnings too unless the player has said to launch anyway.</summary>
            public string Refusal(bool anyway)
            {
                var why = new List<string>();
                foreach (object x in Stops) why.Add(Line((JObj)x));
                if (!anyway) foreach (object x in Warnings) why.Add(Line((JObj)x));
                if (why.Count == 0) return null;
                string text = "The game's pre-flight checks refuse this launch from " + Site + ": " + string.Join(" ", why.ToArray());
                if (Stops.Count == 0) text += " The game would let the player launch anyway: with the player's word, pass anyway=true.";
                return text;
            }

            static string Line(JObj x) => (x["title"] as string) + ": " + (x["description"] as string);
        }

        /// <summary>The site the game's editor launches from by default: the pad for the VAB, the runway for the SPH.</summary>
        public static string DefaultSite(EditorFacility facility) => facility == EditorFacility.SPH ? "Runway" : "LaunchPad";

        /// <summary>
        /// The checks for a craft in the editor, for build_craft and craft_info: from the launch site the editor has chosen
        /// (its own default: the pad for the VAB, the runway for the SPH), with the crew the editor has put aboard.
        /// </summary>
        public static object Report(ShipConstruct ship, EditorFacility facility)
        {
            try
            {
                string site = EditorLogic.fetch != null && !string.IsNullOrEmpty(EditorLogic.fetch.launchSiteName) ? EditorLogic.fetch.launchSiteName : DefaultSite(facility);
                Outcome outcome = Check(ship, facility, site, ShipConstruction.ShipManifest, true);
                // FORK: R4-14 (r4) -- say which crew "control" assumed: the editor's (launched uncrewed, ksp_launch check_only uncrewed=true tests empty seats)
                outcome.ControlCrew = CrewWords(ShipConstruction.ShipManifest) + " (the editor's crew; for an uncrewed launch run ksp_launch check_only with uncrewed=true)";
                return outcome.ToJson();
            }
            catch (Exception ex) { return "not checked: " + ex.Message; }
        }

        /// <summary>
        /// The checks for a craft (a ShipConstruct in the editor, or a ShipTemplate from its file) built in a facility, from a
        /// launch site. The manifest serves the experimental-parts test of a template, and, with control, the control-source
        /// test (the crew going aboard: not known before the launch chooses it). The attach test (cs68) is run on attachSource
        /// (the editor's craft, or a craft file's ConfigNode) where given, else on the craft; allowGap is the launch's allow_gap.
        /// </summary>
        public static Outcome Check(object craft, EditorFacility facility, string site, VesselCrewManifest manifest, bool control,
            IEnumerable<string> partNames = null, IEnumerable<string> resourceNames = null, bool allowGap = false, object attachSource = null)
        {
            ShipConstruct ship = craft as ShipConstruct;
            ShipTemplate template = craft as ShipTemplate;
            if (ship == null && template == null) throw new ApiException("No craft to check.");
            var outcome = new Outcome { Site = site };
            if (ship != null) outcome.Craft.Add("parts", ship.parts.Count).Add("mass_t", Math.Round(ship.GetTotalMass(), 2));
            else outcome.Craft.Add("parts", template.partCount).Add("mass_t", Math.Round(template.totalMass, 2));

            var tests = new List<KeyValuePair<string, IPreFlightTest>>();
            GameVariables g = GameVariables.Instance;
            if (g != null)
            {
                SpaceCenterFacility hall = facility == EditorFacility.SPH ? SpaceCenterFacility.SpaceplaneHangar : SpaceCenterFacility.VehicleAssemblyBuilding;
                int partLimit = g.GetPartCountLimit(ScenarioUpgradeableFacilities.GetFacilityLevel(hall), hall == SpaceCenterFacility.VehicleAssemblyBuilding);
                tests.Add(Test("part_count", ship != null ? new CraftWithinPartCountLimit(ship, hall, partLimit) : new CraftWithinPartCountLimit(template, hall, partLimit)));
                if (partLimit < int.MaxValue) outcome.Craft.Add("part_limit", partLimit);

                bool pad = Array.IndexOf(PadSites, site) >= 0, runway = Array.IndexOf(RunwaySites, site) >= 0;
                if (pad || runway)
                {
                    SpaceCenterFacility where = pad ? SpaceCenterFacility.LaunchPad : SpaceCenterFacility.Runway;
                    float level = ScenarioUpgradeableFacilities.GetFacilityLevel(where);
                    Vector3 sizeLimit = g.GetCraftSizeLimit(level, pad);
                    double massLimit = g.GetCraftMassLimit(level, pad);
                    var size = ship != null ? new CraftWithinSizeLimits(ship, where, sizeLimit) : new CraftWithinSizeLimits(template, where, sizeLimit);
                    tests.Add(Test("size", size));
                    tests.Add(Test("mass", ship != null ? new CraftWithinMassLimits(ship, where, massLimit) : new CraftWithinMassLimits(template, where, massLimit)));
                    if (massLimit < 1e9) outcome.Craft.Add("mass_limit_t", Math.Round(massLimit, 1));
                    object craftSize = typeof(CraftWithinSizeLimits).GetField("craftSize", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(size);
                    if (craftSize is Vector3 cs) outcome.Craft.Add("size_m", Size(cs));
                    if (sizeLimit.x < 1e9f) outcome.Craft.Add("size_limit_m", Size(sizeLimit));
                    // FORK: R4-193 (r4) -- outside a career the buildings have no limits: what a career's would need
                    if (craftSize is Vector3 measured && HighLogic.CurrentGame != null && HighLogic.CurrentGame.Mode != Game.Modes.CAREER)
                        outcome.Craft.Add("career_levels", CareerLevels(g, pad, hall, measured, ship != null ? ship.GetTotalMass() : template.totalMass, ship != null ? ship.parts.Count : template.partCount));
                }
            }
            if (ship != null) tests.Add(Test("experimental_parts", new ExperimentalPartsAvailable(ship)));
            else if (manifest != null) tests.Add(Test("experimental_parts", new ExperimentalPartsAvailable(manifest)));
            if (Funding.Instance != null) tests.Add(Test("funds", ship != null ? new CanAffordLaunchTest(ship, Funding.Instance) : new CanAffordLaunchTest(template, Funding.Instance)));
            try
            {
                if (!string.IsNullOrEmpty(site) && PSystemSetup.Instance != null && PSystemSetup.Instance.GetSpaceCenterFacility(site) != null)
                    tests.Add(Test("site_working", new FacilityOperational(site, site)));
            }
            catch (Exception) { }
            if (control && manifest != null) tests.Add(Test("control", new NoControlSources(manifest)));

            foreach (KeyValuePair<string, IPreFlightTest> t in tests) Run(outcome, t.Key, t.Value);
            // (cs33: parts or resources the LunaMultiplayer server would refuse, a stop: it sends the craft back at launch. A
            // template's names come from its craft file, given by the launch)
            if (ship != null && partNames == null)
            {
                var parts = new List<string>();
                var resources = new List<string>();
                foreach (Part p in ship.parts)
                {
                    if (p == null || p.partInfo == null) continue;
                    parts.Add(p.partInfo.name);
                    foreach (PartResource r in p.Resources) if (r != null) resources.Add(r.resourceName);
                }
                partNames = parts;
                resourceNames = resources;
            }
            Multiplayer.CheckParts(outcome, partNames, resourceNames);
            // (cs33: more parts than the server lets a craft have at launch, MaxVesselParts: a stop too)
            Multiplayer.CheckPartCount(outcome, ship != null ? ship.parts.Count : template.partCount);
            // FORK: cs68 (r4) -- every part touching what it is attached to
            Attached(outcome, attachSource ?? (object)ship ?? template.config, allowGap);
            return outcome;
        }

        // FORK: cs68 (r4)
        /// <summary>
        /// The bridge's own test "attached" (AttachCheck): a part more than 0.05 m off the part it is attached to is a stop. While
        /// connected to a LunaMultiplayer server always, so such a craft never goes to the server; offline, allow_gap lets the launch
        /// go (for an experiment), the gaps listed. A check that fails to run says so and stops nothing.
        /// </summary>
        static void Attached(Outcome outcome, object source, bool allowGap)
        {
            List<AttachCheck.Gap> gaps;
            try
            {
                if (source is ShipConstruct ship) gaps = AttachCheck.Find(AttachCheck.Of(ship));
                else if (source is ConfigNode file) gaps = AttachCheck.Find(AttachCheck.Of(file));
                else return;
            }
            catch (Exception ex)
            {
                BridgeHost.LogWarn("preflight attached: " + ex.Message);
                outcome.Craft.Add("attached_not_checked", ex.Message);
                return;
            }
            if (gaps.Count == 0) { outcome.Passed.Add("attached"); return; }
            outcome.Gaps.AddRange(gaps);
            bool connected = Multiplayer.Connected;
            if (allowGap && !connected) { outcome.GapsAllowed = true; return; }
            outcome.Stops.Add(new JObj().Add("test", "attached").Add("title", "Parts not attached")
                .Add("description", AttachCheck.Words(gaps) + " The game would join each to its part across the gap, as if by an invisible stiff arm, which no real part can do. "
                    + "Build it with each part on the part it is attached to, or with a real part in between (a girder segment, a structural tube). "
                    + (connected
                        ? "While connected to a LunaMultiplayer server a craft like this is always refused, with or without allow_gap: it is never sent to the server."
                        : "Offline, for an experiment, allow_gap=true launches it anyway: the reply says so and the flight record marks it.")));
        }

        /// <summary>Only the control-source test, with the crew going aboard: for the launch, once its crew is chosen.</summary>
        public static Outcome Control(string site, VesselCrewManifest manifest)
        {
            var outcome = new Outcome { Site = site };
            if (manifest != null) Run(outcome, "control", new NoControlSources(manifest));
            return outcome;
        }

        /// <summary>"2 kerbals aboard" / "empty seats": the crew a manifest puts aboard, for control_checked_with.</summary>
        public static string CrewWords(VesselCrewManifest manifest)
        {
            int n = 0;
            if (manifest != null) foreach (PartCrewManifest pcm in manifest.GetCrewableParts()) foreach (string k in pcm.partCrew) if (!string.IsNullOrEmpty(k)) n++;
            return n == 0 ? "empty seats" : n == 1 ? "1 kerbal aboard" : n + " kerbals aboard";
        }

        static KeyValuePair<string, IPreFlightTest> Test(string name, IPreFlightTest test) => new KeyValuePair<string, IPreFlightTest>(name, test);

        static void Run(Outcome outcome, string name, IPreFlightTest test)
        {
            bool passed;
            try { passed = test.Test(); }
            catch (Exception ex) { BridgeHost.LogWarn("preflight " + name + ": " + ex.Message); return; }
            if (passed) { outcome.Passed.Add(name); return; }
            string proceed = null, title = name, description = "";
            try { proceed = test.GetProceedOption(); } catch (Exception) { }
            try { title = Plain(test.GetWarningTitle()); } catch (Exception) { }
            try { description = Plain(test.GetWarningDescription()); } catch (Exception) { }
            var o = new JObj().Add("test", name).Add("title", title).Add("description", description);
            (string.IsNullOrEmpty(proceed) ? outcome.Stops : outcome.Warnings).Add(o);
        }

        /// <summary>
        /// FORK: R4-193 (r4) -- the lowest level of each building a career would need for this craft (size and mass at the pad or runway,
        /// parts in the VAB or SPH), from the game's own limits (GameVariables, levels 1 to 3). A sandbox or science game has none: a craft
        /// rehearsed there, 41.3 m tall, was refused by a career's level 2 pad (36 m) on the server.
        /// </summary>
        static JObj CareerLevels(GameVariables g, bool pad, SpaceCenterFacility hall, Vector3 size, double mass, int parts)
        {
            string site = pad ? "launch_pad" : "runway";
            string building = hall == SpaceCenterFacility.SpaceplaneHangar ? "sph" : "vab";
            int siteLevel = 0, hallLevel = 0;
            for (int n = 0; n < 3 && siteLevel == 0; n++)
            {
                float level = n / 2f;
                Vector3 limit = g.GetCraftSizeLimit(level, pad);
                if (size.x <= limit.x && size.y <= limit.y && size.z <= limit.z && mass <= g.GetCraftMassLimit(level, pad)) siteLevel = n + 1;
            }
            for (int n = 0; n < 3 && hallLevel == 0; n++)
                if (parts <= g.GetPartCountLimit(n / 2f, hall == SpaceCenterFacility.VehicleAssemblyBuilding)) hallLevel = n + 1;
            var o = new JObj().Add(site, siteLevel > 0 ? "level " + siteLevel : "none (too big or heavy for level 3)").Add(building, hallLevel > 0 ? "level " + hallLevel : "none (too many parts for level 3)");
            Vector3 lim = g.GetCraftSizeLimit(siteLevel > 1 ? (siteLevel - 2) / 2f : 0f, pad);
            if (siteLevel > 1) o.Add("why", "level " + (siteLevel - 1) + " takes " + Math.Round(lim.y, 1) + " m high, " + Math.Round(lim.x, 1) + " m wide, " + Math.Round(g.GetCraftMassLimit((siteLevel - 2) / 2f, pad), 0) + " t");
            return o.Add("note", "this game has no building limits; a career's are these (the server's career: check its building levels)");
        }

        static JObj Size(Vector3 v) => new JObj().Add("width", Math.Round(v.x, 1)).Add("height", Math.Round(v.y, 1)).Add("length", Math.Round(v.z, 1));

        static string Plain(string text) => string.IsNullOrEmpty(text) ? "" : Tags.Replace(text, "").Replace("\r", "").Replace("\n", " ").Trim();
    }
}
//=====================================================================================\
// Change Log (oldest first; add new entries at the end)
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-02 - 1.0.0: First version, change set cs11 (F10: a pre-flight check, and a check when
//                     building).
// 2026-12-04 - 1.1.0: cs33: a stop for parts or resources the LunaMultiplayer server's mod
//                     control refuses (multiplayer_parts), for a craft in the editor or, with
//                     the names from its file, one launched.
// 2026-12-04 - 1.2.0: cs33: a stop for a craft with more parts than the LunaMultiplayer
//                     server lets a craft have at launch (multiplayer_part_count,
//                     MaxVesselParts, 200 by default), with or without its mod control.
// 2026-12-08 - 1.3.0: R4-14 (r3 test-9, test-10): the report says which crew the control-source
//                     test was run with (control_checked_with); CrewWords for ksp_launch's
//                     check_only, which now runs that test with the crew asked for.
// 2026-12-10 - 1.4.0: cs68 (r4), R4-136: the test "attached" (AttachCheck): a stop for a part
//                     more than 0.05 m off the part it is attached to (gaps in the report),
//                     always while connected to a LunaMultiplayer server; offline, the launch's
//                     allow_gap lets it go (gaps_allowed). Check takes allowGap and the craft to
//                     run it on (the editor's, or the craft file's ConfigNode).
//-------------------------------------------------------------------------------------/
