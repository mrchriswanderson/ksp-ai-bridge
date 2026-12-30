using System;
using System.Collections;
using System.Collections.Generic;
using AIBridge.Pilot;
using UnityEngine;

namespace AIBridge.Api
{
    /// <summary>Navigation: autopilot programs, maneuver nodes, time warp, waiting, bodies, targets and vessel switching.</summary>
    public static class NavApi
    {
        static BridgeHost host;

        public static void Register(BridgeHost h)
        {
            host = h;
            Rpc.Sync("ascent", "Fly from the ground to a circular orbit. params: {altitude_km, inclination, turn_start_speed, turn_end_altitude_km, turn_shape, max_q_kpa, max_aoa, warp, fairing}", Ascent);
            Rpc.Sync("execute_node", "Fly the next maneuver node. params: {warp, autostage, tolerance}", ExecuteNode);
            Rpc.Sync("land", "Land: powered descent on airless bodies (optionally at a chosen spot), heat shield and parachutes (with engine assist) where there is air. params: {lat, lon | target | place | heading, distance_m, offset_m, clearance_m, touchdown_speed, safety_factor, warp, autostage, periapsis_km, stage, chutes, engines, deorbit, science_on_touch: [experiment, ...] run at the first ground contact, flat_within_m (250), max_slope_deg: airless, aimed: the aim moved to ground the craft can stand on}", Land);
            Rpc.Sync("abort_program", "Stop the running autopilot program and cut the throttle.", a => { Autopilot.I.Release("aborted by the AI", true); return Autopilot.I.Status(); });

            Rpc.Sync("nodes", "List maneuver nodes and the trajectory each one leads to.", a => Nodes(FlightApi.Active())).AlwaysAllowed = true;
            Rpc.Sync("add_node", "Create a maneuver node. params: {at: apoapsis|periapsis, in_seconds, ut, prograde, normal, radial}", AddNode);
            Rpc.Sync("edit_node", "Change a maneuver node. params: {index, prograde, normal, radial, ut, in_seconds, shift_seconds, add_prograde, add_normal, add_radial}", EditNode);
            Rpc.Sync("remove_nodes", "Delete maneuver nodes. params: {index} (omit for all)", RemoveNodes);

            Rpc.Async("wait", "Block until something happens. params: {timeout_s, until: {...}, stop_on_event, stop_on_contract (default: true without an until, false with one), watch: [names of values sampled through the wait and given back as series], every_s}", Wait).AlwaysAllowed = true;
            Rpc.Async("warp", "Time warp. params: {to: apoapsis|periapsis|node|soi, seconds, ut, lead_s, rate, timeout_s, into_atmosphere (a warp stops 180 s before an atmosphere entry unless true), air_lead_s (that lead, 10 to 900), charge_stop (default true: ends before the battery runs down), anyway (warp although a crewed craft on the ground is still moving after its unpack)}", WarpCmd)
                // FORK: R4-316 (r4) -- every argument WarpCmd reads (stop_on_event, stop_on_chat: set by a flight plan's warp step); any other is refused
                .Takes("To see what a jump would do without warping: warp_check {ut | seconds | days, debris} (ksp_warp check=true).",
                       "to", "seconds", "ut", "lead_s", "rate", "timeout_s", "into_atmosphere", "air_lead_s", "charge_stop", "stop_on_event", "stop_on_chat", "anyway");   // FORK: R4-336 (r4) -- anyway
            Rpc.Async("set_time", "Set the game's clock straight to a later time, without a warp: craft are held on rails for the moment it takes, as a warp holds them (landed ones stay where they stand, orbiting ones go on along their orbits). Forward only. params: {ut, seconds or hours (on from now), sun: degrees above the horizon at the craft (at the space centre outside flight), rising: true (morning, as given) or false (evening)}. On a world whose day is long (Venus's 117 days) the sun reached is a few degrees off the one asked for; the result's sun_deg says where it stands.", SetTimeCmd);

            Rpc.Sync("bodies", "Planets and moons with the numbers needed for planning. params: {name}", Bodies).AlwaysAllowed = true;
            // FORK: R4-37 (r4) -- with include_debris also the craft destroyed lately (VesselLosses.cs)
            Rpc.Sync("vessels", "All vessels in the save. params: {include_debris: also debris, flags and the like; the reply is then {vessels, destroyed}: destroyed, the last 10 craft destroyed in this run of the game (name, id, ut, why where known)}", Vessels).AlwaysAllowed = true;
            if (h.GetComponent<VesselLosses>() == null) h.gameObject.AddComponent<VesselLosses>();
            Rpc.Sync("set_target", "Set or clear the navigation target. params: {name: body, vessel name or vessel id ('none' clears), port: a docking port of that vessel (its id or name; the vessel must be within loading range) to target the port itself}", SetTarget);
            Rpc.Async("switch_vessel", "Take control of another vessel. params: {name: vessel name or id from vessels, anyway: switch even while a program flies a craft that is coming down}", SwitchVessel);
        }

        static double R(double v, int digits = 1) => double.IsNaN(v) || double.IsInfinity(v) ? double.NaN : Math.Round(v, digits);

        // ---------------------------------------------------------------- programs

        static object Ascent(Args a)
        {
            Vessel v = FlightApi.Active();
            if (!v.IsControllable) throw new ApiException("The vessel is not controllable (no crew, no powered probe core, or no signal).");
            CelestialBody body = v.mainBody;
            // FORK: R4-56 (r4) -- a craft on the ground lying far from upright is refused (full throttle pushes it along the
            // ground: a Mun lander on its side lost its ascent stage); anyway=true flies it regardless
            if ((v.LandedOrSplashed || v.situation == Vessel.Situations.PRELAUNCH) && !a.Bool("anyway", false))
            {
                double tilt = Vector3d.Angle(Guidance.ThrustAxis(v), (v.CoMD - body.position).normalized);   // FORK: R4-281 (r4) -- the engines' push, not the root part
                if (tilt > 45) throw new ApiException("The craft lies " + Math.Round(tilt) + "° from upright (more than 45°): an ascent would push it along the ground. Nothing was done. Right it first (reaction wheels, ksp_attitude up) or give anyway=true.");
            }
            // FORK: R4-281 (r4) -- engines that push far from the control point's nose: refused (the ascent points the nose)
            if (Guidance.ThrustAgainstNose(v, "the ascent") is string against) throw new ApiException(against);
            double floor = body.atmosphere ? body.atmosphereDepth : 5000;
            var p = new AscentProgram();
            p.TargetAltitude = a.Has("altitude_km") ? a.Num("altitude_km") * 1000.0 : a.Num("altitude_m", body.atmosphere ? body.atmosphereDepth + 10000 : Math.Max(15000, body.Radius * 0.05));
            if (p.TargetAltitude < floor + 1000) throw new ApiException("Target altitude must be above " + Math.Round((floor + 1000) / 1000.0) + " km for " + Places.Name(body) + ".");
            if (p.TargetAltitude > body.sphereOfInfluence - body.Radius) throw new ApiException("Target altitude is outside " + Places.Name(body) + "'s sphere of influence.");
            p.Inclination = a.Num("inclination", 0);
            p.InclinationAsked = a.Has("inclination");   // FORK: R4-199 (r4)
            if (a.Has("turn_start_speed")) p.TurnStartSpeed = Math.Max(5, a.Num("turn_start_speed"));
            if (a.Has("turn_end_altitude_km")) p.TurnEndAltitude = a.Num("turn_end_altitude_km") * 1000.0;
            if (a.Has("turn_shape")) p.TurnShape = OrbitMath.Clamp(a.Num("turn_shape"), 0.2, 1.0);
            if (a.Has("max_q_kpa")) p.MaxQ = a.Num("max_q_kpa");
            if (a.Has("max_aoa")) p.MaxAoA = OrbitMath.Clamp(a.Num("max_aoa"), 1, 30);
            p.UseWarp = a.Bool("warp", true);
            p.JettisonFairing = a.Bool("fairing", true);   // FORK: R4-103 (r4)
            // Asked again for the ascent that is already being flown: carry on rather than start over.
            // (A model that is unsure whether its command took tends to repeat it, and every restart
            // throws away the turn that was in progress.)
            if (Autopilot.I.Program is AscentProgram flying && !flying.Done && Math.Abs(flying.TargetAltitude - p.TargetAltitude) < 500 && Math.Abs(flying.Inclination - p.Inclination) < 0.5)
            {
                JObj same = Autopilot.I.Status();
                same.Add("note", "This ascent is already under way and was left running. Wait for it with wait until program_done.");
                return same;
            }
            p.ReadLimits(a);   // FORK: R4-167 (r4) -- wait_limit_s, time_limit_s
            Autopilot.I.Start(p);
            return Autopilot.I.Status();
        }

        static object ExecuteNode(Args a)
        {
            Vessel v = FlightApi.Active();
            if (v.patchedConicSolver == null || v.patchedConicSolver.maneuverNodes.Count == 0) throw new ApiException("There is no maneuver node. Create one with plan or add_node.");
            if (!v.IsControllable) throw new ApiException("The vessel is not controllable.");
            // FORK: R4-55 (r4) -- the path to the node checked here, so the refusal is the reply (it came one tick after "engaged")
            string path = NodeProgram.PathProblem(v, v.patchedConicSolver.maneuverNodes[0], Planetarium.GetUniversalTime());
            if (path != null) throw new ApiException(path + " Nothing was burned: plan a node before that point.");
            // FORK: R4-281 (r4) -- engines that push far from the control point's nose: refused (the burn points the nose)
            if (Guidance.ThrustAgainstNose(v, "the burn") is string against) throw new ApiException(against);
            // FORK: R4-271 (r4) -- no tolerance given: the program picks it (0.002 m/s for a node under 10 m/s, else 0.02)
            var p = new NodeProgram { UseWarp = a.Bool("warp", true), AutoStage = a.Bool("autostage", true),
                Tolerance = a.Has("tolerance") ? OrbitMath.Clamp(a.Num("tolerance"), 0.001, 5) : double.NaN };
            // FORK: R4-167, R4-168 (r4) -- the limits, and a node whose burn should have started long ago refused in the reply
            p.ReadLimits(a);
            if (a.Has("late_limit_s")) p.LateLimitS = OrbitMath.Clamp(a.Num("late_limit_s"), 0, 3600);
            string late = NodeProgram.LateProblem(v, v.patchedConicSolver.maneuverNodes[0], Planetarium.GetUniversalTime(), p.LateLimitS);
            if (late != null) throw new ApiException(late);
            // FORK: R4-322 (r4) -- the burn a node takes NOW against the one it was made with. The node keeps the orbit it aims at;
            // when the orbit under it changes (a server's forced sync moved the clock and the craft, a burn, a docking), its burn
            // changes too: a Mun transfer planned at 856.9 m/s took 902.4 after a forced sync and gave the Kerbin apoapsis 73 km
            // short and a Mun periapsis of 1,135 km for 187. Grown past 2 m/s and 2 %: refused, nothing burned. (Less than planned
            // is a burn begun before and is not refused.)
            {
                ManeuverNode first = v.patchedConicSolver.maneuverNodes[0];
                double planned = first.DeltaV.magnitude, takes = double.NaN;
                try { takes = first.GetBurnVector(v.orbit).magnitude; } catch (Exception) { }   // not readable: not checked
                if (!double.IsNaN(takes) && takes > planned + Math.Max(2.0, planned * 0.02) && !a.Bool("anyway", false))
                    throw new ApiException("The node now takes " + OrbitMath.DvRound(takes) + " m/s, " + OrbitMath.DvRound(takes - planned) + " more than the " + OrbitMath.DvRound(planned)
                        + " m/s it was made with: the orbit under it changed since it was planned (a server's forced sync or clock jump, a burn, a docking), so flown now it would not give the orbit the plan showed."
                        + " Nothing was burned. Remove the node and plan it again (ksp_node action=remove, then ksp_plan), or give anyway=true to fly it as it is.");
            }
            // FORK: R4-228 (r4) -- a node stacked on the one to fly, said in the reply (the program's flight log says it too)
            string stacked = NodeProgram.StackedText(v);
            Autopilot.I.Start(p);
            JObj status = Autopilot.I.Status();
            if (stacked != null) status.Add("nodes_warning", stacked);
            // FORK: R4-153, R4-107 (r4) test note -- the charge for the warp to the burn, said before it (a 26,000 s warp ran a probe flat)
            if (p.UseWarp)
            {
                string charge = Power.WarpChargeText(v, v.patchedConicSolver.maneuverNodes[0].UT - Planetarium.GetUniversalTime());
                if (charge != null) { status.Add("charge_warning", charge); Autopilot.I.Log.Add("warp to the burn: " + charge); }
            }
            return status;
        }

#if DEV
        /// <summary>Dev probe (R4-322): scale the first node's DeltaV without updating the flight plan; the planned and burn dv now.</summary>
        public static string DevStaleNode(string arg)
        {
            Vessel v = FlightGlobals.ActiveVessel;
            if (v == null || v.patchedConicSolver == null || v.patchedConicSolver.maneuverNodes.Count == 0) return "no node";
            ManeuverNode n = v.patchedConicSolver.maneuverNodes[0];
            if (!string.IsNullOrEmpty(arg)) n.DeltaV = n.DeltaV * double.Parse(arg, System.Globalization.CultureInfo.InvariantCulture);
            return "planned " + n.DeltaV.magnitude.ToString("F2") + ", burn now " + n.GetBurnVector(v.orbit).magnitude.ToString("F2");
        }
#endif

        static object Land(Args a)
        {
            Vessel v = FlightApi.Active();
            // FORK: R4-277 (r4) -- predict for a hop from the ground on an airless world: the spot's ground and its sun, read only
            if (v.LandedOrSplashed && a.Bool("predict", false) && !v.mainBody.atmosphere && v.mainBody.hasSolidSurface && SurfaceApi.HasSpot(a))
                return PredictHop(a, "The craft is on the ground, and predict plans a landing from an orbit.");
            if (v.LandedOrSplashed) throw new ApiException("The vessel is already on the surface.");
            CelestialBody body = v.mainBody;
            if (!body.hasSolidSurface) throw new ApiException(Places.Name(body) + " has no surface to land on.");
            bool warp = a.Bool("warp", true), autostage = a.Bool("autostage", true);
            // FORK: R4-154 (r4) -- science_on_touch: experiments run in the first physics step on the ground
            List<string> touch = a.Strings("science_on_touch");
            // FORK: R4-188 (r4) -- read only; R4-275 -- on an airless world with a spot: the plan an aimed landing would fly now
            if (a.Bool("predict", false)) return !body.atmosphere && SurfaceApi.HasSpot(a) ? PredictAirless(a, v) : PredictLanding(a, v);
            // FORK: R4-281 (r4) -- engines that push far from the control point's nose: refused (the de-orbit burn and the descent point
            // the nose; an inverted lander's de-orbit pushed pro-grade)
            if (Guidance.ThrustAgainstNose(v, "the landing") is string against) throw new ApiException(against);
            object started = body.atmosphere && v.altitude < body.sphereOfInfluence ? LandInAtmosphere(a, v, warp) : LandOnAirless(a, v, warp, autostage);
            if (touch.Count > 0 && Autopilot.I.Program != null)
            {
                string missing = ScienceApi.ArmTouch(v, touch, Autopilot.I.Program);
                if (started is JObj so) so.Add("science_on_touch", "armed: " + string.Join(", ", touch.ToArray()) + " at the first ground contact" + (missing != null ? "; " + missing : ""));
            }
            return started;
        }

        static ManeuverNode ReplaceNodes(Vessel v, double ut, Vector3d worldDv)
        {
            PatchedConicSolver solver = Solver(v);
            while (solver.maneuverNodes.Count > 0) solver.maneuverNodes[0].RemoveSelf();
            return Create(v, ut, OrbitMath.ToNode(v.orbit, ut, worldDv));
        }

        static double DvAvailable(Vessel v)
        {
            // FORK: cs14 -- F12: never read in the middle of the game's delta-v simulation, when it is 0 or partial
            return FlightFixes.DvLeft(v);
        }

        /// <summary>FORK: R4-289 (r4) -- a landing aimed this close (m) to a resting craft is refused unless allow_near names it.</summary>
        const double RefuseNearM = 50;

        static object LandOnAirless(Args a, Vessel v, bool warp, bool autostage)
        {
            if (!v.IsControllable) throw new ApiException("The vessel is not controllable.");
            CelestialBody body = v.mainBody;
            var p = new LandProgram
            {
                TouchdownSpeed = OrbitMath.Clamp(a.Num("touchdown_speed", 1.5), 0.5, 6),
                SafetyFactor = OrbitMath.Clamp(a.Num("safety_factor", 1.2), 1.0, 3.0),
                UseWarp = warp,
                AutoStage = autostage,
                NullDrift = a.Bool("null_drift", true)   // FORK: R4-58 (r4) -- the final hover and straight descent
            };
            JObj plan = null;
            JObj ground = null;   // FORK: R4-152 (r4)
            string nearAim = null;   // FORK: R4-195 (r4)
            double nearRadius = 100;
            if (SurfaceApi.HasSpot(a))
            {
                SurfaceApi.Spot spot = AirlessSpot(a, v, out double besideLat, out double besideLon);   // FORK: R4-275 (r4) -- shared with predict
                // FORK: R4-152 (r4) -- ground this craft can stand on: the slope at the aim against how far the craft can lean, and the
                // aim moved to the nearest flat enough ground within flat_within_m (default 250) before the de-orbit burn is planned
                ground = FlatAim(a, v, body, ref spot, besideLat, besideLon);
                p.HasTarget = true;
                p.TargetLat = spot.Lat;
                p.TargetLon = spot.Lon;
                p.TargetLabel = spot.Label;
                double terrain = Math.Max(0, body.TerrainAltitude(spot.Lat, spot.Lon, true));
                // FORK: R4-195 (r4) -- craft resting near the aim (beside a craft asked for: nearer than half the offset)
                nearRadius = a.Has("target") ? Math.Min(100, 0.5 * OrbitMath.Clamp(a.Num("offset_m", 80), 20, 5000)) : 100;
                nearAim = LandProgram.CraftNear(body, body.GetWorldSurfacePosition(spot.Lat, spot.Lon, terrain), v, nearRadius, out double _);
                // FORK: R4-289 (r4) -- refused, not only said: a lander aimed at a spot with an old lander on it landed ON it (1.7 m/s,
                // 16 m up, three lift-offs) with only the warning below in its reply. allow_near names the craft to land beside anyway.
                double refuseWithin = Math.Min(RefuseNearM, nearRadius);
                Vessel beside = a.Has("target") ? FindVessel(a.Str("target"), body, v) : null;   // FORK: R4-345 (r4) -- the one on this world
                List<string> inTheWay = LandProgram.CraftInTheWay(body, body.GetWorldSurfacePosition(spot.Lat, spot.Lon, terrain), v, refuseWithin, beside, a.Str("allow_near"));
                if (inTheWay.Count > 0)
                    throw new ApiException("Not started: " + string.Join(", ", inTheWay.ToArray()) + (inTheWay.Count > 1 ? " rest" : " rests") + " within " + R(refuseWithin, 0)
                        + " m of the aim, and a lander aimed there can come down on it (one landed on an old lander 16 m from its aim and lifted off three times; "
                        + "another bounced on a wreck for 14 minutes and spent 700 m/s). Aim 100 m or more from it (another lat/lon, or a spot offset), or remove it "
                        + "from the space centre (ksp_vessels terminate). To land there anyway: allow_near=\"<its name>\" (or \"all\"). "
                        + "A landing already flying is stopped with ksp_autopilot action=abort.");
                bool inOrbit = v.orbit.eccentricity < 1.0 && v.orbit.PeA > terrain + 4000;
                if (inOrbit && a.Bool("deorbit", true))
                {
                    LandingPlanner.Deorbit d = LandingPlanner.Plan(v, spot.Lat, spot.Lon, OrbitMath.Clamp(a.Num("clearance_m", 2500), 800, 20000));
                    ReplaceNodes(v, d.UT, d.WorldDv);
                    p.Prelude = new NodeProgram { UseWarp = warp, AutoStage = autostage, Tolerance = 0.05 };
                    p.PlannedArrivalUT = d.ArrivalUT;
                    plan = AirlessPlan(v, d, spot.Lat, spot.Lon, out double descent);   // FORK: R4-275 (r4) -- shared with predict
                    p.EstimateDv = descent;
                }
                else if (!inOrbit) plan = new JObj().Add("note", "Already on the way down: steering for the target with the braking burn only.");
            }
            p.ReadLimits(a);   // FORK: R4-167 (r4) -- wait_limit_s, time_limit_s
            if (p.Prelude != null) p.Prelude.WaitLimitS = p.WaitLimitS;
            Autopilot.I.Start(p);
            JObj status = Autopilot.I.Status();
            if (plan != null) status.Add("plan", plan);
            if (ground != null) status.Add("ground", ground);   // FORK: R4-152 (r4)
            // FORK: R4-195 (r4) -- a wreck of the crew's own craft 16 m from the aim held a lander's legs off the ground: it bounced and hovered
            // for 14 minutes and spent 700 m/s. Said, nothing refused
            if (nearAim != null)
            {
                status.Add("craft_near_aim", "Resting within " + R(nearRadius, 0) + " m of the aim: " + nearAim + ". Their parts can catch the legs and hold the craft off the ground"
                    + " (a lander aimed 16 m from a wreck bounced on it for 14 minutes and spent 700 m/s). Aim 100 m or more from them, or remove them first from the space centre"
                    + " (ksp_vessels terminate; the game does not leave a flight while the flown craft is landing or moving near the ground). To stop the landing in flight: ksp_autopilot action=abort.");
                Autopilot.I.Log.Add("landing: craft within " + R(nearRadius, 0) + " m of the aim: " + nearAim);
            }
            // FORK: R4-146 (r4) -- engines in stages not fired yet when the landing starts: a warning in the reply and a flight event
            // (a flight plan's land step has no reply to read); nothing is refused, since some craft land on a later stage
            string stages = StagesAtLanding(v, autostage, out string stagesEvent);
            if (stages != null)
            {
                status.Add("stages_warning", stages);
                Autopilot.I.Log.Add("landing: " + stagesEvent);
            }
            // FORK: R4-191 (r4) -- too little turning torque with the engine off: a warning in the reply and a flight event; nothing refused
            string turn = TurnWarning(v, out string turnEvent);
            if (turn != null)
            {
                status.Add("turn_warning", turn);
                Autopilot.I.Log.Add("landing: " + turnEvent);
            }
            return status;
        }

