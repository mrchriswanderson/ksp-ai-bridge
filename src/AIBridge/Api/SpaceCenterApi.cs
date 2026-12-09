//=====================================================================================\
// Project: KSP AI Bridge (fork)
//    Repo: ksp-ai-bridge
//    File: src/AIBridge/Api/SpaceCenterApi.cs
// Version: 1.2.0
// Changed: 2026-12-08 06:11:37 PM PST
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// Notes:
//   The space centre for the AI: the command buildings (each building's level, what that level
//   allows and what the next allows, from the game's own GameVariables as its buildings and
//   the upgrade tooltip use them; at the space centre also the upgrade's cost after any
//   strategy, the game's own words for each level, damage and repairs) and strategies (the
//   Administration building's: each with its department, effect, costs at its commitment,
//   whether it is active or could be, and why not), both read-only. And the player's
//   choices, made on the player's word through the game's own paths (cs10 sec. 4):
//   building_upgrade (the building's Upgrade button: the obstructing-vessels warning, then
//   SpaceCenterBuilding.UpgradeFacility, which pays, upgrades and saves), strategy_activate
//   (the Administration window's Accept: the window opened first if it is not, then
//   Strategy.Activate, which takes the setup cost) and strategy_end (its Cancel). A
//   building's upgrade, a collapsed building and the AI's strategy changes go into the
//   flight's event log.
//   FORK: cs10 -- CustomCodeDoc/change-sets/cs10-space-center-buildings-and-strategies.md
//   1.2.0 (R4-37, r4): in every scene, each building's destroyed structures from the save's
//   record (ScenarioDestructibles), so a wrecked pad shows away from the space centre too.
//-------------------------------------------------------------------------------------/
using System;
using System.Collections.Generic;
using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using AIBridge.Pilot;
using KSP.UI.Screens;
using Strategies;
using Upgradeables;
using UnityEngine;
using UnityEngine.UI;

namespace AIBridge.Api
{
    /// <summary>The space centre's buildings and the Administration building's strategies.</summary>
    public static class SpaceCenterApi
    {
        static readonly SpaceCenterFacility[] Order = {
            SpaceCenterFacility.LaunchPad, SpaceCenterFacility.Runway, SpaceCenterFacility.VehicleAssemblyBuilding, SpaceCenterFacility.SpaceplaneHangar,
            SpaceCenterFacility.TrackingStation, SpaceCenterFacility.MissionControl, SpaceCenterFacility.AstronautComplex,
            SpaceCenterFacility.ResearchAndDevelopment, SpaceCenterFacility.Administration };

        public static void Register(BridgeHost host)
        {
            // FORK: R4-37 (r4) -- damaged, in any scene
            Rpc.Sync("buildings", "The space centre's buildings: each one's level and what it allows now and at the next level (part, mass and size limits, crew and contract limits, EVA, flight planning and patched conics, tracking range, the research cost limit, strategies); at the space centre also each upgrade's cost after any strategy, the game's own words for each level, and damage; in any scene damaged: how many of a building's structures are destroyed (with damage_percent and working). Changes nothing.", Buildings).AlwaysAllowed = true;
            Rpc.Sync("strategies", "The Administration building's strategies: how many may be active and how far committed at its level; for each, its department, what it does, its costs at its commitment, whether it is active (since when, whether it can end) or could be activated now, and why not. Changes nothing.", ListStrategies).AlwaysAllowed = true;
            Rpc.Sync("building_upgrade", "Upgrade a building to its next level at the space centre, as its own Upgrade button does: refused while vessels stand on it (the game's own warning shows), then the game takes the cost after any strategy, rebuilds it at the next level and saves the game. Only on the player's word. params: {building: its key from buildings (launch_pad, runway, vab, sph, tracking_station, mission_control, astronaut_complex, research_and_development, administration) or its name}", Upgrade);
            Rpc.Async("strategy_activate", "Activate a strategy, as the Administration building's Accept button does; the building is opened first if it is not (the game's own test needs it open). The game takes the setup cost. Only on the player's word. params: {strategy: its title or a unique part of it, commitment_percent: how far to commit, for a strategy with the commitment slider, in the slider's steps and at most the building's limit (default: as it stands)}", Activate);
            Rpc.Sync("strategy_end", "End an active strategy, as the Administration building's Cancel button does; its setup cost is not returned. Only on the player's word. params: {strategy: its title or a unique part of it}", End);
            if (host.GetComponent<SpaceCenterWatch>() == null) host.gameObject.AddComponent<SpaceCenterWatch>();
        }

        // ------------------------------------------------------------------ levels

        /// <summary>
        /// How many upgrades a building has: the game's count where the buildings are loaded (the space centre), and the
        /// stock count (3 levels) elsewhere, where the game says -1.
        /// </summary>
        public static int Steps(SpaceCenterFacility f)
        {
            int n = -1;
            try { n = ScenarioUpgradeableFacilities.GetFacilityLevelCount(f); } catch (Exception) { }
            return n > 0 ? n : 2;
        }

        /// <summary>A building's level, 1 to its top, as the game shows it.</summary>
        public static int Level(SpaceCenterFacility f) => 1 + (int)Math.Round(Norm(f) * Steps(f));

