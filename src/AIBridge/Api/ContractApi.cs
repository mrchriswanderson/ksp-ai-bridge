//=====================================================================================\
// Project: KSP AI Bridge (fork)
//    Repo: ksp-ai-bridge
//    File: src/AIBridge/Api/ContractApi.cs
// Version: 1.4.0
// Changed: 2026-12-08 05:10:16 PM PST
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// Notes:
//   Career contracts for the AI: the commands contracts, contract_accept, contract_decline
//   and contract_cancel, and the contract news in the flight's event log (ksp_events).
//   Targets are read from each objective by the type of what it holds (a body, a part, an
//   orbit, a waypoint, a situation, a world-first milestone), so a mod's contract types
//   are described too.
//   FORK: cs02 -- CustomCodeDoc/change-sets/cs02-contracts.md
//   FORK: cs03 -- CustomCodeDoc/change-sets/cs03-research-and-milestones.md (the milestone)
//-------------------------------------------------------------------------------------/
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text.RegularExpressions;
using AIBridge.Pilot;
using Contracts;
using UnityEngine;

namespace AIBridge.Api
{
    /// <summary>Career contracts: what is on offer and active, with every objective and its target; accept, decline, cancel.</summary>
    public static class ContractApi
    {
        public static void Register(BridgeHost host)
        {
            Rpc.Sync("contracts", "Career contracts on offer and active: pay, deadlines, every objective with its state and target. params: {finished: also the finished ones, id: one contract in full, detail: the offers in full too}", List).AlwaysAllowed = true;
            Rpc.Sync("contract_accept", "Accept an offered contract (Mission Control's limit on active contracts applies). params: {id} (from contracts, or a unique part of the title)", Accept);
            Rpc.Sync("contract_decline", "Decline an offered contract. params: {id}", Decline);
            Rpc.Sync("contract_cancel", "Cancel an active contract, which costs its failure penalties. params: {id, confirm: true}", Cancel);
            if (host.GetComponent<ContractWatch>() == null) host.gameObject.AddComponent<ContractWatch>();
        }

        static ContractSystem Contracts()
        {
            if (HighLogic.CurrentGame == null || HighLogic.CurrentGame.Mode != Game.Modes.CAREER)
                throw new ApiException("There are contracts only in a career game.");
            if (ContractSystem.Instance == null)
                throw new ApiException("The contracts are not loaded here: they are in the space centre, the editors, flight and the tracking station.");
            return ContractSystem.Instance;
        }

        static object List(Args a)
        {
            ContractSystem system = Contracts();
            string id = a.Str("id");
            if (!string.IsNullOrEmpty(id)) return Describe(Find(system, id, null), true);

            var active = new List<object>();
            var offered = new List<object>();
            foreach (Contract c in system.Contracts)
            {
                if (c == null) continue;
                if (c.ContractState == Contract.State.Active) active.Add(Describe(c, false));
                else if (c.ContractState == Contract.State.Offered) offered.Add(a.Bool("detail") ? (object)Describe(c, false) : OneLine(c)); // FORK: R4-46 (r4)
            }
            JObj o = Totals(system).Add("active", active).Add("offered", offered);
            if (a.Bool("finished"))
            {
                var finished = new List<object>();
                foreach (Contract c in system.ContractsFinished)
                    if (c != null) finished.Add(new JObj().Add("id", Id(c)).Add("title", Plain(c.Title)).Add("state", c.ContractState.ToString()));
                o.Add("finished", finished);
            }
            return o;
        }

        static object Accept(Args a)
        {
            ContractSystem system = Contracts();
            Contract c = Find(system, a.Str("id"), Contract.State.Offered);
            int limit = Limit(), count = system.GetActiveContractCount();
            if (!c.AutoAccept && count >= limit)
                throw new ApiException("Mission Control takes " + limit + " active contracts at its present level, and " + count + " are active: complete or cancel one first, or upgrade Mission Control.");
            double funds = Funds();
            c.Accept();
            if (c.ContractState != Contract.State.Active)
                throw new ApiException("The game did not accept '" + Plain(c.Title) + "': it is " + c.ContractState + ".");
            return Totals(system).Add("accepted", Describe(c, false)).Add("funds_before", Math.Round(funds));
        }

