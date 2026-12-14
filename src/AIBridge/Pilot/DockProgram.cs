using System;
using UnityEngine;

namespace AIBridge.Pilot
{
    /// <summary>
    /// Docking: point this vessel's port back along the target port's axis, fly round to a point straight
    /// out in front of the target port, then slide down that line at a crawl with RCS until the ports
    /// grab each other.
    /// </summary>
    public sealed class DockProgram : Program
    {
        public override string Name => "docking with " + targetName;

        public ModuleDockingNode Mine, Theirs;
        public double MaxSpeed = 2.0, StandoffDistance = 15.0;
        // FORK: R4-260 (r4) -- speed given: the top speed at every range (was the lowest far out, up to 8 m/s); not given: up to 5 m/s far out
        public bool SpeedGiven;
        /// <summary>Degrees to turn this port's "up" mark from the target port's; null leaves roll alone unless the target is turning.</summary>
        public double? Roll;
        /// <summary>FORK: R4-292 (r4) -- fly even when the monopropellant estimate after the test pulses says it does not reach the port.</summary>
        public bool Anyway;
        bool estimateDue;
        double estimateFrom = -1;

        enum State { Align, Pulse, Clear, Standoff, Approach, Capture }
        State state = State.Align;
        bool started, rcsWasOn, sasWasOn, docked;
        string targetName = "the target";
        double startUT, alignedSince = -1, captureSince = -1, clearRadius = 6, lastGoodUT, startMono;
        double axial, lateral, relSpeed, alignError, turnRate;
        bool turnLogged, grabTurnLogged;
        // FORK: R4-260 (r4) -- which way and how hard the thrusters push, measured; the stop while there is enough to stop with
        readonly RcsPush push = new RcsPush();
        bool stoppingDry;
        // FORK: R4-267 (r4) -- an abort asked: brake to rest against the target, then end (cutting RCS left a closing craft unbraked)
        double abortSince = -1;
        Vessel targetVessel;
        int retries;

        public static bool IsDocked(ModuleDockingNode n) => n != null && n.state != null && (n.state.Contains("Docked") || n.state.Contains("PreAttached"));

        // FORK: cs27 -- its ports are the old craft's parts
        public override bool SurvivesRebuild(Vessel now) => false;

        public override bool SurvivesVesselChange(Vessel now)
        {
            // Docking merges the two vessels; whichever object survives becomes the active vessel.
            if (Mine != null && Mine.vessel == now) return true;
            return false;
        }

        void Begin(Autopilot ap, Vessel v)
        {
            started = true;
            startUT = lastGoodUT = Planetarium.GetUniversalTime();
            targetVessel = Theirs.vessel;
            targetName = targetVessel.GetDisplayName();
            rcsWasOn = v.ActionGroups[KSPActionGroup.RCS];
            sasWasOn = v.ActionGroups[KSPActionGroup.SAS];
            v.ActionGroups.SetGroup(KSPActionGroup.RCS, true);
            Mine.MakeReferenceTransform();
            try { FlightGlobals.fetch.SetVesselTarget(Theirs, true); } catch { }
            startMono = Monoprop(v);

            // How hard the thrusters can push, to size the corrections (rated now, measured once they fire).
            push.Begin(v);

            // Keep clear of the other vessel's hull when flying round it.
            double reach = 0;
            foreach (Part p in targetVessel.parts) reach = Math.Max(reach, (p.transform.position - Theirs.nodeTransform.position).magnitude);
            double own = 0;
            foreach (Part p in v.parts) own = Math.Max(own, (p.transform.position - Mine.nodeTransform.position).magnitude);
            clearRadius = OrbitMath.Clamp(reach * 0.6 + own * 0.6 + 4, 5, 80);
            StandoffDistance = Math.Max(StandoffDistance, Math.Min(40, own * 0.5 + 8));
        }

