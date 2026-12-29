using System;
using System.Collections;
using System.Collections.Generic;
using AIBridge.Pilot;
using UnityEngine;

namespace AIBridge.Api
{
    /// <summary>
    /// Maneuver planning that needs a search rather than a formula: transfers to a moon or another vessel,
    /// the trip home from a moon, plane changes and velocity matching. Each planner makes a first guess
    /// from orbital mechanics, then refines the node against KSP's own patched-conic prediction, so the
    /// answer agrees with what the map view will show.
    /// </summary>
    public static class PlannerApi
    {
        public const string ExtraManeuvers = ", transfer, return, correct, match_planes, match_velocity";
        static BridgeHost host;

        public static void Register(BridgeHost h)
        {
            host = h;
            Rpc.Async("plan", "Create a node for a maneuver. params: {maneuver: circularize|set_apoapsis|set_periapsis|transfer|rendezvous|return|correct|match_planes|match_velocity, at, altitude_km, periapsis_km, body, in_seconds}. rendezvous: for a target craft on nearly the same orbit (a few km away): a phasing burn so that it is met after one to eight orbits, with a first burn half an orbit before it when the target is higher or lower where they meet (burns: 2); its result's meet_in_s is when (plan match_velocity with in_seconds then). transfer, rendezvous, match_planes: the earliest burn is the latest of ut, in_seconds and min_lead_s (transfer: the first window at or after it). transfer (to a body), return and correct check the whole path (ok, problems, path) and refuse a plan that fails, removing its node, unless keep=true.", Plan);
        }

        static IEnumerator Plan(Call c)
        {
            Vessel v = FlightApi.Active();
            string maneuver = (c.Args.Require("maneuver") ?? "").ToLowerInvariant().Replace(" ", "_").Replace("-", "_");
            switch (maneuver)
            {
                case "transfer": case "hohmann": case "transfer_to_target": yield return Transfer(c, v); break;
                case "rendezvous": case "phasing": case "phase": yield return Rendezvous(c, v); break;
                case "return": case "return_from_moon": case "return_home": yield return ReturnHome(c, v); break;
                case "correct": case "correction": case "course_correction": yield return Correct(c, v); break;
                case "match_planes": case "match_plane": MatchPlanes(c, v); break;
                case "match_velocity": case "match_velocities": MatchVelocity(c, v); break;
                case "approach": case "close_in": Approach(c, v); break;   // FORK: R4-292 (r4)
                default: c.Result = NavApi.PlanSimple(c.Args); break;
            }
            // FORK: R4-272 (r4) -- an argument this maneuver does not read is said, not dropped in silence
            if (c.Args.Has("min_lead_s") && c.Result != null && maneuver != "transfer" && maneuver != "hohmann" && maneuver != "transfer_to_target"
                && maneuver != "rendezvous" && maneuver != "phasing" && maneuver != "phase" && maneuver != "match_planes" && maneuver != "match_plane"
                && maneuver != "approach" && maneuver != "close_in")
            {
                // (circularize and set_* may reply with the bare node list)
                JObj reply = c.Result as JObj ?? new JObj().Add("nodes", c.Result);
                reply.Add("ignored", "min_lead_s (read by transfer, rendezvous and match_planes; this maneuver takes ut or in_seconds)");
                c.Result = reply;
            }
        }

        static PatchedConicSolver Solver(Vessel v)
        {
            if (v.patchedConicSolver == null)
                throw new ApiException("Maneuver nodes are not available for this vessel (in career mode they need an upgraded Tracking Station and Mission Control).");
            if (v.LandedOrSplashed) throw new ApiException("The vessel is on the surface; maneuver planning needs it to be in flight.");
            return v.patchedConicSolver;
        }

        static void ClearNodes(PatchedConicSolver solver)
        {
            while (solver.maneuverNodes.Count > 0) solver.maneuverNodes[0].RemoveSelf();
        }

        /// <summary>First trajectory segment after the node that is around <paramref name="body"/>, or null.</summary>
        static Orbit PatchAround(ManeuverNode node, CelestialBody body)
        {
            int guard = 0;
            for (Orbit p = node.nextPatch; p != null && guard++ < 8; p = p.nextPatch)
            {
                if (p.referenceBody == body) return p;
                if (p.patchEndTransition == Orbit.PatchTransitionType.FINAL) break;
            }
            return null;
        }

        /// <summary>
        /// FORK: R4-131 (r4) -- the body whose sphere of influence the path after the node enters first, when that is neither the body
        /// it leaves nor the one aimed at (the Mun on the way to Minmus); null when the path is clear.
        /// </summary>
        static CelestialBody MetFirst(ManeuverNode node, CelestialBody home, CelestialBody aim)
        {
            int guard = 0;
            for (Orbit p = node.nextPatch; p != null && guard++ < 8; p = p.nextPatch)
            {
                if (p.referenceBody == aim && aim != null) return null;
                if (p.referenceBody != home) return p.referenceBody;
                if (p.patchEndTransition == Orbit.PatchTransitionType.FINAL) break;
            }
            return null;
        }

        // ---------------------------------------------------------------- the path check (FORK: R4-164, R4-165 (r4))
        // FORK: R4-165 (r4) -- every plan that arrives somewhere is checked along its whole path before it is kept: the patch around
        // the body aimed at must come (no other body's sphere entered first), must reach its periapsis before it ends (r4 and
        // upstream scored the first patch around the body by its periapsis alone, though the patch could leave the sphere or meet
        // a moon before getting there: R4-164, a return from Minmus that left Kerbin's sphere for the Sun), and the periapsis
        // must be the one wanted. A plan that fails is refused and its node removed (keep=true keeps it); every reply has ok, and
        // path: each patch after the node, how it ends, its periapsis and whether it is reached, its apoapsis against the sphere.

        /// <summary>FORK: R4-165 (r4) -- when the patch passes its periapsis (on or after its start), or NaN when it climbs away on a hyperbola.</summary>
        static double PeriapsisUT(Orbit p)
        {
            double t0 = p.StartUT;
            if (p.eccentricity < 1.0) return p.GetNextPeriapsisTime(t0);
            // (a hyperbola has one periapsis: ahead while the craft falls towards the body, behind once it climbs)
            if (Vector3d.Dot(p.getRelativePositionAtUT(t0), p.getOrbitalVelocityAtUT(t0)) > 0) return double.NaN;
            return t0 + Math.Abs(p.getObtAtUT(t0));
        }

        /// <summary>FORK: R4-165 (r4) -- the patch gets to its periapsis before it ends (leaves the sphere, meets a moon, hits the ground).</summary>
        static bool ReachesPeriapsis(Orbit p)
        {
            double t = PeriapsisUT(p);
            if (double.IsNaN(t)) return false;
            return p.patchEndTransition == Orbit.PatchTransitionType.FINAL || t <= p.EndUT + 1.0;
        }

        /// <summary>
        /// FORK: R4-164 (r4) -- a return that first climbs away from the planet, more than halfway from the moon's orbit to the edge of
        /// the planet's sphere, before it falls. (A return from an inclined moon orbit can leave the moon's sphere still rising a little,
        /// its apoapsis some way beyond the moon's orbit: that one falls home and is kept.)
        /// </summary>
        static bool ClimbsFirst(Orbit home, CelestialBody moon)
        {
            if (home.eccentricity >= 1.0) return false;
            bool rising = Vector3d.Dot(home.getRelativePositionAtUT(home.StartUT), home.getOrbitalVelocityAtUT(home.StartUT)) > 0;
            return rising && home.ApR > 0.5 * (moon.orbit.ApR + moon.referenceBody.sphereOfInfluence);
        }

        static string Ends(Orbit p)
        {
            switch (p.patchEndTransition)
            {
                case Orbit.PatchTransitionType.FINAL: return "stays";
                case Orbit.PatchTransitionType.ESCAPE: return "leaves the sphere of influence";
                case Orbit.PatchTransitionType.ENCOUNTER: return "enters " + (p.nextPatch != null && p.nextPatch.activePatch ? Places.Name(p.nextPatch.referenceBody) : "another body") + "'s sphere of influence";
                case Orbit.PatchTransitionType.IMPACT: return "hits the ground";
                case Orbit.PatchTransitionType.MANEUVER: return "reaches the next node";
                default: return p.patchEndTransition.ToString().ToLowerInvariant();
            }
        }

        /// <summary>FORK: R4-165 (r4) -- the body whose sphere the path enters before the one aimed at (by an encounter, not by leaving upwards); null when none.</summary>
        static CelestialBody EnteredFirst(ManeuverNode node, CelestialBody aim)
        {
            int guard = 0;
            Orbit before = null;
            for (Orbit p = node.nextPatch; p != null && p.activePatch && guard++ < 8; before = p, p = p.nextPatch)
            {
                if (p.referenceBody == aim) return null;
                if (before != null && before.patchEndTransition == Orbit.PatchTransitionType.ENCOUNTER) return p.referenceBody;
                if (p.patchEndTransition == Orbit.PatchTransitionType.FINAL) break;
            }
            return null;
        }

        /// <summary>FORK: R4-165 (r4) -- each patch after the node, for the reply: the body, how it ends, periapsis (reached or not), apoapsis against the sphere.</summary>
        static List<object> Path(ManeuverNode node, double now)
        {
            var list = new List<object>();
            int guard = 0;
            for (Orbit p = node.nextPatch; p != null && p.activePatch && guard++ < 6; p = p.nextPatch)
            {
                CelestialBody b = p.referenceBody;
                var o = new JObj().Add("body", Places.Name(b)).Add("from_in_s", Math.Round(p.StartUT - now)).Add("ends", Ends(p));
                if (p.patchEndTransition != Orbit.PatchTransitionType.FINAL) o.Add("ends_in_s", Math.Round(p.EndUT - now));
                double tPe = PeriapsisUT(p);
                bool reached = ReachesPeriapsis(p);
                o.Add("periapsis_m", Math.Round(p.PeA)).Add("periapsis_reached", reached);
                if (reached) o.Add("periapsis_in_s", Math.Round(tPe - now));
                if (reached && p.PeA < 0) o.Add("note", "the periapsis is below the ground: the path meets the surface");
                else if (reached && b.atmosphere && p.PeA < b.atmosphereDepth) o.Add("note", "the periapsis is in the air (" + Math.Round(b.atmosphereDepth / 1000.0) + " km top)");
                if (p.eccentricity < 1.0)
                {
                    o.Add("apoapsis_m", Math.Round(p.ApA));
                    if (b.sphereOfInfluence < double.MaxValue && p.ApR > b.sphereOfInfluence) o.Add("apoapsis_beyond_sphere", true);
                }
                list.Add(o);
                if (p.patchEndTransition == Orbit.PatchTransitionType.FINAL) break;
            }
            return list;
        }

        /// <summary>FORK: R4-165 (r4) -- the same path as one sentence, for a refusal.</summary>
        static string PathText(ManeuverNode node, double now)
        {
            var parts = new List<string>();
            int guard = 0;
            for (Orbit p = node.nextPatch; p != null && p.activePatch && guard++ < 6; p = p.nextPatch)
            {
                string s = Places.Name(p.referenceBody) + " from " + Span(Math.Max(0, p.StartUT - now)) + ": periapsis " + Math.Round(p.PeA / 1000.0, 1) + " km" + (ReachesPeriapsis(p) ? "" : " (not reached)");
                if (p.eccentricity < 1.0) s += ", apoapsis " + Math.Round(p.ApA / 1000.0) + " km" + (p.referenceBody.sphereOfInfluence < double.MaxValue && p.ApR > p.referenceBody.sphereOfInfluence ? " (beyond its sphere of influence, " + Math.Round(p.referenceBody.sphereOfInfluence / 1000.0) + " km)" : "");
                if (p.patchEndTransition != Orbit.PatchTransitionType.FINAL) s += ", " + Ends(p) + " in " + Span(Math.Max(0, p.EndUT - now));
                parts.Add(s);
                if (p.patchEndTransition == Orbit.PatchTransitionType.FINAL) break;
            }
            return string.Join("; then ", parts.ToArray());
        }

        /// <summary>FORK: R4-165 (r4) -- how far the periapsis may be from the one wanted: 2 km or 5 % of its height, the larger.</summary>
        static double Tolerance(CelestialBody body, double desiredR) => Math.Max(2000.0, 0.05 * Math.Abs(desiredR - body.Radius));

        /// <summary>
        /// FORK: R4-165 (r4) -- what is wrong with the path to <paramref name="aim"/> (empty: nothing). <paramref name="moon"/>: for a
        /// return, the moon left, so that a path climbing well beyond its orbit first is refused too (R4-164).
        /// </summary>
        static List<string> CheckArrival(ManeuverNode node, CelestialBody aim, double desiredR, CelestialBody moon, out Orbit arrival)
        {
            var problems = new List<string>();
            arrival = null;
            CelestialBody first = EnteredFirst(node, aim);
            if (first != null) problems.Add("the path meets " + Places.Name(first) + " before " + Places.Name(aim));
            arrival = PatchAround(node, aim);
            if (arrival == null || !arrival.activePatch)
            {
                arrival = null;
                if (first == null) problems.Add("the path does not reach " + Places.Name(aim) + "'s sphere of influence");
                return problems;
            }
            if (!ReachesPeriapsis(arrival))
                problems.Add("around " + Places.Name(aim) + " the path " + Ends(arrival) + " before it reaches its periapsis (" + Math.Round(arrival.PeA / 1000.0, 1) + " km)"
                    + (arrival.eccentricity < 1.0 && aim.sphereOfInfluence < double.MaxValue && arrival.ApR > aim.sphereOfInfluence ? ": its apoapsis, " + Math.Round(arrival.ApA / 1000.0) + " km, is beyond the sphere of influence (" + Math.Round(aim.sphereOfInfluence / 1000.0) + " km)" : ""));
            else if (moon != null && ClimbsFirst(arrival, moon))
                problems.Add("the path climbs away from " + Places.Name(aim) + " to " + Math.Round(arrival.ApA / 1000.0) + " km, well beyond " + Places.Name(moon) + "'s orbit, before it falls to its periapsis");
            double miss = Math.Abs(arrival.PeR - desiredR);
            if (miss > Tolerance(aim, desiredR))
                problems.Add("the periapsis at " + Places.Name(aim) + " is " + Math.Round(arrival.PeA / 1000.0, 1) + " km, wanted " + Math.Round((desiredR - aim.Radius) / 1000.0, 1) + " km");
            return problems;
        }

        // ---------------------------------------------------------------- FORK: R4-224 (r4) -- other moons along the whole way
        // A Minmus transfer whose plan showed no Mun met the Mun as flown (periapsis 2,218 km, inside its 2,429 km sphere): the checks
        // above read the game's patches, which show another moon only once the game's encounter search has found it, and say nothing of
        // a pass just outside a sphere, where a burn flown a little off (927 m/s given for 925.3 planned, on a long Poodle burn) can take
        // the path in; which of the two it was is not known. The path is now measured against every other moon by sampling it, on every
        // patch before the one around the body aimed at, and a close pass is kept clear of where the search can.

        /// <summary>FORK: R4-224 (r4) -- the closest the path comes to another moon on the way, and when (Body null: no other moon there).</summary>
        struct Pass
        {
            public CelestialBody Body;
            public double Distance, UT;
            public bool Inside => Body != null && Distance < Body.sphereOfInfluence;
            public bool Near => Body != null && Distance < Body.sphereOfInfluence * (1.0 + NearShare);
        }

        /// <summary>FORK: R4-224 (r4) -- a pass closer than this share of a moon's sphere radius outside it counts as close.</summary>
        const double NearShare = 0.30;

        /// <summary>FORK: R4-224 (r4) -- in a search's cost: a close pass, above every clear arrival and below one that does not reach its periapsis.</summary>
        const double NearMiss = 2e9;

        /// <summary>
        /// FORK: R4-224 (r4) -- of the other moons of each body the path after <paramref name="node"/> coasts around (through later nodes,
        /// until it is around <paramref name="aim"/>), the one it comes closest to for the size of its sphere.
        /// </summary>
        static Pass Closest(ManeuverNode node, CelestialBody aim)
        {
            var best = new Pass();
            double bestRatio = double.MaxValue;
            int guard = 0;
            for (Orbit p = node.nextPatch; p != null && p.activePatch && guard++ < 8; p = p.nextPatch)
            {
                CelestialBody home = p.referenceBody;
                if (home == aim) break;
                bool final = p.patchEndTransition == Orbit.PatchTransitionType.FINAL;
                double from = Math.Max(p.StartUT, node.UT);
                double to = !final ? p.EndUT : p.eccentricity < 1.0 ? from + p.period : from;
                if (to > from && home.orbitingBodies != null)
                    foreach (CelestialBody m in home.orbitingBodies)
                    {
                        if (m == null || m == aim || m.orbit == null || m.sphereOfInfluence <= 0) continue;
                        double d = OrbitMath.ClosestApproach(p, m.orbit, from, to - from, out double t);
                        // closest at the very start: the path moves away from it (a correction just after leaving the Mun's sphere starts
                        // at its edge), no pass ahead
                        if (t - from < 1.0) continue;
                        double ratio = d / m.sphereOfInfluence;
                        if (ratio < bestRatio) { bestRatio = ratio; best = new Pass { Body = m, Distance = d, UT = t }; }
                    }
                if (final) break;
            }
            return best;
        }

        static JObj PassJson(Pass p, double now) => new JObj().Add("body", Places.Name(p.Body)).Add("closest_km", Math.Round(p.Distance / 1000.0))
            .Add("sphere_km", Math.Round(p.Body.sphereOfInfluence / 1000.0)).Add("in_s", Math.Round(p.UT - now))
            .Add("state", p.Inside ? "inside its sphere of influence" : p.Near ? "close outside its sphere (within " + Math.Round(NearShare * 100) + " % of its radius)" : "clear");

        /// <summary>
        /// FORK: R4-224 (r4) -- 'passes' in a plan's reply (any other moon within twice its sphere radius), a problem when the path goes
        /// inside one before <paramref name="aim"/>, and 'pass_warning' when it goes close by.
        /// </summary>
        static Pass AddPass(JObj result, List<string> problems, ManeuverNode node, CelestialBody aim, double now)
        {
            Pass pass = Closest(node, aim);
            if (pass.Body == null || pass.Distance >= 2.0 * pass.Body.sphereOfInfluence) return pass;
            result.Add("passes", PassJson(pass, now));
            if (pass.Inside)
            {
                if (EnteredFirst(node, aim) == null)
                    problems.Add("the path passes " + Places.Name(pass.Body) + " " + Math.Round(pass.Distance / 1000.0) + " km from its centre in " + Span(Math.Max(0, pass.UT - now)) + ", inside its sphere of influence ("
                        + Math.Round(pass.Body.sphereOfInfluence / 1000.0) + " km), before " + Places.Name(aim) + ", though the game's path does not show it yet");
            }
            else if (pass.Near)
                result.Add("pass_warning", "the path passes " + Places.Name(pass.Body) + " " + Math.Round(pass.Distance / 1000.0) + " km from its centre in " + Span(Math.Max(0, pass.UT - now))
                    + ", close outside its sphere of influence (" + Math.Round(pass.Body.sphereOfInfluence / 1000.0) + " km): a burn flown a little off, or a long burn spread along the orbit, can take it in, and "
                    + Places.Name(pass.Body) + " then bends the path (in a test, a Minmus transfer planned with no Mun on its path, flown with 927 m/s for 925.3 planned, met the Mun at 2,218 km). Fly the burn to a small residual, then plan correct before the pass and read 'passes' again.");
            return pass;
        }

        /// <summary>
        /// FORK: R4-165 (r4) -- ok and path in the reply; on problems the node is removed and the call refused (an error, so a flight
        /// plan's plan step fails), unless keep=true: then the node stays, with ok false and the problems listed.
        /// </summary>
        /// <summary>
        /// FORK: R4-177 (r4) -- the plan is an instant burn; a burn that takes a good part of an orbit gives its delta-v along an arc and
        /// the path flown is not the one planned (an ion craft's 921 m/s, 658 s transfer from a low circle, 35% of an orbit, missed
        /// Minmus by 4,677 km). Null when the burn is short or its time unknown.
        /// </summary>
        static string LongBurn(Vessel v, double deltaV, double period)
        {
            double t = AIBridge.Pilot.Guidance.BurnTime(v, deltaV);
            if (double.IsNaN(t) || t <= 0 || period <= 0 || double.IsInfinity(period)) return null;
            double share = t / period;
            if (share < 0.10) return null;
            return "The burn takes about " + Math.Round(t) + " s at full throttle, " + Math.Round(share * 100) + "% of an orbit: this plan is an instant burn, so the path flown will miss what it shows"
                + " (the longer the burn, the worse). Better with a low-thrust craft: raise the orbit in short burns at the periapsis (each under ~5% of an orbit) until a transfer is short"
                + " compared with the orbit, then plan it; after any long burn, plan correct to fix the arrival.";
        }

        static void Verdict(Call c, PatchedConicSolver solver, ManeuverNode node, JObj result, List<string> problems, double now, string hint)
        {
            if (problems.Count == 0) { result.Add("ok", true).Add("path", Path(node, now)); return; }
            if (c.Args.Bool("keep", false))
            {
                result.Add("ok", false).Add("problems", new List<object>(problems.ToArray())).Add("path", Path(node, now));
                return;
            }
            string best = "Best found: " + Math.Round(node.DeltaV.magnitude, 1) + " m/s in " + Span(Math.Max(0, node.UT - now)) + ". Path: " + PathText(node, now) + ".";
            ClearNodes(solver);
            throw new ApiException("Refused, and the node removed: " + string.Join("; ", problems.ToArray()) + ". " + best + " " + hint + " (keep=true keeps a node that fails these checks.)");
        }

        /// <summary>
        /// Derivative-free search: step each variable both ways, keep what improves, halve the steps when
        /// nothing does. Yields now and then so the game keeps rendering.
        /// </summary>
        static IEnumerator Search(double[] x, double[] step, double[] minStep, Func<double[], double> cost, int maxEvals, int perFrame = 10)
        {
            double best = cost(x);
            int evals = 1, sinceYield = 0;
            while (evals < maxEvals)
            {
                bool fine = true;
                for (int n = 0; n < x.Length; n++) if (step[n] > minStep[n]) fine = false;
                if (fine) break;
                bool improved = false;
                for (int n = 0; n < x.Length; n++)
                {
                    foreach (double sign in new[] { 1.0, -1.0 })
                    {
                        // Keep walking in a direction for as long as it pays off.
                        while (evals < maxEvals)
                        {
                            double old = x[n];
                            x[n] = old + sign * step[n];
                            double value = cost(x);
                            evals++;
                            if (++sinceYield >= perFrame) { sinceYield = 0; yield return null; }
                            if (value < best - 1e-6) { best = value; improved = true; }
                            else { x[n] = old; break; }
                        }
                    }
                }
                if (!improved) for (int n = 0; n < x.Length; n++) step[n] *= 0.5;
            }
            cost(x);
        }

