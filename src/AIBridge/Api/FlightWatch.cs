//=====================================================================================\
// Project: KSP AI Bridge (fork)
//    Repo: ksp-ai-bridge
//    File: src/AIBridge/Api/FlightWatch.cs
// Version: 1.1.0
// Changed: 2026-12-03 11:08:38 AM PST
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// Notes:
//   cs18 (CustomCodeDoc/change-sets/cs18-alerts-and-guards.md sec. 3.10; Chris, form
//   Mac-1203-1051, answer 1: "yes"): two flight events the AI was not told before.
//     no thrust   the throttle up and the engines giving nothing for 3 s of real time while
//                 the game runs: one event, with why (on rails in time warp, where nothing
//                 burns; no engine lit; every lit engine flamed out; or none of those), and
//                 not again until the throttle goes to 0 or the thrust comes back. The test
//                 bench's T1 (2026-12-03) burned nothing on rails at 10% throttle, and the AI
//                 learned it only when its wait timed out.
//     flameout    each engine that flames out, those of one frame in one event.
//   Not on the pad (an AI may set the throttle before it stages), not while the game is
//   paused. A component on the bridge's host (SequenceApi.Register), as PlanLoadWatch.
//-------------------------------------------------------------------------------------/
using System.Collections.Generic;
using AIBridge.Pilot;
using UnityEngine;

namespace AIBridge.Api
{
    /// <summary>cs18: the "no thrust" event and each engine's flameout, as flight events.</summary>
    public sealed class FlightWatch : MonoBehaviour
    {
        /// <summary>Real seconds of throttle with no thrust before the event.</summary>
        public const float NoThrustAfterS = 3f;

        Vessel watched;
        float noThrustFor;
        bool told;
        readonly HashSet<string> flamedOut = new HashSet<string>();   // (a part with two engine modules, a multi-mode engine, has a key for each)

        void Update()
        {
            Vessel v = HighLogic.LoadedScene == GameScenes.FLIGHT && FlightGlobals.ready ? FlightGlobals.ActiveVessel : null;
            if (v != watched) { watched = v; noThrustFor = 0f; told = false; flamedOut.Clear(); }
            if (v == null || FlightDriver.Pause || Time.timeScale <= 0f) return;
            if (v.situation == Vessel.Situations.PRELAUNCH) { noThrustFor = 0f; told = false; return; }
            if (!v.packed) Flameouts(v);
            float throttle = ThrottleWanted(v);
            double thrust = v.packed ? 0 : Thrust(v);
            if (throttle <= 0.001f || thrust > 0.01) { noThrustFor = 0f; told = false; return; }
            noThrustFor += Mathf.Min(Time.unscaledDeltaTime, 0.5f);
            if (told || noThrustFor < NoThrustAfterS) return;
            told = true;
            Autopilot.I.Log.Add("no thrust: the throttle is at " + Mathf.RoundToInt(throttle * 100f) + "% and the engines have given 0 kN for "
                + Mathf.RoundToInt(noThrustFor) + " s: " + Why(v));
        }

        /// <summary>
        /// The highest of the craft's control state, the game's input (the active craft) and the AI's throttle hold (its
        /// craft). On rails the control state reads 0 whatever is set: T1's case, missed by 1.0.0 (the test bench's 4a).
        /// </summary>
        static float ThrottleWanted(Vessel v)
        {
            float t = v.ctrlState != null ? v.ctrlState.mainThrottle : 0f;
            if (v.isActiveVessel && FlightInputHandler.state != null) t = Mathf.Max(t, FlightInputHandler.state.mainThrottle);
            Autopilot ap = Autopilot.I;
            if (ap != null && ap.Vessel == v && ap.Throttle.HasValue) t = Mathf.Max(t, (float)ap.Throttle.Value);
            return t;
        }

        static double Thrust(Vessel v)
        {
            double sum = 0;
            foreach (Part p in v.parts)
                foreach (PartModule m in p.Modules)
                    if (m is ModuleEngines e && e.EngineIgnited && !e.flameout) sum += e.finalThrust;
            return sum;
        }

        static string Why(Vessel v)
        {
            if (v.packed)
                return "on rails" + (TimeWarp.CurrentRateIndex > 0 ? " in time warp at " + Mathf.RoundToInt(TimeWarp.CurrentRate) + "x" : "") + ", where nothing burns (end the warp, or warp by seconds or ut, which use physics warp under thrust)";
            int lit = 0, out_ = 0;
            foreach (Part p in v.parts)
                foreach (PartModule m in p.Modules)
                    if (m is ModuleEngines e && e.EngineIgnited) { lit++; if (e.flameout) out_++; }
            if (lit == 0) return "no engine is lit (stage, or activate one)";
            if (out_ == lit) return "every lit engine has flamed out (no propellant reaches it)";
            return "the lit engines give none (a thrust limiter at 0, or an engine shut down)";
        }

        void Flameouts(Vessel v)
        {
            List<string> now = null;
            foreach (Part p in v.parts)
                foreach (PartModule m in p.Modules)
                {
                    if (!(m is ModuleEngines e)) continue;
                    string key = p.flightID + "/" + e.engineID;
                    if (e.EngineIgnited && e.flameout)
                    {
                        if (flamedOut.Add(key)) (now ?? (now = new List<string>())).Add(p.partInfo != null ? p.partInfo.title : p.name);
                    }
                    else flamedOut.Remove(key);
                }
            if (now != null) Autopilot.I.Log.Add("flameout: " + string.Join(", ", now.ToArray()));
        }
    }
}
//=====================================================================================\
// Change Log (oldest first; add new entries at the end)
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-03 - 1.0.0: First version, change set cs18 (Chris, form Mac-1203-1051, answer 1:
//                     "yes"): the "no thrust" event and each engine's flameout.
// 2026-12-03 - 1.1.0: From the test bench's batch 3, 4a (FAIL): on rails at 50x with the AI's hold at
//                     10%, no event, since the craft's control state reads 0 on rails. The throttle
//                     wanted is now the highest of the control state, the game's input and the
//                     AI's hold.
//-------------------------------------------------------------------------------------/
