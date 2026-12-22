using System;
using System.Collections;
using System.Collections.Generic;
using Contracts;
using UnityEngine;

namespace AIBridge.Api
{
    /// <summary>
    /// FORK: R4-314 (r4) -- before a long time jump, what the jump will do by itself: every active contract whose deadline falls inside
    /// it (each game checks deadlines on its own clock, and under LunaMultiplayer a contract failed in the jumper's game is failed for
    /// everyone), and every craft not on the ground whose path, left alone, enters the air, meets the ground, leaves its world's sphere
    /// of influence or enters a moon's inside it, uncrewed craft too (KSP destroys a craft on rails in the air or the ground, and the
    /// server then removes it for everyone; the keeper's safety alarms watch only crewed craft nobody flies, 30 days ahead). Nothing
    /// changes in the game. The path is the craft's present orbit (no burns): the air and the ground as the safety alarms find them
    /// (Multiplayer.DownTo, WarpWatch.ImpactUT), a sphere of influence by its radius on the way out, a moon by sampling where the
    /// craft's height range meets the moon's.
    /// </summary>
    public static class WarpCheck
    {
        const int MaxSamples = 50000;

        public static void Register(BridgeHost host)
        {
            Rpc.Async("warp_check", "Before a long time jump: what the jump does by itself. Active contracts whose deadline falls before the end (they fail; under LunaMultiplayer for everyone), and every craft not landed whose present path (no burns) enters the air, meets the ground, leaves its world's sphere of influence or enters a moon's before the end, uncrewed too. Changes nothing. params: {ut | seconds | days: the jump's end, debris: bool (false: debris only counted)}", Check);
        }

