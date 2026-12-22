using System;
using System.Collections.Generic;
using UnityEngine;

namespace AIBridge.Pilot
{
    /// <summary>
    /// Rover autopilot: drive over the surface to a latitude/longitude. It first nudges the wheels to learn
    /// which way this particular rover counts as "forward" and which way its steering turns, then holds a
    /// speed, steers at the target, slows for turns and for arrival, and stops with the brakes on.
    /// </summary>
    public sealed class DriveProgram : Program
    {
        public override string Name => "drive to " + (Label ?? Math.Round(TargetLat, 3) + ", " + Math.Round(TargetLon, 3));

        public double TargetLat, TargetLon;
        public string Label;
        public double Speed = 8;
        public double StopDistance = 12;
        // FORK: R4-380 (r4) -- the vessel named as the target (null when driving to a spot): followed where it stands, not an obstacle,
        // the distance to it the gap between the two craft. Before: the look-ahead counted its parts as an obstacle at least 14 m out,
        // so a stop distance under about 15 m went round it ('going round <target>', a Klaw rover circling an outpost at 15 m)
        public Vessel TargetVessel;
        bool targetIsVessel;
        HashSet<uint> targetParts;
        uint ownRoot;   // FORK: R4-380 (r4) -- this rover's root part: a Klaw join merges the rover INTO the target, so the craft flown changes
        double gapUT = -1, gapNow = double.NaN;
        double touchSince = -1, topCreep;
        bool pressedNoHold;

        // FORK: R4-380 (r4) -- a Klaw (or port) join on touch: KSP merges the smaller craft into the larger, often the rover INTO the
        // target, so the craft flown changes; the drive carries on into the joined craft (it holds this rover's root and the target's
        // parts) and its next step ends it as arrived. Before: the autopilot released it as 'gone', and the drive read FAILED.
        public override bool SurvivesVesselChange(Vessel now)
        {
            if (!targetIsVessel || targetParts == null || now == null || ownRoot == 0) return false;
            bool mine = false, theirs = false;
            foreach (Part p in now.parts)
            {
                if (p == null) continue;
                if (p.persistentId == ownRoot) mine = true;
                else if (targetParts.Contains(p.persistentId)) theirs = true;
            }
            return mine && theirs;
        }

        enum State { FindForward, FindSteering, Drive, Reverse, Stop }
        State state = State.FindForward;
        bool started;
        double stateSince, startUT, lastMovingUT, startDistance, airborneSince = -1, tippedSince = -1;
        Vector3 forwardAxisLocal = Vector3.up;   // in the vessel's reference frame
        double steerSign = 1, headingAtProbe, integral;
        // FORK: R4-110 (r4) -- the steering's sign checked while driving: since when the heading error has been watched, its size
        // then, how often the sign was turned round
        double steerWatchSince = -1, steerWatchError;
        int steerFlips;
        // FORK: R4-113 (r4) -- the wheels damaged when the drive began (by persistentId)
        HashSet<uint> damagedAtStart;

        static double Wrap(double deg) { while (deg > 180) deg -= 360; while (deg < -180) deg += 360; return deg; }

        Vector3d TargetVector(Vessel v) => VectorTo(v, TargetLat, TargetLon);

        static Vector3d VectorTo(Vessel v, double lat, double lon)
        {
            Vector3d target = v.mainBody.GetWorldSurfacePosition(lat, lon, v.altitude);
            return Vector3d.Exclude(Guidance.Up(v), target - v.CoMD);
        }

        // Going round an obstacle: an intermediate point to drive to first, and which side was chosen.
        bool detouring;
        double detourLat, detourLon, lastPlanUT = -100;
        int detourSide, detours, reverses;
        string lastObstacle;
        Vector3d reverseFrom;

        double HeadingOf(Vessel v, Vector3d horizontal)
        {
            return Math.Atan2(Vector3d.Dot(horizontal, Guidance.East(v)), Vector3d.Dot(horizontal, Guidance.North(v))) * 180.0 / Math.PI;
        }

        Vector3d Forward(Vessel v) => Vector3d.Exclude(Guidance.Up(v), (Vector3d)(v.ReferenceTransform.rotation * forwardAxisLocal)).normalized;

