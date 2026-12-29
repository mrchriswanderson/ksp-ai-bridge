using System;
using System.Collections.Generic;
using AIBridge.Pilot;
using KSP.UI.Screens;
using UnityEngine;

namespace AIBridge.Api
{
    /// <summary>Flight telemetry and direct controls for the vessel being flown.</summary>
    public static class FlightApi
    {
        static BridgeHost host;

        public static void Register(BridgeHost h)
        {
            host = h;
            Rpc.Sync("trace", "Flight recorder: recent samples of attitude and control outputs while the autopilot was engaged. params: {last, every, clear}", a =>
            {
                Autopilot ap = Autopilot.I;
                int last = Math.Max(1, Math.Min(6000, a.Int("last", 150))), every = Math.Max(1, a.Int("every", 1));
                var rows = new List<object>();
                for (int n = Math.Max(0, ap.Trace.Count - last); n < ap.Trace.Count; n += every) rows.Add(ap.Trace[n]);
                if (a.Bool("clear", false)) ap.Trace.Clear();
                return new JObj().Add("columns", Autopilot.TraceColumns).Add("rows", rows);
            }).AlwaysAllowed = true;
            Rpc.Sync("vessel", "Telemetry for the active vessel. params: {full}", a => VesselSummary(Active(), a.Bool("full", false))).AlwaysAllowed = true;
            // FORK: R4-148 (r4) -- Async: a staging is answered once it has taken effect (StageReport); upstream: Rpc.Sync
            Rpc.Async("control", "Direct controls. params: {throttle, stage, sas, sas_mode, rcs, gear, lights, brakes, abort, action_group, pitch, yaw, roll, x, y, z (RCS translation on the control part's axes: z -1 forward toward its nose, +1 back), wheel_steer, wheel_throttle, seconds, for_s (with throttle: shut it after so many seconds of game time)}", Control);
            Rpc.Sync("attitude", "Point the vessel and hold. params: {mode, pitch, heading, roll, aoa, max_turn_rate}", Attitude);  // FORK: cs32 -- aoa
            Rpc.Sync("autostage", "Automatic staging when engines burn out. params: {on, stop_at_stage}", AutoStage);
            Rpc.Sync("events", "Flight events since an id (staging, explosions, SOI changes...). params: {since}", Events).AlwaysAllowed = true;
            Rpc.Sync("pilot_status", "What the autopilot is doing right now.", a => Autopilot.I.Status()).AlwaysAllowed = true;
            Rpc.Sync("release", "Release every autopilot hold and hand the controls back. params: {cut_throttle}", Release);
            Rpc.Async("revert", "Undo the current flight. params: {to: launch|editor}", Revert);
            Rpc.Async("quicksave", "Save the flight under a name so it can be restored. params: {name}", QuickSave);
            Rpc.Async("quickload", "Restore a flight saved with quicksave. params: {name}", QuickLoad);
            Rpc.Async("recover", "Recover the landed or splashed-down vessel on the home planet and return to the Space Center.", Recover);
        }

        public static Vessel Active()
        {
            if (HighLogic.LoadedScene != GameScenes.FLIGHT) throw new ApiException("Not in flight (current scene: " + GameApi.SceneName(HighLogic.LoadedScene) + "). Launch a craft or switch to a vessel first.");
            if (!FlightGlobals.ready || FlightGlobals.ActiveVessel == null) throw new ApiException("The flight scene is still loading; try again in a moment.");
            return FlightGlobals.ActiveVessel;
        }

        /// <summary>After a flight scene loads, wait for physics to start and the stock delta-v figures to be computed.</summary>
        public static System.Collections.IEnumerator Settle(float seconds = 4f)
        {
            float deadline = Time.realtimeSinceStartup + seconds;
            yield return new WaitSec(0.8f);
            while (Time.realtimeSinceStartup < deadline)
            {
                Vessel v = FlightGlobals.ActiveVessel;
                if (v == null) yield break;
                VesselDeltaV dv = v.VesselDeltaV;
                if (!v.packed && (dv == null || (dv.IsReady && !dv.SimulationRunning && dv.TotalDeltaVVac > 0))) yield break;
                yield return null;
            }
        }

        static double R(double v, int digits = 1) => double.IsNaN(v) || double.IsInfinity(v) ? double.NaN : Math.Round(v, digits);

        // ---------------------------------------------------------------- telemetry

        // FORK: R4-23 (r4)
        public const string NoControlSourceNote = "No control source: no kerbal in a command pod and no probe core aboard, so the craft cannot be steered (not a matter of signal).";

        /// <summary>FORK: R4-116 (r4) -- the aerials not out (retracted, moving or broken), said beside "no signal": a folded aerial adds
        /// nothing to the craft's reach, and the no-signal note did not name it. Null when every aerial is out (or there is none).</summary>
        public static string AerialsNotOut(Vessel v)
        {
            if (v == null) return null;
            var names = new List<string>();
            foreach (Part p in v.parts)
                foreach (PartModule m in p.Modules)
                    if (m is ModuleDeployableAntenna a && a.deployState != ModuleDeployablePart.DeployState.EXTENDED)
                        names.Add(p.partInfo.title + " [" + p.flightID + "] " + a.deployState.ToString().ToLowerInvariant());
            if (names.Count == 0) return null;
            return "aerials not out, adding nothing to the reach: " + string.Join(", ", names.ToArray()) + " (extend with ksp_part_action, its Extend button; a broken one is lost)";
        }

        /// <summary>A part that can command the craft: a probe core (minimumCrew 0), or a command pod with enough kerbals in it.</summary>
        public static bool HasControlSource(Vessel v)
        {
            if (v == null) return false;
            foreach (Part p in v.parts)
                foreach (PartModule m in p.Modules)
                    if (m is ModuleCommand cmd && (cmd.minimumCrew <= 0 || p.protoModuleCrew.Count >= cmd.minimumCrew)) return true;
            return false;
        }