        /// <summary>FORK: R4-267 (r4) -- stop docking: brake to rest against the target on the thrusters, then end.</summary>
        public void Abort(Autopilot ap)
        {
            if (abortSince >= 0) return;
            abortSince = Planetarium.GetUniversalTime();
            ap.Log.Add("docking aborted: braking to rest against " + targetName);
        }

        public bool Aborting => abortSince >= 0;

        static double Monoprop(Vessel v)
        {
            double total = 0;
            foreach (Part p in v.parts)
                foreach (PartResource r in p.Resources)
                    if (r.resourceName == "MonoPropellant" && r.flowState) total += r.amount;
            return total;
        }

        public override void Tick(Autopilot ap, Vessel v)
        {
            double ut = Planetarium.GetUniversalTime();
            if (Mine == null || Mine.part == null || Theirs == null || Theirs.part == null) { Fail("a docking port was lost"); return; }
            if (IsDocked(Mine) && Mine.otherNode != null || docked)
            {
                Finish("docked with " + targetName + "; the combined vessel has " + v.parts.Count + " parts" + UsedNote(v));
                return;
            }
            if (!started) Begin(ap, v);
            if (Theirs.vessel == null || Theirs.vessel == v)
            {
                if (Theirs.vessel == v) { Finish("docked with " + targetName + "; the combined vessel has " + v.parts.Count + " parts" + UsedNote(v)); return; }
                Fail("the target vessel is gone");
                return;
            }
            if (!v.IsControllable) { Fail("lost control of the vessel"); return; }
            targetVessel = Theirs.vessel;

            Transform mine = Mine.nodeTransform, theirs = Theirs.nodeTransform;
            Vector3d axis = theirs.forward;                               // straight out of the target port
            Vector3d offset = (Vector3d)mine.position - (Vector3d)theirs.position;
            axial = Vector3d.Dot(offset, axis);
            Vector3d side = offset - axis * axial;
            lateral = side.magnitude;
            double range = offset.magnitude;
            // A target that is turning carries its port round with it. Close in, fly in the target's own
            // turning frame (speed measured against a point fixed to the target where this craft is);
            // far out that point sweeps round too fast to chase, so use plain relative speed there.
            // FORK: R4-268 (r4) -- this craft's centre of mass, not its port: turning to face the port swings the port round at up to
            // 1-2 m/s, and that was read as speed, chased with the thrusters and taken for thrusters pushing the wrong way.
            Vector3d relative = v.obt_velocity - targetVessel.obt_velocity;
            turnRate = ((Vector3d)targetVessel.angularVelocity).magnitude * 180.0 / Math.PI;
            Rigidbody theirBody = Theirs.part.Rigidbody, myBody = Mine.part.Rigidbody;
            bool steady = true;
            if (theirBody != null && myBody != null)
            {
                Vector3 com = (Vector3)v.CoMD;
                Vector3d inFrame = (Vector3d)myBody.GetPointVelocity(com) - (Vector3d)theirBody.GetPointVelocity(com);
                double blend = OrbitMath.Clamp((90.0 - range) / 45.0, 0, 1);
                relative = relative * (1.0 - blend) + inFrame * blend;
                // Turning against the target (a roll about the port's axis aside): no sign check or measuring meanwhile.
                steady = Vector3d.Exclude((Vector3d)mine.forward, (Vector3d)(myBody.angularVelocity - theirBody.angularVelocity)).magnitude * 180.0 / Math.PI < 1.5;
            }
            relSpeed = relative.magnitude;
            alignError = Vector3d.Angle(mine.forward, -axis);
            // (Once the ports have caught hold their pull turns the lighter craft round, harder where its own SAS holds against
            // it, as this program asks of a target: 14° per second on 2026-10-25, and the docking was failed "tumbling" a quarter of
            // a second before the ports latched. A grab is never taken for a tumble.)
            bool grabbing = Mine.state != null && Mine.state.Contains("Acquire");
            if (turnRate > 12 && !grabbing) { Fail("the target is tumbling at " + Math.Round(turnRate) + "° per second, too fast to follow; steady it first (switch to it and turn SAS on)"); return; }
            if (turnRate > 12 && !grabTurnLogged) { grabTurnLogged = true; ap.Log.Add("the ports' pull turns the target round at " + Math.Round(turnRate) + "° per second"); }
            if (turnRate > 0.3 && !turnLogged) { turnLogged = true; ap.Log.Add("the target is turning at " + Math.Round(turnRate, 1) + "° per second; following it round"); }

            // The ports have caught hold: hands off and let them pull together.
            if (grabbing)
            {
                if (captureSince < 0) { captureSince = ut; ap.Log.Add("docking ports are pulling together"); }
                state = State.Capture;
                Phase = "ports engaged, pulling together";
                ap.Translation = Vector3d.zero;
                ap.SetAttitude(AttitudeMode.Off);
                v.ActionGroups.SetGroup(KSPActionGroup.SAS, false);
                if (ut - captureSince > 25) { captureSince = -1; Retreat(ap, "the ports held on for 25 s without docking"); }
                return;
            }
            if (state == State.Capture) { state = State.Approach; captureSince = -1; }

            if (range > 2500) { Fail("the target is " + Math.Round(range) + " m away; rendezvous first (get within 2 km, ideally 200 m, at low relative speed)"); return; }
            if (ut - startUT > 1500) { Fail("no docking after 25 minutes; " + Describe()); return; }
            if (Monoprop(v) <= 0.001 && startMono > 0) { Fail("out of monopropellant " + Math.Round(range, 1) + " m from the port"); return; }

            // Attitude: our port looks back down the target port's axis the whole way in. Roll is matched
            // when asked for, and always when the target is turning (or the ports would be twisting past
            // each other as they meet).
            ap.FixedDirection = -axis;
            ap.SetAttitude(AttitudeMode.Fixed);
            if (Roll.HasValue || turnRate > 0.3)
            {
                ap.RollFrom = (Vector3d)mine.up;
                ap.RollToward = QuaternionD.AngleAxis(Roll ?? 0, axis) * (Vector3d)theirs.up;
            }
            else ap.RollFrom = ap.RollToward = null;
            bool aligned = alignError < 6.0;
            if (aligned) { if (alignedSince < 0) alignedSince = ut; } else alignedSince = -1;

            // Where to go next, as a point relative to the target port.
            Vector3d wantedVelocity;
            // Far out, go as fast as the thrusters can comfortably stop from; near the target, the chosen crawl. The speed asked for
            // is the top at every range, and the push is the measured one (R4-260).
            double speedCap = range > 60 ? OrbitMath.Clamp(push.BrakeSpeed(range - 40), Math.Min(MaxSpeed, 0.5), SpeedGiven ? MaxSpeed : 5.0)
                                         : Math.Min(OrbitMath.Clamp(range / 40.0, 0.25, MaxSpeed), Math.Max(0.25, push.BrakeSpeed(range)));
            Vector3d sideDir = lateral > 0.05 ? side / lateral : Vector3d.Exclude(axis, (Vector3d)theirs.up).normalized;
            // FORK: R4-267 (r4) -- aborted: nothing but braking, still facing the port, until at rest against the target
            if (abortSince >= 0)
            {
                Phase = "aborted: braking to rest, " + Math.Round(relSpeed, 2) + " m/s, " + Math.Round(range, 1) + " m from the port";
                if (relSpeed < 0.05) { Finish("aborted as asked: at rest " + Math.Round(range, 1) + " m from the port (" + Describe() + ")" + UsedNote(v)); return; }
                if (ut - abortSince > 180) { Fail("aborted, but not at rest after 3 minutes of braking: " + Describe()); return; }
                ap.Translation = push.Command(ap, ut, Vector3d.zero, relative, v, steady);
                return;
            }
            switch (state)
            {
                case State.Align:
                    Phase = "turning to face the port, " + Math.Round(alignError) + "° off, " + Math.Round(range, 1) + " m away";
                    wantedVelocity = Vector3d.zero;
                    if (alignedSince >= 0 && ut - alignedSince > 1.5)
                    {
                        // FORK: R4-268 (r4) -- lined up: the test pulses, before any speed builds. A drift is allowed where 9 s of it stays well
                        // short of the port (about 0.03 m/s per metre, at most 1 m/s: turning to face the port with thrusters off the centre of
                        // mass leaves Lab B4 drifting at 0.56 m/s); faster, brake first (left out after 15 s, or above 1 m/s).
                        if (push.Pulsed) state = AfterAlign();
                        else if (relSpeed < Math.Min(1.0, 0.03 * range + 0.02)) state = State.Pulse;
                        else if (relSpeed > 1.0 || ut - alignedSince > 15) { push.NoPulses(ap, relSpeed); state = AfterAlign(); estimateDue = true; estimateFrom = ut; }
                        else Phase = "lined up, braking before the test pulses, " + Math.Round(relSpeed, 2) + " m/s, " + Math.Round(range, 1) + " m from the port";
                    }
                    break;

                case State.Pulse:
                {
                    Vector3d? pulse = push.Pulse(ap, ut, relative, v);
                    if (pulse.HasValue)
                    {
                        Phase = "test pulses at rest (" + push.PulsePhase + "): which way and how hard the thrusters push, " + Math.Round(range, 1) + " m from the port";
                        ap.Translation = pulse.Value;
                        return;
                    }
                    state = AfterAlign();
                    wantedVelocity = Vector3d.zero;
                    estimateDue = true; estimateFrom = ut;   // FORK: R4-292 (r4)
                    break;
                }

                case State.Clear:
                {
                    // Not in front of the port: move out sideways past the hull, then along it.
                    Vector3d goal;
                    if (axial >= StandoffDistance * 0.8) { state = State.Standoff; goto case State.Standoff; }
                    if (lateral < clearRadius) goal = axis * axial + sideDir * (clearRadius + 3);
                    else goal = axis * StandoffDistance + sideDir * lateral;
                    Phase = "flying round to the front of the port, " + Math.Round(range, 1) + " m away";
                    wantedVelocity = push.Toward(goal - offset, speedCap);
                    break;
                }

                case State.Standoff:
                {
                    Vector3d goal = axis * StandoffDistance;
                    Vector3d gap = goal - offset;
                    Phase = "lining up " + Math.Round(StandoffDistance) + " m in front of the port, " + Math.Round(gap.magnitude, 1) + " m to go";
                    wantedVelocity = push.Toward(gap, speedCap);
                    if (axial < 2 && lateral > 2) { state = State.Clear; break; }
                    if ((gap.magnitude < 1.5 || (lateral < 1.2 && axial > 2 && axial < StandoffDistance + 4)) && relSpeed < 0.3 && aligned) state = State.Approach;
                    break;
                }

                case State.Approach:
                default:
                {
                    Phase = "closing in, " + Math.Round(axial, 2) + " m out, " + Math.Round(lateral, 2) + " m off the line, " + Math.Round(relSpeed, 2) + " m/s";
                    // Slow down as the gap closes, never quite stopping: the ports need a gentle push to latch.
                    double closing = OrbitMath.Clamp(axial / 15.0, 0.07, Math.Min(1.0, MaxSpeed));
                    closing = Math.Min(closing, Math.Max(0.07, push.BrakeSpeed(axial)));   // FORK: R4-260 (r4) -- no faster than the push stops from
                    if (!aligned || lateral > 0.25 + 0.06 * Math.Max(0, axial)) closing = Math.Min(closing, 0.03);   // off the line: fix that first
                    Vector3d sideways = -side * 0.3;
                    if (sideways.magnitude > 0.4) sideways = sideways.normalized * 0.4;
                    wantedVelocity = -axis * closing + sideways;
                    if (axial < -0.3 || (axial < 4 && lateral > 1.0 + 0.3 * Math.Max(0, axial))) Retreat(ap, "came in " + Math.Round(lateral, 1) + " m off the line");
                    break;
                }
            }

            // FORK: R4-292 (r4) -- the monopropellant the way in takes, once the push is known: from the test pulses (at rest, before it
            // moves), else from the push and the rate measured on the way (two craft on one orbit a kilometre apart differ by n x d, about
            // 4 m/s, so far out the pulses are left out). A dock started 1,214 m out on 200 units ran low 609 m from the port, 608 m off
            // its axis: the pull between two orbits that far apart cost more than the moving. Not enough: the program ends there,
            // without braking (the craft keeps the drift of its orbit; ksp_plan approach plans from it).
            if (estimateDue && abortSince < 0 && !stoppingDry)
            {
                double upm = push.UnitsPerMs > 0 ? push.UnitsPerMs : push.Measured >= 0 && push.MonoPeak > 0 ? push.MonoPeak / push.Accel : -1;
                if (upm > 0)
                {
                    estimateDue = false;
                    string why = MonoShort(ap, v, upm);
                    if (why != null) { Fail(why); return; }
                }
                else if (ut - estimateFrom > 90) { estimateDue = false; ap.Log.Add("no monopropellant estimate for the way in: the push and its rate were not read in 90 s"); }
            }

            // FORK: R4-260 (r4) -- only what it takes to stop is left (at the highest rate seen): stop here, short of the port, rather than
            // run dry still moving (Lab B4 went dry at 133 m, drifting at 4.5 m/s). Not in the last metres of the approach.
            if (!stoppingDry && range > 10 && !(state == State.Approach && axial < 5) && push.MonoPeak > 0 && push.MonoLeft < push.StopReserve(relSpeed))
            {
                stoppingDry = true;
                ap.Log.Add("monopropellant low (" + Math.Round(push.MonoLeft, 1) + " units, " + Math.Round(push.MonoPeak, 2) + " a second at full push): stopping " + Math.Round(range) + " m from the port while it can");
            }
            if (stoppingDry)
            {
                Phase = "stopping short of the port: monopropellant low, " + Math.Round(relSpeed, 2) + " m/s";
                wantedVelocity = Vector3d.zero;
                if (relSpeed < 0.05) { Fail("stopped " + Math.Round(range, 1) + " m from the port with " + Math.Round(push.MonoLeft, 1) + " units of monopropellant: too little to finish at this craft's rate (" + Math.Round(push.MonoPeak, 2) + " a second at full push); " + Describe()); return; }
            }

            // Thruster effort: proportional to the speed error, full effort when the error is what a second and a half of the measured
            // push would fix; the commands reversed where the thrusters push the other way.
            ap.Translation = push.Command(ap, ut, wantedVelocity, relative, v, steady);
        }

