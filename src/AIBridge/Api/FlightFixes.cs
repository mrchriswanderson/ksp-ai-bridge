//=====================================================================================\
// Project: KSP AI Bridge (fork)
//    Repo: ksp-ai-bridge
//    File: src/AIBridge/Api/FlightFixes.cs
// Version: 1.5.0
// Changed: 2026-12-03 09:20:25 PM PST
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// Notes:
//   Fixes to the autopilot's commands found in flight (upstream-tracking F11, F12), kept so
//   upstream's files carry only the calls. F11: a warp asked for right after a burn went at
//   4x physics warp for all of it. The game allows on-rails warp only while the craft is not
//   accelerating (TimeWarp's limit: Vessel.geeForce under TimeWarp.GThreshold) and is out of
//   the air, and the bridge's warp decided once, 3 seconds in, before the burn's g-force had
//   died away. Now the warp waits up to 3 seconds for it after a throttle cut; in 4x physics
//   warp it asks for rails again (up to three times) once the craft coasts out of the air;
//   and its note says what the game refused rails for, as measured, not "atmosphere or
//   thrust". And the control command's reply gives the throttle as set: it read the craft's
//   control state, which the game updates a frame later (0.3 after a throttle 0, Flight 12).
//   F12: dv_left read 0 for long stretches (a 4x physics warp, a descent). The game's delta-v
//   simulation (VesselDeltaV.RunCalculations) is a coroutine over several frames: it sets
//   every total to 0, then adds the stages back frame by frame, while IsReady stays true; in
//   physics warp it runs four times as often. Now the totals are read only while no
//   simulation runs (as upstream's own FlightApi.Settle waits for), and in between the last
//   whole ones are given, up to a minute old; none rather than a 0. And above the air the
//   vacuum figure is given (Flight 13: dv_total 0 on rails with 1,462 m/s left): for an
//   engine lit and drawing fuel the game's "actual" figure takes the thrust it gives now
//   (DeltaVEngineInfo.CalcThrustActual reads ModuleEngines.finalThrust), none on rails.
//   F14 (Flight 13): under thrust above the air, the 4x physics warp fallback stayed at 1x. The
//   game has two warp modes, on rails (HIGH) and physics (LOW); above the air the bridge's
//   warp leaves it on rails, and there TimeWarp.setRate checks every step above 1x against the
//   rails limits, so SetRate(3) was held at 1x too. Now the game is put in its physics mode
//   first; a warp by rate the game held at 1x goes the same way (it said "on_rails" at 1x);
//   with the throttle on and an engine lit, physics warp from the start (on rails the engines
//   do not burn: the game had allowed rails before the thrust built); and the note says how
//   fast game time ran, as measured. From Flight 14: a warp by rate puts the game's rails mode
//   back where rails are allowed (an earlier physics warp left it in physics mode), and says
//   why whenever its reply is physics warp. And a throttle just cut no longer looks like a
//   burn: the craft's control state follows a frame later.
//   F17 (Flight 14-2): two of the game's "warp to" routines at once. TimeWarp.CancelAutoWarp
//   only clears a flag that the running routine reads after its next physics step, and a
//   WarpTo asked for but not yet begun is not withdrawn at all; a WarpTo before then started a
//   second routine beside the first. The first to end cleared the warp's screen message and
//   the other failed on it (NullReferenceException in ScreenMessages.PostScreenMessage, from
//   TimeWarp.autoWarpTo). Now the last "warp to" is withdrawn and ended first (StopAutoWarp).
//   F24 (8c's flight LMP-001): a flight plan's warp step said "arrived" while the warp still
//   slowed, and the staging step after it was refused ("Cannot stage during on-rails time
//   warp") and ended the plan before the re-entry steps. The game eases its rate down after
//   the target time (TimeWarp.FixedUpdate lerps curr_rate toward the target rate; CurrentRate
//   reads curr_rate), and the bridge refuses staging while it is above 1x on rails. Now the
//   warp's reply waits until the rate is 1x and the craft is off rails (WaitWarpDown, at most
//   5 s), and a plan's staging step waits out a warp that still slows (PlanGuards).
//   FORK: cs14
//-------------------------------------------------------------------------------------/
using System;
using System.Collections;
using UnityEngine;

namespace AIBridge.Api
{
    /// <summary>Fixes to the autopilot's commands: rails after a burn and the throttle as set (F11); delta-v never read mid-simulation
    /// and the vacuum figure above the air (F12); physics warp under thrust that runs (F14); one "warp to" at a time (F17).</summary>
    public static class FlightFixes
    {
        // ------------------------------------------------------------------ F12: delta-v