        static object Decline(Args a)
        {
            ContractSystem system = Contracts();
            Contract c = Find(system, a.Str("id"), Contract.State.Offered);
            if (!c.CanBeDeclined()) throw new ApiException("'" + Plain(c.Title) + "' cannot be declined.");
            double funds = Funds(), reputation = Reputation();
            c.Decline();
            return Totals(system).Add("declined", Plain(c.Title)).Add("state", c.ContractState.ToString())
                .Add("funds_before", Math.Round(funds)).Add("reputation_before", Math.Round(reputation, 1));
        }

        static object Cancel(Args a)
        {
            ContractSystem system = Contracts();
            Contract c = Find(system, a.Str("id"), Contract.State.Active);
            if (!c.CanBeCancelled()) throw new ApiException("'" + Plain(c.Title) + "' cannot be cancelled.");
            if (!a.Bool("confirm"))
                throw new ApiException("Cancelling '" + Plain(c.Title) + "' costs its failure penalties (" + Math.Round(c.FundsFailure) + " funds, "
                    + Math.Round(c.ReputationFailure, 1) + " reputation). Ask the player, then send confirm: true.");
            double funds = Funds(), reputation = Reputation();
            c.Cancel();
            return Totals(system).Add("cancelled", Plain(c.Title)).Add("state", c.ContractState.ToString())
                .Add("funds_before", Math.Round(funds)).Add("reputation_before", Math.Round(reputation, 1));
        }

        /// <summary>The save's money, reputation and science, and how many contracts are active against Mission Control's limit.</summary>
        static JObj Totals(ContractSystem system)
        {
            int limit = Limit();
            return new JObj()
                .Add("funds", Math.Round(Funds()))
                .Add("reputation", Math.Round(Reputation(), 1))
                .Add("science", ResearchAndDevelopment.Instance != null ? Math.Round(ResearchAndDevelopment.Instance.Science, 1) : 0)
                .Add("active_count", system.GetActiveContractCount())
                .Add("active_limit", limit >= 1000 ? null : (object)limit);
        }

        static int Limit() =>
            GameVariables.Instance.GetActiveContractsLimit(ScenarioUpgradeableFacilities.GetFacilityLevel(SpaceCenterFacility.MissionControl));

        static double Funds() => Funding.Instance != null ? Funding.Instance.Funds : 0;
        static double Reputation() => global::Reputation.Instance != null ? global::Reputation.Instance.reputation : 0;

        /// <summary>The first 8 characters of the contract's GUID: short to type, unique in practice.</summary>
        static string Id(Contract c) => c.ContractGuid.ToString("N").Substring(0, 8);

        /// <summary>A contract by its id or a unique part of its title, in the given state (any state when null).</summary>
        static Contract Find(ContractSystem system, string id, Contract.State? state)
        {
            if (string.IsNullOrEmpty(id)) throw new ApiException("Say which contract: its id from contracts, or a unique part of its title.");
            var pool = new List<Contract>();
            foreach (Contract c in system.Contracts) if (c != null) pool.Add(c);
            if (state == null) foreach (Contract c in system.ContractsFinished) if (c != null) pool.Add(c);

            string want = id.Trim().ToLowerInvariant();
            Contract found = null;
            if (want.Length >= 4 && Regex.IsMatch(want, "^[0-9a-f]+$"))
            {
                List<Contract> byId = pool.FindAll(c => c.ContractGuid.ToString("N").StartsWith(want, StringComparison.Ordinal));
                if (byId.Count == 1) found = byId[0];
            }
            if (found == null)
            {
                List<Contract> byTitle = pool.FindAll(c => Plain(c.Title).ToLowerInvariant().Contains(want) && (state == null || c.ContractState == state));
                if (byTitle.Count == 0) throw new ApiException("No contract matches '" + id + "'" + (state != null ? " among those " + state.ToString().ToLowerInvariant() : "") + ". contracts lists them.");
                if (byTitle.Count > 1)
                {
                    var names = new List<string>();
                    foreach (Contract c in byTitle) names.Add(Id(c) + " '" + Plain(c.Title) + "'");
                    throw new ApiException("'" + id + "' matches " + byTitle.Count + " contracts; give the id of one: " + string.Join(", ", names.ToArray()));
                }
                found = byTitle[0];
            }
            if (state != null && found.ContractState != state)
                throw new ApiException("'" + Plain(found.Title) + "' is " + found.ContractState.ToString().ToLowerInvariant() + ", not " + state.ToString().ToLowerInvariant() + ".");
            return found;
        }