        public override void Tick(Autopilot ap, Vessel v)
        {
            double ut = Planetarium.GetUniversalTime();
            if (!started)
            {
                started = true;
                startUT = stateSince = lastMovingUT = ut;
                startDistance = TargetVector(v).magnitude;
                // FORK: R4-380 (r4)
                if (TargetVessel != null)
                {
                    targetIsVessel = true;
                    ownRoot = v.rootPart != null ? v.rootPart.persistentId : 0;
                    targetParts = new HashSet<uint>();
                    foreach (Part p in TargetVessel.parts) if (p != null) targetParts.Add(p.persistentId);
                    // FORK: R4-380 (r4) -- a drive on to touch with a Klaw that is not armed: said at the start (it cannot take hold)
                    if (StopDistance <= 0)
                        foreach (Part p in v.parts)
                        {
                            if (p == null || p.FindModuleImplementing<ModuleGrappleNode>() == null) continue;
                            ModuleAnimateGeneric arm = p.FindModuleImplementing<ModuleAnimateGeneric>();
                            // the arming button still reads its 'arm' name (the status readout says Locked armed or not)
                            bool unarmed = false;
                            if (arm != null)
                                foreach (BaseEvent e in arm.Events)
                                    if (e != null && e.active && e.guiName == arm.startEventGUIName) unarmed = true;
                            if (unarmed)
                                ap.Log.Add("drive: the " + (p.partInfo != null ? p.partInfo.title : p.name) + " is not armed: it will not take hold on touch. Arm it first (ksp_part_action, 'Arm')");
                        }
                }
                v.ActionGroups.SetGroup(KSPActionGroup.Brakes, false);
                if (v.ActionGroups[KSPActionGroup.SAS]) v.ActionGroups.SetGroup(KSPActionGroup.SAS, false);
                // FORK: R4-113 (r4)
                damagedAtStart = new HashSet<uint>();
                List<Part> already = DamagedWheels(v);
                foreach (Part p in already) damagedAtStart.Add(p.persistentId);
                if (already.Count > 0) ap.Log.Add("drive: " + Titles(already) + " already damaged at the start (ksp_eva repair, an engineer with a repair kit)");
            }
            // FORK: R4-380 (r4) -- the target vessel joined to this craft (a Klaw or a port took hold on touch), or gone. Read before
            // every other check: the joined craft is the one flown now, and it may have no control of its own (an outpost with no
            // crew at a seat or no signal), which read 'FAILED: lost control of the rover' after a good grab
            if (targetIsVessel && (TargetVessel == null || TargetVessel.state == Vessel.State.DEAD || TargetVessel == v))
            {
                ap.WheelThrottle = 0; ap.WheelSteer = 0;
                v.ActionGroups.SetGroup(KSPActionGroup.Brakes, true);
                int joined = 0;
                foreach (Part p in v.parts) if (p != null && targetParts.Contains(p.persistentId)) joined++;
                if (joined > 0) Finish("touched " + Label + " at " + Math.Round(topCreep, 2) + " m/s and the two are now one craft, '" + v.GetDisplayName() + "' (" + joined + " of the target's " + targetParts.Count + " parts, " + v.parts.Count + " parts in all; a Klaw or a port took hold), after " + Math.Round(ut - startUT) + " s; brakes are on. The game flies the joined craft now: read it (ksp_vessel_parts) before driving on");
                else Fail("the target " + Label + " is gone (destroyed or recovered). Brakes are on");
                return;
            }
            if (!v.IsControllable) { Fail("lost control of the rover (no power, crew or signal)"); return; }
            // FORK: R4-111 (r4) -- the charge watched: a flight event at a quarter left, a stop (brakes on, at the end) at a tenth (half the
            // start's when it began lower), before a probe rover runs flat and loses control (a stuck rover drew 6.3 EC/s)
            ChargeOf(v, out double chargeNow, out double chargeMax);
            if (chargeMax > 0)
            {
                if (chargeAtStart < 0) chargeAtStart = chargeNow;
                if (!lowChargeSaid && chargeNow < 0.25 * chargeMax && chargeAtStart >= 0.25 * chargeMax)
                {
                    lowChargeSaid = true;
                    ap.Log.Add("drive: electric charge down to " + Math.Round(chargeNow) + " of " + Math.Round(chargeMax) + " (a quarter); the drive stops at a tenth");
                }
                if (chargeNow < Math.Min(0.10 * chargeMax, 0.5 * chargeAtStart))
                {
                    Fail("electric charge low: " + Math.Round(chargeNow) + " of " + Math.Round(chargeMax) + " left, " + Math.Round(TargetVector(v).magnitude) + " m from the target. Brakes are on; let it charge (ksp_wait) and drive again.");
                    return;
                }
            }
            // FORK: R4-113 (r4) -- a wheel damaged on the way stops the drive and says which (a rover that hit the SPH slab at 13.5 m/s
            // damaged a wheel, and the drives after it failed as "not moving" and "no contact" with no word of it)
            if (damagedAtStart != null)
            {
                var hit = new List<Part>();
                foreach (Part p in DamagedWheels(v)) if (!damagedAtStart.Contains(p.persistentId)) hit.Add(p);
                if (hit.Count > 0)
                {
                    ap.WheelThrottle = 0; ap.WheelSteer = 0;
                    v.ActionGroups.SetGroup(KSPActionGroup.Brakes, true);
                    Fail("a wheel was damaged: " + Titles(hit) + ", at " + Math.Round(v.srfSpeed, 1) + " m/s, " + Math.Round(TargetVector(v).magnitude) + " m from the target. Brakes are on."
                         + " A damaged wheel neither drives nor steers properly: repair it (ksp_eva repair, an engineer with a repair kit) before driving on");
                    return;
                }
            }

            if (targetIsVessel && TargetVessel.loaded) { TargetLat = TargetVessel.latitude; TargetLon = TargetVessel.longitude; }

            Vector3d up = Guidance.Up(v);
            Vector3d toFinal = TargetVector(v);
            Vector3d toTarget = detouring ? VectorTo(v, detourLat, detourLon) : toFinal;
            double distance = toFinal.magnitude;
            // FORK: R4-380 (r4) -- to a vessel: the gap between the two craft once it is near (read every 0.1 s)
            if (targetIsVessel)
            {
                if (ut - gapUT >= 0.1 || ut < gapUT) { gapNow = Gap(v); gapUT = ut; }
                if (!double.IsNaN(gapNow)) distance = gapNow;
            }
            // FORK: R4-380 (r4) -- a small stop distance at a vessel: the last 10 m at 0.25 m/s (brakes over 0.3), braked
            // closely, and creeping counts as moving
            bool creep = targetIsVessel && StopDistance < 10;
            Vector3d groundVelocity = Vector3d.Exclude(up, v.srf_velocity);

            // Wheels only work on the ground; ease off while airborne after a bump.
            if (!v.Landed && !v.Splashed)
            {
                if (airborneSince < 0) airborneSince = ut;
                ap.WheelThrottle = 0; ap.WheelSteer = 0;
                if (ut - airborneSince > 20) Fail("the rover has been off the ground for 20 s (" + v.situation + ")");
                return;
            }
            airborneSince = -1;
            if (v.Splashed) { Fail("the rover is in water"); return; }

            switch (state)
            {
                case State.FindForward:
                {
                    Phase = "finding which way is forward";
                    ap.WheelThrottle = 0.7f; ap.WheelSteer = 0;
                    if (groundVelocity.magnitude > 0.8)
                    {
                        // Whichever body axis lines up with the motion is this rover's forward.
                        Vector3 local = Quaternion.Inverse(v.ReferenceTransform.rotation) * (Vector3)groundVelocity.normalized;
                        Vector3 best = Vector3.up; float bestDot = -1f;
                        foreach (Vector3 axis in new[] { Vector3.up, Vector3.down, Vector3.forward, Vector3.back, Vector3.right, Vector3.left })
                        {
                            float d = Vector3.Dot(local, axis);
                            if (d > bestDot) { bestDot = d; best = axis; }
                        }
                        forwardAxisLocal = best;
                        headingAtProbe = HeadingOf(v, Forward(v));
                        state = State.FindSteering; stateSince = ut;
                    }
                    else if (ut - stateSince > 8)
                    {
                        Fail("the wheels do not move the rover (" + Power(v) + ")" + DamagedText(v));   // FORK: R4-113 (r4)
                    }
                    break;
                }

                case State.FindSteering:
                {
                    Phase = "finding which way the steering turns";
                    ap.WheelThrottle = 0.5f; ap.WheelSteer = 0.5f;
                    double turned = Wrap(HeadingOf(v, Forward(v)) - headingAtProbe);
                    if (Math.Abs(turned) > 2.0 || ut - stateSince > 4)
                    {
                        // A positive stick that turned the rover left (heading decreasing) is the usual case.
                        // FORK: R4-110 (r4) -- a turn of 2 deg or less in 4 s says nothing (a heavy rover from its brakes, creeping): the usual
                        // sign is kept and checked while driving. Upstream took the sign of whatever it turned, noise included: with the
                        // wrong one the steering drove the nose away until the error sat at 180 deg, and the rover ran straight away from
                        // the target (twice, its distance to go growing from 53 to 108 m)
                        if (Math.Abs(turned) > 2.0) steerSign = turned > 0 ? -1 : 1;
                        else ap.Log.Add("drive: the steering test turned the rover only " + Math.Round(turned, 1) + " deg in 4 s; the usual steering is assumed and checked on the way");
                        state = State.Drive; stateSince = ut; integral = 0;
                    }
                    break;
                }

                case State.Drive:
                {
                    double heading = HeadingOf(v, Forward(v));
                    double bearing = HeadingOf(v, toTarget);
                    double error = Wrap(bearing - heading);
                    double forwardSpeed = Vector3d.Dot(groundVelocity, Forward(v));
                    Phase = (detouring ? "going round " + (lastObstacle ?? "an obstacle") + ", " : "driving, ") + Math.Round(distance) + " m to go at " + Math.Round(forwardSpeed, 1) + " m/s";

                    // FORK: R4-380 (r4) -- stop distance 0 at a vessel: a gap read as 0 is not yet a hold (a Klaw takes hold a little
                    // further in), so the rover presses on at the creep speed until the two join (read at the top of the step) or it has
                    // stood against the target for 5 s. Before: it stopped at a 0.05 m gap, and at 0.12 m/s the Klaw never touched
                    bool pressOn = targetIsVessel && StopDistance <= 0;
                    if (pressOn)
                    {
                        if (distance <= 0.3 && Math.Abs(forwardSpeed) < 0.05) { if (touchSince < 0) touchSince = ut; }
                        else touchSince = -1;
                        if (touchSince >= 0 && ut - touchSince > 5) { pressedNoHold = true; state = State.Stop; stateSince = ut; break; }
                    }
                    else if (distance <= StopDistance + (creep ? 0.05 : 0.0)) { state = State.Stop; stateSince = ut; break; }
                    if (detouring && toTarget.magnitude < 6.0) detouring = false;      // reached the way-point: try for the target again

                    // Look along the way to the aim point, and straight ahead once actually heading that way.
                    // An obstacle means picking a way round: the open direction nearest the target, keeping
                    // to one side; boxed in, back up and look again.
                    if (ut - lastLookUT > 0.25)
                    {
                        lastLookUT = ut;
                        bool turning = Math.Abs(error) > 25;
                        double stopping = Math.Max(14.0, forwardSpeed * forwardSpeed / 4.0 + forwardSpeed + 6.0);
                        string hazard = LookAhead(v, up, toTarget.normalized, 0, Math.Min(toTarget.magnitude, stopping));
                        if (hazard == null && !turning) hazard = LookAhead(v, up, Forward(v), Math.Max(0, forwardSpeed), toTarget.magnitude);
                        string nose = turning && forwardSpeed > 0.3 ? LookAhead(v, up, Forward(v), 0, 5) : null;
                        if (hazard != null || nose != null)
                        {
                            bool planned = hazard == null || (ut - lastPlanUT > 1.2 && PlanDetour(v, up, toFinal, hazard));
                            if (planned && nose == null) lastPlanUT = Math.Max(lastPlanUT, ut - 0.01);
                            if (nose != null || (!planned && ut - lastPlanUT > 1.2))
                            {
                                // Nose against something, or no way on from here: reverse a few metres and look again.
                                if (reverses >= 6)
                                {
                                    blockedBy = (hazard ?? nose) + " (boxed in after going round " + detours + " obstacle" + (detours == 1 ? "" : "s") + ")";
                                    state = State.Stop;
                                    stateSince = ut;
                                    break;
                                }
                                reverses++;
                                reverseFrom = v.CoMD;
                                state = State.Reverse;
                                stateSince = ut;
                                detouring = false;
                                break;
                            }
                        }
                        // Past the obstacle and the direct line is open again: forget which side was being followed.
                        else if (!detouring && detourSide != 0 && LookAhead(v, up, toFinal.normalized, 0, Math.Min(distance, 70)) == null) detourSide = 0;
                    }

                    // Slow down for sharp turns and for the approach; fast, hard steering flips rovers.
                    double wanted = Speed * OrbitMath.Clamp(1.0 - Math.Abs(error) / 80.0, 0.25, 1.0);
                    if (detouring) wanted = Math.Min(wanted, Math.Abs(error) > 25 ? 2.5 : 5.0);
                    double left = Math.Max(0, distance - StopDistance);
                    // FORK: R4-380 (r4) -- the last 10 m at 0.25 m/s, brakes over 0.3 (was 0.3..0.5 + 0.15). A drive on to touch (stop
                    // distance 0) takes the last metre at 0.4: an armed Klaw took hold at 0.47 m/s and not at 0.25 (dev runs, the Mun)
                    if (creep) wanted = Math.Min(wanted, pressOn && left <= 1.0 ? 0.4 : left <= 10 ? 0.25 : Math.Sqrt(2.0 * 0.5 * (left - 10)) + 0.25);
                    else wanted = Math.Min(wanted, Math.Sqrt(2.0 * 1.2 * left) + 1.5);
                    double speedError = wanted - forwardSpeed;
                    integral = OrbitMath.Clamp(integral + speedError * TimeWarp.fixedDeltaTime * 0.15, -0.5, 0.5);
                    ap.WheelThrottle = (float)OrbitMath.Clamp(0.35 * speedError + integral, -1, 1);
                    bool tooFast = forwardSpeed > wanted + (creep && left < 15 ? 0.05 : 2.5);
                    if (creep && forwardSpeed > topCreep && left <= 1.0) topCreep = forwardSpeed;
                    if (v.ActionGroups[KSPActionGroup.Brakes] != tooFast) v.ActionGroups.SetGroup(KSPActionGroup.Brakes, tooFast);

                    double authority = OrbitMath.Clamp(6.0 / Math.Max(1.0, Math.Abs(forwardSpeed)), 0.12, 1.0);
                    ap.WheelSteer = (float)(steerSign * -OrbitMath.Clamp(error / 25.0, -1, 1) * authority);
                    CheckSteering(ap, ut, error, forwardSpeed);   // FORK: R4-110 (r4)

                    if (Math.Abs(forwardSpeed) > (creep ? Math.Min(0.3, 0.5 * wanted) : 0.3)) lastMovingUT = ut;   // FORK: R4-380 (r4)
                    if (ut - lastMovingUT > 20) { Fail("stuck: not moving for 20 s with " + Math.Round(distance) + " m to go (" + Power(v) + ")" + DamagedText(v)); return; }   // FORK: R4-113 (r4)
                    // FORK: R4-172 (r4) -- tipped over for 1.5 s, not one sample (a bump read as a tip-over)
                    float tilt = Vector3.Angle((Vector3)up, v.ReferenceTransform.rotation * UpAxisGuess());
                    if (tilt > 70f && ut - stateSince > 3) { if (tippedSince < 0) tippedSince = ut; }
                    else tippedSince = -1;
                    if (tippedSince >= 0 && ut - tippedSince > 1.5)
                    {
                        Fail("the rover has tipped over (" + Math.Round(tilt) + " deg from upright) " + Math.Round(distance) + " m from the target");
                        return;
                    }
                    break;
                }

                case State.Reverse:
                {
                    Phase = "backing away from " + (lastObstacle ?? "an obstacle");
                    double moved = (v.CoMD - reverseFrom).magnitude;
                    if (v.ActionGroups[KSPActionGroup.Brakes]) v.ActionGroups.SetGroup(KSPActionGroup.Brakes, false);
                    ap.WheelSteer = 0;
                    ap.WheelThrottle = -0.7f;
                    lastMovingUT = ut;
                    if (moved > 9 || ut - stateSince > 7)
                    {
                        ap.WheelThrottle = 0;
                        state = State.Drive;
                        stateSince = ut;
                        lastPlanUT = -100;
                    }
                    break;
                }

                case State.Stop:
                    Phase = "stopping";
                    ap.WheelThrottle = 0; ap.WheelSteer = 0;
                    if (!v.ActionGroups[KSPActionGroup.Brakes]) v.ActionGroups.SetGroup(KSPActionGroup.Brakes, true);
                    if (v.srfSpeed < 0.3 || ut - stateSince > 20)
                    {
                        if (blockedBy != null)
                            Fail("stopped " + Math.Round(distance) + " m short of the target at latitude " + Math.Round(v.latitude, 4) + ", longitude " + Math.Round(v.longitude, 4) + ": " + blockedBy +
                                 ". Brakes are on");
                        else if (targetIsVessel && !double.IsNaN(gapNow))   // FORK: R4-380 (r4)
                            Finish("arrived with a gap of " + Math.Round(gapNow, 2) + " m to " + Label + " (stop distance " + Math.Round(StopDistance, 2) + " m) at latitude " + Math.Round(v.latitude, 5) + ", longitude " + Math.Round(v.longitude, 5) +
                                   " after " + Math.Round(ut - startUT) + " s, " + Math.Round(v.srfSpeed, 2) + " m/s at the stop; brakes are on" +
                                   (pressedNoHold ? ". It met the target at " + Math.Round(topCreep, 2) + " m/s, stood against the target for 5 s and nothing took hold: no Klaw or port met it (ksp_vessel_parts: is the Klaw armed and at the front?)" : ""));
                        else
                            Finish("arrived " + Math.Round(distance) + " m from the target at latitude " + Math.Round(v.latitude, 4) + ", longitude " + Math.Round(v.longitude, 4) +
                                   " after " + Math.Round(ut - startUT) + " s" + (detours > 0 ? ", going round " + detours + " obstacle" + (detours > 1 ? "s" : "") : "") + "; brakes are on");
                    }
                    break;
            }
        }