        /// <summary>FORK: R4-275 (r4) -- the spot of an aimed airless landing; beside a target vessel: offset from it (besideLat/Lon: the
        /// vessel's own place, NaN otherwise, kept off by the flat-ground search).</summary>
        static SurfaceApi.Spot AirlessSpot(Args a, Vessel v, out double besideLat, out double besideLon)
        {
            SurfaceApi.Spot spot = SurfaceApi.Resolve(a, v);
            besideLat = double.NaN; besideLon = double.NaN;   // FORK: R4-152 (r4) -- the vessel landed beside, kept off by the flat-ground search
            if (a.Has("target"))
            {
                besideLat = spot.Lat; besideLon = spot.Lon;
                // Next to the other vessel, not on top of it.
                SurfaceApi.Spot beside = SurfaceApi.Offset(v.mainBody, spot.Lat, spot.Lon, a.Num("offset_heading", 90), OrbitMath.Clamp(a.Num("offset_m", 80), 20, 5000));
                spot.Lat = beside.Lat;
                spot.Lon = beside.Lon;
                spot.Label = "a spot beside " + spot.Label;
            }
            return spot;
        }

        /// <summary>
        /// FORK: R4-275 (r4) -- the reply's plan for an aimed airless landing, for the landing itself and for predict: the de-orbit burn,
        /// how much of it turns the plane (the node's normal part; the extra over an in-plane burn), how far off the ground track the
        /// spot is at the arrival, how far the ground turns under the orbit in one orbit (about 6 deg from a low Mun orbit) and whether
        /// the spot's latitude is beyond the orbit's inclination (then it never passes under the track, whatever the wait: a crewed Mun
        /// landing found 108.7 m/s after 0, 1 and 4 orbits of waiting, 49 on another plane), the sun's height at the spot at the arrival,
        /// and the delta-v estimate (descent: the braking and final descent part).
        /// </summary>
        static JObj AirlessPlan(Vessel v, LandingPlanner.Deorbit d, double lat, double lon, out double descent)
        {
            CelestialBody body = v.mainBody;
            double now = Planetarium.GetUniversalTime();
            Vector3d nd = OrbitMath.ToNode(v.orbit, d.UT, d.WorldDv);   // (radial, normal, prograde), as the node shows them
            double burn = nd.magnitude, inPlane = Math.Sqrt(nd.x * nd.x + nd.z * nd.z);
            JObj plan = new JObj().Add("deorbit_burn_dv", R(burn, 1)).Add("burn_in_s", R(d.UT - now, 0)).Add("arrives_over_target_in_s", R(d.ArrivalUT - now, 0))
                .Add("approach_altitude_m", R(d.PeriapsisAltitude, 0)).Add("target_terrain_altitude_m", R(d.TerrainAltitude, 0)).Add("predicted_track_miss_m", R(d.MissDistance, 0));
            // FORK: R4-285 (r4) -- the landing flies the last predict's burn when it may, and says so; or why not
            if (d.FromPredict != null) plan.Add("plan_from", d.FromPredict + ": the same burn time and plane turn");
            if (d.PredictNotUsed != null) plan.Add("predict_not_used", "Planned afresh: " + d.PredictNotUsed + ".");
            // the spot against the orbit's plane at the arrival (the ground carried round by then), and the ground's turn in one orbit
            Vector3d r0 = v.orbit.getRelativePositionAtUT(now).xzy, v0 = v.orbit.getOrbitalVelocityAtUT(now).xzy;
            Vector3d normal = Vector3d.Cross(r0, v0).normalized;
            Vector3d spotThen = LandingPlanner.GroundDirectionAfter(body, LandingPlanner.SurfaceDirection(body, lat, lon), d.ArrivalUT - now);
            double offTrack = Math.Asin(Math.Min(1.0, Math.Abs(Vector3d.Dot(spotThen.normalized, normal)))) * body.Radius;
            double turnDeg = body.rotates && body.rotationPeriod != 0 ? 360.0 * v.orbit.period / Math.Abs(body.rotationPeriod) : 0.0;
            // (the inclination against the world's equator: the orbit's own, stock worlds have no axial tilt)
            double inc = v.orbit.inclination > 90 ? 180 - v.orbit.inclination : v.orbit.inclination;
            bool beyond = Math.Abs(lat) > inc + 0.5;
            var plane = new JObj().Add("normal_dv", R(nd.y, 1)).Add("in_plane_dv", R(inPlane, 1)).Add("extra_dv", R(burn - inPlane, 1))
                .Add("spot_off_track_km", R(offTrack / 1000.0, 1)).Add("ground_turn_per_orbit_deg", R(turnDeg, 1))
                .Add("orbit_inclination_deg", R(inc, 1)).Add("spot_lat", R(lat, 2));
            if (burn > 1 && burn - inPlane > 0.2 * burn)
                plane.Add("note", "Turning the plane costs " + R(burn - inPlane, 0) + " of the " + R(burn, 0) + " m/s: the spot is " + R(offTrack / 1000.0, 1) + " km off the ground track at the arrival. "
                    + (beyond ? "Its latitude (" + R(Math.Abs(lat), 1) + " deg) is beyond the orbit's inclination (" + R(inc, 1) + " deg): it never passes under the track, so waiting orbits does not lower this; an orbit inclined at least that much (set at the transfer, or a plane change high up where it is cheaper), or a spot nearer the equator, does."
                              : "The ground turns " + R(turnDeg, 1) + " deg under the orbit each orbit: after a wait the spot can be nearer the track (predict again then); a spot nearer the track costs less."));
            plan.Add("plane_change", plane);
            double sun = SunElevation(body, lat, lon, now, d.ArrivalUT);
            if (!double.IsNaN(sun)) plan.Add("sun_deg_at_arrival", R(sun, 1)).Add("daylight_at_arrival", sun > 0);
            // FORK: R4-261 (r4) follow-up -- calibrated on 79 Mun and 21 Minmus recorded landings: the braking took about 0.92 of
            // the old 1.15 v_c term and the final descent about 1.5 times sqrt(2 g h); the new sum's median is 0.98 of the dv used, and
            // 1.15 times it covered 99 % of the Mun landings and 95 % of Minmus's
            descent = OrbitMath.CircularSpeed(body, body.Radius + d.PeriapsisAltitude) * 1.05 + 1.5 * Math.Sqrt(2 * body.GeeASL * 9.80665 * Math.Max(0, d.PeriapsisAltitude - d.TerrainAltitude));
            double needed = burn + descent;
            double have = DvAvailable(v);
            plan.Add("dv_needed_estimate", R(needed, 0)).Add("dv_with_margin", R(needed * 1.15, 0));
            if (!double.IsNaN(have))
            {
                plan.Add("dv_available", R(have, 0));
                if (have < needed) plan.Add("warning", "This vessel probably does not have the delta-v for the landing.");
                else if (have < needed * 1.15) plan.Add("warning", "Little margin: the delta-v is below 1.15 times the estimate (that covered 95-99 % of recorded landings); a long hover or a go-around may not fit.");
            }
            return plan;
        }

        /// <summary>FORK: R4-277 (r4) -- ksp_land predict for a hop (on the ground, or not in an orbit) on an airless world: no de-orbit
        /// plan, but the spot's ground and the sun there (ksp_terrain's read), so a hop can tell whether it lands by day.</summary>
        static object PredictHop(Args a, string why)
        {
            JObj o = (JObj)SurfaceApi.Terrain(a);
            return o.Add("predict", why + " No de-orbit plan, then: this is the spot's ground and its sun. sunset_in_s (or sunrise_in_s) says whether it is still day when a hop gets there; ksp_terrain with in_s reads the sun at any time ahead. Read only: nothing started.");
        }

        /// <summary>FORK: R4-275 (r4) -- ksp_land predict=true on an airless world with a spot: the plan the aimed landing would fly from
        /// here now (the same spot, flat-ground move and de-orbit planner), with no maneuver node made and nothing started.</summary>
        static object PredictAirless(Args a, Vessel v)
        {
            CelestialBody body = v.mainBody;
            SurfaceApi.Spot spot = AirlessSpot(a, v, out double besideLat, out double besideLon);
            JObj ground = FlatAim(a, v, body, ref spot, besideLat, besideLon, false);
            double terrain = Math.Max(0, body.TerrainAltitude(spot.Lat, spot.Lon, true));
            // FORK: R4-277 (r4) -- not in an orbit (a hop, or coming down): the spot's ground and its sun instead of a refusal
            if (!(v.orbit.eccentricity < 1.0 && v.orbit.PeA > terrain + 4000))
                return PredictHop(a, "predict on " + Places.Name(body) + " plans the de-orbit burn from an orbit: this craft is not in one above the spot's ground (periapsis "
                    + R(v.orbit.PeA, 0) + " m, ground " + R(terrain, 0) + " m). Already coming down, ksp_land steers with the braking burn only.");
            // FORK: R4-285 (r4) -- predict=true: the plan is kept, and a landing started while it holds flies that same burn
            LandingPlanner.Deorbit d = LandingPlanner.Plan(v, spot.Lat, spot.Lon, OrbitMath.Clamp(a.Num("clearance_m", 2500), 800, 20000), true);
            JObj plan = AirlessPlan(v, d, spot.Lat, spot.Lon, out double _);
            return new JObj().Add("body", Places.Name(body)).Add("spot", spot.Label).Add("lat", R(spot.Lat, 4)).Add("lon", R(spot.Lon, 4))
                .Add("plan", plan).Add("ground", ground)
                .Add("note", "Read only: no maneuver node made, nothing started. ksp_land with the same spot and clearance_m (no predict), started while this burn is"
                    + " still 60 s or more ahead and the orbit unchanged, flies this same burn (its plan says plan_from); otherwise it plans afresh and says why (predict_not_used).");
        }

        /// <summary>
        /// FORK: R4-191 (r4) -- how long a 90 deg turn takes on the torque the craft has with its engines off (reaction wheels, and RCS
        /// when it is switched on: Autopilot.AvailableTorque without gimbals) against its moment of inertia (Vessel.MOI), at full torque
        /// both ways: 2 sqrt(angle / angular acceleration), on the weaker of pitch and yaw. Between the braking and the final hover the
        /// engine is often off while the attitude turns from the braking direction to upright: a 9 t, 33 m tall hopper with only a probe
        /// core (0.3 kNm) swung +75/-49/+49 deg over 40 s, began its final hover 39 deg from upright at 6.5 m/s sideways and tumbled;
        /// with two reaction wheels (30.3 kNm) it landed 1 m from the aim (a test, 2026-12-12). Null when the turn takes 45 s or less: read on
        /// three craft, that hopper 62 s (tumbled), a 4.8 t lander on its probe core 28 s (landed well on the server), the hopper with the
        /// two wheels under 25 s (first limit 25 s, set before any reading).
        /// </summary>
        internal static string TurnWarning(Vessel v, out string eventText)
        {
            eventText = null;
            Vector3 torque = Autopilot.AvailableTorque(v, false);
            Vector3 moi = v.MOI;
            double t90 = Math.Max(TurnSeconds(torque.x, moi.x), TurnSeconds(torque.z, moi.z));
            if (!(t90 > 45.0)) return null;   // FORK: R4-191 (r4) -- 45 s, from the readings above
            bool rcsOff = !v.ActionGroups[KSPActionGroup.RCS] && HasRcs(v);
            string turn = double.IsInfinity(t90) ? "has no turning torque with the engine off" : "takes about " + R(t90, 0) + " s to turn 90 deg with the engine off";
            eventText = "turning slowly: this craft " + turn + " (" + R(Math.Min(torque.x, torque.z), 1) + " kNm for " + R(v.totalMass, 1) + " t)";
            return "This craft " + turn + " (pitch " + R(torque.x, 1) + " kNm, yaw " + R(torque.z, 1) + " kNm against " + R(v.totalMass, 1) + " t, moment of inertia "
                + R(Math.Max(moi.x, moi.z), 0) + " t m2; a 4.8 t lander that turned in 28 s landed well, a 9 t hopper that needed 62 s tumbled). While the engine is off between the braking and the final hover the attitude can swing,"
                + " and the hover then starts tilted and sliding sideways: a 9 t, 33 m tall hopper with only a probe core (0.3 kNm) tumbled at touchdown"
                + " twice; with two Advanced Inline Stabilizers (30 kNm) it landed 1 m from the aim."
                + (rcsOff ? " Its RCS is off: ksp_control rcs=true before the landing adds the thrusters' torque (it uses monopropellant)." : "")
                + " Add reaction wheels (advSasModule) near the centre of mass, or land a shorter, lighter craft.";
        }

        static double TurnSeconds(double torque, double inertia) => torque > 1e-6 ? 2.0 * Math.Sqrt((Math.PI / 2.0) * Math.Max(inertia, 1e-6) / torque) : double.PositiveInfinity;

        static bool HasRcs(Vessel v)
        {
            foreach (Part part in v.parts) if (part.FindModuleImplementing<ModuleRCS>() != null) return true;
            return false;
        }

        /// <summary>
        /// FORK: R4-152 (r4) -- the slope at the spot aimed for against the slope this craft can land on (FlatGround.SafeSlope of how
        /// far it can lean, or max_slope_deg), and the spot moved to the nearest ground flat enough within flat_within_m (default
        /// 250 m; 0 leaves it) when it is too steep: said in the reply's ground and as a flight event.
        /// </summary>
        static JObj FlatAim(Args a, Vessel v, CelestialBody body, ref SurfaceApi.Spot spot, double besideLat, double besideLon, bool log = true)
        {
            double tip = FlatGround.TipDeg(v, out int legs, out bool stowed);
            double safe = a.Has("max_slope_deg") ? OrbitMath.Clamp(a.Num("max_slope_deg"), 1, 45) : FlatGround.SafeSlope(tip);
            double within = OrbitMath.Clamp(a.Num("flat_within_m", 250), 0, 2000);
            // (beside a vessel: never nearer to it than half the offset asked for, 20 m at least)
            double keepOff = double.IsNaN(besideLat) ? 0 : Math.Max(20, OrbitMath.Clamp(a.Num("offset_m", 80), 20, 5000) / 2);
            double slope = FlatGround.Slope(body, spot.Lat, spot.Lon);
            var o = new JObj().Add("slope_deg", R(slope, 1)).Add("safe_slope_deg", R(safe, 1));
            if (!double.IsNaN(tip)) o.Add("tip_deg", R(tip, 1));
            else o.Add("tip_deg", legs < 3 ? "unknown (fewer than three landing legs): " + R(safe, 0) + " deg taken as safe"
                : stowed ? "unknown with the legs folded: " + R(safe, 0) + " deg taken as safe (max_slope_deg sets it)" : "unknown");
            if (slope <= safe) return o.Add("aim", "flat enough: kept");
            if (within <= 0) return o.Add("aim", "steeper than " + R(safe, 1) + " deg, kept (flat_within_m=0): the craft may tip or slide");
            bool found = FlatGround.Find(body, spot.Lat, spot.Lon, within, safe, out double lat, out double lon, out double newSlope, out double moved, besideLat, besideLon, keepOff);
            string text;
            if (moved > 0)
            {
                text = (found ? "moved " : "no ground under " + R(safe, 1) + " deg within " + R(within, 0) + " m: moved ") + R(moved, 0) + " m to the "
                    + (found ? "nearest" : "flattest") + " ground of " + R(newSlope, 1) + " deg (the spot asked for is " + R(slope, 1) + " deg"
                    + (double.IsNaN(tip) ? "" : "; this craft can lean about " + R(tip, 0) + " deg before it falls") + ")";
                spot.Lat = lat; spot.Lon = lon;
                spot.Label = spot.Label + " (the aim moved " + R(moved, 0) + " m to flatter ground)";   // (check H1: "200 m off" read as the offset)
                o.Add("moved_m", R(moved, 0)).Add("aim_slope_deg", R(newSlope, 1));
            }
            else text = "no flatter ground within " + R(within, 0) + " m: kept the spot (" + R(slope, 1) + " deg); the craft may tip or slide";
            if (log) Autopilot.I.Log.Add("landing aim: " + text);   // FORK: R4-275 (r4) -- not from predict
            return o.Add("aim", text);
        }

        /// <summary>
        /// FORK: R4-146 (r4) -- the engines in stages not fired yet at the start of a landing, or null: the test of ksp_sim's
        /// stages_warning (SimulationApi.StagesLeft: an engine on a part whose inverseStage is below the vessel's currentStage). A
        /// lander still carrying its transfer stage (a 215 kN engine under the decoupler) ended its landing with "no engine running,
        /// waiting for staging" near the ground. Each engine is said to be below the active engine when it sits lower on the craft
        /// than the lowest engine already staged. said: the shorter form for the flight event.
        /// </summary>
        static string StagesAtLanding(Vessel v, bool autostage, out string said)
        {
            said = null;
            if (v == null || v.parts == null) return null;
            Vector3d up = (Vector3d)v.transform.up;
            double lowestActive = double.PositiveInfinity;
            var later = new List<Part>();
            foreach (Part p in v.parts)
            {
                if (p == null || p.FindModuleImplementing<ModuleEngines>() == null) continue;
                if (p.inverseStage < v.currentStage) later.Add(p);
                else lowestActive = Math.Min(lowestActive, Vector3d.Dot((Vector3d)p.transform.position - v.CoMD, up));
            }
            if (later.Count == 0) return null;
            int n = later.Count, below = 0;
            var under = new HashSet<Part>();
            foreach (Part p in later)
                if (!double.IsInfinity(lowestActive) && Vector3d.Dot((Vector3d)p.transform.position - v.CoMD, up) < lowestActive - 0.1) { under.Add(p); below++; }
            var counts = new Dictionary<string, int>();
            var order = new List<string>();
            foreach (Part p in later)
            {
                double kn = 0;
                foreach (PartModule m in p.Modules) if (m is ModuleEngines e) kn = Math.Max(kn, e.maxThrust);
                // (each one said to be below only where some are and some are not)
                string key = (p.partInfo != null ? p.partInfo.title : p.name) + " (stage " + p.inverseStage + ", " + Math.Round(kn) + " kN" + (below > 0 && below < n && under.Contains(p) ? ", below" : "") + ")";
                if (!counts.ContainsKey(key)) { counts[key] = 0; order.Add(key); }
                counts[key]++;
            }
            var list = new List<string>();
            foreach (string k in order) list.Add(counts[k] + " x " + k);
            said = n + " engine" + (n == 1 ? "" : "s") + " in stages not fired yet" + (below == n ? " below the active engine" : below > 0 ? ", " + below + " of them below the active engine" : "")
                   + " (stage " + v.currentStage + " is active): " + string.Join(", ", list.ToArray());
            return said + ". " + (autostage
                ? "This landing stages by itself when the running engines are spent, firing these stages in order with whatever they decouple, and flies on with what is left: a lander still carrying its transfer stage ended its landing with \"no engine running, waiting for staging\" near the ground. Stage away what the landing will not use before it starts (ksp_control stage), unless it is meant to land on these engines."
                : "This landing does not stage (autostage false): it lands on the engines already staged, carrying these as weight.");
        }

        /// <summary>
        /// FORK: R4-188 (r4) -- whether the stages before the parachutes drop at entry, as the landing program flies it
        /// (ReentryProgram.DropWhatStaysBehind): stage=, else a craft with parachutes and no legs or wheels.
        /// </summary>
        internal static bool LandingDrops(Vessel v, Args a) => a != null && a.Has("stage") ? a.Bool("stage") : HasChutes(v) && !HasWheelsOrLegs(v);

        /// <summary>
        /// FORK: R4-190 (r4) -- the same for a prediction not tied to a landing program (ksp_land predict=true, ksp_plan's 'landing', an
        /// aimed correct): stage=, else whenever the craft has parachutes. With the landing program's rule a Mun return still carrying
        /// its lander legs was predicted whole (77 parts, 3.84 t: "would skip back out" at a 35 km periapsis) though it would come home
        /// as the capsule (a test, 2026-12-12).
        /// </summary>
        internal static bool PredictionDrops(Vessel v, Args a)
        {
            KeepChutes(v, a, false);   // FORK: R4-437 (r5) -- a prediction may name the parachutes the landing will keep packed
            return a != null && a.Has("stage") ? a.Bool("stage") : HasChutes(v);
        }