        public static JObj VesselSummary(Vessel v, bool full = false)
        {
            if (v == null) throw new ApiException("No active vessel.");
            CelestialBody body = v.mainBody;
            var o = new JObj();
            o.Add("name", v.GetDisplayName());
            o.Add("type", v.vesselType.ToString().ToLowerInvariant());
            o.Add("situation", v.situation.ToString());
            o.Add("body", Places.Name(body));
            o.Add("ut", R(Planetarium.GetUniversalTime(), 1));
            o.Add("met_s", R(v.missionTime, 1));
            // FORK: R4-200 (r4) -- watching a craft another player flies (LunaMultiplayer's spectating): not this game's to control (its
            // control commands are refused); the craft's own control was reported, "full", and read as flyable
            bool watching = Multiplayer.WatchingOther;
            o.Add("controllable", v.IsControllable && !watching);
            // FORK: cs22 -- how much control, and the signal where the save needs one, in every reply; upstream: the signal with full only
            Vessel.ControlLevel level = v.CurrentControlLevel;
            o.Add("control_level", watching ? "none" : level == Vessel.ControlLevel.FULL ? "full" : level == Vessel.ControlLevel.NONE ? "none" : "partial");
            if (watching) o.Add("watching", "another player flies this craft (spectating): only its pilot flies it; switch to a craft of your own to fly");
            bool radio = v.connection != null && CommNet.CommNetScenario.CommNetEnabled;
            if (radio)
            {
                var comms = new JObj().Add("connected", v.connection.IsConnected);
                if (v.connection.IsConnected) comms.Add("signal", R(v.connection.SignalStrength, 2));
                // FORK: R4-23 (r4) -- no control source aboard is said as such, not blamed on the signal (an empty Mk1 pod on the pad, r3 test-10)
                else if (!HasControlSource(v)) comms.Add("note", NoControlSourceNote);
                else comms.Add("note", v.GetCrewCount() > 0 ? "No signal: the crew can fly it, but science cannot be sent home (ksp_comms)."
                    : level == Vessel.ControlLevel.FULL ? "No signal: science cannot be sent home until it is back in reach (ksp_comms)."
                    : "No signal: the probe has " + (level == Vessel.ControlLevel.NONE ? "no" : "only partial") + " control until it is back in reach or a relay is in sight (ksp_comms).");
                if (!v.connection.IsConnected && HasControlSource(v)) { string folded = AerialsNotOut(v); if (folded != null) comms.Add("aerials", folded); }   // FORK: R4-116 (r4)
                o.Add("comms", comms);
            }
            if (v.packed) o.Add("on_rails", true);
            int crew = v.GetCrewCount();
            if (crew > 0 || full) o.Add("crew", crew);

            o.Add("altitude_m", R(v.altitude, 0));
            if (v.radarAltitude < 100000 && !v.Splashed) o.Add("height_above_ground_m", R(v.radarAltitude, 1));
            o.Add("lat", R(v.latitude, 4));
            o.Add("lon", R(v.longitude, 4));
            o.Add("speed", new JObj()
                .Add("surface", R(v.srfSpeed, 1))
                .Add("orbital", R(v.obt_speed, 1))
                .Add("vertical", R(v.verticalSpeed, 1))
                .Add("horizontal", R(v.horizontalSrfSpeed, 1)));
            Guidance.Attitude(v, out double pitch, out double heading, out double roll);
            var att = new JObj().Add("pitch", R(pitch, 1)).Add("heading", R(heading, 1)).Add("roll", R(roll, 1));
            // FORK: R4-281 (r4) -- the engines that burn next (ignited, else the next stage's) pushing more than 10 deg off the control
            // point's nose: said here (pitch and heading are the nose's; programs refuse a burn over 30 deg)
            if (v.ReferenceTransform != null)
            {
                Vector3d axis = Guidance.ThrustAxis(v, out string source);
                double off = Vector3d.Angle(axis, (Vector3d)v.ReferenceTransform.up);
                if ((source == "ignited engines" || source == "next stage's engines") && off > 10) att.Add("engines_vs_nose_deg", R(off, 1));
            }
            o.Add("attitude", att);

            if (!v.LandedOrSplashed) o.Add("orbit", OrbitInfo(v.orbit, true));
            if (body.atmosphere && v.altitude < body.atmosphereDepth)
                o.Add("atmosphere", new JObj().Add("dynamic_pressure_kpa", R(v.dynamicPressurekPa, 2)).Add("mach", R(v.mach, 2)).Add("top_m", body.atmosphereDepth));
            // FORK: R4-129 (r4) -- in the air (not on the ground), or anywhere once a part is at half its limit: which part the heat is
            double hot = StructureApi.Hottest(v, out Part _);
            if ((body.atmosphere && v.altitude < body.atmosphereDepth && !v.LandedOrSplashed) || hot >= 0.5)
            {
                o.Add("heat_pct", R(hot * 100.0, 1));
                JObj hottest = StructureApi.HottestPart(v);
                if (hottest != null) o.Add("hottest_part", hottest);
            }
            o.Add("g_force", R(v.geeForce, 2));

            Guidance.EngineStats(v, out double maxThrust, out double thrust, out double isp, out int burning, out int flamedOut, out int dryLit);
            double g = Guidance.LocalGravity(v);
            var prop = new JObj();
            prop.Add("mass_t", R(v.totalMass, 3));
            // FORK: cs18 -- sec. 5.1, batch 3: the throttle as set, as the wait's snapshot; upstream: the control state
            prop.Add("throttle", FlightFixes.ThrottleSet(v));
            prop.Add("thrust_kn", R(thrust, 1));
            prop.Add("max_thrust_kn", R(maxThrust, 1));
            prop.Add("twr", R(maxThrust / Math.Max(1e-9, v.totalMass * g), 2));
            if (isp > 0) prop.Add("isp", R(isp, 0));
            prop.Add("engines_burning", burning);
            if (flamedOut > 0) prop.Add("engines_flamed_out", flamedOut);
            // FORK: R4-163 (r4) -- lit with no propellant to reach (after a contract's Run Test): not counted above
            if (dryLit > 0) prop.Add("engines_lit_without_fuel", dryLit + " (not counted in the thrust: they would flame out at the first throttle; 'Shutdown Engine' puts them out)");
            prop.Add("current_stage", v.currentStage);
            VesselDeltaV dv = v.VesselDeltaV;
            if (dv != null && dv.IsReady)
            {
                // FORK: cs14 -- F12: the totals as last whole, never mid-simulation; upstream read TotalDeltaVActual and TotalDeltaVVac
                FlightFixes.DeltaV(v, out double dvActual, out double dvVac);
                prop.Add("dv_total", R(dvActual, 0));
                prop.Add("dv_total_vac", R(dvVac, 0));
                if (FlightFixes.DvSimulating(v)) prop.Add("dv_note", "the game is working the delta-v out again: the totals are its last whole ones, the stages below may be partial");
                // FORK: R4-102 (r4) -- engines spent but still on: the game's own simulation goes wrong. An ascent that kept two dry Hammers
                // on beside its burning core read 6,628 m/s just after their flameout (4,640 at lift-off), 4,614 to 4,806 through the coast,
                // and 1,271 the moment they were staged away (a test, 2026-12-09; ksp_ascent drops dry boosters itself since R4-85)
                else if (flamedOut > 0)
                    prop.Add("dv_note", flamedOut + " engine" + (flamedOut == 1 ? " has" : "s have") + " flamed out but " + (flamedOut == 1 ? "is" : "are") + " still on: the game's delta-v can be far off"
                        + " until they are staged away (two dry boosters kept on read 6,628 m/s against 4,640 at lift-off, then 1,271 once dropped). Stage them away, then read again.");
                var stages = new List<object>();
                var infos = new List<DeltaVStageInfo>(dv.OperatingStageInfo);
                infos.Sort((x, y) => y.stage.CompareTo(x.stage));
                foreach (DeltaVStageInfo s in infos)
                    if (s.deltaVActual > 0.5f || s.deltaVinVac > 0.5f)
                        // FORK: cs14 -- F12: above the air the vacuum figure; upstream: s.deltaVActual, 0 on rails with the throttle held
                        stages.Add(new JObj().Add("stage", s.stage).Add("dv", R(FlightFixes.StageDv(v, s), 0)).Add("dv_vac", R(s.deltaVinVac, 0)).Add("twr", R(s.TWRActual, 2)).Add("burn_s", R(s.stageBurnTime, 0)));
                if (stages.Count > 0) prop.Add("stages", stages);
            }
            o.Add("propulsion", prop);

            o.Add("resources", Resources(v));

            var c = new JObj();
            c.Add("sas", v.ActionGroups[KSPActionGroup.SAS]);
            if (v.ActionGroups[KSPActionGroup.SAS] && v.Autopilot != null) c.Add("sas_mode", v.Autopilot.Mode.ToString());
            c.Add("rcs", v.ActionGroups[KSPActionGroup.RCS]);
            c.Add("gear", Gear.IsDown(v) && v.ActionGroups[KSPActionGroup.Gear]);
            c.Add("brakes", v.ActionGroups[KSPActionGroup.Brakes]);
            c.Add("lights", v.ActionGroups[KSPActionGroup.Light]);
            // FORK: R4-215 (r4) -- with full=true, what each action group does (an abort checked on the pad: ksp_build's 'actions')
            if (full) { JObj groups = ActionGroups.Report(v.parts, null); if (groups != null) c.Add("action_groups", groups); }
            o.Add("controls", c);

            if (v.targetObject != null) o.Add("target", TargetInfo(v));
            PatchedConicSolver solver = v.patchedConicSolver;
            if (solver != null && solver.maneuverNodes.Count > 0)
            {
                ManeuverNode node = solver.maneuverNodes[0];
                double remaining = node.GetBurnVector(v.orbit).magnitude;
                var n = new JObj().Add("count", solver.maneuverNodes.Count).Add("next_dv", R(remaining, 1)).Add("next_in_s", R(node.UT - Planetarium.GetUniversalTime(), 1));
                double burn = Guidance.BurnTime(v, remaining);
                if (!double.IsNaN(burn)) n.Add("next_burn_s", R(burn, 1));
                o.Add("maneuver_nodes", n);
            }

            if (TimeWarp.CurrentRate > 1.01f) o.Add("time_warp", new JObj().Add("rate", TimeWarp.CurrentRate).Add("mode", TimeWarp.WarpMode == TimeWarp.Modes.HIGH ? "on_rails" : "physics"));
            if (FlightDriver.Pause) o.Add("paused", true);
            JObj ap = Autopilot.I.Status();
            if (Autopilot.I.IsEngaged || ap["last_program"] != null) o.Add("autopilot", ap);
            o.Add("last_event_id", Autopilot.I.Log.LastId);

            if (full)
            {
                var names = new List<object>();
                foreach (ProtoCrewMember k in v.GetVesselCrew()) names.Add(k.name + " (" + k.trait + ")");
                if (names.Count > 0) o.Add("crew_names", names);
                o.Add("biome", ScienceUtil.GetExperimentBiome(body, v.latitude, v.longitude));
                // FORK: cs22 -- given above already when the save needs a signal
                if (v.connection != null && !radio) o.Add("comms", new JObj().Add("connected", v.connection.IsConnected).Add("signal", R(v.connection.SignalStrength, 2)));
                o.Add("part_count", v.parts.Count);
                o.Add("terrain_altitude_m", R(v.terrainAltitude, 0));
                o.Add("local_gravity", R(g, 3));
                o.Add("in_sunlight", InSunlight(v));   // FORK: R4-124 (r4) -- computed, not KSP's directSunlight
                if (body.atmosphere && v.altitude < body.atmosphereDepth) o.Add("static_pressure_kpa", R(v.staticPressurekPa, 3));
                Vector3 torque = Autopilot.AvailableTorque(v);
                o.Add("turn_authority", new JObj().Add("pitch_torque_knm", R(torque.x, 1)).Add("yaw_torque_knm", R(torque.z, 1)).Add("roll_torque_knm", R(torque.y, 1)));
            }
            return o;
        }

