using System;
using System.Collections;
using System.Collections.Generic;
using AIBridge.Pilot;
using UnityEngine;

namespace AIBridge.Api
{
    /// <summary>
    /// Flight plans: a list of commands the game carries out by itself, one after another, waiting for each
    /// autopilot program to finish before starting the next. A whole mission leg ("launch, reach orbit,
    /// transfer to the Mun, capture") becomes one request, so nothing depends on how long a single
    /// request from the AI is allowed to stay open.
    /// </summary>
    public static class SequenceApi
    {
        sealed class Step
        {
            public string Do;
            public Args Params;
            public Args Until;
            public float TimeoutS;
            public bool Optional;
            public string State = "pending";
            public string Note = "";
            // FORK: cs18 -- C: checked once before the step; every frame while it runs
            public Args Require, AbortIf;
            // FORK: R4-99, R4-171 (r4) -- the until's and the abort_if's for_s; the until checked in the physics step too while the step
            // waits for it (Awaiting), and latched there (UntilMet)
            public Hold UntilHold = new Hold(0), AbortHold = new Hold(0);
            public volatile bool Awaiting;
            public string UntilMet;
            // FORK: R4-253 (r4) -- a wait step's expire_if: when it holds, the plan ends done and nothing is stopped (latched in
            // the physics step as the until is, ExpireMet)
            public Args ExpireIf;
            public Hold ExpireHold = new Hold(0);
            public string ExpireMet;
        }

        sealed class Plan
        {
            public int Id;
            public string Name;
            public readonly List<Step> Steps = new List<Step>();
            public int Index;
            public string State = "running";
            public string Error;
            public bool AbortRequested;
            public float StartedReal;
            public double StartedUT;
            // FORK: cs18 -- C: the plan's own abort_if, and what fired with what was done; F06: why a load ended it
            public Args AbortIf;
            public Hold AbortHold = new Hold(0);   // FORK: R4-99 (r4)
            public string Tripped, EndedBy;
            // FORK: cs18 -- F25: the craft the plan flies
            public PlanCraft Craft;
            // FORK: R4-253 (r4) -- where and why an expire_if ended the plan; an abort with keep_program leaves the program running
            public string Expired;
            public bool KeepProgram;
        }

        static BridgeHost host;
        static Plan current;
        static int nextId = 1;
        // FORK: cs18 -- C: require and abort_if are the plan's, not the command's
        static readonly HashSet<string> reserved = new HashSet<string> { "do", "until", "timeout_s", "optional", "require", "abort_if", "expire_if" };   // FORK: R4-253 (r4) -- expire_if
        static readonly HashSet<string> forbidden = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "sequence_start", "sequence_abort", "quit" };

        public static bool Running => current != null && current.State == "running";

        public static void Register(BridgeHost h)
        {
            host = h;
            // FORK: cs18 -- C: require and abort_if in the description; F06: the load watch on the host; sec. 3.10: the flight watch, "no thrust" and flameouts
            // FORK: R4-253 (r4) -- expire_if on a wait step; keep_program on an abort
            Rpc.Sync("sequence_start", "Run a flight plan: a list of steps carried out in order inside the game. params: {name, abort_if, steps:[{do, ...params, require, until, abort_if, expire_if (wait steps), timeout_s, optional}]}", Start);
            if (h.GetComponent<PlanLoadWatch>() == null) h.gameObject.AddComponent<PlanLoadWatch>();
            if (h.GetComponent<FlightWatch>() == null) h.gameObject.AddComponent<FlightWatch>();
            // FORK: cs61 -- all: every step; otherwise a window once a plan is long
            Rpc.Sync("sequence_status", "Progress of the current or last flight plan. params: {all: bool (every step; by default a plan of more than " + StatusWindowAbove + " steps shows the counts, the last finished steps, the current one and the next ones)}", a => Status(a.Bool("all", false))).AlwaysAllowed = true;
            Rpc.Sync("sequence_abort", "Stop the running flight plan and the running autopilot program (the throttle to 0, the holds let go), whoever started it. params: {keep_program: bool (end the plan only: the program, throttle and holds stay as they are)}", Abort);
        }

        // FORK: cs61 -- 2026-12-07: 600 steps, for building and refining long programs
        public const int MaxSteps = 600;
        const int StatusWindowAbove = 40, StatusLastDone = 5, StatusNext = 10;

        static object Start(Args a)
        {
            if (Running) throw new ApiException("A flight plan is already running (step " + (current.Index + 1) + " of " + current.Steps.Count + ": " + current.Steps[current.Index].Do + "). Abort it first or wait for it.");
            List<object> raw = a.List("steps");
            if (raw == null || raw.Count == 0) throw new ApiException("Give 'steps': a list like [{\"do\": \"ascent\", \"altitude_km\": 80}, {\"do\": \"plan\", \"maneuver\": \"circularize\"}, {\"do\": \"execute_node\"}].");
            // FORK: cs61 -- upstream: at most 60 steps, no count given
            if (raw.Count > MaxSteps) throw new ApiException("A flight plan can have at most " + MaxSteps + " steps; this one has " + raw.Count + ". Split it into plans run one after another (start the next after sequence_done), or shorten repeated abort branches.");