        /// <summary>
        /// FORK: R4-292 (r4) -- the way in as this program flies it, as points in the target port's frame (along its axis, off it): round to
        /// the front first (sideways clear of the hull when beside it, then along the axis to the standoff point's plane), across to the
        /// point in front of the port, then in; straight in when already in front.
        /// </summary>
        System.Collections.Generic.List<Vector2d> Route()
        {
            var pts = new System.Collections.Generic.List<Vector2d> { new Vector2d(axial, lateral) };
            if (AfterAlign() != State.Approach)
            {
                double lat = lateral;
                if (axial < StandoffDistance * 0.8)
                {
                    if (lateral < clearRadius) { lat = clearRadius + 3; pts.Add(new Vector2d(axial, lat)); }
                    pts.Add(new Vector2d(StandoffDistance, lat));
                }
                pts.Add(new Vector2d(StandoffDistance, 0));
            }
            pts.Add(new Vector2d(0, 0));
            return pts;
        }

        /// <summary>
        /// FORK: R4-292 (r4) -- the m/s the way in takes at <paramref name="top"/>: speeding up and slowing down on each leg (no faster than
        /// the measured push stops from in half of it), the crawl in at the end, the speed it has now, and the pull between the two orbits
        /// (the target's tide: n²(3(d·up)up - d) for a craft d metres from it, n its orbit's mean motion) held off all the way; and the seconds.
        /// </summary>
        const double HoldCost = 0.005;

