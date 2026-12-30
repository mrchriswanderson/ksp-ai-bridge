using System;
using System.Collections.Generic;
using AIBridge.Api;
using UnityEngine;

namespace AIBridge.Pilot
{
    /// <summary>
    /// Landing on a world with air: de-orbit if needed, drop the parts that are not coming along, hold the
    /// heat shield into the wind, open the parachutes the moment it is safe to, and finish on the engine
    /// when parachutes alone would hit too hard (or there are none).
    /// </summary>
    public sealed class ReentryProgram : Program
    {
        public override string Name => "atmospheric landing";

        /// <summary>true/false, or null to decide from the craft: a capsule sheds its service module, a lander keeps everything.</summary>
        public bool? StageBeforeEntry;
        public bool UseChutes = true, UseWarp = true, AllowEngines = true;
        public double TouchdownSpeed = 2.0;
        /// <summary>The de-orbit burn, when the vessel starts in orbit.</summary>
        public Program Prelude;
        /// <summary>
        /// A spot the de-orbit burn was aimed at. Everything after the burn then has to be predictable:
        /// the service module is dropped sideways-on so that its push does not shift the landing point,
        /// and the parachutes wait until the capsule is low and falling straight.
        /// </summary>
        public bool HasTarget;
        public double TargetLat, TargetLon;
        public string TargetLabel = "the target";
        public double PredictedMiss = double.NaN;
        /// <summary>
        /// Aiming through air too thin to slow the vessel (Duna): the engine brakes it to a stop over the
        /// spot, as on an airless world, and the parachutes open for the last stretch straight down.
        /// </summary>
        public bool PoweredAim;
        public double ArriveHeight = 2500;

        enum State { Coast, Entry, BrakeForChutes, Powered, Settled }
        State state = State.Coast;
        bool started, stagerWasOn, entryLogged, chutesLogged, railsWarping, staged, physicsWarping, stagingAttitude;
        double stageTurnSince = -1;
        double lastStageUT = -100, settledSince = -1, peakG, touchdownSpeed = double.NaN, lastSpeed, startUT;
        int chuteCount, partsAtStart;
        LandProgram powered;
        // FORK: R4-167 (r4) -- braking for the parachutes through the alignment gate: thrust by the cosine of the error beyond 20 deg
        // (upstream: 0, with no height to give up at), a steering throttle when the craft does not turn back, and past the wait limit
        // the braking is given up (the parachutes, or the engine landing as the last resort)
        readonly AlignGate brakeGate = new AlignGate { What = "retrograde", FullDeg = 20, Proportional = true };
        bool brakeAbandoned;
        // FORK: R4-440 (r5) -- how the powered landing in flight was set up, to set it up again after staging on to the next engine
        Func<LandProgram> remakePowered;
        double stagedOnAt = -1;
        int stagedOn;
        bool shortChecked, stageOnEarly;

        static List<ModuleParachute> Chutes(Vessel v)
        {
            var list = new List<ModuleParachute>();
            foreach (Part p in v.parts)
                foreach (PartModule m in p.Modules)
                    if (m is ModuleParachute c && !ChuteKeep.Is(p)) list.Add(c);   // FORK: R4-437 (r5) -- not the ones kept packed
            return list;
        }

        static bool HasLegsOrWheels(Vessel v)
        {
            foreach (Part p in v.parts) if (p.FindModuleImplementing<ModuleWheelBase>() != null) return true;
            return false;
        }

        // FORK: R4-432 (r5) -- which engines a landing on the engine may use. Upstream took EVERY engine on the craft: with the descent
        // engine burning, the landing lit the ascent engine of a later stage as well (no staging event), and that one fired into
        // the decoupler under it until the decoupler overheated and the descent stage fell away. Now: the engines that are lit,
        // and those whose stage has fired (shut down or not yet restarted); only when the craft has NONE of these, the engines of
        // the next stage that holds one (a craft that comes in with its landing engine not yet staged), and no stage beyond it.
        /// <summary>The engines a landing on the engine may light and count on; <paramref name="unfiredStage"/> the stage they wait in when none has fired yet, else -1.</summary>
        static List<ModuleEngines> LandingEngines(Vessel v, out int unfiredStage)
        {
            unfiredStage = -1;
            var fired = new List<ModuleEngines>();
            var waiting = new List<ModuleEngines>();
            int next = -1;
            foreach (Part p in v.parts)
                foreach (PartModule m in p.Modules)
                {
                    if (!(m is ModuleEngines e) || !e.isEnabled || e.throttleLocked || e.maxThrust <= 0) continue;
                    // (an engine whose thrust limiter stands at 0 cannot land the craft: it is not chosen, lit or counted, unless it burns now)
                    if (e.thrustPercentage <= 0.01f && !e.EngineIgnited) continue;
                    if (e.EngineIgnited || p.inverseStage >= v.currentStage) { fired.Add(e); continue; }
                    if (p.inverseStage > next) { next = p.inverseStage; waiting.Clear(); }
                    if (p.inverseStage == next) waiting.Add(e);
                }
            if (fired.Count > 0) return fired;
            unfiredStage = next;
            return waiting;
        }