        static JObj Describe(Contract c, bool full)
        {
            var o = new JObj()
                .Add("id", Id(c))
                .Add("title", Plain(c.Title))
                .Add("type", c.GetType().Name)
                .Add("agent", c.Agent != null ? c.Agent.Name : null)
                .Add("prestige", c.Prestige.ToString())
                .Add("state", c.ContractState.ToString())
                .Add("synopsis", Plain(c.Synopsys))
                .Add("funds", new JObj().Add("advance", Math.Round(c.FundsAdvance)).Add("completion", Math.Round(c.FundsCompletion)).Add("failure", Math.Round(c.FundsFailure)))
                .Add("reputation", new JObj().Add("completion", Math.Round(c.ReputationCompletion, 1)).Add("failure", Math.Round(c.ReputationFailure, 1)))
                .Add("science", Math.Round(c.ScienceCompletion, 1));
            double now = Planetarium.GetUniversalTime();
            if (c.ContractState == Contract.State.Active && c.DateDeadline > 0) o.Add("deadline_in_days", Days(c.DateDeadline - now));
            if (c.ContractState == Contract.State.Offered && c.DateExpire > 0) o.Add("expires_in_days", Days(c.DateExpire - now));
            if (c.ContractState == Contract.State.Offered) o.Add("can_decline", c.CanBeDeclined());
            if (c.ContractState == Contract.State.Active) o.Add("can_cancel", c.CanBeCancelled());
            if (full) o.Add("description", Plain(c.Description));

            var objectives = new List<object>();
            for (int i = 0; i < c.ParameterCount; i++) objectives.Add(Objective(c.GetParameter(i)));
            o.Add("objectives", objectives);
            // FORK: cs54 -- an objective's own reward is paid when it is met, apart from the completion (N21)
            double pf = 0, ps = 0, pr = 0;
            for (int i = 0; i < c.ParameterCount; i++) SumRewards(c.GetParameter(i), ref pf, ref ps, ref pr);
            o.Add("if_all_done", new JObj()
                .Add("funds", Math.Round(c.FundsAdvance + c.FundsCompletion + pf))
                .Add("science", Math.Round(c.ScienceCompletion + ps, 1))
                .Add("reputation", Math.Round(c.ReputationCompletion + pr, 1))
                .Add("note", "advance + completion + every objective's own reward (optional ones too); paid ones included"));
            JObj targets = Targets(c);
            if (targets.Count > 0) o.Add("targets", targets);
            return o;
        }

        // FORK: R4-46 (r4) -- an offer in one line unless detail=true: a list of ten offers in full was ~6,700 characters
        /// <summary>An offer in one line: id, title, what it pays in all, when the offer ends.</summary>
        static string OneLine(Contract c)
        {
            double pf = 0, ps = 0, pr = 0;
            for (int i = 0; i < c.ParameterCount; i++) SumRewards(c.GetParameter(i), ref pf, ref ps, ref pr);
            string line = Id(c) + ": " + Plain(c.Title) + " -- advance " + Math.Round(c.FundsAdvance) + "; all done " + Math.Round(c.FundsAdvance + c.FundsCompletion + pf) + " funds";
            if (c.ScienceCompletion + ps > 0) line += ", " + Math.Round(c.ScienceCompletion + ps, 1) + " science";
            if (c.ReputationCompletion + pr > 0) line += ", " + Math.Round(c.ReputationCompletion + pr, 1) + " reputation";
            if (c.DateExpire > 0) line += "; offer ends in " + Days(c.DateExpire - Planetarium.GetUniversalTime()) + " days";
            return line;
        }

