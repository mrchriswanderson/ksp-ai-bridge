//=====================================================================================\
// Project: KSP AI Bridge (fork)
//    Repo: ksp-ai-bridge
//    File: src/AIBridge/Api/CrewApi.cs
// Version: 1.3.0
// Changed: 2026-12-29 02:13:42 PM PST
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// Notes:
//   The crew for the AI: the command crew (every kerbal on the roster with their role,
//   level, experience and where they are; the applicants; the Astronaut Complex's limit and
//   the next hire's cost) and crew_hire (an applicant hired as the Astronaut Complex's own
//   button hires: KerbalRoster.HireApplicant, whose OnCrewmemberHired event the game's
//   Funding answers by taking the cost, read from the game's code). The roster's news (a
//   hire, a promotion, a dismissal, a missing kerbal back) goes into the flight's event log.
//   FORK: cs09
//   1.1.0 (r2 A4, cs44 way c): crew_hire new=true makes a new applicant through KSP's roster
//   (GetNewKerbal, with the role and name asked for) and hires it as the Astronaut Complex
//   does; the Applicant-to-Crew change is what LMP sends to the server (KerbalEvents.TypeChange),
//   so every game gets the new kerbal. An LMP game has no applicants, so this is how it hires.
//-------------------------------------------------------------------------------------/
using System;
using System.Collections.Generic;
using System.Globalization;
using AIBridge.Pilot;
using UnityEngine;

namespace AIBridge.Api
{
    /// <summary>The roster: who is there, who is free, who could be hired, and hiring.</summary>
    public static class CrewApi
    {
        public static void Register(BridgeHost host)
        {
            Rpc.Sync("crew", "The roster: every kerbal with role, level, experience (and what the flight they are on will add when they are home), courage, stupidity, status and the vessel they are on; the applicants; how many are active, the Astronaut Complex's limit, the next hire's cost and whether one can be hired now. the dead and the missing in short under lost (a missing one with its return time) and crew_respawn, the rule in force (an LMP server's or the difficulty's). params: {all: the dead and the missing in full among the crew}", List).AlwaysAllowed = true;
            Rpc.Sync("crew_hire", "Hire an applicant, as the Astronaut Complex does (at the space centre): it pays the hire cost from the funds in a career. params: {name} or {role: pilot|engineer|scientist (the applicant of that role with the least stupidity, then the most courage)}; new: true makes a new recruit (role, default pilot; name optional) and hires it, the way to hire in an LMP game, which has no applicants", Hire);
            CrewMove.Register();   // FORK: R4-425 (r5) -- crew_transfer, crew_seats
            if (host.GetComponent<CrewWatch>() == null) host.gameObject.AddComponent<CrewWatch>();
        }

        static KerbalRoster Roster()
        {
            if (HighLogic.CurrentGame == null || HighLogic.CurrentGame.CrewRoster == null) throw new ApiException("No game is loaded.");
            return HighLogic.CurrentGame.CrewRoster;
        }

        static string Role(ProtoCrewMember k) => string.IsNullOrEmpty(k.trait) ? "none" : k.trait.ToLowerInvariant();

        /// <summary>
        /// The Astronaut Complex's level, 1 to 3 as the game shows it. The game knows its count of upgrades only where the
        /// buildings are loaded (the space centre) and says -1 elsewhere: then the stock count, 2.
        /// </summary>
        static int ComplexLevel()
        {
            try
            {
                int steps = ScenarioUpgradeableFacilities.GetFacilityLevelCount(SpaceCenterFacility.AstronautComplex);
                return 1 + (int)Math.Round(ScenarioUpgradeableFacilities.GetFacilityLevel(SpaceCenterFacility.AstronautComplex) * (steps > 0 ? steps : 2));
            }
            catch (Exception) { return 0; }
        }

