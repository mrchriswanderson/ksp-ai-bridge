using System;
using AIBridge.Api;
using UnityEngine;

namespace AIBridge.Pilot
{
    /// <summary>
    /// Fly the next maneuver node: point along the burn, warp to the start, burn with the start centred
    /// on the node, ease off the throttle for the last metres per second, then delete the node.
    /// </summary>
    public sealed class NodeProgram : Program
    {
        public override string Name => "execute maneuver node";

        public bool UseWarp = true;
        public bool AutoStage = true;
        public double Tolerance = 0.02;

        enum State { Align, Wait, Burn }
        State state = State.Align;
        double totalDv = -1, alignSince = -1, minRemaining = double.MaxValue, noThrustSince = -1;
        Vector3d burnDirection;
        bool warpRequested, directionFrozen, stagerWasOn;
        // FORK: R4-52 (r4) -- the body the node was planned around, and the dv given while burning (thrust / mass over game time)
        CelestialBody startBody;
        double burnedDv, lastBurnUT = -1;
        // FORK: R4-133 (r4) -- the thrust turning the craft away from the burn: the throttle cap after each time, how many times,
        // and whether the craft has been on the burn under thrust since the last time (and the throttle set last)
        double throttleCap = 1.0, lastThrottle;
        int turnAways;
        bool heldUnderThrust;
        // FORK: R4-133 v2 (r4) -- a burn shorter than MinBurnS at full throttle is flown at a throttle that makes it last MinBurnS:
        // a 1.5 s, 50 m/s burn on a 2.1 t probe with a 60 kN Terrier gave 55 m/s and was too short for the turn-away check
        const double MinBurnS = 4.0;
        double shortCap = 1.0;
        static double ShortBurnCap(double burnTime) => burnTime > 0 && burnTime < MinBurnS ? OrbitMath.Clamp(burnTime / MinBurnS, 0.05, 1.0) : 1.0;
        bool startedInAir;
        // FORK: R4-75 (r4) -- the burn across stages (Guidance.StagedBurn), kept while the game works its stage figures out again
        double stagedTotal = double.NaN, stagedHalf = double.NaN, stagedFirstDv, stagedShort;
        int stagedStages;

        ManeuverNode Node(Vessel v)
        {
            PatchedConicSolver solver = v.patchedConicSolver;
            return solver != null && solver.maneuverNodes.Count > 0 ? solver.maneuverNodes[0] : null;
        }