        /// <summary>
        /// FORK: R4-440 (r5) -- true when every engine the landing may use (lit, or of a stage that has fired) is flamed out or cannot
        /// reach a propellant, and an engine with propellant waits in a stage that has not fired: the stage to go on to, and what ran dry.
        /// </summary>
        static bool SpentWithEngineBelow(Vessel v, out int nextStage, out string spent) => SpentWithEngineBelow(v, false, out nextStage, out spent);

        /// <summary>The same; with <paramref name="evenWithFuel"/> the lit stage counts as spent although it can still burn (it holds too little to land on).</summary>
        static bool SpentWithEngineBelow(Vessel v, bool evenWithFuel, out int nextStage, out string spent)
        {
            nextStage = -1;
            spent = null;
            var dry = new List<string>();
            bool anyFired = false;
            foreach (Part p in v.parts)
                foreach (PartModule m in p.Modules)
                {
                    if (!(m is ModuleEngines e) || !e.isEnabled || e.throttleLocked || e.maxThrust <= 0) continue;
                    bool fired = e.EngineIgnited || p.inverseStage >= v.currentStage;
                    if (fired)
                    {
                        if (e.thrustPercentage <= 0.01f && !e.EngineIgnited) continue;
                        anyFired = true;
                        if (!evenWithFuel && !e.flameout && Guidance.DryPropellant(e) == null) return false;   // (one that can still burn)
                        dry.Add(p.partInfo != null ? p.partInfo.title : p.name);
                    }
                    else if (e.thrustPercentage > 0.01f && Guidance.DryPropellant(e) == null && p.inverseStage > nextStage) nextStage = p.inverseStage;
                }
            if (!anyFired || nextStage < 0) return false;
            spent = string.Join(", ", dry.ToArray());
            return true;
        }

        /// <summary>FORK: R4-440 (r5) -- the delta-v left in the stage that burns now (the game's own stage figures); NaN when it has none to give.</summary>
        static double LitStageDv(Vessel v)
        {
            try
            {
                VesselDeltaV dv = v != null ? v.VesselDeltaV : null;
                if (dv == null || !dv.IsReady) return double.NaN;
                DeltaVStageInfo top = null;
                foreach (DeltaVStageInfo s in dv.OperatingStageInfo)
                    if (s != null && s.deltaVinVac > 0.1f && (top == null || s.stage > top.stage)) top = s;
                if (top == null)
                    foreach (DeltaVStageInfo s in dv.OperatingStageInfo)
                        if (s != null && s.deltaVinVac > 0.1f && (top == null || s.stage > top.stage)) top = s;
                return top != null ? top.deltaVinVac : double.NaN;
            }
            catch (Exception) { return double.NaN; }
        }

        /// <summary>FORK: R4-440 (r5) -- for the landing's reply: the engines it burns, and those of later stages it goes on to only when the first run dry.</summary>
        public static void LandingEngineNames(Vessel v, out List<object> burns, out List<object> later)
        {
            burns = new List<object>();
            later = new List<object>();
            var chosen = new HashSet<ModuleEngines>(LandingEngines(v, out int unfired));
            foreach (Part p in v.parts)
                foreach (PartModule m in p.Modules)
                {
                    if (!(m is ModuleEngines e) || !e.isEnabled || e.throttleLocked || e.maxThrust <= 0) continue;
                    string name = (p.partInfo != null ? p.partInfo.title : p.name) + " (stage " + p.inverseStage + ")";
                    if (chosen.Contains(e)) burns.Add(name);
                    else if (e.thrustPercentage > 0.01f && p.inverseStage < v.currentStage) later.Add(name);
                }
        }