            var plan = new Plan { Id = nextId++, Name = a.Str("name", "flight plan") };
            // FORK: cs18 -- C: the plan's abort_if
            plan.AbortIf = PlanGuards.Read(a, "abort_if", "the plan", out double planHoldS);
            plan.AbortHold = new Hold(planHoldS);   // FORK: R4-99 (r4)
            // FORK: R4-54 (r4) -- a plan whose own abort_if already holds is refused here (it failed at step 1 a moment later)
            string holdsNow = PlanGuards.Tripped(plan.AbortIf, null, PlanGuards.Flown());
            if (holdsNow != null) throw new ApiException("Not started: " + holdsNow + " holds already, before step 1. abort_if is \"any of\": conditions that must hold together go in \"all\": {...} (\"body\" beside conditions on the flight qualifies them).");
            var anyOf = new List<string>();   // FORK: R4-198 (r4)
            for (int n = 0; n < raw.Count; n++)
            {
                var s = new Args(raw[n]);
                string what = s.Str("do");
                if (string.IsNullOrEmpty(what)) throw new ApiException("steps[" + n + "] needs \"do\": the command to run (any bridge command, or \"wait\").");
                if (forbidden.Contains(what)) throw new ApiException("steps[" + n + "]: '" + what + "' cannot be used inside a flight plan.");
                if (what != "wait" && Rpc.Find(what) == null) throw new ApiException("steps[" + n + "]: unknown command '" + what + "'. Use the command names listed by 'help' (e.g. launch, ascent, set_target, plan, execute_node, warp, land, quicksave, control, attitude, part_do, science_run, wait).");
                var p = new Dictionary<string, object>();
                foreach (KeyValuePair<string, object> kv in s.Map) if (!reserved.Contains(kv.Key)) p[kv.Key] = kv.Value;
                // FORK: R4-316 (r4) -- a step's argument its command does not read is refused at load, not when the step runs in flight
                string unknownArgs = what == "wait" ? null : Rpc.Unknown(Rpc.Find(what), new Args(p));
                if (unknownArgs != null) throw new ApiException("steps[" + n + "]: " + unknownArgs);
                var step = new Step { Do = what, Params = new Args(p), Until = s.Obj("until"), Optional = s.Bool("optional", false) };
                // FORK: cs18 -- F26: as short as 0.1 s, a timed burn: 1.46 s ran 4.9 s; upstream: at least 5
                step.TimeoutS = (float)OrbitMath.Clamp(s.Num("timeout_s", 1800), 0.1, 6 * 3600);
                if (what == "wait" && step.Until == null && !s.Has("timeout_s")) throw new ApiException("steps[" + n + "]: a wait step needs \"until\": {...} conditions (or timeout_s for a plain pause).");
                // FORK: R4-223 (r4) -- a wait reads only its until: keys beside it (a top-level "all" holding the conditions) were dropped
                // without a word, and the step ran as a plain pause to its timeout_s (a capsule's chute step waited on while it fell; the
                // chutes were staged by hand at 154 m/s and 2.1 km). Refused here, naming them; an empty until too (nothing to wait for)
                var ignored = what == "wait" ? new List<string>(p.Keys).FindAll(k => k != "note" && k != "comment" && k != "label" && k != "why") : null;   // (words for the reader pass)
                if (ignored != null && ignored.Count > 0)
                    throw new ApiException("steps[" + n + "]: a wait step reads its conditions only under \"until\": {...}; " + string.Join(", ", ignored.ConvertAll(k => "\"" + k + "\"").ToArray())
                        + " beside it would be ignored and the step would only pause for timeout_s. Put the conditions under until: it ends at any one of them, and conditions that must hold together go in \"all\": {...} inside it, e.g. {\"do\": \"wait\", \"until\": {\"all\": {...}}, \"timeout_s\": 600}.");
                if (what == "wait" && step.Until != null && step.Until.Map.Count == 0)
                    throw new ApiException("steps[" + n + "]: this wait step's \"until\" is empty: give the conditions to wait for (or leave until out and give timeout_s for a plain pause).");
                // FORK: R4-171 (r4) -- for_s taken out of the until
                if (step.Until != null) { step.Until = Hold.Split(step.Until, out double untilHoldS); step.UntilHold = new Hold(untilHoldS); }
                if (step.Until != null) NavApi.CheckConditions(step.Until);
                string either = AnyOf(step.Until);   // FORK: R4-198 (r4)
                if (either != null) anyOf.Add((n + 1) + " (" + either + ")");
                // FORK: cs18 -- C: the step's require and abort_if
                step.Require = PlanGuards.Read(s, "require", "steps[" + n + "]");
                step.AbortIf = PlanGuards.Read(s, "abort_if", "steps[" + n + "]", out double stepHoldS);
                step.AbortHold = new Hold(stepHoldS);   // FORK: R4-99 (r4)
                // FORK: R4-253 (r4) -- a watcher's wait beside a running program (an ascent) had no quiet end: a require that failed
                // after the guarded part of the climb was the safe stop, and it stopped the ascent (cut at 53 km). expire_if, on a wait step
                step.ExpireIf = PlanGuards.Read(s, "expire_if", "steps[" + n + "]", out double expireHoldS);
                if (step.ExpireIf != null && what != "wait")
                    throw new ApiException("steps[" + n + "]: expire_if is read on a wait step only: when it holds, the plan ends as done, the steps after it are skipped and nothing is stopped. Put the command after a wait that has the expire_if, or use abort_if (the safe stop).");
                step.ExpireHold = new Hold(expireHoldS);
                // FORK: cs27 -- a step LunaMultiplayer does not support refuses the plan before it starts
                string notInMultiplayer = what == "wait" ? null : Multiplayer.Refusal(what, step.Params);
                if (notInMultiplayer != null) throw new ApiException("steps[" + n + "]: " + notInMultiplayer);
                plan.Steps.Add(step);
            }
            plan.StartedReal = Time.realtimeSinceStartup;
            plan.StartedUT = Planetarium.fetch != null ? Planetarium.GetUniversalTime() : 0;
            // FORK: cs18 -- F25: the craft flown when the plan starts, none outside a flight
            plan.Craft = new PlanCraft(PlanGuards.Flown());
            current = plan;
            host.Note("flight plan '" + plan.Name + "' started (" + plan.Steps.Count + " steps)");
            var programBefore = Autopilot.I.Program;   // FORK: R4-115 (r4) -- read before the plan's first step can replace it
            string programBeforeText = programBefore != null ? programBefore.Name + " (" + programBefore.Phase + ")" : null;
            host.RunBackground(Run(plan), "flight plan");
            JObj reply = Status();
            // FORK: R4-115 (r4) -- a program already running (a landing) goes on beside the plan: said, since it is not stopped
            if (programBeforeText != null)
                reply.Add("program_note", programBeforeText + " was running and is not stopped by the plan: a wait step can wait for it (until program_done), the plan's first step that starts a program replaces it, ksp_autopilot action=abort stops it.");
            // FORK: R4-198 (r4) -- said at the start: a hop's brake fired at take-off, its wait {height_above_ground_below 2500,
            // vertical_speed_below -10} ending on the height (the craft stood on the ground)
            if (anyOf.Count > 0)
                reply.Add("until_note", "An until of several conditions ends on the FIRST that holds: step " + string.Join("; ", anyOf.GetRange(0, Math.Min(anyOf.Count, 5)).ToArray()) +
                    (anyOf.Count > 5 ? "; and " + (anyOf.Count - 5) + " more steps" : "") + ". Conditions that must hold together go in \"all\": {...}.");
            // FORK: R4-253 (r4) -- a first step's expire_if that already holds ends the plan at once, said here (nothing is done)
            string expiresNow = plan.Steps[0].ExpireIf != null ? NavApi.Met(plan.Steps[0].ExpireIf, PlanGuards.Flown()) : null;
            if (expiresNow != null)
                reply.Add("expire_note", "Step 1's expire_if holds already (" + expiresNow + "): the plan ends at once as done and its later steps are skipped" + (plan.Steps[0].ExpireHold.ForS > 0 ? " once it has held " + plan.Steps[0].ExpireHold.ForS + " s" : "") + ".");
            return reply;
        }