        /// <summary>
        /// FORK: R4-124 (r4) -- KSP's Vessel.directSunlight is set by the flight integrator, which does not run while the
        /// craft is on rails (time warp): it read true through a whole Minmus night on a landed lander whose four panels
        /// read Sun Exposure 0. Computed here instead: the straight line from the craft to the Sun passes through no
        /// body. The craft's own body counts as a sphere through the craft at most (a craft below the body's sea-level
        /// radius, in a deep crater, still sees its own horizon).
        /// </summary>
        public static bool InSunlight(Vessel v)
        {
            CelestialBody sun = Planetarium.fetch != null ? Planetarium.fetch.Sun : null;
            if (sun == null || v == null) return v != null && v.directSunlight;
            Vector3d p = v.GetWorldPos3D();
            Vector3d d = sun.position - p;
            double len = d.magnitude;
            if (len <= 0) return true;
            d /= len;
            foreach (CelestialBody b in FlightGlobals.Bodies)
            {
                if (b == null || b == sun) continue;
                Vector3d c = b.position - p;
                double t = Vector3d.Dot(c, d);
                if (t <= 0 || t >= len) continue;   // the body is behind the craft or beyond the Sun
                double r = b.Radius;
                if (b == v.mainBody) r = Math.Min(r, c.magnitude - 1.0);
                if (c.sqrMagnitude - t * t < r * r) return false;
            }
            return true;
        }