        double lastLookUT = -1;
        string blockedBy;

        /// <summary>
        /// FORK: R4-110 (r4) -- the steering's sign checked on the way: while the rover rolls forward with the steering hard over (the
        /// target more than 30 deg off the nose) the heading error must fall; grown by 10 deg in 5 s, or still beyond 150 deg and not
        /// falling, the sign is turned round, at most twice in a drive, each said in a flight event.
        /// </summary>
        void CheckSteering(Autopilot ap, double ut, double error, double forwardSpeed)
        {
            double size = Math.Abs(error);
            if (size <= 30 || forwardSpeed < 0.5 || steerFlips >= 2 || detouring) { steerWatchSince = -1; return; }
            if (steerWatchSince < 0) { steerWatchSince = ut; steerWatchError = size; return; }
            if (ut - steerWatchSince < 5) return;
            bool grew = size > steerWatchError + 10, stuckBehind = steerWatchError > 150 && size > 150 && size > steerWatchError - 3;
            if (grew || stuckBehind)
            {
                steerSign = -steerSign;
                steerFlips++;
                integral = 0;
                ap.Log.Add("drive: the target went from " + Math.Round(steerWatchError) + " to " + Math.Round(size) + " deg off the nose in " + Math.Round(ut - steerWatchSince) + " s with the steering hard over: steering the other way");
            }
            steerWatchSince = ut;
            steerWatchError = size;
        }