        double WayInDv(double top, double v0, Vessel v, out double seconds, out double pullDv)
        {
            seconds = 0; pullDv = 0;
            double dv = v0, n2 = 0;
            Orbit o = targetVessel != null ? targetVessel.orbit : null;
            if (o != null && o.eccentricity < 1.0 && o.period > 0) n2 = Math.Pow(2.0 * Math.PI / o.period, 2);
            Vector3d axis = Theirs.nodeTransform.forward;
            Vector3d sideDir = lateral > 0.05 ? (((Vector3d)Mine.nodeTransform.position - (Vector3d)Theirs.nodeTransform.position) - axis * axial) / lateral
                                              : Vector3d.Exclude(axis, (Vector3d)Theirs.nodeTransform.up).normalized;
            Vector3d up = targetVessel != null ? (targetVessel.CoMD - targetVessel.mainBody.position).normalized : Vector3d.up;
            Func<Vector2d, double> tide = q =>
            {
                Vector3d d = axis * q.x + sideDir * q.y;
                return n2 * (3.0 * Vector3d.Dot(d, up) * up - d).magnitude;
            };
            var pts = Route();
            for (int i = 0; i + 1 < pts.Count; i++)
            {
                Vector2d a = pts[i], b = pts[i + 1];
                double len = (b - a).magnitude;
                if (len < 0.5) continue;
                bool last = i + 2 == pts.Count;   // the crawl in: about axial / 15 m/s, never over 1 m/s or the top
                double vLeg = last ? Math.Min(Math.Min(1.0, top), Math.Max(0.07, len / 15.0)) : Math.Max(0.05, Math.Min(top, push.BrakeSpeed(len / 2.0)));
                double t = last ? Math.Max(0, len - 15.0) + 15.0 * Math.Log(Math.Max(1.0, Math.Min(len, 15.0) / 1.05)) + 15.0 : len / vLeg + vLeg / push.Accel;
                dv += 2.0 * vLeg;
                double pull = (tide(a) + 4.0 * tide((a + b) / 2.0) + tide(b)) / 6.0 * t;
                pullDv += pull; dv += pull; seconds += t;
            }
            // holding the attitude and the line all the way, beyond the pull: 0.003-0.006 m/s² of the push in two recorded docks
            // (212 m, docked on 65 units; 1,214 m, ran low 609 m short)
            dv += HoldCost * seconds;
            return dv;
        }