        public static bool HasUsableEngine(Vessel v)
        {
            foreach (ModuleEngines e in LandingEngines(v, out int _))
            {
                if (e.flameout) continue;
                // A dry engine is no use: check that each propellant can actually be drawn.
                // FORK: R4-432 (r5) -- from the tanks the engine can reach (Guidance.DryPropellant), not from the engine's own running
                // totals: those stand at 0 for an engine that has never been lit, so the engine of a stage not yet fired always read
                // "dry" and a landing that had only such an engine never lit it (a lander fell on to Duna with its engine off)
                bool dry = Guidance.DryPropellant(e) != null;
                if (!dry || e.EngineIgnited) return true;
            }
            return false;
        }

        /// <summary>Acceleration the landing's engines (LandingEngines) could give at full throttle in the air here, lit or not.</summary>
        public static double PotentialThrustAccel(Vessel v) => PotentialThrustAccel(v, v.staticPressurekPa * PhysicsGlobals.KpaToAtmospheres);

        /// <summary>
        /// (2026-10-18) The same at the ground under the vessel, where the air is thickest and an engine made for a vacuum gives least
        /// (the Terrier a quarter of its thrust at Kerbin's sea level), and never more than here: what a landing on the engine can
        /// count on at its end.
        /// </summary>
        public static double PotentialThrustAccelLow(Vessel v)
        {
            CelestialBody body = v.mainBody;
            double here = PotentialThrustAccel(v);
            if (body == null || !body.atmosphere) return here;
            double ground = FlightGlobals.getStaticPressure(Math.Max(0, v.terrainAltitude), body) * PhysicsGlobals.KpaToAtmospheres;
            return Math.Min(here, PotentialThrustAccel(v, ground));
        }

        static double PotentialThrustAccel(Vessel v, double pressure)
        {
            double thrust = 0;
            foreach (ModuleEngines e in LandingEngines(v, out int _))   // FORK: R4-432 (r5) -- was every engine on the craft
            {
                if (e.flameout) continue;
                double vac = e.atmosphereCurve.Evaluate(0f), here = e.atmosphereCurve.Evaluate((float)pressure);
                if (vac > 0 && here > 0) thrust += e.maxThrust * (e.thrustPercentage / 100.0) * (here / vac);
            }
            return thrust / Math.Max(1e-6, v.totalMass);
        }

        /// <summary>True when a parachute is still packed and would be torn off if opened at this speed.</summary>
        bool ChutesWaitingForSpeed(Vessel v)
        {
            if (!UseChutes) return false;
            foreach (ModuleParachute c in Chutes(v))
                if (c.deploymentState == ModuleParachute.deploymentStates.STOWED && c.deploymentSafeState != ModuleParachute.deploymentSafeStates.SAFE) return true;
            return false;
        }

        // FORK: R4-432 (r5) -- only the landing's engines (LandingEngines), and it says so when it lights one whose stage has not fired
        static void IgniteEngines(Vessel v)
        {
            var lit = new List<string>();
            List<ModuleEngines> engines = LandingEngines(v, out int unfiredStage);
            foreach (ModuleEngines e in engines)
                if (!e.EngineIgnited) { e.Activate(); lit.Add(e.part.partInfo != null ? e.part.partInfo.title : e.part.name); }
            if (lit.Count > 0 && unfiredStage >= 0 && Autopilot.I != null)
                Autopilot.I.Log.Add("landing on the engine: no engine of a fired stage is left, so the engine" + (lit.Count == 1 ? "" : "s") + " waiting in stage " + unfiredStage + " " + (lit.Count == 1 ? "was" : "were")
                    + " lit without staging (" + string.Join(", ", lit.ToArray()) + "); engines in later stages are left alone");
        }