        static Guid dvVessel;
        static double dvActual = double.NaN, dvVac = double.NaN;
        static float dvAt = -1000f;
        // FORK: R4-132 (r4) -- since when the game's totals have read 0 after a whole reading above 0 (-1: they do not)
        static float dvZeroSince = -1f;

        /// <summary>
        /// R4-132: a total that drops to 0 from a reading above 0 is believed only once it has stayed 0 for this many real seconds.
        /// When the craft changes (a landing deploying its legs) the game clears its totals before its simulation starts, so for a
        /// frame or so they read 0 with no simulation running: a plan's abort_if dv_left_below 100 stopped a powered landing at 106 m
        /// (940 m/s left) and the lander crashed. A real end of fuel still reads 0, this much later.
        /// </summary>
        public const float ZeroHoldS = 2f;

        /// <summary>
        /// The craft's delta-v totals (actual, vacuum) when the game last had them whole: read now if its simulation is not
        /// running, else the last whole ones for this craft if under a minute old. False when there are none. Above the air the
        /// actual figure is the vacuum one (on rails the game's actual reads 0: see Stage).
        /// </summary>
        public static bool DeltaV(Vessel v, out double actual, out double vac)
        {
            actual = vac = double.NaN;
            VesselDeltaV dv = v != null ? v.VesselDeltaV : null;
            if (dv == null || !dv.IsReady) return false;
            if (!dv.SimulationRunning)
            {
                float now = Time.realtimeSinceStartup;
                double vacNow = dv.TotalDeltaVVac, actualNow = InAir(v) ? dv.TotalDeltaVActual : vacNow;
                // FORK: R4-132 (r4) -- a sudden 0 held back for ZeroHoldS, the last whole reading given meanwhile
                bool zero = vacNow < 0.5 && actualNow < 0.5;
                if (zero && dvVessel == v.id && dvVac >= 0.5 && now - dvAt <= 60f)
                {
                    if (dvZeroSince < 0f) dvZeroSince = now;
                    if (now - dvZeroSince < ZeroHoldS) { actual = dvActual; vac = dvVac; return true; }
                }
                else if (!zero) dvZeroSince = -1f;
                dvVessel = v.id; dvVac = vacNow; dvActual = actualNow; dvAt = now;
            }
            else if (dvVessel != v.id || Time.realtimeSinceStartup - dvAt > 60f) return false;
            actual = dvActual; vac = dvVac;
            return true;
        }

        /// <summary>dv_left: the craft's actual delta-v as last whole (DeltaV), or NaN.</summary>
        public static double DvLeft(Vessel v) => DeltaV(v, out double actual, out double vac) ? actual : double.NaN;

        /// <summary>
        /// A stage's actual delta-v: the game's figure in the air, the vacuum one above it. For an engine lit and drawing fuel the game
        /// takes the thrust it gives now (DeltaVEngineInfo.CalcThrustActual: ModuleEngines.finalThrust), and on rails it gives none.
        /// </summary>
        public static double StageDv(Vessel v, DeltaVStageInfo s) => v != null && !InAir(v) ? s.deltaVinVac : s.deltaVActual;

        /// <summary>Whether the game is working the craft's delta-v out again (its stages then may be partial).</summary>
        public static bool DvSimulating(Vessel v) => v != null && v.VesselDeltaV != null && v.VesselDeltaV.SimulationRunning;

        // ------------------------------------------------------------------ F11: the throttle, rails after a burn

        /// <summary>The throttle as last set (the player's or the bridge's), not the craft's control state of the frame before.</summary>
        public static double Throttle(Vessel v)
        {
            if (FlightInputHandler.state != null) return Math.Round(FlightInputHandler.state.mainThrottle, 2);
            return v != null && v.ctrlState != null ? Math.Round(v.ctrlState.mainThrottle, 2) : double.NaN;
        }

        /// <summary>
        /// The throttle as set, for a snapshot or a watched value: the active craft's from the game's input (Throttle), any
        /// other's from its control state. On rails the control state reads 0 whatever is set, and after a step that sets
        /// the throttle it reads the frame before's (the test bench's 4a and 4e, 2026-12-03).
        /// </summary>
        public static double ThrottleSet(Vessel v)
        {
            if (v != null && v.isActiveVessel) return Throttle(v);
            return v != null && v.ctrlState != null ? Math.Round(v.ctrlState.mainThrottle, 2) : double.NaN;
        }

