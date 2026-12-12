//=====================================================================================\
// Project: KSP AI Bridge (fork)
//    Repo: ksp-ai-bridge
//    File: src/AIBridge/Api/PlanGuards.cs
// Version: 1.3.0
// Changed: 2026-12-08 09:37:09 PM PST
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// Notes:
//   cs18 part C (sec. 3.2): a flight plan's checks, so the game acts in the frame a value
//   crosses its mark, at any warp, while the AI thinks.
//     require: {...}   on a step, checked once before it runs: every condition in it must
//                      hold, or the step fails with what was asked and what was read
//                      ("require dv_left_above 900: dv_left is 640"); optional skips it.
//     abort_if: {...}  on a step, checked every frame while it runs (its command, a warp
//                      above all, its program, its until, a pause), and on the plan, checked
//                      all through every step: any one condition met is the safe stop, and
//                      the plan ends as failed, optional or not. R4-54 (r4): "body" beside
//                      conditions on the flight qualifies them (Conditions.BodyQualifies), and a
//                      plan whose own abort_if already holds is refused before it starts.
//   The safe stop (also for any plan that fails): the warp to 1x (a "warp to" withdrawn), a running program stopped (its
//   throttle would push back), the throttle held at 0, the attitude hold kept so the ship
//   keeps pointing where it was. What fired, the value read and what was done are one
//   flight event (the AI is alerted, with details): it ends the AI's ksp_wait and is in the
//   flight recorder.
//   And three of upstream's flight-plan bugs:
//     F05  a staging step straight after another waits out the game's staging cool-down
//          (StageManager.CanSeparate), up to 5 s, instead of failing the plan;
//     F06  a quickload or a revert under a running plan ends it and its autopilot program,
//          and says so (PlanLoadWatch); a load the plan's own step makes is its own;
//     F07  in ksp_mcp.py's descriptions.
//   And three found in the two-game flights:
//     F24  a staging step also waits out a warp still easing down to 1x (the warp's own wait
//          is cs14's, FlightFixes.WaitWarpDown);
//     F25  a plan flies the craft it started with (PlanCraft). It follows the changes that
//          are its own: staging or a decoupling (the game may hand the controls to the new
//          craft), a dock that merges its craft into another, the same craft rebuilt (under
//          LunaMultiplayer), a step whose command changes the craft (switch_vessel, eva,
//          launch, ...), a program that carries on (DockProgram, GrappleProgram). Any other
//          change (a click in the game, a kerbal's EVA, the game's own switch when the craft
//          is lost) ends the plan in that frame, before a step can act on the other craft:
//          the warp to 1x and nothing more, since the throttle and holds now belong to a craft
//          the player took (the autopilot has already let go: Autopilot.Tick);
//     F26  a step's timeout_s as short as 0.1 s (SequenceApi; it was 5 s at least).
//   SequenceApi.cs (upstream's) carries the calls (cs18 markers).
//-------------------------------------------------------------------------------------/
using System;
using System.Collections.Generic;
using AIBridge.Pilot;
using KSP.UI.Screens;
using UnityEngine;

namespace AIBridge.Api
{
    /// <summary>cs18 C: a flight plan's require and abort_if, the safe stop, F05 and F06.</summary>
    public static class PlanGuards
    {
        /// <summary>The bridge's commands that load a game, revert or switch the craft: a load while one runs as the plan's step is the plan's own.</summary>
        static readonly HashSet<string> loadsItself = new HashSet<string> { "quickload", "revert", "load_save", "switch_vessel", "launch", "goto", "recover" };

        /// <summary>The vessel flown, or null outside a flight that is ready.</summary>
        public static Vessel Flown() => HighLogic.LoadedScene == GameScenes.FLIGHT && FlightGlobals.ready ? FlightGlobals.ActiveVessel : null;

        /// <summary>A step's or a plan's require or abort_if, checked as ksp_wait's until is; null when not given.</summary>
        public static Args Read(Args s, string key, string where) => Read(s, key, where, out double _);