        public static JObj OrbitInfo(Orbit orbit, bool withNext) => OrbitInfo(orbit, withNext ? 3 : 0);

        /// <summary>Describe an orbit and up to <paramref name="follow"/> of the trajectory segments after it.</summary>
        public static JObj OrbitInfo(Orbit orbit, int follow)
        {
            var o = new JObj();
            CelestialBody body = orbit.referenceBody;
            o.Add("body", Places.Name(body));
            bool closed = orbit.eccentricity < 1.0;
            if (closed) o.Add("apoapsis_m", R(orbit.ApA, 0));
            o.Add("periapsis_m", R(orbit.PeA, 0));
            bool current = orbit.StartUT <= Planetarium.GetUniversalTime() + 1.0 || orbit.patchStartTransition == Orbit.PatchTransitionType.INITIAL;
            if (current)
            {
                if (closed) o.Add("time_to_apoapsis_s", R(orbit.timeToAp, 1));
                o.Add("time_to_periapsis_s", R(orbit.timeToPe, 1));
            }
            o.Add("inclination_deg", R(orbit.inclination, 3));
            // FORK: R4-76 (r4) -- the two angles a satellite contract's orbit names (ksp_contracts uses the same keys): before, a polar
            // contract orbit had to be matched with figures from ksp_raw universe fields:full
            o.Add("ascending_node_deg", R(orbit.LAN, 2)).Add("argument_of_periapsis_deg", R(orbit.argumentOfPeriapsis, 2));
            o.Add("eccentricity", R(orbit.eccentricity, 5));
            if (closed) o.Add("period_s", R(orbit.period, 1));
            o.Add("sma_m", R(orbit.semiMajorAxis, 0));
            if (orbit.PeA < 0) o.Add("note", "periapsis is below the surface: this trajectory hits the ground");
            else if (body.atmosphere && orbit.PeA < body.atmosphereDepth) o.Add("note", "periapsis is inside the atmosphere");
            if (follow > 0 && orbit.patchEndTransition != Orbit.PatchTransitionType.FINAL && orbit.nextPatch != null && orbit.nextPatch.activePatch)
            {
                var n = new JObj();
                n.Add("transition", orbit.patchEndTransition.ToString().ToLowerInvariant());
                n.Add("in_s", R(orbit.EndUT - Planetarium.GetUniversalTime(), 0));
                n.Add("then", OrbitInfo(orbit.nextPatch, follow - 1));
                o.Add("next", n);
            }
            return o;
        }

        static JObj Resources(Vessel v)
        {
            var amounts = new Dictionary<string, double[]>();
            var order = new List<string>();
            foreach (Part p in v.parts)
                foreach (PartResource r in p.Resources)
                {
                    if (!amounts.TryGetValue(r.resourceName, out double[] pair)) { amounts[r.resourceName] = pair = new double[2]; order.Add(r.resourceName); }
                    pair[0] += r.amount;
                    pair[1] += r.maxAmount;
                }
            var o = new JObj();
            foreach (string name in order) o.Add(name, R(amounts[name][0], 1) + "/" + R(amounts[name][1], 1));
            return o;
        }

        public static JObj TargetInfo(Vessel v)
        {
            ITargetable t = v.targetObject;
            var o = new JObj();
            o.Add("name", t.GetName());
            o.Add("kind", t is CelestialBody ? "body" : t is Vessel ? "vessel" : "part");
            Transform tr = t.GetTransform();
            if (tr != null) o.Add("distance_m", R(((Vector3d)tr.position - v.CoMD).magnitude, 0));
            Vector3d rel = v.obt_velocity - t.GetObtVelocity();
            if (!(t is CelestialBody) || ((CelestialBody)t) != v.mainBody) o.Add("relative_speed", R(rel.magnitude, 1));
            return o;
        }

        // ---------------------------------------------------------------- controls