        static float Norm(SpaceCenterFacility f)
        {
            try { return ScenarioUpgradeableFacilities.GetFacilityLevel(f); } catch (Exception) { return 0f; }
        }

        static string Key(SpaceCenterFacility f)
        {
            switch (f)
            {
                case SpaceCenterFacility.LaunchPad: return "launch_pad";
                case SpaceCenterFacility.Runway: return "runway";
                case SpaceCenterFacility.VehicleAssemblyBuilding: return "vab";
                case SpaceCenterFacility.SpaceplaneHangar: return "sph";
                case SpaceCenterFacility.TrackingStation: return "tracking_station";
                case SpaceCenterFacility.MissionControl: return "mission_control";
                case SpaceCenterFacility.AstronautComplex: return "astronaut_complex";
                case SpaceCenterFacility.ResearchAndDevelopment: return "research_and_development";
                default: return "administration";
            }
        }

        /// <summary>A building's name for the panel and the news, from its id ("SpaceCenter/TrackingStation").</summary>
        public static string Named(string id)
        {
            string last = (id ?? "").Substring((id ?? "").LastIndexOf('/') + 1);
            switch (last)
            {
                case "LaunchPad": return "Launch Pad";
                case "VehicleAssemblyBuilding": return "Vehicle Assembly Building";
                case "SpaceplaneHangar": return "Spaceplane Hangar";
                case "TrackingStation": return "Tracking Station";
                case "MissionControl": return "Mission Control";
                case "AstronautComplex": return "Astronaut Complex";
                case "ResearchAndDevelopment": return "Research and Development";
                default: return last;
            }
        }

        static object Limit(double value, int digits = 0) => value >= 1e9 || double.IsInfinity(value) ? null : (object)Math.Round(value, digits);

        /// <summary>What a building allows at a level (as a fraction 0 to 1, the game's own measure), from the game's GameVariables.</summary>
        static JObj Allows(SpaceCenterFacility f, float norm)
        {
            GameVariables g = GameVariables.Instance;
            var o = new JObj();
            if (g == null) return o;
            switch (f)
            {
                case SpaceCenterFacility.LaunchPad:
                case SpaceCenterFacility.Runway:
                {
                    bool pad = f == SpaceCenterFacility.LaunchPad;
                    Vector3 size = g.GetCraftSizeLimit(norm, pad);
                    o.Add("mass_limit_t", Limit(g.GetCraftMassLimit(norm, pad), 1));
                    o.Add("size_limit_m", size.x >= 1e9f ? null : (object)new JObj().Add("width", Math.Round(size.x, 1)).Add("height", Math.Round(size.y, 1)).Add("length", Math.Round(size.z, 1)));
                    break;
                }
                case SpaceCenterFacility.VehicleAssemblyBuilding:
                case SpaceCenterFacility.SpaceplaneHangar:
                {
                    bool vab = f == SpaceCenterFacility.VehicleAssemblyBuilding;
                    o.Add("part_limit", Limit(g.GetPartCountLimit(norm, vab)));
                    o.Add("action_groups", g.UnlockedActionGroupsCustom(norm, vab) ? "all" : g.UnlockedActionGroupsStock(norm, vab) ? "stock only" : "none");
                    o.Add("fuel_transfer", g.UnlockedFuelTransfer(norm));
                    break;
                }
                case SpaceCenterFacility.TrackingStation:
                {
                    GameVariables.OrbitDisplayMode mode = g.GetOrbitDisplayMode(norm);
                    o.Add("orbits_shown", mode == GameVariables.OrbitDisplayMode.PatchedConics ? "patched conics" : mode == GameVariables.OrbitDisplayMode.AllOrbits ? "all orbits"
                        : mode == GameVariables.OrbitDisplayMode.CelestialBodyOrbits ? "the worlds' orbits only" : "none");
                    o.Add("patched_conics", mode == GameVariables.OrbitDisplayMode.PatchedConics);
                    o.Add("patches_ahead", g.GetPatchesAheadLimit(norm));
                    o.Add("tracked_objects_limit", Limit(g.GetTrackedObjectLimit(norm)));
                    o.Add("finds_asteroids_and_comets", g.UnlockedSpaceObjectDiscovery(norm));
                    o.Add("ground_station_range_m", Limit(g.GetDSNRange(norm)));
                    break;
                }
                case SpaceCenterFacility.MissionControl:
                    o.Add("active_contracts_limit", Limit(g.GetActiveContractsLimit(norm)));
                    o.Add("flight_planning", g.UnlockedFlightPlanning(norm));
                    break;
                case SpaceCenterFacility.AstronautComplex:
                    o.Add("active_crew_limit", Limit(g.GetActiveCrewLimit(norm)));
                    o.Add("eva", g.UnlockedEVA(norm));
                    o.Add("eva_flags", g.UnlockedEVAFlags(norm));
                    o.Add("eva_clamber", g.UnlockedEVAClamber(norm));
                    break;
                case SpaceCenterFacility.ResearchAndDevelopment:
                    o.Add("research_cost_limit", Limit(g.GetScienceCostLimit(norm)));
                    break;
                case SpaceCenterFacility.Administration:
                    o.Add("active_strategies_limit", g.GetActiveStrategyLimit(norm));
                    o.Add("max_commitment_percent", Math.Round(100.0 * g.GetStrategyCommitRange(norm)));
                    break;
            }
            return o;
        }