        /// <summary>
        /// FORK: R4-292 (r4) -- after the test pulses: the monopropellant the way in takes at the program's speeds (m/s from WayInDv, units
        /// per m/s as the pulses used them). Short of what is left (5 units kept): fails here, at rest, with what it would take, a speed
        /// that would fit if one does, and the main-engine approach (returned: the program ends with it); under 60 % of it: an event, null;
        /// between: a warning event, null.
        /// </summary>
        string MonoShort(Autopilot ap, Vessel v, double upm)
        {
            double left = push.MonoLeft;
            string per = push.UnitsPerMs > 0 ? "the " + Math.Round(upm, 1) + " units per m/s the test pulses used" : "about " + Math.Round(upm, 1) + " units per m/s (the rate at full push over the push measured on the way)";
            double far = Math.Max(0, (Route()[0]).magnitude - 40);
            double top = OrbitMath.Clamp(push.BrakeSpeed(far), Math.Min(MaxSpeed, 0.5), SpeedGiven ? MaxSpeed : 5.0);
            double dv = WayInDv(top, relSpeed, v, out double secs, out double pull);
            double units = dv * upm;
            string sums = Math.Round(units) + " units of monopropellant (" + Math.Round(dv, 1) + " m/s at " + per + ": "
                + Math.Round(Route().Count > 2 ? PathLength() : axial) + " m to fly at up to " + Math.Round(top, 1) + " m/s for about " + Math.Round(secs / 60.0) + " min, of which "
                + Math.Round(pull, 1) + " m/s holds off the pull between the two orbits and " + Math.Round(HoldCost * secs, 1) + " m/s holds the attitude and the line; "
                + Math.Round(lateral) + " m off the port's axis and " + Math.Round(axial) + " m out along it)";
            if (units < 0.6 * left) { ap.Log.Add("monopropellant for the way in: about " + sums + "; " + Math.Round(left, 1) + " left"); return null; }
            if (units <= left - 5.0 || Anyway)
            {
                ap.Log.Add("monopropellant for the way in may be tight: about " + sums + "; " + Math.Round(left, 1) + " left" + (units > left - 5.0 ? " (anyway: flying it)" : ""));
                return null;
            }
            // a speed that would fit: the pull grows with the time taken, the starts and stops with the speed
            string faster = "";
            double bestU = double.MaxValue, bestS = 0;
            foreach (double s in new[] { 0.5, 1.0, 1.5, 2.0, 3.0, 4.0, 5.0 })
            {
                double u = WayInDv(Math.Min(s, Math.Max(0.5, push.BrakeSpeed(far))), relSpeed, v, out double _, out double _) * upm;
                if (u < bestU) { bestU = u; bestS = s; }
            }
            if (bestU <= left - 5.0 && Math.Abs(bestS - top) > 0.2) faster = " At speed=" + bestS + " it would take about " + Math.Round(bestU) + " units (dock again with that speed).";
            return "stopped before the way in: it needs about " + sums + ", and " + Math.Round(left, 1) + " units are left." + faster
                + " Close in with the main engine first: ksp_plan maneuver=approach (two burns that stop the craft about 150 m out on the port's axis), then dock again; anyway=true flies it regardless."
                + " The craft keeps the drift it has (not braked). " + Describe();
        }