        /// <summary>FORK: R4-99 (r4) -- and its for_s, taken out of the conditions (an abort_if on g_force: 0.25 s when not given).</summary>
        public static Args Read(Args s, string key, string where, out double forS)
        {
            forS = 0;
            if (!s.Has(key)) return null;
            Args a = s.Obj(key);
            if (a == null || a.Map.Count == 0) throw new ApiException(where + ": \"" + key + "\" needs an object of conditions, as ksp_wait's until, e.g. {\"" + key + "\": {\"dv_left_" + (key == "require" ? "above" : "below") + "\": 250}}.");
            try
            {
                if (key == "require" && a.Has("for_s")) throw new ApiException("for_s means nothing in a require: it is checked once, before the step.");
                a = Hold.Split(a, out forS, key == "abort_if" ? Hold.AbortDefault(a) : 0);
                NavApi.CheckConditions(a);
            }
            catch (ApiException ex) { throw new ApiException(where + ", " + key + ": " + ex.Message); }
            return a;
        }

        /// <summary>require: null when every condition holds, else each that does not, with what was asked and what was read.</summary>
        public static string Require(Args require, Vessel v)
        {
            if (require == null) return null;
            var failed = new List<string>();
            foreach (KeyValuePair<string, object> kv in require.Map)
            {
                if (Conditions.Holds(kv.Key, kv.Value, v, require.Map) != null) continue;   // FORK: R4-182 (r4) -- owner (biome_changed)
                string read = Conditions.Reading(kv.Key, kv.Value, v);
                failed.Add(kv.Key + " " + Text(kv.Value) + (read.Length > 0 ? ": " + read : ": not met"));
            }
            return failed.Count == 0 ? null : "require " + string.Join("; ", failed.ToArray());
        }

        /// <summary>abort_if, the step's then the plan's: what fired, with the value read, or null.</summary>
        /// <summary>FORK: R4-99 (r4) -- the same, each counted only once it has held for its for_s.</summary>
        public static string Tripped(Args plan, Hold planHold, Args step, Hold stepHold, Vessel v)
        {
            double ut = Planetarium.GetUniversalTime();
            string r = Any(step, v);
            if (stepHold != null) r = stepHold.Check(r, ut);
            if (r != null) return "abort_if " + r;
            r = Any(plan, v);
            if (planHold != null) r = planHold.Check(r, ut);
            return r != null ? "the plan's abort_if " + r : null;
        }

        public static string Tripped(Args plan, Args step, Vessel v)
        {
            string r = Any(step, v);
            if (r != null) return "abort_if " + r;
            r = Any(plan, v);
            return r != null ? "the plan's abort_if " + r : null;
        }

        static string Any(Args conditions, Vessel v)
        {
            if (conditions == null) return null;
            // R4-54: body beside conditions on the flight qualifies them; the others stay "any of"
            if (Conditions.BodyQualifies(conditions, out Args free, out Args flight))
            {
                string r = Each(free, v);
                if (r != null || !Conditions.AtBody(conditions, v)) return r;
                r = Each(flight, v);
                return r != null ? r + " (at " + Places.Name(v.mainBody) + ")" : null;
            }
            return Each(conditions, v);
        }

        static string Each(Args conditions, Vessel v)
        {
            foreach (KeyValuePair<string, object> kv in conditions.Map)
            {
                string held = Conditions.Holds(kv.Key, kv.Value, v, conditions.Map);   // FORK: R4-182 (r4) -- owner (biome_changed)
                if (held == null) continue;
                // (upstream's conditions say what held but not the value: add it where there is one)
                if (NavApi.UpstreamCondition(kv.Key))
                {
                    string read = Conditions.Reading(kv.Key, kv.Value, v);
                    if (read.Length > 0) held += " (" + read + ")";
                }
                return held;
            }
            return null;
        }

        /// <summary>SafeStop's answer when there was nothing to stop (outside a flight, nothing running).</summary>
        public const string NothingRunning = "nothing was running";