        public override void Tick(Autopilot ap, Vessel v)
        {
            double ut = Planetarium.GetUniversalTime();
            ManeuverNode node = Node(v);
            if (node == null) { Fail("the maneuver node disappeared"); return; }
            if (!v.IsControllable) { Fail("lost control of the vessel"); return; }

            Vector3d burn = node.GetBurnVector(v.orbit);
            double remaining = burn.magnitude;
            if (totalDv < 0)
            {
                // FORK: R4-52 (r4) -- the planned dv is measured on the node's own patch; on the craft's current patch it was wrong
                // whenever the node lies beyond a change of patch (3,257 m/s reported for an 860 m/s node past a Mun encounter)
                totalDv = node.patch != null && node.nextPatch != null ? node.GetBurnVector(node.patch).magnitude : remaining;
                alignSince = ut;
                startBody = v.mainBody;
                startedInAir = v.mainBody.atmosphere && v.altitude < v.mainBody.atmosphereDepth;
                if (totalDv < Tolerance) { RemoveNode(node); Finish("node needed no burn"); return; }
                // FORK: R4-52 (r4) -- refused when the craft would leave this sphere of influence, hit the ground or enter the
                // atmosphere before the node: the warp to it would carry the craft there (a set_periapsis node one orbit
                // later, after the entry, warped a crewed craft into the air at 3,000 m/s)
                string path = PathProblem(v, node, ut);
                if (path != null) { Fail(path + " Nothing was burned: plan a node before that point."); return; }
                stagerWasOn = ap.Stager.Enabled;
                if (AutoStage) ap.Stager.Enabled = true;
            }

            // FORK: R4-75 (r4) -- the burn's time and lead across the stages it takes; upstream: the engines lit now, half the time
            if (state != State.Burn && Guidance.StagedBurn(v, remaining, out double sTotal, out double sHalf, out int sStages, out double sFirst, out double sShort))
            { stagedTotal = sTotal; stagedHalf = sHalf; stagedStages = sStages; stagedFirstDv = sFirst; stagedShort = sShort; }
            // (NaN with no engine burning now: what the staging below goes by, as upstream's)
            double burnTime = Guidance.LitBurnTime(v, remaining);
            if (double.IsNaN(burnTime))
            {
                // Nothing lit yet. The stager ignites the next stage if it can; otherwise give up after a while.
                if (noThrustSince < 0) noThrustSince = ut;
                Phase = "no active engine, waiting for staging";
                // FORK: R4-53 (r4) -- only a next stage that lights an engine and holds no parachute is fired; before, any stage was
                // fired every second (a decoupler, then drogues, then mains at 3,000 m/s once the engine had broken off in the air)
                bool nextLights = AutoStager.NextStageLightsEngine(v);
                if (AutoStage && nextLights && ut - noThrustSince > 1.0 && KSP.UI.Screens.StageManager.CanSeparate && v.currentStage > 0 && state != State.Burn)
                {
                    ap.Stager.Fire(ap, "ignite for maneuver");
                    noThrustSince = ut;
                }
                if (ut - noThrustSince > 8.0 && (v.currentStage <= 0 || !AutoStage || !nextLights))
                {
                    Fail("no engine is running (none lit, out of fuel, shut down or lost) and " + (nextLights && AutoStage ? "no stage is left" : "the next stage lights no engine, so nothing was staged")
                        + "; " + Math.Round(remaining, 1) + " m/s of the burn remain");
                    return;
                }
                if (state != State.Burn) { ap.SetAttitude(AttitudeMode.Maneuver); ap.SetThrottle(0); return; }
                burnTime = 0;
            }
            else noThrustSince = -1;
            if (!double.IsNaN(stagedTotal)) burnTime = stagedTotal;

            // FORK: R4-133 v2 (r4) -- a short burn on one stage stretched to MinBurnS (a lower throttle), its start moved to stay centred
            double cap0 = state != State.Burn && (double.IsNaN(stagedTotal) || stagedStages <= 1) ? ShortBurnCap(burnTime) : 1.0;
            if (state != State.Burn) shortCap = cap0;
            double startUT = node.UT - (!double.IsNaN(stagedHalf) ? stagedHalf : burnTime / 2.0) / cap0;

            // FORK: R4-52 (r4) -- a sphere-of-influence change before the burn (an encounter on the way to the node) leaves a
            // node planned around another body: its burn vector no longer means what was planned. Stop, don't burn.
            if (state != State.Burn && startBody != null && v.mainBody != startBody)
            {
                CancelWarp();
                ap.SetThrottle(0);
                Fail("the craft entered " + Places.Name(v.mainBody) + "'s sphere of influence before the burn, so the node planned around " + Places.Name(startBody)
                    + " no longer holds (planned " + Math.Round(totalDv, 1) + " m/s, now " + Math.Round(remaining, 1) + " m/s). Nothing was burned; plan the maneuver again. " + Describe(v.orbit));
                return;
            }

            switch (state)
            {
                case State.Align:
                    Phase = "turning to the burn direction (" + Round(ap.AngleError) + "° off)";
                    ap.SetAttitude(AttitudeMode.Maneuver);
                    ap.SetThrottle(0);
                    if (ap.AngleError < 1.5 || ut - alignSince > 90 || ut >= startUT - 1) state = State.Wait;
                    break;

                case State.Wait:
                {
                    double wait = startUT - ut;
                    Phase = "waiting for burn start, " + Math.Round(wait) + " s" + (stagedStages > 1 ? " (a " + Math.Round(burnTime) + " s burn across " + stagedStages + " stages)" : "");
                    ap.SetAttitude(AttitudeMode.Maneuver);
                    ap.SetThrottle(0);
                    // FORK: R4-52 (r4) -- in the air while waiting (it started above it): stop the warp, burn nothing
                    if (!startedInAir && v.mainBody.atmosphere && v.altitude < v.mainBody.atmosphereDepth)
                    {
                        CancelWarp();
                        ap.SetThrottle(0);
                        Fail("the craft entered " + Places.Name(v.mainBody) + "'s atmosphere (" + Math.Round(v.altitude / 1000.0, 1) + " km) before the burn. Nothing was burned. " + Describe(v.orbit));
                        return;
                    }
                    if (wait <= 0)
                    {
                        CancelWarp();
                        // FORK: R4-52 (r4) -- the node changed while waiting (planned dv vs the dv now): stop before burning
                        if (Math.Abs(remaining - totalDv) > Math.Max(20.0, totalDv * 0.15))
                        {
                            Fail("the node changed while waiting for the burn: planned " + Math.Round(totalDv, 1) + " m/s, now " + Math.Round(remaining, 1)
                                + " m/s. Nothing was burned; plan the maneuver again. " + Describe(v.orbit));
                            return;
                        }
                        state = State.Burn;
                        burnDirection = burn.normalized;
                        throttleCap = Math.Min(throttleCap, shortCap);   // FORK: R4-133 v2 (r4)
                        break;
                    }
                    if (UseWarp && !warpRequested && wait > 30)
                    {
                        TimeWarp.fetch.WarpTo(startUT - 12);
                        warpRequested = true;
                    }
                    else if (wait < 10 && TimeWarp.CurrentRateIndex != 0) CancelWarp();
                    break;
                }

                case State.Burn:
                {
                    Phase = "burning, " + Math.Round(remaining, 1) + " m/s to go";
                    // Near the end the remaining vector swings wildly; stop chasing it.
                    if (!directionFrozen && remaining < Math.Max(1.5, totalDv * 0.01)) { directionFrozen = true; burnDirection = burn.normalized; }
                    if (!directionFrozen) ap.SetAttitude(AttitudeMode.Maneuver);
                    else { ap.FixedDirection = burnDirection; ap.SetAttitude(AttitudeMode.Fixed); }

                    Guidance.EngineStats(v, out double maxThrust, out double thrustNow, out double _, out int burning, out int _);
                    double accel = maxThrust / Math.Max(1e-6, v.totalMass);
                    // FORK: R4-52 (r4) -- at most the planned dv and a margin: a node that keeps moving (its vector swung) is not chased
                    if (lastBurnUT >= 0) burnedDv += thrustNow / Math.Max(1e-6, v.totalMass) * Math.Max(0, ut - lastBurnUT);
                    lastBurnUT = ut;
                    if (burnedDv > totalDv * 1.25 + 15.0)
                    {
                        ap.SetThrottle(0);
                        Fail("stopped after about " + Math.Round(burnedDv) + " m/s for a node of " + Math.Round(totalDv, 1) + " m/s (" + Math.Round(remaining, 1)
                            + " m/s still shown): the node kept moving. Check the orbit and plan again. " + Describe(v.orbit));
                        return;
                    }
                    bool aligned = double.IsNaN(ap.AngleError) || ap.AngleError < (remaining > 20 ? 20 : 45);
                    // FORK: R4-133 (r4) -- the craft was on the burn under thrust and is off it now: the thrust turns it (its centre of
                    // mass off the thrust line: an off-centre part, a tank draining on one side) faster than it can turn back. Said once
                    // with the numbers, and the throttle held lower for the rest of the burn (40% of the throttle it had, each time it happens).
                    // A 2.1 t probe with an RA-2 relay on one side tumbled in a 5 s, 127.6 m/s burn: 137 m/s given, the orbit off.
                    if (aligned && lastThrottle > 0.3) heldUnderThrust = true;
                    else if (!aligned && heldUnderThrust && lastThrottle > 0.3 && !directionFrozen)
                    {
                        heldUnderThrust = false;
                        turnAways++;
                        throttleCap = Math.Max(0.05, Math.Min(throttleCap, lastThrottle) * 0.4);
                        ap.Log.Add("the thrust turns the craft off the burn (" + (double.IsNaN(ap.AngleError) ? "?" : Math.Round(ap.AngleError).ToString()) + "° off at "
                            + Math.Round(lastThrottle * 100) + "% throttle, " + Math.Round(accel, 1) + " m/s² at full): its centre of mass is off the thrust line (an off-centre part, a tank draining on one side) or it turns too weakly. "
                            + "The throttle is held at most " + Math.Round(throttleCap * 100) + "% for the rest of this burn. Next build: balance the craft (parts in opposite pairs, heavy ones on the axis), or set a thrust limiter (ksp_part_action) on a light craft with a strong engine");
                    }
                    // Ease off towards the end; the floor keeps a trickle of thrust that is fine enough to stop within centimetres per second.
                    double floor = OrbitMath.Clamp(0.25 / Math.Max(0.1, accel), 0.002, 0.02);
                    double throttle = aligned ? OrbitMath.Clamp(remaining / Math.Max(0.05, accel * 0.9), floor, throttleCap) : 0.0;
                    ap.SetThrottle(throttle);
                    lastThrottle = throttle;

                    minRemaining = Math.Min(minRemaining, remaining);
                    bool passed = Vector3d.Dot(burn, burnDirection) < 0 || remaining > minRemaining + Math.Max(0.5, totalDv * 0.02);
                    if (remaining <= Tolerance || (directionFrozen && passed))
                    {
                        ap.SetThrottle(0);
                        Orbit o = v.orbit;
                        RemoveNode(node);
                        // FORK: R4-52 (r4) -- the planned dv and the dv given (thrust / mass over the burn)
                        Finish("burn complete (" + Math.Round(totalDv, 1) + " m/s planned, about " + Math.Round(burnedDv, 0) + " m/s given, " + Math.Round(remaining, 2) + " m/s residual)"
                            + (turnAways > 0 ? "; the thrust turned the craft off the burn " + turnAways + (turnAways == 1 ? " time" : " times") + ", the throttle was held at most " + Math.Round(throttleCap * 100) + "%" : "")   // FORK: R4-133 (r4)
                            + (shortCap < 1.0 && turnAways == 0 ? "; a short burn on a strong engine, flown at most " + Math.Round(shortCap * 100) + "% throttle to last about " + MinBurnS + " s" : "")   // FORK: R4-133 v2 (r4)
                            + ". " + Describe(o));
                        return;
                    }
                    if (burning == 0)
                    {
                        if (noThrustSince < 0) noThrustSince = ut;
                        if (ut - noThrustSince > 6.0)
                        {
                            ap.SetThrottle(0);
                            Fail("ran out of propellant with " + Math.Round(remaining, 1) + " m/s of the burn remaining. " + Describe(v.orbit));
                        }
                    }
                    break;
                }
            }
        }