        /// <summary>The building of the game's own, where the buildings are loaded (the space centre); null elsewhere.
        /// Found as GetFacilityLevelCount finds it: the enum's own name ("LaunchPad"), made the building's id by
        /// SlashSanitize. (GetFacilityName gives the name shown, "Launch Pad": 1.0.0 found only the Runway by it.)</summary>
        static UpgradeableFacility Loaded(SpaceCenterFacility f)
        {
            try
            {
                if (ScenarioUpgradeableFacilities.protoUpgradeables == null) return null;
                string id = ScenarioUpgradeableFacilities.SlashSanitize(f.ToString());
                if (!ScenarioUpgradeableFacilities.protoUpgradeables.TryGetValue(id, out ScenarioUpgradeableFacilities.ProtoUpgradeable proto)) return null;
                return proto != null && proto.facilityRefs != null && proto.facilityRefs.Count > 0 ? proto.facilityRefs[0] : null;
            }
            catch (Exception) { return null; }
        }

        static readonly Regex Tags = new Regex("<[^>]*>");
        static string Plain(string text) => string.IsNullOrEmpty(text) ? text : Tags.Replace(text, "").Replace("\r", "").Trim();

        static object Buildings(Args a)
        {
            if (HighLogic.CurrentGame == null) throw new ApiException("No game is loaded.");
            bool career = HighLogic.CurrentGame.Mode == Game.Modes.CAREER || HighLogic.CurrentGame.Mode == Game.Modes.SCIENCE_SANDBOX;
            var list = new List<object>();
            bool atCentre = HighLogic.LoadedScene == GameScenes.SPACECENTER;   // (in the VAB some buildings are loaded too: only the space centre's reply is whole)
            Dictionary<UpgradeableFacility, SpaceCenterBuilding> buildings = new Dictionary<UpgradeableFacility, SpaceCenterBuilding>();
            try { foreach (SpaceCenterBuilding b in UnityEngine.Object.FindObjectsOfType<SpaceCenterBuilding>()) if (b != null && b.Facility != null) buildings[b.Facility] = b; }
            catch (Exception) { }
            foreach (SpaceCenterFacility f in Order)
            {
                int steps = Steps(f), level = Level(f);
                var o = new JObj().Add("key", Key(f)).Add("name", Named(f.ToString())).Add("level", level).Add("top_level", steps + 1);
                o.Add("allows", Allows(f, Norm(f)));
                if (level <= steps) o.Add("next_level_allows", Allows(f, (float)level / steps));
                UpgradeableFacility facility = atCentre ? Loaded(f) : null;
                if (facility != null)
                {
                    try { o.Add("in_its_words", Plain(facility.GetLevelText(level - 1))); } catch (Exception) { }
                    if (level <= steps)
                    {
                        try { o.Add("next_level_in_its_words", Plain(facility.GetLevelText(level))); } catch (Exception) { }
                        try
                        {
                            float cost = facility.GetUpgradeCost();
                            if (Funding.Instance != null && cost > 0)
                            {
                                CurrencyModifierQuery q = CurrencyModifierQuery.RunQuery(TransactionReasons.StructureConstruction, -cost, 0f, 0f);
                                o.Add("upgrade_cost", Math.Round(-q.GetTotal(Currency.Funds))).Add("can_afford", q.CanAfford());
                            }
                            else o.Add("upgrade_cost", Math.Round(cost));
                        }
                        catch (Exception ex) { BridgeHost.LogWarn("buildings: " + ex.Message); }
                    }
                    if (buildings.TryGetValue(facility, out SpaceCenterBuilding b))
                    {
                        try
                        {
                            float damage = b.GetStructureDamage();
                            if (damage > 0f) o.Add("damage_percent", Math.Round(damage)).Add("working", b.Operational).Add("repair_cost", Math.Round(b.GetRepairsCost()));
                        }
                        catch (Exception) { }
                    }
                }
                Destroyed(o, f, facility != null && buildings.ContainsKey(facility));  // FORK: R4-37 (r4) -- damage in every scene
                list.Add(o);
            }
            var reply = new JObj().Add("mode", HighLogic.CurrentGame.Mode.ToString().ToLowerInvariant());
            if (Funding.Instance != null) reply.Add("funds", Math.Round(Funding.Instance.Funds));
            ManoeuvreNodes(reply);
            reply.Add("buildings", list);
            // FORK: R4-37 (r4) -- damage is read everywhere now (Destroyed): no longer in the note
            if (!atCentre) reply.Add("note", career ? "Upgrade costs, the game's words for each level and repair costs are read at the space centre, where the buildings are loaded." : "Every building is at its top level outside a career.");
            return reply;
        }

