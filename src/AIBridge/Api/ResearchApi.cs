//=====================================================================================\
// Project: KSP AI Bridge (fork)
//    Repo: ksp-ai-bridge
//    File: src/AIBridge/Api/ResearchApi.cs
// Version: 1.1.0
// Changed: 2026-12-02 03:36:06 PM PST
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// Notes:
//   Research for the AI: the commands research (the tech tree as the save has it),
//   research_unlock and research_buy. Each follows the game's own path, read from its
//   code: research as the R&D building checks it and as the game's random-tech reward
//   unlocks a node (UnlockProtoTechNode, then the tree refreshed and the
//   technology-researched event fired); a part bought as the editor's purchase button
//   buys it (the part-purchased event, on which the game takes the entry cost).
//   FORK: cs03 -- CustomCodeDoc/change-sets/cs03-research-and-milestones.md
//-------------------------------------------------------------------------------------/
using System;
using System.Collections.Generic;
using KSP.Localization;
using KSP.UI.Screens;

namespace AIBridge.Api
{
    /// <summary>The tech tree: what is researched, what can be next and for how much; research a node; buy a part.</summary>
    public static class ResearchApi
    {
        public static void Register(BridgeHost host)
        {
            Rpc.Sync("research", "The tech tree as this save has it: science, what is researched, what can be researched next and for how much, each node's parts, the researched parts still to buy. params: {id: one node in full (its id or a unique part of its title), part: the node that gives this part, all: every node in short}", List).AlwaysAllowed = true;
            Rpc.Sync("research_unlock", "Research a node with science, as the R&D building does (at the space centre or in an editor). params: {id}", Unlock);
            Rpc.Sync("research_buy", "Buy a researched part with funds, as the editor's purchase button does (at the space centre or in an editor). params: {part}", Buy);
        }

        static ResearchAndDevelopment RnD()
        {
            if (HighLogic.CurrentGame == null || (HighLogic.CurrentGame.Mode != Game.Modes.CAREER && HighLogic.CurrentGame.Mode != Game.Modes.SCIENCE_SANDBOX))
                throw new ApiException("There is research only in a career or science game.");
            if (ResearchAndDevelopment.Instance == null)
                throw new ApiException("Research is not loaded here: it is at the space centre, in the editors, in flight and in the tracking station.");
            return ResearchAndDevelopment.Instance;
        }

        /// <summary>The tech tree, each node once. While the R&D building is open the game's list holds every node
        /// twice (its SpawnTechTreeNodes loads the tree again into the list without emptying it), and the second
        /// copies have no parents linked: so the first of each, or the one with its parents when the first has none.</summary>
        static ProtoRDNode[] Tree()
        {
            RDTechTree tree = AssetBase.RnDTechTree;
            ProtoRDNode[] nodes = tree != null ? tree.GetTreeNodes() : null;
            if (nodes == null || nodes.Length == 0) throw new ApiException("The tech tree is not loaded.");
            var order = new List<string>();
            var once = new Dictionary<string, ProtoRDNode>();
            foreach (ProtoRDNode n in nodes)
            {
                if (n?.tech == null || string.IsNullOrEmpty(n.tech.techID)) continue;
                if (!once.TryGetValue(n.tech.techID, out ProtoRDNode seen)) { once[n.tech.techID] = n; order.Add(n.tech.techID); }
                else if ((seen.parents == null || seen.parents.Count == 0) && n.parents != null && n.parents.Count > 0) once[n.tech.techID] = n;
            }
            var list = new ProtoRDNode[order.Count];
            for (int i = 0; i < order.Count; i++) list[i] = once[order[i]];
            return list;
        }

        static object List(Args a)
        {
            RnD();
            ProtoRDNode[] tree = Tree();
            string part = a.Str("part");
            if (!string.IsNullOrEmpty(part))
            {
                AvailablePart ap = PartCatalog.Find(part);
                if (string.IsNullOrEmpty(ap.TechRequired)) throw new ApiException("'" + ap.title + "' is not in the tech tree.");
                return Node(FindNode(tree, ap.TechRequired, true), true).Add("part", Part(ap, true));
            }
            string id = a.Str("id");
            if (!string.IsNullOrEmpty(id)) return Node(FindNode(tree, id, false), true);