        double PathLength()
        {
            var pts = Route();
            double len = 0;
            for (int i = 0; i + 1 < pts.Count; i++) len += (pts[i + 1] - pts[i]).magnitude;
            return len;
        }

        /// <summary>Lined up: straight in when already in front of the port, else round to the front first.</summary>
        State AfterAlign() => axial > 3 && lateral < Math.Max(1.5, 0.25 * axial) ? State.Approach : State.Clear;

        void Retreat(Autopilot ap, string why)
        {
            retries++;
            if (retries > 4) { Fail("could not line up after " + retries + " tries; " + Describe()); return; }
            ap.Log.Add("backing off to line up again: " + why);
            state = State.Standoff;
        }

        string Describe() => Math.Round(axial, 1) + " m out along the port's axis, " + Math.Round(lateral, 1) + " m off it, " + Math.Round(relSpeed, 2) + " m/s relative, " + Math.Round(alignError) + "° misaligned";

        string UsedNote(Vessel v)
        {
            double used = startMono - Monoprop(v);
            return used > 0.01 ? "; used " + Math.Round(used, 1) + " units of monopropellant" : "";
        }

        public override JObj Detail() => new JObj().Add("along_axis_m", Math.Round(axial, 2)).Add("off_axis_m", Math.Round(lateral, 2)).Add("relative_speed", Math.Round(relSpeed, 3))
            .Add("misaligned_deg", Math.Round(alignError, 1)).Add("target_turning_deg_s", Math.Round(turnRate, 2)).Add("attempt", retries + 1)
            .AddIf(started, "push", started ? push.Detail(new JObj()) : null);

        public override void OnEnd(Autopilot ap)
        {
            ap.Translation = null;
            ap.RollFrom = ap.RollToward = null;
            ap.SetAttitude(AttitudeMode.Off);
            Vessel v = FlightGlobals.ActiveVessel;
            if (v != null)
            {
                if (!rcsWasOn) v.ActionGroups.SetGroup(KSPActionGroup.RCS, false);
            }
        }
    }
}