        // FORK: R4-148 (r4) -- a coroutine: a staging is answered once it has taken effect, with what it did; upstream: static object Control(Args a)
        static System.Collections.IEnumerator Control(Call c)
        {
            Args a = c.Args;
            Vessel v = Active();
            Autopilot ap = Autopilot.I;
            var done = new List<string>();
            // FORK: R4-280 (r4) -- for_s: the throttle given shut by itself after so many seconds (checked before anything is done)
            if (a.Has("for_s") && !a.Has("throttle")) throw new ApiException("for_s goes with a throttle: it shuts that throttle after so many seconds (stick input uses 'seconds').");
            if (a.Has("for_s") && !(a.Num("for_s") > 0)) throw new ApiException("for_s must be above 0 (seconds of game time).");

            // FORK: cs72 (r4) -- the throttle opened from rest, a stable orbit or the pad (a hop's first step) waits to settle first: in a
            // flight plan as long as it takes (SettleGate.LimitS); asked directly, only for the two quiet reads, else refused with what is left
            if (a.Has("throttle") && a.Num("throttle") > 0.0001 && ap.Program == null && a.Bool("settle", true)
                && FlightInputHandler.state != null && FlightInputHandler.state.mainThrottle < 0.001f)
            {
                SettleGate gate = SettleGate.For(v);
                if (gate != null)
                {
                    bool inPlan = SequenceApi.Running;
                    string notYet = inPlan ? null : gate.NotYet();
                    if (notYet != null)
                        throw new ApiException("Throttle not opened: the craft has not settled (" + notYet + "). Wait (ksp_wait timeout_s) and send it again, or give settle=false to open it anyway. A flight plan's control step waits for this by itself.");
                    gate.Begin();
                    float giveUp = Time.realtimeSinceStartup + (inPlan ? (float)SettleGate.LimitS + 5f : 6f);
                    try
                    {
                        while (!gate.Tick(v))
                        {
                            if (gate.Failed != null) throw new ApiException("Throttle not opened: " + gate.Failed);
                            if (c.Abandoned) yield break;
                            if (Time.realtimeSinceStartup > giveUp) throw new ApiException("Throttle not opened: " + gate.WaitingFor + ". Wait and send it again, or give settle=false to open it anyway.");
                            yield return null;
                            v = Active();
                        }
                    }
                    finally { gate.End(); }
                    done.Add(gate.Summary);
                }
            }

            if (a.Has("throttle"))
            {
                double t = a.Num("throttle");
                if (t > 1.0001) t /= 100.0;
                ap.SetThrottle(t);
                // FORK: R4-280 (r4) -- for_s
                if (a.Has("for_s") && t > 0.0001)
                {
                    double forS = Math.Min(a.Num("for_s"), 600.0);
                    ap.CloseThrottleAfter(forS);
                    done.Add("throttle " + Math.Round(Math.Max(0, Math.Min(1, t)) * 100) + "% for " + Math.Round(forS, 1) + " s of game time, then shut by itself (a flight event says so; a new throttle or a program replaces it)");
                }
                else done.Add("throttle " + Math.Round(Math.Max(0, Math.Min(1, t)) * 100) + "%");
                // FORK: R4-329 (r4) -- a running program sets the throttle itself every frame: a hand throttle then did nothing, and said
                // nothing (a test's AI burnt its upper stage "by hand" at 100 % during ksp_ascent; the program held 8-13 %)
                if (ap.Program != null)
                    done.Add("BUT the program '" + ap.Program.Name + "' is running and sets the throttle itself: it replaces this at once. To fly by hand stop it first (ksp_autopilot action=abort)");
            }
            if (a.Has("sas"))
            {
                bool on = a.Bool("sas");
                // FORK: R4-334 (r4) follow-up (LQ1 c) -- while a program holds the attitude, an "on" is kept for its end and the hold
                // stays: letting it go here (as before) made the program take it back the next frame, turn SAS off again and forget the
                // choice, while the reply said "SAS on" (a landing then ended with SAS off as if nothing had been asked)
                if (on && ap.Program != null && ap.Mode != AttitudeMode.Off)
                {
                    ap.SasChosen = true;
                    done.Add("SAS on noted: the program '" + ap.Program.Name + "' holds the attitude itself until it ends, and then SAS goes on (stability assist). To have SAS now, stop the program (ksp_autopilot action=abort)");
                }
                else
                {
                    if (on && ap.Mode != AttitudeMode.Off) ap.Mode = AttitudeMode.Off;
                    v.ActionGroups.SetGroup(KSPActionGroup.SAS, on);
                    ap.SasChosen = on;  // FORK: R4-69 (r4) -- kept when a program running now ends
                    done.Add("SAS " + (on ? "on" : "off"));
                }
            }
            if (a.Has("sas_mode"))
            {
                string name = a.Str("sas_mode").Replace("_", "").Replace(" ", "");
                VesselAutopilot.AutopilotMode mode;
                try { mode = (VesselAutopilot.AutopilotMode)Enum.Parse(typeof(VesselAutopilot.AutopilotMode), name, true); }
                catch { throw new ApiException("Unknown sas_mode. Use: StabilityAssist, Prograde, Retrograde, Normal, Antinormal, RadialIn, RadialOut, Target, AntiTarget, Maneuver."); }
                if (ap.Mode != AttitudeMode.Off) ap.Mode = AttitudeMode.Off;
                v.ActionGroups.SetGroup(KSPActionGroup.SAS, true);
                if (!v.Autopilot.CanSetMode(mode)) throw new ApiException("This vessel's pilot or probe core cannot hold " + mode + ". Use the 'attitude' command instead; it works on any controllable vessel.");
                v.Autopilot.SetMode(mode);
                done.Add("SAS mode " + mode);
                // FORK: R4-334 (r4) follow-up -- said, as for the throttle (R4-329): a running program takes the attitude back at once
                if (ap.Program != null)
                    done.Add("BUT the program '" + ap.Program.Name + "' is running and holds the attitude itself: it takes it back at once. To fly with SAS stop it first (ksp_autopilot action=abort)");
            }
            Toggle(a, v, "rcs", KSPActionGroup.RCS, done);
            if (a.Has("gear"))
            {
                bool down = a.Bool("gear");
                int legs = Gear.Set(v, down);
                done.Add("gear " + (down ? "down" : "up") + (legs > 0 ? " (" + legs + " legs/wheels)" : ""));
            }
            Toggle(a, v, "lights", KSPActionGroup.Light, done);
            Toggle(a, v, "brakes", KSPActionGroup.Brakes, done);
            if (a.Bool("abort", false))
            {
                // FORK: R4-222 (r4) -- an abort stops the program it aborts and lets go of every hold (the throttle cut), so nothing flies
                // against it: the abort group itself does the rest (the tower, the decoupler, engines shut down)
                string stopped = ap.Program != null ? ap.Program.Name : null;
                // FORK: R4-222 test fix -- the craft keeps pointing as it did: its pitch and heading are held (the pod and its tower after
                // the separation). With every hold let go, a pod swung across the airflow in the tower's burn and peaked 6.7 g, against
                // 5.1 g while the ascent still steered it (an offline crewed abort test); any later ksp_attitude or ksp_control sas changes it
                double pitch = Aero.Pitch(v), heading = Aero.NoseHeading(v);
                if (ap.Program != null) ap.AbortProgram("ABORT fired");
                ap.SetThrottle(0);
                ap.SetPitchHeading(pitch, heading);
                v.ActionGroups.ToggleGroup(KSPActionGroup.Abort);
                done.Add("ABORT group fired" + (stopped != null ? "; " + stopped + " stopped" : "") + "; throttle 0; the attitude held as it was (pitch " + Math.Round(pitch)
                    + ", heading " + Math.Round(heading) + ") so the pod does not swing across the airflow in the tower's burn: ksp_attitude changes it (retrograde or surface retrograde for the descent), ksp_control sas=true hands it to SAS");
            }
            if (a.Has("action_group"))
            {
                int n = a.Int("action_group");
                if (n < 1 || n > 10) throw new ApiException("action_group must be 1 to 10.");
                v.ActionGroups.ToggleGroup((KSPActionGroup)Enum.Parse(typeof(KSPActionGroup), "Custom" + n.ToString("00")));
                done.Add("action group " + n + " toggled");
            }

            bool anyInput = false;
            foreach (string key in new[] { "pitch", "yaw", "roll", "x", "y", "z", "wheel_steer", "wheel_throttle" }) anyInput |= a.Has(key);
            if (anyInput)
            {
                ap.InPitch = Stick(a, "pitch"); ap.InYaw = Stick(a, "yaw"); ap.InRoll = Stick(a, "roll");
                ap.InX = Stick(a, "x"); ap.InY = Stick(a, "y"); ap.InZ = Stick(a, "z");
                ap.InWheelSteer = Stick(a, "wheel_steer"); ap.InWheelThrottle = Stick(a, "wheel_throttle");
                float seconds = (float)a.Num("seconds", 1.0);
                ap.HoldInput(seconds);
                done.Add("stick input held for " + seconds + " s");
            }

            StageReport staging = null;  // FORK: R4-148 (r4)
            bool nothingStaged = false;
            if (a.Bool("stage", false))
            {
                if (TimeWarp.CurrentRate > 1.01f && TimeWarp.WarpMode == TimeWarp.Modes.HIGH) throw new ApiException("Cannot stage during on-rails time warp. Set warp to 1x first.");
                // FORK: R4-101 (r4) -- the cool-down's length said (a second stage call about 1 s after the first was refused); upstream: "(cool-down
                // after the last stage, or locked by the player). Try again in a second."
                if (StageManager.Instance == null || !StageManager.CanSeparate) throw new ApiException("Staging is locked right now: the game's cool-down after the last stage (" +
                    PhysicsGlobals.StagingCooldownTimer.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + " s of game time; longer in real time when the game runs slow), or locked by the player. Try again in a second; a flight plan's staging step waits it out by itself.");
                // FORK: cs51 -- on the pad a craft with nothing
                // staged may still be staged, as the space key does: the game's own ActivateNextStage
                bool onPad = v.situation == Vessel.Situations.PRELAUNCH;
                // FORK: R4-178 (r4) -- a stage list emptied by parts burnt or broken off says so (a capsule's decoupler burnt off in an
                // entry while the AI thought; its "No stages left" read like a staging bug)
                if (v.currentStage <= 0 && !onPad)
                {
                    string lost = ap.Log.RecentLosses();
                    throw new ApiException("No stages left to activate." + (lost != null ? " The stage list emptied as " + lost + ": see ksp_events." : ""));
                }
                nothingStaged = v.currentStage <= 0; // FORK: cs51 (N27) -- read before staging: after it the last stage reads 0 too
                // FORK: R4-48 (r4) -- a throttle given with stage reaches the craft before the split. The game copies the
                // craft's control state into each part that comes off (Part.decouple), and that state takes a new throttle
                // only on the next frame: an engine dropped with throttle=0 in the same call kept burning at the old
                // throttle and pushed the craft from behind (a Terrier at 40% under a retrograde payload).
                if (a.Has("throttle") && v.ctrlState != null && ap.Throttle.HasValue) v.ctrlState.mainThrottle = (float)ap.Throttle.Value;
                // FORK: R4-148 (r4) -- the craft taken before the stage fires, to say afterwards what it did; the stage is the one the
                // game fires (its stage manager's current stage less one, which v.currentStage follows); upstream: "activated stage " + (v.currentStage - 1)
                // FORK: R4-424 (r5) -- a stage that would let go of engines pushing NOW is refused unless anyway=true: a stage=true sent
                // 0.4 s after an ascent program had lit six boosters threw them off burning and they struck the stack (the old code staged
                // and only logged "staged as asked, though ..."). An engine with propellant that is not pushing is still only logged.
                string burningNow = AutoStager.WouldDropBurningEngine(v);
                if (burningNow != null && !a.Bool("anyway", false))
                    throw new ApiException("Not staged: stage " + (v.currentStage - 1) + " would throw away " + burningNow + " while burning (giving thrust now): " +
                        "a booster let go under thrust flies on beside the craft and can strike it. Nothing was staged. If a program is flying the craft " +
                        "(ksp_ascent, ksp_execute_node, ksp_land) it stages by itself: read ksp_vessel or ksp_autopilot status before any stage command. " +
                        "If this drop is meant, send stage=true with anyway=true.");
                staging = new StageReport(v);
                ap.Stager.Fire(ap, "ksp_control stage=true", asked: true);   // FORK: R4-173 (r4) -- the reason in the stage event (was "commanded"); R4-368 v2: never refused
            }

            if (done.Count == 0 && staging == null) throw new ApiException("Nothing to do. Give at least one of: throttle, stage, sas, sas_mode, rcs, gear, lights, brakes, abort, action_group, pitch/yaw/roll/x/y/z.");
            // FORK: R4-148 (r4) -- what the staging did, once it has taken effect (a few physics frames: a decoupler's new craft comes a
            // frame later): in the reply and the flight log (a flight plan's control step has no reply to read). "activated stage 1"
            // alone left a test's AI sure that a fairing jettisoned at that stage had never come off (its base part stays on the craft).
            JObj staged = null;
            if (staging != null)
            {
                yield return staging.Settle();
                staged = staging.Result(out string said, out string warning);
                done.Add((nothingStaged ? "staged with nothing staged, as the space key does (the launch counts once the craft leaves the pad)" : "activated stage " + staging.Stage) + ": " + said);
                Autopilot.I.Log.Add("staging: stage " + staging.Stage + ": " + said, warning == null);
            }
            host.Note(string.Join(", ", done.ToArray()));
            // FORK: cs14 -- F11: the throttle as set; upstream read v.ctrlState.mainThrottle, which the game updates a frame later
            var o = new JObj().Add("done", done);
            if (staged != null) o.Add("staging", staged);  // FORK: R4-148 (r4)
            c.Result = o.Add("current_stage", v.currentStage).Add("throttle", FlightFixes.Throttle(v));
        }