        /// <summary>FORK: R4-272 (r4) -- the earliest burn a plan may take, in seconds from now: the latest of min_lead_s, in_seconds and ut
        /// (a game time), and at least <paramref name="floorS"/>; asked when any of the three was given. r4 before: transfer read only
        /// min_lead_s, so a crew that gave ut or in_seconds got the first window and waited whole parking orbits to reach a later one.</summary>
        static double EarliestLead(Call c, double now, double floorS, out bool asked)
        {
            double lead = floorS;
            asked = false;
            if (c.Args.Has("min_lead_s")) { lead = Math.Max(lead, c.Args.Num("min_lead_s")); asked = true; }
            if (c.Args.Has("in_seconds")) { lead = Math.Max(lead, c.Args.Num("in_seconds")); asked = true; }
            if (c.Args.Has("ut")) { lead = Math.Max(lead, c.Args.Num("ut") - now); asked = true; }
            return lead;
        }

        /// <summary>FORK: R4-272 (r4) -- <paramref name="t"/> moved on by whole steps (orbits, windows) to at least <paramref name="min"/>.</summary>
        static double StepTo(double t, double min, double step)
        {
            if (t >= min || !(step > 0)) return t;
            t += Math.Ceiling((min - t) / step) * step;
            return t < min ? t + step : t;
        }

        /// <summary>FORK: R4-272 (r4) -- a search's cost with a wall before the earliest burn asked for (x[0] is the burn's time).</summary>
        static Func<double[], double> NotBefore(Func<double[], double> cost, double earliestUT)
        {
            return x => x[0] < earliestUT ? 1e18 + (earliestUT - x[0]) : cost(x);
        }

        // ---------------------------------------------------------------- transfer to target

        static IEnumerator Transfer(Call c, Vessel v)
        {
            PatchedConicSolver solver = Solver(v);
            ITargetable target = v.targetObject;
            if (target == null) throw new ApiException("Set a target first (set_target), e.g. the Mun or another vessel.");
            Orbit o1 = v.orbit, o2 = target.GetOrbit();
            CelestialBody body = o1.referenceBody;
            var targetBody = target as CelestialBody;
            if (o2 != null && o2.referenceBody != body && targetBody != null && body.orbit != null && o2.referenceBody == body.referenceBody)
            {
                yield return Interplanetary(c, v, targetBody);
                yield break;
            }
            // FORK: R4-367 (r4) -- a craft or asteroid round the parent of the body orbited (an asteroid round the Sun from a Kerbin orbit):
            // the interplanetary burn aimed at its closest pass (was refused: 'orbits The Sun, not Kerbin')
            var targetCraft = target as Vessel;
            if (o2 != null && o2.referenceBody != body && targetCraft != null && body.orbit != null && o2.referenceBody == body.referenceBody)
            {
                yield return InterplanetaryToCraft(c, v, targetCraft);
                yield break;
            }
            if (o2 == null || o2.referenceBody != body)
            {
                string where = o2 != null ? Places.Name(o2.referenceBody) : "something else";
                throw new ApiException("'" + target.GetName() + "' orbits " + where + ", not " + Places.Name(body) + ". This planner handles targets orbiting the same body as your vessel (its moons, other vessels) and bodies that share your body's parent (other planets from a planetary orbit). Get into orbit around the right body first, or build the node by hand with add_node.");
            }
            if (o1.eccentricity >= 1.0) throw new ApiException("The vessel is on an escape trajectory; get into a closed orbit first.");

            double now = Planetarium.GetUniversalTime();
            double mu = body.gravParameter;
            double r1 = o1.semiMajorAxis, r2 = o2.semiMajorAxis;
            double transferTime = Math.PI * Math.Sqrt(Math.Pow((r1 + r2) / 2.0, 3) / mu);
            double n1 = 2.0 * Math.PI / o1.period, n2 = 2.0 * Math.PI / o2.period;
            if (Math.Abs(n1 - n2) < 1e-9) throw new ApiException("The target is on almost the same orbit as you; change your orbit's height first so that you drift relative to it.");

            // How far ahead of the vessel the target is right now, measured along the vessel's direction of travel.
            Vector3d normal = o1.GetOrbitNormal().normalized;
            Vector3d p1 = o1.getRelativePositionAtUT(now), vel1 = o1.getOrbitalVelocityAtUT(now);
            Vector3d p2 = o2.getRelativePositionAtUT(now);
            p2 -= normal * Vector3d.Dot(p2, normal);
            double lead = Vector3d.Angle(p1, p2) * Math.PI / 180.0;
            if (Vector3d.Dot(p2, vel1) < 0) lead = 2.0 * Math.PI - lead;
            double required = Math.PI - n2 * transferTime;
            double wait = Mod(lead - required, 2.0 * Math.PI) / (n1 - n2);
            if (n1 < n2) wait = Mod(required - lead, 2.0 * Math.PI) / (n2 - n1);
            double synodic = 2.0 * Math.PI / Math.Abs(n1 - n2);
            // FORK: R4-272 (r4) -- the first window at or after ut / in_seconds / min_lead_s
            double minLead = EarliestLead(c, now, 90.0, out bool askedTime);
            double firstWindow = StepTo(wait, 90.0, synodic);
            wait = StepTo(wait, minLead, synodic);
            // FORK: R4-296 (r4) -- the windows ahead, ranked by how far the target is off this orbit's plane where a plain transfer
            // meets it: a moon on a tilted orbit (Minmus, 6 deg) is met by the burn alone only near where the two planes cross, and
            // away from there the correction grows (a crew compared six previews: 175-263 m/s after the windows 13,000-70,000 s out,
            // 7.4 at 200,000). window="cheapest" takes the best within within_s (default half the target's orbit: the crossing comes
            // round twice in each)
            WindowScan scan = null;
            if (targetBody != null && Vector3d.Angle(o1.GetOrbitNormal(), o2.GetOrbitNormal()) >= 0.5)
                scan = ScanWindows(o1, o2, now + wait, synodic, transferTime, c.Args.Has("within_s") ? c.Args.Num("within_s") : 0.5 * o2.period);
            string windowAsked = (c.Args.Str("window") ?? "first").ToLowerInvariant();
            if (windowAsked != "first" && windowAsked != "cheapest")
                throw new ApiException("window: 'first' (the first window at or after the earliest burn; the default) or 'cheapest' (the window ahead, within within_s, where a plain transfer needs the least correction).");
            bool tookCheapest = false;
            double wallUT = now + minLead;
            if (windowAsked == "cheapest" && scan != null && scan.BestUT > now + wait + 1.0)
            {
                wait = scan.BestUT - now;
                tookCheapest = true;
                wallUT = Math.Max(wallUT, scan.BestUT - 0.5 * synodic);
            }
            bool walled = askedTime || tookCheapest;

            double desired;
            if (targetBody != null)
            {
                double defaultPe = MoonDefaultPe(targetBody);   // FORK: R4-187 (r4) -- shared with correct
                desired = targetBody.Radius + (c.Args.Has("periapsis_km") ? c.Args.Num("periapsis_km") * 1000.0 : defaultPe);
            }
            else desired = c.Args.Num("distance_m", 0);

            ClearNodes(solver);
            double ut0 = now + wait;
            ManeuverNode node = solver.AddManeuverNode(ut0);
            node.DeltaV = OrbitMath.ToNode(o1, ut0, OrbitMath.ChangeApsisDv(o1, ut0, r2));
            solver.UpdateFlightPlan();
            double baseRadial = node.DeltaV.x, baseNormal = node.DeltaV.y;
            double plainPro = node.DeltaV.z;   // FORK: R4-296 (r4) -- the plain transfer's prograde burn
            double hohmannDv = node.DeltaV.magnitude;   // FORK: R4-187 (r4) server note -- for the reply's 'note' on a costly path

            // FORK: R4-131 (r4) -- a path that meets another body first (the Mun on the way to Minmus) is worse than any clean miss:
            // r3/r4 looked for the target anywhere along the path and otherwise measured the miss as if the path went on unbent,
            // so the search could settle on a Mun encounter (a sandbox test: 37,438 km from Minmus)
            const double Blocked = 3e10;
            Func<double[], double> cost = x =>
            {
                node.UT = x[0];
                node.DeltaV = new Vector3d(baseRadial, baseNormal, x[1]);
                solver.UpdateFlightPlan();
                CelestialBody blocker = MetFirst(node, body, targetBody);
                if (targetBody != null && blocker == null)
                {
                    Orbit encounter = PatchAround(node, targetBody);
                    // FORK: R4-165 (r4) -- an encounter that leaves (or meets a moon) before its periapsis counts less than one that gets there
                    if (encounter != null)
                    {
                        double arrives = (ReachesPeriapsis(encounter) ? 0 : NotReached) + Math.Abs(encounter.PeR - desired);
                        // FORK: R4-224 (r4) -- another moon's sphere passed through (the game's patches not showing it) blocks the path; a
                        // close pass counts below every clear one
                        Pass pass = Closest(node, targetBody);
                        return pass.Inside ? Blocked + arrives : pass.Near ? NearMiss + arrives : arrives;
                    }
                }
                Orbit planned = node.nextPatch;
                if (planned == null) return 1e15;
                double span = planned.eccentricity < 1.0 ? planned.period : transferTime * 2.0;
                double miss = OrbitMath.ClosestApproach(planned, o2, x[0], Math.Min(span, transferTime * 1.6), out double _);
                double value = targetBody != null ? 1e10 + miss : Math.Max(0, miss - desired);
                return blocker != null ? Blocked + value : value;
            };

            // Coarse scan of the departure time first: the phase-angle estimate assumes circular, coplanar orbits.
            double[] xBest = { ut0, node.DeltaV.z };
            double bestCost = cost(xBest);
            double firstCost = bestCost;   // FORK: R4-224 (r4)
            if (bestCost > (targetBody != null ? 1e9 : 20000))
            {
                for (int n = -12; n <= 12; n++)
                {
                    double ut = ut0 + n * o1.period / 60.0;
                    if (ut < wallUT) continue;   // FORK: R4-296 (r4) -- now + minLead, or half a window before the cheapest taken
                    double value = cost(new[] { ut, xBest[1] });
                    if (value < bestCost) { bestCost = value; xBest[0] = ut; }
                    if ((n & 3) == 0) yield return null;
                }
            }
            // FORK: R4-131 (r4) -- every departure near the first window meets another body first: the next windows, one
            // synodic period apart, until one is clear (the other body moves on meanwhile), at most 16
            // FORK: R4-224 (r4) -- also while the best passes close by another moon
            for (int k = 1; k <= 16 && (bestCost >= Blocked || CloseOnly(bestCost)); k++)
            {
                double centre = ut0 + k * synodic;
                for (int n = -6; n <= 6; n++)
                {
                    double ut = centre + n * o1.period / 60.0;
                    double value = cost(new[] { ut, xBest[1] });
                    if (value < bestCost) { bestCost = value; xBest[0] = ut; }
                }
                yield return null;
            }
            double[] x = { xBest[0], xBest[1] };
            yield return Search(x, new[] { o1.period / 200.0, 4.0 }, new[] { 0.05, 0.004 }, walled ? NotBefore(cost, wallUT) : cost, 260);
            if (node.UT < now + 20) { node.UT += o1.period; solver.UpdateFlightPlan(); }

            // FORK: R4-187 (r4) -- the correction on the way, a second node (TransferFix)
            double tiltDeg = Vector3d.Angle(o1.GetOrbitNormal(), o2.GetOrbitNormal());
            bool withFix = targetBody != null && c.Args.Bool("correction", true);
            var fixA = new TransferFix();
            if (withFix) yield return TransferFix.Add(solver, node, body, targetBody, o2, desired, transferTime, fixA);
            ManeuverNode fix = fixA.Node;
            List<CorrectionTry> fixTries = fixA.Tries;

            // FORK: R4-296 (r4) -- the search above takes any path that meets the target over every one that passes it, so near a window
            // where a plain path passes a tilted moon by it settled on a faster one (949 and 971 m/s where a plain transfer costs 908,
            // Minmus from 99 km), and where none met it, on a path whose correction could cost far more than a plain one's. When the
            // search's burn is over the plain one or its plan fails, the plain burn (its apoapsis at the target's distance; only its
            // time searched, in the same window) is planned with its correction too, and the cheaper total that passes is kept.
            List<object> compared = null;
            if (withFix && (node.DeltaV.magnitude > hohmannDv + 2.0 || !TransferOk(node, body, targetBody, desired)))
            {
                double aUT = node.UT;
                Vector3d aDv = node.DeltaV;
                bool aHasFix = fix != null;
                double aFixUT = aHasFix ? fix.UT : 0.0;
                Vector3d aFixDv = aHasFix ? fix.DeltaV : Vector3d.zero;
                bool aOk = TransferOk(node, body, targetBody, desired);
                double aTotal = aDv.magnitude + aFixDv.magnitude;
                if (fix != null) { fix.RemoveSelf(); fix = null; solver.UpdateFlightPlan(); }

                double centre = ut0 + Math.Round((aUT - ut0) / synodic) * synodic;
                Func<double[], double> plain = u => cost(new[] { u[0], plainPro });
                double[] ub = { Math.Max(centre, wallUT) };
                double bestPlain = plain(ub);
                for (int n = -12; n <= 12; n++)
                {
                    double ut = centre + n * o1.period / 60.0;
                    if (ut < wallUT) continue;
                    double value = plain(new[] { ut });
                    if (value < bestPlain) { bestPlain = value; ub[0] = ut; }
                    if ((n & 3) == 0) yield return null;
                }
                yield return Search(ub, new[] { o1.period / 200.0 }, new[] { 0.05 }, NotBefore(plain, wallUT), 120);
                var fixB = new TransferFix();
                yield return TransferFix.Add(solver, node, body, targetBody, o2, desired, transferTime, fixB);
                bool bOk = TransferOk(node, body, targetBody, desired);
                double bFix = fixB.Node != null ? fixB.Node.DeltaV.magnitude : 0.0;
                double bTotal = node.DeltaV.magnitude + bFix;
                bool takeB = bOk && (!aOk || bTotal < aTotal - 1.0);
                compared = new List<object>
                {
                    PathRow(aDv.magnitude > hohmannDv + 2.0 ? "faster" : "plain, first search", aDv.magnitude, aFixDv.magnitude, aOk, !takeB, aUT - now),
                    PathRow("plain", node.DeltaV.magnitude, bFix, bOk, takeB, node.UT - now),
                };
                if (takeB) { fix = fixB.Node; fixTries = fixB.Tries; }
                else
                {
                    if (fixB.Node != null) fixB.Node.RemoveSelf();
                    node.UT = aUT;
                    node.DeltaV = aDv;
                    solver.UpdateFlightPlan();
                    if (aHasFix) { fix = solver.AddManeuverNode(aFixUT); fix.DeltaV = aFixDv; solver.UpdateFlightPlan(); }
                    fixTries = fixA.Tries;
                }
            }

            host.Note("planned transfer to " + target.GetName() + ": " + Math.Round(node.DeltaV.magnitude, 1) + " m/s"
                + (fix != null ? ", and a correction of " + Math.Round(fix.DeltaV.magnitude, 1) + " m/s in " + Span(fix.UT - now) : ""));
            var result = new JObj().Add("nodes", NavApi.Nodes(v));
            // FORK: R4-272 (r4) -- the windows: when this burn is, how far apart windows come, and the earliest asked for
            var windows = new JObj().Add("burn_in_s", Math.Round(node.UT - now)).Add("every_s", Math.Round(synodic))
                .Add("first_in_s", Math.Round(firstWindow));
            if (askedTime) windows.Add("from_in_s", Math.Round(minLead)).Add("rule", "the first window at or after the latest of ut, in_seconds and min_lead_s");
            // FORK: R4-296 (r4) -- the windows ahead and the cheapest, from where the target is against this orbit's plane
            double thisTotal = node.DeltaV.magnitude + (fix != null ? fix.DeltaV.magnitude : 0.0);
            string windowHint = null;
            if (scan != null)
            {
                double bestLead = Math.Max(minLead, scan.BestUT - now - 0.25 * synodic);
                var cheapest = new JObj().Add("in_s", Math.Round(scan.BestUT - now)).Add("min_lead_s", Math.Round(bestLead)).Add("ut", Math.Round(now + bestLead, 1))
                    .Add("offset_km", Math.Round(scan.BestOffset / 1000.0)).Add("est_correction_m_s", Math.Round(scan.BestEst, 1));
                windows.Add("ahead", new JObj().Add("searched_s", Math.Round(scan.Within)).Add("windows", scan.Count)
                    .Add("first_offset_km", Math.Round(scan.FirstOffset / 1000.0)).Add("first_est_correction_m_s", Math.Round(scan.FirstEst, 1))
                    .Add("cheapest", cheapest).Add("taken", tookCheapest ? "cheapest" : "first")
                    .Add("how", "offset: how far " + Places.Name(targetBody) + " is from this orbit's plane when a plain transfer in that window gets there (its orbit is tilted " + Math.Round(tiltDeg, 1)
                        + " deg to yours); est_correction: the burn across the plane at the coast's cheap point that moves the path that far, a rough guide (the plan's own correction also sets the periapsis). The cheapest is the earliest window within 2 m/s of the least. window=\"cheapest\" takes it, or pass its ut or min_lead_s."));
                if (!tookCheapest && thisTotal - (hohmannDv + scan.BestEst) > 15.0 && scan.BestUT > node.UT + 0.5 * synodic)
                    windowHint = "this window costs " + Math.Round(thisTotal) + " m/s in all; the window in " + Span(scan.BestUT - now) + " should cost about " + Math.Round(hohmannDv + scan.BestEst)
                        + " (a plain transfer and a correction of about " + Math.Round(scan.BestEst) + " m/s): window=\"cheapest\", or ut=" + Math.Round(now + bestLead, 1) + ".";
            }
            else if (windowAsked == "cheapest" && targetBody != null)
                windows.Add("ahead", new JObj().Add("taken", "first").Add("how", Places.Name(targetBody) + "'s orbit is in this orbit's plane (within 0.5 deg): every window costs about the same, so the first was taken."));
            result.Add("windows", windows);
            if (compared != null) result.Add("compared", compared);   // FORK: R4-296 (r4)
            if (windowHint != null) result.Add("window_hint", windowHint);
            string longBurn = LongBurn(v, node.DeltaV.magnitude, o1.period);   // FORK: R4-177 (r4)
            if (longBurn != null) result.Add("long_burn", longBurn);
            // FORK: R4-187 (r4) server note -- a 1,005.9 m/s fast path where a plain transfer costs about 921: said, so a later window is tried
            if (node.DeltaV.magnitude > hohmannDv * 1.05)
                result.Add("note", "this burn is " + Math.Round(node.DeltaV.magnitude - hohmannDv) + " m/s over a plain transfer's " + Math.Round(hohmannDv) + " m/s: "
                    + (compared != null ? "the plain path with its correction costs more in all or fails here ('compared'), so the faster one was kept." // FORK: R4-296 (r4)
                                        : "near the departure times tried, the plain path meets another body or misses, so a faster one was taken.")
                    + " A window an orbit or more later may cost less: plan again then" + (scan != null ? ", or see windows.ahead." : "."));
            if (targetBody == null) { c.Result = result; yield break; }
            if (fix != null)   // FORK: R4-187 (r4)
                result.Add("correction", new JObj().Add("in_s", Math.Round(fix.UT - now)).Add("dv_m_s", Math.Round(fix.DeltaV.magnitude, 1))
                        .Add("total_dv_m_s", Math.Round(node.DeltaV.magnitude + fix.DeltaV.magnitude, 1)).Add("tilt_deg", Math.Round(tiltDeg, 1))
                        // FORK: R4-187 (r4) test note (T1) -- planned 8.2 m/s, it came to 41.6 after a transfer burn flown 1.2 m/s over
                        .Add("estimate", "the correction depends strongly on how exactly the transfer burn is flown (in a test, 8.2 m/s planned came to 41.6 m/s after a burn 1.2 m/s over): plan correct again after the burn, and fly the transfer burn to a small residual")
                        .Add("why", (tiltDeg >= 1.0 ? "the burn alone passes " + Places.Name(targetBody) + " by (its orbit is tilted " + Math.Round(tiltDeg, 1) + " deg to yours)" : "the burn alone does not give the periapsis wanted at " + Places.Name(targetBody))
                            + "; the second node, on the coast where a correction costs least, carries the path to it"))
                    .Add("tried", TriesList(fixTries, now));
            else if (fixTries.Count > 0) result.Add("correction_tried", TriesList(fixTries, now));
            // FORK: R4-165 (r4) -- the path check; upstream and r4 before: a warning, and the node stayed
            List<string> problems = CheckArrival(node, targetBody, desired, null, out Orbit arrival);
            CelestialBody inTheWay = MetFirst(node, body, targetBody);   // FORK: R4-131 (r4)
            if (inTheWay != null && problems.Count == 0) problems.Add("the path meets " + Places.Name(inTheWay) + " before " + Places.Name(targetBody));
            Pass pass = AddPass(result, problems, node, targetBody, now);   // FORK: R4-224 (r4)
            bool closeBy = pass.Near && !pass.Inside;
            // FORK: R4-224 (r4) -- the first window passed close by (or through) another moon and a later one was taken
            if ((firstCost >= Blocked || CloseOnly(firstCost)) && node.UT > ut0 + 0.5 * synodic)
                result.Add("window_note", "the first window (in " + Span(Math.Max(0, ut0 - now)) + ") passes another moon too closely or meets it; this burn is a later window, in " + Span(Math.Max(0, node.UT - now)) + ".");
            if (arrival != null) result.Add("arrival", new JObj().Add("body", Places.Name(targetBody)).Add("periapsis_m", Math.Round(arrival.PeA)).Add("wanted_periapsis_m", Math.Round(desired - targetBody.Radius)).Add("reaches_its_soi_in_s", Math.Round(arrival.StartUT - now)));
            // FORK: R4-177 (r4) test note (check G7) -- with a long burn the next step says so ("ok" with "next: execute_node" read as no warning)
            if (problems.Count == 0) result.Add("next_step", longBurn != null
                ? "the path is right for an instant burn, but this burn is long (long_burn): raise the orbit in short burns at the periapsis first and plan again; or execute_node, then plan correct before the encounter, then warp to=soi"
                : fix != null   // FORK: R4-187 (r4)
                    ? "two nodes: the transfer burn, then the correction (" + Math.Round(fix.DeltaV.magnitude, 1) + " m/s in " + Span(fix.UT - now) + "). execute_node (the transfer burn); then plan correct with no in_seconds"
                      + " (it aims again from the path as flown, at the same cheap point; the second node here is the estimate), warp to=node, execute_node; then warp to=soi, then plan circularize at periapsis around " + Places.Name(targetBody) + " and execute it to capture."
                    : closeBy   // FORK: R4-224 (r4)
                        ? "execute_node, fly it to a small residual; then, before the close pass by " + Places.Name(pass.Body) + " (pass_warning), plan correct body=" + Places.Name(targetBody) + " and read 'passes' in its reply, execute it; then warp to=soi, then plan circularize at periapsis around " + Places.Name(targetBody) + " and execute it to capture."
                        : "execute_node, then warp to=soi, then plan circularize at periapsis around " + Places.Name(targetBody) + " and execute it to capture.");
            string hint = inTheWay != null || EnteredFirst(node, targetBody) != null || pass.Inside   // FORK: R4-224 (r4) -- or a sphere passed through
                ? "Another body is in the way at every departure tried, about 16 orbits ahead: wait an orbit or more and plan again, or change the node by hand (ksp_node edit) and watch target_approach."
                : "Check that your orbit is roughly circular and in the same plane as the target (match_planes), then plan again.";
            // FORK: R4-187 (r4)
            if (fix == null && fixTries.Count > 0)
            {
                double least = double.MaxValue;
                foreach (CorrectionTry t in fixTries) least = Math.Min(least, t.Dv.magnitude);
                hint = "A correction on the way (tried " + fixTries.Count + " time" + (fixTries.Count == 1 ? "" : "s") + ", the least " + Math.Round(least, 1) + " m/s) did not reach " + Places.Name(targetBody) + " either. " + hint;
            }
            Verdict(c, solver, node, result, problems, now, hint);
            c.Result = result;
        }