        /// <summary>How many active kerbals the Astronaut Complex takes at its level (int.MaxValue: no limit).</summary>
        static int Limit()
        {
            try { return GameVariables.Instance.GetActiveCrewLimit(ScenarioUpgradeableFacilities.GetFacilityLevel(SpaceCenterFacility.AstronautComplex)); }
            catch (Exception) { return int.MaxValue; }
        }

        /// <summary>
        /// What the next hire costs, as the Astronaut Complex shows it: the game's cost for so many active kerbals, through
        /// the query that lets an active strategy change it. 0 where there are no funds (science and sandbox games).
        /// </summary>
        static double HireCost(int active)
        {
            if (Funding.Instance == null || GameVariables.Instance == null) return 0;
            float cost = GameVariables.Instance.GetRecruitHireCost(active);
            try
            {
                CurrencyModifierQuery q = CurrencyModifierQuery.RunQuery(TransactionReasons.CrewRecruited, -cost, 0f, 0f);
                return Math.Round(-q.GetTotal(Currency.Funds));
            }
            catch (Exception) { return Math.Round(cost); }
        }

        /// <summary>Who is on which vessel, by kerbal's name.</summary>
        static Dictionary<string, string> Aboard()
        {
            var on = new Dictionary<string, string>();
            try
            {
                if (FlightGlobals.Vessels != null && FlightGlobals.Vessels.Count > 0)
                {
                    foreach (Vessel v in FlightGlobals.Vessels)
                    {
                        if (v == null) continue;
                        List<ProtoCrewMember> crew = v.loaded ? v.GetVesselCrew() : v.protoVessel?.GetVesselCrew();
                        if (crew != null) foreach (ProtoCrewMember k in crew) if (k != null) on[k.name] = v.GetDisplayName();
                    }
                }
                else if (HighLogic.CurrentGame.flightState != null)
                {
                    foreach (ProtoVessel pv in HighLogic.CurrentGame.flightState.protoVessels)
                        foreach (ProtoCrewMember k in pv.GetVesselCrew()) if (k != null) on[k.name] = pv.GetDisplayName();
                }
            }
            catch (Exception ex) { BridgeHost.LogWarn("crew: " + ex.Message); }
            return on;
        }

        static JObj Kerbal(ProtoCrewMember k, Dictionary<string, string> on)
        {
            var o = new JObj().Add("name", k.name).Add("role", Role(k)).Add("level", k.experienceLevel)
                .Add("experience", Math.Round(k.experience, 1));
            if (k.experienceLevel < KerbalRoster.GetExperienceMaxLevel())
                o.Add("next_level_at", Math.Round(KerbalRoster.GetExperienceLevelRequirement(k.experienceLevel), 1));
            o.Add("courage", Math.Round(k.courage, 2)).Add("stupidity", Math.Round(k.stupidity, 2));
            if (k.isBadass) o.Add("badass", true);
            if (k.veteran) o.Add("veteran", true);
            o.Add("status", k.rosterStatus.ToString().ToLowerInvariant());
            if (on != null && on.TryGetValue(k.name, out string vessel)) o.Add("on", vessel);
            if (k.rosterStatus == ProtoCrewMember.RosterStatus.Assigned)
            {
                // (what the flight adds is counted into the experience when the kerbal is recovered at home)
                try
                {
                    float home = KerbalRoster.CalculateExperience(new[] { k.careerLog, k.flightLog });
                    if (home > k.experience + 0.05f)
                        o.Add("experience_when_home", Math.Round(home, 1)).Add("level_when_home", KerbalRoster.CalculateExperienceLevel(home));
                }
                catch (Exception) { }
            }
            AddReturn(o, k);  // FORK: R4-43 (r4) -- was back_at_ut alone
            if (k.inactive) o.Add("inactive_until_ut", Math.Round(k.inactiveTimeEnd));
            // FORK: R4-310 (r4) -- in flight: the kerbal's g budget against the line where a plain kerbal loses consciousness
            if (k.rosterStatus == ProtoCrewMember.RosterStatus.Assigned) { JObj g = CrewGee.Describe(k); if (g != null) o.Add("g_budget", g); }
            return o;
        }