        /// <summary>FORK: R4-198 (r4) -- an until's conditions when there are several ("a or b"), else null. "body" beside conditions on the
        /// flight qualifies them and is not one of its own (Conditions.BodyQualifies); an "all" group counts as one.</summary>
        static string AnyOf(Args until)
        {
            if (until == null) return null;
            bool qualifies = Conditions.BodyQualifies(until, out Args _, out Args _);
            var keys = new List<string>();
            foreach (string key in until.Map.Keys)
                if (!(qualifies && key == "body")) keys.Add(key == "all" ? "all {...}" : key);
            return keys.Count < 2 ? null : string.Join(" or ", keys.ToArray());
        }

        static object Abort(Args a)
        {
            // FORK: R4-274 (r4) -- no plan running: abort still stops a bare program (a ksp_land went on and burned its node); upstream: an error
            if (!Running) return AbortWithoutPlan(a.Bool("keep_program", false));
            // FORK: R4-253 (r4) -- keep_program: the plan ends, the program (an ascent beside a watcher) flies on; upstream: always released
            current.KeepProgram = a.Bool("keep_program", false);
            current.AbortRequested = true;
            if (!current.KeepProgram) Autopilot.I.Release("flight plan aborted", true);
            JObj o = Status();
            if (current.KeepProgram)
                o.Add("program_note", Autopilot.I.Program != null ? Autopilot.I.Program.Name + " (" + Autopilot.I.Program.Phase + ") flies on; ksp_autopilot action=abort stops it." : "No autopilot program was running; the throttle and holds are as they were.");
            return o;
        }