        /// <summary>
        /// FORK: R4-187 (r4), a class of its own since R4-296 -- transfer's second node. A moon whose orbit is tilted to the craft's
        /// (Minmus, 6 deg) is met by the burn alone only when it is near where the two planes cross as the craft gets there; otherwise
        /// the path passes thousands of km above or below it (1,940 to 3,940 km in test flights) and the plan was refused, the crews
        /// fixing it with a correction by hand: now a second node, the correction at the coast's cheap point (CheapCorrectionUT),
        /// searched as correct does, carries the path to it.
        /// </summary>
        sealed class TransferFix
        {
            public ManeuverNode Node;
            public readonly List<CorrectionTry> Tries = new List<CorrectionTry>();

            /// <summary>Adds the correction after <paramref name="node"/> when the burn alone does not arrive as wanted and nothing else is met
            /// first; leaves it only when a try passes the path check.</summary>
            public static IEnumerator Add(PatchedConicSolver solver, ManeuverNode node, CelestialBody body, CelestialBody targetBody, Orbit o2, double desired, double transferTime, TransferFix into)
            {
                if (MetFirst(node, body, targetBody) != null || CheckArrival(node, targetBody, desired, null, out Orbit _).Count == 0) yield break;
                Orbit cruise = node.nextPatch;
                double cheap = CheapCorrectionUT(cruise, node.UT + 1.0);
                double end = cruise != null && cruise.patchEndTransition != Orbit.PatchTransitionType.FINAL ? cruise.EndUT : double.MaxValue;
                double first = double.NaN, second = double.NaN;
                if (!double.IsNaN(cheap) && cheap > node.UT + 1200 && cheap < end - 1800 && cheap - node.UT < 0.5 * cruise.period)
                {
                    first = cheap;
                    // (not there: halfway from the burn to the cheap point, where a miss in time rather than in height costs less)
                    second = 0.5 * (node.UT + 1200 + cheap);
                }
                // FORK: R4-187 (r4) server note -- an open (fast) path has no cheap point: a third and two thirds of the way to the closest
                // approach (a 1,005.9 m/s hyperbolic transfer that passed Minmus by 346 km came with no correction)
                else if (cruise != null && cruise.eccentricity >= 1.0)
                {
                    OrbitMath.ClosestApproach(cruise, o2, node.UT, transferTime * 1.6, out double tClose);
                    double reach = Math.Min(tClose, end) - node.UT;
                    if (!double.IsNaN(reach) && reach > 3600) { first = node.UT + reach / 3.0; second = node.UT + reach * 2.0 / 3.0; }
                }
                if (double.IsNaN(first)) yield break;
                // FORK: R4-296 (r4) -- the coast as it is before the correction, for the seeds
                var coast = new Orbit();
                coast.UpdateFromStateVectors(cruise.getRelativePositionAtUT(node.UT + 1.0), cruise.getOrbitalVelocityAtUT(node.UT + 1.0), cruise.referenceBody, node.UT + 1.0);
                Func<double, List<Vector3d>> seeds = t => CrossSeeds(coast, o2, t, transferTime);
                ManeuverNode fix = solver.AddManeuverNode(first);
                yield return TryCorrections(solver, fix, targetBody, desired, new List<double> { first }, into.Tries, 2000, null, seeds);
                if (!into.Tries[0].Ok) yield return TryCorrections(solver, fix, targetBody, desired, new List<double> { second }, into.Tries, 2000, null, seeds);
                bool fixOk = false;
                foreach (CorrectionTry t in into.Tries) if (t.Ok) fixOk = true;
                if (!fixOk) { fix.RemoveSelf(); solver.UpdateFlightPlan(); }
                else into.Node = fix;
            }
        }

        /// <summary>
        /// FORK: R4-296 (r4) -- starts for transfer's correction search at <paramref name="tFix"/>: the burn across the coast's plane that
        /// moves the path, where it comes closest to the target's orbit, by the target's distance from that plane (r_close sin(sweep)
        /// r_fix / h of it for each m/s), one each way; none when the target is within 1 km of the plane or the sweep is too small.
        /// </summary>
        static List<Vector3d> CrossSeeds(Orbit coast, Orbit o2, double tFix, double transferTime)
        {
            var list = new List<Vector3d>();
            OrbitMath.ClosestApproach(coast, o2, tFix, transferTime * 1.6, out double tClose);
            if (double.IsNaN(tClose) || tClose <= tFix + 60.0) return list;
            Vector3d rF = coast.getRelativePositionAtUT(tFix), rC = coast.getRelativePositionAtUT(tClose);
            Vector3d hVec = Vector3d.Cross(rF, coast.getOrbitalVelocityAtUT(tFix));
            double h = hVec.magnitude;
            if (!(h > 0)) return list;
            double off = Math.Abs(Vector3d.Dot(o2.getRelativePositionAtUT(tClose), hVec / h));
            double perMs = rC.magnitude * Math.Sin(Vector3d.Angle(rF, rC) * Math.PI / 180.0) * rF.magnitude / h;
            if (off < 1000.0 || !(perMs > 1000.0)) return list;
            double cross = Math.Min(300.0, off / perMs);
            list.Add(new Vector3d(0, cross, 0));
            list.Add(new Vector3d(0, -cross, 0));
            return list;
        }

        /// <summary>FORK: R4-296 (r4) -- a correction search's end, to choose among its starts: a path that passes, by its burn; then one that
        /// arrives, by its periapsis miss; then none.</summary>
        static double SeedScore(ManeuverNode node, CelestialBody body, double desired)
        {
            if (PathOk(node, body, desired)) return node.DeltaV.magnitude;
            Orbit arrival = PatchAround(node, body);
            if (arrival != null) return 1e6 + Math.Abs(arrival.PeR - desired) / 1000.0 + node.DeltaV.magnitude;
            return 1e9 + node.DeltaV.magnitude;
        }

        /// <summary>FORK: R4-296 (r4) -- the transfer's whole path (through a correction node after it) passes the check: nothing met first, the
        /// periapsis wanted reached, no other moon's sphere passed through.</summary>
        static bool TransferOk(ManeuverNode node, CelestialBody home, CelestialBody target, double desired)
            => MetFirst(node, home, target) == null && CheckArrival(node, target, desired, null, out Orbit _).Count == 0 && !Closest(node, target).Inside;

        /// <summary>FORK: R4-296 (r4) -- one of the two paths compared in a window, for the reply.</summary>
        static JObj PathRow(string path, double transfer, double correction, bool ok, bool chosen, double inS)
        {
            return new JObj().Add("path", path).Add("transfer_m_s", Math.Round(transfer, 1)).Add("correction_m_s", Math.Round(correction, 1))
                .Add("total_m_s", Math.Round(transfer + correction, 1)).Add("burn_in_s", Math.Round(inS)).Add("ok", ok).Add("chosen", chosen);
        }

        /// <summary>FORK: R4-296 (r4) -- the plain-transfer windows ahead: where the target is against the craft's orbit plane in each.</summary>
        sealed class WindowScan
        {
            public double Within, FirstOffset, FirstEst, BestUT, BestOffset, BestEst;
            public int Count;
        }

        /// <summary>
        /// FORK: R4-296 (r4) -- the windows from <paramref name="firstUT"/> on, one every <paramref name="synodic"/> seconds, as many as
        /// fit in <paramref name="within"/>: how far off the craft's orbit plane the target is when a plain transfer gets there (half an
        /// orbit and <paramref name="transferTime"/> after the burn), and the burn across the plane at the coast's cheap point that moves
        /// the arrival that far: r2 sin(v) a / h for each m/s, with cos v = -e there (CheapCorrectionUT). The cheapest is the earliest
        /// window within 2 m/s of the least.
        /// </summary>
        static WindowScan ScanWindows(Orbit o1, Orbit o2, double firstUT, double synodic, double transferTime, double within)
        {
            double r1 = o1.semiMajorAxis, r2 = o2.semiMajorAxis, mu = o1.referenceBody.gravParameter;
            double a = 0.5 * (r1 + r2), e = Math.Abs(r2 - r1) / (r1 + r2), h = Math.Sqrt(mu * a * (1.0 - e * e));
            double perMs = r2 * Math.Sqrt(1.0 - e * e) * a / h;
            Vector3d n1 = o1.GetOrbitNormal().normalized;
            int count = (int)Math.Min(4000, Math.Floor(Math.Max(0.0, within) / synodic) + 1);
            var offsets = new double[count];
            double least = double.MaxValue;
            for (int k = 0; k < count; k++)
            {
                offsets[k] = Math.Abs(Vector3d.Dot(o2.getRelativePositionAtUT(firstUT + k * synodic + transferTime), n1));
                least = Math.Min(least, offsets[k]);
            }
            var scan = new WindowScan { Within = within, Count = count, FirstOffset = offsets[0], FirstEst = offsets[0] / perMs };
            for (int k = 0; k < count; k++)
                if (offsets[k] / perMs <= least / perMs + 2.0) { scan.BestUT = firstUT + k * synodic; scan.BestOffset = offsets[k]; scan.BestEst = offsets[k] / perMs; break; }
            return scan;
        }

        // FORK: R4-165 (r4) -- in a search's cost: an arrival that does not reach its periapsis, above every arrival that does
        // and below every path that does not arrive at all (those cost 1e10 or more)
        const double NotReached = 5e9;

        /// <summary>FORK: R4-224 (r4) -- in the correction's cost: an arrival after another moon's sphere (entered first, or passed through), below a
        /// close pass and above an arrival that does not reach its periapsis; with one that does not, still below no arrival at all.</summary>
        const double OtherFirst = 3e9;

        /// <summary>FORK: R4-224 (r4) -- a cost whose only fault is a close pass by another moon (NearMiss plus an arrival's miss).</summary>
        static bool CloseOnly(double cost) => cost >= NearMiss && cost < NotReached;

        /// <summary>
        /// (Since 2026-10-20.) A rendezvous with a craft on nearly the same orbit: a phasing burn, a little prograde or retrograde,
        /// so that after one to eight orbits on the new orbit the vessel is back where it burned just as the target gets
        /// there; then match_velocity at that moment (meet_in_s). The Hohmann transfer ("transfer") waits for the phase between the two
        /// to come round, and between orbits a few kilometres apart that is days: 2.4 days for the docking test's halves some 9 km
        /// apart in height (AI Bridge 18.1). Picks the cheapest of one to eight orbits, burning a minute from now or at the orbit's
        /// next low or high point, never taking the orbit's low point under the air's top (or 5 km over the ground), and refines
        /// the burn's time and size by the closest approach the game works out.
        /// </summary>
        static IEnumerator Rendezvous(Call c, Vessel v)
        {
            PatchedConicSolver solver = Solver(v);
            ITargetable target = v.targetObject;
            if (target == null) throw new ApiException("Set a target first (set_target): the craft to meet.");
            Orbit o1 = v.orbit, o2 = target.GetOrbit();
            if (o2 == null || o2.referenceBody != o1.referenceBody) throw new ApiException("The target must orbit the same body as your vessel.");
            if (o1.eccentricity >= 1.0 || o2.eccentricity >= 1.0) throw new ApiException("Both orbits must be closed.");
            CelestialBody body = o1.referenceBody;
            double now = Planetarium.GetUniversalTime();
            double lead0 = EarliestLead(c, now, 60.0, out bool _);   // FORK: R4-272 (r4) -- also ut and in_seconds (were ignored)
            double floor = body.Radius + (body.atmosphere ? body.atmosphereDepth : 0) + 5000;
            // FORK: R4-278 (r4) -- a craft already orbiting under that floor in the air's world (an ascent's 75 km orbit, 73.5 x 74.6
            // km: every phasing orbit and the two-burn plan were refused, as each starts at the craft's own height) may phase down to
            // its own low point, never within a kilometre of the air; on an airless world the floor stays (it keeps clear of hills)
            if (body.atmosphere) floor = Math.Max(body.Radius + body.atmosphereDepth + 1000, Math.Min(floor, o1.PeR - 100));
            // (the burn a minute from now, or at the orbit's next low or high point: from the low point a slightly faster orbit stays
            // clear of the air where one from the high point would not; 2026-10-20, the docking test's halves 26 km apart at 87 km
            // up: from where the craft was, only a high orbit four times round was clear, 145 m/s each way)
            var burns = new List<double> { now + lead0 };
            double toPe = o1.timeToPe, toAp = o1.timeToAp;
            // FORK: R4-272 (r4) -- a lead longer than an orbit: as many orbits on as it takes
            toPe = StepTo(toPe, lead0, o1.period);
            toAp = StepTo(toAp, lead0, o1.period);
            burns.Add(now + toPe);
            burns.Add(now + toAp);
            // FORK: R4-258 (r4) -- one burn returns the craft to the burn's height, so a target higher or lower there was missed by the
            // gap (2,597 m from 99 km to a target at 101.6 km, twice); where the gap is more than a few hundred metres, two burns: the
            // first moves the far side of the orbit to the target's height, the phasing burn is made there, half an orbit on, and the
            // craft comes back to that height when the target gets there. The cheaper plan wins, a metre of gap counted as 0.01 m/s.
            Phasing best = null;
            foreach (double burnUT in burns)
            {
                Phasing one = PhaseAt(o1, o2, burnUT, floor);
                if (one != null)
                {
                    one.Gap = Math.Abs(o2.getRelativePositionAtUT(one.MeetUT).magnitude - OrbitMath.Radius(o1, burnUT));
                    one.Score = Math.Abs(one.Dv) + 0.3 * one.K + (burnUT - now) / 600.0 + one.Gap / 100.0;
                    if (best == null || one.Score < best.Score) best = one;
                }
                // (the first of two burns: the far side of the orbit to the target's height there)
                Vector3d here = o1.getRelativePositionAtUT(burnUT);
                double farR = o2.RadiusAtTrueAnomaly(o2.GetTrueAnomalyOfZupVector(-here));
                Vector3d dv1 = OrbitMath.ChangeApsisDv(o1, burnUT, farR);
                var mid = new Orbit();
                mid.UpdateFromStateVectors(here, o1.getOrbitalVelocityAtUT(burnUT) + dv1.xzy, body, burnUT);
                if (mid.eccentricity >= 1.0 || mid.PeR < floor) continue;
                double at2 = burnUT + 0.5 * mid.period;
                Phasing two = PhaseAt(mid, o2, at2, floor);
                if (two == null) continue;
                two.First = dv1; two.FirstUT = burnUT; two.FirstOrbit = o1;
                two.Gap = Math.Abs(o2.getRelativePositionAtUT(two.MeetUT).magnitude - OrbitMath.Radius(mid, at2));
                two.Score = dv1.magnitude + Math.Abs(two.Dv) + 0.3 * two.K + (at2 - now) / 600.0 + two.Gap / 100.0 + 1.0;
                if (best == null || two.Score < best.Score) best = two;
            }
            // FORK: R4-278 (r4) -- the floor and this orbit's low point said, and the other way named
            if (best == null) throw new ApiException("No phasing orbit of one to eight turns keeps its low point above " + Math.Round((floor - body.Radius) / 1000.0, 1) + " km here"
                + (body.atmosphere ? " (clear of the air)" : " (5 km over the ground's datum, clear of hills)") + "; this orbit's low point is " + Math.Round(o1.PeA / 1000.0, 1)
                + " km. Raise the orbit first, or use ksp_plan transfer to the vessel: a Hohmann transfer, which waits for the phase between the two to come round (hours when the orbits are close in height).");
            ClearNodes(solver);
            if (best.FirstOrbit != null)
            {
                ManeuverNode first = solver.AddManeuverNode(best.FirstUT);
                first.DeltaV = OrbitMath.ToNode(best.FirstOrbit, best.FirstUT, best.First);
                solver.UpdateFlightPlan();
            }
            ManeuverNode node = solver.AddManeuverNode(best.UT);
            node.DeltaV = new Vector3d(0, 0, best.Dv);
            solver.UpdateFlightPlan();
            double bestPeriod = best.Period, notBefore = best.FirstOrbit != null ? best.FirstUT + 30.0 : now + 30.0;
            int bestK = best.K;
            double span = bestK * bestPeriod + 0.5 * bestPeriod;
            Func<double[], double> cost = x =>
            {
                // (never a burn less than half a minute off, or than half a minute after the first burn: the search could otherwise
                // walk the node into the past)
                if (x[0] < notBefore) return 1e15;
                node.UT = x[0];
                node.DeltaV = new Vector3d(0, 0, x[1]);
                solver.UpdateFlightPlan();
                Orbit planned = node.nextPatch;
                if (planned == null || planned.eccentricity >= 1.0 || planned.PeR < floor) return 1e15;
                return OrbitMath.ClosestApproach(planned, o2, x[0] + 0.5 * bestPeriod, span, out double _);
            };
            double[] xs = { best.UT, best.Dv };
            yield return Search(xs, new[] { 20.0, 0.5 }, new[] { 0.05, 0.002 }, cost, 300);
            Orbit after = node.nextPatch;
            double meetUT = node.UT, miss = double.NaN;
            if (after != null) miss = OrbitMath.ClosestApproach(after, o2, node.UT + 0.5 * bestPeriod, span, out meetUT);
            // FORK: R4-271 (r4) -- how far the meet is missed when the phasing burn is 0.01 m/s off (each way, the worse), and the close
            // passes before the meet: a test's burns each 0.02 m/s short missed by 105 to 313 m where the plans said 17 m or less, and
            // one plan's 3 m meet came 1,850 s after a first pass at 100 m that the reply did not name
            double offMiss = double.NaN;
            var passes = new List<object>();
            if (after != null)
            {
                double baseDv = node.DeltaV.z;
                foreach (double off in new[] { 0.01, -0.01 })
                {
                    node.DeltaV = new Vector3d(0, 0, baseDv + off);
                    solver.UpdateFlightPlan();
                    if (node.nextPatch == null) continue;
                    double m = OrbitMath.ClosestApproach(node.nextPatch, o2, meetUT - 0.25 * bestPeriod, 0.5 * bestPeriod, out double _);
                    offMiss = double.IsNaN(offMiss) ? m : Math.Max(offMiss, m);
                }
                node.DeltaV = new Vector3d(0, 0, baseDv);
                solver.UpdateFlightPlan();
                after = node.nextPatch;
                if (after != null)
                    foreach (var p in OrbitMath.Passes(after, o2, node.UT + 60.0, meetUT - node.UT - 0.25 * bestPeriod, 5000.0))
                        passes.Add(new JObj().Add("in_s", Math.Round(p.Key - now)).Add("ut", Math.Round(p.Key, 1)).Add("distance_m", Math.Round(p.Value)));
            }
            int burnsPlanned = best.FirstOrbit != null ? 2 : 1;
            double total = (best.FirstOrbit != null ? best.First.magnitude : 0) + node.DeltaV.magnitude;
            host.Note("planned a rendezvous with " + target.GetName() + " in " + bestK + " orbit" + (bestK == 1 ? "" : "s") + ", " + burnsPlanned + " burn" + (burnsPlanned == 1 ? "" : "s") + ": " + Math.Round(total, 1) + " m/s");
            var res = new JObj().Add("orbits", bestK).Add("burns", burnsPlanned).Add("closest_approach_m", Math.Round(miss)).Add("meet_in_s", Math.Round(meetUT - now))
                .Add("meet_ut", Math.Round(meetUT, 1)).Add("dv_total", Math.Round(total, 2));
            if (burnsPlanned == 2) res.Add("height_gap_m", Math.Round(Math.Abs(o2.getRelativePositionAtUT(meetUT).magnitude - OrbitMath.Radius(o1, best.FirstUT))))
                .Add("why_two_burns", "the target is higher or lower where you meet: the first burn takes the far side of your orbit to its height, the second (half an orbit on) is the phasing burn");
            // FORK: R4-271 (r4)
            if (!double.IsNaN(offMiss))
                res.Add("miss_if_off_0_01_m_s", Math.Round(offMiss))
                   .Add("precision", "a phasing burn 0.01 m/s off misses the target by about " + Math.Round(offMiss) + " m: run execute_node without tolerance (a burn under "
                        + NodeProgram.FineBelowDv + " m/s is flown to " + NodeProgram.FineTolerance + " m/s) and read its result's m/s given and residual; a few minutes before meet_ut, plan match_velocity and read its closest approach");
            if (passes.Count > 0)
                res.Add("passes_before_meet", passes)
                   .Add("passes_note", "the craft passes the target " + passes.Count + (passes.Count == 1 ? " time" : " times") + " within 5 km before the meet (closest_approach_m is the meet itself)");
            res.Add("nodes", NavApi.Nodes(v));
            res.Add("next_step", burnsPlanned == 2
                ? "execute_node (the first burn), then execute_node again (the phasing burn), then plan match_velocity with in_seconds = meet_in_s less the time already gone (or meet_ut less ksp_time's ut), execute it, then dock."
                : "execute_node, then plan match_velocity with in_seconds = meet_in_s less the time already gone (or meet_ut less ksp_time's ut), execute it, then dock.");
            c.Result = res;
        }

        /// <summary>FORK: R4-258 (r4) -- a phasing burn: when, how much (prograde), the orbits waited and the period; with two burns
        /// also the first (world dv, its time and the orbit it is burned on).</summary>
        sealed class Phasing
        {
            public double UT, Dv, Period, MeetUT, Gap, Score;
            public int K;
            public Vector3d First;
            public double FirstUT;
            public Orbit FirstOrbit;
        }

