//=====================================================================================\
// Project: KSP AI Bridge (fork)
//    Repo: ksp-ai-bridge
//    File: src/AIBridge/Api/MultiplayerForcedSync.cs
// Version: 1.1.0
// Changed: 2026-12-06 06:37:00 AM PST
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// Notes:
//   cs41 phase A (the bridge is told of a forced warp, which changes all of the events after
//   it). The LMP fork's lmp-cs16 moves a game's clock forward
//   when the server orders it, at the game's next safe moment (LmpClient.Systems.Warp.
//   ForcedSync). The bridge, by reflection as cs27 reads LMP:
//     Veto      added once to ForcedSync.Vetoes: given the jump's seconds, the bridge's
//               own reasons not to move now -- an open throttle, an autopilot program, a
//               flight plan, a manoeuvre node or a ksp_wait target inside the jump (a
//               stable orbit with the engines off passes LMP's physical rules, so only
//               the bridge sees these: a review); and (1.1.0) a rendezvous coast
//               with no node yet: the set target's closest approach inside the jump plus
//               2 min, under 10 km (review finding A1).
//     Watch     each frame (Multiplayer.Tick): an order seen arriving keeps what the jump
//               may break (the nodes, the target's distance, the wait's time); an order
//               applied (AppliedCount up) of 60 s or more is told to the agent, in the
//               flight log (ksp_events, the next reply's events) and the panel, with what
//               it broke. Smaller steps stay quiet (WatchClock has its own line).
//     Status    "forced_sync" in ksp_multiplayer status: waiting, why, how far, the last.
//   With an LMP without lmp-cs16 (no ForcedSync type), nothing here does anything.
//-------------------------------------------------------------------------------------/
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using AIBridge.Pilot;
using UnityEngine;

namespace AIBridge.Api
{
    public static partial class Multiplayer
    {
        // FORK: cs41 -- phase A: the forced sync told to the agent; the bridge's veto

        /// <summary>Jumps smaller than this are LMP's clock catching up, not news (a test: 36 steps of 3 to 4 s in one night).</summary>
        const double ForcedSyncNewsS = 60;
        static Type forcedSyncType;
        static bool forcedSyncLooked, vetoAdded;
        static int appliedSeen = -1;
        static bool pendingSeen;
        static double beforeTargetM = double.NaN;
        static string beforeTargetName;
        static readonly List<double> beforeNodes = new List<double>();
        static string beforeSnapshot;

        /// <summary>The ksp_wait running with until {ut}, or NaN (set by NavApi.Wait).</summary>
        public static double WaitingUntilUT = double.NaN;

        /// <summary>FORK: R4-240 (r4) -- LunaMultiplayer's reason (ForcedSync.OtherCraftReason, LMP R4-235) a jump of this many seconds would
        /// carry a craft other than the flown one into the air or the ground, or null (an LMP without it, or none).</summary>
        static string OtherCraftWhy(double jumpS)
        {
            try
            {
                MethodInfo m = ForcedSyncType()?.GetMethod("OtherCraftReason", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(double), typeof(Guid) }, null);
                if (m == null) return null;
                Guid skip = HighLogic.LoadedScene == GameScenes.FLIGHT && FlightGlobals.ActiveVessel != null ? FlightGlobals.ActiveVessel.id : Guid.Empty;
                return m.Invoke(null, new object[] { jumpS, skip }) as string;
            }
            catch (Exception) { return null; }
        }

        static Type ForcedSyncType()
        {
            if (!forcedSyncLooked && lmp != null)
            {
                forcedSyncLooked = true;
                try { forcedSyncType = lmp.GetType("LmpClient.Systems.Warp.ForcedSync"); } catch (Exception) { forcedSyncType = null; }
            }
            return forcedSyncType;
        }

        static object ForcedSyncValue(string name)
        {
            Type t = ForcedSyncType();
            if (t == null) return null;
            try
            {
                PropertyInfo p = t.GetProperty(name, BindingFlags.Public | BindingFlags.Static);
                return p != null ? p.GetValue(null, null) : null;
            }
            catch (Exception) { return null; }
        }

        /// <summary>Each frame while connected: the veto added once, an order's arrival and its application noticed.</summary>
        static void WatchForcedSync()
        {
            Type t = ForcedSyncType();
            if (t == null) return;
            if (!vetoAdded) AddVeto(t);
            int applied = ForcedSyncValue("AppliedCount") is int n ? n : 0;
            bool pending = ForcedSyncValue("HasPending") is bool p && p;
            if (pending && !pendingSeen) KeepBefore();
            pendingSeen = pending;
            if (appliedSeen < 0) { appliedSeen = applied; return; }
            if (applied == appliedSeen) return;
            appliedSeen = applied;
            Told();
        }

        static void AddVeto(Type t)
        {
            vetoAdded = true;
            try
            {
                IList list = t.GetField("Vetoes", BindingFlags.Public | BindingFlags.Static)?.GetValue(null) as IList;
                if (list == null) return;
                // (a development build reloaded: its old veto taken out first, so there is one)
                for (int i = list.Count - 1; i >= 0; i--)
                    if (list[i] is Delegate d && d.Method.DeclaringType != null && d.Method.DeclaringType.FullName == typeof(Multiplayer).FullName) list.RemoveAt(i);
                list.Add(new Func<double, string>(Veto));
            }
            catch (Exception e) { BridgeHost.LogWarn("multiplayer forced sync veto: " + e.Message); }
        }