        static JObj Objective(ContractParameter p)
        {
            var o = new JObj().Add("title", Plain(p.Title)).Add("state", p.State.ToString());
            if (p.Optional) o.Add("optional", true);
            // FORK: cs54 -- the objective's own reward and penalty (N21)
            if (p.FundsCompletion != 0 || p.ScienceCompletion != 0 || p.ReputationCompletion != 0 || p.FundsFailure != 0 || p.ReputationFailure != 0)
                o.Add("reward", new JObj()
                    .Add("funds", Math.Round(p.FundsCompletion)).Add("science", Math.Round(p.ScienceCompletion, 1)).Add("reputation", Math.Round(p.ReputationCompletion, 1))
                    .Add("funds_failure", Math.Round(p.FundsFailure)).Add("reputation_failure", Math.Round(p.ReputationFailure, 1)));
            JObj targets = Targets(p);
            if (targets.Count > 0) o.Add("targets", targets);
            if (p.ParameterCount > 0)
            {
                var subs = new List<object>();
                for (int i = 0; i < p.ParameterCount; i++) subs.Add(Objective(p.GetParameter(i)));
                o.Add("objectives", subs);
            }
            return o;
        }

        // FORK: cs54 -- the objectives' own rewards, sub-objectives included (N21)
        static void SumRewards(ContractParameter p, ref double f, ref double sc, ref double r)
        {
            f += p.FundsCompletion; sc += p.ScienceCompletion; r += p.ReputationCompletion;
            for (int i = 0; i < p.ParameterCount; i++) SumRewards(p.GetParameter(i), ref f, ref sc, ref r);
        }

        /// <summary>
        /// What a contract or an objective holds that says where to go or what to do, found by the type of each field (a body,
        /// a part, an orbit, a waypoint, a situation, a milestone) rather than by its name, so that every contract type is read the same way.
        /// </summary>
        static JObj Targets(object holder)
        {
            var bodies = new List<object>();
            var parts = new List<object>();
            var orbits = new List<object>();
            var waypoints = new List<object>();
            var situations = new List<object>();
            var milestones = new List<object>();
            var seen = new HashSet<object>();
            double? tolerance = null;

            for (Type t = holder.GetType(); t != null && t != typeof(ContractParameter) && t != typeof(Contract) && t != typeof(object); t = t.BaseType)
            {
                foreach (FieldInfo f in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    object v;
                    try { v = f.GetValue(holder); }
                    catch (Exception) { continue; }
                    if (v == null) continue;
                    if (f.Name == "deviationWindow" && (v is float || v is double)) { tolerance = Convert.ToDouble(v); continue; }
                    if (v is string || !(v is IEnumerable list)) { Collect(v, bodies, parts, orbits, waypoints, situations, milestones, seen); continue; }
                    int n = 0;
                    foreach (object item in list)
                    {
                        if (item == null) continue;
                        if (++n > 20) break;
                        Collect(item, bodies, parts, orbits, waypoints, situations, milestones, seen);
                    }
                }
            }

            var o = new JObj();
            if (bodies.Count > 0) o.Add("bodies", bodies);
            if (parts.Count > 0) o.Add("parts", parts);
            if (orbits.Count > 0) o.Add("orbits", orbits);
            if (tolerance != null) o.Add("orbit_tolerance", Math.Round(tolerance.Value, 3));
            if (waypoints.Count > 0) o.Add("waypoints", waypoints);
            if (situations.Count > 0) o.Add("situations", situations);
            if (milestones.Count > 0) o.Add("milestones", milestones);
            return o;
        }