        static string Round(double v) => double.IsNaN(v) ? "?" : Math.Round(v, 1).ToString();

        static string Describe(Orbit o)
        {
            string s = "Orbit around " + Places.Name(o.referenceBody) + ": ";
            if (o.eccentricity < 1.0) s += "apoapsis " + Math.Round(o.ApA / 1000, 1) + " km, ";
            return s + "periapsis " + Math.Round(o.PeA / 1000, 1) + " km, inclination " + Math.Round(o.inclination, 2) + "°";
        }

        static void RemoveNode(ManeuverNode node)
        {
            try { node.RemoveSelf(); } catch { }
        }

        // FORK: R4-55 (r4) -- also checked by execute_node before the program starts, so the refusal is its reply
        // FORK: R4-52 (r4) -- what lies between now and the node on the craft's path: a sphere-of-influence change, the ground, the
        // atmosphere (the next periapsis inside it before the node, or the node itself inside it); null when the path is clear
        internal static string PathProblem(Vessel v, ManeuverNode node, double now)
        {
            Orbit o = v.orbit;
            if (o == null) return null;
            CelestialBody b = o.referenceBody;
            var end = o.patchEndTransition;
            if ((end == Orbit.PatchTransitionType.ENCOUNTER || end == Orbit.PatchTransitionType.ESCAPE || end == Orbit.PatchTransitionType.IMPACT) && o.EndUT < node.UT - 1)
                return (end == Orbit.PatchTransitionType.IMPACT ? "The craft hits the ground" : "The craft leaves " + Places.Name(b) + "'s sphere of influence")
                    + " in " + KSPUtil.PrintTimeCompact(o.EndUT - now, false) + ", before the node (in " + KSPUtil.PrintTimeCompact(node.UT - now, false) + ").";
            if (!b.atmosphere) return null;
            bool inAirNow = v.altitude < b.atmosphereDepth;
            if (!inAirNow && o.PeA < b.atmosphereDepth && o.timeToPe > 0 && now + o.timeToPe < node.UT)
                // FORK: R4-84 (r4) -- the refusal stands (the warp to the node would carry the craft into the air), and it names the ways
                // round it: a 0.7 m/s trim at apoapsis, refused so, was flown by hand with a low-throttle flight-plan step
                return "The craft dips into " + Places.Name(b) + "'s atmosphere (periapsis " + Math.Round(o.PeA / 1000.0, 1) + " km) in about " + KSPUtil.PrintTimeCompact(o.timeToPe, false)
                    + ", before the node (in " + KSPUtil.PrintTimeCompact(node.UT - now, false) + ")."
                    + " To change the orbit before that: put the node earlier (ksp_node add with in_seconds less than the time to periapsis), or for a"
                    + " small change burn now with a ksp_flight_plan step at low throttle that ends on the result, e.g. throttle 0.05 prograde until"
                    + " periapsis_above " + Math.Round(b.atmosphereDepth + 5000) + ".";
            Orbit at = node.patch ?? o;
            double nodeAlt = at.getRelativePositionAtUT(node.UT).magnitude - b.Radius;
            if (!inAirNow && at.referenceBody == b && nodeAlt < b.atmosphereDepth)
                return "The node is inside " + Places.Name(b) + "'s atmosphere (" + Math.Round(nodeAlt / 1000.0, 1) + " km).";
            return null;
        }