        /// <summary>FORK: R4-258 (r4) -- (the 2026-10-20 phasing search, moved here to serve both plans) The cheapest prograde burn
        /// at <paramref name="burnUT"/> on <paramref name="o1"/> after which the craft is back at the burn's place after one to eight
        /// orbits just as the target gets there; null when every such orbit dips under <paramref name="floor"/>. Score not set.</summary>
        static Phasing PhaseAt(Orbit o1, Orbit o2, double burnUT, double floor)
        {
            double mu = o1.referenceBody.gravParameter;
            Vector3d normal = o1.GetOrbitNormal().normalized;
            double n2 = 2.0 * Math.PI / o2.period;
            Vector3d p1 = o1.getRelativePositionAtUT(burnUT), vel1 = o1.getOrbitalVelocityAtUT(burnUT);
            Vector3d p2 = o2.getRelativePositionAtUT(burnUT);
            p2 -= normal * Vector3d.Dot(p2, normal);
            // (how far the target is ahead along the vessel's way at the burn, in the vessel's plane)
            double theta = Vector3d.Angle(p1, p2) * Math.PI / 180.0;
            if (Vector3d.Dot(p2, vel1) < 0) theta = 2.0 * Math.PI - theta;
            double r0 = p1.magnitude, speed = vel1.magnitude;
            Phasing best = null;
            double bestScore = double.MaxValue;
            for (int k = 1; k <= 8; k++)
                foreach (int m in new[] { k, k + 1 })
                {
                    // (back at the burn's place after k orbits of period T, as the target has gone round m times less its lead)
                    double tMeet = (2.0 * Math.PI * m - theta) / n2;
                    if (tMeet <= 0) continue;
                    double T = tMeet / k, a = Math.Pow(mu * (T / (2.0 * Math.PI)) * (T / (2.0 * Math.PI)), 1.0 / 3.0);
                    double other = 2.0 * a - r0;
                    if (Math.Min(r0, other) < floor || other <= 0) continue;
                    double dv = Math.Sqrt(mu * (2.0 / r0 - 1.0 / a)) - speed;
                    // (the cheapest; a little for every orbit waited, so that a near-tie goes the quicker way)
                    double score = Math.Abs(dv) + 0.3 * k;
                    if (score < bestScore) { bestScore = score; best = new Phasing { UT = burnUT, Dv = dv, Period = T, K = k, MeetUT = burnUT + tMeet }; }
                }
            return best;
        }

        static double Mod(double a, double m) { double r = a % m; return r < 0 ? r + m : r; }

        /// <summary>A duration in the game's own days (six hours on Kerbin), e.g. "230 d 1 h".</summary>
        static string Span(double seconds)
        {
            double day = KSPUtil.dateTimeFormatter != null ? KSPUtil.dateTimeFormatter.Day : 21600.0;
            if (seconds < 3600) return Math.Round(seconds / 60.0) + " min";
            if (seconds < day) return Math.Round(seconds / 3600.0, 1) + " h";
            double days = Math.Floor(seconds / day);
            return days + " d " + Math.Round((seconds - days * day) / 3600.0) + " h";
        }

        // ---------------------------------------------------------------- to another planet (or sibling moon)

        /// <summary>
        /// Leave the body being orbited for a sibling body (Kerbin to Duna, or Mun to Minmus). Waits for the
        /// Hohmann phase angle, then searches the ejection time and burn size for an encounter.
        /// </summary>
        static IEnumerator Interplanetary(Call c, Vessel v, CelestialBody target)
        {
            PatchedConicSolver solver = Solver(v);
            Orbit park = v.orbit;
            CelestialBody home = park.referenceBody;
            CelestialBody sun = home.referenceBody;
            if (park.eccentricity >= 1.0) throw new ApiException("Get into a closed parking orbit around " + Places.Name(home) + " first.");

            double now = Planetarium.GetUniversalTime();
            double mu = sun.gravParameter;
            Orbit oh = home.orbit, ot = target.orbit;
            double r1 = oh.semiMajorAxis, r2 = ot.semiMajorAxis;
            double transferTime = Math.PI * Math.Sqrt(Math.Pow((r1 + r2) / 2.0, 3) / mu);
            double n1 = 2.0 * Math.PI / oh.period, n2 = 2.0 * Math.PI / ot.period;

            Vector3d normal = oh.GetOrbitNormal().normalized;
            Vector3d p1 = oh.getRelativePositionAtUT(now), vel1 = oh.getOrbitalVelocityAtUT(now);
            Vector3d p2 = ot.getRelativePositionAtUT(now);
            p2 -= normal * Vector3d.Dot(p2, normal);
            double lead = Vector3d.Angle(p1, p2) * Math.PI / 180.0;
            if (Vector3d.Dot(p2, vel1) < 0) lead = 2.0 * Math.PI - lead;
            double required = Math.PI - n2 * transferTime;
            double wait = n1 > n2 ? Mod(lead - required, 2.0 * Math.PI) / (n1 - n2) : Mod(required - lead, 2.0 * Math.PI) / (n2 - n1);
            // FORK: R4-272 (r4) -- the first window at or after ut / in_seconds / min_lead_s (were ignored)
            double leadS = EarliestLead(c, now, 600.0, out bool askedTime);
            wait = StepTo(wait, leadS, 2.0 * Math.PI / Math.Abs(n1 - n2));

            // Speed needed relative to the home body once clear of it, and the burn that produces it.
            double excess = Math.Abs(OrbitMath.SpeedAt(sun, r1, (r1 + r2) / 2.0) - OrbitMath.CircularSpeed(sun, r1));
            double rPark = park.semiMajorAxis;
            double dvGuess = Math.Sqrt(excess * excess + 2.0 * home.gravParameter / rPark) - OrbitMath.CircularSpeed(home, rPark);

            double defaultPe = target.atmosphere ? target.atmosphereDepth + 30000 : Math.Max(20000, target.Radius * 0.15);
            double desired = target.Radius + (c.Args.Has("periapsis_km") ? c.Args.Num("periapsis_km") * 1000.0 : defaultPe);

            ClearNodes(solver);
            double ut0 = now + wait;
            ManeuverNode node = solver.AddManeuverNode(ut0);
            Func<double[], double> cost = x =>
            {
                node.UT = x[0];
                node.DeltaV = new Vector3d(0, x.Length > 2 ? x[2] : 0, x[1]);
                solver.UpdateFlightPlan();
                Orbit arrival = PatchAround(node, target);
                if (arrival != null) return (ReachesPeriapsis(arrival) ? 0 : NotReached) + Math.Abs(arrival.PeR - desired);   // FORK: R4-165 (r4)
                Orbit cruise = PatchAround(node, sun);
                if (cruise == null) return 1e16;
                double miss = OrbitMath.ClosestApproach(cruise, ot, cruise.StartUT, transferTime * 1.4, out double _);
                return 1e10 + miss;
            };

            // Where around the parking orbit the burn happens sets the departure direction: scan one full orbit.
            double bestUT = ut0, bestCost = double.MaxValue;
            const int slots = 48;
            for (int n = 0; n < slots; n++)
            {
                double ut = ut0 + park.period * n / slots;
                double value = cost(new[] { ut, dvGuess });
                if (value < bestCost) { bestCost = value; bestUT = ut; }
                if ((n & 3) == 0) yield return null;
            }
            // A metre per second at departure moves the arrival by thousands of kilometres, so search finely.
            // The third variable (a normal component) steers out of the orbital plane to meet a tilted target orbit.
            double[] x = { bestUT, dvGuess, 0.0 };
            yield return Search(x, new[] { park.period / 300.0, 6.0, 4.0 }, new[] { 0.002, 0.0002, 0.0002 }, askedTime ? NotBefore(cost, now + leadS) : cost, 3000);

            host.Note("planned transfer to " + Places.Name(target) + ": " + Math.Round(node.DeltaV.magnitude, 1) + " m/s in " + Span(node.UT - now));
            var o = new JObj().Add("nodes", NavApi.Nodes(v));
            o.Add("departure_in", Span(node.UT - now));
            // FORK: R4-165 (r4) -- the path check; upstream and r4 before: no encounter was a warning ("execute this burn, then correct"), and the node stayed
            List<string> problems = CheckArrival(node, target, desired, null, out Orbit result);
            if (result != null)
                o.Add("arrival", new JObj().Add("body", Places.Name(target)).Add("periapsis_m", Math.Round(result.PeA)).Add("wanted_periapsis_m", Math.Round(desired - target.Radius)).Add("reaches_its_soi_in", Span(result.StartUT - now)));
            string hint = "Wait for the next window and plan again, or keep this burn (keep=true) and plan correct on the way.";
            if (result == null)
            {
                Orbit cruise = PatchAround(node, sun);
                double miss = cruise != null ? OrbitMath.ClosestApproach(cruise, ot, cruise.StartUT, transferTime * 1.4, out double _) : double.NaN;
                if (!double.IsNaN(miss)) hint = "The closest pass is about " + Math.Round(miss / 1e6) + " thousand km. " + hint;
            }
            if (problems.Count == 0) o.Add("next_step", "warp to=node, execute_node, warp to=soi (several times), fine-tune with a small correction burn if needed, then circularize at periapsis.");
            Verdict(c, solver, node, o, problems, now, hint);
            c.Result = o;
        }

        /// <summary>
        /// FORK: R4-367 (r4) -- from a parking orbit to a craft or asteroid that orbits the parent of the body orbited (an asteroid round
        /// the Sun from a Kerbin orbit): the window and the ejection burn as for a planet, aimed at the target's closest pass (it has
        /// no sphere of influence to enter). The reply says the pass (distance, when, relative speed); the rest is correct on the way,
        /// then match_velocity at the pass and approach.
        /// </summary>
        static IEnumerator InterplanetaryToCraft(Call c, Vessel v, Vessel target)
        {
            PatchedConicSolver solver = Solver(v);
            Orbit park = v.orbit;
            CelestialBody home = park.referenceBody;
            CelestialBody sun = home.referenceBody;
            string name = target.GetDisplayName();
            if (park.eccentricity >= 1.0) throw new ApiException("Get into a closed parking orbit around " + Places.Name(home) + " first.");
            Orbit oh = home.orbit, ot = target.GetOrbit();
            if (ot.eccentricity >= 1.0) throw new ApiException(name + " is on an open path out of " + Places.Name(sun) + "'s reach: no transfer to it.");

            double now = Planetarium.GetUniversalTime();
            double mu = sun.gravParameter;
            double r1 = oh.semiMajorAxis, r2 = ot.semiMajorAxis;
            double transferTime = Math.PI * Math.Sqrt(Math.Pow((r1 + r2) / 2.0, 3) / mu);
            double n1 = 2.0 * Math.PI / oh.period, n2 = 2.0 * Math.PI / ot.period;
            double synodic = Math.Abs(n1 - n2) > 1e-15 ? 2.0 * Math.PI / Math.Abs(n1 - n2) : double.PositiveInfinity;

            Vector3d normal = oh.GetOrbitNormal().normalized;
            Vector3d p1 = oh.getRelativePositionAtUT(now), vel1 = oh.getOrbitalVelocityAtUT(now);
            Vector3d p2 = ot.getRelativePositionAtUT(now);
            p2 -= normal * Vector3d.Dot(p2, normal);
            double lead = Vector3d.Angle(p1, p2) * Math.PI / 180.0;
            if (Vector3d.Dot(p2, vel1) < 0) lead = 2.0 * Math.PI - lead;
            double required = Math.PI - n2 * transferTime;
            double wait = double.IsInfinity(synodic) ? 0 : n1 > n2 ? Mod(lead - required, 2.0 * Math.PI) / (n1 - n2) : Mod(required - lead, 2.0 * Math.PI) / (n2 - n1);
            double leadS = EarliestLead(c, now, 600.0, out bool askedTime);
            if (!double.IsInfinity(synodic)) wait = StepTo(wait, leadS, synodic);
            else wait = Math.Max(wait, leadS);

            double excess = Math.Abs(OrbitMath.SpeedAt(sun, r1, (r1 + r2) / 2.0) - OrbitMath.CircularSpeed(sun, r1));
            double rPark = park.semiMajorAxis;
            double dvGuess = Math.Sqrt(excess * excess + 2.0 * home.gravParameter / rPark) - OrbitMath.CircularSpeed(home, rPark);
            double span = transferTime * 1.4;

            ClearNodes(solver);
            double ut0 = now + wait;
            ManeuverNode node = solver.AddManeuverNode(ut0);
            Func<double[], double> cost = x =>
            {
                node.UT = x[0];
                node.DeltaV = new Vector3d(0, x.Length > 2 ? x[2] : 0, x[1]);
                solver.UpdateFlightPlan();
                Orbit cruise = PatchAround(node, sun);
                if (cruise == null) return 1e16;
                return OrbitMath.ClosestApproach(cruise, ot, cruise.StartUT, span, out double _);
            };
            double bestUT = ut0, bestCost = double.MaxValue;
            const int slots = 48;
            for (int n = 0; n < slots; n++)
            {
                double ut = ut0 + park.period * n / slots;
                double value = cost(new[] { ut, dvGuess });
                if (value < bestCost) { bestCost = value; bestUT = ut; }
                if ((n & 3) == 0) yield return null;
            }
            double[] x0 = { bestUT, dvGuess, 0.0 };
            yield return Search(x0, new[] { park.period / 300.0, 6.0, 4.0 }, new[] { 0.002, 0.0002, 0.0002 }, askedTime ? NotBefore(cost, now + leadS) : cost, 3000);
            cost(x0);

            host.Note("planned transfer to " + name + ": " + Math.Round(node.DeltaV.magnitude, 1) + " m/s in " + Span(node.UT - now));
            var o = new JObj().Add("nodes", NavApi.Nodes(v));
            o.Add("departure_in", Span(node.UT - now));
            if (!double.IsInfinity(synodic)) o.Add("windows_every", Span(synodic));
            var problems = new List<string>();
            Orbit leg = PatchAround(node, sun);
            if (leg == null) problems.Add("the burn does not take the craft out of " + Places.Name(home) + "'s reach");
            else
            {
                double miss = OrbitMath.ClosestApproach(leg, ot, leg.StartUT, span, out double atUT);
                Vector3d rel = leg.getOrbitalVelocityAtUT(atUT) - ot.getOrbitalVelocityAtUT(atUT);
                o.Add("closest_approach", new JObj().Add("distance_m", Math.Round(miss)).Add("in", Span(atUT - now)).Add("ut", Math.Round(atUT))
                    .Add("relative_speed_ms", Math.Round(rel.magnitude, 1)));
                // (a pass further than a hundredth of the target's distance from the Sun is no window: a correction cannot make it up cheaply)
                if (miss > 0.01 * r2) problems.Add("the closest pass is " + Math.Round(miss / 1e6) + " thousand km from " + name);
            }
            o.Add("next_step", "execute_node, warp out of " + Places.Name(home) + "'s reach (warp to=soi), then plan correct with " + name
                + " still the target (it shrinks the pass to a few km), warp near the pass, match_velocity (it burns at the closest approach), then approach.");
            Verdict(c, solver, node, o, problems, now, "Plan again for a later window (ut or in_seconds), or keep this burn (keep=true) and plan correct on the way.");
            c.Result = o;
        }

        /// <summary>
        /// FORK: R4-367 (r4) -- a correction toward a target craft round the same body (an asteroid, on the way out to it): the least
        /// burn that brings the closest pass within the coming orbit nearest, at in_seconds / ut or two minutes from now.
        /// </summary>
        static IEnumerator CorrectToCraft(Call c, Vessel v, Vessel target)
        {
            PatchedConicSolver solver = Solver(v);
            string name = target.GetDisplayName();
            Orbit o1 = v.orbit, o2 = target.GetOrbit();
            double now = Planetarium.GetUniversalTime();
            double leadS = EarliestLead(c, now, 120.0, out bool _);
            double burnUT = now + leadS;
            double span = o1.eccentricity < 1.0 ? o1.period : 6 * 3600.0;
            double before = OrbitMath.ClosestApproach(o1, o2, burnUT, span, out double beforeUT);
            ClearNodes(solver);
            ManeuverNode node = solver.AddManeuverNode(burnUT);
            // x: prograde, normal, radial (m/s); a metre per second counts as 10 m of the miss, so the least burn wins among near misses
            Func<double[], double> miss = x =>
            {
                node.DeltaV = new Vector3d(x[2], x[1], x[0]);
                solver.UpdateFlightPlan();
                Orbit after = node.nextPatch;
                if (after == null) return 1e16;
                double sp = after.eccentricity < 1.0 ? Math.Min(after.period, span * 1.5) : span;
                return OrbitMath.ClosestApproach(after, o2, burnUT, sp, out double _);
            };
            Func<double[], double> cost = x => miss(x) + 10.0 * Math.Sqrt(x[0] * x[0] + x[1] * x[1] + x[2] * x[2]);
            double[] x0 = { 0.0, 0.0, 0.0 };
            yield return Search(x0, new[] { 2.0, 2.0, 2.0 }, new[] { 0.0005, 0.0005, 0.0005 }, cost, 4000);
            double after0 = miss(x0);
            Orbit post = node.nextPatch;
            double sp0 = post != null && post.eccentricity < 1.0 ? Math.Min(post.period, span * 1.5) : span;
            double atUT = beforeUT;
            if (post != null) OrbitMath.ClosestApproach(post, o2, burnUT, sp0, out atUT);
            var o = new JObj().Add("nodes", NavApi.Nodes(v)).Add("target", name).Add("burn_in", Span(burnUT - now))
                .Add("dv_m_s", Math.Round(node.DeltaV.magnitude, 2))
                .Add("closest_approach_before_m", Math.Round(before)).Add("closest_approach_m", Math.Round(after0)).Add("closest_approach_in", Span(atUT - now))
                .Add("closest_approach_ut", Math.Round(atUT));
            if (post != null)
                o.Add("relative_speed_ms", Math.Round((post.getOrbitalVelocityAtUT(atUT) - o2.getOrbitalVelocityAtUT(atUT)).magnitude, 1));
            var problems = new List<string>();
            if (after0 >= before - 1) problems.Add("no burn brings the pass nearer than " + Math.Round(before / 1000.0, 1) + " km");
            o.Add("next_step", "execute_node, warp to a few minutes before the closest approach, then match_velocity (it burns at the pass) and approach; plan correct again on the way if the pass has grown.");
            host.Note("planned a correction toward " + name + ": " + Math.Round(node.DeltaV.magnitude, 2) + " m/s, pass " + Math.Round(after0 / 1000.0, 1) + " km");
            Verdict(c, solver, node, o, problems, now, "Plan it later (in_seconds) or from nearer.");
            c.Result = o;
        }

        // ---------------------------------------------------------------- mid-course correction