        /// <summary>FORK: R4-113 (r4) -- the wheels the game counts as damaged (ModuleWheelDamage.isDamaged).</summary>
        static List<Part> DamagedWheels(Vessel v)
        {
            var list = new List<Part>();
            foreach (Part p in v.parts)
            {
                ModuleWheels.ModuleWheelDamage d = p.FindModuleImplementing<ModuleWheels.ModuleWheelDamage>();
                if (d != null && d.isDamaged) list.Add(p);
            }
            return list;
        }

        static string DamagedText(Vessel v)
        {
            List<Part> d = DamagedWheels(v);
            return d.Count == 0 ? "" : "; damaged wheel" + (d.Count > 1 ? "s" : "") + ": " + Titles(d) + " (ksp_eva repair, an engineer with a repair kit)";
        }

        static string Titles(List<Part> parts)
        {
            var names = new List<string>();
            foreach (Part p in parts) names.Add(p.partInfo != null ? p.partInfo.title : p.name);
            return string.Join(", ", names.ToArray());
        }

        /// <summary>
        /// Choose a way round whatever is ahead: the open direction closest to the line to the target, on
        /// the side already being followed if there is one. Sets a way-point about 35 m that way.
        /// </summary>
        bool PlanDetour(Vessel v, Vector3d up, Vector3d toFinal, string hazard)
        {
            if (detours >= 40) return false;
            Vector3d line = toFinal.normalized;
            // Long legs first; in a tight spot settle for a short one.
            foreach (double leg in new[] { 40.0, 24.0, 14.0 })
            {
                foreach (double size in new[] { 35.0, 60.0, 85.0, 110.0, 140.0, 165.0 })
                {
                    foreach (int sign in new[] { 1, -1 })
                    {
                        if (detourSide != 0 && sign != detourSide) continue;
                        Vector3d direction = QuaternionD.AngleAxis(size * sign, up) * line;
                        if (LookAhead(v, up, direction, 0, leg + 8) != null) continue;
                        Vector3d spot = v.CoMD + direction * leg;
                        detourLat = v.mainBody.GetLatitude(spot);
                        detourLon = v.mainBody.GetLongitude(spot);
                        detouring = true;
                        detourSide = sign;
                        detours++;
                        int cut = hazard.IndexOf(" is ", StringComparison.Ordinal);
                        string what = cut > 0 ? hazard.Substring(0, cut) : "an obstacle";
                        if (what != lastObstacle || detours == 1) Autopilot.I.Log.Add("going round " + what);
                        lastObstacle = what;
                        return true;
                    }
                }
            }
            return false;
        }