        /// <summary>FORK: R4-188 (r4) -- the craft as it will be at entry (after the stages before its parachutes when <paramref name="drop"/>).</summary>
        internal static EntryModel CapsuleModel(Vessel v, bool drop) => EntryModel.For(v, drop);

        /// <summary>FORK: R4-189 (r4) -- the parts that go on alone into the air (as CapsuleModel counts them).</summary>
        internal static List<Part> CapsuleParts(Vessel v, bool drop) => EntryModel.KeptParts(v, drop);

        /// <summary>FORK: R4-188 (r4) -- a landing prediction for a reply.</summary>
        /// <summary>
        /// FORK: R4-442 (r5) -- a landing in air that is not aimed comes down where its path ends, and that ground was not looked at:
        /// a lander came down on 15 degrees and fell over. The slope at the predicted point against what this craft can stand on,
        /// with a warning and the way out when it is too steep (a craft with legs or wheels, on land).
        /// </summary>
        static void GroundAtPrediction(JObj plan, Args a, Vessel v, EntryPredictor.Landing l)
        {
            try
            {
                if (l == null || l.Body == null || l.Water || !HasWheelsOrLegs(v)) return;
                double tip = FlatGround.TipDeg(v, out int legs, out bool stowed);
                double safe = a.Has("max_slope_deg") ? OrbitMath.Clamp(a.Num("max_slope_deg"), 1, 45) : FlatGround.SafeSlope(tip);
                double slope = FlatGround.Slope(l.Body, l.Lat, l.Lon);
                var o = new JObj().Add("slope_deg", R(slope, 1)).Add("safe_slope_deg", R(safe, 1));
                if (!double.IsNaN(tip)) o.Add("tip_deg", R(tip, 1));
                if (slope > safe)
                    o.Add("warning", "The ground at the predicted landing point is " + R(slope, 1) + " deg, steeper than the " + R(safe, 1) + " deg this craft can stand on: it may tip or slide. "
                        + "A landing that is not aimed comes down where its path ends (the prediction itself is good to a kilometre or two) and does not look for flat ground. "
                        + "Ways out: aim it (lat/lon of flat ground: an aimed landing on the engine stops over the spot, and the aim is moved to flat ground within flat_within_m); "
                        + "or move the landing point with a small burn before the entry and read predict=true again; ksp_terrain reads the slope of any spot.");
                else o.Add("note", "flat enough at the predicted point; the real landing point can differ by a kilometre or two");
                plan.Add("ground", o);
            }
            catch (Exception e) { BridgeHost.LogWarn("slope at the predicted landing: " + e.Message); }
        }

        internal static JObj LandingJson(EntryPredictor.Landing l, EntryModel model, double now)
        {
            var o = new JObj().Add("lat", R(l.Lat, 3)).Add("lon", R(l.Lon, 3)).Add("biome", l.Biome ?? "").Add("water", l.Water)
                .Add("ground_m", R(Math.Max(0, l.Terrain), 0)).Add("air_from_in_s", R(l.EntryUT - now, 0)).Add("lands_in_s", R(l.LandUT - now, 0)).Add("peak_g", R(l.PeakG, 1))
                .Add("parts_at_entry", model.Parts).Add("mass_at_entry_t", R(model.Mass, 3));
            // FORK: R4-190 (r4) -- the parachutes as the game opens them, what was dropped, and the drag figures (to compare two readings)
            if (!double.IsNaN(l.ChuteUT))
            {
                o.Add("parachutes_open_m", R(l.ChuteAltitude, 0)).Add("parachutes_open_in_s", R(l.ChuteUT - now, 0)).Add("touchdown_speed_ms", R(l.Speed, 1));
                // FORK: R4-190 (r4) test note (P8) -- the open chutes' drag depends on how the capsule hangs under them (EntryModel.AlongShare):
                // the touchdown speed for the least and most drag seen (speed goes with one over the square root of the area)
                double mid = 0, low = 0, high = 0;
                foreach (EntryModel.Chute c in model.Chutes)
                    if (!double.IsNaN(c.FullAcross0)) { mid += c.OpenAt(EntryModel.AlongShare); low += c.OpenAt(EntryModel.AlongShareLow); high += c.OpenAt(EntryModel.AlongShareHigh); }
                if (mid > 0 && low > 0 && high > 0)
                    o.Add("touchdown_speed_range_ms", new List<object> { R(l.Speed * Math.Sqrt(mid / high), 1), R(l.Speed * Math.Sqrt(mid / low), 1) })
                     .Add("touchdown_note", "Open parachutes drag more or less with how the capsule hangs under them: held upright under SAS a test capsule came down at the low end, held lying flat at the high end.");
            }
            else o.Add("parachutes", model.Chutes.Count == 0 ? (model.KeptPacked > 0 ? "none to open: the " + model.KeptPacked + " packed on the parts that go on are kept packed (keep_chutes)" : "none packed on the parts that go on") : "none opens on this path on paper (the game never calls it safe, or the air stays too thin)");
            if (model.KeptPacked > 0) o.Add("parachutes_kept_packed", model.KeptPacked);   // FORK: R4-437 (r5)
            o.Add("staged_before_entry", model.Dropped).Add("drag_area_mach3", R(model.Area(3), 3));
            if (model.Changed.Count > 0) o.Add("drag_as_found_mach3", R(model.AsFoundMach3, 3)).Add("drag_parts_worked_out_again", model.Changed);
            // FORK: R4-190 (r4) -- a shield read "Clean" (after a quickload of a separated craft): its predictions ran long in tests
            if (model.CleanShroud != null)
                o.Add("drag_warning", model.CleanShroud + " reads its clean drag cube, as after a quickload of a craft already separated (after a separation in flight it reads its"
                    + " shroud, about 17 % more drag on a 1.25 m capsule): flights from this state came down 7 to 14 km short of such predictions, between the two."
                    + " Predictions from a craft separated in flight came within 0.4 to 1.8 km.");
            if (!double.IsNaN(l.WaterAheadKm)) o.Add("water_ahead_km", l.WaterAheadKm);
            if (!double.IsNaN(l.WaterBackKm)) o.Add("water_back_km", l.WaterBackKm);
            o.Add("note", "Predicted for the craft as it will be " + (model.Dropped ? "after the stages before its parachutes" : "now, nothing dropped") + ", held tail-first, with the game's own drag figures and air,"
                + (model.Chutes.Count > 0 ? " the parachutes opening " + (double.IsNaN(model.ChutesHeldTo) ? "as soon as the game calls it safe (as ksp_land opens them unaimed)" : "at " + R(model.ChutesHeldTo, 0) + " m above the ground") : " no parachutes")
                + ", no engines: allow a few km from close in, more from far out (the burns still to fly, and the path's drift)."
                + (!l.Water && (!double.IsNaN(l.WaterAheadKm) || !double.IsNaN(l.WaterBackKm)) ? " Water along the track: a shallower entry (higher periapsis) comes down further ahead, a steeper one short of here." : "")
                + " ksp_plan correct with lat and lon (or place) aims it with a small burn; ksp_land predict=true reads it again.");
            return o;
        }

        /// <summary>
        /// FORK: R4-188 (r4) -- ksp_land predict=true: where the craft comes down on the path it is on (its maneuver nodes included), nothing
        /// started: the first patch round a world with air whose periapsis is in it (and that does not end at a node first).
        /// </summary>
        static object PredictLanding(Args a, Vessel v)
        {
            double now = Planetarium.GetUniversalTime();
            int nodes = v.patchedConicSolver != null ? v.patchedConicSolver.maneuverNodes.Count : 0;
            Orbit path = null;
            int guard = 0;
            for (Orbit o = v.orbit; o != null && guard++ < 12; o = o.nextPatch)
            {
                if (o != v.orbit && !o.activePatch) break;
                CelestialBody b = o.referenceBody;
                if (o.patchEndTransition != Orbit.PatchTransitionType.MANEUVER && b.atmosphere && o.PeA < b.atmosphereDepth) { path = o; break; }
                if (o.patchEndTransition == Orbit.PatchTransitionType.FINAL) break;
            }
            if (path == null) throw new ApiException("The path" + (nodes > 0 ? " with its " + nodes + " maneuver node" + (nodes == 1 ? "" : "s") : "") + " does not come down into any air: no patch round a world with air has its periapsis in it.");
            EntryModel model = CapsuleModel(v, PredictionDrops(v, a));   // FORK: R4-190 (r4) -- the stages before the parachutes go whenever there are parachutes
            EntryPredictor.Landing l = EntryPredictor.Predict(path, Math.Max(now, path.StartUT), model);
            if (l == null) throw new ApiException("No landing worked out: " + EntryPredictor.Why + " (" + model.Parts + " parts at entry, " + R(model.Mass, 3) + " t"
                + (model.Dropped ? "" : "; stage=true leaves out the stages before the parachutes") + ").");
            var r = new JObj().Add("body", Places.Name(path.referenceBody)).Add("periapsis_m", R(path.PeA, 0)).Add("landing", LandingJson(l, model, now));
            if (nodes > 0) r.Add("with_nodes", nodes);
            // FORK: R4-190 (r4) -- the parts' drag figures, largest first (two readings of the same craft compared part by part)
            model.PartAreas.Sort((x, y) => y.Key.CompareTo(x.Key));
            var rows = new List<object>();
            foreach (KeyValuePair<double, object> row in model.PartAreas) if (rows.Count < 25) rows.Add(row.Value);
            r.Add("drag_by_part_mach3", rows);
            // FORK: R4-190 (r4) -- ksp_land itself keeps the stages of a craft with legs or wheels unless stage=true
            if (model.Dropped && !(a.Has("stage")) && !LandingDrops(v, a))
                r.Add("stage_note", "Predicted without the stages before the parachutes, but this craft has legs or wheels: ksp_land keeps every stage on such a craft unless told stage=true. Separate by hand before the air (ksp_control stage), or land with stage=true.");
            string charge = Power.EntryChargeText(v, CapsuleParts(v, model.Dropped), l.EntryUT, l.ChutesUT, now);
            if (charge != null) r.Add("charge_warning", charge);
            return r;
        }

        static bool HasChutes(Vessel v)
        {
            foreach (Part part in v.parts) if (ChuteKeep.Usable(part)) return true;   // FORK: R4-437 (r5) -- not the ones kept packed
            return false;
        }

        /// <summary>
        /// FORK: R4-437 (r5) -- keep_chutes: the parachutes a landing leaves packed (ChuteKeep). Each entry is a part's id or name as
        /// ksp_vessel_parts gives it and must name at least one part with a parachute. A landing command without it clears the
        /// list (<paramref name="clearWhenAbsent"/>); a prediction without it leaves the list as the last landing command set it.
        /// </summary>
        internal static void KeepChutes(Vessel v, Args a, bool clearWhenAbsent)
        {
            if (a == null || !a.Has("keep_chutes")) { if (clearWhenAbsent) ChuteKeep.Clear(); return; }
            List<string> names = a.Strings("keep_chutes") ?? new List<string>();
            names.RemoveAll(n => string.IsNullOrWhiteSpace(n) || n.Trim().Equals("none", StringComparison.OrdinalIgnoreCase));
            var keep = new List<Part>();
            foreach (string name in names)
            {
                int before = keep.Count;
                foreach (Part p in PartApi.Select(v.parts, name))
                    if (p.FindModuleImplementing<ModuleParachute>() != null && !keep.Contains(p)) keep.Add(p);
                if (keep.Count == before)
                {
                    // (a part that carries parachutes on it: a pod named, its parachutes meant)
                    foreach (Part p in PartApi.Select(v.parts, name))
                        foreach (Part child in p.children)
                            if (child.FindModuleImplementing<ModuleParachute>() != null && !keep.Contains(child)) keep.Add(child);
                }
                if (keep.Count == before) throw new ApiException("keep_chutes: '" + name + "' names no parachute and no part with parachutes mounted on it. Give the parachutes' ids from ksp_vessel_parts (search=parachute).");
            }
            ChuteKeep.Set(keep);
        }

        /// <summary>FORK: R4-437 (r5) -- what a landing leaves packed, for a reply: null when nothing is.</summary>
        internal static JObj KeptChutesJson(Vessel v)
        {
            List<Part> packed = ChuteKeep.PackedOn(v);
            if (packed.Count == 0) return null;
            var ids = new List<object>();
            foreach (Part p in packed) ids.Add(p.flightID);
            return new JObj().Add("count", packed.Count).Add("ids", ids)
                .Add("note", "These parachutes stay packed in this landing and are not counted in its predictions (keep_chutes). A ksp_land without keep_chutes uses every parachute again.");
        }

        static bool HasWheelsOrLegs(Vessel v)
        {
            foreach (Part part in v.parts) if (part.FindModuleImplementing<ModuleWheelBase>() != null) return true;
            return false;
        }

        static object LandInAtmosphere(Args a, Vessel v, bool warp)
        {
            CelestialBody body = v.mainBody;
            var p = new ReentryProgram
            {
                TouchdownSpeed = OrbitMath.Clamp(a.Num("touchdown_speed", 2.0), 0.5, 8),
                UseWarp = warp,
                UseChutes = a.Bool("chutes", true),
                AllowEngines = a.Bool("engines", true)
            };
            if (a.Has("stage")) p.StageBeforeEntry = a.Bool("stage");
            KeepChutes(v, a, true);   // FORK: R4-437 (r5)
            JObj plan = new JObj();
            JObj keptChutes = KeptChutesJson(v);
            if (keptChutes != null) plan.Add("parachutes_kept_packed", keptChutes);
            // FORK: R4-440 (r5) -- which engines the landing burns, said before it starts when others wait in later stages
            if (p.AllowEngines)
            {
                ReentryProgram.LandingEngineNames(v, out List<object> burns, out List<object> later);
                if (burns.Count > 0 && later.Count > 0)
                    plan.Add("landing_engines", new JObj().Add("burns", burns).Add("later_stages", later)
                        .Add("note", "The landing burns the engines that are lit or whose stage has fired. Those of later stages are lit only if the first run dry in the powered descent (it stages on to them then). If a stage listed under 'burns' is not meant to land the craft (a transfer stage), drop it and fire the landing stage before ksp_land."));
            }
            bool above = v.altitude > body.atmosphereDepth;
            if (above && v.orbit.PeA > body.atmosphereDepth * 0.6 && a.Bool("deorbit", true))
            {
                if (!v.IsControllable) throw new ApiException("The vessel is not controllable, so it cannot fly the de-orbit burn.");
                bool aiming = SurfaceApi.HasSpot(a);
                // An aimed entry comes in steeper: less time in thin air means less for drag errors to add up.
                double periapsis = a.Has("periapsis_km") ? a.Num("periapsis_km") * 1000.0 : body.atmosphereDepth * (aiming ? 0.30 : 0.42);
                if (periapsis > body.atmosphereDepth * 0.8) throw new ApiException("periapsis_km must be well inside the atmosphere (below " + R(body.atmosphereDepth * 0.8 / 1000) + " km) or the vessel will skip back out.");
                double now = Planetarium.GetUniversalTime();
                double ut = a.Has("ut") ? a.Num("ut") : now + Math.Max(30, a.Num("in_seconds", 60));
                Vector3d dv = OrbitMath.ChangeApsisDv(v.orbit, ut, body.Radius + periapsis);
                if (aiming)
                {
                    SurfaceApi.Spot spot = SurfaceApi.Resolve(a, v);
                    // FORK: R4-442 (r5) -- as the airless landing (R4-152): the aim of a craft that stands on legs or wheels is moved to
                    // ground it can stand on within flat_within_m (max_slope_deg sets the limit); upstream of this the two arguments
                    // were read on airless worlds only
                    if (HasWheelsOrLegs(v))
                    {
                        try { plan.Add("ground", FlatAim(a, v, body, ref spot, double.NaN, double.NaN)); }
                        catch (Exception e) { BridgeHost.LogWarn("air landing flat aim: " + e.Message); }
                    }
                    bool drop = p.StageBeforeEntry ?? (HasChutes(v) && !HasWheelsOrLegs(v));
                    EntryModel model = CapsuleModel(v, drop);
                    EntryPredictor.Plan aim = EntryPredictor.Aim(v, model, spot.Lat, spot.Lon, periapsis);
                    if (aim == null) throw new ApiException("Could not work out an entry that reaches " + spot.Label + " from this orbit. Try a different periapsis_km, or land without a target.");
                    // Still far too fast near the ground for parachutes to open: the air is too thin to do the
                    // braking, so the engine must. Then it can also do the aiming, and far better than drag can
                    // be predicted: come in toward a point above the spot and brake to a stop there.
                    double arriving = aim.ArrivalSpeed;
                    if (p.AllowEngines && arriving > 260 && ReentryProgram.HasUsableEngine(v) && DvAvailable(v) > arriving * 1.25 + 150)
                    {
                        double arriveHeight = OrbitMath.Clamp(a.Num("clearance_m", HasChutes(v) && p.UseChutes ? 2500 : 900), 300, 6000);
                        // While it brakes the vessel falls below the path it would have coasted along (in the
                        // Duna test by 1.8 km), so point the coasting path that much higher.
                        double burnTime = arriving * 1.4 / Math.Max(1.0, 0.8 * ReentryProgram.PotentialThrustAccel(v));
                        double sag = OrbitMath.Clamp(0.5 * body.GeeASL * 9.80665 * burnTime * burnTime, 0, 4000);
                        EntryPredictor.Plan high = EntryPredictor.Aim(v, model, spot.Lat, spot.Lon, periapsis, arriveHeight + sag);
                        if (high != null)
                        {
                            aim = high;
                            p.PoweredAim = true;
                            p.ArriveHeight = arriveHeight;
                            plan.Add("engine_braking", "The air is too thin to slow this vessel (it would still be doing " + R(arriving, 0) + " m/s near the ground), so the engine brakes it to a stop " +
                                     R(arriveHeight, 0) + " m above the spot and it comes straight down from there" + (HasChutes(v) && p.UseChutes ? " under parachutes and thrust." : "."));
                        }
                    }
                    ut = aim.UT;
                    dv = aim.WorldDv;
                    p.HasTarget = true;
                    p.TargetLat = spot.Lat;
                    p.TargetLon = spot.Lon;
                    p.TargetLabel = spot.Label;
                    p.PredictedMiss = aim.MissDistance;
                    plan.Add("aiming_at", spot.Label).Add("predicted_miss_m", R(aim.MissDistance, 0)).Add("lands_in_s", R(aim.LandUT - now, 0)).Add("predicted_peak_g", R(aim.PeakG, 1))
                        .Add("plane_change_deg", R(aim.Tilt, 2)).Add("mass_at_entry_t", R(model.Mass, 3)).Add("parts_at_entry", model.Parts).Add("drag_area_mach3", R(model.Area(3), 2))
                        .Add("note", p.PoweredAim ? "Braking on the engine closes in on the spot itself, as on an airless world: expect tens of metres."
                             : "The landing point is predicted with the game's own drag figures for a descent without engine thrust. predicted_miss_m is how close the search got on paper, not how close it lands:"
                               + " allow a kilometre or two (aimed tests with the attitude held to the parachutes: 0.9 to 1.6 km). Parachutes are held until 3.5 km up so they do not drag it short.")   // FORK: R4-189 (r4) test note (C2)
                        .Add("expected_within_m", p.PoweredAim ? 100 : 2000);
                }
                ManeuverNode node = ReplaceNodes(v, ut, dv);
                // FORK: R4-188, R4-189 (r4) -- where the de-orbit comes down (not aimed: it had no prediction) and whether the charge holds
                // the attitude to the parachutes
                try
                {
                    EntryModel em = CapsuleModel(v, LandingDrops(v, a));
                    if (aiming) em.ChutesHeldTo = 3500;   // FORK: R4-190 (r4) -- as DeployChutes holds them on an aimed landing
                    EntryPredictor.Landing after = node.nextPatch != null ? EntryPredictor.Predict(node.nextPatch, node.UT, em) : null;
                    if (after != null)
                    {
                        if (!aiming) { plan.Add("predicted_landing", LandingJson(after, em, now)); GroundAtPrediction(plan, a, v, after); }
                        string charge = Power.EntryChargeText(v, CapsuleParts(v, em.Dropped), after.EntryUT, after.ChutesUT, now, warp);   // FORK: R4-190 (r4) test note (P5)
                        if (charge != null) plan.Add("charge_warning", charge);
                    }
                }
                catch (Exception e) { BridgeHost.LogWarn("de-orbit landing prediction: " + e.Message); }
                p.Prelude = new NodeProgram { UseWarp = warp, AutoStage = a.Bool("autostage", true), Tolerance = aiming ? 0.02 : 0.1 };
                plan.Add("deorbit_burn_dv", R(node.DeltaV.magnitude, 1)).Add("burn_in_s", R(ut - now, 0)).Add("entry_periapsis_m", R(periapsis, 0));
                // FORK: R4-446 (r5) -- why a craft already on its way down gets a burn: said, with the ways to leave it out
                plan.Add("deorbit_burn_why", "The craft is above the atmosphere and its periapsis (" + R(v.orbit.PeA / 1000, 1) + " km) is higher than 60% of the atmosphere's height ("
                    + R(body.atmosphereDepth * 0.6 / 1000, 0) + " km on " + Places.Name(body) + "): the landing lowers it to " + R(periapsis / 1000, 0) + " km first so the entry does not skip out or run long."
                    + " To land on the path the craft is on, give deorbit=false; periapsis_km sets another entry periapsis; a periapsis already below " + R(body.atmosphereDepth * 0.6 / 1000, 0) + " km gets no burn.");
                double have = DvAvailable(v);
                if (!double.IsNaN(have) && have > 1 && have < node.DeltaV.magnitude) plan.Add("warning", "Only " + R(have, 0) + " m/s of delta-v is available; the burn will fall short.");
            }
            else if (above && v.orbit.PeA > body.atmosphereDepth)
                throw new ApiException("The periapsis (" + R(v.orbit.PeA / 1000) + " km) is above the atmosphere (" + R(body.atmosphereDepth / 1000) + " km). Lower it first, or allow the de-orbit burn.");
            // FORK: R4-188 (r4) -- no de-orbit burn to fly: where it comes down on the path it is on (a capsule coasting home from a moon had
            // no prediction: its splashdown point was unknown until it landed)
            if (p.Prelude == null && v.orbit.PeA < body.atmosphereDepth)
            {
                try
                {
                    EntryModel cm = CapsuleModel(v, LandingDrops(v, a));
                    double tnow = Planetarium.GetUniversalTime();
                    EntryPredictor.Landing l = EntryPredictor.Predict(v.orbit, tnow, cm);
                    if (l != null)
                    {
                        plan.Add("predicted_landing", LandingJson(l, cm, tnow));
                        if (!p.HasTarget) GroundAtPrediction(plan, a, v, l);   // FORK: R4-442 (r5)
                        // FORK: R4-189 (r4)
                        string charge = Power.EntryChargeText(v, CapsuleParts(v, cm.Dropped), l.EntryUT, l.ChutesUT, tnow, warp);   // FORK: R4-190 (r4) test note (P5)
                        if (charge != null) plan.Add("charge_warning", charge);
                    }
                    // FORK: R4-190 (r4) -- said, not left out (a craft kept whole by the legs rule that skips back out had no word)
                    else plan.Add("predicted_landing", new JObj().Add("note", "no landing worked out: " + EntryPredictor.Why + " (" + cm.Parts + " parts at entry, " + R(cm.Mass, 3) + " t"
                        + (!cm.Dropped && HasChutes(v) ? "; this landing keeps every stage of a craft with legs or wheels: stage=true drops the stages before the parachutes" : "") + ")"));
                }
                catch (Exception e) { plan.Add("predicted_landing", new JObj().Add("note", "no landing worked out: " + e.Message)); }
            }
            // FORK: R4-188 (r4); R4-190 (r4) -- said plainly that the landing has started anyway (a test read it as a refusal)
            if (SurfaceApi.HasSpot(a) && !p.HasTarget)
                plan.Add("note", "Not aiming, but the landing HAS STARTED: it comes down under the current track (predicted_landing), not at the spot given."
                    + " A spot can only be aimed for this way from orbit, before the de-orbit burn. ksp_autopilot abort stops it; ksp_land predict=true reads the landing without starting anything."
                    + " On a path already coming down, aim before separating with a small burn: ksp_plan correct body=" + Places.Name(body) + " with lat and lon (or place).");
            p.ReadLimits(a);   // FORK: R4-167 (r4) -- wait_limit_s, time_limit_s
            if (p.Prelude != null) p.Prelude.WaitLimitS = p.WaitLimitS;
            Autopilot.I.Start(p);
            JObj status = Autopilot.I.Status();
            if (plan.Count > 0) status.Add("plan", plan);
            return status;
        }