        /// <summary>
        /// A small burn part-way through a transfer that puts the arrival periapsis where it was meant to be.
        /// Burns never come out exact, and over an interplanetary distance a centimetre per second matters.
        /// </summary>
        static IEnumerator Correct(Call c, Vessel v)
        {
            PatchedConicSolver solver = Solver(v);
            CelestialBody body;
            string bodyName = c.Args.Str("body");
            // FORK: R4-367 (r4) -- a target craft (an asteroid) round the same body: the burn that brings its closest pass nearest
            if (string.IsNullOrEmpty(bodyName) && v.targetObject is Vessel tv && tv.GetOrbit() != null && tv.GetOrbit().referenceBody == v.orbit.referenceBody)
            {
                yield return CorrectToCraft(c, v, tv);
                yield break;
            }
            if (!string.IsNullOrEmpty(bodyName))
            {
                body = Places.Body(bodyName);
                if (body == null) throw new ApiException("No body named '" + bodyName + "'.");
            }
            else
            {
                body = v.targetObject as CelestialBody;
                // Once inside the sphere of influence of the body being approached, the game drops it as the target.
                if (body == null && v.orbit.eccentricity >= 1.0 && v.mainBody != Planetarium.fetch.Sun) body = v.mainBody;
                if (body == null) throw new ApiException("Say which body to arrive at: set it as the target, or pass body (e.g. \"Kerbin\" on the way home).");
            }
            // FORK: R4-227 (r4) -- the arrival's inclination asked for too (a polar arrival took a crew about 12 hand edits of the node)
            double wantInc = double.NaN, incTol = DefaultIncTol;
            if (c.Args.Has("inclination_deg"))
            {
                wantInc = c.Args.Num("inclination_deg");
                if (!(wantInc >= 0 && wantInc <= 180))
                    throw new ApiException("inclination_deg is the arrival's inclination at " + Places.Name(body) + ", 0 to 180 degrees: 0 round its equator the way it turns, 90 over its poles, above 90 against its turn.");
                incTol = c.Args.Num("inclination_within_deg", DefaultIncTol);
                if (!(incTol >= 0.1 && incTol <= 45)) throw new ApiException("inclination_within_deg must be 0.1 to 45 degrees (default " + DefaultIncTol + ").");
                if (SurfaceApi.HasSpot(c.Args) && body.atmosphere)
                    throw new ApiException("inclination_deg does not go with a landing spot (lat and lon, place, target): the spot sets the path. Give one or the other.");
            }
            // FORK: R4-286 (r4) -- the plane chosen: a LAN (with an inclination), or on a world without air a spot under the track
            var goal = new PlaneGoal { Inc = wantInc, IncTol = incTol, Now = Planetarium.GetUniversalTime() };
            bool airlessSpot = SurfaceApi.HasSpot(c.Args) && !body.atmosphere;
            if (c.Args.Has("lan_deg"))
            {
                if (double.IsNaN(wantInc) || wantInc < 1 || wantInc > 179)
                    throw new ApiException("lan_deg goes with inclination_deg (1 to 179 degrees): the LAN picks one of the two planes with that inclination.");
                if (airlessSpot) throw new ApiException("lan_deg and a landing spot (lat and lon, place, target) both set the plane: give one or the other.");
                goal.Lan = ((c.Args.Num("lan_deg") % 360.0) + 360.0) % 360.0;
                goal.LanTol = c.Args.Num("lan_within_deg", DefaultLanTol);
                if (!(goal.LanTol >= 0.5 && goal.LanTol <= 90)) throw new ApiException("lan_within_deg must be 0.5 to 90 degrees (default " + DefaultLanTol + ").");
            }
            if (airlessSpot)
            {
                SurfaceApi.Spot spot = SurfaceApi.Resolve(c.Args, v, body);
                if (!double.IsNaN(wantInc) && Math.Abs(spot.Lat) > Math.Min(wantInc, 180.0 - wantInc) + 0.5)
                    throw new ApiException("An orbit inclined " + Math.Round(wantInc, 1) + " deg never passes over latitude " + Math.Round(spot.Lat, 1) + ": give an inclination of at least " + Math.Ceiling(Math.Abs(spot.Lat)) + ", or leave inclination_deg out and the spot sets the plane.");
                goal.HasSpot = true;
                goal.SpotLat = spot.Lat;
                goal.SpotLon = spot.Lon;
                goal.SpotLabel = spot.Label;
            }
            // FORK: R4-188 (r4) -- a spot on a world with air: the correction aims the landing there
            if (SurfaceApi.HasSpot(c.Args) && body.atmosphere) { yield return CorrectAim(c, v, solver, body); yield break; }
            // FORK: R4-187 (r4) test note (T3) -- at a moon the same default as transfer's (15 km at Minmus): a correction after a transfer
            // aimed again at 20 km, the planets' default
            double defaultPe = IsMoon(body) ? MoonDefaultPe(body) : body.atmosphere ? body.atmosphereDepth + 30000 : Math.Max(20000, body.Radius * 0.15);
            double desired = body.Radius + (c.Args.Has("periapsis_km") ? c.Args.Num("periapsis_km") * 1000.0 : defaultPe);

            double now = Planetarium.GetUniversalTime();
            Orbit orbit = v.orbit;
            double ut;
            var times = new List<double>();   // FORK: R4-187 (r4) -- the times tried after the first
            if (c.Args.Has("in_seconds")) ut = now + Math.Max(30, c.Args.Num("in_seconds"));
            else if (c.Args.Has("ut")) ut = c.Args.Num("ut");
            // By default burn soon, but after leaving the sphere of influence the vessel is still climbing out of.
            // FORK: R4-194 (r4) -- only when the body arrived at lies outside that sphere (home from a moon): a transfer to Minmus over-burnt
            // by 10 m/s missed it and became an escape from Kerbin, and the correction was searched after leaving Kerbin, where no burn
            // reaches Minmus ('the path does not reach Minmus's sphere of influence'; in_seconds=44000 found 41.9 m/s)
            else if (orbit.referenceBody != body && orbit.patchEndTransition == Orbit.PatchTransitionType.ESCAPE && !Within(body, orbit.referenceBody)) ut = orbit.EndUT + 900;
            else
            {
                ut = now + 600;
                // FORK: R4-187 (r4) -- on the way out to a moon, also the cheap point of the coast and halfway to it; the cheapest burn that
                // passes the path check is kept (upstream and r4 before: 600 s from now only, where a Minmus plane fix cost 58-64 m/s
                // against 12-14 m/s some 40,000-60,000 s later, and the crews set in_seconds by hand)
                if (orbit.referenceBody == body.referenceBody && orbit.referenceBody != body)
                {
                    double cheap = CheapCorrectionUT(orbit, now);
                    double end = orbit.patchEndTransition == Orbit.PatchTransitionType.FINAL ? double.MaxValue : orbit.EndUT;
                    if (!double.IsNaN(cheap) && cheap > ut + 600 && cheap < end - 1800 && cheap - now < orbit.timeToAp) { times.Add(cheap); times.Add(0.5 * (ut + cheap)); }
                    // FORK: R4-194 (r4) -- no cheap point before the path leaves (an open path, or one whose cheap point lies beyond the sphere,
                    // as after the over-burn): a third and two thirds of the way to the closest approach, as transfer's second node does
                    else if (body.orbit != null)
                    {
                        double span = Math.Min(end, now + (orbit.eccentricity < 1.0 ? orbit.period : 2.0 * body.orbit.period)) - now;
                        OrbitMath.ClosestApproach(orbit, body.orbit, now, span, out double tClose);
                        double reach = tClose - now;
                        if (reach > 3600) { times.Add(now + reach / 3.0); times.Add(now + reach * 2.0 / 3.0); }
                    }
                }
            }
            times.Insert(0, ut);

            ClearNodes(solver);
            ManeuverNode node = solver.AddManeuverNode(ut);
            var tries = new List<CorrectionTry>();
            yield return TryCorrections(solver, node, body, desired, times, tries, times.Count > 1 ? 1500 : 2500, goal);

            host.Note("planned course correction: " + Math.Round(node.DeltaV.magnitude, 2) + " m/s");
            var o = new JObj().Add("nodes", NavApi.Nodes(v));
            if (tries.Count > 1) o.Add("tried", TriesList(tries, now)).Add("when", WhenText(tries, node.UT));   // FORK: R4-187 (r4)
            // FORK: R4-165 (r4) -- the path check; upstream and r4 before: no arrival was a warning, and the node stayed
            List<string> problems = CheckArrival(node, body, desired, null, out Orbit result);
            AddPass(o, problems, node, body, now);   // FORK: R4-224 (r4)
            // FORK: R4-227 (r4) -- the inclination asked for
            if (result != null && !double.IsNaN(wantInc) && IncMiss(result, wantInc) > incTol)
                problems.Add("the inclination at " + Places.Name(body) + " is " + Math.Round(result.inclination, 1) + " deg, wanted " + Math.Round(wantInc, 1) + " (within " + Math.Round(incTol, 1) + ")");
            // FORK: R4-286 (r4) -- the LAN asked for, and the spot under the track
            double spotMiss = double.NaN, passUT = double.NaN;
            if (result != null && goal.HasSpot) spotMiss = SpotMiss(result, body, goal, out passUT);
            List<PlaneOption> planes = null;
            foreach (CorrectionTry t in tries) if (Math.Abs(t.UT - node.UT) < 1.0 && t.Planes != null && t.Planes.Count > 0) planes = t.Planes;
            if (result != null && !double.IsNaN(goal.Lan) && Math.Abs(LanMiss(result, goal.Lan)) > goal.LanTol)
                problems.Add("the LAN at " + Places.Name(body) + " is " + Math.Round(result.LAN, 1) + " deg, wanted " + Math.Round(goal.Lan, 1) + " (within " + Math.Round(goal.LanTol, 1) + ")"
                    + (planes != null && planes.Count > 1 ? ": on this way in the planes with this inclination have LAN " + PlanesText(planes) + "; a LAN between or beyond them needs another way in (an earlier correction)" : ""));
            if (goal.HasSpot && !double.IsNaN(spotMiss) && Math.Abs(spotMiss) > goal.SpotTol)
                problems.Add("the track passes " + Math.Round(Math.Abs(spotMiss) * Math.PI / 180.0 * body.Radius / 1000.0, 1) + " km from " + goal.SpotLabel + " (wanted within " + Math.Round(goal.SpotTol * Math.PI / 180.0 * body.Radius / 1000.0, 1) + " km)"
                    + (!double.IsNaN(wantInc) ? ": with inclination_deg left out the spot sets the plane itself" : ""));
            if (result != null)
            {
                var arr = new JObj().Add("body", Places.Name(body)).Add("periapsis_m", Math.Round(result.PeA)).Add("wanted_periapsis_m", Math.Round(desired - body.Radius)).Add("inclination_deg", Math.Round(result.inclination, 1))
                    .AddIf(!double.IsNaN(wantInc), "wanted_inclination_deg", Math.Round(wantInc, 1));
                if (goal.Any) arr.Add("lan_deg", Math.Round(result.LAN, 1)).AddIf(!double.IsNaN(goal.Lan), "wanted_lan_deg", Math.Round(goal.Lan, 1));
                if (goal.HasSpot && !double.IsNaN(spotMiss))
                    arr.Add("spot", new JObj().Add("where", goal.SpotLabel).Add("lat", Math.Round(goal.SpotLat, 4)).Add("lon", Math.Round(goal.SpotLon, 4))
                        .Add("off_track_km", Math.Round(Math.Abs(spotMiss) * Math.PI / 180.0 * body.Radius / 1000.0, 1))
                        .Add("passes_in_s", Math.Round(passUT - now)).Add("note", "where a low orbit from the periapsis passes the spot on its first turn, the ground's turning counted"));
                o.Add("arrival", arr);
            }
            if (planes != null && planes.Count > 0)
            {
                var list = new List<object>();
                // FORK: R4-297 (r4) -- with a spot, each plane's next passes over it and the sun there then; against an active contract's
                // orbit round this world (no lan_deg given), how far each plane's LAN is from the contract's
                List<KeyValuePair<string, Orbit>> wanted = double.IsNaN(goal.Lan) && !double.IsNaN(wantInc) ? ContractOrbitsLike(body, wantInc) : null;
                foreach (PlaneOption pl in planes)
                {
                    var row = new JObj().Add("lan_deg", Math.Round(pl.Lan, 1)).Add("inclination_deg", Math.Round(pl.Inc, 1)).Add("dv_m_s", Math.Round(pl.Dv.magnitude, 1))
                        .Add("chosen", result != null && Math.Abs(((pl.Lan - result.LAN) % 360.0 + 540.0) % 360.0 - 180.0) < 2.0);
                    if (goal.HasSpot && pl.SpotPasses != null)
                    {
                        var passes = new List<object>();
                        foreach (double[] ps in pl.SpotPasses)
                            passes.Add(new JObj().Add("in_s", Math.Round(ps[0] - now)).Add("sun_deg", double.IsNaN(ps[1]) ? null : (object)Math.Round(ps[1], 1)).Add("lit", ps[1] > 0.0));
                        row.Add("spot_passes", passes);
                    }
                    if (wanted != null && wanted.Count > 0) row.Add("contract_lan_off_deg", Math.Round(Math.Abs(LanMiss(wanted[0].Value, pl.Lan)), 1));
                    list.Add(row);
                }
                o.Add("planes", list);
                if (goal.HasSpot) o.Add("spot_passes_note", "spot_passes: the next times " + goal.SpotLabel + " passes under each plane from the arrival on (the world turning under the orbit), with the sun's height there then: the chances to come down on it, and whether they are lit");
                if (wanted != null && wanted.Count > 0) AddContractCheck(o, wanted, planes, result, wantInc);
                if (double.IsNaN(wantInc))   // FORK: R4-286 (r4) -- a spot alone: the plane through it, passed either way round
                    o.Add("planes_note", planes.Count == 1 ? "only one way over the spot was found on this way in"
                        : "the plane through the spot can be flown either way round (inclination below 90 with the ground's turning, above 90 against it): the least burn is chosen; inclination_deg with the spot picks the other");
                else if (planes.Count == 1) o.Add("planes_note", "only one plane with this inclination was found on this way in");
            }
            AddLanding(o, v, result, now, c.Args);   // FORK: R4-188 (r4); R4-190 (r4) -- stage= taken
            Verdict(c, solver, node, o, problems, now, "The miss may be too large for a small correction: try an earlier burn (in_seconds), or a larger change by hand (ksp_node) while watching target_approach.");
            c.Result = o;
        }

        // ---------------------------------------------------------------- FORK: R4-188 (r4) -- where it comes down, and aiming it

        /// <summary>
        /// FORK: R4-188 (r4) -- 'landing' in a reply whose path comes down into air: where, when, ground or water, for the craft as it will be
        /// at entry. Nothing when the patch stays out of the air.
        /// </summary>
        static void AddLanding(JObj o, Vessel v, Orbit home, double now, Args args)
        {
            if (home == null || !home.referenceBody.atmosphere || home.PeA >= home.referenceBody.atmosphereDepth) return;
            try
            {
                // FORK: R4-190 (r4) -- the stages before the parachutes left out whenever there are parachutes, or as stage= says (it was not passed on)
                EntryModel model = NavApi.CapsuleModel(v, NavApi.PredictionDrops(v, args));
                EntryPredictor.Landing l = EntryPredictor.Predict(home, Math.Max(now, home.StartUT), model);
                o.Add("landing", l != null ? NavApi.LandingJson(l, model, now) : new JObj().Add("note", "no landing worked out: " + EntryPredictor.Why + " (" + model.Parts + " parts at entry, " + Math.Round(model.Mass, 3) + " t)"));
                // FORK: R4-189 (r4) -- whether the charge holds the attitude to the parachutes
                string charge = l != null ? Power.EntryChargeText(v, NavApi.CapsuleParts(v, model.Dropped), l.EntryUT, l.ChutesUT, now) : null;
                if (charge != null) o.Add("charge_warning", charge);
            }
            catch (Exception e) { o.Add("landing", new JObj().Add("note", "no landing worked out: " + e.Message)); }
        }

        /// <summary>
        /// FORK: R4-188 (r4) -- correct with a spot (lat and lon, place, or a landed craft) on a world with air: the small burn that brings
        /// the predicted landing to the spot while the periapsis stays in the entry corridor (periapsis_min_km to periapsis_max_km, by
        /// default 35 to 65 % of the air's depth: 24.5 to 45.5 km at Kerbin, the crews' 25-45). Searched as correct's own (radial, normal,
        /// prograde from zero); its cost: first the periapsis into the corridor, then the miss on the ground plus 50 m for every m/s.
        /// The landing is flown on paper for each try (the craft as it will be at entry, the air's warmth along the way), so the
        /// search is slower than correct's: 2 tries a frame, 1,200 at most.
        /// </summary>
        /// <summary>FORK: R4-236 (r4) -- how far from periapsis_km an aimed correction's periapsis may come out (the corridor round it).</summary>
        const double PeAround = 2000.0;

        static IEnumerator CorrectAim(Call c, Vessel v, PatchedConicSolver solver, CelestialBody body)
        {
            SurfaceApi.Spot spot = SurfaceApi.Resolve(c.Args, v, body);
            double depth = body.atmosphereDepth;
            double peMin = c.Args.Has("periapsis_min_km") ? c.Args.Num("periapsis_min_km") * 1000.0 : 0.35 * depth;
            double peMax = c.Args.Has("periapsis_max_km") ? c.Args.Num("periapsis_max_km") * 1000.0 : 0.65 * depth;
            // FORK: R4-236 (r4) -- periapsis_km with a spot was passed over without a word (35 km asked, 30.3 km planned: inside the
            // default corridor): it now sets the corridor to that height within PeAround; with periapsis_min_km or _max_km it is refused
            bool peAsked = c.Args.Has("periapsis_km");
            if (peAsked)
            {
                if (c.Args.Has("periapsis_min_km") || c.Args.Has("periapsis_max_km"))
                    throw new ApiException("Give the entry's periapsis either as periapsis_km (kept within " + Math.Round(PeAround / 1000.0) + " km of it) or as the corridor periapsis_min_km .. periapsis_max_km, not both.");
                double pe = c.Args.Num("periapsis_km") * 1000.0;
                peMin = pe - PeAround;
                peMax = pe + PeAround;
            }
            if (peMin < 0 || peMin >= peMax || peMax > 0.9 * depth)
                throw new ApiException(peAsked
                    ? "periapsis_km with a landing spot must lie " + Math.Round(PeAround / 1000.0) + " to " + Math.Round((0.9 * depth - PeAround) / 1000.0) + " km up: inside the air (top " + Math.Round(depth / 1000.0) + " km), " + Math.Round(PeAround / 1000.0) + " km clear of the ground and of 90 % of its depth."
                    : "The entry corridor periapsis_min_km .. periapsis_max_km must be a span inside the air (top " + Math.Round(depth / 1000.0) + " km), below 90 % of its depth.");
            double within = Math.Max(1000.0, c.Args.Num("aim_within_km", 10) * 1000.0);
            double now = Planetarium.GetUniversalTime();
            Orbit orbit = v.orbit;
            double ut;
            if (c.Args.Has("in_seconds")) ut = now + Math.Max(30, c.Args.Num("in_seconds"));
            else if (c.Args.Has("ut")) ut = c.Args.Num("ut");
            else if (orbit.referenceBody != body && orbit.patchEndTransition == Orbit.PatchTransitionType.ESCAPE) ut = orbit.EndUT + 900;
            else ut = now + 600;

            EntryModel model = NavApi.CapsuleModel(v, NavApi.PredictionDrops(v, c.Args));   // FORK: R4-190 (r4)
            Vector3d spotDir = LandingPlanner.SurfaceDirection(body, spot.Lat, spot.Lon);
            double ground = Math.Max(0, body.TerrainAltitude(spot.Lat, spot.Lon, true));
            ClearNodes(solver);
            ManeuverNode node = solver.AddManeuverNode(ut);
            node.DeltaV = Vector3d.zero;
            solver.UpdateFlightPlan();
            Orbit before = PatchAround(node, body);
            if (before == null) { ClearNodes(solver); throw new ApiException("The path does not reach " + Places.Name(body) + "'s sphere of influence: plan return (or correct to reach it) first, then aim."); }
            Func<double[], double> cost = x =>
            {
                node.DeltaV = new Vector3d(x[0], x[1], x[2]);
                solver.UpdateFlightPlan();
                double dv = Math.Sqrt(x[0] * x[0] + x[1] * x[1] + x[2] * x[2]);
                Orbit arrival = PatchAround(node, body);
                if (arrival == null) return 1e12 + 1e6 * dv;
                double pe = arrival.PeA;
                double outside = pe < peMin ? peMin - pe : pe > peMax ? pe - peMax : 0;
                if (outside > 0) return 1e9 + outside + 50 * dv;
                if (!EntryPredictor.Land(arrival, Math.Max(node.UT, arrival.StartUT), model, ground, double.NaN, out Vector3d where, out double _, out double _)) return 5e8 + 50 * dv;
                return Vector3d.Angle(where, spotDir) * Math.PI / 180.0 * body.Radius + 50 * dv;
            };
            double[] x0 = { 0.0, 0.0, 0.0 };
            yield return Search(x0, new[] { 1.0, 1.0, 1.0 }, new[] { 0.0005, 0.0005, 0.0005 }, cost, 1200, 2);

            host.Note("planned a correction aimed at " + spot.Label + ": " + Math.Round(node.DeltaV.magnitude, 2) + " m/s");
            var o = new JObj().Add("nodes", NavApi.Nodes(v)).Add("aiming_at", spot.Label)
                .Add("corridor_km", new List<object> { Math.Round(peMin / 1000.0, 1), Math.Round(peMax / 1000.0, 1) });
            var problems = new List<string>();
            Orbit result = PatchAround(node, body);
            if (result == null) problems.Add("the path does not reach " + Places.Name(body) + "'s sphere of influence");
            else
            {
                o.Add("arrival", new JObj().Add("body", Places.Name(body)).Add("periapsis_m", Math.Round(result.PeA)).Add("inclination_deg", Math.Round(result.inclination, 1)));
                if (result.PeA < peMin - 500 || result.PeA > peMax + 500)
                    problems.Add("the periapsis, " + Math.Round(result.PeA / 1000.0, 1) + " km, is outside the entry corridor " + Math.Round(peMin / 1000.0, 1) + " to " + Math.Round(peMax / 1000.0, 1) + " km");
                EntryPredictor.Landing l = EntryPredictor.Predict(result, Math.Max(node.UT, result.StartUT), model);
                if (l == null) problems.Add("no landing worked out: " + EntryPredictor.Why);
                else
                {
                    double miss = Vector3d.Angle(l.Direction, spotDir) * Math.PI / 180.0 * body.Radius;
                    // FORK: R4-189 (r4) test note (C2) -- on paper; the landing itself comes within a kilometre or two from close in
                    o.Add("predicted_miss_m", Math.Round(miss)).Add("expected_within_m", 2000).Add("landing", NavApi.LandingJson(l, model, now));
                    if (miss > within) problems.Add("the landing is predicted " + Math.Round(miss / 1000.0, 1) + " km from " + spot.Label + " (aim_within_km " + Math.Round(within / 1000.0) + "): the closest this burn time and corridor reach");
                }
            }
            if (problems.Count == 0) o.Add("next_step", "warp to=node, execute_node; plan this again closer in (a few thousand s before the air) to trim it; then ksp_land (it separates, keeps the capsule tail-first and opens the parachutes).");
            Verdict(c, solver, node, o, problems, now, "An earlier burn (in_seconds) moves the landing further for the same m/s; a wider corridor (periapsis_min_km, periapsis_max_km) reaches further along the track.");
            c.Result = o;
        }

        // ---------------------------------------------------------------- FORK: R4-187 (r4) -- the correction's search, time and choice

        /// <summary>FORK: R4-187 (r4) -- a moon of a planet (not the sun, not a planet).</summary>
        static bool IsMoon(CelestialBody b) => b != null && b.referenceBody != null && b.referenceBody != b && b.referenceBody != Planetarium.fetch.Sun && b != Planetarium.fetch.Sun;

        /// <summary>FORK: R4-194 (r4) -- whether <paramref name="b"/> lies inside <paramref name="outer"/>'s sphere of influence (a moon of it, or a moon's moon).</summary>
        static bool Within(CelestialBody b, CelestialBody outer)
        {
            for (int guard = 0; b != null && b.referenceBody != null && b.referenceBody != b && guard < 8; guard++, b = b.referenceBody)
                if (b.referenceBody == outer) return true;
            return false;
        }

        /// <summary>FORK: R4-187 (r4) -- the periapsis wanted at a moon by default (transfer's, since r3): 20 km over its air, else 10 % of its radius, 15 km at least.</summary>
        static double MoonDefaultPe(CelestialBody b) => b.atmosphere ? b.atmosphereDepth + 20000 : Math.Max(15000, b.Radius * 0.1);

        /// <summary>
        /// FORK: R4-187 (r4) -- where on a coast out to a moon a correction costs least. A burn across the plane at true anomaly v moves
        /// the arrival (half an orbit from the periapsis) sideways for a cost in proportion to (1 + e cos v) / sin v, least where
        /// cos v = -e: the point where the distance equals the semi-major axis (eccentric anomaly 90 deg). Minmus from a low orbit:
        /// about 37,000 s after the burn. The next such point after <paramref name="after"/>; NaN on an open path.
        /// </summary>
        static double CheapCorrectionUT(Orbit cruise, double after)
        {
            if (cruise == null || cruise.eccentricity >= 1.0 || double.IsNaN(cruise.period) || cruise.period <= 0) return double.NaN;
            double n = 2.0 * Math.PI / cruise.period;
            double obtCheap = (0.5 * Math.PI - cruise.eccentricity) / n;
            return after + Mod(obtCheap - cruise.getObtAtUT(after), cruise.period);
        }

        /// <summary>FORK: R4-187 (r4) -- a correction tried at one time: its burn and whether the path then passes the check.</summary>
        sealed class CorrectionTry
        {
            public double UT;
            public Vector3d Dv;
            public bool Ok;
            public double Rank => (Ok ? 0 : 1e6) + Dv.magnitude;
            /// <summary>FORK: R4-286 (r4) -- the arrival planes with the inclination asked for that were found at this time.</summary>
            public List<PlaneOption> Planes;
            /// <summary>FORK: R4-296 (r4) -- why the try fails the path check (null when it passes): a 13.1 m/s try was dropped for a
            /// 63.2 m/s one with no reason given.</summary>
            public string Why;
        }

        /// <summary>FORK: R4-296 (r4) -- the first thing wrong with the path after <paramref name="node"/> to <paramref name="body"/>, or null.</summary>
        static string FirstProblem(ManeuverNode node, CelestialBody body, double desired, PlaneGoal goal)
        {
            List<string> problems = CheckArrival(node, body, desired, null, out Orbit arrival);
            if (problems.Count > 0) return problems[0];
            Pass pass = Closest(node, body);
            if (pass.Inside) return "the path passes through " + Places.Name(pass.Body) + "'s sphere of influence (" + Math.Round(pass.Distance / 1000.0) + " km from it, the sphere " + Math.Round(pass.Body.sphereOfInfluence / 1000.0) + " km)";
            if (goal != null && goal.Any && (arrival == null || !goal.Met(arrival, body))) return "the arrival's plane is not the one asked for";
            return null;
        }

        /// <summary>
        /// FORK: R4-187 (r4) -- the mid-course search on <paramref name="node"/> (radial, normal, prograde, from zero), shared by correct and
        /// by transfer's second node: the smallest burn among those that put the periapsis at <paramref name="body"/> where it is wanted.
        /// (Moved here from correct, unchanged but for 25 tries a frame.)
        /// </summary>
        static IEnumerator CorrectionSearch(PatchedConicSolver solver, ManeuverNode node, CelestialBody body, double desired, int maxEvals, Vector3d start = default(Vector3d))
        {
            node.DeltaV = start;   // FORK: R4-296 (r4) -- or from a seed (transfer's correction)
            solver.UpdateFlightPlan();
            Orbit targetOrbit = body.orbit;
            Func<double[], double> cost = x =>
            {
                node.DeltaV = new Vector3d(x[0], x[1], x[2]);
                solver.UpdateFlightPlan();
                Orbit arrival = PatchAround(node, body);
                // Prefer the smallest burn among those that hit the periapsis.
                // FORK: R4-165 (r4) -- one that leaves (or meets a moon) before the periapsis counts less
                if (arrival != null)
                {
                    double arrives = (ReachesPeriapsis(arrival) ? 0 : NotReached) + Math.Abs(arrival.PeR - desired) + 0.5 * (Math.Abs(x[0]) + Math.Abs(x[1]) + Math.Abs(x[2]));
                    // FORK: R4-224 (r4) -- another moon met first (the game's patches) or passed through (sampled), then a close pass, below every
                    // clear arrival (r4 before: an arrival after a Mun flyby counted as a clear one, and the try then failed the path check)
                    if (EnteredFirst(node, body) != null) return OtherFirst + arrives;
                    Pass pass = Closest(node, body);
                    return pass.Inside ? OtherFirst + arrives : pass.Near ? NearMiss + arrives : arrives;
                }
                Orbit cruise = node.nextPatch;
                if (cruise == null || targetOrbit == null || cruise.referenceBody != targetOrbit.referenceBody) return 1e16;
                double span = cruise.eccentricity < 1.0 ? cruise.period : 1e7;
                return 1e10 + OrbitMath.ClosestApproach(cruise, targetOrbit, node.UT, span, out double _);
            };
            double[] x0 = { start.x, start.y, start.z };
            yield return Search(x0, new[] { 2.0, 2.0, 2.0 }, new[] { 0.0005, 0.0005, 0.0005 }, cost, maxEvals, 25);
        }