        /// <summary>
        /// FORK: R4-380 (r4) -- the gap between this craft and the target vessel: the target's point nearest this craft's centre, this
        /// craft's point nearest that, and the target's nearest to that again (box, sphere, capsule and convex mesh colliders exactly,
        /// others by their bounds; wheel colliders left out). NaN when the target is not loaded or over 150 m away (then the distance to
        /// where it stands counts, as before).
        /// </summary>
        double Gap(Vessel v)
        {
            if (TargetVessel == null || !TargetVessel.loaded) return double.NaN;
            if ((TargetVessel.CoMD - v.CoMD).magnitude > 150) return double.NaN;
            Vector3 onTarget = Nearest(TargetVessel, (Vector3)v.CoMD, out bool found);
            if (!found) return double.NaN;
            Vector3 onMe = Nearest(v, onTarget, out bool mine);
            if (!mine) return (onTarget - (Vector3)v.CoMD).magnitude;
            onTarget = Nearest(TargetVessel, onMe, out found);
            return (onTarget - onMe).magnitude;
        }

        static Vector3 Nearest(Vessel vessel, Vector3 point, out bool found)
        {
            found = false;
            float best = float.MaxValue;
            Vector3 at = point;
            foreach (Part p in vessel.parts)
            {
                if (p == null) continue;
                foreach (Collider c in p.GetComponentsInChildren<Collider>())
                {
                    if (c == null || !c.enabled || c.isTrigger || !c.gameObject.activeInHierarchy || c is WheelCollider) continue;
                    bool exact = c is BoxCollider || c is SphereCollider || c is CapsuleCollider || (c is MeshCollider mc && mc.convex);
                    Vector3 q = exact ? c.ClosestPoint(point) : c.bounds.ClosestPoint(point);
                    float d = (q - point).sqrMagnitude;
                    if (d < best) { best = d; at = q; found = true; }
                }
            }
            return at;
        }