        // ---------------------------------------------------------------- maneuver nodes

        static PatchedConicSolver Solver(Vessel v)
        {
            if (v.patchedConicSolver == null)
                throw new ApiException("Maneuver nodes are not available for this vessel (in career mode they need an upgraded Tracking Station and Mission Control).");
            return v.patchedConicSolver;
        }

        static JObj NodeInfo(Vessel v, ManeuverNode node, int index)
        {
            double ut = Planetarium.GetUniversalTime();
            var o = new JObj();
            o.Add("index", index);
            o.Add("ut", R(node.UT, 1));
            o.Add("in_s", R(node.UT - ut, 1));
            // FORK: R4-271 (r4) -- a small node's figures with the places that show it (a 0.14 m/s node read "0.1")
            o.Add("dv", OrbitMath.DvRound(node.DeltaV.magnitude));
            o.Add("prograde", R(node.DeltaV.z, Math.Abs(node.DeltaV.z) < 0.1 ? 3 : 2));
            o.Add("normal", R(node.DeltaV.y, Math.Abs(node.DeltaV.y) < 0.1 ? 3 : 2));
            o.Add("radial", R(node.DeltaV.x, Math.Abs(node.DeltaV.x) < 0.1 ? 3 : 2));
            if (index == 0)
            {
                // FORK: R4-228 (r4) -- another node within a few seconds of the first, said wherever the nodes are listed (add, edit, list)
                string stacked = NodeProgram.StackedText(v);
                if (stacked != null) o.Add("stacked_warning", stacked);
                double need = node.GetBurnVector(v.orbit).magnitude;
                double burn = Guidance.BurnTime(v, need);
                if (!double.IsNaN(burn)) o.Add("burn_s", R(burn, 1));
                // FORK: R4-75 (r4) -- the burn across stages: when it starts before the node, how many stages it takes, what is short
                if (Guidance.StagedBurn(v, need, out double _, out double half, out int stages, out double firstDv, out double shortDv))
                {
                    o.Add("starts_before_node_s", R(half, 1));
                    if (stages > 1)
                        o.Add("burn_stages", stages).Add("burn_note", "This burn takes " + stages + " stages: the stage firing now has " + Math.Round(firstDv)
                            + " m/s of the " + Math.Round(need) + "; ksp_execute_node stages on (autostage) and times the burn for every stage's own thrust.");
                    if (shortDv > 0.5) o.Add("dv_short", R(shortDv, 0));
                }
            }
            if (node.nextPatch != null)
            {
                o.Add("result", FlightApi.OrbitInfo(node.nextPatch, true));
                JObj approach = TargetApproach(v, node.nextPatch, node.UT);
                if (approach != null) o.Add("target_approach", approach);
            }
            return o;
        }

        public static object Nodes(Vessel v)
        {
            var list = new List<object>();
            PatchedConicSolver solver = v.patchedConicSolver;
            if (solver == null) return list;
            solver.UpdateFlightPlan();
            for (int n = 0; n < solver.maneuverNodes.Count; n++) list.Add(NodeInfo(v, solver.maneuverNodes[n], n));
            return list;
        }

        /// <summary>Closest pass of a planned orbit to the current target, when both circle the same body.</summary>
        static JObj TargetApproach(Vessel v, Orbit planned, double fromUT)
        {
            ITargetable target = v.targetObject;
            if (target == null) return null;
            Orbit targetOrbit = target.GetOrbit();
            if (targetOrbit == null) return null;

            // An encounter with a target body shows up as a later patch around that body.
            if (target is CelestialBody body)
            {
                for (Orbit p = planned; p != null && p.activePatch; p = p.nextPatch)
                {
                    if (p.referenceBody == body)
                        return new JObj().Add("encounter", Places.Name(body)).Add("periapsis_m", R(p.PeA, 0)).Add("arrives_in_s", R(p.StartUT - Planetarium.GetUniversalTime(), 0)).Add("inclination_deg", R(p.inclination, 1));
                    if (p.patchEndTransition == Orbit.PatchTransitionType.FINAL) break;
                }
            }
            // FORK: R4-372 (r4) -- the closest pass looked for on the leg that circles the target's own parent: a burn out of a Kerbin
            // orbit toward Eve leaves Kerbin first, and only the leg after (round the Sun) can pass Eve. Only the first leg was read, so
            // a plan that missed Eve said nothing at all, and a crew departing late could not tell how far off each try was
            string leg = null;
            while (planned.referenceBody != targetOrbit.referenceBody && planned.patchEndTransition != Orbit.PatchTransitionType.FINAL
                && planned.nextPatch != null && planned.nextPatch.activePatch)
            {
                planned = planned.nextPatch;
                fromUT = Math.Max(fromUT, planned.StartUT);
                leg = "round " + Places.Name(planned.referenceBody);
            }
            if (targetOrbit.referenceBody != planned.referenceBody) return null;
            double span = planned.eccentricity < 1.0 ? planned.period : 6.0 * 3600.0;
            if (planned.patchEndTransition != Orbit.PatchTransitionType.FINAL) span = Math.Min(span, planned.EndUT - fromUT);
            if (span <= 0 || double.IsNaN(span) || double.IsInfinity(span)) return null;
            double best = OrbitMath.ClosestApproach(planned, targetOrbit, fromUT, span, out double bestUT);
            double relSpeed = (planned.getOrbitalVelocityAtUT(bestUT) - targetOrbit.getOrbitalVelocityAtUT(bestUT)).magnitude;
            var o = new JObj().Add("target", target.GetName()).Add("closest_distance_m", R(best, 0)).Add("in_s", R(bestUT - Planetarium.GetUniversalTime(), 0)).Add("relative_speed", R(relSpeed, 1));
            if (leg != null) o.Add("on_leg", leg + " (after leaving " + Places.Name(v.mainBody) + "), within one orbit of that leg");   // FORK: R4-372 (r4)
            if (target is CelestialBody tb) o.Add("note", best < tb.sphereOfInfluence ? "passes inside its sphere of influence" : "misses its sphere of influence (" + R(tb.sphereOfInfluence, 0) + " m)");
            return o;
        }

        static double ResolveUT(Vessel v, Args a, Orbit orbit)
        {
            double now = Planetarium.GetUniversalTime();
            if (a.Has("ut")) return a.Num("ut");
            if (a.Has("in_seconds")) return now + a.Num("in_seconds");
            string at = (a.Str("at") ?? "").ToLowerInvariant();
            switch (at)
            {
                case "apoapsis": case "ap":
                    if (orbit.eccentricity >= 1.0) throw new ApiException("This orbit is an escape trajectory and has no apoapsis.");
                    return OrbitMath.NextApoapsisUT(orbit, now);
                case "periapsis": case "pe":
                    return OrbitMath.NextPeriapsisUT(orbit, now);
                case "now": case "":
                    return now + (at == "now" ? 20 : double.NaN);
            }
            throw new ApiException("'at' must be apoapsis, periapsis or now (or give in_seconds / ut).");
        }

        static ManeuverNode Create(Vessel v, double ut, Vector3d nodeDv)
        {
            PatchedConicSolver solver = Solver(v);
            if (double.IsNaN(ut)) throw new ApiException("Say when the node happens: at (apoapsis|periapsis|now), in_seconds or ut.");
            if (ut < Planetarium.GetUniversalTime() - 1) throw new ApiException("The node time is in the past.");
            ManeuverNode node = solver.AddManeuverNode(ut);
            node.DeltaV = nodeDv;
            solver.UpdateFlightPlan();
            return node;
        }

        static object AddNode(Args a)
        {
            Vessel v = FlightApi.Active();
            double ut = ResolveUT(v, a, v.orbit);
            ManeuverNode node = Create(v, ut, new Vector3d(a.Num("radial", 0), a.Num("normal", 0), a.Num("prograde", 0)));
            host.Note("added maneuver node, " + Math.Round(node.DeltaV.magnitude, 1) + " m/s");
            return Nodes(v);
        }

        static object EditNode(Args a)
        {
            Vessel v = FlightApi.Active();
            PatchedConicSolver solver = Solver(v);
            int index = a.Int("index", 0);
            if (index < 0 || index >= solver.maneuverNodes.Count) throw new ApiException("No maneuver node with index " + index + ".");
            ManeuverNode node = solver.maneuverNodes[index];
            Vector3d dv = node.DeltaV;
            if (a.Has("prograde")) dv.z = a.Num("prograde");
            if (a.Has("normal")) dv.y = a.Num("normal");
            if (a.Has("radial")) dv.x = a.Num("radial");
            dv.z += a.Num("add_prograde", 0);
            dv.y += a.Num("add_normal", 0);
            dv.x += a.Num("add_radial", 0);
            node.DeltaV = dv;
            if (a.Has("ut")) node.UT = a.Num("ut");
            else if (a.Has("in_seconds")) node.UT = Planetarium.GetUniversalTime() + a.Num("in_seconds");   // FORK: R4-272 (r4)
            node.UT += a.Num("shift_seconds", 0);
            solver.UpdateFlightPlan();
            return Nodes(v);
        }

        static object RemoveNodes(Args a)
        {
            Vessel v = FlightApi.Active();
            PatchedConicSolver solver = Solver(v);
            if (a.Has("index"))
            {
                int index = a.Int("index");
                if (index < 0 || index >= solver.maneuverNodes.Count) throw new ApiException("No maneuver node with index " + index + ".");
                solver.maneuverNodes[index].RemoveSelf();
            }
            else
                while (solver.maneuverNodes.Count > 0) solver.maneuverNodes[0].RemoveSelf();
            solver.UpdateFlightPlan();
            return Nodes(v);
        }

        /// <summary>FORK: R4-72 (r4) -- when an orbit now above a body's atmosphere first enters it, between now and until (NaN if not):
        /// the inbound leg to the next periapsis, where the radius only falls, searched by halving.</summary>
        internal static double AtmosphereEntryUT(Orbit o, double now, double until)
        {
            CelestialBody b = o.referenceBody;
            if (b == null || !b.atmosphere) return double.NaN;
            double top = b.Radius + b.atmosphereDepth;
            if (o.PeR >= top || OrbitMath.Radius(o, now) < top) return double.NaN;
            double pe = o.eccentricity < 1.0 ? o.GetNextPeriapsisTime(now) : now + o.timeToPe;
            if (double.IsNaN(pe) || pe <= now) return double.NaN;
            double lo = now;
            if (o.eccentricity < 1.0) { double ap = o.GetNextApoapsisTime(now); if (ap < pe) lo = ap; }  // outbound now: the fall starts at apoapsis
            if (lo >= until) return double.NaN;
            double hi = pe;
            for (int i = 0; i < 60; i++) { double mid = 0.5 * (lo + hi); if (OrbitMath.Radius(o, mid) > top) lo = mid; else hi = mid; }
            return hi <= until ? hi : double.NaN;
        }

        public static object PlanSimple(Args a)
        {
            Vessel v = FlightApi.Active();
            if (v.LandedOrSplashed) throw new ApiException("The vessel is on the surface; maneuver planning needs it to be in flight.");
            Orbit orbit = v.orbit;
            CelestialBody body = orbit.referenceBody;
            string maneuver = (a.Require("maneuver") ?? "").ToLowerInvariant().Replace(" ", "_");
            double now = Planetarium.GetUniversalTime();
            double ut;
            Vector3d worldDv;
            switch (maneuver)
            {
                case "circularize": case "circularise":
                {
                    string at = a.Str("at") ?? (orbit.eccentricity >= 1.0 || orbit.timeToPe < orbit.timeToAp ? "periapsis" : "apoapsis");
                    ut = ResolveUT(v, new Args(new Dictionary<string, object> { { "at", at }, { "ut", a.Raw("ut") }, { "in_seconds", a.Raw("in_seconds") } }), orbit);
                    worldDv = OrbitMath.CircularizeDv(orbit, ut);
                    break;
                }
                case "set_apoapsis": case "apoapsis":
                {
                    double alt = AltitudeArg(a);
                    ut = a.Has("at") || a.Has("ut") || a.Has("in_seconds") ? ResolveUT(v, a, orbit) : OrbitMath.NextPeriapsisUT(orbit, now);
                    double r = OrbitMath.Radius(orbit, ut);
                    if (body.Radius + alt < r - 1) throw new ApiException("The new apoapsis (" + R(alt / 1000) + " km) would be below the altitude where the burn happens (" + R((r - body.Radius) / 1000) + " km). Burn at apoapsis with set_periapsis instead.");
                    worldDv = OrbitMath.ChangeApsisDv(orbit, ut, body.Radius + alt);
                    break;
                }
                case "set_periapsis": case "periapsis":
                {
                    double alt = AltitudeArg(a);
                    if (!a.Has("at") && !a.Has("ut") && !a.Has("in_seconds") && orbit.eccentricity >= 1.0) throw new ApiException("On an escape trajectory, say when to burn (in_seconds or ut).");
                    ut = a.Has("at") || a.Has("ut") || a.Has("in_seconds") ? ResolveUT(v, a, orbit) : OrbitMath.NextApoapsisUT(orbit, now);
                    double r = OrbitMath.Radius(orbit, ut);
                    if (body.Radius + alt > r + 1) throw new ApiException("The new periapsis (" + R(alt / 1000) + " km) would be above the altitude where the burn happens (" + R((r - body.Radius) / 1000) + " km). Burn at periapsis with set_apoapsis instead.");
                    worldDv = OrbitMath.ChangeApsisDv(orbit, ut, body.Radius + alt);
                    break;
                }
                default:
                    throw new ApiException("Unknown maneuver '" + maneuver + "'. Available: circularize, set_apoapsis, set_periapsis" + PlannerApi.ExtraManeuvers + ".");
            }
            // FORK: R4-82 (r4) -- the earlier nodes go first, as with the other plans ("Replaces existing nodes"): an unflown correction
            // node left 17,939 s in the PAST at index 0 sat before the new circularize node in the Mun's SOI and the reply read
            // pe 750 km (a career Mun flight) until ksp_node remove
            PatchedConicSolver solver = Solver(v);
            var replaced = new List<object>();
            foreach (ManeuverNode old in solver.maneuverNodes)
            {
                double dt = old.UT - now;
                replaced.Add(Math.Round(old.DeltaV.magnitude, 1) + " m/s " + (dt < 0 ? KSPUtil.PrintTimeCompact(-dt, false) + " in the past (never flown)" : "in " + KSPUtil.PrintTimeCompact(dt, false)));
            }
            while (solver.maneuverNodes.Count > 0) solver.maneuverNodes[0].RemoveSelf();
            if (replaced.Count > 0) solver.UpdateFlightPlan();
            ManeuverNode node = Create(v, ut, OrbitMath.ToNode(orbit, ut, worldDv));
            host.Note("planned " + maneuver + ": " + Math.Round(node.DeltaV.magnitude, 1) + " m/s");
            if (replaced.Count == 0) return Nodes(v);
            return new JObj().Add("nodes", Nodes(v)).Add("replaced", replaced);
        }

        static double AltitudeArg(Args a)
        {
            if (a.Has("altitude_km")) return a.Num("altitude_km") * 1000.0;
            if (a.Has("altitude_m")) return a.Num("altitude_m");
            throw new ApiException("Give altitude_km.");
        }

        // ---------------------------------------------------------------- waiting and warp

        static readonly string[] conditionKeys =
        {
            "program_done", "ut", "altitude_above", "altitude_below", "apoapsis_above", "apoapsis_below", "periapsis_above", "periapsis_below",
            "time_to_apoapsis_below", "time_to_periapsis_below", "vertical_speed_above", "vertical_speed_below", "speed_above", "speed_below",
            "height_above_ground_below", "situation", "body", "node_in_below", "dynamic_pressure_below", "fuel_below",
            "sequence_done", "scene", "distance_to_target_below",
            // FORK: R4-26 (r4) -- a line in the server chat, also one that came in up to chat_since_s before the wait
            "chat_says", "chat_since_s",
            // FORK: R4-13 (r4) -- LunaMultiplayer's warp gate open for this game (read from LMP's own copy)
            "warp_gate_open"
        };

        /// <summary>Reject unknown condition names up front so a typo cannot turn into an endless wait.</summary>
        public static void CheckConditions(Args until)
        {
            foreach (string key in until.Map.Keys)
                // FORK: cs18 -- A: any watched value's _above or _below, and "all": {...}; upstream: the 23 names only
                if (Array.IndexOf(conditionKeys, key) < 0 && !Conditions.Accepts(key, until)) throw new ApiException("Unknown wait condition '" + key + "'. Available: " + string.Join(", ", conditionKeys) + ". " + Conditions.Available());
        }

        // FORK: cs18 -- A: what Conditions.cs needs of this file: upstream's names, the watcher's names and its reader
        public static bool UpstreamCondition(string key) => Array.IndexOf(conditionKeys, key) >= 0;
        public static string[] WatchedNames => Watcher.Known;
        public static double WatchedValue(Vessel v, string name)
        {
            double pitch = 0, heading = 0, roll = 0;
            if (name == "pitch" || name == "heading" || name == "roll") Guidance.Attitude(v, out pitch, out heading, out roll);
            return Watcher.Value(v, name, pitch, heading, roll);
        }

        // FORK: R4-340 (r4) -- the until as asked, for a reply that says it was not met
        static string UntilText(Args u)
        {
            string t;
            try { t = Json.Write(u.Map); } catch (Exception) { t = string.Join(", ", new List<string>(u.Map.Keys).ToArray()); }
            return t.Length > 160 ? t.Substring(0, 157) + "..." : t;
        }

        // FORK: cs23 -- F34: a wait that needs a target, on its own or in an "all" group
        static bool WantsTarget(Args u) => u != null && (u.Has("distance_to_target_below") || (u.Obj("all") != null && u.Obj("all").Has("distance_to_target_below")));