        static IEnumerator Check(Call c)
        {
            Args a = c.Args;
            double now = Planetarium.GetUniversalTime();
            double day = KSPUtil.dateTimeFormatter != null ? KSPUtil.dateTimeFormatter.Day : 21600;
            double to;
            if (a.Has("ut")) to = a.Num("ut");
            else if (a.Has("seconds")) to = now + a.Num("seconds");
            else if (a.Has("days")) to = now + a.Num("days") * day;
            else throw new ApiException("Say where the jump ends: ut, seconds or days.");
            if (!(to > now)) throw new ApiException("The jump's end (UT " + Math.Round(to) + ") is not after now (UT " + Math.Round(now) + ").");
            bool withDebris = a.Bool("debris", false);
            var r = new JObj().Add("now_ut", Math.Round(now, 1)).Add("to_ut", Math.Round(to, 1)).Add("span_s", Math.Round(to - now)).Add("span_days", Math.Round((to - now) / day, 2));

            // contracts
            var failing = new List<object>();
            int active = 0;
            if (ContractSystem.Instance != null && ContractSystem.Instance.Contracts != null)
                foreach (Contract k in ContractSystem.Instance.Contracts)
                {
                    if (k == null || k.ContractState != Contract.State.Active) continue;
                    active++;
                    if (k.DateDeadline <= 0 || k.DateDeadline > to) continue;
                    failing.Add(new JObj().Add("id", k.ContractGuid.ToString("N").Substring(0, 8)).Add("title", k.Title)
                        .Add("deadline_ut", Math.Round(k.DateDeadline)).Add("days_into_jump", Math.Round((k.DateDeadline - now) / day, 2))
                        .Add("note", k.DateDeadline <= now ? "the deadline has passed already: it fails at the next check" : "fails during the jump"));
                }
            r.Add("contracts_active", ContractSystem.Instance != null ? (object)active : "no contract system in this game (not a career)").Add("contracts_failing", failing);
            yield return null;

            // craft
            var events = new List<object>();
            var lowPasses = new List<object>();   // FORK: R4-314 follow-up (r4) -- not met so far, not looked at to the end
            int looked = 0, ground = 0, debris = 0, other = 0;
            Vessel[] all = FlightGlobals.Vessels != null ? FlightGlobals.Vessels.ToArray() : new Vessel[0];
            foreach (Vessel v in all)
            {
                if (v == null || v.orbit == null || v.mainBody == null || v.state == Vessel.State.DEAD) continue;
                if (v.vesselType == VesselType.SpaceObject || v.vesselType == VesselType.Flag || v.vesselType == VesselType.Unknown) { other++; continue; }
                if (v.LandedOrSplashed || v.situation == Vessel.Situations.PRELAUNCH || v.situation == Vessel.Situations.LANDED || v.situation == Vessel.Situations.SPLASHED) { ground++; continue; }
                if (v.vesselType == VesselType.Debris && !withDebris) { debris++; continue; }
                looked++;
                // FORK: R4-314 follow-up (r4) -- the ground under a low orbit over an airless world, looked up along the whole jump in
                // slices of 5,000 steps a frame (a slice takes about 0.2 s; one 40,000-step look froze the game 1.5 s and covered
                // 2.65 of 11.6 days of an 8.3 x 26.5 km Mun orbit), 400,000 steps at most
                double groundHit = double.NaN, groundChecked = double.NaN;
                CelestialBody gb = v.orbit.referenceBody;
                if (gb != null && !gb.atmosphere && gb.hasSolidSurface && v.orbit.PeR <= gb.Radius + Pilot.WarpWatch.MaxTerrain(gb) + 50)
                {
                    groundChecked = now;
                    for (int slice = 0; slice < 80; slice++)
                    {
                        double reached = to, h = double.NaN;
                        try { h = Pilot.WarpWatch.ImpactUT(v.orbit, groundChecked, to, 5000, out double _, out double _, out double _, out reached); } catch (Exception) { break; }
                        if (!double.IsNaN(h)) { groundHit = h; groundChecked = h; break; }
                        groundChecked = reached;
                        if (reached >= to) break;
                        yield return null;
                        if (v == null || v.orbit == null || v.state == Vessel.State.DEAD) break;
                    }
                }
                JObj e = null;
                try { e = Look(v, now, to, day, groundHit, groundChecked); }
                catch (Exception ex) { e = Entry(v, now, day).Add("event", "not checked: " + ex.Message); }
                if (e != null && e.Contains("low_pass")) lowPasses.Add(e);
                else if (e != null) events.Add(e);
                yield return null;
            }
            events.Sort((x, y) => Num(x, "at_ut").CompareTo(Num(y, "at_ut")));
            r.Add("craft_looked_at", looked).Add("craft_events", events)
             .Add("not_looked_at", "on the ground " + ground + ", debris " + debris + (withDebris ? "" : " (debris=true looks at them too)") + ", asteroids, comets and flags " + other);
            if (lowPasses.Count > 0) r.Add("craft_low_passes", lowPasses);
            r.Add("verdict", failing.Count == 0 && events.Count == 0
                ? "nothing happens by itself before UT " + Math.Round(to) + ": no active contract's deadline and no craft's path event"
                : failing.Count + " contract" + (failing.Count == 1 ? "" : "s") + " fail" + (failing.Count == 1 ? "s" : "") + " and " + events.Count + " craft " + (events.Count == 1 ? "has" : "have") + " a path event before UT " + Math.Round(to)
                  + ": deal with them first (a burn, a landing, a recovery), or accept them");
            r.Add("note", "Paths are the present orbits with no burns; a craft that changes its orbit (a program, a player) needs a new check. Moon encounters are found by sampling (sample_s per craft): a very short pass between samples can be missed." + (lowPasses.Count > 0 ? " craft_low_passes: low orbits over an airless world whose ground was looked up only part of the jump (no contact found there); not path events." : ""));
            c.Result = r;
        }

        static double Num(object o, string key) => o is JObj j && j[key] is double d ? d : double.MaxValue;

