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
            // FORK: R4-368 (r4) -- never a stage that throws away an engine that could still burn: the reason is logged and kept for the program
            if (refused != null && Time.realtimeSinceStartup - refusedAt < 1f) { wantSince = -1f; return; }   // (read again once a second)
            if (Refuse(ap, v)) { wantSince = -1f; return; }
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
            !NextStageHoldsParachute(v) && NextStageHas(v, p => p.FindModuleImplementing<ModuleEngines>() is ModuleEngines e && e.stagingEnabled);   // FORK: R4-368 (r4) -- staging on

        /// <summary>Fires the next stage for a program. False when it was refused (R4-368: it would drop an engine that can still burn;
        /// the reason is in the flight log, and <see cref="WouldDropLiveEngine"/> gives it). asked: the AI's own staging (ksp_control
        /// stage, a plan's stage step), never refused: what it drops that still had propellant is only logged.</summary>
        public bool Fire(Autopilot ap, string why, bool asked = false)
        {
            wantSince = -1f;
            lastStagedAt = Time.realtimeSinceStartup;
            Vessel v = FlightGlobals.ActiveVessel;
            // FORK: R4-444 (r5) -- not when the AI itself asked for the stage: R4-221's relight is for a program or the auto-stager
            // staging for want of thrust. A plan that shut its descent engine down and then sent "control stage=true" to drop that
            // stage had the engine lit again and nothing staged (upstream of this line: every Fire went through the relight)
            if (!asked && RelightShutdown(ap, v, why)) return true;   // FORK: R4-221 (r4)
            // FORK: R4-368 v2 (r4) -- the AI's own staging went through the refusal too: "ksp_control stage" (which the refusal itself
            // advised) did nothing twice under a flamed-out Mainsail, and the AI had to decouple by hand
            if (asked)
            {
                string drops = v != null ? WouldDropLiveEngine(v) : null;
                if (drops != null) ap?.Log.Add("staged as asked (" + why + "), though " + drops.Substring(0, drops.IndexOf(';') > 0 ? drops.IndexOf(';') : drops.Length));
            }
            else if (Refuse(ap, v)) return false;   // FORK: R4-368 (r4)
            ActivateNextStage(ap, why);
            return true;
        }

        // FORK: R4-368 (r4) -- the auto-stager (and every program that stages by itself) never fires a stage that throws away an engine
        // that could still burn. An Eve capsule's service-stage Terrier, staging switched off (to be lit by hand) and not lit yet: execute_node
        // for a 0.25 m/s trim read "no engine burns and an engine waits in a later stage" (the Terrier counted as waiting) and fired the
        // decoupler above it, leaving the capsule with no engine and its periapsis out of the entry window. The AI's own staging (ksp_control stage, a
        // plan's stage step) and the programs' deliberate drops (the landing's drop before the entry) are not touched.

        // (the last refusal, logged once while it holds)
        string refused;
        int refusedStage = -1;
        float refusedAt = -100f;

        bool Refuse(Autopilot ap, Vessel v)
        {
            string no = v != null ? WouldDropLiveEngine(v) : null;
            if (no == null) { refused = null; refusedStage = -1; return false; }
            if (no != refused || v.currentStage != refusedStage)
                ap?.Log.Add("did not stage: " + no);
            refused = no;
            refusedStage = v.currentStage;
            refusedAt = Time.realtimeSinceStartup;
            return true;
        }

        /// <summary>R4-368: null when firing the next stage throws away no engine that could still burn; else what it would drop and what to do.
        /// An engine counts when it burns now, or is not dry (its propellant reachable); not when the same stage lights it (a separatron, an
        /// escape tower), nor when it has flamed out (v2: a lit engine that has flamed out, whatever its tanks still read).</summary>
        public static string WouldDropLiveEngine(Vessel v)
        {
            int next = v.currentStage - 1;
            if (next < 0) return null;
            var dropped = new HashSet<Part>();
            foreach (Part p in v.parts)
            {
                if (p.inverseStage != next) continue;
                ModuleDecouplerBase d = p.FindModuleImplementing<ModuleDecouplerBase>();
                if (d == null || d.isDecoupled || !d.stagingEnabled) continue;
                Collect(DetachRoot(p, d), dropped);
            }
            if (dropped.Count == 0) return null;
            var live = new List<Part>();
            bool unlit = false, unstaged = false;
            foreach (Part p in dropped)
            {
                bool litByNext = false, canBurn = false, isLit = false, staged = true;
                foreach (PartModule m in p.Modules)
                {
                    if (!(m is ModuleEngines e)) continue;
                    if (p.inverseStage == next && e.stagingEnabled) { litByNext = true; break; }
                    if (!e.stagingEnabled) staged = false;
                    if (e.EngineIgnited && !e.flameout) { canBurn = isLit = true; continue; }
                    // FORK: R4-368 v2 (r4) -- a lit engine that has flamed out cannot burn: a Mainsail whose Jumbo ran out of fuel with a
                    // little oxidizer left (and a trace of fuel the game cannot draw) read "has propellant (not lit)", and every booster
                    // stage on round 12 was refused; the engine's own flame-out is the game's word that it can get no more
                    if (e.EngineIgnited && e.flameout) continue;
                    if (Guidance.DryPropellant(e) == null) canBurn = true;
                }
                if (litByNext || !canBurn) continue;
                live.Add(p);
                unlit |= !isLit;
                unstaged |= !staged;
            }
            if (live.Count == 0) return null;
            return "stage " + next + " would throw away " + Titles(live) + ", which " + (live.Count == 1 ? "has" : "have") + " propellant"
                + (unlit ? (unstaged ? " (not lit; staging is switched off on it, so only ksp_part_action do=\"Activate Engine\" lights it)" : " (not lit)") : "")
                + "; stage by hand (ksp_control stage) if it is meant to go";
        }

        /// <summary>R4-424: null when firing the next stage throws away no engine that is pushing now; else their names. Narrower than
        /// <see cref="WouldDropLiveEngine"/>: only an engine lit, not flamed out and giving thrust at this moment, and not one the same
        /// stage lights. A stage fired by hand under such an engine lets go of a burning booster beside the craft.</summary>
        public static string WouldDropBurningEngine(Vessel v)
        {
            if (v == null) return null;
            int next = v.currentStage - 1;
            if (next < 0) return null;
            var dropped = new HashSet<Part>();
            foreach (Part p in v.parts)
            {
                if (p.inverseStage != next) continue;
                ModuleDecouplerBase d = p.FindModuleImplementing<ModuleDecouplerBase>();
                if (d == null || d.isDecoupled || !d.stagingEnabled) continue;
                Collect(DetachRoot(p, d), dropped);
            }
            if (dropped.Count == 0) return null;
            var burning = new List<Part>();
            foreach (Part p in dropped)
            {
                foreach (PartModule m in p.Modules)
                {
                    if (!(m is ModuleEngines e)) continue;
                    if (p.inverseStage == next && e.stagingEnabled) break;   // (lit by this very stage: a separatron, an escape tower)
                    if (e.EngineIgnited && !e.flameout && e.finalThrust > 0.5f) { burning.Add(p); break; }
                }
            }
            return burning.Count == 0 ? null : Titles(burning);
        }

        // (the part that leaves with what hangs below it: the side away from the decoupler's own parent, or the decoupler itself)
        static Part DetachRoot(Part p, ModuleDecouplerBase d)
        {
            AttachNode node = d.ExplosiveNode;
            return node != null && node.attachedPart != null && node.attachedPart != p.parent ? node.attachedPart : p;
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
                ModuleEngines en = p.FindModuleImplementing<ModuleEngines>();
                bool engine = en != null && en.stagingEnabled;   // FORK: R4-368 (r4) -- an engine with staging switched off is not lit by the stage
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
                // FORK: R4-368 (r4) -- only an engine a stage will light (staging switched on); upstream: any engine not lit
                if (e != null && !e.EngineIgnited && e.stagingEnabled) { engineWaiting = true; break; }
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
                Collect(DetachRoot(p, d), dropped);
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