        // FORK: R4-43 (r4) -- a lost kerbal's return, and the rule that sets it (LMP: the server's CrewRespawnSeconds over
        //   the game's difficulty)
        /// <summary>The crew respawn rule in force: the LMP server's, else the game's difficulty.</summary>
        public static string RespawnRule()
        {
            int? server = Multiplayer.CrewRespawnSeconds();
            if (server != null) return server.Value == -1 ? "off: a lost kerbal is dead (the server's rule)" : server.Value + " s (the server's rule)";
            GameParameters.DifficultyParams d = HighLogic.CurrentGame?.Parameters?.Difficulty;
            if (d == null) return "not known";
            return d.MissingCrewsRespawn ? Math.Round(d.RespawnTimer) + " s (the game's difficulty)" : "off: a lost kerbal is dead (the game's difficulty)";
        }

        /// <summary>
        /// When a missing kerbal is back: back_at_ut, back_in_s and back_at_utc (the real time it means while no one warps);
        /// "back" in words when it is due now or never.
        /// </summary>
        static void AddReturn(JObj o, ProtoCrewMember k)
        {
            if (k.rosterStatus != ProtoCrewMember.RosterStatus.Missing) return;
            if (!(HighLogic.CurrentGame?.Parameters?.Difficulty?.MissingCrewsRespawn ?? true)) { o.Add("back", "never (no crew respawn)"); return; }
            if (k.UTaR <= 0) return;
            double left = Math.Ceiling(k.UTaR - Planetarium.GetUniversalTime());
            o.Add("back_at_ut", Math.Round(k.UTaR));
            if (left > 0)
                o.Add("back_in_s", left).Add("back_at_utc", DateTime.UtcNow.AddSeconds(left).ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture));
            else
                o.Add("back", "due now: the game returns the kerbal at its next check" + (Multiplayer.CrewRespawnSeconds() != null ? ", the server within 10 s" : ""));
        }

        /// <summary>Why a kerbal cannot fly: lost (with the return time) or busy; null when available.</summary>
        public static string NotAvailable(ProtoCrewMember k)
        {
            switch (k.rosterStatus)
            {
                case ProtoCrewMember.RosterStatus.Available:
                    return null;
                case ProtoCrewMember.RosterStatus.Missing:
                    var o = new JObj();
                    AddReturn(o, k);
                    string when = o["back_in_s"] is double s && s > 0 ? "until " + o["back_at_utc"] + " (in " + Span(s) + ", UT " + o["back_at_ut"] + ")"
                        : o["back"] is string words ? "(back " + words + ")" : "";
                    return k.name + " is missing " + when + "; crew respawn " + RespawnRule() + ". Choose another kerbal (ksp_crew lists who is free).";
                case ProtoCrewMember.RosterStatus.Dead:
                    return k.name + " is dead; crew respawn " + RespawnRule() + ". Choose another kerbal (ksp_crew lists who is free).";
                default:
                    return k.name + " is not available (" + k.rosterStatus.ToString().ToLowerInvariant() + ").";
            }
        }

        static string Span(double seconds)
        {
            if (seconds < 120) return seconds.ToString("0", CultureInfo.InvariantCulture) + " s";
            int minutes = (int)Math.Ceiling(seconds / 60);
            return minutes < 120 ? minutes + " min" : minutes / 60 + " h " + minutes % 60 + " min";
        }