        public override void Tick(Autopilot ap, Vessel v)
        {
            double ut = Planetarium.GetUniversalTime();
            CelestialBody body = v.mainBody;
            WaitingFor = null;   // FORK: R4-167 (r4) -- set again below while a burn waits for the craft to turn
            if (Prelude != null)
            {
                Prelude.Tick(ap, v);
                Phase = "de-orbit burn: " + Prelude.Phase;
                WaitingFor = Prelude.WaitingFor;
                if (!Prelude.Done) return;
                Prelude.OnEnd(ap);
                if (Prelude.Failed) { Fail("de-orbit burn failed: " + Prelude.Result); return; }
                ap.Log.Add("de-orbit burn done: " + Prelude.Result);
                Prelude = null;
                return;
            }
            if (!started)
            {
                started = true;
                startUT = ut;
                stagerWasOn = ap.Stager.Enabled;
                ap.Stager.Enabled = false;
                partsAtStart = v.parts.Count;
                chuteCount = Chutes(v).Count;
                if (!body.atmosphere) { Fail(Places.Name(body) + " has no atmosphere"); return; }
                if (v.orbit.PeA > body.atmosphereDepth && v.altitude > body.atmosphereDepth)
                {
                    Fail("the periapsis (" + Math.Round(v.orbit.PeA / 1000.0, 1) + " km) is above the atmosphere (" + Math.Round(body.atmosphereDepth / 1000.0) + " km); a de-orbit burn is needed first");
                    return;
                }
                if (chuteCount == 0 && !(AllowEngines && HasUsableEngine(v)))
                    ap.Log.Add("warning: no parachutes and no usable engine; this will be a hard landing");
                // In thin air the stock opening pressure keeps parachutes shut until the last few kilometres;
                // lower it, as a player would with the slider in the editor.
                double surfaceAtm = body.GetPressure(0) * PhysicsGlobals.KpaToAtmospheres;
                if (UseChutes && surfaceAtm < 0.25)
                {
                    int changed = 0;
                    foreach (ModuleParachute c in Chutes(v))
                        if (c.deploymentState == ModuleParachute.deploymentStates.STOWED && c.minAirPressureToOpen > 0.0105f) { c.minAirPressureToOpen = 0.01f; changed++; }
                    if (changed > 0) ap.Log.Add("thin air on " + Places.Name(body) + ": set " + changed + " parachute" + (changed > 1 ? "s" : "") + " to open at 0.01 atm instead of the default");
                }
            }

            double speed = v.srfSpeed;
            if (v.geeForce > peakG) peakG = v.geeForce;
            if (!v.LandedOrSplashed) lastSpeed = speed;
            bool inAir = v.altitude < body.atmosphereDepth;

            if (v.LandedOrSplashed && state != State.Settled)
            {
                state = State.Settled;
                settledSince = ut;
                if (double.IsNaN(touchdownSpeed)) touchdownSpeed = lastSpeed;   // FORK: R4-169 (r4) -- the first touchdown's speed, not a bounce's
                StopWarp();
                if (powered != null) { powered.OnEnd(ap); powered = null; }
                ap.SetThrottle(0);
            }

            switch (state)
            {
                case State.Coast:
                {
                    double entryIn = TimeToAltitude(v, body.atmosphereDepth);
                    Phase = "coasting to the atmosphere" + (double.IsNaN(entryIn) ? "" : ", entry in " + Math.Round(Math.Max(0, entryIn)) + " s");
                    ap.SetThrottle(0);
                    DropWhatStaysBehind(ap, v, ut, entryIn);
                    if (v.IsControllable && !stagingAttitude) ap.SetAttitude(AttitudeMode.Retrograde);
                    if (UseWarp && !railsWarping && !double.IsNaN(entryIn) && entryIn > 60 && TimeWarp.CurrentRateIndex == 0 && ut - startUT > 2 && ut - lastStageUT > 3 && (staged || !HasTarget))
                    {
                        WarpWatch.WarpTo(ut + entryIn - 25);   // FORK: R4-170 (r4) -- through the warp watch
                        railsWarping = true;
                    }
                    if (inAir) { state = State.Entry; StopWarp(); }
                    break;
                }

                case State.Entry:
                {
                    if (!entryLogged) { entryLogged = true; ap.Log.Add("entered the atmosphere at " + Math.Round(speed) + " m/s"); }
                    DropWhatStaysBehind(ap, v, ut, 0);
                    if (v.IsControllable) ap.SetAttitude(AttitudeMode.SurfaceRetrograde);
                    ap.SetThrottle(0);
                    int open = DeployChutes(ap, v);
                    Phase = (open > 0 ? "under " + open + " parachute" + (open > 1 ? "s" : "") : "descending") + ", " + Math.Round(v.altitude) + " m, " + Math.Round(speed) + " m/s";

                    // Gentle time acceleration through the long fall; never while it matters.
                    bool calm = v.dynamicPressurekPa < 4 && v.geeForce < 2.5 && v.radarAltitude > 3000 && open == 0;
                    SetPhysicsWarp(UseWarp && calm);

                    // Engines: needed when there are no parachutes, when the parachutes will not slow it
                    // enough, when it is still too fast for them to open with the ground coming up (thin air),
                    // and as a last resort whenever the ground is nearer than the distance it takes to stop.
                    if (PoweredAim && AllowEngines && powered == null && HasUsableEngine(v) &&
                        LandProgram.NearBrakingPoint(v, TargetLat, TargetLon, PotentialThrustAccel(v), 40, out double toSpot))
                    {
                        SetPhysicsWarp(false);
                        IgniteEngines(v);
                        remakePowered = () => new LandProgram { WaitLimitS = WaitLimitS, TouchdownSpeed = OrbitMath.Clamp(TouchdownSpeed, 0.5, 6), UseWarp = false, AutoStage = false, ThinAir = true, ArriveHeight = ArriveHeight,
                                                    HasTarget = true, TargetLat = TargetLat, TargetLon = TargetLon, TargetLabel = TargetLabel }; powered = remakePowered();
                        state = State.Powered;
                        ap.Log.Add("thin air: the engine will stop the vessel over " + TargetLabel + " (" + Math.Round(toSpot / 1000.0, 1) + " km ahead, " + Math.Round(speed) + " m/s)");
                    }
                    else if (AllowEngines && powered == null && HasUsableEngine(v))
                    {
                        double gravity = Guidance.LocalGravity(v);
                        // (what the engine can do at the bottom, in the thickest air, not what it does up here: see LandProgram.PlanAccel)
                        double net = PotentialThrustAccelLow(v) - gravity;
                        double sink = -v.verticalSpeed, room = v.radarAltitude - 10;
                        bool noChutes = chuteCount == 0 || !UseChutes;
                        bool chutesTooWeak = open > 0 && AllChutesFullyOpen(v) && v.radarAltitude < 1500 && sink > Math.Max(6.0, TouchdownSpeed * 2.5);
                        bool noChutesAndSlowEnough = noChutes && v.verticalSpeed < -1 && (speed < 400 || v.radarAltitude < 8000);
                        bool mustLand = false, brakeForChutes = false;
                        if (net > 0.5 && sink > 20)
                        {
                            // Seconds until the ground if nothing slows the fall from here (drag will, so this
                            // errs early), against the seconds the engine needs. On a shallow entry the
                            // vessel is high for a long time, which is why this compares times, not distances.
                            double toGround = (-sink + Math.Sqrt(sink * sink + 2.0 * gravity * Math.Max(0, room))) / gravity;
                            double toStop = speed / net;
                            bool waiting = open == 0 && ChutesWaitingForSpeed(v);
                            // Packed parachutes that are waiting for the speed to drop: slow down just enough for
                            // them, late, and let them do the rest. Open parachutes hold the sink rate steady,
                            // so the time to the ground is simply height over sink rate.
                            brakeForChutes = !brakeAbandoned && waiting && toGround < Math.Max(0, speed - 220) / net * 1.2 + 12;
                            if (open > 0) mustLand = room / sink < toStop * 1.5 + 3;
                            else if (!waiting || brakeAbandoned) mustLand = toGround < toStop * 1.8 + 5;   // FORK: R4-167 (r4) -- or the braking was given up
                        }
                        if (chutesTooWeak || noChutesAndSlowEnough || (mustLand && !brakeForChutes))
                        {
                            SetPhysicsWarp(false);
                            IgniteEngines(v);
                            remakePowered = () => new LandProgram { WaitLimitS = WaitLimitS, TouchdownSpeed = OrbitMath.Clamp(TouchdownSpeed, 0.5, 6), UseWarp = false, AutoStage = false, InAtmosphere = true,
                                                        HasTarget = HasTarget, TargetLat = TargetLat, TargetLon = TargetLon, TargetLabel = TargetLabel }; powered = remakePowered();
                            state = State.Powered;
                            ap.Log.Add(chutesTooWeak ? "parachutes leave " + Math.Round(sink, 1) + " m/s of sink: finishing on the engine"
                                       : noChutes ? "no parachutes: landing on the engine"
                                       : "too fast and too low for the parachutes (" + Math.Round(speed) + " m/s at " + Math.Round(v.radarAltitude) + " m): landing on the engine");
                        }
                        else if (brakeForChutes)
                        {
                            SetPhysicsWarp(false);
                            IgniteEngines(v);
                            state = State.BrakeForChutes;
                            ap.Log.Add("too fast for the parachutes (" + Math.Round(speed) + " m/s at " + Math.Round(v.radarAltitude) + " m): slowing down with the engine first");
                        }
                    }
                    break;
                }

                case State.BrakeForChutes:
                {
                    // Burn against the motion until the parachutes report that they can open, then let them work.
                    int open = DeployChutes(ap, v);
                    Phase = "slowing for the parachutes, " + Math.Round(v.altitude) + " m, " + Math.Round(speed) + " m/s";
                    ap.SetAttitude(AttitudeMode.SurfaceRetrograde);
                    // FORK: R4-167 (r4) -- the gate (upstream: full within 20 deg, else 0 for as long as it took)
                    brakeGate.LimitS = WaitLimit;
                    ap.SetThrottle(brakeGate.Share(v, ap.AngleError, ut));
                    WaitingFor = brakeGate.Waiting(ut);
                    if (brakeGate.TimedOut(ut))
                    {
                        ap.SetThrottle(0);
                        brakeAbandoned = true;
                        state = State.Entry;
                        ap.Log.Add("braking for the parachutes given up: " + brakeGate.TimedOutText(ut) + " (" + Math.Round(v.altitude) + " m, " + Math.Round(speed) + " m/s)");
                        break;
                    }
                    if (open > 0 || !ChutesWaitingForSpeed(v) || speed < 60 || !HasUsableEngine(v))
                    {
                        ap.SetThrottle(0);
                        state = State.Entry;
                        if (open > 0) ap.Log.Add("engine off at " + Math.Round(speed) + " m/s with the parachutes out");
                    }
                    break;
                }

                case State.Powered:
                    DeployChutes(ap, v);
                    // FORK: R4-440 (r5) -- the stage the landing burns has run dry and an engine waits in a later stage: stage on to it.
                    // A landing started with a transfer stage still attached burned that stage dry 2.3 km up and fell: the lit stage
                    // was the landing's engine (R4-432), the powered descent does not stage by itself, and nothing dropped it.
                    // (and before the braking begins: when the lit stage holds less than the landing needs, the stage is changed up here,
                    // not at the bottom of the braking burn where the next engine has no room left to stop the craft)
                    if (!shortChecked)
                    {
                        shortChecked = true;
                        double have = LitStageDv(v);
                        double fall = Math.Sqrt(speed * speed + 2.0 * Guidance.LocalGravity(v) * Math.Max(0, v.radarAltitude));
                        double need = fall * 1.2;
                        if (!double.IsNaN(have) && have < need && SpentWithEngineBelow(v, true, out int waitsIn, out string lit))
                        {
                            stageOnEarly = true;
                            ap.Log.Add("engine landing: the stage that is lit (" + lit + ") holds about " + Math.Round(have) + " m/s and the landing needs about " + Math.Round(need)
                                + " m/s from here (" + Math.Round(v.radarAltitude) + " m, " + Math.Round(speed) + " m/s): staging on to the engine waiting in stage " + waitsIn + " before the braking");
                        }
                    }
                    if (SpentWithEngineBelow(v, stageOnEarly, out int nextEngineStage, out string spent))
                    {
                        if (stagedOnAt < 0 || ut - stagedOnAt > 1.0)
                        {
                            if (stagedOn == 0 && !stageOnEarly) ap.Log.Add("engine landing: " + spent + " ran dry at " + Math.Round(v.radarAltitude) + " m: staging on to the engine waiting in stage " + nextEngineStage);
                            ap.SetThrottle(0);
                            stagedOnAt = ut;
                            stagedOn++;
                            if (stagedOn > 6) { Fail("the landing's engine stage ran dry and staging on did not reach the next engine (stage " + nextEngineStage + ")"); break; }
                            ap.Stager.Fire(ap, "the landing's engine stage is spent", asked: true);
                        }
                        Phase = "engine landing: staging on to the next engine";
                        break;
                    }
                    if (stagedOn > 0)
                    {
                        // (the next stage has fired: its engines are the landing's now; the powered landing is set up afresh on them)
                        stagedOn = 0;
                        stagedOnAt = -1;
                        stageOnEarly = false;
                        IgniteEngines(v);
                        try { powered.OnEnd(ap); } catch { }
                        powered = remakePowered != null ? remakePowered() : powered;
                        ap.Log.Add("engine landing goes on with the next stage's engine at " + Math.Round(v.radarAltitude) + " m, " + Math.Round(v.srfSpeed) + " m/s");
                    }
                    powered.Tick(ap, v);
                    Phase = "engine landing: " + powered.Phase;
                    WaitingFor = powered.WaitingFor;   // FORK: R4-167 (r4)
                    if (powered.Done)
                    {
                        if (powered.Failed)
                        {
                            // Out of fuel or thrust: fall back on whatever parachutes there are.
                            ap.Log.Add("engine landing ended: " + powered.Result);
                            powered.OnEnd(ap);
                            powered = null;
                            AllowEngines = false;
                            state = State.Entry;
                        }
                    }
                    break;

                case State.Settled:
                    Phase = "touchdown";
                    ap.SetThrottle(0);
                    // FORK: R4-169 (r4) -- as the airless landing (R4-138): a leg's bounce flicking LANDED and back no longer sends it back to the
                    // entry and restarts the 3 s; within 1.5 m of the ground and slower than 1.5 m/s it stays touched down
                    if (!v.LandedOrSplashed)
                    {
                        if (v.radarAltitude < 1.5 && v.srfSpeed < 1.5) Phase = "touchdown, settling";
                        else { state = State.Entry; break; }
                    }
                    if (ut - settledSince > 3.0)
                    {
                        int lost = partsAtStart - v.parts.Count;
                        // FORK: R4-169 (r4) -- a craft with legs or wheels lying more than 30 deg from upright has tipped over (a capsule on its side is normal)
                        // FORK: R4-281 (r4) -- engines' push (else control point), not the root part; FORK: R4-331 (r4) -- and off square to the ground
                        if (HasLegsOrWheels(v) && LandProgram.TippedOver(v, out double tiltNow, out double offGround))
                        {
                            Fail("tipped over: the craft lies " + Math.Round(tiltNow) + " deg from upright and " + Math.Round(offGround) + " deg off square to the ground after coming down on " + Places.Name(body) + " at latitude " + Math.Round(v.latitude, 3) + ", longitude " + Math.Round(v.longitude, 3)
                                + (double.IsNaN(touchdownSpeed) ? "" : ", touching down at " + Math.Round(touchdownSpeed, 1) + " m/s"));
                            break;
                        }
                        Finish((v.Splashed ? "splashed down on " : "landed on ") + Places.Name(body) + " at latitude " + Math.Round(v.latitude, 3) + ", longitude " + Math.Round(v.longitude, 3) +
                               (HasTarget ? ", " + Describe(Api.SurfaceApi.GroundDistance(body, v.latitude, v.longitude, TargetLat, TargetLon)) + " from " + TargetLabel : "") +
                               (double.IsNaN(touchdownSpeed) ? "" : ", touching down at " + Math.Round(touchdownSpeed, 1) + " m/s") + "; peak " + Math.Round(peakG, 1) + " g" +
                               (lost > 0 ? "; " + lost + " part" + (lost > 1 ? "s" : "") + " jettisoned or lost on the way down" : ""));
                    }
                    break;
            }
        }