        // FORK: R4-37 (r4) -- pad and KSC damage outside the space centre: a launch from a wrecked pad was refused with nothing
        //   in buildings to say why
        /// <summary>
        /// "damaged": how many of the building's structures are destroyed, where any is, from the save's record
        /// (ScenarioDestructibles, kept in the space centre, flight, the editors and the tracking station). Where its
        /// structures are loaded (the space centre, a flight near it) those are counted, by IsIntact; elsewhere the saved
        /// "intact" of each. Where the space centre's own reading is not given (above), damage_percent and working as the
        /// game's launch-site check reads them (ScenarioDestructibles.GetFacilityDamage: not working from 100).
        /// </summary>
        static void Destroyed(JObj o, SpaceCenterFacility f, bool readAbove)
        {
            try
            {
                if (ScenarioDestructibles.facilityToDestructibles == null) return;
                string id = ScenarioUpgradeableFacilities.SlashSanitize(f.ToString());
                if (!ScenarioDestructibles.facilityToDestructibles.TryGetValue(id, out var parts) || parts == null) return;
                int live = 0, liveDown = 0, saved = 0, savedDown = 0;
                foreach (var p in parts)
                {
                    if (p == null) continue;
                    DestructibleBuilding b = LoadedStructure(p);
                    if (b != null) { live++; if (!b.IsIntact) liveDown++; }
                    else { saved++; if (!SavedIntact(p)) savedDown++; }
                }
                // (a structure of another level of the building, kept in the save from before an upgrade, is not loaded)
                int down = live > 0 ? liveDown : savedDown, total = live > 0 ? live : saved;
                if (down == 0) return;
                o.Add("damaged", down + " of " + total + " structures destroyed");
                if (readAbove) return;
                float damage = ScenarioDestructibles.GetFacilityDamage(f.ToString());
                if (damage > 0f) o.Add("damage_percent", Math.Round(damage)).Add("working", damage < 100f);
            }
            catch (Exception ex) { BridgeHost.LogWarn("buildings damage: " + ex.Message); }
        }

        static DestructibleBuilding LoadedStructure(ScenarioDestructibles.ProtoDestructible p)
        {
            if (p.dBuildingRefs != null)
                foreach (DestructibleBuilding b in p.dBuildingRefs)
                    if (b != null) return b;
            return null;
        }

        static bool SavedIntact(ScenarioDestructibles.ProtoDestructible p) =>
            p.configNode == null || !p.configNode.HasValue("intact") || !bool.TryParse(p.configNode.GetValue("intact"), out bool intact) || intact;

        // ------------------------------------------------------------------ the player's choices: upgrading

        static string Letters(string text)
        {
            var b = new StringBuilder();
            foreach (char ch in text ?? "") if (char.IsLetterOrDigit(ch)) b.Append(char.ToLowerInvariant(ch));
            return b.ToString();
        }

        static string N(double value) => Math.Round(value).ToString("N0", CultureInfo.InvariantCulture);

        /// <summary>A building by its key, its name or the game's id; "pad", "rnd" and "admin" too.</summary>
        static SpaceCenterFacility FindBuilding(string query)
        {
            var keys = new List<string>();
            foreach (SpaceCenterFacility f in Order) keys.Add(Key(f));
            if (string.IsNullOrEmpty(query)) throw new ApiException("Say which building: " + string.Join(", ", keys.ToArray()) + ".");
            string want = Letters(query);
            if (want == "pad") want = "launchpad";
            else if (want == "rnd" || want == "rd" || want == "research") want = "researchanddevelopment";
            else if (want == "admin") want = "administration";
            foreach (SpaceCenterFacility f in Order)
                if (want == Letters(Key(f)) || want == Letters(f.ToString()) || want == Letters(Named(f.ToString()))) return f;
            throw new ApiException("No building is called '" + query + "'. The buildings: " + string.Join(", ", keys.ToArray()) + ".");
        }

        /// <summary>The building the player clicks, for a building of the game's own; null where none is loaded.</summary>
        static SpaceCenterBuilding BuildingOf(UpgradeableFacility facility)
        {
            if (facility == null) return null;
            try { foreach (SpaceCenterBuilding b in UnityEngine.Object.FindObjectsOfType<SpaceCenterBuilding>()) if (b != null && b.Facility == facility) return b; }
            catch (Exception) { }
            return null;
        }

        static void ManoeuvreNodes(JObj reply)
        {
            float mc = Norm(SpaceCenterFacility.MissionControl), ts = Norm(SpaceCenterFacility.TrackingStation);
            bool planning = GameVariables.Instance != null && GameVariables.Instance.UnlockedFlightPlanning(mc);
            bool conics = GameVariables.Instance != null && GameVariables.Instance.GetOrbitDisplayMode(ts) == GameVariables.OrbitDisplayMode.PatchedConics;
            reply.Add("manoeuvre_nodes", planning && conics);
            if (!(planning && conics))
                reply.Add("manoeuvre_nodes_need", (!planning ? "Mission Control upgraded (flight planning)" : "") + (!planning && !conics ? " and " : "")
                    + (!conics ? "the Tracking Station upgraded (patched conics)" : ""));
        }

        static object Invoke(MethodInfo method, object target, params object[] args)
        {
            try { return method.Invoke(target, args); }
            catch (TargetInvocationException ex) { throw new ApiException("The game failed: " + (ex.InnerException ?? ex).Message); }
        }