        static bool InAir(Vessel v) => v.mainBody != null && v.mainBody.atmosphere && v.altitude < v.mainBody.atmosphereDepth;

        static bool ThrottleOff(Vessel v) =>
            (FlightInputHandler.state == null || FlightInputHandler.state.mainThrottle <= 0.001f) && (v.ctrlState == null || v.ctrlState.mainThrottle <= 0.001f);

        /// <summary>
        /// Whether the game would now warp on rails, as far as the craft goes: in flight (not landed), out of the air, the
        /// throttle off and not accelerating (the game's own limit, TimeWarp.GThreshold).
        /// </summary>
        public static bool Coasting(Vessel v) =>
            v != null && !v.LandedOrSplashed && !InAir(v) && ThrottleOff(v) && v.geeForce < TimeWarp.GThreshold;

        /// <summary>
        /// Before a warp: right after a throttle cut the craft's g-force takes a moment to die away, and the game refuses
        /// rails until it has. Waits for it, up to the given seconds; at once when the throttle is on (thrust is wanted),
        /// on the ground or in the air.
        /// </summary>
        public static IEnumerator SettleAfterBurn(Vessel v, float seconds = 3f)
        {
            // (a throttle just cut, as by a plan's control step right before: the craft's control state follows a frame or so
            // later, and until then the craft looked still under thrust, so the warp began in physics warp; Flight 14-2)
            for (int n = 0; n < 10 && v != null && CutJustNow(v); n++) yield return null;
            if (v == null || v.packed || v.LandedOrSplashed || InAir(v) || !ThrottleOff(v)) yield break;   // (packed, on rails: its g-force is not kept up)
            float until = Time.realtimeSinceStartup + seconds;
            while (v != null && v.geeForce >= TimeWarp.GThreshold && Time.realtimeSinceStartup < until) yield return null;
        }

        /// <summary>The throttle set to 0 while the craft's control state still has it on (it follows a frame later).</summary>
        static bool CutJustNow(Vessel v) =>
            FlightInputHandler.state != null && FlightInputHandler.state.mainThrottle <= 0.001f && v.ctrlState != null && v.ctrlState.mainThrottle > 0.001f;

        /// <summary>What the game refused rails for, as measured now.</summary>
        static string Refusal(Vessel v, int askedAgain)
        {
            string why;
            if (v == null) why = "no craft in focus: the game's warp was left in its physics mode";   // FORK: R4-421 (r5); was "atmosphere or thrust"
            else if (InAir(v)) why = "in the atmosphere, below " + Math.Round(v.mainBody.atmosphereDepth / 1000.0) + " km";
            else if (!ThrottleOff(v)) why = "the throttle is at " + Math.Round(Throttle(v) * 100) + "%: thrust";
            else if (v.geeForce >= TimeWarp.GThreshold) why = "accelerating, " + Math.Round(v.geeForce, 2) + " g (the game allows rails below " + Math.Round(TimeWarp.GThreshold, 2) + " g)";
            else why = "the game's own limit here, such as a low periapsis or the ground near at this speed" + (askedAgain > 0 ? "; asked again " + askedAgain + (askedAgain == 1 ? " time" : " times") + " while coasting" : "");
            return why;
        }

        /// <summary>
        /// The warp's note when it stayed in physics warp: what the game refused rails for, and how fast game time ran on average
        /// (the first seconds, before the fallback, at 1x), so a warp the game held at 1x can no longer be called 4x.
        /// </summary>
        public static string WhyPhysics(Vessel v, int askedAgain, double gameS, double realS)
        {
            string ran = "";
            if (realS >= 2.0)
            {
                double rate = gameS / realS;
                ran = rate < 1.3 ? "; but game time ran at about 1x (" + Math.Round(gameS, 1) + " s in " + Math.Round(realS, 1) + " s): the game kept it at normal speed"
                                 : "; game time ran " + Math.Round(rate, 1) + "x real time on average";
            }
            return "on-rails warp was not allowed here (" + Refusal(v, askedAgain) + "), used 4x physics warp" + ran;
        }

        // ------------------------------------------------------------------ F14: physics warp that runs