        static float Stick(Args a, string key) => (float)Math.Max(-1, Math.Min(1, a.Num(key, 0)));

        static void Toggle(Args a, Vessel v, string key, KSPActionGroup group, List<string> done)
        {
            if (!a.Has(key)) return;
            bool on = a.Bool(key);
            v.ActionGroups.SetGroup(group, on);
            done.Add(key + " " + (on ? "on" : "off"));
        }

        static object Attitude(Args a)
        {
            Vessel v = Active();
            Autopilot ap = Autopilot.I;
            string modeName = a.Str("mode");
            if (string.IsNullOrEmpty(modeName)) modeName = a.Has("pitch") || a.Has("heading") ? "pitch_heading" : null;
            if (modeName == null) throw new ApiException("Give 'mode' (e.g. prograde, retrograde, maneuver, target, up, pitch_heading, off).");
            AttitudeMode mode = Autopilot.ParseMode(modeName);
            // FORK: R4-137 (r4) -- while a program holds the attitude, a hand attitude was set, replied as taken and replaced by the
            // program the next frame (only an abort stopped it): refused now, with the program named, as the throttle says (R4-329)
            // FORK: R4-349 (r4) -- also while a powered start settles (its gate open): the program holds nothing yet, but takes the
            // attitude at its burn; a stray attitude call was taken in ksp_land's first seconds
            if (ap.Program != null && (ap.Mode != AttitudeMode.Off || (ap.Program.Gate != null && !ap.Program.Gate.Done)))
                throw new ApiException("Not done: the program '" + ap.Program.Name + "' is running and holds the attitude itself, so it would take this back at once. "
                    + "Stop it first (ksp_autopilot action=abort), or wait for it to end (ksp_wait until {\"program_done\": true}).");
            if (!v.IsControllable && mode != AttitudeMode.Off) throw new ApiException("The vessel is not controllable (no crew, no powered probe core, or no signal).");
            if (a.Has("max_turn_rate")) ap.MaxTurnRate = Math.Max(0.02, Math.Min(1.5, a.Num("max_turn_rate") * Math.PI / 180.0));
            ap.RollTarget = a.Has("roll") ? a.Num("roll") : (double?)null;