        /// <summary>FORK: R4-274 (r4) -- abort with no plan running: stop what the bridge flies (a bare program, the throttle, holds), as
        /// ksp_autopilot action=abort; the reply says what it stopped. keep_program or nothing engaged: nothing changes.</summary>
        static object AbortWithoutPlan(bool keepProgram)
        {
            var o = new JObj();
            o.Add("state", "none");
            Program p = Autopilot.I.Program;
            string what = p != null ? p.Name + " (" + p.Phase + ")" : null;
            if (keepProgram)
                return o.Add("note", "No flight plan is running; keep_program: nothing was changed" + (what != null ? ", " + what + " flies on." : "."));
            if (!Autopilot.I.IsEngaged)
                throw new ApiException("No flight plan or autopilot program is running; nothing to stop.");
            Autopilot.I.Release("aborted by the AI (flight plan abort, no plan running)", true);
            o.Add("stopped", what ?? "the bridge's throttle and holds");
            o.Add("note", "No flight plan was running; abort stopped " + (what != null ? "the autopilot program " + what : "the bridge's throttle and holds")
                + ": throttle to 0, holds let go, as ksp_autopilot action=abort.");
            return o;
        }

        public static JObj Status() { return Status(false); }

        // FORK: cs61 -- the window for long plans; all lists every step as upstream
        public static JObj Status(bool all)
        {
            var o = new JObj();
            if (current == null) { o.Add("state", "none"); return o; }
            o.Add("id", current.Id).Add("name", current.Name).Add("state", current.State);
            o.Add("step", Math.Min(current.Index + 1, current.Steps.Count) + " of " + current.Steps.Count);
            if (current.Error != null) o.Add("error", current.Error);
            if (current.Expired != null) o.Add("expired", current.Expired);   // FORK: R4-253 (r4)
            if (Running && Autopilot.I.Program != null) o.Add("autopilot", Autopilot.I.Program.Name + ": " + Autopilot.I.Program.Phase);
            o.Add("running_real_s", Math.Round(Time.realtimeSinceStartup - current.StartedReal));
            var steps = new List<object>();
            int count = current.Steps.Count, first = 0, last = count - 1;
            if (!all && count > StatusWindowAbove)
            {
                int done = 0, failed = 0, pending = 0;
                foreach (Step x in current.Steps) { if (x.State == "done") done++; else if (x.State == "failed") failed++; else if (x.State == "pending") pending++; }
                int at = Math.Min(current.Index, count - 1);
                first = Math.Max(0, at - StatusLastDone); last = Math.Min(count - 1, at + StatusNext);
                o.Add("steps_shown", (first + 1) + "-" + (last + 1) + " of " + count + " (all=true for every step)");
                o.Add("counts", new JObj().Add("done", done).Add("failed", failed).Add("pending", pending));
            }
            for (int n = first; n <= last; n++)
            {
                Step s = current.Steps[n];
                var so = new JObj().Add("n", n + 1).Add("do", s.Do).Add("state", s.State);
                if (s.Note.Length > 0) so.Add("result", s.Note.Length > 260 ? s.Note.Substring(0, 260) + "…" : s.Note);
                steps.Add(so);
            }
            o.Add("steps", steps);
            return o;
        }

        /// <summary>One line for the brief telemetry block.</summary>
        public static string Summary()
        {
            if (current == null) return null;
            if (current.State == "running") return "flight plan '" + current.Name + "' step " + (current.Index + 1) + " of " + current.Steps.Count + " (" + current.Steps[current.Index].Do + ")";
            return "flight plan '" + current.Name + "' " + current.State + (current.Error != null ? ": " + current.Error : current.Expired != null ? ": " + current.Expired : "");   // FORK: R4-253 (r4) -- expired
        }

        static void Finish(Plan plan, string state, string error)
        {
            plan.State = state;
            plan.Error = error;
            string text = "flight plan '" + plan.Name + "' " + state + (error != null ? ": " + error : plan.Expired != null ? ": " + plan.Expired : "");   // FORK: R4-253 (r4) -- expired
            Autopilot.I.Log.Add(text);
            host.Note(text);
            try { ScreenMessages.PostScreenMessage("AI " + text, 6f, ScreenMessageStyle.UPPER_CENTER); } catch { }
        }