        /// <summary>
        /// The building's Upgrade button (SpaceCenterBuilding.OnContextMenuDismissed): unless WarnOfObstructingVessels(true,
        /// false) finds vessels on it (and shows the game's warning), UpgradeFacility(Funding.Instance != null): the cost
        /// after any strategy taken (TransactionReasons.StructureConstruction), the building reset at its next level and the
        /// game saved. Neither is public, so both are reached by reflection.
        /// </summary>
        static object Upgrade(Args a)
        {
            if (HighLogic.CurrentGame == null) throw new ApiException("No game is loaded.");
            SpaceCenterFacility f = FindBuilding(a.Str("building"));
            string name = Named(f.ToString());
            if (HighLogic.LoadedScene != GameScenes.SPACECENTER) throw new ApiException("Buildings are upgraded at the space centre, where they stand: go there first.");
            UpgradeableFacility facility = Loaded(f);
            SpaceCenterBuilding building = BuildingOf(facility);
            if (facility == null || building == null) throw new ApiException("The " + name + " is not loaded here.");
            int steps = Steps(f), level = Level(f);
            if (level > steps) throw new ApiException("The " + name + " is at its top level, " + level + ".");
            bool pays = Funding.Instance != null;
            if (pays)
            {
                CurrencyModifierQuery q = CurrencyModifierQuery.RunQuery(TransactionReasons.StructureConstruction, -facility.GetUpgradeCost(), 0f, 0f);
                if (!q.CanAfford()) throw new ApiException("The " + name + "'s upgrade costs " + N(-q.GetTotal(Currency.Funds)) + " funds, and there are " + N(Funding.Instance.Funds) + ".");
            }
            const BindingFlags any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            MethodInfo warn = typeof(SpaceCenterBuilding).GetMethod("WarnOfObstructingVessels", any, null, new[] { typeof(bool), typeof(bool) }, null);
            MethodInfo upgrade = typeof(SpaceCenterBuilding).GetMethod("UpgradeFacility", any, null, new[] { typeof(bool) }, null);
            if (warn == null || upgrade == null) throw new ApiException("This version of the game has not the upgrade path the bridge knows (SpaceCenterBuilding.UpgradeFacility).");
            if ((bool)Invoke(warn, building, true, false))
                throw new ApiException("Vessels stand on the " + name + ", and the upgrade would destroy them: the game's own warning is on the screen. Recover them first.");
            int before = facility.FacilityLevel;
            double funds = pays ? Funding.Instance.Funds : 0;
            BridgeHost.Instance?.Note("upgrading the " + name);
            Invoke(upgrade, building, pays);
            if (facility.FacilityLevel <= before) throw new ApiException("The game did not upgrade the " + name + ".");
            int now = Level(f);
            var o = new JObj().Add("upgraded", name).Add("key", Key(f)).Add("level", now).Add("top_level", steps + 1);
            if (pays) o.Add("paid", Math.Round(funds - Funding.Instance.Funds)).Add("funds", Math.Round(Funding.Instance.Funds));
            o.Add("allows", Allows(f, Norm(f)));
            try { o.Add("in_its_words", Plain(facility.GetLevelText(now - 1))); } catch (Exception) { }
            ManoeuvreNodes(o);
            return o.Add("saved", "The game saved itself, as after its own upgrade button.");
        }

        // ------------------------------------------------------------------ the player's choices: strategies

        /// <summary>A strategy by its title or a unique part of it, in a career.</summary>
        static Strategy FindStrategy(string query)
        {
            if (HighLogic.CurrentGame == null || HighLogic.CurrentGame.Mode != Game.Modes.CAREER) throw new ApiException("There are strategies only in a career game.");
            if (StrategySystem.Instance == null) throw new ApiException("The strategies are not loaded here: they are at the space centre, in the editors, in flight and in the tracking station.");
            if (string.IsNullOrEmpty(query)) throw new ApiException("Say which strategy: its title, from strategies.");
            string want = query.Trim().ToLowerInvariant();
            var hits = new List<Strategy>();
            foreach (Strategy s in StrategySystem.Instance.Strategies)
            {
                string title = (s.Title ?? "").ToLowerInvariant();
                if (title == want) return s;
                if (title.Contains(want)) hits.Add(s);
            }
            if (hits.Count == 1) return hits[0];
            var titles = new List<string>();
            foreach (Strategy s in (hits.Count > 0 ? hits : StrategySystem.Instance.Strategies)) titles.Add(s.Title);
            throw new ApiException((hits.Count > 0 ? "'" + query + "' matches " + hits.Count + " strategies: " : "No strategy is called '" + query + "'. The strategies: ") + string.Join(", ", titles.ToArray()) + ".");
        }

        /// <summary>The commitment as the window's slider sets it: whole steps, at least one (Administration.OnSliderCommitmentValueChanged).</summary>
        static float Snap(Administration admin, float factor)
        {
            Slider slider = admin != null ? admin.sliderCommitment : null;
            if (slider == null || slider.maxValue <= slider.minValue) return Mathf.Clamp01(factor);
            float step = Mathf.Max(1f, Mathf.Round(Mathf.Lerp(slider.minValue, slider.maxValue, Mathf.Clamp01(factor))));
            return Mathf.InverseLerp(slider.minValue, slider.maxValue, step);
        }