        /// <summary>
        /// FORK: R4-187 (r4) -- the correction searched at each time in turn (each search starts from a zero burn, so a bad start at one
        /// time cannot carry over: a correction asked 20,000 s out once came back as a 462 m/s escape); the node is left with the one that
        /// passes the path check for the least delta-v, else the least delta-v.
        /// </summary>
        static IEnumerator TryCorrections(PatchedConicSolver solver, ManeuverNode node, CelestialBody body, double desired, List<double> times, List<CorrectionTry> tries, int maxEvals,
                                          PlaneGoal goal = null, Func<double, List<Vector3d>> seeds = null)
        {
            foreach (double t in times)
            {
                node.UT = t;
                yield return CorrectionSearch(solver, node, body, desired, maxEvals);
                // FORK: R4-296 (r4) -- from a zero burn the search sometimes ran off (276.8 m/s that missed Minmus, then 182.3 at the
                // second time, where about 35 does): searched again from each seed too (transfer: the burn across the plane that
                // moves the arrival onto the target, each way), the best kept
                List<Vector3d> from = seeds != null ? seeds(t) : null;
                if (from != null && from.Count > 0)
                {
                    Vector3d bestDv = node.DeltaV;
                    double bestScore = SeedScore(node, body, desired);
                    foreach (Vector3d s in from)
                    {
                        node.UT = t;
                        yield return CorrectionSearch(solver, node, body, desired, maxEvals, s);
                        double score = SeedScore(node, body, desired);
                        if (score < bestScore) { bestScore = score; bestDv = node.DeltaV; }
                    }
                    SetBurn(solver, node, bestDv);
                }
                // FORK: R4-227 (r4) -- an inclination asked for: from that burn, the periapsis and the inclination together
                // FORK: R4-286 (r4) -- and the plane: both planes with that inclination, a LAN, or the track over a spot
                var planes = new List<PlaneOption>();
                if (goal != null && goal.Any) yield return ChoosePlane(solver, node, body, desired, goal, maxEvals, planes);
                // FORK: R4-295 (r4) -- the periapsis alone: then the least burn that still gives it (the search above stops at the first
                // burn that does: 132 m/s at the Mun, where one with an inclination asked for, more constrained, found 44)
                else yield return LeastBurn(solver, node, body, desired, maxEvals / 2);
                // FORK: R4-224 (r4) -- and not through another moon's sphere the game's path does not show yet
                // FORK: R4-227, R4-286 (r4) -- and the plane asked for; FORK: R4-296 (r4) -- the reason kept
                string why = FirstProblem(node, body, desired, goal);
                tries.Add(new CorrectionTry { UT = node.UT, Dv = node.DeltaV, Ok = why == null, Planes = planes, Why = why });
            }
            // (the best of every try in the list, those of an earlier call too)
            CorrectionTry best = null;
            foreach (CorrectionTry tr in tries) if (best == null || tr.Rank < best.Rank) best = tr;
            if (best == null) yield break;
            node.UT = best.UT;
            node.DeltaV = best.Dv;
            solver.UpdateFlightPlan();
        }

        /// <summary>
        /// FORK: R4-295 (r4) -- from the burn on the node, which gives the periapsis, the least burn that still does (the walk of
        /// PlaneSearch with the periapsis its only miss: the burns that give it form a surface). Kept only when it is smaller by more
        /// than 0.1 m/s and passes the path check whenever the first burn did.
        /// </summary>
        static IEnumerator LeastBurn(PatchedConicSolver solver, ManeuverNode node, CelestialBody body, double desired, int maxEvals)
        {
            Vector3d before = node.DeltaV;
            if (before.magnitude < 0.5) yield break;
            bool okBefore = PathOk(node, body, desired);
            var run = new PlaneRun();
            yield return PlaneSearch(solver, node, body, desired, new PlaneGoal(), 0, before, maxEvals, run);
            if (!run.Converged || !(run.X.magnitude < before.magnitude - 0.1) || (okBefore && !PathOk(node, body, desired))) SetBurn(solver, node, before);
        }

        /// <summary>FORK: R4-295 (r4) -- the burn on the node passes the path check (the body's patch comes clear and reaches the periapsis wanted).</summary>
        static bool PathOk(ManeuverNode node, CelestialBody body, double desired) => CheckArrival(node, body, desired, null, out Orbit _).Count == 0 && !Closest(node, body).Inside;

        // ---------------------------------------------------------------- FORK: R4-227 (r4) -- the arrival's inclination too
        // A polar Eve arrival took a crew about 12 hand edits of the node (+1 m/s across the plane moved the periapsis 321 km and the
        // inclination 2.7 deg; +1 m/s radial 1,122 km and -39 deg). A sum of the two misses stalls the step-each-way search on the line
        // where one of them is met, so the pair is solved together: Newton's method on (periapsis miss, inclination miss), each counted
        // in its tolerance, each step the least change of the burn that removes both as far as straight lines tell, halved until the
        // misses shrink.

        /// <summary>FORK: R4-227 (r4) -- how far the arrival's inclination may be from the one asked for, by default (degrees).</summary>
        const double DefaultIncTol = 2.0;

        /// <summary>FORK: R4-227 (r4) -- how far an arrival's inclination is from the one wanted, in degrees.</summary>
        static double IncMiss(Orbit arrival, double wantInc) => Math.Abs(arrival.inclination - wantInc);

        // FORK: R4-286 (r4) -- the plane chosen. With the way in fixed (the arrival's asymptote), an inclination allows two planes,
        // the two turns of the plane round that line; the search found the one nearer the periapsis-only burn, and a contract orbit
        // that wanted the other (LAN 284.6 against 100-115) or a landing spot under the far one (a first de-orbit of 413.6 m/s
        // against 113) was left with the wrong one. Now both are looked for (the Newton search from the burn and from small kicks
        // each way across and along), and lan_deg or a spot picks one; a third miss (the LAN, or the spot off the plane) is then
        // polished with the other two, as far as small burns move the way in. A spot alone (no inclination) sets the plane through
        // the way in and the spot.

        /// <summary>FORK: R4-286 (r4) -- how far the arrival's LAN may be from the one asked for, by default (degrees).</summary>
        const double DefaultLanTol = 5.0;
        /// <summary>FORK: R4-286 (r4) -- how far the spot may be off the arrival's plane when the craft passes it, by default (degrees of arc).</summary>
        const double DefaultSpotTol = 1.0;

        /// <summary>FORK: R4-227, R4-286 (r4) -- what a correction asks of the arrival's plane: an inclination, a LAN, a spot under its track.</summary>
        sealed class PlaneGoal
        {
            public double Inc = double.NaN, IncTol = DefaultIncTol, Lan = double.NaN, LanTol = DefaultLanTol, SpotTol = DefaultSpotTol, Now;
            public bool HasSpot;
            public double SpotLat, SpotLon;
            public string SpotLabel;
            public bool Any => !double.IsNaN(Inc) || HasSpot;

            public bool Met(Orbit a, CelestialBody body)
            {
                if (!double.IsNaN(Inc) && IncMiss(a, Inc) > IncTol) return false;
                if (!double.IsNaN(Lan) && Math.Abs(LanMiss(a, Lan)) > LanTol) return false;
                if (HasSpot) { double m = SpotMiss(a, body, this, out double _); if (double.IsNaN(m) || Math.Abs(m) > SpotTol) return false; }
                return true;
            }
        }

        /// <summary>FORK: R4-286 (r4) -- one arrival plane found: its LAN and inclination, and the burn that gives it.</summary>
        sealed class PlaneOption
        {
            public double Lan, Inc;
            public Vector3d Dv;
            public List<double[]> SpotPasses;   // FORK: R4-297 (r4) -- with a spot: [ut, sun deg] at the next times it passes under this plane
        }

        /// <summary>
        /// FORK: R4-297 (r4) -- the next times (up to three, within a turn and a half of the world from the arrival's periapsis) the spot
        /// passes under the arrival's plane, the ground's turning counted, with the sun's height there then: the chances to come down
        /// on it, lit or not. The plane is fixed while the world turns under it, so each pass is a sign change of the spot's height over it.
        /// A spot further from the equator than the plane reaches never passes: empty.
        /// </summary>
        static List<double[]> SpotPasses(Orbit a, CelestialBody body, PlaneGoal g)
        {
            var list = new List<double[]>();
            double tPe = PeriapsisUT(a);
            if (!g.HasSpot || double.IsNaN(tPe) || !(a.PeR > 0) || !(body.rotationPeriod > 0)) return list;
            Vector3d p = a.getRelativePositionAtUT(tPe).xzy, vel = a.getOrbitalVelocityAtUT(tPe).xzy;
            Vector3d n = Vector3d.Cross(p, vel).normalized;
            Vector3d s0 = Pilot.LandingPlanner.SurfaceDirection(body, g.SpotLat, g.SpotLon);
            double Over(double t) => Vector3d.Dot(n, Pilot.LandingPlanner.GroundDirectionAfter(body, s0, t - g.Now));
            double step = body.rotationPeriod / 240.0, t0 = tPe - step, prev = Over(t0);
            for (int k = 1; k <= 360 && list.Count < 3; k++)
            {
                double t1 = tPe + (k - 1) * step, cur = Over(t1);
                if (prev * cur <= 0.0 && !(prev == 0.0 && cur == 0.0))
                {
                    double lo = t0, hi = t1, flo = prev;
                    for (int i = 0; i < 30; i++)
                    {
                        double mid = 0.5 * (lo + hi), fm = Over(mid);
                        if (flo * fm <= 0.0) hi = mid; else { lo = mid; flo = fm; }
                    }
                    double tc = 0.5 * (lo + hi);
                    list.Add(new[] { tc, NavApi.SunElevation(body, g.SpotLat, g.SpotLon, g.Now, tc) });
                }
                t0 = t1; prev = cur;
            }
            return list;
        }

        /// <summary>FORK: R4-297 (r4) -- active contracts' orbits round this world inclined within 10 deg of the one asked for (1 to 179 deg: a LAN
        /// means something), the nearest in inclination first. (5 deg missed a contract at 179 deg for a correction asked at 172.5 on the
        /// way to it: no warning, the plane chosen 74 deg off the contract's LAN, in a server test.)</summary>
        static List<KeyValuePair<string, Orbit>> ContractOrbitsLike(CelestialBody body, double inc)
        {
            var like = new List<KeyValuePair<string, Orbit>>();
            if (inc < 1.0 || inc > 179.0) return like;
            try { foreach (var kv in ContractApi.ActiveOrbits(body)) if (Math.Abs(kv.Value.inclination - inc) <= 10.0) like.Add(kv); }
            catch (Exception ex) { BridgeHost.LogWarn("correct: contract orbits not read: " + ex.Message); }
            like.Sort((x, y) => Math.Abs(x.Value.inclination - inc).CompareTo(Math.Abs(y.Value.inclination - inc)));
            return like;
        }

        /// <summary>
        /// FORK: R4-297 (r4) -- 'contract_orbit' when an active contract wants an orbit round this world with this inclination and no lan_deg
        /// was given: its LAN, and a warning when the plane chosen is not the contract's (the polar plane flown the other way: LAN 163.8
        /// chosen where the contract wanted 343.7) naming the plane that is, or saying none on this way in is.
        /// </summary>
        static void AddContractCheck(JObj o, List<KeyValuePair<string, Orbit>> wanted, List<PlaneOption> planes, Orbit result, double askedInc)
        {
            Orbit c = wanted[0].Value;
            var info = new JObj().Add("contract", wanted[0].Key).Add("inclination_deg", Math.Round(c.inclination, 1)).Add("lan_deg", Math.Round(c.LAN, 1));
            // (an inclination asked short of the contract's, a step on the way to it, still compared: the LAN is the plane's)
            if (Math.Abs(c.inclination - askedInc) >= 0.5) info.Add("asked_inclination_off_deg", Math.Round(Math.Abs(c.inclination - askedInc), 1));
            if (wanted.Count > 1) info.Add("more", (wanted.Count - 1) + " more active contract orbit(s) with about this inclination round here: compared with the first only");
            if (result != null)
            {
                double off = Math.Abs(LanMiss(result, c.LAN));
                info.Add("chosen_lan_off_deg", Math.Round(off, 1));
                if (off > DefaultLanTol)
                {
                    PlaneOption match = null;
                    foreach (PlaneOption pl in planes) if (Math.Abs(LanMiss(c, pl.Lan)) <= DefaultLanTol && (match == null || pl.Dv.magnitude < match.Dv.magnitude)) match = pl;
                    info.Add("warning", "the plane chosen (LAN " + Math.Round(result.LAN, 1) + ") is " + Math.Round(off, 1) + " deg from the LAN the contract '" + wanted[0].Key + "' wants (" + Math.Round(c.LAN, 1) + ")"
                        + (off > 150.0 ? ": the same plane flown the other way round, which the contract does not count" : "")
                        + (match != null ? "; the plane at LAN " + Math.Round(match.Lan, 1) + " (" + Math.Round(match.Dv.magnitude, 1) + " m/s from this node) is the contract's: plan again with lan_deg=" + Math.Round(c.LAN, 1)
                            : "; no plane found on this way in has it: plan again with lan_deg=" + Math.Round(c.LAN, 1) + " (an earlier correction may be needed)"));
                }
            }
            o.Add("contract_orbit", info);
        }

        /// <summary>FORK: R4-286 (r4) -- the arrival's LAN less the one wanted, wrapped to -180..180 degrees.</summary>
        static double LanMiss(Orbit arrival, double wantLan)
        {
            double d = (arrival.LAN - wantLan) % 360.0;
            if (d > 180) d -= 360;
            if (d < -180) d += 360;
            return d;
        }

        /// <summary>
        /// FORK: R4-286 (r4) -- how far (degrees of arc, signed) the spot is off the arrival's plane when the craft, in a low orbit from the
        /// periapsis (circular at that height), passes it on its first turn; the ground turning meanwhile counted. NaN without a periapsis.
        /// </summary>
        static double SpotMiss(Orbit a, CelestialBody body, PlaneGoal g, out double passUT)
        {
            passUT = double.NaN;
            double tPe = PeriapsisUT(a);
            if (double.IsNaN(tPe) || !(a.PeR > 0)) return double.NaN;
            Vector3d p = a.getRelativePositionAtUT(tPe).xzy, vel = a.getOrbitalVelocityAtUT(tPe).xzy;
            Vector3d ph = p.normalized, n = Vector3d.Cross(p, vel).normalized, q = (vel - ph * Vector3d.Dot(vel, ph)).normalized;
            double period = 2.0 * Math.PI * Math.Sqrt(Math.Pow(a.PeR, 3) / body.gravParameter);
            Vector3d s0 = Pilot.LandingPlanner.SurfaceDirection(body, g.SpotLat, g.SpotLon);
            double t = tPe;
            for (int k = 0; k < 4; k++)
            {
                Vector3d sk = Pilot.LandingPlanner.GroundDirectionAfter(body, s0, t - g.Now);
                double phi = Math.Atan2(Vector3d.Dot(sk, q), Vector3d.Dot(sk, ph));
                if (phi < 0) phi += 2.0 * Math.PI;
                t = tPe + phi / (2.0 * Math.PI) * period;
            }
            passUT = t;
            Vector3d sp = Pilot.LandingPlanner.GroundDirectionAfter(body, s0, t - g.Now);
            return Math.Asin(Math.Max(-1.0, Math.Min(1.0, Vector3d.Dot(n, sp)))) * 180.0 / Math.PI;
        }

        /// <summary>FORK: R4-286 (r4) -- which misses a Newton search drives to zero, besides the periapsis (Turn: the plane's turn about the way in).</summary>
        [Flags] enum Aim { Inc = 1, Lan = 2, Spot = 4, Turn = 8 }

        // FORK: R4-286 (r4) -- the second plane. Kicks off the burn found the near plane again or an expensive far one (525 m/s at
        // LAN 29 where a plane at LAN 195 cost 44). With the way in fixed, the planes the arrival can have are the turns of one plane
        // round that line, and the periapsis and the turn are what a small burn mostly sets (the inclination and the LAN follow from
        // the turn), so each plane is sought from its turn: the turns that give the inclination (two), or the plane through the
        // spot passed on either side; a Newton search on (periapsis, turn) from the burn, then the usual search from there.

        /// <summary>FORK: R4-286 (r4) -- how far a seeding search may leave the turn it aims at (degrees).</summary>
        const double TurnTol = 2.0;

        /// <summary>FORK: R4-286 (r4) -- a turn to aim at, measured about the way in from the side of <see cref="Ref"/> (degrees).</summary>
        sealed class TurnAim
        {
            public double Target;
            public Vector3d Ref;
        }

        static double WrapDeg(double d)
        {
            d %= 360.0;
            if (d > 180) d -= 360;
            if (d <= -180) d += 360;
            return d;
        }

        /// <summary>
        /// FORK: R4-286 (r4) -- the arrival's way in and its plane in the orbit's own frame: A the direction it comes in along (the
        /// hyperbola's asymptote; on an ellipse the speed where the patch starts), h the unit normal. False with no periapsis ahead.
        /// </summary>
        static bool WayIn(Orbit a, out Vector3d A, out Vector3d h)
        {
            A = h = Vector3d.zero;
            double tPe = PeriapsisUT(a);
            if (double.IsNaN(tPe)) return false;
            Vector3d p = a.getRelativePositionAtUT(tPe), vel = a.getOrbitalVelocityAtUT(tPe);
            Vector3d P = p.normalized, Q = (vel - P * Vector3d.Dot(vel, P)).normalized;
            h = Vector3d.Cross(p, vel).normalized;
            double e = a.eccentricity;
            // (the speed at periapsis is along Q; far out on the way in it is along P + sqrt(e^2 - 1) Q)
            A = e > 1.0 ? (P + Q * Math.Sqrt(e * e - 1.0)) / e : a.getOrbitalVelocityAtUT(a.StartUT).normalized;
            return h.magnitude > 0.5 && A.magnitude > 0.5;
        }

        /// <summary>FORK: R4-286 (r4) -- the turn (degrees) of the plane with normal <paramref name="h"/> about the way in A, from the side of <paramref name="refDir"/>.</summary>
        static double Turn(Vector3d h, Vector3d A, Vector3d refDir)
        {
            Vector3d u = (refDir - A * Vector3d.Dot(refDir, A)).normalized, w = Vector3d.Cross(A, u);
            return Math.Atan2(Vector3d.Dot(h, w), Vector3d.Dot(h, u)) * 180.0 / Math.PI;
        }

        /// <summary>FORK: R4-286 (r4) -- +1 or -1, the sign that makes acos(sign h.z) the game's inclination of <paramref name="a"/>; 0 when neither does.</summary>
        static int AxisSign(Orbit a, Vector3d h)
        {
            double up = Math.Acos(Math.Max(-1.0, Math.Min(1.0, h.z))) * 180.0 / Math.PI;
            if (Math.Abs(up - a.inclination) < 0.5) return 1;
            if (Math.Abs(180.0 - up - a.inclination) < 0.5) return -1;
            return 0;
        }

        /// <summary>
        /// FORK: R4-286 (r4) -- the turns to seek planes from, about the way in of <paramref name="a"/>: with an inclination the two
        /// planes that have it, with a spot alone the plane through it passed on either side; the one farthest from a's own plane
        /// first (the nearer is usually found already). Empty when they cannot be told (no way in, the frame not the game's).
        /// </summary>
        static List<TurnAim> TurnSeeds(Orbit a, CelestialBody body, PlaneGoal g)
        {
            var seeds = new List<TurnAim>();
            if (a == null || !WayIn(a, out Vector3d A, out Vector3d h)) return seeds;
            var z = new Vector3d(0, 0, 1);
            double along = Vector3d.Dot(A, z), across = Math.Sqrt(Math.Max(0.0, 1.0 - along * along));
            Vector3d r = across >= 0.05 ? z : new Vector3d(1, 0, 0);
            var normals = new List<Vector3d>();
            if (double.IsNaN(g.Inc))
            {
                if (!g.HasSpot) return seeds;
                Vector3d s = Pilot.LandingPlanner.GroundDirectionAfter(body, Pilot.LandingPlanner.SurfaceDirection(body, g.SpotLat, g.SpotLon), PeriapsisUT(a) - g.Now).xzy;
                Vector3d n = Vector3d.Cross(A, s);
                if (n.magnitude < 0.02) return seeds;   // (the spot on the line of the way in: every plane through it passes there)
                normals.Add(n.normalized);
                normals.Add(-n.normalized);
            }
            else
            {
                if (across < 0.1) return seeds;   // (coming in along the axis, every plane is near polar)
                int sign = AxisSign(a, h);
                if (sign == 0) return seeds;
                double c = sign * Math.Cos(g.Inc * Math.PI / 180.0) / across;
                if (Math.Abs(c) > 1.0) return seeds;   // (no plane through this way in has the inclination)
                double sn = Math.Sqrt(1.0 - c * c);
                if (sn < 0.03) return seeds;   // (the two planes nearly one)
                Vector3d u = (z - A * along).normalized, w = Vector3d.Cross(A, u);
                normals.Add(u * c + w * sn);
                normals.Add(u * c - w * sn);
            }
            double own = Turn(h, A, r);
            foreach (Vector3d n in normals) seeds.Add(new TurnAim { Target = Turn(n, A, r), Ref = r });
            seeds.Sort((p, q) => Math.Abs(WrapDeg(q.Target - own)).CompareTo(Math.Abs(WrapDeg(p.Target - own))));
            return seeds;
        }