        /// <summary>The bridge's reason not to move this game's clock forward by jumpS seconds now, or null. LMP calls it
        /// on Unity's main thread before applying an order; LMP's own rules (suborbital, engines, RCS, an approach) come after.</summary>
        static string Veto(double jumpS)
        {
            try
            {
                // FORK: cs72 (r4) -- while a powered start waits to settle (throttle shut, nothing flown yet) the jump is let in: it is
                // the moment for it, before the burn rather than during it
                if (!SettleGate.LetsSyncIn)
                {
                    if (SequenceApi.Running) return "a flight plan is running (AI Bridge)";
                    if (Autopilot.I != null && Autopilot.I.Program != null) return "an autopilot program is running: " + Autopilot.I.Program.Name + " (AI Bridge)";
                }
                return VetoNotProgram(jumpS);
            }
            catch (Exception) { }
            return null;
        }

        /// <summary>FORK: cs72 (r4) -- the bridge's reasons against a jump other than a program or plan running (the throttle, a wait, a
        /// node or a closest approach inside it), or null.</summary>
        static string VetoNotProgram(double jumpS)
        {
            try
            {
                if (HighLogic.LoadedScene != GameScenes.FLIGHT) return null;
                double now = Planetarium.GetUniversalTime(), until = now + Math.Max(0, jumpS);
                if (FlightInputHandler.state != null && FlightInputHandler.state.mainThrottle > 0.001f) return "the throttle is open (AI Bridge)";
                if (!double.IsNaN(WaitingUntilUT) && WaitingUntilUT > now && WaitingUntilUT <= until)
                    return "a wait until UT " + Math.Round(WaitingUntilUT) + " falls inside the jump (AI Bridge)";
                Vessel v = FlightGlobals.ActiveVessel;
                if (v != null && v.patchedConicSolver != null)
                    foreach (ManeuverNode node in v.patchedConicSolver.maneuverNodes)
                        if (node.UT > now && node.UT <= until) return "a manoeuvre node at UT " + Math.Round(node.UT) + " falls inside the jump (AI Bridge)";
                string approach = ApproachInsideJump(v, now, until + ApproachLeadS);
                if (approach != null) return approach;
            }
            catch (Exception) { }
            return null;
        }

        /// <summary>The margin after the jump for a closest approach (review finding A1: the jump plus 2 minutes).</summary>
        const double ApproachLeadS = 120;
        /// <summary>A closest approach farther than this is not a rendezvous worth keeping.</summary>
        const double ApproachKeepM = 10000;

        /// <summary>
        /// A rendezvous coast with no node placed yet (review finding A1, test flight 015: the coast between the transfer burn and
        /// the match): the set target, a craft around the same body, comes closest within [now, untilUT], under 10 km and
        /// nearer than it is now. Null when not.
        /// </summary>
        static string ApproachInsideJump(Vessel v, double now, double untilUT)
        {
            if (v == null || v.LandedOrSplashed || !(v.targetObject is Vessel t) || t.orbit == null || v.orbit == null) return null;
            if (t.mainBody != v.mainBody || t.LandedOrSplashed) return null;
            double span = untilUT - now;
            if (span <= 1) return null;
            double nowM = (v.orbit.getRelativePositionAtUT(now) - t.orbit.getRelativePositionAtUT(now)).magnitude;
            double closest = OrbitMath.ClosestApproach(v.orbit, t.orbit, now, span, out double at);
            if (closest > ApproachKeepM || closest >= nowM - 1 || at <= now + 1) return null;
            return "the closest approach to " + t.vesselName + " (" + Distance(closest) + ") is " + Math.Round(at - now)
                + " s away, inside the jump: place the match node or close the distance first (AI Bridge)";
        }

        /// <summary>When an order arrives: what the jump may break, to say afterwards.</summary>
        static void KeepBefore()
        {
            // (cs42: the universe as it was, for the delta the report points at)
            beforeSnapshot = UniverseApi.SnapshotQuietly("before-forced-sync", "forced-sync");
            beforeNodes.Clear();
            beforeTargetM = double.NaN;
            beforeTargetName = null;
            if (HighLogic.LoadedScene != GameScenes.FLIGHT) return;
            Vessel v = FlightGlobals.ActiveVessel;
            if (v == null) return;
            if (v.patchedConicSolver != null) foreach (ManeuverNode node in v.patchedConicSolver.maneuverNodes) beforeNodes.Add(node.UT);
            ITargetable target = v.targetObject;
            if (target != null && target.GetTransform() != null)
            {
                beforeTargetName = target.GetName();
                beforeTargetM = ((Vector3d)target.GetTransform().position - v.GetWorldPos3D()).magnitude;
            }
        }