            if (mode == AttitudeMode.PitchHeading)
            {
                Guidance.Attitude(v, out double curPitch, out double curHeading, out double _);
                ap.SetPitchHeading(a.Num("pitch", curPitch), a.Num("heading", curHeading));
            }
            else if (mode == AttitudeMode.AngleOfAttack)
            {
                // FORK: cs32 -- the re-entry hold: aoa above the airflow, wings level unless a bank is given as roll
                if (!a.Has("roll")) ap.RollTarget = 0;
                ap.SetAngleOfAttack(a.Num("aoa", Aero.AngleOfAttack(v)));
            }
            else
            {
                if ((mode == AttitudeMode.Target || mode == AttitudeMode.AntiTarget || mode == AttitudeMode.TargetPrograde || mode == AttitudeMode.TargetRetrograde) && v.targetObject == null)
                    throw new ApiException("No target is set. Use set_target first.");
                if (mode == AttitudeMode.Maneuver && (v.patchedConicSolver == null || v.patchedConicSolver.maneuverNodes.Count == 0))
                    throw new ApiException("There is no maneuver node to point at.");
                ap.SetAttitude(mode);
            }
            ap.TrimInAir = mode == AttitudeMode.PitchHeading || mode == AttitudeMode.AngleOfAttack;  // FORK: cs32 -- F37: trim while in the air
            host.Note("attitude: " + Autopilot.ModeName(ap.Mode));
            return ap.Status();
        }

        static object AutoStage(Args a)
        {
            Active();
            Autopilot ap = Autopilot.I;
            ap.Stager.Enabled = a.Bool("on", true);
            if (a.Has("stop_at_stage")) ap.Stager.StopAtStage = Math.Max(0, a.Int("stop_at_stage"));
            host.Note("auto-staging " + (ap.Stager.Enabled ? "on" : "off"));
            return ap.Status();
        }

        static object Events(Args a)
        {
            int since = a.Int("since", Math.Max(0, Autopilot.I.Log.LastId - 30));
            // FORK: cs18 -- sec. 3.10: how many events after since were not given, beyond the 100 or gone from the log
            List<object> events = Autopilot.I.Log.Since(since, 100);
            var o = new JObj().Add("events", events).Add("last_event_id", Autopilot.I.Log.LastId);
            int notShown = Autopilot.I.Log.NotShown(since, events.Count);
            if (notShown > 0) o.Add("events_not_shown", notShown);
            return o;
        }