        /// <summary>
        /// FORK: R4-286 (r4) -- the plane for a correction: the planes that meet the inclination, or with a spot alone the plane through
        /// the spot passed on either side (from the burn on the node, then from the other plane's turn about the way in, then, with an
        /// inclination, from kicks of the burn); then the one nearest the LAN or the spot asked for polished with that as a third miss,
        /// else the least burn. The node is left with the choice; the planes found go to the list.
        /// </summary>
        static IEnumerator ChoosePlane(PatchedConicSolver solver, ManeuverNode node, CelestialBody body, double desired, PlaneGoal g, int maxEvals, List<PlaneOption> planes)
        {
            Vector3d s1 = node.DeltaV;
            var run = new PlaneRun();
            bool spotAlone = double.IsNaN(g.Inc);
            Aim main = spotAlone ? Aim.Spot : Aim.Inc;
            yield return PlaneSearch(solver, node, body, desired, g, main, s1, maxEvals, run);
            AddPlane(solver, node, body, run, planes, g);
            Vector3d first = run.X;
            SetBurn(solver, node, run.Converged ? run.X : s1);
            List<TurnAim> seeds = TurnSeeds(PatchAround(node, body), body, g);
            foreach (TurnAim seed in seeds)
            {
                if (planes.Count >= 2) break;
                yield return PlaneSearch(solver, node, body, desired, g, Aim.Turn, s1, maxEvals / 4, run, seed, false);
                yield return PlaneSearch(solver, node, body, desired, g, main, run.X, maxEvals / 2, run);
                AddPlane(solver, node, body, run, planes, g);
            }
            // (kicks the size of the first plane's change, 2 m/s at least, across the path and along the radius, both ways)
            double k = Math.Max(2.0, planes.Count > 0 ? (planes[0].Dv - s1).magnitude : 2.0);
            Vector3d[] kicks = { new Vector3d(0, k, 0), new Vector3d(0, -k, 0), new Vector3d(k, 0, 0), new Vector3d(-k, 0, 0) };
            foreach (Vector3d kick in kicks)
            {
                if (planes.Count >= 2 || spotAlone) break;
                yield return PlaneSearch(solver, node, body, desired, g, Aim.Inc, s1 + kick, maxEvals / 4, run);
                AddPlane(solver, node, body, run, planes, g);
            }
            if (planes.Count == 0) { SetBurn(solver, node, spotAlone ? first : s1); yield break; }
            PlaneOption pick = null;
            double pickScore = double.MaxValue;
            foreach (PlaneOption o in planes)
            {
                double score = o.Dv.magnitude;
                if (spotAlone) { }
                else if (!double.IsNaN(g.Lan)) score = Math.Abs(((o.Lan - g.Lan) % 360.0 + 540.0) % 360.0 - 180.0);
                else if (g.HasSpot)
                {
                    SetBurn(solver, node, o.Dv);
                    Orbit a = PatchAround(node, body);
                    double m = a != null ? SpotMiss(a, body, g, out double _) : double.NaN;
                    score = double.IsNaN(m) ? double.MaxValue / 2 : Math.Abs(m);
                }
                if (score < pickScore) { pickScore = score; pick = o; }
            }
            SetBurn(solver, node, pick.Dv);
            Aim third = spotAlone ? 0 : !double.IsNaN(g.Lan) ? Aim.Lan : g.HasSpot ? Aim.Spot : 0;   // (a spot alone is met already)
            if (third == 0) yield break;
            Orbit before = PatchAround(node, body);
            if (before != null && g.Met(before, body)) yield break;
            yield return PlaneSearch(solver, node, body, desired, g, Aim.Inc | third, pick.Dv, maxEvals, run);
            // (kept only when it gets nearer on the third miss and keeps the inclination)
            SetBurn(solver, node, run.X);
            Orbit after = PatchAround(node, body);
            double Third(Orbit a) => a == null ? double.MaxValue : third == Aim.Lan ? Math.Abs(LanMiss(a, g.Lan)) : Math.Abs(SpotMiss(a, body, g, out double _));
            if (after == null || IncMiss(after, g.Inc) > g.IncTol || !(Third(after) < Third(before))) SetBurn(solver, node, pick.Dv);
        }

        static void SetBurn(PatchedConicSolver solver, ManeuverNode node, Vector3d dv)
        {
            node.DeltaV = dv;
            solver.UpdateFlightPlan();
        }

        /// <summary>FORK: R4-286 (r4) -- a converged inclination search's plane, added when no plane within 2 deg of its LAN is listed yet.</summary>
        static void AddPlane(PatchedConicSolver solver, ManeuverNode node, CelestialBody body, PlaneRun run, List<PlaneOption> planes, PlaneGoal g)
        {
            if (run.X == null || !run.Converged) return;
            SetBurn(solver, node, run.X);
            Orbit a = PatchAround(node, body);
            if (a == null) return;
            foreach (PlaneOption o in planes) if (Math.Abs(((o.Lan - a.LAN) % 360.0 + 540.0) % 360.0 - 180.0) < 2.0) { if (run.X.magnitude < o.Dv.magnitude) o.Dv = run.X; return; }
            planes.Add(new PlaneOption { Lan = a.LAN, Inc = a.inclination, Dv = run.X, SpotPasses = SpotPasses(a, body, g) });   // FORK: R4-297 (r4) -- SpotPasses
        }

        /// <summary>FORK: R4-286 (r4) -- where a Newton search ended and whether every miss came within its tolerance.</summary>
        sealed class PlaneRun
        {
            public Vector3d X;
            public bool Converged;
        }

        /// <summary>
        /// FORK: R4-227 (r4), generalised in R4-286 (r4) -- from <paramref name="start"/>, the burn that gives the arrival at
        /// <paramref name="body"/> the periapsis wanted and the misses in <paramref name="aim"/> (inclination, LAN, spot), each counted in
        /// its tolerance: Newton steps (slopes from 0.005 m/s nudges of each component), the least-norm change each time (with three
        /// misses, the one change that removes them as far as straight lines tell), at most 50 m/s a step, halved until the misses
        /// together shrink. Stops within a tenth of each tolerance, when no step helps, or when the path no longer reaches the body.
        /// Then, with fewer misses than burn components and <paramref name="leastBurn"/>, the walk to the least burn that meets them.
        /// Aim.Turn aims at <paramref name="turn"/>.
        /// </summary>
        static IEnumerator PlaneSearch(PatchedConicSolver solver, ManeuverNode node, CelestialBody body, double desired, PlaneGoal g, Aim aim, Vector3d start, int maxEvals, PlaneRun run,
                                       TurnAim turn = null, bool leastBurn = true)
        {
            double peTol = Tolerance(body, desired);
            int evals = 0, sinceYield = 0;
            if (turn == null) aim &= ~Aim.Turn;
            int m = 1 + ((aim & Aim.Inc) != 0 ? 1 : 0) + ((aim & Aim.Lan) != 0 ? 1 : 0) + ((aim & Aim.Spot) != 0 ? 1 : 0) + ((aim & Aim.Turn) != 0 ? 1 : 0);
            Func<double[], double[]> misses = x =>
            {
                node.DeltaV = new Vector3d(x[0], x[1], x[2]);
                solver.UpdateFlightPlan();
                evals++;
                Orbit a = PatchAround(node, body);
                if (a == null) return null;
                var f = new double[m];
                int i = 0;
                f[i++] = (a.PeR - desired) / peTol;
                if ((aim & Aim.Inc) != 0) f[i++] = (a.inclination - g.Inc) / g.IncTol;
                if ((aim & Aim.Lan) != 0) f[i++] = LanMiss(a, g.Lan) / g.LanTol;
                if ((aim & Aim.Spot) != 0) { double sm = SpotMiss(a, body, g, out double _); if (double.IsNaN(sm)) return null; f[i++] = sm / g.SpotTol; }
                if ((aim & Aim.Turn) != 0) { if (!WayIn(a, out Vector3d wayIn, out Vector3d hn)) return null; f[i++] = WrapDeg(Turn(hn, wayIn, turn.Ref) - turn.Target) / TurnTol; }
                return f;
            };
            Func<double[], double> size = f => { if (f == null) return double.MaxValue; double t = 0; foreach (double e in f) t += e * e; return t; };
            Func<double[], double> worst = f => { double w = 0; foreach (double e in f) w = Math.Max(w, Math.Abs(e)); return w; };
            double[] xs = { start.x, start.y, start.z };
            double[] fx = misses(xs);
            if (fx != null)
            {
                const double h = 0.005;   // m/s
                for (int iter = 0; iter < 40 && evals < maxEvals; iter++)
                {
                    if (worst(fx) < 0.1) break;
                    var J = new double[m, 3];
                    bool lost = false;
                    for (int k = 0; k < 3; k++)
                    {
                        var xp = (double[])xs.Clone();
                        xp[k] += h;
                        double[] fp = misses(xp);
                        if (fp == null) { lost = true; break; }
                        for (int r = 0; r < m; r++) J[r, k] = (fp[r] - fx[r]) / h;
                    }
                    if (++sinceYield >= 2) { sinceYield = 0; yield return null; }
                    if (lost) break;
                    // the least-norm step: dx = -J^T (J J^T)^-1 f
                    double[] y = SolveNormal(J, fx, m);
                    if (y == null) break;   // (the misses move together: no burn here sets them apart)
                    var dx = new double[3];
                    double len = 0;
                    for (int k = 0; k < 3; k++) { double sum = 0; for (int r = 0; r < m; r++) sum += J[r, k] * y[r]; dx[k] = -sum; len += dx[k] * dx[k]; }
                    len = Math.Sqrt(len);
                    double cap = len > 50 ? 50 / len : 1;
                    bool better = false;
                    for (double s = cap; s > cap / 64 && evals < maxEvals; s *= 0.5)
                    {
                        var xn = new double[3];
                        for (int k = 0; k < 3; k++) xn[k] = xs[k] + s * dx[k];
                        double[] fn = misses(xn);
                        if (size(fn) < size(fx)) { xs = xn; fx = fn; better = true; break; }
                    }
                    if (!better) break;
                }
                // FORK: R4-286 (r4) -- then the least burn that still meets them: with fewer misses than burn components the burns that
                // meet them form a line, and Newton stops at the first point of it (an inclination of 62 at the Mun came back as 380 m/s
                // where 47 m/s did it). Steps along the line toward a smaller burn (the burn less its part the misses feel), each put
                // back on the line by up to 4 Newton steps, kept while the burn shrinks and the misses stay within their tolerance.
                Func<double[], double[], double[,]> slopes = (x, f) =>
                {
                    var Jm = new double[m, 3];
                    for (int k = 0; k < 3; k++)
                    {
                        var xp = (double[])x.Clone();
                        xp[k] += h;
                        double[] fp = misses(xp);
                        if (fp == null) return null;
                        for (int r = 0; r < m; r++) Jm[r, k] = (fp[r] - f[r]) / h;
                    }
                    return Jm;
                };
                Func<double[], double> norm = x => Math.Sqrt(x[0] * x[0] + x[1] * x[1] + x[2] * x[2]);
                for (int walk = 0; leastBurn && m < 3 && fx != null && worst(fx) <= 1.0 && walk < 12 && evals < maxEvals; walk++)
                {
                    double[,] J = slopes(xs, fx);
                    if (J == null) break;
                    var Jx = new double[m];
                    for (int r = 0; r < m; r++) Jx[r] = J[r, 0] * xs[0] + J[r, 1] * xs[1] + J[r, 2] * xs[2];
                    double[] y = SolveNormal(J, Jx, m);
                    if (y == null) break;
                    var along = new double[3];
                    for (int k = 0; k < 3; k++) { double sum = 0; for (int r = 0; r < m; r++) sum += J[r, k] * y[r]; along[k] = xs[k] - sum; }
                    double len = norm(along);
                    if (len < 0.05) break;
                    double s0 = Math.Min(1.0, 50.0 / len);
                    bool better = false;
                    for (double s = s0; s > s0 / 32 && evals < maxEvals && !better; s *= 0.5)
                    {
                        var xn = new double[3];
                        for (int k = 0; k < 3; k++) xn[k] = xs[k] - s * along[k];
                        double[] fn = misses(xn);
                        for (int j = 0; j < 4 && fn != null && worst(fn) >= 0.1; j++)
                        {
                            double[,] Jn = slopes(xn, fn);
                            double[] yn = Jn != null ? SolveNormal(Jn, fn, m) : null;
                            if (yn == null) { fn = null; break; }
                            for (int k = 0; k < 3; k++) { double sum = 0; for (int r = 0; r < m; r++) sum += Jn[r, k] * yn[r]; xn[k] -= sum; }
                            fn = misses(xn);
                        }
                        if (fn != null && worst(fn) <= 1.0 && norm(xn) < norm(xs) - 0.01) { xs = xn; fx = fn; better = true; }
                    }
                    if (++sinceYield >= 1) { sinceYield = 0; yield return null; }
                    if (!better) break;
                }
            }
            run.X = new Vector3d(xs[0], xs[1], xs[2]);
            run.Converged = fx != null && worst(fx) <= 1.0;
            node.DeltaV = run.X;
            solver.UpdateFlightPlan();
        }

        /// <summary>FORK: R4-286 (r4) -- y with (J J^T) y = f, for m of 1 to 3 misses (Gaussian elimination, partial pivoting); null when singular.</summary>
        static double[] SolveNormal(double[,] J, double[] f, int m)
        {
            var A = new double[m, m + 1];
            double scale = 0;
            for (int r = 0; r < m; r++)
            {
                for (int c = 0; c < m; c++) { double sum = 0; for (int k = 0; k < 3; k++) sum += J[r, k] * J[c, k]; A[r, c] = sum; }
                A[r, m] = f[r];
                scale = Math.Max(scale, Math.Abs(A[r, r]));
            }
            if (!(scale > 0)) return null;
            for (int c = 0; c < m; c++)
            {
                int piv = c;
                for (int r = c + 1; r < m; r++) if (Math.Abs(A[r, c]) > Math.Abs(A[piv, c])) piv = r;
                if (Math.Abs(A[piv, c]) < 1e-9 * scale) return null;
                if (piv != c) for (int k = 0; k <= m; k++) { double t = A[c, k]; A[c, k] = A[piv, k]; A[piv, k] = t; }
                for (int r = c + 1; r < m; r++)
                {
                    double factor = A[r, c] / A[c, c];
                    for (int k = c; k <= m; k++) A[r, k] -= factor * A[c, k];
                }
            }
            var y = new double[m];
            for (int r = m - 1; r >= 0; r--)
            {
                double sum = A[r, m];
                for (int k = r + 1; k < m; k++) sum -= A[r, k] * y[k];
                y[r] = sum / A[r, r];
            }
            return y;
        }

        /// <summary>FORK: R4-286 (r4) -- "104.6 (12.3 m/s) and 284.6 (14.0 m/s)".</summary>
        static string PlanesText(List<PlaneOption> planes)
        {
            var parts = new List<string>();
            foreach (PlaneOption pl in planes) parts.Add(Math.Round(pl.Lan, 1) + " (" + Math.Round(pl.Dv.magnitude, 1) + " m/s)");
            return string.Join(" and ", parts.ToArray());
        }

        static List<object> TriesList(List<CorrectionTry> tries, double now)
        {
            var list = new List<object>();
            foreach (CorrectionTry t in tries)
            {
                var row = new JObj().Add("in_s", Math.Round(t.UT - now)).Add("dv_m_s", Math.Round(t.Dv.magnitude, 1)).Add("ok", t.Ok);
                if (t.Why != null) row.Add("why_not", t.Why);   // FORK: R4-296 (r4)
                list.Add(row);
            }
            return list;
        }

        static string WhenText(List<CorrectionTry> tries, double chosenUT)
        {
            // FORK: R4-187 (r4) test note (T3) -- the chosen burn named first; the 600 s one only as the comparison (it read as the choice)
            double now = Planetarium.GetUniversalTime();
            CorrectionTry soon = tries[0], chosen = null;
            foreach (CorrectionTry t in tries) if (Math.Abs(t.UT - chosenUT) < 1.0) chosen = t;
            if (chosen == null) return "the least burn of the times tried";
            string s = "chosen: " + Math.Round(chosen.Dv.magnitude, 1) + " m/s in " + Math.Round(chosen.UT - now) + " s, "
                + (chosen.Ok ? "the cheapest of the times tried that passes the path check" : "the least burn of the times tried (none passes the path check)");
            if (soon != chosen && soon.Ok) s += "; burnt in " + Math.Round(soon.UT - now) + " s it would cost " + Math.Round(soon.Dv.magnitude, 1) + " m/s";
            return s + "; in_seconds or ut sets the time instead";
        }

        // ---------------------------------------------------------------- return from a moon

        static IEnumerator ReturnHome(Call c, Vessel v)
        {
            PatchedConicSolver solver = Solver(v);
            Orbit o1 = v.orbit;
            CelestialBody moon = o1.referenceBody;
            CelestialBody parent = moon.referenceBody;
            if (parent == null || parent == moon || moon.orbit == null)
                throw new ApiException("'return' is for coming home from a moon. You are orbiting " + Places.Name(moon) + ", which has no parent body to return to.");
            if (o1.eccentricity >= 1.0) throw new ApiException("The vessel is already on an escape trajectory. Use nodes to see where it leads.");

            double desiredPe = c.Args.Has("periapsis_km") ? c.Args.Num("periapsis_km") * 1000.0 : (parent.atmosphere ? parent.atmosphereDepth * 0.45 : Math.Max(15000, parent.Radius * 0.1));
            double desired = parent.Radius + desiredPe;
            double now = Planetarium.GetUniversalTime();

            // Leave the moon backwards along its orbit with just enough speed to fall to the wanted periapsis.
            double moonRadius = moon.orbit.semiMajorAxis;
            double moonSpeed = OrbitMath.CircularSpeed(parent, moonRadius);
            double arriveSpeed = OrbitMath.SpeedAt(parent, moonRadius, (moonRadius + desired) / 2.0);
            double excess = Math.Abs(moonSpeed - arriveSpeed);
            double r = o1.semiMajorAxis;
            double burnSpeed = Math.Sqrt(excess * excess + 2.0 * moon.gravParameter / r);
            double dvGuess = burnSpeed - OrbitMath.CircularSpeed(moon, r);

            ClearNodes(solver);
            ManeuverNode node = solver.AddManeuverNode(now + 120);
            Func<double[], double> cost = x =>
            {
                // FORK: R4-166 (r4) -- never a burn less than a minute off: the search could walk the node into the past
                if (x[0] < now + 60.0) return 1e15;
                node.UT = x[0];
                // FORK: R4-166 (r4) -- a normal part too (x[2]): from an inclined moon orbit a prograde burn leaves sideways speed round the
                // planet that keeps the periapsis high (a 20 degree Minmus orbit: Kerbin periapsis 1,321 km at best, its patch inclined
                // 70.7 degrees); upstream: prograde only
                double normal = x.Length > 2 ? x[2] : 0;
                node.DeltaV = new Vector3d(0, normal, x[1]);
                solver.UpdateFlightPlan();
                Orbit home = PatchAround(node, parent);
                if (home == null)
                {
                    Orbit after = node.nextPatch;
                    return 1e12 - (after != null && after.eccentricity < 1.0 ? after.ApR : 0);
                }
                // FORK: R4-164 (r4) -- a burn that leaves the moon outwards can meet the wanted periapsis too, on the far side of an
                // apoapsis beyond the planet's sphere (the craft leaves for the Sun first) or far beyond the moon's orbit: such a path
                // costs more than any that falls home, and less than none that escapes the moon; upstream: |PeR - desired| alone
                if (!ReachesPeriapsis(home) || ClimbsFirst(home, moon)) return 1e11 + Math.Abs(home.PeR - desired);
                // FORK: R4-186 (r4) -- a home patch that is a hyperbola ranks below every closed one: from a plane turned 90 degrees the plain
                // return (478-500 m/s) came home on a hyperbola (ecc 1.02) that leaves for the Sun past the periapsis, and read ok
                if (home.eccentricity >= 1.0) return 1e9 + Math.Abs(home.PeR - desired);
                // (a little for the sideways part, so that it is used only where it pays: a metre per second of it moves the periapsis
                // by far more than half a metre)
                return Math.Abs(home.PeR - desired) + 0.5 * Math.Abs(normal);
            };

            // FORK: R4-184 (r4) -- ut or in_seconds: the burn is searched from then (upstream: always from now + 120 s; both were ignored)
            double start = c.Args.Has("ut") ? Math.Max(now + 60, c.Args.Num("ut")) : c.Args.Has("in_seconds") ? now + Math.Max(60, c.Args.Num("in_seconds")) : now + 120;
            var first = new ReturnTry { DvGuess = dvGuess };
            yield return ReturnSlots(cost, start, o1.period, first, 4);
            yield return ReturnSearch(cost, first, o1.period, node);
            ReturnTry chosen = first;
            // FORK: R4-183 (r4) -- max_dv: the earliest return within it, searched ahead over half the moon's orbit. From a polar orbit the
            // plane lines up with the moon's motion only twice in each of its orbits (round Minmus every 538,655 s): right after a survey
            // a return cost 653-693 m/s and 98,600 s later it was refused (best 1,952); a guessed later time cost 182
            double maxDv = c.Args.Has("max_dv") ? c.Args.Num("max_dv") : double.NaN;
            string window = null;
            if (!double.IsNaN(maxDv) && !ReturnFits(first, maxDv))
            {
                double horizon = moon.orbit.period / 2.0;
                const int windows = 48;
                double bestT = start, bestScan = double.MaxValue;
                var probe = new ReturnTry { DvGuess = dvGuess };
                for (int k = 1; k <= windows; k++)
                {
                    yield return ReturnSlots(cost, start + horizon * k / windows, o1.period, probe, 10);
                    if (probe.Cost < bestScan) { bestScan = probe.Cost; bestT = start + horizon * k / windows; }
                }
                var aligned = new ReturnTry { DvGuess = dvGuess };
                yield return ReturnSlots(cost, bestT, o1.period, aligned, 10);
                yield return ReturnSearch(cost, aligned, o1.period, node);
                ReturnTry best = aligned.Dv < first.Dv || !first.FallsHome ? aligned : first;
                if (ReturnFits(aligned, maxDv))
                {
                    // the earliest within max_dv: halved back toward the start (four steps)
                    chosen = aligned;
                    double lo = start, hi = bestT;
                    for (int i = 0; i < 7; i++)   // (R4-186: 7 halvings, about 4,000 s at Minmus; 4 left two calls 6,000 s apart)
                    {
                        double mid = (lo + hi) / 2.0;
                        var t = new ReturnTry { DvGuess = dvGuess };
                        yield return ReturnSlots(cost, mid, o1.period, t, 10);
                        yield return ReturnSearch(cost, t, o1.period, node);
                        if (ReturnFits(t, maxDv)) { chosen = t; hi = mid; } else lo = mid;
                    }
                    window = "searched ahead: from " + (start > now + 121 ? "the time asked" : "now") + " the return costs " + (first.FallsHome ? Math.Round(first.Dv) + " m/s" : "more than any path home")
                        + "; the earliest within max_dv " + Math.Round(maxDv) + " m/s is in " + Math.Round(chosen.X[0] - now) + " s (" + Math.Round(chosen.Dv) + " m/s); the cheapest in the next "
                        + Math.Round(horizon) + " s (half " + Places.Name(moon) + "'s orbit) is in " + Math.Round(aligned.X[0] - now) + " s (" + Math.Round(aligned.Dv) + " m/s)";
                }
                else
                {
                    chosen = best;
                    window = "searched ahead " + Math.Round(horizon) + " s (half " + Places.Name(moon) + "'s orbit): no return within max_dv " + Math.Round(maxDv) + " m/s; the cheapest is in "
                        + Math.Round(best.X[0] - now) + " s (" + Math.Round(best.Dv) + " m/s)";
                }
                cost(chosen.X);
            }

            host.Note("planned return to " + Places.Name(parent) + ": " + Math.Round(node.DeltaV.magnitude, 1) + " m/s");
            var o = new JObj().Add("nodes", NavApi.Nodes(v));
            if (window != null) o.Add("window", window);   // FORK: R4-183 (r4)
            // FORK: R4-164, R4-165 (r4) -- the path check, with the return's own rule (falls home, not out beyond the moon's orbit
            // first); the reply gives the apoapsis and when the periapsis comes. Upstream and r4 before: a warning only when the
            // moon was not escaped, and the node stayed
            List<string> problems = CheckArrival(node, parent, desired, moon, out Orbit result);
            // FORK: R4-183 (r4) -- over max_dv is a problem like the path's (refused unless keep=true)
            if (!double.IsNaN(maxDv) && node.DeltaV.magnitude > maxDv + 0.5) problems.Add("the burn is " + Math.Round(node.DeltaV.magnitude) + " m/s, over max_dv " + Math.Round(maxDv) + " m/s");
            // FORK: R4-186 (r4) -- a return home on a hyperbola: with its periapsis above the air (or on an airless world) it is no return,
            // it leaves for the Sun past the periapsis (refused unless keep); dipping into the air it is flown (a rehearsed Minmus return,
            // 546.9 m/s, ecc > 1, periapsis 32 km: one pass, heat 80 %, 3.6 g) and said, with the speed at the air's edge
            string hyperbola = null;
            if (result != null && result.eccentricity >= 1.0)
            {
                bool intoAir = parent.atmosphere && result.PeA < parent.atmosphereDepth;
                string what = "it comes to " + Places.Name(parent) + " on a hyperbola (eccentricity " + Math.Round(result.eccentricity, 3) + ")";
                if (!intoAir) problems.Add(what + ": past its periapsis it leaves " + Places.Name(parent) + " for good; a later window costs less (max_dv searches for it)");
                else hyperbola = what + ", " + Math.Round(result.getOrbitalSpeedAtDistance(parent.Radius + parent.atmosphereDepth)) + " m/s at the edge of the air: faster than from a closed orbit, so more heat and g;"
                    + " a heat shield, and an entry that has been flown (rehearse it), or a later window with a closed return (max_dv)";
            }
            if (result != null)
            {
                var arrival = new JObj().Add("body", Places.Name(parent)).Add("periapsis_m", Math.Round(result.PeA)).Add("wanted_periapsis_m", Math.Round(desiredPe))
                    .Add("leaves_" + Places.Name(moon).ToLowerInvariant() + "_soi_in_s", Math.Round(result.StartUT - now));
                if (result.eccentricity < 1.0) arrival.Add("apoapsis_m", Math.Round(result.ApA));
                if (ReachesPeriapsis(result)) arrival.Add("periapsis_in_s", Math.Round(PeriapsisUT(result) - now));
                o.Add("arrival", arrival);
                AddLanding(o, v, result, now, c.Args);   // FORK: R4-188 (r4); R4-190 (r4) -- stage= taken
            }
            string hint = result == null
                ? "Is there enough delta-v, and is the orbit roughly circular?"
                : "Plan again from a rounder orbit, or make the node by hand (ksp_node add) burning against " + Places.Name(moon) + "'s motion round " + Places.Name(parent) + ", and read its " + Places.Name(parent) + " periapsis and apoapsis before flying it.";
            if (window != null) hint = window + ". " + hint;   // FORK: R4-186 (r4) -- the refusal says it too (it was only in a kept node's reply)
            if (hyperbola != null) o.Add("warning", hyperbola);   // FORK: R4-186 (r4)
            Verdict(c, solver, node, o, problems, now, hint);
            c.Result = o;
        }

