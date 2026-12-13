using System;
using System.Collections.Generic;
using KSP.UI.Screens;
using UnityEngine;

namespace AIBridge.Pilot
{
    /// <summary>
    /// Fires the next stage when the current one is spent: either every running engine has flamed out,
    /// or the boosters that the next stage would drop have burned dry.
    /// </summary>
    public sealed class AutoStager
    {
        public bool Enabled;
        /// <summary>Never fire a stage numbered below this (0 = no limit).</summary>
        public int StopAtStage;
        public float DelayBefore = 0.4f, DelayAfter = 1.0f;

        float lastStagedAt = -100f;
        float wantSince = -1f;

        public double SecondsSinceStaging => Time.realtimeSinceStartup - lastStagedAt;

        public void Tick(Autopilot ap, Vessel v)
        {
            if (!Enabled || v == null || v.packed) return;
            if (StageManager.Instance == null || !StageManager.CanSeparate) return;
            int current = v.currentStage;
            if (current <= 0 || current - 1 < StopAtStage) return;
            if (Time.realtimeSinceStartup - lastStagedAt < DelayAfter) return;

            if (!ShouldStage(v, current, out string reason)) { wantSince = -1f; return; }
            if (wantSince < 0f) { wantSince = Time.realtimeSinceStartup; return; }
            // In thick air give the pilot a moment longer to line up with the airflow before dropping anything.
            float delay = v.dynamicPressurekPa > 3.0 ? Mathf.Max(DelayBefore, 0.8f) : DelayBefore;
            if (Time.realtimeSinceStartup - wantSince < delay) return;
            Fire(ap, "auto-stage, " + reason);   // FORK: R4-173 (r4) -- the reason kept (was "auto-stage", and dropped)
        }

        // FORK: R4-173 (r4) -- the reason of the bridge's last staging, for the game's staging event in the same frame or the next
        static string lastWhy;
        static int lastWhyFrame = -100;

        /// <summary>R4-173: why the bridge fired the stage the game reports now, or null when the bridge did not.</summary>
        public static string WhyNow() => Time.frameCount - lastWhyFrame <= 2 ? lastWhy : null;

        /// <summary>True from the moment a staging is decided until it has happened.</summary>
        public bool Pending => Enabled && wantSince >= 0f;

        /// <summary>Seconds until the first running engine runs dry at its present burn rate.</summary>
        public static double TimeToBurnout(Vessel v)
        {
            double best = double.PositiveInfinity;
            double dt = Mathf.Max(TimeWarp.fixedDeltaTime, 0.001f);
            foreach (Part p in v.parts)
            {
                foreach (PartModule m in p.Modules)
                {
                    if (!(m is ModuleEngines e) || !e.EngineIgnited || e.flameout) continue;
                    foreach (Propellant pr in e.propellants)
                    {
                        if (pr.ignoreForIsp || pr.currentRequirement <= 1e-9) continue;
                        best = System.Math.Min(best, pr.totalResourceAvailable / (pr.currentRequirement / dt));
                    }
                }
            }
            return best;
        }

        // FORK: R4-56 (r4) -- what the next stage holds, for the programs that stage by themselves (ascent, execute_node)
        static bool NextStageHas(Vessel v, Func<Part, bool> holds)
        {
            int next = v.currentStage - 1;
            if (next < 0) return false;
            foreach (Part p in v.parts) if (p.inverseStage == next && holds(p)) return true;
            return false;
        }

        /// <summary>R4-56: the next stage holds a parachute (never fired by a program: the pilot's or the AI's to fire).</summary>
        public static bool NextStageHoldsParachute(Vessel v) => NextStageHas(v, p => p.FindModuleImplementing<ModuleParachute>() != null);

        /// <summary>R4-56: the next stage releases launch clamps.</summary>
        public static bool NextStageReleasesClamps(Vessel v) => NextStageHas(v, p => p.FindModuleImplementing<LaunchClamp>() != null);

        /// <summary>R4-53, shared by R4-56: the next stage lights an engine and holds no parachute.</summary>
        public static bool NextStageLightsEngine(Vessel v) =>
            !NextStageHoldsParachute(v) && NextStageHas(v, p => p.FindModuleImplementing<ModuleEngines>() != null);