        /// <summary>
        /// The safe stop: the warp to 1x, the program stopped, the throttle held at 0, the attitude hold kept. Says what it did.
        /// Allowed with Realtime AI on: the AI set the guard beforehand, and it only ends a warp, never pauses the game.
        /// </summary>
        public static string SafeStop()
        {
            var done = new List<string>();
            string warp = StopWarp();
            if (warp != null) done.Add(warp);
            Autopilot ap = Autopilot.I;
            if (ap.Program != null)
            {
                string name = ap.Program.Name;
                ap.AbortProgram("a flight plan's safe stop");
                done.Add("the program " + name + " stopped");
            }
            if (Flown() != null)
            {
                try { ap.SetThrottle(0); done.Add("the throttle held at 0"); }
                catch (Exception ex) { done.Add("the throttle not set (" + ex.Message + ")"); }
            }
            if (ap.Mode != AttitudeMode.Off) done.Add("the attitude hold kept (" + Autopilot.ModeName(ap.Mode) + ")");
            return done.Count > 0 ? string.Join(", ", done.ToArray()) : NothingRunning;
        }

        /// <summary>The warp to 1x, a "warp to" withdrawn: what it did, or null when no warp ran.</summary>
        static string StopWarp()
        {
            if (TimeWarp.fetch == null) return null;
            float rate = TimeWarp.CurrentRate;
            TimeWarp.fetch.CancelAutoWarp();
            if (TimeWarp.CurrentRateIndex == 0) return null;
            TimeWarp.SetRate(0, true, false);
            return "the warp from " + Math.Round(rate, 1) + "x to 1x";
        }

        /// <summary>F25: the stop when the craft flown changed: the warp only; the throttle and holds belong to the craft now flown.</summary>
        public static string WarpOnlyStop() => (StopWarp() ?? "no warp was running") + "; nothing else touched (the throttle and holds belong to the craft now flown)";

        /// <summary>F05: a staging step while the game's staging cool-down lasts; F24: or while a warp still eases down to 1x on rails.</summary>
        public static bool StagingLocked(string what, Args p) =>
            what == "control" && p.Bool("stage", false) &&
            (StageManager.Instance != null && !StageManager.CanSeparate || FlightFixes.WarpEasing && TimeWarp.WarpMode == TimeWarp.Modes.HIGH);

        /// <summary>F25: real time of the last staging or decoupling (PlanLoadWatch): the game may hand the controls to the new craft.</summary>
        public static float LastSeparatedAt = -100f;

        /// <summary>F25: the bridge's commands that change the craft flown by design: a change while one runs as the plan's step, or within 3 s after, is the plan's own.</summary>
        static readonly HashSet<string> changesCraft = new HashSet<string> { "switch_vessel", "eva", "launch", "recover", "goto", "quickload", "revert", "load_save", "dock", "undock" };

        public static bool ChangesCraft(string what) => what != null && changesCraft.Contains(what);

        /// <summary>F06: whether a load while this command runs as the plan's step is the plan's own.</summary>
        public static bool LoadsItself(string what) => loadsItself.Contains(what);

        static string Text(object value)
        {
            try { return Json.Write(value); } catch { return Convert.ToString(value); }
        }
    }

    /// <summary>
    /// F25: the craft a flight plan flies, followed through the changes that are the plan's own; any other change ends the
    /// plan before a step acts on another craft (Bill's EVA during a re-entry, a click in the game's window).
    /// </summary>
    public sealed class PlanCraft
    {
        Vessel craft;
        Part root;
        Guid id = Guid.Empty;
        float ownUntil = -100f;

        /// <summary>The craft's name as last seen, or null before the plan has flown one.</summary>
        public string Name { get; private set; }

        public PlanCraft(Vessel v) { Take(v); }

        void Take(Vessel v)
        {
            craft = v;
            root = v != null ? v.rootPart : null;
            id = v != null ? v.id : Guid.Empty;
            Name = v != null ? v.GetDisplayName() : null;
        }