        /// <summary>
        /// The game's physics warp at a step (3: 4x), its physics mode put on first. In its on-rails mode, where the bridge's warp
        /// leaves it above the air, TimeWarp.setRate checks every step above 1x against the rails limits, and under thrust holds it
        /// at 1x (Flight 13).
        /// </summary>
        public static void PhysicsWarp(int index)
        {
            if (TimeWarp.fetch == null) return;
            TimeWarp.fetch.setAutoWarp = false;     // (a "warp to" asked for and not yet begun: see StopAutoWarp)
            TimeWarp.fetch.CancelAutoWarp();
            if (TimeWarp.WarpMode != TimeWarp.Modes.LOW)
            {
                if (TimeWarp.CurrentRateIndex != 0) TimeWarp.SetRate(0, true, false);
                TimeWarp.fetch.Mode = TimeWarp.Modes.LOW;
            }
            int top = TimeWarp.fetch.physicsWarpRates != null ? TimeWarp.fetch.physicsWarpRates.Length - 1 : 3;
            TimeWarp.SetRate(Math.Max(0, Math.Min(index, top)), false, false);
        }

        /// <summary>
        /// Whether the craft is burning, or about to: in flight, the throttle on and an engine lit with fuel. On rails its engines do
        /// not burn, and the game may allow rails before the thrust has built (Flight 13: throttle 0.1, then rate 2, on rails, no thrust).
        /// </summary>
        public static bool Burning(Vessel v)
        {
            if (v == null || v.packed || v.LandedOrSplashed || ThrottleOff(v)) return false;
            foreach (Part p in v.parts)
                foreach (PartModule m in p.Modules)
                    if (m is ModuleEngines e && e.EngineIgnited && !e.flameout) return true;
            return false;
        }

        /// <summary>
        /// After a warp by rate that was not burning when asked (a burn goes to physics warp before, NavApi): physics warp instead
        /// (at most 4x) when the game held an on-rails step at 1x in flight (accelerating, in the air), or when the craft burns now.
        /// True when it did; the note is then WhyRate's. Burning reads a craft on rails as not burning (nothing burns there), so
        /// it cannot be the test after the game has put the craft on rails (T1, 2026-12-03).
        /// </summary>
        public static bool RateInPhysics(Vessel v, int index)
        {
            if (v == null || index <= 0 || v.LandedOrSplashed || TimeWarp.WarpMode == TimeWarp.Modes.LOW) return false;
            if (!Burning(v) && TimeWarp.CurrentRateIndex != 0) return false;
            PhysicsWarp(Math.Min(index, 3));
            return true;
        }

        /// <summary>The note after RateInPhysics: why, and the rate the game now runs at.</summary>
        public static string WhyRate(Vessel v) =>
            "on-rails warp was not allowed or would not burn here (" + Refusal(v, 0) + "), used physics warp: running at " + Math.Round(TimeWarp.CurrentRate, 1) + "x as measured now (rate_x is the step set; the game runs slower when it cannot keep up)";   // FORK: R4-170 (r4) test note (check T1)

        /// <summary>Whether the game now runs a physics warp (above 1x in its physics mode): a warp by rate's reply then says why.</summary>
        public static bool InPhysicsWarp => TimeWarp.fetch != null && TimeWarp.CurrentRateIndex > 0 && TimeWarp.WarpMode == TimeWarp.Modes.LOW;

        /// <summary>
        /// The rate set: the game's rate at its current step in its current mode (rails or physics). TimeWarp.CurrentRate eases
        /// to it over a second or so, so a reply half a second after the change read 3 for a 5x rails step, and 3 again for 1x
        /// (T1, 2026-12-03).
        /// </summary>
        public static double RateSet()
        {
            if (TimeWarp.fetch == null) return 1;
            float[] rates = TimeWarp.WarpMode == TimeWarp.Modes.HIGH ? TimeWarp.fetch.warpRates : TimeWarp.fetch.physicsWarpRates;
            int i = TimeWarp.CurrentRateIndex;
            return rates != null && i >= 0 && i < rates.Length ? rates[i] : TimeWarp.CurrentRate;
        }

        /// <summary>Waits for so many physics steps to pass, at most so long in real time (there are none while the game is paused).</summary>
        public static IEnumerator PhysicsSteps(int steps, float maxRealS)
        {
            float from = Time.fixedTime, until = Time.realtimeSinceStartup + maxRealS;
            while (Time.fixedTime < from + (steps - 0.5f) * Time.fixedDeltaTime && Time.realtimeSinceStartup < until) yield return null;
        }

        /// <summary>The warp's mode for its reply: none at 1x (upstream called that "on_rails").</summary>
        public static string ModeName() =>
            TimeWarp.CurrentRateIndex == 0 ? "none" : TimeWarp.WarpMode == TimeWarp.Modes.HIGH ? "on_rails" : "physics";

