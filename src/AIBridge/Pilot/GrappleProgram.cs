//=====================================================================================\
// Project: KSP AI Bridge (fork)
//    Repo: ksp-ai-bridge
//    File: src/AIBridge/Pilot/GrappleProgram.cs
// Version: 1.0.0
// Changed: 2026-12-03 07:05:48 PM PST
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// Notes:
//   cs29: Klaw support in ksp_dock (the AI flies a Klaw into a craft with no docking port,
//   grabs it, and lets go again). The Klaw (ModuleGrappleNode) grabs any part it touches,
//   read in the game's code (CheckGrappleContact, FindContactParts, SetupFSM) and its
//   parts' configs:
//     armed       only once its Arm animation (ModuleAnimateGeneric, Progress 1) is done;
//                 the module is "Disabled" until then and "Ready" after
//     contact     a ray from its tip finds a part within captureRange (0.1 m), the tip faces
//                 into the surface (captureMinFwdDot 0.733: within about 43 degrees), and the
//                 two parts' speeds differ by less than captureMaxRvel (1 m/s)
//     grabbed     Part.Couple: the two craft become one ("Grappled")
//   So this program does what DockProgram (upstream's) does for a port, with a place on the
//   target's hull in the port's place: at the start a ray from the Klaw toward the target
//   part (or the target's nearest part) finds a point on its surface and the surface's
//   facing there, both kept in that part's own frame, so they turn with the target. The
//   Klaw is turned to face into that surface, flown round to a point in front of it, and
//   brought in along the facing at a crawl until it grabs. The flying law (speeds from the
//   gap, thruster effort from the speed error, the check of which way the thrusters push,
//   backing off to line up again) is DockProgram's, kept the same on purpose.
//   Under LunaMultiplayer the grab is Part.Couple, which LMP patches, so the other players
//   see it; arming is ModuleAnimateGeneric.Toggle, whose fields LMP tracks.
//-------------------------------------------------------------------------------------/
using System;
using UnityEngine;

namespace AIBridge.Pilot
{
    /// <summary>
    /// Grab another craft with a Klaw: arm it, face a place on the target's hull, fly round to the front of
    /// that place and close in at a crawl until the Klaw takes hold.
    /// </summary>
    public sealed class GrappleProgram : Program
    {
        public override string Name => "grabbing " + targetName + " with the Klaw";
        public ModuleGrappleNode Klaw;
        public Vessel Target;
        /// <summary>The part to grab; null: whichever part of the target the Klaw's ray meets first.</summary>
        public Part TargetPart;
        public double MaxSpeed = 1.0, StandoffDistance = 12.0;
        // FORK: R4-260 (r4) -- speed given: the top speed at every range (was the lowest far out, up to 8 m/s); not given: up to 5 m/s far out
        public bool SpeedGiven;

        enum State { Arm, Find, Align, Pulse, Clear, Standoff, Approach }
        State state = State.Arm;
        bool started, rcsWasOn, armAsked;
        string targetName = "the target", grabbedName = "";
        double startUT, armSince = -1, lastArmProgress = -1, alignedSince = -1, clearRadius = 6, startMono, findSince = -1;
        double axial, lateral, relSpeed, alignError, turnRate;
        bool turnLogged;
        // FORK: R4-260 (r4) -- which way and how hard the thrusters push, measured (as DockProgram)
        readonly RcsPush push = new RcsPush();
        bool stoppingDry;
        // FORK: R4-267 (r4) -- an abort asked: brake to rest against the target, then end (as DockProgram)
        double abortSince = -1;
        int retries;
        // The place on the hull, in the anchor part's own frame.
        Part anchor;
        Vector3 localPoint, localFacing;

        /// <summary>FORK: R4-267 (r4) -- stop the grab: brake to rest against the target on the thrusters, then end.</summary>
        public void Abort(Autopilot ap)
        {
            if (abortSince >= 0) return;
            abortSince = Planetarium.GetUniversalTime();
            ap.Log.Add("Klaw approach aborted: braking to rest against " + targetName);
        }

        public bool Aborting => abortSince >= 0;

        public static bool Grabbed(ModuleGrappleNode k) => k != null && k.state != null && k.state.StartsWith("Grappled", StringComparison.OrdinalIgnoreCase);
        public static bool Ready(ModuleGrappleNode k) => k != null && k.state != null && k.state.StartsWith("Ready", StringComparison.OrdinalIgnoreCase);