        public void Fire(Autopilot ap, string why)
        {
            wantSince = -1f;
            lastStagedAt = Time.realtimeSinceStartup;
            if (RelightShutdown(ap, FlightGlobals.ActiveVessel, why)) return;   // FORK: R4-221 (r4)
            ActivateNextStage(ap, why);
        }

        // FORK: R4-221 (r4) -- an engine of a stage already fired that is off (shut down by hand: ksp_part_action "Shutdown Engine") is lit
        // again before a program or the auto-stager stages for want of thrust: the ascent took that stage for spent and dropped it, with its
        // decoupler and the Terrier above, on the pad (test-14). Once per engine in 30 s, and not a dry one, so an engine that does not
        // light lets the staging go ahead the next time. The AI's own staging (ksp_control stage, a plan's stage step) is not touched.
        readonly Dictionary<uint, float> relitAt = new Dictionary<uint, float>();

        bool RelightShutdown(Autopilot ap, Vessel v, string why)
        {
            if (v == null) return false;
            float now = Time.realtimeSinceStartup;
            var names = new List<string>();
            foreach (Part p in v.parts)
            {
                if (p.inverseStage < v.currentStage) continue;   // (its stage not fired yet)
                foreach (PartModule m in p.Modules)
                {
                    if (!(m is ModuleEngines e) || e.EngineIgnited || !e.isEnabled || !e.allowRestart) continue;
                    if (relitAt.TryGetValue(p.flightID, out float at) && now - at < 30f) continue;
                    if (Guidance.DryPropellant(e) != null) continue;
                    relitAt[p.flightID] = now;
                    try { e.Activate(); names.Add(p.partInfo != null ? p.partInfo.title : p.name); }
                    catch (Exception ex) { BridgeHost.LogWarn("relight " + p.name + ": " + ex.Message); }
                }
            }
            if (names.Count == 0) return false;
            ap?.Log.Add("lit again instead of staging (" + why + "): " + string.Join(", ", names.ToArray()) + ", in a stage already fired, had been shut down");
            return true;
        }

        /// <summary>FORK: R4-72 (r4) -- every stage the bridge fires goes through here: the throttle as set now is written into
        /// the craft's control state first. The game copies that state into each part that comes off (Part.decouple) and
        /// takes a new throttle into it only on the next frame, so "throttle 0" and "stage" as two flight-plan steps in one
        /// frame dropped a Swivel still at 20 %: it kept burning behind the probe and pushed it (periapsis +35 to -250 km in a
        /// minute), and the warp after it ran into the atmosphere. (R4-48 did this only for a throttle given with stage.)</summary>
        public static void ActivateNextStage(Autopilot ap, string why = null)
        {
            lastWhy = string.IsNullOrEmpty(why) ? (ap != null && ap.Program != null ? ap.Program.Name : "a bridge command") : why;   // FORK: R4-173 (r4)
            lastWhyFrame = Time.frameCount;
            Vessel v = FlightGlobals.ActiveVessel;
            if (v != null && v.ctrlState != null)
            {
                float t = v.ctrlState.mainThrottle;
                if (ap != null && ap.Throttle.HasValue) t = (float)ap.Throttle.Value;
                else if (FlightInputHandler.state != null) t = FlightInputHandler.state.mainThrottle;
                v.ctrlState.mainThrottle = t;
                // The engines too: each keeps its own requested throttle, which a part with no control (a dropped stage)
                // never updates again. A test of the first fix: control state 0, the dropped Swivel still at
                // 43 kN (its 20 %). Throttle 0: the engine's current throttle goes to 0 at once (no burn on the way off).
                foreach (Part p in v.parts)
                    foreach (PartModule m in p.Modules)
                    {
                        if (!(m is ModuleEngines e) || e.throttleLocked || e.independentThrottle) continue;
                        e.requestedThrottle = t;
                        if (t <= 0f) e.currentThrottle = 0f;
                    }
            }
            StageManager.ActivateNextStage();
        }