        static IEnumerator Run(Plan plan)
        {
            for (plan.Index = 0; plan.Index < plan.Steps.Count; plan.Index++)
            {
                Step step = plan.Steps[plan.Index];
                step.State = "running";
                string label = "step " + (plan.Index + 1) + " of " + plan.Steps.Count + " (" + step.Do + ")";
                var call = new Call { Method = step.Do, Args = step.Params };
                float deadline = Time.realtimeSinceStartup + step.TimeoutS;
                string programBefore = Autopilot.I.LastProgramSummary;
                // FORK: R4-222 (r4) -- the program running before this step (one the step did not start is not waited for)
                Program runningBefore = Autopilot.I.Program;
                int programsBefore = Autopilot.I.ProgramsFinished;

                // FORK: cs18 -- F26: the settling waits up to 5 s or the timeout, whichever is longer, and the step's own time counts from after it; before the step: upstream's settling moved up from the block below; F05: a staging step waits out the game's staging cool-down, up to 5 s; F06: nothing more is sent once a load or an abort has ended the plan; C: the abort_if's, then the require, every condition of which must hold
                if (step.Do != "wait")
                {
                    // Let scene changes and vessel loading settle before issuing the next command.
                    float settleBy = Time.realtimeSinceStartup + Math.Max(step.TimeoutS, 5f);
                    while (SceneWatch.Loading && Time.realtimeSinceStartup < settleBy) yield return null;
                    float coolUntil = Time.realtimeSinceStartup + 5f;
                    while (!plan.AbortRequested && PlanGuards.StagingLocked(step.Do, step.Params) && Time.realtimeSinceStartup < coolUntil) yield return null;
                    deadline = Time.realtimeSinceStartup + step.TimeoutS;
                }
                if (plan.AbortRequested) { step.State = "aborted"; Finish(plan, "aborted", (plan.EndedBy != null ? plan.EndedBy + "; " : "") + "stopped before " + label); yield break; }
                call.Error = Guard(plan, step) ?? PlanGuards.Require(step.Require, PlanGuards.Flown());
                // FORK: cs27 -- and again as the step runs: the connection may have begun since the plan started
                if (call.Error == null && step.Do != "wait") call.Error = Multiplayer.Refusal(step.Do, step.Params);

                // FORK: cs18 -- C: no command once the require or an abort_if has failed; upstream: if (step.Do != "wait"), the settling above
                if (call.Error == null && step.Do != "wait")
                {
                    RpcEntry entry = Rpc.Find(step.Do);
                    if (step.Do == "warp" && !step.Params.Has("timeout_s")) step.Params.Map["timeout_s"] = (double)Math.Min(step.TimeoutS, 590f);
                    // FORK: R4-51 (r4) -- a plan's warp step runs to its end: a flight event (a contract line) or the player's chat no
                    // longer ends it early and counts it done; "seconds" becomes a fixed ut, so a warp started again below ends at the same time
                    bool warpStep = step.Do == "warp" && !step.Params.Has("rate");
                    if (warpStep)
                    {
                        if (!step.Params.Has("stop_on_event")) step.Params.Map["stop_on_event"] = false;
                        if (!step.Params.Has("stop_on_chat")) step.Params.Map["stop_on_chat"] = false;
                        if (step.Params.Has("seconds") && !step.Params.Has("ut")) step.Params.Map["ut"] = Planetarium.GetUniversalTime() + step.Params.Num("seconds", 0);
                    }
                    if (entry.Sync != null)
                    {
                        try { call.Result = entry.Sync(step.Params); }
                        catch (ApiException ex) { call.Error = ex.Message; }
                        catch (Exception ex) { call.Error = ex.GetType().Name + ": " + ex.Message; BridgeHost.LogWarn("flight plan step failed: " + ex); }
                    }
                    // FORK: cs18 -- C: the abort_if's each frame of a command that takes time, a warp above all; on one, the command is told it is abandoned and given 3 s to end itself, as a warp does at 1x; upstream: yield return Guarded(entry.Async(call), call)
                    else
                    {
                        // FORK: R4-51 (r4) -- a warp step that answers "still warping" (its real-time limit) is started again until it
                        // arrives, the step's time is up, or the plan is stopped; before, the next step ran during the warp
                        bool again;
                        do
                        {
                            again = false;
                            IEnumerator run = Guarded(entry.Async(call), call);
                            float stopBy = float.MaxValue;
                            while (run.MoveNext())
                            {
                                if (stopBy == float.MaxValue && (Guard(plan, step) != null || plan.EndedBy != null)) { call.Abandoned = true; stopBy = Time.realtimeSinceStartup + 3f; }
                                if (Time.realtimeSinceStartup > stopBy) break;
                                yield return run.Current;
                            }
                            if (plan.Tripped != null) call.Error = plan.Tripped;
                            if (warpStep && call.Error == null && !call.Abandoned && !plan.AbortRequested && plan.EndedBy == null
                                && call.Result is JObj warped && (warped["stopped_because"] as string) == "still warping")
                            {
                                if (Time.realtimeSinceStartup < deadline) { again = true; call.Result = null; }
                                else call.Error = "the warp had not arrived when the step's time was up (timeout_s " + step.TimeoutS + ")";
                            }
                        } while (again);
                    }

                    // A command that starts an autopilot program is only finished when the program is.
                    // FORK: R4-222 (r4) -- only a program this step started (or one that replaced the one before it): a mark or an abort step
                    // during an ascent started before it waited for the ascent to end (a crewed abort test held up to the end of the ascent)
                    while (call.Error == null && Autopilot.I.Program != null && Autopilot.I.Program != runningBefore)
                    {
                        // FORK: cs18 -- C: the abort_if's each frame of the program; the safe stop keeps the attitude hold
                        if ((call.Error = Guard(plan, step)) != null) break;
                        // FORK: R4-253 (r4) -- an abort with keep_program leaves the step's program flying
                        if (Interrupted(plan, deadline, out string why)) { call.Error = why; if (!(plan.AbortRequested && plan.KeepProgram)) Autopilot.I.Release("flight plan: " + why, true); break; }
                        yield return null;
                    }
                    // FORK: R4-222 test fix -- a program that ran before this step and that this step ended (an abort) is not the step's failure
                    if (call.Error == null && Autopilot.I.ProgramsFinished != programsBefore && Autopilot.I.LastProgramFailed && (runningBefore == null || Autopilot.I.LastProgram != runningBefore))
                        call.Error = Autopilot.I.LastProgramSummary;
                    if (call.Error == null) step.Note = Autopilot.I.ProgramsFinished != programsBefore ? Autopilot.I.LastProgramSummary : Brief(call.Result);
                }

                string expired = null;   // FORK: R4-253 (r4) -- what the wait step's expire_if found
                if (call.Error == null && step.Until != null)
                {
                    string met = null;
                    // FORK: R4-171 (r4) -- the until is checked in the physics step too (PhysicsTick latches it), with its for_s; and a burn
                    // whose engines stop with the throttle up fails, since its until cannot come (it ran to the 1800 s step timeout)
                    step.UntilMet = null;
                    step.ExpireMet = null;
                    step.Awaiting = true;
                    bool hadThrust = false;
                    double noThrustSince = -1;
                    while (met == null && expired == null)
                    {
                        Vessel v = HighLogic.LoadedScene == GameScenes.FLIGHT && FlightGlobals.ready ? FlightGlobals.ActiveVessel : null;
                        // FORK: R4-253 (r4) -- the until first (in the same frame it wins over the expire_if), unless the expire_if was latched first
                        met = step.UntilMet ?? (step.ExpireMet == null ? step.UntilHold.Check(NavApi.Met(step.Until, v), Planetarium.GetUniversalTime()) : null);
                        if (met == null) expired = Expires(step, v);
                        if (expired != null) break;
                        if (met == null && v != null)
                        {
                            string stopped = EnginesStopped(v, ref hadThrust, ref noThrustSince);
                            if (stopped != null) { call.Error = stopped + " while waiting for " + string.Join("/", new List<string>(step.Until.Map.Keys).ToArray()) + ": it cannot come"; break; }
                        }
                        // FORK: cs18 -- C: the abort_if's each frame of the until
                        if (met == null && (call.Error = Guard(plan, step)) != null) break;
                        if (met == null && Interrupted(plan, deadline, out string why)) { call.Error = "waiting for " + string.Join("/", new List<string>(step.Until.Map.Keys).ToArray()) + ": " + why; break; }
                        if (met == null) yield return null;
                    }
                    step.Awaiting = false;
                    if (met != null) step.Note = (step.Note.Length > 0 ? step.Note + "; " : "") + met;
                }
                else if (call.Error == null && step.Do == "wait")
                {
                    // FORK: cs18 -- C: the abort_if's each frame of a pause; R4-253 (r4): and its expire_if
                    step.ExpireMet = null;
                    step.Awaiting = true;
                    while (Time.realtimeSinceStartup < deadline && !plan.AbortRequested && host.AiEnabled && (call.Error = Guard(plan, step)) == null
                        && (expired = Expires(step, PlanGuards.Flown())) == null) yield return null;
                    step.Awaiting = false;
                    // FORK: cs18 -- F26: a short pause as given, 1.46 s not "1 s"; upstream: Math.Round(step.TimeoutS)
                    step.Note = "paused " + Math.Round(step.TimeoutS, step.TimeoutS < 10f ? 2 : 0) + " s";
                }

                // FORK: R4-253 (r4) -- an abort_if that fired in the same physics step is the plan's end, not the expiry
                if (expired != null && plan.Tripped != null) { expired = null; call.Error = plan.Tripped; }
                // FORK: cs18 -- F06: why, when a load ended it
                if (plan.AbortRequested) { step.State = "aborted"; Finish(plan, "aborted", (plan.EndedBy != null ? plan.EndedBy + "; " : "") + "stopped at " + label); yield break; }
                // FORK: R4-253 (r4) -- the expire_if held: the plan is done, the later steps skipped, nothing stopped (no program, throttle,
                // warp or hold touched)
                if (expired != null)
                {
                    step.State = "expired";
                    step.Note = "expire_if " + expired;
                    int skipped = 0;
                    for (int k = plan.Index + 1; k < plan.Steps.Count; k++) { plan.Steps[k].State = "skipped"; skipped++; }
                    plan.Expired = "expired at " + label + ", expire_if " + expired + "; " + (skipped == 0 ? "no step after it" : skipped == 1 ? "the step after it skipped" : "the " + skipped + " steps after it skipped") + ", nothing stopped";
                    Finish(plan, "done", null);
                    yield break;
                }
                if (call.Error != null)
                {
                    step.Note = call.Error;
                    // FORK: cs18 -- C: an abort_if ends the plan, optional or not, with what fired, the value read and what the safe stop did
                    if (plan.Tripped != null) { step.State = "failed"; Finish(plan, "failed", label + ": " + plan.Tripped); yield break; }
                    if (step.Optional) { step.State = "skipped"; Autopilot.I.Log.Add("flight plan " + label + " failed but is optional: " + call.Error); continue; }
                    step.State = "failed";
                    // FORK: cs18 -- any failed plan does the safe stop too, and says what it did: T1 left a 10% throttle and a warp running; upstream: the holds left as they were
                    string stopped = PlanGuards.SafeStop();
                    Finish(plan, "failed", label + ": " + call.Error + (stopped != PlanGuards.NothingRunning ? "; the safe stop: " + stopped : ""));
                    yield break;
                }
                step.State = "done";
                Autopilot.I.Log.Add("flight plan " + label + " done" + (step.Note.Length > 0 ? ": " + (step.Note.Length > 160 ? step.Note.Substring(0, 160) + "…" : step.Note) : ""));
            }
            plan.Index = plan.Steps.Count - 1;
            Finish(plan, "done", null);
        }