        // ---------------------------------------------------------------- FORK: R4-183 (r4) -- a return tried from one time

        sealed class ReturnTry { public double DvGuess, UT, Cost = double.MaxValue, Dv = double.MaxValue; public double[] X; public bool FallsHome; }

        /// <summary>The best of 36 burn times over one orbit from 'from', with the first guess of the burn (the return's first look).</summary>
        static IEnumerator ReturnSlots(Func<double[], double> cost, double from, double period, ReturnTry r, int yieldEvery)
        {
            const int slots = 36;
            r.Cost = double.MaxValue; r.UT = from;
            for (int n = 0; n < slots; n++)
            {
                double ut = from + period * n / slots;
                double value = cost(new[] { ut, r.DvGuess * 1.03 });
                if (value < r.Cost) { r.Cost = value; r.UT = ut; }
                if (n % yieldEvery == 0) yield return null;
            }
        }

        /// <summary>The full search from the best slot: the burn (time, prograde, normal), its size and whether it falls home.</summary>
        static IEnumerator ReturnSearch(Func<double[], double> cost, ReturnTry r, double period, ManeuverNode node)
        {
            double[] x = { r.UT, r.DvGuess * 1.03, 0.0 };   // FORK: R4-166 (r4) -- and the normal part, from 0; upstream: two variables, 300 tries
            yield return Search(x, new[] { period / 150.0, 3.0, 3.0 }, new[] { 0.05, 0.004, 0.004 }, cost, 600);
            r.Cost = cost(x);
            r.X = x;
            r.Dv = node.DeltaV.magnitude;
            r.FallsHome = r.Cost < 1e10;
        }

        /// <summary>Falls home near the periapsis wanted (within 10 km: the path check says the rest) and within max_dv.</summary>
        static bool ReturnFits(ReturnTry r, double maxDv) => r.FallsHome && r.Cost < 10000 && r.Dv <= maxDv;

        // ---------------------------------------------------------------- plane and velocity matching

        static void MatchPlanes(Call c, Vessel v)
        {
            PatchedConicSolver solver = Solver(v);
            ITargetable target = v.targetObject;
            if (target == null) throw new ApiException("Set a target first (set_target).");
            Orbit o1 = v.orbit, o2 = target.GetOrbit();
            if (o2 == null || o2.referenceBody != o1.referenceBody) throw new ApiException("The target must orbit the same body as your vessel.");
            if (o1.eccentricity >= 1.0) throw new ApiException("Get into a closed orbit first.");

            double now = Planetarium.GetUniversalTime();
            Vector3d h1 = o1.GetOrbitNormal().normalized, h2 = o2.GetOrbitNormal().normalized;
            double relative = Vector3d.Angle(h1, h2);
            if (relative < 0.01) { c.Result = new JObj().Add("note", "Planes already match (relative inclination " + Math.Round(relative, 3) + "°)."); return; }
            Vector3d line = Vector3d.Cross(h1, h2).normalized;

            // The two crossing points are opposite each other; take whichever comes first unless told otherwise.
            double bestUT = double.MaxValue;
            Vector3d bestDv = Vector3d.zero;
            string which = (c.Args.Str("at") ?? "").ToLowerInvariant();
            double highestRadius = -1;
            double lead = EarliestLead(c, now, 30.0, out bool _);   // FORK: R4-272 (r4) -- the crossing at or after ut / in_seconds / min_lead_s
            foreach (double sign in new[] { 1.0, -1.0 })
            {
                double ta = o1.GetTrueAnomalyOfZupVector(line * sign);
                double ut = o1.GetUTforTrueAnomaly(ta, o1.period);
                ut = StepTo(ut, now + lead, o1.period);
                Vector3d pos = o1.getRelativePositionAtUT(ut), vel = o1.getOrbitalVelocityAtUT(ut);
                // Rotate the velocity about the position vector; pick the sense that lines the planes up.
                Vector3d a = QuaternionD.AngleAxis(relative, pos.normalized) * vel;
                Vector3d b = QuaternionD.AngleAxis(-relative, pos.normalized) * vel;
                Vector3d rotated = Vector3d.Angle(Vector3d.Cross(pos, a), h2 * Vector3d.Dot(Vector3d.Cross(pos, vel), h1)) < Vector3d.Angle(Vector3d.Cross(pos, b), h2 * Vector3d.Dot(Vector3d.Cross(pos, vel), h1)) ? a : b;
                Vector3d dv = (rotated - vel).xzy;
                bool take;
                if (which == "highest" || which == "cheapest") { take = pos.magnitude > highestRadius; if (take) highestRadius = pos.magnitude; }
                else take = ut < bestUT;
                if (take) { bestUT = ut; bestDv = dv; }
            }
            ClearNodes(solver);
            ManeuverNode node = solver.AddManeuverNode(bestUT);
            node.DeltaV = OrbitMath.ToNode(o1, bestUT, bestDv);
            solver.UpdateFlightPlan();
            host.Note("planned plane match: " + Math.Round(node.DeltaV.magnitude, 1) + " m/s");
            c.Result = new JObj().Add("relative_inclination_deg", Math.Round(relative, 3)).Add("nodes", NavApi.Nodes(v));
        }

        /// <summary>
        /// FORK: R4-292 (r4) -- approach: the last kilometre or two on the main engine. After match_velocity a craft waits 1-2 km from the
        /// target, and docking on thrusters from there ran a test craft dry 609 m short (608 m off the port's axis: the pull between two
        /// orbits that far apart held off for twenty minutes) where a hand-flown main-engine approach to 209 m left all 200 units for the
        /// dock. Two burns: the first sends the craft to a point distance_m (default 150) out on the axis of the target port a docking would
        /// use (the targeted port, else the one facing this craft; no port read: on the line toward this craft), arriving after time_s
        /// (default a quarter of the gap in seconds, at least 60 and at most 15 % of an orbit); the second, at arrival, matches the target's
        /// velocity. The first is solved on the two orbits (Newton's method on the arrival point, the game's own orbit prediction), so the
        /// pull between them is in it. The path's closest pass to the target is checked.
        /// </summary>
        static void Approach(Call c, Vessel v)
        {
            PatchedConicSolver solver = Solver(v);
            ITargetable targeted = v.targetObject;
            if (targeted == null) throw new ApiException("Set a target first (ksp_vessels action=target): the craft, or its docking port, to approach.");
            Vessel target = targeted.GetVessel();
            Orbit o1 = v.orbit, o2 = targeted.GetOrbit();
            if (o2 == null || o2.referenceBody != o1.referenceBody) throw new ApiException("The target must orbit the same body as your vessel.");
            if (o1.eccentricity >= 1.0 || o2.eccentricity >= 1.0) throw new ApiException("Both orbits must be closed.");
            CelestialBody body = o1.referenceBody;
            double now = Planetarium.GetUniversalTime();
            double t0 = now + EarliestLead(c, now, 60.0, out bool _);
            Vector3d rc0 = o1.getRelativePositionAtUT(t0), vc0 = o1.getOrbitalVelocityAtUT(t0);
            Vector3d rt0 = o2.getRelativePositionAtUT(t0), vt0 = o2.getOrbitalVelocityAtUT(t0);
            double gap0 = (rc0 - rt0).magnitude;
            if (gap0 > 20000)
                throw new ApiException("The target is " + Math.Round(gap0 / 1000.0, 1) + " km away at the burn: approach is for the last few kilometres. Rendezvous first (ksp_plan rendezvous, then match_velocity).");
            double dist = OrbitMath.Clamp(c.Args.Num("distance_m", 150), 20, 2000);
            if (gap0 < dist + 20)
                throw new ApiException("The target is " + Math.Round(gap0) + " m away, within distance_m " + Math.Round(dist) + " + 20 m: dock from here (ksp_dock action=dock), or give a smaller distance_m.");

            // where to stop: on the port's axis (orbit axes are the world's with y and z swapped)
            ModuleDockingNode mine = null;
            // FORK: R4-426 (r5) -- target_port: the port to arrive in front of, named. Before, only the targeted port or the one
            // facing this craft most squarely could be the aim, and nothing could target a port: a station's far port could not be chosen.
            string portWanted = c.Args.Str("target_port");
            ITargetable aimAt = targeted;
            if (!string.IsNullOrEmpty(portWanted))
            {
                if (target == null) throw new ApiException("target_port names a docking port of the target craft: the target is not a craft.");
                if (!c.Args.Bool("on_axis", true)) throw new ApiException("target_port and on_axis=false contradict each other: a named port is approached on its axis.");
                aimAt = DockApi.NamedPort(target, portWanted, true);
            }
            ModuleDockingNode port = target != null && c.Args.Bool("on_axis", true) ? DockApi.ApproachPort(v, target, aimAt, out mine) : null;
            if (!string.IsNullOrEmpty(portWanted) && port != null && mine == null)
                throw new ApiException("No free docking port of this craft fits " + DockApi.PortName(port) + " of " + target.GetDisplayName() + " (size or type): the approach would end in front of a port this craft cannot dock to. ksp_dock action=ports lists both craft's ports.");
            Vector3d aimDir;
            string aimWords;
            if (port != null)
            {
                aimDir = ((Vector3d)port.nodeTransform.forward).xzy.normalized;
                aimWords = Math.Round(dist) + " m out on the axis of " + DockApi.PortName(port) + " of " + target.GetDisplayName() + " (the port a docking would use"
                    + (mine != null ? ", with this craft's " + DockApi.PortName(mine) : "") + ")";
            }
            else
            {
                aimDir = (rc0 - rt0).normalized;
                aimWords = Math.Round(dist) + " m from " + (target != null ? target.GetDisplayName() : targeted.GetName()) + " on this craft's side"
                    + (c.Args.Bool("on_axis", true) ? " (no docking port read: the target is not loaded, or none is free and matching; target a port, or plan again within the game's loading range, about 2.5 km)" : " (on_axis=false)");
            }

            double period = Math.Min(o1.period, o2.period);
            double tof = c.Args.Has("time_s") ? OrbitMath.Clamp(c.Args.Num("time_s"), 30, 0.5 * period) : OrbitMath.Clamp(gap0 / 4.0, 60, 0.15 * period);
            double t1 = t0 + tof;
            Vector3d goal = o2.getRelativePositionAtUT(t1) + aimDir * dist;
            var probe = new Orbit();
            Func<Vector3d, Vector3d> arrive = d =>
            {
                probe.UpdateFromStateVectors(rc0, vc0 + d, body, t0);
                return probe.getRelativePositionAtUT(t1);
            };
            // first guess: the straight line, the relative speed it has now taken off; then Newton on the arrival point
            Vector3d dv = (aimDir * dist - (rc0 - rt0)) / tof - (vc0 - vt0);
            Vector3d miss = arrive(dv) - goal;
            for (int it = 0; it < 15 && miss.magnitude > 0.2; it++)
            {
                const double h = 0.01;
                Vector3d jx = (arrive(dv + new Vector3d(h, 0, 0)) - goal - miss) / h;
                Vector3d jy = (arrive(dv + new Vector3d(0, h, 0)) - goal - miss) / h;
                Vector3d jz = (arrive(dv + new Vector3d(0, 0, h)) - goal - miss) / h;
                Vector3d step = Solve3(jx, jy, jz, -miss);
                if (double.IsNaN(step.x) || step.magnitude > 100) break;
                dv += step;
                miss = arrive(dv) - goal;
            }
            if (miss.magnitude > 5)
                throw new ApiException("No approach path found: the best arrives " + Math.Round(miss.magnitude) + " m from the point " + aimWords + " after " + Math.Round(tof) + " s. Try another time_s.");

            // the path's closest pass to the target before arrival
            probe.UpdateFromStateVectors(rc0, vc0 + dv, body, t0);
            double nearest = double.MaxValue, nearestIn = 0;
            for (int i = 0; i <= 60; i++)
            {
                double ut = t0 + tof * i / 60.0;
                double d = (probe.getRelativePositionAtUT(ut) - o2.getRelativePositionAtUT(ut)).magnitude;
                if (d < nearest) { nearest = d; nearestIn = ut - now; }
            }
            double clear = Math.Max(30.0, 0.5 * dist);
            bool through = nearest < clear - 1.0 && nearestIn < t1 - now - 1.0;
            if (through && !c.Args.Bool("keep", false))
                throw new ApiException("The straight way to the point " + aimWords + " passes " + Math.Round(nearest) + " m from the target (" + Math.Round(nearestIn) + " s after the first burn): the port faces away from this craft."
                    + " Approach on this side first (on_axis=false), and ksp_dock then flies round to the port; or target another port. keep=true plans it anyway.");
            Vector3d vArrive = probe.getOrbitalVelocityAtUT(t1), vTargetThen = o2.getOrbitalVelocityAtUT(t1);
            Vector3d dv2 = vTargetThen - vArrive;

            ClearNodes(solver);
            ManeuverNode n1 = solver.AddManeuverNode(t0);
            n1.DeltaV = OrbitMath.ToNode(o1, t0, dv.xzy);
            solver.UpdateFlightPlan();
            Orbit after1 = n1.nextPatch ?? probe;
            ManeuverNode n2 = solver.AddManeuverNode(t1);
            n2.DeltaV = OrbitMath.ToNode(after1, t1, dv2.xzy);
            solver.UpdateFlightPlan();
            double total = dv.magnitude + dv2.magnitude;
            host.Note("planned an approach to " + aimWords + ": " + Math.Round(dv.magnitude, 2) + " + " + Math.Round(dv2.magnitude, 2) + " m/s");
            var res = new JObj().Add("burns", 2).Add("aim", aimWords).Add("distance_m", Math.Round(dist)).Add("gap_at_burn_m", Math.Round(gap0))
                .Add("burn_in_s", Math.Round(t0 - now)).Add("time_s", Math.Round(tof)).Add("arrive_in_s", Math.Round(t1 - now))
                .Add("dv_first", OrbitMath.DvRound(dv.magnitude)).Add("dv_second", OrbitMath.DvRound(dv2.magnitude)).Add("dv_total", OrbitMath.DvRound(total))
                .Add("closing_speed_m_s", Math.Round((dv + (vc0 - vt0)).magnitude, 2))
                .Add("arrival_miss_m", Math.Round(miss.magnitude, 1))
                .Add("path_nearest_target_m", Math.Round(nearest)).Add("miss_if_off_0_01_m_s", Math.Round(0.01 * tof, 1));
            if (through) res.Add("warning", "the path passes " + Math.Round(nearest) + " m from the target (kept as asked)");
            res.Add("nodes", NavApi.Nodes(v));
            res.Add("next_step", "execute_node (the first burn, main engine), then execute_node at arrival (the second: the craft stops about " + Math.Round(dist)
                + " m from the port), then ksp_dock action=dock at once (two orbits a hundred metres apart pull apart again within minutes).");
            c.Result = res;
        }

        /// <summary>FORK: R4-292 (r4) -- x with a·x.x + b·x.y + c·x.z = r (columns a, b, c), by Cramer's rule; NaN when singular.</summary>
        static Vector3d Solve3(Vector3d a, Vector3d b, Vector3d c, Vector3d r)
        {
            double det = Vector3d.Dot(a, Vector3d.Cross(b, c));
            if (Math.Abs(det) < 1e-12) return new Vector3d(double.NaN, double.NaN, double.NaN);
            return new Vector3d(Vector3d.Dot(r, Vector3d.Cross(b, c)) / det, Vector3d.Dot(a, Vector3d.Cross(r, c)) / det, Vector3d.Dot(a, Vector3d.Cross(b, r)) / det);
        }

        static void MatchVelocity(Call c, Vessel v)
        {
            PatchedConicSolver solver = Solver(v);
            ITargetable target = v.targetObject;
            if (target == null) throw new ApiException("Set a target first (set_target).");
            Orbit o1 = v.orbit, o2 = target.GetOrbit();
            if (o2 == null || o2.referenceBody != o1.referenceBody) throw new ApiException("The target must orbit the same body as your vessel.");
            double now = Planetarium.GetUniversalTime();
            double span = o1.eccentricity < 1.0 ? o1.period : 6 * 3600.0;
            double miss = OrbitMath.ClosestApproach(o1, o2, now + 5, span, out double ut);
            if (c.Args.Has("in_seconds")) ut = now + c.Args.Num("in_seconds");
            else if (c.Args.Has("ut")) ut = c.Args.Num("ut");   // FORK: R4-272 (r4) -- was ignored
            // FORK: R4-271 (r4) follow-up -- the target's velocity matched at a point beside it is not the target's orbit: a craft 86 m
            // below or above it is on a period 3 x 86 / r longer or shorter and drifts about 6 pi x 86 m along the track per orbit (a
            // test: a match at 105 m left 108 m, 274 m 13 min later, the two apoapses 0.6 km apart). Close in (2 km, or same_period=true)
            // the burn gives the target's period instead: the target's direction at the speed the target's semi-major axis gives at
            // the craft's height (vis-viva), so the craft then circles the target (about the height gap across, twice that along the
            // track) and stays near it. same_period=false: the plain match.
            Vector3d rc = o1.getRelativePositionAtUT(ut), rt = o2.getRelativePositionAtUT(ut);
            Vector3d vc = o1.getOrbitalVelocityAtUT(ut), vt = o2.getOrbitalVelocityAtUT(ut);
            double mu = o1.referenceBody.gravParameter;
            double gap = (rc - rt).magnitude;
            double heightGap = rc.magnitude - rt.magnitude;
            Vector3d want = vt;
            double speedNeeded2 = o2.eccentricity < 1.0 ? mu * (2.0 / rc.magnitude - 1.0 / o2.semiMajorAxis) : double.NaN;
            bool samePeriod = c.Args.Bool("same_period", gap < 2000) && speedNeeded2 > 0;
            if (samePeriod) want = vt.normalized * Math.Sqrt(speedNeeded2);
            Vector3d dv = (want - vc).xzy;
            ClearNodes(solver);
            ManeuverNode node = solver.AddManeuverNode(ut);
            node.DeltaV = OrbitMath.ToNode(o1, ut, dv);
            solver.UpdateFlightPlan();
            host.Note("planned velocity match: " + Math.Round(node.DeltaV.magnitude, 1) + " m/s");
            var result = new JObj().Add("closest_approach_m", Math.Round(miss)).Add("nodes", NavApi.Nodes(v));
            // (the drift a plain match leaves: the period that the target's speed gives at the craft's height, against the target's)
            if (o2.eccentricity < 1.0)
            {
                double aPlain = 1.0 / (2.0 / rc.magnitude - vt.sqrMagnitude / mu);
                double driftPerOrbit = aPlain > 0 ? vt.magnitude * Math.Abs(2.0 * Math.PI * Math.Sqrt(aPlain * aPlain * aPlain / mu) - o2.period) : double.NaN;
                var drift = new JObj().Add("distance_at_burn_m", Math.Round(gap)).Add("height_gap_m", Math.Round(heightGap))
                    .Add("same_period", samePeriod)
                    .Add("plain_match_drift_m_per_orbit", double.IsNaN(driftPerOrbit) ? (object)null : Math.Round(driftPerOrbit));
                if (samePeriod)
                    drift.Add("relative_speed_after_m_s", OrbitMath.DvRound((want - vt).magnitude))
                        .Add("note", "matched to the target's period, not its exact velocity: over an orbit the craft circles a point beside the target, up to about "
                            + Math.Round(Math.Abs(heightGap)) + " m above and below its height and " + Math.Round(2 * Math.Abs(heightGap)) + " m along the track, instead of drifting about "
                            + (double.IsNaN(driftPerOrbit) ? "away" : Math.Round(driftPerOrbit) + " m per orbit") + "; same_period=false for the plain match");
                result.Add("drift", drift);
            }
            c.Result = result;
        }
    }
}