        /// <summary>
        /// A capsule coming home drops its service module before the air gets thick: fire stages until the
        /// next one to go is the parachutes. A lander with legs keeps its engine unless told otherwise.
        /// </summary>
        void DropWhatStaysBehind(Autopilot ap, Vessel v, double ut, double entryIn)
        {
            if (staged) return;
            bool wanted = StageBeforeEntry ?? (chuteCount > 0 && !HasLegsOrWheels(v));
            if (!wanted) { staged = true; return; }
            if (HasTarget)
            {
                // Aimed landing: separate straight away, pointing across the orbit, so the kick from the
                // decoupler goes sideways (a few hundred metres at most) instead of along the track (kilometres).
                if (v.altitude < v.mainBody.atmosphereDepth) { /* too late to be fussy */ }
                else
                {
                    ap.SetAttitude(AttitudeMode.Normal);
                    stagingAttitude = true;
                    if (stageTurnSince < 0) stageTurnSince = ut;
                    bool square = !double.IsNaN(ap.AngleError) && ap.AngleError < 4.0 && v.angularVelocity.magnitude < 0.03;
                    if (!square && ut - stageTurnSince < 45 && (double.IsNaN(entryIn) || entryIn > 40)) return;
                }
            }
            else if (!double.IsNaN(entryIn) && entryIn > 45) return;          // not yet: keep the engine for corrections
            if (ut - lastStageUT < 1.5 || TimeWarp.CurrentRateIndex != 0) return;
            int chuteStage = -1;
            foreach (ModuleParachute c in Chutes(v)) if (c.part.inverseStage > chuteStage) chuteStage = c.part.inverseStage;
            if (chuteStage < 0 || v.currentStage - 1 <= chuteStage) { staged = true; stagingAttitude = false; return; }
            int before = v.parts.Count;
            AutoStager.ActivateNextStage(ap, "the landing drops what is below the parachutes before the entry");   // FORK: R4-72 (r4) -- the throttle as set now goes with the parts that come off; R4-173 (r4) -- the reason
            lastStageUT = ut;
            ap.Log.Add("staged before entry (stage " + (v.currentStage) + "), " + before + " parts before");
        }