        public static string Met(Args u, Vessel v)
        {
            if (u == null) return null;
            // FORK: R4-54 (r4) -- body beside conditions on the flight qualifies them ("altitude_below 60000 at Kerbin"); upstream: one more "any of"
            if (Conditions.BodyQualifies(u, out Args free, out Args flight))
            {
                string r = Met(free, v);
                if (r != null || !Conditions.AtBody(u, v)) return r;
                r = Met(flight, v);
                return r != null ? r + " (at " + Places.Name(v.mainBody) + ")" : null;
            }
            Autopilot ap = Autopilot.I;
            if (u.Bool("sequence_done", false) && !SequenceApi.Running) return SequenceApi.Summary() ?? "no flight plan was running";
            if (u.Has("scene") && GameApi.SceneName(HighLogic.LoadedScene).Equals(u.Str("scene"), StringComparison.OrdinalIgnoreCase) && SceneWatch.Ready) return "scene is " + u.Str("scene");
            if (u.Bool("program_done", false) && ap.Program == null) return "program finished: " + (ap.LastProgramSummary ?? "none was running");
            if (u.Has("ut") && Planetarium.GetUniversalTime() >= u.Num("ut")) return "reached the requested time";
            // FORK: R4-26 (r4) -- chat_says: a word or a list; lines up to chat_since_s (default 600) real seconds old count
            if (u.Has("chat_says"))
            {
                var words = u.Strings("chat_says");
                string said = Multiplayer.ChatSaid(words, u.Has("chat_since_s") ? u.Num("chat_since_s") : 600);
                if (said != null) return said;
            }
            // FORK: R4-13 (r4) -- warp_gate_open: within 0.25 s of LunaMultiplayer's own gate opening
            if (u.Bool("warp_gate_open", false)) { string open = Multiplayer.GateOpen(); if (open != null) return open; }
            // FORK: cs18 -- A: ours, with the value read; upstream's names are left to the lines below
            string ours = Conditions.Met(u, v); if (ours != null) return ours;
            if (v == null) return null;
            Orbit o = v.orbit;
            if (u.Has("altitude_above") && v.altitude > u.Num("altitude_above")) return "altitude above " + u.Num("altitude_above");
            if (u.Has("altitude_below") && v.altitude < u.Num("altitude_below")) return "altitude below " + u.Num("altitude_below");
            // FORK: R4-127 (r4) -- an open orbit (hyperbola) has no apoapsis: as high as can be (KSP's ApA is negative there, and
            // apoapsis_below was met at once: a flight plan's capture-burn step ended with no burn)
            double apA = o.eccentricity >= 1.0 ? double.PositiveInfinity : o.ApA;
            if (u.Has("apoapsis_above") && apA > u.Num("apoapsis_above")) return "apoapsis above " + u.Num("apoapsis_above");
            if (u.Has("apoapsis_below") && apA < u.Num("apoapsis_below")) return "apoapsis below " + u.Num("apoapsis_below");
            if (u.Has("periapsis_above") && o.PeA > u.Num("periapsis_above")) return "periapsis above " + u.Num("periapsis_above");
            if (u.Has("periapsis_below") && o.PeA < u.Num("periapsis_below")) return "periapsis below " + u.Num("periapsis_below");
            if (u.Has("time_to_apoapsis_below") && o.timeToAp < u.Num("time_to_apoapsis_below")) return "time to apoapsis below " + u.Num("time_to_apoapsis_below");
            if (u.Has("time_to_periapsis_below") && o.timeToPe < u.Num("time_to_periapsis_below")) return "time to periapsis below " + u.Num("time_to_periapsis_below");
            if (u.Has("vertical_speed_above") && v.verticalSpeed > u.Num("vertical_speed_above")) return "vertical speed above " + u.Num("vertical_speed_above");
            if (u.Has("vertical_speed_below") && v.verticalSpeed < u.Num("vertical_speed_below")) return "vertical speed below " + u.Num("vertical_speed_below");
            if (u.Has("speed_above") && v.srfSpeed > u.Num("speed_above")) return "surface speed above " + u.Num("speed_above");
            if (u.Has("speed_below") && v.srfSpeed < u.Num("speed_below")) return "surface speed below " + u.Num("speed_below");
            if (u.Has("height_above_ground_below") && v.radarAltitude < u.Num("height_above_ground_below")) return "height above ground below " + u.Num("height_above_ground_below");
            if (u.Has("dynamic_pressure_below") && v.dynamicPressurekPa < u.Num("dynamic_pressure_below")) return "dynamic pressure below " + u.Num("dynamic_pressure_below");
            if (u.Has("situation"))
                foreach (string s in u.Strings("situation"))
                    if (v.situation.ToString().Equals(s, StringComparison.OrdinalIgnoreCase)) return "situation is " + v.situation;
            if (u.Has("body") && v.mainBody == Places.Body(u.Str("body"))) return "now in the sphere of influence of " + Places.Name(v.mainBody);
            if (u.Has("node_in_below") && v.patchedConicSolver != null && v.patchedConicSolver.maneuverNodes.Count > 0 &&
                v.patchedConicSolver.maneuverNodes[0].UT - Planetarium.GetUniversalTime() < u.Num("node_in_below")) return "maneuver node is closer than " + u.Num("node_in_below") + " s";
            if (u.Has("distance_to_target_below") && v.targetObject != null && v.targetObject.GetTransform() != null &&
                ((Vector3d)v.targetObject.GetTransform().position - v.CoMD).magnitude < u.Num("distance_to_target_below")) return "closer to the target than " + u.Num("distance_to_target_below") + " m";
            if (u.Has("fuel_below"))
            {
                Guidance.EngineStats(v, out double _, out double _, out double _, out int burning, out int flamedOut);
                if (burning == 0 && flamedOut > 0) return "engines flamed out";
            }
            return null;
        }

        static IEnumerator Wait(Call c)
        {
            Args until = c.Args.Obj("until");
            // FORK: R4-171 (r4) -- for_s: the until counts once it has held that long (game seconds)
            until = Hold.Split(until, out double untilHoldS);
            var untilHold = new Hold(untilHoldS);
            if (until != null) CheckConditions(until);
            float timeout = (float)OrbitMath.Clamp(c.Args.Num("timeout_s", 30), 0.2, 600);
            bool stopOnEvent = c.Args.Bool("stop_on_event", true);
            // FORK: R4-340 (r4) -- a wait with an until goes on through contract news (an objective first met, a contract accepted or
            // completed) unless asked; without an until it ends on it as before
            bool stopOnContract = c.Args.Bool("stop_on_contract", until == null);
            int firstEvent = c.Args.Has("since_event") ? c.Args.Int("since_event") : Autopilot.I.Log.LastId;
            float started = Time.realtimeSinceStartup;
            double startUT = Planetarium.fetch != null ? Planetarium.GetUniversalTime() : 0;
            List<string> watch = c.Args.Strings("watch");
            Watcher watcher = watch != null && watch.Count > 0 ? new Watcher(watch, c.Args.Num("every_s", Math.Max(0.5, timeout / 40.0))) : null;
            string reason = null;
            // FORK: cs18 -- sec. 3.10: a wait ends, and says why, when the AI can no longer act: Pause AI, the player's controls taken, the flight left; upstream: only "timeout"
            bool aiWasOn = host == null || host.AiEnabled;
            int takenAtStart = TakeControls.Taken;
            bool inFlightAtStart = HighLogic.LoadedScene == GameScenes.FLIGHT;
            // FORK: cs41 -- a wait until a time: LMP's forced sync is not to jump past it
            Multiplayer.WaitingUntilUT = until != null && until.Has("ut") ? until.Num("ut") : double.NaN;
            while (reason == null)
            {
                Vessel v = HighLogic.LoadedScene == GameScenes.FLIGHT && FlightGlobals.ready ? FlightGlobals.ActiveVessel : null;
                if (watcher != null && v != null) watcher.Look(v);
                reason = untilHold.Check(Met(until, v), Planetarium.fetch != null ? Planetarium.GetUniversalTime() : 0);   // FORK: R4-171 (r4)
                // FORK: cs18 -- sec. 3.10: the three ends where the AI cannot act, before the flight event that may come with them
                if (reason == null && aiWasOn && host != null && !host.AiEnabled) reason = "the player paused the AI (Pause AI): wait for them to resume it";
                if (reason == null && TakeControls.Taken != takenAtStart) reason = "the player took the controls (Take controls): the autopilot let go";
                if (reason == null && inFlightAtStart && HighLogic.LoadedScene != GameScenes.FLIGHT) reason = "the flight scene was left (another scene, a quickload or a revert; now " + GameApi.SceneName(HighLogic.LoadedScene) + ")";
                // FORK: R4-145 (r4) -- a quiet event (a contract objective that comes and goes) ends no wait; upstream: Log.LastId
                if (reason == null && stopOnEvent && (stopOnContract ? Autopilot.I.Log.LastLoudId : Autopilot.I.Log.LastLoudNotContractId) > firstEvent) reason = "flight event";   // FORK: R4-340 (r4) -- stopOnContract
                // FORK: cs23 -- F34: with no target, distance_to_target_below can never hold, so the wait ends and says so; upstream: it ran to its timeout. Here only, not in Met: a flight plan's step would take it as met
                if (reason == null && v != null && WantsTarget(until) && (v.targetObject == null || v.targetObject.GetTransform() == null))
                    reason = "the target is gone (no target is set now: a dock, a decouple, a crash, a recovery or LunaMultiplayer rebuilding the craft drops it): set it again with ksp_vessels target";
                // (the player has said something to the AI: this is where it hears it, with everything left running as it is)
                if (reason == null && ChatApi.Waiting > 0) reason = "the player said something";
                // FORK: cs33 -- a line from another player in the server's chat, LunaMultiplayer
                // FORK: R4-26 (r4) -- a wait for given words (chat_says) is not ended by other lines; they still come back in server_chat
                if (reason == null && Multiplayer.ChatWaiting > 0 && (until == null || !until.Has("chat_says"))) reason = "a player wrote in the server chat";
                if (reason == null && Time.realtimeSinceStartup - started >= timeout) reason = "timeout";
                if (reason == null && c.Abandoned) { Multiplayer.WaitingUntilUT = double.NaN; yield break; }
                if (reason == null) yield return null;
            }
            Multiplayer.WaitingUntilUT = double.NaN;
            // FORK: R4-170 (r4) -- the wait's until met: the rate warp it bounded ends (the tool text says to end a rate warp with a wait)
            string warpStopped = null;
            if (until != null && reason != null && WarpWatch.RateArmed && Met(until, HighLogic.LoadedScene == GameScenes.FLIGHT && FlightGlobals.ready ? FlightGlobals.ActiveVessel : null) != null)
                warpStopped = WarpWatch.StopRate("the wait's until was met: " + reason);
            // FORK: cs18 -- a guard's safe stop is logged in the frame it acts: two physics steps first, at most 0.5 s of real time, so the snapshot shows the throttle and thrust it left; T1c and T3, 2026-12-03
            bool onEvent = reason == "flight event";
            if (onEvent) yield return FlightFixes.PhysicsSteps(2, 0.5f);
            // FORK: R4-340 (r4) -- a wait ended by an event says which, and, with an until, first and loudly that the until is NOT met:
            // the AI acting on the reply as if it were (cutting the throttle) lost a craft. Upstream: "flight event" alone.
            bool untilNotMet = false;
            if (onEvent)
            {
                string what = Autopilot.I.Log.FirstLoudSince(firstEvent, stopOnContract);
                if (what != null) reason = "flight event: " + what;
                if (until != null)
                {
                    Vessel vNow = HighLogic.LoadedScene == GameScenes.FLIGHT && FlightGlobals.ready ? FlightGlobals.ActiveVessel : null;
                    string metNow = Met(until, vNow);
                    if (metNow != null) reason += " (the until is met too now: " + metNow + ")";
                    else { untilNotMet = true; reason = "ENDED EARLY, THE UNTIL IS NOT MET (" + UntilText(until) + "): " + reason; }
                }
            }
            var o = new JObj();
            o.Add("stopped_because", reason);
            if (untilNotMet)
                o.Add("until_met", false).Add("until_note", "This wait ended on the event above, before its until: what you waited for has NOT happened. "
                    + "Do not act as if it had (a throttle cut, a staging); wait again with the same until, or use a flight plan for a timed sequence.");
            if (warpStopped != null) o.Add("warp", warpStopped);   // FORK: R4-170 (r4)
            o.Add("waited_real_s", R(Time.realtimeSinceStartup - started, 1));
            if (Planetarium.fetch != null) o.Add("game_time_passed_s", R(Planetarium.GetUniversalTime() - startUT, 1));
            List<object> events = Autopilot.I.Log.Since(firstEvent, 40);
            if (events.Count > 0) o.Add("events", events);
            // FORK: cs18 -- sec. 3.10: how many events after since_event were not given here, cut to the last 40 or gone from the log
            int notShown = Autopilot.I.Log.NotShown(firstEvent, events.Count);
            if (notShown > 0) o.Add("events_not_shown", notShown);
            if (HighLogic.LoadedScene == GameScenes.FLIGHT && FlightGlobals.ready && FlightGlobals.ActiveVessel != null)
                o.Add("vessel", Brief(FlightGlobals.ActiveVessel));
            else
            {
                o.Add("scene", GameApi.SceneName(HighLogic.LoadedScene));
                string plan = SequenceApi.Summary();
                if (plan != null) o.Add("flight_plan", plan);
            }
            o.Add("last_event_id", Autopilot.I.Log.LastId);
            if (watcher != null)
            {
                Vessel v = HighLogic.LoadedScene == GameScenes.FLIGHT && FlightGlobals.ready ? FlightGlobals.ActiveVessel : null;
                if (v != null) watcher.Look(v, true);
                o.Add("watched", watcher.Result());
            }
            if (ChatApi.Waiting > 0) o.Add("player_messages", ChatApi.Take());
            // FORK: cs33 -- the server chat's new lines
            if (Multiplayer.ChatWaiting > 0) o.Add("server_chat", Multiplayer.TakeChat());
            c.Result = o;
        }

        /// <summary>
        /// (Since 0.10.0.) Values watched through a wait, sampled every so many seconds of real time and given back with the reply as
        /// series, each sample with the game's time: what an AI would have seen had it been told each tick, as kRPC's streams tell a
        /// client what it asked to watch (the study of other mods, 2026-10-24). An AI is slow beside a rocket and cannot be told
        /// anything between its calls; so it is told afterwards, how the climb went and not only where it ended. At most 120
        /// samples: past that every other one is let go and the spacing doubled.
        /// </summary>
        sealed class Watcher
        {
            public static readonly string[] Known = { "altitude", "height", "surface_speed", "orbital_speed", "vertical_speed", "apoapsis", "periapsis",
                "time_to_apoapsis", "time_to_periapsis", "mach", "dynamic_pressure", "throttle", "thrust", "mass", "pitch", "heading", "roll",
                "g_force", "distance_to_target", "relative_speed", "dv_left",
                // FORK: cs18 -- A: the current stage's delta-v and the game's warp rate
                "stage_dv_left", "warp_rate",
                // FORK: R4-79 (r4) -- the hottest part, percent of the temperature that destroys it
                "heat",
                // FORK: R4-182 (r4) -- where over the world: latitude_above ... longitude_below are conditions too
                "latitude", "longitude",
                // FORK: R4-252 (r4) -- the air's angles and the craft's turning rate, for a crewed ascent's automatic abort
                "aoa", "sideslip", "turn_rate",
                // FORK: R4-252 v2 (r4) -- the whole angle between the nose and the airflow (aoa is its pitch part, as the flight record)
                "nose_off_airflow" };
            readonly string[] names;
            readonly List<double>[] series;
            readonly List<double> times = new List<double>();
            double every;
            float next;

            public Watcher(List<string> wanted, double everyS)
            {
                var good = new List<string>();
                foreach (string w in wanted)
                {
                    string n = (w ?? "").Trim().ToLowerInvariant();
                    if (n.Length == 0) continue;
                    if (Array.IndexOf(Known, n) < 0) throw new ApiException("Unknown value to watch '" + w + "'. Known: " + string.Join(", ", Known));
                    if (!good.Contains(n)) good.Add(n);
                }
                names = good.ToArray();
                series = new List<double>[names.Length];
                for (int i = 0; i < names.Length; i++) series[i] = new List<double>();
                every = OrbitMath.Clamp(everyS, 0.1, 600.0);
                next = Time.realtimeSinceStartup;
            }

            /// <summary>A sample, if one is due (or at once: the last, as the wait ends).</summary>
            public void Look(Vessel v, bool now = false)
            {
                if (!now && Time.realtimeSinceStartup < next) return;
                next = Time.realtimeSinceStartup + (float)every;
                if (times.Count >= 120)
                {
                    for (int k = 0, keep = 0; k < times.Count; k += 2, keep++)
                    {
                        times[keep] = times[k];
                        for (int i = 0; i < names.Length; i++) series[i][keep] = series[i][k];
                    }
                    int half = (times.Count + 1) / 2;
                    times.RemoveRange(half, times.Count - half);
                    for (int i = 0; i < names.Length; i++) series[i].RemoveRange(half, series[i].Count - half);
                    every *= 2.0;
                }
                times.Add(Planetarium.fetch != null ? R(Planetarium.GetUniversalTime(), 2) : 0.0);
                Guidance.Attitude(v, out double pitch, out double heading, out double roll);
                for (int i = 0; i < names.Length; i++) series[i].Add(Value(v, names[i], pitch, heading, roll));
            }

            // FORK: cs18 -- A: internal, for NavApi.WatchedValue; upstream: private
            internal static double Value(Vessel v, string name, double pitch, double heading, double roll)
            {
                Orbit o = v.orbit;
                ITargetable target = v.targetObject;
                switch (name)
                {
                    case "altitude": return R(v.altitude, 0);
                    case "height": return R(v.radarAltitude, 1);
                    case "surface_speed": return R(v.srfSpeed, 1);
                    case "orbital_speed": return R(v.obt_speed, 1);
                    case "vertical_speed": return R(v.verticalSpeed, 1);
                    case "apoapsis": return o != null && o.eccentricity < 1.0 ? R(o.ApA, 0) : double.NaN;
                    case "periapsis": return o != null ? R(o.PeA, 0) : double.NaN;
                    case "time_to_apoapsis": return o != null && o.eccentricity < 1.0 ? R(o.timeToAp, 1) : double.NaN;
                    case "time_to_periapsis": return o != null ? R(o.timeToPe, 1) : double.NaN;
                    case "mach": return R(v.mach, 2);
                    case "dynamic_pressure": return R(v.dynamicPressurekPa, 2);
                    // FORK: cs18 -- sec. 5.1, batch 3, 4a: the throttle as set, as F11's control reply; upstream: the control state, 0 on rails
                    case "throttle": return FlightFixes.ThrottleSet(v);
                    case "thrust": { Guidance.EngineStats(v, out double _, out double thrust, out double _, out int _, out int _); return R(thrust, 1); }
                    case "mass": return R(v.totalMass, 3);
                    case "pitch": return R(pitch, 1);
                    case "heading": return R(heading, 1);
                    case "roll": return R(roll, 1);
                    case "g_force": return R(v.geeForce, 2);
                    case "distance_to_target": return target != null && target.GetTransform() != null ? R(((Vector3d)target.GetTransform().position - v.CoMD).magnitude, 1) : double.NaN;
                    case "relative_speed": return target != null ? R((v.obt_velocity - target.GetObtVelocity()).magnitude, 2) : double.NaN;
                    // FORK: cs14 -- F12: as DvAvailable
                    case "dv_left": return R(FlightFixes.DvLeft(v), 0);
                    // FORK: cs18 -- A: the two new values, read in Conditions.cs
                    case "stage_dv_left": case "warp_rate": case "heat": case "aoa": case "sideslip": case "turn_rate": case "nose_off_airflow": return Conditions.Extra(v, name);   // FORK: R4-252 (r4) -- aoa, sideslip, turn_rate; v2: nose_off_airflow
                    // FORK: R4-182 (r4) -- latitude, longitude -180 to 180 (the game's can run past 180)
                    case "latitude": return R(v.latitude, 3);
                    case "longitude": { double lon = v.longitude % 360.0; if (lon > 180.0) lon -= 360.0; else if (lon < -180.0) lon += 360.0; return R(lon, 3); }
                }
                return double.NaN;
            }

            public JObj Result()
            {
                var o = new JObj().Add("every_s", R(every, 2)).Add("ut", new List<object>(times.ConvertAll(t => (object)t)));
                for (int i = 0; i < names.Length; i++)
                {
                    var list = new List<object>(series[i].Count);
                    foreach (double d in series[i]) list.Add(double.IsNaN(d) || double.IsInfinity(d) ? null : (object)d);
                    o.Add(names[i], list);
                }
                return o;
            }
        }