        /// <summary>The window's lists and count drawn again after a change, as its own Accept and Cancel do.</summary>
        static void Redraw(Administration admin)
        {
            if (admin == null) return;
            try { admin.UnselectStrategy(); } catch (Exception) { }
            try { admin.RedrawPanels(); } catch (Exception) { }
            try { typeof(Administration).GetMethod("UpdateStrategyCount", BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(admin, null); } catch (Exception) { }
        }

        static JObj Totals(JObj o)
        {
            if (Funding.Instance != null) o.Add("funds", Math.Round(Funding.Instance.Funds));
            if (Reputation.Instance != null) o.Add("reputation", Math.Round(Reputation.Instance.reputation, 1));
            if (ResearchAndDevelopment.Instance != null) o.Add("science", Math.Round(ResearchAndDevelopment.Instance.Science, 1));
            int active = 0;
            foreach (Strategy s in StrategySystem.Instance.Strategies) if (s.IsActive) active++;
            float admin = Norm(SpaceCenterFacility.Administration);
            return o.Add("active", active).Add("active_limit", GameVariables.Instance != null ? GameVariables.Instance.GetActiveStrategyLimit(admin) : 1);
        }

        /// <summary>
        /// The Administration window's Accept (Administration.OnAcceptConfirm): Strategy.Activate, whose own test
        /// (CanBeActivated) reads the open window's limits, so the window is opened first as a click on the building opens
        /// it (SpaceCenterBuilding.EnterBuilding). The commitment set as its slider sets it; put back if it is refused.
        /// </summary>
        static IEnumerator Activate(Call c)
        {
            Strategy s = FindStrategy(c.Args.Str("strategy"));
            if (s.IsActive) throw new ApiException("'" + s.Title + "' is already active.");
            if (Administration.Instance == null)
            {
                if (HighLogic.LoadedScene != GameScenes.SPACECENTER) throw new ApiException("Strategies are set up in the Administration building at the space centre: go there first.");
                SpaceCenterBuilding building = BuildingOf(Loaded(SpaceCenterFacility.Administration));
                if (building == null) throw new ApiException("The Administration building is not loaded here.");
                BridgeHost.Instance?.Note("opening the Administration building");
                building.EnterBuilding();
                float until = Time.realtimeSinceStartup + 15f;
                while ((Administration.Instance == null || Administration.Instance.MaxActiveStrategies <= 0) && Time.realtimeSinceStartup < until) yield return new WaitSec(0.25f);
                if (Administration.Instance == null) throw new ApiException("The Administration building did not open. Open it, then ask again.");
                yield return null;
            }
            Administration admin = Administration.Instance;
            float was = s.Factor;
            if (s.HasFactorSlider && c.Args.Has("commitment_percent")) s.Factor = Snap(admin, (float)c.Args.Num("commitment_percent") / 100f);
            string why = "";
            bool can = false;
            try { can = s.CanBeActivated(out why); } catch (Exception ex) { why = ex.Message; }
            if (!can) { s.Factor = was; throw new ApiException("'" + s.Title + "' cannot be activated: " + Plain(why)); }
            double funds = Funding.Instance != null ? Funding.Instance.Funds : 0;
            double science = ResearchAndDevelopment.Instance != null ? ResearchAndDevelopment.Instance.Science : 0;
            double reputation = Reputation.Instance != null ? Reputation.Instance.reputation : 0;
            BridgeHost.Instance?.Note("activating the strategy " + s.Title);
            bool done = false;
            try { done = s.Activate(); } catch (Exception ex) { s.Factor = was; throw new ApiException("The game failed: " + ex.Message); }
            if (!done) { s.Factor = was; throw new ApiException("The game did not activate '" + s.Title + "'."); }
            Redraw(admin);
            string at = s.HasFactorSlider ? " at " + Math.Round(100.0 * s.Factor) + "%" : "";
            SpaceCenterWatch.News("strategy activated: " + s.Title + at);
            var paid = new JObj();
            if (Funding.Instance != null && Math.Abs(funds - Funding.Instance.Funds) > 0.5) paid.Add("funds", Math.Round(funds - Funding.Instance.Funds));
            if (ResearchAndDevelopment.Instance != null && Math.Abs(science - ResearchAndDevelopment.Instance.Science) > 0.05) paid.Add("science", Math.Round(science - ResearchAndDevelopment.Instance.Science, 1));
            if (Reputation.Instance != null && Math.Abs(reputation - Reputation.Instance.reputation) > 0.05) paid.Add("reputation", Math.Round(reputation - Reputation.Instance.reputation, 1));
            var o = new JObj().Add("activated", s.Title).Add("department", s.DepartmentName);
            if (s.HasFactorSlider) o.Add("commitment_percent", Math.Round(100.0 * s.Factor));
            try { o.Add("what_it_does", Plain(s.Effect)); } catch (Exception) { }
            c.Result = Totals(o.Add("paid", paid));
        }

        /// <summary>The Administration window's Cancel (Administration.OnCancelConfirm): Strategy.Deactivate, which needs no window.</summary>
        static object End(Args a)
        {
            Strategy s = FindStrategy(a.Str("strategy"));
            if (!s.IsActive) throw new ApiException("'" + s.Title + "' is not active.");
            string why = "";
            bool can = true;
            try { can = s.CanBeDeactivated(out why); } catch (Exception) { }
            if (!can) throw new ApiException("'" + s.Title + "' cannot end yet: " + Plain(why));
            BridgeHost.Instance?.Note("ending the strategy " + s.Title);
            if (!s.Deactivate()) throw new ApiException("The game did not end '" + s.Title + "'.");
            Redraw(Administration.Instance);
            SpaceCenterWatch.News("strategy ended: " + s.Title);
            return Totals(new JObj().Add("ended", s.Title).Add("note", "Its setup cost is not returned."));
        }

        // ------------------------------------------------------------------ strategies

        /// <summary>A span of game time as the game writes one ("1m, 40s"); the seconds when it cannot.</summary>
        static string Span(double seconds)
        {
            try { return KSPUtil.PrintDateDeltaCompact(seconds, true, true, true); }
            catch (Exception) { return Math.Round(seconds) + " s"; }
        }

        static object ListStrategies(Args a)
        {
            if (HighLogic.CurrentGame == null || HighLogic.CurrentGame.Mode != Game.Modes.CAREER) throw new ApiException("There are strategies only in a career game.");
            StrategySystem system = StrategySystem.Instance;
            if (system == null) throw new ApiException("The strategies are not loaded here: they are at the space centre, in the editors, in flight and in the tracking station.");
            float admin = Norm(SpaceCenterFacility.Administration);
            GameVariables g = GameVariables.Instance;
            int limit = g != null ? g.GetActiveStrategyLimit(admin) : 1;
            float commit = g != null ? g.GetStrategyCommitRange(admin) : 0.25f;
            int active = 0;
            foreach (Strategy s in system.Strategies) if (s.IsActive) active++;
            double now = Planetarium.GetUniversalTime();
            var list = new List<object>();
            bool timed = false;
            foreach (Strategy s in system.Strategies)
            {
                var o = new JObj().Add("title", s.Title).Add("department", s.DepartmentName).Add("active", s.IsActive);
                try { o.Add("what_it_does", Plain(s.Effect)); } catch (Exception) { }
                try { o.Add("description", Plain(s.Description)); } catch (Exception) { }
                if (s.HasFactorSlider) o.Add("commitment_percent", Math.Round(100.0 * s.Factor));
                var cost = new JObj();
                if (s.InitialCostFunds != 0) cost.Add("funds", Math.Round(s.InitialCostFunds));
                if (s.InitialCostScience != 0) cost.Add("science", Math.Round(s.InitialCostScience, 1));
                if (s.InitialCostReputation != 0) cost.Add("reputation", Math.Round(s.InitialCostReputation, 1));
                o.Add("setup_cost", cost);
                // A strategy's durations as the game uses them: seconds of game time (CanBeDeactivated: activated +
                // LeastDuration against Planetarium.time; Update ends it at activated + LongestDuration). In KSP
                // 1.12.5 both are always 0: they lerp fields nothing sets (not the config's Strategies.cfg values,
                // not the save), so a strategy can be ended at any time and runs until it is ended. Shown if not 0.
                if (!s.NoDuration)
                {
                    if (s.LeastDuration != 0) { o.Add("least_duration_s", Math.Round(s.LeastDuration)).Add("least_duration", Span(s.LeastDuration)); timed = true; }
                    if (s.LongestDuration != 0) { o.Add("longest_duration_s", Math.Round(s.LongestDuration)).Add("longest_duration", Span(s.LongestDuration)); timed = true; }
                }
                if (s.IsActive)
                {
                    o.Add("active_since_ut", Math.Round(s.DateActivated)).Add("active_for", Span(now - s.DateActivated));
                    if (!s.NoDuration && s.LongestDuration != 0) o.Add("ends_by_itself_at_ut", Math.Round(s.DateActivated + s.LongestDuration));
                    string why = "";
                    bool canEnd = false;
                    try { canEnd = s.CanBeDeactivated(out why); } catch (Exception) { }
                    o.Add("can_end", canEnd);
                    if (!canEnd && !string.IsNullOrEmpty(why)) o.Add("why_not_end", Plain(why));
                }
                else
                {
                    string whyNot = WhyNotActivate(s, active, limit, commit);
                    o.Add("can_activate", whyNot == null);
                    if (whyNot != null) o.Add("why_not", whyNot);
                }
                list.Add(o);
            }
            var reply = new JObj().Add("administration_level", Level(SpaceCenterFacility.Administration))
                .Add("active", active).Add("active_limit", limit).Add("max_commitment_percent", Math.Round(100.0 * commit));
            if (Funding.Instance != null) reply.Add("funds", Math.Round(Funding.Instance.Funds));
            if (Reputation.Instance != null) reply.Add("reputation", Math.Round(Reputation.Instance.reputation, 1));
            if (ResearchAndDevelopment.Instance != null) reply.Add("science", Math.Round(ResearchAndDevelopment.Instance.Science, 1));
            if (!timed) reply.Add("durations", "none: a strategy can be ended at any time and runs until it is ended");
            reply.Add("strategies", list);
            return reply;
        }

        /// <summary>
        /// Why a strategy cannot be activated now. The game's own test (Strategy.CanBeActivated) when the Administration
        /// building is open; otherwise the same tests with the building's limits from GameVariables, as it takes them
        /// when it opens (Administration.Start).
        /// </summary>
        static string WhyNotActivate(Strategy s, int active, int limit, float commit)
        {
            if (Administration.Instance != null)
            {
                string reason = "";
                try { if (s.CanBeActivated(out reason)) return null; return Plain(reason); } catch (Exception) { }
            }
            if (active >= limit) return "The Administration building (level " + Level(SpaceCenterFacility.Administration) + ") runs " + limit + " strateg" + (limit == 1 ? "y" : "ies") + " at once, and " + active + " " + (active == 1 ? "is" : "are") + " active.";
            if (StrategySystem.Instance != null && StrategySystem.Instance.HasConflictingActiveStrategies(s.GroupTags)) return "A strategy of the same kind is active.";
            if (s.HasFactorSlider && s.Factor > commit + 0.001f) return "Committed at " + Math.Round(100.0 * s.Factor) + "%, over the Administration building's " + Math.Round(100.0 * commit) + "%.";
            if (Funding.Instance != null && s.InitialCostFunds > Funding.Instance.Funds) return "It costs " + Math.Round(s.InitialCostFunds).ToString("N0", CultureInfo.InvariantCulture) + " funds to set up.";
            if (ResearchAndDevelopment.Instance != null && s.InitialCostScience > ResearchAndDevelopment.Instance.Science) return "It costs " + Math.Round(s.InitialCostScience, 1) + " science to set up.";
            if (Reputation.Instance != null && s.InitialCostReputation > Reputation.Instance.reputation) return "It costs " + Math.Round(s.InitialCostReputation, 1) + " reputation to set up.";
            if (Reputation.Instance != null && Reputation.Instance.reputation < s.RequiredReputation) return "It needs a reputation of " + Math.Round(s.RequiredReputation) + ".";
            return null;
        }
    }