        static JObj Entry(Vessel v, double now, double day)
        {
            int crew = v.loaded ? v.GetCrewCount() : v.protoVessel != null ? v.protoVessel.GetVesselCrew().Count : 0;
            var e = new JObj().Add("craft", v.GetDisplayName()).Add("id", v.persistentId).Add("type", v.vesselType.ToString()).Add("crew", crew).Add("body", Places.Name(v.mainBody));
            string owner = null;
            try { owner = Multiplayer.ControlOwner(v); } catch (Exception) { }
            if (owner != null) e.Add("flown_by", owner);
            return e;
        }

        /// <summary>The craft's first path event in [now, to] on its present orbit, or null.</summary>
        static JObj Look(Vessel v, double now, double to, double day, double groundHit, double groundChecked)
        {
            Orbit o = v.orbit;
            CelestialBody b = o.referenceBody;
            double rNow = o.getRelativePositionAtUT(now).magnitude;
            if (b.atmosphere && rNow <= b.Radius + b.atmosphereDepth)
                return Entry(v, now, day).Add("event", "in " + Places.Name(b) + "'s air now").Add("at_ut", Math.Round(now)).Add("days_into_jump", 0).Add("orbit", Shape(o, now));
            double end = to;
            string endWhat = null;
            // leaving the sphere of influence (not the Sun's)
            if (b.referenceBody != null && b != b.referenceBody && !double.IsInfinity(b.sphereOfInfluence) && (o.eccentricity >= 1 || o.ApR > b.sphereOfInfluence))
            {
                double outT = UpTo(o, b.sphereOfInfluence, now, to);
                if (!double.IsNaN(outT)) { end = outT; endWhat = "leaves " + Places.Name(b) + "'s sphere of influence"; }
            }
            // the air or the ground first
            double hit = double.NaN;
            string hitWhat, lowPass = null;
            if (b.atmosphere)
            {
                hit = Multiplayer.DownToUT(o, b.Radius + b.atmosphereDepth, now, end);
                hitWhat = "enters " + Places.Name(b) + "'s air";
            }
            else
            {
                // FORK: R4-314 follow-up (r4) -- the ground looked up along the whole jump (up to 400,000 steps); where even those run
                // out, a low pass that has not met the ground so far is said as such. Before, 3,000 steps (a few orbits) ran out and
                // the fallback "the path dips below the highest ground's radius" was reported as "meets the ground": a Mun probe at
                // 8.3 x 26.5 km (the Mun's highest ground about 7 km; its terrain ceiling above 8.3) read "meets the ground in 0.03 d"
                // and survived a 60,895 s jump.
                // (looked up by the caller over several frames; NaN groundChecked: the orbit never comes down to the highest ground)
                hit = groundHit;
                double checkedTo = double.IsNaN(groundChecked) ? end : groundChecked;
                hitWhat = "meets the ground on " + Places.Name(b);
                if (double.IsNaN(hit) && checkedTo < end && o.PeR < b.Radius + Pilot.WarpWatch.MaxTerrain(b))
                    lowPass = "passes as low as " + Math.Round(o.PeA / 1000.0, 1) + " km over " + Places.Name(b) + "'s ground (its highest ground can reach "
                              + Math.Round(Pilot.WarpWatch.MaxTerrain(b) / 1000.0, 1) + " km): no contact found in the first " + Math.Round((checkedTo - now) / day, 2) + " d of " + Math.Round((end - now) / day, 2)
                              + " d looked at; the rest not checked";
            }
            if (!double.IsNaN(hit) && hit <= end) { end = hit; endWhat = hitWhat; }
            // a moon's sphere of influence on the way
            double step = double.NaN;
            if (b.orbitingBodies != null)
                foreach (CelestialBody m in b.orbitingBodies)
                {
                    if (m == null || m.orbit == null) continue;
                    double hiR = o.eccentricity >= 1 ? double.MaxValue : o.ApR;
                    if (hiR < m.orbit.PeR - m.sphereOfInfluence || o.PeR > m.orbit.ApR + m.sphereOfInfluence) continue;   // the heights never meet
                    double s = Math.Max(10.0, Math.Min(600.0, Math.Min(o.eccentricity < 1 ? o.period : 1e9, m.orbit.period) / 360.0));
                    if ((end - now) / s > MaxSamples) s = (end - now) / MaxSamples;
                    double inT = Encounter(o, m, now, end, s);
                    if (!double.IsNaN(inT) && inT < end) { end = inT; endWhat = "enters " + Places.Name(m) + "'s sphere of influence"; step = s; }
                }
            // the game's own patch end, when it has worked one out
            if (endWhat == null && o.patchEndTransition != Orbit.PatchTransitionType.FINAL && o.patchEndTransition != Orbit.PatchTransitionType.INITIAL && o.EndUT > now && o.EndUT <= to)
            {
                end = o.EndUT;
                endWhat = "its orbit ends (" + o.patchEndTransition + ", by the game's own path)";
            }
            if (endWhat == null) return lowPass != null ? Entry(v, now, day).Add("low_pass", lowPass).Add("orbit", Shape(o, now)) : null;
            JObj e = Entry(v, now, day).Add("event", endWhat).Add("at_ut", Math.Round(end)).Add("days_into_jump", Math.Round((end - now) / day, 2)).Add("orbit", Shape(o, now));
            if (!double.IsNaN(step)) e.Add("sample_s", Math.Round(step));
            return e;
        }