        /// <summary>The Klaw's Arm animation: the module named by deployAnimationController, else the part's first ModuleAnimateGeneric.</summary>
        public static ModuleAnimateGeneric Arming(ModuleGrappleNode k)
        {
            if (k == null || k.part == null) return null;
            int i = k.deployAnimationController;
            if (i >= 0 && i < k.part.Modules.Count && k.part.Modules[i] is ModuleAnimateGeneric g) return g;
            return k.part.FindModuleImplementing<ModuleAnimateGeneric>();
        }

        // A dock merges the two craft; whichever object survives becomes the active vessel (as DockProgram).
        public override bool SurvivesVesselChange(Vessel now) => Klaw != null && Klaw.vessel == now;
        // Under LunaMultiplayer a rebuilt craft is a new object: the Klaw kept here is the old one's part (as DockProgram, cs27).
        public override bool SurvivesRebuild(Vessel now) => false;

        void Begin(Autopilot ap, Vessel v)
        {
            started = true;
            startUT = Planetarium.GetUniversalTime();
            targetName = Target.GetDisplayName();
            rcsWasOn = v.ActionGroups[KSPActionGroup.RCS];
            v.ActionGroups.SetGroup(KSPActionGroup.RCS, true);
            try { Klaw.MakeReferenceTransform(); } catch { }
            try { FlightGlobals.fetch.SetVesselTarget(Target, true); } catch { }
            startMono = Monoprop(v);
            push.Begin(v);
            double own = 0;
            foreach (Part p in v.parts) own = Math.Max(own, (p.transform.position - Klaw.nodeTransform.position).magnitude);
            double reach = 0;
            Vector3 middle = TargetPart != null ? TargetPart.transform.position : Target.transform.position;
            foreach (Part p in Target.parts) reach = Math.Max(reach, (p.transform.position - middle).magnitude);
            clearRadius = OrbitMath.Clamp(reach * 0.6 + own * 0.6 + 4, 5, 80);
            StandoffDistance = Math.Max(StandoffDistance, Math.Min(40, own * 0.5 + 8));
        }

        /// <summary>
        /// The place to grab: a ray from the Klaw's tip toward the target part (or the target's middle). The first
        /// part of the target it meets, the point and the surface's facing there, kept in that part's frame.
        /// </summary>
        bool FindPlace()
        {
            Vector3 from = Klaw.nodeTransform.position;
            Vector3 aim = TargetPart != null ? TargetPart.transform.position : (Vector3)Target.CoMD;
            Vector3 dir = aim - from;
            float length = dir.magnitude + 50f;
            if (dir.sqrMagnitude < 1e-4f) return false;
            RaycastHit[] hits = Physics.RaycastAll(from, dir.normalized, length);
            RaycastHit best = default(RaycastHit);
            Part bestPart = null;
            float bestDistance = float.MaxValue;
            foreach (RaycastHit h in hits)
            {
                if (h.collider == null) continue;
                Part p = FlightGlobals.GetPartUpwardsCached(h.collider.gameObject);
                if (p == null || p.vessel != Target) continue;
                if (TargetPart != null && p != TargetPart) continue;
                if (h.distance < bestDistance) { bestDistance = h.distance; best = h; bestPart = p; }
            }
            if (bestPart == null) return false;
            anchor = bestPart;
            localPoint = anchor.transform.InverseTransformPoint(best.point);
            localFacing = anchor.transform.InverseTransformDirection(best.normal.normalized);
            grabbedName = anchor.partInfo != null ? anchor.partInfo.title : anchor.name;
            return true;
        }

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
            if (Klaw == null || Klaw.part == null) { Fail("the Klaw was lost"); return; }
            if (Grabbed(Klaw) || (Target != null && Target == v))
            {
                Finish("grabbed " + targetName + (grabbedName.Length > 0 ? " by its " + grabbedName : "") + " with the Klaw; the combined vessel has " + v.parts.Count + " parts" +
                       (Klaw.IsLoose() ? "; the Klaw's pivot is free (ksp_part_action \"Lock Pivot\" holds it stiff)" : "") + UsedNote(v));
                return;
            }
            if (!started) Begin(ap, v);
            if (Target == null || Target.state == Vessel.State.DEAD || !Target.loaded) { Fail("the target vessel is gone or too far away to be loaded"); return; }
            if (TargetPart != null && (TargetPart.vessel == null || TargetPart.vessel != Target)) { Fail("the part to grab is no longer on " + targetName); return; }
            if (!v.IsControllable) { Fail("lost control of the vessel"); return; }