        /// <summary>A short telemetry line-up for polling loops, a fraction of the size of the full vessel report.</summary>
        public static JObj Brief(Vessel v)
        {
            var o = new JObj();
            o.Add("situation", v.situation.ToString());
            o.Add("body", Places.Name(v.mainBody));
            o.Add("met_s", R(v.missionTime, 0));
            o.Add("altitude_m", R(v.altitude, 0));
            if (v.radarAltitude < 20000 && !v.Splashed) o.Add("height_above_ground_m", R(v.radarAltitude, 0));
            o.Add("surface_speed", R(v.srfSpeed, 1));
            o.Add("vertical_speed", R(v.verticalSpeed, 1));
            if (!v.LandedOrSplashed)
            {
                Orbit orbit = v.orbit;
                if (orbit.eccentricity < 1.0) { o.Add("apoapsis_m", R(orbit.ApA, 0)); o.Add("time_to_apoapsis_s", R(orbit.timeToAp, 0)); }
                o.Add("periapsis_m", R(orbit.PeA, 0));
            }
            o.Add("stage", v.currentStage);
            // FORK: cs18 -- sec. 5.1, batch 3, 4e: the throttle as set; upstream: the control state, the frame before's after a plan's last step
            o.Add("throttle", FlightFixes.ThrottleSet(v));
            Guidance.EngineStats(v, out double maxThrust, out double thrust, out double _, out int burning, out int flamedOut);
            o.Add("thrust_kn", R(thrust, 0));
            if (flamedOut > 0) o.Add("engines_flamed_out", flamedOut);
            // FORK: cs14 -- F12: as DvAvailable; none rather than a 0 mid-simulation
            double dvLeft = FlightFixes.DvLeft(v);
            if (!double.IsNaN(dvLeft)) o.Add("dv_left", R(dvLeft, 0));
            JObj ap = Autopilot.I.Status();
            if (Autopilot.I.Program != null)
            {
                o.Add("autopilot", Autopilot.I.Program.Name + ": " + Autopilot.I.Program.Phase);
                // FORK: R4-167, R4-173 (r4) -- what the program waits for, and how far the craft points from where it is held
                if (Autopilot.I.Program.WaitingFor != null) o.Add("waiting_for", Autopilot.I.Program.WaitingFor);
            }
            else if (ap["last_program"] != null) o.Add("last_program", ap["last_program"]);
            if (ap["pointing_error_deg"] != null) o.Add("pointing_error_deg", ap["pointing_error_deg"]);
            string plan = SequenceApi.Summary();
            if (plan != null) o.Add("flight_plan", plan);
            return o;
        }

        static double lastWarpTarget = double.NaN;

        /// <summary>
        /// After a physics warp the game stays in that mode, where "warp to" only ever reaches 4x. Switch
        /// back to on-rails warp wherever the game allows it: on the ground, or above the air.
        /// </summary>
        internal static void PreferRails()   // FORK: R4-230 (r4) -- internal: WarpWatch sets a paused rate warp again
        {
            Vessel v = FlightGlobals.ActiveVessel;
            if (TimeWarp.fetch == null || TimeWarp.WarpMode != TimeWarp.Modes.LOW) return;
            // FORK: R4-421 (r5) -- with no craft in focus (Space Center, tracking station) the game always allows rails, and a
            // physics mode left there capped every later warp at 4x until the game was restarted; upstream: returned when v == null
            if (v != null && !v.LandedOrSplashed && v.altitude < v.mainBody.atmosphereDepth) return;
            if (TimeWarp.CurrentRateIndex != 0) TimeWarp.SetRate(0, true, false);
            TimeWarp.fetch.Mode = TimeWarp.Modes.HIGH;
        }

        /// <summary>
        /// The game's clock set straight to a later time (the owner, 2026-10-13: "make it so that you can change the time
        /// without doing time warp"). The game's own Planetarium.SetUniversalTime only sets the number: a craft in physics
        /// would then stand where it stood while the planet turned under it. So, as a warp does, every loaded craft is put
        /// on rails first (a landed one is then held by its place on the planet, an orbiting one by its orbit), the clock is
        /// set, the game is given a few frames to put everything where it is at the new time, and the craft are let go.
        /// </summary>
        static IEnumerator SetTimeCmd(Call c)
        {
            Args a = c.Args;
            if (!HighLogic.LoadedSceneHasPlanetarium || Planetarium.fetch == null) throw new ApiException("The game's clock cannot be set in this scene.");
            double now = Planetarium.GetUniversalTime(), target;
            CelestialBody body = HighLogic.LoadedScene == GameScenes.FLIGHT && FlightGlobals.ActiveVessel != null ? FlightGlobals.ActiveVessel.mainBody : FlightGlobals.GetHomeBody();
            // (the sun is judged where the craft is, or else at the launch pad, wherever the game has its space centre)
            if (!Places.Pad(out double lat, out double lon)) { lat = 0.0; lon = 0.0; }
            if (HighLogic.LoadedScene == GameScenes.FLIGHT && FlightGlobals.ActiveVessel != null) { lat = FlightGlobals.ActiveVessel.latitude; lon = FlightGlobals.ActiveVessel.longitude; }
            if (a.Has("ut")) target = a.Num("ut");
            else if (a.Has("seconds")) target = now + a.Num("seconds");
            else if (a.Has("hours")) target = now + a.Num("hours") * 3600.0;
            else if (a.Has("sun")) target = SunAt(body, lat, lon, now, a.Num("sun"), a.Bool("rising", true));
            else throw new ApiException("Give one of: ut, seconds, hours, sun (degrees above the horizon, with rising: true or false).");
            if (double.IsNaN(target)) throw new ApiException("The sun never stands " + a.Num("sun") + " degrees up there.");
            if (!(target > now + 0.5)) throw new ApiException("Only forward: the time asked for is not later than now (" + R(now, 0) + ").");
            if (TimeWarp.fetch != null && TimeWarp.CurrentRateIndex > 0) { TimeWarp.fetch.CancelAutoWarp(); TimeWarp.SetRate(0, true, false); yield return new WaitSec(0.3f); }
            var held = new List<Vessel>();
            var onPad = new HashSet<Vessel>();
            bool warped = false;
            if (HighLogic.LoadedScene == GameScenes.FLIGHT)
            {
                foreach (Vessel v in FlightGlobals.VesselsLoaded)
                    if (v != null && !v.packed) { if (v.situation == Vessel.Situations.PRELAUNCH) onPad.Add(v); held.Add(v); }
                // (The craft held on rails by the game itself, as its warp holds them: the lowest step of its warp, for the moment
                // of the jump. Put on rails by hand, as until 2026-10-18, a craft within the game's range was taken off them again
                // at the next frame (22 ms later in the log), and the clock moved on under a craft still flying by its physics, which
                // stayed where it was in space while the planet turned under it.)
                if (held.Count > 0 && TimeWarp.fetch != null)
                {
                    TimeWarp.fetch.Mode = TimeWarp.Modes.HIGH;
                    TimeWarp.SetRate(1, true, false);
                    yield return new WaitSec(0.3f);
                    warped = TimeWarp.CurrentRateIndex >= 1;
                    if (!warped)
                        throw new ApiException("The game will not hold the craft on rails here (in the air, or under thrust), so its clock cannot be set: land, splash down or be in space first.");
                }
            }
            yield return null;
            Planetarium.SetUniversalTime(target);
            // (a few frames for the planets, the sun and the craft on rails to be put where they are at the new time)
            yield return new WaitSec(0.4f);
            if (warped) TimeWarp.SetRate(0, true, false);
            yield return new WaitSec(0.5f);
            // (a craft that stood ready on the pad stands ready still: off the rails the game calls it merely landed)
            foreach (Vessel v in onPad) if (v != null && v.loaded && v.situation == Vessel.Situations.LANDED) v.situation = Vessel.Situations.PRELAUNCH;
            double after = Planetarium.GetUniversalTime();
            c.Result = new JObj().Add("ut", R(after, 1)).Add("was", R(now, 1)).Add("on_s", R(after - now, 1)).Add("held_on_rails", held.Count)
                                 .Add("sun_deg", R(SunElevation(body, lat, lon, after, after), 1));
        }

        /// <summary>
        /// How fast the sun goes round the sky at a place on a world, in radians a second, as the hour hand goes round: the world's
        /// turn on its axis (backward where its period is negative, as Real Worlds' Venus, Uranus and Pluto turn) less the sun's
        /// own way round the sky as the world (or the planet a moon goes round) goes round the sun. (Since 2026-10-20: the sun was
        /// held where it stood and the world turned forward only, once: on Venus, turning backward once in 243 days with a solar
        /// day of 117, "the sun never stands 30 degrees up there".)
        /// </summary>
        internal static double SunRate(CelestialBody body)   // FORK: R4-277 (r4) -- internal: ksp_terrain's sun read
        {
            CelestialBody sun = Planetarium.fetch != null ? Planetarium.fetch.Sun : null;
            if (body == null) return 0.0;
            double spin = body.rotates && body.rotationPeriod != 0 ? 2.0 * Math.PI / body.rotationPeriod : 0.0;
            CelestialBody planet = body;
            while (planet.referenceBody != null && planet.referenceBody != sun && planet.referenceBody != planet) planet = planet.referenceBody;
            double year = planet != sun && planet.orbit != null ? planet.orbit.period : 0.0;
            double sense = planet.orbit != null && Math.Cos(planet.orbit.inclination * Math.PI / 180.0) < 0 ? -1.0 : 1.0;
            return spin - (year > 0 ? sense * 2.0 * Math.PI / year : 0.0);
        }

        /// <summary>
        /// How high the sun stands (degrees) at a place on a planet at a time not far from now: the place carried round the
        /// planet's axis, in the direction its own east goes (so no handedness can be got backwards), by the sun's turn round its
        /// sky since now (SunRate: the world's turn less the sun's own way round it); the sun's height above the world's equator
        /// taken as it is now (it changes by a degree a day or less, a little more on a slow world over its long day).
        /// </summary>
        internal static double SunElevation(CelestialBody body, double lat, double lon, double now, double ut)
        {
            CelestialBody sun = Planetarium.fetch.Sun;
            if (body == null || sun == null || body == sun) return double.NaN;
            Vector3d axis = body.GetSurfaceNVector(90.0, 0.0).normalized, up = body.GetSurfaceNVector(lat, lon).normalized;
            Vector3d east = body.GetSurfaceNVector(lat, lon + 0.01) - up;
            Vector3d along = axis * Vector3d.Dot(up, axis), round = up - along;
            double r = round.magnitude;
            if (r < 1e-6) return Math.Asin(Math.Max(-1.0, Math.Min(1.0, Vector3d.Dot(up, (sun.position - body.position).normalized)))) * 57.29578;
            Vector3d p = round / r;
            east = (east - axis * Vector3d.Dot(east, axis) - p * Vector3d.Dot(east, p)).normalized;
            double turn = SunRate(body) * (ut - now);
            Vector3d upThen = along + r * (p * Math.Cos(turn) + east * Math.Sin(turn));
            Vector3d toSun = (sun.position - body.position).normalized;
            return Math.Asin(Math.Max(-1.0, Math.Min(1.0, Vector3d.Dot(upThen.normalized, toSun)))) * 57.29578;
        }

        /// <summary>
        /// FORK: R4-277 (r4) -- the sun at a spot on a world, for ksp_terrain and a hop's predict: how high it stands now, whether it is
        /// day, the next sunset and sunrise (seconds from now), the solar day, and with inS how high it stands so long from now. Null
        /// on the sun itself or with no planetarium. (A hop on Minmus had no way to read the sun at its target: ksp_land predict is
        /// for a landing from orbit, and was refused on the ground and in the hop.)
        /// </summary>
        internal static JObj SunRead(CelestialBody body, double lat, double lon, double inS)
        {
            CelestialBody sun = Planetarium.fetch != null ? Planetarium.fetch.Sun : null;
            if (body == null || sun == null || body == sun) return null;
            double now = Planetarium.GetUniversalTime(), e = SunElevation(body, lat, lon, now, now);
            if (double.IsNaN(e)) return null;
            var o = new JObj().Add("sun_deg", R(e, 1)).Add("daylight", e > 0);
            double rate = Math.Abs(SunRate(body));
            if (rate > 1e-12) o.Add("solar_day_s", R(2.0 * Math.PI / rate, 0));
            double set = SunAt(body, lat, lon, now, 0.0, false), rise = SunAt(body, lat, lon, now, 0.0, true);
            if (!double.IsNaN(set)) o.Add("sunset_in_s", R(set - now, 0));
            if (!double.IsNaN(rise)) o.Add("sunrise_in_s", R(rise - now, 0));
            if (double.IsNaN(set) && double.IsNaN(rise))
                o.Add("sun_note", e > 0 ? "The sun does not set here within a solar day (near a pole, or a world that does not turn)." : "The sun does not rise here within a solar day (near a pole, or a world that does not turn).");
            if (inS > 0)
            {
                double then = SunElevation(body, lat, lon, now, now + inS);
                if (!double.IsNaN(then)) o.Add("in_s", R(inS, 0)).Add("sun_deg_then", R(then, 1)).Add("daylight_then", then > 0);
            }
            return o.Add("horizon", "Heights over a flat horizon: a crater wall or a hill nearby can hide a low sun.");
        }

        /// <summary>The first time after now that the sun stands so high there, going up (or down).</summary>
        static double SunAt(CelestialBody body, double lat, double lon, double now, double degrees, bool rising)
        {
            // (a solar day, the sun's round of the sky: Venus's 117 days where the old search went round its 243-day turn once)
            double rate = Math.Abs(SunRate(body)), day = rate > 1e-12 ? 2.0 * Math.PI / rate : 21600.0;
            double step = day / 720.0, t0 = now + 1.0, e0 = SunElevation(body, lat, lon, now, t0);
            for (double t1 = t0 + step; t1 < now + day * 1.2; t1 += step)
            {
                double e1 = SunElevation(body, lat, lon, now, t1);
                bool crossed = rising ? e0 < degrees && e1 >= degrees : e0 > degrees && e1 <= degrees;
                if (crossed)
                {
                    double lo = t1 - step, hi = t1;
                    for (int n = 0; n < 30; n++)
                    {
                        double mid = 0.5 * (lo + hi), em = SunElevation(body, lat, lon, now, mid);
                        if (rising ? em < degrees : em > degrees) lo = mid; else hi = mid;
                    }
                    return hi;
                }
                t0 = t1; e0 = e1;
            }
            return double.NaN;
        }