        static string Shape(Orbit o, double now)
        {
            CelestialBody b = o.referenceBody;
            return "now " + Math.Round((o.getRelativePositionAtUT(now).magnitude - b.Radius) / 1000.0, 1) + " km up, periapsis " + Math.Round(o.PeA / 1000.0, 1) + " km"
                + (o.eccentricity < 1 ? ", apoapsis " + Math.Round(o.ApA / 1000.0, 1) + " km" : ", open (escaping)");
        }

        /// <summary>The first UT in [from, to] at which the orbit climbs to radius r (NaN: not before to).</summary>
        static double UpTo(Orbit o, double r, double from, double to)
        {
            if (o.getRelativePositionAtUT(from).magnitude >= r) return from;
            double obt = o.getObtAtUT(from), ap;
            if (o.eccentricity < 1)
            {
                double p = o.period;
                obt = ((obt % p) + p) % p;
                ap = obt <= p / 2 ? from + (p / 2 - obt) : from + (p - obt) + p / 2;   // the next apoapsis
                if (obt > p / 2) from += p - obt;                                       // (on the way in: from the next periapsis)
            }
            else
            {
                // (an open orbit climbs for good after its periapsis: double the time until it is out)
                double hi = from + 1;
                for (int n = 0; n < 80 && o.getRelativePositionAtUT(hi).magnitude < r; n++) hi = from + (hi - from) * 2;
                ap = hi;
            }
            if (from > to) return double.NaN;
            if (o.getRelativePositionAtUT(ap).magnitude < r) return double.NaN;
            double lo = from, h = ap;
            for (int n = 0; n < 60; n++)
            {
                double mid = (lo + h) / 2.0;
                if (o.getRelativePositionAtUT(mid).magnitude < r) lo = mid; else h = mid;
            }
            return h <= to ? h : double.NaN;
        }

        /// <summary>The first UT in [from, to] at which the craft is inside moon m's sphere of influence, sampled every step s and then
        /// halved between the last sample outside and the first inside (NaN: not found).</summary>
        static double Encounter(Orbit o, CelestialBody m, double from, double to, double s)
        {
            double soi = m.sphereOfInfluence;
            double prev = from;
            for (double t = from; t <= to; t += s)
            {
                if ((o.getRelativePositionAtUT(t) - m.orbit.getRelativePositionAtUT(t)).magnitude < soi)
                {
                    if (t == from) return from;
                    double lo = prev, hi = t;
                    for (int n = 0; n < 40; n++)
                    {
                        double mid = (lo + hi) / 2.0;
                        if ((o.getRelativePositionAtUT(mid) - m.orbit.getRelativePositionAtUT(mid)).magnitude < soi) hi = mid; else lo = mid;
                    }
                    return hi;
                }
                prev = t;
            }
            return double.NaN;
        }
    }
}