        static void Collect(object v, List<object> bodies, List<object> parts, List<object> orbits, List<object> waypoints, List<object> situations, List<object> milestones, HashSet<object> seen)
        {
            if (v is OrbitDriver driver) v = driver.orbit;
            if (v == null || !(v is Vessel.Situations) && !seen.Add(v)) return;
            switch (v)
            {
                case CelestialBody body:
                    if (!bodies.Contains(body.bodyName)) bodies.Add(body.bodyName);
                    break;
                case AvailablePart part:
                    parts.Add(new JObj().Add("name", part.name).Add("title", part.title));
                    break;
                case Orbit orbit:
                    if (orbit.referenceBody == null) break;
                    orbits.Add(new JObj()
                        .Add("body", orbit.referenceBody.bodyName)
                        .Add("apoapsis_m", Math.Round(orbit.ApA))
                        .Add("periapsis_m", Math.Round(orbit.PeA))
                        .Add("inclination_deg", Math.Round(orbit.inclination, 2))
                        .Add("eccentricity", Math.Round(orbit.eccentricity, 4))
                        .Add("ascending_node_deg", Math.Round(orbit.LAN, 2))
                        .Add("argument_of_periapsis_deg", Math.Round(orbit.argumentOfPeriapsis, 2)));
                    break;
                case FinePrint.Waypoint w:
                    waypoints.Add(new JObj()
                        .Add("name", w.name)
                        .Add("body", w.celestialName)
                        .Add("latitude", Math.Round(w.latitude, 4))
                        .Add("longitude", Math.Round(w.longitude, 4))
                        .Add("altitude_m", Math.Round(w.altitude)));
                    break;
                case Vessel.Situations s:
                    if ((int)s != 0 && !situations.Contains(s.ToString())) situations.Add(s.ToString());
                    break;
                case FinePrint.Utilities.ProgressMilestone m:
                    // (a world-first contract's one objective, whose title is only "Achieve goal")
                    milestones.Add(new JObj()
                        .Add("goal", m.type.ToString())
                        .Add("body", m.body != null ? m.body.bodyName : null)
                        .Add("crew", m.manned == FinePrint.Utilities.MannedStatus.MANNED ? "crewed" : m.manned == FinePrint.Utilities.MannedStatus.UNMANNED ? "uncrewed" : "either"));
                    break;
            }
        }

        static double Days(double seconds) => Math.Round(seconds / (GameSettings.KERBIN_TIME ? 21600.0 : 86400.0), 1);

        /// <summary>The game's rich text without its tags.</summary>
        internal static string Plain(string s) => string.IsNullOrEmpty(s) ? s : Regex.Replace(s, "<[^>]+>", "").Trim();
    }

    /// <summary>
    /// Puts contract news into the flight's event log, where ksp_events and ksp_wait report it. It lives on the bridge's own
    /// object, so a hot reload, which destroys that object, unhooks it with it.
    /// </summary>
    public sealed class ContractWatch : MonoBehaviour
    {
        readonly Dictionary<ContractParameter, ParameterState> told = new Dictionary<ContractParameter, ParameterState>();

        void Start()
        {
            GameEvents.Contract.onParameterChange.Add(OnParameter);
            GameEvents.Contract.onAccepted.Add(OnAccepted);
            GameEvents.Contract.onCompleted.Add(OnCompleted);
            GameEvents.Contract.onFailed.Add(OnFailed);
            GameEvents.Contract.onCancelled.Add(OnCancelled);
            GameEvents.Contract.onDeclined.Add(OnDeclined);
        }

        void OnDestroy()
        {
            GameEvents.Contract.onParameterChange.Remove(OnParameter);
            GameEvents.Contract.onAccepted.Remove(OnAccepted);
            GameEvents.Contract.onCompleted.Remove(OnCompleted);
            GameEvents.Contract.onFailed.Remove(OnFailed);
            GameEvents.Contract.onCancelled.Remove(OnCancelled);
            GameEvents.Contract.onDeclined.Remove(OnDeclined);
        }