        int DeployChutes(Autopilot ap, Vessel v)
        {
            int open = 0;
            if (!UseChutes) return 0;
            double pressureAtm = v.staticPressurekPa * PhysicsGlobals.KpaToAtmospheres;
            foreach (ModuleParachute c in Chutes(v))
            {
                if (c.deploymentState == ModuleParachute.deploymentStates.SEMIDEPLOYED || c.deploymentState == ModuleParachute.deploymentStates.DEPLOYED) { open++; continue; }
                if (c.deploymentState != ModuleParachute.deploymentStates.STOWED) continue;
                // Aiming for a spot: a parachute opened high would drag the capsule short, so wait until it is low.
                if (HasTarget && v.radarAltitude > 3500) continue;
                // Braking to a stop over the spot: keep them packed until the vessel is coming straight down.
                if (PoweredAim && AllowEngines && (powered == null || !powered.OverTheSpot) && HasUsableEngine(v)) continue;
                if (c.deploymentSafeState == ModuleParachute.deploymentSafeStates.SAFE && pressureAtm >= c.minAirPressureToOpen && v.verticalSpeed < 0)
                {
                    c.Deploy();
                    if (!chutesLogged) { chutesLogged = true; ap.Log.Add("parachutes out at " + Math.Round(v.altitude) + " m and " + Math.Round(v.srfSpeed) + " m/s"); }
                }
            }
            return open;
        }