            // Armed first: the Klaw grabs nothing until its Arm animation is done.
            if (state == State.Arm)
            {
                ap.Translation = Vector3d.zero;
                if (Ready(Klaw)) { state = State.Find; ap.Log.Add("the Klaw is armed"); }
                else
                {
                    ModuleAnimateGeneric arm = Arming(Klaw);
                    if (arm == null) { Fail("the Klaw has no Arm animation to work it"); return; }
                    if (armSince < 0) armSince = ut;
                    double progress = arm.Progress;
                    // Ask once, and again only if it has stopped short (the last ask may have been taken as a Disarm).
                    if (!armAsked || (ut - armSince > 6 && progress <= lastArmProgress + 1e-4 && progress < 1))
                    {
                        AIBridge.Api.Multiplayer.PartButton(arm, "Toggle");
                        arm.Toggle();
                        armAsked = true;
                        armSince = ut;
                        ap.Log.Add("arming the Klaw");
                    }
                    lastArmProgress = progress;
                    Phase = "arming the Klaw, " + Math.Round(progress * 100) + "%";
                    if (ut - startUT > 40) { Fail("the Klaw did not arm (" + Klaw.state + ")"); return; }
                    return;
                }
            }
            if (!Ready(Klaw)) { Fail("the Klaw is no longer ready (" + Klaw.state + ")"); return; }

            if (state == State.Find)
            {
                ap.Translation = Vector3d.zero;
                if (findSince < 0) findSince = ut;
                if (!FindPlace())
                {
                    Phase = "looking for a place on " + targetName + " to grab";
                    if (ut - findSince > 10) { Fail("found no part of " + targetName + " in front of the Klaw" + (TargetPart != null ? " (the part asked for may be hidden behind others)" : "")); return; }
                    return;
                }
                ap.Log.Add("grabbing " + targetName + " by its " + grabbedName);
                state = State.Align;
            }
            if (anchor == null || anchor.vessel != Target) { Fail("the part to grab is no longer on " + targetName); return; }

            Transform mine = Klaw.nodeTransform;
            Vector3d point = anchor.transform.TransformPoint(localPoint);
            Vector3d axis = ((Vector3d)anchor.transform.TransformDirection(localFacing)).normalized;   // out of the hull, toward where the Klaw comes from
            Vector3d offset = (Vector3d)mine.position - point;
            axial = Vector3d.Dot(offset, axis);
            Vector3d side = offset - axis * axial;
            lateral = side.magnitude;
            double range = offset.magnitude;

            // Speed against the target: close in, in the target's own turning frame (as DockProgram).
            // FORK: R4-268 (r4) -- this craft's centre of mass, not the Klaw's tip, and steady only when not turning against the target (as DockProgram)
            Vector3d relative = v.obt_velocity - Target.obt_velocity;
            turnRate = ((Vector3d)Target.angularVelocity).magnitude * 180.0 / Math.PI;
            Rigidbody theirBody = anchor.Rigidbody, myBody = Klaw.part.Rigidbody;
            bool steady = true;
            if (theirBody != null && myBody != null)
            {
                Vector3 com = (Vector3)v.CoMD;
                Vector3d inFrame = (Vector3d)myBody.GetPointVelocity(com) - (Vector3d)theirBody.GetPointVelocity(com);
                double blend = OrbitMath.Clamp((90.0 - range) / 45.0, 0, 1);
                relative = relative * (1.0 - blend) + inFrame * blend;
                steady = Vector3d.Exclude((Vector3d)mine.forward, (Vector3d)(myBody.angularVelocity - theirBody.angularVelocity)).magnitude * 180.0 / Math.PI < 1.5;
            }
            relSpeed = relative.magnitude;
            alignError = Vector3d.Angle(mine.forward, -axis);
            if (turnRate > 12) { Fail("the target is tumbling at " + Math.Round(turnRate) + "° per second, too fast to follow"); return; }
            if (turnRate > 0.3 && !turnLogged) { turnLogged = true; ap.Log.Add("the target is turning at " + Math.Round(turnRate, 1) + "° per second; following it round"); }
            if (range > 2500) { Fail("the target is " + Math.Round(range) + " m away; rendezvous first (get within 2 km, ideally 200 m, at low relative speed)"); return; }
            if (ut - startUT > 1500) { Fail("no grab after 25 minutes; " + Describe()); return; }
            if (Monoprop(v) <= 0.001 && startMono > 0) { Fail("out of monopropellant " + Math.Round(range, 1) + " m from the target"); return; }