        /// <summary>
        /// Feel along a direction for a wall, another vessel or a drop. With a speed it looks as far as the
        /// rover needs to stop; with a fixed reach it checks a whole stretch of ground. Returns a
        /// description of what is in the way, or null when the path is clear.
        /// </summary>
        string LookAhead(Vessel v, Vector3d up, Vector3d direction, double speed, double limit)
        {
            Vector3 forward = ((Vector3)direction).normalized;
            Vector3 upward = (Vector3)up;
            bool stretch = speed <= 0;
            float reach = (float)(stretch ? limit : Math.Min(limit, Math.Max(10.0, speed * speed / (2.0 * 2.0) + speed * 1.0 + 6.0)));
            if (reach < 1f) return null;
            const int mask = (1 << 15) | (1 << 0) | (1 << 19);
            foreach (float lift in new[] { 0.5f, 1.4f })
            {
                Vector3 origin = (Vector3)v.CoMD + upward * lift;
                RaycastHit[] hits = Physics.RaycastAll(origin, forward, reach, mask);
                float nearest = float.MaxValue;
                string what = null;
                foreach (RaycastHit hit in hits)
                {
                    Part part = hit.collider.GetComponentInParent<Part>();
                    if (part != null && part.vessel == v) continue;
                    if (part != null && targetIsVessel && part.vessel == TargetVessel) continue;   // FORK: R4-380 (r4) -- the target is the goal
                    // Ground that rises gently is not an obstacle; a wall or a steep bank is.
                    if (part == null && Vector3.Angle(hit.normal, upward) < 40f) continue;
                    if (hit.distance >= nearest) continue;
                    nearest = hit.distance;
                    if (part != null) what = "'" + part.vessel.GetDisplayName() + "' is " + Math.Round(hit.distance) + " m ahead";
                    else
                    {
                        string name = null;
                        for (Transform t = hit.collider.transform; t != null; t = t.parent)
                            if (t.GetComponent<PQSCity>() != null || t.GetComponent<PQSCity2>() != null || t.GetComponent<Upgradeables.UpgradeableObject>() != null) { name = t.name; break; }
                        what = (name != null ? "a building (" + name + ")" : "a steep bank or cliff face") + " is " + Math.Round(hit.distance) + " m ahead";
                    }
                }
                if (what != null) return what;
            }

            // Drops: the ground a little way along is well below the wheels.
            double wheelHeight = v.heightFromTerrain >= 0 ? v.heightFromTerrain : 1.0;
            var probes = new System.Collections.Generic.List<float>();
            if (stretch) for (float d = 8f; d <= reach; d += 12f) probes.Add(d);
            else probes.Add((float)Math.Min(limit, Math.Max(6.0, speed * 1.6 + 4.0)));
            foreach (float ahead in probes)
            {
                Vector3 probe = (Vector3)v.CoMD + forward * ahead + upward * 3f;
                if (Physics.Raycast(probe, -upward, out RaycastHit ground, 60f, 1 << 15))
                {
                    double fall = ground.distance - 3.0 - wheelHeight;
                    if (fall > 2.5 + ahead * 0.25) return "the ground drops " + Math.Round(fall, 1) + " m about " + Math.Round(ahead) + " m ahead";
                }
                else if (v.mainBody.pqsController != null) return "there is no ground " + Math.Round(ahead) + " m ahead (an edge)";
            }
            return null;
        }