        /// <summary>An order applied: told, with what it broke, when it was big enough to matter.</summary>
        static void Told()
        {
            double seconds = ForcedSyncValue("LastAppliedSeconds") is double s ? s : 0;
            string why = ForcedSyncValue("LastAppliedReason") as string;
            if (seconds < ForcedSyncNewsS) { UniverseApi.Forget(beforeSnapshot); beforeSnapshot = null; return; }
            var broken = new List<string>();
            double now = Planetarium.fetch != null ? Planetarium.GetUniversalTime() : 0;
            Vessel v = HighLogic.LoadedScene == GameScenes.FLIGHT ? FlightGlobals.ActiveVessel : null;
            if (v != null && v.patchedConicSolver != null)
                foreach (ManeuverNode node in v.patchedConicSolver.maneuverNodes)
                    if (node.UT < now) broken.Add("your manoeuvre node at UT " + Math.Round(node.UT) + " is now " + Math.Round(now - node.UT) + " s in the past");
            if (!double.IsNaN(WaitingUntilUT) && WaitingUntilUT <= now) broken.Add("your wait until UT " + Math.Round(WaitingUntilUT) + " has passed");
            if (v != null && beforeTargetName != null && v.targetObject != null && v.targetObject.GetTransform() != null)
            {
                double d = ((Vector3d)v.targetObject.GetTransform().position - v.GetWorldPos3D()).magnitude;
                broken.Add("your target " + beforeTargetName + " is now " + Distance(d) + " away (was " + Distance(beforeTargetM) + ")");
            }
            string after = UniverseApi.SnapshotQuietly("after-forced-sync", "forced-sync");
            string line = "LunaMultiplayer moved this game's clock forward " + Math.Round(seconds) + " s to the newest time"
                + (string.IsNullOrEmpty(why) ? "" : " (" + why + ")") + ". "
                + (broken.Count > 0 ? string.Join("; ", broken.ToArray()) + ". " : "")
                + "Everything has moved on: re-read your craft, targets and plans"
                + (beforeSnapshot != null && after != null ? "; what changed: ksp_universe delta from=" + beforeSnapshot + " to=" + after : "") + ".";
            beforeSnapshot = null;
            Autopilot.I?.Log.Add("forced sync: " + line);
            BridgeHost.Instance?.Note("multiplayer: " + line, false);
            beforeNodes.Clear();
            beforeTargetName = null;
        }

        static string Distance(double m) => double.IsNaN(m) ? "?" : m >= 1000 ? Math.Round(m / 1000.0, 1) + " km" : Math.Round(m) + " m";

        /// <summary>FORK: cs72 (r4) -- a forced sync ordered and waiting to apply, and why LunaMultiplayer waits (null if it gave none).</summary>
        public static bool ForcedSyncPending(out string because)
        {
            because = null;
            if (!Connected || ForcedSyncType() == null) return false;
            bool pending = ForcedSyncValue("HasPending") is bool p && p;
            if (pending) because = ForcedSyncValue("DeferredBecause") as string;
            if (because != null && because.Length == 0) because = null;
            return pending;
        }

        /// <summary>FORK: cs72 (r4) -- what holds a pending forced sync back while a powered start settles, other than the start itself:
        /// the throttle, a wait, a node or a closest approach inside the jump (its size taken as how far this game is behind).</summary>
        public static string SettleSyncBlocked()
        {
            double behind = BehindByS();
            string why = VetoNotProgram(double.IsNaN(behind) ? 0 : behind);
            return why?.Replace(" (AI Bridge)", "");
        }

        /// <summary>A forced sync applied in the last few seconds (WatchClock leaves that jump to Told).</summary>
        static bool ForcedSyncJustApplied()
        {
            if (pendingSeen) return true;
            return ForcedSyncValue("LastAppliedAt") is DateTime at && (DateTime.UtcNow - at).TotalSeconds < 5;
        }

        /// <summary>For ksp_multiplayer status: the forced sync waiting, why, and the last one; null without lmp-cs16.</summary>
        static JObj ForcedSyncStatus()
        {
            if (ForcedSyncType() == null) return null;
            var o = new JObj();
            bool pending = ForcedSyncValue("HasPending") is bool p && p;
            o.Add("waiting", pending);
            if (pending)
            {
                string because = ForcedSyncValue("DeferredBecause") as string;
                if (!string.IsNullOrEmpty(because)) o.Add("because", because);
                if (ForcedSyncValue("PendingReason") is string r && r.Length > 0) o.Add("ordered_because", r);
                if (ForcedSyncValue("PendingSince") is DateTime since) o.Add("since_s", Math.Round((DateTime.UtcNow - since).TotalSeconds));
            }
            int count = ForcedSyncValue("AppliedCount") is int n ? n : 0;
            o.Add("applied", count);
            if (count > 0)
            {
                o.Add("last_s", Math.Round(ForcedSyncValue("LastAppliedSeconds") is double s ? s : 0, 1));
                if (ForcedSyncValue("LastAppliedReason") is string lr && lr.Length > 0) o.Add("last_because", lr);
                if (ForcedSyncValue("LastAppliedAt") is DateTime at) o.Add("last_ago_s", Math.Round((DateTime.UtcNow - at).TotalSeconds));
            }
            return o;
        }
    }
}