            // The Klaw faces into the hull the whole way in; its roll does not matter.
            ap.FixedDirection = -axis;
            ap.SetAttitude(AttitudeMode.Fixed);
            ap.RollFrom = ap.RollToward = null;
            bool aligned = alignError < 8.0;
            if (aligned) { if (alignedSince < 0) alignedSince = ut; } else alignedSince = -1;

            Vector3d wantedVelocity;
            // FORK: R4-260 (r4) -- the speed asked for is the top at every range; the push is the measured one
            double speedCap = range > 60 ? OrbitMath.Clamp(push.BrakeSpeed(range - 40), Math.Min(MaxSpeed, 0.5), SpeedGiven ? MaxSpeed : 5.0)
                                         : Math.Min(OrbitMath.Clamp(range / 40.0, 0.25, Math.Max(0.25, MaxSpeed)), Math.Max(0.25, push.BrakeSpeed(range)));
            Vector3d sideDir = lateral > 0.05 ? side / lateral : Vector3d.Exclude(axis, (Vector3d)anchor.transform.up).normalized;
            if (sideDir.magnitude < 0.5) sideDir = Vector3d.Exclude(axis, (Vector3d)anchor.transform.right).normalized;
            // FORK: R4-267 (r4) -- aborted: nothing but braking until at rest against the target
            if (abortSince >= 0)
            {
                Phase = "aborted: braking to rest, " + Math.Round(relSpeed, 2) + " m/s, " + Math.Round(range, 1) + " m from " + targetName;
                if (relSpeed < 0.05) { Finish("aborted as asked: at rest " + Math.Round(range, 1) + " m from " + targetName + " (" + Describe() + ")"); return; }
                if (ut - abortSince > 180) { Fail("aborted, but not at rest after 3 minutes of braking: " + Describe()); return; }
                ap.Translation = push.Command(ap, ut, Vector3d.zero, relative, v, steady);
                return;
            }
            switch (state)
            {
                case State.Align:
                    Phase = "turning the Klaw to face " + targetName + ", " + Math.Round(alignError) + "° off, " + Math.Round(range, 1) + " m away";
                    wantedVelocity = Vector3d.zero;
                    if (alignedSince >= 0 && ut - alignedSince > 1.5)
                    {
                        // FORK: R4-268 (r4) -- lined up: brake to rest, then the test pulses (as DockProgram)
                        if (push.Pulsed) state = AfterAlign();
                        else if (relSpeed < Math.Min(0.3, 0.03 * range + 0.02)) state = State.Pulse;
                        else if (relSpeed > 0.5 || ut - alignedSince > 15) { push.NoPulses(ap, relSpeed); state = AfterAlign(); }
                        else Phase = "lined up, braking to rest before the test pulses, " + Math.Round(relSpeed, 2) + " m/s, " + Math.Round(range, 1) + " m from " + targetName;
                    }
                    break;
                case State.Pulse:
                {
                    Vector3d? pulse = push.Pulse(ap, ut, relative, v);
                    if (pulse.HasValue)
                    {
                        Phase = "test pulses at rest (" + push.PulsePhase + "): which way and how hard the thrusters push, " + Math.Round(range, 1) + " m from " + targetName;
                        ap.Translation = pulse.Value;
                        return;
                    }
                    state = AfterAlign();
                    wantedVelocity = Vector3d.zero;
                    break;
                }
                case State.Clear:
                {
                    Vector3d goal;
                    if (axial >= StandoffDistance * 0.8) { state = State.Standoff; goto case State.Standoff; }
                    if (lateral < clearRadius) goal = axis * axial + sideDir * (clearRadius + 3);
                    else goal = axis * StandoffDistance + sideDir * lateral;
                    Phase = "flying round to the front of the " + grabbedName + ", " + Math.Round(range, 1) + " m away";
                    wantedVelocity = push.Toward(goal - offset, speedCap);
                    break;
                }
                case State.Standoff:
                {
                    Vector3d goal = axis * StandoffDistance;
                    Vector3d gap = goal - offset;
                    Phase = "lining up " + Math.Round(StandoffDistance) + " m in front of the " + grabbedName + ", " + Math.Round(gap.magnitude, 1) + " m to go";
                    wantedVelocity = push.Toward(gap, speedCap);
                    if (axial < 2 && lateral > 2) { state = State.Clear; break; }
                    if ((gap.magnitude < 1.5 || (lateral < 1.2 && axial > 2 && axial < StandoffDistance + 4)) && relSpeed < 0.3 && aligned) state = State.Approach;
                    break;
                }
                case State.Approach:
                default:
                {
                    Phase = "closing in, " + Math.Round(axial, 2) + " m out, " + Math.Round(lateral, 2) + " m off the line, " + Math.Round(relSpeed, 2) + " m/s";
                    // Slow as the gap closes but never stopped: the Klaw takes hold on touching, below 1 m/s.
                    double closing = OrbitMath.Clamp(axial / 15.0, 0.12, Math.Min(0.6, Math.Max(0.12, MaxSpeed)));
                    closing = Math.Min(closing, Math.Max(0.12, push.BrakeSpeed(axial)));   // FORK: R4-260 (r4)
                    if (!aligned || lateral > 0.4 + 0.08 * Math.Max(0, axial)) closing = Math.Min(closing, 0.03);
                    Vector3d sideways = -side * 0.3;
                    if (sideways.magnitude > 0.4) sideways = sideways.normalized * 0.4;
                    wantedVelocity = -axis * closing + sideways;
                    if (axial < -0.4 || (axial < 4 && lateral > 1.5 + 0.3 * Math.Max(0, axial))) Retreat(ap, axial < -0.4 ? "touched without taking hold" : "came in " + Math.Round(lateral, 1) + " m off the line");
                    break;
                }
            }