            var researched = new List<object>();
            var next = new List<object>();
            var toBuy = new List<object>();
            var all = new List<object>();
            bool free = PartsComeFree();
            foreach (ProtoRDNode n in tree)
            {
                if (n == null || n.tech == null) continue;
                string techID = n.tech.techID;
                if (Researched(techID))
                {
                    researched.Add(techID);
                    if (!free)
                        foreach (AvailablePart ap in Parts(techID))
                            if (!ResearchAndDevelopment.PartModelPurchased(ap)) toBuy.Add(Part(ap, false).Add("node", techID));
                }
                else if (ParentsMet(n)) next.Add(Node(n, false));
                if (a.Bool("all")) all.Add(new JObj().Add("id", techID).Add("title", Title(techID)).Add("cost", n.tech.scienceCost).Add("state", State(n)));
            }
            JObj o = Totals().Add("researched", researched).Add("next", next);
            if (!free) o.Add("to_buy", toBuy);
            if (a.Bool("all")) o.Add("all", all);
            return o;
        }

        static object Unlock(Args a)
        {
            ResearchAndDevelopment rnd = RnD();
            AtTheSpaceCentre();
            ProtoRDNode n = FindNode(Tree(), a.Str("id"), false);
            string techID = n.tech.techID, title = Title(techID);
            if (Researched(techID)) throw new ApiException("'" + title + "' is researched already.");
            if (!ParentsMet(n))
                throw new ApiException("'" + title + "' needs " + (n.AnyParentToUnlock && n.parents.Count > 1 ? "one of these" : "these") + " researched first: " + Missing(n) + ".");
            int cost = n.tech.scienceCost;
            float limit = Limit();
            if (cost > limit)
                throw new ApiException("The R&D building at its present level researches nodes of up to " + Math.Round(limit) + " science, and '" + title + "' costs " + cost + ". Upgrade the building first.");
            CurrencyModifierQuery query = CurrencyModifierQuery.RunQuery(TransactionReasons.RnDTechResearch, 0f, -cost, 0f);
            if (!query.CanAfford(Currency.Science))
                throw new ApiException("'" + title + "' costs " + cost + " science, and the save has " + Math.Round(rnd.Science, 1) + ".");

            float before = rnd.Science;
            rnd.AddScience(-cost, TransactionReasons.RnDTechResearch);
            rnd.UnlockProtoTechNode(n.tech);
            if (!Researched(techID))
            {
                rnd.AddScience(cost, TransactionReasons.RnDTechResearch);
                throw new ApiException("The game did not take the research of '" + title + "'; the science was given back.");
            }
            try { ResearchAndDevelopment.RefreshTechTreeUI(); } catch (Exception ex) { BridgeHost.LogWarn("research: " + ex.Message); }
            // FORK: cs55 -- the event carries a real RDTech, as the R&D building's does: LunaMultiplayer's listener reads
            //   host.techID, state, scienceCost and partsPurchased to share the research, and threw on a null host, so the
            //   AI's research was never shared (N23). The R&D building's nodes exist only in its scene, so a stand-in is
            //   made on a hidden object and destroyed after the event.
            FireResearched(n.tech, title);
            RefreshPartList();
            MilestoneApi.Note("researched: " + title + " (" + cost + " science)");
            return Totals().Add("researched", Node(n, false)).Add("science_before", Math.Round(before, 1));
        }

        /// <summary>The researched event for a node unlocked here, with a stand-in RDTech the listeners can read (cs55).</summary>
        static void FireResearched(ProtoTechNode tech, string title)
        {
            UnityEngine.GameObject go = null;
            try
            {
                go = new UnityEngine.GameObject("AIBridge research " + tech.techID);
                go.SetActive(false);
                RDTech host = go.AddComponent<RDTech>();
                host.techID = tech.techID;
                host.title = title;
                host.scienceCost = tech.scienceCost;
                host.state = RDTech.State.Available;
                host.partsPurchased = tech.partsPurchased != null ? new List<AvailablePart>(tech.partsPurchased) : new List<AvailablePart>();
                ownFire = true;
                GameEvents.OnTechnologyResearched.Fire(new GameEvents.HostTargetAction<RDTech, RDTech.OperationResult>(host, RDTech.OperationResult.Successful));
            }
            catch (Exception ex) { BridgeHost.LogWarn("research: " + ex.Message); }
            finally
            {
                ownFire = false;
                if (go != null) UnityEngine.Object.Destroy(go);
            }
        }

        /// <summary>True while this code fires the researched event (MilestoneApi then does not call it the player's).</summary>
        internal static bool ownFire;