        static string Describe(double metres) => metres >= 2000 ? Math.Round(metres / 1000.0, 1) + " km" : Math.Round(metres) + " m";

        static bool AllChutesFullyOpen(Vessel v)
        {
            bool any = false;
            foreach (ModuleParachute c in Chutes(v))
            {
                if (c.deploymentState == ModuleParachute.deploymentStates.DEPLOYED) any = true;
                else if (c.deploymentState == ModuleParachute.deploymentStates.SEMIDEPLOYED || c.deploymentState == ModuleParachute.deploymentStates.STOWED || c.deploymentState == ModuleParachute.deploymentStates.ACTIVE) return false;
            }
            return any;
        }

        /// <summary>Seconds until the orbit first comes down to an altitude, or NaN if it never does.</summary>
        public static double TimeToAltitude(Vessel v, double altitude)
        {
            Orbit o = v.orbit;
            CelestialBody body = o.referenceBody;
            if (v.altitude <= altitude) return 0;
            if (o.PeA >= altitude) return double.NaN;
            double now = Planetarium.GetUniversalTime();
            double toPe = o.timeToPe;
            if (o.eccentricity < 1 && toPe > o.period / 2 && v.verticalSpeed < 0) toPe -= o.period;   // defensive: already past apoapsis
            double lo = now, hi = now + Math.Max(1, toPe);
            for (int n = 0; n < 50; n++)
            {
                double mid = (lo + hi) / 2.0;
                if (o.getRelativePositionAtUT(mid).magnitude - body.Radius > altitude) lo = mid; else hi = mid;
            }
            return hi - now;
        }