        /// <summary>
        /// An objective's state, both ways: the game marks some done and not done again while the contract runs (a part
        /// test's altitude and speed windows, as the craft goes in and out of them), so "no longer met" is news as much as
        /// "now met": the moment every one of them is met at once is the moment to act.
        /// </summary>
        void OnParameter(Contract c, ContractParameter p)
        {
            if (c == null || p == null) return;
            told.TryGetValue(p, out ParameterState was);      // (Incomplete when nothing has been told of it yet)
            if (p.State == was) return;
            if (told.Count > 500) told.Clear();
            told[p] = p.State;
            string what = ContractApi.Plain(p.Title) + " (" + ContractApi.Plain(c.Title) + ")";
            if (p.State == ParameterState.Complete) Note("contract objective now met: " + what);
            else if (p.State == ParameterState.Failed) Note("contract objective failed: " + what);
            else if (was == ParameterState.Complete) Note("contract objective no longer met: " + what);
        }

        // FORK: N29 -- a change another game made, applied here by LunaMultiplayer, is named as the other game's
        static string By() => Multiplayer.ApplyingReceivedContract() ? " (by another game, received)" : "";
        void OnAccepted(Contract c) => Note("contract accepted" + By() + ": " + ContractApi.Plain(c?.Title));
        void OnCompleted(Contract c) => Note("contract completed" + By() + ": " + ContractApi.Plain(c?.Title) + (c == null ? "" : " (paid " + Math.Round(c.FundsCompletion)
            + " funds, " + Math.Round(c.ReputationCompletion, 1) + " reputation, " + Math.Round(c.ScienceCompletion, 1) + " science)"));
        void OnFailed(Contract c) => Note("contract failed" + By() + ": " + ContractApi.Plain(c?.Title));
        void OnCancelled(Contract c) => Note("contract cancelled" + By() + ": " + ContractApi.Plain(c?.Title));
        void OnDeclined(Contract c) => Note("contract declined" + By() + ": " + ContractApi.Plain(c?.Title));

        static void Note(string text)
        {
            BridgeHost.Log(text);
            try { Autopilot.I?.Log?.Add(text); }
            catch (Exception ex) { BridgeHost.LogWarn("contracts: " + ex.Message); }
        }
    }
}
//=====================================================================================\
// Change Log (oldest first; add new entries at the end)
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-01 - 1.0.0: First version, change set cs02 (the owner: "Is there any way to change
//                     the code to allow for it to pick contracts?").
// 2026-12-02 - 1.1.0: A world-first contract's objective names its milestone (the goal, the
//                     world, crewed or not) where it read only "Achieve goal"; change set
//                     cs03 (the owner: "Does the MCP have access to the 'World First
//                     Milestones'?").
// 2026-12-02 - 1.2.0: Objectives reported both ways, "now met" and "no longer met", where
//                     only "done" was (a part test's windows were reported done again at each
//                     entry, and never left); change set cs02 (the owner: "Yes make the change").
// 2026-12-07 - 1.3.0: Each objective's own reward ("reward": funds, science, reputation and the
//                     failure values) and the contract's "if_all_done" total; change set cs54
//                     (N21: a world-first contract paid 6400 for its goal on top of its
//                     completion, which the list did not show; a test player, via a developer).
// 2026-12-07 - 1.3.1: A contract event applied from another game (LunaMultiplayer's receive)
//                     says "(by another game, received)", so this game's AI does not read
//                     it as its own (N29, r3 Test 3 C4-P2).
// 2026-12-08 - 1.4.0: R4-46 (token diet): the offers in list as one line each (id, title,
//                     what all of it pays, when the offer ends) unless detail=true; id
//                     gives one contract in full as before.
//-------------------------------------------------------------------------------------/