        // FORK: cs49 -- internal: the time keeper's warp (MultiplayerHold.cs) runs it
        internal static IEnumerator WarpCmd(Call c)
        {
            Args a = c.Args;
            if (!HighLogic.LoadedSceneHasPlanetarium || TimeWarp.fetch == null) throw new ApiException("Time warp is not available in this scene.");
            // FORK: R4-445 (r5) -- the two contradict each other and into_atmosphere won without a word: a return warp given both
            // ran on into the air to 35 km and the service stage was released there at 3.5 km/s
            if (c.Args.Bool("into_atmosphere", false) && c.Args.Has("air_lead_s"))
                throw new ApiException("into_atmosphere=true and air_lead_s contradict each other: into_atmosphere=true warps on INTO the air (no stop before it), air_lead_s is how long before the air the warp stops. To stop before the atmosphere give air_lead_s alone; to warp on into it give into_atmosphere=true alone.");
            double now = Planetarium.GetUniversalTime();
            Vessel v = HighLogic.LoadedScene == GameScenes.FLIGHT ? FlightGlobals.ActiveVessel : null;
            string settleNote = null;   // FORK: R4-336 (r4) follow-up

            // FORK: R4-336 (r4) -- every loaded craft on the ground comes to rest after its unpack before a warp packs it again (a
            // crewed lander packed 1.7 s after its unpack, still rebounding on its legs, ran through the ground on rails and was lost)
            if (HighLogic.LoadedScene == GameScenes.FLIGHT && !(a.Has("rate") && a.Int("rate") == 0))
            {
                var settle = new string[2];
                yield return Pilot.GroundSettle.Wait(a.Bool("anyway", false), settle);
                if (settle[1] != null) throw new ApiException(settle[1]);
                if (settle[0] != null) Pilot.Autopilot.I.Log.Add("warp: " + settle[0], true);
                settleNote = settle[0];   // FORK: R4-336 (r4) follow-up -- in the reply too (RS1: only in the flight log)
                now = Planetarium.GetUniversalTime();
                v = FlightGlobals.ActiveVessel;
            }

            if (a.Has("rate"))
            {
                int index = (int)OrbitMath.Clamp(a.Int("rate"), 0, 7);
                if (index == 0) WarpWatch.ForgetPlainResume();   // FORK: R4-230 (r4) -- rate 0: a warp waiting for a pause to end does not go on
                // FORK: cs14 -- F17: a "warp to" still running ended first; F14: burning read before the warp, then physics warp from the start, else the physics mode an earlier physics warp left put back to rails where allowed; upstream: CancelAutoWarp, and the mode as found
                yield return FlightFixes.StopAutoWarp();
                // (read before the warp: once the game has put the craft on rails nothing burns, and it may do so before the thrust counts against it: T1, 2026-12-03)
                bool burningNow = index > 0 && FlightFixes.Burning(v);
                if (burningNow) FlightFixes.PhysicsWarp(Math.Min(index, 3));
                else
                {
                    if (index > 0) PreferRails();
                    TimeWarp.SetRate(index, false, true);
                }
                // FORK: R4-170 (r4) test fix (R4-182 test S2) -- the end is watched from the first frame: armed after the half second
                // below, a 3,071 s warp at 100,000x ran 48,000 s past its end
                double rateEnd = a.Has("ut") ? a.Num("ut") : a.Has("seconds") ? now + a.Num("seconds") : double.NaN;
                if (index > 0 && v != null) WarpWatch.ArmRate(rateEnd, a.Bool("into_atmosphere", false), v, WarpWatch.AirLeadOf(a), index);   // FORK: R4-230 (r4) -- the index
                yield return new WaitSec(0.5f);
                // FORK: cs14 -- F14: burning, or held at 1x on rails, physics warp instead, and why whenever it is physics warp; the mode "none" at 1x; the rate set, not the game's rate still easing to it; upstream: left at 1x and called "on_rails", and the rate of the moment
                bool inPhysics = burningNow || FlightFixes.RateInPhysics(v, index);
                if (inPhysics) yield return new WaitSec(0.3f);
                // FORK: R4-170 (r4) test note (check i) -- the index asked for beside the multiplier it gives ("rate" read 100 for rate 4)
                var rated = new JObj().Add("rate", TimeWarp.CurrentRateIndex).Add("rate_x", FlightFixes.RateSet()).Add("mode", FlightFixes.ModeName());
                if (TimeWarp.CurrentRateIndex != index) rated.Add("rate_asked", index);
                // FORK: R4-230 (r4) -- asked for during a pause of the warp: with an end, it starts by itself once the pause is over
                string pausedAtStart = index > 0 && TimeWarp.CurrentRateIndex == 0 ? Multiplayer.PausedNow() : null;
                if (pausedAtStart != null)
                    rated.Add("paused", pausedAtStart + (double.IsNaN(rateEnd) ? ": no warp now; a rate warp without an end (ut or seconds) does not start by itself after it, so ask again then"
                                                                                : ": this warp starts at rate " + index + " to UT " + R(rateEnd, 0) + " by itself once the pause is over"));
                if (FlightFixes.InPhysicsWarp) rated.Add("note", FlightFixes.WhyRate(v));
                // FORK: R4-170 (r4) -- a rate warp is watched: its end (seconds or ut with rate), the air, the sphere, the ground on rails
                if (index > 0 && v != null)
                {
                    // (armed above, before the half second; R4-178: air_lead_s)
                    if (!double.IsNaN(rateEnd) && Planetarium.GetUniversalTime() >= rateEnd - 0.5) rated.Add("ended", "the end asked for (UT " + R(rateEnd, 0) + ") came within the half second the warp took to start");
                    rated.Add("stops", (double.IsNaN(rateEnd) ? "" : "at UT " + R(rateEnd, 0) + " (slowing down to it); ")
                        + "30 s before the ground (on rails)" + (a.Bool("into_atmosphere", false) ? "" : ", " + WarpWatch.AirLeadOf(a) + " s before the atmosphere") + ", at a sphere-of-influence change, and when a ksp_wait's until is met; each stop is a flight event");
                }
                if (settleNote != null) rated.Add("ground_settle", settleNote);   // FORK: R4-336 (r4) follow-up
                c.Result = rated;
                yield break;
            }

            double target = double.NaN;
            double lead = a.Num("lead_s", 0);
            // FORK: R4-51 (r4) -- warp to soi: the body it leaves, to check at the end that the craft really left it
            CelestialBody soiFrom = null;
            if (a.Has("ut")) target = a.Num("ut");
            else if (a.Has("seconds")) target = now + a.Num("seconds");
            else
            {
                if (v == null) throw new ApiException("Give 'seconds' or 'ut' (the 'to' option needs a vessel in flight).");
                Orbit orbit = v.orbit;
                switch ((a.Str("to") ?? "").ToLowerInvariant())
                {
                    case "apoapsis": case "ap": target = now + orbit.timeToAp; break;
                    case "periapsis": case "pe": target = now + orbit.timeToPe; break;
                    case "node": case "maneuver":
                        if (v.patchedConicSolver == null || v.patchedConicSolver.maneuverNodes.Count == 0) throw new ApiException("There is no maneuver node to warp to.");
                        target = v.patchedConicSolver.maneuverNodes[0].UT;
                        if (!a.Has("lead_s")) lead = 60;
                        break;
                    case "soi": case "soi_change":
                        if (orbit.patchEndTransition == Orbit.PatchTransitionType.FINAL) throw new ApiException("This trajectory never leaves " + Places.Name(orbit.referenceBody) + "'s sphere of influence.");
                        target = orbit.EndUT + 5;
                        soiFrom = orbit.referenceBody;
                        break;
                    default: throw new ApiException("Give one of: to (apoapsis|periapsis|node|soi), seconds, ut, or rate (0-7).");
                }
            }
            target -= lead;
            // FORK: cs70 (r4) phase 2 test fix (test-14 A3) -- the shared alarms: the end cut to 60 s before the next, refused inside it
            string alarmStop = Multiplayer.AlarmStop(now, ref target);
            // FORK: R4-72 (r4) -- a warp by time (seconds, ut, apoapsis) stops 30 s before the craft enters the atmosphere on the way,
            // as the game stops at a sphere-of-influence change: warp seconds=149000 carried a probe into the air at 3,015 m/s
            string airStop = null;
            // FORK: R4-72 (r4) -- a warp that starts above the atmosphere never goes on inside it (unless into_atmosphere): the
            // entry is checked again as the warp goes, against the orbit of the moment (a dropped stage still burning pushed a
            // probe from periapsis +35 to -250 km during a warp, and the entry came 150 s before the one computed at the start),
            // and the warp stops at the air at the latest. Before, the game's own stop at 70 km read as "rails refused" and the
            // warp went on in 4x physics warp to the ground.
            bool intoAir = a.Bool("into_atmosphere", false);
            double airLead = WarpWatch.AirLeadOf(a);   // FORK: R4-178 (r4) -- 180 s by default, air_lead_s
            CelestialBody airBody = v != null ? v.orbit.referenceBody : null;
            bool aboveAir = v != null && !v.LandedOrSplashed && airBody != null && airBody.atmosphere && v.altitude > airBody.atmosphereDepth;
            if (v != null && !v.LandedOrSplashed && !intoAir)
            {
                // FORK: R4-178 (r4) -- 120 s before the air (was 30): an AI that thought 70 s after a warp's 30 s stop
                // found its capsule burnt, the decoupler with it
                double entry = AtmosphereEntryUT(v.orbit, now, target);
                if (!double.IsNaN(entry) && entry - airLead < target)
                {
                    target = Math.Max(now + 1, entry - airLead);
                    airStop = "stopped " + airLead + " s before the craft enters " + Places.Name(v.orbit.referenceBody) + "'s atmosphere (UT " + R(entry, 0) + "); into_atmosphere=true warps on";
                }
            }
            // FORK: R4-159 (r4) -- nor into the ground: a warp by seconds on a Minmus descent (periapsis -1 km) hit 3,123 m terrain at
            // 176 m/s. It stops 30 s before the path meets the terrain (turning under the craft), checked again as the warp goes
            string groundStop = null, groundWhat = null;
            string chargeStop = null;   // FORK: R4-153 (r4)
            bool chargeWatch = a.Bool("charge_stop", true);
            double chargeTarget = double.NaN;
            if (v != null && !v.LandedOrSplashed && v.situation != Vessel.Situations.PRELAUNCH)
            {
                double impact = WarpWatch.ImpactUT(v.orbit, now, target, out double ground, out double glat, out double glon);
                if (!double.IsNaN(impact) && impact - 30 < target)
                {
                    target = Math.Max(now, impact - 30);
                    groundWhat = WarpWatch.GroundText(v, impact, ground, glat, glon, now);
                    groundStop = "stopped 30 s before " + groundWhat;
                }
            }
            if (target - now < 1.0)
            {
                var nothing = new JObj().Add("warped_s", 0).Add("note", groundWhat != null ? "nothing to warp: " + groundWhat + ", and a warp ends 30 s before that" : "already at or past that time");
                if (settleNote != null) nothing.Add("ground_settle", settleNote);   // FORK: R4-336 (r4) follow-up
                c.Result = nothing;
                yield break;
            }

            host.Note("time warp for " + KSPUtil.PrintTimeCompact(target - now, false));
            float timeout = (float)OrbitMath.Clamp(a.Num("timeout_s", 120), 5, 600);
            // FORK: cs14 -- F11: right after a burn, the g-force dies away first; at once otherwise, and on rails
            yield return FlightFixes.SettleAfterBurn(v);
            float started = Time.realtimeSinceStartup;
            bool resuming = Math.Abs(target - lastWarpTarget) < 2.0 && TimeWarp.CurrentRateIndex > 0 && TimeWarp.WarpMode == TimeWarp.Modes.HIGH;
            // FORK: cs14 -- F17: the last "warp to" ended first, and none asked for while burning, when physics warp runs alone, below; upstream: CancelAutoWarp, then WarpTo in the same frame
            bool burning = !resuming && FlightFixes.Burning(v);
            if (!resuming)
            {
                yield return FlightFixes.StopAutoWarp();
                if (!burning) { PreferRails(); WarpWatch.WarpTo(target); }
            }
            lastWarpTarget = target;
            float lastProgressCheck = started;
            double lastUT = now;
            bool physicsFallback = false;
            // FORK: cs14 -- F11: how many times rails were asked for again from 4x physics warp; F14: game time at the start, for the note
            int railsAgain = 0;
            double startedUT = Planetarium.GetUniversalTime();
            // FORK: cs14 -- F14: with the throttle on and an engine lit, physics warp from the start: on rails the engines do not burn, and the game may allow rails before the thrust has built
            if (burning) { physicsFallback = true; FlightFixes.PhysicsWarp(3); }
            int settleTries = 0;
            string stopped = null;
            int firstEvent = Autopilot.I.Log.LastId;
            double baseTarget = target;   // FORK: R4-153 (r4) -- the end without a charge cut
            // FORK: R4-185 (r4) -- warped_s counts the time gone forward frame by frame; the clock set back meanwhile (ksp_sim spawn put a
            // sandbox clock 19,439 s back, the reply read warped_s -4,594.8) is told apart
            double seenUT = now, forwardS = 0, backS = 0;
            Action clockStep = () =>
            {
                double t = Planetarium.GetUniversalTime();
                if (t >= seenUT) forwardS += t - seenUT; else backS += seenUT - t;
                seenUT = t;
            };
            while (stopped == null)
            {
                WarpWatch.OwnByWarpCmd();   // FORK: R4-159 (r4) -- this loop watches its own warp
                yield return null;
                clockStep();
                double ut = Planetarium.GetUniversalTime();
                if (ut >= target - 0.5) { stopped = "arrived"; break; }
                // FORK: R4-347 (r4) -- a shared alarm set while this warp runs (another game's burn): the end cut to 60 s before it, as
                // at the start. This loop owns the warp, so the watch's own re-cut waited, and LunaMultiplayer's stop lost to the warp-to:
                // a warp ran 50,888 s past such a stop, across a sphere change, and the server set the clock back
                if (Multiplayer.Connected)
                {
                    double cutTo = target;
                    double alarmAt = Multiplayer.AlarmCut(ut, ref cutTo, out string alarmWho);
                    if (!double.IsNaN(alarmAt) && cutTo < target - 0.5)
                    {
                        target = cutTo;
                        baseTarget = Math.Min(baseTarget, target);
                        alarmStop = "cut to UT " + Math.Round(target) + ", 60 s before " + alarmWho + ", set while this warp ran: every warp stops there; warp on once it has passed (status warp_gate.alarms)";
                        Autopilot.I?.Log.Add("warp cut to UT " + Math.Round(target) + ": " + alarmWho + " was set while the warp ran (every warp stops 60 s before a shared alarm)", true);   // (quiet: a loud line would end this warp at once)
                        if (target <= ut + 1) { stopped = "alarm"; break; }
                        // (KSP ignores a warp-to while another runs: the running one stopped first, as F17)
                        yield return FlightFixes.StopAutoWarp();
                        PreferRails();
                        WarpWatch.WarpTo(target);
                        continue;
                    }
                }
                if (Time.realtimeSinceStartup - started > timeout) { stopped = "still warping"; break; }
                if (c.Abandoned) { stopped = "abandoned"; break; }
                // FORK: R4-145 (r4) -- nor a warp; upstream: Log.LastId
                if (Autopilot.I.Log.LastLoudId > firstEvent && a.Bool("stop_on_event", true)) { stopped = "flight event"; break; }
                // (the player has said something: the AI is given it now, and a warp on rails goes on by itself meanwhile)
                // FORK: R4-51 (r4) -- stop_on_chat false (a flight plan's warp step): the plan goes on, the AI reads the chat in its own wait
                if (ChatApi.Waiting > 0 && a.Bool("stop_on_chat", true)) { stopped = "still warping"; break; }
                // FORK: R4-72 (r4) -- started above the air: stop on reaching it, whatever the target
                Vessel airCraft = aboveAir && !intoAir ? FlightGlobals.ActiveVessel : null;
                if (airCraft != null && airCraft.orbit.referenceBody == airBody && airCraft.altitude <= airBody.atmosphereDepth)
                {
                    stopped = "atmosphere";
                    airStop = "stopped on entering " + Places.Name(airBody) + "'s atmosphere at " + R(airCraft.altitude / 1000, 1) + " km (UT " + R(ut, 0) +
                              "): the orbit changed during the warp and the entry came sooner than computed at the start; into_atmosphere=true warps on";
                    break;
                }
                // FORK: R4-153 (r4) -- the charge, every frame: a warp that would run the battery down ends at 5 % of it, once that
                // comes within the look-ahead (8 s of real time at this rate, 300 game seconds at least); the cut is lifted again when
                // the charge no longer falls toward it (review 2026-12-11: a reading in a shadow cut a warp for good). charge_stop=false: none
                Vessel eCraft = chargeWatch ? FlightGlobals.ActiveVessel : null;
                if (eCraft != null)
                {
                    double chargeAt = WarpWatch.ChargeStopUT(eCraft, ut, Time.realtimeSinceStartup, out string chargeWhy);
                    // (retest H2 (b): a cut stands until "not falling" has held a while above 10 % of the capacity: one reading lifted it
                    // with 7 of 10 EC left, and the probe ran flat on the way to the apoapsis)
                    bool mayLift = chargeStop != null && WarpWatch.ChargeMayLift(eCraft, chargeAt, ut, Time.realtimeSinceStartup);
                    if (chargeStop != null && double.IsNaN(chargeAt) && !mayLift && !double.IsNaN(chargeTarget)) chargeAt = chargeTarget;
                    double ahead = Math.Max(300, Math.Max(1.0, TimeWarp.CurrentRate) * 8);
                    // (check H2: once cut, the cut stays while the charge still falls toward the floor before the end: the look-ahead
                    // shrinks as the warp slows for the cut, and lifting the cut on that alone made it go on and stop four times)
                    bool cut = !double.IsNaN(chargeAt) && chargeAt < baseTarget - 1 && (chargeStop != null || chargeAt < ut + ahead);
                    double want = cut ? Math.Max(ut + 1, chargeAt) : baseTarget;
                    if (!cut && chargeStop != null && Math.Abs(want - target) <= 0.5) chargeStop = null;
                    // (the estimate moves a little from frame to frame: a new end only when it clearly differs)
                    if (Math.Abs(want - target) > Math.Max(1.0, 0.05 * Math.Max(0, Math.Min(want, target) - ut)))
                    {
                        if (cut)
                        {
                            if (chargeStop == null) Autopilot.I.Log.Add("warp: ending early, " + chargeWhy, true);
                            chargeStop = "stopped early: " + chargeWhy;
                            chargeTarget = want;
                        }
                        else if (chargeStop != null)
                        {
                            Autopilot.I.Log.Add("warp: going on to the end asked for: the charge no longer falls toward empty" + WarpWatch.ChargeNow(eCraft, " (") + (WarpWatch.ChargeNow(eCraft, "").Length > 0 ? ")" : ""), true);
                            chargeStop = null;
                        }
                        target = want;
                        lastWarpTarget = target;
                        if (!physicsFallback && TimeWarp.WarpMode == TimeWarp.Modes.HIGH && TimeWarp.CurrentRateIndex > 0)
                        {
                            yield return FlightFixes.StopAutoWarp();
                            PreferRails();
                            WarpWatch.WarpTo(target);
                        }
                        if (Planetarium.GetUniversalTime() >= target - 0.5) { stopped = "arrived"; break; }
                    }
                }
                if (Time.realtimeSinceStartup - lastProgressCheck > 3f)
                {
                    // FORK: R4-72 (r4) -- the entry again, from the orbit of the moment: 30 s before it at the latest
                    if (airCraft != null && airCraft.orbit.referenceBody == airBody)
                    {
                        double entryNow = AtmosphereEntryUT(airCraft.orbit, ut, target);
                        if (!double.IsNaN(entryNow) && entryNow - airLead < target - 1)   // FORK: R4-178 (r4) -- 120 s (was 30)
                        {
                            target = Math.Max(ut + 1, entryNow - airLead);
                            lastWarpTarget = target;
                            airStop = "stopped " + airLead + " s before the craft enters " + Places.Name(airBody) + "'s atmosphere (UT " + R(entryNow, 0) +
                                      ", found during the warp: the orbit changed after it began); into_atmosphere=true warps on";
                            if (!physicsFallback && TimeWarp.WarpMode == TimeWarp.Modes.HIGH && TimeWarp.CurrentRateIndex > 0)
                            {
                                yield return FlightFixes.StopAutoWarp();
                                PreferRails();
                                WarpWatch.WarpTo(target);
                            }
                            if (Planetarium.GetUniversalTime() >= target - 0.5) { stopped = "arrived"; break; }
                        }
                    }
                    // FORK: R4-159 (r4) -- the ground again, from the orbit of the moment
                    Vessel gCraft = FlightGlobals.ActiveVessel;
                    if (gCraft != null && !gCraft.LandedOrSplashed)
                    {
                        double impactNow = WarpWatch.ImpactUT(gCraft.orbit, ut, target, out double gNow, out double laNow, out double loNow);
                        if (!double.IsNaN(impactNow) && impactNow - 30 < target - 1)
                        {
                            target = Math.Max(ut + 1, impactNow - 30);
                            lastWarpTarget = target;
                            groundStop = "stopped 30 s before " + WarpWatch.GroundText(gCraft, impactNow, gNow, laNow, loNow, ut) + ", found during the warp: the orbit changed after it began";
                            if (!physicsFallback && TimeWarp.WarpMode == TimeWarp.Modes.HIGH && TimeWarp.CurrentRateIndex > 0)
                            {
                                yield return FlightFixes.StopAutoWarp();
                                PreferRails();
                                WarpWatch.WarpTo(target);
                            }
                            if (Planetarium.GetUniversalTime() >= target - 0.5) { stopped = "arrived"; break; }
                        }
                    }
                    // KSP refuses on-rails warp in atmosphere or under thrust; fall back to 4x physics warp.
                    // FORK: R4-230 (r4) -- not while a pause of the warp holds it at 1x: the watch sets it going again after the pause
                    if (!physicsFallback && ut - lastUT < 6.0 && TimeWarp.CurrentRateIndex == 0 && !WarpWatch.PlainResumeWaiting && Multiplayer.PausedNow() == null)
                    {
                        Vessel craft = FlightGlobals.ActiveVessel;
                        // FORK: R4-421 (r5) -- no craft in focus: nothing refuses rails there (no air, no thrust), so a warp standing
                        // at 1x is a pause that just ended or a server's hold, never a reason for physics warp: ask again, every time
                        if (craft == null || (craft.LandedOrSplashed && settleTries++ < 5))
                        {
                            // A vessel on the ground may warp on rails once it has stopped rocking; ask again.
                            // FORK: cs14 -- F17: the last "warp to" ended first; upstream: CancelAutoWarp, then WarpTo in the same frame
                            yield return FlightFixes.StopAutoWarp();
                            PreferRails();
                            WarpWatch.WarpTo(target);
                        }
                        else
                        {
                            physicsFallback = true;
                            // FORK: cs14 -- F14: the game's physics mode put on first; upstream: TimeWarp.SetRate(3) in whatever mode, held at 1x on rails under thrust
                            FlightFixes.PhysicsWarp(3);
                        }
                    }
                    // FORK: cs14 -- F11: in 4x physics warp, rails asked for again once the craft coasts out of the air; F17: the last "warp to" ended first
                    // FORK: R4-421 (r5) -- also when the craft is gone from focus (left for the Space Center during the warp)
                    else if (physicsFallback && railsAgain < 3 && (FlightGlobals.ActiveVessel == null || FlightFixes.Coasting(FlightGlobals.ActiveVessel)))
                    {
                        railsAgain++;
                        physicsFallback = false;
                        yield return FlightFixes.StopAutoWarp();
                        TimeWarp.SetRate(0, true, false);
                        PreferRails();
                        WarpWatch.WarpTo(target);
                    }
                    lastProgressCheck = Time.realtimeSinceStartup;
                    // FORK: R4-153 (r4) -- the end the warp keeps when no charge cut is on: the air and ground stops just found go into it
                    if (chargeStop == null) baseTarget = target;
                    else if (target < chargeTarget - 0.5) baseTarget = Math.Min(baseTarget, target);
                    lastUT = ut;
                }
            }
            WarpWatch.ReleaseWarpCmd();   // FORK: R4-159 (r4) -- a warp left running is the watch's from here
            // FORK: R4-230 (r4) -- a warp waiting for a pause goes on by itself only when this call left it so (its slice ran out, or an
            // event came): ended for a reason of its own (the air, the ground, cancelled) it does not
            if (stopped != "still warping" && stopped != "flight event") WarpWatch.ForgetPlainResume();
            // On-rails auto-warp stops itself at the target, so a slow warp may simply be left running.
            bool leaveRunning = stopped == "still warping" && !physicsFallback;
            if (!leaveRunning && (stopped != "arrived" || physicsFallback || TimeWarp.CurrentRateIndex != 0))
            {
                TimeWarp.fetch.CancelAutoWarp();
                TimeWarp.SetRate(0, true, false);
                lastWarpTarget = double.NaN;
            }
            // FORK: cs14 -- F24: an ended warp answers once the game's rate has eased to 1x and the craft is off rails, at most 5 s; it said "arrived" while the warp still slowed, and a staging step after it was refused
            if (!leaveRunning) yield return FlightFixes.WaitWarpDown();
            for (int n = 0; n < 5; n++) yield return null;
            clockStep();
            // FORK: R4-185 (r4) test note (T5) -- a few seconds back at a warp's end is the game trimming its overshoot (3.1 s after a
            // 259,200 s warp): netted, not told; 30 s or more is something else setting the clock back
            bool setBack = backS >= 30.0;
            var o = new JObj().Add("stopped_because", stopped).Add("warped_s", R(setBack ? forwardS : forwardS - backS, 1)).Add("ut", R(Planetarium.GetUniversalTime(), 1));
            if (setBack) o.Add("clock_set_back_s", R(backS, 1)).Add("clock_note", "the game clock was set back " + R(backS, 0) + " s during this warp (a spawn, a quickload or a sync): warped_s counts only the time gone forward");
            if (airStop != null) o.Add("atmosphere", airStop);  // FORK: R4-72 (r4)
            if (alarmStop != null) o.Add("alarm", alarmStop);    // FORK: cs70 (r4) phase 2 test fix
            if (groundStop != null) o.Add("ground", groundStop);  // FORK: R4-159 (r4)
            if (settleNote != null) o.Add("ground_settle", settleNote);   // FORK: R4-336 (r4) follow-up -- the wait before the warp
            // FORK: R4-153 (r4) -- with the charge at the stop (check H2: the text said 5 % where the warp had stopped at 1 %)
            if (chargeStop != null)
            {
                Vessel cv = FlightGlobals.ActiveVessel;
                string atStop = "";
                if (cv != null)
                {
                    cv.GetConnectedResourceTotals(PartResourceLibrary.ElectricityHashcode, out double ecNow, out double ecMax);
                    if (ecMax > 0) atStop = "; at the stop " + Math.Round(ecNow, 1) + " of " + Math.Round(ecMax, 1) + " EC (" + Math.Round(100 * ecNow / ecMax) + " %)";
                }
                o.Add("charge", chargeStop + atStop);
            }
            if (stopped == "still warping")
                // FORK: R4-196 (r4) -- the end as a UT, and the next call to it by ut: seconds count from each call (a warp re-sent with the
                // same seconds every 30 s ran 8.7 million s past its end)
                o.Add("remaining_s", R(target - Planetarium.GetUniversalTime(), 0)).Add("target_ut", R(target, 1)).Add("next", (leaveRunning ? (WarpWatch.PlainResumeWaiting ? "The warp waits (a pause, or another player's hold, turn or warp: see 'paused') and goes on by itself when that ends; to keep waiting, call warp again with ut="   // FORK: R4-230 (r4); R4-239 (r4)
                                                                     : "The warp is still running and will stop by itself; to keep waiting, call warp again with ut=") : "To continue, call warp again with ut=")
                    + R(target, 1).ToString(System.Globalization.CultureInfo.InvariantCulture) + (a.Has("seconds") ? " (not the same seconds: they count from each call, and the end would move on)." : " (or the same arguments)."));
            if (WarpWatch.PlainResumeWaiting) o.Add("paused", WarpWatch.PlainResumeText());   // FORK: R4-230 (r4)
            // FORK: cs14 -- F11: what the game refused rails for, as measured; upstream: "on-rails warp was not allowed here (atmosphere or thrust), used 4x physics warp"
            if (physicsFallback) o.Add("note", FlightFixes.WhyPhysics(FlightGlobals.ActiveVessel, railsAgain, Planetarium.GetUniversalTime() - startedUT, Time.realtimeSinceStartup - started));
            else if (railsAgain > 0) o.Add("note", FlightFixes.RailsAfterAll);
            if (ChatApi.Waiting > 0) o.Add("player_messages", ChatApi.Take());
            // FORK: cs33 -- the server chat's new lines
            if (Multiplayer.ChatWaiting > 0) o.Add("server_chat", Multiplayer.TakeChat());
            List<object> events = Autopilot.I.Log.Since(firstEvent, 20);
            if (events.Count > 0) o.Add("events", events);
            // FORK: cs18 -- sec. 3.10: the events of the warp not given here, as in wait
            int notShown = Autopilot.I.Log.NotShown(firstEvent, events.Count);
            if (notShown > 0) o.Add("events_not_shown", notShown);
            if (HighLogic.LoadedScene == GameScenes.FLIGHT && FlightGlobals.ActiveVessel != null) o.Add("vessel", Brief(FlightGlobals.ActiveVessel));
            c.Result = o;
            // FORK: R4-51 (r4) -- arrived at the predicted change but still in the same sphere of influence (the trajectory changed on
            // the way): an error, so a flight plan stops here instead of flying its next steps around the wrong body
            Vessel after = HighLogic.LoadedScene == GameScenes.FLIGHT ? FlightGlobals.ActiveVessel : null;
            // FORK: R4-153 (r4) test fix (check R) -- a warp to soi that ended early for the charge says so (it read "reached the
            // predicted sphere-of-influence change ... the trajectory changed", 590 s before the change)
            if (soiFrom != null && chargeStop != null && after != null && after.mainBody == soiFrom)
                c.Error = "warp to soi: " + chargeStop + "; the craft is still in " + Places.Name(soiFrom) + "'s sphere of influence (set the probe core to hibernate in warp, or charge_stop=false).";
            else if (soiFrom != null && groundStop != null && after != null && after.mainBody == soiFrom)
                c.Error = "warp to soi: " + groundStop + "; the craft is still in " + Places.Name(soiFrom) + "'s sphere of influence.";   // FORK: R4-159 (r4)
            else if (soiFrom != null && lead < 5 && stopped == "arrived" && after != null && after == v && after.mainBody == soiFrom)
                c.Error = "warp to soi: reached the predicted sphere-of-influence change (UT " + R(target + lead, 0) + ") but the craft is still in "
                    + Places.Name(soiFrom) + "'s sphere of influence; the trajectory changed on the way. Check the orbit (ksp_vessel), then plan again.";
        }