            // FORK: R4-260 (r4) -- stop while there is enough to stop with (as DockProgram)
            if (!stoppingDry && range > 10 && !(state == State.Approach && axial < 5) && push.MonoPeak > 0 && push.MonoLeft < push.StopReserve(relSpeed))
            {
                stoppingDry = true;
                ap.Log.Add("monopropellant low (" + Math.Round(push.MonoLeft, 1) + " units, " + Math.Round(push.MonoPeak, 2) + " a second at full push): stopping " + Math.Round(range) + " m from the target while it can");
            }
            if (stoppingDry)
            {
                Phase = "stopping short of " + targetName + ": monopropellant low, " + Math.Round(relSpeed, 2) + " m/s";
                wantedVelocity = Vector3d.zero;
                if (relSpeed < 0.05) { Fail("stopped " + Math.Round(range, 1) + " m from the target with " + Math.Round(push.MonoLeft, 1) + " units of monopropellant: too little to finish at this craft's rate (" + Math.Round(push.MonoPeak, 2) + " a second at full push); " + Describe()); return; }
            }
            ap.Translation = push.Command(ap, ut, wantedVelocity, relative, v, steady);
        }

        State AfterAlign() => axial > 3 && lateral < Math.Max(1.5, 0.25 * axial) ? State.Approach : State.Clear;

        void Retreat(Autopilot ap, string why)
        {
            retries++;
            if (retries > 4) { Fail("could not take hold after " + retries + " tries; " + Describe()); return; }
            ap.Log.Add("backing off to line up again: " + why);
            state = State.Standoff;
        }

        string Describe() => Math.Round(axial, 1) + " m out from the " + grabbedName + ", " + Math.Round(lateral, 1) + " m off the line, " + Math.Round(relSpeed, 2) + " m/s relative, " + Math.Round(alignError) + "° misaligned";

        string UsedNote(Vessel v)
        {
            double used = startMono - Monoprop(v);
            return used > 0.01 ? "; used " + Math.Round(used, 1) + " units of monopropellant" : "";
        }

        public override JObj Detail() => new JObj().Add("klaw", Klaw != null ? Klaw.state : "lost").Add("grab_at", grabbedName).Add("along_axis_m", Math.Round(axial, 2)).Add("off_axis_m", Math.Round(lateral, 2))
            .Add("relative_speed", Math.Round(relSpeed, 3)).Add("misaligned_deg", Math.Round(alignError, 1)).Add("target_turning_deg_s", Math.Round(turnRate, 2)).Add("attempt", retries + 1)
            .AddIf(started, "push", started ? push.Detail(new JObj()) : null);

        public override void OnEnd(Autopilot ap)
        {
            ap.Translation = null;
            ap.RollFrom = ap.RollToward = null;
            ap.SetAttitude(AttitudeMode.Off);
            Vessel v = FlightGlobals.ActiveVessel;
            if (v != null && !rcsWasOn) v.ActionGroups.SetGroup(KSPActionGroup.RCS, false);
        }
    }
}

// 2026-12-03 - 1.0.0: First version, change set cs29.
// 2026-12-13 - 1.1.0: R4-260: speeds and braking on the measured RCS push (RcsPush); speed a cap at every range; stop before running dry.