        static System.Collections.IEnumerator Revert(Call c)
        {
            Active();
            string to = (c.Args.Str("to", "launch") ?? "launch").ToLowerInvariant();
            Autopilot.I.Release("flight reverted", true);
            if (to == "launch")
            {
                if (!FlightDriver.CanRevertToPostInit) throw new ApiException("This flight cannot be reverted to launch (reverting is disabled, or the flight was resumed from a save).");
                host.Note("reverting flight to launch");
                FlightDriver.RevertToLaunch();
                yield return SceneWatch.WaitFor(GameScenes.FLIGHT, 180f);
                yield return Settle();
                c.Result = VesselSummary(FlightGlobals.ActiveVessel);
            }
            else if (to == "editor" || to == "vab" || to == "sph")
            {
                if (!FlightDriver.CanRevertToPrelaunch) throw new ApiException("This flight cannot be reverted to the editor.");
                EditorFacility facility = to == "sph" ? EditorFacility.SPH : to == "vab" ? EditorFacility.VAB : ShipConstruction.ShipType;
                if (facility == EditorFacility.None) facility = EditorFacility.VAB;
                host.Note("reverting flight to the editor");
                FlightDriver.RevertToPrelaunch(facility);
                yield return SceneWatch.WaitFor(GameScenes.EDITOR, 180f);
                c.Result = GameApi.Status(null);
            }
            else throw new ApiException("'to' must be launch or editor.");
        }

        static string SaveFile(Args a) => "ai_" + KSPUtil.SanitizeString(a.Str("name", "quicksave") ?? "quicksave", '_', true);

        static List<string> SavedFlights()
        {
            var names = new List<string>();
            string dir = KSPUtil.ApplicationRootPath + "saves/" + HighLogic.SaveFolder;
            if (System.IO.Directory.Exists(dir))
                foreach (string f in System.IO.Directory.GetFiles(dir, "ai_*.sfs")) names.Add(System.IO.Path.GetFileNameWithoutExtension(f).Substring(3));
            return names;
        }

        static System.Collections.IEnumerator QuickSave(Call c)
        {
            Active();
            // The game refuses to save for a moment after a burn or while a vessel is still rolling to a
            // stop, so give it a few seconds before giving up.
            float deadline = Time.realtimeSinceStartup + 12f;
            ClearToSaveStatus clear = FlightGlobals.ClearToSave();
            while (clear != ClearToSaveStatus.CLEAR && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
                clear = FlightGlobals.ClearToSave();
            }
            if (clear != ClearToSaveStatus.CLEAR)
                // FORK: R4-63 (r4) -- how to replay such a moment anyway
                throw new ApiException("KSP cannot save right now (" + clear + "). It refuses while under acceleration, moving fast in atmosphere or about to hit the ground. " +
                    "To replay a moment like this (a staging in the climb), save before it, on the pad or coasting in a steady orbit, or start again with ksp_flight_save action=revert_to_launch.");
            string file = SaveFile(c.Args);
            GameEvents.onGameAboutToQuicksave.Fire();
            Game game = HighLogic.CurrentGame.Updated();
            game.startScene = GameScenes.FLIGHT;
            GamePersistence.SaveGame(game, file, HighLogic.SaveFolder, SaveMode.OVERWRITE);
            game.startScene = GameScenes.SPACECENTER;
            host.Note("saved flight as '" + file.Substring(3) + "'");
            c.Result = new JObj().Add("saved", file.Substring(3)).Add("ut", R(Planetarium.GetUniversalTime(), 1));
        }

        static System.Collections.IEnumerator QuickLoad(Call c)
        {
            if (!HighLogic.LoadedSceneIsGame) throw new ApiException("No game is loaded.");
            string file = SaveFile(c.Args);
            ConfigNode node = GamePersistence.LoadSFSFile(file, HighLogic.SaveFolder);
            if (node == null) throw new ApiException("No saved flight named '" + file.Substring(3) + "'. Saved flights: " + (SavedFlights().Count > 0 ? string.Join(", ", SavedFlights().ToArray()) : "none"));
            Game game = GamePersistence.LoadGameCfg(node, file, true, false);
            if (game == null || game.flightState == null) throw new ApiException("That save could not be loaded.");
            Autopilot.I.Release("loading a saved flight", true);
            GamePersistence.UpdateScenarioModules(game);
            GameEvents.onGameStatePostLoad.Fire(node);
            host.Note("restoring saved flight '" + file.Substring(3) + "'");
            FlightDriver.StartAndFocusVessel(game, game.flightState.activeVesselIdx);
            yield return SceneWatch.WaitFor(GameScenes.FLIGHT, 180f);
            yield return Settle();
            c.Result = VesselSummary(FlightGlobals.ActiveVessel);
        }

        static System.Collections.IEnumerator Recover(Call c)
        {
            Vessel v = Active();
            if (!v.LandedOrSplashed) throw new ApiException("The vessel must be landed or splashed down to be recovered (it is " + v.situation + ").");
            if (!v.IsRecoverable) throw new ApiException("This vessel cannot be recovered here; recovery only works on " + FlightGlobals.GetHomeBodyName() + ".");
            string name = v.GetDisplayName();
            Autopilot.I.Release("vessel recovered", true);
            host.Note("recovering '" + name + "'");
            GameEvents.OnVesselRecoveryRequested.Fire(v);
            yield return SceneWatch.WaitFor(GameScenes.SPACECENTER, 180f);
            yield return new WaitSec(1.0f);
            JObj status = GameApi.Status(null);
            status.Add("recovered", name);
            c.Result = status;
        }

        static object Release(Args a)
        {
            Autopilot.I.Release("released by the AI", a.Bool("cut_throttle", false));
            return Autopilot.I.Status();
        }
    }
}