        static object Buy(Args a)
        {
            ResearchAndDevelopment rnd = RnD();
            AtTheSpaceCentre();
            if (PartsComeFree()) throw new ApiException("In this game a part comes bought with its research: there is nothing to buy.");
            AvailablePart ap = PartCatalog.Find(a.Str("part"));
            if (!ResearchAndDevelopment.PartTechAvailable(ap))
                throw new ApiException("'" + ap.title + "' needs its research first: " + Title(ap.TechRequired) + " (" + ap.TechRequired + "). research with part gives its cost.");
            if (ResearchAndDevelopment.PartModelPurchased(ap)) throw new ApiException("'" + ap.title + "' is bought already.");
            ProtoTechNode node = rnd.GetTechState(ap.TechRequired);
            if (node == null || node.partsPurchased == null) throw new ApiException("The game has no record of the research for '" + ap.title + "'.");
            int cost = ap.entryCost;
            double before = Funding.Instance.Funds;
            if (ap.costsFunds && before < cost)
                throw new ApiException("'" + ap.title + "' costs " + cost + " funds to buy, and the save has " + Math.Round(before) + ".");

            node.partsPurchased.Add(ap);
            GameEvents.OnPartPurchased.Fire(ap);
            var withIt = new List<object>();
            if (!string.IsNullOrEmpty(ap.identicalParts))
                foreach (string raw in ap.identicalParts.Split(','))
                {
                    AvailablePart twin = PartLoader.getPartInfoByName(raw.Replace('_', '.').Trim());
                    if (twin == null || twin == ap || twin.TechRequired != ap.TechRequired || node.partsPurchased.Contains(twin)) continue;
                    twin.costsFunds = false;
                    try { node.partsPurchased.Add(twin); GameEvents.OnPartPurchased.Fire(twin); }
                    finally { twin.costsFunds = true; }
                    withIt.Add(new JObj().Add("name", twin.name).Add("title", twin.title));
                }
            RefreshPartList();
            MilestoneApi.Note("part bought: " + ap.title + " (" + cost + " funds)");
            JObj o = Totals().Add("bought", Part(ap, false)).Add("funds_before", Math.Round(before));
            if (withIt.Count > 0) o.Add("with_it", withIt);
            return o;
        }

        /// <summary>The save's science and funds, the R&D building's cost limit, and whether parts come with their research.</summary>
        static JObj Totals()
        {
            float limit = Limit();
            var o = new JObj().Add("science", Math.Round(ResearchAndDevelopment.Instance.Science, 1));
            if (Funding.Instance != null) o.Add("funds", Math.Round(Funding.Instance.Funds));
            return o.Add("rnd_cost_limit", limit >= 1e6f ? null : (object)Math.Round(limit))
                .Add("parts_come_with_research", PartsComeFree());
        }

        static JObj Node(ProtoRDNode n, bool full)
        {
            string techID = n.tech.techID;
            bool researched = Researched(techID);
            var o = new JObj().Add("id", techID).Add("title", Title(techID)).Add("cost", n.tech.scienceCost).Add("state", State(n));
            if (!researched && ParentsMet(n))
            {
                string why = WhyNot(n);
                o.Add("can_research_now", why == null);
                if (why != null) o.Add("why_not", why);
            }
            var parts = new List<object>();
            foreach (AvailablePart ap in Parts(techID)) parts.Add(Part(ap, researched));
            o.Add("parts", parts);
            if (!full) return o;

            var parents = new List<object>();
            if (n.parents != null) foreach (ProtoRDNode p in n.parents) if (p?.tech != null) parents.Add(Brief(p));
            o.Add("parents", parents);
            if (n.parents != null && n.parents.Count > 1) o.Add("any_parent_will_do", n.AnyParentToUnlock);
            var children = new List<object>();
            if (n.children != null) foreach (ProtoRDNode c in n.children) if (c?.tech != null) children.Add(Brief(c));
            o.Add("children", children);
            return o;
        }

        static JObj Brief(ProtoRDNode n) => new JObj().Add("id", n.tech.techID).Add("title", Title(n.tech.techID)).Add("cost", n.tech.scienceCost).Add("state", State(n));

        static JObj Part(AvailablePart ap, bool researched)
        {
            var o = new JObj().Add("name", ap.name).Add("title", ap.title).Add("entry_cost", ap.entryCost);
            if (researched && !PartsComeFree()) o.Add("bought", ResearchAndDevelopment.PartModelPurchased(ap));
            return o;
        }

        static string State(ProtoRDNode n) => Researched(n.tech.techID) ? "researched" : ParentsMet(n) ? "next" : "parents first";

        /// <summary>Why a node whose parents are researched cannot be researched now; null when it can.</summary>
        static string WhyNot(ProtoRDNode n)
        {
            int cost = n.tech.scienceCost;
            float limit = Limit();
            if (cost > limit) return "over the R&D building's limit of " + Math.Round(limit) + " science: upgrade the building";
            float science = ResearchAndDevelopment.Instance.Science;
            if (science < cost) return "needs " + Math.Round(cost - science, 1) + " more science";
            return null;
        }

