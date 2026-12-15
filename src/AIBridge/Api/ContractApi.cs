//=====================================================================================\
// Project: KSP AI Bridge (fork)
//    Repo: ksp-ai-bridge
//    File: src/AIBridge/Api/ContractApi.cs
// Version: 1.5.0
// Changed: 2026-12-10 04:05:54 PM PST
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// Notes:
//   Career contracts for the AI: the commands contracts, contract_accept, contract_decline
//   and contract_cancel, and the contract news in the flight's event log (ksp_events).
//   Targets are read from each objective by the type of what it holds (a body, a part, an
//   orbit, a waypoint, a situation, a world-first milestone), so a mod's contract types
//   are described too.
//   FORK: cs02
//   FORK: cs03 -- the milestone
//   FORK: R4-145 (r4) -- objectives told once held; quiet when they come and go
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
            // FORK: R4-62 (r4) -- an offer's deadline: the days it gives once accepted (offers showed only when the offer ends)
            if (c.ContractState == Contract.State.Offered) o.Add("deadline_after_accepting_days", c.TimeDeadline > 0 ? (object)Days(c.TimeDeadline) : "none");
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
            line += c.TimeDeadline > 0 ? "; " + Days(c.TimeDeadline) + " days to finish once accepted" : "; no deadline once accepted";   // FORK: R4-62 (r4)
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
            string testBy = TestBy(p);   // FORK: R4-98 (r4)
            if (testBy != null) o.Add("test_by", testBy);
            if (p.ParameterCount > 0)
            {
                var subs = new List<object>();
                for (int i = 0; i < p.ParameterCount; i++) subs.Add(Objective(p.GetParameter(i)));
                o.Add("objectives", subs);
            }
            return o;
        }

        /// <summary>FORK: R4-98 (r4) -- how a part test counts, from the part's ModuleTestSubject: a decoupler's test counts only when it is
        /// staged (useStaging, no Run Test button), and its part-menu Decouple did not count (a TS-12 separator test).</summary>
        static string TestBy(ContractParameter p)
        {
            if (!(p is Contracts.Parameters.PartTest pt) || pt.tgtPartInfo == null || pt.tgtPartInfo.partPrefab == null) return null;
            if (pt.hauled) return "carry the part there; no test is run";
            ModuleTestSubject t = pt.tgtPartInfo.partPrefab.FindModuleImplementing<ModuleTestSubject>();
            if (t == null) return null;
            if (t.useStaging && !t.useEvent) return "stage it there (ksp_control stage=true, or a flight plan's staging step): its own part-menu button (Decouple, Activate) does not count";
            if (t.useEvent && !t.useStaging) return "its Run Test button there (ksp_part_action do=\"Run Test\"); staging does not count";
            if (t.useEvent && t.useStaging) return "stage it there, or its Run Test button (ksp_part_action do=\"Run Test\")";
            return null;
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
        /// <summary>
        /// FORK: R4-297 (r4) -- the orbits active contracts ask for around a world (contract title, orbit), for ksp_plan correct to set its
        /// planes against: a correction to a polar orbit took the polar plane flown the other way (LAN 163.8 where the contract wanted 343.7).
        /// Empty outside a career game or with the contracts not loaded.
        /// </summary>
        internal static List<KeyValuePair<string, Orbit>> ActiveOrbits(CelestialBody body)
        {
            var found = new List<KeyValuePair<string, Orbit>>();
            if (body == null || HighLogic.CurrentGame == null || HighLogic.CurrentGame.Mode != Game.Modes.CAREER || ContractSystem.Instance == null || ContractSystem.Instance.Contracts == null) return found;
            foreach (Contract c in ContractSystem.Instance.Contracts)
            {
                if (c == null || c.ContractState != Contract.State.Active) continue;
                var orbits = new List<Orbit>();
                Targets(c, orbits);
                for (int i = 0; i < c.ParameterCount; i++) WalkOrbits(c.GetParameter(i), orbits, 0);
                var seen = new HashSet<Orbit>();
                foreach (Orbit o in orbits) if (o != null && o.referenceBody == body && seen.Add(o)) found.Add(new KeyValuePair<string, Orbit>(Plain(c.Title), o));
            }
            return found;
        }

        static void WalkOrbits(ContractParameter p, List<Orbit> orbits, int depth)
        {
            if (p == null || depth > 6) return;
            Targets(p, orbits);
            for (int i = 0; i < p.ParameterCount; i++) WalkOrbits(p.GetParameter(i), orbits, depth + 1);
        }

        static JObj Targets(object holder, List<Orbit> orbitsOut = null)
        {
            var bodies = new List<object>();
            var parts = new List<object>();
            var orbits = new List<object>();
            var waypoints = new List<object>();
            var situations = new List<object>();
            var milestones = new List<object>();
            var seen = new HashSet<object>();
            double? tolerance = null;
            var orbitsRead = new List<Orbit>();   // FORK: R4-62 (r4)

            for (Type t = holder.GetType(); t != null && t != typeof(ContractParameter) && t != typeof(Contract) && t != typeof(object); t = t.BaseType)
            {
                foreach (FieldInfo f in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    object v;
                    try { v = f.GetValue(holder); }
                    catch (Exception) { continue; }
                    if (v == null) continue;
                    if (f.Name == "deviationWindow" && (v is float || v is double)) { tolerance = Convert.ToDouble(v); continue; }
                    if (v is string || !(v is IEnumerable list)) { Collect(v, bodies, parts, orbits, waypoints, situations, milestones, seen, orbitsRead); continue; }
                    int n = 0;
                    foreach (object item in list)
                    {
                        if (item == null) continue;
                        if (++n > 20) break;
                        Collect(item, bodies, parts, orbits, waypoints, situations, milestones, seen, orbitsRead);
                    }
                }
            }

            orbitsOut?.AddRange(orbitsRead);   // FORK: R4-297 (r4)
            var o = new JObj();
            if (bodies.Count > 0) o.Add("bodies", bodies);
            if (parts.Count > 0) o.Add("parts", parts);
            if (orbits.Count > 0) o.Add("orbits", orbits);
            if (tolerance != null) o.Add("orbit_tolerance", Math.Round(tolerance.Value, 3));
            // FORK: R4-62 (r4) -- what the tolerance means (a percent, not metres or degrees), read from VesselUtilities.VesselAtOrbit
            if (tolerance != null && orbitsRead.Count > 0) o.Add("orbit_tolerance_means", ToleranceMeans(orbitsRead[0], tolerance.Value));
            if (waypoints.Count > 0) o.Add("waypoints", waypoints);
            if (situations.Count > 0) o.Add("situations", situations);
            if (milestones.Count > 0) o.Add("milestones", milestones);
            return o;
        }

        static void Collect(object v, List<object> bodies, List<object> parts, List<object> orbits, List<object> waypoints, List<object> situations, List<object> milestones, HashSet<object> seen,
            List<Orbit> orbitsRead)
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
                    var oo = new JObj()
                        .Add("body", orbit.referenceBody.bodyName)
                        .Add("apoapsis_m", Math.Round(orbit.ApA))
                        .Add("periapsis_m", Math.Round(orbit.PeA))
                        .Add("inclination_deg", Math.Round(orbit.inclination, 2))
                        .Add("eccentricity", Math.Round(orbit.eccentricity, 4))
                        .Add("ascending_node_deg", Math.Round(orbit.LAN, 2))
                        .Add("argument_of_periapsis_deg", Math.Round(orbit.argumentOfPeriapsis, 2));
                    // FORK: R4-62 (r4) -- an equatorial target is checked on its periapsis longitude, the angle the game compares
                    if (Equatorial(orbit)) oo.Add("periapsis_longitude_deg", Math.Round(PeriapsisLongitude(orbit), 2));
                    orbits.Add(oo);
                    orbitsRead.Add(orbit);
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

        // FORK: R4-62 (r4) -- the game's orbit check (FinePrint VesselUtilities.VesselAtOrbit, read from its IL): the tolerance is a percent
        // (a value of 1 or less is a fraction); apoapsis and periapsis each within it of the mean of the two (or within the Satellite
        // MinimumDeviationWindow, 750 m), the inclination within it of 90 deg; an equatorial target (inclination within 1 deg of 0 or
        // 180) compares the periapsis longitude (node + argument of periapsis; node - argument when retrograde), any other the
        // ascending node (within it of 360 deg) and then the argument of periapsis; the periapsis angle only when the target's
        // eccentricity is over 0.05, within it of 360 deg.
        static bool Equatorial(Orbit t) => Math.Abs(t.inclination) % 180.0 < 1.0;

        static double PeriapsisLongitude(Orbit t)
        {
            double l = Math.Abs(t.inclination) % 360.0 < 1.0 ? t.LAN + t.argumentOfPeriapsis : t.LAN - t.argumentOfPeriapsis;
            l %= 360.0;
            return l < 0 ? l + 360.0 : l;
        }

        static string ToleranceMeans(Orbit t, double tolerance)
        {
            double f = Math.Max(0, Math.Min(100, tolerance));
            if (f > 1) f /= 100;
            string pct = Math.Round(f * 100, 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
            string Deg(double d) => Math.Round(d, 1).ToString(System.Globalization.CultureInfo.InvariantCulture) + " deg";
            double floorM = 750;
            try { floorM = FinePrint.ContractDefs.Satellite.MinimumDeviationWindow; } catch (Exception) { }
            string s = "a percent: apoapsis and periapsis each within " + pct + " % of the target's (or within " + Math.Round(floorM) + " m), inclination within " + Deg(f * 90);
            bool eq = Equatorial(t);
            if (!eq) s += ", ascending node within " + Deg(f * 360);
            if (t.eccentricity > 0.05)
                s += eq ? ", periapsis_longitude_deg within " + Deg(f * 360) + " (equatorial: ascending node " + (Math.Abs(t.inclination) % 360.0 < 1.0 ? "+" : "-") + " argument of periapsis)"
                        : ", argument of periapsis within " + Deg(f * 360);
            else s += "; the periapsis's direction is not checked (eccentricity 0.05 or less)";
            return s + ".";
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
        // FORK: R4-145 (r4) -- each objective's change is told only once it has held HoldS real seconds (and HoldFrames frames), and
        // one objective at most once in RepeatS; its "no longer met", and every later change of an objective already told once, is
        // a quiet event (listed and recorded, but it ends no wait or warp: FlightLog.Add). A satellite contract's "Maintain
        // stability", which the craft flown meets after ten steady seconds whatever contract it flies for, went "no longer met" at
        // every warp and burn and "now met" ten seconds after, all through another craft's flight, each a flight event that ended
        // the AI's wait or cut its warp. An objective's first "now met" and a "failed" still end them, and the contract's own news
        // (completed, failed, cancelled) is told at once, after any change of its objectives still held back. Upstream (and 1.2.0
        // to 1.4.0): every change told at once, each ending a wait and a warp.
        // (The game makes its contracts' objectives anew at each scene change, each starting here as not met, as before; when an
        // objective was last told, and whether it ever was, is kept by contract and place in the contract, so that holds across.)
        sealed class Goal
        {
            public Contract Contract;
            public string Key;
            public ParameterState Told = ParameterState.Incomplete, Seen = ParameterState.Incomplete;  // (Incomplete until seen otherwise)
            public float SeenAt;
            public int SeenFrame, Changes;
        }
        const float HoldS = 2f, RepeatS = 30f;
        const int HoldFrames = 10;
        readonly Dictionary<ContractParameter, Goal> goals = new Dictionary<ContractParameter, Goal>();
        readonly List<ContractParameter> held = new List<ContractParameter>();
        readonly Dictionary<string, float> toldAt = new Dictionary<string, float>();

        /// <summary>FORK: R4-145 (r4) -- an objective by its contract and its place among the objectives, the same in every scene.</summary>
        static string KeyOf(Contract c, ContractParameter p)
        {
            string key = c.ContractGuid.ToString("N") + "/";
            try
            {
                string path = "";
                IContractParameterHost at = p;
                for (int depth = 0; depth < 16 && at is ContractParameter && at.Parent != null; depth++)
                {
                    IContractParameterHost up = at.Parent;
                    int index = -1;
                    for (int i = 0; i < up.ParameterCount; i++) if (ReferenceEquals(up[i], at)) { index = i; break; }
                    if (index < 0) return key + ContractApi.Plain(p.Title);
                    path = index + "/" + path;
                    at = up;
                }
                return key + path;
            }
            catch (Exception) { return key + ContractApi.Plain(p.Title); }
        }

        float LastTold(Goal g) => toldAt.TryGetValue(g.Key, out float at) ? at : float.NegativeInfinity;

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
        /// FORK: R4-145 (r4) -- here only seen; told from Update once it has held (see Goal)
        /// </summary>
        void OnParameter(Contract c, ContractParameter p)
        {
            if (c == null || p == null) return;
            if (!goals.TryGetValue(p, out Goal g))
            {
                if (goals.Count > 500) { goals.Clear(); held.Clear(); }
                if (toldAt.Count > 500) toldAt.Clear();
                goals[p] = g = new Goal { Key = KeyOf(c, p) };
            }
            g.Contract = c;
            if (p.State == g.Seen) return;
            g.Seen = p.State;
            g.SeenAt = Time.realtimeSinceStartup;
            g.SeenFrame = Time.frameCount;
            g.Changes++;
            if (!held.Contains(p)) held.Add(p);
        }

        // FORK: R4-145 (r4) -- the changes held back, told in the order seen once each has held long enough and its objective was not
        // told within RepeatS; one that went back to what was last told is dropped (its changes are counted for the next telling);
        // those of a contract no longer active are dropped (its own news has said it)
        void Update()
        {
            if (held.Count == 0) return;
            float now = Time.realtimeSinceStartup;
            for (int n = 0; n < held.Count; )
            {
                ContractParameter p = held[n];
                if (p == null || !goals.TryGetValue(p, out Goal g) || g.Seen == g.Told || g.Contract == null || g.Contract.ContractState != Contract.State.Active)
                {
                    held.RemoveAt(n);
                    continue;
                }
                if (now - g.SeenAt < HoldS || Time.frameCount - g.SeenFrame < HoldFrames || now - LastTold(g) < RepeatS) { n++; continue; }
                held.RemoveAt(n);
                Tell(p, g, now);
            }
        }

        /// <summary>FORK: R4-145 (r4) -- a contract's objectives still held back, told now, before the contract's own news.</summary>
        void Flush(Contract c)
        {
            if (c == null || held.Count == 0) return;
            float now = Time.realtimeSinceStartup;
            for (int n = 0; n < held.Count; )
            {
                ContractParameter p = held[n];
                if (p != null && goals.TryGetValue(p, out Goal g) && g.Contract != c) { n++; continue; }
                held.RemoveAt(n);
                if (p != null && goals.TryGetValue(p, out Goal mine) && mine.Seen != mine.Told) Tell(p, mine, now);
            }
        }

        /// <summary>FORK: R4-145 (r4) -- an objective's change told (the words as before, from the state last told).</summary>
        void Tell(ContractParameter p, Goal g, float now)
        {
            ParameterState was = g.Told;
            g.Told = g.Seen;
            string what = ContractApi.Plain(p.Title) + " (" + ContractApi.Plain(g.Contract?.Title) + ")";
            string text = g.Seen == ParameterState.Complete ? "contract objective now met: " + what
                : g.Seen == ParameterState.Failed ? "contract objective failed: " + what
                : was == ParameterState.Complete ? "contract objective no longer met: " + what
                : null;
            if (text == null) return;
            float last = LastTold(g);
            bool again = !float.IsNegativeInfinity(last);
            if (again) text += g.Changes > 1 ? " (again; it changed " + g.Changes + " times in the " + Math.Round(now - last) + " s since it was last told)" : " (again)";
            bool quiet = g.Seen == ParameterState.Incomplete || (again && g.Seen != ParameterState.Failed);
            toldAt[g.Key] = now;
            g.Changes = 0;
            Note(text, quiet);
        }

        // FORK: N29 -- a change another game made, applied here by LunaMultiplayer, is named as the other game's
        static string By() => Multiplayer.ApplyingReceivedContract() ? " (by another game, received)" : "";
        void OnAccepted(Contract c) => Note("contract accepted" + By() + ": " + ContractApi.Plain(c?.Title));
        // FORK: R4-145 (r4) -- Flush first: the objectives' last changes before the contract's end
        void OnCompleted(Contract c)
        {
            Flush(c);
            Note("contract completed" + By() + ": " + ContractApi.Plain(c?.Title) + (c == null ? "" : " (paid " + Math.Round(c.FundsCompletion)
                + " funds, " + Math.Round(c.ReputationCompletion, 1) + " reputation, " + Math.Round(c.ScienceCompletion, 1) + " science)"));
        }
        void OnFailed(Contract c) { Flush(c); Note("contract failed" + By() + ": " + ContractApi.Plain(c?.Title)); }
        void OnCancelled(Contract c) { Flush(c); Note("contract cancelled" + By() + ": " + ContractApi.Plain(c?.Title)); }
        void OnDeclined(Contract c) => Note("contract declined" + By() + ": " + ContractApi.Plain(c?.Title));

#if DEV
        /// <summary>Dev probe (R4-340): "contract:TEXT" adds TEXT as contract news, "loud:TEXT" as an ordinary loud flight event.</summary>
        public static string DevNote(string arg)
        {
            arg = arg ?? "";
            if (arg.StartsWith("contract:")) { Note(arg.Substring(9)); return "contract news added"; }
            if (arg.StartsWith("loud:")) { Autopilot.I?.Log?.Add(arg.Substring(5)); return "loud event added"; }
            return "arg: contract:TEXT or loud:TEXT";
        }
#endif

        // FORK: R4-145 (r4) -- quiet: listed, but it ends no wait or warp; R4-340 (r4) -- contract news: a wait with an until goes on through it
        static void Note(string text, bool quiet = false)
        {
            BridgeHost.Log(text);
            try { Autopilot.I?.Log?.Add(text, quiet, true); }
            catch (Exception ex) { BridgeHost.LogWarn("contracts: " + ex.Message); }
        }
    }
}
//=====================================================================================\
// Change Log (oldest first; add new entries at the end)
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-01 - 1.0.0: First version, change set cs02: the AI can pick contracts.
// 2026-12-02 - 1.1.0: A world-first contract's objective names its milestone (the goal, the
//                     world, crewed or not) where it read only "Achieve goal"; change set
//                     cs03 (the world-first milestones readable through the MCP server).
// 2026-12-02 - 1.2.0: Objectives reported both ways, "now met" and "no longer met", where
//                     only "done" was (a part test's windows were reported done again at each
//                     entry, and never left); change set cs02.
// 2026-12-07 - 1.3.0: Each objective's own reward ("reward": funds, science, reputation and the
//                     failure values) and the contract's "if_all_done" total; change set cs54
//                     (N21: a world-first contract paid 6400 for its goal on top of its
//                     completion, which the list did not show; a tester's finding).
// 2026-12-07 - 1.3.1: A contract event applied from another game (LunaMultiplayer's receive)
//                     says "(by another game, received)", so this game's AI does not read
//                     it as its own (N29, r3 Test 3 C4-P2).
// 2026-12-08 - 1.4.0: R4-46 (token diet): the offers in list as one line each (id, title,
//                     what all of it pays, when the offer ends) unless detail=true; id
//                     gives one contract in full as before.
// 2026-12-10 - 1.5.0: R4-145: an objective's change is told once it has held 2 s, and one
//                     objective at most once in 30 s; "no longer met", and every later
//                     change of an objective told before, is a quiet event that ends no wait
//                     or warp (a satellite contract's "Maintain stability" flipped at every
//                     warp and burn of another craft). The first "now met", "failed" and
//                     the contract's own news are as before; an ending contract's held-back
//                     objectives are told before its news.
// 2026-12-15 - 1.6.0: R4-340: every line here is contract news in the flight log: a
//                     ksp_wait with an until goes on through it unless stop_on_contract
//                     (an outpost contract's "Maintain stability" first met at lift-off
//                     ended a wait for speed_above 190 after 0.1 s on a server).
//-------------------------------------------------------------------------------------/
