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
        // FORK: R4-174 (r4) test fix -- electric engines being lit again under a moment of throttle
        System.Collections.Generic.List<ModuleEngines> relight;
        double relightFrom, relightAt;
        int relightStep;

        public override string Name => "execute maneuver node";
        public override bool Powered => true;   // FORK: cs72 (r4) -- settles first (SettleGate); not as a landing's prelude, which is never started alone

        public bool UseWarp = true;
        public bool AutoStage = true;
        // FORK: R4-271 (r4) -- NaN: chosen when the burn starts, FineTolerance for a node under FineBelowDv, else 0.02. Upstream stopped
        // every burn 0.02 m/s short: a test's four rendezvous burns of 0.06 to 0.26 m/s each gave 0.016 to 0.023 m/s less than planned
        // (read from the orbit's period), and each pass missed by 105 to 313 m where the plans said 17 m or less.
        public double Tolerance = double.NaN;
        public const double FineBelowDv = 10.0, FineTolerance = 0.002;
        const double TailStallS = 3.0;
        double tailBest = double.MaxValue, tailSince = -1;

        enum State { Align, Wait, Burn }
        State state = State.Align;
        // FORK: cs70 (r4) phase 2 (review H2) -- the burn's start while turning to it or waiting for it, for a shared alarm (NaN while burning)
        double alarmAt = double.NaN;
        public override double BurnAlarmUT => alarmAt;
        double totalDv = -1, alignSince = -1, minRemaining = double.MaxValue, noThrustSince = -1;
        Vector3d burnDirection;
        bool warpRequested, directionFrozen, stagerWasOn;
        // FORK: R4-52 (r4) -- the body the node was planned around, and the dv given while burning (thrust / mass over game time)
        CelestialBody startBody;
        double burnedDv, lastBurnUT = -1;
        // FORK: R4-181 (r4) -- the dv given and the worst pointing error while the gimbal steered the craft onto the burn at a small
        // throttle, told apart (a retest's 40 m/s node read 46 m/s given and a 90.3 deg peak error, all of it from the steering)
        double steerDv, peakSteering;
        bool lastSteering;
        // FORK: R4-133 (r4) -- the thrust turning the craft away from the burn: the throttle cap after each time, how many times,
        // and whether the craft has been on the burn under thrust since the last time (and the throttle set last)
        double throttleCap = 1.0, lastThrottle;
        // FORK: R4-282 (r4) -- a long burn mostly along the orbit also ends on the planned orbit's energy (SetEnergyEnd)
        bool energyEnd, energyUp, energyReached;
        double targetEnergy = double.NaN, targetSma;
        int turnAways;
        bool heldUnderThrust;
        // FORK: R4-133 v2 (r4) -- a burn shorter than MinBurnS at full throttle is flown at a throttle that makes it last MinBurnS:
        // a 1.5 s, 50 m/s burn on a 2.1 t probe with a 60 kN Terrier gave 55 m/s and was too short for the turn-away check
        const double MinBurnS = 4.0;
        double shortCap = 1.0;
        /// <summary>
        /// FORK: R4-282 (r4) -- a long burn (the craft sweeping 20 deg or more of its path while it burns, and 30 s or more: beyond the
        /// 5 % of an orbit that flies well on the node's vector) whose planned
        /// change is mostly the orbit's energy (a raise, a transfer, a capture: the energy change at least 0.7 of speed x dv) also ends
        /// when the orbit reaches the planned orbit's energy, not only when the node's vector is used up. On a 577 s burn (41 t on one
        /// Poodle, 29 % of a low Kerbin orbit) the node's vector swung about 100 deg and was chased to 0.05 m/s: 1,048 m/s given for a
        /// 909 m/s node, apoapsis 111,425 km for 50,889; the planned energy was passed with 21 m/s still "to go" (apoapsis 28,204 km
        /// there, the last 21 m/s near escape speed took it the rest of the way).
        /// </summary>
        void SetEnergyEnd(Autopilot ap, Vessel v, ManeuverNode node, double burnTime)
        {
            energyEnd = energyReached = false;
            if (node == null || node.nextPatch == null || double.IsNaN(burnTime) || burnTime < 30) return;
            Orbit o = v.orbit, target = node.nextPatch;
            if (target.referenceBody != o.referenceBody) return;
            Vector3d r = o.getRelativePositionAtUT(node.UT), vel = o.getOrbitalVelocityAtUT(node.UT);
            double speed = vel.magnitude, swept = burnTime * speed / Math.Max(1.0, r.magnitude) * 180.0 / Math.PI;
            if (swept < 20) return;
            double e0 = Energy(o), e1 = Energy(target), dv = node.GetBurnVector(o).magnitude;
            if (double.IsNaN(e0) || double.IsNaN(e1) || dv < 1 || Math.Abs(e1 - e0) < 0.7 * speed * dv) return;
            energyEnd = true;
            energyUp = e1 > e0;
            targetEnergy = e1;
            targetSma = target.semiMajorAxis;
            ap.Log.Add("execute node: a long burn (about " + Math.Round(burnTime) + " s, " + Math.Round(swept) + " deg of the path): it also ends when the orbit reaches"
                + " the planned orbit's energy (semi-major axis " + Math.Round(targetSma / 1000.0, 1) + " km)");
        }

        /// <summary>FORK: R4-282 (r4) -- the orbit's energy per kilogram (-mu / 2a; above 0 on an escape).</summary>
        static double Energy(Orbit o) => o.semiMajorAxis == 0 ? double.NaN : -o.referenceBody.gravParameter / (2.0 * o.semiMajorAxis);

        /// <summary>FORK: R4-282 (r4) -- the energy still to give (J/kg) before the orbit reaches the planned one's; 0 or less: reached.</summary>
        double EnergyGap(Vessel v)
        {
            double e = Energy(v.orbit);
            if (double.IsNaN(e)) return double.PositiveInfinity;
            return energyUp ? targetEnergy - e : e - targetEnergy;
        }

        static double ShortBurnCap(double burnTime) => burnTime > 0 && burnTime < MinBurnS ? OrbitMath.Clamp(burnTime / MinBurnS, 0.05, 1.0) : 1.0;
        bool startedInAir;
        // FORK: R4-75 (r4) -- the burn across stages (Guidance.StagedBurn), kept while the game works its stage figures out again
        double stagedTotal = double.NaN, stagedHalf = double.NaN, stagedFirstDv, stagedShort;
        int stagedStages;
        // FORK: R4-160, R4-167 (r4) -- the alignment gate: the throttle opens once the craft is within StartDeg of the burn (5 deg; the
        // 20/45 deg of the burn after that), late rather than off the burn; a craft that does not turn back gets a steering throttle
        // for its gimbal; off longer than the wait limit (60 s, wait_limit_s), the burn fails with the reason
        const double StartDeg = 5.0;
        readonly AlignGate gate = new AlignGate { What = "the burn", Proportional = false };
        bool opened;
        double plannedStartUT = double.NaN, burnStateUT = double.NaN, openedUT = double.NaN, peakUnderThrust, offThrottle = -1, warpLead = -1;
        // FORK: R4-168 (r4) -- a node more than LateLimitS in the past is refused (late_limit_s)
        public double LateLimitS = 30;
        // FORK: R4-174 (r4) -- electric engines: what the burn needs against what the craft holds and makes, said before the burn
        string powerNote;

        ManeuverNode Node(Vessel v)
        {
            PatchedConicSolver solver = v.patchedConicSolver;
            return solver != null && solver.maneuverNodes.Count > 0 ? solver.maneuverNodes[0] : null;
        }

        // FORK: R4-228 (r4) -- the node this program started with (it flies that one only), and nodes stacked on it. A test bot's two
        // nodes stacked by mistake: one execute_node ended with 5 m/s of 5 left, the next gave about 10 m/s for 5 planned, and nothing on
        // record listed the nodes (how it came about is not known)
        ManeuverNode startNode;
        double startNodeUT;
        Vector3d startNodeDv;
        // FORK: R4-228 (r4) test fix (N1) -- the node gone from the game's list during its own burn: the rest burned along its last
        // direction (orphan), from the remaining dv and the dv given when it went; the last remaining dv and direction seen
        bool orphan;
        double orphanRem, orphanBurned, lastRemaining = double.NaN;
        Vector3d lastBurnDir;
        public const double StackedS = 10;

        /// <summary>The craft's nodes, for the flight log at the program's start.</summary>
        internal static string NodeListText(Vessel v, double now)
        {
            var nodes = v.patchedConicSolver?.maneuverNodes;
            if (nodes == null || nodes.Count == 0) return "no maneuver node";
            var parts = new System.Collections.Generic.List<string>();
            for (int i = 0; i < nodes.Count; i++)
            {
                Vector3d d = nodes[i].DeltaV;
                // FORK: R4-271 (r4) -- a small node's figures with the places that show it (a 0.14 m/s node read "0.1")
                parts.Add("node " + i + " in " + Math.Round(nodes[i].UT - now) + " s (UT " + Math.Round(nodes[i].UT, 1) + "), " + OrbitMath.DvRound(d.magnitude) + " m/s (prograde "
                          + OrbitMath.DvRound(d.z) + ", normal " + OrbitMath.DvRound(d.y) + ", radial " + OrbitMath.DvRound(d.x) + ")");
            }
            return (nodes.Count == 1 ? "the node: " : nodes.Count + " nodes: ") + string.Join("; ", parts.ToArray());
        }

        /// <summary>Another node within StackedS of the first, said before the burn; null when there is none.</summary>
        internal static string StackedText(Vessel v)
        {
            var nodes = v.patchedConicSolver?.maneuverNodes;
            if (nodes == null || nodes.Count < 2) return null;
            var near = new System.Collections.Generic.List<string>();
            int last = -1;
            for (int i = 1; i < nodes.Count; i++)
                if (Math.Abs(nodes[i].UT - nodes[0].UT) < StackedS)
                {
                    near.Add("node " + i + " (" + Math.Round(nodes[i].DeltaV.magnitude, 1) + " m/s, " + Math.Round(nodes[i].UT - nodes[0].UT, 1) + " s after it)");
                    last = i;
                }
            if (near.Count == 0) return null;
            return "another node lies within " + StackedS + " s of node 0 (" + Math.Round(nodes[0].DeltaV.magnitude, 1) + " m/s): " + string.Join(", ", near.ToArray())
                + ". execute_node burns node 0 only; the node after it was planned on the orbit node 0 leaves and is burned by the next execute_node. "
                + "Two nodes at one time are two burns, their sum: if one was added by mistake, remove it (ksp_node action=remove index=" + last + ") and check the other";
        }

        public override void Tick(Autopilot ap, Vessel v)
        {
            double ut = Planetarium.GetUniversalTime();
            ManeuverNode node = Node(v);
            // FORK: R4-228 (r4) -- only the node it started with: another node first now (added before it, or this one removed) stops
            // the program; the same node made again (a vessel reload: same time, same dv) is kept
            if (!orphan && startNode != null && !ReferenceEquals(node, startNode))
            {
                bool still = node != null && v.patchedConicSolver.maneuverNodes.Contains(startNode);
                if (!still && node != null && Math.Abs(node.UT - startNodeUT) < 0.5 && (node.DeltaV - startNodeDv).magnitude < 0.05) startNode = node;
                // FORK: R4-228 (r4) test fix (N1) -- the game drops a node from its list once the node's time has passed when another node
                // follows it: in the middle of the node's own burn. Up to d78fdd5 the program then flew the next node as well (a 5 m/s
                // node gave about 10: the next one's 5 added); with the node kept (913e560) it stopped at 4.3 of 5 m/s as "removed". Now
                // the rest is burned along the node's last direction and the next node is left in place. Removed before its time (by
                // hand), the program still stops
                else if (!still && state == State.Burn && ut >= startNodeUT - 0.5 && !double.IsNaN(lastRemaining))
                {
                    orphan = true;
                    orphanRem = lastRemaining;
                    orphanBurned = burnedDv;
                    burnDirection = lastBurnDir;
                    directionFrozen = true;
                    ap.Log.Add("execute node: the node left the game's node list during its own burn (the game drops a node once its time has passed when another node follows); the rest, "
                        + Math.Round(lastRemaining, 2) + " m/s, is burned along its last direction" + (node != null ? "; the next node (in " + Math.Round(node.UT - ut) + " s, "
                        + Math.Round(node.DeltaV.magnitude, 1) + " m/s) is left for the next execute_node" : ""));
                }
                else
                {
                    ap.SetThrottle(0);
                    Fail((still ? "another node now comes before the one this program flies" : "the node this program flies was removed")
                        + (node != null ? " (now first: in " + Math.Round(node.UT - ut) + " s, " + Math.Round(node.DeltaV.magnitude, 1) + " m/s)" : "") + ". "
                        + (burnedDv < 0.5 ? "Nothing was burned" : "About " + Math.Round(burnedDv, 1) + " m/s of " + Math.Round(totalDv, 1) + " were given")
                        + ": check the nodes (ksp_node list) and run execute_node again for the one to fly. " + Describe(v.orbit));
                    return;
                }
            }
            if (node == null && !orphan) { Fail("the maneuver node disappeared"); return; }
            if (!v.IsControllable) { Fail("lost control of the vessel"); return; }

            // FORK: R4-228 (r4) test fix (N1) -- an orphaned burn: what is left of it, along its last direction
            Vector3d burn = orphan ? burnDirection * Math.Max(0, orphanRem - (burnedDv - orphanBurned)) : node.GetBurnVector(v.orbit);
            double remaining = burn.magnitude;
            if (state == State.Burn && !orphan && remaining > 1e-3) { lastRemaining = remaining; lastBurnDir = burn.normalized; }
            if (totalDv < 0)
            {
                // FORK: R4-52 (r4) -- the planned dv is measured on the node's own patch; on the craft's current patch it was wrong
                // whenever the node lies beyond a change of patch (3,257 m/s reported for an 860 m/s node past a Mun encounter)
                totalDv = node.patch != null && node.nextPatch != null ? node.GetBurnVector(node.patch).magnitude : remaining;
                // FORK: R4-228 (r4) -- the nodes on record, a node stacked on this one said, and this node kept as the one flown
                startNode = node; startNodeUT = node.UT; startNodeDv = node.DeltaV;
                ap.Log.Add("execute node: " + NodeListText(v, ut));
                string stacked = StackedText(v);
                if (stacked != null) ap.Log.Add("execute node: warning: " + stacked);
                alignSince = ut;
                startBody = v.mainBody;
                startedInAir = v.mainBody.atmosphere && v.altitude < v.mainBody.atmosphereDepth;
                if (double.IsNaN(Tolerance)) Tolerance = totalDv < FineBelowDv ? FineTolerance : 0.02;   // FORK: R4-271 (r4)
                if (totalDv < Tolerance) { RemoveNode(node); Finish("node needed no burn"); return; }
                // FORK: R4-52 (r4) -- refused when the craft would leave this sphere of influence, hit the ground or enter the
                // atmosphere before the node: the warp to it would carry the craft there (a set_periapsis node one orbit
                // later, after the entry, warped a crewed craft into the air at 3,000 m/s)
                string path = PathProblem(v, node, ut);
                if (path != null) { Fail(path + " Nothing was burned: plan a node before that point."); return; }
                // FORK: R4-168 (r4) -- a node whose burn should have started long ago is not flown somewhere else on the orbit
                string late = LateProblem(v, node, ut, LateLimitS);
                if (late != null) { Fail(late); return; }
                gate.LimitS = WaitLimit;
                // FORK: R4-174 (r4) -- an electric engine left flamed out by an empty battery is lit again once there is charge.
                // Test fix (check e-3): under a moment of 5% throttle (it stays flamed out at throttle 0), before anything else, and the
                // auto-stager only after it (a flamed-out engine reads as a spent stage)
                relight = Power.ToRelight(v);
                if (relight.Count == 0) relight = null; else relightFrom = ut;
                stagerWasOn = ap.Stager.Enabled;
                if (AutoStage && relight == null) ap.Stager.Enabled = true;
            }
            if (relight != null)
            {
                Phase = "lighting " + Power.Names(relight) + " again (a moment at 5% throttle)";
                ap.SetThrottle(0.05);
                double since = ut - relightFrom;
                if (relightStep == 0 && since >= 0.2) { Power.Relight(relight); relightStep = 1; relightAt = ut; return; }
                if (relightStep == 1 && ut - relightAt >= 0.3)
                {
                    bool allLit = relight.TrueForAll(e => e == null || (e.EngineIgnited && !e.flameout));
                    Power.Stored(v, out double ecNow, out double _);
                    string names = Power.Names(relight);
                    ap.SetThrottle(0);
                    relight = null;
                    if (!allLit) { Fail("could not light " + names + " again: still flamed out after Shutdown and Activate at 5% throttle with " + Math.Round(ecNow) + " EC; try ksp_part_action Activate Engine with the throttle up. Nothing else was burned"); return; }
                    ap.Log.Add("lit again: " + names + " (flamed out for lack of electric charge; there is " + Math.Round(ecNow) + " EC now)");
                    if (AutoStage) ap.Stager.Enabled = true;
                }
                return;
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
                // FORK: R4-368 (r4) -- nor a stage that would throw away an engine that can still burn (the auto-stager refuses it too)
                string dropsLive = AutoStage && v.currentStage > 0 ? AutoStager.WouldDropLiveEngine(v) : null;
                if (AutoStage && nextLights && dropsLive == null && ut - noThrustSince > 1.0 && KSP.UI.Screens.StageManager.CanSeparate && v.currentStage > 0 && state != State.Burn)
                {
                    ap.Stager.Fire(ap, "ignite for maneuver");
                    noThrustSince = ut;
                }
                if (ut - noThrustSince > 8.0 && (v.currentStage <= 0 || !AutoStage || !nextLights || dropsLive != null))
                {
                    Fail("no engine is running (none lit, out of fuel, shut down or lost) and "
                        + (dropsLive != null ? "nothing was staged: " + dropsLive : nextLights && AutoStage ? "no stage is left" : "the next stage lights no engine, so nothing was staged")
                        + "; " + Math.Round(remaining, 1) + " m/s of the burn remain" + Power.UnlitEnginesText(v));   // FORK: R4-176, R4-174 (r4)
                    return;
                }
                if (state != State.Burn) { ap.SetAttitude(AttitudeMode.Maneuver); ap.SetThrottle(0); return; }
                burnTime = 0;
            }
            else noThrustSince = -1;
            if (!double.IsNaN(stagedTotal)) burnTime = stagedTotal;
            // FORK: R4-174 (r4) -- once, with the burn's length known: an electric engine's charge for the whole burn
            if (powerNote == null && burnTime > 0 && state != State.Burn)
            {
                powerNote = Power.BurnCheck(v, burnTime) ?? "";
                if (powerNote.Length > 0) ap.Log.Add("execute node: " + powerNote);
            }

            // FORK: R4-133 v2 (r4) -- a short burn on one stage stretched to MinBurnS (a lower throttle), its start moved to stay centred
            double cap0 = state != State.Burn && (double.IsNaN(stagedTotal) || stagedStages <= 1) ? ShortBurnCap(burnTime) : 1.0;
            if (state != State.Burn) shortCap = cap0;
            double startUT = orphan ? ut : node.UT - (!double.IsNaN(stagedHalf) ? stagedHalf : burnTime / 2.0) / cap0;   // FORK: R4-228 (r4) test fix (orphan: no node)
            alarmAt = state != State.Burn ? startUT : double.NaN;   // FORK: cs70 (r4) phase 2 (review H2)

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
                        plannedStartUT = startUT;   // FORK: R4-168 (r4)
                        burnStateUT = ut;
                        SetEnergyEnd(ap, v, node, burnTime);   // FORK: R4-282 (r4)
                        gate.Reset();
                        break;
                    }
                    // FORK: R4-160 (r4) -- the warp ends early enough for the craft to turn round before the burn (its attitude can drift
                    // in the warp: about 100 deg off after a 10,000 s warp); upstream: 12 s
                    if (warpLead < 0) warpLead = WarpLead(v);
                    if (UseWarp && !warpRequested && wait > warpLead + 18)
                    {
                        WarpWatch.WarpTo(startUT - warpLead);   // FORK: R4-170 (r4) -- through the warp watch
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
                    if (lastBurnUT >= 0)
                    {
                        double step = thrustNow / Math.Max(1e-6, v.totalMass) * Math.Max(0, ut - lastBurnUT);
                        burnedDv += step;
                        if (lastSteering) steerDv += step;   // FORK: R4-181 (r4)
                    }
                    lastBurnUT = ut;
                    // FORK: R4-257 (r4) -- the margin over the plan is at most half the node's dv (1 to 15 m/s): a 1.9 m/s node burned 17 m/s
                    if (burnedDv > totalDv * 1.25 + Math.Min(15.0, Math.Max(1.0, totalDv * 0.5)))
                    {
                        ap.SetThrottle(0);
                        Fail("stopped after about " + Math.Round(burnedDv) + " m/s for a node of " + Math.Round(totalDv, 1) + " m/s (" + Math.Round(remaining, 1)
                            + " m/s still shown): the node kept moving. Check the orbit and plan again. " + Describe(v.orbit));
                        return;
                    }
                    // FORK: R4-160, R4-167 (r4) -- the alignment gate: within 5 deg before the throttle first opens, then the burn's 20 deg
                    // (45 for the last 20 m/s); upstream opened at the planned start whatever the angle, and a burn under 20 m/s counted as
                    // aligned within 45 deg from its start (a test bot's 19.1 m/s de-orbit swept 125 deg in its 4 s burn)
                    gate.FullDeg = !opened ? StartDeg : remaining > 20 ? 20 : 45;
                    // FORK: R4-257 (r4) -- the steering throttle is a tool for big burns: at most a quarter of the node's dv (1 m/s at least),
                    // and none beyond 90 deg for a node under 20 m/s, where the push moves the node more than it turns the craft
                    double steerBudget = Math.Max(1.0, totalDv * 0.25);
                    gate.SteerAllowed = steerDv < steerBudget;
                    gate.SteerMaxDeg = totalDv < 20 ? 90 : 180;
                    gate.SteerOffReason = !gate.SteerAllowed ? "the steering has used its share of this burn (" + Math.Round(steerDv, 1) + " of " + Math.Round(steerBudget, 1) + " m/s)"
                        : "more than 90° off a burn under 20 m/s, where the push would go the wrong way; point the craft first (ksp_attitude mode=maneuver, RCS on)";
                    double share = gate.Share(v, ap.AngleError, ut);
                    bool aligned = share >= 1.0;
                    if (aligned && !opened) { opened = true; openedUT = ut; }
                    WaitingFor = gate.Waiting(ut);
                    if (gate.IsOff) Phase = (gate.Steering ? "steering onto the burn, " : opened ? "burn held while the craft turns back, " : "turning onto the burn before it starts, ")
                                            + Round(ap.AngleError) + "° off, " + Math.Round(remaining, 1) + " m/s to go";
                    if (gate.TimedOut(ut))
                    {
                        ap.SetThrottle(0);
                        Fail("could not hold the burn: " + gate.TimedOutText(ut) + ". " + (burnedDv < 0.5 ? "Nothing was burned" : "About " + Math.Round(burnedDv) + " m/s of " + Math.Round(totalDv, 1) + " were given")
                            + "; the node is left for another try (wait_limit_s sets the limit). " + Describe(v.orbit));
                        return;
                    }
                    // FORK: R4-133 (r4) -- the craft was on the burn under thrust and is off it now: the thrust turns it (its centre of
                    // mass off the thrust line: an off-centre part, a tank draining on one side) faster than it can turn back. Said once
                    // with the numbers, and the throttle held lower for the rest of the burn (40% of the throttle it had, each time it happens).
                    // A 2.1 t probe with an RA-2 relay on one side tumbled in a 5 s, 127.6 m/s burn: 137 m/s given, the orbit off.
                    // FORK: R4-168 (r4) -- only after half a second off: one physics frame 20 deg off (a staging jolt) cut the throttle to
                    // 40% for the rest of the burn. The throttle it had as it went off is the one counted.
                    if (aligned) { if (lastThrottle > 0.3) heldUnderThrust = true; offThrottle = -1; }
                    else
                    {
                        if (offThrottle < 0) offThrottle = lastThrottle;
                        if (heldUnderThrust && offThrottle > 0.3 && !directionFrozen && gate.OffFor(ut) >= 0.5)
                        {
                            heldUnderThrust = false;
                            turnAways++;
                            throttleCap = Math.Max(0.05, Math.Min(throttleCap, offThrottle) * 0.4);
                            ap.Log.Add("the thrust turns the craft off the burn (" + (double.IsNaN(ap.AngleError) ? "?" : Math.Round(ap.AngleError).ToString()) + "° off at "
                                + Math.Round(offThrottle * 100) + "% throttle, " + Math.Round(accel, 1) + " m/s² at full): its centre of mass is off the thrust line (an off-centre part, a tank draining on one side) or it turns too weakly. "
                                + "The throttle is held at most " + Math.Round(throttleCap * 100) + "% for the rest of this burn. Next build: balance the craft (parts in opposite pairs, heavy ones on the axis), or set a thrust limiter (ksp_part_action) on a light craft with a strong engine");
                        }
                    }
                    // Ease off towards the end; the floor keeps a trickle of thrust that is fine enough to stop within centimetres per second.
                    // FORK: R4-271 (r4) -- the trickle gives at most half the tolerance in one physics frame (0.25 m/s² as before for a
                    // tolerance of 0.02 and over; 0.05 m/s² for a fine burn's 0.002), so a fine burn can stop inside its tolerance
                    double fineAccel = Math.Min(0.25, Tolerance / (2.0 * Math.Max(0.005, TimeWarp.fixedDeltaTime)));
                    double floor = OrbitMath.Clamp(fineAccel / Math.Max(0.1, accel), 0.002, 0.02);
                    // FORK: R4-282 (r4) -- a long burn eases off toward the planned orbit's energy too (the dv it still needs along the path)
                    double toGo = remaining;
                    if (energyEnd)
                    {
                        double gap = EnergyGap(v);
                        if (gap <= 0) energyReached = true;
                        toGo = Math.Min(remaining, Math.Max(0, gap) / Math.Max(1.0, v.obt_speed));
                    }
                    double throttle = OrbitMath.Clamp(toGo / Math.Max(0.05, accel * 0.9), floor, throttleCap) * share;
                    throttle = Math.Max(throttle, gate.SteerFloor(remaining, accel));   // FORK: R4-167 (r4) test fix (check c-1) -- steering as its own throttle
                    ap.SetThrottle(throttle);
                    lastThrottle = throttle;
                    // FORK: R4-168 (r4) -- the worst pointing error while the engine pushed, for the result
                    // FORK: R4-181 (r4) -- the steering's own error apart
                    lastSteering = gate.Steering && throttle > 0.02;
                    if (throttle > 0.02 && !double.IsNaN(ap.AngleError))
                    {
                        if (gate.Steering) peakSteering = Math.Max(peakSteering, ap.AngleError);
                        else peakUnderThrust = Math.Max(peakUnderThrust, ap.AngleError);
                    }

                    minRemaining = Math.Min(minRemaining, remaining);
                    bool passed = Vector3d.Dot(burn, burnDirection) < 0 || remaining > minRemaining + Math.Max(0.5, totalDv * 0.02);
                    // FORK: R4-271 (r4) -- the fine tail ends when it stops giving: on the burn at the trickle throttle and the remaining
                    // dv not falling for TailStallS (an engine that gives nothing that low would otherwise burn on to the time limit)
                    bool trickle = aligned && throttle > 0 && throttle <= floor * 1.001;
                    if (!trickle || remaining < tailBest - 1e-4) { tailBest = remaining; tailSince = ut; }
                    bool stalled = trickle && ut - tailSince > TailStallS;
                    if (remaining <= Tolerance || (directionFrozen && passed) || stalled || energyReached)
                    {
                        if (stalled) ap.Log.Add("execute node: the remaining " + Math.Round(remaining, 3) + " m/s stopped falling at " + Math.Round(throttle * 100, 2)
                            + "% throttle for " + TailStallS + " s: the burn ends there (a thrust limiter on a strong engine, ksp_part_action, gives a finer trickle)");
                        ap.SetThrottle(0);
                        Orbit o = v.orbit;
                        if (!orphan) RemoveNode(node);   // FORK: R4-228 (r4) test fix (N1) -- an orphan's node is gone; the next one stays
                        // FORK: R4-228 (r4) -- a burn far off its plan said as a warning, not as a plain "burn complete": more than 1.5 times the
                        // plan given, or a good part of it left when the burn vector swung past
                        string off = "";
                        if (burnedDv > totalDv * 1.5 && burnedDv - totalDv >= 1.0)
                            off += "; WARNING: about " + Math.Round(burnedDv, 1) + " m/s given is more than 1.5 times the " + Math.Round(totalDv, 1) + " m/s planned (a node stacked on this one, a node that moved"
                                + (steerDv >= 0.5 ? ", or the steering's " + Math.Round(steerDv, 1) + " m/s" : "") + "): check the orbit below against the plan";
                        if (remaining > Tolerance && remaining >= Math.Max(1.0, totalDv * 0.2))
                            off += "; WARNING: " + Math.Round(remaining, 1) + " m/s of the " + Math.Round(totalDv, 1) + " planned were left when the burn vector swung past it (the node moved under the burn): check the orbit and plan the rest";
                        // FORK: R4-282 (r4) -- ended on the planned orbit's energy: said, with the node's vector left
                        if (energyReached && remaining > Tolerance)
                            off += "; a long burn (" + Math.Round(ut - burnStateUT) + " s): it ended when the orbit reached the planned orbit's energy (semi-major axis "
                                + Math.Round(v.orbit.semiMajorAxis / 1000.0, 1) + " km, planned " + Math.Round(targetSma / 1000.0, 1) + " km), with " + Math.Round(remaining, 1)
                                + " m/s of the node's vector left: over a long burn the craft moves along its orbit and the node's vector turns, so the orbit's"
                                + " direction differs from the plan (a transfer: check the encounter and correct it); split such burns for a closer orbit";
                        if (off.Length > 0) ap.Log.Add("execute node" + off);
                        // FORK: R4-52 (r4) -- the planned dv and the dv given (thrust / mass over the burn)
                        // FORK: R4-271 (r4) -- a small burn's figures with the places that show it (was "0.3 planned, about 0 given, 0.02 residual")
                        Finish("burn complete (" + OrbitMath.DvRound(totalDv) + " m/s planned, about " + OrbitMath.DvRound(burnedDv) + " m/s given"
                            + (steerDv >= 0.5 ? ", " + Math.Round(steerDv, 0) + " of them while the gimbal steered the craft onto the burn" : "")   // FORK: R4-181 (r4)
                            + ", " + Math.Round(remaining, 3) + " m/s residual)"
                            + (turnAways > 0 ? "; the thrust turned the craft off the burn " + turnAways + (turnAways == 1 ? " time" : " times") + ", the throttle was held at most " + Math.Round(throttleCap * 100) + "%" : "")   // FORK: R4-133 (r4)
                            + (shortCap < 1.0 && turnAways == 0 ? "; a short burn on a strong engine, flown at most " + Math.Round(shortCap * 100) + "% throttle to last about " + MinBurnS + " s" : "")   // FORK: R4-133 v2 (r4)
                            + BurnQuality(ut)   // FORK: R4-168 (r4)
                            + off   // FORK: R4-228 (r4)
                            + ". " + Describe(o));
                        return;
                    }
                    if (burning == 0)
                    {
                        if (noThrustSince < 0) noThrustSince = ut;
                        if (ut - noThrustSince > 6.0)
                        {
                            ap.SetThrottle(0);
                            // FORK: R4-174 (r4) -- an electric engine stopped by an empty battery says so (upstream: "ran out of propellant")
                            string power = Power.OutOfChargeText(v);
                            Fail((power ?? "ran out of propellant") + " with " + Math.Round(remaining, 1) + " m/s of the burn remaining"
                                + (power != null ? " (about " + Math.Round(burnedDv) + " m/s given). Recharge (extend the panels, wait in the sunlight), then plan the rest and burn again: execute_node lights the engine again" : "")
                                + ". " + Describe(v.orbit) + AirWarning(v.orbit));
                        }
                    }
                    break;
                }
            }
        }

        static string Round(double v) => double.IsNaN(v) ? "?" : Math.Round(v, 1).ToString();

        // FORK: R4-168 (r4) -- how the burn went against the plan: how late the throttle opened, the worst pointing error under thrust,
        // and how long the gate held it back; upstream's "burn complete, 0.02 m/s residual" read as success for a burn flown elsewhere
        string BurnQuality(double ut)
        {
            string s = "; peak pointing error under thrust " + Math.Round(peakUnderThrust, 1) + "°"
                // FORK: R4-181 (r4) -- the steering at a small throttle is not the burn: its error apart
                + (peakSteering > 0 ? " after the steering (up to " + Math.Round(peakSteering, 1) + "° while the gimbal steered the craft onto the burn at a small throttle)" : "");
            double late = !double.IsNaN(openedUT) && !double.IsNaN(plannedStartUT) ? openedUT - plannedStartUT : double.NaN;
            double turning = !double.IsNaN(openedUT) && !double.IsNaN(burnStateUT) ? openedUT - burnStateUT : 0;
            if (!double.IsNaN(late) && late > 1.0) s += "; the throttle opened " + Math.Round(late, 1) + " s after the planned start" + (turning > 1.0 ? " (" + Math.Round(turning, 1) + " s turning onto the burn)" : " (the node was too near for a centred burn)");
            if (gate.LongestOffS > 2.0 && opened && gate.PeakOffError > 0) s += "; held back up to " + Math.Round(gate.LongestOffS, 1) + " s while the craft turned (up to " + Math.Round(gate.PeakOffError) + "° off)";
            if (!string.IsNullOrEmpty(powerNote)) s += "; " + powerNote;
            return s;
        }

        /// <summary>
        /// FORK: R4-168 (r4) -- a node more than limit seconds in the past: refused (null: in time). Counted from the node itself, not
        /// from its burn's start, so a long burn put at "now" still flies (its late start is in the result).
        /// </summary>
        internal static string LateProblem(Vessel v, ManeuverNode node, double now, double limit)
        {
            double late = now - node.UT;
            if (late <= limit) return null;
            double dv = node.GetBurnVector(v.orbit).magnitude;
            return "The node was " + Math.Round(late) + " s ago (" + Math.Round(dv, 1) + " m/s): flown now, the burn would happen at another point on the orbit and miss what was planned."
                + " Nothing was burned; plan the manoeuvre again (late_limit_s, now " + Math.Round(limit) + " s, allows an older node).";
        }

        /// <summary>
        /// FORK: R4-160 (r4) -- the seconds before the burn's start at which the warp ends: 12, plus the time to turn the craft through
        /// 90 deg with the torque it has without thrust (its attitude drifts in the warp), at most 45.
        /// </summary>
        static double WarpLead(Vessel v)
        {
            try
            {
                Vector3 torque = Autopilot.AvailableTorque(v);
                Vector3 moi = v.MOI;
                double a = Math.Min(torque.x / Math.Max(moi.x, 1e-3f), torque.z / Math.Max(moi.z, 1e-3f));   // rad/s², pitch and yaw
                if (!(a > 1e-4)) return 45;
                const double wmax = 0.30, theta = Math.PI / 2;
                double turn = Math.Sqrt(theta * a) < wmax ? 2.0 * Math.Sqrt(theta / a) : theta / wmax + wmax / a;
                return OrbitMath.Clamp(12 + 1.5 * turn, 12, 45);
            }
            catch { return 12; }
        }

        static string AirWarning(Orbit o)
        {
            CelestialBody b = o.referenceBody;
            if (o.PeA < 0) return " The orbit meets the ground.";
            if (b.atmosphere && o.PeA < b.atmosphereDepth) return " The periapsis is inside " + Places.Name(b) + "'s atmosphere (" + Math.Round(b.atmosphereDepth / 1000.0) + " km).";
            return "";
        }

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
            // FORK: R4-228 (r4) test fix (N1) -- an orphaned burn: its own rest, not the next node's
            if (orphan) return new JObj().Add("remaining_dv", OrbitMath.DvRound(Math.Max(0, orphanRem - (burnedDv - orphanBurned)))).Add("total_dv", OrbitMath.DvRound(totalDv)).Add("note", "the node left the game's list during its burn; its rest is burned along its last direction");
            if (node == null) return null;
            var d = new JObj()
                .Add("remaining_dv", OrbitMath.DvRound(node.GetBurnVector(v.orbit).magnitude))   // FORK: R4-271 (r4)
                .Add("total_dv", OrbitMath.DvRound(totalDv))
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