    /// <summary>
    /// Puts the space centre's news into the flight's event log: a building upgraded (by the AI or the player), a building
    /// collapsed, and a strategy activated or ended by the AI (the game has no event for strategies). On the bridge's own
    /// object, so a hot reload unhooks it with it.
    /// </summary>
    public sealed class SpaceCenterWatch : MonoBehaviour
    {
        void Start()
        {
            GameEvents.OnKSCFacilityUpgraded.Add(OnUpgraded);
            GameEvents.OnKSCStructureCollapsed.Add(OnCollapsed);
        }

        void OnDestroy()
        {
            GameEvents.OnKSCFacilityUpgraded.Remove(OnUpgraded);
            GameEvents.OnKSCStructureCollapsed.Remove(OnCollapsed);
        }

        void OnUpgraded(UpgradeableFacility facility, int level)
        {
            if (facility != null) News("upgraded: " + SpaceCenterApi.Named(facility.id) + " to level " + (level + 1));
        }

        void OnCollapsed(DestructibleBuilding building)
        {
            if (building != null) News("building collapsed at the space centre: " + building.name);
        }

        internal static void News(string text)
        {
            BridgeHost.Log(text);
            try { Autopilot.I?.Log?.Add(text); }
            catch (Exception ex) { BridgeHost.LogWarn("space centre news: " + ex.Message); }
        }
    }
}
//=====================================================================================\
// Change Log (oldest first; add new entries at the end)
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-02 - 1.0.0: First version, change set cs10, read-only (the owner: "Yes move forward
//                     with cs10, 'Space Center buildings and strategies'"; the playing
//                     session's request: "each one's level, its next upgrade's cost, and what
//                     that level unlocks").
// 2026-12-02 - 1.0.1: Tried in the game: the buildings found by their ids (the enum's
//                     names), not by the names shown, so every upgrade's cost and words come
//                     through (1.0.0 found only the Runway's); a strategy's durations in
//                     seconds, as the game counts them, with the game's own span words (1.0.0
//                     divided them into days: 0).
// 2026-12-02 - 1.0.2: The durations are 0 in this game (fields nothing sets): the reply says
//                     "durations": none when no strategy has one, rather than leaving the
//                     AI to guess.
// 2026-12-02 - 1.1.0: The player's choices, on the player's word (the owner: "cs10: should the
//                     AI be able to upgrade buildings and activate strategies on your word
//                     please build so I can coninute on with the game"): building_upgrade,
//                     strategy_activate (the Administration building opened first if need be),
//                     strategy_end, each through the game's own path; the AI's strategy
//                     changes in the event log.
// 2026-12-03 - 1.1.1: buildings reads the costs, the game's words and damage only at the
//                     space centre, and elsewhere says so (the note). In the VAB some buildings
//                     are loaded too, and one was enough for the reply to call itself the space
//                     centre's: it left out the note and gave some costs and not others
//                     (bridge_check's FAIL since 2026-12-02). the owner: "fix any issues we see".
// 2026-12-08 - 1.2.0: R4-37 (r4): buildings gives damaged ("2 of 5 structures destroyed") in
//                     every scene the save's destructibles are kept in, from ScenarioDestructibles,
//                     and away from the space centre damage_percent and working as the game's
//                     launch-site check reads them; the note no longer says damage is read only
//                     at the space centre.
//-------------------------------------------------------------------------------------/