        static bool Researched(string techID) => ResearchAndDevelopment.GetTechnologyState(techID) == RDTech.State.Available;

        /// <summary>The R&D building's own rule: all the parents researched, or any one where the tree says any will do.</summary>
        static bool ParentsMet(ProtoRDNode n)
        {
            if (n.parents == null || n.parents.Count == 0) return true;
            int done = 0;
            foreach (ProtoRDNode p in n.parents) if (p?.tech != null && Researched(p.tech.techID)) done++;
            return n.AnyParentToUnlock ? done > 0 : done == n.parents.Count;
        }

        static string Missing(ProtoRDNode n)
        {
            var names = new List<string>();
            foreach (ProtoRDNode p in n.parents)
                if (p?.tech != null && !Researched(p.tech.techID)) names.Add(Title(p.tech.techID) + " (" + p.tech.techID + ", " + p.tech.scienceCost + " science)");
            return string.Join(", ", names.ToArray());
        }

        static List<AvailablePart> Parts(string techID)
        {
            var list = new List<AvailablePart>();
            foreach (AvailablePart ap in PartLoader.LoadedPartsList)
                if (ap != null && ap.TechRequired == techID && PartCatalog.IsUsable(ap)) list.Add(ap);
            return list;
        }

        static string Title(string techID)
        {
            string t = ResearchAndDevelopment.GetTechnologyTitle(techID);
            return string.IsNullOrEmpty(t) ? techID : Localizer.Format(t);
        }

        static float Limit() =>
            GameVariables.Instance.GetScienceCostLimit(ScenarioUpgradeableFacilities.GetFacilityLevel(SpaceCenterFacility.ResearchAndDevelopment));

        /// <summary>No funds (a science game), or the difficulty setting that buys a node's parts with its research.</summary>
        static bool PartsComeFree() => Funding.Instance == null || HighLogic.CurrentGame.Parameters.Difficulty.BypassEntryPurchaseAfterResearch;

        static void AtTheSpaceCentre()
        {
            if (HighLogic.LoadedScene != GameScenes.SPACECENTER && HighLogic.LoadedScene != GameScenes.EDITOR)
                throw new ApiException("Research and buying parts are done at the space centre or in the VAB or SPH, not in " + HighLogic.LoadedScene.ToString().ToLowerInvariant() + ": go there first.");
        }

        static void RefreshPartList()
        {
            try { if (EditorPartList.Instance != null) EditorPartList.Instance.Refresh(); }
            catch (Exception ex) { BridgeHost.LogWarn("research: " + ex.Message); }
        }

        /// <summary>A node by its id (any case) or, unless the id must match, a unique part of its title.</summary>
        static ProtoRDNode FindNode(ProtoRDNode[] tree, string query, bool idOnly)
        {
            if (string.IsNullOrEmpty(query)) throw new ApiException("Say which node: its id from research, or a unique part of its title.");
            string want = query.Trim().ToLowerInvariant();
            var byTitle = new List<ProtoRDNode>();
            foreach (ProtoRDNode n in tree)
            {
                if (n?.tech == null) continue;
                if (n.tech.techID.ToLowerInvariant() == want) return n;
                if (!idOnly && Title(n.tech.techID).ToLowerInvariant().Contains(want)) byTitle.Add(n);
            }
            if (byTitle.Count == 1) return byTitle[0];
            if (byTitle.Count == 0) throw new ApiException("No node in the tech tree matches '" + query + "'. research with all: true lists them.");
            var names = new List<string>();
            foreach (ProtoRDNode n in byTitle) names.Add(n.tech.techID + " '" + Title(n.tech.techID) + "'");
            throw new ApiException("'" + query + "' matches " + byTitle.Count + " nodes; give the id of one: " + string.Join(", ", names.ToArray()));
        }
    }
}
//=====================================================================================\
// Change Log (oldest first; add new entries at the end)
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-02 - 1.0.0: First version, change set cs03 (the owner: "please write up CS03 and code
//                     it").
// 2026-12-02 - 1.0.1: Each node of the tree once: with the R&D building open the game's
//                     list holds every node twice, the copies without parents, and research
//                     listed all 63 unresearched nodes as next (bridge_check, cs10's try).
// 2026-12-07 - 1.1.0: The researched event carries a stand-in RDTech (techID, state, cost,
//                     parts), so LunaMultiplayer shares the AI's research; it threw on the
//                     null host and the research stayed in one game (N23, r3 Test 2 C8);
//                     change set cs55.
//-------------------------------------------------------------------------------------/
