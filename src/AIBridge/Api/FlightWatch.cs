//=====================================================================================\
// Project: KSP AI Bridge (fork)
//    Repo: ksp-ai-bridge
//    File: src/AIBridge/Api/FlightWatch.cs
// Version: 1.2.0
// Changed: 2026-12-09 06:27:10 AM PST
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// Notes:
//   cs18 (sec. 3.10): two flight events the AI was not told before.
//     no thrust   the throttle up and the engines giving nothing for 3 s of real time while
//                 the game runs: one event, with why (on rails in time warp, where nothing
//                 burns; no engine lit; every lit engine flamed out; or none of those), and
//                 not again until the throttle goes to 0 or the thrust comes back. The test
//                 bench's T1 (2026-12-03) burned nothing on rails at 10% throttle, and the AI
//                 learned it only when its wait timed out.
//     flameout    each engine that flames out, those of one frame in one event.
//   Not on the pad (an AI may set the throttle before it stages), not while the game is
//   paused. A component on the bridge's host (SequenceApi.Register), as PlanLoadWatch.
//   R4-79 (r4): heat     the hottest part passing 80% and again 95% of the temperature that
//                        destroys it, with both its temperatures and how fast it is rising: a
//                        flight event, so it ends a wait. Told again only after it has cooled
//                        below 70% (90% for the second). A probe's entry (Probe 3d, 2026-12-09)
//                        went from 18% at 70 km to 107% at 52 km in 28 s inside one wait, and
//                        the AI learned of it from the parts lost.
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
        // FORK: R4-79 (r4) -- the heat event: the level told (0 none, 1 at 80%, 2 at 95%), when it was last looked at, and a reading a second or more old for the rate
        int heatTold;
        float heatNext;
        double heatThenUT = double.NaN, heatThen, heatRate = double.NaN;
        // FORK: R4-129 (r4) -- the "airstream" event: each part's shielded flag as last seen in this entry, the parts already told of,
        // and the flips held back since the last event (told together, at most one event in 20 s of game time)
        readonly Dictionary<uint, bool> shielded = new Dictionary<uint, bool>();
        // FORK: R4-129 v2 (r4) -- each part in the wake (true: under a fifth of its skin in the flow) or out of it (over half), as last seen
        readonly Dictionary<uint, bool> inWake = new Dictionary<uint, bool>();
        readonly HashSet<uint> airTold = new HashSet<uint>();
        readonly Dictionary<string, int> airHeld = new Dictionary<string, int>();
        double airNextUT = double.NaN;
        float airNext;
        bool inEntry;

        void Update()
        {
            Vessel v = HighLogic.LoadedScene == GameScenes.FLIGHT && FlightGlobals.ready ? FlightGlobals.ActiveVessel : null;
            if (v != watched) { watched = v; noThrustFor = 0f; told = false; flamedOut.Clear(); heatTold = 0; heatThenUT = double.NaN; heatRate = double.NaN; EntryOver(); }
            if (v == null || FlightDriver.Pause || Time.timeScale <= 0f) return;
            if (!v.packed) { Heat(v); if (Time.unscaledTime >= airNext) { airNext = Time.unscaledTime + 0.25f; Airstream(v); } }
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

        /// <summary>R4-79: the "heat" event, at 80% and at 95% of what destroys the hottest part; looked at four times a second.</summary>
        void Heat(Vessel v)
        {
            if (Time.unscaledTime < heatNext || CheatOptions.IgnoreMaxTemperature) return;
            heatNext = Time.unscaledTime + 0.25f;
            double share = StructureApi.Hottest(v, out Part p);
            double ut = Planetarium.GetUniversalTime();
            // (the rate, percent a second of game time, over the last second or so; none across a quickload or a jump in time)
            if (double.IsNaN(heatThenUT) || ut < heatThenUT || ut - heatThenUT > 5.0) { heatThenUT = ut; heatThen = share; heatRate = double.NaN; }
            else if (ut - heatThenUT >= 1.0) { heatRate = (share - heatThen) * 100.0 / (ut - heatThenUT); heatThenUT = ut; heatThen = share; }
            double rate = heatRate;
            if (heatTold == 2 && share < 0.90) heatTold = 1;
            if (heatTold >= 1 && share < 0.70) heatTold = 0;
            int level = share >= 0.95 ? 2 : share >= 0.80 ? 1 : 0;
            if (level <= heatTold || p == null) return;
            heatTold = level;
            string text = "heat: '" + (p.partInfo != null ? p.partInfo.title : p.name) + "' is at " + Mathf.RoundToInt((float)(share * 100)) + "% of the temperature that destroys it ("
                + StructureApi.HeatText(p) + ")";
            if (!double.IsNaN(rate) && rate > 0.05 && share < 1.0) text += ", rising " + rate.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "% a second: about " + Mathf.CeilToInt((float)((1.0 - share) * 100.0 / rate)) + " s to go at this rate";
            else if (!double.IsNaN(rate) && rate < -0.05) text += ", falling";
            Autopilot.I.Log.Add(text + ". A part that reaches 100% is destroyed.");
        }

        void EntryOver() { shielded.Clear(); inWake.Clear(); airTold.Clear(); airHeld.Clear(); airNextUT = double.NaN; inEntry = false; }

        /// <summary>
        /// R4-129: the "airstream" event: during an entry (in the air, coming down faster than 250 m/s), a part the game moves into
        /// or out of the airstream's shadow (Part.ShieldedFromAirstream: no heating from the air flow while shielded). The first
        /// flip of each part is told at once; the next ones are held and told together, with how many, at most every 20 s of game
        /// time, so a shadow that flickers does not end every wait. Looked at four times a second, with the heat.
        /// </summary>
        void Airstream(Vessel v)
        {
            CelestialBody body = v.mainBody;
            bool entry = body != null && body.atmosphere && v.altitude < body.atmosphereDepth && !v.LandedOrSplashed && v.verticalSpeed < 0 && v.srfSpeed > 250;
            if (!entry)
            {
                // (out of the air, or slowed down: the entry is over; a pause in it, a short climb, keeps what was seen)
                if (inEntry && (body == null || !body.atmosphere || v.altitude >= body.atmosphereDepth || v.LandedOrSplashed || v.srfSpeed < 150)) EntryOver();
                return;
            }
            double ut = Planetarium.GetUniversalTime();
            var now = new List<string>();
            foreach (Part p in v.parts)
            {
                if (p == null) continue;
                string title = "'" + (p.partInfo != null ? p.partInfo.title : p.name) + "' ";
                // (a closed fairing or cargo bay: Part.ShieldedFromAirstream, set only by such a shield)
                bool s = p.ShieldedFromAirstream;
                if (!shielded.TryGetValue(p.flightID, out bool was)) shielded[p.flightID] = s;   // (first sight: the state, not a flip)
                else if (s != was)
                {
                    shielded[p.flightID] = s;
                    Flip(now, p, title + (s ? "now inside a closed fairing or bay" : "now out of its fairing or bay"));
                }
                // FORK: R4-129 v2 (r4) -- the wake of the parts ahead (a heat shield's shadow): the share of the part's skin the game
                // counts as in the flow (Part.skinExposedAreaFrac, from the drag cubes), which is what heats it by convection.
                // ShieldedFromAirstream never covers that: a 2-Jr entry read it 0 on every part while a Goo's skin jumped 17 %/s
                double frac = p.skinExposedAreaFrac;
                bool? wake = frac < 0.2 ? true : frac > 0.5 ? false : (bool?)null;   // (in between: as it was)
                if (wake == null) continue;
                if (!inWake.TryGetValue(p.flightID, out bool wasWake)) { inWake[p.flightID] = wake.Value; continue; }
                if (wake.Value == wasWake) continue;
                inWake[p.flightID] = wake.Value;
                Flip(now, p, title + (wake.Value ? "now in the wake (" : "now in the airflow (") + Mathf.RoundToInt((float)(frac * 100)) + "% of its skin exposed)");
            }
            inEntry = true;
            bool heldDue = airHeld.Count > 0 && (double.IsNaN(airNextUT) || ut >= airNextUT);
            if (now.Count == 0 && !heldDue) return;
            // (an event going out anyway takes the held flips with it)
            foreach (KeyValuePair<string, int> h in airHeld) now.Add(h.Key + " (last of " + h.Value + (h.Value == 1 ? " flip" : " flips") + " since the last airstream event)");
            airHeld.Clear();
            airNextUT = ut + 20.0;
            Autopilot.I.Log.Add("airstream: " + string.Join("; ", now.ToArray()) + ". A part's skin heats from the air flow on the share of it in the flow; a part in the wake, or in a fairing, much less.");
        }

        /// <summary>R4-129: one part's change: told at once the first time this entry, else held and counted.</summary>
        void Flip(List<string> now, Part p, string said)
        {
            if (airTold.Add(p.flightID)) now.Add(said + " (" + StructureApi.HeatText(p) + ")");
            else { airHeld.TryGetValue(said, out int n); airHeld[said] = n + 1; }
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
// 2026-12-03 - 1.0.0: First version, change set cs18: the "no thrust" event and each engine's
//                     flameout.
// 2026-12-03 - 1.1.0: From the test bench's batch 3, 4a (FAIL): on rails at 50x with the AI's hold at
//                     10%, no event, since the craft's control state reads 0 on rails. The throttle
//                     wanted is now the highest of the control state, the game's input and the
//                     AI's hold.
// 2026-12-09 - 1.2.0: R4-79 (r4): the "heat" event, the hottest part at 80% and 95% of the temperature
//                     that destroys it.
//-------------------------------------------------------------------------------------/