        static object List(Args a)
        {
            KerbalRoster roster = Roster();
            bool all = a.Bool("all", false);
            Dictionary<string, string> on = Aboard();
            var crew = new List<object>();
            var free = new JObj();
            var freeCount = new Dictionary<string, int>();
            var lost = new List<object>();  // FORK: R4-43 (r4) -- each lost kerbal in short (was a count)
            foreach (ProtoCrewMember k in roster.Crew)
            {
                bool gone = k.rosterStatus == ProtoCrewMember.RosterStatus.Dead || k.rosterStatus == ProtoCrewMember.RosterStatus.Missing;
                if (gone && !all)
                {
                    var l = new JObj().Add("name", k.name).Add("role", Role(k)).Add("status", k.rosterStatus.ToString().ToLowerInvariant());
                    AddReturn(l, k);
                    lost.Add(l);
                    continue;
                }
                crew.Add(Kerbal(k, on));
                if (k.rosterStatus == ProtoCrewMember.RosterStatus.Available && !k.inactive)
                    freeCount[Role(k)] = (freeCount.TryGetValue(Role(k), out int n) ? n : 0) + 1;
            }
            foreach (string role in new[] { "pilot", "engineer", "scientist" }) free.Add(role, freeCount.TryGetValue(role, out int c) ? c : 0);

            var applicants = new List<object>();
            foreach (ProtoCrewMember k in roster.Applicants)
            {
                var o = new JObj().Add("name", k.name).Add("role", Role(k)).Add("courage", Math.Round(k.courage, 2)).Add("stupidity", Math.Round(k.stupidity, 2));
                if (k.isBadass) o.Add("badass", true);
                applicants.Add(o);
            }
            var tourists = new List<object>();
            foreach (ProtoCrewMember k in roster.Tourist)
            {
                var o = new JObj().Add("name", k.name).Add("status", k.rosterStatus.ToString().ToLowerInvariant());
                if (on.TryGetValue(k.name, out string vessel)) o.Add("on", vessel);
                tourists.Add(o);
            }

            int active = roster.GetActiveCrewCount(), limit = Limit();
            double cost = HireCost(active);
            string whyNot = WhyNotHire(active, limit, cost, applicants.Count);
            var o2 = new JObj().Add("mode", HighLogic.CurrentGame.Mode.ToString().ToLowerInvariant());
            if (Funding.Instance != null) o2.Add("funds", Math.Round(Funding.Instance.Funds));
            o2.Add("astronaut_complex_level", ComplexLevel())
              .Add("active", active)
              .Add("limit", limit == int.MaxValue ? null : (object)limit)
              .Add("available", free)
              .Add("next_hire_cost", cost)
              .Add("can_hire", whyNot == null);
            if (whyNot != null) o2.Add("why_not", whyNot);
            o2.Add("crew", crew);
            if (lost.Count > 0) o2.Add("lost", lost);  // FORK: R4-43 (r4) -- with all=true they are in crew, in full
            o2.Add("crew_respawn", RespawnRule());
            o2.Add("applicants", applicants);
            if (tourists.Count > 0) o2.Add("tourists", tourists);
            return o2;
        }

        /// <summary>Why no one can be hired just now, as the Astronaut Complex would refuse; null when one can.</summary>
        static string WhyNotHire(int active, int limit, double cost, int applicants)
        {
            if (applicants == 0) return "There are no applicants just now.";
            if (active >= limit)
                return "The Astronaut Complex (level " + ComplexLevel() + ") takes " + limit + " active kerbals and has " + active + ": upgrading it raises the limit.";
            if (Funding.Instance != null && Funding.Instance.Funds < cost)
                return "The next hire costs " + cost.ToString("N0", CultureInfo.InvariantCulture) + " funds, and there are " + Math.Round(Funding.Instance.Funds).ToString("N0", CultureInfo.InvariantCulture) + ".";
            return null;
        }