        Vector3 upAxisLocal = Vector3.zero;

        /// <summary>The body axis that pointed at the sky when the drive began; used to notice a roll-over.</summary>
        Vector3 UpAxisGuess()
        {
            if (upAxisLocal != Vector3.zero) return upAxisLocal;
            Vessel v = FlightGlobals.ActiveVessel;
            Vector3 local = Quaternion.Inverse(v.ReferenceTransform.rotation) * (Vector3)Guidance.Up(v);
            Vector3 best = Vector3.up; float bestDot = -1f;
            foreach (Vector3 axis in new[] { Vector3.up, Vector3.down, Vector3.forward, Vector3.back, Vector3.right, Vector3.left })
            {
                float d = Vector3.Dot(local, axis);
                if (d > bestDot) { bestDot = d; best = axis; }
            }
            upAxisLocal = best;
            return best;
        }

        // FORK: R4-111 (r4)
        double chargeAtStart = -1;
        bool lowChargeSaid;

        static void ChargeOf(Vessel v, out double ec, out double max)
        {
            ec = 0; max = 0;
            foreach (Part p in v.parts)
                foreach (PartResource r in p.Resources)
                    if (r.resourceName == "ElectricCharge" && r.flowState) { ec += r.amount; max += r.maxAmount; }
        }

        static string Power(Vessel v)
        {
            double ec = 0, max = 0;
            foreach (Part p in v.parts)
                foreach (PartResource r in p.Resources)
                    if (r.resourceName == "ElectricCharge") { ec += r.amount; max += r.maxAmount; }
            return "electric charge " + Math.Round(ec) + " of " + Math.Round(max);
        }

        public override JObj Detail()
        {
            Vessel v = FlightGlobals.ActiveVessel;
            if (v == null) return null;
            return new JObj().Add("distance_m", Math.Round(TargetVector(v).magnitude)).Add("speed", Math.Round(v.srfSpeed, 1));
        }

        public override void OnEnd(Autopilot ap)
        {
            ap.WheelThrottle = null;
            ap.WheelSteer = null;
            Vessel v = FlightGlobals.ActiveVessel;
            if (v != null && !ap.HandingOver) v.ActionGroups.SetGroup(KSPActionGroup.Brakes, true);
        }
    }
}