        static bool ShouldStage(Vessel v, int current, out string reason)
        {
            reason = null;
            var burning = new List<Part>();
            var spent = new List<Part>();
            foreach (Part p in v.parts)
            {
                foreach (PartModule m in p.Modules)
                {
                    if (!(m is ModuleEngines e) || !e.EngineIgnited) continue;
                    if (e.flameout) spent.Add(p); else burning.Add(p);
                    break;
                }
            }

            var next = new List<Part>();
            bool nextHasEngine = false, nextHasSeparator = false;
            foreach (Part p in v.parts)
            {
                if (p.inverseStage != current - 1) continue;
                // FORK: R4-53 (r4) -- a stage holding a parachute is never auto-staged, whatever else it holds: it is the pilot's
                // (or the AI's) to fire at a safe speed
                if (p.FindModuleImplementing<ModuleParachute>() != null) return false;
                bool engine = p.FindModuleImplementing<ModuleEngines>() != null;
                bool separator = p.FindModuleImplementing<ModuleDecouplerBase>() != null || p.FindModuleImplementing<LaunchClamp>() != null;
                if (!engine && !separator) continue;
                next.Add(p);
                nextHasEngine |= engine;
                nextHasSeparator |= separator;
            }
            // A stage holding only parachutes or fairings is left for the pilot (or the AI) to trigger deliberately.
            if (!nextHasEngine && !nextHasSeparator) return false;

            // Staging only helps while some engine is still waiting to be lit; otherwise it just throws hardware away.
            bool engineWaiting = false;
            foreach (Part p in v.parts)
            {
                if (p.inverseStage >= current) continue;
                ModuleEngines e = p.FindModuleImplementing<ModuleEngines>();
                if (e != null && !e.EngineIgnited) { engineWaiting = true; break; }
            }
            // FORK: R4-85 (r4) -- with nothing burning, staging only helps to light a waiting engine (as upstream); but dry boosters
            // beside a burning core are dead weight whether or not an engine waits: a Swivel core with two Hammers under a probe
            // with no engine of its own carried the empty boosters to burnout (periapsis -121 km). Upstream: no staging at all
            // unless an engine was waiting to be lit.
            if (burning.Count == 0)
            {
                if (engineWaiting) reason = spent.Count > 0 ? "every lit engine has flamed out (" + Titles(spent) + ") and an engine waits in a later stage" : "no engine burns and an engine waits in a later stage";
                return engineWaiting;
            }
            if (spent.Count == 0 || !nextHasSeparator) return false;

            // Some engines are dry while others still burn: stage only if the next stage drops dry ones and no live ones.
            var dropped = new HashSet<Part>();
            foreach (Part p in next)
            {
                ModuleDecouplerBase d = p.FindModuleImplementing<ModuleDecouplerBase>();
                if (d == null) continue;
                Part detachRoot = p;
                AttachNode node = d.ExplosiveNode;
                if (node != null && node.attachedPart != null && node.attachedPart != p.parent) detachRoot = node.attachedPart;
                Collect(detachRoot, dropped);
            }
            bool dropsSpent = false;
            foreach (Part p in spent) if (dropped.Contains(p)) { dropsSpent = true; break; }
            if (!dropsSpent) return false;
            foreach (Part p in burning) if (dropped.Contains(p)) return false;
            var dry = new List<Part>();
            foreach (Part p in spent) if (dropped.Contains(p)) dry.Add(p);
            reason = "the next stage drops engines that have flamed out (" + Titles(dry) + ") while " + burning.Count + " still burn" + (burning.Count == 1 ? "s" : "");
            return true;
        }

        // FORK: R4-173 (r4) -- "LV-T45 x2, RT-10" for a reason
        static string Titles(List<Part> parts)
        {
            var counts = new Dictionary<string, int>();
            var order = new List<string>();
            foreach (Part p in parts)
            {
                string t = p.partInfo != null ? p.partInfo.title : p.name;
                if (!counts.ContainsKey(t)) { counts[t] = 0; order.Add(t); }
                counts[t]++;
            }
            var bits = new List<string>();
            foreach (string t in order) bits.Add(counts[t] > 1 ? t + " x" + counts[t] : t);
            return string.Join(", ", bits.ToArray());
        }

        static void Collect(Part root, HashSet<Part> into)
        {
            if (!into.Add(root)) return;
            foreach (Part c in root.children) Collect(c, into);
        }
    }
}