        static bool Interrupted(Plan plan, float deadline, out string why)
        {
            why = null;
            if (plan.AbortRequested) why = "aborted";
            else if (!host.AiEnabled) why = "the player paused AI control";
            else if (Time.realtimeSinceStartup > deadline) why = "timed out";
            return why != null;
        }

        // FORK: cs18 -- C: the plan's and the step's abort_if, checked for the craft flown: on one, the safe stop once, and what fired with what was done kept for the plan's end
        /// <summary>
        /// FORK: R4-171 (r4) -- in the until of a step: the engines gave thrust under an open throttle and have given none for 4 s
        /// with the throttle still open (flamed out, out of fuel; the auto-stager has had its time): why, or null.
        /// </summary>
        static string EnginesStopped(Vessel v, ref bool hadThrust, ref double since)
        {
            double throttle = FlightInputHandler.state != null ? FlightInputHandler.state.mainThrottle : 0;
            if (throttle < 0.05 || v.packed) { since = -1; return null; }
            Pilot.Guidance.EngineStats(v, out double _, out double thrust, out double _, out int burning, out int flamedOut);
            if (burning > 0 && thrust > 0.01) { hadThrust = true; since = -1; return null; }
            if (!hadThrust) return null;
            double ut = Planetarium.GetUniversalTime();
            if (since < 0) since = ut;
            if (ut - since < 4.0) return null;
            return "the engines stopped with the throttle at " + Math.Round(throttle * 100) + "% (" + (flamedOut > 0 ? flamedOut + " flamed out: out of fuel, or of air or charge" : "none burning") + ")";
        }