        /// <summary>The warp's note when it went on rails after a start in physics warp.</summary>
        public const string RailsAfterAll = "4x physics warp at first (the game allows rails only once the craft has stopped accelerating after a burn), then on rails";

        // ------------------------------------------------------------------ F17: one "warp to" at a time

        /// <summary>
        /// Ends the game's "warp to" before another is asked for, or before a warp by rate. TimeWarp.CancelAutoWarp only clears
        /// a flag (autoWarpEngaged), which the running routine (TimeWarp.autoWarpTo) reads after its next physics step; and a
        /// WarpTo asked for but not yet begun (TimeWarp.setAutoWarp) is not withdrawn at all. A WarpTo before then started a
        /// second routine beside the first: both ran, the first to end cleared the warp's screen message (warpMessage), and the
        /// other failed on it (Flight 14-2: NullReferenceException in ScreenMessages.PostScreenMessage, the warp 25 s short).
        /// Withdraws the one not yet begun, cancels a running one and, when there was one, waits for a physics step to pass (at
        /// most 2 s of real time: there are none while the game is paused).
        /// </summary>
        public static IEnumerator StopAutoWarp()
        {
            if (TimeWarp.fetch == null) yield break;
            TimeWarp.fetch.setAutoWarp = false;
            if (!TimeWarp.fetch.CancelAutoWarp()) yield break;
            float step = Time.fixedTime, until = Time.realtimeSinceStartup + 2f;
            while (Time.fixedTime <= step && Time.realtimeSinceStartup < until) yield return null;
        }

        /// <summary>F24: the game's warp rate still above 1x: a warp that has ended is easing down (TimeWarp.FixedUpdate lerps curr_rate).</summary>
        public static bool WarpEasing => TimeWarp.fetch != null && TimeWarp.CurrentRate > 1.01f;

        /// <summary>
        /// F24: after a warp has ended, until the game's rate is back to 1x and the craft flown is off rails, at most
        /// maxS real seconds. Staging is refused while the rate is above 1x on rails (FlightApi), and a craft on rails
        /// does not fly.
        /// </summary>
        public static IEnumerator WaitWarpDown(float maxS = 5f)
        {
            float until = Time.realtimeSinceStartup + maxS;
            while (Time.realtimeSinceStartup < until)
            {
                Vessel v = HighLogic.LoadedScene == GameScenes.FLIGHT && FlightGlobals.ready ? FlightGlobals.ActiveVessel : null;
                if (!WarpEasing && (v == null || !v.packed)) yield break;
                yield return null;
            }
        }
    }
}
//=====================================================================================\
// Change Log (oldest first; add new entries at the end)
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-02 - 1.0.0: First version, change set cs14, F11 and F12 (the science archive first,
//                     then the autopilot's fixes).
// 2026-12-02 - 1.1.0: From Flight 13's report: the vacuum delta-v above the air (StageDv, in
//                     DeltaV); F14, physics warp that runs (PhysicsWarp, Burning,
//                     RateInPhysics, WhyRate, ModeName); WhyPhysics says how fast game time ran.
// 2026-12-02 - 1.2.0: From Flights 14 and 14-2 (the cs14 warp mode fixed): StopAutoWarp (F17,
//                     two "warp to" routines at once and the game's error); InPhysicsWarp, for
//                     the warp by rate's note whenever it is physics warp; SettleAfterBurn waits
//                     for the craft's control state after a throttle cut (CutJustNow);
//                     PhysicsWarp withdraws a "warp to" not yet begun.
// 2026-12-03 - 1.3.0: From the test bench's T1 and T1b (the warp bug fixed and reviewed): a warp
//                     by rate under thrust went on rails and the burn stopped, since Burning was
//                     read after the game had put the craft on rails (NavApi now reads it before,
//                     and goes to physics warp at once). RateSet: the rate set, for the reply (the
//                     game's rate eases to it). PhysicsSteps: for the wait's snapshot after a
//                     guard's safe stop.
// 2026-12-03 - 1.4.0: From the test bench's batch 3 (4a, 4e): ThrottleSet, the throttle as set for
//                     the wait's snapshot, the watched value and the vessel's summary (on rails
//                     the craft's control state reads 0 although the AI holds 10%; after a plan's
//                     last step it read the frame before's 100%).
// 2026-12-03 - 1.5.0: F24 (test flight LMP-001): WarpEasing and WaitWarpDown, so a warp's reply
//                     waits for the game's rate to ease to 1x and the craft to come off rails.
//-------------------------------------------------------------------------------------/