        static object Hire(Args a)
        {
            KerbalRoster roster = Roster();
            if (HighLogic.LoadedScene != GameScenes.SPACECENTER)
                throw new ApiException("Kerbals are hired at the space centre (the Astronaut Complex), not in " + HighLogic.LoadedScene.ToString().ToLowerInvariant() + ": go there first.");
            string name = a.Str("name"), role = a.Str("role");
            ProtoCrewMember pick = null;
            if (a.Bool("new"))
            {
                // FORK: cs09 1.1.0 (r2 A4) -- a new recruit, then the usual hire (which LMP sends to the server)
                string trait = string.IsNullOrEmpty(role) ? "pilot" : role.Trim().ToLowerInvariant(); // N25: the default was "Pilot", which the checks below refused
                if (trait == "pilot") trait = KerbalRoster.pilotTrait;
                else if (trait == "engineer") trait = KerbalRoster.engineerTrait;
                else if (trait == "scientist") trait = KerbalRoster.scientistTrait;
                else throw new ApiException("role is pilot, engineer or scientist, not '" + role + "'.");
                string wanted = string.IsNullOrEmpty(name) ? null : name.Trim();
                if (wanted != null && roster[wanted] != null)
                    throw new ApiException(roster[wanted].name + " is already on the roster (" + roster[wanted].rosterStatus.ToString().ToLowerInvariant() + "): choose another name.");
                int nowActive = roster.GetActiveCrewCount(), nowLimit = Limit();
                string refuse = WhyNotHire(nowActive, nowLimit, HireCost(nowActive), 1);
                if (refuse != null) throw new ApiException(refuse);
                pick = roster.GetNewKerbal(ProtoCrewMember.KerbalType.Applicant);
                if (pick == null) throw new ApiException("The game did not make a new recruit.");
                KerbalRoster.SetExperienceTrait(pick, trait);
                if (wanted != null) pick.ChangeName(wanted);
            }
            else if (!string.IsNullOrEmpty(name))
            {
                foreach (ProtoCrewMember k in roster.Applicants)
                    if (string.Equals(k.name, name.Trim(), StringComparison.OrdinalIgnoreCase)) { pick = k; break; }
                if (pick == null)
                {
                    ProtoCrewMember known = roster[name.Trim()];
                    throw new ApiException(known != null ? known.name + " is not an applicant (" + known.type.ToString().ToLowerInvariant() + ", " + known.rosterStatus.ToString().ToLowerInvariant() + ")."
                        : "No applicant named '" + name + "'. crew lists the applicants.");
                }
            }
            else if (!string.IsNullOrEmpty(role))
            {
                foreach (ProtoCrewMember k in roster.Applicants)
                    if (string.Equals(Role(k), role.Trim(), StringComparison.OrdinalIgnoreCase)
                        && (pick == null || k.stupidity < pick.stupidity - 0.001f || (Math.Abs(k.stupidity - pick.stupidity) <= 0.001f && k.courage > pick.courage)))
                        pick = k;
                if (pick == null) throw new ApiException("No applicant is a " + role.Trim().ToLowerInvariant() + " just now. crew lists the applicants.");
            }
            else throw new ApiException("Say whom to hire: name (from crew's applicants), or role (pilot, engineer or scientist).");

            int active = roster.GetActiveCrewCount(), limit = Limit();
            double cost = HireCost(active);
            string whyNot = WhyNotHire(active, limit, cost, 1);
            if (whyNot != null) throw new ApiException(whyNot);