        /// <summary>
        /// FORK: R4-171 (r4) -- every physics step, from the host: the running step's abort_if (the safe stop in that step, not the next
        /// rendered frame) and its until while it waits for it (latched for the plan). At warp one rendered frame spans several physics steps.
        /// </summary>
        public static void PhysicsTick()
        {
            Plan plan = current;
            if (plan == null || plan.State != "running" || plan.Index < 0 || plan.Index >= plan.Steps.Count) return;
            Step step = plan.Steps[plan.Index];
            if (step.State != "running" || plan.Tripped != null || plan.AbortRequested) return;
            Guard(plan, step);
            // FORK: R4-253 (r4) -- the until and the expire_if latched, whichever holds first (the until in the same step)
            if (step.Awaiting && step.UntilMet == null && step.ExpireMet == null && step.Until != null)
                step.UntilMet = step.UntilHold.Check(NavApi.Met(step.Until, PlanGuards.Flown()), Planetarium.GetUniversalTime());
            if (step.Awaiting && step.UntilMet == null && step.ExpireMet == null && step.ExpireIf != null)
                step.ExpireMet = step.ExpireHold.Check(NavApi.Met(step.ExpireIf, PlanGuards.Flown()), Planetarium.GetUniversalTime());
        }

        /// <summary>FORK: R4-253 (r4) -- a wait step's expire_if: what held (latched in the physics step, or now, with its for_s), or null.</summary>
        static string Expires(Step step, Vessel v)
        {
            if (step.ExpireIf == null) return null;
            return step.ExpireMet ?? step.ExpireHold.Check(NavApi.Met(step.ExpireIf, v), Planetarium.GetUniversalTime());
        }