        // FORK: R4-53 (r4) -- NextStageLightsEngine moved to AutoStager (R4-56: the ascent uses it too)

        void CancelWarp()
        {
            if (TimeWarp.CurrentRateIndex != 0)
            {
                TimeWarp.fetch.CancelAutoWarp();
                TimeWarp.SetRate(0, true, false);
            }
        }

        public override JObj Detail()
        {
            Vessel v = FlightGlobals.ActiveVessel;
            ManeuverNode node = v != null ? Node(v) : null;
            if (node == null) return null;
            var d = new JObj()
                .Add("remaining_dv", Math.Round(node.GetBurnVector(v.orbit).magnitude, 1))
                .Add("total_dv", Math.Round(totalDv, 1))
                .Add("node_in_s", Math.Round(node.UT - Planetarium.GetUniversalTime(), 1));
            // FORK: R4-75 (r4) -- the burn as planned across the stages
            JObj staged = StagedText();
            if (staged != null) d.Add("burn", staged);
            return d;
        }

        /// <summary>R4-75: the burn as timed, for the program's detail: its length, the lead before the node, the stages it takes.</summary>
        JObj StagedText()
        {
            if (double.IsNaN(stagedTotal)) return null;
            var o = new JObj().Add("burn_s", Math.Round(stagedTotal, 1)).Add("starts_before_node_s", Math.Round(stagedHalf, 1)).Add("stages", stagedStages);
            if (stagedStages > 1) o.Add("current_stage_dv", Math.Round(stagedFirstDv, 0));
            if (stagedShort > 0.5) o.Add("stages_short_by_dv", Math.Round(stagedShort, 0));
            return o;
        }

        public override void OnEnd(Autopilot ap)
        {
            CancelWarp();
            if (!ap.HandingOver) ap.SetThrottle(0);
            ap.Throttle = null;
            ap.Stager.Enabled = stagerWasOn;
            ap.SetAttitude(AttitudeMode.Off);
        }
    }
}