            double before = Funding.Instance != null ? Funding.Instance.Funds : 0;
            roster.HireApplicant(pick);
            if (pick.type != ProtoCrewMember.KerbalType.Crew) throw new ApiException("The game did not take the hire of " + pick.name + ".");
            BridgeHost.Instance?.Note("hired " + pick.name + " (" + Role(pick) + ")");
            var o = new JObj().Add("hired", Kerbal(pick, null));
            if (Funding.Instance != null) o.Add("paid", Math.Round(before - Funding.Instance.Funds)).Add("funds", Math.Round(Funding.Instance.Funds));
            o.Add("active", roster.GetActiveCrewCount()).Add("limit", limit == int.MaxValue ? null : (object)limit);
            return o;
        }
    }

    /// <summary>
    /// Puts the roster's news into the flight's event log, as cs02's contract news and cs03's world firsts: a hire (the
    /// AI's or the player's), a promotion, a dismissal, a missing kerbal back on the roster. On the bridge's own object, so
    /// a hot reload, which destroys that object, unhooks it with it.
    /// </summary>
    public sealed class CrewWatch : MonoBehaviour
    {
        void Start()
        {
            GameEvents.OnCrewmemberHired.Add(OnHired);
            GameEvents.OnCrewmemberSacked.Add(OnSacked);
            GameEvents.onKerbalLevelUp.Add(OnLevelUp);
            GameEvents.onKerbalStatusChange.Add(OnStatus);
        }

        void OnDestroy()
        {
            GameEvents.OnCrewmemberHired.Remove(OnHired);
            GameEvents.OnCrewmemberSacked.Remove(OnSacked);
            GameEvents.onKerbalLevelUp.Remove(OnLevelUp);
            GameEvents.onKerbalStatusChange.Remove(OnStatus);
        }

        static string Who(ProtoCrewMember k) => k.name + ", " + (string.IsNullOrEmpty(k.trait) ? "crew" : k.trait.ToLowerInvariant());

        void OnHired(ProtoCrewMember k, int activeBefore)
        {
            if (k == null) return;
            string cost = "";
            try
            {
                if (Funding.Instance != null && GameVariables.Instance != null)
                    cost = " for " + Math.Round(GameVariables.Instance.GetRecruitHireCost(activeBefore)).ToString("N0", CultureInfo.InvariantCulture) + " funds";
            }
            catch (Exception) { }
            Note("hired: " + Who(k) + cost);
        }

        void OnSacked(ProtoCrewMember k, int activeBefore) { if (k != null) Note("dismissed: " + Who(k)); }

        void OnLevelUp(ProtoCrewMember k)
        {
            if (k != null && k.type == ProtoCrewMember.KerbalType.Crew) Note("promoted: " + Who(k) + ", now level " + k.experienceLevel);
        }

        void OnStatus(ProtoCrewMember k, ProtoCrewMember.RosterStatus from, ProtoCrewMember.RosterStatus to)
        {
            if (k != null && from == ProtoCrewMember.RosterStatus.Missing && to == ProtoCrewMember.RosterStatus.Available) Note("back on the roster: " + Who(k));
        }

        static void Note(string text)
        {
            BridgeHost.Log(text);
            try { Autopilot.I?.Log?.Add(text); }
            catch (Exception ex) { BridgeHost.LogWarn("crew news: " + ex.Message); }
        }
    }
}
//=====================================================================================\
// Change Log (oldest first; add new entries at the end)
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-02 - 1.0.0: First version, change set cs09, crew roster and hiring: the AI can
//                     review what the astronauts need to keep the plan going.
// 2026-12-02 - 1.0.1: The Astronaut Complex's level right away from the space centre too: the
//                     game's count of upgrades is -1 where the buildings are not loaded (read
//                     for cs10); the stock count then.
// 2026-12-03 - 1.0.2: Where each kerbal is, by the craft's shown name, not a stock craft's
//                     "#autoLOC_" tag.
// 2026-12-07 - 1.1.1: hire new=true with no role makes a pilot, as the tool says; the default
//                     was the game's "Pilot", which the role check refused (N25, r3 Test 2).
// 2026-12-08 - 1.2.0: R4-43 (r4): a lost kerbal's return. list gives each dead or missing
//                     kerbal in short under "lost" (was a count), a missing one with
//                     back_at_ut, back_in_s and back_at_utc (the real time while no one
//                     warps), and crew_respawn, the rule in force: the LMP server's
//                     CrewRespawnSeconds, else the game's difficulty. NotAvailable gives
//                     ksp_launch the reason a named kerbal cannot fly, with its return time.
// 2026-12-29 - 1.3.0: R4-425 (r5): registers crew_transfer and crew_seats (CrewMove.cs).
//-------------------------------------------------------------------------------------/