        static string Guard(Plan plan, Step step)
        {
            if (plan.Tripped != null) return plan.Tripped;
            // FORK: cs18 -- F25: the craft flown changed, not by the plan: the plan ends in that frame, before a step acts on the other craft; the warp to 1x, nothing more
            string moved = plan.Craft != null ? plan.Craft.Changed(step.Do) : null;
            if (moved != null)
            {
                plan.Tripped = moved + "; " + PlanGuards.WarpOnlyStop();
                Autopilot.I.Log.Add("flight plan '" + plan.Name + "' step " + (plan.Index + 1) + " of " + plan.Steps.Count + " (" + step.Do + "): " + plan.Tripped);
                return plan.Tripped;
            }
            if (plan.AbortIf == null && step.AbortIf == null) return null;
            string why = PlanGuards.Tripped(plan.AbortIf, plan.AbortHold, step.AbortIf, step.AbortHold, PlanGuards.Flown());   // FORK: R4-99 (r4) -- with their for_s
            if (why == null) return null;
            plan.Tripped = why + "; the safe stop: " + PlanGuards.SafeStop();
            // (the AI told at once, in the frame it fired: a wait ends with it; the plan's end follows)
            Autopilot.I.Log.Add("flight plan '" + plan.Name + "' step " + (plan.Index + 1) + " of " + plan.Steps.Count + " (" + step.Do + "): " + plan.Tripped);
            return plan.Tripped;
        }

        // FORK: cs18 -- F06: a saved game loaded under a running plan ends it and its autopilot program, leaving the loaded craft's controls as saved; a load the plan's own step makes is its own
        public static void EndForLoad(string why)
        {
            if (!Running || current.EndedBy != null || PlanGuards.LoadsItself(current.Steps[current.Index].Do)) return;
            current.EndedBy = why;
            current.AbortRequested = true;
            try { Autopilot.I.Release(why + ": the flight plan '" + current.Name + "' ended", false); }
            catch (Exception ex) { BridgeHost.LogWarn("flight plan: releasing the autopilot at a load failed: " + ex.Message); }
        }

        static string Brief(object result)
        {
            if (result == null) return "";
            try
            {
                // FORK: R4-310 (r4) -- a peak read (ksp_flight_data action=peak) as a plan step: its key numbers first; the whole reply
                // cut at 220 characters ended before crew_g_worst
                if (result is JObj jo && jo["since_mark"] is JObj sm)
                {
                    var b = new System.Text.StringBuilder("since the mark (" + sm["seconds"] + " s): peak " + sm["peak_g"] + " g " + sm["peak_g_s_after_mark"] + " s after it, max q " + sm["max_q_kpa"] + " kPa");
                    if (sm["crew_g_worst"] is JObj w) b.Append("; crew g worst " + w["kerbal"] + " budget " + w["budget_peak"] + " of " + w["loses_consciousness_at"] + " (margin " + w["margin_pct"] + " %)");
                    else if (sm["crew_g"] is string none) b.Append("; crew g: " + none);
                    return b.ToString();
                }
                string json = Json.Write(result);
                return json.Length > 220 ? json.Substring(0, 220) + "…" : json;
            }
            catch { return ""; }
        }

        /// <summary>Run a command's coroutine to the end, turning any exception into the call's error instead of unwinding the plan.</summary>
        static IEnumerator Guarded(IEnumerator inner, Call call)
        {
            var stack = new Stack<IEnumerator>();
            stack.Push(inner);
            while (stack.Count > 0)
            {
                bool moved;
                object yielded = null;
                try
                {
                    moved = stack.Peek().MoveNext();
                    if (moved) yielded = stack.Peek().Current;
                }
                catch (ApiException ex) { call.Error = ex.Message; yield break; }
                catch (Exception ex)
                {
                    BridgeHost.LogWarn("flight plan step threw: " + ex);
                    call.Error = ex.GetType().Name + ": " + ex.Message;
                    yield break;
                }
                if (!moved) { stack.Pop(); continue; }
                if (yielded is IEnumerator nested) { stack.Push(nested); continue; }
                yield return yielded;
            }
        }
    }
}