        // ---------------------------------------------------------------- bodies, vessels, targets

        static object Bodies(Args a)
        {
            if (FlightGlobals.Bodies == null) throw new ApiException("No game is loaded.");
            string only = a.Str("name");
            CelestialBody wanted = string.IsNullOrEmpty(only) ? null : Places.Body(only);
            var list = new List<object>();
            foreach (CelestialBody b in FlightGlobals.Bodies)
            {
                if (!string.IsNullOrEmpty(only) && b != wanted) continue;
                var o = new JObj();
                o.Add("name", Places.Name(b));
                if (b.orbit != null && b.referenceBody != null && b.referenceBody != b) o.Add("orbits", Places.Name(b.referenceBody));
                o.Add("radius_m", R(b.Radius, 0));
                o.Add("surface_gravity", R(b.GeeASL * 9.80665, 2));
                o.Add("mu", b.gravParameter);
                if (!double.IsInfinity(b.sphereOfInfluence)) o.Add("soi_m", R(b.sphereOfInfluence, 0));
                o.Add("atmosphere_m", b.atmosphere ? b.atmosphereDepth : 0);
                if (b.atmosphere && b.atmosphereContainsOxygen) o.Add("oxygen", true);
                double low = b.atmosphere ? b.atmosphereDepth + 10000 : Math.Max(10000, Math.Round(b.Radius * 0.05 / 1000) * 1000);
                o.Add("low_orbit_m", low);
                o.Add("low_orbit_speed", R(OrbitMath.CircularSpeed(b, b.Radius + low), 0));
                o.Add("rotation_period_s", R(b.rotationPeriod, 0));
                if (b.orbit != null && b.referenceBody != null && b.referenceBody != b)
                    o.Add("orbit", new JObj().Add("sma_m", R(b.orbit.semiMajorAxis, 0)).Add("period_s", R(b.orbit.period, 0)).Add("inclination_deg", R(b.orbit.inclination, 2)).Add("eccentricity", R(b.orbit.eccentricity, 3)));
                if (!string.IsNullOrEmpty(only))
                {
                    var moons = new List<object>();
                    foreach (CelestialBody m in b.orbitingBodies) moons.Add(Places.Name(m));
                    if (moons.Count > 0) o.Add("satellites", moons);
                    o.Add("has_surface", b.hasSolidSurface);
                    o.Add("ocean", b.ocean);
                    if (b.rotates && b.rotationPeriod != 0)
                    {
                        // (a world turning backward, as Venus does in Real Worlds, has one too, flown the other way round)
                        double sync = Math.Pow(b.gravParameter * Math.Pow(Math.Abs(b.rotationPeriod) / (2 * Math.PI), 2), 1.0 / 3.0) - b.Radius;
                        if (sync + b.Radius < b.sphereOfInfluence) { o.Add("synchronous_orbit_m", R(sync, 0)); if (b.rotationPeriod < 0) o.Add("turns_backward", true); }
                    }
                }
                list.Add(o);
            }
            if (list.Count == 0) throw new ApiException("No body named '" + only + "'.");
            return list;
        }

        static object Vessels(Args a)
        {
            if (FlightGlobals.Vessels == null) throw new ApiException("No game is loaded.");
            bool debris = a.Bool("include_debris", false);
            Vessel active = HighLogic.LoadedScene == GameScenes.FLIGHT ? FlightGlobals.ActiveVessel : null;
            var list = new List<object>();
            foreach (Vessel v in FlightGlobals.Vessels)
            {
                if (v == null) continue;
                if (!debris && (v.vesselType == VesselType.Debris || v.vesselType == VesselType.SpaceObject || v.vesselType == VesselType.Flag || v.vesselType == VesselType.Unknown || v.vesselType == VesselType.DroppedPart)) continue;
                var o = new JObj();
                o.Add("name", v.GetDisplayName());
                o.Add("id", v.persistentId);
                o.Add("guid", Guid8(v));   // FORK: R4-106 (r4)
                o.Add("type", v.vesselType.ToString().ToLowerInvariant());
                o.Add("situation", v.situation.ToString());
                o.Add("body", Places.Name(v.mainBody));
                if (v == active) o.Add("active", true);
                if (v.LandedOrSplashed) { o.Add("lat", R(v.latitude, 3)); o.Add("lon", R(v.longitude, 3)); }
                else if (v.orbit != null)
                {
                    if (v.orbit.eccentricity < 1.0) o.Add("apoapsis_m", R(v.orbit.ApA, 0));
                    o.Add("periapsis_m", R(v.orbit.PeA, 0));
                    o.Add("inclination_deg", R(v.orbit.inclination, 2));
                }
                if (active != null && v != active && v.mainBody == active.mainBody) o.Add("distance_m", R((v.GetWorldPos3D() - active.GetWorldPos3D()).magnitude, 0));
                // FORK: cs12 -- each launch: launched, launched_ut, mission_time, crew
                TrackingApi.Launch(o, v);
                list.Add(o);
            }
            // FORK: R4-37 (r4) -- a destroyed craft is gone from the list (a spent stage that fell on the pad left no trace)
            if (debris) return new JObj().Add("vessels", list).Add("destroyed", VesselLosses.List());
            return list;
        }

        /// <summary>Find a vessel by name (exact, then partial) or by the id the vessels list gives, which tells same-named vessels apart.</summary>
        /// <summary>FORK: R4-155 (b) (r4) test note (check G2) -- the game's save check in words (NOT_IN_ATMOSPHERE read as if the craft were not in the air).</summary>
        static string SaveStatusWords(ClearToSaveStatus s)
        {
            switch (s)
            {
                case ClearToSaveStatus.NOT_IN_ATMOSPHERE: return "the craft is in the air";
                case ClearToSaveStatus.NOT_WHILE_ABOUT_TO_CRASH: return "the craft is about to hit the ground";
                case ClearToSaveStatus.NOT_WHILE_MOVING_OVER_SURFACE: return "the craft is moving over the ground";
                case ClearToSaveStatus.NOT_WHILE_THROTTLED_UP: return "the throttle is up";
                case ClearToSaveStatus.NOT_UNDER_ACCELERATION: return "the craft is accelerating";
                case ClearToSaveStatus.NOT_WHILE_ON_A_LADDER: return "a kerbal is on a ladder";
                case ClearToSaveStatus.ORBIT_EVENT_IMMINENT: return "an orbit event (a sphere change) is moments away";
                default: return "the game refuses";
            }
        }

        /// <summary>FORK: R4-106 (r4) -- the first 8 hex digits of the craft's GUID: the same in every game of a LunaMultiplayer server and
        /// across a dock of other craft to it, where the persistent id (id) differs between games.</summary>
        public static string Guid8(Vessel v) => v.id.ToString("N").Substring(0, 8);

        /// <summary>A craft by its persistent id, its guid (whole or the first 8 or more hex digits), its whole name, or a part of its
        /// name. FORK: R4-345 (r4) -- a name more than one craft has is refused with each one's guid, unless exactly one of them is
        /// at <paramref name="preferOn"/> (a landing beside a craft: the one on that world); <paramref name="skip"/> (the craft being
        /// flown, for a landing beside another) is never taken by name.</summary>
        public static Vessel FindVessel(string name, CelestialBody preferOn = null, Vessel skip = null)
        {
            Vessel partial = null;
            name = (name ?? "").Trim();
            if (uint.TryParse(name, out uint id))
                foreach (Vessel v in FlightGlobals.Vessels)
                    if (v != null && v.persistentId == id) return v;
            // FORK: R4-106 (r4) -- a GUID, whole or its first 8 (or more) hex digits, when exactly one craft has it
            string hex = name.Replace("-", "").ToLowerInvariant();
            if (hex.Length >= 8 && hex.Length <= 32 && System.Text.RegularExpressions.Regex.IsMatch(hex, "^[0-9a-f]+$"))
            {
                Vessel byGuid = null;
                int hits = 0;
                foreach (Vessel v in FlightGlobals.Vessels)
                    if (v != null && v.id.ToString("N").StartsWith(hex, StringComparison.Ordinal)) { byGuid = v; hits++; }
                if (hits == 1) return byGuid;
            }
            // FORK: R4-345 (r4) -- a name that more than one craft has is refused with each one's id: the first in the game's list was
            //   taken silently (two craft of one name on a server, one in Kerbin orbit and one at Minmus). The
            //   same for a part of a name that several craft have when none has the whole name.
            var exact = new List<Vessel>();
            var partials = new List<Vessel>();
            foreach (Vessel v in FlightGlobals.Vessels)
            {
                if (v == null || (skip != null && v == skip)) continue;
                string shown = v.GetDisplayName();
                if (shown.Equals(name, StringComparison.OrdinalIgnoreCase)) exact.Add(v);
                else if (name.Length > 0 && shown.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0) partials.Add(v);
            }
            if (exact.Count == 1) return exact[0];
            if (exact.Count > 1 && preferOn != null)
            {
                var there = exact.FindAll(x => x.mainBody == preferOn);
                if (there.Count == 1) return there[0];
            }
            if (exact.Count > 1) throw new ApiException(exact.Count + " craft are named '" + name + "': give the one you mean by its id (guid): " + ListForChoice(exact) + ".");
            if (partials.Count == 1) partial = partials[0];
            else if (partials.Count > 1) throw new ApiException("'" + name + "' is part of the names of " + partials.Count + " craft and no craft has that whole name: give the whole name or the id (guid): " + ListForChoice(partials) + ".");
            return partial;
        }

        /// <summary>FORK: R4-345 (r4) -- craft to choose from: name, guid (first 8 hex digits), body and situation; the active craft
        /// marked; at most 8 named.</summary>
        static string ListForChoice(List<Vessel> craft)
        {
            var parts = new List<string>();
            foreach (Vessel v in craft)
            {
                if (parts.Count == 8) { parts.Add("and " + (craft.Count - 8) + " more (ksp_vessels lists them)"); break; }
                string where = v.mainBody != null ? Places.Name(v.mainBody) : "?";
                parts.Add("'" + v.GetDisplayName() + "' guid " + Guid8(v) + " (" + where + ", " + v.situation.ToString().ToLowerInvariant().Replace('_', ' ')
                          + (v == FlightGlobals.ActiveVessel ? ", the craft you fly" : "") + ")");
            }
            return string.Join("; ", parts.ToArray());
        }

        static object SetTarget(Args a)
        {
            Vessel v = FlightApi.Active();
            string name = a.Require("name").Trim();
            if (name.Equals("none", StringComparison.OrdinalIgnoreCase) || name.Equals("clear", StringComparison.OrdinalIgnoreCase))
            {
                FlightGlobals.fetch.SetVesselTarget(null, true);
                DockApi.Want(null);   // FORK: R4-426 (r5)
                return new JObj().Add("target", null);
            }
            CelestialBody body = Places.Body(name);
            if (body != null)
            {
                if (body == v.mainBody) throw new ApiException("You are already orbiting " + Places.Name(body) + "; it cannot be the target.");
                FlightGlobals.fetch.SetVesselTarget(body, true);
            }
            else
            {
                Vessel other = FindVessel(name);
                if (other == null) throw new ApiException("No body or vessel named '" + name + "'. Use bodies or vessels to list them.");
                if (other == v) throw new ApiException("A vessel cannot target itself.");
                // FORK: R4-426 (r5) -- port: the craft's docking port as the target (the game's "Set as Target" on a port)
                string port = a.Str("port");
                if (!string.IsNullOrEmpty(port))
                {
                    ModuleDockingNode node = DockApi.NamedPort(other, port, false);
                    // (the craft first, so that it stays the target when the game lets go of the port)
                    // (the game let go of a port targeted from 201 m within a frame, and then had NO target; how near it keeps one was not
                    // measured, 180 m is a guess on the safe side: from farther out the
                    // craft is made the game's target and the port is kept by the bridge alone)
                    double away = ((Vector3d)node.nodeTransform.position - (Vector3d)v.GetWorldPos3D()).magnitude;
                    FlightGlobals.fetch.SetVesselTarget(other, true);
                    if (away < 180) FlightGlobals.fetch.SetVesselTarget(node, true);
                    DockApi.Want(node);
                    host.Note("target: " + DockApi.PortName(node) + " of " + other.GetDisplayName());
                    return new JObj().Add("target", v.targetObject != null ? FlightApi.TargetInfo(v) : null).Add("target_port", DockApi.PortName(node))
                        .Add("note", away < 180 ? "The port is the game's target, and the bridge remembers it: ksp_plan approach and ksp_dock use it until another target is set."
                            : "The game keeps a docking port as its own target only close by (one set from 201 m was let go at once; this one is " + Math.Round(away) + " m away), so the craft is the game's target and the bridge remembers the port: ksp_plan approach and ksp_dock use it while this craft is the target, until another target is set.");
                }
                DockApi.Want(null);
                FlightGlobals.fetch.SetVesselTarget(other, true);
            }
            host.Note("target: " + name);
            return new JObj().Add("target", v.targetObject != null ? FlightApi.TargetInfo(v) : null);
        }

        static IEnumerator SwitchVessel(Call c)
        {
            string name = c.Args.Require("name");
            if (!HighLogic.LoadedSceneIsGame || FlightGlobals.Vessels == null) throw new ApiException("No game is loaded.");
            Vessel target = FindVessel(name);
            // FORK: R4-243 (r4) -- after a scene change LunaMultiplayer loads the server's craft into the scene over a few seconds (the
            // editor: a craft in orbit 5.6 s after entering it): a name not found yet is looked for again, up to 15 s, before refusing
            bool lookedAgain = false;
            if (target == null && Multiplayer.Connected)
            {
                lookedAgain = true;
                float until = Time.realtimeSinceStartup + 15f;
                while (target == null && Time.realtimeSinceStartup < until)
                {
                    yield return new WaitSec(0.5f);
                    if (!HighLogic.LoadedSceneIsGame || FlightGlobals.Vessels == null) break;
                    target = FindVessel(name);
                }
            }
            if (target == null) throw new ApiException("No vessel named '" + name + "'" + (lookedAgain ? " (looked for 15 s while LunaMultiplayer loads the craft into this scene)" : "") + ". Use vessels to list them.");
            if (HighLogic.LoadedScene == GameScenes.FLIGHT && target == FlightGlobals.ActiveVessel) { c.Result = FlightApi.VesselSummary(target); yield break; }

            // FORK: R4-155 (b) (r4) -- a switch the game will refuse lets nothing go: the save check comes first (was: the autopilot
            // released and the throttle cut, then the refusal; a settle watch on a lander still being lowered ended). Under acceleration
            // passes here: letting go cuts the throttle, and WaitClearToSave waits that out as before.
            if (HighLogic.LoadedScene == GameScenes.FLIGHT && !target.loaded && !Multiplayer.WatchingOther)   // FORK: R4-203 (r4) -- not while watching
            {
                ClearToSaveStatus pre = FlightGlobals.ClearToSave(false);
                if (pre != ClearToSaveStatus.CLEAR && pre != ClearToSaveStatus.NOT_UNDER_ACCELERATION)
                    throw new ApiException("KSP will not leave this flight for '" + target.GetDisplayName() + "' right now: " + SaveStatusWords(pre) + " (" + pre + "). The craft flown must be landed, splashed or in a steady orbit first."
                        + (Autopilot.I.IsEngaged ? " Nothing was changed: the autopilot still flies '" + FlightGlobals.ActiveVessel?.GetDisplayName() + "'." : " Nothing was changed."));
            }
            // FORK: R4-155 (b) (r4) test fix (check G2) -- over an airless world the game lets a craft falling under a program be left
            // (its save check reads CLEAR until the last seconds): the switch dropped ksp_land 888 m above the Mun at 59 m/s. While
            // something of the AI's flies a craft that is coming down (sub-orbital or flying, not in a steady orbit), a switch to
            // another craft is refused unless anyway=true
            Vessel flown = HighLogic.LoadedScene == GameScenes.FLIGHT ? FlightGlobals.ActiveVessel : null;
            if (flown != null && target != flown && Autopilot.I.IsEngaged && !c.Args.Bool("anyway")
                && (flown.situation == Vessel.Situations.SUB_ORBITAL || flown.situation == Vessel.Situations.FLYING))
                throw new ApiException("'" + flown.GetDisplayName() + "' is coming down (" + flown.situation.ToString().ToLowerInvariant() + ", " + R(flown.radarAltitude, 0) + " m up, "
                    + R(-flown.verticalSpeed, 1) + " m/s down) and " + (Autopilot.I.Program != null ? Autopilot.I.Program.Name : "a hold of the AI's") + " flies it: switching away would leave it unflown. "
                    + "Let the program finish, or switch with anyway=true. Nothing was changed.");

            Autopilot.I.Release("switching vessel", true);
            host.Note("switching to '" + target.GetDisplayName() + "'");
            if (HighLogic.LoadedScene == GameScenes.FLIGHT && target.loaded)
            {
                FlightGlobals.ForceSetActiveVessel(target);
                yield return new WaitSec(1.0f);
            }
            else
            {
                yield return GameApi.WaitClearToSave();
                GameApi.SaveBeforeLeaving();
                // FORK: R4-238 (r4) -- the craft's place in the save just written, which the game loads the flight on (as SimulationSpawn):
                // FlightGlobals.Vessels' order is not the save's (from the editor, on a LunaMultiplayer server, a switch by name went to
                // another player's debris); a craft not in the save is refused, not guessed
                Guid targetId = target.id;
                string targetName = target.GetDisplayName();
                int index = HighLogic.CurrentGame.flightState.protoVessels.FindIndex(p => p != null && p.vesselID == targetId);
                if (index < 0)
                    throw new ApiException("'" + targetName + "' is not in the game's save from here (" + HighLogic.LoadedScene + "), so KSP cannot open the flight on it. "
                        + "Go to the Space Center or the Tracking Station (ksp_goto) and switch from there. Nothing was changed (the game was saved).");
                FlightDriver.StartAndFocusVessel("persistent", index);
                yield return SceneWatch.WaitFor(GameScenes.FLIGHT, 180f);
                yield return FlightApi.Settle();
                // FORK: R4-238 (r4) -- said plainly if the flight opened on another craft
                Vessel opened = FlightGlobals.ActiveVessel;
                if (opened == null || opened.id != targetId)
                    throw new ApiException("KSP opened the flight on '" + (opened != null ? opened.GetDisplayName() : "no craft") + "' instead of '" + targetName
                        + "'. Switch again by its id (ksp_vessels lists it), from the flight scene.");
                c.Result = FlightApi.VesselSummary(opened);
                yield break;
            }
            yield return FlightApi.Settle();
            c.Result = FlightApi.VesselSummary(FlightGlobals.ActiveVessel);
        }
    }
}