        void SetPhysicsWarp(bool on)
        {
            if (TimeWarp.WarpMode != TimeWarp.Modes.LOW) return;
            int wanted = on ? 2 : 0;
            if (!on && !physicsWarping) return;
            if (TimeWarp.CurrentRateIndex != wanted) TimeWarp.SetRate(wanted, true, false);
            physicsWarping = on;
        }

        void StopWarp()
        {
            if (TimeWarp.CurrentRateIndex != 0)
            {
                TimeWarp.fetch.CancelAutoWarp();
                TimeWarp.SetRate(0, true, false);
            }
            physicsWarping = false;
        }

        public override JObj Detail()
        {
            Vessel v = FlightGlobals.ActiveVessel;
            if (v == null) return null;
            if (Prelude != null) return Prelude.Detail();
            return new JObj().Add("altitude_m", Math.Round(v.altitude)).Add("speed", Math.Round(v.srfSpeed, 1)).Add("vertical_speed", Math.Round(v.verticalSpeed, 1)).Add("g", Math.Round(v.geeForce, 1));
        }

        public override void OnEnd(Autopilot ap)
        {
            if (Prelude != null) { try { Prelude.Abort("landing stopped"); Prelude.OnEnd(ap); } catch { } Prelude = null; }
            if (powered != null) { try { powered.OnEnd(ap); } catch { } powered = null; }
            StopWarp();
            if (!ap.HandingOver) ap.SetThrottle(0);
            ap.Throttle = null;
            ap.Stager.Enabled = stagerWasOn;
            ap.SetAttitude(AttitudeMode.Off);
        }
    }
}