        /// <summary>Null while the craft flown is the plan's (a change of its own is taken on); else why the plan ends.</summary>
        public string Changed(string stepDo)
        {
            float now = Time.realtimeSinceStartup;
            if (PlanGuards.ChangesCraft(stepDo)) ownUntil = now + 3f;
            Vessel flown = PlanGuards.Flown();
            if (flown == null || flown == craft) return null;      // outside a flight or loading: nothing to compare
            string why = null;
            if (id == Guid.Empty) why = "";                           // the plan began outside a flight (a launch step)
            else if (flown.id == id) why = "";                        // the same craft rebuilt (LunaMultiplayer)
            else if (now < ownUntil) why = "after the step " + stepDo;
            else if (now - PlanGuards.LastSeparatedAt < 3f) why = "after staging";
            else if (root != null && root.vessel == flown) why = "after a dock";
            else if (Autopilot.I.Program != null && Autopilot.I.Program.SurvivesVesselChange(flown)) why = "as " + Autopilot.I.Program.Name + " goes on";
            if (why == null)
                return "the craft flown changed from '" + Name + "' to '" + flown.GetDisplayName() + "', not by the plan (a click in the game, a kerbal's EVA, " +
                       "or the game's own switch when the craft was lost), so the plan ended before a step could act on it";
            string was = Name;
            Take(flown);
            if (why.Length > 0) BridgeHost.Instance?.Note("flight plan: now flying '" + Name + "' (was '" + was + "') " + why);
            return null;
        }
    }

    /// <summary>
    /// F06: a saved game loaded (a quickload, a revert, a save from the menu) ends a running flight plan, which was flying a
    /// flight that is gone. On the bridge's host, its handlers named and removed when the host goes (the modding guides'
    /// GameEvents rule, checklist P3).
    /// </summary>
    public sealed class PlanLoadWatch : MonoBehaviour
    {
        void Awake()
        {
            GameEvents.onGameStatePostLoad.Add(OnLoaded);
            GameEvents.OnRevertToLaunchFlightState.Add(OnRevertToLaunch);
            GameEvents.OnRevertToPrelaunchFlightState.Add(OnRevertToEditor);
            // F25: staging and decoupling, when the game may hand the controls to the new craft
            GameEvents.onStageActivate.Add(OnStage);
            GameEvents.onPartDeCoupleNewVesselComplete.Add(OnDecoupled);
        }

        void OnDestroy()
        {
            GameEvents.onGameStatePostLoad.Remove(OnLoaded);
            GameEvents.OnRevertToLaunchFlightState.Remove(OnRevertToLaunch);
            GameEvents.OnRevertToPrelaunchFlightState.Remove(OnRevertToEditor);
            GameEvents.onStageActivate.Remove(OnStage);
            GameEvents.onPartDeCoupleNewVesselComplete.Remove(OnDecoupled);
        }

        void OnLoaded(ConfigNode node) => SequenceApi.EndForLoad("a saved game was loaded (a quickload or a revert)");
        void OnRevertToLaunch(FlightState state) => SequenceApi.EndForLoad("the flight was reverted to launch");
        void OnRevertToEditor(FlightState state) => SequenceApi.EndForLoad("the flight was reverted to the editor");
        void OnStage(int stage) => PlanGuards.LastSeparatedAt = Time.realtimeSinceStartup;
        void OnDecoupled(Vessel from, Vessel made) => PlanGuards.LastSeparatedAt = Time.realtimeSinceStartup;
    }
}
//=====================================================================================\
// Change Log (oldest first; add new entries at the end)
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-03 - 1.0.0: First version, change set cs18 part C with F05 and F06 (the safe stop
//                     alerts the AI, with details; F05 to F07 with C).
// 2026-12-03 - 1.1.0: The safe stop for any failed plan too (SequenceApi): NothingRunning, so a
//                     plan failing with nothing to stop says nothing more; the program stopped
//                     "by a flight plan's safe stop".
// 2026-12-03 - 1.2.0: F24, F25, F26: StagingLocked also while a warp eases down; PlanCraft, the
//                     craft a plan flies, with LastSeparatedAt from staging and decoupling
//                     (PlanLoadWatch) and ChangesCraft; StopWarp out of SafeStop, and
//                     WarpOnlyStop for a craft change.
//-------------------------------------------------------------------------------------/
